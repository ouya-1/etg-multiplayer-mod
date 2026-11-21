# 多人流程恢复与终局出口只读审计

日期：2026-11-21。审计对象：`C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`。

基线：`ecca64756d3418e2242fcdb7df528c2525ec7d9b`（简称 `ecca6475`）。启动核对 cwd、Git 根、HEAD；fetch 后 `origin/main` 同为此提交。仓库工作区并不干净：已有 `codegraph.json`、四份测试/runner 修改，以及历史未跟踪测试和证据目录；本审计没有编辑这些文件。所审产品源码无本地未提交改动。报告写入主树之外：`C:/Users/admin/AppData/Local/Temp/level-flow-recovery-review-20261121.md`。

执行环境：PowerShell 7.6.5，所有命令 `login:false`。游戏目录和其祖先未发现 `AGENTS.md`；已读仓库规则、NEXT_GOAL、PROJECT_STATUS。优先使用 `C:/Users/admin/AppData/Roaming/npm/codegraph.cmd` 的 status/query/node/files；索引存在但有待更新文件，符号位置出现过期提示时改读当前文件并用 rg 确认引用和行号，没有重建或修改索引。本文行号均相对上述仓库根、对应基线源码，不采用过期符号表行号。

只覆盖 Session/Lifecycle/Restart/Recovery/ClientJournal/HostCheckpoint/CoopLife 的恢复及出口侧。结算内容、布局、统计显示内部归主代理；普通/隐藏层选路与胜利生产者归其他审计。本轮不修改产品、测试、Issue，不提交，不跑游戏、测试、编译或部署。下述结论是源码调用链审计，不是运行通过记录。未用 WINDOW，N/T 不适用。

## 高置信新缺陷

### R1 — P1：客机原生胜利页的 QuickRestart 在关书、隐藏界面后才被拒绝

**触发条件**：多人仍在会话中，客机已经打开原生胜利结果书，处于非 SUPERBOSSRUSH 模式；客机点击结果页 QuickRestart。主机暂不发起团队回厅即可出现，无需丢包、并发竞争或损坏存档。

**调用链与证据**：

1. `decompiled/AmmonomiconDeathPageController.cs:282` 把按钮直接绑定到该类自己的 `DoQuickRestart`；`:638` 的入口检查开关书和 SUPER 模式，没有联机主客判定。
2. `:708` 的 `HandleQuickRestart` 在 `:714` 设置 `m_doingSomething=true`，`:726` 关书，`:735` 起释放页面。经过可选的付费确认，`:767` 关闭 UI camera、`:769` 淡出，然后 `:770` 才调用 `GameManager.DelayedQuickRestart`。
3. `src/EtgMultiplayerLifecycle.cs:169` 把 `CoopQuickRestartPrefix` 挂在此延迟入口；前缀 `:358`–`:363` 对客机只返回 false，既不调用原生重开，也不发送回厅请求或恢复刚刚关闭的书/UI。
4. 已有提前拦截仅安装在 `src/EtgMultiplayerMenu.cs:158` 的 **PauseMenuController.DoQuickRestart**；`:230` 的权限提示也只改暂停菜单按钮。它不覆盖 AmmonomiconDeathPageController 的同名方法。`src/EtgMultiplayerDeathSummary.cs:407` 的安装点只涉及页面创建/初始化，没有按钮退出接管。全 src 调用检索未找到另一处结果页按钮拦截。
5. 原生胜利书被登记为画面拥有者后，`src/EtgMultiplayerLifecycle.cs:506` 置 `nativeDeathPageOwnsSettlement`；`src/EtgMultiplayerScoreboard.cs:1501` 还会阻止面板热键打开自绘结算。因此不能依赖现有面板切换自动弥补已关掉的结果页。

