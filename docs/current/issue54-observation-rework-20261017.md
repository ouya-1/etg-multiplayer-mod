# #54 观测缺口复核与修正轮次（2026-10-17）

本文件只记录**验证轮次与修正**，不是通过回执。原生结果仍未产生，不得读作通过。

## 票面两条待补条件

#54 票面「原生主路径」要求 `观察三次原生开火、枪口偏移、fire动画及后续提速，核父子ID和实际命中`。
记录 `purple-wizard-mage-emitter.json` 原为 `wired_not_run`，其中 **fire动画** 与 **实际命中** 两项在本轮之前没有观测。

## 验证轮次

### 第 1 轮（对 blob `07e032b6…`，包含 4 个死字段）

三条独立 Opus 复核，全部 `refuted`：

| 镜头 | 结论 | 要点 |
| --- | --- | --- |
| V-fire-animation | 未确立（非源级反证） | 12 tick 间隔本身**成立**（`decompiled/Brave.BulletScript/Bullet.cs:259` 先跑 task、`:266` 才 `Tick++`，故脚本内调用的前缀读到的就是脚本读到的值）；但动画器映射保留旧归属 |
| V-hit-both-peers | 成立反证 | `hit.role` 记的是**本端 A/B**，不是弹体分支，他角色命中可冒充 mage；命中列表跨轮次全局，无重置 |
| V-no-weakening | 成立反证 | `Projectile.HandleDamage` 可在 `decompiled/Projectile.cs:2385-2387` 因无敌帧提前返回，方法入口**不是**伤害落地 |

同一轮 checker 另发现 4 个新增字段 `hostHitCount/clientHitCount/hostHitTick/clientHitTick/hostHitDamage/clientHitDamage` 从未被赋值（CS0649）。已删除——它们是我早期「按 shot 归属」设计的残留，保留会让读者以为那是证据。

### 第 2 轮（对 blob `274a14be…`）

修正后仍三条 `refuted`：

1. **顺序缺陷（blocking）**：两个钩子都装成 postfix。而原版在 `decompiled/Projectile.cs:2429` 是**在 `HandleDamage` 内部**调用 `ApplyDamage`，所以 `ApplyDamage` 的后缀先于 `HandleDamage` 的后缀执行 —— 正常的同步命中永远匹配不到自己刚建的 latch，反而在轮末被计入 `hitNotApplied` 并让 wrapper 抛错。
2. **只按 HealthHaver 匹配 + 2 帧窗口（blocking）**：任何两帧内对该玩家 HealthHaver 的其它伤害都能消耗旧 latch；且 `ApplyDamage` 收到的是**请求值**，不是真正落地的值（`ApplyDamageDirectional` 会因 `PreventAllDamage`/`IsGhost`/`isFirstFrame`/`!IsVulnerable` 提前返回，或被护甲吃掉）。
3. **客户端分支是猜的（material）**：`PurpleWizardBranchOfProjectile` 在 B 端回落到「本端请求角色」，而注释声称「驱动断言该端只有这一个分支」——该断言**并不存在**（`:1576` 只断言 B 不执行本地 root 脚本）。

## 本轮修正

### 实际命中：改成「血量真的下降」

- `Projectile.HandleDamage` 钩子由 postfix 改为 **prefix**，在原版体内 `ApplyDamage` 之前建立 latch，并记下 `healthHaver.GetCurrentHealth()`。
- `HealthHaver.ApplyDamage` 后缀取同一 HealthHaver 的 latch，比较调用返回后的血量：**只有真的下降了才记命中**，记的是真实下降量，同时发布 `requestedDamage` 与弹体自身 `configuredDamage`。
- 删掉 2 帧窗口：比较就在本次调用返回时取，后面的伤害既不能抽干 latch，也不会被记到本弹体头上。
- 原版主动拒绝（无敌帧、护甲、尸体）**计 `hitNotApplied` 但不判失败**——那是原版正确行为（本 volley 自己的多发弹体可能连续撞在短暂无敌上），而「真的掉血」这一条已经保证拒绝不能冒充命中。

