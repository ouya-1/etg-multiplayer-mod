# 压缩后继续任务提示词（2026-09-12 01:05 生成）

> 用法：上下文压缩后，把下面 ```text 代码块内的内容整段发给我（ZCode），即可无缝继续。

```text
继续完成目标。先读三个文件再动任何东西：
- multiplayer_mod/PROGRESS.md 顶部「★ 压缩后立刻执行 ★」块 + 其下的 2026-09-12 01:05 块（含改动文件清单）
- multiplayer_mod/PROJECT_STATUS.md 顶部指针块
- multiplayer_mod/docs/adversarial-review-2026-09-11.md §7（五项行动）与 §6（口径裁定）

【背景一句话】审查判定「现有 PASS ≠ §11.4 发布通过」；我按其 §7 顺序完成了行动 1–5 的全部实现（行动 5 有 2 项按审查要求留作独立候选），
全部纯逻辑/夹具级验证与两个测试 DLL 静态编译已通过，但【一个游戏实例都还没跑】。

【当前状态（必须原样核对）】
- build == deployed == SHA256 `6EE1FFBA2160CC718CD2804DCD99E7CF8C3202AF176DB36ADB76BBC5A654902`（build/EtgMultiplayerMod.dll 与 BepInEx/plugins/EtgMultiplayerMod.dll）。
- dist/EtG联机Mod_v0.8.4.zip 内 DLL 仍是旧的 `7F5FF2E7…`（三处哈希未一致，等整轮通过后再重打）。
- 未跑：run_runtime_smoke（当前构建；⚠️ 该 runner 自 2026-09-21 起废弃、改用 build/compile-fixture-check.ps1 与 tests/run_four_player.ps1，见 tests/runtime-smoke-status.md）、四开整轮（19→20 用例）、dist 重打。
- 用户已明确表示：「先压缩上下文再跑」——即压缩后【可以直接开始跑】，不需要再问一次许可。

【压缩后立刻按顺序执行】
1) 确认 `BepInEx/plugins/EtgFourPlayerScenario.dll` 不存在（runner 拒绝覆盖），确认没有 EtG 进程在跑。
2) 跑离线门（不部署、不起游戏，即刻可跑）：
   powershell -NoProfile -ExecutionPolicy Bypass -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\compile-fixture-check.ps1"   # 夹具全表编译，期望 EXIT=0
   powershell -NoProfile -ExecutionPolicy Bypass -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_r1_contracts.ps1"        # 期望 PASS 214/214
   powershell -NoProfile -ExecutionPolicy Bypass -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\run_orphan_counterexamples.ps1" # 期望 passed=51 failed=0
   ⚠️ 原第 2 步的 `tests\run_runtime_smoke.ps1` **自 2026-09-21 起废弃**（只打印废弃横幅并 exit 2；它的
   runtime tests 仍用 `IPEndPoint` 当 peer 表键，产品已是 `Dictionary<PeerHandle, Peer>`）。要跑真实进程用
   `tests\run_four_player.ps1 -Scenario <name>`；判定与替代路径见 `multiplayer_mod/tests/runtime-smoke-status.md`。
3) 跑四开整轮（20 用例，约 100–120 分钟；运行期间不要改 tests/、不要重建 DLL、尽量别用电脑）：
   powershell -NoProfile -ExecutionPolicy Bypass -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\run_b10_round.ps1"
   结果在 build/b10-round-summary.txt（含 MANIFEST / LOAD-LADDER / LOAD-RATIO 行；有失败会写 B10 FAILED 并 exit 1）。
4) 全绿后重打 dist：条目用正斜杠（doorstop_config.ini / winhttp.dll / 安装与联机教程.md / BepInEx/…），
   并核对 build==deployed==dist 内 BepInEx/plugins/EtgMultiplayerMod.dll 三处 SHA256 一致。
5) 把实测数值（帧/收包分位数、清房数与 validSec、LOAD-LADDER 判定、内存趋势、dist 哈希）回填 PROGRESS.md 与 PROJECT_STATUS.md 顶部。
6) 报告分五项，不要合成一个「全绿」：①实现完成 ②本轮候选局部通过 ③完整计划验收 ④分发包一致 ⑤真实四机/公网验证。

【若整轮失败，按 PROGRESS.md 顶部块里的「失败优先检查顺序」排查，不要放宽门槛，改完必须说明理由与前后数值】

【硬性约束（沿用）】
- 编译/部署只用 build_and_run.ps1 -BuildOnly|-DeployOnly；游戏在跑时脚本会拒绝部署；csc 非确定性，重建后哈希必变，三处哈希只能同源比较。
- 不要把「只改文档」「放宽断言」「已修未复跑」当完成；报告如实。
- §6 剩余两项（源端 sampleSimTime/跨机时钟映射、玩家位置序号）要另开候选构建，不与本次验收混在一起。
```
