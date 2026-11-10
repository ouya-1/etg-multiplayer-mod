# #513 小怪出场红圈审计与最小修复

> 2026-11-11整合更新：以main `d86fa25f`继续PR516；新增消息由原候选0xD7迁至0xFD，避开已合入玩家着火通道，整合协议232/0.232.0。以下193构建与原生缺证是原轮历史，不冒充本轮执行。按最新用户口径选择离线检查，合入后关闭功能票，不实机；保留7/9与未验C4/C8。

## 结论与边界

**已实现默认增援红圈/appear候选；原生验收仍 `unverified`。** 用户已明确允许传递实际相位和位置；旧范围阻塞已解除，不能继续把审计当修复或把静态检查当双端通过。PR516保持open，不合并、不推main、不发行、不关票。

产品基线 `2150b17d`，本票分支 `fix/513-spawn-reticle` / `../etgm-513-reticle`。本轮fetch核实 `origin/main=a3cf855f`；新主线#456夹具/证据与#519的Meters实现不混入，不把最新提交自动当已接受候选。共享主树不切换、不提交、不stash/restore；反编译、两份AGENTS、README规则、游戏数值/资产只读。文中的旧源行号属于该基线，新增实现以本节文件/函数定位。

最新授权两层分别记账：“允许启动，但是不能影响别的agent启动的”；对“允许主机传递红圈实际相位和位置”回复“允许”。本轮只增加所需独立 `0xD7` 事实快照，不改现役 `0x13/0xBF` 布局，不改变原版协程/reinforceType/预警时长，不新增第二个PostEvent。候选revision/角标改为 **193 / 0.193.0**，避免旧主机无D7而新客机一直hold声音，沿现役版本兼容门；只读核过152–192已被其它候选占用并消息登记，不代表已合入那些功能或已部署。它是已授权的新协议语义，不称“零协议新增”。历史BLOCKED、失败和未实机结论仍可在原提交/Issue评论查阅，不改写为PASS。

## S0：实际 prefab 分母

[完整 189 行普通项表](issue513-spawn-reticle-prefabs.tsv) 按 `EnemyDatabase` 条目而不是别名/外观合族；`EntryIndex` 是原表零基索引，`AIActorPathId` 是资产组件定位，不是新增身份回执。表中 `reinforceType=0/1/2` 依次为 FullVfx / SkipVfx / Instant，定义在 `decompiled/AIActor.cs:14`；序列化字段在 `decompiled/AIActor.cs:222`。

只读资产为游戏安装目录 `EtG_Data/StreamingAssets/Assets/enemies_base_001`。UnityPy 1.25.4 解析 EnemyDatabase `pathId=-5612207277291833438` 的 257 个 Entries，按 GUID/Prefab 对应 AIActor 字段；257 项都唯一匹配，缺字段/非法枚举/未知为 0。运行时取同一 prefab 的源码是 `decompiled/EnemyDatabase.cs:61` 与 `decompiled/EnemyDatabaseEntry.cs:48`。既有只读普查材料 `enemy-presentation-discovery-20261016-resources.json:1` 的 `databaseCount=257` 仅作第二来源，不提交那份原始库。

| 数量口径 | 总数 | FullVfx | SkipVfx | Instant | 未知 |
|---|---:|---:|---:|---:|---:|
| 注册项全部 | 257 | 247 | 1 | 9 | 0 |
| 非 Boss 普通项：isNormalEnemy=1 且 isInBossTab=0 | 189 | 179 | 1 | 9 | 0 |
| 上行排除 nonsense/TestDummy/Fakery | 185 | 177 | 1 | 7 | 0 |
| Boss 注册项 | 38 | 38 | 0 | 0 | 0 |
| 同伴/Fakery 非普通项 | 30 | 30 | 0 | 0 | 0 |

189 条普通项的 FullVfx 179 中，一具 HegemonySoldier 有 `CustomReinforceDoer`，默认增援分支候选为 **178**，不是“178 种已实测缺圈”。176 具采用默认 `_01` 两声（含一具显式写默认值的 Terminator），2 具为 `_02` override。普通首刷、直接召唤、变形与 mimic 唤醒不因 prefab=FullVfx 就应该有圈。

