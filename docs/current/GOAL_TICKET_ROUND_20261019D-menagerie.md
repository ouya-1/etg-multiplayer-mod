# #23 混合弹幕场景（menagerie）与证据写入崩溃修复（2026-10-19 07:0x）

冻结身份：代码 head \`a3f9203\` + 本轮提交；产品候选 **\`5497AA69…\`**（run67–run70 同一 DLL，未再改产品行为）。
夹具：\`ETGM_HURT_MOVE=1\` + \`-ProjectileInstance shotgrub-grub-wiggle -ProjectileInstanceArena
-ProjectileSeconds 30 -ProjectileCount 6 -ProjectileObservation Performance -ProjectileFrameRate 60
-RoleCount 2 -DifferentCharacters -ClockSource product -CameraView room -GraphicsBackend native
-ScreenshotCapture unity -TimeoutSeconds 400\`。

## 1. 场景换成混合弹幕（用户要求）

原来的高负载是 30 只同一种 Shotgrub（只测一个弹幕）。现改为**每种弹幕 4 只**，全部只在主机 native 生成、保留原生 AI/射击：

| 种类 | 对应票 | 弹幕/行为 |
| --- | --- | --- |
| shotgrub | #50/#51 | GrossBullet 分裂成 GrubBullet |
| purpleWizard | #53–#56 | 四角色齐射 homing |
| leadMaiden | #49 | LeadMaidenSustain1 + SpikeBullet 撞墙重瞄 |
| tankTreader | #60 | TankTreaderAreaDenial1 hugeBullet |
| mineFlayer | #59 | MineFlayerMineSeeking1 追踪雷（雷落地会变成小怪） |

日志：\`HURT-MOVE menagerie role=A kinds=shotgrub,purpleWizard,leadMaiden,tankTreader,mineFlayer perKind=4 spawned=20\`；
客机 \`clientReplicas=54 enemyStates=54\`（20 只 + 雷变成的小怪 + 源怪，全部经产品复制体）。

## 2. 客机窗口（run68，30 s，混合场景）

| 端 | avg | p95 | p99 | max | >100 | GC | 毛分配 | heap |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 主机 | 20.95 | 27.54 | 77.82 | 1363（窗口首帧，生成 20 只） | 12 | 13 | 25.61 MB/s | 312.6→443.3 MB |
| 客机 | 20.10 | 28.13 | 96.04 | 1294（同上） | 15 | 17 | 86.89 MB/s | 313.6→747.4 MB |

窗口内客机不再比主机差（avg 更低、p99 高 18 ms，均在 GC 波动内）；除窗口首帧的生成尖峰外，>100 ms 全部是 GC 帧。

## 3. 崩溃/长冻结：证据写入一次分配 3.49 GB（已修）

run68 客机在窗口结束后 16.3 秒内卡死一帧，日志：

\`\`\`
FRAME-SPIKE ms=16293.5 gc0=9 gcAllocDelta=3488526336 heapMB=3950.9 pluginFrame=1.49
FOCUS-STALL stalledMs=16294
\`\`\`

原因是**上一轮我自己引入的**改动：为保证逐帧采样不分配，我把轨迹样本存成紧凑结构，却在
\`WriteShotgrubEvidence\` 里一次性把它们全部展开成 \`Dictionary<string, object>\`（run68 有 4898 行 × 最多 2400 样本），
单帧 +3.49 GB、堆到 3.95 GB。用户看到的"卡得不卡了但会崩溃"就是这里。

修复分两步（都实测）：

1. **第一次**（run70）：证据保留每行 32 个等距样本、完整序列写流式 TSV、采样上限 2400 → 900。
   结果：写入帧 **4.4 s / +992 MB、堆 1.57 GB**（run68 是 16.3 s / +3.49 GB / 3.95 GB），仍偏重。
2. **最终**（run71）：JSON 行**不再带 \`positions\`**（只剩 \`seriesSamples\` 计数），完整序列只进
   \`shotgrub-remote-series.tsv\`。结果：写入帧 **≤117 ms**、证据 JSON 100 MB（run68）→ 26 MB（run70）→ **3.0 MB**（run71），
   TSV 18 MB；客机 \`PASS real play\`，>500 ms 帧只剩窗口前的加载/生成帧。

## 4. run69：混合场景的爆炸把夹具源怪打死了（已修）

run69 在 51.74 s 报 \`NullReferenceException at RealPlayProbe.BeginShotgrubRound → shotgrubActor.transform\`：
TankTreader 的 hugeBullet 爆炸 / MineFlayer 的雷把**弹幕源怪**（夹具仪器）炸掉了。
修复：源怪生成后 \`healthHaver.PreventAllDamage = true\`（只保护夹具仪器，不改任何弹幕脚本），
并且 \`BeginShotgrubRound\` 对"源怪已消失"记 \`ShotgrubHarnessFailure\` 而不是抛异常。

## 5. 修复后同场景读数

| run | 端 | avg | p95 | p99 | max | >100 | GC | 毛分配 | heap |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| run70（32 样本/行） | 主机 | 20.16 | 27.30 | 65.14 | 146.56 | 12 | 13 | 22.26 MB/s | 336.6→443.1 MB |
| run70 | 客机 | 18.68 | 29.14 | 72.67 | 146.57 | 9 | 15 | 84.83 MB/s | 386.0→715.3 MB |
| run71（无 positions） | 主机 | 20.98 | 28.88 | 72.27 | 143.32 | 12 | 14 | 23.83 MB/s | 336.3→427.3 MB |
| run71 | 客机 | 18.81 | 28.83 | 80.19 | 153.65 | 7 | 17 | 84.40 MB/s | 387.8→699.2 MB |

- 客机 avg 比主机低 ~2 ms、p99 高 8 ms、>100 ms 少 5 帧；窗口内 >100 ms 全部是 GC 帧（每次 128–154 ms）。
- run71 客机 >500 ms 帧只有 3 个，全部在窗口之前（加载、HURT-MOVE 开始时的 20 只生成）；**证据写入帧 ≤117 ms**。
- run70/71 两端都是 \`PASS real play\`；wrapper 的 \`RUNTIME_EXCEPTION A\` 是主机 PASS 之后的退出异常（历史同样存在，不影响窗口数据）。

## 6. 这一轮修复的副作用边界

- \`positions\` 字段从 JSON 消失：逐 tick 轨迹仍在 \`shotgrub-remote-series.tsv\`（id/frame/x/y/onScreen），
  行内 \`seriesSamples\` 记录完整样本数，证据不静默截断。其他夹具的 JSON 形状未动。

## 7. 未验证

- 混合场景只跑了 30 s 窗口；长时间（数分钟）稳定性未验证。
- 客机窗口内堆仍会到 ~750 MB，GC 仍是长帧唯一来源；未做堆上限控制。
- 源怪 \`PreventAllDamage\` 只作用于夹具仪器；真实玩法里敌人仍会互相伤害（产品行为未改）。

## 8. 复现与开关表（补记 2026-10-19T08:0x）

命令原文（run67–run71 逐字相同，只有 `-OutputDirectory` 变）：

```
$env:ETGM_HURT_MOVE='1'
./tests/run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived `
  -ProductPath ./build/EtgMultiplayerMod.dll -ProjectileInstance shotgrub-grub-wiggle `
  -ProjectileInstanceArena -ProjectileSeconds 30 -ProjectileCount 6 `
  -ProjectileObservation Performance -ProjectileFrameRate 60 `
  -OutputDirectory build/<new> -RoleCount 2 -DifferentCharacters `
  -ClockSource product -CameraView room -GraphicsBackend native -GraphicsThreading default `
  -ScreenshotCapture unity -TimeoutSeconds 400
