# 最终共享280源码核验

核验对象：共享候选`95f9243c`，已接受基线`b801cc46`（产品`31d83a2c`）。这是源码核验，不是测试或实机通过。

## 来源与接缝

- 挑战`e68aecc6`、本人槽`d1b39f0b`、钻头`69633ea3`、反馈PR927 `23447079`、Past/Super `1c118ba1`均正常合并，保留原PR真实祖先。wire byte255、兼容280、插件0.280.0；未部署。
- 挑战EC/ED/EE/EF避开现役Marine E1和Ghost E2/E3/E4。钻头原F8/80B不改，主动profile13避开友情饼Revive12；F0/F1/F2枪魂通道保留。
- 本人存档槽字段与Drill当前replay字段、身份重绑及会话清理并存。slot捕获/编解码相对已核候选无差异；不据此声称钻头几何已纳入存档恢复。
- Projectiles保52B、0x10停止尾迹、offset48 lifetime和trap kind4；反馈的负drift接纳、未知remove退休账并存，既有prepared终点、反射退休路径没有被覆盖。
- Mod各来源钩子、房间tick/clear、Drill形状校验与分派并存。

## Past/Super有限核验

独立只读核验原PR707→`1c118ba1`及当前接缝，未发现可证实的新增融合缺陷。原kind1..9迁为2..10；kind0仍为world/mode/Jammed，kind1仍为Day平台事件。角色/统计/ACK同步移位，原audience、binding、run去重及重发保持。

原writer先调用、正常返回后发布。stat原调用前读取IsInSession；无session客端不消费stat、不记applied或ACK。固定叙事角色与本人session角色分开：Pilot/Convict/Soldier/Guide/Robot固定，Hell/Bullet本人session。META+10只取原Super实际writer；stat50+1仅Pilot/Convict/Marine/Guide原writer，Robot/Bullet不新增。Convict/Guide原重放禁写保持；Cultist单yield后原两旗不等同通关；Gunslinger挂真实最终两旗。

## 测试版本维护

`35e377b1..95f9243c`只有30个测试文件、48行常量/标签替换；无源码改动、断言删除、样本修改或业务条件削弱。少数旧标签仍写both278/use278，实际条件为280，不据旧标签判错误版本。#671旧IL28/1 FAILED及原断言保留，单项session-return观察不能替代旧套件或洗成全绿。

## 未确认与边界

上述为各来源及自动融合接缝的limited CONFIRMED，不是完整原生/所有旧功能审计。另一会话转来的疑点经独立反驳核已确认三类产品缺口：Adrenaline用连接对象而非角色pose查房；Drill发送成功即推进游标，UDP丢包后连续seq消费永久卡住；FriendlyFire请求及命中/终止单发缺恢复，丢包或拒收后可漏伤害或终止。它们不是版本融合覆盖，而是原候选的正常路径缺陷；票面已登记+0并隔离最小修补。其余未核意见仍不能照单记缺陷。

最终280命令正在执行；即使旧fake输出通过也不证明上述缺口已修，95原结果保留，修后受影响检查另记。

真实Harmony游戏目标、Past路线、碰撞几何、平台、存档、Steam和四端未验；本轮不做实机、不部署或发行。验收+0，未用WINDOW。
