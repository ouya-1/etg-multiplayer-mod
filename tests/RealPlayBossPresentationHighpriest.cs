// #89: the High Priest (大祭司) presentation across both peers -- the independent head and amulet
// sub-animators, the Mergo attack's black-room enter/exit and its vanish/return sub-state, and the
// clear-room darkness restore -- observed from the native fixture arena
// (tests/RealPlayProjectileInstanceArena.cs) and published as one bounded receipt per peer. The
// ticket's own closing conditions are docs/current/boss-presentation-discovery-20261016.md:825-853
// (independent acceptance) and :835-845 (this boss's cell matrix); its test id is
// boss-presentation/high-priest-normal and is planned_not_implemented on HEAD.
//
// What is driven and what is only read:
//   * The actor is bound at runtime from the live EnemyDatabase by the component family the originals
//     dereference (GenericIntroDoer + HighPriestIntroDoer + a boss HealthHaver + a unique
//     HighPriestMergoBehavior with its authored head animator and authored amulet child). No GUID is
//     guessed; rejections are counted.
//   * The entrance is the original's own public GenericIntroDoer.TriggerSequence (the arena is an
//     ENTRANCE room without a native boss trigger zone, so the trigger is explicitly recorded, exactly
//     like the #81/#84 precedents).
//   * The Mergo behaviour is wired through the engine's own Init/Start pair and pumped through its own
//     SetDeltaTime/Upkeep/Update/ContinuousUpdate/EndContinuousUpdate calls, the same order
//     BehaviorSpeculator.Update uses (decompiled/BehaviorSpeculator.cs:591-635). The pump never writes
//     a timer, never plays a clip and never toggles a sprite: the state machine, the room darkness and
//     the renderer/rigidbody toggles are the original's own code (decompiled/HighPriestMergoBehavior.cs).
//   * The death is the real HealthHaver.ApplyDamage chain; the original Mergo behaviour's own
//     OnActorPreDeath dark-room end (decompiled/HighPriestMergoBehavior.cs:198-205) is either reached
//     through the live BehaviorSpeculator subscription or dispatched once, explicitly, and the receipt
//     says which one happened.
//   * Role B never runs the native intro/sequence: its numbers come only from the product's own replica
//     tables (enemyStates, bossChildren, networkRooms) and the lighting values the product applied.
//
// Boundaries kept: no src change, no prefab/asset mutation, no collision/damage/VFX removal, no
// synthetic bullet or child object. Observations the arena cannot reach are named in uncovered/
// unobserved instead of being inferred from a similar boss. The client-side boss intro is a known
// product gap (src/EtgMultiplayerBosses.cs:199-233/:588/:791 only replay Gatling Gull) and is
// registered as UNCOVERED(product-gap:client-boss-intro-gull-only), never counted as a pass.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BossPresentationHighpriestInstanceId = "boss-presentation-highpriest";
    private const string BossPresentationHighpriestCaseId = "boss-presentation/high-priest-normal";
    private const int BossPresentationHighpriestIssue = 89;
    // Stable child identities the product itself resolves on both peers
    // (src/EtgMultiplayerBossChildren.cs:151-164/:197-208/:254-259).
    private const string BossPresentationHighpriestHeadPath = "$etgm-high-priest/head/";
    private const string BossPresentationHighpriestAmuletPath = "$etgm-high-priest/amulet/";
    private const string BossPresentationHighpriestCollectionName = "Boss_High_Priest_Collection";
    private const string BossPresentationHighpriestAmuletName = "amulet";

    // Authored numbers this ticket's matrix cites (decompiled/HighPriestMergoBehavior.cs:19-41,
    // :95-191; decompiled/HighPriestIntroDoer.cs:44-115). They are the expected values, never
    // written by this driver.
    private const float BossPresentationHighpriestDarknessFade = 1f;
    private const float BossPresentationHighpriestFireTime = 8f;
    private const float BossPresentationHighpriestFireMainMid = .8f;
    private const float BossPresentationHighpriestFireWallMid = .5f;

    // Bounded observation caps. Every overflow is counted and published, none is a silent skip.
    private const int BossPresentationHighpriestIntroRowsCap = 512;
    private const int BossPresentationHighpriestChildRowsCap = 512;
    private const int BossPresentationHighpriestStateRowsCap = 256;
    private const int BossPresentationHighpriestDarkRowsCap = 4096;
    private const int BossPresentationHighpriestCallRowsCap = 128;
    private const int BossPresentationHighpriestReplicaRowsCap = 512;
    private const int BossPresentationHighpriestRoomRowsCap = 512;
    private const int BossPresentationHighpriestCheckRowsCap = 256;
    private const int BossPresentationHighpriestFrameDeltaCap = 20000;

    private const int BossPresentationHighpriestIntroTimeoutSeconds = 40;
    private const int BossPresentationHighpriestMergoTimeoutSeconds = 45;
    private const int BossPresentationHighpriestFirstAttackTimeoutSeconds = 60;
    private const int BossPresentationHighpriestDeathTimeoutSeconds = 20;
    private const int BossPresentationHighpriestClearTimeoutSeconds = 20;
    private const int BossPresentationHighpriestReplicaTimeoutSeconds = 60;

    private bool BossPresentationHighpriestMode
    {
        get { return string.Equals(projectileInstanceId, BossPresentationHighpriestInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- run state
    private bool bossPresentationHighpriestRunning, bossPresentationHighpriestWriting;
    private bool bossPresentationHighpriestHarnessFailed, bossPresentationHighpriestProductFailed;
    private bool bossPresentationHighpriestHookInstalled;
    private string bossPresentationHighpriestStatus = "INCOMPLETE";
    private string bossPresentationHighpriestProblem;
    private string bossPresentationHighpriestStage = "setup";
    private int bossPresentationHighpriestStartedFrame = -1;
    private float bossPresentationHighpriestStartedSeconds;

    // binding
    private AIActor bossPresentationHighpriestPrefab, bossPresentationHighpriestActor;
    private GenericIntroDoer bossPresentationHighpriestGeneric;
    private HighPriestIntroDoer bossPresentationHighpriestSpecific;
    private HighPriestMergoBehavior bossPresentationHighpriestMergo;
    private HealthHaver bossPresentationHighpriestHealth;
    private RoomHandler bossPresentationHighpriestRoom;
    private PlayerController bossPresentationHighpriestPlayer;
    private tk2dBaseSprite bossPresentationHighpriestShadow;
    private tk2dBaseSprite bossPresentationHighpriestHeadSprite, bossPresentationHighpriestAmuletSprite;
    private tk2dSpriteAnimator bossPresentationHighpriestHeadAnimator, bossPresentationHighpriestAmuletAnimator;
    private tk2dSpriteAnimator bossPresentationHighpriestBodyAnimator;
    private bool bossPresentationHighpriestHasGeneric, bossPresentationHighpriestHasSpecific;
    private bool bossPresentationHighpriestHasMergo, bossPresentationHighpriestHasHead, bossPresentationHighpriestHasAmulet;
    private bool bossPresentationHighpriestHasShadow, bossPresentationHighpriestActorSpawned;
    private string bossPresentationHighpriestHeadName = "-", bossPresentationHighpriestAmuletName = "-";
    private string bossPresentationHighpriestHeadCollection = "-", bossPresentationHighpriestAmuletCollection = "-";
    private bool bossPresentationHighpriestHeadAmuletSeparate;
    private string bossPresentationHighpriestLastReplicaClip = "-";
    private int bossPresentationHighpriestBankScanned, bossPresentationHighpriestBankMatches;
    private int bossPresentationHighpriestRejectNoIntro, bossPresentationHighpriestRejectNoSpecific;
    private int bossPresentationHighpriestRejectNoHealth, bossPresentationHighpriestRejectNotBoss;
    private int bossPresentationHighpriestRejectNoMergo, bossPresentationHighpriestRejectNoHead;
    private int bossPresentationHighpriestRejectNoAmulet, bossPresentationHighpriestRejectDuplicate;
    private string bossPresentationHighpriestEnemyName = "-", bossPresentationHighpriestPrefabName = "-";
    private string bossPresentationHighpriestEnemyGuid = "-";
    // Mergo gating: the original behaviour is driven by its own readiness (health thresholds / cooldown),
    // so the fixture records why it is not ready and advances the health thresholds it asks for.
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestMergoGateRows =
        new List<Dictionary<string, object>>();
    private int bossPresentationHighpriestMergoGateRowsDropped;
    private string bossPresentationHighpriestMergoGateFirst = "-";
    private string bossPresentationHighpriestMergoGateLast = "-";
    private int bossPresentationHighpriestHealthGateDamageCount;
    private float bossPresentationHighpriestHealthGateDamageTotal;
    private float[] bossPresentationHighpriestMergoHealthThresholds = new float[0];
    private bool bossPresentationHighpriestReplicaActorSeen, bossPresentationHighpriestReplicaShadow;

    // intro
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestIntroHeadRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestIntroAmuletRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestPhaseRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestBodyClipRows =
        new List<Dictionary<string, object>>();
    private readonly Dictionary<int, int> bossPresentationHighpriestPhaseFrames = new Dictionary<int, int>();
    private readonly HashSet<int> bossPresentationHighpriestPhasesSeen = new HashSet<int>();
    private readonly HashSet<string> bossPresentationHighpriestHeadClips = new HashSet<string>();
    private readonly HashSet<string> bossPresentationHighpriestAmuletClips = new HashSet<string>();
    private readonly HashSet<string> bossPresentationHighpriestBodyClips = new HashSet<string>();
    private readonly HashSet<int> bossPresentationHighpriestHeadSpriteIds = new HashSet<int>();
    private readonly HashSet<int> bossPresentationHighpriestAmuletSpriteIds = new HashSet<int>();
    private int bossPresentationHighpriestIntroRowsDropped;
    private int bossPresentationHighpriestUnknownPhases;
    private int bossPresentationHighpriestLastPhase = -1;
    private int bossPresentationHighpriestHeadDisabledFrames, bossPresentationHighpriestHeadAnimatorDisabledFrames;
    private int bossPresentationHighpriestHeadEnabledRestoredFrame = -1;
    private int bossPresentationHighpriestCleanupReenabledFrame = -1;
    private bool bossPresentationHighpriestIsBossIntroSeen;
    private bool bossPresentationHighpriestShowHeadObserved, bossPresentationHighpriestGunAppearObserved;
    private bool bossPresentationHighpriestRecloakObserved;
    private int bossPresentationHighpriestTriggerExplicit = 1;
    private int bossPresentationHighpriestTriggerFrame = -1;
    private int bossPresentationHighpriestIntroBeginFrame = -1;
    private int bossPresentationHighpriestIntroEndFrame = -1;
    private bool bossPresentationHighpriestIntroCompleted;
    private string bossPresentationHighpriestLastHeadClip = "-", bossPresentationHighpriestLastAmuletClip = "-";
    private string bossPresentationHighpriestLastBodyClip = "-";

    // mergo attack sub-state
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestStateRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestVanishRows =
        new List<Dictionary<string, object>>();
    private readonly HashSet<string> bossPresentationHighpriestStatesSeen = new HashSet<string>();
    private readonly HashSet<int> bossPresentationHighpriestMergoIntroPhases = new HashSet<int>();
    private string bossPresentationHighpriestLastState = "-";
    private int bossPresentationHighpriestStateRowsDropped, bossPresentationHighpriestVanishRowsDropped;
    private int bossPresentationHighpriestAttackIndex;
    private int bossPresentationHighpriestMergoUpdates, bossPresentationHighpriestMergoContinuousFrames;
    private int bossPresentationHighpriestMergoIntroViolationFrames;
    private bool bossPresentationHighpriestMergoStarted, bossPresentationHighpriestMergoFinished;
    private bool bossPresentationHighpriestMergoEndCalled;
    private float bossPresentationHighpriestShadowAlphaMin = float.NaN;
    private float bossPresentationHighpriestShadowAlphaMax = float.NaN;
    private int bossPresentationHighpriestRenderersOffFrame = -1, bossPresentationHighpriestRenderersOnFrame = -1;
    private int bossPresentationHighpriestSpecDisabledFrame = -1, bossPresentationHighpriestSpecEnabledFrame = -1;
    private int bossPresentationHighpriestBodyHiddenFrames, bossPresentationHighpriestBodyVisibleAfterVanishFrames;
    private int bossPresentationHighpriestFireFrames;
    private int bossPresentationHighpriestAttackStarts, bossPresentationHighpriestAttackEnds;
    private int bossPresentationHighpriestFirstAttackStartFrame = -1, bossPresentationHighpriestFirstAttackEndFrame = -1;
    private int bossPresentationHighpriestSecondAttackStartFrame = -1;

    // darkness (Mergo black room)
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestDarkRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestDarkCallRows =
        new List<Dictionary<string, object>>();
    private int bossPresentationHighpriestDarkRowsDropped, bossPresentationHighpriestDarkCallRowsDropped;
    private bool bossPresentationHighpriestLastDark;
    private bool bossPresentationHighpriestDarkSeen;
    private int bossPresentationHighpriestDarkRowCount;
    private int bossPresentationHighpriestCombatEnterFrame = -1;
    private int bossPresentationHighpriestPhaseExitFrame = -1;
    private int bossPresentationHighpriestPhaseEnterFrame = -1;
    private int bossPresentationHighpriestClearRestoreFrame = -1;
    private int bossPresentationHighpriestPreDeathEndFrame = -1;
    private bool bossPresentationHighpriestPreDeathExplicitDispatch;
    private bool bossPresentationHighpriestClearRestoreForced;
    private float bossPresentationHighpriestCombatEnterAmbient = float.NaN;
    private float bossPresentationHighpriestCombatEnterPointMultiplier = float.NaN;
    private float bossPresentationHighpriestLastAmbient = float.NaN;
    private float bossPresentationHighpriestLastPointMultiplier = float.NaN;
    private bool bossPresentationHighpriestLastPlayerIsLight;

    // death / clear
    private bool bossPresentationHighpriestDeathViaHealthHaver;
    private int bossPresentationHighpriestDeathFrame = -1;
    private int bossPresentationHighpriestActorDestroyedFrame = -1;
    private int bossPresentationHighpriestRoomClearedFrame = -1;
    private int bossPresentationHighpriestClearObservedFrame = -1;
    private int bossPresentationHighpriestActiveEnemiesAfterDeath = -1;

    // role B: product replica tables
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestReplicaRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestHeadChildRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestAmuletChildRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestOtherChildRows =
        new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestRoomRows =
        new List<Dictionary<string, object>>();
    private readonly HashSet<string> bossPresentationHighpriestChildPathsSeen = new HashSet<string>();
    private readonly HashSet<int> bossPresentationHighpriestHeadChildSpriteIds = new HashSet<int>();
    private readonly HashSet<int> bossPresentationHighpriestAmuletChildSpriteIds = new HashSet<int>();
    private readonly List<int> bossPresentationHighpriestReplicaClipIndices = new List<int>();
    private readonly List<string> bossPresentationHighpriestReplicaClips = new List<string>();
    private int bossPresentationHighpriestReplicaSamples, bossPresentationHighpriestReplicaOnScreen;
    private int bossPresentationHighpriestReplicaFirstFrame = -1, bossPresentationHighpriestReplicaLastFrame = -1;
    private int bossPresentationHighpriestReplicaRowsDropped, bossPresentationHighpriestChildRowsDropped;
    private int bossPresentationHighpriestHeadChildSamples, bossPresentationHighpriestAmuletChildSamples;
    private int bossPresentationHighpriestOtherChildSamples;
    private int bossPresentationHighpriestHeadChildVisibleFrames, bossPresentationHighpriestAmuletChildVisibleFrames;
    private int bossPresentationHighpriestRoomRowsDropped;
    private bool bossPresentationHighpriestReplicaSeen, bossPresentationHighpriestReplicaRemoved;
    private bool bossPresentationHighpriestReplicaDarkSeen, bossPresentationHighpriestReplicaDarkCleared;
    private int bossPresentationHighpriestReplicaDarkFrame = -1;
    private int bossPresentationHighpriestReplicaClearFrame = -1;

    // checks / frame samples
    private readonly List<Dictionary<string, object>> bossPresentationHighpriestChecks =
        new List<Dictionary<string, object>>();
    private readonly Dictionary<string, List<string>> bossPresentationHighpriestGroups =
        new Dictionary<string, List<string>>();
    private readonly List<string> bossPresentationHighpriestGroupsOrder = new List<string>();
    private readonly List<string> bossPresentationHighpriestUnobserved = new List<string>();
    private readonly List<string> bossPresentationHighpriestUncovered = new List<string>();
    private readonly List<float> bossPresentationHighpriestFrameDeltas = new List<float>();
    private int bossPresentationHighpriestCheckRowsDropped, bossPresentationHighpriestFrameDeltasDropped;

    // ---------------------------------------------------------------- harmony: native darkness calls
    // Read-only postfixes on the two public RoomHandler entry points the original behaviours call
    // (decompiled/HighPriestMergoBehavior.cs:107/:128/:186/:202, decompiled/Dungeonator/RoomHandler.cs:704-728).
    // They do not change the coroutine, the values or the result; they only stamp the frame the call
    // happened and the state it left behind, so the three darkness moments can be attributed without
    // guessing. The product's own hook is on the private coroutine (src/EtgMultiplayerRoomLighting.cs:62).
    private void InstallBossPresentationHighpriestDiagnostics(Harmony observation)
    {
        if (!BossPresentationHighpriestMode) return;
        try
        {
            MethodInfo darken = AccessTools.Method(typeof(RoomHandler), "BecomeTerrifyingDarkRoom");
            MethodInfo lighten = AccessTools.Method(typeof(RoomHandler), "EndTerrifyingDarkRoom");
            if (darken == null || lighten == null)
            {
                bossPresentationHighpriestStatus = "FAIL_HARNESS";
                bossPresentationHighpriestProblem = "RoomHandler Become/EndTerrifyingDarkRoom are missing";
                Log("HIGHPRIEST presentation hook missing: " + bossPresentationHighpriestProblem);
                return;
            }
            observation.Patch(darken, postfix: new HarmonyMethod(typeof(RealPlayProbe),
                "BossPresentationHighpriestDarkenPostfix"));
            observation.Patch(lighten, postfix: new HarmonyMethod(typeof(RealPlayProbe),
                "BossPresentationHighpriestLightenPostfix"));
            bossPresentationHighpriestHookInstalled = true;
            Log("HIGHPRIEST presentation darkness hooks installed");
        }
        catch (Exception error)
        {
            bossPresentationHighpriestStatus = "FAIL_HARNESS";
            bossPresentationHighpriestProblem = "darkness hook installation threw: " + error;
            Log("HIGHPRIEST presentation hook failed: " + error);
        }
    }

    private static void BossPresentationHighpriestDarkenPostfix(RoomHandler __instance,
        float duration, float goalIntensity, float lightIntensity, string wwiseEvent)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationHighpriestMode || !probe.bossPresentationHighpriestRunning) return;
        probe.BossPresentationHighpriestRecordDarknessCall(true, __instance, duration, goalIntensity,
            lightIntensity, wwiseEvent);
    }

    private static void BossPresentationHighpriestLightenPostfix(RoomHandler __instance,
        float duration, float goalIntensity, float lightIntensity, string wwiseEvent)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationHighpriestMode || !probe.bossPresentationHighpriestRunning) return;
        probe.BossPresentationHighpriestRecordDarknessCall(false, __instance, duration, goalIntensity,
            lightIntensity, wwiseEvent);
    }

    private void BossPresentationHighpriestRecordDarknessCall(bool become, RoomHandler room,
        float duration, float goalIntensity, float lightIntensity, string wwiseEvent)
    {
        bool darkAfter = room != null && room.IsDarkAndTerrifying;
        if (bossPresentationHighpriestDarkCallRows.Count >= BossPresentationHighpriestCallRowsCap)
            bossPresentationHighpriestDarkCallRowsDropped++;
        else
            bossPresentationHighpriestDarkCallRows.Add(ChancebulonObject(
                "frame", Time.frameCount,
                "seconds", Time.realtimeSinceStartup - bossPresentationHighpriestStartedSeconds,
                "stage", bossPresentationHighpriestStage,
                "kind", become ? "become" : "end",
                "duration", duration, "goalIntensity", goalIntensity,
                "lightIntensity", lightIntensity, "wwise", wwiseEvent ?? "-",
                "darkAfter", darkAfter));
        Log("HIGHPRIEST-DARKNESS-CALL role=" + role + " kind=" + (become ? "become" : "end")
            + " frame=" + Time.frameCount + " stage=" + bossPresentationHighpriestStage
            + " darkAfter=" + darkAfter);
        if (become && bossPresentationHighpriestIntroCompleted && bossPresentationHighpriestCombatEnterFrame < 0)
        {
            bossPresentationHighpriestCombatEnterFrame = Time.frameCount;
            bossPresentationHighpriestCombatEnterAmbient = bossPresentationHighpriestLastAmbient;
            bossPresentationHighpriestCombatEnterPointMultiplier = bossPresentationHighpriestLastPointMultiplier;
        }
        else if (become && bossPresentationHighpriestFirstAttackEndFrame >= 0
            && bossPresentationHighpriestPhaseEnterFrame < 0)
            bossPresentationHighpriestPhaseEnterFrame = Time.frameCount;
        else if (!become && bossPresentationHighpriestAttackIndex >= 1
            && bossPresentationHighpriestPhaseExitFrame < 0 && bossPresentationHighpriestCombatEnterFrame >= 0
            && bossPresentationHighpriestPhaseEnterFrame < 0)
            bossPresentationHighpriestPhaseExitFrame = Time.frameCount;
        else if (!become && bossPresentationHighpriestDeathFrame >= 0
            && bossPresentationHighpriestPreDeathEndFrame < 0)
            bossPresentationHighpriestPreDeathEndFrame = Time.frameCount;
    }

    // ---------------------------------------------------------------- discovery
    private bool DiscoverBossPresentationHighpriest(out string problem)
    {
        problem = null;
        bossPresentationHighpriestBankScanned = 0;
        bossPresentationHighpriestBankMatches = 0;
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        AIActor best = null;
        string bestName = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            bossPresentationHighpriestBankScanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            GenericIntroDoer generic = prefab.GetComponent<GenericIntroDoer>();
            HighPriestIntroDoer specific = prefab.GetComponent<HighPriestIntroDoer>();
            if (generic == null) { bossPresentationHighpriestRejectNoIntro++; continue; }
            if (specific == null) { bossPresentationHighpriestRejectNoSpecific++; continue; }
            HealthHaver health = prefab.healthHaver;
            if (health == null) { bossPresentationHighpriestRejectNoHealth++; continue; }
            if (!health.IsBoss) { bossPresentationHighpriestRejectNotBoss++; continue; }
            HighPriestMergoBehavior mergo = FindBossPresentationHighpriestMergo(prefab);
            if (mergo == null) { bossPresentationHighpriestRejectNoMergo++; continue; }
            if (specific.head == null || specific.head.sprite == null) { bossPresentationHighpriestRejectNoHead++; continue; }
            if (FindBossPresentationHighpriestAmulet(prefab) == null) { bossPresentationHighpriestRejectNoAmulet++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            if (candidates.Count <= 8)
                Log("HIGHPRIEST-SCAN entry=" + entry.name + " prefab=" + prefab.name + " guid=" + prefab.EnemyGuid
                    + " intro=" + generic.GetType().Name + " specific=" + specific.GetType().Name
                    + " mergo=" + mergo.GetType().Name);
        }
        bossPresentationHighpriestBankMatches = candidates.Count;
        if (candidates.Count > 0)
        {
            candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
                return String.CompareOrdinal(a.Key, b.Key);
            });
            for (int i = 1; i < candidates.Count; i++) bossPresentationHighpriestRejectDuplicate++;
            best = candidates[0].Value;
            bestName = candidates[0].Key;
        }
        if (best == null)
        {
            problem = "No EnemyDatabase prefab carries the High Priest component family (scanned="
                + bossPresentationHighpriestBankScanned + ", noIntro=" + bossPresentationHighpriestRejectNoIntro
                + ", noSpecific=" + bossPresentationHighpriestRejectNoSpecific
                + ", noHealth=" + bossPresentationHighpriestRejectNoHealth
                + ", notBoss=" + bossPresentationHighpriestRejectNotBoss
                + ", noMergo=" + bossPresentationHighpriestRejectNoMergo
                + ", noHead=" + bossPresentationHighpriestRejectNoHead
                + ", noAmulet=" + bossPresentationHighpriestRejectNoAmulet + ").";
            return false;
        }
        bossPresentationHighpriestPrefab = best;
        bossPresentationHighpriestEnemyName = bestName;
        bossPresentationHighpriestPrefabName = best.name;
        bossPresentationHighpriestEnemyGuid = best.EnemyGuid;
        return true;
    }

    private static HighPriestMergoBehavior FindBossPresentationHighpriestMergo(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return null;
        List<AttackBehaviorBase> roots = actor.behaviorSpeculator.AttackBehaviors;
        HighPriestMergoBehavior result = null;
        Stack<AttackBehaviorBase> pending = new Stack<AttackBehaviorBase>(roots);
        HashSet<AttackBehaviorBase> visited = new HashSet<AttackBehaviorBase>();
        while (pending.Count != 0)
        {
            AttackBehaviorBase behavior = pending.Pop();
            if (behavior == null || !visited.Add(behavior)) continue;
            if (visited.Count > 256) return null;
            HighPriestMergoBehavior match = behavior as HighPriestMergoBehavior;
            if (match != null)
            {
                if (result != null) return null; // ambiguous authoring: do not guess
                result = match;
            }
            IAttackBehaviorGroup group = behavior as IAttackBehaviorGroup;
            if (group != null)
            {
                if (group.Count < 0 || group.Count > 256) return null;
                for (int i = 0; i < group.Count; i++) pending.Push(group.GetAttackBehavior(i));
            }
        }
        return result;
    }

    // The product resolves the authored amulet by identity, never by guessing
    // (src/EtgMultiplayerBossChildren.cs:151-164). This fixture uses the same identity so both sides
    // talk about the same object.
    private static tk2dBaseSprite FindBossPresentationHighpriestAmulet(AIActor actor)
    {
        if (actor == null || actor.GetComponent<HighPriestIntroDoer>() == null) return null;
        tk2dBaseSprite result = null;
        foreach (tk2dBaseSprite source in actor.GetComponentsInChildren<tk2dBaseSprite>(true))
        {
            if (source == null || source == actor.sprite || source.IsOutlineSprite
                || source.transform.parent != actor.transform
                || source.transform.name != BossPresentationHighpriestAmuletName
                || source.Collection == null
                || source.Collection.name != BossPresentationHighpriestCollectionName) continue;
            if (result != null && result != source) return null;
            result = source;
        }
        return result;
    }

    // ---------------------------------------------------------------- per-frame observer
    private void ObserveBossPresentationHighpriestFrame()
    {
        if (!bossPresentationHighpriestRunning) return;
        if (bossPresentationHighpriestFrameDeltas.Count < BossPresentationHighpriestFrameDeltaCap)
            bossPresentationHighpriestFrameDeltas.Add(Time.unscaledDeltaTime);
        else bossPresentationHighpriestFrameDeltasDropped++;
        try
        {
            if (role == "A") BossPresentationHighpriestObserveAuthority();
            else BossPresentationHighpriestObserveReplica();
        }
        catch (Exception error)
        {
            if (bossPresentationHighpriestProblem == null)
                bossPresentationHighpriestProblem = "frame observation threw: " + error;
        }
    }

    private static bool BossPresentationHighpriestRendererVisible(tk2dBaseSprite sprite)
    {
        return sprite != null && sprite.renderer != null && sprite.renderer.enabled
            && sprite.gameObject != null && sprite.gameObject.activeInHierarchy;
    }

    private static string BossPresentationHighpriestClipName(tk2dSpriteAnimator animator)
    {
        if (animator == null) return "-";
        try { return animator.CurrentClip == null ? "-" : animator.CurrentClip.name; }
        catch (Exception) { return "?"; }
    }

    private static int BossPresentationHighpriestFrameIndex(tk2dSpriteAnimator animator)
    {
        if (animator == null) return -1;
        try { return animator.CurrentFrame; }
        catch (Exception) { return -1; }
    }

    private void BossPresentationHighpriestObserveAuthority()
    {
        BossPresentationHighpriestSampleDarkness();
        BossPresentationHighpriestLateResolveChildren();
        BossPresentationHighpriestTrackHeadAmuletState();
        if (bossPresentationHighpriestStage == "intro") BossPresentationHighpriestSampleIntro();
        else if (bossPresentationHighpriestStage == "mergo" || bossPresentationHighpriestStage == "mergo2")
        {
            // The original behaviour is only driven while the fixture is in the Mergo window; without this
            // call the state machine would never leave Idle (w1/w2 receipts: updates=0, statesSeen=[Idle]).
            BossPresentationHighpriestPumpMergo();
            BossPresentationHighpriestSampleMergo();
        }
        else if (bossPresentationHighpriestStage == "death" || bossPresentationHighpriestStage == "clear")
            BossPresentationHighpriestSampleDeathAndClear();
    }

    private void BossPresentationHighpriestSampleDarkness()
    {
        RoomHandler room = bossPresentationHighpriestRoom;
        if (room == null) return;
        bool dark = room.IsDarkAndTerrifying;
        float ambient = RenderSettings.ambientIntensity;
        float point = Pixelator.HasInstance ? Pixelator.Instance.pointLightMultiplier : -1f;
        bool playerLight = false;
        float radius = 0f, intensity = 0f;
        Color color = Color.white;
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            if (dungeon != null)
            {
                playerLight = dungeon.PlayerIsLight;
                radius = dungeon.PlayerLightRadius;
                intensity = dungeon.PlayerLightIntensity;
                color = dungeon.PlayerLightColor;
            }
        }
        catch (Exception) { }
        bossPresentationHighpriestLastAmbient = ambient;
        bossPresentationHighpriestLastPointMultiplier = point;
        bossPresentationHighpriestLastPlayerIsLight = playerLight;
        bool changed = dark != bossPresentationHighpriestLastDark;
        bossPresentationHighpriestLastDark = dark;
        if (dark) bossPresentationHighpriestDarkSeen = true;
        bossPresentationHighpriestDarkRowCount++;
        if (!changed && bossPresentationHighpriestDarkRowCount % 10 != 0) return;
        if (bossPresentationHighpriestDarkRows.Count >= BossPresentationHighpriestDarkRowsCap)
        {
            bossPresentationHighpriestDarkRowsDropped++;
            return;
        }
        bossPresentationHighpriestDarkRows.Add(ChancebulonObject(
            "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossPresentationHighpriestStartedSeconds,
            "stage", bossPresentationHighpriestStage,
            "dark", dark, "ambient", ambient, "pointMultiplier", point,
            "playerIsLight", playerLight, "playerLightRadius", radius,
            "playerLightIntensity", intensity,
            "colorR", color.r, "colorG", color.g, "colorB", color.b, "colorA", color.a));
    }

    private void BossPresentationHighpriestSampleIntro()
    {
        if (bossPresentationHighpriestActor == null) return;
        bool intro = BossPresentationHighpriestReadIsBossIntro();
        if (intro) bossPresentationHighpriestIsBossIntroSeen = true;
        int phase = BossPresentationHighpriestReadGenericPhase();
        if (phase >= 0)
        {
            if (phase > 5) bossPresentationHighpriestUnknownPhases++;
            if (phase != bossPresentationHighpriestLastPhase)
            {
                bossPresentationHighpriestPhasesSeen.Add(phase);
                bossPresentationHighpriestLastPhase = phase;
                if (bossPresentationHighpriestPhaseRows.Count < 32)
                    bossPresentationHighpriestPhaseRows.Add(ChancebulonObject("phase", phase,
                        "frame", Time.frameCount,
                        "seconds", Time.realtimeSinceStartup - bossPresentationHighpriestStartedSeconds));
            }
            int frames;
            bossPresentationHighpriestPhaseFrames.TryGetValue(phase, out frames);
            bossPresentationHighpriestPhaseFrames[phase] = frames + 1;
        }
        string bodyClip = BossPresentationHighpriestClipName(bossPresentationHighpriestBodyAnimator);
        if (!string.Equals(bodyClip, bossPresentationHighpriestLastBodyClip, StringComparison.Ordinal))
        {
            bossPresentationHighpriestLastBodyClip = bodyClip;
            bossPresentationHighpriestBodyClips.Add(bodyClip);
            if (bossPresentationHighpriestBodyClipRows.Count < 64)
                bossPresentationHighpriestBodyClipRows.Add(ChancebulonObject("clip", bodyClip,
                    "frame", Time.frameCount,
                    "seconds", Time.realtimeSinceStartup - bossPresentationHighpriestStartedSeconds));
            if (bodyClip.IndexOf("intro", StringComparison.OrdinalIgnoreCase) >= 0
                || bodyClip.IndexOf("recloak", StringComparison.OrdinalIgnoreCase) >= 0)
                bossPresentationHighpriestRecloakObserved = true;
        }
        BossPresentationHighpriestSampleHeadRow(intro, phase);
        BossPresentationHighpriestSampleAmuletRow(intro, phase);
    }

    // The head and the amulet each run their own animator, so their frame identity is tracked over
    // the whole run (the client frame-set subset check compares against this run-wide set) while the
    // per-frame rows are only published during the entrance window.
    // The prefab's head animator can be assigned after Awake (the same reason the original's own
    // intro doer only shows the head once the "show_head" event fires), so a missing sprite is
    // re-resolved once per frame instead of being frozen as absent at spawn time.
    private void BossPresentationHighpriestLateResolveChildren()
    {
        if (role != "A") return;
        if (bossPresentationHighpriestActor == null) return;
        if (bossPresentationHighpriestHeadSprite == null && bossPresentationHighpriestSpecific != null
            && bossPresentationHighpriestSpecific.head != null)
        {
            bossPresentationHighpriestHeadSprite = bossPresentationHighpriestSpecific.head.sprite;
            bossPresentationHighpriestHeadAnimator = bossPresentationHighpriestSpecific.head.spriteAnimator;
        }
        if (bossPresentationHighpriestAmuletSprite == null)
            bossPresentationHighpriestAmuletSprite = FindBossPresentationHighpriestAmulet(bossPresentationHighpriestActor);
        if (bossPresentationHighpriestAmuletSprite != null && bossPresentationHighpriestAmuletAnimator == null)
            bossPresentationHighpriestAmuletAnimator = bossPresentationHighpriestAmuletSprite.GetComponent<tk2dSpriteAnimator>();
        // GameActor.CreateShadow runs after Awake, so a spawn-time probe legitimately sees no shadow;
        // the shadow is re-probed here and the binding is only claimed once it really exists.
        if (bossPresentationHighpriestShadow == null) bossPresentationHighpriestShadow = BossPresentationHighpriestShadowSprite();
        if (bossPresentationHighpriestShadow != null) bossPresentationHighpriestHasShadow = true;
        if (bossPresentationHighpriestHeadSprite != null && !bossPresentationHighpriestHasHead
            && bossPresentationHighpriestHeadAnimator != null)
        {
            bossPresentationHighpriestHasHead = true;
            bossPresentationHighpriestHeadName = bossPresentationHighpriestHeadSprite.name;
            bossPresentationHighpriestHeadCollection = bossPresentationHighpriestHeadSprite.Collection == null
                ? "-" : bossPresentationHighpriestHeadSprite.Collection.name;
        }
        if (bossPresentationHighpriestAmuletSprite != null && !bossPresentationHighpriestHasAmulet)
        {
            bossPresentationHighpriestHasAmulet = true;
            bossPresentationHighpriestAmuletName = bossPresentationHighpriestAmuletSprite.name;
            bossPresentationHighpriestAmuletCollection = bossPresentationHighpriestAmuletSprite.Collection == null
                ? "-" : bossPresentationHighpriestAmuletSprite.Collection.name;
        }
        bossPresentationHighpriestHeadAmuletSeparate = bossPresentationHighpriestHeadSprite != null
            && bossPresentationHighpriestAmuletSprite != null
            && bossPresentationHighpriestHeadSprite != bossPresentationHighpriestAmuletSprite
            && bossPresentationHighpriestHeadName != bossPresentationHighpriestAmuletName
            && Vector2.Distance(bossPresentationHighpriestHeadSprite.transform.position,
                bossPresentationHighpriestAmuletSprite.transform.position) > .25f;
    }

    private void BossPresentationHighpriestTrackHeadAmuletState()
    {
        tk2dBaseSprite head = bossPresentationHighpriestHeadSprite;
        if (head != null)
        {
            if (bossPresentationHighpriestHeadSpriteIds.Count < 4096) bossPresentationHighpriestHeadSpriteIds.Add(head.spriteId);
            string headClip = BossPresentationHighpriestClipName(bossPresentationHighpriestHeadAnimator);
            if (!string.Equals(headClip, bossPresentationHighpriestLastHeadClip, StringComparison.Ordinal))
            {
                bossPresentationHighpriestLastHeadClip = headClip;
                bossPresentationHighpriestHeadClips.Add(headClip);
                if (headClip.IndexOf("gun_appear", StringComparison.OrdinalIgnoreCase) >= 0)
                    bossPresentationHighpriestGunAppearObserved = true;
            }
            AIAnimator animator = bossPresentationHighpriestSpecific == null ? null : bossPresentationHighpriestSpecific.head;
            bool headEnabled = animator != null && animator.enabled;
            bool animatorEnabled = bossPresentationHighpriestHeadAnimator != null
                && bossPresentationHighpriestHeadAnimator.enabled;
            if (!headEnabled)
            {
                bossPresentationHighpriestHeadDisabledFrames++;
                bossPresentationHighpriestShowHeadObserved = true;
            }
            else if (bossPresentationHighpriestHeadDisabledFrames > 0 && bossPresentationHighpriestHeadEnabledRestoredFrame < 0)
                bossPresentationHighpriestHeadEnabledRestoredFrame = Time.frameCount;
            if (!animatorEnabled) bossPresentationHighpriestHeadAnimatorDisabledFrames++;
            else if (bossPresentationHighpriestHeadAnimatorDisabledFrames > 0
                && bossPresentationHighpriestCleanupReenabledFrame < 0)
                bossPresentationHighpriestCleanupReenabledFrame = Time.frameCount;
        }
        tk2dBaseSprite amulet = bossPresentationHighpriestAmuletSprite;
        if (amulet != null)
        {
            if (bossPresentationHighpriestAmuletSpriteIds.Count < 4096) bossPresentationHighpriestAmuletSpriteIds.Add(amulet.spriteId);
            string amuletClip = BossPresentationHighpriestClipName(bossPresentationHighpriestAmuletAnimator);
            if (!string.Equals(amuletClip, bossPresentationHighpriestLastAmuletClip, StringComparison.Ordinal))
            {
                bossPresentationHighpriestLastAmuletClip = amuletClip;
                bossPresentationHighpriestAmuletClips.Add(amuletClip);
            }
        }
    }

    private void BossPresentationHighpriestSampleHeadRow(bool intro, int phase)
    {
        tk2dBaseSprite sprite = bossPresentationHighpriestHeadSprite;
        if (sprite == null) return;
        if (bossPresentationHighpriestIntroHeadRows.Count >= BossPresentationHighpriestIntroRowsCap)
        {
            bossPresentationHighpriestIntroRowsDropped++;
            return;
        }
        AIAnimator head = bossPresentationHighpriestSpecific == null ? null : bossPresentationHighpriestSpecific.head;
        bossPresentationHighpriestIntroHeadRows.Add(ChancebulonObject(
            "frame", Time.frameCount, "intro", intro, "phase", phase,
            "clip", BossPresentationHighpriestClipName(bossPresentationHighpriestHeadAnimator),
            "frameIndex", BossPresentationHighpriestFrameIndex(bossPresentationHighpriestHeadAnimator),
            "spriteId", sprite.spriteId, "spriteName", sprite.name,
            "collection", sprite.Collection == null ? "-" : sprite.Collection.name,
            "headEnabled", head != null && head.enabled,
            "animatorEnabled", bossPresentationHighpriestHeadAnimator != null && bossPresentationHighpriestHeadAnimator.enabled,
            "renderer", BossPresentationHighpriestRendererVisible(sprite),
            "x", sprite.transform.position.x, "y", sprite.transform.position.y,
            "heightOffGround", sprite.HeightOffGround));
    }

    private void BossPresentationHighpriestSampleAmuletRow(bool intro, int phase)
    {
        tk2dBaseSprite sprite = bossPresentationHighpriestAmuletSprite;
        if (sprite == null) return;
        if (bossPresentationHighpriestIntroAmuletRows.Count >= BossPresentationHighpriestIntroRowsCap)
        {
            bossPresentationHighpriestIntroRowsDropped++;
            return;
        }
        bossPresentationHighpriestIntroAmuletRows.Add(ChancebulonObject(
            "frame", Time.frameCount, "intro", intro, "phase", phase,
            "clip", BossPresentationHighpriestClipName(bossPresentationHighpriestAmuletAnimator),
            "frameIndex", BossPresentationHighpriestFrameIndex(bossPresentationHighpriestAmuletAnimator),
            "spriteId", sprite.spriteId, "spriteName", sprite.name,
            "collection", sprite.Collection == null ? "-" : sprite.Collection.name,
            "animatorEnabled", bossPresentationHighpriestAmuletAnimator != null && bossPresentationHighpriestAmuletAnimator.enabled,
            "renderer", BossPresentationHighpriestRendererVisible(sprite),
            "x", sprite.transform.position.x, "y", sprite.transform.position.y,
            "heightOffGround", sprite.HeightOffGround));
    }

    private void BossPresentationHighpriestSampleMergo()
    {
        if (bossPresentationHighpriestActor == null || bossPresentationHighpriestMergo == null) return;
        string state = BossPresentationHighpriestReadState(bossPresentationHighpriestMergo);
        if (!string.Equals(state, bossPresentationHighpriestLastState, StringComparison.Ordinal))
        {
            bossPresentationHighpriestLastState = state;
            bossPresentationHighpriestStatesSeen.Add(state);
            if (bossPresentationHighpriestStateRows.Count < BossPresentationHighpriestStateRowsCap)
                bossPresentationHighpriestStateRows.Add(ChancebulonObject("state", state,
                    "attack", bossPresentationHighpriestAttackIndex, "frame", Time.frameCount,
                    "seconds", Time.realtimeSinceStartup - bossPresentationHighpriestStartedSeconds,
                    "dark", bossPresentationHighpriestRoom != null && bossPresentationHighpriestRoom.IsDarkAndTerrifying));
            else bossPresentationHighpriestStateRowsDropped++;
            Log("HIGHPRIEST-MERGO state=" + state + " attack=" + bossPresentationHighpriestAttackIndex
                + " frame=" + Time.frameCount);
        }
        bool intro = BossPresentationHighpriestReadIsBossIntro();
        int phase = BossPresentationHighpriestReadGenericPhase();
        if (phase >= 0 && bossPresentationHighpriestMergoIntroPhases.Count < 16)
            bossPresentationHighpriestMergoIntroPhases.Add(phase);
        if (intro || (phase >= 0 && bossPresentationHighpriestIntroCompleted && phase < 5))
            bossPresentationHighpriestMergoIntroViolationFrames++;
        tk2dBaseSprite body = bossPresentationHighpriestActor.sprite;
        bool bodyVisible = BossPresentationHighpriestRendererVisible(body);
        if (!bodyVisible) bossPresentationHighpriestBodyHiddenFrames++;
        else if (bossPresentationHighpriestBodyHiddenFrames > 0) bossPresentationHighpriestBodyVisibleAfterVanishFrames++;
        if (body != null && body.renderer != null && !body.renderer.enabled && bossPresentationHighpriestRenderersOffFrame < 0)
        {
            bossPresentationHighpriestRenderersOffFrame = Time.frameCount;
            bossPresentationHighpriestRenderersOnFrame = -1;
        }
        if (body != null && body.renderer != null && body.renderer.enabled && bossPresentationHighpriestRenderersOffFrame >= 0
            && bossPresentationHighpriestRenderersOnFrame < 0)
            bossPresentationHighpriestRenderersOnFrame = Time.frameCount;
        if (bossPresentationHighpriestActor.specRigidbody != null)
        {
            if (!bossPresentationHighpriestActor.specRigidbody.enabled && bossPresentationHighpriestSpecDisabledFrame < 0)
                bossPresentationHighpriestSpecDisabledFrame = Time.frameCount;
            if (bossPresentationHighpriestActor.specRigidbody.enabled && bossPresentationHighpriestSpecDisabledFrame >= 0
                && bossPresentationHighpriestSpecEnabledFrame < 0)
                bossPresentationHighpriestSpecEnabledFrame = Time.frameCount;
        }
        if (string.Equals(state, "Firing", StringComparison.Ordinal)) bossPresentationHighpriestFireFrames++;
        if (bossPresentationHighpriestShadow == null) bossPresentationHighpriestShadow = BossPresentationHighpriestShadowSprite();
        if (bossPresentationHighpriestShadow != null)
        {
            float alpha = bossPresentationHighpriestShadow.color.a;
            if (float.IsNaN(bossPresentationHighpriestShadowAlphaMin) || alpha < bossPresentationHighpriestShadowAlphaMin)
                bossPresentationHighpriestShadowAlphaMin = alpha;
            if (float.IsNaN(bossPresentationHighpriestShadowAlphaMax) || alpha > bossPresentationHighpriestShadowAlphaMax)
                bossPresentationHighpriestShadowAlphaMax = alpha;
        }
        if (bossPresentationHighpriestVanishRows.Count < BossPresentationHighpriestStateRowsCap)
            bossPresentationHighpriestVanishRows.Add(ChancebulonObject("frame", Time.frameCount,
                "attack", bossPresentationHighpriestAttackIndex, "state", state,
                "dark", bossPresentationHighpriestRoom != null && bossPresentationHighpriestRoom.IsDarkAndTerrifying,
                "bodyVisible", bodyVisible,
                "shadowAlpha", bossPresentationHighpriestShadow == null ? -1f : bossPresentationHighpriestShadow.color.a,
                "rigidbodyEnabled", bossPresentationHighpriestActor.specRigidbody != null
                    && bossPresentationHighpriestActor.specRigidbody.enabled));
        else bossPresentationHighpriestVanishRowsDropped++;
    }

    private void BossPresentationHighpriestSampleDeathAndClear()
    {
        RoomHandler room = bossPresentationHighpriestRoom;
        if (room != null)
        {
            // 原生清房判据是 `GetActiveEnemiesCount(RoomClear)`——它过滤 `IgnoreForRoomClear`
            // （`decompiled/Dungeonator/RoomHandler.cs:3967-3977`），而 `All` 把已死但仍在列表里的
            // Boss 也数进去。窗口 `j89-native-20261106` 三周期全是 `activeEnemiesAfterDeath=1 /
            // roomClearedFrame=-1`，而 `clearObservedFrame` 正常：那是判据读了未过滤的列表，
            // 不是房间真没清。共享夹具里早就有同一个修法（`BossFixtureRoomCleared`，
            // `tests/RealPlayBossPresentationFixture.cs:1295`，注释写明 `All` 会误判），这里直接复用。
            int enemies = room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear);
            bossPresentationHighpriestActiveEnemiesAfterDeath = enemies;
            if (bossPresentationHighpriestRoomClearedFrame < 0 && BossFixtureRoomCleared(room))
            {
                bossPresentationHighpriestRoomClearedFrame = Time.frameCount;
                Log("HIGHPRIEST-CLEAR room enemies=0 frame=" + Time.frameCount);
            }
        }
        bool dark = room != null && room.IsDarkAndTerrifying;
        // "restored" only means something when the fixture actually saw the room become dark; a boss
        // that never entered the black room must not publish a restore frame.
        if (!dark && bossPresentationHighpriestClearRestoreFrame < 0
            && bossPresentationHighpriestDarkSeen && bossPresentationHighpriestCombatEnterFrame >= 0)
        {
            bossPresentationHighpriestClearRestoreFrame = Time.frameCount;
            Log("HIGHPRIEST-CLEAR darkness restored frame=" + Time.frameCount);
        }
        if (bossPresentationHighpriestActor == null && bossPresentationHighpriestActorDestroyedFrame < 0
            && bossPresentationHighpriestActorSpawned)
            bossPresentationHighpriestActorDestroyedFrame = Time.frameCount;
    }

    private tk2dBaseSprite BossPresentationHighpriestShadowSprite()
    {
        try
        {
            AIActor actor = bossPresentationHighpriestActor;
            if (actor == null) return null;
            GameObject shadow = actor.ShadowObject;
            return shadow == null ? null : shadow.GetComponent<tk2dBaseSprite>();
        }
        catch (Exception) { return null; }
    }

    private bool BossPresentationHighpriestReadIsBossIntro()
    {
        try { return GameManager.IsBossIntro; }
        catch (Exception) { return false; }
    }

    private int BossPresentationHighpriestReadGenericPhase()
    {
        if (bossPresentationHighpriestGeneric == null) return -1;
        try { return Convert.ToInt32(Member<object>(bossPresentationHighpriestGeneric, "m_currentPhase"), CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    private static string BossPresentationHighpriestReadState(object behavior)
    {
        if (behavior == null) return "-";
        try
        {
            object state = Member<object>(behavior, "m_state");
            return state == null ? "-" : Convert.ToString(state, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return "?"; }
    }

    // ---------------------------------------------------------------- role B: product replica tables
    // The client's replica actor is the product-created copy of the same prefab, so the native shadow it
    // got from GameActor.CreateShadow is the client-side counterpart of the authority's shadow object.
    private void BossPresentationHighpriestTrackReplicaShadow()
    {
        if (role != "B") return;
        if (bossPresentationHighpriestEnemyGuid == "-" || bossPresentationHighpriestEnemyGuid.Length == 0) return;
        try
        {
            foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
            {
                AIActor actor;
                try { actor = Member<AIActor>(entry.Value, "actor"); }
                catch (Exception) { continue; }
                if (actor == null || actor.EnemyGuid != bossPresentationHighpriestEnemyGuid) continue;
                bossPresentationHighpriestReplicaActorSeen = true;
                bossPresentationHighpriestReplicaShadow = actor.ShadowObject != null;
                bossPresentationHighpriestHasShadow = bossPresentationHighpriestReplicaShadow;
                return;
            }
        }
        catch (Exception) { }
    }

    private void BossPresentationHighpriestObserveReplica()
    {
        if (Time.frameCount % 2 != 0) return;
        BossPresentationHighpriestSampleReplica();
        BossPresentationHighpriestSampleChildren();
        BossPresentationHighpriestSampleRoomState();
        BossPresentationHighpriestSampleDarkness();
        BossPresentationHighpriestTrackReplicaShadow();
        if (!bossPresentationHighpriestReplicaDarkSeen && bossPresentationHighpriestLastDark)
        {
            bossPresentationHighpriestReplicaDarkSeen = true;
            bossPresentationHighpriestReplicaDarkFrame = Time.frameCount;
            Log("HIGHPRIEST-REPLICA dark frame=" + Time.frameCount);
        }
        if (bossPresentationHighpriestReplicaDarkSeen && !bossPresentationHighpriestReplicaDarkCleared
            && !bossPresentationHighpriestLastDark)
        {
            bossPresentationHighpriestReplicaDarkCleared = true;
            bossPresentationHighpriestReplicaClearFrame = Time.frameCount;
            Log("HIGHPRIEST-REPLICA dark cleared frame=" + Time.frameCount);
        }
    }

    private void BossPresentationHighpriestSampleReplica()
    {
        IDictionary states;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return; }
        if (states == null) return;
        object foundState = null;
        AIActor found = null;
        foreach (DictionaryEntry entry in states)
        {
            if (entry.Value == null) continue;
            AIActor actor;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            if (actor == null) continue;
            if (!string.IsNullOrEmpty(bossPresentationHighpriestEnemyGuid)
                && actor.EnemyGuid == bossPresentationHighpriestEnemyGuid)
            {
                found = actor;
                foundState = entry.Value;
                break;
            }
        }
        bossPresentationHighpriestReplicaSamples++;
        if (found == null)
        {
            if (bossPresentationHighpriestReplicaSeen) bossPresentationHighpriestReplicaRemoved = true;
            return;
        }
        bossPresentationHighpriestReplicaSeen = true;
        if (bossPresentationHighpriestReplicaFirstFrame < 0) bossPresentationHighpriestReplicaFirstFrame = Time.frameCount;
        bossPresentationHighpriestReplicaLastFrame = Time.frameCount;
        byte clipIndex = 0, frameIndex = 0;
        bool gone = false;
        try { clipIndex = Convert.ToByte(Member<object>(foundState, "clipIndex"), CultureInfo.InvariantCulture); } catch (Exception) { }
        try { frameIndex = Convert.ToByte(Member<object>(foundState, "frameIndex"), CultureInfo.InvariantCulture); } catch (Exception) { }
        try { gone = Member<bool>(foundState, "gone"); } catch (Exception) { }
        string clipName = "-";
        try
        {
            tk2dSpriteAnimator animator = found.aiAnimator == null ? null : found.aiAnimator.spriteAnimator;
            if (animator != null && animator.Library != null && animator.Library.clips != null
                && clipIndex < animator.Library.clips.Length && animator.Library.clips[clipIndex] != null)
                clipName = animator.Library.clips[clipIndex].name;
        }
        catch (Exception) { }
        if (clipName != "-" && !string.Equals(clipName, bossPresentationHighpriestLastReplicaClip, StringComparison.Ordinal))
        {
            bossPresentationHighpriestLastReplicaClip = clipName;
            bossPresentationHighpriestReplicaClips.Add(clipName);
            bossPresentationHighpriestReplicaClipIndices.Add(clipIndex);
        }
        if (BossPresentationHighpriestRendererVisible(found.sprite)) bossPresentationHighpriestReplicaOnScreen++;
        if (bossPresentationHighpriestReplicaRows.Count < BossPresentationHighpriestReplicaRowsCap)
            bossPresentationHighpriestReplicaRows.Add(ChancebulonObject("frame", Time.frameCount,
                "clipIndex", clipIndex, "frameIndex", frameIndex, "clip", clipName, "gone", gone,
                "renderer", BossPresentationHighpriestRendererVisible(found.sprite),
                "x", found.transform.position.x, "y", found.transform.position.y));
        else bossPresentationHighpriestReplicaRowsDropped++;
    }

    private void BossPresentationHighpriestSampleChildren()
    {
        IDictionary childrenMap;
        try { childrenMap = Field<IDictionary>("bossChildren"); }
        catch (Exception) { return; }
        if (childrenMap == null) return;
        foreach (DictionaryEntry entry in childrenMap)
        {
            object value = entry.Value;
            if (value == null) continue;
            AIActor actor;
            try { actor = Member<AIActor>(value, "actor"); }
            catch (Exception) { continue; }
            if (actor == null) continue;
            if (!string.IsNullOrEmpty(bossPresentationHighpriestEnemyGuid)
                && actor.EnemyGuid != bossPresentationHighpriestEnemyGuid) continue;
            IDictionary parts;
            try { parts = Member<object>(value, "parts") as IDictionary; }
            catch (Exception) { parts = null; }
            if (parts == null) continue;
            foreach (DictionaryEntry partEntry in parts)
            {
                object view = partEntry.Value;
                if (view == null) continue;
                string path;
                try { path = Member<string>(view, "path"); }
                catch (Exception) { continue; }
                if (string.IsNullOrEmpty(path)) continue;
                bossPresentationHighpriestChildPathsSeen.Add(path);
                tk2dBaseSprite source = null;
                tk2dBaseSprite sprite = null;
                try { source = Member<tk2dBaseSprite>(view, "source"); } catch (Exception) { }
                try { sprite = Member<tk2dBaseSprite>(view, "sprite"); } catch (Exception) { }
                bool isHead = string.Equals(path, BossPresentationHighpriestHeadPath, StringComparison.Ordinal);
                bool isAmulet = string.Equals(path, BossPresentationHighpriestAmuletPath, StringComparison.Ordinal);
                if (!isHead && !isAmulet)
                {
                    bossPresentationHighpriestOtherChildSamples++;
                    if (bossPresentationHighpriestOtherChildRows.Count < 32)
                        bossPresentationHighpriestOtherChildRows.Add(ChancebulonObject("frame", Time.frameCount,
                            "path", path, "sprite", sprite == null ? "-" : sprite.name));
                    continue;
                }
                if (isHead) bossPresentationHighpriestHeadChildSamples++;
                else bossPresentationHighpriestAmuletChildSamples++;
                tk2dBaseSprite observed = sprite != null ? sprite : source;
                bool visible = BossPresentationHighpriestRendererVisible(observed);
                if (isHead && visible) bossPresentationHighpriestHeadChildVisibleFrames++;
                if (isAmulet && visible) bossPresentationHighpriestAmuletChildVisibleFrames++;
                int spriteId = observed == null ? -1 : observed.spriteId;
                if (isHead && spriteId >= 0 && bossPresentationHighpriestHeadChildSpriteIds.Count < 4096)
                    bossPresentationHighpriestHeadChildSpriteIds.Add(spriteId);
                if (isAmulet && spriteId >= 0 && bossPresentationHighpriestAmuletChildSpriteIds.Count < 4096)
                    bossPresentationHighpriestAmuletChildSpriteIds.Add(spriteId);
                List<Dictionary<string, object>> target = isHead ? bossPresentationHighpriestHeadChildRows
                    : bossPresentationHighpriestAmuletChildRows;
                if (target.Count >= BossPresentationHighpriestChildRowsCap) { bossPresentationHighpriestChildRowsDropped++; continue; }
                target.Add(ChancebulonObject("frame", Time.frameCount, "path", path,
                    "sprite", sprite == null ? "-" : sprite.name,
                    "source", source == null ? "-" : source.name,
                    "spriteId", spriteId, "visible", visible,
                    "x", observed == null ? 0f : observed.transform.position.x,
                    "y", observed == null ? 0f : observed.transform.position.y,
                    "colorA", observed == null ? -1f : observed.color.a));
            }
        }
    }

    private void BossPresentationHighpriestSampleRoomState()
    {
        IDictionary rooms;
        try { rooms = Field<IDictionary>("networkRooms"); }
        catch (Exception) { return; }
        if (rooms == null || bossPresentationHighpriestRoom == null || bossPresentationHighpriestRoom.area == null) return;
        IntVector2 origin = bossPresentationHighpriestRoom.area.basePosition;
        foreach (DictionaryEntry entry in rooms)
        {
            object value = entry.Value;
            if (value == null) continue;
            IntVector2 roomOrigin;
            try { roomOrigin = Member<IntVector2>(value, "origin"); }
            catch (Exception) { continue; }
            if (roomOrigin != origin) continue;
            byte flags = 0;
            int enemies = -1;
            uint sequence = 0;
            try { flags = Member<byte>(value, "flags"); } catch (Exception) { }
            try { enemies = Member<int>(value, "enemies"); } catch (Exception) { }
            try { sequence = Member<uint>(value, "sequence"); } catch (Exception) { }
            if (bossPresentationHighpriestRoomRows.Count < BossPresentationHighpriestRoomRowsCap)
                bossPresentationHighpriestRoomRows.Add(ChancebulonObject("frame", Time.frameCount,
                    "flags", flags, "enemies", enemies, "sequence", sequence,
                    "sealed", (flags & 1) != 0, "dark", bossPresentationHighpriestLastDark));
            else bossPresentationHighpriestRoomRowsDropped++;
            return;
        }
    }

    // ---------------------------------------------------------------- the engine's own pump
    // ---------------------------------------------------------------- Mergo readiness gate
    // decompiled/BasicAttackBehavior.cs:235 blocks on HealthThresholds credits; :310 blocks on the
    // cooldown timer. The original behaviour is therefore health-phase driven for this boss, so the
    // fixture records the gate and damages the boss down across the next authored threshold instead of
    // guessing that "no attack = broken state machine".
    private string BossPresentationHighpriestMergoGateSnapshot()
    {
        HighPriestMergoBehavior behavior = bossPresentationHighpriestMergo;
        if (behavior == null) return "no-behavior";
        try
        {
            float[] thresholds = Member<float[]>(behavior, "HealthThresholds");
            bossPresentationHighpriestMergoHealthThresholds = thresholds == null ? new float[0] : thresholds;
            int credits = Member<int>(behavior, "m_healthThresholdCredits");
            float cooldown = Member<float>(behavior, "m_cooldownTimer");
            int used = Member<int>(behavior, "m_numTimesUsed");
            int maxUsages = Member<int>(behavior, "MaxUsages");
            string group = Member<string>(behavior, "GroupName");
            float maxEnemies = Member<float>(behavior, "MaxEnemiesInRoom");
            bool requiresLos = Member<bool>(behavior, "RequiresLineOfSight");
            float minRange = Member<float>(behavior, "MinRange");
            float range = Member<float>(behavior, "Range");
            float healthPct = bossPresentationHighpriestHealth == null
                ? -1f : bossPresentationHighpriestHealth.GetCurrentHealthPercentage();
            int enemies = bossPresentationHighpriestRoom == null
                ? -1 : bossPresentationHighpriestRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All);
            return "ready=" + behavior.IsReady()
                + " cooldown=" + cooldown.ToString("F2", CultureInfo.InvariantCulture)
                + " credits=" + credits
                + " thresholds=" + (thresholds == null ? 0 : thresholds.Length)
                + " health=" + healthPct.ToString("F3", CultureInfo.InvariantCulture)
                + " enemies=" + enemies + " maxEnemies=" + maxEnemies.ToString("F0", CultureInfo.InvariantCulture)
                + " requiresLos=" + requiresLos + " group=" + (string.IsNullOrEmpty(group) ? "-" : group)
                + " used=" + used + "/" + maxUsages
                + " minRange=" + minRange.ToString("F1", CultureInfo.InvariantCulture)
                + " range=" + range.ToString("F1", CultureInfo.InvariantCulture);
        }
        catch (Exception error)
        {
            return "gate probe threw: " + error.Message;
        }
    }

    private void BossPresentationHighpriestRecordMergoGate()
    {
        string snapshot = BossPresentationHighpriestMergoGateSnapshot();
        if (bossPresentationHighpriestMergoGateFirst == "-") bossPresentationHighpriestMergoGateFirst = snapshot;
        bossPresentationHighpriestMergoGateLast = snapshot;
        if (bossPresentationHighpriestMergoGateRows.Count >= 32)
        {
            bossPresentationHighpriestMergoGateRowsDropped++;
        }
        else
        {
            bossPresentationHighpriestMergoGateRows.Add(ChancebulonObject("frame", Time.frameCount,
                "attack", bossPresentationHighpriestAttackIndex, "gate", snapshot));
        }
        Log("HIGHPRIEST-MERGO-GATE " + snapshot);
    }

    private void BossPresentationHighpriestAdvanceMergoHealthGate()
    {
        HighPriestMergoBehavior behavior = bossPresentationHighpriestMergo;
        HealthHaver health = bossPresentationHighpriestHealth;
        if (behavior == null || health == null) return;
        try
        {
            float[] thresholds = Member<float[]>(behavior, "HealthThresholds");
            bossPresentationHighpriestMergoHealthThresholds = thresholds == null ? new float[0] : thresholds;
            if (thresholds == null || thresholds.Length == 0) return;
            int credits = Member<int>(behavior, "m_healthThresholdCredits");
            if (credits > 0) return;
            float highest = 0f;
            for (int i = 0; i < thresholds.Length; i++) if (thresholds[i] > highest) highest = thresholds[i];
            if (highest <= 0.01f) return;
            float current = health.GetCurrentHealthPercentage();
            float target = Mathf.Max(.02f, highest - .02f);
            if (current <= target) return;
            float maxHealth = health.GetMaxHealth();
            float damage = (current - target) * maxHealth;
            if (damage <= 0f) return;
            health.ApplyDamage(damage, Vector2.right, "etgm-high-priest-health-gate",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
            bossPresentationHighpriestHealthGateDamageCount++;
            bossPresentationHighpriestHealthGateDamageTotal += damage;
            Log("HIGHPRIEST-MERGO health-gate damage=" + damage.ToString("F1", CultureInfo.InvariantCulture)
                + " from=" + current.ToString("F3", CultureInfo.InvariantCulture)
                + " to=" + target.ToString("F3", CultureInfo.InvariantCulture)
                + " thresholds=" + String.Join(",", new List<float>(thresholds).ConvertAll(
                    delegate(float value) { return value.ToString("F2", CultureInfo.InvariantCulture); }).ToArray()));
        }
        catch (Exception error)
        {
            if (bossPresentationHighpriestProblem == null)
                bossPresentationHighpriestProblem = "mergo health gate threw: " + error;
        }
    }

    private void BossPresentationHighpriestPumpMergo()
    {
        HighPriestMergoBehavior behavior = bossPresentationHighpriestMergo;
        if (behavior == null) return;
        try
        {
            behavior.SetDeltaTime(Time.deltaTime);
            behavior.Upkeep();
            if (bossPresentationHighpriestMergoStarted && !bossPresentationHighpriestMergoFinished)
            {
                ContinuousBehaviorResult result = behavior.ContinuousUpdate();
                bossPresentationHighpriestMergoContinuousFrames++;
                if (result == ContinuousBehaviorResult.Finished)
                {
                    bossPresentationHighpriestMergoFinished = true;
                    bossPresentationHighpriestAttackEnds++;
                    if (bossPresentationHighpriestAttackIndex == 1 && bossPresentationHighpriestFirstAttackEndFrame < 0)
                        bossPresentationHighpriestFirstAttackEndFrame = Time.frameCount;
                    try
                    {
                        behavior.EndContinuousUpdate();
                        bossPresentationHighpriestMergoEndCalled = true;
                    }
                    catch (Exception error)
                    {
                        if (bossPresentationHighpriestProblem == null)
                            bossPresentationHighpriestProblem = "mergo EndContinuousUpdate threw: " + error;
                    }
                    Log("HIGHPRIEST-MERGO finished attack=" + bossPresentationHighpriestAttackIndex
                        + " frame=" + Time.frameCount);
                }
            }
            else if (!bossPresentationHighpriestMergoFinished)
            {
                // The original gate is health-threshold credit + cooldown, not a broken state machine.
                BossPresentationHighpriestAdvanceMergoHealthGate();
                if (behavior.IsReady())
                {
                    BehaviorResult result = behavior.Update();
                    bossPresentationHighpriestMergoUpdates++;
                    if (result == BehaviorResult.RunContinuous)
                    {
                        bossPresentationHighpriestMergoStarted = true;
                        bossPresentationHighpriestAttackStarts++;
                        bossPresentationHighpriestAttackIndex = bossPresentationHighpriestAttackStarts;
                        if (bossPresentationHighpriestFirstAttackStartFrame < 0)
                            bossPresentationHighpriestFirstAttackStartFrame = Time.frameCount;
                        if (bossPresentationHighpriestAttackStarts == 2)
                            bossPresentationHighpriestSecondAttackStartFrame = Time.frameCount;
                        Log("HIGHPRIEST-MERGO Update()=RunContinuous attack=" + bossPresentationHighpriestAttackIndex
                            + " frame=" + Time.frameCount);
                    }
                    else if (bossPresentationHighpriestProblem == null)
                        bossPresentationHighpriestProblem = "mergo Update() returned " + result;
                }
                else if (Time.frameCount % 60 == 0)
                {
                    BossPresentationHighpriestRecordMergoGate();
                }
            }
        }
        catch (Exception error)
        {
            if (bossPresentationHighpriestProblem == null)
                bossPresentationHighpriestProblem = "mergo pump threw: " + error;
        }
    }

    // Only the per-invocation pump flags move between attacks. The vanish/return evidence stays an
    // aggregate of the whole run: attack #2 dies inside the black room, so its return never happens
    // and must not erase the complete vanish/return pair attack #1 published.
    private void BossPresentationHighpriestResetMergoWindow()
    {
        bossPresentationHighpriestMergoStarted = false;
        bossPresentationHighpriestMergoFinished = false;
        bossPresentationHighpriestMergoEndCalled = false;
    }

    // ---------------------------------------------------------------- checks
    private IEnumerator BossPresentationHighpriestWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool done = false;
            try { done = predicate(); }
            catch (Exception error) { Log("HIGHPRIEST-WAIT " + label + " threw: " + error.Message); }
            if (done) yield break;
            yield return null;
        }
        Log("HIGHPRIEST-WAIT timeout label=" + label);
    }

    private void BossPresentationHighpriestEnterStage(string stage)
    {
        bossPresentationHighpriestStage = stage;
        Log("HIGHPRIEST-STAGE role=" + role + " stage=" + stage + " frame=" + Time.frameCount);
    }

    private IEnumerator BossPresentationHighpriestChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the High Priest presentation entry");
            yield break;
        }
        string problem = null;
        try
        {
            projectileInstanceIssue = BossPresentationHighpriestIssue;
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "High Priest fixture arena is not established: " + problem);
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            RequestFixtureHealth();
            bossPresentationHighpriestPlayer = player;
            bossPresentationHighpriestRoom = room;
            bossPresentationHighpriestRunning = true;
            bossPresentationHighpriestStartedFrame = Time.frameCount;
            bossPresentationHighpriestStartedSeconds = Time.realtimeSinceStartup;
            Vector2 center = room.area.UnitCenter;
            Vector2 bossPoint = center + new Vector2(0f, 2f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? 7f : -7f, -6f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverBossPresentationHighpriest(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + bossPresentationHighpriestBankScanned);
                bossPresentationHighpriestHarnessFailed = true;
                WriteBossPresentationHighpriestEvidence();
                yield break;
            }
            bossPresentationHighpriestHasGeneric = true;
            if (role == "A")
            {
                bossPresentationHighpriestActor = AIActor.Spawn(bossPresentationHighpriestPrefab, bossPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (bossPresentationHighpriestActor == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched original High Priest actor could not be spawned");
                    bossPresentationHighpriestHarnessFailed = true;
                    WriteBossPresentationHighpriestEvidence();
                    yield break;
                }
                bossPresentationHighpriestActorSpawned = true;
                if (bossPresentationHighpriestActor.behaviorSpeculator != null)
                    bossPresentationHighpriestActor.behaviorSpeculator.enabled = false;
                bossPresentationHighpriestActor.PlayerTarget = player;
                bossPresentationHighpriestGeneric = bossPresentationHighpriestActor.GetComponent<GenericIntroDoer>();
                bossPresentationHighpriestSpecific = bossPresentationHighpriestActor.GetComponent<HighPriestIntroDoer>();
                bossPresentationHighpriestHasSpecific = bossPresentationHighpriestSpecific != null;
                bossPresentationHighpriestHasGeneric = bossPresentationHighpriestGeneric != null;
                bossPresentationHighpriestMergo = FindBossPresentationHighpriestMergo(bossPresentationHighpriestActor);
                bossPresentationHighpriestHasMergo = bossPresentationHighpriestMergo != null;
                bossPresentationHighpriestHealth = bossPresentationHighpriestActor.healthHaver;
                if (bossPresentationHighpriestHasSpecific)
                {
                    AIAnimator head = bossPresentationHighpriestSpecific.head;
                    bossPresentationHighpriestHeadSprite = head == null ? null : head.sprite;
                    bossPresentationHighpriestHeadAnimator = head == null ? null : head.spriteAnimator;
                    bossPresentationHighpriestHasHead = bossPresentationHighpriestHeadSprite != null
                        && bossPresentationHighpriestHeadAnimator != null;
                    bossPresentationHighpriestAmuletSprite = FindBossPresentationHighpriestAmulet(bossPresentationHighpriestActor);
                    bossPresentationHighpriestAmuletAnimator = bossPresentationHighpriestAmuletSprite == null ? null
                        : bossPresentationHighpriestAmuletSprite.GetComponent<tk2dSpriteAnimator>();
                    bossPresentationHighpriestHasAmulet = bossPresentationHighpriestAmuletSprite != null;
                }
                if (bossPresentationHighpriestHeadSprite != null)
                {
                    bossPresentationHighpriestHeadName = bossPresentationHighpriestHeadSprite.name;
                    bossPresentationHighpriestHeadCollection = bossPresentationHighpriestHeadSprite.Collection == null
                        ? "-" : bossPresentationHighpriestHeadSprite.Collection.name;
                }
                if (bossPresentationHighpriestAmuletSprite != null)
                {
                    bossPresentationHighpriestAmuletName = bossPresentationHighpriestAmuletSprite.name;
                    bossPresentationHighpriestAmuletCollection = bossPresentationHighpriestAmuletSprite.Collection == null
                        ? "-" : bossPresentationHighpriestAmuletSprite.Collection.name;
                }
                bossPresentationHighpriestHeadAmuletSeparate = bossPresentationHighpriestHeadSprite != null
                    && bossPresentationHighpriestAmuletSprite != null
                    && bossPresentationHighpriestHeadSprite != bossPresentationHighpriestAmuletSprite
                    && bossPresentationHighpriestHeadName != bossPresentationHighpriestAmuletName
                    && Vector2.Distance(bossPresentationHighpriestHeadSprite.transform.position,
                        bossPresentationHighpriestAmuletSprite.transform.position) > .25f;
                bossPresentationHighpriestBodyAnimator = bossPresentationHighpriestActor.spriteAnimator;
                bossPresentationHighpriestShadow = BossPresentationHighpriestShadowSprite();
                bossPresentationHighpriestHasShadow = bossPresentationHighpriestShadow != null;
                if (!BossPresentationHighpriestWireMergo(out problem))
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    bossPresentationHighpriestHarnessFailed = true;
                    WriteBossPresentationHighpriestEvidence();
                    yield break;
                }
                yield return BossPresentationHighpriestWaitUntil("authority-actor-registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == bossPresentationHighpriestActor) return true;
                    return false;
                }, 10f);
            }
            else
            {
                bossPresentationHighpriestHasSpecific = true;
                bossPresentationHighpriestHasMergo = true;
                bossPresentationHighpriestHasHead = true;
                bossPresentationHighpriestHasAmulet = true;
                // The client's shadow is only claimed once the replica actor itself is observed
                // (BossPresentationHighpriestTrackReplicaShadow), never assumed.
                bossPresentationHighpriestHasShadow = false;
            }
            yield return Barrier("highpriest-ready");
            if (role == "A")
            {
                BossPresentationHighpriestEnterStage("intro");
                if (bossPresentationHighpriestGeneric == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its GenericIntroDoer before the trigger");
                    bossPresentationHighpriestHarnessFailed = true;
                    WriteBossPresentationHighpriestEvidence();
                    yield break;
                }
                bossPresentationHighpriestTriggerExplicit = 1;
                bossPresentationHighpriestTriggerFrame = Time.frameCount;
                bossPresentationHighpriestIntroBeginFrame = Time.frameCount;
                bossPresentationHighpriestGeneric.TriggerSequence(player);
                Log("HIGHPRIEST-INTRO explicit TriggerSequence frame=" + bossPresentationHighpriestTriggerFrame);
                yield return BossPresentationHighpriestWaitUntil("intro-complete", delegate {
                    return BossPresentationHighpriestReadGenericPhase() >= 5 && !BossPresentationHighpriestReadIsBossIntro();
                }, BossPresentationHighpriestIntroTimeoutSeconds);
                bossPresentationHighpriestIntroEndFrame = Time.frameCount;
                bossPresentationHighpriestIntroCompleted = BossPresentationHighpriestReadGenericPhase() >= 5;
                Log("HIGHPRIEST-INTRO completed=" + bossPresentationHighpriestIntroCompleted
                    + " end=" + bossPresentationHighpriestIntroEndFrame);
            }
            if (role == "A")
            {
                // Mergo attack #1: the first black room of the fight and its own exit. The original's
                // state machine runs through the engine's order; the fixture only pumps it.
                yield return Barrier("highpriest-intro-done");
                BossPresentationHighpriestEnterStage("mergo");
                BossPresentationHighpriestResetMergoWindow();
                bossPresentationHighpriestAttackIndex = 1;
                yield return BossPresentationHighpriestWaitUntil("mergo-first-attack", delegate {
                    return bossPresentationHighpriestMergoFinished;
                }, BossPresentationHighpriestFirstAttackTimeoutSeconds);
                Log("HIGHPRIEST-MERGO first attack finished=" + bossPresentationHighpriestMergoFinished
                    + " states=" + string.Join(",", new List<string>(bossPresentationHighpriestStatesSeen).ToArray()));
                yield return new WaitForSeconds(.5f);
                // Mergo attack #2: re-enter the black room, then die inside it so the original
                // OnActorPreDeath dark-room end is exercised before the room is cleared.
                BossPresentationHighpriestEnterStage("mergo2");
                BossPresentationHighpriestResetMergoWindow();
                yield return BossPresentationHighpriestWaitUntil("mergo-second-dark", delegate {
                    return string.Equals(BossPresentationHighpriestReadState(bossPresentationHighpriestMergo), "Firing",
                        StringComparison.Ordinal) && bossPresentationHighpriestRoom != null
                        && bossPresentationHighpriestRoom.IsDarkAndTerrifying;
                }, BossPresentationHighpriestMergoTimeoutSeconds);
                BossPresentationHighpriestEnterStage("death");
                HealthHaver health = bossPresentationHighpriestHealth;
                if (health == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its health haver before the death");
                    bossPresentationHighpriestHarnessFailed = true;
                    WriteBossPresentationHighpriestEvidence();
                    yield break;
                }
                bossPresentationHighpriestDeathViaHealthHaver = true;
                bossPresentationHighpriestDeathFrame = Time.frameCount;
                health.ApplyDamage(health.GetCurrentHealth() + health.Armor + 100000f, Vector2.right,
                    "etgm-high-priest-presentation", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                Log("HIGHPRIEST-DEATH via HealthHaver frame=" + bossPresentationHighpriestDeathFrame);
                yield return new WaitForSeconds(.25f);
                if (bossPresentationHighpriestRoom != null && bossPresentationHighpriestRoom.IsDarkAndTerrifying
                    && bossPresentationHighpriestMergo != null)
                {
                    // BehaviorSpeculator.Start subscribes healthHaver.OnPreDeath (decompiled/BehaviorSpeculator.cs:280-286)
                    // and loops every behaviour's OnActorPreDeath (:374-386). A speculator disabled right after
                    // Spawn may never have run Start, so the original's own OnActorPreDeath
                    // (decompiled/HighPriestMergoBehavior.cs:198-205) is dispatched once here; the receipt
                    // records that this was explicit.
                    try
                    {
                        bossPresentationHighpriestMergo.OnActorPreDeath();
                        bossPresentationHighpriestPreDeathExplicitDispatch = true;
                        Log("HIGHPRIEST-DEATH explicit OnActorPreDeath dispatch");
                    }
                    catch (Exception error)
                    {
                        if (bossPresentationHighpriestProblem == null)
                            bossPresentationHighpriestProblem = "mergo OnActorPreDeath threw: " + error;
                    }
                }
                if (bossPresentationHighpriestRoom != null && bossPresentationHighpriestRoom.IsDarkAndTerrifying)
                {
                    yield return BossPresentationHighpriestWaitUntil("darkness-ended-after-death", delegate {
                        return bossPresentationHighpriestRoom == null || !bossPresentationHighpriestRoom.IsDarkAndTerrifying;
                    }, 5f);
                    if (bossPresentationHighpriestRoom != null && bossPresentationHighpriestRoom.IsDarkAndTerrifying)
                    {
                        // Last-resort fixture end so both peers can finish the window; the receipt records it,
                        // and the native pre-death end check stays failed, so this is never a silent pass.
                        bossPresentationHighpriestClearRestoreForced = true;
                        bossPresentationHighpriestRoom.EndTerrifyingDarkRoom();
                        Log("HIGHPRIEST-DEATH forced fixture EndTerrifyingDarkRoom (native pre-death end missing)");
                        yield return new WaitForSeconds(1.2f);
                    }
                }
                yield return BossPresentationHighpriestWaitUntil("actor-destroyed", delegate {
                    return bossPresentationHighpriestActor == null;
                }, BossPresentationHighpriestDeathTimeoutSeconds);
                yield return BossPresentationHighpriestWaitUntil("room-cleared", delegate {
                    return bossPresentationHighpriestRoomClearedFrame >= 0;
                }, BossPresentationHighpriestClearTimeoutSeconds);
                BossPresentationHighpriestEnterStage("clear");
                yield return BossPresentationHighpriestWaitUntil("darkness-restored", delegate {
                    return bossPresentationHighpriestRoom != null && !bossPresentationHighpriestRoom.IsDarkAndTerrifying;
                }, BossPresentationHighpriestClearTimeoutSeconds);
                bossPresentationHighpriestClearObservedFrame = Time.frameCount;
                yield return new WaitForSeconds(1.5f);
            }
            else
            {
                yield return Barrier("highpriest-intro-done");
                yield return BossPresentationHighpriestWaitUntil("replica-seen", delegate {
                    return bossPresentationHighpriestReplicaSeen;
                }, BossPresentationHighpriestReplicaTimeoutSeconds);
                yield return BossPresentationHighpriestWaitUntil("replica-dark", delegate {
                    return bossPresentationHighpriestReplicaDarkSeen;
                }, BossPresentationHighpriestReplicaTimeoutSeconds);
                BossPresentationHighpriestEnterStage("clear");
                yield return BossPresentationHighpriestWaitUntil("replica-dark-cleared", delegate {
                    return bossPresentationHighpriestReplicaDarkCleared;
                }, BossPresentationHighpriestReplicaTimeoutSeconds);
                yield return new WaitForSeconds(1.5f);
            }
            yield return Barrier("highpriest-done");
            BossPresentationHighpriestEnterStage("done");
            BossPresentationHighpriestEvaluate();
        }
        finally
        {
            bossPresentationHighpriestRunning = false;
            if (bossPresentationHighpriestStatus == "INCOMPLETE" && !bossPresentationHighpriestHarnessFailed)
                bossPresentationHighpriestStatus = bossPresentationHighpriestProductFailed ? "FAIL_PRODUCT" : "PASS";
            WriteBossPresentationHighpriestEvidence();
            try
            {
                if (bossPresentationHighpriestRoom != null && bossPresentationHighpriestRoom.IsDarkAndTerrifying)
                    bossPresentationHighpriestRoom.EndTerrifyingDarkRoom();
            }
            catch (Exception) { }
        }
    }

    private bool BossPresentationHighpriestWireMergo(out string problem)
    {
        problem = null;
        try
        {
            if (bossPresentationHighpriestMergo != null)
            {
                bossPresentationHighpriestMergo.Init(bossPresentationHighpriestActor.gameObject,
                    bossPresentationHighpriestActor, bossPresentationHighpriestActor.aiShooter);
                bossPresentationHighpriestMergo.Start();
            }
        }
        catch (Exception error)
        {
            problem = "the original Mergo behaviour's own Init/Start threw: " + error;
            return false;
        }
        Log("HIGHPRIEST-WIRE role=" + role + " mergo=" + (bossPresentationHighpriestMergo != null)
            + " head=" + (bossPresentationHighpriestHeadSprite != null)
            + " amulet=" + (bossPresentationHighpriestAmuletSprite != null)
            + " shadow=" + (bossPresentationHighpriestShadow != null));
        return true;
    }

    // ---------------------------------------------------------------- checks and groups
    private void BossPresentationHighpriestCheck(string group, bool passed, string name, string observed)
    {
        if (bossPresentationHighpriestChecks.Count >= BossPresentationHighpriestCheckRowsCap)
        {
            bossPresentationHighpriestCheckRowsDropped++;
            return;
        }
        bossPresentationHighpriestChecks.Add(ChancebulonObject("group", group, "name", name,
            "passed", passed, "observed", observed));
        List<string> list;
        if (!bossPresentationHighpriestGroups.TryGetValue(group, out list))
        {
            list = new List<string>();
            bossPresentationHighpriestGroups[group] = list;
            bossPresentationHighpriestGroupsOrder.Add(group);
        }
        list.Add(name);
        if (!passed)
        {
            bossPresentationHighpriestProductFailed = true;
            if (bossPresentationHighpriestStatus == "INCOMPLETE") bossPresentationHighpriestStatus = "FAIL_PRODUCT";
        }
        Log("HIGHPRIEST-CHECK role=" + role + " group=" + group + " passed=" + passed + " name=" + name);
    }

    // A Mergo-window criterion that never became reachable (the original gate never let the behaviour
    // start) is a fixture coverage gap, not a product failure: it is recorded as UNCOVERED, never failed.
    private void BossPresentationHighpriestCheckOrGate(string group, bool passed, string name, string observed)
    {
        if (passed)
        {
            BossPresentationHighpriestCheck(group, true, name, observed);
            return;
        }
        bool reached = bossPresentationHighpriestAttackStarts > 0
            || bossPresentationHighpriestMergoGateRows.Count > 0
            || bossPresentationHighpriestCombatEnterFrame >= 0;
        if (!reached)
        {
            BossPresentationHighpriestUnobserved(group, name, "fixture:mergo-gate-not-reached");
            return;
        }
        BossPresentationHighpriestCheck(group, false, name, observed);
    }

    private void BossPresentationHighpriestUnobserved(string group, string name, string why)
    {
        bossPresentationHighpriestUnobserved.Add(group + ": " + name + " -- " + why);
        Log("HIGHPRIEST-UNOBSERVED role=" + role + " " + name + " (" + why + ")");
    }

    private void BossPresentationHighpriestUncoveredItem(string name, string why)
    {
        bossPresentationHighpriestUncovered.Add(name + " -- " + why);
        Log("HIGHPRIEST-UNCOVERED " + name + " (" + why + ")");
    }

    private void BossPresentationHighpriestEvaluate()
    {
        float p50 = ProjectileCasePercentile(bossPresentationHighpriestFrameDeltas, .5f) * 1000f;
        float p95 = ProjectileCasePercentile(bossPresentationHighpriestFrameDeltas, .95f) * 1000f;
        float p99 = ProjectileCasePercentile(bossPresentationHighpriestFrameDeltas, .99f) * 1000f;
        float maximum = 0f;
        int over50 = 0, over100 = 0;
        for (int i = 0; i < bossPresentationHighpriestFrameDeltas.Count; i++)
        {
            float ms = bossPresentationHighpriestFrameDeltas[i] * 1000f;
            if (ms > maximum) maximum = ms;
            if (ms > 50f) over50++;
            if (ms > 100f) over100++;
        }
        bool samplesOk = bossPresentationHighpriestFrameDeltas.Count >= 100 && !float.IsNaN(p95) && maximum < 5000f;
        if (role == "A")
        {
            BossPresentationHighpriestCheck("objectExists", instanceArenaIdentityOk && instanceArenaEntrance,
                "fixture arena is the generated entrance room", instanceArenaIdentity + " hash=" + instanceArenaLayoutHash);
            BossPresentationHighpriestCheck("objectExists", bossPresentationHighpriestActorSpawned
                && bossPresentationHighpriestHasGeneric && bossPresentationHighpriestHasSpecific
                && bossPresentationHighpriestHasMergo && bossPresentationHighpriestHasHead
                && bossPresentationHighpriestHasAmulet && bossPresentationHighpriestHasShadow,
                "original High Priest component family bound and spawned",
                "generic=" + bossPresentationHighpriestHasGeneric + " specific=" + bossPresentationHighpriestHasSpecific
                + " mergo=" + bossPresentationHighpriestHasMergo + " head=" + bossPresentationHighpriestHasHead
                + " amulet=" + bossPresentationHighpriestHasAmulet + " shadow=" + bossPresentationHighpriestHasShadow
                + " guid=" + bossPresentationHighpriestEnemyGuid);
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestIntroCompleted
                && bossPresentationHighpriestIsBossIntroSeen,
                "native GenericIntro sequence began and completed",
                "trigger=" + bossPresentationHighpriestTriggerFrame + " end=" + bossPresentationHighpriestIntroEndFrame
                + " phases=" + bossPresentationHighpriestPhasesSeen.Count
                + " unknown=" + bossPresentationHighpriestUnknownPhases);
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestIntroHeadRows.Count > 0
                && bossPresentationHighpriestHeadClips.Count > 0,
                "authored head runs its own sub-animator during the entrance",
                "rows=" + bossPresentationHighpriestIntroHeadRows.Count
                + " clips=" + string.Join(",", new List<string>(bossPresentationHighpriestHeadClips).ToArray())
                + " disabledFrames=" + bossPresentationHighpriestHeadDisabledFrames
                + " restoredFrame=" + bossPresentationHighpriestHeadEnabledRestoredFrame);
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestGunAppearObserved
                || bossPresentationHighpriestHeadSpriteIds.Count >= 2,
                "head plays its authored gun_appear_intro frames (show_head event path)",
                "gunAppear=" + bossPresentationHighpriestGunAppearObserved
                + " spriteIds=" + bossPresentationHighpriestHeadSpriteIds.Count);
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestIntroAmuletRows.Count > 0
                && bossPresentationHighpriestAmuletSpriteIds.Count >= 1,
                "authored amulet child carries its own animator state",
                "rows=" + bossPresentationHighpriestIntroAmuletRows.Count
                + " spriteIds=" + bossPresentationHighpriestAmuletSpriteIds.Count
                + " clips=" + string.Join(",", new List<string>(bossPresentationHighpriestAmuletClips).ToArray()));
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestHeadAmuletSeparate,
                "head and amulet are recorded as two independent sub-objects",
                "head=" + bossPresentationHighpriestHeadName + "(" + bossPresentationHighpriestHeadCollection + ")"
                + " amulet=" + bossPresentationHighpriestAmuletName + "(" + bossPresentationHighpriestAmuletCollection + ")"
                + " headIds=" + bossPresentationHighpriestHeadSpriteIds.Count
                + " amuletIds=" + bossPresentationHighpriestAmuletSpriteIds.Count);
            bool allStates = bossPresentationHighpriestStatesSeen.Contains("OutAnim")
                && bossPresentationHighpriestStatesSeen.Contains("Fading") && bossPresentationHighpriestStatesSeen.Contains("Firing")
                && bossPresentationHighpriestStatesSeen.Contains("Unfading") && bossPresentationHighpriestStatesSeen.Contains("InAnim");
            BossPresentationHighpriestCheckOrGate("screenVisible", allStates && bossPresentationHighpriestAttackStarts >= 2
                && bossPresentationHighpriestAttackEnds >= 1,
                "original Mergo state machine ran OutAnim/Fading/Firing/Unfading/InAnim",
                "states=" + string.Join(",", new List<string>(bossPresentationHighpriestStatesSeen).ToArray())
                + " starts=" + bossPresentationHighpriestAttackStarts + " ends=" + bossPresentationHighpriestAttackEnds);
            BossPresentationHighpriestCheckOrGate("screenVisible", bossPresentationHighpriestRenderersOffFrame >= 0
                && bossPresentationHighpriestBodyHiddenFrames > 0
                && !float.IsNaN(bossPresentationHighpriestShadowAlphaMin)
                && bossPresentationHighpriestShadowAlphaMin < .12f
                && bossPresentationHighpriestSpecDisabledFrame >= 0,
                "vanish is the attack sub-state: renderers off, shadow alpha to 0, rigidbody disabled",
                "renderersOff=" + bossPresentationHighpriestRenderersOffFrame
                + " hiddenFrames=" + bossPresentationHighpriestBodyHiddenFrames
                + " shadowMin=" + (float.IsNaN(bossPresentationHighpriestShadowAlphaMin) ? -1f : bossPresentationHighpriestShadowAlphaMin)
                + " rigidbodyDisabled=" + bossPresentationHighpriestSpecDisabledFrame);
            BossPresentationHighpriestCheckOrGate("screenVisible", bossPresentationHighpriestRenderersOnFrame >= 0
                && bossPresentationHighpriestBodyVisibleAfterVanishFrames > 0
                && !float.IsNaN(bossPresentationHighpriestShadowAlphaMax)
                && bossPresentationHighpriestShadowAlphaMax > .9f && bossPresentationHighpriestSpecEnabledFrame >= 0,
                "return is the same attack sub-state: renderers on, shadow alpha restored, rigidbody re-enabled",
                "renderersOn=" + bossPresentationHighpriestRenderersOnFrame
                + " visibleFrames=" + bossPresentationHighpriestBodyVisibleAfterVanishFrames
                + " shadowMax=" + (float.IsNaN(bossPresentationHighpriestShadowAlphaMax) ? -1f : bossPresentationHighpriestShadowAlphaMax)
                + " rigidbodyEnabled=" + bossPresentationHighpriestSpecEnabledFrame);
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestMergoIntroViolationFrames == 0,
                "no entrance card / intro phase is replayed while vanishing or returning",
                "violationFrames=" + bossPresentationHighpriestMergoIntroViolationFrames
                + " introPhases=" + string.Join(",", new List<int>(bossPresentationHighpriestMergoIntroPhases).ConvertAll(
                    delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray()));
            BossPresentationHighpriestCheckOrGate("peersSync", bossPresentationHighpriestCombatEnterFrame >= 0
                && bossPresentationHighpriestDarkSeen,
                "Mergo black room: the fight's first darkness was recorded with its own call frame",
                "frame=" + bossPresentationHighpriestCombatEnterFrame
                + " ambient=" + bossPresentationHighpriestCombatEnterAmbient
                + " point=" + bossPresentationHighpriestCombatEnterPointMultiplier);
            BossPresentationHighpriestCheckOrGate("peersSync", bossPresentationHighpriestPhaseExitFrame >= 0,
                "Mergo black room: the phase exit was recorded as its own native call frame",
                "frame=" + bossPresentationHighpriestPhaseExitFrame
                + " firstAttackEnd=" + bossPresentationHighpriestFirstAttackEndFrame);
            BossPresentationHighpriestCheckOrGate("peersSync", bossPresentationHighpriestPhaseEnterFrame >= 0
                && bossPresentationHighpriestSecondAttackStartFrame >= 0,
                "Mergo black room: the phase re-entry was recorded as its own native call frame",
                "frame=" + bossPresentationHighpriestPhaseEnterFrame
                + " secondAttackStart=" + bossPresentationHighpriestSecondAttackStartFrame);
            BossPresentationHighpriestCheckOrGate("peersSync", bossPresentationHighpriestDeathViaHealthHaver
                && bossPresentationHighpriestPreDeathEndFrame >= 0 && bossPresentationHighpriestClearRestoreFrame >= 0
                && bossPresentationHighpriestRoomClearedFrame >= 0,
                "clear-room darkness restore: death in the dark ended it and the room cleared light",
                "death=" + bossPresentationHighpriestDeathFrame
                + " preDeathEnd=" + bossPresentationHighpriestPreDeathEndFrame
                + " explicit=" + bossPresentationHighpriestPreDeathExplicitDispatch
                + " clearRestore=" + bossPresentationHighpriestClearRestoreFrame
                + " roomCleared=" + bossPresentationHighpriestRoomClearedFrame
                + " enemies=" + bossPresentationHighpriestActiveEnemiesAfterDeath);
            BossPresentationHighpriestCheckOrGate("peersSync", bossPresentationHighpriestDarkRows.Count > 0
                && bossPresentationHighpriestDarkCallRows.Count > 0 && bossPresentationHighpriestHookInstalled,
                "native darkness calls and lighting values were sampled on the authority",
                "rows=" + bossPresentationHighpriestDarkRows.Count + " calls=" + bossPresentationHighpriestDarkCallRows.Count);
            // 原生 `BasicAttackBehavior.HealthThresholds` 的默认值就是空数组
            // （`decompiled/BasicAttackBehavior.cs:84-91`，由 `ShowHealthThresholds` 决定是否在
            // Inspector 露出），`HighPriestMergoBehavior` 本身没有这个字段。所以「空」是**原生
            // 不适用**，不是「我们没观测到」。原先这里发 `unobserved` 让整窗变成
            // `INVALID(incomplete-unobserved)`（窗口 `j89-native2-20261106` 三周期都是这一条），
            // 而 `tests/analyze_highpriest.py:check_health_gate` 对空阈值是**直接跳过**——
            // 两处口径互相矛盾。按分析器口径统一：空阈值不发 unobserved，也不发 check。
            if (bossPresentationHighpriestMergoHealthThresholds.Length > 0)
            {
                BossPresentationHighpriestCheckOrGate("screenVisible",
                    bossPresentationHighpriestHealthGateDamageCount >= 1
                        && bossPresentationHighpriestHealthGateDamageTotal > 0f,
                    "Mergo readiness gate advanced across the authored health threshold",
                    "thresholds=" + bossPresentationHighpriestMergoHealthThresholds.Length
                    + " damageCount=" + bossPresentationHighpriestHealthGateDamageCount
                    + " damageTotal=" + bossPresentationHighpriestHealthGateDamageTotal.ToString("F1", CultureInfo.InvariantCulture)
                    + " gateFirst=" + bossPresentationHighpriestMergoGateFirst);
            }
        }
        else
        {
            BossPresentationHighpriestCheck("objectExists", bossPresentationHighpriestReplicaSeen
                && bossPresentationHighpriestReplicaOnScreen > 0,
                "product replica of the spawned boss exists and was on screen",
                "samples=" + bossPresentationHighpriestReplicaSamples
                + " onScreen=" + bossPresentationHighpriestReplicaOnScreen);
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestReplicaClips.Count > 0,
                "replica carried the product's own replicated clip indices",
                "clips=" + bossPresentationHighpriestReplicaClips.Count);
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestChildPathsSeen.Contains(BossPresentationHighpriestHeadPath)
                && bossPresentationHighpriestHeadChildRows.Count > 0 && bossPresentationHighpriestHeadChildVisibleFrames > 0,
                "0xAD child channel carried the independent head path",
                "rows=" + bossPresentationHighpriestHeadChildRows.Count
                + " samples=" + bossPresentationHighpriestHeadChildSamples
                + " visibleFrames=" + bossPresentationHighpriestHeadChildVisibleFrames
                + " paths=" + bossPresentationHighpriestChildPathsSeen.Count);
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestChildPathsSeen.Contains(BossPresentationHighpriestAmuletPath)
                && bossPresentationHighpriestAmuletChildRows.Count > 0 && bossPresentationHighpriestAmuletChildVisibleFrames > 0,
                "0xAD child channel carried the independent amulet path",
                "rows=" + bossPresentationHighpriestAmuletChildRows.Count
                + " samples=" + bossPresentationHighpriestAmuletChildSamples
                + " visibleFrames=" + bossPresentationHighpriestAmuletChildVisibleFrames);
            BossPresentationHighpriestCheck("screenVisible", bossPresentationHighpriestHeadChildSpriteIds.Count >= 2
                && bossPresentationHighpriestAmuletChildSpriteIds.Count >= 1,
                "replica head and amulet each carry their own frame sequence",
                "headIds=" + bossPresentationHighpriestHeadChildSpriteIds.Count
                + " amuletIds=" + bossPresentationHighpriestAmuletChildSpriteIds.Count);
            BossPresentationHighpriestCheck("peersSync", bossPresentationHighpriestReplicaDarkSeen,
                "client applied the Mergo black room the authority published",
                "frame=" + bossPresentationHighpriestReplicaDarkFrame);
            BossPresentationHighpriestCheck("peersSync", bossPresentationHighpriestReplicaDarkCleared,
                "client restored the lighting after the black room ended",
                "frame=" + bossPresentationHighpriestReplicaClearFrame);
            BossPresentationHighpriestCheck("peersSync", bossPresentationHighpriestReplicaRemoved,
                "replica retired after the death show", "lastFrame=" + bossPresentationHighpriestReplicaLastFrame);
            BossPresentationHighpriestCheck("peersSync", bossPresentationHighpriestRoomRows.Count > 0,
                "authoritative room state reached this peer",
                "rows=" + bossPresentationHighpriestRoomRows.Count);
            // The cross-peer head/amulet frame-set and darkness-window invariants are recomputed by
            // tests/analyze_highpriest.py from both receipts; they are not claimed here.
        }
        BossPresentationHighpriestCheck("performance", samplesOk, "frame samples collected and finite",
            "frames=" + bossPresentationHighpriestFrameDeltas.Count
            + " p95=" + p95.ToString("F2", CultureInfo.InvariantCulture)
            + " max=" + maximum.ToString("F2", CultureInfo.InvariantCulture));
        BossPresentationHighpriestUncoveredItem("product-gap:client-boss-intro-gull-only",
            "the product only replays a Gatling Gull entrance on the client (src/EtgMultiplayerBosses.cs:199-233/:588/:791);"
            + " the High Priest body/head/amulet GenericIntro lifecycle is not replayed there, so the client entrance"
            + " cells are registered as a product gap and never as a pass");
        BossPresentationHighpriestUncoveredItem("client-cleared-room-reconcile-not-attributed",
            "the arena prototype's roomEvents list is empty and the static gate keeps it that way"
            + " (tests/ProjectileInstanceArenaTests.cs:944), so the native room's"
            + " ON_ENEMIES_CLEARED -> END_TERRIFYING_AND_DARK event does not exist in the fixture; the product's"
            + " ReconcileClearedRoomDarkness (src/EtgMultiplayerRoomDarkness.cs:7-25) is only covered offline"
            + " (tests/RoomDarknessTests.cs), and this window records only the observed restore and the client's"
            + " residual-free state");
        BossPresentationHighpriestUncoveredItem("the room Entered -> TriggerSequence route",
            "the arena has no native boss trigger zone; the entrance is the original's own explicit"
            + " TriggerSequence and its explicit frame is published (same precedent as #81/#84)");
        BossPresentationHighpriestUncoveredItem("the native audio channel",
            "the black-room darken/lighten Wwise events and the boss battle music are outside this fixture's"
            + " receipt; the authored-audio capture hooks are not global PostEvent capture"
            + " (src/EtgMultiplayerAuthoredAudioCapture.cs:75)");
        BossPresentationHighpriestUncoveredItem("#119 challenge High Priest variant",
            "the Challenge HighPriest (candle / goop cleanup) is a separate ticket (#119) and is not part of #89");
        BossPresentationHighpriestUncoveredItem("player death during the Mergo window",
            "the Mergo bullet scripts can kill either player (fixture health 100, no refill); a downed player is"
            + " recorded but never judged as a presentation failure or as the show not happening");
    }

    // ---------------------------------------------------------------- evidence
    // The generator has no Unity JsonUtility anywhere: receipts go out through the product's own
    // FullSerializer writer and are read back with FullSerializer's parser (managed), so a list can
    // never silently collapse to zero entries between write and consume. The readback counts are
    // published in the receipt itself; a mismatch is an explicit harness INVALID, never a pass.
    private static void BossPresentationHighpriestWriteEvidence(Dictionary<string, object> evidence, string path)
    {
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("High Priest presentation evidence serialization failed: "
                + result.FormattedMessages);
        File.WriteAllText(path, fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static int BossPresentationHighpriestIntValue(fsData document, params string[] path)
    {
        fsData current = document;
        for (int i = 0; i < path.Length; i++)
        {
            fsData next;
            if (!current.IsDictionary || !current.AsDictionary.TryGetValue(path[i], out next)) return -1;
            current = next;
        }
        int parsed;
        return current.IsInt64 && int.TryParse(current.AsInt64.ToString(CultureInfo.InvariantCulture), out parsed) ? parsed : -1;
    }

    private static int BossPresentationHighpriestListCount(fsData document, params string[] path)
    {
        fsData current = document;
        for (int i = 0; i < path.Length; i++)
        {
            fsData next;
            if (!current.IsDictionary || !current.AsDictionary.TryGetValue(path[i], out next)) return -1;
            current = next;
        }
        return current.IsList ? current.AsList.Count : -1;
    }

    private void BossPresentationHighpriestVerifyReceiptReadback(string path, Dictionary<string, object> evidence)
    {
        int checksWritten = bossPresentationHighpriestChecks.Count;
        int callRowsWritten = bossPresentationHighpriestDarkCallRows.Count;
        int pathsWritten = bossPresentationHighpriestChildPathsSeen.Count;
        int headIdsWritten = bossPresentationHighpriestHeadSpriteIds.Count;
        int amuletIdsWritten = bossPresentationHighpriestAmuletSpriteIds.Count;
        int framesWritten = bossPresentationHighpriestFrameDeltas.Count;
        int groupsWritten = bossPresentationHighpriestGroupsOrder.Count;
        int checksRead = -1, callRowsRead = -1, pathsRead = -1, headIdsRead = -1, amuletIdsRead = -1;
        int framesRead = -1, groupsRead = -1;
        bool ok = false, writeReadOk = false;
        string detail = "-";
        try
        {
            fsData document = fsJsonParser.Parse(File.ReadAllText(path));
            checksRead = BossPresentationHighpriestListCount(document, "checks");
            callRowsRead = BossPresentationHighpriestListCount(document, "darkness", "callRows");
            pathsRead = BossPresentationHighpriestListCount(document, "children", "pathsSeen");
            headIdsRead = BossPresentationHighpriestListCount(document, "head", "spriteIds");
            amuletIdsRead = BossPresentationHighpriestListCount(document, "amulet", "spriteIds");
            framesRead = BossPresentationHighpriestIntValue(document, "performance", "frames");
            groupsRead = BossPresentationHighpriestListCount(document, "groups");
            // Frames/checks/groups are the three writer-owned collections every receipt must round-trip;
            // a silent drop here would make the whole receipt unreadable evidence, so it is a fixture failure.
            writeReadOk = framesRead == framesWritten && checksRead == checksWritten && groupsRead == groupsWritten
                && framesWritten > 0 && checksWritten > 0 && groupsWritten > 0;
            ok = checksRead == checksWritten && callRowsRead == callRowsWritten
                && pathsRead == pathsWritten && headIdsRead == headIdsWritten && amuletIdsRead == amuletIdsWritten;
            // Only writer-owned lists can be required to be non-empty here. darkness.callRows and the
            // client's children paths depend on whether the fight actually reached that moment, so an
            // empty one is a FAIL_NATIVE for the analyzer, never a readback (fixture) failure.
            List<string> empty = new List<string>();
            if (checksWritten == 0 || checksRead == 0) empty.Add("checks");
            if (role == "A")
            {
                if (headIdsWritten == 0 || headIdsRead == 0) empty.Add("head.spriteIds");
                if (amuletIdsWritten == 0 || amuletIdsRead == 0) empty.Add("amulet.spriteIds");
            }
            if (!ok || empty.Count > 0)
            {
                detail = "lists " + (empty.Count > 0 ? "empty(" + String.Join(",", empty.ToArray()) + ")" : "read-mismatch")
                    + " checks=" + checksWritten + "/" + checksRead
                    + " callRows=" + callRowsWritten + "/" + callRowsRead
                    + " paths=" + pathsWritten + "/" + pathsRead
                    + " headIds=" + headIdsWritten + "/" + headIdsRead
                    + " amuletIds=" + amuletIdsWritten + "/" + amuletIdsRead;
                ok = false;
            }
        }
        catch (Exception error)
        {
            detail = "receipt readback threw: " + error;
        }
        evidence["readback"] = ChancebulonObject(
            "checksWritten", checksWritten, "checksRead", checksRead,
            "darknessCallRowsWritten", callRowsWritten, "darknessCallRowsRead", callRowsRead,
            "childPathsWritten", pathsWritten, "childPathsRead", pathsRead,
            "headIdsWritten", headIdsWritten, "headIdsRead", headIdsRead,
            "amuletIdsWritten", amuletIdsWritten, "amuletIdsRead", amuletIdsRead,
            "listsOk", ok, "detail", detail);
        evidence["writeRead"] = ChancebulonObject(
            "writeFrames", framesWritten, "readFrames", framesRead,
            "writeChecks", checksWritten, "readChecks", checksRead,
            "writeGroups", groupsWritten, "readGroups", groupsRead,
            "ok", writeReadOk);
        if (!ok || !writeReadOk)
        {
            bossPresentationHighpriestHarnessFailed = true;
            if (bossPresentationHighpriestProblem == null)
                bossPresentationHighpriestProblem = "receipt readback failed: " + detail;
        }
        Log("HIGHPRIEST-READBACK role=" + role + " ok=" + ok
            + " checks=" + checksWritten + "/" + checksRead
            + " callRows=" + callRowsWritten + "/" + callRowsRead
            + " paths=" + pathsWritten + "/" + pathsRead
            + " headIds=" + headIdsWritten + "/" + headIdsRead
            + " amuletIds=" + amuletIdsWritten + "/" + amuletIdsRead
            + " writeRead=" + writeReadOk
            + " frames=" + framesWritten + "/" + framesRead
            + " groups=" + groupsWritten + "/" + groupsRead);
    }

    private void WriteBossPresentationHighpriestEvidence()
    {
        if (bossPresentationHighpriestWriting) return;
        bossPresentationHighpriestWriting = true;
        try
        {
            float p50 = ProjectileCasePercentile(bossPresentationHighpriestFrameDeltas, .5f) * 1000f;
            float p95 = ProjectileCasePercentile(bossPresentationHighpriestFrameDeltas, .95f) * 1000f;
            float p99 = ProjectileCasePercentile(bossPresentationHighpriestFrameDeltas, .99f) * 1000f;
            float maximum = 0f;
            int over50 = 0, over100 = 0;
            for (int i = 0; i < bossPresentationHighpriestFrameDeltas.Count; i++)
            {
                float ms = bossPresentationHighpriestFrameDeltas[i] * 1000f;
                if (ms > maximum) maximum = ms;
                if (ms > 50f) over50++;
                if (ms > 100f) over100++;
            }
            bool allPassed = true;
            List<Dictionary<string, object>> groupRows = new List<Dictionary<string, object>>();
            foreach (string group in bossPresentationHighpriestGroupsOrder)
            {
                List<string> names = bossPresentationHighpriestGroups[group];
                bool groupPassed = names.Count > 0;
                List<string> passing = new List<string>();
                for (int i = 0; i < bossPresentationHighpriestChecks.Count; i++)
                {
                    Dictionary<string, object> row = bossPresentationHighpriestChecks[i];
                    if (!string.Equals(Convert.ToString(row["group"], CultureInfo.InvariantCulture), group, StringComparison.Ordinal))
                        continue;
                    if (Convert.ToBoolean(row["passed"], CultureInfo.InvariantCulture)) passing.Add(Convert.ToString(row["name"], CultureInfo.InvariantCulture));
                }
                groupPassed = names.Count > 0 && passing.Count == names.Count;
                if (!groupPassed) allPassed = false;
                groupRows.Add(ChancebulonObject("group", group, "passed", groupPassed,
                    "checks", names.Count, "passing", passing.Count));
            }
            bool harness = bossPresentationHighpriestHarnessFailed || bossPresentationHighpriestStatus == "FAIL_HARNESS";
            bool passedOverall = allPassed && !harness && bossPresentationHighpriestUnobserved.Count == 0;
            Dictionary<string, object> binding = ChancebulonObject(
                "discovered", !string.IsNullOrEmpty(bossPresentationHighpriestEnemyGuid)
                    && bossPresentationHighpriestEnemyGuid != "-",
                "entry", bossPresentationHighpriestEnemyName, "prefab", bossPresentationHighpriestPrefabName,
                "guid", bossPresentationHighpriestEnemyGuid,
                "scanned", bossPresentationHighpriestBankScanned, "matches", bossPresentationHighpriestBankMatches,
                "duplicates", bossPresentationHighpriestRejectDuplicate,
                "generic", bossPresentationHighpriestHasGeneric, "specific", bossPresentationHighpriestHasSpecific,
                "mergo", bossPresentationHighpriestHasMergo, "head", bossPresentationHighpriestHasHead,
                "amulet", bossPresentationHighpriestHasAmulet, "shadow", bossPresentationHighpriestHasShadow,
                "rejects", ChancebulonObject("noIntro", bossPresentationHighpriestRejectNoIntro,
                    "noSpecific", bossPresentationHighpriestRejectNoSpecific,
                    "noHealth", bossPresentationHighpriestRejectNoHealth,
                    "notBoss", bossPresentationHighpriestRejectNotBoss,
                    "noMergo", bossPresentationHighpriestRejectNoMergo,
                    "noHead", bossPresentationHighpriestRejectNoHead,
                    "noAmulet", bossPresentationHighpriestRejectNoAmulet));
            Dictionary<string, object> entry = ChancebulonObject(
                "explicitTrigger", bossPresentationHighpriestTriggerExplicit == 1,
                "triggerFrame", bossPresentationHighpriestTriggerFrame,
                "beginFrame", bossPresentationHighpriestIntroBeginFrame,
                "endFrame", bossPresentationHighpriestIntroEndFrame,
                "completed", bossPresentationHighpriestIntroCompleted,
                "introCompleted", bossPresentationHighpriestIntroCompleted,
                "isBossIntroSeen", bossPresentationHighpriestIsBossIntroSeen,
                "phases", bossPresentationHighpriestPhaseRows, "phasesSeen", bossPresentationHighpriestPhasesSeen.Count,
                "unknownPhases", bossPresentationHighpriestUnknownPhases,
                "bodyClips", new List<string>(bossPresentationHighpriestBodyClips),
                "bodyClipRows", bossPresentationHighpriestBodyClipRows,
                "rowsDropped", bossPresentationHighpriestIntroRowsDropped);
            Dictionary<string, object> head = ChancebulonObject(
                "present", bossPresentationHighpriestHasHead,
                "sprite", bossPresentationHighpriestHeadSprite == null ? "-" : bossPresentationHighpriestHeadSprite.name,
                "collection", bossPresentationHighpriestHeadSprite == null || bossPresentationHighpriestHeadSprite.Collection == null
                    ? "-" : bossPresentationHighpriestHeadSprite.Collection.name,
                "clips", new List<string>(bossPresentationHighpriestHeadClips),
                "spriteIds", new List<int>(bossPresentationHighpriestHeadSpriteIds),
                "rows", bossPresentationHighpriestIntroHeadRows,
                "disabledFrames", bossPresentationHighpriestHeadDisabledFrames,
                "animatorDisabledFrames", bossPresentationHighpriestHeadAnimatorDisabledFrames,
                "enabledRestoredFrame", bossPresentationHighpriestHeadEnabledRestoredFrame,
                "cleanupReenabledFrame", bossPresentationHighpriestCleanupReenabledFrame,
                "showHeadObserved", bossPresentationHighpriestShowHeadObserved,
                "gunAppearObserved", bossPresentationHighpriestGunAppearObserved);
            Dictionary<string, object> amulet = ChancebulonObject(
                "present", bossPresentationHighpriestHasAmulet,
                "sprite", bossPresentationHighpriestAmuletSprite == null ? "-" : bossPresentationHighpriestAmuletSprite.name,
                "collection", bossPresentationHighpriestAmuletSprite == null || bossPresentationHighpriestAmuletSprite.Collection == null
                    ? "-" : bossPresentationHighpriestAmuletSprite.Collection.name,
                "clips", new List<string>(bossPresentationHighpriestAmuletClips),
                "spriteIds", new List<int>(bossPresentationHighpriestAmuletSpriteIds),
                "rows", bossPresentationHighpriestIntroAmuletRows,
                "animator", bossPresentationHighpriestAmuletAnimator != null);
            Dictionary<string, object> mergo = ChancebulonObject(
                "attackStarts", bossPresentationHighpriestAttackStarts,
                "attackEnds", bossPresentationHighpriestAttackEnds,
                "firstStartFrame", bossPresentationHighpriestFirstAttackStartFrame,
                "firstEndFrame", bossPresentationHighpriestFirstAttackEndFrame,
                "secondStartFrame", bossPresentationHighpriestSecondAttackStartFrame,
                "statesSeen", new List<string>(bossPresentationHighpriestStatesSeen),
                "stateRows", bossPresentationHighpriestStateRows,
                "stateRowsDropped", bossPresentationHighpriestStateRowsDropped,
                "vanishRows", bossPresentationHighpriestVanishRows,
                "vanishRowsDropped", bossPresentationHighpriestVanishRowsDropped,
                "updates", bossPresentationHighpriestMergoUpdates,
                "continuousFrames", bossPresentationHighpriestMergoContinuousFrames,
                "endCalled", bossPresentationHighpriestMergoEndCalled,
                "fireFrames", bossPresentationHighpriestFireFrames,
                "renderersOffFrame", bossPresentationHighpriestRenderersOffFrame,
                "renderersOnFrame", bossPresentationHighpriestRenderersOnFrame,
                "bodyHiddenFrames", bossPresentationHighpriestBodyHiddenFrames,
                "bodyVisibleAfterVanishFrames", bossPresentationHighpriestBodyVisibleAfterVanishFrames,
                "shadowAlphaMin", float.IsNaN(bossPresentationHighpriestShadowAlphaMin) ? -1f : bossPresentationHighpriestShadowAlphaMin,
                "shadowAlphaMax", float.IsNaN(bossPresentationHighpriestShadowAlphaMax) ? -1f : bossPresentationHighpriestShadowAlphaMax,
                "rigidbodyDisabledFrame", bossPresentationHighpriestSpecDisabledFrame,
                "rigidbodyEnabledFrame", bossPresentationHighpriestSpecEnabledFrame,
                "introPhasesDuring", new List<int>(bossPresentationHighpriestMergoIntroPhases),
                "introViolationFrames", bossPresentationHighpriestMergoIntroViolationFrames,
                "attackSubState", true,
                "introReplayedOnVanish", bossPresentationHighpriestMergoIntroViolationFrames > 0,
                "healthThresholds", new List<float>(bossPresentationHighpriestMergoHealthThresholds),
                "healthGateDamageCount", bossPresentationHighpriestHealthGateDamageCount,
                "healthGateDamageTotal", bossPresentationHighpriestHealthGateDamageTotal,
                "gateFirst", bossPresentationHighpriestMergoGateFirst,
                "gateLast", bossPresentationHighpriestMergoGateLast,
                "gateRows", bossPresentationHighpriestMergoGateRows,
                "gateRowsDropped", bossPresentationHighpriestMergoGateRowsDropped);
            Dictionary<string, object> darkness = ChancebulonObject(
                "hookInstalled", bossPresentationHighpriestHookInstalled,
                "combatEnterFrame", bossPresentationHighpriestCombatEnterFrame,
                "combatEnterAmbient", bossPresentationHighpriestCombatEnterAmbient,
                "combatEnterPointMultiplier", bossPresentationHighpriestCombatEnterPointMultiplier,
                "phaseExitFrame", bossPresentationHighpriestPhaseExitFrame,
                "phaseEnterFrame", bossPresentationHighpriestPhaseEnterFrame,
                "clearRestoreFrame", bossPresentationHighpriestClearRestoreFrame,
                "preDeathEndFrame", bossPresentationHighpriestPreDeathEndFrame,
                "preDeathExplicitDispatch", bossPresentationHighpriestPreDeathExplicitDispatch,
                "clearRestoreForced", bossPresentationHighpriestClearRestoreForced,
                "darkSeen", bossPresentationHighpriestDarkSeen,
                "rows", bossPresentationHighpriestDarkRows, "rowsDropped", bossPresentationHighpriestDarkRowsDropped,
                "callRows", bossPresentationHighpriestDarkCallRows, "callRowsDropped", bossPresentationHighpriestDarkCallRowsDropped);
            Dictionary<string, object> death = ChancebulonObject(
                "viaHealthHaver", bossPresentationHighpriestDeathViaHealthHaver,
                "deathFrame", bossPresentationHighpriestDeathFrame,
                "actorDestroyedFrame", bossPresentationHighpriestActorDestroyedFrame,
                "roomClearedFrame", bossPresentationHighpriestRoomClearedFrame,
                "clearObservedFrame", bossPresentationHighpriestClearObservedFrame,
                "activeEnemiesAfterDeath", bossPresentationHighpriestActiveEnemiesAfterDeath);
            Dictionary<string, object> replica = ChancebulonObject(
                "seen", bossPresentationHighpriestReplicaSeen,
                "firstFrame", bossPresentationHighpriestReplicaFirstFrame,
                "lastFrame", bossPresentationHighpriestReplicaLastFrame,
                "samples", bossPresentationHighpriestReplicaSamples,
                "onScreen", bossPresentationHighpriestReplicaOnScreen,
                "clipIndices", new List<int>(bossPresentationHighpriestReplicaClipIndices),
                "clips", new List<string>(bossPresentationHighpriestReplicaClips),
                "removed", bossPresentationHighpriestReplicaRemoved,
                "darkSeen", bossPresentationHighpriestReplicaDarkSeen,
                "darkFrame", bossPresentationHighpriestReplicaDarkFrame,
                "darkCleared", bossPresentationHighpriestReplicaDarkCleared,
                "clearFrame", bossPresentationHighpriestReplicaClearFrame,
                "actorSeen", bossPresentationHighpriestReplicaActorSeen,
                "shadow", bossPresentationHighpriestReplicaShadow,
                "rows", bossPresentationHighpriestReplicaRows, "rowsDropped", bossPresentationHighpriestReplicaRowsDropped);
            Dictionary<string, object> children = ChancebulonObject(
                "pathsSeen", new List<string>(bossPresentationHighpriestChildPathsSeen),
                "headPath", BossPresentationHighpriestHeadPath,
                "amuletPath", BossPresentationHighpriestAmuletPath,
                "head", ChancebulonObject("rows", bossPresentationHighpriestHeadChildRows,
                    "samples", bossPresentationHighpriestHeadChildSamples,
                    "visibleFrames", bossPresentationHighpriestHeadChildVisibleFrames,
                    "spriteIds", new List<int>(bossPresentationHighpriestHeadChildSpriteIds)),
                "amulet", ChancebulonObject("rows", bossPresentationHighpriestAmuletChildRows,
                    "samples", bossPresentationHighpriestAmuletChildSamples,
                    "visibleFrames", bossPresentationHighpriestAmuletChildVisibleFrames,
                    "spriteIds", new List<int>(bossPresentationHighpriestAmuletChildSpriteIds)),
                "other", ChancebulonObject("samples", bossPresentationHighpriestOtherChildSamples,
                    "rows", bossPresentationHighpriestOtherChildRows),
                "rowsDropped", bossPresentationHighpriestChildRowsDropped);
            Dictionary<string, object> roomState = ChancebulonObject(
                "rows", bossPresentationHighpriestRoomRows, "rowsDropped", bossPresentationHighpriestRoomRowsDropped);
            Dictionary<string, object> performance = ChancebulonObject("p50Ms", p50, "p95Ms", p95, "p99Ms", p99,
                "maximumMs", maximum, "framesOver50", over50, "framesOver100", over100,
                "frames", bossPresentationHighpriestFrameDeltas.Count,
                "framesDropped", bossPresentationHighpriestFrameDeltasDropped);
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", BossPresentationHighpriestIssue, "case", BossPresentationHighpriestCaseId,
                "instanceId", BossPresentationHighpriestInstanceId, "role", role,
                "measurement", Arg("-etgm-projectile-observation") ?? "Motion",
                "validated", true, "passed", passedOverall, "harnessFailed", harness,
                "status", harness ? "FAIL_HARNESS"
                    : (passedOverall ? "PASS" : (bossPresentationHighpriestProductFailed ? "FAIL_PRODUCT" : "INCOMPLETE")),
                "problem", bossPresentationHighpriestProblem ?? "-",
                "binding", binding, "entry", entry, "head", head, "amulet", amulet,
                "mergo", mergo, "darkness", darkness, "death", death,
                "replica", replica, "children", children, "roomState", roomState,
                "checks", bossPresentationHighpriestChecks, "checkRowsDropped", bossPresentationHighpriestCheckRowsDropped,
                "conclusions", groupRows, "groups", new List<string>(bossPresentationHighpriestGroupsOrder),
                "performance", performance,
                "unobserved", bossPresentationHighpriestUnobserved.Count > 0,
                "unobservedCount", bossPresentationHighpriestUnobserved.Count,
                "unobservedItems", bossPresentationHighpriestUnobserved,
                "uncovered", bossPresentationHighpriestUncovered.Count > 0,
                "uncoveredCount", bossPresentationHighpriestUncovered.Count,
                "uncoveredItems", bossPresentationHighpriestUncovered,
                "productGapCandidates", new List<string> { "product-gap:client-boss-intro-gull-only" },
                "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
                "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
                "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
                "arenaPrototypeIndex", instanceArenaPrototypeIndex,
                "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true,
                "nativeEffectsUnmodified", true,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "One original High Priest entrance (explicit GenericIntroDoer.TriggerSequence),"
                    + " two original Mergo attack invocations pumped through the engine's own Init/Start and"
                    + " Update/ContinuousUpdate order, one real HealthHaver.ApplyDamage death inside the second"
                    + " black room and one room clear. Nothing in the prefab, behaviours, damage, collision, VFX"
                    + " rotation or timing is mutated; the client publishes only its own product tables and the"
                    + " lighting values the product applied.");
            string evidencePath = Path.Combine(output, "projectile-instance.json");
            BossPresentationHighpriestWriteEvidence(evidence, evidencePath);
            BossPresentationHighpriestVerifyReceiptReadback(evidencePath, evidence);
            bool harnessNow = bossPresentationHighpriestHarnessFailed || bossPresentationHighpriestStatus == "FAIL_HARNESS";
            if (harnessNow != harness)
            {
                harness = harnessNow;
                evidence["harnessFailed"] = harness;
                evidence["status"] = harness ? "FAIL_HARNESS"
                    : (passedOverall ? "PASS" : (bossPresentationHighpriestProductFailed ? "FAIL_PRODUCT" : "INCOMPLETE"));
                evidence["problem"] = bossPresentationHighpriestProblem ?? "-";
            }
            BossPresentationHighpriestWriteEvidence(evidence, evidencePath);
            Log("HIGHPRIEST-PRESENTATION evidence role=" + role
                + " status=" + Convert.ToString(evidence["status"])
                + " passed=" + passedOverall + " checks=" + bossPresentationHighpriestChecks.Count
                + " unobserved=" + bossPresentationHighpriestUnobserved.Count);
        }
        catch (Exception error)
        {
            Log("HIGHPRIEST-PRESENTATION evidence write failed: " + error);
        }
        finally
        {
            bossPresentationHighpriestWriting = false;
        }
    }
}
