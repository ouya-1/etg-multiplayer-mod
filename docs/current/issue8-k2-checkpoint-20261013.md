# K2 接续检查点（#8/#21 离线夹具时钟与闭包预查）

- 原 Task `task_0dc440580d38` / Dispatch `ctx_6f82641bf874` / term `term_0691afc8-4acd-46ac-b289-855cef8fe3f8`；任务尚未完成，未发 worker_done。
- 本检查点只记录**已核实事实**；未执行的动作一律写"未做"，不写成已完成。
- 检查点基线：`1231847e342e6a5b8f6a0eaab6e518cdbf4f1d18`；以下未提交候选不是已接受产品，接续前仍须 fetch 并核实当前源码。

## 1. 身份（轮换前工作区实测）

5 个 runner（本轮 csc.rsp 全引用围栏补齐后）：

| 路径 | 字节 | SHA256 |
| --- | --- | --- |
| `tests/test_cannonbalrog_smoke.ps1` | 76723 | `6935177CBF534DCE4D72FB3CE30D8EF65FCF6AF003AE08904CC31011BA3207B2` |
| `tests/test_demon_wall_death.ps1` | 79665 | `8F6558C248073747693D6B780AF7B00753AFB0D20238C483CA54D854F73FDF1C` |
| `tests/test_mine_flayer_trails.ps1` | 77518 | `FE49EB41079C1654BD814D7A0025E853F4570501FD0617789F808F8D12C48317` |
| `tests/test_v04_producers.ps1` | 41224 | `1AB605F772E0B2BD66EF80C421813EE2E1F987551F915E1BEEDB31953D2D6867` |
| `tests/test_s2_integration.ps1` | 40714 | `CF98F54179323E076087AC1570F9F73A79D785C32BDF5FB85D1A126B722140D2` |

3 个 fixture：

| 路径 | 字节 | SHA256 | 状态 |
| --- | --- | --- | --- |
| `tests/S2IntegrationTests.cs` | 30041 | `359DA3D3EA99A23C7802A178E2A19731942E3A39B652483CB29B4462191C1432` | 已补 5 字段 + `GenAuthoritySendState` 镜像 + `ClearPlayerShotState` spy |
| `tests/V04ProducerTests.cs` | 33815 | `9E4CE9E109050CB293AB5A4CC3B70EC07FBA73EE9D0FC8CA54A8783437CD83C4` | frame 用 `nowMs`、两处 query 共享 `controlNowMs=100500` |
| `tests/SendBoundaryTests.cs` | 29893 | `2E80519BF062532AF472CEE3B337719D393F92D94C26CB63FCBA64234B5C0F4E` | **未改**（V04 冻结参照，S2 仅内存补丁成 partial） |

产品源：K2 自报未修改产品；共享工作区中其他工作者的产品改动不归入 K2。`src/EtgMultiplayerProtocol.cs` 为 BOM 恢复后的 `C3C742C425D414FEA4EAA8FDC2D5D4554D148A542AA25E744F0968699AA13AA6`。主审已重新核对上表 8 个文件的字节数与 SHA256。

## 2. 实际运行与清理（历史，不改写）

