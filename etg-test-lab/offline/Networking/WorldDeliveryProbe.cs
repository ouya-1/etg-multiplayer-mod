using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

namespace EtgMultiplayer
{
    internal class CompatPickupWireMap
    {
        public int ToWirePickupId(int id, bool gun) { throw new NotSupportedException(); }
        public int FromWirePickupId(int id, bool gun) { throw new NotSupportedException(); }
        public object ShadowGun(int id) { throw new NotSupportedException(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        const uint Magic = WireProtocol.Magic;
        const int MaxPeers = 3, CharacterRelaySize = 24;
        internal const byte MsgPlayerMesh = CompatBeamMeshWire.MsgPlayerMesh, MsgPlayerMeshEnds = CompatBeamMeshWire.MsgPlayerMeshEnds;
        const byte MsgPlayerState = 1, MsgEnemyDeath = 0x1A, MsgEnemyRemove = 0x11, MsgGoopOps = GoopWire.MsgGoopOps,
            MsgGoopChunk = GoopWire.MsgGoopChunk, MsgGoopBaselineBegin = GoopWire.MsgGoopBaselineBegin, MsgGoopBaselineEnd = GoopWire.MsgGoopBaselineEnd,
            MsgVitalsReport = 0x34, MsgVitalsSnapshot = 0x35, MsgBossState = 0x70, MsgRoomState = 0x74, MsgSpectrePhase = 0x81,
            MsgRunStats = 0x22, MsgCorpseState = 0x87, MsgCorpseRemove = 0x88, MsgCorpseKick = 0x89, MsgCorpseBlastFx = 0x8A,
            MsgSuperhotReport = 0xFE, MsgSuperhotState = 0xD9, MsgEnemyHitAck = 0x21, MsgPlayerShotEnds = 0x78,
            MsgBlankAck = 0x84, MsgPlayerViewport = 0x7B, MsgEnvironmentState = 0x7D, MsgEnemyStatus = 0x8B,
            MsgBossFlagProgress = 0xE9, MsgBossFlagProgressAck = 0xEA;
        static class EnemyHealthWire { public const byte Message = 0xC2; }
        static class EnemyFormWire { public const byte Message = 0xD4; }
        static class EnemyVfxWire { public const byte Message = 0xD1; }
        static class EnemySubPartsWire { public const byte Message = 0xC3; }
        static class EnemyChildAnimWire { public const byte Message = 0xC4; }
        static class EnemyChildAnimatorWire { public const byte Message = 0xD2; }
        static class EnemyChildAnimationWire { public const byte Message = 0x1D; }
        static class EnemyChildPoseWire { public const byte Message = 0xC6; }
        internal static void LogGoopOpsAreaOutOfRange(string phase, byte kind, ulong id, float ax, float ay, int length) { }
        enum FloorPacketTraceGate { Epoch, Wire, Floor, Source, Dispatch, PoseRoute }
        long envelopeSessionRejects, envChunkEpochRejectsEver, envBeginEpochRejectsEver, envEndEpochRejectsEver,
            envDeathEpochRejectsEver, envRemoveEpochRejectsEver, envSessionGoopOpRejects, wireSessionRejects,
            envChunkWireRejectsEver, envBeginWireRejectsEver, envEndWireRejectsEver, envelopeFloorRejects, envFloorRejectsChunk,
            envChunkFloorRejectsEver, envBeginFloorRejectsEver, envEndFloorRejectsEver, envFloorGoopOpRejects,
            envSrcMismatch, envSrcMismatchChunk, envChunkToDispatch;
        void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { }
        void ViewportGateRejected(string gate, string detail) { throw new NotSupportedException(); }
        void ApplyEnvelopedRemotePose(byte[] data, PeerHandle peer, WireEnvelope envelope) { throw new NotSupportedException(); }
        static bool IsCompletePacket(byte[] data) { throw new NotSupportedException(); }
        bool NegotiatedTrailSource(PeerHandle peer) { return false; }
        bool TryGetClientWorldSender(PeerHandle peer, byte type, out Peer sender) { return peers.TryGetValue(peer, out sender); }
        static void Check(bool ok, string name) { if (!ok) throw new InvalidOperationException(name); }
        static readonly Guid wireSessionId = new Guid("19770001-2026-1234-0000-000000000001");
        static readonly PeerHandle manualPeer = new PeerHandle { id = 11 };
        const uint sessionEpoch = 12, origin = 23;
        const int myFloor = 3, hostFloorCounter = 3, mySlot = 1;
        bool sessionStarted = true, IsClient = true, hosting;
        class Origin
        {
            internal uint EnvelopeBinding;
            internal void AdmitWorldEnvelope(uint binding) { EnvelopeBinding = binding; }
        }
        readonly Origin worldReplayOrigin = new Origin();
        uint currentEnvelopeBinding { get { return worldReplayOrigin.EnvelopeBinding; } }
        static byte[] Wrap(byte[] inner, uint binding = origin, uint epoch = sessionEpoch, ushort floor = myFloor)
        {
            return EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, floor, epoch, wireSessionId, binding);
        }
        bool Receive(byte[] data, PeerHandle from, int start = 0, int size = -1)
        {
            WireEnvelope envelope; byte[] owned; int count;
            if (!TryPrepareWorldEnvelope(data, start, size < 0 ? data.Length : size, coalescedUnpackScratch,
                out envelope, out owned, out count)) return false;
            Check(owned == null, "range validation must not own hot payload");
            DispatchWorldEnvelope(data, from, envelope, owned, count);
            return true;
        }
        int deliveries, profiles;
        byte[] delivered;
        Action<byte[]> duringDispatch;
        bool apply;
        void DispatchClientWorldPacket(byte[] data, PeerHandle source)
        {
            delivered = data; deliveries++;
            if (duringDispatch != null) duringDispatch(data);
            if (apply) ingressRoutes.HandleWorldPacket(new ProtocolIngressPort(this), data, source);
        }
        void HandleClientWorldPacket(byte[] data, PeerHandle source)
        {
            delivered = data; deliveries++;
            if (apply) RelayPlayerMeshPacket(data, source, data[4] == MsgPlayerMeshEnds);
        }
        struct ProtocolIngressPort : ProtocolIngressRoutes.IPort
        {
            readonly EtgMultiplayerPlugin owner;
            public ProtocolIngressPort(EtgMultiplayerPlugin plugin) { owner = plugin; }
            public bool CanBorrowEnvelopeInner(byte opcode) { return EtgMultiplayerPlugin.CanBorrowEnvelopeInner(opcode); }
            public bool ProfileEnabled { get { return true; } }
            public long ElapsedTicks { get { return 1; } }
            public void ProfileCoalescedChild(byte opcode, long ticks) { owner.profiles++; }
            public void DispatchClientWorldPacket(byte[] data, PeerHandle source) { owner.DispatchClientWorldPacket(data, source); }
            public void HandleClientWorldPacket(byte[] data, PeerHandle source) { owner.HandleClientWorldPacket(data, source); }
            public void RejectBatch() { throw new InvalidOperationException(); }
            public bool TryHandleControl(byte type, byte[] data) { return false; }
            public bool TryDownProgressAndActors(byte type, byte[] data, PeerHandle from) { return false; }
            public bool TryDownProjectilesAndEconomy(byte type, byte[] data, PeerHandle from) { return false; }
            public bool TryDownBossEffects(byte type, byte[] data) { return false; }
            public bool TryDownPlayerPresentation(byte type, byte[] data) { return false; }
            public bool TryDownSceneAndRoom(byte type, byte[] data, PeerHandle from) { return false; }
            public bool TryDownActionsAndCorpses(byte type, byte[] data, PeerHandle from) { return false; }
            public bool TryDownEnemyAndChallenge(byte type, byte[] data) { return false; }
            public bool TryDownRunAndEquipment(byte type, byte[] data, PeerHandle from)
            {
                PlayerShotOwnerLease lease;
                if (type == MsgPlayerMesh) return owner.HandlePlayerMesh(data, out lease);
                if (type == MsgGoopOps) owner.HandleGoopOps(data);
                else if (type == EnemyLaserWire.MsgEnemyLaser) owner.HandleEnemyLaser(data);
                else throw new NotSupportedException();
                return true;
            }
        }

