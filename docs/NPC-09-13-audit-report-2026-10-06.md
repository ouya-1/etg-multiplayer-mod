# GOAL.md NPC-09…NPC-13 审计报告

Date: 2026-10-06 ｜ Scope: `GOAL.md:428–451` ｜ Method: 只读追踪 `src/`(209 .cs) + `decompiled/` + `docs/`，逐条 `file:line` 核对。**未部署正式插件、未改产品。**

来源追踪：NPC-09 `docs/NPC-09_rescue_breach_meta_trace_2026-10-06.md`；NPC-10 `solutionSpace/NPC-10-mode-services-trace.md`；NPC-11 `docs/NPC-11_本地商店购买与恢复追踪_2026-10-06.md`；NPC-12 `docs/NPC-12-save-button-trace-2026-10-06.md`；NPC-13 `build/npc-main-review-20261003/NPC-13-trace.md`。

---

## 1. 结论总表

| ID | 标题（GOAL 行） | 现状判定 | 关键证据 | 可关闭? |
|----|----------------|---------|---------|--------|
| **NPC-09** | 救援/Breach 元服务（Ox and Cadence, Goopton, Trorc, Old Red, Doug, Bowler）`GOAL.md:428–431` | 🔴 **无专用实现**；四个必需面（世界救援状态／本机永久救援与商店阶段／霸权币扣款／实际解锁通知）**全部 NO CODE**；无 Breach NPC 救援入口 | `src/EtgMultiplayerLifecycle.cs:21`(RescueDuration=3f 仅玩家复活)；`src/EtgMultiplayerNpcInteraction.cs:190`(本机 SetFlag 收据)；`src/EtgMultiplayerCurrency.cs:469/596/632`(HC 被排除)；`src/EtgMultiplayerFoyerLobby.cs:897`(Breach 原生) | ❌ |
| **NPC-10** | Bowler/Sorceress/Tonic/Daisuke 模式 `GOAL.md:433–437` | 🟡 **仅检查点捕获，无会话内模式提交/确认** | `src/EtgMultiplayerHostCheckpointState.cs:289–290`(mode/turbo/rainbow 单份捕获)；`src/EtgMultiplayerHostContinuation.cs:274,282–283`(仅主机续局恢复)；`src/EtgMultiplayerProtocol.cs:538–559`(无模式消息) | ❌ |
| **NPC-11** | 本地商店购买/钥匙支付/恢复一致性 `GOAL.md:438–442` | 🟡 **已有通用钱包差分+0.5s 快照；无商店专用 hook** | `src/EtgMultiplayerCurrency.cs:2142–2153`(钱包差分→PersistClientRecovery)；`src/EtgMultiplayerReconnect.cs:411–416,232`(0.5s)；`PurchaseItem`/`AttemptToSteal`/`keyPrice`/`MetaShop` grep=0 | ❌ |
| **NPC-12** | Save Button 中途保存/离开/继续 `GOAL.md:443–447` | 🔴 **src 未拦截原生 midgame 内容流**；仅把原生离场当会话离开 + 自建主机检查点续局 | `decompiled/GameManager.cs:1559,1574,1606`；`decompiled/ElevatorDepartureController.cs:250`；`src/EtgMultiplayerHostContinuation.cs:133`(自建续局，独立于原生存档) | ❌ |
| **NPC-13** | NPC 视觉/离场/名册覆盖 34 行 `GOAL.md:448–451` | 🔴 **视觉/离场半完全未实现**；无逐行代码归属 | 无 `NpcVisual/Pose/Sprite/Animation/Departure/Roster` 模块；`TalkDoerLite` 仅 5 文件；`roster-verification.json` etgRows=34 | ❌ |

**判定规则**：GOAL.md 2026-10-06 记 83 项、10 关闭、73 开放；NPC-09…13 均不在已关闭清单内，本审计确认保持开放（`GOAL.md:428,433,438,443,448` 全为 `- [ ]`）。

---

## 2. 逐条明细

