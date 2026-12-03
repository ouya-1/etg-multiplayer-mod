param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build/609-mech-explosions-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Path $OutputDirectory

function Get-Member([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing product member: $Signature" }
    $open = $Text.IndexOf('{', $start)
    $depth = 1
    $position = $open + 1
    while ($position -lt $Text.Length -and $depth -gt 0) {
        if ($Text[$position] -eq '{') { $depth++ }
        elseif ($Text[$position] -eq '}') { $depth-- }
        $position++
    }
    if ($depth -ne 0) { throw "Unbalanced product member: $Signature" }
    return $Text.Substring($start, $position - $start)
}

$capture = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerNativeExplosionCapture.cs'))
$visual = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerEnemyExplosionVisuals.cs'))
$members = [Collections.Generic.List[string]]::new()
$members.Add((Get-Member $capture 'private sealed class NativeExplosionScope'))
$captureStart = $capture.IndexOf('[ThreadStatic] private static NativeExplosionScope nativeExplosionScope;')
$captureEnd = $capture.IndexOf('private void InstallNativeExplosionHooks(')
$members.Add($capture.Substring($captureStart, $captureEnd - $captureStart))
foreach ($signature in @('private void NativeExplosionObservationFailed(', 'private bool NativeExplosionScopeCurrent(',
    'private static IEnumerator ScopeNativeExplosion(', 'private static void NativeMechDeathExplosionsPostfix(',
    'private static void NativeExplosionSpawnPostfix(', 'private EnemyExplosionWire.Frame NativeExplosionFrame(',
    'private void FlushNativeExplosionSpawns(', 'private static void NativeExplosionDespawnPrefix(')) {
    $members.Add((Get-Member $capture $signature))
}
$visualStart = $visual.IndexOf('private sealed class ExplosionSend')
$visualEnd = $visual.IndexOf('private long explosionSoundPlayed')
$members.Add($visual.Substring($visualStart, $visualEnd - $visualStart))
foreach ($signature in @('private void QueueEnemyExplosionVisual(', 'private void HandleEnemyExplosionVisual(',
    'private void DrainPendingEnemyExplosionVisuals(', 'private static bool ExplosionVisualPrefabSafe(',
    'private string ExplosionVisualPrefabRejection(', 'private void PresentNativeExplosionVisual(',
    'private void DestroyExplosionView(', 'private void ClearEnemyExplosionVisuals(')) {
    $members.Add((Get-Member $visual $signature))
}
$product = Join-Path $OutputDirectory 'ProductMembers.cs'
[IO.File]::WriteAllText($product,
    "using System; using System.Collections; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($members -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $OutputDirectory 'MechDeathExplosionsTests.exe'
$arguments = @('/nologo', '/utf8output', '/langversion:5', "/out:$executable", $product,
    (Join-Path $project 'src/EtgMultiplayerEnemyExplosionWire.cs'),
    (Join-Path $project 'src/EtgMultiplayerWorkScheduler.cs'),
    (Join-Path $project 'src/EtgMultiplayerScopedNativeIterator.cs'),
    (Join-Path $project 'tests/EnemyExplosionLifecycleTests.cs'))
& $compiler @arguments
if ($LASTEXITCODE -ne 0) { throw 'Mech death explosions test compilation failed' }
& $executable
if ($LASTEXITCODE -ne 0) { throw 'Mech death explosions tests failed' }
Write-Output 'MECH_DEATH_EXPLOSIONS PASS offlineOnly=True'
