#requires -Version 7
# #3084. Only synthetic in-process packets and game endpoints. No game, sockets, DLLs or scratch files.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$exitFile = 'src/Networking/EtgMultiplayerModProtocolIngress.cs'
$hostFile = 'src/Networking/EtgMultiplayerIngressAdapter.cs'
$serviceFile = 'src/Networking/EtgMultiplayerPacketWorld.cs'
$worldFile = 'src/World/EtgMultiplayerWorld.cs'
$baseline = '482c1432bffd7eaccc80d90e00412cb94ef2818b'
function Source([string]$file) { [IO.File]::ReadAllText((Join-Path $root $file)) }
function Original([string]$file) {
    $lines = git --no-lazy-fetch --no-optional-locks -C $root show ($baseline + ':' + $file)
    if ($LASTEXITCODE -ne 0) { throw "Missing comparison source $file" }
    $lines -join [char]10
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
function Tree([string]$s) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$parse) }
function One($items,[string]$label) {
    $xs = @($items)
    if ($xs.Count -ne 1 -or $null -eq $xs[0]) { throw "Expected one $label; found $($xs.Count)" }
    $xs[0]
}
function TypeNode([string]$file,[string]$name) {
    One ((Tree (Source $file)).GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and $_.Identifier.Text -ceq $name
    }) $name
}
function Member($type,[string]$name) {
    One ($type.Members | Where-Object { $_.Identifier.Text -ceq $name -or
        @($_.Declaration.Variables.Identifier.Text) -ccontains $name }) $name
}
function Same([string]$a,[string]$b,[string]$label) {
    if (($a -replace '\r','') -cne ($b -replace '\r','')) { throw "Changed $label" }
}
function CodeOnly([string]$s) { $s -replace '(?m)//[^\n]*','' }
$old = Original $exitFile
$new = Source $exitFile
$hostNow = Source $hostFile
$partsNow = One ((Tree (Source 'src/World/EtgMultiplayerNativeEnemyObstacles.cs')).GetRoot().Members | Where-Object {
    $_.Members.Members.Identifier.Text -ccontains 'HandleEnemySubParts'
}) 'enemy subparts receiver'
$afterHost = (Tree $hostNow).GetRoot()
$oldOwner = (Tree $old).GetRoot().Members[0].Members[0]
$domain = (Tree $new).GetRoot().Members[0].Members
if ($domain.Count -ne 1 -or $domain[0].Identifier.Text -cne 'ProtocolIngressRoutes' -or
    $domain[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Ingress is not a standalone sealed route owner' }
$serviceNow = Source $serviceFile
if ($serviceNow -match '\bpartial\s+class\s+EtgMultiplayerPlugin\b') {
    throw 'PacketWorld still declares a plugin partial'
}
$adapter = One ($afterHost.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' -and
    ($_.Members.Identifier.Text -ccontains 'HandleWorldPacket')
}) 'relocated protocol adapter'
$offlineParse = $parse.WithPreprocessorSymbols([string[]]@('ETGM_DIFFICULTY_OFFLINE_TEST'))
$offlineHost = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($hostNow, $offlineParse).GetRoot()
if ($offlineHost.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.Text -ceq 'HandleWorldPacket'
}) { throw 'Relocated protocol adapter leaked into the difficulty-offline build' }
$entry=Member $adapter 'HandleWorldPacket'
if ($entry.Modifiers.ToString() -cne 'private' -or $entry.ReturnType.ToString() -cne 'void' -or
    $entry.ParameterList.ToString() -cne '(byte[] data, PeerHandle from)') { throw 'Changed Harmony-original method' }
$caller=Member (TypeNode $worldFile 'EtgMultiplayerPlugin') 'DispatchClientWorldPacket'
$edges=@($caller.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
    $_.ToString() -ceq 'HandleWorldPacket(data, from)' })
if ($edges.Count -ne 2 -or $caller.ToString() -match 'ProtocolIngressRoutes|ingressRoutes') { throw 'Regular or ACK receive bypasses original' }
foreach ($f in 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffects.cs','src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerPunchoutStars.cs') {
    if ((Source $f) -notmatch 'AccessTools\.Method\(typeof\(EtgMultiplayerPlugin\),\s*"HandleWorldPacket",\s*new Type\[\]\s*\{\s*typeof\(byte\[\]\),\s*typeof\(PeerHandle\)\s*\}\)') {
        throw "Lost original selector: $f"
    }
}
$order=@('ProgressAndActors','ProjectilesAndEconomy','BossEffects','PlayerPresentation','SceneAndRoom','ActionsAndCorpses','EnemyAndChallenge','RunAndEquipment')
$ordered=@([regex]::Matches((Member $domain[0] 'HandleWorldPacket').Body.ToString(),'port\.TryDown(\w+)\(') | ForEach-Object {$_.Groups[1].Value})
Same ($order -join ',') ($ordered -join ',') 'downstream priority'

