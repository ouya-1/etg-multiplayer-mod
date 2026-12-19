[CmdletBinding()]
param(
    [string]$OutputDirectory = '',
    [string]$BridgeSource = '',
    [string]$SdkDirectory = '',
    [string]$Compiler = '',
    [switch]$NegativeControl,
    [string]$Baseline = 'ae57c42d'
)

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$bridgeRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $project 'etg-test-lab/support/steam-evidence/OfflineFixture.ps1')
if (-not $BridgeSource) { $BridgeSource = Join-Path $bridgeRoot 'src/etgm_steamnet_bridge.cpp' }
$BridgeSource = (Resolve-Path -LiteralPath $BridgeSource).Path
if (-not $SdkDirectory) { $SdkDirectory = Join-Path $bridgeRoot 'include/steam' }
$SdkDirectory = (Resolve-Path -LiteralPath $SdkDirectory).Path
if (-not $Compiler) { $Compiler = (Get-Command cl.exe -ErrorAction Stop).Source }
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path
$clang = [IO.Path]::GetFileName($Compiler) -match 'clang\+\+\.exe$'
if (-not $clang -and [IO.Path]::GetFileName($Compiler) -notin @('cl.exe', 'clang-cl.exe')) {
    throw 'Use configured MSVC/clang-cl or LLVM-MinGW clang++.'
}
$run = New-OfflineFixture $OutputDirectory 'etgm-receive-counters-'
$result = [ordered]@{
    status = 'running'; cleanup = 'pending'; runs = $run.Runs
    bridgeSource = $BridgeSource; sdkDirectory = $SdkDirectory; compiler = $Compiler
    baseline = $Baseline
    boundary = 'Actual bridge receive and counter exports; SDK interface stubs only. No Steam runtime or game.'
}
$failure = $null
try {
    $sourceRoot = Join-Path $run.Scratch 'src'
    $testsRoot = Join-Path $run.Scratch 'tests'
    $includeRoot = Join-Path $run.Scratch 'include'
    $steamRoot = Join-Path $includeRoot 'steam'
    foreach ($directory in @($sourceRoot, $testsRoot, $steamRoot)) { $null = New-Item -ItemType Directory -Path $directory }
    Copy-Item -LiteralPath (Join-Path $bridgeRoot 'include/etgm_steamnet_bridge.h') -Destination $includeRoot
    Copy-Item -LiteralPath (Join-Path $bridgeRoot 'src/etgm_steam_api_loader.h') -Destination $sourceRoot
    Get-ChildItem -LiteralPath $SdkDirectory -Filter '*.h' -File | Copy-Item -Destination $steamRoot
    foreach ($name in @('registry_fixture.cpp', 'receive_counter_fixture.cpp')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $testsRoot
    }
    $fixture = Join-Path $testsRoot 'receive_counter_fixture.cpp'
    $source = Join-Path $sourceRoot 'etgm_steamnet_bridge.cpp'
    $labels = if ($NegativeControl) { @('candidate', 'baseline') } else { @('candidate') }
    foreach ($label in $labels) {
        if ($label -eq 'baseline') {
            $header = @(& git -C $project show ($Baseline + ':native/steamnet_bridge/include/etgm_steamnet_bridge.h'))
            if ($LASTEXITCODE -ne 0) { throw 'Cannot read matching baseline ABI header.' }
            [IO.File]::WriteAllText((Join-Path $includeRoot 'etgm_steamnet_bridge.h'), ($header -join "`n"))
            $text = @(& git -C $project show ($Baseline + ':native/steamnet_bridge/src/etgm_steamnet_bridge.cpp'))
            if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline bridge source.' }
            [IO.File]::WriteAllText($source, ($text -join "`n"))
        } else { Copy-Item -LiteralPath $BridgeSource -Destination $source }
        $exe = Join-Path $run.Scratch ($label + '.exe')
        if ($clang) {
            $arguments = @('-std=c++14', '-fms-extensions', '-O2', '-static', '-DPOST_FIX', '-DWIN32_LEAN_AND_MEAN',
                '-DNOMINMAX', '-D_CRT_SECURE_NO_WARNINGS', ('-I' + $includeRoot), $fixture,
                '-o', $exe, '-lkernel32', '-luser32', '-lversion', '-ladvapi32')
        } else {
            $arguments = @('/nologo', '/EHsc', '/std:c++14', '/W4', '/MT', '/O2', '/DPOST_FIX', '/DWIN32_LEAN_AND_MEAN',
                '/DNOMINMAX', '/D_CRT_SECURE_NO_WARNINGS', ('/I' + $includeRoot),
                ('/Fo' + (Join-Path $run.Scratch ($label + '.obj'))), ('/Fe' + $exe), $fixture,
                '/link', '/MACHINE:X64', '/DYNAMICBASE', '/NXCOMPAT', '/MANIFEST:NO',
                'kernel32.lib', 'user32.lib', 'version.lib', 'advapi32.lib')
        }
        $compile = Invoke-OfflineFixtureProcess $run $Compiler $arguments ($label + '-compile')
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        $check = Invoke-OfflineFixtureProcess $run $exe @() $label
        if ($label -eq 'baseline') {
            $failed = @($check.Text -split '\r?\n' | Where-Object { $_ -match '^\s+FAIL ' })
            if ($check.ExitCode -ne 1 -or $failed.Count -ne 2 -or
                @($failed | Where-Object { $_ -notmatch 'FAIL (connection|poll group) truncated bytes counter delta ' }).Count) {
                throw $check.Text
            }
        } elseif ($check.ExitCode -ne 0) { throw $check.Text }
        if ($check.Text -notmatch 'RECEIVE_COUNTER_FIXTURE checks=\d+ failures=\d+') { throw 'Fixture summary missing.' }
        Write-Host $Matches[0]
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.status = 'failed'
    $result.error = $_.Exception.Message
} finally {
    try {
        Remove-OfflineFixtureScratch $run
        $result.cleanup = 'passed'
    } catch {
        $result.cleanup = 'blocked'
        $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { throw $failure }
Write-Output 'RECEIVE_COUNTER_FIXTURE passed'
