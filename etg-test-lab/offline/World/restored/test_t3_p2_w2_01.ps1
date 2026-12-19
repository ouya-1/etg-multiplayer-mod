#requires -Version 7.0
# #2642: Roslyn ownership audit + in-memory C#5 product projection, no game or sockets.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../../src'))
$dir = Join-Path $src 'Gameplay/ItemsAndOther/Goop'
$owner = Join-Path $dir 'EtgMultiplayerGoopRepairWatermarkCore.cs'
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
$refs = $libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class WatermarkAudit
{
    static readonly string[] Names = "goopRepairResidualPending|goopTransformBaselineCut|goopWatermarkThrough|goopWatermarkAt|goopWatermarkPacket|goopUnresolvedDropped|goopRepairPending|goopBaselineTailPending|goopRepairNextAt|goopRepairNoProgress|goopRepairSnapshotWait|goopRepairLastCut|goopRepairStallAt|goopRepairStallLogged|goopRepairWaitLogged|goopRepairReason|goopDefinitionNeedAt|goopDefinitionShapeSeen|goopRequestedFloor".Split('|');
    public static SyntaxNode Parse(string text)
    {
        return CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }
    public static int Violations(SyntaxNode root, bool local)
    {
        var core = local ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "GoopRepairWatermarkCore") : null;
        int errors = 0;
        if (local)
        {
            var ns = core.Parent as NamespaceDeclarationSyntax;
            if (ns == null || ns.Name.ToString() != "EtgMultiplayer" || !core.Modifiers.Any(SyntaxKind.InternalKeyword)
                || !core.Modifiers.Any(SyntaxKind.SealedKeyword) || core.Modifiers.Any(SyntaxKind.PartialKeyword)
                || root.DescendantNodes().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.ValueText == "EtgMultiplayerPlugin")) errors++;
            var fields = core.Members.OfType<FieldDeclarationSyntax>();
            var vars = fields.Where(f => !f.Modifiers.Any(SyntaxKind.ConstKeyword)).SelectMany(f => f.Declaration.Variables)
                .Select(v => v.Identifier.ValueText).ToArray();
            if (vars.Length != 19 || Names.Except(vars).Any()) errors++;
            var constants = fields.Where(f => f.Modifiers.Any(SyntaxKind.ConstKeyword)).SelectMany(f => f.Declaration.Variables)
                .Select(v => v.Identifier.ValueText).ToArray();
            if (constants.Length != 4 || new[] { "ReplayRequestSeconds", "BaselineRepeatSeconds", "GoopRepairNoProgressLimit",
                "GoopRepairSnapshotWaitCap" }.Except(constants).Any()) errors++;
            if (core.Members.OfType<MethodDeclarationSyntax>().Any(m => m.ReturnType is ArrayTypeSyntax)
                || core.Members.OfType<PropertyDeclarationSyntax>().Any(p => p.Type is ArrayTypeSyntax)) errors++;
        }
        foreach (var node in root.DescendantNodes())
        {
            var field = node as FieldDeclarationSyntax;
            if (field != null && field.Declaration.Variables.Any(v => Names.Contains(v.Identifier.ValueText))
                && (field.Parent != core || !field.Modifiers.Any(SyntaxKind.PrivateKeyword)
                    || field.Modifiers.Any(SyntaxKind.StaticKeyword))) errors++;
            var prop = node as PropertyDeclarationSyntax;
            if (prop != null && Names.Contains(prop.Identifier.ValueText)
                && (prop.Identifier.ValueText != "goopTransformBaselineCut" || prop.AccessorList == null
                    || prop.AccessorList.Accessors.Count != 1 || !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))) errors++;
            var id = node as IdentifierNameSyntax;
            if (id == null || !Names.Contains(id.Identifier.ValueText)) continue;
            bool inside = local && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == core;
            SyntaxNode expr = id;
            var member = id.Parent as MemberAccessExpressionSyntax;
            if (member != null && member.Name == id) expr = member;
            while (expr.Parent is ParenthesizedExpressionSyntax) expr = expr.Parent;
            var arg = expr.Parent as ArgumentSyntax;
            if (arg != null && arg.RefKindKeyword.RawKind != 0) { errors++; continue; }
            if (inside)
            {
                if (id.Identifier.ValueText == "goopWatermarkPacket" && id.Ancestors().OfType<ReturnStatementSyntax>().Any()) errors++;
                continue;
            }
            // Only the immutable cut view may be read outside the owner.
            var assign = expr.Parent as AssignmentExpressionSyntax;
            if (id.Identifier.ValueText != "goopTransformBaselineCut" || (assign != null && assign.Left == expr)
                || expr.Parent is PostfixUnaryExpressionSyntax || expr.Parent.IsKind(SyntaxKind.PreIncrementExpression)
                || expr.Parent.IsKind(SyntaxKind.PreDecrementExpression)) errors++;
        }
        return errors;
    }
}
'@
$bad = [WatermarkAudit]::Parse('class Bad { void X(){ s.goopTransformBaselineCut=2; s.goopRepairNextAt++; F(ref s.goopRepairPending, out s.goopTransformBaselineCut); var leak=s.goopWatermarkPacket; } }')
if ($bad.ContainsDiagnostics -or [WatermarkAudit]::Violations($bad,$false) -ne 5) { throw 'Audit negative controls' }
$files = @(Get-ChildItem -LiteralPath $src -Force -Recurse -File -Filter '*.cs')
$units = @{}
foreach ($file in $files) {
    $root = [WatermarkAudit]::Parse([IO.File]::ReadAllText($file.FullName))
    if ([WatermarkAudit]::Violations($root, $file.FullName -eq $owner)) { throw "Ownership violation: $file" }
    if ($file.DirectoryName -eq $dir -and $file.BaseName -in 'EtgMultiplayerGoop','EtgMultiplayerGoopRecovery','EtgMultiplayerGoopState','EtgMultiplayerGoopRepairWatermarkCore','EtgMultiplayerGoopReplayApply') {
        if ($root.ContainsDiagnostics) { throw "Invalid C#5: $file" }
        $units[$file.BaseName] = $root.Members[0].Members[0]
    }
}
$main = $units.EtgMultiplayerGoop.Members
$state = $units.EtgMultiplayerGoopState.Members
$recovery = $units.EtgMultiplayerGoopRecovery.Members
$clear = $main.Where({ $_.Identifier.ValueText -ceq 'ClearGoopState' })[0].Body
$wireReset = $main.Where({ $_.Identifier.ValueText -ceq 'ResetGoopWireSession' })[0].Body
$pos = -1
foreach ($step in 'ResetGoopFloods();','Repair.ClearTransformCut();','goopCellBurns.Clear();','goopUnresolvedOpIds.Count;',
    'Repair.PreserveResidual();','goopRepairResidualUnresolved =','goopRepairResidualCut = GoopCut();','goopRepairResidualWire =',
    'Repair.ResetWatermark();','goopUnresolvedOpIds.Clear();','goopUnresolvedAsks.Clear();','Repair.ResetFloorRepair();',
    'Capture.ResetRepairStalls();','Repair.ResetStallHistory();','goopState.ResetForFloor();','Capture.ClearDefinitionNeed();',
    'Repair.ResetDefinitions(goopBaselineShapeRejects);','goopDefinitions.Clear();','Repair.ResetFloorRequest();','ClearGoopBaselineFloorState();') {
    $i = $clear.ToString().IndexOf($step,[StringComparison]::Ordinal)
    if ($i -le $pos) { throw "Floor order: $step" }
    $pos = $i
}
if ($wireReset.Statements[-1].ToString() -cne 'goopState.Repair.DiscardResidual();') { throw 'Session reset' }
$floor = $clear.Statements.Where({ $_.ToString() -match '^goopState\.Repair\.' })
$fields = foreach ($node in $state) {
    if ($node.Identifier.ValueText -ceq 'goopTransformBaselineCut' -or $node.ToString().StartsWith('internal readonly GoopRepairWatermarkCore Repair') -or
        $node.ToString().StartsWith('internal readonly GoopCaptureReplayCore Capture') -or
        $node.ToString() -match '^internal (bool|uint|ulong|int|long|float) ' -or
        $node.ToString() -match '^internal readonly (List<ulong>|Dictionary<ulong, byte>) ') { $node.ToString() }
}
$methods = $recovery.Where({ $_.Identifier.ValueText -in 'TickGoopWatermark','HandleGoopWatermark','NoteGoopDefinitionNeed','GoopDefinitionWant',
    'GoopBaselineWantAllowed','RequestGoopBaseline','NoteGoopUnresolved','MinGoopUnresolved','RequestGoopReplay','TickGoopRepair','GoopCut' })
