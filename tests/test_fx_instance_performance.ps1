#requires -Version 7.0
# #23c FX instance small test + offline gate.
#   -Case <id> -Run <dir> -Out <dir>   analyse one frozen native instance run (independent per-case result)
#   -Gate -Out <dir> [-SkipMutations]  offline synthetic fixtures + per-criterion negative controls + mutants
#   -Native -Case <id> -Out <dir> ...  fixed-tier native entry for the two admitted slots (never launched here)
# Red-first: when the analyzer is missing the gate exits 1 and never silently passes.
[CmdletBinding(DefaultParameterSetName = 'Analysis')]
param(
    [Parameter(ParameterSetName = 'Analysis', Mandatory = $true)][Parameter(ParameterSetName = 'Native', Mandatory = $true)][ValidateSet('black-hole-base-field','helicopter-lightning-chain','raiden-multitarget-beam','trail-zone-delayed-hit','tachyon-endpoint-reverse')][string]$Case,
    [Parameter(ParameterSetName = 'Analysis', Mandatory = $true)][string]$Run,
    [Parameter(ParameterSetName = 'Gate', Mandatory = $true)][switch]$Gate,
    [Parameter(ParameterSetName = 'Native', Mandatory = $true)][switch]$Native,
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Analyzer = (Join-Path $PSScriptRoot 'analyze_fx_instance_performance.ps1'),
    [switch]$SkipMutations,
    [string[]]$Role = @('A','B'),
    [switch]$AllowSingleRole,
    [ValidateSet('smoke','evidence')][string]$Mode = 'smoke',
    [string]$ExpectedProductSha256 = '',
    [string]$ProductPath,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$inv = [Globalization.CultureInfo]::InvariantCulture
$tab = [string][char]9
$Out = [IO.Path]::GetFullPath($Out)
$fixtureHash = '9C2A8FB0' + ('A' * 56)

$nativePlan = @{
    'black-hole-base-field' = @{
        admitted = $true
        arguments = @('-ProjectileInstance','black-hole-base-field','-ProjectileInstanceArena','-ProjectileCount','12','-ProjectileSeconds','40','-ProjectileObservation','Performance','-ProjectileFrameRate','60','-ProbeProfile','Performance','-CameraView','native','-ClockSource','product','-RoleCount','2','-DifferentCharacters','-GraphicsBackend','native','-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds','420')
    }
    'helicopter-lightning-chain' = @{
        admitted = $true
        arguments = @('-ProjectileInstance','helicopter-lightning-chain','-ProjectileInstanceArena','-ProjectileCount','8','-ProjectileSeconds','25','-ProjectileObservation','Performance','-ProjectileFrameRate','60','-ProbeProfile','Performance','-CameraView','room','-ClockSource','product','-RoleCount','2','-DifferentCharacters','-GraphicsBackend','native','-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds','420')
    }
}

if ($PSCmdlet.ParameterSetName -eq 'Native') {
    if (-not $nativePlan.ContainsKey($Case) -or $nativePlan[$Case].admitted -ne $true) { throw ('native entry not admitted this round for case: ' + $Case) }
    if ([string]::IsNullOrEmpty($ProductPath)) { throw 'native entry requires -ProductPath' }
    if (Test-Path -LiteralPath $Out) { throw 'output directory must not exist; the runner requires a fresh build child' }
    $productFull = (Resolve-Path -LiteralPath $ProductPath).Path
    $runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
    $planPath = $Out + '.native-plan.json'
    $planDir = Split-Path -Parent $planPath
    if (-not [string]::IsNullOrEmpty($planDir) -and -not (Test-Path -LiteralPath $planDir)) { $null = New-Item -ItemType Directory -Path $planDir -Force }
    $plan = [ordered]@{ case=$Case; productPath=$productFull; productSha256=(Get-FileHash -LiteralPath $productFull -Algorithm SHA256).Hash
        runner=$runner; runnerSha256=(Get-FileHash -LiteralPath $runner -Algorithm SHA256).Hash; outputDirectory=$Out
        arguments=@($nativePlan[$Case].arguments); probeProfile='Performance'; dryRun=[bool]$DryRun }
    $plan | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $planPath -Encoding utf8NoBOM
    if ($DryRun) { Write-Output ('FX-NATIVE-PLAN ' + $Case + ' arguments=' + (($plan.arguments) -join ' ') + ' out=' + $Out); exit 0 }
    if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game process; nothing launched.' }
    $pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
    $launch = @('-NoProfile','-File',$runner,'-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$productFull,'-OutputDirectory',$Out) + $plan.arguments
    & $pwsh @launch
    exit $LASTEXITCODE
}

if ($PSCmdlet.ParameterSetName -eq 'Analysis') {
    $null = New-Item -ItemType Directory -Path $Out -Force
    $call = @{ Case=$Case; Run=$Run; Out=$Out; Role=$Role; Mode=$Mode; ExpectedProductSha256=$ExpectedProductSha256 }
    if ($AllowSingleRole) { $call.AllowSingleRole = $true }
    & $Analyzer @call | Out-Null
    $exit = $LASTEXITCODE
    $jsonPath = Join-Path $Out ('performance-analysis-' + $Case + '.json')
    $json = if (Test-Path -LiteralPath $jsonPath) { Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json } else { $null }
    $verdict = if ($null -ne $json) { [string]$json.verdict } else { 'NO-RESULT' }
    [ordered]@{ schema=1; mode='analysis'; case=$Case; run=$Run; exit=$exit; verdict=$verdict; identityMode=$Mode
        reasons=$(if ($null -ne $json) { @($json.reasons) } else { @() })
        uncovered=$(if ($null -ne $json) { @($json.uncovered) } else { @() })
        declaredUncovered=$(if ($null -ne $json) { @($json.declaredUncovered) } else { @() })
        analyzerSha256=$(Get-FileHash -LiteralPath $Analyzer -Algorithm SHA256).Hash
        performanceJson=$jsonPath; trajectoryJson=(Join-Path $Out ('trajectory-analysis-' + $Case + '.json')) } |
        ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $Out ('case-result-' + $Case + '.json')) -Encoding utf8NoBOM
    Write-Output ('FX-CASE ' + $verdict + ' case=' + $Case + ' exit=' + $exit)
    exit $exit
}

# ---------------- gate ----------------
$null = New-Item -ItemType Directory -Path $Out -Force
$script:checks = 0
$script:failures = [System.Collections.Generic.List[string]]::new()
$script:cases = [System.Collections.Generic.List[object]]::new()
function Check([bool]$Ok, [string]$Name) { $script:checks++; if (-not $Ok) { $script:failures.Add($Name) } }
function CheckEqual($Actual, $Expected, [string]$Name) {
    $ok = $false
    if ($null -eq $Actual -and $null -eq $Expected) { $ok = $true }
    elseif ($null -ne $Actual -and $null -ne $Expected) {
        if ($Actual -is [string] -or $Expected -is [string]) { $ok = ('{0}' -f $Actual) -ceq ('{0}' -f $Expected) }
        else { try { $ok = [math]::Abs([double]$Actual - [double]$Expected) -le 0.000001 } catch { $ok = $false } }
    }
    Check $ok ("$Name (actual=$Actual expected=$Expected)")
}
function CheckCode($Json, [string]$Code, [string]$Name) {
    $found = $false
    if ($null -ne $Json) { foreach ($reason in @($Json.reasons)) { if ([string]$reason.code -eq $Code) { $found = $true } } }
    Check $found ("$Name (missing code $Code)")
}
function CheckUncovered($Json, [string]$Code, [string]$Name) {
    $found = $false
    if ($null -ne $Json) { foreach ($item in @($Json.uncovered)) { if (([string]$item).StartsWith($Code)) { $found = $true } } }
    Check $found ("$Name (missing uncovered $Code)")
}
function CheckDeclared($Json, [string]$Code, [string]$Name) {
    $found = $false
    if ($null -ne $Json) { foreach ($item in @($Json.declaredUncovered)) { if (([string]$item).StartsWith($Code)) { $found = $true } } }
    Check $found ("$Name (missing declared $Code)")
}
function CheckNote($Json, [string]$Needle, [string]$Name) {
    $found = $false
    if ($null -ne $Json) { foreach ($item in @($Json.notes)) { if (([string]$item).StartsWith($Needle)) { $found = $true } } }
    Check $found ("$Name (missing note $Needle)")
}
function Get-NR([double[]]$Values, [double]$P) {
    if ($null -eq $Values -or $Values.Count -eq 0) { return $null }
    $sorted = @($Values | Sort-Object)
    $index = [math]::Ceiling($sorted.Count * $P) - 1
    if ($index -lt 0) { $index = 0 }
    if ($index -ge $sorted.Count) { $index = $sorted.Count - 1 }
    return [math]::Round($sorted[$index], 4)
}
function Get-CrossName([string]$CaseId) {
    switch ($CaseId) {
        'black-hole-base-field' { return 'blackhole-frames.tsv' }
        'helicopter-lightning-chain' { return 'helicopter-lightning-frames.tsv' }
        'raiden-multitarget-beam' { return 'raiden-beam-frames.tsv' }
        'trail-zone-delayed-hit' { return 'trail-zone-frames.tsv' }
        'tachyon-endpoint-reverse' { return 'tachyon-frames.tsv' }
    }
    throw ('unknown case ' + $CaseId)
}
function Invoke-Analyzer([string]$Root, [string]$CaseId, [string]$AnalysisOut, [string[]]$RoleList = @('A','B'), [string]$AnalysisMode = 'smoke', [string]$ExpectedSha = '') {
    $call = @{ Case=$CaseId; Run=$Root; Out=$AnalysisOut; Role=$RoleList; Mode=$AnalysisMode; ExpectedProductSha256=$ExpectedSha }
    & $Analyzer @call | Out-Null
    $exit = $LASTEXITCODE
    $jsonPath = Join-Path $AnalysisOut ('performance-analysis-' + $CaseId + '.json')
    $json = if (Test-Path -LiteralPath $jsonPath) { try { Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json } catch { $null } } else { $null }
    return [pscustomobject]@{ Exit=$exit; Json=$json }
}

function New-FixtureRole([string]$Root, [string]$CaseId, [string]$RoleName, [hashtable]$Spec) {
    $dir = Join-Path $Root $RoleName
    $null = New-Item -ItemType Directory -Path $dir -Force
    $preCount = [int]$Spec.preCount; $loadCount = [int]$Spec.loadCount; $tailCount = [int]$Spec.tailCount
    $preGc = @($Spec.preGc); $loadGc = @($Spec.loadGc); $tailGc = @($Spec.tailGc)
    $baseMs = [double]$Spec.msBase
    $loadSpike = if ($Spec.ContainsKey('loadSpikeMs') -and $null -ne $Spec.loadSpikeMs) { [double]$Spec.loadSpikeMs } else { $null }
    $crossRows = [System.Collections.Generic.List[object]]::new()
    $seconds = 35.73
    $frame = 2000
    $phase = 1
    $indexInPhase = 0
    $total = $preCount + $loadCount + $tailCount
    for ($i = 0; $i -lt $total; $i++) {
        if ($i -eq $preCount) { $phase = 2; $indexInPhase = 0 }
        if ($i -eq ($preCount + $loadCount)) { $phase = 3; $indexInPhase = 0 }
        $ms = $baseMs
        if ($phase -eq 2 -and $null -ne $loadSpike -and ($indexInPhase % 100) -eq 0) { $ms = $loadSpike }
        $crossRows.Add([pscustomobject]@{ frame=$frame; phase=$phase; seconds=$seconds; frameMs=[math]::Round($ms, 4); indexInPhase=$indexInPhase })
        $seconds = $seconds + ($ms / 1000.0)
        $frame++; $indexInPhase++
    }
    $gcByIndex = @{}
    foreach ($i in $preGc) { $gcByIndex[[int]$i] = 1 }
    foreach ($i in $loadGc) { $gcByIndex[$preCount + [int]$i] = 1 }
    foreach ($i in $tailGc) { $gcByIndex[$preCount + $loadCount + [int]$i] = 1 }
    $activeIndexes = if ($Spec.ContainsKey('crossActiveIndexes')) { @($Spec.crossActiveIndexes) } else { @() }
    $crossLines = [System.Collections.Generic.List[string]]::new()
    $crossLines.Add(('seconds' + $tab + 'phase' + $tab + 'frameMs' + $tab + 'worldProjectiles' + $tab + 'gc0' + $tab + 'frame' + $tab + 'startTick' + $tab + 'endTick'))
    $gc = [long]$Spec.baseGc
    for ($i = 0; $i -lt $crossRows.Count; $i++) {
        if ($gcByIndex.ContainsKey($i)) { $gc++ }
        $row = $crossRows[$i]
        $wp = if ($row.phase -eq 2 -and ($activeIndexes -contains $row.indexInPhase)) { 3 } else { 0 }
        $crossLines.Add(('{0:F7}' -f $row.seconds) + $tab + $row.phase + $tab + ('{0:F4}' -f $row.frameMs) + $tab + $wp + $tab + $gc + $tab + $row.frame + $tab + '0' + $tab + '0')
    }
    if ($Spec.ContainsKey('dropCrossRow') -and [bool]$Spec.dropCrossRow) { $crossLines.RemoveAt([int][math]::Floor($crossLines.Count / 2)) }
    Set-Content -LiteralPath (Join-Path $dir (Get-CrossName $CaseId)) -Value $crossLines -Encoding utf8NoBOM
    $ftLines = [System.Collections.Generic.List[string]]::new()
    $ftLines.Add(('seconds' + $tab + 'deltaMs' + $tab + 'frame' + $tab + 'loading' + $tab + 'wallClock' + $tab + 'clockText' + $tab + 'gc0' + $tab + 'gc1' + $tab + 'gc2' + $tab + 'heapBytes' + $tab + 'heapSizeBytes'))
    $analysisIndex = @{}
    for ($i = 0; $i -lt $crossRows.Count; $i++) { $analysisIndex[$crossRows[$i].frame] = $i }
    $currentGc = [long]$Spec.baseGc
    $heap = 200000000.0
    $first = $crossRows[0].frame
    $last = $crossRows[$crossRows.Count-1].frame
    for ($f = ($first - 100); $f -le ($last + 50); $f++) {
        if ($analysisIndex.ContainsKey($f)) {
            $idx = $analysisIndex[$f]
            if ($gcByIndex.ContainsKey($idx)) { $currentGc++ }
            $row = $crossRows[$idx]
            $delta = [math]::Round($row.frameMs, 3)
            $sec = $row.seconds
        } else {
            $delta = 1.0
            $sec = 0.5 + (($f - $first) * 0.016)
        }
        if ($Spec.ContainsKey('gcRegressFrame') -and $null -ne $Spec.gcRegressFrame -and $f -eq [int]$Spec.gcRegressFrame) { $currentGc = $currentGc - 2 }
        $ftLines.Add(('{0:F4}' -f $sec) + $tab + ('{0:F3}' -f $delta) + $tab + $f + $tab + 'False' + $tab + '2026-10-22T00:00:00.0000000+08:00' + $tab + '00:00:00.000' + $tab + $currentGc + $tab + $currentGc + $tab + $currentGc + $tab + [long]$heap + $tab + '400000000')
        $heap = $heap + 100000.0
    }
    if ($Spec.ContainsKey('dropFrameTimesRows') -and [int]$Spec.dropFrameTimesRows -gt 0) {
        $drop = [int]$Spec.dropFrameTimesRows
        $kept = [System.Collections.Generic.List[string]]::new()
        $kept.Add($ftLines[0])
        for ($i = 1; $i -lt $ftLines.Count; $i++) { if ($i -ne $drop) { $kept.Add($ftLines[$i]) } }
        $ftLines = $kept
    }
    Set-Content -LiteralPath (Join-Path $dir 'frame-times.tsv') -Value $ftLines -Encoding utf8NoBOM
    [ordered]@{ enabled=$true; projectileCase=$false; rows=($ftLines.Count-1); closeReason='probe-close'; dropped=0; captureProfile='Performance' } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir 'frame-times-status.json') -Encoding utf8NoBOM
    $crossMs = @($crossRows | Where-Object { $_.phase -eq 2 } | ForEach-Object { [double]$_.frameMs })
    $sortedMs = @($crossMs | Sort-Object)
    $loadGcFirst = [long]$Spec.baseGc
    $loadGcLast = $loadGcFirst
    for ($i = 0; $i -lt $loadCount; $i++) { if ($gcByIndex.ContainsKey($preCount + $i)) { $loadGcLast++ } }
    $instance = [ordered]@{
        schema=1; issue=0; instanceId=$CaseId; projectileId=$CaseId; role=$RoleName
        validated=$true; passed=$true; status='NATIVE_OBSERVED_REVIEW_REQUIRED'; measurement='Performance'
        requestedCount=12; requestedIncoming=48; requestedDebris=32; requestedSeconds=40
        created=$(if ($RoleName -eq 'A') { 12 } else { 0 }); incomingSpawned=$(if ($RoleName -eq 'A') { 48 } else { 0 })
        debrisSpawned=$(if ($RoleName -eq 'A') { 32 } else { 0 }); peakAlive=3
        checks=@([ordered]@{ name='fixture-check'; passed=$true })
        rowDrops=0; frameDrops=[int]$(if ($Spec.ContainsKey('frameDrops')) { $Spec.frameDrops } else { 0 })
        frames=$crossMs.Count
        p50Ms=(Get-NR $crossMs 0.50); p95Ms=(Get-NR $crossMs 0.95); p99Ms=(Get-NR $crossMs 0.99)
        maximumMs=$(if ($sortedMs.Count -gt 0) { [math]::Round($sortedMs[$sortedMs.Count-1], 4) } else { 0 })
        framesOver50=@($crossMs | Where-Object { $_ -gt 50 }).Count
        framesOver100=@($crossMs | Where-Object { $_ -gt 100 }).Count
        gc0=($loadGcLast - $loadGcFirst)
        sampleSeconds=39.9; loadSeconds=44.0
        fixtureHealth=1000; collisionAndDamageUnmodified=$true; nativeEffectsUnmodified=$true; notCovered=@()
    }
    if ($Spec.ContainsKey('tamperDriverP99') -and $null -ne $Spec.tamperDriverP99) { $instance.p99Ms = [double]$instance.p99Ms + [double]$Spec.tamperDriverP99 }
    $instance | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $dir 'projectile-instance.json') -Encoding utf8NoBOM
    $captureProfileName = if ($Spec.ContainsKey('profile')) { [string]$Spec.profile } else { 'Performance' }
    [ordered]@{ schema=1; phase='close'; profile=$captureProfileName; profileSource='argv'; profileExplicit=$true; profileAllowsMotion=$false
        profileDisposition='light'; diagnosticOnly=$false; role=$RoleName
        mode=[ordered]@{ projectileCase=$null; projectileInstance=$CaseId; floorProgression=$false; fullRun=$false; combat=$false }
        frameTable=[ordered]@{ kind='light'; allowed=$true; requested=$true; requestedBy='argv:-etgm-frame-times'; rows=($ftLines.Count-1); enabled=$true }
        collectors=@(); violations=@(); closeReason='probe-close' } |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $dir 'capture-profile.json') -Encoding utf8NoBOM
    if ($Spec.ContainsKey('removeCaptureProfile') -and [bool]$Spec.removeCaptureProfile) { Remove-Item -LiteralPath (Join-Path $dir 'capture-profile.json') }
    if ($CaseId -eq 'black-hole-base-field' -and -not ($Spec.ContainsKey('removeLoadTable') -and [bool]$Spec.removeLoadTable)) {
        $loadLines = [System.Collections.Generic.List[string]]::new()
        $loadLines.Add(('seconds' + $tab + 'rigidbodies' + $tab + 'debris' + $tab + 'fields' + $tab + 'incoming' + $tab + 'worldProjectiles'))
        $fieldsRows = if ($Spec.ContainsKey('fieldsRows')) { [int]$Spec.fieldsRows } else { [int][math]::Floor($loadCount * 0.8) }
        $nfiRows = if ($Spec.ContainsKey('nfiRows')) { [int]$Spec.nfiRows } else { [int][math]::Floor($loadCount * 0.1) }
        $debrisProfile = if ($Spec.ContainsKey('debrisProfile')) { [string]$Spec.debrisProfile } else { 'simple' }
        $loadSeconds = 0.001682281
        $crossLoadRows = @($crossRows | Where-Object { $_.phase -eq 2 })
        for ($i = 0; $i -lt $loadCount; $i++) {
            $fields = 0; $incoming = 0; $debris = 0
            if ($RoleName -eq 'A') {
                if ($i -lt $fieldsRows) { $fields = 1; $incoming = 2 }
                if ($i -ge $fieldsRows -and $i -lt ($fieldsRows + $nfiRows)) { $debris = 32 }
                if ($debrisProfile -eq 'realBh') {
                    if ($i -eq 0) { $debris = 33 }
                    elseif ($i -ge 1 -and $i -le 312) { $debris = 6 }
                    elseif ($i -ge 313 -and $i -le 330) { $debris = 10 }
                } elseif ($i -eq 5) { $debris = 33 }
            }
            $wp = if (($i % 16) -eq 0) { 4 } else { 0 }
            $loadLines.Add(('{0:F9}' -f $loadSeconds) + $tab + '35' + $tab + $debris + $tab + $fields + $tab + $incoming + $tab + $wp)
            $loadSeconds = $loadSeconds + ($crossLoadRows[$i].frameMs / 1000.0)
        }
        if ($Spec.ContainsKey('loadDropRow') -and [bool]$Spec.loadDropRow) { $loadLines.RemoveAt(5) }
        if ($Spec.ContainsKey('loadInsertRow') -and [bool]$Spec.loadInsertRow) { $loadLines.Insert(5, ('{0:F9}' -f 0.02) + $tab + '35' + $tab + '0' + $tab + '1' + $tab + '2' + $tab + '0') }
        Set-Content -LiteralPath (Join-Path $dir 'blackhole-load.tsv') -Value $loadLines -Encoding utf8NoBOM
    }
    if ($Spec.ContainsKey('removeCross') -and [bool]$Spec.removeCross) { Remove-Item -LiteralPath (Join-Path $dir (Get-CrossName $CaseId)) }
    if ($Spec.ContainsKey('dropCrossColumn') -and [bool]$Spec.dropCrossColumn) {
        $crossPath = Join-Path $dir (Get-CrossName $CaseId)
        $content = @(Get-Content -LiteralPath $crossPath)
        $kept = [System.Collections.Generic.List[string]]::new()
        foreach ($line in $content) { $parts = @($line -split $tab); $kept.Add((($parts[0..2] + $parts[4..7]) -join $tab)) }
        Set-Content -LiteralPath $crossPath -Value $kept -Encoding utf8NoBOM
    }
    if ($Spec.ContainsKey('removeFrameTimes') -and [bool]$Spec.removeFrameTimes) { Remove-Item -LiteralPath (Join-Path $dir 'frame-times.tsv') }
    if ($Spec.ContainsKey('removeInstanceJson') -and [bool]$Spec.removeInstanceJson) { Remove-Item -LiteralPath (Join-Path $dir 'projectile-instance.json') }
    if ($Spec.ContainsKey('phase2Drop') -and [bool]$Spec.phase2Drop) {
        $crossPath = Join-Path $dir (Get-CrossName $CaseId)
        $content = @(Get-Content -LiteralPath $crossPath)
        $kept = [System.Collections.Generic.List[string]]::new()
        $kept.Add($content[0])
        for ($i = 1; $i -lt $content.Count; $i++) { $parts = @($content[$i] -split $tab); if ($parts[1] -ne '2') { $kept.Add($content[$i]) } }
        Set-Content -LiteralPath $crossPath -Value $kept -Encoding utf8NoBOM
    }
}

