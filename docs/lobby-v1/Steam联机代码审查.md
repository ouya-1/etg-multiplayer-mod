# Steam 联机代码审查

2026-09-24 · 当前源码静态检查 + 离线反例 · 未修改产品代码

**结论：具备 Steam 房间/P2P 的实现基础，但目前不宜仅增加 Public 选项就对外开放。成员准入、重连角色与异步回调存在确定的代码缺口。**

本次检查的是源码，不是正在运行的 DLL。没有多账号、跨机器或跨 NAT 结果，也没有用“接口存在”代替真实可联机结论。

## 1. 优先修复

### F01 · P1：预期成员检查没有检查实际 Steam 房间名单

位置：[SteamLobby](../../src/EtgMultiplayerSteamLobby.cs) 第 843～854 行；[SteamBridge](../../src/EtgMultiplayerSteamBridge.cs) 第 945～964 行；[Mod](../../src/EtgMultiplayerMod.cs) 第 4517～4528 行。

`ExpectedPeer` 在 host 端使用：

```csharp
return admitted.ContainsKey(senderSteamId) || admitted.Count < MaxClients;
```

没有查询本 lobby 的成员集合。进一步搜索当前 `src`，`AdmitPeer` 没有产品调用点，只有方法定义；正常运行中这张 `admitted` 表不会被真实握手填充，因此“还有空位”分支持续放行任意数字 SteamID。

真实的 P2P session request 和业务收包前检查都依赖此方法；方法外也没有补上 Steam roster 校验。离线 S01 直接执行原始回调，证明未知 sender 在未登记任何成员时获得 `AcceptP2PSessionWithUser` 调用。

影响：仅好友 lobby 的准入边界可以与 P2P 边界脱节；房间外账号可能进入应用握手。**这并不证明其能绕过后续所有玩法权限或伪造 SDK SteamID**，但已经不满足“只接受本房间成员”的要求。公开房间上线前必须修复。

建议：真实 SDK lobby 成员白名单 + 有界待握手集合 + 真实 sender/应用身份绑定。普通容量检查不能替代房间成员资格；成员离开、绑定世代变化、房间切换时一起更新。

### F02 · P1：任意队员 P2P 失败会把房主带入客户端重连流程

位置：[SteamBridge](../../src/EtgMultiplayerSteamBridge.cs) 第 967～979、924～942、283～304 行；[SteamLobby](../../src/EtgMultiplayerSteamLobby.cs) 第 636～654 行。

`OnSteamP2PSessionConnectFail` 不区分本端 host/client，也不验证失败者是否当前有效对端，一律调用全房间 `NoteSessionFailure`。随后 `TickSteamReconnect` 对同一 lobby 调 `BeginSteamJoinLobby`，而 `BeginJoinLobby` 无条件写 `role = "client"`。

房主收到队员失败事件后，可能把自己转为 client role；后续按自己发布的 metadata 又试图把自己的 SteamID 当作远端 host。此时 `ExpectedPeer` 开始拒绝原有其他队员，影响不再局限于掉线者。

离线 S02 执行真实失败回调、重连 tick、加入发起和 enter 回调，复现房主变为以自己为目标的加入者。这不是“可能需要优化”，是角色转换路径错误。

建议：主机处理某个成员失联，保留房主权威和其他连接；客户端才恢复到固定房主。忽略不属于当前绑定/会话的失败回调，不使用全房间状态承载每个 peer 的失败。

### F03 · P1：已绑定的 Steam 客户端被自身重连入口拒绝

位置：[Mod](../../src/EtgMultiplayerMod.cs) 第 403～409 行；[SteamBridge](../../src/EtgMultiplayerSteamBridge.cs) 第 370～396 行。

`BeginSteamClientSession` 首先调用 `UseSteamTransport`，但后者只要 `HasManualPeer`、`hosting` 或 `sessionStarted` 为真就返回 false，甚至当前已经使用同一个 Steam transport 也拒绝。

失败/重试链路保留了 `HasManualPeer`。因此再次 JoinLobby/Accept 成功也可能停在 `transport-not-selected`，后面的重新绑定/Hello 复位无法执行。

离线 S03 调用了从产品原样提取的 `UseSteamTransport`，确认“已绑定的 Steam 客户端重新选择 Steam”被拒绝。原有发送循环能否偶然自行恢复取决于 SDK 和其他状态，不能把这种偶然恢复视为该重连流程正确。

建议：区分“切换传输种类”“恢复同一会话绑定”，为后者建立显式重连入口，不能通过清空所有会话标志绕开保护。另需重整 retry budget：当前失败事件清零 attempts，而 JoinLobby 后离开 Reconnecting，现有测试中的 6 次退避不是实际 bridge 连贯执行的结果。

