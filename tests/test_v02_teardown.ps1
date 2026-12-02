#requires -Version 7.0
# V02：安装与全部清理出口的组合夹具（离线）。
# 真产品源整体编译：Sockets 传输的 Close/CloseAll/CloseRecord/Dispose/EnsurePollGroup/BeginListen（产品实现）、
# BaselineTransferTracker、FrameWorkGovernor、SteamSocketsNative（DTO + 真加载器 + DescribeResult）。
# 抽取的产品方法：src/EtgMultiplayerSteamBridge.cs 的 InstallSteamSocketsBackend / UninstallSteamSocketsBackend
# （抽取文本里独立的 `SteamSocketsNative` 标识符替换为 `FakeSteamSocketsNative`；`SteamSocketsNativeText` /
#  `SteamSocketsNativeFailure` 因后随词字符不受影响，仍是真类型）。
param(
    [string]$OutputDirectory = '',
    [switch]$Smoke,
    [switch]$BridgeOnly
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReflectionWorldProjection.ps1')
$root = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $OutputDirectory = Join-Path $root ("build/next-round/v02-teardown-{0}-{1}" -f $stamp, $suffix)
}
$out = [System.IO.Path]::GetFullPath($OutputDirectory)
$allowed = [System.IO.Path]::GetFullPath((Join-Path $root 'build/next-round'))
if (-not $out.StartsWith($allowed, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Output outside build/next-round: $out"
}
if (Test-Path -LiteralPath $out) {
    throw "Existing evidence is preserved: $out"
}
New-Item -ItemType Directory -Path $out -Force | Out-Null

function Get-One([string]$label, [string]$text, [string]$name) {
    $pattern = '(?ms)^        private [^\r\n]*\b' + $name + '\b.*?^        \{.*?^        \}'
    $found = [regex]::Matches($text, $pattern)
    if ($found.Count -ne 1) {
        throw "Extraction mismatch: $label $name ($($found.Count))"
    }
    return $found[0].Value
}

# ---- 抽取桥的安装/卸载方法体 ----
$bridgePath = Join-Path $root 'src/EtgMultiplayerSteamBridge.cs'
$bridgeText = Get-Content -LiteralPath $bridgePath -Raw -Encoding UTF8

$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add('using System;')
$pieces.Add('using System.Collections.Generic;')
$pieces.Add('namespace EtgMultiplayer {')
$pieces.Add('public partial class EtgMultiplayerPlugin {')

foreach ($name in @('InstallSteamSocketsBackend', 'UninstallSteamSocketsBackend')) {
    $body = Get-One 'src/EtgMultiplayerSteamBridge.cs' $bridgeText $name
    # 抽取出来的方法保留产品原文，只把访问级别放宽到 internal，让夹具的 main 能直接驱动它们
    # （产品里是 private void；正文一字未改）。
    $body = [regex]::Replace($body, '(?m)^        private ', '        internal ')
    # 只替换独立的类型名，不动 SteamSocketsNativeText / SteamSocketsNativeFailure
    $body = [regex]::Replace($body, '(?<![\w])SteamSocketsNative(?![\w])', 'FakeSteamSocketsNative')
    $pieces.Add($body)
}

# ---- 抽取发送路径方法（tests/SendBoundaryTests.cs 的 D01-D06 依赖它们） ----
$modPath = Join-Path $root 'src/EtgMultiplayerMod.cs'
$modText = Get-Content -LiteralPath $modPath -Raw -Encoding UTF8
foreach ($name in @('SendTo', 'TrySendTo', 'RejectSendTo', 'CompleteSendTo', 'ChannelIdOf')) {
    $body = Get-One 'src/EtgMultiplayerMod.cs' $modText $name
    $body = [regex]::Replace($body, '(?m)^        private ', '        internal ')
    $pieces.Add($body)
}
foreach ($node in (Get-FixtureInnerTypeOverloads $modText)) { $pieces.Add($node.ToString()) }

# ---- 抽取 tracker 的生产清理漏斗（退房 / ClearPeerState / OnDestroy 都经它） ----
if (!$BridgeOnly) {
    $goopMembers = @{
        'EtgMultiplayerGoopBaseline.cs' = @('ClearGoopBaselineSender', 'AbandonGoopBaselineCut', 'ClearGoopCutJobState')
        'EtgMultiplayerGoop.cs' = @('ClearGoopHostRequestSlots', 'ClearGoopResendJobs')
    }
    foreach ($file in $goopMembers.Keys) {
        $goopText = Get-Content -LiteralPath (Join-Path $root "src/$file") -Raw -Encoding UTF8
        foreach ($name in $goopMembers[$file]) {
            $body = Get-One $file $goopText $name
            if ($name -eq 'ClearGoopBaselineSender') { $body = $body.Replace('private void', 'internal void') }
            $pieces.Add($body)
        }
    }
}

$pieces.Add('}')
$pieces.Add('}')
$extractedPath = Join-Path $out 'ProductMethods.cs'
Set-Content -LiteralPath $extractedPath -Value ($pieces -join [Environment]::NewLine) -Encoding utf8

# ---- 复用 tests/SendBoundaryTests.cs 的场景与桩（只把 Time / Peer 变成 partial 以合并夹具扩展） ----
$boundaryFixture = Join-Path $out 'SendBoundaryFixture.cs'
$boundaryText = Get-Content -LiteralPath (Join-Path $root 'tests/SendBoundaryTests.cs') -Raw -Encoding UTF8
$boundaryText = $boundaryText.Replace('internal static class Time', 'internal static partial class Time')
$boundaryText = $boundaryText.Replace('internal sealed class Peer', 'internal sealed partial class Peer')
Set-Content -LiteralPath $boundaryFixture -Value $boundaryText -Encoding utf8

# ---- 编译 ----
$sources = @(
    (Join-Path $root 'src/EtgMultiplayerTransport.cs'),
    (Join-Path $root 'src/EtgMultiplayerTransportPolicy.cs'),
    (Join-Path $root 'src/EtgMultiplayerProtocol.cs'),
    (Join-Path $root 'src/EtgMultiplayerReliableStream.cs'),
    (Join-Path $root 'src/EtgMultiplayerWorkScheduler.cs'),
    (Join-Path $root 'src/SteamGameBridge.cs'),
    (Join-Path $root 'src/EtgMultiplayerSteamSocketsNative.cs'),
    (Join-Path $root 'src/EtgMultiplayerSteamSocketsTransport.cs'),
    (Join-Path $root 'src/EtgMultiplayerBaselineTransfer.cs'),
    (Join-Path $root 'tests/steam-sockets/FakeBridgeExports.cs'),
    $boundaryFixture,
    $extractedPath,
    (Join-Path $root 'tests/V02TeardownTests.cs')
)

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

$exe = Join-Path $out 'V02TeardownTests.exe'
$compileLog = Join-Path $out 'compile.log'
$compileArgs = @('-nologo', '-codepage:65001', '-langversion:5', '-target:exe',
    ('-main:EtgMultiplayer.V02TeardownMain'), ('-out:' + $exe)) + $sources
if ($BridgeOnly) { $compileArgs += '-define:STEAM_BRIDGE_ONLY' }
& $csc @compileArgs 2>&1 | Tee-Object -FilePath $compileLog | Out-Null
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
    throw "V02 fixture compilation failed (exit=$LASTEXITCODE); see $compileLog"
}