| 非默认/例外资源 | GUID | 原 Entry | 静态结论 |
|---|---|---:|---|
| Chicken | `76bc43539fc24648bff4568c75c686d1` | 48 | Instant；默认增援也不播圈/appear（`decompiled/AIActor.cs:2351`） |
| Snake | `1386da0f42fb4bcabc5be8feb16a7c38` | 112 | Instant，同上（`decompiled/AIActor.cs:2351`） |
| Zombullet | `249db525a9464e5282d02162c88e0357` | 128 | Instant（`decompiled/AIActor.cs:2351`） |
| Zombullet_Summoned | `e21ac9492110493baef6df02a2682a0d` | 129 | Instant，召唤变体也不是缺圈（`decompiled/AIActor.cs:2351`） |
| BossFinalRobot_Critter01 | `95ea1a31fc9e4415a5f271b9aedf9b15` | 171 | 非 Boss 子体 Instant；不能外推到 FullVfx 本体（`decompiled/AIActor.cs:2351`） |
| BossFinalRobot_Critter02 | `42432592685e47c9941e339879379d3a` | 172 | Instant（`decompiled/AIActor.cs:2351`） |
| BossFinalRobot_Critter03 | `4254a93fc3c84c0dbe0a8f0dddf48a5a` | 173 | Instant（`decompiled/AIActor.cs:2351`） |
| CandleRat | `14ea47ff46b54bb4a98f91ffcffb656d` | 223 | 无害项 Instant，不计房间清除（`decompiled/AIActor.cs:2351`） |
| NormalRat | `6ad1cafc268f4214a101dca7af61bc91` | 224 | 无害项 Instant（`decompiled/AIActor.cs:2351`） |
| GrimReaper | `88f037c3f93b4362a040a87b30770407` | 71 | SkipVfx，默认仍等 1.5s，但不播两种 VFX/两声（`decompiled/AIActor.cs:2382`） |
| HegemonySoldier | `556e9f2a10f9411cb9dbfd61e0e0f1e1` | 168 | FullVfx，但唯一自定义 doer 优先，绳索/rappel 不属默认红圈（`decompiled/AIActor.cs:2340`） |

SkipVfx 的资产锚点：GameObject `8533748145009161175` / AIActor `8105028235578215988`。自定义 doer 组件为 `7039072027863467999`，类型 `BossFinalConvictHegemonyReinforceDoer`，原生 `decompiled/BossFinalConvictHegemonyReinforceDoer.cs:17` 走绳索。

音频 override：Entry170 `BossFinalMarine_Imp` 为 `Play_ENM_spawn_reticle_02` / `Play_ENM_spawn_appear_02`；Entry178 `BossFinalRobot_Terminator` 显式 `_01`；Entry187 `Mouser` 为 `_02`。两列各 186 空、3 非空，全部普通 FullVfx；不是“只支持默认硬编码声”。初次独立报告误把 Imp 归 `_01`，已用表的实际 `_02` 值纠正，不沿用该错误。

注册表外还有 5 具 AIActor：brave_resources 的 TestTurret 和四石柱子体，均 FullVfx，不混入 257/189。BossStatuesDummy 的 `realPrefab` 并非普通 AIActor 本体；解析身份见 `src/EtgMultiplayerEnemyResources.cs:84`，不把 dummy 字段当四根石柱的行为。

## 原生 VFX 实值

两种 prefab 都来自 `brave_resources_001` 的 AssetBundle `m_Container`，不是复制体子对象，也不是 NamedVFX pool。

| 资产 | GO pathId | 默认 clip | 帧/fps/长度 | 生命周期组件 |
|---|---|---|---|---|
| `assets/resourcesbundle/global vfx/vfx_spawnenemy_reticle.prefab` | `-1673282845983649192` | `enemy_spawn_reticle` | 17 / 16 / **1.0625s**，Once | SpriteAnimatorKiller `-6548330189242176646` |
| `assets/resourcesbundle/global vfx/vfx_bullet_spawn.prefab` | `2503925313948893702` | `enemy_spawn_shot` | 5 / 20 / **0.25s**，Once | SpriteAnimatorKiller `4243932487036415985` |

两具 killer 均 onlyDisable=0、deparentOnStart=0、delayDestructionTime=0、fadeTime=0、hasChildAnimators=0，完成后 despawn；本轮再次只读UnityPy核实，不修改其参数。`SpawnManager.Despawn`对raw Instantiate最终调用Destroy（`decompiled/SpawnManager.cs:274`），原生自终结可直接保留。Clip 库是 `shared_auto_001` / `CAB-c08bb01b886a371577487435434d15c0:8243839606468345751`，195 clips。`decompiled/AIActor.cs:2394` 取 reticle clip 的长度；缺 animator 才用 1.5s，不能把 1.5s 当这份资产的实际预警长度。`:2418` 的 0.125s 收尾代码保持原样，不修其逻辑。

