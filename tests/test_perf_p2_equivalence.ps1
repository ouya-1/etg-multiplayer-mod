#requires -Version 7.0
param(
    [string]$EvidenceRoot = '',
    [string]$ParserDirectory = '',
    [string]$BaselineRevision = 'dea93db3'
)

# #304 P2 offline equivalence gate. It compiles the two REAL product scan bodies extracted verbatim
# from src/ (legacy array scan = OFF semantics, List-reuse scan = ON semantics) into a synthetic
# projectile/trail fixture and requires 0 capture-set differences on every tick. It also extracts
# the probe-side pure PerfEqRules class from tests/RealPlayPerfAb.cs and checks the direction /
# pair-count / summary truth table (0 rows or empty pairs can never pass), and runs one mutation
# control (List overload includeInactive true->false) that must be detected as a difference.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

$project = Split-Path -Parent $PSScriptRoot
if (-not $EvidenceRoot) { $EvidenceRoot = [IO.Path]::GetTempPath() }
$evidence = [IO.Path]::GetFullPath($EvidenceRoot).TrimEnd([char[]]@([char]'\', [char]'/'))
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$buildRoot = Join-Path $project 'build'
if ($evidence -ne $tempRoot -and $evidence -ne $buildRoot -and
    -not $evidence.StartsWith($buildRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'EvidenceRoot must be TEMP or this worktree build directory.'
}
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$nonce = [guid]::NewGuid().ToString('N').Substring(0, 8)
$out = [IO.Path]::GetFullPath((Join-Path $evidence ("p2-equiv-$stamp-$nonce")))
if (-not $out.StartsWith($evidence + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output is not a child of EvidenceRoot: $out"
}
if (Test-Path -LiteralPath $out) { throw "Output already exists: $out" }
for ($ancestor = $evidence; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
}
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
Write-Output "P2_OUTPUT $out"
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs

$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$parserDir = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } else { Join-Path $project 'tools/sync_audit/bin/Debug/net8.0' }
$parserNames = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')
$srcMeshes = Join-Path $project 'src/EtgMultiplayerPlayerMeshes.cs'
$srcSwitches = Join-Path $project 'src/EtgMultiplayerPerfSwitches.cs'
$fixtureSource = Join-Path $project 'tests/PerfP2EquivalenceTests.cs'
$abSource = Join-Path $project 'tests/RealPlayPerfAb.cs'
$srcArms = Join-Path $project 'src/EtgMultiplayerPerfArms.cs'

foreach ($item in @(
    @{ name = 'EtgMultiplayerPlayerMeshes.cs'; path = $srcMeshes },
    @{ name = 'EtgMultiplayerPerfSwitches.cs'; path = $srcSwitches },
    @{ name = 'PerfP2EquivalenceTests.cs'; path = $fixtureSource },
    @{ name = 'RealPlayPerfAb.cs'; path = $abSource },
    @{ name = 'test_perf_p2_equivalence.ps1'; path = $PSCommandPath }
)) {
    $destination = Join-Path $inputs $item.name
    Copy-Item -LiteralPath $item.path -Destination $destination
}

# --- Roslyn extraction -------------------------------------------------------------------------
foreach ($name in $parserNames) { Add-Type -Path (Join-Path $parserDir $name) }
function Get-ParsedRoot([string]$path) {
    return [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
}
function Get-MethodText([string]$path, [string]$typeName, [string]$methodName) {
    $text = [IO.File]::ReadAllText($path)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $nodes = @($root.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) -and
        ($_.Identifier.ValueText -ceq $methodName) -and
        ($null -ne $_.Parent -and $null -ne $_.Parent.Identifier -and
            $_.Parent.Identifier.ValueText -ceq $typeName)
    })
    if ($nodes.Count -ne 1) { throw "Expected exactly one method $typeName.$methodName in $path (found $($nodes.Count))." }
    return $text.Substring($nodes[0].Span.Start, $nodes[0].Span.Length)
}
function Get-TypeText([string]$path, [string]$typeName) {
    $text = [IO.File]::ReadAllText($path)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $nodes = @($root.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and
        ($_.Identifier.ValueText -ceq $typeName)
    })
    if ($nodes.Count -ne 1) { throw "Expected exactly one class $typeName in $path (found $($nodes.Count))." }
    return $text.Substring($nodes[0].Span.Start, $nodes[0].Span.Length)
}

$legacyText = Get-MethodText (Join-Path $inputs 'EtgMultiplayerPlayerMeshes.cs') 'EtgMultiplayerPlugin' 'DiscoverLocalPlayerMeshes'
$optimizedText = Get-MethodText (Join-Path $inputs 'EtgMultiplayerPerfSwitches.cs') 'EtgMultiplayerPlugin' 'DiscoverLocalPlayerMeshesListReuse'
$forgetText = Get-MethodText (Join-Path $inputs 'EtgMultiplayerPerfSwitches.cs') 'EtgMultiplayerPlugin' 'PerfP2ForgetTrailSprites'
$armText = Get-MethodText $srcMeshes 'EtgMultiplayerPlugin' 'DiscoverLocalPlayerMeshesArmListReuse'
$meshRoot = Get-ParsedRoot $srcMeshes
$scratch = @($meshRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Declaration.Variables.Identifier.ValueText -ccontains 'perfArmsSpriteScratch'
})
if ($scratch.Count -ne 1) { throw 'Expected actual perfArmsSpriteScratch field.' }
$rulesText = Get-TypeText (Join-Path $inputs 'RealPlayPerfAb.cs') 'PerfEqRules'
$abRulesText = Get-TypeText (Join-Path $inputs 'RealPlayPerfAb.cs') 'PerfAbRules'

