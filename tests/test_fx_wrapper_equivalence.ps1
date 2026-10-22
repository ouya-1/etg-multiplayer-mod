#requires -Version 7.0
# #23x D6 offline selftest gate for tests/analyze_fx_wrapper_equivalence.ps1.
# -Gate -Out <fresh dir> builds synthetic trail Performance run trees, runs the analyzer and asserts
# VALID/INVALID/UNCOVERED per case. Acceptance: positive VALID + >=5 negative controls with >=2
# reproducible FAIL; profile=Full => INVALID is kept (wrapper cannot forward -ProbeProfile).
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
if ([string]::IsNullOrWhiteSpace($Analyzer)) { $Analyzer = Join-Path $PSScriptRoot 'analyze_fx_wrapper_equivalence.ps1' }
$Analyzer = [IO.Path]::GetFullPath($Analyzer)
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$null = New-Item -ItemType Directory -Path $Out -Force
$hash = ('AB' * 32)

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

function New-Peer([string]$RoleName, [hashtable]$Extra = @{}) {
    $base = @{
        issue = 48
        instanceId = 'trail-zone-delayed-hit'
        role = $RoleName
        measurement = 'Performance'
        validated = $true
        passed = $true
        checks = @(@{ name = 'original trail zone checks completed'; passed = $true }, @{ name = 'no dropped rows'; passed = $true })
        arenaRequested = $true
        arenaIdentityOk = $true
        arenaEntrance = $true
        config = @{ zoneColliderCount = 3 }
        zonesSpawned = 18
        queryObserved = 18
        collisionAndDamageUnmodified = $true
        nativeEffectsUnmodified = $true
        targetsMoved = 0
        rows = 0
        rowDrops = 0
        frameDrops = 0
        arenaLayoutHash = 'layout-abc'
        arenaIdentity = 'arena-def'
        arenaRoomIndex = 0
        created = $(if ($RoleName -eq 'A') { 6 } else { 0 })
        createdDiscoveredPrefab = $(if ($RoleName -eq 'A') { 6 } else { 0 })
        loadCompleteObserved = $true
        zonesDespawned = 18
        worldIds = @(1, 2, 3)
        sightings = @(@{ worldId = 1; visible = $true }, @{ worldId = 2; visible = $true }, @{ worldId = 3; visible = $true })
        frames = $(if ($RoleName -eq 'A') { 1200 } else { 0 })
        sampleSeconds = $(if ($RoleName -eq 'A') { 20.0 } else { 0.0 })
    }
    return (Merge-Hash $base $Extra)
}
function New-Analysis([hashtable]$RoleA = @{}, [hashtable]$RoleB = @{}, [hashtable]$Top = @{}) {
    $window = @{
        all = @{ p50 = 1.2; p95 = 2.4; p99 = 3.1; max = 4.5; over50 = 0; over100 = 0; over150 = 0 }
        nonGc = @{ p50 = 1.1; p95 = 2.2; p99 = 2.9; max = 4.1; over50 = 0; over100 = 0; over150 = 0 }
        gcFrames = 2
        heapMBps = 0.5
        positiveControl = @{ frames = @{ ok = $true }; p50Ms = @{ ok = $true }; p95Ms = @{ ok = $true } }
    }
    $roleMetricsA = Merge-Hash @{ verdict = 'VALID'; frameRows = 620; crossRows = 640; captureProfile = 'Performance'; windows = @{ load = $window } } $RoleA
    $roleMetricsB = Merge-Hash @{ verdict = 'VALID'; frameRows = 610; crossRows = 630; captureProfile = 'Performance'; windows = @{ load = $window } } $RoleB
    $base = @{
        schema = 2
        reportOnly = $true
        verdict = 'VALID'
        reasons = @()
        declaredUncovered = @()
        declaredCoverage = @()
        analysisMode = 'performance'
        identity = @{ installedHash = $hash; productHash = $hash; checked = $true }
        rolesMetrics = @{ A = $roleMetricsA; B = $roleMetricsB }
    }
    return (Merge-Hash $base $Top)
}

