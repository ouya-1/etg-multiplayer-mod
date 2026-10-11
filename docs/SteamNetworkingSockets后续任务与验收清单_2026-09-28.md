# SteamNetworkingSockets 后续任务与验收清单

整理日期：2026-09-28。用途：作为下一轮实施的任务入口，接续已有迁移，不从零重写。

**当前主线：先修第三轮 S3-01～S3-04，再补跨层正确性验证和真实双账号 managed 宿主，最后完成游戏、四端、弱网与 Legacy 退出。不是“迁移已经完成，只差第二账号”。**

本文原版依据 `docs` 下原有 11 份 `SteamNetworkingSockets*.md` 全文整理。第 2～5 节产品缺陷状态仍取自第三轮审查及原进度，并非本轮重新审查结论。

**安装完成后的实测更新：用户已安装 Windows、QGA/vioserial 并登录 Steam B；已实跑桌面 worker、双端 loader 预检和两轮真实双账号 480 探索。双方负载对账完成，但整体均失败：主机在队列排空阶段超时。只读对照已证明产品配置 4 条 lane 却请求 8 条统计，SDK 返回 InvalidParam。可复跑方法、实际证据、新增待修项集中见第 7.9 节。原型不是最终实现，没有关闭 S3、完整 E01/E02 或发布门，后续仍由其他 agent 完善修改和测试。**

用户安装期间的“等待安装、不要操作 VM”是历史状态，此后用户已明确继续并完成 Steam 登录。本轮通过 SSH/QGA 配置了独立测试目录，没有重启 Windows、切换账号、关闭安全功能或修改游戏文件。**后续复跑仍须先核对当前 Steam 使用状态；本记录不构成任意启停游戏、改变网络或破坏性操作的授权。** 原 20:27 部署交接、早期准备文档只作历史参考，最新环境以第 7.9 节及实时只读检查为准。

本文是任务清单，不替代唯一实施台账：[原迁移进度](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移进度_2026-09-27.md>)。历史报告、快照、失败日志保留原样。

## 1. 目标与不可变约束

最终交付是 `ISteamNetworkingSockets + ISteamNetworkingUtils` 正式 Steam 数据通道及其验证，不是替换一个 DLL，也不是永久保留 Legacy 作为迁移成果。

- 保留 Steam Lobby、邀请、目录、主机权威、最多一主三客、稳定参与者身份、恢复事务和楼层屏障。
- 保留独立 UDP 联机能力；共享传输接口、发送策略或生命周期改变时补 UDP 回归。
- 游戏内 Steam runtime 由游戏拥有，Mod 不另行 Init/Shutdown，不增加抢占游戏回调的 pump。
- 使用窄 native bridge；兼容 C# 5、游戏旧 Mono/.NET API 和 x64 加载契约。
- Agent 命令及 PowerShell 脚本统一使用 PowerShell 7（`pwsh.exe`），显式选定可执行文件；不使用 Windows PowerShell 5.1，不自动回退。游戏 C# 5/旧 Mono 约束不因此改变。
- 保留 1200B 数据报上限、精确长度 managed 收包和可核对的 native 消息释放。
- `Connected` 不等于业务握手完成；`Sent/BufferConsumed` 不等于远端收到，更不等于 `Applied/Committed`。
- 保留应用 ACK、事务幂等与恢复账本；不能为了减少重发而直接删除。
- 过渡期保持原默认后端；Sockets 显式选择，失败不静默切 Legacy/UDP。通过发布门之前不删 Legacy、不自行切默认。
- 不覆盖零售 `steam_api64.dll`，不更改零售 AppID，不退出或顶掉主账号，不复制登录令牌、不绕过许可证。
- 历史记录中用户已否决为副号购买/家庭共享作为本轮路线，不重复擅自推进。
- 不因本文授权部署、启停游戏、登录账号、修改 NAS/VM/防火墙或重启宿主。此类操作需单独确认。
- 当前 VM 安装已由用户接手；未收到继续指示，不恢复安装、不重建 VM、不运行环境测试。

## 2. 接手基线

### 2.1 已有成果与实际边界

| 领域 | 最新文档结论 | 后续如何处理 |
| --- | --- | --- |
| R01～R09 | 事件 ABI、准入、连接 token、checked close、重连绑定、发送结果、UDP offset、收包校验和对钟已有修复及局部证据 | 保留并回归，不按第一轮旧提示词重新实施 |
| S2-01 | snapshot 与 pending-submit 分账、64 KiB wire 滑窗，已消除已复现的大快照自锁 | 保留阈值与滑窗，不重新用本地高水位堵排空 |
| S2-02 | 按目标准入、轮转发送、旧 handle/floor 清理及挂起超时已有组合证据 | 补完整游戏入口和剩余 teardown 组合 |
| S2-03 | 可靠本地丢失升级已改为当帧隔离、排队、安全汇合点摘表及单连接关闭 | 仍缺完整 Receive backlog 到恢复链 |
| S2-04 | 已观察到的归属 mismatch 会退休旧 managed 记录；send/accept 前复查 | 不代表 native context 兜底安全，也不代表 query+操作原子 |
| P2/P3/P4 | 大量离线工作已完成；129 行 opcode 策略已定版并接入发送边界 | 不写成“仍只有 68 行”或“正式策略尚未启用”；运行时门仍未过 |
| 原生 POC | ABI 4 桥在真 Steam/AppID 480 宿主已有 246 checks / 0 failed 记录 | 是原生能力、loopback/自连证据，不是产品 managed 双账号证据 |
| S3-01～S3-04 | 第三轮新增 4 项尚未修复：1 项 P1、3 项 P2 | 本轮优先修复，见第 4 节 |
| P5 | Legacy 尚未移除；真实游戏双账号、四端、公网弱网等未完成 | 保持独立发布门，不由离线 PASS 替代 |

最新文档中的技术标识：

| 项目 | 记录值 |
| --- | --- |
| 候选 | `r8-11f5db335cc0-p79-24d207`，inputs=430 |
| 协议 / recovery | 79 / 6 |
| native | ABI 4，buildId=2026092801，27 exports，29 DTO |
| 固定头文件标识 | `SteamworksSDK165:013/004` |
| Sockets / Utils | `SteamNetworkingSockets013` / `SteamNetworkingUtils004` |
| 传输 capability / virtualPort | `sns1` / 17；与旧 `p2p1` 严格隔离 |
| lane | State=0、Control=1、Event=2、Bulk=3；同 priority，权重 4/8/4/1 |
| 策略门 | rows=129、audited=129、planned=0、deltas=52；130 个声明值中排除外层信封 |

不能把这些版本写死为下一轮必须沿用的数值；若接口或 wire 契约确需改变，按项目规则统一升级并记录原因。

候选产物与安装产物在 S2 修复后并不相同：

```text
构建 DLL SHA256：
11F5DB335CC096B6E08CEA232BAF94F91CF23B46684A5D29F5D5477A3CFB6C53

当时安装 DLL SHA256：
4886AC719AB236D7E44DA8BDE52F8907771E05C35A5F60F75214F10321251E21

当时 native bridge SHA256：
326920DDDBABBFB42704E18EA3F0FE280603D884AA7B4AB5102D1881C3932608
```

S2 批次为 `BUILD-OK NOT-DEPLOYED`。不要为了让 hash 相同而擅自部署。

### 2.2 可以保留的历史测试记录

| 套件 / 证据 | 最近文档记录 | 不能扩大成 |
| --- | --- | --- |
| S2 组合 | 15/15；R201～R205 同组正确性断言修前 0/5、修后 5/5 | 完整 Unity 生成、安装、真实恢复通过 |
| Adapter | 60/60，第三轮仍通过 | 真 bridge 上的产品双账号生命周期通过 |
| Native loader | 10/10 | 真实账号连通或 SDR 路由通过 |
| 准入 / 绑定 / 检查点 / 发送边界 | 4/4、6/6、5/5、6/6 | 桩外的身份查询、游戏安装、网络时序通过 |
| R12 / R13 / opcode 门 | 最近候选通过 | 全部玩法与运行时压力通过 |
| 第三轮反例 | 9 次检查：3 个正常对照 PASS、6 个缺陷场景 contract FAIL，harnessMismatches=0 | 产品正确性 9/9；其 exit 0 只表示成功观察到预期缺陷 |

T01～T28 的“24/28 有离线证据”是旧追踪表的局部覆盖统计，不是 24 个完整验收项已经关闭。后续须重建“条款 → 当前用例 → 输入 → 结果 → 未覆盖边界”的映射，尤其注意：

- T09 的原 managed 持有消息 handle 场景在现设计中不适用；改为验证 native 内部逐条复制/释放及异常对账，不能硬造一套 managed Release。
- T21 的旧连接/旧楼层发送已由 S2 补强，但新 handle 上完整重开 transfer 与恢复安装仍需验证。
- T25 已有 native POC 同 lane 证据，仍缺产品 managed 多端及跨 lane 应用依赖验证。
- T26 的 Sockets 安装失败/卸载路径仍缺组合；原可用性套件把 Sockets 分支设为空桩，不能拿其 PASS 代替。
- T28/A63 只证明队尾保留的入站事件存活，不证明被丢掉的 Incoming/Connected/Terminal 都能恢复。

### 2.3 原文冲突的处理规则

