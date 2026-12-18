#requires -Version 7.0
# W15-03: join the current, typed plugin adapters with both real ends of the
# wall stream. All compilation, peer traffic and engine doubles stay in memory.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$leaf = 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerDemonWallDeath'
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Tree([string]$s) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$parse)
    $errors = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors) { throw ($errors -join [Environment]::NewLine) }
    $t.GetRoot()
}
function Members($owner,[string[]]$names) {
    foreach ($name in $names) {
        $m = @($owner.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($m.Count -ne 1) { throw "Missing or ambiguous fixture member: $name" }
        $m[0].ToString()
    }
}
function Replace-One([string]$s,[string]$old,[string]$new) {
    if ($s.IndexOf($old,[StringComparison]::Ordinal) -lt 0 -or
        $s.IndexOf($old,[StringComparison]::Ordinal) -ne $s.LastIndexOf($old,[StringComparison]::Ordinal)) {
        throw "Missing or ambiguous fixture input: $old"
    }
    $s.Replace($old,$new)
}
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in [IO.Directory]::GetFiles("$PSHOME/ref",'*.dll')) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll)
})
function Compile([string]$name,[string[]]$sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $sources) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$parse)
    })
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($name,$trees,$refs,
        [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary))
    $mem = [IO.MemoryStream]::new()
    try {
        $emit = $comp.Emit($mem)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($mem.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    } finally { $mem.Dispose() }
}

$binding = Source ($leaf+'HostBinding.cs')
$types = @((Tree $binding).Members.Members)
if ($types.Count -ne 1 -or $types[0].Parent.Name.ToString() -cne 'EtgMultiplayer' -or
    $types[0].Identifier.Text -cne 'DemonWallDeathBinding' -or
    $types[0].Modifiers.ToString() -cne 'internal sealed' -or $types[0].TypeParameterList.ToString() -cne '<TCapture>') {
    throw 'Expected only the namespace-level sealed binding'
}
$corpse = Tree (Source 'src/Presentation/EtgMultiplayerCorpsePresentation.cs')
$owner = $corpse.Members.Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' -and $_.BaseList -and $_.BaseList.Types.Type.ToString() -ceq 'DemonWallDeathTransport.IHost' }
if ($owner.BaseList.Types.Type.ToString() -cne 'DemonWallDeathTransport.IHost') { throw 'Receiver port missing' }
# Keep the actual interface declaration, host implementations and all typed
# binding members. Unrelated corpse Harmony hooks do not need engine doubles.
$portMembers = @($owner.Members | Where-Object {
    ($null -ne $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'DemonWallDeathTransport.IHost') -or
    $_.Identifier.ValueText -cmatch 'DemonWall' -or $_.Declaration.Variables.Identifier.ValueText -ccontains 'demonWallDeathHostState'
} | ForEach-Object ToString)
$nl = [Environment]::NewLine
function OwnerProjection([string[]]$members) {
    (($corpse.Usings | ForEach-Object ToString) -join $nl) + $nl + 'namespace EtgMultiplayer {' +
        $owner.ToString().Substring(0,$owner.OpenBraceToken.SpanStart-$owner.SpanStart) +
        '{' + ($members -join $nl) + '}}'
}
$port = OwnerProjection $portMembers

# Reuse the W7 driver and all of its behavioral assertions, not its obsolete
# source-file list. Add the missing receive-side engine surfaces to the doubles.
$tokens = $errors = $null
$null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'test_t3_p3_w7_03.ps1'),
    [ref]$tokens,[ref]$errors)
