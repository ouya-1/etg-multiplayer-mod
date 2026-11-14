# #974 七叶草独立离线回归

2026-11-14；测试分支 `test/clover-generation-20261114`。产品输入是主树 `etgm-backlog-20261114-b` 的 `a72a272b` 加未提交的 `EtgMultiplayerGenerationAuthority.cs` 修复，包含直接写 `genDiagSeen` 的版本。只修改 tests；不更新产品、docs、Issue、版本或部署。

## 最终结果

| 运行 | 编译退出 | 检查数 | 失败数 | 执行退出 |
|---|---:|---:|---:|---:|
| candidate | 0 | 42 | 0 | 0 |
| disabled-override | 0 | 42 | 14 | 1 |
| diagnostic-cap | 0 | 42 | 1 | 1 |

每次编译均有14条 CS0414：抽取方法需要的夹具字段被赋值但在此子范围未消费。42项由40项 CLR/实际 Harmony/抽取方法检查及2项原生 IL 静态检查组成，不能合称42项实机验收。最终脚本退出0；机器结果在 `clover974-result-20261114-r4.json`，含展开后的编译参数、可执行程序参数、失败名称和观察值。

覆盖主有客无、主无客有、双方同值；类型不是七叶草、离线、无实例、诊断窗口关闭、装配窗口关闭、缺键均保留本地结果；false 经实际 Capture/Encode/Decode 保留；实际 Open/Clear/读取判据隔离换层和 epoch；真实 Harmony 安装器为夹具 `PassiveItem.IsFlagSetAtAll` 装入前后钩子，并在夹具 `Dungeon.FloorReached` 原方法前冻结。冻结后本地统计10→11及七叶草值变化均不污染已复制快照，重复冻结不覆盖。

600条不同诊断键通过实际 `GenDiagRecord` 填满，先证明第601条普通诊断被截断，再查询七叶草 true→false，实际冻结和发布仍保留 false。负控仅把临时抽取副本中的直接赋值替换为旧 `GenDiagRecord` 调用，准确失败于 `saturated-diagnostic-still-publishes-clover`。

禁覆盖负控使用实际 Harmony 卸载七叶草 prefix，保留 postfix、Freeze及其余产品方法，执行同一套判据。14项失败包括两端拥有情况的4项（双方同值时失败原因是原方法仍被调用）、匹配楼层/epoch快照恢复的2项、8组原生生成前缀配对。不是编译错误、预设失败断言或仅匹配源码字符串。

## 原生链路证据与边界

运行时临时抽取本机 `multiplayer_mod/decompiled/RewardManager.cs` 的 `GenerationSpawnRewardChestAt`，从方法入口保留到实际 `gameObject.transform.position` 赋值，之后直接返回生成的夹具箱子。仅为C#5移除一个命名参数标签，参数顺序和值不变。反编译文本只进独占TEMP，不提交。产品覆写、记录、Freeze、Capture、codec、诊断、环境身份和查箱方法均从实际产品提取，没有复写这些算法。

种子模式七叶草分支额外消耗1次 `System.Random.NextDouble`；非种子模式额外消耗1次 Unity随机入口，两个随机流在最终夹具独立计数。普通C箱的位置x=14，A/S箱x=13.5。原生前缀实跑结合实际 `EnvironmentId` / `FreezeEnvironmentId` / `FindChestCarrySource`，证明身份失配、位置超出1/32容差及事后改位置仍受旧冻结身份影响。候选8组主客组合中A/A、S/S、C/C、随机调用数和查箱结果一致；禁覆盖实际出现A/C、S/C及反向差异。

另用 Mono.Cecil 只读本机 `Assembly-CSharp.dll`：原生七叶草谓词调用 IL offset=106，跳过额外RNG分支的终点=163，`-0.5f` 偏移=291，并存在后续 transform 写入。这两项仅是静态证据。

引擎对象、基础品质抽样、放置、布局字节、日志等是明确的夹具适配器；Unity随机入口用独立的确定性 System.Random 流替身。2/3调用总数来自本夹具的基础抽样，不冒充完整原生生成总耗随机数。未验证实际 ApplyHostGenAuthoritySnapshot 布局载荷校验、分片传输、Unity/Harmony对真实游戏方法的执行、开箱动画、掉落、全流程及多端时序。未执行Unity/game/Wwise；未用WINDOW，N/T不适用。版本字符串不作断言。产品协议内原有摘要计算作为Capture依赖保留，未新增哈希断言或身份manifest。

## 命令与早期结果

