<#
    run_registry_fixture.ps1 -- build and run the S3-02 native connection-registry fixture.

    The fixture (`tests/registry_fixture.cpp`) compiles the bridge source directly, so it must
    be compiled against a *copy* of the bridge tree rather than the live one: that copy is a
    mirror placed under the output directory, with `src/etgm_steamnet_bridge.cpp` replaced by
    the revision under test.

      -PostFix   compile against the fixed source (the default) and define POST_FIX, so the
                 ownership/counter assertions run.
      -PreFix    compile against the unfixed source (the frozen S3 baseline by default) with
                 no POST_FIX define.  Cases 02, 04 and 05 are the pre-fix counterexamples.
      -BridgeSource <path>  override the source revision under test.

    Logs, the compiled exe and an inputs.csv of SHA256 hashes are written under
    `tests/build/` (exe) and the output directory (logs).
#>
[CmdletBinding()]
param(
    [switch]$PostFix,
    [switch]$PreFix,
    [string]$OutputDirectory,
    [string]$BridgeSource
)

$ErrorActionPreference = 'Stop'

function Quote-Arg([string]$value)
{
    if ($value -match '\s' -and -not $value.StartsWith('"'))
    {
        return '"' + $value + '"'
    }
    return $value
}

$testsRoot  = Split-Path -Parent $MyInvocation.MyCommand.Path
$bridgeRoot = Split-Path -Parent $testsRoot
$repoRoot   = (Resolve-Path (Join-Path $bridgeRoot '..\..')).Path

if ($PreFix -and $PostFix) { throw '-PreFix and -PostFix are mutually exclusive.' }
$mode = if ($PreFix) { 'pre' } else { 'post' }

$fixtureSource = Join-Path $testsRoot 'registry_fixture.cpp'
if (-not (Test-Path -LiteralPath $fixtureSource)) { throw "fixture source not found: $fixtureSource" }

if (-not $BridgeSource)
{
    if ($PreFix)
    {
        $BridgeSource = Join-Path $repoRoot 'build\next-round\s3-baseline-20260928-231211\native\etgm_steamnet_bridge.cpp'
        if (-not (Test-Path -LiteralPath $BridgeSource))
        {
            throw ("-PreFix needs the unfixed source; the frozen baseline was not found at " +
                   "$BridgeSource.  Pass -BridgeSource <path> to point at the unfixed revision.")
        }
    }
    else
    {
        $BridgeSource = Join-Path $bridgeRoot 'src\etgm_steamnet_bridge.cpp'
    }
}
$BridgeSource = (Resolve-Path -LiteralPath $BridgeSource).Path

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if (-not $OutputDirectory)
{
    $OutputDirectory = Join-Path $repoRoot ("build\next-round\s3-02-native-$mode-$stamp")
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

$exeDir = Join-Path $testsRoot 'build'
New-Item -ItemType Directory -Force -Path $exeDir | Out-Null
$exePath = Join-Path $exeDir ("registry_fixture_$mode.exe")

Write-Host "S3-02 registry fixture" -ForegroundColor Cyan
Write-Host "  mode        : $mode"
Write-Host "  bridge src  : $BridgeSource"
Write-Host "  output      : $OutputDirectory"

# --- mirror the bridge tree so `#include "../src/etgm_steamnet_bridge.cpp"` resolves to the
# revision under test without ever editing the live tree. ---------------------------------
$treeRoot = Join-Path $OutputDirectory 'tree'
if (Test-Path -LiteralPath $treeRoot) { Remove-Item -LiteralPath $treeRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $treeRoot 'src')     | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $treeRoot 'tests')   | Out-Null
Copy-Item -LiteralPath (Join-Path $bridgeRoot 'include') -Destination (Join-Path $treeRoot 'include') -Recurse -Force
Copy-Item -Path (Join-Path $bridgeRoot 'src\*') -Destination (Join-Path $treeRoot 'src') -Recurse -Force
Copy-Item -LiteralPath $BridgeSource -Destination (Join-Path $treeRoot 'src\etgm_steamnet_bridge.cpp') -Force
Copy-Item -LiteralPath $fixtureSource -Destination (Join-Path $treeRoot 'tests\registry_fixture.cpp') -Force

$mirrorSource  = Join-Path $treeRoot 'src\etgm_steamnet_bridge.cpp'
$mirrorFixture = Join-Path $treeRoot 'tests\registry_fixture.cpp'
$mirrorInclude = Join-Path $treeRoot 'include'

# --- locate MSVC --------------------------------------------------------------------------
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vcvarsCandidates = @()
if (Test-Path -LiteralPath $vswhere)
{
    $install = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath 2>$null
    foreach ($i in @($install))
    {
        if ($i) { $vcvarsCandidates += (Join-Path $i 'VC\Auxiliary\Build\vcvars64.bat') }
    }
}
foreach ($root in @($env:ProgramFiles, ${env:ProgramFiles(x86)}))
{
    if (-not $root) { continue }
    foreach ($edition in @('BuildTools', 'Community', 'Professional', 'Enterprise'))
    {
        $vcvarsCandidates += (Join-Path $root "Microsoft Visual Studio\2022\$edition\VC\Auxiliary\Build\vcvars64.bat")
    }
}
$vcvars = $vcvarsCandidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
if (-not $vcvars) { throw 'vcvars64.bat not found; install the MSVC x64 toolchain or run from a developer prompt.' }
Write-Host "  vcvars      : $vcvars"

