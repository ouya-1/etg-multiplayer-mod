# T3-P2-W7-09: recursive ownership gate and executable projections of production code.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$refs = @((Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File).FullName)
$refs += [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location
$refs += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
# PowerShell 7.6's Roslyn targets System.Runtime 9; its reference assemblies are 10.
# Allow this host-only unification warning on the auditor, never on the gameplay projection.
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701' -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W709Audit
{
    const string Pump = "Networking/EtgMultiplayerModReceivePump.cs";
    const string Host = "Networking/EtgMultiplayerChallengeRoomTransport.cs";
    const string Goop = "Gameplay/ItemsAndOther/Goop/EtgMultiplayerGoop.cs";
    const string Core = "ReceivePumpBacklogPeakCore";
    const string Owner = "receivePumpBacklogPeakCore";
    const string Back = "pumpLeftoverEpochPeak";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    public static string Members, ResetSlice;
    static int declarations, owners, backingTokens, observations, resets, getters, ports;
    static void Need(bool yes, string why) { if (!yes) throw new InvalidOperationException(why); }
    static T Enclosing<T>(SyntaxNode n) where T : SyntaxNode { return n.AncestorsAndSelf().OfType<T>().FirstOrDefault(); }
    static string Compact(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static MethodDeclarationSyntax Method(SyntaxNode n, string name)
    {
        return n.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    // Count violations in the same walker for real source and injected negative controls.
    static List<string> Audit(SyntaxNode root, string file, bool count)
    {
        var problems = new List<string>();
        foreach (var t in root.DescendantTokens())
        {
            string name = t.ValueText;
            if (name != Back && name != Owner && name != Core) continue;
            var n = t.Parent;
            var cls = Enclosing<ClassDeclarationSyntax>(n);
            bool inCore = file == Pump && cls != null && cls.Identifier.ValueText == Core;
            bool inPlugin = cls != null && cls.Identifier.ValueText == "EtgMultiplayerPlugin";
            bool inFlow = file == Pump && cls != null && cls.Identifier.ValueText == "DatagramReceiveFlow";
            var bridge = Enclosing<PropertyDeclarationSyntax>(n);
            if (file == Host && inPlugin && bridge != null && Compact(bridge) ==
                "privateEtgMultiplayer.DatagramReceiveFlow.ReceivePumpBacklogPeakCorereceivePumpBacklogPeakCore{get{returnreceiveFlow.receivePumpBacklogPeakCore;}}")
            {
                if (count && n == bridge) ports++;
                continue;
            }
            bool ok = false;
            if (name == Back)
            {
                ok = inCore;
                if (ok && count) backingTokens++;
            }
            else if (name == Core)
            {
                if (inCore && n == cls && cls.Parent is ClassDeclarationSyntax
                    && ((ClassDeclarationSyntax)cls.Parent).Identifier.ValueText == "DatagramReceiveFlow")
                {
                    ok = true;
                    if (count) declarations++;
                }
                else
                {
                    var field = Enclosing<FieldDeclarationSyntax>(n);
                    ok = inFlow && field != null && field.Declaration.Variables.Count == 1
                        && field.Declaration.Variables[0].Identifier.ValueText == Owner;
                }
            }
            else if (n is VariableDeclaratorSyntax)
            {
                ok = inFlow && Compact(Enclosing<FieldDeclarationSyntax>(n)) ==
                    "internalreadonlyReceivePumpBacklogPeakCorereceivePumpBacklogPeakCore=newReceivePumpBacklogPeakCore();";
                if (ok && count) owners++;
            }
            else
            {
                var member = n.Parent as MemberAccessExpressionSyntax;
                var m = Enclosing<MethodDeclarationSyntax>(n);
                if ((inPlugin || inFlow) && member != null && member.Expression == n && m != null)
                {
                    var call = member.Parent as InvocationExpressionSyntax;
                    var expr = call == null ? null : call.Parent as ExpressionStatementSyntax;
                    if (inFlow && m.Identifier.ValueText == "FinishReceiveFrame" && expr != null &&
                        Compact(expr) == Owner + ".ObserveLeftover(left);") { ok = true; if (count) observations++; }
                    else if (file == Goop && m.Identifier.ValueText == "ClearGoopState" && expr != null &&
                        Compact(expr) == Owner + ".ResetEpoch();") { ok = true; if (count) resets++; }
                    else if (file == Goop && m.Identifier.ValueText == "DescribeGoopCounters" &&
                        member.Name.Identifier.ValueText == "EpochPeak" && member.Parent.IsKind(SyntaxKind.AddExpression))
                    { ok = true; if (count) getters++; }
                }
            }
            if (!ok) problems.Add(file + ":" + (1 + t.GetLocation().GetLineSpan().StartLinePosition.Line)
                + " unexpected " + name + " (" + n.Kind() + ")");
        }
        // Do not silently ignore an additional owner/access in an inactive conditional branch.
        foreach (var tr in root.DescendantTrivia().Where(x => x.IsKind(SyntaxKind.DisabledTextTrivia)))
        {
            if (SyntaxFactory.ParseTokens(tr.ToString()).Any(t =>
                t.ValueText == Owner || t.ValueText == Back || t.ValueText == Core))
                problems.Add(file + ": inactive branch references tracked state (review with symbols)");
        }
        return problems;
    }
    public static string Run(string src)
    {
        var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        foreach (string path in files)
        {
            string file = Path.GetRelativePath(src, path).Replace('\\', '/');
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), C5, file);
            var root = tree.GetRoot();
            var problems = Audit(root, file, true);
            Need(problems.Count == 0, string.Join("\n", problems));
            if (file != Pump && file != Goop) continue;
            Need(!tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "C#5 syntax: " + file);
            if (file == Pump)
            {
                var core = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Core);
                var owner = root.DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(v => v.Identifier.ValueText == Owner);
                var field = core.Members.OfType<FieldDeclarationSyntax>().Single();
                var getter = core.Members.OfType<PropertyDeclarationSyntax>().Single();
                Need(core.Modifiers.ToString() == "internal sealed" && core.Members.Count == 4 &&
                    Compact(field) == "privateint" + Back + ";" &&
                    Compact(getter) == "internalintEpochPeak{get{return" + Back + ";}}" &&
                    Compact(Method(core,"ObserveLeftover").Body) == "{if(left>" + Back + ")" + Back + "=left;}" &&
                    Compact(Method(core,"ResetEpoch").Body) == "{" + Back + "=0;}",
                    "Core must only own its scalar; no setter, collection/alias escape, or redundant write");
                var finish = Method(root, "FinishReceiveFrame");
                var positive = finish.DescendantNodes().OfType<IfStatementSyntax>().Single(i => Compact(i.Condition) == "left>0");
                Need(Compact(positive.Statement) == "{if(hybrid!=null)p.ProfileKernelPendingBytes(left);pumpFramesWithLeftover++;if(left>pumpLeftoverPeak)pumpLeftoverPeak=left;" +
                    Owner + ".ObserveLeftover(left);goopChunkPumpLeftover+=left;}", "positive branch and effect order");
                var pump = Method(root, "PumpReceive");
                var finishCall = pump.Body.Statements.Last() as ExpressionStatementSyntax;
                var prior = pump.Body.Statements.Skip(pump.Body.Statements.Count - 2).First() as TryStatementSyntax;
                Need(prior != null && prior.Finally != null && Compact(prior.Finally.Block).Contains("received.Release();") &&
                    finishCall != null && Compact(finishCall) == "FinishReceiveFrame(p,pumpStartTicks,socketsForReceive,socketsReadBefore,lanDrainOwner,lanDrained);",
                    "frame accounting must follow the release finally");
                Need(finish.ParameterList.Parameters.First().ToString()=="IPort p","receive port binding");
                // Bind transport and profiler references to the existing offline doubles.
                string projected=finish.ToString().Replace("internal void FinishReceiveFrame(IPort p,", "private void FinishReceiveFrame(")
                    .Replace("p.Transport", "activeTransport").Replace("p.Udp", "udpTransport").Replace("p.Ticks", "profileClock.ElapsedTicks")
                    .Replace("p.ObserveFrame(", "receiveLatencyCore.ObserveFrame(")
                    .Replace("p.ProfileKernelPendingBytes(", "ProfileKernelPendingBytes(").Replace("p.ProfileSeconds(", "ProfileSeconds(")
                    .Replace("p.PerfReceive(", "PerfReceive(");
                Members = core.ToString() + "\n" + Enclosing<FieldDeclarationSyntax>(owner).ToString() + "\n" + projected;
            }
            else
            {
                var clear = Method(root, "ClearGoopState");
                var body = clear.Body.Statements;
                int idx = Enumerable.Range(0, body.Count).Single(i => Compact(body[i]) == Owner + ".ResetEpoch();");
                Need(idx > 0 && idx + 1 < body.Count &&
                    Compact(body[idx-1]) == "goopState.goopEpochStartPumpFrames=pumpFramesWithLeftover;" &&
                    Compact(body[idx+1]) == "goopState.goopBatch.Clear();" &&
                    !clear.DescendantTokens().Any(t => t.ValueText == "pumpLeftoverPeak"), "reset scope/order or global peak changed");
                ResetSlice = string.Join("\n", body.Skip(idx-1).Take(3).Select(x => x.ToString()));
                var desc = Compact(Method(root,"DescribeGoopCounters"));
                Need(desc.Contains("+\":epl\"+" + Owner + ".EpochPeak+\"f\"+(pumpFramesWithLeftover-goopState.goopEpochStartPumpFrames)+\":eplast\""),
                    "epoch diagnostic format");
            }
        }
        Need(declarations == 1 && owners == 1 && backingTokens == 5 && observations == 1 && resets == 1 && getters == 1 && ports == 1,
            "owner/access inventory mismatch");
        string[] bad = { Back + "=42;", "F(ref " + Back + ");", "F(out " + Back + ");",
            Owner + ".EpochPeak++;", "F(ref " + Owner + ");", "var alias=" + Owner + ";", Owner + ".ResetEpoch();" };
        foreach (string stmt in bad)
        {
            var inject = CSharpSyntaxTree.ParseText("partial class EtgMultiplayerPlugin {void Rogue(){"+stmt+"}}", C5).GetRoot();
            Need(Audit(inject,"Other.cs",false).Count == 1, "negative control accepted: " + stmt);
        }
        return "Roslyn src=" + files.Length + " core=1 owner=1 backingTokens=5 observe/reset/read=1/1/1 outsideWrites/ref/out/escape=0/0/0/0 negativeControls=" + bad.Length;
    }
}
'@
Write-Output ([W709Audit]::Run($src))