**确定影响**：客机执行了关书、隐藏 UI、淡出，但没有执行任何重开加载；仍处于旧会话、旧终局场景，需要主机后续协调回厅才能恢复正常流程。这里不声称实测了黑屏像素或所有输入都永久不可用，源码可以确定的是出口动作被取消而前置画面副作用已经发生。若选了付费保留项，还可能发生 R2 的扣费。

**最小修复建议**：在原生结果页 `DoQuickRestart` 开始协程之前处理联机权限。客机保留当前结果页并显示等待主机；主机走项目既定的协调回厅动作。若主代理当前“胜利页交接”修复会统一改用团队页，需确认原生按钮确实不能再进入这条协程；不必再加新的恢复框架或事后恢复黑屏逻辑。

**与旧修复的区别**：#1009/PR1014 已解决的是延迟入口先置 loading 和客机暂停菜单晚拒绝，仍然有效；本项是不同类上的原生结果页按钮，旧验收未覆盖。#1134/PR1160 的胜利页授权/交接不等于按钮的退出链已经接管。

### R2 — P2：主机支付原生“保留修饰”重开费用后，协调回厅丢弃全部 QuickRestartOptions

**触发条件**：主机在 Boss Rush、挑战模式或随机枪模式中，经暂停菜单或原生胜利页 QuickRestart，在“保留修饰”确认中选择支付。以普通 Boss Rush 的 3 枚霸主币为最直接反例。无需客机误操作或网络故障。

**调用链与证据**：

1. `decompiled/AmmonomiconDeathPageController.cs:647` 的 `GetNumMetasToQuickRestart` 生成选项；`:674`–`:677` 对 BOSSRUSH 写 `BossRush=true` 并加 3 枚，`:679` 起计算挑战模式，`:652`–`:656` 计算随机枪模式。
2. 原生胜利页 `:750`–`:770` 和暂停菜单 `decompiled/PauseMenuController.cs:213`–`:235` 都把这份选项用于确认后传给 `DelayedQuickRestart`。
3. `decompiled/GameUIRoot.cs:3004` 的确认回调在玩家选择“是”时立即执行 `:3010`–`:3011` 的 META_CURRENCY 扣减。扣费发生在真正重开之前。
4. `src/EtgMultiplayerLifecycle.cs:358` 的前缀不接收/传递 options，仅把主机转到 `RestartToFoyer`。`src/EtgMultiplayerRestart.cs:234`–`:235` 将目标设为前厅后调用无参数 `gm.QuickRestart()`，原来的付费选项已经丢失。
5. `decompiled/GameManager.cs:1194` 起销毁旧 ChallengeManager；`:1200`–`:1206` 在 options.BossRush 为 false 时把 BOSSRUSH 改成 NORMAL；`:1266` 的 PostQuickStartCR 只有收到 GunGame/ChallengeMode 选项才恢复相应模式。下一次普通前厅出发还会在 `src/EtgMultiplayerMod.cs:3701`–`:3706` 重置成 NORMAL。

**确定影响**：原生确认已经扣掉用于保留模式的霸主币，实际却进入项目的团队回厅流程并失去付费模式；至少 BossRush 的“扣 3 枚但不保留 BossRush”可直接由上述分支确定。没有把所有收费角色都概括为角色丢失：Eevee/Gunslinger 的 prefab 仍有各自处理，和本项模式参数丢失不同。

**最小修复建议**：既然本项目 QuickRestart 定义为“返回集结前厅”，就在联机主机的暂停/结果页入口保留必要的退出确认、随后直接协调回厅，跳过原生“付费保留修饰”确认；提示也应写实际动作。只在用户确实要求保留付费模式时再设计跨回厅携带 options，不建议为了本项新增第二套运行模式状态。主代理若只替换胜利页，暂停菜单主机路径仍须单独处理。

**与旧修复的区别**：#1009 票面明确保留“原主机确认”，并把 `NumMetas>0` 二次确认列为未测；其 22 项通过不能证明这条已付费路径正确。此处补齐的是实际扣费到 options 消费者的证据，不推翻旧 loading 修复。