# --- compile ------------------------------------------------------------------------------
$objPath = Join-Path $OutputDirectory 'registry_fixture.obj'
$defines = @('/DWIN32_LEAN_AND_MEAN', '/DNOMINMAX', '/D_CRT_SECURE_NO_WARNINGS')
if ($PostFix) { $defines += '/DPOST_FIX' }

$compileArgs = @(
    '/nologo', '/c', '/EHsc', '/std:c++14', '/W4', '/MT', '/GS', '/O2', '/Oi', '/DNDEBUG',
    '/fp:precise'
) + $defines + @(
    ('/I' + (Quote-Arg $mirrorInclude)),
    ('/I' + (Quote-Arg (Join-Path $treeRoot 'src'))),
    ('/Fo' + (Quote-Arg $objPath)),
    (Quote-Arg $mirrorFixture)
)

$linkArgs = @(
    '/nologo',
    ('/OUT:' + (Quote-Arg $exePath)),
    '/MACHINE:X64',
    '/DYNAMICBASE',
    '/NXCOMPAT',
    '/OPT:REF',
    '/OPT:ICF',
    '/MANIFEST:NO',
    '/SUBSYSTEM:CONSOLE',
    (Quote-Arg $objPath),
    'kernel32.lib', 'user32.lib', 'version.lib', 'advapi32.lib'
)

$batPath = Join-Path $env:TEMP ("s3_02_registry_fixture_$mode.bat")
$batLines = @(
    '@echo off',
    'setlocal',
    ('call ' + (Quote-Arg $vcvars) + ' >nul 2>&1'),
    'if errorlevel 1 (echo VCVARS_FAILED & exit /b 1)',
    'echo --- cl.exe ---',
    ('cl.exe ' + ($compileArgs -join ' ')),
    'if errorlevel 1 exit /b 2',
    'echo --- link.exe ---',
    ('link.exe ' + ($linkArgs -join ' ')),
    'if errorlevel 1 exit /b 3',
    'exit /b 0'
)
Set-Content -LiteralPath $batPath -Value $batLines -Encoding ASCII
Copy-Item -LiteralPath $batPath -Destination (Join-Path $OutputDirectory 'toolchain.bat') -Force
$compileTranscript = (& $batPath 2>&1 | Out-String)
$compileExit = $LASTEXITCODE
Remove-Item -LiteralPath $batPath -Force -ErrorAction SilentlyContinue

$compileLog = Join-Path $OutputDirectory 'compile.log'
Set-Content -LiteralPath $compileLog -Value $compileTranscript -Encoding UTF8

if ($compileExit -ne 0 -or -not (Test-Path -LiteralPath $exePath))
{
    Write-Host "COMPILE FAILED (exit $compileExit); see $compileLog" -ForegroundColor Red
    Write-Host $compileTranscript
    exit 10
}
Write-Host "  compile     : ok" -ForegroundColor Green

# --- run ----------------------------------------------------------------------------------
$runTranscript = (& $exePath 2>&1 | Out-String)
$runExit = $LASTEXITCODE
$runLog = Join-Path $OutputDirectory 'run.log'
Set-Content -LiteralPath $runLog -Value $runTranscript -Encoding UTF8

Write-Host $runTranscript

# --- inputs.csv ---------------------------------------------------------------------------
$hashTargets = @(
    @{ Role = 'bridge-source'; Path = $BridgeSource },
    @{ Role = 'fixture'; Path = $fixtureSource },
    @{ Role = 'bridge-header'; Path = (Join-Path $bridgeRoot 'include\etgm_steamnet_bridge.h') },
    @{ Role = 'sockets-header'; Path = (Join-Path $bridgeRoot 'include\steam\isteamnetworkingsockets.h') }
)
$csvLines = @('role,path,sha256')
foreach ($t in $hashTargets)
{
    $p = [System.IO.Path]::GetFullPath($t.Path)
    $h = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()
    $csvLines += ('{0},{1},{2}' -f $t.Role, ($p -replace '\\', '/'), $h)
}
$inputsCsv = Join-Path $OutputDirectory 'inputs.csv'
Set-Content -LiteralPath $inputsCsv -Value $csvLines -Encoding UTF8

$conclusion = ($runTranscript -split "`r?`n" | Where-Object { $_ -match '^S3-02 native fixture checks=' } | Select-Object -First 1)
if (-not $conclusion)
{
    $conclusion = "S3-02 native fixture: no conclusion line (exit $runExit)"
    Write-Host $conclusion -ForegroundColor Red
    exit 11
}
Set-Content -LiteralPath (Join-Path $OutputDirectory 'conclusion.txt') -Value $conclusion -Encoding UTF8
Write-Host ("  {0}" -f $conclusion)
Write-Host "  logs        : $OutputDirectory"

if ($runExit -ne 0)
{
    Write-Host "FIXTURE FAILURES (exit $runExit)" -ForegroundColor Red
}
exit $runExit