1. 原实施方案定义最终目标；具体实现采用固定 SDK 契约和较新证据，不机械复制早期草案。
2. 旧提示词中的“从 R01 开始”以及第二轮提示词中的“S2 尚未修复”已经过时。当前起点是 S3。
3. 原方案旧版 `SendMessages` 所有权草案不能覆盖 SDK165 实现。当前路径用 `bDeleteFailedMessages=false` 和返回指针状态对账；修改前先核对固定头文件，避免失败消息泄漏或重复 Release。
4. 策略审计正文已纠正 `MsgRoomState(0x74)` 每 0.35s 重发，但表格仍残留“未见周期重发”。采用更正结论，V04 中核对现源码并修正文档矛盾，不据旧表降级策略。
5. 较早进度中“只剩 P5”已被 S2/S3 覆盖；不能继续沿用。
6. P4 的接收信用目前是一 peer 一份未安装快照，不是 wire 上逐 chunk 字节信用。后者是否必需由边界验证决定，不能既未实现又宣称已满足原方案全部信用要求。
7. VM 可行性方案里的“未创建 VM”已被后来的部署交接取代；部署交接里的“Windows 未安装”仍只是当时状态，不是本次现场核查。

## 3. 任务顺序总表

以下任务尚未因本次整理而执行。S3 的 P1/P2 是缺陷严重度，不是原实施方案 P0～P5 阶段。

| 顺序 / 编号 | 工作 | 接手状态 | 依赖 / 完成门 |
| --- | --- | --- | --- |
| 0 / Q00 | 核对现行源码、候选、历史证据，建立修前基线 | 待做 | 所有修改之前 |
| 1 / S3-01 | 完整安装后才能发送 Applied | 未修，P1 | 有效光栅反例转正 |
| 2 / S3-02 | native context 清理维持 token 归属 | 未修，P2 | 完整原生清理路径测试 |
| 3 / S3-03 | 活跃快照确认哈希随生命周期保留 | 未修，P2 | 7/8 边界与持续多 peer 周转 |
| 4 / S3-04 | 所有未完成组装阶段有停滞恢复 | 未修，P2 | 零片、缺片、缺 End 与正常进展 |
| 5 / V01 | 完整接收积压 → 单连接恢复 → 新基线 | 待补证据 | S3 相关安装修复后串联 |
| 6 / V02 | Sockets 部分安装、退房、卸载、换楼组合 | 待补证据 | S3-02；覆盖无后续 tick |
| 7 / V03 | 关键事件溢出可达性与恢复策略 | 待验证，不先认定复现 | 遵守真实容量和泵顺序 |
| 8 / V04 | 不可丢 producer 结果消费及接收公平性 | 待审计/补证据 | 保留既有业务重试，按缺口小步修 |
| 9 / V05 | native 操作归属、ABI 与探针接口契约收口 | 待核对 | 不猜版本/vtable；必要时统一升级 |
| 10 / H01 | 产品 managed → 真 bridge 的双端 480 宿主 | 已实跑可靠四 lane，收尾因 L01 统计查询失败；见 7.9 | 先复用原型、修 L01，再补 tracker/governor、重连与循环 |
| 11 / E01 | 复用现有 VM，验收用户桌面执行通路 | QGA、PS7、桌面任务与主要烟测已实证；重启恢复等仍待验收 | 不重跑首次部署、不覆盖已登录环境 |
| 12 / E02 | 两个真实 SteamID 的 480 集成验证 | 两轮探索均整体失败；不能用单端 PASS 关闭 | 修 L01 并补收尾断言，再按完整 E02 清单复跑 |
| 13 / E03 | 311690 游戏、四端、公网及弱网矩阵 | 未验证 | 有效许可、图形、足够客户端 |
| 14 / F01 | Legacy 退出、正式默认与最终发布回归 | 未完成，门前不执行删除 | 正确性与运行时发布门通过 |

推荐分批：Q00；S3-01；S3-02；S3-03/S3-04；V01/V02；V03/V04/V05；H01；E01/E02；E03；F01。同文件的状态机改动避免并发写入，独立测试可隔离输出后并行运行。

## 4. 第一阶段：修复四项已确认缺陷

### Q00：建立本轮真实基线

- 阅读原进度顶部和最后的 S2 修复、S3 审查章节，再读[第三轮审查全文](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets第三轮审查_2026-09-28.md>)。
- 检查适用 AGENTS.md。项目有 `.codegraph/` 时先用 `codegraph explore` 查产品符号；索引漂移或缺失再读磁盘源码，不自行重建索引。
- 核对候选和源文件现状，不将旧 413 文件树或 430 项候选覆盖回当前目录；旧记录无 Git，接手时重新确认，不擅自初始化仓库。
- 修改前只备份本批实际要改的代码/测试及 hash；历史冻结树只读，新证据使用独立目录。
- 先跑基线回归；S3 runner 若因候选变化拒绝执行，建立新基准并记录差异，不能去掉校验让新源码冒充旧候选。
- 候选清单不覆盖全部测试子目录和 native 二进制：补记 `tests/steam-sockets/`、抽取源、runner、bridge、stamp、probe 的 hash。

完成产物：修前清单、当前构建/安装差异说明、S3 反例可复现性、现有套件结果和本批修改边界。

### S3-01：完整安装确认，严重度 P1

入口：[Goop 基线](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoopBaseline.cs>) 的 Begin/Chunk/End、`GoopWireCellToNative`、安装队列、Applied；配合 [tracker](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerBaselineTransfer.cs>) 与 [Goop 修复状态](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerGoop.cs>)。

已证问题：R301 用真实 wire/RLE 与产品方法构造 2 个非空格子，仅安装 1 个时仍发送整份哈希，主机退休 transfer，客户端清空 repair。wire 哈希正确不能证明 native 安装完整。

实施要求：

1. 明确区分 wire/aggregate 验证完成、定义解析完成、安装完成和已确认；全部必要格子成功安装前，不发完整 Applied。
2. 未知定义和安装失败必须留下有界待办或明确失败/重拉，不把 `continue` 跳过的格子从完成条件中抹掉。
3. 未完成时不提前写入已完成/verified 去重状态，不清掉刚触发的 repair；同 ID 重试必须有可达修复路径。
4. 定义晚到后可补齐；若选择整份重拉，保证幂等、有界且不会反复确认错误子集。
5. 成功条件基于本次快照实际覆盖，不以队列为空、累计安装计数或 SDK ACK 替代。

验收：正常 2/2 驻留后确认；未知一个/全部定义时不误确认；定义晚到和同 ID 重试最终完整；安装边界失败保留修复；重复 End/Applied 不重复应用；取消/换楼清理准确。保留 R301 的 manager 失效注入，但明确它不是已证明的 Unity 现场行为。

### S3-02：native context 清理归属，严重度 P2

入口：[native bridge](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/src/etgm_steamnet_bridge.cpp>) 的 `EgmTrackConnection`、`EgmNet_CloseConnectionChecked`、`EgmNet_CloseContext`；[adapter](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamSocketsTransport.cs>) 的 `FinishMismatchedRecord`/`Release`；[卸载入口](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/src/EtgMultiplayerSteamBridge.cs>)。

已证问题：native 只登记 raw handle；managed 退休失配记录后，CloseContext 仍可能按旧登记裸关新归属连接。证据是完整静态调用链，**尚无真实 SDK 误关闭实验**。

实施要求：

1. native 登记包含足以证明 context/连接代次的归属信息，所有创建、认领、关闭、失败清理路径保持一致。
2. context 兜底仍验证归属；失配只条件退休旧登记，不关闭新对象，不删除已更新记录。
3. 区分对象不存在、归属不匹配、查询失败和 Close 失败；查询失败不能回退为无条件 raw close。
4. 纳入 listener、poll group 和部分初始化资源的清理；不因防误关而永久泄漏真正 owned 对象。
5. 若只改内部记录可不强行升 ABI；若改变导出契约，则 C 头、managed 生成区、loader/layout、fake、probe、stamp、错版测试同批更新。

验收：owned 正常关闭；旧 token 失配后新对象存活；旧登记退休不删新登记；Gone、查询失败、Close 失败、重复 CloseContext、卸载重开均可解释且可对账。测试必须执行 native 清理逻辑，不能只观察 managed fake 的 `CloseConnectionCalls=0`。真实 SDK 验证单独标注。

### S3-03：活跃快照哈希生命周期，严重度 P2

入口：`RememberSentBaselineAggregate`、`HandleGoopBaselineApplied` 与 tracker 的开启/确认/过期/取消。

已证问题：全局 8 条历史淘汰仍活跃 A 的哈希；B 每 2.1s 完成一份，8 份后的 16.8s 内，A 仍在 30s 信用期但合法 Applied 被拒。

实施要求：活跃确认哈希与 snapshot/transfer 生命周期绑定；有限历史只约束退休记录。共享快照有多个 peer 时，不能一个 peer 完成就删除其他 peer 仍依赖的哈希；保留内存硬上限。不以把 8 改大解决问题。

验收：7/8 边界及 B 持续周转时 A 合法确认均通过；错误 hash、旧 handle、旧 floor、提前 Applied 仍拒绝；最后一个引用结束、超时、断连、换楼、卸载后哈希和快照同步回收。

### S3-04：未完成组装的停滞恢复，严重度 P2

入口：Begin/Chunk/End handler、基线看门狗、`TickGoopRepair`。

已证问题：在 `goopBaselineRequested=false` 的合法主动推送场景，零 Chunk、每块均缺部分分片、缺 End 三类状态在 TTL 前提前返回；块字典 entry 数并不等于组装完成。

实施要求：

1. 用明确状态区分等待分片、等待 End/aggregate、安装和已完成，或使用等价的无歧义字段，不以字典数量代替完整性。
2. 所有尚未完成验证的组装停滞都受 TTL 保护，重拉/失败可观察且有界；正常安装中的豁免与 S3-01 完成条件一致。
3. 有效新分片推进进度计时，重复/无效分片不能无限延长寿命；阈值沿用既有规则或给出变更依据。
4. 不把本地应用队列丢失误称为 Steam reliable 网络层必然丢包。

验收：R303 三类场景均恢复；“公告两块只到一整块”正对照保留；慢但持续有进展的大传输不误报；重复片、乱序、迟到 End、超时后同 ID 重试、换楼和取消均覆盖。

