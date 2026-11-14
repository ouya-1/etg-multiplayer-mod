# 95候选挑战/钻头意见反驳核

对象`95f9243c`，来自另一会话尚未核实的广义审查意见，由本会话独立只读核验。未编辑、执行测试、运行原生或调用API；源码结论不当实机验收。

## 已确认的正常路径缺陷

| 票 | 输入→错误行为 | 当前根因 |
|---|---|---|
| #458 | 已有有效角色pose的在场客端翻滚及重发→共享钟不推进 | Adrenaline105–108用连接peers[source]查房；Session503–514姿态在remotePlayers[assignedSlot]，连接hasPos=false |
| #476 | UDP丢F8事件n→同连接后续扩房/传送/解锁/释放一直卡缺号 | DrillRooms324–332发送Sent即推进历史游标；client连续seq，UDP249–263没有上层可靠重发 |
| #457 | Claim/Blank丢包或拒发→同HitIndex再无结算 | FriendlyFire348–351、624–631发送前置Sent状态，后Arm不清该状态，无请求恢复 |
| #457 | 权威Hit/Stop漏包→该端漏伤害或owner原弹不终止 | FriendlyFire702–742先应用结果再单广播；终弹标Stopped/移armed，旧结果无恢复 |

最小修补按现役连接身份+角色pose、原历史累计应用ACK、原请求/结果重送与收据进行。不得跳缺号，不重新抽签或双伤；不增罕见guard/通用框架。四项由三个隔离编辑范围处理，当前结果尚NOTRUN；不是因原fake绿而已解决。

## 撤回或缺证

- static hook误用__instance：REFUTED。ChallengeRooms126–127只枚举Instance；153另装static Burst专用prefix。
- 公告中断遗留BraveTime慢速：REFUTED。现役ChallengeReveal11–49在session中不写原Register/Clear倍率。
- ForceStopped泛称永不恢复：REFUTED。EnteredCombat603–611清标记/旧组，原Lich/Megalich转场有真实调用。旧房原位重入残留仍UNVERIFIABLE，不追加guard。
- 扫掠碰撞、同弹穿透再击：UNVERIFIABLE。未证明原生几何/再碰撞语义满足反例，不直接扩实现。
- VisualEnded留存确实存在，但用于晚到Claim受击资料；停止后不再碰撞或发Arm。逐帧扫描/缓存性能未核，非已确认产品失败。
- 四条效率建议未核、不纳本票新增验收。

旧FAIL/PARTIAL/BLOCKED保留，验收+0；实机、平台、存档、Steam/四端未验，未用WINDOW。修后代码及原始执行结果须另记。
