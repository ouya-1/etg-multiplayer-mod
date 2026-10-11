using System;
using System.Collections.Generic;

// Native arrival occurs after the boarding call. Movement remains possible only
// when the actual product input override has been released.
public struct Vector2
{
    public float x, y;
    public Vector2(float a, float b) { x = a; y = b; }
    public static Vector2 zero { get { return new Vector2(); } }
    public float sqrMagnitude { get { return x * x + y * y; } }
    public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    public IntVector2 ToIntVector2(VectorConversions ignored) { return new IntVector2(); }
}
public struct IntVector2 { }
public enum VectorConversions { Floor }
public enum CellType { FLOOR, PIT }
public sealed class Cell { public CellType type = CellType.FLOOR; }
public sealed class RoomHandler { }
public sealed class DungeonData
{
    public bool valid = true;
    public RoomHandler room;
    public readonly Cell cell = new Cell();
    public bool CheckInBoundsAndValid(IntVector2 ignored) { return valid; }
    public Cell this[IntVector2 ignored] { get { return cell; } }
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 ignored) { return room; }
}
public sealed class Dungeon { public readonly DungeonData data = new DungeonData(); }
public sealed class Transform { public Vector2 position; }
public sealed class Body { public Vector2 Velocity; }
public sealed class PlayerController
{
    public RoomHandler CurrentRoom;
    public readonly Transform transform = new Transform();
    public readonly Body specRigidbody = new Body();
    public readonly HashSet<string> locks = new HashSet<string>();
    public int warps;
    public void SetInputOverride(string key) { locks.Add(key); }
    public void ClearInputOverride(string key) { locks.Remove(key); }
    public void WarpToPoint(Vector2 point, bool unused, bool unused2) { transform.position = point; warps++; }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public readonly Dungeon Dungeon = new Dungeon();
    public readonly PlayerController PrimaryPlayer = new PlayerController();
}
public static class Time { public static float unscaledTime; }

public partial class EtgMultiplayerPlugin
{
    private bool IsClient, localDowned, applyingBossBoarding;
    private bool ready = true;
    private int mySlot, localBossBoardingKey, hostFloorCounter = 1;
    private long bossBoardingsApplied;
    private Guid participantId = Guid.NewGuid();
    private object manualPeer;
    private const byte MsgBossAssemblyAck = 0x76;
    private sealed class Peer { public bool hasPos; public int floor; public float lastPacketTime; public Vector2 netPos; }
    private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
    private readonly List<byte[]> sent = new List<byte[]>();
    private bool LocalVitalsReady() { return ready; }
    private static byte[] BuildPickupControl(byte type, int key)
    {
        byte[] packet = new byte[16];
        packet[4] = type;
        Array.Copy(BitConverter.GetBytes(key), 0, packet, 8, 4);
        return packet;
    }
    private void SendWorldPacket(byte[] packet, object peer) { sent.Add(packet); }
    private static int checks;
    private static void Check(bool ok, string name)
    {
        checks++;
        if (!ok) throw new Exception("FAIL: " + name);
    }
    private BossAssembly Gate(int key, byte phase, uint token)
    {
        BossAssembly gate = new BossAssembly { key = key, room = new RoomHandler(), phase = phase, token = token, mask = 15 };
        for (int i = 0; i < 4; i++)
        {
            gate.landing[i] = new Vector2(20 + 2 * i, 30);
            gate.identities[i] = participantId;
        }
        return gate;
    }
    private static void Sequential(int slot, bool oldLast)
    {
        GameManager.Instance = new GameManager();
        Time.unscaledTime = 10;
        EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = slot > 0, mySlot = slot };
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("unrelated");
        BossAssembly old = p.Gate(1, 2, 1);
        old.localToken = old.token;
        BossAssembly next = p.Gate(2, 1, 2);
        GameManager.Instance.Dungeon.data.room = next.room;
        player.CurrentRoom = old.room;
        p.ApplyBossBoarding(next);
        Check(player.warps == 1 && next.localToken == 2 && p.localBossBoardingKey == 2, "new boarding owns lock");
        Check(next.acknowledgements == 0 && p.sent.Count == 0, "room has not arrived yet");

        // Both dictionary visitation orders must preserve the pending owner's lock.
        player.CurrentRoom = next.room;
        if (!oldLast) p.ApplyBossBoarding(old);
        Check(player.locks.Contains("etgm-boss-assembly"), "completed room cannot release pending room lock");
        if (!player.locks.Contains("etgm-boss-assembly")) player.transform.position = new Vector2(100, 100);
        p.ApplyBossBoarding(next);
        if (oldLast) p.ApplyBossBoarding(old);
        Check(player.locks.Contains("etgm-boss-assembly"), "later completed room cannot release pending room lock");
        Check(p.localBossBoardingKey == next.key && player.warps == 1, "old room neither resets owner nor repeats warp");
        Check(slot == 0 ? next.acknowledgements == 1 : p.sent.Count == 1, "arrival acknowledged without forced ready");
        if (slot > 0)
        {
            Check(BitConverter.ToInt32(p.sent[0], 8) == next.key && BitConverter.ToUInt32(p.sent[0], 12) == next.token,
                "ack carries current room token");
            p.ApplyBossBoarding(next);
            Check(p.sent.Count == 1, "ack throttled");
            Time.unscaledTime += 0.3f;
            p.ApplyBossBoarding(next);
            Check(p.sent.Count == 2, "ack retries while waiting for host");
        }
        next.phase = 2;
        p.ApplyBossBoarding(next);
        Check(!player.locks.Contains("etgm-boss-assembly") && p.localBossBoardingKey == 0, "owner commit releases its lock");
        Check(player.locks.Contains("unrelated"), "commit preserves unrelated lock");
        BossAssembly third = p.Gate(3, 1, 3);
        GameManager.Instance.Dungeon.data.room = third.room;
        p.ApplyBossBoarding(third);
        p.ApplyBossBoarding(old);
        p.ApplyBossBoarding(next);
        Check(player.locks.Contains("etgm-boss-assembly") && p.localBossBoardingKey == 3,
            "two retired rooms preserve third room lock");
    }
    private static void Guards()
    {
        for (int mode = 0; mode < 7; mode++)
        {
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            BossAssembly gate = p.Gate(2, 1, 2);
            GameManager.Instance.Dungeon.data.room = gate.room;
            if (mode == 0)
            {
                gate.token = 0;
                GameManager.Instance.PrimaryPlayer.CurrentRoom = gate.room;
                GameManager.Instance.PrimaryPlayer.transform.position = gate.landing[1];
            }
            if (mode == 1) gate.mask = 1;
            if (mode == 2) gate.identities[1] = Guid.NewGuid();
            if (mode == 3) p.localDowned = true;
            if (mode == 4) p.ready = false;
            if (mode == 5) GameManager.Instance.Dungeon.data.valid = false;
            if (mode == 6) GameManager.Instance.Dungeon.data.cell.type = CellType.PIT;
            p.ApplyBossBoarding(gate);
            Check(GameManager.Instance.PrimaryPlayer.warps == 0 && p.sent.Count == 0
                && p.localBossBoardingKey == 0, "invalid boarding remains rejected " + mode);
        }
    }
    public static int Main()
    {
        try
        {
            for (int slot = 0; slot < 4; slot++) foreach (bool oldLast in new[] { false, true }) Sequential(slot, oldLast);
            Guards();
            Console.WriteLine("PASS " + checks + " boarding ownership checks; nativeUnityExecution=false");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }
}
