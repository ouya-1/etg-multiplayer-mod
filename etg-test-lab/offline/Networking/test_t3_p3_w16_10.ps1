#requires -Version 7.0
# Real legacy adapter, slots and host methods against a managed inbox. No native SDK or sockets.
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$c5 = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Tree([string]$code) { [CSharpSyntaxTree]::ParseText($code, $c5) }
function PluginMembers([string]$path, [string[]]$names) {
    $ns = (Tree (Source $path)).GetRoot().Members[0]
    $type = @($ns.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($type.Count -ne 1) { throw "Missing plugin partial in $path" }
    foreach ($name in $names) {
        $found = @($type[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($found.Count -ne 1) { throw "Missing or ambiguous $name in $path" }
        $found[0].ToString()
    }
}
$net = 'src/Networking/'
$legacy = Source ($net + 'EtgMultiplayerSteamTransport.cs')
$ns = (Tree $legacy).GetRoot().Members
if ($ns.Count -ne 1 -or $ns[0].Name.ToString() -cne 'EtgMultiplayer' -or $ns[0].Members.Count -ne 1 -or
    $ns[0].Members[0].Identifier.ValueText -cne 'SteamP2PTransport' -or $ns[0].Members[0].Modifiers.ToString() -cne 'internal sealed') {
    throw 'Expected the sole namespace-level internal sealed transport, not a nested adapter or plugin partial'
}
$hostMembers = PluginMembers 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerHostContinuation.cs' @(
    'steamBackendTransportSlots','steamTransport','steamSocketsTransport','InstallSteamTransport',
    'SelectedSteamTransportInstance','SteamIdOfPeer','ForgetSteamPeerRecord')
$probe = PluginMembers ($net + 'EtgMultiplayerSteamBridge.cs') @('ProbeSendPolicy')
$fixture = @'
using System;
using Steamworks;
namespace EtgMultiplayer {
    internal sealed class EgmNetExports {}
    // Non-legacy dependency of the slots/host. Any accidental I/O through this double fails the proof.
    internal sealed class SteamSocketsTransport : ITransport {
        internal readonly ulong Context;
        internal readonly Func<double> Clock;
        internal int Closes, Disposals;
        internal SteamSocketsTransport(EgmNetExports exports, ulong token, Func<double> clock) { Context=token; Clock=clock; }
        public TransportState State { get { return TransportState.Closed; } }
        public int MaxDatagramBytes { get { return 1200; } }
        internal bool TryGetSteamId(PeerHandle p,out ulong id) { id=900; return p.id==90; }
        internal bool HasLivePeerForSteamId(ulong id,out PeerHandle p) { p=new PeerHandle{id=90}; return id==900; }
        public void Close(PeerHandle p,DisconnectReason reason) { if(p.id==90 && reason==DisconnectReason.LocalClose) Closes++; }
        public void Dispose() { Disposals++; }
        public ReceiveResult Receive(out ReceivedPacket p) { throw new NotSupportedException(); }
        public SendResult TrySend(PeerHandle p,TransportSendPolicy policy,byte[] data,int offset,int count) { throw new NotSupportedException(); }
    }
    public partial class EtgMultiplayerPlugin {
        private enum TransportKind { Steam }
        private sealed class Native { internal readonly EgmNetExports Exports=new EgmNetExports(); }
        private readonly Native steamSocketsNative=new Native();
        private readonly System.Diagnostics.Stopwatch profileClock=new System.Diagnostics.Stopwatch();
        private ulong steamSocketsContextToken=11;
        private string steamSocketsFailure="", lastLog="";
        private bool SteamSocketsBackendReady, UsesSteamTransport=true;
        private SteamBackendKind selected=SteamBackendKind.LegacyP2P;
        private SteamBackendKind SelectedSteamBackendKind() { return selected; }
        private string ActiveSteamTransportCapability { get { return SteamTransportCapabilities.For(selected); } }
        private string TransportName(TransportKind ignored) { return "steam"; }
        private void LogBoth(string value) { lastLog=value; }
        /* REAL HOST MEMBERS */

        private static int checks;
        private static void Must(bool ok,string label) { if(!ok) throw new Exception(label); checks++; }
        private static void Put(int channel,ulong id,byte[] data) {
            SteamNetworking.Inbox[channel].Enqueue(new SteamNetworking.Incoming {Peer=new CSteamID(id),Payload=data});
        }
        public static int RunW1610() {
            SteamNetworking.Reset();
            var p=new EtgMultiplayerPlugin(); var q=new EtgMultiplayerPlugin();
            var room=new SteamRoomDispositionCore();
            Must(p.SelectedSteamTransportInstance()==null && q.SelectedSteamTransportInstance()==null,"lazy slots");
            p.InstallSteamTransport(); var t=p.steamTransport; p.InstallSteamTransport();
            Must(t!=null && p.SelectedSteamTransportInstance()==t && q.steamTransport==null && t.State==TransportState.Closed &&
                p.lastLog.Contains("capability=p2p1") && SteamNetworking.AvailableCalls==0 && SteamNetworking.ReadCalls==0,"legacy install");
            string error; var remote=new CSteamID(7);
            Must(t.Listen() && t.State==TransportState.Listening && !t.Accept(new CSteamID(0),out error) && error=="empty-peer","listen");
            t.NotePeerFailed("7");
            Must(t.PeerFailed("7") && t.Accept(remote,out error) && error=="" && !t.PeerFailed("7") && t.State==TransportState.Connected,"accept clears failure");
            var h=t.HandleFor(remote); CSteamID resolved;
            Must(h.IsValid && h.endpoint==null && t.TryPeerId(h,out resolved) && resolved.m_SteamID==7 && p.SteamIdOfPeer(h)=="7","peer mapping");
            p.UsesSteamTransport=false; Must(p.SteamIdOfPeer(h)=="" ,"backend scope"); p.UsesSteamTransport=true;

            t.Clock=delegate {return 12.5;}; t.Authorize=delegate(string id){return id=="7";};
            Put(0,7,new byte[]{1,2}); Put(0,7,new byte[]{3}); Put(1,7,new byte[]{4});
            Must(t.PendingBytes==2 && ((IReceiveBacklogProbe)t).HasPendingReceive && SteamNetworking.ReadCalls==0 && t.PhysicalReceives==0,"probe does not read");
            ReceivedPacket first,next; SteamPacket native;
            Must(t.Receive(out first)==ReceiveResult.Packet && first.peer.Equals(h) && first.sender==null && !first.synthetic &&
                first.receivedAt==12.5 && first.offset==0 && first.count==2 && first.buffer[1]==2,"first owned packet");
            Must(t.TryReceiveSteam(out native) && native.channel==ChannelId.State && native.senderSteamId=="7" && native.buffer[0]==4 &&
                native.receivedAt==12.5 && !native.synthetic,"channel rotation");
            Must(t.Receive(out next)==ReceiveResult.Packet && next.buffer[0]==3 && !Object.ReferenceEquals(first.buffer,next.buffer) &&
                first.buffer[0]==1 && first.buffer[1]==2 && native.buffer[0]==4 && t.PhysicalReceives==3 && SteamNetworking.ReadCalls==3,"no probe alias");
            Put(3,8,new byte[]{5});
            Must(t.Receive(out next)==ReceiveResult.Rejected && next==null && SteamNetworking.Closed.Contains(8) && t.PeerCount==1 && t.PhysicalReceives==4,"unauthorized sender");
            Put(0,0,new byte[]{6});
            Must(t.Receive(out next)==ReceiveResult.Rejected && next==null && t.LastReceiveError=="bad-sender-id" && t.PhysicalReceives==5,"missing sender");
            Put(2,8,new byte[t.MaxDatagramBytes+1]); Put(2,7,new byte[]{7});
            Must(t.Receive(out next)==ReceiveResult.Rejected && next==null && t.OversizeDrained==1 && t.PhysicalReceives==5 &&
                t.LastReceiveError=="oversize-datagram:1201" && SteamNetworking.Closed.Count==2,"oversize drained, not delivered");
            Must(t.Receive(out next)==ReceiveResult.Packet && next.count==1 && next.buffer[0]==7 && t.PhysicalReceives==6,"queue continues");
            var policy=new TransportSendPolicy{Channel=ChannelId.Event,Delivery=DeliveryKind.ReliableNoNagle};
            Must(t.TrySend(h,policy,new byte[]{1,2,3},1,2)==SendResult.Sent && t.SendsSent==1 && SteamNetworking.Sends.Count==1 &&
                t.Receive(out next)==ReceiveResult.Empty && next==null && t.PhysicalReceives==6,"accepted send without delivery");

            for(ulong id=20;id<27;id++) Must(t.HandleFor(new CSteamID(id)).IsValid,"eight slots available");
            Must(t.PeerCount==8 && t.HandleFor(remote).Equals(h) && !t.HandleFor(new CSteamID(27)).IsValid && !t.HandleFor(new CSteamID(0)).IsValid,"bounded handles");
            t.NotePeerFailed("7"); p.ForgetSteamPeerRecord("7");
            Must(!t.PeerFailed("7") && t.PeerCount==7 && !t.TryPeerId(h,out resolved) && p.SteamIdOfPeer(h)=="" && SteamNetworking.Closed.Contains(7),"forgotten handle");
            var renewed=t.HandleFor(remote);
            Must(renewed.IsValid && !renewed.Equals(h) && t.PeerCount==8 && t.TrySend(h,policy,new byte[]{1},0,1)==SendResult.NotConnected,"old handle stays retired");
            int reads=SteamNetworking.ReadCalls, closes=SteamNetworking.Closed.Count;
            t.NotePeerFailed("7"); Put(0,7,new byte[SteamP2PTransport.ProbeBufferBytes+1]);
            Must(t.Receive(out next)==ReceiveResult.Fatal && next==null && t.State==TransportState.Failed && !t.Listen() &&
                t.OversizeUnreadable==1 && t.PhysicalReceives==6 && SteamNetworking.ReadCalls==reads && t.PeerCount==0 &&
                !t.PeerFailed("7") && SteamNetworking.Closed.Count==closes+8,"unreadable stops without truncation");
            p.steamBackendTransportSlots.RetireLegacy(room); p.steamBackendTransportSlots.RetireLegacy(room);
            Must(p.SelectedSteamTransportInstance()==null && t.State==TransportState.Closed && SteamNetworking.Closed.Count==closes+8,"retire idempotent");
            p.InstallSteamTransport(); var fresh=p.steamTransport;
            Must(fresh!=t && fresh.Accept(remote,out error) && fresh.HandleFor(remote).id!=renewed.id,"new install and new handle");
            fresh.Close(fresh.HandleFor(remote),DisconnectReason.LocalClose);
            Must(fresh.PeerCount==0 && fresh.State==TransportState.Listening,"last peer closed");
            fresh.Accept(remote,out error); fresh.NotePeerFailed("7"); closes=SteamNetworking.Closed.Count;
            p.steamBackendTransportSlots.RetireLegacy(room);
            Must(fresh.PeerCount==0 && fresh.State==TransportState.Closed && !fresh.PeerFailed("7") &&
                SteamNetworking.Closed.Count==closes+1 && p.steamTransport==null,"dispose live slot");

            q.selected=SteamBackendKind.Sockets; q.InstallSteamTransport();
            Must(q.steamTransport==null && q.SelectedSteamTransportInstance()==null && q.lastLog.Contains("not attempted"),"no fallback");
            q.SteamSocketsBackendReady=true; q.InstallSteamTransport(); var s=q.steamSocketsTransport; q.InstallSteamTransport();
            Must(s!=null && q.SelectedSteamTransportInstance()==s && q.steamTransport==null && s.Context==11 && s.Clock()==0 &&
                q.lastLog.Contains("capability=sns2"),"selected fake sockets slot");
            Must(q.SteamIdOfPeer(new PeerHandle{id=90})=="900" && q.SteamIdOfPeer(new PeerHandle{id=91})=="","sockets lookup");
            q.ForgetSteamPeerRecord("bad"); q.ForgetSteamPeerRecord("900"); q.steamBackendTransportSlots.RetireSockets(room);
            Must(s.Closes==1 && s.Disposals==1 && q.SelectedSteamTransportInstance()==null && room.Error=="","sockets retire");
            return checks;
        }
    }
}
'@
$projected = $fixture.Replace('/* REAL HOST MEMBERS */', (($hostMembers + $probe) -join [Environment]::NewLine))
$trees = [Collections.Generic.List[SyntaxTree]]::new()
foreach ($name in 'Transport','Protocol','ReliableStream','TransportPolicy','SteamLobby','SteamRoomDispositionCore','SteamBackendTransportSlotsCore') {
    $trees.Add((Tree (Source ($net + 'EtgMultiplayer' + $name + '.cs'))))
}
# Reuse the unmodified managed SDK, existing delivery matrix and audio ACK cases.
$trees.Add((Tree (Source 'src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs')))
$trees.Add((Tree (Source 'etg-test-lab/offline/Networking/SteamLegacyDeliveryTests.cs')))
$trees.Add((Tree $projected))
$refs = [Collections.Generic.List[MetadataReference]]::new()
foreach ($dll in Get-ChildItem (Join-Path $PSHOME 'ref') -File -Filter '*.dll') {
    $refs.Add([MetadataReference]::CreateFromFile($dll.FullName))
}
$opts = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary)
$base = [CSharpCompilation]::Create('W1610', $trees.ToArray(), $refs.ToArray(), $opts)
function Verify([string]$tag, [string]$unit, [string]$expect) {
    $stream = [IO.MemoryStream]::new()
    try {
        $emit = $base.WithAssemblyName('W1610_' + $tag).AddSyntaxTrees((Tree $unit)).Emit($stream)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $h = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        try { $count = $h::RunW1610() } catch {
            if (!$expect -or $_.Exception.GetBaseException().Message -cne $expect) { throw }
            Write-Output "EXPECTED $tag : $expect"
            return
        }
        if ($expect) { throw "Undetected control: $tag" }
        if ($h::Main() -ne 0) { throw 'Fake-SDK delivery matrix or audio ACK fixture failed' }
        Write-Output "W16-10 C#5 fake SDK: $count transport/slot checks"
    } finally { $stream.Dispose() }
}
Verify 'current' $legacy ''
Verify 'smaller_cap' ($legacy.Replace('handleIds.Count >= 8','handleIds.Count >= 7')) 'eight slots available'
Verify 'lost_timestamp' ($legacy.Replace('Clock == null ? 0d : Clock()','0d')) 'first owned packet'
'PASS T3-P3-W16-10: production transport/slots/host, 2/2 negative controls; no Steam, native sockets or game.'
