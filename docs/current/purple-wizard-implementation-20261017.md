# W1 紫色枪巫四弹 — 实现与接线回执（#53/#54/#55/#56）

日期：2026-10-17。候选工作树 `etgm-batch-int`（分支 `batch-int`）。
**本文件记录的是「实现 + 编译 + 离线接线」这一层，不是原生结果。四张票都还没有实机跑过，不得读作通过。**

## 一、交付物（全部已落地）

| 文件 | 说明 |
| --- | --- |
| `tests/RealPlayPurpleWizardInstance.cs` | 新驱动，四票共用骨架、各票独立判定 |
| `tests/test_purple_wizard_{knight,mage,bard,rogue}_native.ps1` | 4 个原生包装 |
| `tests/test_purple_wizard_{knight,mage,bard,rogue}_options.ps1` | 4 个离线接线测试 |
| `tests/projectile-instances/purple-wizard-{knight,mage-emitter,bard-bounce,rogue-teleport}.json` | 4 个实例记录 |
| `docs/current/projectile-inventory.json` | +4 条（7 → 11） |
| `tests/RealPlayProbe.cs` | 仅加 1 处 `Install` + 1 个分派分支 |
| `tests/RealPlayProjectileInstanceArena.cs` | 仅加 4 个常量 + 4 行 `MatchesInstance` |
| `tests/run_real_play_probe.ps1` | 仅加 2 处准入名单 + 2 处编译源表 |

## 二、关键设计（与合同一致）

1. **不自编轨迹**：弹体全部由真实 `WizardPurpleHomingShots1` 经真实 `AIBulletBank` 产生；驱动里
   **没有** `new KnightBullet()` / `new MageBullet()` / `new BardBullet()` / `new RogueBullet()`，
   也不自己调 `Fire`。离线测试会机械核这一点。
2. **重取种子，不裁剪**：每轮都是一整次原版三发，用 `UnityEngine.Random.InitState(seed)` 换流，
   目标角色不在这一轮就整轮丢弃换下一个种子，上限 32 轮。**从不删、不重排、不降权其余角色。**
3. **bank 不许猜**：`WizardPurpleHomingShots1` 在 `decompiled/` 零引用者，因此开机后扫
   `EnemyDatabase.Instance.Entries`，只收同时具备 `knight`/`mage`/`bard`/`rogue` 四键且
   `BulletObject` 非空的 prefab。多命中取 `entry.name` 字典序最小者，其余只登记。
   **0 命中 = `FAIL_HARNESS`，票保持 open，不判产品失败。**
4. **`mage_fireball` 归属**：子发不带 `RootTransform`（`Fire` 只对 `Script` 复制），
   因此在 `Bullet.Fire(Offset,Direction,Speed,Bullet)` 上加 prefix/postfix 记住真实发射者，
   子发按那个 parent 归档；像素偏移由 `(child.Position - parent.Position) * 16` 得到
   （`PhysicsEngine.PixelToUnit` 是除以 16）。
5. **`FAIL_HARNESS` 不混入通过/失败**：用 `InstanceFatal(false, "FAIL_HARNESS", …)`（该辅助在
   `ok==true` 时是空操作，必须传 `false`）。

## 三、开发期验证（不是原生）

| 项 | 结果 |
| --- | --- |
| 探针整体编译（与 `run_real_play_probe.ps1` 同一 csc 源表与引用） | `CSC_EXIT=0` |
| `test_purple_wizard_knight_options.ps1` | 29 检查 / 0 失败 / 未启动游戏 |
| `test_purple_wizard_mage_options.ps1` | 29 检查 / 0 失败 / 未启动游戏 |
| `test_purple_wizard_bard_options.ps1` | 29 检查 / 0 失败 / 未启动游戏 |
| `test_purple_wizard_rogue_options.ps1` | 29 检查 / 0 失败 / 未启动游戏 |

编译回执目录：`build/purple-wizard-compile/`（csc 原始输出在 `csc-raw.txt`）。
离线结果：`build/pw-opt-{knight,mage,bard,rogue}/result.json`。这些都是工作树本地、未入库。

## 四、四票的独立验收点（原生要取的原始量）

| 票 | 实例 id | 原生必须取得 |
| ---: | --- | --- |
| #53 | `purple-wizard-knight` | 60 等待；Speed 1→7；每 tick ≤3°；追踪 `horizontalOffset=1.5`；靠近玩家 <3 单位时偏移归零 |
| #54 | `purple-wizard-mage-emitter` | 本体 Speed 2→7；`ShotCooldown=60`；3 枚 `mage_fireball` 间隔 ≈60 tick；每枚像素偏移 (±5,12) |
| #55 | `purple-wizard-bard-bounce` | `BounceProjModifier` 存在且订阅；弹跳后 60 tick 内转向 0→3 渐变 |
| #56 | `purple-wizard-rogue-teleport` | `TeleportProjModifier` 出生禁用 / 60 tick 后启用；瞬移后寿命钳到 `i+80` |

## 四之二、独立审核结果（2026-10-17，Opus 5.5 × 5）

