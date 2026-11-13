# 2026-11-14 玩家反馈八项回归审查

总表 [#916](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/916)。排查基线 `origin/main 1f4a27cf`，正式用户版本 v0.271.0 / wire255 / compat271。独立工作树，只提交新修复 PR；不部署、不发行、不启动游戏。另一会话合旧 PR，主线当前摘要由其维护，本专题不覆盖未提交工作。待推候选正常融合当时最新 main，旧版本不是回退目标。

## 确定发现与边界

| 问题/子票 | 确定源码反例 | 本轮边界 |
|---|---|---|
| 1 幽灵射击 #917 | `GhostShots:99` 读取 `GetButton`，新按 `ConsumedDown=false`，ghost原生分支不进枪输入，意图不产生 | 保缓冲Down/Hold/Up及点击抑制的窄修准备中；不重写原生枪或灰弹 |
| 2 换层拾币 #921 | `Currency:2115/854` 将主机Collected的remove/Gone统一导入Expired；`Income:823`拒不同终态baseline，跨层保留错误状态 | 需保留主机真实终态，不能清账本洗绿；旧#710 r30根因仍未知 |
| 3 左图鉴图标 #922 | `DropInfoPanel:367/625`丢选中sprite，按pickupId借其他玩家活枪/结算缓存；合法同ID不同变形可错图 | 保实际collection+spriteId；fallback `Scoreboard:2605`翻转原生UV也有确定错误，现场未证走该支路 |
| 4 坑死救援 #918 | `Lifecycle:639`清Falling但漏Others，`:641`保存false；救起`:1028`恢复false，`:1042`因非Falling不再处理 | 一行坑收尾恢复Others先于快照；非坑/替换对象快照不变。2秒血量无敌正常，false物理/LOS不等于所有敌人目标null |
| 5 枪龙弹幕 #920 | `Projectiles:1638`负漂移丢坐标却刷新freshness；`:2293`未知终点后允许旧snapshot建有伤害活弹 | 复用#829单向漂移与现有退休账；已结束短命弹不补危险首显。无本次逐弹证据，不宣称反馈唯一归因 |
| 6 墙怪镜头 #919 | `Bosses:1864/2099`跟随恢复嵌在Manual条件；原生DemonWall.OnDestroy只关manual，租约释放漏tracking | 仅已有owned释放分支解耦tracking，不全局夺锁 |
| 7 枪龙BGM #924 | 已有原生二阶段直切同步；缓存失败写applied、普通音乐双路是候选风险，未证现场触发 | **UNVERIFIABLE**，不盲目周期Stop/重播，不重复旧直切修复 |
| 8 Boss重影 #923 | 0x10 body与0x70 intro双绘；Dragun Dummy又有0xAD副本；dummy source=64与shadow bit6共用 | 需就近分清显示所有权，保Gull/Meduzi真正独立替身，不全删intro或按帧号猜source |

四专域只读审查已完成，覆盖各入口/网络/原生副作用/缓存及清理，并读相关完整票评论；不是逐行审完整仓库或全量功能验收。实施、命令执行、独立静态核验分开；源码反例不等于本次玩家会话实机归因。旧#65只验主机墙几何与客机最多256个复制体存在/看见，不比同id双端坐标/安全空隙；旧#91只在主机端以距离粗判tracking，旧#413 A3缺Others/真实接弹，原PASS及失败均保留、不继承为本次PASS。

## 基线与检查入口

Gitea开放功能票84（2页）、PR32（1页）、里程碑3（1页）和main最新10提交已读。#65/#91/#242/#413/#466/#469/#473/#481/#487/#501/#710/#830/#837正文及全部评论分页读取。PS7/Python启动成立；pwsh内Git被隔离守卫拒，用户授权本轮仅Git例外直接执行后，核自有分支/1f4a27cf和src无改动成立，不把原拒绝命令改写通过。

现役私有构建 **PlanOnly** 实际通过466源/63PNG/18引用，compiler `ran=false`，不是完整编译。工具根为原仓库，明确 `SourceDirectory=<本树/src>`；输出 `%TEMP%/etgm916-plan-baseline-20261114/result.json`，仅保轻量结果，compile scratch由工具核路径/重解析点/进程后清除。原工具HEAD已由另一会话推进，产品sourceHead仍1f4a27cf。

## 交付进度

[首批#917/#918/#919离线交付](player-eight-first-fixes-20261114.md)已PR925合入；幽灵受控切片12/0、坑/镜头13/0及旧入口/负控按预期，完整467源编译0/100警告。[第二批#920/#921/#922/#923/#926](player-eight-second-fixes-20261114.md)已冻结compat276，币116/0、敌弹29/0、开场48/0、音乐缓存5/0及图标方法切片通过，完整467源编译0/100警告、角标42/0；准备PR，部分资源/完整生命周期与实机缺证保留。#924真实BGM定因仍UNVERIFIABLE。原玩家条件均不补勾。

当前进度：已勾 0/8（本轮 +0）。子票原玩家验收均未勾。修复与离线结果按各票更新；没有实机、Steam/异地四人、正常流程、像素或同Tick证据。未使用WINDOW，不倒填N/T。总表不随子PR行政合关。正式0.271.0保持原状。
