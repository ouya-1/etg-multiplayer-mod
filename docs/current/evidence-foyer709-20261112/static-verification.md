# #709 A候选的独立静态核验

verify-709-candidate：confirmed，仅原第1静态验收可勾。独立只读、12调用，完整读取精确709-frozen.patch、两真实Foyer源、真实fixture/runner。

- Gate88–119普通门合取/短路与Rush早退不变，失败才到期补十字段日志。
- Lobby535–568/611–650原role/session/local/epoch/peer/revision拒绝语义不变；新增Time条件只节流日志，不是产品接纳/拒绝条件。
- Lobby718–759 CanStart、成员比较、Steam拒绝及prepare事务不变；两种拒绝共享入口计时。
- Lobby123–154 reset清五计时器，日志门十字段、成员observed/current、三epochsource/received/current及State retired可grep。

独立执行者execute-709-checks提供207/0、修前48、负控45；verifier实际读完整compileJSON（source/tool3fee、446/63/18、exit0、73warning0diagnostic）及回归JSON（各compile/test0、native/windowfalse）。诊断JSON/rawlog的grep超长截断，verifier没有人工逐项核完三207summary/48及45名单；其逐项结论保unverifiable，不声称已逐项独立复核。编排方另已读实际JSON轻量投影、名单与原test stdout归档。该限制不阻第1静态条，由完整diff/source成立。无需重跑。

runner清理静态成立：Out新build直属、祖先reparse/output owner、全部generated及CIM先查后删、异常blocked；执行普通cleanupcompleted。无fault injection，不称所有异常已验。

2/3/4、旧实机故障根因、普通F9重连、真实load/Steam/Rush副作用均未验，未WINDOW。候选agent-a496977275334bcda@3fee435b+冻结5staged887+/14-，不是bareHEAD证明；补丁应用若产生三方差异需复检。
