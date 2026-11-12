# Goop 拒绝安装恢复

2026-11-12，refs #852。基线fa921829，候选仅GoopBaseline拒绝支路3行新增及两测试；不改#851正常发送、#853cut或#860交错。基线未含#473/851，后继组合须正常融合保留，不把458源编译当最新460源结果。

## 当前接收

2026-11-12，PR873已合入并关#852/原869，2/3（本轮+0），实机未验/第二wholefloorreset缺证保。两模型重复streams/旧Wire DLL已退役，保Git原文与当前Goop/回退Audio，local及旧拒绝不碰。受检当前`761a777b`，原2/3（本轮+0）。基线已接受PR871/main `f10f0212`，正常融合PR866/869，产品各自范围保。独立静态确认旧852fixture缺851新发送成员、SendResult类型已有，仅+2行SDK Sent边界、原void/断言保。本次非编辑full460/0diag100warnings、tail22/0及install38/0，各compile/run0、child30000且入口0，各一次；源码/适配与当前原文分立限定核完、Git/物理项保执行者来源，第二wholefloorreset未run不勾。原negative未重跑，旧partial/失败保，见[执行](evidence-weaknet851852-20261112/current-r1/execution.md)。

## 最小修复

ReportStep按原ClaimInstalled拒绝后仍保claimRefused和原拒绝统计、停止Install。新增调用已有AbandonGoopBaselineAssembly释放旧assembly的Installing/busy/重复parts门，再安排原RequestGoopBaseline；claim仍保到新Begin释放。没有放宽coverage/删除cap/ClaimInstalled，不发成功Applied或计假Installed，不新增guard/协议/ACK。

## 实际执行

main非编辑者冻结三namedstaged，editor停止写后两个命令各一次，outer120000ms，局部child30000ms/full90秒。

- 同完整fixture，实际Report/InstallTick/WantAllowed/Request/Repair/watchdog/Begin/cleanup成员切片，完整Wire/Protocol/ReliableStream/Transport；真实Git fa921基线负控。两compile0，候选run0 **38项0失败**，原run1 **38项7失败**。7为相关断言失败，不是7个独立缺陷；outer0为预期negative合同。
- 原关键补偿发送断言实红；候选保原拒绝claim、不发成功Applied/不加Installed，清旧assembly后补偿可发送、同id新Begin和重复/更新Begin，原纯ClaimInstalled各成功/拒绝条件、节流及真实cleanup成员均按限定输入检查。
- 完整产品458源/63PNG/18refs、compiler0/0诊断/100warnings。只实际候选源集；完整compiler/rsp自清，只结构结果。
- local runner的原notRun包含complete product compile，表示它本身未执行；本轮另一个实际full命令已做，不改旧local JSON以冒同一个runner完成。

Native report/coverage、定义fingerprint/catalog、SDK发送、Unity及诊断是显式边界桩；SendWorldPacket仅记录packet，不能当World/Steam接包。实际清理成员reset不代完整ClearGoopState换层dispatcher。**第二条票面含换层reset仍缺证，不补勾。**

[命令与raw](evidence-weaknet852-20261112/result.json)。[独立核验](evidence-weaknet852-20261112/verification.md)已完成，限定Report恢复状态机confirmed；亲读实际正负38项raw及完整编译结构结果，全文compiler/rsp未核。完整换层dispatcher未执行，原第二条含reset仍不勾；本轮PARTIAL、2/3（+2），不是3/3或全流程通过。同基线3way应用交付、三受检文件内容一致由main实际核；未来main融合另核。

## 清理和未验

新TEMP局部源copies/slices/exe按绝对路径、ACLowner、祖先叶reparse、ownedchildren terminal与活跃consumer核后自清，fullDLL/scratch自清，保原result/raw/必要输入。含历史tracked local的worktree保留，不force删除或绕prune。

未执行完整换层、host远端delivery、native写入/覆盖发生率、Unity/Steam/像素；未WINDOW/部署发行。旧#252/#253验收和失败不改，父#9不关；正式插件/资源/存档/配置/.codegraph不碰，不统计回收字节。
