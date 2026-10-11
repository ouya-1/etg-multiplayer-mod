# NPC-12 — Save Button 中途保存/离开/继续：实现追踪

日期：2026-10-06 · 仓库：`multiplayer_mod` · 状态：**未闭合（OPEN）**

结论：原生 Save Button 的中途保存内容流程（`DoMidgameSave` → `Continue` 恢复）在联机中**没有被 mod 接管的内容实现**。mod 只接管了它的"离开的一半"（把原生 `IsReturningToBreach` 装载当成本端离会），续局用的是 mod 自建的 host-checkpoint 链路（与原生 midgame save 无关）。参与者确认、合法存档点、离开/继续、会话与个人物品/任务恢复等 NPC-12 验收项均无对应实现。

---

## 1. GOAL 定义（GOAL.md:443-447）

- `- [ ] NPC-12/P1 Save Button中途保存、离开与继续。`
- 现状：一般重连/保存能力与按钮动画 ≠ 原生中途保存流程在多人会话闭合。
- 实现要求：在用户授权的备份/测试存档边界内补参与者确认、合法存档点、离开/继续、会话与个人物品/任务恢复、中断清理；Cryolift 表现由 VIS-23 处理。
- 验收：不同参与者阶段、取消、写入失败、部分端断线、重复继续、换槽；记录存档变化，恢复后位置/物品/任务一致；不得因显示正常而忽略持久化或备份错误。

GOAL.md 的 10-05/10-06 任务闭合清单**不含** NPC-12 ⇒ 仍为开放项。

---

## 2. 原生 Save Button 面（decompiled/ file:line）

### 2.1 核心保存/继续函数（`GameManager.cs`）

| 位置 | 说明 |
|---|---|
| `decompiled/GameManager.cs:1559` | `public static void DoMidgameSave(GlobalDungeonData.ValidTilesets tileset)` — 用 `PrimaryPlayer/SecondaryPlayer` 造 `new MidGameSaveData(Guid.NewGuid)`，`SaveManager.Save(obj, MidGameSave, …)`，置 `GameStatsManager.Instance.midGameSaveGuid`，写 stats。**这就是"保存并退出"落盘入口。** |
| `decompiled/GameManager.cs:1574` | `public static bool VerifyAndLoadMidgameSave(out MidGameSaveData midgameSave, bool checkValidity = true)` — 载入并校验 validity/guid/`recent_mgs`。 |
| `decompiled/GameManager.cs:1606` | `public void DelayedLoadMidgameSave(float delay, MidGameSaveData saveToContinue)` — 按 `levelSaved` 切 tileset → `DelayedLoadCustomLevel` / `DelayedLoadNextLevel`。 |
| `decompiled/GameManager.cs:1660` | `public void GeneratePlayersFromMidGameSave(MidGameSaveData loadedSave)` — 实例化玩家 prefab，设 `CurrentGameType`，恢复库存/stats。 |
| `decompiled/GameManager.cs:1538 / 1553 / 1570` | `InvalidateMidgameSave` / `RevalidateMidgameSave` / `HasValidMidgameSave`。 |
| `decompiled/GameManager.cs:1000` | `OnApplicationQuit` → `if (ShouldDeleteSaveOnExit) SaveManager.DeleteCurrentSlotMidGameSave();` |
| `decompiled/GameManager.cs:1199` | 装载关卡路径 → `SaveManager.DeleteCurrentSlotMidGameSave();` |

### 2.2 Save Button（层末电梯房）触发点

| 位置 | 说明 |
|---|---|
| `decompiled/ElevatorDepartureController.cs:250` | `GameManager.DoMidgameSave(nextTileset)` |
| `decompiled/ElevatorDepartureController.cs:252` | `DelayedLoadCharacterSelect(delay, unloadGameData:true, doMainMenu:true)` — 保存后回标题/选人。这条连同 250 行**就是"保存并退出"按钮**（层末 cryo 电梯）。 |
| `decompiled/ElevatorDepartureController.cs:317` | `TransitionToDepart`（下潜/下一层分支）里的 `DoMidgameSave`。 |

