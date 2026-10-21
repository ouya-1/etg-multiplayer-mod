#requires -Version 7.0
# #23b Tier1 offline gate: synthetic case-run fixtures + analyzer mutation sensitivity.
# Red-first: when the analyzer is missing this gate exits 1 and never silently passes.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Analyzer = (Join-Path $PSScriptRoot 'analyze_projectile_case_performance.ps1'),
    [switch]$SkipMutations
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Out must be a fresh directory: $Out" }
$null = New-Item -ItemType Directory -Path $Out -Force
$script:checks = 0
$script:failures = [System.Collections.Generic.List[string]]::new()
$inv = [Globalization.CultureInfo]::InvariantCulture

function Check([bool]$ok, [string]$name) { $script:checks++; if (-not $ok) { $script:failures.Add($name) } }
function CheckEqual($actual, $expected, [string]$name, [double]$tol = 0.0001) {
    $ok = $false
    if ($null -eq $actual -and $null -eq $expected) { $ok = $true }
    elseif ($null -ne $actual -and $null -ne $expected) {
        if ($actual -is [string] -or $expected -is [string]) { $ok = ('{0}' -f $actual) -ceq ('{0}' -f $expected) }
        else { try { $ok = [math]::Abs([double]$actual - [double]$expected) -le $tol } catch { $ok = $false } }
    }
    Check $ok ("$name (actual=$actual expected=$expected)")
}
function CheckHasReason($json, [string]$needle, [string]$name) {
    $reasons = @()
    if ($null -ne $json -and $null -ne $json.validity) { $reasons = @($json.validity.reasons) }
    $ok = (@($reasons | Where-Object { ('{0}' -f $_) -eq $needle -or ('{0}' -f $_).StartsWith($needle) }).Count -gt 0)
    Check $ok ("$name (missing $needle in [$($reasons -join ',')])")
}
function Get-NR([double[]]$values, [double]$p) {
    if ($null -eq $values -or $values.Count -eq 0) { return $null }
    $sorted = @($values | Sort-Object)
    $i = [math]::Ceiling($sorted.Count * $p) - 1
    if ($i -lt 0) { $i = 0 }
    if ($i -ge $sorted.Count) { $i = $sorted.Count - 1 }
    return [math]::Round($sorted[$i], 4)
}

function New-Spec([string]$Role) {
    if ($Role -eq 'A') {
        return @{
            role='A'; pre=@(0.9,1.0); tail=@(0.5,0.6); activeValues=(1..30 | ForEach-Object { if ($_ -le 28) { 10.0 } else { 20.0 } }); gcRows=@(20,40)
            preFrames=@(1000,1001); loadFrames=@(1002..1061); tailFrames=@(1062,1063); postFrame=1064
            waveCount=5; overlapTransitions=4; sourceCreated=2560; peakConcurrentBullets=1536
            loadSeconds=0.345; loadPeakCount=512
        }
    }
    return @{
        role='B'; pre=@(1.1,1.2); tail=@(0.7,0.8); activeValues=(1..30 | ForEach-Object { 12.0 }); gcRows=@(25)
        preFrames=@(2000,2001); loadFrames=@(2002..2061); tailFrames=@(2062,2063); postFrame=2064
        waveCount=0; overlapTransitions=0; sourceCreated=0; peakConcurrentBullets=0
        loadSeconds=0.0000763; loadPeakCount=512
    }
}

