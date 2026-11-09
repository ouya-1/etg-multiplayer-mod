## 原生 Boss 专属房测试夹具登记

- 关联 Issue：#612
- `test_id`：`boss-presentation-challenge-demonwall-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-challenge-demonwall-room/`
- 专属观察器：`RealPlayBossPresentationChallengeDemonWall.cs`
- 目标楼层：4；Boss GUID：`f3b04a067a65492f8b279130323b41f0`；原生房间名：`DemonWallRoom01`。
- 选择器：`boss-presentation-challenge-demonwall-room`；使用 #84 的原生电梯直达目标 Boss 层，不清普通小怪，集合进门后保留原角色攻击和原生伤害。
- wrapper：`tests/fixtures/boss-presentation-challenge-demonwall-room/run.ps1`
- 回执：`boss-presentation-challenge-demonwall-room.json`、`boss-presentation-challenge-demonwall-room.trace.log`、`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`；不使用 `floor-progression.json`。
- 夹具血量上限 100，伤害/碰撞不取消；不能称为正常难度验收。
- 默认 INCOMPLETE。必须补 N1–N5 真实资源、开始、更新、停止/销毁及恢复证据，不得只凭原生清怪或 exit 0 验收。
- 将本文件内容发布到对应 Issue 的评论，保留精确 `test_id` 与目录；不能以仓库已有登记代替 Issue 登记。每 Boss 的专属目录只登记一次，后续证据追加到同一 Issue。
- 本轮生成器、命名、电梯和原攻击主体回归见 `tests/test_boss_presentation_fixture.ps1`；原生证据目录放在专属夹具 `evidence/`，不得复制其他 Boss 的观察结论。

### 本条目与 #89 的差别：场景输入

本条目复用 #89 的 Boss、房间与共享夹具，唯一的差别是**主机在观测起点打开挑战模式**：

```csharp
ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode;
```

这与原生 NPC 动作 `SetExoticPlayerFlag.OnEnter` 的 `SetChallengeModTrue` 分支是同一句
（`decompiled/HutongGames.PlayMaker.Actions/SetExoticPlayerFlag.cs:30`）。

**这不是产品行为**：产品 `src/` 里 `_ChallengeManager` 与 `CHALLENGE_MODE_ACTIVE` 零引用
（全仓 grep 为空），联机路径没有任何代码打开挑战模式；`ChallengeModeType` 只在恢复路径
被读写过三次（`src/EtgMultiplayerRecoveryState.cs:90/119/427`），那是把**存档里捕获过的值**
在本地回放写入。客机侧不执行这个输入。

### 判据边界

本条目只回答 `HighPriestChallengeModifier` 的三个副作用在客机上的可见结果：
Mergo 权重/冷却被改写、退出黑房时 `SpawnWave()` 生成 6 具蜡烛、销毁时清 Goop。
它不重跑 #89 的普通大祭司矩阵（头部/项链/Mergo 状态轨迹）。

`postKillHoldSeconds` 设为 40：客机必须活到主机清房的修饰器销毁之后。窗口
`chp-native-2/3/5` 实测，用固定帧数猜这段延迟会读到「还没清」的中间值，那是量具离场，
不是产品行为。详见 `docs/current/issue119-challenge-highpriest-20261106.md` 第三节。

### 第2项尾句「可见层序正确」：关键帧截图**请求**

已核实成立的是两端的排序键与深度输入：`SortingLayerID` / `SortingOrder` / `renderer.enabled`
一致，`y - z` 众数两端都是 6.750（`trimmed=1`、`IsPerpendicular=1`），见
`docs/current/issue612-demonwall-sniper-height-20261107.md` 第七节。缺的是**像素**证据：
排序键相同不等于屏幕上画出的前后关系一致。

驱动 `RealPlayBossPresentationChallengeDemonWall.cs` 因此新增一段只读取样，落在共享观察器内部：

- 触发条件是「两具 sniper 都稳定」——本拍至少采到 2 具、每一具 `height=7` 且 `renderer.enabled`；
  修饰器写入前（主机首拍 0.000）与客机 `renderer` 尚未打开的那一拍都不请求。
- 以首个稳定样本为基准，`DemonWallShotOffsets = { 0, 1, 3, 6 }` 秒各请求一张，
  `DemonWallShotMax = 4` 再封一次顶 ⇒ **每端最多 4 张**，覆盖首个稳定样本与之后三个间隔点。
- 复用共享 `CaptureProbeScreenshot`（`tests/RealPlayCapture.cs`，内部是
  `ScreenCapture.CaptureScreenshot`，Unity 异步取帧）；**不调用**共享泵 `BossShotsTick`/
  `BossShotsStop`，共享文件零改动。图写在本端 `screenshots/dw612-<role>-f<frame>-s<stage>.png`。
- 每张图对应每具 sniper 一行 `DWROW|<role>|<frame>|shot|…`，键是 `(frame, i, png)`，
  行内同时带该请求时刻的 `height` / `yz` / `order` / `layer` / `trimmed` / `perp` / `renderer` /
  `scaleY` / `sid` / `laserH` / `laserD`，与同拍 `DWROW … sniper|` 出自同一个
  `DemonWallSnapshot`，可直接对照。两端各拍各的，**不要求跨端同帧**，不新增网络 seq。

**这是「请求」，不是「已验证像素」**：请求返回时 png 通常还没落盘，请求行自带
`pixels=request-async-unverified`，`DW-SUMMARY` 也带同一标记；像素层序仍需人工或后续独立比图。
观察状态保持 `INCOMPLETE(read-only-sample-only)`，驱动没有任何 PASS 分支。

离线结构回归：`test-observation-612-shot-requests.ps1`（同目录）。它从 driver 源码解析
`DemonWallShotMax` 与 `DemonWallShotOffsets` 的真实值，再用解析出的常量做调度推演
（首样本、首样本+一个间隔、间隔未到、密集采样撞顶），并检查每道上限各自不超过票面的 4 张、
请求行键、两端状态字段为实例字段、status 不含 PASS、driver 不调用共享泵且
`tests/RealPlayCapture.cs` 与 HEAD 一致。失败按具体检查名报出。

```powershell
pwsh -NoProfile -NonInteractive -File tests/fixtures/boss-presentation-challenge-demonwall-room/test-observation-612-shot-requests.ps1
```