$product = [IO.File]::ReadAllText((Join-Path $inputs 'PerfP2EquivalenceTests.cs'))
$product = $product.Replace('__ARM_MEMBERS__', ($scratch[0].ToString() + "`n" + $armText))
$markers = @(
    @{ marker = '        // (Append-Member DiscoverLocalPlayerMeshes)'; replacement = $legacyText },
    @{ marker = '        // (Append-Member DiscoverLocalPlayerMeshesListReuse)'; replacement = $optimizedText },
    @{ marker = '        // (Append-Member PerfP2ForgetTrailSprites)'; replacement = $forgetText }
)
foreach ($entry in $markers) {
    if ([regex]::Matches($product, [regex]::Escape($entry.marker)).Count -ne 1) {
        throw "Fixture marker missing or duplicated: $($entry.marker)"
    }
    $product = $product.Replace($entry.marker, $entry.replacement)
}
$productPath = Join-Path $out 'Product.cs'
[IO.File]::WriteAllText($productPath, $product, [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText((Join-Path $out 'PerfEqRules.cs'), $rulesText, [Text.UTF8Encoding]::new($false))

# --- compile/run helpers -----------------------------------------------------------------------
function Invoke-Compile([string]$sourcePath, [string]$exePath, [string]$logPath, [switch]$ProductArms) {
    $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe',
        "-out:$exePath", "-r:$(Join-Path $framework 'System.dll')", "-r:$(Join-Path $framework 'System.Core.dll')",
        $sourcePath)
    if ($ProductArms) { $arguments += $srcArms }
    $compile = @(& $csc @arguments 2>&1 | ForEach-Object { "$_" })
    $compile | Set-Content -LiteralPath $logPath -Encoding utf8NoBOM
    return [pscustomobject]@{ exit = $LASTEXITCODE; output = $compile; log = $logPath }
}
function Invoke-Run([string]$exe, [string]$tsvPath, [string]$logPath, [string]$Mode = 'default') {
    $previous = @{}
    foreach ($name in @('ETGM_PERF_P2_EQUIV','ETGM_PERF_ARMS','ETGM_PERF_ARM_SECONDS','ETGM_PERF_ARM_ITEM')) {
        $previous[$name] = [Environment]::GetEnvironmentVariable($name)
    }
    try {
        $env:ETGM_PERF_P2_EQUIV = '1'
        $env:ETGM_PERF_ARMS = if ($Mode -eq 'default') { '1' } else { '2' }
        $env:ETGM_PERF_ARM_SECONDS = '5'
        $env:ETGM_PERF_ARM_ITEM = if ($Mode -eq 'default') { 'none' } else { $Mode }
        $output = @(& $exe $tsvPath $Mode 2>&1 | ForEach-Object { "$_" })
        $exit = $LASTEXITCODE
    }
    finally {
        foreach ($name in $previous.Keys) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
    }
    $output | Set-Content -LiteralPath $logPath -Encoding utf8NoBOM
    return [pscustomobject]@{ exit = $exit; output = $output; log = $logPath }
}
function Get-Summary([object[]]$Lines) {
    $matches = @($Lines | Where-Object { $_ -match '^P2-EQUIV-SUMMARY .*result=(PASS|FAIL)$' })
    if ($matches.Count -ne 1) { throw "Expected exactly one P2-EQUIV-SUMMARY line (found $($matches.Count))." }
    return $matches[0]
}
function Get-IntField([string]$Line, [string]$Name) {
    $m = [regex]::Match($Line, "(?:^| )$([regex]::Escape($Name))=(-?[0-9]+)(?: |$)")
    if (-not $m.Success) { throw "Missing $Name in summary line: $Line" }
    return [int]$m.Groups[1].Value
}

$result = [ordered]@{
    schema = 1
    ticket = '#1283'
    baselineRevision = $BaselineRevision
    scope = 'P2 offline equivalence + PerfEqRules truth table + mutation control'
    nativeUnityExecution = $false
    harmonyExecution = $false
    gitOperation = 'read-only baseline fixture'
    productAcceptance = $false
    output = $out
    inputs = @($srcMeshes, $srcSwitches, $srcArms, $fixtureSource, $abSource)
    checks = [ordered]@{}
    status = 'INCOMPLETE'
}

try {
    $oldFixture = (& git -C $project show ($BaselineRevision + ':tests/PerfP2EquivalenceTests.cs')) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline fixture.' }
    foreach ($entry in $markers) { $oldFixture = $oldFixture.Replace($entry.marker, $entry.replacement) }
    $oldPath = Join-Path $out 'BaselineProjection.cs'
    [IO.File]::WriteAllText($oldPath, $oldFixture)
    $oldCompile = Invoke-Compile $oldPath (Join-Path $out 'BaselineProjection.exe') (Join-Path $out 'compile-old-projection.log')
    $oldErrors = $oldCompile.output -join "`n"
    if ($oldCompile.exit -eq 0 -or $oldErrors -notmatch 'CS0103.*PerfArms' -or
        $oldErrors -notmatch 'CS0103.*DiscoverLocalPlayerMeshesArmListReuse') { throw 'Baseline projection failure was not reproduced.' }
    $result.checks.oldProjection = [ordered]@{ exit = $oldCompile.exit; expectedCompileFailure = $true; errors = $oldCompile.output }
    $baselineExe = Join-Path $out 'PerfP2EquivalenceTests.exe'
    $baselineCompile = Invoke-Compile $productPath $baselineExe (Join-Path $out 'compile-baseline.log') -ProductArms
    $result.checks.compileBaselineExit = $baselineCompile.exit
    if ($baselineCompile.exit -ne 0) { throw ('Baseline compile failed: ' + ($baselineCompile.output -join [Environment]::NewLine)) }
    $baselineTsv = Join-Path $out 'p2-sprite-equivalence.tsv'
    $baselineRun = Invoke-Run $baselineExe $baselineTsv (Join-Path $out 'run-baseline.log')
    $baselineSummary = Get-Summary $baselineRun.output
    $baselineDiffs = Get-IntField $baselineSummary 'diffs'
    $baselineFailures = Get-IntField $baselineSummary 'failures'
    $baselineRows = Get-IntField $baselineSummary 'rows'
    $baselineTicks = Get-IntField $baselineSummary 'ticks'
    $result.checks.baseline = [ordered]@{
        exit = $baselineRun.exit; summary = $baselineSummary; diffs = $baselineDiffs
        failures = $baselineFailures; rows = $baselineRows; ticks = $baselineTicks
        tsv = $baselineTsv
    }
    if ($baselineRun.exit -ne 0 -or $baselineDiffs -ne 0 -or $baselineFailures -ne 0) {
        throw "Baseline equivalence failed: exit=$($baselineRun.exit) diffs=$baselineDiffs failures=$baselineFailures"
    }
    if ($baselineRows -le 0) { throw 'Baseline equivalence produced 0 rows; an empty table is not evidence.' }
    foreach ($mode in @('A','B')) {
        $armRun = Invoke-Run $baselineExe (Join-Path $out ("p2-$mode.tsv")) (Join-Path $out ("run-$mode.log")) $mode
        $armSummary = Get-Summary $armRun.output
        if ($armRun.exit -ne 0 -or (Get-IntField $armSummary 'diffs') -ne 0 -or
            (Get-IntField $armSummary 'failures') -ne 0 -or (Get-IntField $armSummary 'rows') -le 0) { throw "Arm $mode equivalence failed." }
        $result.checks["arm$mode"] = [ordered]@{ exit = $armRun.exit; summary = $armSummary }
    }

    # Mutation control: the ON scan must not silently drop inactive children. Legacy and optimized
    # both enumerate includeInactive=true, so switching only the List overload to false must show up
    # as a difference; otherwise the fixture could not detect a real enumeration divergence.
    $mutantText = $product.Replace(
        'projectile.GetComponentsInChildren<tk2dBaseSprite>(true, perfP2SpriteScratch);',
        'projectile.GetComponentsInChildren<tk2dBaseSprite>(false, perfP2SpriteScratch);')
    if ($mutantText -ceq $product) { throw 'Mutation target missing in generated Product.cs.' }
    $mutantPath = Join-Path $out 'Product-mutant.cs'
    [IO.File]::WriteAllText($mutantPath, $mutantText, [Text.UTF8Encoding]::new($false))
    $mutantExe = Join-Path $out 'PerfP2EquivalenceMutant.exe'
    $mutantCompile = Invoke-Compile $mutantPath $mutantExe (Join-Path $out 'compile-mutant.log') -ProductArms
    if ($mutantCompile.exit -ne 0) { throw 'Mutant compile failed.' }
    $mutantRun = Invoke-Run $mutantExe (Join-Path $out 'p2-sprite-equivalence-mutant.tsv') (Join-Path $out 'run-mutant.log')
    $mutantSummary = Get-Summary $mutantRun.output
    $mutantDiffs = Get-IntField $mutantSummary 'diffs'
    $result.checks.mutation = [ordered]@{ exit = $mutantRun.exit; summary = $mutantSummary; diffs = $mutantDiffs }
    if ($mutantRun.exit -eq 0 -or $mutantDiffs -le 0) {
        throw "Mutation control was not detected (exit=$($mutantRun.exit) diffs=$mutantDiffs); the fixture cannot prove divergence."
    }
    $armMutant = $product.Replace('projectile.GetComponentsInChildren<tk2dBaseSprite>(true, perfArmsSpriteScratch);',
        'projectile.GetComponentsInChildren<tk2dBaseSprite>(false, perfArmsSpriteScratch);')
    if ($armMutant -ceq $product) { throw 'Arm mutation target missing.' }
    $armMutantPath = Join-Path $out 'Product-arm-mutant.cs'
    [IO.File]::WriteAllText($armMutantPath, $armMutant)
    $armMutantExe = Join-Path $out 'PerfArmMutant.exe'
    $armCompile = Invoke-Compile $armMutantPath $armMutantExe (Join-Path $out 'compile-arm-mutant.log') -ProductArms
    if ($armCompile.exit -ne 0) { throw 'Arm mutant must compile.' }
    $armMutation = Invoke-Run $armMutantExe (Join-Path $out 'arm-mutant.tsv') (Join-Path $out 'run-arm-mutant.log') 'A'
    $armMutationSummary = Get-Summary $armMutation.output
    if ($armMutation.exit -ne 1 -or (Get-IntField $armMutationSummary 'diffs') -le 0) { throw 'Arm mutation survived.' }
    $result.checks.armMutation = [ordered]@{ exit = $armMutation.exit; summary = $armMutationSummary }

    # PerfEqRules truth table extracted verbatim from tests/RealPlayPerfAb.cs.
    $rulesTest = @(
        $rulesText,
        $abRulesText,
        'public static class PerfEqRulesTest',
        '{',
        '    private static int checks;',
        '    private static int failures;',
        '    private static void Check(string name, bool value)',
        '    {',
        '        checks++;',
        '        if (!value) failures++;',
        '        System.Console.WriteLine("P2-EQ-RULES " + (value ? "PASS " : "FAIL ") + name);',
        '    }',
        '    public static int Main()',
        '    {',
        '        Check("window-0-is-off", PerfEqRules.OffWindow(0) && !PerfEqRules.PairCloses(0));',
        '        Check("window-1-is-on", !PerfEqRules.OffWindow(1) && PerfEqRules.PairCloses(1));',
        '        int pairs = 0;',
        '        for (int i = 0; i < 8; i++) if (PerfEqRules.PairCloses(i)) pairs++;',
        '        Check("eight-windows-four-pairs", pairs == 4);',
        '        Check("summary-pass", PerfEqRules.SummaryPass(false, 4, 4, 10, 0, 0, 0));',
        '        Check("summary-zero-rows-fails", !PerfEqRules.SummaryPass(false, 4, 4, 0, 0, 0, 0));',
        '        Check("summary-three-pairs-fails", !PerfEqRules.SummaryPass(false, 3, 4, 10, 0, 0, 0));',
        '        Check("summary-blocked-fails", !PerfEqRules.SummaryPass(true, 4, 4, 10, 0, 0, 0));',
        '        Check("summary-empty-pair-fails", !PerfEqRules.SummaryPass(false, 4, 4, 10, 1, 0, 0));',
        '        Check("summary-missing-scan-fails", !PerfEqRules.SummaryPass(false, 4, 4, 10, 0, 1, 0));',
        '        Check("summary-diff-fails", !PerfEqRules.SummaryPass(false, 4, 4, 10, 0, 0, 1));',
        '        Check("row-equal-all-fields", PerfEqRules.RowEqual(true, true, 7, 7, true, true, true, true, 12, 12));',
        '        Check("row-missing-side-fails", !PerfEqRules.RowEqual(true, false, 7, 7, true, true, true, true, 12, 12));',
        '        Check("row-collection-fails", !PerfEqRules.RowEqual(true, true, 7, 8, true, true, true, true, 12, 12));',
        '        Check("row-renderer-fails", !PerfEqRules.RowEqual(true, true, 7, 7, false, true, true, true, 12, 12));',
        '        Check("row-active-fails", !PerfEqRules.RowEqual(true, true, 7, 7, true, true, false, true, 12, 12));',
        '        Check("row-mesh-fails", !PerfEqRules.RowEqual(true, true, 7, 7, true, true, true, true, 12, 13));',
        '        Check("state-pass", PerfEqRules.SummaryState(false, true, 10, null) == "PASS(equivalence)");',
        '        Check("state-no-rows", PerfEqRules.SummaryState(false, false, 0, null) == "UNCOVERED(equivalence-no-rows)");',
        '        Check("state-not-ready", PerfEqRules.SummaryState(false, false, 5, null) == "NOT_READY(equivalence)");',
        '        Check("state-blocked", PerfEqRules.SummaryState(true, false, 5, "BLOCKED(empty-snapshot)") == "BLOCKED(empty-snapshot)");',
        '        Check("state-blocked-default", PerfEqRules.SummaryState(true, false, 5, null) == "BLOCKED(p2-equiv)");',
        '        Check("B1-empty-table-blocked", PerfEqRules.PairBlockedReason("", 0, 0, null) == "BLOCKED(empty-snapshot)");',
        '        Check("B1-nonempty-table-ok", PerfEqRules.PairBlockedReason("", 2, 2, null) == null);',
        '        Check("B1-reflection-failure-blocked", PerfEqRules.PairBlockedReason("BLOCKED(reflection-unavailable:localPlayerMeshes)", 3, 3, null) == "BLOCKED(reflection-unavailable:localPlayerMeshes)");',
        '        Check("B1-existing-blocked-wins", PerfEqRules.PairBlockedReason("", 2, 2, "BLOCKED(x)") == "BLOCKED(x)");',
        '        // B1-a negative control: OFF window reflection fails, ON window succeeds -> still BLOCKED.',
        '        Check("B1a-sticky-keeps-off-failure", PerfEqRules.StickyReflectionReason("BLOCKED(reflection-unavailable:localPlayerMeshes)", "") == "BLOCKED(reflection-unavailable:localPlayerMeshes)");',
        '        Check("B1a-sticky-pair-still-blocked", PerfEqRules.PairBlockedReason(PerfEqRules.StickyReflectionReason("BLOCKED(reflection-unavailable:localPlayerMeshes)", ""), 2, 2, null) == "BLOCKED(reflection-unavailable:localPlayerMeshes)");',
        '        Check("B1a-sticky-new-failure-wins", PerfEqRules.StickyReflectionReason("", "BLOCKED(reflection-unavailable:localPlayerTrails)") == "BLOCKED(reflection-unavailable:localPlayerTrails)");',
        '        Check("B2-final-state-blocked-wins", PerfEqRules.FinalState(true, "BLOCKED(equiv-requires-ETGM_PERF_P2)", true) == "BLOCKED(equiv-requires-ETGM_PERF_P2)");',
        '        Check("B2-final-state-finished", PerfEqRules.FinalState(false, null, true) == "finished");',
        '        string blockedJson = PerfEqRules.BlockedSummaryJson("BLOCKED(empty-snapshot)", 0, 0, 0, "NullReferenceException: x");',
        '        Check("B2-blocked-json-reason", blockedJson.IndexOf("\"state\":\"BLOCKED(empty-snapshot)\"", System.StringComparison.Ordinal) >= 0);',
        '        Check("B2-blocked-json-not-zero-diff", blockedJson.IndexOf("\"zeroDifference\":false", System.StringComparison.Ordinal) >= 0);',
        '        Check("B2-blocked-json-keeps-exception", blockedJson.IndexOf("NullReferenceException: x", System.StringComparison.Ordinal) >= 0);',
        '        // P2-AB cycle/blocked truth table (offline, no Unity).',
        '        Check("ab-entry-missing-reason", PerfAbRules.PatchFailureReason(true, false, null) == "UNCOVERED(p2-patch-entry-missing)");',
        '        Check("ab-unpatch-failure-reason", PerfAbRules.PatchFailureReason(false, false, "x BLOCKED(p2-unpatch-failed) y") == "BLOCKED(p2-unpatch-failed)");',
        '        Check("ab-install-failure-reason", PerfAbRules.PatchFailureReason(false, false, "ok") == "UNCOVERED(p2-install-failed)");',
        '        Check("ab-success-clears", PerfAbRules.PatchFailureReason(false, true, "BLOCKED(p2-unpatch-failed)") == null);',
        '        Check("ab-blocked-no-segments", !PerfAbRules.SegmentsWritable(false, "BLOCKED(p2-unpatch-failed)"));',
        '        Check("ab-ok-writes-segments", PerfAbRules.SegmentsWritable(true, null));',
        '        Check("ab-cycle-ok", PerfAbRules.CycleOk(7, 0));',
        '        Check("ab-cycle-failure-blocks", !PerfAbRules.CycleOk(7, 1));',
        '        Check("ab-final-blocked-reason", PerfAbRules.FinalBlockedReason(false, null, true, "BLOCKED(p2-unpatch-failed)") == "BLOCKED(p2-unpatch-failed)");',
        '        Check("ab-final-success", PerfAbRules.FinalBlockedReason(false, null, false, null) == null);',
        '        Check("ab-entry-missing-blocks", PerfAbRules.FinalBlockedReason(false, null, true, "UNCOVERED(p2-patch-entry-missing)") == "UNCOVERED(p2-patch-entry-missing)");',
        '        Check("ab-entry-missing-no-segments", !PerfAbRules.SegmentsWritable(false, "UNCOVERED(p2-patch-entry-missing)"));',
        '        int cycleWritten = PerfAbRules.SimulateSegments(6, -1);',
        '        Check("ab-cycle-six-segments", cycleWritten == 6);',
        '        System.Console.WriteLine("P2-AB-CYCLE segmentsRequested=6 segmentsWritten=" + cycleWritten);',
        '        Check("ab-cycle-stop-mid", PerfAbRules.SimulateSegments(6, 2) == 2);',
        '        Check("ab-cycle-fail-first", PerfAbRules.SimulateSegments(6, 0) == 0);',
        '        System.Console.WriteLine("P2-EQ-RULES-SUMMARY checks=" + checks + " failures=" + failures + " result=" + (failures == 0 ? "PASS" : "FAIL"));',
        '        return failures == 0 ? 0 : 1;',
        '    }',
        '}'
    ) -join [Environment]::NewLine
    $rulesPath = Join-Path $out 'PerfEqRulesTest.cs'
    [IO.File]::WriteAllText($rulesPath, $rulesTest, [Text.UTF8Encoding]::new($false))
    $rulesExe = Join-Path $out 'PerfEqRulesTest.exe'
    $rulesCompile = Invoke-Compile $rulesPath $rulesExe (Join-Path $out 'compile-rules.log')
    if ($rulesCompile.exit -ne 0) { throw ('Rules compile failed: ' + ($rulesCompile.output -join [Environment]::NewLine)) }
    $rulesRun = Invoke-Run $rulesExe (Join-Path $out 'rules-not-used.tsv') (Join-Path $out 'run-rules.log')
    $rulesSummary = @($rulesRun.output | Where-Object { $_ -match '^P2-EQ-RULES-SUMMARY ' })
    if ($rulesSummary.Count -ne 1) { throw 'Expected one P2-EQ-RULES-SUMMARY line.' }
    $result.checks.rules = [ordered]@{ exit = $rulesRun.exit; summary = $rulesSummary[0] }
    # B1-b: the product scan catch must keep type + message + first stack line in the receipt;
    # a type-only log is not evidence. Checked on the shipped source that produced the DLL.
    $switchText = [IO.File]::ReadAllText($srcSwitches)
    $scanCatchOk = ($switchText.IndexOf('perfP2LastScanException = PerfP2ExceptionText(e)', [StringComparison]::Ordinal) -ge 0) -and
        ($switchText.IndexOf('e.Message', [StringComparison]::Ordinal) -ge 0) -and
        ($switchText.IndexOf('e.StackTrace', [StringComparison]::Ordinal) -ge 0) -and
        ($switchText.IndexOf('lastScanException=', [StringComparison]::Ordinal) -ge 0) -and
        ($switchText.IndexOf('scanErrors=', [StringComparison]::Ordinal) -ge 0)
    $result.checks.productScanException = [ordered]@{ ok = $scanCatchOk }
    if (-not $scanCatchOk) { throw 'B1-b: product scan catch must keep type/message/stackFirstLine in PerfP2Receipt.' }
    # P2 A/B unpatch guard: idempotent both ways, failure text recorded, receipt exposes lastUnpatchException.
    $unpatchOk = ($switchText.IndexOf('perfP2LastUnpatchException', [StringComparison]::Ordinal) -ge 0) -and
        ($switchText.IndexOf('lastUnpatchException=', [StringComparison]::Ordinal) -ge 0) -and
        ($switchText.IndexOf('!RemovePerfP2Patches()', [StringComparison]::Ordinal) -ge 0) -and
        ($switchText.IndexOf('if (!PerfP2PatchesPresent()) { perfP2Patched = false; return true; }', [StringComparison]::Ordinal) -ge 0)
    $result.checks.productUnpatchException = [ordered]@{ ok = $unpatchOk }
    if (-not $unpatchOk) { throw 'P2-AB: product unpatch must be idempotent and record lastUnpatchException.' }
    # Probe A/B receipt must carry the blocked reason and product receipt even when reflection entries are missing.
    $probeText = [IO.File]::ReadAllText($abSource)
    $abReceiptOk = ($probeText.IndexOf('paPatchBlockedReason', [StringComparison]::Ordinal) -ge 0) -and
        ($probeText.IndexOf('productReceiptMissing', [StringComparison]::Ordinal) -ge 0) -and
        ($probeText.IndexOf('PerfAbRules.FinalBlockedReason(pxBlocked', [StringComparison]::Ordinal) -ge 0) -and
        ($probeText.IndexOf('PerfAbRules.PatchFailureReason(true, false, null)', [StringComparison]::Ordinal) -ge 0) -and
        ($probeText.IndexOf('if (paPatchBlocked) { PerfAbFinish(); return; }', [StringComparison]::Ordinal) -ge 0) -and
        ($probeText.IndexOf('missing:EtgMultiplayerPlugin.PerfP2Receipt', [StringComparison]::Ordinal) -ge 0) -and
        ($probeText.IndexOf('\"blockedReason\":\"', [StringComparison]::Ordinal) -ge 0) -and
        ([regex]::Matches($probeText, [regex]::Escape('\"productReceipt\":\"')).Count -ge 2) -and
        ([regex]::Matches($probeText, [regex]::Escape('\"productReceiptMissing\"')).Count -ge 2)
    $result.checks.productAbReceipt = [ordered]@{ ok = $abReceiptOk }
    if (-not $abReceiptOk) { throw 'P2-AB: probe receipt must keep blockedReason/productReceipt/productReceiptMissing and stop writing segment rows once blocked.' }
    if ($rulesRun.exit -ne 0) { throw ('Rules truth table failed: ' + $rulesSummary[0]) }

    $result.status = 'PASS(offline-equivalence)'
}
catch {
    $result.status = 'FAIL(offline-equivalence)'
    $result.error = $_.Exception.Message
    throw
}
finally {
    try {
        for ($ancestor = $out; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Active output consumer.' }
        $scratchFiles = @((Get-ChildItem -LiteralPath $out -File | Where-Object Extension -in @('.cs','.exe')))
        $scratchFiles += @(Get-ChildItem -LiteralPath $inputs -File)
        foreach ($file in $scratchFiles) {
            if (($file.DirectoryName -ne $out -and $file.DirectoryName -ne $inputs) -or
                ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $file.FullName).Owner -ne $owner) { throw 'Scratch path or owner mismatch.' }
        }
        if ((Get-Item -LiteralPath $inputs -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse inputs.' }
        foreach ($file in $scratchFiles) { Remove-Item -LiteralPath $file.FullName -Force -Confirm:$false }
        Remove-Item -LiteralPath $inputs -Force -Confirm:$false
        $result.cleanup = 'CLEANED; retained logs, TSV and receipt'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        $result.status = 'BLOCKED(cleanup)'
    }
    $result.checkedAt = (Get-Date).ToString('o')
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'receipt.json') -Encoding utf8NoBOM
    Write-Output ("P2-EQUIV-GATE status=" + $result.status + " out=" + $out)
}
if ($result.status -ne 'PASS(offline-equivalence)') { exit 1 }
