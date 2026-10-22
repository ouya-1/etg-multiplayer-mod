#requires -Version 7.0
# #23x D7 offline selftest gate for tests/analyze_trail_zone_pairing.ps1.
# -Gate -Out <fresh dir> builds synthetic trail Motion run trees and product logs, runs the analyzer
# and asserts VALID/INVALID/UNCOVERED per case. Acceptance: positive VALID + >=6 negative controls,
# including truncated=>UNCOVERED and missing-log=>UNCOVERED.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][switch]$Gate,
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Analyzer = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$repo = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
$allowedRoot = [IO.Path]::GetFullPath((Join-Path $repo 'build/lane-23i-a2')) + [IO.Path]::DirectorySeparatorChar
if (-not $Out.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase)) { throw ('Out must be under <repo>/build/lane-23i-a2/: ' + $Out) }
if (Test-Path -LiteralPath $Out) { throw 'Out must be a fresh (nonexistent) directory' }
if ([string]::IsNullOrWhiteSpace($Analyzer)) { $Analyzer = Join-Path $PSScriptRoot 'analyze_trail_zone_pairing.ps1' }
$Analyzer = [IO.Path]::GetFullPath($Analyzer)
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$null = New-Item -ItemType Directory -Path $Out -Force
$inv = [Globalization.CultureInfo]::InvariantCulture
$throws = 3
$perId = 6
$zoneCount = $throws * $perId
$caseName = 'trail-zone-delayed-hit'
$m2Needle = 'the client does not drive the original producer itself'