- **V04 工作者 `-Smoke` 单轮：PASS** `V04 checks=42 failures=0 findings=2`；根 `%TEMP%\etgm-k2-v04-720e2aeef35a418a94585686c8e81422`，回执 SHA256 `DF7BD9AC1F350E46356F0ED7B866E08ECD08A6D8F5D918ABB1520E4FC2A6E18B`。PASS 轮策略清理 `removed=22 removedBytes=1533102 retained=2`，终态 3 文件/53930 B。关键行 `P03 control healthyStream governorWaitMs=500`、`governorWaitMsAfterSuspend=0`。与 Gitea #8 评论 405 的主审独立轮分开记账。
- **V04 早期两轮失败根**：`etgm-k2-v04-a6c78046640541c9805f0dfadeddb637`（25 文件/1586012 B）与 `etgm-k2-v04-a49c0c6539944823ab3fcc1fe946c14a`（25 文件/1586579 B）——**BLOCKED、0 删除、绝不重试**。
- **S2 编译期失败轮**：`etgm-k2-s2-45a48d1a524748a79fc1ffe9d1b042b3`，25 文件/1583617 B，`removed=0 retained=24`（失败轮保留待定位）。
- **S2 主审实跑**：`15/0`，`csc 20960` / `fixture 12072` 双路 `EXITED+drained`，18 项原输入再哈希一致。回执 `C:\Users\17559\AppData\Local\Temp\etgm-k2-s2-66918d7cc0fc4132bfe67d5bc1b02bea\k2-harness.json` 为 44981 B / `C872D8EF21BA79C1D0ADB81F4296500CD72F5E3BBAB3CF28BC5B76005884C160`。清理前 27 文件/1772304 B，删除 25 文件/1754178 B 后保留 2 文件/18126 B，再写回执后为 3 文件/63107 B。**注意**：该结果的围栏只覆盖 3 个框架程序集，`csc.rsp` 37 引用覆盖从本检查点所列 runner 新 SHA 起才生效，旧结果不得当作新 runner 的验证。详见 Gitea #8 评论 419、420。
- 13:11 V04 / 13:16 S2 两个旧根的来源归主审，K2 不再按时间推猜。

## 3. 工作者静态预查（尚未独立复跑）

- Cannonbalrog 基线 case 闭包：**22 trees / 38 refs**（mscorlib + `csc.rsp` 全量，实测 37 项全部存在），`OutputKind.ConsoleApplication` 不传 `WithMainTypeName` → **ERRORS=0**（自然发现 `tests/CannonbalrogSmokeTests.cs:501 public static int Main()`）。
- Cannonbalrog `real-engine-api` 分支：**15 trees / 8 游戏程序集（仅 metadata，`-nostdlib+`）→ ERRORS=0**。
- S2 当前 13 项 csc 源闭包（含 AST 内存重建 `ProductMethods` + 活补丁 fixture）→ **ERRORS=0**。
- 全部变异锚点（254 条，变量按 runner 自身命名求值）：**zeroHit=0、noOp=0**；但 **multiHit=6**：`capture-sample-timestamp(2)`、`sender-pinned-frame(3)`、`visual-clock(2)`、`visual-failure-cleanup(2)`、`capture-generation(2)`、`replay-owner-limit(2)`。
  **更正**：runner 对 `hits != 1` 会直接 `throw`，所以这 6 条会让正常单轮中止，必须逐条改成"恰 1 命中"。
- 三个时钟锚点（`host-reserve-units`/`host-settle-units`/`host-phase-units`）复核：各 `hits=1` 且非 no-op。

## 4. 未做 / 未核（不得写成已完成）

- 6 条 multiHit 锚点的唯一化改写：**轮换时尚未落地**。旧会话尝试过一版脚本，因自身数组表达式错误及 NOOP 守卫未完成；`tests/test_cannonbalrog_smoke.ps1` SHA 与上表一致，未变。旧会话列出的候选跨度仍须在真实源复核：`capture-sample-timestamp`（取 `frame.Sequence` 前一行）、`capture-generation`（取 `Coroutine routine = …` 后一行的 reset 站点）、`visual-clock`（取 `SetParticles` 后一行）、`visual-failure-cleanup`（取 `root.SetActive(true);` 起三行）、`sender-pinned-frame`（取 `owner.Latest = new Blob …` 前一行并保留原 `DropFlight` 前缀 after）、`replay-owner-limit`（取 `TryGetValue(header.EnemyId,…)` 后一行）。
- Demon / Mine 两个闭包：原生适配重建已与 runner 自断言逐一致（demonwall `refLocalMatches=5`、mineflayer `=4`），但**闭包级 `GetDiagnostics` 未完成**。
- 误 `Invoke-Expression` 的副作用：**UNKNOWN**。可核验事实：pattern `(?ms)^\$inputs = foreach \(\$path in @\(.*?\)\) \{`、span chars 31094..32094、`tests/test_demon_wall_death.ps1` 第 516–525 行、目标为 `$inputs` 头；`etgm-k2-dw-*` 目录数 0，但目录数 0 不证明其它路径零写。

