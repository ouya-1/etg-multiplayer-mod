// Compiled with the production generation, chest interaction and shared ledger members.
namespace EtgMultiplayerMod { static class SharedKeyPolicy { public const int InitialTeamKeys = 1; } }
public struct Vector2
{
    public float x, y;
    public float sqrMagnitude { get { return x * x + y * y; } }
    public RoomHandler GetAbsoluteRoom() { return RoomHandler.current; }
    public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2 { x = a.x - b.x, y = a.y - b.y }; }
}
public class PlayerConsumables { public int KeyBullets, ResourcefulRatKeys; public bool InfiniteKeys; }
public class PlayerController { public PlayerConsumables carriedConsumables = new PlayerConsumables(); }
class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public PlayerController PrimaryPlayer = new PlayerController();
}
static class StaticReferenceManager { public static List<Chest> AllChests = new List<Chest>(); }
static class Time { public static float unscaledTime = 1; }
static class ProjectileWire
{
    public static void WriteUInt32(byte[] packet, int at, uint value) { BitConverter.GetBytes(value).CopyTo(packet, at); }
    public static void WriteSingle(byte[] packet, int at, float value) { BitConverter.GetBytes(value).CopyTo(packet, at); }
}
public partial class Chest
{
    public bool TemporarilyUnopenable, pickedUp, IsOpen, IsBroken;
    public int opens;
    public int GetInstanceID() { return GetHashCode(); }
    public void Unlock() { IsLocked = false; }
    public void Open(PlayerController player) { opens++; IsOpen = true; }
}
public partial class EtgMultiplayerPlugin
{
    private const byte EnvironmentMinor = 1, EnvironmentMajor = 2, EnvironmentObject = 3, EnvironmentChest = 5;
    private const byte EnvironmentAckApplied = 1, EnvironmentAckTerminal = 2, EnvironmentAckUnknown = 3, EnvironmentAckBusy = 4;
    private const byte EnvironmentOpened = 1, EnvironmentDamaged = 2, ProtocolRevision = 255, MsgEnvironmentState = 125;
    private const int EnvironmentPacketSize = 40, PendingEnvironmentSendsCapacity = 20;
    private const uint Magic = 1;
    private byte mySlot = 1;
    private struct PeerHandle { public uint originBinding; }
    private class EnvironmentState
    {
        public int id;
        public byte kind, lastStatus;
        public uint revision;
        public Vector2 position;
        public Chest bossRewardChestInstance = null;
    }
    private class Scene
    {
        public bool replayingEnvironment = false;
        public List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        public Dictionary<uint, ChestKeyEscrow> chestKeyEscrows = new Dictionary<uint, ChestKeyEscrow>();
        public Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        public HashSet<int> hostOpeningChestInstances = new HashSet<int>();
        public Dictionary<int, int> chestIdAliases = new Dictionary<int, int>();
        public Scene replayQueue { get { return this; } }
        public void RecordPacedSend() { }
    }
    private Scene environmentState = new Scene();
    private Dictionary<PeerHandle, PeerHandle> peers = new Dictionary<PeerHandle, PeerHandle>();
    private Dictionary<Chest, RemoteChestAcquisition> remoteChestAcquisitions = new Dictionary<Chest, RemoteChestAcquisition>();
    private bool SharedKeysActive = true, ChestRequestConnectionReady = true;
    private uint sequence;
    private uint ResolveEnvironmentTransaction() { return ++sequence; }
    private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    private static int EnvironmentId(byte kind, Chest chest) { return ComputeEnvironmentId(kind, chest.transform.position); }
    private static object NpcPersonalSource(Chest chest) { return null; }
    private bool IsChestCarrySourceTerminal(int id) { return false; }
    private static bool DrillChestInteractPrefix(Chest chest) { return true; }
    private bool IsDrillInProgress(Chest chest) { return false; }
    private static class CompatCustomChestAdapters { public static bool AllowsClientOpen(Chest c, PlayerController p) { return true; } }
    private Chest FindTruthChest(int id) { return null; }
    private enum ChestEnd { Live }
    private ChestEnd ChestLedgerEnd(int id, byte kind) { return ChestEnd.Live; }
    private Chest FindChestCarrySource(int id, Vector2 position) { return null; }
    private static void PrepareRatChestBeforeClientOpen(Chest chest) { }
    private void SendChestAcquisition(RemoteChestAcquisition action) { throw new Exception("Unexpected acquisition"); }
    private void LogChestDiagThrottled(string key, string message) { }
    private void LogBoth(string message) { }
    private Vector2 playerAt;
    private bool TryCoopPosition(int slot, out Vector2 position) { position = playerAt; return true; }
    private SharedKeyLedger ledger = new SharedKeyLedger();
    private Guid participant = Guid.NewGuid();
    private int attempts;
    private bool ReserveSharedKeys(int slot, long target, int cost, SharedKeyCategory category,
        bool allowInfinite, out SharedKeyTxOutcome reservation)
    {
        return ledger.TryReserveSpend(participant, ++attempts, target, cost, false, category, out reservation);
    }
    private void SettleSharedKeys(SharedKeyTxOutcome held, bool success)
    {
        if (held.Token != 0) ledger.CommitReservation(held.PlayerId, held.TxId, held.Token, success);
    }
    private static void TestInteractions(RoomHandler room)
    {
        RoomHandler.current = room;
        var client = new EtgMultiplayerPlugin { IsClient = true };
        var host = new EtgMultiplayerPlugin();
        var peer = new PeerHandle { originBinding = 1 };
        host.peers.Add(peer, peer);
        host.ledger.ResetForNewRun(Guid.NewGuid(), 1);
        var player = new PlayerController();
        var chest = new Chest { IsLocked = true };
        chest.transform.position = new Vector3 { x = 97, y = 38 };
        chest.LockAnimator.enabled = true;
        var neighbor = new Chest();
        neighbor.transform.position = new Vector3 { x = 98, y = 38 };
        StaticReferenceManager.AllChests.Add(neighbor);
        StaticReferenceManager.AllChests.Add(chest);
        host.playerAt = chest.transform.position;
        int id = EnvironmentId(EnvironmentChest, chest), resolved;
        ChestRejectReason reason;
        SharedKeyTxOutcome hold;
        Instance = client;
        if (!ChestKeyInteractPrefix(chest, player, out hold) || client.environmentState.pendingEnvironmentSends.Count != 0)
            throw new Exception("No key must keep native feedback");
        player.carriedConsumables.KeyBullets = 1;
        var phantom = new Chest { IsLocked = true, transform = chest.transform };
        if (ChestKeyInteractPrefix(phantom, player, out hold) || client.environmentState.pendingEnvironmentSends[0][6] != 0)
            throw new Exception("Phantom lock sent payment");
        if (ChestKeyInteractPrefix(chest, player, out hold) || client.environmentState.pendingEnvironmentSends[1][6] != 1
            || player.carriedConsumables.KeyBullets != 1) throw new Exception("Visible lock intent or premature charge");
        byte[] request = client.environmentState.pendingEnvironmentSends[1];
        if (BitConverter.ToInt32(request, 8) != id) throw new Exception("Chest id changed on wire");
        if (!ChestKeyInteractPrefix(neighbor, player, out hold)) throw new Exception("Unlocked chest must reach Open");
        Instance = host;
        foreach (uint tx in new uint[] { 281, 282, 283, 284, 286, 289, 293 })
            if (host.OpenChestForClient(id, host.playerAt, false, 1, tx, peer, out resolved, out reason) != EnvironmentAckTerminal
                || resolved != id || reason != ChestRejectReason.KeyRequired || host.attempts != 0 || !chest.IsLocked)
                throw new Exception("Unpaid request reached shared reservation");
        if (host.OpenChestForClient(id, host.playerAt, request[6] != 0, request[5], BitConverter.ToUInt32(request, 12),
            peer, out resolved, out reason) != EnvironmentAckApplied
            || chest.opens != 1 || chest.IsLocked || neighbor.opens != 0 || host.ledger.SharedKeyCount != 0
            || host.ledger.TotalReserved != 0) throw new Exception("Shared debit or wrong neighbor");
        host.OpenChestForClient(id, host.playerAt, true, 1, 295, peer, out resolved, out reason);
        if (reason != ChestRejectReason.Terminal || host.attempts != 1 || chest.opens != 1) throw new Exception("Repeated debit");
        int other = EnvironmentId(EnvironmentChest, neighbor);
        neighbor.IsLocked = neighbor.LockAnimator.enabled = true;
        host.OpenChestForClient(other, host.playerAt, true, 1, 296, peer, out resolved, out reason);
        if (reason != ChestRejectReason.KeyRequired || !neighbor.IsLocked || neighbor.opens != 0) throw new Exception("Empty ledger");
        neighbor.IsBroken = true;
        host.OpenChestForClient(other, host.playerAt, true, 1, 297, peer, out resolved, out reason);
        if (reason != ChestRejectReason.Terminal || host.attempts != 2) throw new Exception("Broken chest charged");
        neighbor.IsBroken = neighbor.IsLocked = neighbor.LockAnimator.enabled = false;
        if (host.OpenChestForClient(other, host.playerAt, false, 1, 298, peer, out resolved, out reason) != EnvironmentAckApplied
            || neighbor.opens != 1 || host.attempts != 2) throw new Exception("Unlocked chest charged");
    }
}