### NPC-09 — 救援 / Breach 元服务（`GOAL.md:428–431`）

要求把四件事分开：**世界救援状态 / 本机永久救援·商店阶段 / 霸权币扣款 / 实际解锁**（`GOAL.md:430`），且**不广播写入其它玩家存档**。

| 必需面 | 状态 | 证据 |
|--------|------|------|
| 世界 NPC 救援状态 | **NO CODE** — src 中所有 `rescue` 均指**倒地玩家复活** | `src/EtgMultiplayerLifecycle.cs:21`(RescueDuration=3f)、`:773`(AcceptRescuePulse)、`:807`(CancelRescueChannel)；`src/EtgMultiplayerCheckpointTransfer.cs:260,292` |
| 本机永久救援/商店阶段 | **NO CODE** — 无按玩家的 NPC 救援/商店阶段；唯一 per-player 收据是给物一次性回执 | `src/EtgMultiplayerNpcInteraction.cs:19`(NpcGiverReceipt)、`:34` |
| 霸权币扣款 | **NO CODE（有意保持原生）** — HC 明确排除队伍账 | `src/EtgMultiplayerCurrency.cs:469`(注释)、`:485`、`:596`(`if (__instance.IsMetaCurrency) return true;`)、`:632`；`src/EtgMultiplayerWorldLoot.cs:529/656` |
| 实际解锁通知 | **NO CODE** — 无解锁/NPC 通知路径 | 仅本机 `GameStatsManager.Instance.SetFlag(giver.flagToSetOnAcquisition, true)` `src/EtgMultiplayerNpcInteraction.cs:190` |
| Breach NPC 救援入口 | **NO CODE** — Breach 原生拥有 | `src/EtgMultiplayerFoyerLobby.cs:897,899` |
| 部分存在的通用管线 | 🟡 有守护式服务入口 + TalkDoer 会话准入 | `src/EtgMultiplayerNpcInteraction.cs:31,34,64–69`；`src/EtgMultiplayerNpcTalkAdmission.cs:25` |

裁定对照：D29 全 NPC 服务开放 `docs/4p-sync-and-rulings-master-2026-09-19.md:253`；D32 HC 各机独立 `:256`；D33 解锁各机独立 `:257`；元存档列表含 "Cell rescues / Breach NPC positions" `:2263`；HC 解锁费用 Ox/Cadence 682、Doug 852、Goopton 146、Trorc 124 `:2289`。名册分类 L/Q `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:87,91,101–103,107`。

### NPC-10 — Bowler/Sorceress/Tonic/Daisuke 模式（`GOAL.md:433–437`）

| 项目 | 是否同步 | 证据 |
|------|---------|------|
| 模式选择 | ❌ 不同步（仅主机检查点捕获一次） | `src/EtgMultiplayerHostCheckpointState.cs:289–290`；`src/EtgMultiplayerHostContinuation.cs:274,282–283`；`src/EtgMultiplayerProtocol.cs:538–559`(0x04/0x05/0x0E 均无 mode 字段) |
| 模式费用(Hegemony) | ❌ 各机独立（符合 D32/R-16） | `src/EtgMultiplayerCurrency.cs:469`；`src/EtgMultiplayerWorldLoot.cs:529,656` |
| 启动状态(seed/floor) | ✅ 主机权威 | `src/EtgMultiplayerMod.cs:2800–2845`(StartSession 铸造 hostSeed/epoch/InitializeForRunWithSeed)；`src/EtgMultiplayerSession.cs:948–1008`(仅采纳 seed/epoch) |
| 退出恢复 | ⚠️ 仅主机续局 | `src/EtgMultiplayerHostContinuation.cs:270–284`(ApplyCheckpointNativeContext) |
| 永久前置条件 | ❌ 各机独立 | D33 `docs/4p-sync-and-rulings-master-2026-09-19.md:257` |
| Challenge 修饰符 | ❌ 仅 per-player 标志 | `src/EtgMultiplayerRecoveryState.cs:86,115,416`(ChallengeManager.ChallengeModeType) |
| Rainbow 对奖励 | ❌ 未同步（仅日志） | `src/EtgMultiplayerLayoutBarrier.cs:381–382` |
| debug 强制 Turbo | ⚠️ 仅调试开关 | `src/EtgMultiplayerMod.cs:962,2907–2909` |