# Resolve actual constant values and callback signatures from the checkout. No hand-authored opcode table.
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' |
    ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) })
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($f in [IO.Directory]::EnumerateFiles((Join-Path $root 'src'),'*.cs',[IO.SearchOption]::AllDirectories)) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($f),$parse,$f))
}
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$index=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('IngressSymbols',$trees.ToArray(),$refs,$opts)
# Roslyn's source symbols implement their public interfaces explicitly. Read those strongly typed
# interfaces in memory so PowerShell cannot silently drop a missing field or overload.
$bindings=@'
using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public sealed class W22Field { public string TypeName; public object Value; }
public sealed class W22Parameter { public string TypeName, Name; public bool IsOut; }
public sealed class W22Method { public string Returns, Parameters; public W22Parameter[] Args; }
public static class W22Symbols {
    public static W22Field Const(Compilation c,string owner,string name) {
        var t=c.GetTypeByMetadataName("EtgMultiplayer."+owner); if(t==null)return null;
        foreach(var s in t.GetMembers(name)){var f=s as IFieldSymbol;if(f!=null&&f.IsConst&&f.HasConstantValue)
            return new W22Field{TypeName=f.Type.ToDisplayString(),Value=f.ConstantValue};} return null;
    }
    public static W22Method Callback(Compilation c,string name,int argCount) {
        var t=c.GetTypeByMetadataName("EtgMultiplayer.EtgMultiplayerPlugin");W22Method result=null;
        foreach(var s in t.GetMembers(name)){var m=s as IMethodSymbol;if(m==null||m.IsStatic||m.Parameters.Length<argCount)continue;
            bool matches=true; for(int i=argCount;i<m.Parameters.Length;i++)if(!m.Parameters[i].IsOptional)matches=false;if(!matches)continue;
            if(result!=null)throw new InvalidOperationException("ambiguous callback: "+name);
            var syntax=(MethodDeclarationSyntax)m.DeclaringSyntaxReferences[0].GetSyntax();
            var a=new List<W22Parameter>();foreach(var p in m.Parameters)a.Add(new W22Parameter{TypeName=p.Type.ToDisplayString(),Name=p.Name,IsOut=p.RefKind==RefKind.Out});
            result=new W22Method{Returns=syntax.ReturnType.ToString(),Parameters=syntax.ParameterList.ToString(),Args=a.ToArray()};}
        if(result==null)throw new InvalidOperationException("missing callback: "+name);return result;
    }
}
'@
$symbolRefs=[Microsoft.CodeAnalysis.MetadataReference[]]@($refs+
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([Microsoft.CodeAnalysis.Compilation].Assembly.Location)+
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([Microsoft.CodeAnalysis.CSharp.CSharpCompilation].Assembly.Location))
$bindingCmp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W2201Binding',[Microsoft.CodeAnalysis.SyntaxTree[]]@((Tree $bindings)),$symbolRefs,$opts)
$mem=[IO.MemoryStream]::new()
try { $emit=$bindingCmp.Emit($mem); if(!$emit.Success){throw ($emit.Diagnostics -join [char]10)}; $null=[Reflection.Assembly]::Load($mem.ToArray()) }
finally {$mem.Dispose()}
$values=@{}
function Constant([string]$owner,[string]$field,[bool]$required) {
    $f=[W22Symbols]::Const($index,$owner,$field)
    if($null -ne $f){
        if(!$values.ContainsKey($owner)){$values[$owner]=@{}}
        $value=[Convert]::ToString($f.Value,[Globalization.CultureInfo]::InvariantCulture)
        $values[$owner][$field]='internal const '+$f.TypeName+' '+$field+' = '+$value+';'
        return
    }
    if ($required) { throw "Cannot bind protocol constant $owner.$field" }
}
$oldRoutes=(Member $oldOwner 'HandleWorldPacket').ToString()+[char]10+
    (($oldOwner.Members | Where-Object {$_.Identifier.Text -clike 'TryDown*'} | ForEach-Object {$_.ToString()}) -join [char]10)