### 分支归属

- `PurpleWizardHit` 拆成 `branch`（弹体的 story 分支）与 `peer`（观测端 A/B），二者不再混用；并加 `round`。
- 断言要求 `branch == "mage" && peer == 本端 && round == 本轮`，再加 `PurpleWizardHitIsMagicReplica` 做身份绑定：权威端比对本轮 mage 弹体/子体的 prefab 伤害；客户端比对该 worldId 是否真的出现在它收到的复制体表里（客户端不保留 shot 记录，因此这是它唯一诚实的绑定）。
- 修掉那句不成立的注释：不再声称驱动断言了 B 端的分支集合。

### 动画器归属

- 映射改为**逐 tick 重绑**（`p.purpleWizardMageAnimators[mageAnimator] = shot`），不再保留首个归属 —— 产品会池化复用弹体（`CreateRemoteProjectile` 走 `SpawnManager`，`ignoresPools=false`）。

### 记录

- `purple-wizard-mage-emitter.json` 的 `native_status_detail` 重写为本轮真正实现的机制（`Play(string)` 前缀、逐 tick 重绑、`ApplyDamage` 落地点、按分支而非按端归类、`hitUnbound`/`hitNotApplied` 均发布）；`notes` 保持「尚未重跑」。
- `native_status` / `native_entry.status` 仍为 `wired_not_run`，`close_eligible` 未变，**不声称任何原生通过**。

## 当前状态

- 身份：`w54-obs` worktree，detached at `6503c650bae0a7b676911400e85a98e724490867`。
- 三个文件纯 LF，`src/` 零改动，独立编译 `EXITCODE 0`，四套 options 全绿（mage 38 / knight 36 / bard 34 / rogue 34，0 失败）。
- **第 3 轮复核仍在进行**；在它给出结论之前，本票不提交、不跑原生、不判通过。

## 未覆盖项（如实记录）

- `collisionAndDamageUnmodified` / `nativeEffectsUnmodified` 在 8 个兄弟驱动里都是字面量 `true`，不构成「特效/伤害未被改动」的观测。改它要同时对 8 个驱动负责，不在单票范围，本票只如实标注。
- 客户端是否真会吃到一发 mage 命中，取决于两端玩家位置是否在复制端完全一致；夹具只对齐出生点、不对齐玩家的运动。

## 停止条件：静态复核对拉已达上限（如实记录）

三轮独立 Opus 复核，逐轮统计**未能排除的反证类别数**：

| 轮次 | 反证类别 | 状态 |
| --- | --- | --- |
| R1 | (a) 按端而非按分支归类 (b) 以 HandleDamage 入口为落地 (c) 动画器旧归属 (d) 命中列表跨轮全局 | 4 类 |
| R2 | (a) 客户端分支回落 (b) **新增**两个 postfix 的顺序缺陷 (c) 仅按 HealthHaver 匹配 (d) 2 帧窗口 (e) 记录的是请求值 | 4 类，且 (b)(c)(d) 是更难的新子类 |
| R3 | (a) 客户端分支（改由跨端 id 连结，待复核）(b) **新增**重入与超上限血量修复 (c) 零命中场景未确立 | 1 类确实关闭（postfix 顺序，复核方明确确认已修），另 2 类为新开 |

按「连续两轮无进展即停」的纪律：R2→R3 之间**确有一类严格关闭**（顺序缺陷），但每轮深度复核都会打开同等数量的新层面（R2 的窗口/请求值，R3 的重入/血量修复/零命中）。第 4 轮若继续，预计仍在同一条链上打转，且这已经属于用户明确禁止的「更严密的分析」。

**决定：停止继续加码静态论证，冻结当前候选，转入原生执行取证。**
理由不是「静态已充分」——它**不**充分；而是：这类「观察是否可能误判」的问题，在原生样本上才能判定是否真的发生（重叠 volley 是否真出现、重入是否真触发、客户端是否真吃到命中）。继续纯读源码无法给出用户要的结论。

## 冻结身份（本轮结束时的候选）

