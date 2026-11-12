# 当前源码与单侧适配核验

2026-11-12，refs #849。独立`verify-mesh849-current-source`/Opus/wf-verifier，**confirmed（限定静态）**。候选57ecd56a，基线已接受PR861 dc0e3b42、正常融合原856；diff由main实际导出，2ecf→57ecd仅473结果文档，身份/clean/freeze为main交接，核验者不执行Git。

亲读PlayerMeshes 847–1021、758–783/533：同signature age<.25才skip，到期仍受start预算/24cap/RR；新seq全部chunk遍历后记录lastFullSendAttemptAt；End1s/tombstone及750ms完整/250ms固定partial租约保。fixture399–417仍固定调用六不同case；控制区adapter84–123保五连续产品段/编译参数/捕获/超时/全部正assert，只去历史negative环节并接显式当前FixturePath。

字面边界纠正：生产World559–579的Broadcast返回bool、Send为void，Service忽略Broadcast结果，故仍只是attempt不保证SDK或delivery。fixture两者void桩不证明生产签名。fixed31–34只计六条允许名CASE，不含Distinct；当前六种不同CASE靠完整fixture入口及实际日志逐名核，不说外门自身验证唯一性，不新增理论护栏或重跑。

11调查/6源码，未执行/编辑/委派；实际compiler/测试/物理cleanup未由本静态核亲读，交独立结果核。无Unity/Steam/像素/WINDOW/完整protocol admission/dispatcher/relay/具名枪或任意饱和保证，原3/3+0/实机未验/旧negative8保。