# Supply the old entry's private constant only to the pinned Before assembly.
$genFile='src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerGenerationAuthority.cs'
$legacyGen=One ((Tree (Original $genFile)).GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.Text -ceq 'MsgGenAuthority'
}) 'frozen generation opcode'
$liveGen=[W22Symbols]::Const($index,'GenerationAuthorityWire','MsgGenAuthority')
if($legacyGen.Parent.Type.ToString() -cne 'byte' -or $legacyGen.Initializer.Value.Token.Value -ne 0xAE -or
    $null -eq $liveGen -or $liveGen.TypeName -cne 'byte' -or $liveGen.Value -ne 0xAE){throw 'Generation opcode differs from frozen 0xAE'}
$legacyGenFixture='namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+$legacyGen.Parent.Parent.ToString()+'} }'
foreach($m in [regex]::Matches((CodeOnly $oldRoutes),'(?<![.\w])(Msg\w+|ProtocolRevision)\b')) {
    if($m.Value -ceq 'MsgGenAuthority'){continue}
    Constant 'EtgMultiplayerPlugin' $m.Value $true
}
foreach($m in [regex]::Matches((CodeOnly ($oldRoutes+$new+$hostNow)),'(?<![.\w])([A-Z]\w+)\.(\w+)\b')){
    $cls=$m.Groups[1].Value; $field=$m.Groups[2].Value
    if ($cls -in 'StateFrameCoalesceWire','PacketEntry') {continue}
    Constant $cls $field $false
}
foreach($n in 'Revision','Magic','MaxInnerPayload','MsgWorldEnvelope','ScopeUnknown','ScopeRun','ScopeFloor','ScopeControl','CompatibilityRevision'){
    Constant 'WireProtocol' $n $true
}
foreach($n in 'MaxHitAckDepth','MaxHitAckRecords','MsgEnemyHitAck'){Constant 'EtgMultiplayerPlugin' $n $true}
Constant 'ActorPacketWire' 'BossRecordSize' $true
Constant 'EtgMultiplayerPlugin+WorldPacketAccess' 'RoomRecordSize' $true
$actors=TypeNode 'src/Networking/EtgMultiplayerPacketActors.cs' 'PacketActors'
$worldRules=TypeNode $serviceFile 'WorldPacketShapePolicy'
$wire=TypeNode 'src/Networking/EtgMultiplayerProtocol.cs' 'WireProtocol'
$extra=@{
    WireProtocol=((@('RunScopedTypes','ControlScopedTypes','ScopeOf')|ForEach-Object{(Member $wire $_).ToString()}) -join [char]10)
    EnemySubPartsWire='internal sealed class Record {}'
    PlayerCheeseWire='internal struct Frame { internal int Marker; } internal static Frame ReadValidated(byte[] d) { return new Frame { Marker=d[8] }; }'
    PlayerCardboardWire='internal struct Frame { internal int Marker; } internal static Frame ReadValidated(byte[] d) { return new Frame { Marker=d[8] }; }'
    GripMasterBanishWire='internal static bool TryRead(byte[] d,byte revision,out GripMasterBanishEvent e) { e=new GripMasterBanishEvent(); return d.Length==32 && d[7]==revision; }'
}
$decl=@(); $nested=@()
$nested+=(Member $actors 'IsCompleteBossState').ToString()
$nested+=(Member $worldRules 'IsCompleteRoomStatePacket').ToString().Replace('Port.', 'WorldPacketAccess.')
foreach($owner in ($values.Keys|Sort-Object)){
    $fields=($values[$owner].Values|Sort-Object) -join [char]10
    if ($owner -cin 'AuthoredAudioDeliveryWire','CompatBeamMeshWire'){ continue } # Compile the actual codec, including the End/ACK discriminators.
    if ($owner -ceq 'EtgMultiplayerPlugin'){ $nested+=$fields; continue }
    if ($owner.Contains('+')) { $nested+='internal static class '+$owner.Split('+')[1]+'{'+$fields+'}'; continue }
    $decl+='internal static class '+$owner+'{'+$fields+[char]10+$extra[$owner]+'}'
}
# Spy only on unrelated game callbacks. A removed/mistyped product callback does not get an automatic stub.
$leaves=@([regex]::Matches((CodeOnly $oldRoutes),'(?<![.\w])((?:Handle|Accept|Receive|Apply|Dispatch|TryHandle)\w+)\(') |
    ForEach-Object {$_.Groups[1].Value} | Sort-Object -Unique | Where-Object {
        $_ -cnotin 'HandleWorldPacket','HandleStateCoalescedBatch','HandleEnemySubParts'
    })
