using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace UnityEngine
{
    public struct Vector3 { public float x,y,z; }
    public static class Time { public static float realtimeSinceStartup { get { return 0; } } }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision=WireProtocol.Revision, MsgWorldEnvelope=WireProtocol.MsgWorldEnvelope;
        private const byte MsgGoopChunk=0x4e, MsgGoopBaselineBegin=0x4d, MsgGoopBaselineEnd=0x4f,
            MsgEnemyDeath=0x1a, MsgEnemyRemove=0x11, MsgGoopOps=0x48, MsgPlayerViewport=0x7b, MsgProjectileSnapshot=0x18;
        private const int ProjectileRecordSize=32, MaxPeers=3;
        private enum FloorPacketTraceGate { Epoch,Wire,Floor,PoseRoute,Source,Dispatch }
        private int myFloor=4,hostFloorCounter=4,mySlot=3;
        private uint sessionEpoch=13,currentEnvelopeBinding;
        private Guid wireSessionId=new Guid("33221100-5544-7766-8899-aabbccddeeff");
        private bool sessionStarted=true, IsClient, hosting=true;
        private class Peer { internal int assignedSlot; internal uint originBinding; internal PeerHandle handle; internal float lastRx; internal bool contentVerified=true,recoveryRequired,transportRecoveryPending; }
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private readonly List<PeerHandle> sendTargets=new List<PeerHandle>();
        private readonly long[] poseRxBySlot=new long[4];
        private PeerHandle manualPeer=new PeerHandle{id=1};
        private long envelopeRejects,envelopeSessionRejects,envChunkEpochRejectsEver,envBeginEpochRejectsEver,envEndEpochRejectsEver,envDeathEpochRejectsEver,envRemoveEpochRejectsEver,envSessionGoopOpRejects,wireSessionRejects,envChunkWireRejectsEver,envBeginWireRejectsEver,envEndWireRejectsEver,envelopeFloorRejects,envFloorRejectsChunk,envChunkFloorRejectsEver,envBeginFloorRejectsEver,envEndFloorRejectsEver,envFloorGoopOpRejects,envSrcMismatch,envSrcMismatchChunk,envChunkToDispatch;
        private long envelopedPosePacketsIn,poseDropEnvelope,poseDropSlot,poseDropClientNotHost,envelopeOriginRejects,poseDropClientOwnSlot,poseDropClientIdentity,poseDropHostLink,poseDropHostBinding,poseDropHostIdentity;
        private void TraceFloorTransitionPacket(byte t, FloorPacketTraceGate g) {} private void ViewportGateRejected(string g,string s) {} private void ProfileInvalidPacket(byte t) {}
        private uint LocalOriginBinding() { return 101; } private void EnsureWireSession() {}
        private bool RemoteIdentityAdmitted(int s,uint b,Peer p) { return p.originBinding==b; }
        private static bool IsWorldPayload(byte t) { return t==InstantSlowWire.Message; }
        private static bool IsCompletePacket(byte[] p) {
            return p.Length==PlayerStatePacketSize && BitConverter.ToUInt32(p,0)==Magic && p[4]==MsgPlayerState && WeaponFooterValid(p) && RoomFootprintWire.ValidPacket(p);
        }
        private byte[] retainedGameplay;
        private void HandleWorldPacket(byte[] p, PeerHandle s) { retainedGameplay=p; }
        private void HandleClientWorldPacket(byte[] p, PeerHandle s) { retainedGameplay=p; }
        private Action<byte[]> onApply;
        private Action<byte[],PeerHandle> onSend;
        private long applied, sends, sendMarks;
        private uint lastSeq;
        private void ApplyRemotePose(byte[] p,Peer owner,PeerHandle sender,uint binding) {
            if (onApply!=null) onApply(p);
            lastSeq=BitConverter.ToUInt32(p,24); applied++;
        }
        private SendResult SendTo(byte[] p,PeerHandle target) {
            if (onSend!=null) onSend(p,target);
            if (p[4]==MsgWorldEnvelope) sendMarks+=Seq(p);
            sends++; return SendResult.Sent;
        }
        private EtgMultiplayerPlugin() {
            for(int i=1;i<=3;i++) {
                var h=new PeerHandle{id=i}; var p=new Peer{ assignedSlot=i,originBinding=(uint)(100+i),handle=h };
                peers[h]=p; remotePlayers[i]=p; sendTargets.Add(h);
            }
        }
        private static byte[] Pose(uint seq,ushort floor) {
            var p=BuildPlayerStatePacket(1,new UnityEngine.Vector3{x=seq},0,7,4,128,floor,seq,seq*50);
            p[WeaponFooterOffset]=ProtocolRevision; return p;
        }
        private byte[] Wire(byte[] inner) { return EnvelopeCodec.Write(inner,WireProtocol.ScopeFloor,(ushort)myFloor,sessionEpoch,wireSessionId,101); }
        private static uint Seq(byte[] wire) { return BitConverter.ToUInt32(wire,WorldEnvelopeSize+24); }
        private static void Check(bool ok,string what) { if (!ok) throw new Exception(what); }
        private void Ingress(byte[] wire,PeerHandle source) {
            Check(IsCompleteWorldEnvelope(wire),"outer pose completeness"); HandleWorldEnvelope(wire,source);
        }
        private void Ownership() {
            byte[] a=Wire(Pose(11,4)),b=Wire(Pose(22,4)); var src=manualPeer;
            // The host rewrites only the relayed slot; binding and source sample survive even with a different claimed slot.
            byte[] claimed=Wire(Pose(7,4)); claimed[WorldEnvelopeSize+5]=2;
            int relays=0;
            onSend=delegate(byte[] p,PeerHandle h) {
                WireEnvelope e; string error;
                Check(h.id!=src.id && EnvelopeCodec.TryRead(p,p.Length,out e,out error) && e.Floor==4 && e.OriginBindingId==101
                    && e.SessionEpoch==sessionEpoch && e.WireSessionId==wireSessionId && e.InnerLength==96 && p[WorldEnvelopeSize+5]==1 && Seq(p)==7,"wrong relay identity or length"); relays++;
            };
            HandleWorldEnvelope(claimed,src); onSend=null;
            Check(relays==2 && claimed[WorldEnvelopeSize+5]==2,"relay mutated received datagram"); sends=sendMarks=0;
            // Reenter while A is borrowed; inner callbacks and both later relay targets still need A.
            onApply=delegate(byte[] first) {
                onApply=null; HandleWorldEnvelope(b,src);
                Check(BitConverter.ToUInt32(first,24)==11,"early RX return: B overwrote active A");
            };
            HandleWorldEnvelope(a,src); Check(lastSeq==11 && sends==4 && sendMarks==66,"host relay to both other seats");
            int outerTargets=0, nestedTargets=0; bool nested=false;
            onSend=delegate(byte[] p,PeerHandle h) {
                if (nested) { Check(Seq(p)==22,"nested send content"); nestedTargets++; return; }
                if (outerTargets==0) { nested=true; SendSample(Pose(22,4),4); nested=false; }
                Check(Seq(p)==11,"early TX return: B overwrote A before last target"); outerTargets++;
            };
            SendSample(Pose(11,4),4); onSend=null;
            Check(outerTargets==3 && nestedTargets==3,"in-flight fanout target count");
            // A consumer throws during a two-target host relay. Both receive/send leases unwind.
            onSend=delegate {throw new OperationCanceledException();};
            try { HandleWorldEnvelope(a,src); throw new Exception("missing injected cancellation"); }
            catch (OperationCanceledException) {} onSend=null;
#if POOLED
            long rx=poseReceiveBuffer.Hits,tx=poseSendBuffer.Hits;
#endif
            HandleWorldEnvelope(a,src);
#if POOLED
            Check(poseReceiveBuffer.Hits==rx+1 && poseSendBuffer.Hits==tx+1,"cancelled leases not reusable");
#endif
            // Invalid neighboring lengths are never padded into a valid pose; normal dispatcher rejects
            // them before admission. A direct handler call still must hand its fallback back.
            byte[] shortPose=new byte[PlayerStatePacketSize-1]; Array.Copy(Pose(99,4),shortPose,shortPose.Length);
            byte[] bad=Wire(shortPose); long before=applied;
            Check(!IsCompleteWorldEnvelope(bad),"wrong length accepted by completeness gate");
            HandleWorldEnvelope(bad,src); Check(applied==before && poseDropEnvelope==1,"fallback changed invalid shape");
            hostFloorCounter=5; HandleWorldEnvelope(a,src); Check(envelopeFloorRejects==1 && applied==before,"old floor delivered"); hostFloorCounter=4;
            // Same-length but non-pose payloads must remain privately owned after arbitrary pose traffic.
            byte[] other=Pose(77,4); other[4]=0x23; HandleWorldEnvelope(Wire(other),src);
            HandleWorldEnvelope(b,src); Check(retainedGameplay[4]==0x23 && BitConverter.ToUInt32(retainedGameplay,24)==77,"retained gameplay payload overwritten");
            var slow=WrapWorldPacket(InstantSlowWire.Build(1,88,12,4,1,1,1,0.5f,ProtocolRevision));
            SendSample(Pose(22,4),4); Check(slow[WorldEnvelopeSize+4]==InstantSlowWire.Message && BitConverter.ToUInt32(slow,WorldEnvelopeSize+8)==88,"retained retry envelope changed");
            var wire=wireSessionId; wireSessionId=Guid.Empty;
            var bare=Pose(11,4); onSend=delegate(byte[] p,PeerHandle h){Check(object.ReferenceEquals(p,bare),"bare lobby send changed");};
            SendSample(bare,4); onSend=null; wireSessionId=wire;
#if POOLED
            Check(poseReceiveBuffer.Fallbacks==2 && poseSendBuffer.Fallbacks==1,"expected overlapping/short fallback counts");
            Check(poseReceiveBuffer.Hits+poseReceiveBuffer.Fallbacks==poseReceiveBuffer.Returns && poseSendBuffer.Hits+poseSendBuffer.Fallbacks==poseSendBuffer.Returns,"unbalanced ownership paths");
            Console.WriteLine("OWNERSHIP rx hits/fallback/returns={0}/{1}/{2} tx={3}/{4}/{5}",poseReceiveBuffer.Hits,poseReceiveBuffer.Fallbacks,poseReceiveBuffer.Returns,poseSendBuffer.Hits,poseSendBuffer.Fallbacks,poseSendBuffer.Returns);
#endif
        }
        private static void Bind(UdpTransport t) {
            int p; SocketError error; string log;
            Check(t.TryBind(0,1,out p,out error,out log),"loopback bind"); t.Clock=delegate{return 1;};
        }
        private static ReceivedPacket ReceiveUdp(UdpTransport t) {
            Stopwatch time=Stopwatch.StartNew(); ReceivedPacket p;
            while (t.Receive(out p)==ReceiveResult.Empty && time.ElapsedMilliseconds<3000) System.Threading.Thread.Yield();
            Check(p!=null && p.offset==0 && p.count==p.buffer.Length && p.count==WorldEnvelopeSize+PlayerStatePacketSize,"missing exact UDP datagram"); return p;
        }
        private void DelayedUdp() {
            // This fixture runs only in its worker process. Both queued datagrams must survive
            // reuse of the same TX slot, and an undelivered RX datagram A must survive processing B.
            Environment.SetEnvironmentVariable("ETGM_NET_LATENCY_MS","40");
            Environment.SetEnvironmentVariable("ETGM_NET_LOSS_PCT","0"); Environment.SetEnvironmentVariable("ETGM_NET_JITTER_MS","0"); Environment.SetEnvironmentVariable("ETGM_NET_SEED","1");
            using(var tx=new UdpTransport()) using(var rx=new UdpTransport()) {
                Bind(tx); Bind(rx);
                var target=tx.HandleFor(new IPEndPoint(IPAddress.Loopback,((IPEndPoint)rx.Client.Client.LocalEndPoint).Port));
                var policy=new TransportSendPolicy{Channel=ChannelId.State,Delivery=DeliveryKind.UnreliableNoDelay};
                sendTargets.Clear(); sendTargets.Add(target);
                onSend=delegate(byte[] p,PeerHandle h){Check(tx.TrySend(h,policy,p,0,p.Length)==SendResult.Sent,"UDP delayed submission");};
                SendSample(Pose(31,4),4); SendSample(Pose(42,4),4); onSend=null;
                Check(tx.SendsSent==0,"delay fixture was not enabled");
                Stopwatch time=Stopwatch.StartNew(); while(tx.SendsSent!=2 && time.ElapsedMilliseconds<3000) {tx.TickNetworkEmulation(); System.Threading.Thread.Yield();}
                var a=ReceiveUdp(rx); var b=ReceiveUdp(rx); Check(!object.ReferenceEquals(a.buffer,b.buffer),"UDP scratch escaped");
                IsClient=true; manualPeer=b.peer; Ingress(b.buffer,b.peer); Check(lastSeq==42,"later datagram B corrupted");
                Ingress(a.buffer,a.peer); Check(lastSeq==31,"deferred A overwritten after B");
            }
        }
        private static long Measure(Action run) {
            for(int i=0;i<128;i++)run(); long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<4096;i++)run(); return GC.GetAllocatedBytesForCurrentThread()-start;
        }
        public static string RunPoseBuffers() {
            Check(PlayerStatePacketSize==96 && WorldEnvelopeSize==36,"wire sizes");
            new EtgMultiplayerPlugin().Ownership(); new EtgMultiplayerPlugin().DelayedUdp();
            var p=new EtgMultiplayerPlugin(); uint sequence=0;
            long local=Measure(delegate{p.SendSample(Pose(++sequence,4),4);});
            var data=p.Wire(Pose(17,4)); p.IsClient=true;
            long ingress=Measure(delegate{p.Ingress(data,p.manualPeer);}); p.IsClient=false;
            long relay=Measure(delegate{p.Ingress(data,p.manualPeer);});
            const int workload=4096+128;
            Check(p.sends==workload*5 && p.applied==workload*2 && p.sendMarks==3L*workload*(workload+1)/2+2*17*workload,"unequal path workload");
#if POOLED
            Check(p.poseReceiveBuffer.Hits==workload*2 && p.poseSendBuffer.Hits==workload*2 && p.poseReceiveBuffer.Returns==p.poseReceiveBuffer.Hits && p.poseSendBuffer.Returns==p.poseSendBuffer.Hits && p.poseSendBuffer.Fallbacks+p.poseReceiveBuffer.Fallbacks==0,"hot-path hit/return balance");
            Console.WriteLine("STEADY rx={0}/{1}/{2} tx={3}/{4}/{5} (hits/fallbacks/returns, including warmup)",p.poseReceiveBuffer.Hits,p.poseReceiveBuffer.Fallbacks,p.poseReceiveBuffer.Returns,p.poseSendBuffer.Hits,p.poseSendBuffer.Fallbacks,p.poseSendBuffer.Returns);
#endif
            Console.WriteLine("PERF 4096 poses, bytes/pose local3={0} clientReceive={1} hostReceiveRelay2={2}; socket/staging and game-side animation/footer costs excluded",local/4096.0,ingress/4096.0,relay/4096.0);
            return local+" "+ingress+" "+relay;
        }
    }
}
