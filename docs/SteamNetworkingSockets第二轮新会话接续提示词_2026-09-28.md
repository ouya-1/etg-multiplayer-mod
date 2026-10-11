# SteamNetworkingSockets 第二轮新会话接续提示词

日期：2026-09-28。本提示词接续已经实施 R01-R09、P2.5/P3/P4 离线工作的版本，不是第一次迁移提示词。

## 提示词正文

请继续当前 Enter the Gungeon 联机 Mod 的 SteamNetworkingSockets 迁移。你负责实际修代码、测试和更新原进度，不只是再写计划。

工作目录：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
```

### 1. 先读取并核对

按以下顺序阅读。全部路径均以工作目录为根，实际打开时使用完整路径：

1. `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets迁移实施方案_2026-09-27.md`
2. `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets迁移进度_2026-09-27.md`
3. `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets第二轮复审与修改细则_2026-09-28.md`
4. `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets虚拟机双账号测试方案_2026-09-28.md`
5. `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets迁移策略审计_2026-09-28.md`

历史背景也要核对，但不要把历史未修状态套到新代码：

- `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets迁移审查建议_2026-09-28.md`
- `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets代码修改细则_2026-09-28.md`
- `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets新会话接续提示词_2026-09-28.md`

原实施方案决定目标；本轮复审针对当前实现补充具体问题；进度的勾选不是免检证明。代码、运行证据与文档矛盾时先查清原因并记录，不直接相信任何一边。

根目录已有 `.codegraph/`，优先 CodeGraph。索引明确标记变化/未覆盖时读磁盘文件，不自行重建索引。不要回滚其他人的修改。

### 2. 接手状态

- R01-R09 已有修复，P2.5/P3/P4 有大量离线证据，不要从头重做。
- 本轮审查快照：
  `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\next-round\sns-review2-20260928-190127`
- 快照原始 `inputs.csv` 为 413 文件；审查时与工作目录一致。你接手时重新核对，不能假定之后没有修改。
- 最近进度候选 `r8-22e60a58fc48-p79-53e4b4`，协议 79/recovery 6；bridge ABI 4/27 exports/29 DTO。
- 审查复跑 Adapter 60/60、Native loader 10/10、绑定 6/6、发送边界 6/6。快照还保存准入 4/4、检查点 5/5。
- **新增 W201-W205 缺陷见证 5/5 复现，不是验收成功。**
- 当前仍有 4 组必须处理的问题，不是只等双账号：S2-01/S2-02/S2-03 为 P1，S2-04 为 P2。
- Steam 原生 POC 历史已做 480 真运行时自连；产品 adapter -> 真 bridge -> 双真实账号，以及完整游戏恢复/四端仍未闭合。
- 保留 Legacy 和 UDP；未达原方案验收门槛前不删 Legacy、不改默认、不静默 fallback。

### 3. 第一阶段：修本轮问题

#### S2-01：拆开本地生产准入和排空

文件：`EtgMultiplayerBaselineTransfer.cs`、`EtgMultiplayerWorkScheduler.cs`、`EtgMultiplayerGoopBaseline.cs`、`EtgMultiplayerMod.cs`。

当前整份 snapshot 入 pending 后，>128KiB 触发本地暂停，TrySendTo 又挡自身当前 Bulk，导致 129KiB 在健康连接上 120 帧 0 次发送。>256KiB 整体被拒，重试无法变小。

实现要求：

- 本地高水位限制新增待提交数据，不阻止已入账数据排空；SDK 背压仍有效。
- snapshot 存储预算和 per-peer pending-submit 窗口分离，分片分窗进入待提交账。
- cursor 只随 Sent/BufferConsumed 前进；WouldBlock 原地保留；取消准确扣账。
- 应用级 BaselineApplied 不被 SDK 成功取代。
- 封装后网络长度与 snapshot 内存分别计量；保持明确硬上限。
- 不靠提高阈值、删除保护、无上限队列或跳过测试解决问题。

#### S2-02：恢复 per-peer 隔离与生命周期清理

文件：上面的 tracker/outbox，以及 `EtgMultiplayerSession.cs`、`EtgMultiplayerGoop.cs` 和实际重连/退房入口。

当前 SendGoopBaseline 的全局 ActiveCount 闸门会拒绝不相关 peer。Suspended 在 floor 检查之前退出、Expire 也跳过，连接清理没释放 tracker，使旧 transfer 永久占位。

实现要求：

- 按目标 peer 检查信用；昂贵 snapshot 生成节流与向不同 peer 开启缓存快照分开。
- floor/session/连接归属检查覆盖 Send、Suspended、Complete，不放在 Send 专有路径后。
- 断连回收旧 pending；新 handle 上明确重开。清理按旧 peer/代次核对，不能只按 slot 删除。
- 退房/卸载无需再 tick 也可回收；迟到 Applied 不释放新连接窗口。
- 排空轮转并登记所有等待 stream，不让最小 slot 独占全部 8 条预算。

#### S2-03：可靠本地丢失升级必须真正进入恢复

文件：`EtgMultiplayerMod.cs` 的 NoteUntoleratedDrop/BroadcastPacket/PumpReceive，`EtgMultiplayerSession.cs`、`EtgMultiplayerFoyerLobby.cs`、Steam 连接清理入口。

当前主机达到阈值后直接调用 DropConnection/TryHoldLobbySeat，但这些函数假设调用者已摘 peers；新调用点没有摘表，也没有关闭仍存活的 transport。

实现要求：

- 单 peer 故障动作去重、隔离旧流量、条件摘表、清 deferred/outbox、checked close、按恢复语义保留参与者/席位。
- 不在 BroadcastPacket 的 foreach 内直接 Remove；安排在安全汇合点执行，避免制造新的枚举异常。
- 不误用主动离开/踢人的永久释放席位流程。
- 实测从收包溢出和广播闸门触发，不只测 helper 被调用。

#### S2-04：当前对象归属失效后停用旧记录

文件：`EtgMultiplayerSteamSocketsTransport.cs`，必要时 native bridge/DTO/loader。

当前 TryGetOwnedInfo=Mismatched 后只计数，旧记录仍 Connected 并可 raw-handle 发送。

实现要求：

- 旧回调矛盾只是忽略；当前对象矛盾则退休/隔离旧 peer、清 staging、停止发送/准入、只报告一次。
- 不无保护地 Close 新所有者的 raw handle。
- 接受和发送前的归属保证明确；若增加 expected-token ABI，所有 native/managed/layout/stamp/fake/probe 同步。
- 保留同 SteamID 重连与旧 token 回调不伤健康新连接的既有回归。

具体行号、根因、修法和验收矩阵见本轮复审文档，不要只执行上面摘要。

### 4. 验证要求与命令

先用旧快照确认见证能复现，再在正式测试里编写“期望正确行为”的断言。旧快照退出 0 不能给修复打勾；新增正确断言应修前失败、修后通过。

冻结见证：

```powershell
$review = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\next-round\sns-review2-20260928-190127'
& "$review\run_review2_witnesses.ps1"
```

下面的 Adapter runner **要求 Windows PowerShell 5.1**；不要直接在 pwsh 7 中执行。先进入工作目录：

```powershell
$adapterSources = @(
    'src/EtgMultiplayerTransport.cs',
    'src/EtgMultiplayerSteamSocketsNative.cs',
    'src/EtgMultiplayerTransportPolicy.cs',
    'src/EtgMultiplayerProtocol.cs',
    'src/EtgMultiplayerReliableStream.cs',
    'src/EtgMultiplayerSteamSocketsTransport.cs',
    'src/EtgMultiplayerWorkScheduler.cs',
    'src/EtgMultiplayerBaselineTransfer.cs'
)
& .\tests\test_steam_sockets.ps1 -Mode Adapter -CandidateSources $adapterSources
if ($LASTEXITCODE -ne 0) { throw 'Adapter failed' }
```

`SteamConnectFlow.cs` 由 runner 自行加入，不重复传。新增依赖后同步源集。

Native loader 的已验证源集是上述前 6 个；提供当前桥路径：

```powershell
$nativeSources = $adapterSources[0..5]
& .\tests\test_steam_sockets.ps1 -Mode Native -CandidateSources $nativeSources `
    -BridgePath .\native\steamnet_bridge\build\x64\Release\etgm_steamnet_bridge.dll
if ($LASTEXITCODE -ne 0) { throw 'Native loader failed or blocked' }
```

