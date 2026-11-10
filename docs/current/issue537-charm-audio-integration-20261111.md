# #537 魅惑生效音整合

## 范围与候选

基线`67c40962`，原PR #538 head `e1ba4d9a`，整合产品`14a2196a`，离线运行器修正后`deda915f`。产品保持原22行：在`GameActorCharmEffect.OnEffectApplied`的原PostEvent前携actor/site3，保原GameManager emitter、事件、一次本机调用与返回值，复用既有音频归属与序列；未改协议231。

共享音频夹具补GameActor/CharmEffect类型桩并保持AIActor继承；空OnEffectApplied不作为真实安装证据。独立静态核验确认原四site回归不触发这个空桩，产品栈及playback depth去重成立。

## 独立执行

执行代理只跑命令、不改源码。统一使用已指定PowerShell 7、`-NoProfile -NonInteractive`，候选根为游戏目录下`etgm-integ-1110`。下列路径相对该根，`%TEMP%`为本机用户TEMP。

| 检查 | 候选 | 结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory <候选>/src -OutputDirectory %TEMP%/etgm-537-build-20261111-r1 -CompileTimeoutSeconds 120`，timeout180000ms | 14a2196a | exit0，419源完整编译，0错误/73警告 |
| `tests/test_authored_audio_capture.ps1 -SourceDirectory <候选>/src -Label charm537 -OutputRoot <候选>/build`，timeout180000ms | 14a2196a | exit0，191项/0失败；原四site只读IL/0失败 |
| `tests/run_charm_audio_clr.ps1 -ReviewTool <候选>/tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -Baseline 67c40962dee21d66df2e7e8d3e2ab907218d85df -OutputDirectory %TEMP%/etgm-537-clr-20261111-r3`，timeout600000ms | deda915f | exit0，四组PlanOnly/编译/Framework进程实际完成 |

第三项四组各17个固定名称断言：候选0失败；修前基线8失败；null-source4失败；wrong-site4失败。负控按**精确失败名集合**匹配，不以编译失败或进程崩溃作为通过。四个子进程exit均0，表示完整报告生成；总入口据断言判定。Cecil只读真实IL为18指令、1个`PostEvent(string,GameObject)->uint`、0 EH。

初次r1和诊断r2均exit1、cases为空：旧Harmony在PowerShell进程内`AccessTools`初始化，经`MethodInvoker.GetHandler`抛NullReference。r2保留完整异常。修正仅把同一原IL/产品模型移到独立Framework程序；四个产品文件、17检查与精确红集不变。r3真正执行后通过，旧r1/r2不改写。r1→r2失败集未缩减，r2→r3归零。

原始日志在`build/issue537-{build,capture}-r1.log`与`build/issue537-clr-r{1,2,3}.log`；结果在上述TEMP各`result.json`，r3内含各组完整CHECK。临时六源目录的Git探测会打印`not a git repository`，完整候选有明确Git基线；它不代表编译或模型失败，也不隐去该输出。

## 独立核验与判定

产品及取源核验与执行分离；运行器另由独立静态核验，确认只把游戏程序集作为Cecil数据、只加载fake边界候选，每组独立进程，编译/进程失败先拒绝，再核精确断言。完整产品及共享夹具自14a2196a后未改；后两次提交仅测试运行器。

本轮可补S2离线/构建项；进度**2/4（本轮+1）**。按用户最新口径，合入后关闭功能Issue，不做实机。未安装真实游戏Harmony、未执行ApplyEffect、运输/播放/听感/正常刷新与再施加；R1/R2保持未勾。未用WINDOW，N/T不适用；未部署或发行。

## 清理

三轮新入口已清私有生成源码和模型DLL；r3还清独立程序及依赖副本，保留最小报告与原始失败日志。完整产品DLL暂作本候选输入保留；旧捕获生成物按实际依赖退役。此前被拒TEMP和local保护范围不重试。主检出已有用户与其他会话改动不纳入本票。
