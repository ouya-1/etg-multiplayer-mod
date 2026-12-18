#requires -Version 7.0
# #2658: memory only. Project the real owner, views and core; replace the game clock and opaque payloads.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root src)
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$names = 'activeCheckpointNativeRestore|availableHostCheckpoint|clientCheckpointNativeRestore|clientHostCheckpoint|clientHostResumeCompletedEpoch|continuingHostCheckpoint|hostCheckpointError|hostCheckpointNativeRestore|hostCheckpointNoticeUntil|hostCheckpointRetry|hostContinuationPending|hostContinuationPrepared|hostSelectingCharacter|pendingHostCheckpoint'.Split('|')
function Member($id) { Get-TestMember -Index $index -Id $id }
$core = Member "T:$plugin.HostCheckpointHandoffCore"
$owner = Member "F:$plugin.checkpointHandoff"
if ($core.Node.Modifiers.ToString() -cne 'private sealed' -or
    $owner.Node.Modifiers.ToString() -cne 'private readonly' -or
    $owner.Node.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new HostCheckpointHandoffCore()') { throw 'Owner' }
foreach ($name in $names) {
    $field = Member "F:$plugin.HostCheckpointHandoffCore.$name"
    $view = Member "P:$plugin.$name"
    if ($field.Node.Modifiers.ToString() -cne 'private' -or $view.Node.AccessorList.Accessors.Count -ne 1 -or
        $view.Node.AccessorList.Accessors[0].Keyword.Text -cne 'get' -or
        $view.Source -cnotmatch 'return checkpointHandoff\.' -or $view.Path -cne $core.Path) { throw "Storage/view $name" }
}
foreach ($m in $core.Node.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        if ($m.Type.ToString() -cnotin 'HostCheckpoint','CheckpointNativeRestore','string','uint','bool','float' -or
            $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get') {throw "Export $m"}
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
        if ($m.ReturnType.ToString() -cne 'void' -or $m.ParameterList.ToString() -cmatch '\b(ref|out)\b') {throw "Escape $m"}
    } elseif ($m.Modifiers.ToString() -cne 'private') {throw "Storage $m"}
}
$pattern = ($names -join '|') + '|\\[uU]'
function Leaks($tree) {
    if ($tree.ToString() -cnotmatch $pattern) {return}
    foreach ($t in $tree.GetRoot().DescendantTokens()) {
        if ($t.ValueText -cnotin $names) {continue}
        if ($tree.FilePath -ceq $core.Path -and $core.Node.Span.Contains($t.Span)) {continue}
        $n = $t.Parent
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) { "Field $n"; continue }
        while ($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
               $n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ElementAccessExpressionSyntax] -or
               $n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $n = $n.Parent }
        $p = $n.Parent
        if (($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Left -eq $n) -or
            ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $p.RefOrOutKeyword.Text) -or
            ($p.Kind().ToString() -in 'PreIncrementExpression','PreDecrementExpression','PostIncrementExpression','PostDecrementExpression')) {
            "$($tree.FilePath):$p"
        }
    }
}
$bad = @(foreach ($tree in $index.Compilation.SyntaxTrees) {Leaks $tree})
if ($bad.Count) { throw "External writes: $bad" }
$negative = 'p.hostContinuationPending = true;', 'p.hostCheckpointRetry++;', 'F(ref clientHostCheckpoint);',
    'F(out p.hostCheckpointError);', 'pendingHostCheckpoint.floor.cloneSlot = 0;', 'hostCheckpointNoticeUntil += 1;'
