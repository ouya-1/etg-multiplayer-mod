# 爆炸怪物同步调查（进行中）

用户反馈：多种怪物爆炸特效未同步。九种名单不是完整目录；调查应继续识别同类路径，不能把普通死亡视觉、爆炸弹、自爆和连锁爆炸混成一种效果。

## OMP 分工

Run: `run_8db866aeb43b`。全部任务为只读研究，不授权启动游戏、改源码或部署。

| 组 | Wiki 页面 | Task / Dispatch | 当前证据 |
| --- | --- | --- | --- |
| A | [Pinhead](https://enterthegungeon.wiki.gg/wiki/Pinhead)、[Nitra](https://enterthegungeon.wiki.gg/wiki/Nitra)、[Bombshee](https://enterthegungeon.wiki.gg/wiki/Bombshee) | `task_ab850cf71a79` / `ctx_ccad3fc142ba` | 已收到正式 worker_done，调查报告已回收；终端 released，transcript captured。仅研究完成，不是修复验收 |
| B | [Rubber Kin](https://enterthegungeon.wiki.gg/wiki/Rubber_Kin)、[Beadie](https://enterthegungeon.wiki.gg/wiki/Beadie)、[Agonizer](https://enterthegungeon.wiki.gg/wiki/Agonizer) | `task_f890328114a7` / `ctx_b59e0ccfbc28` | 已回收正式报告 `msg_0bb53df016c9`；worker-show 为 completed/succeeded，已 released（terminal archive captured），交付 `delivery_4a0488f32012` 已确认。未重复派单，研究非实测 |
| C | [Minelet](https://enterthegungeon.wiki.gg/wiki/Minelet)、[Mountain Cube](https://enterthegungeon.wiki.gg/wiki/Mountain_Cube)、[Det](https://enterthegungeon.wiki.gg/wiki/Det) | `task_cdc58efcd37a` / `ctx_4292043c93e5` | 已正式交付 `msg_fe84527fe488`，`delivery_d61e31072860` 已确认；终端 released、transcript captured，本会话已回收完整报告并初审。未有逐敌人实测 |

恢复依据是用户明确看到 B/C 的已有任务停在输入框，并非仅凭超时推断。对原终端 `term_34119af7-10b9-4f9e-a615-451785ede3dc` 和 `term_49a4dbe2-5397-4722-a66d-cb2811dbc245` 各执行一次 `orca terminal send --terminal ... --enter --json`，没有新建会话、重复任务文本或改变 Dispatch。后续必须确认实际执行输出，不能把 input_accepted 当作 turn_started。

研究 transcript 曾使用 bash，A 还使用临时文件路径；已发送纠正消息，要求使用指定 PowerShell 7、不写任何文件并检查收件箱。不能宣称所有研究操作均遵守只读/外壳要求。协调者本轮只改目标及研究文档，未改产品源码。

## 主代理已独立核实的源码差异

下面只是通用路径差异，不是九种怪物逐一归因，更不是实机验收。

1. `src/EtgMultiplayerDeathFx.cs:193` 的 `PresentDeathExplosion(AIActor actor)` 读取子节点 `ExplodeOnDeath`，在 `:206` 直接取 `exploder.explosionData`，`:207` 在 effect 为空时计 missing 并返回，`:213` 仅生成一次 VFX。
2. `decompiled/Exploder.cs:19` 的原生 `Explode` 则先在 `:21-24` 检查 `data.useDefaultExplosion`，转到 `Dungeon.sharedSettingsPrefab.DefaultExplosionData`。因此当前客户端路径没有覆盖这一原生资源选择分支；需证明具体敌人配置后才能归因其缺失效果。
3. `decompiled/ExplodeOnDeath.cs:31` 的 `OnTrigger` 先爆炸，若 `LinearChainExplosion` 为真，再启动 `HandleChainExplosion()`。该协程按主机目标方向、距离、墙体有效点生成预警标记，在计划时点使用 `LinearChainExplosionData` 逐点爆炸并清理标记。当前 `PresentDeathExplosion` 没有这一链路。
4. `src/EtgMultiplayerEnemyDeathProfiles.cs:49-53` 的 `FlagExplosion=4` 只表示发生过死亡爆炸；描述符本身不承载连锁目标、每个落点或爆炸时刻。不能让客户端重新运行带伤害的原生爆炸/AI 来弥补视觉。

## 报告复核与验收要求

### B/C 回收与主代理初审（本会话）

- B 完整交付：`build/explosive-recovery-delivery-20261004.json`；C 完整原文：`build/explosive-C-report.txt`（从 Orca inbox 的对应消息提取），另保留 `build/explosive-C-read-20261004.json` transcript 与状态回执。原报告未改写，下列内容是主审纠偏，不把报告强结论自动纳入产品。
- B 引用 Wiki oldid：Rubber_Kin 68623、Beadie 60320、Agonizer 66379；C：Minelet 68943、Mountain_Cube 71219、Det 70729。各组报告称 HTTP 成功；本会话未重复访问全部 Wiki。Beadie 死亡小爆炸、Agonizer 死亡爆炸、Mountain Cube 击杀冰霜／清房无害融化、Det 四向激光／死亡爆炸与 Minelet 躲帽／弹幕应分开验证。
- 两组“全库23个 ExplodeOnDeath”的证据均为旧运行，而且扫描只取首个 `OnDeathBehavior` 再强转。这本身就可能漏掉后续组件。因此不能由旧扫描缺席断言 Rubber Kin、Agonizer、Minelet 当前 prefab 没有任何爆炸或碎裂表现。`HealthHaver.deathEffect` 的旧扫描也不能外推全部当前敌人均为空。
- C 把 Mountain Cube PreDeath 过滤称为确证根因：源码过滤差异确证，但当前 prefab 的 `deathType`／`useDefaultExplosion`／`KillOnRoomClear.preventExplodeOnDeath` 和实际触发仍缺当前证据。清房融化应不爆炸，必须记录原生事件，而非无条件扩大 DeathType。B 的“4/23真实配置丢失”同样只是按旧采样推导，不是当前运行统计。
- C 把 Det 标作“Not defects”过强：它自己也确认旧探针 carrier 都是 Bombshee；共享 effect 和分支可用不等于 Det 本身已通过。旧原点残影原因也不能重新归于10Hz位置量化而忽略已经修过的 prefab SpawnVFX 问题。
- C 的 Minelet `MetBurst1` 实际脚本是若干 aimed/random volley，不能直接当作 Wiki 弹环的已证入口；HelmetController／DeflectBulletsBehavior 在当前 prefab 上的挂载仍待查。保持用户问题开放，不以“非死亡爆炸”排除整个表现问题。
- 原生 `ExplodeOnDeath.HandleChainExplosion()` 已由主代理完整读取：先按主机真实 TargetRigidbody／AimCenter、反向开关和墙体裁定生成目标点；预警帧率取实际 explosionTimes；随后按原生协程节奏逐点调用 Exploder 并回收对应预警。不能按最近玩家猜方向；只 hook `OnTrigger` 也不能单独捕获跨 yield 连锁各次真实调用。
- 拒绝 C 用“6单位内”作为最终位置保真标准、用“客户端HP始终不变”替代主机伤害权威，以及用强制 met-in/out 当作完整原生攻击验收。纯视觉回放不得造成第二次伤害，但正常主机伤害仍应到达客机。
- 下一阶段在当前资源取证、主机实际调用点和只读渲染观察之间建立关联；逐敌人／逐适用分支验收、重复迟到／移除／换层覆盖仍全部开放。


### A 组报告回收及初审

- 报告消息 `msg_4e005263448d`，交付 `delivery_0f2e29106574` 已处理并确认。`worker-show` 核实同一 Task/Dispatch 为 completed/succeeded 后，`worker-release` 返回 released、archive transcript captured。同批 B 组 `msg_3dfd224614bc` 当时只是 investigating 心跳；此历史状态已由上表 B/C 正式交付取代。
- A 报告称三页 Wiki 均读取成功。报告把 Pinhead 的跃进自爆、Nitra 的线性连锁、Bombshee 的普通死亡爆炸与仅剩自身时的爆炸弹分开；这些页面说法仍需与当前原生配置交叉验证。
- 历史资源线索来自 `build/four-player/20260916-220257-542/A/player.log`，不是当前实机：GrenadeGuy / `4d37ce3d666b4ddda8039929225b7ede`、DynamiteGuy / `c0260c286c8d4538a697c5bf24976ccf`、Bombshee / `19b420dec96d4e9ea4aebc3398c0ba7a`；报告称三者基础 effect 为 `VFX_Ring_Explosion_001`，DynamiteGuy 配置 5 次连锁、距离 10。Pinhead 名称映射在报告中只有中等置信度。
- 额外线索：DynaM80_Guy 的 10 次/15 距离连锁；IceCubeGuy 的 PreDeath；LeadMaiden/LeadMaiden_Fridge 的 DeathAnimTrigger；BulletManVest 的空 effect。ChainDuration、ChainIsReversed、ChainTargetSprite、LinearChainExplosionData.effect 尚无当前资源取证，不能由旧日志补猜。
- 当前源码复核：`src/EtgMultiplayerMod.cs:3138` 先取 `GetComponentInChildren<OnDeathBehavior>(true)` 再强转 `ExplodeOnDeath`，不是查找所有爆炸组件；如果先取到另一种死亡行为，可能漏报。是否影响具体九种敌人需检查其组件顺序。
- 当前源码复核：同一主机分支按 enabled、DeathType.Death、非空 effect 设置 FlagExplosion，而不是观测实际 OnTrigger；`src/EtgMultiplayerDeathFx.cs:119` 收到标志立即调用单次呈现，前面没有死亡 variant 判断。报告提出冻结/消解误爆风险，但不能把所有 StatusFrozen 一律判作不爆炸，必须以实际原生触发为准。
- 不直接采用报告中扩大到全部 PreDeath/DeathAnimTrigger 的建议：动画事件是否发生不能只由组件存在推断。不采用按最近玩家猜连锁方向的近似方案；应在主机实际触发点记录可验证的落点/时序，再做纯表现同步。
- 空 effect 不足以证明不该显示爆炸：还须走原生 useDefaultExplosion 资源解析。报告中的“BulletManVest 空 effect 因而两端必须无爆炸”验收建议证据不足，不作为验收判据。
- 后续实机必须逐种触发，不能只运行自动选择首个载体的 DeathProbe 就宣称全部覆盖。冻结、击杀、自爆、连锁墙边截断分别核对主机事实；客户端不执行伤害并不意味着玩家总 HP 不变，仍应正常接收主机权威伤害。

- 每种敌人：Wiki 可访问结果/实际读到的说法、GUID/原生对象名、配置证据、攻击/死亡触发、视觉资源和同步接线；分开写已证实、推测、缺证据。
- 既有 mapping 和历史 PASS 只作线索。普通死亡动画或看到一团爆炸不证明全部攻击/连锁时序已同步。
- 修复须保留主机伤害/击退/清弹等权威；客户端只重放经过审计的呈现。不能直接在客户端调用 `Exploder.Explode` 或恢复完整自爆行为。
- 实机逐种验证实际发生的事件：数量、位置、时序、形态、预警、生命周期；覆盖被击杀、自爆、爆炸弹、连锁分支及墙边截断中实际适用的用例。
- 网络重复/迟到、敌人先移除、换房/换层清理均需检查；接收方不能多一次伤害或残留视觉。
- 研究结果、离线测试和编译不能替代双端实机验收；所有新增爆炸问题仍开放。
