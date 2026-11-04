# #84 N2「身体动画」/ N5「枪口残留」：把原版 `SpinAttackBehavior` 真的驱动起来（2026-11-06）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N2 行「spin_start/spin/spin_end 已实测……；水面组合及退场未终验」
N5 行「水下/**枪口**/材质残留」——枪口那半此前一直缺证。

## 为什么这一格卡了这么久

票面 N5 那条自己写明了原因：「本夹具不驱动 `SpinAttackBehavior`，枪口 `spin_vfx`
池对象根本不产生、无从判残留」。N2 c0 的「水面组合」也卡在同一处：
不驱动转圈，就没有「转圈 + 水下」这个组合可测。

所以缺的不是判据，是**驱动**。这一轮把它补上。

## 一、原版参数（先读 prefab，不猜）

`tools/inspect_meduzi_spin.py`（本轮新增，只读 UnityPy）→
产物 `docs/current/issue84-meduzi-spin-20261106.json`：

```
Meduzi / SpinAttackBehavior
  spinBeginAnim = "spin_start"     spinAnim = "spin"      spinEndAnim = "spin_end"
  spinVfx       = "spin_vfx"       ShootPoint = 10
  BulletScript  = MeduziSpinFire1
  SpawnMuzzleVfx = False           VfxMidDelay = 0.1
  PreventConcurrentAttacks = False
```

**`SpawnMuzzleVfx = False` 是这轮最关键的一个读数**，它改变了这一格的问法：
`SpinAttackBehavior.cs:98-115` 的中段枪口池 spawn **整段被这个开关门住**，
于是「转圈中段每隔 0.1 s 再 spawn 一堆枪口对象」在原版**本来就不发生**。
能遗留的只有 `spinVfx`（`PlayVfx`→`StopVfx`）——这也是产品 N2 那格
「实际池对象 1/3→0」测的就是它。

同一产物还给出逻辑名到真实剪辑名的映射：

```
spin_start → spin_charge     spin_end → spin_out     death → die
```

（与 `docs/current/boss-presentation-native-sync-lessons-20261024.md:17` 记的
`spin_end → spin_out` 一致。这些名字是**从资源读出来的**，不是写死的字面量。）

## 二、驱动方式

新增 `spin` 阶段，插在 `stone` 与 `scream` 之间（`tests/RealPlayBossPresentationGorgun.cs`）：

```csharp
bossPresentationGorgunSpin.Init(actor.gameObject, actor, actor.aiShooter);
bossPresentationGorgunSpin.Start();
BehaviorResult started = bossPresentationGorgunSpin.Update();     // 期望 RunContinuous
while (...) {                                                     // 逐帧
    bossPresentationGorgunSpin.SetDeltaTime(Time.deltaTime);
    bossPresentationGorgunSpin.Upkeep();
    if (bossPresentationGorgunSpin.ContinuousUpdate() != Continue) break;
}
bossPresentationGorgunSpin.EndContinuousUpdate();
```

**不新写弹幕、不改参数**：`BulletScript`/三个剪辑名/`spinVfx`/`ShootPoint`
全用 prefab 原值；`MeduziSpinFire1` 的时序是它自己跑的。

`Init`/`Start` 那两行不是可选的：夹具把 `behaviorSpeculator.enabled` 关掉了
（`:2131`），所以这些 behavior 的 `Init/Start` 从来没跑过，`m_aiActor`/
`m_behaviorSpeculator` 全是默认值（null）。**第一版没写这两行，`Update()` 直接
NRE**，窗口 `native84spin2` 记的就是 `spinProblem=Update threw: Object reference
not set to an instance of an object`。夹具里 `WireBehaviors` 早就为水下/石眼做过同样的事，
我只是抄漏了。这一条保留在文里，因为它解释了那一次失败是**夹具**问题、不是产品。

## 三、读数（窗口 `native84spin2` 失败；`native84spin4-20261106-003500` 成功）

`46/46 通过`、`PASS_OFFLINE`。同一份收据里：

```
A  spinStarted=True  spinFinished=True  spinFrames=287  spinUpdateCalls=287  spinProblem=-
   spinClips = ['spin_charge', 'spin', 'spin_out', 'idle_gun']
   spin_vfx: plays=1  stops=1  liveMax=2  liveAtEnd=0  framesAfterStop=0

B  spinStarted=False（客机不跑 AI，结构使然）
   replica.clips / fightClips 都含 ['spin_charge', 'spin', 'spin_out']
```

四件事因此有了证据：

1. **身体动画完整走完**：`spin_charge → spin → spin_out → idle_gun`，
   287 帧、287 次连续更新、零问题帧。这是 N2「spin_start/spin/spin_end→恢复」
   在**当前候选**上的重取（票面原来引的是窗口 48，不是同一份候选）。
2. **转圈剪辑跨端到达**：客机副本的战斗阶段剪辑集合里有 `spin_charge/spin/spin_out`
   三个，与主机实测集合一致。产品把这三段同步过去了。
3. **枪口池对象真的产生过**：`liveMax=2`、`plays=1`——这是 N5 枪口那半此前
   **一次都没读到过**的东西（池对象以前压根不产生）。
4. **停止后零残留**：`stops=1`、`liveAtEnd=0`、`framesAfterStop=0`。
   `framesAfterStop` 是「转圈结束之后仍然活着」的帧数，为 0 就是真归零。

