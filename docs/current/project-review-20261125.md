# 联机项目审查

2026-11-26，第十二轮进行中。用户要求检查整个项目的损坏、不一致、低效和退役内容，对有把握的修法交付Issue与实际修复PR。整体目标仍未完成；源码规模、断言数和行政关票不作功能完成率。

## 当前基线与候选

开场`ad2bced5`已fetch并核HEAD=origin/main，34开放Issue正文/1040条去重完整评论、3里程碑、0开放PR及最近8提交已读。保主仓原未跟踪`tools/_review_ildump.ps1`。父游戏目录AGENTS不存在；PowerShell7禁profile，CodeGraph仅导航，回实际源码/反编译核实，不改索引。

实际修复[PR1681](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1681)现含#502、#1682、#1683及#637，集成`89f009f2`，compat369/plugin0.369.0、wire255。主线集中接共享入口，产品作者、独立静核与独立命令执行分开。当前不游戏/Unity/Wwise/Steam执行，不部署、不发行；未用WINDOW，N/T不适用。

## 修复与当前验收

| Issue | 实际修复 | 证据与待完成项 |
|---|---|---|
| #502 桌技愤怒 | 首次slot/binding进入0x7C原保留位，独立于推桌者；只门控原生HandleRageEffect，保原生倍率/计时及其它DoEffect，连锁继承首来源 | 独立核心51/0，两负控51/4、51/6；TableSync307/0、MicroBlank54/0及原负控成立。Ohm静核接受、完整编译过，2/4；R1/R2未实机 |
| #1682 胜利音乐 | 胜利位纳入客机已应用缓存，成功后写入、清理复位；保周期快照与失败重试 | 独立实际源/收链11/0、旧源11/3；Einstein静核接受枪魂同层复位可达性及缓存语义，完整编译过，2/3；R1未实机，#924现场定因仍缺 |
| #1683 Goop电粒子 | 电化剩余时长不再赋给粒子冷却；首次电化清零，已电化格再安装保本端冷却 | 独立155/0、旧155/21、无条件清0 155/11；补过期残冷却再电化后168/0、漏清零168/2。Leibniz静核接受、完整编译过，2/3；R1未实机，#9不收口 |
| #637 井靴残影 | 真实315 controller/shadow出生、隐藏回池、复借与终点；C8状态/24可靠事件；按真实图集/材质/世界位置独立显示，断连/换层清理 | 独立source→consumer30/0、深度/误销毁负控30/1与30/2；codec12/0、资源163/0。Leibniz定点解除鼠库阻断，完整编译过，2/4；R1/R2未实机 |

首#502编译608源0错50警；两处object比较改ReferenceEquals后，最终四产品组合`89f009f2`独立611源/63PNG/18引用、0错48警，输出已清。opcode230/230可达、policy reasons0、20负控成立，Hello30/0；首C8未登记audit delta失败保留，补登记后独立重跑。详见[验证记录](evidence-project-review-20261125/verification.md)。

## 退回与更正

- 音乐最初金化NoVictory链撤回：高级体先Spawn并注册存活，EndBossState会提前return。正控改为现役主机枪魂复位未奖励单Boss房，重新挑战后胜利；真实postfix→send→wire→receive→apply旧源三种漏中间Play均复现。首手置6/0、房型/端切换夹具错误不充当产品验收。[来源](boss-music-victory-review-20261126.md)
- Goop无条件置0首候选局部72/0仍被退回。连续安装会重置冷却，0.5秒压力负控发射4对2；最终保冷却为2对2。0.5/1秒是压力用例，非实测安装间隔，fresh-cut节流2秒不等安装周期。再电化实际残余冷却0.275秒，新增两条断言捕获漏重置；主线早报负控1项为计数估错，实际168/2。[来源](issue1683-goop-electric-cooldown.md)
- #637原LoadResourceByGUID没有实际prefab注册，改读真实body base/alt、飞船/尸体、Eevee随机库及607面具/160骑士/667鼠套库精确GUID并缓存。首次漏鼠库由独立静核退回；全原生OverrideAnimationLibrary赋值已定位这三物品来源。Drop只销controller，现存影子可能冻结至场景清理，不能编造退场计时；暂禁用controller不丢绑定。[来源](../../tests/PlayerDownwellAfterImageSources.md)
- #502无动画FlipCompleted在IsFlipped赋值前触发，原null animator异常保留，未为夹具提前置位或修原生代码。核心与相邻回归分开，shape绿测不能代真实来源与Rage行为。现役TableSync取消旧哈希回执，使用独占TEMP并清生成物。

