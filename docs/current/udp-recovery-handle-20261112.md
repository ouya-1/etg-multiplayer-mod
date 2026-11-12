# UDP恢复句柄换绑

关联[#806](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/806)。发现/固定修前`2b576c36`；编辑补丁正常应用到自有`feadca71 / compat260 / wire255`候选，保#628、文本等主线。**当前进度：已勾3/3（本轮+3）**，仅原票离线范围；未实机、完整握手、产品双端接包、部署或发行。

- [x] 修复仅UDP客机现有恢复边界的目标换绑与新attempt；Steam、主机、普通超时、原清理、严格来源匹配和协议不改，独立静态核完。
- [x] 真UDP/Transport整源+actual恢复/setter/31-32threshold/client来源拒绝完整if AST切片，五具名场景current54/0、固定old54/9精确失败；两compile0、oldclienttest1，其余test0。负控不是编译错误/人工dispatcher。
- [x] 实际冻结候选fullcompiler0：455源/63PNG/18refs/102warnings；本票真方法回归及原回执独立核，既有切片新声明/真setter抽取静态适配。旧hashsuite未执行，保持blocked，**不称旧套件编译/运行PASS**。

## 当前261组合（2026-11-12）

正常merge原PR809/`84e2554a`后受检`3c43e123`，兼容261/wire255，保当前Ice/Glass源码。执行时父`bf6c6ceb`只是Glass整合候选，尚未获main接受；不以这次离线通过消除Glass自身待核问题。

独立执行者只运行主控固定脚本一次，outer0：完整455源/63资源/18refs/compiler0/0错误/102warning；专用UDP两变体compile0。当前五场景54/0、各test0；固定old2b共54/9，client24项具名九FAIL/test1，其余7/7/8/8项各0失败/test0，十SUMMARY完整。原两行实际正常融合，不借旧260检查冒本轮重跑。新[当前结果及raw](evidence-udp806-20261112/current261-r1/result.json)与十场景raw单列，原260资料不改写。

当前[source](evidence-udp806-20261112/current261-r1/source-verification.md)与原始回执解释分别限定独立confirmed；源码核的先前缺父子diff/unverifiable保留，补当前diff后才确认。PR811后`ba206147`正常融合已接受主线；与受检3c43的src/tools/构建及专用UDPfixture/runner空diff，不重跑已通过full/UDP；新增Glass缓存测试来自已合PR811。实体清理只有runner/checker来源：四生成源/EXE自清，保raw/result及当前DLL。3/3（本轮+0）仍限定离线，不执行旧hash套件、实机/完整Dispatcher/握手/真实Steam或WINDOW，不关父表。

## 最小改动

`ProcessTransportRecovery`在原Close/Discard之后，只对UDP客机用`udpTransport.HandleFor(handle.endpoint)`取得新编号，交原`SetManualPeer`更新target/attempt。产品仅两行，不改`UdpTransport.Close`、`PeerHandle.Equals`或`HandlePacket`，不每包按endpoint宽化身份，不新增guard/helper/cache/trycatch/恢复框架。原连接工作、会话/楼层/参与者及Steam/主机分支保留。

## 证据与边界

[轻量执行与原日志](evidence-udp806-20261112/execution.md)、[首次独立核](evidence-udp806-20261112/static-verification-r1.md)、[消费者/原回执补充](evidence-udp806-20261112/consumer-receipt-verification.md)。actual九stage输入与before/after/mainpatch由checker和main Git核无变化；首次product核的大Read超token，原freeze/outerreceipt独立unverifiable保持，另窄核亲读四关键原toolresultconfirmed，不洗旧结论。

五场景为连续两次clientUDP、hosthold、hostdrop、clientSteamspy、stalequeuedpeer。54checks有重叠，不功能分母/完成率。`SourceGateSample`只原来源拒绝if，不完整IsComplete/Pump/Handshake；Record/cleanup/deferred/seat/Steam是明确局部输入/边界spies。fixedoldcycle2不代表完整旧dispatcher会建peer或第二独立根因。recovery外层数字exit未打印，保成功tool/COMPLETED与内部退出；full显式outer0。full102warning全文现役runner自清未逐读，摘要不冒全文审阅。

旧S2/v01/fairness只补同形声明与真setter抽取，UDPstub明确throw未覆盖不造ID。历史alternatebaseline是否含新必选setter未验；不称旧重放可用，不运行/维护千行hash门。本票未用WINDOW/真实Steam、没测溢出发生率、FPS/GC，不关联F9Stop或#709epoch根因。

## 输出与清理

参数`SourceRoot`和绝对fresh build直接子目录`Out`，固定PowerShell7禁profile。源码/exe/fullprivatecompile由入口正常自清；main亲读并归档12rawlogs/两JSON和四原tool回执，compile尾空格/CRLF以JSONstring保。读者结束后本轮PS7核owner/ancestor-reparse/allleaf/CIM/archive依赖，两个completedrun已退役；[清理](evidence-udp806-20261112/cleanup.md)。必要source/raw/light/fixedlauncher保Git，下一轮重新生成Out。旧796/784拒绝范围、local、他人WIP/进程、正式插件/游戏资源/存档配置/.codegraph不触，不用旧引用永久pin或绕保护删除。
