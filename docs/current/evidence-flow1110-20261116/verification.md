# #1110：同局重连保留广播接收账本

基线`8a3a41f7`，产品`4d1ce858`，PR1111。主审实现，Parfit隔离编写测试，Bohr早期独核，Wegener执行，Pascal最终只读独核。3/3仅源码/离线，未实机、部署、发行，未用WINDOW。

## 原故障及修复

同局同层手动重连与Steam Sockets换绑都经`ResetCurrentClientForReconnect`清空`blankStreams`，却保留当前世界、Blank待回放和Death hold/游标。已执行Blank可因主机余下重发再次表现；Death消费10、缺11、hold12时先收13可越过旧hold。现在只去这次同局重连的全registry清空，保同服务、同层、origin0域及其待办；真正换层/换局和`DiscardConnectionWork`非零请求域 retirement 仍清理。

## 实际结果

| 检查 | 结果 |
|---|---|
| 首轮`dcdb9275`系列 | 18/0；恢复DropAll为18/11，六个UDP/Sockets目标失败 |
| 修正真实IsClient、第二peer、adapter-host后r2 | 19/2，均“幸存请求重投丢已接纳账本”；保留，不改写 |
| 真实ACK修复#1122后组合r3 | 19/0 |
| drop-all负控 | 19/11，Blank重放、pending丢失、Death跳洞等六个指定目标命中 |
| host-generation负控 | 19/2，两处跨binding/generation接纳工作被误清命中 |
| adapter-host负控 | 19/1，错误adapter host未被拒绝命中 |
| full-r3 | 508源码/0错误/103警告，编译/工具0，DELETED |

runner抽取真实`ReconnectCurrentClient`/`ResetCurrentClientForReconnect`/Sockets rebind、`BeginClientConnection`、`DiscardConnectionWork`、Blank request/queue/execute/commit/broadcast/retry/retire、Death Offer/Consume/gap/ACK及可靠receiver。Pascal核两次peer各自slot/binding/generation、origin0同服务同层保序、两次到达顺序、非零请求域只退自身及adapter返回错误host仍拒绝；纠正后测试未削弱。旧r1/r2证据保留。

`ClearEnemies`只投影其两条直接流清理调用，不是整个敌人生成/会话生命周期。重连后的槽位重分配是夹具输入，不代真实握手；原生Blank效果、Death表现、适配器网络、场景/持久化为端点。平台/Unity/Steam/UDP未执行，不能外推实机。

本轮输出均为全新TEMP直子目录；生成源码/EXE已清理，完整构建已DELETED，保留证据仅result/轻量日志。未触local、正式插件、存档或他人工作树。
