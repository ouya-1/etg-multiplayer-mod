#requires -Version 7.2
# Run the host's settled replay through the wire and the client's placement code in memory.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$inputs = @(@{ Path='Boundaries.cs'; Text='namespace EtgMultiplayer { class GameObject {} struct PeerHandle {} }' })
foreach ($file in 'Gameplay/ItemsAndOther/Quest/EtgMultiplayerMinigameAuthority.cs',
    'Gameplay/ItemsAndOther/Quest/EtgMultiplayerParallelPunchoutState.cs',
    'Networking/EtgMultiplayerMinigameAuthorityWire.cs', 'Networking/EtgMultiplayerPacketSlice.cs',
    'Networking/EtgMultiplayerProtocol.cs') {
    $source = Get-TestInputPlainItem (Join-Path $root "src/$file")
    $inputs += @{ Path=$source.FullName; Text=[IO.File]::ReadAllText($source.FullName) }
}
$index = New-TestInputIndex -VirtualSource $inputs
$methods = foreach ($name in 'ReplayParallelPunchoutTo','HandleParallelPunchoutTerminal',
    'ApplyParallelPunchoutTeamOutcome','SpawnParallelPunchoutPostFightActor') {
    (Get-TestMember -Index $index -TypeName EtgMultiplayer.EtgMultiplayerPlugin -Kind Method -Name $name).Source
}
$constants = foreach ($name in 'Magic','Revision','MaxInnerPayload','DatagramBudget','EnvelopeSize') {
    (Get-TestMember -Index $index -Id "F:EtgMultiplayer.WireProtocol.$name").Source
}
$code = @(
    'using System; using System.Collections.Generic; using System.Runtime.InteropServices;'
    foreach ($file in $inputs | Where-Object { $_.Path -match '(ParallelPunchoutState|MinigameAuthorityWire|PacketSlice).cs$' }) {
        $file.Text -replace '(?m)^using [^;]+;', ''
    }
    'namespace EtgMultiplayer { static class WireProtocol {'
    $constants
    '} public class PunchoutReplayRoom {'
    $methods
    @'
    struct PeerHandle {}
    const byte ProtocolRevision = WireProtocol.Revision;
    bool IsClient, hosting, sessionStarted = true, parallelPunchoutMode = true;
    byte parallelPunchoutActiveSessionId, parallelPunchoutStartFlags;
    uint minigameSequence;
    bool parallelPunchoutHasLastTerminal, parallelPunchoutClientFinished;
    bool parallelPunchoutPostFightSpawned, parallelPunchoutSpawningOutcome;
    byte parallelPunchoutSettledSessionId;
    ParallelPunchoutState parallelPunchoutState = new ParallelPunchoutState();
    ParallelPunchoutTerminal parallelPunchoutLastTerminal;
    PunchoutReplayRoom minigameRuntime { get { return this; } }
    byte[] sent;
    void SendWorldPacket(byte[] data, PeerHandle peer) { sent = data; }
    bool TryLocalizePunchoutRewards(int[] ids) { return ids == null || ids.Length == 0; }
    void ClearParallelPunchoutLocalInstance() {}
    void SetParallelPunchoutPitfallHeld(bool held) {}
    void HideParallelWaitingHud() {}
    void ShowParallelMinigameResult(ParallelPunchoutTerminal result) {}

    enum GungeonFlags { ITEMSPECIFIC_BOXING_GLOVE, RESOURCEFUL_RAT_PUNCHOUT_BEATEN }
    class GameStatsManager {
        public static bool HasInstance = true;
        public static GameStatsManager Instance = new GameStatsManager();
        public void SetFlag(GungeonFlags flag, bool value) {}
    }
    class PickupObject { public static bool RatBeatenAtPunchout; }
    class IPlayerInteractable {}
    class GameObject {
        public GameObject gameObject { get { return this; } }
        public IPlayerInteractable interaction = new IPlayerInteractable();
        public T[] GetInterfacesInChildren<T>() { return new T[] { (T)(object)interaction }; }
    }
    class PunchoutController {
        public GameObject PlayerWonRatNPC = new GameObject(), PlayerLostNotePrefab = new GameObject();
    }
    PunchoutController sourcePrefab = new PunchoutController();
    PunchoutController PunchoutSource() { return sourcePrefab; }
    class MetalGearRatRoomController {}
    class Transform {
        public MetalGearRatRoomController controller;
        public T GetComponentInChildren<T>(bool includeInactive) where T : class { return controller as T; }
    }
    class PlayerController { public RoomHandler CurrentRoom; }
    class GameManager {
        public static bool HasInstance = true;
        public static GameManager Instance;
        public PlayerController PrimaryPlayer = new PlayerController();
        public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
        public GameManager Dungeon { get { return this; } }
        public GameManager data { get { return this; } }
        public List<RoomHandler> rooms = new List<RoomHandler>();
    }
    struct IntVector2 {
        public int x;
        public static IntVector2 One = new IntVector2 { x = 1 };
        public static IntVector2 operator +(IntVector2 a, IntVector2 b) { return new IntVector2 { x = a.x + b.x }; }
        public static IntVector2 operator -(IntVector2 a, IntVector2 b) { return new IntVector2 { x = a.x - b.x }; }
    }
    class RoomHandler {
        public Transform hierarchyParent = new Transform();
        public RoomHandler area { get { return this; } }
        public IntVector2 basePosition;
        public int searches;
        public List<GameObject> placed = new List<GameObject>();
        public List<IPlayerInteractable> registered = new List<IPlayerInteractable>();
        public IntVector2 GetCenteredVisibleClearSpot(int w, int h, out bool success, bool restrictive) {
            searches++;
            success = w == 3 && h == 3 && restrictive;
            return basePosition + new IntVector2 { x = 5 };
        }
        public void RegisterInteractable(IPlayerInteractable item) { registered.Add(item); }
    }
    static class DungeonPlaceableUtility {
        public static GameObject InstantiateDungeonPlaceable(GameObject prefab, RoomHandler room, IntVector2 spot, bool defer) {
            if (spot.x != 6 || defer) throw new Exception("Wrong local placement");
            room.placed.Add(prefab);
            return prefab;
        }
    }

    public static void Check(string outcomeName, bool away) {
        MinigameOutcome outcome = (MinigameOutcome)Enum.Parse(typeof(MinigameOutcome), outcomeName);
        GameManager gm = GameManager.Instance = new GameManager();
        RoomHandler reward = new RoomHandler { basePosition = new IntVector2 { x = 90 } };
        RoomHandler arena = new RoomHandler { basePosition = new IntVector2 { x = 20 } };
        arena.hierarchyParent.controller = new MetalGearRatRoomController();
        gm.rooms.Add(reward);
        gm.rooms.Add(arena);
        gm.PrimaryPlayer.CurrentRoom = away ? reward : arena;

        PunchoutReplayRoom host = new PunchoutReplayRoom { hosting = true };
        ParallelPunchoutState state = host.parallelPunchoutState;
        state.Begin(7, new byte[] { 0, 1 }, 2);
        state.ApplyReport(0, 7, true, false, outcome, 2, 50, 1, null);
        state.ApplyReport(1, 7, true, true, MinigameOutcome.Aborted, 0, 0, 0, null);
        host.parallelPunchoutLastTerminal = state.ComputeTerminal();
        state.MarkSettled();
        host.parallelPunchoutHasLastTerminal = true;
        PunchoutReplayRoom client = new PunchoutReplayRoom { IsClient = true };
        for (int replay = 0; replay < 2; replay++) {
            host.ReplayParallelPunchoutTo(new PeerHandle());
            if (!MinigameAuthorityWire.Valid(host.sent, ProtocolRevision)) throw new Exception("Invalid terminal");
            client.HandleParallelPunchoutTerminal(host.sent);
        }
        if (client.parallelPunchoutSettledSessionId != 7) throw new Exception("Terminal was not applied");
        if (reward.searches != 0 || reward.placed.Count != 0 || reward.registered.Count != 0)
            throw new Exception(outcomeName + " targeted reward room: lookups=" + reward.searches
                + " placed=" + reward.placed.Count + " registered=" + reward.registered.Count);
        if (outcome == MinigameOutcome.PunchoutEscape) {
            if (arena.searches + arena.placed.Count + arena.registered.Count != 0) throw new Exception("Unexpected escape actor");
            return;
        }
        GameObject expected = outcome == MinigameOutcome.PunchoutWin
            ? client.sourcePrefab.PlayerWonRatNPC : client.sourcePrefab.PlayerLostNotePrefab;
        if (arena.searches != 1 || arena.placed.Count != 1 || arena.placed[0] != expected
            || arena.registered.Count != 1 || arena.registered[0] != expected.interaction)
            throw new Exception("Expected one matching actor and interaction in the mech room");
    }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$failures = @()
foreach ($outcome in 'PunchoutWin','PunchoutLose','PunchoutEscape') {
    foreach ($away in $false,$true) {
        try { [EtgMultiplayer.PunchoutReplayRoom]::Check($outcome, $away) }
        catch { $failures += "$outcome away=$away $($_.Exception.GetBaseException().Message)" }
    }
}
if ($failures.Count) { throw ($failures -join [Environment]::NewLine) }
Write-Host 'PASS Punchout terminal replay: 6 same-room/cross-room cases with duplicate delivery.'
