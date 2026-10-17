# W1 紫色枪巫四弹 — 审核后修正合同（#53/#54/#55/#56）

日期：2026-10-17。基线：`batch-int` @ `ceb0bfe`（已确认候选）。
驱动：`tests/RealPlayPurpleWizardInstance.cs`（1000 行）。

独立 Opus 审核（5 名验证者，均实际读了代码）返回 19 条发现。下面逐条给出裁决与处置。
**凡标注「接受」的都必须改；标注「驳回」的不改，并在回执里写明驳回理由。**

---

## 一、接受的缺陷与改法

### F1（high）客户端必然假失败 —— `if (kept.Count == 0)`（约 708 行）

`purpleWizardRuns` 只在 `PurpleWizardRound` 里被填充，而 `PurpleWizardRound` 只在 `role == "A"`
分支里被调用。于是 B 侧进 `ValidatePurpleWizard` 时 `kept.Count` 恒为 0，直接
`PurpleWizardHarnessFailure` 并 `return`，**永远到不了 715 行的 B 侧专用分支**。

**改法**：把 `if (kept.Count == 0)` 的整体提前返回，改成只对 A 侧生效；
B 侧走自己的分支。

- B 侧要断言的仍然是：客户端没有自己再执行一次随机原版 root
  （`purpleWizardSources.Count == 0 && purpleWizardShots.Count == 0`）。
- B 侧不再要求本地 `kept > 0`（它本来就不该有本地 run）。
- 上面那行 `PurpleWizardCheck(kept.Count > 0, ...)` 同样必须按角色区分：
  A 侧要求 `kept > 0`，B 侧不要求。

### F2（high）Motion 断言整体早一个 tick —— 采样是在 `DoTick` 之后递增过的 `Tick`

已核过引擎源码，链是：

- `Bullet.FrameUpdate()` → `DoTick()`
- `DoTick()`：先 `m_tasks[i].Tick(...)`（推进脚本），**然后** `Tick++`
- `Bullet.Task.Tick`：`m_wait > 0` 时 `m_wait--` 直接返回；`Wait(60)` 返回 60，
  故 `m_wait = 60 - 1 = 59`
- `PurpleWizardAfterTick` 是 `DoTick` 的 **postfix**，读到的是已经 `++` 过的值

所以：脚本在 `Tick == 61` 那一次 `DoTick` 里恢复执行并设置 `Speed = 7f`，
而 postfix 采样到的 `speed == 7` 的首个样本其 `tick` 就是 **61**。采样 tick 60 时
速度仍是 1（0.5 / 2 / -1 / -2 角色的初始速度）。`Wait(60)` 恰好是 60 个空转 tick，
不是 60 个样本。

**改法**：所有「等待 60 tick 之后」的断言，采样点从 60 改为 **61**；
「等待之前」的断言从 59 改为 **60**。具体：

| 位置 | 现在 | 改成 |
| --- | --- | --- |
| Knight | `PurpleWizardAt(shot, 59)` 断言 speed 1 | `PurpleWizardAt(shot, 60)` |
| Knight | `PurpleWizardAt(shot, 60)` 断言 speed 7 | `PurpleWizardAt(shot, 61)` |
| Knight | 转向窗口 `if (b.tick < 61) continue;` | `if (b.tick < 62) continue;` |
| Knight | `PurpleWizardMinOffsetError(shot, 61, 120)` | `(shot, 62, 120)` |
| Mage | `PurpleWizardAt(shot, 60)` 断言 speed 2 | `PurpleWizardAt(shot, 61)` |
| Bard | `PurpleWizardAt(shot, 60)` 断言 speed 7 | `PurpleWizardAt(shot, 61)` |
| Rogue | `PurpleWizardAt(shot, 60)` 两处断言 | `PurpleWizardAt(shot, 61)` |

并把注释里「post-tick 读的是已递增的 Tick，所以第 60 个样本就是等待结束那一刻」这类
**错误说法删掉**，改写成上面这条正确链（引用 `Bullet.cs` 的 `DoTick` 与 `Task.Tick`）。

### F3（medium）`sawFull` 把「允许的最大转向」当成「必须发生的最小转向」

原文 `turnSpeed = (int)Mathf.Lerp(...)` 传给 `ChangeDirection` 的是
**maxFrameDelta（上限）**，不是必须转到的角度。已经对准目标的子弹可以整段窗口都转 0°。

**改法**：
- 删掉 `sawFull` 这条断言（`turn speed climbs back toward 3 inside the ramp window`）。
- `sawRamp` 同样是把上限当成实际发生量，**一并删掉**。
- 保留并强化的只有「不得超过当时上限」这一条。
- 改完后 `sawRamp` / `sawFull` 两个变量若不再使用，删除声明，避免 CS0219 类噪音。

### F4（medium）bard 的 `+1f` 放宽是凭空发明

`PurpleWizardCheck(turn <= cap + 1f + .01f, ...)`：在弹跳后最初的 0 上限平台上，
原版禁止任何转向，而 `+1f` 会放过 1° 的转向。