function New-FixtureRun([string]$Root, [string]$CaseId, [hashtable]$OverridesA = @{}, [hashtable]$OverridesB = @{}, [hashtable]$Shared = @{}) {
    $null = New-Item -ItemType Directory -Path $Root -Force
    $specA = @{ preCount=70; loadCount=620; tailCount=70; baseGc=60; preGc=@(10); loadGc=@(30,60,90,120); tailGc=@(20); msBase=16.58; loadSpikeMs=25.0; fieldsRows=540; nfiRows=80; debrisPeakRow=5 }
    $specB = @{ preCount=70; loadCount=620; tailCount=70; baseGc=200; preGc=@(); loadGc=@(40,80); tailGc=@(); msBase=16.6; loadSpikeMs=$null; fieldsRows=0; nfiRows=0 }
    foreach ($key in $OverridesA.Keys) { $specA[$key] = $OverridesA[$key] }
    foreach ($key in $OverridesB.Keys) { $specB[$key] = $OverridesB[$key] }
    New-FixtureRole $Root $CaseId 'A' $specA
    New-FixtureRole $Root $CaseId 'B' $specB
    $result = [ordered]@{ status='PASS'; launched=2; failure=''; installedHash=$fixtureHash; productHash=$fixtureHash; seed=892748981; projectileInstance=$CaseId; probeProfile='Performance'; captureProfile='Performance' }
    if ($Shared.ContainsKey('status')) { $result.status = [string]$Shared.status }
    if ($Shared.ContainsKey('productHash')) { $result.productHash = [string]$Shared.productHash }
    if ($Shared.ContainsKey('installedHash')) { $result.installedHash = [string]$Shared.installedHash }
    if ($Shared.ContainsKey('removeProductHash')) { $result.Remove('productHash') }
    if ($Shared.ContainsKey('removeInstalledHash')) { $result.Remove('installedHash') }
    if ($Shared.ContainsKey('failure')) { $result.failure = [string]$Shared.failure }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Root 'result.json') -Encoding utf8NoBOM
    [ordered]@{ schema=1; sources=[ordered]@{ digest='fixture'; count=0 } } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Root 'source-hashes.json') -Encoding utf8NoBOM
}

