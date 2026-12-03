#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$NativeSourcePath,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)
$ErrorActionPreference = 'Stop'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE' }
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_TEMP' }
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
$native = [IO.File]::ReadAllText($NativeSourcePath)
$members = foreach ($signature in @('public void ClearVelocity', 'public void ForceReinitializePosition',
    'public void ApplyVelocity', 'public void ApplyFrameVelocity', 'protected virtual void UpdateVelocity')) {
    $matches = [regex]::Matches($native, '(?ms)^\t' + [regex]::Escape($signature) + '\([^)]*\)\r?\n\t\{.*?^\t\}')
    if ($matches.Count -ne 1) { throw "NATIVE_METHOD_NOT_UNIQUE: $signature" }
    $matches[0].Value
}
$update = [regex]::Match($native, '(?ms)^\tprotected override void InvariantUpdate\(float realDeltaTime\)\r?\n\t\{.*?^\t\}').Value
$gate = [regex]::Match($update, '(?ms)^\t\tif \(\(!base.enabled.*?^\t\t\}').Value
$step = [regex]::Match($update, '(?m)^\t\tfloat value = realDeltaTime \* motionMultiplier;\r?\n\t\tvalue = Mathf.Clamp\(value, 0f, 0.1f\);').Value
$motionGate = [regex]::Match($update, '(?m)^\t\tif \(m_currentPosition.z > 0f[^\r\n]*').Value
$ground = [regex]::Match($update, '(?ms)^\t\t\tif \(m_currentPosition.z <= 0f && !isFalling\).*?^\t\t\t\}').Value
$motion = [regex]::Match($update, '(?ms)^\t\t\tnewPosition = m_currentPosition.*?(?=^\t\t\}\r?\n\t\telse\r?\n\t\t\{\r?\n\t\t\tSpeculativeRigidbody newPlatform)').Value
if (-not $update -or -not $gate -or -not $step -or -not $motionGate -or -not $ground -or -not $motion) { throw 'NATIVE_MOTION_SLICE_MISSING' }
$motion = $motion -replace '(?m)^(\s*)newPosition =', '$1Vector3 newPosition ='
$generated = @"
using UnityEngine;
public partial class DebrisObject {
$($members -join "`n")
public void AdvanceNativeMotion(float realDeltaTime) {
$gate
if (isStatic) return;
$step
$motionGate
{
$ground
$motion
}
}
}
"@
$protocol = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs'))
$constants = foreach ($name in @('EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload', 'Magic')) {
    $matches = [regex]::Matches($protocol, '(?m)^        public const \w+ ' + $name + ' = [^;]+;')
    if ($matches.Count -ne 1) { throw "PROTOCOL_CONSTANT_NOT_UNIQUE: $name" }
    $matches[0].Value
}
$generated += "`nnamespace EtgMultiplayer { public static class WireProtocol { $($constants -join "`n") } }"
$null = New-Item -ItemType Directory -Path $run
$nativeSlice = Join-Path $run 'NativeDebrisMotion.cs'
[IO.File]::WriteAllText($nativeSlice, $generated, [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'CorpseMotionTests.exe'
$compileArgs = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', ('/out:' + $exe),
    ('/reference:' + (Join-Path (Split-Path -Parent $compiler) 'System.dll')),
    ('/reference:' + (Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')),
    (Join-Path $SourceDirectory 'EtgMultiplayerCorpses.cs'),
    (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs'), $nativeSlice,
    (Join-Path $PSScriptRoot 'CorpseMotionTests.cs'))
$compileOutput = @(& $compiler @compileArgs 2>&1 | ForEach-Object { [string]$_ })
$compileExit = $LASTEXITCODE
$compileOutput | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
$result = [ordered]@{
    boundary = 'Full Corpses product source plus extracted native Debris motion writeback, gravity and velocity methods; CLR Unity/physics/transport stubs, not game execution.'
    omittedNativeBranches = 'Dungeon collision, rotation, pit tests, grounding callbacks, lifespan and absorption; static gate is a fixture boundary.'
    sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    nativeSourcePath = [IO.Path]::GetFullPath($NativeSourcePath)
    compileCommand = @($compiler) + $compileArgs
    compileExitCode = $compileExit
    runExitCode = $null
    checks = $null
    failures = $null
    runOutput = @()
    cleanup = 'pending; generated files retained until execution ends and ownership/consumer checks complete'
}
if ($compileExit -eq 0) {
    $result.runOutput = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.runExitCode = $LASTEXITCODE
    $summary = [regex]::Match(($result.runOutput -join "`n"), 'CORPSE_MOTION checks=(\d+) failures=(\d+)')
    if ($summary.Success) {
        $result.checks = [int]$summary.Groups[1].Value
        $result.failures = [int]$summary.Groups[2].Value
    }
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
$compileOutput
$result.runOutput
Write-Output "RESULT=$run/result.json"
if ($compileExit -ne 0) { throw 'CORPSE_MOTION_COMPILE_FAILED' }
if ($result.runExitCode -ne 0 -or $null -eq $result.checks) { throw 'CORPSE_MOTION_TEST_FAILED' }