时钟设置经另一个独立只读审查者直接读资产确认：reticle animator `-2831149771273928415`、appear animator `-3084025914846517238` 均 `AnimateDuringBossIntros=0`、`AlwaysIgnoreTimeScale=0`。两具没有 InvariantSpriteAnimator。`ignoreTimeScale` 是非序列化字段、默认false（`decompiled/tk2dSpriteAnimator.cs:87`），Awake只在AlwaysIgnoreTimeScale=true时打开（`:275`）；OverrideTimeScale默认-1（`:90`）、maximumDeltaOneFrame默认false（`:39`），也不切到墙钟。因此这里的暂停反例针对实际资源，不是凭空假设其时钟配置。

独立资源报告另有一处 script-name 解析失败：缺 `unity default resources`；不以该失败推断缺脚本，也不影响上述已直接读到的字段。复核可用 `python -I -B -X utf8` + UnityPy 只读上述 bundle 的 `read_typetree()`，按表的 EntryIndex / GUID / AIActorPathId 定位；不需要加载 Unity 或游戏程序集执行，不写任何资产。

## 族 × 路径 × 缺失项

下表记录基线缺口，不表示本轮实测；本候选已补默认路径视觉，具体接线见S2。音频“已接”只证明 `PostEvent→capture→0xBF→playback` 静态路径，听感/事件守恒仍 `unverified`。每项均以原生与客机路径作锚；族的逐具身份见 189 行表。

| 族/数量 | 实际路径 | 红圈 | reticle 音 | 出现特效 | appear 音 |
|---|---|---|---|---|---|
| 默认 FullVfx 176 | 任一正常默认增援入口 | 缺：`decompiled/AIActor.cs:2385` → `src/EtgMultiplayerMod.cs:2758` 无对应 | 已接：`decompiled/AIActor.cs:2387` → `src/EtgMultiplayerEnemyScriptAudio.cs:99` | 缺：`decompiled/AIActor.cs:2410` → `src/EtgMultiplayerMod.cs:2758` 无对应 | 已接：`decompiled/AIActor.cs:2411` → `src/EtgMultiplayerAuthoredAudioPlayback.cs:437` |
| Imp / Mouser，2 | 默认增援，音效 override `_02` | 缺：`decompiled/AIActor.cs:2385` → `src/EtgMultiplayerMod.cs:2758` | 已接 override：`decompiled/AIActor.cs:2387` → `src/EtgMultiplayerEnemyScriptAudio.cs:106` | 缺：`decompiled/AIActor.cs:2410` → `src/EtgMultiplayerMod.cs:2758` | 已接 override：`decompiled/AIActor.cs:2411` → `src/EtgMultiplayerEnemyScriptAudio.cs:106` |
| HegemonySoldier，1 | 自定义增援 doer | 原生无默认圈：`decompiled/AIActor.cs:2340` | 原生无此声：`decompiled/AIActor.cs:2340` | 原生无默认 appear：`decompiled/BossFinalConvictHegemonyReinforceDoer.cs:17` | 原生无此声：`decompiled/AIActor.cs:2340` |
| GrimReaper，1 | SkipVfx 默认增援 | 原生无：`decompiled/AIActor.cs:2383` | 原生无：`decompiled/AIActor.cs:2383` | 原生无：`decompiled/AIActor.cs:2408` | 原生无：`decompiled/AIActor.cs:2408` |
| Instant，9 | 默认增援被 Instant 分支短路 | 原生无：`decompiled/AIActor.cs:2351` | 原生无：`decompiled/AIActor.cs:2351` | 原生无：`decompiled/AIActor.cs:2351` | 原生无：`decompiled/AIActor.cs:2351` |
| 普通注册项全部，189 | 房间最初放置，默认 spawnPoofs=false | 原生不走圈：`decompiled/Dungeonator/RoomHandler.cs:3383` | 不应强加：`decompiled/Dungeonator/RoomHandler.cs:2318` | 非本默认增援：`decompiled/Dungeonator/RoomHandler.cs:2543` | 不应强加：`decompiled/Dungeonator/RoomHandler.cs:2543` |
| 普通注册项全部，189 | `TriggerReinforcementLayer(...instant=true)` | 不走圈：`decompiled/Dungeonator/RoomHandler.cs:1182` | 不应强加：`decompiled/Dungeonator/RoomHandler.cs:1182` | 不走默认 appear：`decompiled/Dungeonator/RoomHandler.cs:2543` | 不应强加：`decompiled/Dungeonator/RoomHandler.cs:2543` |
| SummonEnemyBehavior 召唤结果 | Spawn + PlayDefaultSpawnState，没有默认增援调用 | 不属此圈：`decompiled/SummonEnemyBehavior.cs:217` | 不应强加：`decompiled/SummonEnemyBehavior.cs:218` | 专有动画/VFX另判：`decompiled/SummonEnemyBehavior.cs:237` | 不应强加：`decompiled/SummonEnemyBehavior.cs:218` |
| 六色箱 mimic / Pedestal / Wall，8 | mimic 原生唤醒，不是 reinforcement | 不应强加：`decompiled/MimicAwakenBehavior.cs:51` | 不应强加：`decompiled/MimicAwakenBehavior.cs:51` | 自有 spawn/舌头另判：`decompiled/WallMimicController.cs:301` | 不应强加：`decompiled/WallMimicController.cs:318` |
| 死亡分裂/产子结果 | `DoNormalReinforcement=false` | 不走此圈：`decompiled/SpawnEnemyOnDeath.cs:294` | 不应强加：`decompiled/SpawnEnemyOnDeath.cs:294` | spawnAnim另判：`decompiled/SpawnEnemyOnDeath.cs:280` | 不应强加：`decompiled/SpawnEnemyOnDeath.cs:294` |
| FullVfx 默认候选178 | `DoNormalReinforcement=true`，delay=0.1 | 缺：`decompiled/SpawnEnemyOnDeath.cs:296` → `src/EtgMultiplayerMod.cs:2758` | 已接：`decompiled/AIActor.cs:2387` → `src/EtgMultiplayerEnemyScriptAudio.cs:99` | 缺：`decompiled/AIActor.cs:2410` → `src/EtgMultiplayerMod.cs:2758` | 已接：`decompiled/AIActor.cs:2411` → `src/EtgMultiplayerAuthoredAudioPlayback.cs:437` |