function Get-DeterministicHash($Cases, $Mutants, [string]$AnalyzerSha, [string]$GateSha) {
    $payload = [ordered]@{ cases=$Cases; mutants=$Mutants; analyzerSha256=$AnalyzerSha; gateSha256=$GateSha }
    $text = ($payload | ConvertTo-Json -Depth 12 -Compress)
    $sha = [Security.Cryptography.SHA256]::Create()
    return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))) -replace '-', '')
}

if (-not (Test-Path -LiteralPath $Analyzer -PathType Leaf)) {
    Check $false 'analyzer-missing'
    $script:failures | ForEach-Object { Write-Output ('FAIL ' + $_) }
    Write-Output ("CHECKS {0} failures {1}" -f $script:checks, $script:failures.Count)
    [ordered]@{ schema=1; mode='gate'; checks=$script:checks; failures=@($script:failures); analyzerMissing=$true } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'gate-result.json') -Encoding utf8NoBOM
    exit 1
}
$analyzerSha = (Get-FileHash -LiteralPath $Analyzer -Algorithm SHA256).Hash
$gateSha = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash

$root = Join-Path $Out 'fixtures/g01-chain-valid'
New-FixtureRun $root 'helicopter-lightning-chain' @{ crossActiveIndexes=@(0..539) } @{ crossActiveIndexes=@(0..539) } | Out-Null
$res = Invoke-Analyzer $root 'helicopter-lightning-chain' (Join-Path $Out 'analysis/g01')
CheckEqual $res.Exit 0 'g01 exit'
CheckEqual $res.Json.verdict 'VALID' 'g01 verdict'
CheckEqual $res.Json.rolesMetrics.A.windows.pre.n 70 'g01 A pre n'
CheckEqual $res.Json.rolesMetrics.A.windows.load.n 620 'g01 A load n'
CheckEqual $res.Json.rolesMetrics.A.windows.activeLoad.n 540 'g01 A active n'
CheckEqual $res.Json.rolesMetrics.A.windows.idleLoad.n 80 'g01 A idle n'
CheckEqual $res.Json.rolesMetrics.A.windows.pre.gcBaselineUnknown 1 'g01 A baseline unknown'
CheckEqual $res.Json.rolesMetrics.A.windows.load.gcBaselineUnknown 0 'g01 A load baseline known'
CheckEqual $res.Json.rolesMetrics.A.windows.load.gcFrames 4 'g01 A load gc frames'
CheckEqual $res.Json.rolesMetrics.A.windows.load.nonGc.n 616 'g01 A load nonGc n'
CheckEqual $res.Json.comparison.status 'COMPARABLE' 'g01 comparison status'
CheckEqual $res.Json.comparison.basis 'load:both roles phase2 load window' 'g01 comparison basis'
CheckEqual $res.Json.rolesMetrics.A.windows.noFieldOrIncoming $null 'g01 chain noFieldOrIncoming null'
$script:cases.Add([ordered]@{ name='g01-chain-valid'; exit=$res.Exit })