**改法**：去掉 `+1f`，只留浮点容差 `.01f`。若害怕弹跳落在两个采样之间，
用**缩短被断言窗口**来处理（例如从 `b.tick >= first + 2` 起），**不许放宽上限**。

### F5（medium）bard 的 `teleports == 0` 被 `return` 跳过

`if (shot.bounces == 0) { ...; return; }` 会把后面那条与弹跳无关的
`PurpleWizardCheck(shot.teleports == 0, ...)` 一起跳过。

**改法**：把 `teleports == 0` 这条**提到** `bounces == 0` 提前返回之前执行。
（bard 不该有 TeleportProjModifier 驱动，这条任何情况下都要跑。）

### F6（medium）`speed 7 after the third child` 没有和第三个子发的 tick 比较

现在只找任意一个 speed≈7 的样本，可能在第三个子发之前就已经加速。

**改法**：原版是 `shotsFired == 3 && cooldown > 0` 再倒计时 60 才 `Speed = 7f`，即
第三个子发之后还要再等 60 个循环。断言改成：
`speed7Sample.tick >= thirdChild.tick + 60` 并且
`speed7Sample.tick <= thirdChild.tick + 60 + 2`（2 tick 容差）。
`thirdChild.tick` 取 `balls[balls.Count - 1].tick`（子发的 tick 直接读自
`parent.bullet.Tick`，不是墙钟）。

### F7（medium）mage 子发间隔 `<= 2` 容差是发明的

`Math.Abs((balls[i].tick - balls[i-1].tick) - 60) <= 2`。

**改法**：tick 直接读自 `parent.bullet.Tick`，没有采样误差，间隔应当**恰好 60**。
改成 `== 60`。若担心循环里的 off-by-one，最多允许 **1**，并在注释里写明为什么。

### F8（medium）knight 的「偏移归零」断言其实是「航向误差 ≤3°」

原版在距离 < `|offset|*2` 时把**横向偏移**归零，方向随之变为指向玩家；
`KnightBullet` 每 tick 最多转 3°，**残留航向误差可以大于 3°**，尤其玩家移动时。

**改法**：
- `PurpleWizardCheck(Math.Abs(nearest.aimError) <= 3f + .01f, "offset cancels close to the player")`
  这条断言**删除**——它发明了原版没有的保证。
- 真正可观测、且原版确实蕴含的是：**该样本上的 `offsetError` 幅值变小**
  （`offsetError` 按原版 `OffsetAimDirection` 的横向偏移项计算，距离 < 3 时横向项为 0）。
  改成断言：存在 `playerDistance < 3` 的样本，且该样本 `Math.Abs(sample.offsetError)`
  不大于 `playerDistance >= 3` 样本中的最小值（即横向偏移确实取消了）。
- 若该轮根本没有 `playerDistance < 3` 的样本，**记为未覆盖**（`purpleWizardUncovered`），
  不要静默跳过。

同样处理 `tracking` 那条：`PurpleWizardMinOffsetError(shot, 62, 120) <= 3f + .01f`
在注释里已被误述为「direction tracks the offset aim line」，请把文案改成
**「实际航向与 offset 目标航向的偏差在一个转向周期内收敛到 ≤3°」**，并保留数值断言
（这条是可达的：上限 3°/tick 意味着误差单调收敛）。若认为仍不可靠，改为
**记录实测最大值但不判失败**，并在回执里说明。

### F9（medium）`worstTurn <= 3f` 可能在一处比较都没发生时算通过

`worstTurn` 初值 0；若 `b.tick >= 阈值` 的样本一个都没有，循环不执行，断言仍通过。

**改法**：先统计参与比较的样本对数 `turnPairs`；`turnPairs == 0` 时把这条记为
**未覆盖**（不要记 pass）。`turnPairs > 0` 时才断言 `worstTurn <= 3f + .01f`。

### F10（medium）Performance 的 32 种子耗尽没进 FAIL_HARNESS

`if (kept == 0)` 只在完全没保留到目标角色时报 harness；`0 < kept < wanted`
时静默继续，后面只要求「至少一条 run」。

**改法**：循环结束后改成

```
if (kept < wanted)
    PurpleWizardHarnessFailure("only " + kept + " of " + wanted
        + " requested complete volleys contained " + PurpleWizardBranch
        + " within " + seedRound + " seeds; the seeds and fired branches are in the evidence");
```

并把「Performance 跑请求数量的完整齐射」这条注释与实现对正。

### F11（medium）`endTick` 不能区分「原版自己 Vanish」与碰撞/DieInAir

`Vanish()` 是 `BulletManager.DestroyBullet(this, ...)`，`HandleBulletDestruction`
的 `DestroyType` 就是 `DieInAir`；`endTick` 由 `OnDestruction` 也会写入。
所以 rogue 的「寿命钳制」断言可能被一次碰撞结束蒙混过去。

**改法**：
- 现在 `termination` 字段已被两个钩子写入（`script_vanish` / `native_termination:<DestroyType>`）。
  `script_vanish` 不可信（它和 DieInAir 是同一条路径），**不要再据它区分**。