无 `Bowler`/`Sorceress`/`Daisuke`/`Tonic` 命名代码；无 mode 提交/确认/拒绝/取消 packet。差距：会话模式提交/确认、启动状态随会话同步、客户端独立退出恢复、per-player 永久前置验收入口——全部缺失。

### NPC-11 — 本地商店购买/钥匙支付/恢复（`GOAL.md:438–442`）

GOAL 对"已有"的措辞准确：**已有通用本地钱包差分 + 0.5s 快照**；对"实现"（分支原子性、钥匙/霸权币、偷窃/愤怒副作用）尚未落地。

| GOAL 子句 | 现状 | 证据 |
|-----------|------|------|
| 本地钱包变化监测 | ✅ 已有 | `src/EtgMultiplayerCurrency.cs:2142–2153`(读钱包 :2147，比对 :2148–2149，PersistClientRecovery :2152) |
| 0.5s 恢复快照 | ✅ 已有 | `src/EtgMultiplayerReconnect.cs:411–416`(timer)、`:232`(def) |
| `pickedUp→给物→扣费→PurchaseItem` 失败原子性 | ❌ 未实现 | `PurchaseItem` grep=0；仅门禁前缀 `src/EtgMultiplayerNpcInteraction.cs:34,41,64–69` |
| 币支付 | ✅ 原生本地 | `decompiled/ShopItemController.cs:550/578` |
| 钥匙支付一致性 | ⚠️ 原生本地，无专用处理/断言 | `decompiled/ShopItemController.cs:510/582`；钥匙消费仅存在于门锁 `src/EtgMultiplayerDoorLock.cs:428–430` |
| 霸权币(META_CURRENCY) | ⚠️ 原生本地 | `decompiled/ShopItemController.cs:625–670` |
| 偷窃/愤怒副作用 | ❌ 未覆盖（仅愤怒状态进主机检查点存档） | `AttemptToSteal/ShouldSteal/NotifySteal` grep=0；`src/EtgMultiplayerHostCheckpointState.cs:292,325–328,357` |
| 断线重连余额一致(D37) | ⚠️ 理论成立，未实机验证 | `src/EtgMultiplayerRecoveryState.cs:89–90`(捕获 keys/currency)、`:448`(恢复 currency) |

原生商店 = 单进程本地扣款 + 本地库存 + 本地愤怒/偷窃（`decompiled/ShopItemController.cs:471` Interact、`:506/510` 检查、`:550/578/582` 扣款、`:572` pickedUp、`:587/591` PurchaseItem、`:490–498/592–609` 偷窃副作用、`:614–616` 正常购买）。D37：`docs/4p-sync-and-rulings-master-2026-09-19.md:261`、详解 `:289–320`（`:317–320` ⚠️ 需补写盘时机覆盖纯本地消费）。

**行号漂移更正**：D37 文档 `RecoveryState.cs:76/:307` → 实际 **`:90/:448`**；`Currency.cs` 反引用 → 实际 **`:2142–2153`**；`Reconnect.cs:409` → 实际 **`:411–416`**（def `:232` 命中）；`RecoveryJournal.cs:196` → 实际 **`:197`**（inventory `:205`）。`ShopItemController.cs:471/506/550/578` **精确命中**。

### NPC-12 — Save Button 中途保存/离开/继续（`GOAL.md:443–447`）

原生 midgame 存档面完整存在，但 **`src/` 未拦截原生 midgame 保存/继续内容流**（`grep SaveButton/MidGameSave` 于 src 仅 7 处，全为 item 序列化或注释，无 DoMidgameSave/VerifyAndLoadMidgameSave 的 patch）。

