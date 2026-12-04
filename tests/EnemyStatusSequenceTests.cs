using System;
using System.Collections.Generic;
using EtgMultiplayer;

public struct Color {
    public float r, g, b, a;
    public Color(float r, float g, float b, float a) { this.r=r; this.g=g; this.b=b; this.a=a; }
}
public static class Time { public static float unscaledTime; }
public static class BraveTime { public static float DeltaTime; }
public sealed class Material { }
public static class Mathf {
    public static float Abs(float x) { return Math.Abs(x); }
    public static int RoundToInt(float x) { return (int)Math.Round(x); }
    public static int Clamp(int x, int low, int high) { return Math.Max(low, Math.Min(high, x)); }
}
public sealed class HealthHaver { public bool IsDead; }
public struct Vector3 {
    public float x, y, z;
    public Vector2 XY() { return new Vector2 { x=x, y=y }; }
}
public struct Vector2 {
    public float x, y;
    public Vector3 ToVector3ZUp(float z) { return new Vector3 { x=x, y=y, z=z }; }
    public Vector2 Quantize(float step) { return new Vector2 { x=(float)Math.Round(x/step)*step, y=(float)Math.Round(y/step)*step }; }
    public static implicit operator Vector3(Vector2 value) { return value.ToVector3ZUp(0); }
}
public sealed class Transform { public Vector3 position; }
public sealed class GameObject {
    public Transform transform = new Transform();
    public T GetComponent<T>() where T : class { return null; }
}
public sealed class Renderer { public bool enabled; }
public struct ScopedPresentationTint { }
public sealed class tk2dBaseSprite { public Transform transform = new Transform(); public Renderer renderer = new Renderer(); public void UpdateZDepth() { } }
public sealed class GameActorEffect { public bool PlaysVFXOnActor; }
public sealed class PixelCollider { public Vector2 UnitBottomCenter, UnitTopCenter; }
public sealed class SpecRigidbody { public PixelCollider HitboxPixelCollider; }
public sealed class Sprite { public Vector2 WorldTopCenter; public void UpdateZDepth() { } }
public sealed class AIActor {
    public Transform transform = new Transform();
    public SpecRigidbody specRigidbody;
    public bool IsGone;
    public Sprite sprite = new Sprite();
    public HealthHaver healthHaver = new HealthHaver();
    public byte flags;
    public bool failRead;
    public Color tint = new Color(1, 1, 1, 0);
}
// WireProtocol constants are copied from the candidate declarations by the runner.
public partial class EtgMultiplayerPlugin {
    private sealed class EnemyState { public AIActor actor; }
    private sealed class EnemyStatusVfx {
        public GameObject stunVfx;
        public tk2dBaseSprite debuffVfx = null;
        public readonly List<GameObject> objects = new List<GameObject>();
        public readonly List<string> identifiers = new List<string>();
    }
    private readonly Dictionary<int, EnemyStatusVfx> enemyStatusVfxByEntity = new Dictionary<int, EnemyStatusVfx>();
    private bool sessionStarted = true, hosting, enemyStatusActive;
    private const byte ProtocolRevision = 94;
    private float enemyStatusTimer, enemyStatusPendingTimer, enemyStatusRefreshTimer;
    private long enemyStatusSent, enemyStatusReceived, enemyStatusChanges, enemyStatusLogged, enemyStatusMissing;
    private long enemyStatusDeferred, enemyStatusDeferredApplied, enemyStatusDeferredExpired;
    private long enemyStatusDeferLogged, enemyStatusFlashStarted;
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private readonly Dictionary<int, EnemyStatusSample> enemyStatusLastSent = new Dictionary<int, EnemyStatusSample>();
    private readonly Dictionary<int, PendingEnemyStatus> enemyStatusPending = new Dictionary<int, PendingEnemyStatus>();
    private readonly Dictionary<int, EnemyFlashState> enemyFlashByEntity = new Dictionary<int, EnemyFlashState>();
    private readonly Dictionary<int, byte> enemyFlashSeqSeen = new Dictionary<int, byte>();
    private readonly Dictionary<int, uint> enemyStatusSequenceSeen = new Dictionary<int, uint>();
    private uint enemyStatusSequence;
    private readonly List<int> enemyStatusPendingScratch = new List<int>();
    private readonly List<byte[]> sent = new List<byte[]>();
    private bool retainPacket;
    private int applied;
    private void BroadcastWorldPacket(byte[] data) { sent.Add(retainPacket ? data : (byte[])data.Clone()); }
    private void ResetEnemyStatusState() { throw new Exception("unexpected session reset"); }
    private void TickBurningSparks(float dt) { }
    private static GameActorEffect StatusEffectFor(string identifier) { return null; }
    private void TickEnemyFlash(float dt) { } // Material timeline is intentionally outside this wire test.
    private int sampleErrors;
    private void LogBoth(string message) { if (message.StartsWith("enemy status sample failed")) sampleErrors++; }
    private static void ReadEnemyStatus(AIActor actor, out byte flags, out Color tint) {
        if (actor.failRead) throw new InvalidOperationException("broken actor");
        flags=actor.flags; tint=actor.tint;
    }
    private void ApplyEnemyStatusToActor(int id, AIActor actor, byte flags, Color tint) { applied++; actor.flags=flags; actor.tint=tint; }
    private static int checks, failures;
    private static void Check(bool value, string label) { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + label); } }
    private static byte[] Record(int id, byte seq) {
        byte[] data = new byte[8 + EnemyStatusRecordSize]; data[6]=1;
        Array.Copy(BitConverter.GetBytes((ushort)id), 0, data, 8, 2); data[15]=seq;
        ProjectileWire.WriteUInt32(data, 16, ++recordSequence);
        ProjectileWire.WriteUInt32(data, 20, uint.MaxValue);
        return data;
    }
    private static uint recordSequence;
    private static void BatchCapacity(int size) {
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true };
        for (int id=0; id<size; id++) host.enemyStates[id] = new EnemyState { actor=new AIActor() };
        host.TickEnemyStatus(1);
        HashSet<int> ids = new HashSet<int>();
        foreach (byte[] packet in host.sent) {
            Check(AcceptsStatusShape(packet), "actual packet gate accepts batch of " + size + " (count=" + packet[6] + ")");
            for (int i=0; i<packet[6]; i++) Check(ids.Add(BitConverter.ToUInt16(packet, 8+i*EnemyStatusRecordSize)), "each entity is emitted once");
        }
        Check(ids.Count==size, "all entities in status batch emitted " + size);
    }
    public static int Main() {
        SampleFailureIsolation();
        SteadySamplingAllocation();
        BatchCapacity(1); BatchCapacity(60); BatchCapacity(61); BatchCapacity(144); BatchCapacity(300);
        Time.unscaledTime = 10;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true };
        host.enemyStates[1] = new EnemyState { actor=new AIActor() };
        host.TickEnemyStatus(0.1f);
        Check(host.sent.Count==1 && host.sent[0][15]==0, "initial status establishes zero baseline");
        host.enemyFlashByEntity[1] = new EnemyFlashState { seq=1 };
        host.TickEnemyStatus(0.1f);
        Check(host.sent.Count==2 && host.sent[1][15]==1, "sequence alone emits exact flash byte despite unchanged tint");
        host.TickEnemyStatus(0.1f);
        Check(host.sent.Count==2, "unchanged sequence does not resend forever");
        host.enemyFlashByEntity[1].seq=255; host.TickEnemyStatus(0.1f);
        host.enemyFlashByEntity[1].seq=0; host.TickEnemyStatus(0.1f);
        Check(host.sent.Count==4 && host.sent[3][15]==0, "host emits wrap from 255 to zero");
        host.enemyStates[1].actor.flags=1; host.TickEnemyStatus(0.1f);
        Check(host.sent.Count==5 && host.sent[4][10]==1, "ordinary flags remain independently observable");
        Check(host.sent.Count >= 3 && host.sent[1].Length == 8 + EnemyStatusRecordSize && host.sent[1][15] == 1
            && host.sent[2][15] == 255, "reusing a one-record packet preserves sent sequences and exact length");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        AIActor actor = new AIActor(); client.enemyStates[1]=new EnemyState { actor=actor };
        client.HandleEnemyStatus(Record(1, 9));
        Check(client.enemyStatusFlashStarted==0 && client.enemyFlashSeqSeen[1]==9, "first snapshot is a baseline not a historical hit replay");
        client.HandleEnemyStatus(Record(1, 10));
        Check(client.enemyStatusFlashStarted==1 && client.enemyFlashByEntity[1].elapsed==0f, "subsequent sequence starts bounded local timeline");
        float elapsed=client.enemyFlashByEntity[1].elapsed; Time.unscaledTime=10.01f;
        client.HandleEnemyStatus(Record(1, 10));
        Check(client.enemyStatusFlashStarted==1 && client.enemyFlashByEntity[1].elapsed==elapsed, "duplicate cannot restart flash deadline");
        client.HandleEnemyStatus(Record(1, 255)); client.HandleEnemyStatus(Record(1, 0));
        Check(client.enemyStatusFlashStarted==3 && client.enemyFlashSeqSeen[1]==0, "receiver accepts byte wrap");

        int appliedBefore=client.applied;
        client.HandleEnemyStatus(Record(2, 40));
        Check(client.applied==appliedBefore && client.enemyStatusPending[2].flashSeq==40, "undefined entity retains sequence without material writes");
        client.ApplyPendingEnemyStatus(2, null);
        Check(client.enemyStatusPending.ContainsKey(2), "null definition retains pending record");
        AIActor late = new AIActor(); client.enemyStates[2]=new EnemyState { actor=late };
        client.ApplyPendingEnemyStatus(2, late);
        Check(!client.enemyStatusPending.ContainsKey(2) && client.enemyFlashSeqSeen.ContainsKey(2)
            && client.enemyFlashSeqSeen[2]==40 && client.enemyStatusFlashStarted==3,
            "pending apply establishes latest sequence baseline without replaying old hit");
        client.HandleEnemyStatus(Record(2, 41));
        Check(client.enemyStatusFlashStarted==4, "first new hit after deferred spawn is not lost");
        appliedBefore=client.applied;
        client.HandleEnemyStatus(Record(3, 5)); Time.unscaledTime+=6;
        client.ApplyPendingEnemyStatus(3, new AIActor());
        Check(client.applied==appliedBefore && !client.enemyFlashSeqSeen.ContainsKey(3)
            && !client.enemyStatusPending.ContainsKey(3), "expiry is enforced at spawn even before periodic sweep");
        client.HandleEnemyStatus(Record(4, 1)); client.HandleEnemyStatus(Record(4, 2));
        Check(client.enemyStatusPending.Count==1 && client.enemyStatusPending[4].flashSeq==2,
            "pending replacement preserves most recent sequence");
        Time.unscaledTime+=6; client.TickPendingEnemyStatus(1);
        Check(client.enemyStatusPending.Count==0, "periodic expiry removes pending record");
        for(int id=100; id<165; id++) client.HandleEnemyStatus(Record(id, 5));
        Check(client.enemyStatusPending.Count==64 && !client.enemyStatusPending.ContainsKey(164), "undefined entity cache remains bounded");
        Console.WriteLine("checks=" + checks + " failures=" + failures);
        return failures==0 ? 0 : 1;
    }
    private static void SampleFailureIsolation() {
        Time.unscaledTime = 1f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true };
        for (int id = 1; id <= 63; id++) host.enemyStates[id] = new EnemyState { actor=new AIActor { failRead=id==2 || id==62 } };
        host.TickEnemyStatus(.1f);
        int received = 0;
        foreach (byte[] packet in host.sent) received += packet[6];
        Check(received == 61 && host.sent.Count == 2 && host.enemyStatusLastSent.Count == 61,
            "one bad sample does not suppress healthy batch records");
        Check(!host.enemyStatusLastSent.ContainsKey(2) && !host.enemyStatusLastSent.ContainsKey(62), "failed samples remain retryable");
        host.TickEnemyStatus(.1f);
        Check(host.sampleErrors == 1, "sampling error log is rate limited");
        Time.unscaledTime = 6f; host.TickEnemyStatus(.1f);
        Check(host.sampleErrors == 2, "sampling error log resumes after deadline");
        host.sent.Clear(); host.enemyStates[2].actor.failRead = false; host.enemyStates[62].actor.failRead = false;
        host.TickEnemyStatus(.1f);
        Check(host.sent.Count == 1 && host.sent[0][6] == 2 && host.enemyStatusLastSent.Count == 63, "recovered samples transmit on next tick");
    }
    private static void SteadySamplingAllocation() {
        Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting=true, retainPacket=true, enemyStatusLogged=4 };
        for (int id = 1; id <= 61; id++) host.enemyStates[id] = new EnemyState { actor=new AIActor() };
        for (int iteration = 0; iteration < 64; iteration++) { host.sent.Clear(); host.TickEnemyStatus(1f); }
        long before = allocated();
        for (int iteration = 0; iteration < 4096; iteration++) { host.sent.Clear(); host.TickEnemyStatus(1f); }
        long bytes = allocated() - before;
        Check(bytes == 0, "steady status sample and send allocate zero bytes");
        Console.WriteLine("ALLOC status iterations=4096 bytes=" + bytes);
    }
}
