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
$apply = Extract '(?ms)^        private void ApplyReplicaGunHandControllers\([^)]*\)\s*\{.*?^        \}'
$code = 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    $stack + [Environment]::NewLine + $prepare + [Environment]::NewLine + $apply + '} }'
$slice = Join-Path $run 'ProductSlice.cs'
$exe = Join-Path $run 'GunHandOutlineVisibilityTests.exe'
[IO.File]::WriteAllText($slice, $code)
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$compileOutput = & $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $slice $fixture (Join-Path $project 'src/EtgMultiplayerEnemyGunPoseWire.cs') 2>&1 | Out-String
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $run 'compile.log'), $compileOutput)
if ($compileExit -ne 0) { throw "GunHand outline compilation failed; see $run/compile.log" }
Write-Output 'GUNHAND-OUTLINE-COMPILE PASS CSharp=5 nativeUnityExecution=False'

# #960 dispatch order: the follow must run every tick, so it has to sit before the
# stable-visibility early return in `TickReplicaStackBody` (not inside it).
$bodyStart = $text.IndexOf('private void TickReplicaStackBody')
if ($bodyStart -lt 0) { throw 'TickReplicaStackBody not found' }
$bodyEnd = $text.IndexOf("`n        private ", $bodyStart + 1)
if ($bodyEnd -lt 0) { $bodyEnd = $text.Length }
$body = $text.Substring($bodyStart, $bodyEnd - $bodyStart)
$applyAt = $body.IndexOf('ApplyReplicaGunHandControllers(view, st.gunPose, visible, gunVisible, handVisible);')
$gateAt = $body.IndexOf('if (view.primed && view.stackVisible == visible')
if ($applyAt -lt 0) { throw 'GUNHAND-OUTLINE-ORDER FAIL follow call missing from TickReplicaStackBody' }
if ($gateAt -lt 0) { throw 'GUNHAND-OUTLINE-ORDER FAIL stable-visibility gate missing' }
if ($applyAt -gt $gateAt) { throw 'GUNHAND-OUTLINE-ORDER FAIL follow is behind the stable-visibility early return' }
Write-Output 'GUNHAND-OUTLINE-ORDER PASS follow-precedes-stable-early-return'

$output = & $exe 2>&1 | Out-String
$testExit = $LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $run 'test.log'), $output)
Write-Output $output.TrimEnd()
exit $testExit
