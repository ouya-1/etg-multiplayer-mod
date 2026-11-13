param(
    [string]$Source = '',
    [string]$HarmonyDirectory = '',
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false;
    boundary = 'Complete finite enemy/floor/key/master-stat product file, protocol and policy plus actual Master pickup diagnostic method; real Harmony patches CLR stat stand-ins only. Game stats, actor/floor/key/master qualification, player run setter, transport, clocks and peer/session owners are stand-ins.' }
try {
    $core = if ($HarmonyDirectory) { (Resolve-Path -LiteralPath $HarmonyDirectory).Path }
        else { Join-Path (Split-Path -Parent $project) 'BepInEx/core' }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $name) -Destination (Join-Path $Out $name)
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $Out 'EnemyKillProgressTests.exe'
    $pickupSource = Get-Content -LiteralPath (Join-Path $Source 'EtgMultiplayerPickups.cs') -Raw
    $signature = 'private void CountMasteryTokenPickup(PlayerController player, PickupState state)'
    $start = $pickupSource.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw 'Master pickup method missing.' }
    $brace = $pickupSource.IndexOf('{', $start)
    $depth = 1
    for ($end = $brace + 1; $end -lt $pickupSource.Length -and $depth -gt 0; $end++) {
        if ($pickupSource[$end] -eq '{') { $depth++ }
        if ($pickupSource[$end] -eq '}') { $depth-- }
    }
    $pickupMethod = Join-Path $Out 'MasterPickupProduct.cs'
    [IO.File]::WriteAllText($pickupMethod, 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
        'private sealed class PickupState { public int pickupId; public byte kind; }' +
        $pickupSource.Substring($start, $end - $start) + '}}', [Text.UTF8Encoding]::new($false))
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $Out '0Harmony.dll')", "/out:$executable",
        (Join-Path $Source 'EtgMultiplayerEnemyKillProgress.cs'), (Join-Path $Source 'EtgMultiplayerProtocol.cs'),
        (Join-Path $Source 'EtgMultiplayerTransportPolicy.cs'), (Join-Path $Source 'EtgMultiplayerReliableStream.cs'),
        (Join-Path $PSScriptRoot 'EnemyKillProgressTests.cs'), $pickupMethod)
    $result.compileCommand = @($compiler) + $arguments
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; see compile.log.' }
    $output = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'test.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    if ($result.testExit -ne 0 -or $result.failures.Count -ne 0 -or $result.checks -ne 136) { throw 'Fixture failed; see test.log.' }
    $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    Write-Output ("ENEMY_KILL_PROGRESS checks={0} failures={1} out={2}" -f $result.checks, $result.failures.Count, $Out)
}
catch {
    $result.failure = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
