# Issue #81 预注册：水滴王 Blobulord（Oubliette 隐藏路线）

L81 | 表现代码已写 + G1' 编译门通过（路线待 #86） | aa23df19 | 需要:编译 | epoch_ack:9 | 阻塞:无（原生窗冻结；路线按 NEEDS_NATIVE(route:hidden-oubliette, pending-route-infra) 记账）

- 基线：3f7bde53ec5ba7ae7366558e4c9c9425357d2a04（epoch 9；rebase 自 a984976；含 #82/#93/#85/#78/#83 的 src 改动）。本 lane 提交 1 个：refs #81。
- 票据：Gitea #81。获批前唯一写入路径是本文件；表现代码已按 sisyphus 批准的替代写域落到新文件。
- 免责声明：基线含未验收 #84 WIP（#84 票仍 open），若 #84 日后被判失败，依赖它的证据可能作废。本票只读 #84 已进入 main 的代码，不修改其文件。
- 真值来源：游戏资源（UnityPy 1.25.4 只读解包）+ multiplayer_mod/decompiled/ 反编译源码 + 当前 src/。票面/旧会话结论不作为证据。

## 0. 资源定位与票面修正

资源身份（EtG_Data/StreamingAssets/Assets/enemies_base_001，只读）：

- Boss prefab Blobulord pid 2712599625945652889，AIActor.EnemyGuid = 1b5810fafbec445d89921a4efb4e42b7。
- 根组件：AIActor、GenericIntroDoer、BlobulordIntroDoer、BlobulordDeathController、两个 GoopDoer、tk2dSprite、tk2dSpriteAnimator、AIAnimator。
- 子物体只有 shoot point、splash vfx；没有 ParticleSystem，也没有 PlayParticleSystemDuringBossIntro。
- AIAnimator.OtherVFX 只有一项 splash（锚点 Blobulord/splash vfx pid 3132877804606899247，VFX VFX_Blobulord_Splash pid 6651271982083448005）；它只由 vanish 剪辑第 0 帧的 eventVfx=splash 触发，不由入场触发。
- 入场剪辑 Boss_Blobulord_Animation pid 5116380241656872629：intro 52 帧 @12fps，第 0 帧 eventAudio=Play_ENM_blobulord_intro_01、eventLerpEmissiveTime=0.5、eventLerpEmissivePower=30，没有 eventVfx。
- 死亡剪辑 die 1 帧 @1fps（Play_ENM_blobulord_death_01）；die_big_vfx 9 帧 @12fps（第 3 帧 Play_BOSS_blobulord_burst_01）。
- BlobulordDeathController 序列化实值（覆盖源码默认值）：explosionVfx=[VFX_Blobulord_Die_Small pid 7381238230926311611]、explosionMidDelay=0.12、explosionCount=25、finalScale=0.2、bigExplosionVfx=VFX_Blobulord_Die_Big pid 6910451900865193597、crawlerSpawnDelay=0.3、crawlerGuid=d1c9781fdac54d9e8498ed89210a0238（BlobulordCrawler pid -1565346181203086618）。
- 房间：shared_auto_001 的 PrototypeDungeonRoom 名 BlobulordRoom01；GenericRoomTable 名 BossTable_01a_Blobulord。Oubliette 由 SecretFloorInteractableController.targetLevelName=tt_sewer、TargetTileset=SEWERGEON 进入（decompiled/SecretFloorInteractableController.cs:10-20,189-203,300-306）。

票面修正（有据）：票面写的“入场粒子”在资源层不存在。BlobulordIntroDoer.particleTransform 声明后从未赋值/使用（decompiled/BlobulordIntroDoer.cs:8）；Boss prefab 无 ParticleSystem、无 PlayParticleSystemDuringBossIntro；intro 剪辑无 eventVfx。真正的入场表现是：阴影 alpha 0→1（:18-26,33-42,59-79）、intro 剪辑的 emissive 闪烁（0.5s，power 30）、入场音效 Play_ENM_blobulord_intro_01。splash VFX 只属于战斗 vanish，不属于入场。本票按真实存在的原生表现验收，不按票面虚构粒子。

## ① 允许写入的路径

