// Shared #84 native elevator boss fixture. Native character attack/damage are kept from the source.
// This is a test-only transport/observation harness, not product behavior.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;
using FullSerializer;

public sealed partial class RealPlayProbe
{
    [Serializable]
    public sealed class BossPresentationFixtureIdentity
    {
        public string testId;
        public int issue;
        public string bossGuid;
        public int targetFloor;
        public string routeKind = "elevator-direct";
        public string scene = "";
        public string expectedRoom;
        public float observationSeconds;
        // Multi-actor extension: primary guid is bossGuid, bossGuids lists every target in kill order
        // priority (first must equal bossGuid). Null/empty keeps the original single-target behaviour.
        public string[] bossGuids;
        // #93：换体会把目标换成血量更高的新体（普通 Dragun 3817.8 → 高级 5199.6），
        // 共享的 BossFixtureKillBudget（180s）按原体算，打不完就会出现「高级体活着但没死」。
        // 0 = 沿用共享常量；>0 时覆盖本票的击杀预算。
        public float killBudgetSeconds;
        // #619 最小通道夹具：observer 自己就写完了判据，不需要打完 boss。
        // 默认 true 保持所有既有夹具的原行为；false 时共享流程在 observer 收尾后直接结束，
        // 不再进 `BossFixtureKillBoss` 的击杀预算（否则 40 秒预算必然 `stage-timeout:kill`）。
        public bool killRequired = true;
    }
    [Serializable]
    public sealed class BossPresentationFixtureObservation
    {
        public string status = "INCOMPLETE(native-presentation-not-implemented)";
        public string N1 = "unobserved";
        public string N2 = "unobserved";
        public string N3 = "unobserved";
        public string N4 = "unobserved";
        public string N5 = "unobserved";
        public string notes = "bind native resources and begin/end evidence in the boss observer";
        // #114 six-dimension detail (ending sprite animation, lights, input locks, event list).
        public string notes2 = "";
    }
    private static BossPresentationFixtureIdentity BossFixtureRegistrationIdentity;
    private static Func<RealPlayProbe, RoomHandler, IEnumerator> BossFixtureObserver;
    // Optional teardown hook for the registered meter. A meter that is still accumulating when
    // the fixture returns can never publish its summary: its own post-death window and the
    // fixture's post-kill hold are both measured from the same death, and the meter's deadline is
    // set at its next sample, so the fixture always quits first (issue 92 t2/t4/t5/t6 all lost
    // DRAGUN-RESULT with a complete window behind them).
    private static Action<RealPlayProbe> BossFixtureObserverFinalize;
    private static BossPresentationFixtureObservation BossFixturePresentationObservation;
    // The Past early-exit hinges need "the observer saw the terminal settlement". Only the Past
    // driver knows how it reads that, and each driver is compiled alone next to this shared file:
    // naming its fields here made every other fixture fail its compile preflight with CS0103
    // (gorgun/ammoconda/... saw `HunterVictorySettlement` while the Hunter driver was not in the
    // source set). The driver hands its own reader over at registration instead.
    private static Func<RealPlayProbe, bool> BossFixtureSettlementReached;
    // Past scenes differ in how the player reaches the boss. Gunon's fs_bullet hands input back after
    // its opening and can simply be warped; fs_convict keeps the native "past" lock for the whole
    // opening and only walks the player in after its own talk chain, so its driver supplies the entry
    // pump and the completion predicate instead of the shared "input released" gate.
    private static Action<RealPlayProbe> BossFixturePastIntroTick;
    private static Func<RealPlayProbe, bool> BossFixturePastIntroDone;
    // Where the driver wants the players placed once its scene's opening has run. fs_convict's room
    // is L-shaped and walled off from the corridor the player lands in, so the authored walk-in gate
    // cannot be reached by walking; the shared Past entry does the placement, as it already does for
    // Gunon's room, and the scene's own gates then run unchanged.
    private static Func<RealPlayProbe, Vector2?> BossFixturePastArenaPoint;
    // Later placements the driver asks for while the observation window is running (fs_convict's
    // drive-out needs the players at the car). Read every frame; a null answer means "not now".
    private static Func<RealPlayProbe, Vector2?> BossFixturePastPlacementTick;
    private int BossFixtureTargetFloor
    {
        get
        {
            if (BossFixtureRegistrationIdentity != null && BossFixtureRegistrationIdentity.routeKind == "past-scene") return 0;
            int value;
            return int.TryParse(Arg("-etgm-boss-room-entry-target-floor"), out value)
                && value >= 1 && value <= 8 ? value : 0;
        }
    }
    private bool BossFixturePastRoute
    {
        get { return BossFixtureRegistrationIdentity != null && BossFixtureRegistrationIdentity.routeKind == "past-scene"; }
    }
    private int BossFixtureIssue
    {
        get { int value; return int.TryParse(Arg("-etgm-boss-room-entry-issue"), out value) ? value : 0; }
    }
    private static void RegisterBossPresentationFixture(BossPresentationFixtureIdentity identity,
        Func<RealPlayProbe, RoomHandler, IEnumerator> observer,
        BossPresentationFixtureObservation observation,
        Action<RealPlayProbe> finalize = null,
        Func<RealPlayProbe, bool> settlementReached = null,
        Action<RealPlayProbe> pastIntroTick = null,
        Func<RealPlayProbe, bool> pastIntroDone = null,
        Func<RealPlayProbe, Vector2?> pastArenaPoint = null,
        Func<RealPlayProbe, Vector2?> pastPlacementTick = null)
    {
        if (identity == null || observer == null || observation == null)
            throw new ArgumentNullException("named fixture registration");
        if (string.IsNullOrEmpty(identity.testId)
            || !System.Text.RegularExpressions.Regex.IsMatch(identity.testId,
                "^boss-presentation-[a-z][a-z0-9]*(?:-[a-z0-9]+)*-room$")
            || identity.testId.Contains("template") || identity.issue <= 0
            || identity.bossGuid == null || identity.bossGuid.Length != 32
            || (identity.routeKind != "elevator-direct" && identity.routeKind != "past-scene")
            || (identity.routeKind == "elevator-direct" && (identity.targetFloor < 1 || identity.targetFloor > 8))
            || (identity.routeKind == "past-scene" && (identity.targetFloor != 0 || string.IsNullOrEmpty(identity.scene)))
            || string.IsNullOrEmpty(identity.expectedRoom))
            throw new InvalidOperationException("Invalid named Boss fixture identity");
        if (identity.bossGuids != null && identity.bossGuids.Length > 0
            && !string.Equals(identity.bossGuids[0], identity.bossGuid, StringComparison.Ordinal))
            throw new InvalidOperationException("The first multi-actor guid must be the primary bossGuid");
        BossFixtureRegistrationIdentity = identity;
        BossFixtureObserver = observer;
        BossFixturePresentationObservation = observation;
        BossFixtureObserverFinalize = finalize;
        BossFixtureSettlementReached = settlementReached;
        BossFixturePastIntroTick = pastIntroTick;
        BossFixturePastIntroDone = pastIntroDone;
        BossFixturePastArenaPoint = pastArenaPoint;
        BossFixturePastPlacementTick = pastPlacementTick;
    }
    private void BossFixtureRequireRegistration()
    {
        // Each named driver registers itself. Resolve the entry by name through reflection instead of
        // a direct call: every driver is compiled alone next to this shared file, so naming another
        // driver's static method here fails the compile preflight for every fixture that excludes it.
        string entry = BossFixtureInstance == "boss-presentation-convict-past-room"
            ? "RegisterConvictBossFixtureObserver" : "RegisterBossFixtureObserver";
        MethodInfo registration = typeof(RealPlayProbe).GetMethod(entry,
            BindingFlags.Static | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        if (registration != null) registration.Invoke(null, null);
        if (BossFixtureRegistrationIdentity == null || BossFixtureObserver == null || BossFixturePresentationObservation == null)
            throw new InvalidOperationException("Unregistered Boss presentation fixture: " + BossFixtureInstance);
        if (BossFixtureRegistrationIdentity.testId != BossFixtureInstance
            || BossFixtureRegistrationIdentity.issue != BossFixtureIssue
            || BossFixtureRegistrationIdentity.targetFloor != BossFixtureTargetFloor
            || BossFixtureRegistrationIdentity.bossGuid != BossFixtureBossGuid
            || BossFixtureRegistrationIdentity.expectedRoom != BossFixtureRoomName)
            throw new InvalidOperationException("Named fixture identity does not match Issue/config arguments"
                + " registered=[testId=" + BossFixtureRegistrationIdentity.testId
                + " issue=" + BossFixtureRegistrationIdentity.issue
                + " floor=" + BossFixtureRegistrationIdentity.targetFloor
                + " guid=" + BossFixtureRegistrationIdentity.bossGuid
                + " room=" + BossFixtureRegistrationIdentity.expectedRoom + "]"
                + " argv=[testId=" + BossFixtureInstance
                + " issue=" + BossFixtureIssue
                + " floor=" + BossFixtureTargetFloor
                + " guid=" + BossFixtureBossGuid
                + " room=" + BossFixtureRoomName + "]");
        BossRoutePlan.Load(Arg("-etgm-route-plan"), Arg("-etgm-route-plan-sha256"),
            BossFixtureTargetFloor, BossFixtureBossGuid);
    }

    private string BossFixtureInstance { get { return Arg("-etgm-boss-room-entry") ?? ""; } }
    private string BossFixtureCase { get { return BossFixtureInstance; } }
    private string BossFixtureBossGuid { get { return Arg("-etgm-boss-room-entry-boss-guid") ?? ""; } }
    private List<string> BossFixtureTargetGuids()
    {
        List<string> guids = new List<string>();
        if (BossFixtureRegistrationIdentity != null && BossFixtureRegistrationIdentity.bossGuids != null)
        {
            for (int i = 0; i < BossFixtureRegistrationIdentity.bossGuids.Length; i++)
            {
                string guid = BossFixtureRegistrationIdentity.bossGuids[i];
                if (!string.IsNullOrEmpty(guid) && !guids.Contains(guid)) guids.Add(guid);
            }
        }
        if (guids.Count == 0 && BossRoutePlan.Current != null && BossRoutePlan.Current.multiActor)
        {
            for (int i = 0; i < BossRoutePlan.Current.bossGuids.Count; i++)
            {
                string guid = BossRoutePlan.Current.bossGuids[i];
                if (!string.IsNullOrEmpty(guid) && !guids.Contains(guid)) guids.Add(guid);
            }
        }
        if (guids.Count == 0) guids.Add(BossFixtureBossGuid);
        return guids;
    }
    private bool BossFixtureCombatTargetsPrimaryOnly
    {
        // A Past scene can contain non-boss combatants. route.bossGuids is the complete room
        // identity set, not an instruction to kill each of them: GuidePastController kills its
        // Dr. Wolf companion as part of the primary boss's authored death. Shooting that four-hit,
        // invulnerability-gated companion instead of the 1250 HP boss cannot finish the fight.
        get { return BossFixturePastRoute; }
    }
    private bool BossFixtureIsCombatTargetGuid(string guid)
    {
        if (BossFixtureCombatTargetsPrimaryOnly)
            return string.Equals(guid, BossFixtureBossGuid, StringComparison.Ordinal);
        return BossFixtureIsTargetGuid(guid);
    }
    private bool BossFixtureIsTargetGuid(string guid)
    {
        if (string.IsNullOrEmpty(guid)) return false;
        List<string> guids = BossFixtureTargetGuids();
        for (int i = 0; i < guids.Count; i++) if (string.Equals(guids[i], guid, StringComparison.Ordinal)) return true;
        return false;
    }
    private string BossFixtureTilesetName()
    {
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            return dungeon == null || dungeon.tileIndices == null ? "" : dungeon.tileIndices.tilesetId.ToString();
        }
        catch (Exception) { return ""; }
    }
    private string BossFixtureRoomName { get { return Arg("-etgm-boss-room-entry-room-name") ?? ""; } }
    private string BossFixtureRoomAllowed { get { return Arg("-etgm-boss-room-entry-room-allowed") ?? ""; } }
    private string BossFixtureRoomPattern { get { return Arg("-etgm-boss-room-entry-room-pattern") ?? ""; } }

