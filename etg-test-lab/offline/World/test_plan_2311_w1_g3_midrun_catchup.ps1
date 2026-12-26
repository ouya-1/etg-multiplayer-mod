function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$src = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc ((Join-Path $PSScriptRoot '../../..')) 'EtgMultiplayerMidRunJoin.cs')).Replace("`r`n", "`n")
function Extract([string]$pattern) {
    $hits = [regex]::Matches($src, $pattern, 'Multiline, Singleline')
    if ($hits.Count -ne 1) { throw "Expected one source match: $pattern" }
    $hits[0].Value
}
function Method([string]$name) {
    ProjectFlow (Extract ('^        (?:internal|private) (?:static )?void ' + $name + '\([^\n]*\)(?: \{[^\n]*\}|\n        \{.*?^        \})'))
}
# Bind the moved flow to the same offline engine and host-port doubles.
function ProjectFlow([string]$body) {
    $body = $body -creplace '\(Port port, ', '(' -creplace '\(Port port\)', '()' -creplace '\(port, ', '(' -creplace '\(port\)', '()'
    $ports = @{ CatchUp='midRunCatchUpState'; Run='runId'; IsClient='IsClient'; Hosting='hosting'; SessionStarted='sessionStarted'; SettlementPending='settlementPending'; SettlementFinalized='settlementFinalized'; HostFloor='hostFloorCounter'; Peers='remotePlayers'; GetLife='GetCoopLife'; RequestBroadcast='coopLifeReplication.RequestBroadcast'; Cleanup='RunMidRunCleanup' }
    foreach ($name in $ports.Keys) { $body = $body -creplace ('\bport\.' + $name + '\b'), $ports[$name] }
    $body -creplace '(?m)^        internal void', '        private void' -creplace '\bport\.', '' -creplace '\bEtgMultiplayerPlugin\.MaxPeers\b', 'MaxPeers' -creplace '\bPort\.Finite\b', 'IsFinite' -creplace '\bPort\.', '' -creplace 'life\.SetPhase\(', 'SetLifePhase(life, '
}
$rules = Extract '^    public struct MidRunCatchUpPackage\b.*?(?=^    internal sealed class MidRunJoinFlow)'
$root = (Join-Path $PSScriptRoot '../../..')
$state = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerMidRunCatchUpState.cs')
$lifecycle = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerLifecycle.cs')
$isolator = [regex]::Matches($lifecycle, '^        private void RunCleanupStepIsolated\([^\n]*\)\r?\n        \{.*?^        \}', 'Multiline, Singleline')
if ($isolator.Count -ne 1) { throw 'Expected one production cleanup isolator' }
$hostCode = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerGhostEquipment.cs')).Replace("`r`n", "`n")
$fields = @(
    [regex]::Match($hostCode, '(?ms)^        internal enum ClientGameplayReadiness\b.*?^        \}').Value
    [regex]::Match($hostCode, '(?ms)^        \[System.Flags\]\n        internal enum ReadinessBlockMask\b.*?^        \}').Value
    (Extract '^        internal const string MidRunHydrateInput\b.*?^        private readonly Action clearLockedPlayerInput;').Replace('private readonly Action clearLockedPlayerInput;', '')
    (Extract '^        private static readonly Action clearPrimaryPlayerInput[^\n]+')
    [regex]::Match($hostCode, '(?m)^        private readonly EtgMultiplayer\.EtgMultiplayerMidRunCatchUpState midRunCatchUpState = [^\n]+;').Value
) -join [Environment]::NewLine
# Bind moved members by declaring type; do not reimplement the dirty mask or reset rules.
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles @(foreach ($unit in 'MidRunJoinWarpIntentCore','ActiveUseLedgerCore','CoopLifeReplicationCore','ActiveEffectFeedback') {
    Resolve-EtgmSrc $root "EtgMultiplayer${unit}.cs"
})
$prepareCredit = (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EtgMultiplayerPlugin.PrepareActiveEffectsForNewMidRunSeat(System.Int32)').Source
$warp = 'EtgMultiplayer.MidRunJoinWarpIntentCore'
$warpReset = New-TestProjection -Index $index -Prefix 'internal sealed class MidRunJoinWarpIntentCore {' -Suffix '}' -MemberIds @(
    "F:$warp.clientHotJoinWarpPending", "F:$warp.clientHotJoinWarpFloor", "M:$warp.Reset"
)
$credit = 'EtgMultiplayer.ActiveUseLedgerCore'
$creditQueue = New-TestProjection -Index $index -Prefix 'public sealed class ActiveUseLedgerCore {' -Suffix '}' -MemberIds @(
    "F:$credit.damageCreditDirtySlots", "P:$credit.DamageCreditDirtySlots",
    "M:$credit.QueueCredit(System.Int32)", "M:$credit.RetireCredit(System.Int32)"
)
$rep = 'EtgMultiplayer.CoopLifeReplicationCore'
$broadcast = New-TestProjection -Index $index -Prefix 'private sealed class CoopLifeReplicationCore {' -Suffix '}' -MemberIds @(
    "F:$rep.coopLifeSendTimer", "M:$rep.RequestBroadcast"
)
$methods = @(
    'EnsureMidRunCatchUpRun','GrantMidRunFloorCatchUp','PruneVacatedMidRunJoinSlots','NoteMidRunJoinAdmitted','TickMidRunJoiners',
    'EnterMidRunGhostWait','ReleaseMidRunGhostWait','ResetMidRunJoinState','ReleaseMidRunHydrateInputLock',
    'ResetJoinState','BeginHostDirectedWait','EndWait','ClearLockedPlayerInput','ClearPrimaryPlayerInput'
) | ForEach-Object { Method $_ }
$code = @"
$state
namespace EtgMultiplayer { $($warpReset.Code) }
namespace MidRun2311G3 {
using EtgMultiplayer;
$rules
public class Probe {
$fields
readonly Action clearLockedPlayerInput;
public Probe() { clearLockedPlayerInput = ClearLockedPlayerInput; }
void RunMidRunCleanup(string domain, Action action) { RunCleanupStepIsolated("midrun", domain, action); }
$($broadcast.Code)
$($isolator[0].Value)
$($methods -join "`n")
$prepareCredit
$(Extract '^        internal static [^\n]+ QualityFromIndex\b.*?^        \}')
$(Extract '^        private static [^\n]+ RollCatchUp\b.*?^        \}')
    const int MaxPeers = 3;
    class ActiveEffectsFixture {
        $($creditQueue.Code)
        public readonly ActiveUseLedgerCore activeUseLedger = new ActiveUseLedgerCore();
        public int damageCreditDirtySlots { get { return activeUseLedger.DamageCreditDirtySlots; } }
        public ActiveEffectsFixture() { activeUseLedger.QueueCredit(14); }
        public int damageCreditJoinWorld = -1, activeItemAnswerGeneration = 3;
        public float damageCreditLedgerTotal = 42f;
        public readonly float[] damageCreditJoinTotals = new float[MaxPeers + 1];
    }
    readonly ActiveEffectsFixture activeEffectsState = new ActiveEffectsFixture();
    Guid runId = Guid.NewGuid(), participant = Guid.NewGuid();
    int hostFloorCounter = 3, grants, releases;
    bool IsClient, settlementPending, settlementFinalized, SteamHasLobby, failLog;
    bool hosting = true, sessionStarted = true, connected = true, recovering, combat, capacity = true;
    class Peer { public int floor = 3; public bool hasPos = true; }
    class RoomHandler {
        public enum ActiveEnemyType { RoomClear }
        public bool IsSealed = false;
        public bool HasActiveEnemies(ActiveEnemyType t) { return false; }
    }
    class Vector2 {
        public static readonly Vector2 zero = new Vector2();
        public RoomHandler GetAbsoluteRoom() {
            if (this == zero) throw new Exception("missing ghost anchor used for room lookup");
            return null;
        }
    }
    enum CoopRevivalKind { Boss }
    const int LifePhaseDowned = 1, LifePhaseReviveCommitted = 2, LifeReasonMidRunWait = 3;
    const float GhostMovementMultiplier = 1f;
    readonly CoopLifeReplicationCore coopLifeReplication = new CoopLifeReplicationCore();
    class CoopLife {
        public Vector2 anchor = Vector2.zero;
        public bool downed, committedPublished;
        public int anchorFloor, reason, deaths, reviveFloor, rescuer;
        public float ghostSpeed, progress;
        public CoopRevivalKind revival;
    }
    class PlayerController {
        public RoomHandler CurrentRoom = new RoomHandler();
        public Vector2 CenterPosition = Vector2.zero;
        public bool fail;
        public int clears;
        public void ClearInputOverride(string key) {
            if (key != MidRunHydrateInput) throw new Exception("wrong key");
            clears++;
            if (fail) throw new Exception("injected unlock");
        }
    }
    internal class PickupObject {
        public enum ItemQuality { D = 1, C, B, A }
        public ItemQuality quality = ItemQuality.C;
    }
    class Gun : PickupObject {}
    class PassiveItem : PickupObject {}
    class PlayerItem : PickupObject {}
    class SpiceItem : PlayerItem {}
    class GameObject {
        public PickupObject pickup;
        public T GetComponent<T>() where T : class { return pickup as T; }
    }
    class WeightedGameObject { public GameObject gameObject; }
    class GenericLootTable {
        readonly List<WeightedGameObject> entries = new List<WeightedGameObject>();
        public GenericLootTable(params PickupObject[] items) {
            foreach (var item in items)
                entries.Add(new WeightedGameObject { gameObject = new GameObject { pickup = item } });
        }
        public List<WeightedGameObject> GetCompiledRawItems() { return entries; }
    }
    class RewardManager {
        public GenericLootTable GunsLootTable = new GenericLootTable(new SpiceItem(), new Gun());
        public GenericLootTable ItemsLootTable = new GenericLootTable(new PlayerItem(), new SpiceItem(), new PassiveItem());

        // Force the first eligible roll. Spice can compete at any tier in both compiled tables.
        public GameObject GetItemForPlayer(PlayerController host, GenericLootTable table,
            PickupObject.ItemQuality quality, List<GameObject> excluded) {
            for (var tier = quality; tier >= PickupObject.ItemQuality.D; tier--) {
                foreach (var entry in table.GetCompiledRawItems()) {
                    var obj = entry.gameObject;
                    if (excluded != null && excluded.Contains(obj)) continue;
                    if (obj.pickup is SpiceItem || obj.pickup.quality == tier) return obj;
                }
            }
            return null;
        }
    }
    readonly List<string> deliveries = new List<string>();
    bool CommitDirectHostPickup(PickupObject item, byte slot, Vector2 position) {
        deliveries.Add(slot + "/" + item.GetType().Name);
        if (item is Gun) grants++;
        return true;
    }
    class GameManager {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public bool IsLoadingLevel = false;
        public PlayerController PrimaryPlayer = new PlayerController();
        public RewardManager RewardManager = new RewardManager();
    }
    Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer> { { 1, new Peer() } };
    bool CoopSlotConnected(int slot) { return connected && !recovering; }
    Guid ParticipantForSlot(int slot) { return participant; }
    bool LocalVitalsReady() { return true; }
    int OccupiedRunSeats() { return 2; }
    bool MidRunJoinAllowedInCurrentScene() { return true; }
    bool SteamIsHostSide() { return false; }
    void SetSteamRoomJoinable(bool b, string phase) {}
    int answerRetirements;
    bool preparedBeforeRetirement;
    void RetireActiveItemAnswersForRebind(int slot, Guid id) {
        answerRetirements++;
        preparedBeforeRetirement = id == Guid.Empty && midRunCatchUpState.IsPending(slot)
            && activeEffectsState.damageCreditJoinWorld == activeEffectsState.activeItemAnswerGeneration
            && activeEffectsState.damageCreditJoinTotals[slot] == activeEffectsState.damageCreditLedgerTotal
            && (activeEffectsState.damageCreditDirtySlots & (1 << slot)) == 0;
    }
    int logFaults;
    void LogBoth(string text) {
        if (failLog) { logFaults++; throw new Exception("injected log"); }
    }
    bool HasHostPickupCapacity(int total) { return capacity; }
    bool AnyTeamCombatOrBossRoomActive(PlayerController player, out RoomHandler room) { room = player.CurrentRoom; return combat; }
    // Only seat 1 reaches the ghost life path in these cases.
    readonly CoopLife seatLife = new CoopLife();
    CoopLife GetCoopLife(int slot) {
        if (slot != 1) throw new Exception("unexpected life slot");
        return seatLife;
    }
    Vector2 SelectMidRunGhostWaitAnchor(RoomHandler room, PlayerController host) { return Vector2.zero; }
    bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    void SetLifePhase(CoopLife life, int phase, int reason) { life.reason = reason; }
    void BroadcastCoopLife() { releases++; }
    bool CommitCoopRevival(int slot, int deaths, int rescuer, int floor, CoopRevivalKind kind) {
        throw new Exception("unexpected standard revival");
    }
    static int checks;
    static void Check(bool ok, string label) { checks++; if (!ok) throw new Exception(label); }
    void CheckDeliveries(int floor, string expected) {
        hostFloorCounter = floor;
        GrantMidRunFloorCatchUp(2, null, Vector2.zero);
        GrantMidRunFloorCatchUp(2, null, Vector2.zero);
        string actual = string.Join(",", deliveries);
        Check(actual == expected, "floor " + floor + " expected " + expected + ", received " + actual);
    }
    static void RewardKinds() {
        new Probe().CheckDeliveries(2, "2/Gun");
        new Probe().CheckDeliveries(3, "2/Gun,2/PassiveItem");
        new Probe().CheckDeliveries(5, "2/Gun,2/PassiveItem,2/PassiveItem");
        var rewards = GameManager.Instance.RewardManager;
        rewards.GunsLootTable = new GenericLootTable(new Gun());
        rewards.ItemsLootTable = new GenericLootTable(new PlayerItem(), new PassiveItem());
        new Probe().CheckDeliveries(3, "2/Gun,2/PassiveItem");
        rewards.ItemsLootTable = new GenericLootTable(new PlayerItem());
        new Probe().CheckDeliveries(3, "2/Gun");
        GameManager.Instance = new GameManager();
    }
    void BeginWait(int floor) {
        hostFloorCounter = remotePlayers[1].floor = floor;
        combat = true;
        NoteMidRunJoinAdmitted(1);
        TickMidRunJoiners();
        Check(midRunCatchUpState.IsWaiting(1) && grants == 0, "entered ghost wait");
        Check(seatLife.downed && seatLife.reason == LifeReasonMidRunWait && seatLife.anchorFloor == floor, "host ghost life");
        combat = false;
    }
    void Deferred(bool recovery) {
        BeginWait(3);
        connected = recovery;
        recovering = recovery;
        TickMidRunJoiners(); TickMidRunJoiners();
        Check(releases == 1 && grants == 0 && midRunCatchUpState.IsPending(1) && !midRunCatchUpState.IsWaiting(1), "reserved or recovering");
        Check(!seatLife.downed && seatLife.reviveFloor == 3, "ghost released before catch-up");
        connected = true; recovering = false;
        remotePlayers[1].floor = 2; TickMidRunJoiners();
        remotePlayers[1].floor = 3; remotePlayers[1].hasPos = false; TickMidRunJoiners();
        Check(grants == 0 && midRunCatchUpState.IsPending(1), "floor and position readiness");
        remotePlayers[1].hasPos = true; TickMidRunJoiners(); TickMidRunJoiners();
        Check(grants == 1 && !midRunCatchUpState.IsPending(1), "once on reconnect");
        NoteMidRunJoinAdmitted(1); TickMidRunJoiners();
        Check(grants == 1, "same run rejoin");
        runId = Guid.NewGuid(); TickMidRunJoiners();
        Check(!midRunCatchUpState.HasGranted(participant, 1) && Ledger<Guid>("runId") == runId, "idle run rollover");
        NoteMidRunJoinAdmitted(1); TickMidRunJoiners();
        Check(grants == 2, "new run same participant");
        runId = Guid.NewGuid(); hostFloorCounter = 2;
        GrantMidRunFloorCatchUp(1, null, Vector2.zero); GrantMidRunFloorCatchUp(1, null, Vector2.zero);
        Check(grants == 3, "direct grant rollover and dedup");
        runId = Guid.NewGuid(); ResetMidRunJoinState();
        Check(Ledger<Guid>("runId") == runId && !midRunCatchUpState.HasGranted(participant, 1), "reset run");
    }
    // Inspect private storage only in the test, without adding test-only production accessors.
    T Ledger<T>(string name) {
        return (T)typeof(EtgMultiplayerMidRunCatchUpState).GetField(name,
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(midRunCatchUpState);
    }
    void FirstBinding() {
        runId = Guid.Empty;
        participant = Guid.Empty;
        NoteMidRunJoinAdmitted(1);
        Check(activeEffectsState.damageCreditJoinWorld == 3 && activeEffectsState.damageCreditJoinTotals[1] == 42f
            && activeEffectsState.damageCreditDirtySlots == 12, "admission credit cut");
        Check(midRunCatchUpState.IsPending(1) && Ledger<Dictionary<int, Guid>>("owners").Count == 0, "unbound admission");
        participant = Guid.NewGuid();
        runId = Guid.NewGuid();
        connected = false;
        TickMidRunJoiners();
        Check(midRunCatchUpState.IsPending(1) && Ledger<Dictionary<int, Guid>>("owners")[1] == participant, "first run keeps seat");
        connected = true;
        TickMidRunJoiners();
        Check(grants == 1, "first grant");
        GrantMidRunFloorCatchUp(2, null, Vector2.zero);
        Check(grants == 1, "same participant different seat");
        hostFloorCounter++;
        GrantMidRunFloorCatchUp(2, null, Vector2.zero);
        Check(grants == 2, "higher floor eligible");
    }
    void CrossRun() {
        BeginWait(3);
        midRunCatchUpState.Defer(2, Guid.NewGuid());
        midRunCatchUpState.RecordGrant(participant, 3);
        runId = Guid.NewGuid();
        TickMidRunJoiners();
        Check(!midRunCatchUpState.HasWork && !midRunCatchUpState.HasGranted(participant, 1)
            && Ledger<Dictionary<int, Guid>>("owners").Count == 0 && grants == 0 && releases == 0, "rollover prunes waiting and pending");
    }
    void UnlockFault(bool lockedFault, bool primaryFault, bool preserve) {
        BeginWait(3);
        midRunCatchUpState.Defer(2, Guid.NewGuid());
        midRunCatchUpState.RecordGrant(participant, 3);
        PlayerController locked = new PlayerController { fail = lockedFault };
        PlayerController primary = new PlayerController { fail = primaryFault };
        GameManager.Instance.PrimaryPlayer = primary;
        midRunHydrateLockedPlayer = locked;
        midRunHydrateInputHeld = midRunHydrateSafeRoomReleased = true;
        BeginHostDirectedWait();
        midRunHydrateLockStartedAt = 9f;
        failLog = true;
        runId = Guid.NewGuid();
        ResetMidRunJoinState(preserve);
        Check(locked.clears == 1 && primary.clears == 1, "both input unlocks attempted");
        Check(logFaults == (lockedFault ? 1 : 0) + (primaryFault ? 1 : 0), "secondary log faults exercised");
        Check(!midRunHydrateInputHeld && !midRunHydrateSafeRoomReleased && midRunHydrateLockStartedAt == 0f
            && midRunHydrateLockedPlayer == null, "input flags reset");
        Check(localMidRunGhostWaiting == preserve, "local ghost wait independent");
        Check(!midRunCatchUpState.HasWork && Ledger<Guid>("runId") == runId
            && Ledger<Dictionary<int, Guid>>("owners").Count == 0
            && !midRunCatchUpState.HasGranted(participant, 1), "unlock/log faults cannot skip reset");
        GameManager.Instance = new GameManager();
    }
    void CreditCuts() {
        var other = new Probe();
        NoteMidRunJoinAdmitted(0); NoteMidRunJoinAdmitted(MaxPeers + 1);
        Check(answerRetirements == 0 && activeEffectsState.damageCreditDirtySlots == 14, "out-of-range does not mutate credit");
        activeEffectsState.damageCreditJoinTotals[2] = 123f;
        NoteMidRunJoinAdmitted(1);
        Check(answerRetirements == 1 && preparedBeforeRetirement && activeEffectsState.damageCreditJoinTotals[2] == 0f
            && activeEffectsState.damageCreditDirtySlots == 12, "new world clears old cuts; retirement last for admitted seat");
        activeEffectsState.damageCreditLedgerTotal = 55f;
        NoteMidRunJoinAdmitted(2);
        Check(answerRetirements == 2 && preparedBeforeRetirement && activeEffectsState.damageCreditJoinTotals[1] == 42f
            && activeEffectsState.damageCreditJoinTotals[2] == 55f && activeEffectsState.damageCreditDirtySlots == 8,
            "same world preserves other cuts and pending credit");
        activeEffectsState.activeItemAnswerGeneration++;
        NoteMidRunJoinAdmitted(3);
        Check(answerRetirements == 3 && preparedBeforeRetirement && activeEffectsState.damageCreditJoinTotals[1] == 0f
            && activeEffectsState.damageCreditJoinTotals[2] == 0f && activeEffectsState.damageCreditJoinTotals[3] == 55f
            && activeEffectsState.damageCreditDirtySlots == 0, "new generation starts a new cut");
        Check(other.answerRetirements == 0 && other.activeEffectsState.damageCreditJoinWorld == -1
            && other.activeEffectsState.damageCreditJoinTotals[3] == 0f && other.activeEffectsState.damageCreditDirtySlots == 14,
            "credit cuts do not escape the plugin instance");
    }
    public static int Run() {
        RewardKinds();
        new Probe().CreditCuts();
        new Probe().FirstBinding();
        new Probe().CrossRun();
        new Probe().UnlockFault(true, false, true);
        new Probe().UnlockFault(false, true, false);
        new Probe().UnlockFault(true, true, false);
        new Probe().UnlockFault(false, false, true);
        new Probe().Deferred(false); new Probe().Deferred(true);
        Probe p = new Probe(); p.BeginWait(1); p.connected = false; p.TickMidRunJoiners();
        Check(p.releases == 1 && !p.midRunCatchUpState.HasWork && p.grants == 0, "floor one");
        p.connected = true; p.GrantMidRunFloorCatchUp(1, null, Vector2.zero);
        Check(p.grants == 0, "floor one direct");
        p = new Probe(); p.BeginWait(3); p.connected = false; p.TickMidRunJoiners();
        p.participant = Guid.Empty; p.TickMidRunJoiners();
        Check(!p.midRunCatchUpState.HasWork && p.Ledger<Dictionary<int, Guid>>("owners").Count == 0, "explicit vacancy cleanup");
        p.participant = Guid.NewGuid(); p.connected = true; p.TickMidRunJoiners();
        Check(p.grants == 0, "replacement inherits nothing");
        p.NoteMidRunJoinAdmitted(1); p.TickMidRunJoiners(); Check(p.grants == 1, "fresh admission eligible");
        p = new Probe(); p.BeginWait(3); p.recovering = true; p.TickMidRunJoiners();
        p.participant = Guid.NewGuid(); p.recovering = false; p.TickMidRunJoiners();
        Check(p.grants == 0 && !p.midRunCatchUpState.HasWork, "rebound between ticks");
        p = new Probe(); p.BeginWait(3); p.TickMidRunJoiners();
        Check(p.grants == 1 && p.releases == 1, "connected immediate release");
        p = new Probe(); p.capacity = false; p.NoteMidRunJoinAdmitted(1); p.TickMidRunJoiners();
        Check(p.grants == 0 && p.midRunCatchUpState.IsPending(1), "capacity retry");
        Check(!p.midRunCatchUpState.HasGranted(p.participant, 3), "no premature commit");
        p.capacity = true; p.TickMidRunJoiners(); p.TickMidRunJoiners(); Check(p.grants == 1, "capacity restored");
        Check(string.Join(",", p.deliveries) == "1/Gun,1/PassiveItem", "one complete package on capacity retry");
        p = new Probe(); p.BeginWait(3); p.participant = Guid.NewGuid(); p.TickMidRunJoiners();
        Check(!p.midRunCatchUpState.HasWork && p.grants == 0 && p.releases == 0, "rebind while waiting");
        p = new Probe(); p.capacity = false; p.NoteMidRunJoinAdmitted(1); p.TickMidRunJoiners();
        p.participant = Guid.NewGuid(); p.capacity = true; p.TickMidRunJoiners();
        Check(!p.midRunCatchUpState.HasWork && p.grants == 0, "rebind during capacity retry");
        return checks;
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$checks = [MidRun2311G3.Probe]::Run()
Write-Output "PASS #2311 G3 #2528 mid-run catch-up, run identity and isolated reset: $checks checks"
