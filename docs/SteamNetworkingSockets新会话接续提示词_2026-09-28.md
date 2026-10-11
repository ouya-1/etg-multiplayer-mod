# SteamNetworkingSockets 新会话接续提示词

日期：2026-09-28。以下“提示词正文”可直接作为新实施会话的首条消息。本文件不代表代码已经修复，也不触发新会话或自动执行。

## 提示词正文

你现在接手 Enter the Gungeon 多人 Mod 的 SteamNetworkingSockets 迁移。前一个实施 agent 已停止，本次应从磁盘上的已有实现继续，不从零重写。请实际修改代码、补充测试并更新进度，不要只给计划或概括性建议。

工作目录：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
```

### 1. 必须先读的文件

按顺序阅读，后续实施同时对照：

1. 原始实施方案，定义最终迁移目标、P0-P5 阶段、协议与测试门：
   `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets迁移实施方案_2026-09-27.md`
2. 原始进度记录，包含已完成工作、构建命令、测试证据、失败教训及用户限制：
   `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets迁移进度_2026-09-27.md`
3. 独立审查报告，包含 R01-R09、对应源码位置和 W01-W09 的可复现证据：
   `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets迁移审查建议_2026-09-28.md`
4. 代码修改细则，包含建议签名、替换代码、调用点、ABI/fake 同步和测试要求：
   `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets代码修改细则_2026-09-28.md`

这些文档分工不同：原方案是最终目标，进度是历史证据，审查报告是问题证据，修改细则是待实施方案。不要把细则中的代码块当作已应用、已编译或已验证的补丁。如果最新代码已变化或细则与实际接口不符，先以源码和固定 SDK 契约核实，记录调整原因后再实施，不机械覆盖。

### 2. 接手时的已知状态

- 审查快照时间为 2026-09-28 10:04:37；10:39:30 复核时清单中 159 个原始文件与工作目录 SHA256 仍一致。你启动时必须再次核对，不能假定此后无人修改。
- 原进度最新完整章节为 P2.3；实际代码已有部分 P2.4 和 A22-A24。应先盘点这些未记完的修改，既不覆盖，也不直接视为完成。
- 审查已独立运行 A01-A24，结果为 24/24 PASS，但这些是 DTO fake 的局部通过，不是产品真实 Sockets 首连/重连通过。
- 审查的 10 个反例观察点全部复现。`REVIEW_SUMMARY reproduced=10/10` 和退出码 0 表示“缺陷成功复现”，不是迁移成功。
- 当前不能认定 Sockets 首次连接、重连可用；P2.3 的同 SteamID 旧事件隔离必须重开验收。
- P3/P4/P5 的正式 opcode 策略、背压消费、公平调度、credit、真实四端/弱网与最终 Legacy 清理仍需按原方案推进。
- 审查过程未改产品源码、原测试、原方案、原进度，也未构建/部署游戏 Mod。审查新增文档和见证文件不等于实施已完成。

冻结证据目录：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\next-round\sns-review-20260928-100437
```

先读该目录的 `inputs.csv`、`review-witnesses.log`、`ReviewWitnesses.cs`、`ReviewProductMethods.generated.cs`、`run_review_witnesses.ps1`。W02/W06 使用从产品源码提取的真实方法、周边边界是假件；其余 fake 见证和本机 UDP/真 DLL 参数见证的证据层级见审查报告，不得扩大结论。

冻结目录只作取证，不在里面实施修复。修复对象是工作目录的现行源码；新测试输出使用新目录，不能覆盖旧证据。

### 3. 第一批必须按此依赖顺序修复

