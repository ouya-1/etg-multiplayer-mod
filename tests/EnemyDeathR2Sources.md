# 敌怪死亡链第二轮源码与离线记录

基线 `81ca2ce3`，工作树 `C:/Users/admin/AppData/Local/Temp/etgm-animation-r2-death-20261120`，分支 `fix/animation-r2-death-20261120`。PowerShell 7.6.5、禁 profile；Git顶层与HEAD已核。CodeGraph仅以只读SQLite打开原仓库旧索引作导航，最终结论按当前源码与原仓库只读decompiled。未改Mod、World、版本或当前公共文档。

## #1303 爆炸与预警发送相位

`EnemyExplosionVisuals` 原接收端把 `Replay.Accept` 的墙钟包龄传给动画 `Play`。在0.01倍速、首包丢失而300ms重发首次到达时，原生仅经过0.003游戏秒，客机却从0.3秒起播。仅改客机续播时钟不能修复丢首包、倍率切换和恢复。

当前方案：主机入队记录 `BraveTime.ScaledTimeSinceStartup`；每次重发把此后累计游戏秒写入 `Frame.PhaseSeconds`。首发为零，`End`没有动画相位。0xB5尾部offset96增加4B float，包长96→100B。客机播放与预警剩余寿命使用此字段；原 `CreatedMs/SentMs`、重发期限、800ms旧包判据、序号去重、End墓碑和音效包龄不改。相位来自发送端快照，不用客户端当前倍率乘历史墙钟，也不把估算在途墙钟加回游戏相位。网络在途延迟仍是观测滞后，未声称跨端same tick或像素精确。

原生具名依据：`ExplodeOnDeath.HandleChainExplosion:80` 为每个预警以帧数/爆炸时刻指定fps，`:90` 用 `BraveTime.DeltaTime` 推进；`tk2dSpriteAnimator.GetDeltaTime:1096` 默认返回同一游戏delta，`Play:609` 按秒相位乘fps。`BraveTime.UpdateScaledTimeSinceStartup:32` 每帧只累加一次该delta。只读UnityPy 1.25.4实际资源：DynamiteGuy、DynaM80_Guy的 `ChainTargetSprite=RocketCrosshair`，`AlwaysIgnoreTimeScale=0`、`AnimateDuringBossIntros=0`。来源为 `enemies_base_001/shared_auto_001/shared_auto_002/shared_base_001`。

主控接线：现有 `Mod:7582` 的 `EnemyExplosionWire.Valid(data, ProtocolRevision)` 自动使用100B，无需新路由；已有Tick、Clear、0xB5世界/transport路由均保留。必须提升当前compat326，wire byte保持255；本分支未修改版本。旧96B及错误revision均拒收。

命令为 `tests/test_enemy_death_lifecycle.ps1 -Suite Explosion -OutputDirectory <全新TEMP直接子目录>`；可加 `-SourceDirectory <基线src>` 使用同一夹具。

| 运行 | 实际结果 | TEMP目录 |
|---|---|---|
| 初版相位红绿 | 新增24项中16败→0；已有144+29项继续通过 | `etgm-r2-death-phase-red-20261120-r1` / `etgm-r2-death-phase-green-20261120-r1` |
| 加wire边界后的同一夹具旧源 | 144项通过；新增组54项17败。旧96B在尺寸断言失败后不执行不存在的offset96字段检查 | `etgm-r2-death-phase-red-20261120-r2` |
| 最终候选 | 144+69=213项，0失败 | `etgm-r2-death-phase-green-20261120-r2` |

覆盖丢首包、暂停、0.01倍、正常→减速与减速→正常、非零客机游戏时钟原点、清表后恢复、重复不重播、游戏余寿命、仍以墙钟拒旧及音效包龄；wire覆盖有限非负相位、NaN/Infinity/负值、截短与旧尺寸、revision、TickCount回绕、End先到。

## #1304 机甲身体

仅改 `BossDeath.ReplayMechDeathShowRoutine`。原方法用 `Time.unscaledTime + clipLength` 退休正在按游戏时间播放的身体；现保既有clipLength与6秒上限，以 `BraveTime.DeltaTime` 累加。原生 `MetalGearRatDeathController.OnBossDeath:36` 播死亡剪辑，动画器使用游戏delta；其 `OnDeathCR` 等待/导演不是本次新增重放范围，30次爆炸仍走独立0xB5。

`tests/test_enemy_death_lifecycle.ps1 -Suite Death -MechClock -OutputDirectory <fresh>`，6项旧3败→0：10墙秒的0.01倍、暂停、恢复剩余寿命、最后只退休一次。输出 `etgm-r2-death-mech-red-20261120-r1` / `etgm-r2-death-mech-green-20261120-r1`。实际产品协程抽取编译；RetireBossBody为边界计数桩，不表示原生身体销毁验收。

## #1305 枪蛇死亡流

`BashelliskDeathCapture` 与 `BashelliskDeathTransport` 原先用8墙秒绝对生命周期。原生 `BashelliskDeathController.OnDeathCR:62` 从0.3游戏秒逐段递减等待，在0.01倍速下第一段等待就需约30墙秒。现有8秒期限改用 `BraveTime.ScaledTimeSinceStartup`；主机50ms网络采样不改，终点、关房/清场、去重与资源Dispose保持原逻辑。

