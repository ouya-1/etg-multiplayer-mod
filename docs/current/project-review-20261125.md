# 联机项目审查

2026-11-26，第十八轮。全项目Goal仍active；当前修复#44瞬时单目标攻击，不能把一张子票或离线断言数当全产品完成率。

## 2026-11-26 并行审查：图鉴与 Boss 集结

- #1711/PR1713 已合，复核教程箱的特殊品质枪 221、老鼠奖励枪 626（无限弹、15 发弹匣）。图鉴修复及负例见[专题](drop-info-details-20261114.md)；未实机。
- #1712：主机普通小怪也走 Boss 集结前缀。原生 `BehaviorSpeculator.Start` 把同一 `AIActor` 写入私有字段，`Update` 直接读取。改为 Harmony 按值注入；不缓存 Boss 身份或集结相位。离线真实 Harmony＋替身八例裁决不变，该前缀查组件 6→0；组合 640 源编译 0 错 48 警、鼠 Boss 房间 19/0。旧 Blockner 夹具编译受阻；Meduzi 动画夹具另有缺字段编译错误，不记通过。未量帧耗、未实机、未用 WINDOW。
- #1717：#1712/PR1716 已合。其相邻 Meduzi 动画夹具之前无法编译（CS1061/CS0103/CS0246）；只修测试切片与两个时钟替身默认值，未删断言、未改产品。当前源码和石化波加入前的 `6e682892^` 对照各自执行 217 项、0 失败。与旧 Blockner 编译缺 `ShrineChestResult` 等类型是两件事；该旧失败保留。
- 横向筛查：1242 份 PowerShell、478 份 Python 语法通过；1864 份 JSON 解析通过，JSONL 唯一坏行是自检预期（11/0）。这不是全仓行为审查。MonoGc 私有构建计划因机器无指定 MSVC/SDK 受阻；托管 Product、Probe 与 Dragun 测试目标能编译。枪 145 命中变形、200 魅惑、626 奶酪的源端命中与新体首姿态仍需单独交付。

## 基线与当前范围

开场基线`c8323c85`，已fetch核HEAD=origin/main；26开放Issue正文/1013条去重完整评论、3里程碑、0开放PR、最新8提交已取。#44按#373说明重开，原0/8、5112失败及5727作废结果保留。随后并行PR1697已合，正常快进候选至`f4182d2d`，保留#1696全部产品/测试与状态记录，读正文/全部评论；不reset/rebase。主仓历史未跟踪`tools/_review_ildump.ps1`未动；父AGENTS不存在，PowerShell7禁profile，CodeGraph先导航、源码/只读IL实核，不改索引。

compat375/plugin0.375.0、wire255，实际[PR1700](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1700)已合`8701de74`，服务器状态已回读。#44正文与短评论已更新，按源码已合入、实机未验行政关闭，原0/8不补勾；父#373仍0/22开放。并行PR1697/1699/1702/1704已读正文/全部评论，正常合并保两边实现；`d3be018d`最终组合640源0错48警。主线实现/集成、Mill隔离表现、Faraday隔离伤害夹具、Arendt独立静核、Russell执行分开。无游戏/Unity/Wwise/Steam执行、部署或发行；未用WINDOW，N/T不适用。[专题](instant-single-audit-20261126.md)、[验证](evidence-project-review-20261125/verification.md)记录边界。

## 确认的缺陷与修复

- 枪537实际启用的CriticalReplacementProjectile无根精灵且单帧结束。现役房间目标适配遗漏InstantDamageOneEnemyProjectile，房间列表不含网络副本，副本AIActor禁用又被原生isActiveAndEnabled过滤，导致源瞄点选敌落空。
- 保留原生Move最近瞄点选择，只接入副本房间候选和活动性。原生ProcessEnemy直接使用baseData.damage，标准上行却会额外乘Boss倍率且不带击退；新子类型0x3C保原始伤害、零伤害方向及实际击退，即时/排队都处理。
- 真实white/sticky已启用，camera/ambient关闭；实际Firework还出现在死亡命中池。新0x36通道捕获源实际表现调用和最终VFX对象位置，远端只重放表现，不重选目标或产生第二次攻击。
- 独立原生单目标/主机伤害8/0、固定基线与5负控有效；表现85/0与12负控有效。既有Combat33/33、相邻剑31/刀29/翻滚78/Devolver182/Freeze219全部无失败，Hello375为30/0、opcode241/241，组合640源0错48警。只算各自离线边界，不代实机验收。

## 全项目仍需继续

| 审查域 | 已深入链路 | 剩余范围 |
|---|---|---|
| 传输/身份/恢复 | 握手、名册、退休、基线重试、drop、部分预算与事件 | 全恢复组合、重启pending、身份先后窗口、真实弱网/Steam和队列帧耗 |
| 玩家战斗 | 伤害、弹丸、Vitals、翻滚、变身、死亡复活、双持、黑洞、瞬时单目标候选 | Weapons/ActiveEffects/Projectiles全部分支、枪道具变体、跨端原生时序 |
| 敌人/Boss | 复制死亡、激光挂点、池复借、Meduzi尸体、真实同伴位置/音乐 | 全Boss攻击/死亡/音频资源、复合生命周期、原生抚摸 |
| 房间/流程 | 楼层门、隐藏入口、机关、老鼠拳击、结算 | 全路线/Challenge/PastScene、拳击教程、暂停超时 |
| 经济/交互 | 拾取共享、个人币、宝箱传送、存心、神龛/NPC、桌技 | 各专题恢复组合、真实并发拾取与事务时序 |
| 表现/UI/工具 | 音频、源时钟、残影、玩家挂件、枪灯/对白、黑洞后处理、单目标瞬时效果候选 | 真实听感/像素、所有UI/角色资源、历史测试/native工具分支 |

全Goop与#9仍开，#860旧48/3与S3两旧失败保。存心默认关，原进程pending不等重启恢复；#639恢复身份迟到而事件先到窗口仍在。#13仅部分源码/离线。发行仍v0.348.0，正式安装271。当前#44保持0/8（本轮+0）、父#373保持0/22（本轮+0）。

## 历史与清理

前十七轮固定在[c8323c85台账](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/c8323c85ee3c31c2bedd2147ff21b8cecc36ab4a/docs/current/project-review-20261125.md)及[验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/c8323c85ee3c31c2bedd2147ff21b8cecc36ab4a/docs/current/evidence-project-review-20261125/verification.md)，含PR1695黑洞物理/行星计数439/0、九负控、主机伤害33/0与更早结果，不复制旧计划。

新构建/CLR scratch按入口清理，保轻量结果；两作者树和集成树已核路径/重解析点/归属/消费者后移除，四工作者关闭。本轮首剑/刀4元数据及首Roll14生成文件、Roll复跑14生成文件清理遭自动审批拒绝，原地保留，不重试或递归包含根绕过。前轮pyc测试树及更早16文件、七根、14文件、八DLL拒绝保。unitypy_site13依赖保；不触local、正式插件、资源、存档配置或.codegraph。逐提交安全检查、实际PR已合、票面/短评论更新，主仓保持detached并正常快进同步，核HEAD=origin/main。