# ---- 运行 ----
$runLog = Join-Path $out 'run.log'
$runArgs = @()
if ($Smoke) { $runArgs += '--smoke' }
& $exe @runArgs 2>&1 | Tee-Object -FilePath $runLog | Out-Null
$exit = $LASTEXITCODE
$text = Get-Content -LiteralPath $runLog -Raw
$summary = [regex]::Match($text, 'V02 checks=(\d+) failures=(\d+)')
if (-not $summary.Success) {
    throw "V02 fixture produced no summary line (exit=$exit); see $runLog"
}
$failed = [int]$summary.Groups[2].Value

# ---- 证据 ----
$inputs = New-Object System.Collections.Generic.List[string]
$inputs.Add((Join-Path $root 'tests/V02TeardownTests.cs'))
$inputs.Add((Join-Path $root 'tests/SendBoundaryTests.cs'))
$inputs.Add($extractedPath)
$inputs.AddRange([string[]]$sources)
$rows = foreach ($file in ($inputs | Select-Object -Unique)) {
    $item = Get-Item -LiteralPath $file
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    [pscustomobject]@{ path = $item.FullName.Substring($root.Length + 1); sha256 = $hash.ToLower() }
}
$rows | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8

Write-Host ("V02 mode={0}" -f ($(if ($BridgeOnly) { 'bridge-only' } elseif ($Smoke) { 'smoke' } else { 'full' })))
Write-Host $summary.Value
Write-Host ("V02_OUTPUT {0}" -f $out)

if ($exit -ne 0 -or $failed -ne 0) {
    throw "V02 teardown tests failed (failures=$failed exit=$exit)"
}
