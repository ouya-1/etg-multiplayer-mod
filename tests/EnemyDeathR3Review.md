# 敌怪死亡链第三轮审计

基线 `eb77029b`；隔离工作树 `C:/Users/admin/AppData/Local/Temp/etgm-anim-review3-20261120/death`，分支 `fix/anim-review3-death-20261120`。PowerShell 7.6.5、禁 profile，pwd/Git root/branch/status/HEAD 已核；游戏父 AGENTS 缺失。已 fetch，origin/main 仍为基线。CodeGraph 主仓数据库仅以 SQLite `mode=ro` 导航；源码和主仓 decompiled、资源只读复核。不编辑 Mod 或当前摘要，不运行游戏、不推送或建 PR。

## #1317：原生尸体归属在慢速死亡结束前过期

证据：`NativeCorpseCapture.MakeNativeCorpseOwner/NativeCorpseOwnerCurrent` 用 `Time.unscaledTime` 保留45秒；`Mod.AssembleHostDeath` 在敌人进入死亡状态时登记，随后活体表移除。原生 `HealthHaver.Die:935` 选择 directional death，`:953` 等动画完成，`DeathAnimationComplete:1305` 调用 OnDeath，`AIActor.OnActorDeath:2951` 再 `ForceDeath` 造尸体。

只读实际 `enemies_base_001/shared_auto_001/shared_auto_002/shared_base_001`（UnityPy 1.25.4）：GunNut GUID `ec8ea75b557d4e7b8ceeaacdf6f8238c` 有 CorpseObject，AIAnimator death 绑定 `die_left/die_right`，均7帧10fps、Once；`AlwaysIgnoreTimeScale=0`、`AnimateDuringBossIntros=0`。`SuperhotItem.Update` 玩家静止时合法设0.01倍率，非Boss没有击杀镜头输入锁解除倍率。死亡约0.7游戏秒/70墙秒，45墙秒时只有0.45游戏秒，精确身份已被 `TickCorpseSync -> PruneNativeCorpseOwners` 清掉。8墙秒近邻 claim 也早已过期，原生 ForceDeath 随后无法把尸体绑回原 entity；尸体位置、移除及交互不再沿现有通道发送。

建议验收：

- 原生归属登记、查询、清理统一既有游戏时钟，保45秒、现有容量/清场/实体匹配语义。
- 完整产品 NativeCorpseCapture 与真实 NoteCorpseClaim/TryFindEnemyActor 方法离线执行，GunNut 具名延迟、暂停、恢复、正常游戏期限及清场红绿通过；不把边界桩当原生游戏运行。
- 独立反驳、完整编译、提交安全检查及修复 PR 由主控收口。

主控已建 #1317/#1318/#1319，三票正文及全部评论已只读回读，范围与验收一致；按主控要求分别明确路径提交，不调用写 API，不push，票面交付与PR由主控收口。

## 继续复核

`CorpseClaim` 8秒仅为没有精确 owner 的近邻回退。正常 ForceDeath 在精确 owner 存活时直接绑定并消费 claim；尚未证实独立于45秒缺陷的正常具名延迟回退，暂不修改。

## #1318：五条Boss死亡路径遗漏现有清场归属

`BossDeath.ReplayBossDeathShow` 的鼠王分支、通用原生控制器分支以及 `ReplayMeduziDeathShow` 直接在插件启动协程，身体已经从活体表退休，却没有登记 `activeEnemyDeaths`。`ClearDeathFx` 只遍历该表停协程、毁身体，`RetiringVisualLedger.ReclaimAll` 只是台账。因此死亡中暂停后断开会话（不卸载场景）会留下鼠王、Meduzi和通用Boss身体/插件协程；恢复后仍可写位置、碎裂或继续本地死亡演出。#1304只登记了机甲分支，不能覆盖这三条路径。

继续追踪发现 `GuideDeathReplay/ConvictDeathReplay` 的死亡身体阶段同样直接启动协程；既有 `ClearGuideReplays/ClearConvictReplays` 只管后续 ending lease，死亡剪辑尚未交接时没有 lease 可取消。清场后旧协程可再白闪、进入结局。补测对前三条已修候选为58项14败，明确是两条新分支的真实失败。

已复用现有 `EnemyDeathPlayback/activeEnemyDeaths` 登记五条路径，并在正常 `RetireBossBody` 消费相应记录；机甲原有 Remove 移到这个共用出口。不增加另一套表、超时或防御。具名入口为 ResourcefulRatDeathController、MeduziDeathController、BulletKingDeathController、BossFinalGuideDeathController、BossFinalConvictDeathController。建议验收：实际入口片段、真实死亡协程/退休/清场方法的暂停清场红绿；正常结束、同 token 新身体不受旧清场影响；清场后不再启动白闪/结局；保既有机甲和普通死亡回归。Meduzi原先主动碎裂策略不在本补丁中改为主机终点流，仍属未验边界。

