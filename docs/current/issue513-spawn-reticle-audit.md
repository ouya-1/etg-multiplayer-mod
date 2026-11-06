# #513 小怪出场红圈静态审计

## 结论与边界

**PARTIAL / S2 BLOCKED：查清默认增援缺圈，未实施修复。** 本轮原生、双端、听感、像素、同时性、预警剩余时长均 `unverified`；开放 WIP PR 不合并、不关闭票。

产品候选基线仍为 `2150b17d`；本次重新 fetch 并核实主树 HEAD / `origin/main` 为 `cb449b38`，两者产品 `src/` 无差异，新增主线工作属于 #456 的夹具与证据，不混入本票。用户最新原话为“允许启动，但是不能影响别的agent启动的”：启动权限已经具备，仅在协调到串行空档后使用本票候选与独占输出；不停止、重用或注入他人实例，不替换正式插件或改共享配置/存档。其余原 Goal 限制保留，包括不合并、不新增协议字段或主机 VFX 广播；不是只能查看 `decompiled/`。主树 `multiplayer_mod` 不切换、不提交、不 stash/restore；所有交付在 `fix/513-spawn-reticle` / `../etgm-513-reticle`。产品源码、协议、原生协程、预警数值、资源、两份 AGENTS 和 README 均未改。此前未实机的历史记录不改写。

停止原因不是“网络必须零延迟”，也不是 H2 失败：**仅按复制体创建 / 现有音频的墙钟时刻，不能恢复主机已经播放的 scaled 动画相位。** 最低限度还需要允许主机观察实际 VFX 相位并传递；观察本身不等于改协程，但传递这条新事实触及用户“主机不额外广播 VFX”的边界。能否复用现役通道须另审，不擅自增字段、改现役字段语义或改原生出生协程。正常网络估时误差可留 `unverified`，但不能把缺失的游戏时轴用到达时轴替代。这按用户停止条款留待拍板，不提交违反 S2 的占位圈。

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

两具 killer 均 onlyDisable=0、delayDestructionTime=0、fadeTime=0、hasChildAnimators=0，完成后 despawn。Clip 库是 `shared_auto_001` / `CAB-c08bb01b886a371577487435434d15c0:8243839606468345751`，195 clips。`decompiled/AIActor.cs:2394` 取 reticle clip 的长度；缺 animator 才用 1.5s，不能把 1.5s 当这份资产的实际预警长度。`:2418` 的 0.125s 收尾代码保持原样，不修其逻辑。

时钟设置经另一个独立只读审查者直接读资产确认：reticle animator `-2831149771273928415`、appear animator `-3084025914846517238` 均 `AnimateDuringBossIntros=0`、`AlwaysIgnoreTimeScale=0`。两具没有 InvariantSpriteAnimator。`ignoreTimeScale` 是非序列化字段、默认false（`decompiled/tk2dSpriteAnimator.cs:87`），Awake只在AlwaysIgnoreTimeScale=true时打开（`:275`）；OverrideTimeScale默认-1（`:90`）、maximumDeltaOneFrame默认false（`:39`），也不切到墙钟。因此这里的暂停反例针对实际资源，不是凭空假设其时钟配置。

独立资源报告另有一处 script-name 解析失败：缺 `unity default resources`；不以该失败推断缺脚本，也不影响上述已直接读到的字段。复核可用 `python -I -B -X utf8` + UnityPy 只读上述 bundle 的 `read_typetree()`，按表的 EntryIndex / GUID / AIActorPathId 定位；不需要加载 Unity 或游戏程序集执行，不写任何资产。

## 族 × 路径 × 缺失项

