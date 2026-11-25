param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$SourceRevision = ''
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Reparse ancestor: $ancestor"
    }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
New-Item -ItemType Directory -Path $output | Out-Null
$outputOwner = (Get-Acl -LiteralPath $output).Owner
$compileExit = -1
$testExit = -1
$testOutput = @()
$summary = $null
$source = if ($SourceRevision) {
    $lines = @(& git -C $project show ($SourceRevision + ':src/EtgMultiplayerCompanions.cs'))
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source revision' }
    $lines -join "`n"
} else { [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerCompanions.cs')) }
$methods = foreach ($name in @('AdvanceCompanionFrame', 'CompanionFrameDrift')) {
    $matches = [regex]::Matches($source, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $matches[0].Value
}
$product = Join-Path $output 'product.cs'
$executable = Join-Path $output 'loop-section.exe'
$generated = "using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($methods -join "`n") + "`n} }"
[IO.File]::WriteAllText($product, $generated, [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = Join-Path $PSScriptRoot 'review6-companion-loop-section.cs'
try {
    $compileOutput = @(& $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$executable" $product $fixture 2>&1)
    $compileExit = $LASTEXITCODE
    $compileOutput | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
    if ($compileExit -ne 0) { $compileOutput | Write-Output; throw "Offline CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
    $testOutput | Write-Output
    $summary = [regex]::Match(($testOutput -join "`n"), 'REVIEW6_COMPANION_LOOP_SECTION checks=(\d+) failures=(\d+) native=false')
} finally {
    $ancestor = $output
    while ($ancestor) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Cleanup reparse ancestor: $ancestor"
        }
        $ancestor = [IO.Path]::GetDirectoryName($ancestor)
    }
    if ((Get-Acl -LiteralPath $output).Owner -ne $outputOwner) { throw 'Output directory ownership changed' }
    $active = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
        $_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)
    })
    if ($active.Count -ne 0) { throw 'Generated output still has active consumers' }
    foreach ($generatedPath in @($product, $executable)) {
        $resolvedPath = [IO.Path]::GetFullPath($generatedPath)
        if ([IO.Path]::GetDirectoryName($resolvedPath) -ine $output) { throw 'Cleanup escapes output directory' }
        if (-not (Test-Path -LiteralPath $resolvedPath)) { continue }
        $item = Get-Item -LiteralPath $resolvedPath -Force
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $resolvedPath).Owner -ne $outputOwner) { throw 'Generated file ownership or path changed' }
        Remove-Item -LiteralPath $resolvedPath -Force
    }
}
[ordered]@{
    sourceRevision = $SourceRevision
    scope = 'EXTRACTED_PRODUCT_ADVANCE_AND_DRIFT_METHODS_WITH_CLIP_AND_PROXY_BOUNDARIES'
    native = $false
    window = 'NOT_USED'
    compileExit = $compileExit
    testExit = $testExit
    checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
    failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
    failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
    cleanup = 'REMOVED_EXTRACTED_SOURCE_AND_TEST_EXECUTABLE'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
if (-not $summary.Success) { throw 'Missing CLR result' }
if ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Companion LoopSection behavior regression failed' }