### F04 · P1：Steam 再加入没有接上已有恢复文件准备链路

位置：[SteamBridge](../../src/EtgMultiplayerSteamBridge.cs) 第 370～400 行；[Menu](../../src/EtgMultiplayerMenu.cs) 第 351～356、674～708 行；[Reconnect](../../src/EtgMultiplayerReconnect.cs) 第 82～96 行。

IP 连接前会调用 `ReconnectCurrentClient(handle)` / `PrepareClientRecovery(handle)`，Steam 的 `BeginSteamClientSession` 则直接清理 peer/enemy 后设置目标，没有准备匹配的 `pendingClientJournal`。

另外，通用“重新加入上一局”把 journal.address 填入加入框；Steam 恢复地址是 `steam:<hostSteamId>`，既不是 IP 地址，也不是可直接传给 JoinLobby 的 lobby ID。现有分类器把它落入 IP 路径，不能当作 Steam 房间号使用。

影响：即便用户有正确恢复文件，Steam 冷启动再加入也可能因没有匹配 journal 而卡在恢复检查；一键“重新加入”也缺少正确的房间定位。该项为源码路径结论，未运行真实存档恢复。

建议：恢复记录明确区分 transport、host 身份和可失效的 lobby locator；房间定位成功后复用已有 journal 校验，不改写/清除用户存档以掩盖问题。

### F05 · P2：冷启动邀请和首次热邀请依赖用户先打开 Steam 菜单

位置：[SteamBridge](../../src/EtgMultiplayerSteamBridge.cs) 第 113～134、530～558、817～825 行；[Menu](../../src/EtgMultiplayerMenu.cs) 第 579～581 行。

解析 `+connect_lobby` 和注册邀请回调都发生在 `InstallSteamBridge` 中。普通 tick 只有探针模式主动调用安装；其他调用点主要是 Steam/加入页状态、手动建房和加入。

因此新启动后不打开这些菜单，冷启动参数可能根本没有被读取，热邀请回调也尚未注册。纯函数 `FindConnectLobby` 测试通过并不能证明启动接线已经生效。

建议：Mod 启动先无副作用地解析启动意图；等待游戏拥有的 Steam runtime 就绪后安装邀请监听。保持不主动创建 SteamManager、不重复 Init/RunCallbacks 的现有边界。

### F06 · P2：创建与加入共用可变 generation，旧回调可覆盖新操作

位置：[SteamBridge](../../src/EtgMultiplayerSteamBridge.cs) 第 196、216～235、299、317～338 行。

`steamOperation` 是全局可变值，创建/加入回调都把“现在的 steamOperation”当作回调来源，而不是携带各自发起时的 generation。Create 和 Join 又使用两个独立的 `CallResult`。

例如：创建还没返回，用户返回并开始加入另一房间；Join 更新 generation，此时旧 Create 回调到达，却拿最新 generation 调 `HandleLobbyCreated`，被接受并覆盖新目标。离线 S04 执行原始创建回调与加入发起，复现了这一状态覆盖。

范围说明：这不是宣称同一个 `CallResult.Set` 上的所有旧回调都会到达；反例利用的是 Create/Join 两个独立结果对象。

此外，stale 成功回调仅拒绝本地状态，没有对返回的旧 lobby ID 做针对性的 `LeaveLobby` 清理。不能用不分对象的全局 `LeaveSteamLobby` 来修补，否则会关闭新房间。

建议：每个调用捕获不可变 generation 与期望 lobby ID，取消时使原调用失效；旧成功只释放它自己的资源，不能修改当前房间。

### F07 · P2：UDP 监听失败仍然阻断 Steam 收发

位置：[Mod](../../src/EtgMultiplayerMod.cs) 第 420～426、1248、4436、5673 行。

UDP bind 失败设置 `listenFailed=true`，但 Steam 的 `TransportReady`、收包泵和广播仍检查它。Steam 的 Listen/Accept 即使成功，也无法独立工作。

建议：失败归属具体 adapter，业务读取当前 active transport 状态。验收需模拟 UDP 端口全部不可绑定，同时确保 Steam 仍可握手与通信。本次未占用用户端口。

该项在项目先前的综合审查中已有记录，本次确认当前源码仍存在，不算新发现的独立问题。

### F08 · P2：超出探测缓冲的大包无法从 Steam 队头移除

位置：[SteamTransport](../../src/EtgMultiplayerSteamTransport.cs) 第 243～257 行。

业务上限 1200 B，探测缓冲 8192 B。大于 8192 B 的包仅计数并返回 false，没有 drain、关闭会话或其他恢复动作；下一帧再次遇到同一个队头，其他通道也可能无法获得处理机会。

