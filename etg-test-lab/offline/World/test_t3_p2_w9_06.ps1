#requires -Version 7.0
# T3-P2-W9-06 / #2730. No game assemblies or disk compiler outputs.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path -LiteralPath "$PSScriptRoot/../../../src").Path
$statePath = (Resolve-Path -LiteralPath "$src/World/EtgMultiplayerEnvironmentState.cs").Path
$opt = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem -LiteralPath "$PSHOME/ref" -Filter '*.dll' -File | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class EnvironmentLogAudit2730
{
    const string Field = "environmentLogSuppressed", Core = "EnvironmentLogSuppressionCore";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static bool NamesField(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == Field; }

    static void Scan(SyntaxTree tree, string ownerPath)
    {
        var root = tree.GetRoot();
        foreach (var tr in root.DescendantTrivia(descendIntoTrivia: true))
        {
            if ((tr.IsKind(SyntaxKind.DisabledTextTrivia) || tr.IsKind(SyntaxKind.SkippedTokensTrivia))
                && SyntaxFactory.ParseTokens(tr.ToString()).Any(NamesField))
                throw new InvalidOperationException("unexamined field: " + tr.GetLocation().GetLineSpan());
        }
        foreach (var t in root.DescendantTokens().Where(NamesField))
        {
            var chain = t.Parent.AncestorsAndSelf();
            var owner = chain.OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (tree.FilePath != ownerPath || owner == null || owner.Identifier.ValueText != Core)
                throw new InvalidOperationException("external field: " + t.GetLocation().GetLineSpan());
            if (chain.OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0)
                || chain.Any(n => n.IsKind(SyntaxKind.AddressOfExpression) || n is RefExpressionSyntax))
                throw new InvalidOperationException("field escape: " + t.GetLocation().GetLineSpan());
        }
    }

    public static int ScanFiles(string src, string ownerPath)
    {
        var paths = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        foreach (string p in paths) Scan(CSharpSyntaxTree.ParseText(File.ReadAllText(p), Options, p), ownerPath);
        return paths.Length;
    }

    static void ExpectRejected(string code, string path, string ownerPath, string reason)
    {
        try { Scan(CSharpSyntaxTree.ParseText(code, Options, path), ownerPath); }
        catch (InvalidOperationException e) { if (e.Message.StartsWith(reason, StringComparison.Ordinal)) return; throw; }
        throw new Exception("accepted negative control: " + code);
    }

    public static int Controls(string ownerPath)
    {
        string[] bad = { "s.environmentLogSuppressed = 7;", "++s.environmentLogSuppressed;",
            "s.environmentLogSuppressed += 2;", @"Take(ref s.\u0065nvironmentLogSuppressed);",
            "Take(out s.environmentLogSuppressed);", "Take(s.environmentLogSuppressed);" };
        foreach (string b in bad) ExpectRejected("class Other { void M() { " + b + " } }", "negative.cs", ownerPath, "external field");
        ExpectRejected("#if FUTURE\nclass Other { long environmentLogSuppressed; }\n#endif", "negative.cs", ownerPath, "unexamined field");
        ExpectRejected("class " + Core + " { private long " + Field + "; void M() { Take(ref " + Field + "); } }",
            ownerPath, ownerPath, "field escape");
        return bad.Length + 2;
    }
}
'@
$files = [EnvironmentLogAudit2730]::ScanFiles($src, $statePath)
$negative = [EnvironmentLogAudit2730]::Controls($statePath)