## 5. 第二阶段：补齐跨层验证

### V01：真实接收积压到恢复

执行产品 `PumpReceive + adapter + staging/deferred + NoteUntoleratedDrop + ProcessTransportRecovery`，不能只直接向丢失计数 helper 注入 32 次。

- 全合法、全非法、混合流、只剩一个 native 额度、SDK 空但 staging 非空分别验证 attempts、物理消费、handler 和时间预算。
- deferred 出队再授权；失效旧 peer 当帧不派发，退出闸阻断旧队列与新提交。
- 31/32 次阈值、广播 foreach 内触发、Receive backlog 触发都不破坏枚举；动作去重、条件摘表、单 peer Close。
- checked close 失败进入明确故障，不假报恢复成功；其他 peer/listener 保持工作。
- 通过真实恢复方法在新 handle 上握手、重开有效基线、完整安装、Applied 后恢复业务阶段。尚未覆盖的 Unity 边界单列。

完成门：修正后的有效 Goop 光栅与接收链串联通过；新旧身份、floor、pending、snapshot/ACK 全程对账。2/3ms 是检查阈值，不由 fake 时钟测试证明真实主线程绝不超时。

### V02：安装与全部清理出口

补 `InstallSteamSocketsBackend`、`UninstallSteamSocketsBackend`、退房、`ClearPeerState`、`OnDestroy`、重连替换的抽取式组合测试。

- bridge 缺失、stamp/架构/ABI 不匹配、Probe/OpenContext/InitRelay 失败、poll group/listener 半成功均有失败与资源记录。
- Send、Suspended、Complete/等待 Applied 三类 transfer 分别换楼、断连、退房。
- 不再 tick 时也回收 owned 队列和信用；迟到回调/ACK 不删除同槽新连接。
- 重复卸载、清理中某一步异常，仍处理其他 owned 资源；不 Shutdown 游戏 runtime。
- Sockets 分支必须是产品实现，不能借用固定 Legacy 的可用性桩证明。

### V03：关键事件溢出

本项是待验证风险，不先写成已复现缺陷。

- 分别验证 native 和 managed 队列溢出，覆盖被丢的是 Incoming、Connected、Terminal。
- 场景满足 native 128 条连接登记上限、真实事件产生与 Pump/消费顺序；不能用 fake 同时塞入 257 个活连接充当可达性证明。
- 查明一次性 reported 标志、轮转 reconciliation、上层事件消费能否恢复通知。
- 若无法恢复，选择有界重新报告/当前对象对账或可解释失败；不会永远卡 Connecting，也不会误触发新代次。
- 输出到达条件、丢失计数、恢复上界和行为结果；不可达则写清证明范围，不简单关闭全部风险。

### V04：可靠生产者与公平调度

以实际发送调用链审计全部不可丢 Control/Event/Bulk producer，不只检查 `TrySendTo` 返回类型。

- 每类记录 WouldBlock/NotConnected/Failed 谁处理、pending 由谁持有、何时出队、业务重试/恢复依据是什么。
- 优先核对策略表中重试写为 unknown 的一次性事件，以及 0x63 FinalStatsReady、0x31 ProjectileRemove、0x5A PickupRetract、0x77/0x78/0x7A、0x9D 等入口；这些是检查线索，不是本次新判定的缺陷。
- 已有重试能覆盖时保留并验证，不能给所有可靠消息再堆一层重传；不可恢复丢失则保留待发或显式失败/重同步。
- 核对按实体、楼层、代次的 State 替代语义，以及跨 lane 的定义/对象/基线依赖。
- 持续超额 peer 不应耗尽健康 peer 的接收预算；核对现有 governor 实际调度而非仅相位记账。成员授权热路径开销先量化，再决定有界缓存/限流。
- 维护 129 行策略与门的双向覆盖，核实并修正 0x74 文档矛盾；新增 opcode 同步补策略与测试。

完成门：生产者处置矩阵、关键失败注入、三 peer 慢端公平性记录；没有“返回结果已新增，所以全部可靠”的推断。

### V05：最终 native 与协议契约核对

1. 区分 S3-02 的兜底裸关与 query 后 send/accept 前的竞态，两者分别验收。
2. 复核原方案不透明 64 位 token 的最终要求。当前 ABI 4 仍有 raw-handle DTO；列清所有操作，完成必要的 native token 校验/封装，不以 managed 前置查询冒称最终目标已满足。
3. 明确串行所有者、并发修改来源及原子保障；仅把 GetInfo 与操作相邻放在 C++ 中不自动获得原子性。
4. 复核 P0.4 探针以同一 flat wrapper 遍历 SteamUtils 版本并“碰到预期 AppID 即通过”的做法，改为与固定 runtime/接口版本匹配的受支持访问路径。此项来自第一轮建议，未见后续关闭证据。
5. 核对 SDK165 SendMessages 失败消息所有权、接收 native 内部 Release、错误码映射和 DTO 生成一致性。
6. 验证整快照信用对接收/安装队列的有界性。确需逐 chunk credit 或修改 HELLO/包体时，单独设计并同步 wire/recovery/capability；本轮不为修 S3 自动扩大协议。
7. 合法单槽事件泵已修，批量事件泵只是后续吞吐选择，不把改回 32 槽当必要正确性工作。

完成门：最终契约差异清单无未解释项；ABI 改动两端同版、旧版明确拒绝；未完成事项不能被从发布条件中悄悄删除。

## 6. 第三阶段：真实环境与运行时门

### H01：复用原型，完善受控双端 managed 宿主

可在不触碰 Steam/VM 的前提下做源码、编译和离线测试。**现在已有 `native/steamnet_bridge/managed/SteamPairHost.cs`、`SteamPairSession.cs` 原型，不能再按“尚无双端入口”重新造一套。** 具体可用入口、验证边界和操作步骤见 7.3～7.8。

- 复用产品 `SteamSocketsTransport`、native loader/bridge、策略与适用的 tracker/governor，不另写一套相似客户端代替产品。
- 原型已支持 `--role host|join`、`--local-id`、`--remote-id`、`--virtual-port`、`--run-id`、`--timeout-seconds`、`--out`、`--network`；不传 `--live` 只做预检。先保留其参数验证和安全默认。
- 两端检查不同 SteamID、相同 AppID 480、协议/构建/ABI/bridge hash，失败、阻塞和超时明确分开。
- 提供分步骤 JSON、stdout/stderr、退出码、资源基线及收尾；所有等待有墙钟超时，仅清理本次启动的进程。
- 原型已有四 lane 可靠双向负载、每方向 384 KiB Bulk、16 条/每 lane 的应用确认窗口、背压重试及收尾资源账。**断连重连、旧 token/transfer 回执注入、循环清理和产品 tracker/governor 真机整合仍待完善**，不可据离线拒绝用例标记这些 live 场景通过。
- 独立宿主可拥有自己的 Steam 生命周期，禁止把其 Init/Shutdown/pump 移入游戏内 Mod。
- `prepare_testhost480.py` 仍只准备 SDK DLL/AppID 文件；新增 `build_managed_host.ps1` 才会编译 managed 宿主。C++ probe/自连与这条产品路径的证据继续分开。

若接入的是基线型合成负载，结果只能称应用级测试确认，不称为真实 EtG Goop 安装。

### E01：复用已安装 VM，继续补齐控制面验收

历史交接加本轮核查所得环境；运行状态会变化，不据本文直接下发修改命令：

| 项目 | 文档记录 |
| --- | --- |
| 位置 | fnOS NAS `192.168.5.4` |
| 虚拟机 | `etgm-steam-win11`，已创建并启动 |
| 配置 | 2 vCPU / 6 GiB RAM / 80 GiB qcow2；模拟 VGA，无 GPU 验证 |
| 网络 | QEMU user-mode NAT，不是桥接或 libvirt default NAT |
| 安装 | Windows 11 已安装；用户完成 QGA/vioserial 安装和 Steam B 登录，真实 Steam API 身份已核对 |
| 执行通路 | QGA 管理会话 0；PS7 7.6.5；EtgmTester 的 Steam/worker 位于桌面会话 2，本次烟测通过 |
| 控制台 | `http://127.0.0.1:6081/`；21:55 曾恢复本机进程，已核对 HTTP/SSH/VNC；正常脚本测试不依赖浏览器 |

**不要重跑 `prepare.py/provision.sh`、重建系统盘或再次触发应答盘安装。** 交接记录中的应答盘可能清空 VM Disk 0；后续先核对用户手工安装结果和设备现状。不要把旧 PID 当成现在的进程。

收到用户继续指示后，按[VM 部署交接](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets虚拟机部署交接_2026-09-28.md>)：

- 确认安装方式、实际 Windows 用户、网络、Steam B 身份和 VM 配置未被用户调整。
- 验收 QGA 管理通路与桌面 worker；Steam 测试须在同一已登录用户、同一非零桌面 Session，不以 Session 0 成功替代。
- 旧 `nasctl.py` 的 `guest_exec`、Bootstrap 与 Worker 仍包含 5.1 调用，不要执行。第 7.9 节的新 `guest_lab.py` 只使用已验证的 guest PS7；新桌面任务实际指向 `C:\EtgmAgent\tools\pwsh\pwsh.exe` 和 `DesktopWorker.ps1`，不使用旧 Worker。无需升级游戏 Mono。
- 用无副作用烟测验证文件投递/hash、原子任务交接、超时、重复任务、stdout/stderr、结果持久化及异常恢复。
- 保持防火墙、Defender、更新等安全设置；账号与 Steam Guard 由用户处理。
- 安装后按授权弹出介质、处理凭据残留；不公开 private、应答 XML/ISO、登录磁盘或快照。

