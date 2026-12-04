$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$run = Join-Path $root ('build/native-enemy-obstacles-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($file in @('src/EtgMultiplayerNativeEnemyObstacles.cs','src/EtgMultiplayerNativeEnemyQuarantine.cs',
    'src/EtgMultiplayerMod.cs','tests/NativeEnemyObstacleTests.cs','tests/test_native_enemy_obstacles.ps1','tests/RealPlayProbe.cs')) {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $inputs
}
$source = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerNativeEnemyObstacles.cs'))
$quarantine = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerNativeEnemyQuarantine.cs'))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
function Invoke-Case([string]$Name, [string]$Text, [string]$Owner, [string]$Expected = '') {
    $cs = Join-Path $run "$Name.cs"
    $ownerCs = Join-Path $run "$Name-owner.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    [IO.File]::WriteAllText($ownerCs, $Owner)
    & $csc /nologo /langversion:5 /utf8output "/out:$exe" $cs $ownerCs (Join-Path $inputs 'NativeEnemyObstacleTests.cs')
    if ($LASTEXITCODE) { throw "Compilation failed $Name" }
    $log = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($log -match '^NATIVE-OBSTACLE checks=')) { throw "Incomplete case $Name" }
    if ($Expected) {
        if ($exit -eq 0 -or -not ($log -like "*$Expected*")) { throw "Mutation survived $Name" }
    } elseif ($exit -ne 0) { throw "Baseline failed: $log" }
}
Invoke-Case baseline $source $quarantine
$mutants = @(
    @('late-registration', 'if (owner.GetComponent<NativeEnemyQuarantine>() != null) return false;', '{}', 'FAIL late quarantined placement never registers'),
    @('native-placement-disabled', 'if (__instance == null) return true;', 'return false;', 'FAIL unmarked native placement preserved'),
    @('child-missed', 'owner = owner.parent', 'owner = null', 'FAIL nested owned blocker suppressed'),
    @('wrong-room-clear', 'Pathfinder.Instance.DeregisterObstacle(cells[j], room);', 'cells[j].Clear();', 'FAIL preexisting entries removed from original registered rooms'),
    @('forgot-deregister', 'Pathfinder.Instance.DeregisterObstacle(cells[j], room);', '{}', 'FAIL preexisting entries removed from original registered rooms'),
    @('destroy-reference-retained', 'quarantineBlockerCells.SetValue(blocker, null);', '', 'FAIL native destroy bookkeeping detached')
)
foreach ($m in $mutants) {
    if (-not $source.Contains($m[1])) { throw "Missing mutation anchor $($m[0])" }
    Invoke-Case $m[0] $source.Replace($m[1], $m[2]) $quarantine $m[3]
    Write-Host "MUTATION-REJECTED $($m[0])"
}
$call = 'EtgMultiplayerPlugin.ReleaseNativeQuarantineObstacles(this);'
if (-not $quarantine.Contains($call)) { throw 'Missing cleanup anchor' }
Invoke-Case cleanup-unwired $source $quarantine.Replace($call, '') 'FAIL preexisting entries removed from original registered rooms'
$scheduleMutants = @(
    @('same-phase', '(GetInstanceID() & 15)', '0', 'FAIL recurring scans stagger by instance identity'),
    @('repeat-obstacles', 'else if (Time.unscaledTime >= refreshAt)', 'else if (true)', 'FAIL warmup hides without repeated subtree scans'),
    @('array-scans', 'GetComponentsInChildren<Renderer>(true, renderers);', 'renderers.Clear(); renderers.AddRange(GetComponentsInChildren<Renderer>(true));', 'FAIL quarantine scans use reusable buffers'),
    @('miss-hierarchy', 'scanRequired = true; }', 'scanRequired = false; }', 'FAIL hierarchy change immediately suppresses new renderers and obstacles')
)
foreach ($mutation in $scheduleMutants) {
    if (-not $quarantine.Contains($mutation[1])) { throw "Missing mutation anchor $($mutation[0])" }
    Invoke-Case $mutation[0] $source $quarantine.Replace($mutation[1], $mutation[2]) $mutation[3]
    Write-Host "MUTATION-REJECTED $($mutation[0])"
}
$mod = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerMod.cs'))
$probe = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayProbe.cs'))
if (-not $mod.Contains('InstallNativeEnemyObstacleHooks(h);') -or -not $probe.Contains('"NativeQuarantineBlockerPrefix", true)')) {
    throw 'Missing installation/audit wiring'
}
@{ passed=$true; checks=24; mutationCount=11; nativeUnityExecution=$false;
    experience='Offline lifecycle only; FPS, network, stutter and stability not measured.' } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $run 'baseline.log')
Write-Host "NATIVE-OBSTACLE-EVIDENCE $run"
