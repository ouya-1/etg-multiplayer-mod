# #78 原生收据口径（旧王 Old King）

> 收据由驱动 `tests/RealPlayBossPresentationOldKing.cs` 写、由 `tests/analyze_old_king.py` 离线复算。
> 本文件给 prometheus/sisyphus 对齐 argv、窗口与字段；不是验收结论。

## 1. 入口与 argv

```
tests/test_boss_presentation_oldking_native.ps1 -ProductPath <候选 EtgMultiplayerMod.dll>
  -Out build/lane-78-a1/native-78-<ts> -Seconds 90 -Cases all -Repeats 3 -LaunchGame
```

wrapper 转发给 `tests/run_real_play_probe.ps1`：
`-LaunchGame -ProjectileInstance boss-presentation-old-king -ProjectileInstanceArena true
-ProjectileSeconds <n> -BossPresentationCases <n1,n2,n4,n5|all> -BossPresentationRepeats <1..5>
-CameraView room -ProbeProfile Performance`，探针侧得到：
`-etgm-projectile-instance boss-presentation-old-king -etgm-boss-presentation-cases <..>
-etgm-boss-presentation-repeats <n> -etgm-boss-presentation-boss old-king`。

## 2. 一窗多 case / 重复

- 一个窗口 = 一次 GO = A/B 一对进程；驱动在窗内跑 `-Repeats` 个完整周期（入场→战斗→死亡→退场）。
- 每周期 barrier 标签带 `-c<cycle>`，第二个周期不会用第一个周期的 `.ok` 直接通过。
- 每周期每 case 一份收据：`native/<role>/receipts/cycle-<n>/<case>.json`；
  cycle 1 另写规范证据 `native/<role>/projectile-instance.json`，cycle>1 写 `projectile-instance-cycle<N>.json`。
- cycle≥2 无法重新上膛：该周期按 `INVALID(harness)` 记录，后续周期不再跑（**不静默重跑、不刷样本**）。

## 3. 收据字段

公共头（每份收据都有）：`schema/issue/testId/instanceId/case/cycle/repeatsPlanned/casesRequested/
boss/selected/status/role/runId/argv/productSha256/productPath/cameraView/observationMode/window/
fixtureHealth/fixtureHealthNoRefill/fixtureHealthArmed/fixtureHealthRestored/inputRestored/
externalMonitoring/drops/cells/checks/uncovered`。

- `status`：`NATIVE_OBSERVED_REVIEW_REQUIRED` / `FAIL_NATIVE` / `SKIPPED(not-selected)` / `INVALID(harness)`。
- `cells`：逐格 `stage/column/expected/observed/equal/reason`；`equal=null` 表示本角色不可断言（另一侧专属 / 产品无此通道 / 票面 U 格）。
- `productSha256/productPath` 由 wrapper 经环境变量 `ETGM_CANDIDATE_SHA/ETGM_CANDIDATE_PATH` 传入；`argv` 是子进程真实命令行。
- 血量：`fixtureHealth=100`、`fixtureHealthNoRefill=true`（#314 口径，只走 RequestFixtureHealth）。

## 4. 单元格与证据来源

逐格期望与原生来源见 `tests/fixtures/boss-presentation/old-king/instance.json`；身份/绑定证据模板见
`tests/fixtures/boss-presentation/old-king/binding.json`。

## 5. UNCOVERED 预声明（不当作通过，也不当作失败）

1. `UNCOVERED(product-gap:client-boss-intro-gull-only)` —— 客机入场根精灵/入场相位
   （`src/EtgMultiplayerBosses.cs:199-233` / `:588` / `:791`）。需票面裁决，本 lane 不改 src。
2. N3 转阶段：票面 U/U，驱动不造相位边界。
3. N1 粒子/拖尾/材质、N1 灯光/屏幕：票面 U/U，不主动断言。

## 6. 失败分类

| 分类 | 含义 | 处置 |
|---|---|---|
| `INVALID(*)` | 夹具/入口/收据本身不成立（arena 身份、prefab 未找到、玩家缺失、收据缺失、编译失败） | 报 sisyphus，不重跑刷样本 |
| `FAIL_NATIVE` | 收据成立但判据不成立 | 报 sisyphus，按票面额度处理 |
| `NATIVE_OBSERVED_REVIEW_REQUIRED` | 收据成立且判据成立 | 仍需独立签章，不等于票面通过 |

## 7. 窗口预算

`cases=n1,n2,n4,n5 × repeats=3`、`Seconds=90`：预计单窗墙钟 ≈ 90s 观测窗 × 3 周期 + 约 60s 双端启动/收尾 ⇒ **5–6 min/窗**（与 PLAN-78 §5 一致）。