$script:checks = 0
$script:failures = [System.Collections.Generic.List[string]]::new()
$script:cases = [System.Collections.Generic.List[object]]::new()
function Check([bool]$Ok, [string]$Name) { $script:checks++; if (-not $Ok) { $script:failures.Add($Name) } }
function CheckEqual($Actual, $Expected, [string]$Name) {
    $ok = $false
    if ($null -eq $Actual -and $null -eq $Expected) { $ok = $true }
    elseif ($null -ne $Actual -and $null -ne $Expected) {
        if ($Actual -is [string] -or $Expected -is [string]) { $ok = ('{0}' -f $Actual) -ceq ('{0}' -f $Expected) } else { try { $ok = [math]::Abs([double]$Actual - [double]$Expected) -le 0.000001 } catch { $ok = $false } }
    }
    Check $ok ("$Name (actual=$Actual expected=$Expected)")
}
function Merge-Hash([hashtable]$Base, [hashtable]$Extra) {
    $copy = @{}
    foreach ($key in $Base.Keys) { $copy[$key] = $Base[$key] }
    if ($null -ne $Extra) { foreach ($key in $Extra.Keys) { $copy[$key] = $Extra[$key] } }
    return $copy
}
function Write-Json([string]$Path, $Object) {
    $dir = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $dir)) { $null = New-Item -ItemType Directory -Path $dir -Force }
    $Object | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $Path -Encoding utf8NoBOM
}
function New-SpawnLine([int]$Slot, [int]$Id, [int]$N, [double]$X, [double]$Y, [int]$Frame) {
    return '[trailzone] spawn slot=' + $Slot + ' id=' + $Id + ' n=' + $N + ' prefab=HeatBusterTrail pos=' + $X.ToString('F1', $script:inv) + ',' + $Y.ToString('F1', $script:inv) + ' frame=' + $Frame + ' dmg=0 fire=0'
}
function New-ZoneRows() {
    $rows = @()
    for ($i = 0; $i -lt $script:zoneCount; $i++) {
        $id = [int][math]::Floor($i / $script:perId) + 1
        $rows += [ordered]@{
            ordinal = $i
            epoch = 1
            worldId = 0
            identityChannel = $null
            source = $null
            spawnFrame = 100 + $i * 7
            spawnAt = 10.0 + $i * 0.2
            spawnX = [math]::Round(10.0 + $i * 0.5, 1)
            spawnY = [math]::Round(20.0 + $i * 0.25, 1)
            queryFrame = 130 + $i * 7
            queryAt = 12.0 + $i * 0.2
            delayTime = 0.4
            delayObserved = 0.41
            additionalDestroyTime = 0.1
            overlaps = 0
            overlapBodies = ''
            nearestTarget = -1
            nearestTargetDistance = -1.0
            damageEvents = 0
            damageTotal = 0.0
            fireApplied = $false
            despawnFrame = 140 + $i * 7
            despawnAt = 13.0 + $i * 0.2
            retireObserved = 0.12
            appliesFire = $true
            damageToDeal = 5.0
            complete = $true
        }
    }
    return $rows
}
function New-Peer([string]$RoleName, [hashtable]$Extra = @{}) {
    $base = @{
        issue = 48
        instanceId = $caseName
        role = $RoleName
        measurement = 'Motion'
        validated = $true
        passed = $true
        checks = @(@{ name = $m2Needle; passed = $true }, @{ name = 'original trail zone checks completed'; passed = $true })
        arenaRequested = $true
        arenaIdentityOk = $true
        arenaEntrance = $true
        config = @{ zoneColliderCount = 3 }
        zonesSpawned = 0
        queryObserved = 0
        collisionAndDamageUnmodified = $true
        nativeEffectsUnmodified = $true
        targetsMoved = 0
        rows = 0
        rowDrops = 0
        frameDrops = 0
        arenaLayoutHash = 'layout-abc'
        arenaIdentity = 'arena-def'
        arenaRoomIndex = 0
        created = 0
        createdDiscoveredPrefab = 0
        loadCompleteObserved = $true
        zonesDespawned = 0
        worldIds = @(1, 2, 3)
        sightings = @()
        zones = @()
        pulseHeldFrames = 0
        chargeHoldFrames = 0
    }
    return (Merge-Hash $base $Extra)
}
function Write-Run([string]$Root, [hashtable]$BExtra = @{}, [hashtable]$AExtra = @{}, [string[]]$BLogLines = @(), [switch]$NoHostLog, [string[]]$HostLogLines = @(), [switch]$NoMotion, [switch]$NoBaseline, [string]$ProductLogPath = '') {
    $null = New-Item -ItemType Directory -Path (Join-Path $Root 'A') -Force
    $null = New-Item -ItemType Directory -Path (Join-Path $Root 'B') -Force
    $zones = New-ZoneRows
    $bBase = @{ zones = $zones; zonesSpawned = $script:zoneCount; zonesDespawned = $script:zoneCount; rows = $script:zoneCount; rowDrops = 0; queryObserved = $script:zoneCount }
    $aBase = @{ created = $script:throws; createdDiscoveredPrefab = $script:throws; zonesSpawned = $script:zoneCount; zonesDespawned = $script:zoneCount; pulseHeldFrames = 5; chargeHoldFrames = 20 }
    Write-Json (Join-Path (Join-Path $Root 'A') 'projectile-instance.json') (New-Peer 'A' (Merge-Hash $aBase $AExtra))
    Write-Json (Join-Path (Join-Path $Root 'B') 'projectile-instance.json') (New-Peer 'B' (Merge-Hash $bBase $BExtra))
    $bLogPath = Join-Path $Root 'B/product-etgm.log'
    if (@($BLogLines).Count -gt 0) { Set-Content -LiteralPath $bLogPath -Value $BLogLines -Encoding utf8NoBOM }
    else { Set-Content -LiteralPath $bLogPath -Value '' -Encoding utf8NoBOM }
    $hostLogPath = ''
    if (-not $NoHostLog) {
        $hostLogPath = Join-Path $Root 'A/product-etgm.log'
        Set-Content -LiteralPath $hostLogPath -Value $HostLogLines -Encoding utf8NoBOM
    }
    $motionPath = Join-Path $Root 'analysis/motion-analysis-trail-zone-delayed-hit.json'
    if (-not $NoMotion) { Write-Json $motionPath @{ schema = 2; reportOnly = $true; analysisMode = 'motion'; verdict = 'VALID'; rolesMetrics = @{}; reasons = @(); declaredUncovered = @(); declaredCoverage = @() } }
    $baselinePath = Join-Path $Root 'baseline-A.json'
    if (-not $NoBaseline) { Write-Json $baselinePath @{ zonesSpawned = $script:zoneCount; pulseHeldFrames = 5; chargeHoldFrames = 20 } }
    return [ordered]@{ ProductLog = $(if ([string]::IsNullOrWhiteSpace($ProductLogPath)) { $bLogPath } else { $ProductLogPath }); HostLog = $hostLogPath; Motion = $(if (-not $NoMotion) { $motionPath } else { '' }); Baseline = $(if (-not $NoBaseline) { $baselinePath } else { '' }) }
}
function Build-BLog() {
    $lines = @()
    for ($i = 0; $i -lt $script:zoneCount; $i++) {
        $id = [int][math]::Floor($i / $script:perId) + 1
        $n = ($i % $script:perId) + 1
        $lines += (New-SpawnLine 0 $id $n ([math]::Round(10.0 + $i * 0.5, 1)) ([math]::Round(20.0 + $i * 0.25, 1)) (100 + $i * 7))
    }
    return $lines
}
function Build-HostLog() {
    $lines = @()
    for ($i = 0; $i -lt $script:zoneCount; $i++) {
        $id = [int][math]::Floor($i / $script:perId) + 1
        $n = ($i % $script:perId) + 1
        $lines += (New-SpawnLine 1 $id $n ([math]::Round(30.0 + $i * 0.5, 1)) ([math]::Round(40.0 + $i * 0.25, 1)) (900 + $i * 3))
    }
    return $lines
}