离线 S06 使用保持队头的 fake SDK 驱动**原始 Steam transport**，证明两次调用后队头仍是 9000 B 且没有关闭动作。

边界：同版本正常发送器拒绝超过 1200 B 的数据；真实 legacy SDK 是否投递该形态还需实测。因此这是异常输入恢复缺口，不是正常游戏必现结论。0 B 分支也缺少有效消费策略，需连同 PendingBytes 守卫审视。

建议：针对 SDK 实际最大消息尺寸设计有界排空/隔离路径，读取到真实 sender 后关闭异常对端；不可无限分配，也不可把失败返回当作消息已移除。该项亦与此前综合审查重复。

### F09 · P2：metadata 缺少内容 hash 仍被视为兼容

位置：[SteamLobby](../../src/EtgMultiplayerSteamLobby.cs) 第 154～167 行。

注释要求六个字段齐全，但最终只检查 `p/r/h/s`，没有要求 `c/j`。缺 `c` 时 ContentHash 为空，`MatchesCapabilities` 又跳过空 hash，错误返回兼容。

离线 S05 使用缺 c 的 metadata，匹配任意本地 hash 成功。缺 j 则因默认 false 在加入层被拒绝，但解析器本身仍错误地接受不完整结构。

影响：预检结果不可信，进入 P2P 后才可能被更深的内容校验拒绝；**不等于已证明绕过后续全部内容检查**。

建议：严格要求必需键、非空/合法值和有效 Steam 身份；列表展示的“兼容”也不能只看可省略的字段。

## 2. 其他静态风险

以下不计入 6 个已运行反例，适合在上述修复时一起补测试：

- `NoteSessionEstablished`、`NoteBaselineInstalled`、`NoteReconnectEstablished` 在当前 `src` 没有调用点。Steam 状态可能长期停在握手阶段，不能用测试主动调用后的 `Playing` 结果证明产品阶段正确。
- `OnSteamLobbyChatUpdate` 没有先比较事件 lobby ID 与当前 lobby；`OnSteamP2PSessionConnectFail` 没有当前 peer/世代过滤。离房后的迟到回调可能污染新房间状态。
- `PublishSteamMetadata` 写入失败只记日志，创建回调随后仍设置“lobby-ready”。发布就绪必须以必要写入实际成功为条件。
- `OnDestroy` 仅 dispose UDP，未调用 Steam teardown/uninstall；普通退出进程最终会由游戏/SDK 清理，但插件对象销毁或重载时可能残留回调和 P2P 资源。
- `ChannelIdOf` 只检查 `pkt[4]`，世界封装后的姿态/基线不能按内层类型分流；这是此前综合审查的已知未修风险。
- 当前 host 在房间页时不开 host P2P session，客户端却在 Enter 回调后立刻开 P2P；长时间等待房主点击开始可能触发 SDK 连接失败。应先分离大厅控制连接与战斗开局，不能仅修改连接中文字。

## 3. 已执行验证

### 3.1 结果

| 检查 | 本次结果 | 能证明什么 |
| --- | --- | --- |
| 原有 `R13ContractTests` + `R13ContractMain` | **91 个 PASS，0 失败** | 当前纯状态机原有断言通过 |
| 本次反例 | **6 / 6 复现** | S01/S02/S03/S04/S05/S06 中指定源码路径存在所述行为 |
| 游戏附带 Steam API 枚举 | Public / RequestLobbyList / GetLobbyByIndex / filters 存在 | 编译接口可用，不证明远端发现 |
| 真实 Steam 房间 / 账号 / NAT | **未运行** | 不作连通性结论 |
| 安装 DLL 构建与部署 | **未运行** | 没有修改正在使用的 Mod |

原始证据目录：[steam-review-20260924-204940-186](../../build/steam-review-20260924-204940-186/)。

其中 `result.json`、`inputs.csv`、`baseline-output.txt`、`review-output.txt` 和 `ExtractedProductMethods.cs` 分别记录结果、源码 hash、基线输出、反例输出及被执行的产品方法。

交付包另附 [证据副本](review-tests/evidence/)，即使不带本机 build 目录也可查看测试结果；产品源码路径只在当前项目中可解析。

### 3.2 复跑

