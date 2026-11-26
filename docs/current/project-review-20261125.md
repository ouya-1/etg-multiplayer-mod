# 联机项目审查

2026-11-26，第十七轮。全项目Goal仍active；本轮继续黑洞真实玩法，不能将子PR、断言数或行政关票当全产品完成率。

## 基线与当前范围

基线`175326b6`，已fetch核HEAD=origin/main；26开放Issue正文/1012条去重完整评论、3里程碑、0开放PR、最新8提交已取。#47按#373说明重开，原0/8与r5已接受条件1/2/6/8、3/5缺证及旧失败保。主仓历史未跟踪`tools/_review_ildump.ps1`未动；父AGENTS不存在，PowerShell7禁profile，CodeGraph先导航、源/只读IL实核，不改索引。

产品`94eb4137`、夹具整合`8644e22e`，实际PR1695已合`66b411fb`，compat374/plugin0.374.0、wire255。主线产品/核心场景、Aristotle夹具与行星场景、Galileo独立静核、Gibbs命令执行分开。源码已合入、实机未验，无部署/发行，未用WINDOW，N/T不适用；[专题](black-hole-presentation-20261126.md)记录字段、原生语义与边界。

## 修复方向与实际发现

- 源端发送实际物理中心、Core执行状态及原生半径/重力/伤害参数。主机复用原生BlackHoleDoer的方法影响真实敌人/敌弹，源客机不再直接修改网络副本；各端处理自己拥有的玩家弹体。表现仍沿PR1688材质通道。
- 原生三枚行星吞噬会爆发，不依赖cachedOuterLimits已开，不能简单把完整方法复制到多个端。候选保留真实累计计数，源拥有者统一爆发/伤害/销毁；不通过跳过行星或砍掉跨玩家弹体交互绕过。
- 源LateUpdate后phase/timer不能准确代表本次Core是否遍历：初始化帧未执行、末帧可能扣到非正。候选在入口采集真实分支条件；并不声称网络严格同Tick验收。
- 已核原生玩家shot速度变化进入完整快照；已核枪169实际spawn忽略池。所有新方法仍需可执行夹具和独立审查，编译只算构建资格。

最终产品637源/63PNG/18引用0错48警、Hello374为30/0、主机伤害即时/排队33/0、独立黑洞439/0与九有效负控。[PR1695](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1695)合入前正常merge并行main环境修复8ea96d5f，仅状态文档冲突保两边结果，组合0978c2aa构建同样0错48警。输出见[验证](evidence-project-review-20261125/verification.md)。票面/短结论已更新，#47原0/8（本轮+0）行政关闭，父#373仍0/22（本轮+0）开放。

## 全项目仍需继续

| 审查域 | 已深入链路 | 剩余范围 |
|---|---|---|
| 传输/身份/恢复 | 握手、名册、退休、基线重试、drop、部分预算与事件 | 全恢复组合、重启pending、身份先后窗口、真实弱网/Steam和队列帧耗 |
| 玩家战斗 | 伤害、弹丸、Vitals、翻滚、变身、死亡复活、双持、黑洞候选 | Weapons/ActiveEffects/Projectiles全部分支、枪道具变体、跨端原生时序 |
| 敌人/Boss | 复制死亡、激光挂点、池复借、Meduzi尸体、真实同伴位置/音乐 | 全Boss攻击/死亡/音频资源、复合生命周期、原生抚摸 |
| 房间/流程 | 楼层门、隐藏入口、机关、老鼠拳击、结算 | 全路线/Challenge/PastScene、拳击教程、暂停超时 |
| 经济/交互 | 拾取共享、个人币、宝箱传送、存心、神龛/NPC、桌技 | 各专题恢复组合、真实并发拾取与事务时序 |
| 表现/UI/工具 | 音频、源时钟、残影、玩家挂件、枪灯/对白、黑洞后处理 | 真实听感/像素、所有UI/角色资源、历史测试/native工具分支 |

全Goop与#9仍开，#860旧48/3与S3两旧失败保。存心默认关，原进程pending不等重启恢复；#639恢复身份迟到而事件先到窗口仍在。#13仅部分源码/离线。发行仍v0.348.0，正式安装271。

后续特殊弹丸线索：#44 InstantDamageOneEnemyProjectile的原Move既查Room.GetActiveEnemies又筛isActiveAndEnabled，现役目标适配只包含InstantlyDamageAll与其他列举类型。已取得旧票完整快照，尚待资源/独立归属反证，不据类名缺少命中直接开新票或宣称产品失败；旧实机污染与FAIL保留。

## 历史与清理

前十六轮固定在[175326b6台账](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/175326b6d40d255ad5cea6e037b2db7a182a98ab/docs/current/project-review-20261125.md)及[验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/175326b6d40d255ad5cea6e037b2db7a182a98ab/docs/current/evidence-project-review-20261125/verification.md)，含PR1688与更早结果，不复制旧计划。

新CLR/构建输出经现役runner清理，保轻量结果；三工作者已关闭，集成工作树clean、核绝对TEMP/祖先后代无reparse/归属/无消费者后移除。作者测试工作树内BlackHoleResources.pyc删除遭自动审批拒绝，故整棵测试工作树保留，不递归整树绕过拒绝。前十四轮16文件、前十三轮七根、前十二轮14桌技文件、前十一轮八DLL与更早拒绝不重试。unitypy_site13依赖保；不触local、正式插件、资源、存档配置或.codegraph。逐待推提交安全检查、正常push/PR合并并核主仓HEAD=origin/main。