$root = Join-Path $Out 'fixtures/g02-bh-a1'
New-FixtureRun $root 'black-hole-base-field' @{ preCount=95; loadCount=2652; tailCount=183; loadGc=@(100,200,300,400,500,600,700,800,900,1000,1100,1200,1300,1400,1500,1600); preGc=@(40); tailGc=@(60); fieldsRows=2562; nfiRows=90; debrisProfile='realBh' } @{ preCount=128; loadCount=2366; tailCount=498; loadGc=@(100,200,300,400,500,600,700,800,900,1000,1100); preGc=@(); tailGc=@(50,150); fieldsRows=0; nfiRows=0 } | Out-Null
$res = Invoke-Analyzer $root 'black-hole-base-field' (Join-Path $Out 'analysis/g02')
CheckEqual $res.Exit 0 'g02 exit'
CheckEqual $res.Json.rolesMetrics.A.windows.pre.n 95 'g02 A pre n'
CheckEqual $res.Json.rolesMetrics.A.windows.pre.gcFrames 1 'g02 A pre gc'
CheckEqual $res.Json.rolesMetrics.A.windows.pre.gcBaselineUnknown 1 'g02 A pre unknown'
CheckEqual $res.Json.rolesMetrics.A.windows.pre.nonGc.n 93 'g02 A pre nonGc'
CheckEqual $res.Json.rolesMetrics.A.windows.load.n 2652 'g02 A load n'
CheckEqual $res.Json.rolesMetrics.A.windows.load.gcFrames 16 'g02 A load gc'
CheckEqual $res.Json.rolesMetrics.A.windows.load.nonGc.n 2636 'g02 A load nonGc'
CheckEqual $res.Json.rolesMetrics.A.windows.tail.gcFrames 1 'g02 A tail gc'
CheckEqual $res.Json.rolesMetrics.A.windows.tail.nonGc.n 182 'g02 A tail nonGc'
CheckEqual $res.Json.rolesMetrics.B.windows.pre.gcFrames 0 'g02 B pre gc'
CheckEqual $res.Json.rolesMetrics.B.windows.load.gcFrames 11 'g02 B load gc'
CheckEqual $res.Json.rolesMetrics.B.windows.tail.gcFrames 2 'g02 B tail gc'
CheckEqual $res.Json.rolesMetrics.A.windows.activeLoad.n 2652 'g02 A active n'
CheckEqual $res.Json.rolesMetrics.A.windows.noFieldOrIncoming.n 90 'g02 A noFieldOrIncoming n'
CheckEqual $res.Json.rolesMetrics.A.windows.idleLoad.n 0 'g02 A idle n'
CheckEqual $res.Json.rolesMetrics.A.windows.idleLoad.emptyWindow $true 'g02 A idle empty-window'
CheckDeclared $res.Json 'activity-source-missing:all-zero' 'g02 B declared activity'
CheckEqual $res.Json.rolesMetrics.B.windows.activeLoad $null 'g02 B activeLoad null'
CheckEqual $res.Json.rolesMetrics.A.windows.load.debrisPeakLoadWindow 33 'g02 A load debris peak'
CheckEqual $res.Json.rolesMetrics.A.windows.load.debrisMeanLoadWindow 1.8722 'g02 A load debris mean (frozen denominator: all load rows)'
CheckEqual $res.Json.rolesMetrics.A.windows.load.debrisFramesPositive 421 'g02 A load debris positive frames'
CheckEqual $res.Json.rolesMetrics.A.windows.load.debrisMeanWherePositive 11.7933 'g02 A debris mean (frozen denominator: debris>0 frames only)'
CheckEqual $res.Json.rolesMetrics.A.windows.noFieldOrIncoming.debrisPeak 32 'g02 A nfi debris peak'
CheckEqual $res.Json.rolesMetrics.A.windows.noFieldOrIncoming.debrisMean 32 'g02 A nfi debris mean'
CheckNote $res.Json 'idleLoad:empty-window' 'g02 A idle empty-window note'
CheckNote $res.Json 'activity-source-empty:replica-presence=' 'g02 B replica-presence note'
$script:cases.Add([ordered]@{ name='g02-bh-a1'; exit=$res.Exit })