最后一行是“若结果 prefab 属178并走该入口”的规则，不声称每具都被原生分裂生产。所有 Boss 的召唤结果按实际入口和该结果 prefab 判定，不能写“Boss 召唤都补圈”。

### 默认增援的全部直接入口

全只读 C# 树 `HandleReinforcementFallIntoRoom` 的调用共 7 处；它们统一进入 `decompiled/AIActor.cs:2318` / `:2322` / `:2338`。没有把单纯 `AIActor.Spawn` 误计成同一入口。

| 入口 | 源码锚点 | 进入条件 / 时序 |
|---|---|---|
| AlarmMushroom 后援 | `decompiled/AlarmMushroom.cs:52` | 已选中并 Spawn AIActor，默认 delay=0 |
| 房间难度复制 | `decompiled/Dungeonator/RoomHandler.cs:1949` | BestActivePlayer 当前就在该房才 reinforcement |
| 程序化特定敌人 | `decompiled/Dungeonator/RoomHandler.cs:2170` | reinforcementSpawn=true |
| 波次/放置层 | `decompiled/Dungeonator/RoomHandler.cs:2553` | spawnPoofs=true；非指定单对象时 delay=0.25*i；`instant=true` 在 `:1182` 关闭 spawnPoofs |
| EveryEnemySpawner | `decompiled/EveryEnemySpawner.cs:66` | reinforce=true；开发生成器不算自然房间实测 |
| PuzzleBoxItem | `decompiled/PuzzleBoxItem.cs:256` | 已放置成功的随机敌人，delay=0 |
| SpawnEnemyOnDeath | `decompiled/SpawnEnemyOnDeath.cs:296` | DoNormalReinforcement=true，delay=0.1 |

这些入口每个都再按 FullVfx / SkipVfx / Instant / custom 四行判定；因此表覆盖所有默认增援调用路径，不以“哪个怪看起来该有红圈”代替契约。

## H1–H7

| 假设 | 结论 | 当前证据 |
|---|---|---|
| H1 复制体不走出生协程导致缺圈 | **基线成立，限默认增援** | `src/EtgMultiplayerMod.cs:2725` 裸 Instantiate、`:2758` 冻结组件；不调用 `decompiled/AIActor.cs:2338`。候选只镜像真实独立VFX，不启动复制体AI |
| H2 能读 prefab.reinforceType，不用传类型 | **成立** | `src/EtgMultiplayerEnemyResources.cs:84` 解析真实 prefab，`src/EtgMultiplayerMod.cs:2725` 克隆；`:2806` 获取 AIActor；字段 `decompiled/AIActor.cs:222`，未找到 C# 赋值覆盖。dummy/real-body 仍须沿现役选择，不把字段替代路径判定 |
| H3 只有 FullVfx 缺圈，Instant 原生无圈 | **成立但原叙述不完整** | 179/1/9 实值；SkipVfx 也原生无圈，FullVfx 有 custom 优先例外及非增援路径（`decompiled/AIActor.cs:2340` / `:2383`） |
| H4 两声也完全缺 | **被证伪；已有接线不等于及时播放** | 基线全局prefix→site3→0xBF→唯一PostEvent已存在；候选按该CaptureSequence关联D7并等待/跳过过期声，不重复发声。听感仍未验 |
| H5 只有部分出生路径有默认圈 | **成立** | 上表7入口；首刷 `decompiled/Dungeonator/RoomHandler.cs:3383`、普通召唤 `decompiled/SummonEnemyBehavior.cs:217`、mimic `decompiled/MimicAwakenBehavior.cs:51` 都不能硬套默认增援 |
| H6 birth 时间戳足以判迟到/恢复 | **原起点被证伪，现以实际实例相位补缺** | 0x30是弹丸；0x13没有phase；0xBF.CreatedMs只是墙钟。候选D7逐帧读取实际clipTime/ClipFps/暂停，网络间隙估时仍需原生验证 |
| H7 客机自播绝不会重复 | **基线不能笼统成立；候选只复用唯一声音路径** | 默认两种独立Instantiate不走NamedVFX；候选按原0xBF CaptureSequence建一次房间VFX，未新增PostEvent，定义/Position/End不触发圈 |