## 已知出口边界，不重复计为新缺陷

原生结果页“返回主菜单”实际走 `decompiled/AmmonomiconDeathPageController.cs:634` → `GameManager.LoadCharacterSelect(true)`；`decompiled/GameManager.cs:1801` 设置 IsReturningToBreach。Mod 的 `src/EtgMultiplayerMod.cs:8408` 据此走原生离会处理，发送 leave；`:8450` 等加载结束后拆除会话。主机使用时客机经 `src/EtgMultiplayerSessionLeave.cs:9` 返回主菜单，队伍解散；客机使用时只释放自己的席位。它不是 `EnterFoyerRestart` 保连接的团队回厅。

SUPERBOSSRUSH 原生胜利页在 `decompiled/AmmonomiconDeathPageController.cs:285` 隐藏 QuickRestart，因此基线原生页只剩这条离会出口。#1134 的旧专题已经明确“客机 LoadCharacterSelect 退出语义另票处理”，本轮将它作为主代理胜利页交接必须决定的已知边界，不再包装为新发现，也不改写中途保存退出既定的“离会”语义。

## 各恢复/终局路径的源码结论

| 路径 | 本轮实际核对到的行为与边界 |
|---|---|
| 普通全灭 | 当前 `Lifecycle.cs:570` 是自绘团队结算；按 Hero → Clone → Gun Soul 顺序尝试额外生命后才结算。团队页 `TeamSettlement.cs:99` 仅在 finalized 时给主机协调回厅。旧 #1134 文档曾写原生全灭页，不能当作 ecca6475 的当前实现。R1 不直接套到这条自绘路径。 |
| 普通原生胜利/Past 权威结果书 | 只核对已经进入胜利页之后的出口，未评价各 Boss 是否正确生产胜利。这里仍可进入 R1/R2；主菜单则是上述离会。 |
| Coop Past 决斗 | reason=3 使用自绘团队页，接现有主机回厅；没有把普通原生书按钮问题套到它。 |
| Eevee → Gunslinger 接力 | `GunslingerRelay.cs:50` 等旧进度 ACK 后 StartSession(true)，新 epoch/run，coordinatedRestart 放行原生 QuickRestart；客机跟随 restart 描述符。既有离线跨接力未支持、首层不建 checkpoint 边界保留，不重报。 |
| 协调回厅 | `Restart.cs:197` 退休旧恢复/续局工作、清 combat/floor、置 sessionStarted=false，经原生 QuickRestart 到 floor 0，保网络连接和席位。已核 #1072 修复仍在；不重报 continuingHostCheckpoint/recoveryRequired 卡前厅。 |
| 大厅恢复选角 | 客机 SelectRecoveredCharacter 及主机 SelectCheckpointCharacter 均实际提交恢复选角，不再因相同高亮早退。主机合法枪手 checkpoint 有未解锁角色临时选角入口；回厅未解锁枪手回 Eevee。按旧 #1087/#1054 口径排除重报。 |
| 断线同层/跨层 | 新进程准入置 recoveryRequired；journal 校验身份、epoch、slot。跨层先装旧库存再让正常加载执行入层回调；同层在世界恢复就绪后装 journal。completion 根据权威 CoopLife 决定倒地/复活，不把重新加入一概当免费复活。跨 Ark 现有单次重置、鼠层路线字段沿现役入口；本轮未发现足够确定的新缺陷，不等同完整恢复验收。 |
| HostCheckpoint 继续 | 层间屏障采集玩家、原生统计/运行模式；继续时重发 epoch、恢复原生玩家和目标层。主机继续仅回到合法楼层检查点，不保证中层战斗或协程断点；保持原边界。 |
| Clone | 全灭只选连接且非恢复中的等待者，选中者消耗一件，所有在场者原生准备；checkpoint 等 clonePreparationPending 清除。journal bit4 的同层死亡资格恢复已由 #1085 修复，completion 保同层/同死亡轮次，不重报。 |
| 枪魂 | 已读 live、world history、同层个人恢复和在线恢复交接；现有断线前清 plan→继续 Hello 的修复仍在。没有把旧 0/4 行政关闭当作实机通过，也未重报无本人结果永等/重复复活/ghost shader 等已修问题。 |
| 猪/圣骑士垃圾骑士英雄复活 | CoopLife 指定被授权牺牲者，运行真实 HandleDeath_CR，完成后提交生命并解除团队暂停。自动超时保内存、显式重连清 routine；旧专题已登记中途进程退出无完整协程断点保证。不能仅凭 journal 缺 bit8 再报同一问题。 |

