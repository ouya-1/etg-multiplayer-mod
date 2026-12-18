# T3-P2-W1-10: Roslyn source audit and C#5 in-memory projection. No game files.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot -Parent) src
$roslyn = @([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location,
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location,
            (Join-Path $PSHOME 'System.Collections.Immutable.dll'),
            (Join-Path $PSHOME 'ref/System.Collections.dll'),
            (Join-Path $PSHOME 'ref/System.Linq.dll'))
# pwsh 7.6 ships Roslyn targeting .NET 9 on a .NET 10 host; only the audit references Roslyn.
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies $roslyn -TypeDefinition @'
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ShrineAudit2639
{
    static readonly HashSet<string> names = new HashSet<string> {
        "beholsterRecipeSendAt", "beholsterVisualsDirty", "capturedShrineCell", "capturedShrineOutcome",
        "shrineEffectsRun", "shrineScanAgainAt", "shrineDeliveryBudget", "shrineRelaysSent", "shrineSpentRepeatCursor"
    };

    // No legacy readers: reject every identifier outside the unique owner, including ++, ref/out, and field aliases.
    static void Audit(SyntaxNode root, ClassDeclarationSyntax owner)
    {
        foreach (SyntaxToken t in root.DescendantTokens())
        {
            if (!t.IsKind(SyntaxKind.IdentifierToken) || !names.Contains(t.ValueText)) continue;
            if (owner == null || t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault() != owner)
                throw new InvalidOperationException("external: " + t + " at " + t.GetLocation().GetLineSpan());
            if (t.Parent.AncestorsAndSelf().OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0))
                throw new InvalidOperationException("escaped: " + t);
        }
    }

    static void Order(string body, params string[] steps)
    {
        int cursor = 0;
        foreach (string step in steps)
        {
            int index = body.IndexOf(step, cursor, StringComparison.Ordinal);
            if (index < 0) throw new Exception("Missing or reordered: " + step);
            cursor = index + step.Length;
        }
    }

    public static string Project(string[] paths)
    {
        string projected = "";
        int managers = 0;
        foreach (string path in paths)
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path);
            var root = tree.GetRoot();
            string file = Path.GetFileName(path);
            bool main = file == "EtgMultiplayerShrines.cs";
            bool txn = file == "EtgMultiplayerShrineTransactions.cs";
            var owner = main ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
                .Single(c => c.Identifier.ValueText == "ShrineDispatchManager") : null;
            Audit(root, owner);
            if (file == "EtgMultiplayerShrineRules.cs")
                projected += root.DescendantNodes().OfType<EnumDeclarationSyntax>()
                    .Single(e => e.Identifier.ValueText == "ShrineOutcome") + "\n";
            if (!main && !txn && file != "EtgMultiplayerShrineChestResults.cs") continue;
            if (root.ContainsDiagnostics && tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
                throw new Exception("Parse error: " + path);
            if (main)
            {
                managers++;
                var fields = owner.Members.OfType<FieldDeclarationSyntax>().ToArray();
                if (fields.Any(f => !f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword))
                    || !names.SetEquals(fields.SelectMany(f => f.Declaration.Variables).Select(v => v.Identifier.ValueText)))
                    throw new Exception("Not exactly the nine private instance fields");
                var values = new[] { "void", "int", "long", "bool", "IntVector2", "ShrineOutcome" };
                if (owner.Members.OfType<PropertyDeclarationSyntax>().Any(p => !values.Contains(p.Type.ToString())
                        || p.AccessorList.Accessors.Any(a => !a.IsKind(SyntaxKind.GetAccessorDeclaration)))
                    || owner.Members.OfType<MethodDeclarationSyntax>().Any(m => !values.Contains(m.ReturnType.ToString()))
                    || owner.Members.OfType<IndexerDeclarationSyntax>().Any())
                    throw new Exception("Mutable property, indexer or escaping return type");
                Order(owner.ToString(), "void ResetCapture()", "capturedShrineOutcome = ShrineOutcome.None;", "capturedShrineCell = IntVector2.Zero;");
                projected += owner + "\n";
            }
            foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
                if (f.Declaration.Variables.Any(v => new[] { "ShrineDeliverySendsPerTick", "ShrineDeliveryScanBudget",
                    "ShrineScanMissSeconds", "ShrineRequestRetryInterval", "ShrineStateRepeatSeconds", "shrineDispatch" }.Contains(v.Identifier.ValueText)))
                    projected += f + "\n";
            foreach (var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                string body = m.ToString();
                switch (m.Identifier.ValueText)
                {
                    case "BeginShrineNative":
                        if (!txn) { Order(body, "Coordinator.BeginShrineNative(new ShrineTransactionPort(this),"); break; }
                        Order(body, "port.replayingShrine = allowEntry;", "port.shrineDispatch.ResetCapture();", "port.capturingShrineOutcome = capture;"); break;
                    case "FinishShrineNative":
                        if (!txn) { Order(body, "Coordinator.FinishShrineNative(new ShrineTransactionPort(this), invocation, error);"); break; }
                        Order(body, "port.shrineDispatch.Outcome;", "port.shrineDispatch.Cell;", "port.capturingShrineOutcome = false;", "finally", "EndShrineNative(port, invocation);"); break;
                    case "EndShrineNative":
                        if (!txn) { Order(body, "Coordinator.EndShrineNative(new ShrineTransactionPort(this), invocation);"); break; }
                        Order(body, "shrineNativeInvocation = null;", "port.replayingShrine = false;", "port.capturingShrineOutcome = false;", "port.shrineDispatch.ResetCapture();");
                        projected += "void EndShrineNative(ShrineNativeInvocation invocation)" + m.Body.ToString().Replace("port.", "") + "\n"; break;
                    case "ClearShrineIndex":
                        if (main && ((StructDeclarationSyntax)m.Parent).Identifier.ValueText == "ShrineTransactionPort")
                            Order(body, "owner.shrineIndex.Clear();");
                        break;
                    case "RetireShrineWork":
                        if (!txn) { Order(body, "Coordinator.RetireShrineWork(new ShrineTransactionPort(this), newRun, clearLedger);"); break; }
                        Order(body, "port.ClearShrineIndex();", "port.shrineDispatch.ResetScan();", "if (newRun || clearLedger)",
                            "port.shrineDispatch.ResetRecipe();", "port.shrineDispatch.ResetSpentRotation();", "port.shrineTransactionsTail.shrineDeliveryCursor = 0;"); break;
                    case "FlushShrineDeliveries":
                        if (!txn) { Order(body, "Coordinator.FlushShrineDeliveries(new ShrineTransactionPort(this));"); break; }
                        if (((ClassDeclarationSyntax)m.Parent).Identifier.ValueText != "ShrineTransactionCoordinator"
                            || m.ParameterList.Parameters.Single().ToString() != "Port port")
                            throw new Exception("Unexpected delivery coordinator surface");
                        // Bind the real flush to this fixture's existing host doubles.
                        projected += "void FlushShrineDeliveries()" + m.Body.ToString()
                            .Replace("ShrineDeliveryCurrent(port, ", "ShrineDeliveryCurrent(")
                            .Replace("ShrineDeliveryTargetCurrent(port, ", "ShrineDeliveryTargetCurrent(")
                            .Replace("port.", "").Replace("Port.", "") + "\n"; break;
                    case "RefreshShrineChestDeliveries":
                        Order(body, "shrineDispatch.HasDeliveryBudget", "shrineDispatch.TrySpendDelivery()", "TrySendWorldPacketToPeer(delivery.outcome", "shrineDispatch.RecordRelay()");
                        if (body.Contains("RecordEffect(") || body.Contains("InvokeReservedShrineNative(")) throw new Exception("Chest reroll");
                        break;
                }
            }
        }
        if (managers != 1) throw new Exception("Missing owner");
        foreach (string bad in new[] { "p.shrineEffectsRun++;", "F(ref p.capturedShrineCell);", "F(out p.shrineDeliveryBudget);" })
        {
            var root = CSharpSyntaxTree.ParseText("class Bad { void Go() { " + bad + " } }").GetRoot();
            try { Audit(root, null); }
            catch (InvalidOperationException) { continue; }
            throw new Exception("Unexpected negative pass: " + bad);
        }
        return projected;
    }
}
'@
$files = [IO.Directory]::GetFiles($src, '*.cs', [IO.SearchOption]::AllDirectories)
$projection = [ShrineAudit2639]::Project($files)
$fixture = @'
using System;
using System.Collections.Generic;
public class ShrineFixture2639
{
    internal struct IntVector2 { public int x, y; public static IntVector2 Zero { get { return new IntVector2(); } } }
    // PROJECT
    sealed class ShrineNativeInvocation {}
    ShrineNativeInvocation shrineNativeInvocation;
    bool replayingShrine, capturingShrineOutcome;

