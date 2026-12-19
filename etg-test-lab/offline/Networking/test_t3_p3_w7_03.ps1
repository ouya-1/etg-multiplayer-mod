#requires -Version 7.0
# #2906: run both versions of the complete capture/sender and the real wire
# codec under C# 5. Engine, transport and scheduling inputs stay in memory.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$pin = '6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd'
$dir = 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerDemonWallDeath'
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Source([string]$path, [bool]$old) {
    if ($old) {
        $lines = @(git --no-optional-locks -C $root show ($pin + ':' + $path))
        if ($LASTEXITCODE) { throw "Cannot read $pin / $path" }
        return ($lines -join [char]10)
    }
    [IO.File]::ReadAllText((Join-Path $root $path))
}
function Decl([string]$source, [string]$type, [string[]]$names) {
    $ns = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parse).GetRoot().Members
    $owner = @($ns.Members | Where-Object { $_.Identifier.ValueText -ceq $type })
    if ($owner.Count -eq 0 -or ($owner.Count -ne 1 -and $type -cne 'EtgMultiplayerPlugin')) { throw "Missing or ambiguous type: $type" }
    foreach ($name in $names) {
        $nodes = @($owner.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($nodes.Count -ne 1) { throw "Missing member: $type.$name" }
        $nodes[0].ToString()
    }
}
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in [IO.Directory]::GetFiles("$PSHOME/ref",'*.dll')) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll)
})
function Compile([string]$name, [string[]]$sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($src in $sources) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($src,$parse)
    })
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($name,$trees,$refs,
        [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary))
    $stream = [IO.MemoryStream]::new()
    try {
        $emit = $comp.Emit($stream)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($stream.ToArray())
    } finally { $stream.Dispose() }
}

