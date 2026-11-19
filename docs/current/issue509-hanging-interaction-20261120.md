# #509 客机壁链手动交互

基线 `b36e61bd`，候选compat324。原 `HangingObjectController.Interact` 直接调用 `TriggerFallInteracted`，未经过壁链 `MinorBreakable.Break`。原生距离以 `TriggerObjectAnimator.Sprite.WorldCenter` 为中心除以2，`RoomHandler.GetNearestInteractable` 使用小于1的门限。

本轮在真正的 `Interact` 入口拦截客机本地请求，使用现有40字节环境报文的kind6/status9，保留事务编号、重发/ACK、队列及epoch/floor/connection退休。入包边界校验合法kind、slot、身份与有限坐标，主机队列复用原落下入口和原广播。已落下按终态回答，重复事务不二次落下；陌生或超距请求不触发原落下。主机本人、自动Trigger、射击壁链继续原路径。

距离取现役 `TryCoopPosition` 的玩家碰撞中心及连接/楼层资格；吊灯本体与壁链可能远隔，不能拿吊灯位置量交互距离。原落下负责壁链动画、注销交互、落地爆炸与销毁；不重新调用完整玩家交互、不通过破坏壁链制造协同Blank。

独立静态发现共享壁链 `SubTriggerAnim→Interact` 会被初版前缀误拦，已按原 `m_subsidiary` 与 `m_hasFallen` 放行原生联动/幂等路径。新增回归实际抽取原SubTriggerAnim，覆盖共享链双端及已落下重复交互。

独立CLR六场景通过，三变体分别命中缺prefix、缺host消费、缺共享链放行；完整组合544源0错102警告。整条runner在CLR结束后因活跃消费者清理门退出1，保FAILED/CLEANUP_BLOCKED，见[独立执行记录](evidence-open-review-20261120/509-verification.json)。后续只改报告落盘，未重跑；不把清理失败写成整条命令PASS。S1/S2依据限定源码与上述真实执行结果收口，2/4（本轮+2）；Harmony分派是模型，R1/R2实际安装/双端时序仍未验、不勾。PR1272已合，已按源码交付行政关闭，未部署、未发行、未用WINDOW；旧事故/失败/清理拒绝原样保留。
