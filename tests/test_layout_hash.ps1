param([Parameter(Mandatory=$true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists' }
$inputDirectory = Join-Path $output 'input'
$null = New-Item -ItemType Directory -Path $inputDirectory
$source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerHostCheckpointState.cs'))
$method = [regex]::Match($source, '(?s)        private sealed class LayoutRoomText\s.*?private static uint CheckpointLayoutHash\(\)\s*\{.*?\r?\n        \}').Value
if (-not $method) { throw 'Product CheckpointLayoutHash body missing' }
$wrapper = "using System;`nusing System.Collections.Generic;`nusing System.Globalization;`nusing System.Text;`nusing Dungeonator;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $method + "`n} }`n"
[IO.File]::WriteAllText((Join-Path $inputDirectory 'LayoutHashProduct.cs'), $wrapper, [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LayoutHashTests.cs') -Destination (Join-Path $inputDirectory 'LayoutHashTests.cs')
$buildDirectory = Join-Path $output 'build'
& (Join-Path $project 'tools/build_review_candidate.ps1') -SourceDirectory $inputDirectory -RetainCandidate -OutputDirectory $buildDirectory | Out-Host
$build = Get-Content -LiteralPath (Join-Path $buildDirectory 'result.json') -Raw | ConvertFrom-Json
if (-not $build.ok) { throw 'Layout hash test compilation failed' }
$writer = [IO.StringWriter]::new()
$priorConsole = [Console]::Out
try {
    [Console]::SetOut($writer)
    $assembly = [Reflection.Assembly]::LoadFile($build.retained.path)
    $exit = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Main').Invoke($null, @())
} finally { [Console]::SetOut($priorConsole) }
$text = $writer.ToString()
$writer.Dispose()
[IO.File]::WriteAllText((Join-Path $output 'tests.txt'), $text, [Text.UTF8Encoding]::new($false))
Write-Host $text
if ($exit -ne 0) { throw 'Layout hash equivalence test failed' }
[ordered]@{passed=$true; nativeUnityExecution=$false; source='src/EtgMultiplayerHostCheckpointState.cs'; method='CheckpointLayoutHash'; builder='tools/build_review_candidate.ps1'; runtime=[Environment]::Version.ToString()} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
$global:LASTEXITCODE = 0