### E02：双账号 AppID 480

前提：H01 可运行、E01 控制通路通过、用户已登录 B，并确认宿主 A 启动测试不会打断现有 Steam 使用。

1. A listener、B join，交换角色也测；日志记录不同 SteamID、同 AppID/构建/ABI、双方 run ID。
2. 当前 Connected 后才绑定/发送；身份准入、重复请求和新旧 token 隔离正确。
3. 四 lane 并行和大分片完整对账；同 lane 顺序与跨 lane 应用依赖分别判定。
4. B 断开/重连，A listener 保持；资源逐轮回到本轮初始基线。
5. 先正常网络，再经授权仅对测试进程/VM 注入故障；不切断 NAS 管理链或宿主网卡。
6. route 从 SDK 实际读数记录，未知写 unknown，不从 InitRelay 成功、NAT 配置或低 ping 推导 SDR。

完成门：产品 managed → 真 bridge → 两个真实 Steam 身份的可复跑证据。宿主和 NAS 在同一 LAN/共享公网出口，不等于跨公网；480 通过不等于 311690 游戏通过。

### E03：完整游戏、四端与弱网

游戏层前提：B 有有效 EtG 权益，VM 图形/输入可用，版本一致，并获部署和启停授权。模拟 VGA 不构成可玩性保证；许可/图形不满足则只阻塞本层，继续可独立完成的工作。

按[原方案第 14 章](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移实施方案_2026-09-27.md>)验收：

- AppID 311690 双端：邀请/目录/输入 LobbyID、大厅准入/席位、开局/换楼、有效 Goop/checkpoint 安装、掉线恢复、踢人/主动离开。
- 四个并发有效客户端：一主三客，大基线、弹幕、加入退出、一个慢端并行；不得用两端或同账号多实例替代。
- 弱网：RTT 100/200ms、约 30ms 抖动、1%/5% 丢包、乱序、短断网、256/512kbps 限速；记录配置与实际读数。
- 加载停顿：callback gap、Accept 延迟、业务超时、主线程开销分别测量。
- 每场景至少 20 次小样本建连，报告成功率与 p50/p95；真实四端连续至少 60 分钟，检查资源无持续增长。
- bulk 压力下 Control queue age p95 原建议目标 <100ms；不达标按网络、SDK、managed 队列归因，不伪写固定提升比例。
- 记录各 lane 队列、未确认字节、pending/快照内存、State 新鲜度、GC、主线程 p95/p99、应用确认延迟。
- 不得重复结算、未安装先 Playing、旧回调关闭新连接、旧楼层数据污染新楼层。

### F01：Legacy 退出与最终交付

只有正确性、ABI 和必要运行时门通过后执行删除/翻默认；此前保持显式测试开关，不静默 fallback。

- 限定产品路径清理旧 P2P 数据 API、回调、`SteamP2PTransport`、全局 `ReliableMode` 与旧探针依赖。
- 同步工厂、配置、diagnostics、打包和 R13/可用性守卫；旧房间仍能被明确识别为不兼容，不能误放行。
- 缺桥、错架构、错 ABI、错 stamp 在前置能力检测中明确失败。
- 删除后的正式包重新跑离线、native、UDP/Lobby 与真实四端回归，不仅复用删除前候选的证据。
- 产品运行证据明确 `backend=steam-sockets`。历史文档、反编译文件、专用对照测试含旧名字不等于产品仍调用旧 API。

零拷贝、池化、压缩、插值及更激进带宽调优可后置，不替代上述正确性和发布工作。

## 7. 测试入口与证据纪律

### 7.1 现有入口

以下为原文已经使用过的入口，不代表全部已在 PowerShell 7 下通过。本轮实际执行过的范围和 shell 版本单列于 7.3；执行前先读当前脚本参数，runner/候选来源变更后不照抄旧输出路径。

在 PowerShell 7 中执行，不使用 Windows PowerShell 5.1。本机已验证的版本为 7.6.5，可执行文件：

```text
C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe
```

Agent 应把 shell 工具的可执行文件显式设为上述路径并禁用 profile；启动子进程时同样使用已验证的 `pwsh.exe -NoProfile`，不以 `powershell.exe` 包一层。路径失效时重新定位 `pwsh.exe` 并核对版本，不回退 5.1。以下是既有测试入口，并非已经在 PowerShell 7 下重新通过的证据；接手时检查脚本内嵌的子 shell 调用，发现 5.1 依赖先报告并在本轮范围内适配，不能静默切换。

**已知兼容点：当前 `tests/test_steam_sockets.ps1` 会在 `PSEdition=Core` 时主动 throw。下列 Adapter/Native 命令须先完成 PS7 适配，或获得用户对 5.1 的明确许可后才可运行；不能直接宣称在 PS7 已通过。** 新增 `build_managed_host.ps1 -Test` 已在 PS7 7.6.5 实测，见 7.3。

先核对版本并设置工作目录：

```powershell
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required' }
$root = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
Set-Location -LiteralPath $root
```

第三轮旧反例入口：

```powershell
& "$root\build\next-round\sns-review3-20260928-200539\run_review3.ps1"
```

该 runner 验证旧候选/预期缺陷。代码改变后可能拒绝运行；不能直接拿 exit 0 给 S3 修复打勾。正式回归应把 R301/R302/R303 场景移植为“正确行为必须 PASS”，并为 S3-02 新增 native 清理用例。保留旧证据，新增测试编号先查重。

S2 回归：

```powershell
& "$root\tests\test_s2_integration.ps1"
```

Adapter 的已验证显式源集是 8 个文件，`SteamConnectFlow` 由 runner 自行加入：

```powershell
$adapterSources = @(
    "$root\src\EtgMultiplayerTransport.cs",
    "$root\src\EtgMultiplayerSteamSocketsNative.cs",
    "$root\src\EtgMultiplayerTransportPolicy.cs",
    "$root\src\EtgMultiplayerProtocol.cs",
    "$root\src\EtgMultiplayerReliableStream.cs",
    "$root\src\EtgMultiplayerSteamSocketsTransport.cs",
    "$root\src\EtgMultiplayerWorkScheduler.cs",
    "$root\src\EtgMultiplayerBaselineTransfer.cs"
)
& "$root\tests\test_steam_sockets.ps1" -Mode Adapter -CandidateSources $adapterSources
if ($LASTEXITCODE -ne 0) { throw 'Adapter failed or blocked' }
```

Native loader 使用上述前 6 个源：

```powershell
$nativeSources = $adapterSources[0..5]
$bridge = "$root\native\steamnet_bridge\build\x64\Release\etgm_steamnet_bridge.dll"
& "$root\tests\test_steam_sockets.ps1" -Mode Native -CandidateSources $nativeSources -BridgePath $bridge
if ($LASTEXITCODE -ne 0) { throw 'Native loader failed or blocked' }
```

N07 还需要同目录 `etgm_bridge_probe.exe` 作为负例输入；缺文件记 BLOCKED，不跳过后报告 10/10。Native loader 与会启动 Steam 的 C++ POC 是两个不同入口。

其余已有离线套件：

| 入口 | 目的 |
| --- | --- |
| `tests/test_steam_admission.ps1` | 真实准入方法 |
| `tests/test_steam_binding.ps1` | 真实绑定控制流；注意恢复内部的桩边界 |
| `tests/test_checkpoint_sender.ps1` | 真实检查点发送方法及游标 |
| `tests/test_send_boundary.ps1` | 真实发送边界；S2 后不再抽取已删除的本地排空阻塞 helper |
| `tests/test_opcode_reachability.ps1` | 可达性、策略覆盖与差异门 |
| `tests/test_steam_availability.ps1` / `test_steam_membership.ps1` / `test_steam_directory.ps1` | 可用性、成员与目录；不得忽略 Sockets 空桩限制 |
| `tests/test_foyer_lobby.ps1` / `test_exit_gate_contracts.ps1` | 门厅与退出停发 |

完整产品编译只使用：

```powershell
& "$root\build_and_run.ps1" -BuildOnly
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
& "$root\build\make_candidate.ps1" -Note 'SNS follow-up: actual completed task IDs'
```

使用生成器实际返回的新 JSON 路径，分别传给 `test_r12_contracts.ps1` / `test_r13_contracts.ps1` 的 `-CandidateManifest`。不要固定引用本文的旧候选；最后一次代码/测试修改和构建完成后再生成。`-DeployOnly` 也会构建/部署，不属于离线验证步骤；裸跑构建脚本会部署并启动游戏。

### 7.2 必须防止的假通过

- 正式新测试必须覆盖真实产品方法，而不是在测试里重写被测算法；抽取不到唯一方法则显式失败。
- S3 正确性断言在修前必须失败、修后通过；接口差异导致旧版不能编译时如实说明，不冒充行为负对照。
- `-Mode Candidate` 的旧 C01～C16 没有产品工厂时全 BLOCKED，不算覆盖；与检查点套件同名编号必须带套件前缀。
- 现有测试数量是基线，不限制新增；不删用例、放宽 fake 或改成“期待缺陷”来维持全绿。
- 每个并行运行使用时间戳加唯一后缀，不能共享 generated 源/输出；旧日志不覆盖。
- 含中文的 PowerShell 按现行编码处理；`test_r12_contracts.ps1` 是 BOM+LF 的有意例外，不全仓归一换行。
- 真实 SDK、DTO fake、抽取组合、Unity、双账号、四端分别标明；`productVerified=false` 不改成 true 来完成任务。

### 7.3 本轮摸索结果与可复用原型

目的：在没有第二份 EtG 游戏许可、没有 VM 图形验收的阶段，先打通 **AppID 480、两个真实账号、产品 managed adapter → 真 native bridge → Steam**。它不需要运行 EtG，不能代替 AppID 311690 的游戏验收。