Native N07 还需要同目录的 `etgm_bridge_probe.exe` 作为“缺桥导出的 x64 模块”负例；缺文件应记录 BLOCKED，不能跳过后说 10/10。

继续运行 `test_steam_admission.ps1`、`test_steam_binding.ps1`、`test_checkpoint_sender.ps1`、`test_send_boundary.ps1`、`test_opcode_reachability.ps1`；再按原 runner 的参数生成候选并跑 R12/R13、受影响回归及 `build_and_run.ps1 -BuildOnly`。不未经授权部署。

测试要跨真实 helper 边界：

- 大基线 producer + tracker + governor + Tick + 发送闸门。
- 重连/换楼/退房 + tracker 回收 + 迟到回执。
- 主机故障触发点 + 单连接故障执行 + 新 peer 恢复。
- 归属查询 + IsPeerConnected/TrySend/TryAcceptIncoming。

桩的边界写明，不用固定返回 true 的恢复桩宣称游戏恢复。新增用例编号先查重，不覆盖已有 A/C/D 测试。

`.ps1` 中含中文时遵守现有编码；`tests/test_r12_contracts.ps1` 是 UTF-8 BOM + LF 的有意例外，不能统一改为 CRLF。保持 C# 5 和游戏实际运行时兼容。

### 5. 第二阶段：真实环境

