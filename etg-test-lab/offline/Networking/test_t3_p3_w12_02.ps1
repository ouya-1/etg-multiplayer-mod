$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../../../src'
function Read-W12Src([string]$relative) { [IO.File]::ReadAllText((Join-Path $src $relative)) }
$protocol=Read-W12Src 'Networking/EtgMultiplayerProtocol.cs'
$signalHost=Read-W12Src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCultistSelection.cs'
$service=Read-W12Src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopSignals.cs'
$state=Read-W12Src 'Gameplay/ItemsAndOther/Coop/CoopSignalState.cs'
if($service.Contains('partial class EtgMultiplayerPlugin')){throw 'target still contains Plugin partial'}
$start=$signalHost.IndexOf('        private readonly CoopSignalState',[StringComparison]::Ordinal)
if($start -lt 0){throw 'missing production CoopSignalState owner'}
$end=$signalHost.IndexOf('        private readonly FoyerTeamEntryStateCore',$start,[StringComparison]::Ordinal)
if($end -le $start){throw 'missing end of production signal adapters'}
$adapters=$signalHost.Substring($start,$end-$start)
$fixture=@'
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal struct PeerHandle { public int Value; }
        internal sealed class Peer { internal int assignedSlot; internal uint originBinding; internal ushort floor; internal bool hasPos; internal float lastRx=0; internal PeerHandle handle; }
        private static class Time { internal static float unscaledTime=1; }
        private enum LinkState { Connected }
        private LinkState link=LinkState.Connected;
        private bool hosting=true,sessionStarted=true,localSessionLeftNatively=false,IsClient=false,ClientRecoveryBlocked=false,hostFloorLoading=false;
        private const float PeerTimeout=8f;
        private const int StandingFloor=7;
        private int hostFloorCounter=StandingFloor,myFloor=StandingFloor,currentFloorDescriptor=StandingFloor;
        private byte mySlot=0;
        private uint sessionEpoch=17, localOriginBinding=100,currentEnvelopeBinding=101;
        private readonly Guid wireSessionId=new Guid("933bdfd4-c583-4fc5-89a7-cf5b635b9993");
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private PeerHandle manualPeer=default(PeerHandle); private int sends,target; private WireEnvelope observed;
        private uint LocalOriginBinding() { return localOriginBinding; }
        private bool ClientFloorEstablished(){return myFloor>0;}
        private static bool FloorAlreadyStandsHere(int floor){return floor==StandingFloor;}
        private bool RemoteIdentityAdmitted(int slot,uint binding,Peer player){return binding==player.originBinding && slot==player.assignedSlot;}
        private void SendWorldPacket(byte[] packet,PeerHandle targetPeer){sends++;target=targetPeer.Value;}
        private void SendTo(byte[] packet,PeerHandle targetPeer){string err; if(!EnvelopeCodec.TryRead(packet,packet.Length,out observed,out err)) throw new Exception(err);sends++;target=targetPeer.Value;}
        private const byte MsgPlayerState=0x01,MsgEnemyDeath=0x1A,MsgEnemyRemove=0x11,MsgPlayerViewport=0x7B,MsgGoopOps=0x48,MsgGoopBaselineBegin=0x4D,MsgGoopChunk=0x4E,MsgGoopBaselineEnd=0x4F;
        private enum FloorPacketTraceGate { Epoch,Wire,Floor }
        private int envelopeSessionRejects,envChunkEpochRejectsEver,envBeginEpochRejectsEver,envEndEpochRejectsEver,envDeathEpochRejectsEver,envRemoveEpochRejectsEver,envSessionGoopOpRejects,wireSessionRejects,envChunkWireRejectsEver,envBeginWireRejectsEver,envEndWireRejectsEver,envelopeFloorRejects,envFloorRejectsChunk,envChunkFloorRejectsEver,envBeginFloorRejectsEver,envEndFloorRejectsEver,envFloorGoopOpRejects;
        private void TraceFloorTransitionPacket(byte type,FloorPacketTraceGate gate) {}
        private void ViewportGateRejected(string reason,string detail) {}
        WORLDGATE
        ADAPTERS
        private Peer Add(int slot){Peer p=new Peer {assignedSlot=slot, originBinding=(uint)(100+slot), hasPos=true,floor=7,handle=new PeerHandle {Value=slot}}; peers.Add(p.handle,p);remotePlayers.Add(slot,p);return p;}
        private static void Check(bool v,string reason){if(!v)throw new Exception(reason);}
        public static string Run()
        {
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(), c=new EtgMultiplayerPlugin();
            Peer origin=h.Add(1);h.Add(2);h.Add(3).floor=6;
            byte[] msg=CoopSignalWire.Build(new CoopSignal {Kind=CoopSignalKind.Ping,Slot=1,Sequence=1,X=2,Y=3});float x,y;
            h.SendCoopPing(float.NaN,0); h.SendCoopPing(1,float.PositiveInfinity); h.SendCoopPhrase(6);
            Check(h.sends==0,"invalid local values");
            h.sessionEpoch=0;h.SendCoopPing(2,2);Check(h.sends==0 && !h.TryGetCoopPing(0,out x,out y),"no epoch");
            h.sessionEpoch=17;h.currentEnvelopeBinding=102;h.HandleCoopSignalUplink(msg,origin);Check(h.sends==0,"wrong author");
            h.currentEnvelopeBinding=101;origin.floor=6;h.HandleCoopSignalUplink(msg,origin);Check(h.sends==0,"wrong floor");
            origin.floor=7;h.HandleCoopSignalUplink(msg,origin);
            Check(h.sends==1 && h.target==2 && h.observed.SessionEpoch==17 && h.observed.Floor==7 && h.observed.OriginBindingId==101,"author-preserving relay");
            bool pose; WireEnvelope e=h.observed;
            Check(h.AdmitWorldEnvelope(e,CoopSignalWire.Message,out pose)&&!pose,"current envelope admitted");
            e.SessionEpoch--; Check(!h.AdmitWorldEnvelope(e,CoopSignalWire.Message,out pose)&&h.envelopeSessionRejects==1,"old epoch rejected at ingress");
            e=h.observed; e.Floor--; Check(!h.AdmitWorldEnvelope(e,CoopSignalWire.Message,out pose)&&h.envelopeFloorRejects==1,"envelope floor mismatch");
            e=h.observed; e.WireSessionId=Guid.Empty; Check(!h.AdmitWorldEnvelope(e,CoopSignalWire.Message,out pose)&&h.wireSessionRejects==1,"stale run");
            h.HandleCoopSignalUplink(msg,origin);Check(h.sends==1,"duplicate");
            Check(h.TryGetCoopPing(1,out x,out y)&&x==2&&y==3 && !c.TryGetCoopPing(1,out x,out y),"two instances");
            c.Add(1);c.IsClient=true;c.mySlot=1;c.HandleCoopSignal(msg);Check(!c.TryGetCoopPing(1,out x,out y),"self echo");
            c.mySlot=2;c.HandleCoopSignal(msg);Check(c.TryGetCoopPing(1,out x,out y),"admitted downlink");
            c.myFloor=8;Check(!c.TryGetCoopPing(1,out x,out y),"old floor hidden");
            return "PASS W12-02 routing, wire envelope and isolated session instances";
        }
    }
}
'@
$world=Read-W12Src 'World/EtgMultiplayerWorld.cs'
$gate=[regex]::Match($world,'(?ms)^        private bool AdmitWorldEnvelope\(.*?^        \}')
if(!$gate.Success -or !$world.Contains('if (!AdmitWorldEnvelope(envelope, innerType, out posePayload)) return;')){throw 'missing production ingress gate'}
$fixture=$fixture.Replace('WORLDGATE',$gate.Value)
$body=$protocol.Substring(0,$protocol.IndexOf('    public sealed class RemotePoseGate'))+"}"+[Environment]::NewLine
$body=$body+$state.Substring($state.IndexOf('namespace EtgMultiplayer'))+$service.Substring($service.IndexOf('namespace EtgMultiplayer'))+$fixture.Replace('ADAPTERS',$adapters)
$body="using System.Runtime.InteropServices;`nusing Peer=EtgMultiplayer.EtgMultiplayerPlugin.Peer;`nusing Port=EtgMultiplayer.EtgMultiplayerPlugin.CoopSignalPort;`n"+$body
Add-Type -TypeDefinition $body -CompilerOptions '/langversion:5'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
