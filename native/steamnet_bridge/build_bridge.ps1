[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$OutputDirectory,
    [string]$SdkDirectory,
    [string]$Compiler,
    [switch]$SkipProbe,
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
if ($Clean) { throw '-Clean no longer deletes directories. Use a new OutputDirectory.' }

$bridgeRoot = $PSScriptRoot
$includeDir = Join-Path $bridgeRoot 'include'
$mainSource = Join-Path $bridgeRoot 'src/etgm_steamnet_bridge.cpp'
if (-not $SdkDirectory) { $SdkDirectory = Join-Path $includeDir 'steam' }
$SdkDirectory = (Resolve-Path -LiteralPath $SdkDirectory).Path
$sdkInclude = Split-Path -Parent $SdkDirectory
$interfaces = @{
    'isteamnetworkingsockets.h' = 'SteamNetworkingSockets013'
    'isteamnetworkingutils.h' = 'SteamNetworkingUtils004'
}
foreach ($headerName in $interfaces.Keys) {
    $headerText = Get-Content -LiteralPath (Join-Path $SdkDirectory $headerName) -Raw
    if ($headerText -notmatch ('(?m)^#define\s+STEAMNETWORKING(?:SOCKETS|UTILS)_INTERFACE_VERSION\s+"' + $interfaces[$headerName] + '"\s*$')) {
        throw "SDK interface mismatch: $headerName must declare $($interfaces[$headerName])."
    }
}

if (-not $Compiler) {
    $configuredCompiler = Get-Command cl.exe -ErrorAction SilentlyContinue
    if (-not $configuredCompiler) {
        $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
        if (-not (Test-Path -LiteralPath $vswhere)) { throw 'Configure an MSVC x64 environment or supply Compiler, INCLUDE and LIB.' }
        $installation = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
        if ($LASTEXITCODE -ne 0 -or -not $installation) { throw 'MSVC x64 installation not found.' }
        $vcvars = Join-Path $installation 'VC/Auxiliary/Build/vcvars64.bat'
        $environment = & $env:ComSpec /d /s /c ('"call "' + $vcvars + '" >nul && set"')
        if ($LASTEXITCODE -ne 0) { throw 'vcvars64.bat failed.' }
        foreach ($entry in $environment) {
            if ($entry -match '^([^=]+)=(.*)$') { [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], 'Process') }
        }
        $configuredCompiler = Get-Command cl.exe -ErrorAction Stop
    }
    $Compiler = $configuredCompiler.Source
}
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path
$toolDirectory = Split-Path -Parent $Compiler
$linker = Join-Path $toolDirectory 'link.exe'
$dumpbin = Join-Path $toolDirectory 'dumpbin.exe'
if ([IO.Path]::GetFileName($Compiler) -ine 'cl.exe' -or
    -not (Test-Path -LiteralPath $linker) -or -not (Test-Path -LiteralPath $dumpbin)) {
    throw 'The release bridge requires MSVC cl.exe, link.exe and dumpbin.exe.'
}

if (-not $OutputDirectory) { $OutputDirectory = Join-Path $bridgeRoot "build/x64/$Configuration" }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory must be new for each build.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
$objDirectory = Join-Path $OutputDirectory 'obj'
$null = New-Item -ItemType Directory -Path $objDirectory
$dllPath = Join-Path $OutputDirectory 'etgm_steamnet_bridge.dll'
$stampPath = $dllPath + '.build.txt'

function Invoke-BuildTool([string]$File, [string[]]$Arguments, [string]$Log) {
    $output = @(& $File @Arguments 2>&1)
    $exitCode = $LASTEXITCODE
    @($File; ($Arguments -join ' '); $output) | Set-Content -LiteralPath $Log -Encoding utf8
    if ($exitCode -ne 0) { throw "Tool failed with exit code ${exitCode}: $File (log: $Log)" }
    return ($output -join "`n")
}

$commonArgs = @('/nologo', '/c', '/EHsc', '/std:c++14', '/W4', '/MT', '/GS', '/Gy', '/Gw', '/fp:precise',
    '/DWIN32_LEAN_AND_MEAN', '/DNOMINMAX', '/D_CRT_SECURE_NO_WARNINGS', ('/I' + $sdkInclude), ('/I' + $includeDir))
if ($Configuration -eq 'Debug') { $commonArgs += @('/Od', '/Zi', '/RTC1', '/D_DEBUG') }
else { $commonArgs += @('/O2', '/Oi', '/DNDEBUG') }
$commonLink = @('/nologo', '/MACHINE:X64', '/DYNAMICBASE', '/NXCOMPAT', '/OPT:REF', '/OPT:ICF', '/MANIFEST:NO')
if ($Configuration -eq 'Debug') { $commonLink += '/DEBUG' }
$objPath = Join-Path $objDirectory 'etgm_steamnet_bridge.obj'
$compileArgs = $commonArgs + @(('/Fo' + $objPath), ('/Fd' + (Join-Path $OutputDirectory 'bridge-compile.pdb')), $mainSource)
$null = Invoke-BuildTool $Compiler $compileArgs (Join-Path $OutputDirectory 'build.log')
# Store the build ID in the PE ImageVersion so package verification need not load a DLL.
$bridgeText = Get-Content -LiteralPath $mainSource -Raw
$buildIdMatch = [regex]::Match($bridgeText, '#define\s+EGMT_BUILD_ID\s+(\d+)')
if (-not $buildIdMatch.Success) { throw 'Bridge build ID missing.' }
$buildId = [uint32]$buildIdMatch.Groups[1].Value
$imageVersion = '/VERSION:{0}.{1}' -f ($buildId -shr 16), ($buildId -band 0xffff)
$linkArgs = $commonLink + @('/DLL', $imageVersion, ('/OUT:' + $dllPath), ('/PDB:' + (Join-Path $OutputDirectory 'etgm_steamnet_bridge.pdb')),
    ('/IMPLIB:' + (Join-Path $OutputDirectory 'etgm_steamnet_bridge.lib')), $objPath,
    'kernel32.lib', 'user32.lib', 'version.lib', 'advapi32.lib')
