function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$src = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Split-Path -Parent $PSScriptRoot) 'EtgMultiplayerMidRunJoin.cs')).Replace("`r`n", "`n")
function Extract([string]$pattern) {
    $hits = [regex]::Matches($src, $pattern, 'Multiline, Singleline')
    if ($hits.Count -ne 1) { throw "Expected one source match: $pattern" }
    $hits[0].Value
}
function Method([string]$name) {
    Extract ('^        private void ' + $name + '\([^\n]*\)\n        \{.*?^        \}')
}
$rules = Extract '^    public struct MidRunCatchUpPackage\b.*?(?=^    public partial class EtgMultiplayerPlugin)'
$fields = Extract '^        private readonly HashSet<int> midRunGhostWaitSlots\b.*?^        private Guid midRunCatchUpRunId;'
$methods = @('EnsureMidRunCatchUpRun','ClearMidRunJoinSlot','PruneVacatedMidRunJoinSlots','NoteMidRunJoinAdmitted','TickMidRunJoiners') | ForEach-Object { Method $_ }
$reset = Extract '^            midRunGhostWaitSlots\.Clear\(\);.*?^        \}'
# Execute the production grant path through its ledger commit; replace Unity pickup creation with a counter.
$grant = Extract '^        private void GrantMidRunFloorCatchUp\(.*?^            midRunCatchUpGrantedFloorByParticipant\[winner\] = floorNumber;'
$code = @"
using System;
using System.Collections.Generic;
namespace MidRun2311G3 {
$rules
public class Probe {
$fields
$($methods -join "`n")
    private void ResetMidRunJoinState() {
$reset
$grant
        grants++;
    }
    const int MaxPeers = 4;
    Guid runId = Guid.NewGuid(), participant = Guid.NewGuid();
    int hostFloorCounter = 3, grants, releases, lastPublishedInRunPeerCount = -1;
    bool lastPublishedMidRunJoinAllowed, IsClient, settlementPending, settlementFinalized, SteamHasLobby;
    bool hosting = true, sessionStarted = true, connected = true, recovering, combat, capacity = true;
    class Peer { public int floor = 3; public bool hasPos = true; }
    class RoomHandler {
        public enum ActiveEnemyType { RoomClear }
        public bool IsSealed = false;
        public bool HasActiveEnemies(ActiveEnemyType t) { return false; }
    }
    class Vector2 {
        public static readonly Vector2 zero = new Vector2();
        public RoomHandler GetAbsoluteRoom() { return null; }
    }
    class CoopLife { public Vector2 anchor = Vector2.zero; public int anchorFloor = 3; }
    class PlayerController { public RoomHandler CurrentRoom = new RoomHandler(); public Vector2 CenterPosition = Vector2.zero; }
    class RewardManager {}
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
    void RetireActiveItemAnswersForRebind(int slot, Guid id) {}
    void LogBoth(string text) {}
    bool HasHostPickupCapacity(int total) { return capacity; }
    bool AnyTeamCombatOrBossRoomActive(PlayerController player, out RoomHandler room) { room = player.CurrentRoom; return combat; }
    void EnterMidRunGhostWait(int slot, RoomHandler room, PlayerController player) { midRunGhostWaitSlots.Add(slot); }
    CoopLife GetCoopLife(int slot) { return new CoopLife(); }
    void ReleaseMidRunGhostWait(int slot, int floor) { releases++; }
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    void BeginWait(int floor) {
        hostFloorCounter = remotePlayers[1].floor = floor;
        combat = true;
        NoteMidRunJoinAdmitted(1);
        TickMidRunJoiners();
        Check(midRunGhostWaitSlots.Contains(1) && grants == 0, "entered ghost wait");
        combat = false;
    }
    void Deferred(bool recovery) {
        BeginWait(3);
        connected = recovery;
        recovering = recovery;
        TickMidRunJoiners(); TickMidRunJoiners();
        Check(releases == 1 && grants == 0 && midRunCatchUpPendingSlots.Contains(1) && !midRunGhostWaitSlots.Contains(1), "reserved or recovering");
        connected = true; recovering = false;
        remotePlayers[1].floor = 2; TickMidRunJoiners();
        remotePlayers[1].floor = 3; remotePlayers[1].hasPos = false; TickMidRunJoiners();
        Check(grants == 0 && midRunCatchUpPendingSlots.Contains(1), "floor and position readiness");
        remotePlayers[1].hasPos = true; TickMidRunJoiners(); TickMidRunJoiners();
        Check(grants == 1 && !midRunCatchUpPendingSlots.Contains(1), "once on reconnect");
        NoteMidRunJoinAdmitted(1); TickMidRunJoiners();
        Check(grants == 1, "same run rejoin");
        runId = Guid.NewGuid(); TickMidRunJoiners();
        Check(midRunCatchUpGrantedFloorByParticipant.Count == 0 && midRunCatchUpRunId == runId, "idle run rollover");
        NoteMidRunJoinAdmitted(1); TickMidRunJoiners();
        Check(grants == 2, "new run same participant");
        runId = Guid.NewGuid(); hostFloorCounter = 2;
        GrantMidRunFloorCatchUp(1, null, Vector2.zero); GrantMidRunFloorCatchUp(1, null, Vector2.zero);
        Check(grants == 3, "direct grant rollover and dedup");
        runId = Guid.NewGuid(); ResetMidRunJoinState();
        Check(midRunCatchUpRunId == runId && midRunCatchUpGrantedFloorByParticipant.Count == 0, "reset run");
    }
    public static void Run() {
        new Probe().Deferred(false); new Probe().Deferred(true);
        Probe p = new Probe(); p.BeginWait(1); p.connected = false; p.TickMidRunJoiners();
        Check(p.releases == 1 && p.midRunCatchUpPendingSlots.Count == 0 && p.grants == 0, "floor one");
        p.connected = true; p.GrantMidRunFloorCatchUp(1, null, Vector2.zero);
        Check(p.grants == 0, "floor one direct");
        p = new Probe(); p.BeginWait(3); p.connected = false; p.TickMidRunJoiners();
        p.participant = Guid.Empty; p.TickMidRunJoiners();
        Check(p.midRunCatchUpPendingSlots.Count == 0 && p.midRunCatchUpOwnerBySlot.Count == 0, "explicit vacancy cleanup");
        p.participant = Guid.NewGuid(); p.connected = true; p.TickMidRunJoiners();
        Check(p.grants == 0, "replacement inherits nothing");
        p.NoteMidRunJoinAdmitted(1); p.TickMidRunJoiners(); Check(p.grants == 1, "fresh admission eligible");
        p = new Probe(); p.BeginWait(3); p.recovering = true; p.TickMidRunJoiners();
        p.participant = Guid.NewGuid(); p.recovering = false; p.TickMidRunJoiners();
        Check(p.grants == 0 && p.midRunCatchUpPendingSlots.Count == 0, "rebound between ticks");
        p = new Probe(); p.BeginWait(3); p.TickMidRunJoiners();
        Check(p.grants == 1 && p.releases == 1, "connected immediate release");
        p = new Probe(); p.capacity = false; p.NoteMidRunJoinAdmitted(1); p.TickMidRunJoiners();
        Check(p.grants == 0 && p.midRunCatchUpPendingSlots.Contains(1), "capacity retry");
        p.capacity = true; p.TickMidRunJoiners(); Check(p.grants == 1, "capacity restored");
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[MidRun2311G3.Probe]::Run()
Write-Output 'PASS #2311 G3 mid-run catch-up and run-scoped deduplication'