已确认的复用关系：

```text
SteamPairHost.exe（独立程序拥有 Steam Init/RunCallbacks/Shutdown）
  -> SteamSocketsNative.TryLoad（产品 loader，绝对路径、stamp、hash、ABI/DTO）
  -> SteamSocketsTransport（原样编译产品源码）
  -> etgm_steamnet_bridge.dll
  -> 固定 SDK 1.65 steam_api64.dll
  -> 当前桌面登录的 Steam 账号
```

`SteamPairSession` 仅实现测试协议、负载与对账，不替代产品 adapter；当前没有调用游戏 `GoopWireCellToNative`、完整恢复方法或产品 tracker/governor。其 Applied 只表示测试接收器逐字节核对了合成负载。

| 入口 | 已有能力 | 未通过的边界 |
| --- | --- | --- |
| `native/steamnet_bridge/build_managed_host.ps1 -Test` | 新目录内快照产品源、C# 5/x64 编译、打包/hash、16 项离线测试 | 不初始化 Steam，不部署、不启动 VM |
| `package/SteamPairHost.exe` | 默认 `READY/live=false`；显式 `--live` 才初始化 Steam、listen/join；现有两轮真实运行证据 | 收发已完成但整体失败，详见 7.9；不代表 E02 通过 |
| `tools/prepare_pair_jobs.py`（位于 `native/steamnet_bridge`） | 生成本机命令 JSON、guest job、计划；默认预检 | **不上传、不投递、不执行**；任务投递器仍需完善 |
| `tools/verify_pair_results.py` | 校验选定包 hash、双方身份/run、负载与资源账；缺一端不通过 | 保存的报告需来自实际运行，不是密码学防伪 |
| `tests/steam-pair/test_verify_pair_results.py` | 合成报告/任务生成测试 | 不是 live 网络证据 |

原型细节与后续修改注意点：

- `--local-id` 和 `--remote-id` 都要求不同的个人 SteamID64。不要传账号登录名或密码，不复制主机 Steam 登录文件到 VM。
- 两端 `AppID=480`；比较 EXE hash、SDK hash、bridge hash/build/ABI、产品 wire revision、测试 schema、run ID、virtualPort 和相反角色。
- 默认测试 virtualPort 为 **27841**，不是游戏当前的 **17**。这是独立测试端口；两端相同即可，不能因此改变游戏端口。
- State/Control/Event 各 8 条小负载；Bulk 为 **384 × 1024 字节/方向**，加 6 字节测试头后每条 1030 字节，低于产品 1200 字节上限。
- lane 映射沿用产品：State=0、Control=1、Event=2、Bulk=3。基线全部使用 `ReliableNoNagle`，以严格对账。**未验证正式 State 的不可靠语义、完整 opcode 表或产品调度公平性。**
- Hello 得到对端应用确认后才开始跨 lane 负载，防止无序 lane 越过身份握手。每 lane 最多 16 条未 Applied 的负载，WouldBlock 不前进游标。
- host 仅接受配置的远端身份，并拒绝第二条活跃连接。Connected 前发送必须得到 NotConnected。
- 最终 Applied/Finish/FinishAck 与可靠队列排空分开记录；关闭 adapter 先检查资源，再 CloseContext 检查 sink/队列。**正常归零不证明 S3-02 的失配兜底安全**，该缺陷仍独立待修。
- 原型没有 `--reconnect`、`--cycles`、`--loss` 等参数，不要编造命令。后续先实现并离线验证这些场景，再安排 live 用例。

本轮实际验证：

| 项目 | 结果及证据边界 |
| --- | --- |
| managed 宿主离线用例 | 16/16，真产品 adapter + 既有 DTO fake；含完整双向负载、跨 lane 乱序、背压、缺回执、篡改、身份/重复连接拒绝 |
| Python 报告/任务生成测试 | 6/6；含 30 组字段突变、缺字段、错误 run、路径越界；数据是合成的 |
| 独立包真实 loader 预检 | READY，live=false，cleanupOk=true；27 exports、29 DTO、ABI 4 |
| 既有 Adapter / Native loader | 60/60、10/10；在用户新增 PS7 约束前按旧 runner 的 5.1 要求执行，**不是 PS7 通过记录** |
| 新打包脚本及 16 项用例 | 用户更新约束后，已在指定 PS7 7.6.5 下重新执行通过 |
| Steam A/B | 已运行两轮，整体失败；实际身份/AppID、双方负载和失败原因见 7.9 |
| 游戏、重连、四端、弱网 | NOT_RUN |

可复用的 **原型快照**：

```text
build\next-round\steam-pair-20260928-212241-219-78b6fe67\
  package\                 同一份完整目录复制到两端
  inputs\、inputs.csv        实际编译输入及 hash
  compile.log、tests.log     构建与离线结果
  preflight\result.json      READY/live=false
  example-jobs\              合成 SteamID 的格式示例，禁止投递

build\next-round\steam-sockets-20260928-211958-154-fcea7a1f\  Adapter 60
build\next-round\steam-sockets-20260928-211958-199-6780c509\  Native loader 10
```

不要把该原型冻结为未来必须使用的最终版本。S3/native/协议修改后，要重建同版测试包、记录新 hash，并将一份新包复制到两端。两端分别编译可能产生不同 EXE hash，握手会按设计拒绝。

### 7.4 先验收控制通路，再碰真实 Steam

在用户确认安装完成且允许接入后，顺序如下：

| 步骤 | 怎么做 | 通过依据 / 失败处置 |
| --- | --- | --- |
| C0 设备与用户确认 | 只读查现有 domain、磁盘、网络、Windows 用户，确认是否沿用应答盘 | 与真实设备一致；不重跑部署、不假设用户名仍为 EtgmTester |
| C1 QGA | 用现有 SSH/known_hosts 校验连接；QGA guest-info 核对支持命令，guest-ping；读系统版本 | 成功结果和错误码；QGA 未装仅阻塞控制通路，不虚构成功 |
| C2 安全与执行环境 | 核对 vioserial/QGA 服务、TPM/安全启动、防火墙/Defender/更新；确认 guest PS7 路径 | 不关闭安全功能来“修好网络”；PS7 缺失先提出安装/兼容安排 |
| C3 桌面 worker | 核对任务账号、权限、heartbeat 的 user/sessionId，以及 Steam 所在 Session | 同一用户、同一非零 Session；仅 SYSTEM 管理通路成功不算 |
| C4 无 Steam 烟测 | 投递同包 `SteamPairHost.exe --help`；另用专用小程序测非零退出/超时 | hash、stdout/stderr、退出码和结果归档真实一致；`--help` 不算连通 |
| C5 worker 负对照 | 错 hash、半写入任务、重复 ID、超时子进程、worker 重启 | 新 DesktopWorker 已验错 hash、重复 ID、超时及指定子进程退出；半写入故障注入、崩溃与重启恢复未验 |
| C6 包投递 | 复制完整 package 到 `C:\EtgmAgent\tools\steam-pair-<build>`，两端逐文件 SHA256 | 不复制账号/凭据；不覆盖 EtG 文件；两端相同 hash 后才预检 |

实际通路：

```text
当前电脑 agent
  -> SSH/SFTP 到 fnOS NAS
  -> virsh / QEMU Guest Agent（管理、读写文件）
  -> 已登录用户桌面 worker（执行测试）
  -> SteamPairHost.exe
  -> results + stdout/stderr
  -> QGA 读取 / agent 本地归档 / 双方报告核对
```

QEMU user-mode NAT 不要求从本机直接连 guest SSH/RDP；控制面通过 NAS/QGA，Steam 数据面由 guest 出网。不要为省事新增公网 VNC、改 NAS 全局 iptables 或断宿主网卡。

现有 SSH/DPAPI 脚手架在 `G:\workspace_2\虚拟机测试环境\etgm-steam-lab\`。密码继续只在内存使用，不能打印或放入命令参数。**旧 `nasctl.py guest_exec`/Worker 的局限仍存在，但本轮没有执行它们：现改用第 7.9 节的 guest_lab.py、DesktopWorker.ps1。** 新 worker 以 `EXITED_OK/EXITED_ERROR/TIMEOUT/ERROR` 表示命令结果，不再把 exit 0 命名为网络 PASS。

原子投递要求：以唯一 run/role ID 上传临时后缀文件，写完、关闭并校验后，在同一文件系统内重命名成 `jobs\<id>.json`；不能直接以最终 `*.json` 名上传让 worker 抢读。结果也先临时写，再原子发布。QGA 中执行管理命令必须使用经过核对的 PS7，不能用 Session 0 直接代替桌面 Steam 测试。

### 7.5 一次可复跑的双端基线流程

以下是后续操作步骤，**不是授权立即执行 live 测试**。先完成 S3/相关修复、E01 控制通路，取得实际 SteamID 和用户启动授权。

**第一步：本地重建并预检。** 在已验证的 PS7、项目根目录运行：

```powershell
& "$root\native\steamnet_bridge\build_managed_host.ps1" -Test
if ($LASTEXITCODE -ne 0) { throw 'Build or offline tests failed' }
py -3.13 "$root\tests\steam-pair\test_verify_pair_results.py" -v
if ($LASTEXITCODE -ne 0) { throw 'Report/job tests failed' }
```

采用脚本打印的 `STEAM_PAIR_PACKAGE` 路径作为 `$package`。不固定拿旧包测新源码。复制 **相同 package 目录** 到 VM 后，用固定 SDK 的受支持用户接口读取/核对实际账号 SteamID；不要从登录名猜 ID。本原型 live 启动也会核对 runtime 实际 SteamID/AppID，不一致立即失败。

**第二步：生成预检任务。** 设置 `$hostSteamId/$guestSteamId` 为实际数字字符串，`$runId` 为本轮唯一 ID，`$jobDir` 为新的本地目录，`$guestPackage` 为客体包路径：

```powershell
py -3.13 "$root\native\steamnet_bridge\tools\prepare_pair_jobs.py" `
  --package $package --host-id $hostSteamId --guest-id $guestSteamId `
  --run-id $runId --guest-directory $guestPackage --out-dir $jobDir