function Invoke-D7([string]$Name, [string]$RunRoot, $Paths, [string]$ProductLogOverride, [int]$ExpectedExit, [string]$ExpectedVerdict, [string]$ExpectEntry) {
    $analysisOut = Join-Path $Out ('analysis/' + $Name)
    $productLog = if (-not [string]::IsNullOrWhiteSpace($ProductLogOverride)) { $ProductLogOverride } else { $Paths.ProductLog }
    $arguments = @('-NoProfile', '-File', $Analyzer, '-Run', $RunRoot, '-Out', $analysisOut, '-ProductLog', $productLog, '-Throws', $script:throws, '-ExpectedZonesA', $script:zoneCount)
    if (-not [string]::IsNullOrWhiteSpace($Paths.HostLog)) { $arguments += @('-HostProductLog', $Paths.HostLog) }
    if (-not [string]::IsNullOrWhiteSpace($Paths.Motion)) { $arguments += @('-MotionAnalysis', $Paths.Motion) }
    if (-not [string]::IsNullOrWhiteSpace($Paths.Baseline)) { $arguments += @('-BaselineA', $Paths.Baseline) }
    & $pwsh @arguments | Out-Null
    $exit = $LASTEXITCODE
    $jsonPath = Join-Path $analysisOut ('trail-zone-pairing-' + $caseName + '.json')
    $json = $null
    if (Test-Path -LiteralPath $jsonPath) { $json = Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json }
    $ok = ($null -ne $json) -and ($exit -eq $ExpectedExit) -and ([string]$json.verdict -ceq $ExpectedVerdict)
    Check $ok ("$Name exit/verdict (exit=$exit verdict=$(if($null -ne $json){$json.verdict}else{'<missing>'}) expected=$ExpectedExit/$ExpectedVerdict)")
    if ($null -ne $json -and -not [string]::IsNullOrWhiteSpace($ExpectEntry)) {
        $found = $false
        foreach ($criterion in @($json.criteria)) {
            foreach ($entry in @($criterion.entries)) {
                if ((([string]$entry.name) -like ('*' + $ExpectEntry + '*')) -and $entry.status -ne 'PASS') { $found = $true }
            }
        }
        Check $found ("$Name expected entry not PASS: " + $ExpectEntry)
    }
    $script:cases.Add([ordered]@{ name = $Name; exit = $exit; verdict = $(if ($null -ne $json) { [string]$json.verdict } else { $null }) })
    return $json
}

function Get-Criterion($Json, [string]$Id) { return @(@($Json.criteria) | Where-Object { $_.id -ceq $Id })[0] }

# ---------------- positive ----------------
$root = Join-Path $Out 'fixtures/g-z01-valid'
$paths = Write-Run $root -BLogLines (Build-BLog) -HostLogLines (Build-HostLog)
$json = Invoke-D7 'g-z01-valid' $root $paths $null 0 'VALID' ''
CheckEqual $json.reportOnly $true 'g-z01 reportOnly true'
Check ((@($json.PSObject.Properties.Name) -notcontains 'productVerdict') -and (@($json.PSObject.Properties.Name) -notcontains 'productPass')) 'g-z01 no product PASS/FAIL field'
CheckEqual $json.pairing.paired $zoneCount 'g-z01 paired zones'
CheckEqual $json.pairing.maxFrameDelta 0 'g-z01 maxFrameDelta 0'
CheckEqual (Get-Criterion $json 'D7-C7').status 'UNCOVERED' 'g-z01 C7 structural UNCOVERED'
CheckEqual (Get-Criterion $json 'D7-C7').structural $true 'g-z01 C7 structural flag'
CheckEqual (Get-Criterion $json 'D7-C5').status 'PASS' 'g-z01 C5 PASS'
CheckEqual (Get-Criterion $json 'D7-C1').status 'PASS' 'g-z01 C1 PASS'
CheckEqual (Get-Criterion $json 'D7-M2').status 'PASS' 'g-z01 M2 PASS'

