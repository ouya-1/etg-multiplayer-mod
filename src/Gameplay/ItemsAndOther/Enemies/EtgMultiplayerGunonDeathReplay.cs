using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunonReplayLease
        {
            public AIActor Actor;
            public Component Controller;
            public int Token;
            public int Generation;
            public BossNativePresentationDriver Driver;
            public Coroutine Coroutine;
            public bool UnityResumed;
            public object ResumedInstruction;
            public bool Finished;
            public bool ShakeOwned;
            public bool ShakeStopped;
            public bool CameraOwned;
            // Set the first time another party moves the camera away from what this lease set. Once
            // lost it is permanent: re-adopting in the same frame would undo the loss and let an
            // abort later overwrite a camera owner that arrived after this lease.
            public bool CameraLost;
            public bool CameraManual;
            public Vector3 CameraOverride;
            public Vector3 GunonCameraOverride;
            public bool PrimaryHidden;
            public bool PrimaryWasVisible = true;
            public bool EndingHandedOff;
            public bool EndingFailed;
            public readonly Dictionary<PlayerController, PlayerInputState> PreviousInput =
                new Dictionary<PlayerController, PlayerInputState>();
            public readonly HashSet<PlayerController> InputOwned = new HashSet<PlayerController>();
        }

        private readonly Dictionary<int, GunonReplayLease> gunonReplayLeases =
            new Dictionary<int, GunonReplayLease>();
        private readonly List<GunonReplayLease> gunonReplayFinished = new List<GunonReplayLease>();
        private sealed class GunonDeathReplayTailState
        {
            internal int gunonReplayGeneration;
            internal int gunonReplayMoveNextDepth;
            internal long gunonReplayStarted;
            internal long gunonReplayEndingHandoffs;
            internal long gunonReplayCompleted;
            internal long gunonReplayAborted;
        }

        private readonly GunonDeathReplayTailState gunonDeathReplayTailState = new GunonDeathReplayTailState();
        private bool gunonReplayHooksInstalled;

        // #20261210-r2 #07: exposes active Gunon replay body ownership so EtgMultiplayerReplicaDiscard
        // does not despawn/destroy the Gunon replica at its 3-second deadline while HandleBossDeath
        // is still running.
        private bool HasActiveGunonReplayLease(AIActor actor)
        {
            if (actor == null || gunonReplayLeases.Count == 0) return false;
            foreach (GunonReplayLease lease in gunonReplayLeases.Values)
            {
                if (lease != null && !lease.Finished && ReferenceEquals(lease.Actor, actor))
                    return true;
            }
            return false;
        }
        private long gunonReplayEndingFailures;
        private static readonly MethodInfo GunonDeathRoutine = AccessTools.Method(
            typeof(GunonDeathController), "HandleBossDeath");
        private static readonly MethodInfo GunonEndingRoutine = AccessTools.Method(
            typeof(BulletPastRoomController), "TriggerBulletmanEnding_CR");
        // The authored facing GunonIntroDoer pins on the host (decompiled/GunonIntroDoer.cs:16). A
        // replica never runs that intro, so its directional "death"/"postdeath" lookups resolve
        // against an unpinned (0) facing and find no clip.
        private const float GunonAuthoredFacingDirection = -90f;

        private void InstallGunonReplayHooks(Harmony harmony)
        {
            MethodInfo entry = AccessTools.Method(typeof(BulletPastRoomController), "TriggerBulletmanEnding");
            if (entry == null || GunonDeathRoutine == null || GunonEndingRoutine == null)
                throw new MissingMethodException("Gunon native death/ending coroutine");
            harmony.Patch(entry, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "GunonClientEndingPrefix"));
            gunonReplayHooksInstalled = true;
        }

        // This prefix runs only in the synchronous MoveNext belonging to a client Gunon replay.
        // Keep the complete native visual/credits coroutine, but skip its persistent flag write.
        // The host never enters ReplayBossDeathShow and retains its unmodified native death chain.
        public static bool GunonClientEndingPrefix(BulletPastRoomController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || __instance == null
                || plugin.gunonDeathReplayTailState.gunonReplayMoveNextDepth == 0 || plugin.gunonReplayLeases.Count == 0) return true;
            if (__instance.RoomIdentifier != BulletPastRoomController.BulletRoomCategory.ROOM_D) return false;
            GunonReplayLease endingLease = null;
            foreach (GunonReplayLease lease in plugin.gunonReplayLeases.Values)
            {
                if (lease.Generation == plugin.gunonDeathReplayTailState.gunonReplayMoveNextDepth)
                {
                    endingLease = lease;
                    break;
                }
            }
            if (endingLease == null) return true;
            try
            {
                IEnumerator ending = GunonEndingRoutine.Invoke(__instance, null) as IEnumerator;
                if (ending == null) throw new MissingMethodException("BulletPastRoomController.TriggerBulletmanEnding_CR");
                // Run the first synchronous segment ourselves instead of letting StartCoroutine do it.
                // Unity swallows an exception thrown by a coroutine's first MoveNext: StartCoroutine
                // returns a Coroutine handle anyway, so a failure there would be recorded as a
                // successful handoff and FinishGunonReplay would skip the restore. Advancing once here
                // makes that failure an ordinary exception the catch below can see, and a coroutine
                // that finishes on that first segment is simply not started again.
                bool running;
                try { running = ending.MoveNext(); }
                catch (Exception error)
                {
                    throw new InvalidOperationException(
                        "BulletPastRoomController.TriggerBulletmanEnding_CR failed on its first step", error);
                }
                // Hand the already-advanced routine to a thin wrapper, never to StartCoroutine directly:
                // StartCoroutine advances the routine by one step itself, so starting `ending` here
                // would skip one of its native waits. The wrapper re-yields the instruction the first
                // segment produced and then drives the routine exactly as Unity otherwise would.
                if (running) __instance.StartCoroutine(ResumeGunonEnding(ending));
                // Only a started coroutine counts as handed off. The original code set this before the
                // try, so a failed visual start marked the show "handed off" and FinishGunonReplay then
                // skipped RestoreGunonReplayGlobals -- stranding the input lock and manual camera that
                // the native death routine had just taken. The release for those lives inside the
                // ending coroutine, which by definition did not run.
                endingLease.EndingHandedOff = true;
                plugin.gunonDeathReplayTailState.gunonReplayEndingHandoffs++;
                plugin.LogBoth("gunon client ending: native visual coroutine started without KILLED_PAST write token="
                    + endingLease.Token);
            }
            catch (Exception error)
            {
                plugin.LogBoth("gunon client ending: native visual start failed; persistent write remains blocked: " + error);
                endingLease.EndingFailed = true;
                plugin.gunonReplayEndingFailures++;
            }
            // Never fall back to the original entry on this client replay: its first action is
            // the persistent KILLED_PAST write. An exceptional visual start is a failed show,
            // not permission to grant progression locally.
            return false;
        }

        // Drives a native coroutine whose first step the caller already ran. Yielding the pending
        // instruction first is what keeps Unity's scheduling identical: the routine sees the same wait
        // duration it would have seen had StartCoroutine run that step. A failure mid-show ends the
        // wrapper the same way Unity would end the coroutine (by stopping it).
        private static IEnumerator ResumeGunonEnding(IEnumerator ending)
        {
            // Unity drives WaitForSeconds on scaled time, but this show sets BraveTime's multiplier
            // to 0 for its freeze frame (decompiled/BulletPastRoomController.cs:404) and only clears
            // it after the player manually closes the victory Ammonomicon page. A fixture that never
            // closes that page would strand the native coroutine on the following WaitForSeconds
            // forever. Replaying a WaitForSeconds on unscaled time keeps the authored wall-clock
            // duration while leaving the freeze frame itself exactly as long as the native one: its
            // loop is a null-yield loop over INVARIANT_DELTA_TIME, not a scaled wait.
            object pending = GunonUnscaledWait(ending.Current);
            while (true)
            {
                yield return pending;
                bool moved;
                try { moved = ending.MoveNext(); }
                catch (Exception) { yield break; }
                if (!moved) yield break;
                pending = GunonUnscaledWait(ending.Current);
            }
        }

        private static object GunonUnscaledWait(object pending)
        {
            UnityEngine.WaitForSeconds scaled = pending as UnityEngine.WaitForSeconds;
            if (scaled == null) return pending;
            System.Reflection.FieldInfo seconds = typeof(UnityEngine.WaitForSeconds)
                .GetField("m_Seconds", System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.NonPublic);
            if (seconds == null) return pending;
            float duration = (float)seconds.GetValue(scaled);
            return duration > 0f ? new UnityEngine.WaitForSecondsRealtime(duration) : null;
        }

        private void ReplayGunonDeathShow(AIActor actor, Component controller, int token)
        {
            if (!IsClient) throw new InvalidOperationException("Gunon replay is a client replica path");
            if (!gunonReplayHooksInstalled)
                throw new InvalidOperationException("Gunon client ending authority guard is not installed");
            if (GunonDeathRoutine == null) throw new MissingMethodException("GunonDeathController.HandleBossDeath");
            if (actor.healthHaver != null)
            {
                MethodInfo entry = AccessTools.Method(typeof(GunonDeathController), "OnBossDeath");
                if (entry != null) actor.healthHaver.OnPreDeath -=
                    (Action<Vector2>)Delegate.CreateDelegate(typeof(Action<Vector2>), controller, entry);
            }
            if (actor.aiAnimator != null) actor.aiAnimator.enabled = true;
            if (actor.spriteAnimator != null) actor.spriteAnimator.enabled = true;
            if (actor.aiAnimator != null)
            {
                // "death" is a DIRECTIONAL animation on Gunon: AIAnimator.PlayUntilCancelled resolves it
                // through FacingDirection (decompiled/AIAnimator.cs:495-501, 567-583) and
                // AIAnimator.Play(AnimatorState) then plays nothing at all when that resolution yields a
                // null clip (decompiled/AIAnimator.cs:585-600). The replica never runs GunonIntroDoer,
                // which is what pins the authored facing (-90) on the host
                // (decompiled/GunonIntroDoer.cs:15-16); measured on a live replica it sat at 0.0, so the
                // client death show played no clip for its entire length while the host played death_win
                // for 1454 sampled frames. Pin the same constant the native intro pins, and verify the
                // play actually started instead of trusting a call that can silently fail.
                float facingBefore = actor.aiAnimator.FacingDirection;
                actor.aiAnimator.LockFacingDirection = true;
                actor.aiAnimator.FacingDirection = GunonAuthoredFacingDirection;
                // Record the assignment's own outcome. R21 still measured facing=0.0 afterwards, and
                // "the write was ignored" and "the write was overwritten later" are different defects:
                // only the second one needs a lock armoured against the AI update loop.
                LogBoth("gunon client death: facing pin before=" + facingBefore.ToString("0.0")
                    + " after=" + actor.aiAnimator.FacingDirection.ToString("0.0")
                    + " locked=" + actor.aiAnimator.LockFacingDirection
                    + " actor=" + (actor.gameObject == null ? "null" : actor.gameObject.name)
                    + "#" + actor.GetInstanceID()
                    + " animator=" + actor.aiAnimator.GetInstanceID()
                    + " sprite=" + (actor.spriteAnimator == null ? "null" : actor.spriteAnimator.GetInstanceID().ToString())
                    + " token=" + token);
                if (!actor.aiAnimator.PlayUntilCancelled("death", suppressHitStates: true))
                    LogBoth("gunon client death: native death clip did not start; showing continues token=" + token);
            }
            AkSoundEngine.PostEvent("Play_BOSS_lichB_explode_01", actor.gameObject);
            int generation = ++gunonDeathReplayTailState.gunonReplayGeneration;
            if (generation <= 0) generation = gunonDeathReplayTailState.gunonReplayGeneration = 1;
            GunonReplayLease lease = new GunonReplayLease {
                Actor = actor, Controller = controller, Token = token, Generation = generation
            };
            CaptureGunonBaselines(lease);
            lease.UnityResumed = true;
            // Invoke the authored routine exactly once. OnBossDeath is not invoked separately:
            // its animation/audio entry effects are above and it would start a second coroutine.
            IEnumerator routine = GunonDeathRoutine.Invoke(controller, null) as IEnumerator;
            if (routine == null) throw new MissingMethodException("GunonDeathController.HandleBossDeath");
            lease.Driver = new BossNativePresentationDriver(routine,
                () => actor != null && actor.gameObject != null,
                () => Time.unscaledTime, () => Time.timeScale,
                instruction => lease.UnityResumed && ReferenceEquals(lease.ResumedInstruction, instruction));
            gunonReplayLeases.Add(token, lease);
            gunonDeathReplayTailState.gunonReplayStarted++;
            lease.Coroutine = StartCoroutine(RunGunonReplay(lease));
            LogBoth("gunon client death show: native coroutine driver started token=" + token);
        }

        private void CaptureGunonBaselines(GunonReplayLease lease)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            if (gm.MainCameraController != null)
            {
                lease.CameraManual = gm.MainCameraController.ManualControl;
                lease.CameraOverride = gm.MainCameraController.OverridePosition;
            }
            if (gm.PrimaryPlayer != null) lease.PrimaryWasVisible = gm.PrimaryPlayer.IsVisible;
            if (gm.AllPlayers == null) return;
            for (int i = 0; i < gm.AllPlayers.Length; i++)
            {
                PlayerController player = gm.AllPlayers[i];
                if (player != null) lease.PreviousInput[player] = player.CurrentInputState;
            }
        }

        private IEnumerator RunGunonReplay(GunonReplayLease lease)
        {
            try
            {
                gunonDeathReplayTailState.gunonReplayMoveNextDepth = lease.Generation;
                try { lease.ShakeOwned = lease.Driver.Tick(); }
                finally { gunonDeathReplayTailState.gunonReplayMoveNextDepth = 0; }
                if (!lease.ShakeOwned) yield break;
                ObserveGunonReplayGlobals(lease);
                // The independent Update watchdog may reclaim this lease while its native yield
                // remains pending. Never yield the abandoned native instruction afterward.
                while (!lease.Finished)
                {
                    object pending = lease.Driver.Current;
                    lease.ResumedInstruction = pending;
                    lease.UnityResumed = false;
                    yield return pending;
                    lease.UnityResumed = true;
                    if (lease.Finished) yield break;
                    gunonDeathReplayTailState.gunonReplayMoveNextDepth = lease.Generation;
                    try
                    {
                        if (!lease.Driver.Tick()) break;
                    }
                    finally { gunonDeathReplayTailState.gunonReplayMoveNextDepth = 0; }
                    ObserveGunonReplayGlobals(lease);
                    if (lease.EndingFailed)
                    {
                        lease.Driver.Abort();
                        break;
                    }
                }
            }
            finally
            {
                gunonDeathReplayTailState.gunonReplayMoveNextDepth = 0;
                FinishGunonReplay(lease, lease.Driver.Result);
            }
        }

        private void TickGunonReplays()
        {
            if (gunonReplayLeases.Count == 0) return;
            gunonReplayFinished.Clear();
            foreach (GunonReplayLease lease in gunonReplayLeases.Values)
            {
                if (lease.Finished || lease.Driver == null) continue;
                ObserveGunonReplayGlobals(lease);
                if (lease.EndingFailed)
                {
                    lease.Driver.Abort();
                    gunonReplayFinished.Add(lease);
                    continue;
                }
                // Poll only: a pending native yield remains owned by Unity. In particular this
                // must not call MoveNext while a WaitForSeconds is still waiting.
                if (!lease.Driver.Tick(allowAdvance: false)) gunonReplayFinished.Add(lease);
            }
            for (int i = 0; i < gunonReplayFinished.Count; i++)
            {
                GunonReplayLease lease = gunonReplayFinished[i];
                if (lease.Coroutine != null) StopCoroutine(lease.Coroutine);
                FinishGunonReplay(lease, lease.Driver.Result);
            }
            gunonReplayFinished.Clear();
        }

        private void ObserveGunonReplayGlobals(GunonReplayLease lease)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            if (lease.CameraOwned && gm.MainCameraController != null
                && (!gm.MainCameraController.ManualControl
                    || gm.MainCameraController.OverridePosition != lease.GunonCameraOverride))
            {
                lease.CameraOwned = false;
                lease.CameraLost = true;
            }
            if (lease.Driver.Steps >= 1) lease.ShakeOwned = true;
            if (!lease.CameraLost && gm.MainCameraController != null && gm.MainCameraController.ManualControl
                && !lease.CameraManual && lease.Driver.Steps >= 11)
            {
                lease.CameraOwned = true;
                lease.GunonCameraOverride = gm.MainCameraController.OverridePosition;
                lease.ShakeStopped = true;
            }
            if (gm.AllPlayers != null)
            {
                for (int i = 0; i < gm.AllPlayers.Length; i++)
                {
                    PlayerController player = gm.AllPlayers[i];
                    PlayerInputState previous;
                    if (player != null && player.CurrentInputState == PlayerInputState.NoInput
                        && lease.PreviousInput.TryGetValue(player, out previous)
                        && previous != PlayerInputState.NoInput) lease.InputOwned.Add(player);
                }
            }
            if (gm.PrimaryPlayer != null && !gm.PrimaryPlayer.IsVisible) lease.PrimaryHidden = true;
        }

        private void FinishGunonReplay(GunonReplayLease lease, BossNativePresentationDriver.Exit exit)
        {
            if (lease.Finished) return;
            lease.Finished = true;
            GunonReplayLease current;
            if (!gunonReplayLeases.TryGetValue(lease.Token, out current) || current != lease) return;
            gunonReplayLeases.Remove(lease.Token);
            bool completed = exit == BossNativePresentationDriver.Exit.Completed;
            if (completed) gunonDeathReplayTailState.gunonReplayCompleted++;
            else gunonDeathReplayTailState.gunonReplayAborted++;
            // Native MoveNext(false) is the only successful completion. Its own final step has
            // already started exactly one ending per room and called DeathAnimationComplete once.
            // "Completed" alone is not enough to skip the restore: the native routine finishes even
            // when the *ending* coroutine failed to start (EndingFailed), and the release for the
            // NoInput/manual-camera lock it took lives inside that ending. Keying the restore on the
            // handoff, not on the exit code, is what makes the failed-start case recoverable.
            if (!completed || lease.EndingFailed) { if (!lease.EndingHandedOff) RestoreGunonReplayGlobals(lease); }
            LogBoth("gunon client death show: exit=" + exit + " token=" + lease.Token
                + " steps=" + lease.Driver.Steps + " completed=" + (completed ? 1 : 0)
                + " ending=" + (lease.EndingHandedOff ? 1 : 0)
                + " endingFailed=" + (lease.EndingFailed ? 1 : 0));
            RetireBossBody(lease.Actor, lease.Token,
                completed ? RetiringVisualReason.ClipDone
                    : exit == BossNativePresentationDriver.Exit.Aborted
                        ? RetiringVisualReason.Reset : RetiringVisualReason.Timeout);
        }

        private void RestoreGunonReplayGlobals(GunonReplayLease lease)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            if (gm.MainCameraController != null && lease.Controller != null && !lease.ShakeStopped)
                gm.MainCameraController.StopContinuousScreenShake(lease.Controller);
            if (!settlementPending && !settlementFinalized && gm.AllPlayers != null)
            {
                foreach (KeyValuePair<PlayerController, PlayerInputState> entry in lease.PreviousInput)
                {
                    PlayerController player = entry.Key;
                    if (player != null && lease.InputOwned.Contains(player)
                        && player.CurrentInputState == PlayerInputState.NoInput)
                        player.CurrentInputState = entry.Value;
                }
            }
            if (gm.PrimaryPlayer != null && lease.PrimaryHidden && !gm.PrimaryPlayer.IsVisible
                && !settlementPending && !settlementFinalized)
                gm.PrimaryPlayer.IsVisible = lease.PrimaryWasVisible;
            if (gm.MainCameraController != null && lease.CameraOwned
                && gm.MainCameraController.ManualControl
                && gm.MainCameraController.OverridePosition == lease.GunonCameraOverride
                && !settlementPending && !settlementFinalized)
            {
                if (!lease.CameraManual) gm.MainCameraController.StartTrackingPlayer();
                gm.MainCameraController.OverridePosition = lease.CameraOverride;
                gm.MainCameraController.SetManualControl(lease.CameraManual, false);
            }
            // No KillAllFades/m_fadeLocked reset: an abort must not cancel a fade owned by a
            // different native presentation or by the next scene.
        }

        private void ClearGunonReplays()
        {
            gunonDeathReplayTailState.gunonReplayMoveNextDepth = 0;
            foreach (GunonReplayLease lease in new List<GunonReplayLease>(gunonReplayLeases.Values))
            {
                lease.Driver.Abort();
                if (lease.Coroutine != null) StopCoroutine(lease.Coroutine);
                FinishGunonReplay(lease, BossNativePresentationDriver.Exit.Aborted);
            }
            gunonReplayLeases.Clear();
            gunonReplayFinished.Clear();
        }
    }
}
