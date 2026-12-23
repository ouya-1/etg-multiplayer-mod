#requires -Version 7.0
# #2658: memory only. Project the real owner, views and core; replace the game clock and opaque payloads.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root src)
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$names = 'activeCheckpointNativeRestore|availableHostCheckpoint|clientCheckpointNativeRestore|clientHostCheckpoint|clientHostResumeCompletedEpoch|continuingHostCheckpoint|hostCheckpointError|hostCheckpointNativeRestore|hostCheckpointNoticeUntil|hostCheckpointRetry|hostContinuationPending|hostContinuationPrepared|hostSelectingCharacter|pendingHostCheckpoint'.Split('|')
function Member($id) { Get-TestMember -Index $index -Id $id }
function OwnerTypeId($field) {
    $model = $index.Compilation.GetSemanticModel($field.Node.GetLocation().SourceTree)
    $type = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetTypeInfo(
        $model, $field.Node.Declaration.Type, [Threading.CancellationToken]::None).Type
    if (!$type -or $type.TypeKind -eq 'Error') { throw "Unbound owner: $($field.Id)" }
    [Microsoft.CodeAnalysis.DocumentationCommentId]::CreateDeclarationId($type.OriginalDefinition)
}
$owner = Member "F:$plugin.checkpointHandoff"
$core = Member (OwnerTypeId $owner)
$coreType = $core.Id.Substring(2)
if ($owner.Node.Modifiers.ToString() -cne 'private readonly' -or
    $core.Node.Modifiers.ToString() -cnotmatch '\bsealed\b' -or
    $core.Node.Modifiers.ToString() -cmatch '\bpublic\b') { throw 'Owner' }

$bindings = @(
    foreach ($arg in $owner.Node.Declaration.Variables[0].Initializer.Value.ArgumentList.Arguments) {
        if ($arg.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) {
            (Member "F:$plugin.$($arg.Expression.Identifier.ValueText)").Source
        }
    }
    $owner.Source
    foreach ($name in $names) {
        $field = Member "F:$coreType.$name"
        $view = Member "P:$plugin.$name"
        $get = $view.Node.AccessorList.Accessors[0]
        if ($field.Node.Modifiers.ToString() -cne 'private' -or $view.Node.AccessorList.Accessors.Count -ne 1 -or
            $get.Keyword.Text -cne 'get' -or $get.Body.Statements.Count -ne 1 -or
            $get.Body.Statements[0].Expression.Expression.ToString() -cne $owner.Name) { throw "Storage/view $name" }
        $view.Source
    }
)
$exports = @($core.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] })
$exportTypes = @('string','uint','bool','float') + @($core.Node.TypeParameterList.Parameters | ForEach-Object { $_.Identifier.ValueText })
foreach ($m in $core.Node.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        if ($m.Type.ToString() -cnotin $exportTypes -or
            $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get') {throw "Export $m"}
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
        if ($m.ReturnType.ToString() -cne 'void' -or $m.ParameterList.ToString() -cmatch '\b(ref|out)\b') {throw "Escape $m"}
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax]) {
        if ($m.ParameterList.ToString() -cmatch '\b(ref|out)\b') {throw "Escape $m"}
    } elseif ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
              $m.Modifiers.ToString() -cnotin 'private','private readonly') {throw "Storage $m"}
}
$watched = $names + @($exports | ForEach-Object { $_.Identifier.ValueText })
$pattern = ($watched -join '|') + '|\\[uU]'
function Leaks($tree) {
    if ($tree.ToString() -cnotmatch $pattern) {return}
    foreach ($t in $tree.GetRoot().DescendantTokens()) {
        if ($t.ValueText -cnotin $watched) {continue}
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
    'F(out p.hostCheckpointError);', 'pendingHostCheckpoint.floor.cloneSlot = 0;', 'hostCheckpointNoticeUntil += 1;',
    'p.checkpointHandoff.PendingHostCheckpoint.floor.cloneSlot = 1;', 'F(ref p.checkpointHandoff.HostCheckpointRetry);'
foreach ($mutation in $negative) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class T { void Test() { $mutation } }", $core.Node.GetLocation().SourceTree.Options)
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
Order (Body RefreshRecoverySaveSlot) @('ReleaseRecoveryProtection();','checkpointHandoff.ResetSlotCheckpoints();','checkpointRelease.ReleaseHostBarrier();',
    'checkpointHandoff.RetireNativeRestores();','checkpointNativeRestores.Clear();','ResetClientHostContinuation();',
    'checkpointHandoff.ClearError();','recoveryError = "";','checkpointHandoff.ResetTimers();','recoverySaveSlot = saveSlot;')
Order (Body RetireSessionRecovery) @('checkpointHandoff.RetireSession();','checkpointNativeRestores.Clear();','ResetClientHostContinuation();')
Order (Body ResetClientHostContinuation) @('DiscardClientCheckpoint();','clientHostReceiver = null;', 'clientHostTransfer = Guid.Empty;', 'ForgetClientCompletion();')
Order (Body PublishClientRecoveryCompletion) @('if (completion.handshake.hostResume)', 'coopRecoveryInteraction.ClearHostResumeRequirement();',
    'checkpointHandoff.CompleteClientResume(sessionEpoch);', 'clientRecoveryProgress.PublishCompletion(sessionEpoch);')
Order (Body TickHostContinuation) @('HoldHostRestore(restore);','MarkHostPrepared();','finally { checkpointHandoff.LeaveRestore(); }',
    'EnterRestore(completion);','CompleteContinuation();','checkpointNativeRestores.Remove(completion.player);','FinishHostRestore();',
    'finally { checkpointHandoff.LeaveRestore(); }')
Order (Body PrepareHostContinuationForFloorLoad) @('HoldClientRestore(restore);','finally { checkpointHandoff.LeaveRestore(); }')
function CheckEffect($field, $method, $statement) {
    $type = (OwnerTypeId (Member "F:$plugin.$field")).Substring(2)
    Order (Member "M:$type.$method").Source @($statement)
}
CheckEffect checkpointRelease ReleaseHostBarrier 'hostCheckpointBarrier = null;'
CheckEffect coopRecoveryInteraction ClearHostResumeRequirement 'clientHostResumeRequired = false;'
CheckEffect clientRecoveryProgress 'PublishCompletion(System.UInt32)' 'clientRecoveryCompletedEpoch = sessionEpoch;'

$source = @"
using System;
using UnityEngine;
namespace UnityEngine { static class Time { public static float unscaledTime; } }
namespace EtgMultiplayer {
    $($core.Source)
    public partial class EtgMultiplayerPlugin {
        $($bindings -join [Environment]::NewLine)
"@ + @'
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
            c.OfferCheckpoint(a); c.StageCheckpoint(b); c.FinishCapture();
            Check(b.floor.cloneSlot == 0 && a.floor.cloneSlot == 4 && b.layout == 0,"finish capture only");
            c.CaptureLayout();
            Check(availableHostCheckpoint == a && pendingHostCheckpoint == b && b.layout == 81 && a.layout == 0 && b.floor.cloneSlot == 0,"capture");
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
"PASS T3-P2-W3-05 C#5 src=$($index.Sources.Count) private=$($names.Count) getters=$($exports.Count) externalWrites=0 refOut=0 mutableExports=0 negatives=$($negative.Count) instances=2 checks=$count"