function New-Run([string]$Root, [hashtable]$Result = @{}, [hashtable]$A = @{}, [hashtable]$B = @{}, [hashtable]$Capture = @{}, [hashtable]$Analysis = @{}, [switch]$NoAnalysis) {
    $null = New-Item -ItemType Directory -Path (Join-Path $Root 'A') -Force
    $null = New-Item -ItemType Directory -Path (Join-Path $Root 'B') -Force
    $resultBase = @{ schema = 1; status = 'PASS'; launched = 2; failure = ''; installedHash = $hash; productHash = $hash; probeProfile = 'Performance'; captureProfile = 'Performance'; cameraView = 'room'; head = 'fcdd89c'; completedAt = '2026-10-22T00:00:00Z' }
    Write-Json (Join-Path $Root 'result.json') (Merge-Hash $resultBase $Result)
    $captureBase = @{ schema = 1; profile = 'Performance'; violations = @(); heavyCollectors = @(); mode = @{ projectileCase = $null; projectileInstance = 'trail-zone-delayed-hit'; floorProgression = $false; fullRun = $false; combat = $false } }
    foreach ($roleName in @('A', 'B')) {
        Write-Json (Join-Path (Join-Path $Root $roleName) 'projectile-instance.json') (New-Peer $roleName $(if ($roleName -eq 'A') { $A } else { $B }))
        Write-Json (Join-Path (Join-Path $Root $roleName) 'capture-profile.json') (Merge-Hash $captureBase $Capture)
        Set-Content -LiteralPath (Join-Path (Join-Path $Root $roleName) 'frame-times.tsv') -Value (@('seconds', 'phase', 'deltaMs', 'gc0', 'heapBytes', 'frame') -join [char]9) -Encoding utf8NoBOM
        Set-Content -LiteralPath (Join-Path (Join-Path $Root $roleName) 'trail-zone-frames.tsv') -Value (@('seconds', 'phase', 'frameMs', 'worldProjectiles', 'gc0', 'frame', 'startTick', 'endTick') -join [char]9) -Encoding utf8NoBOM
    }
    $analysisPath = Join-Path $Root 'analysis/d3-performance-analysis.json'
    if (-not $NoAnalysis) { Write-Json $analysisPath (New-Analysis $A $B $Analysis) }
    return $analysisPath
}

