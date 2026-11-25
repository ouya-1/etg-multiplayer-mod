# 联机项目审查

2026-11-26，第十四轮进行中。用户要求审查整个项目的损坏、不一致、低效和退役内容，对有把握的修法交付Issue与实际修复PR；整体Goal仍active，不能将本批、断言数或行政关票当全产品完成率。

## 第十四轮当前范围

基线`2b66ee87`已fetch并核HEAD=origin/main，28开放票正文/1019完整去重评论、3里程碑、0开放PR与最新8提交已核。#519原Rage位循环重建改真实实例/退休，#483真实Jetpack三挂件，#1685快照丢失自燃等待；隔离写入，统一compat371/wire255，尚无新验收。#519历史3/4及失败不改，#483为0/4、#1685为0/3。当前不实机/部署/发行，未用WINDOW。下列第十三轮交付继续有效，本轮结束再收短固定历史链接。

## 当前基线与候选

开场`5013d2a6`已fetch并核HEAD=origin/main，32开放Issue正文/1034条去重完整评论、3里程碑、0开放PR及最近8提交已读。保主仓原未跟踪`tools/_review_ildump.ps1`。父游戏目录AGENTS不存在；PowerShell7禁profile，CodeGraph只导航，回实际源/反编译核实，不改索引。

实际[PR1684](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1684)已合`3cf64e3f`，包含四票产品，组合`ccad5b8e`、compat370/plugin0.370.0、wire255。产品作者、独立静核与命令执行分开，主线集中共享接线。当前不实机/部署/发行，未用WINDOW，N/T不适用。

## 修复与当前验收

| Issue | 实际修复 | 当前证据与边界 |
|---|---|---|
| #251 队友同伴抚摸 | 原生输入fallback内寻址真实slot/key/CanBePet，owner确认pet相位，原跟随仅适配petter中心，本人动画/枪手与观察双枪显隐；Stop保pending直到Ended | 独立44/0、三个负控及被动IL3项成立，619源组合构建通过；原票四条文字仍需原生双端/性能，本轮0/0（+0）不换分母 |
| #639 燃烧红爆点 | D7可靠Event；SDK拒收按目标保留，健康目标继续，binding/eventId一次消费；同handle新Peer/复用Peer退休旧目标 | 独立18/0、8负控、wire39/0；正常已具身份范围静核成立，2/4（+2）。recovery身份公告抑制与D7先到的丢失窗口、32条上限保留，R1/R2未实机 |
| #638 临时Cosmic | 真实temporary/portal根与canonical纹理采集，应用最终ghost body，保MetalSkin优先、退出恢复及body/material替换 | 独立129/0和7负控，Kepler静核接受，2/4（+2），R1/R2未实机 |
| #527 529旗帜 | 采真实附着实例与正反sprite，绑定当前最终body帧jetpack点、源局部姿态和一次深度残差，保fall/END_TIMES/终点 | 独立609/0、4关键负控；作者12负控、被动资源10项成立，Boyle静核接受，2/4（+2），R1/R2未实机 |

独立组合构建619源/63PNG/18引用、0错48警，候选DLL已清；opcode233/233、policy230行/reasons0、20负控，Hello30/0。相邻Event Retirement41/0、Reconnect Identity45/0、Death Presentation43/0；新模块在这些旧夹具中仅为范围外stub。详情、原失败和输出目录见[验证记录](evidence-project-review-20261125/verification.md)。四票已更新正文/短评论并行政关闭，明确源码已合入、实机未验，未补原生勾。

## 更正与限制

- #251等待Started时会开始商店排队动画，独立静核发现覆盖风险后补queuedAnimation；又复查原ghost/inputstate。首稿AllEnemies属性误用与Stop只发一次均已修。fixture首稿缺桩/错误类型导致编译失败，主线接手整文件编译及三端队列替身，不把替身当原生输入通过。
- #639从现役完整链修拒收与去重，不重做持续火苗。真实`HandleParticipantHello`复用returning Peer，单看引用不足，ClearSlot已同时退休目标。首次pose绑定不再清合法先到事件。恢复期间D7与身份准备不同步属于剩余边界，不宣称可靠通道等于无损产品。
- #638避免从未激活玩家持续空包；退出后重新捕获基础shader，并修正仍属于本次Cosmic的MetalSkin恢复缓存。#527避免从未存在旗帜30Hz空包；实际终点立即发、之后沿已有心跳重述。
- #527首稿按source body相对位置无法匹配最终body当前帧，已改真实jetpack定义；Height不得重复参与深度。真实失父短段保世界姿态，不按物品卡猜存在。

## 全项目仍需继续

| 审查域 | 已深入链路 | 剩余范围 |
|---|---|---|
| 传输/身份/恢复 | 握手、名册、退休、基线重试、drop、部分预算与事件 | 全恢复组合、重启pending、身份先后窗口、真实弱网/Steam和队列帧耗 |
| 玩家战斗 | 伤害、弹丸、Vitals、翻滚、变身、死亡复活、双持及具名反馈 | Weapons/ActiveEffects/Projectiles全部分支、枪道具变体 |
| 敌人/Boss | 复制死亡、激光挂点、池复借、Meduzi尸体、真实同伴位置/音乐 | 全Boss攻击/死亡/音频资源、复合生命周期、原生抚摸 |
| 房间/流程 | 楼层门、隐藏入口、机关、老鼠拳击、结算 | 全路线/Challenge/PastScene、拳击教程、暂停超时 |
| 经济/交互 | 拾取共享、个人币、宝箱传送、存心、神龛/NPC、桌技 | 各专题恢复组合、真实并发拾取与事务时序 |
| 表现/UI/工具 | 音频捕获、源时钟、残影资源、头像按键、构建发行同步 | 真实听感/像素、所有UI/角色资源、历史测试/native工具分支 |

全Goop与#9仍开；#860旧48/3失败保留，128/0不代Unity像素或全部baseline补偿。#1675平台61/0不代实际地格/乘员碰撞。存心默认关，原进程pending保留不等重启恢复。#13 O-R1仅源码/离线，不称所有同伴/orbital/临时召唤/抚摸与恢复通过。发行仍v0.348.0，正式安装271。

## 前序与清理

前十二轮完整结果固定在[5013d2a6台账](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/5013d2a67b07dc53affbe494e97bf38e80d989d5/docs/current/project-review-20261125.md)及[验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/5013d2a67b07dc53affbe494e97bf38e80d989d5/docs/current/evidence-project-review-20261125/verification.md)，保留PR1681四项已验、旧失败和更早链接，不复制第二套旧计划。

本轮fire/banner/fixture-adapters/cosmic/pet-tests/integration六工作树在集成、clean、worker关闭及绝对路径/全祖先与后代无reparse、owner/消费者核后已移除。新七个fixture-adapters输出根清理被工具策略拒绝，未执行shell、原样保留不重试；精确名单见验证记录。前十二轮14份文件、前十一轮八DLL及更早拒绝均未动。现役unitypy_site13保留。不触local、正式插件、资源、存档配置或.codegraph，不统计回收量。

四票各发≤300字结论，按“源码已合入、实机未验”行政关闭，原未勾/失败保留；父#6/#9/#10/#13/#14/#15/#332回读open。逐提交安全检查、明确路径暂存与正常同步，主仓合法快进后核HEAD=origin/main，保原未跟踪工具，整体目标继续。