## 覆盖边界与后续范围

| 审查域 | 已深入链路 | 仍需继续 |
|---|---|---|
| 传输/身份/恢复 | 握手名册、连接退休、基线重试、真实drop、部分恢复与预算 | 全部恢复组合、重启pending、真实弱网/Steam、队列帧耗 |
| 玩家战斗 | 伤害、弹丸、Vitals、翻滚变身、死亡复活、双持与具名反馈 | Weapons/ActiveEffects/Projectiles全部分支、枪道具变体 |
| 敌人/Boss | 复制死亡、激光挂点、池复借、Meduzi尸体、同伴真实位置与本轮音乐 | 全Boss攻击/死亡/音频资源、复合生命周期、#251抚摸 |
| 房间/流程 | 楼层门、隐藏入口、机关、老鼠拳击、结算 | 全路线/Challenge/PastScene、拳击教程和暂停跨端超时 |
| 经济/交互 | 拾取共享、个人币、宝箱传送、存心、神龛/NPC、桌技来源 | 各专题恢复组合、真实并发拾取和事务时序 |
| 表现/UI/工具 | 音频捕获、源时钟、具名残影资源、头像按键、构建发行与同步安全 | 真实听感/像素、全部UI/角色资源、历史测试/native工具分支 |

全Goop语义及#9仍开放；#860旧48/3失败保留，第八轮128/0不代Unity像素和全部自动baseline补偿。#1675平台61/0不代真实乘员/地格/碰撞。存心默认关，原进程pending保留不等进程重启恢复。#13 O-R1只交源码/离线，未宣称所有同伴/orbital/临时召唤/抚摸及全部恢复通过。

## 前序接受结果

第十一轮PR1680合`b30e9f80`，#1677/#1678/#1679各2/3、#662为2/4关票，最终607源0错48警、compat368，未实机。前三类与香烟落坑/批量断连最终复核均保留；旧首编译、首香烟197项的遗漏不改写。其完整票号、证据和清理拒绝固定在：

- [前十一轮台账（ad2bced5）](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/ad2bced576abf7c11553610a07b7b06d2d1f4321/docs/current/project-review-20261125.md)
- [前十一轮验证（ad2bced5）](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/ad2bced576abf7c11553610a07b7b06d2d1f4321/docs/current/evidence-project-review-20261125/verification.md)

上述原文继续链接前十轮`2a504029`，不复制旧计划、不改写冻结结果。发行仍v0.348.0，正式安装271未因本轮源码工作改变。

## 清理与交付

每个待推提交安全检查，明确路径暂存，正常push/PR；不整库暂存、强推或后台同步。当前四功能票仍open，PR保持WIP；合入后按“源码已合入、实机未验”行政关闭，未验项不补勾，父总表不自动关闭。NAS同步最后须核主仓HEAD=origin/main。

本轮Goop/music/afterimage三工作树已在clean、源已集成、worker关闭及路径/owner/无reparse/无消费者核实后移除；integration/table-check待提交收尾。各独立runner已清scratch/EXE，作者早期生成输入/二进制已核清，结果与失败日志留存。现役unitypy_site13为只读资源依赖。第十一轮八DLL及更早BLOCKED不重试，不触local、正式插件/资源/存档配置/.codegraph，不统计回收量。全项目审查继续，不把本批四票当整体完成。
