# Offline C# 5 receiver/consumer regression. Run in a fresh pwsh 7 process for
# GC.GetAllocatedBytesForCurrentThread (test runtime only; no Unity references).
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$rooms = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerRooms.cs'))
$doors = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerRoomAdmission.cs'))
$music = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerRoomMusic.cs'))
$ledger = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerNetworkRoomApplyLedgerCore.cs'))
$doorCore = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerClientRoomEntryDoorStateCore.cs'))
$seal = [IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerModSessionFloorBridge.cs'))
function StateOwner([string]$text,[string]$name,[int]$indent) {
    $pad = ' ' * $indent
    $nodes = [regex]::Matches($text,'(?ms)^'+$pad+'(?:internal|private) sealed class '+$name+'\s*\{.*?^'+$pad+'\}\r?$')
    if ($nodes.Count -ne 1) { throw "Missing/ambiguous room state owner $name" }
    $nodes[0].Value
}

function Section([string]$source, [string]$from, [string]$to) {
    $i = $source.IndexOf($from, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing source: $from" }
    $j = $source.IndexOf($to, $i, [StringComparison]::Ordinal)
    if ($j -le $i) { throw "Missing end: $to" }
    $source.Substring($i, $j - $i)
}
function Member([string]$source, [string]$from) {
    $end = [char]10 + '        }'
    (Section $source $from $end) + $end
}
function Field([string]$source, [string]$from) {
    (Section $source $from ';') + ';'
}

$cs = @(
    'using System; using System.Collections.Generic; public sealed class RoomSnapshotProbe {'
    (Field $rooms 'private const int RoomRecordSize')
    (Field $rooms 'private const byte TimedWavePending')
    (Field $rooms 'private readonly Dictionary<int, NetworkRoom> networkRooms')
    (Section $rooms 'private readonly List<Dictionary<int, int>> roomPageOffsets' 'private sealed class ClientRoomClearWitness')
    (Member $rooms 'private sealed class ClientRoomClearWitness')
    (Member $rooms 'internal sealed class NetworkRoom')
    (Field $rooms 'private readonly Dictionary<int, ClientRoomClearWitness> clientRoomClearWitnesses')
    (Field $rooms 'private readonly NetworkRoomApplyLedgerCore networkRoomLedger')
    (StateOwner $ledger NetworkRoomApplyLedgerCore 4)
    (StateOwner $doorCore ClientRoomEntryDoorStateCore 4)
    (StateOwner $seal CurrentRoomSealSnapshotCore 8)
    (Field $seal 'private readonly CurrentRoomSealSnapshotCore currentRoomSealSnapshot')
    (Member $rooms 'private static int NetworkRoomKey(')
    (Member $rooms 'private void HandleRoomState(')
    (Member $rooms 'private ClientRoomClearWitness GetClientRoomClearWitness(')
    (Member $rooms 'private static bool RoomCombatPending(')
    (Member $rooms 'private bool ConsumeClientRoomClear(')
    (Field $doors 'private readonly ClientRoomEntryDoorStateCore clientRoomEntryDoors')
    (Member $doors 'private void SealClientEnteredRoom(')
    (Section $music 'private bool clientRoomMusicHooksReady;' 'private void InstallRoomMusicHooks(')
    (Member $music 'private bool TryGetClientMusicState(')
    (Member $music 'private void TickClientRoomMusic(')
    (Member $music 'private void ClearClientRoomMusic(')
    'void ResetReceiver() {'
    (Section $rooms 'ClearClientRoomMusic();' 'roomStateSendBuffers.Clear();')
    '}'
    @'
    // Simulate the game boundary only. The host callback records every map
    // write without allocating; Unity reveal/teleporter work is not measured.
    internal struct IntVector2 {
        public int x, y;
        public IntVector2(int x, int y) { this.x = x; this.y = y; }
    }
    internal class Area { public IntVector2 basePosition; }
    internal class RoomHandler {
        public Area area = new Area();
        public byte flags;
        public bool IsSealed;
        public int seals, opens;
        public void SealRoom() { IsSealed = true; seals++; }
        public void UnsealRoom() { IsSealed = false; opens++; }
        public string GetRoomName() { return "room"; }
    }
    class DungeonFloorMusicController {
        public int entries, clears;
        public void NotifyEnteredNewRoom(RoomHandler room) { entries++; }
        public void NotifyCurrentRoomEnemiesCleared() { clears++; }
    }
    class Minimap { public static Minimap Instance = new Minimap(); }
    const byte mySlot = 1;
    class PlayerController { public RoomHandler CurrentRoom; public float RealtimeEnteredCurrentRoom = 1f; }
    class Data { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    class Dungeon { public Data data = new Data(); }
    class GameManager {
        public static GameManager Instance;
        public Dungeon Dungeon = new Dungeon();
        public PlayerController PrimaryPlayer = new PlayerController();
        public DungeonFloorMusicController DungeonMusicController = new DungeonFloorMusicController();
    }
    static class RoomEntrySealRules {
        public static bool WillSealOnEntry(RoomHandler room, bool live, bool onEntry) { return live; }
    }
    bool IsClient, sessionStarted = true;
    static class Time { internal const float unscaledTime = 1f; }
    // Inspect private retained snapshots outside the allocation loop; don't mirror product state.
    static readonly System.Reflection.FieldInfo doorBaseline = typeof(ClientRoomEntryDoorStateCore).GetField(
        "lastClientDoorState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    static readonly System.Reflection.FieldInfo nativeSeal = typeof(CurrentRoomSealSnapshotCore).GetField(
        "currentRoomSealed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    NetworkRoom LastDoorState() { return (NetworkRoom)doorBaseline.GetValue(clientRoomEntryDoors); }
    bool CurrentRoomSealed() { return (bool)nativeSeal.GetValue(currentRoomSealSnapshot); }
    bool CanCreateEnemyDummies() { return true; }
    bool IsLivingLocalRoomOccupant(PlayerController player) { return player != null; }
    bool BossAssemblyHolding(RoomHandler room) { return false; }
    RoomHandler SampleRoomFootprint(PlayerController p) { return p.CurrentRoom; }
    RoomHandler ResolveFootprintRoom(RoomHandler value, RoomHandler previous) { return value; }
    void LogBoth(string text) {}
    int mapWrites;
    Action onMap;
    void ReconcileRoomMapTeleport(RoomHandler room, byte flags) {
        room.flags = flags;
        mapWrites++;
        if (onMap != null) onMap();
    }

    static int checks;
    static void Check(bool ok, string label) {
        if (!ok) throw new Exception("WF-2: " + label);
        checks++;
    }
    static IntVector2 Origin(int id) { return new IntVector2(300 + id, 700 + id); }
    static int Key(int id) { return NetworkRoomKey(Origin(id)); }
    static void Record(byte[] p, int index, int id, byte flags, byte revision, ushort enemies) {
        int at = 12 + index * RoomRecordSize;
        IntVector2 o = Origin(id);
        BitConverter.GetBytes((short)o.x).CopyTo(p, at);
        BitConverter.GetBytes((short)o.y).CopyTo(p, at + 2);
        p[at + 4] = flags;
        p[at + 5] = revision;
        BitConverter.GetBytes(enemies).CopyTo(p, at + 6);
    }
    static byte[] Page(uint seq, int start, int count, byte flags = 0, byte revision = 0, ushort enemies = 0, byte stamp = 0) {
        byte[] p = new byte[12 + count * RoomRecordSize];
        p[6] = (byte)count;
        BitConverter.GetBytes(seq).CopyTo(p, 8);
        for (int i = 0; i < count; i++) Record(p, i, start + i, flags, revision, enemies);
        if (count != 0) p[20] = stamp;
        return p;
    }
    readonly GameManager gm = new GameManager();
    readonly List<RoomHandler> floor;
    RoomSnapshotProbe(bool client) {
        GameManager.Instance = gm;
        IsClient = client;
        clientRoomMusicHooksReady = true;
        floor = gm.Dungeon.data.rooms;
        for (int i = 0; i < 129; i++) {
            RoomHandler r = new RoomHandler();
            r.area.basePosition = Origin(i);
            floor.Add(r);
        }
        gm.PrimaryPlayer.CurrentRoom = floor[0];
    }
    void CheckEmpty() {
        Check(roomPageDepth == 0, "receive depth leaked");
        foreach (Dictionary<int, int> offsets in roomPageOffsets)
            Check(offsets.Count == 0, "record offsets leaked");
    }
    void Pages() {
        HandleRoomState(Page(10, 0, 128, 63, 255, 65535));
        HandleRoomState(Page(10, 128, 1, 2));
        Check(networkRooms.Count == 129 && networkRoomLedger.LatestClientSequence == 10, "128 + 1 same sequence");
        for (int i = 0; i < 129; i++) {
            NetworkRoom s = networkRooms[Key(i)];
            Check(s.sequence == 10 && s.origin.x == Origin(i).x && s.origin.y == Origin(i).y
                && (i == 128 ? s.flags == 2 && s.enemies == 0
                             : s.flags == 63 && s.remoteDoorRevision == 255 && s.enemies == 65535), "record " + i);
        }
        Check(clientRoomClearWitnesses.Count == 128, "only live rooms witnessed");
        CheckEmpty();
    }
    void Duplicate() {
        byte[] p = Page(10, 0, 3, 1, 7, 5);
        Record(p, 2, 0, 32, 8, 0);
        HandleRoomState(p);
        if (IsClient) {
            NetworkRoom last = networkRooms[Key(0)];
            Check(networkRooms.Count == 2 && last.flags == 32 && last.remoteDoorRevision == 8
                && last.enemies == 0 && networkRooms[Key(1)].enemies == 5, "last wins, neighbor intact");
            Check(!clientRoomClearWitnesses.ContainsKey(Key(0)), "superseded record armed clear");
        } else {
            Check(mapWrites == 2 && floor[0].flags == 32 && floor[1].flags == 1, "one host write per key");
        }
        CheckEmpty();
    }
    void Invalid() {
        if (IsClient) HandleRoomState(Page(7, 0, 1));
        NetworkRoom original = IsClient ? networkRooms[Key(0)] : null;
        byte[] cut = Page(8, 0, 3, 1, 1, 1);
        Array.Resize(ref cut, cut.Length - 1);
        byte[] extra = Page(8, 0, 3, 1, 1, 1);
        Array.Resize(ref extra, extra.Length + 1);
        byte[] badX = Page(8, 0, 3, 1, 1, 1), badY = (byte[])badX.Clone(), badFlags = (byte[])badX.Clone();
        badX[12 + RoomRecordSize * 2 + 1] = 128;
        badY[12 + RoomRecordSize * 2 + 3] = 128;
        badFlags[12 + RoomRecordSize * 2 + 4] = 128;
        byte[] masked = Page(8, 0, 3);
        Record(masked, 1, 0, 128, 1, 1); // Invalid even if a later duplicate is valid.
        Record(masked, 2, 0, 0, 0, 0);
        foreach (byte[] p in new byte[][] { null, new byte[11], cut, extra, badX, badY, badFlags, masked,
                Page(8, 0, 129), Page(0, 0, 2, 1, 1, 1) }) {
            HandleRoomState(p);
            Check(mapWrites == 0 && clientRoomClearWitnesses.Count == 0, "invalid partial side effect");
            Check(networkRooms.Count == (IsClient ? 1 : 0) && networkRoomLedger.LatestClientSequence == (IsClient ? 7u : 0u),
                "invalid partial commit");
            if (IsClient) Check(ReferenceEquals(original, networkRooms[Key(0)]) && original.sequence == 7
                && original.enemies == 0 && original.flags == 0, "invalid mutation");
            CheckEmpty();
        }
    }
    void Sequence() {
        HandleRoomState(Page(uint.MaxValue, 0, 1, 2));
        NetworkRoom prior = networkRooms[Key(0)];
        HandleRoomState(Page(0, 0, 1, 32));
        Check(ReferenceEquals(prior, networkRooms[Key(0)]), "zero reserved");
        HandleRoomState(Page(1, 0, 1, 32));
        NetworkRoom wrapped = networkRooms[Key(0)];
        Check(!ReferenceEquals(prior, wrapped) && prior.flags == 2 && wrapped.flags == 32
            && networkRoomLedger.LatestClientSequence == 1 && wrapped.sequence == 1, "fresh after wrap");
        foreach (uint seq in new uint[] { 1, uint.MaxValue, 0x80000001u }) {
            HandleRoomState(Page(seq, 0, 1, 1, 1, 3));
            Check(ReferenceEquals(wrapped, networkRooms[Key(0)]) && wrapped.enemies == 0
                && wrapped.flags == 32 && networkRoomLedger.LatestClientSequence == 1 && clientRoomClearWitnesses.Count == 0,
                "equal, wrapped stale or half-range");
        }
        HandleRoomState(Page(uint.MaxValue, 0, 2, 2));
        Check(networkRooms[Key(1)].sequence == uint.MaxValue && ReferenceEquals(wrapped, networkRooms[Key(0)])
            && networkRoomLedger.LatestClientSequence == 1, "freshness is per key, not global");
        CheckEmpty();
    }

    bool Observe() {
        NetworkRoom state = networkRooms[Key(0)];
        SealClientEnteredRoom(floor[0], state);
        TickClientRoomMusic(floor[0], state);
        return ConsumeClientRoomClear(Key(0), state);
    }
    void Edges() {
        RoomHandler room = floor[0]; clientRoomEntryDoors.BeginEntry(room);
        DungeonFloorMusicController music = gm.DungeonMusicController;
        HandleRoomState(Page(1, 0, 1, 1, 1, 2));
        Check(!Observe() && room.seals == 1 && CurrentRoomSealed() && music.entries == 1, "initial battle");
        NetworkRoom first = LastDoorState();
        room.IsSealed = false;
        HandleRoomState(Page(1, 0, 1));
        Check(!Observe() && ReferenceEquals(first, networkRooms[Key(0)]) && room.seals == 1
            && music.clears == 0, "same snapshot is not a door edge");
        HandleRoomState(Page(2, 0, 1, 1, 1, 2));
        Check(!Observe() && room.seals == 2 && !ReferenceEquals(first, LastDoorState())
            && first.sequence == 1 && music.entries == 1, "fresh repair, not repeated battle");
        HandleRoomState(Page(3, 0, 1, 1, stamp:18));
        Check(!Observe() && room.opens == 0 && music.clears == 0, "sealed zero is not clear");
        NetworkRoom sealedEmpty = LastDoorState();
        HandleRoomState(Page(4, 0, 1, stamp:18));
        Check(sealedEmpty.flags == 1 && sealedEmpty.sequence == 3, "previous door baseline untouched");
        Check(Observe() && !Observe() && room.opens == 1 && !CurrentRoomSealed()
            && music.clears == 1, "unseal and clear exactly once");
        TickClientRoomMusic(room, first);
        Check(music.entries == 1, "superseded battle reference rejected");
        HandleRoomState(Page(5, 0, 1, 0, 1, 3));
        Check(!Observe() && room.seals == 3 && music.entries == 2, "late wave rearms");
        HandleRoomState(Page(6, 0, 1, 0, 2, 3));
        Check(!Observe() && room.opens == 2 && music.clears == 1, "mirrored release still live");
        HandleRoomState(Page(7, 0, 1, 0, 2, stamp:34));
        Check(Observe() && !Observe() && music.clears == 2 && networkRoomLedger.ClientClearCycle == 2, "second clear");
        HandleRoomState(Page(8, 0, 1, 0, 3, 2));
        Check(!Observe(), "remote-only encounter");
        HandleRoomState(Page(9, 0, 1, 0, 3, stamp:50));
        Check(!Observe() && room.IsSealed, "empty gap behind a logical door");
        HandleRoomState(Page(10, 0, 1, 64, 4, stamp:50));
        NetworkRoom pending = networkRooms[Key(0)];
        Check(pending.sequence == 10 && pending.flags == 64 && pending.remoteDoorRevision == 4,
            "accepted timed wave snapshot, not the stale sealed room");
        Check(!Observe(), "timed wave still pending after door release");
        HandleRoomState(Page(11, 0, 1, 0, 4, 1));
        Check(!Observe(), "reinforcement arrived");
        HandleRoomState(Page(12, 0, 1, 0, 4, stamp:50));
        Check(Observe() && !Observe() && networkRoomLedger.ClientClearCycle == 3, "one callback after last wave");
        ResetReceiver();
        Check(LastDoorState() == null && clientMusicRoom == null && networkRooms.Count == 0, "reset baseline");
        CheckEmpty();
    }
    void Reentry() {
        byte[] outer = Page(1, 0, 2, 2), nested = Page(2, 2, 2, 32);
        onMap = delegate { onMap = null; HandleRoomState(nested); };
        HandleRoomState(outer);
        Check(mapWrites == 4 && floor[1].flags == 2 && floor[3].flags == 32, "nested host page isolated");
        CheckEmpty();
        onMap = delegate { onMap = ResetReceiver; HandleRoomState(nested); };
        HandleRoomState(outer);
        Check(mapWrites == 6, "reset invalidates both active tables");
        CheckEmpty();
        onMap = delegate { throw new InvalidOperationException("map callback"); };
        bool threw = false;
        try { HandleRoomState(outer); } catch (InvalidOperationException) { threw = true; }
        Check(threw, "throwing callback reached");
        CheckEmpty();
        onMap = null;
        HandleRoomState(outer);
        Check(mapWrites == 9, "reuse after callback failure");
        CheckEmpty();
    }

    const int Batches = 1024;
    long Measure() {
        byte[] full = Page(10, 0, 128, 2, 1, 1), tail = Page(10, 128, 1, 32);
        if (IsClient) {
            HandleRoomState(Page(10, 0, 128));
            HandleRoomState(Page(11, 128, 1));
        }
        for (int i = 0; i < 64; i++) { HandleRoomState(full); HandleRoomState(tail); }
        mapWrites = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Batches; i++) { HandleRoomState(full); HandleRoomState(tail); }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        CheckEmpty();
        if (IsClient) Check(clientRoomClearWitnesses.Count == 0 && networkRooms.Count == 129, "stale/equal skipped");
        else Check(mapWrites == Batches * 129 && networkRooms.Count == 0 && clientRoomClearWitnesses.Count == 0,
            "every host record reconciled, no client state");
        Check(bytes == 0, (IsClient ? "stale/equal client" : "host") + " allocated " + bytes + " B");
        return bytes;
    }
    public static string Run() {
        checks = 0;
        new RoomSnapshotProbe(true).Pages();
        foreach (bool client in new bool[] { true, false }) {
            new RoomSnapshotProbe(client).Duplicate();
            new RoomSnapshotProbe(client).Invalid();
        }
        new RoomSnapshotProbe(true).Sequence();
        new RoomSnapshotProbe(true).Edges();
        new RoomSnapshotProbe(false).Reentry();
        long host = new RoomSnapshotProbe(false).Measure();
        long stale = new RoomSnapshotProbe(true).Measure();
        return "PASS WF-2: " + checks + " checks (C# 5); " + Batches
            + " warmed 128+1 batches each: host " + host + " B, stale/equal client " + stale + " B";
    }
}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5'
Write-Host ([RoomSnapshotProbe]::Run())