        static class ReceiveOpcode { public const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope; public const int WorldEnvelopeSize = WireProtocol.EnvelopeSize; }
        sealed partial class DeferredPump
        {
            internal class IPort
            {
                internal EtgMultiplayerPlugin target;
                internal int DeferredDrains;
                internal bool UsesUdp, Profiling;
                internal IPort Udp, Sockets;
                internal long Ticks;
                internal double ProfileSeconds(long ticks) { return 0; }
                internal bool IsCurrentReceivedPacket(ReceivedPacket packet) { return packet.connectionToken == 4; }
                internal void HandlePacket(byte[] data, int at, int size, PeerHandle peer) { target.Receive(data, peer, at, size); }
                internal void ProfileDatagram(byte[] data, int at, int size, long start, long received) { }
                internal void ObserveHandler(double ms, byte opcode) { }
                internal void PerfFrameItem(double ms) { }
                internal void Log(string text) { throw new InvalidOperationException(text); }
            }
            long deferredQueueBytes, deferredDrainedPackets, deferredDrainedBytes;
            bool AuthorizeReceivedDatagram(IPort port, ReceivedPacket packet) { return packet.peer.Equals(manualPeer); }
            DeferredPump pendingDatagramDelay { get { return this; } }
            void RecordDeferred(double delay) { }
        }

        internal class Peer
        {
            internal PeerHandle handle;
            internal bool associatedMeshes, recoveryRequired, transportRecoveryPending;
            internal int assignedSlot;
            internal uint originBinding, highestPlayerMeshId;
        }
        internal class PlayerShotOwnerLease
        {
            internal Peer owner; internal PeerHandle host; internal object lifetime;
            internal Guid session; internal bool client; internal int slot, floor; internal uint epoch, binding;
        }
        readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        readonly Dictionary<int, PlayerShotOwnerLease> leases = new Dictionary<int, PlayerShotOwnerLease>();
        readonly object Lifetime = new object();
        bool Started { get { return sessionStarted; } }
        bool Client { get { return IsClient; } }
        bool Blocked { get { return false; } }
        int Slot { get { return IsClient ? mySlot : 0; } }
        int Floor { get { return myFloor; } }
        uint Epoch { get { return sessionEpoch; } }
        uint Binding { get { return currentEnvelopeBinding; } }
        Guid Session { get { return wireSessionId; } }
        PeerHandle Host { get { return manualPeer; } }
        Peer PeerAt(int slot) { foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer; return null; }
        bool Find(int slot, out PlayerShotOwnerLease lease) { return leases.TryGetValue(slot, out lease); }
        void Install(int slot, PlayerShotOwnerLease lease) { leases[slot] = lease; }
        void Retire(int slot, PlayerShotOwnerLease lease) { leases.Remove(slot); }
        bool TryPlayerShotOwner(int slot, int floor, uint binding, out PlayerShotOwnerLease lease)
        { return PlayerShotLeasePolicy.TryPlayerShotOwner(this, slot, floor, binding, out lease); }
        static class TeamEntryWire { internal const bool AssociationTransportReady = false; }
        readonly HashSet<ulong> endedPlayerMeshes = new HashSet<ulong>();
        readonly CompatBeamMeshReceiver receiver = new CompatBeamMeshReceiver(null, delegate { });
        CompatBeamMeshReceiver EnsureGenericBeamReceiver() { return receiver; }
        long playerMeshFramesReceived;
        CompatPickupWireMap pickupWireMap;
        CompatBeamVertex[] straightQuad;
        float SampleArrivalTime() { return 1f; }
        ulong PlayerShotKey(int slot, uint id) { return CompatBeamMeshReceiver.MakeKey(slot, id); }
        bool HandlePlayerMesh(byte[] packet, out PlayerShotOwnerLease lease) { return HandleGenericBeamMesh(packet, packet[20], out lease); }
        bool HandleRoutedPlayerMesh(CompatBeamMeshCodec.TrailPacket route, out PlayerShotOwnerLease lease) { throw new NotSupportedException(); }
        bool HandlePlayerMeshEnds(byte[] data, out PlayerShotOwnerLease lease) { throw new NotSupportedException(); }
        Action<byte[],PeerHandle> send;
        void SendTo(byte[] data, PeerHandle to) { send(data, to); }

