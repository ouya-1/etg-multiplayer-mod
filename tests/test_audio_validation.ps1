param([Parameter(Mandatory=$true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists' }
$inputDirectory = Join-Path $output 'input'
$null = New-Item -ItemType Directory -Path $inputDirectory
Copy-Item -LiteralPath (Join-Path $project 'src/EtgMultiplayerAuthoredAudioDelivery.cs') -Destination $inputDirectory
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AudioValidationTests.cs') -Destination $inputDirectory
$protocol = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProtocol.cs'))
$constants = foreach ($name in @('EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload', 'Magic', 'Revision')) {
    $match = [regex]::Match($protocol, '(?m)^        public const (?:int|uint|byte) ' + $name + ' = [^;]+;').Value
    if (-not $match) { throw ('Protocol constant missing: ' + $name) }
    $match
}
$wrapper = "namespace EtgMultiplayer { internal static class WireProtocol {`n" + ($constants -join "`n") + "`n} }`n"
[IO.File]::WriteAllText((Join-Path $inputDirectory 'AudioValidationProtocol.cs'), $wrapper, [Text.UTF8Encoding]::new($false))
$buildDirectory = Join-Path $output 'build'
& (Join-Path $project 'tools/build_review_candidate.ps1') -SourceDirectory $inputDirectory -RetainCandidate -OutputDirectory $buildDirectory | Out-Host
$build = Get-Content -LiteralPath (Join-Path $buildDirectory 'result.json') -Raw | ConvertFrom-Json
if (-not $build.ok) { throw 'Audio validation test compilation failed' }
$writer = [IO.StringWriter]::new()
$priorConsole = [Console]::Out
try {
    [Console]::SetOut($writer)
    $assembly = [Reflection.Assembly]::LoadFile($build.retained.path)
    $exit = $assembly.GetType('EtgMultiplayer.AudioValidationTests').GetMethod('Main').Invoke($null, @())
} finally { [Console]::SetOut($priorConsole) }
$text = $writer.ToString()
$writer.Dispose()
[IO.File]::WriteAllText((Join-Path $output 'tests.txt'), $text, [Text.UTF8Encoding]::new($false))
Write-Host $text
if ($exit -ne 0) { throw 'Audio validation equivalence test failed' }
[ordered]@{passed=$true; nativeUnityExecution=$false; source='src/EtgMultiplayerAuthoredAudioDelivery.cs'; methods=@('Validate','TryRead'); builder='tools/build_review_candidate.ps1'; runtime=[Environment]::Version.ToString()} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
$global:LASTEXITCODE = 0
