using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #110 Hunter Past. BossFinalGuideDeathController.OnBossDeath also kills Dr. Wolf, and its
        // tail enters GuidePastController.OnBossKilled. Neither authority action belongs on a replica.
        // The client plays the authored death show, then runs the native HandleBossKilled visual
        // coroutine with only its three persistence calls fenced (GuidePastController.cs:268-337).
        private sealed class GuideDeathReplayTailState
        {
            internal long guideDeathShows;
            internal long guideEndingRefusals;
            internal long guideReplayCompletions;
            internal bool guideReplayHooksInstalled;
            internal long guideCombatReveals;
            internal long guideClientDogSkips;
            internal long guideClientLocalDogs;
            internal long guideEndingReplays;
            internal long guideEndingAuthorityWritesBlocked;
            internal long guideEndingAborted;
        }

        private readonly GuideDeathReplayTailState guideDeathReplayTailState = new GuideDeathReplayTailState();

        private sealed class GuideEndingReplayLease
        {
            public GuidePastController Controller;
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
        }

        // StartGuideEndingReplay admits only a client with an empty slot before preparing the driver.
        private sealed class GuideEndingReplayLeaseCore
        {
            private GuideEndingReplayLease guideEndingReplay;
            internal GuideEndingReplayLease Current { get { return guideEndingReplay; } }

            internal void StartPrepared(EtgMultiplayerPlugin plugin, GuideEndingReplayLease lease)
            {
                // StartCoroutine may advance the iterator immediately; it must see its own lease.
                guideEndingReplay = lease;
                plugin.guideDeathReplayTailState.guideEndingReplays++;
                lease.Coroutine = plugin.StartCoroutine(plugin.RunGuideEndingReplay(lease));
            }

            internal void AbortIfCurrent(GuideEndingReplayLease lease)
            {
                if (guideEndingReplay == lease) ReleaseCurrent();
            }

            internal void ReleaseCurrent()
            {
                guideEndingReplay = null;
            }
        }

        private readonly GuideEndingReplayLeaseCore guideEndingLease = new GuideEndingReplayLeaseCore();
        private GuideEndingReplayLease guideEndingReplay { get { return guideEndingLease.Current; } }
        private int guideEndingMoveNextDepth;
        private long guideEndingCompleted;
        private static readonly MethodInfo GuideEndingRoutine = typeof(GuidePastController).GetMethod(
            "HandleBossKilled", BindingFlags.Instance | BindingFlags.NonPublic);

        private void InstallGuideReplayHooks(Harmony harmony)
        {
            MethodInfo ending = AccessTools.Method(typeof(GuidePastController), "OnBossKilled");
            if (ending == null || GuideEndingRoutine == null)
                throw new MissingMethodException("GuidePastController.OnBossKilled/HandleBossKilled");
            harmony.Patch(ending, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "GuideClientEndingPrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "SetFlag",
                new Type[] { typeof(GungeonFlags), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GuideClientFlagWritePrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "SetCharacterSpecificFlag",
                new Type[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GuideClientCharacterFlagWritePrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "RegisterStatChange",
                new Type[] { typeof(TrackedStats), typeof(float) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GuideClientStatWritePrefix"));
            MethodInfo dog = AccessTools.Method(typeof(GuidePastController), "HandleDogGoingNuts");
            if (dog == null) throw new MissingMethodException("GuidePastController.HandleDogGoingNuts");
            harmony.Patch(dog, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "GuideClientDogPrefix"));
            guideDeathReplayTailState.guideReplayHooksInstalled = true;
        }

        // Outside a synchronous client replay MoveNext, no client may enter the native Past ending.
        public static bool GuideClientEndingPrefix(GuidePastController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient) return true;
            if (plugin.guideEndingMoveNextDepth != 0 && plugin.guideEndingReplay != null) return false;
            plugin.guideDeathReplayTailState.guideEndingRefusals++;
            plugin.LogBoth("guide client ending refused: persistent Past state is host owned; refusals="
                + plugin.guideDeathReplayTailState.guideEndingRefusals);
            return false;
        }

        // GuidePastController.HandleDogGoingNuts opens with m_dog.ClearPath() on a dog taken from
        // m_guide.companions[0] and never re-checks it (GuidePastController.cs:155-166). A client's
        // dog is a companion-wire proxy, not an entry in PlayerController.companions, so that first
        // dereference throws NullReferenceException inside the scene's own cutscene and aborts every
        // client Past run before the boss intro. Run the authored beat only when the object it will
        // dereference actually exists; otherwise leave the dog to the companion wire, whose records
        // already carry the host's circling to the proxy on this end.
        private static readonly FieldInfo GuideDogField = typeof(GuidePastController).GetField(
            "m_dog", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo GuidePlayerField = typeof(GuidePastController).GetField(
            "m_guide", BindingFlags.Instance | BindingFlags.NonPublic);

        public static bool GuideClientDogPrefix(GuidePastController __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient) return true;
            if (GuideDogAvailable(__instance))
            {
                plugin.guideDeathReplayTailState.guideClientLocalDogs++;
                plugin.LogBoth("guide client dog beat runs locally: local companion present count="
                    + plugin.guideDeathReplayTailState.guideClientLocalDogs);
                return true;
            }
            plugin.guideDeathReplayTailState.guideClientDogSkips++;
            plugin.LogBoth("guide client dog beat skipped: no local companion dog; companion wire owns "
                + "its motion, skips=" + plugin.guideDeathReplayTailState.guideClientDogSkips);
            __result = GuideClientDogSkipped();
            return false;
        }

        private static IEnumerator GuideClientDogSkipped()
        {
            yield break;
        }

        // The native coroutine requires all three: the dog, its behaviorSpeculator and its
        // MovementSpeed. Answer for exactly those, not for "a companion exists".
        private static bool GuideDogAvailable(GuidePastController controller)
        {
            if ((UnityEngine.Object)controller == null) return false;
            try
            {
                AIActor dog = GuideDogField == null ? null : GuideDogField.GetValue(controller) as AIActor;
                if ((UnityEngine.Object)dog == null && GuidePlayerField != null)
                {
                    PlayerController guide = GuidePlayerField.GetValue(controller) as PlayerController;
                    if (guide != null && guide.companions != null && guide.companions.Count > 0)
                        dog = guide.companions[0];
                }
                return (UnityEngine.Object)dog != null && (UnityEngine.Object)dog.behaviorSpeculator != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private bool GuideAuthorityWriteActive
        {
            get { return IsClient && guideEndingMoveNextDepth != 0 && guideEndingReplay != null; }
        }

        private void NoteGuideAuthorityWrite(string name)
        {
            guideDeathReplayTailState.guideEndingAuthorityWritesBlocked++;
            LogBoth("guide client ending authority write blocked: " + name
                + " writes=" + guideDeathReplayTailState.guideEndingAuthorityWritesBlocked);
        }

        public static bool GuideClientFlagWritePrefix(GungeonFlags flag)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.GuideAuthorityWriteActive) return true;
            plugin.NoteGuideAuthorityWrite("SetFlag:" + flag);
            return false;
        }

        public static bool GuideClientCharacterFlagWritePrefix(PlayableCharacters character,
            CharacterSpecificGungeonFlags flag)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.GuideAuthorityWriteActive) return true;
            plugin.NoteGuideAuthorityWrite("SetCharacterSpecificFlag:" + character + ":" + flag);
            return false;
        }

        public static bool GuideClientStatWritePrefix(TrackedStats stat)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.GuideAuthorityWriteActive) return true;
            plugin.NoteGuideAuthorityWrite("RegisterStatChange:" + stat);
            return false;
        }

        // GuidePastController.Start hides an inactive boss whose native IntroDoer does not clear
        // IsGone when its specific drop is skipped. Restore collision only after the generic driver
        // finishes, never while the scene deliberately hides its actors.
        private void RevealGuideCombatActor(AIActor actor)
        {
            if (IsClient || !sessionStarted || actor == null
                || actor.GetComponent<BossFinalGuideDeathController>() == null
                || actor.healthHaver == null || actor.healthHaver.IsDead
                || actor.State != AIActor.ActorState.Normal || actor.specRigidbody == null) return;
            GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>();
            bool driverFinished = intro != null && BossIntroRunning != null
                && !(bool)BossIntroRunning.GetValue(intro);
            if (!driverFinished) return;
            if (!actor.IsGone && actor.specRigidbody.CollideWithOthers) return;
            actor.IsGone = false;
            actor.specRigidbody.CollideWithOthers = true;
            guideDeathReplayTailState.guideCombatReveals++;
            LogBoth("guide combat revealed after native intro: gone=0 collide=1 reveals="
                + guideDeathReplayTailState.guideCombatReveals);
        }

        private void ReplayGuideDeathShow(AIActor actor, Component controller, int token)
        {
            if (!IsClient) throw new InvalidOperationException("Guide replay is a client replica path");
            if (!guideDeathReplayTailState.guideReplayHooksInstalled)
                throw new InvalidOperationException("Guide client ending authority guard is not installed");
            if (actor != null && actor.healthHaver != null)
            {
                MethodInfo entry = AccessTools.Method(typeof(BossFinalGuideDeathController), "OnBossDeath");
                if (entry != null) actor.healthHaver.OnPreDeath -=
                    (Action<Vector2>)Delegate.CreateDelegate(typeof(Action<Vector2>), controller, entry);
            }
            EnemyDeathPlayback playback = new EnemyDeathPlayback { body = actor.gameObject,
                routine = ReplayGuideDeathShowRoutine(actor, controller, token) };
            activeEnemyDeaths.Add(token, playback);
            StartCoroutine(playback.routine);
        }

        private IEnumerator ReplayGuideDeathShowRoutine(AIActor actor, Component controller, int token)
        {
            guideDeathReplayTailState.guideDeathShows++;
            bool clipStarted = false;
            try
            {
                if (actor != null && actor.aiAnimator != null)
                {
                    actor.aiAnimator.enabled = true;
                    if (actor.spriteAnimator != null) actor.spriteAnimator.enabled = true;
                    if (actor.aiAnimator.ChildAnimator != null)
                        actor.aiAnimator.ChildAnimator.gameObject.SetActive(false);
                    clipStarted = actor.aiAnimator.PlayUntilCancelled("death", suppressHitStates: true);
                }
                if (!clipStarted && actor != null && actor.spriteAnimator != null)
                {
                    actor.spriteAnimator.enabled = true;
                    actor.spriteAnimator.Play("death");
                }
            }
            catch (Exception error)
            {
                LogBoth("guide client death: could not start death clip: " + error.Message);
            }
            LogBoth("guide client death show: token=" + token + " clipStarted=" + (clipStarted ? 1 : 0)
                + " shows=" + guideDeathReplayTailState.guideDeathShows);
            // Let Unity render the newly selected clip before any observer or wait samples it.
            yield return null;
            float deadline = Time.unscaledTime + 6f;
            bool clipSeen = false;
            while (actor != null && actor.gameObject != null && Time.unscaledTime < deadline)
            {
                // The AIAnimator state is "death"; the underlying tk2d root clip is named "die".
                bool playing = false;
                try { playing = actor.aiAnimator != null && actor.aiAnimator.IsPlaying("death"); }
                catch (Exception) { }
                if (!playing) break;
                clipSeen = true;
                yield return null;
            }
            if (!clientEndingReplayAborted && actor != null && actor.gameObject != null)
            {
                float holdUntil = Time.unscaledTime + 1f;
                while (!clientEndingReplayAborted && Time.unscaledTime < holdUntil && actor != null && actor.gameObject != null)
                    yield return null;
                try { if (!clientEndingReplayAborted) Pixelator.Instance.FadeToColor(2f, Color.white); }
                catch (Exception error) { LogBoth("guide client death: white fade failed: " + error.Message); }
                float fadeUntil = Time.unscaledTime + 2f;
                while (!clientEndingReplayAborted && Time.unscaledTime < fadeUntil && actor != null && actor.gameObject != null)
                    yield return null;
            }
            guideDeathReplayTailState.guideReplayCompletions++;
            LogBoth("guide client death show complete: token=" + token + " clipSeen=" + (clipSeen ? 1 : 0)
                + " completions=" + guideDeathReplayTailState.guideReplayCompletions
                + " endingRefusals=" + guideDeathReplayTailState.guideEndingRefusals);
            RetireBossBody(actor, token, RetiringVisualReason.ClipDone);
            GuidePastController past = UnityEngine.Object.FindObjectOfType<GuidePastController>();
            if (past == null) LogBoth("guide client ending unavailable: GuidePastController missing");
            else StartGuideEndingReplay(past);
        }

        private void StartGuideEndingReplay(GuidePastController controller)
        {
            if (!IsClient || clientEndingReplayAborted || victorySettlementRequested
                || controller == null || guideEndingReplay != null) return;
            if (GuideEndingRoutine == null) throw new MissingMethodException("GuidePastController.HandleBossKilled");
            GuideEndingReplayLease lease = new GuideEndingReplayLease { Controller = controller };
            GameManager gm = GameManager.Instance;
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
                routine = GuideEndingRoutine.Invoke(controller, null) as IEnumerator;
                if (routine == null) throw new MissingMethodException("GuidePastController.HandleBossKilled");
            }
            catch (Exception error)
            {
                LogBoth("guide client native ending replay start failed: " + error);
                return;
            }
            // `HandleBossKilled` yields `StartCoroutine(ttcc.HandleTimeTubeCredits(...))`
            // (GuidePastController.cs:327). Unity owns that child coroutine and the parent cannot
            // MoveNext until it ends, so the watchdog must not read its silence as a stall. The
            // overall budget still bounds it.
            lease.Driver = new BossNativePresentationDriver(routine,
                () => controller != null && controller.gameObject != null,
                () => Time.unscaledTime, () => Time.timeScale,
                instruction => lease.UnityResumed && ReferenceEquals(lease.ResumedInstruction, instruction),
                180f, 900f, instruction => instruction is Coroutine);
            guideEndingLease.StartPrepared(this, lease);
            LogBoth("guide client native ending replay started: writes=host-only replay=" + guideDeathReplayTailState.guideEndingReplays);
        }

        private IEnumerator RunGuideEndingReplay(GuideEndingReplayLease lease)
        {
            try
            {
                if (!AdvanceGuideEnding(lease)) yield break;
                while (!lease.Finished)
                {
                    object pending = lease.Driver.Current;
                    lease.ResumedInstruction = pending;
                    lease.UnityResumed = false;
                    // The freeze-frame segment sets BraveTime to zero. Preserve its wall-clock waits;
                    // native INVARIANT_DELTA_TIME null-yield loops still run at their authored rate.
                    yield return GuideUnscaledWait(pending);
                    lease.UnityResumed = true;
                    if (lease.Finished) yield break;
                    if (!AdvanceGuideEnding(lease)) yield break;
                }
            }
            finally
            {
                guideEndingMoveNextDepth = 0;
                FinishGuideEndingReplay(lease, lease.Driver.Result);
            }
        }

        private bool AdvanceGuideEnding(GuideEndingReplayLease lease)
        {
            guideEndingMoveNextDepth = 1;
            bool running;
            try { running = lease.Driver.Tick(); }
            finally { guideEndingMoveNextDepth = 0; }
            ObserveGuideEnding(lease);
            return running;
        }

        private static object GuideUnscaledWait(object pending)
        {
            WaitForSeconds scaled = pending as WaitForSeconds;
            if (scaled == null) return pending;
            FieldInfo seconds = typeof(WaitForSeconds).GetField("m_Seconds",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (seconds == null) return pending;
            float duration = (float)seconds.GetValue(scaled);
            return duration > 0f ? new WaitForSecondsRealtime(duration) : null;
        }

        private void ObserveGuideEnding(GuideEndingReplayLease lease)
        {
            // Observation runs from TickGuideReplays too, which can outlive the scene's manager during
            // teardown; reading Instance there would instantiate a temporary GameManager.
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (Time.timeScale == 0f) lease.FreezeSeen = true;
            if (TimeTubeCreditsController.IsTimeTubing) lease.CreditsSeen = true;
            if (gm == null || gm.MainCameraController == null) return;
            CameraController camera = gm.MainCameraController;
            if (camera.ManualControl && camera.OverridePosition != lease.CameraOverride)
                lease.CameraOwned = true;
        }

        // This monitor never advances a pending native yield. It bounds a broken conversation,
        // missing controller or stalled credits even if the owning coroutine cannot resume.
        private void TickGuideReplays()
        {
            GuideEndingReplayLease lease = guideEndingReplay;
            if (lease == null || lease.Finished || lease.Driver == null) return;
            ObserveGuideEnding(lease);
            if (!lease.Driver.Tick(allowAdvance: false))
                FinishGuideEndingReplay(lease, lease.Driver.Result);
        }

        private void FinishGuideEndingReplay(GuideEndingReplayLease lease,
            BossNativePresentationDriver.Exit exit)
        {
            if (lease == null || lease.Finished) return;
            lease.Finished = true;
            guideEndingMoveNextDepth = 0;
            bool completed = exit == BossNativePresentationDriver.Exit.Completed && lease.NativeVictoryReached;
            if (completed) TryCompleteClientVictory();
            else
            {
                guideEndingLease.AbortIfCurrent(lease);
                guideDeathReplayTailState.guideEndingAborted++;
                RestoreGuideEnding(lease);
                terminalReplaySettlement.AbortReplay();
                TryCompleteClientVictory();
            }
            LogBoth("guide client native ending replay finished: exit=" + exit
                + " steps=" + lease.Driver.Steps + " settlement=" + (victorySettlementRequested ? 1 : 0)
                + " blockedWrites=" + guideDeathReplayTailState.guideEndingAuthorityWritesBlocked
                + " completed=" + guideEndingCompleted + " aborted=" + guideDeathReplayTailState.guideEndingAborted
                + (lease.Driver.Error == null ? "" : " error=" + lease.Driver.Error.Message));
        }

        private void RestoreGuideEnding(GuideEndingReplayLease lease)
        {
            if (settlementPending || settlementFinalized) return;
            try
            {
                if (lease.Controller != null && lease.Controller.gameObject != null)
                    BraveTime.ClearMultiplier(lease.Controller.gameObject);
            }
            catch (Exception error) { LogBoth("guide ending time-scale restore failed: " + error.Message); }
            // ClearGuideReplays runs from ClearBossState, which OnDestroy reaches while the scene is
            // tearing down. GameManager.Instance does not merely read there: with no live instance it
            // instantiates `_GameManager(temp)` and runs Awake (GameManager.cs:351-370), which starts
            // the Steam platform interface a second time and throws "Tried to Initialize the SteamAPI
            // twice in one session". Restoring state is only meaningful while a real manager exists.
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

        private void ClearGuideReplays()
        {
            guideEndingMoveNextDepth = 0;
            GuideEndingReplayLease lease = guideEndingReplay;
            if (lease == null) return;
            if (lease.Finished)
            {
                RestoreGuideEnding(lease);
                guideEndingLease.ReleaseCurrent();
                return;
            }
            lease.Driver.Abort();
            if (lease.Coroutine != null) StopCoroutine(lease.Coroutine);
            FinishGuideEndingReplay(lease, BossNativePresentationDriver.Exit.Aborted);
            guideEndingLease.ReleaseCurrent();
            terminalReplaySettlement.ClearReplayAbort();
        }
    }
}