其它 `DoMidgameSave` 调用点：`decompiled/ArkController.cs:420,431,439`；`CrestDoorController.cs:131,137`；`HellDragZoneController.cs:136,142`；`PlayerController.cs:6113,6117`；`SecretFloorInteractableController.cs:181`；`TeleporterPrototypeItem.cs:167,173`。

### 2.3 "Continue" 按钮（回标题后继续）

| 位置 | 说明 |
|---|---|
| `decompiled/MainMenuFoyerController.cs:226` | `MidGameSaveData.ContinuePressedDevice = InputManager.ActiveDevice;` |
| `decompiled/MainMenuFoyerController.cs:229-230` | `VerifyAndLoadMidgameSave(...)` |
| `decompiled/MainMenuFoyerController.cs:237` | `GeneratePlayersFromMidGameSave(...)` |
| `decompiled/MainMenuFoyerController.cs:242` | `DelayedLoadMidgameSave(0.25f, ...)` — 即 `OnContinueGameSelected`（Continue 按钮）。 |
| `decompiled/FinalIntroSequenceManager.cs:761-776` | 同三连（VerifyAndLoad / GeneratePlayers / DelayedLoad），是开场从 Continue 续接的路径。 |

### 2.4 存档模型与存储层

| 位置 | 说明 |
|---|---|
| `decompiled/MidGameSaveData.cs:6` | `class MidGameSaveData`；字段 `levelSaved`、`savedGameType`、`playerOneData/playerTwoData(MidGamePlayerData)`、`PriorSessionStats`、`StaticShopData`、`RunData`、`midGameSaveGuid`、`invalidated`。 |
| `decompiled/MidGameSaveData.cs:43 / 44` | `public static InputDevice ContinuePressedDevice;` / `IsInitializingPlayerData`。 |
| `decompiled/MidGameSaveData.cs:51` | ctor(p1,p2,targetLevel,guid)：`p2 != null` 时 `savedGameType = COOP_2_PLAYER`。 |
| `decompiled/MidGameSaveData.cs:70 / 72` | `PriorSessionStats = MoveSessionStatsToSavedSessionStats` / `StaticShopData = GetStaticShopDataForMidGameSave`。 |
| `decompiled/MidGameSaveData.cs`（`LoadDataFromMidGameSave(p1,p2)`） | 调 `BaseShopController.LoadFromMidGameSave`、`AssignMidGameSavedSessionStats`、`BraveInput.ReassignAllControllers(ContinuePressedDevice)`；`InitializePlayerData` 恢复 guns/passives/actives/health。 |
| `decompiled/SaveManager.cs:52` | `public static SaveType MidGameSave = new SaveType;` |
| `decompiled/SaveManager.cs:190` | `public static void DeleteCurrentSlotMidGameSave(SaveSlot? overrideSaveSlot = null)`（路径拼接在 197 行）；205 `Save<T>`；305 `Load<T>`。 |
| `decompiled/BaseShopController.cs:1217 / 1227` | `GetStaticShopDataForMidGameSave()` / `LoadFromMidGameSave(MidGameStaticShopData)`。 |
| `decompiled/Dungeonator/Dungeon.cs:361-493` | midgameSave 装载钩子；`GameStatsManager.cs:279` `AssignMidGameSavedSessionStats`。 |
| `decompiled/PauseMenuController.cs:559` | `SaveManager.DeleteCurrentSlotMidGameSave()`（中途从暂停菜单原生退出，会删存档）。 |
| `decompiled/AmmonomiconDeathPageController.cs:594,642` | 同样 `DeleteCurrentSlotMidGameSave()`。 |

---

## 3. `src/` 侧对 midgame save / Continue 的处理 —— 关键发现

**没有任何 patch 命中** `GameManager.DoMidgameSave` / `VerifyAndLoadMidgameSave` / `GeneratePlayersFromMidGameSave` / `DelayedLoadMidgameSave` / `ContinuePressedDevice`（全仓 `grep` 仅命中一条注释：`src/EtgMultiplayerMod.cs:1745`，只是引用行号说明），也**没有**对 `MainMenuFoyerController.OnContinueGameSelected` 的接管。故：**mod 不拦截、不驱动原生中途保存的内容流程**。

mod 实际参与的是**离开的一半**，续局则另起一套 host-checkpoint：