$arity=@{}
foreach($m in $oldOwner.Members | Where-Object {$_.Identifier.Text -ceq 'HandleWorldPacket' -or $_.Identifier.Text -clike 'TryDown*'}){
    foreach($call in $m.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]}){
        $callee=$call.Expression.ToString();if($leaves -ccontains $callee){$arity[$callee]=$call.ArgumentList.Arguments.Count}
    }
}
foreach($name in $leaves){
    $method=[W22Symbols]::Callback($index,$name,$arity[$name])
    $bytes='null';$tag='0';$init=''
    foreach($p in $method.Args) {
        if($p.IsOut){$init+=$p.Name+'=null;';continue}
        $t=$p.TypeName
        if($t -ceq 'byte[]'){$bytes=$p.Name}
        elseif($t -ceq 'EtgMultiplayer.PeerHandle'){$tag=$p.Name+'.id'}
        elseif($t -cin 'int','ushort','byte'){$tag=$p.Name}
        elseif($t -cmatch 'Player(?:Cheese|Cardboard)Wire\.Frame$'){$tag=$p.Name+'.Marker'}
        elseif($t -cmatch '\.Peer$'){$tag='('+$p.Name+'==null?0:1)'}
    }
    $ret=switch($method.Returns){'void'{''}'bool'{'return true;'}default{throw "Unexpected return type for $name"}}
    $nested+='private '+$method.Returns+' '+$name+$method.Parameters+
        '{'+$init+'Mark("'+$name+'",'+$bytes+','+$tag+');'+$ret+'}'
}
$common=@'
using System;
using System.Collections.Generic;
using System.Net;
namespace EtgMultiplayer {
internal enum PacketEntry { Whole }
internal static class PacketValidationDispatcher {
    internal static bool TryValidatePacketShape(byte[] data,int offset,int count,byte tag,out bool valid){
        return EtgMultiplayerPlugin.TryValidatePacketShape(data,offset,count,tag,out valid);
    }
    internal static bool IsCompletePacketCore(byte[] data,int offset,int count,PacketEntry entry){
        if(offset!=0 || count!=data.Length || entry!=PacketEntry.Whole) throw new Exception("wrong fallback range");
        return EtgMultiplayerPlugin.IsCompletePacket(data);
    }
}
internal sealed class AIActor {}
internal sealed class GripMasterBanishEvent {}
internal interface IEtgEnemyLifecycleRoute { void SpawnEnemy(byte[] data); }
internal sealed class EtgDomainRouteBinding {
    private readonly EtgMultiplayerPlugin owner;
    internal EtgDomainRouteBinding(EtgMultiplayerPlugin owner){this.owner=owner;}
    internal void SpawnEnemy(byte[] data){owner.Mark("BoundSpawn",data,0);}
}
internal sealed class EnemySubParts {
    internal sealed class SubPartView {} internal sealed class PendingSubPart {} internal sealed class ToadieScepterView {}
    readonly EtgMultiplayerPlugin.EnemySubPartsPort port;
    internal EnemySubParts(EtgMultiplayerPlugin.EnemySubPartsPort p,EtgMultiplayerPlugin.EnemySubPartsState s){port=p;}
    internal void BroadcastEnemySubParts(){} internal void HandleEnemySubParts(byte[] d){port.Log("parts:"+d[4]);}
    internal void TickEnemySubParts(float dt){} internal void ClearEnemySubPartsState(){} internal void SampleEnemy(int id,AIActor a,string guid,int floor){}
    internal static void HideTerminalMuleShadow(string guid,AIActor a){}
}
public partial class EtgMultiplayerPlugin:IEtgEnemyLifecycleRoute {
    private sealed class EnemyState { internal AIActor actor;internal string guid;internal int floor;internal bool hasSampleSeq,inactive,gone,clientTerminal; }
    private sealed class Peer { internal bool associatedMeshes,recoveryRequired,transportRecoveryPending; internal PeerHandle handle,marker77Handle; internal uint marker77Generation,connectionGeneration,marker77Binding,originBinding; internal Guid marker77Wire; internal int assignedSlot; }
    internal sealed class PlayerShotOwnerLease {}
    bool IsClient,hosting,sessionStarted=true,profileEnabled;int mySlot=3,hostFloorCounter,enemyRemoveArrivals;uint currentEnvelopeBinding=77;
    readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    readonly Dictionary<uint,int> pendingProjectileContacts=new Dictionary<uint,int>();
    readonly PeerHandle manualPeer=new PeerHandle{id=12};
    EtgDomainRouteBinding domainRoutes;
    sealed class Clock { long value; internal long ElapsedTicks { get {return ++value;} } }
    readonly Clock profileClock=new Clock();
    sealed class Admission {internal int rejects; internal void RecordEnvelopeReject(){++rejects;} }
    readonly Admission sessionAdmission=new Admission();
    static bool IsEnemySampleNewer(uint a,uint b){return a>b;}
    bool BroadcastWorldPacket(byte[] d){return true;}
    bool RemoteIdentityAdmitted(int slot,uint binding,Peer p){return slot==0&&binding==77&&p==remotePlayers[0];}
    void IEtgEnemyLifecycleRoute.SpawnEnemy(byte[] d){Mark("UnboundSpawn",d,0);}
    void LogBoth(string value){Mark(value,null,0);}
    void ProfileInvalidPacket(byte opcode){events.Add("invalid:"+opcode);}
    void ProfileCoalescedChild(byte opcode,long t){events.Add("profile:"+opcode+":"+t);}
    // Two real range validators supply the admitted and truncated typed children. A deliberately
    // unowned shape exercises the whole-packet fallback contract, not the full shape matrix.
    internal static bool TryValidatePacketShape(byte[] d,int offset,int n,byte tag,out bool valid){
        if(tag==MsgBossState){valid=IsCompleteBossState(n,d[offset+6],d[offset+7]);return true;}
        if(tag==MsgRoomState){valid=IsCompleteRoomStatePacket(n,d[offset+6],d[offset+7]);return true;}
        valid=false;return false;
    }
    internal static bool IsCompletePacket(byte[] d){return d.Length==12&&d[5]!=0xee;}
    readonly List<string> events=new List<string>(); readonly List<byte[]> buffers=new List<byte[]>();
    internal void Mark(string name,byte[] d,int tag){events.Add(name+":"+tag+":"+(d==null?"-":(d[4]+":"+d.Length+":"+d[d.Length-1])));if(d!=null)buffers.Add(d);}
    void HandleClientWorldPacket(byte[] d,PeerHandle from){Mark("up",d,from.id);}
    sealed class HitTicket {}
    static class EnemyHitBatchAckWire { internal const int RecordSize=18, SingleSize=26; }
    sealed class AckScope {
        internal int begins,restores; internal HitTicket Ack;
        internal void BeginBatchAck(){++begins;Ack=null;} internal void BeginAck(HitTicket t){++begins;Ack=t;}
        internal void RestoreAck(HitTicket t){++restores;Ack=t;}
    }
    readonly AckScope combatHitScope=new AckScope();int hitReceiveDepth,hitAckScratchDepth;
    readonly List<byte[]> nestedHitReceive=new List<byte[]>(),nestedHitAckScratch=new List<byte[]>();
    readonly List<HitTicket[]> hitAckOwners=new List<HitTicket[]>();byte[] currentHitAckBatch;
    readonly byte[][] envelopeBorrowBuffers=new byte[WireProtocol.MaxInnerPayload+1][];
    static bool ValidateEnemyHitBatchAckPacket(byte[] d){return d.Length==8+EnemyHitBatchAckWire.RecordSize*d[6];}
    HitTicket CaptureHitAck(uint id){return new HitTicket();}

