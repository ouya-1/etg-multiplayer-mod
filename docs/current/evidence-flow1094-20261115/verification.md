# #1094：取消加入与恢复工作退休

基线`58073f0e`；产品`0fe433fb`，最终测试候选`f6a5bf82`融合选角PR1088及NPC PR1097（源码302）。PR1095。主代理实现、Pascal隔离编写夹具、Wegener执行、Bohr独立静核。未实机/部署/发行，未用WINDOW，N/T不适用。

## 行为与范围

Connecting页取消先以旧manualPeer发送既有MsgLeaveSession三次，再复用ResetLocalSessionState，最后执行原Steam取消及页面返回。主机接收仍沿HandlePeerLeaveRequest/DropConnection/ReleaseDepartedSeat释放席位。还未取得本地槽号但主机可能已准入，所以有句柄即发送；未知来源由原入口处理。

将RetireFoyerRecovery已有退休尾部提为RetireSessionRecovery，回厅仍先保存角色；真正离会直接退休，保护释放早于combat reset，不安排旧角色重选。pending journal、host/client continuation、准备与尝试缓存退休；原ResetFloorDescriptors取消checkpoint工作，ClearPeerState清连接/席位。available记录、存档槽及磁盘文件保持，普通断线重连不进入该终止清理。没有重置更多run/wire GUID或放宽大厅准入门。

## 验证与失败保留

| 检查 | 实际结果 |
|---|---|
| cancel-r1，`6608ca79` | 编译1，CS1502/1503：夹具DumpLinkLedger误用PeerHandle，真实调用传Peer；未执行测试 |
| cancel-r2，`5456756b` | 编译0，112项1失败：Steam入口断言误套SteamCreate的create-cancel |
| cancel-r3，`f6a5bf82` | 编译/测试/runner均0，115项0失败 |
| cancel十一负控 | 编译0/测试1/runner0，各精确目标业务FAIL |
| 原回厅正控 | 编译/测试/runner均0，159项0失败 |
| 原回厅七退休负控 | 编译0/测试1/runner0，159项中分别21/10/22/27/2/39/51个目标业务失败，无INFRA |
| 最终完整编译 | `f6a5bf82`，501源码/0错误/102警告，编译与工具退出0，自清DELETED |

首轮失败修正参数签名；第二轮失败保留，不改产品迎合夹具。真实Connecting/menu-cancel要求先离会，SteamCreate/create-cancel只取消建房，不能套同一断言；修订仅按reason限定，仍执行其它页面保会话用例。Steam加入中尚无Lobby、已绑定有Lobby但joining=false分开测试，端点直接检查manualPeer/hosting/sessionStarted全清，而非仅以combat reset事件判断。

Bohr已独核最终产品与`5456756b`/`f6a5bf82`夹具修订，无静态阻断。#1094为3/3仅本票源码/离线判据，PR合入后按用户口径关闭，实机未验。

cancel负控：skip-retirement 11/1、skip-leave 3/1、reset-before-leave 3/1、skip-seat-release 9/1、skip-reset 11/1、steam-before-reset 44/1、session-clear-after-steam 44/1、skip-steam-joining 47/1、skip-steam-lobby 55/1、end-saved-recovery 14/1、reconnect-retires 114/1。数目是夹具提前遇到业务断言的结果，不是产品完成率。

回厅负控按顺序为host-checkpoint-retained、peer-recovery-retained、client-journal-retained、client-continuation-retained、restore-attempts-retained、skip-entry-retirement、skip-packet-retirement，覆盖共用helper迁移后真实退休及先退休再选角。未重跑无相关变化的其它旧负控，不把旧17项写成本轮17项。

命令：`tests/test_cancel_join_recovery.ps1 -OutputDirectory <全新TEMP>`；负控加对应`-NegativeControl`。回厅使用维护后的`tests/test_foyer_recovery_restart.ps1`，新增真实RetireSessionRecovery抽取、原退休负控随代码迁移，不替换产品尾部。完整编译沿现役build_review_candidate，不Retain。

## 真实方法与替身边界

完整执行取消、退休、会话重置、leave接收与席位释放，使用原HandlePacket中slot-assignment和host leave的具名AST分支投影。未执行完整Hello准入、包校验/来源授权或真实传输。大厅排他、准入、集合、prepare/ACK/countdown/commit为实际方法；建房状态由夹具设置，StartSession为端点，不代真实前门进入或全层加载。

Steam退厅、UI、网络、持久化、部分combat/对象清理为端点替身；磁盘不写，end-saved-recovery只证明available引用/ended断言能检出破坏。普通重连覆盖真实reset尾部，未代持久化入口/Steam换绑全链。主机inRun两例不代表客机已收到首层descriptor。真实Steam/网络收包/Unity调度与全流程未验。

输出均为全新TEMP直接子目录，runner核绝对路径/祖先/重解析点/所有权及活跃消费者后删除抽取CS/EXE，保轻量JSON/日志；完整编译输出由现役工具自清。仓库仅收JSON与说明，活跃树及tracked local输入保留，安装271和发行284未动。