$fixtureLiteral = @($tokens | Where-Object { $_.Kind -eq 'HereStringLiteral' -and $_.Value.Contains('RunSenderCases()') })
if ($errors -or $fixtureLiteral.Count -ne 1) { throw 'Missing W7 driver' }
$fixture = $fixtureLiteral[0].Value
$sampler = (Tree (Source ($leaf+'Sampler.cs'))).Members.Members | Where-Object { $_.Identifier.Text -ceq 'DemonWallDeathSampler' }
$protocol = (Tree (Source 'src/Networking/EtgMultiplayerProtocol.cs')).Members.Members | Where-Object { $_.Identifier.Text -ceq 'WireProtocol' }
$result = (Tree (Source 'src/Networking/EtgMultiplayerTransport.cs')).Members.Members | Where-Object { $_.Identifier.Text -ceq 'SendResult' }
$fixture = Replace-One $fixture '__SAMPLE_TYPES__' ((Members $sampler @('Guid','CollectionName','ShadowCollectionName','PartCount','Part','SpriteState','Frame')) -join $nl)
$fixture = Replace-One $fixture '__WIRE_CONSTANTS__' ((Members $protocol @('Magic','Revision')) -join $nl)
$fixture = Replace-One $fixture '__SEND_RESULT__' $result.ToString()
foreach ($stub in 'GameObject','Dungeon','AIActor','GameManager') {
    $fixture = Replace-One $fixture ("public class $stub ") ("public partial class $stub ")
}
$fixture = Replace-One $fixture 'private sealed class EnemyState ' 'private sealed partial class EnemyState '
# The only change to W7's candidate-side observations is where to find the
# actual sender that owns the counters. The baseline uses the original lookup.
$nowFixture = Replace-One $fixture 'object s=demonWallDeathHostState;' 'object s=demonWallDeathHostState.Binding;'
$nowFixture = Replace-One $nowFixture 'GetField("Sender",BindingFlags.NonPublic|BindingFlags.Instance)' 'GetField("sender",BindingFlags.NonPublic|BindingFlags.Instance)'

$extra = @'
using System;
using System.Reflection;
using UnityEngine;
namespace UnityEngine {
    public class Object {
        public bool destroyed;
        public static void Destroy(Object value) { value.destroyed = true; }
    }
    public partial class GameObject : Object {}
    public struct Vector2 { public static Vector2 zero; }
    public class Renderer { public bool enabled; }
    public static class Mathf { public static int FloorToInt(float v) { return (int)Math.Floor(v); } }
}
public class SpeculativeRigidbody { public Vector2 Velocity; public bool CollideWithOthers, CollideWithTileMap, enabled; }
public struct IntVector2 { public IntVector2(int x,int y) {} }
namespace Dungeonator {
    public class RoomHandler {}
    public class Data {
        public readonly RoomHandler Room = new RoomHandler();
        public bool CheckInBoundsAndValid(IntVector2 c) { return true; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 c) { return Room; }
    }
    public partial class Dungeon { public Data data = new Data(); }
}
public class TestPlayer { public Dungeonator.RoomHandler CurrentRoom; }
public partial class GameManager { public TestPlayer PrimaryPlayer = new TestPlayer(); }
public partial class AIActor { public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; } }
namespace EtgMultiplayer {
    public sealed class DemonWallDeathVisual {
        public static int Draws, Disposes;
        public DemonWallDeathVisual(ushort id,DemonWallDeathResources r) {}
        public bool Apply(DemonWallDeathWire.Frame f) { Draws++; return true; }
        public void Dispose() { Disposes++; }
    }
    public partial class EtgMultiplayerPlugin {
        private int myFloor = 1;
        private sealed partial class EnemyState { public Vector3 net; }
        private static AIActor ResolveEnemyResourcePrefab(string guid) { return new AIActor(); }

