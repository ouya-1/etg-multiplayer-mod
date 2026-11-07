// #108 Pilot Past (BossFinalMarine) native observer. Read-only: never changes product behaviour
// except flipping the native `PilotPastController.InstantBossFight` switch, which the original game
// itself exposes and which this fixture uses to skip the authored opening cutscene.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation PilotObservation = new BossPresentationFixtureObservation();

    private bool PilotInstantFightForced;
    private string PilotLastError = "-";
    private AIActor PilotBoss;
    private AIActor PilotReplica;
    private bool PilotEntryReported;

    // N1 body / N4 death
    private int PilotDeathClipFrames;
    private readonly HashSet<string> PilotClips = new HashSet<string>();
    private string PilotLastClip = "-";
    private bool PilotBodyGone;
    private int PilotBodyGoneFrames;

    // N2 ending chain
    private bool PilotFreezeSeen;
    private bool PilotTimeTubeSeen;
    private bool PilotTimeTubeFinished;
    private bool PilotVictoryPageSeen;
    private bool PilotVictorySettlement;
    private bool PilotTimeScaleRestored;
    private bool PilotLocalKilledPast;

    // N3 screen effects
    private bool PilotFadeSeen;
    private float PilotFadeMin = 1f;
    private float PilotFadeMax = 1f;
    private bool PilotShakeSeen;
    private bool PilotZeroScaleSeen;

    // N5 audio / music
    private bool PilotMusicStarted;
    private bool PilotMusicStopped;
    private int PilotBossSoundEvents;

    // Client-side replica identity, keyed by the host-allocated wire id (never GetInstanceID).
    private string PilotReplicaState = "-";

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-pilot-past-room", issue = 108,
            bossGuid = "b98b10fca77d469e80fb45f3c5badec5", targetFloor = 0,
            routeKind = "past-scene", scene = "fs_pilot", expectedRoom = "fs_pilot",
            observationSeconds = PilotObservationBudgetSeconds()
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObservePilotPresentation(room); },
        PilotObservation,
        null,
        null,
        // #108：原生开场在 `PilotPastController.Start()` 里读 `InstantBossFight`
        // （decompiled/PilotPastController.cs:36-65）。这个 tick 在 Start 之前就跑，
        // 所以在这里置位才来得及；放到 observer 协程里就太晚了。
        delegate(RealPlayProbe probe) { probe.TickPilotNativeEntry(); },
        delegate(RealPlayProbe probe) { return probe.PilotNativeEntryDone(); });
    }

    private static float PilotObservationBudgetSeconds()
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

    // The original game exposes `InstantBossFight` on `PilotPastController`
    // (decompiled/PilotPastController.cs:8, used at :48 to skip the opening). The prefab ships it as 0
    // (UnityPy 直读 dungeons/EndingRoom_Pilot). Setting it before the controller's Start() runs is the
    // same thing the game itself does for its own shortcut, so the fixture is not inventing a path.
    private void PilotForceInstantBossFight()
    {
        if (PilotInstantFightForced) return;
        PilotPastController controller = UnityEngine.Object.FindObjectOfType<PilotPastController>();
        if (controller == null) return;
        controller.InstantBossFight = true;
        PilotInstantFightForced = true;
        BossFixtureLogBoth("PILOT-INSTANT forced=1 controller=" + controller.gameObject.name);
    }

    // #108：`fs_pilot` 的原生开场由 `PilotPastController.Start()` 驱动，它在
    // `Dungeon.IsGenerating` 之后立刻读 `InstantBossFight`（decompiled/PilotPastController.cs:36-48）。
    // 原版自己用这个开关跳过 HegemonyShip 飞入；我们复用它，而不是传送或伪造入场。
    // 这段必须在 Start 之前跑到，所以挂在 tick 上（observer 协程开始得太晚）。
    private int PilotInstantSeq;

    private void TickPilotNativeEntry()
    {
        // 每帧都试：控制器可能在 DontDestroyOnLoad 之前就被重建，单次置位会漏。
        PilotPastController controller = UnityEngine.Object.FindObjectOfType<PilotPastController>();
        if (controller == null) return;
        if (!controller.InstantBossFight)
        {
            controller.InstantBossFight = true;
            PilotInstantSeq++;
            if (!PilotEntryReported)
            {
                PilotEntryReported = true;
                BossFixtureLogBoth("PILOT-INSTANT set=1 seq=" + PilotInstantSeq
                    + " controller=" + controller.gameObject.name
                    + " overrides=[" + BossFixtureInputOverrideKeys() + "]");
            }
        }
    }

    // 开场走完的判据不是「输入交还」。2026-11-06 更正：本注释原先写 `UnlockConversation`
    // 不清 `"past"` 覆盖，但源码 `decompiled/PastCameraUtility.cs:7` 就是
    // `ClearInputOverride("past")`——**它会清**。而且 `InstantBossFight` 分支在 `:48` 就
    // `yield break`，根本走不到 `:80` 的 `SetInputOverride("past")`。
    // 所以这一窗 `input=NoInput` 的真实来源仍未归因（可能在 `GenericIntroDoer` 的
    // `"BossIntro"` 覆盖，`:572` 设 / `:858` 清）。判据仍用「Boss 已被 TriggerSequence
    // 推起来」——它不依赖对输入锁来源的猜测。
    // 真正的开场终点是 Boss 已经被 `TriggerSequence` 推起来。
    private bool PilotNativeEntryDone()
    {
        AIActor boss = BossFixtureFindPastBossStrict();
        return PilotBoss != null || boss != null;
    }

    private IEnumerator ObservePilotPresentation(RoomHandler room)
    {
        PilotForceInstantBossFight();
        float untilForCombat = Time.realtimeSinceStartup + 420f;
        while (PilotBoss == null && Time.realtimeSinceStartup < untilForCombat && BossFixtureProblem == null)
        {
            PilotForceInstantBossFight();
            PilotFindBosses();
            yield return null;
        }
        BossFixtureLogBoth("PILOT-OBSERVE boss=" + (PilotBoss == null ? "-" : PilotBoss.name)
            + " instantForced=" + (PilotInstantFightForced ? 1 : 0) + " role=" + role);

        float until = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        float nextHeartbeat = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            PilotFindBosses();
            PilotSampleBody();
            PilotSampleEffects();
            if (Time.realtimeSinceStartup >= nextHeartbeat)
            {
                nextHeartbeat = Time.realtimeSinceStartup + 10f;
                BossFixtureLogBoth("PILOT-OBSERVE heartbeat death=" + PilotDeathClipFrames
                    + " gone=" + (PilotBodyGone ? 1 : 0) + " clips=[" + PilotJoin(PilotClips) + "]"
                    + " freeze=" + (PilotFreezeSeen ? 1 : 0) + " credits=" + (PilotTimeTubeSeen ? 1 : 0)
                    + " settlement=" + (PilotVictorySettlement ? 1 : 0));
            }
            if (PilotVictorySettlement) break;
            yield return null;
        }
        PilotSampleBody();
        PilotWriteVerdict();
    }

    private void PilotFindBosses()
    {
        if (role == "A")
        {
            if (PilotBoss != null && PilotBoss.gameObject != null) return;
            PilotBoss = BossFixtureFindPastBossStrict();
            return;
        }
        if (PilotReplica != null && PilotReplica.gameObject != null) return;
        PilotReplica = BossFixtureFindReplicaBoss();
    }

    private void PilotSampleBody()
    {
        AIActor actor = role == "A" ? PilotBoss : PilotReplica;
        if (actor == null)
        {
            if (role == "A" && PilotDeathClipFrames > 0) { PilotBodyGone = true; }
            return;
        }
        try
        {
            tk2dSpriteAnimator animator = actor.sprite == null ? null
                : actor.sprite.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.CurrentClip != null && !String.IsNullOrEmpty(animator.CurrentClip.name))
            {
                PilotLastClip = animator.CurrentClip.name;
                if (PilotClips.Count < 64) PilotClips.Add(PilotLastClip);
                bool dead = actor.healthHaver != null && !actor.healthHaver.IsAlive;
                if (dead && PilotLastClip.IndexOf("death", StringComparison.OrdinalIgnoreCase) >= 0)
                    PilotDeathClipFrames++;
                else if (dead && PilotLastClip.IndexOf("die", StringComparison.OrdinalIgnoreCase) >= 0)
                    PilotDeathClipFrames++;
            }
        }
        catch (Exception error) { PilotLastError = "body:" + error.GetType().Name; }

        try
        {
            IDictionary enemies = Field<IDictionary>("enemyStates");
            if (enemies != null && PilotReplica != null)
            {
                foreach (DictionaryEntry entry in enemies)
                {
                    object state = entry.Value;
                    if (state == null) continue;
                    if (!ReferenceEquals(MineflayerMember(state, "actor"), PilotReplica)) continue;
                    PilotReplicaState = "id=" + Convert.ToInt32(entry.Key, System.Globalization.CultureInfo.InvariantCulture);
                    break;
                }
            }
        }
        catch (Exception) { }
    }

    private void PilotSampleEffects()
    {
        try
        {
            if (Pixelator.Instance != null)
            {
                float fade = Pixelator.Instance.fade;
                if (fade < PilotFadeMin) PilotFadeMin = fade;
                if (fade > PilotFadeMax) PilotFadeMax = fade;
                if (PilotDeathClipFrames > 0 && fade < 0.98f) PilotFadeSeen = true;
            }
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            if (camera != null && camera.ScreenShakeVector.sqrMagnitude > 0.000001f) PilotShakeSeen = true;
        }
        catch (Exception) { }
        if (Time.timeScale == 0f) PilotZeroScaleSeen = true;
        if (TimeTubeCreditsController.IsTimeTubing) PilotTimeTubeSeen = true;
    }

    private static string PilotJoin(HashSet<string> set)
    {
        string[] items = new string[set.Count];
        set.CopyTo(items);
        return String.Join(",", items);
    }

    private void PilotWriteVerdict()
    {
        bool body = PilotDeathClipFrames > 0;
        bool retired = role == "A" ? PilotBodyGone : (PilotReplica == null || PilotReplica.gameObject == null);
        PilotObservation.N1 = body ? "observed:death-clip-family" : "INCOMPLETE(pilot-death-clip-not-observed)";
        PilotObservation.N2 = PilotTimeTubeSeen
            ? (PilotVictorySettlement ? "observed:credits-and-settlement" : "observed:credits-start")
            : "INCOMPLETE(credits-not-reached)";
        PilotObservation.N3 = "fadeSeen=" + PilotFadeSeen
            + " fadeMin=" + PilotFadeMin.ToString("0.00") + " fadeMax=" + PilotFadeMax.ToString("0.00")
            + " shakeSeen=" + PilotShakeSeen + " zeroScaleSeen=" + PilotZeroScaleSeen
            + " freezeSeen=" + PilotFreezeSeen;
        PilotObservation.N4 = retired
            ? (role == "A" ? "observed:native-body-retired" : "observed:replica-retired")
            : (role == "A" ? "INCOMPLETE(native-body-still-alive)" : "INCOMPLETE(replica-still-alive)");
        PilotObservation.N5 = "musicStarted=" + PilotMusicStarted + " musicStopped=" + PilotMusicStopped
            + " bossSoundEvents=" + PilotBossSoundEvents;
        PilotObservation.status = body && PilotTimeTubeSeen
            ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(pilot-native-observation)";
        PilotObservation.notes = "lastClip=" + PilotLastClip + " clips=[" + PilotJoin(PilotClips) + "]"
            + " replica=" + PilotReplicaState + " instantForced=" + (PilotInstantFightForced ? 1 : 0)
            + " error=" + PilotLastError;
        BossFixtureLogBoth("PILOT-OBSERVE status=" + PilotObservation.status
            + " deathFrames=" + PilotDeathClipFrames + " credits=" + (PilotTimeTubeSeen ? 1 : 0));
        BossFixtureObserverFinalized++;
    }
}
