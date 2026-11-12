# UDP入席等待者接续（#840）

日期2026-11-12，基线 `a2ab3f60`，关联 #7/#12/#815。#815主机首层冻结准入已有修复/验收，不重写。本票处理合法UDP Descriptor先于SlotAssign的客户端等待者身份错序。

## 当前接收

2026-11-12，当前进度：已勾 3/3（本轮 +0）。基线已接受PR850/main `1ba7082e`，正常融合原PR847，Session与两个测试保持原交付，不恢复旧摘要。受检`667edf25`当前非编辑完整458源编译compiler0/0diag/100warnings（builder摘要）、50Check/0失败，模型33warning，compile/test0/无超时、两child/outer0，各一次，执行前后HEAD/status不变（执行者来源）。源码与[当前原文核验](evidence-weaknet840-20261112/current-r1/verification.md)分别限定confirmed；源码首次候选来源交接缺证unverifiable保，main补既有HEAD/freeze及diff作者/端点后解除，不重复调查或执行；原r1缺Core引用失败及r2修前50/12级联保，不重复旧基线。范围当前mySlot0合法分配接续，不是终生首次；Reject再分配完整序列未验，不额外添加验收条件或guard。已PR854合入并关#840/原847，未实机/部署/发行/WINDOW，不关#7/#12，不重写#815。重复compile/test日志及旧#837 DLL已核归属/无消费者后退役，保当前#840/回退#841和Git原文；旧拒绝/local不动。

## 修复

SlotAssign原slot/participant校验后记录进入分支时 `mySlot==0`。完成原wire/binding/recovery/slot/team-entry处理后，若当时无槽且已有waiter，仅更新该waiter的wire/slot，不重新Begin、不续期限、不清native/failed状态；host/epoch/generation/descriptor引用比较不改。产品只增加8行Session，Floors及原生加载路径不改。

“first”是当前无槽，不是生命周期从未分配。非零后续wire/binding/slot分配不接续。MsgReject会将槽置0，Reject→再次分配的完整发送/准入序列未覆盖、正常可达性未核，不宣称任何后来身份变化永远不接旧waiter；该更强主张不在本轮保证中，不新增未经证实的防护。

## 实际执行

main非编辑者执行，完整命令、raw/退出码见 [轻量结果](evidence-weaknet840-20261112/result.json)。外层各120000ms，局部compile/test各30000ms，完整编译90秒。

- r1候选编译CS0246 HashSet：runner取消默认配置但漏System.Core引用，compile1、test未执行、外层1。仅工具失败，不能当产品失败。保留原日志。
- editor只给runner补显式Framework System.dll/System.Core.dll引用，产品/fixture/断言未动，重新冻结3文件。
- r2候选compile0/test0/外层0：50检查0失败；同candidate测试+修前三产品源compile0/test1/外层1：50检查12失败，主要同一waiter mismatch的下游级联，不是12独立缺陷。
- 测正常顺序、Descriptor→Slot→同代Descriptor、原admission预算、实际preassignment native-in-progress、native预算/失败锁、非零later身份、原slot/participant和host/epoch/gen/object门、Reset及新代。真实Tick经边界桩输入状态创建Ready报文，fixture不直接制造Ready。
- 全458源/63资源/18引用编译compiler0、0 diagnostics、100 warnings。DLL/scratch自清，只有聚合JSON，不声称审100条warning或完整响应展开原文。
- 独立Opus verifier亲读冻结patch、Session/Floors/Identity、真实切片seam、r2红绿raw/结果与full JSON，confirmed限定修复；r1错误由main原始日志保留，不冒称verifier重核过r1。

## 边界与清理

测试使用实际SlotAssign分支/AcceptFD/Wait/Tick/Reset/AcceptWireSession，完整包形状/configured-host dispatcher及native加载/输入/布局/transport等是明示边界桩。原UDP入参可达性是独立静态核验，未实际跑完整UDP握手/游戏加载/host接Ready；未Steam/Unity/像素实机，未部署发行/WINDOW。

r1/r2 generated切片/EXE与full DLL/scratch已runner按归属清理；必要候选、旧源输入与轻量结果待PR组合后退役。历史tracked local使worktree不能force删，保留用途/限制；不触正式插件/游戏资源/存档配置/.codegraph。最新main组合另核，不借旧基线通过替代。
