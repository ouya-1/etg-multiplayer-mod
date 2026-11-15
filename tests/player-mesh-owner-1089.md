# #1089 玩家网格owner生命周期夹具

产品`350ff173`已整合`a04a8009`；本夹具基线`2fe41037`，集成分支`fix/mesh-spawn-target-integration-20261115`，最终compat303。独立r5已完成当前22/0、真基线精确12失败/10通过，AST各7单列、compile0/各49warnings、test0/1、runner0。r1–r4失败保留，边界见本文；旧mesh2076/0与真负控、当前shot136/model16回归及最终501源编译已完成。未运行原生游戏、未用WINDOW。

## 独立执行入口

在已整合产品和本夹具的树运行：

```powershell
pwsh -NoProfile -File tests/test_player_mesh_owner_temp.ps1 -Out "$env:TEMP/etgm-mesh1089-current-baseline-r1"
```

只接受不存在的TEMP直接子目录。当前产品取该树实际源码；负控取真实`git show 2fe41037`，双方用同一套22行为用例。预期当前22通过，真基线12个指定断言失败/10通过，均0ERROR。runner固定完整名称、数量、专用`MeshOwnerAssertionFailure`类型与完整消息；编译失败、NullReferenceException、超时、额外/缺少用例均不算有效负控。7项AST接线另列，不混入行为数。

## 实际方法与模型边界

- `PlayerMeshLeaseTests.cs`复用Unity几何桩及原MakeMesh/MakeBeam，不运行或改写原#849/#987行为用例。仅把五个模型类型声明改partial，并为旧空Destroy增加可选partial观察点；没有新实现时仍为空调用。新suite的销毁观察验证五表先摘除、再释放三类表现对象。
- Roslyn按完整成员提取PlayerMeshes所有字段/内部类型和方法，排除安装、原生Trail hook、资源解析及Unity材质创建。实际Capture/Read/Build/Service/Handle/Relay/End/Tick/Retire/Clear保原文；资源resolver返回几何桩，ApplyVisual只建立可观察对象，不代表真实资源/像素。
- 提取共享`PlayerShotOwnerLease`、所有`TryPlayerShotOwner`重载及接纳/退休方法。按每文件node span去重，同名重载全部保留；没有伪造0x77给mesh用。唯一手造24B头仅在共享shot-owner对照中调用原0x77 tuple入口。
- 复用既有Hello边界桩及`extract_player_shot_admission.ps1`，提取实际Hello、BuildSlotAssignment、Bind/Release、NextFreeSlot、HandlePeerLeaveRequest、ReleaseDepartedSeat、DropConnection、DiscardConnectionWork。外部content/Steam资格、名册分发、非本票业务清理是明确桩。显式Leave确实经过产品释放participant/seat；新Hello实际重用席位并生成新binding，mesh实际Capture从id1开始。
- 实际`EnvelopeCodec`与完整`HandleWorldEnvelope`执行B→host→C和host0。外层`HandlePacket`、内层两个大dispatcher不执行，以AST确认真实接线；fixture dispatcher只路由mesh/end。不会声称有`ValidateWorldSource`同名方法，也不把模型路由当真实接纳/恢复大门。epoch/floor/session及客户端host来源门在真实Envelope方法执行；slot/binding由真实mesh/共享lease入口验证。
- ACK104测试执行实际BuildRecoveryHandshake、HandleRecoveryHandshake主机写ACK、客户端分支，以及完整CaptureClientRecoveryCompletion、RequireClientRecoveryCompletion、PublishClientRecoveryCompletion和copy比较方法。生命/背包/角色是scalar桩，完整恢复提交的原生副作用未执行；fixture的Complete入口只连接实际capture/publication。空vitals记录为合法边界，不能代表非空vitals或磁盘恢复。最终再次执行实际Capture，检查id=max(local,ACK104)+1。
- 仅stub `RemoveRemotePlayer`非mesh业务；它仍先摘remotePlayers再调实际RetirePlayerShotPeer。Identity announcement/roster没有在此套执行，客户端名册由明确模型设置；因此不冒充整个首次入房/网络收包验收。

## 覆盖与基线目标

| 行为组 | 用例 | 真基线预期 |
|---|---|---|
| 显式Leave与新身份 | same-slot-id、end-only-leave | 2个指定失败：旧墓碑持续到全局Clear |
| 中继与来源拒绝 | relay-origin-binding、old-uplink-mesh、old-uplink-end、client-old-downlink | 4个指定失败：host重包来源、旧包污染状态/水位 |
| 五表与首包切换 | five-tables-exact-bytes、rebind-first-mesh、rebind-first-end | 3个指定失败；五表数据均由实际分片/冲突/End路径建立，保另一slot及两份独立字节数 |
| 共享退休 | mesh-only-host-recovery、mesh-only-client-recovery、shared-shot-owner-retirement | 3个指定失败；明确恢复门失效也清mesh，并非只在显式离开清 |
| 原合同对照 | End-first、乱序双帧完成、重复/冲突、原0.25秒窗口、ACK104双方向max、host0、envelope四门、拒绝Hello、同binding周期Hello | 10项双方通过预期 |

