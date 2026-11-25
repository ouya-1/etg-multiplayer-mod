# #1685 Goop自燃剩余等待

第十四轮基线`2b66ee87`。`GoopNativeTryRead`已有原生`remainingTimeTilSelfIgnition`，但轻量读取、完整/轻量wire投影和接收转换均丢该值；恢复得到默认0，再由`GoopNativeWrite`写回。原`DeadlyDeadlyGoopManager.LateUpdate`先检查`<=0`调用`IgniteCell`，否则仅递减该值，所以未到期自燃格恢复后会提前点燃。

被动UnityPy读取当前brave_resources_001/shared_auto_001/shared_auto_002，四个SelfIgnites定义：NapalmGoopShortLife、NapalmGoopQuickIgnite、NapalmGoopThatWorks的delay约0.1秒，GreenNapalmGoopThatWorks为0.125秒。首次资源脚本因Unity默认资源外部引用失败，后一次明确记4个未解析脚本引用，仅这些成功绑定定义作为来源，不声称全资源遍历通过。未加载/执行Unity。

候选把selfIgnitionTimer追加于cell offset19，19B→21B，沿现有50Hz计时量化，兼容版370→371、wire revision仍255；同版握手限制不同记录布局混用。完整/轻量capture、codec、RLE SameCell及接收转换保该字段，原生写回继续使用已有字段；不从定义重建全长，不另加计时器或防护链。

本票限定缺字段导致的提前清零，不扩大到网络年龄补偿、原生传播累积值、冰历史或全Goop语义。50Hz量化有不足20ms误差，真实同tick/接触伤害仍未验。待独立源绑定夹具、必要负控、相邻电化回归和组合编译；当前进度：已勾0/3（本轮+0）。父#9保持开放，不实机/部署/发行，未用WINDOW。