$negatives = @(
    @{ name='n01-run-not-pass'; case='helicopter-lightning-chain'; shared=@{ status='FAIL' }; expect=2; kind='code'; key='run-not-pass' },
    @{ name='n02-identity-product'; case='helicopter-lightning-chain'; shared=@{ productHash=('0' * 64) }; mode='evidence'; expect=2; kind='code'; key='identity-mismatch' },
    @{ name='n03-identity-missing'; case='helicopter-lightning-chain'; shared=@{ removeProductHash=$true }; mode='evidence'; expect=2; kind='code'; key='identity-missing' },
    @{ name='n04-capture-full'; case='helicopter-lightning-chain'; specA=@{ profile='Full' }; expect=2; kind='code'; key='capture-profile-not-performance' },
    @{ name='n05-capture-missing'; case='helicopter-lightning-chain'; specA=@{ removeCaptureProfile=$true }; expect=3; kind='uncovered'; key='capture-profile-missing' },
    @{ name='n06-instance-json'; case='helicopter-lightning-chain'; specA=@{ removeInstanceJson=$true }; expect=2; kind='code'; key='case-json-missing' },
    @{ name='n07-cross-missing'; case='helicopter-lightning-chain'; specA=@{ removeCross=$true }; expect=3; kind='uncovered'; key='role-table-missing' },
    @{ name='n08-frame-times-missing'; case='helicopter-lightning-chain'; specA=@{ removeFrameTimes=$true }; expect=3; kind='uncovered'; key='role-table-missing' },
    @{ name='n09-cross-column'; case='helicopter-lightning-chain'; specA=@{ dropCrossColumn=$true }; expect=2; kind='code'; key='case-frames-missing-column' },
    @{ name='n10-gc-regress'; case='helicopter-lightning-chain'; specA=@{ gcRegressFrame=2500 }; expect=2; kind='code'; key='gc-counter-regressed' },
    @{ name='n11-frame-gap'; case='helicopter-lightning-chain'; specA=@{ dropCrossRow=$true }; expect=2; kind='code'; key='frame-gaps' },
    @{ name='n12-phase-empty'; case='helicopter-lightning-chain'; specA=@{ phase2Drop=$true }; expect=2; kind='code'; key='phase-composition-empty' },
    @{ name='n13-frame-drops'; case='helicopter-lightning-chain'; specA=@{ frameDrops=1 }; expect=2; kind='code'; key='frame-observations-dropped' },
    @{ name='n14-positive-tamper'; case='helicopter-lightning-chain'; specA=@{ tamperDriverP99=0.5 }; expect=2; kind='code'; key='positive-control-mismatch' },
    @{ name='n15-load-table-deleted'; case='black-hole-base-field'; specA=@{ removeLoadTable=$true }; expect=3; kind='uncovered'; key='activity-source-missing' },
    @{ name='n16-load-row-deleted'; case='black-hole-base-field'; specA=@{ loadDropRow=$true }; expect=3; kind='uncovered'; key='activity-join-untrusted' },
    @{ name='n17-load-row-inserted'; case='black-hole-base-field'; specA=@{ loadInsertRow=$true }; expect=3; kind='uncovered'; key='activity-join-untrusted' },
    @{ name='n22-evidence-prefix-tamper'; case='helicopter-lightning-chain'; shared=@{ installedHash=('9C2A8FB0' + ('B' * 56)); productHash=('9C2A8FB0' + ('B' * 56)) }; mode='evidence'; expect=2; kind='code'; key='identity-mismatch' },
    @{ name='n23-evidence-expected-missing'; case='helicopter-lightning-chain'; mode='evidence'; expect=2; kind='code'; key='identity-expected-missing' },
    @{ name='n24-evidence-expected-wrong-length'; case='helicopter-lightning-chain'; mode='evidence'; expectedSha=('A' * 63); expect=2; kind='code'; key='identity-expected-missing' }
)
foreach ($item in $negatives) {
    $root = Join-Path $Out ('fixtures/' + $item.name)
    $shared = if ($item.ContainsKey('shared')) { $item.shared } else { @{} }
    $specA = if ($item.ContainsKey('specA')) { $item.specA } else { @{} }
    New-FixtureRun $root $item.case $specA @{} $shared | Out-Null
    $expectedSha = if ($item.ContainsKey('expectedSha')) { [string]$item.expectedSha } elseif ($item.ContainsKey('mode') -and $item.mode -eq 'evidence' -and $item.name -ne 'n23-evidence-expected-missing') { $fixtureHash } else { '' }
    $res = Invoke-Analyzer $root $item.case (Join-Path $Out ('analysis/' + $item.name)) @('A','B') $(if ($item.ContainsKey('mode')) { $item.mode } else { 'smoke' }) $expectedSha
    CheckEqual $res.Exit $item.expect ($item.name + ' exit')
    if ($item.kind -eq 'code') { CheckCode $res.Json $item.key ($item.name + ' code') } else { CheckUncovered $res.Json $item.key ($item.name + ' uncovered') }
    $script:cases.Add([ordered]@{ name=$item.name; exit=$res.Exit })
}

