# #329 Gunon 长死亡公共生命周期：离线验收四项已成立（2026-11-05）

关联 [#329](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/329)。

票面把验收分成五项。本轮逐条核对**离线可判的四项**（第 1–4 条），
并说明第 5 条（原生双端夹具）的现状。

## 一、第 1 条「公共生命周期：协程推进，不是固定 6 秒截断」——已成立

票面记的缺陷是「`EtgMultiplayerBossDeath.WatchBossDeathShow` 以 `BraveTime.DeltaTime`
累计 6 秒后无条件回收」。核实：

- 通用路径的 6 秒看门狗**仍在**（`src/EtgMultiplayerBossDeath.cs:78 BossShowDeadlineSeconds = 6f`，
  `:482 WatchBossDeathShow`），但它只服务**没有专用重放**的控制器。
- Gunon 走**专用**路径：`src/EtgMultiplayerBossDeath.cs:127-129` →
  `ReplayGunonDeathShow`（`src/EtgMultiplayerGunonDeathReplay.cs:172`）。
- 专用路径用 `BossNativePresentationDriver` 驱动原生
  `GunonDeathController.HandleBossDeath` 协程（`:225-231`）：
  ```
  lease.Driver = new BossNativePresentationDriver(routine,
      () => actor != null && actor.gameObject != null,
      () => Time.unscaledTime, () => Time.timeScale, ...);
  ```
  ⇒ 推进由**协程自身**决定，不是固定时长。

变异负控 `legacy-six-second-cutoff` 被拒，正是这一点的反证。

## 二、第 2 条「幂等与清理」+ 第 3 条「Gunon 适配」——已成立

`tests/test_gunon_replay_integration.ps1`（C#5 编译真实产品切片）：

```
GUNON_REPLAY_INTEGRATION PASS checks=82
```

十条变异负控**全部被拒**：

```
duplicate-native-ending          client-flag-authority-lost
watchdog-advances-pending        duplicate-clear-dispose
legacy-six-second-cutoff         camera-readopts-after-loss
failed-ending-counts-as-handoff  replica-facing-unpinned
ending-scaled-wait-restored      ending-first-step-unobserved
```

其中：

- `legacy-six-second-cutoff` —— 旧 6 秒截断一旦恢复即判失败；
- `ending-scaled-wait-restored` —— 若把 ending 的等待改回 scaled 即判失败；
- `duplicate-clear-dispose` / `duplicate-native-ending` —— 清理与终止的幂等；
- `failed-ending-counts-as-handoff` —— 失败不得被当成完成；
- `replica-facing-unpinned` —— 客机朝向必须钉住（否则 `PlayUntilCancelled("death")`
  在副本上解析不到剪辑，实测 sat at 0.0）；
- `ending-first-step-unobserved` —— 原生 ending 第一步必须被观测到。

## 三、第 4 条「离线证据」——已成立

本次重跑（2026-11-05 06:48）证据目录
`build/gunon-replay-integration-20261105-064805-968/`：

- `source-manifest.json` 显示切片取自**真实产品源**，不是重写模型：
  `src/EtgMultiplayerBossNativePresentationDriver.cs`、
  `src/EtgMultiplayerBossNativePresentationScheduler.cs`、
  `src/EtgMultiplayerGunonDeathReplay.cs`、`src/EtgMultiplayerRetiring.cs`。
- `native-timing.json` 的 14 个 yield 直接从真实
  `decompiled/GunonDeathController.cs` 解析：
  `0.3×10, 7.3, 1, 1.6, 2` —— 即票面记的
  `WaitForSeconds(7.3+1+1.6+2)` **外加**前面 10 段 0.3 s 爆炸间隔，
  总计约 14.9 s，远超旧 6 秒截断。
- C#5 编译通过（测试自身 `csc /langversion:5`）；
- 正反例 + 十条变异负控齐全（上面第二节）。

「跨越旧 6 秒点」不是靠断言写死，而是 `legacy-six-second-cutoff` 变异负控：
把 6 秒截断放回去，测试即失败。timeScale=0 由
`ending-scaled-wait-restored` 覆盖（改回 scaled 等待即失败）。

## 四、第 5 条「原生双端夹具」——夹具**已存在**，但我本轮没有重跑

初稿写成「仓库没有 Gunon 夹具」，核对后是错的，此处更正：

- 夹具在 `tests/fixtures/boss-presentation-gunon-room/`：
  `RealPlayBossPresentationGunon.cs`（580 行）、`fixture.json`、`route.json`、`run.ps1`；
  另加常编译侧观察钩子 `tests/RealPlayGunonPresentationHooks.cs`（174 行）。
- 身份：`testId=boss-presentation-gunon-room`、`bossGuid=39dca963ae2b4688b016089d926308ab`、
  `scene=fs_bullet`、`expectedRoom=ROOM_D`、`targetFloor=0`。`run.ps1:13` 还硬拒 Agunim 回退。
- 它**跑过**：2026-10-25 的 R32（票面评论 8695）两端
  `death=1629/1665`、`endingObjects=2/2`、客机 `exits=1`、`endingFailures=0/0`，
  `GUNON_FIXTURE_STATUS NATIVE_OBSERVED_REVIEW_REQUIRED`、`R32_EXIT=0`。

所以第 5 条的「夹具存在」这半条**早已成立**。剩下的两半是本轮没有做到的：

1. **该窗是 11 天前的**（候选 `01b72f014`，R32 时改动尚未提交）。此后产品线大改
   （0xD6 对白通道、#91 镜头租约、0xD5 等），R32 的读数不能当作当前候选的证据。
2. **夹具自报不可关票**：`run.ps1:82-86` 把 `presentationPassed=false`、
   `productAcceptance=false`、`issueClosureEligible=false` 全部硬编码为 false。
   按票面「不能用启动成功或离线 PASS 代替产品验收」的口径，即使重跑得到
   `NATIVE_OBSERVED_REVIEW_REQUIRED`，也只是**待复核**，不是验收通过。

本轮**没有**重跑原生窗，因此第 5 条一格不勾。

## 五、本轮结论

- 第 1–4 条（离线可判的四项）**有证据**：`checks=82` + 十条变异负控。
- 第 5 条（原生双端）：夹具**已存在且历史上跑过**（R32），但那是旧候选、
  且夹具自报 `issueClosureEligible=false`；本轮未重跑 ⇒ **不勾**。
- 因此本票**不整票勾**；但票面「当前基线与事实」里那条
  「`WatchBossDeathShow` 以 6 秒无条件回收」对 Gunon **已经不成立**——
  Gunon 走专用协程驱动路径。这一条事实需要更正，否则后续会照着过时前提返工。

## 六、边界

- 本轮**产品未改**，只跑既有测试并核对源码。
- 静态/离线不代原生验收：第 5 条仍需真实双端窗口。
- 通用路径的 6 秒看门狗对**其它** Boss 仍是当前行为；本轮没有把它改成协程驱动，
  也没有声称那样做过。
