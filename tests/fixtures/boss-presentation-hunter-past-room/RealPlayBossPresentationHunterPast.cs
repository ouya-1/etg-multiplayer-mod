// #110 Hunter Past (BossFinalGuide) native observer. Read-only: it never changes product behaviour.
// The death show must play on both ends; the Past ending and persistent flags belong to the host.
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
    private static readonly BossPresentationFixtureObservation HunterObservation = new BossPresentationFixtureObservation();
    private int HunterDeathClipFrames;
    private int HunterShowCompletions;
    private int HunterEndingRefusals;
    private int HunterDeathShows;
    private int HunterChildAnimatorOff;
    private bool HunterFadeSeen;
    private float HunterFadeMin = 1f;
    private float HunterFadeMax = 1f;
    private string HunterLastClip = "-";
    private bool HunterBodyGone;
    private int HunterCompanionSeen;
    private int HunterCompanionKilledLocally;
    private bool HunterLocalPastFlagWritten;
    private readonly HashSet<string> HunterTopClips = new HashSet<string>();
    private readonly HashSet<string> HunterCompanionClips = new HashSet<string>();
    private int HunterTopVisibleFrames;
    private int HunterCompanionVisibleFrames;
    private int HunterCompanionAwakeFrames;
    private int HunterHostBuffedFrames;
    private int HunterHostUnbuffedFrames;
    private int HunterBuffEffectFrames;
    private uint HunterChildSequence;
    private string HunterLastTopClip = "-";
    private string HunterLastCompanionClip = "-";
    private string HunterLastBuff = "-";
    private string HunterLastError = "-";
    private bool HunterSawDeathPhase;
    private string HunterBossIdentity = "-";
    private string HunterBossState = "-";
    private bool HunterVerdictWritten;
    private bool HunterBossReplicaSeen;
    private bool HunterCompanionReplicaSeen;
    private int HunterBodyGoneFrames;
    private int HunterCompanionGoneFrames;
    private string HunterCompanionIdentity = "-";
    private AIActor HunterBossActor;
    private AIActor HunterCompanionActor;
    private bool HunterBuffClipSeen;
    private bool HunterPhantomVisible;
    private bool HunterPhantomActive;
    private bool HunterPhantomSpriteSeen;
    private bool HunterPhantomSpriteActive;
    private bool HunterPhantomRendererOn;
    private bool HunterPhantomTalked;
    private bool HunterEndingCamera;
    private bool HunterPlayerWarped;
    private bool HunterPlayerMoved;
    private bool HunterDogWarped;
    private string HunterDogSource = "-";
    private int HunterDogProxyDistance = -1;
    // CorrectForWalls can move the authored companion target by a few cells; 6 accepts that while
    // still rejecting "the dog never moved to the ending position at all".
    private const float HunterDogWarpTolerance = 6f;
    private bool HunterFreezeSeen;
    private bool HunterTimeTubeSeen;
    private bool HunterTimeTubeFinished;
    private bool HunterCreditsScrollSeen;
    private bool HunterCreditsSeen;
    private bool HunterVictorySettlement;
    private bool HunterTimeScaleRestored;
    private bool HunterLocalKilledPast;
    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-hunter-past-room", issue = 110,
            bossGuid = "8d441ad4e9924d91b6070d5b3438d066", targetFloor = 0,
            routeKind = "past-scene", scene = "fs_guide", expectedRoom = "fs_guide",
            // The ending cells only exist after the authored time-tube credits, whose length is a UI
            // panel height. A hardcoded 120 s made the runner's own -etgm-boss-presentation-seconds
            // setting inert and ended every window inside the credits.
            observationSeconds = BossFixtureObservationBudgetSeconds()
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveHunterPresentation(room); },
        HunterObservation,
        delegate(RealPlayProbe probe) { probe.FinalizeHunterPresentation(); },
        delegate(RealPlayProbe probe) { return probe.HunterSettlementSeen(); });
    }

    // A Past early-exit hinge needs "the terminal settlement was requested". Only the driver knows how
    // it reads that, so the reader is handed to the shared framework at registration.
    private bool HunterSettlementSeen() { return HunterVictorySettlement; }

    // Registration is static, so read the same command line the framework reads rather than using
    // the instance Arg helper. Fall back to the registration default when no value was passed.
    private static float BossFixtureObservationBudgetSeconds()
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

    private IEnumerator ObserveHunterPresentation(RoomHandler room)
    {
        HookHunterDialogueInput();
        float untilForCombat = Time.realtimeSinceStartup + 360f;
        while (!HunterSawDeathPhase && !BossFixtureHealthZero
               && Time.realtimeSinceStartup < untilForCombat && BossFixtureProblem == null)
        {
            TickHunterSceneEntry();
            if (!SampleHunterPresentation()) yield break;
            yield return null;
        }
        float window = Mathf.Min(BossFixtureRegistrationIdentity.observationSeconds,
            Mathf.Max(10f, BossFixturePostKillHoldSeconds - 8f));
        float until = Time.realtimeSinceStartup + window;
        BossFixtureLogBoth("HUNTER-OBSERVE begin window=" + window.ToString("0.0") + " role=" + role);
        while (Time.realtimeSinceStartup < until && BossFixtureProblem == null)
        {
            if (!SampleHunterPresentation()) break;
            // The last N5 cells (victory settlement) only exist after the authored time-tube credits
            // finish, and the credits' length is a UI panel height, not a constant. Stop as soon as the
            // settlement is requested instead of ending the window inside the scroll again.
            if (HunterVictorySettlement)
            {
                BossFixtureLogBoth("HUNTER-OBSERVE settlement reached role=" + role
                    + " at=" + (Time.realtimeSinceStartup).ToString("0.0"));
                break;
            }
            yield return null;
        }
        WriteHunterVerdict();
    }

    private static int HunterPressFrames;
    private static int HunterAdvanceCommits;
    private static Harmony HunterInputHarmony;
    private static float HunterAdvanceAt;

    // 与 pilot 夹具（#108）同一处缺陷，w10/w11 已实测定位：
    //  1. `OneAxisInputControl.WasPressed` 是 `return wasPressed;` 级别的极小 getter，
    //     JIT 很可能内联，补丁永远不执行（w10 的 `hits=0` 就是证据）。
    //  2. 缓存控件实例会因 `BraveInput.m_activeGungeonActions` 在场景切换时重建而失效
    //     （`decompiled/BraveInput.cs:362,369,487,532,582`）。
    // 改为补丁 `BraveInput.MenuInteractPressed`（`decompiled/BraveInput.cs:261`）：
    // 它有真实方法体，且是 `GenericIntroDoer.cs:204`、`GameUIRoot.cs:2913`、
    // `BraveInput.WasAdvanceDialoguePressed`（:1116/1132）三处共用的确认键聚合点。
    // 每次按下现取 `BraveInput.PrimaryPlayerInstance` 比较，不缓存实例。
    private static int HunterAdvanceHits;
    private static int HunterSceneEntryPressFrames;

    public static bool InjectHunterInteract(BraveInput __instance, ref bool __result)
    {
        int pending = HunterPressFrames > 0 ? HunterPressFrames : HunterSceneEntryPressFrames;
        if (pending <= 0) return true;
        BraveInput primary = BraveInput.PrimaryPlayerInstance;
        if (primary == null || !ReferenceEquals(primary, __instance)) return true;
        if (HunterPressFrames > 0) { HunterPressFrames--; HunterAdvanceCommits++; HunterAdvanceHits++; }
        else HunterSceneEntryPressFrames--;
        __result = true;
        return false;
    }

    private void HookHunterDialogueInput()
    {
        try
        {
            HunterInputHarmony = new Harmony("com.local.etg.multiplayer.hunter110.dialogue");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(BraveInput), "MenuInteractPressed");
            if (getter == null) throw new MissingMethodException("BraveInput.MenuInteractPressed");
            HunterInputHarmony.Patch(getter, prefix: new HarmonyMethod(typeof(RealPlayProbe), "InjectHunterInteract"));
        }
        catch (Exception error) { HunterLastError = "dialogue-input:" + error; }
    }

    private static void UnhookHunterDialogueInput()
    {
        if (HunterInputHarmony != null) HunterInputHarmony.UnpatchSelf();
        HunterInputHarmony = null;
        HunterPressFrames = 0;
        HunterSceneEntryPressFrames = 0;
    }

    private void TickHunterDialogueInput(TalkDoerLite talker)
    {
        if (HunterPressFrames > 0 || HunterSceneEntryPressFrames > 0
            || talker == null || !talker.IsTalking || talker.NumTimesSpokenTo < 1
            || TimeTubeCreditsController.IsTimeTubing || Time.unscaledTime < HunterAdvanceAt) return;
        HunterAdvanceAt = Time.unscaledTime + 1f;
        HunterPressFrames = 2;
    }

    private void FinalizeHunterPresentation()
    {
        UnhookHunterDialogueInput();
        SampleHunterPresentation();
        WriteHunterVerdict();
    }

    // `fs_guide` 不是「走进房间就打 boss」：`GuidePastController.Start()`
    // （`decompiled/GuidePastController.cs:59-61`）把 `TargetInteractable.OnInteractionBegan`
    // 接到 `SetupCutscene`、`OnInteractionFinished` 接到 `HandleBossCutscene`，
    // 而 `HandleBossCutscene` 才是 `BossCutscene_CR()` 开始、狼人对话、
    // 最后才 `GetBoss().gameObject.SetActive(true)` 的地方。
    // 那个 `TargetInteractable` 是原生 `PlayerCommentInteractable`，
    // 它唯一的真入口是 `Interact(PlayerController)`（`PlayerCommentInteractable.cs:144`）——
    // 由玩家站在交互区内按交互键触发，走的是 `PlayerController` 自己的
    // `m_activeActions.InteractAction.WasPressed` 路径（`PlayerController.cs:8367`）。
    // 夹具此前只**观测** `TargetInteractable`、从不触发它，所以整条开场永远不开始。
    // 这里按原版机制走到位：把人挪进交互区（原生 `WarpToPoint`），再由补丁注入交互键。
    private float HunterInteractTryAt;

    private void TickHunterSceneEntry()
    {
        GuidePastController controller = BossFixturePastSceneController as GuidePastController;
        if (controller == null) return;
        PlayerCommentInteractable target = controller.TargetInteractable;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (target == null || player == null || target.specRigidbody == null) return;
        if (Time.unscaledTime < HunterInteractTryAt) return;
        HunterInteractTryAt = Time.unscaledTime + 1f;
        Vector2 spot = target.specRigidbody.UnitCenter + new Vector2(-0.5f, -2.5f);
        if (Vector2.Distance(player.CenterPosition, spot) > 1f)
        {
            // 走原生受碰撞约束的移动协程（`PlayerController.cs:7920`），
            // 不是传送——夹具守卫禁止 `WarpToPoint`，本夹具也不该绕过原生碰撞。
            player.ForceMoveToPoint(spot, 0f, 3f);
            return;
        }
        // 站在交互区内就不用再挪。之后由 `HunterSceneEntryPressFrames` 让补丁在
        // `BraveInput.MenuInteractPressed` 上回一帧 true —— 和真人按 E 走的是同一条
        // `PlayerController` 交互路径，不直调 `Interact`。
        HunterSceneEntryPressFrames = 2;
    }

    private bool ReadPluginBool(string name)
    {
        return Field<bool>(name);
    }

    private bool SampleHunterPresentation()
    {
        try
        {
            HunterDeathShows = (int)ReadPluginLong("guideDeathShows");
            HunterEndingRefusals = (int)ReadPluginLong("guideEndingRefusals");
            HunterShowCompletions = (int)ReadPluginLong("guideReplayCompletions");
            HunterVictorySettlement = ReadPluginBool("victorySettlementRequested")
            || ReadPluginBool("settlementPending");
            HunterLocalKilledPast = HunterReadKilledPast();
            if (HunterLocalKilledPast) HunterLocalPastFlagWritten = true;
            if (HunterDeathShows > 0 || HunterEndingRefusals > 0 || BossFixtureHealthZero) HunterSawDeathPhase = true;
            try
            {
            AIActor boss;
            AIActor companion;
            SampleHunterActors(out boss, out companion);
            if (boss != null)
            {
                HunterBossIdentity = boss.name;
                HunterBossState = boss.State + " gone=" + boss.IsGone + " active=" + boss.gameObject.activeInHierarchy;
            }
            if (companion != null)
            {
                HunterCompanionSeen++;
                HunterCompanionIdentity = companion.name;
                if (HunterActorIsDead(companion))
                {
                    HunterCompanionKilledLocally++;
                    if (role == "B") HunterSawDeathPhase = true;
                }
                if (companion.State == AIActor.ActorState.Normal && !companion.IsGone) HunterCompanionAwakeFrames++;
                if (companion.aiAnimator != null && companion.aiAnimator.spriteAnimator != null
                    && companion.aiAnimator.spriteAnimator.CurrentClip != null)
                {
                    HunterLastCompanionClip = companion.aiAnimator.spriteAnimator.CurrentClip.name;
                    HunterCompanionClips.Add(HunterLastCompanionClip);
                }
                if (companion.sprite != null && companion.sprite.renderer != null && companion.sprite.renderer.enabled)
                    HunterCompanionVisibleFrames++;
            }
            if (role == "A" && HunterActorIsDead(boss))
                HunterSawDeathPhase = true;
            if (HunterSawDeathPhase && boss == null) HunterBodyGoneFrames++;
            if (HunterSawDeathPhase && companion == null) HunterCompanionGoneFrames++;
            if (boss != null && boss.aiAnimator != null && boss.aiAnimator.ChildAnimator != null)
            {
                tk2dSpriteAnimator top = boss.aiAnimator.ChildAnimator.spriteAnimator;
                if (top != null && top.CurrentClip != null)
                {
                    HunterLastTopClip = top.CurrentClip.name;
                    HunterTopClips.Add(HunterLastTopClip);
                }
                if (top != null && top.renderer != null && top.renderer.enabled
                    && top.gameObject.activeInHierarchy) HunterTopVisibleFrames++;
            }
            HunterBodyGone = HunterSawDeathPhase && HunterBossActor == null && HunterDeathClipFrames > 0;
            if (boss != null)
            {
                tk2dSpriteAnimator animator = boss.aiAnimator == null ? null : boss.aiAnimator.spriteAnimator;
                if (animator == null) animator = boss.spriteAnimator;
                if (animator != null && animator.CurrentClip != null)
                {
                    HunterLastClip = animator.CurrentClip.name;
                    // AIAnimator state "death" resolves to the root asset clip "die".
                    if (HunterLastClip == "death" || HunterLastClip == "die") HunterDeathClipFrames++;
                }
                if (boss.aiAnimator != null && boss.aiAnimator.ChildAnimator != null
                    && !boss.aiAnimator.ChildAnimator.gameObject.activeSelf) HunterChildAnimatorOff++;
            }
            SampleHunterBuff(boss);
            if (companion != null && companion.aiAnimator != null && companion.aiAnimator.IsPlaying("buff"))
                HunterBuffClipSeen = true;
            }
            catch (Exception error) { HunterLastError = "actors:" + error; }
            try
            {
            if (Pixelator.Instance != null)
            {
                float fade = Pixelator.Instance.fade;
                if (fade < HunterFadeMin) HunterFadeMin = fade;
                if (fade > HunterFadeMax) HunterFadeMax = fade;
                if (HunterDeathShows > 0 && fade < 0.98f) HunterFadeSeen = true;
            }
            }
            catch (Exception) { }
            try
            {
            if (role == "B" && GameStatsManager.Instance != null
                && GameStatsManager.Instance.GetFlag(GungeonFlags.BOSSKILLED_GUIDE_PAST))
                HunterLocalPastFlagWritten = true;
            }
            catch (Exception) { }
            try { SampleHunterEnding(); }
            catch (Exception error) { HunterLastError = "ending:" + error; }
        return true;
        }
        catch (Exception error)
        {
            HunterLastError = "sample:" + error;
            HunterObservation.status = "FAIL(hunter-observer-exception)";
            HunterObservation.notes2 = HunterLastError;
            BossFixtureLogBoth("HUNTER-OBSERVE-EXCEPTION " + HunterLastError);
            WriteHunterVerdict();
            return false;
        }
    }

    private static bool HunterActorIsDead(AIActor actor)
    {
        return actor != null && actor.healthHaver != null && actor.healthHaver.IsDead;
    }

    private object HunterReplicaState(string guid)
    {
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states == null) return null;
        foreach (System.Collections.DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            AIActor actor = (AIActor)state.GetType().GetField("actor").GetValue(state);
            // The probe reflection comparer is not Unity's overloaded ==. A destroyed actor can
            // therefore look non-null here even though the native scene has retired it.
            if ((UnityEngine.Object)actor != null && actor.EnemyGuid == guid) return state;
        }
        return null;
    }

    private void SampleHunterActors(out AIActor boss, out AIActor companion)
    {
        boss = null;
        companion = null;
        // enemyStates is the authority's enrolled actor on A and the exact replica on B.
        // A scene-wide GUID scan can instead select the inactive Past preplacement.
        {
            object enrolledBoss = HunterReplicaState("8d441ad4e9924d91b6070d5b3438d066");
            object enrolledCompanion = HunterReplicaState("ce2d2a0dced0444fb751b262ec6af08a");
            if (enrolledBoss != null)
                boss = (AIActor)enrolledBoss.GetType().GetField("actor").GetValue(enrolledBoss);
            if (enrolledCompanion != null)
                companion = (AIActor)enrolledCompanion.GetType().GetField("actor").GetValue(enrolledCompanion);
            if (enrolledBoss != null)
                HunterChildSequence = (uint)enrolledBoss.GetType().GetField("childAnimSeq").GetValue(enrolledBoss);
        }
        if (role == "B")
        {
            object bossState = HunterReplicaState("8d441ad4e9924d91b6070d5b3438d066");
            object companionState = HunterReplicaState("ce2d2a0dced0444fb751b262ec6af08a");
            if (bossState != null)
            {
                boss = (AIActor)bossState.GetType().GetField("actor").GetValue(bossState);
                HunterBossReplicaSeen = true;
                HunterChildSequence = (uint)bossState.GetType().GetField("childAnimSeq").GetValue(bossState);
            }
            if (companionState != null)
            {
                companion = (AIActor)companionState.GetType().GetField("actor").GetValue(companionState);
                HunterCompanionReplicaSeen = true;
            }
        }
        else
        {
        UnityEngine.Object[] actors = UnityEngine.Object.FindObjectsOfType(typeof(AIActor));
        for (int i = 0; i < actors.Length; i++)
        {
            AIActor actor = actors[i] as AIActor;
            if (actor == null || actor.name.StartsWith("EtgmBossIntro_", StringComparison.Ordinal)) continue;
            if (actor.EnemyGuid == "8d441ad4e9924d91b6070d5b3438d066") boss = actor;
            else if (actor.EnemyGuid == "ce2d2a0dced0444fb751b262ec6af08a") companion = actor;
        }
        }
        // HandleEnemyRemove removes enemyStates BEFORE ReplayBossDeathShow retires the body. Keep
        // the exact enrolled replica, not a fresh GUID scan that could select a scene preplacement.
        if ((UnityEngine.Object)boss != null) HunterBossActor = boss;
        if ((UnityEngine.Object)companion != null) HunterCompanionActor = companion;
        if (HunterSawDeathPhase && (UnityEngine.Object)boss == null) boss = HunterBossActor;
        if (HunterSawDeathPhase && (UnityEngine.Object)companion == null) companion = HunterCompanionActor;
        boss = (UnityEngine.Object)boss == null ? null : boss;
        companion = (UnityEngine.Object)companion == null ? null : companion;
    }

    // The product keeps one proxy map per player slot. Read them; never build, move or retire one.
    private IEnumerable<KeyValuePair<int, System.Collections.IDictionary>> HunterCompanionProxyMaps()
    {
        System.Collections.IDictionary bySlot = Field<System.Collections.IDictionary>("companionProxies");
        if (bySlot == null) yield break;
        foreach (System.Collections.DictionaryEntry slotEntry in bySlot)
        {
            if (!(slotEntry.Key is int)) continue;
            System.Collections.IDictionary map = slotEntry.Value as System.Collections.IDictionary;
            if (map == null) continue;
            yield return new KeyValuePair<int, System.Collections.IDictionary>((int)slotEntry.Key, map);
        }
    }

    private bool HunterReadKilledPast()
    {
        if (role != "B" || GameStatsManager.Instance == null || GameManager.Instance.PrimaryPlayer == null) return false;
        return GameStatsManager.Instance.GetCharacterSpecificFlag(
            GameManager.Instance.PrimaryPlayer.characterIdentity, CharacterSpecificGungeonFlags.KILLED_PAST);
    }

    private void SampleHunterEnding()
    {
        GuidePastController controller = BossFixturePastSceneController as GuidePastController;
        if (controller == null) return;
        // Dialogue advancement is a fixture input, not a death observation: the same native
        // TalkDoerLite waits drive the pre-boss Dr. Wolf conversation and the Phantom ending.
        TickHunterDialogueInput(controller.DrWolfTalkDoer);
        if (!HunterSawDeathPhase) return;
        TalkDoerLite phantom = controller.PhantomEndTalkDoer;
        if (phantom != null)
        {
            // Record each link separately. A single bool cannot say whether the phantom was never
            // activated, lost its sprite, or had its renderer switched off by the outline removal that
            // HandleBossKilled performs on it before the fade.
            if (phantom.gameObject.activeInHierarchy) HunterPhantomActive = true;
            tk2dBaseSprite phantomSprite = phantom.sprite;
            if ((UnityEngine.Object)phantomSprite != null)
            {
                HunterPhantomSpriteSeen = true;
                if (phantomSprite.renderer != null && phantomSprite.renderer.enabled)
                    HunterPhantomRendererOn = true;
                if (phantomSprite.gameObject != null && phantomSprite.gameObject.activeInHierarchy)
                    HunterPhantomSpriteActive = true;
            }
            if (phantom.gameObject.activeInHierarchy && (UnityEngine.Object)phantomSprite != null
                && phantomSprite.renderer != null && phantomSprite.renderer.enabled) HunterPhantomVisible = true;
            if (phantom.IsTalking || phantom.NumTimesSpokenTo > 0) HunterPhantomTalked = true;
            TickHunterDialogueInput(phantom);
        }
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player != null && controller.TargetInteractable != null && controller.TargetInteractable.specRigidbody != null)
        {
            Vector2 target = controller.TargetInteractable.specRigidbody.UnitCenter + new Vector2(-0.5f, -2.5f);
            if (Vector2.Distance(player.CenterPosition, target) < 1f) HunterPlayerWarped = true;
            if (HunterPlayerWarped && player.CenterPosition.y < target.y - 2f) HunterPlayerMoved = true;
            // On the host the Past dog is a real local companion. On a client it is only a
            // companion-wire proxy, which never enters PlayerController.companions, so reading that
            // list there answers "no dog" no matter what the wire delivered. Read whichever one this
            // end actually owns and report which was used.
            if (player.companions.Count > 0 && player.companions[0] != null)
            {
                AIActor dog = player.companions[0];
                HunterDogSource = "local-companion";
                Vector3 dogPos = dog.CenterPosition;
                if (Vector2.Distance(dogPos.XY(), player.CenterPosition + new Vector2(1f, -0.5f))
                    < HunterDogWarpTolerance) HunterDogWarped = true;
            }
            else
            {
                // CompanionWarp ends with CorrectForWalls (decompiled/AIActor.cs:1471-1480), so the
                // dog legitimately settles a few cells from the nominal offset. Use the same tolerance
                // for both ends and keep the measured distance for review.
                Vector2 dogTarget = player.CenterPosition + new Vector2(1f, -0.5f);
                int nearest = -1;
                foreach (KeyValuePair<int, System.Collections.IDictionary> slot in HunterCompanionProxyMaps())
                {
                    foreach (System.Collections.DictionaryEntry entry in slot.Value)
                    {
                        object proxy = entry.Value;
                        if (proxy == null) continue;
                        FieldInfo goField = proxy.GetType().GetField("go");
                        GameObject go = goField == null ? null : goField.GetValue(proxy) as GameObject;
                        if ((UnityEngine.Object)go == null) continue;
                        HunterDogSource = "companion-wire-proxy";
                        float distance = Vector2.Distance((Vector2)go.transform.position, dogTarget);
                        if (distance < HunterDogWarpTolerance) HunterDogWarped = true;
                        if (nearest < 0 || distance < nearest) nearest = Mathf.RoundToInt(distance);
                    }
                }
                if (nearest >= 0 && HunterDogProxyDistance < 0) HunterDogProxyDistance = nearest;
            }
        }
        CameraController camera = GameManager.Instance.MainCameraController;
        if (camera != null && camera.ManualControl && player != null
            && Vector2.Distance(camera.OverridePosition.XY(), player.CenterPosition) < 2f) HunterEndingCamera = true;
        if (Pixelator.Instance != null && Pixelator.Instance.saturation < 0.95f) HunterFreezeSeen = true;
        if (TimeTubeCreditsController.IsTimeTubing) HunterTimeTubeSeen = true;
        else if (HunterTimeTubeSeen) HunterTimeTubeFinished = true;
        if (Time.timeScale > 0f && (HunterFreezeSeen || HunterTimeTubeSeen)) HunterTimeScaleRestored = true;
        Transform ui = GameUIRoot.Instance == null || GameUIRoot.Instance.Manager == null
            ? null : GameUIRoot.Instance.Manager.transform;
        Transform credits = ui == null ? null : ui.Find("CreditsPanel");
        if (credits != null && credits.gameObject.activeInHierarchy) HunterCreditsSeen = true;
        dfScrollPanel creditsPanel = credits == null ? null : credits.GetComponent<dfScrollPanel>();
        if (creditsPanel != null && creditsPanel.ScrollPosition.y > 0f) HunterCreditsScrollSeen = true;
    }
    private void SampleHunterBuff(AIActor boss)
    {
        // The host's actor is retired right after the death show; Unity destroys its components
        // with it, so a retained reference can still be non-null while behaviorSpeculator is gone.
        if ((UnityEngine.Object)boss == null || (UnityEngine.Object)boss.behaviorSpeculator == null) return;
        AttackBehaviorGroup group = boss.behaviorSpeculator.AttackBehaviorGroup;
        if (group == null || group.AttackBehaviors == null) return;
        for (int i = 0; i < group.AttackBehaviors.Count; i++)
        {
            AttackBehaviorGroup.AttackGroupItem item = group.AttackBehaviors[i];
            if (item == null || item.NickName != "Clap (Eagle)" || !(item.Behavior is BasicAttackBehavior)) continue;
            float probability = item.Probability;
            float cooldown = ((BasicAttackBehavior)item.Behavior).Cooldown;
            HunterLastBuff = "probability=" + probability.ToString("0.0") + " cooldown=" + cooldown.ToString("0.0");
            if (probability >= 10000f && Mathf.Abs(cooldown - 4f) < 0.01f) HunterHostBuffedFrames++;
            else if (probability <= 1.01f && Mathf.Abs(cooldown - 8f) < 0.01f) HunterHostUnbuffedFrames++;
            if (boss.GetEffect("wolfBuff") != null) HunterBuffEffectFrames++;
        }
    }

    private void WriteHunterVerdict()
    {
        if (HunterVerdictWritten) return;
        HunterVerdictWritten = true;
        bool clip = HunterDeathClipFrames > 0;
        bool retired = role == "A" ? HunterBodyGone : HunterShowCompletions > 0;
        bool endingBlocked = role == "A" || !HunterLocalPastFlagWritten;
        HunterObservation.N1 = "deathClipFrames=" + HunterDeathClipFrames
            + " lastRootClip=" + HunterLastClip + " topClips=[" + string.Join(",", new List<string>(HunterTopClips).ToArray()) + "]"
            + " topVisibleFrames=" + HunterTopVisibleFrames + " childSeq=" + HunterChildSequence;
        HunterObservation.N2 = "childAnimatorOff=" + HunterChildAnimatorOff
            + " companionSeen=" + HunterCompanionSeen + " companionKilledLocally=" + HunterCompanionKilledLocally
            + " companionVisible=" + HunterCompanionVisibleFrames + " companionAwake=" + HunterCompanionAwakeFrames
            + " companionClips=[" + string.Join(",", new List<string>(HunterCompanionClips).ToArray()) + "]";
        HunterObservation.N3 = "fadeSeen=" + HunterFadeSeen + " fadeMin=" + HunterFadeMin.ToString("0.00")
            + " fadeMax=" + HunterFadeMax.ToString("0.00") + " buffClip=" + HunterBuffClipSeen
            + " buffed=" + HunterHostBuffedFrames + " unbuffed=" + HunterHostUnbuffedFrames
            + " wolfBuff=" + HunterBuffEffectFrames + " " + HunterLastBuff;
        HunterObservation.N4 = retired
            ? (role == "A" ? "observed:native-body-retired" : "observed:replay-exit completions=" + HunterShowCompletions)
            : (role == "A" ? "INCOMPLETE(native-body-still-alive)" : "INCOMPLETE(replay-exit-not-observed)");
        HunterObservation.N5 = (HunterLocalPastFlagWritten ? "FAIL(client-wrote-past-flag) " : "")
            + "phantomVisible=" + HunterPhantomVisible + " phantomTalked=" + HunterPhantomTalked
            + " phantomActive=" + HunterPhantomActive + " phantomSprite=" + HunterPhantomSpriteSeen
            + " phantomSpriteActive=" + HunterPhantomSpriteActive
            + " phantomRenderer=" + HunterPhantomRendererOn
            + " camera=" + HunterEndingCamera + " playerWarped=" + HunterPlayerWarped
            + " playerMoved=" + HunterPlayerMoved + " dogWarped=" + HunterDogWarped
            + " dogSource=" + HunterDogSource + " dogProxyDistance=" + HunterDogProxyDistance
            + " freeze=" + HunterFreezeSeen + " timeTube=" + HunterTimeTubeSeen
            + " credits=" + HunterCreditsSeen + " creditsScrolled=" + HunterCreditsScrollSeen
            + " timeTubeFinished=" + HunterTimeTubeFinished + " victorySettlement=" + HunterVictorySettlement
            + " timeRestored=" + HunterTimeScaleRestored + " dialogueCommits=" + HunterAdvanceCommits
            + " endingRefusals=" + HunterEndingRefusals
            + " endingReplays=" + ReadPluginLong("guideEndingReplays")
            + " endingCompleted=" + ReadPluginLong("guideEndingCompleted")
            + " blockedWrites=" + ReadPluginLong("guideEndingAuthorityWritesBlocked");
        HunterObservation.notes2 = "deathShows=" + HunterDeathShows + " completions=" + HunterShowCompletions
            + " endingRefusals=" + HunterEndingRefusals + " bodyGone=" + HunterBodyGone
            + " lastClip=" + HunterLastClip + " lastTopClip=" + HunterLastTopClip
            + " lastCompanionClip=" + HunterLastCompanionClip + " companionIdentity=" + HunterCompanionIdentity
            + " bossIdentity=" + HunterBossIdentity + " bossState=" + HunterBossState
            + " error=" + HunterLastError + " role=" + role
            + " dialogueCommits=" + HunterAdvanceCommits + " pendingPress=" + HunterPressFrames
            + " N5=" + HunterObservation.N5;
        HunterObservation.notes = "audio-deferred-to-334";
        HunterObservation.status = HunterLastError.StartsWith("sample:", StringComparison.Ordinal)
            ? "FAIL(hunter-observer-exception)"
            : (clip && retired && endingBlocked
                ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(hunter-native-observation)");
        BossFixtureLogBoth("HUNTER-RESULT role=" + role + " clip=" + HunterDeathClipFrames
            + " shows=" + HunterDeathShows + " completions=" + HunterShowCompletions
            + " refusals=" + HunterEndingRefusals + " bodyGone=" + HunterBodyGone
            + " localPastFlag=" + HunterLocalPastFlagWritten
            + " topClips=" + HunterTopClips.Count + " childSeq=" + HunterChildSequence
            + " companionAwake=" + HunterCompanionAwakeFrames
            + " buffed=" + HunterHostBuffedFrames + " unbuffed=" + HunterHostUnbuffedFrames
            + " wolfBuff=" + HunterBuffEffectFrames + " error=" + HunterLastError
            + " status=" + HunterObservation.status);
    }
}
