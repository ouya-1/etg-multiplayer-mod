using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using EtgMultiplayerPlugin = EnemyHitPoolTests;
using EtgMultiplayer;

namespace EtgMultiplayer
{
    internal static class FreezeResources
    {
        internal struct FreezeEffectSource
        {
            public int pickup;
            public byte kind, projectileKind, module, variant, component;
        }
    }
}

// test_wf6_enemy_hit_pool.ps1 injects the actual production paths at these markers.
// The clock, Unity objects and synchronous transport below are the test doubles.
public sealed class EnemyHitPoolTests
{
    // PRODUCTION_WIRE
    // PRODUCTION_MEMBERS

    const uint Magic = WireProtocol.Magic;
    const int MaxPeers = 3, WorldEnvelopeSize = WireProtocol.EnvelopeSize, PacketSize = 24;
    const byte ProtocolRevision = WireProtocol.Revision, EnemyHitNativePlayerSword = 128,
        EnemyHitInstantSingle = 60, EnemyHitBlackHoleNova = 56, EnemyHitNativeBlueGuon = 52;
    enum DamageCategory { Normal, BlackBullet = 4, Unstoppable = 5 }
    enum CoreDamageTypes { None }
    enum SendResult { Sent, WouldBlock, NotConnected, BufferConsumed, Dropped, Failed }
    public struct PeerHandle {
        public int id;
        public bool Equals(PeerHandle other) { return other.id == id; }
    }
    struct Vector2 { public float x, y; }
    struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3 { x = 0, y = 0, z = 0 }; } } }
    internal class Projectile { }
    internal class SpeculativeRigidbody { }
    class PlayerController { public object inventory = new object(); }
    class GameManager {
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    static class GameUIRoot { public static bool HasInstance = true; }
    void LogBoth(string message) { }
    uint expectedPunchout;
    internal class PunchoutGunController {
        public int stars;
        public void HandleEnemyHit(Projectile projectile, SpeculativeRigidbody body, bool fatal) {
            PendingEnemyHit hit;
            Check(fatal && Instance.TryGetAckHit(Instance.expectedPunchout, out hit)
                && hit.punchoutController == this && hit.punchoutObserved && hit.live
                && body == Instance.enemy.actor.specRigidbody, "star without marked live ticket");
            ++stars;
        }
    }
    class PixelCollider { }
    class Body : SpeculativeRigidbody { public List<PixelCollider> PixelColliders = new List<PixelCollider>(); }
    class Actor { public Body specRigidbody = new Body(); public object healthHaver = new object(); }
    class EnemyState { public Actor actor = new Actor(); }
    static class CorpseHit {
        public static bool active;
        public static bool Matches(object health) { return active && health != null; }
    }
    static class Time { public static float unscaledTime; }
    static class ProjectileWire {
        public static void WriteUInt16(byte[] p, int i, ushort n) { WriteCombatUInt16(p, i, n); }
        public static void WriteUInt32(byte[] p, int i, uint n) { WriteCombatUInt32(p, i, n); }
        public static void WriteSingle(byte[] p, int i, float n) { WriteCombatSingle(p, i, n); }
    }
    class DevolverScope {
        public DevolverScope previous;
        public readonly List<DevolverHit> hits = new List<DevolverHit>();
    }
    class WolfHitScope {
        public WolfHitScope previous = null;
        public readonly List<DevolverHit> hits = new List<DevolverHit>();
    }
    class PlayerExplosionSource { public bool capturesFreeze; public List<DevolverHit> hits; }
    class PickupWireMap { public int ToWirePickupId(int i) { return i; } }
    readonly PickupWireMap pickupWireMap = new PickupWireMap();
    static PlayerExplosionSource activePlayerExplosionSource;
    static EnemyHitPoolTests Instance;
    static bool batching = true;
    const bool IsClient = true;
    bool sessionStarted = true, settlementPending, capture = true, throwOrigin;
    byte mySlot = 2;
    int myFloor = 17, hostFloorCounter = 99, enemyHitsReported, sends;
    uint sessionEpoch = 0xdeadbeefu, origin = 0xefab1234;
    Guid wireSessionId = new Guid("00000001-1111-4444-aaaa-0123456789ab");
    PeerHandle manualPeer = new PeerHandle { id = 73 };
    PunchoutGunController punchoutDamageController = new PunchoutGunController();
    readonly EnemyState enemy = new EnemyState();
    readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    readonly byte[] ack = BuildHitAck(1, 42, 1, 2);
    readonly List<byte[]> sent = new List<byte[]>();
    Action<byte[]> duringSend, duringReceive;
    SendResult result;
    static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    static bool IsCompletePacket(byte[] data) {
        if (data == null || data.Length < 8 || BitConverter.ToUInt32(data, 0) != Magic) return false;
        switch (data[4]) {
            // PRODUCTION_SHAPE
            default: return false;
        }
    }

    static void Check(bool ok, string why) {
        if (!ok) throw new InvalidOperationException(why);
    }
    static bool Same(byte[] a, byte[] b) {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; ++i) if (a[i] != b[i]) return false;
        return true;
    }
    static void Poison(byte[] a) { for (int i = 0; i < a.Length; i++) a[i] = 0xdb; }
    static void Poison(PendingEnemyHit h) {
        Poison(h.payload32); Poison(h.payload36);
        Poison(h.envelope68); Poison(h.envelope72);
    }
    uint LocalOriginBinding() {
        if (throwOrigin) throw new ApplicationException("origin failure");
        return origin;
    }
    void EnsureWireSession() { Check(IsWorldSessionEnvelopeReady(), "unexpected session start"); }
    static bool IsWorldPayload(byte type) { return batching; }
    bool TryCoalesceWorldSend(byte[] p, PeerHandle peer) { return false; }
    // Blank ACKs are outside this hit fixture. A routed hit must never take that send branch.
    sealed class Peer { public byte assignedSlot; public uint originBinding; }
    readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
    void SendWrappedPoseForOrigin(byte[] bytes, ushort floor, uint originBinding, PeerHandle to) {
        throw new InvalidOperationException("Hit traffic reached blank ACK transport");
    }
    SendResult SendTo(byte[] bytes, PeerHandle peer) {
        Check(peer.id == manualPeer.id, "send target");
        sends++;
        if (capture) sent.Add((byte[])bytes.Clone());
        if (duringSend != null) duringSend(bytes);
        return result;
    }
    void ObserveLifeOrbAck(byte[] data) { if (duringReceive != null) duringReceive(data); }
    void HandleWorldPacket(byte[] data, PeerHandle from) {
        if (data[4] == MsgEnemyHitAck) {
            ObserveLifeOrbAck(data);
            PunchoutHitAckPrefix(data, from);
            HandleEnemyHitAck(data);
        } else if (data[4] == WireProtocol.MsgEnemyHitBatchAck) HandleEnemyHitBatchAck(data);
    }
    void Ack(uint sequence) {
        byte[] input = BorrowEnvelopeInnerBuffer(26);
        Buffer.BlockCopy(ack, 0, input, 0, 26);
        WriteCombatUInt32(input, 8, sequence);
        DispatchClientWorldPacket(input, manualPeer);
    }
    void Queue(byte kind, float damage = 2f) {
        QueueEnemyHit(42, enemy, damage, new Vector2 { x = -0.0f, y = 1.25f }, CoreDamageTypes.None,
            DamageCategory.Normal, false, null, true, kind, -8.5f);
    }
    void Reset() {
        ClearPendingEnemyHits();
        Time.unscaledTime = 0;
        batching = true;
        settlementPending = false;
        sent.Clear();
        sends = 0;
    }
    void CheckPool() {
        bool[] seen = new bool[512];
        HashSet<byte[]> arrays = new HashSet<byte[]>();
        foreach (PendingEnemyHit h in hitPool.slots) {
            Check(arrays.Add(h.payload32) && arrays.Add(h.payload36) && arrays.Add(h.envelope68)
                && arrays.Add(h.envelope72), "aliased pool storage");
        }
        int total = 0;
        for (int i = 0; i < hitPool.count; ++i) {
            int ix = hitPool.free[i];
            PendingEnemyHit h = hitPool.slots[ix];
            Check(!seen[ix] && !h.live && h.packet == null && h.punchoutController == null
                && !h.lifeOrbObserved && !h.confirmedCallbacksObserved && !h.punchoutObserved && !h.held
                && h.sequence == 0 && h.lease == 0 && h.generation == 0 && h.session == Guid.Empty
                && h.epoch == 0 && h.origin == 0 && h.initialIndex == -1 && h.expires == 0, "dirty free slot");
            seen[ix] = true;
            ++total;
        }
        foreach (KeyValuePair<uint, PendingEnemyHit> kv in pendingEnemyHits) {
            PendingEnemyHit h = kv.Value;
            Check(h.live && h.sequence == kv.Key && h.generation == hitGeneration && h.packet != null, "live metadata");
            if (h.poolIndex < 0) {
                Check(!arrays.Contains(h.packet), "pooled held packet");
                continue;
            }
            Check(!h.held && !seen[h.poolIndex] && hitPool.slots[h.poolIndex] == h
                && (h.packet == h.envelope68 || h.packet == h.envelope72), "wrong lease or array");
            seen[h.poolIndex] = true;
            ++total;
        }
        int linked = 0;
        PendingEnemyHit prev = null;
        for (PendingEnemyHit h = firstRetry; h != null; h = h.nextRetry) {
            Check(h.live && h.previousRetry == prev && ++linked <= 512, "retry order");
            prev = h;
        }
        Check(prev == lastRetry && linked == pendingEnemyHits.Count, "unlinked retry");
        Check(total == 512 && pendingEnemyHits.Count <= 512 && initialHitOrder.Count <= 512, "pool accounting");
    }

    // Compatibility 402 is the provenance of the frozen allocating serializer,
    // not a fake current handshake. The inner gameplay revision remains 255.
    const int HistoricalOracleCompatibility = 402;
    const byte HistoricalHitRevision = 255;
    byte[] Baseline(uint sequence, int id, float damage, Vector2 direction, CoreDamageTypes damageTypes,
        DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps,
        byte nativePlayerDamageFlags, float swordForce, bool glitter) {
        bool nativePlayerSword = (nativePlayerDamageFlags & EnemyHitNativePlayerSword) != 0;
        bool carriesForce = nativePlayerSword || nativePlayerDamageFlags == 0x3C;
        byte[] packet = new byte[carriesForce ? 36 : 32];
        WriteCombatUInt32(packet, 0, Magic);
        packet[4] = MsgEnemyHit;
        packet[5] = mySlot;
        packet[6] = (byte)((ignoreFrames ? 1 : 0) | (ignoreCaps ? 2 : 0)
            | nativePlayerDamageFlags);
        packet[7] = (byte)category;
        WriteCombatUInt16(packet, 8, (ushort)id);
        int colliderIndex = collider != null && enemy.actor.specRigidbody != null
            ? enemy.actor.specRigidbody.PixelColliders.IndexOf(collider) : -1;
        WriteCombatUInt16(packet, 10, colliderIndex < 0 ? ushort.MaxValue : (ushort)colliderIndex);
        WriteCombatUInt32(packet, 12, sequence);
        WriteCombatSingle(packet, 16, damage);
        WriteCombatSingle(packet, 20, direction.x);
        WriteCombatSingle(packet, 24, direction.y);
        damageTypes = (CoreDamageTypes)((int)damageTypes & ~EnemyHitCorpse);
        if (nativePlayerDamageFlags == 0 && enemy.actor != null && CorpseHit.Matches(enemy.actor.healthHaver))
            damageTypes = (CoreDamageTypes)((int)damageTypes | EnemyHitCorpse);
        WriteCombatUInt32(packet, 28, EncodeEnemyHitEffects(damageTypes, glitter));
        if (carriesForce) WriteCombatSingle(packet, 32, swordForce);
        return WrapWorldPacket(packet);
    }

    void Wire() {
        Reset();
        Check(WireProtocol.Revision == HistoricalHitRevision, "historical hit wire revision");
        Check(WireProtocol.CompatibilityRevision == 415, "current admission compatibility");
        Console.WriteLine("WF-6 historical allocating oracle compatibility {0}; current admission {1}; hit wire {2}",
            HistoricalOracleCompatibility, WireProtocol.CompatibilityRevision, WireProtocol.Revision);
        PixelCollider collider = new PixelCollider();
        enemy.actor.specRigidbody.PixelColliders.Add(new PixelCollider());
        enemy.actor.specRigidbody.PixelColliders.Add(collider);
        combatProgress.RestorePublishedHitSequence(0xf0000000);
        foreach (byte kind in new byte[] { 0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 48, 52, 56, 60, 64, 128, 192 }) {
            for (int f = 0; f < 4; ++f) {
                bool ignore = (f & 1) != 0, caps = (f & 2) != 0;
                bool glitter = kind == 0 && caps;
                CorpseHit.active = kind == 0 && ignore;
                PixelCollider c = caps ? collider : null;
                Vector2 direction = new Vector2 { x = -0.0f, y = 1.25f };
                CoreDamageTypes effects = (CoreDamageTypes)0x60000017;
                PendingEnemyHit before = hitPool.slots[hitPool.free[hitPool.count - 1]];
                Poison(before);
                byte[] expected = Baseline(nextHitSequence + 1, 0xABCD, 1.75f, direction, effects,
                    DamageCategory.BlackBullet, ignore, c, caps, kind, -3.5f, glitter);
                QueueEnemyHit(0xABCD, enemy, 1.75f, direction, effects,
                    DamageCategory.BlackBullet, ignore, c, caps, kind, -3.5f, glitter);
                PendingEnemyHit hit = pendingEnemyHits[nextHitSequence];
                Check(hit == before && Same(expected, hit.packet) && hit.nextSend == .15f
                    && hit.expires == 4 && hit.retryInterval == .15f, "baseline wire mismatch");
                int length = expected.Length - WorldEnvelopeSize;
                byte[] inner = length == 32 ? hit.payload32 : hit.payload36;
                int bits; bool actualGlitter;
                Check(IsCompletePacket(inner) && TryReadEnemyHitEffects(inner, mySlot, 1.75f, out bits, out actualGlitter)
                    && bits == 23 && actualGlitter == glitter, "shape or effects");
                WireEnvelope envelope; string error;
                Check(EnvelopeCodec.TryRead(hit.packet, expected.Length, out envelope, out error)
                    && envelope.Scope == 1 && envelope.InnerLength == length && envelope.Floor == myFloor
                    && envelope.SessionEpoch == sessionEpoch && envelope.WireSessionId == wireSessionId
                    && envelope.OriginBindingId == origin, "envelope");
                FlushInitialHits();
                Check(sent.Count == 1 && Same(expected, sent[0]), "single send mismatch");
                Ack(nextHitSequence);
                sent.Clear();
            }
        }
        CorpseHit.active = false;
        uint last = nextHitSequence;
        Queue(0, -1); Queue(0, float.NaN); Queue(0, 0);
        Check(last == nextHitSequence && pendingEnemyHits.Count == 0, "invalid damage admitted");
        Queue(60, -0.0f);
        Check(pendingEnemyHits[nextHitSequence].packet.Length == 72, "instant zero");
        ClearPendingEnemyHits();
        byte[] inner32 = new byte[32], larger = new byte[1165], dst = new byte[68];
        Poison(dst);
        foreach (byte[] bad in new byte[][] { inner32, null, new byte[67], new byte[69] }) {
            if (bad != null) Poison(bad);
            bool rejected = false;
            try { TryWrapWorldPacketInto(inner32, bad); } catch (ArgumentException) { rejected = true; }
            Check(rejected && (bad == null || bad[0] == 0xdb), "wrong size or alias");
        }
        bool tooBig = false;
        try { TryWrapWorldPacketInto(larger, new byte[1201]); } catch (ArgumentException) { tooBig = true; }
        Check(tooBig, "oversized payload");
        uint epoch = sessionEpoch; Guid guid = wireSessionId;
        long drops = pendingEnemyHitsDroppedNoSession;
        for (int i = 0; i < 3; ++i) {
            sessionStarted = i != 0;
            sessionEpoch = i == 1 ? 0 : epoch;
            wireSessionId = i == 2 ? Guid.Empty : guid;
            Check(!TryWrapWorldPacketInto(inner32, dst) && dst[0] == 0xdb, "closed session touched output");
            Queue(128);
        }
        sessionStarted = true; sessionEpoch = epoch; wireSessionId = guid;
        Check(pendingEnemyHitsDroppedNoSession == drops + 3 && pendingEnemyHits.Count == 0, "session failure");
        throwOrigin = true;
        try { Queue(0); throw new Exception("missing encode fault"); }
        catch (ApplicationException) { }
        finally { throwOrigin = false; }
        CheckPool();
    }

    void BatchShape(int force, int ordinary, int firstCount, int firstLength) {
        Reset();
        int count = force + ordinary;
        byte[][] expected = new byte[count][];
        for (int i = 0; i < count; i++) {
            byte kind = (byte)(i < force ? 128 : 0);
            expected[i] = Baseline(nextHitSequence + 1, 42, 2, new Vector2 { x = -0.0f, y = 1.25f },
                CoreDamageTypes.None, DamageCategory.Normal, false, null, true, kind, -8.5f, false);
            Queue(kind);
        }
        FlushInitialHits();
        Check(sent.Count == (count == firstCount ? 1 : 2), "batch grouping");
        if (firstCount == 1) {
            Check(Same(sent[0], expected[0]), "one-record fallback");
            return;
        }
        byte[] batch = new byte[firstLength];
        WriteCombatUInt32(batch, 0, Magic);
        batch[4] = 57; batch[5] = mySlot; batch[6] = (byte)firstCount; batch[7] = 255;
        int p = 8;
        for (int i = 0; i < firstCount; ++i) {
            int n = expected[i].Length - 36;
            batch[p++] = (byte)n;
            Buffer.BlockCopy(expected[i], 36, batch, p, n);
            p += n;
        }
        Check(p == firstLength && Same(sent[0], WrapWorldPacket(batch)) && CombatPacketRules.ValidateEnemyHitBatchPacket(batch),
            "batch byte equivalence");
        WireEnvelope envelope; string error;
        Check(EnvelopeCodec.TryRead(sent[0], sent[0].Length, out envelope, out error)
            && envelope.Scope == 2 && envelope.Floor == myFloor, "batch scope");
        if (firstCount != count) Check(Same(sent[1], expected[firstCount]), "batch tail");
        batch[5] = 3;
        Check(!CombatPacketRules.ValidateEnemyHitBatchPacket(batch), "slot mismatch accepted");
    }

    void RetryFifoCycles(int count) {
        for (int i = 0; i < count; ++i) {
            Reset(); combatProgress.RestorePublishedHitSequence(0);
            Queue(0, 1); Queue(0, 2); Queue(128, 3); // A, B, C
            TickPendingEnemyHits();
            HitTicket a = CaptureHitAck(1);
            Ack(1);
            Queue(0, 4); // D must reuse A's pooled slot but follow C in retry order.
            Check(pendingEnemyHits[4] == a.owner && pendingEnemyHits[4].lease != a.lease, "D did not reuse A");
            TickPendingEnemyHits();
            Check(sends == 2, "initial ABC/D grouping");
            Time.unscaledTime = .15f;
            TickPendingEnemyHits();
            Check(sends == 3 && pendingEnemyHits.Count == 3, "expected one B/C/D retry");
        }
    }

    void RetryFifoAfterSlotReuse() {
        // Build a reference datagram independently of the retry list and pooled storage.
        byte[] group = new byte[8 + 33 + 37 + 33];
        WriteCombatUInt32(group, 0, Magic);
        group[4] = 57; group[5] = mySlot; group[6] = 3; group[7] = 255;
        int pos = 8;
        for (uint seq = 2; seq <= 4; ++seq) {
            byte kind = (byte)(seq == 3 ? 128 : 0);
            byte[] record = Baseline(seq, 42, seq, new Vector2 { x = -0.0f, y = 1.25f },
                CoreDamageTypes.None, DamageCategory.Normal, false, null, true, kind, -8.5f, false);
            int len = record.Length - WorldEnvelopeSize;
            group[pos++] = (byte)len;
            Buffer.BlockCopy(record, WorldEnvelopeSize, group, pos, len);
            pos += len;
        }
        Check(pos == group.Length && CombatPacketRules.ValidateEnemyHitBatchPacket(group), "B/C/D reference shape");
        byte[] expected = WrapWorldPacket(group);
        int retries = 0;
        capture = false;
        duringSend = delegate(byte[] packet) {
            if (Time.unscaledTime != .15f) return;
            Check(Same(packet, expected), "B/C/D retry order or envelope bytes changed");
            ++retries;
        };
        try {
            RetryFifoCycles(512);
            retries = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            RetryFifoCycles(4096);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine("WF-6 warmed FIFO A/B/C -> ACK A -> D -> retry B/C/D: {0} exact datagrams, {1} B", retries, bytes);
            Check(retries == 4096 && bytes == 0, "FIFO retries or allocations");
        }
        finally { duringSend = null; capture = true; }
        CheckPool();
    }

    void Reliability() {
        BatchShape(0, 1, 1, 32);
        BatchShape(0, 2, 2, 74);
        BatchShape(0, 32, 32, 1064);
        BatchShape(0, 33, 32, 1064);
        BatchShape(31, 0, 31, 1155);
        BatchShape(32, 0, 31, 1155);
        BatchShape(25, 7, 32, 1164);
        Reset();
        Queue(0);
        uint seq = nextHitSequence;
        TickPendingEnemyHits();
        Time.unscaledTime = .1499f; TickPendingEnemyHits();
        Check(sends == 1, "early retry");
        foreach (float interval in new float[] { .30f, .60f, 1, 1, 1 }) {
            PendingEnemyHit hit = pendingEnemyHits[seq];
            Time.unscaledTime = hit.nextSend;
            int before = sends;
            TickPendingEnemyHits();
            Check(sends == before + 1 && hit.retryInterval == interval && Same(sent[0], sent[sends - 1]), "retry/backoff");
        }
        Time.unscaledTime = 4;
        settlementPending = true;
        TickPendingEnemyHits();
        Check(pendingEnemyHits.ContainsKey(seq), "settlement exception");
        settlementPending = false;
        TickPendingEnemyHits();
        Check(!pendingEnemyHits.ContainsKey(seq), "expiry boundary");
        for (int i = 0; i < 7; ++i) {
            Reset(); Queue(0); settlementPending = true;
            Guid id = wireSessionId; int peer = manualPeer.id;
            if (i == 0) myFloor++;
            if (i == 1) sessionEpoch++;
            if (i == 2) wireSessionId = Guid.NewGuid();
            if (i == 3) manualPeer.id++;
            if (i == 4) origin++;
            if (i == 5) mySlot++;
            if (i == 6) sessionStarted = false;
            TickPendingEnemyHits();
            Check(pendingEnemyHits.Count == 0 && sends == 0, "stale namespace");
            wireSessionId = id; manualPeer.id = peer; mySlot = 2; sessionStarted = true;
        }
        Reset();
        for (int i = 0; i < 65; i++) Queue(0);
        TickPendingEnemyHits();
        Time.unscaledTime = .15f;
        for (int i = 0; i < 3; i++) {
            int before = sends;
            TickPendingEnemyHits();
            Check(sends == before + 1 && (i == 2 ? sent[before].Length == 68 : sent[before][42] == 32),
                "retry frame cap");
        }
        Reset();
        combatProgress.RestorePublishedHitSequence(0); Queue(0); combatProgress.RestorePublishedHitSequence(UInt32.MaxValue - 1); Queue(128); Queue(0);
        Check(nextHitSequence == 2 && pendingEnemyHits.Count == 3, "sequence collision");
        Ack(2); Ack(2); Ack(999);
        Check(pendingEnemyHits.Count == 2 && hitPool.count == 510, "duplicate or unknown ACK");
        CheckPool();
    }

    void Capacity() {
        Reset();
        for (int i = 0; i < 2048; i++) { Queue(0); Ack(nextHitSequence); }
        Check(initialHitOrder.Count == 0 && initialHitOrder.Capacity == 512, "unbounded initial list");
        combatProgress.RestorePublishedHitSequence(0);
        byte[][] expected = new byte[513][];
        for (uint i = 1; i <= 512; i++) {
            Queue((byte)((i & 1) == 0 ? 128 : 0));
            expected[i] = (byte[])pendingEnemyHits[i].packet.Clone();
        }
        Queue(0);
        Check(nextHitSequence == 512 && hitPool.count == 0 && initialHitOrder.Count == 512, "513 did not reject");
        HitTicket old = CaptureHitAck(31);
        old.owner.lifeOrbObserved = old.owner.confirmedCallbacksObserved = old.owner.punchoutObserved = true;
        Ack(31); Ack(31);
        Poison(old.owner);
        Queue(128);
        Check(old.owner == pendingEnemyHits[513] && old.lease != pendingEnemyHits[513].lease
            && pendingEnemyHits[513].punchoutController == null && !old.owner.lifeOrbObserved
            && !old.owner.confirmedCallbacksObserved && !old.owner.punchoutObserved, "dirty re-rent");
        RetireIfCurrent(old);
        for (uint i = 1; i <= 512; i++) if (i != 31)
            Check(Same(expected[i], pendingEnemyHits[i].packet), "survivor changed");
        CheckPool();
        Reset();
        Check(nextHitSequence == 513, "floor reset changed sequence");
        Queue(0); Queue(128);
        byte[] first = pendingEnemyHits[514].packet;
        byte[] second = pendingEnemyHits[515].packet;
        duringSend = delegate(byte[] bytes) {
            duringSend = null;
            byte[] snapshot = (byte[])bytes.Clone();
            Check(bytes != first && bytes != second, "transport borrowed owner");
            for (int i = 0; i < 5; i++) ClearPendingEnemyHits();
            combatProgress.RestorePublishedHitSequence(513);
            for (int i = 0; i < 512; i++) Queue(0);
            FlushInitialHits(); TickPendingEnemyHits();
            Check(sends == 1 && Same(snapshot, bytes) && initialHitOrder.Count == 512, "recursive send or overwrite");
        };
        TickPendingEnemyHits();
        Check(sends == 1 && initialHitOrder.Count == 512, "nested work not deferred");
        TickPendingEnemyHits();
        Check(sends == 17 && initialHitOrder.Count == 0, "new work lost");
        CheckPool();
    }

    void ReentrantSends() {
        foreach (SendResult outcome in Enum.GetValues(typeof(SendResult))) {
            Reset();
            batching = false;
            result = outcome;
            bool called = false;
            duringSend = delegate(byte[] packet) {
                duringSend = null;
                uint sequence = nextHitSequence;
                PendingEnemyHit h = pendingEnemyHits[sequence];
                byte[] before = (byte[])packet.Clone();
                Check(packet != h.packet && Same(packet, h.packet), "single aliased retry");
                Ack(sequence); Ack(sequence);
                Queue(0, 9);
                TickPendingEnemyHits();
                called = h == pendingEnemyHits[nextHitSequence] && Same(packet, before);
            };
            Queue(0);
            Check(called && sends == 1 && pendingEnemyHits.Count == 1 && initialHitOrder.Count == 1,
                "ACK/re-rent failed");
            TickPendingEnemyHits();
            Time.unscaledTime = .15f; TickPendingEnemyHits();
            Check(sends == 3 && Same(sent[1], sent[2]) && pendingEnemyHits.Count == 1, "result treated as ACK");
        }
        result = SendResult.Sent;
        foreach (bool batch in new bool[] { false, true }) {
            Reset(); batching = batch;
            duringSend = delegate(byte[] packet) { throw new ApplicationException("send fault"); };
            try {
                Queue(128);
                if (batch) Queue(0);
                TickPendingEnemyHits();
                throw new Exception("missing send fault");
            } catch (ApplicationException) { }
            finally { duringSend = null; }
            Check(!dispatchingHits && pendingEnemyHits.Count == (batch ? 2 : 1)
                && queuedHitTickets.Count == 0, "published retry lost on throw");
            Time.unscaledTime = .15f; TickPendingEnemyHits();
            Check(sends == 2 && Same(sent[0], sent[1]), "retry changed after throw");
            CheckPool();
        }
        Reset();
        Queue(0); Queue(128);
        uint later = nextHitSequence;
        WriteCombatUInt32(pendingEnemyHits[later].packet, 36 + 16, 0x7fc00000);
        duringSend = delegate(byte[] bytes) {
            duringSend = null;
            Check(bytes.Length == 68, "malformed group did not fall back");
            Ack(later); Queue(128, 8);
        };
        TickPendingEnemyHits();
        Check(sends == 1 && initialHitOrder.Count == 1, "stale fallback");
        Reset();
        for (int i = 0; i < 33; i++) Queue(0);
        duringSend = delegate(byte[] bytes) {
            duringSend = null;
            Ack(nextHitSequence); Queue(0);
        };
        TickPendingEnemyHits();
        Check(sends == 1 && initialHitOrder.Count == 1, "later staged hit not rechecked");
        Reset();
        Queue(0); Queue(128);
        TickPendingEnemyHits();
        duringSend = delegate(byte[] bytes) {
            duringSend = null;
            ClearPendingEnemyHits();
            Queue(0);
        };
        Time.unscaledTime = .15f;
        TickPendingEnemyHits();
        Check(pendingEnemyHits.Count == 1 && pendingEnemyHits[nextHitSequence].retryInterval == .15f
            && sends == 2, "stale retry writeback");
        CheckPool();
    }

    void ReceiveOwnership() {
        Reset();
        Queue(0); Queue(0);
        uint seq = nextHitSequence;
        byte[] outer = null;
        duringReceive = delegate(byte[] bytes) {
            duringReceive = null;
            outer = bytes;
            Ack(seq - 1);
            byte[] unrelated = BorrowEnvelopeInnerBuffer(26);
            Poison(unrelated);
            Check(unrelated != bytes && BitConverter.ToUInt32(bytes, 8) == seq, "nested ACK clobbered input");
            throw new ApplicationException("prefix");
        };
        try { Ack(seq); throw new Exception("missing receive fault"); }
        catch (ApplicationException) { }
        Check(hitReceiveDepth == 0 && BorrowEnvelopeInnerBuffer(26) == outer
            && pendingEnemyHits.Count == 1 && pendingEnemyHits.ContainsKey(seq), "receive lease or prefix fault");
        Ack(seq);
        CheckPool();
        byte[] owned = BuildHitAck(99, 42, 1, 2);
        duringReceive = delegate(byte[] data) {
            duringReceive = null;
            Check(owned == data, "owned input copied");
            combatProgress.RestorePublishedHitSequence(98);
            Queue(0);
        };
        DispatchClientWorldPacket(owned, manualPeer);
        Check(pendingEnemyHits.ContainsKey(99), "absent ACK matched new request");
        byte[] group = new byte[44];
        WriteCombatUInt32(group, 0, Magic); group[4] = 58; group[6] = 2; group[7] = 255;
        WriteCombatUInt32(group, 8, 99); WriteCombatUInt32(group, 26, 100);
        Queue(0);
        duringReceive = delegate(byte[] data) {
            duringReceive = null;
            Ack(100); combatProgress.RestorePublishedHitSequence(99); Queue(128);
        };
        DispatchClientWorldPacket(group, manualPeer);
        Check(pendingEnemyHits.Count == 1 && pendingEnemyHits[100].packet.Length == 72, "later ACK crossed lease");
        CheckPool();
    }

    void NestedAckObserver(byte[] scratch) {
        if (hitAckScratchDepth != 1 || BitConverter.ToUInt32(scratch, 8) != expectedPunchout) return;
        byte[] outer = currentHitAckBatch;
        byte[] inner = BorrowEnvelopeInnerBuffer(outer.Length);
        Check(inner != outer, "same-size nested batch borrowed outer packet");
        Buffer.BlockCopy(outer, 0, inner, 0, outer.Length);
        WriteCombatUInt32(inner, 8, UInt32.MaxValue);
        WriteCombatUInt32(inner, 26, UInt32.MaxValue - 1);
        DispatchClientWorldPacket(inner, manualPeer);
        Ack(UInt32.MaxValue);
        Check(currentHitAckBatch == outer && combatHitScope.Ack.sequence == expectedPunchout
            && BitConverter.ToUInt32(scratch, 8) == expectedPunchout, "mixed nested ACKs lost outer ticket");
    }

    void FatalBatchCycles(int count) {
        for (int i = 0; i < count; ++i) {
            Queue(0); Queue(0);
            TickPendingEnemyHits();
            expectedPunchout = nextHitSequence - 1;
            byte[] group = BorrowEnvelopeInnerBuffer(44);
            WriteCombatUInt32(group, 0, Magic);
            group[4] = 58; group[5] = 0; group[6] = 2; group[7] = 255;
            for (int j = 0; j < 2; ++j) {
                int p = 8 + 18 * j;
                WriteCombatUInt32(group, p, expectedPunchout + (uint)j);
                WriteCombatSingle(group, p + 4, 2f);
                WriteCombatSingle(group, p + 8, j == 0 ? 0f : 1f);
                WriteCombatUInt16(group, p + 12, 42);
                WriteCombatSingle(group, p + 14, 8f);
            }
            int stars = punchoutDamageController.stars;
            DispatchClientWorldPacket(group, manualPeer);
            DispatchClientWorldPacket(group, manualPeer);
            Ack(expectedPunchout);
            Check(punchoutDamageController.stars == stars + 1 && punchoutAckErrors == 0
                && pendingEnemyHits.Count == 0 && hitPool.count == HitCapacity
                && hitReceiveDepth == 0 && hitAckScratchDepth == 0 && currentHitAckBatch == null
                && BorrowEnvelopeInnerBuffer(44) == group, "fatal/nonfatal ACK or receive lease");
        }
    }

    void FatalBatchOwnership() {
        Reset(); combatProgress.RestorePublishedHitSequence(0);
        enemyStates[42] = enemy;
        punchoutHandleEnemyHit = typeof(PunchoutGunController).GetMethod("HandleEnemyHit");
        BindPunchoutHandler();
        Check(punchoutDeliver != null, "Punchout delivery binding");
        punchoutHooked = 1;
        capture = false;
        duringReceive = NestedAckObserver;
        try {
            FatalBatchCycles(512);
            long stars = punchoutAckDelivered;
            long before = GC.GetAllocatedBytesForCurrentThread();
            FatalBatchCycles(4096);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine("WF-6 warmed fatal batch, nested batch/single, replay: 4096 cycles, {0} B", bytes);
            Check(bytes == 0 && punchoutAckDelivered - stars == 4096, "fatal batch delivery or allocations");
        }
        finally { duringReceive = null; capture = true; punchoutHooked = 0; }
        CheckPool();
    }

    void Held() {
        foreach (bool actions in new bool[] { false, true }) {
            foreach (int count in (actions ? new int[] { 0, 1, 56, 57 } : new int[] { 0, 1, 70, 71 })) {
                Reset();
                DevolverScope scope = devolverScope = new DevolverScope();
                // Kind zero may acquire either extension after the native hit.
                Queue((byte)(count <= 1 ? 0 : actions ? 44 : 40));
                DevolverHit held = scope.hits[0];
                PendingEnemyHit h = pendingEnemyHits[nextHitSequence];
                Check(h.held && h.poolIndex == -1 && hitPool.count == 512 && h.packet != held.packet,
                    "captured hit not independent");
                foreach (PendingEnemyHit slot in hitPool.slots)
                    Check(slot.payload32 != held.packet && slot.payload36 != held.packet, "held pooled payload");
                Time.unscaledTime = .5f; TickPendingEnemyHits();
                Check(sends == 0 && h.retryInterval == .15f, "premature held retry");
                for (int i = 0; i < count; ++i) {
                    if (actions) {
                        if (held.effects == null) held.effects = new List<FreezeHitAction>();
                        held.effects.Add(new FreezeHitAction { kind = (byte)(i == 1 ? 3 : 0),
                            target = wireSessionId, stunFlags = 2, stunDuration = .5f });
                    } else {
                        if (held.targets == null) held.targets = new List<Guid>();
                        held.targets.Add(wireSessionId);
                    }
                }
                DevolverScopeFinalizer(scope);
                int length = 32 + count * (actions ? 20 : 16);
                if (length > 1164) {
                    Check(sends == 0 && pendingEnemyHits.Count == 0, "oversize not rejected");
                } else {
                    Check(sends == 1 && !h.held && h.packet.Length == 36 + length && Same(h.packet, sent[0]),
                        "held size or sends");
                    byte[] inner = new byte[length];
                    Buffer.BlockCopy(h.packet, 36, inner, 0, length);
                    Check(IsCompletePacket(inner), "held shape");
                    Time.unscaledTime = 1; TickPendingEnemyHits();
                    Check(sends == 2 && Same(sent[0], sent[1]), "held retry changed");
                }
                CheckPool();
            }
        }
        for (int i = 0; i < 3; i++) {
            Reset();
            DevolverScope outer = new DevolverScope();
            DevolverScope scope = devolverScope = new DevolverScope { previous = outer };
            Queue(0);
            if (i == 0) Ack(nextHitSequence);
            if (i == 1) ClearPendingEnemyHits();
            if (i == 2) myFloor++;
            DevolverScopeFinalizer(scope);
            Check(sends == 0 && pendingEnemyHits.Count == 0 && devolverScope == outer, "stale held finalizer");
            Queue(0);
            DevolverScopeFinalizer(outer);
            Check(sends == 1, "nested scope not restored");
        }
        Reset();
        DevolverScope captured = devolverScope = new DevolverScope();
        Queue(0); devolverScope = null;
        for (int i = 0; i < 511; i++) Queue(0);
        uint atCap = nextHitSequence;
        Queue(0);
        Check(nextHitSequence == atCap && hitPool.count == 1, "held cap not shared");
        ClearPendingEnemyHits(); DevolverScopeFinalizer(captured);
        Check(sends == 0, "old captured hit sent");
        DevolverScope failure = devolverScope = new DevolverScope();
        Queue(0); Queue(0);
        uint prepared = nextHitSequence - 1;
        duringSend = delegate(byte[] bytes) { throw new ApplicationException("held fault"); };
        try { DevolverScopeFinalizer(failure); throw new Exception("held send did not fail"); }
        catch (ApplicationException) { }
        finally { duringSend = null; }
        Check(pendingEnemyHits.Count == 1 && !pendingEnemyHits[prepared].held && hitPool.count == 512,
            "held exception lost published entry or stranded sibling");
        Reset();
        for (int i = 0; i < 22; i++) {
            if (i % 2 == 0) {
                wolfHitScope = new WolfHitScope();
                Queue(48);
                wolfHitScope.hits[0].effects = new List<FreezeHitAction> {
                    new FreezeHitAction { kind = 8, target = wireSessionId } };
                WolfHitFinalizer(wolfHitScope);
            } else {
                activePlayerExplosionSource = new PlayerExplosionSource { capturesFreeze = true };
                Queue(4);
                activePlayerExplosionSource.hits[0].effects = new List<FreezeHitAction> {
                    new FreezeHitAction { kind = 1, source = new FreezeResources.FreezeEffectSource {
                        pickup = 1, kind = 2, projectileKind = 1, module = 2, variant = 0, component = 1
                    }, amount = 2, partial = .25f } };
                PlayerExplosionMoveNextFinalizer(null);
                activePlayerExplosionSource = null;
            }
            Check(sent[i].Length == 88 && sent[i][68] == (i % 2 == 0 ? 8 : 1), "extended shape");
        }
        Time.unscaledTime = .15f;
        TickPendingEnemyHits();
        Check(sends == 24 && sent[22].Length == 36 + 8 + 21 * 53 && sent[22][42] == 21
            && sent[23].Length == 88, "extended retry batching");
        CheckPool();
    }

    void Cycles(int mode, int count) {
        for (int i = 0; i < count; i++) {
            Time.unscaledTime = 0;
            if (mode == 4) {
                Ack(nextHitSequence - 511);
                Queue((byte)((i & 1) == 0 ? 0 : 128));
                TickPendingEnemyHits();
                Time.unscaledTime = .15f;
                TickPendingEnemyHits();
                continue;
            }
            Queue((byte)(mode == 0 || (i & 1) == 0 ? 0 : 128));
            if (mode == 2) Queue((byte)((i & 1) == 0 ? 128 : 0));
            TickPendingEnemyHits();
            Time.unscaledTime = .15f;
            TickPendingEnemyHits();
            if (mode == 3) {
                Time.unscaledTime = 4; TickPendingEnemyHits();
            } else {
                Ack(nextHitSequence);
                if (mode == 2) Ack(nextHitSequence - 1);
            }
        }
    }
    void Allocations() {
        capture = false;
        string[] modes = { "single", "alternating", "mixed batch", "expiry", "full-cap churn" };
        for (int mode = 0; mode < modes.Length; ++mode) {
            Reset();
            if (mode == 4) {
                for (int i = 0; i < 512; ++i) Queue(0);
                TickPendingEnemyHits();
            }
            Cycles(mode, 512);
            int beforeSends = sends;
            long before = GC.GetAllocatedBytesForCurrentThread();
            Cycles(mode, 4096);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine("WF-6 warmed {0}: 4096 cycles, {1} B", modes[mode], bytes);
            Check(bytes == 0 && sends - beforeSends == 8192
                && pendingEnemyHits.Count == (mode == 4 ? 512 : 0), modes[mode]);
            CheckPool();
        }
        Reset();
        CheckPool();
    }

    public static void Run() {
        long before = GC.GetAllocatedBytesForCurrentThread();
        Instance = new EnemyHitPoolTests();
        Console.WriteLine("WF-6 fixture cold setup: {0} B", GC.GetAllocatedBytesForCurrentThread() - before);
        Instance.Wire();
        Instance.Reliability();
        Instance.Capacity();
        Instance.ReentrantSends();
        Instance.ReceiveOwnership();
        Instance.RetryFifoAfterSlotReuse();
        Instance.FatalBatchOwnership();
        before = GC.GetAllocatedBytesForCurrentThread();
        Instance.Held();
        Console.WriteLine("WF-6 held suite (incl. fixture assertions and snapshots): {0} B",
            GC.GetAllocatedBytesForCurrentThread() - before);
        Instance.Allocations();
        Console.WriteLine("PASS WF-6: exact wire, retry/ACK ownership, capacity, expiry, nested dispatch, held isolation");
    }
}
