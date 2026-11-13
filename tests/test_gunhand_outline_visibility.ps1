param([string]$SourcePath = '')

# refs #939 / parent #928: offline only; full product Prepare + Apply, native factory stub.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourcePath) { $SourcePath = Join-Path $project 'src/EtgMultiplayerEnemyVisuals.cs' }
$source = (Get-Item -LiteralPath $SourcePath).FullName
$fixture = Join-Path $PSScriptRoot 'GunHandOutlineVisibilityTests.cs'
$run = Join-Path ([IO.Path]::GetTempPath()) ('etg-939-gunhand-outline-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
Write-Output "GUNHAND-OUTLINE-OUTPUT $run"
$text = [IO.File]::ReadAllText($source)

function Extract([string]$Pattern) {
    $found = [regex]::Matches($text, $Pattern)
    if ($found.Count -ne 1) { throw "Extraction mismatch: $Pattern" }
    $found[0].Value
}

$stack = Extract '(?ms)^        private sealed class ReplicaGunHandStack\s*\{.*?^        \}'
$prepare = Extract '(?ms)^        private void PrepareReplicaGunHands\(ReplicaStackView view\)\s*\{.*?^        \}'
$apply = Extract '(?ms)^        private void ApplyReplicaGunHandControllers\(ReplicaStackView view, bool gunVisible, bool handVisible\)\s*\{.*?^        \}'
$code = 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    $stack + [Environment]::NewLine + $prepare + [Environment]::NewLine + $apply + '} }'
$slice = Join-Path $run 'ProductSlice.cs'
$exe = Join-Path $run 'GunHandOutlineVisibilityTests.exe'
[IO.File]::WriteAllText($slice, $code)
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$compileOutput = & $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $slice $fixture 2>&1 | Out-String
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $run 'compile.log'), $compileOutput)
if ($compileExit -ne 0) { throw "GunHand outline compilation failed; see $run/compile.log" }
Write-Output 'GUNHAND-OUTLINE-COMPILE PASS CSharp=5 nativeUnityExecution=False'
$output = & $exe 2>&1 | Out-String
$testExit = $LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $run 'test.log'), $output)
Write-Output $output.TrimEnd()
exit $testExit
