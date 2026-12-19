#requires -Version 7.0
# W14-06: exercise the frozen and extracted host through their actual private entry points.
# No files emitted. Native time, game state, transport receipts and governor admission are controlled.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$path = 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMineFlayerTrailHost.cs'
$base = 'af12e68697c68fd1a7972e2fa01c7e9df9ecf9db'
function Read-Source([string]$p) { [IO.File]::ReadAllText((Join-Path $root $p)) }
function Frozen([string]$p) {
    $lines = git --no-optional-locks -C $root show ($base + ':' + $p)
    if ($LASTEXITCODE) { throw "Missing W14 baseline input: $base $p" }
    $lines -join [char]10
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $options)
    $bad = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
    $t.GetRoot()
}
function Node($parent, [string]$name) {
    $hit = @($parent.Members | Where-Object { $_.Identifier.Text -ceq $name -or $_.Declaration.Variables.Identifier.Text -ccontains $name })
    if ($hit.Count -ne 1) { throw "Missing or ambiguous member: $name" }
    $hit[0]
}
function TypeNode([string]$s, [string]$name) { Node ((Parse $s).Members[0]) $name }
function Members($owner, $names) { foreach ($name in $names) { (Node $owner $name).ToString() } }

$old = (Frozen $path).Replace('public partial class EtgMultiplayerPlugin','public partial class BeforePlugin')
$domain = Read-Source $path
$file = (Parse $domain).Members[0]
$pump = Node $file 'MineFlayerTrailHostPump'
if ($file.Name.ToString() -cne 'EtgMultiplayer' -or $file.Members.Count -ne 1 -or
    $pump.Modifiers.ToString() -cne 'internal static') { throw 'Host.cs must contain only the namespace-level pump' }
$boss = TypeNode (Read-Source 'src/Gameplay/Combat/EtgMultiplayerBossChildren.cs') 'EtgMultiplayerPlugin'
$box = Node $boss 'MineFlayerTrailHostState'
$oldHost = TypeNode $old 'BeforePlugin'
$oldBox = Node $oldHost 'MineFlayerTrailHostState'
$bossBefore = Frozen 'src/Gameplay/Combat/EtgMultiplayerBossChildren.cs'
function InstanceFields($owner) {
    foreach ($f in $owner.Members) {
        if ($f -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $f.Modifiers.Text -notcontains 'static' -and $f.Modifiers.Text -notcontains 'const') { $f.ToString() }
    }
}
$oldBoss = TypeNode $bossBefore 'EtgMultiplayerPlugin'
$oldFields = @(InstanceFields $oldBoss) + @(InstanceFields $oldHost)
$newFields = @(InstanceFields $boss)
if ((($oldFields | Sort-Object -CaseSensitive) -join '|') -cne
    (($newFields | Sort-Object -CaseSensitive) -join '|')) { throw 'Direct plugin instance storage changed' }
# Verify all census field declarations, ordering, visibility and initializers at the retained owner.
if ($box.Modifiers.ToString() -cne 'private sealed' -or
    (($box.Members | ForEach-Object ToString) -join '|') -cne (($oldBox.Members | ForEach-Object ToString) -join '|') -or
    @($box.Members.Declaration.Variables).Count -ne 13) { throw 'Mine Flayer census storage drift' }
$bindings = Members $boss @('MineFlayerTrailHostState','mineFlayerTrailHostState','mineFlayerTrailPending',
    'MineFlayerTrailHostScope','MineFlayerTrailScopeMatches','MineFlayerTrailPumpPort','TickMineFlayerTrailSender',
    'SendMineFlayerTrailPacket','ClearMineFlayerTrailSender')
