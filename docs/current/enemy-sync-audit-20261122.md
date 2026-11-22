# 敌人同步全量复审（2026-11-22）

## 基线与覆盖

本轮基线为 `origin/main` `588749ec`（compat335/wire255）。整体目标继续 #6/#4；该台账追踪当前发现，不把已修几个边界当作全量完成。

Wiki 分类目录克隆于 `%TEMP%\etg-enemy-wiki-audit-20261122`，本地核到152个敌人分类记录；按其落地函数映射得到446个不同函数名。项目 CodeGraph 索引覆盖6,280个文件且 up-to-date；逐条分析仍需回到本仓库现行实现及 `decompiled/` 原版调用链核实。Wiki克隆未修改、未提交。分类映射不等于446个函数均已完成产品验收。

## 确定缺陷与候选

- #1381 / PR1383：`0xC2`敌人血量记录曾按字段创建临时数组；窄修复与零分配夹具已推送，PR待合。应用兼容代不变；实机未验。
- #1382 / PR1384：客机隔离敌人仍被原生 `RegisterEnemy` 放入活动/瞄准/房间事件集合。前缀现跳过这些副作用并保留 `EverHadEnemies`；补足该历史语义后的PR head 为 `38860fcb`，20项离线检查、7个变异及完整编译通过，PR待合；实机封门/增援未验。
- #1385 / PR1386：合法敌人ID从0分配。`0xCE`侍从事件接收端误拒0；死亡接管在状态缺失时把ID伪作0，而子件恢复又拒绝 `id == 0`。修改只拒负ID，并把状态存在性与 `wireId` 分开传递。离线用例覆盖ID 0落杖/丢帽、方向、墓碑、去重、ID 0子件恢复退休与缺状态时保留0号条目；未实机。
- #1378 / PR1379仍是另一条已开终态模板修复：`0x15`合法 owner 0 可恢复；不与 #1385 合并或重复认领。

## 后续审查

- Boss音乐 `0xCF` 把 owner 0 用作全局语义，但敌人ID 0也合法；客机按 `owner != 0` 才查敌人。该身份歧义影响 emitter 选择；原生方法确实把参数对象交给 Wwise，但现有代码称Boss曲为2D，且 `MaxAttenuation=0` 不能证明空间/总线后果。没有听觉或绑定证据证明可见产品偏差，不新建修复Issue。玩家枪龙消失 #924 仍为独立UNVERIFIABLE问题，勿把它归因于此。
- `SpawnEnemyOnDeath` 的部分分支先调 `AIActor.Spawn`，再移动/设动画；`OnEnemyEnabled` 可在实例化时先发定义，客机先按该位置建体，后续周期姿态再更新。这个排序允许短暂出生位置差，但未证明帧内实际偏位或玩家可见错误；保留候选，不以调用顺序推测修复。
- 全源码敌人ID零值门扫描确认 #1385 两处误拒已修；`TryFindEnemyActor` 使用 `-1` 表示未找到，其余本次命中的正值条件多属环境/独立对象身份，不直接套用 ushort 敌人ID口径。继续逐Wiki入口检查消息生产、接收、状态及终态闭环。
- 继续按Wiki函数入口审计原生创建/配置、房间归属、根/子表现、状态变化、死亡、退休、重用与迟到包；逐一查重开放Issue/PR。静态证据只用于定因，不取代跨端或实机验收。

## #1385验证边界

候选源基于 `588749ec`。`tests/test_bulletking_presentation.ps1` 经真实 `HandleBulletKingToadieEvents` 与 `PrepareBulletKingNativeDeathShow` 离线切片，71项原有线检查、零ID事件夹具、67项观察器、12项分析器和35项源码接线检查通过；完整构建551源/63 PNG/18引用，0错误99警告。独立静态复核确认正常ID、零ID与缺状态边界；该复核不是动态/实机测试。

没有运行游戏、Unity/Wwise或WINDOW配对；N/T不适用。完整Bullet King侍从特效、王座死亡演出、跨端呈现及全敌人族覆盖仍未验。两处本轮TEMP结果位于 `C:\Users\admin\AppData\Local\Temp\etgm-bulletking-zero-test-8df553385476448e8524afd41758b24d` 与 `C:\Users\admin\AppData\Local\Temp\etgm-bulletking-zero-build-1d1533b2eb314dd5b652fed09a99e097`；清理命令被执行策略拒绝，记录CLEANUP_BLOCKED，未绕过。输出只含离线夹具exe或私有编译DLL/结果，作为本轮结果残留。