以下“缺”表示源码没有消费等价视觉事实，不表示本轮实测。音频“已接”只证明 `PostEvent→capture→0xBF→playback` 静态路径，听感/事件守恒仍 `unverified`。每项均以原生与客机路径作锚；族的逐具身份见 189 行表。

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
| H1 复制体不走出生协程导致缺圈 | **成立，限默认增援** | `src/EtgMultiplayerMod.cs:2725` 裸 Instantiate、`:2758` 冻结组件；没有调用 `decompiled/AIActor.cs:2338`，也没有 reticle/appear 对应播放点 |
| H2 能读 prefab.reinforceType，不用传类型 | **成立** | `src/EtgMultiplayerEnemyResources.cs:84` 解析真实 prefab，`src/EtgMultiplayerMod.cs:2725` 克隆；`:2806` 获取 AIActor；字段 `decompiled/AIActor.cs:222`，未找到 C# 赋值覆盖。dummy/real-body 仍须沿现役选择，不把字段替代路径判定 |
| H3 只有 FullVfx 缺圈，Instant 原生无圈 | **成立但原叙述不完整** | 179/1/9 实值；SkipVfx 也原生无圈，FullVfx 有 custom 优先例外及非增援路径（`decompiled/AIActor.cs:2340` / `:2383`） |
| H4 两声也完全缺 | **被证伪；已有接线不等于及时播放** | 已安装 `src/EtgMultiplayerMod.cs:1412` 全局 prefix；`src/EtgMultiplayerEnemyScriptAudio.cs:99` / `:145` 捕获真实原生调用，`src/EtgMultiplayerAuthoredAudioTransport.cs:354` 编帧，`src/EtgMultiplayerAuthoredAudioPlayback.cs:434` 消费后发声，但该函数未用 CreatedMs 判迟到。听感仍未验 |
| H5 只有部分出生路径有默认圈 | **成立** | 上表7入口；首刷 `decompiled/Dungeonator/RoomHandler.cs:3383`、普通召唤 `decompiled/SummonEnemyBehavior.cs:217`、mimic `decompiled/MimicAwakenBehavior.cs:51` 都不能硬套默认增援 |
| H6 birth 时间戳足以判迟到/恢复 | **原起点被证伪，严格剩余相位 BLOCKED** | `src/EtgMultiplayerBirthGroupPolicy.cs:11` 是 0x30 弹丸；`src/EtgMultiplayerWorld.cs:820` 的0x13无时间/phase。0xBF虽有 CreatedMs（`src/EtgMultiplayerAuthoredAudioDelivery.cs:130`），却是墙钟而非 native game phase |
| H7 客机自播绝不会重复 | **视觉未见已有广播，但不能笼统成立** | 红圈/appear 是 `decompiled/AIActor.cs:2385` / `:2410` 本地 Instantiate，不走 NamedVFX；两声已由 `src/EtgMultiplayerEnemyScriptAudio.cs:99` 广播，客机再 PostEvent 会重复，不能新增第二条音频播放点 |

## S2：被否定的近似修法与真实阻塞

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

严格 S2 还要求主机不额外广播VFX、不新增协议、不得改原生出场流程：本轮不实施。建议最小拍板方向是**允许主机观察已生成红圈/appear 的实际相位与 LowerCenter/UnitCenter，并传输这条事实；不改 reinforceType、不改预警时长、不新增第二声**。观察器不必修改协程；但额外VFX事实超出现授权，可否复用现役通道、是否需要新的字段语义，先写清代价再实施。

替代载体也独立核过：0xC3的part0/1/2只表示vfx/shadow/ToadieScepter（`src/EtgMultiplayerEnemySubPartsWire.cs:137`），应用端从actor子树查找（`src/EtgMultiplayerEnemySubParts.cs:127`），x/y是子节点local坐标（`:278`）；新增room独立root需要新part/root语义。0xD2按prefab枚举槽，明确排除运行时VFX（`src/EtgMultiplayerEnemyChildAnimatorWire.cs:13`），客机验证本地slot/pathHash（`src/EtgMultiplayerEnemyChildAnimator.cs:565`），不能直接匹配运行时reticle。复用字段或记录布局不等于“零协议语义变化”，且仍新增主机VFX广播。该结论不把“observer本身”误判为“必须修改原生协程”。

## S3：各边界必须怎样判

下表是原生适用性和修复应遵守的规则；“BLOCKED”表示本轮尚不能实现该决定，不把规则描述当验收。

