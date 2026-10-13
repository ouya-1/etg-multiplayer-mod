# K2 时钟夹具主审记录

记录时点：2026-10-13 13:21。关联 Issue：[#8](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8)
及 [#21](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/21)。
本次核对基线为 `12a626adaf552adaefff68fd8b744cb9784acde8`，产品候选尚未提交。
主协调只审查、独立验证和同步记录，修复由原 K2 工作者实施。

## 验收边界

V04 Smoke 已独立复跑通过，但不含 P05，也不是五个旧套件全部通过。
S2 只执行到编译失败，没有运行其夹具；三个 Host 套件仍待验证。
本记录不接受整个 B/J 联合产品候选，不更改 Issue 的原生、Steam、四端和性能要求。
没有启动游戏、部署正式插件或执行 Unity/Wwise 原生方法体。

## V04 因果与结果

此前两次获准轮均为 `42/1`，失败和原回执保留：

1. 流登记在 `100000 ms`，查询误用 `110`，健康对照得到 `-99890 ms`。
2. 查询改成 `110000 ms` 后，超过 `StreamStaleMs=2000` 的有效窗口，健康对照得到 0。
3. 当前夹具统一帧的 `BeginFrame`、`EndFrame` 和流查询到毫秒域，两个对照均查询
   `100500 ms`；夹具时钟和 transfer/tracker 的秒域不变。原挂起 `== 0`、
   健康 `> 0` 断言保留，实际结果分别为 0 和 500。

主审独立运行 `tests/test_v04_producers.ps1 -Smoke`，整体 `exit 0`：
`V04 checks=42 failures=0 findings=2`。两个 findings 仍描述既有的传输失败放弃整份 baseline
以及恢复重新发送已接受片段的行为，不因本轮通过而关闭。

| 输入 | SHA256 |
| --- | --- |
| `tests/test_v04_producers.ps1` | `145DECFBDDA7F73C602A99D28E94AFADB2134B6B60F5495F12C1B0B83BB1A8A4` |
| `tests/V04ProducerTests.cs` | `9E4CE9E109050CB293AB5A4CC3B70EC07FBA73EE9D0FC8CA54A8783437CD83C4` |
| `src/EtgMultiplayerProtocol.cs` | `70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213` |

独立回执：
`C:\Users\17559\AppData\Local\Temp\etgm-k2-v04-9ac02c7bac4e421584fb80d6b7cea518\k2-harness.json`，
38980 B，SHA256 `F6F492DFAF339E7768E465D72A17373D07D35DEE3D95900B480A2258541B7EB5`。
32 项输入记录，`drift=[]`、`problems=[]`、`liveness=CLEAR`。
编译子进程 34072、夹具子进程 18488 均为 `exit 0`、`EXITED`，两路流已排空。
逐源和生成物身份、完整 stdout 保存在该回执中。

独立轮实际宿主为 WindowsApps PowerShell 7.6.6，而非工具调用所请求的 verified 路径，
没有使用 Windows PowerShell 5.1。主审另以显式绝对路径子调用验证：
`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`
实际为 7.6.5，SHA256 `362A356CE7F0940EC74F73A8FC2C990A2CC24A38A11C90BBD8ECA947110AD139`。
后续调用使用该绝对路径和 `-NoProfile`，不把期望路径填成实际进程身份。

## S2 编译失败

主审核对 S2 与 V04 的 15 个 K2 helper AST 文本一致，且 S2 夹具仅把帧的秒值转换为
`nowMs`，随后批准一轮默认 FULL_SUITE。该轮显式调用 verified PowerShell 7.6.5。

| 输入 | SHA256 |
| --- | --- |
| `tests/test_s2_integration.ps1` | `537BF117149E38E248386346A57C0292DA79C274DE0DE335A332E9502BE8F8D6` |
| `tests/S2IntegrationTests.cs` | `0BBEA257B7AA3DADA0396047D0374BFBE1A895E72732E9E087FF33DFF9BF063C` |

编译子进程 33128 为 `exit 1`、`EXITED`、EOF 已证。生成的
`inputs/src-ProductMethods.cs` 第 421 行报 `CS0103`，缺 `ClearPlayerShotState`；
第 446 至 450 行报 `CS1061`，Peer 缺
`loadedFloor`、`layoutFloor`、`layoutHash`、`layoutJudgedFloor`、`genAuthoritySend`。
入口在 `tests/test_s2_integration.ps1:625` 报 `Compile failed`。
没有 `s2-run`，因此不能由没有针对 `Tick` 的编译错误推导其运行时正确。

失败回执：
`C:\Users\17559\AppData\Local\Temp\etgm-k2-s2-45a48d1a524748a79fc1ffe9d1b042b3\k2-harness.json`，
39330 B，SHA256 `3EB04D8012FC6049DA57A78D7DD68D27C95F04F9052559EF80A3DB8C3A757C74`。
`status=FAIL`、`drift=[]`、`problems=[]`、`liveness=CLEAR`。
K2 继续在原 S2 夹具的 partial 内补真实字段形状和可观察的跨模块调用边界，
不删除产品分支、不改共享 V04 输入、不把空桩当完整玩家射击验收。

## 清理与保留

| 范围 | 实际前后文件字节 | 处置 |
| --- | --- | --- |
| 主审 V04 新根 | 回执前 `1548034 -> 14932 B`；回执落盘后为 3 文件、53912 B | 已删除 22 个生成文件，共 1533102 B；保留 `clock-provider.json`、`inputs.csv` 和包含完整输出的回执。 |
| S2 失败新根 | 回执前 24 文件、1544287 B；回执后 25 文件、1583617 B | 0 删除，供当前编译缺口核对。整根保留尚未证明最小，重复生成体和可重建输入仍待逐文件审查，不能将 runner 的 `cleanup=DONE` 解释为已清空。 |
| 两处 V04 旧失败根 | 分别 25 文件、1586012 B 和 25 文件、1586579 B | 定点清理被消费者门拦停，`BLOCKED`、0 删除；不更换过滤规则重试，不改写旧回执。 |

两处旧失败根为
`C:\Users\17559\AppData\Local\Temp\etgm-k2-v04-a6c78046640541c9805f0dfadeddb637`
和 `C:\Users\17559\AppData\Local\Temp\etgm-k2-v04-a49c0c6539944823ab3fcc1fe946c14a`。
旧根拦停时所见 PID 5068 后来消失不构成重试许可。没有删除 `local/`、
正式插件、游戏资源、配置或存档。

对应 Gitea #8 comments 399、403、405 保存审批、失败及独立复跑的时间边界。
后续结果追加记录，不把本次通过、失败或清理事实改写成更大范围的成功。
