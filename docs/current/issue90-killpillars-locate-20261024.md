# #90 杀戮石柱 Kill Pillars（Boss Statues）定位与夹具设计（2026-10-24）

票：#90 [Boss表现] 杀戮石柱 Kill Pillars：四体到最后 Kali 的级别与眼尾
lane：hephaestus-90-a1；worktree：G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-90-a1（分支 wt/90-a1）
base：origin/main 152e54c（#85/#83 合并后）；src epoch=1；产品部署件未动；本轮 src 冻结，只登记产品缺口。

## 1. 运行时身份

- 复合 Boss：BossStatuesController（EnemyDatabase 里的 AIActorDummy）+ 四个 BossStatueController 子 actor。
  产品把这一族登记为合成身份 etgm-statue:AK47 / Shotgun / Uzi / DesertEagle（src/EtgMultiplayerEnemyResources.cs:8-52），
  常量 GUID 3f11bbbc439c4086a180eb0fb9990cb4 只作期望值，运行时必须实测。
- 驱动不硬编码选择：枚举 EnemyDatabase.Instance.Entries，要求 prefab 为 AIActorDummy，其 realPrefab 上同时有
  BossStatuesController + GenericIntroDoer + BossStatuesIntroDoer，GetComponentsInChildren<BossStatueController>(true)
  恰为 4 个，且每个子体有 AIActor/HealthHaver/levelData.Count==4；多条命中按 entry 名字典序取最小，其余登记拒绝。
- 0 命中 = FAIL_HARNESS（票保持 open），不记产品失败；GUID 不符 = binding.guidMatchesProduct=false 并在
  checks 中失败，不静默换样本；实测名字若离开产品允许的四个名字，登记 product-gap:statue-child-identity-names。

## 2. 原组件族与产品通道

组件（本地 decompiled/，不提交；只描述行为）：
- BossStatuesController：NumLivingStatues 4→0；任一子体死亡时对**所有存活子体**调用 LevelUp()，并触发该体退出；
  入场由 BossStatuesIntroDoer 接管（鬼影/眼睛/落地），EndIntro 后给四体各注册一条 Boss 血条并销毁入场眼睛。
- BossStatueController：Update 只在 m_target 有值时移动（HopToTarget/WaitForAttack/StandStill）；LevelUpCR 先把
  m_level++，Kali 分支在 m_level>=3 时播放 kaliTransformAnim、把当前血量垫到 75% 上限、在
  kaliExplosionTransform/kaliFireworksTransform 下生成 kaliExplosionVfx/kaliFireworkdsVfx、替换 idleSprite、
  最后实例化 CurrentLevel.EyeTrailVFX 到 m_currentEyeVfx；IsKali 时再播 idleAnim 并 ForceRegenerate。
  低级别分支按 transformPoints 播 transformVfx，再替换 idleSprite/idleAnim，同样换 EyeTrailVFX。
- BossStatueDeathController：真实死亡动画结束后销毁 AIActor/HealthHaver/控制器；IsKali 时销毁整个根。
- 关键量：levelData[0..3] 每级 {idleSprite, idleAnim, fireAnim, deathAnim, EyeTrailVFX}。

产品通道（GPL 边界内只读行为/API，不抄代码/素材）：
- 合成身份 etgm-statue:<名字>：src/EtgMultiplayerEnemyResources.cs:8-52。
- 0xAD 雕像子精灵（land-vfx/attack-vfx 等）：src/EtgMultiplayerBossChildren.cs:59-71 / :218-240 / :262-268。
- 0xB6 variant 0 入场眼睛回放：src/EtgMultiplayerStatueEye.cs:32-146 / :185-248。
- 0xB6 variant 1 逐级战斗拖尾：src/EtgMultiplayerStatueTrail.cs、src/EtgMultiplayerStatueTrailResources.cs
  （LevelOf / PrefabForLevel / Sample），线级数 LevelCount=4：src/EtgMultiplayerStatueTrailWire.cs:83。

## 3. 夹具（本 lane 新增，不部署正式插件）

- tests/RealPlayBossPresentationKillpillars.cs：驱动。A 侧生成并驱动原组件；B 侧只读产品副本表并接受 0xB6 帧。
- tests/projectile-instances/boss-presentation-killpillars.json：实例记录（arena 准入、argv、收据布局）。
- tests/fixtures/boss-presentation/killpillars/killpillars.case.json：四个 case 与跨端不变式。
- tests/fixtures/boss-presentation/killpillars/receipt.schema.json：收据字段约束。
- tests/analyze_killpillars.py：离线复算器（大小写不敏感重算 checks、跨端级别/资源/节点数/身份/退役/Kali 不变式；
  自带 pass / fail-floor / fail-resource / missing 四组自测输入）。
- 无 wrapper：native 窗按 runner 直接调用，argv 全文写入收据 evidence.argv。

