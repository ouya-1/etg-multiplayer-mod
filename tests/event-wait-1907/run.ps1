#requires -Version 7
<#
.SYNOPSIS
#1907：只运行固定 UDP 回环，或只编译受控 Steam 对端的测量入口。无地址、次数或发包频率参数。
.EXAMPLE
pwsh -NoProfile -File tests/event-wait-1907/run.ps1
.EXAMPLE
pwsh -NoProfile -File tests/event-wait-1907/run.ps1 -SteamBuildOnly -GameManaged '游戏目录\EtG_Data\Managed'
.NOTES
UDP: 同进程两个产品 UdpTransport、两个线程。产品 TryBind(0) 绑定临时端口；所有发送只到本轮 127.0.0.1 对端。
单包和 12 包（产品每次 flush 的预算）两次 campaign；每组分别 4 预热 + 32 计量，AB/BA 相邻配对。
A=60B 0x21，B=1 或 12 个 268B 0x77 后接同一 0x21；均 Event 通道。合成传输负载，每个 0x77 为 4 条 52B 记录，
非游戏收件人，各包带不同序号，未测游戏编码压缩或分发。两种回执均 32B，同 run/seq。收端 Receive 到 0x21 立即回 Event echo；
若此前所有 shot 已观察，echo 同时证明收齐。否则收端继续读、验证每个唯一 shot，最后一个到达再回 tail-complete。发端必须兼有
真正的 Event echo 和收齐证明；两者也可在返回方向乱序。缺项或超时即中止，不把未收齐的轮次计入成功样本。
72 轮共 306 正向报文，反向 72 个 echo、0～36 个独立完成标记。目标轮距 600ms、每轮同一 500ms 时限、总限 60s，无劣化/重试。
另有确定性乱序对照（不入统计，2s 总限，正反各 2 包）：先发 Event，看到 echo 且轮次未完成才释放尾 shot，再验独立完成。
Sleep(1) 抖动、两端泵开销与 CLR 调度都在样本内；不是网卡延迟、游戏表现或排队根因。
ready_dispatch=进入 TrySend 前，ready_accepted=成功返回，ready_observed=收端 Receive 返回（非网卡到达，仅 UDP 共钟可相减）。
ready_event_echo=发端从就绪到观察到 Event 专属回执的实测往返代理（含双向泵与反向链路，不是单向延迟）；ready_complete_receipt 是
收齐证明回到发端的独立读数，非 Event RTT。接收端原始 receiver_event_tick 绝不与异地主机的 tick 相减。每组 16 对，最近秩 p95 即最大值。
原版 udp-20261127.csv 保留：ready_receipt_us 是“收全该轮后回执”。单包/十二包的就绪→收端配对中位差分别 −0.412/+0.071ms，
轮距抖动可达 14.94ms，不能归因。旧回执字段在乱序时不是 Event RTT；不改写原样本。v2 即时 echo 另见 udp-event-echo-20261127.csv。