$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
namespace UnityEngine {
    public class GameObject {} public class Coroutine {} public class WaitForEndOfFrame {}
    public class Material {}
    public static class Time { public static float unscaledTime; }
    public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} }
    public struct Quaternion { public float x,y,z,w; public Quaternion(float x,float y,float z,float w){this.x=x;this.y=y;this.z=z;this.w=w;} }
    public struct Color { public float r,g,b,a; public Color(float r,float g,float b,float a){this.r=r;this.g=g;this.b=b;this.a=a;} }
}
public class tk2dSpriteCollectionData { public string name; }
namespace Dungeonator { public class Dungeon {} }
public class AIActor { public string EnemyGuid; public object CompanionOwner; public GameObject gameObject; }
public class DemonWallDeathController { public T GetComponent<T>() where T:class {return null;} }
public class GameManager { public static GameManager Instance = new GameManager(); public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon(); public bool IsLoadingLevel; }
namespace HarmonyLib {
    public class HarmonyMethod { public HarmonyMethod(Type t,string n){} }
    public class AccessTools { public static object Method(Type t,string n){return n;} }
    public class Harmony { public void Patch(object m,HarmonyMethod prefix,HarmonyMethod finalizer){} }
}
namespace EtgMultiplayer {
public static class WireProtocol { __WIRE_CONSTANTS__ }
public sealed class DemonWallDeathSampler {
    __SAMPLE_TYPES__
    public DemonWallDeathSampler(AIActor a){} public Frame Current = new Frame(); public void Sample(float now){}
}
public sealed class DemonWallDeathResources {
    public DemonWallDeathResources(AIActor a){} public uint MaterialKey(int i,DemonWallDeathSampler.SpriteState s){return 1;}
}
__SEND_RESULT__
public struct PeerHandle : IEquatable<PeerHandle> {
    public int Id; public bool IsValid { get {return Id!=0;} }
    public bool Equals(PeerHandle other){return Id==other.Id;}
    public override bool Equals(object o){return o is PeerHandle && Equals((PeerHandle)o);}
    public override int GetHashCode(){return Id;}
}
// No timers drive admission. Each frame grants exactly the selected number of
// reservations. Still verify the physical Stopwatch domain, operation order
// and balanced settlement, including early returns and exceptions.
public sealed class FrameWorkGovernor {
    public const int PhaseMesh=6,WorkClassBulk=1;
    public uint FrameId; public int Remaining,Entered,Exited,Grants,Settled,Deferred;
    private bool inside,open;
    private double first,last;
    public readonly List<string> Events = new List<string>();
    public static double Ms(){return System.Diagnostics.Stopwatch.GetTimestamp()*1000.0/System.Diagnostics.Stopwatch.Frequency;}
    private void Cond(bool ok){if(!ok)throw new InvalidOperationException("governor protocol");}
    private void Stamp(double t){Cond(t>=first && t>=last && t<=Ms());last=t;}
    public void Begin(uint frame,int allowed) {
        Cond(!inside && !open); first=last=Ms(); FrameId=frame;Remaining=allowed;
        Entered=Exited=Grants=Settled=Deferred=0; Events.Clear();
    }
    public void Enter(int p,double ms){Cond(!inside && p==PhaseMesh);Stamp(ms);inside=true;Entered++;Events.Add("enter");}
    public double WorkEstimateMs(int c){Cond(inside && c==WorkClassBulk && !open);Events.Add("estimate");return 0.125;}
    public bool TryReserveWork(int c,double est,double ms) {
        Cond(inside && !open && c==WorkClassBulk && est==0.125);Stamp(ms);
        if(Remaining==0){Events.Add("deny");return false;}
        Remaining--; Grants++;open=true;Events.Add("reserve");return true;
    }
    public void NoteWorkDeferred(int c){Cond(inside && !open && c==WorkClassBulk);Deferred++;Events.Add("defer");}
    public void SettleWork(int c,double est,double elapsed) {
        Cond(inside && open && c==WorkClassBulk && est==0.125 && elapsed>=0 && elapsed<=Ms()-last);
        Settled++;open=false;Events.Add("settle");
    }
    public void Exit(double ms){Cond(inside && !open); Stamp(ms);inside=false;Exited++;Events.Add("exit");}
}
public partial class EtgMultiplayerPlugin {
    private sealed class Peer { public int assignedSlot; public float lastRx; }
    private sealed class EnemyState {public int floor;public AIActor actor;}
    private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    private readonly FrameWorkGovernor workGovernor=new FrameWorkGovernor();
    private const byte ProtocolRevision=WireProtocol.Revision;
    private const float PeerTimeout=8f;
    private static EtgMultiplayerPlugin Instance;
    private bool IsClient,hosting=true,sessionStarted=true;
    private uint sessionEpoch=1; private int hostFloorCounter=1;
    private Guid wireSessionId=new Guid("00000000-0000-0000-0000-000000000001");
    private bool CanCreateEnemyDummies(){return true;}
    private bool IsEnemyTombstoned(int id){return false;}
    private Coroutine StartCoroutine(IEnumerator e){return new Coroutine();}
    private void StopCoroutine(Coroutine c){}
    private int sends,logs; private uint lastSequence; private int lastPeer; private byte[] lastPacket;
    private SendResult result=SendResult.Sent; private bool throwSend,throwLog;
    private static readonly List<string> rows=new List<string>();
    private static int checks;
    private static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    private SendResult TrySendWorldPacketToPeer(byte[] b,PeerHandle peer) {
        workGovernor.Events.Add("send:"+peer.Id);
        if(!DemonWallDeathWire.Validate(b,ProtocolRevision))throw new Exception("invalid outgoing bytes");
        sends++;lastPacket=b;lastPeer=peer.Id;lastSequence=DemonWallDeathWire.SequenceOf(b);
        rows.Add("send:"+peer.Id+":"+Convert.ToBase64String(b)+":"+(throwSend?"throw":result.ToString()));
        if(throwSend)throw new InvalidOperationException("adapter exception");
        return result;
    }
    private void LogBoth(string msg) {
        logs++;
        rows.Add("log:"+msg.Split('\n')[0].TrimEnd('\r'));
        if(throwLog)throw new InvalidOperationException("logger exception");
    }
    private static EtgMultiplayerPlugin Open() {
        var p=new EtgMultiplayerPlugin(); Instance=p;
        Check(p.EnsureDemonWallCaptureScope(),"scope");return p;
    }
    private void PeerAt(int id,int slot,float rx) {peers[new PeerHandle{Id=id}]=new Peer{assignedSlot=slot,lastRx=rx};}
    private DemonWallDeathCapture Add(int id,float t) {
        var c=new DemonWallDeathCapture{id=id,sequence=1,updatedAt=t,frame=new DemonWallDeathSampler.Frame{SampledAt=t}};
        demonWallDeathCaptures.Add(id,c);return c;
    }
    private object Sender() {
        object s=demonWallDeathHostState;
        var binding=s.GetType().GetField("Binding",BindingFlags.NonPublic|BindingFlags.Instance);
        if(binding!=null){ object b=binding.GetValue(s); return b.GetType().GetField("sender",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(b); }
        var f=s.GetType().GetField("Sender",BindingFlags.NonPublic|BindingFlags.Instance);
        return f==null?s:f.GetValue(s);
    }
    private T Field<T>(string name) {
        object s=Sender();
        return (T)s.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(s);
    }
    private void Step(uint id,float now,int grants) {
        workGovernor.Begin(id,grants);Time.unscaledTime=now;TickDemonWallDeathSender();
        Check(workGovernor.Entered==workGovernor.Exited && workGovernor.Grants==workGovernor.Settled,"unbalanced budget");
        Check(demonWallDeathHostState.demonWallSendOrder.Count==0,"retained scratch");
        rows.Add(string.Join(",",workGovernor.Events.ToArray())+"|"+Field<int>("demonWallSendCursor")+"|"+
            Field<int>("demonWallSendErrors")+"|"+Field<long>("demonWallAdapterPackets")+"|"+Field<long>("demonWallAdapterBytes")+"|"+
            Field<uint>("demonWallSendFrame")+"|"+Field<bool>("demonWallSentFrame")+"|"+Field<float>("demonWallSendClock"));
        foreach(var c in demonWallDeathCaptures.Values)rows.Add(c.id+":"+c.sequence+":"+c.closed+":"+c.encodedSequence+":"+
            c.encodedAt+":"+c.updatedAt+":"+(c.packet==null?-1:c.packet.Length)+":"+string.Join(",",c.sentSequence)+":"+string.Join(",",c.attemptedSequence));
    }
    private const int Plenty=1000;
    public static string[] RunSenderCases() {
        var p=Open();
        p.Step(0,1f,Plenty);
        Check(p.Field<float>("demonWallSendClock")==1f && !p.Field<bool>("demonWallSentFrame"),"empty clock before frame gate");
        var c=p.Add(7,1f);
        foreach(float bad in new[]{float.NaN,float.NegativeInfinity,float.PositiveInfinity,-1f,.9f})
        {p.Step(0,bad,Plenty);Check(!p.Field<bool>("demonWallSentFrame")&&p.sends==0,"invalid/regressing clock");}
        p.PeerAt(0,1,0);p.PeerAt(91,0,0);p.PeerAt(92,4,0);p.PeerAt(93,1,8);
        p.Step(0,1f,Plenty);Check(p.sends==0 && p.workGovernor.Entered==0,"no admitted slot");
        p.PeerAt(11,1,7.99f);p.Step(0,1f,Plenty);Check(p.sends==0,"once per frame, even after no peer");
        p.Step(1,1f,Plenty);Check(p.sends==1&&p.lastPeer==11&&c.sentSequence[0]==1,"real slot send");
        byte[] first=p.lastPacket;
        p.Step(2,1.01f,Plenty);Check(p.sends==1,"no duplicate");
        p.peers.Remove(new PeerHandle{Id=11});p.PeerAt(17,1,0);p.Step(3,1.01f,Plenty);
        Check(p.sends==2 && p.lastPeer==17 && object.ReferenceEquals(first,p.lastPacket),"rebind replay without reencoding");
        p.PeerAt(12,2,0);p.PeerAt(13,3,0);p.Step(4,1.02f,Plenty);
        Check(p.sends==4 && c.sentSequence.All(x=>x==1),"three independent seats");
        for(int i=0;i<2;i++) {
            p.ClearDemonWallDeathSender();
            Check(!p.Field<bool>("demonWallSentFrame") && p.Field<uint>("demonWallSendFrame")==4 &&
                p.Field<float>("demonWallSendClock")==-1 && p.Field<long>("demonWallAdapterBytes")==0 &&
                p.Field<long>("demonWallAdapterPackets")==0 && p.Field<int>("demonWallSendCursor")==0 &&
                p.Field<PeerHandle[]>("demonWallSendPeers").All(x=>!x.IsValid) &&
                p.Field<PeerHandle[]>("demonWallNextPeers").All(x=>!x.IsValid),"repeatable clear, retained frame number");
        }
        foreach(SendResult r in Enum.GetValues(typeof(SendResult))) {
            if(r==SendResult.Sent)continue;
            p=Open();p.PeerAt(1,1,0);c=p.Add(99,0);p.result=r;p.Step(1,0f,Plenty);
            Check(p.sends==1 && c.sentSequence[0]==0 && c.attemptedSequence[0]==1 &&
                p.Field<long>("demonWallAdapterPackets")==0 && p.Field<long>("demonWallAdapterBytes")==0,"only Sent consumes "+r);
            first=p.lastPacket;p.result=SendResult.Sent;p.Step(1,.01f,Plenty);
            Check(p.sends==1,"one attempt per seat per frame");
            p.Step(2,.01f,Plenty);Check(p.sends==2 && c.sentSequence[0]==1 && object.ReferenceEquals(first,p.lastPacket) &&
                p.workGovernor.Grants==1 && p.Field<long>("demonWallAdapterPackets")==1 &&
                p.Field<long>("demonWallAdapterBytes")==DemonWallDeathWire.FrameSize,"retained "+r);
        }

        // The first reservation encodes; the second owns the actual send. On the
        // next frame an already-owned packet gets its chance before a new sample.
        p=Open();p.PeerAt(1,1,0);c=p.Add(3,0);
        p.Step(1,0,0);Check(c.packet==null && p.sends==0 && p.workGovernor.Deferred==1,"denied encode");
        p.Step(2,0,1);Check(c.packet!=null && p.sends==0 && p.workGovernor.Settled==1 && p.workGovernor.Deferred==1,"denied send keeps encoded");
        first=c.packet;c.sequence=2;c.updatedAt=.05f;
        p.Step(3,.05f,1);Check(p.sends==1 && p.lastSequence==1 && object.ReferenceEquals(first,p.lastPacket) &&
            c.sentSequence[0]==1 && c.encodedAt==0 && p.workGovernor.Deferred==1,"old packet serviced, original deadline");
        p.Step(4,.05f,Plenty);Check(p.sends==2 && p.lastSequence==2 && c.encodedAt==.05f,"newer sample follows");
        foreach(float age in new[]{.199f,.2f,.201f}) {
            p=Open();p.PeerAt(1,1,0);c=p.Add(4,0);p.result=SendResult.WouldBlock;p.Step(1,0,Plenty);
            p.result=SendResult.Sent;p.Step(2,age,Plenty);
            Check(p.sends==(age<.2f?2:1) && (c.packet!=null)==(age<.2f),"exact original packet age "+age);
        }
        foreach(float t in new[]{-.01f,1.1f,.80f,.801f}) {
            p=Open();p.PeerAt(1,1,0);c=p.Add(4,t);c.frame.SampledAt=0;p.Step(1,1f,Plenty);
            bool fresh=t>=0 && t<=1 && 1f-t<.2f;
            Check(p.sends==(fresh?1:0) && (c.packet!=null)==fresh,"sample age or future "+t);
        }
        foreach(float stamp in new[]{-1f,.15f}) {
            p=Open();p.PeerAt(1,1,0);c=p.Add(5,0);p.result=SendResult.WouldBlock;p.Step(1,0,Plenty);
            first=c.packet;c.encodedAt=stamp;c.sequence=2;c.updatedAt=.1f;p.result=SendResult.Sent;
            p.Step(2,.1f,Plenty);Check(p.sends==2 && p.lastSequence==2 && !object.ReferenceEquals(first,c.packet),"invalid/future encoded birth");
        }

        p=Open();for(int seat=1;seat<=3;seat++)p.PeerAt(20+seat,seat,0);
        for(int id=0;id<32;id++)p.Add(id,0);
        for(uint frame=1;frame<=3;frame++) {
            int before=p.sends;p.Step(frame,.01f*frame,Plenty);Check(p.sends-before==32,"bounded round robin "+frame);
        }
        Check(p.sends==96 && p.demonWallDeathCaptures.Values.All(e=>e.sentSequence.All(x=>x==1)) &&
            p.Field<long>("demonWallAdapterBytes")==96L*DemonWallDeathWire.FrameSize,"three-seat drain without duplicate");
        p.Step(4,.05f,Plenty);Check(p.sends==96,"drain stays drained");
        // A capture rejection closes the identity; the terminal frame still
        // gets its real wire representation and receipt, not a synthetic ack.
        p=Open();p.PeerAt(2,1,0);c=p.Add(54,0);c.frame.Parts[0].Visible=true;
        p.Step(1,.04f,Plenty);Check(c.closed && c.sequence==2 && c.updatedAt==.04f && c.frame.Ended &&
            c.frame.SampledAt==0 && c.packet==null && p.logs==1 && p.sends==0,"encode failure closes");
        p.Step(2,.05f,Plenty);Check(p.sends==1&&p.lastPacket.Length==16 && p.lastPacket[4]==0xBE &&
            p.lastPacket[5]==255 && p.lastPacket[6]==1 && DemonWallDeathWire.EnemyOf(p.lastPacket)==54 && p.lastSequence==2,"terminal packet");
        p=Open();p.PeerAt(3,1,0);c=p.Add(55,0);p.throwSend=p.throwLog=true;
        for(uint frame=0;frame<10;frame++)p.Step(frame,0,Plenty);
        Check(p.logs==8 && p.sends==10 && p.Field<int>("demonWallSendErrors")==10 && c.sentSequence[0]==0,"eight logged exceptions; later frames retry");
        p.ClearDemonWallDeathSender();p.Step(11,0,Plenty);
        Check(p.logs==9&&p.Field<int>("demonWallSendErrors")==1,"clear resets error budget");
        p.hosting=false;p.Step(12,0,Plenty);
        Check(p.demonWallDeathCaptures.Count==0&&p.Field<float>("demonWallSendClock")==-1f&&p.workGovernor.Entered==0,"scope lost before sender");
        p=Open();p.PeerAt(4,1,0);c=p.Add(89,0);p.Step(1,0,Plenty);
        p.hostFloorCounter++;p.Step(1,.1f,Plenty);
        Check(p.demonWallDeathCaptures.Count==0 && p.Field<float>("demonWallSendClock")==.1f && !p.Field<bool>("demonWallSentFrame") && p.sends==1,"floor clear before reuse of frame");
        rows.Add("checks="+checks);
        return rows.ToArray();
    }
}
}
'@

$beforeCap = Source ($dir+'Capture.cs') $true
$afterCap = Source ($dir+'Capture.cs') $false
$hooks = 'InstallDemonWallDeathCapture','ObserveDemonWallDeath','FinishDemonWallDeathObservation','ClearDemonWallDeathCaptures'
$beforeHooks = ((Decl $beforeCap EtgMultiplayerPlugin $hooks) -join [char]10).Replace([string][char]13,'')
$afterHooks = ((Decl $afterCap EtgMultiplayerPlugin $hooks) -join [char]10).Replace([string][char]13,'')
if ($beforeHooks -cne $afterHooks) { throw 'Harmony signatures/registration, handlers or capture cleanup changed' }
$afterHost = Source ($dir+'Host.cs') $false
$types = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($afterHost,$parse).GetRoot().Members.Members)
if ($types.Count -ne 1 -or $types[0].Identifier.Text -cne 'DemonWallDeathHost' -or
    $types[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Host file must only declare the standalone sender' }
function FixtureRun([bool]$old, [string]$mutation, [string]$find, [string]$replace) {
    $transport = Source 'src/Networking/EtgMultiplayerTransport.cs' $old
    $status = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($transport,$parse).GetRoot().Members.Members |
        Where-Object { $_.Identifier.Text -ceq 'SendResult' })
    if ($status.Count -ne 1) { throw 'SendResult enum' }
    $sample = Decl (Source ($dir+'Sampler.cs') $old) DemonWallDeathSampler @('Guid','CollectionName','ShadowCollectionName','PartCount','Part','SpriteState','Frame')
    $constants = Decl (Source 'src/Networking/EtgMultiplayerProtocol.cs' $old) WireProtocol @('Magic','Revision')
    $stubs = $fixture.Replace('__WIRE_CONSTANTS__',($constants -join [char]10)).Replace('__SAMPLE_TYPES__',($sample -join [char]10)).Replace('__SEND_RESULT__',$status[0].ToString())
    $hostSource = Source ($dir+'Host.cs') $old
    if ($mutation) {
        if ([regex]::Matches($hostSource,[regex]::Escape($find)).Count -ne 1) { throw "Ambiguous mutation: $mutation" }
        $hostSource = $hostSource.Replace($find,$replace)
    }
    $sources = @($hostSource, (Source ($dir+'Capture.cs') $old),
        (Source 'src/Networking/EtgMultiplayerDemonWallDeathWire.cs' $old), $stubs)
    if (!$old) {
        $bits=(Decl (Source ($dir+'HostBinding.cs') $false) 'DemonWallDeathBinding' @('sender','DemonWallDeathBinding','TickSender','ClearSender')) -join [char]10
        $own=(Decl (Source 'src/Presentation/EtgMultiplayerCorpsePresentation.cs' $false) 'EtgMultiplayerPlugin' @('DemonWallDeathHostState','demonWallDeathHostState','DemonWallDeathSendAdapter','TickDemonWallDeathSender','ClearDemonWallDeathSender')) -join [char]10
        $sources += "using System;using System.Collections.Generic;using UnityEngine;namespace EtgMultiplayer{internal sealed class DemonWallDeathBinding<TCapture>{ $bits }public partial class EtgMultiplayerPlugin{ $own }}"
    }
    $asm = Compile ("WallSenderW703_"+$old+$mutation) $sources
    $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunSenderCases').Invoke($null,$null)
}
$baseline = @(FixtureRun $true)
$current = @(FixtureRun $false)
if ($current.Count -ne $baseline.Count -or $current.Count -lt 200) { throw "Incomplete trace $($current.Count)/$($baseline.Count)" }
for ($i=0;$i -lt $baseline.Count;$i++) {
    if ($current[$i] -cne $baseline[$i]) { throw "Sender trace differs at row $i" }
}
# Reject behavioral faults in memory; a compile failure does not count.
$controls = @(
    @('TooMany','DemonWallSendLimit = 32','DemonWallSendLimit = 33','bounded round robin 1'),
    @('Expired','now - capture.encodedAt >= DemonWallSendSeconds','now - capture.encodedAt > DemonWallSendSeconds','exact original packet age '),
    @('FalseReceipt','if (result == SendResult.Sent)','if (result != SendResult.Failed)','only Sent consumes Dropped'),
    @('Unsettled','finally { SettleDemonWallSendWork(workGovernor, sendEstimate, sendStart); }','finally { }','governor protocol')
)
foreach ($control in $controls) {
    $failure = $null
    try { $null = FixtureRun $false $control[0] $control[1] $control[2] }
    catch { $failure = $_.Exception.GetBaseException().Message }
    if (!$failure -or !$failure.StartsWith($control[3],[StringComparison]::Ordinal)) {
        throw "Mutant $($control[0]) did not reach the expected failing check: $failure"
    }
}
"PASS W7-03 C#5: baseline and candidate $($current[-1]); $($current.Count) identical trace rows; $($controls.Count)/$($controls.Count) behavioral mutants rejected; real Capture/Host and 0xBE codec, in-memory peers/governor; 3 seats, 32 sends/frame, 0.20s boundary, 8 logged errors."
