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

## a3 wrapper 修复与离线门（2026-10-24，base 7c4dfb3）

- 首窗失败原文：`INVALID(wrapper:param-binding:117)`；`Split-Path -LiteralPath $ProductPath -Parent` 在 PS7 抛 `Parameter set cannot be resolved`，1 秒零副作用。
- 修复：`Split-Path -Path $ProductPath -Parent`（现 :114）；`tests/` 全树 grep `Split-Path -LiteralPath ... -Parent` = 0 命中（修前全树仅此一处）。
- `-ValidateOnly` 的 exit 已后移到 `$argv` 组装与 `ProductPath→manifestPath` 解析之后；无 `-ProductPath` 时用 `build\validate-only\EtgMultiplayerMod.dll` 执行同一绑定并标 `productPathSource=validate-only-probe`。输出新增 `manifestPathResolved`、`authorizationFlags`、`wrapperSha256`。
- 三旗显式：`$authorizationFlags = @('-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived')` 字面量 token；native argv 用 `@($argv) + $authorizationFlags + ...` 并逐项断言；`-ValidateOnly` 输出该数组。
- 新增 `-CompileOnly`：不带 `-LaunchGame`、全新 `build/` 子目录；断言 `compileExit=0`、`RealPlayProbe.dll` 存在、`error CS`=0。

| a3 离线门 | 命令 | 结果 |
|---|---|---|
| ValidateOnly 正控（无参） | `... -ValidateOnly` | PASS：`manifestPathResolved=...\etgm-77-a3\build\validate-only\result.json`；`authorizationFlags` 三旗齐全；`wrapperSha256=BFB25A5F…` |
| ValidateOnly 正控（真实 DLL） | 同上 + `-ProductPath ...\multiplayer_mod\build\EtgMultiplayerMod.dll` | PASS：`productPathSource=argument`；`manifestPathResolved=...\multiplayer_mod\build\result.json` |
| ValidateOnly 负控 | 临时副本恢复旧 `Split-Path -LiteralPath ... -Parent` | RED：`Parameter set cannot be resolved...`（证明 exit 已过 :114；临时副本已删） |
| PS7 绑定对照 | old / new | old RED 同原文；new 返回 `C:\a` |
| tests 全树 grep | `Split-Path -LiteralPath ... -Parent` | 0 命中 |
| `-CompileOnly` | `... -CompileOnly -ProductPath ...\multiplayer_mod\build\EtgMultiplayerMod.dll -Out ...\etgm-77-a3\build\lane-77-a3\compile-20261024-0752` | PASS：`compileExit=0`、`error CS`=0、`COMPILE-ONLY NOT-LAUNCHED`=1、`RealPlayProbe.dll` 5,106,688 B SHA256 `35AFDCF6…`、EtG=0；轻量日志见 `build/lane-77-a3/compile-20261024-0752.log` |
| compile 并发说明 | 前 2 次 `REJECTED Another controlled probe is active.` | 全局 runner mutex 被其他 lane 占用（0.3s 拒绝、未编译、无游戏）；第 3 次在空槽通过，不计产品/夹具失败 |

- 修复后 wrapper：SHA256 `BFB25A5FA48DE9D794F956A8C88210CF50FCA2F0EFD885C0EBF510B83A6A6FBF` / 17,023 B / 272 行。
- 本 lane 未跑 native；Motion 窗由 prometheus 执行，`native_status=not_run` 与 `close_eligible=false` 不变。

## Native 结果（待填）

- Motion 窗：runId=⋯ / candidate SHA=⋯ / childExit=⋯ / A/B cases=3×Repeats / 失败项=⋯
- Performance 窗：runId=⋯ / frame-times p50/p95/p99=⋯ / 失败项=⋯
- 未覆盖：product-gap:boss-intro-sprite-gull-gate（src/EtgMultiplayerBosses.cs:199-233,588,791）；product-gap:toadie-child-presentation（src/EtgMultiplayerBossChildren.cs:59-71）；cell-U 各格；performance-axis-not-run（未跑前）。

## 清理

- 本 lane 的 build/real-play-* 编译产物在离线门后删除；保留轻量日志到 build/lane-77-a1/。
- 不清理 local/、不删除正式插件、不改票面。
