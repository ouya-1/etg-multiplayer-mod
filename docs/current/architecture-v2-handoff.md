# Architecture V2 接力（2026-12-19 22:02，交 Antigravity + Dot）

## 现场与恢复

- Gitea #3160、#3161、#3162 已分别按票面专项离线判据回写 2/2（本轮 +2）与评论，回读无误，均 OPEN。后续如无新增验收写 +0；不能把专项通过当作整体验证通过。除本交接及两份摘要同步外无未提交成果。**最新交接以 Goop 分支为准**，不要用 main 或会话树的旧交接覆盖。并行写集无在途编辑；仅需核实以下 Affected（22:01 实见父 PID 19816、子 PID 69700）。
- `main=origin/main=2a4d9fed1`。PR #3168 合为 `d3d3fb4b1`，#3170 目标切到 main 后核过增量（两产品、七测试、三文档）再合，两次合并各与对应分支头无差异，安全检查过；#3159、#3169 已按源码合入关票，各 2/2，非实机验收。
- 新树 `C:\workbase\etg-wt-v2-session`，分支 `fix/v2-session-cleanup-3161-3162`，基于 `2a4d9fed1`。调度/日志 `C:\workbase\etg-refactor-plan-v10\v2-3161-3162`，开发临时目录 `C:\workbase\etg-tmp-v2-session`。`base-test_*.log` 两个 exit 1：Stage5.5/6 健康 0、空槽 8192 次 9437184 B；连接测试拒绝 host.sessionAuthority。
- #3161 `de3af3ffc` 显式传插件和席位，不提前跳过空槽，17 个清理调用保序。`stage556-logger.log` 173 项过，双端逐步注入故障并令记录器抛错，8192 次健康/空槽均 0 B。`first-*.log` 中清理隔离、身份退役（含 roster）、重连广播和 W17-01 均过。#3162 `e13d80e4f` 收回 UI 三项权限为 Session 单一命令。A5 实际端口调用轨迹过，双模式无越权写，29/29 负控拒绝。A6 不再级联执行已有独立 ID，改为独立内存负控，已准入。早期 A5 旧协议限定符、A6 错配分类和空诊断集合失败见 `first/second-test_session*`，最终见 `second-test_session_authority_connection.log`、`guard-*.log`。两次代码提交均已安全检查推送。
- 会话分支头 `11a2b1747` 仅文档，独立验证树 `C:\workbase\etg-wt-verify-v2-session` 固定 `e13d80e4f`，独占 `C:\workbase\etg-tmp-verify-v2-session`。BuildOnly、Harmony（0 错误警告、30 既有例外）、Core 11/11 已过；`cecil.log` 确认实际 DLL 17 个委托静态缓存，菜单按原顺序调用（ClearPeerState 内部也释放一次）。`review/slots.md`、`authority.md` 均返回无阻断，Dot 在途 0。注意单改 Presentation 不自动选 Session，后续 UI 需显式补选。
- **在途仅一次 Affected**：21:53:30 启动，父 pwsh PID 19816，13 个实际路径。先查调度目录 `exit.log`、`affected.log`、验证树 `etg-test-lab/runs/offline/v2-session-{core,affected}.json` 和进程，日志可能直到结束才落盘。不要重复启动、杀进程或覆盖；进程消失无完整 JSON 记中断，用新输出名补跑。逐 ID 对照 #3169b 同 682 项；预期修复 3 FAIL 和 1 未准入，不是已过。#3160/#3167 预期仍败。保留 #3171 的波动，不重试取绿。
- **最新分支** `fix/v2-goop-replies-3160`，树 `C:\workbase\etg-wt-v2-3160`，直接基于会话头 `11a2b1747`，代码 `f0e46c87a` 已安全检查推送，差异仅 3 源码 + 4 测试/投影。日志 `C:\workbase\etg-refactor-plan-v10\v2-3160`，临时 `C:\workbase\etg-tmp-v2-3160`。`base.log` 失败 240 B；`first-*.log` R12C 136 项、8192 暖轮 5 次重发 0 B，逐包清空旧数组仍正确，历史 -BeforeR12C 如期两败 exit 0；W4-10 34 项 + 4 负控、R11A 50、R8A 225、I6 过。安装时补足未交付空缓冲，计数即剩余机会，发送弹出独占数组，从不可变值快照编码，不归还已交付数组。冷安装仍分配。旧未准入 M7 有 BuildPacket 旧文本和字段布局依赖，不以此改产品。未独立构建/静核/跑 Core 或 Affected，不沿用会话绿灯。
- 此刻三个功能票开放，两分支未提 PR。下一步优先核会话结果，Dot 静核 Goop 及投影，独立验证 `f0e46c87a`；可按 `2a4d9fed1..f0e46c87a` 全部实际产品/测试路径一次跑集成 Affected。会话先 PR 到 main，合入后再从 Goop 分支向 main 提 PR（确认只多 #3160 和交接，勿合回会话分支），或对完整独立验证候选统一提 PR。核主线/差异和安全检查，各票按真结果回写。无其他未集成写集。仅离线，未实机、未用 WINDOW，历史拒绝清理项勿绕过。
- `#3158` 4/4 已关，PR #3166 合入 `main` 为 `991756ece`，本地与远端已核一致。合并树与独立候选 `9285f22cb` 无差异，产品 `src/` 相对 `34fe8d50f` 未改。迁移树 `C:\workbase\etg-wt-test-migration` 分支 `refactor/unify-test-lab` 已同步，保留，不继续在该分支做产品。旧根已移除，`etg-test-lab/` 是唯一正式根。
- V2 第一项 #3159。基线 `4993da9f9`（#3158 交接），独立树 `C:\workbase\etg-wt-v2-3159`、分支 `fix/v2-cache-census-3159`，代码 `e49272b04` 仅产品诊断及 O1 两文件。仅离线，未用 WINDOW，未启动游戏/Steam/Unity，未部署。
- 验证树 `C:\workbase\etg-wt-verify-v2-3159` 同代码提交，独占 `C:\workbase\etg-tmp-verify-v2-3159` 已空；调度根下 `v2-3159/exit.log` 记录 BuildOnly、Harmony、Core 11/11 退出 0。结果在验证树 `etg-test-lab/runs/offline/v2-3159-{core,affected}.json`。按两个实际变更路径 Affected 626 过、3 败、43 未准入，退出 1。逐项比 RC109 的同 672 项，仅 O1 FAIL→PASS；#3160/#3161/#3167 仍失败，未跑另一遍 V2 Full。`v2-3159/review/` 两项 Dot 只读复核（census、coverage）已返回，未见阻断。验证/工作者在途 0。
- 第二项 #3169：`C:\workbase\etg-wt-v2-3169` 的 `refactor/v2-player-validation-3169` 从 #3168 头 `dacd1aa8d` 分出。`de5ba01d7` 修改 PacketPlayer、ActiveEffectFeedback 和 6 个直接测试；`38733d17b` 修第 7 个动态投影消费者。`C:\workbase\etg-tmp-v2-3169` 保留投影失败和修复后单项日志。B02 对照 47 个操作码、86464 次无差异；W16-05 8192 次 0 B。Cecil 比对两版 DLL，TryValidate 仅五处调用目标变更，插件转发 5→0。
- #3169 首轮验证树 `C:\workbase\etg-wt-verify-v2-3169`，日志 `C:\workbase\etg-refactor-plan-v10\v2-3169`。BuildOnly、Harmony、Core 均退出 0。受影响 682 项（`etg-test-lab/runs/offline/v2-3169-affected.json`）617/9/56，退出 1。`review/` 两项静核已返回，但实跑发现 W20-09 动态枚举了全部旧转发，已按该夹具真正经过的四个入口重接，152 项实跑通过。原候选另有 R7 5288 B、R15A 2784 B 和 Trap 6776 B，保留证据。R15A 和 Trap 两树单测 0 B；R7 同树重现 5400、3744 B；另用同进程逐树投影对照，R7 C# 语法等价、不含本次五个校验，均 0 B，尚未定位波动，不降低门限。
- 最终候选 `38733d17b`，验证树 `C:\workbase\etg-wt-verify-v2-3169b`，日志 `C:\workbase\etg-refactor-plan-v10\v2-3169\final`。`exit.log`：BuildOnly、Harmony、Core 11/11 退出 0；按两产品、七测试路径跑 Affected 621 过、5 败、56 阻塞，退出 1，无超时/遗漏。树内 `etg-test-lab/runs/offline/v2-3169b-{core,affected}.json`；682 个 ID 对照 RC109 无状态变化。失败为 #3160、#3161、#3162 两项、#3167。W20-09 及三项分配本次过，前次波动另立 #3171（未定因）。未重新跑 Full，未实机、未用 WINDOW。
- `review/` 与 `final/review/` 共四项静核已结束，最后两项查看 W20-09 及三项分配的生产依赖；没有在途任务或未集成写集。已清本轮首个验证树重复构建副本及空 TEMP，保留首次对照 JSON、日志和最终树。
- `C:\workbase\etg-refactor-plan-v10\v2-3158\codex106` 是调度根。`results/`、`review/`、`finish/`、`audit/` 对应 106a–g、107a–c、108a–b、109a–c；全部返回并复核，Dot 在途 0。`C:\workbase\etg-wt-testgov-<id>` 的原差异为已审阅输入，最终以集成提交为准，勿重新派单、套补丁或强清。反重力 `6f550c95-b287-4119-a3e3-414fec410981` 已交接，旧 w70 只读调度中止，残留 RUNNING 不代表活跃。并发总量≤10，同批至少两项独立任务，单账号≤3。

