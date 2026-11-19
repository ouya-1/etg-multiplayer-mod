# #509 客机壁链手动交互

基线 `b36e61bd`，候选compat324。原 `HangingObjectController.Interact` 直接调用 `TriggerFallInteracted`，未经过壁链 `MinorBreakable.Break`。原生距离以 `TriggerObjectAnimator.Sprite.WorldCenter` 为中心除以2，`RoomHandler.GetNearestInteractable` 使用小于1的门限。

本轮在真正的 `Interact` 入口拦截客机本地请求，使用现有40字节环境报文的kind6/status9，保留事务编号、重发/ACK、队列及epoch/floor/connection退休。入包边界校验合法kind、slot、身份与有限坐标，主机队列复用原落下入口和原广播。已落下按终态回答，重复事务不二次落下；陌生或超距请求不触发原落下。主机本人、自动Trigger、射击壁链继续原路径。

距离取现役 `TryCoopPosition` 的玩家碰撞中心及连接/楼层资格；吊灯本体与壁链可能远隔，不能拿吊灯位置量交互距离。原落下负责壁链动画、注销交互、落地爆炸与销毁；不重新调用完整玩家交互、不通过破坏壁链制造协同Blank。

独立验证结果待执行记录。S1/S2按实际静态/离线及完整编译结果判；R1/R2未做实机，不勾。未部署、未发行、未用WINDOW；旧事故/失败/清理拒绝原样保留。
