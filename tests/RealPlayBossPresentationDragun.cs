// #92: High Dragun (枪龙) presentation entry — the ordinary body, the near-death heart/crackton state
// and the crack death, driven and observed on one time base.
//
// Ticket matrix rows and their native owners (decompiled/, read-only reference):
//   N1 entrance  decompiled/DraGunIntroDoer.cs:44-66 (dummy binding, body/limb hiding, SealRoom),
//                :79-103 (intro -> roar -> idle, ModifyCamera), :105-120 (EndIntro restore, BlockPitTiles,
//                HasDoneIntro); entry decompiled/GenericIntroDoer.cs:532-638 (m_room only wired by
//                ConfigureOnPlacement :512-516). Channels: 0xBB DragunIntroWire
//                (src/EtgMultiplayerDragunIntroWire.cs:10; capture ...DragunIntroCapture.cs:52-108, sampler
//                ...DragunIntroSampler.cs:33-109, resources ...DragunIntroResources.cs:27-45, client view
//                ...DragunIntroVisual.cs:48-155, transport ...DragunIntroTransport.cs:33-178); 0x70 boss
//                frames (src/EtgMultiplayerBosses.cs:194-236 capture, :521-561 client apply); 0xAD child
//                sprites (src/EtgMultiplayerBossChildren.cs:59-71, :281-320, :382-453, :492-577).
//   N2 combat    decompiled/DraGunController.cs:178-264 (head track/spotlight/flap), :361-383 camera,
//                :322-359 motion restriction, :385-405 pit blocking, :526-551 pit caustics.
//   N3 near death decompiled/DraGunController.cs:204-207 + :417-472 ConvertToNearDeath (hit_react -> roar
//                -> blank, crackton conversion, minimumHealth=0); decompiled/DraGunNearDeathBehavior.cs:67-149
//                (Attacking -> WeakIntro -> Weak -> WeakOutro; IsVulnerable only in Weak :114);
//                decompiled/DragunCracktonMap.cs:36-98 (_CharAmount/_CrackAmount + ambient).
//   N4 death     decompiled/DraGunDeathController.cs:24-47 (ManualDeathHandling, OnPreDeath),
//                :49-85 (crack 1 -> 250 -> 50000, _CrackBaseColor -> white), :78-181 (heart_burst,
//                renderers off, DeathDummy die, fades, camera/pit restore, bones, DraGunKilled/bridge).
//                Channel: DV streamed boss death (src/EtgMultiplayerWorld.cs:906 ->
//                src/EtgMultiplayerMod.cs:3787 -> src/EtgMultiplayerBossChildren.cs:79-114; client 0xAF
//                src/EtgMultiplayerBossDeathViewWire.cs:7-30, src/EtgMultiplayerBossDeathView.cs:22-145).
//   N5 exit      death bridge environment kind 7: src/EtgMultiplayerDragunBridge.cs:10-79.
//
// The fixture plays no clip, moves no camera and emits no particle by itself. The frozen arena has no
// DraGunRoomPlaceable, which both original coroutines index by [0] (decompiled/DraGunIntroDoer.cs:70
// RunEmbers, decompiled/DraGunDeathController.cs:121), so the fixture stages exactly one native
// DraGunRoomPlaceable component — no prefab clone, no MovingPlatform child, no visual fields — and calls
// its own ConfigureOnPlacement with the fixture room. That keeps the native lookups resolving; the parts
// that still need the real room (ExtendDeathBridge, kind=7 replay, retirement stream) stay declared as
// UNCOVERED(fixture:dragun-death-bridge-not-simulated) and are never folded into a pass.
//
// Health uses only the shared #314 fixture path (RequestFixtureHealth; ceiling 100, no refill). Near death
// is reached by a real HealthHaver.ApplyDamage (minimumHealth=150 clamps it); the death only through the
// real HealthHaver.ApplyDamage entry inside the behavior's own Weak (vulnerable) window.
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
    private const string BpDrInstanceId = "boss-presentation-dragun";
    private const int BpDrIssue = 92;
    private const string BpDrTestId = "boss-presentation/dragun-normal";
    private const string BpDrProjectileId = "PRJ-BOSS-PRESENTATION-DRAGUN";
    private const int BpDrMaxSamples = 43200;
    private const float BpDrHeadTolerance = 0.75f;
    private const string BpDrProductGap = "UNCOVERED(product-gap:client-boss-intro-gull-only)";
    private const string BpDrFixtureBoundary = "UNCOVERED(fixture:dragun-death-bridge-not-simulated)";

    private static readonly string[] BpDrCaseNames = { "intro", "combat", "near-death", "death" };
    private static readonly string[] BpDrCaseStageLabels = { "N1 入场", "N2 战斗", "N3 濒死/心脏形态", "N4 死亡 + N5 退场" };

    private static readonly FieldInfo BpDrIntroRunningField = AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
    private static readonly FieldInfo BpDrIntroRoomField = AccessTools.Field(typeof(GenericIntroDoer), "m_room");
    private static readonly FieldInfo BpDrIntroPhaseField = AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");
    // DraGunController.Start assigns this exact field, so it doubles as "Start has run" in the fixture.
    private static readonly FieldInfo BpDrTransitionDummyField = AccessTools.Field(typeof(DraGunController), "m_transitionDummy");
    private static readonly FieldInfo BpDrNearDeathStateField = AccessTools.Field(typeof(DraGunNearDeathBehavior), "m_state");
    private static readonly FieldInfo BpDrEnemyStatesField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "enemyStates");
    private static readonly FieldInfo BpDrBossFramesField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "bossFrames");
    private static readonly FieldInfo BpDrIntroSpritesField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "bossIntroSprites");
    private static readonly FieldInfo BpDrIntroStreamsField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "dragunIntroStreams");
    private static readonly FieldInfo BpDrChildrenField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "bossChildren");
    private static readonly FieldInfo BpDrRetirementsField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "bossChildrenRetirements");
    private static readonly FieldInfo BpDrDeathViewField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "bossDeathView");
    private static readonly FieldInfo BpDrEnvironmentField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "environmentStates");

    private sealed class BpDrRow
    {
        public int frame;
        public float seconds;
        public string phase;
        public int body, shadow, neck, wings, armLeft, armRight, introDummy, transitionDummy, deathDummy;
        public string introClip = "-", transitionClip = "-", deathClip = "-";
        public int running, bossIntro, nearDeath, vulnerable, state;
        public float camZoom = -1f, fade = -1f, crackChar = -1f, crackAmount = -1f, crackColorR = -1f;
        // Ambient light is sampled on both peers so the crackton lift can be compared end to end.
        public float ambient = -1f;
        // Sprite identity of the authored intro/transition dummies, so both ends can be compared by
        // value instead of by "something exists there".
        public int introDummyId = -1, transitionDummyId = -1;
        // Diagnostic only: EnemyState.visible is the pose-lane field, not the replica body renderer.
        public int entryVisible = -1;
        public int clientStreams, clientParts, clientChildren, clientDeathView, clientBridge;
    }

    private bool bpDrRunning, bpDrSampling, bpDrHarnessFailed, bpDrEvidenceWritten;
    private string bpDrHarnessReason, bpDrPhase = "setup";
    private float bpDrStartedAt, bpDrCaseStartedAt;

    private RoomHandler bpDrRoom;
    private PlayerController bpDrPlayer;
    private AIActor bpDrActor;
    private AIActor bpDrReplica;
    // Wire id this meter is bound to; the product reads the same (frame id -> enemyStates entry) pair.
    private int bpDrReplicaKey = -1;
    private GenericIntroDoer bpDrIntro;
    private DraGunIntroDoer bpDrSpecific;
    private DraGunController bpDrController;
    private DraGunHeadController bpDrHead;
    private DraGunDeathController bpDrDeathController;
    private DragunCracktonMap bpDrCrackMap;
    private BehaviorSpeculator bpDrSpeculator;
    private DraGunNearDeathBehavior bpDrNearDeath;
    private HealthHaver bpDrHealth;
    private tk2dSpriteAnimator bpDrIntroDummy, bpDrTransitionDummy, bpDrDeathDummy;
    private GameObject bpDrNeck, bpDrWings, bpDrLeftArm, bpDrRightArm;

    private string bpDrMatchedEntry = "-", bpDrGuid = "-";
    // `bpDrGuid` is filled from the authority's bound actor (BpDrBind) and never on the peer, so a
    // peer-side filter that treats "-" as a real guid rejects every candidate and leaves the meter
    // unbound for the whole window (issue 92 t9: replicaId stayed on the fixture's own fallback
    // finder, wireId=-1, body=1 never observed). Ask for a real 32-hex guid instead.
    private bool BpDrGuidKnown
    {
        get { return !String.IsNullOrEmpty(bpDrGuid) && bpDrGuid.Length == 32 && bpDrGuid != "-"; }
    }
    private int bpDrScanScanned, bpDrScanMatches, bpDrScanWrongShape, bpDrScanWrongGuid;
    private bool bpDrIntroRoomBoundByDriver, bpDrEngagementStagedByDriver, bpDrInputOverrideClearedByDriver;
    private float bpDrMinimumHealth = -1f;
    private bool bpDrUiRestoredByDriver, bpDrPreventPausingRestoredByDriver;
    private int bpDrRoomPlaceableCount = -1, bpDrWarps;
    // The one native room behaviour the original Dragun entrances index by [0]. It is created by the
    // fixture (never cloned or faked visually) and configured with the fixture's own room.
    private DraGunRoomPlaceable bpDrPlaceable;
    private bool bpDrPlaceableSpawnedByDriver, bpDrPlaceableInvariantSeen, bpDrPlaceableInvariantAfter;
    // The client replica is a product view: it may exist without an AIActor (silhouette clone), so the
    // client side is resolved through the product's own tables (dragunIntroStreams/bossChildren ids).
    private int bpDrClientEntryId = -1;
    private bool bpDrClientEntrySeen, bpDrClientActorSeen;

    private readonly List<BpDrRow> bpDrHostRows = new List<BpDrRow>();
    private readonly List<BpDrRow> bpDrClientRows = new List<BpDrRow>();
    private readonly List<Dictionary<string, object>> bpDrChecks = new List<Dictionary<string, object>>();
    private readonly List<string> bpDrUncovered = new List<string>();
    private readonly List<string> bpDrUnobserved = new List<string>();
    private readonly Dictionary<string, Dictionary<string, object>> bpDrCaseCells =
        new Dictionary<string, Dictionary<string, object>>();
    private readonly List<string> bpDrCaseOrder = new List<string>();
    private int bpDrSampleDrops;

    // intro (host)
    private int bpDrIntroTriggerFrame = -1, bpDrIntroEndFrame = -1;
    private float bpDrIntroTriggerSeconds = -1f, bpDrIntroEndSeconds = -1f;
    private bool bpDrIntroRunningSeen, bpDrIntroCompleted, bpDrIntroDummyIntroSeen;
    private bool bpDrTransitionRoarSeen, bpDrTransitionIdleSeen;
    private int bpDrIntroBodyHiddenFrames, bpDrIntroLimbsHiddenFrames, bpDrIntroBossFlagFrames;
    private int bpDrIntroCameraManualFrames, bpDrIntroGenPhaseFirst = -1, bpDrIntroGenPhaseLast = -1;
    private float bpDrIntroCameraZoomMax = -1f, bpDrIntroCameraZoomMin = 2f, bpDrIntroCameraZoomAfter = -1f;
    private int bpDrIntroEndBodyOn, bpDrIntroEndLimbsOn;
    private int bpDrPitCells, bpDrPitBlockedAfterIntro = -1;
    // combat (host)
    private int bpDrCombatBodyFrames, bpDrCombatLimbsFrames, bpDrCombatShadowFrames;
    private int bpDrHeadTrackFrames, bpDrMotionRestrictorFrames;
    private float bpDrHeadDeltaMax, bpDrCombatZoomMax = -1f;
    private int bpDrSpotlightFrames, bpDrCombatChildParts;
    private float bpDrCausticPower = -1f, bpDrCausticMax = -1f, bpDrCausticMin = -1f, bpDrCombatCrackAmount = -1f;
    // near death (host)
    private float bpDrNearDeathHealthBefore = -1f, bpDrNearDeathAmbientBefore = -1f, bpDrNearDeathAmbientAfter = -1f;
    private bool bpDrNearDeathSeen, bpDrNearDeathDamaged, bpDrNearDeathKillWindow;
    private int bpDrNearDeathTriggerFrame = -1, bpDrNearDeathStateMask, bpDrNearDeathWeakFrames;
    private int bpDrNearDeathVulnerableFrames, bpDrNearDeathTransitionFrames, bpDrNearDeathBodyHiddenFrames;
    private int bpDrNearDeathHeadOverrideFrames;
    private readonly HashSet<string> bpDrNearDeathClips = new HashSet<string>();
    private float bpDrNearDeathCrackCharMax = -1f, bpDrNearDeathCrackAmountMax = -1f;
    private float bpDrNearDeathMinHealthAfter = -1f;
    private int bpDrNearDeathCollidersAfter = -1;
    // death (host)
    private bool bpDrKilled, bpDrDeadSeen, bpDrHeartBurstSeen, bpDrDeathDummyDieSeen, bpDrCrackColorChanged;
    private int bpDrDeathRenderersOffFrames, bpDrDeathTransitionFrames, bpDrDeathFrame = -1;
    // Pixelator.fade is the screen-white fraction: 1 = clear, 0 = fully covered (Pixelator.cs:2651-2703).
    private float bpDrDeathCrackAmountMax = -1f, bpDrDeathFadeMin = 2f;
    private bool bpDrDeathCameraRestored, bpDrDeathPitRestored, bpDrDraGunKilled, bpDrBridgeExtended;
    private int bpDrDeathBonesDelta = -1, bpDrVfxChildrenBeforeDeath = -1;
    private bool bpDrInputOverrideLeft, bpDrPreventPausingLeft, bpDrActorPresentAtEnd;
    private float bpDrDeathCrackColorInitial = -1f, bpDrDeathCrackColorMax = -1f;
    // client accumulators
    // IntroDummy identity parity: the host set is authoritative, the client set must be a subset of it.
    private readonly HashSet<int> bpDrIntroDummyIds = new HashSet<int>();
    private readonly HashSet<int> bpDrClientIntroDummyIds = new HashSet<int>();
    private int bpDrIntroDummyOnFrames, bpDrClientIntroDummyOnFrames, bpDrClientIntroBodyOffFrames;
    private float bpDrClientNearDeathFadeMin = 2f, bpDrClientAmbientMin = -1f, bpDrClientAmbientMax = -1f;
    private int bpDrClientIntroFrames, bpDrClientIntroPartsMax, bpDrClientIntroVisibleMax;
    private int bpDrClientIntroParticleMax, bpDrClientIntroStreamsMax, bpDrClientIntroEnded;
    private int bpDrClientIntroRunningFrames, bpDrClientIntroBodyFrames;
    private float bpDrClientIntroZoomMax = -1f, bpDrClientIntroZoomMin = 2f;
    private int bpDrClientChildrenMax, bpDrClientChildrenParts;
    private int bpDrClientCombatBodyFrames, bpDrClientCombatFrames;
    private float bpDrClientCrackMax = -1f;
    private int bpDrClientNearDeathBodyOffFrames, bpDrClientNearDeathDummyFrames;
    private int bpDrClientDeathBodyFrames, bpDrClientDeathChildren, bpDrClientDeathViewSeen, bpDrClientBridgeSeen;
    private int bpDrClientRetirementSeen;
    private readonly StringBuilder bpDrClientPaths = new StringBuilder();

    private bool BossPresentationDragunMode
    {
        get { return projectileInstanceId == BpDrInstanceId; }
    }

    // ---------------------------------------------------------------- entry
    private IEnumerator BossPresentationDragunChecks()
    {
        bpDrRunning = true;
        bpDrStartedAt = Time.realtimeSinceStartup;
        bpDrPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (bpDrPlayer == null || bpDrPlayer.healthHaver == null || bpDrPlayer.CurrentRoom == null
            || bpDrPlayer.CurrentRoom.area == null)
        {
            BpDrHarness("no primary player or current room");
            BpDrWriteEvidence();
            bpDrRunning = false;
            yield break;
        }
        bpDrRoom = bpDrPlayer.CurrentRoom;
        BpDrReadCases();
        int oldFps = Application.targetFrameRate;
        int oldVsync = QualitySettings.vSyncCount;
        try { Application.targetFrameRate = 60; QualitySettings.vSyncCount = 0; } catch (Exception) { }
        RequestFixtureHealth();
        if (bpDrPlayer.healthHaver.GetMaxHealth() != 100f)
            BpDrHarness("fixture health did not reach its own 100 ceiling");
        instanceArenaRequested = ProjectileInstanceArena.Enabled;
        if (instanceArenaRequested)
        {
            string problem;
            instanceArenaIdentityOk = ProjectileInstanceArena.Validate(bpDrRoom, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(bpDrRoom);
            if (!instanceArenaIdentityOk) BpDrHarness("fixture arena is not established: " + (problem ?? "unknown"));
        }
        if (bpDrHarnessFailed)
        {
            BpDrWriteEvidence();
            try { Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync; } catch (Exception) { }
            bpDrRunning = false;
            yield break;
        }
        Vector2 center = bpDrRoom.area.UnitCenter;
        try { bpDrPlayer.WarpToPoint(center + new Vector2(0f, -8f), false, true); } catch (Exception) { }
        try { bpDrPitCells = BpDrCountPitCells(); } catch (Exception) { bpDrPitCells = -1; }
        // Both peers must already see the same arena before the authority spawns: the product captures a
        // native spawn through AIActor.OnEnemyEnabled and broadcasts it once, so a spawn that happens
        // before the client finished loading is never re-sent (window w1: client had 0 enemyStates entries).
        yield return BpDrStageBarrier("ready");
        if (role == "A")
        {
            yield return BpDrSpawnHost();
            if (bpDrHarnessFailed)
            {
                BpDrWriteEvidence();
                try { Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync; } catch (Exception) { }
                bpDrRunning = false;
                yield break;
            }
        }
        else
        {
            yield return BpDrWaitFor("replica-spawned", delegate { return BpDrReplicaReady(); }, 30f);
        }
        yield return BpDrStageBarrier("spawned");
        for (int i = 0; i < bpDrCaseOrder.Count; i++)
        {
            string name = bpDrCaseOrder[i];
            if (name == "intro") yield return BpDrCaseIntro();
            else if (name == "combat") yield return BpDrCaseCombat();
            else if (name == "near-death") yield return BpDrCaseNearDeath();
            else if (name == "death") yield return BpDrCaseDeath();
            if (bpDrHarnessFailed) break;
        }
        bpDrSampling = false;
        if (!bpDrHarnessFailed) yield return BpDrStageBarrier("done");
        BpDrWriteEvidence();
        try { Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync; } catch (Exception) { }
        bpDrRunning = false;
    }

    private void BpDrReadCases()
    {
        bpDrCaseOrder.Clear();
        string requested = Arg("-etgm-boss-presentation-cases");
        if (String.IsNullOrEmpty(requested) || requested == "all")
        {
            for (int i = 0; i < BpDrCaseNames.Length; i++) bpDrCaseOrder.Add(BpDrCaseNames[i]);
            return;
        }
        string[] parts = requested.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string name = parts[i].Trim();
            if (name.Length == 0) continue;
            bool known = false;
            for (int k = 0; k < BpDrCaseNames.Length; k++) if (BpDrCaseNames[k] == name) known = true;
            if (!known) { BpDrHarness("unknown case '" + name + "'"); return; }
            if (!bpDrCaseOrder.Contains(name)) bpDrCaseOrder.Add(name);
        }
        if (bpDrCaseOrder.Count == 0) BpDrHarness("no case selected");
    }

    // ---------------------------------------------------------------- host spawn and binding
    private IEnumerator BpDrSpawnHost()
    {
        AIActor prefab;
        string problem;
        if (!BpDrDiscoverPrefab(out prefab, out problem))
        {
            BpDrHarness(problem);
            yield break;
        }
        Vector2 center = bpDrRoom.area.UnitCenter;
        try
        {
            bpDrActor = AIActor.Spawn(prefab, center + new Vector2(0f, 2f), bpDrRoom, false,
                AIActor.AwakenAnimationType.Default, false);
        }
        catch (Exception error)
        {
            BpDrHarness("the matched original Dragun actor could not be spawned: " + error.GetType().Name);
            yield break;
        }
        if (bpDrActor == null)
        {
            BpDrHarness("the matched original Dragun actor could not be spawned");
            yield break;
        }
        bpDrGuid = bpDrActor.EnemyGuid;
        bpDrIntro = bpDrActor.GetComponent<GenericIntroDoer>();
        bpDrSpecific = bpDrActor.GetComponent<DraGunIntroDoer>();
        bpDrController = bpDrActor.GetComponent<DraGunController>();
        bpDrDeathController = bpDrActor.GetComponent<DraGunDeathController>();
        bpDrCrackMap = bpDrActor.GetComponent<DragunCracktonMap>();
        bpDrSpeculator = bpDrActor.GetComponent<BehaviorSpeculator>();
        bpDrHealth = bpDrActor.healthHaver;
        if (bpDrIntro == null || bpDrSpecific == null || bpDrController == null || bpDrDeathController == null
            || bpDrCrackMap == null || bpDrSpeculator == null || bpDrHealth == null
            || bpDrActor.sprite == null || bpDrActor.aiAnimator == null)
        {
            BpDrHarness("the spawned actor lost its intro/controller/death/crackton resources");
            yield break;
        }
        bpDrHead = bpDrController.head;
        if (bpDrHead == null)
        {
            BpDrHarness("the spawned DraGunController carries no head");
            yield break;
        }
        if (!BpDrBindDummies())
        {
            BpDrHarness("the spawned actor is missing one of the authored intro/transition/death dummies");
            yield break;
        }
        bpDrNearDeath = BpDrFindNearDeath(bpDrSpeculator.AttackBehaviors);
        if (bpDrNearDeath == null) BpDrHarness("the spawned actor carries no DraGunNearDeathBehavior attack behavior");
        // The original entrance and death coroutines index the room's DraGunRoomPlaceable list by [0]
        // (decompiled/DraGunIntroDoer.cs:70, decompiled/DraGunDeathController.cs:121). The fixture arena
        // has none, so the window w1 run died inside both coroutines. The fixture creates ONE native
        // DraGunRoomPlaceable component (no visual fields copied, no bridge child) and configures it with
        // this room, so the native lookups have an element and the native UseInvariantTime contract is
        // observable. Nothing here fabricates embers, a bridge or a prefab.
        try
        {
            GameObject placeableObject = new GameObject("DragunRoomPlaceable");
            placeableObject.transform.position = bpDrRoom.area.UnitCenter.ToVector3ZisY(0f);
            bpDrPlaceable = placeableObject.AddComponent<DraGunRoomPlaceable>();
            bpDrPlaceable.ConfigureOnPlacement(bpDrRoom);
            bpDrPlaceableSpawnedByDriver = true;
        }
        catch (Exception error) { BpDrHarness("the fixture could not create the native DraGunRoomPlaceable: " + error.GetType().Name); }
        bpDrRoomPlaceableCount = BpDrCountRoomPlaceables();
        // The native placement calls ConfigureOnPlacement before TriggerSequence; a runtime spawn does not.
        // Without m_room the original entrance coroutine would dereference null (harness staging, published
        // as introRoomBoundByDriver, never a product verdict).
        try
        {
            if (BpDrIntroRoomField != null && BpDrIntroRoomField.GetValue(bpDrIntro) == null)
            {
                bpDrIntro.ConfigureOnPlacement(bpDrRoom);
                bpDrIntroRoomBoundByDriver = true;
            }
        }
        catch (Exception error) { BpDrHarness("GenericIntroDoer.ConfigureOnPlacement failed: " + error.GetType().Name); }
        // The prefab's own Start binds the transition dummy, minimumHealth=150 and OnPreDeath; the fixture
        // observes minimumHealth instead of asserting the staging.
        yield return BpDrWaitFor("controller-start", delegate {
            try { return BpDrTransitionDummyField != null && BpDrTransitionDummyField.GetValue(bpDrController) != null; }
            catch (Exception) { return false; }
        }, 10f);
        try { bpDrMinimumHealth = bpDrHealth.minimumHealth; } catch (Exception) { }
        try { bpDrActor.PlayerTarget = bpDrPlayer; } catch (Exception) { }
        yield return BpDrWaitFor("actor-registered", delegate {
            IDictionary states = BpDrEnemyStates();
            if (states == null) return false;
            foreach (DictionaryEntry entry in states)
                if (Member<AIActor>(entry.Value, "actor") == bpDrActor) return true;
            return false;
        }, 10f);
    }

    private bool BpDrReplicaReady()
    {
        if (role == "A") return bpDrActor != null && bpDrPlaceable != null;
        if (bpDrReplica == null || bpDrReplica.IsGone) BpDrResolveReplica();
        return bpDrReplica != null;
    }

    private bool BpDrBindDummies()
    {
        Transform root = bpDrActor.transform;
        Transform introDummy = root.Find("IntroDummy");
        Transform transitionDummy = root.Find("TransitionDummy");
        Transform deathDummy = root.Find("DeathDummy");
        if (introDummy == null || transitionDummy == null || deathDummy == null) return false;
        bpDrIntroDummy = introDummy.GetComponent<tk2dSpriteAnimator>();
        bpDrTransitionDummy = transitionDummy.GetComponent<tk2dSpriteAnimator>();
        bpDrDeathDummy = deathDummy.GetComponent<tk2dSpriteAnimator>();
        Transform neck = root.Find("Neck");
        Transform wings = root.Find("Wings");
        Transform leftArm = root.Find("LeftArm");
        Transform rightArm = root.Find("RightArm");
        if (neck != null) bpDrNeck = neck.gameObject;
        if (wings != null) bpDrWings = wings.gameObject;
        if (leftArm != null) bpDrLeftArm = leftArm.gameObject;
        if (rightArm != null) bpDrRightArm = rightArm.gameObject;
        return bpDrIntroDummy != null && bpDrTransitionDummy != null && bpDrDeathDummy != null
            && bpDrNeck != null && bpDrWings != null && bpDrLeftArm != null && bpDrRightArm != null;
    }

    private bool BpDrDiscoverPrefab(out AIActor prefab, out string problem)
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
            bpDrScanScanned++;
            AIActor candidate;
            try { candidate = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (candidate == null) continue;
            DraGunController controller = candidate.GetComponent<DraGunController>();
            if (controller == null || controller.isAdvanced) { bpDrScanWrongGuid++; continue; }
            if (candidate.healthHaver == null || !candidate.healthHaver.IsBoss) { bpDrScanWrongShape++; continue; }
            if (candidate.GetComponent<GenericIntroDoer>() == null) { bpDrScanWrongShape++; continue; }
            if (candidate.GetComponent<DraGunIntroDoer>() == null) { bpDrScanWrongShape++; continue; }
            if (candidate.GetComponent<DraGunDeathController>() == null) { bpDrScanWrongShape++; continue; }
            if (candidate.GetComponent<DragunCracktonMap>() == null) { bpDrScanWrongShape++; continue; }
            BehaviorSpeculator speculator = candidate.GetComponent<BehaviorSpeculator>();
            if (speculator == null || BpDrFindNearDeath(speculator.AttackBehaviors) == null) { bpDrScanWrongShape++; continue; }
            if (controller.head == null || candidate.sprite == null || candidate.aiAnimator == null) { bpDrScanWrongShape++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, candidate));
        }
        bpDrScanMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "no EnemyDatabase prefab carries a non-advanced DraGunController with a boss health haver,"
                + " GenericIntroDoer, DraGunIntroDoer, DraGunDeathController, DragunCracktonMap and a"
                + " DraGunNearDeathBehavior; scanned=" + bpDrScanScanned + " wrongGuid=" + bpDrScanWrongGuid
                + " wrongShape=" + bpDrScanWrongShape;
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        prefab = candidates[0].Value;
        bpDrMatchedEntry = candidates[0].Key;
        return true;
    }

    private static DraGunNearDeathBehavior BpDrFindNearDeath(List<AttackBehaviorBase> behaviors)
    {
        if (behaviors == null) return null;
        for (int i = 0; i < behaviors.Count; i++)
        {
            DraGunNearDeathBehavior found = BpDrFindNearDeath(behaviors[i]);
            if (found != null) return found;
        }
        return null;
    }

    private static DraGunNearDeathBehavior BpDrFindNearDeath(AttackBehaviorBase behavior)
    {
        if (behavior == null) return null;
        DraGunNearDeathBehavior near = behavior as DraGunNearDeathBehavior;
        if (near != null) return near;
        AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
        if (group == null || group.AttackBehaviors == null) return null;
        for (int i = 0; i < group.AttackBehaviors.Count; i++)
        {
            if (group.AttackBehaviors[i] == null) continue;
            near = BpDrFindNearDeath(group.AttackBehaviors[i].Behavior);
            if (near != null) return near;
        }
        return null;
    }

    // ---------------------------------------------------------------- cases
    private float BpDrCaseClock() { return Time.realtimeSinceStartup - bpDrCaseStartedAt; }

    private IEnumerator BpDrCaseIntro()
    {
        bpDrPhase = "intro";
        bpDrCaseStartedAt = Time.realtimeSinceStartup;
        bpDrSampling = true;
        if (role == "A")
        {
            bpDrIntroTriggerFrame = Time.frameCount;
            bpDrIntroTriggerSeconds = Time.realtimeSinceStartup - bpDrStartedAt;
            try { bpDrIntro.TriggerSequence(bpDrPlayer); }
            catch (Exception error) { BpDrHarness("GenericIntroDoer.TriggerSequence failed: " + error.GetType().Name); }
            yield return BpDrWaitFor("intro-running", delegate { return BpDrIntroRunning(); }, 10f);
            if (BpDrIntroRunning()) bpDrIntroRunningSeen = true;
            yield return BpDrWaitFor("intro-finished", delegate { return !BpDrIntroRunning(); }, 60f);
            if (!BpDrIntroRunning())
            {
                bpDrIntroCompleted = true;
                bpDrIntroEndFrame = Time.frameCount;
                bpDrIntroEndSeconds = Time.realtimeSinceStartup - bpDrStartedAt;
            }
            yield return BpDrWaitFor("intro-settle", delegate { return BpDrCaseClock() >= 1f; }, 5f);
            BpDrSnapshotIntroEnd();
        }
        yield return BpDrStageBarrier("intro");
        yield return BpDrCapture("intro");
        bpDrSampling = false;
        BpDrValidateIntro();
    }

    private IEnumerator BpDrCaseCombat()
    {
        bpDrPhase = "combat";
        bpDrCaseStartedAt = Time.realtimeSinceStartup;
        bpDrSampling = true;
        if (role == "A")
        {
            // The arena has no native boss trigger zone: the boss is engaged explicitly once and the fact is
            // published (engagementStagedByDriver). The player is warped between two spots only to give the
            // native head controller something to track; no damage, collision or permission value is touched.
            try
            {
                if (bpDrActor != null && !bpDrActor.HasBeenEngaged)
                {
                    bpDrActor.HasBeenEngaged = true;
                    bpDrEngagementStagedByDriver = true;
                }
            }
            catch (Exception) { }
            try { if (bpDrActor != null) bpDrActor.PlayerTarget = bpDrPlayer; } catch (Exception) { }
            Vector2 center = bpDrRoom.area.UnitCenter;
            for (int i = 0; i < 4; i++)
            {
                Vector2 spot = center + new Vector2(i % 2 == 0 ? -3f : 3f, -6f);
                try { bpDrPlayer.WarpToPoint(spot, false, true); bpDrWarps++; } catch (Exception) { }
                float until = Time.realtimeSinceStartup + 2.2f;
                while (Time.realtimeSinceStartup < until) yield return null;
            }
            yield return BpDrWaitFor("combat-settle", delegate { return BpDrCaseClock() >= 1f; }, 3f);
        }
        yield return BpDrStageBarrier("combat");
        yield return BpDrCapture("combat");
        bpDrSampling = false;
        BpDrValidateCombat();
    }

    private IEnumerator BpDrCaseNearDeath()
    {
        bpDrPhase = "near-death";
        bpDrCaseStartedAt = Time.realtimeSinceStartup;
        bpDrSampling = true;
        if (role == "A")
        {
            bpDrNearDeathHealthBefore = bpDrHealth.GetCurrentHealth();
            try { bpDrNearDeathAmbientBefore = RenderSettings.ambientLight.r; } catch (Exception) { bpDrNearDeathAmbientBefore = -1f; }
            if (!bpDrHealth.IsDead)
            {
                try
                {
                    float amount = bpDrHealth.GetCurrentHealth() + bpDrHealth.Armor + 1000f;
                    bpDrHealth.ApplyDamage(amount, Vector2.right, "etgm-dragun-presentation",
                        CoreDamageTypes.None, DamageCategory.Unstoppable, true);
                    bpDrNearDeathDamaged = true;
                }
                catch (Exception error) { BpDrHarness("real HealthHaver.ApplyDamage (near death) failed: " + error.GetType().Name); }
            }
            yield return BpDrWaitFor("near-death-flag", delegate { return bpDrController != null && bpDrController.IsNearDeath; }, 20f);
            if (bpDrController != null && bpDrController.IsNearDeath)
            {
                bpDrNearDeathSeen = true;
                bpDrNearDeathTriggerFrame = Time.frameCount;
            }
            yield return BpDrWaitFor("near-death-transition", delegate {
                return bpDrHealth != null && bpDrHealth.minimumHealth <= 0.001f
                    && (bpDrController == null || !bpDrController.IsTransitioning);
            }, 30f);
            bpDrNearDeathMinHealthAfter = bpDrHealth == null ? -1f : bpDrHealth.minimumHealth;
            bpDrNearDeathCollidersAfter = bpDrHealth == null || bpDrHealth.DamageableColliders == null
                ? -1 : bpDrHealth.DamageableColliders.Count;
            try { bpDrNearDeathAmbientAfter = RenderSettings.ambientLight.r; } catch (Exception) { bpDrNearDeathAmbientAfter = -1f; }
            yield return BpDrWaitFor("near-death-weak", delegate {
                return BpDrNearDeathState() == 3 && bpDrHealth != null && bpDrHealth.IsVulnerable;
            }, 120f);
            if (BpDrNearDeathState() == 3 && bpDrHealth != null && bpDrHealth.IsVulnerable)
                bpDrNearDeathKillWindow = true;
        }
        yield return BpDrStageBarrier("near-death");
        yield return BpDrCapture("near-death");
        bpDrSampling = false;
        BpDrValidateNearDeath();
    }

    private IEnumerator BpDrCaseDeath()
    {
        bpDrPhase = "death";
        bpDrCaseStartedAt = Time.realtimeSinceStartup;
        bpDrSampling = true;
        if (role == "A")
        {
            try { bpDrVfxChildrenBeforeDeath = SpawnManager.Instance == null || SpawnManager.Instance.VFX == null ? -1 : SpawnManager.Instance.VFX.childCount; }
            catch (Exception) { bpDrVfxChildrenBeforeDeath = -1; }
            if (bpDrHealth != null && !bpDrHealth.IsDead)
            {
                yield return BpDrWaitFor("death-kill-window", delegate {
                    return bpDrHealth != null && !bpDrHealth.IsDead
                        && bpDrHealth.IsVulnerable && BpDrNearDeathState() == 3;
                }, 180f);
                if (bpDrHealth != null && !bpDrHealth.IsDead && bpDrHealth.IsVulnerable)
                {
                    try
                    {
                        float amount = bpDrHealth.GetCurrentHealth() + bpDrHealth.Armor + 100000f;
                        bpDrHealth.ApplyDamage(amount, Vector2.right, "etgm-dragun-presentation",
                            CoreDamageTypes.None, DamageCategory.Unstoppable, true);
                        bpDrKilled = true;
                        bpDrDeathFrame = Time.frameCount;
                    }
                    catch (Exception error) { BpDrHarness("real HealthHaver.ApplyDamage (death) failed: " + error.GetType().Name); }
                }
                else BpDrUnobserved("death", "the native Weak (vulnerable) window",
                    "no HealthHaver-vulnerable Weak window opened inside 180 s; the death entry was not reached");
            }
            yield return BpDrWaitFor("death-dead", delegate { return bpDrHealth == null || bpDrHealth.IsDead; }, 20f);
            if (bpDrHealth != null && bpDrHealth.IsDead) bpDrDeadSeen = true;
            yield return BpDrWaitFor("death-show", delegate {
                return BpDrCaseClock() >= 14f || bpDrActor == null || bpDrActor.gameObject == null
                    || !bpDrActor.gameObject.activeInHierarchy;
            }, 20f);
            yield return BpDrWaitFor("death-settle", delegate { return BpDrCaseClock() >= 1f; }, 4f);
            BpDrSnapshotDeathEnd();
            BpDrRestoreDeathSideEffects();
        }
        yield return BpDrStageBarrier("death");
        yield return BpDrCapture("death");
        bpDrSampling = false;
        BpDrValidateDeath();
    }

    private void BpDrRestoreDeathSideEffects()
    {
        // The native epilogue needs a DraGunRoomPlaceable the frozen arena does not carry
        // (decompiled/DraGunDeathController.cs:121). It aborts before its own input/UI cleanup; the driver
        // records the leftovers and restores them so the rest of the window and the peer barrier can finish.
        // Nothing here is presented as product behaviour.
        try { bpDrInputOverrideLeft = bpDrPlayer != null && bpDrPlayer.IsInputOverridden; } catch (Exception) { }
        try { bpDrPreventPausingLeft = GameManager.Instance != null && GameManager.Instance.PreventPausing; } catch (Exception) { }
        if (bpDrInputOverrideLeft)
        {
            try { bpDrPlayer.ClearInputOverride("DraGunDeathController"); bpDrInputOverrideClearedByDriver = true; } catch (Exception) { }
        }
        if (bpDrPreventPausingLeft)
        {
            try { GameManager.Instance.PreventPausing = false; bpDrPreventPausingRestoredByDriver = true; } catch (Exception) { }
        }
        try
        {
            if (GameUIRoot.Instance != null)
            {
                GameUIRoot.Instance.ShowCoreUI("dragun");
                GameUIRoot.Instance.ToggleLowerPanels(true, false, "dragun");
                bpDrUiRestoredByDriver = true;
            }
        }
        catch (Exception) { }
        bpDrDraGunKilled = BpDrRoomKilledFlag();
        bpDrBridgeExtended = BpDrBridgeExtendedFlag();
        bpDrActorPresentAtEnd = bpDrActor != null && bpDrActor.gameObject != null && bpDrActor.gameObject.activeInHierarchy;
        try { bpDrDeathBonesDelta = bpDrVfxChildrenBeforeDeath < 0 || SpawnManager.Instance == null
            || SpawnManager.Instance.VFX == null ? -1 : SpawnManager.Instance.VFX.childCount - bpDrVfxChildrenBeforeDeath; }
        catch (Exception) { bpDrDeathBonesDelta = -1; }
    }

    // ---------------------------------------------------------------- waits, barriers, captures
    private IEnumerator BpDrWaitFor(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate())
        {
            if (Time.realtimeSinceStartup >= until)
            {
                BpDrUnobserved("harness", label, "bounded wait expired after "
                    + seconds.ToString("0", CultureInfo.InvariantCulture) + " s");
                yield break;
            }
            yield return null;
        }
    }

    private IEnumerator BpDrStageBarrier(string label)
    {
        string line = role + "\t" + label + "\t" + Time.frameCount + "\t"
            + Time.realtimeSinceStartup.ToString("R", CultureInfo.InvariantCulture) + "\n";
        try { File.AppendAllText(Path.Combine(output, "dragun-stages.tsv"), line); } catch (Exception) { }
        Log("DRAGUN-STAGE " + role + " " + label + " frame=" + Time.frameCount);
        yield return Barrier("dragun-" + label);
    }

    private IEnumerator BpDrCapture(string name)
    {
        yield return WaitForPhotoFrame("dragun-" + name);
        try { CaptureProbeScreenshot(Path.Combine(output, "dragun-" + name + ".png")); }
        catch (Exception error) { BpDrUnobserved("harness", "screenshot " + name, error.GetType().Name); }
    }

    // ---------------------------------------------------------------- per-frame sampling
    private void ObserveBossPresentationDragunFrame()
    {
        if (!bpDrRunning) return;
        if (role == "A") BpDrSampleHost();
        else BpDrSampleClient();
    }

    private void BpDrSampleHost()
    {
        BpDrRow row = new BpDrRow();
        row.frame = Time.frameCount;
        row.seconds = Time.realtimeSinceStartup - bpDrStartedAt;
        row.phase = bpDrPhase;
        if (bpDrActor != null)
        {
            row.body = BpDrBodyOn() ? 1 : 0;
            row.shadow = BpDrShadowOn() ? 1 : 0;
            row.neck = BpDrActive(bpDrNeck) ? 1 : 0;
            row.wings = BpDrActive(bpDrWings) ? 1 : 0;
            row.armLeft = BpDrActive(bpDrLeftArm) ? 1 : 0;
            row.armRight = BpDrActive(bpDrRightArm) ? 1 : 0;
            row.introDummy = BpDrAnimatorActive(bpDrIntroDummy) ? 1 : 0;
            row.transitionDummy = BpDrAnimatorActive(bpDrTransitionDummy) ? 1 : 0;
            row.deathDummy = BpDrAnimatorActive(bpDrDeathDummy) ? 1 : 0;
            row.introClip = BpDrClipName(bpDrIntroDummy);
            row.transitionClip = BpDrClipName(bpDrTransitionDummy);
            row.deathClip = BpDrClipName(bpDrDeathDummy);
            row.introDummyId = BpDrAnimatorSpriteId(bpDrIntroDummy);
            row.transitionDummyId = BpDrAnimatorSpriteId(bpDrTransitionDummy);
            row.nearDeath = bpDrController != null && bpDrController.IsNearDeath ? 1 : 0;
            row.vulnerable = bpDrHealth != null && bpDrHealth.IsVulnerable ? 1 : 0;
            row.state = BpDrNearDeathState();
            // Read the live materials each frame: DragunCracktonMap and the death ramp assign a new
            // renderer.material instance, so a reference cached at bind time would never move again.
            row.crackChar = BpDrMaterialFloat(BpDrSpriteMaterial(bpDrActor.sprite), "_CharAmount");
            float bodyCrack = BpDrMaterialFloat(BpDrSpriteMaterial(bpDrActor.sprite), "_CrackAmount");
            float deathCrack = bpDrDeathDummy == null ? -1f
                : BpDrMaterialFloat(BpDrRendererMaterial(bpDrDeathDummy.GetComponent<Renderer>()), "_CrackAmount");
            row.crackAmount = Math.Max(bodyCrack, deathCrack);
            row.crackColorR = bpDrDeathDummy == null ? -1f
                : BpDrMaterialColorR(BpDrRendererMaterial(bpDrDeathDummy.GetComponent<Renderer>()), "_CrackBaseColor");
        }
        row.running = BpDrIntroRunning() ? 1 : 0;
        row.bossIntro = GameManager.HasInstance && GameManager.IsBossIntro ? 1 : 0;
        row.camZoom = BpDrCameraZoom();
        row.fade = BpDrFade();
        row.ambient = BpDrAmbientLight();
        if (bpDrHostRows.Count < BpDrMaxSamples) bpDrHostRows.Add(row);
        else bpDrSampleDrops++;
        if (!bpDrSampling) return;
        string phase = bpDrPhase;
        if (phase == "intro") BpDrAccumulateIntroHost(row);
        else if (phase == "combat") BpDrAccumulateCombatHost(row);
        else if (phase == "near-death") BpDrAccumulateNearDeathHost(row);
        else if (phase == "death") BpDrAccumulateDeathHost(row);
    }

    private void BpDrSampleClient()
    {
        BpDrRow row = new BpDrRow();
        row.frame = Time.frameCount;
        row.seconds = Time.realtimeSinceStartup - bpDrStartedAt;
        row.phase = bpDrPhase;
        object clientEntry = BpDrClientEntry();
        if (clientEntry != null)
        {
            bpDrClientEntrySeen = true;
            AIActor entryActor = Member<AIActor>(clientEntry, "actor");
            if (entryActor != null && !entryActor.IsGone)
            {
                bpDrClientActorSeen = true;
                if (bpDrReplica == null || bpDrReplica.IsGone) bpDrReplica = entryActor;
            }
            try { row.entryVisible = Member<bool>(clientEntry, "visible") ? 1 : 0; } catch (Exception) { row.entryVisible = -1; }
            try { row.running = Member<bool>(clientEntry, "inactive") ? 0 : 1; } catch (Exception) { }
        }
        // The replica body renderer is the exact surface 0x70 writes (src/EtgMultiplayerBosses.cs:465); the
        // EnemyState.visible field belongs to the pose lane and never carries the boss body bit.
        row.body = bpDrReplica != null && !bpDrReplica.IsGone && BpDrBodyOn(bpDrReplica) ? 1 : 0;
        row.introDummyId = BpDrClientChildSpriteId("IntroDummy");
        row.transitionDummyId = BpDrClientChildSpriteId("TransitionDummy");
        row.camZoom = BpDrCameraZoom();
        row.fade = BpDrFade();
        row.ambient = BpDrAmbientLight();
        BpDrSampleClientChannels(row);
        if (bpDrClientRows.Count < BpDrMaxSamples) bpDrClientRows.Add(row);
        else bpDrSampleDrops++;
        if (!bpDrSampling) return;
        string phase = bpDrPhase;
        if (phase == "intro") BpDrAccumulateIntroClient(row);
        else if (phase == "combat") BpDrAccumulateCombatClient(row);
        else if (phase == "near-death") BpDrAccumulateNearDeathClient(row);
        else if (phase == "death") BpDrAccumulateDeathClient(row);
    }

    private void BpDrSampleClientChannels(BpDrRow row)
    {
        row.clientStreams = 0; row.clientParts = 0; row.clientChildren = 0;
        row.clientDeathView = 0; row.clientBridge = 0;
        try
        {
            IDictionary streams = BpDrFieldDictionary(BpDrIntroStreamsField);
            if (streams != null)
            {
                row.clientStreams = streams.Count;
                foreach (DictionaryEntry entry in streams)
                {
                    object frame = Member<object>(entry.Value, "Frame");
                    if (frame == null) continue;
                    Array parts = Member<Array>(frame, "Parts");
                    if (parts == null) continue;
                    row.clientParts = Math.Max(row.clientParts, parts.Length);
                }
            }
        }
        catch (Exception) { }
        try
        {
            // 0xAD children are applied per view inside the product's own map, keyed by the wire id;
            // the map is valid even when the client replica has no AIActor (window w2 logged
            // "boss children mapped id=0 ... count=29 valid=True" while every actor-based cell stayed 0).
            row.clientChildren = BpDrClientChildParts(bpDrClientEntryId >= 0 ? bpDrClientEntryId : BpDrClientId());
        }
        catch (Exception) { }
        try { row.clientDeathView = BpDrDeathViewPresent() ? 1 : 0; } catch (Exception) { }
        try { row.clientBridge = BpDrBridgeTerminal() ? 1 : 0; } catch (Exception) { }
    }

    // ---------------------------------------------------------------- accumulators (host)
    private void BpDrAccumulateIntroHost(BpDrRow row)
    {
        if (row.running == 1) bpDrIntroRunningSeen = true;
        if (row.bossIntro == 1) bpDrIntroBossFlagFrames++;
        if (row.body == 0) bpDrIntroBodyHiddenFrames++;
        if (row.neck == 0 && row.wings == 0 && row.armLeft == 0 && row.armRight == 0) bpDrIntroLimbsHiddenFrames++;
        if (row.introDummy == 1 && row.introClip == "intro") bpDrIntroDummyIntroSeen = true;
        if (row.introDummy == 1)
        {
            bpDrIntroDummyOnFrames++;
            if (row.introDummyId >= 0) bpDrIntroDummyIds.Add(row.introDummyId);
        }
        if (row.transitionClip == "roar") bpDrTransitionRoarSeen = true;
        if (row.transitionClip == "idle") bpDrTransitionIdleSeen = true;
        if (row.camZoom > bpDrIntroCameraZoomMax) bpDrIntroCameraZoomMax = row.camZoom;
        if (row.camZoom >= 0f && row.camZoom < bpDrIntroCameraZoomMin) bpDrIntroCameraZoomMin = row.camZoom;
        // RunEmbers is the only writer of UseInvariantTime: observing it proves the native ember route
        // resolved its placeable without fabricating any ember particle.
        try { if (bpDrPlaceable != null && bpDrPlaceable.UseInvariantTime) bpDrPlaceableInvariantSeen = true; }
        catch (Exception) { }
        try
        {
            if (GameManager.Instance != null && GameManager.Instance.MainCameraController != null
                && GameManager.Instance.MainCameraController.ManualControl) bpDrIntroCameraManualFrames++;
        }
        catch (Exception) { }
        int phase = BpDrIntroPhase();
        if (phase >= 0)
        {
            if (bpDrIntroGenPhaseFirst < 0) bpDrIntroGenPhaseFirst = phase;
            bpDrIntroGenPhaseLast = phase;
        }
    }

    private void BpDrSnapshotIntroEnd()
    {
        bpDrIntroEndBodyOn = BpDrBodyOn() ? 1 : 0;
        int limbs = 0;
        if (BpDrActive(bpDrNeck)) limbs++;
        if (BpDrActive(bpDrWings)) limbs++;
        if (BpDrActive(bpDrLeftArm)) limbs++;
        if (BpDrActive(bpDrRightArm)) limbs++;
        bpDrIntroEndLimbsOn = limbs;
        bpDrIntroCameraZoomAfter = BpDrCameraZoom();
        try { bpDrPlaceableInvariantAfter = bpDrPlaceable != null && bpDrPlaceable.UseInvariantTime; }
        catch (Exception) { bpDrPlaceableInvariantAfter = false; }
        try { bpDrPitBlockedAfterIntro = BpDrCountBlockedPitCells(); } catch (Exception) { bpDrPitBlockedAfterIntro = -1; }
    }

    private void BpDrAccumulateCombatHost(BpDrRow row)
    {
        if (row.body == 1) bpDrCombatBodyFrames++;
        if (row.neck == 1 && row.wings == 1 && row.armLeft == 1 && row.armRight == 1) bpDrCombatLimbsFrames++;
        if (row.shadow == 1) bpDrCombatShadowFrames++;
        if (row.camZoom > bpDrCombatZoomMax) bpDrCombatZoomMax = row.camZoom;
        if (bpDrHead != null && bpDrHead.TargetX.HasValue && bpDrPlayer != null)
        {
            float delta = Math.Abs(bpDrHead.TargetX.Value - bpDrPlayer.specRigidbody.UnitCenter.x);
            if (delta > bpDrHeadDeltaMax) bpDrHeadDeltaMax = delta;
            if (delta <= BpDrHeadTolerance) bpDrHeadTrackFrames++;
        }
        try
        {
            if (bpDrPlayer != null && bpDrPlayer.specRigidbody != null
                && bpDrPlayer.specRigidbody.MovementRestrictor != null) bpDrMotionRestrictorFrames++;
        }
        catch (Exception) { }
        if (bpDrController != null && bpDrController.SpotlightEnabled) bpDrSpotlightFrames++;
        Material caustics = bpDrController == null ? null : bpDrController.PitCausticsMaterial;
        bpDrCausticPower = BpDrMaterialFloat(caustics, "_LightCausticPower");
        bpDrCausticMax = BpDrMaterialFloat(caustics, "_ValueMaximum");
        bpDrCausticMin = BpDrMaterialFloat(caustics, "_ValueMinimum");
        if (row.crackAmount >= 0f) bpDrCombatCrackAmount = row.crackAmount;
        if (bpDrCombatChildParts == 0) bpDrCombatChildParts = BpDrHostChildParts();
    }

    private void BpDrAccumulateNearDeathHost(BpDrRow row)
    {
        if (row.nearDeath == 1) bpDrNearDeathSeen = true;
        if (row.state >= 0) bpDrNearDeathStateMask |= 1 << Math.Min(8, row.state);
        if (row.state == 3) bpDrNearDeathWeakFrames++;
        if (row.vulnerable == 1) bpDrNearDeathVulnerableFrames++;
        if (bpDrController != null && bpDrController.IsTransitioning) bpDrNearDeathTransitionFrames++;
        if (row.body == 0) bpDrNearDeathBodyHiddenFrames++;
        // The authored conversion plays "blank" and then deactivates the dummy in the same frame, so the
        // clip name must be recorded even while the dummy is already off.
        if (!String.IsNullOrEmpty(row.transitionClip) && row.transitionClip != "-")
            bpDrNearDeathClips.Add(row.transitionClip);
        if (row.crackChar > bpDrNearDeathCrackCharMax) bpDrNearDeathCrackCharMax = row.crackChar;
        if (row.crackAmount > bpDrNearDeathCrackAmountMax) bpDrNearDeathCrackAmountMax = row.crackAmount;
        if (bpDrHead != null && bpDrHead.OverrideDesiredPosition.HasValue) bpDrNearDeathHeadOverrideFrames++;
    }

    private void BpDrAccumulateDeathHost(BpDrRow row)
    {
        if (row.deathClip == "die") bpDrDeathDummyDieSeen = true;
        try
        {
            if (bpDrActor != null && bpDrActor.aiAnimator != null && bpDrActor.aiAnimator.IsPlaying("heart_burst"))
                bpDrHeartBurstSeen = true;
        }
        catch (Exception) { }
        if (row.body == 0) bpDrDeathRenderersOffFrames++;
        if (bpDrController != null && bpDrController.IsTransitioning) bpDrDeathTransitionFrames++;
        if (row.crackAmount > bpDrDeathCrackAmountMax) bpDrDeathCrackAmountMax = row.crackAmount;
        if (row.crackColorR >= 0f)
        {
            if (bpDrDeathCrackColorInitial < 0f) bpDrDeathCrackColorInitial = row.crackColorR;
            else if (Math.Abs(row.crackColorR - bpDrDeathCrackColorInitial) > 0.05f) bpDrCrackColorChanged = true;
            if (row.crackColorR > bpDrDeathCrackColorMax) bpDrDeathCrackColorMax = row.crackColorR;
        }
        if (row.fade >= 0f && row.fade < bpDrDeathFadeMin) bpDrDeathFadeMin = row.fade;
    }

    private void BpDrSnapshotDeathEnd()
    {
        float zoom = BpDrCameraZoom();
        bool locked = false;
        try
        {
            locked = GameManager.Instance != null && GameManager.Instance.MainCameraController != null
                && GameManager.Instance.MainCameraController.LockToRoom;
        }
        catch (Exception) { }
        bpDrDeathCameraRestored = zoom >= 0f && Math.Abs(zoom - 1f) <= 0.05f && !locked;
        try { bpDrDeathPitRestored = bpDrPitCells <= 0 || BpDrCountBlockedPitCells() == 0; }
        catch (Exception) { bpDrDeathPitRestored = false; }
    }

    // ---------------------------------------------------------------- accumulators (client)
    private void BpDrAccumulateIntroClient(BpDrRow row)
    {
        bpDrClientIntroFrames++;
        if (row.clientStreams > bpDrClientIntroStreamsMax) bpDrClientIntroStreamsMax = row.clientStreams;
        if (row.clientParts > bpDrClientIntroPartsMax) bpDrClientIntroPartsMax = row.clientParts;
        if (row.body == 1) bpDrClientIntroBodyFrames++;
        if (row.body == 0 && bpDrReplica != null && !bpDrReplica.IsGone) bpDrClientIntroBodyOffFrames++;
        if (row.introDummyId >= 0)
        {
            bpDrClientIntroDummyOnFrames++;
            bpDrClientIntroDummyIds.Add(row.introDummyId);
        }
        if (row.running == 1) bpDrClientIntroRunningFrames++;
        if (row.camZoom > bpDrClientIntroZoomMax) bpDrClientIntroZoomMax = row.camZoom;
        if (row.camZoom >= 0f && row.camZoom < bpDrClientIntroZoomMin) bpDrClientIntroZoomMin = row.camZoom;
        if (row.clientChildren > bpDrClientChildrenMax) bpDrClientChildrenMax = row.clientChildren;
        try
        {
            IDictionary streams = BpDrFieldDictionary(BpDrIntroStreamsField);
            if (streams == null) return;
            foreach (DictionaryEntry entry in streams)
            {
                object frame = Member<object>(entry.Value, "Frame");
                if (frame == null) continue;
                Array parts = Member<Array>(frame, "Parts");
                if (parts == null) continue;
                int visible = 0, particles = 0;
                for (int i = 0; i < parts.Length; i++)
                {
                    object part = parts.GetValue(i);
                    if (part == null) continue;
                    byte flags = Member<byte>(part, "Flags");
                    byte kind = Member<byte>(part, "Kind");
                    if ((flags & 1) != 0) visible++;
                    if (kind == 1) particles++;
                }
                if (visible > bpDrClientIntroVisibleMax) bpDrClientIntroVisibleMax = visible;
                if (particles > bpDrClientIntroParticleMax) bpDrClientIntroParticleMax = particles;
                if (Member<bool>(frame, "Ended")) bpDrClientIntroEnded = 1;
            }
        }
        catch (Exception) { }
    }

    private void BpDrAccumulateCombatClient(BpDrRow row)
    {
        bpDrClientCombatFrames++;
        if (row.body == 1) bpDrClientCombatBodyFrames++;
        if (row.clientChildren > bpDrClientChildrenMax) bpDrClientChildrenMax = row.clientChildren;
        if (row.clientChildren > 0) bpDrClientChildrenParts = row.clientChildren;
        float crack = BpDrReplicaCrack();
        if (crack > bpDrClientCrackMax) bpDrClientCrackMax = crack;
        if (bpDrClientPaths.Length < 2000) BpDrAppendChildPaths();
    }

    private void BpDrAccumulateNearDeathClient(BpDrRow row)
    {
        if (row.body == 0) bpDrClientNearDeathBodyOffFrames++;
        if (row.clientParts > 0) bpDrClientNearDeathDummyFrames++;
        float crack = BpDrReplicaCrack();
        if (crack > bpDrClientCrackMax) bpDrClientCrackMax = crack;
        // #92 G1: the near-death white flash and the crackton ambient lift ride 0xBB KindFade/KindAmbient.
        if (row.fade >= 0f && row.fade < bpDrClientNearDeathFadeMin) bpDrClientNearDeathFadeMin = row.fade;
        if (row.ambient >= 0f)
        {
            if (bpDrClientAmbientMin < 0f || row.ambient < bpDrClientAmbientMin) bpDrClientAmbientMin = row.ambient;
            if (row.ambient > bpDrClientAmbientMax) bpDrClientAmbientMax = row.ambient;
        }
    }

    private void BpDrAccumulateDeathClient(BpDrRow row)
    {
        if (row.body == 1) bpDrClientDeathBodyFrames++;
        if (row.clientChildren > bpDrClientDeathChildren) bpDrClientDeathChildren = row.clientChildren;
        if (row.clientDeathView == 1) bpDrClientDeathViewSeen = 1;
        if (row.clientBridge == 1) bpDrClientBridgeSeen = 1;
        try { if (BpDrRetirementPresent()) bpDrClientRetirementSeen = 1; } catch (Exception) { }
    }

    // ---------------------------------------------------------------- client replica helpers
    private int BpDrClientId()
    {
        // The wire id is shared by the 0xBB lane and the 0xAD child map; the first id either table
        // exposes is the boss this fixture spawned (the arena has no other enemy of that shape).
        try
        {
            IDictionary streams = BpDrFieldDictionary(BpDrIntroStreamsField);
            if (streams != null)
                foreach (DictionaryEntry entry in streams)
                    if (entry.Key is int && (int)entry.Key >= 0) return (int)entry.Key;
            IDictionary children = BpDrFieldDictionary(BpDrChildrenField);
            if (children != null)
                foreach (DictionaryEntry entry in children)
                    if (entry.Key is int && (int)entry.Key >= 0) return (int)entry.Key;
        }
        catch (Exception) { }
        return -1;
    }

    private object BpDrClientEntry()
    {
        if (bpDrClientEntryId < 0) bpDrClientEntryId = BpDrClientId();
        if (bpDrClientEntryId < 0) return null;
        IDictionary states = BpDrEnemyStates();
        if (states == null || !states.Contains(bpDrClientEntryId)) return null;
        return states[bpDrClientEntryId];
    }

    private int BpDrClientChildParts(int id)
    {
        if (id < 0) return 0;
        try
        {
            IDictionary children = BpDrFieldDictionary(BpDrChildrenField);
            if (children == null || !children.Contains(id)) return 0;
            IDictionary parts = Member<IDictionary>(children[id], "parts");
            return parts == null ? 0 : parts.Count;
        }
        catch (Exception) { return 0; }
    }

    private void BpDrResolveReplica()
    {
        IDictionary states = BpDrEnemyStates();
        if (states == null) return;
        // The peer holds several records carrying the Dragun guid. t8 measured what they are: the
        // product samples every one of them (BOSS-ANIM id=25/27/37/50) and exactly one is drawn -
        // id=27, bodyOn=1 in 167 of 194 samples with sprites 57/58/59 - while the others sit at
        // bodyOn=0 flags=0 phase=0 for the whole window. A meter that takes "the first record with
        // a matching guid" therefore reports body=0 whatever the peer really shows (five windows,
        // 920 samples, body=1 never once, while BOSS-ANIM said bodyOn=1 throughout).
        //
        // Candidate set = the ids the product is actually sending frames for (`bossFrames` keys,
        // src/EtgMultiplayerBosses.cs:610-625). Within it, prefer a drawn body. Keep the current
        // pick while it stays drawn so a reading cannot jump between records mid-window.
        List<int> candidates = BpDrReplicaCandidates(states);
        AIActor current = bpDrReplicaKey >= 0 && candidates.Contains(bpDrReplicaKey)
            ? Member<AIActor>(states[bpDrReplicaKey], "actor") : null;
        if (current != null && !current.IsGone && BpDrBodyOn(current))
        {
            bpDrReplica = current;
            return;
        }
        for (int i = 0; i < candidates.Count; i++)
        {
            AIActor candidate = Member<AIActor>(states[candidates[i]], "actor");
            if (candidate == null || candidate.IsGone || !BpDrBodyOn(candidate)) continue;
            bpDrReplicaKey = candidates[i];
            bpDrReplica = candidate;
            return;
        }
        if (current != null && !current.IsGone) { bpDrReplica = current; return; }
        if (candidates.Count > 0)
        {
            bpDrReplicaKey = candidates[0];
            bpDrReplica = Member<AIActor>(states[candidates[0]], "actor");
            return;
        }
        // The product has not published a frame yet (the first samples of a window). Pick a
        // deterministic record so the reading is reproducible; the pass above rebinds as soon as
        // frames arrive.
        AIActor fallback = null;
        int fallbackId = int.MaxValue;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Member<AIActor>(entry.Value, "actor");
            if (actor == null || actor.IsGone) continue;
            if (BpDrGuidKnown && actor.EnemyGuid != bpDrGuid) continue;
            if (!BpDrGuidKnown && !BpDrLooksLikeDragun(actor)) continue;
            int key = entry.Key is int ? (int)entry.Key : fallbackId;
            if (BpDrBodyOn(actor)) { bpDrReplica = actor; return; }
            if (fallback == null || key < fallbackId) { fallback = actor; fallbackId = key; }
        }
        if (fallback != null) bpDrReplica = fallback;
    }

    // Wire ids the product is sampling this instant, sorted so the fallback pick is deterministic.
    private List<int> BpDrReplicaCandidates(IDictionary states)
    {
        List<int> candidates = new List<int>();
        IDictionary frames = BpDrBossFrames();
        if (frames == null) return candidates;
        foreach (DictionaryEntry frameEntry in frames)
        {
            if (!(frameEntry.Key is int)) continue;
            int id = (int)frameEntry.Key;
            if (!states.Contains(id)) continue;
            AIActor candidate = Member<AIActor>(states[id], "actor");
            if (candidate == null || candidate.IsGone) continue;
            if (BpDrGuidKnown && candidate.EnemyGuid != bpDrGuid) continue;
            if (!BpDrGuidKnown && !BpDrLooksLikeDragun(candidate)) continue;
            if (!candidates.Contains(id)) candidates.Add(id);
        }
        candidates.Sort();
        return candidates;
    }

    // The client never discovers the prefab, so it identifies its replica by the components the product
    // clones from the real AIActor: the same intro doer/controller, or the Dragun sprite collection.
    private static bool BpDrLooksLikeDragun(AIActor actor)
    {
        if (actor == null) return false;
        try
        {
            if (actor.GetComponent<DraGunIntroDoer>() != null) return true;
            if (actor.GetComponent<DraGunController>() != null) return true;
            if (actor.sprite != null && actor.sprite.Collection != null
                && !String.IsNullOrEmpty(actor.sprite.Collection.name)
                && actor.sprite.Collection.name.IndexOf("dragun", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        catch (Exception) { }
        return false;
    }

    private void BpDrAppendChildPaths()
    {
        try
        {
            IDictionary children = BpDrFieldDictionary(BpDrChildrenField);
            if (children == null) return;
            int id = bpDrClientEntryId >= 0 ? bpDrClientEntryId : BpDrClientId();
            if (id < 0 || !children.Contains(id)) return;
            IDictionary parts = Member<IDictionary>(children[id], "parts");
            if (parts == null) return;
            int written = 0;
            foreach (DictionaryEntry part in parts)
            {
                string path = Member<string>(part.Value, "path");
                if (String.IsNullOrEmpty(path)) continue;
                bpDrClientPaths.Append(path).Append(';');
                if (++written >= 24) break;
            }
        }
        catch (Exception) { }
    }

    private int BpDrHostChildParts()
    {
        if (bpDrActor == null) return 0;
        try { return bpDrActor.GetComponentsInChildren<tk2dBaseSprite>(true).Length; }
        catch (Exception) { return 0; }
    }

    // The 0xAD child map is keyed by wire id and carries one view per authored child, so the client can
    // report the exact sprite id its own IntroDummy/TransitionDummy view shows.
    private int BpDrClientChildSpriteId(string pathNeedle)
    {
        try
        {
            IDictionary children = BpDrFieldDictionary(BpDrChildrenField);
            if (children == null) return -1;
            int id = bpDrClientEntryId >= 0 ? bpDrClientEntryId : BpDrClientId();
            if (id < 0 || !children.Contains(id)) return -1;
            IDictionary parts = Member<IDictionary>(children[id], "parts");
            if (parts == null) return -1;
            foreach (DictionaryEntry part in parts)
            {
                string path = Member<string>(part.Value, "path");
                if (String.IsNullOrEmpty(path)) continue;
                if (path.IndexOf(pathNeedle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                tk2dBaseSprite sprite = Member<tk2dBaseSprite>(part.Value, "sprite");
                if (sprite != null) return sprite.spriteId;
                return Member<int>(part.Value, "spriteId");
            }
        }
        catch (Exception) { }
        return -1;
    }

    private static string BpDrIds(HashSet<int> ids)
    {
        List<int> sorted = new List<int>(ids);
        sorted.Sort();
        return String.Join(",", sorted.ConvertAll(v => v.ToString(CultureInfo.InvariantCulture)).ToArray());
    }

    private static int BpDrAnimatorSpriteId(tk2dSpriteAnimator animator)
    {
        try
        {
            if (animator == null) return -1;
            tk2dBaseSprite sprite = animator.GetComponent<tk2dBaseSprite>();
            return sprite == null ? -1 : sprite.spriteId;
        }
        catch (Exception) { return -1; }
    }

    private static float BpDrAmbientLight()
    {
        try { return RenderSettings.ambientLight.r; }
        catch (Exception) { return -1f; }
    }

    private float BpDrReplicaCrack()
    {
        // 0xAD applies _CharAmount/_CrackAmount to every child view's own material; the map is keyed by
        // wire id and is valid even when the client replica has no AIActor (window w2: children mapped=29
        // while every actor-based cell was 0).
        float best = -1f;
        try
        {
            IDictionary children = BpDrFieldDictionary(BpDrChildrenField);
            if (children == null) return best;
            int id = bpDrClientEntryId >= 0 ? bpDrClientEntryId : BpDrClientId();
            if (id < 0 || !children.Contains(id)) return best;
            IDictionary parts = Member<IDictionary>(children[id], "parts");
            if (parts == null) return best;
            foreach (DictionaryEntry part in parts)
            {
                float value = BpDrMaterialFloat(Member<Material>(part.Value, "material"), "_CrackAmount");
                if (value > best) best = value;
            }
        }
        catch (Exception) { }
        return best;
    }

    // ---------------------------------------------------------------- channels through reflection
    private IDictionary BpDrFieldDictionary(FieldInfo field)
    {
        if (field == null || mod == null) return null;
        return field.GetValue(mod) as IDictionary;
    }

    private IDictionary BpDrEnemyStates() { return BpDrFieldDictionary(BpDrEnemyStatesField); }

    // The product binds its own body reading to `enemyStates[frame.id]` (src/EtgMultiplayerBosses.cs:614-625):
    // for each boss frame key it looks that key up and samples `state.actor`. A meter that picks any
    // other record carrying the same guid can report body=0 while the product reports bodyOn=1 for a
    // different object with identical identity - an unfalsifiable mismatch (issue 92: five windows,
    // 920 peer samples, body=1 never once, while BOSS-ANIM said bodyOn=1 throughout).
    private IDictionary BpDrBossFrames() { return BpDrFieldDictionary(BpDrBossFramesField); }

    // The peer's visible Boss body can come from two places: the replica actor's own sprite, or the
    // staged intro sprite the product creates per wire id (`bossIntroSprites`, written at
    // src/EtgMultiplayerBosses.cs:797 from `frame.flags & 16`). A meter that only reads the actor
    // reports "body 0" while the picture clearly shows the Boss, because the drawn object is the
    // staged one (issue 92 t12: rendererEnabled=0 on the actor while the client image shows the
    // High Dragun silhouette).
    private IDictionary BpDrIntroSprites() { return BpDrFieldDictionary(BpDrIntroSpritesField); }

    private bool BpDrDeathViewPresent()
    {
        if (BpDrDeathViewField == null || mod == null) return false;
        return BpDrDeathViewField.GetValue(mod) != null;
    }

    private bool BpDrBridgeTerminal()
    {
        IDictionary states = BpDrFieldDictionary(BpDrEnvironmentField);
        if (states == null) return false;
        foreach (DictionaryEntry entry in states)
        {
            try
            {
                byte kind = Member<byte>(entry.Value, "kind");
                bool terminal = Member<bool>(entry.Value, "terminalTrigger");
                if (kind == 7 && terminal) return true;
            }
            catch (Exception) { }
        }
        return false;
    }

    private bool BpDrRetirementPresent()
    {
        IDictionary retirements = BpDrFieldDictionary(BpDrRetirementsField);
        if (retirements == null || bpDrReplica == null) return false;
        foreach (DictionaryEntry entry in retirements)
        {
            AIActor actor = Member<AIActor>(entry.Value, "actor");
            if (actor != null && actor == bpDrReplica) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- native field readers
    private bool BpDrIntroRunning()
    {
        if (bpDrIntro == null || BpDrIntroRunningField == null) return false;
        try { return Convert.ToBoolean(BpDrIntroRunningField.GetValue(bpDrIntro), CultureInfo.InvariantCulture); }
        catch (Exception) { return false; }
    }

    private int BpDrIntroPhase()
    {
        if (bpDrIntro == null || BpDrIntroPhaseField == null) return -1;
        try { return Convert.ToInt32(BpDrIntroPhaseField.GetValue(bpDrIntro), CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    private int BpDrNearDeathState()
    {
        if (bpDrNearDeath == null || BpDrNearDeathStateField == null) return -1;
        try { return Convert.ToInt32(BpDrNearDeathStateField.GetValue(bpDrNearDeath), CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    private bool BpDrBodyOn() { return BpDrBodyOn(bpDrActor); }

    private static bool BpDrBodyOn(AIActor actor)
    {
        return actor != null && actor.sprite != null && actor.sprite.renderer != null
            && actor.sprite.renderer.enabled;
    }

    // The peer draws the Dragun body through the 0xAD child mirror, not through the replica actor's
    // own renderer. `BossChildSources` keeps `actor.sprite` in the part map whenever the actor has a
    // DragunCracktonMap (src/EtgMultiplayerBossChildren.cs:310), and the receiver then turns the
    // ORIGINAL off (`part.source.renderer.enabled = false`, :622) while drawing its own
    // `EtgmBossChild_*` sprite (:640). So on the authority `actor.sprite.renderer.enabled` is the body
    // reading, and on the peer the same question has to be asked of the mirror part that stands in
    // for it - otherwise the meter reports body=0 for a Boss the screenshot clearly shows
    // (issue 92 t12/t13: body=0 for 320/320 samples with the High Dragun visible on screen).
    private bool BpDrBodyDrawn(AIActor actor)
    {
        if (BpDrBodyOn(actor)) return true;
        if (bpDrReplicaKey < 0) return false;
        IDictionary children = BpDrFieldDictionary(BpDrChildrenField);
        if (children == null || !children.Contains(bpDrReplicaKey)) return false;
        IDictionary parts = Member<IDictionary>(children[bpDrReplicaKey], "parts");
        if (parts == null) return false;
        foreach (DictionaryEntry part in parts)
        {
            // The body's own path is the actor root, so it is the empty path (or "$etgm-dragun/body/").
            string path = Member<string>(part.Value, "path");
            if (!String.IsNullOrEmpty(path) && path.IndexOf("body", StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            tk2dBaseSprite sprite = Member<tk2dBaseSprite>(part.Value, "sprite");
            if (sprite != null && sprite.renderer != null && sprite.renderer.enabled) return true;
        }
        return false;
    }

    // Resolve the actor exactly the way the product does - `bossFrames` key -> `enemyStates[key].actor`
    // - and report its body state, so a meter reading and a BOSS-ANIM line can be compared on the
    // same object instead of on "the record we happened to pick".
    private string BpDrProductActorDetail()
    {
        IDictionary states = BpDrEnemyStates();
        IDictionary frames = BpDrBossFrames();
        if (states == null || frames == null || bpDrReplicaKey < 0) return "unresolved(key=" + bpDrReplicaKey + ")";
        if (!frames.Contains(bpDrReplicaKey) || !states.Contains(bpDrReplicaKey))
            return "unresolved(absent key=" + bpDrReplicaKey + ")";
        AIActor actor = Member<AIActor>(states[bpDrReplicaKey], "actor");
        if (actor == null) return "unresolved(actor-null)";
        // The pose lane writes the same body renderer every tick
        // (`ApplyEnemyVisibility`: src/EtgMultiplayerMod.cs:2807-2813, called at :4035), so the body
        // state after a tick and the body state the boss lane left behind are different numbers.
        // Print the pose lane's own inputs so a body=0 can be attributed to that write instead of
        // guessed at.
        object state = states[bpDrReplicaKey];
        return "id=" + bpDrReplicaKey + " instanceId=" + actor.GetInstanceID()
            + " same=" + (ReferenceEquals(actor, bpDrReplica) ? "1" : "0")
            + " poseVisible=" + BpDrStateField(state, "visible")
            + " poseGone=" + BpDrStateField(state, "gone")
            + " introSprite=" + BpDrIntroSpriteDetail()
            + " mirrorBody=" + (BpDrBodyDrawn(actor) ? "1" : "0")
            + " " + BpDrBodyDetail(actor);
    }

    // What the product is drawing for this Boss on the peer, independent of the replica actor's own
    // renderer. Reported as present/absent plus sprite id so the reading can be compared with the
    // screenshot rather than with the actor field alone.
    private string BpDrIntroSpriteDetail()
    {
        IDictionary sprites = BpDrIntroSprites();
        if (sprites == null || bpDrReplicaKey < 0) return "none(key=" + bpDrReplicaKey + ")";
        object value;
        try { value = sprites[bpDrReplicaKey]; } catch (Exception) { return "unreadable"; }
        tk2dSprite sprite = value as tk2dSprite;
        if (sprite == null) return "absent";
        try
        {
            return "enabled=" + (sprite.renderer != null && sprite.renderer.enabled ? "1" : "0")
                + "/spriteId=" + sprite.spriteId.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception error) { return "unreadable(" + error.GetType().Name + ")"; }
    }

    private static string BpDrStateField(object state, string name)
    {
        if (state == null) return "?";
        try
        {
            System.Reflection.FieldInfo field = state.GetType().GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic);
            if (field == null) return "missing";
            object value = field.GetValue(state);
            if (value is bool) return ((bool)value) ? "1" : "0";
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }
        catch (Exception error) { return "unreadable(" + error.GetType().Name + ")"; }
    }

    private static string BpDrReplicaEvidence(AIActor actor)
    {
        if (actor == null) return "null";
        string evidence = "";
        try { if (actor.GetComponent<DraGunIntroDoer>() != null) evidence += "introDoer,"; } catch (Exception) { }
        try { if (actor.GetComponent<DraGunController>() != null) evidence += "controller,"; } catch (Exception) { }
        try
        {
            if (actor.sprite != null && actor.sprite.Collection != null
                && !String.IsNullOrEmpty(actor.sprite.Collection.name))
                evidence += "collection:" + actor.sprite.Collection.name + ",";
        }
        catch (Exception) { }
        return evidence.Length == 0 ? "none" : evidence.TrimEnd(',');
    }

    // Every condition that decides the body reading, so a false can be attributed to a cause.
    private static string BpDrBodyDetail(AIActor actor)
    {
        if (actor == null) return "actor-null";
        if (actor.sprite == null) return "sprite-null";
        if (actor.sprite.renderer == null) return "renderer-null";
        string text = "rendererEnabled=" + (actor.sprite.renderer.enabled ? "1" : "0");
        try { text += " spriteId=" + actor.sprite.spriteId.ToString(CultureInfo.InvariantCulture); } catch (Exception) { }
        try
        {
            tk2dSpriteAnimator animator = actor.sprite.GetComponent<tk2dSpriteAnimator>();
            text += " animator=" + (animator == null ? "null"
                : (animator.enabled ? "on" : "off") + "/clip=" + BpDrClipName(animator));
        }
        catch (Exception) { }
        return text;
    }


    private bool BpDrShadowOn()
    {
        if (bpDrActor == null || bpDrActor.ShadowObject == null) return false;
        tk2dSprite shadow = bpDrActor.ShadowObject.GetComponent<tk2dSprite>();
        return shadow != null && shadow.renderer != null && shadow.renderer.enabled;
    }

    private static bool BpDrActive(GameObject target)
    {
        return target != null && target.activeInHierarchy;
    }

    private static bool BpDrAnimatorActive(tk2dSpriteAnimator animator)
    {
        return animator != null && animator.gameObject != null && animator.gameObject.activeInHierarchy;
    }

    private static string BpDrClipName(tk2dSpriteAnimator animator)
    {
        if (animator == null) return "-";
        try { return animator.CurrentClip == null ? "-" : animator.CurrentClip.name; }
        catch (Exception) { return "?"; }
    }

    private static float BpDrCameraZoom()
    {
        try
        {
            if (GameManager.Instance == null || GameManager.Instance.MainCameraController == null) return -1f;
            return GameManager.Instance.MainCameraController.OverrideZoomScale;
        }
        catch (Exception) { return -1f; }
    }

    private static float BpDrFade()
    {
        try { return Pixelator.HasInstance ? Pixelator.Instance.fade : -1f; }
        catch (Exception) { return -1f; }
    }

    private static Material BpDrSpriteMaterial(tk2dBaseSprite sprite)
    {
        if (sprite == null || sprite.renderer == null) return null;
        return sprite.renderer.sharedMaterial;
    }

    private static Material BpDrRendererMaterial(Renderer renderer)
    {
        return renderer == null ? null : renderer.sharedMaterial;
    }

    private static float BpDrMaterialFloat(Material material, string name)
    {
        if (material == null || !material.HasProperty(name)) return -1f;
        try { return material.GetFloat(name); }
        catch (Exception) { return -1f; }
    }

    private static float BpDrMaterialColorR(Material material, string name)
    {
        if (material == null || !material.HasProperty(name)) return -1f;
        try { return material.GetColor(name).r; }
        catch (Exception) { return -1f; }
    }

    private int BpDrCountPitCells()
    {
        if (bpDrRoom == null || GameManager.Instance == null || GameManager.Instance.Dungeon == null
            || GameManager.Instance.Dungeon.data == null) return -1;
        IntVector2 min = bpDrRoom.area.basePosition;
        IntVector2 max = min + bpDrRoom.area.dimensions - IntVector2.One;
        int count = 0;
        for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            {
                CellData cell = GameManager.Instance.Dungeon.data[x, y];
                if (cell != null && cell.type == CellType.PIT) count++;
            }
        return count;
    }

    private int BpDrCountBlockedPitCells()
    {
        if (bpDrRoom == null || GameManager.Instance == null || GameManager.Instance.Dungeon == null
            || GameManager.Instance.Dungeon.data == null) return -1;
        IntVector2 min = bpDrRoom.area.basePosition;
        IntVector2 max = min + bpDrRoom.area.dimensions - IntVector2.One;
        int count = 0;
        for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            {
                CellData cell = GameManager.Instance.Dungeon.data[x, y];
                if (cell != null && cell.type == CellType.PIT && cell.IsPlayerInaccessible) count++;
            }
        return count;
    }

    private int BpDrCountRoomPlaceables()
    {
        try { return bpDrRoom == null ? -1 : bpDrRoom.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>().Count; }
        catch (Exception) { return -1; }
    }

    private bool BpDrRoomKilledFlag()
    {
        try
        {
            List<DraGunRoomPlaceable> found = bpDrRoom == null
                ? new List<DraGunRoomPlaceable>() : bpDrRoom.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>();
            for (int i = 0; i < found.Count; i++) if (found[i] != null && found[i].DraGunKilled) return true;
        }
        catch (Exception) { }
        return false;
    }

    private bool BpDrBridgeExtendedFlag()
    {
        try
        {
            List<DraGunRoomPlaceable> found = bpDrRoom == null
                ? new List<DraGunRoomPlaceable>() : bpDrRoom.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>();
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

    // ---------------------------------------------------------------- validation
    private void BpDrValidateIntro()
    {
        bool host = role == "A";
        if (host)
        {
            bpDrCaseCells["intro"] = ChancebulonObject(
                "triggerFrame", bpDrIntroTriggerFrame, "triggerSeconds", bpDrIntroTriggerSeconds,
                "runningSeen", bpDrIntroRunningSeen, "completed", bpDrIntroCompleted,
                "endFrame", bpDrIntroEndFrame, "endSeconds", bpDrIntroEndSeconds,
                "introDummyIntroSeen", bpDrIntroDummyIntroSeen,
                "transitionRoarSeen", bpDrTransitionRoarSeen, "transitionIdleSeen", bpDrTransitionIdleSeen,
                "bodyHiddenFrames", bpDrIntroBodyHiddenFrames, "limbsHiddenFrames", bpDrIntroLimbsHiddenFrames,
                "cameraZoomMax", bpDrIntroCameraZoomMax, "cameraZoomAfter", bpDrIntroCameraZoomAfter,
                "cameraManualFrames", bpDrIntroCameraManualFrames, "bossIntroFlagFrames", bpDrIntroBossFlagFrames,
                "genPhaseFirst", bpDrIntroGenPhaseFirst, "genPhaseLast", bpDrIntroGenPhaseLast,
                "endBodyOn", bpDrIntroEndBodyOn, "endLimbsOn", bpDrIntroEndLimbsOn,
                "pitCells", bpDrPitCells, "pitBlockedAfterIntro", bpDrPitBlockedAfterIntro,
                "roomPlaceableCount", bpDrRoomPlaceableCount, "placeableSpawnedByDriver", bpDrPlaceableSpawnedByDriver,
                 "placeableInvariantSeen", bpDrPlaceableInvariantSeen,
                 "placeableInvariantAfter", bpDrPlaceableInvariantAfter,
                 "cameraZoomMin", bpDrIntroCameraZoomMin,
                "introDummyIds", BpDrIds(bpDrIntroDummyIds), "introDummyOnFrames", bpDrIntroDummyOnFrames,
                "introRoomBoundByDriver", bpDrIntroRoomBoundByDriver,
                "engagementStagedByDriver", bpDrEngagementStagedByDriver);
            BpDrCheck("hostIntro", bpDrIntroTriggerFrame >= 0 && bpDrIntroRunningSeen,
                "the original GenericIntroDoer.TriggerSequence ran (frame " + bpDrIntroTriggerFrame + ")");
            BpDrCheck("hostIntro", bpDrIntroCompleted && bpDrIntroEndFrame >= bpDrIntroTriggerFrame,
                "the native entrance ran to completion (m_isRunning true -> false, frame " + bpDrIntroEndFrame + ")");
            BpDrCheck("hostIntro", bpDrIntroDummyIntroSeen,
                "the authored IntroDummy played its own 'intro' clip");
            BpDrCheck("hostIntro", bpDrTransitionRoarSeen,
                "the authored TransitionDummy played its own 'roar' clip");
            BpDrCheck("hostIntro", bpDrTransitionIdleSeen,
                "the authored TransitionDummy settled on its own 'idle' clip");
            BpDrCheck("hostIntro", bpDrIntroDummyIds.Count >= 2,
                "the authored IntroDummy advanced through at least two sprite ids: ids=" + BpDrIds(bpDrIntroDummyIds));
            BpDrCheck("hostIntro", bpDrIntroBodyHiddenFrames > 0,
                "the body renderer stayed hidden through the entrance: " + bpDrIntroBodyHiddenFrames + " frame(s)");
            BpDrCheck("hostIntro", bpDrIntroLimbsHiddenFrames > 0,
                "Neck/Wings/LeftArm/RightArm were all off through the entrance: " + bpDrIntroLimbsHiddenFrames + " frame(s)");
            // The arena camera starts at 1.0 and is driven to 0.75 by ModifyCamera(true), so the authored
            // value is the minimum reached inside the entrance window, not the maximum.
            BpDrCheck("hostIntro", bpDrIntroCameraZoomMin >= 0.70f && bpDrIntroCameraZoomMin <= 0.80f,
                "the original entrance camera reached its 0.75 zoom: min=" + BpDrNum(bpDrIntroCameraZoomMin)
                + " max=" + BpDrNum(bpDrIntroCameraZoomMax));
            BpDrCheck("hostIntro", bpDrIntroBossFlagFrames > 0,
                "GameManager.IsBossIntro was set by the original entrance: " + bpDrIntroBossFlagFrames + " frame(s)");
            BpDrCheck("hostIntro", bpDrIntroEndBodyOn == 1 && bpDrIntroEndLimbsOn == 4,
                "EndIntro restored the body and all four limbs: body=" + bpDrIntroEndBodyOn + " limbs=" + bpDrIntroEndLimbsOn);
            BpDrCheck("hostIntro", Math.Abs(bpDrIntroCameraZoomAfter - 0.75f) <= 0.05f,
                "the combat camera stayed at the original 0.75 override after the entrance: "
                + BpDrNum(bpDrIntroCameraZoomAfter));
            if (bpDrPitCells > 0)
                BpDrCheck("hostIntro", bpDrPitBlockedAfterIntro == bpDrPitCells,
                    "the native pit-tile block covered every pit cell: blocked=" + bpDrPitBlockedAfterIntro
                    + " of " + bpDrPitCells);
            else
                BpDrUnobserved("hostIntro", "pit tile blocking",
                    "the frozen arena has no PIT cell (pitCells=" + bpDrPitCells + "); blocking is recorded, not asserted");
            BpDrCheck("hostIntro", bpDrPlaceableSpawnedByDriver && bpDrRoomPlaceableCount >= 1,
                "the fixture staged the native DraGunRoomPlaceable the entrance indexes by [0]: count="
                + bpDrRoomPlaceableCount);
            BpDrCheck("hostIntro", bpDrPlaceableInvariantSeen,
                "DraGunIntroDoer.RunEmbers resolved the placeable and switched UseInvariantTime on");
            BpDrCheck("hostIntro", !bpDrPlaceableInvariantAfter,
                "RunEmbers restored UseInvariantTime once m_isFinished was set (after="
                + bpDrPlaceableInvariantAfter + ")");
        }
        else
        {
            bpDrCaseCells["intro"] = ChancebulonObject(
                "replicaSeen", bpDrReplica != null, "frameCount", bpDrClientIntroFrames,
                "streams", bpDrClientIntroStreamsMax, "partsMax", bpDrClientIntroPartsMax,
                "visibleMax", bpDrClientIntroVisibleMax, "particleMax", bpDrClientIntroParticleMax,
                "runningFrames", bpDrClientIntroRunningFrames, "bodyFrames", bpDrClientIntroBodyFrames,
                "bodyOffFrames", bpDrClientIntroBodyOffFrames,
                "zoomMax", bpDrClientIntroZoomMax, "zoomMin", bpDrClientIntroZoomMin,
                "introDummyIds", BpDrIds(bpDrClientIntroDummyIds),
                "introDummyOnFrames", bpDrClientIntroDummyOnFrames,
                "childrenMax", bpDrClientChildrenMax,
                "ended", bpDrClientIntroEnded, "entryId", bpDrClientEntryId,
                "entrySeen", bpDrClientEntrySeen, "actorSeen", bpDrClientActorSeen);
            if (!bpDrClientEntrySeen)
                BpDrUnobserved("clientIntro", "the client enemyStates entry",
                    "the product built no enemyStates entry for the streamed boss id; only the 0xBB view exists");
            BpDrCheck("clientIntro", bpDrClientIntroStreamsMax > 0,
                "the client received the 0xBB Dragun entrance lane: streams=" + bpDrClientIntroStreamsMax);
            BpDrCheck("clientIntro", bpDrClientIntroPartsMax > 0,
                "the 0xBB frames carried the native hand-poof/particle parts: partsMax=" + bpDrClientIntroPartsMax);
            BpDrCheck("clientIntro", bpDrClientIntroVisibleMax > 0,
                "at least one 0xBB part was visible on the client: visibleMax=" + bpDrClientIntroVisibleMax);
            // The ThirdEye roots belong to the advanced Dragun: DraGunThirdEyeController only exists on
            // AdvancedDraGun/GreenEye and the normal DraGun prefab carries no ParticleSystem at all, so
            // this reading stays a #93 diagnostic and can never be an assertion of this ticket.
            bpDrCaseCells["intro"]["thirdEyeParticleMax"] = bpDrClientIntroParticleMax;
            // 0x70 writes the body bit, outline, height, colour, sprite offset and camera zoom for every
            // boss (src/EtgMultiplayerBosses.cs:200 host sampling, :462-506 client apply, :545-564 zoom and
            // health bar); only the stand-in entrance sprite, gun and feather burst are Gull-specific
            // (:592-612, :793-851). The earlier "Gull-only" claim was a measurement error: the client
            // sample read EnemyState.visible (the pose-lane field) instead of the replica body renderer.
            BpDrCheck("clientIntro", bpDrClientIntroBodyOffFrames > 0,
                "the client replica body renderer followed the 0x70 body bit (hidden through the entrance): "
                + bpDrClientIntroBodyOffFrames + " frame(s)");
            BpDrCheck("clientIntro", bpDrClientIntroZoomMin >= 0.70f && bpDrClientIntroZoomMin <= 0.80f,
                "the client camera reached the mirrored 0.75 entrance zoom: min=" + BpDrNum(bpDrClientIntroZoomMin)
                + " max=" + BpDrNum(bpDrClientIntroZoomMax));
            BpDrCheck("clientIntro", bpDrClientIntroDummyIds.Count >= 2 && bpDrClientIntroDummyOnFrames > 0,
                "the client IntroDummy advanced through its own sprite sequence: ids="
                + BpDrIds(bpDrClientIntroDummyIds) + " frames=" + bpDrClientIntroDummyOnFrames);
            if (bpDrClientIntroDummyIds.Count == 0)
                BpDrUnobserved("clientIntro", "the client IntroDummy sprite id",
                    "the 0xAD child map exposed no IntroDummy view for this replica");
            BpDrCheck("clientIntro", bpDrClientChildrenMax > 0,
                "the 0xAD child lane mirrored the Dragun children to the client: parts=" + bpDrClientChildrenMax);
            if (bpDrClientIntroPartsMax == 0)
                BpDrUnobserved("clientIntro", "the 0xBB entrance lane",
                    "no assembled frame with parts arrived inside the entrance window");
        }
    }

    private void BpDrValidateCombat()
    {
        bool host = role == "A";
        if (host)
        {
            bpDrCaseCells["combat"] = ChancebulonObject(
                "bodyFrames", bpDrCombatBodyFrames, "limbsFrames", bpDrCombatLimbsFrames,
                "shadowFrames", bpDrCombatShadowFrames, "headTrackFrames", bpDrHeadTrackFrames,
                "headDeltaMax", bpDrHeadDeltaMax, "playerWarps", bpDrWarps,
                "motionRestrictorFrames", bpDrMotionRestrictorFrames, "cameraZoomMax", bpDrCombatZoomMax,
                "spotlightFrames", bpDrSpotlightFrames, "causticPower", bpDrCausticPower,
                "causticMax", bpDrCausticMax, "causticMin", bpDrCausticMin,
                "childParts", bpDrCombatChildParts, "crackAmount", bpDrCombatCrackAmount,
                "engagementStagedByDriver", bpDrEngagementStagedByDriver);
            BpDrCheck("hostCombat", bpDrCombatBodyFrames > 0, "the original body renderer stayed on in combat");
            BpDrCheck("hostCombat", bpDrCombatLimbsFrames > 0,
                "all four authored limbs stayed on in combat: " + bpDrCombatLimbsFrames + " frame(s)");
            BpDrCheck("hostCombat", bpDrHeadTrackFrames >= 30 && bpDrWarps >= 2,
                "the native head controller tracked the real player: trackFrames=" + bpDrHeadTrackFrames
                + " warps=" + bpDrWarps + " maxDelta=" + BpDrNum(bpDrHeadDeltaMax));
            BpDrCheck("hostCombat", bpDrMotionRestrictorFrames > 0,
                "the original motion restriction was installed by HasDoneIntro: " + bpDrMotionRestrictorFrames + " frame(s)");
            BpDrCheck("hostCombat", bpDrCombatZoomMax >= 0.70f && bpDrCombatZoomMax <= 0.80f,
                "the original combat camera stayed at 0.75: max=" + BpDrNum(bpDrCombatZoomMax));
            BpDrCheck("hostCombat", bpDrCombatChildParts > 0,
                "the authored child sprites exist on the original body: " + bpDrCombatChildParts);
            if (bpDrSpotlightFrames == 0)
                BpDrUnobserved("hostCombat", "the AdditionalBraveLight spotlight",
                    "SpotlightEnabled never turned on in the window; only recorded, never asserted");
        }
        else
        {
            bpDrCaseCells["combat"] = ChancebulonObject(
                "frameCount", bpDrClientCombatFrames, "bodyFrames", bpDrClientCombatBodyFrames,
                "childrenMax", bpDrClientChildrenMax, "childrenParts", bpDrClientChildrenParts,
                "crackMax", bpDrClientCrackMax, "pathSample", bpDrClientPaths.ToString());
            BpDrCheck("clientCombat", bpDrClientChildrenParts > 0,
                "the 0xAD replica carried the Dragun children in combat: " + bpDrClientChildrenParts + " part(s)");
            // Same 0x70 generic body bit as the entrance (src/EtgMultiplayerBosses.cs:465 applies it on the
            // client for every boss); this is a positive replay check, not an uncovered gap.
            BpDrCheck("clientCombat", bpDrClientCombatBodyFrames > 0,
                "the client replica body renderer followed the 0x70 body bit in combat: "
                + bpDrClientCombatBodyFrames + " frame(s)");
            if (bpDrClientChildrenParts == 0)
                BpDrUnobserved("clientCombat", "the 0xAD replica children",
                    "no applied child map for this replica inside the combat window");
        }
    }

    private void BpDrValidateNearDeath()
    {
        bool host = role == "A";
        string clips = String.Join(",", new List<string>(bpDrNearDeathClips).ToArray());
        if (host)
        {
            bpDrCaseCells["near-death"] = ChancebulonObject(
                "healthBefore", bpDrNearDeathHealthBefore, "damaged", bpDrNearDeathDamaged,
                "nearDeathSeen", bpDrNearDeathSeen, "triggerFrame", bpDrNearDeathTriggerFrame,
                "stateMask", bpDrNearDeathStateMask, "weakFrames", bpDrNearDeathWeakFrames,
                "vulnerableFrames", bpDrNearDeathVulnerableFrames,
                "transitionFrames", bpDrNearDeathTransitionFrames,
                "bodyHiddenFrames", bpDrNearDeathBodyHiddenFrames,
                "headOverrideFrames", bpDrNearDeathHeadOverrideFrames, "clips", clips,
                "crackCharMax", bpDrNearDeathCrackCharMax, "crackAmountMax", bpDrNearDeathCrackAmountMax,
                "ambientBefore", bpDrNearDeathAmbientBefore, "ambientAfter", bpDrNearDeathAmbientAfter,
                "minimumHealthAfter", bpDrNearDeathMinHealthAfter,
                "damageableCollidersAfter", bpDrNearDeathCollidersAfter,
                "killWindow", bpDrNearDeathKillWindow);
            BpDrCheck("hostNearDeath", bpDrNearDeathDamaged && bpDrNearDeathSeen,
                "the real HealthHaver.ApplyDamage drove the actor into the native near-death state");
            BpDrCheck("hostNearDeath", bpDrNearDeathClips.Contains("hit_react") && bpDrNearDeathClips.Contains("roar")
                && bpDrNearDeathClips.Contains("blank"),
                "the transition dummy covered the authored hit_react -> roar -> blank sequence: " + clips);
            BpDrCheck("hostNearDeath", bpDrNearDeathBodyHiddenFrames > 0,
                "the body renderers were hidden during the near-death transition: "
                + bpDrNearDeathBodyHiddenFrames + " frame(s)");
            BpDrCheck("hostNearDeath", bpDrNearDeathCrackCharMax >= 0.5f && bpDrNearDeathCrackAmountMax >= 0.5f,
                "DragunCracktonMap.ConvertToCrackton reached its authored material values: char="
                + BpDrNum(bpDrNearDeathCrackCharMax) + " crack=" + BpDrNum(bpDrNearDeathCrackAmountMax));
            BpDrCheck("hostNearDeath", bpDrNearDeathAmbientBefore >= 0f && bpDrNearDeathAmbientAfter > bpDrNearDeathAmbientBefore + 0.1f,
                "the native conversion raised the room ambient light: before=" + BpDrNum(bpDrNearDeathAmbientBefore)
                + " after=" + BpDrNum(bpDrNearDeathAmbientAfter));
            BpDrCheck("hostNearDeath", bpDrNearDeathMinHealthAfter >= -0.5f && bpDrNearDeathMinHealthAfter <= 0.001f,
                "ConvertToNearDeath zeroed minimumHealth after the transition: " + BpDrNum(bpDrNearDeathMinHealthAfter));
            BpDrCheck("hostNearDeath", bpDrNearDeathWeakFrames > 0 && bpDrNearDeathVulnerableFrames > 0,
                "DraGunNearDeathBehavior reached its Weak window and re-enabled vulnerability: weak="
                + bpDrNearDeathWeakFrames + " vulnerable=" + bpDrNearDeathVulnerableFrames
                + " stateMask=" + bpDrNearDeathStateMask);
            BpDrCheck("hostNearDeath", bpDrNearDeathKillWindow,
                "the native Weak (vulnerable) kill window opened");
            if (bpDrNearDeathCollidersAfter < 0)
                BpDrUnobserved("hostNearDeath", "the narrowed DamageableColliders",
                    "the HealthHaver exposed no DamageableColliders list");
            if (!bpDrNearDeathKillWindow)
                BpDrUnobserved("hostNearDeath", "the Weak window",
                    "no native Weak window opened inside 120 s; the death entry needs it");
        }
        else
        {
            bpDrCaseCells["near-death"] = ChancebulonObject(
                "replicaSeen", bpDrReplica != null, "bodyOffFrames", bpDrClientNearDeathBodyOffFrames,
                "crackMax", bpDrClientCrackMax, "dummyFrames", bpDrClientNearDeathDummyFrames,
                "childrenMax", bpDrClientChildrenMax,
                "fadeMin", bpDrClientNearDeathFadeMin,
                "ambientMin", bpDrClientAmbientMin, "ambientMax", bpDrClientAmbientMax);
            // Same generic 0x70 body bit as the entrance (src/EtgMultiplayerBosses.cs:465); this is a
            // positive replay check, not an uncovered gap.
            BpDrCheck("clientNearDeath", bpDrClientNearDeathBodyOffFrames > 0,
                "the client replica body renderer followed the 0x70 body bit (hidden): "
                + bpDrClientNearDeathBodyOffFrames + " frame(s)");
            // #92 product work: the near-death white flash and the crackton ambient lift ride the 0xBB
            // KindFade/KindAmbient records (src/EtgMultiplayerDragunIntroWire.cs, ...Visual.cs); before
            // that lane existed the client kept Pixelator.fade and RenderSettings.ambientLight untouched.
            BpDrCheck("clientNearDeath", bpDrClientNearDeathFadeMin >= 0f && bpDrClientNearDeathFadeMin <= 0.25f,
                "the native near-death white flash reached the client: fadeMin="
                + BpDrNum(bpDrClientNearDeathFadeMin));
            BpDrCheck("clientNearDeath",
                bpDrClientAmbientMin >= 0f && bpDrClientAmbientMax > bpDrClientAmbientMin + 0.1f,
                "the crackton ambient lift reached the client: min=" + BpDrNum(bpDrClientAmbientMin)
                + " max=" + BpDrNum(bpDrClientAmbientMax));
            BpDrCheck("clientNearDeath", bpDrClientNearDeathDummyFrames > 0,
                "the 0xBB lane stayed live on the client through the conversion: "
                + bpDrClientNearDeathDummyFrames + " frame(s)");
            BpDrCheck("clientNearDeath", bpDrClientCrackMax >= 0.5f,
                "the crackton material reached the client replica through 0xAD: crackMax="
                + BpDrNum(bpDrClientCrackMax));
            if (bpDrClientCrackMax < 0.5f)
                BpDrUnobserved("clientNearDeath", "the replicated crackton material",
                    "the replica body material exposed no _CrackAmount >= 0.5");
        }
    }

    private void BpDrValidateDeath()
    {
        bool host = role == "A";
        if (host)
        {
            bpDrCaseCells["death"] = ChancebulonObject(
                "killed", bpDrKilled, "deadSeen", bpDrDeadSeen, "deathFrame", bpDrDeathFrame,
                "heartBurstSeen", bpDrHeartBurstSeen, "deathDummyDieSeen", bpDrDeathDummyDieSeen,
                "renderersOffFrames", bpDrDeathRenderersOffFrames,
                "transitionFrames", bpDrDeathTransitionFrames,
                "crackAmountMax", bpDrDeathCrackAmountMax, "crackColorChanged", bpDrCrackColorChanged,
                "fadeMin", bpDrDeathFadeMin, "cameraRestored", bpDrDeathCameraRestored,
                "pitRestored", bpDrDeathPitRestored, "pitCells", bpDrPitCells,
                "bonesVfxDelta", bpDrDeathBonesDelta, "draGunKilled", bpDrDraGunKilled,
                "bridgeExtended", bpDrBridgeExtended, "crackColorMax", bpDrDeathCrackColorMax,
                "inputOverrideLeft", bpDrInputOverrideLeft,
                "inputOverrideClearedByDriver", bpDrInputOverrideClearedByDriver,
                "preventPausingLeft", bpDrPreventPausingLeft,
                "preventPausingRestoredByDriver", bpDrPreventPausingRestoredByDriver,
                "uiRestoredByDriver", bpDrUiRestoredByDriver, "actorPresentAtEnd", bpDrActorPresentAtEnd,
                "roomPlaceableCount", bpDrRoomPlaceableCount);
            BpDrCheck("hostDeath", bpDrKilled && bpDrDeadSeen,
                "the boss died through the real HealthHaver.ApplyDamage entry inside the native Weak window");
            BpDrCheck("hostDeath", bpDrHeartBurstSeen, "the original 'heart_burst' animation played");
            BpDrCheck("hostDeath", bpDrDeathDummyDieSeen, "the authored DeathDummy played its own 'die' clip");
            BpDrCheck("hostDeath", bpDrDeathRenderersOffFrames > 0,
                "the death controller hid the body renderers: " + bpDrDeathRenderersOffFrames + " frame(s)");
            BpDrCheck("hostDeath", bpDrDeathCrackAmountMax >= 100f,
                "the native crack ramp advanced past 100: max=" + BpDrNum(bpDrDeathCrackAmountMax));
            BpDrCheck("hostDeath", bpDrDeathFadeMin <= 0.25f,
                "the native white fade covered the screen (fade alpha min=" + BpDrNum(bpDrDeathFadeMin) + ")");
            BpDrCheck("hostDeath", bpDrDeathCameraRestored,
                "the death sequence restored the camera (zoom 1, room lock off)");
            BpDrCheck("hostDeath", bpDrDraGunKilled,
                "the death controller reached DraGunKilled through the staged native placeable"
                + " (decompiled/DraGunDeathController.cs:121-122)");
            BpDrCheck("hostDeath", bpDrDeathCrackColorMax >= 0.90f,
                "the crack base colour ramped to the authored near-white: max=" + BpDrNum(bpDrDeathCrackColorMax));
            // The bare component has no MovingPlatform child, so ExtendDeathBridge throws after DraGunKilled;
            // the bridge, the kind=7 replay and the retirement stream stay declared, never asserted.
            BpDrUnobserved("hostDeath", "the native death bridge",
                "ExtendDeathBridge needs a MovingPlatform child the arena does not have"
                + " (decompiled/DraGunRoomPlaceable.cs:95-101); bridgeExtended=" + bpDrBridgeExtended);
            if (bpDrDeathBonesDelta < 0)
                BpDrUnobserved("hostDeath", "the bone debris count",
                    "SpawnManager.VFX was unavailable; the bone VFX delta is not reported");
        }
        else
        {
            bpDrCaseCells["death"] = ChancebulonObject(
                "replicaSeen", bpDrReplica != null, "bodyFrames", bpDrClientDeathBodyFrames,
                "childrenMax", bpDrClientDeathChildren, "deathViewSeen", bpDrClientDeathViewSeen,
                "bridgeSeen", bpDrClientBridgeSeen, "retirementSeen", bpDrClientRetirementSeen);
            BpDrUnobserved("clientDeath", "the 0x70 replica body bit",
                "UNCOVERED(product-gap:client-boss-intro-gull-only) -- no 0x70 body replay for Dragun clients;"
                + " bodyFrames=" + bpDrClientDeathBodyFrames);
            BpDrCheck("clientDeath", bpDrClientDeathViewSeen >= 1,
                "the client applied the 0xAF boss death view (seen=" + bpDrClientDeathViewSeen + ")");
            if (bpDrClientRetirementSeen == 0)
                BpDrUnobserved("clientDeath", "the streamed boss retirement",
                    "no retirement entry arrived inside the death window; the 0xAF view is asserted instead");
            if (bpDrClientBridgeSeen == 0)
                BpDrUnobserved("clientDeath", "the kind=7 death bridge replay",
                    "the host never extended the bridge in this fixture, so the client cannot replay it");
        }
    }

    // ---------------------------------------------------------------- checks and notes
    private void BpDrCheck(string group, bool passed, string name)
    {
        bpDrChecks.Add(ChancebulonObject("name", name, "group", group, "passed", passed));
        Log("DRAGUN-CHECK " + passed + " " + group + ": " + name);
    }

    private void BpDrUnobserved(string group, string name, string why)
    {
        bpDrUnobserved.Add(group + ": " + name + " -- " + why);
        Log("DRAGUN-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void BpDrUncovered(string name, string why)
    {
        bpDrUncovered.Add(name + " -- " + why);
        Log("DRAGUN-UNCOVERED " + name + " (" + why + ")");
    }

    private void BpDrHarness(string reason)
    {
        if (bpDrHarnessFailed) return;
        bpDrHarnessFailed = true;
        bpDrHarnessReason = reason;
        BpDrCheck("harness", false, "harness: " + reason);
        Log("DRAGUN-HARNESS-FAILURE " + reason);
    }

    private static string BpDrNum(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- evidence
    private void BpDrWriteEvidence()
    {
        if (bpDrEvidenceWritten) return;
        bpDrEvidenceWritten = true;
        try
        {
            BpDrUncovered(BpDrProductGap,
                "src/EtgMultiplayerBosses.cs:199-233 replays an entrance overlay only behind gull != null and"
                + " :588/:791 are Gatling-Gull-only helpers; the client never replays the Dragun"
                + " GenericIntro lifecycle, so this fixture judges only 0xBB/0xAD/0x70 on the client");
            BpDrUncovered(BpDrFixtureBoundary,
                "the fixture stages one native DraGunRoomPlaceable (component only: no MovingPlatform child, no"
                + " prefab clone, no visual fields), so RunEmbers and the death controller's [0] lookup resolve;"
                + " ExtendDeathBridge still needs a MovingPlatform child the arena does not have"
                + " (decompiled/DraGunRoomPlaceable.cs:95-101), so bridge extension, the kind=7 replay and the"
                + " retirement stream stay declared and are never asserted");
            BpDrUncovered("UNCOVERED(near-death-phase-not-a-wire)",
                "the near-death phase/vulnerability windows/camera/damageable narrowing live only in the local"
                + " native behavior; the fixture asserts the authority state machine and the 0xAD crack"
                + " material/pose mirror, never that the client replayed the phase");
            BpDrUncovered("UNCOVERED(native-audio)",
                "Play_BOSS_dragun_thunder_01 and the phase music switch are native one-shot events; no 0xBF/0xC0"
                + " assertion is part of this fixture");
            BpDrUncovered("UNCOVERED(lighting-and-screenshake)",
                "the AdditionalBraveLight spotlight and the pit caustics are recorded on the authority only;"
                + " they are not a room-lighting sync pass and are never asserted as one");
            BpDrUncovered("UNCOVERED(arena-trigger-route)",
                "the fixture arena is an ENTRANCE-category room with no native boss trigger zone, so the"
                + " original sequence is entered by an explicit, recorded TriggerSequence call");
            BpDrUncovered("UNCOVERED(performance-axis-not-required-by-ticket)",
                "this presentation ticket asks for the native presentation facts on both axes; the wrapper"
                + " still carries both -Observation values, but no performance conclusion is claimed here");
            BpDrUncovered("UNCOVERED(steam-four-peer)",
                "this fixture runs two local peers only; #15 tracks the remaining transports");
            bool passed = !bpDrHarnessFailed;
            for (int i = 0; i < bpDrChecks.Count; i++)
                if (!Convert.ToBoolean(bpDrChecks[i]["passed"], CultureInfo.InvariantCulture)) passed = false;
            string status = bpDrHarnessFailed ? "FAIL_HARNESS"
                : (passed && bpDrCaseOrder.Count > 0 ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE");
            Directory.CreateDirectory(Path.Combine(output, "receipts"));
            for (int i = 0; i < bpDrCaseOrder.Count; i++) BpDrWriteReceipt(bpDrCaseOrder[i], status);
            BpDrWriteRows(role == "A" ? bpDrHostRows : bpDrClientRows,
                role == "A" ? "dragun-host-frames.tsv" : "dragun-client-frames.tsv");
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", BpDrIssue, "testId", BpDrTestId, "instanceId", projectileInstanceId,
                "projectileId", BpDrProjectileId, "role", role, "status", status, "passed", passed,
                "harnessFailed", bpDrHarnessFailed, "harnessReason", bpDrHarnessReason,
                "measurement", BpDrMeasurement(), "productSha256", BpDrEnv("ETGM_CANDIDATE_SHA"),
                "productPath", BpDrEnv("ETGM_CANDIDATE_PATH"), "argv", BpDrArgv(),
                "casesRequested", bpDrCaseOrder, "matchedEntry", bpDrMatchedEntry, "guid", bpDrGuid,
                "scanScanned", bpDrScanScanned, "scanMatches", bpDrScanMatches,
                "scanWrongShape", bpDrScanWrongShape, "scanWrongGuid", bpDrScanWrongGuid,
                "roomPlaceableCount", bpDrRoomPlaceableCount,
                "minimumHealthAfterStart", bpDrMinimumHealth,
                "introRoomBoundByDriver", bpDrIntroRoomBoundByDriver,
                "engagementStagedByDriver", bpDrEngagementStagedByDriver,
                "inputOverrideClearedByDriver", bpDrInputOverrideClearedByDriver,
                "preventPausingRestoredByDriver", bpDrPreventPausingRestoredByDriver,
                "uiRestoredByDriver", bpDrUiRestoredByDriver, "playerWarps", bpDrWarps,
                "hostRows", bpDrHostRows.Count, "clientRows", bpDrClientRows.Count,
                "rowsDropped", bpDrSampleDrops, "rowLimit", BpDrMaxSamples,
                "fixtureHealth", 100f, "fixtureHealthNoRefill", true,
                "caseCells", bpDrCaseCells, "checks", bpDrChecks,
                "uncovered", bpDrUncovered, "unobserved", bpDrUnobserved,
                "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
                "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
                "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
                "arenaPrototypeIndex", instanceArenaPrototypeIndex,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "One original non-advanced Dragun body per run, discovered at runtime from"
                    + " EnemyDatabase. The entrance is the original GenericIntroDoer.TriggerSequence (explicit,"
                    + " recorded; the arena has no boss trigger zone) after the native ConfigureOnPlacement the"
                    + " placement would have called. Near death is reached by real HealthHaver.ApplyDamage with"
                    + " the prefab's own minimumHealth=150 clamp; the death only through the real"
                    + " HealthHaver.ApplyDamage entry inside the behavior's own Weak (vulnerable) window. No"
                    + " prefab, placeable, bridge, clip, camera move or particle is constructed by the driver;"
                    + " damage, collision and permission values are untouched; client numbers are the client's"
                    + " own replica objects. renderer.enabled is Unity's component flag and is never presented"
                    + " as proof that a pixel reached the screen.");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed) throw new InvalidDataException("Dragun evidence serialization failed: " + result.FormattedMessages);
            File.WriteAllText(Path.Combine(output, "dragun-evidence.json"),
                fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        }
        catch (Exception error) { Log("DRAGUN-EVIDENCE-FAILED " + error); }
    }

    private void BpDrWriteReceipt(string name, string status)
    {
        List<object> caseChecks = new List<object>();
        List<string> groups = BpDrGroupsForCase(name);
        for (int i = 0; i < bpDrChecks.Count; i++)
        {
            string group = Convert.ToString(bpDrChecks[i]["group"], CultureInfo.InvariantCulture);
            if (group != "harness" && !groups.Contains(group)) continue;
            caseChecks.Add(bpDrChecks[i]);
        }
        Dictionary<string, object> cells;
        if (!bpDrCaseCells.TryGetValue(name, out cells)) cells = new Dictionary<string, object>();
        bool passed = !bpDrHarnessFailed;
        for (int i = 0; i < caseChecks.Count; i++)
            if (!Convert.ToBoolean(((Dictionary<string, object>)caseChecks[i])["passed"], CultureInfo.InvariantCulture))
                passed = false;
        Dictionary<string, object> receipt = ChancebulonObject(
            "schema", 1, "issue", BpDrIssue, "testId", BpDrTestId, "instanceId", projectileInstanceId,
            "role", role, "case", name, "status", status, "passed", passed,
            "measurement", BpDrMeasurement(), "productSha256", BpDrEnv("ETGM_CANDIDATE_SHA"),
            "argv", BpDrArgv(), "cells", cells, "checks", caseChecks,
            "uncovered", bpDrUncovered, "unobserved", bpDrUnobserved,
            "fixtureHealth", 100f, "fixtureHealthNoRefill", true,
            "arenaIdentityOk", instanceArenaIdentityOk);
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(receipt, out data);
        if (result.Failed) throw new InvalidDataException("Dragun receipt serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(Path.Combine(output, "receipts"), "receipt-" + name + ".json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static List<string> BpDrGroupsForCase(string name)
    {
        List<string> groups = new List<string>();
        if (name == "intro") { groups.Add("hostIntro"); groups.Add("clientIntro"); }
        else if (name == "combat") { groups.Add("hostCombat"); groups.Add("clientCombat"); }
        else if (name == "near-death") { groups.Add("hostNearDeath"); groups.Add("clientNearDeath"); }
        else if (name == "death") { groups.Add("hostDeath"); groups.Add("clientDeath"); }
        return groups;
    }

    private void BpDrWriteRows(List<BpDrRow> rows, string file)
    {
        StringBuilder text = new StringBuilder();
        text.Append("role\tframe\tseconds\tphase\tbody\tshadow\tneck\twings\tarmLeft\tarmRight\tintroDummy\ttransitionDummy\tdeathDummy\tintroClip\ttransitionClip\tdeathClip\trunning\tbossIntro\tnearDeath\tvulnerable\tstate\tcamZoom\tfade\tcrackChar\tcrackAmount\tcrackColorR\tclientStreams\tclientParts\tclientChildren\tclientDeathView\tclientBridge\n");
        for (int i = 0; i < rows.Count; i++)
        {
            BpDrRow row = rows[i];
            text.Append(role).Append('\t').Append(row.frame).Append('\t')
                .Append(row.seconds.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.phase ?? "").Append('\t').Append(row.body).Append('\t').Append(row.shadow).Append('\t')
                .Append(row.neck).Append('\t').Append(row.wings).Append('\t')
                .Append(row.armLeft).Append('\t').Append(row.armRight).Append('\t')
                .Append(row.introDummy).Append('\t').Append(row.transitionDummy).Append('\t').Append(row.deathDummy).Append('\t')
                .Append(row.introClip ?? "-").Append('\t').Append(row.transitionClip ?? "-").Append('\t')
                .Append(row.deathClip ?? "-").Append('\t').Append(row.running).Append('\t').Append(row.bossIntro).Append('\t')
                .Append(row.nearDeath).Append('\t').Append(row.vulnerable).Append('\t').Append(row.state).Append('\t')
                .Append(row.camZoom.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.fade.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.crackChar.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.crackAmount.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.crackColorR.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.clientStreams).Append('\t').Append(row.clientParts).Append('\t')
                .Append(row.clientChildren).Append('\t').Append(row.clientDeathView).Append('\t')
                .Append(row.clientBridge).Append('\n');
        }
        File.WriteAllText(Path.Combine(output, file), text.ToString());
    }

    private string BpDrMeasurement()
    {
        // The runner forwards the token exactly as it was given; the wrapper always passes Motion or
        // Performance, so publish the canonical spelling instead of echoing whatever case arrived.
        string value = Arg("-etgm-projectile-observation");
        if (String.IsNullOrEmpty(value)) return "Motion";
        if (String.Equals(value, "performance", StringComparison.OrdinalIgnoreCase)) return "Performance";
        if (String.Equals(value, "motion", StringComparison.OrdinalIgnoreCase)) return "Motion";
        return value;
    }

    private string BpDrArgv()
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

    private static string BpDrEnv(string name)
    {
        string value = Environment.GetEnvironmentVariable(name);
        return value == null ? "" : value;
    }
}

// <DRAGUN-SUMMARY-BEGIN>
// Pure, Unity-free summarizer for the Dragun presentation observer (issue 92).
// It maps a sampled snapshot to the N1..N5 receipt strings and is compiled on its own by
// tests/test_dragun_observation_summary.ps1, which feeds synthetic snapshots and asserts that
// every field yields a real value, that an absent phase is reported as unobserved(phase-absent),
// and that a missing input is reported as unobserved(input-missing:<field>) instead of a silent 0.
public static class DragunObservationSummary
{
    public sealed class Host
    {
        public string Role = "A";
        public float HpFirst = float.NaN, HpLast = float.NaN, HpMax = float.NaN;
        public float CrackMax = float.NaN, CharMax = float.NaN;
        public float ZoomMin = float.NaN, FadeMin = float.NaN, FadeMinNearDeath = float.NaN;
        public float AmbientFirst = float.NaN, AmbientMax = float.NaN, AmbientLast = float.NaN;
        public int BodyOn = -1, BodyOff = -1, NearDeathFrames = -1, TransitionFrames = -1, Samples = -1;
        public bool NearDeathSeen, TransitionSeen, Dead, DeathView, BridgeTerminal, Retired, Bound;
        public string IntroClip = "-", TransitionClip = "-", DeathClip = "-", BodyClip = "-";
        public int IntroDummyId = -1, TransitionDummyId = -1, DeathDummyId = -1;
    }

    public sealed class Client
    {
        public int BodyOn = -1, BodyOff = -1, IntroFrames = -1, TransitionFrames = -1, Samples = -1;
        public float CrackMax = float.NaN, FadeMin = float.NaN;
        public float AmbientFirst = float.NaN, AmbientMax = float.NaN, AmbientLast = float.NaN;
        public bool NearDeathSeen, Retired, Seen;
        // The peer never runs DraGunDeathController, so its death evidence is the replica going away.
        // Keeping it a separate flag from Retired lets a receipt show death without retirement.
        public bool DeathSeen;
        public int IntroDummyId = -1, TransitionDummyId = -1;
    }

    public sealed class Inputs
    {
        public bool IntroSeen;
        public int IntroStart = -1, IntroEnd = -1, ClientPhases = -1, ClientIntroSprites = -1;
    }

    public sealed class Result
    {
        public string[] N = new string[5];
        public bool[] PhaseAbsent = new bool[5];
        public string Status = "INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)";
        public string Notes = "";
        public bool AnyInputMissing;
        // Role-scoped verdict. A host-only cell is not observable on the peer receipt and a
        // peer-only cell is not observable on the authority receipt, so judging one role's line
        // against the other role's inventory reports unobserved(input-missing:*) on a peer that
        // measured everything it could measure. Each receipt therefore carries only its own
        // role's closed inventory and its own required-phase set; the wrapper demands both
        // receipts, so the union still covers every cell of the ticket matrix.
        public string Role = "A";
        public int FieldCount;
        public int[] Required = new int[0];
    }

    private const string MissingAmbient = "ambient";
    private const string MissingFade = "fade";
    private const string MissingCrack = "crack";
    private const string MissingCip = "intro-clip";

    private static string Num(float value, string format, string field)
    {
        if (float.IsNaN(value)) return "unobserved(input-missing:" + field + ")";
        return value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string IntNum(int value, string field)
    {
        if (value < 0) return "unobserved(input-missing:" + field + ")";
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Clip(string value)
    {
        return string.IsNullOrEmpty(value) || value == "-"
            ? "unobserved(input-missing:" + MissingCip + ")" : value;
    }

    private static bool Has(string text)
    {
        return !string.IsNullOrEmpty(text) && text.IndexOf("input-missing", System.StringComparison.Ordinal) < 0;
    }

    private static string Flag(bool value) { return value ? "1" : "0"; }

    private static string Delta(float first, float last)
    {
        if (float.IsNaN(first) || float.IsNaN(last)) return "unobserved(input-missing:" + MissingAmbient + ")";
        return (last - first).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void Put(System.Collections.Generic.Dictionary<string, string> values, string name, string value)
    {
        values[name] = value;
    }

    // The line is emitted *from* the role's closed inventory, so an inventory name can never be
    // silently dropped and a stray token can never be added: the gate's field-set comparison is a
    // real contract instead of a documentation claim.
    private static string Emit(string[] names, System.Collections.Generic.Dictionary<string, string> values)
    {
        string text = "";
        for (int i = 0; i < names.Length; i++)
        {
            if (i > 0) text += " ";
            string value;
            if (!values.TryGetValue(names[i], out value))
                value = "unobserved(input-missing:" + names[i] + ")";
            text += names[i] + "=" + value;
        }
        return text;
    }

    // ---- authority (A) inventory: what the host process can actually sample ----
    public static readonly string[] FieldNamesN1 = { "introSeen", "startFrame", "endFrame", "hostIntroClip",
        "hostIntroDummyId", "hostBodyOffFrames" };
    public static readonly string[] FieldNamesN2 = { "hostBodyClip", "hostBodyOnFrames", "crackMax", "charMax" };
    public static readonly string[] FieldNamesN3 = { "nearDeathFrames", "transitionFrames", "transitionClip",
        "transitionDummyId", "whiteFlashMin", "ambientFirst", "ambientMax" };
    public static readonly string[] FieldNamesN4 = { "hostDead", "deathClip", "deathDummyId", "crackMax",
        "deathFadeMin", "deathView", "bridgeTerminal", "hpFirst", "hpLast" };
    public static readonly string[] FieldNamesN5 = { "hostRetired", "ambientRestoredDelta", "samples" };
    public const int FieldCount = 29;

    // ---- peer (B) inventory: only the replica, its 0xAD children and the replayed screen state ----
    public static readonly string[] ClientFieldNamesN1 = { "clientPhases", "clientIntroSprites",
        "clientIntroFrames", "clientIntroDummyId" };
    public static readonly string[] ClientFieldNamesN2 = { "clientBodyOnFrames", "clientBodyOffFrames",
        "clientCrackMax" };
    public static readonly string[] ClientFieldNamesN3 = { "clientTransitionFrames", "clientTransitionDummyId",
        "clientWhiteFlashMin", "clientAmbientMin", "clientAmbientMax" };
    // A peer never runs DraGunDeathController, so its death evidence is replica removal. That is the
    // same channel #89 recorded for High Priest, not a substitute for the authority's crack/death show.
    public static readonly string[] ClientFieldNamesN4 = { "clientFadeMin", "clientDeathSeen" };
    public static readonly string[] ClientFieldNamesN5 = { "clientRetired", "clientAmbientRestoredDelta",
        "clientSamples" };
    public const int ClientFieldCount = 17;

    // N1..N4 are the ticket's sell points (intro / normal / near-death / crack death).
    // N5 (retire) is optional: the observation window may end before the boss is retired.
    public static readonly int[] RequiredPhases = { 1, 2, 3, 4 };
    public static readonly int[] ClientRequiredPhases = { 1, 2, 3, 4 };

    public static string[] InventoryFor(string role, int phase)
    {
        bool client = role == "B";
        if (!client && role != "A") return new string[0];
        if (phase == 0) return client ? ClientFieldNamesN1 : FieldNamesN1;
        if (phase == 1) return client ? ClientFieldNamesN2 : FieldNamesN2;
        if (phase == 2) return client ? ClientFieldNamesN3 : FieldNamesN3;
        if (phase == 3) return client ? ClientFieldNamesN4 : FieldNamesN4;
        if (phase == 4) return client ? ClientFieldNamesN5 : FieldNamesN5;
        return new string[0];
    }

    private static System.Collections.Generic.Dictionary<string, string> HostValues(Host host, Inputs inputs)
    {
        System.Collections.Generic.Dictionary<string, string> v =
            new System.Collections.Generic.Dictionary<string, string>();
        Put(v, "introSeen", Flag(inputs.IntroSeen));
        Put(v, "startFrame", IntNum(inputs.IntroStart, "intro-start-frame"));
        Put(v, "endFrame", IntNum(inputs.IntroEnd, "intro-end-frame"));
        Put(v, "hostIntroClip", Clip(host.IntroClip));
        Put(v, "hostIntroDummyId", IntNum(host.IntroDummyId, "intro-dummy-id"));
        Put(v, "hostBodyOffFrames", IntNum(host.BodyOff, "host-body-off-frames"));
        Put(v, "hostBodyClip", Clip(host.BodyClip));
        Put(v, "hostBodyOnFrames", IntNum(host.BodyOn, "host-body-on-frames"));
        Put(v, "crackMax", Num(host.CrackMax, "0.00", MissingCrack));
        Put(v, "charMax", Num(host.CharMax, "0.00", "char"));
        Put(v, "nearDeathFrames", IntNum(host.NearDeathFrames, "near-death-frames"));
        Put(v, "transitionFrames", IntNum(host.TransitionFrames, "transition-frames"));
        Put(v, "transitionClip", Clip(host.TransitionClip));
        Put(v, "transitionDummyId", IntNum(host.TransitionDummyId, "transition-dummy-id"));
        Put(v, "whiteFlashMin", Num(host.FadeMinNearDeath, "0.00", MissingFade));
        Put(v, "ambientFirst", Num(host.AmbientFirst, "0.00", MissingAmbient));
        Put(v, "ambientMax", Num(host.AmbientMax, "0.00", MissingAmbient));
        Put(v, "hostDead", Flag(host.Dead));
        Put(v, "deathClip", Clip(host.DeathClip));
        Put(v, "deathDummyId", IntNum(host.DeathDummyId, "death-dummy-id"));
        Put(v, "deathFadeMin", Num(host.FadeMin, "0.00", MissingFade));
        Put(v, "deathView", Flag(host.DeathView));
        Put(v, "bridgeTerminal", Flag(host.BridgeTerminal));
        Put(v, "hpFirst", Num(host.HpFirst, "0.0", "hp"));
        Put(v, "hpLast", Num(host.HpLast, "0.0", "hp"));
        Put(v, "hostRetired", Flag(host.Retired));
        Put(v, "ambientRestoredDelta", Delta(host.AmbientFirst, host.AmbientLast));
        Put(v, "samples", IntNum(host.Samples, "samples"));
        return v;
    }

    private static System.Collections.Generic.Dictionary<string, string> ClientValues(Client client, Inputs inputs)
    {
        System.Collections.Generic.Dictionary<string, string> v =
            new System.Collections.Generic.Dictionary<string, string>();
        Put(v, "clientPhases", IntNum(inputs.ClientPhases, "client-phases"));
        Put(v, "clientIntroSprites", IntNum(inputs.ClientIntroSprites, "client-intro-sprites"));
        Put(v, "clientIntroFrames", IntNum(client.IntroFrames, "client-intro-frames"));
        Put(v, "clientIntroDummyId", IntNum(client.IntroDummyId, "client-intro-dummy-id"));
        Put(v, "clientBodyOnFrames", IntNum(client.BodyOn, "client-body-on-frames"));
        Put(v, "clientBodyOffFrames", IntNum(client.BodyOff, "client-body-off-frames"));
        Put(v, "clientCrackMax", Num(client.CrackMax, "0.00", MissingCrack));
        Put(v, "clientTransitionFrames", IntNum(client.TransitionFrames, "client-transition-frames"));
        Put(v, "clientTransitionDummyId", IntNum(client.TransitionDummyId, "client-transition-dummy-id"));
        Put(v, "clientWhiteFlashMin", Num(client.FadeMin, "0.00", MissingFade));
        Put(v, "clientAmbientMin", Num(client.AmbientFirst, "0.00", MissingAmbient));
        Put(v, "clientAmbientMax", Num(client.AmbientMax, "0.00", MissingAmbient));
        Put(v, "clientFadeMin", Num(client.FadeMin, "0.00", MissingFade));
        Put(v, "clientDeathSeen", Flag(client.DeathSeen));
        Put(v, "clientRetired", Flag(client.Retired));
        Put(v, "clientAmbientRestoredDelta", Delta(client.AmbientFirst, client.AmbientLast));
        Put(v, "clientSamples", IntNum(client.Samples, "client-samples"));
        return v;
    }

    public static Result Build(Host host, Client client, Inputs inputs)
    {
        Result result = new Result();
        if (host == null || client == null || inputs == null)
        {
            result.Role = "-";
            result.Status = "INCOMPLETE(input-missing)";
            result.FieldCount = FieldCount;
            result.Required = RequiredPhases;
            for (int i = 0; i < 5; i++) result.N[i] = "unobserved(input-missing:snapshot)";
            return result;
        }
        // An unknown role must not silently fall back to the authority inventory: that is exactly how
        // one role's cells end up judged against the other role's contract.
        string role = host.Role == "A" ? "A" : (host.Role == "B" ? "B" : "-");
        if (role == "-")
        {
            // No inventory can be chosen for an unknown role, and an empty inventory would emit an
            // empty line that reads as "phase present, no fields". Say what is wrong instead.
            result.Role = "-";
            result.Status = "INCOMPLETE(role-unknown)";
            result.FieldCount = FieldCount;
            result.Required = RequiredPhases;
            for (int i = 0; i < 5; i++)
            {
                result.PhaseAbsent[i] = true;
                result.N[i] = "unobserved(role-unknown)";
            }
            result.Notes = "role=- fields=" + FieldCount
                + " phases(intro/near-death/death/retire)=0000";
            return result;
        }
        bool clientRole = role == "B";
        result.Role = role;
        result.FieldCount = clientRole ? ClientFieldCount : FieldCount;
        result.Required = clientRole ? ClientRequiredPhases : RequiredPhases;
        System.Collections.Generic.Dictionary<string, string> values =
            clientRole ? ClientValues(client, inputs) : HostValues(host, inputs);
        bool introPhase = clientRole
            ? (client.IntroFrames > 0 || inputs.ClientIntroSprites > 0 || client.BodyOff > 0)
            : (inputs.IntroSeen || host.BodyOff > 0);
        bool bodyPhase = clientRole ? client.BodyOn > 0 : host.BodyOn > 0;
        bool nearDeathPhase = clientRole
            ? (client.NearDeathSeen || client.TransitionFrames > 0)
            : (host.NearDeathSeen || host.TransitionFrames > 0);
        bool deathPhase = clientRole ? client.DeathSeen : (host.Dead || host.DeathView);
        bool retirePhase = clientRole ? client.Retired : host.Retired;
        result.PhaseAbsent[0] = !introPhase;
        result.PhaseAbsent[1] = !bodyPhase;
        result.PhaseAbsent[2] = !nearDeathPhase;
        result.PhaseAbsent[3] = !deathPhase;
        result.PhaseAbsent[4] = !retirePhase;
        const string PhaseAbsentToken = "unobserved(phase-absent)";
        for (int i = 0; i < 5; i++)
            result.N[i] = result.PhaseAbsent[i]
                ? PhaseAbsentToken
                : Emit(InventoryFor(role, i), values);
        for (int i = 0; i < 5; i++)
        {
            if (!Has(result.N[i]))
            {
                result.AnyInputMissing = true;
                result.Status = "INCOMPLETE(input-missing)";
            }
        }
        result.Notes = "role=" + role
            + " samples=" + IntNum(clientRole ? client.Samples : host.Samples, "samples")
            + " fields=" + result.FieldCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " phases(intro/near-death/death/retire)=" + (result.PhaseAbsent[0] ? 0 : 1)
            + (result.PhaseAbsent[2] ? 0 : 1) + (result.PhaseAbsent[3] ? 0 : 1) + (result.PhaseAbsent[4] ? 0 : 1);
        return result;
    }

    private static string JoinValues(System.Collections.Generic.List<int> values)
    {
        if (values == null || values.Count == 0) return "";
        string text = "";
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) text += ",";
            text += values[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return text;
    }

    private static string JoinValues(int[] values)
    {
        string text = "";
        if (values == null) return text;
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0) text += ",";
            text += values[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return text;
    }

    private static int CountPhaseFields(string line, string[] names, ref int concrete, ref int inputMissing, ref bool mismatch)
    {
        int seen = 0;
        for (int i = 0; i < names.Length; i++)
        {
            int at = line.IndexOf(names[i] + "=", System.StringComparison.Ordinal);
            if (at < 0) { mismatch = true; continue; }
            int valueStart = at + names[i].Length + 1;
            int valueEnd = line.IndexOf(' ', valueStart);
            string value = valueEnd < 0 ? line.Substring(valueStart) : line.Substring(valueStart, valueEnd - valueStart);
            if (value.StartsWith("unobserved(input-missing:", System.StringComparison.Ordinal)) inputMissing++;
            else concrete++;
            seen++;
        }
        return seen;
    }

    // Window verdict: the missing-phase contract alone cannot tell "clean window" from
    // "the phase never happened", so every window prints one closed-set line with the required
    // phases, the concrete/absent/missing counters and their denominator. The line is role-scoped:
    // a receipt is judged against the inventory its own role can sample.
    public static string WindowVerdict(Result result)
    {
        if (result == null)
            return "role=- required=" + JoinValues(RequiredPhases) + " present=[] missing=["
                + JoinValues(RequiredPhases) + "] verdict=INCOMPLETE(no-result) fields=" + FieldCount
                + " concrete=0 phaseAbsent=0 inputMissing=0 n5=phase-absent:5";
        string role = result.Role;
        if (role != "A" && role != "B")
            // Nothing can be said about a receipt whose role is unknown: neither inventory applies.
            return "role=" + (string.IsNullOrEmpty(role) ? "-" : role)
                + " required=" + JoinValues(result.Required) + " present=[] missing=["
                + JoinValues(result.Required) + "] verdict=INCOMPLETE(role-unknown) fields=" + result.FieldCount
                + " concrete=0 phaseAbsent=0 inputMissing=" + result.FieldCount + " n5=phase-absent:5";
        string[] lines = { result.N[0], result.N[1], result.N[2], result.N[3], result.N[4] };
        int fieldCount = result.FieldCount;
        int[] required = result.Required;
        int concrete = 0, phaseAbsent = 0, inputMissing = 0;
        bool mismatch = false;
        System.Collections.Generic.List<int> present = new System.Collections.Generic.List<int>();
        System.Collections.Generic.List<int> missing = new System.Collections.Generic.List<int>();
        for (int i = 0; i < 5; i++)
        {
            string[] names = InventoryFor(role, i);
            string line = lines[i] == null ? "" : lines[i];
            if (line == "unobserved(phase-absent)")
            {
                phaseAbsent += names.Length;
                continue;
            }
            present.Add(i + 1);
            if (CountPhaseFields(line, names, ref concrete, ref inputMissing, ref mismatch) != names.Length)
                mismatch = true;
        }
        for (int i = 0; i < required.Length; i++)
            if (!present.Contains(required[i])) missing.Add(required[i]);
        string verdict;
        if (mismatch) verdict = "INCOMPLETE(field-set-mismatch)";
        else if (missing.Count > 0) verdict = "INCOMPLETE(phase-absent:" + JoinValues(missing) + ")";
        else if (inputMissing > 0) verdict = "INCOMPLETE(input-missing)";
        else if (concrete + phaseAbsent + inputMissing != fieldCount) verdict = "INCOMPLETE(field-count)";
        else verdict = "PASS";
        return "role=" + role
            + " required=" + JoinValues(required)
            + " present=" + JoinValues(present)
            + " missing=[" + JoinValues(missing) + "]"
            + " verdict=" + verdict
            + " fields=" + fieldCount
            + " concrete=" + concrete
            + " phaseAbsent=" + phaseAbsent
            + " inputMissing=" + inputMissing
            // N5 is optional for the window verdict, but its state must be readable: without this
            // token a PASS could be mistaken for "the boss was observed retiring".
            + " n5=" + (result.PhaseAbsent[4] ? "phase-absent:5" : "observed");
    }
}

// <DRAGUN-SUMMARY-END>
