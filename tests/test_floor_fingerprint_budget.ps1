param([switch]$CompareBaseline)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$modes = if ($CompareBaseline) { 'baseline','candidate' } else { 'candidate' }
foreach ($mode in $modes) {
    $sources = foreach ($name in 'EtgMultiplayerMod','EtgMultiplayerHostCheckpointState') {
        if ($mode -eq 'candidate') { [IO.File]::ReadAllText((Join-Path $project "src/$name.cs")) }
        else {
            git -C $project show "31e4cd65:src/$name.cs" | Out-String
            if ($LASTEXITCODE) { throw "Missing baseline source $name" }
        }
    }
    $logger = [regex]::Match($sources[0], '(?s)private int floorFingerprintLogged.*?private void LogFloorFingerprint\(\).*?\r?\n        \}').Value
    $hash = [regex]::Match($sources[1], '(?s)(?:private sealed class LayoutRoomText\s.*?)?private static uint CheckpointLayoutHash\(\).*?\r?\n        \}').Value
    if (!$logger -or !$hash) { throw 'Missing product fingerprint entry' }
    $run = Join-Path $env:TEMP ('etgm-fingerprint-' + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $run
    $product = Join-Path $run 'Fingerprint.cs'
    $dll = Join-Path $run "$mode.dll"
    "using System; using System.Collections.Generic; using System.Globalization; using System.Reflection; using System.Text; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $logger`n$hash } }" | Set-Content -LiteralPath $product -Encoding utf8BOM
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -optimize+ -target:library "-out:$dll" $product (Join-Path $PSScriptRoot 'LayoutHashTests.cs') (Join-Path $PSScriptRoot 'FloorFingerprintBudgetTests.cs')
    if ($LASTEXITCODE) { throw 'Fingerprint fixture compilation failed' }
    $method = [Reflection.Assembly]::LoadFile($dll).GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunFingerprintBudget')
    Write-Host "FLOOR-FINGERPRINT $mode ($run)"
    $code = $method.Invoke($null, @(($mode -eq 'baseline')))
    if ($code) { throw "Fingerprint fixture failed at check $code" }
}
