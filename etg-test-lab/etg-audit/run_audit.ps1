#requires -Version 7.0
param(
    [string]$ModDll = '',
    [string]$NativeDir = '',
    [string]$Rules = 'all',
    [string]$OutJson = ''
)
$ErrorActionPreference = 'Stop'
$auditDir = $PSScriptRoot
$labRoot  = Split-Path -Parent $auditDir
$modRoot  = Split-Path -Parent $labRoot
$gameRoot = Split-Path -Parent $modRoot
$csc      = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not $ModDll)    { $ModDll    = Join-Path $modRoot  'build\EtgMultiplayerMod.dll' }
if (-not $NativeDir) { $NativeDir = Join-Path $gameRoot 'EtG_Data\Managed' }
$cecilSrc = Join-Path $gameRoot 'BepInEx\core\Mono.Cecil.dll'
$binDir   = Join-Path $auditDir 'bin'
$null = New-Item -ItemType Directory -Path $binDir -Force
$exePath  = Join-Path $binDir 'etg-audit.exe'
$cecilDst = Join-Path $binDir 'Mono.Cecil.dll'
if (-not $OutJson)   { $OutJson   = Join-Path $binDir 'audit.json' }

Copy-Item -LiteralPath $cecilSrc -Destination $cecilDst -Force

$sources = @(
    'Program.cs','HarmonyIndex.cs',
    'Rules\AuditModels.cs','Rules\QuarantineEntryRule.cs','Rules\NonIdempotentApiRule.cs',
    'Rules\LoopAudioPairRule.cs','Rules\AnimatorHealthRule.cs','Rules\HotPathBoxingRule.cs'
) | ForEach-Object { Join-Path $auditDir $_ }

& $csc /nologo /utf8output /langversion:5 /target:exe "/out:$exePath" "/r:$cecilDst" @sources
if ($LASTEXITCODE -ne 0) { throw "etg-audit compile failed: $LASTEXITCODE" }

& $exePath scan --mod "$ModDll" --native "$NativeDir" --rules "$Rules" --out "$OutJson"
exit $LASTEXITCODE
