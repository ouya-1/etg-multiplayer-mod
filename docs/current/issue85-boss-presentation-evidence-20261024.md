# #85 Ammoconda/Bashellisk 表现 —— 证据回执（2026-10-24，native_status=not_run）

- lane：hephaestus-85-a1 | attempt=a1 | src epoch=1 | issue 85
- 计划：docs/current/issue85-boss-presentation-plan-20261024.md（PLAN-OK）
- 入口：`tests/RealPlayBossPresentationAmmocondaCase.cs` + `tests/RealPlayBossPresentationAmmocondaChecks.cs`
- 实例记录：`tests/projectile-instances/boss-presentation-ammoconda.json`
- 分析器：`tests/analyze_ammoconda_receipts.py`
- 共享登记：`build/lane-85-a1/w-shared-8.patch`（19,466 B，sha256 `2FE87EA3085BC6ACC5285F03BCBFF99F98C825FB12F7D93CAD3D4B08E2284F9A`；3 文件 +21/−4；W-SHARED-8 排队，**本提交不含共享文件**）
- **本 lane 不跑原生**（原生由 prometheus 独占执行）；本文件只记录离线门与 argv，native 结果由 prometheus 回填。

## 1. 原生 argv（prometheus 照抄；一窗多 case）

正确性窗（Motion，全部 case × 3 重复，驱动按 cycle1=normal、cycle2..=fed 排 n1/n2/n3/n4/n5）：

```
tests/run_real_play_probe.ps1 -LaunchGame `
  -ProjectileInstance boss-presentation-ammoconda -ProjectileInstanceArena `
  -ProjectileSeconds 240 -BossPresentationCases all -BossPresentationRepeats 3 `
  -CameraView room -ProjectileObservation Motion -ProbeProfile Motion `
  -RoleCount 2 -DifferentCharacters -GraphicsBackend native -GraphicsThreading default `
  -ScreenshotCapture unity -TimeoutSeconds 900 `
  -OutputDirectory build/lane-85-a1/native-85-<ts> -ProductPath <候选 EtgMultiplayerMod.dll>
```

性能窗（串行第二次 GO）：同上但 `-ProjectileSeconds 180 -BossPresentationRepeats 2 -ProjectileObservation Performance -ProbeProfile Performance`（repeats=2 ⇒ cycle1 normal + cycle2 fed，性能轴同时覆盖吞食强化；预计 4–6 min）。

- 说明：`-ProjectileInstanceArena` 是 switch（不要写成 `-ProjectileInstanceArena true`，否则 "true" 会落到下一个位置参数）。
- 候选身份：本入口没有 wrapper，收据里的 `candidateSha256/candidatePath` 来自环境变量 `ETGM_CANDIDATE_SHA/ETGM_CANDIDATE_PATH`；prometheus 可在 runner 前设置（`$env:ETGM_CANDIDATE_SHA=<64hex>; $env:ETGM_CANDIDATE_PATH=<abs dll>`，子进程继承），未设时为 `-`（以 GO 记录为准）。
- 窗口台账：n1≈6s、n2≈8s、n3≤30s、n4≤12s、n5≈3s；3 周期最坏 ≈150s + 双端启动/收尾 ≈90–120s ⇒ 预计 4–5 min（上限 30 min）。
- 性能窗未跑时票面记 `UNCOVERED(performance-axis-not-run)`。
- 收据覆盖门：只要队列里有 fed 周期（repeats≥2 或 cases 含 ammoconda-fed），驱动 `JudgeReceipts` 与分析器都要求至少一份 n3 收据，否则 FAIL(missing-fed-receipts)。

## 2. 离线门（本 lane 执行）

| 门 | 命令 | 结果 |
|---|---|---|
| analyzer --self-test | `python -B tests/analyze_ammoconda_receipts.py --self-test` | PASS：正控 PASS + 4 负控 RED（window-empty / feed-no-grow / death-no-client-parts / pose-desync） |
| analyzer --offline | `python -B tests/analyze_ammoconda_receipts.py --offline` | OFFLINE PASS（实例记录 admitted/issue/script/checks/analyzer + 两个 fixture 的 cells/test_id + 两个必需 UNCOVERED slug） |
| runner compile-only（W-SHARED patch 应用后） | `run_real_play_probe.ps1（无 -LaunchGame，-ProjectileInstance boss-presentation-ammoconda）` | 待 WINDOW-CLOSED 后执行；期望 COMPILE-ONLY NOT-LAUNCHED、无 error CS |
| 提交自检 | `git diff --cached --name-only` | 只含自有文件；共享三文件只存 patch |

### 2.1 负控细节（analyzer --self-test）

1. 全部收据 windowFrames=0 ⇒ 拒（driver-verdict INVALID）。
2. fed 周期 hostGrowDelta=0 ⇒ 拒（n3/c1:no-grow）。
3. death 周期 clientDeathPartPeak=0 ⇒ 拒（n4/c1:client-no-death-parts）。
4. 客机部件 x 整体 +5 ⇒ 拒（n1/c1:pos-p95，阈值 1.0）。

## 2.2 驱动关键实现口径（native 前静态确认）