    // Room-variant match (#80): the single-name path stays the historical Ordinal compare; the optional
    // allowed list / name pattern are additive and only consulted when the caller supplies them.
    private bool BossFixtureRoomNameAccepted(string actual)
    {
        if (string.IsNullOrEmpty(actual)) return false;
        if (string.Equals(actual, BossFixtureRoomName, StringComparison.Ordinal)) return true;
        string pattern = BossFixtureRoomPattern;
        if (!string.IsNullOrEmpty(pattern) && actual.StartsWith(pattern, StringComparison.Ordinal)) return true;
        string allowed = BossFixtureRoomAllowed;
        if (!string.IsNullOrEmpty(allowed))
        {
            string[] parts = allowed.Split(new char[] { ',' });
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(actual, parts[i].Trim(), StringComparison.Ordinal)) return true;
            }
        }
        return false;
    }
    private const float BossFixtureKillFraction = 0.05f;
    private const float BossFixtureGatherBudget = 180f;
    private const float BossFixtureIntroBudget = 150f;
    private const float BossFixtureKillBudget = 180f;
    // 票面可用 identity.killBudgetSeconds 覆盖（0 = 用共享常量）。
    // #93 换体后目标是 5199.6 血的高级体，按普通体的 180s 预算打不完。
    private static float BossFixtureKillBudgetSeconds
    {
        get
        {
            float over = BossFixtureRegistrationIdentity == null
                ? 0f : BossFixtureRegistrationIdentity.killBudgetSeconds;
            return over > 0f ? over : BossFixtureKillBudget;
        }
    }
    private const float BossFixtureOverallBudget = 600f;
    private const float BossFixturePostKillHoldDefault = 4f;
    // 原生 `m_shouldContinueFiring`：`forceFire` 只有在它为真时才被消费
    // （decompiled/PlayerController.cs:8491）。战斗循环用它判断「扳机是否已起振」。
    private static bool BossFixtureShouldContinueFiring(PlayerController player)
    {
        FieldInfo field = typeof(PlayerController).GetField("m_shouldContinueFiring",
            BindingFlags.Instance | BindingFlags.NonPublic);
        return field != null && (bool)field.GetValue(player);
    }

    private float BossFixturePostKillHoldSeconds
    {
        get
        {
            string raw = Arg("-etgm-boss-post-kill-hold-seconds");
            int parsed;
            if (string.IsNullOrEmpty(raw)) return BossFixturePostKillHoldDefault;
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)
                ? (float)parsed : -1f;
        }
    }
    private bool BossFixturePostKillHoldValid()
    {
        float seconds = BossFixturePostKillHoldSeconds;
        return seconds >= 1f && seconds <= 900f;
    }
    private const int BossFixtureShotHz = 10;
    private bool BossPresentationFixtureObservationMode;
    private float BossFixtureObserveUntil;
    private bool BossFixtureMode
    {
        get { return Arg("-etgm-boss-presentation-fixture") == "true"
            && System.Text.RegularExpressions.Regex.IsMatch(BossFixtureInstance,
                "^boss-presentation-[a-z][a-z0-9]*(?:-[a-z0-9]+)*-room$"); }
    }
    private string BossFixtureStage = "start";
    private string BossFixtureProblem;
    // Group-3: the shared supervisor owns the single snapshot publication point so every fixture
    // gets phase snapshots without touching its own driver.  Counters are per role.
    private int BossFixtureSnapshots;
    private int BossFixtureFinalSnapshots;
    private int BossFixtureObserverFinalized;
    private int BossFixtureFinalPublished;
    private int BossFixturePhaseSeq;
    private int BossFixturePhaseSamples;
    private string BossFixtureLastSnapshotPhase = "";
    private string BossFixtureTeardown = "skipped:not-registered";
    private string BossFixtureTeardownException = "-";

    internal int BossFixtureSnapshotsPublished { get { return BossFixtureSnapshots; } }
    internal int BossFixtureFinalSnapshotsPublished { get { return BossFixtureFinalSnapshots; } }
    private bool BossFixtureEvidenceWritten;
    private float BossFixtureStarted;
    private string BossFixtureTransport = "none";
    private string BossFixtureDepartPath = "none";
    private int BossFixtureElevatorScanned;
    private int BossFixtureFloorBefore = -1;
    private int BossFixtureFloorAfter = -1;
    private float BossFixtureFloor1ReadySeconds = -1f;
    private float BossFixtureFloor2ReadySeconds = -1f;
    private int BossFixtureSlot = -1;
    private string BossFixturePinAuthorityState = "-";
    private RoomHandler BossFixtureRoom;
    private string BossFixtureRoomNameState = "-";
    private string BossFixtureRoomGuid = "-";
    private string BossFixtureRoomFingerprint = "-";
    private int BossFixtureBossPlacedCount = -1;
    private int BossFixtureRoomBossActors;
    private int BossFixtureBossGuidMatches;
    private string BossFixtureBossGuidSeen = "-";
    private bool BossFixturePinBossRoom
    {
        get { return string.Equals(Arg("-etgm-boss-pin-room"), "true", StringComparison.OrdinalIgnoreCase); }
    }
    private int BossFixtureSeed
    {
        get { int value; return int.TryParse(Arg("-etgm-boss-seed"), out value) ? value : 0; }
    }
    private string BossFixtureSeedBaseline = "-";
    private PrototypeDungeonRoom BossFixturePinnedRoom;
    private string BossFixturePinResolveHow = "-";
    private int BossFixturePinArmWrites;
    private string BossFixturePinAuditHow = "-";
    private string BossFixturePinAuditRoomName = "-";
    private string BossFixturePinAuditGuid = "-";
    private string BossFixturePinAuditFingerprint = "-";
    private int BossFixturePinAuditPlaced = -1;
    private bool BossFixturePinAuditRan;
    private bool BossFixturePinAuditMatched;
    private bool BossFixturePinUsed;
    private readonly List<string> BossFixtureKillOrder = new List<string>();
    private string BossFixtureDungeonShaState = "-";
    private string BossFixtureGatherFailure = "-";
    private BossRoomGatherResult BossFixtureGather = new BossRoomGatherResult();
    private int BossFixtureBoardings;
    private int BossFixtureIntroStartFrame = -1;
    private int BossFixtureIntroEndFrame = -1;
    private bool BossFixtureIntroSeen;
    private bool BossFixtureCardSeen;
    private bool BossFixtureBarSeen;
    private float BossFixtureIntroSeconds = -1f;
    private int BossFixtureClientIntroFrames;
    private readonly List<int> BossFixtureClientIntroSprites = new List<int>();
    private readonly List<int> BossFixtureClientPhases = new List<int>();
    private int BossFixtureX70Flags;
    private int BossFixtureX70FlagsRaw = -1;
    private string BossFixtureX70FlagsState = "MISSING(x70Flags)";
    private bool BossFixtureHealthZero;
    private string BossFixtureHealthZeroSource = "-";
    private string BossFixtureFixtureHealth = "MISSING(fixtureHealth)";
    private string BossFixtureFixtureHealthRequested = "MISSING(fixtureHealthRequested)";
    private string BossFixtureFixtureHealthNoRefill = "MISSING(fixtureHealthNoRefill)";
    private int BossFixtureHealthZeroFrame = -1;
    private bool BossFixtureDeathChain;
    private bool BossFixtureKillCam;
    private bool BossFixtureRoomClearedState;
    private string BossFixtureGunName = "-";
    private int BossFixtureGunId = -1;
    private int BossFixtureGunShots;
    private int BossFixtureDodges;
    private float BossFixtureFightSeconds = -1f;
    private bool BossFixtureWaitOk;
    private string BossFixtureWaitLabel = "-";
    private readonly List<Dictionary<string, object>> BossFixtureCameraRows = new List<Dictionary<string, object>>();

    private string BossFixtureCameraView
    {
        get { return Arg("-etgm-camera-view") ?? "room"; }
    }

    private int BossFixtureReadSlot()
    {
        // 读不到 != slot 0：返回 -1 让「未知角色」与「真的是主机」可区分（minos R23 / #92 的 fail-open 教训）。
        try { return (int)Field<byte>("mySlot"); }
        catch (Exception) { return -1; }
    }

    private int BossFixtureFloorCounter()
    {
        try { return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor"); }
        catch (Exception) { return -1; }
    }

    private int BossFixtureCurrentFloor()
    {
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            if (dungeon == null || dungeon.tileIndices == null) return 0;
            GlobalDungeonData.ValidTilesets tileset = dungeon.tileIndices.tilesetId;
            if (tileset == GlobalDungeonData.ValidTilesets.CASTLEGEON) return 1;
            if (tileset == GlobalDungeonData.ValidTilesets.GUNGEON) return 2;
            if (tileset == GlobalDungeonData.ValidTilesets.MINEGEON) return 3;
            if (tileset == GlobalDungeonData.ValidTilesets.CATACOMBGEON) return 4;
            // The mapping stopped at floor 4, so every floor-5 window reported 0 and every
            // route.json expecting floor:5 failed MismatchCode with a floor of 0 - for a window
            // that really was on the Forge (issue 92 t4: route row floor=0, tileset=FORGEGEON,
            // transport.floorAfter=5, room=DraGunRoom01). Returning 0 for a known tileset is the
            // same failure mode as no mapping at all: it silently reads as floor zero. Cover the
            // whole enum so a future floor cannot repeat it.
            if (tileset == GlobalDungeonData.ValidTilesets.FORGEGEON) return 5;
            if (tileset == GlobalDungeonData.ValidTilesets.HELLGEON) return 6;
            if (tileset == GlobalDungeonData.ValidTilesets.SPACEGEON) return 7;
            if (tileset == GlobalDungeonData.ValidTilesets.PHOBOSGEON) return 8;
        }
        catch (Exception) { }
        return 0;
    }

    // Same compound readiness the main run uses for "native floor N": session started, floor counter,
    // not loading/foyer, local player settled, native descriptor ready and the generation-authority floor
    // applied. Reading a level object before this point is exactly the pilot's fixture read-timing defect.
    private bool BossFixtureFloorReady(int expected)
    {
        try
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return false;
            return Field<bool>("sessionStarted")
                && Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == expected
                && !gm.IsFoyer && !gm.IsLoadingLevel && gm.PrimaryPlayer != null
                && gm.Dungeon != null && gm.Dungeon.data != null
                && gm.PrimaryPlayer.CurrentRoom != null && !gm.PrimaryPlayer.IsInputOverridden
                && !gm.PrimaryPlayer.IsFalling
                && Convert.ToBoolean(Call("NativeFloorReady", Field<object>("currentFloorDescriptor")))
                && (role == "A" ? Field<int>("hostGenAuthorityFloor") == expected
                    : Field<int>("lastFollowedFloor") == expected);
        }
        catch (Exception) { return false; }
    }

    private RoomHandler BossFixtureFindFloorBossRoom()
    {
        try
        {
            Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
            if (dungeon == null || dungeon.data == null || dungeon.data.rooms == null) return null;
            for (int i = 0; i < dungeon.data.rooms.Count; i++)
            {
                RoomHandler room = dungeon.data.rooms[i];
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) continue;
                if (room.area.PrototypeRoomBossSubcategory != PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS) continue;
                return room;
            }
        }
        catch (Exception) { }
        return null;
    }

    private static string BossFixtureName(RoomHandler room)
    {
        if (room == null) return null;
        try { return room.GetRoomName(); }
        catch (Exception) { return null; }
    }

    private int BossFixturePlacedBossCount(RoomHandler room)
    {
        int count = 0;
        try
        {
            if (room == null || room.area == null) return -1;
            RuntimePrototypeRoomData runtime = room.area.runtimePrototypeData;
            if (runtime != null)
            {
                count += BossFixtureCountPlaced(runtime.placedObjects);
                if (runtime.additionalObjectLayers != null)
                {
                    for (int i = 0; i < runtime.additionalObjectLayers.Count; i++)
                    {
                        PrototypeRoomObjectLayer layer = runtime.additionalObjectLayers[i];
                        if (layer != null) count += BossFixtureCountPlaced(layer.placedObjects);
                    }
                }
            }
            PrototypeDungeonRoom proto = room.area.prototypeRoom;
            if (count == 0 && proto != null)
                count += RealPlayBossRoomEntry.PlacedGuidCount(proto, BossFixtureBossGuid);
        }
        catch (Exception) { }
        return count;
    }

    private int BossFixtureCountPlaced(List<PrototypePlacedObjectData> placed)
    {
        if (placed == null) return 0;
        int count = 0;
        for (int i = 0; i < placed.Count; i++)
        {
            PrototypePlacedObjectData entry = placed[i];
            if (entry == null || string.IsNullOrEmpty(entry.enemyBehaviourGuid)) continue;
            if (string.Equals(entry.enemyBehaviourGuid, BossFixtureBossGuid, StringComparison.OrdinalIgnoreCase))
                count++;
        }
        return count;
    }

    private string BossFixtureDungeonSha()
    {
        try
        {
            uint value = Convert.ToUInt32(Call("LocalLayoutHash"));
            return value.ToString("X8");
        }
        catch (Exception) { return "-"; }
    }

    private string BossFixtureForbiddenTransport()
    {
        string progression = Arg("-etgm-floor-progression");
        string startFloor = Arg("-etgm-progression-start-floor");
        int parsed;
        bool jumped = startFloor != null && int.TryParse(startFloor, out parsed) && parsed > 1;
        if (string.Equals(progression, "true", StringComparison.OrdinalIgnoreCase) || jumped)
            return "INVALID(fixture:transport-not-native:floor-progression-or-start-floor)";
        return "none";
    }

    private void BossFixtureLogBoth(string line)
    {
        Log("BOSS-FIXTURE " + line);
        Logger.LogInfo("BOSS-FIXTURE " + line);
    }

    // #85/#86 capability: the driver supplies the fixture-health triple explicitly; a missing
    // call keeps MISSING(<field>) in the receipt instead of inventing 0/false. This is the
    // collection channel only, not #316's per-frame instrumentation.
    private void BossFixtureProvideFixtureHealth(float health, float requested, bool noRefill)
    {
        BossFixtureFixtureHealth = health.ToString("0.0", CultureInfo.InvariantCulture);
        BossFixtureFixtureHealthRequested = requested.ToString("0.0", CultureInfo.InvariantCulture);
        BossFixtureFixtureHealthNoRefill = noRefill ? "true" : "false";
    }

    // Teardown owns the last word over the meter it registered. Bounded by the meter's own guard:
    // a meter that already summarized ignores the call, so an early teardown cannot double-publish.
    private void BossFixtureFinalizeObserver()
    {
        Action<RealPlayProbe> finalize = BossFixtureObserverFinalize;
        if (finalize == null) return;
        try { finalize(this); }
        catch (Exception error)
        {
            BossFixtureLogBoth("OBSERVER-FINALIZE-FAILED role=" + role + " "
                + error.GetType().Name + ": " + error.Message);
        }
    }

    private void BossFixtureFail(string status, string detail)
    {
        BossFixtureProblem = status;
        BossFixtureStage = "failed";
        BossFixtureLogBoth("FAIL " + status + " detail=" + (detail ?? "-"));
        BossFixtureEvidence();
    }

    // Resolve the target floor through the game's own normal-floor chain, not a guessed table.
    // GetNextTileset/GetTargetLevelIndexFromSavedTileset are native GameManager data; if the
    // chain cannot prove the requested floor, pinning stays off with an explicit failure code.
    private bool BossFixtureTryTargetTileset(out GlobalDungeonData.ValidTilesets tileset)
    {
        tileset = GlobalDungeonData.ValidTilesets.CASTLEGEON;
        GameManager gm = GameManager.Instance;
        if (gm == null) return false;
        if (BossFixtureTargetFloor < 1) return false;
        for (int floor = 1; floor < BossFixtureTargetFloor; floor++)
        {
            tileset = gm.GetNextTileset(tileset);
            if (gm.GetTargetLevelIndexFromSavedTileset(tileset) != floor + 1) return false;
        }
        return gm.GetTargetLevelIndexFromSavedTileset(tileset) == BossFixtureTargetFloor;
    }

    private bool BossFixtureResolvePin()
    {
        if (!BossFixturePinBossRoom) return true;
        if (!BossFixtureIsHostAuthority())
        {
            // 客机不选房 ⇒ 解析/钉房没有意义；保持 PinnedRoom=null 让 arm 路径整体空转。
            BossFixtureLogBoth("pin resolve n/a(client-not-boss-authority) role=" + role + " slot=" + BossFixtureSlot);
            return true;
        }
        GlobalDungeonData.ValidTilesets tileset;
        string how;
        PrototypeDungeonRoom pinned;
        if (BossFixtureTryTargetTileset(out tileset))
        {
            if (!RealPlayBossRoomEntry.SelectBossRoom(tileset, BossFixtureBossGuid,
                    BossFixtureRoomName, out pinned, out how))
            {
                // #610：现役解析只遍历 `BossFloorData`；`overrideExactRoom` 指定的房间要靠名字取。
                if (string.IsNullOrEmpty(BossFixtureRoomName)
                    || !RealPlayBossRoomEntry.ResolveByName(BossFixtureRoomName, out pinned, out how))
                {
                    BossFixtureFail("INVALID(fixture:pin-resolve-failed)", how);
                    return false;
                }
            }
        }
        else if (!string.IsNullOrEmpty(BossFixtureRoomName)
            && RealPlayBossRoomEntry.ResolveByName(BossFixtureRoomName, out pinned, out how))
        {
            // #610：`FusebombRoom01` 这类由 `overrideExactRoom` 指定的房间不在 tileset 链上，
            // 没有「目标层 tileset」可算；夹具点名了房间就按名字取原型。其余情况照旧报错。
        }
        else
        {
            BossFixtureFail("INVALID(fixture:pin-unsupported-floor)",
                "targetFloor=" + BossFixtureTargetFloor + " native chain did not resolve a tileset");
            return false;
        }
        BossFixturePinnedRoom = pinned;
        BossFixturePinResolveHow = how;
        // 选房入口钩子：resolve 完立刻登记，SelectBossRoom 被调用时先写 pin 再选房（见 RealPlayBossRoomEntry.cs）。
        BossRoomPinSelectHook.TargetFloor = BossFixtureTargetFloor;
        BossRoomPinSelectHook.Arm(pinned);
        BossFixtureLogBoth("pin resolve " + how);
        return true;
    }

    // 选房是**主机权威**：客机的 SelectBossRoom() 不会被调用（GO-77b3：B 侧 selects=0 而 A 侧 selects=4）。
    // 所以 pin 相关的解析/arm/审计只对 slot==0 生效；客机侧记 n/a，不记失败。
    private bool BossFixtureSlotKnown()
    {
        return BossFixtureSlot >= 0;
    }

    private bool BossFixtureIsHostAuthority()
    {
        // 未知角色一律**不算 host**（fail-loud 由 FinishPin 的 slot-unknown 负责），绝不默认成主机。
        return BossFixtureSlot == 0;
    }

    private string BossFixturePinAuthority()
    {
        return BossFixtureIsHostAuthority() ? "host" : "client(n/a)";
    }

    private void BossFixtureArmPin()
    {
        if (!BossFixturePinBossRoom || BossFixturePinnedRoom == null) return;
        if (!BossFixtureIsHostAuthority()) return;
        int current = BossFixtureCurrentFloor();
        if (current < BossFixtureTargetFloor - 1) return;
        int before = BossFixturePinArmWrites;
        RealPlayBossRoomEntry.Arm(BossFixturePinnedRoom, ref BossFixturePinArmWrites);
        if (before == 0 && BossFixturePinArmWrites == 1)
        {
            BossFixtureLogBoth("pin arm-first currentFloor=" + current
                + " targetFloor=" + BossFixtureTargetFloor
                + " pinned=" + BossFixturePinnedRoom.name + "/" + BossFixturePinnedRoom.GUID);
        }
    }

    private bool BossFixtureFinishPin()
    {
        if (!BossFixturePinBossRoom) return true;
        RealPlayBossRoomEntry.Clear();
        BossRoomPinSelectHook.TargetFloor = BossFixtureTargetFloor;
        if (!BossFixtureSlotKnown())
        {
            // 反射读不到 mySlot ≠ 主机；宁可红在这里，也不要给出「看起来合理的 host 判定」。
            BossFixtureFail("INVALID(fixture:slot-unknown)",
                "mySlot unreadable; role=" + role + " " + BossRoomPinSelectHook.Receipt());
            return false;
        }
        if (!BossFixtureIsHostAuthority())
        {
            // 客机侧 selects=0 是**结构性事实**，不是失败：选房由主机权威完成（GO-77b3 实测 A=4 / B=0）。
            BossFixturePinAuthorityState = "client(n/a)";
            BossFixtureLogBoth("pin hook n/a(client-not-boss-authority) role=" + role + " slot=" + BossFixtureSlot
                + " " + BossRoomPinSelectHook.Receipt());
            return true;
        }
        BossFixturePinAuthorityState = "host";
        // 选房入口钩子必须真的被调用过：writes=0 说明 SelectBossRoom 从未经过钩子，pin 必然没参与选房。
        BossFixtureLogBoth("pin hook role=" + role + " slot=" + BossFixtureSlot
            + " pinAuthority=" + BossFixturePinAuthorityState + " " + BossRoomPinSelectHook.Receipt());
        // 失败码细分（PREREG 7.27.3）：selects==0 只能说明「钩子装好之后没有 select」，
        // 最常见原因是钩子装晚（floor 1 的生成早于安装）；只有当 select 真的发生过、但第一次没 arm，
        // 才是真正的时序竞态。两者混用会把 windows 的诊断带偏一整轮。
        if (BossRoomPinSelectHook.Selects <= 0)
        {
            BossFixtureFail("INVALID(fixture:pin-hook-installed-after-generation)",
                "no select after hook install; " + BossRoomPinSelectHook.Receipt());
            return false;
        }
        if (!BossRoomPinSelectHook.FirstSelectArmed)
        {
            BossFixtureFail("INVALID(fixture:pin-never-select)",
                "hook did not arm before first select; " + BossRoomPinSelectHook.Receipt());
            return false;
        }
        BossRoomPinSelectHook.Disarm();
        if (BossFixturePinArmWrites <= 0)
        {
            // Do not let a room that merely happened to match pass as a pin result.
            BossFixtureFail("INVALID(fixture:pin-audit-failed)",
                "armWrites=0; PriorFloorSelectedBossRoom was never written");
            return false;
        }
        BossRoomFingerprint fp;
        string how;
        RoomHandler audited = null;
        try
        {
            audited = RealPlayBossRoomEntry.AuditFloor(BossFixturePinnedRoom, out fp, out how);
            BossFixturePinAuditRan = true;
        }
        catch (Exception error)
        {
            BossFixtureFail("INVALID(fixture:pin-audit-failed)", "AuditFloor threw " + error.GetType().Name + ": " + error.Message);
            return false;
        }
        BossFixturePinAuditHow = how;
        if (!BossFixturePinAuditRan)
        {
            BossFixtureFail("INVALID(fixture:pin-audit-failed)", "AuditFloor did not run");
            return false;
        }
        if (audited == null)
        {
            BossFixtureFail("INVALID(fixture:pin-audit-failed)", "no auditable FLOOR_BOSS room; " + how);
            return false;
        }
        string name = BossFixtureName(audited);
        BossFixturePinAuditRoomName = name ?? "-";
        BossFixturePinAuditGuid = fp.guid ?? "-";
        BossFixturePinAuditPlaced = BossFixturePlacedBossCount(audited);
        BossFixturePinAuditFingerprint = fp.Describe();
        BossFixturePinAuditMatched = !string.IsNullOrEmpty(name)
            && BossFixturePinnedRoom != null
            && BossFixturePinAuditPlaced > 0
            && string.Equals(name, BossFixturePinnedRoom.name, StringComparison.Ordinal)
            && string.Equals(fp.guid, BossFixturePinnedRoom.GUID, StringComparison.OrdinalIgnoreCase);
        BossFixtureLogBoth("pin audit floor=" + BossFixtureCurrentFloor()
            + " generated=" + (name ?? "-")
            + " pinned=" + (BossFixturePinnedRoom == null ? "<none>" : BossFixturePinnedRoom.name)
            + " guid=" + fp.guid
            + " placed=" + BossFixturePinAuditPlaced
            + " matched=" + (BossFixturePinAuditMatched ? 1 : 0)
            + " armWrites=" + BossFixturePinArmWrites
            + " how=" + how);
        if (!BossFixturePinAuditMatched)
        {
            BossFixtureFail("INVALID(fixture:pin-audit-failed)",
                "generated=" + (name ?? "<none>") + " pinned="
                + (BossFixturePinnedRoom == null ? "<none>" : BossFixturePinnedRoom.name)
                + " guid=" + fp.guid + " placed=" + BossFixturePinAuditPlaced + " fp=" + fp.Describe() + " how=" + how);
            return false;
        }
        BossFixturePinUsed = true;
        return true;
    }

    private IEnumerator BossFixtureWait(string label, Func<bool> predicate, float seconds)
    {
        BossFixtureWaitLabel = label;
        BossFixtureWaitOk = false;
        BossFixtureLogBoth("WAIT " + label + " budget=" + seconds.ToString("0", CultureInfo.InvariantCulture));
        float started = Time.realtimeSinceStartup;
        float until = started + seconds;
        float nextLog = started + 10f;
        while (true)
        {
            BossFixtureArmPin();
            bool ok = false;
            try { ok = predicate(); }
            catch (Exception) { ok = false; }
            if (ok)
            {
                BossFixtureWaitOk = true;
                BossFixtureLogBoth("READY " + label + " seconds="
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture));
                yield break;
            }
            if (Time.realtimeSinceStartup >= until)
            {
                BossFixtureLogBoth("TIMEOUT " + label + " seconds="
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture));
                yield break;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog += 10f;
                BossFixtureLogBoth("wait " + label + " elapsed="
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture)
                    + " floorCounter=" + BossFixtureFloorCounter()
                    + " currentFloor=" + BossFixtureCurrentFloor());
            }
            yield return null;
        }
    }

    private ElevatorDepartureController BossFixtureFindElevator(out int scanned)
    {
        scanned = 0;
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;
        ElevatorDepartureController[] found = Resources.FindObjectsOfTypeAll<ElevatorDepartureController>();
        if (found == null) return null;
        ElevatorDepartureController best = null;
        for (int i = 0; i < found.Length; i++)
        {
            ElevatorDepartureController elevator = found[i];
            if (elevator == null || elevator.spawnTransform == null) continue;
            if (!elevator.gameObject.scene.IsValid()) continue;
            scanned++;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(elevator.spawnTransform.position.x),
                Mathf.FloorToInt(elevator.spawnTransform.position.y));
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) continue;
            RoomHandler home = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (home == null || home.IsSecretRoom) continue;
            if (best == null || (!best.gameObject.activeInHierarchy && elevator.gameObject.activeInHierarchy))
                best = elevator;
        }
        return best;
    }

    private string BossFixtureElevatorState(ElevatorDepartureController elevator)
    {
        try
        {
            FieldInfo field = typeof(ElevatorDepartureController).GetField("m_isArrived",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return "unknown";
            object value = field.GetValue(elevator);
            return value == null ? "null" : value.ToString();
        }
        catch (Exception) { return "unknown"; }
    }

    // <PLUGIN-COUNTER-BEGIN>
    // Product-side plugin counters are reached by reflection only. Two traps are pinned here so
    // the offline gate can keep them pinned: the plugin type is namespaced
    // (EtgMultiplayer.EtgMultiplayerPlugin) and Instance is a static FIELD, not a property.
    // An unreadable counter must stay -1 so the receipt prints unobserved(input-missing:<field>);
    // it must never degrade to 0.
    internal static class BossFixturePluginCounterCore
    {
        internal const string PluginTypeName = "EtgMultiplayer.EtgMultiplayerPlugin";
        internal const string InstanceMemberName = "Instance";

        internal static Type ResolveType(Assembly[] assemblies, string typeName)
        {
            if (assemblies == null || string.IsNullOrEmpty(typeName)) return null;
            for (int i = 0; i < assemblies.Length; i++)
            {
                if (assemblies[i] == null) continue;
                Type found = assemblies[i].GetType(typeName, false);
                if (found != null) return found;
            }
            return null;
        }

        internal static object ReadInstance(Type pluginType)
        {
            if (pluginType == null) return null;
            FieldInfo field = pluginType.GetField(InstanceMemberName,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return field == null ? null : field.GetValue(null);
        }

        internal static int ReadCounter(object plugin, string counterName)
        {
            if (plugin == null || string.IsNullOrEmpty(counterName)) return -1;
            FieldInfo field = plugin.GetType().GetField(counterName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return -1;
            object value = field.GetValue(plugin);
            return value == null ? -1 : Convert.ToInt32(value);
        }

        internal static int Read(Assembly[] assemblies, string typeName, string counterName)
        {
            try
            {
                object plugin = ReadInstance(ResolveType(assemblies, typeName));
                return ReadCounter(plugin, counterName);
            }
            catch (Exception) { return -1; }
        }
    }
    // </PLUGIN-COUNTER-END>
    private int BossFixturePluginCounter(string name)
    {
        return BossFixturePluginCounterCore.Read(AppDomain.CurrentDomain.GetAssemblies(),
            BossFixturePluginCounterCore.PluginTypeName, name);
    }

    private BossFixtureElevatorDiagnostics.Sample BossFixtureElevatorSample(ElevatorDepartureController elevator)
    {
        BossFixtureElevatorDiagnostics.Sample sample = new BossFixtureElevatorDiagnostics.Sample();
        sample.Role = role;
        sample.Instance = elevator == null ? null : elevator.name + "#" + elevator.GetInstanceID();
        try
        {
            string state = BossFixtureElevatorState(elevator);
            sample.ArrivedState = (state == "unknown" || state == "null") ? "" : state;
            object animator = BossFixtureMemberValue(elevator, "elevatorAnimator");
            if (animator != null)
            {
                object clip = BossFixtureMemberValue(animator, "CurrentClip");
                sample.Clip = clip == null ? "" : ((string)BossFixtureMemberValue(clip, "name") ?? "");
                object completed = BossFixtureMemberValue(animator, "AnimationCompleted");
                sample.CompletedHooks = completed == null ? 0 : ((Delegate)completed).GetInvocationList().Length;
            }
        }
        catch (Exception) { }
        sample.DepartPath = BossFixtureDepartPath;
        sample.FloorBefore = BossFixtureFloorBefore;
        sample.FloorAfter = BossFixtureFloorCounter();
        sample.Enqueued = BossFixturePluginCounter("deferredFloorEnqueued");
        sample.Consumed = BossFixturePluginCounter("deferredFloorConsumed");
        return sample;
    }

    private void BossFixtureLogElevatorDiag(ElevatorDepartureController elevator, string phase)
    {
        try
        {
            string line = BossFixtureElevatorDiagnostics.Describe(BossFixtureElevatorSample(elevator));
            BossFixtureLogBoth("elevator-diag phase=" + phase + " " + line);
        }
        catch (Exception e)
        {
            BossFixtureLogBoth("elevator-diag phase=" + phase + " failed=" + e.Message);
        }
    }
    private object BossFixtureMemberValue(object target, string name)
    {
        if (target == null) return null;
        Type type = target.GetType();
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null) return field.GetValue(target);
        PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return property != null && property.CanRead ? property.GetValue(target, null) : null;
    }

    private IEnumerator BossFixtureDescend()
    {
        BossFixtureStage = "descend";
        GameManager gm = GameManager.Instance;
        PlayerController player = gm == null ? null : gm.PrimaryPlayer;
        if (player == null)
        {
            BossFixtureFail(BossFixtureElevatorGate.Code, BossFixtureElevatorGate.DetailNoPlayer);
            yield break;
        }
        ElevatorDepartureController elevator = null;
        int scanned = 0;
        float findUntil = Time.realtimeSinceStartup + 30f;
        while (elevator == null && Time.realtimeSinceStartup < findUntil)
        {
            BossFixtureArmPin();
            elevator = BossFixtureFindElevator(out scanned);
            if (elevator == null) yield return null;
        }
        BossFixtureElevatorScanned = scanned;
        if (elevator == null || elevator.spawnTransform == null)
        {
            BossFixtureLogBoth("transport=descend:warp-elevator result=no-elevator scanned=" + scanned);
            BossFixtureFail(BossFixtureElevatorGate.Code, BossFixtureElevatorGate.DetailNoElevator(scanned));
            yield break;
        }
        BossFixtureFloorBefore = BossFixtureFloorCounter();
        Vector2 platform = (Vector2)elevator.spawnTransform.position;
        Vector2 offset = new Vector2((BossFixtureSlot % 2) * 0.8f - 0.4f,
            (BossFixtureSlot / 2) * 0.6f - 0.3f);
        player.ClearInputOverride("etgm-gorgun-room");
        player.WarpToPoint(platform + offset, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        BossFixtureLogBoth("elevator found scanned=" + scanned + " platform=" + platform
            + " state=" + BossFixtureElevatorState(elevator)
            + " instance=" + elevator.name + "#" + elevator.GetInstanceID()
            + " floorBefore=" + BossFixtureFloorBefore);
        BossFixtureLogElevatorDiag(elevator, "found");
        float arrivalUntil = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < arrivalUntil
            && BossFixtureElevatorState(elevator) != "Ready"
            && BossFixtureFloorCounter() <= BossFixtureFloorBefore)
        {
            BossFixtureArmPin();
            yield return null;
        }
        BossFixtureDepartPath = "platform-trigger";
        int attempts = 0;
        float departUntil = Time.realtimeSinceStartup + 45f;
        float retryAt = Time.realtimeSinceStartup + 6f;
        while (Time.realtimeSinceStartup < departUntil
            && BossFixtureFloorCounter() <= BossFixtureFloorBefore)
        {
            BossFixtureArmPin();
            if (Time.realtimeSinceStartup >= retryAt && attempts < 4)
            {
                attempts++;
                Vector2 away = platform + new Vector2(attempts % 2 == 0 ? 6.5f : -6.5f, 0f);
                BossFixtureLogBoth("platform-trigger retry=" + attempts
                    + " state=" + BossFixtureElevatorState(elevator));
                player.WarpToPoint(away, false, true);
                yield return null;
                yield return null;
                player.WarpToPoint(platform + offset, false, true);
                retryAt = Time.realtimeSinceStartup + 6f;
            }
            yield return null;
        }
        if (BossFixtureFloorCounter() <= BossFixtureFloorBefore && role == "A")
        {
            // The native elevator's own public departure method: still the game elevator and its own
            // DelayedLoadNextLevel, never a tests-only LoadLevel/LoadCustomFlowForDebug call.
            BossFixtureDepartPath = "native-DoDeparture-fallback";
            BossFixtureLogBoth("platform-trigger did not advance; calling the elevator's own DoDeparture()"
                + " target=" + elevator.name + "#" + elevator.GetInstanceID()
                + " state=" + BossFixtureElevatorState(elevator));
            elevator.DoDeparture();
        }
        float counterUntil = Time.realtimeSinceStartup + 60f;
        while (Time.realtimeSinceStartup < counterUntil
            && BossFixtureFloorCounter() <= BossFixtureFloorBefore)
        {
            BossFixtureArmPin();
            yield return null;
        }
        BossFixtureFloorAfter = BossFixtureFloorCounter();
        BossFixtureLogElevatorDiag(elevator, "after-depart");
        if (BossFixtureFloorAfter <= BossFixtureFloorBefore)
        {
            BossFixtureFail(BossFixtureElevatorGate.Code,
                BossFixtureElevatorGate.DetailCounter(BossFixtureFloorBefore, BossFixtureFloorAfter, BossFixtureDepartPath));
            yield break;
        }
        BossFixtureTransport = "descend:warp-elevator";
        BossFixtureLogBoth("transport=descend:warp-elevator before=" + BossFixtureFloorBefore
            + " after=" + BossFixtureFloorAfter
            + " departPath=" + BossFixtureDepartPath
            + " elevatorScanned=" + scanned);
    }

    private bool BossFixtureIntroRunning()
    {
        try
        {
            if (role == "A") return GameManager.IsBossIntro;
            return Field<bool>("clientBossIntro");
        }
        catch (Exception) { return false; }
    }

    private bool BossFixtureCardVisible()
    {
        try
        {
            GameUIRoot root = GameUIRoot.Instance;
            if (root == null) return false;
            // The boss card is hosted by the same controller that owns the boss bar, and the native
            // intro picks that controller from HealthHaver.bossHealthBar
            // (decompiled/GenericIntroDoer.cs:577-588): VerticalBar -> bossControllerSide,
            // SecondaryBar -> bossController2, otherwise bossController. A probe that only looks at
            // bossController therefore reports card=0 for every boss whose prefab uses a vertical or
            // combined bar - High Dragun is bossHealthBar=5 (VerticalBar), as are AdvancedDraGun,
            // MetalGearRat, DemonWall, Megalich and the final-boss actors. Issue 92 read card=0 on
            // the authority in all five windows while every MainBar boss read card=1.
            GameUIBossHealthController[] controllers = { root.bossController, root.bossController2, root.bossControllerSide };
            for (int i = 0; i < controllers.Length; i++)
            {
                GameUIBossHealthController controller = controllers[i];
                if (controller == null) continue;
                BossCardUIController card = (BossCardUIController)typeof(GameUIBossHealthController)
                    .GetField("m_extantBosscard", Hidden).GetValue(controller);
                if (card != null && card.bossSprite != null && card.bossSprite.IsVisible
                    && card.bossSprite.Texture != null) return true;
            }
            return false;
        }
        catch (Exception) { return false; }
    }

    private bool BossFixtureBarVisible()
    {
        try { return GameUIRoot.Instance != null && GameUIRoot.Instance.BossHealthBarVisible; }
        catch (Exception) { return false; }
    }

    private void BossFixtureObserveClientIntro()
    {
        if (BossFixtureObserver == null) return;
        // Observe actual intro only when a Boss-specific observer supplies real sampling.
        try
        {
            if (Field<bool>("clientBossIntro")) BossFixtureClientIntroFrames++;
            tk2dSpriteAnimator[] animators = UnityEngine.Object.FindObjectsOfType<tk2dSpriteAnimator>();
            for (int i = 0; i < animators.Length; i++)
            {
                tk2dSpriteAnimator animator = animators[i];
                if (animator == null || animator.Sprite == null) continue;
                tk2dSpriteAnimationClip clip = animator.CurrentClip;
                if (clip == null || string.IsNullOrEmpty(clip.name)) continue;
                if (clip.name.IndexOf("intro", StringComparison.OrdinalIgnoreCase) < 0) continue;
                int id = animator.Sprite.spriteId;
                if (!BossFixtureClientIntroSprites.Contains(id))
                    BossFixtureClientIntroSprites.Add(id);
            }
            IDictionary frames = Field<IDictionary>("bossFrames");
            if (frames != null)
            {
                IDictionaryEnumerator enumerator = frames.GetEnumerator();
                while (enumerator.MoveNext())
                {
                    object frame = enumerator.Value;
                    object flags = BossFixtureMemberValue(frame, "flags");
                    if (flags == null) continue;
                    int value = Convert.ToInt32(flags, CultureInfo.InvariantCulture);
                    BossFixtureIntroWiring.Record(value, BossFixtureClientPhases,
                        ref BossFixtureX70FlagsRaw, ref BossFixtureX70Flags);
                    BossFixtureX70FlagsState = "x70Flags=" + value.ToString(CultureInfo.InvariantCulture);
                }
            }
        }
        catch (Exception) { }
    }

    private IEnumerator BossFixtureIntroCardBar()
    {
        BossFixtureStage = "intro";
        BossFixtureSamplePhase("intro-start");
        // #622：名片期望必须在这一刻定下来（boss 还活着），不能等收尾——那时 Agunim 已被
        // 死亡控制器 `Object.Destroy`。这一步只读 prefab 上的 `SkipBossCard`，不改变任何状态。
        BossFixtureIntroCardExpected();
        if (role != "A") BossFixtureObserveClientIntro();
        float started = Time.realtimeSinceStartup;
        float until = started + BossFixtureIntroBudget;
        while (Time.realtimeSinceStartup < until)
        {
            if (role != "A") BossFixtureObserveClientIntro();
            bool intro = BossFixtureIntroRunning();
            if (intro)
            {
                BossFixtureIntroSeen = true;
                if (BossFixtureIntroStartFrame < 0)
                    BossFixtureIntroStartFrame = Time.frameCount;
            }
            else if (BossFixtureIntroSeen && BossFixtureIntroEndFrame < 0)
            {
                BossFixtureIntroEndFrame = Time.frameCount;
                BossFixtureIntroSeconds = Time.realtimeSinceStartup - started;
            }
                if (!BossFixtureCardSeen && BossFixtureCardVisible())
                BossFixtureCardSeen = true;
            if (!BossFixtureBarSeen && BossFixtureBarVisible())
                BossFixtureBarSeen = true;
            if (BossFixtureIntroSeen && BossFixtureIntroEndFrame >= 0
                && BossFixtureCardSeen && BossFixtureBarSeen)
                break;
            if (!BossFixtureIntroSeen
                && Time.realtimeSinceStartup - started > 60f)
                break;
            yield return null;
        }
        float extraUntil = Time.realtimeSinceStartup + 25f;
        while (Time.realtimeSinceStartup < extraUntil
            && (!BossFixtureCardSeen || !BossFixtureBarSeen))
        {
                if (!BossFixtureCardSeen && BossFixtureCardVisible())
                BossFixtureCardSeen = true;
            if (!BossFixtureBarSeen && BossFixtureBarVisible())
                BossFixtureBarSeen = true;
            yield return null;
        }
        BossFixtureSamplePhase("intro-end");
        BossFixtureLogBoth("intro seen=" + (BossFixtureIntroSeen ? 1 : 0)
            + " start=" + BossFixtureIntroStartFrame
            + " end=" + BossFixtureIntroEndFrame
            + " card=" + (BossFixtureCardSeen ? 1 : 0)
            + " bar=" + (BossFixtureBarSeen ? 1 : 0)
            + " clientFrames=" + BossFixtureClientIntroFrames
            + " clientSprites=" + BossFixtureClientIntroSprites.Count
            + " clientPhases=" + BossFixtureClientPhases.Count);
    }

    private bool BossFixtureHasLivingTarget()
    {
        if (BossFixtureRoom == null) return false;
        try
        {
            List<AIActor> enemies = BossFixtureRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return false;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor enemy = enemies[i];
                if (enemy != null && enemy.healthHaver != null && enemy.healthHaver.IsAlive
                    && BossFixtureIsCombatTargetGuid(enemy.EnemyGuid)) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    private void BossFixtureRecordKill(AIActor actor)
    {
        if (actor == null || string.IsNullOrEmpty(actor.EnemyGuid)) return;
        if (!BossFixtureKillOrder.Contains(actor.EnemyGuid)) BossFixtureKillOrder.Add(actor.EnemyGuid);
    }

    private AIActor BossFixtureFindBoss(RoomHandler room)
    {
        if (room == null) return null;
        try
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return null;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor enemy = enemies[i];
                if (enemy == null || enemy.healthHaver == null) continue;
                if (BossFixtureIsTargetGuid(enemy.EnemyGuid) && enemy.healthHaver.IsAlive)
                    return enemy;
            }
        }
        catch (Exception) { }
        return null;
    }

    private Vector2 BossFixtureAimPoint(AIActor boss, RoomHandler room)
    {
        Vector2 center = room == null ? Vector2.zero : room.area.UnitCenter;
        if (boss == null) return center;
        try
        {
            // Product ghosts can carry a far host-space transform while the actual configured Boss is in the
            // generated room. Only trust the actor/sprite position when it lies inside this room;
            // otherwise aim at the room centre so the client never shoots at an off-room corner.
            if (boss.sprite != null)
            {
                Vector2 sprite = boss.sprite.WorldCenter;
                if (room != null && room.area.Contains(sprite.ToIntVector2(VectorConversions.Floor))) return sprite;
            }
            Vector2 point = boss.CenterPosition;
            if (room != null && room.area.Contains(point.ToIntVector2(VectorConversions.Floor))) return point;
        }
        catch (Exception) { }
        return center;
    }

    private string BossFixtureProjectileSample(PlayerController player)
    {
        try
        {
            System.Collections.ObjectModel.ReadOnlyCollection<Projectile> shots = StaticReferenceManager.AllProjectiles;
            if (shots == null) return " liveShots=none";
            int owned = 0;
            Projectile last = null;
            for (int i = 0; i < shots.Count; i++)
            {
                Projectile shot = shots[i];
                if (shot == null || shot.Owner != player) continue;
                owned++;
                if (last == null) last = shot;
            }
            return " liveShots=" + owned + (last == null ? "" :
                " shotPos=" + last.transform.position.ToString()
                + " shotVelocity=" + (last.specRigidbody == null ? "none" : last.specRigidbody.Velocity.ToString())
                + " shotRange=" + last.baseData.range.ToString("0.0"));
        }
        catch (Exception error) { return " liveShots=error:" + error.Message; }
    }

    private AIActor BossFixtureFindNearestBoss(RoomHandler room, Vector2 from)
    {
        if (room == null) return null;
        AIActor best = null;
        float bestDistance = float.MaxValue;
        try
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return null;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor enemy = enemies[i];
                if (enemy == null || enemy.healthHaver == null) continue;
                if (!BossFixtureIsCombatTargetGuid(enemy.EnemyGuid) || !enemy.healthHaver.IsAlive) continue;
                float distance = Vector2.Distance(enemy.CenterPosition, from);
                if (distance < bestDistance) { bestDistance = distance; best = enemy; }
            }
        }
        catch (Exception) { }
        return best;
    }

    private int BossFixtureCountActiveBosses(RoomHandler room, out int matches)
    {
        matches = 0;
        int actors = 0;
        try
        {
            List<AIActor> enemies = room == null ? null : room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return 0;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor enemy = enemies[i];
                if (enemy == null || enemy.healthHaver == null) continue;
                actors++;
                if (BossFixtureIsTargetGuid(enemy.EnemyGuid))
                {
                    matches++;
                    if (string.Equals(BossFixtureBossGuidSeen, "-", StringComparison.Ordinal))
                        BossFixtureBossGuidSeen = enemy.EnemyGuid;
                }
            }
        }
        catch (Exception) { }
        return actors;
    }

    private bool BossFixtureRoomCleared(RoomHandler room)
    {
        if (room == null) return false;
        try
        {
            // Native RoomClear filters IgnoreForRoomClear. FloatingEye deliberately stays alive
            // and cries after the Beholster dies; All would misclassify that correct native state
            // as a blocked room. Do not infer product clearance from the unfiltered All list.
            List<AIActor> left = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            if (left == null) return true;
            for (int i = 0; i < left.Count; i++)
            {
                AIActor enemy = left[i];
                if (enemy != null && enemy.healthHaver != null && enemy.healthHaver.IsAlive) return false;
            }
            return true;
        }
        catch (Exception) { return false; }
    }

    // Fixture test gun. Default stays Mask_Gun 338 (the five-floor fixture's A/S-tier gun), but the id
    // is selectable now: against Gunon's 700 HP, 338 killed it in 10-12 s while the authored death show
    // alone runs ~14.9 s plus postdeath, leaving no margin to sample the show. A lower-damage gun keeps
    // the kill inside a window the native show can actually be observed in. Equipping still goes
    // through the ordinary inventory API; every shot and every point of boss damage still comes from
    // the gun's own projectile collision.
    private int BossFixtureConfiguredGunId
    {
        get
        {
            int value;
            return int.TryParse(Arg("-etgm-boss-fixture-gun-id"), out value) && value > 0 ? value : 338;
        }
    }
    private string BossFixtureConfiguredGunName
    {
        get
        {
            string configured = Arg("-etgm-boss-fixture-gun-name");
            if (!string.IsNullOrEmpty(configured)) return configured;
            return BossFixtureConfiguredGunId == 338 ? "Mask_Gun" : "";
        }
    }

    private Gun BossFixtureEquipFiveFloorGun(PlayerController player)
    {
        if (player == null || player.inventory == null || PickupObjectDatabase.Instance == null) return null;
        Gun prefab = null;
        int matches = 0;
        int wantId = BossFixtureConfiguredGunId;
        string wantName = BossFixtureConfiguredGunName;
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
        {
            Gun candidate = item as Gun;
            if (candidate == null) continue;
            if (candidate.PickupObjectId != wantId) continue;
            if (!string.IsNullOrEmpty(wantName) && candidate.name != wantName) continue;
            prefab = candidate;
            matches++;
        }
        if (matches != 1 || prefab == null)
        {
            BossFixtureLogBoth("fixture gun missing id=" + wantId + " name=" + wantName
                + " matches=" + matches);
            return null;
        }
        Gun acquired = player.inventory.AddGunToInventory(prefab, true);
        BossFixtureLogBoth("five-floor gun equip id=" + prefab.PickupObjectId
            + " name=" + prefab.name + " acquired=" + (acquired != null ? 1 : 0)
            + " current=" + (player.CurrentGun == null ? -1 : player.CurrentGun.PickupObjectId));
        return acquired;
    }

    private AIActor BossFixtureFindReplicaBoss()
    {
        try
        {
            System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
            if (states == null) return null;
            AIActor best = null;
            foreach (System.Collections.DictionaryEntry entry in states)
            {
                object state = entry.Value;
                if (state == null) continue;
                System.Reflection.FieldInfo actorField = state.GetType().GetField("actor",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                AIActor actor = actorField == null ? null : actorField.GetValue(state) as AIActor;
                if (actor == null || actor.healthHaver == null) continue;
                // #93：换体会把普通体换成另一个 guid 的高级体（DraGun 465da2bb… →
                // AdvancedDraGun 05b8afe0…，UnityPy 直读 enemies_base_001）。这里原先只认
                // 注册时的单个 bossGuid，于是换体后客机明明还在画高级体，夹具却报
                // "client replica boss gone"。改成走家族判定（BossFixtureIsTargetGuid 认
                // bossGuids 全集），普通体仍然命中，高级体也能命中。
                if (!BossFixtureIsTargetGuid(actor.EnemyGuid)) continue;
                if (best == null || (actor.healthHaver.IsAlive && !best.healthHaver.IsAlive)) best = actor;
            }
            return best;
        }
        catch (Exception) { return null; }
    }

    private string BossFixtureReplicaBosses()
    {
        string text = "";
        try
        {
            System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
            if (states == null) return "none";
            foreach (System.Collections.DictionaryEntry entry in states)
            {
                object state = entry.Value;
                if (state == null) continue;
                System.Reflection.FieldInfo actorField = state.GetType().GetField("actor",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                AIActor actor = actorField == null ? null : actorField.GetValue(state) as AIActor;
                if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss) continue;
                if (text.Length > 0) text += ";";
                text += "id=" + entry.Key + " guid=" + actor.EnemyGuid
                    + " hp=" + actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
                    + " max=" + actor.healthHaver.GetMaxHealth().ToString("0.0", CultureInfo.InvariantCulture)
                    + " alive=" + (actor.healthHaver.IsAlive ? 1 : 0)
                    + " pos=" + actor.CenterPosition.ToString();
            }
        }
        catch (Exception error) { text = "error:" + error.Message; }
        return text.Length == 0 ? "none" : text;
    }

    private int BossFixturePeerCount()
    {
        try
        {
            object peers = Field<object>("peers");
            if (peers == null) return 0;
            System.Collections.IEnumerable rows = peers as System.Collections.IEnumerable;
            if (rows == null) return -1;
            int count = 0;
            foreach (object unused in rows) count++;
            return count;
        }
        catch (Exception) { return -1; }
    }

    private IEnumerator BossFixtureKillBoss()
    {
        BossFixtureStage = "combat";
        BossFixtureSamplePhase("combat");
        AIActor boss = null;
        float findUntil = Time.realtimeSinceStartup + 60f;
        while (boss == null && Time.realtimeSinceStartup < findUntil)
        {
            boss = BossFixtureFindBoss(BossFixtureRoom);
            if (boss == null) yield return null;
        }
        if (boss == null)
        {
            BossFixtureFail("INVALID(fixture:boss-not-found)",
                "no AIActor with guid " + BossFixtureBossGuid + " in the generated boss room");
            yield break;
        }
        BossFixtureBossGuidSeen = boss.EnemyGuid;
        HealthHaver health = boss.healthHaver;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null)
        {
            BossFixtureFail("INVALID(fixture:player-missing)",
                "the authority player is required for a normal-combat kill");
            yield break;
        }
        Gun gun = BossFixtureEquipFiveFloorGun(player);
        yield return null;
        gun = player.CurrentGun;
        if (gun == null || gun.PickupObjectId != BossFixtureConfiguredGunId)
        {
            BossFixtureFail("INVALID(fixture:five-floor-gun-not-equipped)",
                "the configured fixture gun " + BossFixtureConfiguredGunId + " must be the current weapon");
            yield break;
        }
        BossPresentationFixtureObservationMode = Environment.GetEnvironmentVariable("ETGM_BOSS_PRESENTATION_OBSERVE_ONLY") == "1";
        BossFixtureObserveUntil = Time.realtimeSinceStartup + BossFixtureRegistrationIdentity.observationSeconds;
        BossFixtureGunId = gun.PickupObjectId;
        BossFixtureGunName = string.IsNullOrEmpty(gun.DisplayName) ? gun.name : gun.DisplayName;
        // Health is exclusively the shared #314 fixture path: maximum 100, no refill, restored at
        // teardown. No driver-local SetHealthMaximum/ForceSetCurrentHealth is allowed here.
        try
        {
            BossFixtureLogBoth("combat fixture-health maximum="
                + player.healthHaver.GetMaxHealth().ToString("0.0", CultureInfo.InvariantCulture)
                + " entry=RequestFixtureHealth");
        }
        catch (Exception healthError)
        {
            BossFixtureLogBoth("combat fixture-health read failed: " + healthError.Message);
        }
        // The boss is not damageable during its intro/awakening; wait for the product to hand it to the
        // combat state before pulling the trigger.
        float vulnerableUntil = Time.realtimeSinceStartup + 45f;
        while (Time.realtimeSinceStartup < vulnerableUntil)
        {
            if (!GameManager.IsBossIntro && health != null && health.IsVulnerable
                && !player.IsInputOverridden && player.CurrentInputState == PlayerInputState.AllInput
                && player.AcceptingNonMotionInput) break;
            yield return null;
        }
        BossFixtureLogBoth("combat begin vulnerable="
            + (health != null && health.IsVulnerable ? 1 : 0)
            + " bossIntro=" + (GameManager.IsBossIntro ? 1 : 0));
        // Normal character combat: force the player's own shoot input and aim at the boss. The native
        // PlayerController/Gun path fires this gun's bullets; damage reaches the boss through projectile
        // collision, exactly as a player-held trigger would. No ApplyDamage call is made by the fixture.
        // Same Mask_Gun 338 and native trigger as the five-floor fixture, but the walk is a
        // deliberate orbit around the room centre: stay off the arena edge, keep circling, and keep
        // the trigger held so the character is attacking at every frame it is not input-overridden.
        combatPlayer = player;
        combatActive = true;
        combatLastPosition = player.CenterPosition;
        combatHolding = false;
        // #622：`combatShots`/`combatHits` 的采样器 `ObserveCombatPlayerShot` 只在
        // `RealPlayCombat` 的启动协程里订阅（`tests/RealPlayCombat.cs:2434`），
        // 而 `BossFixtureKillBoss` 不走那条协程 —— w19 的 `COMBAT fixture health` 是 0 条
        // 即此。于是主机侧 `shots=0 hits=0` 一直是**采样缺失**，不是没开火
        // （同一窗口 `ammo` 从 80 掉到 59）。这里补订阅，与解除订阅一起成对出现。
        player.PostProcessProjectile -= ObserveCombatPlayerShot;
        player.PostProcessProjectile += ObserveCombatPlayerShot;
        Vector2 roomCenter = BossFixtureRoom.area.UnitCenter;
        float orbitDirection = role == "A" ? 1f : -1f;
        player.forceAimPoint = boss.CenterPosition;
        player.ForceIdleFacePoint(boss.CenterPosition - player.CenterPosition, false);
        player.CurrentGun.HandleAimRotation(boss.CenterPosition);
        float killStarted = Time.realtimeSinceStartup;
        bool aimLogged = false;
        float nextCombatLog = killStarted;
        // #622：`BossFinalBullet_Agunim` 是 `OnlyAllowSpecialBossDamage=1` + `maximumHealth=3`，
        // 而全库唯一带 `SpecialBossDamage(0x80)` 的弹丸是它自己发的
        // （`tools/inspect_special_boss_damage.py` 直读 11 个 bundle 的结果）。
        // 原版打法是**反射它的弹丸打回去** —— 走原版自己的
        // `PassiveReflectItem.ReflectBulletsInRange`（`decompiled/Gun.cs:1661` 就是这么用的），
        // 它保留 `damageTypes`，命中时 `ApplyDamage` 原样传下去（`Projectile.cs:2427/:2494`）。
        // 这不是伪造伤害：反弹是原版机制，夹具只是触发它一次。
        bool bossNeedsReflect = boss != null && boss.healthHaver != null
            && boss.healthHaver.OnlyAllowSpecialBossDamage;
        int reflectAttempts = 0, reflectHits = 0;
        if (bossNeedsReflect) BossFixtureLogBoth("combat boss needs reflected bullets: " + boss.name);
        while (BossFixtureHasLivingTarget() && (!BossPresentationFixtureObservationMode || Time.realtimeSinceStartup < BossFixtureObserveUntil))
        {
            if (boss != null && boss.healthHaver != null && !boss.healthHaver.IsAlive) BossFixtureRecordKill(boss);
            if (bossNeedsReflect && boss != null && boss.healthHaver != null && boss.healthHaver.IsAlive)
            {
                reflectAttempts++;
                reflectHits += PassiveReflectItem.ReflectBulletsInRange(
                    player.CenterPosition, 12f, true, player, 10f);
            }
            if (Time.realtimeSinceStartup - killStarted > BossFixtureKillBudgetSeconds)
            {
                CombatTrigger(false);
                player.usingForcedInput = false;
                player.forcedInput = Vector2.zero;
                combatActive = false;
                BossFixtureFail("UNOBSERVED(stage-timeout:kill)",
                    "health did not reach zero within the stage budget of normal gun fire");
                yield break;
            }
            AIActor current = BossFixtureFindNearestBoss(BossFixtureRoom, player.CenterPosition);
            if (current == null) break;
            boss = current;
            health = current.healthHaver;
            if (player.healthHaver != null && !player.healthHaver.IsAlive)
            {
                CombatTrigger(false);
                player.usingForcedInput = false;
                player.forcedInput = Vector2.zero;
                combatActive = false;
                BossFixtureFail("INVALID(route-step:0:player-died)",
                    "the probe character died during the native boss fight; no invincibility is used");
                yield break;
            }
            Gun activeGun = player.CurrentGun;
            Vector2 aim = BossFixtureAimPoint(current, BossFixtureRoom);
            player.forceAimPoint = aim;
            player.ForceIdleFacePoint(aim - player.CenterPosition, false);
            if (activeGun != null) activeGun.HandleAimRotation(aim);
            // Hold the native trigger: the gun's own cooldown controls the rate, exactly as a held
            // five-floor trigger. No pulse gap and no direct Gun.Attack call.
            //
            // 但「一直按住」在原生里是有前提的：`PlayerController.HandleGunFiringInternal`
            // 只在 `m_CanAttack && (GetButtonDown(Shoot) || forceFireDown)` 分支里把
            // `m_shouldContinueFiring` 置真（decompiled/PlayerController.cs:8456-8471），
            // 之后 `else if (GetButton(Shoot) || forceFire || …) && m_shouldContinueFiring`
            // （:8491）才会消费 `forceFire`。而 `forceFireDown` 只在 `combatHolding`
            // false→true 的那一帧为真，`ConsumeCombatPulse`（tests/RealPlayCombat.cs:217-222）
            // 又在 `Update` 的 postfix 把它清掉。若那一帧没进到该分支，
            // `m_shouldContinueFiring` 就永远是假、`forceFire` 永远不被消费——
            // 实测 #108 w12：forceFire=1 而 shouldFire=0、ammo 80 全程不变。
            // 这里在仍未起振时再补一次脉冲（不是每帧重发，仍由枪自己的冷却限速）。
            if (activeGun != null && !player.IsInputOverridden && !BossPresentationFixtureObservationMode)
            {
                if (!combatHolding || !BossFixtureShouldContinueFiring(player))
                {
                    CombatTrigger(false);
                    CombatTrigger(true);
                    BossFixtureGunShots++;
                }
            }
            // Circle the room centre, never the arena edge. Direct forced input is used because the
            // boss room is open; native collision still handles walls and props.
            if (!player.IsInputOverridden)
            {
                Vector2 here = player.CenterPosition;
                Vector2 offset = here - roomCenter;
                float radius = offset.magnitude;
                Vector2 move;
                if (radius > 9f)
                {
                    move = roomCenter - here;
                }
                else
                {
                    float angle = Mathf.Atan2(offset.y, offset.x);
                    if (radius < 1f) angle = orbitDirection > 0f ? 0f : Mathf.PI;
                    float step = Mathf.Min(1.4f, 35f * Time.deltaTime);
                    Vector2 orbit = roomCenter + new Vector2(Mathf.Cos(angle + orbitDirection * step),
                        Mathf.Sin(angle + orbitDirection * step)) * 5f;
                    move = orbit - here;
                }
                player.usingForcedInput = true;
                player.forcedInput = move.sqrMagnitude > .0001f ? move.normalized : Vector2.zero;
            }
            if (!aimLogged || Time.realtimeSinceStartup >= nextCombatLog)
            {
                aimLogged = true;
                nextCombatLog = Time.realtimeSinceStartup + 2f;
                float hp = -1f;
                if (health != null) { try { hp = health.GetCurrentHealth(); } catch (Exception) { } }
                float dist = Vector2.Distance(player.CenterPosition, current.CenterPosition);
                string playerRoom = player.CurrentRoom == null ? "null" : player.CurrentRoom.area.basePosition.ToString();
                string bossRoom = current.ParentRoom == null ? "null" : current.ParentRoom.area.basePosition.ToString();
                BossFixtureLogBoth("gun combat gun=" + BossFixtureGunName
                    + " hp=" + hp.ToString("0.0", CultureInfo.InvariantCulture)
                    + " maxHp=" + (health == null ? "-" : health.GetMaxHealth().ToString("0.0", CultureInfo.InvariantCulture))
                    + " distance=" + dist.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ammo=" + gun.CurrentAmmo
                    + " targetGuid=" + current.EnemyGuid
                    + " playerPos=" + player.CenterPosition.ToString()
                    + " bossPos=" + current.CenterPosition.ToString()
                    + " aim=" + aim.ToString()
                    + " aimActual=" + (player.forceAimPoint.HasValue ? player.forceAimPoint.Value.ToString() : "null")
                    + " gunAngle=" + (activeGun == null ? -999f : activeGun.CurrentAngle).ToString("0.0")
                    + " barrel=" + (activeGun == null || activeGun.barrelOffset == null ? "none" : activeGun.barrelOffset.position.ToString())
                    + " bossSprite=" + (current.sprite == null ? "none" : current.sprite.WorldCenter.ToString())
                    + " body=" + (current.specRigidbody == null ? "none" : current.specRigidbody.UnitCenter.ToString())
                    + " bodyEnabled=" + (current.specRigidbody != null && current.specRigidbody.enabled ? 1 : 0)
                    + " bodyCollide=" + (current.specRigidbody != null && current.specRigidbody.CollideWithOthers ? 1 : 0)
                    + " vulnerable=" + (health != null && health.IsVulnerable ? 1 : 0)
                    + " minHp=" + (health == null ? "none" : health.minimumHealth.ToString("0.0", CultureInfo.InvariantCulture))
                    + " prevent=" + (health != null && health.PreventAllDamage ? 1 : 0)
                    + " specialOnly=" + (health != null && health.OnlyAllowSpecialBossDamage ? 1 : 0)
                    + " reflectTry=" + reflectAttempts + " reflectHits=" + reflectHits
                    + " state=" + current.State + " gone=" + (current.IsGone ? 1 : 0)
                    + " shots=" + combatShots + " hits=" + combatHits
                    + BossFixtureProjectileSample(player)
                    + " input=" + player.CurrentInputState
                    + " playerRoom=" + playerRoom + " bossRoom=" + bossRoom
                    + " seconds=" + (Time.realtimeSinceStartup - killStarted).ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (health != null && health.GetCurrentHealth() <= 0f && BossFixtureHealthZeroFrame < 0)
                BossFixtureHealthZeroFrame = Time.frameCount;
            BossShotsTick(BossFixtureRoom,
                BossFixtureKillBudget + 30f, BossFixtureShotHz);
            yield return null;
        }
        CombatTrigger(false);
        player.usingForcedInput = false;
        player.forcedInput = Vector2.zero;
        player.forceAimPoint = null;
        combatActive = false;
        if (boss != null && boss.healthHaver != null && !boss.healthHaver.IsAlive) BossFixtureRecordKill(boss);
        BossFixtureHealthZero = !BossFixtureHasLivingTarget();
        if (BossFixtureHealthZero) BossFixtureHealthZeroSource = "no-living-target";
        if (BossFixtureHealthZeroFrame < 0 && BossFixtureHealthZero)
            BossFixtureHealthZeroFrame = Time.frameCount;
        BossFixtureFightSeconds = Time.realtimeSinceStartup - killStarted;
        if (BossPresentationFixtureObservationMode)
        {
            BossFixtureProblem = "UNOBSERVED(observation-complete:combat-still-active)";
            BossFixtureLogBoth("observation complete seconds=" + BossFixtureFightSeconds.ToString("0.0", CultureInfo.InvariantCulture));
            yield break;
        }
        BossFixtureLogBoth("boss health zero frame=" + BossFixtureHealthZeroFrame
            + " gun=" + BossFixtureGunName
            + " gunId=" + BossFixtureGunId
            + " gunShots=" + BossFixtureGunShots
            + " dodges=" + BossFixtureDodges
            + " fightSeconds=" + BossFixtureFightSeconds.ToString("0.0", CultureInfo.InvariantCulture));
        BossFixtureSamplePhase("death");
        float after = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - after < 8f)
        {
            AIActor current = BossFixtureFindBoss(BossFixtureRoom);
            if (current == null || (current.healthHaver != null && !current.healthHaver.IsAlive))
                BossFixtureDeathChain = true;
            try
            {
                CameraController camera = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
                if (camera != null && camera.ManualControl) BossFixtureKillCam = true;
            }
            catch (Exception) { }
            if (BossFixtureDeathChain
                && BossFixtureRoomCleared(BossFixtureRoom))
                break;
            yield return null;
        }
        float clearUntil = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < clearUntil)
        {
            if (BossFixtureRoomCleared(BossFixtureRoom))
            {
                BossFixtureRoomClearedState = true;
                break;
            }
            yield return null;
        }
        // Do not quit in the authority's kill frame: the product's enemy-remove and boss-death
        // stream still has to be broadcast and consumed by the client. The hold changes no gameplay
        // (the room is already clear), it only keeps the authority process alive as a normal session.
        BossFixtureLogBoth("post-kill hold role=A seconds="
            + BossFixturePostKillHoldSeconds.ToString("0", CultureInfo.InvariantCulture));
        float holdUntil = Time.realtimeSinceStartup + BossFixturePostKillHoldSeconds;
        bool walkedIntoPit = false;
        while (Time.realtimeSinceStartup < holdUntil)
        {
            // On a Past route the hold exists only to keep the process alive while the native
            // ending runs; once that ending has reached the terminal settlement page there is
            // nothing left to hold for, and waiting the full budget just delays the receipt.
            if (BossFixturePastRoute && BossFixturePastSettlementReached()) break;
            // #622：Bullet Past 的下一个 boss（Gunon）只能靠**玩家掉进 Agunim 打穿的地板**进入。
            // 原版链路：`TriggerAgumimFloorBreak` 把 4×4 格的 `fallingPrevented` 置假
            // （decompiled/BulletPastRoomController.cs:340-353）→ 玩家走上去 → `PitRespawn`
            // 检测到 `IsFallingIntoOtherRoom`（PlayerController.cs:5935）→ 传送到 ROOM_D
            // → `CurrentRoom.OnTargetPitfallRoom()`（:6020-6022）→ `DoGunonPitfall`。
            // w21 里这一步从没发生：夹具只绕圈，所以 `gunonDeath=0 gunonClips=[idle_back]`、
            // 结局也停在原地。这里按原版做法走过去，不传送、不改 `fallingPrevented`。
            if (!walkedIntoPit && BossFixturePastRoute && role == "A"
                && (BossFixtureDeathChain || BossFixtureHealthZero))
                walkedIntoPit = BossFixtureWalkIntoFloorPit(player);
            BossShotsTick(BossFixtureRoom,
                BossFixtureKillBudget + 30f, BossFixtureShotHz);
            yield return null;
        }
        if (walkedIntoPit) BossFixtureLogBoth("post-kill walked into the broken floor pit");
        BossShotsStop();
        // #619：这里原来直接 `Application.Quit()`。那是错的位置：`done.txt` 只有
        // `RealPlayProbe.Finish()` 会写，而 `Finish` 由 `Run()` 协程在
        // `yield return BossFixtureChecks()` 返回之后调用。抢先 Quit ⇒ 没有 done.txt
        // ⇒ runner 判 `EARLY_EXIT_OR_INCOMPLETE`（w64 两端都是这个形状）。
        // 该协程本来就会正常返回，所以只要把「演完了」记下来让收尾走完即可。
        if (BossFixturePastRoute && (BossFixtureDeathChain || BossFixtureHealthZero))
            BossFixtureLogBoth("past observation complete role=" + role
                + "; returning to the probe so it can finalize the receipt");
    }

    // #622：把玩家按原版方式走到 Agunim 打穿的地板上。
    // 只做「按住方向键往坑中心走」这一件事：不改 `fallingPrevented`、不传送、
    // 不调用 `PitRespawn`。掉不掉下去由原版 `PlayerController` 自己判定。
    // 返回值只表示「已经掉到 ROOM_D 了」（位置离开了原房间），用于日志。
    private bool BossFixtureWalkIntoFloorPit(PlayerController player)
    {
        if (player == null || player.IsInputOverridden) return false;
        BulletPastRoomController roomC = null;
        foreach (BulletPastRoomController candidate in UnityEngine.Object.FindObjectsOfType<BulletPastRoomController>())
            if (candidate != null && candidate.RoomIdentifier == BulletPastRoomController.BulletRoomCategory.ROOM_C)
            { roomC = candidate; break; }
        if (roomC == null || roomC.AgunimFloorChunk == null) return false;
        RoomHandler here = player.CurrentRoom;
        if (here == null) return false;
        // 坑的位置**不能**从 `AgunimFloorChunk.transform` 推：`TriggerAgumimFloorBreak` 在
        // 解锁格子**之前**就把 `localPosition` 改成 `(9.75, 10.625, 12.375)`
        // （decompiled/BulletPastRoomController.cs:344），而真正被解锁的 4×4 格用的是
        // `m_agunimFloorBasePosition` —— 它在 `Start()` 里由**改写前**的
        // `AgunimFloorChunk.transform.position.IntXY() + (2,2)` 算好（`:120`），此后不变。
        // 按 chunk 现位置算会把玩家引到错误的角落（w22 就是走了 400 秒没掉下去）。
        IntVector2 basePosition = BossFixtureAgunimFloorBase(roomC);
        if (basePosition.x == int.MinValue) return false;
        Vector2 pitCenter = new Vector2(basePosition.x + 2f, basePosition.y + 2f);
        Vector2 delta = pitCenter - player.CenterPosition;
        if (delta.sqrMagnitude > 0.04f)
        {
            player.usingForcedInput = true;
            player.forcedInput = delta.normalized;
        }
        else
        {
            player.forcedInput = Vector2.zero;
        }
        // 已经落到别的房间 = 掉坑成功（`PitRespawn` 会把玩家送到 ROOM_D）。
        return player.CurrentRoom != here;
    }

    // `BulletPastRoomController.m_agunimFloorBasePosition` 是私有 `IntVector2`，
    // 没有公开读取途径，而它正是被解锁的 4×4 格的左下角（`:120` 写入、`:350` 消费）。
    // 用 `int.MinValue` 表示读取失败，调用方据此跳过而不是拿 (0,0) 去走。
    private IntVector2 BossFixtureAgunimFloorBase(BulletPastRoomController controller)
    {
        FieldInfo field = typeof(BulletPastRoomController)
            .GetField("m_agunimFloorBasePosition", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) return new IntVector2(int.MinValue, int.MinValue);
        object value = field.GetValue(controller);
        return value is IntVector2 ? (IntVector2)value : new IntVector2(int.MinValue, int.MinValue);
    }

    // The observer's own read of the terminal settlement (same partial class). Only a Past observer
    // registers a reader, so a non-Past fixture can never take an early exit through this path.
    private bool BossFixturePastSettlementReached()
    {
        return BossFixtureSettlementReached != null && BossFixtureSettlementReached(this);
    }

    private bool BossFixturePastCompanionTerminal()
    {
        if (!BossFixturePastRoute) return true;
        // Past companions are not kill targets, but their authored death is part of
        // the same authority fight. Waiting only for the primary replica left B
        // running against the surviving Dr. Wolf after WolfBot had retired.
        List<string> guids = BossFixtureTargetGuids();
        for (int i = 1; i < guids.Count; i++)
        {
            bool found = false;
            try
            {
                System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
                if (states != null)
                    foreach (System.Collections.DictionaryEntry entry in states)
                    {
                        object state = entry.Value;
                        if (state == null) continue;
                        System.Reflection.FieldInfo actorField = state.GetType().GetField("actor");
                        AIActor actor = actorField == null ? null : actorField.GetValue(state) as AIActor;
                        if (actor == null || actor.EnemyGuid != guids[i]) continue;
                        found = true;
                        if (actor.healthHaver != null && actor.healthHaver.IsAlive) return false;
                    }
            }
            catch (Exception) { return false; }
        }
        return true;
    }

    private IEnumerator BossFixtureShotPump(RoomHandler room)
    {
        float until = Time.realtimeSinceStartup + BossFixtureKillBudgetSeconds + 60f;
        while (room != null && Time.realtimeSinceStartup < until)
        {
            BossShotsTick(room, BossFixtureKillBudgetSeconds + 30f,
                BossFixtureShotHz);
            yield return null;
        }
        BossShotsStop();
    }

    private IEnumerator BossFixtureObserveClientFight()
    {
        BossFixtureStage = "combat-client";
        BossFixtureSamplePhase("combat");
        float started = Time.realtimeSinceStartup;
        // The peer must stay alive for the authority's whole kill, not for the authority's own
        // stage budget. With a fixed `KillBudget + 60` the peer left at 240 s while the authority
        // was still fighting the High Dragun (issue 92 t4: the peer closed its transport before
        // `DraGunRoomPlaceable.ExtendDeathBridge` ran, so the published bridge had no receiver and
        // neither end reached a verdict). The registered observation window is the contract for how
        // long this window has to last, so use it, and keep the old floor as a minimum.
        float budget = Mathf.Max(BossFixtureRegistrationIdentity.observationSeconds, BossFixtureKillBudget + 60f);
        float until = started + budget;
        float nextStatus = started;
        PlayerController clientPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (clientPlayer != null)
        {
            Gun clientGun = BossFixtureEquipFiveFloorGun(clientPlayer);
            if (clientPlayer.CurrentGun != null)
            {
                BossFixtureGunId = clientPlayer.CurrentGun.PickupObjectId;
                BossFixtureGunName = string.IsNullOrEmpty(clientPlayer.CurrentGun.DisplayName)
                    ? clientPlayer.CurrentGun.name : clientPlayer.CurrentGun.DisplayName;
            }
            BossFixtureLogBoth("client five-floor gun id="
                + (clientPlayer.CurrentGun == null ? -1 : clientPlayer.CurrentGun.PickupObjectId)
                + " acquired=" + (clientGun != null ? 1 : 0));
            combatPlayer = clientPlayer;
            combatActive = true;
            combatLastPosition = clientPlayer.CenterPosition;
            combatHolding = false;
            BossFixtureLogBoth("client combat motion armed gun="
                + (clientPlayer.CurrentGun == null ? -1 : clientPlayer.CurrentGun.PickupObjectId));
        }
        Vector2 clientCenter = BossFixtureRoom.area.UnitCenter;
        float clientOrbitDirection = role == "A" ? 1f : -1f;
        bool clientSawHost = false;
        bool clientReplicaSeen = false;
        float clientLostSince = 0f;
        while (Time.realtimeSinceStartup < until)
        {
            // The product's own replica (enemyStates) is the actor whose health/death is streamed
            // from the authority. The room's local AIActor is a generation ghost at a far host-space
            // transform, so it must not drive the client acceptance lines.
            AIActor boss = BossFixtureFindReplicaBoss();
            if (boss != null) clientReplicaSeen = true;
            if (boss == null && !clientReplicaSeen)
                boss = BossFixtureFindNearestBoss(BossFixtureRoom,
                    clientPlayer != null ? clientPlayer.CenterPosition : BossFixtureRoom.area.UnitCenter);
            if (boss == null)
            {
                if (!BossFixtureDeathChain)
                    BossFixtureLogBoth("client replica boss gone frame=" + Time.frameCount);
                BossFixtureDeathChain = true;
                if (!BossFixtureHealthZero)
                {
                    BossFixtureHealthZero = true;
                    BossFixtureHealthZeroSource = "death-remove";
                    BossFixtureHealthZeroFrame = Time.frameCount;
                }
                // The product replica only disappears after the authority's death/removal stream;
                // the local generated ghost is not the room-clear authority.
                if (clientReplicaSeen) BossFixtureRoomClearedState = true;
            }
            else if (boss.healthHaver != null)
            {
                try
                {
                    if (!boss.healthHaver.IsAlive) BossFixtureDeathChain = true;
                    if (boss.healthHaver.GetCurrentHealth() <= 0f)
                    {
                        if (!BossFixtureHealthZero)
                        {
                            BossFixtureHealthZero = true;
                            BossFixtureHealthZeroSource = "health";
                        }
                        if (BossFixtureHealthZeroFrame < 0)
                            BossFixtureHealthZeroFrame = Time.frameCount;
                    }
                }
                catch (Exception) { }
            }
            // A closed host takes the product link down (mySlot back to 0, peers 0). At that point the
            // client is just a local unconnected game and must not keep firing; leave the loop so the
            // probe's normal Finish path quits this process instead of waiting out the whole budget.
            try
            {
                if (!clientSawHost && Field<byte>("mySlot") > 0 && BossFixturePeerCount() > 0)
                    clientSawHost = true;
            }
            catch (Exception) { }
            if (clientSawHost && BossFixturePeerCount() == 0)
            {
                if (clientLostSince <= 0f) clientLostSince = Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup - clientLostSince > 2f)
                {
                    CombatTrigger(false);
                    if (clientPlayer != null)
                    {
                        clientPlayer.usingForcedInput = false;
                        clientPlayer.forcedInput = Vector2.zero;
                        clientPlayer.forceAimPoint = null;
                    }
                    BossFixtureProblem = "UNOBSERVED(stage-timeout:host-closed)";
                    BossFixtureLogBoth("client host closed; quitting peer frame=" + Time.frameCount);
                    break;
                }
            }
            else clientLostSince = 0f;
            bool clientBossDead = boss == null || BossFixtureDeathChain
                || BossFixtureHealthZero
                || (boss.healthHaver != null && !boss.healthHaver.IsAlive);
            // The client character mirrors the authority: same Mask_Gun, trigger held, and a
            // room-centre orbit so both peer views show a moving, attacking character. Once the
            // product reports death/removal, release the trigger and stop the orbit immediately.
            if (clientPlayer != null && boss != null && !clientBossDead && !clientPlayer.IsInputOverridden)
            {
                Gun clientGun = clientPlayer.CurrentGun;
                // Aim at the product replica that carries the streamed boss state. The room's local
                // AIActor can be a far host-space ghost; the helper falls back to the room centre only
                // when the replica/sprite is genuinely outside this room.
                Vector2 aim = BossFixtureAimPoint(boss, BossFixtureRoom);
                clientPlayer.forceAimPoint = aim;
                clientPlayer.ForceIdleFacePoint(aim - clientPlayer.CenterPosition, false);
                if (clientGun != null)
                {
                    clientGun.HandleAimRotation(aim);
                    if (BossPresentationFixtureObservationMode && Time.realtimeSinceStartup >= BossFixtureObserveUntil)
                    {
                        BossFixtureLogBoth("observation complete client seconds=" + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture));
                        break;
                    }
                    if (!combatHolding && !BossPresentationFixtureObservationMode)
                    {
                        CombatTrigger(true);
                        BossFixtureGunShots++;
                    }
                }
                Vector2 here = clientPlayer.CenterPosition;
                Vector2 offset = here - clientCenter;
                float radius = offset.magnitude;
                Vector2 move;
                if (radius > 9f)
                {
                    move = clientCenter - here;
                }
                else
                {
                    float angle = Mathf.Atan2(offset.y, offset.x);
                    if (radius < 1f) angle = clientOrbitDirection > 0f ? 0f : Mathf.PI;
                    float step = Mathf.Min(1.4f, 35f * Time.deltaTime);
                    Vector2 orbit = clientCenter + new Vector2(Mathf.Cos(angle + clientOrbitDirection * step),
                        Mathf.Sin(angle + clientOrbitDirection * step)) * 5f;
                    move = orbit - here;
                }
                clientPlayer.usingForcedInput = true;
                clientPlayer.forcedInput = move.sqrMagnitude > .0001f ? move.normalized : Vector2.zero;
            }
            else if (clientPlayer != null)
            {
                CombatTrigger(false);
                clientPlayer.usingForcedInput = false;
                clientPlayer.forcedInput = Vector2.zero;
                clientPlayer.forceAimPoint = null;
            }
            if (Time.realtimeSinceStartup >= nextStatus)
            {
                nextStatus = Time.realtimeSinceStartup + 5f;
                int alive = 0;
                float hp = -1f;
                if (boss != null && boss.healthHaver != null)
                {
                    try { alive = boss.healthHaver.IsAlive ? 1 : 0; hp = boss.healthHaver.GetCurrentHealth(); }
                    catch (Exception) { }
                }
                BossFixtureLogBoth("client wait boss=" + (boss == null ? 0 : 1)
                    + " alive=" + alive + " hp=" + hp.ToString("0.0", CultureInfo.InvariantCulture)
                    + " roomCleared=" + (BossFixtureRoomCleared(BossFixtureRoom) ? 1 : 0)
                    + " deathChain=" + (BossFixtureDeathChain ? 1 : 0)
                    + " gun=" + (clientPlayer == null || clientPlayer.CurrentGun == null ? -1 : clientPlayer.CurrentGun.PickupObjectId)
                    + " held=" + (combatHolding ? 1 : 0)
                    + " forceFire=" + (clientPlayer != null && clientPlayer.forceFire ? 1 : 0)
                    + " dist=" + (clientPlayer == null || boss == null ? -1f : Vector2.Distance(clientPlayer.CenterPosition, boss.CenterPosition)).ToString("0.0", CultureInfo.InvariantCulture)
                    + " playerPos=" + (clientPlayer == null ? "none" : clientPlayer.CenterPosition.ToString())
                    + " bossPos=" + (boss == null ? "none" : boss.CenterPosition.ToString())
                    + " roomCenter=" + clientCenter.ToString()
                    + " targetGuid=" + (boss == null ? "none" : boss.EnemyGuid)
                    + " aim=" + (boss == null ? "none" : BossFixtureAimPoint(boss, BossFixtureRoom).ToString())
                    + " replicaSeen=" + (clientReplicaSeen ? 1 : 0)
                    + " replicas=" + BossFixtureReplicaBosses()
                    + " seconds=" + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (BossFixtureRoomCleared(BossFixtureRoom))
            {
                BossFixtureRoomClearedState = true;
                if (!BossFixtureHealthZero)
                {
                    BossFixtureHealthZero = true;
                    BossFixtureHealthZeroSource = "room-clear";
                    if (BossFixtureHealthZeroFrame < 0)
                        BossFixtureHealthZeroFrame = Time.frameCount;
                }
                BossFixtureLogBoth("client room clear frame=" + Time.frameCount);
                break;
            }
            if (BossFixtureDeathChain && boss == null && BossFixturePastCompanionTerminal()) break;
            BossShotsTick(BossFixtureRoom,
                BossFixtureKillBudget + 30f, BossFixtureShotHz);
            yield return null;
        }
        CombatTrigger(false);
        // The terminal event and its shatter can arrive in the same frame the loop ends.  Hold the
        // screenshot series open briefly so the death pixels are actually captured before cleanup.
        // #619：这段和下面 `post-kill hold role=B` 是同一件事的两份，先前的 `clientShotHoldUntil`
        // 加上后面的 `holdUntil` 让客机连续等 2×420 秒（w63 实测：B 端 844 秒被外层窗口掐断，
        // 第二个 hold 还差几十秒没走完，receipt 因此从未写出，`result.json` 报 `INCOMPLETE B`）。
        // 只保留下面那一段——它带 Past settlement 提前退出，是要用的那一份。
        bool clientPastHold = BossFixturePastRoute && (BossFixtureDeathChain || BossFixtureHealthZero);
        if (!clientPastHold)
        {
            float clientShotHoldUntil = Time.realtimeSinceStartup + BossFixturePostKillHoldSeconds;
            while (Time.realtimeSinceStartup < clientShotHoldUntil)
            {
                BossShotsTick(BossFixtureRoom,
                    BossFixtureKillBudget + 30f, BossFixtureShotHz);
                yield return null;
            }
        }
        BossShotsStop();
        if (clientPlayer != null)
        {
            clientPlayer.usingForcedInput = false;
            clientPlayer.forcedInput = Vector2.zero;
            clientPlayer.forceAimPoint = null;
        }
        combatActive = false;
        BossFixtureFightSeconds = Time.realtimeSinceStartup - started;
        BossFixtureSamplePhase("death");
        if (clientPastHold)
        {
            // A already holds the session open after its kill. B must own the same observation
            // window: its replica can retire seconds into a multi-second Past death show, and an
            // early process exit discards the independent observer's verdict.
            BossFixtureLogBoth("post-kill hold role=B seconds="
                + BossFixturePostKillHoldSeconds.ToString("0", CultureInfo.InvariantCulture));
            float holdUntil = Time.realtimeSinceStartup + BossFixturePostKillHoldSeconds;
            while (Time.realtimeSinceStartup < holdUntil)
            {
                if (BossFixturePastSettlementReached()) break;
                BossShotsTick(BossFixtureRoom, BossFixtureKillBudget + 30f, BossFixtureShotHz);
                yield return null;
            }
        }
        // #619：同 `BossFixtureKillBoss` 那边——`Application.Quit()` 会抢在
        // `RealPlayProbe.Finish()` 之前结束进程，`done.txt` 永远写不出（w64 客机就是这个形状）。
        // 本协程正常返回后 `Run()` 会走 `Finish("PASS real play")`。
        if (BossFixturePastRoute && (BossFixtureDeathChain || BossFixtureHealthZero))
            BossFixtureLogBoth("past observation complete role=" + role
                + "; returning to the probe so it can finalize the receipt");
        BossFixtureLogBoth("client fight observed bossGone="
            + (BossFixtureDeathChain ? 1 : 0)
            + " roomCleared=" + (BossFixtureRoomClearedState ? 1 : 0)
            + " healthZeroFrame=" + BossFixtureHealthZeroFrame
            + " seconds=" + BossFixtureFightSeconds.ToString("0.0", CultureInfo.InvariantCulture));
    }

    // Single snapshot publisher.  `BK-SNAPSHOT` is not a second implementation: it is this same line
    // with the BulletKing prefix, so the two prefixes can never disagree.
    private void BossFixturePublishSnapshot(string reason, bool final)
    {
        if (final)
        {
            if (!BossFixtureSnapshotGate.AcceptFinal(BossFixtureFinalPublished))
            {
                BossFixtureLogBoth("SNAPSHOT-REFUSED role=" + role + " reason=" + reason
                    + " final=true snapshots=" + BossFixtureSnapshots.ToString(CultureInfo.InvariantCulture)
                    + " finalSnapshots=" + BossFixtureFinalSnapshots.ToString(CultureInfo.InvariantCulture));
                return;
            }
            BossFixtureFinalPublished = 1;
            BossFixtureFinalSnapshots = BossFixtureFinalSnapshots + 1;
            BossFixtureObserverFinalized = 1;
            if (string.Equals(BossFixtureTeardown, "skipped:not-registered", StringComparison.Ordinal))
                BossFixtureTeardown = "ran";
        }
        BossFixtureSnapshots = BossFixtureSnapshots + 1;
        string line = "SNAPSHOT role=" + role
            + " reason=" + reason
            + " final=" + (final ? "true" : "false")
            + " snapshots=" + BossFixtureSnapshots.ToString(CultureInfo.InvariantCulture)
            + " finalSnapshots=" + BossFixtureFinalSnapshots.ToString(CultureInfo.InvariantCulture)
            + " samples=" + BossFixturePhaseSamples.ToString(CultureInfo.InvariantCulture)
            + " phaseSeq=" + BossFixturePhaseSeq.ToString(CultureInfo.InvariantCulture)
            + " stage=" + BossFixtureStage;
        BossFixtureLogBoth(line);
        // Same string, different prefix: BK is an alias, never a second publisher.
        if (BossFixtureIssue == 77) BossFixtureLogBoth("BK-" + line);
        if (final)
            BossFixtureLogBoth("OBSERVER-FINAL role=" + role
                + " finalized=" + BossFixtureObserverFinalized.ToString(CultureInfo.InvariantCulture)
                + " snapshots=" + BossFixtureSnapshots.ToString(CultureInfo.InvariantCulture)
                + " finalSnapshots=" + BossFixtureFinalSnapshots.ToString(CultureInfo.InvariantCulture)
                + " teardown=" + BossFixtureTeardown);
    }

    private void BossFixtureSamplePhase(string phase)
    {
        try
        {
            string shotDir = Path.Combine(output, "screenshots");
            Directory.CreateDirectory(shotDir);
            CaptureProbeScreenshot(Path.Combine(shotDir, phase + ".png"));
        }
        catch (Exception shotError) { Log("BOSS-FIXTURE screenshot " + phase + " failed: " + shotError.Message); }
        bool roomAllowed = false;
        string denied = "-";
        int bossIn = 0, playersIn = 0, projectilesIn = 0, offscreen = 0;
        try
        {
            CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            roomAllowed = controller != null && ProbeRoomCameraAllowed(controller);
            denied = controller != null && !roomAllowed ? ProbeRoomCameraDeniedReason(controller) : "-";
            Camera camera = controller == null ? null : controller.Camera;
            if (camera != null)
            {
                AIActor boss = BossFixtureFindBoss(BossFixtureRoom);
                if (boss != null)
                {
                    if (BossFixtureInViewport(camera, boss.transform.position)) bossIn = 1;
                    else offscreen++;
                }
                PlayerController[] players = GameManager.Instance.AllPlayers;
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] == null) continue;
                    if (BossFixtureInViewport(camera, players[i].CenterPosition)) playersIn++;
                    else offscreen++;
                }
                var shots = StaticReferenceManager.AllProjectiles;
                if (shots != null)
                {
                    for (int i = 0; i < shots.Count; i++)
                    {
                        Projectile shot = shots[i];
                        if (shot == null || !shot.isActiveAndEnabled) continue;
                        if (BossFixtureInViewport(camera, shot.transform.position)) projectilesIn++;
                        else offscreen++;
                    }
                }
            }
        }
        catch (Exception) { }
        BossFixtureCameraRows.Add(ChancebulonObject(
            "phase", phase,
            "cameraView", BossFixtureCameraView,
            "cameraBasis", roomAllowed ? "room" : "product-native",
            "cameraDeniedReason", denied,
            "bossInViewport", bossIn, "playersInViewport", playersIn,
            "projectilesInViewport", projectilesIn, "offscreenCount", offscreen));
        BossFixturePhaseSamples = BossFixturePhaseSamples + 1;
        if (BossFixtureSnapshotGate.ShouldPublish(phase, BossFixtureLastSnapshotPhase))
        {
            BossFixtureLastSnapshotPhase = phase;
            BossFixturePhaseSeq = BossFixturePhaseSeq + 1;
            BossFixturePublishSnapshot("sample-phase:" + phase, false);
        }
    }

    private static bool BossFixtureInViewport(Camera camera, Vector3 world)
    {
        Vector3 point = camera.WorldToViewportPoint(world);
        return point.z > 0f && point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f;
    }

    private bool BossFixtureRoomLine()
    {
        return (BossFixturePastRoute || BossFixtureRoomNameAccepted(BossFixtureRoomNameState))
            && BossFixtureBossPlacedCount > 0
            && (!BossFixturePastRoute || (BossFixturePastIsGunon()
                ? BossFixturePastController != null : BossFixturePastSceneController != null));
    }

    private bool BossFixtureGatherLine()
    {
        BossRoomGatherResult gather = BossFixtureGather;
        if (gather == null) return false;
        return gather.gathered && gather.meetingSatisfied && gather.phase2 && gather.boarded
            && gather.present > 0 && gather.present == gather.required
            && (BossFixturePastRoute || BossFixtureBoardings == 1);
    }

    private bool BossFixtureIntroLine()
    {
        // 不是每个 Past 场景都有「标准名片 + 血条」这对流程，所以历史上这一行对
        // 非 `fs_bullet` 的场景整段豁免（pilot/robot/convict 的真证据在各自驱动的 N1/N2 里；
        // pilot 在 w71 实测就是 `intro seen=1 card=0 bar=1` 且 `line3=1` 通过的，
        // 而 `BossFinalRogue` 的 prefab 上 `SkipBossCard` 其实是 0 —— 说明那些场景
        // 名片不出现的机制和 `SkipBossCard` 无关，不能拿 prefab 声明去套它们）。
        //
        // #620 的 Marine 实测与 pilot 同型：prefab 上 `SkipBossCard=0`，
        // 但窗口里是 `intro seen=1 card=0 bar=1`——`PastLabMarineController.Engage()`
        // （decompiled/PastLabMarineController.cs:49-64）在 `TriggerSequence` 之后
        // 紧接着 `HandleDialogue("#PRIMERDYNE_MARINE_ENTRY_01")`，名片阶段被对白盖掉。
        // 所以它和其余 Past 场景一样走豁免，不按 prefab 判。
        //
        // 只有 `fs_bullet` 按 prefab 判——那一场里 Agunim 的名片不出现是 prefab 上
        // `SkipBossCard=1` 造成的（w21 实测 card=0）。
        string scene = BossFixtureRegistrationIdentity == null ? null : BossFixtureRegistrationIdentity.scene;
        if (scene != "fs_bullet") return BossFixtureIntroSeen;
        if (!BossFixtureIntroSeen) return false;
        if (!BossFixtureIntroCardExpected()) return true;
        return BossFixtureBarSeen && BossFixtureCardSeen;
    }

    private bool BossFixtureIntroCardExpected()
    {
        // 必须在 intro 阶段就定下来：Agunim 死后 `AgunimDeathController.HandlePostDeathExplosionCR`
        // 会 `Object.Destroy(aiActor)`，收尾时 `BossFixturePastBoss` 已经是 Unity 假 null，
        // 那时再读 prefab 只会得到「不知道」，等于没修。
        if (BossFixtureIntroCardExpectedKnown) return BossFixtureIntroCardExpectedValue;
        if (BossFixturePastBoss == null) return true;
        GenericIntroDoer intro = BossFixturePastBoss.GetComponent<GenericIntroDoer>();
        BossFixtureIntroCardExpectedValue = intro == null || !intro.SkipBossCard;
        BossFixtureIntroCardExpectedKnown = true;
        return BossFixtureIntroCardExpectedValue;
    }

    private bool BossFixtureIntroCardExpectedKnown;
    private bool BossFixtureIntroCardExpectedValue = true;

    private bool BossFixtureKillLine()
    {
        return BossFixtureHealthZero
            && BossFixtureDeathChain && BossFixtureRoomClearedState;
    }

    private string BossFixtureCameraBasis()
    {
        for (int i = 0; i < BossFixtureCameraRows.Count; i++)
        {
            object value;
            if (BossFixtureCameraRows[i].TryGetValue("cameraBasis", out value)
                && string.Equals(Convert.ToString(value), "product-native", StringComparison.Ordinal))
                return "product-native";
        }
        return BossFixtureCameraRows.Count == 0 ? "product-native" : "room";
    }

    private string BossFixtureCameraDeniedReason()
    {
        List<string> reasons = new List<string>();
        for (int i = 0; i < BossFixtureCameraRows.Count; i++)
        {
            object value;
            if (!BossFixtureCameraRows[i].TryGetValue("cameraDeniedReason", out value)) continue;
            string text = Convert.ToString(value);
            if (string.IsNullOrEmpty(text) || text == "-" || text == "None") continue;
            if (!reasons.Contains(text)) reasons.Add(text);
        }
        return reasons.Count == 0 ? "-" : string.Join(";", reasons.ToArray());
    }

    private void BossFixtureEvidence()
    {
        if (BossFixtureEvidenceWritten) return;
        BossFixtureEvidenceWritten = true;
        try
        {
            if (BossFixtureProblem == null)
            {
                string routeProblem = BossRoutePlan.MissingCode(role);
                if (routeProblem.Length == 0) routeProblem = BossRoutePlan.MismatchCode(role);
                if (routeProblem.Length == 0) routeProblem = BossRoutePlan.GatherMissingCode(role);
                if (routeProblem.Length > 0) BossFixtureProblem = routeProblem;
            }
            bool roomLine = BossFixtureRoomLine();
            bool gatherLine = BossFixtureGatherLine();
            bool introLine = BossFixtureIntroLine();
            bool killLine = BossFixtureKillLine();
            bool all = roomLine && gatherLine && introLine && killLine;
            Dictionary<string, object> roomInfo = ChancebulonObject(
                "roomName", BossFixtureRoomNameState,
                "roomGuid", BossFixtureRoomGuid,
                "fingerprint", BossFixtureRoomFingerprint,
                "expectedRoomName", BossFixtureRoomName,
                "bossGuid", BossFixtureBossGuid,
                "bossGuidSeen", BossFixtureBossGuidSeen,
                "bossPlacedCount", BossFixtureBossPlacedCount,
                "bossActorsInRoom", BossFixtureRoomBossActors,
                "bossGuidMatches", BossFixtureBossGuidMatches,
                "floor", BossFixtureCurrentFloor(),
                "seed", BossFixtureSeed,
                "seedBaseline", BossFixtureSeedBaseline,
                "pinBossRoom", BossFixturePinBossRoom,
                "pinUsed", BossFixturePinUsed,
                "pinResolveHow", BossFixturePinResolveHow,
                "pinAuthority", BossFixturePinAuthorityState,
                "slot", BossFixtureSlot,
                "pinArmWrites", BossFixturePinArmWrites,
                "pinAuditHow", BossFixturePinAuditHow,
                "pinAuditRoomName", BossFixturePinAuditRoomName,
                "pinAuditGuid", BossFixturePinAuditGuid,
                "pinAuditFingerprint", BossFixturePinAuditFingerprint,
                "pinAuditPlaced", BossFixturePinAuditPlaced,
                "pinAuditRan", BossFixturePinAuditRan,
                "pinAuditMatched", BossFixturePinAuditMatched,
                "pin", ChancebulonObject(
                    "used", BossFixturePinUsed,
                    "resolve", ChancebulonObject("how", BossFixturePinResolveHow),
                    "armWrites", BossFixturePinArmWrites,
                    "audit", ChancebulonObject(
                        "ran", BossFixturePinAuditRan,
                        "roomName", BossFixturePinAuditRoomName,
                        "guid", BossFixturePinAuditGuid,
                        "fingerprint", BossFixturePinAuditFingerprint,
                        "placed", BossFixturePinAuditPlaced,
                        "how", BossFixturePinAuditHow)),
                "fixtureHealth", BossFixtureFixtureHealth,
                "fixtureHealthRequested", BossFixtureFixtureHealthRequested,
                "fixtureHealthNoRefill", BossFixtureFixtureHealthNoRefill,
                "dungeonSha", BossFixtureDungeonShaState);
            Dictionary<string, object> transportInfo = ChancebulonObject(
                "routeKind", BossFixtureRegistrationIdentity.routeKind,
                "scene", BossFixtureRegistrationIdentity.scene,
                "transport", BossFixtureTransport,
                "departPath", BossFixtureDepartPath,
                "elevatorScanned", BossFixtureElevatorScanned,
                "floorBefore", BossFixtureFloorBefore,
                "floorAfter", BossFixtureFloorAfter,
                "floor1ReadySeconds", BossFixtureFloor1ReadySeconds,
                "floor2ReadySeconds", BossFixtureFloor2ReadySeconds,
                "normalRoomsCleared", 0, "floor1BossDefeated", false,
                "forbidden", BossFixtureForbiddenTransport(),
                "pinBossRoom", BossFixturePinBossRoom,
                "pinUsed", BossFixturePinUsed, "armWrites", BossFixturePinArmWrites,
                "pinAuthority", BossFixturePinAuthorityState, "slot", BossFixtureSlot,
                "priorFloorSelectedBossRoomTouched", (BossFixturePinArmWrites > 0),
                "pinResolveHow", BossFixturePinResolveHow,
                "pinAuditHow", BossFixturePinAuditHow,
                "pinAuditRoomName", BossFixturePinAuditRoomName,
                "pinAuditGuid", BossFixturePinAuditGuid,
                "pinAuditFingerprint", BossFixturePinAuditFingerprint,
                "pinAuditPlaced", BossFixturePinAuditPlaced,
                "pinAuditRan", BossFixturePinAuditRan,
                "pinAuditMatched", BossFixturePinAuditMatched,
                "seed", BossFixtureSeed, "seedBaseline", BossFixtureSeedBaseline);
            Dictionary<string, object> gatherInfo = ChancebulonObject(
                "gathered", BossFixtureGather.gathered,
                "meetingSatisfied", BossFixtureGather.meetingSatisfied,
                "present", BossFixtureGather.present,
                "required", BossFixtureGather.required,
                "phase2", BossFixtureGather.phase2,
                "boarded", BossFixtureGather.boarded,
                "boardings", BossFixtureBoardings,
                "token", BossFixtureGather.token,
                "visibility", BossFixtureGather.visibility,
                "gatherSeconds", BossFixtureGather.gatherSeconds,
                "failure", BossFixtureGatherFailure);
            Dictionary<string, object> introInfo = ChancebulonObject(
                "introSeen", BossFixtureIntroSeen,
                "introStartFrame", BossFixtureIntroStartFrame,
                "introEndFrame", BossFixtureIntroEndFrame,
                "introSeconds", BossFixtureIntroSeconds,
                "cardSeen", BossFixtureCardSeen,
                "barSeen", BossFixtureBarSeen,
                "clientBossIntroFrames", BossFixtureClientIntroFrames,
                "clientIntroSprites", new List<int>(BossFixtureClientIntroSprites),
                "clientPhases", new List<int>(BossFixtureClientPhases),
                "x70Flags", BossFixtureX70Flags,
                "x70FlagsRaw", BossFixtureX70FlagsRaw >= 0 ? (object)BossFixtureX70FlagsRaw : "MISSING(x70Flags)",
                "x70FlagsState", BossFixtureX70FlagsState);
            Dictionary<string, object> killInfo = ChancebulonObject(
                "bossGuidSeen", BossFixtureBossGuidSeen,
                "healthZero", BossFixtureHealthZero,
                "healthZeroFrame", BossFixtureHealthZeroFrame,
                "healthZeroSource", BossFixtureHealthZeroSource,
                "gun", BossFixtureGunName,
                "gunId", BossFixtureGunId,
                "gunShots", BossFixtureGunShots,
                "dodges", BossFixtureDodges,
                "deathChain", BossFixtureDeathChain,
                "killCam", BossFixtureKillCam,
                "roomCleared", BossFixtureRoomClearedState,
                "bossGuids", new List<string>(BossFixtureTargetGuids()),
                "killOrder", new List<string>(BossFixtureKillOrder),
                "primaryGuid", BossFixtureBossGuid,
                "fightSeconds", BossFixtureFightSeconds);
            Dictionary<string, object> cameraInfo = ChancebulonObject(
                "cameraView", BossFixtureCameraView,
                "cameraBasis", BossFixtureCameraBasis(),
                "cameraDeniedReason", BossFixtureCameraDeniedReason(),
                "rows", BossFixtureCameraRows);
            Dictionary<string, object> lines = ChancebulonObject(
                "room", roomLine, "gather", gatherLine, "introCardBar", introLine,
                "kill", killLine, "all", all);
            Dictionary<string, object> roomEntry = ChancebulonObject(
                "instance", BossFixtureInstance,
                "case", BossFixtureCase,
                "test_id", BossFixtureRegistrationIdentity.testId,
                "issue", BossFixtureRegistrationIdentity.issue,
                "observation", BossFixturePresentationObservation,
                "role", role,
                "targetFloor", BossFixtureTargetFloor,
                "cameraView", BossFixtureCameraView,
                "cameraBasis", BossFixtureCameraBasis(),
                "cameraDeniedReason", BossFixtureCameraDeniedReason(),
                "camera", cameraInfo,
                "transport", transportInfo,
                "room", roomInfo,
                "gather", gatherInfo,
                "intro", introInfo,
                "kill", killInfo,
                "routePlan", BossRoutePlan.Summary(),
                "routeSteps", BossRoutePlan.ReceiptRows(role),
                "fixtureCompliance", (object)BossRoutePlan.ReadCompliance(Arg("-etgm-fixture-compliance")) ?? "-",
                "fourLines", lines,
                "stage", BossFixtureStage,
                "problem", BossFixtureProblem ?? "-",
                "screenshots", "screenshots/<phase>.png (floor1-ready/descend/floor2-ready/gather-pre/gather-done/intro-start/intro-end/combat/death)",
                "boundary", BossFixturePinBossRoom
                    ? "tests-only real dedicated boss room; native elevator; opt-in pin recorded per role; no src change; no deployment"
                    : "tests-only real dedicated boss room; native elevator; no pin; no src change; no deployment");
            bool presentationPass = BossFixturePresentationObservation != null
                && BossFixturePresentationObservation.status == "PASS";
            string statusText = BossFixtureProblem != null
                ? BossFixtureProblem
                : (!all ? "INCOMPLETE(four-lines)" : BossFixturePresentationObservation.status);
            Dictionary<string, object> receipt = ChancebulonObject(
                "schema", 1, "issue", BossFixtureRegistrationIdentity.issue,
                "test_id", BossFixtureRegistrationIdentity.testId,
                "testId", BossFixtureRegistrationIdentity.testId,
                "instanceId", BossFixtureInstance,
                "role", role,
                "measurement", "room-entry",
                "cameraView", BossFixtureCameraView,
                "status", statusText,
                "fourLines", lines,
                "roomEntry", roomEntry,
                "routeSteps", BossRoutePlan.ReceiptRows(role),
                "routePlan", BossRoutePlan.Summary(),
                "fixtureCompliance", (object)BossRoutePlan.ReadCompliance(Arg("-etgm-fixture-compliance")) ?? "-",
                "validated", true, "passed", all && presentationPass,
                "transportPassed", all, "presentationPassed", presentationPass,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "tests-only; real dedicated floor-2 boss room; no product acceptance");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(receipt, out data);
            if (result.Failed)
                throw new InvalidDataException("Gorgun room-entry receipt serialization failed: " + result.FormattedMessages);
            string text = fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data));
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"), text);
            Directory.CreateDirectory(Path.Combine(output, "room-entry"));
            File.WriteAllText(Path.Combine(Path.Combine(output, "room-entry"), role + "-room-entry.json"), text);
            BossFixtureLogBoth("evidence role=" + role
                + " line1Room=" + (roomLine ? 1 : 0)
                + " line2Gather=" + (gatherLine ? 1 : 0)
                + " line3IntroCardBar=" + (introLine ? 1 : 0)
                + " line4Kill=" + (killLine ? 1 : 0)
                + " all=" + (all ? 1 : 0)
                + " observerFinalized=" + BossFixtureObserverFinalized.ToString(CultureInfo.InvariantCulture)
                + " teardown=" + BossFixtureTeardown
                + " snapshots=" + BossFixtureSnapshots.ToString(CultureInfo.InvariantCulture)
                + " finalSnapshots=" + BossFixtureFinalSnapshots.ToString(CultureInfo.InvariantCulture)
                + " status=" + statusText);
        }
        catch (Exception error)
        {
            Log("BOSS-FIXTURE evidence write failed: " + error);
        }
    }

    private IEnumerator BossFixtureChecks()
    {
        BossFixtureSnapshots = 0;
        BossFixtureFinalSnapshots = 0;
        BossFixtureObserverFinalized = 0;
        BossFixtureFinalPublished = 0;
        BossFixturePhaseSeq = 0;
        BossFixturePhaseSamples = 0;
        BossFixtureLastSnapshotPhase = "";
        BossFixtureTeardown = "skipped:not-registered";
        BossFixtureTeardownException = "-";
        BossFixtureRequireRegistration();
        BossFixtureStarted = Time.realtimeSinceStartup;
        RequestFixtureHealth();
        BossFixtureSlot = BossFixtureReadSlot();
        BossFixtureSeedBaseline = Arg("-etgm-boss-seed-baseline") ?? "-";
        BossFixtureLogBoth("start role=" + role
            + " instance=" + BossFixtureInstance
            + " cameraView=" + BossFixtureCameraView
            + " slot=" + BossFixtureSlot
            + " budget=" + BossFixtureOverallBudget.ToString("0", CultureInfo.InvariantCulture)
            + " pin=" + (BossFixturePinBossRoom ? "on seed=" + BossFixtureSeed + " seedBaseline=" + BossFixtureSeedBaseline : "none")
            + " postKillHold=" + BossFixturePostKillHoldSeconds.ToString("0", CultureInfo.InvariantCulture));
        if (!BossFixturePostKillHoldValid())
        {
            BossFixtureFail("INVALID(fixture:post-kill-hold-invalid)",
                "-etgm-boss-post-kill-hold-seconds must be 1..120; got " + (Arg("-etgm-boss-post-kill-hold-seconds") ?? "<missing>"));
            yield break;
        }
        try
        {
            yield return BossFixturePastRoute ? BossFixturePastFlow() : BossFixtureFlow();        }
        finally
        {
            // Iterator finally: runs on normal completion, on yield break, and on StopCoroutine/Dispose.
            // Close the registered meter *before* the final snapshot, so the receipt it publishes is
            // the one the teardown receipt carries rather than one written after the reader left.
            BossFixtureFinalizeObserver();
            try { BossFixturePublishSnapshot("teardown", true); }
            catch (Exception teardownError)
            {
                BossFixtureTeardown = "skipped:exception:" + teardownError.GetType().Name;
                BossFixtureTeardownException = teardownError.GetType().Name;
            }
        }
        BossFixtureEvidence();
        BossFixtureLogBoth("done role=" + role
            + " stage=" + BossFixtureStage
            + " observerFinalized=" + BossFixtureObserverFinalized.ToString(CultureInfo.InvariantCulture)
            + " teardown=" + BossFixtureTeardown
            + " snapshots=" + BossFixtureSnapshots.ToString(CultureInfo.InvariantCulture)
            + " finalSnapshots=" + BossFixtureFinalSnapshots.ToString(CultureInfo.InvariantCulture)
            + " problem=" + (BossFixtureProblem ?? "-")
            + " elapsed=" + (Time.realtimeSinceStartup - BossFixtureStarted).ToString("0.0", CultureInfo.InvariantCulture));
    }

    private IEnumerator BossFixtureFlow()
    {
        string forbidden = BossFixtureForbiddenTransport();
        if (forbidden != "none")
        {
            BossFixtureFail(forbidden, "argv carries a forbidden transport flag");
            yield break;
        }
        // PREREG 7.27.3：钩子必须在 floor 1 **生成之前**装好 —— floor 1 的生成正是下面那次等待的事件，
        // 而 SelectBossRoom() 只在该次生成里被调用。早装失败不致命：floor1-ready 之后还会再 resolve 一次。
        if (BossFixturePinBossRoom && BossFixtureIsHostAuthority())
        {
            BossFixtureStage = "pin-arm-early";
            yield return BossFixtureWait("game manager for pin",
                delegate { return GameManager.Instance != null; }, 120f);
            if (!BossFixtureWaitOk)
            {
                BossFixtureFail("INVALID(fixture:gm-not-ready-for-pin)", "label=" + BossFixtureWaitLabel);
                yield break;
            }
            GlobalDungeonData.ValidTilesets earlyTileset;
            if (BossFixtureTryTargetTileset(out earlyTileset))
            {
                string problemBefore = BossFixtureProblem;
                string stageBefore = BossFixtureStage;
                if (BossFixtureResolvePin())
                {
                    BossFixtureLogBoth("pin early-arm armed before generation targetFloor=" + BossFixtureTargetFloor);
                }
                else
                {
                    // 早装只是提前量：解析不了就退回 floor1-ready 之后再装，别让窗口因提前量而失败。
                    BossFixtureProblem = problemBefore;
                    BossFixtureStage = stageBefore;
                    BossFixtureLogBoth("pin early-arm deferred (resolve not ready yet)");
                }
            }
            else
            {
                BossFixtureLogBoth("pin early-arm skipped: tileset chain not resolvable yet");
            }
        }
        // 1) normal run reaches floor 1 ready; no room clearing, no floor-1 boss, no floor progression.
        BossFixtureStage = "floor1-ready";
        yield return BossFixtureWait("native floor 1",
            delegate { return BossFixtureFloorReady(1); }, 180f);
        if (!BossFixtureWaitOk)
        {
            BossFixtureFail("INVALID(fixture:floor1-not-ready)", "label=" + BossFixtureWaitLabel);
            yield break;
        }
        BossFixtureFloor1ReadySeconds = Time.realtimeSinceStartup - BossFixtureStarted;
        BossFixtureSamplePhase("floor1-ready");
        if (!BossFixtureResolvePin()) yield break;
        // 2) ride the native elevator the game placed on this floor; wait for the floor counter native counter advance.
        while (BossFixtureFloorCounter() < BossFixtureTargetFloor)
        {
            yield return BossFixtureDescend();
            if (BossFixtureProblem != null) yield break;
            yield return BossFixtureWait("native elevator floor " + BossFixtureFloorCounter(),
                delegate { return BossFixtureFloorReady(BossFixtureFloorCounter()); }, 150f);
            if (!BossFixtureWaitOk)
            {
                BossFixtureFail("INVALID(fixture:elevator-floor-not-ready)", BossFixtureWaitLabel);
                yield break;
            }
        }
        BossFixtureSamplePhase("descend");
        // 3) target floor ready (same compound native readiness the main run uses).
        BossFixtureStage = "floor2-ready";
        yield return BossFixtureWait("native target floor",
            delegate { return BossFixtureFloorReady(BossFixtureTargetFloor); }, 150f);
        if (!BossFixtureWaitOk)
        {
            BossFixtureFail("INVALID(fixture:floor2-not-ready)", "label=" + BossFixtureWaitLabel);
            yield break;
        }
        BossFixtureFloor2ReadySeconds = Time.realtimeSinceStartup - BossFixtureStarted;
        BossFixtureSamplePhase("floor2-ready");
        if (!BossFixtureFinishPin()) yield break;
        // 4) generated room identity: FLOOR_BOSS room + readable name + the configured Boss prefab really placed.
        BossFixtureStage = "room-identity";
        RoomHandler room = null;
        string roomName = null;
        int placed = -1;
        float roomUntil = Time.realtimeSinceStartup + 60f;
        while (Time.realtimeSinceStartup < roomUntil)
        {
            room = BossFixtureFindFloorBossRoom();
            if (room != null)
            {
                roomName = BossFixtureName(room);
                placed = BossFixturePlacedBossCount(room);
                if (!string.IsNullOrEmpty(roomName) && placed > 0) break;
            }
            yield return null;
        }
        BossFixtureRoom = room;
        BossFixtureRoomNameState = roomName ?? "-";
        BossFixtureBossPlacedCount = placed;
        if (room == null)
        {
            BossFixtureFail("INVALID(fixture:room-not-ready)", "no FLOOR_BOSS room on target floor");
            yield break;
        }
        BossRoomFingerprint fingerprint = RealPlayBossRoomEntry.Fingerprint(room);
        BossFixtureRoomGuid = fingerprint.guid;
        BossFixtureRoomFingerprint = fingerprint.Describe();
        BossFixtureDungeonShaState = BossFixtureDungeonSha();
        BossFixtureLogBoth("room floor=" + BossFixtureCurrentFloor()
            + " name=" + BossFixtureRoomNameState
            + " guid=" + BossFixtureRoomGuid
            + " placedBoss=" + BossFixtureBossPlacedCount
            + " dungeonSha=" + BossFixtureDungeonShaState
            + " fingerprint=" + BossFixtureRoomFingerprint);
        if (string.IsNullOrEmpty(roomName))
        {
            BossFixtureFail("INVALID(fixture:room-not-readable)",
                "native target floor ready but the boss room name stayed empty");
            yield break;
        }
        if (!BossFixtureRoomNameAccepted(roomName))
        {
            // Room does not match the expectation -> room/seeding problem, never a Boss-identity problem.
            BossFixtureFail("INVALID(fixture:seed-baseline-diverged)",
                "expected=" + BossFixtureRoomName + " allowed=" + BossFixtureRoomAllowed
                + " pattern=" + BossFixtureRoomPattern + " actual=" + roomName
                + " guid=" + BossFixtureRoomGuid);
            yield break;
        }
        if (!string.IsNullOrEmpty(BossFixtureBossGuid)
            && !string.Equals(BossFixtureBossGuidSeen, "-", StringComparison.Ordinal)
            && !string.Equals(BossFixtureBossGuidSeen, BossFixtureBossGuid, StringComparison.Ordinal))
        {
            // Room matched but the Boss inside is not the expected one: a distinct code from the room check.
            BossFixtureFail("INVALID(fixture:boss-guid-mismatch)",
                "room=" + roomName + " expected=" + BossFixtureBossGuid + " seen=" + BossFixtureBossGuidSeen);
            yield break;
        }
        if (placed <= 0)
        {
            BossFixtureFail("INVALID(fixture:boss-not-placed)",
                "room " + roomName + " has no placed configured Boss prefab (placed=" + placed + ")");
            yield break;
        }
        BossRoutePlan.MarkFirst(role, "elevator", BossFixtureCurrentFloor(), BossFixtureTilesetName(),
            BossFixtureRoomNameState, BossFixtureBossGuid, BossFixtureDungeonShaState, 0, false);
        // 5) gather at the product's boss-door meeting point and let the product's own gate board us.
        BossFixtureStage = "gather";
        // Client intro meter must attach immediately after room entry, before the first intro frame.
        if (role != "A") BossFixtureObserveClientIntro();
        // Begin the boss-specific observation before boarding/intro, not after its visible entrance.
        if (BossFixtureObserver != null) StartCoroutine(BossFixtureObserver(this, room));
        BossFixtureSamplePhase("gather-pre");
        long boardingsBefore = 0;
        try { boardingsBefore = Field<long>("bossBoardingsApplied"); } catch (Exception) { boardingsBefore = 0; }
        BossFixtureGather = new BossRoomGatherResult();
        yield return RealPlayBossRoomEntry.Gather(this, room, role, role == "A" ? 0 : 1,
            BossFixtureGatherBudget,
            delegate(string line) { BossFixtureLogBoth(line); },
            BossFixtureGather);
        BossFixtureGatherFailure = BossFixtureGather.failure ?? "-";
        long boardingsAfter = boardingsBefore;
        try { boardingsAfter = Field<long>("bossBoardingsApplied"); } catch (Exception) { boardingsAfter = boardingsBefore; }
        long boardingsDelta = boardingsAfter - boardingsBefore;
        BossFixtureBoardings = boardingsDelta <= 0 ? 0 : (boardingsDelta > int.MaxValue ? int.MaxValue : (int)boardingsDelta);
        BossFixtureLogBoth("gather result=" + BossFixtureGatherFailure
            + " present=" + BossFixtureGather.present
            + " required=" + BossFixtureGather.required
            + " phase2=" + (BossFixtureGather.phase2 ? 1 : 0)
            + " boarded=" + (BossFixtureGather.boarded ? 1 : 0)
            + " boardings=" + BossFixtureBoardings
            + " visibility=" + BossFixtureGather.visibility);
        if (!string.IsNullOrEmpty(BossFixtureGather.failure))
        {
            string failure = BossFixtureGather.failure;
            if (failure.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0)
                BossFixtureFail("UNOBSERVED(stage-timeout:gather)", failure);
            else if (failure.StartsWith("INVALID(", StringComparison.Ordinal))
                BossFixtureFail(failure, "gather failure");
            else
                BossFixtureFail("INVALID(boss-assembly:" + failure + ")", "gather failure");
            yield break;
        }
        BossRoutePlan.MarkBossDoor(role, BossFixtureCurrentFloor(), BossFixtureTilesetName(),
            BossFixtureRoomNameState,
            string.Equals(BossFixtureBossGuidSeen, "-", StringComparison.Ordinal) ? BossFixtureBossGuid : BossFixtureBossGuidSeen,
            BossFixtureDungeonShaState, 0, true);
        int matches = 0;
        BossFixtureRoomBossActors =
            BossFixtureCountActiveBosses(room, out matches);
        BossFixtureBossGuidMatches = matches;
        BossFixtureSamplePhase("gather-done");
        // Start the screenshot series before the intro.  The floor water/poison material and the
        // boss actor's first visible frame are part of the user-visible presentation; starting at
        // the combat loop would miss the room-entry timing entirely.
        combatPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        StartCoroutine(BossFixtureShotPump(room));
        // 6) native intro + boss card + boss health bar on this end.
        yield return BossFixtureIntroCardBar();
        if (BossFixtureProblem != null) yield break;
        // 7) real damage chain on the authority; the client only observes the replicated death/clear.
        if (Time.realtimeSinceStartup - BossFixtureStarted > BossFixtureOverallBudget)
        {
            BossFixtureFail("UNOBSERVED(stage-timeout:overall)", "overall deadline reached before combat");
            yield break;
        }
        if (role == "A") yield return BossFixtureKillBoss();
        else yield return BossFixtureObserveClientFight();
        BossFixtureSamplePhase("done");
    }
}