第一次派出的审核（5 份）与第二次尝试合计 10 份全部 `BLOCKED`/`unverifiable`，
原因不是代码，而是没有 checker 出具的身份回执。补出回执
（`build/pw-review-receipt-tip.md`：18/18 交付物 blob 在 `db00eca` 与 `ceb0bfe` 逐字节一致、
工作树干净、无游离文件）后，5 名验证者**全部实际读了代码**，返回 19 条发现。

| 严重度 | 条数 | 处置 |
| --- | ---: | --- |
| high | 6 | 接受（其中 3 条是同一处的重复报告） |
| medium | 11 | 接受 10、驳回 1 |
| low | 2 | 接受 1、驳回 1 |

**采纳的关键缺陷**（逐条裁决见 `purple-wizard-review-fixes-20261017.md`）：

1. **客户端必然假失败**：`purpleWizardRuns` 只在 A 侧被填充，B 侧进
   `ValidatePurpleWizard` 时 `kept.Count` 恒为 0，会在到达 B 侧专用检查前就
   `FAIL_HARNESS`。
2. **Motion 断言整体早一个 tick**：`DoTick` 先推进脚本再 `Tick++`，而采样是
   `DoTick` 的 postfix，所以「等待 60 tick 之后」的首个样本是 **61** 不是 60。
   这条会**把正确的原版行为判成失败**，四条分支全中。
3. **把「上限」当「必须发生」**：bard 的 `turnSpeed` 是 `maxFrameDelta`（上限），
   驱动却用 `sawFull` 断言必须转到 ≥2°，会让擦边弹跳的正确飞行失败。
4. **凭空发明的容差**：bard 的 `+1f` 会在 0 上限平台上放过 1° 转向；
   mage 子发间隔 `<=2` 是发明（tick 直读，应恰好 60）。
5. **knight 的「偏移归零」被写成「航向误差 ≤3°」**：原版只取消横向偏移，
   航向每 tick 最多转 3°、残留误差可以更大。
6. **F10**：Performance 的 32 种子耗尽在 `0 < kept < wanted` 时不报 harness。
7. **F11**：`script_vanish` 与 `DieInAir` 是同一条路径，`endTick` 分不清
   「原版自己 Vanish」与碰撞结束。
8. **F13**：未覆盖的边界只是 `Log`，不阻止整体判过，证据里也没有 `uncovered` 列表。

**驳回 1 条**：审核称 rogue 以 `lastTeleportTick + 80` 为基准是错的，举「tick 100 与
150 两次瞬移、220 结束」为例。该反例不成立 —— 每次瞬移 `OnTeleport` 都会把
`m_clampLifetime` 置回 true，`Top` 下一次迭代重新 `lifetime = min(lifetime, i + 80)`。

**审核自己判 `unverifiable`、需在回执里如实保留的限制**：

- `PhysicsEngine.PixelToUnit` 与 `Offset.GetPosition` 不在审核允许读的文件集内，
  mage 像素偏移的尺度未获独立确认（`PixelToUnit(p) = p/16f` 见
  `decompiled/PhysicsEngine.cs:3242`，**这一条是我自查，不是独立审核**）。
- `Bullet.Fire` 的 prefix/postfix 记发射者是**单槽、非可重入**的；对本原版无害
  （mage 子发不会再发射），但属明确限制。
- 「`InitState` 之后到 `RandomizeArray` 之间无其它 `UnityEngine.Random` 消费者」
  仍未获独立确认。
- 审核未执行任何编译、测试或实机。

## 五、明确未覆盖（原生结果出来前不得改写成别的说法）

- **原生一次都没跑**：四票的 native / performance 两轴都是 `not_run`，`close_eligible=false`。
- **种子枚举**：若 32 个种子都没出现目标角色 ⇒ `FAIL_HARNESS`，那说明 **bank 或种子不够**，
  不是产品缺陷，也不是通过。
- **无弹跳 / 无瞬移**：bard 若在 arena 内不发生真实弹跳、rogue 若不发生真实瞬移，
  对应的「弹跳后渐变」「寿命钳制」记为**未覆盖**，不造人造事件替代。
- **knight 偏移归零**：若该轮 knight 没靠近到 3 单位内，这一条记为未覆盖，不伪造接近。
- **`InitState` 是否真在 RNG 被消耗前生效**：这一点已交给独立审核核对；若审核判
  `unverifiable/refuted`，重取种子仍然成立（只是变成「多试几次」），但要在回执里如实注明。

## 六、下一步（按合同 §九 与「每 5 张一次」）

1. 独立审核结论落进本文件。
2. 冻结身份（候选提交、产品 DLL SHA256、`-ProductPath`、全新 build 子目录），**实机一次一张**。
3. 每 5 张把票号、状态、被测身份、证据指针和未覆盖项写进 `docs/current` 并同步 Gitea。
4. 之后是 W2（#61/#62/#63）、W3（#50/#51）、W4（#75/#76）、W5（#66/#67）、W6（#64/#65）、
   W7（13 张单票）。#72/#73/#74 开工前必须先核真实生成点，核不到记 `FAIL_HARNESS`。