- 入场：`GenericIntroDoer.TriggerSequence(player)` 是唯一入口；`m_isRunning`/`m_currentPhase`（反射只读）连续两帧 false 才判结束，超时 12s 记 INVALID。
- 吞食（n3）：真伤目标 = `maxHealth * max(0.05, m_nextSpawnHealthThreshold - 0.03)`，阈值取自**当前活动的头控制器**（原生每次吞食把阈值 -0.2，避免先前自然 spawn 把阈值降到 0.6 后 0.75 打不出新 pickup）；只伤头、不打 pickup；30s 内没观测到 grow 记 INVALID(feed-chain)，不重跑刷样本。
- 死亡（n4）：`HealthHaver.ApplyDamage` 真伤致死；死亡前先存节段引用，逐帧记录哪些节段被原生销毁（尾→头）。
- 采样：逐帧只读反射字段（`replicaBodyFrames`/`Body`/`m_isRunning`）；`FindObjectsOfType` 场景扫描每 3 帧一次（残留统计每 5 帧），性能窗不额外付逐帧扫描开销。
- 收据字段：`observation` 记录实际 measurement 轴（来自 `-etgm-projectile-observation`，由 runner :941 的 `-cin` 数组转发；缺这处会落到默认 Motion，性能窗收据证据作废）。
- 夹具血量：#314 口径（上限 100、掉血不补）；本驱动**不抬玩家血**（fixtureHealthRequested=false），收据写 fixtureHealth=100/fixtureHealthNoRefill=true；角色倒地如实记 `playerDown`。

## 3. 跨端复算口径（analyzer，独立实现）

- 主机 frames（`H`）逐帧记 head 与每节段 sprite 的绝对位置/spriteId/flip/RGBA；客机 frames（`C`）逐帧记 0xAC 重建部件。
- 位置比较用**相对头部偏移**（部件 position − 同帧头部 position），避开 0x10 姿态插值的头部滞后。
- 前 1.0s 是 0xAC/0x10 首次到达的暖机，不计入；每周期至少 5 个同时间样本。
- 阈值（驱动/Checks/analyzer 同口径）：数量吻合率 ≥ 0.99、位置 p95 ≤ 1.0 unit、spriteId/flip/颜色一致率 ≥ 0.99、颜色容差 ±8。
- 输出：`<窗口>/ammoconda/ammoconda-analysis.tsv`（逐 case/cycle 的 hostBodyPeak/clientPartPeak/countRate/posP95/…）。

## 4. 收据文件（prometheus 窗口内由驱动/两端各写）

落盘位置 = probe 的 `output` 根（`Paths.BepInExRootPath` 的父目录，即游戏根）下 `ammoconda/run-<candSha8>-s<seconds>-r<repeats>/`（token 两端一致、不同窗口互不覆盖；A 在写 plan 前清掉本 token 目录里的旧标记）。窗口结束后把该目录整体复制回 `build/lane-85-a1/native-85-<ts>/ammoconda/`，再跑分析器，并删除游戏根下的 ammoconda/ 目录（不留运行残留）。

- `ammoconda-<case>-c<cycle>-<A|B>.json`：facts、cells、uncovered、verdict（角色本地判据）
- `ammoconda-<case>-c<cycle>-<A|B>-frames.tsv`：逐帧同时间序列
- `ammoconda-<case>-c<cycle>-<A|B>-facts.tsv`、`ammoconda-plan.tsv`、`*-ready.ok`/`*-A-done.ok`、`ammoconda-cross.tsv`

## 5. UNCOVERED（预声明，不冒充通过）

| slug | 证据 |
|---|---|
| UNCOVERED(product-gap:ammoconda-feed-pickupcr) | src 无 PickupCR/BashelliskBodyPickupController/buffEffect 引用（grep src 0 命中）；补件只覆盖 head.Body（src/EtgMultiplayerReplicaParts.cs:35-40,95-99）；pickup 仅按普通敌人走 0x13/0x10/0x11（src/EtgMultiplayerMod.cs:2320-2345,2384-2520） |
| UNCOVERED(product-gap:client-boss-intro-gull-only) | src/EtgMultiplayerBosses.cs:193-200（bit3=8 只在 Gull 置位）、:588（flags&9 才画客机入场根精灵） |
| UNCOVERED(no-channel-battle-material) | 0xAC 只带色值（src/EtgMultiplayerReplicaParts.cs:95-160） |
| UNCOVERED(cell-U:lighting-screen) | 票面 N1–N5 灯光/屏幕列 U/U |
| UNCOVERED(authored-audio-bite) | 0xBF/0xC0 只挂 4 处动画 callsite（src/EtgMultiplayerAuthoredAudioCapture.cs:75 起） |
| UNCOVERED(performance-axis-not-run) | 性能窗未跑前（prometheus 跑完回填） |

## 6. 清理

- 本 lane 只写 worktree：`build/lane-85-a1/` 保存 W-SHARED patch 与编译日志；runner compile-only 产物（`build/real-play-*`）在门后删除。
- 不清理 local/、不删除正式插件、不改票面、不部署。