- rogue 的寿命钳制断言加条件：该发必须以 `native_termination:DieInAir` 结束
  （即走的是自己的 Vanish / 空中消散，而不是 `HitRigidbody` / `HitTile`）。
  若以碰撞结束，这条记为**未覆盖**并写明原因，不要判假通过。

### F12（medium）rogue 的 `lastTeleportTick + 80`

**驳回后半、接受前半。** 审核举的反例（tick 100 与 150 两次瞬移、220 结束）
不成立：每次瞬移 `OnTeleport` 都会把 `m_clampLifetime` 置回 `true`，
`Top` 循环下一次迭代就重新 `lifetime = min(lifetime, i + 80)`。
所以以 `lastTeleportTick` 为基准是**对的**。

**接受的**：这条断言没有要求「以原版自己的 Vanish 结束」。按 F11 的处理加
`DieInAir` 条件即可，`+ 80 + 2` 保持不动。

### F13（medium）边界未覆盖不能阻止整体判过

knight 无 <3 距离样本、bard 无弹跳、rogue 无瞬移时，只是 `Log(...)` 然后 `return`，
`purpleWizardPassed` 仍可能为 true。

**改法**：新增字段 `private bool purpleWizardUncovered;` 与
`private readonly List<string> purpleWizardUncoveredItems = new List<string>();`
在每处「记未覆盖」的地方置位并记录条目名。写入证据时新增
`"uncovered"` 数组与 `"uncoveredCount"`。
`purpleWizardPassed` **不因未覆盖而变 false**（未覆盖不等于失败），
但输出 JSON 必须带上 `uncovered` 列表，让审核者一眼看到哪些边界没被观测。
`purpleWizardHarnessFailed` 也不因此置位。

### F14（medium）`worldId != 0` 检查只在 A 侧 —— 但 B 侧才是读映射的那一侧

`ValidatePurpleWizard` 里 `if (role == "A") PurpleWizardCheck(shot.worldId != 0, ...)`。
B 侧靠 `worldId` 读映射，worldId 为 0 时应当在 **B 侧**报警。

**改法**：改成角色无关：`PurpleWizardCheck(shot.worldId != 0, "native world id assigned" + tag);`
两边都保留（A 侧自己是发布方，也应有非零 id）。

### F15（low）Evidence 的 `boundary` 文案

现有文案说「Motion 只重实现了原版 `OffsetAimDirection`/`HasLostTarget` 用于打分」——
这句仍然成立，保留。但要在同一段里补一句：**「复刻仅用于打分，从不驱动」**，
避免读者误以为驱动参与了飞行。

---

## 二、驳回的缺陷（不改，回执里写明理由）

- **D19 / F12 后半（rogue 以 lastTeleportTick 为基准）**：如上，每次瞬移都会重新
  clamp，反例不成立。
- **「`kept` 计数只测 `targetPresent`，被丢弃的 run 没过三发完整性检查」**：
  被丢弃的 run 不参与任何断言，其证据仍整轮写入 JSON，属**如实记录**，不是缺陷。

## 三、必须在回执里如实写出的未覆盖/限制

1. `PhysicsEngine.PixelToUnit` 与 `Offset.GetPosition` 未纳入审核允许读的文件集，
   审核判 mage 像素偏移「unverifiable」。二者我已自查：`PixelToUnit(p) = p / 16f`
   （`PhysicsEngine.cs:3242`）。回执里注明这一条的来源是我自查，不是独立审核。
2. `Bullet.Fire` 的 prefix/postfix 记发射者的方式是**单槽、非可重入**的：
   `PurpleWizardAfterFire` 直接置 `null` 而不恢复外层父节点。对**本原版**无害
   （mage 子发是普通 `Bullet`，`Top()` 返回 null，不会再发射），
   但这是一个明确限制，必须写进回执。
3. `CreateInstance` / `Script` 基类 / 时间缩放访问器不在审核文件集内，
   「`InitState` 之后到 `RandomizeArray` 之间无其它 `UnityEngine.Random` 消费者」
   这一条仍是未独立确认的；回执里保留这句话。

## 四、改完必须做的验证（开发期，不替代实机）

1. `build/purple-wizard-compile.ps1` → `CSC_EXIT=0`。
2. 四个 `test_purple_wizard_*_options.ps1` 全绿。
3. **新增的固定断言要能被证伪**：把 F2 改后的采样点、F6 的 `thirdChild + 60`、
   F7 的 `== 60`、F9 的 `turnPairs` 计数，各写一条**离线自检**（在读文件的基础上做文本/结构断言），
   确保实现里真的出现了新写法、旧写法已消失。把这几条加进对应分支的
   `test_purple_wizard_<branch>_options.ps1`。
4. 改完重新提交（新提交，不 amend），并**重新出一份身份回执**。

## 五、提交后

本轮的票**仍是「正在接线 / 未执行」**，不得记通过。审核结论落进
`docs/current/purple-wizard-implementation-20261017.md`，然后才进入实机（一次一张）。