// Pure helper: keeps the client-intro raw/phase bookkeeping testable without Unity.
public static class BossFixtureIntroWiring
{
    public static int Raw(int flags) { return flags; }
    public static int Phase(int flags) { return flags & 0x1F; }
    public static int Record(int flags, List<int> phases, ref int raw, ref int aggregate)
    {
        raw = Raw(flags);
        aggregate |= flags;
        int phase = Phase(flags);
        if (phases != null && !phases.Contains(phase)) phases.Add(phase);
        return phase;
    }
}

// <ELEVATOR-GATE-BEGIN>
// Pure, Unity-free fail-closed gate for the elevator descent step (issue 92 diagnostics).
// Compiled on its own by tests/test_boss_fixture_elevator_gate.ps1, which asserts that an
// unusable elevator produces a readable INVALID(fixture:elevator-unavailable) code instead of
// a silent success, and that an advanced floor counter produces no verdict at all.
public static class BossFixtureElevatorGate
{
    public const string Code = "INVALID(fixture:elevator-unavailable)";
    public const string DetailNoPlayer = "no-player";

    public static string DetailNoElevator(int scanned)
    {
        return "no-elevator scanned=" + scanned;
    }

    public static string DetailCounter(int floorBefore, int floorAfter, string departPath)
    {
        return "counter-not-advanced before=" + floorBefore + " after=" + floorAfter
            + " departPath=" + departPath;
    }