    static EtgMultiplayerPlugin Make(int role){var p=new EtgMultiplayerPlugin();p.IsClient=(role&1)!=0;p.hosting=(role&2)!=0;
        if((role&4)!=0)p.domainRoutes=new EtgDomainRouteBinding(p);p.remotePlayers[0]=new Peer();return p;}
    static byte[] Packet(byte op,int n,byte marker){var d=new byte[n];Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,d,0,4);
        d[4]=op;d[7]=WireProtocol.Revision;if(n>8)d[n-1]=marker;return d;}
    static byte[] Batch(byte[] a,byte[] b){var d=new byte[12+a.Length+b.Length];StateFrameCoalesceWire.WriteHeader(d,0,2);int pos=8;
        foreach(byte[] s in new byte[][] {a,b}){d[pos++]=(byte)s.Length;d[pos++]=(byte)(s.Length>>8);Buffer.BlockCopy(s,0,d,pos,s.Length);pos+=s.Length;}return d;}
    string Events(){return string.Join("|",events.ToArray());}
    string Counters(){return hwpChunkEntered+":"+goopIngressCounters.ChunkDispatchSeen+":"+hwpStatsEntered+":"+runStatsDispatchReached+":"+
        enemyRemoveArrivals+":"+sessionAdmission.rejects+":"+pendingProjectileContacts.Count;}
    // Keep the entire original malformed C0 vector: it used to reach the ACK callback, but
    // since Site7 shares C0, an invalid body must reach neither the ACK nor delivery callback.
    public static string MalformedC0(int role) {
        var p=Make(role); byte op=AuthoredAudioDeliveryWire.AckMessage; var d=Packet(op,32,op);
        d[6]=2; d[8]=21; p.pendingProjectileContacts[21]=1; p.HandleWorldPacket(d,p.manualPeer);
        return p.Events()+";"+p.Counters();
    }
    public static string[] AllRoutes(){
        var result=new List<string>();foreach(int role in new int[]{0,1,2,3,5}){
            for(int op=0;op<=255;op++){var p=Make(role);var d=Packet((byte)op,32,(byte)op);
                d[6]=2;d[8]=21;
                if(op==AuthoredAudioDeliveryWire.AckMessage)
                    d=AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame { Kind=AuthoredAudioDeliveryWire.Ack, Stream=1, Sequence=1 },WireProtocol.Revision);
                p.pendingProjectileContacts[21]=1;p.HandleWorldPacket(d,p.manualPeer);
                if(op==AuthoredAudioDeliveryWire.AckMessage && p.Events()!=((role&1)!=0?"HandleAuthoredAudioUplinkAck:0:192:32:0":""))
                    throw new Exception("valid C0 storage ACK route differs");
                result.Add(p.Events()+";"+p.Counters());}
        }return result.ToArray();
    }
    static void Check(bool ok,string name,ref int n){if(!ok)throw new Exception(name);++n;}
    public static int Scenarios(){
        int n=0;var p=Make(1);var q=Make(1);var a=Packet(MsgBossState,12,41);var b=Packet(MsgRoomState,12,42);var fallback=Packet(0xC9,12,43);
        p.DispatchClientWorldPacket(a,p.manualPeer);p.DispatchClientWorldPacket(b,p.manualPeer);string singles=p.Events();
        Check(p.events.Count==2&&p.events[0].StartsWith("HandleBossState:")&&p.events[1].StartsWith("HandleRoomState:"),"known leaves",ref n);
        q.HandleWorldPacket(Batch(a,b),q.manualPeer);Check(q.Events()==singles,"two standalone routes equal batch",ref n);
        Check(q.buffers.Count==2&&object.ReferenceEquals(q.buffers[0],q.buffers[1]),"same-length borrow reused",ref n);
        var scan=Batch(a,b);var pre=Make(1);int count;
        Check(StateFrameCoalesceWire.TryUnpackSlices(scan,0,scan.Length,pre.coalescedUnpackScratch,out count)&&count==2,"actual structural preflight",ref n);
        pre.DispatchStateCoalescedBatch(scan,pre.manualPeer,true,count);Check(pre.Events()==singles,"preparsed envelope sees same instance scratch",ref n);
        Check(!object.ReferenceEquals(pre.coalescedUnpackScratch,q.coalescedUnpackScratch)&&!object.ReferenceEquals(pre.buffers[0],q.buffers[0]),"no cross-instance storage",ref n);
        p=Make(1);p.HandleStateCoalescedBatch(Batch(fallback,fallback),p.manualPeer,true);
        Check(p.events.Count==2&&!object.ReferenceEquals(p.buffers[0],p.buffers[1]),"unowned shapes checked whole and owned separately",ref n);
        p=Make(2);p.HandleStateCoalescedBatch(scan,new PeerHandle{id=39},false);
        Check(p.events.Count==2&&p.events[0]=="up:39:112:12:41"&&p.events[1]=="up:39:116:12:42","upstream source, bytes and order",ref n);
        p=Make(1);p.profileEnabled=true;p.HandleStateCoalescedBatch(scan,p.manualPeer,true);
        Check(p.events.Count==4&&p.events[1]=="profile:112:1"&&p.events[3]=="profile:116:1","profiling after each delivered child",ref n);
        p=Make(1);p.HandleWorldPacket(Packet(0,12,0),p.manualPeer);p.HandleWorldPacket(Packet(4,12,0),p.manualPeer);p.HandleWorldPacket(Packet(5,12,0),p.manualPeer);
        Check(p.events.Count==0,"unknown and legacy single have no handler",ref n);
        foreach(int size in new int[]{8,9,18,scan.Length-1}){
            var cut=new byte[size];Buffer.BlockCopy(scan,0,cut,0,size);p=Make(1);p.HandleWorldPacket(cut,p.manualPeer);
            Check(p.buffers.Count==0&&p.sessionAdmission.rejects==1&&p.Events()=="invalid:44","truncated batch: "+size,ref n);
        }
        foreach(byte op in new byte[]{0,0x2c,0x0f,1,0x31}){
            var bad=Batch(a,Packet(op,12,1));p=Make(1);p.HandleWorldPacket(bad,p.manualPeer);
            Check(p.events.Count==1&&p.buffers.Count==0&&p.sessionAdmission.rejects==1,"reject entire batch, incl earlier valid sibling: "+op,ref n);
        }
        p=Make(1);p.HandleWorldPacket(Batch(a,Packet(MsgRoomState,8,0)),p.manualPeer);
        Check(p.events.Count==1&&p.events[0].StartsWith("HandleBossState:"),"truncated typed child skipped",ref n);
        var invalid=Packet(0xC9,12,0);invalid[5]=0xee;p=Make(1);p.HandleWorldPacket(Batch(invalid,b),p.manualPeer);
        Check(p.events.Count==1&&p.events[0].StartsWith("HandleRoomState:"),"failed whole fallback skipped; good sibling kept",ref n);
        p=Make(1);p.DispatchClientWorldPacket(Packet(MsgEnemyHitAck,EnemyHitBatchAckWire.SingleSize,1),p.manualPeer);
        Check(p.events.Count==1&&p.events[0].StartsWith("HandleEnemyHitAck:")&&p.combatHitScope.begins==1&&p.combatHitScope.restores==1&&p.hitReceiveDepth==0,"real ACK caller, captured and restored",ref n);
        p=Make(1);p.HandleWorldPacket(Packet(MsgBlankBossCap,8+BlankBossCapWire.WireByteLength,1),p.manualPeer);
        p.HandleWorldPacket(Packet(MsgBlankBossCap,8+BlankBossCapWire.WireByteLength,1),new PeerHandle{id=55});
        p.HandleWorldPacket(Packet(MsgBlankBossCap,9,1),p.manualPeer);
        Check(p.events.Count==1&&p.events[0].StartsWith("TryHandleBlankBossCapPacketFromHost:"),"host and size gates retained",ref n);
        p=Make(1);p.HandleWorldPacket(Packet(DoorLockWire.MsgDoorLockState,SharedKeyWire.Size,1),p.manualPeer);
        p.HandleWorldPacket(Packet(DoorLockWire.MsgDoorLockState,DoorLockWire.StateSize,1),p.manualPeer);
        Check(p.events.Count==2&&p.events[0].StartsWith("TryHandleSharedKeyPacketFromHost:")&&p.events[1].StartsWith("HandleDoorLockState:"),"shared/individual lock lengths",ref n);
        var gen=Packet(0xAE,32,71);p=Make(1);p.HandleWorldPacket(gen,p.manualPeer);
        Check(p.events.Count==1&&p.events[0].StartsWith("HandleGenAuthorityChunk:")&&object.ReferenceEquals(p.buffers[0],gen),"0xAE client callback and original buffer",ref n);
        p=Make(2);p.HandleWorldPacket(gen,p.manualPeer);
        Check(p.events.Count==0,"0xAE not delivered as a client packet on host",ref n);
        var method=typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,
            null,new Type[]{typeof(byte[]),typeof(PeerHandle)},null);
        Check(method!=null&&method.IsPrivate&&method.ReturnType==typeof(void)&&method.DeclaringType==typeof(EtgMultiplayerPlugin),"exact physical original",ref n);
        return n;
    }
} }
'@
$oldWorld=TypeNode $worldFile 'EtgMultiplayerPlugin'
$borrow=(Member $oldWorld 'CanBorrowEnvelopeInner').ToString()
foreach($m in [regex]::Matches((CodeOnly $borrow),'(?<![.\w])(Msg\w+)\b')) {
    # Some borrow-only keys are not routed downstream. Add their definitions to the plugin projection.
    if(!$values['EtgMultiplayerPlugin'].ContainsKey($m.Value)){
        Constant 'EtgMultiplayerPlugin' $m.Value $true; $nested+=$values['EtgMultiplayerPlugin'][$m.Value]
    }
}
$nested+=$borrow
$nested+=$caller.ToString()
$extraWire=@(
    & (Join-Path $PSScriptRoot 'contracts/test_packet_combat.ps1') -MeshProjection WireAndCodec
    (TypeNode 'src/Networking/EtgMultiplayerPacketSlice.cs' PacketSlice).ToString()
    (TypeNode 'src/Networking/EtgMultiplayerTeamEntryWire.cs' TeamEntryWire).ToString()

    (TypeNode 'src/Networking/EtgMultiplayerStateCoalesce.cs' 'StateFrameCoalesceWire').ToString()
    (TypeNode 'src/Networking/EtgMultiplayerTransport.cs' 'PeerHandle').ToString()
    (TypeNode 'src/Networking/EtgMultiplayerTransport.cs' 'ChannelId').ToString()
    (TypeNode 'src/Networking/EtgMultiplayerTransport.cs' 'DeliveryKind').ToString()
)
$projected="using System; using System.Collections.Generic; using System.Net; namespace EtgMultiplayer {"+($extraWire -join [char]10)+[char]10+
    ($decl -join [char]10)+' public partial class EtgMultiplayerPlugin {'+($nested -join [char]10)+'} }'