        public static int RunBindingCases() {
            int before = checks;
            var p = Open(); var other = Open();
            var holder = typeof(EtgMultiplayerPlugin).GetField("demonWallDeathHostState",BindingFlags.Instance | BindingFlags.NonPublic);
            Check(holder.IsInitOnly && holder.FieldType.IsNestedPrivate && holder.FieldType.IsSealed &&
                holder.FieldType.FullName == "EtgMultiplayer.EtgMultiplayerPlugin+DemonWallDeathHostState","census holder type");
            Check(object.ReferenceEquals(p.demonWallDeathHostState.demonWallSendOrder,
                p.Field<System.Collections.Generic.List<DemonWallDeathCapture>>("demonWallSendOrder")),"census sees live sender list");
            Check(!object.ReferenceEquals(p.Sender(),other.Sender()) &&
                !object.ReferenceEquals(p.demonWallDeathHostState.demonWallSendOrder,other.demonWallDeathHostState.demonWallSendOrder),
                "distinct plugin sender and scratch");

            var c = p.Add(17,1f);
            var adapter = new DemonWallDeathSendAdapter(p);
            byte[] stored = new byte[]{9};
            adapter.StorePacket(c,stored);
            Check(object.ReferenceEquals(c.packet,stored) && c.encodedSequence==1 && c.encodedAt==1f,"stored packet watermark");
            c.sequence = 2; c.updatedAt = 1.1f;
            adapter.StorePacket(c,null);
            Check(c.packet==null && c.encodedSequence==1 && c.encodedAt==1f,"null packet kept encoding watermark");

            p.PeerAt(11,1,7.99f); p.Step(1,1.1f,Plenty);
            var packet = p.lastPacket;
            Check(p.sends==1 && packet.Length==660 && packet[4]==0xBE && packet[5]==255 &&
                DemonWallDeathWire.SequenceOf(packet)==2 && c.sentSequence[0]==2,"sender produced actual world frame");
            var end = DemonWallDeathWire.Encode(new DemonWallDeathWire.Frame{Enemy=17,Sequence=3,Ended=true},ProtocolRevision);
            Check(end.Length==16 && end[6]==1 && DemonWallDeathWire.Validate(end,ProtocolRevision),"terminal wire frame");
            var gm = GameManager.Instance; gm.PrimaryPlayer.CurrentRoom = gm.Dungeon.data.Room;
            var state = new EnemyState { actor=new AIActor { EnemyGuid=DemonWallDeathSampler.Guid, gameObject=new GameObject() },
                floor=1, net=new Vector3(2,3,0) };
            p.enemyStates.Add(17,state);
            var host = (DemonWallDeathTransport.IHost)p;
            DemonWallDeathTransport.Replica replica;
            Check(!host.IsClient && host.SessionStarted && host.SessionEpoch==p.sessionEpoch && host.WireSessionId==p.wireSessionId &&
                host.Floor==p.myFloor && host.Revision==ProtocolRevision,"transport reads live plugin context");
            Check(!host.TryGetReplica(18,out replica) && replica.Identity==null && replica.Actor==null,"missing replica");
            Check(host.TryGetReplica(17,out replica) && object.ReferenceEquals(replica.Identity,state) &&
                object.ReferenceEquals(replica.Actor,state.actor) && replica.Floor==state.floor && replica.Net.x==2 && replica.Net.y==3,
                "exact private replica projection");
            Check(!p.TryRetainDemonWallDeath(17,state) && !state.actor.gameObject.destroyed,"host leaves actor alone");
            p.IsClient = true;
            Check(!p.TryRetainDemonWallDeath(17,null),"null replica");
            p.HandleDemonWallDeath(packet); p.TickDemonWallDeathStreams();
            Check(DemonWallDeathVisual.Draws==0,"no native terminal");
            Check(p.TryRetainDemonWallDeath(17,state) && state.actor.gameObject.destroyed,"terminal consumes actor");
            p.TickDemonWallDeathStreams(); p.TickDemonWallDeathStreams();
            Check(DemonWallDeathVisual.Draws==1,"single receiver draw");
            other.ClearDemonWallDeathStreams(); other.ClearDemonWallDeathSender();
            Check(DemonWallDeathVisual.Disposes==0 && p.Field<long>("demonWallAdapterPackets")==1,"independent plugin clear");
            p.ClearDemonWallDeathStreams(); p.ClearDemonWallDeathStreams();
            Check(DemonWallDeathVisual.Disposes==1 && p.Field<long>("demonWallAdapterPackets")==1 &&
                p.Field<bool>("demonWallSentFrame"),"stream clear kept sender");
            state.actor = new AIActor{EnemyGuid=DemonWallDeathSampler.Guid,gameObject=new GameObject()};
            p.HandleDemonWallDeath(packet); Check(p.TryRetainDemonWallDeath(17,state),"reused owner in new stream scope");
            p.TickDemonWallDeathStreams(); Check(DemonWallDeathVisual.Draws==2,"new scope drew same sequence");
            p.ClearDemonWallDeathSender(); p.ClearDemonWallDeathSender();
            Check(DemonWallDeathVisual.Disposes==1 && p.Field<long>("demonWallAdapterPackets")==0 &&
                !p.Field<bool>("demonWallSentFrame"),"sender clear kept stream");
            p.HandleDemonWallDeath(end); Check(DemonWallDeathVisual.Disposes==2,"real terminal retired retained view");

            var idle = Open();
            for(int i=0;i<8192;i++) idle.TickDemonWallDeathSender();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<32768;i++) idle.TickDemonWallDeathSender();
            long bytes = GC.GetAllocatedBytesForCurrentThread()-start;
            Check(bytes==0,"warmed empty sender tick allocation: "+bytes);