    public static string Evaluate(bool hasPlayer, bool hasElevator, int scanned,
        int floorBefore, int floorAfter, string departPath)
    {
        if (!hasPlayer) return Code + " detail=" + DetailNoPlayer;
        if (!hasElevator) return Code + " detail=" + DetailNoElevator(scanned);
        if (floorAfter <= floorBefore)
            return Code + " detail=" + DetailCounter(floorBefore, floorAfter, departPath);
        return null;
    }

    public static bool IsFailClosed(string verdict)
    {
        return verdict != null && verdict.StartsWith(Code + " detail=", System.StringComparison.Ordinal);
    }
}
// <ELEVATOR-GATE-END>


// <ELEVATOR-DIAG-BEGIN>
// Pure, Unity-free elevator-departure diagnostics for the boss fixtures (issue 92).
// Compiled on its own by tests/test_boss_fixture_elevator_diagnostics.ps1. Every field is
// tri-state: an unreadable input becomes unobserved(input-missing:<field>) and never a silent
// 0/false; the raw sample is echoed in the line so a reviewer can judge without guessing.
public static class BossFixtureElevatorDiagnostics
{
    public sealed class Sample
    {
        public string Role = "A";
        // name#instanceId of the controller this sample was taken from; the fallback below prints
        // the same pair, so "the fallback hit another instance" is decidable from one window log.
        public string Instance = null;     // null = unreadable
        public string ArrivedState = "";   // Tribool.ToString(), "" = unreadable
        public string Clip = null;         // null = unreadable, "" = animator has no clip right now, else clip name
        public int CompletedHooks = -1;     // AnimationCompleted subscriber count, -1 = unreadable
        public string DepartPath = "";      // platform-trigger | native-DoDeparture-fallback | ""
        public int FloorBefore = -1;
        public int FloorAfter = -1;
        public int Enqueued = -1;           // product deferred-floor enqueue counter
        public int Consumed = -1;           // product deferred-floor consume counter
    }

