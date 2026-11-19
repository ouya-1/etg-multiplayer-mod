# #1266 鼠迷宫三入口独立局部回归

2026-11-19，**最新 `64fb03e0` 专属正例 165/0，实际脚本 13 个负控编译成功并非零退出，局部机制通过。** 见 [最新执行记录](verification-64fb03e0.md)。保留此前 FloorSlot83/RecoverySaveSlot51、`aa1f6576` parser 失败及 `186b1c4b` 夹具编译失败，不改写历史；本轮未重跑 Floor/Save。共享接线、readiness 和完整集成仍未由本局部夹具证明，执行者未修源码或测试。

## 基线与命令

冻结输入：`C:\Users\admin\AppData\Local\Temp\etgm-rat-maze-authority-20261119`，启动核验 HEAD `aa1f657611cdd0309e832d5f0b75707ee998116f`，工作树干净。PowerShell 7.6.5，exec `login=false`、脚本 `-NoLogo -NoProfile`。

归档目标为集成树 `docs/current/evidence-five-sync-20261119/rat-maze/`。集成树启动 HEAD `17c2dfa7`，已有 Environment/HostContinuation/Mod/Protocol/Reconnect/TransportPolicy/World 未提交共享接线；这些内容没有参与本次测试，也没有被执行者修改。本轮只运行以下三个入口，无游戏、无全量产品编译。

| 入口及参数 | 脚本 / 夹具编译 / 测试退出码 | 结果 |
|---|---|---|
| `tests/test_rat_maze_authority.ps1 -SourceRoot <冻结树> -NativeRoot '<主仓>/decompiled' -Game '<游戏根>' -Out <新TEMP> -IncludeMutations` | 1 / 未执行 / 未执行 | [解析失败记录](rat-maze-runner-failure.json) |
| `tests/test_floor_slot_assignment.ps1 -SourceRoot <冻结树> -Out <新TEMP>` | 0 / 0 / 0 | [原 result.json](floor-slot-assignment-result.json)，83/0 |
| `tests/test_recovery_save_slot.ps1 -Source <冻结树>/src -Game '<游戏根>' -RoslynDirectory 'C:\Program Files\PowerShell\7' -Out <新TEMP>` | 0 / 0 / 0 | [原 result.json](recovery-save-slot-result.json)，51/0 |

主仓为 `C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod`，游戏根为其父目录。三个指定输出均为新 TEMP 直子：

- Rat：`C:\Users\admin\AppData\Local\Temp\etgm-ratmaze-local-20261119-15db65bc`。解析失败，runner 未创建目录或 result.json；归档记录是执行者故障说明，不冒充 runner 结果。
- Floor：`C:\Users\admin\AppData\Local\Temp\etgm-ratmaze-floor-local-20261119-38258ff6`。完整命令、编译及测试输出在 command.log / compile.log / test.log。
- Save：`C:\Users\admin\AppData\Local\Temp\etgm-ratmaze-save-local-20261119-e4a6478c`。完整命令、编译及测试输出在 command.log / compile.log / test.log。

## 具体失败与边界

Rat runner 的 `tests/test_rat_maze_authority.ps1:156`，换行开头 `-or` 处触发 `ParserError: Missing closing ')' after expression in 'if' statement.`。PowerShell 在执行脚本前失败，故没有夹具编译、业务断言或 mutation 结果；不能把它归为鼠产品业务失败，也不能声称七个负控命中。

FloorSlot 执行实际 SlotAssign 分支、AcceptWireSession、楼层描述符及等待/ready/Tick/reset 方法；本夹具把 Rat 基线视为已就绪，原生加载、输入、目的地、host snapshot、recovery、layout、transport 等由桩提供。83 项包含场景名截断、鼠层六字节答案、续局描述符答案；**不证明鼠迷宫基线接收或网络 readiness**。

RecoverySaveSlot 执行投影的实际恢复路径与 codecs，51 项包括答案 roundtrip、无效/截断答案拒绝、相同/不同答案的重连检查及存档槽隔离。native、inventory、NPC、transfer 和主要文件 I/O 为替身；测试只在自有 TEMP 创建两份合成旧格式文件，不触碰个人存档。该结果不证明真实主机续局、传输或个人恢复与迷宫汇合顺序。

**共享接线尚在进行，本轮没有测试集成树**：Environment 分派/tick/clear、恢复次序、全局协议/传输接纳及跨端链路均未验证。Rat 主夹具本身也未开始运行；完整 SystemController、同行 Warp、纸条缓存与七负控的计划覆盖不能写成本次已验。未执行 Unity、Steam、UDP、多进程、像素或全流程；未用 WINDOW。

## 清理与归档

Floor runner 已清理其生成源码/测试 exe，结果内 cleanup.blocked=null，独立只读核实二者不存在。Rat 未产生 scratch。

Save runner 不自带清理；执行者准备清理本轮自有生成源、exe、四个依赖 DLL 与合成 fixture-config 时，自动审批审查拒绝该命令，仅返回 `blocked by policy`，未给更具体原因。命令未执行，未换方式重试，产物仍留原 TEMP。见 [BLOCKED 记录](recovery-save-slot-cleanup.json)。该清理阻断不改写 51/0，未将任何清理后未运行检查记为通过。

本目录只归档两份原结果 JSON、解析失败说明、清理阻断说明和本汇总；没有复制生成源码、原始日志、DLL 或合成存档。没有提交、推送、写 Gitea 或操作菜单 PR1269。