| 环节 | 现状 | 证据 |
|------|------|------|
| 原生存档触发 | 原生 | `decompiled/GameManager.cs:1559`(DoMidgameSave)、`:1574`(VerifyAndLoadMidgameSave)、`:1606`(DelayedLoadMidgameSave)、`:1660`(GeneratePlayersFromMidGameSave) |
| Save Button | 原生 | `decompiled/ElevatorDepartureController.cs:250`(DoMidgameSave)、`:252`(DelayedLoadCharacterSelect)、`:317` |
| Continue | 原生 | `decompiled/MainMenuFoyerController.cs:226`(ContinuePressedDevice)、`:229–242` |
| 存储/删除 | 原生 | `decompiled/SaveManager.cs:190`(DeleteCurrentSlotMidGameSave)；`decompiled/PauseMenuController.cs:559` |
| 参与者确认/合法保存点/继续恢复会话 | ❌ 未实现 | 无 NPC-12 专用文档（docs grep 'NPC-12' 无命中） |
| mod 处理 | 只读侦测原生离场 + 自建主机检查点续局（**独立于原生存档**） | `src/EtgMultiplayerMod.cs:1738–1790`(F.130 原生离场侦测)、`:5911–5974`(TickNativeSessionExit)；`src/EtgMultiplayerHostContinuation.cs:30,133,270–284` |
| SAFE-01 边界 | 原生存储隔离未证，仍阻断实机 | `docs/NPC联机缺口与Wiki主复核_2026-10-03.md:31,116`；`GOAL.md:189–201` |

### NPC-13 — NPC 视觉/离场/名册覆盖（`GOAL.md:448–451`）

| 子面 | 状态 | 证据 |
|------|------|------|
| 视觉/姿态/朝向/精灵/动画模块 | **NO CODE** | 无 `NpcVisual/Pose/Orientation/Sprite/Animation` 模块 |
| 离场/Departure | **NO CODE** | 无 Departure 模块（`RescueDuration` 等仅玩家） |
| TalkDoerLite 接触面 | 🟡 仅 5 文件 | `src/EtgMultiplayerNpcConversationLocks.cs:58–61,158,175,187`；`NpcTalkAdmission.cs:27–37,41,133`；`NpcResponses.cs:16–20,143–146`；`NpcTradeAdmission.cs:96–99`；`NpcTradeNetwork.cs:89–95,115–124` |
| 名册覆盖 | 34 行已核 | `roster-verification.json`：allRows=56, **etgRows=34**, etgUniqueNames=34, etgNameLinks=32（Old Man, Circle Knight and Square Knight 无链接）, sectionCounts 31+3 |
| 逐行代码归属 | ❌ 无 | 无逐行实现映射；Rat→VIS-21 `GOAL.md:349–352`、Mimic→VIS-19 `GOAL.md:339–342`、Cryolift→VIS-23 `GOAL.md:360–363` 属 VIS，不属 NPC-13 |

名册按 NPC-01..12 归类；纯对话/外观类：Drunkard、Gunknights、Circle Knight and Square Knight、Union Mimic Chest；战斗路径(B)：Resourceful Rat、Blockner、Ser Manuel、Frifle、Gunsling King。

---

## 3. 可运行脚本

前置：PowerShell 7 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`，工作目录 `multiplayer_mod`。**不部署正式插件。**

```powershell
# --- 3.1 只读构建校验（期望 BUILD-OK NOT-DEPLOYED，产物 build/EtgMultiplayerMod.dll）---
cd G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
.\build_and_run.ps1 -BuildOnly