## S2：候选实现与已否定的近似法

- `src/EtgMultiplayerReinforcementVfx.cs`：在已安装游戏程序集的 `AIActor/<HandleReinforcementFall_CR>c__Iterator1.MoveNext` 两处 `UpdateZDepth` 之后追加只读观察，保留原指令、随机方向和等待。读取实际sprite/animator，不在主机额外创建或推进VFX。
- `src/EtgMultiplayerEnemyScriptAudio.cs`：原capture成功后记实际音效CaptureSequence；observer取得该序号作独立实例键。默认名称及Imp/Mouser override均沿原prefab，不按首刷定义或外观猜出生路径。
- `src/EtgMultiplayerReinforcementVfxWire.cs`：D7完整相位/存在性快照，按载荷预算分片，全部到齐才应用，重复/旧序列不重播；空完整快照表示本层已无这些实例。独立单调snapshot序列不使用音频的per-peer stream序号。
- 客机每tick从原资源创建一具，挂当前房间 `hierarchyParent`，复制实际世界位置、高度和随机scale。`Play(DefaultClip,0,overrideFps,true)` 后 `SetFrame(...,false)` / `clipTime` 定位实际剩余帧；已错过整段不创建。原AnimatorKiller自行结束，两资源原deparentOnStart=0，不改killer。
- `ReinforcementAudioDisposition` 只处理site3真实两声：等相位/房间视图可用、同一CaptureSequence有效才沿原唯一声音消费；完整快照已晚于该事件且不含实例、错房或已过期则消费不发声。没有把音频End当VFX终点。
- 首次年龄使用现役已测RTT/2，不把第一次D7到达的未知延迟校准成0；无RTT先持有。之后主机TickCount常数偏移用于到达间隙估时，actual phase持续刷新；snapshot暂停不会按墙钟推进。**传输途中变速/丢包的年龄外推仍是估计，不是精确跨端时轴；STRICT同时性/结束门限未验，不能声称数学零误差。**

以下为先前被否定的修法及保留的根因证据；授权已解除新事实传输限制，不再作为当前停工理由。

1. **见0x13就播**：OnEnable 注册和复制体创建不是 reinforcement 起点，甚至早于 `AIActor.Spawn` 的放置/CorrectForWalls（`decompiled/AIActor.cs:829` / `:840`）；普通首刷与重连重建也共享0x13。`src/EtgMultiplayerWorld.cs:791` 只打包当下 root，不能据此认出生阶段或 delay。拒绝这种表面修复。
2. **直接本地 TickCount 减主机 CreatedMs**：两机器 uptime 无公共零点。heartbeat 自己使用 `Time.unscaledTime`（`src/EtgMultiplayerMod.cs:7825`），音频用 `Environment.TickCount`（`src/EtgMultiplayerEnemyScriptAudio.cs:154`），不能混成同一时域。
3. **复用预先 seed 的0xB5估时**：`src/EtgMultiplayerEnemyExplosionWire.cs:74` 的最小到达差是正常的 baseline-relative wall-age 估计，不是伪造；但若把待播事件自己用作第一个 seed，就会把该事件未知输送延迟扣成0。即使已有 seed，wall-age 仍不是 scaled clipTime。
4. **wall-age 截断默认clip**：实际 reticle=1.0625s，但独立 VFX `tk2dSpriteAnimator` 按 BraveTime 走（`decompiled/tk2dSpriteAnimator.cs:1096` / `:1125`）。暂停/hit-stop期间墙钟继续，游戏动画可停。例：墙钟过去1.2s，两条合法游戏时间轨迹累计0.2s和1.2s；已有音频CreatedMs完全相同，一条圈还剩0.8625s、另一条已结束。客机不能只用同一wall-age决定“截断/完全错过”。这只是明确标出的数学反例，不冒充执行原生得到的读数。
5. **把 appear 音当 reticle 终点**：native 协程等待 `LocalDeltaTime`（`decompiled/AIActor.cs:2400`），包含 actor LocalTimeScale / 黑化倍率（`:463`）；独立 reticle 动画没有 AIActor，按 BraveTime，二者在这些正常机制下并非同一 clock。不能把“出现事件已到”改写成 reticle AnimatorKiller 必定终结。
6. **root+prefab默认帧就是精确位置**：实际 reticle 用当前 sprite LowerCenter（`decompiled/AIActor.cs:2386`），appear 用当下 UnitCenter（`:2414`）。音频包有 emitter root，但没有该事件时的 spriteId/scale。`decompiled/tk2dBaseSprite.cs:625` / `:850` 的 anchor 依赖当前几何；后到0x10可帮助重建，但不证明事件开始时必然先到。此项为缺同步数据，未冒充测到偏移。

