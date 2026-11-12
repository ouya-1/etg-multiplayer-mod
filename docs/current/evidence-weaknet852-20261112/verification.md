# 拒绝安装恢复独立核验

2026-11-12，refs #852。独立只读Opus `verify-goop852-final`，12次调查，无shell/Git/test/edit。亲读两个产品源，两个测试通过完整candidate852-tested.patch静态审阅。**confirmed：限定Report拒绝后的恢复状态机**；整票PARTIAL，不支持完整换层/native/当前组合通过。

## 代码与候选

候选 `.claude/worktrees/agent-afddeb38ae64c9464`，basefa921829；产品仅GoopBaseline+3行。source内容与patch一致；index/freeze/停写和应用交付归main执行来源，非verifier Git。

GoopBaseline:2944–2952先用原判据，2977–2983拒绝后Abandon+request即return；1507–1518只清ID/parts/phase/安装ledger，不清拒绝claim；2151拒绝InstallTick返回。456–477删除cap/精确Coverage/ClaimInstalled不改；1747–1764在途duplicate与成功verified历史保，1780–1803新Begin才ReleaseClaim，2326–2348该入口清claim/refused。2987–3023原成功Applied/cut/verified路径在拒绝return后，未被走成假成功。

Goop:2754–2774 busy/throttle、2842–2851Request、3023–3055/3158–3164repair说明清ID/phase后不被Installing挡住，原1.5秒baseline限频保留。测试真实成员切片，seed的是native报告数据，不手写政策；SDK SendWorldPacket仅void记录，完整Wire/Protocol/ReliableStream/Transport参与编译。断言具体wire字段/状态，无核心恒真或正负偷换。

## 亲读执行证据

执行者main非编辑者，非verifier。TEMP `etgm-goop852-ab10ba25422e40a997914f54f3f4fa8b/result.json`记actualC/同fixture、两compile0、currentrun0/originalrun1、child30000；亲读raw current38项0失败、original38项7失败，含refused-install-repair-sends-baseline。7项是相关断言，不是7bugs；outer0/120000与停写由main报告，不当innerreceipt自证。

亲读 `C:\Users\17559\AppData\Local\Temp\etgm-goop-852-build-r1\result.json`：toolHead6f8d/sourceHeadfa921、actualC/src、458源/63资源/18refs；compiler真实ran/exit0、0diag100warnings、cleanupDELETED。支持该源码集编译通过，fullraw/rsp/DLL已清，不冒逐warning全文审阅或builder源码审查。generic task名issue414不是候选身份，sourceDirectory是实际C。

## 未验

完整ClearGoopState换层dispatcher、native写入/覆盖发生率、host/World/Steam delivery、像素未执行；cleanup成员reset不能代整条换层。基线不含#851正常pending及#473当前主线，需要未来组合另验；#853/#860未修。无整体正确性/native pass、WINDOW/部署发行。旧#252/#253验收/失败保，不关父9。缺证项保持未勾。