1. 本文件：docs/current/issue81-prereg.md。
2. 本票只写一个新文件：src/EtgMultiplayerBlobulordPresentation.cs（sisyphus 批准的自装替代写域）。
3. 明确不写（令牌冲突）：src/EtgMultiplayerBosses.cs 归 #80（GullIntro，净增 ≤12 行）；src/EtgMultiplayerBossDeath.cs 队列在 #77（#93 之后写）。若确认非改共享文件不可，先报最小改法+行号排队，不先写。
4. tests/：本阶段不写。夹具/驱动/runner 的改动属于 #86 的 route 基础设施与夹具标准 owner；新增/修改任何 tests/ 文件前，我会先向你报“新增/修改文件清单 + 判据是否变化”，并等 minos 签字。不得自行改 tests/run_real_play_probe.ps1、tests/fixtures/boss-presentation-template/* 的硬界。
5. 禁止：git add -A；只按明确票据路径 git add；不碰 main 树 WIP；不推送/不合并/不启动游戏；不新建协议消息/opcode。

## ② write_files（本阶段/获批后）

| 顺序 | 文件 | 改动意图 | 判据是否变化 |
| --- | --- | --- | --- |
| 1 | docs/current/issue81-prereg.md | 本预注册 | 否（只写判据） |
| 2 | src/EtgMultiplayerBlobulordPresentation.cs | 新增自装 Harmony 钩子：①客户端阴影 alpha 按原生 0.33s 保持 + 0.66s 淡入 + 收尾置 1；②在客户端把 BlobulordDeathController 的 null-ParentRoom crawler spawn 改为返回 null，让原生 coroutine 继续走到 ~3.3s 的 Object.Destroy（不本地刷 crawler） | 否；不新增 wire、不改共享文件、不改协议；死亡释放时刻对齐原生 ~3.3s |

不新增消息/opcode/字段、不改 tests/、不碰共享文件。新文件用 [RuntimeInitializeOnLoadMethod(AfterSceneLoad)] + Harmony id=etgm.blobulord.presentation + 幂等闩锁 + Uninstall/UnpatchSelf + 装失败 LogWarning 后停手；装失败时行为与本文件不存在完全一致。

## ③ watch_files（只读，不改）