function New-CaseRun([string]$Root, [string]$Role, [hashtable]$Spec, [hashtable]$Overrides = @{}) {
    $dir = Join-Path $Root $Role
    $null = New-Item -ItemType Directory -Path $dir -Force
    $all = [System.Collections.Generic.List[object]]::new()
    $sec = 0.0
    $gc = 76
    $frameList = @()
    $frameList += $Spec.preFrames
    $frameList += $Spec.loadFrames
    $frameList += $Spec.tailFrames
    $frameList += $Spec.postFrame
    $specs = [System.Collections.Generic.List[object]]::new()
    foreach ($ms in $Spec.pre) { $specs.Add(@{ms=$ms; phase=1; count=0; gc=$false}) }
    for ($i = 0; $i -lt 60; $i++) {
        $isActive = ($i -ge 15 -and $i -lt 45)
        $msValue = if ($isActive) { [double]$Spec.activeValues[$i - 15] } else { 1.0 }
        $countValue = if ($isActive) { 512 } else { 0 }
        $specs.Add(@{ms=$msValue; phase=2; count=$countValue; gc=($Spec.gcRows -contains ($i + 1))})
    }
    foreach ($ms in $Spec.tail) { $specs.Add(@{ms=$ms; phase=3; count=0; gc=$false}) }
    $specs.Add(@{ms=0.4; phase=0; count=0; gc=$false})
    for ($i = 0; $i -lt $specs.Count; $i++) {
        $item = $specs[$i]
        $sec += ([double]$item.ms) / 1000.0
        $start = $gc
        if ($item.gc) { $gc++ }
        $all.Add([pscustomobject]@{ seconds=[math]::Round($sec,4); phase=$item.phase; frameMs=$item.ms; worldProjectiles=$item.count; gc0=$gc; frame=$frameList[$i]; startGc0=$start })
    }
    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add("seconds`tphase`tframeMs`tworldProjectiles`tgc0`tframe`tstartTick`tendTick`tstartPhase`tendPhase`tstartGc0")
    foreach ($r in $all) { $lines.Add(("{0}`t{1}`t{2}`t{3}`t{4}`t{5}`t0`t0`t{6}`t{6}`t{7}" -f $r.seconds,$r.phase,$r.frameMs,$r.worldProjectiles,$r.gc0,$r.frame,$r.phase,$r.startGc0)) }
    Set-Content -LiteralPath (Join-Path $dir 'projectile-case-frames.tsv') -Value $lines -Encoding utf8NoBOM

    $loadMs = @($all | Where-Object { $_.phase -eq 2 } | ForEach-Object { [double]$_.frameMs })
    $loadCounts = @($all | Where-Object { $_.phase -eq 2 } | ForEach-Object { [int]$_.worldProjectiles })
    $case = [ordered]@{
        caseId='enemy-ring'; role=$Role; status='OBSERVED_REVIEW_REQUIRED'; issue=23
        requestedCount=512; requestedTotal=2560; waveMode='script-overlap'
        waveCount=$Spec.waveCount; waveSpacingTicks=90; waveLifetimeTicks=180; overlapTransitions=$Spec.overlapTransitions
        sourceCreated=$Spec.sourceCreated; peakConcurrentBullets=$Spec.peakConcurrentBullets; orderCount=$Spec.sourceCreated
        drained=0; loadDrained=$true; scheduleInterrupted=$false; loadCompleteObserved=$true; loadCompletePending=''
        loadFirstFrame=$Spec.loadFrames[0]; loadLastFrame=$Spec.loadFrames[-1]
        phase2FirstFrame=$Spec.loadFrames[0]; phase2LastFrame=$Spec.loadFrames[-1]
        loadFrames=$loadMs.Count; loadSeconds=$Spec.loadSeconds
        loadP50Ms=(Get-NR $loadMs 0.50); loadP95Ms=(Get-NR $loadMs 0.95); loadP99Ms=(Get-NR $loadMs 0.99)
        loadMaximumMs=($loadMs | Measure-Object -Maximum).Maximum
        loadFramesOver50=@($loadMs | Where-Object { $_ -gt 50 }).Count; loadFramesOver100=@($loadMs | Where-Object { $_ -gt 100 }).Count
        loadPeakCount=($loadCounts | Measure-Object -Maximum).Maximum
        frameObservationDrops=0; collisionAndDamageUnmodified=$true
        arenaRequested=$true; arenaValidated=$true; arenaIdentity='fixture-arena'
    }
    foreach ($key in $Overrides.Keys) { $case[$key] = $Overrides[$key] }
    $case | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $dir 'projectile-case.json') -Encoding utf8NoBOM

    $ft = [System.Collections.Generic.List[string]]::new()
    $ft.Add("seconds`tdeltaMs`tframe`tloading`twallClock`tclockText`tgc0`tgc1`tgc2`theapBytes`theapSizeBytes")
    $msMap = @{}
    foreach ($r in $all) { $msMap[$r.frame] = $r.frameMs }
    $heap = 200000000L
    $first = $all[0].frame
    $last = $all[$all.Count-1].frame
    for ($f = $first; $f -le $last; $f++) {
        $ms = if ($msMap.ContainsKey($f)) { $msMap[$f] } else { 1.0 }
        $ft.Add(("{0}`t{1}`t{2}`tFalse`t`t`t10`t10`t10`t{3}`t{4}" -f (($f-$first)*0.016), $ms, $f, $heap, 400000000))
        $heap += 100000
    }
    Set-Content -LiteralPath (Join-Path $dir 'frame-times.tsv') -Value $ft -Encoding utf8NoBOM
    [ordered]@{ enabled=$true; projectileCase=$true; rows=($ft.Count-1); closeReason='probe-close'; captureProfile='Performance'; dropped=0 } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir 'frame-times-status.json') -Encoding utf8NoBOM
    $collectors = @(
        [ordered]@{ name='projectile-motion-trace'; kind='heavy'; requested=$false; installed=$false; patches=0; patchAudit='not-requested-no-audit'; executed=[ordered]@{rows=0} },
        [ordered]@{ name='stall-probe'; kind='heavy'; requested=$false; installed=$false; patches=0; patchAudit='no-harmony'; executed=[ordered]@{rows=0} }
    )
    [ordered]@{ schema=1; phase='close'; profile='Performance'; profileAllowsMotion=$false; diagnosticOnly=$false; role=$Role; closeReason='probe-close'; collectors=$collectors; violations=@() } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $dir 'capture-profile.json') -Encoding utf8NoBOM
    [ordered]@{ status='PASS'; launched=2; failure=''; installedHash='EAD3F9857DB80A4261DC7B59D75A4361ECF0D3E747F99FF59B258CC2C527A76B' } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Root 'result.json') -Encoding utf8NoBOM
}
function Edit-Json([string]$Path, [scriptblock]$Change) {
    $json = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    & $Change $json
    $json | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $Path -Encoding utf8NoBOM
}
function Invoke-CaseAnalyzer([string]$Run, [string]$AnalysisOut, [string[]]$RoleList = @('A','B'), [switch]$AllowSingle) {
    $callArgs = @{ Run=$Run; Out=$AnalysisOut; Role=$RoleList }
    if ($AllowSingle) { $callArgs.AllowSingleRole = $true }
    & $Analyzer @callArgs | Out-Null
    $exit = $LASTEXITCODE
    $json = $null
    $jp = Join-Path $AnalysisOut 'performance-analysis.json'
    if (Test-Path -LiteralPath $jp) { try { $json = Get-Content -LiteralPath $jp -Raw | ConvertFrom-Json } catch { $json = $null } }
    return [pscustomobject]@{ Exit=$exit; Json=$json }
}
function New-Fixture([string]$Name, [hashtable]$OverridesA = @{}, [hashtable]$OverridesB = @{}) {
    $root = Join-Path $Out ("fixtures/" + $Name)
    $null = New-Item -ItemType Directory -Path $root -Force
    New-CaseRun $root 'A' (New-Spec 'A') $OverridesA
    New-CaseRun $root 'B' (New-Spec 'B') $OverridesB
    return $root
}

