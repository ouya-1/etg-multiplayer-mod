# SteamNetworkingSockets 第三轮审查

日期：2026-09-28。状态：**审查完成，以下 4 项尚未修复**。

本轮按用户最新要求“再审查一轮”执行，只新增离线审查夹具、证据和 MD，不修改产品源码、不部署、不启停游戏、不切换账号，也不变更 Steam DLL、AppID、默认后端或 Legacy。

## 结论

| 编号 | 优先级 | 发现 | 证据等级 |
| --- | --- | --- | --- |
| S3-01 | P1 | 部分格子未安装，仍以整份快照哈希发送 Applied，主机接受并退休传输 | 真实方法离线反例 R301，含正常安装对照 |
| S3-02 | P2 | 已失去归属的 native 句柄仍留在登记表，CloseContext 最终绕过 token 直接关闭 | 静态完整调用链；未做真实 SDK 误关闭实验 |
| S3-03 | P2 | 全局 8 条哈希历史会淘汰仍在等待确认的快照，合法 Applied 被拒 | 真实 handler/tracker 离线反例 R302，含 7/8 条边界对照 |
| S3-04 | P2 | 基线看门狗漏掉零分片、每块缺分片、缺 End 三类停滞状态 | 真实收包方法/分片器/看门狗离线反例 R303，含有效重拉对照 |

S2 的既有 15 项测试与 Adapter 的 60 项测试本轮仍通过。这证明上一轮已覆盖的修复未回归，不代表真实 Applied、原生兜底清理等组合已经正确。本轮没有重新打开已经修好的大快照自锁等问题；新发现按独立编号记录。

## S3-01：部分安装被确认成完整安装

位置：

- [跳过无法转换的非空格子](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:1014>)。
- [仍保存整份 aggregate 并记入 verified ID](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:1019>)。
- [安装队列排空后发送 Applied 并清掉修复状态](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:1252>)。

**触发条件：** 收到的快照包含至少一个可解析定义和至少一个尚未同步或无法解析的定义。客户端的定义表非空，因此 Begin 可以通过。Chunk 校验传入的 `definitionCount=0` 不拒绝未知索引；End 校验的是收到的 wire 数据哈希，而不是实际装入游戏的格子。

`GoopWireCellToNative` 对未知定义调用 `RequestGoopReplay` 后返回 false，End 却只是 continue，照常保存完整哈希。已知格子的队列一旦排空，安装方法发送同一个完整哈希，随后清空 `goopRepairPending`、`goopBaselineRequested` 和 unresolved IDs。主机验证哈希、peer、floor、Finished 均满足后，释放该传输的确认信用。

**离线反例：** 使用真实 RLE 分片器和 GoopWire 构造 16×16 光栅，其中 2 个非空格子、254 个 EmptySlot。真实 Begin/Chunk/End/转换/队列/Install/Applied handler 与真实 tracker 连起来运行：

```text
正常：expectedCells=2 resident=2 appliedPackets=1 hostRetired=True contract=PASS
未知定义：expectedCells=2 resident=1 appliedPackets=1 hostRetired=True repairPending=False contract=FAIL
```

这里哈希正确、安装不完整，不能以“坏包已被拒绝”解释。主机记录的 cells 只是报告数字，未用于验证快照完整性；客户端还将 ID 记为 verified，重复 Begin 不能补回刚才跳过的格子。地形可能长期不一致，却已经停止本轮修复。

另一个分支反例在入队后令 manager 不可用，同样得到 resident=1 且主机退休。该分支采用显式环境注入，**不声称已证明真实游戏会在此处返回 null manager**；主发现由未知定义路径独立成立。

**建议：** 将“wire 校验完成”和“所有非空格子实际安装完成”分成不同状态。未解析项必须保留为待办或使整次安装失败、重拉，不能用成功排空的子集发送完整 Applied，也不能清掉刚提出的修复请求。覆盖定义表晚到、同 ID 重试、全部定义未知和安装边界失败。累计安装计数不能替代本次快照的完整性证明。

归因：这是接收安装路径的既有问题，S2 新增的严格 sender credit 校验并未覆盖它，不认定为 S2 新引入。

## S3-02：context 兜底清理仍会关闭失去归属的句柄

主位置：[EgmNet_CloseContext 的直接 CloseConnection](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:2087>)。

静态调用链：

