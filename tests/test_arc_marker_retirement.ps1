param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Reparse ancestor: $ancestor"
    }
    $parent = [IO.Path]::GetDirectoryName($ancestor)
    if ($parent -eq $ancestor) { break }
    $ancestor = $parent
}
$null = New-Item -ItemType Directory -Path $output
$extracted = Join-Path $output 'ArcMarkerRetirementProductMethods.cs'
$boundaries = Join-Path $output 'ProjectileCreationBoundaries.cs'
$presentation = Join-Path $output 'ProjectilePresentation.cs'
$pooling = Join-Path $output 'ProjectilePooling.cs'
$executable = Join-Path $output 'ArcMarkerRetirementTests.exe'
$compileExit = -1
$testExit = -1
$testOutput = @()
$members = @('DestroyRemoteProjectile', 'AbandonPreparedProjectile', 'AbandonPreparedHideState',
    'RestorePreparedHideColliders', 'RestorePreparedHideRenderers', 'PrefabNeedsDeferredReplicaInit',
    'HasCustomStart', 'NetworkProjectileUpdate')
try {
    $sources = @{}
    foreach ($file in @('EtgMultiplayerProjectiles.cs', 'EtgMultiplayerProjectilePresentation.cs', 'EtgMultiplayerProjectilePooling.cs')) {
        $sources[$file] = if ($BaselineRevision) {
            $text = & git -C $project show ($BaselineRevision + ':src/' + $file)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $file" }
            $text -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $project ('src\' + $file))) }
    }
    $source = $sources['EtgMultiplayerProjectiles.cs']
    if ($source.Contains('private void ReturnPreparedHideState(')) { $members += 'ReturnPreparedHideState' }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $pieces.Add([regex]::Match($source, '(?m)^        private readonly Stack<PreparedHideState> preparedHidePool = [^;]+;').Value)
    foreach ($name in $members) {
        $matches = [regex]::Matches($source, '(?ms)^        (?:private|public) [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    foreach ($name in @('NetworkProjectile', 'RemoteProjectileCollision', 'RemoteProjectileExplosion', 'PreparedHideState')) {
        $matches = [regex]::Matches($source, '(?ms)^        private sealed class ' + $name + '\b.*?^        \}')
        if ($matches.Count -ne 1) { throw "Class extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    $pieces.Add('} }')
    [IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    $fixtureSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ProjectileCreationTests.cs'))
    $fixtureBoundary = $fixtureSource.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal)
    if ($fixtureBoundary -lt 0) { throw 'Existing modeled native boundary not found' }
    [IO.File]::WriteAllText($boundaries, $fixtureSource.Substring(0, $fixtureBoundary), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($presentation, $sources['EtgMultiplayerProjectilePresentation.cs'], [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($pooling, $sources['EtgMultiplayerProjectilePooling.cs'], [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $fixture = Join-Path $PSScriptRoot 'ArcMarkerRetirementTests.cs'
    $compilerOutput = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 -main:ArcMarkerRetirementTests "-out:$executable" $extracted $boundaries $presentation $pooling $fixture (Join-Path $PSScriptRoot 'H4ProjectileExternalSeams.cs') 2>&1)
    $compileExit = $LASTEXITCODE
    if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Static CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Write-Output
} finally {
    foreach ($path in @($executable, $extracted, $boundaries, $presentation, $pooling)) {
        $resolved = [IO.Path]::GetFullPath($path)
        if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
        if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Force }
    }
    $summary = [regex]::Match(($testOutput -join "`n"), 'ARC_MARKER_RETIREMENT_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
    [ordered]@{
        issue = 454
        sourceHead = $(if ($BaselineRevision) { $BaselineRevision } else { (& git -C $project rev-parse HEAD) })
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
        scope = 'FULL_PRESENTATION_AND_POOLING_WITH_EXTRACTED_RETIREMENT_MEMBERS_AND_MODELED_NATIVE_ARC_MARKER_BOUNDARY'
        native = $false
        window = 'NOT_USED'
        extractedMethods = $members
        compileExit = $compileExit
        testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        expectedRegression = [bool]$ExpectRegression
        cleanup = 'REMOVED_TEST_EXECUTABLE_AND_EXTRACTED_SOURCES'
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
if (-not $summary.Success) { throw 'Missing static CLR result' }
Write-Output ('ARC_MARKER_RETIREMENT_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Arc marker retirement static CLR regression failed' }
