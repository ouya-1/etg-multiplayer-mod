# #815 首层 UDP 准入

当前进度：已勾 3/3（本轮 +0）。已通过PR823合入main，关闭#815及原PR820；源码已合入、实机未验。原+3只属于下节原交付。

## 当前组合检查

当前候选`2d0dec81`、基线`1f8f0f15`，产品只原Identity10行。独立当前完整455源/63资源/18引用/compiler0、0诊断/100警告；局部current41/0、fixed-old37PASS/4预登记FAIL，compile0/0、run0/1、四过程complete/no timeout。当前编译25条CS0649，旧对照26条（25 CS0649+1 CS0414），中文乱码原样保。主控fixedscript一次outer0/两个child0，前后源HEAD/status不变。[当前原始结果](evidence-firstload815-20261112/current-r1/result.json)另记，不据旧0536 full冒新组合。

当前十行准入/直接流程限定独立confirmed（7calls/4source）；[当前原始记录与接受契约](evidence-firstload815-20261112/current-r1/verification.md)另获限定confirmed（8calls/4source），两套完整ROW/summary及四失败名单亲核，无本范围阻塞。原13c0与当前所用十二项局部源/测试输入由主控Git确认无diff，不扩大到全产品正确；未真实接包/握手/任意未Begun后层/发生率。原r1/r2blocked及r3来源不改写。

## 修改与验收

实际受检基线 `0536c82e`（compat261/wire255），含当时主线#700；固定修前Hello取 `bb55d570`。产品只改Identity现有准入入口10行，不改协议、冻结名单、CanBeginGameplay、期限或正常退出。

- [x] 主机sessionStarted、冻结成员非零且未GameplayBegin时，新增UDP席位在分槽/写表前拒绝；既有已分配身份/端点不被新条件拒，后续旧身份与活端点规则仍有效。普通大厅、GameplayBegin后/正常后层、Steam保持旧规则；实际补丁独立核。
- [x] 实际AST完整Hello、removed、slot、成员与规则谓词局部回归：当前41个具名场景无失败；固定旧Hello同输入compile0后run1，恰4项预登记失败。依赖真实Span抽取，非手抄业务；原AB未ready仍阻挡、ready可满足规则。
- [x] 实际冻结候选完整产品编译、局部回归与源码/原始命令结果分范围独立核完成。必要结果及失败记录见[证据](evidence-firstload815-20261112/verification.md)，通过不代表Unity发包或全握手。

## 执行记录

| 检查 | 结果 |
|---|---|
| 完整产品编译 r1 | 455源码、63 PNG、18引用，compiler0，100 warning；私有输出自清，未保留DLL/部署 |
| 准入 r1 | PowerShell换行解析阻断，外层1；current/old均未编译或执行，无虚构断言结果 |
| 准入 r2 | parser0；漏抽RejectReasonRemoved使current编译三处CS0103，compiler1/外层7；current执行与old均未启动 |
| 准入 r3 | 两compile0，current run0/41通过；old run1/37通过4失败，四过程完整、无超时；外层完成标记0 |

预登记失败：NewUdpBeforeActualFloorReject、NewUdpWaitingReadyReject、FirstLoadConnectedUnassignedReject、FirstLoadKnownUnassignedIdentityReject。r3当前25条、旧26条warning，原中文描述乱码保留。两次工具修复仅续行/AST常量名单，产品与夹具断言未变，未重复完整编译。每轮fresh独占目录；runner核任务归属、ACL owner SID、重解析点和CIM消费者后自清generated cs/exe。

## 明确边界

只覆盖已到主机合法Hello边界。phase、Unity、网络、Steam、发送和副作用是明确stub，真实规则谓词不代表发出GameplayBegin。Connected包含在线席位及lobbyHolds，保留席位mask7正确。LaterFloorNewSlot人工mask0只证明该输入；任意未Begun却已进后层的合法可达性未证，不加generation防御。完整客户端初始化/间接guard、真实多端发生率未验，C离开或超时可恢复，不称必然永久卡死。

原r1/r2阻断、warning/证据缺口及#709缺证保留；不借旧强hash首层runner结果。本轮未用WINDOW，未实机、部署或发行；功能票合入后行政关闭不代替这些未验边界。清理范围见[原清理记录](evidence-firstload815-20261112/cleanup.md)。PR823接受后主控核当前输出绝对路径/祖先与叶重解析点/owner/活跃进程/证据依赖，退役八份重复准入compile/run日志及旧#700 DLL；保Git完整当前raw/result/独立核验、原owner/result/aggregate、当前#815与前版#706 DLL。旧日志路径不再可读，未来另建fresh输出；local和旧拒绝不动，不统计字节或改历史结果。