| 顺序 | 问题 | 具体实施要求 | 必须见到的回归结果 |
| --- | --- | --- | --- |
| 1 | R01 事件泵 ABI | `SteamSocketsTransport.PumpEvents` 先初始化 structSize，按细则使用合法单槽调用；完善 Fatal 上报及安装重试闩锁。恢复批量必须另用连续 native buffer，不能拿 `ref EgmNetEvent` 承诺 32 槽 | 尺寸负向测试、单槽正向测试、真 DLL 参数契约；真实 context 的空泵需单独验证 |
| 2 | R02 首个入站被当重复 | `HasLivePeerForSteamId` 增加 excludedPeer，`AdmitSteamIncoming` 传入当前 peer；不能只比较查询返回的第一个结果 | 产品准入方法首个 Accept 一次、同 SteamID 第二条拒绝且不伤原连接、字典顺序不影响结果 |
| 3 | R03/R04 token 与资源 | native 发放连接 token、入站 Claim、快照 token 过滤、当前对象查询分类、checked close、条件删除映射、staging 清理；同步 ABI/导出/loader/fake/probe | 同账号旧终态不伤新连接；token 不复用；远端终态仍 Close 一次；资源归零且不依赖 context 卸载 |
| 4 | R05 重连与断开范围 | 保留稳定 host/恢复身份，显式把 manualPeer 换成新连接；提取旧恢复重置代码；主机复用超时清理而非主动离席，客户端进入退避 | HELLO 发向新 peer；admission id 只换一次；旧 deferred 不处理；其余客户端保持连接；恢复仍等待业务 ACK |
| 5 | R06/R07 发送契约 | 修正 SDK 结果映射；增加 TrySendTo 的结果传播；Checkpoint 提交失败不推进 cursor；UDP 非零 offset 发正确子段 | -25/-41/断连/非法参数/0 分类正确；WouldBlock cursor 不动；本机实际 UDP 字节一致 |
| 6 | R08/R09 与 P2.4 | 校验 lane/token/长度/准入状态；分开 native 消费、attempt、handler 预算；deferred 再授权；SDK 当前时钟对钟并接入 profileClock | 全坏包仍受条数/时间预算；关闭后 staging 隔离；积压首包不污染后续时钟；业务延迟包含原生排队 |

执行前重点检查修改细则的以下约束：

- R03 不能只查“当前对象看起来有效”就给旧回调回填新 token。已绑定回调先验证事件快照 token；首次入站 Claim 与独立当前状态 reconciliation 分开处理。
- native 查询失败、对象不存在、归属矛盾必须分开，不能一个 bool false 就无条件 Close，或全部永久忽略造成幽灵记录。
- R03/R04 必须一起闭环，不能为了补泄漏先按旧回调 raw handle 直接关连接。
- 细则新增四个 native 导出、ABI 3 -> 4 是建议实施方案；应用时同步全部声明、导出白名单、构建标记和测试，复核当前版本是否已被其他修改占用。
- 该中间补丁仍在 bridge 内部 DTO 使用 raw handle，不代表已完成原方案最终的全 opaque-token ABI 收口。
- `RetrySteamAvailability()` 目前是自动定时方法，不是用户显式重试动作；不能在那里自动清除 Fatal 闩锁。
- Goop 多 peer outbox 的公平背压属于后续 P3/P4，不可用“所有 peer 都成功才弹出同一个全局队首”替代。

上述回归通过后，再继续原方案 P2.5 和 P3/P4/P5。真实账号环境不足时，可继续独立可做的代码和离线验证，但相应集成门必须保持“未验证/受阻”，不能将后续局部通过倒推成整段已完成。

### 4. 修改与测试纪律

1. 先读取本目录适用的 AGENTS.md。存在 `.codegraph` 时先用 CodeGraph 查符号；索引未覆盖新文件或明确漂移时再用 rg/当前文件读取。不要擅自重建索引。
2. 接手审查时目录不是 Git 工作树。先检查现状；不要初始化 Git、reset、回滚已有工作，也不要使用审查快照覆盖现行源码。以小补丁和每批 hash 记录代替虚构的提交记录。
3. 兼容 C# 5、旧 Mono/.NET API；不引入 `IntPtr.Add` 等该运行时不可用 API。保持文件既有编码和换行；涉及 PowerShell 脚本时按原进度要求保留 BOM/CRLF 并验证语法。
4. 产品代码、native bridge、DTO fake、原生探针与 ABI 白名单必须同步。不要让 fake 放宽尺寸/容量/返回码来迁就产品错误。
5. 每个问题先保留失败场景，再改为期望正确行为的回归测试；测试要走实际产品入口。不要把整个被测方法在测试中重写一份再验证自己。
6. 若继续使用产品方法提取夹具，必须从本次最新源码提取、校验来源 hash，并保留真实集成未覆盖的说明。
7. 单元测试、C# 编译、native ABI、managed adapter -> 真 bridge、真实账号传输、实际游戏恢复分别记录，不合并成一句“全通过”。
8. 所有长跑有超时；仅清理本次明确启动的测试进程。不要泛用进程名结束游戏或 Steam。
9. 先做源码、离线用例、BuildOnly。部署、启动/结束游戏、真实 Steam/Lobby 测试先确认原授权仍适用且不影响当前使用；不把本提示词当作切换账号、覆盖游戏运行时或中断用户游戏的额外授权。
10. 不因一个集成环境阻断就停下所有工作；继续完成独立安全任务，最后精确列明缺哪一层证据、需要用户提供什么环境。