```

场景生效证据：主机 `HURT-MOVE menagerie role=A kinds=shotgrub,purpleWizard,leadMaiden,tankTreader,mineFlayer perKind=4 spawned=20`；
客机 `clientReplicas=54 enemyStates=54`（20 只 + 雷变成的小怪 + 源怪，全部经产品复制体）。

| 开关（默认全关） | 作用 | 是否跑过 / 结果 |
| --- | --- | --- |
| `ETGM_HURT_MOVE=1` | 选中移动受击夹具（30 s 窗口） | 是：run50–run71 |
| `ETGM_HURT_NOSAMPLE=1` | 夹具采样器全关（量具自证） | run62：p99 85.84 vs 基准 83.58，波动内 |
| `ETGM_HURT_DIAG=1` | 首次伤害逐项预热诊断 | 是：用于 50 MB/+600 ms 归因 |
| `ETGM_REPLICA_OFF=1` | 客机完全不创建复制弹丸 | run72：毛分配 −24%、p99 48.33 |
| `ETGM_REPLICA_NO_PROJECTILE=1` | 停用复制弹丸的原生 `Projectile` | run63：p99 76.22，波动内 |
| `ETGM_REPLICA_NO_ANIMATOR=1` | 停用复制弹丸的 tk2d 动画器 | run64：p99 75.31，波动内 |
| `ETGM_REPLICA_NO_RENDER=1` | 关复制弹丸 Renderer | **无可用数据**：客机看不到弹幕，判定作废 |
| `ETGM_REPLICA_NO_RIGIDBODY=1` | 关复制弹丸 Rigidbody | **无可用数据**：客机弹幕不动，判定作废 |

`REPLICA-AUDIT noProjectile=… noAnimator=… noRender=… noRigidbody=… applied to a client replica` 是开关真的生效的唯一证据，
每次跑测先确认这一行再读数字。

**补记原因**：`NO_RENDER`/`NO_RIGIDBODY` 两次 A/B 当时没有保留窗口数字和 run 目录，用户看到"客机弹幕不会动"后判定作废；
`GOAL_TICKET_ROUND_20261019E` 第 2 节把它们概括成"Renderer、Rigidbody 全部为负"，那句话**没有数字支撑**，
已改成"未验证"。以后开新开关必须同时留：命令、`REPLICA-AUDIT` 行、run 目录、窗口统计，否则不写结论。

