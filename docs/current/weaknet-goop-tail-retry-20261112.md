# Goop 尾部暂拒重试

2026-11-12，refs #851。实现基线 `dc0e3b42`；仅 `EtgMultiplayerGoop.cs` 正常repair发送分支5增3删，及两局部测试。没有修改Baseline/NativeAdapter/World/Mod、协议或#852/#853/#860。主线整合由另一会话负责，不覆盖主检出WIP。

## 当前接收

2026-11-12，PR873已合入并关#851/原866，2/3（本轮+1），实机未验/第二wholefloorreset缺证保。本轮两模型重复streams/旧Wire DLL已退役，保Git原文（含tail原bytes）、当前Goop/回退Audio及真实ParserRoot依赖。当前受检`761a777b`，基线已接受PR871/main `f10f0212`，正常融合PR866/869。非编辑完整460源/63PNG/18refs、compiler0/0diag100warnings，tail22Check/0fail、install38Check/0fail，两compile/run各0及child30000，各一次。当前数值原文与两产品/适配分立限定核完，Git/物理项保执行者来源；852仅fixture发送SDK闭包两行。原负控不重跑，tail32warning编码损失保原bytes/cp936，install74warning。新完整候选编译/原文独立核补第三，当前2/3（本轮+1）；旧独立Read阻断历史保，第二floorreset未run不勾。见[执行](evidence-weaknet851852-20261112/current-r1/execution.md)。

## 问题与最小改动

成功发布baseline cut后清holes并arm `baseline-tail`。若已ready且same floor，无其他事件，旧normal repair在发送前消费唯一pending；SDK暂拒后下一tick直接return，可靠发送不能补一条SDK从未接受的请求。

正常分支改用已有 `TrySendWorldPacketToPeer`，只有 `Sent`/`BufferConsumed`消费pending；未接受保pending/reason并沿用0.5秒门。没有新ACK/outbox/备用路径。定义want、per-ID预算、统计、busy和escalation按原策略保留。

**范围限制**：只确认到达normal分支后才据接受消费pending；22 fixture为fresh Client/首次signature变化。重复同cut可沿用旧signature，只有一次拒绝也可下一tick达原NoProgressLimit2升级；任意Publish不保证下一次normal/接受后静默。多次拒绝同样可达原升级。范围反驳已[独立确认](evidence-weaknet851852-20261112/current-r1/scope-verification.md)，未执行新同cut序列，不扩修原策略或新增reset/guard。

## 执行与证据

编辑者只写代码/语法解析；main非编辑者冻结三暂存路径后各执行一次，outer120000ms，局部child30000ms、full90秒。

- 实际Goop Publish/Request/Tick/GoopCut、World包装和Mod准入成员切片；完整GoopWire/Protocol/ReliableStream/Transport。同完整fixture候选/真实Git基线，两侧compile0，正run0 **22项0失败**，原run1 **22项10失败**。10项是相关断言失败，不是10个独立缺陷；runner outer0为期望negative合同。
- 一次WouldBlock后保pending/reason、0.5秒前不发、normal接受后停止；Sent/BufferConsumed、其他单次拒绝结果、World/peer准入、已有holes预算/definition消位/busy/readiness均按fixture限定检查。InvalidPacket/Failed单次测试不证明永久错误可恢复。
- 完整产品458源/63PNG/18refs，compiler0、0诊断、100warnings。actualsource为隔离候选；sourceHead dc0e3b42、toolHead fa921829，不把后继工具HEAD当源码身份。
- 局部compiler各32warnings，runner未加utf8output，部分中文警告文本有编码损失；原文件不改，不冒逐warning核。完整compiler/rsp已入口清理，只结构结果。

[命令与原始行为结果](evidence-weaknet851-20261112/result.json)。[独立核验](evidence-weaknet851-20261112/verification.md)已返回：正常分支confirmed，更强静默命题refuted；full结构receipt的独立阅读被工具阻断，只有main执行/亲读证据，安装caller与换层reset未核。本轮按PARTIAL交付，不补勾缺证项；不把静态或编译当原生通过。同基线3way应用交付、三文件实际内容一致由main核，最新main组合另验。

## 未验与清理

Native安装成功边界由fixture直接调用实际Publish，未执行installer/原生caller、floor reset、watchdog、实际SDK/remote尾部接包或最终地面收敛。metadata/catalog/SDK/Unity为显式桩，shipping policy不是fixture单行catalog；不声称Steam弱网收益。#852/#853/#860仍未修。

局部生成源副本/切片/exe按绝对路径、ACL owner、祖先/叶reparse与活跃消费者核后自清；fullDLL/scratch自清。保最小raw/result/必要测试输入，worktree含历史tracked local暂保，不能force删除。无实机/部署发行/WINDOW，不触碰正式插件、资源、存档、配置、local或.codegraph，不统计回收字节。
