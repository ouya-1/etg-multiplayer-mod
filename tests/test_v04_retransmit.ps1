<#
V04 重传见证运行器（0x9D / 0x5A）。

* 只抽取**产品真实方法/常量/参数类**（命中数不等于 1 ⇒ 立即失败），不复制产品逻辑。
* 夹具 tests/V04RetransmitWitness.cs 提供 Unity/World 出口的桩与"投递开关"，产品方法原样执行。
* 源文本 pin：修后入口必须存在；修前反例（"丢了就永久"）必须已经消失。
* 输出目录必须位于独占 TEMP 且不得已存在。
#>
#requires -Version 7.0
param(
    [string]$OutputDirectory = '',
    [string]$SourceRoot = '',
    [switch]$Smoke
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($OutputDirectory)) {
    $OutputDirectory = Join-Path $env:TEMP ('v04-retransmit-' + [Guid]::NewGuid().ToString('N'))
} else {
    if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$base = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $out.StartsWith($base + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output outside TEMP'
}
if (Test-Path -LiteralPath $out) { throw 'Existing evidence is preserved' }
$null = New-Item -ItemType Directory -Path $out

$srcRoot = Join-Path $root 'src'
if (-not [string]::IsNullOrEmpty($SourceRoot)) {
    $srcRoot = [IO.Path]::GetFullPath($SourceRoot)
    Write-Host ("SOURCE_ROOT override {0}" -f $srcRoot)
}
$pickupsPath = Join-Path $srcRoot 'EtgMultiplayerPickups.cs'
$chestPath = Join-Path $srcRoot 'EtgMultiplayerChestCarry.cs'
$fixturePath = Join-Path $root 'tests/V04RetransmitWitness.cs'
$pickups = Get-Content -Raw -LiteralPath $pickupsPath
$chest = Get-Content -Raw -LiteralPath $chestPath

function Get-One([string]$label, [string]$text, [string]$pattern, [switch]$Optional) {
    $matches = [regex]::Matches($text, $pattern)
    if ($matches.Count -ne 1) {
        if ($Optional -and $matches.Count -eq 0) { return '' }
        throw "Extraction mismatch: $label ($($matches.Count))"
    }
    return $matches[0].Value
}

function Get-Method([string]$file, [string]$text, [string]$name) {
    return (Get-One "$file $name" $text ("(?ms)^        private [^\r\n]*\b$name\b.*?^        \{.*?^        \}")).TrimEnd()
}

function Get-Class([string]$file, [string]$text, [string]$name) {
    return (Get-One "$file class $name" $text ("(?ms)^        private sealed class $name\b.*?^        \}")).TrimEnd()
}

function Get-Decl([string]$file, [string]$text, [string]$name) {
    return (Get-One "$file $name" $text ("(?m)^        private [^\r\n]*\b$name\b[^\r\n]*")).TrimEnd()
}

$flow = New-Object System.Collections.Generic.List[string]
$flow.Add('using System;')
$flow.Add('using System.Collections.Generic;')
$flow.Add('namespace EtgMultiplayer')
$flow.Add('{')
$flow.Add('    public partial class EtgMultiplayerPlugin')
$flow.Add('    {')

foreach ($name in @('PickupRetractResendCount', 'PickupRetractResendInterval', 'MsgPickupRetract', 'pickupRetractResends', 'dropRetractsSent')) {
    $flow.Add((Get-Decl 'pickups' $pickups $name))
}
foreach ($name in @('ChestCarryResolvedTokenLimit', 'ChestCarryRemoveResendInterval', 'ChestCarryRemoveResendWindow', 'hostCarryResolvePackets', 'hostCarryResolvePacketOrder', 'chestCarryResolveResends')) {
    $flow.Add((Get-Decl 'chest' $chest $name))
}
$flow.Add((Get-Class 'pickups' $pickups 'PendingDrop'))
$flow.Add((Get-Class 'chest' $chest 'PendingChestCarry'))
foreach ($name in @('RemovePendingRetract', 'TickPendingDropRetracts', 'SendPickupRetract')) {
    $flow.Add((Get-Method 'pickups' $pickups $name))
}
foreach ($name in @('ChestCarryKey', 'TickChestCarryResolve', 'ChestCarryPendingHasUnresolved', 'RememberHostCarryResolve', 'ResendHostCarryResolve')) {
    $flow.Add((Get-Method 'chest' $chest $name))
}
$flow.Add('    }')
$flow.Add('}')
$productPath = Join-Path $out 'V04RetransmitMethods.cs'
Set-Content -LiteralPath $productPath -Value ($flow -join "`r`n") -Encoding utf8

# ---- 源文本 pin ----
$pins = @(
    @{ name = 'pickups 撤回条目留在待发队列'; text = $pickups; needle = 'pending.retractNetId = retractNetId;'; want = $true }
    @{ name = 'pickups 首发撤回'; text = $pickups; needle = 'SendPickupRetract(retractNetId, operation);'; want = $true }
    @{ name = 'pickups 待发撤回被每帧推进'; text = $pickups; needle = 'TickPendingDropRetracts();'; want = $true }
    @{ name = 'pickups 主循环跳过撤回条目'; text = $pickups; needle = 'if (drop.retractNetId > 0) continue;'; want = $true }
    @{ name = 'pickups 移除广播收工钩子'; text = $pickups; needle = 'RemovePendingRetract(id);'; want = $true }
    @{ name = 'pickups net id 偏移 pin'; text = $pickups; needle = 'Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);'; want = $true }
    @{ name = 'pickups operation 偏移 pin'; text = $pickups; needle = 'Array.Copy(BitConverter.GetBytes(operation), 0, packet, 12, 4);'; want = $true }
    @{ name = 'chest 宣告循环调用撤回重发'; text = $chest; needle = 'if (TickChestCarryResolve(pending, token, now)) continue;'; want = $true }
    @{ name = 'chest 判重分支定向补发'; text = $chest; needle = 'ResendHostCarryResolve(connection.handle, token, slot);'; want = $true }
    @{ name = 'chest 主机保留移除包'; text = $chest; needle = 'RememberHostCarryResolve(entry.token, packet);'; want = $true }
    # 修前反例（正则，故意不转义）。
    # 0x5A：修前 `LocalGameReclaimed` 分支是"收到 Ack 就摘表"，分支里**没有**撤回待发队列；
    # 所以这条**必须存在**的 pin 同时就是对修前形态的否定（修前 0 命中 ⇒ 失败）。
    @{ name = '0x5A Ack 分支把撤回排进待发队列（修前形态已消失）'; text = $pickups; want = $true; regex = $true
       needle = '(?s)LocalGameReclaimed\(pending\.escrow\.pickup\)\)\s*\{.*?int retractNetId = BitConverter\.ToInt32\(packet, 12\);' }
    # 0x9D：修前"已登记且非 slow ⇒ 不再重发"那一行必须已经不存在。
    @{ name = '修前反例消失（0x9D 已登记即停手）'; text = $chest; want = $false; regex = $true
       needle = 'if \(pending\.acknowledged && !pending\.slow\) continue;   // 已登记：等 resolve，不再重发' }
)
$pinFailures = 0
foreach ($pin in $pins) {
    $pattern = [regex]::Escape($pin.needle)
    if ($pin.ContainsKey('regex') -and $pin.regex) { $pattern = $pin.needle }
    $hit = [regex]::IsMatch($pin.text, $pattern)
    if ($hit -ne $pin.want) {
        $pinFailures++
        Write-Host ("PIN FAIL {0} (found={1} wanted={2})" -f $pin.name, $hit, $pin.want)
    } else {
        Write-Host ("PIN OK   {0}" -f $pin.name)
    }
}
if ($pinFailures -ne 0) { throw "V04 retransmit source pins failed ($pinFailures)" }

# ---- 编译 ----
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'V04RetransmitWitness.exe'
$compileLog = Join-Path $out 'compile.log'
$cscArgs = @('-nologo', '-codepage:65001', '-langversion:5', '-target:exe',
    '-main:EtgMultiplayer.V04RetransmitMain', ('-out:' + $exe), $fixturePath, $productPath,
    (Join-Path $srcRoot 'EtgMultiplayerChestCarryWire.cs'), (Join-Path $srcRoot 'EtgMultiplayerProtocol.cs'),
    (Join-Path $srcRoot 'EtgMultiplayerPacketSlice.cs'),
    (Join-Path $srcRoot 'EtgMultiplayerReliableStream.cs'))
$compileOutput = & $csc @cscArgs 2>&1 | Out-String
Set-Content -LiteralPath $compileLog -Value $compileOutput -Encoding utf8
Write-Host $compileOutput
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) { throw 'V04 retransmit witness failed to compile' }

# ---- 运行 ----
$runArgs = @()
if ($Smoke) { $runArgs += '--smoke' }
$runOutput = & $exe @runArgs 2>&1 | Out-String
Set-Content -LiteralPath (Join-Path $out 'run.log') -Value $runOutput -Encoding utf8
Write-Host $runOutput
if (-not ($runOutput -match "(?m)^V04_RETRANSMIT checks=(\d+) failures=(\d+)\s*$")) {
    throw 'V04 retransmit witness produced no verdict line'
}
$checks = [int]$Matches[1]
$failed = [int]$Matches[2]

[ordered]@{ checks = $checks; failures = $failed; output = $runOutput; nativeExecuted = $false } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8

Write-Host ("V04_RETRANSMIT_OUTPUT {0}" -f $out)
if ($failed -ne 0) { throw "V04 retransmit witness failed (failures=$failed)" }
Write-Host ("V04_RETRANSMIT_OK checks={0}" -f $checks)