## 5. 下一具体动作

1. 在 `tests/test_cannonbalrog_smoke.ps1` 内把上述 6 条锚点改成恰 1 命中的精确上下文跨度（保持原 fault 意图与 FAIL 标签，非 no-op），改后重跑 254 条统计应为 `zeroHit=0 multiHit=0 noOp=0`，并报新 SHA。
2. 用同一姿势收口 Demon / Mine 闭包（各自真实源清单 + 自有的原生适配变换表达式，只在内存），报 `trees/refs/ERRORS`。
3. 只静态 / 内存 `GetDiagnostics`；**无 Emit/csc/exe/Temp/删除许可**；不改产品源；不新开任务；旧 BLOCKED 路径绝不重试。

## 6. 单会话轮换记录

- 2026-10-13 用户明确允许只轮换 `df251671-2a8a-4f23-8dcc-f5441dcd2b14`，A/G/H4 三个会话不动；这不是新增任务或扩大执行许可。
- 主审在上述 K2 原终端执行 `/status`，确认完整 UUID、状态空闲、上下文 766.1k/1m；`/jobs` 确认 0 运行中、40 已完成。最后静态任务 `pwsh-159` 已结束，6 个多命中锚点仍未修好。
- 旧会话已由 DSH 持久化：`C:\Users\17559\.dsh\sessions\--G-SteamLibrary-steamapps-common-Enter~0020the~0020Gungeon-multiplayer_mod--\df251671-2a8a-4f23-8dcc-f5441dcd2b14\session.v4.jsonl.zstd`，轮换前 2912877 B / `B5FA314ABB19DD99E92C889566A96AA0EF8F11294B497D109011AAC47302DBC0`；不将原始会话上传 Git。
- 采用原终端内 `/new`，不关闭终端、不重启 DSH 进程、不创建 Run/Task/Dispatch。当前 Run `run_d6efcfa69096`，主协调 `term_9d305342-7aad-4ef5-935a-72b9cf688497`，原 Dispatch 仍 `dispatched`、权限未撤销；用实时 `dispatch-show --task task_0dc440580d38 --preamble` 恢复原任务指令。
- 原终端 `/new` 已完成；随后 `/status` 确认新会话 `ea2597c8-c935-46e3-8454-00366b86093d`，初始未缓存输入/输出均 0。`worker-show` 复核原终端 incarnation `317c092e-414d-4bad-a623-21fd1197917f`、Run/Task/Dispatch 不变，仍为 `dispatched`、权限未撤销。
- 已从实时 `dispatch-show` 获取原 preamble 并附最新接续范围投递，回执 `43e22819-0517-4aca-901e-15d5c724a4d2` 仅证明 `input_accepted`。随后读屏独立确认新会话执行 `pwsh-160` / `pwsh-161`，并实际读取父 `AGENTS.md` 及本检查点，上下文约 19k/1m（1.9%），接续已产生真实工具活动。
- 首个 Git 读取遇到 `error: missing config key GIT_CONFIG_KEY_0` / `fatal: unable to parse command-line config`；这是待修复的工具 shell 环境，不是产品测试失败。主协调已通过结构化消息 `msg_853a75e41282` 限定只在当前工具 shell 临时清理异常 `GIT_CONFIG_COUNT`，不改仓库/全局配置；同时说明本地提示词改写器添加的无关文案不是用户授权。
- 轮换后四个原终端的 incarnation 均与轮换前一致。旧会话文件复核仍 2912877 B、SHA256 不变，保留用于历史追溯和必要恢复；未删除旧会话，未复制原始会话入仓库。本轮未运行编译/夹具，不生成或清理 `local/`、Temp 测试产物，旧 `BLOCKED` 未重试。
- 本轮仅完成单会话接续；原 K2 任务仍未结算，原候选继续待审。轮换不等于产品接受或完整 Goal 完成。