| 位置 | 说明 |
|---|---|
| `src/EtgMultiplayerMod.cs:1738-1790`（F.130 注释 + `NativeBreachReturnSignal()`，1767 行） | 只读地探测 `GameManager.IsReturningToBreach` / `IsReturningToFoyerWithPlayer`，识别原生"回 Breach"装载。注释明确：中途"保存并退出"当时**没有裁定**，此处置只保证不软锁、让原生流程照跑（主机写原生 midgame save 并回 Breach，客户端回自己的 Breach 选人）；会话簿记（sessionStarted/peers/floor）**不做额外处理**，待裁定。 |
| `src/EtgMultiplayerMod.cs:~1775`（`LoadNextLevelHook`） | `breachReturn != null` 时 `return true`（放行）。**mod 从不接管保存按钮触发的装载**——主机接管会开 checkpoint 屏障、卡死四方；客户端接管会挡死原生流程。 |
| `src/EtgMultiplayerMod.cs:5911-5974` `TickNativeSessionExit()` | `GameManager.IsReturningToBreach` 时发 `MsgLeaveSession`（客户端 3 连发→主机；主机→所有已分配槽位），再置 `localSessionLeftNatively=true` **停止一切发送**（停心跳 ⇒ 让主机 `PeerTimeout=8s` 生效）。注释（5916-5937）：规格 B（用户裁定 2026-09-20）——联机中途"保存并退出"**= 离开会话**；入口含层末电梯房保存按钮 `DelayedLoadCharacterSelect`、暂停菜单原生退出、Crest 门；`IsReturningToFoyerWithPlayer`（本局结束回大厅）**不算**离开。 |
| `src/EtgMultiplayerMod.cs:5980` `TickNativeSessionExitTeardown()` | 延迟清理：不在加载中时执行 `DumpFrameSeries` / `ReleaseRecoveryProtection` / `SteamSessionTeardown` / `ResetLocalSessionState`。 |
| `src/EtgMultiplayerMod.cs:5894-5914` `ResetLocalSessionState()` | 暂停菜单退出、主机下发 leave（`HandleRemoteLeave`）、原生"保存并退出"三条路**共用**的本地清理；把 `localSessionLeftNatively=false`、`nativeSessionExitTeardownPending=false` 复位。 |
| `src/EtgMultiplayerMod.cs:1445-1446` | `Update` 里调用上两方法。 |
| `src/EtgMultiplayerMod.cs:5579`、`6018`；`src/EtgMultiplayerSession.cs:75` | 上行发送收口 `SendTo` 按 `localSessionLeftNatively` 闸停。 |
| `src/EtgMultiplayerMenu.cs:177-192 / 265-269` | 客户端分支在复位前按 M4 语义三连发 `MsgLeaveSession`。 |

**`MidGameSerialize/MidGameDeserialize` 的用途只是"物品库存序列化"，与保存流程无关**：`src/EtgMultiplayerChestCarry.cs:160-169/239-246`、`src/EtgMultiplayerPickups.cs:207`、`src/EtgMultiplayerPickupState.cs:98/280`、`src/EtgMultiplayerRecoveryState.cs:317/334/380-473`（置 `MidGameSaveData.IsInitializingPlayerData`）、`src/EtgMultiplayerHostCheckpointState.cs:39/278/292/356`（抓 `MidGameStaticShopData`）、`src/EtgMultiplayerHostContinuation.cs:281`（调 `BaseShopController.LoadFromMidGameSave`）。

---

## 4. 三个会话相关源文件

### 4.1 `src/EtgMultiplayerSessionLeave.cs`（33 行）
- `HandleRemoteLeave()`（:10）——**客户端侧处理"主机离开"**：若在主菜单则关团队房；否则 `DumpFrameSeries` → `ReleaseRecoveryProtection` → `SteamSessionTeardown("host-left")` → `ResetLocalSessionState` → 置 `linkError="Host left the multiplayer session."` → 强制解除暂停 → `GameManager.Instance.LoadMainMenu()` 并 `reopenNetworkMenuAfterLeave=true`。
- **注意：这是"主机离开"处理，不是本端 Save Button。**

