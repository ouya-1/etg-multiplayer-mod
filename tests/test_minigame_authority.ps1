param(
    [string]$OutputDirectory,
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [switch]$NegativeControls
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = (Resolve-Path -LiteralPath $SourceRoot).Path
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path (Split-Path -Parent $PSScriptRoot) ('build\minigame-authority-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be a fresh path: $run" }
[void](New-Item -ItemType Directory -Path $run)
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$sources = @(
    'src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerBossChildrenWire.cs',
    'src\EtgMultiplayerPacketSlice.cs',
    'src\EtgMultiplayerMinigameAuthorityWire.cs',
    'src\EtgMultiplayerMinigameAuthorityState.cs',
    'src\EtgMultiplayerParallelPunchoutState.cs'
) | ForEach-Object { Join-Path $project $_ }
$fixture = Join-Path $PSScriptRoot 'MinigameAuthorityWireTests.cs'
$exe = Join-Path $run 'MinigameAuthorityWireTests.exe'
& $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" `
    "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $sources $fixture
if ($LASTEXITCODE -ne 0) { throw "Minigame authority compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Minigame authority regression failed: $run" }
$runtimeSources = $sources + (@(
    'src\EtgMultiplayerCompatPickups.cs',
    'src\EtgMultiplayerCompatCatalogHello.cs',
    'src\EtgMultiplayerCompatWireMap.cs',
    'src\EtgMultiplayerDeferredRewardLedger.cs',
    'src\EtgMultiplayerGroundDropPosition.cs',
    'src\EtgMultiplayerMinigameAuthority.cs'
) | ForEach-Object { Join-Path $project $_ })
# Bind the actual per-plugin field; the CLR fixture supplies native objects, not a lookup implementation.
$field = @(Select-String -LiteralPath (Join-Path $project 'src\EtgMultiplayerIdentity.cs') -Pattern '^\s*private CompatPickupWireMap pickupWireMap;\s*$')
if ($field.Count -ne 1) { throw 'Product pickupWireMap field not found.' }
$boundary = Join-Path $run 'PunchoutMapField.cs'
[IO.File]::WriteAllText($boundary, "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $($field[0].Line) } }")
$runtimeSources += $boundary, (Join-Path $PSScriptRoot 'CompatConsumableTypes.cs')
$runtimeFixture = Join-Path $PSScriptRoot 'MinigameAuthorityRuntimeTests.cs'
$runtimeExe = Join-Path $run 'MinigameAuthorityRuntimeTests.exe'
& $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$runtimeExe" `
    "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $runtimeSources $runtimeFixture
if ($LASTEXITCODE -ne 0) { throw "Minigame runtime compilation failed: $run" }
& $runtimeExe 2>&1 | Tee-Object -FilePath (Join-Path $run 'runtime.log')
if ($LASTEXITCODE -ne 0) { throw "Minigame runtime regression failed: $run" }
if ($NegativeControls) {
    $product = Join-Path $project 'src/EtgMultiplayerMinigameAuthority.cs'
    $original = [IO.File]::ReadAllText($product)
    $controls = [ordered]@{
        'host-downed' = @('if (localDowned || player == null || player.IsGhost', 'if (player == null || player.IsGhost', 'ineligible host tears down own fight: downed')
        'host-ghost' = @('if (localDowned || player == null || player.IsGhost', 'if (localDowned || player == null', 'ineligible host tears down own fight: ghost')
        'host-report' = @('parallelPunchoutActiveSessionId, true, true,', 'parallelPunchoutActiveSessionId, false, false,', 'ineligible host reports finished while living client remains: downed')
        'client-downed' = @('bool cannotPlay = localDowned || player == null', 'bool cannotPlay = player == null', 'ineligible client skips native fight and reports finished: downed')
        'client-ghost' = @('bool cannotPlay = localDowned || player == null || player.IsGhost', 'bool cannotPlay = localDowned || player == null', 'ineligible client skips native fight and reports finished: ghost')
    }
    foreach ($name in $controls.Keys) {
        $mutation = $controls[$name]
        if (!$original.Contains($mutation[0])) { throw "Missing mutation target: $name" }
        $mutant = Join-Path $run "$name.cs"
        [IO.File]::WriteAllText($mutant, $original.Replace($mutation[0], $mutation[1]))
        $mutantSources = @($runtimeSources | Where-Object { $_ -ne $product }) + $mutant
        $mutantExe = Join-Path $run "$name.exe"
        & $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 "-out:$mutantExe" `
            "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $mutantSources $runtimeFixture *> (Join-Path $run "$name-compile.log")
        if ($LASTEXITCODE) { throw "Negative control compile failed: $name" }
        $lines = @(& $mutantExe 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
        $lines | Set-Content -LiteralPath (Join-Path $run "$name-run.log")
        if ($code -ne 1 -or !($lines -like ('*' + $mutation[2]))) { throw "Negative control not caught: $name $lines" }
        Write-Output "NEGATIVE $name caught"
    }
}
Write-Output "MINIGAME-AUTHORITY-EVIDENCE $run"
exit 0
