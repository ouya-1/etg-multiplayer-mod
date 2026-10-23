# #314 客机长帧方法计时（heavy / gapRing，2026-10-24）

一窗，不改产品。夹具对齐 prox40b：`tests/test_floor_progression_native.ps1 -Floors 3 -Seconds 600 -ProjectileSeconds 240 -CombatCapture -TeammateCapture on -ProbeProfile Full -CameraView room`。环境只多 `ETGM_RECORDER_MODE=heavy`、`ETGM_PHASE_TRACE=1`、`ETGM_PHASE_STRIDE=1`、`ETGM_PHASE_ROW_LIMIT=200000`。

## 身份

| 项 | 值 |
|---|---|
| 目录 | `build/lane-314/native-314-gap-20261024-0253` |
| 包装 | exit 0，约 431 s |
| `result.json` | `status=PASS`，`cameraView=room`，`probeProfile=Full`，`teammateCapture=on`，`projectileMotionTrace=true`，`projectileSeconds=240` |
| 两端楼层回执 | `floorsRequested=3`，`seconds=600`，`status=PASS`，`stage=floor 3 peer exchange` |
| 候选 | `build/EtgMultiplayerMod.dll` `3A77179C…97A0` / 4,365,824 B，未部署到正式插件 |
| 记录器 | 两端 `player.log`：`mode=heavy heavy=enabled gapRing=1 methodTimers=551 methodTimersFailed=2215 beforeRender=1` |
| 相位 | `captureEnv.ETGM_PHASE_TRACE=1`。`ETGM_RECORDER_MODE` 不在 captureEnv 白名单里，以 player.log 收据为准 |

`productAcceptance=false`。方法计时包含被调的已挂钩方法，不是独占时间。`methodTimersFailed=2215`，没挂上的方法不会出现在 top 列表里。

## 客机保留的 20 条 ALLOC-SPIKE

19 条的第一名是 `RealPlayProbe.LateUpdate`，**239–280 ms**，调用 1 次。同帧：

- GAP 最大段：`update-end → beforeRender-in`，**303–349 ms**，`gc=0`（非回收帧）
- `PhysicsEngine.LateUpdate` ≤ 0.6 ms，`projectileMs=0`，`tk2dSpriteAnimator.LateUpdate` ≤ 0.3 ms
- `dfGUIManager.LateUpdate` 7–12 ms（2 次）
- 非回收帧 `heapDelta` 约 **+35～+62 MB**；`modKB` 8–320 KB；`otherKB`/`renderKB` 0.2–2.7 MB
- `preRenderKB=n/a`（20/20）

另外 2 条同时 `gc0=1`（堆 **−123 MB / −234 MB**），探针仍占约 245–251 ms。记录器按 wall 只留 20 条，不是全窗直方图。

相位表：客机非加载帧 25,728，其中 `totalMs>200` 的 **35** 帧，`probeLate/total` 中位 **0.50**。

同一批帧上，记录器的 `preRender`（`onBeforeRender → 第一个 Camera.onPreRender`）还有 **190–320 ms**。GAP 环的第二名只有约 1 ms，所以这 190–320 ms **没有落到某个 GAP 槽，也没有方法名**。

## 主机对照（同样只保留 20 条）

典型是 **140 ms 上下、`gc0=1`、堆下降 50–250 MB**。这些帧上探针 LateUpdate 是 0.1–1.5 ms。有一条 481 ms 也是探针（201 ms）。有一条回收帧把 166 ms 记在 `tk2dSpriteAnimator.LateUpdate`（343 次，GAP `gc=1`），另一条 116 ms 记在 `Minimap.LateUpdate`：回收发生时谁在栈上，时间就记在谁身上。

## 接着查：250 ms 是 1000 血夹具的心形控件，不是弹丸

相位表把客机非加载、`totalMs>200` 的 31 帧拆开（主机同期只有 1 帧）：

- 22 帧 `probeLate>150`，主线程 CPU 约 250 ms，`wallMinusCpu≈0`，`gc0Delta=0`，堆 **上涨** 23–62 MB。
- 8 帧探针本身接近 0，时间在探针返回之后、`onPreRender` 之前，同样是主线程 CPU。
- 产品自己的 `FRAME-SPIKE` 写着 `pluginFrame` **1–16 ms**。`phaseFrame` 里 `projectiles` 不在峰值里。

`realplay.log` 里同一时刻的两行把探针内部再切开。例如 95.52 的 `FRAME-SPIKE`（LateUpdate 前段）到 95.76 的 `FOCUS`（心跳，LateUpdate 后段）隔了 0.24 s，这段就是探针 LateUpdate 本体。

这段里会走到 `InstanceApplyFixtureHealth`。楼层夹具默认把最大生命写成 **1000**，并且当前血低于 1000 就每帧再写一次（`tests/RealPlayProjectileInstance.cs` 第 41–44 行已经写明：每次写血，`GameUIHeartController.UpdateHealth` 按 `CeilToInt(maxHealth)` 铺大约 1000 个心形控件）。本窗 Harmony 也报了 `GameUIHeartController` 没有 `Update`/`LateUpdate`，所以方法计时点不到它，时间落在写血的调用栈上。

血量日志：

| 端 | `1000\|1000` | `3\|3` | `999.5\|1000` |
|---|---:|---:|---:|
| 客机 | 42 | 34 | 16 |
| 主机 | 37 | 3 | 31 |

