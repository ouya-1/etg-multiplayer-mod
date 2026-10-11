<#
.SYNOPSIS
    Builds the EtG SteamNetworkingSockets bridge DLL (x64).

.DESCRIPTION
    The bridge is the only native code the mod loads.  This script:

      1. re-verifies the pinned Steamworks header set against SDK_HEADERS.sha256,
         so a build can never silently use edited or substituted headers;
      2. locates the MSVC x64 toolchain;
      3. compiles src\etgm_steamnet_bridge.cpp into etgm_steamnet_bridge.dll;
      4. dumps the export table and refuses to report success if the two required
         exports are not both present with undecorated names.

    Release builds link the static CRT (/MT).  The DLL must not require a VC
    redistributable that a retail Enter the Gungeon install may not have.

.PARAMETER OutputDirectory
    Where to place the DLL.  Defaults to build\x64\<Configuration> under the bridge
    directory.  Pass the mod's plugin dependency folder to stage for the game.

.PARAMETER Clean
    Delete the output directory first.

.EXAMPLE
    .\build_bridge.ps1
    .\build_bridge.ps1 -OutputDirectory ..\..\dist\etgm_steamnet_bridge
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [string]$OutputDirectory,

    [switch]$Clean
)

$ErrorActionPreference = 'Stop'

$bridgeRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir     = Join-Path $bridgeRoot 'src'
$includeDir = Join-Path $bridgeRoot 'include'
$mainSource = Join-Path $srcDir 'etgm_steamnet_bridge.cpp'
$hashFile   = Join-Path $bridgeRoot 'SDK_HEADERS.sha256'

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $bridgeRoot (Join-Path 'build' (Join-Path 'x64' $Configuration))
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
$dllPath = Join-Path $OutputDirectory 'etgm_steamnet_bridge.dll'

function Write-Step([string]$text) {
    Write-Host ''
    Write-Host "== $text" -ForegroundColor Cyan
}

# ---------------------------------------------------------------- 1. headers

Write-Step 'Verifying pinned Steamworks headers'

if (-not (Test-Path -LiteralPath $hashFile)) {
    throw "header manifest missing: $hashFile"
}
if (-not (Test-Path -LiteralPath $mainSource)) {
    throw "bridge source missing: $mainSource"
}

$expected = @{}
foreach ($line in Get-Content -LiteralPath $hashFile) {
    $t = $line.Trim()
    if (-not $t) { continue }
    $parts = $t -split '\s+', 2
    if ($parts.Count -ne 2) { throw "malformed line in SDK_HEADERS.sha256: $t" }
    $expected[$parts[1].Trim()] = $parts[0].Trim().ToLowerInvariant()
}
if ($expected.Count -eq 0) { throw 'SDK_HEADERS.sha256 lists no headers' }

$steamDir = Join-Path $includeDir 'steam'
$mismatched = @()
$missing = @()
foreach ($name in $expected.Keys) {
    $path = Join-Path $steamDir $name
    if (-not (Test-Path -LiteralPath $path)) {
        $missing += $name
        continue
    }
    $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $expected[$name]) {
        $mismatched += ("{0} expected={1} actual={2}" -f $name, $expected[$name], $actual)
    }
}
if ($missing.Count -gt 0) { throw ("missing header files: " + ($missing -join ', ')) }
if ($mismatched.Count -gt 0) { throw ("header hash mismatch:`n" + ($mismatched -join "`n")) }
Write-Host ("  {0} headers verified" -f $expected.Count) -ForegroundColor Green

# ---------------------------------------------------------------- 2. toolchain

Write-Step 'Locating the MSVC x64 toolchain'

