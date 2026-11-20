#requires -Version 7
param(
    [ValidateSet('Capture', 'Receive')][string]$Suite,
    [string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'),
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($outputRoot) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $outputRoot) { throw 'OUTPUT_NOT_FRESH' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$inputs = @()
$generated = ''
$main = 'BashelliskClockRunner'
$defines = @('/define:DEATH_GAME_CLOCK')
if ($Suite -eq 'Capture') {
    $legacy = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'test_bashellisk_death_capture.ps1')
    $stub = [regex]::Match($legacy, '(?ms)^\$stub = @''\r?\n(.*?)^''@').Groups[1].Value
    if (!$stub) { throw 'CAPTURE_BOUNDARY_STUB_MISSING' }
    $units = foreach ($name in @('EtgMultiplayerBashelliskDeathCapture.cs', 'EtgMultiplayerLightingEnumerator.cs',
        'EtgMultiplayerScopedNativeIterator.cs')) {
        Get-Content -Raw -LiteralPath (Join-Path $sourceRoot $name)
    }
    $units += $stub
    $units += Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'BashelliskDeathClockTests.cs')
    $generated = ($units | ForEach-Object { "namespace BashelliskCaptureHarness {`n$_`n}" }) -join "`n"
    $main = 'BashelliskCaptureHarness.BashelliskClockRunner'
    $defines = @('/define:CAPTURE;DEATH_GAME_CLOCK')
} else {
    $inputs = @('EtgMultiplayerBashelliskDeathTransport.cs', 'EtgMultiplayerBashelliskDeathWire.cs',
        'EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs') |
        ForEach-Object { Join-Path $sourceRoot $_ }
    $inputs += Join-Path $PSScriptRoot 'BashelliskDeathTransportTests.cs'
    $inputs += Join-Path $PSScriptRoot 'BashelliskDeathClockTests.cs'
}
$null = New-Item -ItemType Directory -Path $outputRoot
$owner = (Get-Acl -LiteralPath $outputRoot).Owner
$generatedPath = Join-Path $outputRoot 'Product.generated.cs'
$executable = Join-Path $outputRoot 'ClockTests.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$testExit = 1
try {
    [IO.File]::WriteAllText($generatedPath, $generated)
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        '/nowarn:0169,0649,0414', '/reference:System.dll', '/reference:System.Core.dll', "/main:$main",
        "/out:$executable", $generatedPath) + $defines + $inputs
    $compileLog = @(& $compiler @arguments 2>&1)
    $compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $outputRoot 'compile.log') -Encoding utf8
    $compileLog | Write-Output
    if ($compileExit -ne 0) { throw "Fixture compile failed: $compileExit" }
    $testLog = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $outputRoot 'test.log') -Encoding utf8
    $testLog | Write-Output
    [ordered]@{ suite = $Suite; sourceDirectory = $sourceRoot; compileExit = $compileExit
        testExit = $testExit; nativeExecution = $false; window = 'NOT_USED' } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $outputRoot 'result.json') -Encoding utf8
} finally {
    $ancestor = Get-Item -LiteralPath $outputRoot
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_ANCESTOR: $($ancestor.FullName)" }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $outputRoot).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($outputRoot + '\', [StringComparison]::OrdinalIgnoreCase)) -or
         ($_.CommandLine -and $_.CommandLine.IndexOf($outputRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
    if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
    foreach ($path in @($generatedPath, $executable)) {
        if (Test-Path -LiteralPath $path) {
            $item = Get-Item -LiteralPath $path
            if ($item.DirectoryName -ne $outputRoot -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "CLEANUP_TARGET_INVALID: $path"
            }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "SCRATCH_OWNER_MISMATCH: $path" }
            Remove-Item -LiteralPath $path -Confirm:$false
        }
    }
    Write-Output "BASHELLISK-CLOCK cleanup=generated source/executable removed; logs retained in $outputRoot"
}
exit $testExit