# red-0
if (-not (Test-Path -LiteralPath $Analyzer -PathType Leaf)) {
    Check $false 'analyzer-missing'
    $script:failures | ForEach-Object { Write-Output ('FAIL ' + $_) }
    Write-Output ("CHECKS {0} failures {1}" -f $script:checks, $script:failures.Count)
    [ordered]@{ schema=1; checks=$script:checks; failures=@($script:failures); analyzerMissing=$true } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'gate-result.json') -Encoding utf8NoBOM
    exit 1
}

$cases = [System.Collections.Generic.List[object]]::new()
# G01 positive
$root = New-Fixture 'g01-valid'
$res = Invoke-CaseAnalyzer $root (Join-Path $Out 'analysis/g01')
CheckEqual $res.Exit 0 'g01 exit'
CheckEqual $res.Json.validity.verdict 'VALID' 'g01 validity'
CheckEqual @($res.Json.validity.reasons).Count 0 'g01 reasons'
CheckEqual $res.Json.rolesMetrics.A.windows.load.n 60 'g01 A load n'
CheckEqual $res.Json.rolesMetrics.A.windows.activeLoad.n 30 'g01 A active n'
CheckEqual $res.Json.rolesMetrics.A.windows.idleLoad.n 30 'g01 A idle n'
CheckEqual $res.Json.rolesMetrics.A.windows.tail.n 2 'g01 A tail n'
CheckEqual $res.Json.rolesMetrics.A.windows.activeLoad.nonGc.p99 20 'g01 A active nonGc p99'
CheckEqual $res.Json.rolesMetrics.B.windows.activeLoad.nonGc.p99 12 'g01 B active nonGc p99'
CheckEqual $res.Json.rolesMetrics.A.windows.activeLoad.gcFrames 2 'g01 A active gc frames'
CheckEqual $res.Json.rolesMetrics.B.windows.activeLoad.gcFrames 1 'g01 B active gc frames'
CheckEqual $res.Json.comparison.nonGcP99Delta -8 'g01 p99 delta'
CheckEqual $res.Json.comparison.clientOnlyNonGcOver100 0 'g01 clientOnly100'
CheckEqual $res.Json.comparison.finding 'NO_CLIENT_ONLY_NONGC_LONG_FRAMES_IN_WINDOW' 'g01 finding'
CheckEqual $res.Json.comparison.windowDeltas.A.activeLoadP99MinusIdleLoadP99 19 'g01 A delta'
CheckEqual $res.Json.rolesMetrics.B.windows.load.loadSecondsEvidence $null 'g01 B loadSeconds null'
CheckEqual $res.Json.rolesMetrics.A.excludedPostCaseRows 1 'g01 phase0 excluded'
$cases.Add([ordered]@{ name='g01-valid'; expected='exit0'; exit=$res.Exit })

