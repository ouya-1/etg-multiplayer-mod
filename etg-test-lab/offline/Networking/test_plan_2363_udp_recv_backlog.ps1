#requires -Version 7.0
# Exercise the production pump, deadlines and queues in memory, without Unity or sockets.
$ErrorActionPreference = 'Stop'
$src = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'
function Read-Unit($name) {
    $files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter "EtgMultiplayer$name.cs")
    if ($files.Count -ne 1) { throw "Expected one EtgMultiplayer$name.cs, found $($files.Count)" }
    $item = $files[0]
    if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Link: $name" }
    [IO.File]::ReadAllText($item.FullName)
}
function Slice($source,$start,$stop) {
    $i = $source.IndexOf($start,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing start $start" }
    $j = $source.IndexOf($stop,$i,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing end $stop" }
    $source.Substring($i,$j-$i)
}
$mod = Read-Unit Mod
$wire = Read-Unit Protocol
if ($wire -cnotmatch '(?m)^\s*public const byte Revision = 255;\s*$' -or
    $wire -cnotmatch '(?m)^\s*public const int CompatibilityRevision = 415;\s*$' -or
    $mod -cnotmatch '(?m)^\s*public const string PluginVersion = "0\.415\.0";\s*$') {
    throw 'Expected wire 255, compatibility 415 and plugin 0.415.0'
}

# Project the current production receive owner. As before, this scheduling fixture
# uses the real realtime/control policy, not the unrelated gameplay exemptions.
$flow = Read-Unit ModReceivePump
$method = 'internal static bool IsBudgetExemptDatagram('
$i = $flow.IndexOf($method,[StringComparison]::Ordinal)
if ($i -lt 0) { throw 'Missing production budget policy' }
$i = $flow.IndexOf('// R6-P12: the goop cell baseline',$i,[StringComparison]::Ordinal)
if ($i -lt 0) { throw 'Missing gameplay exemption boundary' }
$j = $flow.IndexOf('}',$i)
if ($j -lt 0) { throw 'Missing end of budget policy' }
$cs = @(
    ($flow.Substring(0,$i) + 'return false; ' + $flow.Substring($j))
    (Read-Unit TransportPolicy)
    (Read-Unit ReceiveLatencyCore)
    'namespace UnityEngine { static class Time { public static float unscaledDeltaTime=0.075f, realtimeSinceStartup, unscaledTime; } }'
    'namespace EtgMultiplayer {'
    (Slice (Read-Unit Transport) 'public enum TransportState' 'public struct TransportSendPolicy')
@'
    // The adapter only pops queue records. All time is virtual: 10 us per read,
    // 80 us per handler; 75 ms between frames. No I/O, sends, sleeps or real time.
    class EtgMultiplayerPlugin {
        internal enum TransportKind { Udp, Steam, Hybrid }
        internal static class ReceiveOpcode {
            public const int WorldEnvelopeSize=36;
            public const byte MsgWorldEnvelope=15, MsgGoopChunk=78, MsgEnemySnap=16,
                MsgGoopBaselineBegin=77, MsgGoopOps=80, MsgGoopRequest=81, MsgGoopBaselineApplied=82;
        }
    }
    class AuthoredAudioDeliveryWire { public const byte Message=191; }
    class Clock { public long ElapsedTicks; }
    struct PeerHandle { public bool IsValid {get{return true;}} public string endpoint {get{return "host:7777";}} public int id; }
    enum DisconnectReason { Expired }
    class Pool { public bool IsClosed; }
    class ReceivedPacket {
        public Pool Owner; public PeerHandle peer; public ulong connectionToken; public double receivedAt;
        public int offset, count=8; public byte[] buffer=new byte[8];
        public bool released;
        public void Release(){ UdpScheduleTrial.Check(!released,"double release"); released=true; }
    }
    interface IReceiveBacklogProbe { bool HasPendingReceive {get;} }
    interface ILanDrainReceive { ReceiveResult Receive(out ReceivedPacket p,ref bool drained); }
    interface ITransport { TransportState State {get;} int MaxDatagramBytes {get;} ReceiveResult Receive(out ReceivedPacket p); }
    class UdpTransport : ITransport, IReceiveBacklogProbe {
        public class Binding { public Binding Client {get{return this;}} public string LocalEndPoint="local:7778"; }
        public Binding client=new Binding();
        public Dictionary<string,int> handleIds=new Dictionary<string,int>();
        TransportState state=TransportState.Listening;
        public int PhysicalReceives,SendsSent,SendsAttempted,SendsFailed,ReceivesConnectionReset,ReceivesRefusedClosed;
'@
    (Slice (Read-Unit UdpTransport) 'internal string DescribeLink(' 'public int MaxDatagramBytes')
    (Slice (Read-Unit UdpTransport) 'public void Close(PeerHandle' 'public PeerHandle HandleFor(')
@'
        public Queue<ReceivedPacket> q = new Queue<ReceivedPacket>();
        public int PendingBytes { get { return q.Count*8; } }
        public bool HasPendingReceive { get { return q.Count!=0; } }
        public TransportState State { get { return TransportState.Connected; } }
        public int MaxDatagramBytes { get { return 65507; } }
        public int DeferredDrains, reads;
        public Clock clock;
        public ReceiveResult Receive(out ReceivedPacket p) {
            reads++; clock.ElapsedTicks+=10;
            p=q.Count==0 ? null : q.Dequeue();
            return p==null ? ReceiveResult.Empty : ReceiveResult.Packet;
        }
    }
    class SteamSocketsTransport : UdpTransport {
        public int ReceiveMessagesReceived, StagedCount, StagingCapacity;
        public bool IsCurrentReceivedPacket(ReceivedPacket p){return true;}
        public void SetReceiveBatchLimit(int n){}
    }
    sealed class UdpScheduleTrial : DatagramReceiveFlow.IPort {
    readonly DatagramReceiveFlow flow=new DatagramReceiveFlow();
    readonly ReceiveLatencyCore latency=new ReceiveLatencyCore();
    readonly Clock profileClock=new Clock();
    readonly UdpTransport activeTransport;
    bool IsClient=true;
    UdpScheduleTrial(){ activeTransport=new UdpTransport { clock=profileClock }; }
    public ITransport Transport { get { return activeTransport; } }
    public UdpTransport Udp { get { return activeTransport; } }
    public SteamSocketsTransport Sockets { get { return null; } }
    public EtgMultiplayerPlugin.TransportKind Kind { get { return EtgMultiplayerPlugin.TransportKind.Udp; } }
    public bool Client { get { return IsClient; } }
    public bool Ready { get { return true; } }
    public bool UsesSteam { get { return false; } } public bool UsesUdp { get { return true; } }
    public bool Profiling { get { return false; } }
    public long Ticks { get { return profileClock.ElapsedTicks; } }
    public double Seconds { get { return ProfileSeconds(Ticks); } }
    public double ProfileSeconds(long ticks){return ticks/1000000.0;}
    public bool IsSteam(PeerHandle peer){return false;}
    public bool Authorized(PeerHandle peer,byte[] b,int o,int c){return true;}
    public void Unexpected(){throw new Exception("unexpected Steam admission");}
    public void NoteOverflow(PeerHandle peer,byte type){throw new Exception("unexpected overflow");}
    public void ObserveHandler(double ms,byte type){latency.ObserveHandler(ms,type);}
    public void ObserveFrame(double ms){latency.ObserveFrame(ms);}
    public void ProfileDatagram(byte[] b,int o,int c,long start,long ticks){}
    public void PerfFrameItem(double t){} public void ProfileKernelPendingBytes(int n){}
    public void ProfileDeferred(){} public void PerfReceiveBytes(int n){} public void PerfReceive(double ms){}
    public void Log(string s){}
    internal static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    int frame, maxRtt, maxPending, maxWork, maxReads;
    int[] sent=new int[256], handled=new int[256];
    List<ReceivedPacket> records=new List<ReceivedPacket>();
    void Add(byte type){
        var p=new ReceivedPacket(); records.Add(p);
        p.buffer[0]=69;p.buffer[1]=84;p.buffer[2]=71;p.buffer[3]=77;p.buffer[4]=type;
        int id=sent[type]++; p.buffer[5]=(byte)id;p.buffer[6]=(byte)(id>>8);p.buffer[7]=(byte)(id>>16);
        activeTransport.q.Enqueue(p);
    }
    public void HandlePacket(byte[] b,int offset,int count,PeerHandle from){
        profileClock.ElapsedTicks+=80;
        byte type=b[4];int id=b[5]|(b[6]<<8)|(b[7]<<16);
        Check(handled[type]++==id,"loss, duplicate or reorder in stream "+type);
        // A heartbeat is sent just after the prior frame, every 13 frames.
        // Report the queue + polling component only, with an immediate echo.
        if(type==2)maxRtt=Math.Max(maxRtt,(frame-id*13+1)*75+(int)((profileClock.ElapsedTicks+999)/1000));
    }
    void Tick(){
        activeTransport.reads=0;profileClock.ElapsedTicks=0;
        flow.PumpReceive(this);
        maxWork=Math.Max(maxWork,(int)profileClock.ElapsedTicks);
        maxReads=Math.Max(maxReads,activeTransport.reads);
        maxPending=Math.Max(maxPending,activeTransport.q.Count+flow.deferredDatagrams.Count);
        Check(activeTransport.reads<=200 && profileClock.ElapsedTicks<=9090,"work not bounded");
        frame++;
    }
    void Run(bool adaptive){
        for(int i=0;i<260;i++){
            for(int j=0;j<26;j++)Add(1);
            Add(0xDE);Add(0x33); // reliable event, ACK
            for(int j=26;j<72;j++)Add(1);
            if(i%13==0){Add(2);Add(9);} // heartbeat, handshake
            if(!adaptive)flow.udpClientReceiveLimited=false; // fixed 2/3 ms reference
            Tick();
        }
        if(!adaptive){Check(maxPending>1000 && maxRtt>1000,"no baseline regression");return;}
        int drains=0;
        while(activeTransport.q.Count+flow.deferredDatagrams.Count>0 && drains++<4) Tick();
        Check(maxPending<100 && maxRtt<=160 && !flow.udpClientReceiveLimited,"queue or heartbeat delay");
        Check(flow.pumpOverflow==0 && flow.deferredQueueBytes==0 && flow.packetsIn==records.Count,"accounting");
        foreach(var p in records) Check(p.released,"packet leak");
        for(int i=0;i<256;i++)Check(sent[i]==handled[i],"missing type "+i);
        Check(flow.pumpDeferred>0 && flow.deferredDrainedPackets==flow.pumpDeferred,"deferred lane not exercised");
    }
    public static string Verify(){
        var udp=new UdpTransport{SendsAttempted=46,SendsSent=46};
        var peer=new PeerHandle{id=1};
        udp.handleIds[peer.endpoint]=1;
        udp.Close(peer,DisconnectReason.Expired);
        string link=udp.DescribeLink(peer);
        Check(udp.handleIds.Count==0 && link.Contains("local=local:7778") && link.Contains("target=host:7777")
            && link.Contains("rx=0 tx=46/46"),"expired handle preserves binding and traffic evidence");
        udp.handleIds[peer.endpoint]=2;
        udp.Close(peer,DisconnectReason.Expired);
        Check(udp.handleIds[peer.endpoint]==2,"late close preserves new peer");
        var old=new UdpScheduleTrial();old.Run(false);
        var now=new UdpScheduleTrial();now.Run(true);
        Check(DatagramReceiveFlow.UdpCatchUpSeconds(0.016f)==0 && DatagramReceiveFlow.UdpCatchUpSeconds(2f)+DatagramReceiveFlow.ReceiveHardSeconds<=0.009001,"cap");
        var host=new UdpScheduleTrial();host.IsClient=false;
        for(int j=0;j<120;j++)host.Add(1);
        host.Tick();host.Tick();Check(host.maxWork<=3090,"host budget");
        now.flow.udpClientReceiveLimited=true;now.flow.ClearDeferredDatagrams();
        Check(!now.flow.udpClientReceiveLimited,"reset");
        return "PASS #2363 C#5 75ms x260: peak pending "+old.maxPending+" -> "+now.maxPending+
            "; max modeled heartbeat RTT "+old.maxRtt+" -> "+now.maxRtt+"ms; reliable="+now.handled[222]+
            " ACK="+now.handled[51]+" handshake="+now.handled[9]+" heartbeat="+now.handled[2]+
            " missing=0; overflow="+now.flow.pumpOverflow+" maxWork="+now.maxWork+"us maxReads="+now.maxReads;
    }
}
public static class Regression2363 { public static string Verify() { return UdpScheduleTrial.Verify(); } }
}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.Regression2363]::Verify()
