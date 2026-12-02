using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;

namespace EtgMultiplayer
{
#if BIRTH_ONLY
    internal class BirthLayoutRunner { public static int Main() { return EtgMultiplayerPlugin.CheckBirth(); } }
    public partial class EtgMultiplayerPlugin
    {
        public static int CheckBirth()
        {
            if (Main(new string[0]) != 0) return 1;
            var host = new EtgMultiplayerPlugin(); host.ResetHarness();
            for (uint i = 1; i <= 24; i++) host.AddBatchMember(i, 770);
            if (!host.FlushBirthGroupBatch(false) || host.sentPackets.Count != 3) return 1;
            var full = host.sentPackets[0]; var tail = host.sentPackets[1]; var seal = host.sentPackets[2];
            uint key; int total;
            if (full.Length != 1160 || tail.Length != 120 || full[6] != 22 || tail[6] != 2
                || BitConverter.ToUInt32(full,8) != 1 || BitConverter.ToUInt32(tail,8) != 2
                || BitConverter.ToUInt32(full,12) != 770 || BitConverter.ToUInt32(tail,12) != 770
                || host.birthGroupMembersSent != 24 || host.birthGroupBytesSent != full.Length+tail.Length+seal.Length
                || !BirthGroupPolicy.TryDecodeSeal(seal,ProtocolRevision,out key,out total) || key!=770 || total!=24) return 1;
            Console.WriteLine("PASS unchanged birth full=1160 tail=120 seal=16 records=24 sequences=1,2"); return 0;
        }
    }
#else
    // The extracted probe hooks keep their original RealPlayProbe receiver type.
    internal partial class RealPlayProbe
    {
        private static RealPlayProbe instance;
        private const int MotionMaximumStates = 256, MotionWorldPacketPhase = 1, MotionWorldChannel = 1;
        private readonly List<uint> motion = new List<uint>(), cases = new List<uint>();
        private readonly Dictionary<uint,uint> states = new Dictionary<uint,uint>();
        private int caseEventDrops;
        private bool MotionReady() { return true; }
        private bool CaseDiagnosticsActive { get { return true; } }
        private object MotionField(object plugin,string name) { return states; }
        private void MotionFailure(Exception e) { throw e; }
        private void RecordProjectileMotion(int phase,int channel,object state,object shot,uint sequence) { motion.Add((uint)state); }
        private void RecordCaseEvent(uint id,int stage,int wave,int ordinal) { cases.Add(id); }
        private static class EtgMultiplayerPlugin { internal static object Instance; }
        internal static void Replay(byte[] packet, uint[] expected)
        {
            instance = new RealPlayProbe(); foreach (uint id in expected) instance.states[id]=id;
            ProjectileMotionWorldPacket(packet); instance.RecordCasePacket(packet,1);
            if (instance.caseEventDrops != 0 || !expected.SequenceEqual(instance.cases) || !expected.SequenceEqual(instance.motion))
                throw new Exception("Observer misread records");
        }
    }
    internal partial class WriterFixture
    {
        private sealed class NetworkProjectile { public uint id,sourceMillis; public int owner,damageTypes; public byte kind, flags,module,variant; public ushort template,spriteId; public float damage,angle,stoppingTrailLifetime; public Pair position,velocity,scale; }
        private struct Pair { public float x,y; public Pair(float x,float y) { this.x=x; this.y=y; } }
        private static class Mathf { public static float Repeat(float a,float b) { return a - (float)Math.Floor(a/b)*b; } }
        private static class PerfArms { public static bool Candidate(string name) { return false; } }
        private const int ProjectileHeaderSize=16,ProjectileRecordSize=52,ProjectileSourceOffset=12,MaxProjectileSnapshotRecords=22;
        private const byte MsgProjectileSnapshot=0x30,ProtocolRevision=255;
        private const uint Magic=0x4D475445; private uint projectileSequence;
#if PROJECTILE_REUSE
        private readonly byte[][] projectileChunks = new byte[23][];
        private readonly byte[][] packedProjectileChunks = new byte[291][];
        private readonly bool IsClient = false;
        private sealed class ResetFrame { public int phase; }
        private sealed class ResetPlan { public bool worldStarted = true; public readonly ResetFrame frame = new ResetFrame(); }
        private ResetPlan gunSoulReset;
        private byte[] published;
        private bool BroadcastWorldPacket(byte[] packet) { published = packet; return true; }
#else
        private readonly byte[][] perfArmsProjectileChunks = new byte[23][];
        private byte[] published;
        private void BroadcastWorldPacket(byte[] p) { published=p; }
#endif
        internal static byte[] Exercise(int mask, int count = 22)
        {
            var f=new WriterFixture(); var states=new List<NetworkProjectile>();
            for (int i=1;i<=count;i++) {
                float[] v=Enumerable.Range(0,13).Select(col=>(float)(((mask>>col)&1)*i)).ToArray();
                states.Add(new NetworkProjectile {id=(uint)(v[0]+1),owner=(int)v[1],template=(ushort)v[2],position=new Pair(v[3],v[4]),
                    velocity=new Pair(v[5],v[6]),damage=v[7],damageTypes=(int)v[8],spriteId=(ushort)v[9],scale=new Pair(v[10],v[11]),stoppingTrailLifetime=v[12]});
            }
            f.BroadcastProjectileChunk(states,0,count,330); byte[] first=f.published; byte[] saved=(byte[])first.Clone();
            var alloc=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            for(int i=0;i<40;i++) f.BroadcastProjectileChunk(states,0,count,330);
            long from=alloc(); for(int i=0;i<4000;i++) f.BroadcastProjectileChunk(states,0,count,330); long allocated=alloc()-from;
#if PROJECTILE_REUSE
            if (allocated != 0 || !ReferenceEquals(first, f.published)) throw new Exception("warm writer scratch reuse: " + allocated);
            f.gunSoulReset = new ResetPlan();
            f.BroadcastProjectileChunk(states, 0, count, 900);
            byte[] deferred = f.published, deferredCopy = (byte[])deferred.Clone();
            f.BroadcastProjectileChunk(states, 0, count, 901);
            if (!deferred.SequenceEqual(deferredCopy) || ReferenceEquals(deferred, f.published)) throw new Exception("deferred writer ownership");
#else
            if (allocated / 4000 > f.published.Length + 64 || !first.SequenceEqual(saved) || ReferenceEquals(first,f.published)) throw new Exception("writer packet-only allocation/ownership: "+allocated);
#endif
            Console.WriteLine("WRITER n={0} mask={1:X} bytes={2} allocated={3}",count,mask, f.published.Length,allocated/4000);
#if SHORT_RECORDS
            if ((f.published[6] >= 128) != (count >= 4 && mask != 0x1fff)) throw new Exception("wrong writer mode");
#endif
            RealPlayProbe.Replay(saved,states.Select(s=>s.id).ToArray());
            return saved;
        }
    }
#if !CURRENT_SHOT_FIXTURE
    // Render sink only; this fixture measures records, not Unity sprite meshes.
    internal sealed class ReplaySpriteMesh { public void Apply(UnityEngine.tk2dBaseSprite sprite, bool flip) { } }
#endif
    internal class ShotLayoutRunner { public static int Main() { return EtgMultiplayerPlugin.CheckShotLayout(); } }
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerState = 1, MsgProjectileSnapshot = 0x30, MsgGoopOps = 0x48,
            MsgGoopBaselineBegin = 0x4D, MsgGoopChunk = 0x4E, MsgGoopBaselineEnd = 0x4F, MsgPlayerViewport = 0x7B, MsgEnemyDeath = 0x1A;
        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope, MsgEnemyRemove = 0x11;
#if CURRENT_SHOT_FIXTURE
        private readonly byte[][] envelopeBorrowBuffers = new byte[WireProtocol.MaxInnerPayload + 1][];
        private readonly StateFrameCoalesceWire.CoalescedSubPacket[] coalescedUnpackScratch =
            new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets];
        private bool TryGetClientWorldSender(PeerHandle source, byte opcode, out Peer connection)
        { throw new Exception("unexpected coalesced sender lookup"); }
        private void DispatchStateCoalescedBatch(byte[] packet, PeerHandle source, bool isClient, int count)
        { throw new Exception("unexpected coalesced dispatch"); }