$vcvarsCandidates = @()
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path -LiteralPath $vswhere) {
    $installs = & $vswhere -latest -products * `
        -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 `
        -property installationPath 2>$null
    foreach ($install in $installs) {
        if ($install) {
            $vcvarsCandidates += (Join-Path $install 'VC\Auxiliary\Build\vcvars64.bat')
        }
    }
}
$vcvarsCandidates += @(
    (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat'),
    (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat'),
    (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat'),
    (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat'),
    (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvars64.bat'),
    (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvars64.bat'),
    (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Enterprise\VC\Auxiliary\Build\vcvars64.bat'),
    (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\2022\Enterprise\VC\Auxiliary\Build\vcvars64.bat')
)

$vcvars = $null
foreach ($candidate in $vcvarsCandidates) {
    if ($candidate -and (Test-Path -LiteralPath $candidate)) { $vcvars = $candidate; break }
}
if (-not $vcvars) {
    throw 'vcvars64.bat not found. Install "Desktop development with C++" (x64 tools) or pass a configured shell.'
}
Write-Host "  $vcvars" -ForegroundColor Green

# ---------------------------------------------------------------- 3. compile

Write-Step "Compiling ($Configuration)"

if ($Clean -and (Test-Path -LiteralPath $OutputDirectory)) {
    Remove-Item -LiteralPath $OutputDirectory -Recurse -Force
}
if (-not (Test-Path -LiteralPath $OutputDirectory)) {
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
}

$objDir = Join-Path $OutputDirectory 'obj'
if (-not (Test-Path -LiteralPath $objDir)) {
    New-Item -ItemType Directory -Path $objDir -Force | Out-Null
}

$objPath = Join-Path $objDir 'etgm_steamnet_bridge.obj'
$pdbPath = Join-Path $OutputDirectory 'etgm_steamnet_bridge.pdb'
$libPath = Join-Path $OutputDirectory 'etgm_steamnet_bridge.lib'
$logPath = Join-Path $OutputDirectory 'build.log'

# Quote any argument that needs it.  A trailing backslash would escape the closing
# quote as far as cl.exe is concerned, so no argument ends with one.
function Quote-Arg([string]$value) {
    if ($value -match '\s' -and -not $value.StartsWith('"')) {
        return '"' + $value + '"'
    }
    return $value
}

# /MT static CRT: the DLL must load in a retail install with no VC redistributable.
$compileArgs = @(
    '/nologo',
    '/c',
    '/EHsc',
    '/std:c++14',
    '/W4',
    '/MT',
    '/GS',
    '/Gy',
    '/Gw',
    '/fp:precise',
    '/DEGMT_BUILDING_BRIDGE=1',
    '/DWIN32_LEAN_AND_MEAN',
    '/DNOMINMAX',
    '/D_CRT_SECURE_NO_WARNINGS',
    ('/I' + (Quote-Arg $includeDir)),
    ('/I' + (Quote-Arg $srcDir)),
    ('/Fo' + (Quote-Arg $objPath)),
    ('/Fd' + (Quote-Arg $pdbPath))
)
if ($Configuration -eq 'Debug') {
    $compileArgs += @('/Od', '/Zi', '/RTC1', '/D_DEBUG')
} else {
    $compileArgs += @('/O2', '/Oi', '/DNDEBUG')
}
$compileArgs += (Quote-Arg $mainSource)

$linkArgs = @(
    '/nologo',
    '/DLL',
    ('/OUT:' + (Quote-Arg $dllPath)),
    ('/PDB:' + (Quote-Arg $pdbPath)),
    ('/IMPLIB:' + (Quote-Arg $libPath)),
    '/MACHINE:X64',
    '/DYNAMICBASE',
    '/NXCOMPAT',
    '/OPT:REF',
    '/OPT:ICF',
    '/MANIFEST:NO',
    (Quote-Arg $objPath),
    'kernel32.lib',
    'user32.lib',
    'version.lib',
    'advapi32.lib'
)
if ($Configuration -eq 'Debug') {
    $linkArgs += '/DEBUG'
}

# Run the toolchain from a generated batch file that is invoked directly, so cmd.exe
# handles quoting exactly once.  Wrapping the call in another `cmd /c "..."` breaks as
# soon as any path contains a space.
$batPath = Join-Path $env:TEMP ('etgm_build_bridge_{0}.bat' -f ([Guid]::NewGuid().ToString('N')))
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

try {
    $output = & $batPath 2>&1
    $buildExit = $LASTEXITCODE
} finally {
    Remove-Item -LiteralPath $batPath -Force -ErrorAction SilentlyContinue
}

$transcript = ($output | ForEach-Object { $_.ToString() }) -join "`n"
$transcript | Set-Content -LiteralPath $logPath -Encoding UTF8

if ($buildExit -ne 0) {
    Write-Host $transcript
    throw "build failed with exit code $buildExit (log: $logPath)"
}

$warnings = @($output | Where-Object { $_ -match 'warning' })
if ($warnings.Count -gt 0) {
    Write-Host '  warnings:' -ForegroundColor Yellow
    $warnings | ForEach-Object { Write-Host ("    " + $_) -ForegroundColor Yellow }
}

if (-not (Test-Path -LiteralPath $dllPath)) {
    Write-Host $transcript
    throw "toolchain reported success but produced no DLL: $dllPath"
}
$dll = Get-Item -LiteralPath $dllPath
Write-Host ("  {0}  {1:N0} bytes" -f $dll.Name, $dll.Length) -ForegroundColor Green

# ------------------------------------------------- 4. diagnostic probe executable

Write-Step 'Building the diagnostic probe host'

$probeSource = Join-Path $bridgeRoot 'probe\etgm_bridge_probe.cpp'
$probePath = Join-Path $OutputDirectory 'etgm_bridge_probe.exe'
if (-not (Test-Path -LiteralPath $probeSource)) {
    Write-Host "  $probeSource not present; skipping" -ForegroundColor Yellow
} else {
    $probeObj = Join-Path $objDir 'etgm_bridge_probe.obj'
    $probeArgs = @(
        '/nologo', '/c', '/EHsc', '/std:c++14', '/W4', '/MT', '/GS', '/O2', '/Oi', '/DNDEBUG',
        '/DWIN32_LEAN_AND_MEAN', '/DNOMINMAX', '/D_CRT_SECURE_NO_WARNINGS',
        ('/I' + (Quote-Arg $includeDir)),
        ('/Fo' + (Quote-Arg $probeObj))
    )
    $probeArgs += (Quote-Arg $probeSource)

    $probeLinkArgs = @(
        '/nologo',
        ('/OUT:' + (Quote-Arg $probePath)),
        '/MACHINE:X64', '/DYNAMICBASE', '/NXCOMPAT', '/OPT:REF', '/OPT:ICF', '/MANIFEST:NO',
        '/SUBSYSTEM:CONSOLE',
        (Quote-Arg $probeObj),
        'kernel32.lib'
    )

    $probeBat = Join-Path $env:TEMP ('etgm_build_probe_{0}.bat' -f ([Guid]::NewGuid().ToString('N')))
    $probeBatLines = @(
        '@echo off',
        'setlocal',
        ('call ' + (Quote-Arg $vcvars) + ' >nul 2>&1'),
        'if errorlevel 1 (echo VCVARS_FAILED & exit /b 1)',
        'echo --- cl.exe (probe) ---',
        ('cl.exe ' + ($probeArgs -join ' ')),
        'if errorlevel 1 exit /b 2',
        'echo --- link.exe (probe) ---',
        ('link.exe ' + ($probeLinkArgs -join ' ')),
        'if errorlevel 1 exit /b 3',
        'exit /b 0'
    )
    Set-Content -LiteralPath $probeBat -Value $probeBatLines -Encoding ASCII

    try {
        $probeOutput = & $probeBat 2>&1
        $probeExit = $LASTEXITCODE
    } finally {
        Remove-Item -LiteralPath $probeBat -Force -ErrorAction SilentlyContinue
    }

    $probeText = ($probeOutput | ForEach-Object { $_.ToString() }) -join "`n"
    $probeText | Set-Content -LiteralPath (Join-Path $OutputDirectory 'probe-build.log') -Encoding UTF8

    if ($probeExit -ne 0) {
        Write-Host $probeText
        throw "probe host build failed with exit code $probeExit"
    }
    $probe = Get-Item -LiteralPath $probePath
    Write-Host ("  {0}  {1:N0} bytes" -f $probe.Name, $probe.Length) -ForegroundColor Green
}

# ---------------------------------------------------------------- 5. exports

Write-Step 'Checking the export table'

$requiredExports = @(
    'EgmNet_GetAbiLayout',
    'EgmNet_ProbeCapabilities',
    'EgmNet_GetDtoLayout',
    'EgmNet_OpenContext',
    'EgmNet_CloseContext',
    'EgmNet_DrainEvents',
    'EgmNet_GetContextStatus',
    'EgmNet_InitRelay',
    'EgmNet_CreateSocketPair',
    'EgmNet_GetConnectionState',
    'EgmNet_CloseConnection',
    'EgmNet_SendMessages',
    'EgmNet_ReceiveMessages',
    'EgmNet_CreatePollGroup',
    'EgmNet_DestroyPollGroup',
    'EgmNet_SetConnectionPollGroup',
    'EgmNet_GetConnectionStats',
    'EgmNet_GetMessageCounters',
    'EgmNet_CreateListenSocketP2P',
    'EgmNet_CloseListenSocket',
    'EgmNet_ConnectP2P',
    'EgmNet_AcceptConnection',
    'EgmNet_GetConnectionInfo',
    'EgmNet_AllocateConnectionToken',
    'EgmNet_ClaimIncomingConnection',
    'EgmNet_CloseConnectionChecked',
    'EgmNet_GetLocalTimestamp'
)
$verified = $false

# dumpbin lives under <VS install>\VC\Tools\MSVC\<version>\bin\Hostx64\x64.
# vcvars64.bat is at <VS install>\VC\Auxiliary\Build\vcvars64.bat, so the VC root is
# three directories up from that file, not two.
$vcRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $vcvars))
$vcToolsRoot = Join-Path $vcRoot 'Tools\MSVC'
$dumpbin = $null
if (Test-Path -LiteralPath $vcToolsRoot) {
    $toolset = Get-ChildItem -LiteralPath $vcToolsRoot -Directory |
        Sort-Object Name -Descending | Select-Object -First 1
    if ($toolset) {
        $candidate = Join-Path $toolset.FullName 'bin\Hostx64\x64\dumpbin.exe'
        if (Test-Path -LiteralPath $candidate) { $dumpbin = $candidate }
    }
}

if ($dumpbin) {
    $dump = (& $dumpbin /nologo /exports $dllPath 2>&1) -join "`n"
    $absent = @($requiredExports | Where-Object { $dump -notmatch [Regex]::Escape($_) })
    if ($absent.Count -gt 0) {
        Write-Host $dump
        throw ("required export(s) missing or decorated: " + ($absent -join ', '))
    }
    $verified = $true
    Write-Host ("  {0} exports verified (dumpbin)" -f $requiredExports.Count) -ForegroundColor Green
}

if (-not $verified) {
    # Fall back to the repository's own PE reader, which is also what the migration
    # evidence used, so the check still runs on machines without dumpbin.
    $peExports = Join-Path $bridgeRoot 'tools\pe_exports.py'
    $python = (Get-Command python -ErrorAction SilentlyContinue).Source
    if ($python -and (Test-Path -LiteralPath $peExports)) {
        $dump = (& $python $peExports $dllPath @requiredExports 2>&1) -join "`n"
        $absent = @($requiredExports | Where-Object { $dump -notmatch [Regex]::Escape($_) })
        if ($absent.Count -gt 0) {
            Write-Host $dump
            throw ("required export(s) missing or decorated: " + ($absent -join ', '))
        }
        $verified = $true
        Write-Host ("  {0} exports verified (pe_exports.py)" -f $requiredExports.Count) -ForegroundColor Green
    }
}

if (-not $verified) {
    throw 'no PE reader available (dumpbin or python+pe_exports.py); refusing to report success'
}

Write-Step 'Writing the build stamp'
# The managed loader (src/EtgMultiplayerSteamSocketsNative.cs) refuses to bind a bridge
# whose stamp is missing, stale or from another ABI, so the stamp is part of the artifact.
$bridgeSource = Join-Path $bridgeRoot 'src\etgm_steamnet_bridge.cpp'
$headerSource = Join-Path $bridgeRoot 'include\etgm_steamnet_bridge.h'
$bridgeText = Get-Content -LiteralPath $bridgeSource -Raw
$headerText = Get-Content -LiteralPath $headerSource -Raw
$buildIdMatch = [Regex]::Match($bridgeText, 'EGMT_BUILD_ID\s+(\d+)')
if (-not $buildIdMatch.Success) { throw ('EGMT_BUILD_ID not found in ' + $bridgeSource) }
$sdkIdMatch = [Regex]::Match($bridgeText, 'EGMT_SDK_HEADERS_ID\s+"([^"]+)"')
if (-not $sdkIdMatch.Success) { throw ('EGMT_SDK_HEADERS_ID not found in ' + $bridgeSource) }
$abiMatch = [Regex]::Match($headerText, '#define\s+EGMT_ABI_VERSION\s+(\d+)')
if (-not $abiMatch.Success) { throw ('EGMT_ABI_VERSION not found in ' + $headerSource) }
$dllInfo = Get-Item -LiteralPath $dllPath
$dllHash = (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash.ToLowerInvariant()
$stampPath = $dllPath + '.build.txt'
$stampLines = New-Object System.Collections.Generic.List[string]
$stampLines.Add('# etgm_steamnet_bridge.dll build stamp, written by build_bridge.ps1')
$stampLines.Add('buildId=' + $buildIdMatch.Groups[1].Value)
$stampLines.Add('abiVersion=' + $abiMatch.Groups[1].Value)
$stampLines.Add('moduleBytes=' + $dllInfo.Length)
$stampLines.Add('moduleSha256=' + $dllHash)
$stampLines.Add('sdkHeaderId=' + $sdkIdMatch.Groups[1].Value)
[System.IO.File]::WriteAllLines($stampPath, $stampLines, (New-Object System.Text.UTF8Encoding($false)))
Write-Host ('  buildId={0} abiVersion={1} bytes={2}' -f $stampLines[1].Substring(8), $stampLines[2].Substring(11), $dllInfo.Length) -ForegroundColor Green
Write-Host ('  sha256={0}' -f $dllHash) -ForegroundColor Green
Write-Host ('  $stampPath') -ForegroundColor Green

Write-Step 'Done'
Write-Host "  $dllPath" -ForegroundColor Green
if (Test-Path -LiteralPath $probePath) {
    Write-Host "  $probePath" -ForegroundColor Green
}