### 4.2 `src/EtgMultiplayerHostContinuation.cs`（583 行）—— mod 自建的 host 中途续局（**非**原生 midgame save）
| 行 | 说明 |
|---|---|
| `:30` `InstallHostCheckpointHooks` | patch `GameStatsManager.GetFlag/GetPlayerStatValue`，使 checkpoint 生成一致。 |
| `:~62` `InitializeHostCheckpoint` | 读 `host-<id>.bin`。 |
| `:~88` `AssembleHostCheckpoint` | 组装 `HostCheckpoint`（players/stats/lives/原生上下文）。 |
| `:~110` `EndHostCheckpoint` | — |
| `:~124` `ValidateHostCheckpointAssets` | — |
| `:~133` `BeginHostContinuation` | 主机续未完成局（崩溃恢复）时调用：校验 checkpoint、发新 epoch、`RebaseNpcCheckpoint`、重置 sessions、恢复 runStats/coopLives/vitals，置 `hostResumeRequired` 令对端接收 checkpoint。 |
| `:~243` `SelectCheckpointCharacter` | 强制选人界面回到 checkpoint 角色。 |
| `:~283` `ApplyCheckpointNativeContext` | 设 `GameMode/InjectedFlowPath/RunData`，调 `BaseShopController.LoadFromMidGameSave`。 |
| `:~294` `RestoreCheckpointPlayer` | 应用恢复库存/stats。 |
| `:~318` `TickHostContinuation` | 驱动恢复后 `LoadCustomLevel(floor.scene)`。 |
| `:~340` `TickHostRestoreTransfers` | 发 `CheckpointSender` 分片（`CheckpointRestore`）。 |
| `:~352` `HandleHostRestoreChunk` | 客户端校验（id/host/epoch/floor/scene/seed/slot/layout）后 `clientHostCheckpoint=checkpoint`。 |
| `:~389` `PrepareHostContinuationForFloorLoad` | 原生换层前恢复客户端玩家库存。 |
| `:~417` `ApplyResumeFloorEntryEffects` | 复刻原生进层的 blank/reload 表现。 |

checkpoint 内容**在换层的瞬间（下一层装载前的屏障处）抓取**。

### 4.3 `src/EtgMultiplayerCheckpointTransfer.cs`（468 行）—— mod 自有 HostCheckpoint 的分片可靠传输
- `MsgCheckpoint = 0x0E`；Kinds `CheckpointPrepare/Quiet/Capture/Upload/Receipt/Release/Restore/Cancel`（:13-15）。
- `CheckpointHeaderSize=104`、`CheckpointChunkBytes=896`（:17）。
- `CheckpointReceiver`/`CheckpointSender`（:26/:39），带 SHA256 digest。
- `HostCheckpointBarrier`/`ClientCheckpointBarrier`（:51/:65）。
- `CheckpointLocalBlocked`（:74）：`recoveryRuntimeEnabled` 且存在屏障/待办时**阻止本地保存**。
- `IsCompleteCheckpointPacket`（:80）、`BuildCheckpointPacket`（:95）。
- 重传策略：单连接 Sockets 通道为 Bulk/Reliable，故仅在首轮/非 Sockets/不健康/超过 `RepeatPassIntervalSeconds` 时全量重发。

---

## 5. 文档与 SAFE-01 边界

| 位置 | 内容 |
|---|---|
| `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:31` | `\| NPC-11／12 \| 已有本地商店的购买失败／崩溃一致性；Save Button 合法保存与继续，不绕过 SAFE-01 \|` |
| `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:116` | `\| Save Button \| W/Q \| 中途存档、离开和恢复；原生存储安全门禁仍阻断实机 \|` |
| `docs/feature-completion-2026-09-22.md:155` | 电梯房保存按钮 + 元进度：`EtgMultiplayerFloors.cs`、`EtgMultiplayerCheckpointTransfer.cs`；台账 §2 `P5-17` 保存链路实测跑通，并修掉"层末电梯房保存按钮导致四端永久卡死"的软锁；元进度各机独立（D32/D33）。 |
| `docs/feature-completion-2026-09-22.md:164` | 主机检查点续局：**尚未覆盖**完整原地房间/敌人状态、快速重开后的第一层检查点。 |
| `docs/feature-completion-2026-09-22.md:167` | 保存退出（各自存各自退）：`src/EtgMultiplayerMenu.cs:177-192`，`run=20260922-155016-393`/`20260922-160201-042` VERIFIED save-exit；边界：主机从暂停菜单退出仍按既有语义解散全员。 |
| `docs/4p-sync-and-rulings-master-2026-09-19.md:748` | `Q-6 🔴 电梯房间保存按钮（层末保存并退出）——对 netcode 的保存/恢复语义关键`。 |
| `docs/4p-sync-and-rulings-master-2026-09-19.md:2261` | Save Button 语义：逐层退出保存、保存后回标题、Continue 在**下一层**以冻结过场恢复；物品/枪/掉落均保存；Rat Lair / R&G 铁栅处无；Paradox 的 Bullet Hell 裂隙处无。 |
| `docs/4p-sync-and-rulings-master-2026-09-19.md:1995` | `10. Save Button 重置双方装备 → 可刷多个起始枪`。 |