客机被游戏打回 3 血 34 次，夹具再写回 1000，所以重铺控件的次数远多于主机。`999.5|1000` 是掉了 0.5 再被夹具补满。长帧上 `dfControl.Update` 约 2242 次，和「大约 1000 个心、每个两个控件」相符；这 2242 次本身只有 0.4 ms，贵的是**铺出来**的那一下。

`ALLOC-ATTR` 的 10 秒窗（单帧 `preRenderKB` 因结算顺序被清成 n/a，10 秒累计还在）在战斗段客机 `preRenderKB/f` 是主机的大约 5–58 倍，`inRenderKB/f` 两侧差不多。多出来的字节也在「LateUpdate 开始 → 第一个 onPreRender」，和写血、铺控件是同一段。

## 判定

- 这窗客机 250–500 ms 的主线程时间是**测试夹具的 1000 血心形 UI**，不是 `Projectile.Update`、物理或精灵动画器。产品插件帧只有几毫秒到十几毫秒。
- 正式对局里没有这 1000 血，不能把这窗的 250 ms 写成正式客户端卡顿。
- 单帧 `preRenderKB` 仍是 n/a。不关闭 #314。

## 2026-10-24 实测：初始 100 血、不自动回血

`ETGM_FIXTURE_HEALTH=100`、`ETGM_FIXTURE_HEALTH_ONESHOT=1`、`ETGM_PROBE_CHUNKS=1`、`ETGM_PHASE_TRACE=1`。两层战斗夹具，`-Floors 2 -Seconds 180 -CombatCapture`。目录 `build/lane-314/native-314-hp100-20261024-0325`。包装 exit 1：主机 `Combat bot downed; survival not passed`。未改产品。

两端各写了一次 `100|100`，随后游戏改回 `3|3`，夹具没有再补。主机接着被打成 `2.5|3` … `0|3`。客机在 t=56.97 的 `PROBE-CHUNK` 上是 `hearts=3 maxHp=3 health=0.0`。开局那条慢分段里 `health` 是主机 0.1 ms、客机 9.2 ms，当时 `hearts=-1`（人还没出来）。没有一条 `health` 分段到 200 ms。

进游戏 15 秒之后：主机 14,579 帧，超过 100 ms 的 0 帧，最大 91.5 ms。客机 12,902 帧，超过 100 ms 的 4 帧（101–104 ms），超过 200 ms 的 0 帧；p50 6.5 / p99 16.7。这 4 帧 `probeLate` 约 0.1 ms，时间在 `otherUpdate`。上一窗 1000 血的客机有 31 帧超过 200 ms。

100 血没有保住：游戏把最大生命打回 3 之后，一次性开关不再写回 100，机器人按 3 血被打倒。这一窗没有「一直顶着 100 个心打完」的样本。截图 55 张 / 20,578,276 字节已删，目录剩 116,268,512 字节。

## 2026-10-24 再测：上限保持 100，掉血不补

上一局 `ONESHOT=1` 在第一次写入后就停手，游戏写回 `3|3` 之后 100 血留不住。探针改为 `ETGM_FIXTURE_HEALTH_NO_REFILL=1`：最大生命不是 100 时写回 100 并把当前血设到 100；最大生命已经是 100 时，不再把掉下去的当前血补满。`ONESHOT` 的旧语义不动。改动在 `tests/RealPlayProjectileInstance.cs`，产品 DLL 未改。

目录 `build/lane-314/native-314-hp100-hold-20261024-0333`。同样两层战斗夹具。包装 exit 0。两端日志都有 `noRefill=1`、`maximum=100.0`。

| 端 | `100\|100` | `3\|3` | 掉血且上限仍是 100 | 进游戏后 >100 ms | >200 ms | p99 | 最大 | `health` 段最大 |
|---|---:|---:|---|---:|---:|---:|---:|---:|
| 主机 | 6 | 3 | `99.5` 降到 `95`，没有补回 100 | 1 | 0 | 17.9 ms | 106.2 ms | 7.7 ms |
| 客机 | 22 | 15 | `99.5`、`99`、`98.5` 各留下了 | 0 | 0 | 19.3 ms | 96.7 ms | 0.2 ms |

`PROBE-CHUNK` 里生成玩家之后的采样是 `hearts=100 maxHp=100`。游戏仍会把上限打回 `3|3`（客机 15 次），夹具再把池子设回 `100|100`。这是补上限，不是按伤害量回血。没有 200 ms 以上的帧，也没有 250 ms 的 `health` 分段。截图 560 张 / 144,655,516 字节已删，目录剩 156,700,295 字节。

## 夹具血量从此只有 100、掉血不补

之前楼层窗里的客机 250 ms 长帧来自测试夹具：默认最大生命 1000，并且当前血一低就补满。心形控件按最大生命铺出来。正式角色配置没有这 1000 血。

共享入口 `InstanceApplyFixtureHealth` 现在写死上限 100。游戏把上限打回原值时写回 100 并设一次当前血；上限已经是 100 时不补当前血。`ETGM_FIXTURE_HEALTH` 不能再把夹具改回 1000。原先各自写 `SetHealthMaximum(1000)` 并在当前血不足时补满的玩家夹具（恶魔墙、熔炉管、直升机闪电、环形爆发、陷阱、受击窗、链枪兵的 20）改成同一档。敌人或袋子的高血量不是玩家心形条，没有改。离线选项检查：受击 53 项、链枪兵 129 项、链枪兵实机形 172 项，都是 0 失败。

## 清理

删除本窗 1,104 张 `.png`（332,650,890 字节）。目录 499,981,211 → 167,330,321 字节。日志、`phase-trace.tsv`、`result.json`、楼层回执和正式存档备份留下。
