#Requires -Version 7.0
param([switch]$Quiet)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$harnessPath = Join-Path $repo 'tests/RealPlayBossPresentationFixture.cs'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$NL = [Environment]::NewLine
$script:checks = 0
$script:failures = New-Object System.Collections.Generic.List[string]
function Check([string]$name, [bool]$ok, [string]$detail) {
    $script:checks++
    if ($ok) { Write-Output ('ok ' + $name + ' | ' + $detail) }
    else { $script:failures.Add($name) | Out-Null; Write-Output ('FAIL ' + $name + ' | ' + $detail) }
}
function Get-Balanced([string]$text, [int]$start) {
    $depth = 0
    for ($p = $start; $p -lt $text.Length; $p++) {
        if ($text[$p] -eq '{') { $depth++ }
        elseif ($text[$p] -eq '}') { $depth--; if ($depth -eq 0) { return $text.Substring($start, $p - $start + 1) } }
    }
    return ''
}
function Get-Method([string]$text, [string]$signature) {
    $i = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($i -lt 0) { return '' }
    $brace = $text.IndexOf('{', $i + $signature.Length)
    if ($brace -lt 0) { return '' }
    return Get-Balanced $text $brace
}
function Test-SnapshotShape([string]$text) {
    $sample = Get-Method $text 'private void BossFixtureSamplePhase(string phase)'
    $publish = Get-Method $text 'private void BossFixturePublishSnapshot(string reason, bool final)'
    $finalAt = $text.IndexOf('BossFixturePublishSnapshot("teardown", true)', [StringComparison]::Ordinal)
    $flowAt = $text.IndexOf('yield return BossFixtureFlow();', [StringComparison]::Ordinal)
    $evidenceAt = $text.IndexOf('BossFixtureEvidence();', [Math]::Max(0, $flowAt), [StringComparison]::Ordinal)
    $doneAt = $text.IndexOf('BossFixtureLogBoth("done role="', [StringComparison]::Ordinal)
    $results = New-Object System.Collections.Generic.List[bool]
    $results.Add(($publish.Length -gt 0))
    $results.Add($sample.Contains('BossFixturePublishSnapshot("sample-phase:"'))
    $results.Add($sample.Contains('BossFixtureSnapshotGate.ShouldPublish('))
    $results.Add($publish.Contains('BossFixtureSnapshotGate.AcceptFinal('))
    $results.Add((($finalAt -ge 0) -and ($finalAt -lt $evidenceAt) -and ($evidenceAt -lt $doneAt)))
    $results.Add((([regex]::Matches($text, 'BossFixturePublishSnapshot\(')).Count -eq 3))
    $results.Add((([regex]::Matches($text, 'BossFixtureLastSnapshotPhase = phase')).Count -eq 1))
    return ,$results
}
$text = [IO.File]::ReadAllText($harnessPath)
$shape = Test-SnapshotShape $text
Check 'publish-site-present' $shape[0] 'single publisher exists'
Check 'phase-anchor-wired' $shape[1] 'sample phase publishes on change'
Check 'phase-dedup-guard' $shape[2] 'consecutive duplicate phase suppressed'
Check 'final-once-guard' $shape[3] 'duplicate final refused'
Check 'order-final-evidence-done' $shape[4] 'final before evidence before done'
$publishBody = Get-Method $text 'private void BossFixturePublishSnapshot(string reason, bool final)'
Check 'bk-alias-same-line' ($publishBody.Contains('BossFixtureLogBoth("BK-" + line)')) 'BK prefix reuses the same produced line'
$doneAt = $text.IndexOf('BossFixtureLogBoth("done role="', [StringComparison]::Ordinal)
$flowAt = $text.IndexOf('yield return BossFixtureFlow();', [StringComparison]::Ordinal)
$evidenceAt = $text.IndexOf('BossFixtureEvidence();', [Math]::Max(0, $flowAt), [StringComparison]::Ordinal)
$evidenceRow = $text.Substring($evidenceAt, [Math]::Min(1400, $text.Length - $evidenceAt))
$doneRow = $text.Substring($doneAt, [Math]::Min(900, $text.Length - $doneAt))
Check 'evidence-carries-finalized' ($evidenceRow.Contains('observerFinalized=') -and $evidenceRow.Contains('teardown=')) 'evidence row carries finalized/teardown'
Check 'done-carries-finalized' ($doneRow.Contains('observerFinalized=') -and $doneRow.Contains('finalSnapshots=')) 'done row carries finalized/finalSnapshots'
$literals = [regex]::Matches($text, 'BossFixtureSamplePhase\("([^"]+)"\)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
Check 'five-phase-anchors' ($literals.Count -ge 5) ('distinct=' + $literals.Count + ' (' + ($literals -join ',') + ')')
$resetAt = $text.IndexOf('BossFixtureSnapshots = 0;', [StringComparison]::Ordinal)
$publishCalls = ([regex]::Matches($text, 'BossFixturePublishSnapshot\(')).Count
$phaseCall = ([regex]::Matches($text, 'BossFixturePublishSnapshot\("sample-phase:"')).Count
$teardownCall = ([regex]::Matches($text, 'BossFixturePublishSnapshot\("teardown", true\)')).Count
Check 'publish-call-sites-exact' (($publishCalls -eq 3) -and ($phaseCall -eq 1) -and ($teardownCall -eq 1)) ('definition+2 calls; total=' + $publishCalls + ' phase=' + $phaseCall + ' teardown=' + $teardownCall)
$lastPhaseWrites = ([regex]::Matches($text, 'BossFixtureLastSnapshotPhase = phase;')).Count
$lastPhaseAll = ([regex]::Matches($text, 'BossFixtureLastSnapshotPhase')).Count
Check 'last-phase-single-writer' ($lastPhaseWrites -eq 1) ('real writer=' + $lastPhaseWrites + ' total mentions=' + $lastPhaseAll)
Check 'counters-reset' (($resetAt -ge 0) -and ($resetAt -lt $doneAt)) 'counters reset before emission'
$gateStart = $text.IndexOf('public static class BossFixtureSnapshotGate', [StringComparison]::Ordinal)
Check 'gate-class-present' ($gateStart -ge 0) 'BossFixtureSnapshotGate exists'
if ($gateStart -ge 0) {
    $slice = Get-Balanced $text ($text.IndexOf('{', $gateStart))
    $sliceText = 'using System;' + $NL + 'public static class BossFixtureSnapshotGate' + $NL + $slice
    $testsLines = @(
        'using System;',
        'public static class SnapshotGateTests',
        '{',
        '    public static int Main()',
        '    {',
        '        string[] phases = new string[] { "a", "a", "a", "b", "b" };',
        '        int published = 0; string last = "";',
        '        for (int i = 0; i < phases.Length; i++)',
        '        {',
        '            if (BossFixtureSnapshotGate.ShouldPublish(phases[i], last)) { published++; last = phases[i]; }',
        '        }',
        '        Console.WriteLine("dedupe-count=" + published);',
        '        if (published != 2) return 1;',
        '        int finals = 0;',
        '        if (BossFixtureSnapshotGate.AcceptFinal(0)) finals++;',
        '        if (BossFixtureSnapshotGate.AcceptFinal(1)) finals++;',
        '        if (BossFixtureSnapshotGate.AcceptFinal(2)) finals++;',
        '        Console.WriteLine("final-published=" + finals);',
        '        if (finals != 1) return 1;',
        '        return 0;',
        '    }',
        '}'
    )
    $work = Join-Path $env:TEMP ('snapshot-gate-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $work -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $work 'slice.cs'), $sliceText, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $work 'tests.cs'), ($testsLines -join $NL), [Text.UTF8Encoding]::new($false))
    $exe = Join-Path $work 'slice.exe'
    $log = & $csc /nologo ('/out:' + $exe) (Join-Path $work 'slice.cs') (Join-Path $work 'tests.cs') 2>&1
    Check 'slice-compiles' (Test-Path -LiteralPath $exe) ('csc: ' + ($log -join ' | '))
    if (Test-Path -LiteralPath $exe) {
        $out = (& $exe 2>&1) -join $NL
        $exit = $LASTEXITCODE
        Check 'dedupe-count-2' ($out.Contains('dedupe-count=2')) $out
        Check 'final-published-once' ($out.Contains('final-published=1')) $out
        Check 'slice-runtime-pass' ($exit -eq 0) ('exit=' + $exit)
    }
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
# Snapshot the positive-check count before the mutation loop so the reported total is decomposable.
$positiveChecks = $script:checks
$mutations = [ordered]@{}
$mutations['phase-publish-removed'] = $text.Replace('            BossFixturePublishSnapshot("sample-phase:" + phase, false);', '')
$mutations['final-publish-removed'] = $text.Replace('BossFixturePublishSnapshot("teardown", true);', '')
$orderPattern = '(BossFixtureEvidence\(\);)(\s*)(BossFixtureLogBoth\("done role=)'
$mutations['third-publish-site'] = $text.Replace('BossFixturePhaseSamples = BossFixturePhaseSamples + 1;', 'BossFixturePublishSnapshot("forged", false);' + $NL + '        BossFixturePhaseSamples = BossFixturePhaseSamples + 1;')
$mutations['order-broken'] = [regex]::new($orderPattern).Replace($text, '$3$2$1', 1)
foreach ($name in $mutations.Keys) {
    $results = Test-SnapshotShape $mutations[$name]
    $red = $results.Contains($false)
    $flags = ($results | ForEach-Object { if ($_) { 'T' } else { 'F' } }) -join ''
    Check ('neg-' + $name + '-turned-red') $red ('assertions=' + $flags)
}
Write-Output 'UNCOVERED(native:9-fixture-not-run) static+compile only; no native window in this batch'
Write-Output 'UNCOVERED(teardown:yield-boundary-exception) an exception thrown between yields makes the iterator finally publish final=true but records teardown=ran (not skipped:exception:<Type>); covering it needs product-side Application.logMessageReceived'
Write-Output 'native-criterion: >=2 distinct SNAPSHOT reason= values in one window (offline gates cannot prove the anchor is wired natively)'
Write-Output 'native-criteria(R32): (1) a final=true SNAPSHOT precedes the done line (2) the done line carries observerFinalized=1 (3) teardown=ran, or a skipped:* value with an explicit reason'
Write-Output 'bounded-teardown: PublishSnapshot currently performs field writes and logging only (no blocking call), and runs inside a synchronous iterator finally, so the <=15s grace cannot be exceeded today; this guarantee lapses the moment any I/O or wait is added inside it, and teardown=timeout must then be introduced'
Write-Output 'UNCOVERED(window-lifetime-below-budget) a short window still makes observedSeconds < budget and windowFull-style gauges MISSING; this batch fixes finalisation emission, not observation length'
if ($script:failures.Count -eq 0) {
    Write-Output ('SNAPSHOT-GATE-PASS checks=' + $script:checks + ' failed=[] neg=' + $mutations.Count + ' (positive=' + $positiveChecks + ' + mutation-driven=' + $mutations.Count + ')')
    exit 0
}
Write-Output ('SNAPSHOT-GATE-FAIL checks=' + $script:checks + ' failed=[' + ($script:failures -join ',') + ']')
exit 1
