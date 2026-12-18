#requires -Version 7
# #2654. Inspect all source units, execute the unchanged capture owner with in-memory game/transport stand-ins.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$dir = Join-Path $src 'Gameplay/ItemsAndOther/Goop'
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
$refs = $libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class CaptureAudit
{
    static readonly HashSet<string> Names = new HashSet<string>("appliedGoopOpPrefix,appliedGoopSequence,applyingNetworkGoop,goopAddObservation,goopAddPointsAuthority,goopAddPointsDepth,goopAddPositionDepth,goopBaselineProactiveAt,goopBaselineProactiveOffers,goopBatchSent,goopClientNativeDecayRemoving,goopCutApplied,goopCutCollecting,goopDeferredLiveFrom,goopDeferredPrompt,goopDefinitionOverflow,goopDefinitionResendPending,goopDefinitionTableBytes,goopDefinitionTableNeed,goopDefinitionsDirty,goopExpiredReplayRejects,goopFlushAt,goopForceClearDepth,goopForceClearPublishable,goopFreshBaselineThrottled,goopHostRequestFloorDrops,goopHostRequestStale,goopInvalidDrops,goopLiveDebtPending,goopNextExpectedOpId,goopOpsAreaOutOfRangeLogs,goopPrimitiveBurnRefresh,goopPrimitiveChanged,goopPrimitiveDepth,goopProactiveCutPending,goopPublishingFlood,goopRemoveCellPublishable,goopRepairStalls,goopRestoredBurnId,goopSelfTestFrame,goopSequence,goopSnapshotRequired,goopTransformChanged,goopTransformDepth,goopTransformTiming,goopUnknownDefinitions,hasAppliedGoopSequence,nextGoopOpId".Split(','));
    static readonly string[] Views = { "goopNextExpectedOpId", "applyingNetworkGoop", "nextGoopOpId" };
    public static SyntaxNode Parse(string source)
    {
        return CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }
    public static int Errors(SyntaxNode root, bool owner)
    {
        var core = owner ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "GoopCaptureReplayCore") : null;
        int bad = 0;
        if (owner)
        {
            var fields = core.Members.OfType<FieldDeclarationSyntax>().SelectMany(f => f.Declaration.Variables).ToList();
            if (fields.Count != 48 || !Names.SetEquals(fields.Select(v => v.Identifier.ValueText))) bad++;
            foreach (var m in core.Members)
            {
                var method = m as MethodDeclarationSyntax;
                var property = m as PropertyDeclarationSyntax;
                var type = method != null ? method.ReturnType : property == null ? null : property.Type;
                if (type != null && (type is ArrayTypeSyntax || type is GenericNameSyntax)) bad++;
                if (property != null && property.AccessorList.Accessors.Any(a => !a.IsKind(SyntaxKind.GetAccessorDeclaration))) bad++;
            }
        }
        foreach (var n in root.DescendantNodes())
        {
            var field = n as FieldDeclarationSyntax;
            if (field != null && field.Declaration.Variables.Any(v => Names.Contains(v.Identifier.ValueText))
                && (field.Parent != core || !field.Modifiers.Any(SyntaxKind.PrivateKeyword) || field.Modifiers.Any(SyntaxKind.StaticKeyword))) bad++;
            var prop = n as PropertyDeclarationSyntax;
            if (prop != null && Names.Contains(prop.Identifier.ValueText)
                && (!Views.Contains(prop.Identifier.ValueText) || prop.AccessorList == null ||
                    prop.AccessorList.Accessors.Count != 1 || !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))) bad++;
            var id = n as IdentifierNameSyntax;
            if (id == null || !Names.Contains(id.Identifier.ValueText)) continue;
            bool inside = owner && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == core;
            SyntaxNode x = id;
            while (x.Parent is MemberAccessExpressionSyntax || x.Parent is ParenthesizedExpressionSyntax
                || (x.Parent is ElementAccessExpressionSyntax && ((ElementAccessExpressionSyntax)x.Parent).Expression == x)) x = x.Parent;
            var arg = x.Parent as ArgumentSyntax;
            var assignment = x.Parent as AssignmentExpressionSyntax;
            if (arg != null && arg.RefKindKeyword.RawKind != 0) { bad++; continue; }
            if (inside)
            {
                if (id.Identifier.ValueText == "goopDefinitionTableBytes" && id.Ancestors().OfType<ReturnStatementSyntax>().Any()) bad++;
                continue;
            }
            if (!Views.Contains(id.Identifier.ValueText) || (assignment != null && assignment.Left == x)
                || x.Parent is PostfixUnaryExpressionSyntax || x.Parent.IsKind(SyntaxKind.PreIncrementExpression)
                || x.Parent.IsKind(SyntaxKind.PreDecrementExpression)) bad++;
        }
        return bad;
    }
}
'@
$bad = [CaptureAudit]::Parse('class Bad { void M(){ s.nextGoopOpId++; s.goopNextExpectedOpId=1; M(ref s.applyingNetworkGoop, out s.goopAddObservation.before); s.goopDefinitionTableBytes[0]=2; } }')
if ($bad.ContainsDiagnostics -or [CaptureAudit]::Errors($bad,$false) -ne 5) { throw 'Negative controls failed' }
$files = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' -Recurse -File -Force)
foreach ($f in $files) {
    $unit = [IO.File]::ReadAllText($f.FullName)
    $root = [CaptureAudit]::Parse($unit)
    $owner = $f.FullName -eq (Join-Path $dir 'EtgMultiplayerGoopCaptureReplayCore.cs')
    if ([CaptureAudit]::Errors($root,$owner)) { throw "Ownership: $f" }
    if ($f.DirectoryName -ne $dir) { continue }
    if ($f.Name -like 'EtgMultiplayerGoop*.cs' -and $root.ContainsDiagnostics) { throw "C#5 syntax: $f" }
    if ($owner) { $core = $unit }
    if ($f.BaseName -eq 'EtgMultiplayerGoopState') {
        $views = $root.Members[0].Members[0].Members.Where({$_.Identifier.ValueText -in 'goopNextExpectedOpId','nextGoopOpId','applyingNetworkGoop' -or $_.ToString().StartsWith('internal readonly GoopCaptureReplayCore Capture')})
    }
    if ($f.BaseName -eq 'EtgMultiplayerGoop') {
        $methods = $root.Members[0].Members[0].Members
        $floor = $methods.Where({$_.Identifier.ValueText -eq 'ClearGoopState'})[0].Body.ToString()
        $wire = $methods.Where({$_.Identifier.ValueText -eq 'ResetGoopWireSession'})[0].Body.ToString()
    }
}
function CheckOrder($body,$steps) {
    $pos = -1
    foreach ($step in $steps) {
        $i = $body.IndexOf($step,[StringComparison]::Ordinal)
        if ($i -le $pos) { throw "Wrong reset order: $step" }
        $pos = $i
    }
}
CheckOrder $floor @('ResetGoopFloods();','ClearGoopCaptureScopes();','Capture.ResetLiveBatch();','Capture.ResetFloorReplay();','Capture.ResetOfferClock();','Capture.ClearDeferredLive();')
CheckOrder $wire @('Capture.ResetOpIds();','appliedGoopOpIds.Clear();','appliedGoopOpOrder.Clear();','Capture.ResetWireSequences();','Capture.ForgetLiveSequence();')
if ($floor.Contains('ResetOpIds') -or $views.Count -ne 4) { throw 'Session lifetime or compatibility facades' }
$apply = [CaptureAudit]::Parse([IO.File]::ReadAllText((Join-Path $dir 'EtgMultiplayerGoopReplayApply.cs')))
$bridgeNames = 'CanCaptureGoopCell','ShouldObserveGoopPosition','TryReadGoopCaptureRefresh','SetGoopCaptureCellOwner','ObserveGoopCaptureFlood','BuildGoopCaptureDefinitions','NoteGoopCaptureDefinitionsBuilt','BroadcastGoopCaptureDefinitions','SendGoopCaptureDefinitions'
$bridges = $apply.Members[0].Members[0].Members.Where({$_.Identifier.ValueText -cin $bridgeNames})
if ($bridges.Count -ne $bridgeNames.Count) { throw 'Incomplete capture bridge projection' }
$code = @"
using System.Collections;
$core
namespace EtgMultiplayer {
internal sealed class EtgMultiplayerGoopState {
    $($views -join [Environment]::NewLine)
    internal sealed class CausalityStub { internal bool Creating = false; }
    internal readonly CausalityStub Causality = new CausalityStub();
    internal readonly List<int> goopPrimitiveBurnEvidence = new List<int>();
    internal long goopDefinitionTablesBuilt;
}
internal struct IntVector2 {}
public class DeadlyDeadlyGoopManager {
    public class GoopPositionData { public bool IsOnFire; public float remainingLifespan; }
}
public partial class EtgMultiplayerPlugin {
    internal sealed class GoopOp {}
    $($bridges -join [Environment]::NewLine)
    bool SetFriendlyGoopCell(DeadlyDeadlyGoopManager m, IntVector2 c, bool friendly) { return friendly; }
    System.Collections.IEnumerator GoopObserveHostFlood(DeadlyDeadlyGoopManager manager, System.Collections.IEnumerator native, GoopOp owner)
    { return native; }
    internal struct GoopTransformTiming { public ulong opId; public bool counted; }
    internal struct GoopNativeAddRefresh {}
    internal struct GoopAddObservation {
        public bool entered, active, created, hasBefore, ownershipChanged, replayHandled, replayBlocked;
        public float priorBurnRemaining;
        public DeadlyDeadlyGoopManager.GoopPositionData refreshed;
        public GoopNativeAddRefresh before;
    }
    internal sealed class Peer { public int handle = 1; }
    readonly EtgMultiplayerGoopState goopState = new EtgMultiplayerGoopState();
    static bool GoopCellCaptureGate(EtgMultiplayerPlugin p) { return true; }
    static bool GoopCellAuthorityHost(EtgMultiplayerPlugin p) { return true; }
    static bool GoopReadAddRefresh(DeadlyDeadlyGoopManager.GoopPositionData c, out GoopNativeAddRefresh value)
    { value = default(GoopNativeAddRefresh); return true; }
    byte[] BuildGoopDefinitionTable() { return new byte[] {7}; }
    void BroadcastWorldPacket(byte[] bytes) { Check(bytes[0]==7, "broadcast"); }
    void SendWorldPacket(byte[] bytes, int h) { Check(bytes[0]==7 && h==1, "send"); }
    static void Check(bool result, string name) { if (!result) throw new Exception(name); }
    public static void TestCapture() {
        var p = new EtgMultiplayerPlugin();
        var s = p.goopState;
        var c = s.Capture;
        var b = new EtgMultiplayerGoopState();
        Check(s.nextGoopOpId==1 && s.goopNextExpectedOpId==1 && !s.applyingNetworkGoop && c.FlushAt==-1f
            && c.BaselineProactiveAt==-1000f && c.Sequence==0 && c.AppliedGoopOpPrefix==0 && c.CutApplied==0,"defaults");
        c.EnterPrimitive(s); c.NotePrimitiveChange(); c.EnterPrimitive(s); c.ExitPrimitive();
        c.EnterTransform(); c.NoteTransformChange(); c.EnterAddPoints(p); c.EnterPosition(p);
        c.PublishCellRemoval(); c.EnterForceClear(p); c.PublishForceClear();
        Check(c.PrimitiveDepth==1 && c.PrimitiveChanged && c.TransformChanged && c.AddPointsAuthority && c.ForceClearPublishable,"capture");
        bool outer = s.applyingNetworkGoop;
        c.EnterReplay(); c.ObserveCreation(); c.BeginTransformReplay(new GoopTransformTiming {opId=42});
        bool inner = s.applyingNetworkGoop;
        var add = c.AddObservation; var timing = c.TransformTiming;
        try { c.EnterReplay(); c.BeginCreationReplay(); c.BeginTransformReplay(default(GoopTransformTiming)); }
        finally { c.RestoreReplay(add,timing,inner); }
        Check(s.applyingNetworkGoop && c.AddObservation.created && c.TransformTiming.opId==42,"nested replay");
        c.ExitReplay(outer);
        Check(!s.applyingNetworkGoop,"outer replay");
        c.AdvanceSequence(); c.OfferBaseline(9f); c.ScheduleFlush(5f);
        Check(c.AdmitLiveSequence(uint.MaxValue) && c.AdmitLiveSequence(0) && !c.AdmitLiveSequence(0) && !c.AdmitLiveSequence(0x80000000u),"serial");
        Check(c.AllocateOpId()==1 && c.AllocateOpId()==2,"allocate");
        c.ObserveReceived(5); c.ObserveReceived(2); c.ObserveApplied(3);
        var ids = new HashSet<ulong> {3}; c.FoldAppliedPrefix(ids);
        Check(c.CutApplied==3 && c.AppliedGoopOpPrefix==0 && c.NextExpectedOpId==6,"gap");
        ids.Add(1); ids.Add(2); c.FoldAppliedPrefix(ids);
        Check(c.AppliedGoopOpPrefix==3 && ids.Count==0,"contiguous fold");
        c.InstallBaselineCut(11);
        Check(c.AppliedGoopOpPrefix==11 && c.CutApplied==11 && c.NextExpectedOpId==12,"install");
        c.BroadcastDefinitions(p); c.SendDefinitions(p,new Peer());
        Check(s.goopDefinitionTablesBuilt==1,"cache reuse");
        c.InvalidateDefinitions(); c.BroadcastDefinitions(p);
        Check(s.goopDefinitionTablesBuilt==2,"cache rebuild");
        Check(b.nextGoopOpId==1 && b.goopNextExpectedOpId==1 && b.Capture.PrimitiveDepth==0 && b.Capture.CutApplied==0
            && b.Capture.BaselineProactiveAt==-1000f && b.Capture.FlushAt==-1f,"isolation");
        c.ResetCaptureScopes(s);
        Check(c.PrimitiveDepth==0 && c.TransformDepth==0 && c.AddPointsDepth==0 && c.AddPositionDepth==0 && c.ForceClearDepth==0
            && !c.PrimitiveChanged && !c.TransformChanged && !c.AddPointsAuthority && !c.RemoveCellPublishable && !c.ForceClearPublishable
            && !c.AddObservation.active && s.nextGoopOpId==3 && c.Sequence==1,"scope reset before ids");
        c.ResetLiveBatch(); c.ResetFloorReplay(); c.ResetOfferClock();
        Check(c.FlushAt==-1f && c.BaselineProactiveAt==-1000f && c.NextExpectedOpId==12 && c.NextGoopOpId==3 &&
            c.Sequence==1 && c.CutApplied==11 && c.AppliedGoopOpPrefix==11 && c.AdmitLiveSequence(0),"floor retains identity");
        c.ResetOpIds(); c.ResetWireSequences(); c.ForgetLiveSequence();
        Check(s.goopNextExpectedOpId==1 && s.nextGoopOpId==1 && c.Sequence==0 && c.CutApplied==0
            && c.AppliedGoopOpPrefix==0 && c.AdmitLiveSequence(0),"wire session");
    }
}
}
"@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $code
[EtgMultiplayer.EtgMultiplayerPlugin]::TestCapture()
"PASS #2654 C#5 files=$($files.Count) private=48 externalWrites=0 refOut=0 collectionEscapes=0 negatives=5 views=3 isolation/defaults/resets/nestedReplay/prefix/cut/serial/cache"