1. [native 登记表](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:486>)仅保存 `uint32_t handle`；`EgmTrackConnection` 按 handle 去重，没有保存原 token。
2. [FinishMismatchedRecord](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs:1464>)正确停止旧 peer，并调用 `Release` 清 managed 映射和 staging，但没有撤销 native 登记。另一条 [checked close 失配分支](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp:3766>)也直接返回 mismatch，保留原登记。
3. [UninstallSteamSocketsBackend](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamBridge.cs:313>)先 Dispose adapter，再调用 native CloseContext。被退休的旧记录已不在 adapter 表中，Dispose 不会再处理它。
4. CloseContext 对登记表快照逐个调用裸 `sockets->CloseConnection(handle, ...)`，不再查询 token/归属。

**触发条件与影响：** 与 S2-04 的失配保护使用相同前提：旧 handle 已指向其它拥有者的对象，而且该对象在卸载时仍存在。managed 当时“不误关”的保护被之后的原生兜底绕过，新拥有者的连接会受到关闭操作。用 outbound 连接即可说明这条链，不依赖 listener 清理的额外副作用。

**证据边界：** 这是静态源码缺陷，不声称真实 Steam 已发生句柄复用或误关闭。现有 FakeBridge 的 `EgmNet_CloseContext` 是 Unsupported；S204/S207 中的 `CloseConnectionCalls=0` 只覆盖 managed adapter，不能验证整个卸载链。这个问题也不等同于“查询后、操作前”的另一项竞态。

**建议：** native 登记保存足够的 context/token 归属信息；清理时仍按归属核验。失配时仅退役与旧记录匹配的登记，不关闭新对象，也不能删除已更新为新拥有者的记录。查询失败应保留错误证据，不能退回裸关。增加完整 native context 清理用例，不能只扩充 managed fake 的 close 次数断言。

归因：S2-04 修好了 managed 侧，原生兜底仍有未闭合的生命周期路径；历史 managed PASS 不撤销。

## S3-03：活跃快照的确认哈希被全局历史淘汰

主位置：[RememberSentBaselineAggregate 的无条件淘汰](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:1339>)。

`GoopBaselineSentHistory=8` 是所有 peer 共用的历史长度。淘汰时不检查 `baselineTransfers.HasTransfer(id)`；[Applied handler](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:1292>)又先要求这个字典中有对应哈希，才允许 tracker 处理确认。

**反例：** A 的 baseline 1 已发完，但客户端加载、安装或回执延迟，尚未确认。B 每隔 2.1 秒请求并完成一份新快照，期间 A 的确认信用仍有效：

```text
7 份新快照，14.7s：activeAHashKnown=True，AValidAckRetired=True，contract=PASS
8 份新快照，16.8s：activeAHashKnown=False，AValidAckRetired=False，halfReadyRejects=1，contract=FAIL
```

用例只有两个 peer，每次 B 都以真实 Applied handler 退休自己的传输，间隔也大于产品 2 秒生成节流；不是同时构造 9 个 peer 或 9 份活跃信用。16.8 秒小于 tracker 的 30 秒超时。

因此 A 的合法回执被误判为 half-ready，其接收信用及快照存储无法立即释放，新请求继续受未确认信用限制，直到超时或连接清理。这破坏了 per-peer 独立确认的契约。

**建议：** 将验证哈希与活跃 snapshot 的生命周期绑定；8 条历史只约束已经退休的记录。不要仅把 8 改大。新增测试要求 B 持续生成、退休快照时，A 的合法确认始终能通过；并核验超时/换楼/断连时一起回收哈希。

归因：旧的全局历史策略在 S2 允许不同 peer 独立开启新快照后，成为明确的跨 peer 组合缺陷。用例手动按合法时间线调度真实记账方法，没有执行 Unity 快照采集入口。

## S3-04：看门狗漏判未完成组装

位置：[零块直接返回](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:1095>)及[以块数量代替分片/End 完整性](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs:1103>)。

当 `goopBaselineRequested=false` 时，以下尚未验证、尚未安装的状态均在 TTL 检查之前返回：

- Begin 已到，但没有任何 Chunk。
- 每个公告块都至少收到一个分片，但还有其它分片缺失。
- 所有块的分片都到了，但 End 没到。

字典 entry 数量不是完整块数量，也不是 End/aggregate 已验证的标记。反例通过真实 Begin/Chunk handler 建立状态；缺分片案例先由真实 `EncodeCellParts` 生成两片，只交付第一片，不伪造产品分片方式。时钟推进到 10 秒后，三者均 `timeouts=0 requested=False contract=FAIL`。对照“公告 2 块，实际收到 1 整块”则正确触发 `timeouts=1 requested=True contract=PASS`。

**可达性：** [主机主动发送基线](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoop.cs:620>)不要求客户端先请求。若组装包在本地应用队列中少量丢失、且没有其它 op 缺口，客户端可处于无 pending repair 的状态。[TickGoopRepair](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoop.cs:1531>)在看门狗返回后也会直接结束。不要将本地应用丢失误称为 Steam reliable 网络层必然丢包。