function ProductClass([string]$file, [string]$name) {
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file), $opt, $file)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "C# syntax: $($errors -join '; ')" }
    $c = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($c.Count -ne 1) { throw "Expected one $name in $file" }
    $c[0]
}
function MemberField($class, [string]$name) {
    $m = @($class.Members | Where-Object { $_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($m.Count -ne 1) { throw "Missing/duplicate $name" }
    $m[0]
}
function MemberMethod($class, [string]$name) {
    $m = @($class.Members | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($m.Count -ne 1) { throw "Missing/duplicate $name" }
    $m[0]
}
$core = ProductClass $statePath 'EnvironmentLogSuppressionCore'
$state = ProductClass $statePath 'EtgMultiplayerEnvironmentState'
$holder = MemberField $state 'logSuppression'
if ($holder.Modifiers.ToString() -cne 'internal readonly' -or $holder.Declaration.Type.ToString() -cne 'EnvironmentLogSuppressionCore') {
    throw 'Suppression owner must be an instance-bound readonly core'
}
$ownFields = @($core.Members | Where-Object { $_ -is [FieldDeclarationSyntax] })
$field = MemberField $core 'environmentLogSuppressed'
if ($ownFields.Count -ne 1 -or $field.Declaration.Variables.Count -ne 1 -or $field.Declaration.Type.ToString() -cne 'long' -or
    $field.Modifiers.ToString() -cne 'private') { throw 'Expected exactly one private instance long' }
foreach ($m in $core.Members) {
    if ($m -is [FieldDeclarationSyntax]) { continue }
    if ($m.Modifiers.ToString() -cne 'internal') { throw "Unexpected/static member: $m" }
    if ($m -is [PropertyDeclarationSyntax] -and $m.Type.ToString() -ceq 'string' -and
        $m.AccessorList.Accessors.Count -eq 1 -and $m.AccessorList.Accessors[0].Keyword.ValueText -ceq 'get') { continue }
    if ($m -is [MethodDeclarationSyntax] -and $m.ReturnType.ToString() -ceq 'void' -and
        ($m.ParameterList.Parameters.Count -eq 0 -or ($m.Identifier.ValueText -ceq 'ResetAfterChestClear' -and
        $m.ParameterList.Parameters.Count -eq 1 -and $m.ParameterList.Parameters[0].Type.ToString() -ceq 'long' -and
        $m.ParameterList.Parameters[0].Modifiers.Count -eq 0))) { continue }
    throw "Mutable, by-ref or unexpected core API: $m"
}

$plugin = 'EtgMultiplayerPlugin'
$envOwner = MemberField (ProductClass "$src/World/EtgMultiplayerEnvironment.cs" $plugin) 'environmentState'
$channelMap = MemberField $state 'environmentLogLast'
$log = MemberMethod (ProductClass "$src/World/EtgMultiplayerEnvironmentRequests.cs" $plugin) 'EnvironmentLogThrottled'
$clear = MemberMethod (ProductClass "$src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs" $plugin) 'ClearEnemies'
# Keep the original order and conditionals, without pulling unrelated enemy lifecycle state into this projection.
$reset = @($clear.Body.Statements | Where-Object {
    @($_.DescendantTokens() | Where-Object { $_.ValueText -cin 'environmentLogLast','chestCarryLogLast','chestCarryFloorPlan','logSuppression' }).Count -gt 0
} | ForEach-Object ToString)
if (-not $reset.Count) { throw 'No reset path in ClearEnemies' }

$fixture = @(
'using System; using System.Collections.Generic;'
$core.ToString()
'internal sealed class EtgMultiplayerEnvironmentState {'
$holder.ToString(); $channelMap.ToString()
'} public sealed class EnvironmentLogProbe2730 {'
$envOwner.ToString(); $log.ToString()
'void ClearEnemyLogState() {'; $reset; '}'
@'
    static class Time { public static float unscaledTime; }
    sealed class ChestMap { public Action Clear; }
    sealed class ChestPlan { public Func<long> ClearSuppressedLogs; }
    readonly ChestMap chestCarryLogLast = new ChestMap();
    readonly ChestPlan chestCarryFloorPlan = new ChestPlan();
    readonly List<string> lines = new List<string>();
    Action<string> observe;
    sealed class LogFault : Exception {}
    void LogBoth(string s) { if (observe != null) observe(s); lines.Add(s); }
    void At(float time, string channel, string text) { Time.unscaledTime = time; EnvironmentLogThrottled(channel, text); }
    static int checks;
    static void Check(bool ok, string description) { if (!ok) throw new Exception(description); ++checks; }
    string Last { get { return lines[lines.Count - 1]; } }
    public static int Run() {
        var a = new EnvironmentLogProbe2730();
        var b = new EnvironmentLogProbe2730();
        Check(!object.ReferenceEquals(a.environmentState.logSuppression, b.environmentState.logSuppression), "distinct owners");
        a.At(10f, "A", "first"); a.At(10f, "B", "second");
        Check(a.lines.Count == 2 && a.lines[0] == "first" && a.Last == "second", "default zero, independent channel gates");
        a.At(10.25f, "A", "hidden"); a.At(10.5f, "B", "hidden"); a.At(10.999f, "A", "hidden");
        Check(a.lines.Count == 2 && a.environmentState.environmentLogLast["A"] == 10f &&
            a.environmentState.environmentLogLast["B"] == 10f, "below one second: count only, keep both stamps");
        b.At(10.5f, "A", "fresh"); b.At(10.75f, "A", "hidden");
        Check(b.lines.Count == 1 && b.Last == "fresh", "other instance has no shared timestamp or count");
        a.observe = delegate(string message) {
            Check(a.environmentState.environmentLogLast["A"] == 11f, "stamp before output");
            Check(message == "boundary (+3 suppressed)", "exact one second, count spans both channels");
        };
        a.At(11f, "A", "boundary"); a.observe = null;
        Check(a.lines.Count == 3 && a.Last == "boundary (+3 suppressed)", "emit cumulative suffix once");
        a.At(11f, "B", "drained"); Check(a.Last == "drained", "clear only after successful write");
        b.At(11.5f, "A", "other"); Check(b.Last == "other (+1 suppressed)", "draining A does not drain another instance");
        b.At(11.6f, "A", "hidden");

        a.At(11.5f, "A", "hidden"); int before = a.lines.Count;
        a.observe = delegate(string message) {
            Check(a.environmentState.environmentLogLast["A"] == 12f && message == "failed (+1 suppressed)", "state at throwing sink");
            throw new LogFault();
        };
        bool threw = false;
        try { a.At(12f, "A", "failed"); } catch (LogFault) { threw = true; }
        a.observe = null;
        a.At(12.1f, "A", "still gated");
        Check(threw && a.lines.Count == before, "failed output advances stamp, no output or eager counter clear");
        a.At(12.1f, "C", "retry"); Check(a.Last == "retry (+2 suppressed)", "carry count across failed output");
        a.At(12.2f, "C", "hidden");

        int stage = 0; long remaining = 4294967299L;
        a.chestCarryLogLast.Clear = delegate {
            Check(stage == 0 && a.environmentState.environmentLogLast.Count == 0, "clear environment map before chest map");
            stage = 1;
        };
        a.chestCarryFloorPlan.ClearSuppressedLogs = delegate {
            Check(stage == 1, "clear both maps before asking chest core");
            stage = 2; return remaining;
        };
        a.ClearEnemyLogState(); Check(stage == 2, "call chest clear exactly once");
        a.At(12.2f, "C", "reset"); Check(a.Last == "reset (+4294967299 suppressed)", "adopt full long returned by chest clear");
        a.At(12.3f, "C", "hidden"); stage = 0; remaining = 0;
        a.ClearEnemyLogState(); a.At(12.3f, "C", "zero");
        Check(stage == 2 && a.Last == "zero", "zero result clears previous suppression");
        b.At(12.5f, "A", "intact"); Check(b.Last == "intact (+1 suppressed)", "clearing one instance leaves the other intact");
        return checks;
    }
}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$checks = [EnvironmentLogProbe2730]::Run()
"PASS T3-P2-W9-06: Roslyn src=$files; state counter 1->0, private core long=1; external field reads/writes/ref-out=0/0/0; mutable returns=0; negatives=$negative; C#5 runtime checks=$checks"
