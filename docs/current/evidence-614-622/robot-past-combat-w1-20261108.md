# Robot Past 窗口 w1：战斗首次真正打通（2026-11-08）

## 一句话结论

**十一窗以来第一次，Past 场景的 Boss 被打到掉血。** `heldBy=[past]` → `[none]`、
`accepting=0` → `1`，狙击步枪从 `ammo=80` 打到 **`ammo=0`**，
boss 血量从 **5200 掉到 1200**。这证明 pilot 的解锁修法在 `fs_robot` 上同样成立。
但**本窗不构成 #621 验收**：boss 未死（`state=Inactive gone=1`，非死亡演出），
且客机因 `floor=2 followed=1` 卡在 `past-scene-load`。

## 主机侧（A）逐段读数

```
37.55 ROBOT-INSTANT set=1 controller=EndingRoom_Robot(Clone) overrides=[past]
37.56 ROBOT-SKIP hooked
37.56 ROBOT-PROBE overridden=1 state=NoInput hooked=1 hits=0 commits=0
       timeScale=1.00 preventPausing=0 accepting=0 heldBy=[past]
49.57 ROBOT-PROBE ... hits=2  commits=12 heldBy=[past]
52.60 ROBOT-PROBE overridden=0 state=AllInput hooked=1 hits=3 commits=13
       timeScale=1.00 preventPausing=0 accepting=1 heldBy=[none]   ← 解锁
...
213.57 gun combat gun=狙击步枪 hp=1200.0 ammo=0 ... state=Inactive gone=1
       input=AllInput
```

**解锁链与 pilot 完全同形**：`"BossIntro"` 覆盖（`GenericIntroDoer.cs:572`）
+ `timeScale 0`（`:566`）→ 由 `MenuInteractPressed` 注入推到 `EndSequence` 清掉。
15 秒内完成（pilot 用了约 156 秒，因为 pilot 还卡着 `FriendTalker` 对话）。

**战斗真的发生了**：`ammo` 80→0（打光 80 发）、`hp` 5200→1200。
注意 `shots=0` 是 `combatShots`（`PostProcessProjectile` 回调计数，
`RealPlayBossPresentationFixture.cs:1615`），本窗未挂钩，**它不反映真实射击**；
`ammo` 与 `hp` 才是硬证据。

## 为什么仍不是 #621 验收

1. **boss 未死**：`state=Inactive gone=1`、`hp=1200`，血量在 90 秒战斗预算内没打到 0。
   `PILOT-OBSERVE heartbeat` 全程 `death=0 gone=0 clips=[idle] freeze=0 credits=0 settlement=0`。
   #621 第 3 项要的是「正常 Past 全段表现和结局」，含关机、胜利页、结算——**零读数**。
2. **客机未进入可观测状态**：`past-ready hinge ... floor=2 followed=1`
   （判据 `tests/RealPlayBossPastFixture.cs:73` 要求 `floor == followed`）。
   客机自己的 `myFloor=2` 而 `lastFollowedFloor=1`，这是**产品侧楼层跟随**未同步，
   不是夹具判据问题，**没有为了通过去改判据**。
3. **客机侧零 `ROBOT-` 读数**（`grep -c` = 0）：B 端从未起观测。

## 本轮做了什么

- 把 pilot 已验证的修法移植到 robot 夹具：补丁挂 `BraveInput.MenuInteractPressed`
  （而非会被内联的 `OneAxisInputControl.WasPressed`）、泵留在 observer 主循环
  （`RobotNativeEntryDone` 一看到 boss 就让 harness 停 tick）。
- 加 `ROBOT-PROBE` 读数：`overridden/state/hooked/pressFrames/hits/commits/timeScale/
  preventPausing/accepting/heldBy`。
- 提交 `5ac55d6d`，编译 `COMPILE_ONLY_DIAGNOSTICS=errors=0`。

## 边界

- 只改夹具，**产品源码未动**。
- 未锁输入覆盖、未改 timeScale、未直接调 `Gun.Attack`；按的是原版自己的确认键。
- 本窗只停自己 `OWNED` 的 PID（A=31948、B=34612）。

## 下一步（未做）

- 客机 `floor=2 followed=1`：查 `lastFollowedFloor` 的推进路径，判是产品缺陷还是本窗偶发。
- 战斗预算：90 秒只打到 1200，需确认 `BossFixtureKillBudgetSeconds` 是否够，
  或机器人是否有减伤。
