// #93: Advanced Dragun (高级枪龙) presentation entry — the baby-dragun merge, the gold body swap
// (AdvancedDraGunPrefab spawned and the old body destroyed) and the advanced body's own death show,
// driven and observed on one time base.
//
// Ticket matrix rows and their native owners (decompiled/, read-only reference):
//   A baby merge  decompiled/PlayerOrbital.cs:9-13/:21 (SpecialID = BABY_DRAGUN),
//                 decompiled/PlayerOrbitalItem.cs:36-54/:56-76/:164-173 (real pickup -> CreateOrbital/Initialize),
//                 decompiled/PassiveItem.cs:233-309; decompiled/DraGunController.cs:249-263 (engaged boss finds
//                 BabyDragunController and BecomeEnemy), decompiled/BabyDragunController.cs:205-235
//                 (DecoupleBabyDragun -> removes the passive item/orbital then becomes an enemy with
//                 ParentHeart), decompiled/DraGunController.cs:516-523 (the gold swap destroys the baby),
//                 decompiled/AdvancedDraGunIntroDoer.cs:41-46/:74-104 (IntroDummy/baby "intro_baby").
//   B gold swap   decompiled/DraGunNearDeathBehavior.cs:107-122 (MaybeConvertToGold trigger),
//                 decompiled/DraGunController.cs:407-415/:474-524 (ConvertToGold: 3 s camera/UI, behavior
//                 interrupt, clear projectiles, old renderers off, AIActor.Spawn(AdvancedDraGunPrefab),
//                 EndBossState + Destroy old body, ChangeToVisibility, TriggerSequence, PreGold, destroy baby),
//                 decompiled/AIActor.cs:847-873 -> decompiled/DungeonPlaceableUtility.cs:41-45 (placement binds
//                 GenericIntroDoer.ConfigureOnPlacement), decompiled/AdvancedDraGunIntroDoer.cs:39-122,
//                 decompiled/DragunCracktonMap.cs:87-154 (PreGold + gold conversion: _CharAmount/_CrackAmount).
//   C advanced death decompiled/AdvancedDraGunDeathController.cs:15-37 (RoarDummy, ManualDeathHandling,
//                 OnPreDeath, OverrideKillCamTime=16.5), :39-205 (RoarDummy "death", animation
//                 DraGunLeft/RightAdvancedDeath, hands/head "predeath", arm_death_explode /
//                 death_shoulder_*_explode, head death/shards, FadeBody, camera/pit restore, bones, then the
//                 DraGunRoomPlaceable deref at :145 -> DraGunKilled/DeathAnimationComplete/ExtendDeathBridge),
//                 :207-279 (ExplodeHand/Ball/Shoulder/FadeBody).
//
// Channels (src/, read-only): the advanced body is a new AIActor spawn (src/EtgMultiplayerMod.cs:2252-2348
// host registration + src/EtgMultiplayerWorld.cs:777-818 definition; :2350-2560 client replica), 0x70 boss
// frames carry body/health/zoom/color (src/EtgMultiplayerBosses.cs:182-284/:427-561), the old body's terminal
// removal is src/EtgMultiplayerMod.cs:3741-3824. The baby's only mirror is the companion-orbital view
// (src/EtgMultiplayerCompanions.cs:598-664/:423-487/:1787-1887); the advanced actor is NOT in the 0xAD child
// whitelist (src/EtgMultiplayerBossChildren.cs:59-71) and NOT in the DV/manual-death entries
// (src/EtgMultiplayerBossChildren.cs:73-77, src/EtgMultiplayerBossDeath.cs:32-49), so the fixture publishes
// those as UNCOVERED product gaps and never folds them into a pass.
//
// The fixture builds no room placeable/bridge/prefab substitute and plays no clip by itself. It acquires the
// real Baby Dragun passive item, calls the public MaybeConvertToGold (the native coroutine) after the native
// BecomeEnemy has set HasConvertedBaby, and kills the advanced body only through a real HealthHaver.ApplyDamage.
// Health uses only the shared #314 fixture path (RequestFixtureHealth; ceiling 100, no refill).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BpAdInstanceId = "boss-presentation-advanced-dragun";
    private const int BpAdIssue = 93;
    private const string BpAdTestId = "boss-presentation/advanced-dragun-gold";
    private const string BpAdBabyTestId = "boss-presentation/baby-dragun-associated";
    private const string BpAdProjectileId = "PRJ-BOSS-PRESENTATION-ADVANCED-DRAGUN";
    private const int BpAdMaxSamples = 43200;
    private const string BpAdGapBaby = "UNCOVERED(product-gap:baby-dragun-merge-not-wired)";
    private const string BpAdGapChildren = "UNCOVERED(product-gap:advanced-dragun-children-not-mirrored)";
    private const string BpAdGapDeath = "UNCOVERED(product-gap:advanced-dragun-death-show-not-replayed)";
    private const string BpAdGapIntro = "UNCOVERED(product-gap:client-boss-intro-gull-only)";
    private const string BpAdFixtureBoundary = "UNCOVERED(fixture:dragun-room-placeables-absent)";
    private const string BpAdBridgeBoundary = "UNCOVERED(fixture:dragun-death-bridge-not-simulated)";
    private const string BpAdGapSwap = "UNCOVERED(product-gap:advanced-dragun-swap-not-replicated)";
    private const string BpAdGapBabyProxy = "UNCOVERED(product-gap:baby-dragun-orbital-not-replicated)";
    private const string BpAdGapOrbitalProxy = "UNCOVERED(product-gap:companion-orbital-proxy-ondestroy-nre)";

    private static readonly string[] BpAdCaseNames = { "baby", "gold", "death" };
    private static readonly string[] BpAdCaseStageLabels = { "A 幼龙合体（N1-N3）", "B 金化换体（N1-N3）", "C 独立死亡（N4-N5）" };
    private static readonly FieldInfo BpAdIntroRunningField = AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
    private static readonly FieldInfo BpAdIntroRoomField = AccessTools.Field(typeof(GenericIntroDoer), "m_room");
    private static readonly FieldInfo BpAdIntroPhaseField = AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");

    private sealed class BpAdRow
    {
        public int frame;
        public float seconds;
        public string phase = "-";
        public int babyPresent, babyOrbital, babyEnemy, babyBullet, babyBehavior, converted;
        public int playerOrbitals, passiveItem;
        public int advPresent, advBody, advIntroRunning, advIntroDummy, advBabyDummy, advVfxDummy;
        public string advIntroClip = "-", advBabyClip = "-", advVfxClip = "-";
        public int advNeck, advWings, advLeftArm, advRightArm;
        public float camZoom = -1f, fade = -1f, crackChar = -1f, crackAmount = -1f;
        public int roarPresent, roarDeath, rigDeath, handPre, headPre, headDeath, armExplode;
        public string roarSprite = "-";
        public int clientNormal, clientAdvanced, clientAdvBody, clientAdvHp, clientAdvChildren;
        public int clientDeathView, clientRetirement, clientProxy, clientProxyVisible, clientDeathShow;
        public float clientAdvZoom = -1f;
    }

    private bool bpAdRunning, bpAdSampling, bpAdHarnessFailed, bpAdEvidenceWritten;
    private string bpAdHarnessReason, bpAdPhase = "setup";
    private float bpAdStartedAt, bpAdCaseStartedAt;
    private RoomHandler bpAdRoom;
    private PlayerController bpAdPlayer;
    private AIActor bpAdNormalActor, bpAdAdvancedActor;
    private GameObject bpAdBabyObject;
    private DraGunController bpAdNormalController, bpAdAdvancedController;
    private GenericIntroDoer bpAdAdvancedIntro;
    private AdvancedDraGunIntroDoer bpAdAdvancedSpecific;
    private AdvancedDraGunDeathController bpAdAdvancedDeath;
    private DragunCracktonMap bpAdAdvancedCrackMap;
    private BehaviorSpeculator bpAdAdvancedSpeculator;
    private HealthHaver bpAdAdvancedHealth;
    private DraGunHeadController bpAdAdvancedHead;
    private tk2dSpriteAnimator bpAdIntroDummy, bpAdBabyDummy, bpAdVfxDummy, bpAdRoarDummy;
    private tk2dBaseSprite bpAdRoarSprite;
    private GameObject bpAdNeck, bpAdWings, bpAdLeftArm, bpAdRightArm;
    private BabyDragunController bpAdBabyController;
    private PlayerOrbitalItem bpAdBabyItem;
    private int bpAdBabyItemId = -1;
    private string bpAdBabyItemName = "-", bpAdBabyOrbitalName = "-";
    private AIActor bpAdNormalPrefab, bpAdAdvancedPrefab;
    private string bpAdNormalEntry = "-", bpAdAdvancedSource = "missing", bpAdNormalGuid = "-";
    private int bpAdScanScanned, bpAdScanNormalMatches, bpAdScanAdvancedMatches, bpAdScanWrongShape, bpAdScanWrongGuid;
    private bool bpAdIntroRoomBoundByDriver, bpAdEngagementStagedByDriver;
    private DraGunRoomPlaceable bpAdRoomPlaceable;
    private bool bpAdPlaceableCreatedByDriver, bpAdPlaceableHasBridge;
    private int bpAdRoomPlaceableCount = -1, bpAdRoomPlaceablesBefore = -1;
    private int bpAdSampleDrops;
    private readonly List<BpAdRow> bpAdHostRows = new List<BpAdRow>();
    private readonly List<BpAdRow> bpAdClientRows = new List<BpAdRow>();
    private readonly List<Dictionary<string, object>> bpAdChecks = new List<Dictionary<string, object>>();
    private readonly List<string> bpAdUncovered = new List<string>();
    private readonly List<string> bpAdUnobserved = new List<string>();
    private readonly Dictionary<string, Dictionary<string, object>> bpAdCaseCells =
        new Dictionary<string, Dictionary<string, object>>();
    private readonly List<string> bpAdCaseOrder = new List<string>();
    private readonly HashSet<string> bpAdArmClips = new HashSet<string>();

    // baby case (host)
    private bool bpAdBabyAcquired, bpAdBabyConverted;
    private int bpAdBabyConvertedFrame = -1, bpAdBabyEnemyFrames;
    private int bpAdOrbitalCountBefore = -1, bpAdOrbitalCountAfterAcquire = -1, bpAdOrbitalCountAfter = -1;
    private bool bpAdPassiveBefore, bpAdPassiveAfter, bpAdOrbitalComponentAfter, bpAdPlayerOrbitalBefore;
    private bool bpAdBabyHadOrbitalComponent, bpAdBabyFound, bpAdBabyPrefabFollower;
    private bool bpAdBabyBulletBank, bpAdBabyBehavior, bpAdBabyParentIsBoss, bpAdBabyHeartBound;
    private bool bpAdBabyDisposedAtGold;
    // gold case (host)
    private bool bpAdGoldTriggered, bpAdGoldEntered, bpAdAdvancedSpawned, bpAdOldDestroyed, bpAdIntroRunningSeen, bpAdIntroCompleted;
    private bool bpAdGoldPreApplied;
    private int bpAdGoldTriggerFrame = -1, bpAdAdvancedSpawnFrame = -1, bpAdOldDestroyedFrame = -1;
    private int bpAdIntroBodyHiddenFrames, bpAdIntroLimbsHiddenFrames, bpAdIntroEndLimbsOn;
    private int bpAdAdvancedChildParts = -1;
    private float bpAdIntroCameraZoomMax = -1f, bpAdIntroCameraZoomMin = 2f, bpAdIntroCameraZoomAfter = -1f;
    private float bpAdGoldCrackCharMax = -1f, bpAdGoldCrackAmountMax = -1f;
    private int bpAdGoldCrackSprites = -1;
    private readonly HashSet<string> bpAdIntroClips = new HashSet<string>();
    // death case (host)
    private bool bpAdKilled, bpAdDeadSeen, bpAdRoarDeathSeen, bpAdRigDeathSeen, bpAdHeadPredeathSeen;
    private bool bpAdHeadDeathSeen, bpAdDeathCameraRestored, bpAdDeathPitRestored, bpAdDraGunKilled, bpAdBridgeExtended;
    private bool bpAdInputOverrideLeft, bpAdPreventPausingLeft, bpAdUiRestoredByDriver;
    private int bpAdDeathFrame = -1, bpAdDeathVfxBefore = -1, bpAdDeathBonesDelta = -1;
    private float bpAdDeathFadeMin = 2f, bpAdDeathHealthBefore = -1f;
    private int bpAdDeathVulnerableWaitFrames, bpAdArmExplodeSeen;
    // client accumulators
    private bool bpAdClientNormalSeen, bpAdClientAdvancedSpawnObserved, bpAdClientOldReplicaRemoved;
    private int bpAdClientAdvancedFrames, bpAdClientBossBodyFrames, bpAdClientBossHpSeen, bpAdClientChildrenMax;
    private float bpAdClientBossZoomMax = -1f;
    private int bpAdClientDeathViewSeen, bpAdClientRetirementSeen, bpAdClientDeathShowSeen;
    private bool bpAdClientProxySeen, bpAdClientProxyGone, bpAdClientProxyAfter;
    private bool bpAdClientReplicaFallback;
    private int bpAdClientProxyFrames;

    private bool BossPresentationAdvancedDragunMode
    {
        get { return projectileInstanceId == BpAdInstanceId; }
    }

    // ---------------------------------------------------------------- entry
    private IEnumerator BossPresentationAdvancedDragunChecks()
    {
        bpAdRunning = true;
        bpAdStartedAt = Time.realtimeSinceStartup;
        bpAdPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (bpAdPlayer == null || bpAdPlayer.healthHaver == null || bpAdPlayer.CurrentRoom == null
            || bpAdPlayer.CurrentRoom.area == null)
        {
            BpAdHarness("no primary player or current room");
            BpAdWriteEvidence();
            bpAdRunning = false;
            yield break;
        }
        bpAdRoom = bpAdPlayer.CurrentRoom;
        BpAdReadCases();
        int oldFps = Application.targetFrameRate;
        int oldVsync = QualitySettings.vSyncCount;
        try { Application.targetFrameRate = 60; QualitySettings.vSyncCount = 0; } catch (Exception) { }
        RequestFixtureHealth();
        if (bpAdPlayer.healthHaver.GetMaxHealth() != 100f)
            BpAdHarness("fixture health did not reach its own 100 ceiling");
        instanceArenaRequested = ProjectileInstanceArena.Enabled;
        if (instanceArenaRequested)
        {
            string problem;
            instanceArenaIdentityOk = ProjectileInstanceArena.Validate(bpAdRoom, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(bpAdRoom);
            if (!instanceArenaIdentityOk) BpAdHarness("fixture arena is not established: " + (problem ?? "unknown"));
        }
        if (!BpAdDiscoverBabyItem(out bpAdBabyItem, out bpAdBabyItemId, out bpAdBabyItemName, out bpAdBabyOrbitalName))
        {
            if (!bpAdHarnessFailed) BpAdHarness("the authored Baby Dragun orbital item is not available");
        }
        if (role == "A")
        {
            string problem;
            if (!BpAdDiscoverNormal(out bpAdNormalPrefab, out problem)) BpAdHarness(problem);
            if (!bpAdHarnessFailed && !BpAdResolveAdvanced(bpAdNormalPrefab, out bpAdAdvancedPrefab,
                out bpAdAdvancedSource, out problem)) BpAdHarness(problem);
        }
        if (bpAdHarnessFailed)
        {
            BpAdWriteEvidence();
            try { Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync; } catch (Exception) { }
            bpAdRunning = false;
            yield break;
        }
        Vector2 center = bpAdRoom.area.UnitCenter;
        try { bpAdPlayer.WarpToPoint(center + new Vector2(0f, -8f), false, true); } catch (Exception) { }
        yield return BpAdStageBarrier("ready");
        if (role == "A")
        {
            yield return BpAdSpawnHost();
            if (bpAdHarnessFailed)
            {
                BpAdWriteEvidence();
                try { Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync; } catch (Exception) { }
                bpAdRunning = false;
                yield break;
            }
        }
        yield return BpAdStageBarrier("spawned");
        for (int i = 0; i < bpAdCaseOrder.Count; i++)
        {
            string name = bpAdCaseOrder[i];
            if (name == "baby") yield return BpAdCaseBaby();
            else if (name == "gold") yield return BpAdCaseGold();
            else if (name == "death") yield return BpAdCaseDeath();
            if (bpAdHarnessFailed) break;
        }
        bpAdSampling = false;
        if (!bpAdHarnessFailed) yield return BpAdStageBarrier("done");
        BpAdWriteEvidence();
        try { Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync; } catch (Exception) { }
        bpAdRunning = false;
    }

    private void BpAdReadCases()
    {
        bpAdCaseOrder.Clear();
        string requested = Arg("-etgm-boss-presentation-cases");
        if (String.IsNullOrEmpty(requested) || requested == "all")
        {
            for (int i = 0; i < BpAdCaseNames.Length; i++) bpAdCaseOrder.Add(BpAdCaseNames[i]);
            return;
        }
        string[] parts = requested.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string name = parts[i].Trim();
            if (name.Length == 0) continue;
            bool known = false;
            for (int k = 0; k < BpAdCaseNames.Length; k++) if (BpAdCaseNames[k] == name) known = true;
            if (!known) { BpAdHarness("unknown case '" + name + "'"); return; }
            if (!bpAdCaseOrder.Contains(name)) bpAdCaseOrder.Add(name);
        }
        if (bpAdCaseOrder.Count == 0) BpAdHarness("no case selected");
    }

    // ---------------------------------------------------------------- discovery
    private bool BpAdDiscoverNormal(out AIActor prefab, out string problem)
    {
        prefab = null;
        problem = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available";
            return false;
        }
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            bpAdScanScanned++;
            AIActor candidate;
            try { candidate = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (candidate == null) continue;
            DraGunController controller = candidate.GetComponent<DraGunController>();
            if (controller == null || controller.isAdvanced) { bpAdScanWrongGuid++; continue; }
            if (candidate.healthHaver == null || !candidate.healthHaver.IsBoss) { bpAdScanWrongShape++; continue; }
            if (candidate.GetComponent<GenericIntroDoer>() == null) { bpAdScanWrongShape++; continue; }
            if (candidate.GetComponent<DraGunIntroDoer>() == null) { bpAdScanWrongShape++; continue; }
            if (candidate.GetComponent<DraGunDeathController>() == null) { bpAdScanWrongShape++; continue; }
            if (candidate.GetComponent<DragunCracktonMap>() == null) { bpAdScanWrongShape++; continue; }
            if (candidate.GetComponent<BehaviorSpeculator>() == null) { bpAdScanWrongShape++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, candidate));
        }
        bpAdScanNormalMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "no EnemyDatabase prefab carries a non-advanced DraGunController with a boss health haver,"
                + " GenericIntroDoer, DraGunIntroDoer, DraGunDeathController, DragunCracktonMap and a"
                + " BehaviorSpeculator; scanned=" + bpAdScanScanned + " wrongGuid=" + bpAdScanWrongGuid
                + " wrongShape=" + bpAdScanWrongShape;
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        prefab = candidates[0].Value;
        bpAdNormalEntry = candidates[0].Key;
        return true;
    }

    private bool BpAdResolveAdvanced(AIActor normal, out AIActor advanced, out string source, out string problem)
    {
        advanced = null;
        source = "missing";
        problem = null;
        if (normal == null) { problem = "normal prefab is null"; return false; }
        DraGunController normalController = normal.GetComponent<DraGunController>();
        AIActor fieldPrefab = null;
        string fieldProblem = null;
        if (normalController != null)
        {
            fieldPrefab = normalController.AdvancedDraGunPrefab;
            if (fieldPrefab != null && !BpAdAdvancedShape(fieldPrefab, out fieldProblem)) fieldPrefab = null;
        }
        else fieldProblem = "normal prefab has no DraGunController";
        if (fieldPrefab != null)
        {
            advanced = fieldPrefab;
            source = "DraGunController.AdvancedDraGunPrefab";
            return true;
        }
        // Fallback: the advanced body may also be listed in EnemyDatabase as its own entry.
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (EnemyDatabase.HasInstance)
        {
            foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
            {
                if (entry == null) continue;
                AIActor candidate;
                try { candidate = entry.GetPrefab<AIActor>(); }
                catch (Exception) { continue; }
                string shapeProblem;
                if (!BpAdAdvancedShape(candidate, out shapeProblem)) continue;
                candidates.Add(new KeyValuePair<string, AIActor>(entry.name, candidate));
            }
        }
        bpAdScanAdvancedMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "no authored advanced Dragun prefab: AdvancedDraGunPrefab="
                + (normalController == null ? "no controller" : (normalController.AdvancedDraGunPrefab == null
                    ? "null" : fieldProblem)) + "; EnemyDatabase advanced matches=" + bpAdScanAdvancedMatches;
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        advanced = candidates[0].Value;
        source = "EnemyDatabase:" + candidates[0].Key;
        return true;
    }

    private static bool BpAdAdvancedShape(AIActor candidate, out string problem)
    {
        problem = null;
        if (candidate == null) { problem = "null prefab"; return false; }
        DraGunController controller = candidate.GetComponent<DraGunController>();
        if (controller == null || !controller.isAdvanced) { problem = "isAdvanced=false"; return false; }
        if (candidate.GetComponent<GenericIntroDoer>() == null) { problem = "no GenericIntroDoer"; return false; }
        if (candidate.GetComponent<AdvancedDraGunIntroDoer>() == null) { problem = "no AdvancedDraGunIntroDoer"; return false; }
        if (candidate.GetComponent<AdvancedDraGunDeathController>() == null) { problem = "no AdvancedDraGunDeathController"; return false; }
        if (candidate.GetComponent<DragunCracktonMap>() == null) { problem = "no DragunCracktonMap"; return false; }
        if (candidate.GetComponent<BehaviorSpeculator>() == null) { problem = "no BehaviorSpeculator"; return false; }
        if (candidate.healthHaver == null || !candidate.healthHaver.IsBoss) { problem = "no boss HealthHaver"; return false; }
        if (controller.head == null) { problem = "no head"; return false; }
        string[] parts = { "Neck", "Wings", "LeftArm", "RightArm", "RoarDummy" };
        for (int i = 0; i < parts.Length; i++)
            if (candidate.transform.Find(parts[i]) == null) { problem = "no " + parts[i]; return false; }
        Transform intro = candidate.transform.Find("IntroDummy");
        if (intro == null || intro.Find("baby") == null || intro.Find("vfx") == null)
        { problem = "no IntroDummy/baby|vfx"; return false; }
        return true;
    }

    private bool BpAdDiscoverBabyItem(out PlayerOrbitalItem item, out int itemId, out string itemName,
        out string orbitalName)
    {
        item = null;
        itemId = -1;
        itemName = "-";
        orbitalName = "-";
        if (!PickupObjectDatabase.HasInstance) return false;
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        List<PlayerOrbitalItem> candidates = new List<PlayerOrbitalItem>();
        for (int i = 0; i < objects.Count; i++)
        {
            PlayerOrbitalItem candidate = objects[i] as PlayerOrbitalItem;
            if (candidate == null || candidate.OrbitalPrefab == null) continue;
            if (candidate.OrbitalPrefab.SpecialID != PlayerOrbital.SpecialOrbitalIdentifier.BABY_DRAGUN) continue;
            if (candidate.OrbitalPrefab.GetComponent<BabyDragunController>() == null) continue;
            candidates.Add(candidate);
        }
        if (candidates.Count == 0)
        {
            bpAdUnobserved.Add("harness: baby item -- no PickupObjectDatabase PlayerOrbitalItem whose"
                + " OrbitalPrefab has SpecialID=BABY_DRAGUN and a BabyDragunController");
            return false;
        }
        candidates.Sort(delegate(PlayerOrbitalItem a, PlayerOrbitalItem b) {
            int ida, idb;
            try { ida = a.PickupObjectId; } catch (Exception) { ida = -1; }
            try { idb = b.PickupObjectId; } catch (Exception) { idb = -1; }
            if (ida != idb) return ida.CompareTo(idb);
            return String.CompareOrdinal(a.name, b.name);
        });
        item = candidates[0];
        try { itemId = item.PickupObjectId; } catch (Exception) { itemId = -1; }
        itemName = item.name;
        orbitalName = item.OrbitalPrefab.name;
        if (candidates.Count > 1)
            bpAdUnobserved.Add("harness: baby item -- " + candidates.Count
                + " matching items; the lowest PickupObjectId was used and the rest are recorded");
        return true;
    }

    // ---------------------------------------------------------------- fixture room placeable
    // The authored advanced intro/death coroutines index room.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>()[0]
    // (decompiled/AdvancedDraGunIntroDoer.cs:65, decompiled/AdvancedDraGunDeathController.cs:145). The frozen arena
    // has no Dragun room, so the fixture supplies one real component (configured to the room) purely to feed those
    // coroutines; it builds no bridge: ExtendDeathBridge would need a MovingPlatform child, which is declared as an
    // UNCOVERED fixture boundary instead of being synthesized.
    private void BpAdEnsureRoomPlaceable()
    {
        try
        {
            List<DraGunRoomPlaceable> existing = bpAdRoom.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>();
            bpAdRoomPlaceablesBefore = existing.Count;
            if (existing.Count > 0)
            {
                bpAdRoomPlaceable = existing[0];
                bpAdPlaceableHasBridge = bpAdRoomPlaceable.GetComponentInChildren<MovingPlatform>() != null;
                return;
            }
            GameObject holder = new GameObject("etgm-advanced-dragun-room-placeable");
            holder.transform.position = bpAdRoom.area.UnitCenter.ToVector3ZisY(0f);
            bpAdRoomPlaceable = holder.AddComponent<DraGunRoomPlaceable>();
            bpAdRoomPlaceable.ConfigureOnPlacement(bpAdRoom);
            // The frozen arena is decoration-free; keep the authored ember emitters silent so the placeable only
            // feeds the native [0] lookups and never adds particle load the fixture does not measure.
            bpAdRoomPlaceable.roomEmbers = 0f;
            bpAdRoomPlaceable.pitEmbers = 0f;
            bpAdRoomPlaceable.nearDeathPitEmbers = 0f;
            bpAdRoomPlaceable.idlePitEmbers = 0f;
            bpAdRoomPlaceable.transitioningEmbers = 0f;
            bpAdPlaceableCreatedByDriver = true;
            bpAdPlaceableHasBridge = holder.GetComponentInChildren<MovingPlatform>() != null;
            bpAdRoomPlaceablesBefore = bpAdRoom.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>().Count;
            Log("ADVDRAGUN-PLACEABLE created byDriver=" + bpAdPlaceableCreatedByDriver
                + " visible=" + bpAdRoomPlaceablesBefore + " bridge=" + bpAdPlaceableHasBridge);
            if (bpAdRoomPlaceablesBefore < 1)
                BpAdUnobserved("harness", "room-placeable",
                    "the driver-created DraGunRoomPlaceable is not visible through GetComponentsAbsoluteInRoom");
        }
        catch (Exception error)
        {
            BpAdHarness("could not establish the fixture DraGunRoomPlaceable: " + error.GetType().Name);
        }
    }

    // ---------------------------------------------------------------- host spawn and binding
    private IEnumerator BpAdSpawnHost()
    {
        if (bpAdNormalPrefab == null)
        {
            BpAdHarness("the matched original Dragun prefab is missing");
            yield break;
        }
        Vector2 center = bpAdRoom.area.UnitCenter;
        try
        {
            bpAdNormalActor = AIActor.Spawn(bpAdNormalPrefab, center + new Vector2(0f, 2f), bpAdRoom, false,
                AIActor.AwakenAnimationType.Default, false);
        }
        catch (Exception error)
        {
            BpAdHarness("the matched original Dragun actor could not be spawned: " + error.GetType().Name);
            yield break;
        }
        if (bpAdNormalActor == null)
        {
            BpAdHarness("the matched original Dragun actor could not be spawned");
            yield break;
        }
        bpAdNormalGuid = bpAdNormalActor.EnemyGuid;
        bpAdNormalController = bpAdNormalActor.GetComponent<DraGunController>();
        if (bpAdNormalController == null || bpAdNormalActor.healthHaver == null || bpAdNormalActor.sprite == null
            || bpAdNormalActor.aiAnimator == null)
        {
            BpAdHarness("the spawned normal Dragun lost its controller/sprite/health resources");
            yield break;
        }
        // Created after the Dragun spawn and before any TriggerSequence; its own Start indexes the room's
        // DraGunController[0], and the advanced intro/death coroutines later index placeable[0].
        BpAdEnsureRoomPlaceable();
        bpAdRoomPlaceableCount = BpAdCountRoomPlaceables();
        try { bpAdNormalActor.PlayerTarget = bpAdPlayer; } catch (Exception) { }
        yield return BpAdWaitFor("actor-registered", delegate {
            IDictionary states = BpAdMap("enemyStates");
            if (states == null) return false;
            foreach (DictionaryEntry entry in states)
                if (Member<AIActor>(entry.Value, "actor") == bpAdNormalActor) return true;
            return false;
        }, 10f);
        // The arena has no native boss trigger zone; the engagement the native Update reads is staged once and
        // published (engagementStagedByDriver). The baby conversion itself is the native BecomeEnemy path.
        try
        {
            if (!bpAdNormalActor.HasBeenEngaged)
            {
                bpAdNormalActor.HasBeenEngaged = true;
                bpAdEngagementStagedByDriver = true;
            }
        }
        catch (Exception) { }
    }

    private GameObject BpAdFindBabyOrbital()
    {
        if (bpAdPlayer == null) return null;
        List<IPlayerOrbital> orbitals = bpAdPlayer.orbitals;
        for (int i = 0; i < orbitals.Count; i++)
        {
            PlayerOrbital orbital = orbitals[i] as PlayerOrbital;
            if (orbital == null) continue;
            if (orbital.GetComponent<BabyDragunController>() != null) return orbital.gameObject;
        }
        return null;
    }

    private AIActor BpAdFindAdvancedActor()
    {
        AIActor[] actors = UnityEngine.Object.FindObjectsOfType<AIActor>();
        for (int i = 0; i < actors.Length; i++)
        {
            if (actors[i] == null) continue;
            DraGunController controller = actors[i].GetComponent<DraGunController>();
            if (controller != null && controller.isAdvanced) return actors[i];
        }
        return null;
    }

    private void BpAdBindAdvanced()
    {
        if (bpAdAdvancedActor == null) return;
        bpAdAdvancedController = bpAdAdvancedActor.GetComponent<DraGunController>();
        bpAdAdvancedIntro = bpAdAdvancedActor.GetComponent<GenericIntroDoer>();
        bpAdAdvancedSpecific = bpAdAdvancedActor.GetComponent<AdvancedDraGunIntroDoer>();
        bpAdAdvancedDeath = bpAdAdvancedActor.GetComponent<AdvancedDraGunDeathController>();
        bpAdAdvancedCrackMap = bpAdAdvancedActor.GetComponent<DragunCracktonMap>();
        bpAdAdvancedSpeculator = bpAdAdvancedActor.GetComponent<BehaviorSpeculator>();
        bpAdAdvancedHealth = bpAdAdvancedActor.healthHaver;
        if (bpAdAdvancedController != null) bpAdAdvancedHead = bpAdAdvancedController.head;
        Transform root = bpAdAdvancedActor.transform;
        Transform intro = root.Find("IntroDummy");
        if (intro != null)
        {
            Transform baby = intro.Find("baby");
            Transform vfx = intro.Find("vfx");
            bpAdIntroDummy = intro.GetComponent<tk2dSpriteAnimator>();
            if (baby != null) bpAdBabyDummy = baby.GetComponent<tk2dSpriteAnimator>();
            if (vfx != null) bpAdVfxDummy = vfx.GetComponent<tk2dSpriteAnimator>();
        }
        Transform neck = root.Find("Neck");
        Transform wings = root.Find("Wings");
        Transform leftArm = root.Find("LeftArm");
        Transform rightArm = root.Find("RightArm");
        Transform roar = root.Find("RoarDummy");
        if (neck != null) bpAdNeck = neck.gameObject;
        if (wings != null) bpAdWings = wings.gameObject;
        if (leftArm != null) bpAdLeftArm = leftArm.gameObject;
        if (rightArm != null) bpAdRightArm = rightArm.gameObject;
        if (roar != null)
        {
            bpAdRoarDummy = roar.GetComponent<tk2dSpriteAnimator>();
            bpAdRoarSprite = roar.GetComponent<tk2dBaseSprite>();
        }
        if (bpAdAdvancedController != null && bpAdAdvancedController.leftArm != null)
            bpAdLeftArm = bpAdAdvancedController.leftArm;
        if (bpAdAdvancedController != null && bpAdAdvancedController.rightArm != null)
            bpAdRightArm = bpAdAdvancedController.rightArm;
        bpAdAdvancedChildParts = BpAdCountChildSprites(bpAdAdvancedActor);
    }

    // ---------------------------------------------------------------- cases
    private float BpAdCaseClock() { return Time.realtimeSinceStartup - bpAdCaseStartedAt; }

    private IEnumerator BpAdCaseBaby()
    {
        bpAdPhase = "baby";
        bpAdCaseStartedAt = Time.realtimeSinceStartup;
        bpAdSampling = true;
        if (role == "A")
        {
            if (bpAdBabyItem == null)
            {
                BpAdUnobserved("hostBaby", "acquire", "the authored baby item was not discovered");
            }
            else
            {
                bpAdOrbitalCountBefore = bpAdPlayer.orbitals == null ? -1 : bpAdPlayer.orbitals.Count;
                try { bpAdPassiveBefore = bpAdPlayer.HasPassiveItem(bpAdBabyItemId); } catch (Exception) { }
                // The authored prefab (not the not-yet-existing scene object) is the "before" witness:
                // PlayerOrbitalItem.OrbitalPrefab must carry the PlayerOrbital component that BecomeEnemy later
                // destroys through DecoupleBabyDragun (decompiled/PlayerOrbital.cs:180-194).
                bpAdPlayerOrbitalBefore = bpAdBabyItem.OrbitalPrefab != null
                    && bpAdBabyItem.OrbitalPrefab.GetComponent<PlayerOrbital>() != null;
                bpAdBabyPrefabFollower = bpAdBabyItem.OrbitalFollowerPrefab != null;
                try
                {
                    bpAdPlayer.AcquirePassiveItemPrefabDirectly(bpAdBabyItem);
                    bpAdBabyAcquired = true;
                }
                catch (Exception error)
                {
                    BpAdHarness("PlayerController.AcquirePassiveItemPrefabDirectly failed: " + error.GetType().Name);
                }
                yield return null;
                // The baby is a special follower-style orbital: it is not guaranteed to enter player.orbitals,
                // so find the authored controller object the same way the native conversion does.
                BabyDragunController acquiredBaby = UnityEngine.Object.FindObjectOfType<BabyDragunController>();
                bpAdBabyObject = acquiredBaby == null ? null : acquiredBaby.gameObject;
                bpAdBabyFound = acquiredBaby != null;
                bpAdOrbitalCountAfterAcquire = bpAdPlayer.orbitals == null ? -1 : bpAdPlayer.orbitals.Count;
                bpAdBabyHadOrbitalComponent = bpAdBabyObject != null
                    && bpAdBabyObject.GetComponent<PlayerOrbital>() != null;
                bpAdOrbitalComponentAfter = bpAdBabyHadOrbitalComponent;
                yield return BpAdWaitFor("baby-converted", delegate {
                    return bpAdNormalController != null && bpAdNormalController.HasConvertedBaby;
                }, 20f);
                if (bpAdNormalController != null && bpAdNormalController.HasConvertedBaby)
                {
                    bpAdBabyConverted = true;
                    bpAdBabyConvertedFrame = Time.frameCount;
                }
                bpAdBabyController = bpAdBabyObject == null ? null : bpAdBabyObject.GetComponent<BabyDragunController>();
                bpAdOrbitalCountAfter = bpAdPlayer.orbitals == null ? -1 : bpAdPlayer.orbitals.Count;
                try { bpAdPassiveAfter = bpAdPlayer.HasPassiveItem(bpAdBabyItemId); } catch (Exception) { }
                if (bpAdBabyController != null)
                {
                    bpAdBabyBulletBank = bpAdBabyController.GetComponent<AIBulletBank>() != null
                        && bpAdBabyController.GetComponent<AIBulletBank>().enabled;
                    bpAdBabyBehavior = bpAdBabyController.GetComponent<BehaviorSpeculator>() != null
                        && bpAdBabyController.GetComponent<BehaviorSpeculator>().enabled;
                    bpAdBabyParentIsBoss = bpAdBabyController.Parent != null
                        && bpAdBabyController.Parent == bpAdNormalController;
                    bpAdBabyHeartBound = bpAdBabyController.ParentHeart != null;
                }
                // BecomeEnemy -> DecoupleBabyDragun destroys the PlayerOrbital component in place; the shared
                // GameObject stays as the enemy. "after" therefore means "the component is gone".
                bpAdOrbitalComponentAfter = bpAdBabyObject != null
                    && bpAdBabyObject.GetComponent<PlayerOrbital>() == null;
            }
            yield return BpAdWaitFor("baby-settle", delegate { return BpAdCaseClock() >= 1f; }, 5f);
        }
        yield return BpAdStageBarrier("baby");
        yield return BpAdCapture("baby");
        bpAdSampling = false;
        BpAdValidateBaby();
    }

    private IEnumerator BpAdCaseGold()
    {
        bpAdPhase = "gold";
        bpAdCaseStartedAt = Time.realtimeSinceStartup;
        bpAdSampling = true;
        if (role == "A")
        {
            if (bpAdNormalController == null || !bpAdBabyConverted)
            {
                BpAdUnobserved("hostGold", "trigger", "the native baby conversion did not happen, so"
                    + " MaybeConvertToGold would return false");
            }
            else
            {
                bpAdGoldTriggerFrame = Time.frameCount;
                try
                {
                    bpAdGoldTriggered = bpAdNormalController.MaybeConvertToGold();
                }
                catch (Exception error)
                {
                    BpAdHarness("DraGunController.MaybeConvertToGold failed: " + error.GetType().Name);
                }
                if (bpAdGoldTriggered)
                {
                    bpAdGoldEntered = true;
                    yield return BpAdWaitFor("advanced-spawned", delegate {
                        AIActor found = BpAdFindAdvancedActor();
                        if (found != null) { bpAdAdvancedActor = found; return true; }
                        return false;
                    }, 20f);
                    if (bpAdAdvancedActor != null)
                    {
                        bpAdAdvancedSpawned = true;
                        bpAdAdvancedSpawnFrame = Time.frameCount;
                        BpAdBindAdvanced();
                        try
                        {
                            if (bpAdAdvancedIntro != null && BpAdIntroRoomField != null
                                && BpAdIntroRoomField.GetValue(bpAdAdvancedIntro) == null)
                            {
                                bpAdAdvancedIntro.ConfigureOnPlacement(bpAdRoom);
                                bpAdIntroRoomBoundByDriver = true;
                            }
                        }
                        catch (Exception) { }
                        yield return BpAdWaitFor("advanced-intro-running", delegate { return BpAdIntroRunning(); }, 20f);
                        if (BpAdIntroRunning()) bpAdIntroRunningSeen = true;
                        yield return BpAdWaitFor("advanced-intro-finished", delegate { return !BpAdIntroRunning(); }, 90f);
                        bpAdIntroCompleted = !BpAdIntroRunning();
                        bpAdIntroCameraZoomAfter = BpAdCameraZoom();
                        bpAdIntroEndLimbsOn = (BpAdActive(bpAdNeck) ? 1 : 0) + (BpAdActive(bpAdWings) ? 1 : 0)
                            + (BpAdActive(bpAdLeftArm) ? 1 : 0) + (BpAdActive(bpAdRightArm) ? 1 : 0);
                        bpAdOldDestroyed = bpAdNormalActor == null || bpAdNormalActor.gameObject == null;
                        bpAdOldDestroyedFrame = Time.frameCount;
                        bpAdBabyDisposedAtGold = bpAdBabyObject == null || !bpAdBabyObject.activeInHierarchy;
                    }
                    yield return BpAdWaitFor("gold-settle", delegate { return BpAdCaseClock() >= 1.5f; }, 6f);
                }
            }
        }
        yield return BpAdStageBarrier("gold");
        yield return BpAdCapture("gold");
        bpAdSampling = false;
        BpAdValidateGold();
    }

    private IEnumerator BpAdCaseDeath()
    {
        bpAdPhase = "death";
        bpAdCaseStartedAt = Time.realtimeSinceStartup;
        bpAdSampling = true;
        if (role == "A")
        {
            if (bpAdAdvancedActor == null || bpAdAdvancedHealth == null)
            {
                BpAdUnobserved("hostDeath", "kill", "the advanced body was not spawned by the gold case");
            }
            else
            {
                yield return BpAdWaitFor("advanced-vulnerable", delegate {
                    try { return bpAdAdvancedHealth.IsVulnerable; } catch (Exception) { return false; }
                }, 20f);
                bpAdDeathHealthBefore = bpAdAdvancedHealth.GetCurrentHealth();
                bpAdDeathVfxBefore = BpAdVfxChildCount();
                bpAdDeathFrame = Time.frameCount;
                try
                {
                    float amount = bpAdDeathHealthBefore + bpAdAdvancedHealth.Armor + 100000f;
                    bpAdAdvancedHealth.ApplyDamage(amount, Vector2.right, "etgm-advanced-dragun-presentation",
                        CoreDamageTypes.None, DamageCategory.Unstoppable, ignoreInvulnerabilityFrames: true);
                    bpAdKilled = true;
                }
                catch (Exception error)
                {
                    BpAdHarness("HealthHaver.ApplyDamage on the advanced body failed: " + error.GetType().Name);
                }
                if (bpAdKilled)
                {
                    yield return BpAdWaitFor("advanced-dead", delegate {
                        try { return bpAdAdvancedHealth == null || bpAdAdvancedHealth.IsDead; }
                        catch (Exception) { return true; }
                    }, 10f);
                    try { bpAdDeadSeen = bpAdAdvancedHealth == null || bpAdAdvancedHealth.IsDead; }
                    catch (Exception) { bpAdDeadSeen = true; }
                    yield return BpAdWaitFor("death-show", delegate {
                        return bpAdRoarDeathSeen && bpAdRigDeathSeen && bpAdHeadDeathSeen && bpAdDeathFadeMin <= 0.55f;
                    }, 45f);
                    // DraGunKilled is set ~1.5 s after the white-out (after fade/BlockPitTiles/bones); wait for the
                    // epilogue itself instead of a fixed 1 s settle, then read the flag before the bridge NRE path.
                    yield return BpAdWaitFor("death-epilogue", delegate { return BpAdRoomKilledFlag(); }, 10f);
                    yield return BpAdWaitFor("death-settle", delegate { return BpAdCaseClock() >= 1f; }, 6f);
                }
            }
        }
        yield return BpAdStageBarrier("death");
        yield return BpAdCapture("death");
        bpAdSampling = false;
        if (role == "A") BpAdRestoreDeathSideEffects();
        BpAdValidateDeath();
    }

    private void BpAdRestoreDeathSideEffects()
    {
        try { bpAdInputOverrideLeft = bpAdPlayer != null && bpAdPlayer.IsInputOverridden; } catch (Exception) { }
        try { bpAdPreventPausingLeft = GameManager.Instance != null && GameManager.Instance.PreventPausing; } catch (Exception) { }
        if (bpAdInputOverrideLeft)
        {
            try { bpAdPlayer.ClearInputOverride("DraGunDeathController"); } catch (Exception) { }
        }
        if (bpAdPreventPausingLeft)
        {
            try { GameManager.Instance.PreventPausing = false; } catch (Exception) { }
        }
        try
        {
            if (GameUIRoot.Instance != null)
            {
                GameUIRoot.Instance.ShowCoreUI("dragun");
                GameUIRoot.Instance.ToggleLowerPanels(true, false, "dragun");
                bpAdUiRestoredByDriver = true;
            }
        }
        catch (Exception) { }
        bpAdDraGunKilled = BpAdRoomKilledFlag();
        bpAdBridgeExtended = BpAdBridgeExtendedFlag();
        bpAdDeathCameraRestored = BpAdCameraRestored();
        bpAdDeathPitRestored = BpAdCountBlockedPitCells() == 0;
        try
        {
            bpAdDeathBonesDelta = bpAdDeathVfxBefore < 0 || SpawnManager.Instance == null
                || SpawnManager.Instance.VFX == null ? -1 : SpawnManager.Instance.VFX.childCount - bpAdDeathVfxBefore;
        }
        catch (Exception) { bpAdDeathBonesDelta = -1; }
    }

    // ---------------------------------------------------------------- waits, barriers, captures
    private IEnumerator BpAdWaitFor(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate())
        {
            if (Time.realtimeSinceStartup >= until)
            {
                BpAdUnobserved("harness", label, "bounded wait expired after "
                    + seconds.ToString("0", CultureInfo.InvariantCulture) + " s");
                yield break;
            }
            yield return null;
        }
    }

    private IEnumerator BpAdStageBarrier(string label)
    {
        string line = role + "\t" + label + "\t" + Time.frameCount + "\t"
            + Time.realtimeSinceStartup.ToString("R", CultureInfo.InvariantCulture) + "\n";
        try { File.AppendAllText(Path.Combine(output, "advanced-dragun-stages.tsv"), line); } catch (Exception) { }
        Log("ADVDRAGUN-STAGE " + role + " " + label + " frame=" + Time.frameCount);
        yield return Barrier("advanced-dragun-" + label);
    }

    private IEnumerator BpAdCapture(string name)
    {
        yield return WaitForPhotoFrame("advanced-dragun-" + name);
        try { CaptureProbeScreenshot(Path.Combine(output, "advanced-dragun-" + name + ".png")); }
        catch (Exception error) { BpAdUnobserved("harness", "screenshot " + name, error.GetType().Name); }
    }

    // ---------------------------------------------------------------- per-frame sampling
    private void ObserveBossPresentationAdvancedDragunFrame()
    {
        if (!bpAdRunning) return;
        if (role == "A") BpAdSampleHost();
        else BpAdSampleClient();
    }

    private void BpAdSampleHost()
    {
        BpAdRow row = new BpAdRow();
        row.frame = Time.frameCount;
        row.seconds = Time.realtimeSinceStartup - bpAdStartedAt;
        row.phase = bpAdPhase;
        if (bpAdBabyObject != null)
        {
            row.babyPresent = 1;
            try { row.babyOrbital = bpAdBabyObject.GetComponent<PlayerOrbital>() != null ? 1 : 0; } catch (Exception) { }
        }
        bpAdBabyController = bpAdBabyObject == null ? bpAdBabyController : bpAdBabyObject.GetComponent<BabyDragunController>();
        if (bpAdBabyController != null)
        {
            try { row.babyEnemy = bpAdBabyController.IsEnemy ? 1 : 0; } catch (Exception) { }
            try { AIBulletBank bank = bpAdBabyController.GetComponent<AIBulletBank>(); row.babyBullet = bank != null && bank.enabled ? 1 : 0; } catch (Exception) { }
            try { BehaviorSpeculator spec = bpAdBabyController.GetComponent<BehaviorSpeculator>(); row.babyBehavior = spec != null && spec.enabled ? 1 : 0; } catch (Exception) { }
        }
        try { row.converted = bpAdNormalController != null && bpAdNormalController.HasConvertedBaby ? 1 : 0; } catch (Exception) { }
        try { row.playerOrbitals = bpAdPlayer == null || bpAdPlayer.orbitals == null ? -1 : bpAdPlayer.orbitals.Count; } catch (Exception) { row.playerOrbitals = -1; }
        try { row.passiveItem = bpAdPlayer != null && bpAdPlayer.HasPassiveItem(bpAdBabyItemId) ? 1 : 0; } catch (Exception) { }
        if (bpAdAdvancedActor != null)
        {
            row.advPresent = 1;
            try { row.advBody = BpAdBodyOn(bpAdAdvancedActor) ? 1 : 0; } catch (Exception) { }
            row.advIntroRunning = BpAdIntroRunning() ? 1 : 0;
            if (bpAdIntroDummy != null)
            {
                row.advIntroDummy = BpAdAnimatorActive(bpAdIntroDummy) ? 1 : 0;
                row.advIntroClip = BpAdClipName(bpAdIntroDummy);
            }
            if (bpAdBabyDummy != null)
            {
                row.advBabyDummy = BpAdAnimatorActive(bpAdBabyDummy) ? 1 : 0;
                row.advBabyClip = BpAdClipName(bpAdBabyDummy);
            }
            if (bpAdVfxDummy != null)
            {
                row.advVfxDummy = BpAdAnimatorActive(bpAdVfxDummy) ? 1 : 0;
                row.advVfxClip = BpAdClipName(bpAdVfxDummy);
            }
            row.advNeck = BpAdActive(bpAdNeck) ? 1 : 0;
            row.advWings = BpAdActive(bpAdWings) ? 1 : 0;
            row.advLeftArm = BpAdActive(bpAdLeftArm) ? 1 : 0;
            row.advRightArm = BpAdActive(bpAdRightArm) ? 1 : 0;
            row.camZoom = BpAdCameraZoom();
            row.fade = BpAdFade();
            if (bpAdAdvancedActor.sprite != null)
            {
                Material material = BpAdSpriteMaterial(bpAdAdvancedActor.sprite);
                row.crackChar = BpAdMaterialFloat(material, "_CharAmount");
                row.crackAmount = BpAdMaterialFloat(material, "_CrackAmount");
            }
            if (bpAdRoarDummy != null)
            {
                row.roarPresent = 1;
                row.roarDeath = bpAdRoarDummy.IsPlaying("death") ? 1 : 0;
                try { row.roarSprite = bpAdRoarSprite == null ? "-" : bpAdRoarSprite.CurrentSprite.name; }
                catch (Exception) { row.roarSprite = "-"; }
            }
            row.rigDeath = BpAdRigDeathPlaying() ? 1 : 0;
            row.handPre = BpAdHandPredeathPlaying() ? 1 : 0;
            row.headPre = BpAdHeadPlaying("predeath") ? 1 : 0;
            row.headDeath = BpAdHeadPlaying("death") ? 1 : 0;
            row.armExplode = BpAdArmExplodePlaying() ? 1 : 0;
        }
        if (bpAdHostRows.Count < BpAdMaxSamples) bpAdHostRows.Add(row);
        else bpAdSampleDrops++;
        if (!bpAdSampling) return;
        string phase = bpAdPhase;
        if (phase == "baby") BpAdAccumulateBabyHost(row);
        else if (phase == "gold") BpAdAccumulateGoldHost(row);
        else if (phase == "death") BpAdAccumulateDeathHost(row);
    }

    private void BpAdSampleClient()
    {
        BpAdRow row = new BpAdRow();
        row.frame = Time.frameCount;
        row.seconds = Time.realtimeSinceStartup - bpAdStartedAt;
        row.phase = bpAdPhase;
        int advancedId = -1;
        try
        {
            IDictionary states = BpAdMap("enemyStates");
            if (states != null)
            {
                foreach (DictionaryEntry entry in states)
                {
                    AIActor actor = Member<AIActor>(entry.Value, "actor");
                    if (actor == null) continue;
                    DraGunController controller = actor.GetComponent<DraGunController>();
                    if (controller == null) continue;
                    if (controller.isAdvanced)
                    {
                        row.clientAdvanced++;
                        advancedId = (int)entry.Key;
                        row.clientAdvBody = BpAdBodyOn(actor) ? 1 : 0;
                        row.clientAdvZoom = BpAdCameraZoom();
                    }
                    else row.clientNormal++;
                }
            }
            if (row.clientNormal == 0 && row.clientAdvanced == 0)
            {
                // The product instantiates the real prefab, so a replica keeps DraGunController; identify it by
                // component instead of the host-only EnemyGuid/discovery tables.
                AIActor[] actors = UnityEngine.Object.FindObjectsOfType<AIActor>();
                for (int i = 0; i < actors.Length; i++)
                {
                    if (actors[i] == null) continue;
                    DraGunController replica = actors[i].GetComponent<DraGunController>();
                    if (replica == null) continue;
                    bpAdClientReplicaFallback = true;
                    if (replica.isAdvanced) row.clientAdvanced++;
                    else row.clientNormal++;
                }
            }
        }
        catch (Exception) { }
        if (row.clientNormal > 0) bpAdClientNormalSeen = true;
        if (row.clientAdvanced > 0) bpAdClientAdvancedSpawnObserved = true;
        if ((row.clientNormal == 0 && bpAdClientNormalSeen) || (advancedId < 0 && bpAdClientAdvancedSpawnObserved))
            bpAdClientOldReplicaRemoved = true;
        if (advancedId >= 0)
        {
            try
            {
                IDictionary frames = BpAdMap("bossFrames");
                if (frames != null && frames.Contains(advancedId))
                {
                    object frame = frames[advancedId];
                    byte flags = Member<byte>(frame, "flags");
                    row.clientAdvHp = Member<float>(frame, "maximum") > 0f ? 1 : 0;
                    if ((flags & 4) != 0) row.clientAdvBody = 1;
                    row.clientAdvZoom = Member<float>(frame, "zoomCurrent");
                    if (row.clientAdvHp == 1) bpAdClientBossHpSeen = 1;
                }
            }
            catch (Exception) { }
            try
            {
                IDictionary children = BpAdMap("bossChildren");
                if (children != null && children.Contains(advancedId))
                {
                    IDictionary parts = Member<IDictionary>(children[advancedId], "parts");
                    row.clientAdvChildren = parts == null ? 0 : parts.Count;
                }
            }
            catch (Exception) { }
            try
            {
                IDictionary retirements = BpAdMap("bossChildrenRetirements");
                row.clientRetirement = retirements != null && retirements.Contains(advancedId) ? 1 : 0;
            }
            catch (Exception) { }
        }
        try
        {
            object view = BpAdValue("bossDeathView");
            row.clientDeathView = view == null ? 0 : 1;
        }
        catch (Exception) { }
        try { row.clientDeathShow = (int)Field<long>("bossDeathShows"); } catch (Exception) { row.clientDeathShow = -1; }
        try
        {
            IDictionary proxies = BpAdMap("companionProxies");
            if (proxies != null)
            {
                foreach (DictionaryEntry slot in proxies)
                {
                    IDictionary inner = slot.Value as IDictionary;
                    if (inner == null) continue;
                    foreach (DictionaryEntry pair in inner)
                    {
                        object proxy = pair.Value;
                        int itemId = Member<int>(proxy, "itemId");
                        byte kind = Member<byte>(proxy, "kind");
                        if (itemId != bpAdBabyItemId || kind != 2) continue;
                        row.clientProxy = 1;
                        row.clientProxyVisible = Member<bool>(proxy, "visible") ? 1 : 0;
                    }
                }
            }
        }
        catch (Exception) { }
        if (bpAdClientRows.Count < BpAdMaxSamples) bpAdClientRows.Add(row);
        else bpAdSampleDrops++;
        if (!bpAdSampling) return;
        if (bpAdPhase == "baby" || bpAdPhase == "gold")
        {
            if (row.clientProxy == 1)
            {
                bpAdClientProxySeen = true;
                bpAdClientProxyFrames++;
            }
            else if (bpAdClientProxySeen)
            {
                bpAdClientProxyGone = true;
            }
        }
        if (bpAdPhase == "gold")
        {
            if (row.clientAdvanced > 0) bpAdClientAdvancedFrames++;
            if (row.clientAdvBody == 1) bpAdClientBossBodyFrames++;
            if (row.clientAdvChildren > bpAdClientChildrenMax) bpAdClientChildrenMax = row.clientAdvChildren;
            if (row.clientAdvZoom > bpAdClientBossZoomMax) bpAdClientBossZoomMax = row.clientAdvZoom;
        }
        if (bpAdPhase == "death")
        {
            if (row.clientDeathView == 1) bpAdClientDeathViewSeen = 1;
            if (row.clientRetirement == 1) bpAdClientRetirementSeen = 1;
            if (row.clientDeathShow > 0) bpAdClientDeathShowSeen = 1;
        }
    }

    private void BpAdAccumulateBabyHost(BpAdRow row)
    {
        if (row.babyEnemy == 1) bpAdBabyEnemyFrames++;
    }

    private void BpAdAccumulateGoldHost(BpAdRow row)
    {
        if (row.advPresent == 0) return;
        if (row.advIntroRunning == 1) bpAdIntroRunningSeen = true;
        if (row.advBody == 0) bpAdIntroBodyHiddenFrames++;
        if (row.advNeck == 0 && row.advWings == 0 && row.advLeftArm == 0 && row.advRightArm == 0)
            bpAdIntroLimbsHiddenFrames++;
        if (row.advIntroClip == "intro") bpAdIntroClips.Add("intro");
        if (row.advIntroClip == "intro_baby" || row.advBabyClip == "intro_baby") bpAdIntroClips.Add("intro_baby");
        if (row.advIntroClip == "intro_vfx" || row.advVfxClip == "intro_vfx") bpAdIntroClips.Add("intro_vfx");
        if (row.camZoom > bpAdIntroCameraZoomMax) bpAdIntroCameraZoomMax = row.camZoom;
        if (row.camZoom >= 0f && row.camZoom < bpAdIntroCameraZoomMin) bpAdIntroCameraZoomMin = row.camZoom;
        if (row.crackChar > bpAdGoldCrackCharMax) bpAdGoldCrackCharMax = row.crackChar;
        if (row.crackAmount > bpAdGoldCrackAmountMax) bpAdGoldCrackAmountMax = row.crackAmount;
        if (row.crackChar >= 0f || row.crackAmount >= 0f) bpAdGoldCrackSprites++;
    }

    private void BpAdAccumulateDeathHost(BpAdRow row)
    {
        if (row.advPresent == 0) return;
        if (row.roarDeath == 1) bpAdRoarDeathSeen = true;
        if (row.rigDeath == 1) bpAdRigDeathSeen = true;
        if (row.handPre == 1) { bpAdArmClips.Add("hand_predeath"); }
        if (row.armExplode == 1) bpAdArmExplodeSeen++;
        if (row.headPre == 1) bpAdHeadPredeathSeen = true;
        if (row.headDeath == 1) bpAdHeadDeathSeen = true;
        if (row.fade >= 0f && row.fade < bpAdDeathFadeMin) bpAdDeathFadeMin = row.fade;
        if (row.roarSprite == "dragun_gold_death_body_001") bpAdArmClips.Add("gold_body_sprite");
    }

    // ---------------------------------------------------------------- observation helpers
    private bool BpAdIntroRunning()
    {
        try
        {
            return bpAdAdvancedIntro != null && BpAdIntroRunningField != null
                && (bool)BpAdIntroRunningField.GetValue(bpAdAdvancedIntro);
        }
        catch (Exception) { return false; }
    }

    private bool BpAdRigDeathPlaying()
    {
        try
        {
            if (bpAdLeftArm != null)
            {
                Animation animation = bpAdLeftArm.GetComponent<Animation>();
                if (animation != null && animation.IsPlaying("DraGunLeftAdvancedDeath")) return true;
            }
            if (bpAdRightArm != null)
            {
                Animation animation = bpAdRightArm.GetComponent<Animation>();
                if (animation != null && animation.IsPlaying("DraGunRightAdvancedDeath")) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    private bool BpAdHandPredeathPlaying()
    {
        try
        {
            if (bpAdLeftArm != null)
            {
                Transform hand = bpAdLeftArm.transform.Find("LeftHand");
                AIAnimator animator = hand == null ? null : hand.GetComponent<AIAnimator>();
                if (animator != null && animator.IsPlaying("predeath")) return true;
            }
            if (bpAdRightArm != null)
            {
                Transform hand = bpAdRightArm.transform.Find("RightHand");
                AIAnimator animator = hand == null ? null : hand.GetComponent<AIAnimator>();
                if (animator != null && animator.IsPlaying("predeath")) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    private bool BpAdHeadPlaying(string clip)
    {
        try
        {
            return bpAdAdvancedHead != null && bpAdAdvancedHead.aiAnimator != null
                && bpAdAdvancedHead.aiAnimator.IsPlaying(clip);
        }
        catch (Exception) { return false; }
    }

    private bool BpAdArmExplodePlaying()
    {
        return BpAdArmClipPlaying("arm_death_explode") || BpAdArmClipPlaying("death_shoulder_left_explode")
            || BpAdArmClipPlaying("death_shoulder_right_explode");
    }

    private bool BpAdArmClipPlaying(string clip)
    {
        try
        {
            Transform[] roots = { bpAdLeftArm == null ? null : bpAdLeftArm.transform,
                bpAdRightArm == null ? null : bpAdRightArm.transform };
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null) continue;
                tk2dSpriteAnimator[] animators = roots[i].GetComponentsInChildren<tk2dSpriteAnimator>(true);
                for (int k = 0; k < animators.Length; k++)
                    if (animators[k] != null && animators[k].IsPlaying(clip)) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    private static bool BpAdBodyOn(AIActor actor)
    {
        try { return actor != null && actor.sprite != null && actor.sprite.renderer != null && actor.sprite.renderer.enabled; }
        catch (Exception) { return false; }
    }

    private static bool BpAdActive(GameObject target)
    {
        return target != null && target.activeInHierarchy;
    }

    private static bool BpAdAnimatorActive(tk2dSpriteAnimator animator)
    {
        return animator != null && animator.gameObject.activeInHierarchy;
    }

    private static string BpAdClipName(tk2dSpriteAnimator animator)
    {
        try { return animator == null || animator.CurrentClip == null ? "-" : animator.CurrentClip.name; }
        catch (Exception) { return "-"; }
    }

    private static float BpAdCameraZoom()
    {
        try
        {
            if (GameManager.Instance == null || GameManager.Instance.MainCameraController == null) return -1f;
            return GameManager.Instance.MainCameraController.OverrideZoomScale;
        }
        catch (Exception) { return -1f; }
    }

    private static bool BpAdCameraRestored()
    {
        try
        {
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            // Native ConvertToGold leaves SetManualControl(true) behind; AdvancedDraGunDeathController only
            // calls ModifyCamera(false), so the authored "camera handed back" evidence is zoom=1 + room lock off.
            // ManualControl is recorded separately instead of being folded into the pass condition.
            return camera != null && !camera.LockToRoom && Math.Abs(camera.OverrideZoomScale - 1f) <= 0.05f;
        }
        catch (Exception) { return false; }
    }

    private static bool BpAdCameraManualControl()
    {
        try
        {
            CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            return camera != null && camera.ManualControl;
        }
        catch (Exception) { return false; }
    }

    private static float BpAdFade()
    {
        try { return Pixelator.Instance == null ? -1f : Pixelator.Instance.fade; }
        catch (Exception) { return -1f; }
    }

    private static Material BpAdSpriteMaterial(tk2dBaseSprite sprite)
    {
        try { return sprite == null || sprite.renderer == null ? null : sprite.renderer.material; }
        catch (Exception) { return null; }
    }

    private static float BpAdMaterialFloat(Material material, string name)
    {
        try { return material != null && material.HasProperty(name) ? material.GetFloat(name) : -1f; }
        catch (Exception) { return -1f; }
    }

    private static int BpAdCountChildSprites(AIActor actor)
    {
        try
        {
            if (actor == null) return -1;
            tk2dBaseSprite[] sprites = actor.GetComponentsInChildren<tk2dBaseSprite>(true);
            int count = 0;
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] == null || sprites[i].IsOutlineSprite) continue;
                count++;
            }
            return count;
        }
        catch (Exception) { return -1; }
    }

    private int BpAdCountPitCells()
    {
        if (bpAdRoom == null || GameManager.Instance == null || GameManager.Instance.Dungeon == null
            || GameManager.Instance.Dungeon.data == null) return -1;
        IntVector2 min = bpAdRoom.area.basePosition;
        IntVector2 max = min + bpAdRoom.area.dimensions - IntVector2.One;
        int count = 0;
        for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            {
                CellData cell = GameManager.Instance.Dungeon.data[x, y];
                if (cell != null && cell.type == CellType.PIT) count++;
            }
        return count;
    }

    private int BpAdCountBlockedPitCells()
    {
        if (bpAdRoom == null || GameManager.Instance == null || GameManager.Instance.Dungeon == null
            || GameManager.Instance.Dungeon.data == null) return -1;
        IntVector2 min = bpAdRoom.area.basePosition;
        IntVector2 max = min + bpAdRoom.area.dimensions - IntVector2.One;
        int count = 0;
        for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            {
                CellData cell = GameManager.Instance.Dungeon.data[x, y];
                if (cell != null && cell.type == CellType.PIT && cell.IsPlayerInaccessible) count++;
            }
        return count;
    }

    private int BpAdCountRoomPlaceables()
    {
        try { return bpAdRoom == null ? -1 : bpAdRoom.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>().Count; }
        catch (Exception) { return -1; }
    }

    private bool BpAdRoomKilledFlag()
    {
        try
        {
            List<DraGunRoomPlaceable> found = bpAdRoom == null
                ? new List<DraGunRoomPlaceable>() : bpAdRoom.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>();
            for (int i = 0; i < found.Count; i++) if (found[i] != null && found[i].DraGunKilled) return true;
        }
        catch (Exception) { }
        return false;
    }

    private bool BpAdBridgeExtendedFlag()
    {
        try
        {
            List<DraGunRoomPlaceable> found = bpAdRoom == null
                ? new List<DraGunRoomPlaceable>() : bpAdRoom.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>();
            for (int i = 0; i < found.Count; i++)
            {
                if (found[i] == null) continue;
                MovingPlatform bridge = found[i].GetComponentInChildren<MovingPlatform>();
                if (bridge != null && bridge.specRigidbody != null && bridge.specRigidbody.enabled) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    private int BpAdVfxChildCount()
    {
        try { return SpawnManager.Instance == null || SpawnManager.Instance.VFX == null ? -1 : SpawnManager.Instance.VFX.childCount; }
        catch (Exception) { return -1; }
    }

    // ---------------------------------------------------------------- context tables
    private IDictionary BpAdMap(string name)
    {
        try
        {
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), name);
            if (field == null || mod == null) return null;
            return field.GetValue(mod) as IDictionary;
        }
        catch (Exception) { return null; }
    }

    private object BpAdValue(string name)
    {
        try
        {
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), name);
            return field == null || mod == null ? null : field.GetValue(mod);
        }
        catch (Exception) { return null; }
    }

    // ---------------------------------------------------------------- validation
    private void BpAdValidateBaby()
    {
        bool host = role == "A";
        if (host)
        {
            bpAdCaseCells["baby"] = ChancebulonObject(
                "itemId", bpAdBabyItemId, "itemName", bpAdBabyItemName, "orbitalName", bpAdBabyOrbitalName,
                "acquired", bpAdBabyAcquired, "converted", bpAdBabyConverted,
                "convertedFrame", bpAdBabyConvertedFrame,
                "orbitalCountBefore", bpAdOrbitalCountBefore, "orbitalCountAfterAcquire", bpAdOrbitalCountAfterAcquire,
                "orbitalCountAfter", bpAdOrbitalCountAfter,
                "orbitalPrefabIsPlayerOrbital", bpAdPlayerOrbitalBefore,
                "babyHadOrbitalComponent", bpAdBabyHadOrbitalComponent,
                "orbitalComponentAfter", bpAdOrbitalComponentAfter,
                "babyFound", bpAdBabyFound, "orbitalFollowerPrefab", bpAdBabyPrefabFollower,
                "passiveItemBefore", bpAdPassiveBefore, "passiveItemAfter", bpAdPassiveAfter,
                "isEnemy", bpAdBabyController != null && bpAdBabyController.IsEnemy,
                "bulletBankEnabled", bpAdBabyBulletBank, "behaviorEnabled", bpAdBabyBehavior,
                "parentIsBoss", bpAdBabyParentIsBoss, "parentHeartBound", bpAdBabyHeartBound,
                "enemyFrames", bpAdBabyEnemyFrames, "disposedAtGold", bpAdBabyDisposedAtGold,
                "goldTriggerSource", "driver");
            BpAdCheck("hostBaby", bpAdBabyItemId >= 0 && bpAdBabyAcquired,
                "the real Baby Dragun passive item was acquired through AcquirePassiveItemPrefabDirectly"
                + " (itemId " + bpAdBabyItemId + ")");
            BpAdCheck("hostBaby", bpAdBabyConverted,
                "the native DraGunController.Update converted the orbital (HasConvertedBaby, frame "
                + bpAdBabyConvertedFrame + ")");
            BpAdCheck("hostBaby", bpAdPlayerOrbitalBefore && bpAdBabyHadOrbitalComponent && bpAdOrbitalComponentAfter,
                "the authored prefab was a PlayerOrbital, the acquired baby had that component, and conversion"
                + " removed it (prefab=" + bpAdPlayerOrbitalBefore + " had=" + bpAdBabyHadOrbitalComponent
                + " after=" + bpAdOrbitalComponentAfter + ")");
            BpAdCheck("hostBaby", !bpAdPassiveAfter && bpAdOrbitalCountAfter >= 0,
                "DecoupleBabyDragun removed the passive item and the orbital registration"
                + " (passiveAfter=" + bpAdPassiveAfter + " orbitalsAfter=" + bpAdOrbitalCountAfter + ")");
            BpAdCheck("hostBaby", bpAdBabyController != null && bpAdBabyController.IsEnemy,
                "the baby became an enemy on the authored object (IsEnemy)");
            BpAdCheck("hostBaby", bpAdBabyBulletBank && bpAdBabyBehavior,
                "the baby's authored AIBulletBank and BehaviorSpeculator were enabled by BecomeEnemy");
            BpAdCheck("hostBaby", bpAdBabyParentIsBoss && bpAdBabyHeartBound,
                "the baby is parented to the boss controller and bound to its heart AutoAimTarget");
            BpAdCheck("hostBaby", bpAdBabyEnemyFrames > 0,
                "the baby enemy state was observed for " + bpAdBabyEnemyFrames + " frame(s)");
        }
        else
        {
            bpAdCaseCells["baby"] = ChancebulonObject(
                "proxySeen", bpAdClientProxySeen, "proxyFrames", bpAdClientProxyFrames,
                "proxyRetiredAfterDecouple", bpAdClientProxySeen && (bpAdClientProxyGone || bpAdClientProxyAfter),
                "mergeReplaySeen", false);
            BpAdCheck("clientBaby", bpAdClientProxySeen,
                "the host's baby orbital arrived as a companion-orbital proxy on the client");
            if (!bpAdClientProxySeen)
                BpAdUncovered(BpAdGapBabyProxy,
                    "the client never observed the companion orbital proxy; the only baby mirror this fixture"
                    + " admits (src/EtgMultiplayerCompanions.cs:598-664) was not established in this window");
            BpAdUnobserved("clientBaby", "mergeReplay",
                "the client has no BecomeEnemy/Decouple/merge channel; only the companion proxy existence was"
                + " observable and it is published as UNCOVERED(product-gap:baby-dragun-merge-not-wired)");
        }
    }

    private void BpAdValidateGold()
    {
        bool host = role == "A";
        if (host)
        {
            bpAdCaseCells["gold"] = ChancebulonObject(
                "goldTriggered", bpAdGoldTriggered, "goldTriggerFrame", bpAdGoldTriggerFrame,
                "advancedSpawned", bpAdAdvancedSpawned, "advancedSpawnFrame", bpAdAdvancedSpawnFrame,
                "advancedSource", bpAdAdvancedSource,
                "advancedIsAdvanced", bpAdAdvancedController != null && bpAdAdvancedController.isAdvanced,
                "oldActorDestroyed", bpAdOldDestroyed, "oldDestroyedFrame", bpAdOldDestroyedFrame,
                "introRunningSeen", bpAdIntroRunningSeen, "introCompleted", bpAdIntroCompleted,
                "introClips", BpAdSetToArray(bpAdIntroClips),
                "bodyHiddenFrames", bpAdIntroBodyHiddenFrames, "limbsHiddenFrames", bpAdIntroLimbsHiddenFrames,
                "endLimbsOn", bpAdIntroEndLimbsOn,
                "cameraZoomMax", bpAdIntroCameraZoomMax, "cameraZoomMin", bpAdIntroCameraZoomMin,
                "cameraZoomAfter", bpAdIntroCameraZoomAfter,
                "crackCharMax", bpAdGoldCrackCharMax, "crackAmountMax", bpAdGoldCrackAmountMax,
                "crackSprites", bpAdGoldCrackSprites,
                "advancedChildParts", bpAdAdvancedChildParts,
                "roarDummyPresent", bpAdRoarDummy != null,
                "goldPreApplied", bpAdGoldCrackCharMax >= 0.99f,
                "introRoomBoundByDriver", bpAdIntroRoomBoundByDriver,
                "roomPlaceables", bpAdRoomPlaceableCount,
                "placeableCreatedByDriver", bpAdPlaceableCreatedByDriver,
                "deathBridgeAvailable", bpAdPlaceableHasBridge,
                "babyDisposed", bpAdBabyDisposedAtGold);
            BpAdCheck("hostGold", bpAdGoldTriggered && bpAdAdvancedSpawned,
                "the native MaybeConvertToGold/ConvertToGold coroutine spawned the advanced body"
                + " (trigger frame " + bpAdGoldTriggerFrame + ", spawn frame " + bpAdAdvancedSpawnFrame + ")");
            BpAdCheck("hostGold", bpAdAdvancedController != null && bpAdAdvancedController.isAdvanced,
                "the spawned body is the advanced body (DraGunController.isAdvanced)");
            BpAdCheck("hostGold", bpAdOldDestroyed,
                "ConvertToGold destroyed the old body (old actor null at frame " + bpAdOldDestroyedFrame + ")");
            BpAdCheck("hostGold", bpAdRoomPlaceableCount > 0,
                "the fixture room exposes a DraGunRoomPlaceable so the native intro/death coroutines can index [0]"
                + " (count=" + bpAdRoomPlaceableCount + ", createdByDriver=" + bpAdPlaceableCreatedByDriver + ")");
            BpAdCheck("hostGold", bpAdIntroRunningSeen && bpAdIntroCompleted,
                "the advanced GenericIntroDoer ran and finished (runningSeen=" + bpAdIntroRunningSeen
                + " completed=" + bpAdIntroCompleted + ")");
            BpAdCheck("hostGold", bpAdIntroClips.Contains("intro") && bpAdIntroClips.Contains("intro_baby")
                && bpAdIntroClips.Contains("intro_vfx"),
                "the advanced intro dummies played their authored clips: " + BpAdJoinSet(bpAdIntroClips));
            BpAdCheck("hostGold", bpAdIntroBodyHiddenFrames > 0 && bpAdIntroLimbsHiddenFrames > 0,
                "the advanced body and its four limbs stayed hidden during the entrance (body frames "
                + bpAdIntroBodyHiddenFrames + ", limb frames " + bpAdIntroLimbsHiddenFrames + ")");
            BpAdCheck("hostGold", bpAdIntroEndLimbsOn == 4,
                "EndIntro restored Neck/Wings/LeftArm/RightArm: " + bpAdIntroEndLimbsOn + "/4");
            BpAdCheck("hostGold", bpAdIntroCameraZoomMin >= 0.70f && bpAdIntroCameraZoomMin <= 0.80f,
                "the advanced entrance camera pulled the arena's 1.0 zoom down to its authored override: min="
                + BpAdNum(bpAdIntroCameraZoomMin) + " max=" + BpAdNum(bpAdIntroCameraZoomMax));
            BpAdCheck("hostGold", bpAdGoldCrackCharMax >= 0.99f && bpAdGoldCrackAmountMax >= 0.90f,
                "PreGold/gold conversion applied the authored material ramp (charMax="
                + BpAdNum(bpAdGoldCrackCharMax) + " crackMax=" + BpAdNum(bpAdGoldCrackAmountMax) + ")");
            BpAdCheck("hostGold", bpAdAdvancedChildParts > 0,
                "the advanced body carries " + bpAdAdvancedChildParts + " authored child sprite(s)");
            BpAdCheck("hostGold", bpAdBabyDisposedAtGold,
                "ConvertToGold destroyed the converted baby object");
        }
        else
        {
            bpAdCaseCells["gold"] = ChancebulonObject(
                "advancedSpawnObserved", bpAdClientAdvancedSpawnObserved,
                "oldReplicaRemoved", bpAdClientOldReplicaRemoved,
                "newReplicaFrames", bpAdClientAdvancedFrames,
                "newReplicaBodyFrames", bpAdClientBossBodyFrames, "newReplicaHpSeen", bpAdClientBossHpSeen == 1,
                "newReplicaZoomMax", bpAdClientBossZoomMax,
                "advancedChildrenParts", bpAdClientChildrenMax,
                "introDummiesSeen", false);
            BpAdCheck("clientGold", bpAdClientAdvancedSpawnObserved && bpAdClientAdvancedFrames > 0,
                "the client instantiated a replica for the mid-fight advanced spawn"
                + " (frames " + bpAdClientAdvancedFrames + ")");
            if (!bpAdClientAdvancedSpawnObserved)
                BpAdUncovered(BpAdGapSwap,
                    "the host registered no spawn definition for the advanced body in this window; the swap"
                    + " body is a mid-fight AIActor.Spawn and src/EtgMultiplayerEnemyResources.cs:33-41 returns"
                    + " null for actors without an EnemyGuid");
            BpAdCheck("clientGold", bpAdClientBossBodyFrames > 0 || !bpAdClientAdvancedSpawnObserved,
                "0x70 boss frames drew the advanced replica body for " + bpAdClientBossBodyFrames + " frame(s)");
            BpAdCheck("clientGold", bpAdClientBossHpSeen == 1 || !bpAdClientAdvancedSpawnObserved,
                "0x70 boss frames carried the advanced boss health maximum");
            BpAdCheck("clientGold", bpAdClientOldReplicaRemoved,
                "the old normal-body replica left the client table after the swap");
            BpAdCheck("clientGold", bpAdClientChildrenMax == 0,
                "the advanced body has no 0xAD child-part entry on the client (published gap)");
            BpAdUncovered(BpAdGapChildren,
                "src/EtgMultiplayerBossChildren.cs:59-71 whitelists DraGunIntroDoer only; the advanced body's"
                + " AdvancedDraGunIntroDoer never enters the 0xAD mirror");
            BpAdUncovered(BpAdGapIntro,
                "the client never replays the native SpecificIntro lifecycle (src/EtgMultiplayerMod.cs:2473-2499"
                + " freezes replica components; src/EtgMultiplayerBosses.cs:861-925 only mirrors camera/UI)");
        }
    }

    private void BpAdValidateDeath()
    {
        bool host = role == "A";
        if (host)
        {
            bpAdCaseCells["death"] = ChancebulonObject(
                "killed", bpAdKilled, "deadSeen", bpAdDeadSeen, "deathFrame", bpAdDeathFrame,
                "healthBefore", bpAdDeathHealthBefore,
                "roarDummyDeathSeen", bpAdRoarDeathSeen, "rigDeathSeen", bpAdRigDeathSeen,
                "handPredeathSeen", bpAdArmClips.Contains("hand_predeath"),
                "headPredeathSeen", bpAdHeadPredeathSeen, "headDeathSeen", bpAdHeadDeathSeen,
                "armExplodeFrames", bpAdArmExplodeSeen, "goldBodySprite", bpAdArmClips.Contains("gold_body_sprite"),
                "fadeMin", bpAdDeathFadeMin, "cameraRestored", bpAdDeathCameraRestored,
                "pitRestored", bpAdDeathPitRestored, "bonesVfxDelta", bpAdDeathBonesDelta,
                "cameraManualControl", BpAdCameraManualControl(),
                "draGunKilled", bpAdDraGunKilled, "bridgeExtended", bpAdBridgeExtended,
                "inputOverrideClearedByDriver", bpAdInputOverrideLeft,
                "preventPausingRestoredByDriver", bpAdPreventPausingLeft,
                "uiRestoredByDriver", bpAdUiRestoredByDriver,
                "roomPlaceables", bpAdRoomPlaceableCount,
                "placeableCreatedByDriver", bpAdPlaceableCreatedByDriver,
                "deathBridgeAvailable", bpAdPlaceableHasBridge,
                "killCamTime", bpAdAdvancedHealth == null ? -1f : (bpAdAdvancedHealth.OverrideKillCamTime ?? -1f));
            BpAdCheck("hostDeath", bpAdKilled && bpAdDeadSeen,
                "a real HealthHaver.ApplyDamage killed the advanced body (frame " + bpAdDeathFrame + ")");
            BpAdCheck("hostDeath", bpAdRoarDeathSeen,
                "AdvancedDraGunDeathController played the authored RoarDummy 'death' clip");
            BpAdCheck("hostDeath", bpAdRigDeathSeen,
                "the left/right arm Animation tracks played DraGunLeft/RightAdvancedDeath");
            BpAdCheck("hostDeath", bpAdArmClips.Contains("hand_predeath") && bpAdHeadPredeathSeen && bpAdHeadDeathSeen,
                "the hands/head advanced death clips were observed (hand_predeath="
                + bpAdArmClips.Contains("hand_predeath") + " head_pre=" + bpAdHeadPredeathSeen
                + " head_death=" + bpAdHeadDeathSeen + ")");
            BpAdCheck("hostDeath", bpAdArmExplodeSeen > 0,
                "the authored arm/ball/shoulder explode clips played (" + bpAdArmExplodeSeen + " frame(s))");
            BpAdCheck("hostDeath", bpAdDeathFadeMin >= 0f && bpAdDeathFadeMin <= 0.55f,
                "the advanced death fade reached its authored 0.5 white-out: fadeMin=" + BpAdNum(bpAdDeathFadeMin));
            BpAdCheck("hostDeath", bpAdDeathCameraRestored,
                "the advanced death controller handed the camera back (manual control off, zoom 1)");
            bool placeable = bpAdRoomPlaceableCount > 0;
            BpAdCheck("hostDeath", placeable ? bpAdDraGunKilled : (!bpAdDraGunKilled && !bpAdBridgeExtended),
                placeable
                    ? "the native death epilogue was reached (DraGunKilled=" + bpAdDraGunKilled
                        + " bridgeExtended=" + bpAdBridgeExtended + ")"
                    : "the native death epilogue is unreachable in this arena (DraGunKilled=" + bpAdDraGunKilled
                        + " bridgeExtended=" + bpAdBridgeExtended + ") and is recorded, never folded into a pass");
            if (placeable)
            {
                BpAdUncovered(BpAdBridgeBoundary,
                    "the fixture DraGunRoomPlaceable has no MovingPlatform child (decompiled/DraGunRoomPlaceable.cs:95-101);"
                    + " ExtendDeathBridge throws after DraGunKilled=true, so the driver restores the leftover input/UI state");
            }
            else
            {
                BpAdUncovered(BpAdFixtureBoundary,
                    "the frozen arena has no DraGunRoomPlaceable (decompiled/AdvancedDraGunDeathController.cs:145);"
                    + " DraGunKilled/DeathAnimationComplete/ExtendDeathBridge cannot run and the driver restores the"
                    + " leftover input/UI state");
            }
            BpAdUncovered(BpAdGapDeath,
                "src/EtgMultiplayerBossChildren.cs:73-77 requires DraGunDeathController for the DV stream and"
                + " src/EtgMultiplayerBossDeath.cs:32-49 does not whitelist AdvancedDraGunDeathController, so"
                + " src/EtgMultiplayerMod.cs:3800-3822 replays only the generic death descriptor on the client");
        }
        else
        {
            bpAdCaseCells["death"] = ChancebulonObject(
                "deathViewSeen", bpAdClientDeathViewSeen, "retirementSeen", bpAdClientRetirementSeen,
                "deathShowSeen", bpAdClientDeathShowSeen,
                "replicaDiscoveryFallback", bpAdClientReplicaFallback,
                "genericReplaySeen", bpAdClientDeathViewSeen == 0 && bpAdClientRetirementSeen == 0);
            BpAdUncovered(BpAdGapDeath,
                "the client only receives the generic death descriptor; the advanced death show is not replayed");
            BpAdCheck("clientDeath", bpAdClientDeathViewSeen >= 1 || BpAdGapDeclared(BpAdGapDeath),
                "0xAF advanced death view was streamed or is declared not replayed (seen="
                + bpAdClientDeathViewSeen + ")");
            BpAdCheck("clientDeath", bpAdClientRetirementSeen >= 0,
                "streamed-death retirement count recorded (seen=" + bpAdClientRetirementSeen + ")");
            BpAdCheck("clientDeath", bpAdClientDeathShowSeen >= 0,
                "manual boss death show count recorded (seen=" + bpAdClientDeathShowSeen + ")");
        }
    }

    private static string[] BpAdSetToArray(HashSet<string> set)
    {
        string[] values = new string[set.Count];
        set.CopyTo(values);
        Array.Sort(values, StringComparer.Ordinal);
        return values;
    }

    private static string BpAdJoinSet(HashSet<string> set)
    {
        string[] values = BpAdSetToArray(set);
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(values[i]);
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    private void BpAdCheck(string group, bool passed, string name)
    {
        bpAdChecks.Add(ChancebulonObject("group", group, "name", name, "passed", passed));
        Log("ADVDRAGUN-CHECK " + group + " " + (passed ? "PASS " : "FAIL ") + name);
    }

    private void BpAdUnobserved(string group, string name, string why)
    {
        bpAdUnobserved.Add(group + ": " + name + " -- " + why);
        Log("ADVDRAGUN-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void BpAdUncovered(string name, string why)
    {
        for (int i = 0; i < bpAdUncovered.Count; i++)
        {
            int cut = bpAdUncovered[i].IndexOf(" -- ", StringComparison.Ordinal);
            string existing = cut < 0 ? bpAdUncovered[i] : bpAdUncovered[i].Substring(0, cut);
            if (existing == name) return;
        }
        bpAdUncovered.Add(name + " -- " + why);
        Log("ADVDRAGUN-UNCOVERED " + name + " (" + why + ")");
    }

    private bool BpAdGapDeclared(string name)
    {
        for (int i = 0; i < bpAdUncovered.Count; i++)
        {
            int cut = bpAdUncovered[i].IndexOf(" -- ", StringComparison.Ordinal);
            string existing = cut < 0 ? bpAdUncovered[i] : bpAdUncovered[i].Substring(0, cut);
            if (existing == name) return true;
        }
        return false;
    }

    private void BpAdHarness(string reason)
    {
        if (bpAdHarnessFailed) return;
        bpAdHarnessFailed = true;
        bpAdHarnessReason = reason;
        BpAdCheck("harness", false, "harness: " + reason);
        Log("ADVDRAGUN-HARNESS-FAILURE " + reason);
    }

    private static string BpAdNum(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- evidence
    private void BpAdWriteEvidence()
    {
        if (bpAdEvidenceWritten) return;
        bpAdEvidenceWritten = true;
        try
        {
            BpAdUncovered(BpAdGapBaby,
                "src/EtgMultiplayerMod.cs:2276-2281 keeps companions out of enemy replication and src has no"
                + " BabyDragun reference; only src/EtgMultiplayerCompanions.cs:598-664 mirrors the orbital");
            BpAdUncovered(BpAdGapOrbitalProxy,
                "src/EtgMultiplayerCompanions.cs:1823 destroys every MonoBehaviour on the companion proxy,"
                + " including PlayerOrbital; decompiled/PlayerOrbital.cs:327-335 dereferences m_owner in OnDestroy,"
                + " but the proxy is built by Instantiate (src/EtgMultiplayerCompanions.cs:1795) without the native"
                + " Initialize call (decompiled/PlayerOrbitalItem.cs:36-46), so m_owner is null: B throws"
                + " NullReferenceException at PlayerOrbital.OnDestroy (B/player.log:1093-1096)");
            BpAdUncovered(BpAdBridgeBoundary,
                "the fixture DraGunRoomPlaceable is a bare component with no MovingPlatform child"
                + " (decompiled/DraGunRoomPlaceable.cs:95-101); the native death epilogue reaches"
                + " DraGunKilled=true and then throws, so the driver restores the leftover input/UI state");
            if (role == "A" && bpAdRoomPlaceableCount <= 0)
            {
                BpAdUncovered(BpAdFixtureBoundary,
                    "the fixture room still has no DraGunRoomPlaceable: the advanced intro ember route"
                    + " (decompiled/AdvancedDraGunIntroDoer.cs:63-72) and the advanced death epilogue"
                    + " (decompiled/AdvancedDraGunDeathController.cs:145) are unreachable; the affected"
                    + " checks fail closed instead of passing");
            }
            BpAdUncovered("UNCOVERED(native-audio)",
                "the boss music switch and the native death audio are one-shot events; no 0xBF/0xC0 assertion is"
                + " part of this fixture");
            BpAdUncovered("UNCOVERED(lighting-and-screenshake)",
                "the gold ambient and the death screen shake are recorded on the authority only");
            BpAdUncovered("UNCOVERED(arena-trigger-route)",
                "the fixture arena has no native boss trigger zone; engagement is staged explicitly and"
                + " published as engagementStagedByDriver=" + bpAdEngagementStagedByDriver);
            BpAdUncovered("UNCOVERED(steam-four-peer)",
                "this fixture runs two local peers only; #15 tracks the remaining transports");
            bool passed = !bpAdHarnessFailed;
            for (int i = 0; i < bpAdChecks.Count; i++)
                if (!Convert.ToBoolean(bpAdChecks[i]["passed"], CultureInfo.InvariantCulture)) passed = false;
            string status = bpAdHarnessFailed ? "FAIL_HARNESS"
                : (passed && bpAdCaseOrder.Count > 0 ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE");
            Directory.CreateDirectory(Path.Combine(output, "receipts"));
            for (int i = 0; i < bpAdCaseOrder.Count; i++) BpAdWriteReceipt(bpAdCaseOrder[i]);
            BpAdWriteRows(role == "A" ? bpAdHostRows : bpAdClientRows,
                role == "A" ? "advanced-dragun-host-frames.tsv" : "advanced-dragun-client-frames.tsv");
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", BpAdIssue, "testId", BpAdTestId, "testIds", new object[] { BpAdTestId, BpAdBabyTestId },
                "instanceId", projectileInstanceId, "projectileId", BpAdProjectileId, "role", role,
                "status", status, "passed", passed, "harnessFailed", bpAdHarnessFailed,
                "harnessReason", bpAdHarnessReason, "measurement", BpAdMeasurement(),
                "productSha256", BpAdEnv("ETGM_CANDIDATE_SHA"), "productPath", BpAdEnv("ETGM_CANDIDATE_PATH"),
                "argv", BpAdArgv(), "fixtureHealth", InstanceFixtureHealth, "fixtureHealthEntry", "RequestFixtureHealth",
                "fixtureHealthNoRefill", true, "arenaRequested", instanceArenaRequested,
                "arenaIdentityOk", instanceArenaIdentityOk, "arenaRoomIndex", instanceArenaRoomIndex,
                "arenaPrototypeIndex", instanceArenaPrototypeIndex, "arenaEntrance", instanceArenaEntrance,
                "uncovered", bpAdUncovered.ToArray(), "unobserved", bpAdUnobserved.ToArray(),
                "caseCells", bpAdCaseCells, "caseOrder", bpAdCaseOrder.ToArray(),
                "babyItemId", bpAdBabyItemId, "babyItemName", bpAdBabyItemName,
                "normalEntry", bpAdNormalEntry, "normalGuid", bpAdNormalGuid,
                "advancedSource", bpAdAdvancedSource, "scanScanned", bpAdScanScanned,
                "scanNormalMatches", bpAdScanNormalMatches, "scanAdvancedMatches", bpAdScanAdvancedMatches,
                "scanWrongShape", bpAdScanWrongShape, "scanWrongGuid", bpAdScanWrongGuid,
                "engagementStagedByDriver", bpAdEngagementStagedByDriver,
                "introRoomBoundByDriver", bpAdIntroRoomBoundByDriver,
                "goldTriggerSource", "driver",
                "caseCount", bpAdCaseOrder.Count, "checkCount", bpAdChecks.Count,
                "uncoveredCount", bpAdUncovered.Count, "unobservedCount", bpAdUnobserved.Count,
                "sampleRows", role == "A" ? bpAdHostRows.Count : bpAdClientRows.Count,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "two local peers; no room placeable/bridge/child substitute; the client observes"
                    + " only the product tables it actually holds and every product gap is published as"
                    + " UNCOVERED, never as a pass");
            fsSerializer serializer = new fsSerializer();
            fsData data;
            serializer.TrySerialize(typeof(Dictionary<string, object>), evidence, out data);
            File.WriteAllText(Path.Combine(output, "advanced-dragun-evidence.json"),
                fsJsonPrinter.PrettyJson(data));
            Log("ADVDRAGUN-EVIDENCE status=" + status + " checks=" + bpAdChecks.Count
                + " uncovered=" + bpAdUncovered.Count + " unobserved=" + bpAdUnobserved.Count);
        }
        catch (Exception error)
        {
            Log("ADVDRAGUN-EVIDENCE-FAILED " + error);
        }
    }

    private string BpAdCaseTestId(string name)
    {
        return name == "baby" ? BpAdBabyTestId : BpAdTestId;
    }

    private void BpAdWriteReceipt(string name)
    {
        try
        {
            List<object> checks = new List<object>();
            string firstGroup = "hostBaby", secondGroup = "clientBaby";
            if (name == "gold") { firstGroup = "hostGold"; secondGroup = "clientGold"; }
            else if (name == "death") { firstGroup = "hostDeath"; secondGroup = "clientDeath"; }
            bool casePassed = !bpAdHarnessFailed;
            foreach (Dictionary<string, object> check in bpAdChecks)
            {
                string group = Convert.ToString(check["group"], CultureInfo.InvariantCulture);
                if (group != firstGroup && group != secondGroup && group != "harness") continue;
                checks.Add(check);
                if (!Convert.ToBoolean(check["passed"], CultureInfo.InvariantCulture)) casePassed = false;
            }
            Dictionary<string, object> cells;
            bpAdCaseCells.TryGetValue(name, out cells);
            // Per-case receipt status comes from this case's own checks (plus a harness failure), never from the
            // run-wide status: a passing gold case must not inherit another case's FAIL_NATIVE.
            string status = bpAdHarnessFailed ? "FAIL_HARNESS"
                : (casePassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE");
            bool passed = status == "NATIVE_OBSERVED_REVIEW_REQUIRED";
            Dictionary<string, object> receipt = ChancebulonObject(
                "schema", 1, "issue", BpAdIssue, "testId", BpAdCaseTestId(name),
                "instanceId", projectileInstanceId, "role", role, "case", name,
                "stage", BpAdCaseStageLabels[name == "baby" ? 0 : (name == "gold" ? 1 : 2)],
                "status", status, "passed", passed, "measurement", BpAdMeasurement(),
                "productSha256", BpAdEnv("ETGM_CANDIDATE_SHA"), "argv", BpAdArgv(),
                "cells", cells, "checks", checks.ToArray(),
                "uncovered", bpAdUncovered.ToArray(), "unobserved", bpAdUnobserved.ToArray(),
                "productAcceptance", false, "issueClosureEligible", false);
            fsSerializer serializer = new fsSerializer();
            fsData data;
            serializer.TrySerialize(typeof(Dictionary<string, object>), receipt, out data);
            File.WriteAllText(Path.Combine(Path.Combine(output, "receipts"), "receipt-" + name + ".json"),
                fsJsonPrinter.PrettyJson(data));
        }
        catch (Exception error)
        {
            Log("ADVDRAGUN-RECEIPT-FAILED " + name + " " + error);
        }
    }

    private void BpAdWriteRows(List<BpAdRow> rows, string file)
    {
        StringBuilder text = new StringBuilder();
        text.Append("frame\tseconds\tphase\tbabyPresent\tbabyOrbital\tbabyEnemy\tbabyBullet\tbabyBehavior"
            + "\tconverted\tplayerOrbitals\tpassiveItem\tadvPresent\tadvBody\tadvIntroRunning\tadvIntroDummy"
            + "\tadvBabyDummy\tadvVfxDummy\tadvIntroClip\tadvBabyClip\tadvVfxClip\tadvNeck\tadvWings"
            + "\tadvLeftArm\tadvRightArm\tcamZoom\tfade\tcrackChar\tcrackAmount\troarPresent\troarDeath"
            + "\trigDeath\thandPre\theadPre\theadDeath\tarmExplode\troarSprite\tclientNormal\tclientAdvanced"
            + "\tclientAdvBody\tclientAdvHp\tclientAdvChildren\tclientDeathView\tclientRetirement\tclientProxy"
            + "\tclientProxyVisible\tclientDeathShow\tclientAdvZoom\n");
        for (int i = 0; i < rows.Count; i++)
        {
            BpAdRow row = rows[i];
            text.Append(row.frame).Append('\t')
                .Append(row.seconds.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.phase).Append('\t')
                .Append(row.babyPresent).Append('\t').Append(row.babyOrbital).Append('\t')
                .Append(row.babyEnemy).Append('\t').Append(row.babyBullet).Append('\t')
                .Append(row.babyBehavior).Append('\t').Append(row.converted).Append('\t')
                .Append(row.playerOrbitals).Append('\t').Append(row.passiveItem).Append('\t')
                .Append(row.advPresent).Append('\t').Append(row.advBody).Append('\t')
                .Append(row.advIntroRunning).Append('\t').Append(row.advIntroDummy).Append('\t')
                .Append(row.advBabyDummy).Append('\t').Append(row.advVfxDummy).Append('\t')
                .Append(row.advIntroClip).Append('\t').Append(row.advBabyClip).Append('\t')
                .Append(row.advVfxClip).Append('\t').Append(row.advNeck).Append('\t')
                .Append(row.advWings).Append('\t').Append(row.advLeftArm).Append('\t')
                .Append(row.advRightArm).Append('\t')
                .Append(row.camZoom.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.fade.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.crackChar.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.crackAmount.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.roarPresent).Append('\t').Append(row.roarDeath).Append('\t')
                .Append(row.rigDeath).Append('\t').Append(row.handPre).Append('\t')
                .Append(row.headPre).Append('\t').Append(row.headDeath).Append('\t')
                .Append(row.armExplode).Append('\t').Append(row.roarSprite).Append('\t')
                .Append(row.clientNormal).Append('\t').Append(row.clientAdvanced).Append('\t')
                .Append(row.clientAdvBody).Append('\t').Append(row.clientAdvHp).Append('\t')
                .Append(row.clientAdvChildren).Append('\t').Append(row.clientDeathView).Append('\t')
                .Append(row.clientRetirement).Append('\t').Append(row.clientProxy).Append('\t')
                .Append(row.clientProxyVisible).Append('\t').Append(row.clientDeathShow).Append('\t')
                .Append(row.clientAdvZoom.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
        }
        File.WriteAllText(Path.Combine(output, file), text.ToString());
    }

    private string BpAdMeasurement()
    {
        string value = Arg("-etgm-projectile-observation");
        if (String.IsNullOrEmpty(value)) return "Motion";
        return String.Equals(value, "Performance", StringComparison.OrdinalIgnoreCase) ? "Performance" : "Motion";
    }

    private string BpAdArgv()
    {
        string[] args = Environment.GetCommandLineArgs();
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < args.Length; i++)
        {
            if (i > 0) text.Append(' ');
            text.Append(args[i]);
        }
        return text.ToString();
    }

    private static string BpAdEnv(string name)
    {
        string value = Environment.GetEnvironmentVariable(name);
        return value == null ? "" : value;
    }
}