**建议：** 用显式 assembly 阶段区分 AwaitingParts、AwaitingEnd、Installing、Applied；所有尚未完成 aggregate 验证的停滞均受 TTL 保护，真正安装中的状态再豁免。用例应同时证明正常大传输有分片进展时不会误报。

归因：既有组装恢复缺陷，本轮新增反例，不认定为 S2 引入。

## 复现与证据

审查候选：`r8-11f5db335cc0-p79-24d207`，protocol 79 / recovery 6。候选 DLL 标识 SHA256 为 `11F5DB335CC096B6E08CEA232BAF94F91CF23B46684A5D29F5D5477A3CFB6C53`，不是声称本轮又构建或加载了该 DLL。

- [审查 runner](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review3-20260928-200539/run_review3.ps1>)及[边界桩与反例](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review3-20260928-200539/Review3Witnesses.cs>)。
- [最终反例日志](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review3-20260928-200539/run-20260928-201056-923-c2b01f61/run.log>)：9 次检查，3 个正对照 PASS，6 个缺陷场景 contract FAIL，`harnessMismatches=0`。**进程 exit 0 表示反例符合预期，不表示产品通过 9 项正确性检查。**
- [最终冻结源码 hash](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review3-20260928-200539/run-20260928-201056-923-c2b01f61/frozen-inputs.csv>)、[夹具输入 hash](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review3-20260928-200539/run-20260928-201056-923-c2b01f61/fixture-inputs.csv>)。每次运行复制源码并原样抽取命名方法，不能匹配唯一方法就失败。
- [候选前置核验](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review3-20260928-200539/run-20260928-201056-923-c2b01f61/candidate-before.csv>)与[后置核验](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review3-20260928-200539/run-20260928-201056-923-c2b01f61/candidate-after.csv>)均为 430 项 / 0 改动。
- [S2 本轮回归日志](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/s2-integration-20260928-200758-750-2cb41bd0/run.log>)：15 PASS / 0 FAIL，`productVerified=false`。
- [Adapter 本轮回归日志](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/steam-sockets-20260928-201446-977-ebe53fee/run.log>)：60 PASS / 0 FAIL / 0 BLOCKED，`productVerified=false`。
- [最终候选核验](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review3-20260928-200539/candidate-final.csv>)：430 项 / 0 改动；[上一轮冻结树核验](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/next-round/sns-review3-20260928-200539/review2-frozen-final.csv>)：413 项 / 0 改动。

复跑命令：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\next-round\sns-review3-20260928-200539\run_review3.ps1"
```

每次产生独立 run 目录，不覆盖旧证据。若候选 430 项已有修改，runner 会拒绝把新代码冒认为本轮候选，应另外建立修复后的测试基准。

夹具边界：GoopWire、tracker、governor 是完整产品源；收包、验证、转换、队列、安装驱动、确认、看门狗及 repair 标志方法从产品原样抽取。Unity 时钟、定义对象、名称解析、manager/native 写入、网络发送和日志是桩。原生写入桩成功写入所有交给它的格子，并独立统计驻留数量；发送桩成功捕获 Applied，再交给真实主机 handler。没有把游戏物理、渲染、真实网络或跨账号环境说成已通过。

首个夹具编译失败证据保留在 `run-20260928-200758-671-d47281f2`：遗漏 `ReliableTransactionReceiver` 的源码依赖，补齐后成功。中间成功运行 `run-20260928-200932-057-50f6c630` 的缺分片场景之后被收紧为真实分片器产出的两片；最终判断以 20:10:56 的日志为准。

## 未列为缺陷的项目

- Managed 事件队列溢出可能丢失一次性 Incoming/Connected/Terminal，仍需符合 native 128 条连接上限和实际 Pump/消费顺序的可达反例。没有把“fake 一次塞入 257 个同时连接”视为产品证明。
- query 与 send/accept 之间的归属竞态、完整 Receive backlog 到重连恢复、真实加载阶段的时序与性能，仍是已知待补证据，不重复包装为本轮已复现发现。
- 真实双账号/四端、公网、弱网、VM，以及 P2/P3/P4/P5 运行时门仍未完成。本轮没有做部署或 Steam 环境操作。

建议修复顺序：S3-01 完整安装确认、S3-02 原生清理归属、S3-03 活跃哈希寿命、S3-04 组装状态与 TTL。修复时保留本轮冻结证据，将正确性断言改为必须 PASS，再增加失败边界和回归；本报告不把建议计为已实施。
