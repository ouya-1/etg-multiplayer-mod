param([Parameter(Mandatory=$true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists' }
$inputDirectory = Join-Path $output 'input'
$null = New-Item -ItemType Directory -Path $inputDirectory
$probe = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayProbe.cs'))
$pair = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayFrameTimingPair.cs'))
$declarations = [regex]::Match($pair, '(?s)    private bool pairFrameTimingBuffered;.*?\r?\n    private void ConfigureFrameTimingPair').Value
$declarations = $declarations.Substring(0, $declarations.LastIndexOf('    private void ConfigureFrameTimingPair'))
$methods = [regex]::Match($probe, '(?s)    private double RecordFrameTiming\(long tick, int gc0\).*?\r?\n    // #308').Value
$methods = $methods.Substring(0, $methods.LastIndexOf('    // #308'))
if (-not $declarations -or -not $methods) { throw 'Actual buffer declarations or methods missing' }
$wrapper = "using System;`nusing System.Globalization;`nusing UnityEngine;`npublic sealed partial class RealPlayProbe {`n" + $declarations + $methods + "`n}`n"
[IO.File]::WriteAllText((Join-Path $inputDirectory 'FrameTimingBufferProduct.cs'), $wrapper, [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FrameTimingBufferTests.cs') -Destination (Join-Path $inputDirectory 'FrameTimingBufferTests.cs')
$buildDirectory = Join-Path $output 'build'
& (Join-Path $project 'tools/build_review_candidate.ps1') -SourceDirectory $inputDirectory -RetainCandidate -OutputDirectory $buildDirectory | Out-Host
$build = Get-Content -LiteralPath (Join-Path $buildDirectory 'result.json') -Raw | ConvertFrom-Json
if (-not $build.ok) { throw 'Actual buffer method compilation failed' }
$writer = [IO.StringWriter]::new()
$priorConsole = [Console]::Out
try {
    [Console]::SetOut($writer)
    $assembly = [Reflection.Assembly]::LoadFile($build.retained.path)
    $exit = $assembly.GetType('RealPlayProbe').GetMethod('Main').Invoke($null, @())
} finally { [Console]::SetOut($priorConsole) }
$text = $writer.ToString()
$writer.Dispose()
[IO.File]::WriteAllText((Join-Path $output 'tests.txt'), $text, [Text.UTF8Encoding]::new($false))
Write-Host $text
if ($exit -ne 0) { throw 'Actual frame buffer test failed' }
[ordered]@{passed=$true;nativeUnityExecution=$false;scope='actual RecordFrameTiming/WriteFrameTimingSample/FlushFrameTimingBuffer and declared sample struct';builder='tools/build_review_candidate.ps1';runtime=[Environment]::Version.ToString()} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
$global:LASTEXITCODE = 0
