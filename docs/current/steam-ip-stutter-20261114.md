# Steam 与 IP 同延迟卡顿差异审查

关联 [#970](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/970)。基线 main `1c294063`，独立分支 `fix/steam-ip-stutter-audit-20261114`。前轮延迟数值修复 PR #969 独立待合，本轮不重复、不代合。用户反馈“同延迟Steam比IP明显卡”，本轮只做源码与离线检查，不启动游戏、部署或发行，未用 WINDOW。

## 结论与范围

同一个 HUD RTT 不代表同一个收包处理成本、消息排队、丢包或抖动。默认 Steam 使用 LegacyP2P；Sockets 只有显式选择才启用，不能把 Sockets 的 native bridge 成本当成默认 Steam 的原因。

已确认两个应修路径：Steam 主机逐包反复查询成员并重建名单；实时音频允许 SDK 攒包。它们是源码确定的额外成本/等待来源，缺用户现场运行数据，不能声称完全解释或解决所有实际卡顿。

只读现有正式日志共两份，没有已连接peer或Steam数据传输记录，不适合做Steam/IP性能对照；没有拿这些日志的单机加载尖峰充当Steam卡顿证据。原始日志不提交。

## 修改

### 成员查询与列表分配

正常 Legacy 主机包依次经过 adapter `Authorize`、`PumpReceive` 的 `SteamInboundStillAuthorized`、`HandlePacket` 的 `SteamPacketAuthorized`，三者调用 `IsExpectedSteamMember`。原实现每次查询都读取人数、按索引找sender，再在主机侧重新读完整名单、创建List、调用 `SetLobbyMembers`，后者再次创建 admitted.Keys 列表；成功路径还三次调用 `OwnSteamId`。

四人房、sender在第k个索引项，一次授权有k+9次显式SDK查询；正常立即处理的主机包约30–39次、6个List对象及ID字符串/数组。SDK查询可能读取本地Steam状态，不把这些调用称为访问服务器，也不按次数推算实际耗时。

修复只缓存当帧SDK观测：成员列表和本人ID，作用域为帧号、lobby ID、SteamLobbySession实例及OperationGeneration。下一帧重新读；成员回调/名单刷新在最前面使缓存失效，同房重新加入也不沿用旧观测。静态其他lobby查询仍直接读SDK，不误用当前房间缓存。API异常、0或超过4人不沿用旧成功名单。

最终权限仍逐包计算：removed、sessionStarted/lobbyReturning/lobbyStage、保留binding、好友条件以及当前HostSteamId、phase/role/容量；没有缓存允许/拒绝结果。主机仍逐次调用 `SetLobbyMembers`，但集合相等时跳过重建；本地ForgetPeer后集合不同，下一次调用仍按观测恢复名单，保留原副作用。

### 实时音频与无消费者诊断

`0xBF` 音频Open/Event/Position/End/Switch原为Event/Reliable；Legacy映射ReliableWithBuffering（允许等待MTU或约200ms），Sockets映射flags8（允许Nagle），UDP直接发送。Open还会阻塞后续音频直到ACK，业务重试间隔250ms，攒包可与它叠加。

只将0xBF改为ReliableNoNagle：Legacy映射Reliable、Sockets为flags9，保可靠性、ACK、顺序和所有Bulk策略。允许的缓冲上限不是每包固定实测延迟；NoNagle也不能消除可靠重传的队头等待。

Legacy `LastSendTarget` 每次成功发送拼接目标/通道/大小，但没有产品读取者，仅旧测试读取。删除字段及拼接，保留真实发送参数、错误与计数检查，不把整个发送链称为零分配。

## 保留的差异与未定因项

- 两种后端共用200次/帧、2ms soft/3ms hard接收泵，Steam额外主线程工作会压缩当帧处理空间；没有通过放宽预算掩盖它。
- IP只有UDP传输可靠性，业务自己重试；Steam另有可靠重传和顺序等待。未取消任何业务可靠性，不把“UDP没有等待”直接当成正确性更好。
- Legacy跨调用轮转四个channel；Sockets为8条小批次+FIFO staging，8不是每帧上限。lane权重控制发送带宽，不代表接收优先级。缺混合peer/lane负载实测，不擅自改调度。
- Sockets逐包重复连接查询和单条调用批量接口，Legacy检查点快速重复发送，是后续性能候选；未量化，不贸然批处理或改重试合同。
- Legacy/UDP排队时间从取包后计，Sockets可追踪SDK到达时间，现有queue-delay指标不能直接横比。路由/SDR、丢包与抖动也未取得同期对照。

## 验证与边界

待独立执行填入真实授权查询量、正负控、音频映射/发送器、成员/接纳回归和完整编译。实现、执行检查与独立静态核验分开；初始失败保留，静态不代实机，离线模型不代玩家体验。

输出限定本轮独立工作树build或新TEMP子目录，临时CS/EXE/DLL依现役入口清理；策略拒绝记BLOCKED、不换方式。只留轻量结果、当前候选及必要日志，不触碰他人worktree、正式插件、存档、资源、local或.codegraph。