function Compile([string]$tag,[string[]]$parts) {
    $all=[Microsoft.CodeAnalysis.SyntaxTree[]]@($parts|ForEach-Object{ Tree $_ })
    $cmp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W2201'+$tag,$all,$refs,$opts)
    $buf=[IO.MemoryStream]::new()
    try {
        $emit=$cmp.Emit($buf)
        if(!$emit.Success){throw ($tag+': '+(($emit.Diagnostics|Where-Object Severity -eq 'Error'|ForEach-Object {$_.ToString()}) -join [char]10))}
        return [Reflection.Assembly]::Load($buf.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
    } finally {$buf.Dispose()}
}
$shared=@($projected,$common,(Source 'src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs'),(Source 'src/Networking/EtgMultiplayerIngressState.cs'),(Source 'src/Networking/EtgMultiplayerGoopIngressCountersCore.cs'),
    (Source 'src/Networking/EtgMultiplayerTransportPolicy.cs'))
$ref=Compile 'Before' ($shared+@($old,$legacyGenFixture))
$relayFile='src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatBeamRelay.cs'
$meshHost=TypeNode 'src/Presentation/EtgMultiplayerPlayerMeshes.cs' EtgMultiplayerPlugin
$neg=foreach ($n in 'NegotiatedMarker77Source','NegotiatedTrailSource') { (Member $oldWorld $n).ToString() }
$modern = "using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { " + ($neg -join [char]10) + @'
    Guid wireSessionId; uint localOriginBinding; readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    bool IsCompletePlayerMesh(byte[] d) { return CompatBeamMeshWire.IsCompleteShape(new PacketSlice(d),WireProtocol.Revision); }
    bool HandleRoutedPlayerMesh(CompatBeamMeshCodec.TrailPacket route,out PlayerShotOwnerLease lease){throw new Exception("unexpected negotiated mesh");}
'@ + (Member $meshHost HandleTransportPlayerMesh).ToString() + '}}'
$codec=TypeNode $relayFile CompatBeamMeshCodec
$route=(@('TrailPacket','TryReadRoute','TryPeekPacketKind') | ForEach-Object { (Member $codec $_).ToString() }) -join [char]10
$projectedNow=$projected.Replace('internal static class CompatBeamMeshCodec {', 'internal static class CompatBeamMeshCodec {' + $route)
$now=Compile 'After' (@($projectedNow)+$shared[1..($shared.Count-1)]+@($modern,$new,$hostNow,('using System; '+$partsNow.ToString())))
$before=$ref::AllRoutes();$after=$now::AllRoutes()
if($before.Length -ne 1280 -or $after.Length -ne $before.Length){throw 'Incomplete role/byte matrix'}
for($i=0;$i -lt $before.Length;$i++){if($before[$i] -cne $after[$i]){throw "Route mismatch case $i : $($before[$i]) vs $($after[$i])"}}
foreach ($role in 0,1,2,3,5) {
    $suffix=';0:0:0:0:0:0:1'
    $oldEvents=if ($role -band 1) { 'HandleAuthoredAudioUplinkAck:0:192:32:192' } else { '' }
    if ($ref::MalformedC0($role) -cne ($oldEvents+$suffix) -or $now::MalformedC0($role) -cne $suffix) {
        throw "Malformed C0 archived/current route differs for role $role"
    }
}
$nc=$now::Scenarios();$nr=$ref::Scenarios();if($nc -ne $nr){throw 'Scenario count differs'}
'PASS W22-01 C#5 offline: {0}/{0} role/opcode comparisons; {1}/{1} scenarios on each version; {2} real callback signatures; 2 world calls, 2 Harmony selectors. Wire {3}, compat {4}.' -f
    $before.Length,$nc,$leaves.Count,[W22Symbols]::Const($index,'WireProtocol','Revision').Value,
    [W22Symbols]::Const($index,'WireProtocol','CompatibilityRevision').Value