独立复核首次把两声误写成同名、把已seed的B5估时当“造age0”，经主代理反驳已撤回；默认 `reticle_01` / `appear_01` **是两种不同事件**，两组 override 也可按 prefab 两列识别。可以复用现有音频事实来区分阶段；真正缺的是该阶段下实际游戏动画相位/位置，不是事件名。正常估时与这种缺数据分别报告，不用错误理由扩大阻塞。

本次独立只读核验进一步限定现役音频的能力：`src/EtgMultiplayerAuthoredAudioPlayback.cs:317` 的事件消费只按 stream/sequence/lease 和原生调用结果推进；`:428` 使用 emitter 根位置，`:434` 消费后 `:437` 发声，未读取 CreatedMs。`:450` / `:468` 的队头与 hold 重试没有出生阶段过期判断。因此“音效已有真实捕获”不能升级为“迟到音效已正确截断/跳过”，C7 保持未勾；不另加第二声，也不把可靠去重当及时性证明。

`src/EtgMultiplayerAuthoredAudioTransport.cs:283` / `:285` 的 End 来源是 actor/emitter 租约终结，`:343` 明确只是最后一次音频事件的元数据；它不是 `decompiled/SpriteAnimatorKiller.cs:187` 的动画完成。当前 emitter 可在红圈结束后继续存活；不能用该 End 当作红圈退休事实。`:214` / `:219` 会在没有当前 peer 时移除待交付事件，新 stream 没有历史红圈基线；已错过的重连不补播，但尚存红圈的剩余阶段仍缺来源。

本次核验中的“两个等待都用 LocalDeltaTime”表述已由原生源码纠正：初始 delay 是 `decompiled/AIActor.cs:2379` 的 BraveTime.DeltaTime；随后隐藏等待才是 `:2400` 的 LocalDeltaTime。独立 VFX 的 `decompiled/tk2dSpriteAnimator.cs:1096` / `:1125` 与 `decompiled/BraveTime.cs:27` / `:36` 是游戏时轴，现役心跳 `src/EtgMultiplayerMod.cs:7825` 和 B5 的 TickCount 不是可直接替换它的时轴。这里按原 Goal 的迟到判据检查，不增加“网络零误差”或其它验收条件。

原Goal禁止额外VFX广播曾使S2停止；本轮用户明确允许上述最小事实传输，保原版语义和唯一音效。没有把旧BLOCKED改写PASS；实现与后续验证是新的候选记录。

替代载体也独立核过：0xC3的part0/1/2只表示vfx/shadow/ToadieScepter（`src/EtgMultiplayerEnemySubPartsWire.cs:137`），应用端从actor子树查找（`src/EtgMultiplayerEnemySubParts.cs:127`），x/y是子节点local坐标（`:278`）；新增room独立root需要新part/root语义。0xD2按prefab枚举槽，明确排除运行时VFX（`src/EtgMultiplayerEnemyChildAnimatorWire.cs:13`），客机验证本地slot/pathHash（`src/EtgMultiplayerEnemyChildAnimator.cs:565`），不能直接匹配运行时reticle。复用字段或记录布局不等于“零协议语义变化”，且仍新增主机VFX广播。该结论不把“observer本身”误判为“必须修改原生协程”。

## S3：各边界必须怎样判

下表是原生适用性和本候选的静态决定；不是原生双端验收。

