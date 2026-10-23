# #92 枪龙 High Dragun（普通/濒死心脏形态与裂纹死亡）定位与夹具设计（2026-10-24）

票：[#92](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/92) [Boss表现] 枪龙 High Dragun：普通/濒死心脏形态与裂纹死亡
lane：hephaestus-92-a1 ｜ worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-92-a1` ｜ 分支：`wt/92-a1`
base：`b0e4fae`（建 worktree 时 main=origin/main=#86 共享登记合并后）；src epoch=1；主树未动、产品未部署、未跑原生。
票面测试 ID：`boss-presentation/dragun-normal`（docs/current/boss-presentation-discovery-20261016.md:1052-1069，HEAD 上为 `planned_not_implemented`）
本 lane 实例 ID：`boss-presentation-dragun`（= `tests/projectile-instances/boss-presentation-dragun.json` 文件名）

## 1. 结论（先定位再实现）

**通道在位，tests-only。** 普通枪龙的表现同步已存在五条产品通道，缺口不在「有没有通道」，而在「没有原生双端表现入口与收据」：

| 票面阶段 | 原生来源（decompiled/，只读；不入库） | 产品通道（src/，只读核对） | 结论 |
| --- | --- | --- | --- |
| N1 入场 | `DraGunIntroDoer.cs:44-66` PlayerWalkedIn（IntroDummy/TransitionDummy/DeathDummy 绑定、Neck/Wings/LeftArm/RightArm 关闭、`ParentRoom.SealRoom()`）、`:79-103` DoIntro（`intro` → `roar` → `idle` + `ModifyCamera(true)`）、`:105-120` EndIntro（恢复主体四件 + `BlockPitTiles(true)` + `HasDoneIntro=true`）；入口 `GenericIntroDoer.cs:532-638` | `0xBB` DragunIntroWire（原生入场手花 sprite + ThirdEye 授权粒子）：`src/EtgMultiplayerDragunIntroWire.cs:10`；host 采样 `src/EtgMultiplayerDragunIntroCapture.cs:52-108`、`src/EtgMultiplayerDragunIntroSampler.cs:33-109`（引用 `:11-17` 说明 hand poof 克隆与粒子根）；授权资源 `src/EtgMultiplayerDragunIntroResources.cs:27-45/:156-206`；客机绘制 `src/EtgMultiplayerDragunIntroVisual.cs:48-155`；收发 `src/EtgMultiplayerDragunIntroTransport.cs:33-41/:44-78/:80-178`。另有 `0xAD` 子精灵镜像把 IntroDummy/TransitionDummy 等按稳定路径发出（`src/EtgMultiplayerBossChildren.cs:59-71` 白名单命中 `DraGunIntroDoer`，`:281-320` 建图、`:382-453` 广播、`:492-577` 客机应用） | 通道在位；**客机不重播 GenericIntro 生命周期**（只对 Gatling Gull 放开：`src/EtgMultiplayerBosses.cs:199-233/:588/:791`）⇒ N1 客机入场按 `UNCOVERED(product-gap:client-boss-intro-gull-only)` 登记；客机只看 `0xBB` 手花/粒子与 `0xAD` 子精灵 |
| N2 战斗 | `DraGunController.cs:178-264` Update（head.TargetX 跟随、wings flap、Spotlight、NearDeath 触发）、`:361-383` ModifyCamera（0.75/LockToRoom/focus head）、`:322-359` RestrictMotion、`:385-405` BlockPitTiles、`:526-551` HandleDarkRoomEffects（坑 caustics 材质）、`DraGunHeadController.cs:1-96` | `0x70` Boss 状态位（身体显隐 bit2 采集/应用）`src/EtgMultiplayerBosses.cs:200/:463-464`；`0xAD` 子精灵（头/手/翼/颈/替身 + 裂纹材质）`src/EtgMultiplayerBossChildren.cs:332-344`；弹幕/坑材质属 P/R 域（不改） | 通道在位；镜头/运动限制/spotlight 只在本地原生（N2 镜头 A/U 格），夹具只记录不断言为同步 |
| N3 转阶段（濒死心脏形态） | `DraGunController.cs:204-207` health<=NearDeathTriggerHealth(150) → `:417-472` ConvertToNearDeath（`hit_react`→`roar`→`blank` 替身、隐藏 renderers、`DragunCracktonMap.ConvertToCrackton()`、`minimumHealth=0`、`DamageableColliders` 收窄）；`DraGunNearDeathBehavior.cs:67-149` 状态机（Attacking→WeakIntro→Weak→WeakOutro，`:114` Weak 期 `IsVulnerable=true`，`:120` 仅金化体 `minimumHealth=1`）；`DragunCracktonMap.cs:36-98` `_CharAmount/_CrackAmount` 与 ambient 斜坡 | 裂纹**材质字段**由 `0xAD` 携带（`_CracksTex/_CharAmount/_CrackAmount/_CrackBaseColor`：`src/EtgMultiplayerBossChildren.cs:288-290/:332-344` 采集 → 客机 `ResolveBossChildMaterial/ApplyBossChildMaterial` `:514-552`） | 通道在位（材质+替身 sprite 姿态经 0xAD）；**濒死相位/可变窗口/镜头/收窄的可伤害区域没有独立同步**，属本地原生，夹具按「A 侧原生状态机 + B 侧材质/子精灵复现」分别核对 |
| N4 死亡（裂纹死亡） | `DraGunDeathController.cs:24-35`（`ManualDeathHandling=true`、`OnPreDeath += OnBossDeath`、`OverrideKillCamTime=6.25`）、`:42-47` OnBossDeath（禁用行为、`Play_BOSS_dragun_thunder_01`）、`:49-85` 裂纹材质 `_CrackAmount` 1→250→50000 与 `_CrackBaseColor`→白、`:78-181` `heart_burst`→隐藏 renderers→DeathDummy `die`→白屏 fade→镜头/坑复原→`SpawnBones`→`DraGunKilled/ExtendDeathBridge/DeathAnimationComplete`；`HealthHaver.cs:864-888`（OnPreDeath 后 `ManualDeathHandling` 直接返回）、`:1305-1329` DeathAnimationComplete→FinalizeDeath | `DV` 流式死亡：终态由宿主 remove 包 `DeathFlagsStreamedBoss` 触发（`src/EtgMultiplayerWorld.cs:906` → `src/EtgMultiplayerMod.cs:3787` → `src/EtgMultiplayerBossChildren.cs:79-114` 退役+ `BeginBossDeathView`），客机 `0xAF` BossDeathViewWire（`src/EtgMultiplayerBossDeathViewWire.cs:7-30`）+ 视图（`src/EtgMultiplayerBossDeathView.cs:22-74/:76-145/:147-169`）；入口资格=`DraGunDeathController`+`DragunCracktonMap`（`src/EtgMultiplayerBossChildren.cs:73-77`）；**注意** `src/EtgMultiplayerBossDeath.cs:32-49` 的手动死亡白名单**不含** Dragun（走 DV，不走旧 Show 路径） | 通道在位（DV 资格判定与客机视图都在位）；夹具侧受 §3 arena 边界限制（死亡尾声不可达） |
| N5 退场 | `DraGunDeathController.cs:121-130`（`DraGunKilled=true`→`ExtendDeathBridge()`→清输入覆盖）、`DraGunRoomPlaceable.cs:95-101` ExtendDeathBridge、`DraGunController.cs:266-291` OnDestroy（spotlight/caustics/运动/镜头复原） | 死亡桥环境态 kind=7：`src/EtgMultiplayerDragunBridge.cs:10-39`（宿主 `DraGunKilled` 后 publish terminal）与 `:41-79`（客机 `ExtendDeathBridge`+`DraGunKilled=true` 重放）；房间清房/黑暗复原见 0x74/0xB8/RoomDarkness（未改） | 通道在位；夹具侧同样受 §3 限制（宿主死亡尾声在 arena 内先抛异常，terminal 不会发布） |

## 2. 关键运行时常量/入口

- 身份发现：`EnemyDatabase.Instance.Entries` → `entry.GetPrefab<AIActor>()`；要求 `healthHaver.IsBoss`、`GenericIntroDoer`、`DraGunIntroDoer`、`DraGunController.isAdvanced == false`、`DraGunDeathController`、`DragunCracktonMap`、`behaviorSpeculator` 攻击树里唯一 `DraGunNearDeathBehavior`、`head != null`。多命中按 entry 名字字典序取最小并登记其余；0 命中 = FAIL_HARNESS（不记产品失败）。
- 入场入口：`GenericIntroDoer.TriggerSequence`（`decompiled/GenericIntroDoer.cs:532-638`）。`m_room` 只由 `ConfigureOnPlacement` 设置（`:512-516`，`FrameDelayedTriggerSequence` 的 `:543` 直接解引用）⇒ 夹具必须先调用原方法 `ConfigureOnPlacement(room)`（同 #80/#90 先例），并把该显式绑定与触发帧写进收据。
- 死亡入口：真实 `HealthHaver.ApplyDamage(..., DamageCategory.Unstoppable, ignoreInvulnerabilityFrames: true)`；只有 `HealthHaver.vulnerable` 为 true 时才被接受（`decompiled/HealthHaver.cs:612-622`）。NearDeath 之后 `vulnerable=false` 直到 `DraGunNearDeathBehavior` Weak 期（`DraGunNearDeathBehavior.cs:114`）才恢复，DeathTime=5s（`:16`）⇒ 夹具必须等 Weak 相位再击杀，否则是 HARNESS 时序失败而不是产品结论。
- 血量口径：#314 唯一规则（上限 100、掉血不补、只走 `RequestFixtureHealth/InstanceApplyFixtureHealth`）。

## 3. arena 边界：DraGunRoomPlaceable 不在夹具房间（必须先说清）

原生两处硬依赖房间内的 `DraGunRoomPlaceable`：
- `decompiled/DraGunIntroDoer.cs:68-77` RunEmbers：`ParentRoom.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>()[0]`（入场期余烬 `UseInvariantTime`）；
- `decompiled/DraGunDeathController.cs:121-126` 死亡尾声：取 placeable → `DraGunKilled=true` → `ExtendDeathBridge()`。

冻结 arena（`ENTRANCE` 类房间，`new Admission(..., Default)`）没有该 placeable 与 `MovingPlatform` 桥。夹具**不构造 placeable/桥的替身**（不伪造原生授权数据），因此：
1. RunEmbers 协程会在第一行抛异常（只中止该协程；入场主体仍由 `IntroDummy/TransitionDummy` 正常播放）——收据记 `roomPlaceableCount=0` 与 `embersRouteUnavailable=true`；
2. 死亡尾声（`DraGunKilled`/`ExtendDeathBridge`/`DeathAnimationComplete`/实体退休/remove 包）在夹具内不可达 ⇒ 客机 `0xAF` 死亡视图与 kind=7 死亡桥重放**不在本夹具的原生窗口覆盖**，登记 `UNCOVERED(fixture-no-dragun-room-placeable)`，不折进通过。

## 4. 明确未覆盖（不折进通过）

- `UNCOVERED(product-gap:client-boss-intro-gull-only)`：`src/EtgMultiplayerBosses.cs:199-233/:588/:791`，客机入场只对 Gatling Gull 放开；Dragun 客机只判 `0xBB` 手花/粒子与 `0xAD` 子精灵，不判 GenericIntro 生命周期。
- `UNCOVERED(fixture-no-dragun-room-placeable)`：见 §3（入场余烬 invariant time、死亡尾声、死亡桥、0xAF 客机视图）。
- `UNCOVERED(near-death-phase-not-a-wire)`：濒死相位的相位/可变窗口/镜头/可伤害区域收窄只在本地原生；夹具只判 A 侧状态机与材质、B 侧 0xAD 材质/替身姿态，不宣称「客机重放了相位」。
- `UNCOVERED(native-audio)`：`Play_BOSS_dragun_thunder_01` 与转阶段音乐直发链不在本夹具判据（0xBF/0xC0 仅四处 callsite）。
- `UNCOVERED(lighting-and-screenshake)`：spotlight（AdditionalBraveLight）与坑 caustics 只在原生本地被记录，不作为同步通过判据。
- `UNCOVERED(arena-trigger-route)`：arena 无原生 Boss 触发区，入场为显式、逐帧记录的 `TriggerSequence`。
- `UNCOVERED(steam-four-peer)`：两本地端；#15 追踪其余。

## 5. 夹具设计（提交物见 issue92-dragun-plan-20261024.md）

单文件驱动 `tests/RealPlayBossPresentationDragun.cs`（`RealPlayProbe` partial，前缀 `BpDr`）：A 侧生成真实 prefab 并驱动原生 intro/濒死/死亡；B 侧只读产品副本表（`bossChildren`/`bossChildrenFrames`/`dragunIntroStreams`/`bossDeathView`/`environmentStates`/`enemyStates`）。四个 case：`intro`→`combat`→`near-death`→`death`，每段结束写 stage 行 + 两端各自 per-case 收据；N5 退场项并入 `death` case 的 exit 段并按 §3 如实标注不可达项。离线复算器 `tests/analyze_dragun_receipts.py` 独立重算 checks（不照抄驱动结论），自带 pass/fail 正负控。
