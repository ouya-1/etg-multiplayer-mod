# #1119：Steam在途连接与F9 UDP准入

产品基线`d3fb5e94`，修复`57e78caf`，PR1120。主审实现、Noether隔离编写夹具、Wegener执行、Pascal独立静核。只验源码和离线；未实机、部署、发行，未用WINDOW。

Steam Sockets处于OpeningTransport且尚未绑定manualPeer时，原UseUdpTransport允许F9切UDP；旧有效Connected随后将Steam句柄绑定到UDP适配器。F9开主机另有未调用共用准入的旁路。现有SteamLobbySession非Idle/Unavailable阶段统一拒绝UDP，检查位于UDP快速返回之前；F9开启消费同一结果，失败保角色、目标、attempt并显示错误。已有取消后回UDP仍走正常状态机。

## 实际结果

| 输入/入口 | 结果 |
|---|---|
| steam-r1 | 编译失败：医生清理方法和两个广告字段未纳入依赖，无测试执行；保原结果 |
| steam-r2，`3d29a7a3` | 292项/0失败 |
| 三业务负控 | skip-pending-gate、pending-after-fastpath各2/1；ignore-f9-result为6/1；编译成功，具名目标FAIL，runner确认 |
| replace-r1 / cancel-r1 | 259/0、115/0 |
| LAN entry-r1 | 缺System.Core导致HashSet编译失败，无测试执行；保原结果 |
| LAN entry-r2，`657d6cc4` | 250/0，旧入口两负控250/40、250/64 |
| LAN address-r1，`657d6cc4` | 60/0，移除地址族判定负控60/12 |
| full-r1，`3d29a7a3` | 508源码/0错误/103警告 |
| full-r2，`c1a1bb8c`，含相机PR1116组合 | 508源码/0错误/103警告，编译与工具退出0，DELETED |

本票3/3仅源码/离线；Steam专项与LAN引用补修后无产品改动，最终全编译覆盖合入相机后的组合。

专项使用`tests/test_steam_pending_entry.ps1`及复用的replace/stop抽取入口；两个LAN runner仅补编译引用。旧replace/取消/LAN造景的默认Steam状态改成合法Idle，仍保原判据。Pascal独核上述产品、实际状态机/Connected/取消路径及三负控，无本票阻断；LAN缺依赖作为真实工具失败保留。

## 边界与清理

真实SteamLobbySession、SteamConnectFlow与SteamParticipantBindings、CompleteSteamClientBinding、HandleSteamSocketsEvent执行。ValidatingMetadata为同步短阶段，用具名生成副本观测其唯一真实赋值后拒绝UDP，不声称用户正常能在该瞬间点击。OpeningTransport具体反例经过实际StartSteamClientConnect/UseSteamTransport以及期望成员判断。

F9使用保留实际角色条件/完整开主机按钮分支的AST投影；UI布局不执行。Steam SDK、适配器连接、成员列表、场景/物理/磁盘为端点替身，未执行真实socket、完整Hello准入或Steam重连换绑。不能用这些结果声称公网Steam或实机UI通过。

输出为本轮独占TEMP或build子目录，执行后核绝对路径、祖先/重解析点、归属和进程。生成CS/EXE/DLL/RSP已清理，完整构建DELETED；保留轻量日志/JSON，不触local、正式插件、配置存档。安装271/发行284保持。