$enemy = 'src/Gameplay/ItemsAndOther/Enemies/'
$capPath = $enemy+'EtgMultiplayerMineFlayerTrailCapture.cs'
$visualPath = 'src/Presentation/EtgMultiplayerEnemyVisuals.cs'
$capNames = @('MineFlayerTrailCapture','CanCaptureMineFlayerTrails')
$oldCap = TypeNode (Frozen $capPath) 'EtgMultiplayerPlugin'
$oldVisual = TypeNode (Frozen $visualPath) 'EtgMultiplayerPlugin'
$oldCommon = @(Members $oldCap $capNames) + @((Node $oldVisual 'PublishMineFlayerTrailCapture').ToString())

# W15 keeps the concrete record private on the host; its real fields now live on the loop's base type.
$capUnit = Parse (Read-Source $capPath)
$loop = Node ($capUnit.Members[0]) 'MineFlayerTrailCaptureLoop'
$record = Node $loop 'Capture'
$netAlias = @($capUnit.Usings | Where-Object { $_.Alias -and $_.Alias.Name.Identifier.ValueText -ceq 'NetworkProjectile' })
if ($netAlias.Count -ne 1 -or $loop.Modifiers.ToString() -cne 'internal static' -or
    $record.Modifiers.ToString() -cne 'internal abstract') { throw 'Missing standalone capture loop record or projectile alias' }
$cap = TypeNode (Read-Source ($enemy+'EtgMultiplayerHelicopterSnow.cs')) 'EtgMultiplayerPlugin'
$visual = TypeNode (Read-Source 'src/Presentation/EtgMultiplayerWeaponNativeVfx.cs') 'EtgMultiplayerPlugin'
$common = @(Members $cap $capNames) + @((Node $visual 'PublishMineFlayerTrailCapture').ToString())
$publish = Node (TypeNode (Read-Source 'src/Networking/EtgMultiplayerMineFlayerTrailTransport.cs') 'MineFlayerTrailTransport') 'Publish'
$sampler = TypeNode (Read-Source ($enemy+'EtgMultiplayerMineFlayerTrailSampler.cs')) 'MineFlayerTrailSampler'
$samples = @($sampler.Members | Where-Object { $_.Identifier.Text -cin 'Snapshot','Finite','Valid' -or
    $_.Declaration.Variables.Identifier.Text -ccontains 'MaxVertices' } | ForEach-Object ToString)
$wire = Read-Source 'src/Networking/EtgMultiplayerMineFlayerTrailWire.cs'
$sender = Read-Source ($enemy+'EtgMultiplayerMineFlayerTrailSender.cs')
$protocol = TypeNode (Read-Source 'src/Networking/EtgMultiplayerProtocol.cs') 'WireProtocol'
$constants = Members $protocol @('Revision','CompatibilityRevision','Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload')
$transport = (Parse (Read-Source 'src/Networking/EtgMultiplayerTransport.cs')).Members[0]
$handles = Members $transport @('PeerHandle','SendResult')

$engine = @'
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} }
    public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} }
    public struct Color { public float r,g,b,a; public Color(float r,float g,float b,float a){this.r=r;this.g=g;this.b=b;this.a=a;} }
}
class GameManager { public static GameManager Instance; public object Dungeon; public bool IsLoadingLevel; }
class Projectile {} class AIActor {}
namespace EtgMultiplayer {
    class FrameWorkGovernor {
        public const int PhaseMesh=1, WorkClassBulk=2;
        public uint FrameId;
        public int Budget=int.MaxValue, Enters, Exits, Grants, Settles, Defers, Depth, Open;
        double entered;
        public void Enter(int phase,double t) {
            if(phase!=PhaseMesh || Depth!=0 || t<0)throw new Exception("phase entry");
            entered=t; Depth++; Enters++;
        }
        public void Exit(double t) {
            if(Depth!=1 || Open!=0 || t<entered)throw new Exception("phase exit / leaked reservation");
            Depth--; Exits++;
        }
        public double WorkEstimateMs(int k){if(k!=WorkClassBulk || Depth!=1)throw new Exception("estimate");return .25;}
        public bool TryReserveWork(int k,double est,double t){
            if(k!=WorkClassBulk || Depth!=1 || est!=.25 || t<entered)throw new Exception("reserve");
            if(Budget==0)return false;
            Budget--; Open++; Grants++; return true;
        }
        public void NoteWorkDeferred(int k){if(k!=WorkClassBulk || Open!=0)throw new Exception("defer"); Defers++;}
        public void SettleWork(int k,double est,double elapsed){
            if(k!=WorkClassBulk || Open!=1 || est!=.25 || elapsed<0)throw new Exception("settle");
            Open--; Settles++;
        }
    }
}
'@