| 边界 | 应播/不播/截断 | 证据与本轮状态 |
|---|---|---|
| 首次房间放置 | **不播**默认圈；不补装饰 | `decompiled/Dungeonator/RoomHandler.cs:3383`；静态适用性确定 |
| 新换层的正常第一批 | **不播**；实际非 instant 波次另判 | `decompiled/Dungeonator/RoomHandler.cs:1182`；旧楼层音频scope清理 `src/EtgMultiplayerAuthoredAudioTransport.cs:142` |
| 正常 FullVfx 非 instant 波次 | 按真实开始 **播**；收到晚则**截断** | delay=0.25*i，`decompiled/Dungeonator/RoomHandler.cs:2553`；真实剩余相位 BLOCKED |
| 波次 instant=true / prefab Instant / SkipVfx | **不播**默认圈或两声 | `decompiled/Dungeonator/RoomHandler.cs:1182`、`decompiled/AIActor.cs:2351` / `:2383` |
| Boss 通过 SummonEnemyBehavior 直接召唤 | **不播**默认圈；它自己的动画/VFX保留 | `decompiled/SummonEnemyBehavior.cs:217` / `:237` |
| Boss/死亡脚本显式走默认增援，结果FullVfx | **播/截断**；结果Instant不播 | `decompiled/SpawnEnemyOnDeath.cs:296`、`decompiled/AIActor.cs:2383`；余相位 BLOCKED |
| Hegemony自定义绳索 | **不播**默认圈 | `decompiled/AIActor.cs:2340`、`decompiled/BossFinalConvictHegemonyReinforceDoer.cs:17` |
| 箱子/pedestal/wall mimic唤醒 | **不播**默认圈；自有觉醒表现不替代 | `decompiled/MimicAwakenBehavior.cs:51`、`decompiled/WallMimicController.cs:301` |
| 迟到进房/新连接看到已活敌人 | 只重建身体，**不播**历史预警；真实圈仍存在时只能**截断** | 0x13复用 `src/EtgMultiplayerWorld.cs:791`；原生存在性/相位缺失，BLOCKED |
| 断流恢复，同一stream可靠音频积压 | 重复只消费一次；已错过**不播**，仍剩只**截断** | 已有消费门 `src/EtgMultiplayerAuthoredAudioPlayback.cs:434`；真实过期判定 BLOCKED |
| 重连新stream / 换局 | **不播**旧stream；没有新真实事件不造圈 | `src/EtgMultiplayerAuthoredAudioTransport.cs:459` / `:142`，`src/EtgMultiplayerAuthoredAudioPlayback.cs:123` |
| 复制体销毁/救起/重建 | 不重新触发；实际VFX自身结束，挂房间不挂复制体 | `decompiled/AIActor.cs:2385` 独立对象；候选父节点应取 `decompiled/Dungeonator/RoomHandler.cs:171` hierarchyParent，未实施 |
| 暂停/hit-stop/actor变速/黑化 | 不能用wall-age判全错过；需真实phase后**播/截断/不播** | `decompiled/AIActor.cs:463`、`decompiled/tk2dSpriteAnimator.cs:1096`；核心 BLOCKED |

## S4：已执行验证与交付口径

- 旧 `origin/main` 的 `tools/build_review_candidate.ps1` 仍含身份门与 local输出，**未执行旧入口**，旧入口 BLOCKED 不改写。只读使用既有开放 PR417 的 `../etgm-414-audit/tools/build_review_candidate.ps1`（工具候选 c9be5d38）及 SourceDirectory 参数；没有编辑其分支或 #414 票面，没有把该PR合入本候选。
- PlanOnly 成功：sourceHead=2150b17d，来源明确为本票worktree/src，389 C# / 63 PNG / 18引用；未调用编译器。输出 `%TEMP%/etgm-reticle-20261106-ced473f2/plan-0094090e6d3140b79d9eeb8799a5b17c/result.json`。
- 串行私有完整编译成功：相同源/资源/引用，csc exit=0、errors=0、warnings=73；子进程 EXITED、drained=true，compile scratch DELETED，未保留DLL。输出 `%TEMP%/etgm-reticle-20261106-ced473f2/compile-839221b3eb4947fbaac6e499085d8eb1/result.json`。**这是未改产品的基线构建，不是修复编译通过。**
- 既有 TEMP-only 工具静态 checker21项、审计 checker8项结果保留，只证明当时的完整族表、真实 capture 接线与数学时间反例。本次 `python -I -B -X utf8 tests/test_spawn_reticle_audit.py` 10/10 成功，新增“消费未用 CreatedMs”与“音频 End 不等于动画 End”两项源码证据；它们是对现有缺口的检查，不是修复通过。未重编译未改产品的基线，不运行 Unity/游戏，不生成哈希或身份回执，不称两端时间/像素验收。
- 候选仅文档/静态 checker，不称最小修复 PR。原始交付 C1 静态调查记 +1 保留；本次只新增缺口证据，C2–C8未实施/缺证，C9仅旧基线构建不能充当修复验证，当前票面 `当前进度：已勾 1/9（本轮 +0）`。