$negatives = @(
    @{ name='g02-case-json-missing'; role='B'; action='remove-case-json'; reason='case-json-missing:B' },
    @{ name='g03-frames-missing'; role='A'; action='remove-frames'; reason='case-frames-missing:A' },
    @{ name='g04-frames-header-only'; role='A'; action='header-only'; reason='case-frames-header-only:A' },
    @{ name='g05-missing-column'; role='A'; action='drop-column'; reason='case-frames-missing-column:A:startGc0' },
    @{ name='g06-invalid-number'; role='A'; action='nan'; reason='case-frames-invalid-number:A:row7' },
    @{ name='g07-gc-regress'; role='A'; action='gc-regress'; reason='case-frames-gc-counter-regressed:A:row5' },
    @{ name='g09-wavecount'; role='A'; action='wave4'; reason='load-waves-incomplete:A' },
    @{ name='g11-peak'; role='A'; action='peak256'; reason='load-peak-below-wave:A' },
    @{ name='g12-complete'; role='B'; action='complete-false'; reason='load-complete-not-observed:B' },
    @{ name='g15-mismatch'; role='A'; action='p99-tamper'; reason='evidence-tsv-mismatch:A:loadP99Ms' },
    @{ name='g16-capture'; role='B'; action='capture-motion'; reason='capture-profile-not-performance:B' },
    @{ name='g19-status'; role='A'; action='status-off'; reason='frame-table-not-requested:A' },
    @{ name='g31-gap'; role='A'; action='frame-gap'; reason='frame-gaps:A' }
)
foreach ($case in $negatives) {
    $root = New-Fixture $case.name
    $rd = Join-Path $root $case.role
    switch ($case.action) {
        'remove-case-json' { Remove-Item -LiteralPath (Join-Path $rd 'projectile-case.json') }
        'remove-frames' { Remove-Item -LiteralPath (Join-Path $rd 'projectile-case-frames.tsv') }
        'header-only' { $l = @(Get-Content -LiteralPath (Join-Path $rd 'projectile-case-frames.tsv')); Set-Content -LiteralPath (Join-Path $rd 'projectile-case-frames.tsv') -Value $l[0] -Encoding utf8NoBOM }
        'drop-column' {
            $l = @(Get-Content -LiteralPath (Join-Path $rd 'projectile-case-frames.tsv'))
            $kept = @()
            foreach ($line in $l) { $kept += (($line -split "`t")[0..9] -join "`t") }
            Set-Content -LiteralPath (Join-Path $rd 'projectile-case-frames.tsv') -Value $kept -Encoding utf8NoBOM
        }
        'nan' {
            $l = @(Get-Content -LiteralPath (Join-Path $rd 'projectile-case-frames.tsv'))
            $p = @($l[7] -split "`t"); $p[2] = 'not-a-number'; $l[7] = ($p -join "`t")
            Set-Content -LiteralPath (Join-Path $rd 'projectile-case-frames.tsv') -Value $l -Encoding utf8NoBOM
        }
        'gc-regress' {
            $l = @(Get-Content -LiteralPath (Join-Path $rd 'projectile-case-frames.tsv'))
            $p = @($l[5] -split "`t"); $p[4] = [string]([int]$p[10] - 1); $l[5] = ($p -join "`t")
            Set-Content -LiteralPath (Join-Path $rd 'projectile-case-frames.tsv') -Value $l -Encoding utf8NoBOM
        }
        'wave4' { Edit-Json (Join-Path $rd 'projectile-case.json') { param($j) $j.waveCount = 4 } }
        'peak256' { Edit-Json (Join-Path $rd 'projectile-case.json') { param($j) $j.peakConcurrentBullets = 256 } }
        'complete-false' { Edit-Json (Join-Path $rd 'projectile-case.json') { param($j) $j.loadCompleteObserved = $false } }
        'p99-tamper' { Edit-Json (Join-Path $rd 'projectile-case.json') { param($j) $j.loadP99Ms = [double]$j.loadP99Ms + 0.5 } }
        'capture-motion' { Edit-Json (Join-Path $rd 'capture-profile.json') { param($j) $j.profile = 'Motion'; $j.diagnosticOnly = $true } }
        'status-off' { Edit-Json (Join-Path $rd 'frame-times-status.json') { param($j) $j.enabled = $false } }
        'frame-gap' {
            $l = @(Get-Content -LiteralPath (Join-Path $rd 'frame-times.tsv'))
            $kept = @($l[0]); for ($i=1; $i -lt $l.Count; $i++) { if ($i -ne 8) { $kept += $l[$i] } }
            Set-Content -LiteralPath (Join-Path $rd 'frame-times.tsv') -Value $kept -Encoding utf8NoBOM
        }
    }
    $res = Invoke-CaseAnalyzer $root (Join-Path $Out ('analysis/' + $case.name))
    CheckEqual $res.Exit 2 ($case.name + ' exit')
    CheckHasReason $res.Json $case.reason ($case.name + ' reason')
    $cases.Add([ordered]@{ name=$case.name; expected='exit2'; reason=$case.reason; exit=$res.Exit })
}

