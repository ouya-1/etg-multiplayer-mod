// #112 Robot Past (BossFinalRobot) native observer. Read-only: never changes product behaviour
// except flipping the native `RobotPastController.InstantBossFight` switch, which the original game
// itself exposes and which this fixture uses to skip the authored opening cutscene.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation RobotObservation = new BossPresentationFixtureObservation();

    private bool RobotInstantFightForced;
    private string RobotLastError = "-";
    private AIActor RobotBoss;
    private AIActor RobotReplica;

    // N1 body / N4 death
    private int RobotDeathClipFrames;
    private readonly HashSet<string> RobotClips = new HashSet<string>();
    private string RobotLastClip = "-";
    private bool RobotBodyGone;
    private int RobotBodyGoneFrames;

    // N2 ending chain
    private bool RobotFreezeSeen;
    private bool RobotTimeTubeSeen;
    private bool RobotTimeTubeFinished;
    private bool RobotVictoryPageSeen;
    private bool RobotVictorySettlement;
    private bool RobotTimeScaleRestored;
    private bool RobotLocalKilledPast;

    // N3 screen effects
    private bool RobotFadeSeen;
    private float RobotFadeMin = 1f;
    private float RobotFadeMax = 1f;
    private bool RobotShakeSeen;
    private bool RobotZeroScaleSeen;

    // N5 audio / music
    private bool RobotMusicStarted;
    private bool RobotMusicStopped;
    private int RobotBossSoundEvents;

    // Client-side replica identity, keyed by the host-allocated wire id (never GetInstanceID).
    private string RobotReplicaState = "-";

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-robot-past-room", issue = 112,
            bossGuid = "880bbe4ce1014740ba6b4e2ea521e49d", targetFloor = 0,
            routeKind = "past-scene", scene = "fs_robot", expectedRoom = "fs_robot",
            observationSeconds = RobotObservationBudgetSeconds()
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveRobotPresentation(room); },
        RobotObservation,
        null,
        null,
        // #112：原生开场在 `RobotPastController.Start()` 里读 `InstantBossFight`
        // （decompiled/RobotPastController.cs:87）。这个 tick 在 Start 之前就跑。
        delegate(RealPlayProbe probe) { probe.TickRobotNativeEntry(); },
        delegate(RealPlayProbe probe) { return probe.RobotNativeEntryDone(); });
    }

    private bool RobotEntryReported;

    private void TickRobotNativeEntry()
    {
        RobotPastController controller = UnityEngine.Object.FindObjectOfType<RobotPastController>();
        if (controller == null) return;
        if (!controller.InstantBossFight)
        {
            controller.InstantBossFight = true;
            if (!RobotEntryReported)
            {
                RobotEntryReported = true;
                BossFixtureLogBoth("ROBOT-INSTANT set=1 controller=" + controller.gameObject.name
                    + " overrides=[" + BossFixtureInputOverrideKeys() + "]");
            }
        }
    }

    // 与 #108 同理：`fs_robot` 的输入覆盖在场景期间一直挂着，不能用「输入交还」当开场终点。
    private bool RobotNativeEntryDone()
    {
        return RobotBoss != null || BossFixtureFindPastBossStrict() != null;
    }

    private static float RobotObservationBudgetSeconds()
    {
        string raw = null;
        string[] argv = Environment.GetCommandLineArgs();
        for (int i = 0; i < argv.Length - 1; i++)
            if (string.Equals(argv[i], "-etgm-boss-presentation-seconds", StringComparison.OrdinalIgnoreCase))
            {
                raw = argv[i + 1];
                break;
            }
        int parsed;
        if (!string.IsNullOrEmpty(raw)
            && int.TryParse(raw, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out parsed)
            && parsed > 0)
            return parsed;
        return 120f;
    }

    // The original game exposes `InstantBossFight` on `RobotPastController`
    // (decompiled/RobotPastController.cs:8, used at :48 to skip the opening). The prefab ships it as 0
    // (UnityPy 直读 dungeons/EndingRoom_Robot). Setting it before the controller's Start() runs is the
    // same thing the game itself does for its own shortcut, so the fixture is not inventing a path.
    private void RobotForceInstantBossFight()
    {
        if (RobotInstantFightForced) return;
        RobotPastController controller = UnityEngine.Object.FindObjectOfType<RobotPastController>();
        if (controller == null) return;
        controller.InstantBossFight = true;
        RobotInstantFightForced = true;
        BossFixtureLogBoth("PILOT-INSTANT forced=1 controller=" + controller.gameObject.name);
    }

    private IEnumerator ObserveRobotPresentation(RoomHandler room)
    {
        RobotForceInstantBossFight();
        float untilForCombat = Time.realtimeSinceStartup + 420f;
        while (RobotBoss == null && Time.realtimeSinceStartup < untilForCombat && BossFixtureProblem == null)
        {
            RobotForceInstantBossFight();
            RobotFindBosses();
            yield return null;
        }
        BossFixtureLogBoth("PILOT-OBSERVE boss=" + (RobotBoss == null ? "-" : RobotBoss.name)
            + " instantForced=" + (RobotInstantFightForced ? 1 : 0) + " role=" + role);

        float until = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float nextHeartbeat = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            RobotFindBosses();
            RobotSampleBody();
            RobotSampleEffects();
            if (Time.realtimeSinceStartup >= nextHeartbeat)
            {
                nextHeartbeat = Time.realtimeSinceStartup + 10f;
                BossFixtureLogBoth("PILOT-OBSERVE heartbeat death=" + RobotDeathClipFrames
                    + " gone=" + (RobotBodyGone ? 1 : 0) + " clips=[" + RobotJoin(RobotClips) + "]"
                    + " freeze=" + (RobotFreezeSeen ? 1 : 0) + " credits=" + (RobotTimeTubeSeen ? 1 : 0)
                    + " settlement=" + (RobotVictorySettlement ? 1 : 0));
            }
            if (RobotVictorySettlement) break;
            yield return null;
        }
        RobotSampleBody();
        RobotWriteVerdict();
    }

    private void RobotFindBosses()
    {
        if (role == "A")
        {
            if (RobotBoss != null && RobotBoss.gameObject != null) return;
            RobotBoss = BossFixtureFindPastBossStrict();
            return;
        }
        if (RobotReplica != null && RobotReplica.gameObject != null) return;
        RobotReplica = BossFixtureFindReplicaBoss();
    }

    private void RobotSampleBody()
    {
        AIActor actor = role == "A" ? RobotBoss : RobotReplica;
        if (actor == null)
        {
            if (role == "A" && RobotDeathClipFrames > 0) { RobotBodyGone = true; }
            return;
        }
        try
        {
            tk2dSpriteAnimator animator = actor.sprite == null ? null
                : actor.sprite.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.CurrentClip != null && !String.IsNullOrEmpty(animator.CurrentClip.name))
            {
                RobotLastClip = animator.CurrentClip.name;
                if (RobotClips.Count < 64) RobotClips.Add(RobotLastClip);
                bool dead = actor.healthHaver != null && !actor.healthHaver.IsAlive;
                if (dead && RobotLastClip.IndexOf("death", StringComparison.OrdinalIgnoreCase) >= 0)
                    RobotDeathClipFrames++;
                else if (dead && RobotLastClip.IndexOf("die", StringComparison.OrdinalIgnoreCase) >= 0)
                    RobotDeathClipFrames++;
            }
        }
        catch (Exception error) { RobotLastError = "body:" + error.GetType().Name; }

        try
        {
            IDictionary enemies = Field<IDictionary>("enemyStates");
            if (enemies != null && RobotReplica != null)
            {
                foreach (DictionaryEntry entry in enemies)
                {
                    object state = entry.Value;
                    if (state == null) continue;
                    if (!ReferenceEquals(MineflayerMember(state, "actor"), RobotReplica)) continue;
                    RobotReplicaState = "id=" + Convert.ToInt32(entry.Key, System.Globalization.CultureInfo.InvariantCulture);
                    break;
                }
            }
        }
        catch (Exception) { }
    }

    private void RobotSampleEffects()
    {
        try
        {
            if (Pixelator.Instance != null)
            {
                float fade = Pixelator.Instance.fade;
                if (fade < RobotFadeMin) RobotFadeMin = fade;
                if (fade > RobotFadeMax) RobotFadeMax = fade;
                if (RobotDeathClipFrames > 0 && fade < 0.98f) RobotFadeSeen = true;
            }
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            if (camera != null && camera.ScreenShakeVector.sqrMagnitude > 0.000001f) RobotShakeSeen = true;
        }
        catch (Exception) { }
        if (Time.timeScale == 0f) RobotZeroScaleSeen = true;
        if (TimeTubeCreditsController.IsTimeTubing) RobotTimeTubeSeen = true;
    }

    private static string RobotJoin(HashSet<string> set)
    {
        string[] items = new string[set.Count];
        set.CopyTo(items);
        return String.Join(",", items);
    }

    private void RobotWriteVerdict()
    {
        bool body = RobotDeathClipFrames > 0;
        bool retired = role == "A" ? RobotBodyGone : (RobotReplica == null || RobotReplica.gameObject == null);
        RobotObservation.N1 = body ? "observed:death-clip-family" : "INCOMPLETE(robot-death-clip-not-observed)";
        RobotObservation.N2 = RobotTimeTubeSeen
            ? (RobotVictorySettlement ? "observed:credits-and-settlement" : "observed:credits-start")
            : "INCOMPLETE(credits-not-reached)";
        RobotObservation.N3 = "fadeSeen=" + RobotFadeSeen
            + " fadeMin=" + RobotFadeMin.ToString("0.00") + " fadeMax=" + RobotFadeMax.ToString("0.00")
            + " shakeSeen=" + RobotShakeSeen + " zeroScaleSeen=" + RobotZeroScaleSeen
            + " freezeSeen=" + RobotFreezeSeen;
        RobotObservation.N4 = retired
            ? (role == "A" ? "observed:native-body-retired" : "observed:replica-retired")
            : (role == "A" ? "INCOMPLETE(native-body-still-alive)" : "INCOMPLETE(replica-still-alive)");
        RobotObservation.N5 = "musicStarted=" + RobotMusicStarted + " musicStopped=" + RobotMusicStopped
            + " bossSoundEvents=" + RobotBossSoundEvents;
        RobotObservation.status = body && RobotTimeTubeSeen
            ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(robot-native-observation)";
        RobotObservation.notes = "lastClip=" + RobotLastClip + " clips=[" + RobotJoin(RobotClips) + "]"
            + " replica=" + RobotReplicaState + " instantForced=" + (RobotInstantFightForced ? 1 : 0)
            + " error=" + RobotLastError;
        BossFixtureLogBoth("PILOT-OBSERVE status=" + RobotObservation.status
            + " deathFrames=" + RobotDeathClipFrames + " credits=" + (RobotTimeTubeSeen ? 1 : 0));
        BossFixtureObserverFinalized++;
    }
}
