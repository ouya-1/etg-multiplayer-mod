# Past 夹具五处判据缺陷（2026-11-09）

## 为什么有这份文档

w11–w14 各窗口的 `result.json` 都是 `PASS`，但客机侧的
`BOSS-FIXTURE evidence ... status=` 一直停在
`INCOMPLETE(native-presentation-not-implemented)` —— 那是
`tests/RealPlayBossPresentationFixture.cs:42` 的**字段默认值**，
不是判据结论。继续拿它当读数会得出错误的验收结论，所以逐条定位并修掉。

## 五处缺陷与证据

### 1. 收尾不等 observer（`a87d1c2c`）

`RealPlayBossPastFixture.cs:709-711` 里，`BossFixtureKillBoss` /
`BossFixtureObserveClientFight` 一返回就 `BossFixtureSamplePhase("done")` 收尾，
而 observer（`ObserveRobotPresentation` / `ObservePilotPresentation`）是独立协程，
判据在它循环结束后的 `RobotWriteVerdict()` 才发布。

observer 时长上限 = 前置 420 秒等 boss + `observationSeconds`(600) = 1020 秒，
主流程只有 600 秒 ⇒ 客机 observer 必被抢跑。

**证据（w14）**：客机 `PILOT-OBSERVE heartbeat` 70 条、`PILOT-OBSERVE status` 0 条；
主机 2 条。客机日志现场：`client fight observed bossGone=1 roomCleared=1 ... seconds=55.6`
—— 观战 55.6 秒就返回，observer 还在跑。

修法：收尾前给 observer 120 秒窗口写完判据。

### 2. 客机 observer 白等 420 秒（`66c8682c`）

`ObserveRobotPresentation` 的入场条件只看 `RobotBoss`，而 `RobotBoss` 只由
role A 赋值（`RobotFindBosses`），客机侧恒为 null ⇒ 客机把 420 秒整个白等掉。

**证据（w13）**：客机 observer 在日志 1827 行启动，第一条心跳拖到 7759 行；
整个窗口 `elapsed=668.9`，观察期只剩约 244 秒。

修法：按角色取目标（主机等 `RobotBoss`、客机等 `RobotReplica`）。

### 3. 客机判据用了只对主机成立的条件（`bb129657`）

`RobotWriteVerdict` 里 `bool body = RobotDeathClipFrames > 0;` —— 客机的 boss 呈现
走 PAST-SCENE 的 Mesh 帧（`PastSceneDeathPrefix` 在客机直接 `return false`，
`src/EtgMultiplayerPastScene.cs:159-163`），replica 的 animator 上根本没有死亡剪辑。
⇒ 客机 `status` 必然落进 `INCOMPLETE(robot-native-observation)`，与产品表现无关。

修法：主机沿用 death-clip 家族，客机改读 `RobotPastViewEverSeen`。

### 4. 客机 `pastViews` 采样从不执行（`16c5e281`）

`RobotSampleBody` 在 `RobotReplica == null` 时提前 `return`，而
`RobotSamplePastSceneBodies()`（客机唯一能回答「boss 有没有画出来」的采样）
挂在函数末尾。客机 `RobotReplica` 恒为 null ⇒ 采样一次都没跑。

**决定性对照**：同一时刻客机心跳读 `pastViews=0/0on`，产品自己的
`PAST-SCENE views=234`。两个读数对不上，说明是采样没跑，不是产品没画。

修法：在 `actor == null` 的早退分支里也跑一次客机采样。

### 5. Pilot 客机飞船扳机从不设置（`d3900340`）

`PumpPilotIntroSkip` 开头 `if (role != "A") return` 把「跳过开场对话」（归主机）
和「设置飞船扳机」一起挡在主机侧 ⇒ 客机 `PilotShipHoldFrames` 恒 0、
`InjectPilotShipTrigger` 从不生效。

修法：拆出 `PumpPilotShipTrigger()` 两端共调。
依据 `PlayerSpaceshipController.HandlePlayerInput:319` 的射击分支不看
`IsInputOverridden`，注入按键即可生效，不需要动输入锁。

## 结论

- 这五条都是**夹具判据缺陷**，不是产品行为缺陷。
- 修好之前，所有窗口里客机 `status` 字段都不可引用；
  客机侧可信的只有 `line*`（`BossFixtureObserveClientFight` 自维护）
  与产品自己的计数器（`BOSS-BAR`、`PAST-SCENE`）。
- 五条都只到「编译通过（`errors=0`）」，**效果未验证**。
  需要一轮含全部五条的新窗口。

## 边界

编译通过不是验收。本文件不声称任何一条修复在原生环境生效。