            var active = Open(); active.Add(43,1.1f); active.PeerAt(13,3,0); active.Step(0,1.1f,Plenty);
            for(uint i=1;i<=8192;i++) { active.workGovernor.Begin(i,Plenty); active.TickDemonWallDeathSender(); }
            start = GC.GetAllocatedBytesForCurrentThread();
            for(uint i=8193;i<=40960;i++) { active.workGovernor.Begin(i,Plenty); active.TickDemonWallDeathSender(); }
            bytes = GC.GetAllocatedBytesForCurrentThread()-start;
            Check(bytes==0 && active.sends==1,"warmed valid peer and drained capture tick allocation: "+bytes);
            return checks-before;
        }
    }
}
'@

$common = @((Source ($leaf+'Host.cs')), (Source ($leaf+'Capture.cs')),
    (Source 'src/Networking/EtgMultiplayerDemonWallDeathWire.cs'), (Source ($leaf+'Replay.cs')),
    (Source 'src/Networking/EtgMultiplayerDemonWallDeathTransport.cs'), $extra)
$baselineLines = @(git --no-optional-locks -C $root show ('bab2465414daf27c99142ac1583d73d9fa8e1a92:'+$leaf+'HostBinding.cs'))
if ($LASTEXITCODE) { throw 'Cannot read W15 pre-extraction binding' }
function Exercise([string]$name,[string[]]$sources,[string[]]$dependencies=$common) {
    $plugin = Compile $name ($dependencies + $sources)
    $trace = $plugin.GetMethod('RunSenderCases').Invoke($null,$null)
    $checks = $plugin.GetMethod('RunBindingCases').Invoke($null,$null)
    [pscustomobject]@{ Trace=$trace; BindingChecks=$checks }
}
$pre = Exercise 'W1503_Before' @(($baselineLines -join $nl),$fixture)
$now = Exercise 'W1503_Now' @($binding,$port,$nowFixture)
if ($pre.Trace.Count -lt 200 -or $pre.Trace.Count -ne $now.Trace.Count -or $pre.BindingChecks -ne $now.BindingChecks) {
    throw 'Incomplete binding/trace comparison'
}
for ($i=0;$i -lt $pre.Trace.Count;$i++) {
    if ($pre.Trace[$i] -cne $now.Trace[$i]) { throw "Sender trace mismatch at row $i" }
}
# Also run the original W10 receive/retire cases unchanged. Its small fake
# packet format is intentional; the combined run above uses the real codec.
$tokens=$errors=$null
$null=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot '../Gameplay/test_t3_p3_w10_10.ps1'),[ref]$tokens,[ref]$errors)
$literals=@($tokens | Where-Object Kind -eq HereStringLiteral)
if ($errors -or $literals.Count -ne 2 -or !$literals[1].Value.Contains('TestW1010()')) { throw 'Missing W10 driver' }
$receiveProjection = @($portMembers | Where-Object { $_ -cnotmatch '^private (struct DemonWallDeathSendAdapter|void (Tick|Clear)DemonWallDeathSender\()' })
if ($portMembers.Count - $receiveProjection.Count -ne 3) { throw 'Expected to omit only the three send-side entries in W10' }
$w10Driver = 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $literals[1].Value
$sendDouble = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
    internal sealed class FrameWorkGovernor {}
    internal sealed class DemonWallDeathHost<T> {
        internal interface IAdapter {}
        internal DemonWallDeathHost(List<T> order) {}
        internal void Tick<A>(float now,Dictionary<int,T> c,FrameWorkGovernor g,byte revision,A a) where A:struct,IAdapter {
            throw new InvalidOperationException("unexpected sender tick in receive test");
        }
        internal void Clear() { throw new InvalidOperationException("unexpected sender clear in receive test"); }
    }
}
'@
$w10Type = Compile 'W1503_Receive' @($binding,(OwnerProjection $receiveProjection),$common[3],$common[4],
    $literals[0].Value,$w10Driver,$sendDouble, 'namespace HarmonyLib {}')