```powershell
Set-Location C:\workbase\etg-wt-v2-3160
git fetch origin
git status --short --branch --untracked-files=all
git log -3 --oneline --decorate
git diff --stat 2a4d9fed1
Get-Content C:\workbase\etg-refactor-plan-v10\v2-3161-3162\exit.log
Get-Content C:\workbase\etg-refactor-plan-v10\v2-3161-3162\review\*.status.json
Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'pwsh.exe' -and ($_.ProcessId -eq 19816 -or $_.ParentProcessId -eq 19816) } | Select-Object ProcessId,ParentProcessId,CreationDate
foreach ($ticket in 3160,3161,3162) { python -I -B -X utf8 tools/gitea_api.py GET "repos/admin/etg-multiplayer-mod/issues/$ticket" }
git diff --name-only 2a4d9fed1 f0e46c87a -- src etg-test-lab
```

## #3158 基线与边界

独立树 `C:\workbase\etg-wt-3158-rc109`，输出 `etg-test-lab/runs/offline/` 中 `build-verify-full-99ac255acd1c4d4281a70e692b43f058.json`、`rc109-core.json`、`rc109-affected.json`。调度根 `rc109/` 留 `verify.log`、`core.log`、`affected.log`、`exit.log`。独占临时目录 `C:\workbase\etg-tmp-3158-rc109`；门禁拒绝清理未证明子进程所有权的 scratch，保留阻断，不绕过。已清理本轮 NAS Job 可执行副本和临时编译日志，保留 `C:\workbase\etg-tmp-c106-main\nas-job-lifetime-rlvvtwu4\result.json`；未清历史拒绝项、其他会话或工作树。

