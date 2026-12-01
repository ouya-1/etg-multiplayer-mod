# v0.388.0 累计更新说明（自 v0.386.5 起）

- **版本 / 协议**：`0.388.0` / 兼容代 **`388`** / 玩法内包 **`wire = 255`** / 原生桥 **ABI 5（`buildId = 2026112704`）**
- **发行追踪**：Release `id=26`（tag `v0.388.0` → `bb7da3d6`），关联功能 Issue **#2079**（LAN+Steam 混联）、**#2080**（同层中途热加入）；插件升级包 asset 62（2,937,545B）、首次安装整包 asset 63（3,533,319B）。
- **升级兼容性**：兼容代已由 `386/387` 升至 **`388`**，**房主与全队客机必须一起更新至 `v0.388.0`**，不可与旧版混连。原生桥与 `v0.383.0`–`v0.386.5` 相同（`2026112704`），未重建原生桥，但插件升级包仍须将 `EtgMultiplayerMod.dll` 与 `etgm_native/` 成套覆盖至 `BepInEx/plugins/`。

---

## 1. LAN + Steam 双栈混联（Hybrid）与统一开房

- **双栈主机传输**：`CompositeHostTransport` 完整实现 `ITransport`、`IReadySendBatch`、`IPeerConnectionProbe` 与 `IPeerCongestionProbe`，按 `PeerHandle` 自动分流 UDP（局域网/直连）与 Steam Sockets/P2P 流量，支持混合批量发送拆分与逐对端连接/拥塞状态探测，并在断连时通过 `ForgetPeer` 清理路由表。
- **独立链路保护**：发送预算、检查点重试与生成权威背压探测均按单个对端识别传输类型（`IsSteamPeerHandle` / `IPeerCongestionProbe`），混联房间不再将 LAN 队友误判为 Steam 拥塞或受限于 Steam 发包配额；修复 `PumpReceive` 混联接收批上限与延迟队列计数。
- **统一开房与多网卡切换**：`BeginUnifiedHostSession` 在 Steam 在线时默认拉起 Steam + LAN 双栈主机，Steam 离线时自动回退至 `StartHostSession` 纯局域网主机（原 `StartHostSession` 入口与行为保持兼容）。双栈大厅新增「切换网卡」按钮（多网卡时显示），不挤占「邀请好友」与「复制局域网地址」。
- **混联大厅与席位容量同步**：`MsgLobbyState` 携带 `lobbySteamOriginMask`（`state[145]`），主机、Steam 客机与 LAN 客机的四格大厅可同步显示双栈队友、重连保留态与来源标识；`OccupiedRunSeats()` 统一统计 Steam + LAN 占用与保留席位，并在目录元数据 `etgm_members` 与 Rich Presence / `SdkJoinable` 中同步控制 4 人上限。
- **平滑降级与跨传输恢复**：Steam 离房时主机自动由 `Hybrid` 降级为 `Udp`，保留已连入的局域网队友；主机续局恢复自动启用双栈；客机断开后切换 Steam ↔ LAN 重连可通过 `(host, epoch, slot, identity)` 匹配恢复日志，主机同步释放旧 Steam 绑定并清理旧句柄路由。

---

## 2. 同层中途热加入（Same-Floor Mid-Run Hot-Join）

- **Steam / LAN 全链路打通与场景门禁**：打通 Steam 侧 `IsExpectedSteamMember` 中途加入校验；新增 `MidRunJoinRules.IsForbiddenMidRunScene` 与 `MidRunJoinAllowedInCurrentScene()`，严格拦截过去关卡（Past）、`tt_endtimes` / 方舟流程、鼠王并行拳击、楼层加载中及结算阶段，不允许在这些敏感窗口中途进房。
- **第 1 层起跑屏障防卡死**：修复第 1 层中途加入客机因不在开局 `floor.lobbyMembers` 掩码中而触发 120 秒 `LobbyLoadBarrier` 输入锁死的问题（同时覆盖 `SlotAssign` 与 `FloorDescriptor` 乱序到达场景）。
- **零死亡幽灵观战与全队战斗检测**：新增 `LifeReasonMidRunWait = 9`。任一存活队友或主机正处于封门战斗房或 Boss 房时，热加入客机以 `deaths = 0` 进入原生幽灵观战（不被存活心跳误覆盖），全队清房后自动复活且不增加死亡计数。
- **无重复发钱补偿与安全自动传送**：移除 `GetFloorCatchUp` 中与 `HandleCoinBaseline` 重复的弹壳发放（`Shells = 0`），保留按楼层缩放的武器/被动道具/钥匙地面补偿；非战斗状态下热加入客机加载完本层后自动通过 `SafeHotJoinWarpPosition` 安全传送到主机所在非战斗房间的可行走地面格附近。

---

