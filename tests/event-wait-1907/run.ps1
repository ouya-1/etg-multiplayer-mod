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
非游戏收件人，各包带不同序号，未测游戏编码压缩或分发。每轮 32B 回执，含轮号和实测 Event 出队点（先收全该轮才回）。
72 轮最多 306 正向报文和 72 个回执；目标轮距 600ms，500ms 回执超时，60s 总限。不启用劣化，不重试不补样本。
Sleep(1) 抖动、两端泵开销与 CLR 调度都在样本内；不是网卡延迟、游戏表现或排队根因。
CSV 只有同进程才计算 ready_observed_us。跨主机仅比较 ready_receipt_us；receiver_tick 属对端的钟。
随附 udp-20261127.csv 是一次完整本机实测；复跑不会覆盖它。ready_dispatch=进入 TrySend 前，ready_accepted=成功返回，
ready_observed=收端 Receive 返回（非网卡到达），ready_receipt=发端观察到关联回执。每组 16 对，p95 为 nearest rank 的最大值。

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
$csv = Join-Path $out 'udp.csv'
& (Join-Path $out 'UdpLoopback.exe') > $csv
if ($LASTEXITCODE) { throw "UDP run incomplete; partial observations: $csv" }
$rows = @(Import-Csv -LiteralPath $csv | Where-Object phase -eq 'sample')
if ($rows.Count -ne 64) { throw 'Incomplete; expected two campaigns of 16 complete pairs.' }
# N=16 per arm: p50=mean of middle two, p95=nearest rank (therefore the maximum). Delta is taken BEFORE quantiles.
function Get-Quantiles([double[]]$Values) { $v = @($Values | Sort-Object); '{0:F2}/{1:F2}' -f (($v[7]+$v[8])/2),$v[15] }
foreach ($group in $rows | Group-Object burst) {
    foreach ($metric in 'lateness_us','ready_dispatch_us','ready_accepted_us','ready_observed_us','ready_receipt_us') {
        $baseline = @($group.Group | Where-Object arm -eq 'baseline' | ForEach-Object { [double]$_.$metric })
        $load = @($group.Group | Where-Object arm -eq 'load' | ForEach-Object { [double]$_.$metric })
        $delta = @(for ($i = 0; $i -lt 16; $i++) { $load[$i] - $baseline[$i] })
        'burst {0} {1}: baseline={2}, load={3}, paired_delta={4} us (p50/p95, n=16)' -f $group.Name,$metric,(Get-Quantiles $baseline),(Get-Quantiles $load),(Get-Quantiles $delta)
    }
}
