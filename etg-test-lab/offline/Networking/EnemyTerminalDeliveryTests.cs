namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
    }
    static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int Clamp(int value, int low, int high) { return Math.Max(low, Math.Min(value, high)); }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const uint Magic = WireProtocol.Magic;
        const byte MsgEnemyRemove = ActorPacketWire.MsgEnemyRemove, DeathFlagsBoss = 1, DeathFlagsStreamedBoss = 2;
        const int MaxPendingDeathDescriptors = 100, RecentDeathDescriptorCapacity = 100, RecentEnemyRemovalCapacity = 100;
        const int EnemyRemovalResendCount = 1;
        const float EnemyRemovalResendInterval = .2f;
        static class CompanionAdmission
        {
            public const byte DeathFlagsSilentRetire = ActorPacketWire.DeathFlagsSilentRetire;
            public const byte DeathFlagsDisplacerImage = ActorPacketWire.DeathFlagsDisplacerImage;
        }
        class BossChildrenRetirement
        {
            public BossChildrenRetirement lifetime;
            public bool IsReplica;
            public bool Finished(float now, float scaled) { return false; }
        }
        static class BraveTime { public static float ScaledTimeSinceStartup; }
        class PendingDeathResend { public byte[] packet; public uint seq; public int remaining; public float at; }
        readonly List<PendingDeathResend> recentDeathDescriptors = new List<PendingDeathResend>(),
            pendingEnemyRemovals = new List<PendingDeathResend>(), recentEnemyRemovals = new List<PendingDeathResend>();
        readonly HashSet<int> silentRetiredEnemyIds = new HashSet<int>(), exactDeadEnemyIds = new HashSet<int>(),
            removeBossDeathIds = new HashSet<int>();
        readonly Dictionary<int, BossChildrenRetirement> bossChildrenRetirements = new Dictionary<int, BossChildrenRetirement>();
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        readonly Dictionary<int, EnemyDeathDescriptor> pendingDeathDescriptors = new Dictionary<int, EnemyDeathDescriptor>();
        readonly Dictionary<int, float> removedEnemyIds = new Dictionary<int, float>();
        readonly Dictionary<int, byte[]> enemyDefinitionsById = new Dictionary<int, byte[]>();
        uint NextDeathStreamSeq() { return 1; }
        static void WriteWorld(byte[] data, int offset, ushort value) { ProjectileWire.WriteUInt16(data, offset, value); }
        static void WriteWorld(byte[] data, int offset, uint value) { ProjectileWire.WriteUInt32(data, offset, value); }
        class Reset { public bool worldStarted; public Reset frame; public int phase; }
        static class GunSoulResetWire { public const byte Message = 0, AckMessage = 1; }
        Reset gunSoulReset;
        class Unexpected
        {
            public void BufferWorldPacket(byte[] data) { throw new Exception("reset"); }
            public void RecordNoSessionDrop() { throw new Exception("session"); }
            public void RecordTombstoneEviction() { throw new Exception("eviction"); }
        }
        readonly Unexpected gunSoulResetOwnership = new Unexpected(), enemyReplicaRecovery = new Unexpected();
        bool IsWorldSessionEnvelopeReady() { return true; }
        byte[] WrapWorldPacket(byte[] inner, bool rent)
        {
            return EnvelopeCodec.RentForSend(inner, WireProtocol.ScopeFloor, (ushort)hostFloorCounter, sessionEpoch, wireSessionId, LocalOriginBinding());
        }
        class Lifecycle
        {
            public int lastActiveEnemySnapCount;
            public readonly List<KeyValuePair<int, EnemyState>> scratchChangedEnemies = new List<KeyValuePair<int, EnemyState>>();
            public readonly List<EnemySample> enemySamplePool = new List<EnemySample>();
            public readonly HashSet<int> scratchDisplacerImageIds = new HashSet<int>();
        }
        readonly Lifecycle enemyLifecycleState = new Lifecycle();
        void SampleAndFilterEnemySnapshots(List<KeyValuePair<int, EnemyState>> dirty, List<KeyValuePair<int, EnemyState>> output)
        { output.AddRange(dirty); }
        int deathDescriptorsSent, snapChunksSent, snapInvalidCount, snapUndefinedFlagCount, snapRxCount, enemyTombstoneEvictions,
            deathDescriptorsReceived, deathDescriptorsTombstoned, deathCausePoisonedReceived, deathCauseTintReceived,
            deathDescriptorsCorpseNone, deathDescriptorsCorpseVisual, deathDescriptorMisses, corpseDyingSamplesApplied;
        float terminalToCollisionOffMs, terminalToCollisionOffMaxMs;
        bool verboseLogs;
        void ProfileEntityRecords(int count) {}
        void ProfileInvalidPacket(byte opcode) { throw new Exception("invalid"); }
        float SampleArrivalTime() { return Time.unscaledTime; }
        bool HasCorpseGrace(int id) { return false; }
        EnemyState TakeCorpseGrace(int id) { throw new Exception("grace"); }
        void BeginCorpseGrace(int id, EnemyState state) { throw new Exception("missing descriptor"); }
        void DropOldestDeathDescriptor() { throw new Exception("overflow"); }
        void ReplayBossDeathShow(EnemyState state) { throw new Exception("boss"); }
        void RemoveEnemyState(int id) { enemyStates.Remove(id); }
        class SpeculativeRigidbody
        {
            public bool CollideWithOthers = true, CollideWithTileMap = true, enabled = true;
            public Vector2 Velocity;
        }
        class AIActor
        {
            public AIActor transform { get { return this; } }
            public AIActor gameObject { get { return this; } }
            public AIActor healthHaver { get { return this; } }
            public object deathEffect { get { return this; } }
            public Vector3 position = new Vector3(1, 0, 0);
            public bool IsGone;
            public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        }
        static class DrawSmoothing { public static void Clear(AIActor actor) {} }
        void HideTerminalMuleShadow(EnemyState state) {}
        private sealed partial class EnemyState
        {
            public AIActor actor = new AIActor();
            public EnemyState replica { get { return this; } }
            public EnemyState history { get { return this; } }
            public void Add(float horizontal, float vertical, float at, uint sequence) {}
            public Vector3 prev, net = new Vector3(1, 0, 0);
            public float lastPacket, positionReceivedAt, lastPoseAt, clipFps, rootTimeScale, bodyHeight;
            public int poses;
            public uint sampleSeq, positionSeq;
            public ushort wireId;
            public byte clipIndex, frameIndex, shadowSprite;
            public EnemyGunPose gunPose;
            public bool hasSampleSeq, hasPositionSeq, clientTerminal, hittable = true, engaged = true, gone, flip,
                bodyFrameRewound, beamHoldActive, visible, inactive, gunHidden, handHidden, displacerImage;
        }
        static class Quaternion { public static object identity; }
        static class SpawnManager
        {
            public static readonly List<float> positions = new List<float>();
            public static void SpawnVFX(object effect, Vector3 position, object rotation) { positions.Add(position.x); }
        }
        void CountDeathEffectMissing() { throw new Exception("missing effect"); }
        void CountDeathEffectSpawned() {}
        AIActor dyingActor;
        EtgMultiplayerPlugin port { get { return this; } }
        AIActor EnemyVfxDyingBodyFor(ushort id) { return dyingActor; }
        void NoteEnemyVfxDying(int id, AIActor actor) { dyingActor = actor; }
        Vector2? pendingPosition;
        void QueueEnemyDeathVisuals(EnemyState state, EnemyDeathDescriptor descriptor)
        {
            if (pendingPosition.HasValue) AlignDyingCorpse(state.wireId, pendingPosition.Value);
            SpawnDeathEffect(state.actor);
        }
        void ReceivePosition()
        {
            Vector2 at = new Vector2(4, 0);
            if (!AlignDyingCorpse(7, at)) pendingPosition = at;
        }
        class Delivery
        {
            public readonly List<byte[]> accepted = new List<byte[]>();
            public string order = "";
            public void Record(byte[] buffer, int offset, int length, SendResult result)
            {
                int start = offset + WireProtocol.EnvelopeSize;
                int count = length - WireProtocol.EnvelopeSize;
                if (buffer[start + 4] == StateFrameCoalesceWire.Message)
                {
                    var slices = new StateFrameCoalesceWire.CoalescedSubPacket[8];
                    int total;
                    Check(StateFrameCoalesceWire.TryUnpackSlices(buffer, start, count, slices, out total), "bad frame");
                    for (int index = 0; index < total; index++)
                        RecordInner(buffer, slices[index].Offset, slices[index].Length, result);
                }
                else RecordInner(buffer, start, count, result);
            }
            void RecordInner(byte[] buffer, int start, int size, SendResult result)
            {
                byte opcode = buffer[start + 4];
                if (opcode == 0x1d) return;
                order += opcode.ToString("X2");
                if (result != SendResult.Sent && result != SendResult.BufferConsumed) { order += "!"; return; }
                var inner = new byte[size];
                Buffer.BlockCopy(buffer, start, inner, 0, size);
                accepted.Add(inner);
            }
        }
        static int TestTerminal(int count, bool batch, bool blocked, bool shared)
        {
            var host = new EtgMultiplayerPlugin(batch);
            var lanes = new Delivery[4];
            for (int slot = 1; slot <= 3; slot++) {
                host.Seat(slot, slot, 0);
                lanes[slot] = new Delivery();
                host.T.batchResults[slot] = SendResult.Sent;
            }
            host.T.result = SendResult.Sent;
            if (blocked) host.T.rejectStateId = 2;
            host.T.observed = delegate(PeerHandle peer, byte[] bytes, int offset, int length, SendResult result) {
                lanes[peer.id].Record(bytes, offset, length, result);
            };
            var dirty = new List<KeyValuePair<int, EnemyState>>();
            for (int index = 0; index < count; index++)
                dirty.Add(new KeyValuePair<int, EnemyState>(7 + index, new EnemyState { hostSnapQuantX = 48, hostSnapFlags = 130 }));
            if (shared) host.BroadcastWorldPacket(Packet(0x1d));
            host.Publish(dirty, new List<int> { 7 }, new List<EnemyDeathDescriptor> { new EnemyDeathDescriptor { id = 7 } });
            host.FlushStateCoalescer();
            int errors = 0;
            for (int slot = 1; slot <= 3; slot++) {
                Delivery lane = lanes[slot];
                bool missed = blocked && slot == 2;
                foreach (string correction in new[] { "absent", "early", "late" }) {
                    var client = new EtgMultiplayerPlugin(false);
                    var state = new EnemyState();
                    client.enemyStates.Add(7, state);
                    SpawnManager.positions.Clear();
                    byte[] removal = null, snapshot = null;
                    foreach (byte[] inner in lane.accepted) {
                        switch (inner[4]) {
                            case MsgEnemyDeath:
                                client.ParseDeathRecords(inner);
                                Check(!client.IsEnemyTombstoned(7) && !state.actor.specRigidbody.enabled, "descriptor not burial");
                                if (correction == "early") client.ReceivePosition();
                                break;
                            case MsgEnemySnap: snapshot = inner; client.HandleEnemySnap(inner); break;
                            case MsgEnemyRemove: removal = inner; client.HandleEnemyRemove(inner); break;
                            default: throw new Exception("unexpected packet");
                        }
                    }
                    if (correction == "late") client.ReceivePosition();
                    if (snapshot != null) client.HandleEnemySnap(snapshot);
                    client.HandleEnemyRemove(removal);
                    float first = SpawnManager.positions[0];
                    Console.WriteLine("n=" + count + " batch=" + batch + " shared=" + shared + " seat=" + slot + " order=" + lane.order
                        + " correction=" + correction + " first=" + first + " end=" + state.actor.position.x);
                    if (lane.order != (missed ? "1A10!11" : "1A1011") || first != (correction == "early" ? 4 : missed ? 1 : 3)
                        || state.actor.position.x != (correction == "late" ? 4 : first) || state.poses != (missed ? 0 : 1)) errors++;
                    Check(client.IsEnemyTombstoned(7) && !client.enemyStates.ContainsKey(7) && !state.hittable && !state.engaged
                        && !state.actor.specRigidbody.enabled && !state.actor.specRigidbody.CollideWithOthers
                        && SpawnManager.positions.Count == 1, "terminal stays closed");
                }
            }
            return errors;
        }
        public static void TerminalDelivery()
        {
            int failures = TestTerminal(1, true, false, false) + TestTerminal(1, false, false, true)
                + TestTerminal(60, true, false, false) + TestTerminal(1, true, true, false);
            Check(failures == 0, "enemy terminal ordering failures=" + failures);
            Console.WriteLine("PASS enemy terminal delivery");
        }
    }
}