# Compile the actual nested Core, owner declaration, FinishReceiveFrame body and ordered ClearGoopState
# slice. Only unrelated transport/profiling and the goop batch are fakes, all in memory.
$projection = @'
using System;
public sealed class W709Frame
{
'@ + [Environment]::NewLine + [W709Audit]::Members + @'

    private sealed class SteamSocketsTransport { internal long ReceiveMessagesReceived {get;set;} internal int StagedCount {get;set;} }
    private interface ILanDrainReceive {}
    private sealed class Hybrid : ILanDrainReceive {}
    private sealed class Udp { internal int PendingBytes; }
    private sealed class Clock { internal long ElapsedTicks {get;set;} }
    private sealed class Latency { internal void ObserveFrame(double ms) {} }
    private sealed class Batch { internal Action AtClear; internal void Clear() { if (AtClear != null) AtClear(); } }
    private sealed class Goop { internal long goopEpochStartPumpFrames; internal readonly Batch goopBatch = new Batch(); }
    private readonly Goop goopState = new Goop();
    private readonly Clock profileClock = new Clock();
    private readonly Latency receiveLatencyCore = new Latency();
    private Udp udpTransport = new Udp();
    private object activeTransport;
    private int pumpLeftoverPeak, receiveStaged;
    private long goopChunkPumpLeftover, pumpFramesWithLeftover, receivePhys, receiveStagedFrames;
    private void ProfileKernelPendingBytes(int n) {}
    private double ProfileSeconds(long n) { return 0; }
    private void PerfReceive(double ms) {}
    private void CloseEpoch()
    {
'@ + [Environment]::NewLine + [W709Audit]::ResetSlice + @'

    }
    private void Frame(int left)
    {
        udpTransport.PendingBytes = left;
        FinishReceiveFrame(0,null,0,null,false);
    }
    private static int checks;
    private static void Check(bool value, string msg)
    { if (!value) throw new InvalidOperationException(msg); checks++; }
    private void State(int epoch, int global, long frames, long bytes)
    { Check(receivePumpBacklogPeakCore.EpochPeak == epoch && pumpLeftoverPeak == global &&
            pumpFramesWithLeftover == frames && goopChunkPumpLeftover == bytes,"wrong frame/epoch counters"); }
    public static int Run()
    {
        var a = new W709Frame(); var b = new W709Frame();
        a.State(0,0,0,0); b.State(0,0,0,0);
        Check(!Object.ReferenceEquals(a.receivePumpBacklogPeakCore,b.receivePumpBacklogPeakCore),"shared owner");
        a.Frame(-1); a.Frame(0); a.State(0,0,0,0);
        a.receivePumpBacklogPeakCore.ObserveLeftover(Int32.MinValue);
        a.State(0,0,0,0);
        a.Frame(8); a.State(8,8,1,8);
        a.Frame(8); a.State(8,8,2,16); a.Frame(2); a.State(8,8,3,18);
        a.Frame(13); a.State(13,13,4,31);
        b.Frame(5); b.State(5,5,1,5);
        var hybrid = new Hybrid(); a.activeTransport = hybrid; a.udpTransport.PendingBytes=91;
        a.FinishReceiveFrame(0,null,0,hybrid,true); a.State(13,13,4,31);
        a.goopState.goopBatch.AtClear = delegate {
            Check(a.goopState.goopEpochStartPumpFrames == 4, "frame baseline before batch clear");
            a.State(0,13,4,31);
        };
        a.CloseEpoch(); a.State(0,13,4,31); a.CloseEpoch(); b.State(5,5,1,5);
        a.Frame(3); a.State(3,13,5,34);
        a.Frame(Int32.MaxValue); a.State(Int32.MaxValue,Int32.MaxValue,6,34L+Int32.MaxValue);
        b.CloseEpoch(); b.State(0,5,1,5); a.State(Int32.MaxValue,Int32.MaxValue,6,34L+Int32.MaxValue);
        return checks;
    }
}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $projection
$n = [W709Frame]::Run()
Write-Output "PASS T3-P2-W7-09 C#5 in-memory checks=$n instances=2 epochResetKeepsGlobal=true"
