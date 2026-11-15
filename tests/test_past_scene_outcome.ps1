param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$sourceProject = Split-Path -Parent $source
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse path: $ancestor" }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$null = New-Item -ItemType Directory -Path $output
$generated = [Collections.Generic.List[string]]::new()
$compileExit = -1
$testExit = -1
$testOutput = @()
try {
    $sources = @{}
    foreach ($name in @('EtgMultiplayerPastScene.cs', 'EtgMultiplayerPastSceneWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')) {
        $sources[$name] = if ($BaselineRevision) {
            $text = & git -C $sourceProject show ($BaselineRevision + ':src/' + $name)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $name" }
            $text -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $source $name)) }
    }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in @('PastSceneOutcomePrefix', 'ApplyPastSceneFrame')) {
        $matches = [regex]::Matches($sources['EtgMultiplayerPastScene.cs'], '(?ms)^        (?:public|private) [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Expected one method: $name" }
        $pieces.Add($matches[0].Value)
    }
    $pieces.Add('} }')
    $methods = Join-Path $output 'PastSceneOutcomeProduct.cs'
    [IO.File]::WriteAllText($methods, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    $generated.Add($methods)
    foreach ($name in @('EtgMultiplayerPastSceneWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')) {
        $path = Join-Path $output $name
        [IO.File]::WriteAllText($path, $sources[$name], [Text.UTF8Encoding]::new($false))
        $generated.Add($path)
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $output 'PastSceneOutcomeTests.exe'
    $defines = @()
    if ($sources['EtgMultiplayerPastSceneWire.cs'].Contains('enum ViewFlags')) { $defines += '-define:PAST_SCENE_VIEW_FLAGS' }
    $compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$executable" @defines @generated (Join-Path $PSScriptRoot 'PastSceneOutcomeTests.cs') 2>&1)
    $compileExit = $LASTEXITCODE
    $generated.Add($executable)
    Set-Content -LiteralPath (Join-Path $output 'compile.log') -Value ($compile -join [Environment]::NewLine) -Encoding utf8
    if ($compileExit -ne 0) { $compile | Write-Output; throw 'Compilation failed' }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
} finally {
    foreach ($path in $generated) {
        if (-not [IO.Path]::GetFullPath($path).StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes output' }
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    $summary = [regex]::Match(($testOutput -join "`n"), 'PAST_OUTCOME checks=(\d+) failures=(\d+) native=false')
    [ordered]@{
        issue = 1011
        sourceHead = $(if ($BaselineRevision) { $BaselineRevision } else { & git -C $sourceProject rev-parse HEAD })
        sourceDirectory = $source
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE' })
        scope = 'Actual prefix, complete frame consumer and wire codecs; game objects, visual work, settlement request and network are stand-ins'
        native = $false; window = 'NOT_USED'; compileExit = $compileExit; testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        cleanup = 'REMOVED_EXECUTABLE_AND_GENERATED_SOURCES'
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
if (-not $summary.Success) { throw 'Missing result' }
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Baseline regression not observed' }
} elseif ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Past scene outcome tests failed' }
