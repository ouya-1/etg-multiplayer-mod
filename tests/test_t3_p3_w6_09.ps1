#requires -Version 7
# #2899: metadata and queues are real; only the four native consumers are spies.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
$paths=@('Session/EtgMultiplayerRecoveryReceive','Session/EtgMultiplayerReconnect',
 'Networking/EtgMultiplayerTransport','Networking/EtgMultiplayerProtocol',
 'Networking/EtgMultiplayerCrestOfferingWire','Networking/EtgMultiplayerNpcOxSourceWire','Networking/NpcTradeWire',
 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks','Gameplay/ItemsAndOther/Traversal/EtgMultiplayerCrestConversation',
 'World/EtgMultiplayerFloors','World/EtgMultiplayerNpcCoopFixes','World/EtgMultiplayerNpcOxSources')
$index=New-TestInputIndex -SourceFiles @($paths | ForEach-Object {Join-Path $root "src/$_.cs"})
function Decl($id) { (Get-TestMember -Index $index -Id $id).Source }
function PM($name) { (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin' -Kind Method -Name $name).Source }
$unit=[IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerRecoveryReceive.cs'))
if($unit -notmatch 'internal sealed class RecoveryReceiveQueue' -or $unit -match 'EtgMultiplayerPlugin'){throw 'queue must be standalone'}
$owner=@(
 Decl 'F:EtgMultiplayer.EtgMultiplayerPlugin.recoveryReceiveQueue'
 Decl 'F:EtgMultiplayer.EtgMultiplayerPlugin.worldReplayOrigin'
 Decl 'T:EtgMultiplayer.EtgMultiplayerPlugin.WorldReplayOriginContextCore'
 Decl 'P:EtgMultiplayer.EtgMultiplayerPlugin.currentEnvelopeBinding'
 Decl 'F:EtgMultiplayer.EtgMultiplayerPlugin.MsgNpcTradeRequest'
 Decl 'F:EtgMultiplayer.EtgMultiplayerPlugin.MsgNpcTradeReply'
 foreach($m in 'QueueRecoveryReceive','TickRecoveryReceive','HandleNpcTradeRequest','HandleNpcTradeReply','HandleCrestOfferingPacket','HandleNpcOxSource'){PM $m}
) -join [char]10
$protocol=@(
 foreach($f in 'MsgWorldEnvelope','ScopeUnknown','ScopeFloor','ScopeRun','ScopeControl','RunScopedTypes','ControlScopedTypes','Revision','CompatibilityRevision'){Decl "F:EtgMultiplayer.WireProtocol.$f"}
 Decl 'M:EtgMultiplayer.WireProtocol.ScopeOf(System.Byte)'
) -join [char]10
$peer=Decl 'T:EtgMultiplayer.PeerHandle'
$crest=Decl 'F:EtgMultiplayer.CrestOfferingWire.Message'
$ox=Decl 'F:EtgMultiplayer.NpcOxSourceWire.Message'
$trade=(New-TestProjection -Index $index -MemberIds 'F:EtgMultiplayer.NpcTradeWire.Request','F:EtgMultiplayer.NpcTradeWire.Reply').Code
$reset=PM 'ResetFloorDescriptors'
if ($reset -notmatch 'ResetRunDifficultyState\(\);\s*recoveryReceiveQueue.Clear\(\);\s*floorsState.pendingRecoveryFloor = null;') {throw 'reset ordering'}
$src='using System.Net;'+$unit+"namespace EtgMultiplayer { $peer internal static class WireProtocol { $protocol } internal static class CrestOfferingWire { $crest } internal static class NpcOxSourceWire { $ox } internal static class NpcTradeWire { $trade } public class Check609 { "+$owner+@'
    private sealed class Peer { internal uint originBinding = 39; }
    private sealed class FlippableCover { }
    readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    bool IsClient, sessionStarted = true; Guid wireSessionId = Guid.NewGuid();
    uint sessionEpoch = 3; int myFloor = 7, hostFloorCounter = 5;
    PeerHandle manualPeer = new PeerHandle { id = 1 };
    int calls; string order = ""; Action next;
    static int n;
    static void Assert(bool ok,string name) { if(!ok)throw new Exception(name); n++; }
    void Seen(string op,byte[] p,PeerHandle h) {
        Assert(currentEnvelopeBinding==39 && h.id==1 && p[0]==(byte)h.id,"binding/source");
        calls++; order+=op; if(next!=null){var act=next; next=null; act();}
    }
    void ProcessReceivedNpcTradeRequest(byte[] p,PeerHandle h){Seen("R",p,h);}
    void ProcessReceivedNpcTradeReply(byte[] p){Seen("A",p,new PeerHandle{id=1});}
    void ProcessReceivedCrestOffering(byte[] p,PeerHandle h){Seen("C",p,h);}
    void ProcessReceivedNpcOxSource(byte[] p){Seen("O",p,new PeerHandle{id=1});}
    byte[] Packet(byte op){return new byte[]{1,0,0,0,op};}
    Check609(){peers[manualPeer]=new Peer();worldReplayOrigin.AdmitWorldEnvelope(39);}
    void Request(){HandleNpcTradeRequest(Packet(MsgNpcTradeRequest),manualPeer);}
    static void Drop(string name,bool client,Action<Check609> change){
        var p=new Check609();p.IsClient=client;p.HandleNpcOxSource(p.Packet(NpcOxSourceWire.Message));
        change(p);p.worldReplayOrigin.AdmitWorldEnvelope(98);p.TickRecoveryReceive();
        Assert(p.calls==0 && p.recoveryReceiveQueue.Count==0 && p.currentEnvelopeBinding==98,name);
    }
    public static int Run(){
        Assert(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410,"protocol");
        var p=new Check609();p.Request();p.HandleNpcTradeReply(p.Packet(MsgNpcTradeReply));
        p.HandleCrestOfferingPacket(p.Packet(CrestOfferingWire.Message),p.manualPeer);
        p.HandleNpcOxSource(p.Packet(NpcOxSourceWire.Message));p.worldReplayOrigin.AdmitWorldEnvelope(99);
        p.TickRecoveryReceive();Assert(p.order=="RACO" && p.currentEnvelopeBinding==99,"FIFO four routes");
        Drop("session stopped",false,x=>x.sessionStarted=false);
        Drop("role changed",false,x=>x.IsClient=true);
        Drop("wire changed",false,x=>x.wireSessionId=Guid.NewGuid());
        Drop("epoch changed",false,x=>x.sessionEpoch++);
        Drop("peer lost",false,x=>x.peers.Clear());
        Drop("new peer same binding",false,x=>x.peers[x.manualPeer]=new Peer());
        Drop("host binding changed",false,x=>x.peers[x.manualPeer].originBinding++);
        Drop("client target changed",true,x=>x.manualPeer=new PeerHandle{id=5});
        Drop("host floor changed",false,x=>x.hostFloorCounter++);
        Drop("client floor changed",true,x=>x.myFloor++);
        Drop("explicit clear",false,x=>x.recoveryReceiveQueue.Clear());
        p=new Check609();p.peers.Clear();p.Request();Assert(p.recoveryReceiveQueue.Count==0,"missing peer at enqueue");
        p=new Check609();p.IsClient=true;p.Request();p.peers[p.manualPeer].originBinding++;
        p.myFloor++;p.TickRecoveryReceive();Assert(p.order=="R","run survives client floor and remote binding changes");
        p=new Check609();p.Request();p.next=p.Request;p.TickRecoveryReceive();
        Assert(p.order=="R" && p.recoveryReceiveQueue.Count==1,"captured tick budget");
        p.TickRecoveryReceive();Assert(p.order=="RR","deferred follow-up");
        p=new Check609();p.Request();p.Request();p.next=delegate{p.sessionEpoch++;};
        p.TickRecoveryReceive();Assert(p.calls==1 && p.recoveryReceiveQueue.Count==0,"revalidate after callback");
        p=new Check609();p.Request();p.Request();p.worldReplayOrigin.AdmitWorldEnvelope(94);
        p.next=delegate{throw new InvalidOperationException("handler");};
        try{p.TickRecoveryReceive();throw new Exception("handler error hidden");}
        catch(InvalidOperationException){Assert(p.currentEnvelopeBinding==94 && p.recoveryReceiveQueue.Count==1,"finally");}
        p.TickRecoveryReceive();Assert(p.calls==2 && p.currentEnvelopeBinding==94,"resume after throw");
        return n;
    }
} }
'@
Add-Type -TypeDefinition $src -CompilerOptions '/langversion:5'
$n=[EtgMultiplayer.Check609]::Run()
"PASS W6-09 offline C#5: $n checks including 11 discard controls, four FIFO routes, live revalidation and finally"
