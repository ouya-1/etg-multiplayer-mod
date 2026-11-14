# Steam 与 IP 同延迟卡顿差异审查

关联 [#970](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/970)。审查基线 main `1c294063`，独立分支 `fix/steam-ip-stutter-audit-20261114`；已正常合入并行会话最新主线 `5c01cb87`，源码候选 `72bc5da8`。前轮延迟数值修复 PR #969 已由另一会话合入，本轮保留其实现、不重复、不代合。用户反馈“同延迟Steam比IP明显卡”，本轮只做源码与离线检查，不启动游戏、部署或发行，未用 WINDOW。

交付 [PR #972](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/972) 已于2026-11-15合入main（`dcc04f3d`）；#970保持4/4（本轮+0）关闭，注明源码已合入、实机未验。原实现轮+4保历史，总体旧检查失败及真实体验缺证保留，不能当卡顿已完全验收。

## 2026-11-15 最新组合审查

在独立工作树正常合入已含PR984的main `a174aab7`，候选`6802367b`。只解决PROJECT_STATUS文档冲突，保源码284、四票2/3关闭及正式271未动；五产品文件无冲突。独立静态再次限定通过，逐包权限和成员回调失效保留，0xBF与新增销售消息无冲突。

新组合独立执行：成员授权119/0，旧基线119/3只失败调用预算；相位10/0、去两阶段许可后2/2失败；Legacy80/0、音频28/0、R13托管91/0，回退音频策略后原80/0保持、音频21/7。所有负控编译0、测试1；wrapper均0。正常授权观察一致，中途SDK异常候选deny/旧版前缀命中allow的边界照旧单列。

完整487源码/63资源/18引用编译0错误102警告，退出0；opcode213值/212策略/0失败理由。没有再跑旧Python19失败审计，也未把原364/52项当成本轮新执行。各入口已清注册生成物，产品DLL不保留；历史清理BLOCKED未重试。实机、真实Steam/IP卡顿和Wwise未验，未用WINDOW。

全部命令及小结果：整合工作树`build/independent-pr972-20261115-011928-66aad93f/result.json`。本轮保持4/4（+0）合关，不以闭票声称实测性能收益；接续#981双包发行。

## 结论与范围

同一个 HUD RTT 不代表同一个收包处理成本、消息排队、丢包或抖动。默认 Steam 使用 LegacyP2P；Sockets 只有显式选择才启用，不能把 Sockets 的 native bridge 成本当成默认 Steam 的原因。

已确认两个应修路径：Steam 主机逐包反复查询成员并重建名单；实时音频允许 SDK 攒包。它们是源码确定的额外成本/等待来源，缺用户现场运行数据，不能声称完全解释或解决所有实际卡顿。

只读现有正式日志共两份，没有已连接peer或Steam数据传输记录，不适合做Steam/IP性能对照；没有拿这些日志的单机加载尖峰充当Steam卡顿证据。原始日志不提交。

## 修改

### 成员查询与列表分配

正常 Legacy 主机包依次经过 adapter `Authorize`、`PumpReceive` 的 `SteamInboundStillAuthorized`、`HandlePacket` 的 `SteamPacketAuthorized`，三者调用 `IsExpectedSteamMember`。原实现每次查询都读取人数、按索引找sender，再在主机侧重新读完整名单、创建List、调用 `SetLobbyMembers`，后者再次创建 admitted.Keys 列表；成功路径还三次调用 `OwnSteamId`。

四人房、sender在第k个索引项，一次授权有k+9次显式SDK查询；正常立即处理的主机包约30–39次、6个List对象及ID字符串/数组。SDK查询可能读取本地Steam状态，不把这些调用称为访问服务器，也不按次数推算实际耗时。

修复只缓存当帧SDK观测：成员列表和本人ID，作用域为帧号、lobby ID、SteamLobbySession实例及OperationGeneration。下一帧重新读；成员回调/名单刷新在最前面使缓存失效，同房重新加入也不沿用旧观测。静态其他lobby查询仍直接读SDK，不误用当前房间缓存。API异常、0或超过4人不沿用旧成功名单。

最终权限仍逐包计算：removed、sessionStarted/lobbyReturning/lobbyStage、保留binding、好友条件以及当前HostSteamId、phase/role/容量；没有缓存允许/拒绝结果。主机仍逐次调用 `SetLobbyMembers`，但集合相等时跳过重建；本地ForgetPeer后集合不同，下一次调用仍按观测恢复名单，保留原副作用。早退仅限host角色，客户端空名单仍清除可能已登记的host席位。

观测变化明确保留：SDK成员变化最迟下一帧读到，成员回调会在同帧失效；不能宣称SDK内部状态与回调派发同时发生。若枚举到中途抛错，新版完整快照失效，本帧拒收；旧版若在抛错位置之前找到sender，可能已提前允许。这一故障返回差异单列，不冒充所有异常行为完全等价。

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

独立执行已完成：

| 项目 | 结果 |
|---|---|
| 真实成员授权方法 | 候选119/0；修前同夹具编译成功，仅3项CALL_BUDGET失败；91条正常事件授权观察一致，部分枚举异常差异另列 |
| 同帧压力计数 | 200包按adapter/Pump/HandlePacket顺序模拟600次真实授权；SDK调用从7800（count1200/member4800/self1800）降到6（count1/member4/self1），不等于实测毫秒或FPS |
| 成员状态机 | 364项通过；client空名单清登记、同帧ForgetPeer恢复等在新测试补充 |
| 连接相位 | 10/0；删除OpeningTransport/Reconnecting许可的负控准确失败2项 |
| 房间目录 | 52项通过；其他lobby静态查询保持原路径 |
| Legacy发送及音频 | 原80/0、新音频28/0；仅回退0xBF为Reliable的负控编译成功、7项目标失败，原80项不受影响 |
| R13托管契约 | 91/0 |
| opcode接线 | 210值可达、209策略行、0 reasons；world-envelope未分类是既有设计 |
| 合并后完整编译 | `72bc5da8`，483源/18真实引用/63PNG，退出0、0错误102警告 |
| 独立静态 | 同一候选五源窄修confirmed，未发现需退回的实质问题；不是运行或体验验收 |
| 旧Python源码审计 | **FAILED**：9个测试方法、19条失败记录（含subTest），6个方法有失败；缺历史local输入、旧Revision131断言及已退役源形状/marker。基线同样在131断言失败；未恢复历史、不计为本轮音频执行通过 |

首轮phase缺缓存fields/frameCount/OwnSteamId，第二轮夹具跨类引用OtherText不可见，两次编译失败原样保留；修正后第三轮通过，不倒改旧结论。合并前完整编译483源/18引用/63PNG、0错误103警告保留，最终组合另跑为102警告。修改的 `AuthoredAudioWorldRouteTests.cs` 仅更新投递策略预期，本轮未独立执行该反射套件。总体执行记录保留 **PARTIAL**（旧Python审计失败），本票限定新行为回归通过；见[轻量结果](evidence-steam970-20261114/summary.json)。

实现、执行检查与独立静态核验分开。音频模型仅用固定40ms单程链路与可选择缓冲，不模拟丢包/拥塞/MTU/后续flush，不是真实Steam/Wwise运行；成员callback仅切真实入口guard与刷新调用，刷新仅切失效前缀，不声称执行完整UI或完整PumpReceive。静态不代实机，离线模型不代玩家体验。

输出限定本轮独立工作树build或新TEMP子目录；phase、packet-membership、legacy、directory入口已清本次切片/EXE。首轮membership人工清理因执行者创建时间解析错误触发校验拒绝，记BLOCKED、不重试；后续membership/full产物按此前手工清理拒绝约束保留，不绕过。保留轻量结果、当前候选及必要日志，不触碰他人worktree、正式插件、存档、资源、local或.codegraph。