| 验证 | 结果 |
| --- | --- |
| 本树 BuildOnly/publicized、Harmony、安装检查 | 构建通过；Harmony 错误、警告、未解动态补丁均 0（30 条既有审核例外）；安装 4/4 过 |
| Core / 历史必测 | 11/11（含 Stage1.6、Stage6.16）/ 12/12 过 |
| Affected（Profiler 样本） | 86 过、O1 失败，退出 1 |
| Full | 696 过、6 败、56 阻塞，超时/缺失/未跑均 0，退出 1。相对 `ecabb1c99` 全部 758 个 ID 一致，7 项修通、无新增失败 |
| game-dll | 12 过、1 败、4 阻塞，退出 1。完整存档夹具 #3165 有 45 条编译错误，元数据通过不代表执行；LifeOrb、#539 缺独立输入，Cannonbalrog、Raiden 受外部/原生边界限制 |
| 工具及其他 | Python 187 项过（`python -B -m unittest discover -s etg-test-lab/support/steam-evidence/offline-regressions`，依赖 Pillow）；本机假进程 NAS Job、Steam 房间策略固定 HEAD 及旧基线负控过。PolicyRelayChecks 需独立 relay 产物未执行；实机入口仅静核 |

- 6 败：O1 #3159、Goop Applied 重发分配 #3160、空槽清理分配 #3161、会话 UI 权限逃逸 #3162（两项）、R2 默认联测 #3167（收入门禁 130 及钱包重绑 13 负控过；R26A 广域投影仍缺 ActiveItemAnswer）。#3163 枪魂服务逃逸、#3164 Steam 字段 ABI 另列，不以旧结构断言当动态验证。
- 691 个已登记领域测试；5 个名称排除及 56 未准入见调度上级 `ag3158-w63/results-dots1/w63_d1_verify_unreg_matrix.md`，未准入仍报 BLOCKED。H4、H2、w6_06、Q1 退役不计通过，H3 留负控。正常通过的 MIXED 随业务实际变更处理，不全面深剥。不把旧失败改绿。中间树 `rc`、`rc108` 的 Bullat 投影回归已在最终树修复；`rc108` 的 N3 内 R15A 一次 6928 B，独立过、最终两条都过，原因未定。中间 JSON 已移交调度根 `rc/` 和 `rc108/`；核实后已移除本轮干净中间树 3158-close、3158-rc106、3158-rc108 和空的 106c/d/e、107a TEMP。未处理既有门禁清理拒绝项。

## V2 首批

1. #3159 诊断从三个服务和 `weaponsState.lifeOrb.remoteLifeOrbStates` 读当前实例，保留原标签、排序和去重。`C:\workbase\etg-tmp-v2-3159` 中 `red.log`、`red-expanded.log` 为修前证据，`o1-02.log`：C#5 975 项、禁用 10 万次 0 B。Cecil 核对 168 个根、760 条标准路径和 1 条特殊队列（非实际集合占用）。
2. #3169 的 RunStats、SpectrePhase、Vitals 0x34/0x35 和 Superhot 直接调现有 Networking 校验器。`PacketEntry` 和部分常量仍寄存其他域，后续以实际维护成本决定是否迁移；保留 Whole/Slice/Shape、错误包归属、批量 ACK 归还、Harmony ABI、借用缓冲和分配门限，不以移除 partial 为目的。
3. #3048 已关但宝箱仍 partial；#3054 开放却已抽出 CheckpointTransferFlow；#3081/#3083 拟抽类型未见，不从旧票批量重启。仅 #3109 单独合入，不接回整批 W23–25。
