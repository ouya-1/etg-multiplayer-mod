# #1685 Goop自燃剩余等待

第十四轮基线`2b66ee87`。`GoopNativeTryRead`已有原生`remainingTimeTilSelfIgnition`，但轻量读取、完整/轻量wire投影和接收转换均丢该值；恢复得到默认0，再由`GoopNativeWrite`写回。原`DeadlyDeadlyGoopManager.LateUpdate`先检查`<=0`调用`IgniteCell`，否则仅递减该值，所以未到期自燃格恢复后会提前点燃。

被动UnityPy读取当前brave_resources_001/shared_auto_001/shared_auto_002，四个SelfIgnites定义：NapalmGoopShortLife、NapalmGoopQuickIgnite、NapalmGoopThatWorks的delay约0.1秒，GreenNapalmGoopThatWorks为0.125秒。首次资源脚本因Unity默认资源外部引用失败，后一次明确记4个未解析脚本引用，仅这些成功绑定定义作为来源，不声称全资源遍历通过。未加载/执行Unity。

候选把selfIgnitionTimer追加于cell offset19，19B→21B，沿现有50Hz计时量化，兼容版370→371、wire revision仍255；同版握手限制不同记录布局混用。完整/轻量capture、codec、RLE SameCell及接收转换保该字段，原生写回继续使用已有字段；不从定义重建全长，不另加计时器或防护链。

独立静核Huygens发现21B会让原800B分片从40个独立run降为36，原可接受2560run从64片变72片、超过原MaxChunkParts64。已把payload写成`40 * (1 + CellRecordSize)`即880，维持原容量而不扩大part数上限；含34B chunk头、4B校验及36B envelope为954B，小于1200预算。独核确认字段/恢复/握手/预算有限成立，未运行行为。

首候选`6cb3761b`独立PlanOnly/full通过619源0错48警，输出分别`TEMP/issue4-candidate-build-953e0575cc2145d1a3ad4ff97f8a49c2`与`-35c9f16d72f943dfb0bf6dad867826c8`，候选DLL已清；该构建早于容量补修，不冒最终构建。专项夹具扩展了真实full/light capture、codec、SameCell/EncodeCellParts、恢复、原生自燃分支以及2560run容量。

独立Anscombe执行当前503/0，丢投影字段负控503/15，旧800容量负控535/218；三个编译均通过，负控为指定行为失败，额外检查数来自旧800生成更多part而非新增功能。原电化168项保留并通过。输出依次`TEMP/etgm-goop-electrified-7a25a15e36bf4e1385c7388ea9db3d6a`、`-6abd3f2338f343dc92c4ffff6b8a102e`、`-b2b971747b1047d29bda07b698c338c4`，scratch均清。0.1/0.125秒初始及通过原生分支推进到0.075/0.025秒、既存格重复安装保更短剩余均覆盖；2560不同run是容量压力用例，不宣称真实地面同时有2560不同自燃等待。旧schema文本对照只属静态说明，手动wire置0仅控制场景，不冒旧产品执行红绿。

相邻现役S3 temp入口首轮默认只运行旧`0cfc4810`（主线误选模式，currentInput NOTRUN），67检查中的P301_install_withheld_on_dropped_cell/R1_claim_lifecycle两个旧失败保留。指定OriginalRef=`6cb3761b`第一次因旧fixture缺goopCellCreations外围桩编译失败；只补被抽取Clear所需HashSet后，候选同样67检查/2失败，无新增失败，未改原断言。记录分别`TEMP/etgm-goop853-r14-cb8c03dfc8ab490bba776527985392fd`、`-candidate-6a976cc29c0345188b3ce1ad30155702`、`-candidate-c4ff92b9c0d6445598d5834bdb31d95e`，生成物已清；不把这组报告为全绿或完整#853验收。

组合候选`d797f459`独立完整构建626源/63PNG/18引用，0错48警、compiler0；含880B容量修正，scratch与DLL已清。输出`TEMP/issue4-candidate-build-b2f0a6b40cbb498fb7ec37038cf3a17c/result.json`。

本票限定缺字段导致的提前清零，不扩大到网络年龄补偿、原生传播累积值、冰历史或全Goop语义。50Hz量化有不足20ms误差，真实同tick/接触伤害仍未验。当前进度：已勾 2/3（本轮 +2），S1/S2成立、R1未实机；PR1686已合`08e1f118`，本票按“源码已合入、实机未验”行政关闭。父#9保持开放，不实机/部署/发行，未用WINDOW。