可用的原有离线入口如下。该示例应在 **Windows PowerShell 5.1（powershell.exe）** 中执行，不用 pwsh；运行前先核对当前脚本参数和源码依赖：

```powershell
$root = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
$sources = @(
    "$root\src\EtgMultiplayerTransport.cs"
    "$root\src\EtgMultiplayerSteamSocketsTransport.cs"
    "$root\src\EtgMultiplayerTransportPolicy.cs"
    "$root\src\EtgMultiplayerSteamSocketsNative.cs"
    "$root\src\EtgMultiplayerProtocol.cs"
    "$root\src\EtgMultiplayerReliableStream.cs"
)
& "$root\tests\test_steam_sockets.ps1" -Mode Adapter -CandidateSources $sources
```

该命令只覆盖现有 Adapter 套件，不自动编译新建的测试文件或产品业务入口。新增组合测试时需要同步 runner 的编译源清单和 case 注册；不得创建了测试文件却未实际运行。

`-Mode Native` 还需要 `-BridgePath` 和 `-CandidateSources`，使用本批构建且 hash 可追溯的 DLL。现有 `run_review_witnesses.ps1` 针对旧快照，重跑只能验证旧缺陷；修复验收必须针对新源码。

涉及完整构建、候选与既有 R1/R12/R13/UI/opcode 测试时，先阅读原进度的命令与教训。已有记录表明重复构建产物 hash 可能变化，候选清单必须在本批最后一次构建后生成，不能拿旧清单验证新 DLL。

### 5. 必须保留的用户限制与技术边界

- Steam 数据通道最终迁移到 ISteamNetworkingSockets + ISteamNetworkingUtils，不以永久维护 Legacy 代替迁移，也不强行插入 Messages 中间层。
- 不替换游戏目录的 `steam_api64.dll`，不修改主账号的 Steam 登录，不退出或顶掉主账号。
- 原进度记录副号没有 EtG 许可证，且用户已否决家庭共享/购买作为本轮解决路线。不要再次沿这两条路操作。
- 原定 AppID=480 独立测试宿主仅验证 Steam 网络能力，与 AppID=311690 的 EtG 游戏逻辑隔离。不要修改游戏 AppID 冒充拥有许可证。
- 480 宿主存在不等于已经有双账号环境。单账号自连/进程内 pipe、SocketPair、同账号多游戏实例均不能证明真实远端路由/relay/双账号恢复。
- 保留严格 capability 检查；过渡期 Legacy 只能显式选择，不静默降级。未满足原方案翻默认门槛前，不自行切换默认后端或删除 Legacy。
- 不修改无关存档格式、伤害权威、地图生成或插值；可靠业务 ACK、恢复事务幂等与退出停发闸门继续保留。
- 若 SDK165 的 ownership 契约与网页旧说明不同，按固定头文件和真 DLL 证据核实；不得把失败消息一律交给 SDK 或重复释放。

### 6. 如何更新原进度

持续更新这个文件，不另造一份互相冲突的“最新进度”：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\SteamNetworkingSockets迁移进度_2026-09-27.md
```

在顶部追加简短“当前状态”表，标明已验证层级、R01-R09 状态、P2.4 实际状态、当前阻断和下一步。保留历史章节，旧结论需要修正时加日期和复核说明，不删除历史失败或把局部测试 PASS 改成没发生。

每批追加：

```text
任务：Rxx + 原阶段 Px.x
修改：文件、函数、关键契约及与细则有何差异
输入：源码 hash、bridge hash、ABI/build id、候选清单
验证：完整命令、结果计数、结构化报告/日志绝对路径
反例转正：旧 Wxx 对应的新测试，以及现在断言的正确行为
未验证：真实 Steam、游戏恢复、四端、弱网等具体范围
下一步：下一个小补丁及依赖；需要用户配合的事项
```

每批完成后给我简短结果并继续下一项；不要每修一个函数就等待新的“继续”。在确实需要账号、运行环境或用户明确决定时，只停住相关高影响步骤。

### 7. 现在开始做什么

先报告接手盘点：实际最新代码/进度是否偏离上述快照、已经实现但未记录的 P2.4 内容、下一批拟修改的具体文件与测试。然后立即从 R01 开始实施并完成一轮验证，再按依赖顺序推进。

最终报告必须明确：本次真正修复了哪些 R 项、各自证据在哪里、原进度更新到哪里、哪些集成门还未通过。不要将代码修改细则的存在或测试框架能启动当成迁移完成。
