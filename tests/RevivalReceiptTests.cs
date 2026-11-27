using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

public struct Vector2
{
    public float x, y;
    public Vector2(float a, float b) { x = a; y = b; }
    public float sqrMagnitude { get { return x * x + y * y; } }
    public RoomHandler GetAbsoluteRoom() { return new RoomHandler(); }
    public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
}
public struct Vector3
{
    public float x, y, z;
    public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    public static explicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
    public static Vector3 operator +(Vector3 left, Vector3 right)
    { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
}
public sealed class RoomHandler { }
public sealed class Transform { public Vector3 position; }
public enum ColliderType { HitBox }
public sealed class SpeculativeRigidbody
{
    public Vector2 GetUnitCenter(ColliderType type) { return new Vector2(); }
    public void Reinitialize() { }
}
public static class AccessTools
{
    public static FieldInfo Field(Type type, string name)
    { return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
}
public static class Time { public static float unscaledTime = 100f; }
public sealed class PlayerController
{
    public readonly Transform transform = new Transform();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    private RoomHandler m_currentRoom, m_roomBeforeExit, m_previousExitLinkedRoom;
    private bool m_inExitLastFrame;
    public bool InExitCell;
    public object CurrentExitCell;
}
// SOURCE_REVIVAL_KIND
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsPaused;
    public PlayerController PrimaryPlayer = new PlayerController();
}
public sealed class RevivalReceiptTests
{
    // SOURCE_DECLARATIONS
    private const int MaxPeers = 3;
    private sealed class Vitals { public int deaths = 2; }
    private Vitals localVitals = new Vitals();
    private bool localDowned = true, settlementFinalized, settlementPending, settlementVisible, panelOpen;
    private bool nativeDeathPageOwnsSettlement;
    private bool victorySettlementRequested;
    private float settlementDrainStarted = -1f, closingStableSince = -1f;
    private bool hasCoopLifeRevision, blockedRestore, IsClient = true;
    private bool vitalsReady = true;
    private uint receivedCoopLifeRevision;
    private int mySlot = 1, myFloor = 3, hostFloorCounter = 3, restores;
    private byte localLifePhase = LifePhaseDowned;
    private float localRecoveryStart;
    private long coopLifeStaleSlots, coopReviveRetries, coopReviveCameraFeedback;
    private Guid participantId = new Guid("00000000-0000-0000-0000-000000000002");
    private Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
    private List<string> logs = new List<string>();
    private PlayerController cookieRevivingPlayer, heroSacrificePlayer, chestRevivingPlayer, bossRevivingPlayer;
    private System.Collections.IEnumerator cookieRevival, heroSacrificeRoutine, chestRevival, bossRevival;
    private struct WaitBoundary { public byte Slot; }
    private WaitBoundary reconnectWait; // This receipt fixture models a running world.
    private object gunSoulReset;
    private void SetCoopChestMode(bool value) { }
    private void ApplyHeroSacrificePause() { }
    private System.Collections.IEnumerator RunHeroSacrifice(PlayerController player)
    { throw new NotSupportedException("Hero sacrifice is outside this receipt fixture."); }
    private System.Collections.IEnumerator RunChestRevival(PlayerController player, Vector2 point, bool delay)
    { throw new NotSupportedException("Chest revival is outside this receipt fixture."); }
    private System.Collections.IEnumerator RunBossRevival(PlayerController player)
    { throw new NotSupportedException("Boss revival is outside this receipt fixture."); }
    private System.Collections.IEnumerator RunCookieRevival(PlayerController player)
    {
        throw new NotSupportedException("Cookie revival is outside this receipt fixture.");
    }
    private void StartCoroutine(System.Collections.IEnumerator routine)
    {
        throw new NotSupportedException("Cookie revival is outside this receipt fixture.");
    }
    private static int checks;
    private bool LocalVitalsReady() { return vitalsReady; }
    private void RestoreCoopPlayer(bool revive)
    {
        if (blockedRestore) return;
        if (!revive) throw new Exception("Expected native revival request");
        restores++;
        localDowned = false;
    }
    private void BeginRevivalTraversalTrace() { }
    private void LogBoth(string message) { logs.Add(message); }
    private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    private static Guid ReadParticipantId(byte[] packet, int offset)
    {
        byte[] bytes = new byte[16];
        Array.Copy(packet, offset, bytes, 0, 16);
        return new Guid(bytes);
    }
    // SOURCE_METHODS
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        checks++;
    }
    private static byte[] Packet(byte phase, uint revision)
    {
        byte[] packet = new byte[16 + CoopLifeRecordSize];
        packet[4] = MsgCoopLife;
        packet[6] = 1;
        Array.Copy(BitConverter.GetBytes(revision), 0, packet, 8, 4);
        Array.Copy(BitConverter.GetBytes(3), 0, packet, 12, 4);
        packet[16] = 1;
        packet[17] = phase;
        packet[18] = 0;
        packet[19] = phase == LifePhaseAlive ? LifeReasonRecovered : LifeReasonCommitted;
        Array.Copy(BitConverter.GetBytes(2), 0, packet, 20, 4);
        Array.Copy(BitConverter.GetBytes(2), 0, packet, 24, 4);
        Array.Copy(new Guid("00000000-0000-0000-0000-000000000002").ToByteArray(), 0, packet, 32, 16);
        Array.Copy(BitConverter.GetBytes(revision), 0, packet, 48, 4);
        Array.Copy(BitConverter.GetBytes(3), 0, packet, 52, 4);
        return packet;
    }
    private static void Reject(Action<RevivalReceiptTests> arrange, Action<CoopLife> change, string name)
    {
        RevivalReceiptTests test = new RevivalReceiptTests();
        CoopLife life = new CoopLife { identity = test.participantId, phase = LifePhaseReviveCommitted,
            deaths = 2, revivedDeaths = 2, reviveFloor = 3, lifeRevision = 10 };
        test.coopLives[1] = life;
        if (arrange != null) arrange(test);
        if (change != null) change(life);
        test.ApplyLocalCoopRevival();
        Check(test.restores == 0 && test.coopReviveCameraFeedback == 0, name);
    }
    private static void RunContracts()
    {
        foreach (byte phase in new byte[] { LifePhaseAlive, LifePhaseReviveCommitted, LifePhaseRecovering })
        {
            RevivalReceiptTests test = new RevivalReceiptTests();
            test.HandleCoopLife(Packet(phase, 10));
            Check(test.restores == 1 && !test.localDowned, "phase " + phase + " restores once");
            Check(test.localLifePhase == LifePhaseRecovering && test.localRecoveryStart == Time.unscaledTime,
                "local recovery starts on native success " + phase);
            test.HandleCoopLife(Packet(phase, 11));
            test.ApplyLocalCoopRevival();
            Check(test.restores == 1 && test.coopReviveCameraFeedback == 1, "idempotence " + phase);
        }
        byte[][] messages = { Packet(LifePhaseReviveCommitted, 10), Packet(LifePhaseRecovering, 11),
            Packet(LifePhaseAlive, 12) };
        int[][] orders = { new int[] { 0, 1, 2 }, new int[] { 0, 2, 1 }, new int[] { 1, 0, 2 },
            new int[] { 1, 2, 0 }, new int[] { 2, 0, 1 }, new int[] { 2, 1, 0 } };
        foreach (int[] order in orders)
        {
            RevivalReceiptTests test = new RevivalReceiptTests();
            foreach (int index in order) test.HandleCoopLife(messages[index]);
            Check(test.restores == 1 && !test.localDowned && test.receivedCoopLifeRevision == 12,
                "all snapshot permutations converge");
        }
        RevivalReceiptTests blocked = new RevivalReceiptTests();
        blocked.blockedRestore = true;
        foreach (byte[] packet in messages) blocked.HandleCoopLife(packet);
        Check(blocked.localDowned && blocked.restores == 0 && blocked.localLifePhase == LifePhaseDowned,
            "blocked native restore does not consume receipt");
        blocked.blockedRestore = false;
        blocked.ApplyLocalCoopRevival();
        Check(blocked.restores == 1 && blocked.coopReviveRetries == 3, "retry survives phase advancement");
        RevivalReceiptTests loading = new RevivalReceiptTests();
        loading.vitalsReady = false;
        loading.HandleCoopLife(messages[2]);
        Check(loading.restores == 0, "loading defers receipt");
        loading.vitalsReady = true;
        loading.ApplyLocalCoopRevival();
        Check(loading.restores == 1, "ready retries retained receipt");
        Reject(delegate(RevivalReceiptTests t) { t.localDowned = false; }, null, "late join already alive");
        Reject(delegate(RevivalReceiptTests t) { t.settlementFinalized = true; }, null, "finalized settlement");
        Reject(delegate(RevivalReceiptTests t) { t.vitalsReady = false; }, null, "vitals readiness");
        Reject(null, delegate(CoopLife l) { l.identity = Guid.NewGuid(); }, "participant identity");
        Reject(delegate(RevivalReceiptTests t) { t.coopLives.Clear(); }, null, "missing local slot");
        Reject(delegate(RevivalReceiptTests t) { t.localVitals.deaths = 0; },
            delegate(CoopLife l) { l.deaths = l.revivedDeaths = 0; }, "positive death required");
        Reject(null, delegate(CoopLife l) { l.deaths = l.revivedDeaths = 1; }, "expired death receipt");
        Reject(null, delegate(CoopLife l) { l.deaths = l.revivedDeaths = 3; }, "future death receipt");
        Reject(null, delegate(CoopLife l) { l.deaths = 3; }, "death episode must match");
        Reject(null, delegate(CoopLife l) { l.revivedDeaths = 1; }, "uncommitted episode");
        Reject(null, delegate(CoopLife l) { l.reviveFloor = 2; }, "old floor receipt");
        Reject(null, delegate(CoopLife l) { l.reviveFloor = 4; }, "future floor receipt");
        Reject(null, delegate(CoopLife l) { l.downed = true; }, "downed authority cannot restore");
        foreach (byte phase in new byte[] { LifePhaseDowned, LifePhaseReviving, LifePhaseCancelled, 6 })
        {
            byte invalid = phase;
            Reject(null, delegate(CoopLife l) { l.phase = invalid; }, "non-restorable phase " + phase);
        }
        RevivalReceiptTests host = new RevivalReceiptTests();
        host.IsClient = false;
        host.myFloor = 2;
        host.HandleCoopLife(messages[2]);
        Check(host.restores == 1, "host uses host floor counter");
        Reject(delegate(RevivalReceiptTests t) { t.IsClient = false; t.hostFloorCounter = 4; },
            null, "host rejects other floor");
        RevivalReceiptTests secondDeath = new RevivalReceiptTests();
        secondDeath.HandleCoopLife(messages[2]);
        secondDeath.localDowned = true;
        secondDeath.localVitals.deaths = 3;
        secondDeath.ApplyLocalCoopRevival();
        Check(secondDeath.restores == 1 && secondDeath.localDowned, "next down cannot consume previous receipt");
        RevivalReceiptTests wrapped = new RevivalReceiptTests();
        wrapped.vitalsReady = false;
        wrapped.HandleCoopLife(Packet(LifePhaseReviveCommitted, uint.MaxValue));
        wrapped.HandleCoopLife(Packet(LifePhaseAlive, 1));
        wrapped.vitalsReady = true;
        wrapped.ApplyLocalCoopRevival();
        Check(wrapped.restores == 1 && wrapped.receivedCoopLifeRevision == 1, "revision wrap remains ordered");
        RevivalReceiptTests staleSlot = new RevivalReceiptTests();
        staleSlot.vitalsReady = false;
        staleSlot.HandleCoopLife(messages[2]);
        byte[] stale = Packet(LifePhaseReviveCommitted, 13);
        Array.Copy(BitConverter.GetBytes(9u), 0, stale, 48, 4);
        staleSlot.HandleCoopLife(stale);
        staleSlot.vitalsReady = true;
        staleSlot.ApplyLocalCoopRevival();
        Check(staleSlot.restores == 1 && staleSlot.coopLifeStaleSlots == 1
            && staleSlot.coopLives[1].phase == LifePhaseAlive, "stale slot cannot erase persistent receipt");
    }
    private static void RunCaptured(string path)
    {
        Dictionary<long, byte[]> packets = new Dictionary<long, byte[]>();
        using (BinaryReader reader = new BinaryReader(File.OpenRead(path)))
        {
            while (reader.BaseStream.Position < reader.BaseStream.Length)
            {
                long input = reader.ReadInt64();
                byte direction = reader.ReadByte();
                int length = reader.ReadInt32();
                if (length < 0 || length > 65535) throw new IOException("Invalid capture length");
                byte[] packet = reader.ReadBytes(length);
                if (packet.Length != length) throw new IOException("Truncated capture");
                if (input != 402887 && input != 402890 && input != 403327) continue;
                if (direction != 1 || length != 276 || packet[4] != 0x0f || packet[40] != MsgCoopLife)
                    throw new IOException("Unexpected round63 lifecycle packet");
                byte[] inner = new byte[240];
                Array.Copy(packet, 36, inner, 0, inner.Length);
                packets.Add(input, inner);
            }
        }
        Check(packets.Count == 3, "three exact round63 captured packets");
        Check(BitConverter.ToUInt32(packets[402887], 8) == 9311u
            && BitConverter.ToUInt32(packets[402890], 8) == 9312u, "round63 captured revisions");
        RevivalReceiptTests reordered = new RevivalReceiptTests();
        reordered.HandleCoopLife(packets[402890]);
        reordered.HandleCoopLife(packets[402887]);
        reordered.HandleCoopLife(packets[403327]);
        Check(reordered.restores == 1 && !reordered.localDowned, "round63 actual proxy delivery order");
        RevivalReceiptTests lost = new RevivalReceiptTests();
        lost.HandleCoopLife(packets[403327]);
        Check(lost.restores == 1 && !lost.localDowned, "round63 alive alone retains commit");
    }
    public static int Main(string[] args)
    {
        try
        {
            RunContracts();
            if (args.Length > 0) RunCaptured(args[0]);
            Console.WriteLine("PASS: " + checks + " revival receipt checks; native Unity execution false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
