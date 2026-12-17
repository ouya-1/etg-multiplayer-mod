using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #111 Convict Past. BossFinalConvictDeathController never sets ManualDeathHandling: its
        // whole OnBossDeath body is one scene lookup plus `convictPastController.OnBossKilled(
        // base.transform)` (BossFinalConvictDeathController.cs:15-19). Every authored beat of the
        // ending lives in ConvictPastController.HandleBossKilled (ConvictPastController.cs:330-477):
        // Baldo's death, the GoToCarPanel, boarding the car, the exhaust particles, the headlight
        // tint, the 30-cell drive, the freeze and the time-tube credits. Its first three statements
        // are persistent authority writes (ConvictPastController.cs:332-334).
        //
        // So the client plays the death show itself, then runs the native ending coroutine with only
        // those three writes fenced - the same shape #110 proved for GuidePastController, with the
        // boss transform threaded through because line 346 positions Baldo at it.
        private sealed class ConvictDeathReplayTailState
        {
            internal long convictDeathShows;
            internal long convictEndingRefusals;
            internal long convictReplayCompletions;
            internal bool convictReplayHooksInstalled;
            internal long convictEndingReplays;
            internal long convictEndingAuthorityWritesBlocked;
            internal long convictEndingAborted;
            internal float convictReplayProbeAt;
        }

        private readonly ConvictDeathReplayTailState convictDeathReplayTailState = new ConvictDeathReplayTailState();

        private sealed class ConvictEndingReplayLease
        {
            public ConvictPastController Controller;
            // `HandleBossKilled` takes a Transform and reads only its position (line 346). The
            // replica is released before the ending starts, so a detached anchor carries that value
            // for the whole run instead of a destroyed Transform.
            public Transform Anchor;
            public BossNativePresentationDriver Driver;
            public Coroutine Coroutine;
            public bool Finished;
            public bool NativeVictoryReached;
            public bool UnityResumed;
            public object ResumedInstruction;
            public bool CameraManual;
            public Vector3 CameraOverride;
            public bool CameraOwned;
            public bool FreezeSeen;
            public bool CreditsSeen;
            public bool PreventPausing;
            // Only restore what this replay actually took: the ending forces NoInput for the boarding
            // and hides the players for the drive, but a player that was already in that state before
            // the replay is not ours to hand back.
            public readonly System.Collections.Generic.List<PlayerController> InputOwned =
                new System.Collections.Generic.List<PlayerController>();
            public readonly System.Collections.Generic.List<PlayerController> VisibilityOwned =
                new System.Collections.Generic.List<PlayerController>();
        }

        private sealed class ConvictEndingReplayLeaseCore
        {
            private ConvictEndingReplayLease convictEndingReplay;

            internal ConvictEndingReplayLease Current { get { return convictEndingReplay; } }

            internal void Register(ConvictEndingReplayLease lease)
            {
                convictEndingReplay = lease;
            }

            internal void AbortIfCurrent(ConvictEndingReplayLease lease)
            {
                if (convictEndingReplay == lease) ReleaseCurrent();
            }

            internal void ReleaseCurrent()
            {
                convictEndingReplay = null;
            }
        }

        private readonly ConvictEndingReplayLeaseCore convictEndingLease = new ConvictEndingReplayLeaseCore();
        private ConvictEndingReplayLease convictEndingReplay { get { return convictEndingLease.Current; } }
        private int convictEndingMoveNextDepth;
        private long convictEndingCompleted;
        private static readonly MethodInfo ConvictEndingRoutine = typeof(ConvictPastController).GetMethod(
            "HandleBossKilled", BindingFlags.Instance | BindingFlags.NonPublic);

        private void InstallConvictReplayHooks(Harmony harmony)
        {
            MethodInfo entry = AccessTools.Method(typeof(ConvictPastController), "OnBossKilled");
            if (entry == null || ConvictEndingRoutine == null)
                throw new MissingMethodException("ConvictPastController.OnBossKilled/HandleBossKilled");
            harmony.Patch(entry, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "ConvictClientEndingPrefix"));
            // The three persistence writers are shared with the Guide replay; each fence answers only
            // while its own replay's synchronous MoveNext is on the stack, so both can be installed.
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "SetFlag",
                new Type[] { typeof(GungeonFlags), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConvictClientFlagWritePrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "SetCharacterSpecificFlag",
                new Type[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                    "ConvictClientCharacterFlagWritePrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "RegisterStatChange",
                new Type[] { typeof(TrackedStats), typeof(float) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConvictClientStatWritePrefix"));
            convictDeathReplayTailState.convictReplayHooksInstalled = true;
        }

        // Outside a synchronous client replay MoveNext, no client may enter the native Past ending.
        // BossFinalConvictDeathController.OnBossDeath reaches this same entry from the replica's own
        // OnPreDeath subscription, so this fence has to cover that path too.
        public static bool ConvictClientEndingPrefix(ConvictPastController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || __instance == null) return true;
            if (plugin.convictEndingMoveNextDepth != 0 && plugin.convictEndingReplay != null) return false;
            plugin.convictDeathReplayTailState.convictEndingRefusals++;
            plugin.LogBoth("convict client ending refused: persistent Past state is host owned; refusals="
                + plugin.convictDeathReplayTailState.convictEndingRefusals);
            return false;
        }

        private bool ConvictAuthorityWriteActive
        {
            get { return IsClient && convictEndingMoveNextDepth != 0 && convictEndingReplay != null; }
        }

        private void NoteConvictAuthorityWrite(string name)
        {
            convictDeathReplayTailState.convictEndingAuthorityWritesBlocked++;
            LogBoth("convict client ending authority write blocked: " + name
                + " writes=" + convictDeathReplayTailState.convictEndingAuthorityWritesBlocked);
        }

        public static bool ConvictClientFlagWritePrefix(GungeonFlags flag)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.ConvictAuthorityWriteActive) return true;
            plugin.NoteConvictAuthorityWrite("SetFlag:" + flag);
            return false;
        }

        public static bool ConvictClientCharacterFlagWritePrefix(PlayableCharacters character,
            CharacterSpecificGungeonFlags flag)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.ConvictAuthorityWriteActive) return true;
            plugin.NoteConvictAuthorityWrite("SetCharacterSpecificFlag:" + character + ":" + flag);
            return false;
        }

        public static bool ConvictClientStatWritePrefix(TrackedStats stat)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.ConvictAuthorityWriteActive) return true;
            plugin.NoteConvictAuthorityWrite("RegisterStatChange:" + stat);
            return false;
        }

        private void ReplayConvictDeathShow(AIActor actor, Component controller, int token)
        {
            if (!IsClient) throw new InvalidOperationException("Convict replay is a client replica path");
            if (!convictDeathReplayTailState.convictReplayHooksInstalled)
                throw new InvalidOperationException("Convict client ending authority guard is not installed");
            // The replica's prefab controller subscribed OnPreDeath in its own Start(). Leaving that
            // subscription would run Object.FindObjectOfType<ConvictPastController>() and enter the
            // host-only ending from this end's health chain.
            if (actor != null && actor.healthHaver != null)
            {
                MethodInfo entry = AccessTools.Method(typeof(BossFinalConvictDeathController), "OnBossDeath");
                if (entry != null) actor.healthHaver.OnPreDeath -=
                    (Action<Vector2>)Delegate.CreateDelegate(typeof(Action<Vector2>), controller, entry);
            }
            EnemyDeathPlayback playback = new EnemyDeathPlayback { body = actor.gameObject,
                routine = ReplayConvictDeathShowRoutine(actor, controller, token) };
            activeEnemyDeaths.Add(token, playback);
            StartCoroutine(playback.routine);
        }

        private IEnumerator ReplayConvictDeathShowRoutine(AIActor actor, Component controller, int token)
        {
            convictDeathReplayTailState.convictDeathShows++;
            bool clipStarted = false;
            Vector3 bossPosition = actor != null && actor.transform != null
                ? actor.transform.position : Vector3.zero;
            try
            {
                if (actor != null && actor.aiAnimator != null)
                {
                    actor.aiAnimator.enabled = true;
                    if (actor.spriteAnimator != null) actor.spriteAnimator.enabled = true;
                    if (actor.aiAnimator.ChildAnimator != null)
                        actor.aiAnimator.ChildAnimator.gameObject.SetActive(false);
                    // BossFinalConvict's authored death clip is named "die", not "death"
                    // (the host's own body plays it: BOSS-FIXTURE N1 bodyClips=[...,die]).
                    // Asking only for "death" leaves the replica on idle for the whole show.
                    clipStarted = actor.aiAnimator.PlayUntilCancelled("die", suppressHitStates: true)
                        || actor.aiAnimator.PlayUntilCancelled("death", suppressHitStates: true);
                }
                if (!clipStarted && actor != null && actor.spriteAnimator != null)
                {
                    actor.spriteAnimator.enabled = true;
                    if (actor.spriteAnimator.GetClipByName("die") != null) actor.spriteAnimator.Play("die");
                    else actor.spriteAnimator.Play("death");
                }
            }
            catch (Exception error)
            {
                LogBoth("convict client death: could not start death clip: " + error.Message);
            }
            LogBoth("convict client death show: token=" + token + " clipStarted=" + (clipStarted ? 1 : 0)
                + " shows=" + convictDeathReplayTailState.convictDeathShows);
            // Let Unity render the newly selected clip before any observer or wait samples it.
            yield return null;
            float deadline = Time.unscaledTime + 6f;
            bool clipSeen = false;
            while (actor != null && actor.gameObject != null && Time.unscaledTime < deadline)
            {
                bool playing = false;
                try
                {
                    playing = actor.aiAnimator != null
                        && (actor.aiAnimator.IsPlaying("die") || actor.aiAnimator.IsPlaying("death"));
                }
                catch (Exception) { }
                if (!playing) break;
                clipSeen = true;
                yield return null;
            }
            convictDeathReplayTailState.convictReplayCompletions++;
            LogBoth("convict client death show complete: token=" + token + " clipSeen=" + (clipSeen ? 1 : 0)
                + " completions=" + convictDeathReplayTailState.convictReplayCompletions
                + " endingRefusals=" + convictDeathReplayTailState.convictEndingRefusals);
            RetireBossBody(actor, token, RetiringVisualReason.ClipDone);
            ConvictPastController past = UnityEngine.Object.FindObjectOfType<ConvictPastController>();
            if (past == null) LogBoth("convict client ending unavailable: ConvictPastController missing");
            else StartConvictEndingReplay(past, bossPosition);
        }

        private void StartConvictEndingReplay(ConvictPastController controller, Vector3 bossPosition)
        {
            if (!IsClient || clientEndingReplayAborted || victorySettlementRequested
                || controller == null || convictEndingReplay != null) return;
            if (ConvictEndingRoutine == null)
                throw new MissingMethodException("ConvictPastController.HandleBossKilled");
            ConvictEndingReplayLease lease = new ConvictEndingReplayLease { Controller = controller };
            // HasInstance, not Instance: this replay can be started next to teardown code, and the
            // getter instantiates `_GameManager(temp)` (with its Steam platform wake-up) when no live
            // manager exists (GameManager.cs:351-370).
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null)
            {
                lease.PreventPausing = gm.PreventPausing;
                if (gm.MainCameraController != null)
                {
                    lease.CameraManual = gm.MainCameraController.ManualControl;
                    lease.CameraOverride = gm.MainCameraController.OverridePosition;
                }
            }
            IEnumerator routine;
            try
            {
                // The native signature takes a Transform and reads only its position (line 346).
                // A detached probe transform carries that one value after the replica is gone.
                GameObject probe = new GameObject("EtgmConvictBossAnchor");
                probe.transform.position = bossPosition;
                lease.Anchor = probe.transform;
                routine = ConvictEndingRoutine.Invoke(controller, new object[] { probe.transform }) as IEnumerator;
                if (routine == null) throw new MissingMethodException("ConvictPastController.HandleBossKilled");
            }
            catch (Exception error)
            {
                LogBoth("convict client native ending replay start failed: " + error);
                return;
            }
            // `HandleBossKilled` yields `StartCoroutine(ttcc.HandleTimeTubeCredits(...))`
            // (ConvictPastController.cs:475). Unity owns that child coroutine and the parent cannot
            // MoveNext until it ends, so the watchdog must not read its silence as a stall. The
            // overall budget still bounds it.
            lease.Driver = new BossNativePresentationDriver(routine,
                () => controller != null && controller.gameObject != null,
                () => Time.unscaledTime, () => Time.timeScale,
                instruction => lease.UnityResumed && ReferenceEquals(lease.ResumedInstruction, instruction),
                180f, 900f, instruction => instruction is Coroutine);
            convictEndingLease.Register(lease);
            convictDeathReplayTailState.convictEndingReplays++;
            lease.Coroutine = StartCoroutine(RunConvictEndingReplay(lease));
            LogBoth("convict client native ending replay started: writes=host-only replay="
                + convictDeathReplayTailState.convictEndingReplays + " bossAnchor=" + bossPosition);
        }

        private IEnumerator RunConvictEndingReplay(ConvictEndingReplayLease lease)
        {
            try
            {
                if (!AdvanceConvictEnding(lease)) yield break;
                while (!lease.Finished)
                {
                    object pending = lease.Driver.Current;
                    lease.ResumedInstruction = pending;
                    lease.UnityResumed = false;
                    // The freeze segment sets BraveTime to zero. Preserve its wall-clock waits;
                    // native INVARIANT_DELTA_TIME null-yield loops still run at their authored rate.
                    yield return ConvictUnscaledWait(pending);
                    lease.UnityResumed = true;
                    if (lease.Finished) yield break;
                    if (!AdvanceConvictEnding(lease)) yield break;
                }
            }
            finally
            {
                convictEndingMoveNextDepth = 0;
                FinishConvictEndingReplay(lease, lease.Driver.Result);
            }
        }

        private bool AdvanceConvictEnding(ConvictEndingReplayLease lease)
        {
            convictEndingMoveNextDepth = 1;
            bool running;
            try { running = lease.Driver.Tick(); }
            finally { convictEndingMoveNextDepth = 0; }
            ObserveConvictEnding(lease);
            return running;
        }

        private static object ConvictUnscaledWait(object pending)
        {
            WaitForSeconds scaled = pending as WaitForSeconds;
            if (scaled == null) return pending;
            FieldInfo seconds = typeof(WaitForSeconds).GetField("m_Seconds",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (seconds == null) return pending;
            float duration = (float)seconds.GetValue(scaled);
            return duration > 0f ? new WaitForSecondsRealtime(duration) : null;
        }

        private void ObserveConvictEnding(ConvictEndingReplayLease lease)
        {
            // Observation also runs from TickConvictReplays, which can outlive the scene manager
            // during teardown; reading Instance there would instantiate a temporary GameManager.
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (Time.timeScale == 0f) lease.FreezeSeen = true;
            if (TimeTubeCreditsController.IsTimeTubing) lease.CreditsSeen = true;
            if (gm == null) return;
            if (gm.AllPlayers != null)
            {
                for (int i = 0; i < gm.AllPlayers.Length; i++)
                {
                    PlayerController player = gm.AllPlayers[i];
                    if (player == null) continue;
                    // Record the transition, not the state: the native ending sets NoInput at boarding
                    // (ConvictPastController.cs:402-408 and again at :424) and hides the players for
                    // the drive (:437-441).
                    if (player.CurrentInputState == PlayerInputState.NoInput
                        && !lease.InputOwned.Contains(player)) lease.InputOwned.Add(player);
                    if (!player.IsVisible && !lease.VisibilityOwned.Contains(player))
                        lease.VisibilityOwned.Add(player);
                }
            }
            if (gm.MainCameraController == null) return;
            CameraController camera = gm.MainCameraController;
            if (camera.ManualControl && camera.OverridePosition != lease.CameraOverride)
                lease.CameraOwned = true;
        }

        // This monitor never advances a pending native yield. It bounds a broken drive-out, a missing
        // scene controller or stalled credits even if the owning coroutine cannot resume.
        private void TickConvictReplays()
        {
            ConvictEndingReplayLease lease = convictEndingReplay;
            if (lease == null || lease.Finished || lease.Driver == null) return;
            // Bounded progress witness: a native segment that parks the coroutine (the GoToCarPanel
            // wait, the boarding loop, the freeze) is otherwise indistinguishable from a stall in the
            // log. One line every 15 s names the step count and the live scene fields.
            if (Time.unscaledTime >= convictDeathReplayTailState.convictReplayProbeAt)
            {
                convictDeathReplayTailState.convictReplayProbeAt = Time.unscaledTime + 15f;
                ConvictPastController past = lease.Controller;
                LogBoth("convict client ending replay progress: steps=" + lease.Driver.Steps
                    + " pending=" + (lease.Driver.Current == null ? "null"
                        : lease.Driver.Current.GetType().Name)
                    + " timeScale=" + Time.timeScale.ToString("0.00")
                    + " carClip=" + ConvictCarClip(past)
                    + " carX=" + ConvictCarX(past)
                    + " baldoClip=" + ConvictBaldoClip(past)
                    + " cameraManual=" + (GameManager.HasInstance && GameManager.Instance.MainCameraController != null
                        && GameManager.Instance.MainCameraController.ManualControl));
            }
            ObserveConvictEnding(lease);
            if (!lease.Driver.Tick(allowAdvance: false))
                FinishConvictEndingReplay(lease, lease.Driver.Result);
        }

        private static string ConvictCarClip(ConvictPastController past)
        {
            try
            {
                return past == null || past.Car == null || past.Car.CurrentClip == null
                    ? "-" : past.Car.CurrentClip.name;
            }
            catch (Exception) { return "err"; }
        }

        private static string ConvictCarX(ConvictPastController past)
        {
            try
            {
                return past == null || past.Car == null || past.Car.transform == null
                    ? "-" : past.Car.transform.position.x.ToString("0.0");
            }
            catch (Exception) { return "err"; }
        }

        private static string ConvictBaldoClip(ConvictPastController past)
        {
            try
            {
                if (past == null || past.BaldoBossTalkDoer == null
                    || past.BaldoBossTalkDoer.aiAnimator == null
                    || past.BaldoBossTalkDoer.aiAnimator.spriteAnimator == null
                    || past.BaldoBossTalkDoer.aiAnimator.spriteAnimator.CurrentClip == null) return "-";
                return past.BaldoBossTalkDoer.aiAnimator.spriteAnimator.CurrentClip.name;
            }
            catch (Exception) { return "err"; }
        }

        private void FinishConvictEndingReplay(ConvictEndingReplayLease lease,
            BossNativePresentationDriver.Exit exit)
        {
            if (lease == null || lease.Finished) return;
            lease.Finished = true;
            convictEndingMoveNextDepth = 0;
            DestroyConvictAnchor(lease);
            bool completed = exit == BossNativePresentationDriver.Exit.Completed && lease.NativeVictoryReached;
            if (completed) TryCompleteClientVictory();
            else
            {
                convictEndingLease.AbortIfCurrent(lease);
                convictDeathReplayTailState.convictEndingAborted++;
                RestoreConvictEnding(lease);
                terminalReplaySettlement.AbortReplay();
                TryCompleteClientVictory();
            }
            LogBoth("convict client native ending replay finished: exit=" + exit
                + " steps=" + lease.Driver.Steps + " settlement=" + (victorySettlementRequested ? 1 : 0)
                + " blockedWrites=" + convictDeathReplayTailState.convictEndingAuthorityWritesBlocked
                + " completed=" + convictEndingCompleted + " aborted=" + convictDeathReplayTailState.convictEndingAborted
                + (lease.Driver.Error == null ? "" : " error=" + lease.Driver.Error.Message));
        }

        private static void DestroyConvictAnchor(ConvictEndingReplayLease lease)
        {
            if (lease == null || lease.Anchor == null) return;
            try { UnityEngine.Object.Destroy(lease.Anchor.gameObject); }
            catch (Exception) { }
            lease.Anchor = null;
        }

        private void RestoreConvictEnding(ConvictEndingReplayLease lease)
        {
            if (settlementPending || settlementFinalized) return;
            try
            {
                if (lease.Controller != null && lease.Controller.gameObject != null)
                    BraveTime.ClearMultiplier(lease.Controller.gameObject);
            }
            catch (Exception error) { LogBoth("convict ending time-scale restore failed: " + error.Message); }
            // The ending hides the players for the drive and forces NoInput for boarding; an abort
            // that stops between those beats must not leave the client unable to move or see itself.
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null) return;
            if (gm.AllPlayers != null)
            {
                for (int i = 0; i < gm.AllPlayers.Length; i++)
                {
                    PlayerController player = gm.AllPlayers[i];
                    if (player == null) continue;
                    player.ClearInputOverride("past");
                    player.ClearInputOverride("time tube");
                }
            }
            for (int i = 0; i < lease.InputOwned.Count; i++)
            {
                PlayerController player = lease.InputOwned[i];
                if (player == null) continue;
                if (player.CurrentInputState == PlayerInputState.NoInput)
                    player.CurrentInputState = PlayerInputState.AllInput;
                player.ForceStopDodgeRoll();
            }
            for (int i = 0; i < lease.VisibilityOwned.Count; i++)
            {
                PlayerController player = lease.VisibilityOwned[i];
                if (player != null && !player.IsVisible) player.IsVisible = true;
            }
            if (gm.MainCameraController != null && lease.CameraOwned)
            {
                if (!lease.CameraManual) gm.MainCameraController.StartTrackingPlayer();
                gm.MainCameraController.OverridePosition = lease.CameraOverride;
                gm.MainCameraController.SetManualControl(lease.CameraManual, false);
            }
            if (lease.CreditsSeen)
            {
                gm.PreventPausing = lease.PreventPausing;
                TimeTubeCreditsController.IsTimeTubing = false;
            }
            if (lease.FreezeSeen && Pixelator.Instance != null) Pixelator.Instance.ClearFreezeFrame();
        }

        private void ClearConvictReplays()
        {
            convictEndingMoveNextDepth = 0;
            ConvictEndingReplayLease lease = convictEndingReplay;
            if (lease == null) return;
            if (lease.Finished)
            {
                RestoreConvictEnding(lease);
                convictEndingLease.ReleaseCurrent();
                return;
            }
            lease.Driver.Abort();
            if (lease.Coroutine != null) StopCoroutine(lease.Coroutine);
            FinishConvictEndingReplay(lease, BossNativePresentationDriver.Exit.Aborted);
            convictEndingLease.ReleaseCurrent();
            terminalReplaySettlement.ClearReplayAbort();
        }
    }
}