$null = Invoke-BuildTool $linker $linkArgs (Join-Path $OutputDirectory 'link.log')

$probeSource = Join-Path $bridgeRoot 'probe/etgm_bridge_probe.cpp'
if (-not $SkipProbe -and (Test-Path -LiteralPath $probeSource)) {
    $probeObj = Join-Path $objDirectory 'etgm_bridge_probe.obj'
    $probePath = Join-Path $OutputDirectory 'etgm_bridge_probe.exe'
    $probeArgs = $commonArgs + @(('/Fo' + $probeObj), ('/Fd' + (Join-Path $OutputDirectory 'probe-compile.pdb')), $probeSource)
    $null = Invoke-BuildTool $Compiler $probeArgs (Join-Path $OutputDirectory 'probe-build.log')
    $probeLink = $commonLink + @(('/OUT:' + $probePath), ('/PDB:' + (Join-Path $OutputDirectory 'etgm_bridge_probe.pdb')),
        '/SUBSYSTEM:CONSOLE', $probeObj, 'kernel32.lib')
    $null = Invoke-BuildTool $linker $probeLink (Join-Path $OutputDirectory 'probe-link.log')
}

$requiredExports = @(
    'EgmNet_GetAbiLayout', 'EgmNet_ProbeCapabilities', 'EgmNet_GetDtoLayout',
    'EgmNet_OpenContext', 'EgmNet_CloseContext', 'EgmNet_DrainEvents', 'EgmNet_GetContextStatus',
    'EgmNet_GetLocalPingMarker', 'EgmNet_EstimateDirectoryPing',
    'EgmNet_InitRelay', 'EgmNet_WarmRelayAccess', 'EgmNet_CreateSocketPair', 'EgmNet_GetConnectionState', 'EgmNet_CloseConnection',
    'EgmNet_SendMessages', 'EgmNet_ReceiveMessages', 'EgmNet_CreatePollGroup', 'EgmNet_DestroyPollGroup',
    'EgmNet_SetConnectionPollGroup', 'EgmNet_GetConnectionStats', 'EgmNet_GetMessageCounters',
    'EgmNet_CreateListenSocketP2P', 'EgmNet_CloseListenSocket', 'EgmNet_ConnectP2P', 'EgmNet_AcceptConnection',
    'EgmNet_GetConnectionInfo', 'EgmNet_AllocateConnectionToken', 'EgmNet_ClaimIncomingConnection',
    'EgmNet_CloseConnectionChecked', 'EgmNet_GetLocalTimestamp', 'EgmNet_FlushMessagesOnConnection'
)
$exports = Invoke-BuildTool $dumpbin @('/nologo', '/exports', $dllPath) (Join-Path $OutputDirectory 'exports.log')
$exportNames = @([regex]::Matches($exports, '(?m)^\s*\d+\s+[0-9A-Fa-f]+\s+[0-9A-Fa-f]{8}\s+(EgmNet_\w+)\s*$') |
    ForEach-Object { $_.Groups[1].Value })
$absent = @($requiredExports | Where-Object { $_ -cnotin $exportNames })
if ($absent.Count) { throw ('Required exports missing or decorated: ' + ($absent -join ', ')) }
$headers = Invoke-BuildTool $dumpbin @('/nologo', '/headers', $dllPath) (Join-Path $OutputDirectory 'pe-headers.log')
if ($headers -notmatch '8664 machine \(x64\)') { throw 'Bridge must be an x64 PE image.' }
$dependencies = Invoke-BuildTool $dumpbin @('/nologo', '/dependents', $dllPath) (Join-Path $OutputDirectory 'dependencies.log')
$imports = Invoke-BuildTool $dumpbin @('/nologo', '/imports', $dllPath) (Join-Path $OutputDirectory 'imports.log')
if (($dependencies + "`n" + $imports) -match '(?i)\b(?:vcruntime\w*|msvcp\w*|msvcr\w*|ucrtbase|api-ms-win-crt-[\w-]+|libc\+\+|libunwind|libwinpthread-1)\.dll\b') {
    throw 'The /MT release bridge unexpectedly imports a dynamic CRT. See imports.log and dependencies.log.'
}

$headerText = Get-Content -LiteralPath (Join-Path $includeDir 'etgm_steamnet_bridge.h') -Raw
$sdkIdMatch = [regex]::Match($bridgeText, '#define\s+EGMT_SDK_HEADERS_ID\s+"([^"]+)"')
$abiMatch = [regex]::Match($headerText, '#define\s+EGMT_ABI_VERSION\s+(\d+)')
if (-not $sdkIdMatch.Success -or -not $abiMatch.Success) { throw 'Bridge build metadata missing.' }
$stampLines = @(
    'buildId=' + $buildIdMatch.Groups[1].Value
    'abiVersion=' + $abiMatch.Groups[1].Value
    'moduleBytes=' + (Get-Item -LiteralPath $dllPath).Length
    'moduleSha256=' + (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash.ToLowerInvariant()
    'sdkHeaderId=' + $sdkIdMatch.Groups[1].Value
)
[IO.File]::WriteAllLines($stampPath, $stampLines, [Text.UTF8Encoding]::new($false))
Write-Output "Built $dllPath"
Write-Output "Stamp $stampPath"
Write-Output "MSVC /MT; ABI=$($abiMatch.Groups[1].Value); buildId=$($buildIdMatch.Groups[1].Value); exports=$($exportNames.Count)"
