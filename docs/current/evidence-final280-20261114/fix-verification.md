# 最终修补源码核验

基线`95f9243c`，三项产品缺陷在[反驳核](claims-verification.md)确认；当前共享`f67a6f81`。以下是限定源码结论，非命令或实机通过。

## Drill c01eb754

独立fixed-source CONFIRMED：F8原操作1–14保持80B，新增15的12B累计应用ACK。host发送游标与应用确认水位分开，每0.35s从未确认历史重发；WouldBlock不推进。client仍严格连续应用，应用后ACK，重复仅补ACK，不跳缺号或重做几何/warp/unlock。原envelope身份/session/epoch/floor及连接binding验证保持，ACK不替代主动道具或成员enter事实。

连接替换/Discard/Clear重置新增水位与重发期限；历史序列及累计ACK→history索引在当前只Add、唯一Clear同时resetseq契约下成立。原participants/enter-before-retire源无差异，资格/profile13/compat280不改。

原354控制未删；两个profile12旧量具改真实13，Plugin按compat280，floorclear只需Drill在networkRooms.Clear前，前置挑战清理保持。追加丢首/中段/ACK、独立peer、重连/reset及skip-room-retransmit负控；旧94IL文件不变。全部修后执行当时NOTRUN，不能把静态结论当新增检查通过。

## FF edc5b591

新增原请求/已裁定结果0.35s重送与逐端收据，原EF布局保持；独立限定源码核确认发送拒收不退休pending、随机裁定不重掷、逐端前序收据挡后序、重复无双伤，原LateClaim/多victim/Blank/反射保持。

最初核验以人工修改ACK victim或旧origin输入报告两项匹配缺口，后经独立正常生命周期反驳：正常ACK原样复制结果，HitIndex唯一顺序裁定；旧delivery binding与普通重连的新连接不匹配。未找到正常路径错误退休未消费结果，两项不作为实现阻塞，不新增guard/双不变式。上层非pose包未统一核origin的限制仍保，不能宣称全面防越权。修后真实结果另记。

## 七测试维护 075493d0

仅缺闭包、替身契约、当前有限union/合法consumer和producer判据维护；无产品或版本改动。独立核确认Authority原290控制未被stub、Drill外部执行明确未支持，Gunslinger/union/IL谓词符合当前原来源。另发现Creation抽取整行含原lateAttempted字段，与fixture占位重复；r2真实CS0102失败保，续修1306210e只删该fake重复占位。JammedIL23后段尚有原source数量5旧期望，待精确六source维护；不能改旧结果或少跑原断言。

## PR932 / #929

主控读取实际票正文/评论、c6332fa6四路径diff及已有writer：D2原offset、宽度、负short二补码、长度/量化/校验不改，11个字段及magic临时GetBytes替为现有小端writer。采用原会话独立检查97/0和完整编译来源，不冒主控重跑；当前shared执行包括一次wire回归和新完整编译。只是编码分配窄修，不证明全传输/GC/像素收益，#928父不关。

实机/Unity/平台/存档/Steam未验，正式271不动；未用WINDOW，本组合已由原PR707合mainb6b1e24c，源码合入实机未验。