SteamBuildOnly 不加载 SDK、不联网。编译产物是供测试宿主使用的入口，不是可连接任意地址的 EXE。
实测先决：两个已授权、已互认的专用测试宿主、同一非空 run GUID、同一 AppID、无游戏/其他流量。
默认先以真实游戏托管引用编译产品两适配器作见证，再单独编译 AttachedSteam.dll 引用宿主 ITransport。
已有授权的测试宿主传 -HostAssembly 指向其实际含 ITransport、PeerHandle、WireProtocol、EnvelopeCodec 的程序集，
重编 AttachedSteam.dll 供该宿主调用；不要把默认编译见证当正式插件/在线宿主，编译见证绝不自行建连。
另一种是把 EventWait1907.cs 和 AttachedSteam.cs 直接编入测试宿主（该宿主已含策略表与上述产品类型）。
Sockets 参考 managed/SteamGameRelay.cs 的 PairSteamRuntime/BeginListen/BeginConnect/Connected 身份核验；
需要匹配的 x64 steam_api64、ABI4 etgm_steamnet_bridge 及原加载依赖，四 lane 可用。本测台不执行旧验收/打包哈希门。
Legacy 需要游戏绑定 Assembly-CSharp-firstpass + 与其匹配的 CSteamworks / Steam API，私有会话已接受指定对端；
不能把 Sockets 的新版 steam_api64 当作游戏 Legacy 的可互换依赖，也不能用 fake SDK 罚时替代。
双方调用 EtgMultiplayer.SteamEventWait1907.MeasureAttached(sender, adapter, admittedPeer, runGuid, bufferLegacyShot,
pump, writer)。receiver 先进入，sender 在 5s 内开始。独占读取该会话；pump 只跑必要 SDK callbacks（Sockets 再 PumpEvents），
不要另行 Receive；结束仍由宿主排空/关闭。Sockets 单条 TrySend，flags 9；Legacy 分别以 false/true 完整各跑一遍
（shot=2/3，Event 和回执始终=2）。两主机不相减原始 tick；跨后端统一用回执往返，或注明观察边界不同。
本票无这种 Steam 对端，编译和依赖识别不算接通。不要运行旧 pair/relay 启动器或变更产品策略。
#>
[CmdletBinding()]
param([switch]$SteamBuildOnly, [string]$GameManaged, [string]$HostAssembly)
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'src'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-eventwait1907-' + [guid]::NewGuid().ToString('N'))
Write-Host "Exclusive output: $out"
$null = New-Item -ItemType Directory -Path $out
$common = @('EtgMultiplayerTransport.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs' | ForEach-Object { Join-Path $src $_ })
$policy = Join-Path $src 'EtgMultiplayerTransportPolicy.cs'
$workload = Join-Path $PSScriptRoot 'EventWait1907.cs'
$flags = '/nologo','/noconfig','/langversion:5','/codepage:65001','/optimize+','/platform:x64','/r:System.dll','/r:System.Core.dll'
if ($SteamBuildOnly) {
    if (!$HostAssembly) {
        if (!$GameManaged) { throw 'Supply -GameManaged (EtG_Data/Managed), or -HostAssembly (already admitted test host build).' }
        $legacy = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerSteamTransport.cs'))
        $adapters = [regex]::Matches($legacy, '(?ms)^        private sealed class SteamP2PTransport : ITransport\r?\n        \{.*?^        \}')
        if ($adapters.Count -ne 1) { throw 'Private product adapter marker changed.' }
        $slice = Join-Path $out 'LegacySlice.cs'
        [IO.File]::WriteAllText($slice, "using System; using System.Globalization; using System.Collections.Generic; using UnityEngine; using Steamworks;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $adapters[0].Value + "`n} }")
        $sources = $common + $policy + @('EtgMultiplayerSteamLobby.cs','EtgMultiplayerSteamSocketsNative.cs','EtgMultiplayerSteamSocketsTransport.cs' | ForEach-Object { Join-Path $src $_ }) + $slice
        $refs = @('Assembly-CSharp-firstpass.dll','UnityEngine.CoreModule.dll' | ForEach-Object { '/r:' + (Join-Path $GameManaged $_) })
        $HostAssembly = Join-Path $out 'ProductAdapterHost.dll'
        & $csc @flags @refs '/target:library' "/out:$HostAssembly" @sources
        if ($LASTEXITCODE) { throw 'Product Steam adapter host did not compile.' }
    }
    $entry = Join-Path $PSScriptRoot 'AttachedSteam.cs'
    & $csc @flags "/r:$HostAssembly" '/target:library' "/out:$out/AttachedSteam.dll" $policy $workload $entry
    if ($LASTEXITCODE) { throw 'Controlled-host entry did not compile.' }
    Write-Host 'COMPILED ONLY: Legacy/Sockets workload for admitted peer; no SDK or peer opened.'
    return
}
$sources = $common + $policy + $workload + (Join-Path $src 'EtgMultiplayerUdpTransport.cs') + (Join-Path $PSScriptRoot 'UdpLoopback.cs')
& $csc @flags '/target:exe' "/out:$out/UdpLoopback.exe" @sources
if ($LASTEXITCODE) { throw 'UDP compilation failed.' }
$csv = Join-Path $out 'udp-event-echo.csv'
& (Join-Path $out 'UdpLoopback.exe') > $csv
if ($LASTEXITCODE) { throw "UDP run incomplete; partial observations: $csv" }
$rows = @(Import-Csv -LiteralPath $csv | Where-Object phase -eq 'sample')
if ($rows.Count -ne 64) { throw 'Incomplete; expected two campaigns of 16 complete pairs.' }
# N=16 per arm: p50=mean of middle two, p95=nearest rank (therefore the maximum). Delta is taken BEFORE quantiles.
function Get-Quantiles([double[]]$Values) { $v = @($Values | Sort-Object); '{0:F2}/{1:F2}' -f (($v[7]+$v[8])/2),$v[15] }
foreach ($group in $rows | Group-Object burst) {
    foreach ($metric in 'lateness_us','ready_dispatch_us','ready_accepted_us','ready_observed_us','ready_event_echo_us','ready_complete_receipt_us') {
        $baseline = @($group.Group | Where-Object arm -eq 'baseline' | ForEach-Object { [double]$_.$metric })
        $load = @($group.Group | Where-Object arm -eq 'load' | ForEach-Object { [double]$_.$metric })
        $delta = @(for ($i = 0; $i -lt 16; $i++) { $load[$i] - $baseline[$i] })
        'burst {0} {1}: baseline={2}, load={3}, paired_delta={4} us (p50/p95, n=16)' -f $group.Name,$metric,(Get-Quantiles $baseline),(Get-Quantiles $load),(Get-Quantiles $delta)
    }
}