随同删除 BossDeath 中仅声明、全仓无消费者的 `BossDeathCoroutine/ControllerExplosions` 反射缓存及无用 HarmonyLib import，未改原生控制器分派。

## #1319：死亡身体和尸体的小步位移被永久吞掉

`Corpses.SendDyingBodyPositions` 与10Hz尸体采样都在判断 `moved` 之后、`continue` 之前更新 lastSample，因此阈值实际比较上一观察帧而非上一发出位置。每步小于0.02时，无论累计移动多远都不再发包。正常具名路径为 #412 的 Spectre 死亡击退（无 CorpseObject，继续沿0x87发身体位置）：`KnockbackDoer.Update` 用游戏delta推进且把敌人速度限为30，Superhot0.01倍/60Hz每步最多0.005，小于0.02。#1300的8游戏秒身体归属修复保证表仍存活，但不能修复这里的采样判据。

已仅在记录实际装入包后更新既有位置缓存，保0.02阈值、0.1量化、发送频率和包布局。验收为完整 Corpses 的发送→真实接收，在连续小步、静止、反向和重置输入下复现旧不发/修后累计发包；尸体原生运动回写回归保持。输入物理位置为边界数据，不冒充游戏物理观测。跨包暂缓的记录不提前消费缓存，延续原单次尸体包预算。

## 真实运行

所有目录均为本轮新建 TEMP 直接子目录，以下省略 `%TEMP%/`。旧源来自 `git show eb77029b:src/...` 或尚未修改的对应产品文件，不用伪造算法替身作红例。编译器为 Framework64/v4.0.30319/csc.exe。

| 范围 | 命令入口 | 红→绿与结果目录 |
| --- | --- | --- |
| NativeCorpse45 | `test_native_corpse_capture.ps1 -OutputDirectory <fresh>`，红加 `-Revision eb77029b -SkipMutations` | 同125项9败→0；候选24旧负控均检出，4项静态接线检查通过。`etgm-r3-death-corpse-red-20261120-r1` / `...-green-20261120-r1` |
| 五条Boss清场 | `test_enemy_death_lifecycle.ps1 -BossRetirement -OutputDirectory <fresh>`，红加 `-Revision eb77029b` | 最终同58项34败→0。`etgm-r3-death-retirement-red-20261120-r3` / `...-green-20261120-r3`；前三分支31项20败→0及中间58项14败均保留 |
| 连续小步位置 | `test_corpse_motion.ps1 -OutputDirectory <fresh> -NativeSourcePath <主仓/decompiled/DebrisObject.cs>` | 完整Corpses及原生Debris运动片段81项6败→0。`etgm-r3-death-motion-red-20261120-r2` / `...-green-20261120-r1`；初版返回原点仅4败，保旧结果，最终改反向更远验证负坐标 |
| 机甲/普通死亡 | `test_enemy_death_lifecycle.ps1 -MechClock` / `-CorpseTimeline` | 12/0、161/0（含旧99/137）；最终目录 `etgm-r3-death-mech-regression-20261120-r2` / `etgm-r3-death-timeline-regression-20261120-r2` |
| 原死亡时钟入口 | `test_enemy_death_animation_timing.ps1` | 99/0；退休出口改为抽取真实 RetireBossBody，不再只计数桩 |
| 编译 | 主仓 `tools/build_review_candidate.ps1 -SourceDirectory <本树/src> -OutputDirectory <fresh>` | 最终 `etgm-r3-death-build-20261120-r2`：545源、0错100警告、候选DLL未保留 |

`test_native_corpse_capture.ps1` 原哈希清单已移除，使用明确新TEMP、Git revision/源码路径和结果日志；未加新的身份回执。`test_guide_death_replay.ps1` 56、`test_convict_death_replay.ps1` 41为既有**源码形状检查**，本轮通过，只作静态接线补证。

离线边界：Unity对象、调度、物理和网络出口为CLR桩。NativeCorpse完整产品hook方法按原顺序执行，原生 ForceDeath/生成注册由边界桩提供；GunNut资源与时钟触发为只读核实。Boss组执行完整专用入口/死亡协程与真实Retire/Clear；通用组抽取实际watchdog启动块，不执行反射调用的原生Boss协程；Guide/Convict的后续 ending 出口只计真实调用，不执行导演副作用。运动组实际组包并调用完整HandleCorpseState，原生Debris速度/重力/坐标片段真实执行，地形/原生碰撞不在夹具内。

## 覆盖、排除和未修线索

