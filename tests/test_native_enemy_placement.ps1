$ErrorActionPreference = 'Stop'
# #343: client wall mimic placement must configure at the pre-exile position.
$root = Split-Path $PSScriptRoot -Parent
$run = Join-Path $root ('build/native-enemy-placement-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($file in @('src/EtgMultiplayerNativeEnemyPlacement.cs','src/EtgMultiplayerNativeEnemyQuarantine.cs',
    'src/EtgMultiplayerMod.cs','tests/NativeEnemyPlacementTests.cs','tests/test_native_enemy_placement.ps1','tests/RealPlayProbe.cs')) {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $inputs
}
Get-ChildItem -LiteralPath $inputs -File | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerNativeEnemyPlacement.cs'))
$quarantine = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerNativeEnemyQuarantine.cs'))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
function Invoke-Case([string]$Name, [string]$Text, [string]$Expected = '') {
    $cs = Join-Path $run "$Name.cs"
    $quarantineCs = Join-Path $run "$Name-quarantine.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    [IO.File]::WriteAllText($quarantineCs, $quarantine)
    & $csc /nologo /langversion:5 /utf8output "/out:$exe" $cs $quarantineCs (Join-Path $inputs 'NativeEnemyPlacementTests.cs')
    if ($LASTEXITCODE) { throw "Compilation failed $Name" }
    $log = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($log -match '^NATIVE-PLACEMENT checks=')) { throw "Incomplete case $Name" }
    if ($Expected) {
        if ($exit -eq 0 -or -not ($log -like "*$Expected*")) { throw "Mutation survived $Name" }
    } elseif ($exit -ne 0) { throw "Baseline failed: $log" }
}
Invoke-Case baseline $source
$mutants = @(
    @('no-undo', 'if (__state != null) __state.transform.position -= __state.ExileOffset;', '{}', 'FAIL exiled wall mimic placement completes'),
    @('no-restore', '__state.transform.position += __state.ExileOffset;', '', 'FAIL exiled actor returns to exile with the native snap kept'),
    @('swallow-error', 'return __exception;', 'return null;', 'FAIL native placement error still propagates'),
    @('fixed-offset', '__state.transform.position -= __state.ExileOffset;', '__state.transform.position -= new Vector3(500f, 500f, 0f);', 'FAIL repeated exile undone in full'),
    @('wrong-target', '"ConfigureOnPlacement"', '"Start"', 'FAIL hook installed on native wall mimic placement'),
    @('quarantine-register-filter', 'return enemy.GetComponent<NativeEnemyQuarantine>() == null;', 'return true;', 'FAIL quarantined local actor is not an active room enemy'),
    @('quarantine-register-hook', 'typeof(RoomHandler), "RegisterEnemy"', 'typeof(RoomHandler), "DeregisterEnemy"', 'FAIL quarantine registration hook installed at the native room boundary')
)
foreach ($m in $mutants) {
    if (-not $source.Contains($m[1])) { throw "Missing mutation anchor $($m[0])" }
    Invoke-Case $m[0] $source.Replace($m[1], $m[2]) $m[3]
    Write-Host "MUTATION-REJECTED $($m[0])"
}
# Product wiring: the exile records its offset and the hook is installed with the other native hooks.
$mod = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerMod.cs'))
$probe = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayProbe.cs'))
$exile = [regex]::Match($mod, 'if \(firstExile\)\s*\{\s*actor\.transform\.position \+= NativeEnemyExileOffset;\s*quarantine\.ExileOffset \+= NativeEnemyExileOffset;\s*\}')
if (-not $exile.Success) { throw 'Exile does not record its offset' }
if (([regex]::Matches($mod, 'NativeEnemyExileOffset')).Count -ne 3) { throw 'Unexpected exile offset uses' }
if (-not $mod.Contains('try { InstallNativeEnemyPlacementHooks(h); }')) { throw 'Missing installation wiring' }
if (-not $probe.Contains('typeof(WallMimicController), "ConfigureOnPlacement",')) { throw 'Missing native audit wiring' }
@{ passed=$true; checks=19; mutationCount=$mutants.Count; nativeUnityExecution=$false;
    experience='Offline placement contract only; native floor generation is verified separately.' } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $run 'baseline.log')
Write-Host "NATIVE-PLACEMENT-EVIDENCE $run"
