param([Parameter(Mandatory=$true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists' }
$inputDirectory = Join-Path $output 'input'
$null = New-Item -ItemType Directory -Path $inputDirectory
$source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerRecoveryState.cs'))
$members = @('recoveryChallengeNoneKnown','recoveryChallengeChangeDepth','CaptureRecoveryChallengeMode',
    'InvalidateRecoveryChallengeMode','RecoveryChallengeChangeBegin','RecoveryChallengeChangeFinished')
$bodies = foreach ($name in $members) {
    $pattern = if ($name.StartsWith('recoveryChallenge')) { '(?m)^        private static (bool|int) ' + $name + ';' }
        else { '(?s)        private static [^\r\n]+ ' + $name + '\([^\r\n]*\)\s*\{.*?\r?\n        \}' }
    $match = [regex]::Match($source, $pattern)
    if (-not $match.Success) { throw ('Product member missing: ' + $name) }
    $match.Value
}
$wrapper = "using System;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($bodies -join "`n") + "`n} }`n"
[IO.File]::WriteAllText((Join-Path $inputDirectory 'RecoveryChallengeProduct.cs'), $wrapper, [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'RecoveryChallengeModeTests.cs') -Destination (Join-Path $inputDirectory 'RecoveryChallengeModeTests.cs')
$buildDirectory = Join-Path $output 'build'
& (Join-Path $project 'tools/build_review_candidate.ps1') -SourceDirectory $inputDirectory -RetainCandidate -OutputDirectory $buildDirectory | Out-Host
$build = Get-Content -LiteralPath (Join-Path $buildDirectory 'result.json') -Raw | ConvertFrom-Json
if (-not $build.ok) { throw 'Recovery challenge test compile failed' }
$assembly = [Reflection.Assembly]::LoadFile($build.retained.path)
$exit = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Main').Invoke($null, @())
if ($exit -ne 0) { throw 'Recovery challenge lifecycle test failed' }
[ordered]@{ passed=$true; nativeUnityExecution=$false; source='src/EtgMultiplayerRecoveryState.cs';
    builder='tools/build_review_candidate.ps1'; scope='Extracted real methods with synthetic native lifecycle boundaries' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
$global:LASTEXITCODE = 0