    // Single sentinel formatter: every unreadable input funnels through here, so the
    // "unobserved(input-missing:<field>)" shape cannot drift between helpers.
    public static string Missing(string field)
    {
        return "unobserved(input-missing:" + field + ")";
    }

    // Reflected member names this diagnostics depends on. The offline gate asserts these
    // identifiers still exist in the product sources (and, when the decompiled tree is
    // available, in the native sources) so a rename fails offline instead of silently
    // turning every field into unobserved(...) at the next native window.
    public static readonly string[] ReflectedProductNames =
    {
        "deferredFloorEnqueued", "deferredFloorConsumed"
    };

    public static readonly string[] ReflectedNativeNames =
    {
        "m_isArrived", "elevatorAnimator", "CurrentClip", "AnimationCompleted"
    };

    private static string Text(string value, string field)
    {
        return string.IsNullOrEmpty(value) ? Missing(field) : value;
    }

    // Clip is tri-state: null means the reflection failed (input-missing), the empty string
    // means the animator legally has no current clip at this instant, anything else is a name.
    private static string ClipText(string clip)
    {
        if (clip == null) return Missing("clip");
        if (clip.Length == 0) return "none";
        return clip;
    }

    private static string Num(int value, string field)
    {
        return value < 0 ? Missing(field)
            : value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    // arrived is only true for Tribool.Ready; any other readable state is an explicit false.
    private static string Arrived(string state)
    {
        if (string.IsNullOrEmpty(state) || state == "unknown" || state == "null")
            return Missing("m_isArrived");
        return state == "Ready" ? "true" : "false";
    }

    public static string Describe(Sample sample)
    {
        if (sample == null) return "elevator-diag " + Missing("sample");
        return "elevator-diag role=" + Text(sample.Role, "role")
            + " instance=" + Text(sample.Instance, "instance")
            + " arrived=" + Arrived(sample.ArrivedState)
            + " rawState=" + Text(sample.ArrivedState, "m_isArrived")
            + " clip=" + ClipText(sample.Clip)
            + " completedHooks=" + Num(sample.CompletedHooks, "completedHooks")
            + " departPath=" + Text(sample.DepartPath, "departPath")
            + " floorBefore=" + Num(sample.FloorBefore, "floorBefore")
            + " floorAfter=" + Num(sample.FloorAfter, "floorAfter")
            + " enqueued=" + Num(sample.Enqueued, "enqueued")
            + " consumed=" + Num(sample.Consumed, "consumed");
    }

    public static bool AnyMissing(Sample sample, string line)
    {
        return sample == null || line.IndexOf("input-missing", System.StringComparison.Ordinal) >= 0;
    }
}
// Group-3 offline slice: the two "exactly once" rules are pure so a gate can drive them with csc.
public static class BossFixtureSnapshotGate
{
    public static bool ShouldPublish(string phase, string lastPhase)
    {
        return !string.Equals(phase, lastPhase, StringComparison.Ordinal);
    }

    public static bool AcceptFinal(int alreadyPublished)
    {
        return alreadyPublished == 0;
    }
}

// <ELEVATOR-DIAG-END>