function Get-Criterion($Json, [string]$Id) { return @(@($Json.criteria) | Where-Object { $_.id -ceq $Id })[0] }
function Invoke-D6([string]$Name, [string]$RunRoot, [string]$AnalysisPath, [int]$ExpectedExit, [string]$ExpectedVerdict, [string]$ExpectEntry) {
    $analysisOut = Join-Path $Out ('analysis/' + $Name)
    $arguments = @('-NoProfile', '-File', $Analyzer, '-Run', $RunRoot, '-Out', $analysisOut, '-ExpectedInstalledHash', $hash, '-ExpectedProductSha256', $hash)
    if (-not [string]::IsNullOrWhiteSpace($AnalysisPath)) { $arguments += @('-AnalysisJson', $AnalysisPath) }
    & $pwsh @arguments | Out-Null
    $exit = $LASTEXITCODE
    $jsonPath = Join-Path $analysisOut 'wrapper-equivalence-trail-zone-delayed-hit.json'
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

# ---------------- positive ----------------
$root = Join-Path $Out 'fixtures/g-w01-valid'
$analysisPath = New-Run $root
$json = Invoke-D6 'g-w01-valid' $root $analysisPath 0 'VALID' ''
CheckEqual $json.verdict 'VALID' 'g-w01 verdict'
CheckEqual $json.reportOnly $true 'g-w01 reportOnly true'
Check ((@($json.PSObject.Properties.Name) -notcontains 'productVerdict') -and (@($json.PSObject.Properties.Name) -notcontains 'productPass')) 'g-w01 no product PASS/FAIL field'
Check (@($json.structuralUncovered | Where-Object { ([string]$_).StartsWith('windowBulletFrames') }).Count -eq 1) 'g-w01 windowBulletFrames structural UNCOVERED recorded'
CheckEqual (Get-Criterion $json 'D6-C0').status 'PASS' 'g-w01 C0 PASS'
CheckEqual (Get-Criterion $json 'D6-C1').status 'PASS' 'g-w01 C1 PASS'
CheckEqual (Get-Criterion $json 'D6-C2').status 'PASS' 'g-w01 C2 PASS'
CheckEqual (Get-Criterion $json 'D6-C3').status 'UNCOVERED' 'g-w01 C3 structural UNCOVERED'
CheckEqual (@($json.readings)[0].name) 'capture-camera-view' 'g-w01 camera reading name'
CheckEqual (@($json.readings)[0].value) 'room' 'g-w01 camera reading value'
CheckEqual (@($json.readings)[0].status) 'RECORDED' 'g-w01 camera reading status'
CheckEqual (@($json.readings)[0].verdictAffecting) $false 'g-w01 camera reading non-verdict-affecting'

# ---------------- negatives ----------------
$root = Join-Path $Out 'fixtures/n-w01-empty-window'
$analysisPath = New-Run $root -A @{ frames = 0; sampleSeconds = 0.0 }
$null = Invoke-D6 'n-w01-empty-window' $root $analysisPath 2 'INVALID' 'a-window-proxy'
$root = Join-Path $Out 'fixtures/n-w02-identity-tamper'
$analysisPath = New-Run $root -Result @{ productHash = ('CD' * 32) }
$null = Invoke-D6 'n-w02-identity-tamper' $root $analysisPath 2 'INVALID' 'identity:installed-eq-product'
$root = Join-Path $Out 'fixtures/n-w03-profile-full'
$analysisPath = New-Run $root -Result @{ probeProfile = 'Full' }
$null = Invoke-D6 'n-w03-profile-full' $root $analysisPath 2 'INVALID' 'argv:probe-profile-performance'
# P1 (momus code review): real capture-profile shape = collectors[] with kind=heavy.
$root = Join-Path $Out 'fixtures/n-w04-heavy-collector-real'
$analysisPath = New-Run $root -Capture @{ collectors = @(@{ kind = 'heavy'; name = 'trace' }, @{ kind = 'light'; name = 'gc' }) }
$null = Invoke-D6 'n-w04-heavy-collector-real' $root $analysisPath 2 'INVALID' 'capture-no-heavy-collector'
$root = Join-Path $Out 'fixtures/n-w04b-heavy-collectors-synthetic'
$analysisPath = New-Run $root -Capture @{ heavyCollectors = @('trace') }
$null = Invoke-D6 'n-w04b-heavy-collectors-synthetic' $root $analysisPath 2 'INVALID' 'capture-no-heavy-collector'
$root = Join-Path $Out 'fixtures/n-w05-row-drops'
$analysisPath = New-Run $root -A @{ rowDrops = 2 }
$null = Invoke-D6 'n-w05-row-drops' $root $analysisPath 2 'INVALID' 'peer:row-drops-zero'
$root = Join-Path $Out 'fixtures/n-w06-b-zones-zero'
$analysisPath = New-Run $root -B @{ zonesSpawned = 0; zonesDespawned = 0; queryObserved = 0 }
$null = Invoke-D6 'n-w06-b-zones-zero' $root $analysisPath 2 'INVALID' 'zones-spawned>=1'
$root = Join-Path $Out 'fixtures/n-w07-a-created-zero'
$analysisPath = New-Run $root -A @{ created = 0; createdDiscoveredPrefab = 0 }
$null = Invoke-D6 'n-w07-a-created-zero' $root $analysisPath 2 'INVALID' 'a-created>=1'
$root = Join-Path $Out 'fixtures/n-w08-performance-rows'
$analysisPath = New-Run $root -A @{ rows = 4 }
$null = Invoke-D6 'n-w08-performance-rows' $root $analysisPath 2 'INVALID' 'performance-rows-zero'
$root = Join-Path $Out 'fixtures/n-w09-worldids-mismatch'
$analysisPath = New-Run $root -B @{ worldIds = @(4, 5, 6) }
$null = Invoke-D6 'n-w09-worldids-mismatch' $root $analysisPath 2 'INVALID' 'worldids:shared-set-agrees'
$root = Join-Path $Out 'fixtures/n-w10-analyzer-599'
$analysisPath = New-Run $root -Analysis @{ rolesMetrics = @{ A = @{ verdict = 'INVALID'; frameRows = 599; crossRows = 640; captureProfile = 'Performance'; windows = @{ load = @{ all = @{ p50 = 1; p95 = 2; p99 = 3; max = 4; over50 = 0; over100 = 0; over150 = 0 }; nonGc = @{ p50 = 1; p95 = 2; p99 = 3; max = 4; over50 = 0; over100 = 0; over150 = 0 }; gcFrames = 1; heapMBps = 0.1; positiveControl = @{} } } }; B = @{ verdict = 'VALID'; frameRows = 620; crossRows = 640; captureProfile = 'Performance'; windows = @{ load = @{ all = @{ p50 = 1; p95 = 2; p99 = 3; max = 4; over50 = 0; over100 = 0; over150 = 0 }; nonGc = @{ p50 = 1; p95 = 2; p99 = 3; max = 4; over50 = 0; over100 = 0; over150 = 0 }; gcFrames = 1; heapMBps = 0.1; positiveControl = @{} } } } }; verdict = 'INVALID'; reasons = @(@{ code = 'role-table-too-short'; detail = 'frame-times:n=599' }) }
$null = Invoke-D6 'n-w10-analyzer-599' $root $analysisPath 2 'INVALID' 'analysis:'
$root = Join-Path $Out 'fixtures/n-w11-analyzer-missing-split'
$analysisPath = New-Run $root -Analysis @{ rolesMetrics = @{ A = @{ verdict = 'VALID'; frameRows = 620; crossRows = 640; captureProfile = 'Performance'; windows = @{ load = @{ all = @{ p50 = 1; p95 = 2; p99 = 3; max = 4; over50 = 0; over100 = 0; over150 = 0 }; gcFrames = 1; heapMBps = 0.1; positiveControl = @{ frames = @{ ok = $true } } } } }; B = @{ verdict = 'VALID'; frameRows = 620; crossRows = 640; captureProfile = 'Performance'; windows = @{ load = @{ all = @{ p50 = 1; p95 = 2; p99 = 3; max = 4; over50 = 0; over100 = 0; over150 = 0 }; nonGc = @{ p50 = 1; p95 = 2; p99 = 3; max = 4; over50 = 0; over100 = 0; over150 = 0 }; gcFrames = 1; heapMBps = 0.1; positiveControl = @{ frames = @{ ok = $true } } } } } } }
$null = Invoke-D6 'n-w11-analyzer-missing-split' $root $analysisPath 2 'INVALID' 'percentile-and-split'
$root = Join-Path $Out 'fixtures/n-w12-no-analysis'
$analysisPath = New-Run $root -NoAnalysis
$null = Invoke-D6 'n-w12-no-analysis' $root '' 3 'UNCOVERED' 'delegated:analyzer-json'

# P2 (momus code review): an A source id without a B sighting is UNCOVERED (zone identity not bound),
# not a silent PASS; visible=false stays INVALID.
$root = Join-Path $Out 'fixtures/n-w13-sightings-unbound'
$analysisPath = New-Run $root -B @{ sightings = @(@{ worldId = 1; visible = $true }, @{ worldId = 2; visible = $true }) }
$null = Invoke-D6 'n-w13-sightings-unbound' $root $analysisPath 3 'UNCOVERED' 'worldids:visible-resource'

# sisyphus camera-view requirement: native camera view is a record-only warning; the verdict stays VALID.
$root = Join-Path $Out 'fixtures/n-w14-camera-native'
$analysisPath = New-Run $root -Result @{ cameraView = 'native' }
$json = Invoke-D6 'n-w14-camera-native' $root $analysisPath 0 'VALID' ''
CheckEqual (@($json.readings)[0].status) 'RECORDED_WARNING' 'n-w14 camera native status'
Check ((@($json.readings)[0].note) -like '*not directly comparable*') 'n-w14 camera native warning note'

# ---------------- reproducible FAIL (two of the negatives re-run) ----------------
$repro = @()
foreach ($name in @('n-w03-profile-full', 'n-w06-b-zones-zero')) {
    $runRoot = Join-Path $Out ('fixtures/' + $name)
    $analysisOut = Join-Path $Out ('analysis/' + $name + '-repro')
    & $pwsh -NoProfile -File $Analyzer -Run $runRoot -Out $analysisOut -ExpectedInstalledHash $hash -ExpectedProductSha256 $hash -AnalysisJson (Join-Path $runRoot 'analysis/d3-performance-analysis.json') | Out-Null
    $exit = $LASTEXITCODE
    $jsonPath = Join-Path $analysisOut 'wrapper-equivalence-trail-zone-delayed-hit.json'
    $verdict = if (Test-Path -LiteralPath $jsonPath) { [string](Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json).verdict } else { '<missing>' }
    Check (($exit -eq 2) -and ($verdict -ceq 'INVALID')) ('repro:' + $name + ' (exit=' + $exit + ' verdict=' + $verdict + ')')
    $repro += ($name + '=' + $exit + '/' + $verdict)
}
$negativeCount = @($script:cases | Where-Object { $_.name -ne 'g-w01-valid' -and $_.exit -ne 0 }).Count
Check ($negativeCount -ge 5) ('negative controls >=5 (actual=' + $negativeCount + ')')
$reproFail = @($repro | Where-Object { $_ -like '*=2/INVALID' }).Count
Check ($reproFail -ge 2) ('reproducible FAIL >=2 (actual=' + $reproFail + ')')

$analyzerSha = (Get-FileHash -LiteralPath $Analyzer -Algorithm SHA256).Hash.ToUpperInvariant()
$gateSha = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToUpperInvariant()
$hashInput = (($script:cases | ForEach-Object { $_.name + ':' + $_.exit }) -join '|') + '|' + $analyzerSha + '|' + $gateSha
$deterministicHash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($hashInput))).Replace('-', '')
$script:failures | ForEach-Object { Write-Output ('FAIL ' + $_) }
[ordered]@{ schema = 1; mode = 'gate'; checks = $script:checks; failures = @($script:failures); cases = $script:cases; reproducible = @($repro); analyzerSha256 = $analyzerSha; gateSha256 = $gateSha; deterministicHash = $deterministicHash } | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $Out 'gate-result.json') -Encoding utf8NoBOM
Write-Output ("CHECKS {0} failures {1} deterministicHash {2}" -f $script:checks, $script:failures.Count, $deterministicHash)
if ($script:failures.Count -gt 0) { exit 1 }
exit 0