        static class BraveTime { public static float ScaledTimeSinceStartup = 1f; }
        static class StaticReferenceManager { public static List<object> AllGoops; }
        readonly EtgMultiplayerGoopState goopState = new EtgMultiplayerGoopState();
        const int GoopBaselinePhaseIdle = 0;
        int clientGoopBaselinePhase, requests, snapshots;
        readonly HashSet<ulong> holes = new HashSet<ulong>(), witnessed = new HashSet<ulong>();
        void RequestGoopReplay(string reason) { requests++; }
        void RequestGoopBaseline(string reason) { snapshots++; }
        bool IsGoopOpApplied(ulong id) { return id <= goopState.Capture.AppliedGoopOpPrefix || witnessed.Contains(id); }
        void NoteGoopUnresolved(ulong id, bool missing) { holes.Add(id); }
        bool ApplyGoopOp(GoopOpWire op, bool replay, out bool repairable, float dwell)
        {
            repairable = false;
            if (IsGoopOpApplied(op.opId)) return false;
            holes.Remove(op.opId); witnessed.Add(op.opId);
            goopState.Capture.ObserveApplied(op.opId); goopState.Capture.FoldAppliedPrefix(witnessed);
            return true;
        }

        struct Vector3
        {
            public float x, y, z;
            public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3 { x = left.x - right.x }; }
        }
        struct Color32 { public byte r, g, b, a; }
        class Transform { public Vector3 position, lossyScale, eulerAngles; }
        class AIActor
        {
            public object CompanionOwner; public bool IsGone, IsDead; public AIActor healthHaver { get { return this; } }
            public string EnemyGuid; public Transform transform = new Transform();
        }
        class EnemyState { public AIActor actor; public int floor; }
        class Gun { public tk2dTiledSprite LaserSight; public bool LaserSightIsGreen; }
        class tk2dSpriteCollectionData { public string name = "fixture"; }
        class tk2dTiledSprite
        {
            public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
            public tk2dTiledSprite renderer { get { return this; } }
            public tk2dTiledSprite gameObject { get { return this; } }
            public Transform transform = new Transform(); public Color32 color;
            public bool enabled = true, activeInHierarchy = true, FlipX, FlipY, IsPerpendicular;
            public int spriteId; public Vector3 dimensions = new Vector3 { x = 8f, y = 1f }; public float HeightOffGround;
        }
        static class Time { public static float unscaledTime; }
        static class BossChildrenWire { internal static uint Key(string name) { return 2; } }
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        bool tombstone;
        bool IsEnemyTombstoned(int id) { return tombstone; }
        void LogBoth(string line) { }
        Func<byte[],bool> broadcast;
        bool BroadcastWorldPacket(byte[] packet) { return broadcast(packet); }

