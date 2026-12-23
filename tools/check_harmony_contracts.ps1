param(
    [string]$ModDll = "",
    [string]$ManagedDir = "",
    [string]$BepInExCoreDir = "",
    [switch]$ShowPairs
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$gameRoot = Split-Path -Parent $repoRoot
if (!$ModDll) { $ModDll = Join-Path $repoRoot 'build\EtgMultiplayerMod.dll' }
if (!$ManagedDir) { $ManagedDir = Join-Path $gameRoot 'EtG_Data\Managed' }
if (!$BepInExCoreDir) { $BepInExCoreDir = Join-Path $gameRoot 'BepInEx\core' }

# The checker is a metadata reader. Do not load the game or the mod into the process.
function Require-Input([string]$path, [bool]$directory) {
    $item = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    if (!$item -or $item.PSIsContainer -ne $directory) { throw "Missing input: $path" }
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked input: $path" }
    return $item.FullName
}

$rc = 2
$scratch = $null
try {
    $ModDll = Require-Input $ModDll $false
    $ManagedDir = Require-Input $ManagedDir $true
    $BepInExCoreDir = Require-Input $BepInExCoreDir $true
    $cecil = Require-Input (Join-Path $BepInExCoreDir 'Mono.Cecil.dll') $false
    $null = Require-Input (Join-Path $BepInExCoreDir '0Harmony.dll') $false
    $null = Require-Input (Join-Path $ManagedDir 'Assembly-CSharp.dll') $false
    $null = Require-Input (Join-Path $ManagedDir 'mscorlib.dll') $false
    $src = Require-Input (Join-Path $PSScriptRoot 'HarmonyContractChecker.cs') $false

    $csc = @('Framework64','Framework') | ForEach-Object {
        Join-Path $env:WINDIR "Microsoft.NET\$_\v4.0.30319\csc.exe"
    } | Where-Object { [IO.File]::Exists($_) } | Select-Object -First 1
    if (!$csc) { throw 'C# compiler not found' }
    $dir = Join-Path $repoRoot ('.harmony-contract-' + [Guid]::NewGuid().ToString('N'))
    $scratch = (New-Item -ItemType Directory -Path $dir -ErrorAction Stop).FullName
    $exe = Join-Path $scratch 'HarmonyContractChecker.exe'
    $ref = Join-Path $scratch 'Mono.Cecil.dll'
    Copy-Item -LiteralPath $cecil -Destination $ref
    & $csc /nologo /langversion:5 /optimize+ /target:exe ("/out:" + $exe) ("/r:" + $ref) $src
    if ($LASTEXITCODE -ne 0) { throw "Checker compilation exited $LASTEXITCODE" }
    if ($ShowPairs) { & $exe $ModDll $ManagedDir $BepInExCoreDir '--pairs' }
    else { & $exe $ModDll $ManagedDir $BepInExCoreDir }
    $rc = $LASTEXITCODE
} catch {
    [Console]::Error.WriteLine("BLOCKED: " + $_.Exception.Message)
} finally {
    if ($scratch) {
        # No recursive delete. Only the two paths this invocation owns.
        foreach ($name in @('HarmonyContractChecker.exe','Mono.Cecil.dll')) {
            $owned = Join-Path $scratch $name
            if ([IO.File]::Exists($owned)) { [IO.File]::Delete($owned) }
        }
        [IO.Directory]::Delete($scratch, $false)
    }
}
exit $rc