| 边界 | 应播/不播/截断 | 证据与本轮状态 |
|---|---|---|
| 首次房间放置 | **不播**默认圈；不补装饰 | `decompiled/Dungeonator/RoomHandler.cs:3383`；静态适用性确定 |
| 新换层的正常第一批 | **不播**；实际非 instant 波次另判 | `decompiled/Dungeonator/RoomHandler.cs:1182`；旧楼层音频scope清理 `src/EtgMultiplayerAuthoredAudioTransport.cs:142` |
| 正常 FullVfx 非 instant 波次 | 按真实开始 **播**；收到晚则**截断** | delay=0.25*i，`decompiled/Dungeonator/RoomHandler.cs:2553`；D7来自该实例clipTime，原生未验 |
| 波次 instant=true / prefab Instant / SkipVfx | **不播**默认圈或两声 | `decompiled/Dungeonator/RoomHandler.cs:1182`、`decompiled/AIActor.cs:2351` / `:2383` |
| Boss 通过 SummonEnemyBehavior 直接召唤 | **不播**默认圈；它自己的动画/VFX保留 | `decompiled/SummonEnemyBehavior.cs:217` / `:237` |
| Boss/死亡脚本显式走默认增援，结果FullVfx | **播/截断**；结果Instant不播 | `decompiled/SpawnEnemyOnDeath.cs:296`、`decompiled/AIActor.cs:2383`；仅观察实际默认分支，原生未验 |
| Hegemony自定义绳索 | **不播**默认圈 | `decompiled/AIActor.cs:2340`、`decompiled/BossFinalConvictHegemonyReinforceDoer.cs:17` |
| 箱子/pedestal/wall mimic唤醒 | **不播**默认圈；自有觉醒表现不替代 | `decompiled/MimicAwakenBehavior.cs:51`、`decompiled/WallMimicController.cs:301` |
| 迟到进房/新连接看到已活敌人 | **不播**历史预警；真实圈仍存在时只**截断** | D7完整活集独立于0x13；phase过期不创建，没有历史音频不新增声音；原生未验 |
| 断流恢复，同一stream可靠音频积压 | 重复只消费一次；已错过**不播**，仍剩只**截断** | D7当前相位与唯一CaptureSequence关联；0xBF仍沿原消费/hold顺序；原生未验 |
| 重连新stream / 换局 | **不播**旧声音；同层真圈仍存在才**截断** | 音频换stream清旧hold；D7是独立同层活集，换层/换局由ClearEnemies清理；原生未验 |
| 复制体销毁/救起/重建 | 不重新触发；实际VFX自身结束，挂房间不挂复制体 | 客机只由AudioSequence建一次；原AnimatorKiller与room父节点，不依赖enemyStates；原生未验 |
| 暂停/hit-stop/actor变速/黑化 | actual phase后**播/截断/不播**，不以actor等待判VFX结束 | 每帧读独立animator.clipTime/ClipFps/暂停；传输途中变速外推和终点门限原生未验 |

## S4：本候选验证与交付

- 旧 `origin/main` 的 `tools/build_review_candidate.ps1` 仍含身份门与 local输出，**未执行旧入口**，旧入口 BLOCKED 不改写。只读使用既有开放 PR417 的 `../etgm-414-audit/tools/build_review_candidate.ps1`（工具候选 c9be5d38）及 SourceDirectory 参数；没有编辑其分支或 #414 票面，没有把该PR合入本候选。
- 193最终候选PlanOnly通过：391 C# / 63 PNG / 18引用，不调用编译器；输出 `%TEMP%/etgm-513-v193-plan-5918ca5ec8c84ad6b668ae74c700f985/result.json`。此前151候选PlanOnly保留为旧结果，不冒充193结果。
- `python -I -B -X utf8 tests/test_spawn_reticle_audit.py` **16/16**通过：完整普查、观察点、单一原资源创建、真实phase、暂停、迟到音hold/过期消费、房间父节点、floor接线与193角标同代。它们是静态契约，不调用Unity，不证明跨端时间/像素。
- 私有完整193产品编译通过：391源/63资源/18引用，csc `exit=0` / diagnostics=0 / warnings=73，`EXITED`、drained=true，scratch `DELETED`；输出 `%TEMP%/etgm-513-v193-compile-b2aed7744b7c43d682dd38f2e6fa3687/result.json`。只读Cecil核retained DLL确有193/0.193.0、D7与观察/重放/音消费方法；不是只编旧基线。result中的sourceHead是未提交前旧HEAD，不冒充最终候选；最终源码以本票提交/PR为准。
- 独立worker只在隔离worktree写 `tests/ReinforcementVfxWireTests.cs`；本票审查后合入。首轮纯CLR源集漏Protocol的ReliableStream依赖，真实3条CS0246失败保留，未执行测试；补真实现役依赖后4源同review-builder串行编译0错误/0告警，反射 `ReinforcementVfxWireTests.Run` **294/294通过**，覆盖codec/分片/三种乱序/缺片/重复/新seq接管/回绕/迟到/暂停/畸形输入。结果 `%TEMP%/etgm-513-wire-compile-r2-0d3fcf190fbe44a0ad0619c8a35c58b1/test-result.json`，nativeExecution=false；不是运行Unity或网络。
- 独立只读复核确认 `Play` 第二参数秒、`clipTime`帧、`SetFrame(false)`不触发声音、首次Start不会重启；已修正首次未知年龄归零与房间未ready就丢音的候选缺陷。实际Cecil核到MoveNext的 `$this` 为Assembly、两观察local为1/5。误报的raw Despawn/重复stream校验/partial覆盖到达时刻已反驳撤回，未新增onlyDisable/重复guard或时刻map。
- 两个独立代理分别只读核本候选实际构建/metadata与294项结果；执行和静态审查职责分开。轻量结果见 [验证摘要](issue513-spawn-reticle-validation.json)。旧389源编译与旧checker10项仍仅证明当时基线/缺口，旧FAIL不改写。
- **当前进度：已勾7/9（本轮+6）**，只按票面静态判据勾C1/C2/C3/C5/C6/C7/C9；C4端间时序与C8重连/断流边界仍缺原生证据，不以模型代实机。PR516 open、不合并/推main/发行/关票，原生仍unverified；未用WINDOW。