        static byte[] Mesh(int count, uint sequence, int total = 0, int start = 0)
        {
            byte[] packet = new byte[64 + 14 * count];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgPlayerMesh; packet[5] = 2; packet[6] = (byte)count; packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, 19); ProjectileWire.WriteUInt32(packet, 12, sequence);
            ProjectileWire.WriteUInt16(packet, 16, ushort.MaxValue);
            packet[20] = 3; packet[22] = 1;
            ProjectileWire.WriteUInt16(packet, 26, (ushort)(total == 0 ? count : total));
            ProjectileWire.WriteUInt16(packet, 28, (ushort)start); ProjectileWire.WriteUInt16(packet, 30, 0xE24);
            for (int vertex = 0; vertex < count; vertex++) packet[64 + 14 * vertex] = (byte)(sequence + vertex);
            packet[packet.Length - 1] = (byte)sequence;
            return packet;
        }
        static byte[] Laser(uint sequence, byte flags = 1)
        {
            return EnemyLaserWire.Encode(new EnemyLaserWire.Frame { EnemyId = 9, Flags = flags, Collection = 2,
                Sequence = sequence, Length = 8, X = sequence % 100 }, ProtocolRevision);
        }
        static byte[] Goop(uint sequence, ulong first, int count = 14, bool replay = false)
        {
            var ops = new List<GoopOpWire>(count);
            for (int index = 0; index < count; index++)
                ops.Add(new GoopOpWire { opId = first + (ulong)index, tick = 6, remainingTicks = 300,
                    kind = GoopWire.OpCircle, ax = index, bx = 1 });
            return GoopWire.BuildOps(ops, sequence, 6, replay, ProtocolRevision, null);
        }
        static byte[] Batch(byte[] first, byte[] second)
        {
            var packet = new byte[12 + first.Length + second.Length];
            StateFrameCoalesceWire.WriteHeader(packet, 0, 2);
            ProjectileWire.WriteUInt16(packet, 8, (ushort)first.Length);
            Buffer.BlockCopy(first, 0, packet, 10, first.Length);
            ProjectileWire.WriteUInt16(packet, 10 + first.Length, (ushort)second.Length);
            Buffer.BlockCopy(second, 0, packet, 12 + first.Length, second.Length);
            return Wrap(packet);
        }
        static void Match(byte[] packet, byte[] expected, string label)
        {
            Check(packet.Length == expected.Length && packet[4] == expected[4] && packet[5] == expected[5]
                && BitConverter.ToUInt32(packet, 6) == BitConverter.ToUInt32(expected, 6)
                && BitConverter.ToUInt32(packet, 12) == BitConverter.ToUInt32(expected, 12)
                && packet[packet.Length - 1] == expected[expected.Length - 1], label);
        }
        void Admission(byte[] first, byte[] second)
        {
            int before = deliveries;
            byte[] wire = Wrap(first);
            Check(!CanBorrowEnvelopeInner(first[4]), "no global scratch permission");
            Receive(wire, new PeerHandle { id = 99 });
            Receive(Wrap(first, origin, 11), manualPeer); Receive(Wrap(first, origin, sessionEpoch, 4), manualPeer);
            byte[] old = Wrap(first); old[WireProtocol.OffsetWireSessionId] ^= 1; Receive(old, manualPeer);
            Check(deliveries == before, "source/session/epoch/floor");
            byte[] bad = (byte[])first.Clone(); bad[first[4] == MsgGoopOps ? 5 : 7]--;
            Check(!Receive(Wrap(bad), manualPeer), "wrong revision");
            Array.Resize(ref bad, first.Length - 1); Buffer.BlockCopy(first, 0, bad, 0, bad.Length);
            Check(!Receive(Wrap(bad), manualPeer) && !Receive(wire, manualPeer, 0, wire.Length - 1), "truncation");
            byte[] nested = Wrap(second);
            duringDispatch = delegate(byte[] outer) {
                duringDispatch = null;
                Match(outer, first, "outer payload");
                Receive(nested, manualPeer);
                Check(!ReferenceEquals(outer, delivered), "nested loan aliases active delivery");
                Match(delivered, second, "inner payload"); Match(outer, first, "outer survives reentry");
            };
            Check(Receive(wire, manualPeer) && deliveries == before + 2, "same length reentry");
            var failure = new ApplicationException();
            byte[] interrupted = null;
            duringDispatch = delegate(byte[] data) { interrupted = data; throw failure; };
            try { Receive(wire, manualPeer); }
            catch (ApplicationException error) { Check(ReferenceEquals(error, failure), "propagate dispatch error"); }
            duringDispatch = null;
            Check(interrupted != null && Receive(nested, manualPeer), "dispatch retry");
#if !BASELINE
            Check(ReferenceEquals(interrupted, delivered), "return after failed dispatch");
#endif
            var pump = new DeferredPump();
            var port = new DeferredPump.IPort { target = this }; port.Sockets = port;
            var pool = new ReceivedPacketPool();
            int attempts = 0;
            foreach (ulong token in new ulong[] { 3, 4 })
            {
                var held = pool.Rent(wire.Length + 5);
                held.peer = manualPeer; held.offset = 5; held.count = wire.Length; held.connectionToken = token;
                Buffer.BlockCopy(wire, 0, held.buffer, 5, wire.Length);
                pump.deferredDatagrams.Enqueue(new DeferredPump.DeferredDatagram(held, 1));
                var pressure = new ReceivedPacket[33];
                for (int index = 0; index < pressure.Length; index++) {
                    pressure[index] = pool.Rent(wire.Length + 5);
                    Check(pressure[index].buffer != held.buffer, "deferred storage is owned");
                }
                foreach (var item in pressure) item.Release();
                Receive(nested, manualPeer);
                int mark = deliveries; ReceivedPacket drained = null;
                bool ok = pump.DrainDeferredDatagram(port, ref drained, ref attempts);
                Check(ok == (token == 4) && deliveries == mark + (ok ? 1 : 0) && drained == held, "deferred generation");
                if (ok) Match(delivered, first, "deferred payload");
                drained.Release();
            }
            Check(attempts == 2 && pump.deferredDatagrams.Count == 0, "deferred attempts");
        }
        void Batches()
        {
            byte[] first = Mesh(4, 2), second = Laser(4), wire = Batch(first, second);
            Check(!Receive(Batch(Goop(1, 1), second), manualPeer), "event lane not coalescible");
            int before = deliveries, profileBefore = profiles;
            duringDispatch = delegate(byte[] outer) {
                duringDispatch = null; Match(outer, first, "coalesced first");
                Receive(Wrap(Mesh(4, 7)), manualPeer);
                Match(outer, first, "batch survives same size receive");
            };
            Check(Receive(wire, manualPeer) && deliveries == before + 3 && profiles == profileBefore + 2, "batch children");
            Match(delivered, second, "coalesced second");
#if !BASELINE
            var nested = Batch(Laser(7), Mesh(4, 8));
            ProjectileWire.WriteUInt32(nested, WireProtocol.OffsetOriginBinding, 77);
            duringDispatch = delegate(byte[] outer) {
                duringDispatch = null;
                Receive(nested, manualPeer);
                Match(outer, first, "batch within batch");
                Check(currentEnvelopeBinding == origin, "restore enclosing origin before sibling");
            };
            before = deliveries;
            Check(Receive(wire, manualPeer) && deliveries == before + 4, "nested batches preserve slices");
            Match(delivered, second, "sibling after nested batch");
#endif
            first[7]--; before = deliveries;
            Check(Receive(Batch(first, second), manualPeer) && deliveries == before + 1, "invalid child skipped");
            Match(delivered, second, "valid sibling");
            var host = new EtgMultiplayerPlugin { IsClient = false };
            host.peers.Add(manualPeer, new Peer { assignedSlot = 2 });
            foreach (var input in new byte[][] { Wrap(Mesh(4, 1)), wire, Wrap(Mesh(72, 1)) }) {
                host.Receive(input, manualPeer); byte[] held = host.delivered;
                host.Receive(input, manualPeer);
                Check(!ReferenceEquals(held, host.delivered), "upstream is not a loan");
            }
        }
        void Held()
        {
            var straight = Mesh(4, 1); Array.Resize(ref straight, CompatBeamMeshWire.StraightBytes);
            straight[20] = CompatBeamMeshWire.StraightBeamKind; straight[6] = 1;
            var impact = Mesh(4, 1); Array.Resize(ref impact, CompatBeamMeshWire.ImpactSize);
            impact[20] = CompatBeamMeshWire.ImpactKind; impact[16] = 3; impact[17] = 0;
            impact[120] = 1; impact[121] = 1; impact[124] = 2; impact[128] = 1;
            foreach (var independent in new byte[][] { straight, impact, Goop(2, 1, 14, true) }) {
                var wire = Wrap(independent);
                Check(Receive(wire, manualPeer), "held shape"); byte[] prior = delivered;
                Check(Receive(wire, manualPeer) && prior != delivered, "special and replay stay owned");
            }
            var held = Mesh(4, 1);
            DeliverWorldInner(null, manualPeer, 0, held.Length, held[4], held);
            Check(delivered == held, "already owned path");
            Receive(Wrap(Mesh(4, 3)), manualPeer);
            Check(held[12] == 1, "retry keeps independent content");
        }
        void MeshFlow()
        {
            apply = true;
            peers.Add(manualPeer, new Peer { handle = manualPeer, assignedSlot = 2, originBinding = origin });
            var invalid = Mesh(4, 1); invalid[5] = mySlot;
            Receive(Wrap(invalid), manualPeer); invalid[5] = 3; Receive(Wrap(invalid), manualPeer);
            Receive(Wrap(Mesh(4, 1), origin + 1), manualPeer);
            invalid[5] = 2; invalid[54] = 32; Receive(Wrap(invalid), manualPeer);
            Check(receiver.ActiveCount == 0 && leases.Count == 0, "wrong seat/binding/layer rejected");
            Receive(Wrap(Mesh(72, 1, 76)), manualPeer);
            Check(receiver.PendingCount == 1, "first chunk pending");
            byte[] other = Mesh(72, 7); other[5] = mySlot; Receive(Wrap(other), manualPeer);
            Receive(Wrap(Mesh(4, 1, 76, 72)), manualPeer);
            CompatBeamMeshFrame active;
            Check(receiver.TryGetActiveFrame(2, 19, out active) && active.VertexCount == 76
                && active.Vertices[71].X == 72f / 64f && active.Vertices[75].A == 1, "owned reassembly");
            Receive(Batch(Mesh(4, 2), Laser(1)), manualPeer);
            Check(receiver.TryGetActiveFrame(2, 19, out active) && active.VertexCount == 4 && active.Vertices[3].A == 2
                && laserState.enemyLaserReceived == 1, "batch handlers");
            endedPlayerMeshes.Add(PlayerShotKey(2, 19)); receiver.EndBeam(2, 19);
            Receive(Wrap(Mesh(4, 3)), manualPeer);
            Check(receiver.ActiveCount == 0, "late fragment after End");
            var end = new byte[12]; ProjectileWire.WriteUInt32(end, 0, Magic);
            end[4] = MsgPlayerMeshEnds; end[5] = 2; end[6] = 1; end[7] = ProtocolRevision; end[8] = 19;
            apply = false; Receive(Wrap(end), manualPeer); byte[] ownedEnd = delivered;
            Receive(Wrap(end), manualPeer); Check(ownedEnd != delivered && ownedEnd[8] == 19, "independent End");

            var host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, apply = true };
            host.peers.Add(manualPeer, new Peer { handle = manualPeer, assignedSlot = 2, originBinding = origin });
            for (int id = 12; id <= 13; id++) {
                var handle = new PeerHandle { id = id };
                host.peers.Add(handle, new Peer { handle = handle, assignedSlot = id - 11 });
            }
            int targets = 0;
            host.send = delegate(byte[] frame, PeerHandle target) {
                WireEnvelope envelope; string error;
                Check(!target.Equals(manualPeer) && EnvelopeCodec.TryRead(frame, frame.Length, out envelope, out error)
                    && envelope.OriginBindingId == origin && frame[envelope.InnerOffset + 5] == 2, "authoritative relay identity");
                var held = host.RentPacketBuffer(120);
                var nested = EnvelopeCodec.RentForSend(held, WireProtocol.ScopeFloor, myFloor, sessionEpoch, wireSessionId, origin);
                Check(!ReferenceEquals(frame, nested) && frame[WireProtocol.EnvelopeSize + 5] == 2, "relay active across targets");
                EnvelopeCodec.ReturnAfterSend(nested); host.ReturnPacketBuffer(held); targets++;
            };
            var upstream = Mesh(4, 1); upstream[5] = 3;
            host.Receive(Wrap(upstream), manualPeer); byte[] retained = host.delivered;
            host.Receive(Wrap(Mesh(4, 2)), manualPeer);
            Check(targets == 4 && retained[5] == 3 && retained != host.delivered, "relay preserves original");
        }
        void GoopFlow()
        {
            apply = true;
            var bad = Goop(1, 1); bad[16 + 22] = GoopWire.OpAddCell; ProjectileWire.WriteSingle(bad, 16 + 23, 1e9f);
            Check(!Receive(Wrap(bad), manualPeer), "goop area rejected");
            var full = Wrap(Goop(10, 1)); Receive(full, manualPeer); Receive(full, manualPeer);
            Receive(Wrap(Goop(11, 16)), manualPeer);
            var queue = goopState.pendingGoopOps;
            Check(queue.Count == 28 && goopState.goopStaleDatagramDrops == 1 && queue.Peek().op.opId == 1, "owned live ops");
            while (queue.Count > 0) DrainReceivedGoopOps();
            Check(requests == 1 && holes.SetEquals(new ulong[] { 15 }) && goopState.goopGapDetected == 1
                && goopState.Capture.AppliedGoopOpPrefix == 14, "true gap");
            var repair = Wrap(Goop(4, 15, 1, true)); Receive(repair, manualPeer);
            Check(queue.Count == 1 && queue.Peek().replay, "older replay queued");
            DrainReceivedGoopOps(); Receive(repair, manualPeer); DrainReceivedGoopOps();
            Check(holes.Count == 0 && goopState.Capture.AppliedGoopOpPrefix == 29 && goopState.goopOpsApplied == 29
                && goopState.goopOpsSkipped == 1 && snapshots == 0, "gap closes once");
            for (uint sequence = 12; sequence < 68; sequence++) Receive(Wrap(Goop(sequence, 30 + (sequence - 12) * 14)), manualPeer);
            DrainReceivedGoopOps();
            Check(goopState.Capture.SnapshotRequired && snapshots == 1 && queue.Count == GoopJournalCapacity
                && queue.Peek().op.opId == 46, "saturation requests snapshot");
        }
        EnemyLaserWire.Replay.Entry Current()
        {
#if BASELINE
            foreach (var pair in laserState.enemyLaserReplay.Entries) return pair.Value;
#else
            foreach (var entry in laserState.enemyLaserReplay) return entry;
#endif
            throw new InvalidOperationException("missing replay");
        }
        void LaserFlow()
        {
            apply = true; Time.unscaledTime = 0;
            var defaults = new EnemyLaserWire.Frame { Sequence = 1 };
            var end = EnemyLaserWire.Encode(defaults, ProtocolRevision);
            EnemyLaserWire.Frame decoded;
            Check(EnemyLaserWire.TryRead(end, ProtocolRevision, out decoded) && decoded.Width == 1
                && decoded.ScaleX == 1 && decoded.ScaleY == 1 && decoded.R == 255 && decoded.G == 255
                && decoded.B == 255 && decoded.A == 255 && decoded.Flags == 0 && decoded.Collection == 0, "default End fields");
            defaults.ScaleX = defaults.ScaleY = 0; defaults.R = defaults.G = defaults.B = defaults.A = 0;
            Check(EnemyLaserWire.TryRead(EnemyLaserWire.Encode(defaults, ProtocolRevision), ProtocolRevision, out decoded)
                && decoded.ScaleX == 0 && decoded.ScaleY == 0 && decoded.R == 0 && decoded.G == 0 && decoded.B == 0 && decoded.A == 0,
                "explicit zero is not a default");
            defaults.Width = 0;
            Check(EnemyLaserWire.Encode(defaults, ProtocolRevision) == null, "explicit zero width rejected");
            var full = new EnemyLaserWire.Replay();
            Check(Scan(full) == 0, "empty replay");
            var sample = new EnemyLaserWire.Frame { Sequence = 2, Flags = 1, Collection = 7 };
            for (ushort id = 0; id < 512; id++) {
                sample.EnemyId = id;
                Check(full.Accept(sample, 1, false), "capacity admission");
                if (id == 3) Check(Scan(full) == 10, "four distinct owners");
            }
            sample.EnemyId = 512;
            Check(!full.Accept(sample, 1, false), "capacity overflow");
            sample.EnemyId = 0; sample.Sequence = 1;
            Check(!full.Accept(sample, 2, false), "old at capacity");
            sample.Sequence = 3; sample.Flags = 0;
            Check(!full.Accept(sample, 2, true) && full.Accept(sample, 3, false), "tombstone and End at capacity");
            sample.Flags = 1; sample.Sequence = 2;
            Check(!full.Accept(sample, 4, false) && full.Count == 512 && Scan(full) == 131328, "End fence keeps full ledger");
            Receive(Wrap(Laser(2)), manualPeer);
            var previous = Current();
            Check(EnemyLaserWire.CanDraw(previous.Frame, 0, 0.35f, true, false, true)
                && !EnemyLaserWire.CanDraw(previous.Frame, 0, 0.351f, true, false, true)
                && !EnemyLaserWire.CanDraw(previous.Frame, 0, 0, true, true, true)
                && !EnemyLaserWire.CanDraw(previous.Frame, 0, 0, true, false, false), "timeout and visibility");
            Time.unscaledTime = 1; Receive(Wrap(Laser(1)), manualPeer); Receive(Wrap(Laser(2, 0)), manualPeer);
            tombstone = true; Receive(Wrap(Laser(3)), manualPeer); tombstone = false;
            Check(laserState.enemyLaserRejected == 3 && Current().Frame.X == 2 && Current().ReceivedAt == 0, "rejection neither mutates nor refreshes");
            Receive(Wrap(Laser(3, 0)), manualPeer); Receive(Wrap(Laser(2)), manualPeer);
            Check(previous.Frame.X == 2 && previous.Frame.Flags == 1 && previous.Sequence == 2 && previous.ReceivedAt == 0
                && Current().Frame.Flags == 0 && Current().Sequence == 3, "previous frame and End fence");
            laserState.enemyLaserReplay.Clear(); Receive(Wrap(Laser(uint.MaxValue)), manualPeer); Receive(Wrap(Laser(1)), manualPeer);
            Check(Current().Sequence == 1, "floor reset and wrap");
            var host = new EtgMultiplayerPlugin { IsClient = false, hosting = true };
            var actor = new AIActor(); var gun = new Gun { LaserSight = new tk2dTiledSprite() };
            host.enemyStates.Add(9, new EnemyState { actor = actor, floor = myFloor });
            var coalescer = new StateFrameCoalescer();
            host.broadcast = delegate(byte[] packet) {
                return coalescer.TryEnqueue(manualPeer, packet, 0, packet.Length, myFloor, sessionEpoch, wireSessionId, origin, null);
            };
            host.CaptureEnemyLaser(9, actor, gun);
            var state = host.hostEnemyLasers[9]; var saved = state.last;
            Check(saved.Sequence == 1 && saved.Length == 8 && state.sentAt == 1, "begin");
            gun.LaserSight.dimensions.x = 13;
            Time.unscaledTime = 1.01f; host.CaptureEnemyLaser(9, actor, gun);
            Check(host.laserState.enemyLaserSent == 1, "unchanged sample interval");
            Time.unscaledTime = 1.1f; host.CaptureEnemyLaser(9, actor, gun);
            Check(saved.Length == 8 && state.last.Length == 13 && state.last.Sequence == 2, "prior host sample");
            bool flushed = false;
            coalescer.FlushFrame(delegate(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int at, int size) {
                var slices = new StateFrameCoalesceWire.CoalescedSubPacket[2]; WireEnvelope env; int count;
                Check(WorldEnvelopeReceiver.Read(buffer, at, size, slices, out env, out count) == WorldEnvelopeStatus.Complete
                    && count == 2 && BitConverter.ToSingle(buffer, slices[0].Offset + 36) == 8
                    && BitConverter.ToSingle(buffer, slices[1].Offset + 36) == 13, "queued sends retain independent content");
                flushed = true; return SendResult.Sent;
            }, null, null);
            Check(flushed, "coalescer flush");
            host.broadcast = delegate { return false; };
            gun.LaserSight.enabled = false; Time.unscaledTime = 1.11f; host.CaptureEnemyLaser(9, actor, gun);
            Check(state.last.Sequence == 2 && state.last.Flags == 1 && state.last.Length == 13 && state.sentAt == 1.1f
                && state.source == gun.LaserSight && host.laserState.enemyLaserSent == 2 && host.laserState.enemyLaserBegins == 1,
                "failed send preserves last, edge and timestamp");
            host.broadcast = delegate(byte[] packet) {
                Check(packet[5] == 0 && EnemyLaserWire.Valid(packet, ProtocolRevision) && BitConverter.ToSingle(packet, 40) == 1
                    && packet[59] == 255, "End defaults"); return true;
            };
            host.CaptureEnemyLaser(9, actor, gun);
            Check(state.last.Sequence == 4 && state.last.Flags == 0, "retry failed edge immediately");
            Time.unscaledTime = 1.5f; host.CaptureEnemyLaser(9, actor, gun);
            Time.unscaledTime = 1.9f; host.CaptureEnemyLaser(9, actor, gun);
            Check(state.last.Sequence == 5 && host.laserState.enemyLaserSent == 4, "End replay and cutoff");
            gun.LaserSight.enabled = true; gun.LaserSight.dimensions.y = 0;
            host.CaptureEnemyLaser(9, actor, gun);
            Check(state.last.Sequence == 5 && state.sentAt == 1.5f, "invalid frame cannot publish");
            gun.LaserSight.dimensions.y = 1; var other = new AIActor();
            host.enemyStates.Add(10, new EnemyState { actor = other, floor = myFloor });
            host.broadcast = delegate(byte[] outer) {
                host.broadcast = delegate(byte[] inner) {
                    Check(inner != outer && BitConverter.ToUInt16(inner, 12) == 10, "nested send isolation"); return true;
                };
                host.CaptureEnemyLaser(10, other, gun);
                Check(BitConverter.ToUInt16(outer, 12) == 9, "outer send intact"); return true;
            };
            host.CaptureEnemyLaser(9, actor, gun);
            Check(host.hostEnemyLasers[10].last.EnemyId == 10 && state.last.EnemyId == 9, "nested host state");
        }
        static int Scan(EnemyLaserWire.Replay replay)
        {
            int sum = 0;
#if BASELINE
            foreach (var pair in replay.Entries) sum += pair.Key + 1;
#else
            foreach (var entry in replay) sum += entry.Frame.EnemyId + 1;
#endif
            return sum;
        }
        public static void Behavior()
        {
            Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 414, "wire version");
            var port = new EtgMultiplayerPlugin();
            foreach (int vertices in new int[] { 4, 72 }) port.Admission(Mesh(vertices, 1), Mesh(vertices, 2));
            port.Admission(Goop(1, 1), Goop(2, 15)); port.Admission(Laser(1), Laser(2));
            port.Held(); port.Batches();
            new EtgMultiplayerPlugin().MeshFlow(); new EtgMultiplayerPlugin().GoopFlow(); new EtgMultiplayerPlugin().LaserFlow();
        }
        const int rounds = 5, groupSize = 128;
        static long sink;
        static bool nonzero;
        static void Sample(string label, int iterations, Func<int> step, int original)
        {
            int groups = iterations / groupSize;
            Check(groups * groupSize == iterations, "sample count");
            var ticks = new long[groups * rounds]; var bytes = new long[rounds];
            for (int warm = 0; warm < 1024; warm++) sink += step();
            for (int trial = 0; trial < rounds; trial++) {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long total = 0;
                for (int group = 0; group < groups; group++) {
                    long start = Stopwatch.GetTimestamp();
                    for (int index = 0; index < groupSize; index++) total += step();
                    ticks[trial * groups + group] = Stopwatch.GetTimestamp() - start;
                }
                bytes[trial] = GC.GetAllocatedBytesForCurrentThread() - before;
                sink += total;
#if BASELINE
                if (bytes[trial] != (long)original * iterations) nonzero = true;
#else
                if (bytes[trial] != 0) nonzero = true;
#endif
            }
            string raw = string.Join(",", bytes);
            Array.Sort(ticks); Array.Sort(bytes);
            double factor = 1e9 / Stopwatch.Frequency / groupSize;
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2}\t{3:F2}\t{4:F2}\t{5:F2}",
                label, iterations, raw, (double)bytes[rounds/2]/iterations, ticks[ticks.Length/2]*factor,
                ticks[(ticks.Length * 99 - 1) / 100]*factor));
            if (label == "empty" && nonzero) throw new InvalidOperationException("invalid empty control");
        }
        void Delivery(string label, byte[] wire, int original, int count = 1)
        {
            Sample(label, 16000, delegate {
                int mark = deliveries;
                Check(Receive(wire, manualPeer) && deliveries == mark + count, "real delivery");
                return delivered.Length + delivered[4];
            }, original);
        }
        public static void Measure()
        {
            Console.WriteLine("case\titerations/round\traw_thread_bytes[5]\tmedian_B/op\tp50_ns/op(128-op groups)\tp99_ns/op(128-op groups)");
            Sample("empty", 160000, delegate { return 1; }, 0);
            var client = new EtgMultiplayerPlugin();
            client.Delivery("mesh_4", Wrap(Mesh(4, 1)), 144);
            client.Delivery("mesh_72", Wrap(Mesh(72, 1)), 1096);
            client.Delivery("goop_14", Wrap(Goop(1, 1)), 656);
            client.Delivery("laser_delivery", Wrap(Laser(1)), 88);
            client.Delivery("batch_mesh4_laser", Batch(Mesh(4, 1), Laser(1)), 232, 2);
            var packet = Laser(1);
            client.HandleEnemyLaser(packet);
            uint sequence = 1;
            Sample("laser_read_accept", 32000, delegate {
                ProjectileWire.WriteUInt32(packet, 8, ++sequence);
                client.HandleEnemyLaser(packet);
                Check(client.laserState.enemyLaserReceived == sequence, "lost laser update");
                return client.laserState.enemyLaserReplay.Count;
            }, 104);
            var replay = new EnemyLaserWire.Replay();
            foreach (int size in new int[] { 0, 1, 4, 512 }) {
                for (ushort id = (ushort)replay.Count; id < size; id++)
                    Check(replay.Accept(new EnemyLaserWire.Frame { EnemyId = id, Sequence = 1, Flags = 1, Collection = 2 }, 0, false), "scan population");
                int expected = size * (size + 1) / 2;
                Sample("laser_scan_" + size, 64000, delegate {
                    int sum = Scan(replay);
                    Check(sum == expected && replay.Count == size, "scan coverage"); return sum;
                }, size == 0 ? 0 : 56);
            }
            var frame = client.Current().Frame;
            byte[] encoded = null;
#if !BASELINE
            var slot = new PoseBufferSlot(EnemyLaserWire.PacketSize);
#endif
            Sample("laser_encode", 32000, delegate {
#if BASELINE
                encoded = EnemyLaserWire.Encode(frame, ProtocolRevision);
                return encoded.Length;
#else
                encoded = slot.Rent(EnemyLaserWire.PacketSize);
                try { Check(EnemyLaserWire.EncodeInto(frame, ProtocolRevision, encoded) == encoded, "encode"); return encoded.Length; }
                finally { slot.Return(encoded); }
#endif
            }, 88);
            var sender = new EtgMultiplayerPlugin { hosting = true, IsClient = false };
            var actor = new AIActor(); var gun = new Gun { LaserSight = new tk2dTiledSprite() };
            sender.enemyStates.Add(9, new EnemyState { actor = actor, floor = myFloor });
            sender.broadcast = delegate(byte[] data) { encoded = data; return true; };
            Sample("laser_capture_send", 32000, delegate {
                Time.unscaledTime += 0.1f;
                int mark = sender.laserState.enemyLaserSent;
                sender.CaptureEnemyLaser(9, actor, gun);
                Check(sender.laserState.enemyLaserSent == mark + 1, "sample skipped");
                return encoded[4];
            }, 160);
            var goop = new EtgMultiplayerPlugin { apply = true }; var live = Wrap(Goop(1, 1));
            sequence = 0;
            Sample("goop_14_enqueue", 16000, delegate {
                ProjectileWire.WriteUInt32(live, WireProtocol.EnvelopeSize + 6, ++sequence);
                goop.Receive(live, manualPeer);
                var queue = goop.goopState.pendingGoopOps;
                Check(queue.Count == 14 && queue.Peek().op.opId == 1, "live queue");
                queue.Clear(); return goop.delivered.Length;
            }, 656);
            GC.KeepAlive(sink);
            Check(!nonzero, "unexpected allocation; inspect raw rounds");
        }
    }
}