**SAFE-01 边界**：GOAL.md 3.1（≈:189-201）——`SAFE-01/P0 原生存储与启动安全`。用户已要求**停止隔离研究（stopped）**，不再作为授权实机前置；保留 ID 未勾选；**隔离未证**，不能宣称隔离通过（GOAL.md:85,118,144 重申）。历史 `real-play-20261002-112702-555` FAIL（Unity Analytics 缺失 6/新增 3）。未授权启动仍由 `NATIVE_STORAGE_ISOLATION_UNVERIFIED` 拦；显式 `-LaunchGame -UserAuthorizedLive` 走授权模式（带 backup/audit，`nativeIsolationVerified=false`）。

NPC-12 文档明确要求"Save Button 合法保存与继续**不绕过 SAFE-01**"，且"原生存储安全门禁仍阻断实机"。NPC-12 涉及的持久化/save 变更只能在用户授权的备份/测试存档边界内进行。

**文档空白**：全仓 `grep 'NPC-12'` 在 `docs/` 下无命中 ⇒ 无 NPC-12 专项实现文档。

---

## 6. 差距判定（对照 GOAL NPC-12 验收）

| 验收项 | 现状 |
|---|---|
| 参与者确认（Save Button 时其它参与者如何处置） | ❌ 无。仅本端各自 `MsgLeaveSession`/停发；无四方确认。 |
| 合法存档点 | ⚠️ 原生 `DoMidgameSave` 照跑（主机落盘原生 midgame save），mod 未定义/校验"多人合法存档点"；mod 自己的 checkpoint 抓取在换层屏障处，两者不同源。 |
| 离开 / 继续 | 离开：实现（视为离会，`TickNativeSessionExit`）。**继续（原生 Continue 恢复多人会话）**：❌ 未实现——Continue 由原生 `MainMenuFoyerController.OnContinueGameSelected` 单机恢复，mod 不参与，也不重建会话。 |
| 会话与个人物品/任务恢复 | ❌ 对原生 midgame save 路径无实现；mod 的恢复仅限自建 checkpoint（且 :164 承认未覆盖完整原地房间/敌人状态与快速重开第一层）。 |
| 中断清理 | 部分：`TickNativeSessionExitTeardown` 做了本地清理，但非"保存中断/写失败/重复继续"层面的处理。 |
| 取消 / 写入失败 / 部分端断线 / 重复继续 / 换槽 | ❌ 无针对性实现/夹具。 |
| 存档变化记录 + 位置/物品/任务恢复一致性 | ❌ 无。 |
| Cryolift 表现 | 归 VIS-23，不在此列。 |

---

## 7. 一句话交付

原生存档面（`GameManager` 四函数 + `ElevatorDepartureController:250/252` + `MainMenuFoyerController` Continue）已完整测绘；但 `src/` 中**无任何**对原生 midgame save/continue 内容流程的拦截或参与——mod 只把原生 `IsReturningToBreach` 当"离会"处理（`EtgMultiplayerMod.cs:5911-5974`，F.130），续局走自建 `EtgMultiplayerHostContinuation.cs`/`EtgMultiplayerCheckpointTransfer.cs`（`0x0E`）。因此 **NPC-12（联机会话闭合中的原生 Save Button 保存/离开/继续）仍为 OPEN**，受 SAFE-01 门禁约束，尚无参与者确认、合法存档点、Continue 恢复会话与物品/任务一致性实现。