## 3. 跨局金币账本死锁修复

- **修复跨局进入新房间金币永久卡在待基线的问题**：此前客机未重启游戏进程连打下一局时，大厅开局路径可能跳过 `ResetIncomeState()` 导致上一局的 `coinTerminals` 终态账本残留，新局首个空 baseline 仅重置钱包而复用旧账本，后续 `coinId=1,2,3...` 冲突触发 `HoldCoinGrant()` 与 `AckNeedBaseline` 死循环。现已在 `ApplyRecoveryFloor` 非续局新会话路径、客机断连/退回大厅及跨分支 `TryPrepareBaselineCoinState` 中彻底隔离并重置旧账本（相关离线回归 `test_cross_session_coin_reset.ps1` 11/11 通过）。

---

## 4. 自 v0.386.5 以来的累计缺陷修复与性能优化（#1900 / #2038–#2078）

- **弹幕同步与游玩卡顿三轮修复**（#2073 / PR #2074、#2075 / PR #2076、#2077 / PR #2078）：
  - 修复正常延迟上涨、客机单端 350ms 卡顿与延迟回落造成的弹幕时间钟误重锚；统一采用真实 `Time.timeScale` 防止 GC 截断制造假变速或线性外推退模；修正普通出生弹丸刚体速度与同帧覆写问题。
  - 修复长暂停保活、恢复错峰发送与共享表现钟对齐；音频事件 `BF`/`C0` 及时入箱确认并保持独立播放预算，避免高状态流量饿死音频与控制包。
  - 修复健康断连/退出时的最新恢复状态落盘、同槽失败先重试重载、隔离历史槽位与旧分支失败载荷；补齐合包子包 opcode 校验，修复 Ark 直接进入 stage 4 发现的问题。
- **2026-11-30 联机实机 26 项缺陷集中修复与两轮审计补齐**（PR #2048–#2072）：
  - **战利品、商店与交互**：全队商店商品去重及确定性随机加盐、宝箱怪清理、隐藏房共享、铁匠房同货；修复存心交互、客机打碎水桶、橙子图鉴、邪恶吞枪怪锁主机问题并补充 NPC/可交互物图鉴。
  - **战斗、机关与怪物**：隐藏未完成首帧姿态的刷怪替身、倒地救援期间抑制附近陷阱、矿车机枪跨房隔离、蛇王死后音频停止、枪蟒 `_02`/`_01` 停音、简单炮塔与投射物陷阱门控、震带神兵/熔炉锤/DemonWall 视口与高度边界修复。
  - **武器与幽灵**：修复幽灵状态无限空响弹、贝壳枪激光等变形武器形态同步、多光束武器节流与变色龙手臂可见性。
  - **Boss、结局与顺序过去关卡**：多阶段 Boss 镜头与转场修复、结局动画/片尾 BGM 防覆盖；为所有携带「能杀死过去的枪弹」的玩家支持**顺序协作过去关卡挑战**（含同角色双队列防护与进方舟前装备快照还原）。
- **其他合入（PR #2039 / #2040 / #2042 / #2044 / #2046）**：
  - 修复队友进入暗房后整层失去随身光源问题（#2038 / PR #2039）；跳过无变化的实时装备列表重复解析（#1900 / PR #2040）；完善高级枪龙二阶段、枪巫三阶段、过场曲（`Play_MUS_Lich_Transition_02`）与时间幕帘的 BGM `0xCF` 同步（#2041–#2046）。

---

## 5. 验证情况与已知未验边界

- **已完成验证（源码编译 + 离线自动化 + 发行包检验）**：
  - 全量插件编译 `.\build_and_run.ps1 -BuildOnly` 0 错误通过；`gitea_sync.py check` 安全扫描通过。
  - 混联与中途热加入离线套件（`test_hybrid_and_midrun_join.ps1`：单测全过 + 19 项契约全过）、跨局金币账本重置套件（`test_cross_session_coin_reset.ps1`：11/11 通过）、PR #2078 相关现役离线门禁套件（`test_20261201_recovery` 389/0、`test_20261201_receive` 711/0、`test_state_frame_coalesce` 535/0 + `ZERO_GC_HOTPATH`、`test_receive_fairness` 56/0、`test_playtest_20261130_stress` 29/0）均通过。
  - 双包已通过 `tools/release_packages.ps1` 的 `Build`、`Verify` 及 Gitea 上传后重新下载复验，确认原生桥、托管版本、兼容代 388、`wire=255`、63 项嵌入贴图资源及安装结构完整。
- **未实机验收边界**：
  - 本版（`v0.388.0`）新增的 Steam + LAN 混联双栈开房、跨传输恢复、同层中途热加入与跨局金币账本修复尚未部署到真实公网 Steam 或多机局域网环境中执行实机联机验收；请升级后在实际联机中测试反馈。