`liveMax=2` 而不是 1，与产品那格记的「1/3」不冲突：那是客机侧同一事件的读数，
且 `VFXPool` 可以 `All`/`SequentialGroups` 一次 spawn 多个（`VFXPool.cs:17-30`）。

## 四、新增跨端不变式（能红）

`tests/analyze_gorgun.py` 新增 `cross-peer-spin-clip`：主机收据 `spinClips` 里的
**转圈三段**，客机 `fightClips` 必须也有（`idle_gun` 是恢复态，不参与）。

剪辑名从主机收据读、**不写死字面量**——否则资源改名会被当成产品缺陷。

变异验证：

```
删掉客机 fightClips 里的 spin_out
→ FAIL_NATIVE(cross-peer-spin-clip) cycle=1
  host='spin_out' clientFight=['burst','dive','eye','idle_gun','spin','spin_charge','surface']
```

## 五、结论

| 票面 | 单元格 | 本轮结论 |
|---|---|---|
| N2 | 身体动画（c0 前半） | **闭合**：转圈三段 + 恢复完整，两端都有 |
| N5 | 附属对象（c1 枪口那半） | **闭合**：池对象 2→0，停后 0 帧残留 |
| N2 | c0 的「水面组合及退场未终验」 | **仍未闭合**，见边界 |

## 六、独立核验

五条断言全部 `confirmed`（opus，无 shell，静态读）：

1. `SpinAttackBehavior` 的中段枪口块整段在 `if (SpawnMuzzleVfx)`（`:97-115`）内，
   全文件另一个 VFX 产生路径只有 `PlayVfx(spinVfx)`（`:90`）；
2. `StopVfx(spinVfx)` 恰好两处：`:129`（脚本结束）与 `:152`（`EndContinuousUpdate`）；
3. `Init`/`Start` 在 `Update()` 之前，且夹具确实把 `behaviorSpeculator.enabled` 关掉了；
4. 采样器只读 `activeInHierarchy`，`plays/stops` 从 0↔>0 转变推导，没有 Harmony 补丁；
5. `cross-peer-spin-clip` 从收据读剪辑名（不写死字面量）、跳过 `idle_gun`、缺失判 `FAIL_NATIVE`。

它另指出两处，都已改：

- 我注释里的行号 `:2112` 写错了，实际是 `:2131`（已改）；
- `plays/stops` 是逐帧采样推导的，若 play+stop 落在两帧之间会被漏掉——
  **`plays=1` 能证明产生过，`plays=0` 不能证明从未产生**。已写进边界。

它还提了一条未跟踪的边界：转圈中途死亡时 `OnActorPreDeath` 自己不调 `StopVfx`，
正常拆解走 `BehaviorSpeculator.EndContinuousBehavior`（`:716`）→ `EndContinuousUpdate`，
但**死亡路径没有追到底**，记 unverified 而不是「不会残留」。本窗不涉及中途死亡，不影响结论。

## 边界

- **「转圈 + 水下」这个组合本轮仍然没测到。** 收据里 `stateClipFrames` 只有
  `Disappear/Gone/Reappear/None` 四个水下状态，转圈那 287 帧全在 `None` 态——
  夹具是先把水下跑完、再做转圈，两者**时序上不重叠**。要测组合得让水下状态机
  在转圈期间保持非 `None`，那是另一件事，本轮没做。
- 「退场」那半属 N5 其它单元格（血条/出口/环境已在别的窗口验过），不在本文范围。
- 客机不跑 `SpinAttackBehavior`（`spinStarted=False` 是设计），所以
  「客机自己的池对象有没有残留」**问不出**——客机的枪口对象是产品重放出来的，
  它的残留由产品那格的既有读数覆盖，不由本夹具覆盖。
- `SpawnMuzzleVfx=False` 只说明**中段间隔 spawn** 不发生；`spinVfx` 本身仍然是
  真实产生的池对象，两者别混为一谈。
- `plays/stops` 是从**逐帧采样**的池数量变化反推的：若一次 play+stop 落在两次采样之间，
  那一次就会被漏掉。所以 `plays=1` 证明「真的产生过」，而 `plays=0` 不能证明「从未产生」。
  本窗 `plays=1/stops=1/liveMax=2/liveAtEnd=0` 是正向读数，不受这条影响。
- 本轮只改夹具与分析器；**产品源码一行未动**。新增工具
  `tools/inspect_meduzi_spin.py` 与产物 `docs/current/issue84-meduzi-spin-20261106.json` 均只读。

## 清理记录

| | 占用前 → 后 |
|---|---|
| 本轮 6 个窗口（`spin1/2/3/4`、`spinc`、`spinc2`） | 约 370 MB → 1.04 MB |

`spin1`/`spin3`/`spinc`/`spinc2` 是 compile-only，整目录删除；
`spin4`（成功）与 `spin2`（NRE 反例）保留两端 `projectile-instance.json` +
`wrapper-result.json` + `gorgun-analysis.*`，各 0.52 MB。
删后重新跑 `analyze_gorgun.py` 仍判 `PASS_OFFLINE`，读数（`spinClips`、`spin_vfx` 五个计数）逐项可读。
`local/` 未动（按规则只走 `tools/prune_local.ps1`）；正式插件、游戏资源、存档配置、`.codegraph` 未触碰。
