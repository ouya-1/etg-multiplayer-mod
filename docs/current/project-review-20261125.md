# 联机项目审查

2026-11-26，第十五轮进行中。用户要求审查整个项目的损坏、不一致、低效和退役内容，对有把握的修法交付Issue与实际修复PR；整体Goal仍active，不能将本批、断言数或行政关票当全产品完成率。

## 第十五轮当前范围

基线`d031d299`已fetch并核HEAD=origin/main，26开放Issue正文/1010完整去重评论、3里程碑、0开放PR及最新8提交已取。按#374说明重开#219枪灯与#233 Mask对白，读原票全部评论、保旧失败/UNCOVERED与0/6，父表仍0/2；隔离实现真实来源到最终主副枪，统一compat372/wire255。被动资源确认15实际灯及338：444强度3/范围3，其余5.28/1.64，ObjectHeightController真实height=-0.8；Mask阈值实际3、概率0.5。首资源checker猜源码默认10而失败，改真实资源3后六项成立，旧失败保；不执行原生、不改资产。下列十四轮交付仍有效，本轮结束转不可变历史链接。

## 基线与当前候选

开场`2b66ee87`已fetch并核HEAD=origin/main，28开放Issue正文/1019条去重完整评论、3里程碑、0开放PR及最新8提交已读。保主仓原未跟踪`tools/_review_ildump.ps1`。父游戏目录AGENTS不存在；PowerShell7禁profile，CodeGraph只导航，回实际源/反编译核实，不改索引。

实际[PR1686](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1686)已合`08e1f118`，包含三票产品与共享接线，统一compat371/plugin0.371.0、wire255。作者、独立静核与命令执行分开。当前不实机/部署/发行，未用WINDOW，N/T不适用。

## 修复与证据

| Issue | 修复 | 当前证据与边界 |
|---|---|---|
| #1685 Goop自燃等待 | 完整/轻量capture、wire/RLE与恢复保真实剩余等待；21B cell配880B payload，维持40run/part与64parts容量 | 独立503/0及两有效负控、组合构建通过，2/3（+2）。不足20ms量化、网络年龄/传播/冰历史与真实接触未覆盖；相邻S3两旧失败保 |
| #519 353脸谱 | 真实instanceVFX/帧/姿态/显隐、out尾部与池终点；可靠生命周期按目标排队，替换Rage位循环重建 | 独立118/0及五有效负控，作者六有效负控；保历史3/4（+0），不把旧5秒/循环1秒记录改成新方案原生证据 |
| #483 106喷气背包 | 真实activeItem实例三sprite，帧末采集，最终body当前jetpack挂点与一次深度残差；保原floor clipper和启停终点 | 独立30/0及三有效负控、产品/夹具静核和组合构建通过，2/4（+2）；引擎调度、裁剪几何/像素与双端时序未验 |

组合`d797f459`独立626源/63PNG/18引用、0错48警，compiler0、scratch与DLL已清；opcode236/236、policy233行/reasons0及解析/策略负控通过，Hello30/0。相邻Event41/0与Reconnect45/0通过。细节与输出见[验证](evidence-project-review-20261125/verification.md)、[Goop](issue1685-goop-self-ignition.md)、[脸谱/背包](player-rage-jetpack-20261126.md)。旧失败及历史验收均保留，三功能票已更新正文/短评论，按“源码已合入、实机未验”行政关闭，父总表继续开放。

## 审查更正

- Goop扩字段曾使旧800B分片容量从40降36run；独核发现后改880B，连envelope954B仍在1200预算内。S3首次误选旧输入，后缺外围桩编译失败；只补Clear用HashSet后旧/当前同67检查2失败，未改原断言。
- Rage第一独立夹具34/2来自三事件错期待两包及out帧越界；改fixture后118/0。为虚构END10后State11引入的instance高水位已撤回，真实旧State为9，不能误伤多个item逆序结束；原event序号过滤已处理。
- Jetpack首fixture手置instance、空send和clipper布尔桩不能验证生产链，现改摘取真实JetpackItem/PC附着及深度方法、实际采发收消费。独核“clip38/7/8被frame界限拒绝”属误读，已撤回，未据此改正确产品。

## 全项目仍需继续

| 审查域 | 已深入链路 | 剩余范围 |
|---|---|---|
| 传输/身份/恢复 | 握手、名册、退休、基线重试、drop、部分预算与事件 | 全恢复组合、重启pending、身份先后窗口、真实弱网/Steam和队列帧耗 |
| 玩家战斗 | 伤害、弹丸、Vitals、翻滚、变身、死亡复活、双持及具名反馈 | Weapons/ActiveEffects/Projectiles全部分支、枪道具变体 |
| 敌人/Boss | 复制死亡、激光挂点、池复借、Meduzi尸体、真实同伴位置/音乐 | 全Boss攻击/死亡/音频资源、复合生命周期、原生抚摸 |
| 房间/流程 | 楼层门、隐藏入口、机关、老鼠拳击、结算 | 全路线/Challenge/PastScene、拳击教程、暂停超时 |
| 经济/交互 | 拾取共享、个人币、宝箱传送、存心、神龛/NPC、桌技 | 各专题恢复组合、真实并发拾取与事务时序 |
| 表现/UI/工具 | 音频捕获、源时钟、残影资源、头像按键、构建发行同步 | 真实听感/像素、所有UI/角色资源、历史测试/native工具分支 |

全Goop与#9仍开；#860旧48/3失败、S3两失败保留。#1675平台61/0不代实际地格/乘员碰撞。存心默认关，原进程pending保留不等重启恢复。#639恢复身份迟到而D7先到的丢失窗口仍在。#13 O-R1仅源码/离线，不称所有同伴/orbital/临时召唤/抚摸与恢复通过。发行仍v0.348.0，正式安装271。

## 前序与清理

前十三轮结果固定在[2b66ee87台账](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/2b66ee872c72a065c6ddda2f5f93f5edc0aa204d/docs/current/project-review-20261125.md)及[验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/2b66ee872c72a065c6ddda2f5f93f5edc0aa204d/docs/current/evidence-project-review-20261125/verification.md)，保PR1684四票与更早历史；不复制第二套旧计划。

本轮rage/goop-tests/jetpack/integration四工作树已在集成、clean、worker终态与绝对路径/祖先后代无reparse/owner/无消费者核后移除。Goop、Rage、Jetpack及组合构建的生成源码/EXE/DLL由现役runner清理，仅保轻量证据，Jetpack旧a轮scratch亦已补清。本轮相邻退休两输出的16个生成文件清理被策略拒绝，原样保留；前十三轮七个输出根、前十二轮14份桌技文件、前十一轮八DLL及更早拒绝均不重试。unitypy_site13为当前被动资源依赖保留。不触local、正式插件、资源、存档配置或.codegraph，不统计回收量。

逐待推提交安全检查、明确路径提交、正常推分支/PR合并与主仓快进，核HEAD=origin/main；保原未跟踪工具。整体Goal继续，不以三张子票合入关闭全项目审查。
