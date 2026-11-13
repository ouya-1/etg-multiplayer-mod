# 当前音频终点源码核

refs #899。Wagent-a92ad12c4e274ea0c/HEAD51b00916/MERGEddb0d42e、八stageSTOP/实际patch为main来源。main非编辑者执行current409/0/latestGit51negative409/3/full465/badge268，非verifier执行。

## 两hunk产品

verify-audio899-current-product：10调查/3源限定confirmed，不代表整体正确或实机。actualdiff679–709确两个产品hunk。

Delivery170–177最早pending跨度64阻CanEnqueue，224–234 ACK移洞。Transport865–883保存End至existing tracked.frame并排lifecycle；272–280满时不dequeue，312/340–350把queued relayed当ended、覆盖当前peer Stream/NextSequence、Encode/Enqueue成功后移tracked。非仅改标志，不复用原source stream/seq。

Transport833–838活relay不排lifecycle、本地才250入队，所以新relayed判断不自动结束所有活relay。源退役679–692清lane，逐identity发End并删除映射；旧source token再映射851–862单调新hostlease，旧queue不命中新entry。normalEnd812–842仍全dest有room才commit并删identity，无压dest886–891原分支。129–154换scope清peer/queue；183–200去失联dest，pendingEnd不继承新sender。Delivery264–274/287–300有序inbox和retired身份保；Playback401–406 End恢复duck/清理，612–621为源lane退休清理。

真实Wwise/听感/Steam/全寿命输入binding未验；不新增guard建议。源码核只读result/execution，不替原文核。

## 夹具

verify-audio899-current-fixture：12调查/6源已STOP；主体链、ACK洞压力、六case对象断言和child最小融合限定confirmed。原复合claim的“Destroy恰调用一次”unverifiable，不是发现产品缺陷，收窄后不追加验收/重跑。

RelayEndTests87–168经实际Feed→ACK→Pump，64个具体Event只留第1ACK、Count1/Next65/span64；193–216源peer移除后核endpoint/lane/map清、destination原connection/sender/stream仍活；219–246逐End identity/seq/name，按目标StopAll/Unregister各1、destroyed=true，重复ACK/Pump无第二End/Post。251–346六case具体对象控制。Transport272–350/679–706/828–891与旧patch692–709支持满窗End遗漏机制，不只依count标签。

Residual262–485保898的slot/helper与4+4例；actualdiff1065–1086只一注册+child两编译清单行，新349行六case保。runner20–42/54–121完整相关audio模块，原EnemyEnableHook/Protocol切片、OldKing seam和fake边界明确。未逐旧395项语义核。RelayEndTests232–234仅destroyed布尔，PlaybackNativeFixture28–45只Stop/Unregister列表，无Destroy计数；不能据此宣称Destroy精确一次，产品cleanup/fakeDestroy未扩读。

执行只读main摘要409/0与latest51negative409/3，不冒独立执行或whole-input binding；原文另核。3/3(+0)保原限定离线，真实源捕获/听感/保存/实机/现场cleanup未验，原unverifiable/摘要8197超限失败与旧清理BLOCKED保，不新增第三binding门。
