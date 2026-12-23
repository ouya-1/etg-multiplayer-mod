# T3-P2-W8-01: syntax audit plus an in-memory C# 5 projection of the production owner/iterator.
param([string]$CompareBaseline)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME ($lib + '.dll')))
}
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$ids = 'gunSoulWorldPendingLive','gunSoulWorldRecoveryRoutine','gunSoulWorldHistoryApplied','gunSoulPersonalSequence','gunSoulWorldRecovering','gunSoulWorldRecoveryReady'
$filter = [regex]('\b(' + ($ids -join '|') + ')\b')
$owner = 'GunSoulWorldReplayProgressCore'
$recoveryOwner = 'GunSoulWorldRecoveryState'
function StorageOwner($name) { if ($name -cin 'gunSoulWorldPendingLive','gunSoulWorldRecoveryRoutine') { return $recoveryOwner }; return $owner }
function Check($condition, $message) { if (!$condition) { throw $message } }
function Ast([string]$s) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $parse).GetRoot() }
function DeclaringType($node) {
    for ($p=$node.Parent; $null -ne $p; $p=$p.Parent) {
        if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { return $p.Identifier.ValueText }
    }
    return ''
}
function Audit($s, $file, $result) {
    if (!$filter.IsMatch($s)) { return }
    $ast = Ast $s
    foreach ($n in $ast.DescendantNodes()) {
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $n.Identifier.ValueText -cin $ids -and $n.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $result.Fields.Add(('{0}:{1}:{2}' -f (DeclaringType $n), $n.Identifier.ValueText, $n.Parent.Parent.Modifiers.ToString()))
        }
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $n.Identifier.ValueText -cin $ids) {
            $result.Facades.Add(('{0}:{1}:{2}' -f (DeclaringType $n), $n.Identifier.ValueText, ($n.AccessorList.Accessors.Keyword.ValueText -join ',')))
        }
        if ($n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or $n.Identifier.ValueText -cnotin $ids) { continue }
        $lhs=$n
        if ($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $n.Parent.Name.Span -eq $n.Span) { $lhs=$n.Parent }
        while ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $lhs=$lhs.Parent }
        $p=$lhs.Parent
        $byRef=$p -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $p.RefOrOutKeyword.ValueText -cin 'ref','out'
        $write=($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Left.Span -eq $lhs.Span) -or ($p.Kind().ToString() -in 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression')
        if ($byRef -or ($write -and (DeclaringType $n) -cne (StorageOwner $n.Identifier.ValueText))) {
            $result.Violations.Add(('{0}:{1}:{2}' -f $file, ($n.GetLocation().GetLineSpan().StartLinePosition.Line + 1), $n.Identifier.ValueText))
        }
    }
}
function Results { @{Fields=[Collections.Generic.List[string]]::new(); Facades=[Collections.Generic.List[string]]::new(); Violations=[Collections.Generic.List[string]]::new()} }
$result = Results
$files = @(Get-ChildItem (Join-Path $root src) -Recurse -File -Filter '*.cs')
foreach ($f in $files) { Audit ([IO.File]::ReadAllText($f.FullName)) $f.Name $result }
Check ($result.Violations.Count -eq 0) ("external writes or ref/out: " + ($result.Violations -join ','))
Check ($result.Fields.Count -eq 6) ("fields: "+($result.Fields -join ','))
foreach ($id in $ids) { Check ($result.Fields.Contains(('{0}:{1}:private' -f (StorageOwner $id),$id))) "not one private instance field: $id" }
Check ($result.Facades.Count -eq 2 -and $result.Facades.Contains('EtgMultiplayerPlugin:gunSoulWorldRecovering:get') -and $result.Facades.Contains('EtgMultiplayerPlugin:gunSoulWorldRecoveryReady:get')) 'bool compatibility getters'
$bad = Results
Audit 'class Rogue { void Bad(P p) { p.gunSoulWorldRecovering=false; ++p.gunSoulPersonalSequence; Leak(ref p.gunSoulWorldRecoveryRoutine, out p.gunSoulWorldRecoveryReady); } }' 'negative' $bad
Check ($bad.Violations.Count -eq 4) 'negative controls (write, prefix, ref, out)'
$dir = 'src/Gameplay/Combat/'
$wf = $dir + 'EtgMultiplayerGunSoulWorldRecovery.cs'
$rf = $dir + 'EtgMultiplayerGunSoulResetOwnershipCore.cs'
if ($CompareBaseline) {
    $old = Results
    foreach ($f in $wf,$rf) {
        $raw = git -C $root show ($CompareBaseline + ':' + $f)
        if ($LASTEXITCODE -ne 0) { throw "git show $f" }
        Audit ($raw -join [Environment]::NewLine) $f $old
    }
    Write-Host "BASELINE $CompareBaseline fields=$($old.Fields.Count) directWritesOrRefOut=$($old.Violations.Count) writerFiles=$(@($old.Violations | ForEach-Object { ($_ -split ':')[0] } | Sort-Object -Unique).Count)"
}
function Piece($tree,$name,[string]$nodeType) {
    $hits=@($tree.DescendantNodes() | Where-Object { $_.GetType().Name -ceq $nodeType -and $_.Identifier.ValueText -ceq $name })
    Check ($hits.Count -eq 1) "projection $name ($($hits.Count))"
    return $hits[0]
}
function PieceVariable($tree,$name) {
    $hits=@($tree.DescendantNodes() | Where-Object { $_.GetType().Name -ceq 'VariableDeclaratorSyntax' -and $_.Identifier.ValueText -ceq $name -and $_.Parent.Parent.GetType().Name -ceq 'FieldDeclarationSyntax' })
    Check ($hits.Count -eq 1) "projection field $name ($($hits.Count))"
    return $hits[0]
}
$ct = Ast ([IO.File]::ReadAllText((Join-Path $root ($dir + 'EtgMultiplayerGunSoulWorldReplayProgressCore.cs'))))
$ft = Ast ([IO.File]::ReadAllText((Join-Path $root $wf)))
$wt = Ast ([IO.File]::ReadAllText((Join-Path $root ($dir + 'EtgMultiplayerGunSoulWorld.cs'))))
$rt = Ast ([IO.File]::ReadAllText((Join-Path $root $rf)))
$ht = Ast ([IO.File]::ReadAllText((Join-Path $root ($dir + 'EtgMultiplayerGunSoulReset.cs'))))
$resetHost = Piece $ht GunSoulResetHost StructDeclarationSyntax
Check ($resetHost.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $resetHost.Modifiers.ToString() -ceq 'internal') 'host value-type reset port'
$core = Piece $ct $owner ClassDeclarationSyntax
$recovery = Piece $wt $recoveryOwner ClassDeclarationSyntax
Check ($core.Parent.GetType().Name -ceq 'NamespaceDeclarationSyntax' -and $core.Parent.Name.ToString() -ceq 'EtgMultiplayer' -and $core.Modifiers.ToString() -ceq 'internal sealed') 'standalone progress owner'
Check ($recovery.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $recovery.Modifiers.ToString() -ceq 'private sealed') 'private recovery owner'
Check ($recovery.ToString().Contains('private readonly GunSoulWorldReplayProgressCore progress = new GunSoulWorldReplayProgressCore();')) 'one private progress instance per recovery owner'
foreach ($member in @($core.Members) + @($recovery.Members)) {
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
        Check ($member.ReturnType.ToString() -cin 'void','bool','uint') "mutable return: $($member.Identifier)"
        foreach ($param in $member.ParameterList.Parameters) { Check ($param.Modifiers.Count -eq 0) 'ref/out API' }
    }
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        Check ($member.Type.ToString() -cin 'bool','uint' -and $member.AccessorList.Accessors.Count -eq 1 -and $member.AccessorList.Accessors[0].Keyword.ValueText -ceq 'get') 'mutable getter'
    }
}
$transfer = Piece $wt GunSoulWorldTransfer ClassDeclarationSyntax
$replay = Piece $rt ReplayGunSoulWorldHistory MethodDeclarationSyntax
$receipt = Piece $wt GunSoulOnlineWorldReceiptCore ClassDeclarationSyntax
$parts = @($core.ToString(),$transfer.ToString(),$recovery.ToString(),$receipt.ToString())
$flow = Piece $ft GunSoulWorldRecoveryFlow ClassDeclarationSyntax
$port = Piece $wt GunSoulWorldRecoveryPort StructDeclarationSyntax
Check ($flow.Parent.GetType().Name -ceq 'NamespaceDeclarationSyntax' -and $flow.Parent.Name.ToString() -ceq 'EtgMultiplayer' -and $flow.Modifiers.ToString() -ceq 'internal static') 'standalone recovery flow'
Check ($port.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $port.Modifiers.ToString() -ceq 'internal') 'host value-type recovery port'