# --- 3.2 源码静态核验（本审计的核心断言，全部只读）---
# NPC-09: 所有 rescue 均指玩家复活（无 NPC 救援）
Select-String -Path src\*.cs -Pattern 'Rescue' | Select-Object Path,LineNumber,Line
# NPC-09/NPC-10/NPC-11: 霸权币被排除队伍账
Select-String -Path src\EtgMultiplayerCurrency.cs -Pattern 'IsMetaCurrency'
# NPC-11: 无商店专用 hook（期望 0 命中）
Select-String -Path src\*.cs -Pattern 'PurchaseItem|AttemptToSteal|keyPrice|MetaShop'
# NPC-10: 无模式消息（期望协议表内无 mode 字段）
Select-String -Path src\EtgMultiplayerProtocol.cs -Pattern '0x04|0x05|0x0E'
# NPC-12: src 未拦截原生 midgame 保存/继续
Select-String -Path src\*.cs -Pattern 'DoMidgameSave|VerifyAndLoadMidgameSave|SaveButton|ContinuePressedDevice'
# NPC-13: 无视觉/离场模块
Select-String -Path src\*.cs -Pattern 'NpcVisual|NpcPose|Departure|Sprite|Animation'

# --- 3.3 名册覆盖核验（期望 etgRows=34）---
Get-Content build\npc-main-review-20261003\roster-verification.json | ConvertFrom-Json |
  Select-Object allRows,etgRows,etgUniqueNames,etgNameLinks
```

**实机探针（可选，需隔离存档授权）**：`tests\run_real_play_probe.ps1 -FullRun`；覆盖率分析 `tests\analyze_fullrun_coverage.ps1`。注意 `docs/fullrun-coverage-report-20261005.md`：覆盖率仅 5 项窄检查，`fullAcceptancePassed=false`。现有 `tests/Npc*.cs`（16 个）覆盖交易/交枪/奖励机件（NPC-01/04/05），**不覆盖 NPC-09/10/12/13**。

---

## 4. 缺失场景（尚未被任何测试覆盖）

| ID | 缺失场景（GOAL 验收要求） | 现状 |
|----|--------------------------|------|
| NPC-09 | 各人初始解锁不同 / 多人同救一 NPC / 重复购买 / Breach 重载 / 断线重连（`GOAL.md:431`） | 无代码、无测试 |
| NPC-10 | 不同解锁·余额 / 同时选择 / 取消·拒绝 / 晚加入 / 换层·重连 / Rainbow 对奖励影响（`GOAL.md:437`） | 无 packet、无测试；Challenge 修饰符 RNG 未种子化（`docs/4p-sync-and-rulings-master-2026-09-19.md:~796`） |
| NPC-11 | 非枪 Pickup 被拦 / 枪直接入库 / 满物品栏 / 钥匙不足 / 购买中崩溃·重连 / 原件身份（`GOAL.md:441`） | 无原子性 hook、无断言 |
| NPC-12 | 参与者确认 / 合法保存点 / 离开继续 / 会话·物品·任务恢复 / 取消·写盘失败·部分端断线·重复继续·换槽（`GOAL.md:445–446`） | 完全未覆盖 |
| NPC-13 | 34 行逐行视觉/离场/名册覆盖（`GOAL.md:450`） | 视觉/离场半未实现，无逐行归属 |

---

## 5. 行号漂移汇总（供文档更正）

| 文档引用 | 实际位置 | 状态 |
|----------|---------|------|
| `Currency.cs:2103` | `src/EtgMultiplayerCurrency.cs:2142–2153` | 漂移 +40 |
| `Reconnect.cs:409` | `src/EtgMultiplayerReconnect.cs:411–416` | 漂移 +6 |
| `Reconnect.cs:232` | `src/EtgMultiplayerReconnect.cs:232` | ✅ 命中 |
| `RecoveryJournal.cs:196` | `src/EtgMultiplayerRecoveryJournal.cs:197` | 漂移 +1 |
| `RecoveryState.cs:76`(捕获) | `src/EtgMultiplayerRecoveryState.cs:90` | 漂移 +14 |
| `RecoveryState.cs:307`(恢复) | `src/EtgMultiplayerRecoveryState.cs:448` | 漂移 +141 |
| `Income.cs:280` | `src/EtgMultiplayerIncome.cs:280` | ✅ 命中 |
| `ShopItemController.cs:471/506/550/578` | `decompiled/ShopItemController.cs:471/506/550/578` | ✅ 全部命中 |
