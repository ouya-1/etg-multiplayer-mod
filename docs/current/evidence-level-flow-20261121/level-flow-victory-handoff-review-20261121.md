# Past 权威胜利交接：独立只读反驳核验

2026-11-21；基线 `ecca6475`。仓库 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`；下列源码位置相对该目录。仅核验现有 PastScene 权威胜利 Outcome，Guide/Convict 普通重放及其它结算归主代理/另票。未改产品、反编译文件或他人修改，未运行测试/游戏，未使用 WINDOW；以下为静态结论。

启动已核 PowerShell 7.6.5、login:false、cwd/Git 根/HEAD/本地差异，读仓库规则和两个当前入口；游戏父目录及其祖先未找到 AGENTS.md。先用指定 CodeGraph 查询；其 Lifecycle 索引陈旧，依据当前磁盘源码核验。

## 1. 普通书占位：成立，无生产者先清书保证

**确定条件**：客户端本局尚未请求胜利结算，普通图鉴 `IsOpen` 或 `IsOpening` 为真；收到有效胜利 Outcome 前，没有 `PauseRaw` 或 `ClearPerLevelData` 完成旧书交接。

- `src/EtgMultiplayerLifecycle.cs:547` 只取书、开书、登记 native owner；`CoopVictoryPagePrefix`（:335）在原生方法执行前即调用 `RequestVictorySettlement(nativeVictoryPage: true)`。该方法 :498–530 设置 `victorySettlementRequested=true`、`nativeDeathPageOwnsSettlement=true`、`settlementVisible=false`，native 分支不暂停/清普通书。
- `decompiled/AmmonomiconController.cs:317` 遇开着/正在开的书直接不执行 `OpenInternal`，不会转换成 DEATH_LEFT/RIGHT；没有异常供调用方识别。后续 Outcome 进同一 helper 又在 :549 早退；冻结表仍按 native owner 隐藏自绘页（`src/EtgMultiplayerScoreboard.cs:1204`），面板键也不能重开自绘页（:1498）。因此**本局无自动补开结果页路径**，不是声称跨重开永久损坏。
- 普通菜单可在演出前打开，且不暂停世界（`src/EtgMultiplayerPersonalPause.cs:67`）；演出锁不清旧书。`EndPersonalBook` 的生产调用仅有 PauseRaw postfix（`src/EtgMultiplayerPersonalBook.cs:29`）和换层 prefix（`src/EtgMultiplayerPersonalPause.cs:209`）。现有 Outcome 接收、Apply、native settlement 均不保证先执行它们。

**反证边界**：若结算 pending 先被收到，并在 Outcome 前经过一次 `TickPastScene`，当前 custom owner 分支会清演出并 PauseRaw（`src/EtgMultiplayerPastScene.cs:652`），可能避免此问题。但 Outcome 与生命周期/结算消息没有“必先经过该 LateUpdate”的保证；同一次 Update 收到也不成立。收到 Outcome 时书已经关闭，或此前确实发生上述清书，则本风险不触发。

## 2. 清演出后移动与 ESC：成立，不能把所有终点一概而论

`TickPastScene` 在 native owner 下只清演出，不 Freeze/Pause；`ClearPastScene` 清 `PastSceneInput` 并恢复保存的 `PreventPausing`（`src/EtgMultiplayerPastScene.cs:1765`；Ark 全玩家 :1811）。原生 TimeTube 在 :97–100 加 `PreventPausing=true`/`time tube` 锁；客户端相关 director/credits 被跳过（同文件 :207、:249、:273、:572；Ark 客户端交互被 `src/EtgMultiplayerFloors.cs:396` 阻止），不保证具有该原生锁。

- **移动条件**：原先保存 `PreventPausing=false`，当前未暂停、玩家存活/可行动且无其它输入覆盖。`decompiled/PlayerController.cs:1544` 检查暂停/加载；:1676 按 `AcceptingAnyInput` 进入输入处理；:8056 读 Move；:1751 写速度。`CurrentInputState`（:908）和该链均没有“结果书已开就禁移动”的判断；END_TIMES 的 FoyerInputOnly 仍允许移动。开书、OpenDeath、DeathPage 初始化也不补暂停或玩家锁。保留其它 NoInput/override、仍有 personalPause 锁或已经 IsPaused 时，不能断言恢复移动。
- **ESC 确定窗口**：结果书正在打开，清演出后 `PreventPausing=false`、无个人菜单且未暂停。`decompiled/GameManager.cs:2671` 的 InvariantUpdate 接受 PauseAction；未暂停分支 :2752 调 Pause，不检查结果书。Mod `PersonalPausePrefix` :75 没有 native owner/settlement 门，因而 ShowPauseMenu；`decompiled/GameUIRoot.cs:2733` 设置菜单可见并 :2739 PushModal。此时 DeathPage 因 IsOpening 不处理 ESC（`decompiled/AmmonomiconDeathPageController.cs:577`），存在个人菜单抢占结果界面的路径。
- **反证**：书完全打开后，DeathPage 的同一 Update 会自行将 ESC/手柄 Cancel 送往 DoMainMenu（:579），Space/Select 送往重开（:583）。这不是屏蔽 GameManager 的输入消费；具体表现受同帧执行顺序影响，不能声称每次 ESC 都永久停在覆盖菜单。未作像素/实机判定。

## 最小建议：仅改专用客户端胜利 helper 的交接顺序

在 `OpenClientPastVictoryPage` 现有 `!IsClient || victorySettlementRequested` 早退之后：

1. `ClearPastScene();`
2. `GameManager.Instance.PauseRaw(true);`
3. 重新设置 `pastSceneApplyingControl=true`，执行原有取书/开书及 null 分支；保留 `finally` 复位和既有结算登记。

**顺序理由**：`GameManager.PreventPausing` 就是 `m_preventUnpausing`（`decompiled/GameManager.cs:756`）；PauseRaw(true) 设置它、IsPaused 和时间倍率（:2256）。先暂停再清演出会把该禁止返回标志恢复成旧值，并覆盖暂停的相机状态。先清再 PauseRaw，则现有 postfix 同步关普通书并结束个人菜单，开书前完成交接；不需要新增 Freeze、重试框架或多层校验。

**授权/重入核验**：ClearPastScene 会同时清 `pastSceneActive` 与 `pastSceneApplyingControl`（:1828），所以后者应在清理之后重置。`PastSceneOutcomePrefix` 在 active=false 时直接放行（:583）；`CoopVictoryPagePrefix` 的客户端拒绝条件是 client && active && !applying（Lifecycle :339），同样不会拒绝，并仍以 sessionStarted 注册 native settlement。现有有效 Outcome 判据在 Apply 入口 :1101，调用位置 :1284；调整 helper 内的顺序不改变上游接收判据。无需扩大到所有 Outcome，尤其不在 restart 分支暂停。

另一个支持“暂停必须在新书前”的原生细节：EndPersonalBook 虽跳过 DEATH_LEFT，但 HandoffPersonalPause 在旧 personalPauseActive 为真时会调用 HidePauseMenu；后者可能 CloseAmmonomicon（`decompiled/GameUIRoot.cs:2782`）。所以不能把“开书后补 PauseRaw”当作等价顺序。

本建议只覆盖上述客户端权威胜利交接；主机原生导演、Guide/Convict 普通重放及其它并行锁未纳入修复范围。实现由主代理完成，后续测试应独立执行，本报告不计测试通过。