$receiveChecks = $w10Type.GetMethod('TestW1010').Invoke($null,$null)
if ($receiveChecks -lt 13) { throw "Incomplete W10 coverage: $receiveChecks" }

# Each control must compile, run and fail at its named behavioral assertion.
$controls = @(
    @('LostScope','binding','if (scopeReady) sender.Tick','sender.Tick','scope lost before sender'),
    @('Watermark','port','if (packet == null) return;','','null packet kept encoding watermark'),
    @('SeatTimeout','port','lastRx < PeerTimeout','lastRx <= PeerTimeout','no admitted slot'),
    @('StreamClear','binding','receiver.ClearDemonWallDeathStreams();','receiver.ClearDemonWallDeathStreams(); sender.Clear();','stream clear kept sender'),
    @('SenderClear','binding','sender.Clear();','sender.Clear(); receiver.ClearDemonWallDeathStreams();','sender clear kept stream'),
    @('ShadowOrder','binding','new DemonWallDeathHost<TCapture>(sendOrder)','new DemonWallDeathHost<TCapture>(new List<TCapture>(32))','census sees live sender list'),
    @('TooMany','host','DemonWallSendLimit = 32','DemonWallSendLimit = 33','bounded round robin 1'),
    @('Expired','host','now - capture.encodedAt >= DemonWallSendSeconds','now - capture.encodedAt > DemonWallSendSeconds','exact original packet age '),
    @('FalseReceipt','host','if (result == SendResult.Sent)','if (result != SendResult.Failed)','only Sent consumes Dropped'),
    @('Unsettled','host','finally { SettleDemonWallSendWork(workGovernor, sendEstimate, sendStart); }','finally { }','governor protocol')
)
foreach ($c in $controls) {
    $b=$binding; $p=$port; $deps=$common.Clone()
    switch -CaseSensitive ($c[1]) {
        binding { $b=Replace-One $b $c[2] $c[3] }
        port { $p=Replace-One $p $c[2] $c[3] }
        host { $deps[0]=Replace-One $deps[0] $c[2] $c[3] }
    }
    $failure=$null
    try { $null=Exercise ('W1503_'+$c[0]) @($b,$p,$nowFixture) $deps }
    catch { $failure=$_.Exception.GetBaseException().Message }
    if (!$failure -or !($failure -ceq $c[4] -or
        ($c[0] -ceq 'Expired' -and $failure.StartsWith($c[4],[StringComparison]::Ordinal)))) {
        throw "Control $($c[0]) expected '$($c[4])', got '$failure'"
    }
}
"W15-03 PASS C#5 in memory: $($now.Trace.Count) identical W7 sender rows ($($now.Trace[-1])); $($now.BindingChecks) binding checks; $receiveChecks original W10 receive cases; $($controls.Count)/$($controls.Count) behavioral mutants; 32768 warmed ticks each (empty / drained capture + valid peer) 0 B. Real capture, sender, receiver, replay, 0xBE codec (660/16 B); engine, governor and peer doubles."
