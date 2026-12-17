#requires -Version 7.0
# Exercise the production pump, deadlines and queues in memory, without Unity or sockets.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot -Parent) 'src'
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
    $wire -cnotmatch '(?m)^\s*public const int CompatibilityRevision = 410;\s*$' -or
    $mod -cnotmatch '(?m)^\s*public const string PluginVersion = "0\.410\.0";\s*$') {
    throw 'Expected wire 255, compatibility 410 and plugin 0.410.0'
}

# Project whole members from the receive partial, not text up to another partial's dispatcher.
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Unit ModReceivePump), $options)
$pump = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$names = foreach ($member in $pump.Members) {
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        $member.Declaration.Variables[0].Identifier.ValueText
    } else {
        $member.Identifier.ValueText
    }
}
function Pump-Members($first, $last = $first) {
    $i = [Array]::IndexOf($names, $first)
    $j = [Array]::LastIndexOf($names, $last)
    if ($i -lt 0 -or $j -lt $i) { throw "Missing receive members: $first through $last" }
    $range = foreach ($k in $i..$j) { $pump.Members[$k].ToString() }
    $range -join [Environment]::NewLine
}
$cs = @(
    'using System; using System.Collections.Generic; using System.Net.Sockets;'
    (Read-Unit TransportPolicy)
    'namespace EtgMultiplayer {'
    (Slice (Read-Unit Transport) 'public enum TransportState' 'public struct TransportSendPolicy')
    'public class Regression2363 {'
    ([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Unit ReceiveLatencyCore), $options).
        GetRoot().Members.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReceiveLatencyCore' }).ToString()
    'readonly ReceiveLatencyCore receiveLatencyCore = new ReceiveLatencyCore();'
    (Pump-Members MaxDatagramsPerFrame currentDatagramQueueDelay)
    (Pump-Members PendingDatagramDelayCore)
    (Pump-Members receivePumpBacklogPeakCore ReceivePumpBacklogPeakCore)
    (Pump-Members DeferredDatagram receivePreferDeferred)
    (Pump-Members ClearDeferredDatagrams)
    (Pump-Members InnerTypeOf)
    # Keep the real control / realtime budget checks, not the gameplay-specific exemptions.
    (Slice (Pump-Members IsBudgetExemptDatagram) 'private static bool IsBudgetExemptDatagram(' '// R6-P12: the goop cell baseline')
    'return false; }'
    (Pump-Members CountReceiveHardStop FinishReceiveFrame)
@'
    // The adapter only pops queue records. All time is virtual: 10 us per read,
    // 80 us per handler; 75 ms between frames. No I/O, sends, sleeps or real time.
    const int WorldEnvelopeSize=36;
    const byte MsgWorldEnvelope=15, MsgGoopChunk=78, MsgEnemySnap=16,
        MsgGoopBaselineBegin=77, MsgGoopOps=80, MsgGoopRequest=81, MsgGoopBaselineApplied=82;
    class AuthoredAudioDeliveryWire { public const byte Message=191; }
    enum TransportKind { Udp, Steam, Hybrid }
    TransportKind activeTransportKind=TransportKind.Udp;
    bool IsClient=true, UsesSteamTransport=false, UsesUdpTransport=true, TransportReady=true;
    class Clock {
        public long ElapsedTicks;
        public TimeSpan Elapsed { get { return TimeSpan.FromTicks(ElapsedTicks*10); } }
    }
    Clock profileClock=new Clock();
    class Time { public static float unscaledDeltaTime=0.075f, realtimeSinceStartup, unscaledTime; }
    static double ProfileSeconds(long ticks) { return ticks/1000000.0; }
    class Peer { }
    struct PeerHandle { public bool IsValid {get{return true;}} public object endpoint {get{return this;}} }
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    class Pool { public bool IsClosed; }
    class ReceivedPacket {
        public Pool Owner; public PeerHandle peer; public ulong connectionToken;
        public int offset, count=8; public byte[] buffer=new byte[8];
        public bool released;
        public void Release(){ Check(!released,"double release"); released=true; }
    }
    interface IReceiveBacklogProbe { bool HasPendingReceive {get;} }
    interface ILanDrainReceive { ReceiveResult Receive(out ReceivedPacket p,ref bool drained); }
    class Adapter : IReceiveBacklogProbe {
        public Queue<ReceivedPacket> q = new Queue<ReceivedPacket>();
        public int PendingBytes { get { return q.Count*8; } }
        public bool HasPendingReceive { get { return q.Count!=0; } }
        public TransportState State=TransportState.Connected;
        public int MaxDatagramBytes=65507, DeferredDrains, reads;
        public Clock clock;
        public ReceiveResult Receive(out ReceivedPacket p) {
            reads++; clock.ElapsedTicks+=10;
            p=q.Count==0 ? null : q.Dequeue();
            return p==null ? ReceiveResult.Empty : ReceiveResult.Packet;
        }
    }
    class SteamSocketsTransport : Adapter {
        public int ReceiveMessagesReceived, StagedCount, StagingCapacity;
        public bool IsCurrentReceivedPacket(ReceivedPacket p){return true;}
        public void SetReceiveBatchLimit(int n){}
    }
    SteamSocketsTransport steamSocketsTransport;
    Adapter udpTransport, activeTransport;
    Regression2363(){ activeTransport=udpTransport=new Adapter { clock=profileClock }; }
    long receiveFatal,receiveRejected,receivePhys,receiveStaged,receiveStagedFrames,packetsIn;
    long goopChunkReadFromSocket,snapReadFromSocket,goopChunkBacklogDrops,goopBaselineBacklogDrops;
    long goopOpBacklogDrops,goopChunkPumpDeferred,goopChunkHandedToPacket,pumpFramesWithLeftover;
    long pumpLeftoverPeak,goopChunkPumpLeftover;
    bool profileEnabled;
    void ProfileDatagram(byte[] b,int o,int c,long start,long ticks){}
    void PerfFrameItem(double t){} void ProfileKernelPendingBytes(int n){}
    void ProfileDeferred(){} void PerfReceiveBytes(int n){} void PerfReceive(double ms){}
    void LogBoth(string s){} bool AuthorizeReceivedDatagram(ReceivedPacket p){return true;}
    long PacketReceivedTicks(ReceivedPacket p,long t){return t;}
    void NoteUntoleratedDrop(Peer p,byte t,string s){throw new Exception(s);}
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    int frame, maxRtt, maxPending, maxWork, maxReads;
    int[] sent=new int[256], handled=new int[256];
    List<ReceivedPacket> records=new List<ReceivedPacket>();
    void Add(byte type){
        var p=new ReceivedPacket(); records.Add(p);
        p.buffer[0]=69;p.buffer[1]=84;p.buffer[2]=71;p.buffer[3]=77;p.buffer[4]=type;
        int id=sent[type]++; p.buffer[5]=(byte)id;p.buffer[6]=(byte)(id>>8);p.buffer[7]=(byte)(id>>16);
        activeTransport.q.Enqueue(p);
    }
    void HandlePacket(byte[] b,int offset,int count,PeerHandle from){
        profileClock.ElapsedTicks+=80;
        byte type=b[4];int id=b[5]|(b[6]<<8)|(b[7]<<16);
        Check(handled[type]++==id,"loss, duplicate or reorder in stream "+type);
        // A heartbeat is sent just after the prior frame, every 13 frames.
        // Report the queue + polling component only, with an immediate echo.
        if(type==2)maxRtt=Math.Max(maxRtt,(frame-id*13+1)*75+(int)((profileClock.ElapsedTicks+999)/1000));
    }
    void Tick(){
        activeTransport.reads=0;profileClock.ElapsedTicks=0;
        PumpReceive();
        maxWork=Math.Max(maxWork,(int)profileClock.ElapsedTicks);
        maxReads=Math.Max(maxReads,activeTransport.reads);
        maxPending=Math.Max(maxPending,activeTransport.q.Count+deferredDatagrams.Count);
        Check(activeTransport.reads<=200 && profileClock.ElapsedTicks<=9090,"work not bounded");
        frame++;
    }
    void Run(bool adaptive){
        for(int i=0;i<260;i++){
            for(int j=0;j<26;j++)Add(1);
            Add(0xDE);Add(0x33); // reliable event, ACK
            for(int j=26;j<72;j++)Add(1);
            if(i%13==0){Add(2);Add(9);} // heartbeat, handshake
            if(!adaptive)udpClientReceiveLimited=false; // fixed 2/3 ms reference
            Tick();
        }
        if(!adaptive){Check(maxPending>1000 && maxRtt>1000,"no baseline regression");return;}
        int drains=0;
        while(activeTransport.q.Count+deferredDatagrams.Count>0 && drains++<4) Tick();
        Check(maxPending<100 && maxRtt<=160 && !udpClientReceiveLimited,"queue or heartbeat delay");
        Check(pumpOverflow==0 && deferredQueueBytes==0 && packetsIn==records.Count,"accounting");
        foreach(var p in records) Check(p.released,"packet leak");
        for(int i=0;i<256;i++)Check(sent[i]==handled[i],"missing type "+i);
        Check(pumpDeferred>0 && deferredDrainedPackets==pumpDeferred,"deferred lane not exercised");
    }
    public static string Verify(){
        var old=new Regression2363();old.Run(false);
        var now=new Regression2363();now.Run(true);
        Check(UdpCatchUpSeconds(0.016f)==0 && UdpCatchUpSeconds(2f)+ReceiveHardSeconds<=0.009001,"cap");
        var host=new Regression2363();host.IsClient=false;
        for(int j=0;j<120;j++)host.Add(1);
        host.Tick();host.Tick();Check(host.maxWork<=3090,"host budget");
        now.udpClientReceiveLimited=true;now.ClearDeferredDatagrams();
        Check(!now.udpClientReceiveLimited,"reset");
        return "PASS #2363 C#5 75ms x260: peak pending "+old.maxPending+" -> "+now.maxPending+
            "; max modeled heartbeat RTT "+old.maxRtt+" -> "+now.maxRtt+"ms; reliable="+now.handled[222]+
            " ACK="+now.handled[51]+" handshake="+now.handled[9]+" heartbeat="+now.handled[2]+
            " missing=0; overflow="+now.pumpOverflow+" maxWork="+now.maxWork+"us maxReads="+now.maxReads;
    }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.Regression2363]::Verify()
