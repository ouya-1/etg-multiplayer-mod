# #618 Helicopter 专用死亡重放候选

基线 `ddffe8a4`，分支 `ouya_1/618-helicopter-death`，协议211/0.211.0，`0xF7` Event/ReliableNoNagle。Codex交修复代码/PR，Claude最终审查、正常原生验证与合并；本轮不合并、部署、发行，也不修改主树或操控 #332 持有会话。

## 产品路径

- 主机观察实际 `HandleBossDeath/HandleLittleExplosionsCR/HandleBigExplosionsCR/SinkCR` 的每个 MoveNext，不自行额外推进原生协程。采真实body位置/clip/frame、height、shadow局部下沉与直接VFX。
- 客机进入专用replay，不执行原生 `HandleFlightPitfall`、`ForceFall` 或死亡世界director。body终态由主机实际big协程完成发空EndFrame，不继承旧6秒watchdog。
- effect有稳定source，客机复用同source；正常EndFrame只退休body，不提前销毁最后仍播放的VFX。残留由原生effect animator/pool及floor/session clear管理；异常超时20秒清自身effect/body，不伪造host终态。
- 原F7随机 `ExplosionDebrisLauncher.Launch` 已删除：实际debris只复用已有EnemyDeathDrop主机生成事实，不发送方向再在客机重新随机，避免双套碎屑。
- 一次VFX出生快照采用真实clip/frame/位置，后续全程逐帧生命周期仍未原生证明，不能称完整粒子/持续state同步。

## 最终独立验证

- 完整产品成员实际CLR：`HELICOPTER-DEATH-REGRESSION PASS checks=34`，包含协程实际步进、3yield+completion事实与空终态分离、body/shadow、effect生存跨EndFrame、cancel/timeout清理。
- runner接线19 PASS，refusal邻域20 PASS。
- 最终全产品391源/63资源/18真实游戏引用编译exit0，0error。
- 独立静态证实随机Deploy删除、正常End后VFX保留、one-shot stable source/复用；并指出timeout residual漏清，已修且加实际CLR正控。

旧失败不改写：Frame常量/类型重名编译错误、错误trailing-byte fixture、错计big completion、PS `&&` 与source声明/调用字符串gate问题均保留；只有最终fresh run记PASS。静态、CLR、编译与原生判据分开。

## 未验边界

真实Unity pooled VFX/附着解绑/animator killer、实际粒子、完整下沉/坠机尾段像素、真实F7与DeathDrop网络收发/重连、终态先后/≤2帧相位、正常四人/Steam未验；host坑洞后继正常行为由原生执行，客机独立远端路径仍须真实验证。第三条不勾，不关闭票。

未用WINDOW，无N/T倒填。最终源候选及最小证据保留，中间自有运行副本因本轮清理工具拒绝而停止清理，不绕过、不重试历史拒绝目标、不触碰local/正式游戏资源或存档，不统计回收量。

## 2026-11-10 路线核验：第 3 项当前没有可驱动的入口

只读扫描 `scan618-rng-route` 的结论（file:line 见票面同段）：

- 具名 Boss 夹具只有 `elevator-direct`(1..8) 与 `past-scene`(0) 两种路线
  （`tests/RealPlayBossPresentationFixture.cs:116-118`），`past-scene` 的场景被
  `tests/ProbeBossRoutePlan.ps1:116` 与 `src/EtgMultiplayerFloors.cs:116-117` 两处白名单限定为 7 个 `fs_*`。
- Helicopter 在 `OFFICEGEON`（`decompiled/GlobalDungeonData.cs:20`），原生入口只有续局
  （`GameManager.cs:1619-1620`）与第 4 层墓穴商店房掉坑（`PlayerController.cs:5651-5654`、`:6115-6119`）。
- `tt_nakatomi` 唯一已实现的装载在四端 sweep（`tests/FourPlayerParitySweepScenario.cs:822-826`），不产 Boss 夹具读数。

所以第 3 项不勾、不假造窗口；要跑它得先新建 R&G 路线（墓穴商店坑道或续局存档），属夹具能力新建。
本轮未改产品、未启动游戏、未用 WINDOW。