# Project the exact production members on the receive/request/replay route. Unrelated
# host-side retirement and native player handling are not needed by this offline fixture.
function TypeSlice($type,[string[]]$names,$overloads=@{}) {
    $members = foreach ($name in $names) {
        $hits = @($type.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return @($_.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }) -ccontains $name
            }
            $_.Identifier.ValueText -ceq $name
        })
        $count = if ($overloads.ContainsKey($name)) { $overloads[$name] } else { 1 }
        Check ($hits.Count -eq $count) "projection $($type.Identifier).$name ($($hits.Count))"
        foreach ($hit in $hits) { $hit.ToString() }
    }
    $header=$type.ToString().Substring(0,$type.OpenBraceToken.Span.End-$type.SpanStart)
    return $header + [Environment]::NewLine + ($members -join [Environment]::NewLine) + [Environment]::NewLine + '}'
}
$aliases = foreach ($name in 'GunSoulWorldRecoveryPort','GunSoulWorldTransfer') {
    $alias=@($flow.Parent.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq $name })
    Check ($alias.Count -eq 1 -and $alias[0].Name.ToString() -ceq ('EtgMultiplayer.EtgMultiplayerPlugin.'+$name)) "flow alias $name"
    $alias[0].ToString()
}
$flowSource=TypeSlice $flow @('GunSoulWorldRecoveryBits','GunSoulWorldRecoveryWrite','Acknowledgement','ReceiveFrame','RequestHistory','AdvanceReplay') @{GunSoulWorldRecoveryWrite=2}
$portSource=TypeSlice $port @('owner','GunSoulWorldRecoveryPort','State','PacketMagic','Revision','End','RequestAt','Pending','CompletedSequence','AppliedTopology','NeedsClientRecovery','PlanApplied','Send','RoomsReady','StartReplay','StartRoutine','StopRoutine','Retire','Results','Objects')
$resetHostSource=TypeSlice $resetHost @('owner','GunSoulResetHost','World','MarkPlanApplied','RecordAppliedHistory','FinishReplay')
$routes=foreach ($name in 'ReceiveGunSoulWorldFrame','TickGunSoulWorldRecovery','CompleteGunSoulWorldRecovery','ClearGunSoulWorldRecovery') {
    (Piece $wt $name MethodDeclarationSyntax).ToString()
}
# The observer instruments disposal only; the replay target/arguments come from the actual host route.
$replayRoute=Piece $wt ReplayGunSoulWorldHistory MethodDeclarationSyntax
Check ($replayRoute.Body.Statements.Count -eq 1 -and ($replayRoute.Body.Statements[0].DescendantTokens().Text -join '') -ceq 'returngunSoulResetOwnership.ReplayGunSoulWorldHistory(this,transfer,history);') 'replay forwarding'
$replayCall=$replayRoute.Body.Statements[0].Expression.ToString()
# Verify the sequence of otherwise unobservable zeroing operations (the chained assignments run right to left).
function Ordered($node,[string[]]$tokens) {
    $s=$node.ToString();$last=-1
    foreach($token in $tokens) { $now=$s.IndexOf($token,$last+1,[StringComparison]::Ordinal); Check ($now -gt $last) "order $token";$last=$now }
}
Ordered (Piece $recovery ClearRecovery MethodDeclarationSyntax) @('new GunSoulWorldRecoveryPort(plugin).StopRoutine(gunSoulWorldRecoveryRoutine);','.Dispose();','gunSoulWorldRecoveryRoutine = null;','ApplyGunSoulWorldRetirement(','gunSoulWorldHistory.Clear();','gunSoulWorldPending.Clear();','gunSoulWorldAppliedPlans.Clear();','gunSoulWorldReceipts.Clear();','gunSoulRecoveryResults.Clear();','progress.ClearSequences();','gunSoulWorldObjectSequence = 0;','gunSoulOnlineRevival = null;','gunSoulOnlineRevivalFailed = false;','CompleteRecovery(plugin);')
Check (((Piece $port StopRoutine MethodDeclarationSyntax).Body.DescendantTokens().Text -join '') -ceq '{owner.StopCoroutine(routine);}') 'port forwards stop to native coroutine'
Ordered (Piece $core ClearSequences MethodDeclarationSyntax) @('gunSoulWorldHistoryApplied = gunSoulPersonalSequence = 0;')
Ordered (Piece $recovery CompleteRecovery MethodDeclarationSyntax) @('progress.CompleteRecovery();','plugin.gunSoulOnlineReceipt.CompleteRecovery();','gunSoulOnlineRevivalFailed = false;','gunSoulWorldPendingLive = null;','gunSoulWorldEnd = null;','gunSoulOnlineRevival = null;')
Ordered (Piece $core CompleteRecovery MethodDeclarationSyntax) @('gunSoulWorldRecovering = false;','gunSoulWorldRecoveryReady = false;')
Ordered (Piece $receipt CompleteRecovery MethodDeclarationSyntax) @('gunSoulWorldOnlineResultApplied = false;')
Ordered (Piece $ct BeginClientRecovery MethodDeclarationSyntax) @('!isClient || gunSoulWorldRecovering','gunSoulWorldRecovering = true;','gunSoulWorldRecoveryReady = false;')
$h = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
namespace UnityEngine {
    internal static class Object { internal static void Destroy(GameObject value) {} }
    internal sealed class GameObject {
        internal void SetActive(bool active) {}
        internal T[] GetInterfacesInChildren<T>() { return new T[0]; }
    }
}
namespace EtgMultiplayer {
__ALIASES__
public class GameManager { public static bool HasInstance=true; public static GameManager Instance=new GameManager(); public object Dungeon=new object(); public bool IsLoadingLevel; }
public static class Time { public static float unscaledTime; }
__CORE__
__FLOW__
internal static class GunSoulResetWire {
    public const byte Live=0, History=1, Retirements=2, HistoryEnd=3, AckMessage=248;
    public class Frame { public uint sequence,history,topologyCut; public Guid participant; public byte phase,mode,members,parts,part; public int deaths; public List<Step> steps=new List<Step>(); }
    public class Step { public int kind,spawnKind; public uint objectId; }
}
public class EtgMultiplayerPlugin {
__TRANSFER__
__RECOVERY__
__RECEIPT__
__PORT__
__RESETHOST__
__ROUTES__
internal class GunSoulWorldObject { internal UnityEngine.GameObject value; internal RoomHandler room; }
internal interface IPlayerInteractable {}
internal interface IEventTriggerable {}
internal class RoomEventTriggerArea { internal readonly List<IEventTriggerable> events = new List<IEventTriggerable>(); }
internal class RoomHandler {
    public readonly Dictionary<int,RoomEventTriggerArea> triggers = new Dictionary<int,RoomEventTriggerArea>();
    internal static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
    internal void DeregisterInteractable(IPlayerInteractable interactable) {}
}
private static readonly FieldInfo GunSoulTriggerMap = typeof(RoomHandler).GetField("triggers");
private class GunSoulRecovery { }
private class ResetOwner {
    private class GunSoulResetPlan { public GunSoulResetWire.Frame frame; public bool running; public List<GunSoulResetWire.Step> steps=new List<GunSoulResetWire.Step>(); }
    private GunSoulResetPlan gunSoulReset; private uint gunSoulCompletedSequence;
    public uint Completed { get { return gunSoulCompletedSequence; } }
    private void GunSoulResetRooms(GunSoulResetHost host,object ignored) {}
    internal void HandleGunSoulResetFrame(EtgMultiplayerPlugin p,GunSoulResetWire.Frame frame) { Verify(p.Pending==null,"consumed before callback");p.handled=frame.sequence; }
__REPLAY__
}
__PROGRESSVIEW__
private readonly ResetOwner gunSoulResetOwnership=new ResetOwner();
__STATEFIELD__
__RECEIPTFIELD__
private readonly HashSet<uint> gunSoulWorldAppliedPlans=new HashSet<uint>();
private readonly Dictionary<int,int> gunSoulWorldReceipts=new Dictionary<int,int>();
private readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults=new List<GunSoulResetWire.Frame>();
private uint gunSoulCompletedSequence { get { return gunSoulResetOwnership.Completed; } }
private bool IsClient=true,sessionStarted=true,clientRecoveryRequired=true,clientHostResumeRequired=false,rooms=true,livePlayer=true;
private uint drillRoomAppliedSequence,handled; private int mySlot=1,manualPeer=1,started;
private const uint Magic=0x4d475445; private const byte ProtocolRevision=255;
private readonly List<byte[]> packets=new List<byte[]>(); private readonly List<string> trace=new List<string>();
private void SendWorldPacket(byte[] b,int peer){packets.Add(b);}
private bool GunSoulWorldRoomsReady(GunSoulResetWire.Frame frame,List<GunSoulResetWire.Step> steps){return rooms;}
private bool GunSoulLivePlayerReady(){return livePlayer;}
private void BeginGunSoulWorldRecovery(){gunSoulWorldProgress.BeginClientRecovery(IsClient);}
private object Field(string name){return typeof(GunSoulWorldRecoveryState).GetField(name, BindingFlags.Instance|BindingFlags.NonPublic).GetValue(gunSoulWorldState);}
private IEnumerator Routine {get{return (IEnumerator)Field("gunSoulWorldRecoveryRoutine");}}
private GunSoulWorldTransfer Pending {get{return (GunSoulWorldTransfer)Field("gunSoulWorldPendingLive");}}
private class Observed : IEnumerator,IDisposable {
    private readonly EtgMultiplayerPlugin p; private readonly IEnumerator inner;
    public Observed(EtgMultiplayerPlugin p,IEnumerator i){this.p=p;inner=i;}
    public object Current {get{return inner.Current;}} public bool MoveNext(){return inner.MoveNext();}public void Reset(){inner.Reset();}
    public void Dispose(){p.CheckClearStage("dispose",true);((IDisposable)inner).Dispose();}
}
private IEnumerator ReplayGunSoulWorldHistory(GunSoulWorldTransfer transfer,bool history){return new Observed(this,__REPLAY_CALL__);}
private void StartCoroutine(IEnumerator r){Verify(r==Routine && r!=null,"assigned before Start");started++;}
private void StopCoroutine(IEnumerator r){Verify(r==Routine,"Stop identity");CheckClearStage("stop",true);}
private void ApplyGunSoulWorldRetirement(GunSoulResetWire.Step step){CheckClearStage("retire",false);gunSoulWorldState.gunSoulWorldObjects.Remove(step.objectId);}
private void CheckClearStage(string s,bool routinePresent){Verify((Routine!=null)==routinePresent && gunSoulWorldProgress.HistoryApplied==2 && gunSoulWorldProgress.PersonalSequence==17 && gunSoulWorldProgress.Recovering && Pending!=null && gunSoulWorldState.gunSoulWorldHistory.Count==1 && gunSoulWorldReceipts.Count==1,s+" sees pre-clear state");trace.Add(s);}
private GunSoulResetWire.Frame Receive(byte mode,uint h,uint seq,byte phase,uint cut,Guid who,byte part,byte parts){
    var f=new GunSoulResetWire.Frame{mode=mode, history=h, sequence=seq, phase=phase, topologyCut=cut, participant=who, part=part, parts=parts,members=1};
    ReceiveGunSoulWorldFrame(f);return f;
}
private void End(uint h,uint seq,byte phase,uint top,Guid who){Receive(GunSoulResetWire.HistoryEnd,h,seq,phase,top,who,0,1);}
private void Hist(uint h,uint seq,byte part,byte parts){Receive(GunSoulResetWire.History,h,seq,3,0,Guid.Empty,part,parts);}
private void Tick(bool personal,bool topology){TickGunSoulWorldRecovery(personal,topology);}
private void RunRoutine(){IEnumerator r=Routine;Verify(r!=null && r.MoveNext() && r==Routine,"first replay yield");Verify(!r.MoveNext() && Routine==null,"replay completion");}
private static int checks;
private static void Verify(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
private bool Defaults(){var c=gunSoulWorldProgress;return Pending==null&&Routine==null&&c.HistoryApplied==0&&c.PersonalSequence==0&&!c.Ready&&!c.Recovering;}
public static int Run(){
    var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();var c=p.gunSoulWorldProgress;Guid id=new Guid("11111111-0000-0000-0000-000000000001");
    Verify(p.Defaults()&&q.Defaults(),"two fresh owners");Verify(!c.BeginClientRecovery(false)&&!c.Recovering,"host excluded");
    Verify(c.BeginClientRecovery(true)&&c.Recovering&&!c.Ready,"client begin");p.Tick(true,true);Verify(!c.Ready,"missing end");
    p.End(0,0,3,0,Guid.Empty);Time.unscaledTime=1;p.Tick(true,true);Verify(c.Ready,"empty finished cut");
    Verify(p.packets.Count==3 && p.packets[2].Length==12 && p.packets[2][5]==2 && p.packets[2][6]==128 && BitConverter.ToUInt32(p.packets[2],8)==0,"history acknowledgment");
    Verify(BitConverter.ToUInt32(p.packets[2],0)==Magic && p.packets[2][4]==GunSoulResetWire.AckMessage && p.packets[2][7]==ProtocolRevision,"recovery flow ACK header");
    Verify(!c.BeginClientRecovery(true)&&c.Ready,"repeat begin is no-op");
    p.End(2,12,3,5,Guid.Empty);p.Hist(2,12,0,1);p.drillRoomAppliedSequence=5;p.Tick(true,true);Verify(!c.Ready&&p.started==0,"history cannot skip #1");
    p.Hist(1,11,0,2);p.Hist(1,11,0,2);Time.unscaledTime=2;p.Tick(true,true);byte[] request=p.packets[p.packets.Count-1];
    Verify(p.started==0&&request[5]==1&&request[6]==129&&BitConverter.ToUInt32(request,8)==1,"missing history part");
    p.Hist(1,11,1,2);p.Tick(false,true);p.Tick(true,false);p.drillRoomAppliedSequence=4;p.Tick(true,true);p.drillRoomAppliedSequence=5;
    GameManager.Instance.IsLoadingLevel=true;p.Tick(true,true);GameManager.Instance.IsLoadingLevel=false;p.rooms=false;p.Tick(true,true);p.rooms=true;
    Verify(p.started==0,"personal/topology/cut/world/room gates");p.Tick(true,true);p.Tick(true,true);Verify(p.started==1,"single in-flight replay");
    p.RunRoutine();Verify(c.HistoryApplied==1&&p.gunSoulCompletedSequence==11,"applied exact first history");p.Tick(true,true);p.RunRoutine();
    Verify(c.HistoryApplied==2&&p.gunSoulRecoveryResults.Count==2&&!c.Ready,"history only, before final gate");p.Tick(true,true);Verify(c.Ready,"contiguous through final");
    p.End(2,13,2,5,id);p.Tick(true,true);Verify(!c.Ready&&p.Routine==null,"non-final participant requires live");
    p.Receive(GunSoulResetWire.Live,0,13,2,0,id,1,2);p.Receive(GunSoulResetWire.Live,0,13,2,0,Guid.Empty,0,2);p.Tick(true,true);
    Verify(p.Routine==null&&p.Pending.received==1,"incomplete/mismatched live cannot replay");
    p.Receive(GunSoulResetWire.Live,0,13,2,0,id,0,2);p.Tick(true,true);p.RunRoutine();p.Tick(true,true);
    Verify(!c.Ready&&c.HistoryApplied==2&&p.Routine==null,"live replay not a final frame or history advance");
    p.End(2,13,3,5,id);p.Tick(true,true);Verify(c.Ready,"matching live complete");
    p.Receive(GunSoulResetWire.Live,0,14,1,0,id,0,1);p.Tick(true,true);Verify(!c.Ready&&p.Routine==null,"future live blocks older end");
    p.End(2,14,3,6,id);p.Tick(true,true);Verify(!c.Ready,"new final topology cut");p.drillRoomAppliedSequence=6;p.Tick(true,true);Verify(c.Ready,"exact cut inclusive");
    var last=p.gunSoulWorldState.gunSoulWorldEnd;
    p.End(1,uint.MaxValue,3,uint.MaxValue,id);p.End(2,13,3,uint.MaxValue,id);p.End(2,14,2,uint.MaxValue,id);
    Verify(object.ReferenceEquals(p.gunSoulWorldState.gunSoulWorldEnd,last)&&!c.Ready,"older history, sequence or phase cannot replace end; stale cut/phase invalidates ready");
    p.Tick(true,true);p.End(2,14,3,5,id);
    Verify(object.ReferenceEquals(p.gunSoulWorldState.gunSoulWorldEnd,last)&&c.Ready,"lower tied cut neither replaces nor invalidates");
    var duplicate=p.Receive(GunSoulResetWire.HistoryEnd,2,14,3,6,id,0,1);
    Verify(object.ReferenceEquals(p.gunSoulWorldState.gunSoulWorldEnd,duplicate)&&!object.ReferenceEquals(duplicate,last)&&c.Ready,"exact tied end replaces inclusively");
    c.CommitPersonalRevival(20);c.RestorePersonalSequence(17);Verify(c.PersonalSequence==17&&q.Defaults(),"sequences isolated");
    p.CompleteGunSoulWorldRecovery();Verify(!c.Recovering&&!c.Ready&&p.Pending==null&&c.PersonalSequence==17&&c.HistoryApplied==2,"completion retains cursors");
    p.Receive(GunSoulResetWire.Live,0,18,1,0,id,0,1);p.Receive(GunSoulResetWire.Live,0,17,1,0,id,0,1);
    p.livePlayer=false;c.ResumePendingLive(p);Verify(p.handled==0&&p.Pending.frame.sequence==18,"hold latest pending");p.livePlayer=true;c.ResumePendingLive(p);
    Verify(p.handled==18&&p.Pending==null,"native live handoff");p.Receive(GunSoulResetWire.Live,0,20,2,0,id,0,1);c.ResumePendingLive(p);
    Verify(c.Recovering&&!c.Ready&&p.Pending!=null,"noninitial live starts recovery");
    p.End(3,21,3,6,id);p.Hist(3,21,0,1);p.Tick(true,true);Verify(p.Routine!=null,"clear active routine");
    p.gunSoulWorldState.gunSoulWorldHistory.Add(new GunSoulResetWire.Frame());p.gunSoulWorldState.gunSoulWorldObjects.Add(42,new GunSoulWorldObject());p.gunSoulWorldReceipts.Add(1,1);
    p.gunSoulWorldState.gunSoulWorldObjectSequence=40;p.gunSoulWorldState.gunSoulOnlineRevival=new GunSoulRecovery();p.gunSoulOnlineReceipt.MarkOnlineResultApplied();p.gunSoulWorldState.gunSoulOnlineRevivalFailed=true;
    p.ClearGunSoulWorldRecovery();Verify(string.Join(",",p.trace.ToArray())=="stop,dispose,retire","Stop -> Dispose -> retire");
    Verify(p.Defaults()&&q.Defaults()&&p.gunSoulWorldState.gunSoulWorldEnd==null&&p.gunSoulWorldState.gunSoulWorldObjectSequence==0&&p.gunSoulWorldState.gunSoulWorldHistory.Count==0&&p.gunSoulWorldState.gunSoulWorldObjects.Count==0&&p.gunSoulWorldState.gunSoulWorldPending.Count==0&&p.gunSoulWorldAppliedPlans.Count==0&&p.gunSoulWorldReceipts.Count==0&&p.gunSoulRecoveryResults.Count==0&&p.gunSoulWorldState.gunSoulOnlineRevival==null&&!p.gunSoulOnlineReceipt.ResultApplied&&!p.gunSoulWorldState.gunSoulOnlineRevivalFailed,"all reset state");return checks;
}
}
}
'@
$h=$h.Replace('__CORE__',$parts[0]).Replace('__TRANSFER__',$parts[1]).Replace('__RECOVERY__',$parts[2]).Replace('__RECEIPT__',$parts[3]).Replace('__REPLAY__',$replay.ToString())
$h=$h.Replace('__ALIASES__',($aliases -join [Environment]::NewLine)).Replace('__FLOW__',$flowSource).Replace('__PORT__',$portSource).Replace('__RESETHOST__',$resetHostSource)
$h=$h.Replace('__ROUTES__',($routes -join [Environment]::NewLine)).Replace('__REPLAY_CALL__',$replayCall)
$h=$h.Replace('__PROGRESSVIEW__',(Piece $wt gunSoulWorldProgress PropertyDeclarationSyntax).ToString())
foreach ($field in @(@('gunSoulWorldState','__STATEFIELD__'),@('gunSoulOnlineReceipt','__RECEIPTFIELD__'))) {
    $h=$h.Replace($field[1],(PieceVariable $wt $field[0]).Parent.Parent.ToString())
}
Add-Type -TypeDefinition $h -CompilerOptions '/langversion:5','/warn:0' -ErrorAction Stop
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Host "PASS T3-P2-W8-01 src=$($files.Count) privateFields=6 externalWrites=0 refOut=0 mutableReturns=0 readonlyFacades=2 negative=4/4 CSharp5=$n/$n resetOrder=stop,dispose,retire,clear,sequences,flags,pending"
