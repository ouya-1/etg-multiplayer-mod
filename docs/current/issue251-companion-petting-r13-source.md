# #251 队友同伴抚摸来源与接线

2026-11-26，基线`5013d2a6`，候选compat370/wire255，实际修复[PR1684](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1684)。原票四条文字验收均需真实交互、双端或性能证据，本轮不实机、不将离线用例改成新的验收分母。当前进度：已勾 0/0（本轮 +0）；构建、夹具与独立静核结果归本轮总验证记录，本文只解释产品来源。

## 输入与目标

`PlayerController.HandlePlayerInput`的原抚摸分支在没有优先interactable、真实Interact按下、非战斗/翻滚/排队动画且尚未抚摸时才访问`StaticReferenceManager.AllEnemies`。该成员是静态字段。适配只替换这个读取点，返回原集合继续原生本地候选处理；有符合原判据的本地同伴时不创建网络请求。

本地集合没有可用同伴后，检查已有远端同伴代理的精确slot/key与真实`CanBePet`。该能力及两个碰撞中心偏移在克隆体剥离玩法/刚体之前读取；沿现役O-R1真实同伴位置，不恢复人工跟随，也不建立远端PlayerController或碰撞体。可交互距离沿原生玩家`CenterPosition`与同伴HitBox中心的2.5；停止与pet方向沿主刚体`UnitCenter`，距离3。两个中心不能混用。

请求使用0x25可靠事件，携带owner、petter、两端binding、companion key、发生序号及petter的两个中心偏移。主机按实际连接核上行归属，转发保留原来源binding。真实owner再检查当前同伴key、CanBePet和距离，直接驱动该原生同伴的pet相位；不按槽位挑第一只狗。

## 原生动作与停止

owner沿`CompanionController.DoPet`的原朝向与偏移：同伴在玩家右侧时面对180度、偏移(0.3125,-0.625)，否则面对0度、偏移(-0.8125,-0.625)。`CompanionFollowPlayerBehavior.Update`仅适配其抚摸状态与petter中心访问，保留原寻路、停步、追赶及房间处理；不全局伪造`CompanionController.IsBeingPet`，因为原`CompanionController.Update`会沿它读取真实`m_pettingDoer`。

Started回到petter后重新检查原输入许可、幽灵、战斗/翻滚、本地抚摸和排队动画。等待回复期间开始购物动画时不会被迟到的pet覆盖。本人使用原`pet`动画与`petting`显隐键；原`PlayerController.IsPetting`对其它正常动画/翻面逻辑公开网络pet状态，只有PC.Update内部的本地target清理分支仍读取真实`m_pettingTarget`，避免访问不存在的原生远端目标。

停止先恢复本人枪/手，再保留同序号Stop直到owner回复Ended；SDK拒收后的心跳继续补发，迟到Started只触发Stop重述。原生DoPet/StopPet可结束网络同伴相位，`DidUnstealthyAction`、动画离开pet、移动超距、翻滚、目标退休或绑定消失均走相应停止。换层、会话、连接/槽位退休清理当前状态。

观察端沿实际pose发送`IsPetting`位0x20，在现役双枪统一显隐入口隐藏枪；没有新增另一套枪对象。兼容版升至370，使旧版不能把新增语义当作同版会话。

## 证据边界

被动IL检查须分别确认原输入字段读取、PC.Update的IsPetting调用以及Follow.Update的`m_pettingDoer → specRigidbody → UnitCenter`序列；它们不等于Harmony已安装或游戏已执行。托管夹具可验证实际方法、协议、拒收重试和终点，但不能证明原生输入、双端pet相位、像素、真实时刻与帧开销。最终结果见[本轮验证](evidence-project-review-20261125/verification.md)。未用WINDOW，N/T不适用；原失败和缺证不改写。