foreach ($mutation in $negative) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class T { void Test() { $mutation } }", $core.Node.SyntaxTree.Options)
    if (@($tree.GetDiagnostics()).Count -or @(Leaks $tree).Count -ne 1) { throw "Missed $mutation" }
}
function Order($s,[string[]]$parts) {
    $pos = 0
    foreach ($part in $parts) {
        $pos = $s.IndexOf($part,$pos,[StringComparison]::Ordinal)
        if ($pos -lt 0) {throw "Order: $part"}
        $pos += $part.Length
    }
}
function Body($name) { (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Source }
Order $core.Source @('void CompleteClientResume(', 'clientHostResumeCompletedEpoch = epoch;', 'clientHostCheckpoint = null;')
Order $core.Source @('void ResetSlotCheckpoints()', 'availableHostCheckpoint = pendingHostCheckpoint = continuingHostCheckpoint = null;',
    'hostContinuationPending = hostContinuationPrepared = hostSelectingCharacter = false;')
Order (Body RefreshRecoverySaveSlot) @('ReleaseRecoveryProtection();','checkpointHandoff.ResetSlotCheckpoints();','hostCheckpointBarrier = null;',
    'checkpointHandoff.RetireNativeRestores();','checkpointNativeRestores.Clear();','ResetClientHostContinuation();',
    'checkpointHandoff.ClearError();','recoveryError = "";','checkpointHandoff.ResetTimers();','recoverySaveSlot = saveSlot;')
Order (Body RetireSessionRecovery) @('checkpointHandoff.RetireSession();','checkpointNativeRestores.Clear();','ResetClientHostContinuation();')
Order (Body ResetClientHostContinuation) @('DiscardClientCheckpoint();','clientHostReceiver = null;', 'clientHostTransfer = Guid.Empty;', 'ForgetClientCompletion();')
Order (Body PublishClientRecoveryCompletion) @('if (completion.handshake.hostResume)', 'clientHostResumeRequired = false;',
    'checkpointHandoff.CompleteClientResume(sessionEpoch);', 'clientRecoveryCompletedEpoch = sessionEpoch;')
Order (Body TickHostContinuation) @('HoldHostRestore(restore);','MarkHostPrepared();','finally { checkpointHandoff.LeaveRestore(); }',
    'EnterRestore(completion);','CompleteContinuation();','checkpointNativeRestores.Remove(completion.player);','FinishHostRestore();',
    'finally { checkpointHandoff.LeaveRestore(); }')
Order (Body PrepareHostContinuationForFloorLoad) @('HoldClientRestore(restore);','finally { checkpointHandoff.LeaveRestore(); }')
$source = [IO.File]::ReadAllText($core.Path) + [Environment]::NewLine + @'
namespace UnityEngine { static class Time { public static float unscaledTime; } }
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        sealed class Floor { public int cloneSlot = 4; }
        sealed class HostCheckpoint { public Floor floor = new Floor(); public uint layout; }
        sealed class CheckpointNativeRestore {}
        static uint CheckpointLayoutHash() { return 81u; }
        int checks;
        void Check(bool ok, string label) { if (!ok) throw new System.Exception(label); checks++; }
        bool Empty() {
            return availableHostCheckpoint == null && pendingHostCheckpoint == null && continuingHostCheckpoint == null
                && clientHostCheckpoint == null && activeCheckpointNativeRestore == null && hostCheckpointNativeRestore == null
                && clientCheckpointNativeRestore == null && !hostContinuationPending && !hostContinuationPrepared && !hostSelectingCharacter
                && clientHostResumeCompletedEpoch == 0 && hostCheckpointError == "" && hostCheckpointRetry == 0 && hostCheckpointNoticeUntil == 0;
        }
        int Exercise() {
            var other = new EtgMultiplayerPlugin();
            var c = checkpointHandoff;
            var a = new HostCheckpoint();
            var b = new HostCheckpoint();
            var h = new CheckpointNativeRestore();
            var r = new CheckpointNativeRestore();
            Check(Empty() && other.Empty() && c != other.checkpointHandoff,"defaults");
            c.OfferCheckpoint(a); c.StageCheckpoint(b); c.FinishCapture(); c.CaptureLayout();
            Check(availableHostCheckpoint == a && pendingHostCheckpoint == b && b.layout == 81 && b.floor.cloneSlot == 0,"capture");
            Time.unscaledTime = 10; c.ReportError("fault"); c.SchedulePublishRetry();
            Check(hostCheckpointError == "fault" && hostCheckpointNoticeUntil == 18 && hostCheckpointRetry == 15,"retry");
            c.PublishPending(); c.ReportPublication();
            Check(availableHostCheckpoint == b && pendingHostCheckpoint == null && hostCheckpointError == "" && hostCheckpointNoticeUntil == 14,"publish");
            c.StageCheckpoint(a); c.DiscardPending();
            Check(availableHostCheckpoint == b && pendingHostCheckpoint == null,"cancel");
            c.StageCheckpoint(a); c.EndCheckpoint();
            Check(availableHostCheckpoint == null && pendingHostCheckpoint == null,"end");
            c.StageCheckpoint(b); c.BeginContinuation(a);
            Check(availableHostCheckpoint == a && continuingHostCheckpoint == a && pendingHostCheckpoint == null
                && hostContinuationPending && !hostContinuationPrepared && !hostSelectingCharacter,"begin");
            c.RecordCharacterSelection(true); c.MarkHostPrepared(); c.EnterRestore(h); c.HoldHostRestore(h); c.LeaveRestore();
            Check(activeCheckpointNativeRestore == null && hostCheckpointNativeRestore == h && hostContinuationPrepared,"retain");
            c.EnterRestore(h); c.CompleteContinuation(); c.FinishHostRestore();
            Check(!hostContinuationPending && hostContinuationPrepared && hostCheckpointNativeRestore == null
                && activeCheckpointNativeRestore == h && hostCheckpointNoticeUntil == 15,"finish");
            c.LeaveRestore(); c.AcceptClientCheckpoint(b); c.CompleteClientResume(44);
            Check(clientHostResumeCompletedEpoch == 44 && clientHostCheckpoint == null,"epoch");
            c.AcceptClientCheckpoint(b); c.HoldClientRestore(r); c.HoldHostRestore(h); c.EnterRestore(r);
            c.BeginContinuation(a); c.RecordCharacterSelection(true); c.MarkHostPrepared(); c.StageCheckpoint(b); c.ReportError("error");
            Check(other.Empty() && activeCheckpointNativeRestore == r && clientCheckpointNativeRestore == r,"isolation");
            c.ResetParticipantRun();
            Check(continuingHostCheckpoint == null && !hostContinuationPending && !hostContinuationPrepared && hostSelectingCharacter
                && activeCheckpointNativeRestore == r && hostCheckpointNativeRestore == h && clientCheckpointNativeRestore == r,"participant subset");
            c.BeginContinuation(a); c.RecordCharacterSelection(true); c.MarkHostPrepared(); c.StageCheckpoint(b); c.RetireSession();
            Check(!hostSelectingCharacter && !hostContinuationPrepared && !hostContinuationPending && continuingHostCheckpoint == null
                && activeCheckpointNativeRestore == null && hostCheckpointNativeRestore == null && clientCheckpointNativeRestore == null,"restart");
            Check(availableHostCheckpoint == a && pendingHostCheckpoint == b && clientHostCheckpoint == b && clientHostResumeCompletedEpoch == 44
                && hostCheckpointError == "error" && hostCheckpointRetry == 15 && hostCheckpointNoticeUntil == 18,"restart subset");
            c.BeginContinuation(a); c.RecordCharacterSelection(true); c.MarkHostPrepared(); c.StageCheckpoint(b);
            c.EnterRestore(r); c.HoldClientRestore(r); c.HoldHostRestore(h); c.ResetSlotCheckpoints();
            Check(!hostSelectingCharacter && !hostContinuationPrepared && !hostContinuationPending && continuingHostCheckpoint == null
                && availableHostCheckpoint == null && pendingHostCheckpoint == null && activeCheckpointNativeRestore == r
                && hostCheckpointNativeRestore == h && clientCheckpointNativeRestore == r,"slot before native");
            c.RetireNativeRestores(); c.DiscardClientCheckpoint();
            Check(clientHostCheckpoint == null && clientHostResumeCompletedEpoch == 44,"client reset order");
            c.ForgetClientCompletion(); c.ClearError(); c.ResetTimers();
            Check(Empty() && other.Empty(),"slot retired");
            return checks;
        }
        public static int Run() { return new EtgMultiplayerPlugin().Exercise(); }
    }
}
'@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W3-05 C#5 src=$($index.Sources.Count) private=14 getters=14 externalWrites=0 refOut=0 mutableExports=0 negatives=$($negative.Count) instances=2 checks=$count"