全部工具命令使用 `C:\Program Files\PowerShell\7\pwsh.exe`、`login=false`；启动读到PowerShell 7.6.5，cwd/git根为 `C:\Users\admin\AppData\Local\Temp\etgm-clover-tests-20261114`，分支正确且初始干净。执行过 `git rev-parse --show-toplevel`、`git branch --show-current`、`git status --short`、`git worktree list`、`git log -1 --oneline`。游戏目录及其祖先未找到AGENTS.md；遵守用户提供的规则。CodeGraph查询命令为：

```powershell
codegraph query 'GenAuthorityTryOverride' -p 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod' -l 4
```

最终执行命令：

```powershell
& ./tests/test_clover_generation.ps1 -ProductRoot 'C:\Users\admin\AppData\Local\Temp\etgm-backlog-20261114-b' -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -ResultPath 'C:\Users\admin\AppData\Local\Temp\etgm-clover-tests-20261114\tests\clover974-result-20261114-r4.json'
```

内部编译器为 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，参数 `/nologo /utf8output /codepage:65001 /langversion:5 /target:exe`，再带 `/out:`、4个只读BepInEx引用、实际抽取产品/native文件及 `tests/CloverGenerationTests.cs`。三个exe分别传入BepInEx core目录、原生程序集路径及 `candidate` / `disabled-override` / `diagnostic-cap`。完整展开数组见最终JSON，脚本包含实际调用；不需要启动游戏。

此前使用相同命令、不同 `ResultPath`：

- r1（无后缀）：编译退出1，CS1738（反编译的命名参数后跟位置参数不兼容C#5），未执行断言。清理所有者判断将token默认Administrators所有者与User SID直接比较而拒绝，脚本退出1。目录保留，不绕过此拒绝。
- r2（仍为无后缀；r1未写出JSON）：修正参数标签后，编译0、41项/1失败、执行1、脚本1。失败为两个选定种子均生成A，未覆盖S；不是产品失败。TEMP已清理。
- r3（`clover974-result-20261114-r3.json`）：改用种子1/3，候选41/0，禁覆盖41/14，诊断旧路径41/1；编译均0，执行依次0/1/1，脚本0。复核发现非种子模式夹具将Unity与生成随机入口合为一个流；此轮不作为该随机流结论。TEMP已清理。
- r4：拆开两个随机流、增加非种子额外消耗检查；最终42/0、42/14、42/1。早期结果在此保留，最终JSON不倒改失败。

## 清理与提交范围

r2 `etgm-clover974-offline-086c96e1d76f469a925a261dd8412197`、r3 `etgm-clover974-offline-d2a1967ae6ef4c868e5ad9de8696f5fe`、r4 `etgm-clover974-offline-64e60166160043aaac02e1aeed223b3e` 已逐次检查绝对TEMP目标、全部祖先及后代重解析点、token默认所有者、进程引用，再删除本轮抽取源码/exe。真实游戏依赖只读保留，无后续消费者依赖这些抽取副本。

r1清理仍标BLOCKED：`C:\Users\admin\AppData\Local\Temp\etgm-clover974-offline-1e06f67a93304f6aaabaafa7b1a09d2a` 留下 `ActualCloverMethods.cs` 和 `ActualNativeGenerationPrefix.cs`，没有编译exe；只读核验所有者为 `S-1-5-32-544`，等于本进程token默认所有者，无活跃消费者。该目录不纳入修正后清理逻辑的再次删除，未操作local/。

明确提交范围仅：`tests/CloverGenerationTests.cs`、`tests/test_clover_generation.ps1`、`tests/clover974-result-20261114-r4.json`、本文件。安全核验使用 `python tools/gitea_sync.py check` 及提交后 `python tools/gitea_sync.py check --revision HEAD`；差异核验使用 `git diff --cached --check`、`git diff --cached --stat`、`git diff --cached -- tests/CloverGenerationTests.cs tests/test_clover_generation.ps1`。本分支只做本地提交，交由主任务整合，不操作Issue/PR、推送、合并或版本。

最终差异核验最初因JSON的CRLF报尾空白（退出2），已仅把结果行尾规范为LF，并将脚本的JSON写入同步为LF；随后 `git diff --cached --check` 退出0，PowerShell Parser语法核验无错误，JSON回读计数仍为42/0、42/14、42/1。未因格式改动重启已结束的行为测试。提交命令为 `git commit -m "test: 七叶草生成权威离线回归与真实负控 refs #974"`，提交后核验 `git status --short` 和 `git log -1 --format=fuller`。