# ---------------- negatives ----------------
$root = Join-Path $Out 'fixtures/n-z01-b-zones-zero'
$paths = Write-Run $root -BExtra @{ zonesSpawned = 0; zonesDespawned = 0; rows = 0; zones = @() } -BLogLines (Build-BLog) -HostLogLines (Build-HostLog)
$null = Invoke-D7 'n-z01-b-zones-zero' $root $paths $null 2 'INVALID' 'B:zones-spawned>0'
$root = Join-Path $Out 'fixtures/n-z02-pairing-missing'
$bLog = Build-BLog
$bLog = @($bLog | Select-Object -Skip 2)
$paths = Write-Run $root -BLogLines $bLog -HostLogLines (Build-HostLog)
$null = Invoke-D7 'n-z02-pairing-missing' $root $paths $null 3 'UNCOVERED' 'pairing:1to1'
$root = Join-Path $Out 'fixtures/n-z03-frame-delta'
$bLog = Build-BLog
$bLog[3] = New-SpawnLine 0 1 4 ([math]::Round(10.0 + 3 * 0.5, 1)) ([math]::Round(20.0 + 3 * 0.25, 1)) (100 + 3 * 7 + 1)
$paths = Write-Run $root -BLogLines $bLog -HostLogLines (Build-HostLog)
$null = Invoke-D7 'n-z03-frame-delta' $root $paths $null 2 'INVALID' 'pairing:frame-delta-zero'
$root = Join-Path $Out 'fixtures/n-z04-pos-delta'
$bLog = Build-BLog
$bLog[4] = New-SpawnLine 0 1 5 ([math]::Round(10.0 + 4 * 0.5, 1) + 0.5) ([math]::Round(20.0 + 4 * 0.25, 1)) (100 + 4 * 7)
$paths = Write-Run $root -BLogLines $bLog -HostLogLines (Build-HostLog)
$null = Invoke-D7 'n-z04-pos-delta' $root $paths $null 2 'INVALID' 'pairing:pos-delta'
$root = Join-Path $Out 'fixtures/n-z05-truncated'
$bLog = @(Build-BLog) + @('[trailzone] truncated=1 total=99 skipped=0 failed=0')
$paths = Write-Run $root -BLogLines $bLog -HostLogLines (Build-HostLog)
$null = Invoke-D7 'n-z05-truncated' $root $paths $null 3 'UNCOVERED' 'B:log'
$root = Join-Path $Out 'fixtures/n-z06-missing-log'
$paths = Write-Run $root -BLogLines (Build-BLog) -HostLogLines (Build-HostLog)
$missingLog = Join-Path $root 'B/does-not-exist.log'
$null = Invoke-D7 'n-z06-missing-log' $root $paths $missingLog 3 'UNCOVERED' 'B:log'
$root = Join-Path $Out 'fixtures/n-z07-bad-line'
$bLog = @(Build-BLog) + @('[trailzone] spawn slot=0 id=1 n=1 prefab=HeatBusterTrail pos=bad,1 frame=100 dmg=0 fire=0')
$paths = Write-Run $root -BLogLines $bLog -HostLogLines (Build-HostLog)
$null = Invoke-D7 'n-z07-bad-line' $root $paths $null 2 'INVALID' 'bad-spawn-lines'
$root = Join-Path $Out 'fixtures/n-z08-rows-mismatch'
$paths = Write-Run $root -BExtra @{ rows = ($zoneCount - 1) } -BLogLines (Build-BLog) -HostLogLines (Build-HostLog)
$null = Invoke-D7 'n-z08-rows-mismatch' $root $paths $null 2 'INVALID' 'rows-rowdrops'
$root = Join-Path $Out 'fixtures/n-z09-self-drive'
$selfDriveChecks = @(@{ name = $m2Needle; passed = $false }, @{ name = 'original trail zone checks completed'; passed = $true })
$paths = Write-Run $root -BExtra @{ checks = $selfDriveChecks } -BLogLines (Build-BLog) -HostLogLines (Build-HostLog)
$null = Invoke-D7 'n-z09-self-drive' $root $paths $null 2 'INVALID' 'client-no-self-drive'
$root = Join-Path $Out 'fixtures/n-z10-no-baseline'
$paths = Write-Run $root -BLogLines (Build-BLog) -HostLogLines (Build-HostLog) -NoBaseline
$null = Invoke-D7 'n-z10-no-baseline' $root $paths $null 3 'UNCOVERED' 'counts-vs-baseline'
$root = Join-Path $Out 'fixtures/n-z12-a-created-zero'
$paths = Write-Run $root -AExtra @{ created = 0; createdDiscoveredPrefab = 0 } -BLogLines (Build-BLog) -HostLogLines (Build-HostLog)
$null = Invoke-D7 'n-z12-a-created-zero' $root $paths $null 2 'INVALID' 'A:created>=1'

