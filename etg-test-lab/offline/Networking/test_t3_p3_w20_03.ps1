$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$source = Get-Content -Raw (Join-Path $root 'src/Networking/EtgMultiplayerModReceivePump.cs')
$hostSource = Get-Content -Raw (Join-Path $root 'src/Networking/EtgMultiplayerChallengeRoomTransport.cs')
if ($source -match 'partial class EtgMultiplayerPlugin' -or $hostSource -notmatch 'DatagramReceiveFlow\.IPort' -or $hostSource -notmatch 'SendCoalesceFlow\.IPort') { throw 'Unexpected ownership or host port' }
# Deterministic, in-memory adapter: exercise the production pump, not a copied loop.
$fixture = @'
namespace UnityEngine { public static class Time { public static float unscaledDeltaTime, unscaledTime, realtimeSinceStartup; } }
namespace EtgMultiplayer {
internal static class AuthoredAudioDeliveryWire { public const byte Message=30; }
internal static class EnemyLaserWire { public const byte MsgEnemyLaser=31; }
internal static class DaggerReticleWire { public const byte Message=32; }
internal static class TreadnaughtPresentationWire { public const byte Message=33; }
internal static class BeholsterChargeWire { public const byte Message=34; }
internal static class BabyDragunWire { public const byte Message=35; public const byte MsgBabyDragunPose=36; }
internal static class EnemyExplosionWire { public const byte Message=37; }
internal static class CompatExploderVfxWire { public const byte Message=38; }
internal static class StatueEyeWire { public const byte Message=39; }
internal static class GullOutroWire { public const byte Message=40; }
internal static class ReinforcementVfxWire { public const byte Message=41; }
internal static class ProjectileReflectionTransportWire { public const byte Message=42; }
internal static class HelicopterDeathWire { public const byte Message=43; }
internal static class RoomLightingWire { public const byte Message=44; }
internal static class BashelliskDeathWire { public const byte Message=45; }
internal static class MimicBeamWire { public const byte Message=46; }
internal static class DragunIntroWire { public const byte Message=47; }
internal static class EnemyTransmogrifyWire { public const byte Message=48; }
internal static class EnemyDeathDropWire { public const byte Message=49; }
internal static class EnemyFormWire { public const byte Message=50; }
internal static class GhostShotWire { public const byte MsgGhostShotIntent=51; public const byte MsgGhostShotState=52; public const byte MsgGhostShotEnd=53; }
internal static class ProjectileDestroyAudioWire { public const byte Message=54; }
internal static class EnemyChildPoseWire { public const byte Message=55; }
internal static class LichCosmicWire { public const byte Message=56; }
internal class EtgMultiplayerPlugin { internal enum TransportKind { None = 0, Udp = 1, Steam = 2, Hybrid = 3 } internal static class ReceiveOpcode {
public const byte MsgGoopBaselineApplied=57;
public const byte MsgProjectileSnapshot=58;
public const byte MsgGoopBaselineBegin=59;
public const byte MsgProjectileRemove=60;
public const byte MsgEnemyShardBurst=61;
public const byte MsgGoopBaselineEnd=62;
public const int WorldEnvelopeSize=12;
public const byte MsgPlayerShotEnds=63;
public const byte MsgPlayerMeshEnds=64;
public const byte MsgWorldEnvelope=65;
public const byte MsgPlayerState=66;
public const byte MsgEnemyRemove=67;
public const byte MsgGoopRequest=68;
public const byte MsgEnemySpawn=69;
public const byte MsgEnemyDeath=70;
public const byte MsgEnemySnap=71;
public const byte MsgRocketEnd=72;
public const byte MsgGoopChunk=73;
public const byte MsgGoopOps=74;
} }
internal enum ChannelId { Control, Other }
internal struct TransportOpcodePolicy { internal ChannelId Channel; }
internal static class EtgMultiplayerTransportPolicy {
public static bool ContainsRealtimeState(byte[] d,int o,int c){return false;}
public static bool TryGet(byte t,out TransportOpcodePolicy p){p=new TransportOpcodePolicy();return false;}
public static bool IsLossTolerant(byte t){return true;}
}
internal enum TransportState { Ready, Closed, Failed }
internal enum ReceiveResult { Packet, Rejected, Fatal, Empty }
internal interface ITransport { TransportState State {get;} int MaxDatagramBytes {get;} ReceiveResult Receive(out ReceivedPacket p); }
internal interface ILanDrainReceive { ReceiveResult Receive(out ReceivedPacket p,ref bool drained); }
internal interface IReceiveBacklogProbe { bool HasPendingReceive {get;} }
internal sealed class Owner { public bool IsClosed; }
internal struct PeerHandle { public object endpoint; public bool IsValid {get{return endpoint!=null;}} }
internal class ReceivedPacket { public PeerHandle peer; public byte[] buffer; public int offset,count; public ulong connectionToken; public double receivedAt; public Owner Owner; public int releases; public void Release(){releases++;} }
internal class UdpTransport : ITransport, IReceiveBacklogProbe {
public readonly System.Collections.Generic.Queue<ReceivedPacket> q=new System.Collections.Generic.Queue<ReceivedPacket>();
public int DeferredDrains, PendingBytes; public ReceiveResult empty=ReceiveResult.Empty;
public bool HasPendingReceive{get{return q.Count>0;}} public TransportState State{get{return TransportState.Ready;}} public int MaxDatagramBytes{get{return 64;}}
public ReceiveResult Receive(out ReceivedPacket p){p=q.Count==0?null:q.Dequeue();return p==null?empty:ReceiveResult.Packet;}
}
internal sealed class SteamSocketsTransport : UdpTransport { public long ReceiveMessagesReceived; public int StagedCount,StagingCapacity=200; public bool current; public int limit; public void SetReceiveBatchLimit(int v){limit=v;} public bool IsCurrentReceivedPacket(ReceivedPacket p){return current;} }
internal sealed class Port : DatagramReceiveFlow.IPort {
internal UdpTransport udp=new UdpTransport(); internal SteamSocketsTransport sockets; public bool ready=true,steam,authorized=true;
public int unexpected,bytes; public System.Collections.Generic.List<int> delivered=new System.Collections.Generic.List<int>();
public ITransport Transport { get { return udp; } }
public SteamSocketsTransport Sockets { get { return sockets; } }
public UdpTransport Udp { get { return udp; } }
public bool UsesSteam { get { return sockets != null; } }
public bool UsesUdp { get { return true; } }
public bool Ready { get { return ready; } }
public bool Client { get { return false; } }
public EtgMultiplayerPlugin.TransportKind Kind { get { return EtgMultiplayerPlugin.TransportKind.Udp; } }
public bool Profiling { get { return false; } }
public long Ticks { get { return 0; } }
public double Seconds { get { return 0; } }
public bool IsSteam(PeerHandle peer) { return steam; }
public bool Authorized(PeerHandle peer, byte[] data, int offset, int count) { return authorized; }
public void Unexpected() { ++unexpected; }
public double ProfileSeconds(long ticks) { return ticks * 0.001; }
public void HandlePacket(byte[] data, int offset, int count, PeerHandle from) { delivered.Add(data[offset + 5]); }
public void ProfileDatagram(byte[] data, int offset, int count, long start, long received) {  }
public void ObserveHandler(double ms, byte opcode) {  }
public void ObserveFrame(double ms) {  }
public void PerfFrameItem(double ms) {  }
public void Log(string msg) {  }
public void ProfileKernelPendingBytes(int depth) {  }
public void PerfReceiveBytes(int count) { bytes += count; }
public void ProfileDeferred() {  }
public void PerfReceive(double ms) {  }
public void NoteOverflow(PeerHandle peer,byte opcode){}
}
public static class ReceiveFlowFixture {
static void Check(bool b,string m){if(!b)throw new System.Exception(m);}
static ReceivedPacket Packet(int value){return new ReceivedPacket{peer=new PeerHandle{endpoint=new object()},buffer=new byte[]{0,0,0,0,230,(byte)value,0,0},count=8};}
public static void Run(){
var f=new DatagramReceiveFlow();var p=new Port();
for(int i=0;i<201;i++)p.udp.q.Enqueue(Packet(i));f.PumpReceive(p);
Check(p.delivered.Count==200 && f.packetsIn==200 && p.udp.q.Count==1,"frame cap");
f.PumpReceive(p);for(int i=0;i<201;i++)Check(p.delivered[i]==i,"order");Check(p.bytes==201*8,"physical byte accounting");
p.steam=true;p.authorized=false;long ticks;byte op;Check(!f.AccountReceivedDatagram(p,Packet(0),out ticks,out op)&&p.unexpected==1,"revoked sender");
p.authorized=true;p.sockets=new SteamSocketsTransport();var stale=Packet(17);stale.connectionToken=3;var lease=stale;f.DeferOrDropDatagram(p,ref lease,0,230,true);
Check(lease==null && f.deferredQueueBytes==8,"deferred ownership");f.PumpReceive(p);Check(stale.releases==1 && f.deferredQueueBytes==0 && f.deferredDrainedPackets==1 && p.delivered.Count==201 && p.bytes==201*8,"stale drain/accounting");
var buf=Packet(9);var retain=buf;f.DeferOrDropDatagram(p,ref buf,0,230,true);p.ready=false;f.PumpReceive(p);Check(retain.releases==1 && f.deferredDatagrams.Count==0,"reset");p.ready=true;
p.udp.empty=ReceiveResult.Fatal;f.PumpReceive(p);Check(f.receiveFatal==1 && f.receiveRejected==0,"fatal");
p.udp.empty=ReceiveResult.Rejected;f.PumpReceive(p);Check(f.receiveFatal==1&&f.receiveRejected==200,"reject cap");
p.udp.empty=ReceiveResult.Empty;p.udp.PendingBytes=13;f.PumpReceive(p);Check(f.receivePumpBacklogPeakCore.EpochPeak==13,"epoch peak");
f.receivePumpBacklogPeakCore.ResetEpoch();p.udp.PendingBytes=0;for(int i=0;i<200;i++)f.PumpReceive(p);Check(f.receivePumpBacklogPeakCore.EpochPeak==0 && f.pumpLeftoverPeak==13 && p.delivered.Count==201,"warm empty drain");
var f2=new DatagramReceiveFlow();Check(f2.packetsIn==0&&f2.deferredDrainedPackets==0,"session isolation");
} } }
'@
Add-Type -TypeDefinition ($source + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.ReceiveFlowFixture]::Run()
'PASS T3-P3-W20-03'
