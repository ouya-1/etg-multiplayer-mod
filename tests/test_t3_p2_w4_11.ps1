#requires -Version 7.0
# T3-P2-W4-11 / #2676. No game assemblies, network or on-disk compiler outputs.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class CoinNamespaceAudit2676
{
    const string Core = "CoinNamespaceInstallCore", Holder = "coinNamespaceInstall";
    static readonly string[] raw = { "coinNamespace", "installingCoinNamespace", "replacingCoinNamespace" };
    static readonly string[] reads = { "Active", "IsReplacing" };
    static readonly string[] ops = { "BeginClientInstall", "NeedsReplacement", "ApplyPreparedClientNamespace",
        "EndCoinStateInstall", "EndClientInstall", "CommitPreparedHostRollover", "ResetIncome" };
    static SyntaxNode Parse(string s) { return CSharpSyntaxTree.ParseText(s, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot(); }
    static string Tok(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool WriteOrRef(ExpressionSyntax e)
    {
        while (e.Parent is ParenthesizedExpressionSyntax) e = (ExpressionSyntax)e.Parent;
        var a = e.Parent as AssignmentExpressionSyntax;
        var arg = e.Parent as ArgumentSyntax;
        return (a != null && a.Left == e) || (arg != null && arg.RefKindKeyword.RawKind != 0)
            || e.Parent.IsKind(SyntaxKind.PreIncrementExpression) || e.Parent.IsKind(SyntaxKind.PostIncrementExpression)
            || e.Parent.IsKind(SyntaxKind.PreDecrementExpression) || e.Parent.IsKind(SyntaxKind.PostDecrementExpression);
    }
    static string Violation(SyntaxNode root, ClassDeclarationSyntax core)
    {
        foreach (var i in root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            string name = i.Identifier.ValueText;
            if (raw.Contains(name))
            {
                if (i.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() != core || core == null) return "raw access " + i;
                var qualified = i.Parent as MemberAccessExpressionSyntax;
                var expression = qualified != null && qualified.Name == i ? (ExpressionSyntax)qualified : i;
                var arg = expression.AncestorsAndSelf().TakeWhile(n => n == expression || n is ParenthesizedExpressionSyntax || n is ArgumentSyntax)
                    .OfType<ArgumentSyntax>().FirstOrDefault();
                if (arg != null && arg.RefKindKeyword.RawKind != 0) return "raw ref/out " + i;
            }
            if (name != Holder) continue;
            ExpressionSyntax holder = i;
            var qualifier = i.Parent as MemberAccessExpressionSyntax;
            if (qualifier != null && qualifier.Name == i) holder = qualifier;
            var member = holder.Parent as MemberAccessExpressionSyntax;
            if (member == null || member.Expression != holder) return "owner escapes or assigned";
            string surface = member.Name.Identifier.ValueText;
            if (reads.Contains(surface)) { if (WriteOrRef(member)) return "write/ref getter " + surface; }
            else if (!ops.Contains(surface) || !(member.Parent is InvocationExpressionSyntax)
                || ((InvocationExpressionSyntax)member.Parent).Expression != member) return "owner method escape " + surface;
        }
        foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
            if (f.Declaration.Variables.Any(v => raw.Contains(v.Identifier.ValueText))
                && (core == null || f.Parent != core)) return "external field copy";
        if (root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Any(p => raw.Contains(p.Identifier.ValueText))) return "external mirror";
        return null;
    }
    static void Require(bool test, string label) { if (!test) throw new Exception(label); }
    static MethodDeclarationSyntax Method(SyntaxNode n, string name)
    { return n.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name); }

    public static string Members, HostSteps;
    public static string Audit(string src)
    {
        var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        var owned = new Dictionary<string, SyntaxNode>();
        int owners = 0, holders = 0;
        foreach (var f in files)
        {
            string file = Path.GetFileName(f);
            var root = Parse(File.ReadAllText(f));
            var c = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(t => t.Identifier.ValueText == Core);
            var bad = Violation(root, c);
            Require(bad == null, f + ": " + bad);
            var holds = root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(x => x.Declaration.Type.ToString() == Core).ToArray();
            holders += holds.Length;
            if (c != null)
            {
                owners++;
                Require(c.Modifiers.Any(SyntaxKind.PrivateKeyword) && c.Modifiers.Any(SyntaxKind.SealedKeyword)
                    && holds.Length == 1 && holds[0].Parent == c.Parent && Tok(holds[0]) == "privatereadonlyCoinNamespaceInstallCorecoinNamespaceInstall=newCoinNamespaceInstallCore();", "instance owner");
                var fields = c.Members.OfType<FieldDeclarationSyntax>().ToArray();
                var names = fields.SelectMany(x => x.Declaration.Variables.Select(v => v.Identifier.ValueText)).ToArray();
                Require(fields.Length == 3 && names.Length == 3 && new HashSet<string>(names).SetEquals(raw)
                    && fields.All(x => x.Modifiers.Any(SyntaxKind.PrivateKeyword) && !x.Modifiers.Any(SyntaxKind.StaticKeyword)
                    && !x.Modifiers.Any(SyntaxKind.ConstKeyword) && new[] { "ulong", "bool" }.Contains(x.Declaration.Type.ToString())), "private scalar fields");
                var props = c.Members.OfType<PropertyDeclarationSyntax>().ToArray();
                Require(new HashSet<string>(props.Select(p => p.Identifier.ValueText)).SetEquals(reads)
                    && props.All(p => new[] { "ulong", "bool" }.Contains(p.Type.ToString())
                    && p.AccessorList.Accessors.Count == 1 && p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)), "getter-only scalar queries");
                var methods = c.Members.OfType<MethodDeclarationSyntax>().ToArray();
                Require(new HashSet<string>(methods.Select(m => m.Identifier.ValueText)).SetEquals(ops)
                    && methods.All(m => !m.Modifiers.Any(SyntaxKind.StaticKeyword) && new[] { "void", "bool" }.Contains(m.ReturnType.ToString())
                    && m.ParameterList.Parameters.All(p => !p.Modifiers.Any() && new[] { "bool", "ulong" }.Contains(p.Type.ToString())))
                    && c.Members.Count == fields.Length + props.Length + methods.Length, "command/value surface; no mutable escapes");
                Members = c.ToFullString() + "\n" + holds[0].ToFullString();
            }
            if (new[] { "EtgMultiplayerCoinNamespace.cs", "EtgMultiplayerCurrency.cs", "EtgMultiplayerCurrencyBaseline.cs" }.Contains(file))
            {
                Require(!root.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), file + " C#5 syntax");
                owned.Add(file, root);
            }
        }
        Require(owners == 1 && holders == 1 && owned.Count == 3, "owner and caller inventory");
        var ns = owned["EtgMultiplayerCoinNamespace.cs"];
        var baseline = owned["EtgMultiplayerCurrencyBaseline.cs"];
        var host = Method(ns, "TryRolloverHostCoins");
        var statements = host.Body.Statements;
        int idx = statements.Select(Tok).ToList().IndexOf("currencyState.coinTerminals.InstallPreparedBaseline(replacement);");
        Require(idx >= 0 && Tok(statements[idx+1]) == "coinNamespaceInstall.CommitPreparedHostRollover();" && Tok(statements[idx+2]) == "coinBaselineSequence++;", "host install before advance");
        HostSteps = String.Join("\n", statements.Skip(idx).Take(3).Select(s => s.ToString()));
        Require(Tok(host).Contains("coinNamespaceInstall.Active==ulong.MaxValue") && Tok(host).Contains("BuildCoinBaseline(replacement,coinNamespaceInstall.Active+1);if(!CoinBaselineWire.ValidPayload(payload))returnfalse;"), "reject/prepare before commit");
        string outer = Tok(Method(baseline, "HandleCoinBaseline")), inner = Tok(Method(baseline, "InstallBaselineCoinState"));
        Require(outer.Contains("coinNamespaceInstall.BeginClientInstall(generation);try{InstallIncomeBaseline(commitSeq,cumulative,cutRevision,packet,offset,terminalCount,coinOffset,coinCount,branch);}finally{coinNamespaceInstall.EndClientInstall();}"), "pending generation and outer finally");
        Require(inner.Contains("currencyState.InvalidatePair();try{currencyState.coinTerminals.InstallPreparedBaseline(prepared);if(coinNamespaceInstall.ApplyPreparedClientNamespace(replaceCoinNamespace)){currencyState.clientClaims.Clear();")
            && inner.Contains("if(!ApplyLiveCoinBaseline(packet,coinOffset,coinCount,templates))return;currencyState.PublishPair();")
            && inner.Contains("finally{coinNamespaceInstall.EndCoinStateInstall();if(!currencyState.liveCoinsInstalled&&recoveryReadiness.GameplayAllowed)"), "inner install/early return/finally");
        Require(Tok(Method(baseline, "TryPrepareBaselineCoinState")).Contains("coinNamespaceInstall.NeedsReplacement(replaceCoinNamespace)?newCoinTerminalLedger():currencyState.coinTerminals;"), "prepare without changing live state");
        Require(Tok(Method(owned["EtgMultiplayerCurrency.cs"], "ResetIncomeState")).Contains("WaitForIncomeRecoveryWrite();coinNamespaceInstall.ResetIncome();currencyState.incomeLedger.Reset(CurrentBranchId());"), "income reset position");

        string[] mutations = { "coinNamespace=5;", "x.installingCoinNamespace++;", "F(ref x.replacingCoinNamespace);",
            "F(out coinNamespaceInstall.Active);", "coinNamespaceInstall.IsReplacing=false;", "F(coinNamespaceInstall);",
            "F(coinNamespaceInstall.ResetIncome);", "coinNamespaceInstall=null;" };
        foreach (var m in mutations) Require(Violation(Parse("class Bad{void M(){"+m+"}}"), null) != null, "missed negative: "+m);
        int[] counts = new[] { ns, owned["EtgMultiplayerCurrency.cs"], baseline }.Select(r =>
            r.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(t => t.Identifier.ValueText == "EtgMultiplayerPlugin")
            .SelectMany(t => t.Members.OfType<FieldDeclarationSyntax>()).Where(f => !f.Modifiers.Any(SyntaxKind.StaticKeyword)
            && !f.Modifiers.Any(SyntaxKind.ConstKeyword)).Sum(f => f.Declaration.Variables.Count)).ToArray();
        return "AST source files="+files.Length+"; owners=1; outside raw reads/writes/ref/out=0/0/0; mutable escapes=0; negatives="+mutations.Length
            +"; plugin instance fields (Namespace/Currency/Baseline)="+String.Join("/", counts);
    }
}
'@
[CoinNamespaceAudit2676]::Audit($src)
$probe = @'
using System;
using System.Reflection;
public sealed class CoinNamespaceProbe2676
{
__MEMBERS__
    private int checks;
    private void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    private static ulong Pending(CoinNamespaceInstallCore c)
    {
        return (ulong)typeof(CoinNamespaceInstallCore).GetField("installingCoinNamespace", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(c);
    }
    private void State(CoinNamespaceInstallCore c, ulong active, ulong pending, bool replacing, string name)
    { Check(c.Active == active && Pending(c) == pending && c.IsReplacing == replacing, name); }
    private sealed class Ledger { public Action Install; public void InstallPreparedBaseline(object replacement) { Install(); } }
    private sealed class Currency { public readonly Ledger coinTerminals = new Ledger(); }
    private readonly Currency currencyState = new Currency();
    private ulong coinBaselineSequence;
    private void Host(object replacement)
    {
__HOST_STEPS__
    }
    public static int Run() { return new CoinNamespaceProbe2676().Exercise(); }
    private int Exercise()
    {
        var a = coinNamespaceInstall;
        var b = new CoinNamespaceProbe2676().coinNamespaceInstall;
        State(a,1,0,false,"default a"); State(b,1,0,false,"default b"); Check(!ReferenceEquals(a,b),"isolated instances");
        bool called = false;
        currencyState.coinTerminals.Install = delegate { called=true; State(a,1,0,false,"namespace unchanged at throwing install"); throw new InvalidOperationException(); };
        try { Host(null); } catch (InvalidOperationException) { }
        Check(called && coinBaselineSequence==0,"failed install did not advance sequence"); State(a,1,0,false,"failed host unchanged");
        currencyState.coinTerminals.Install = delegate { State(a,1,0,false,"namespace unchanged at successful install"); };
        Host(null); Check(coinBaselineSequence==1,"host advances sequence"); State(a,2,0,false,"host advances namespace");
        a.BeginClientInstall(9); State(a,2,9,false,"stage before commit"); Check(a.NeedsReplacement(false),"newer"); State(a,2,9,false,"preparation leaves state unchanged");
        Check(a.ApplyPreparedClientNamespace(false),"replace newer"); State(a,9,9,true,"replacement active in live stage");
        State(b,1,0,false,"isolation during replacement"); a.EndCoinStateInstall(); State(a,9,9,false,"inner finish retains pending");
        a.EndClientInstall(); State(a,9,0,false,"outer finish");
        foreach (ulong n in new ulong[] {9,3,0}) {
            a.BeginClientInstall(n); Check(!a.NeedsReplacement(false) && !a.ApplyPreparedClientNamespace(false),"same/older/unstaged ignored");
            State(a,9,n,false,"unchanged namespace"); a.EndCoinStateInstall(); a.EndClientInstall(); }
        foreach (ulong n in new ulong[] {4,0,ulong.MaxValue}) {
            a.BeginClientInstall(n); Check(a.NeedsReplacement(true) && a.ApplyPreparedClientNamespace(true),"forced replacement");
            State(a,n>0?n:1,n,true,"positive or fallback one"); a.EndCoinStateInstall(); a.EndClientInstall(); }
        a.BeginClientInstall(7); a.ApplyPreparedClientNamespace(true); a.ResetIncome();
        State(a,1,0,false,"reset all during install"); a.ResetIncome(); State(a,1,0,false,"idempotent reset");
        State(b,1,0,false,"other instance still clear"); return checks;
    }
}
'@
$probe = $probe.Replace('__MEMBERS__', [CoinNamespaceAudit2676]::Members).Replace('__HOST_STEPS__', [CoinNamespaceAudit2676]::HostSteps)
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $probe
$checks = [CoinNamespaceProbe2676]::Run()
Write-Output "PASS T3-P2-W4-11: extracted C#5 core/actual host commit sequence; runtime checks=$checks"