# single role
$root = New-Fixture 'g23-single'
$res = Invoke-CaseAnalyzer $root (Join-Path $Out 'analysis/g23') -RoleList @('A') -AllowSingle
CheckEqual $res.Exit 0 'g23 exit'
CheckEqual $res.Json.comparison.status 'SINGLE_ROLE' 'g23 comparison'
$cases.Add([ordered]@{ name='g23-single'; expected='exit0'; exit=$res.Exit })
# g34: transient result.json (empty then restored) must not crash; retry must be visible
$root = New-Fixture 'g34-retry'
$rp = Join-Path $root 'result.json'
Set-Content -LiteralPath $rp -Value '' -Encoding utf8NoBOM
$sw = [Diagnostics.Stopwatch]::StartNew()
$res = Invoke-CaseAnalyzer $root (Join-Path $Out 'analysis/g34-empty')
$sw.Stop()
CheckEqual $res.Exit 2 'g34 empty exit'
CheckHasReason $res.Json 'result-json-missing' 'g34 empty reason'
Check ($sw.ElapsedMilliseconds -ge 300) ('g34 retry waited (actual=' + $sw.ElapsedMilliseconds + 'ms)')
[ordered]@{ status='PASS'; launched=2; failure=''; installedHash='EAD3F9857DB80A4261DC7B59D75A4361ECF0D3E747F99FF59B258CC2C527A76B' } | ConvertTo-Json | Set-Content -LiteralPath $rp -Encoding utf8NoBOM
$res2 = Invoke-CaseAnalyzer $root (Join-Path $Out 'analysis/g34-restored')
CheckEqual $res2.Exit 0 'g34 restored exit'
$cases.Add([ordered]@{ name='g34-retry'; expected='exit2-then-exit0'; exit=$res2.Exit })


