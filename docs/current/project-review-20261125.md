# 联机项目审查

2026-11-26，第十九轮。全项目Goal仍active；当前处理#1706 Goop恢复的传播与退场状态，不能把局部修复、离线断言或行政关闭当全产品完成率。

## 基线与本轮范围

基线`49986576`，已fetch核origin/main；27开放Issue、1014条去重评论已取，相关#9正文/全部17评论已读，3里程碑、0开放PR及最新8提交已核。主仓MasteryHiddenFloor两源/两测试为并行#1705工作，历史未跟踪tools/_review_ildump.ps1保留；本轮独立工作树，不覆盖。父AGENTS不存在，PowerShell7禁profile，CodeGraph先导航、源码/安装IL实核，不改索引。

功能票#1706、父#9。产品候选`0ce9a5cb`、compat376/plugin0.376.0、wire255，实际PR待建立。主线实现/集成，Carver隔离测试、Hubble隔离资源入口、Darwin独立静核、Ampere独立执行；不实机、不部署、不发行，未用WINDOW，N/T不适用。[专题](issue1706-goop-reaction-state.md)、[验证](evidence-project-review-20261125/verification.md)保留具体字段与边界。

## 已确认缺陷

- totalOnFireTime原生同时控制火、冰传播门槛；旧注释称其仅视觉，与安装IL矛盾。完整读取后wire丢值，轻量cut连读取都没有；恢复默认为0，改变后续传播条件。
- HasPlayedFireOutro控制退场是否已发射，在重加/恢复过程中被清零。完整/轻量快照、codec、RLE和恢复新增真实状态，避免重播已消费分支，也保原生重加后的false状态。初稿冻结历史疑点已被全IL反证：IsFrozen只写true，历史1且未冻结不可达，因此不新增其wire字段。
- 新记录26B，累计时间保原float，退场布尔占新增byte；每片40run仍1080B，封装后1154B，2560独立run应仍64片。已有剩余计时量化、随机传播概率和原生执行路径不变。
- 独立只读三包15定义、4未解析脚本；8可燃阈值0.01–0.20秒，Water可冻阈值0.10秒。阶段timer/history构建640源0错48警，最终Outro源与行为/容量测试待完成，不能以阶段编译代验。

## 全项目仍需继续

| 审查域 | 已深入链路 | 剩余范围 |
|---|---|---|
| 传输/身份/恢复 | 握手、名册、退休、基线重试、drop、部分预算与事件 | 全恢复组合、重启pending、身份先后窗口、真实弱网/Steam与队列帧耗 |
| 玩家战斗 | 伤害、弹丸、Vitals、翻滚、变身、死亡复活、双持、黑洞、瞬时单目标 | Weapons/ActiveEffects/Projectiles全部分支、枪道具变体、跨端原生时序 |
| 敌人/Boss | 复制死亡、激光挂点、池复借、Meduzi尸体、真实同伴位置/音乐 | 全Boss攻击/死亡/音频资源、复合生命周期、原生抚摸 |
| 房间/流程 | 楼层门、隐藏入口、机关、老鼠拳击、结算 | 全路线/Challenge/PastScene、拳击教程、暂停超时 |
| 经济/交互 | 拾取共享、个人币、宝箱传送、存心、神龛/NPC、桌技 | 各专题恢复组合、真实并发拾取与事务时序 |
| 表现/UI/工具 | 音频、源时钟、残影、挂件、枪灯/对白、黑洞、单目标瞬时效果、Goop部分恢复 | 真实听感/像素、全部UI/角色资源、历史测试/native工具分支 |

全Goop与#9仍开，#860旧48/3和S3两旧失败保。存心默认关，原进程pending不等重启恢复；#639身份迟到而事件先到窗口仍在。#13仅部分源码/离线。发行仍v0.348.0，正式安装271。

## 历史与清理

前十八轮固定在[49986576台账](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/499865764adec236feba6105c28fd5824ad7e3d4/docs/current/project-review-20261125.md)及[验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/499865764adec236feba6105c28fd5824ad7e3d4/docs/current/evidence-project-review-20261125/verification.md)，含PR1700伤害8/0、表现85/0、17负控及固定基线、PR1695黑洞439/0/r5等，不复制历史计划。

本轮独占TEMP，构建/CLR scratch按现役入口清理，保最小结果与活跃工作树。前轮32文件（首剑/刀4元数据、两轮Roll各14文件）拒绝、前十七轮pyc测试树及更早16文件/七根/14文件/八DLL拒绝不重试，不递归包含根绕过。不触local、正式插件、资源、存档配置和.codegraph。每个待推提交安全检查、实际PR合并后更新票面及短评论，核主仓HEAD=origin/main；父总表保持开放。
