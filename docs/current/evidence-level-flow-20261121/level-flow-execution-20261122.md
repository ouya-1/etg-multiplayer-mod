# 流程独立执行与清理报告

2026-11-22。执行者仅运行指定命令，不改产品/fixture，不操作 Issue、commit、push。PowerShell 7、login:false；未运行游戏、未用 WINDOW。以下为已结束检查的汇总，本次写报告未重跑。

证据根目录：`C:/Users/admin/AppData/Local/Temp/`。各输出中的原日志/result 保留；静态、离线 CLR、编译不代替 Unity、Steam、全剧情或像素验收。

## #1360

- 候选 `4970ef69`：`etgm1360-entry-r1` 正控 324 checks / 0 failures，编译/业务/runner exit=0/0/0。
- 九项新负控均编译/业务/runner exit=0/1/0、唯一相关 FAIL 精确匹配、无 INFRA。按指定顺序截至首 FAIL 的 checks：capture-after-filter 171、fall-unbound 171、respawn-unbound 313、immunity-missing 171、ordinary-pit-immune 165、player-unbound 311、data-unbound 316、missing-respawn-install 313、missing-immunity-install 171。两个 respawn 负控命中实际返回动画的自身绑定 scope 断言，不冒称命中更早的伤害断言。
- `etgm1360-build-r1`：550 源、63 PNG、18 引用，编译/runner exit=0/0，0 错误、100 警告，未 RetainCandidate。
- Ghost form：5 组源码契约及 10 项内存负控 PASS，exit=0，仅静态。Ghost lifecycle：exit=1，旧断言缺 `RequestNativeGameOver`，后续负控未运行；FAIL 原样保留，不修产品。Ghost 与新增免伤 transpiler 的真实 Harmony 组合未验，保留 ApplyDamage 的 IL 证据较弱。
- PitCamera r1：三变体均 CS0103，缺 `recoveryProtectedPlayer` / `recoverySavedPreventDamage` 桩字段；编译均 1、业务 NOT RUN、runner 1，作为 fixture INFRA 保留。获准补声明后在主集成树新执行 r2：三变体各 13 项，编译均 0、业务 0/1/1、失败 0/3/2、runner 0，指定负控命中。r2 不改写 r1。

清理：Entry、九负控、build 的自动清理及两 Ghost 静态输出已核无生成源码/二进制，保最小日志/result。`etgm1360-pit-camera-r1` 仍有 3 份生成 `.cs`；`etgm1360-pit-camera-r2` 仍有 3 份 `.cs` 和 3 个 EXE。定点删除此前被策略在启动前拒绝，记 BLOCKED，不绕过；四份日志/result 各自完整保留。

## #1361

- 产品集成 `f9502d12` 的旧相邻：Outcome 36/0；BossDeathView 173 项及 8 项精确负控通过；Guide/Convict 仅静态 57/42 项通过；full-r1 为 551 源、0 错误、100 警告，runner 0。
- Settlement/Book r1 均编译 CS2007、exit=1，业务未运行，原结果保留。array 修订集成 `0dcd7f0d` 后，新 Settlement r2 296/0、Book all r2 1736/0、Duration r1 55/0，三项编译/业务/runner 均 0/0/0。
- Terminal r1：112 成员提取后 133 条 CS0103，INFRA_COMPILE_FAILED，编译/runner=1/1、业务 NOT RUN，未跑负控。常量抽取修订后 r2：186/0、编译/业务/runner=0/0/0；原 13 负控均 0/1/0、唯一精确 FAIL、无 INFRA。
- 测试修订 `492a7b7b` 集成 `cc2921eb` 后 r3：255/0、编译/业务/runner=0/0/0，115 成员绑定、0 编译错误、33 警告。新增 actual Finish、限定清场调用顺序、late DeathView Begin/Handle/Tick 断言通过。新 reset 负控（review）22 项至首 FAIL；受影响 finish/death-view 新 r2 分别 11/15 项至首 FAIL；三项均 0/1/0、唯一精确 FAIL、无 INFRA。原 r1/r2 和原负控未覆盖或重跑。
- compat333 落 `0a832f5c`：admission 30/0、编译/业务/runner=0/0/0，Hello 与 assignment 均精确拒绝 332；协议同步 9 项、exit=0，wire255 / PluginVersion 0.333.0。Opcode r1 缺默认 Roslyn 目录，setup INFRA exit=1 保留；使用现役显式 ParserDirectory 新 r2 exit=0，245 声明对、219 值全可达、policy 218 行/reasons=0，未运行 SelfTest。
- `etgm1361-full-r2/result.json` 实际存在：源 `0a832f5c`，551 源、63 PNG、18 引用，编译/runner=0/0，0 错误、100 警告，compiler EXITED/drained、未 RetainCandidate。后来 `04c46675` 与该检查源码/测试及相关构建入口无差异；不把旧 result 的 sourceHead 改成新 HEAD。

清理：333 admission/协议/opcode/full 输出均无生成物；full-r2 仅留 result.json。四个已独审 Terminal 输出的删除再次被策略在启动前拒绝，清理 BLOCKED：

- `etgm1361-terminal-r3`
- `etgm1361-terminal-reset-r1`
- `etgm1361-terminal-finish-restores-waiter-r2`
- `etgm1361-terminal-death-view-after-pause-r2`

上述各目录仍有 `TerminalSettlementNative.cs`、`TerminalSettlementProduct.cs`、`TerminalSettlementTests.exe`，以及 0Harmony / MonoMod.Utils / MonoMod.RuntimeDetour / Mono.Cecil 四份复制 DLL；保留 compile.log、test.log、runner.log、result.json。删除进程未启动，无 shell exit code、无删除发生。原 Terminal r1/r2/负控生成物此前保留供审阅；其他旧 Book/清理 BLOCKED 未处理，不能声称整轮全部清完。

核验均使用已确认的绝对 TEMP 子路径，owner 为 BUILTIN/Administrators，祖先及输出内无重解析点，相关活跃进程消费者为 0；删除前还核运行时模块无自有输出依赖。未触碰正式插件、资源、存档配置、local 或历史 BLOCKED；未以清理改变测试结论。

## 交接边界

用户已告知 PR1362 合入 main `873a34e5`，#1360/#1361 按源码口径行政关闭 2/3，实机未验；这不是本执行者新增实机验收。所有已执行 job 均终态，无待恢复进程。#1363 尚未执行，等待 final worktree 集成及 compat334 handoff，不自行运行未提交 worker 输入；届时按限定 fixture/负控、full、兼容/协议范围接续。