### 与两个并行会话的交叉

原始交付时他人的 tracked 改动是 RealPlayEnemyRoster / RealPlayFloorProgressionInstance 与 `tests/fixtures/enemy-roster/roster-456-stun.tsv`，均未触碰；本次主树 tracked 无待提交，历史 untracked 未暂存。产品源和本票摘要没有目标冲突；幽灵模式开放分支/票面只读。没有部署、共享 build、local 写入、游戏/Steam/Unity/Wwise/探针启动；没有停止任何游戏或他人进程。评论接口忽略 page 反复返回同一 comment，取消了本轮自己的重复 GET 命令，随后改为按返回条数及实际 ID 终止，3条本票评论、0条PR评论/审查均已读全；不是测试或其它会话。

### 启动授权与无干扰预检

2026-11-06 的新授权取消本票原先“不实机”的许可限制，但不授权新增协议/VFX事实广播或正式部署。已通过 Orca 信箱向 #448 运行者及其它活动会话协调，没有终端按键注入，也不读取或消费他人的信箱。08:43 的 `lute448-r8` 两具 EtG 为 PID61024/68372、父16784；随后 #448 继续 `lute448-r9`，08:55:40/51 的 PID74012/65640、父64620占用 UDP18177/18178。这些实例及既有 Steam PID19248均非本轮所有，不触碰。中间 EtG 短暂为空不等于已交接原生时段；未收到空档确认，未启动并行票。

独立只读启动审查确认 `tests/run_real_play_probe.ps1:414` 拒绝既有 EtG，`:799` / `:1088` 使用 `Local\EtgmGenerationProbe`，`:1422` 固定端口18177/18178，`:1443` 再次拒绝非自有实例；`tests/ProbeRunRules.ps1:463` / `:528` 的清理只处理核实 PID/启动时刻/可执行路径的 Owners，不按名字全局杀进程。正式 plugins/config 不被该链路覆盖，但 native Analytics 的持久目录隔离未证明，`SaveProtectionWaived` 不能当隔离证明。没有修改这些门、锁或端口来强行与他人并行。

现役 RealPlay runner 仍在 `tests/run_real_play_probe.ps1:1214` / `:1232` 现场编译 probe/patcher，不提供预编译输入；房间/恢复旧入口要求 retained manifest/旧身份校验，不能作为本票受限构建的替代。此项是启动入口适配缺口，不是启动授权缺失。所用 #414 修正 review builder 可 `RetainCandidate` 到 TEMP；不能把 main 的旧 local-retain 行为当成该工具的实际行为。没有编写替代启动器、修改他人夹具或运行旧入口。

本次只完成许可、协调与启动脚本静态预检，没有新编译/checker/原生结果，不增加勾选。正确 scaled 剩余相位与事件时刻几何仍缺来源，允许启动不使0x13/0xBF自动携带它们；S2 BLOCKED保留。没有 WINDOW 判定或样本，不填N/T、不把旧FAIL/BLOCKED改PASS。取得无干扰空档和合规入口后，最先原生建议非 instant 单房波次≥5只 FullVfx，比较STRICT同事件的开始、LowerCenter、余时长、两声和appear，再测暂停与迟到/重连；不把启动成功当修复完成。

本次自有工作树和API载荷已做只读清理预检，结束命令在创建进程前被策略拒绝，整条未执行；`etgm-513-reticle` 与本轮 TEMP API JSON 仍在。记 `BLOCKED_BY_POLICY`，不重试、不拆命令或换删除方式绕过，不声称已移除或只留最小证据。此前 TEMP 清理拒绝也未重试；残留不作为永久保留理由或验收证据。