- src/EtgMultiplayerBosses.cs：:199（flags bit0=intro running、bit1=血条）、:214-217（camera/zoom）、:238-245（shadow sprite id/位置/高度/bit64）、:490（sprite color）、:507（scale）、:508（DrawBossIntroActors）、:523-527（running/portrait）、:545-564（客户端入场生命周期）、:570-591（阴影逐帧/Meduzi 入口）、:871-893（Meduzi 先例）、:895-977（Begin/EndClientBossIntro）。
- src/EtgMultiplayerMod.cs：:2252-2345（EnemyEnableHook/host 注册/定义广播）、:2350-2385（HandleEnemySpawn）、:2484-2499（复制体组件白名单）、:3314（HasManualDeathShow 标记）、:3805（DeathFlagsBoss→ReplayBossDeathShow）、:4057-4142（ApplyEnemyBodyFrame：客户端 animator 被启用并跟随主机 clip/frame）。
- src/EtgMultiplayerBossDeath.cs：:21（DeathFlagsBoss=0x01）、:32-49（白名单含 BlobulordDeathController）、:58（6s）、:60-150（反射入口）、:152-215（Meduzi 特例）、:217-231（watchdog）、:233-238（RetireBossBody）。
- src/EtgMultiplayerBossChildren.cs：:59-77（HasMirroredBossChildren/HasStreamedBossDeath；当前白名单不含 Blobulord）。
- src/EtgMultiplayerWorld.cs：:904（死亡包 DeathFlagsBoss 写入）。
- 反编译：decompiled/BlobulordIntroDoer.cs、BlobulordDeathController.cs、AIActor.cs、HealthHaver.cs、tk2dSpriteAnimator.cs、AIAnimator.cs、SecretFloorInteractableController.cs。
- 测试只读：tests/RealPlayFullRun.cs:536-690、tests/RealPlayBossRoomEntry.cs:82-89,249-272、tests/RealPlayBossPresentationFixture.cs:1415-1417、tests/run_real_play_probe.ps1:14-22,640-642,1142-1152、tests/fixtures/boss-presentation-template/*、tests/fixtures/boss-presentation-gorgun-room/*。

## ④ 验收矩阵（N1–N5 × 六列）

记号：P = 有当前代码/资源证据且本票不新增实现；U = 现有证据不足，必须由原生夹具观测（不得用产品日志自证）；NA(evidence) = 原生不存在该表现，附证据；F = 本票修复点。每格给证据 + 夹具断言。夹具断言最终写入 #86 的 route 驱动与 receipt（不由本 lane 自造标准）。

| 节点 | 身体动画 | 附属物 | 粒子/拖尾/材质 | 灯光/屏幕 | 镜头/UI | 音频/音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| N1 入场 | P：主机 intro 52f@12fps；客户端 ApplyEnemyBodyFrame 启用 animator 并按 host clip/frame 播放（Mod:4101-4142）。夹具：双端 clip=intro、帧相位差 ≤1 个广播周期。 | F：阴影 alpha 原生 0→1（IntroDoer:18-26,33-42,59-79）；客户端只同步 id/位置/高度，不同步 alpha（Bosses:238-245,576-590）。修复后夹具读双端 ShadowObject sprite alpha：入场起点=0、+0.33s 仍=0、+0.99s=1（容差 1 帧/0.1）。 | NA(evidence)：无 ParticleSystem、无 PlayParticleSystemDuringBossIntro、intro 无 eventVfx（资源事实；IntroDoer:8 字段未用）。可观测的是 intro 第 0 帧 emissive（0.5s/power 30），由 animator 帧事件驱动；夹具只记 emissive 是否发生，不虚构粒子。 | P：入场镜头推近/机位由 BossFrame.camera/zoomTarget/zoomCurrent 驱动（Bosses:214-217,548-553）；夹具双端相机位置/缩放差 ≤阈值。 | P：Boss 血条/portrait 由 flags bit1 + phase 驱动（Bosses:199,523-527,554-562）；夹具 fourLines.introCardBar=true。 | P：intro 第 0 帧 eventAudio=Play_ENM_blobulord_intro_01；客户端 animator 帧事件本地发 + channel A 捕获/回放（Capture:134-140、Playback:72-78）。U：是否双响；夹具记录双端 Ak 事件计数（期望每端 1 次，若 2 次则转缺陷，不以“能听到”判 PASS）。 |
| N2 战斗 | P（一般 boss 姿态）：BossFrame/pose 通道；本票无战斗行（票面矩阵无 N2），不新增断言。 | P：splash 只由 vanish 触发（AIAnimator.OtherVFX + 动画帧事件）；不属于入场。若 #86 驱动记录战斗段，只作背景，不计本票。 | NA(本票票面无战斗行)；splash 属战斗，不是入场粒子。 | P：房间灯光由既有 RoomLightingWire；本票不改。 | P：普通战斗镜头/血条由既有通道；本票不改。 | P：既有 boss/敌人音频通道；本票不改。 |
| N3 相位转换 | P：phase 来自 GenericIntroDoer/Gull 反射（Bosses:201-202）；客户端按 flags/phase 结束 portrait（:554-562）。夹具记录 phase 序列与双端一致。 | P：阴影/本体继续由 N1 通道跟随；无额外附属物。 | NA(evidence)：无相位专属粒子。 | P：镜头缩放随 frame.zoom*；夹具双端一致。 | P：portrait 结束/血条显示由 phase/flags；夹具 introCardBar/血条状态一致。 | U：相位转换处是否有专属音频事件（资源中只有 intro/death 等剪辑事件）；夹具记录事件序列，不预设。 |
| N4 死亡 | P：die 1f@1fps；ReplayBossDeathShow 触发 BlobulordDeathController.OnBossDeath（BossDeath:60-135）。U：aiAnimator.PlayUntilFinished("death") 在复制体禁用组件上是否真正播帧/触发事件；夹具读 spriteId/Clip。 | P：缩小由原生 Blobulord Scaler（25×0.12s，1→0.2）；crawler 由主机 AIActor.Spawn → OnEnemyEnabled 广播（Mod:2252-2345），客户端 HandleEnemySpawn 建复制体（:2350-2385）。U：客户端是否恰好 1 只、guid=d1c9781f...、位置/运动独立；夹具按 id/guid/位置断言。 | P：explosionVfx 25 个小爆 + bigExplosionVfx 由原生控制器生成；F：本地 coroutine 在 AIActor.Spawn(crawler,...,ParentRoom) 处因 ParentRoom==null 抛 NRE（AIActor:855），不会执行 Destroy（DeathController:82-87）；watchdog 现为 6s（BossDeath:58,217-231）⇒ 客户端比主机多留约 2.7s 的 20% 尸体。改 watchdog 上限 3.5s（原生 25×0.12+0.3≈3.3s）。不给复制体补 ParentRoom：那会让本地再 spawn 一只 crawler，与主机复制体重复。夹具断言：主机 root 消失后 ≤0.5s 客户端 root 消失；crawler 仍存在。 | U：die_big_vfx 的 burst 事件与房间清场灯光；夹具记录灯光/闪光序列，不预设值。 | P：Boss 血条清空/portrait 结束；U：BossKillCam/结算 UI 是否在客户端出现（客户端不是击杀权威）；夹具记录 fourLines，禁止用结算 UI 判 PASS。 | U：die 第 0 帧 Play_ENM_blobulord_death_01、die_big_vfx 第 3 帧 Play_BOSS_blobulord_burst_01；由本地 animator 事件 + channel A 回放，双响风险同 N1；夹具记录事件计数。 |
| N5 退出 | F/P：主机 Destroy(base.gameObject) 后客户端 root 由 3.5s watchdog 释放；RetireBossBody 只销毁 boss root（BossDeath:233-238）。夹具：root 消失、无重复 boss body。 | U：crawler 在 boss root 消失后仍存在（它是独立 enemy id，通道 E）；是否被客户端房间清场误杀尚未证；夹具在退出后观察 3s，断言 crawler 仍 alive/位置变化，除非有主机 remove 包。 | P：大爆炸 VFX 播完即销毁；crawler 无粒子。 | U：房间清场/灯光切换；夹具记录，不预设。 | P：退出后镜头跟踪/UI 恢复由 EndClientBossIntro（Bosses:931-977）；夹具检查 GameManager.IsBossIntro=false。 | U：退出音乐/清场音效；夹具记录，不用“听到”判 PASS。 |

矩阵使用规则：所有 U 必须在原生 receipt 中有数值/序列证据；没有就写 UNCOVERED(route:hidden-oubliette)，不得补写 PASS。P 项若观测失败，按产品缺陷处理，不因“代码已有”豁免。

### 客机入场回放入口自证（Lead 判据，2026-10-25）

- **结论：B** —— 本 Boss 的客机入场**不走** GatlingGull 的 `introSprite/introPosition/introHeight` 通用路径；由专属 shadow 补丁 + 既有 boss body 帧回放组合实现。
- **入口归属证据（grep，不猜）**：`grep -n "frame.introSprite = sprite.spriteId" src/EtgMultiplayerBosses.cs` 唯一命中 :226，位于 `gull != null` 分支 :223-229；`grep -n "introSprite" src/EtgMultiplayerBlobulordPresentation.cs` 0 命中；`grep -n "gull\.gullAnimator" src/EtgMultiplayerBosses.cs` 命中 :223/:225/:760/:762（仅 Gull 分支与 Gull 采样回退）。`src/EtgMultiplayerBlobulordPresentation.cs` 只有 shadow replay（:112-124 的 hook、:145-216 的 alpha 重放）。
- **原生入场素材**：`decompiled/BlobulordIntroDoer.cs:33-48,59-79` 的入场只有 body animator 的 `preintro`/`intro` + shadow alpha 0→1，没有独立 intro actor；因此 Gull 的 intro-actor 分支不适用。
- **客机实现**：body 由 `src/EtgMultiplayerMod.cs:4065-4155` 的 `ApplyEnemyBodyFrame` 按 EnemyState 回放（含 clip/frame，启用副本 animator）；shadow 由 `src/EtgMultiplayerBlobulordPresentation.cs:145-216` 专属重放，`:112-124` 挂 Draw/End postfix。
- **Gull-only 边界**：`src/EtgMultiplayerBosses.cs:599` 的 `(frame.flags & 9) != 9` 会早退并只服务 Gull intro actor；本 Boss 不经过该分支。故本票**不记** `UNCOVERED(product-gap:client-boss-intro-gull-only)`；入场判据仍按 N1 矩阵，由原生 receipt 判 PASS/FAIL。

## ⑤ 原生豁免 / 路线

不申请豁免。本票必须原生；当前记为：

NEEDS_NATIVE(route:hidden-oubliette, pending-route-infra)

原因（为什么现在不能按 7 条合规夹具做）：

1. 夹具模板强制 TargetFloor 1–5（tests/fixtures/boss-presentation-template/new_fixture.ps1:6），probe 的 BossRoomTargetFloor 也是 1–5 且必须等于 fixture（tests/run_real_play_probe.ps1:17-18,640-642），并作为 -etgm-boss-room-entry-target-floor 传入（:1147-1148）。
2. 合规模式 native-elevator-direct-boss-room 由原生电梯直达目标层（tests/fixtures/boss-presentation-gorgun-room/fixture.json:13、run.ps1:15,26,34）。
3. Oubliette 是 Keep 一层隐藏路线：fireplace 秘密房 → SecretFloorInteractableController.IsResourcefulRatPit 的 tt_sewer 坑 → 原生 LoadCustomLevel("tt_sewer")（SecretFloorInteractableController.cs:10-20,189-203,300-306；tests/RealPlayFullRun.cs:536-561,581-646），不是电梯可达层。现有 runner 没有 kind=gate|level-load + targetTileset 的 route 能力，因此 7 条 a/b 不能同时满足；硬造电梯夹具会伪造路线，禁止。
4. 原生窗冻结中；本 lane 不排期、不启动游戏。等 #86 合入 runner 扩展后接入。

### 路线草案（交 #86 route 基础设施实现；本 lane 只写 PREREG，不改 runner）

目标：一层 Keep → fireplace 秘密房 → 原生 tt_sewer 坑 → level-load Oubliette → 真实 Boss 门 → 双端门口集结 → 进门 → 完整战斗 → 死亡 → 退出。

需要的 route 步与失败码（每步只允许一个明确失败码；失败即 INCOMPLETE(route-step:n:code)，不得继续下一步）：

| n | 步 | 成功判据 | 失败码 |
| --- | --- | --- | --- |
| 1 | keep-floor-loaded | 双端在同一 run/同一 Keep 层；GameManager.Instance.Dungeon.data 一致；玩家可控制 | INVALID(route-step:1:keep-not-loaded) / INVALID(route-step:1:peer-floor-mismatch) |
| 2 | fireplace-secret-open | fireplace 交互后 room.secretRoomManager.IsOpen，双端同房间 | INVALID(route-step:2:fireplace-missing) / INVALID(route-step:2:secret-room-not-open) |
| 3 | sewer-pit-ready | SecretFloorInteractableController active、targetLevelName=tt_sewer、IsResourcefulRatPit=true、GoesToRatFloor=false、WorldLocks 全开、PIT 单元格合法 | INVALID(route-step:3:sewer-pit-missing) / INVALID(route-step:3:sewer-lock-locked) / INVALID(route-step:3:sewer-pit-not-pit) |
| 4 | level-load-oubliette | A 踩坑触发 PlayerController.LevelToLoadOnPitfall=tt_sewer 且 GameManager.IsLoadingLevel；加载后 Dungeon.data tileset=SEWERGEON；B 同层到达 | INVALID(route-step:4:fall-not-observed) / INVALID(route-step:4:level-load-timeout) / INVALID(route-step:4:peer-not-arrived) / INVALID(route-step:4:tileset-mismatch) |
| 5 | boss-room-approach | 双端走到 BlobulordRoom01 的真实 Boss 门（RealPlayBossRoomEntry.Resolve，tests/RealPlayBossRoomEntry.cs:82-89）；门存在且可用 | INVALID(route-step:5:boss-door-not-found) / INVALID(route-step:5:room-name-mismatch) |
| 6 | door-gather-enter | 双端在门口集合（fourLines.gather=true），同一帧/同一门进入；roomEntry.room.bossGuid=1b5810fafbec445d89921a4efb4e42b7、roomName=BlobulordRoom01、normalRoomsCleared=0、pinUsed=false、forbidden=none | INVALID(route-step:6:gather-timeout) / INVALID(route-step:6:door-entry-desync) / INVALID(route-step:6:room-entry-mismatch) |
| 7 | full-fight | 原生枪/瞄准/移动/开火保留；Boss 进入战斗并至少推进一个相位（phase 序列可读）；双端血条/镜头一致 | INVALID(route-step:7:combat-not-started) / INVALID(route-step:7:phase-timeout) / INVALID(route-step:7:peer-desync) |
| 8 | boss-death | 主机死亡权威；N4 矩阵全部观测；receipt 记录死亡时刻/root 释放/crawler 身份 | INVALID(route-step:8:death-timeout) / INVALID(route-step:8:death-show-missing) |
| 9 | exit | N5 矩阵；boss root/crawler 末态有记录；退出后不再有 boss body | INVALID(route-step:9:exit-timeout) / INVALID(route-step:9:body-lingers) |

夹具草案（等 #86 + 夹具标准 owner 批准后才生成，当前不写）：

- 目录 tests/fixtures/boss-presentation-blobulord-room/（命名必须匹配 new_fixture.ps1:12 的 boss-presentation-<slug>-room）。
- fixture.json 草案：schema=1、testId=boss-presentation-blobulord-room、issue=81、bossType=Blobulord、bossGuid=1b5810fafbec445d89921a4efb4e42b7、expectedRoom={name:BlobulordRoom01,guid:null}、observationSeconds=150、mode=native-hidden-route-boss-room（草案名，待 #86 定义，不自行落地）、targetTileset=sewer、targetFloor=null（隐藏路线不走 1–5 层目标；模板需要扩展，属 #86）。
- 驱动：优先复用 tests/RealPlayBossRoomEntry.cs 的真实 Boss 门入口 + tests/RealPlayFullRun.cs 的 fireplace/sewer 段，抽成 kind=gate|level-load 步；不复制一套私有路径。
- observer 默认 INCOMPLETE；只有双端 receipt 都 PASS 才 NATIVE_OBSERVED_REVIEW_REQUIRED。
- 合规 7 条（a–g）逐条映射：a=命名目录 + 模板生成（等模板扩展）；b=mode 改为 hidden-route（等 #86）；c=真实路线（上表 1–9 步，不跳层、不直接刷 Boss）；d=共享 driver 保留原生枪/瞄准/移动/触发/伤害（复用 RealPlayBossRoomEntry）；e=observer 默认 INCOMPLETE；f=双端 roomEntry 字段精确匹配（tests/fixtures/boss-presentation-template/run.ps1:79-83）；g=receipt 同目录 + direct-first + layout preflight（tests/RealPlayBossPresentationFixture.cs:1415-1417）。
- 不排原生窗；等 #86 合入后申请。若 #86 不提供该 shape，回退为 NEEDS_NATIVE(route:hidden-oubliette, uncovered-by-runner)，不硬造。

## ⑥ 依赖自检

- 协议：ProtocolRevision=139（src/EtgMultiplayerProtocol.cs:563），不新增消息/opcode/字段；只复用既有 MsgBossState（0x1A）、敌人 spawn/pose（0x11 链）、BossDeathViewWire。若实现需要新字段，先停手报你，不自行 bump revision。
- 共享 runner/fixtures：本阶段不改 tests/run_real_play_probe.ps1、tests/RealPlayProbe.cs、tests/RealPlayProjectileInstanceArena.cs、tests/fixtures/boss-presentation-template/*；只读。
- #84 WIP：基线含未验收 #84（Meduzi 客户端 intro/visual）改动；本票依赖的通道仅 ApplyEnemyBodyFrame/BossFrame/BossDeath 通用部分，不依赖 Meduzi 特例；若 #84 被判失败，应复核本票“客户端 animator 被启用”的前提。引用处：Mod:4101-4142、Bosses:570-591,895-977、BossDeath:104-108。
- #82（已合入 89bf7d2）：新增 src/EtgMultiplayerBeholsterChildren.cs，同样使用 [RuntimeInitializeOnLoadMethod] + 独立 Harmony id + 幂等闩锁的自装模式；与本票新文件不共享写域、不共享 Harmony id（本票 id=etgm.blobulord.presentation），无冲突。
- #86：唯一外部依赖（route runner 扩展）。本票不修改 #86 文件；接口只按 kind=gate|level-load + targetTileset 形状对接。
- 产品构建：按 sisyphus 本轮要求，本 lane 只跑 G1' 合并前编译门（detached worktree 的 build_and_run.ps1 -BuildOnly），不启动游戏、不做原生验收。构建候选身份只按“构建时刻 + HEAD + rsp sha 三元组 + 本次 DLL sha256”记录；不声称同候选可复现（历史同 src 大小不同 DLL sha）。
- 禁读：不读 tests/BossIntroBlobulordInstance.cs、tests/test_bossintro_blobulord_native.ps1、tests/projectile-instances/bossintro-blobulord.json、docs/current/issue81-client-presentation-20261024.md 作为证据/候选。

## 实现（已落新文件，不改共享文件）

### A. 客户端入场阴影 alpha（src/EtgMultiplayerBlobulordPresentation.cs）

- [RuntimeInitializeOnLoadMethod(AfterSceneLoad)] 自装；Harmony id=etgm.blobulord.presentation；幂等闩锁；失败 LogWarning 并保持未安装（行为等于本文件不存在）。
- postfix DrawBossIntroActors：仅当 clientBossIntro 且 (frame.flags & 1)!=0 且 actor 有 BlobulordIntroDoer 且 ShadowObject 有 tk2dSprite 时执行。
- 首次：保存 shadow.color，alpha=0，记录 Time.unscaledTime；每帧 t<0.33→0，0.33≤t<0.99→(t-0.33)/0.66，t≥0.99→1，写回 RGB+alpha。
- 实际 3 个 hook：postfix DrawBossIntroActors（含 clientBossIntro 由 false→true 跳变时复位重放，不 patch BeginClientBossIntro）；postfix EndClientBossIntro（恢复 alpha=1 并清状态）；prefix AIActor.Spawn 6 参（见 §B）。
- 不改 BossFrame、不改 animator（身体已由 ApplyEnemyBodyFrame 驱动，Mod:4057-4142）。
- 风险：ShadowObject 为空/组件缺失 → 跳过；异常只记日志，不抛。

### B. 死亡 coroutine 改道（同一新文件，禁止改 BossDeath 常量）

- prefix AIActor.Spawn(AIActor, IntVector2, RoomHandler, bool, AwakenAnimationType, bool)：当 source==null 且 Instance.IsClient 且 prefabActor.EnemyGuid==d1c9781fdac54d9e8498ed89210a0238 时，__result=null 并 return false（跳过原方法）。
- 效果：BlobulordDeathController.OnDeathExplosionsCR 在 :82 的调用不再 NRE（原 NRE 在 AIActor.cs:855 解引用 source.area）；coroutine 继续到 :83-87，if(crawler) 为 false，然后 Object.Destroy(base.gameObject)，时刻≈25×0.12+0.3=3.3s，与主机原生一致。
- 不本地 spawn crawler；主机 crawler 仍走既有 OnEnemyEnabled/HandleEnemySpawn 复制体通道（Mod:2252-2345,2350-2385）。
- 修复前后对比（判据，不掩盖）：修复前本地 coroutine 在 :82 抛 NRE → :87 的 Destroy 永不执行 → 客户端 boss root 只能等 BossDeath.cs:58 的 6s watchdog，约多留 2.7s 的 20% 尸体；修复后 root 在 ~3.3s 由原生 coroutine 自己 Destroy。原生时序证据：DeathController:39-88 + 序列化 explosionCount=25/explosionMidDelay=0.12/crawlerSpawnDelay=0.3。
- 不设置 ParentRoom、不改 crawlerGuid、不伪造 crawler、不改共享文件。

### C. 不做的项

- 不新增入场粒子（原生不存在）。
- 不新增 wire 字段（阴影 alpha 由客户端按原生时序推导；若夹具证明网络时钟差 >0.2s 导致不可接受，再报你讨论是否新增，不自行改协议）。
- 不实现战斗 vanish splash 重放（票面矩阵无 N2；属既有战斗表现，另票）。

## 验收与提交

1. 离线检查：git diff --check；确认只新增 src/EtgMultiplayerBlobulordPresentation.cs 与 docs/current/issue81-prereg.md，未修改共享文件。
2. 提交：git add 明确路径（docs/current/issue81-prereg.md、src/EtgMultiplayerBlobulordPresentation.cs），提交信息 refs #81；git diff --cached --name-only 贴回执。
3. patchHash（merge-base 口径，epoch 9）：git diff --binary $(git merge-base main HEAD)..HEAD -- src tests 的 sha256；docs 不计；只含本 lane 提交 delta。当前读数：aa23df19349a4449824664ad02cce0edd766a85addfa0c10784aef129b4a74f6（11,263 B，2 文件）。
4. G1' 合并前编译门（epoch 6，detached gate 80cd606 读数；rebase 后重跑一次以覆盖最终 HEAD）：git worktree add --detach <游戏根>\etgm-81-gate <候选sha> → New-Item -ItemType Directory -Force <gate>\build → 在 gate 跑 build_and_run.ps1 -BuildOnly → 报 BUILD_EXIT/error CS/warning/DLL sha+bytes/src 文件数 → git worktree remove --force + prune。候选 sha 必须是本 lane 提交。
   - epoch 5 gate 读数（提交 80cd606）：BUILD_EXIT=0，error CS=0，warning CS=72（均既有，新文件 0），DLL=4,426,240 B sha256=86B4D971CB698E4588E199472480DEF99795B92DDC9481B4753259CFB6CB4DFB，src=348 文件。
   - epoch 6 gate 读数（提交 b613dc9）：BUILD_EXIT=0，error CS=0，warning CS=72（本文件 0），DLL=4,432,384 B sha256=845DBB116FE72FFBF9EF9D61B7399D00AC2F635D4DC00E937506CB35B7D62FF2，src=348 文件；gate 已删除+prune。
   - epoch 8 gate 读数（提交 c73ea80）：BUILD_EXIT=0，error CS=0，warning CS=72（本文件 0，OldKing 0），DLL=4,440,064 B sha256=FAADB9AD230B5A449B9E22608F1AF0BDF8AE2FBDCCE0D654DA2F6D104CD20D84，src=349 文件；gate 已删除+prune。说明：rebase 到 a984976 带入 #78 的 src/EtgMultiplayerOldKingPresentation.cs，故未复用 CDED 读数。
   - epoch 9 gate 读数（提交 59a4ca3）：BUILD_EXIT=0，error CS=0，warning CS=72（本文件 0，Glitch 0），DLL=4,442,112 B sha256=A3D650BCE543BD83A2581E5458DD10E208FFEEF9A945897FF527C76BB79B0D92，src=351 文件；gate 已删除+prune。说明：rebase 到 3f7bde5 带入 #83 的 3 个 src 改动，故再次重跑；本票 2 文件在 rebase 前后 diff 为 0。
5. 原生：等 #86 route 基础设施；按 ⑤ 的 9 步 + 矩阵执行；双端 receipt 同目录；observer 默认 INCOMPLETE；不排窗、不启动游戏。
6. 清理：删除本次临时 dump/脚本（C:\Users\17559\AppData\Local\Temp\etgm81_*）和构建输出；报告清理前后占用。
7. 状态行收尾：L81 | <阶段> | <patchHash8> | 需要:<编译/原生> | epoch_ack:9 | 阻塞:<一句或无>。

## 变更记录

- 2026-10-25：rebaseline 到 de8a41c（epoch 4）；按 sisyphus 裁定把路线从 UNCOVERED 改为 NEEDS_NATIVE(route:hidden-oubliette, pending-route-infra)；补票面“入场粒子”资源否定证据；补 N1–N5 矩阵、9 步 route 与失败码、依赖自检。
- 2026-10-25（epoch 5）：main 前进到 89bf7d2（含 #82），worktree ff-only；按 sisyphus 令牌裁定改为只写新文件 src/EtgMultiplayerBlobulordPresentation.cs（自装钩子），不写 Bosses/BossDeath；patchHash 改 merge-base 口径；增加 G1' 编译门。
- 2026-10-25（epoch 6）：main 到 0522972（含 #93），rebase 完成；移除不可靠的 BeginClientBossIntro postfix（它每帧早退仍触发，会把阴影重置为 0），改为在 Draw 里按 clientBossIntro 跳变一次性复位；G1' 在 rebase 后重跑；patchHash=928afd4b（merge-base 0522972，11,218 B）。
- 2026-10-25（epoch 8）：按 minos 审定修文档/代码不同步：§A 与新文件头注释都改为实际 3 个 hook（DrawBossIntroActors postfix / EndClientBossIntro postfix / AIActor.Spawn 6 参 prefix），删除 BeginClientBossIntro postfix 的旧叙述；rebase 到 a984976；patchHash=aa23df19（merge-base a984976，11,263 B，2 文件）；因 rebase 带入 #78 新文件，G1' 重跑（c73ea80，DLL FAADB9AD…，4,440,064 B，349 src）。
- 2026-10-25（epoch 9）：rebase 到 3f7bde5（#83）；本票 2 文件 rebase 前后 diff=0；patchHash 仍 aa23df19/11,263 B/2 文件；因 rebase 带入 #83 的 3 个 src 改动，G1' 重跑（59a4ca3，DLL A3D650BC…，4,442,112 B，351 src）。