$root = Join-Path $Out 'fixtures/n18-window-too-long'
New-FixtureRun $root 'helicopter-lightning-chain' @{ msBase=160.0; crossActiveIndexes=@(0..539) } @{ crossActiveIndexes=@(0..539) } | Out-Null
$res = Invoke-Analyzer $root 'helicopter-lightning-chain' (Join-Path $Out 'analysis/n18')
CheckEqual $res.Exit 2 'n18 exit'
CheckCode $res.Json 'window-too-long' 'n18 code'
$script:cases.Add([ordered]@{ name='n18-window-too-long'; exit=$res.Exit })

$root = Join-Path $Out 'fixtures/n19-window-too-short'
New-FixtureRun $root 'helicopter-lightning-chain' @{ preCount=59; crossActiveIndexes=@(0..539) } @{ crossActiveIndexes=@(0..539) } | Out-Null
$res = Invoke-Analyzer $root 'helicopter-lightning-chain' (Join-Path $Out 'analysis/n19')
CheckEqual $res.Exit 0 'n19 exit'
CheckNote $res.Json 'pre:window-too-short' 'n19 note'
$script:cases.Add([ordered]@{ name='n19-window-too-short'; exit=$res.Exit })

$root = Join-Path $Out 'fixtures/n20-clientonly-negative'
New-FixtureRun $root 'helicopter-lightning-chain' @{ loadSpikeMs=180.0; crossActiveIndexes=@(0..539) } @{ crossActiveIndexes=@(0..539) } | Out-Null
$res = Invoke-Analyzer $root 'helicopter-lightning-chain' (Join-Path $Out 'analysis/n20')
CheckEqual $res.Exit 0 'n20 exit'
Check ($res.Json.comparison.clientOnlyNonGcOver100 -eq 0) 'n20 clientOnly clamp'
Check ($res.Json.comparison.clientOnlyNonGcOver100_rawDelta -lt 0) 'n20 raw delta negative'
$script:cases.Add([ordered]@{ name='n20-clientonly-negative'; exit=$res.Exit })