if ($LASTEXITCODE -ne 0) { throw 'Job preparation failed' }
```

生成 `host-command.json`、`guest-job.json`、`plan.json`。默认不带 `--live`，生成器永远不投递/启动。用 C4/C5 已验收的通路运行这两份预检任务，期望两端 `result.json` 都是 `READY, live=false`。预检 ID 是“预期配置”，不是对实际 Steam 登录成功的证明。

**第三步：准备 live 双端并启动。** 换新的任务准备目录，再用上述生成器加 `--live`，复核 `plan.json` 的两端结果路径。生成器给宿主程序默认 180 秒的联机/排空限制，外层 timeout 比它多 30 秒。确认 A 不在运行会被打断的 Steam 游戏后：

1. 先启动本机 host，保存本次进程对象、stdout/stderr；日志出现 `started` 才启动 join。该日志仅表示 listener 已创建，不表示路由或应用握手完成。
2. 再原子投递 guest job，由 Steam B 同一桌面 Session 的 worker 执行 join。
3. 两端都设外层 watchdog，监控本次进程和 deadline；Native Init/调用卡死不受进程内计时器保护。外层超时只终止本次进程树，不杀 Steam、游戏或 NAS SSH。
4. 保存双方退出码、worker 状态、`events.jsonl`、`result.json`；原型 `plan.json` 给出实际结果位置。缺文件、崩溃、断电都不能复用上一轮 PASS。

本机启动示意（只在获得 live 授权后执行；此处不等待，以便随后投递 B）：

```powershell
$hostJob = Get-Content -LiteralPath (Join-Path $jobDir 'host-command.json') -Raw | ConvertFrom-Json
if ((Get-FileHash -LiteralPath $hostJob.executable -Algorithm SHA256).Hash -ne $hostJob.sha256) {
    throw 'Host executable changed'
}
$hostProcess = Start-Process -FilePath $hostJob.executable -ArgumentList $hostJob.arguments `
  -WorkingDirectory $hostJob.workingDirectory -WindowStyle Hidden -PassThru `
  -RedirectStandardOutput (Join-Path $jobDir 'host.stdout.txt') `
  -RedirectStandardError (Join-Path $jobDir 'host.stderr.txt')
# 然后投递 B，并由已验证的 watchdog 监控此 $hostProcess 和 VM job。
```

**第四步：收集并联合判定。** 把 B 的实际结果收回新的本地目录，不读错 guest 的预检报告。使用这一轮 package 和同一 run ID：

```powershell
py -3.13 "$root\native\steamnet_bridge\tools\verify_pair_results.py" `
  --host $hostResult --join $collectedGuestResult --package $package `
  --run-id $runId --out $newPairVerdict
if ($LASTEXITCODE -ne 0) { throw 'Pair baseline did not pass' }
```

核对器要求两端 `PASS/live=true/cleanupOk=true`、不同 SteamID且互相指向、实际 AppID=480、同版 hash/ABI/协议、sent/received/remoteApplied 均为 `[8,8,8,384]`、窗口不超 16、native 所有权与资源账正确、context sink/队列归零。`READY`、TIMEOUT、单端结果、错误 run、SDK 只接收但无 Applied 都不通过。

**第五步：互换 host/join。** 另起 run，交换两个 SteamID 的角色、相应 network 标签与启动机器，重复完整收集。当前任务生成器默认“本机 host / VM join”，反向任务需要显式生成对应参数，不能只改日志角色。网络标签须仍如实表明 VM 为 user-mode NAT。

### 7.6 后续 agent 应完善的 live 场景与断言

先为以下场景建立可机器驱动入口和离线负对照，再执行真实双端。新增 CLI、包格式或协议字段时同步生成器、核对器、测试和清单，不手工篡改报告为通过。

| 场景 | 注入/执行方法 | 必须观察并断言 |
| --- | --- | --- |
| 身份/版本拒绝 | 独立测试副本中改变预期 ID、run、ABI/hash/协议；不动零售目录 | 本地校验或远端握手明确拒绝；没有业务负载或伪 PASS |
| 四 lane 基线 | 两方向同时小流量 + 384 KiB Bulk，再扩大负载 | 按 lane 核对内容、消息号、SDK 返回与应用确认；跨 lane 依赖不能靠顺序碰巧成立 |
| 正式不可靠语义 | 新增 State/heartbeat 的 UnreliableNoDelay 场景 | 按真实允许丢弃/最新替换规则验收，不能要求逐包必达，也不能放宽可靠 Event/Bulk |
| SDK 背压 | 有界延缓接收/加大负载，记录实际 SDK WouldBlock | 游标不越过未接受项；应用窗口/队列不超限；恢复后对账完整，不能只依赖 fake 制造压力 |
| 单端断开 | join 明确关闭自己连接或退出本次 EXE，host 留存 | host listener 不关；旧 peer/token 退休；其他 peer 无副作用 |
| 重连 | 保持 SteamID，重新 BeginConnect/握手，重开有效 transfer | 新 PeerHandle/ConnectionToken；旧事件/Applied 不驱动新连接。**raw native handle 允许复用，不能要求数值必变** |
| 重复连接 | 已有活连接时，同一允许身份再发第二次连接 | 拒绝新重复者且正常连接存活；拒绝原因、native 关闭与资源账可见 |
| 旧回执/旧楼层 | 记录旧 token/floor/transfer，切换后注入旧回执 | 新 transfer 不被退休；新楼层不被污染；错误 hash 不获确认 |
| 循环清理 | 多次 listen/join/leave/reopen，记录每轮基线 | connection/listener/pollgroup/buffer/sink 与 managed pending/snapshot 无逐轮累积；无 context 兜底误关 |
| 完整应用恢复 | 接入产品 tracker/governor、有效 Goop wire 光栅和真实安装/恢复入口 | S3 修复后的所有必要格子真正安装才 Applied；不是测试专用字节确认 |
| 弱网 | 经授权只影响测试进程或 VM 的数据通路，记录工具版本/参数/作用域/撤销方式 | 延迟、抖动、丢包、带宽与恢复分别记录；NAS SSH/管理隧道不受影响 |
| 公网/SDR | 增加不同公网出口的真实机器或账号环境，读取 SDK route 原始信息 | 不能从 NAT、InitRelay 成功或 ping 小推断 relay；当前原型 route 固定记 unknown，需补真实观测 |

VM pause/snapshot restore 可作单独故障实验，但它也暂停时钟/调度，不能混称普通丢包或正常基线。此处没有提供未经核验的 NAS nft/iptables/netem 命令，后续先确定真实网络作用范围再设计注入，禁止盲目照抄全网断流。

### 7.7 结果分级与故障定位

宿主退出码和状态：

| 退出码 | 含义 | 判定 |
| --- | --- | --- |
| 0 + READY/live=false | 包/loader 预检成功 | 只关闭预检步骤，非 E02 |
| 0 + PASS/live=true | 本端所选可靠基线成功 | 还需另一端报告及联合核对 |
| 1 | 装载、握手、断言或清理失败 | FAIL，保留原始 detail/日志 |
| 2 | Steam 初始化/桌面 Session 等环境未满足 | BLOCKED，不作成功样本 |
| 3 | 参数/已有输出目录等调用错误 | 修调用或换新 run，不能覆盖旧证据 |
| 4 | 联机或退出排空超时 | TIMEOUT，查双方阶段和回调进展 |
| 无可靠退出/无结果 | native 卡死、崩溃、worker 中断等 | 外层 ERROR/TIMEOUT，绝不沿用上次 PASS |

联合核对器退出 `0` 只代表保存的双方证据满足本版可靠 adapter 基线；`1` 为包/报告/对账失败，`3` 为不能创建新判定文件。其他游戏/四端门仍是 NOT_RUN。后续扩大场景时须扩大核对器断言，不能沿用 `[8,8,8,384]` 的简单成功条件给完整迁移打勾。

定位顺序：

1. QGA/worker 不通：查驱动、服务、实际用户、权限、Session、PS7，不改 Steam 网络实现。
2. loader 失败：查包是否完整、PE x64、stamp/hash/ABI/DTO；不退回旧 P2P，不换零售 DLL。
3. Steam Init/身份失败：查桌面登录、实际 SteamID/AppID、固定 DLL 和工作目录；账号验证交给用户。
4. 没有 Incoming：查 host 是否启动、virtualPort/remote SteamID/同 AppID、两端回调泵和 SDK 原因。
5. Incoming 后无 Connected：查准入、Accept 返回、回调/当前对象查询、身份和 token；保留 EndReason/EndDebug。
6. Connected 后停滞：查 Hello/HelloAck、四 lane、WouldBlock、Applied 和窗口；不要把 SDK queued 当远端 Applied。
7. 最后清理失败：查 context 关闭前的资源快照，防止兜底把泄漏掩盖；失配安全另跑 S3-02。

每次归档：run/角色、源/候选/EXE/bridge/stamp/runtime hash、ABI/wire、实际 SteamID/AppID、Session、网络标签/route 原始读数、命令参数、时间与 deadline、双端 stdout/stderr、events/result、worker/watchdog结果、联合判定、已撤销的故障注入。**不归档密码、Steam 登录令牌、带秘密的应答盘或 VM 登录磁盘。**

### 7.8 给下一 agent 的实施界线

