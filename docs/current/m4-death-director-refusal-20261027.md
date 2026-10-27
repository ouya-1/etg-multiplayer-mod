# M4：客机副本不进入「同时承担下一阶段导演」的死亡控制器（2026-10-27）

关联：#98（Megalich 二阶段）、#102（R&G 阿古尼姆 Helicopter）、#332 父票；
归并表 `docs/current/boss-research-merge-20261027.md` 的 M4 条目。
base = `origin/main` @ `88d799bb`；lane = `etgm-m4`，分支 `feature/boss-m4-death-replay-safe`。

## 1. 为什么是 M1 之前的前置

归并把「手动死亡白名单 `HasManualDeathShow`」列为 M1（21 张票共享）。
但 `ReplayBossDeathShow` 的通用入口是**按方法名反射调用**
（`src/EtgMultiplayerBossDeath.cs:126-158` 原位置，本轮在其前加守卫）。
只要 `OnBossDeath` 里还顺手跑了下一阶段导演，把该 Boss 加进名单就等于
**把本端玩家交给 Boss 的导演**。必须先有拒绝路径，M1 才能扩名单。

## 2. 两条原生证据（不是推测）

### 2.1 Helicopter
`decompiled/HelicopterDeathController.cs`：
- `OnBossDeath`（:29-33）起 `HandleBossDeath`，它把三条协程交给 **GameManager**（:40-42）。
- `HandleBigExplosionsCR`（:61-104）末尾 `Dungeon.StartCoroutine(HandleFlightPitfall())`（:101）。
- `HandleFlightPitfall`（:106-133）：
  - 对 `GameManager.Instance.AllPlayers` 逐个设 `playerController.LevelToLoadOnPitfall = "tt_forge"`；
  - 随后 `while (!Dungeon.IsGenerating && !IsLoadingLevel)` 循环里，对 `IsFlying && !IsGhost`
    且站在 `BOSS` 房 `CellType.PIT` 上的玩家调 `ForceFall()`。

**在客机上这就是本机玩家**：副本以反射进入 `OnBossDeath`，受害者是本端玩家，不是主机玩家。

### 2.2 Megalich
`decompiled/MegalichDeathController.cs`：
- `OnBossDeath`（:63-71）起 `OnDeathExplosionsCR` + `OnDeathCR`。
- `OnDeathCR`（:104-170）在表现等待之后执行：`ChallengeManager.Instance.ForceStop()`、
  `MegalichIntroDoer.ModifyCamera(false)` / `BlockPitTiles(false)`、
  给 `AllPlayers` 全部 `SetInputOverride("lich transition")`、取 `m_infinilich`、
  查 `LichRoom03` 并把玩家搬过去。

这是 **P2→P3 的转场导演**，不是死亡演出。

## 3. 本次改动（43 行新增，0 行删除）

`src/EtgMultiplayerBossDeath.cs`：
- 在通用反射循环**之前**加 `DeathDirectorUnsafeOnReplica(controller.GetType().Name)` 守卫；
- 命中即 `RefuseBossDeathDirector`：计数 `bossDeathDirectorRefusals`、打一条带原因日志、
  `RetireBossBody(..., MissingEntry)` 回收副本（**不留下永久冻结的尸体**）；
- `DeathDirectorUnsafeOnReplica` 只认两个名字：`HelicopterDeathController` / `MegalichDeathController`。

## 4. 为什么没有改成「换成纯表现协程」（明确记录的取舍）

中途试过反射改调 `OnDeathExplosionsCR` / `HandleLittleExplosionsCR`。放弃的原因：
- `OnDeathExplosionsCR` 读 `base.specRigidbody.HitboxPixelCollider`（`MegalichDeathController.cs:75`），
  副本的这个组件可能已被原生链销毁，替换只会换一种崩溃/冻结方式；
- `HandleLittleExplosionsCR` / `HandleBigExplosionsCR` 依赖私有 `m_isDestroyed`
  （`HelicopterDeathController.cs:18`），该字段只有 `HandleBigExplosionsCR` 自己末尾才置位，
  只跑一条会在「等销毁」处空转；
- 用「替换协程」冒充通过，比诚实回收更危险。

所以本次是**拒绝 + 回收**，不是替代演出。

## 5. 实际影响（必须写明，不能藏）

`HelicopterDeathController` **本来就在白名单里**（`src/EtgMultiplayerBossDeath.cs:41`）。
因此本次守卫在直升机上是**实际生效的行为变更**：

| | 改动前 | 改动后 |
| --- | --- | --- |
| 客机直升机死亡 | 反射进入 `OnBossDeath`，连本端玩家状态一起被改 | **拒绝进入，直接回收副本**，客机**没有**直升机死亡演出 |

`MegalichDeathController` 不在名单里，本次只是**预防**未来误加。

**#102 因此不是「本票修复」，而是「确认并阻断一个正在发生的副作用」。**
直升机死亡演出需要一条专用分支（照 `ReplayMeduziDeathShow` / `ReplayGunonDeathShow` 的范式），
那是后续 #102 的实现工作，本次不做。

## 6. 离线证据

| 项 | 结果 |
| --- | --- |
| `tests/test_boss_death_director_refusal.ps1` | **PASS，19 项** |
| 变异负控 1：删掉守卫调用 | `FAIL refusal not wired into ReplayBossDeathShow`（被捕获） |
| 变异负控 2：判据恒 false | `FAIL Helicopter not refused`（被捕获） |
| 变异负控 3：拒绝但不回收尸体 | `FAIL refusal does not reclaim the body`（被捕获） |
| `tools/build_review_candidate.ps1 -RetainCandidate` | **PASS**，`sources=363`，候选 `D730F542EF0058D1635A5A0D1EBD79B3EF1631121826A511370A0F25D95AA6F1` |

守卫具体断言：拒绝谓词存在、两个名字都被拒、**守卫在反射循环之前**、
拒绝会回收尸体并计数、没有把 `OnDeathExplosionsCR`/`HandleFlightPitfall` 当作替代重放、
反射循环内没有把这两个名字特判回通用路径。

## 7. 验收边界

- **本轮没有跑原生双端**。静态门 + 编译 + 3 条变异负控，不是实机证据。
- 不声明任何 Boss 表现通过。#102/#98 都保持 open。
- 音频转 #334。