代码与组合回归闭合后，再按虚拟机方案推进：

1. 确认用户授权和 VM 环境，宿主保持 A，VM 独立 Steam 登录 B。
2. 先两端 AppID 480 的独立测试宿主，优先编译真实 managed adapter 到真 bridge。
3. 现有 prepare_testhost480.py 只准备文件，先核对是否已有跨账号 host/join runner；没有就补，不把 C++ 自会合当产品集成。
4. 明确打印不同 SteamID、相同 AppID/构建/ABI、实际路由和资源对账。
5. 有效 EtG 许可与可用图形环境具备后，再做 AppID 311690 游戏恢复；随后补真正四端与跨公网弱网。

没有账号/VM/许可证时，完成可离线做的修复和测试，仅把对应运行时步骤标未验证。两端通过不等于四端通过。

### 6. 必须保留的限制

- 不退出、切换或顶掉宿主主账号；Steam Guard/密码由用户处理。
- 不替换零售 `steam_api64.dll`，不改零售 AppID，不模拟账号、不绕许可证。
- 不把 480 当成 311690 游戏访问许可；不关闭整个防火墙。
- 不自动安装/重启虚拟化环境或启动/结束用户游戏；需要时先确认授权。
- 不重置工作目录，不覆盖历史快照/日志；遵守仓库要求，修改前只备份实际改动代码。
- 不扩大到玩法、渲染或无关重构；不为适配测试删除业务 ACK/恢复账本。
- 不因旧问题已修就删证据，也不因本轮新问题否认旧局部测试。

### 7. 进度与交付

仍更新原文件：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets迁移进度_2026-09-27.md
```

每批记录：根因/完成内容、修改文件、源码和产物 hash、具体命令、PASS/FAIL/BLOCKED、证据目录、桩边界、下一步。顶部同步 S2-01 至 S2-04 状态。

保留阶段区别：静态审计、离线 helper、抽取式组合、native loader、真 Steam 自连、真实双账号 adapter、真实游戏、四端弱网。不要合并成“迁移已完成”。

现在开始：核对磁盘与 413 文件清单，读本轮复审，复现 W201-W205，先修 S2-01/S2-02。每批给简短结果并继续后续可执行工作，不要停在计划；确需账号、许可或高影响环境操作时，仅暂停相关步骤并说明所需输入。