- 已按入口→所有权→死亡描述符→尸体/碎片/VFX→接收播放→退场/清场复核 BossDeath、NativeCorpseCapture、Corpses、CorpsePresentation、EnemyDeathProfiles、DeathFx、EnemyShardFx、EnemyDeathDrop、EnemyExplosionVisuals/Wire、BossDeathView/Wire、GullOutro/Wire 及相关Mod/World只读调用。Gunon/Helicopter核独立lease清场；Guide/Convict核死亡→ending交接。
- BashelliskDeath的Capture/Transport/Visual/Sampler/Resources及材质调用链按寿命、终点、复借、采样/接收和Dispose复核；未重做材质逐像素或全资源穷举，未据每帧分配/列表搜索直接声称真实帧时瓶颈。DemonWall/DeathStream只复核上轮已区分的网络期限，不重新改墙钟。
- #1300/#1303–#1306/#1308已合时钟/相位不重复改动。8秒CorpseClaim回退无独立正常具名延迟触发，明确排除。已有护栏、wire身份字段和旧失败不删除或改写。
- Meduzi在原生死亡clip结束后保留可被弹丸击碎的身体，客机仍主动Shatter；仅修清场不能宣称该终点一致。其旧墙钟/碰撞策略需要独立权威终点设计，未用单改时钟掩盖。
- 新读资源确认 `BulletShotgunMan_West/SawedOff` 的 `spawnBulletScript=1/chance=1/overrideDeathAnimBulletScript=burst`；普通/Pirate=0.3、Blue/Executioner=0.5。`HealthHaver.Die:899` 在随机成功时选该override；产品 `EnemyDeathProfiles.Resolve` 只读普通override/directional death，描述符未承载实际成功分支。此线索需要在Mod死亡装配链带出原生已选结果，不能在客机重抽随机。本域禁止编辑Mod，当前只交主控，不把它登记为已修或已通过；尚未完成独立方法红绿。
- 已读两轮审计、当前39张开放票/3里程碑列表，相关#1296/#1297/#1300/#1303–#1306/#1308/#412正文与评论；#80/#110/#111 API完整获取，但单次显示截断处不冒充全文人工读完。旧历史实机证据保留。

没有编辑 `EtgMultiplayerMod.cs`，三项候选不需要新增接线或协议变更。独立反驳和PR仍待主控，不push。未用 WINDOW，N/T 不适用；未游戏、未部署、未发行，不声明像素、原生调度、Steam或四端全流程通过。

## #1316之外的死亡时钟消费者复核

主控已将D2两处混钟分派Tesla，本树未改 `EnemyChildAnimator`。全src按字段与类型交叉查找结果：

- `EnemyVfxDyingBody.until` 除D2外，仅 `EnemyVfx` 的登记/双向查询/清理读取；均为 `BraveTime.ScaledTimeSinceStartup`。最早到期淘汰只比较同域until；`PruneReplicaVfxPools/Corpses.SendDyingBodyPositions` 不另拿墙钟比until。`EnemyDeathDrop/Corpses` 经 `EnemyVfxDyingBodyFor/EnemyVfxDyingIdFor` 查询，未绕回墙钟。
- `deathDropDeathIdAt` 登记、满表清理、查找统一游戏时间；pending绑定等待是另一张表，登记/消费统一墙钟。`NativeCorpseOwner.expires` 只在自身模块登记/检查，当前两行补丁覆盖全部读写，Corpses只查owner是否存在。
- `BashelliskDeathCapture/Stream.expiresAt` 所有登记、查询、日志余寿命和超时均为游戏秒；`sendAt` 保独立墙钟节拍。`BossPresentationLifetime` 的BossChildren/World/DeathView/Gull所有调用都传两种时钟且参数顺序一致。
- 爆炸`createdGameTime/PhaseSeconds/view.expires` 使用游戏秒，发送重试`next/expires`和包龄使用独立墙钟。Gull无首帧等待、DeathStream缺口/重发、DemonWall0.35秒新鲜度、Helicopter最近帧20秒是网络等待，没有拿游戏期限作墙钟比较。

除已由Tesla处理的D2两处，未找到同类跨模块混钟新候选。上述是静态消费者审计，不冒充运行通过。

## 安全检查与清理

13个修改/新增路径按现役 `gitea_sync.path_problem/content_problem` 检查通过，`git diff --check` 通过。三票分别明确路径提交：#1317 `de2f1b3f`（3文件），#1318 `c28c43b4`（7文件），#1319 `986044b2`（2文件）；各提交均执行 `tools/gitea_sync.py check --revision HEAD` 通过，没有push。报告另提交三票共同引用，不能以本地提交称PR已合入。

生命周期runner已清理其自有生成源/EXE，完整编译入口也清理候选与scratch。NativeCorpse红/绿和CorpseMotion两次红/一次绿的生成源/EXE仍留在上述五个TEMP目录：本轮清理命令被自动审批返回 `blocked by policy`，整条未执行，记 **BLOCKED**，未换方式或绕过。保留轻日志/结果供独核，当前候选源码供主控收口。未触碰local、正式插件、游戏资源、存档配置或.codegraph。
