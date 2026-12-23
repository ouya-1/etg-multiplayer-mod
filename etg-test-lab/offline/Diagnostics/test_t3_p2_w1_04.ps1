#requires -Version 7.0
# T3-P2-W1-04 / #2633. In-memory only: no Unity assemblies or checkout writes.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$statePath = Join-Path $src 'World/EtgMultiplayerEnvironmentState.cs'
$names = 'environmentIdsDumped','environmentIdsWarmDeadline','environmentIdsWarmPending','environmentKindsRebuiltMask','environmentProbeDumped'
function Parse-Source([string]$source) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
}
function Find-Node($root, [type]$type, [string]$name, [int]$arity = -1) {
    $matchesFound = @(foreach ($n in $root.DescendantNodes()) {
        if ($n -is $type -and $n.Identifier.ValueText -ceq $name -and
            ($arity -lt 0 -or $n.ParameterList.Parameters.Count -eq $arity)) { $n }
    })
    if ($matchesFound.Count -ne 1) { throw "Missing or ambiguous: $name" }
    $matchesFound[0]
}
function Find-External($root, $owner) {
    # No outside reads exist either: reject every outside use, including ref/out and ++.
    foreach ($token in $root.DescendantTokens()) {
        if ($token.ValueText -cin $names -and $token.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken -and
            (!$owner -or !$owner.Span.Contains($token.Span))) { $token.ValueText }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($file in $files) {
    $text = [IO.File]::ReadAllText($file.FullName)
    $tree = Parse-Source $text
    $owner = $null
    if ($file.FullName -eq $statePath) {
        $core = $owner = Find-Node $tree ([Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) 'EnvironmentWarmupCore'
        $binding = Find-Node $tree ([Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) 'warmup'
        if ($binding.Parent.Parent.ToString() -cne 'internal readonly EnvironmentWarmupCore warmup = new EnvironmentWarmupCore();') {
            throw 'Warmup must be owned per state'
        }
    }
    if ($text -cmatch 'environment(IdsDumped|IdsWarmDeadline|IdsWarmPending|KindsRebuiltMask|ProbeDumped)|\\[uU]') {
        $bad = @(Find-External $tree $owner)
        if ($bad.Count) { throw "Outside core: $file $bad" }
    }
}
if (!$core) { throw 'Core not found' }
foreach ($name in $names) {
    $field = Find-Node $core ([Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) $name
    if ($field.Parent.Parent.Modifiers.ToString() -cne 'private') { throw "Non-private or static: $name" }
}
$negative = 'x.environmentIdsDumped = true;', 'x.environmentKindsRebuiltMask |= 2;', 'F(ref x.environmentIdsWarmDeadline);', 'F(out x.environmentProbeDumped);'
foreach ($mutation in $negative) {
    $fake = Parse-Source "class Outside { void M() { $mutation } }"
    if (@(Find-External $fake $null).Count -ne 1) { throw "Mutation survived: $mutation" }
}

$method = [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
$env = Parse-Source ([IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerEnvironment.cs')))
$index = Parse-Source ([IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerEnvironmentIdentityIndex.cs')))
$warm = Find-Node $index $method 'WarmEnvironmentKindsForIdsDump'
$probe = Find-Node $index $method 'ProbeEnvironmentDestructibles'
$probeKind = Find-Node $index ([Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax]) 'EnvironmentProbeKind'
$dump = Find-Node $index $method 'DumpEnvironmentIds'
$probeCall = $dump.Body.Statements[$dump.Body.Statements.Count - 1].ToString()
if ($probeCall -cne 'ProbeEnvironmentDestructibles();') { throw 'Missing probe after dump' }
$clear = Find-Node $env $method 'ClearEnvironmentState'
$reset = Find-Node $core $method 'ResetForFloor'
$expected = @('environmentIdsDumped = false;', 'environmentKindsRebuiltMask = 0;', 'idsDumpScratch.Clear();',
              'environmentIdsWarmPending = true;', 'environmentIdsWarmDeadline = 0f;', 'environmentProbeDumped = false;')
if (($reset.Body.Statements -join '|') -cne ($expected -join '|')) { throw 'Reset order changed' }
$call = 'environmentState.warmup.ResetForFloor(environmentState.environmentIdsDumpScratch);'
if ($clear.ToString() -notmatch ('environmentPushCursor = 0;\s*' + [regex]::Escape($call) + '\s*environmentState.environmentIndex.Clear\(\);')) {
    throw 'Floor reset moved'
}
$constants = foreach ($name in 'EnvironmentMinor','EnvironmentObject','EnvironmentIdsWarmDeadlineSeconds') {
    (Find-Node $env ([Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) $name).Parent.Parent.ToString()
}
$rebuild = Find-Node $index $method 'EnvironmentIndexRebuild' 3
$report = $rebuild.Body.Statements[$rebuild.Body.Statements.Count - 3].ToString()
if (!$report.Contains('warmup.RecordRebuild(kind)') -or !$report.Contains('DumpEnvironmentIds(false)')) { throw 'Rebuild trigger moved' }

# Real core, owner binding, timer/scan loop and rebuild notification; stand-ins only for scene, time and logs.
$source = @"
using System;
using System.Collections.Generic;
using System.Text;
$core
public class WarmupTest {
    $($constants -join ' ')
    class State {
        $($binding.Parent.Parent)
        internal long environmentIdsDumpSkips;
        internal readonly List<int> environmentIdsDumpScratch = new List<int>();
    }
    readonly State environmentState = new State();
    static class Time { public static float unscaledTime; }
    int reports, probes, attempts;
    bool blocked, cooling;
    static int checks;
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
    $warm
    void Tick(float now) { Time.unscaledTime = now; WarmEnvironmentKindsForIdsDump(); }
    bool EnvironmentIndexRebuild(byte kind, float cooldown, out bool budgetBlocked) {
        attempts++;
        budgetBlocked = blocked;
        if (blocked || cooling) return false;
        $report
        return true;
    }
    void DumpEnvironmentIds(bool skipped) {
        EnvironmentWarmupCore c = environmentState.warmup;
        Check(!c.Pending && skipped != c.AllKindsRebuilt, "claim before log");
        reports++;
        $probeCall
        ProbeEnvironmentDestructibles();
        Check(probes == reports && probeSkipped == skipped, "probe once and skip reason");
    }
    const int myFloor = 1;
    bool probeSkipped;
    $probeKind
    $probe
    void AppendEnvironmentProbeKind(StringBuilder sb, string name, EnvironmentProbeKind kind) {}
    void AppendEnvironmentProbeColumns(StringBuilder sb) {}
    void LogBoth(string text) {
        probes++;
        probeSkipped = text.Contains(" skipped=budget");
    }
    void Reset() { $call }
    public static int Run() {
        WarmupTest a = new WarmupTest(), b = new WarmupTest();
        EnvironmentWarmupCore x = a.environmentState.warmup, y = b.environmentState.warmup;
        Check(x != y && x.Pending && y.Pending && !x.AllKindsRebuilt, "defaults");
        a.Tick(10f);
        Check(a.attempts == 0 && a.reports == 0, "arm only");
        a.blocked = true;
        a.Tick(24.999f);
        Check(a.attempts == 1 && a.reports == 0 && x.Pending, "budget and predeadline");
        a.Tick(25f); a.Tick(26f);
        Check(a.attempts == 1 && a.reports == 1 && a.probes == 1 && a.environmentState.environmentIdsDumpSkips == 1, "timeout once");
        Check(!x.RecordRebuild(3) && !x.RecordRebuild(2) && !x.RecordRebuild(1) && x.AllKindsRebuilt, "late masks");
        Check(y.Pending && !y.HasRebuilt(1) && !y.HasRebuilt(2) && !y.HasRebuilt(3), "isolation");
        b.Tick(40f); b.Tick(41f); b.Tick(42f);
        Check(b.attempts == 2 && y.HasRebuilt(1) && y.HasRebuilt(2) && !y.HasRebuilt(3) && b.reports == 0, "one kind per tick");
        b.Tick(43f); b.Tick(55f);
        Check(b.attempts == 3 && b.reports == 1 && b.probes == 1 && b.environmentState.environmentIdsDumpSkips == 0, "success once");
        a.environmentState.environmentIdsDumpScratch.Add(17);
        a.Reset();
        Check(x.Pending && !x.AllKindsRebuilt && a.environmentState.environmentIdsDumpScratch.Count == 0 && !y.Pending, "floor reset");
        a.Tick(70f);
        Check(a.reports == 1 && a.attempts == 1 && x.Pending, "reset starts a new window");
        a.Tick(85f);
        Check(a.reports == 2 && a.probes == 2 && a.environmentState.environmentIdsDumpSkips == 2, "fresh deadline and probe");
        b.Reset(); b.cooling = true; b.Tick(90f); b.Tick(91f); b.Tick(110f);
        Check(!y.Pending && b.attempts == 6 && b.reports == 1, "exhausted pass");
        for (int mask = 0; mask < 256; ++mask) {
            EnvironmentWarmupCore c = new EnvironmentWarmupCore();
            int count = 0;
            for (byte k = 0; k < 8; ++k) {
                bool set = (mask & (1 << k)) != 0;
                if (set && c.RecordRebuild(k)) count++;
                Check(c.HasRebuilt(k) == set, "bit");
                if (set) Check(!c.RecordRebuild(k), "duplicate");
            }
            bool ready = (mask & 14) == 14;
            Check(c.AllKindsRebuilt == ready && c.Pending != ready && count == (ready ? 1 : 0), "mask");
        }
        return checks;
    }
}
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
$checks = [WarmupTest]::Run()
"PASS #2633 C#5 files=$($files.Count) private=5 outsideWrites=0 refOut=0 negative=$($negative.Count) masks=256 checks=$checks"
