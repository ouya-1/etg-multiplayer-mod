# Robot Past 窗口 w4：主机端完整跑到死亡演出与胜利页，客机端零观测（2026-11-08）

## 一句话结论

把观察窗口从 180 秒改到 600 秒后，**主机端第一次采到完整的死亡演出**：
`deathFrames=194`、`credits=1`、`status=NATIVE_OBSERVED_REVIEW_REQUIRED`（不再是 INCOMPLETE）、
`line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1`、`problem=-`。

**但客机端 `clips=[]`、`death=0`、`credits=0`**——两端读数不对称。
所以这**不是** #621 第 3 项需要的「双端」证据，第 3 项仍不勾。

## 主机端（A）读数

```
212.15 combat begin vulnerable=1 bossIntro=0
...     hp 835 → 758 → ... → 0
248.57 post-kill hold role=A seconds=420
638.59 PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED deathFrames=194 credits=1
668.60 evidence role=A line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
       observerFinalized=1 teardown=ran problem=- elapsed=647.5
668.64 PASS real play
```

剪辑族（21 项，末尾是死亡剪辑）：

```
[idle, teleport_in, teleport_out, uzi_in, uzi_attack, uzi_out, move_right,
 m16_attack, poison_attack, grenade_attack, torch_in, torch_out, move_left, die]
```

机器人这个 boss 的死亡剪辑名是 **`die`**（不是 `death`），
与既有记录「死亡剪辑名逐 Boss 不同」一致。

## 客机端（B）读数

```
29.03 past scene controller resolved scene-controller:RobotPastController
      activeInHierarchy=True name=EndingRoom_Robot(Clone) inputOverride=True
29.03 ROBOT-INSTANT set=1 controller=EndingRoom_Robot(Clone) overrides=[etgm-host-past-scene]
...
809.22 PILOT-OBSERVE heartbeat death=0 gone=0 clips=[] freeze=0 credits=0 settlement=0
（全程只有一种取值：clips=[]）
```

客机的 `RobotPastController` 存在且 `activeInHierarchy=True`，
输入锁 `etgm-host-past-scene` 也在——**场景与产品接线都在位**，
但夹具读的 `spriteAnimator.CurrentClip` 一直是空，`deathFrames` 全程 0。

## 这意味着什么（以及不意味着什么）

- **能说的**：主机端的死亡演出、时间管/胜利页确实跑到了，且能被夹具采到。
- **不能说的**：不能说「客机也呈现了」。客机 `clips=[]` 有至少两种可能，
  本轮**没有判定**是哪一种：
  1. 客机的 boss 呈现走产品 Past-scene Mesh 通道，代理对象没有
     `tk2dSpriteAnimator`——那么 `clips=[]` 只是**夹具读错了地方**，不是产品缺陷；
  2. 客机确实没有呈现死亡演出——那才是产品缺陷。
- 区分这两者需要读产品自己的 Past-scene 视图对象
  （如同类票里读 `RemotePresentation.visible` 的做法），而**不是**读
  `AIActor.spriteAnimator`。本轮没做。

## 为什么这窗重要

它把 #621 第 3 项从「两端都没读数」推进到「**一端完整、一端缺观测能力**」。
前者只能靠运气，后者是可以直接补的夹具/量具工作。

## 边界

- 只改过夹具观察窗口（180→600，`ab050c5c`）与走位泵（`94bdb61e`），产品源码未动。
- 未据此改任何判据，也未把主机端结果当成双端结果。
- 只停自己 `OWNED` 的 PID。

## 对票面的影响

**#621 第 3 项不勾。** 本轮新增的是「主机端完整读数 + 客机端观测缺口的明确位置」。

## 补充：`clips=[]` 的来源已由静态代码定位（同一轮稍后）

`PastSceneDeathPrefix`（`src/EtgMultiplayerPastScene.cs:159-163`）在**客机上直接 `return false`**，
即原生死亡控制器不执行；同函数里 `plugin.pastSceneBodies[id] = …` 与
`RegisterPastSceneObject(actor.gameObject, …)` 都只在主机侧跑。
客机的 boss 呈现走的是 `pastSceneViews` 那套 `PastSceneVisual`
（`src/EtgMultiplayerPastSceneVisual.cs:139-157`），它是 **Mesh + Renderer** 对象，
**没有 `tk2dSpriteAnimator`**。

而 `RobotSampleBody` 读的是
`actor.sprite.GetComponent<tk2dSpriteAnimator>()`
（`tests/fixtures/boss-presentation-robot-past-room/RealPlayBossPresentationRobotPast.cs:289-291`）。
所以在客机上 `clips=[]` 是**夹具读错了对象层级**，不是「产品没呈现」。
两种可能里第 1 种成立。

**仍未判定的**：客机那套 Mesh 呈现是否与实际死亡演出逐帧一致——那需要读
`PastSceneVisual` 的材质/网格状态，而不是 animator。本轮没做。
因此 #621 第 3 项仍不勾：主机端已完整，客机端还没有对应量具。

## 逐轮清理（2026-11-08 本轮结束前）

**清理范围**（都在 gitignore 的 `build/` 下，不是仓库内容）：
- `native-619-w10` / `w11`：结论已在 `pilot-input-unlock-w11-20261108.md`。
- `native-621-robot-w1` / `w2`：结论已在 `robot-past-combat-w1-20261108.md`、
  `robot-past-walkin-w2-20261108.md`。
- `native-622-bullet-w1`～`w6`：结论已在 `bullet-past-w1-20261108.md`、
  `bullet-past-w2-w6-20261108.md`。
- 全部 `preflight-*` 与 `gate-*`：编译预检的临时产物，重跑会重建。
- 对应的孤儿 `.trace.log`。

**保留**：
- `native-619-w12`/`w13`/`w14`：pilot 扳机问题的连续证据（w14 为进行中的活跃窗口）。
- `native-621-robot-w3`/`w4`：产品缺陷修复前后对照与主机端完整死亡演出。
- `build/EtgMultiplayerMod.dll`：当前产品基线。
- 全部 `docs/current/evidence-614-622/*.md`（结论本身，不受清理影响）。

**未清理项与理由**：无。`.codegraph`、正式插件、游戏资源、存档配置均未触碰。
**阻断**：无。

**不降低功能判定**：删除后未重新跑过的检查不记为通过；
上面各窗口的结论只由保留在 `docs/` 里的读数支撑，不依赖已删目录。
