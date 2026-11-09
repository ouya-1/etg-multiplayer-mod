## 原生 Boss 专属房测试夹具登记

- 关联 Issue：#93
- `test_id`：`boss-presentation-advanced-dragun-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-advanced-dragun-room/`
- 专属观察器：`RealPlayBossPresentationAdvancedDragun.cs`
- 目标楼层：5；Boss GUID：`465da2bb086a4a88a803f79fe3a27677`；原生房间名：`DraGunRoom01`。
- 选择器：`boss-presentation-advanced-dragun-room`；使用 #84 的原生电梯直达目标 Boss 层，不清普通小怪，集合进门后保留原角色攻击和原生伤害。
- wrapper：`tests/fixtures/boss-presentation-advanced-dragun-room/run.ps1`
- 回执：`boss-presentation-advanced-dragun-room.json`、`boss-presentation-advanced-dragun-room.trace.log`、`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`；不使用 `floor-progression.json`。
- 夹具血量上限 100，伤害/碰撞不取消；不能称为正常难度验收。
- 默认 INCOMPLETE。必须补 N1–N5 真实资源、开始、更新、停止/销毁及恢复证据，不得只凭原生清怪或 exit 0 验收。
- 将本文件内容发布到对应 Issue 的评论，保留精确 `test_id` 与目录；不能以仓库已有登记代替 Issue 登记。每 Boss 的专属目录只登记一次，后续证据追加到同一 Issue。
- 本轮生成器、命名、电梯和原攻击主体回归见 `tests/test_boss_presentation_fixture.ps1`；原生证据目录放在专属夹具 `evidence/`，不得复制其他 Boss 的观察结论。

### #623 第 1 / 第 3 项的死亡末段量具（编辑候选，未跑原生）

- 精确源基线：`a1d4ee02661ba6ac3e8bd2dbf3f5fa1154962a5d`；仅补真实双端 material alpha 的像素影响和死亡末段/退休所需量具。#623 仍 1/3，本次不勾选、不改票、不改产品；#93 的七行纯观察摘要和 `INCOMPLETE` 语义保留。
- 下一新窗直接调用本目录 `run.ps1`，显式传 `-GameDirectory 'G:\SteamLibrary\steamapps\common\Enter the Gungeon' -Seconds 900 -TimeoutSeconds 1800 -PostKillHoldSeconds 30 -CameraView room -LaunchGame`，并给本窗实际 `ProductPath` 与新的独占 `Out`。GameDirectory 同时转发 live / compile-preflight，Argv 声明包含此参数与 hold；不依赖 worktree 的父目录默认值。
- 原 config 的 180s 只经 runner 变成 argv；本 driver 未读该 argv，实际此前为 identity 的 300s。现在 config / identity 都为 420s，供 B 的战斗等待预算使用；killBudget 仍 360s，不改攻击/伤害。逐帧观察从 gather/intro 前开始，直到共享 fixture finalize，teardown 先采末点再发布摘要，不再提前锁住最后死亡读数。允许 gather 180s + intro 150s + 战斗 360s + hold 30s 的组合须由总窗覆盖；超时/早退仍缺证，不能仅以 Seconds 参数判覆盖。
- 30s hold 是死亡末段的规划观察预算，不能保证实测覆盖：已确认约 12.68s 是从 death clip 结束到 fade 启动，fade 持续约 1.33s；source root 约在 fade 启动后 2.17s 销毁，不是 fade 结束后再等 2.17s。旧默认 4s 不能保证覆盖，实际须核读数/图及 teardown 时刻。#93 GO-93-P ②的低频计数另可显式用 hold 60s，不能把 30s 当其验收。
- `ADVDRAGUN-ROAR-OVERRIDE`：双端实际 `tick/frame/utc/realtime`、产品 `entity/partKey/path`、`binding=RoarDummy`、本端 `actor/sourceRoot/source/drawnRoot/drawn` 对象 ID、实际镜像 `drawnSpriteId`、`renderer/material` 对象 ID、shader/keywords、`hasOverride/override=RGBA`、renderer enabled/isVisible、source/drawn root 存在及 activeInHierarchy。A 读原生 RoarDummy 的 `renderer.material`，B 按 source 挂点绑定到 `AdvMirrorParts` 的实际 drawn sprite 再读其 `renderer.material`，不读本地 source 材质、不改材质。
- 死亡段按 20Hz 写观测行，其他阶段仅变化点；Unity 生命周期每帧采。`ADVDRAGUN-623-DEATH` 分别标 A 的真实 health death 与 B 的 death-retained 观测时刻，不把两个门当同一时刻。A 的 `advancedRetired` 只在缓存的实际 source root 已销毁后置位；B 的 `clientRetired` 须缓存 replica root 已销毁且实际曾绘制的所有镜像 root 均已销毁。离表、无活 boss、health=0 或 retained 表摘除均不单独代表 root 销毁；从没观察到的对象保持缺证。
- 截图复用 `CaptureProbeScreenshot`，每端至多 8 个请求：各自实际观测 death 起点后 0 / 12.5 / 13.25 / 14 / 16.5s，以及实际 alpha ≥0.5 / ≥1、source root 消失的首次变化点，同帧事件合并。原生 `FadeBodyCR`（`AdvancedDraGunDeathController.cs:270–278`）先累加 timer 再写 `Lerp(0,1,Clamp01(timer/duration))`，正常完成的最后一次写入可达 1；中断不假设完成。相邻离线表例从 driver 提取方向/阈值，核 0/0.01 不消费、0.5 触发第一 stage、0.99 不触发第二、1 触发第二，不代原生证据。B 即使 alpha 不变也拍末段定时图。`ADVDRAGUN-623-SHOT` 关联角色、请求 frame/tick/UTC/realtime、文件名、reason、drawn ID 和当时 RGBA；图在本端 `screenshots/adv623-<role>-f<frame>.png`。
- 已查现有 ShotPump：共享泵运行 killBudget+60s，`BossShotsTick` 自身按 killBudget+30s 和 `Hz*Seconds` 帧数止步，且 `BossShotsStop` 一次锁停，不能保证末段图；本次不改共享泵，有限关键点请求不受该上限约束。截图 API 为异步请求，须核实际图文件及取帧信息并逐图看像素，计数、RGBA 或请求日志不是像素结论。
- 本编辑阶段**未用 WINDOW、未声称 STRICT 配对通过**。死亡瞬间先后、same tick 帧差和时限仍须严格同 tick；稳定属性如需 WINDOW，开窗前另登记 N/T 并实测采样间隔，逐对记录真实 seq/time 差及属性稳定理由，不把变化中的 fade alpha 用宽窗口抹平。
- 离线相邻回归：`test-observation-623.ps1`（wrapper 参数/实际镜像取样/root 条件/截图及预算结构）与既有 `observation-gate.ps1`（七行摘要的正反控制）。完整 driver 仍需 runner compile-only；这些检查均不构成 #623 产品通过，`NATIVE_OBSERVED_REVIEW_REQUIRED` 也不是 PASS。