# ---------------- reproducible verdicts (frame-delta INVALID and truncated UNCOVERED re-run) ----------------
$repro = @()
foreach ($name in @('n-z03-frame-delta', 'n-z05-truncated')) {
    $runRoot = Join-Path $Out ('fixtures/' + $name)
    $analysisOut = Join-Path $Out ('analysis/' + $name + '-repro')
    $paths = [ordered]@{ ProductLog = (Join-Path $runRoot 'B/product-etgm.log'); HostLog = (Join-Path $runRoot 'A/product-etgm.log'); Motion = (Join-Path $runRoot 'analysis/motion-analysis-trail-zone-delayed-hit.json'); Baseline = (Join-Path $runRoot 'baseline-A.json') }
    & $pwsh -NoProfile -File $Analyzer -Run $runRoot -Out $analysisOut -ProductLog $paths.ProductLog -HostProductLog $paths.HostLog -MotionAnalysis $paths.Motion -BaselineA $paths.Baseline -Throws $throws -ExpectedZonesA $zoneCount | Out-Null
    $exit = $LASTEXITCODE
    $jsonPath = Join-Path $analysisOut ('trail-zone-pairing-' + $caseName + '.json')
    $verdict = if (Test-Path -LiteralPath $jsonPath) { [string](Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json).verdict } else { '<missing>' }
    Check (($name -eq 'n-z03-frame-delta' -and $exit -eq 2 -and $verdict -ceq 'INVALID') -or ($name -eq 'n-z05-truncated' -and $exit -eq 3 -and $verdict -ceq 'UNCOVERED')) ('repro:' + $name + ' (exit=' + $exit + ' verdict=' + $verdict + ')')
    $repro += ($name + '=' + $exit + '/' + $verdict)
}
$negativeCount = @($script:cases | Where-Object { $_.name -ne 'g-z01-valid' -and $_.exit -ne 0 }).Count
Check ($negativeCount -ge 6) ('negative controls >=6 (actual=' + $negativeCount + ')')
$uncoveredNegatives = @($script:cases | Where-Object { $_.name -ne 'g-z01-valid' -and $_.exit -eq 3 }).Count
Check ($uncoveredNegatives -ge 2) ('UNCOVERED negatives >=2 (actual=' + $uncoveredNegatives + ')')

$analyzerSha = (Get-FileHash -LiteralPath $Analyzer -Algorithm SHA256).Hash.ToUpperInvariant()
$gateSha = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToUpperInvariant()
$hashInput = (($script:cases | ForEach-Object { $_.name + ':' + $_.exit }) -join '|') + '|' + $analyzerSha + '|' + $gateSha
$deterministicHash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($hashInput))).Replace('-', '')
$script:failures | ForEach-Object { Write-Output ('FAIL ' + $_) }
[ordered]@{ schema = 1; mode = 'gate'; checks = $script:checks; failures = @($script:failures); cases = $script:cases; reproducible = @($repro); analyzerSha256 = $analyzerSha; gateSha256 = $gateSha; deterministicHash = $deterministicHash } | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $Out 'gate-result.json') -Encoding utf8NoBOM
Write-Output ("CHECKS {0} failures {1} deterministicHash {2}" -f $script:checks, $script:failures.Count, $deterministicHash)
if ($script:failures.Count -gt 0) { exit 1 }
exit 0