共享登记（append-only，第二段等 W-SHARED 窗口；本 lane 第一段不提交共享文件）：
- tests/RealPlayProbe.cs：安装/每帧采样/检查协程 3 行。
- tests/RealPlayProjectileInstanceArena.cs：实例常量 + arena 准入 2 行。
- tests/run_real_play_probe.ps1：实例白名单 2 处 + 源码/编译清单 2 处 + -cin 数组 1 处 + cases argv 块 1 处（共 6）。

## 4. 观测窗口与采信口径

- 四阶段一盏窗口顺序跑：four → three → two → last-kali；每阶段结束写 stage 行、两角色各一份 per-case 收据；
  未选中的 case 写 SKIPPED(not-selected)，不伪造通过。
- 入场：arena 无原生触发区，A 侧显式调用原 GenericIntroDoer.TriggerSequence（与 #81/#84 同法）；逐帧记录相位 0..5、
  四体眼 sprite 数、EndIntro 后眼睛销毁。
- 击杀：真实 HealthHaver.ApplyDamage(…, DamageCategory.Unstoppable, CoreDamageTypes.None)；只记录，不改伤害/碰撞。
  每次击杀后等所有存活体 m_level 到位且 IsTransforming=false，才认为该级 LevelUpCR 完成。
- 级别绑定：每级同时记录四体 m_level、CurrentLevel.EyeTrailVFX 名字、m_currentEyeVfx 的 TrailRenderer 节点数与点数；
  B 侧记录产品 statueTrailViews 的 level/resource/nodes/positions，跨端按雕像名对齐复算。
- 退役与身份：死亡帧/移除帧、actor 与 controller 是否销毁、product statueTrailOwners 是否移除该 id、存活体 hostId
  是否不变；B 侧记录副本 id 的 tombstone/removal，死亡集合两端必须一致。
- Kali：先把 allStatues[3] 真实伤害压到 ~50%，再击杀 allStatues[2]；在击杀前后各取一次血量，验证 LevelUpCR 的
  75% floor 真的被执行（before<74% 且 after>=74%），并单独记录 kaliTransformAnim、爆炸/烟花子物体、level3
  EyeTrailVFX、idleSprite、IsKali 与三体退休、最后一体现存 id。
- 状态推进：LevelUpCR 会把雕像留在 StandStill（本地 decompiled 行 315），原 BossStatuesPatternBehavior 用
  SetActiveState(HopToTarget) 把它送回移动态；夹具只重复这一公有转换（计数 stateNudges 入收据），否则拖尾几何
  永远静止，无法记录逐级拖尾。
- 血量口径：#314 唯一规则，上限 100、掉血不补，只走 RequestFixtureHealth/InstanceApplyFixtureHealth；teardown 还原。
- 性能：只发布 p50/p95/p99/max 与 >50ms/>100ms 帧数，不设通过阈值；Motion 与 Performance 各一次 GO。

## 5. 明确未覆盖（UNCOVERED，不折进通过）

- product-gap:client-boss-intro-gull-only：客机 Boss 入场动画只对 Gatling Gull 放开（src/EtgMultiplayerBosses.cs:193-200/:588/:791）。
- product-gap:statue-kali-transform-vfx：Kali 爆炸/烟花 VFX 无客机回放通道（decompiled/BossStatueController.cs:322-355
  vs src/EtgMultiplayerBossChildren.cs:235-238/:262-268）。
- fixture-client-intro-eye-draw：arena 无客机本地 Boss 根，客机 intro eye 模板缺失，只测接收帧，不测绘制层。
- arena-trigger-route：arena 无原生 Boss 触发区，入场为显式 TriggerSequence。
- level-up-screenshake/lighting/audio：级别切换的震屏、闪光、灯光与脚本直发音效不在本夹具通道。
- 若实测子体名字离开产品允许集合，追加 product-gap:statue-child-identity-names。

## 6. 原生窗口计划（prometheus 执行，两轴各一次 GO）

```
run_real_play_probe.ps1 -ProductPath <candidate> -OutputDirectory build/lane-90-a1/native-90-<axis>-<UTC> \
  -ProjectileInstance boss-presentation-killpillars -ProjectileInstanceArena true \
  -ProjectileObservation Motion|Performance -ProjectileSeconds 180 -TimeoutSeconds 1200 \
  -BossPresentationCases all -CameraView room
```
两轴输出各自独立目录与收据；prometheus 逐窗发 GO/NORETRY，本 lane 不自行启动游戏与原生。

## 7. 离线门

- analyzer 自测：pass → PASS、fail-floor → FAIL_NATIVE、fail-resource → FAIL_NATIVE、missing → INVALID（2026-10-24 通过）。
- JSON 结构：实例记录 / case / receipt.schema.json 与收据字段一致。
- compile-only：待 sisyphus 的 #90 OPEN-COMPILE 槽；共享登记仅在本 worktree 临时 apply，编译完立即还原。
