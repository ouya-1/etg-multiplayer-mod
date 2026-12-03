param([string]$SourceDirectory, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-pickup-reset-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Path $out
$text = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPickups.cs'))
$source = 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$source += [regex]::Match($text, '(?m)^        private readonly List<NetPickup> scratchPickupSnapshot = [^;]+;').Value
foreach ($name in @('QueuePickupOutcome', 'ClearFloorPickupAcquisitions', 'ClearDeferredPickupOutcomes', 'ClearPickupState', 'ResetPickupSession')) {
    $matches = [regex]::Matches($text, '(?ms)^        private void ' + $name + '\([^)]*\)\r?\n        \{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $source += $matches[0].Value
}
foreach ($name in @('PickupOutcomeCapacity', 'PickupOutcomeRecoveryInterval', 'DropReceiptWindowSize')) {
    $matches = [regex]::Matches($text, '(?m)^        private const \w+ ' + $name + ' = [^;]+;')
    if ($matches.Count -ne 1) { throw "Field extraction mismatch: $name" }
    $source += $matches[0].Value
}
$window = [regex]::Match($text, '(?ms)^        private sealed class DropReceiptWindow\r?\n        \{.*?^        \}')
if (!$window.Success) { throw 'Missing drop receipt window' }
$source += $window.Value
$source += '}}'
$generated = Join-Path $out 'PickupSessionResetProduct.cs'
[IO.File]::WriteAllText($generated, $source)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'PickupSessionResetTests.exe'
& $compiler -nologo -noconfig -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" $generated (Join-Path $PSScriptRoot 'PickupSessionResetTests.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
$compileExit = $LASTEXITCODE
$runExit = $null
if ($compileExit -eq 0) {
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'run.log')
    $runExit = $LASTEXITCODE
}
[ordered]@{ passed = $compileExit -eq 0 -and $runExit -eq 0; compileExit = $compileExit; runExit = $runExit;
    sourceDirectory = $SourceDirectory; nativeUnityExecution = $false;
    scope = 'Extracted product ClearPickupState and ResetPickupSession; other world cleanup boundaries are stubs.' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if ($compileExit -ne 0 -or $runExit -ne 0) { throw "Pickup reset regression failed: $out" }
