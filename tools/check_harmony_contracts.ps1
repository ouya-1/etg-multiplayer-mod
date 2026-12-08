param(
    [string]$ModDll = "",
    [string]$ManagedDir = "",
    [string]$BepInExCoreDir = ""
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$gameRoot = Split-Path -Parent $repoRoot

if ([string]::IsNullOrWhiteSpace($ModDll)) {
    $ModDll = Join-Path $repoRoot 'build\EtgMultiplayerMod.dll'
}
if ([string]::IsNullOrWhiteSpace($ManagedDir)) {
    $ManagedDir = Join-Path $gameRoot 'EtG_Data\Managed'
}
if ([string]::IsNullOrWhiteSpace($BepInExCoreDir)) {
    $BepInExCoreDir = Join-Path $gameRoot 'BepInEx\core'
}

$cecilDll = Join-Path $BepInExCoreDir 'Mono.Cecil.dll'
if (-not (Test-Path $cecilDll)) {
    throw "Mono.Cecil.dll not found at $cecilDll"
}
if (-not (Test-Path $ModDll)) {
    throw "Mod DLL not found at $ModDll (build first)"
}

$cscCandidates = @(
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe',
    'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw "csc.exe not found"
}

$tempDir = Join-Path $env:TEMP ('etg_harmony_check_' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
try {
    Copy-Item -Path $cecilDll -Destination (Join-Path $tempDir 'Mono.Cecil.dll') -Force
    $checkerCs = Join-Path $PSScriptRoot 'HarmonyContractChecker.cs'
    $checkerExe = Join-Path $tempDir 'HarmonyContractChecker.exe'

    & $csc /nologo /optimize+ /target:exe ("/out:" + $checkerExe) ("/r:" + (Join-Path $tempDir 'Mono.Cecil.dll')) $checkerCs
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to compile HarmonyContractChecker.cs (exit $LASTEXITCODE)"
    }

    & $checkerExe $ModDll $ManagedDir $BepInExCoreDir
    $exitCode = $LASTEXITCODE
    exit $exitCode
} finally {
    if (Test-Path $tempDir) {
        Remove-Item -Path $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