    sealed class Tail { public bool shrineDeliveryActive; public int shrineDeliveryCursor; }
    readonly Tail shrineTransactionsTail = new Tail();
    sealed class Peer { public bool recoveryRequired = false, transportRecoveryPending = false; }
    sealed class ShrineDeliveryTarget
    {
        public Peer peer = new Peer();
        public int handle = 1;
        public bool stateSent, retired;
        public float lastAttempt, due;
    }
    sealed class ShrineDelivery
    {
        public int cursor;
        public byte[] state = new byte[] { 1 }, outcome = new byte[] { 2 };
        public List<ShrineDeliveryTarget> targets = new List<ShrineDeliveryTarget> { new ShrineDeliveryTarget() };
    }
    enum SendResult { Failed, Sent }
    readonly List<ShrineDelivery> shrineDeliveryOrder = new List<ShrineDelivery> { new ShrineDelivery() };
    bool IsClient = false, hosting = true, TransportReady = true, shrineTickActive = true, shrineHostTickActive = false;
    long shrineStateBroadcasts;
    static class Time { public static float unscaledTime; }
    static bool ShrineDeliveryCurrent(ShrineDelivery d) { return true; }
    static bool ShrineDeliveryTargetCurrent(ShrineDeliveryTarget t) { return true; }
    static void LogBoth(string s) {}
    bool fail;
    readonly List<byte[]> packets = new List<byte[]>();
    SendResult TrySendWorldPacketToPeer(byte[] packet, int handle)
    {
        if (fail) throw new Exception("synthetic failure");
        packets.Add(packet);
        return SendResult.Sent;
    }
    int checks;
    void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    public int Run()
    {
        var a = shrineDispatch;
        var b = new ShrineFixture2639().shrineDispatch;
        Check(a.Outcome == ShrineOutcome.None && a.Cell.x == 0 && a.Cell.y == 0 && !a.TakeVisualRefresh(), "defaults");
        Check(!a.HasDeliveryBudget && !a.TrySpendDelivery() && a.EffectsRun == 0 && a.RelaysSent == 0, "initial budget and totals");
        Check(!a.TryCapture(ShrineOutcome.RewardChest, new IntVector2 { x = -32769 }), "invalid cell");
        Check(a.TryCapture(ShrineOutcome.RngChest, new IntVector2 { x = -32768, y = 32767 }), "capture");
        Check(!a.TryCapture(ShrineOutcome.RewardChest, IntVector2.Zero) && a.Cell.y == 32767, "single capture");
        Check(b.Outcome == ShrineOutcome.None && b.Cell.x == 0, "isolated captures");
        shrineNativeInvocation = new ShrineNativeInvocation();
        capturingShrineOutcome = replayingShrine = true;
        EndShrineNative(new ShrineNativeInvocation());
        Check(capturingShrineOutcome && replayingShrine && a.Outcome == ShrineOutcome.RngChest, "stale end");
        var savedCell = a.Cell; var savedOutcome = a.Outcome;
        EndShrineNative(shrineNativeInvocation);
        Check(shrineNativeInvocation == null && !capturingShrineOutcome && !replayingShrine, "release invocation");
        Check(a.Outcome == ShrineOutcome.None && a.Cell.x == 0 && a.Cell.y == 0 && savedCell.x == -32768 && savedOutcome == ShrineOutcome.RngChest, "capture reset");
        Check(a.TryCapture(ShrineOutcome.RoomClearChest, IntVector2.Zero), "next invocation");
        a.ResetCapture();
        a.InvalidateVisuals(); a.InvalidateVisuals();
        Check(!b.TakeVisualRefresh() && a.TakeVisualRefresh() && !a.TakeVisualRefresh(), "visual coalescing");
        Check(a.TryBeginScan(0) && !a.TryBeginScan(1.99f) && a.TryBeginScan(2), "scan");
        Check(a.TryBeginRecipe(0) && !a.TryBeginRecipe(2.99f) && a.TryBeginRecipe(3), "recipe");
        Check(b.TryBeginScan(0) && b.TryBeginRecipe(0), "isolated clocks");
        Check(a.NextSpentIndex(3) == 0 && a.NextSpentIndex(3) == 1 && a.NextSpentIndex(2) == 0 && b.NextSpentIndex(2) == 0, "rotation");
        a.ResetScan();
        Check(a.TryBeginScan(0) && !a.TryBeginRecipe(0) && a.NextSpentIndex(3) == 1, "admission reset");
        a.ResetRecipe(); a.ResetSpentRotation();
        Check(a.TryBeginRecipe(0) && a.NextSpentIndex(3) == 0, "floor reset");

        a.RecordEffect();
        a.BeginTick();
        Check(a.BeginFlush(true) == 4 && a.TrySpendDelivery() && a.TrySpendDelivery(), "decision + chest");
        Time.unscaledTime = 1;
        FlushShrineDeliveries();
        Check(packets.Count == 2 && !a.TrySpendDelivery() && shrineStateBroadcasts == 1 && a.RelaysSent == 1, "shared budget");
        Time.unscaledTime = 4;
        FlushShrineDeliveries();
        Check(packets.Count == 2, "no overdraw");
        a.BeginTick();
        FlushShrineDeliveries();
        Check(packets.Count == 4 && packets[0] == packets[2] && packets[1] == packets[3] && packets[1] == shrineDeliveryOrder[0].outcome, "same outcome resend");
        Check(a.EffectsRun == 1 && a.RelaysSent == 2 && a.BeginFlush(true) == 2, "no reroll");
        Check(b.EffectsRun == 0 && b.RelaysSent == 0 && !b.HasDeliveryBudget, "isolated counters and budget");
        Time.unscaledTime = 7;
        fail = true;
        FlushShrineDeliveries();
        Check(a.BeginFlush(true) == 1 && !shrineTransactionsTail.shrineDeliveryActive && a.RelaysSent == 2, "failed attempt charged");
        Time.unscaledTime = 8;
        fail = shrineTickActive = false;
        FlushShrineDeliveries();
        Check(a.BeginFlush(true) == 1 && a.RelaysSent == 3 && a.EffectsRun == 1, "standalone flush");
        return checks;
    }
}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition ($fixture.Replace('// PROJECT', $projection))
$count = [ShrineFixture2639]::new().Run()
Write-Output "PASS T3-P2-W1-10 src=$($files.Count) private=9 externalWrites=0 ref/out=0 mutableEscapes=0 negatives=3/3 C#5 checks=$count capture/reset/shared-budget/retry/isolation"