- 本轮工作是测试方法探索与交接，不是 S3 修复；本轮新文件保留作为可审查原型，不部署到游戏。
- 下一 agent 先 Q00 和 S3；H01/E02 另有第 7.9 节 L01 实证缺陷。环境已经具备指令式探索条件，不能再按“Windows/Steam 未装”停滞。
- Steam 登录由用户处理，本轮已完成。后续真实启动前仍核对当前两端身份、同一用户桌面和正在运行的 Steam 应用，不擅自退出用户游戏。
- 继续以本文为后续任务入口、原迁移进度为实施台账；不要只更新旁支说明文档让本文继续声称宿主不存在。
- 原型构建、报告格式及更早过程说明可参阅[双账号 managed 测试准备](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets双账号managed测试准备_2026-09-28.md>)；后续任务顺序与完成门以本文为准。

### 7.9 安装完成后的实际测试方法与失败证据

本节来自真实执行，不是预想步骤。所有新 PowerShell 命令均使用 PS7 7.6.5、`-NoProfile`；新 QGA 包装器禁止模块自动加载，显式加载 PS7 模块，计划任务/防火墙状态使用 COM 查询，没有隐式启动 Windows PowerShell 兼容会话。

#### 7.9.1 已确认的环境和工具

- QGA `110.2.3`：`guest-ping/info/exec/file-*` 已实跑；服务 Running/Automatic。QGA 命令为 SYSTEM、Session 0，不能直接在此运行真实 Steam 测试。
- Windows 用户 `ETGM-STEAM-B\EtgmTester`；本次 Steam 和 `EtgmSteamInteractiveWorker` 均在 Session 2。Session 会在注销/重启后变化，不能硬编码 2。
- guest PS7：`C:\EtgmAgent\tools\pwsh\pwsh.exe`。来源是本机已验证微软签名的运行时目录，不是从陌生镜像下载；ZIP 经 SSH 上传，通过临时 NAS loopback 单文件 HTTP 服务传给 guest `curl.exe`，用 `certutil.exe` 校验 SHA256 后 `tar.exe` 解包，再用 PS7 部署。临时服务只处理一次请求，不改 NAS 防火墙或增加公网监听。
- Windows 防火墙三类配置均开启，Defender、防火墙、Windows Update 服务在检查时均 Running；本轮没有验收 TPM/安全启动，也没有禁用安全功能。
- 真实 Steam API 确认：本机 A `76561198983401411`，VM B `76561198634611182`；AppID 都为 480，Session 分别为 1/2。账户密码和令牌不写入任何脚本、文档或报告。
- VM 仍为 2 vCPU/6 GiB、模拟 VGA、QEMU user-mode NAT。已能执行本轮非渲染负载；没有游戏帧率或综合性能基准。此处主机超时有 L01 的直接证据，不能据此认定 VM 性能不足。

以下工具均位于 `native\steamnet_bridge\tools\`：

| 工具 | 本轮实测用途 / 注意事项 |
| --- | --- |
| `deploy_guest_runtime.py` | 首次部署 PS7；目标已存在会拒绝，不要在当前 VM 盲目重跑 |
| `guest_lab.py ps --script <本机PS1>` | 通过 QGA 用 guest PS7 执行脚本，返回 PID/退出码/stdout/stderr；管理 Session 0 |
| `guest_lab.py put/get` | 上传到唯一临时后缀后以“不覆盖”移动发布；下载结果到新本地文件；只用于明确的测试文件 |
| `guest_lab.py stage --package ... --directory ...` | 校验本机包后投递到新的 guest tools 子目录；不覆盖已存在目录 |
| `InspectDesktop.ps1` | 只读核对 Steam 用户/Session、注册表预期身份、运行中 AppID、worker 心跳及安全服务；注册表身份不代替真实 API 身份 |
| `InstallDesktopWorker.ps1` | 初次按实际 Steam 用户注册交互令牌任务，并授予该用户 `C:\EtgmAgent` 修改权限；已有任务时拒绝替换 |
| `DesktopWorker.ps1` / `WorkerSmoke.ps1` | 桌面消费任务；只允许测试目录内程序/工作目录，核对 EXE hash，原子结果、重复 ID 隔离、超时 Kill(entireProcessTree) |
| `exercise_guest_worker.py` | 初装和烟测；当前 VM 复测必须带 `--reuse-worker`，先比对已部署脚本字节；用新 run/out/package 目录 |
| `run_guest_pair.py` | 真正的双端启动/投递/回收入口；默认预检，只有显式 `--live` 才调用 Steam；检查两端运行中 AppID、身份/Session、逐文件 hash |

不要把 `prepare_pair_jobs.py` 与 `run_guest_pair.py` 混淆：前者永远只生成任务；后者会实际执行。本次部署没有使用旧 `nasctl.guest_exec`，也没有执行应答盘 Bootstrap。

#### 7.9.2 已保存的证据

下列路径相对项目根 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`：

| 证据目录 | 实际结论 |
| --- | --- |
| `build\next-round\guest-runtime-20260928-2222\deployment.json` | PS7 DEPLOYED；run ID 中的时间只是标签，以记录时间为准 |
| `build\next-round\guest-worker-20260928-2213\` | 四类任务返回预期，但汇总器收尾 PowerShell catch 语法错误；保留旧记录，不能视为整轮通过 |
| `build\next-round\guest-worker-20260928-2216\worker-exercise.json` | PASS：成功 exit 0、失败 exit 7、错误 hash 拒绝启动、超时、记录到的子进程退出、重复 ID 被隔离且原结果字节不变 |
| `build\next-round\pair-preflight-20260928-2219\pair-run.json` | 两端 READY/live=false，实际桌面 worker 能加载同包 bridge |
| `build\next-round\pair-live-20260928-2220\pair-run.json` | 首轮 live 整体 FAILED；主机 TIMEOUT/exit 4、VM PASS/exit 0；双方发送/接收/remoteApplied 均 `[8,8,8,384]`，cleanupOk 均 true |
| `build\next-round\pair-diag-live-20260928-2235\` | 第二轮加入只读统计对照，继续整体 FAILED；不得把四 lane 完成或单端 PASS 当作 E02 通过 |

第一轮包：`build\next-round\steam-pair-20260928-221001-834-bdf206a6\package`，guest 为 `C:\EtgmAgent\tools\worker-20260928-2216-pair`。

诊断包：`build\next-round\steam-pair-20260928-223254-646-e49da490\package`，guest 为 `C:\EtgmAgent\tools\pair-diag-20260928-2232`。构建输入和逐文件 hash 保存在对应 `inputs.csv`、`inputs\`、`package\package.json`。两次构建均通过 16 项 offline；Python 原有报告/任务与 inspector mock 合计 10 项通过，**不表示所有新部署工具已有完整离线测试覆盖**。

每轮 `plan.json` 给出两端原始 `result.json` 位置；本机原始 events 在 package 同级的 `<run>-host-live`，VM events/result 已下载为 `join-events.jsonl`、`join-result.json`，另有 `guest-worker-result.json`、双方 stdout/stderr。`pair-run.json` 含双方报告和环境核对。保留完整报告，不只摘录 PASS 字样。

诊断轮另保存 `joint-verification.json`：独立联合核对器按预期返回 FAIL/exit 1，拒绝主机 TIMEOUT + VM PASS 的组合。`post-run-guest.json` 记录 22:45 收尾状态：jobs/running 均空，没有残留 SteamPairHost，Steam 与 worker 心跳仍在 Session 2；本机也无残留 SteamPairHost。没有停止 Steam、worker 或重启 Windows。

#### 7.9.3 在现有环境复跑

从指定 PS7 启动，先确认当前用户确实允许本轮独立 480 测试，且没有正在玩的 Steam 应用。以下命令会执行任务，但不会启动 EtG、切账号或改零售文件：

```powershell
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
Set-Location -LiteralPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
$lab = 'G:\workspace_2\虚拟机测试环境\etgm-steam-lab'
$tools = 'native/steamnet_bridge/tools'
$package = 'build/next-round/steam-pair-20260928-223254-646-e49da490/package'
$guest = 'C:\EtgmAgent\tools\pair-diag-20260928-2232'
$id = 'pair-' + (Get-Date -Format 'yyyyMMdd-HHmmss')

py -3.13 "$tools/guest_lab.py" --lab-directory $lab ps --script "$tools/InspectDesktop.ps1"
# 先查看输出；Steam 用户、任务、心跳、Session 不匹配则停止。
py -3.13 "$tools/run_guest_pair.py" --lab-directory $lab --package $package --guest-directory $guest --run-id "$id-preflight" --out-dir "build/next-round/$id-preflight"
if ($LASTEXITCODE -ne 0) { throw 'Preflight failed' }

