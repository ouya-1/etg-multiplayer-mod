#requires -Version 7
# Offline in-memory C# 5 contract for #2101. No Unity or live connection required.
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$delivery = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerAuthoredAudioDelivery.cs')
$protocol = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerProtocol.cs')
$constants = foreach ($name in 'Revision','EnvelopeSize','DatagramBudget','MaxInnerPayload','Magic') {
    $line = [regex]::Match($protocol, "public const (?:byte|uint|int) $name = [^;]+;").Value
    if (!$line) { throw "Missing WireProtocol.$name" }
    $line
}
# Compile the live receive and send paths; replace only Unity's clock, scope and socket.
$transport = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerAuthoredAudioTransport.cs')
$methods = foreach ($name in 'HandleAuthoredAudioDelivery','FlushAuthoredAudioAck','TrySendAuthoredAudioAck') {
    $method = [regex]::Match($transport, "(?ms)^        internal void $name\(TransportPort port,.*?^        \}").Value
    if (!$method) { throw "Missing transport method: $name" }
    $method.Replace('internal void ', 'private void ')
}
$projectileGate = [regex]::Match($transport, '(?ms)^        private static bool ProjectileAudioFrame\(byte\[\] packet\).*?^        \}').Value
if (!$projectileGate) { throw 'Missing production ProjectileAudioFrame' }
$methods += $projectileGate
$hostSource = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs')
$debt = [regex]::Match($hostSource, '(?ms)^        internal sealed class AuthoredAudioBaselineDebtCore\b.*?^        private readonly AuthoredAudioBaselineDebtCore authoredAudioBaselineDebt = [^;]+;')
if (!$debt.Success) { throw 'Missing authored audio baseline debt owner' }
$fixture = @'
namespace EtgMultiplayer {
using W = AuthoredAudioDeliveryWire;
using PeerHandle = System.Int32;
using Sender = AuthoredAudioDeliverySender;
using Inbox = AuthoredAudioDeliveryInbox;
internal static class WireProtocol {
// constants
}
internal sealed class AudioEndpoint {
    const byte ProtocolRevision = WireProtocol.Revision;
    readonly object authoredAudioDeliveryLease = new object();
    readonly Inbox authoredAudioInbox = new Inbox();
    readonly bool authoredAudioSackEnabled;
    // baseline debt owner
    bool IsClient = true;
    const int manualPeer = 1;
    enum SendResult { Sent }
    class Clock { internal int frameCount; }
    readonly Clock Time = new Clock();
    // Project the gameplay-free seam of the extracted transport's port.
    // This ACK fixture has no admitted or retired projectile sources.
    sealed class Peer { internal readonly uint originBinding; internal Peer(uint binding) { originBinding=binding; } }
    sealed class TraceState { internal readonly Site7AudioTrace site7=new Site7AudioTrace(); }
    readonly TraceState traceState=new TraceState();
    readonly Dictionary<int,Peer> sources=new Dictionary<int,Peer>();
    struct TransportPort {
        readonly AudioEndpoint endpoint;
        internal TransportPort(AudioEndpoint endpoint) { this.endpoint = endpoint; }
        internal bool IsClient { get { return endpoint.IsClient; } }
        internal byte ProtocolRevision { get { return AudioEndpoint.ProtocolRevision; } }
        internal Inbox authoredAudioInbox { get { return endpoint.authoredAudioInbox; } }
        internal object authoredAudioDeliveryLease { get { return endpoint.authoredAudioDeliveryLease; } }
        internal bool authoredAudioSackEnabled { get { return endpoint.authoredAudioSackEnabled; } }
        internal AuthoredAudioBaselineDebtCore authoredAudioBaselineDebt { get { return endpoint.authoredAudioBaselineDebt; } }
        internal PeerHandle manualPeer { get { return AudioEndpoint.manualPeer; } }
        internal TraceState authoredAudioTransportState { get { return endpoint.traceState; } }
        internal Dictionary<int,Peer> remotePlayers { get { return endpoint.sources; } }
        internal bool RemoteIdentityAdmitted(int slot,uint binding,Peer peer) { throw new Exception("unexpected admitted projectile source in ACK fixture"); }
        internal bool RetiredProjectile(int slot,ulong binding) { return false; } // empty retired roster
        internal void TickAuthoredAudioPlayback() { } // no playback objects in this endpoint
        internal SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer) {
            return endpoint.TrySendWorldPacketToPeer(packet, peer);
        }
    }
    bool EnsureAuthoredAudioDeliveryScope(TransportPort port) { return true; }
    // Storage and acknowledgement remain production code; no Unity playback here.
    SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer) {
        if (peer!=manualPeer || packet==null || sent!=null) throw new Exception("bad or extra ACK");
        sent=packet; return SendResult.Sent;
    }
    byte[] sent;
    internal AudioEndpoint(bool enabled) { authoredAudioSackEnabled=enabled; authoredAudioInbox.Site7=traceState.site7; }
    internal byte[] Deliver(byte[] packet, int frame, out bool immediate) {
        sent=null; Time.frameCount=frame;
        var port=new TransportPort(this);
        HandleAuthoredAudioDelivery(port,packet);
        immediate=sent!=null;
        FlushAuthoredAudioAck(port,authoredAudioInbox,manualPeer);
        return sent;
    }
    // transport methods
}
public static class CumAck2101 {
    const byte Rev = WireProtocol.Revision;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    static byte[] Data(ulong stream, ulong n) {
        return W.Encode(new W.Frame { Kind=W.Event, Site=1, Stream=stream,
            Sequence=n, CaptureSequence=n, OwnerLease=1, EmitterLease=2, Guid="id", Name="play" }, Rev);
    }
    static byte[] Ack(ulong stream, ulong n, ulong bits) {
        return W.Encode(new W.Frame { Kind=W.Ack, Stream=stream, Sequence=n, Sack=bits, Cumulative=true },Rev);
    }
    static byte[] Send(Sender tx,float now,ulong expected) {
        ulong n; byte[] packet;
        Check(tx.TryBeginSend(now,out n,out packet) && n==expected,"send sequence");
        tx.Sent(n,now,true);
        return packet;
    }
    static void Pair(bool offer,bool accept) {
        Sender tx=new Sender(1,Rev,offer);
        AudioEndpoint endpoint=new AudioEndpoint(accept);
        bool cumulative=offer && accept;
        W.Frame f;
        for(ulong i=0;i<=2;i++) {
            if(i!=0) Check(tx.Enqueue(Data(1,i)),"enqueue");
            byte[] p=Send(tx,(float)i,i);
            Check(W.Validate(p,Rev) && W.TryRead(p,Rev,out f)
                && f.SackOffered==(offer && i==0),"Open-only capability");
            if(i==0) Check(p.Length==32 && p[9]==(offer?1:0),"Open byte");
            bool immediate;
            byte[] a=endpoint.Deliver(p,(int)i,out immediate);
            Check(a!=null && a.Length==(cumulative?40:32) && a[4]==0xC0 && immediate!=cumulative,
                "transport ACK selection");
            Check(W.Validate(a,Rev) && W.TryRead(a,Rev,offer,out f) && f.Kind==W.Ack
                && f.Cumulative==cumulative && f.Sequence==i && f.Sack==0,"ACK shape");
            if(!offer) Check(!tx.ReceiveAck(Ack(1,i,0)) && tx.Count==(i==0?0:1),"local 40 B gate");
            Check(tx.ReceiveAck(a) && tx.Count==0,"production ACK retirement");
            byte[] bad=(byte[])p.Clone(); bad[9]=(byte)(i==0?3:1);
            Check(!W.Validate(bad,Rev),"reserved bits");
            bad=(byte[])a.Clone(); bad[9]=1;
            Check(!W.Validate(bad,Rev) && !tx.ReceiveAck(bad),"ACK cannot advertise");
            Array.Resize(ref bad,39); bad[9]=0;
            Check(!W.Validate(bad,Rev) && !tx.ReceiveAck(bad),"bad length");
        }
        Console.WriteLine("Open offer={0}, receiver={1}: {2} B ACK",offer,accept,cumulative?40:32);
    }
    public static void Run() {
        byte[] p, a, other;
        ulong n;
        W.Frame f;
        foreach (bool offer in new bool[] { false,true })
            foreach (bool accept in new bool[] { false,true }) Pair(offer,accept);
        Sender tx=new Sender(9,Rev,true);
        Inbox rx=new Inbox(), peer=new Inbox();
        byte[] open=Send(tx,0,0);
        Check(rx.ReceiveNegotiated(open,Rev,true,out n) && rx.TryTakeAck(0,Rev,out a)
            && tx.ReceiveAck(a),"open ACK");
        for (ulong i=1;i<=64;i++) {
            Check(tx.Enqueue(Data(9,i)),"enqueue burst");
            p=Send(tx,1,i);
            if (i!=1) Check(rx.ReceiveNegotiated(p,Rev,true,out n),"store gap");
        }
        Check(!rx.TryBorrowHead(out p) && !rx.Retire(9,2),"no early playback");
        Check(!rx.ReceiveNegotiated(Data(9,65),Rev,true,out n),"window bound");
        Check(rx.ReceiveNegotiated(Data(9,64),Rev,true,out n) && rx.Count==63,"duplicate");
        Check(rx.TryTakeAck(1,Rev,out a) && a.Length==40 && a[4]==0xC0 && a[32]==254 && a[39]==255
            && W.TryRead(a,Rev,true,out f) && f.Sequence==0 && f.Sack==ulong.MaxValue-1,"LE64");
        Check(!W.TryRead(a,Rev,out f) && !tx.ReceiveAck(Ack(8,64,0))
            && !tx.ReceiveAck(Ack(9,65,0)) && tx.Count==64,"bad ACK");
        Check(tx.ReceiveAck(a) && tx.Count==1,"selective retire");
        byte[] nextOpen=Send(new Sender(10,Rev,true),0,0);
        Check(peer.ReceiveNegotiated(nextOpen,Rev,false,out n) && peer.TryTakeSingleAck(1,n,Rev,out other)
            && other.Length==32 && !tx.ReceiveAck(other) && !peer.TryTakeAck(1,Rev,out other),"independent peer");
        Check(tx.TryBeginSend(1.25f,out n,out p) && n==1,"lost data retry");
        tx.Sent(n,1.25f,true);
        Check(rx.ReceiveNegotiated(p,Rev,true,out n) && !rx.TryTakeAck(1,Rev,out a),"one per tick");
        Check(rx.TryTakeAck(2,Rev,out a),"lost ACK");
        for (ulong i=1;i<=64;i++)
            Check(rx.TryBorrowHead(out other) && W.Equal(other,Data(9,i)) && rx.Retire(9,i),"ordered playback");
        Check(tx.TryBeginSend(1.5f,out n,out p) && n==1,"lost ACK retry");
        tx.Sent(n,1.5f,true);
        Check(rx.ReceiveNegotiated(p,Rev,true,out n) && rx.Count==0 && rx.TryTakeAck(3,Rev,out a)
            && W.TryRead(a,Rev,true,out f) && f.Sequence==64 && f.Sack==0 && tx.ReceiveAck(a)
            && tx.Count==0,"retired duplicate re-ACK");
        Check(rx.ReceiveNegotiated(Data(9,66),Rev,true,out n)
            && rx.ReceiveNegotiated(open,Rev,true,out n) && rx.Count==1,"repeat open");
        Check(!rx.ReceiveNegotiated(Send(new Sender(9,Rev,false),0,0),Rev,true,out n)
            && rx.Count==1,"conflicting repeat Open");
        Check(rx.ReceiveNegotiated(nextOpen,Rev,true,out n) && rx.Count==0 && rx.RetiredCount==0
            && !rx.ReceiveNegotiated(open,Rev,true,out n)
            && rx.TryTakeAck(4,Rev,out a) && W.Equal(a,Ack(10,0,0)),"new stream");
        rx.RetryAck(10);
        Check(!rx.TryTakeAck(4,Rev,out a) && rx.TryTakeAck(5,Rev,out a),"failed-send pacing");
        rx.RetryAck(10);
        rx.Clear();
        Check(!rx.TryTakeAck(6,Rev,out a) && rx.ReceiveNegotiated(Send(new Sender(1,Rev,false),0,0),Rev,true,out n)
            && !rx.ReceiveNegotiated(Data(1,2),Rev,true,out n)
            && rx.TryTakeSingleAck(6,0,Rev,out a) && a.Length==32,"reconnect legacy");
        Check(Ack(0,0,0)==null && Ack(1,ulong.MaxValue-1,1)==null,"zero/wrap");
        Console.WriteLine("PASS #2101: 4 capability pairs, 32/40 B gates, SACK bit 63, loss, duplicates, order, pacing, peers, reset, wrap");
    }
}
}
'@
$fixture = $fixture.Replace('// baseline debt owner',$debt.Value)
$fixture = $fixture.Replace('// transport methods',($methods -join [Environment]::NewLine))
$fixture = $fixture.Replace('// constants',($constants -join [Environment]::NewLine))
Add-Type -TypeDefinition ($delivery + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5'
[EtgMultiplayer.CumAck2101]::Run()
