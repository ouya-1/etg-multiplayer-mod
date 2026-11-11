# #750 Steam 连接阶段修复

基线：`458b5d9a`（PR748，协议248）。本次不变更协议或正式插件。修复 PR 只含本票产品、测试与本记录；共享 main 由另一个会话合并。

## 修复

`SteamLobbySession.ExpectedPeer` 是连接层的预期对端判断，先前拒绝 `OpeningTransport` / `Reconnecting`，而 `CompleteSteamClientBinding` 必须在这个判断之后才能推进阶段。现在允许这两个连接阶段通过原有身份、角色及成员检查；`AdmitPeer` 的业务阶段门不变，不在连接完成前开放业务准入。

## 本轮离线证据

执行者：主会话。产品/测试由独立编辑代理编写；固定 `wf-checker` 要求已取消的哈希回执，返回 BLOCKED、零执行，未把该记录当通过。

- 新组合测试使用真实大厅、目录成员判断、Sockets adapter、连接尝试和绑定方法，SDK 查询与业务副作用为桩。
- 第一次组合运行：编译退出0，候选5通过/5失败。原因是测试拒绝分支在 fake bridge 关闭并移除连接后重新读取 `LastConnection()`，造成空引用；产品未再改，测试保存已创建的连接引用。
- 第二次组合运行：编译退出0、测试退出0，**10通过/0失败**。内存回退相位许可的修前负控退出1，精确检出 P01 首连/P02 重连两个失败。旧失败保留，不改写。
- 现有 `SteamMembershipTests` 五源原样编译并执行：退出0，**364检查通过**。避开旧 wrapper 的哈希记录；未改测试业务。
- 私有全产品编译：**440源、63 PNG、18引用、73警告、0错误，退出0**。编译后仅修改了上述测试引用，产品输入不变。

独立静态复核：**confirmed（限定本票 S1–S3 的离线/静态范围）**。核对完整三文件补丁、候选方法及原始结果，确认既有 `AdmitPeer` 槽位准入阶段门保留、绑定阶段推进未提前、组合用例实际编入产品方法。未穷尽全部调用者或真实重连业务副作用，不声称所有网络流量授权完全不变。

## 命令与可重跑入口

PowerShell 7 固定入口：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`。

```powershell
# 从目标候选运行，输出目录必须不存在
& <pwsh7> -NoProfile -File tests/test_steam_connection_phase.ps1 -SourceDirectory <候选>/src -OutputDirectory <候选>/build/steam-connection-phase-review
# 从游戏主检出使用构建规则，SourceDirectory 固定为候选
& <pwsh7> -NoProfile -File tools/build_review_candidate.ps1 -SourceDirectory <候选>/src -OutputDirectory <TEMP>/steam-phase750-review -CompileTimeoutSeconds 110
```

本轮原始轻量结果：编辑候选 `agent-a82ff1f7cb29731c9/build/steam-connection-phase-maincheck{,2}-a82ff1f7-20261111/{compile.log,test.log,result.json}`；成员回归 `build/membership-maincheck-a82ff1f7-20261111/{compile.log,test.log,result.json}`。全编译结果：`%TEMP%/steam-phase750-build-4b-20261111/result.json`。每命令外层120秒。

组合 runner 已清理本轮生成的 CS/EXE，全产品构建也已清理编译目录；保留必要日志、小结果及活跃候选，不触碰 local、正式插件、资源或存档。

## 边界

没有实机、Steam 双账号、异地四人、部署或发行。没有 WINDOW 判定；本次全是确定性离线断言。已有真实 Steam 证据不受影响，本轮不把离线结果等同于原生联机验收。

## 最新主线四票组合

基线`d960feb3`，候选`0f31a4ff`，同时包含#750/#757/#758/#763，协议仍249。独立执行者`execute-715`运行主控固定脚本一次，未编辑产品或runner：完整**442源/63 PNG/18引用、compile0、0错误73警告**；相位候选10/0，内存修前负控compile0/run1、0通过/2失败，目标P01首连/P02重连。本轮未重跑旧membership 364。

实际命令用指定PowerShell7 `-NoProfile -NonInteractive`：`tools/build_review_candidate.ps1 -RetainCandidate -OutputDirectory <TEMP>/etgm-network-pickups-build-r1 -CompileTimeoutSeconds 150`（外层180000ms）；`tests/test_steam_connection_phase.ps1 -SourceDirectory <candidate>/src -OutputDirectory <candidate>/build/steam-connection-phase-integration-r1`（120000ms）。candidate为`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`。

轻量原始证据：`%TEMP%/etgm-triage-20261110/integrated-network-pickups-network-r1/{checks.json,product.log,connection-phase.log}`、全编译`%TEMP%/etgm-network-pickups-build-r1/result.json`、candidate下上述build目录的`compile.log/test.log/result.json`。两network runner补ACL owner及可执行路径/命令行消费者检查，排自身PID；只清本次生成CS/EXE、保日志/结果。full scratch已清，当前DLL保留。

当前独立静态复核已限定确认两network hunk共存、可见控制流、runner负控门及清理路径/full回执；读取内部日志前遇额度402，旧scope **BLOCKED/partial保留**。后续独立Opus仅读五份既有日志/结果，确认phase与heartbeat真实退出码、summary及FAIL分布，无新增执行；compile退出码据result，未读原compile.log，清理仅据回执未盘点。该窄补证不重审产品/桥接。未实机、部署、发行或WINDOW；原3/3、本轮+0，合入即关票。
