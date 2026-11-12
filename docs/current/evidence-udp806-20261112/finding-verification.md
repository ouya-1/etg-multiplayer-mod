# #806发现独立核

2026-11-12，verify-udp-recovery-handle亲读12investigation/6source，**confirmed**仅给定现役UDP可靠丢弃升级状态的静态接线；非网络/编译pass。main2b576c36由main fetch/HEAD=origin交接，verifier不执行Git/核冻结commit，不自称冻结候选验收。原F9Stop通知/#709epoch不同问题。

Mod849/8280-8327阈值32与实际队列，同Peer/handle校验后Remove+Close，恢复非Steam-only；client分支仅Discard/sinceLastRx/Connecting。Mod662-677manualPeer赋值两口，1122-1125IsClient由HasManualPeer决定。UDP209-222Receive→HandleFor(sender)，469-491Close摘映射，下次Next新id；225-263发送直接用endpoint不查mapping不重绑。Transport258-277Equals仅id，296-311递增不复用。

Mod6469-6480UDP授权true、6649-6660from=received.peer、6716-6718deferred保from、6741立即派发与6544-6562延后派发均没有自动endpoint重绑。Session80-104source-match先于Identity/建Peer，H′被82-90srcMismatch早退；839-870Discard只清旧工作/namespace。Identity241-298Hello只计时/指纹门，297仍发manualPeer；Mod8264-8271UDP可send。Reconnect810-847samehandle无换target，854-889SetManualPeer实际新绑定为Steam/Sockets限定。

已反驳UDP不可达/Close不摘键/id与endpoint相等/已读Discard/pump/Hello有自动换绑及Steam重绑能救UDP等反例。全SetManualPeer caller闭包是main交接，verifier另亲搜直接赋值/ref/out；不以无token推出所有反射异步边。其他外部手动调用、真实溢出发生率与实网复现unverifiable。本票离线修复需真UDP整源+实际恢复/target/source-matchAST切片，人工HandlePacket收集器不足；编译和测试退出分开，不把局部sourceGate通过代整个Handshake/Pump/原生。