## 已读范围与未验边界

实际读取重点方法及调用邻域：

- `src/EtgMultiplayerSession.cs`：收包分流、slot/recovery 标志、断线/离会、维护、描述符广播。
- `EtgMultiplayerRestart.cs` 全文；`EtgMultiplayerLifecycle.cs` 的 hook、死亡/全灭、生命阶段、复活、换层与会话重置；`EtgMultiplayerHeroSacrifice.cs`、`EtgMultiplayerClone.cs`、`EtgMultiplayerGunslingerRelay.cs` 全文。
- `EtgMultiplayerReconnect.cs` 的 save-slot、选角、持久化、跨层准备、Tick、握手与重连；`RecoveryJournal` 的数据模型/捕获/恢复入口；`RecoveryState` 的库存捕获/应用；`RecoveryCommit` 的实际事务提交和库存/世界恢复顺序；`RecoveryCompletion` 的生命处理/发布/握手完成。
- `HostContinuation` 的检查点结束/继续/选角/主客恢复/Tick；`HostCheckpointState` 的玩家和原生上下文捕获、宿主编码/解码；`CheckpointTransfer` 的屏障准入/准备/采集/释放。
- `GunSoulReset` 全文；`GunSoulRecovery` 的捕获、外观/生命恢复与个人复活；`GunSoulWorldRecovery` 的断线接管、世界请求/回放推进、在线结果落地。未逐行核完所有私人魂堆/篝火资源创建实现。
- `Identity` 准入重连、`FoyerLobby` 开局/回厅状态机、`TeamEntry`、`SessionLeave`、`SteamRecovery`；`Floors` 的描述符接收、Clone/恢复衔接和跟随加载；`BossRushFloors` 目标加载器。
- `Menu` 的暂停重开与 continue-host 入口；`Mod` 的主循环调度/StartSession/原生离会；`Combat` 的会话清理。`Scoreboard` 只读终局所有权和 checkpoint 结束/回厅相关接缝；`DeathSummary` 只读 hook 安装、`TeamSettlement` 只读出口，不审显示内部。
- 原版 `decompiled`：AmmonomiconDeathPageController 按钮注册及两个完整出口协程、PauseMenuController 重开协程、GameUIRoot 付费确认、GameManager 延迟重开/QuickRestart/PostQuickStartCR/LoadCharacterSelect/ClearActiveGameData、PlayerController Clone、Foyer 恢复选角创建。

去重输入：`docs/current/multiplayer-flow-audit-20261115.md`、`player-death-audit-20261117.md`，#1072/#1085/#1054 与枪魂1117/1118证据的相关段落；Gitea 最新 5 提交、39 个开放 Issue（单页不足 50）、3 个里程碑，以及 #1009/#1134/#1072 正文和全部评论。未开展全项目 Issue 重新验收。

两项新发现都只以当前源码和原版调用顺序为依据。未执行 Harmony 安装、Unity 协程、实际币扣减、网络接包、真实断线/重启、Steam、同机多进程或四端测试；也没有验证胜利生产者、隐藏层资格、像素显示或完整路线。主代理之后修复胜利页交接时应重新核对 R1 的可达性；R2 的主机暂停路径独立存在。本报告不把“未再发现可靠问题”写成相关模块无缺陷。