$root = Join-Path $Out 'fixtures/g01-chain-valid'
$res2 = Invoke-Analyzer $root 'helicopter-lightning-chain' (Join-Path $Out 'analysis/g01-second')
CheckEqual $res2.Exit 0 'n21 second pass exit'
$j1 = Get-Content -LiteralPath (Join-Path $Out 'analysis/g01/performance-analysis-helicopter-lightning-chain.json') -Raw | ConvertFrom-Json
$j2 = Get-Content -LiteralPath (Join-Path $Out 'analysis/g01-second/performance-analysis-helicopter-lightning-chain.json') -Raw | ConvertFrom-Json
$h1 = Get-DeterministicHash $j1.rolesMetrics @() $analyzerSha $gateSha
$h2 = Get-DeterministicHash $j2.rolesMetrics @() $analyzerSha $gateSha
Check ($h1 -eq $h2) 'n21 deterministic hash'
$script:cases.Add([ordered]@{ name='n21-deterministic'; exit=$res2.Exit })

$planBh = $nativePlan['black-hole-base-field'].arguments -join ' '
Check ($planBh -match '-ProjectileCount 12' -and $planBh -match '-ProjectileSeconds 40' -and $planBh -match '-CameraView native' -and $planBh -match '-ProbeProfile Performance' -and $planBh -match '-TimeoutSeconds 420') 'native-plan-bh'
$planChain = $nativePlan['helicopter-lightning-chain'].arguments -join ' '
Check ($planChain -match '-ProjectileCount 8' -and $planChain -match '-ProjectileSeconds 25' -and $planChain -match '-CameraView room' -and $planChain -match '-ProbeProfile Performance' -and $planChain -match '-TimeoutSeconds 420') 'native-plan-chain'
Check (-not $nativePlan.ContainsKey('raiden-multitarget-beam')) 'native-plan-refuses-raiden'
Check (-not $nativePlan.ContainsKey('trail-zone-delayed-hit')) 'native-plan-refuses-trail'
Check (-not $nativePlan.ContainsKey('tachyon-endpoint-reverse')) 'native-plan-refuses-tachyon'
$probeRunner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$dryOut = Join-Path $Out 'native-dry/plan-bh'
$dry = & $PSCommandPath -Native -Case 'black-hole-base-field' -ProductPath $probeRunner -Out $dryOut -DryRun
CheckEqual $LASTEXITCODE 0 'native-dry exit'
Check ((($dry -join ' ') -match 'FX-NATIVE-PLAN black-hole-base-field')) 'native-dry prints plan'
Check (-not (Test-Path -LiteralPath $dryOut)) 'native-dry does not pre-create out'
Check (Test-Path -LiteralPath ($dryOut + '.native-plan.json')) 'native-plan sibling file'
$dryChainOut = Join-Path $Out 'native-dry/plan-chain'
$dryChain = & $PSCommandPath -Native -Case 'helicopter-lightning-chain' -ProductPath $probeRunner -Out $dryChainOut -DryRun
CheckEqual $LASTEXITCODE 0 'native-dry-chain exit'
Check ((($dryChain -join ' ') -match 'FX-NATIVE-PLAN helicopter-lightning-chain')) 'native-dry-chain prints plan'
$existingOut = Join-Path $Out 'native-existing/out'
$null = New-Item -ItemType Directory -Path $existingOut -Force
$refusedExisting = $false
try { & $PSCommandPath -Native -Case 'helicopter-lightning-chain' -ProductPath $probeRunner -Out $existingOut -DryRun 2>&1 | Out-Null } catch { $refusedExisting = $true }
Check $refusedExisting 'native-existing-out-refused'

