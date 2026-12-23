#requires -Version 7.0
# #83 [Boss表现待核] 故障宝箱双魔眼 Glitch Beholsters：双体与独立故障材质 —— 原生 wrapper。
#
# 一个窗口 = 一次 GO：两进程（A=authority、B=client）同一 argv、同一 fixture arena、同一观测窗。
# 驱动 etg-test-lab/probes/RealPlayBossPresentationGlitchBeholster.cs 在窗内跑 Cases 选定的 case、重复 Repeats
# 个周期，每个周期每个 case 写一份独立收据（native/<role>/receipts/cycle-<n>/<case>.json）。
# 本文件只做四件事：绑定身份（候选 DLL SHA + 实例记录 SHA + argv）、调用既有 runner、校验两端
# canonical 证据的自洽性、用 etg-test-lab/support/analyze_glitchbeholster.py 离线复算收据。不改产品、不改夹具、不关票。
#
# 失败分类（不静默重跑、不刷样本）：
#   INVALID(*)：夹具/收据/入口本身不成立（arena 身份不符、prefab 未找到、收据/证据缺失、peer 证据不自洽）；
#   FAIL_NATIVE：收据成立但判据不成立；
#   NATIVE_OBSERVED_PRODUCT_GAP：判据里唯一不成立的是已登记的
#     UNCOVERED(product-gap:client-glitch-material)，本票不可据此关票（issueClosureEligible=false）。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(5,240)][int]$Seconds = 90,
    [string]$Cases = 'all',
    [ValidateRange(1,5)][int]$Repeats = 3,
    [ValidateSet('Performance','Motion')][string]$Observation = 'Performance',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 480,
    [switch]$LaunchGame,
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$instance = 'bossintro-glitchbeholster'
$issue = 83
$testId = 'boss-presentation/beholster-glitch-pair'
$groupNames = @('objectExists','screenVisible','peersSync','performance','glitchMaterial')
$allowedStatuses = @('NATIVE_OBSERVED_REVIEW_REQUIRED','NATIVE_OBSERVED_PRODUCT_GAP')
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$recordPath = Join-Path $PSScriptRoot "../fixtures/projectile-instances/$instance.json"
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'Glitch Beholster instance record is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $instance -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'etg-test-lab/probes/RealPlayBossPresentationGlitchBeholster.cs' -or
    $record.native_entry.wrapper -cne 'etg-test-lab/probes/test_glitchbeholster_native.ps1') {
    throw 'Glitch Beholster instance record is not admitted for this wrapper.'
}
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'The runner admits only the basename EtgMultiplayerMod.dll (pre-launch check).'
}
$productSha = (Get-FileHash -LiteralPath $ProductPath).Hash
$outRoot = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a fresh child of build/ for -Out.'
}
if (Test-Path -LiteralPath $outRoot) { throw 'Output directory already exists; use a fresh one.' }
$launch = $LaunchGame -and -not $CompileOnly
$casesWanted = if ($Cases -ceq 'all') { @('control','single','pair') } else { @($Cases -split ',' | ForEach-Object { $_.Trim() }) }
$previousSha = $env:ETGM_CANDIDATE_SHA
$previousPath = $env:ETGM_CANDIDATE_PATH
$env:ETGM_CANDIDATE_SHA = $productSha
$env:ETGM_CANDIDATE_PATH = [IO.Path]::GetFullPath($ProductPath)
$result = [ordered]@{
    schema = 1; issue = $issue; testId = $testId; instance = $instance
    wrapper = 'etg-test-lab/probes/test_glitchbeholster_native.ps1'
    driver = 'etg-test-lab/probes/RealPlayBossPresentationGlitchBeholster.cs'
    productPath = [IO.Path]::GetFullPath($ProductPath); productSha256 = $productSha
    instanceRecordSha256 = $recordHash
    argv = @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true',
        '-ProjectileSeconds', $Seconds.ToString(), '-BossPresentationCases', $Cases,
        '-BossPresentationRepeats', $Repeats.ToString(), '-CameraView', 'room',
        '-ProjectileObservation', $Observation)
    launchRequested = $launch; compileOnly = [bool]$CompileOnly
    status = 'INCOMPLETE'; classification = $null; analyzer = $null; receipts = 0
    issueClosureEligible = $false
    out = $outRoot
}
try {
    $runnerArgs = @{
        ProductPath = [IO.Path]::GetFullPath($ProductPath)
        OutputDirectory = $outRoot
        ProjectileInstance = $instance
        ProjectileInstanceArena = $true
        ProjectileSeconds = $Seconds
        BossPresentationCases = $Cases
        BossPresentationRepeats = $Repeats
        CameraView = 'room'
        ProbeProfile = if ($Observation -eq 'Motion') { 'Motion' } else { 'Performance' }
        ProjectileObservation = $Observation
        TimeoutSeconds = $TimeoutSeconds
    }
    # The three flags are delegated literally: a launch without UserAuthorizedLive/SaveProtectionWaived
    # is refused by etg-test-lab/probes/ProbeRunRules.ps1 with NATIVE_STORAGE_ISOLATION_UNVERIFIED. Standing
    # authorization for native tests is recorded in docs/current/NATIVE_TEST_AUTHORIZATION.md;
    # the waiver only states that native Analytics still writes its formal directory.
    if ($launch) {
        $runnerArgs.LaunchGame = $true
        $runnerArgs.UserAuthorizedLive = $true
        $runnerArgs.SaveProtectionWaived = $true
    }
    & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
    $runnerExit = $LASTEXITCODE
    $result.runnerExit = $runnerExit
    if ($CompileOnly) {
        $fixture = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $fixture; exists = (Test-Path -LiteralPath $fixture) }
        # 编译判据只看 csc 产物：csc 失败不会留下 RealPlayProbe.dll。runner 在 compile-only 下仍会因
        # 「没有帧表/没有捕获收据」把自身结果判成拒绝，那不是编译失败，不能覆盖这里的判据。
        $result.status = if (Test-Path -LiteralPath $fixture) { 'COMPILE_OK' } else { 'INVALID(compile)' }
        $result.classification = if ($result.status -eq 'COMPILE_OK') { 'offline-only' } else { 'INVALID(compile)' }
        return
    }
    if ($runnerExit -ne 0) {
        $result.status = 'INVALID(runner-exit)'
        $result.classification = 'INVALID(runner-exit)'
        return
    }
    $missing = [Collections.Generic.List[string]]::new()
    foreach ($role in @('A','B')) {
        foreach ($cycle in 1..$Repeats) {
            foreach ($case in $casesWanted) {
                # The driver writes <output>/<role>/receipts/cycle-<n>/<case>.json
                # (etg-test-lab/probes/RealPlayBossPresentationGlitchBeholster.cs:1332). The wrapper looked under an
                # extra `native/` level, so every real window closed as INVALID(missing-receipts)
                # even though all six receipts were on disk.
                $path = Join-Path $outRoot "$role/receipts/cycle-$cycle/$case.json"
                if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $missing.Add($path) }
                else { $result.receipts++ }
            }
        }
        $canonical = Join-Path $outRoot "$role/projectile-instance.json"
        if (-not (Test-Path -LiteralPath $canonical -PathType Leaf)) { $missing.Add($canonical) }
    }
    # canonical 证据的自洽性：验证/观测完整性、五组结论、所有 check，以及 gap 只出现在客机 pair/single。
    $peerProblems = [Collections.Generic.List[string]]::new()
    $peerStatus = @{}
    foreach ($role in @('A','B')) {
        $canonical = Join-Path $outRoot "$role/projectile-instance.json"
        if (-not (Test-Path -LiteralPath $canonical -PathType Leaf)) { continue }
        $evidence = Get-Content -LiteralPath $canonical -Raw | ConvertFrom-Json
        if ($evidence.schema -ne 1 -or $evidence.issue -ne $issue -or
            $evidence.instanceId -cne $instance -or $evidence.testId -cne $testId) {
            $peerProblems.Add("$role header/identity mismatch")
        }
        if ($evidence.role -cne $role) { $peerProblems.Add("$role evidence role mismatch") }
        if ($evidence.validated -ne $true) { $peerProblems.Add("$role evidence is not validated") }
        if ($evidence.harnessFailed -ne $false) { $peerProblems.Add("$role harnessFailed") }
        if ($evidence.unobserved -ne $false) { $peerProblems.Add("$role has unobserved required observations") }
        if ($allowedStatuses -cnotcontains $evidence.status -and $evidence.status -cne 'FAIL_HARNESS') {
            $peerProblems.Add("$role evidence status $($evidence.status)")
        }
        foreach ($check in @($evidence.checks)) {
            if ($check.passed -ne $true) { $peerProblems.Add("$role check failed: $($check.name) [$($check.case)]") }
        }
        foreach ($group in $groupNames) {
            $node = $evidence.conclusions.$group
            if ($null -eq $node -or $node.passed -ne $true -or @($node.checks).Count -eq 0) {
                $peerProblems.Add("$role conclusion group $group missing or not passed")
            }
        }
        $roleGaps = @($evidence.productGaps | Where-Object { $null -ne $_ })
        foreach ($gap in $roleGaps) {
            if ($gap.id -cne 'client-glitch-material') { $peerProblems.Add("$role unknown product gap $($gap.id)") }
        }
        if ($role -ceq 'A' -and $roleGaps.Count -gt 0) { $peerProblems.Add('authority carries a product gap') }
        if ($role -ceq 'B') {
            $gapCases = @($roleGaps | ForEach-Object { $_.case } | Sort-Object -Unique)
            if ($gapCases.Count -gt 0 -and ($gapCases -cnotcontains 'pair' -or $gapCases -cnotcontains 'single' -or $gapCases -contains 'control')) {
                $peerProblems.Add("client product gap coverage is not exactly pair+single: $($gapCases -join ',')")
            }
        }
        $peerStatus[$role] = $evidence.status
    }
    $result.peerStatus = $peerStatus
    $result.missing = @($missing)
    if ($missing.Count -gt 0) {
        $result.status = 'INVALID(missing-receipts)'
        $result.classification = 'INVALID(missing-receipts)'
        $result.peerProblems = @($peerProblems)
        return
    }
    if ($peerProblems.Count -gt 0) {
        $result.status = if (@($peerProblems | Where-Object { $_ -match 'check failed|conclusion group' }).Count -gt 0) {
            'FAIL_NATIVE'
        } else { 'INVALID(peer-evidence)' }
        $result.classification = $result.status
        $result.peerProblems = @($peerProblems)
        return
    }
    $python = Get-Command python -ErrorAction SilentlyContinue
    if ($null -eq $python) {
        $result.status = 'INVALID(no-python)'
        $result.classification = 'INVALID(no-python)'
        return
    }
    $csv = Join-Path $outRoot 'glitch-beholster-analysis.csv'
    $json = Join-Path $outRoot 'glitch-beholster-analysis.json'
    & $python.Source (Join-Path $PSScriptRoot '../support/analyze_glitchbeholster.py') $outRoot --csv $csv --json $json
    $analyzerExit = $LASTEXITCODE
    $verdict = '<missing>'
    if (Test-Path -LiteralPath $json) { $verdict = (Get-Content -LiteralPath $json -Raw | ConvertFrom-Json).verdict }
    $result.analyzer = [ordered]@{ exit = $analyzerExit; verdict = $verdict; csv = $csv; json = $json }
    switch ($verdict) {
        'PASS' { $result.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'; $result.classification = $null }
        'PRODUCT_GAP' { $result.status = 'NATIVE_OBSERVED_PRODUCT_GAP'; $result.classification = $null }
        'FAIL' { $result.status = 'FAIL_NATIVE'; $result.classification = 'FAIL_NATIVE' }
        default { $result.status = 'INVALID(analyzer)'; $result.classification = 'INVALID(analyzer)' }
    }
    if ($analyzerExit -ne 0 -and $result.status -ceq 'NATIVE_OBSERVED_REVIEW_REQUIRED') {
        $result.status = 'INVALID(analyzer-exit)'; $result.classification = 'INVALID(analyzer-exit)'
    }
}
finally {
    $env:ETGM_CANDIDATE_SHA = $previousSha
    $env:ETGM_CANDIDATE_PATH = $previousPath
    if (-not (Test-Path -LiteralPath $outRoot)) { New-Item -ItemType Directory -Path $outRoot | Out-Null }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $outRoot 'wrapper-result.json') -Encoding utf8NoBOM
}
if ($result.status -ceq 'NATIVE_OBSERVED_REVIEW_REQUIRED' -or $result.status -ceq 'NATIVE_OBSERVED_PRODUCT_GAP') { exit 0 }
exit 1
