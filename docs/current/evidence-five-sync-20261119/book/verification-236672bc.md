# #1270 Book 交接独立首轮

后续 `8b8b5580` 修订执行结果见 [r2](verification-r2-8b8b5580.md)：Book1159/0+九负控，Menu636/0+两负控。以下首轮两 INFRA 记录原样保留，不将旧失败改写为通过。

2026-11-19，**PARTIAL / INFRA：Book 正例与菜单 all 均编译成功，但测试分别以退出 2 结束；PersonalPause 静态 17 项通过。** 没有宣称 Book 生命周期或菜单运行回归通过。两处完整异常已即时回报主控，执行者未修改产品/测试。

## 输入与执行

启动核实 `C:\Users\admin\AppData\Local\Temp\etgm-personal-book-handoff-20261119` 是实际 Git 根，HEAD `236672bc5db8b8b3181bb4deff7ec5d996eb2116`，工作树干净。PowerShell 7.6.5、exec `login=false`、子脚本 `-NoProfile`。游戏和 decompiled 默认路径已核为主仓实际安装路径，四个所需原生输入存在。

| 命令 | 脚本 / 编译 / 测试退出码 | 实际结果 |
|---|---|---|
| `tests/test_personal_book_handoff.ps1 -SourceDirectory <Book树>/src -OutputDirectory <新TEMP>` | 1 / 0 / 2 | [原结果](positive-236672bc-result.json)：21 条 PASS 后 INFRA，无业务 FAIL；不是 21 项整体通过 |
| `tests/test_personal_menu_input.ps1 -SourceDirectory <Book树>/src -OutputDirectory <新TEMP> -Scenario all` | 1 / 0 / 2 | [原结果](menu-all-236672bc-result.json)：Harmony 安装失败，0 条检查 |
| `python -I -B -X utf8 tests/test_personal_pause_static.py` | 0 / 不适用 / 0 | Ran 17 tests；OK，仅静态源码 |

[execution-236672bc.json](execution-236672bc.json) 记录完整命令、时刻、退出码、完整 INFRA 堆栈及编译诊断。正例未通过，按先正例原则不启动九个 Book 负控；菜单 all 在公共安装路径失败，loading/level-clear 两负控不重复同类 INFRA。它们全部 **NOT_RUN**，不当作负控命中。

原始输出：

- Book：`C:\Users\admin\AppData\Local\Temp\etgm-book1270-positive-20261119-05ef2ca2`。
- Menu：`C:\Users\admin\AppData\Local\Temp\etgm-book1270-menu-all-20261119-24903759`。

各目录的 compile.log/test.log/command.log 保留本机；静态输出位于 Book 目录 personal-pause-static.txt。仓库没有复制原始日志、生成源码或 DLL。

## 完整具体诊断

Book 正例编译 0 错误、1 条 CS0414 警告。测试在准备后续场景时抛出：

```text
INFRA System.ArgumentOutOfRangeException: 索引超出范围。必须为非负值并小于集合大小。
参数名: index
   在 System.ThrowHelper.ThrowArgumentOutOfRangeException(ExceptionArgument argument, ExceptionResource resource)
   在 AmmonomiconController.<HandleOpenAmmonomicon>d__0.MoveNext()
   在 UnityEngine.MonoBehaviour.Step()
   在 EtgMultiplayer.EtgMultiplayerPlugin.StepBook(AmmonomiconController book, Int32 count)
   在 EtgMultiplayer.EtgMultiplayerPlugin.Prepare(String phase)
   在 EtgMultiplayer.EtgMultiplayerPlugin.HandoffCases(Boolean death)
   在 EtgMultiplayer.EtgMultiplayerPlugin.Main(String[] arguments)
```

runner 第 143 行报 `Unexpected result; see test.log.`。已执行的最后场景为 host/opening/death，之后 `Prepare` 推进书动画时失败。夹具 `PersonalBookHandoffTests.cs:61` 调用 `StepBook(book, 35)`；原生 HandleOpenAmmonomicon 在帧推进时索引动画列表，夹具 frames 与时间由 PersonalBookNativeStubs 提供。这里只读定位，未宣称已经确认全部根因或自行改时序。

Menu all 编译 0 错误、4 条警告。测试抛出 `INFRA HarmonyLib.HarmonyException: IL Compile Error (unknown location)`，内层再次 HarmonyException，根异常为 `System.InvalidProgramException: 公共语言运行时检测到无效的程序。`。堆栈经过 RuntimeHelpers._PrepareMethod、MonoMod.RuntimeDetour 的 PrepareMethod/Pin/Detour、ManagedMethodPatcher.DetourTo、PatchFunctions.UpdateWrapper、PatchProcessor.Patch，最后为 `InstallPersonalBookHooks → InstallPersonalPauseHooks → Main`。完整堆栈在 execution JSON。runner 第 213 行报 `Menu baseline failed; see test.log.`；没有进入业务断言，不能归为某个负控已检出。

## 边界与待冻结组合

专属 Book 夹具计划提取 PauseRaw/DoGameOver、OpenInternal、开关/翻页/queuedUnlock、书签协程及 PageRenderer.Disable 并使用真实 Harmony；本次只部分进入后因 INFRA 中止，未完成全覆盖。旧菜单夹具保留 book/engine 端点，不能代专属生命周期验收。两者都没有 Unity 引擎调度、资源加载/销毁、GPU/像素或真实网络证据，未用 WINDOW。

按主控最新要求，最终共享源码冻结后组合需另跑 `tests/test_opcode_reachability.ps1 -Detailed`，检查实际 AST/值归一及 Crest 完整 envelope 路由。主控报告已补 World.IsWorldPayload 的 CrestOfferingWire.Message；目前 shared Reconnect/HostContinuation catches 与 World 改动尚待冻结，本执行者未读跑该未冻结组合，也未重跑全量编译。既有 Crest handler129/持久79 和全编译不证明白名单接包，不能代最终 opcode/full-envelope 验证。已知旧失败须另记，不修无关项。

## 清理

Menu runner 已 `DELETED_SCRATCH_LOGS_RETAINED`，只读核验登记 scratch 均不存在。Book runner 没有自动清理；执行者先核自有文件绝对路径/祖先无重解析、所有权、活跃消费者为 0，随后清理命令被自动审批审查拒绝，仅返回 `blocked by policy`。命令未执行，文件仍保留原 TEMP，未换方式重试；见 [清理记录](cleanup-236672bc.json)。旧轮次已拒清理未重试。

本轮只归档指定 book 证据目录，未修改集成共享源，未提交推送、写 Gitea、部署或运行游戏。
