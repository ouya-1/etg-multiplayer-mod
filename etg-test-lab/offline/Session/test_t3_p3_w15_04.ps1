#requires -Version 7.0
# #3003. Index the actual callers, then compile only the production core, owner and getters
# with opaque private payloads and a fake unscaled clock. No files emitted or game I/O.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root src)
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$names = 'activeCheckpointNativeRestore availableHostCheckpoint clientCheckpointNativeRestore clientHostCheckpoint clientHostResumeCompletedEpoch continuingHostCheckpoint hostCheckpointError hostCheckpointNativeRestore hostCheckpointNoticeUntil hostCheckpointRetry hostContinuationPending hostContinuationPrepared hostSelectingCharacter pendingHostCheckpoint'.Split(' ')
function Member($id) { Get-TestMember -Index $index -Id $id }
$core = Member 'T:EtgMultiplayer.HostCheckpointHandoffCore`2'
$holder = Member "F:$plugin.checkpointHandoff"
if ($core.Node.Parent.Name.ToString() -cne 'EtgMultiplayer' -or $core.Node.Parent.Members.Count -ne 1 -or
    $core.Node.Modifiers.ToString() -cne 'internal sealed' -or $holder.Node.Modifiers.ToString() -cne 'private readonly' -or
    $holder.Node.Declaration.Type.ToString() -cne 'HostCheckpointHandoffCore<HostCheckpoint, CheckpointNativeRestore>') { throw 'Not the standalone core and private closed owner' }
