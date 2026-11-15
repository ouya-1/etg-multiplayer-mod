# #1108：换主机与F9停止显式离会

基线`4f5b0b01`，产品`c98588ea`，最终输入`8df64faa`已融合Clone、NPC Gunsling与武器303，当前源码304。PR1109；3/3仅本票源码/离线。主代理实现、Pascal隔离编写夹具、Wegener执行、Noether独立静核。未实机/部署/发行，未用WINDOW。

## 修复

有效UDP目标通过地址、传输、句柄检查后，同目标活动重连原样早退；只有已有不同目标或host转client才先通知旧队伍并退出，再准备绑定新目标。未开局同目标重试保原admission attempt，不误发leave。无效目标、活动Steam改UDP继续拒绝，不先清旧会话。

提取正式关闭的通知/退休/Steam尾部为LeaveNetworkSession，供换目标、F9停止和CloseTeamRoom三个实际调用者使用。先通知原已分配席位，再ResetLocalSessionState、Steam teardown；CloseTeamRoom保Choose/UI消息，F9与换目标不强制本机加载菜单或改panel。原#709仅A诊断1/4，不能按此补B新epoch自愈/C退役binding缺证。

## 实际验证

| 检查 | 结果 |
|---|---|
| replace-r1 | 259/0，编译/测试/runner均0 |
| 16业务负控 | 各精确命中目标FAIL，编译0/测试1/runner0 |
| cancel回归 | 115/0，编译/测试/runner均0 |
| 原LAN entry | 正250/0，内置负250/40及250/64，编译均0，runner0 |
| 原LAN address | 正60/0，内置负60/12，编译均0，runner0 |
| 完整编译 | 502源码/0错误/102警告，编译与工具0，无Retain，自清DELETED |

16负控各一项失败：skip-client-notify 36/1、skip-host-notify 68/1、skip-reset 37/1、skip-retirement 38/1、skip-same-target-reconnect 26/1、same-target-retry-leaves 29/1、leave-before-validation 1/1、skip-transport-guard 11/1、reset-before-notify 36/1、steam-before-reset 37/1、skip-panel-leave 92/1、panel-load-menu 118/1、close-no-ui 83/1、notify-unassigned 74/1、prepare-before-leave 30/1、skip-remote-consumer 81/1。不是任意非零退出即视为有效。

命令：`tests/test_replace_stop_session.ps1 -OutputDirectory <全新TEMP>`，负控加对应`-NegativeControl`；cancel沿原入口。两套LAN原runner无取消的SHA检查，依既有规则输出本树全新`build/etgm-flow1108-lan-entry-r1`和`build/etgm-flow1108-lan-address-r1`，未另造runner、未触local。

## 独核与边界

完整抽取BeginClientConnection、校验/传输选择、重连及共用退出、真实主客leave消费者。F9是保留原角色条件、hosting else和完整按钮if的具名AST投影，不是直接调用按钮体冒充入口。实际包经同步SendTo端点送真实HandlePeerLeaveRequest/DropConnection/ReleaseDepartedSeat及HandleRemoteLeave；完整包鉴权、TrySendTo/真实网络不执行。

Steam端点只观察teardown入口顺序，源码另核SteamIsHostSide读HostSteamId/OwnSteamId，不依赖hosting；Reset不清该身份，禁加入早于steamLobby.Leave，Reset后满足回UDP条件。UI/LoadMainMenu、实例创建、物理、持久化、引擎服务为替身。测试含大厅/局内远端去向、两已分配成员/一未分配连接和三连发幂等，不代真实Steam收到离会或原生界面效果。尚未绑定peer的Steam加入与F9 UDP交叉属未覆盖的既有边界。

Noether最终静核产品及夹具无本票阻断。所有生成CS/EXE/DLL/RSP已按路径/重解析/所有权/活跃消费者检查清理，仅留JSON/轻量日志；活跃审计树和tracked local输入保留。正式安装271及发行284保持。