#else
        private float replicaPresentationTime = -1f;
        private readonly Dictionary<int,RemoteGunVisual> remoteSecondaryGunVisuals = new Dictionary<int,RemoteGunVisual>();
#endif
        private const int ProjectileRecordSize = 52;
        private long envelopeRejects, envelopeSessionRejects, wireSessionRejects, envelopeFloorRejects, envSrcMismatch,
            envChunkEpochRejectsEver, envBeginEpochRejectsEver, envEndEpochRejectsEver, envDeathEpochRejectsEver,
            envRemoveEpochRejectsEver, envSessionGoopOpRejects, envChunkWireRejectsEver, envBeginWireRejectsEver,
            envEndWireRejectsEver, envFloorRejectsChunk, envChunkFloorRejectsEver, envBeginFloorRejectsEver,
            envEndFloorRejectsEver, envFloorGoopOpRejects, envSrcMismatchChunk, envChunkToDispatch;
        private enum FloorPacketTraceGate { Epoch, Wire, Floor, Source, PoseRoute, Dispatch }
        private static bool IsWorldPayload(byte type) { return type == 0x30 || type == 0x77 || type == 0x78; }
        private static bool IsCompletePacket(byte[] p) // only non-projectile fallback needed by extracted world gate
        { return p.Length >= 8 && (p[4] == 0x77 || p[4] == 0x78) && IsCompletePlayerShotPacket(p, p[4] == 0x78); }
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { }
        private void ProfileInvalidPacket(byte type) { }
        private void ViewportGateRejected(string name, string detail) { throw new Exception(name); }
        private void ApplyEnvelopedRemotePose(byte[] p, PeerHandle source, WireEnvelope e) { throw new Exception("unexpected pose"); }
        private byte[] receivedInner;
        private void HandleWorldPacket(byte[] p, PeerHandle source)
        {
            receivedInner = p;
            if (p[4] == MsgPlayerShots) HandlePlayerShots(p);
        }
        private void HandleClientWorldPacket(byte[] p, PeerHandle source)
        {
            receivedInner = p;
            if (p[4] == MsgPlayerShots) RelayPlayerShotPacket(p, source, false);
        }
        private void ReceiveShot(byte[] d, PeerHandle source)
        { receivedInner = null; if (IsCompleteWorldEnvelope(d)) HandleWorldEnvelope(d, source); }

        private static byte[] Sample(byte type, int count, int varying, uint seq)
        {
            int h = type == 0x30 ? 16 : 24;
            byte[] p = new byte[h + count * 52];
            ProjectileWire.WriteUInt32(p, 0, Magic); p[4] = type; p[6] = (byte)count;
            p[5] = type == 0x30 ? ProtocolRevision : (byte)1;
            p[7] = type == 0x77 ? ProtocolRevision : (byte)0;
            ProjectileWire.WriteUInt32(p, 8, seq);
            ProjectileWire.WriteUInt32(p, 12, type == 0x30 ? seq * 133u : 4u);
            if (type == 0x77) { ProjectileWire.WriteUInt32(p, 16, 11); ProjectileWire.WriteUInt32(p, 20, seq * 133u); }
            for (int i = 0; i < count; i++)
                for (int col = 0; col < 13; col++)
                {
                    // Raw bit-pattern oracle (including signed zero, subnormal and distinct NaN payloads).
                    uint value = (col % 3 == 0 ? 0x80000000u : col % 3 == 1 ? 0x7fc00000u : 0u) + (uint)col;
                    if ((varying & (1 << col)) != 0 && i != 0) value ^= unchecked((uint)i * 0x9e3779b9u + seq);
                    ProjectileWire.WriteUInt32(p, h + i * 52 + 4 * col, value);
                }
            return p;
        }
        private static byte[] Encode(byte[] p)
        {
#if SHORT_RECORDS
            return ProjectileWire.PackRecords(p, p[4] == 0x77 ? 24 : 16);
#else
            return p;
#endif
        }
        private byte[] Datagram(byte[] inner)
        { return EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, 4, sessionEpoch, wireSessionId, 11); }
        private static void BitsAndGates()
        {
            EtgMultiplayerPlugin target = Client(2);
            foreach (byte type in new byte[] { 0x30, 0x77 })
            {
                int head = type == 0x77 ? 24 : 16, max = type == 0x77 ? 20 : 22;
                for (int n = 1; n <= max; n++)
                {
                    int[] masks = { 0, 0x1fff, 1, 0x1555, 0x11fe, 0x0aaa };
                    foreach (int m in masks.Concat(Enumerable.Range(0, 13).Select(i => 1 << i)))
                    {
                        byte[] raw = Sample(type, n, m, (uint)n), inner = Encode(raw), d = target.Datagram(inner);
                        Require(inner.Length <= raw.Length && (n >= 4 && m != 0x1fff || ReferenceEquals(inner, raw)), "small or dense packet grew");
                        // Sinks keep the exact decoded bytes even if non-finite values fail a later gameplay gate.
                        target.ReceiveShot(d, target.manualPeer);
                        Require(target.receivedInner != null && raw.SequenceEqual(target.receivedInner), "bit mismatch mask=" + m + " count=" + n);
#if SHORT_RECORDS
                        if (n >= 4 && m != 0x1fff) Require(inner.Length < raw.Length, "no saving");
#endif
                    }
                }
#if SHORT_RECORDS
                byte[] complete = target.Datagram(Encode(Sample(type, max, 0x1401, 18)));
                int off = WorldEnvelopeSize;
                // Even with the outer length corrected, missing/trailing bytes or a corrupt shape never enter dispatch.
                foreach (int n in new int[] { 0,1,2,3,4,5,6,7,15,16,24,head+52,head+53,complete.Length-off-1,complete.Length-off+1 })
                {
                    byte[] inner = new byte[n]; Buffer.BlockCopy(complete,off,inner,0,Math.Min(n,complete.Length-off));
                    Require(!IsCompleteWorldEnvelope(target.Datagram(inner)), "bad length admitted");
                }
                foreach (int k in new int[] { off,off+6,off+7,off+head+53,32,34 })
                {
                    byte[] bad = (byte[])complete.Clone(); bad[k] ^= (byte)(k == off+head+53 ? 0x80 : 1);
                    Require(!IsCompleteWorldEnvelope(bad), "malformed short admitted at " + k);
                }
                foreach (int k in new int[] { 6,8,12 })
                {
                    byte[] bad = (byte[])complete.Clone(); bad[k] ^= 1;
                    target.ReceiveShot(bad,target.manualPeer); Require(target.receivedInner == null, "identity gate bypass");
                }
                target.ReceiveShot(complete,new PeerHandle(222)); Require(target.receivedInner == null,"wrong source");
                if (type == 0x77)
                    foreach (int field in new int[] { 5,8,12,16 })
                    {
                        byte[] bad = (byte[])complete.Clone(); if (field == 5) bad[off+field] = 4;
                        else ProjectileWire.WriteUInt32(bad,off+field,field == 12 ? uint.MaxValue : 0);
                        Require(!IsCompleteWorldEnvelope(bad),"invalid player header admitted");
                    }
#endif
                // Discard middle datagram; decode tail first, then older packet and duplicate, without a previous baseline.
                foreach (int seq in new int[] { 3, 1, 3 })
                {
                    byte[] original = Sample(type, seq == 3 ? 4 : max, 0x1121, (uint)seq);
                    target.ReceiveShot(target.Datagram(Encode(original)),target.manualPeer);
                    Require(original.SequenceEqual(target.receivedInner), "order dependency");
                }
            }
        }
        private static void FourPlayers()
        {
            Reset(); EtgMultiplayerPlugin shooter = Client(1), host = Host(), second = Client(2), third = Client(3);
            for (int i = 0; i < 20; i++) shooter.Capture(i + 1);
            shooter.Step(); Require(shooter.sent.Count == 1, "uplink batch count");
            byte[] up = shooter.sent[0].data; host.ReceiveShot(up,new PeerHandle(101));
            Require(host.teammateShots.Count == 20, "host did not accept all shots");
            byte[] accepted = host.receivedInner; host.Step();
            Require(host.sent.Select(t => t.target.id).OrderBy(i => i).SequenceEqual(new int[] {102,103}),"wrong relay recipient set");
            foreach (Transmission t in host.sent)
            {
                var spectator = t.target.id == 102 ? second : third;
                spectator.ReceiveShot(t.data,spectator.manualPeer);
                Require(accepted.SequenceEqual(spectator.receivedInner),"relay changed header or records");
            }
            Require(second.teammateShots.Count == 20 && third.teammateShots.Count == 20,"relay receive count");
            int relayBytes = host.sent.Sum(t => t.data.Length);
            // Final player pose is still 0x77 (terminal bit); the later 0x78 is not a short-record packet.
            foreach (Projectile shot in shooter.localPlayerShots.Keys.ToArray()) shooter.ForgetLocalPlayerShot(shot);
            shooter.sent.Clear(); shooter.Step();
            Require(shooter.sent.Count == 1, "terminal pose batch");
            host.ReceiveShot(shooter.sent[0].data,new PeerHandle(101));
            for (int i=0;i<20;i++) Require((host.receivedInner[24+i*52+9] & PlayerShotTerminalReplay)!=0,"terminal pose bit");
            shooter.sent.Clear(); shooter.Step(0.26f);
            Require(shooter.sent.Count == 1 && shooter.sent[0].data[40] == MsgPlayerShotEnds
                && shooter.sent[0].data.Length == 36+24+4*20 && shooter.sent[0].data[42] == 20,"0x78 changed");
            Reset(); EtgMultiplayerPlugin local = Host();
            for (int i = 0; i < 20; i++) local.Capture(i + 1);
            local.Step(); Require(local.sent.Count == 3 && local.playerShotFramesSent == 60,"local fanout");
            Require(local.sent.Select(t => BitConverter.ToUInt32(t.data,44)).Distinct().Count() == 3,"per-send sequence collapsed");
            Require(local.sent.Select(t => t.target.id).OrderBy(i=>i).SequenceEqual(new int[]{101,102,103}),"wrong host fanout targets");
            foreach (var t in local.sent) {
                var peer = t.target.id == 101 ? shooter : t.target.id == 102 ? second : third;
                peer.ReceiveShot(t.data,peer.manualPeer);
                Require(peer.teammateShots.Values.Count(s=>s.ownerLease.slot == 0) == 20,"host fanout omitted shots");
            }
            int localBytes = local.sent.Sum(t => t.data.Length);
            byte[] enemy = local.Datagram(WriterFixture.Exercise(0x79));
            foreach (var endpoint in new[]{shooter,second,third}) {
                endpoint.ReceiveShot(enemy,endpoint.manualPeer);
                Require(endpoint.receivedInner != null && endpoint.receivedInner[6]==22,"enemy fanout not decoded");
                RealPlayProbe.Replay(endpoint.receivedInner,Enumerable.Range(2,22).Select(id=>(uint)id).ToArray());
            }
            WriterFixture.Exercise(0xfff); WriterFixture.Exercise(0x1fff); WriterFixture.Exercise(0);
#if PROJECTILE_REUSE
            WriterFixture.Exercise(0x79, 1);
            WriterFixture.Exercise(0x79, 3);
            WriterFixture.Exercise(0x79, 4);
#endif
            Console.WriteLine("FOUR_PLAYER 0x77_uplink={0} relay_two={1} host_local_three={2} synthetic_0x30_three={3} sum={4}",
                up.Length,relayBytes,localBytes,3*enemy.Length,up.Length+relayBytes+localBytes+3*enemy.Length);
#if SHORT_RECORDS
            Require(up.Length < 1100 && relayBytes < 2200 && localBytes < 3300 && enemy.Length < 1196,"large batches stayed raw");
#endif
        }
        private static byte[] sink;
        private static readonly Func<long> Alloc = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
        private static void Measure(string label, Action work)
        {
            for (int i=0;i<1024;i++) work();
            double[] times = new double[7]; long allocated = 0; const int loops=12000;
            for (int rep=0;rep<times.Length;rep++) {
                long bytes=Alloc(), tic=Stopwatch.GetTimestamp(); for (int i=0;i<loops;i++) work();
                times[rep]=(Stopwatch.GetTimestamp()-tic)*1000000d/Stopwatch.Frequency/loops; allocated=Alloc()-bytes;
            }
            Array.Sort(times); Console.WriteLine("BENCH {0} median_us={1:F3} B_op={2:F1}",label,times[3],allocated/(double)loops);
        }
        public static int CheckShotLayout()
        {
            Case("all-fields-small-dense-order-and-shape-gates",BitsAndGates);
            Case("actual-player-uplink-relay-local-fanout",FourPlayers);
            EtgMultiplayerPlugin plugin = Client(2);
            foreach (int count in new int[] { 2,3,4,22 }) foreach (int mask in new int[] { 0x79, 0x1fff })
            {
                byte[] raw=Sample(0x30,count,mask,7), packet=plugin.Datagram(Encode(raw));
                string label="0x30/n"+count+"/"+(mask==0x1fff?"dense":"repeated");
                Measure(label+"/send",delegate { sink=plugin.Datagram(Encode(raw)); });
                Measure(label+"/receive",delegate { plugin.ReceiveShot(packet,plugin.manualPeer); });
            }
            GC.KeepAlive(sink); Console.WriteLine("checks={0} failed={1}",checks,failures); return failures==0?0:1;
        }
    }
#endif
}
