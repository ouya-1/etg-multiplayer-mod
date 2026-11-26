# 联机项目审查

2026-11-26，第十五轮。用户要求审查整个项目的损坏、不一致、低效和退役内容，对有把握的修法交付Issue与实际修复PR；整体Goal仍active，不能将本批、断言数或行政关票当全产品完成率。

## 基线与当前候选

开场`d031d299`已fetch并核HEAD=origin/main，26开放Issue正文/1010条去重完整评论、3里程碑、0开放PR及最新8提交已取。#219/#233正文和全部评论已读，按#374合并说明重开原功能票，不另换原六条判据。主仓历史未跟踪`tools/_review_ildump.ps1`未动；父AGENTS不存在，PowerShell7禁profile，CodeGraph先导航，源/反编译实核，不改索引。

实际[PR1687](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1687)已合`ae3a2636`，含两项产品与共享接线，最终产品`f54033bc`，compat372/plugin0.372.0、wire255。实现、独立静核与命令执行分开。当前不实机/部署/发行，未用WINDOW，N/T不适用。

## 修复与证据

| Issue | 实际修复 | 证据与边界 |
|---|---|---|
| #219 枪灯 | 主副手真实Gun.light强度/颜色/姿态/启停，帧末采集；最终gun anchor与实际worldZ-worldY残差，纯Light消费；普通变化沿快照节流、终点心跳重述 | 独立167/0、三有效负控；共享helper补测后独立169/0。15灯被动资源绑定与原充能/结束方法执行成立；真实照明/帧序未验，原0/6（+0）保 |
| #233 Mask对白 | 真实DoAmbientTalk选中原文、talkPoint/框Instance/登记与终点，固定原文本，不重选概率/友情；同框不重建，等descriptor时保原揭字 | 独立旧340/0后新增正常等待修复，当前独立345/0、四有效负控；原0/6（+0）保。真实字体/揭字时序、双端/Steam未验 |

最终组合633源/63PNG/18引用、0错48警，compiler0、scratch与DLL清；opcode238/238、policy235行/reasons0，Hello compat372为30/0。实际结果/输出及未验边界见[验证](evidence-project-review-20261125/verification.md)与[枪灯/对白专题](gun-light-mask-dialogue-20261126.md)。两票正文/≤300字结论已更新，原判据含原生闭环，未因离线结果补勾；按“源码已合入、实机未验”行政关闭，父#374及总表继续开放。

## 发现与纠正

- 824数据库槽只读确认15个Gun.light绑定；444常亮强度3/范围3，其余约5.28/1.64，base全1，不能用phase/base猜。灯ObjectHeightController实际height=-0.8，原Update强制worldZ=worldY+0.8。
- Mask prefab的roomsToRankUp是3，源码默认10不能代真实资源。首checker猜10失败保留，实际字段正确；修期待后六项成立，独立资源再读相同事实。
- 原Gun.ToggleRenderers不切Light、也不触TalkingGun.OnDisable；首稿remote可见门误灭灯/停对白已移除，真实source属性决定存在。owner/Vitals缺失也发对白终点，避免远端无限寿命残留。
- Halley独核发现同root/Instance等descriptor时被清再建会重播揭字，已保现存框、处理真实clear；新root/Instance仍等合法descriptor才建。不得给visual.origin加revision等值门，其正常复用会误挡主枪。
- 新RestartOnWait首负控345/12未命中等待断言：Unity伪null等号使已销毁对象等于null。改真实存活及ReferenceEquals后345/25，保首无效负控；没有按变异名人工增加失败。

## 全项目仍需继续

| 审查域 | 已深入链路 | 剩余范围 |
|---|---|---|
| 传输/身份/恢复 | 握手、名册、退休、基线重试、drop、部分预算与事件 | 全恢复组合、重启pending、身份先后窗口、真实弱网/Steam和队列帧耗 |
| 玩家战斗 | 伤害、弹丸、Vitals、翻滚、变身、死亡复活、双持及具名反馈 | Weapons/ActiveEffects/Projectiles全部分支、枪道具变体 |
| 敌人/Boss | 复制死亡、激光挂点、池复借、Meduzi尸体、真实同伴位置/音乐 | 全Boss攻击/死亡/音频资源、复合生命周期、原生抚摸 |
| 房间/流程 | 楼层门、隐藏入口、机关、老鼠拳击、结算 | 全路线/Challenge/PastScene、拳击教程、暂停超时 |
| 经济/交互 | 拾取共享、个人币、宝箱传送、存心、神龛/NPC、桌技 | 各专题恢复组合、真实并发拾取与事务时序 |
| 表现/UI/工具 | 音频、源时钟、残影、玩家挂件、枪灯/对白、构建发行 | 真实听感/像素、所有UI/角色资源、历史测试/native工具分支 |

全Goop与#9仍开，#860旧48/3与S3两旧失败保。存心默认关，原进程pending不等重启恢复；#639恢复身份迟到而事件先到的窗口仍在。#13仅部分源码/离线，不称所有同伴/orbital/临时召唤/恢复已验。发行仍v0.348.0，正式安装271。

## 历史与清理

前十四轮完整结果固定在[d031d299台账](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/d031d299acf442889c15d9956bfb1ef5553f82b6/docs/current/project-review-20261125.md)及[验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/d031d299acf442889c15d9956bfb1ef5553f82b6/docs/current/evidence-project-review-20261125/verification.md)，保PR1686及更早历史，不复制旧计划。

本轮gun-light/mask-talk/integration三工作树已集成、clean、worker关闭，并核绝对TEMP/祖先后代无reparse/owner/无消费者后移除。专属CLR与build生成物、相邻回归scratch由现役流程清理，保轻量结果，本轮无新增清理拒绝。前十四轮16生成文件、前十三轮七输出根、前十二轮14桌技文件、前十一轮八DLL及更早拒绝均未重试。当前unitypy_site13为资源读取依赖保留，不触local、正式插件、资源、存档配置或.codegraph。

逐待推提交安全检查、明确路径暂存与正常推送/PR合并，主仓合法快进并核HEAD=origin/main，保原历史未跟踪工具。整体Goal继续，不将两票源码合入当全产品完成。