$cases = @'
public partial class PLUGIN {
    private const float PeerTimeout=5f;
    private const byte ProtocolRevision=WireProtocol.Revision;
    private sealed class Peer { public int assignedSlot; public float lastRx; }
    internal sealed partial class NetworkProjectile {}
    private struct Attempt { public uint id,sequence; public bool end; public int peer,length; public float x; }
    private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    private FrameWorkGovernor workGovernor;
    private readonly List<Attempt> attempts=new List<Attempt>();
    private int hostFloorCounter, checks, clears, logs;
    private bool IsClient, hosting, sessionStarted, ready, throwSend, throwLog;
    private Guid wireSessionId;
    private uint sessionEpoch;
    private SendResult result;
    private bool CanCreateEnemyDummies(){return ready;}
    private void ClearMineFlayerTrailCaptures(){clears++;}
    private void MineFlayerTrailCaptureFailed(object error){throw new Exception("unexpected publish failure: "+error);}
    private void LogBoth(string message){
        if(!message.StartsWith("Mine Flayer trail send failed:"))throw new Exception("wrong diagnostic");
        logs++; if(throwLog)throw new Exception("logger fault");
    }
    private SendResult TrySendWorldPacketToPeer(byte[] packet,PeerHandle peer){
        if(workGovernor.Depth!=1 || workGovernor.Open!=1)throw new Exception("send without reservation");
        MineFlayerTrailWire.Header h;
        if(!MineFlayerTrailWire.TryHeader(packet,ProtocolRevision,out h) || h.Owner!=7 || h.Template!=9)
            throw new Exception("bad encoded capture");
        attempts.Add(new Attempt{id=h.ProjectileId,sequence=h.Sequence,end=h.Ended,peer=peer.id,length=packet.Length,
            x=h.Ended ? 0 : BitConverter.ToSingle(packet,MineFlayerTrailWire.HeaderSize)});
        if(throwSend)throw new InvalidOperationException("transport fault");
        return result;
    }
    void Check(bool ok,string why){if(!ok)throw new Exception(GetType().Name+": "+why);checks++;}
    void PeerAt(int id,int slot,float rx){peers.Add(new PeerHandle{id=id},new Peer{assignedSlot=slot,lastRx=rx});}
    void Fresh(){
        ClearMineFlayerTrailSender(); peers.Clear(); attempts.Clear(); clears=logs=0;
        workGovernor=new FrameWorkGovernor(); GameManager.Instance=new GameManager{Dungeon=new object()};
        wireSessionId=new Guid("11111111-1111-1111-1111-111111111111"); sessionEpoch=7; hostFloorCounter=4;
        ready=hosting=sessionStarted=true; IsClient=throwSend=throwLog=false; result=SendResult.Sent;
        PeerAt(42,1,0); Time.unscaledTime=0; TickMineFlayerTrailSender();
        Check(MineFlayerTrailHostScope() && !mineFlayerTrailHostState.mineFlayerTrailPumped &&
            workGovernor.Enters==0,"idle binding must not spend the governor frame");
    }
    static MineFlayerTrailSampler.Snapshot Mesh(uint seq) {
        var m=new MineFlayerTrailSampler.Snapshot{Count=4,Visible=true,Positions=new Vector3[4],UV=new Vector2[4],Colors=new Color[4]};
        m.Positions[0]=new Vector3(seq,4,5);return m;
    }
    MineFlayerTrailCapture Stage(uint id,uint seq,bool end,float at){
        var c=new MineFlayerTrailCapture{id=id,sequence=seq,ended=end,owner=7,template=9,
            floor=hostFloorCounter,sampledAt=at,frame=end ? null : Mesh(seq)};
        PublishMineFlayerTrailCapture(c);return c;
    }
    void Next(float now){workGovernor.FrameId++;Time.unscaledTime=now;TickMineFlayerTrailSender();}
    bool Saw(uint id,uint seq,bool end){
        foreach(var a in attempts) if(a.id==id && a.sequence==seq && a.end==end &&
            a.peer==42 && a.length==(end ? 32 : 176) && (end || a.x==seq))return true;
        return false;
    }
    void Balanced(){Check(workGovernor.Enters==workGovernor.Exits && workGovernor.Grants==workGovernor.Settles &&
        workGovernor.Depth==0 && workGovernor.Open==0 && mineFlayerTrailHostState.mineFlayerTrailQueued.Count==0,"unbalanced exit");}
    void Ordering(){
        Fresh(); PeerAt(2,0,0);PeerAt(3,4,0);PeerAt(4,1,PeerTimeout);
        result=SendResult.WouldBlock; Stage(10,1,false,0);var old=Stage(20,1,false,0);Next(0);
        Check(attempts.Count==1 && mineFlayerTrailPending.Count==0 && mineFlayerTrailHostState.mineFlayerTrailSender.HasPending,
            "seed unsent old geometry");
        old.frame.Positions[0].x=999;
        var cached=mineFlayerTrailHostState.mineFlayerTrailSend;
        var replacement=Stage(20,2,false,.01f);Stage(10,2,true,.01f);attempts.Clear();
        result=SendResult.Sent;Time.unscaledTime=.01f;TickMineFlayerTrailSender();
        Check(workGovernor.Enters==1 && attempts.Count==0 && mineFlayerTrailPending.Count==2,"same governor frame serviced twice");
        Next(.01f);
        Check(attempts.Count==2 && Saw(10,2,true) && Saw(20,1,false) && !Saw(10,1,false) && !Saw(20,2,false),
            "End did not cancel old flight / old geometry not served before replacement");
        Check(mineFlayerTrailPending.Count==0 && mineFlayerTrailHostState.mineFlayerTrailSender.HasPending,"replacement lost");
        replacement.frame.Positions[0].x=888;attempts.Clear();Next(.02f);
        Check(attempts.Count==1 && Saw(20,2,false),"send of owned replacement encoding");
        Check(Object.ReferenceEquals(cached,mineFlayerTrailHostState.mineFlayerTrailSend) &&
            mineFlayerTrailHostState.mineFlayerTrailPeers.Count==1,"delegate reuse / peer eligibility");
        Balanced();
    }
    void Clocks(){
        Fresh();Time.unscaledTime=.15f;TickMineFlayerTrailSender();
        var c=Stage(5,1,false,.15f);
        foreach(float bad in new float[]{.14f,float.NaN,float.PositiveInfinity}){
            Next(bad);
            Check(attempts.Count==0 && workGovernor.Enters==0 && mineFlayerTrailHostState.mineFlayerTrailHostClock==.15f &&
                Object.ReferenceEquals(mineFlayerTrailPending[5],c),"backward or nonfinite host clock consumed work");
        }
        Next(.15f);Check(Saw(5,1,false),"equal monotone host clock should resume");
        Fresh();Stage(1,1,true,0);Stage(2,1,false,float.NaN);Stage(3,1,false,float.NegativeInfinity);
        Stage(4,1,false,.25f);Stage(5,1,false,.00001f);Stage(6,1,false,.20f).floor--;
        Next(MineFlayerTrailSender.SendSeconds);
        Check(attempts.Count==1 && Saw(5,1,false) && mineFlayerTrailPending.Count==0 &&
            workGovernor.Grants==2,"age at threshold, just under, nonfinite, future or wrong floor");
        Balanced();
    }
    void Budgets(){
        Fresh();var c=Stage(16,1,false,0);workGovernor.Budget=0;Next(.01f);
        Check(Object.ReferenceEquals(mineFlayerTrailPending[16],c) && attempts.Count==0 &&
            workGovernor.Defers==1 && workGovernor.Grants==0,"denied encoding consumed capture");
        workGovernor.Budget=1;Next(.02f);
        Check(mineFlayerTrailPending.Count==0 && attempts.Count==0 && mineFlayerTrailHostState.mineFlayerTrailSender.HasPending &&
            workGovernor.Defers==2 && workGovernor.Grants==1,"denied send lost in-flight packet");
        workGovernor.Budget=1;Next(.03f);
        Check(Saw(16,1,false) && workGovernor.Grants==2 && !mineFlayerTrailHostState.mineFlayerTrailSender.HasPending,"retry exact pending flight");
        Balanced();
        Fresh();peers.Clear();PeerAt(2,1,PeerTimeout);c=Stage(21,1,false,.01f);Next(.01f);
        Check(mineFlayerTrailPending.Count==1 && Object.ReferenceEquals(mineFlayerTrailPending[21],c) &&
            workGovernor.Grants==0,"no eligible peers consumed work");
        PeerAt(42,3,PeerTimeout-.001f);Next(.02f);Check(attempts.Count==1 && Saw(21,1,false),"late eligible peer");
        Fresh();PeerAt(2,1,0);PeerAt(3,2,0);PeerAt(4,3,0);Stage(22,1,false,0);Next(0);
        Check(!mineFlayerTrailHostState.mineFlayerTrailBound && mineFlayerTrailPending.Count==0 &&
            workGovernor.Enters==0 && clears==0,"invalid peer set clears sender before governor");
    }
    void Scopes(){
        for(int k=0;k<4;k++){
            Fresh();result=SendResult.WouldBlock;Stage(30,5,false,0);Next(.1f);Stage(31,1,false,.1f);attempts.Clear();
            if(k==0)GameManager.Instance.Dungeon=new object();if(k==1)sessionEpoch++;
            if(k==2)wireSessionId=new Guid("22222222-2222-2222-2222-222222222222");if(k==3)hostFloorCounter++;
            Check(!MineFlayerTrailHostScope(),"old scope still visible");
            Stage(32,1,false,.1f);Check(!mineFlayerTrailPending.ContainsKey(32),"out-of-scope Publish");
            Next(.09f);Check(clears==0 && mineFlayerTrailHostState.mineFlayerTrailSender.Count==1,"rewound clock rebound world early");
            Next(.11f);
            Check(clears==1 && MineFlayerTrailHostScope() && attempts.Count==0 && mineFlayerTrailPending.Count==0 &&
                mineFlayerTrailHostState.mineFlayerTrailSender.Count==0 && !mineFlayerTrailHostState.mineFlayerTrailPumped,
                "changed scope retained old owners");
            result=SendResult.Sent;Stage(30,1,false,.11f);TickMineFlayerTrailSender();
            Check(Saw(30,1,false),"new scope rejected reused owner ID and sequence");Balanced();
        }
        for(int k=0;k<9;k++){
            Fresh();result=SendResult.WouldBlock;Stage(40,1,false,0);Next(0);Stage(41,1,false,0);
            if(k==0)IsClient=true;if(k==1)hosting=false;if(k==2)sessionStarted=false;if(k==3)ready=false;
            if(k==4)GameManager.Instance=null;if(k==5)GameManager.Instance.IsLoadingLevel=true;
            if(k==6)GameManager.Instance.Dungeon=null;if(k==7)sessionEpoch=0;if(k==8)wireSessionId=Guid.Empty;
            Next(.01f);Next(.02f);
            Check(clears==1 && !mineFlayerTrailHostState.mineFlayerTrailBound && mineFlayerTrailPending.Count==0 &&
                mineFlayerTrailHostState.mineFlayerTrailSender.Count==0 && workGovernor.Enters==1,"invalid host scope "+k);
        }
    }
    void ErrorsAndOwnership(){
        Fresh();var other=new PLUGIN();
        var f=GetType().GetField("mineFlayerTrailHostState",BindingFlags.Instance|BindingFlags.NonPublic);
        var map=GetType().GetField("mineFlayerTrailPending",BindingFlags.Instance|BindingFlags.NonPublic);
        Check(f.IsPrivate && f.IsInitOnly && f.FieldType.IsNestedPrivate && f.FieldType.FullName==GetType().FullName+"+MineFlayerTrailHostState" &&
            map.IsPrivate && map.IsInitOnly && map.FieldType==typeof(Dictionary<uint,MineFlayerTrailCapture>) &&
            typeof(MineFlayerTrailCapture).IsNestedPrivate,"census field identity and private capture dictionary");
        Check(other.mineFlayerTrailHostState!=mineFlayerTrailHostState && other.mineFlayerTrailPending!=mineFlayerTrailPending &&
            other.mineFlayerTrailHostState.mineFlayerTrailSender!=mineFlayerTrailHostState.mineFlayerTrailSender &&
            other.mineFlayerTrailHostState.mineFlayerTrailQueued!=mineFlayerTrailHostState.mineFlayerTrailQueued &&
            other.mineFlayerTrailHostState.mineFlayerTrailPeers!=mineFlayerTrailHostState.mineFlayerTrailPeers,"mutable storage shared across plugins");
        throwSend=throwLog=true;
        for(uint i=0;i<10;i++){Stage(50+i,1,false,0);Next(.01f);}
        Check(logs==8 && workGovernor.Grants==20 && workGovernor.Settles==20 && mineFlayerTrailHostState.mineFlayerTrailHostErrors==10 &&
            mineFlayerTrailPending.Count==0 && mineFlayerTrailHostState.mineFlayerTrailSender.AbortedFlights==10,"exception cleanup and capped failures");
        Balanced();var callback=mineFlayerTrailHostState.mineFlayerTrailSend;
        ClearMineFlayerTrailSender();
        Check(!mineFlayerTrailHostState.mineFlayerTrailPumped && mineFlayerTrailHostState.mineFlayerTrailHostErrors==0 &&
            mineFlayerTrailHostState.mineFlayerTrailWorld==null && mineFlayerTrailHostState.mineFlayerTrailSession==Guid.Empty &&
            mineFlayerTrailHostState.mineFlayerTrailEpoch==0 && mineFlayerTrailHostState.mineFlayerTrailHostClock==0 &&
            mineFlayerTrailHostState.mineFlayerTrailSender.Count==0 && Object.ReferenceEquals(callback,mineFlayerTrailHostState.mineFlayerTrailSend),
            "clear state without replacing the per-instance callback");
    }
    void DeniedHotPath(){
        Fresh();var c=Stage(100,1,false,0);workGovernor.Budget=0;
        for(int i=0;i<4096;i++)Next(.01f);
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<16384;i++)Next(.01f);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes==0 && Object.ReferenceEquals(mineFlayerTrailPending[100],c) && workGovernor.Defers==20480,"denied hot path: allocated="+bytes);
        Balanced();
    }
    public int Verify(){Ordering();Clocks();Budgets();Scopes();ErrorsAndOwnership();DeniedHotPath();return checks;}
}
'@
# Inject a failing generic frame projection *inside* its admitted reservation.
# A second fake capture record type also proves the pump does not depend on the plugin's private one.
$projectionCases = @'
public static class W14ProjectionCases {
    sealed class Journal {
        internal int Frames, Errors; internal Exception Error; internal bool Fail=true;
        internal readonly Func<PeerHandle,byte[],SendResult> Send=delegate { return SendResult.Sent; };
    }
    struct Port : MineFlayerTrailHostPump.IPort<int> {
        readonly Journal j;
        internal Port(Journal j){this.j=j;}
        public bool Ended(int key){return key==1;} public bool OnHostFloor(int key){return true;}
        public float SampledAt(int key){return key==1 ? 0f : .2f;}
        public MineFlayerTrailWire.Frame Frame(int key){
            j.Frames++; if(j.Fail)throw new InvalidOperationException("projection fault");return null;
        }
        public Func<PeerHandle,byte[],SendResult> Send{get{return j.Send;}}
        public void Failed(Exception error){j.Errors++;j.Error=error;}
    }
    static void Require(bool b,string msg){if(!b)throw new Exception(msg);}
    public static int Verify(){
        var j=new Journal();var p=new Port(j);var queue=new Dictionary<uint,int>{{1,1},{2,2}};
        var removed=new List<uint>();var peers=new List<PeerHandle>{new PeerHandle{id=42}};
        var sender=new MineFlayerTrailSender();var g=new FrameWorkGovernor{Budget=0};
        Require(sender.SetPeers(peers),"probe peers");
        MineFlayerTrailHostPump.Run(p,sender,queue,removed,peers,g,WireProtocol.Revision,.2f);
        Require(j.Frames==0 && g.Defers==1 && queue.Count==1 && queue[2]==2,"expired/denied frame materialized");
        g.Budget=1;
        MineFlayerTrailHostPump.Run(p,sender,queue,removed,peers,g,WireProtocol.Revision,.2f);
        Require(j.Frames==1 && j.Errors==1 && j.Error is InvalidOperationException && queue.Count==1 &&
            queue[2]==2 && removed.Count==0 && g.Exits==2 && g.Settles==1 && g.Open==0,"fault lost reservation or capture");
        g.Budget=1;j.Fail=false;
        MineFlayerTrailHostPump.Run(p,sender,queue,removed,peers,g,WireProtocol.Revision,.2f);
        Require(j.Frames==2 && j.Errors==1 && queue.Count==1 && queue[2]==2 && g.Grants==g.Settles && g.Enters==g.Exits,
            "false Queue accepted or phase leaked");
        return 4;
    }
}
'@
$units = @($wire,$sender,$old,$domain) | ForEach-Object { $_ -creplace '(?m)^using [\w.]+;\r?\n','' }
$source = @"
using System;
using System.Net;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
$($netAlias[0].ToString())
$engine
$($units -join [Environment]::NewLine)
namespace EtgMultiplayer {
    $($handles -join [Environment]::NewLine)
    public static class WireProtocol { $($constants -join [Environment]::NewLine) }
    public sealed class MineFlayerTrailSampler { $($samples -join [Environment]::NewLine) }
    internal static class MineFlayerTrailTransport { $publish }
    internal static class MineFlayerTrailCaptureLoop { $record }
    public partial class BeforePlugin { $($oldCommon -join [Environment]::NewLine) }
    public partial class EtgMultiplayerPlugin { $($bindings -join [Environment]::NewLine)
        $($common -join [Environment]::NewLine) }
    $($cases.Replace('PLUGIN','BeforePlugin'))
    $($cases.Replace('PLUGIN','EtgMultiplayerPlugin'))
    $projectionCases
}
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649'
$before = [EtgMultiplayer.BeforePlugin]::new().Verify()
$after = [EtgMultiplayer.EtgMultiplayerPlugin]::new().Verify()
if ($before -ne $after) { throw "Unequal host coverage: before=$before after=$after" }
$extra = [EtgMultiplayer.W14ProjectionCases]::Verify()
"W14-06 PASS: C#5 baseline=$before candidate=$after projection=$extra; 16384 denied ticks each 0 B; actual sender/wire 0xBC End 32 B, four vertices 176 B; governor, transport and Unity simulated"
