# #77 子弹王表现证据回执（2026-10-24）

- 状态：`native_status=not_run`，`performance_status=not_run`，`close_eligible=false`
- 基线：main 6d5293b（main-moved 后 rebase/ff）；本轮提交范围：tests-only（driver/record/wrapper/fixtures/analyzer/docs）；共享登记待 W-SHARED-3。
- 本文件在 prometheus 跑完 native 后由 lane 填写；未跑之前任何编译/离线通过都不算票面通过。

## 已执行的离线门

| 门 | 命令 | 结果 |
|---|---|---|
| 真实 runner compile-only | run_real_play_probe.ps1（无 -LaunchGame，-ProjectileInstance boss-presentation-bulletking） | PASS：RUN build/real-play-20261024-041657-191 → COMPILE-ONLY NOT-LAUNCHED，无 error CS |
| wrapper 离线契约 | test_boss_presentation_bulletking_native.ps1 -ValidateOnly | PASS（见 build/lane-77-a1/offline-gates-20261024.txt） |
| analyzer 离线契约 | analyze_boss_presentation_bulletking.py --offline | PASS |
| wrapper 负控 | record fixture_health 改 1000 | RED（拒绝 1000 血） |
| analyzer 负控 | 同上篡改 | RED（record.fixtureHealth=false） |
| analyzer receipts 正控 | 合成 A/B 收据（3 case × 1 repeat，items 全 equal，windowFrames>0） | PASS |
| analyzer receipts 负控 | 合成收据 windowFrames=0 | RED（window-empty 判失败） |

## Native 结果（待填）

- Motion 窗：runId=⋯ / candidate SHA=⋯ / childExit=⋯ / A/B cases=3×Repeats / 失败项=⋯
- Performance 窗：runId=⋯ / frame-times p50/p95/p99=⋯ / 失败项=⋯
- 未覆盖：product-gap:boss-intro-sprite-gull-gate（src/EtgMultiplayerBosses.cs:199-233,588,791）；product-gap:toadie-child-presentation（src/EtgMultiplayerBossChildren.cs:59-71）；cell-U 各格；performance-axis-not-run（未跑前）。

## 清理

- 本 lane 的 build/real-play-* 编译产物在离线门后删除；保留轻量日志到 build/lane-77-a1/。
- 不清理 local/、不删除正式插件、不改票面。