故意不改协议字段、不增加owner系统、不恢复旧mesh、不扩网络可靠性。接收End先于片段时同owner墓碑仍压住迟到帧；只在共享owner退休/替换或全局Clear后释放。普通同身份重启仍恢复ACK104水位，不能归类为id归零缺陷。

## 组合依赖边界

Admission共享模型已有`HitHistory`和`hitHistories`，新runner同时排除二者，使用`PlayerMeshOwnerBoundary.cs`的定义。成员来源列表显式传入`Select-Members`，元数据构造与Add分行；异常保存类型、调用栈与InvocationInfo。r1/r2/r3均在编译前失败，不计行为证据，原TEMP结果保留；executor节点诊断确认PS读到的`SyntaxTree`为null，改用有效的`GetLocation().GetLineSpan()`，List为空猜测已反驳。r3仅四份git日志与result，无生成物残留，原active-consumer清理BLOCKED保留，不重试删除。r4实际通过提取和7项candidate AST，编译CS0102未跑行为：大小写不敏感选择把`PlayerVitals`类型及`playerVitals`字段一并提取。选择改为`-ccontains`，保留Boundary唯一字典与真实DTO；修后静态展开当前/真基线全部编译边界，仅有合法ObserveDestroy partial声明/实现配对，无其他重名冲突，不代编译通过。

非mesh的Production、Model、AfterImage、Lease和LegacyLease五份边界只增加空`RetirePlayerMeshes(int slot)`。LegacyLease由Render、DelayStep、Allocations复用；Production也由Relay/Admission/Recovery入口复用。只满足真实lease新增调用的编译依赖，不模拟mesh退休，也不以此证明mesh效果。HybridSourceClock、AllocA1Pilot和ReflectionPause仅抽取头部/源时钟成员，不含退休方法，无需增加此桩。旧runner的hash/环境限制未在本轮治理，未运行任何入口。

旧`test_player_mesh_lease_temp.ps1`保留#849/#987全部用例和真负控要求，按实际End方法签名选择新旧切片。新签名侧额外原文提取共享owner接纳、有效性、退休及销毁成员（包含所有Try重载）；`PlayerMeshLeaseOwnerBoundary.cs`仅提供固定已接纳host0、floor4、binding10、session/epoch和整数transport handle，并将旧单参调用接至真实新签名。此边界不执行Hello/envelope/rebind，相关行为仍属本票22例；旧签名负控不引入新owner依赖。新增生成切片与负控lease源码输出均登记原finally清理，未改变旧断言或旧结果。

## 原生反射消费者源码适配

本轮只静读和编辑，未编译或运行原生入口，不增加产品重载。`FourPlayerMeshesScenario.MeshInvoke`对mesh/End传入`{ packet, null }`承接out lease；进程内M01/M02从真实`PlayerShotPeer(slot)`读取已接纳peer的非零binding，仅在该同步调用中设置并finally恢复`currentEnvelopeBinding`。不创建peer、不改名册/binding表、不改session/floor/recovery门；缺owner时明确报错。此矩阵是接收边界注入，未经过实际envelope解析，不能记为网络接纳证据。其余反射调用不变。

四端定向UDP原由host0发送内层slot1，经`WrapWorldPacket`却使用host binding，当前合同下不合法；改为host发送自身slot0，仍由slot3观测，保留原交错/重复/计数断言及实际`SendWorldPacket`→envelope→接收链。查找发送目标与参数使用名册中的真实`PeerHandle`，不再把peers键强转`IPEndPoint`。该用例仅覆盖host直接发送，不冒称B→host→C中继。

`PlayerMeshRuntimeTests`经共享`RuntimeSmokeTests.Invoke`仅补第二个out参数；未伪造合法owner输入。其上游`PrepareLifeFixture`/`AddLifePeer`仍是旧UDP字段、`IPEndPoint`键及未登记binding的隔离模型，也没有当前wire-session/envelope接纳合同。`run_runtime_smoke.ps1`已明确退役并exit 2（见`runtime-smoke-status.md`）；本差量不恢复它，不把这些旧原生用例标为可运行或通过。合法身份下的当前覆盖仍由#1089独立fixture提供；本节仅记录源码接口维护与未验边界。

## 输出与清理

result记录实际Git HEAD/基线commit、编译/执行exit、严格摘要与AST结果，无hash/identity回执。每个control保提取成员路径/行号/重载签名，以及Hello成员来源。生成源码、完整输入副本、exe全部登记，finally核输出绝对路径、祖先非reparse、owner与活跃消费者后逐文件清理；不递归、不碰local/原生资源/其他worktree。r5生成物已清，保result、编译/测试日志与来源spans；r3旧清理BLOCKED保持，未绕过删除。独立审查及实际计数详见证据台账。
