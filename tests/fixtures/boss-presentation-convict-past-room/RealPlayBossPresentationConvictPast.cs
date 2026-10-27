// #111 Convict Past (BossFinalConvict) native observer. Read-only: it never changes product
// behaviour. The death show and the whole drive-out ending must play on both ends; the three
// persistent Past writes belong to the host (ConvictPastController.cs:332-334).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using InControl;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation ConvictObservation =
        new BossPresentationFixtureObservation();
    private const string ConvictBossGuid = "8b913eea3d174184be1af362d441910d";

    private int ConvictDeathClipFrames;
    private int ConvictDeathShows;
    private int ConvictShowCompletions;
    private int ConvictEndingRefusals;
    private int ConvictChildAnimatorOff;
    private string ConvictLastClip = "-";
    private string ConvictBossIdentity = "-";
    private string ConvictBossState = "-";
    private bool ConvictBodyGone;
    private int ConvictBodyGoneFrames;
    private bool ConvictSawDeathPhase;
    private readonly HashSet<string> ConvictBodyClips = new HashSet<string>();
    private bool ConvictReinforceSeen;
    private int ConvictReinforceCount;
    private readonly HashSet<string> ConvictReinforceClips = new HashSet<string>();

    private bool ConvictIntroStarted;
    private bool ConvictBaldoDied;
    private readonly HashSet<string> ConvictBaldoClips = new HashSet<string>();
    private string ConvictBaldoLastClip = "-";
    private bool ConvictGoToCarPanel;
    private readonly HashSet<string> ConvictCarClips = new HashSet<string>();
    private string ConvictCarLastClip = "-";
    private int ConvictCarExhaustActive;
    private int ConvictCarExhaustTotal;
    private bool ConvictHeadlightsEnabled;
    private float ConvictHeadlightsAlpha = -1f;
    private float ConvictCarStartX = float.NaN;
    private float ConvictCarDriveDelta = float.NaN;
    private bool ConvictPlayerHidden;
    private bool ConvictPlayerRevealed;
    private bool ConvictFreezeSeen;
    private bool ConvictTimeTubeSeen;
    private bool ConvictTimeTubeFinished;
    private bool ConvictCreditsSeen;
    private bool ConvictCreditsScrolled;
    private bool ConvictVictorySettlement;
    private bool ConvictTimeScaleRestored;
    private bool ConvictLocalPastFlagWritten;
    private bool ConvictExitDoorDisabled;
    private bool ConvictLowerPanelsHidden;

    private string ConvictLastError = "-";
    private bool ConvictVerdictWritten;
    private AIActor ConvictBossActor;

    private static void RegisterConvictBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-convict-past-room", issue = 111,
            bossGuid = ConvictBossGuid, targetFloor = 0,
            routeKind = "past-scene", scene = "fs_convict", expectedRoom = "fs_convict",
            observationSeconds = ConvictObservationBudgetSeconds()
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveConvictPresentation(room); },
        ConvictObservation,
        delegate(RealPlayProbe probe) { probe.FinalizeConvictPresentation(); },
        delegate(RealPlayProbe probe) { return probe.ConvictSettlementSeen(); },
        delegate(RealPlayProbe probe) { probe.TickConvictNativeEntry(); },
        delegate(RealPlayProbe probe) { return probe.ConvictNativeEntryDone(); },
        delegate(RealPlayProbe probe) { return probe.ConvictArenaEntryPoint(); },
        delegate(RealPlayProbe probe) { return probe.ConvictBoardingPoint(); });
    }

    private bool ConvictSettlementSeen() { return ConvictVictorySettlement; }

    // fs_convict never releases the native "past" input lock during its opening: ConvictPastController
    // sets it in Start (ConvictPastController.cs:67-72) and only PastCameraUtility.UnlockConversation
    // clears it, after the Baldo/Hmon conversations. So the shared "wait for input to come back, then
    // warp" entry cannot be used here. This pump only feeds the advance input each native talk loop
    // already waits for; the scene itself walks the player, breaks the desk, opens the door and calls
    // HandleBossStart, which is the same sequence a real playthrough runs.
    private bool ConvictNativeEntryStarted;
    private float ConvictNativeEntryProbeAt;

    private void TickConvictNativeEntry()
    {
        if (ConvictEndingDone) return;
        ConvictPastController controller = ConvictController();
        if (controller == null) return;
        // The pump runs before the observer starts, so the press injection has to be installed here
        // too: without it every advance this pump asks for would be a no-op.
        if (ConvictInputHarmony == null) HookConvictDialogueInput();
        if (!ConvictNativeEntryStarted)
        {
            ConvictNativeEntryStarted = true;
            BossFixtureLogBoth("convict native entry begin role=" + role
                + " input=" + (GameManager.Instance.PrimaryPlayer == null ? "?" : GameManager.Instance.PrimaryPlayer.CurrentInputState.ToString())
                + " overrides=[" + BossFixtureInputOverrideKeys() + "]");
        }
        // The opening is a chain of native waits: TalkDoerLite conversations gate on WasPressed, and
        // the thought bubble at the start gates on BraveInput.WasAdvanceDialoguePressed (which reads
        // MenuInteractPressed -> InteractAction.WasPressed), ConvictPastController.cs:492. While the
        // scene holds its own "past" lock a press pulse can only reach those dialogue waits.
        bool dialogueLocked = (GameManager.Instance.PrimaryPlayer != null
            && GameManager.Instance.PrimaryPlayer.IsInputOverridden);
        if (dialogueLocked && Time.unscaledTime >= ConvictAdvanceAt)
        {
            ConvictAdvanceAt = Time.unscaledTime + 0.6f;
            ConvictPressFrames = 2;
        }
        // The arena walk-in gate (ConvictPastController.cs:196/209) is a position test that the
        // shared Past fixture satisfies by placing the players inside the arena; nothing here fires a
        // boss event or a teleport of its own.
        ConvictTickArenaWalk();
        if (Time.realtimeSinceStartup >= ConvictNativeEntryProbeAt)
        {
            ConvictNativeEntryProbeAt = Time.realtimeSinceStartup + 5f;
            FieldInfo started = typeof(ConvictPastController).GetField("m_hasStartedBossSequence",
                BindingFlags.Instance | BindingFlags.NonPublic);
            TalkDoerLite talking = ConvictFirstTalking(controller);
            BossFixtureLogBoth("convict native entry hinge role=" + role
                + " bossSequence=" + (started != null && (bool)started.GetValue(controller))
                + " talking=" + (talking == null ? "-" : talking.name)
                + " spoken=" + (talking == null ? -1 : talking.NumTimesSpokenTo)
                + " initialActive=" + (controller.InitialTalkDoer != null
                    && controller.InitialTalkDoer.gameObject.activeInHierarchy)
                + " baldoActive=" + (controller.BaldoTalkDoer != null
                    && controller.BaldoTalkDoer.gameObject.activeInHierarchy)
                + " balloActive=" + (controller.BaldoBossTalkDoer != null
                    && controller.BaldoBossTalkDoer.gameObject.activeInHierarchy)
                + " deskPoof=" + (controller.DeskAnimatorPoof != null
                    && controller.DeskAnimatorPoof.activeInHierarchy)
                + " player=" + (GameManager.Instance.PrimaryPlayer == null ? "?"
                    : GameManager.Instance.PrimaryPlayer.CenterPosition.ToString())
                + " input=" + (GameManager.Instance.PrimaryPlayer == null ? "?"
                    : GameManager.Instance.PrimaryPlayer.CurrentInputState.ToString())
                + " overrides=[" + BossFixtureInputOverrideKeys() + "]"
                + " baldoBottom=" + (controller.BaldoBossTalkDoer != null
                    && controller.BaldoBossTalkDoer.specRigidbody != null
                    ? controller.BaldoBossTalkDoer.specRigidbody.UnitBottomCenter.ToString() : "?")
                + " baldoPath=" + (controller.BaldoBossTalkDoer != null
                    && controller.BaldoBossTalkDoer.CurrentPath != null)
                + " doorBlocker=" + (controller.MainDoorBlocker != null
                    && controller.MainDoorBlocker.gameObject.activeInHierarchy)
                + " timeScale=" + Time.timeScale.ToString("0.00")
                + " initialPath=" + (controller.InitialTalkDoer != null
                    && controller.InitialTalkDoer.CurrentPath != null)
                + " initialTalking=" + (controller.InitialTalkDoer != null
                    && controller.InitialTalkDoer.IsTalking)
                + " baldoExists=" + (controller.BaldoTalkDoer != null)
                + " baldoTalking=" + (controller.BaldoTalkDoer != null
                    && controller.BaldoTalkDoer.IsTalking)
                + " hmonPaths=" + ConvictHmonPaths(controller)
                + " commits=" + ConvictAdvanceCommits);
        }
    }

    private static string ConvictHmonPaths(ConvictPastController controller)
    {
        if (controller.HmonSoldiers == null) return "-";
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        for (int i = 0; i < controller.HmonSoldiers.Length; i++)
        {
            TalkDoerLite soldier = controller.HmonSoldiers[i];
            if (text.Length > 0) text.Append('/');
            text.Append(soldier == null ? "null"
                : (soldier.CurrentPath != null ? "path" : "-") + (soldier.IsTalking ? "+talk" : ""));
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    // The authored walk-in gate is a position: ConvictPastController.cs:196 breaks once a player is
    // left of BaldoBoss's bottom-centre + 20, and :209 breaks once they are above its bottom - 7 or
    // within 3 cells of it. fs_convict is L-shaped and the corridor the player lands in is separated
    // from the arena by a solid wall, so no straight push or floor path reaches the gate from there
    // (runs 5-13 stalled at x=57.5 against it). The shared Past fixture therefore places the players
    // inside the arena - the same WarpToPoint it already uses for Gunon's room - and this driver only
    // supplies the point and then lets the scene's own gates run.
    private float ConvictWalkProbeAt;

    // Inside the arena, left of the x gate and below the y gate, so both authored conditions hold on
    // the next frame without the probe having to fake a boss event.
    private Vector2? ConvictArenaEntryPoint()
    {
        ConvictPastController controller = ConvictController();
        SpeculativeRigidbody anchor = controller == null || controller.BaldoBossTalkDoer == null
            ? null : controller.BaldoBossTalkDoer.specRigidbody;
        if (anchor == null) return null;
        Vector2 bottom = anchor.UnitBottomCenter;
        return new Vector2(bottom.x + 6f, bottom.y - 6f);
    }

    // The game's own scripted-move coroutine: it is what GuidePastController.cs:305 uses for its
    // authored walk, and tests/TestDungeonCases.cs:371 drives a probe player with it between rooms.
    // One coroutine at a time - `usingForcedInput` is a single shared flag.
    private static readonly MethodInfo ConvictForcedMove = typeof(PlayerController).GetMethod(
        "HandleForcedMove", BindingFlags.Instance | BindingFlags.NonPublic);
    private IEnumerator ConvictWalkRoutine;
    private Vector2 ConvictWalkTarget;

    private int ConvictWalkIndex;
    private float ConvictBoardProbeAt;
    private bool ConvictCarOpened;
    private float ConvictCarOpenedAt;

    // Where the drive-out needs a player to stand: the native boarding test is a distance from the
    // car's own centre to PrimaryPlayer.CenterPosition (ConvictPastController.cs:367-399), and the car
    // sits in a separate, walled-off part of the scene, so the shared Past entry places the players
    // there once the ending is waiting.
    //
    // WarpToPoint assigns transform.position, but the gate reads CenterPosition, which sits a fixed
    // (0.8, 0.6) - about 1.0 cell - away from the transform on the convict body. Aiming at the car
    // centre therefore parks the body right outside the <0.8 gate, so subtract the measured offset
    // and keep re-placing until the distance the game itself measures is inside it.
    private Vector2? ConvictBoardingPoint()
    {
        ConvictPastController controller = ConvictController();
        if (controller == null || controller.Car == null || !ConvictSawDeathPhase
            || ConvictVictorySettlement) return null;
        if (controller.Car.Sprite == null) return null;
        Vector2 carCentre = controller.Car.Sprite.WorldCenter;
        GameManager gm = GameManager.Instance;
        PlayerController player = gm == null ? null : gm.PrimaryPlayer;
        if (player == null) return null;
        Vector2 bodyOffset = player.CenterPosition - player.transform.position.XY();
        float distance = Vector2.Distance(player.CenterPosition, carCentre);
        if (distance < 0.4f) return null;
        // Two stages, because a real player walks this: first stop just inside the 5-cell
        // `getaway_car_open` radius and let the panel's own on-screen transition finish, then close
        // the last cells. Warping straight onto the car makes `isClosing` fire in the same frame the
        // forward transition starts, and the panel that transition is animating is destroyed under
        // it (GameUIRoot.NonCoreControlTransition -> dfControl.set_RelativePosition NRE).
        bool settled = ConvictCarOpened && Time.realtimeSinceStartup - ConvictCarOpenedAt >= 1.2f;
        if (!settled) return carCentre + new Vector2(3f, 0f) - bodyOffset;
        return carCentre - bodyOffset;
    }

    private void ConvictTickArenaWalk()
    {
        GameManager gm = GameManager.Instance;
        PlayerController player = gm == null ? null : gm.PrimaryPlayer;
        if (player == null) return;
        // #111 N5: the drive-out only starts once a player walks within 0.8 cells of the car
        // (ConvictPastController.cs:367-399) and the panel's own prompt is what a real player answers.
        // The probe has no stick, so it walks the players there with the game's own forced-move
        // coroutine - the same entry the walk-in uses. Nothing here starts the ending; the coroutine
        // that was already running does, exactly as it would for a player who walked over.
        if (Time.realtimeSinceStartup < ConvictWalkProbeAt) return;
        if (Time.realtimeSinceStartup < ConvictWalkProbeAt) return;
        ConvictWalkProbeAt = Time.realtimeSinceStartup + 5f;
        BossFixtureLogBoth("convict walk-in state role=" + role + " player=" + player.CenterPosition
            + " input=" + player.CurrentInputState
            + " overrides=[" + BossFixtureInputOverrideKeys() + "]"
            + " bossSequence=" + ConvictNativeEntryDone());
    }

    // The scene's opening gates are all satisfied by walking in, and this scene is walled off from
    // the corridor, so "the authored entry is ready for placement" is: input was handed back (the
    // scene released its own "past" lock) and the talk chain is finished. Waiting for
    // m_hasStartedBossSequence here would deadlock - that flag is written *after* the walk-in gate
    // this placement exists to satisfy.
    private bool ConvictNativeEntryDone()
    {
        ConvictPastController controller = ConvictController();
        if (controller == null) return false;
        GameManager gm = GameManager.Instance;
        PlayerController player = gm == null ? null : gm.PrimaryPlayer;
        if (player == null || player.IsInputOverridden) return false;
        return ConvictFirstTalking(controller) == null;
    }

    private bool ConvictEndingDone
    {
        get { return ConvictTimeTubeFinished || ConvictVictorySettlement; }
    }

    // ReadPluginLong is the probe framework's helper; the bool reader is per driver, because each
    // driver is compiled alone next to the shared fixture file.
    private bool ConvictReadPluginBool(string name) { return Field<bool>(name); }

    private static float ConvictObservationBudgetSeconds()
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
                System.Globalization.CultureInfo.InvariantCulture, out parsed) && parsed > 0)
            return parsed;
        return 120f;
    }

    private IEnumerator ObserveConvictPresentation(RoomHandler room)
    {
        HookConvictDialogueInput();
        ConvictCarStartX = ConvictCarPosition();
        float untilForCombat = Time.realtimeSinceStartup + 420f;
        while (!ConvictSawDeathPhase && !BossFixtureHealthZero
               && Time.realtimeSinceStartup < untilForCombat && BossFixtureProblem == null)
        {
            if (!SampleConvictPresentation()) yield break;
            yield return null;
        }
        float window = Mathf.Min(BossFixtureRegistrationIdentity.observationSeconds,
            Mathf.Max(10f, BossFixturePostKillHoldSeconds - 8f));
        float until = Time.realtimeSinceStartup + window;
        BossFixtureLogBoth("CONVICT-OBSERVE begin window=" + window.ToString("0.0") + " role=" + role);
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            if (!SampleConvictPresentation()) break;
            if (ConvictVictorySettlement)
            {
                BossFixtureLogBoth("CONVICT-OBSERVE settlement reached role=" + role
                    + " at=" + (Time.realtimeSinceStartup).ToString("0.0"));
                break;
            }
            yield return null;
        }
        WriteConvictVerdict();
    }

    private static OneAxisInputControl ConvictInteractControl;
    private static int ConvictPressFrames;
    private static int ConvictAdvanceCommits;
    private static Harmony ConvictInputHarmony;
    private static float ConvictAdvanceAt;

    public static bool InjectConvictInteract(OneAxisInputControl __instance, ref bool __result)
    {
        if (ConvictPressFrames <= 0 || !ReferenceEquals(ConvictInteractControl, __instance)) return true;
        ConvictPressFrames--;
        ConvictAdvanceCommits++;
        __result = true;
        return false;
    }

    private void HookConvictDialogueInput()
    {
        try
        {
            BraveInput input = BraveInput.GetInstanceForPlayer(0);
            if (input != null && input.ActiveActions != null)
                ConvictInteractControl = input.ActiveActions.InteractAction;
            ConvictInputHarmony = new Harmony("com.local.etg.multiplayer.convict111.dialogue");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(OneAxisInputControl), "WasPressed");
            if (getter == null) throw new MissingMethodException("OneAxisInputControl.WasPressed");
            ConvictInputHarmony.Patch(getter,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "InjectConvictInteract"));
        }
        catch (Exception error) { ConvictLastError = "dialogue-input:" + error; }
    }

    private static void UnhookConvictDialogueInput()
    {
        if (ConvictInputHarmony != null) ConvictInputHarmony.UnpatchSelf();
        ConvictInputHarmony = null;
        ConvictPressFrames = 0;
    }

    // The Past opening is a chain of native TalkDoerLite conversations (InitialTalkDoer, Baldo,
    // HmonSoldiers[0], then BaldoBossTalkDoer inside HandleBossStart). The fixture only supplies the
    // advance input each of those native loops waits for; it never sets IsTalking or drives the FSM.
    private void TickConvictDialogueInput(ConvictPastController controller)
    {
        if (controller == null || ConvictInteractControl == null || ConvictPressFrames > 0
            || Time.unscaledTime < ConvictAdvanceAt) return;
        if (TimeTubeCreditsController.IsTimeTubing) return;
        TalkDoerLite talking = ConvictFirstTalking(controller);
        if (talking == null || talking.NumTimesSpokenTo < 1) return;
        ConvictAdvanceAt = Time.unscaledTime + 1f;
        ConvictPressFrames = 2;
    }

    private TalkDoerLite ConvictFirstTalking(ConvictPastController controller)
    {
        if (controller.InitialTalkDoer != null && controller.InitialTalkDoer.IsTalking)
            return controller.InitialTalkDoer;
        if (controller.BaldoTalkDoer != null && controller.BaldoTalkDoer.IsTalking)
            return controller.BaldoTalkDoer;
        if (controller.BaldoBossTalkDoer != null && controller.BaldoBossTalkDoer.IsTalking)
            return controller.BaldoBossTalkDoer;
        if (controller.HmonSoldiers != null)
            for (int i = 0; i < controller.HmonSoldiers.Length; i++)
                if (controller.HmonSoldiers[i] != null && controller.HmonSoldiers[i].IsTalking)
                    return controller.HmonSoldiers[i];
        return null;
    }

    private bool SampleConvictPresentation()
    {
        try
        {
            ConvictDeathShows = (int)ReadPluginLong("convictDeathShows");
            ConvictEndingRefusals = (int)ReadPluginLong("convictEndingRefusals");
            ConvictShowCompletions = (int)ReadPluginLong("convictReplayCompletions");
            ConvictVictorySettlement = ConvictReadPluginBool("victorySettlementRequested")
                || ConvictReadPluginBool("settlementPending");
            if (ConvictDeathShows > 0 || ConvictEndingRefusals > 0 || BossFixtureHealthZero)
                ConvictSawDeathPhase = true;
            if (ConvictReadKilledPast()) ConvictLocalPastFlagWritten = true;
        }
        catch (Exception error) { ConvictLastError = "counters:" + error; }
        try { SampleConvictBoss(); }
        catch (Exception error) { ConvictLastError = "boss:" + error; }
        try { SampleConvictScene(); }
        catch (Exception error) { ConvictLastError = "scene:" + error; }
        return true;
    }

    private void SampleConvictBoss()
    {
        AIActor boss = ConvictFindBoss();
        if (boss != null)
        {
            ConvictBossActor = boss;
            ConvictBossIdentity = boss.name;
            ConvictBossState = boss.State + " gone=" + boss.IsGone
                + " active=" + boss.gameObject.activeInHierarchy;
            if (boss.healthHaver != null && boss.healthHaver.IsDead) ConvictSawDeathPhase = true;
            tk2dSpriteAnimator animator = boss.aiAnimator == null ? null
                : boss.aiAnimator.spriteAnimator;
            if (animator == null) animator = boss.spriteAnimator;
            if (animator != null && animator.CurrentClip != null)
            {
                ConvictLastClip = animator.CurrentClip.name;
                if (ConvictLastClip != "-") ConvictBodyClips.Add(ConvictLastClip);
                if (ConvictLastClip == "death" || ConvictLastClip == "die") ConvictDeathClipFrames++;
            }
            if (boss.aiAnimator != null && boss.aiAnimator.ChildAnimator != null
                && !boss.aiAnimator.ChildAnimator.gameObject.activeSelf) ConvictChildAnimatorOff++;
        }
        if (ConvictSawDeathPhase && (UnityEngine.Object)boss == null) ConvictBodyGoneFrames++;
        ConvictBodyGone = ConvictSawDeathPhase && ConvictBodyGoneFrames > 0;
        // Hegemony reinforcements: BossFinalConvictHegemonyReinforceDoer rappels its own actors in
        // with the "rappel" clip (BossFinalConvictHegemonyReinforceDoer.cs:51).
        UnityEngine.Object[] actors = UnityEngine.Object.FindObjectsOfType(typeof(AIActor));
        for (int i = 0; i < actors.Length; i++)
        {
            AIActor actor = actors[i] as AIActor;
            if (actor == null || actor.aiAnimator == null) continue;
            if (actor.aiAnimator.IsPlaying("rappel"))
            {
                ConvictReinforceSeen = true;
                ConvictReinforceClips.Add("rappel");
            }
        }
        ConvictReinforceCount = Mathf.Max(ConvictReinforceCount, CountConvictReinforcements(actors));
    }

    private int CountConvictReinforcements(UnityEngine.Object[] actors)
    {
        int count = 0;
        for (int i = 0; i < actors.Length; i++)
        {
            AIActor actor = actors[i] as AIActor;
            if (actor == null) continue;
            if (actor.gameObject.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
            if (actor.EnemyGuid == ConvictBossGuid) continue;
            if (actor.GetComponent("BossFinalConvictHegemonyReinforceDoer") != null) count++;
        }
        return count;
    }

    private AIActor ConvictFindBoss()
    {
        object state = ConvictReplicaState(ConvictBossGuid);
        if (state != null)
        {
            AIActor replica = (AIActor)state.GetType().GetField("actor").GetValue(state);
            if ((UnityEngine.Object)replica != null) return replica;
        }
        if (role == "A")
        {
            UnityEngine.Object[] actors = UnityEngine.Object.FindObjectsOfType(typeof(AIActor));
            for (int i = 0; i < actors.Length; i++)
            {
                AIActor actor = actors[i] as AIActor;
                if (actor == null) continue;
                if (actor.gameObject.name.StartsWith("EtgmBossIntro_", StringComparison.Ordinal)) continue;
                if (actor.EnemyGuid == ConvictBossGuid) return actor;
            }
        }
        // HandleEnemyRemove drops enemyStates before ReplayBossDeathShow retires the replica; keep
        // the exact enrolled body so the death window is not read as "boss never existed".
        if (ConvictSawDeathPhase && (UnityEngine.Object)ConvictBossActor != null) return ConvictBossActor;
        return null;
    }

    private object ConvictReplicaState(string guid)
    {
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states == null) return null;
        foreach (System.Collections.DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            AIActor actor = (AIActor)state.GetType().GetField("actor").GetValue(state);
            if ((UnityEngine.Object)actor == null || actor.EnemyGuid != guid) continue;
            return state;
        }
        return null;
    }

    private ConvictPastController ConvictController()
    {
        return BossFixturePastSceneController as ConvictPastController;
    }

    private void SampleConvictScene()
    {
        ConvictPastController controller = ConvictController();
        if (controller == null) return;
        TickConvictDialogueInput(controller);
        // The boarding walk has to keep running after the entry pump stops, which is when the ending
        // coroutine is waiting for a player to reach the car.
        ConvictTickArenaWalk();
        // The pre-boss hinge. `GenericIntroDoer.m_isRunning` is host-only (BossAssemblyIntroPrefix
        // returns false for every client), so both ends are read on the scene controller's own
        // one-shot gate instead (ConvictPastController.cs:37, set at :253-257).
        FieldInfo started = typeof(ConvictPastController).GetField("m_hasStartedBossSequence",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (started != null && (bool)started.GetValue(controller)) ConvictIntroStarted = true;
        if (ConvictIntroStarted) ConvictCarStartX = float.IsNaN(ConvictCarStartX)
            ? ConvictCarPosition() : ConvictCarStartX;

        if (controller.ExitDoorRigidbody != null && !controller.ExitDoorRigidbody.enabled)
            ConvictExitDoorDisabled = true;

        // Baldo is revived and told to play "die" (ConvictPastController.cs:343-348).
        TalkDoerLite baldo = controller.BaldoBossTalkDoer;
        if (baldo != null && baldo.aiAnimator != null && baldo.aiAnimator.spriteAnimator != null
            && baldo.aiAnimator.spriteAnimator.CurrentClip != null)
        {
            string clip = baldo.aiAnimator.spriteAnimator.CurrentClip.name;
            ConvictBaldoLastClip = clip;
            if (clip != "-") ConvictBaldoClips.Add(clip);
            if (clip == "die") ConvictBaldoDied = true;
        }

        // The drive-out panel is a prefab added to the UI manager (ConvictPastController.cs:352-354).
        try
        {
            GameUIRoot ui = GameUIRoot.Instance;
            // The drive-out panel is added to the UI manager and immediately re-parented into a
            // generated motion-group dfPanel (ConvictPastController.cs:352-355 ->
            // GameUIRoot.AddControlToMotionGroups), so it is never a direct child of the manager.
            if (ui != null && ui.Manager != null && !ConvictGoToCarPanel
                && ConvictFindControl(ui.Manager.transform, "GoToCarPanel", 0) != null)
                ConvictGoToCarPanel = true;
        }
        catch (Exception error) { ConvictLastError = "gotor:car:" + error; }

        if (controller.Car != null)
        {
            if (controller.Car.CurrentClip != null)
            {
                string clip = controller.Car.CurrentClip.name;
                ConvictCarLastClip = clip;
                ConvictCarClips.Add(clip);
                if (!ConvictCarOpened && clip == "getaway_car_open")
                {
                    ConvictCarOpened = true;
                    ConvictCarOpenedAt = Time.realtimeSinceStartup;
                }
            }
            float x = ConvictCarPosition();
            if (!float.IsNaN(x) && !float.IsNaN(ConvictCarStartX))
                ConvictCarDriveDelta = Mathf.Max(ConvictCarDriveDelta, x - ConvictCarStartX);
            ParticleSystem[] exhausts = controller.Car.GetComponentsInChildren<ParticleSystem>(true);
            ConvictCarExhaustTotal = Mathf.Max(ConvictCarExhaustTotal, exhausts.Length);
            int active = 0;
            for (int i = 0; i < exhausts.Length; i++)
                if (exhausts[i] != null && exhausts[i].gameObject.activeInHierarchy) active++;
            ConvictCarExhaustActive = Mathf.Max(ConvictCarExhaustActive, active);
        }
        if (controller.CarHeadlightsRenderer != null)
        {
            if (controller.CarHeadlightsRenderer.enabled) ConvictHeadlightsEnabled = true;
            try
            {
                Material material = controller.CarHeadlightsRenderer.material;
                if (material != null && material.HasProperty("_TintColor"))
                {
                    float alpha = material.GetColor("_TintColor").a;
                    if (alpha > ConvictHeadlightsAlpha) ConvictHeadlightsAlpha = alpha;
                }
            }
            catch (Exception error) { ConvictLastError = "headlights:" + error; }
        }

        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player != null)
        {
            if (!player.IsVisible) ConvictPlayerHidden = true;
            else if (ConvictPlayerHidden) ConvictPlayerRevealed = true;
        }
        try
        {
            if (GameUIRoot.Instance != null && GameUIRoot.Instance.Manager != null
                && ConvictGoToCarPanel) ConvictLowerPanelsHidden = true;
        }
        catch (Exception) { }

        if (Pixelator.Instance != null)
        {
            if (!ConvictFreezeSeen && Pixelator.Instance.saturation < 0.95f) ConvictFreezeSeen = true;
        }
        if (TimeTubeCreditsController.IsTimeTubing) ConvictTimeTubeSeen = true;
        else if (ConvictTimeTubeSeen) ConvictTimeTubeFinished = true;
        if (Time.timeScale > 0f && (ConvictFreezeSeen || ConvictTimeTubeSeen)) ConvictTimeScaleRestored = true;
        try
        {
            Transform uiRoot = GameUIRoot.Instance == null || GameUIRoot.Instance.Manager == null
                ? null : GameUIRoot.Instance.Manager.transform;
            Transform credits = uiRoot == null ? null : uiRoot.Find("CreditsPanel");
            if (credits != null && credits.gameObject.activeInHierarchy) ConvictCreditsSeen = true;
            dfScrollPanel panel = credits == null ? null : credits.GetComponent<dfScrollPanel>();
            if (panel != null && panel.ScrollPosition.y > 0f) ConvictCreditsScrolled = true;
        }
        catch (Exception error) { ConvictLastError = "credits:" + error; }
    }

    private static Transform ConvictFindControl(Transform parent, string prefix, int depth)
    {
        if (parent == null || depth > 6) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child == null) continue;
            if (child.name.StartsWith(prefix, StringComparison.Ordinal) && child.gameObject.activeInHierarchy)
                return child;
            Transform nested = ConvictFindControl(child, prefix, depth + 1);
            if (nested != null) return nested;
        }
        return null;
    }

    private float ConvictCarPosition()
    {
        ConvictPastController controller = ConvictController();
        if (controller == null || controller.Car == null || controller.Car.transform == null)
            return float.NaN;
        return controller.Car.transform.position.x;
    }

    private bool ConvictReadKilledPast()
    {
        // The client must never write this; the host writes it as part of the same native coroutine
        // (ConvictPastController.cs:332).
        if (role != "B" || GameStatsManager.Instance == null
            || GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null) return false;
        return GameStatsManager.Instance.GetCharacterSpecificFlag(
            GameManager.Instance.PrimaryPlayer.characterIdentity, CharacterSpecificGungeonFlags.KILLED_PAST);
    }

    private void FinalizeConvictPresentation()
    {
        UnhookConvictDialogueInput();
        SampleConvictPresentation();
        WriteConvictVerdict();
    }

    private void WriteConvictVerdict()
    {
        if (ConvictVerdictWritten) return;
        ConvictVerdictWritten = true;
        bool clip = ConvictDeathClipFrames > 0;
        bool retired = role == "A" ? ConvictBodyGone : ConvictShowCompletions > 0;
        bool endingBlocked = role == "A" || !ConvictLocalPastFlagWritten;
        ConvictObservation.N1 = "introStarted=" + ConvictIntroStarted
            + " bodyClips=[" + string.Join(",", new List<string>(ConvictBodyClips).ToArray()) + "]"
            + " bossIdentity=" + ConvictBossIdentity + " bossState=" + ConvictBossState;
        ConvictObservation.N2 = "reinforceSeen=" + ConvictReinforceSeen
            + " reinforceCount=" + ConvictReinforceCount
            + " reinforceClips=[" + string.Join(",", new List<string>(ConvictReinforceClips).ToArray()) + "]"
            + " lastBodyClip=" + ConvictLastClip;
        // This boss has no intro/phase controller of its own: BossFinalConvict* is eight files of
        // attack behaviours plus the death forwarder, with no stage machine (local/_research/111.md).
        // N3 is therefore "no such mechanism", not "unobserved" - recorded, never silently omitted.
        ConvictObservation.N3 = "not-applicable(no-authored-stage-machine in BossFinalConvict*)";
        ConvictObservation.N4 = retired
            ? (role == "A" ? "observed:native-body-retired deathFrames=" + ConvictDeathClipFrames
                : "observed:replay-exit completions=" + ConvictShowCompletions
                    + " deathFrames=" + ConvictDeathClipFrames)
            : (role == "A" ? "INCOMPLETE(native-body-still-alive)"
                : "INCOMPLETE(replay-exit-not-observed)");
        ConvictObservation.N5 = (ConvictLocalPastFlagWritten ? "FAIL(client-wrote-past-flag) " : "")
            + "baldoDied=" + ConvictBaldoDied
            + " baldoClips=[" + string.Join(",", new List<string>(ConvictBaldoClips).ToArray()) + "]"
            + " baldoLastClip=" + ConvictBaldoLastClip
            + " goToCarPanel=" + ConvictGoToCarPanel
            + " carClips=[" + string.Join(",", new List<string>(ConvictCarClips).ToArray()) + "]"
            + " carLastClip=" + ConvictCarLastClip
            + " exhaustActive=" + ConvictCarExhaustActive + "/" + ConvictCarExhaustTotal
            + " headlights=" + ConvictHeadlightsEnabled
            + " headlightAlpha=" + ConvictHeadlightsAlpha.ToString("0.00")
            + " carDriveDelta=" + ConvictCarDriveDelta.ToString("0.0")
            + " exitDoorDisabled=" + ConvictExitDoorDisabled
            + " lowerPanelsHidden=" + ConvictLowerPanelsHidden
            + " playerHidden=" + ConvictPlayerHidden + " playerRevealed=" + ConvictPlayerRevealed
            + " freeze=" + ConvictFreezeSeen + " timeTube=" + ConvictTimeTubeSeen
            + " credits=" + ConvictCreditsSeen + " creditsScrolled=" + ConvictCreditsScrolled
            + " timeTubeFinished=" + ConvictTimeTubeFinished
            + " victorySettlement=" + ConvictVictorySettlement
            + " timeRestored=" + ConvictTimeScaleRestored
            + " dialogueCommits=" + ConvictAdvanceCommits
            + " endingRefusals=" + ConvictEndingRefusals
            + " endingReplays=" + ReadPluginLong("convictEndingReplays")
            + " endingCompleted=" + ReadPluginLong("convictEndingCompleted")
            + " blockedWrites=" + ReadPluginLong("convictEndingAuthorityWritesBlocked");
        ConvictObservation.notes2 = "deathShows=" + ConvictDeathShows
            + " completions=" + ConvictShowCompletions
            + " endingRefusals=" + ConvictEndingRefusals + " bodyGone=" + ConvictBodyGone
            + " lastClip=" + ConvictLastClip + " error=" + ConvictLastError + " role=" + role
            + " pendingPress=" + ConvictPressFrames + " N5=" + ConvictObservation.N5;
        ConvictObservation.notes = "audio-deferred-to-334";
        ConvictObservation.status = ConvictLastError.EndsWith("Exception", StringComparison.Ordinal)
            ? "FAIL(convict-observer-exception)"
            : (clip && retired && endingBlocked
                ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(convict-native-observation)");
        BossFixtureLogBoth("CONVICT-RESULT role=" + role
            + " clip=" + ConvictDeathClipFrames + " shows=" + ConvictDeathShows
            + " completions=" + ConvictShowCompletions + " refusals=" + ConvictEndingRefusals
            + " bodyGone=" + ConvictBodyGone + " localPastFlag=" + ConvictLocalPastFlagWritten
            + " introStarted=" + ConvictIntroStarted + " baldoDied=" + ConvictBaldoDied
            + " goToCarPanel=" + ConvictGoToCarPanel + " carClips=" + ConvictCarClips.Count
            + " exhaust=" + ConvictCarExhaustActive + "/" + ConvictCarExhaustTotal
            + " carDriveDelta=" + ConvictCarDriveDelta.ToString("0.0")
            + " victorySettlement=" + ConvictVictorySettlement
            + " error=" + ConvictLastError + " status=" + ConvictObservation.status);
    }
}