从 `multiplayer_mod` 目录执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File docs/lobby-v1/review-tests/run_review.ps1
```

脚本创建新的 `build/steam-review-时间戳`，拒绝覆盖既有目录，不安装 DLL，不启动 Steam/游戏，不读写存档。

- 状态机与传输测试直接编译当前产品文件。
- 7 个 bridge/transport-selection 方法从当前源文件自动原样提取，不手抄故障逻辑。
- SDK、Unity 及非目标边界使用明确的 fake；部分下游行为只记录调用，不能据此声称整个插件已被执行。
- 反例的 `REPRODUCED` / 退出码 0 表示“成功证明缺陷仍在”，**不是产品通过验收**。修复后应把这些反例改写为期望正确行为的回归测试。
- 没有运行完整的 `test_r13_contracts.ps1` 发布流程；该脚本要求特定产品哈希/候选 manifest。本次直接编译其核心源码测试，未伪造发布证明。

## 4. 对公开大厅的建议

顺序建议：

1. 先修房间成员白名单、角色区分、重连和回调归属。
2. 再补启动邀请与存档恢复接线，保证“第一次进入”“再次连接”可重复。
3. 加入公开发现键、异步查询和建房可见性选择。
4. 最后做陌生账号、仅好友权限、跨 NAT 真机验收。

创建页的“公开 / 仅好友可见”已经纳入设计及原创图稿；**还没有写入当前 Steam 运行代码**。现有 `CreateLobby` 仍固定使用 FriendsOnly。

## 5. 2026-09-25 复核（F01–F09 现状）

本节是**复核**，不改动上面 §1 的原始问题证据；每行给出当前源码的判据位置。复核方式：读当前 `src`、跑离线合同与单账号探针，没有多账号/NAT 结论。

| 项 | 结论 | 当前判据 |
| --- | --- | --- |
| F01 预期成员检查不看真实房间名单 | 已修 | `ExpectedPeer` 要求 `lobbyMembers.Contains(senderSteamId)`，客户端只认 `hostSteamId`（`src/EtgMultiplayerSteamLobby.cs:854`）；`SetLobbyMembers` 维护白名单并对离房者 `ForgetPeer`；`AdmitPeer` 已有产品调用点（`src/EtgMultiplayerSteamDirectory.cs:111`） |
| F02 队员 P2P 失败把房主带入客户端重连 | 已修 | 只在 `!SteamIsHostSide()` 时 `NoteSessionFailure`（`src/EtgMultiplayerSteamBridge.cs:1129`），`TickSteamReconnect` 主机侧直接返回 |
| F03 已绑定 Steam 的客户端被自己重连入口拒绝 | 已修 | 已在本 transport 上时 `UseSteamTransport()` 直接返回 true（`src/EtgMultiplayerMod.cs:403`） |
| F04 Steam 再加入没接恢复文件链路 | 已修 | 恢复身份文本支持 `steam:<id>`（`src/EtgMultiplayerSteamLobby.cs:237`），匹配走 transport-neutral 的 `ConnectionMatches`（`src/EtgMultiplayerReconnect.cs:91`） |
| F05 冷启动邀请/热邀请依赖先打开菜单 | 已修 | 每帧 `TickSteamBridge` 首帧读命令行、Steam 就绪即装桥（`src/EtgMultiplayerSteamBridge.cs:936`，调用点 `src/EtgMultiplayerMod.cs:1308`），与菜单无关 |
| F06 创建/加入共用可变 generation | 已修 | 创建/加入各自捕获 `generation` 并比对 `steamLobby.OperationGeneration`（`src/EtgMultiplayerSteamBridge.cs:241/274`） |
| F07 UDP 监听失败阻断 Steam 收发 | 已修 | `TransportReady` 只看当前 transport：`activeTransportKind != Udp \|\| !listenFailed`（`src/EtgMultiplayerMod.cs:426`） |
| F08 超探测缓冲的大包无法从 Steam 队头移除 | 已修 | 有界排空路径 + `OversizeDrained` 计数进诊断（`src/EtgMultiplayerSteamTransport.cs:409`） |
| F09 metadata 缺内容 hash 仍视为兼容 | 已修 | 解析要求 6 个必需键齐全（含 `c`/`j`）才接受（`src/EtgMultiplayerSteamLobby.cs:154`） |

单账号 Steam 控制面探针（`tools/run_steam_probe.ps1`）在 2026-09-25 复核时曾失败（`create-failed`、`callback-total=0`），根因是"创建房间前必须选可见性"这条 2026-09-24 新增的前置条件把探针路径一并拒了：探针不带名字与可见性。已修：探针显式用 FriendsOnly + 探针名建房，并在"失败加入"读数前先退房（否则会被"已在一个房间里"的保护静默拒绝，读数变成空读数）。修后读数与 2026-09-19 基线一致，见 `build/next-round/steam-probe-20260925-014559-539/steam-probe.tsv`。

仍然不声称（与 §3.1、§4 一致）：双账号邀请、公开发现、跨 NAT/relay —— 单账号自环收不到回包（`p2p-self-recv=none`）。
