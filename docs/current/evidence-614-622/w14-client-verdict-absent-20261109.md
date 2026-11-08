# w14：客机 verdict 从未产出的实证（夹具缺陷，非产品）

## 窗口

`build/native-621-robot-w14`，夹具 = **未修复版**（preflight 生成于 `00:07:11`，
早于 `a87d1c2c` 的 `00:07:47`）。

```
result.json  status=PASS   failure=
A/B done.txt  PASS real play
A/B  line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
B    status=INCOMPLETE(native-presentation-not-implemented)   ← 字段默认值
```

## 决定性的零读数

```
客机 PILOT-OBSERVE heartbeat  : 70 条
客机 PILOT-OBSERVE status     :  0 条
主机 PILOT-OBSERVE status     :  2 条
```

客机 obs 心跳跑满 70 × 10 秒 ≈ 700 秒，`RobotWriteVerdict()` 却一次都没执行，
`status` 停在 `tests/RealPlayBossPresentationFixture.cs:42` 的默认值。

## 这是夹具缺陷，不是产品缺陷

链路：

1. `ObserveRobotPresentation`（`fixtures/.../RealPlayBossPresentationRobotPast.cs:266`）
   是**独立协程**，判据在循环结束后的 `RobotWriteVerdict()`（`:415`）才发布。
2. 主流程 `RealPlayBossPastFixture.cs:709-711`：`BossFixtureKillBoss` /
   `BossFixtureObserveClientFight` 一返回就 `BossFixtureSamplePhase("done")` 收尾。
3. 客机 `BossFixtureObserveClientFight` 的实际耗时远短于 observer 的
   「420 秒等 boss + 600 秒观察」⇒ observer 被抢跑。

w14 客机日志里能直接看到抢跑的现场：

```
client fight observed bossGone=1 roomCleared=1 healthZeroFrame=27653 seconds=55.6
```

观战循环 55.6 秒就结束（replica 退役即返回），observer 还在跑它的 600 秒观察，
主流程已经在收尾了。

## 修复（同一批提交里的四件事）

| 提交 | 修什么 |
|---|---|
| `a87d1c2c` | 收尾前给 observer 120 秒窗口写完判据 |
| `66c8682c` | 客机 observer 等自己的 replica，不再白等 420 秒 |
| `bb129657` | 客机判据不再用只对主机成立的 animator 条件 |
| `16c5e281` | 客机 Past-scene 采样不再被 `actor == null` 提前 return 挡掉 |

**w14 只含第一件的旧版本**（preflight 早于全部四个提交），所以它证明的是
「未修复时客机 verdict 必定缺席」，这是修复必要性的证据，不是修复效果的证据。
效果需要 w15（含全部四件）。

## 边界

- 本窗口 `line*` 全 1 是 `BossFixtureObserveClientFight` 自己维护的判据，
  与 observer 无关；不能用它推断客机 verdict 成立。
- 本文件不声称产品在 w14 有缺陷，也不声称修复已生效。