### 与两个并行会话的交叉

本轮开放Issue分页50/50/7、里程碑3、本票全部6评论与PR正文已读。#456/当前原生Boss夹具、#519 Meters、幽灵和其它分支/票面不修改，历史untracked不暂存。仅自身源码/测试/中文摘要；与EnemyScriptAudio使用者已消息协调让位，新增D7事先通知并只读核过已用opcode。没有部署、共享build/local写入，没有停止任何他人进程。

### 启动授权与无干扰预检

启动和事实传输现均已授权，正式部署/发布仍未授权。只通过Orca自己的信箱协调，不往别人终端注入按键、不消费他人信箱。已运行的#448/#495/#93双端及既有Steam全部非本票所有，不触碰；EtG暂时为空不当作原生交接。其它agent明确编译让位与完成终态后，本票fresh csc=0才串行调用review-builder，结束通知；没有申请/占用/宣称接管原生时段。本票未启动游戏/Steam/probe。

独立只读启动审查确认 `tests/run_real_play_probe.ps1:414` 拒绝既有 EtG，`:799` / `:1088` 使用 `Local\EtgmGenerationProbe`，`:1422` 固定端口18177/18178，`:1443` 再次拒绝非自有实例；`tests/ProbeRunRules.ps1:463` / `:528` 的清理只处理核实 PID/启动时刻/可执行路径的 Owners，不按名字全局杀进程。正式 plugins/config 不被该链路覆盖，但 native Analytics 的持久目录隔离未证明，`SaveProtectionWaived` 不能当隔离证明。没有修改这些门、锁或端口来强行与他人并行。

现役 RealPlay runner 仍在 `tests/run_real_play_probe.ps1:1214` / `:1232` 现场编译 probe/patcher，不提供预编译输入；房间/恢复旧入口要求 retained manifest/旧身份校验，不能作为本票受限构建的替代。此项是启动入口适配缺口，不是启动授权缺失。所用 #414 修正 review builder 可 `RetainCandidate` 到 TEMP；不能把 main 的旧 local-retain 行为当成该工具的实际行为。没有编写替代启动器、修改他人夹具或运行旧入口。

没有使用WINDOW，无N/T样本，不倒填旧窗口。首个原生验证仍建议正常非instant单房波次至少5只FullVfx，STRICT比较同一实际事件的开始、LowerCenter/UnitCenter、余时长、两声及appear，再测暂停与迟到/重连。当前静态实现不能代原生时间门限或听感验收，也不为取证强开门、传送、强杀或取消伤害。

上轮worktree/API清理整条在进程创建前被策略拒绝，未删除；本轮该worktree用于真实实现并已正常提交/主题推送。上轮和更早TEMP拒绝仍保留、不重试/拆命令/换方式绕过。新生成PlanOnly/完整编译/CLR结果为最小证据，编译scratch经review builder实际清理成功；本轮结束删除可再生CLR测试DLL的命令又在进程创建前被策略拒绝，整条未执行，记 `BLOCKED_BY_POLICY`，没有重试/改方式。

因此仍保留本票worktree、独立测试worker tree、TEMP API输入和CLR源/DLL；这些是受阻残留，不声明已删或永久pin。193产品retained DLL是PR516当前活跃候选，PlanOnly/compile/test JSON是必要轻量证据；后续清理需重新核真实依赖与现役边界。未动local/他人产物/正式文件，未使用force或替代删法。最终主题候选与远端一致，PR516 open且非draft、未合并，Issue静态7/9（+6）；不宣称本票HEAD应等于未被推送的main。
