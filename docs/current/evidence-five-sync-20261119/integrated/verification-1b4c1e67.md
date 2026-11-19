# 整合候选全量编译

2026-11-19。**编译通过：541 源文件、63 PNG、18 引用、0 编译错误、102 警告；命令与编译器退出码均为 0。** 原工具结果：[build-1b4c1e67-result.json](build-1b4c1e67-result.json)。

启动核实集成树 Git 根为 `C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119`，HEAD `1b4c1e678ac831f6d0b9f7fc6ab8ffbf4e6435a3`；仅已有证据 untracked，src 无未提交修改。构建工具来自主仓 `b5bcfcd87561547bc00f7e82e27b66928a7886d0`，主仓既有未提交测试等内容未修改。

PowerShell 7.6.5，exec `login=false`，主仓工作目录执行：

```powershell
pwsh -NoProfile -File tools/build_review_candidate.ps1 -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integration-20261119\src' -OutputDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integrated-build-20261119-b0770188' -RetainCandidate
```

编译器子进程已退出，工具清理 compile scratch，`cleanup=DELETED`；独立只读核实 compile 目录不存在。原 command.log/result.json 留在上述新 TEMP 直子目录。

## 候选 DLL 与 IL 消费

`C:\Users\admin\AppData\Local\Temp\etgm-five-sync-integrated-build-20261119-b0770188\EtgMultiplayerMod.dll`

该 DLL 已由后续 Crest IL 夹具读取，29 项通过，见 [IL 记录](../crest/native-il-verification-1b4c1e67.md)。消费后按本轮末清要求发起删除候选及 IL 临时产物，自动审批审查拒绝 `blocked by policy`，命令未执行；现因 **BLOCKED_POLICY** 留原 TEMP，不再声称尚有本次 IL 消费待办。详见 [清理记录](candidate-il-cleanup-1b4c1e67.json)。DLL 未部署、未复制进仓库，原构建 result.json 的 RETAINED 表示构建完成时状态，保持不改。

同一集成树的 Crest 两套离线结果见 [Crest 汇总](../crest/verification-1b4c1e67.md)。全量编译只证明当前源码集可编译，不证明主控共享接线的真实网络效果、鼠局部业务通过或全流程正确；保留此前 Rat/RatTrapdoor 夹具失败。未执行 Unity/游戏、未用 WINDOW。
