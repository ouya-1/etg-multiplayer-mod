#requires -Version 7
# Configured x64 MSVC environment (INCLUDE, LIB). Candidate and old bridge directories
# contain a named private DLL and its normal build stamp; never point at deployed plugins.
param([Parameter(Mandatory)][string]$CandidateBridgeDirectory, [Parameter(Mandatory)][string]$OldBridgeDirectory,
    [Parameter(Mandatory)][string]$SdkDirectory, [string]$Compiler = 'cl.exe', [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$native = Join-Path $project 'native/steamnet_bridge'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-directory-ping-bridge-'
try {
    $fake = Join-Path $run.Scratch 'steam_api64.dll'
    $argsCL = @('/nologo','/LD','/O2','/MT','/EHsc','/Gy','/std:c++14','/DPOST_FIX','/DWIN32_LEAN_AND_MEAN',
        '/DNOMINMAX','/D_CRT_SECURE_NO_WARNINGS', ('/I' + (Split-Path -Parent (Resolve-Path $SdkDirectory).Path)),
        ('/I' + (Join-Path $native 'include')), (Join-Path $native 'tests/directory_ping_sdk_fixture.cpp'),
        ('/Fe' + $fake), '/link','/MACHINE:X64','/OPT:REF','version.lib','user32.lib','advapi32.lib')
    $result = Invoke-OfflineFixtureProcess $run $Compiler $argsCL 'compile-sdk-double'
    if ($result.ExitCode) { throw $result.Text }
    $exe = Join-Path $run.Scratch 'DirectoryPingTests.exe'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $result = Invoke-OfflineFixtureProcess $run $csc @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5','-platform:x64','-r:System.dll',
        "-out:$exe", (Join-Path $project 'src/EtgMultiplayerSteamSocketsNative.cs'),
        (Join-Path $project 'src/SteamDirectoryPing.cs'), (Join-Path $PSScriptRoot 'SteamDirectoryPingBridgeTests.cs')) 'compile-managed'
    if ($result.ExitCode) { throw $result.Text }
    $sourceText = [IO.File]::ReadAllText((Join-Path $native 'src/etgm_steamnet_bridge.cpp'))
    $buildId = [regex]::Match($sourceText, '(?m)^#define\s+EGMT_BUILD_ID\s+(\d+)u').Groups[1].Value
    if (!$buildId) { throw 'Expected candidate bridge build ID missing.' }
    foreach ($mode in 'old', 'candidate', 'fixture') {
        $root = if ($mode -eq 'old') { $OldBridgeDirectory } else { $CandidateBridgeDirectory }
        $result = Invoke-OfflineFixtureProcess $run $exe @($mode, (Resolve-Path $root).Path, $fake, $buildId) $mode
        if ($result.ExitCode -or $result.Text -notmatch "DIRECTORY_PING_BRIDGE_RESULT mode=$mode checks=\d+") { throw $result.Text }
        Write-Output $Matches[0]
    }
} finally { Remove-OfflineFixtureScratch $run }
