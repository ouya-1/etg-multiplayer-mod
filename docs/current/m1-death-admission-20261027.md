# M1 复核更正：手动死亡白名单不是「扩一次名单」（2026-10-27）

base = `origin/main` @ `bfe04f3c`（M4 已入）；lane = `etgm-m1`。
本文**更正** `docs/current/boss-research-merge-20261027.md` 的 M1 行。

## 1. 原归并表把 M1 写成「21 张票共享、合并后 1 次改动」，这是错的

归并表按「文本里出现 `HasManualDeathShow` / 白名单」归并，这是**主题词命中**，不是机制可合并。
实际逐个审查候选控制器的 `OnBossDeath` 之后，结论是：

> **没有任何一个候选是 `safe`（可以走现有通用反射重放）。**

## 2. 逐控制器审查（读 decompiled 的完整协程体）

14 个候选来自 33 份调研中出现的 `*DeathController`。
4 个 agent 因上游 API 错误失败（AdvancedDraGun / BossStatue / Lich / ResourcefulRat），
其 `manualDeathHandling=false` 是**默认填充，不可信**；已用 grep 独立复核。

| 控制器 | `ManualDeathHandling = true` | 审查结论 |
| --- | --- | --- |
| AdvancedDraGunDeathController | 有（:23） | agent 失败，**未审查** |
| AgunimDeathController | 有（:8） | **unsafe**：`OnBossDeath` 在 :22/:24 **重复自启同一协程两次**；协程里 `DeathAnimationComplete` 绕过 `ManualDeathHandling` 直接调 `FinalizeDeath`，链到 `HandleRewards` 的 `SetFlag`/`SetCharacterSpecificFlag`/`RegisterStatChange`、16 格 `Dungeon.data.fallingPrevented` 写、玩家 `IsTalking` 锁（`:312` 的 `while(IsTalking)` 客机上永不推进） |
| BossDoorMimicDeathController | **无**（全文件 0 次） | 进不了 `HasManualDeathShow`。且它根本不是死亡演出器，只调 `PhantomDoorBlocker.Unseal()` |
| BossFinalConvictDeathController | **无** | 进不了名单；入口只转发到 `ConvictPastController.OnBossKilled`（写 KILLED_PAST 等） |
| BossFinalGuideDeathController | 有（:8） | **needs-special-replay**：自身只演死亡动画，末行 `:61` 调 `GuidePastController.OnBossKilled` 把整个 Past 结局搬到客机 |
| BossFinalMarineDeathController | 有（:22） | **unsafe**：`:81` `plmc.OnBossKilled` 写 KILLED_PAST/BOSSKILLED_SOLDIER_PAST + 传送 + credits |
| BossFinalRobotDeathController | **无** | 进不了名单；同样转发到 `RobotPastController.OnBossKilled` |
| BossFinalRogueDeathController | 有（:24） | **unsafe**：`:68` 给本端所有玩家永久 `SetInputOverride("past")`（该链上无 `UnlockConversation` 可解），`:133` 写 KILLED_PAST |
| BossStatueDeathController | 有（:36） | agent 失败，**未审查** |
| DraGunDeathController | 有（:32） | **needs-special-replay**：`:121` 解引用副本必为 null 的 `ParentRoom` ⇒ NRE；`:82` 输入锁永不解除；五处 `SetFlag` |
| LichDeathController | 有（:62） | agent 失败，**未审查** |
| MegalichDeathController | 有（:48，**在 LateStart 里**） | **needs-special-replay**：已被 M4 拒绝 |
| MetalGearRatDeathController | 有（:19） | **needs-special-replay**：`PreventShooting`、`WarpToPoint` 瞬移、实例化整个拳击小游戏并接管相机/输入 |
| ResourcefulRatDeathController | 有（:8） | agent 失败，**未审查** |

## 3. 三个独立的结构性问题（不是同一个缺陷）

### 3.1 `OnBossDeath` 返回 `void`、协程内部自启

绝大多数候选的入口是 `private void OnBossDeath(Vector2 dir)`，方法体里
`GameManager.Instance.StartCoroutine(...)` 自启协程。
⇒ 通用反射**拿不到 IEnumerator**，`ReplayBossDeathShow` 的 `actor.StartCoroutine(result)` 永远不会执行，
`WatchBossDeathShow` 的 6 秒看门狗也**管不住**那条跑在持久 `GameManager` 上的协程。

这是比「副作用」更基础的问题：**通用重放根本没有控制那条协程的能力**。

### 3.2 `DeathAnimationComplete` 绕过 `ManualDeathHandling`

`ManualDeathHandling` 只在 `HealthHaver.Die`（`decompiled/HealthHaver.cs:885`）里 return。
而 `AgunimDeathController.cs:37` 等处直接调 `DeathAnimationComplete(null, null)`
⇒ `FinalizeDeath` ⇒ `AIActor.Die` ⇒ `ForceDeath` ⇒ `HandleRewards`。
**在客机上这会写本地存档统计**（`ENEMIES_KILLED`、`FlagToSetOnDeath`、图鉴计数、
`FloorCleared` 的 `TIMES_CLEARED_*` 与成就）。

### 3.3 `ManualDeathHandling = true` 也未必够

`MegalichDeathController` 的赋值在 `LateStart`（`:48`），而 `LateStart` 由
`Dungeon.StartCoroutine` 驱动（`:26`），`:46` 还可能在 Infinilich 副本缺失时 NRE。
所以「复制了 prefab 就一定有 `ManualDeathHandling`」这个前提在副本上不成立。

## 4. 更正后的 M1

| 原归并表 | 更正 |
| --- | --- |
| M1 = 手动死亡白名单，21 票共享，合并后 1 次改动 | **M1 不能作为一次改动**。候选里 `safe` = 0；`needs-special-replay` = 4；`unsafe` = 6；未审查 = 4 |
| 「扩名单即可」 | 必须**逐 Boss 写专用重放分支**（Meduzi/Gunon 范式），或明确拒绝。每次扩名单前必须审 `OnBossDeath` 的完整协程体 |

## 5. 对后续排期的影响

- **M4 的拒绝路径必须保留并扩展**：`unsafe` 那 6 个即使将来加名单，也绝不能走通用反射。
- **M1 的「1 次」预算不成立**。真实工作量是「每个 Boss 一条专用分支 + 各自的验收」。
- 4 个未审查的候选（AdvancedDraGun / BossStatue / Lich / ResourcefulRat）在审完之前**不进名单**。

## 6. 边界

本文是静态审查结论，未跑原生。
agent 结论已用 grep 独立复核 `ManualDeathHandling` 一项；其余副作用描述来自逐控制器审查，
行号见 `local/_research/` 与审查记录，落地时逐条再核。