- worktree：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\.claude\worktrees\w54-obs`，detached `6503c650bae0a7b676911400e85a98e724490867`
- `tests/RealPlayPurpleWizardInstance.cs` blob `9466e0c61d2e12141238451846964deff0c50a08`（453+/12-）
- `tests/test_purple_wizard_mage_native.ps1` blob `e2609b82e451989b2812939d4572d2d4fe097c98`（58+/0-）
- `tests/projectile-instances/purple-wizard-mage-emitter.json` blob `52c211366256d91dd288c93f2bd43c2807ee6f36`
- 三文件纯 LF，`src/` 零改动，独立编译 `EXITCODE 0`，四套 options 全绿（mage 38 / knight 36 / bard 34 / rogue 34，0 失败）

## 下一轮该做什么

在该冻结身份上跑 **Motion** 与 **Performance**（同一身份、独立 build 子目录、同时只跑一个实机）：

1. 先看 `hitReentrantCalls` / `hitUnlatched`：若为 0，R3 的重入担忧在真实样本上未发生；若非 0，说明它真的会触发。
2. 先看 `hitNotApplied` 与两端是否各有 branch=mage 的命中：若客户端恒无命中，则「两端都要求命中」这条 wrapper 条件本身不成立，应改成如实记录未覆盖，而不是判产品失败。
3. 若 `Groups 2` 下确实出现重叠 volley，再看动画器归属是否误判。

这三条都是**运行时才能回答**的问题，不是再读一遍源码能回答的。

## 原生执行结果（两轮，均 Motion）

### 第 1 轮 — `build/native54-motion-154945`

- 被测身份：head `91b2d7f`，产品 `F4E2130E…`；`issueClosureEligible=False`
- 观察结果：A 侧命中 id 4、11（真 mage_fireball 子弹，0.5/0.5）；**B 侧命中 id 15、26 被报成 `branch=mage`，而主机记录这两颗是 knight**。
- 结论：客户端分支标签是伪造的 —— 驱动在无法归属时回退到「请求的分支」。这正是上面第 2 条问题在真实样本上的答案：不是「客户端恒无命中」，而是「客户端会把自己的猜测当成事实」。

### 第 2 轮 — `build/native54-motion-155358`

- 修复 `91b2d7f`：无法归属即报 `unattributed`，不再套用请求分支；命中校验抽成 `PurpleWizardValidateMageHits` 并在客户端也执行。
- 观察结果（`F4E2130E…`）：B 侧命中只剩 id 1、2，都是 `unattributed`；wrapper 用主机 mage id 集 `2,4,5,11` 做跨端 join，**id 1（knight，spriteId 193）被正确排除，id 2 通过**。B 侧 `uncovered=0`、帧丢弃 0、p95 18.3ms / p99 23.7ms。
- 但同时暴露我自己写的 bug：A 侧真实命中的是 id 4、11（`hostChildIds` 内），而 `PurpleWizardHitBelongsToCurrentRound` 只在父弹 `run.shots` 里找 id，于是两次真实命中被判成「本次齐射没有命中」，A 侧多出 1 条 uncovered。
- 修复 `a976548`：归属查询一并检查 `PurpleWizardChild.worldId`。产品重建为 `353520F5…`（304 源文件、63 PNG、17 引用、`retained=yes`）。

### 两轮共同确认的运行时事实

- `hitReentrantCalls=0`、`hitUnlatched=0`：第 3 轮担心的重入在真实样本上**没有**发生，该担忧可以放下。
- `hitNotApplied` 非零确实会发生（第 1 轮 B 侧 1 次）：原版在无敌帧内合法丢弃自方子弹，因此「被拒绝」绝不能判失败 —— 现有 wrapper 只计数、不失败，是对的。
- 跨端 id join 是唯一能把客户端命中绑到 mage 分支的机制；**不能**用客户端自报的分支。

### 交叉核验

两名独立执行者分别把 knight wrapper 的强制块移植到 bard / rogue wrapper，产物与集成分支逐字节相同（`diff` exit 0，两份均 `48+/3-`）。这是一次有效的一致性核对，不是新增验收条件。