$mutantResults = @()
if (-not $SkipMutations) {
    $text = Get-Content -LiteralPath $Analyzer -Raw
    $mutants = @(
        @{ name='m1-gc-criterion'; from='([double]$_.gc0 - [double]$_.startGc0) -gt 0'; to='$false' },
        @{ name='m2-percentile'; from='$sorted = @($values | Sort-Object)'; to='$sorted = @($values | Sort-Object -Descending)' },
        @{ name='m3-wavecheck'; from='([int]$Json.waveCount -ne $wavesExpected)'; to='$false' },
        @{ name='m4-nongc-empty'; from='$nonGc = @($list | Where-Object { ([double]$_.gc0 - [double]$_.startGc0) -le 0 })'; to='$nonGc = @($list | Where-Object { $false })' },
        @{ name='m5-peakcheck'; from='([int]$Json.peakConcurrentBullets -lt $requiredCount)'; to='$false' }
    )
    foreach ($mutant in $mutants) {
        $hit = $text.Contains($mutant.from)
        Check $hit ('mutant-hit:' + $mutant.name)
        if (-not $hit) { continue }
        $mdir = Join-Path $Out ('mutants/' + $mutant.name)
        $null = New-Item -ItemType Directory -Path $mdir -Force
        $mpath = Join-Path $mdir 'analyze_projectile_case_performance.ps1'
        Set-Content -LiteralPath $mpath -Value ($text.Replace($mutant.from, $mutant.to)) -Encoding utf8NoBOM
        $mout = Join-Path $Out ('mutant-gate/' + $mutant.name)
        & $PSCommandPath -Out $mout -Analyzer $mpath -SkipMutations | Out-Null
        $mexit = $LASTEXITCODE
        CheckEqual $mexit 1 ('mutant-gate-fails:' + $mutant.name)
        $mutantResults += [ordered]@{ name=$mutant.name; gateExit=$mexit }
    }
}

$script:failures | ForEach-Object { Write-Output ('FAIL ' + $_) }
[ordered]@{
    schema=1; checks=$script:checks; failures=@($script:failures); cases=$cases; mutants=$mutantResults
    analyzerSha256=(Get-FileHash -LiteralPath $Analyzer -Algorithm SHA256).Hash
    gateSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'gate-result.json') -Encoding utf8NoBOM
Write-Output ("CHECKS {0} failures {1}" -f $script:checks, $script:failures.Count)
if ($script:failures.Count -gt 0) { exit 1 }
exit 0