# 原诊断包预计复现 L01；失败记录必须保留，不应延长超时冒充修复。
py -3.13 "$tools/run_guest_pair.py" --lab-directory $lab --package $package --guest-directory $guest --run-id "$id-live" --out-dir "build/next-round/$id-live" --live --timeout 45
$r = Get-Content -LiteralPath "build/next-round/$id-live/pair-run.json" -Raw | ConvertFrom-Json
$r.endpoints.host | Select-Object status,exitCode,detail,sent,received,remoteApplied,cleanupOk
$r.endpoints.host.queueQueryEvidence.probes | Format-Table requested,bridgeCode,nativeResult,realtimeOk,lanesReported,pendingReliable,sentUnackedReliable
```

所有 run ID、输出目录和任务 ID 必须唯一。新源码修复后执行 `build_managed_host.ps1 -Test`，使用其返回的新 package 路径；用 `guest_lab.py stage` 投递到新目录，再将两端路径一起换掉。不要各端独立编译，不要覆盖冻结证据。

联合判定仍使用 `verify_pair_results.py --host <plan.hostResult> --join <本机join-result.json> --package <同包> --run-id <同run> --out <新文件>`。当前冻结失败样本应被拒绝；成功门需要两端 live PASS、身份匹配、负载完整、资源干净，且已修正下面的收尾盲点。

#### 7.9.4 L01：真实 lane 统计请求与收尾盲点，待下一 agent 修复

**已实证的产品缺陷：** `SteamSocketsTransport` 为 `EgmNetConnectionStats.lanes` 分配了 ABI 要求的 8 槽数组，同时把 `lanesRequested` 设为 8；当前连接只配置 4 条 lane。SDK 返回 `k_EResultInvalidParam=8`。native bridge 外层返回 `EGMT_OK=0`，但 DTO 为 `realtimeOk=0/nativeResult=8`，所以只看 BridgeErrors 或桥接函数退出码会遗漏失败。

第二轮主机在约 9.21 秒已完成全部合成负载；当时 `PeerStatsPolls=4/PeerStatsFailures=4`。同一真实连接的只读对照：

| 请求 lane 数 | bridgeCode | nativeResult | realtimeOk | lanesReported |
| --- | --- | --- | --- | --- |
| 0 | 0 | 0 | 1 | 0 |
| 4 | 0 | 0 | 1 | 4 |
| 8 | 0 | 8 | 0 | 0 |

随后的 `finish-drain` 连续显示 connected=true、statsValid=false，主机最终超时。0/4 的即时样本仍有少量未确认尾包，不能把该单次对照当成“队列已经排空”的证明。

诊断宿主只通过反射读取产品 `statsScratch` 的连接号，再用同一 bridge 做 0/4/8 的只读查询；**未改变产品请求、发送策略或 PASS 判定**。这是测试专用观测点，不应搬进游戏产品。`queueQueryEvidence` 与 `finish-drain` 是机器可读证据。

下一 agent 应完成：

- 保持 DTO/ByValArray 的 **8 槽 ABI 容量**；把请求条数与实际配置 lane 数分开，不能简单把数组容量常量改成 4 破坏封送契约。
- 为 1/4 lane 配置、请求越界 InvalidParam、断开 NoConnection、有效/无效统计和旧读数保留建立回归；fake 必须模拟 SDK 对越界请求的拒绝，不能永远成功。
- 本轮还暴露宿主收尾盲点：VM 在主机失败关闭后，通过 `!IsPeerConnected` 分支得到单端 PASS。应区分“自身已获有效排空证据”和“仅对端断开”，补关闭时序断言；不能删除排空检查或将未知视作零。
- 修前冻结本节两轮证据，修后重建/同包投递，再跑两端真实统计、退出时序和联合核对；验证每端不依赖对端超时才结束。
- 该缺陷也影响产品拥塞统计的可用性，继续追查 governor/backpressure；不能只修测试宿主来隐藏产品查询失败。

本轮只探索并定位，没有修改 `src/` 或 native bridge，没有修复 S3-01～S3-04/L01，没有宣布迁移完成。交换 host/join、同进程重连/循环、worker/VM 重启恢复、半写入/崩溃恢复、完整游戏、四端、公网 NAT/SDR、弱网和性能门仍未验收。全部 route 保持 `unknown`。

## 8. 更新方式与完成定义

后续实施每批更新原进度顶部对应状态，并追加：

```text
任务编号：
修前事实 / 根因：
修改文件与关键方法：
修前备份、源码/runner/native/stamp/probe hash：
候选 ID、protocol/recovery、ABI/build ID：
实际命令与输入：
正确性反例转正 / 正常对照：
PASS / FAIL / BLOCKED / NOT_RUN：
日志、结构化结果、输入清单：
桩边界与尚未验证内容：
未部署/已获授权部署的真实状态：
下一项与外部依赖：
```

门槛分开报告：

| 门 | 完成定义 |
| --- | --- |
| A：离线正确性 | S3 四项修复有正确性证据；V 项必要契约/组合闭合；既有回归与 BuildOnly 通过 |
| B：真实 adapter | H01/E01/E02 通过，两真实身份、产品 managed 到真 bridge 的证据完整 |
| C：游戏与发布资格 | E03 游戏/四端/弱网及资源、性能、应用一致性通过 |
| D：最终迁移 | F01 正式路径退出 Legacy，删除后候选与运行时回归通过 |

只能完成 A 时写“离线修复完成，运行时门未过”，不能写“迁移完成”。VM/许可证阻塞不阻止安全的源码、离线验证与 H01 开发；高影响环境动作仍需确认。

## 9. 原始文档索引

下表保留初次整理时阅读版本的 SHA256 前 16 位，供识别文档漂移，不是产品输入清单，也不表示本轮补充后文件仍保持这些 hash。特别是部署交接已增加用户接管和原型进展更新。

| 文档 | 用途 | SHA256 前 16 |
| --- | --- | --- |
| [迁移实施方案](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移实施方案_2026-09-27.md>) | 最终架构、P0～P5、T01～T28、真实矩阵 | `223124F5FC46B930` |
| [迁移进度](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移进度_2026-09-27.md>) | 最新实施状态、命令、失败教训、证据边界 | `A62CA4E645F9E1A9` |
| [迁移审查建议](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移审查建议_2026-09-28.md>) | 第一轮 R01～R09 依据及未关闭观察项 | `964FBB800DC533A2` |
| [代码修改细则](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets代码修改细则_2026-09-28.md>) | 历史修法与 ABI/调用点约束，不机械覆盖 | `B612FF9AE1AE5B57` |
| [新会话接续提示词](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets新会话接续提示词_2026-09-28.md>) | 第一轮授权边界、工作纪律；起点已过时 | `7407AC76A49447D7` |
| [迁移策略审计](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md>) | opcode 语义、重试依据、0x74 更正 | `7ADD337AD78F4664` |
| [第二轮复审与修改细则](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets第二轮复审与修改细则_2026-09-28.md>) | S2 原始缺陷、组合验收、额外证据缺口 | `EFAAB75469276497` |
| [第二轮新会话接续提示词](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets第二轮新会话接续提示词_2026-09-28.md>) | runner 源集、实施纪律；S2 起点已过时 | `8FFC5405D589FC06` |
| [第三轮审查](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets第三轮审查_2026-09-28.md>) | 当前 S3 四项缺陷与反例主依据 | `EF92D4F7B5CA251A` |
| [虚拟机双账号测试方案](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets虚拟机双账号测试方案_2026-09-28.md>) | 480/311690、双账号/四端证据分层 | `2DA6833A94D52C15` |
| [虚拟机部署交接](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets虚拟机部署交接_2026-09-28.md>) | 20:27 环境状态、用户接管、后续控制通路 | `D0E175F21533E57D` |

## 10. 可直接用于下一实施会话的提示词

```text
请接续 G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod 的 SteamNetworkingSockets 迁移，实际修代码、补测试并更新原进度，不要只给计划。

先完整阅读 docs\SteamNetworkingSockets后续任务与验收清单_2026-09-28.md，再核对第三轮审查、原迁移进度最新章节及所引用的实施方案。R01～R09 和 S2-01～S2-04 已有修复，不从旧提示词起点重做；当前优先处理 S3-01 完整安装确认、S3-02 native context 清理归属、S3-03 活跃快照哈希寿命、S3-04 未完成组装看门狗。

所有 agent 命令和 PowerShell 脚本显式使用 PowerShell 7（pwsh.exe），本机已验证路径见清单第 7.1 节；禁用 profile，先核对版本，子进程同样使用 pwsh。不要使用 powershell.exe 或自动回退 Windows PowerShell 5.1。既有 test_steam_sockets.ps1 会拒绝 Core，先处理兼容性或请求明确许可；新增 build_managed_host.ps1 -Test 已在 PS7 实测，不能把它的通过扩大为旧套件全部已兼容。

先核对磁盘与候选、建立本批修前备份；有 .codegraph 时先用 CodeGraph 查代码，索引漂移再读当前文件，不回滚其他修改。保留冻结反例，将新回归写成正确行为必须 PASS，证明修前失败、修后通过；S3-02 必须覆盖 native 清理逻辑，不用 managed fake 代替。修后按清单继续补跨层验证。

双端 480 managed 宿主和 PS7/QGA/桌面执行器已经存在，先读本文 7.3～7.9，不另写一套相似客户端。第 7.9 有真实部署命令、通过的 worker/loader 烟测和两轮 live 失败证据。双方负载已对账，但产品请求 8 条 lane 统计而连接只配置 4 条，实证 SDK InvalidParam；还需修收尾把对端断开视作通过的盲点。先冻结证据、修 L01 并补回归，然后重建两端同包复跑，不把 VM 单端 PASS 当整体通过。完整 tracker/governor/Goop、重连、旧 token/transfer、循环、弱网和游戏仍未验收。

遵守 C# 5/旧运行时、固定 SDK165、所有权和 ABI 配套约束；保留应用 ACK、幂等、恢复与退出停发。复跑 S2、Adapter、Native loader、准入/绑定/检查点/发送边界、策略门及受影响回归；只做 BuildOnly，在最后一次修改和构建后生成新候选，再跑 R12/R13。旧反例 exit 0、fake PASS、原生自连、双账号和真实游戏验收必须分开报告。

Windows/QGA/Steam B 已由用户安装登录；PS7 与桌面 worker 已部署。正常指令式测试使用 guest_lab.py/run_guest_pair.py，不使用旧 5.1 Bootstrap/Worker；不重建 VM、不重复首次安装。每次真实测试仍核对当前账号与运行中 Steam 应用；不要启停用户游戏、切换主账号、改零售 Steam DLL/AppID、绕许可证、删 Legacy 或切默认。每批更新原 SteamNetworkingSockets迁移进度_2026-09-27.md，记录文件/hash、实际命令、结果与日志、未验证边界及下一步。现在从 Q00 核对基线，再处理 S3 和第 7.9 节 L01。
```