命令 `tests/test_bashellisk_death_clock.ps1 -Suite Capture|Receive -OutputDirectory <fresh>`，可加 `-SourceDirectory <基线src>`。主机7项4败→0，客机7项4败→0。红目录 `etgm-r2-death-snake-capture-red-20261120-r1`、`etgm-r2-death-snake-receive-red-20261120-r1`；绿目录同前缀 `green-20261120-r1`，补现有夹具游戏时钟接口后再次在 `green-20261120-r2` 通过。

完整Capture/Transport编译执行，边界桩仅替代Unity/原生资源/采样器等。主机测试实际Begin/Current/Tick/Clear；客机测试实际接收、完整wire组包、创建、Tick、End、晚包拒绝与到期。既有一倍速测试的BraveTime适配保持其原输入关系，新组用独立游戏时钟；旧验收不改写。

## #1306 死亡碎片归属

仅改 `EnemyDeathDrop.NoteDeathDropDeathId/DeathDropIdForInstance` 的登记、满表清理和读取时钟，保30秒期限及容量、wire零id与未知-1语义。`EndDebrisCapture:451` 在活体表退役后仅查此死亡归属；不依赖#1300修复的VFX表。原生 `HelicopterDeathController.HandleBigExplosionsCR` 在3.5游戏秒的爆炸等待后执行九次 `ExplosionDebrisLauncher.Launch`，0.01倍下远超30墙秒。`DraGunDeathController.SpawnBones:115` 也在多段游戏等待后执行，有自己的该表→VFX表回退链。

`tests/test_enemy_death_lifecycle.ps1 -Suite DropOwner -OutputDirectory <fresh>`，6项3败→0；目录 `etgm-r2-death-drop-red-20261120-r1` / `etgm-r2-death-drop-green-20261120-r1`。执行完整产品登记/查找方法，覆盖延迟抛落、暂停、游戏期限和新登记；未执行原生Launcher副作用。首次试跑抽取区间方向错误，输出目录尚未创建，不计产品红例；修正抽取后获得上述真实运行失败。

## 本轮复审边界

- `DeathFx`/`EnemyDeathProfiles`/`CorpsePresentation`/`Corpses` 的既有#1293/#1296/#1297改动保留；未重复宣称旧验收为本轮新增。本轮没有改死亡描述符、尸体策略/初始化或位置wire。
- `DeathStream` 的ACK、丢洞宽限和重发按网络墙钟；`EnemyShardFx`、DeathDrop的等待绑定TTL与显示寿命不是同一语义，没有批量替换所有unscaled字段。
- `DemonWallDeathReplay` 0.35秒是接包新鲜度，过期清frame但保留owner接收后续序号；`HelicopterDeath` 的20秒按最近帧更新时间，不是从死亡开始的绝对期限。未据字面墙钟新增理论修复。
- `BossPresentationLifetime` 的45墙秒最大寿命、3墙秒接包新鲜度与2墙秒End重发共用参数，消费者为BossChildren的普通/高级枪龙、BossDeathView及GullOutro。恶魔墙的独立0xBE链未使用该类。枪龙两种原生死亡协程首段设置全员输入锁和PreventPausing；`SuperhotItem.Update` 在非AllInput/OnlyMovement时解除自身倍率，因此仅用0.01倍假设不能证明该枪龙场景超过45墙秒。本轮按主控要求不扩修共享生命周期，不新增缺乏触发证据的Issue。`NativeCorpseCapture` 的45秒保留与CorpseClaim的8秒回退仍需对具名延迟尸体路径进一步复核，未纳入本轮四项已验证修复。
- Meduzi原生 `HandlePostDeathExplosionCR` 在死亡剪辑结束后保留可碰撞身体，`OnRigidbodyCollision` 才调用Shatter；当前专用重放主动碎裂的策略与暂停时钟存在旧边界。本轮没有只改一个钟并声称原生终局闭环。
- Convict/Guide/Gunon既有回放涉及原生主动设时间倍率/暂停锁与导演协程，不能将所有Realtime等待机械改游戏等待；本轮不改这些专用导演和原副作用边界。

## 编译、独核与清理

从原仓调用 `tools/build_review_candidate.ps1 -SourceDirectory <本工作树/src> -OutputDirectory <fresh>`，最终 `etgm-r2-death-build-20261120-r2`：545源、0错100警告，63资源/18引用，未保留DLL；r1同样通过，r2包含后续碎片归属两行修改。

实现者只报告离线运行与静态核对，独立反驳由主控另派。Unity/tk2d播放、原生协程调度、粒子/音频副作用、真实网络及像素未执行；实机未验、未部署、未发行。未使用WINDOW，N/T不适用。

本轮每个runner均使用自己新建的TEMP输出，结束核绝对路径、所有者、重解析点及活跃消费者后删除生成源/EXE；构建入口清理自有compile目录与候选。保留各目录compile.log/test.log/result.json及当前源码供独核。未碰正式插件、游戏资源、存档配置、local或.codegraph，没有新增哈希身份检查。