$analyzerText = Get-Content -LiteralPath $Analyzer -Raw
foreach ($forbidden in @('EAD3F985','512','2560','script-overlap')) { Check (-not $analyzerText.Contains($forbidden)) ('no-reuse:' + $forbidden) }
& $PSCommandPath -Gate -Out (Join-Path $Out 'red-zero') -Analyzer (Join-Path $Out 'missing-analyzer.ps1') -SkipMutations | Out-Null
CheckEqual $LASTEXITCODE 1 'red-zero:missing-analyzer-exits-1'

$mutantResults = [System.Collections.Generic.List[object]]::new()
if (-not $SkipMutations) {
    $text = Get-Content -LiteralPath $Analyzer -Raw
    $mutants = @(
        @{ name='m1-gc-criterion'; from='if ($row.gcDelta) { $gc.Add($row) } else { $nonGc.Add($row) }'; to='if ($false) { $gc.Add($row) } else { $nonGc.Add($row) }' },
        @{ name='m2-percentile-order'; from='$sorted = @($Values | Sort-Object)'; to='$sorted = @($Values | Sort-Object -Descending)' },
        @{ name='m3-baseline-unknown'; from='if (-not $row.hasPrevious) { $unknown++; continue }'; to='if (-not $row.hasPrevious) { $unknown++ }' },
        @{ name='m4-activity-all-active'; from='$activeRows = @($loadRows | Where-Object { $activity.ContainsKey($_.frame) -and $activity[$_.frame] -gt 0 })'; to='$activeRows = @($loadRows | Where-Object { $true })' },
        @{ name='m5-clientonly-no-clamp'; from='$comparison.clientOnlyNonGcOver100 = [math]::Max(0, [int]$comparison.nonGcOver100Delta)'; to='$comparison.clientOnlyNonGcOver100 = [int]$comparison.nonGcOver100Delta' },
        @{ name='m6-poscontrol-series'; from='$crossMs = @($crossLoad | ForEach-Object { [double]$_.frameMs })'; to='$crossMs = @($crossLoad | ForEach-Object { [double]$_.ftDeltaMs })' }
    )
    foreach ($mutant in $mutants) {
        $hit = $text.Contains($mutant.from)
        Check $hit ('mutant-hit:' + $mutant.name)
        if (-not $hit) { continue }
        $mdir = Join-Path $Out ('mutants/' + $mutant.name)
        $null = New-Item -ItemType Directory -Path $mdir -Force
        $mpath = Join-Path $mdir 'analyze_fx_instance_performance.ps1'
        Set-Content -LiteralPath $mpath -Value ($text.Replace($mutant.from, $mutant.to)) -Encoding utf8NoBOM
        & $PSCommandPath -Gate -Out (Join-Path $Out ('mutant-gate/' + $mutant.name)) -Analyzer $mpath -SkipMutations | Out-Null
        $mexit = $LASTEXITCODE
        CheckEqual $mexit 1 ('mutant-gate-fails:' + $mutant.name)
        $mutantResults.Add([ordered]@{ name=$mutant.name; gateExit=$mexit })
    }
}

$script:failures | ForEach-Object { Write-Output ('FAIL ' + $_) }
$deterministicHash = Get-DeterministicHash $script:cases $mutantResults $analyzerSha $gateSha
[ordered]@{
    schema=1; mode='gate'; checks=$script:checks; failures=@($script:failures); cases=$script:cases; mutants=$mutantResults
    analyzerSha256=$analyzerSha; gateSha256=$gateSha; deterministicHash=$deterministicHash
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $Out 'gate-result.json') -Encoding utf8NoBOM
Write-Output ("CHECKS {0} failures {1} deterministicHash {2}" -f $script:checks, $script:failures.Count, $deterministicHash)
if ($script:failures.Count -gt 0) { exit 1 }
exit 0