# Keep both actual boundaries: the plugin forwarding shells and the pure service with its production port.
$names = @($methods | ForEach-Object { $_.Identifier.ValueText })
$adapter = $units.EtgMultiplayerGoopReplayApply.Members
$wrappers = @($adapter.Where({ $names -ccontains $_.Identifier.ValueText }))
$portType = $adapter.Where({ $_.Identifier.ValueText -ceq 'GoopRecoveryPort' })[0]
if ($methods.Count -ne 11 -or $wrappers.Count -ne 11 -or !$portType) { throw 'Recovery projection lost its production boundaries' }
$portNeeds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($hit in [regex]::Matches(($methods -join ' '),'\b[Pp]ort\.(\w+)')) { [void]$portNeeds.Add($hit.Groups[1].Value) }
$portMembers = $portType.Members.Where({
    $ids = @($_.Identifier.ValueText) + @($_.Declaration.Variables.Identifier.ValueText)
    @($ids.Where({ $_ -and ($_ -ceq 'p' -or $_ -ceq 'GoopRecoveryPort' -or $portNeeds.Contains($_)) })).Count -gt 0
})
$constants = $main.Where({ $_.ToString() -match '^private const (float|int) Goop(ReplayRequestSeconds|RepairAskPerIdCap|UnresolvedCapacity|BaselineRepeatSeconds|RepairStallLimit) =' })
$publisher = $main.Where({ $_.Identifier.ValueText -cin 'CreateWatermarkPacket','PublishWatermark' })
$send = [WatermarkAudit]::Parse([IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerTransport.cs'))).Members[0].Members.Where({ $_.Identifier.ValueText -ceq 'SendResult' })
$wire = [IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerGoopWire.cs'))
$code = @"
using System.Reflection;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.GoopRecoveryPort;
$wire
$([IO.File]::ReadAllText((Join-Path $dir 'EtgMultiplayerRepairSignatureCore.cs')))
$([IO.File]::ReadAllText((Join-Path $dir 'EtgMultiplayerGoopBaselineRequestCore.cs')))
namespace EtgMultiplayer {
internal static class GoopRecoveryFlow { $($methods -join [Environment]::NewLine) }
$($units.EtgMultiplayerGoopRepairWatermarkCore)
$($send -join " ")
internal sealed partial class EtgMultiplayerGoopState {
    $($fields -join [Environment]::NewLine)
    internal readonly List<int> goopJournal = new List<int>();
}
public partial class EtgMultiplayerPlugin $($units.EtgMultiplayerGoop.BaseList) {
    $($publisher -join [Environment]::NewLine)
    $($constants -join [Environment]::NewLine)
    internal struct GoopRecoveryPort { $($portMembers -join [Environment]::NewLine) }
    $($wrappers -join [Environment]::NewLine)
    void Floor() { $($floor -join [Environment]::NewLine) }
    void ResetWire() { $($wireReset.Statements[-1]) }
"@
$code += @'
    const byte ProtocolRevision = 255;
    const int GoopBaselinePhaseIdle = 0, GoopBaselinePhaseInstalling = 3, GoopBaselinePhaseCommitting = 4;
    readonly EtgMultiplayerGoopState goopState = new EtgMultiplayerGoopState();
    bool sessionStarted = true, IsClient = true;
    int hostFloorCounter = 3, myFloor = 3;
    uint sessionEpoch = 1, clientGoopBaselineId;
    byte clientGoopBaselinePhase;
    long goopBaselineShapeRejects;
    object manualPeer;
    static class Time { internal static float unscaledTime; }
    class GameManager { internal static GameManager Instance; internal bool IsLoadingLevel; }
    void TickGoopBaselineWatchdog() {}
    void LogBoth(string s) {}
    int sent;
    byte[] last, lastInput;
    SendResult result;
    bool BroadcastWorldPacket(byte[] p) { sent++; lastInput = p; last = (byte[])p.Clone(); return true; }
    void SendWorldPacket(byte[] p, object peer) { BroadcastWorldPacket(p); }
    SendResult TrySendWorldPacketToPeer(byte[] p, object peer) { BroadcastWorldPacket(p); return result; }

    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    static void Defaults(GoopRepairWatermarkCore core, long shape, bool residual)
    {
        var fields = typeof(GoopRepairWatermarkCore).GetFields(BindingFlags.NonPublic | BindingFlags.Instance);
        Check(fields.Length == 19, "field count");
        foreach (var field in fields)
        {
            object value = field.FieldType.IsValueType ? Activator.CreateInstance(field.FieldType) : null;
            switch (field.Name)
            {
                case "goopRepairResidualPending": value = residual; break;
                case "goopRepairStallAt": value = -1f; break;
                case "goopRequestedFloor": value = -1; break;
                case "goopDefinitionNeedAt": value = -1000f; break;
                case "goopDefinitionShapeSeen": value = shape; break;
                case "goopRepairReason": value = ""; break;
            }
            Check(object.Equals(value, field.GetValue(core)), field.Name);
        }
    }
    public static int Verify()
    {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        var r = a.goopState.Repair;
        Defaults(r,0,false);
        Time.unscaledTime = 1;
        a.TickGoopWatermark();
        Check(a.sent == 1 && a.last.Length == 14 && a.last[4] == 0x49 && a.last[12] == 1 && GoopWire.ReadUInt32(a.last,8) == 0,"empty host head");
        byte[] firstPacket = a.lastInput;
        Check(BitConverter.ToString(a.last) == BitConverter.ToString(GoopWire.BuildRequest(3,0,1,255)),"exact empty 0x49");
        a.goopState.goopJournal.Add(1);
        for (int i=0; i<10; i++) a.goopState.Capture.AllocateOpId();
        a.TickGoopWatermark();
        Check(a.sent == 1,"cooldown");
        Time.unscaledTime = 2;
        a.TickGoopWatermark();
        Check(a.sent == 2 && GoopWire.ReadUInt32(a.last,8) == 10,"host update");
        Check(object.ReferenceEquals(firstPacket,a.lastInput) &&
            BitConverter.ToString(a.last) == BitConverter.ToString(GoopWire.BuildRequest(3,10,1,255)),"reused exact 0x49");
        a.HandleGoopWatermark(a.last);
        Check(r.Through == 10 && r.TailPending && r.NextAt == 2.25f,"tail grace");
        Time.unscaledTime = 2.125f;
        a.HandleGoopWatermark(GoopWire.BuildRequest(3,12,1,255));
        a.HandleGoopWatermark(GoopWire.BuildRequest(3,11,1,255));
        a.HandleGoopWatermark(GoopWire.BuildRequest(4,99,1,255));
        a.HandleGoopWatermark(GoopWire.BuildRequest(3,99,2,255));
        a.TickGoopRepair();
        Check(a.sent == 2 && r.Through == 12 && r.NextAt == 2.25f,"stale/wrong floor or want/grace");
        Time.unscaledTime = 2.25f;
        a.result = SendResult.WouldBlock;
        a.TickGoopRepair();
        Check(r.Pending && r.NextAt == 2.75f && a.sent == 3,"backpressure");
        Time.unscaledTime = 2.75f;
        a.result = SendResult.BufferConsumed;
        a.TickGoopRepair();
        Check(!r.Pending && r.TailPending && a.sent == 4,"not coverage");
        a.goopState.Capture.ObserveApplied(12);
        a.TickGoopRepair();
        Check(!r.TailPending && a.sent == 4,"local catch-up");
        r.PublishTransformCut(0);
        Check(a.goopState.goopTransformBaselineCut == 0,"zero cut valid");
        r.PublishTransformCut(12);
        r.AwaitBaselineTail();
        Check(r.Through == 0 && r.TailPending,"new baseline window");
        a.HandleGoopWatermark(GoopWire.BuildRequest(3,8,1,255));
        Check(r.TailPending,"pre-cut announcement");
        r.PreserveResidual();
        Check(!r.TakeResidual(true,3,3),"same floor");
        Check(r.TryBeginFloorRequest(3) && !r.TryBeginFloorRequest(3) && !r.TryBeginFloorRequest(0),"once per floor");
        Check(r.NoteDefinitionNeed(false,1) && !r.NoteDefinitionNeed(true,3) && r.NoteDefinitionNeed(true,5.1f),"debounce");
        r.DropUnresolved();
        r.RequestReplay("gap"); r.RequestReplay("later");
        Check(r.Dropped == 1 && r.Reason == "gap","first reason");
        r.BeginSnapshotPoll(4,true); r.ObserveProgress(false,1); r.ObserveStall(4,1);
        Check(r.NoteStall(4) && !r.NoteStall(5) && r.NoteEscalationWait() && !r.NoteEscalationWait(),"log edges");
        Defaults(b.goopState.Repair,0,false);
        a.goopBaselineShapeRejects = 42;
        a.Floor();
        Defaults(r,42,true);
        Check(!r.ObserveShapeRejects(42) && r.TakeResidual(true,4,3) && !r.TakeResidual(true,4,3),"carry once");
        r.PreserveResidual();
        a.ResetWire();
        Defaults(r,42,false);
        a.hostFloorCounter = 4;
        a.goopState.goopJournal.Clear();
        a.TickGoopWatermark();
        Check(!object.ReferenceEquals(firstPacket,a.lastInput) &&
            BitConverter.ToString(a.last) == BitConverter.ToString(GoopWire.BuildRequest(4,0,1,255)),"fresh floor packet, empty journal");
        b.goopState.Capture.RequireSnapshot();
        b.RequestGoopBaseline("snapshot");
        for (int i=0;i<8;i++) { Time.unscaledTime = 10 + i*0.5f; b.TickGoopRepair(); }
        Check(b.sent == 3 && b.last[12] == 2 && b.goopState.Repair.Pending && b.goopState.goopBaselineRequested,"bounded snapshot retry");
        Time.unscaledTime = 14.5f;
        b.TickGoopRepair();
        Check(b.sent == 4,"snapshot retry continues");
        var c = new EtgMultiplayerPlugin();
        c.NoteGoopUnresolved(1,true);
        for (int i=0;i<3;i++) { Time.unscaledTime = 20 + i*0.5f; c.TickGoopRepair(); }
        Check(c.sent == 3 && c.last[12] == 2 && c.goopState.Repair.NextAt == 21,"same-tick escalation");
        var d = new EtgMultiplayerPlugin();
        d.goopState.Repair.ScheduleReplay(21);
        d.goopState.Capture.RequestDeferredPrompt();
        d.TickGoopRepair();
        Check(d.sent == 1 && d.last[12] == 1,"same-frame deferred repair");
        return checks;
    }
}
}
'@
# Include the actual capture commands and state views used by this projection.
$captureOwner = Get-H2GoopUnitMembers (Get-H2UnitIndex $src) GoopCaptureReplayCore -NamespaceTypes
if ($captureOwner.Identifier.ValueText -cne 'GoopCaptureReplayCore') { throw 'Missing standalone capture owner' }
$needed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($hit in [regex]::Matches($code,'\bCapture\s*\.\s*(\w+)')) { [void]$needed.Add($hit.Groups[1].Value) }
$keep=[Collections.Generic.HashSet[int]]::new()
do {
    $before=$keep.Count
    foreach ($node in $captureOwner.Members) {
        $ids=@($node.Identifier.ValueText)+@($node.Declaration.Variables.Identifier.ValueText)
        if (@($ids.Where({$_ -and $needed.Contains($_)})).Count -and $keep.Add($node.SpanStart)) {
            foreach ($tok in $node.DescendantTokens()){[void]$needed.Add($tok.ValueText)}
        }
    }
} while($before -ne $keep.Count)
$capture=$captureOwner.Members.Where({$keep.Contains($_.SpanStart)})
$code += ' namespace EtgMultiplayer { internal sealed class GoopCaptureReplayCore { ' + ($capture -join [Environment]::NewLine) + ' } }'
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
"PASS T3-P2-W2-01 src=$($files.Count) private=19 externalWrites=0 refOut=0 mutableEscapes=0 negatives=5 C#5 checks=$count"