foreach ($payload in 'HostCheckpoint','CheckpointNativeRestore') {
    if ((Member "T:$plugin.$payload").Node.Modifiers.ToString() -cne 'private sealed') { throw "Payload no longer private: $payload" }
}
$glue = @(
    foreach ($cb in 'finishCheckpointCapture','captureCheckpointLayout') {
        $m = Member "F:$plugin.$cb"
        if ($m.Node.Modifiers.ToString() -cne 'private static readonly' -or
            $m.Node.Declaration.Type.ToString() -cne 'Action<HostCheckpoint>') { throw "Not a cached private callback: $cb" }
        $m.Source
    }
    $holder.Source
    foreach ($name in $names) {
        $view = Member "P:$plugin.$name"
        if ($view.Node.Modifiers.ToString() -cne 'private' -or
            $view.Node.AccessorList.Accessors.Count -ne 1 -or $view.Node.AccessorList.Accessors[0].Keyword.Text -cne 'get') { throw "Mutable/misplaced facade: $name" }
        $view.Source
    }
)
foreach ($m in $core.Node.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        if ($m.Modifiers.ToString() -cnotin 'private','private readonly') { throw "Storage escaped: $m" }
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        if ($m.Type.ToString() -cnotin 'TCheckpoint','TRestore','string','uint','bool','float' -or
            $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get') { throw "Mutable export: $m" }
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
        if ($m.ReturnType.ToString() -cne 'void' -or $m.ParameterList.ToString() -cmatch '\b(ref|out)\b') { throw "Value escape: $m" }
    }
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
Order (Body RefreshRecoverySaveSlot) @('ReleaseRecoveryProtection();','checkpointHandoff.ResetSlotCheckpoints();','checkpointRelease.ReleaseHostBarrier();',
    'checkpointHandoff.RetireNativeRestores();','checkpointNativeRestores.Clear();','ResetClientHostContinuation();',
    'checkpointHandoff.ClearError();','recoveryError = "";','checkpointHandoff.ResetTimers();','recoverySaveSlot = saveSlot;')
Order (Body RetireSessionRecovery) @('checkpointHandoff.RetireSession();','checkpointNativeRestores.Clear();','ResetClientHostContinuation();')
Order (Body ResetParticipantRun) @('ParticipantIdentityFlow.ResetParticipantRun(')
$reset = (Member "M:EtgMultiplayer.ParticipantIdentityFlow.ResetParticipantRun($plugin.ParticipantIdentityPort)").Source
Order $reset @('if (port.IsClient) return;','port.ResetCheckpoint();','port.participants.Clear();')
Order (Member "M:$plugin.ParticipantIdentityPort.ResetCheckpoint").Source @('checkpointHandoff.ResetParticipantRun();')
Order (Body ResetClientHostContinuation) @('DiscardClientCheckpoint();','clientHostReceiver = null;', 'clientHostTransfer = Guid.Empty;', 'ForgetClientCompletion();')
Order (Body PublishClientRecoveryCompletion) @('if (completion.handshake.hostResume)', 'coopRecoveryInteraction.ClearHostResumeRequirement();',
    'checkpointHandoff.CompleteClientResume(sessionEpoch);','clientRecoveryProgress.PublishCompletion(sessionEpoch);')
Order (Body TickHostContinuation) @('HoldHostRestore(restore);','MarkHostPrepared();','finally { checkpointHandoff.LeaveRestore(); }',
    'EnterRestore(completion);','CompleteContinuation();','checkpointNativeRestores.Remove(completion.player);','FinishHostRestore();',
    'finally { checkpointHandoff.LeaveRestore(); }')
Order (Body PrepareHostContinuationForFloorLoad) @('HoldClientRestore(restore);','finally { checkpointHandoff.LeaveRestore(); }')
Order (Body TickHostCheckpoints) @('Time.unscaledTime < hostCheckpointRetry','checkpointHandoff.CaptureLayout();',
    'WriteRecoveryFile(path, 1, EncodeHostCheckpoint(pendingHostCheckpoint));','checkpointHandoff.PublishPending();',
    'checkpointHandoff.ReportPublication();','checkpointHandoff.SchedulePublishRetry();','SetHostCheckpointError("Cannot publish')

$fixture = @'
namespace UnityEngine { static class Time { public static float unscaledTime; } }
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        /* PRODUCTION OWNER AND GETTERS */
        sealed class Floor { public int cloneSlot = 4; }
        sealed class HostCheckpoint { public Floor floor = new Floor(); public uint layout; }
        sealed class CheckpointNativeRestore {}
        static uint layoutHash;
        static int layoutCalls;
        static bool failLayout;
        static uint CheckpointLayoutHash() {
            layoutCalls++;
            if (failLayout) throw new InvalidOperationException("layout");
            return layoutHash;
        }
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
            var generic = c.GetType().GetGenericTypeDefinition().GetGenericArguments();
            Check(generic.Length == 2 && Array.TrueForAll(generic, delegate(Type arg) {
                return (arg.GenericParameterAttributes & System.Reflection.GenericParameterAttributes.ReferenceTypeConstraint) != 0;
            }), "both payloads are references");
            Check(typeof(HostCheckpoint).IsNestedPrivate && typeof(CheckpointNativeRestore).IsNestedPrivate, "opaque payloads");
            c.OfferCheckpoint(a); c.StageCheckpoint(b);
            layoutHash = 81; c.FinishCapture();
            Check(b.floor.cloneSlot == 0 && a.floor.cloneSlot == 4 && b.layout == 0 && layoutCalls == 0, "capture only staged floor");
            c.CaptureLayout();
            Check(availableHostCheckpoint == a && pendingHostCheckpoint == b && b.layout == 81 && a.layout == 0 && layoutCalls == 1,"capture");
            failLayout = true;
            bool threw = false;
            try { c.CaptureLayout(); } catch (InvalidOperationException ex) { threw = ex.Message == "layout"; }
            Check(threw && b.layout == 81 && pendingHostCheckpoint == b && availableHostCheckpoint == a, "layout failure preserves stage");
            failLayout = false; layoutHash = 501; c.CaptureLayout();
            Check(b.layout == 501 && a.layout == 0 && layoutCalls == 3, "fresh layout on retry");
            Time.unscaledTime = 10; c.ReportError("fault");
            Time.unscaledTime = 12.5f; c.SchedulePublishRetry();
            Check(hostCheckpointError == "fault" && hostCheckpointNoticeUntil == 18 && hostCheckpointRetry == 17.5f,"retry");
            Time.unscaledTime = 19.25f; c.PublishPending(); c.ReportPublication();
            Check(availableHostCheckpoint == b && pendingHostCheckpoint == null && hostCheckpointError == "" && hostCheckpointNoticeUntil == 23.25f && b.layout == 501,"publish");
            c.StageCheckpoint(a); c.DiscardPending();
            Check(availableHostCheckpoint == b && pendingHostCheckpoint == null,"cancel");
            c.StageCheckpoint(a); c.EndCheckpoint();
            Check(availableHostCheckpoint == null && pendingHostCheckpoint == null,"end");
            c.StageCheckpoint(b); c.BeginContinuation(a);
            Check(availableHostCheckpoint == a && continuingHostCheckpoint == a && pendingHostCheckpoint == null
                && hostContinuationPending && !hostContinuationPrepared && !hostSelectingCharacter,"begin");
            c.RecordCharacterSelection(true); c.MarkHostPrepared(); c.EnterRestore(h); c.HoldHostRestore(h); c.LeaveRestore();
            Check(activeCheckpointNativeRestore == null && hostCheckpointNativeRestore == h && hostContinuationPrepared,"retain");
            Time.unscaledTime = 30.5f; c.EnterRestore(h); c.CompleteContinuation(); c.FinishHostRestore();
            Check(!hostContinuationPending && hostContinuationPrepared && hostCheckpointNativeRestore == null
                && activeCheckpointNativeRestore == h && hostCheckpointNoticeUntil == 35.5f,"finish");
            c.LeaveRestore(); c.AcceptClientCheckpoint(b); c.CompleteClientResume(44);
            Check(clientHostResumeCompletedEpoch == 44 && clientHostCheckpoint == null,"epoch");
            c.AcceptClientCheckpoint(b); c.HoldClientRestore(r); c.HoldHostRestore(h); c.EnterRestore(r);
            Time.unscaledTime = 46;
            c.BeginContinuation(a); c.RecordCharacterSelection(true); c.MarkHostPrepared(); c.StageCheckpoint(b); c.ReportError("error");
            Check(other.Empty() && activeCheckpointNativeRestore == r && clientCheckpointNativeRestore == r,"isolation");
            c.ResetParticipantRun();
            Check(continuingHostCheckpoint == null && !hostContinuationPending && !hostContinuationPrepared && hostSelectingCharacter
                && activeCheckpointNativeRestore == r && hostCheckpointNativeRestore == h && clientCheckpointNativeRestore == r
                && availableHostCheckpoint == a && pendingHostCheckpoint == b && clientHostCheckpoint == b
                && clientHostResumeCompletedEpoch == 44 && hostCheckpointError == "error" && hostCheckpointRetry == 17.5f && hostCheckpointNoticeUntil == 54,"participant subset");
            c.BeginContinuation(a); c.RecordCharacterSelection(true); c.MarkHostPrepared(); c.StageCheckpoint(b); c.RetireSession();
            Check(!hostSelectingCharacter && !hostContinuationPrepared && !hostContinuationPending && continuingHostCheckpoint == null
                && activeCheckpointNativeRestore == null && hostCheckpointNativeRestore == null && clientCheckpointNativeRestore == null,"restart");
            Check(availableHostCheckpoint == a && pendingHostCheckpoint == b && clientHostCheckpoint == b && clientHostResumeCompletedEpoch == 44
                && hostCheckpointError == "error" && hostCheckpointRetry == 17.5f && hostCheckpointNoticeUntil == 54,"restart subset");
            c.BeginContinuation(a); c.RecordCharacterSelection(true); c.MarkHostPrepared(); c.StageCheckpoint(b);
            c.EnterRestore(r); c.HoldClientRestore(r); c.HoldHostRestore(h); c.ResetSlotCheckpoints();
            Check(!hostSelectingCharacter && !hostContinuationPrepared && !hostContinuationPending && continuingHostCheckpoint == null
                && availableHostCheckpoint == null && pendingHostCheckpoint == null && activeCheckpointNativeRestore == r
                && hostCheckpointNativeRestore == h && clientCheckpointNativeRestore == r && clientHostCheckpoint == b && clientHostResumeCompletedEpoch == 44
                && hostCheckpointError == "error" && hostCheckpointRetry == 17.5f && hostCheckpointNoticeUntil == 54,"slot before native");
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
$source = [IO.File]::ReadAllText($core.Path) + [Environment]::NewLine + $fixture.Replace('/* PRODUCTION OWNER AND GETTERS */', ($glue -join [Environment]::NewLine))
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P3-W15-04 C#5 sources=$($index.Sources.Count) facades=$($names.Count) externalWrites=0 negatives=$($negative.Count) callbacks=2 instances=2 runtimeChecks=$count"
