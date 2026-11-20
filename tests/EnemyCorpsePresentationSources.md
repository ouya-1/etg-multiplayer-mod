# #1297 尸体策略与原生表现初始化

当前组合 `bd8af630` 已安装观察器，组合终局221项与时间线161项通过；独立完整编译545源0错100警告。下文接线提示保留作者阶段边界，当前源码入口已完成。

基线 `15c52499`，第一阶段 #1293 独立提交不改写。工作树为 `C:/Users/admin/AppData/Local/Temp/etgm-enemy-death-animation-20261120`。

## 范围与合同

- `CorpseExpectedNatively` 返回可空 bool：明确无尸体为 false，无法判断为 null；`AssembleHostDeath` 分别发送 None／VisualOnly，正常留尸为 Authoritative。`CorpseNone` 不改变死亡 clip、末帧时长、尸尘或缺描述符兜底。
- `GameActor.cs:164` 的 `IsFalling` 是公开属性；移除旧的“无公开访问器”注释。`AIActor.ForceDeath:3039` 排除无 CorpseObject、坠落、StealthDeath 和调用参数 allowCorpse=false，`:3041` 的黑化分支不造普通尸体。
- `NativeCorpsePolicyPrefix` 只观察实际 `ForceDeath(Vector2,bool)` 参数，记录在本次 AIActor 的组件上，随身体回收；不修改原生参数、不调用死亡逻辑、没有另一套超时或楼层 guard。
- `NativeCorpsePolicyPostfix` 只对实际 false 调用复用现有 `CaptureFinalizedDeath`，在原生 ForceDeath 返回后、调用者 Destroy 前把描述符装配到 `finalizedHostDeaths`。现有记录和 enemyStates 注册决定是否已经装配；后续 true／FinalizeDeath 不重复房间击杀等副作用，正常 true 仍由扫描／FinalizeDeath 捕获，不提前发布。现有 Broadcast 的 dead／空 actor 分支消费记录，沿用已有 TTL／清层回收。
- 原生实际 false 调用：`GameActorFreezeEffect.cs:73`、`GameActorCheeseEffect.cs:62`、`FreezeOnDeath.cs:53`、`TBulonController.cs:71`、`SharkProjectile.cs:205`、`TigerProjectile.cs:70`。普通 `AIActor.Die:2951` 使用默认 true。没有把“冻结”或“吞噬”状态猜成调用参数。
- 除 TBulon 外的五种 OnPreDeath 路径均同步调用 false；Shark／Tiger 在调用返回后才启动吞噬协程。TBulon 在仍活着的狂暴动画结束分支调用 false 后立即 Destroy，未走 HealthHaver.FinalizeDeath；冻结／奶酪也有立即 Destroy 分支。仅保存身体组件会在下次空 actor 扫描丢掉该终局，这是本轮退回修正的根因。
- 普通尸体遵循 `AIActor.ForceDeath:3083` 的材质分支、平面姿态／Height=-1、`:3168` 的单位方向 Trigger(height=.1)、适用的黑色 alpha=.6／.25 秒渐暗和 FinalDepth=-1.25。`SpawnDebris` 本身只实例化与挂父级，不执行这些初始化。
- 调色板依据公开 optionalPalette：原生 `AIActor.InitializePalette:1979` 在其非空时设置私有 palette 状态。普通阴影采用 PixelShadow，调色板阴影带 Palette 并复制 MainTex／PaletteTex；带覆盖色时使用主机死亡色，只在实际存在 AppliesDeathTint 效果时写 .6/.2 范围。非 palette 的 PixelShadow 在该效果分支改用 LitCutoutUber。CorpseShadow=false 不额外套阴影或死亡染色。
- `CorpseSpawnController.Init` 保持独立，不再覆盖其专用精灵、材质、高度或转移普通尸体影子；其后仍执行原生共有 Debris 步骤。原生其它玩法行为未扩写。
- 已有普通敌怪 VFX 通道只转发具名 AIAnimator VFX；过去场景只捕获自己的登记资源。未找到普通黑化死亡的烟／PlayEffectOnActor 转发。现在以主机标志在死亡 clip 结束时播放 BLACK_PHANTOM_SMOKE 和 VFX_BlackPhantomDeath，保 LOW／VERY_LOW 无烟、各档均有独立死亡 VFX 的原生分支。

## 集成接线

本候选没有修改 Mod 的安装区、版本区、根快照或 Clear 区，也没有修改 #1296 的 Corpses。

主控须在现有 `InstallNativeCorpseHooks(h);` 成功调用后加入：

```csharp
InstallCorpsePresentationHooks(h);
```

死亡描述符 `flags` 新使用 8（黑化死亡表现）、16（效果死亡色需要范围钳制）、32（实际零尸体方向）；既有 bit0/1/2 不重用。实际 BuildEnemyDeathPacket／ParseDeathRecords 已原样保留 flags，包长仍 14B／记录，wire 不扩长。混版准入需要主控同步提升 CompatibilityRevision／插件版本；候选未自行改共享版本区。

离线检查执行实际安装方法与登记的 prefix／postfix，通过参数映射调用真实产品钩子；尚未安装到游戏进程，完整构建与独立核验另安排。本次退回修正只增加该安装方法中的 postfix，无额外主控接线。

## 回归与命令

在 worktree 根目录、PowerShell 7 禁 profile：

```powershell
pwsh -NoProfile -File tests/test_enemy_corpse_presentation.ps1 -Revision 15c52499 -OutputDirectory "$env:TEMP/etgm-1297-corpse-red-20261120-r2"
pwsh -NoProfile -File tests/test_enemy_corpse_presentation.ps1 -OutputDirectory "$env:TEMP/etgm-1297-corpse-green-20261120-r2"
pwsh -NoProfile -File tests/test_enemy_death_lifecycle.ps1 -Suite Death -CorpseTimeline -OutputDirectory "$env:TEMP/etgm-1297-corpse-timeline-20261120-r1"
```

输出目录必须全新；重跑改目录名。修前初版夹具在产品未修改时执行，156 项 66 失败，结果 `etgm-1297-corpse-red-20261120-r1`；同组候选 156/0，结果 `etgm-1297-corpse-green-20261120-r1`。扩展到 169 项后用 Git 读取实际 15c52499 源再跑，旧源 69 失败、候选 0 失败。旧源没有 allowCorpse prefix 和黑化播放入口，两处以空边界表示原来没有行为，其余策略、初始化和编解码方法直接抽取原文。

169 项覆盖原生策略／认领／flags、普通和调色板材质、普通覆盖色与效果死亡色、源材质不被改写、controller 专用精灵不被覆盖、Trigger／渐暗／深度、实际 false／后续 true 参数、零方向、客机排除、安装签名和真实死亡编解码。动画组 161/0，包括原 #1293 的 137 项及新增四种策略各 6 项，证明 None 不跳死亡剪辑、缺描述符仍走原兜底。

对象、渲染材质、Debris、效果生成、Harmony 安装出口及协程调度为明确 CLR 边界桩；未执行 Unity/Wwise 原生、像素、传输或游戏方法。返回通过不等于实机验收。`-Revision` 不支持尚未出现新观察器的任意历史候选对比；本轮负控明确绑定 15c52499。

瞬间销毁退回修正使用同一夹具新增 `-TerminalCapture`，修前在只有 prefix 的实际候选上运行，再修改产品添加 postfix：

```powershell
pwsh -NoProfile -File tests/test_enemy_corpse_presentation.ps1 -TerminalCapture -OutputDirectory "$env:TEMP/etgm-1297-terminal-red-20261120-r1"
pwsh -NoProfile -File tests/test_enemy_corpse_presentation.ps1 -TerminalCapture -OutputDirectory "$env:TEMP/etgm-1297-terminal-green-20261120-r1"
pwsh -NoProfile -File tests/test_enemy_death_lifecycle.ps1 -Suite Death -CorpseTimeline -OutputDirectory "$env:TEMP/etgm-1297-terminal-timeline-20261120-r1"
```

修前 219 项、16 失败；修后 221 项、0 失败。新增两项检查来自修复后 T-Bulon／冻结销毁路径实际发出的死亡包，验证其先于 Remove；其余判据相同，原 169 项两次均通过。时间线再验 161/0。旧失败结果不覆盖；以上输出目录已经存在，重跑需换目录。

新增链路直接执行实际安装方法登记的 prefix → 原生边界桩 → postfix → Unity 销毁边界桩（CLR 引用保留而 Unity 相等判空）→ 完整产品 BroadcastEnemySnap 空 actor 分支／构包 → 完整 ParseDeathRecords／HandleEnemyRemove → 客机死亡播放入口收到 CorpseNone。CaptureFinalizedDeath、EnemyIdForActor、HealthHaverFinalizeDeathPostfix、终局记录字段和方法均抽取产品原文，没有测试替身装配器。播放入口在这组记录输入，实际 None 不造尸体且仍播放死亡 clip 由独立 161 项时间线覆盖；网络传输、原生 ForceDeath 方法体和 Unity 运行时不在执行范围。

覆盖 T-Bulon 活体立即销毁、已死冻结立即销毁、false 后 true／重复 Finalize、false 留体走 dead 扫描、扫描前后两种正常 Finalize 顺序，以及移除后的再次扫描／Finalize。检查原生方法体执行时尚未装配、postfix 才装配，房间击杀只记一次、终局只发送一次、记录被消费且客机不进入缺描述符宽限兜底。

所有运行的生成源和 EXE 已经在同步结束后，经绝对路径／重解析点／所有权／消费者检查清理，只留下 result.json 与轻量日志。未写 local，未 commit／push／API 写。未用 WINDOW。

## 只读资源复核

```powershell
python -I -B -X utf8 tests/inspect_enemy_corpse_presentation.py --assets 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/EtG_Data/StreamingAssets/Assets' --unitypy-path "$env:TEMP/unitypy_site13"
```

UnityPy 1.25.4 实际读取该目录 11 个包：brave_resources、dungeon_scene、encounters、enemies、flows、foyer 001/002/003、shared_auto 001/002、shared_base。

| 资源 | GUID | 尸体与分支 |
|---|---|---|
| BulletMan | 01972dee89fc4404a5c408d50007dad5 | BulletManCorpse；tk2dSprite＋DebrisObject；CorpseShadow=true，无 palette |
| GunNut | ec8ea75b557d4e7b8ceeaacdf6f8238c | 同普通 BulletManCorpse |
| BulletSkeleton | 336190e29e8a4f75ab7486595b700d4a | 同普通 BulletManCorpse |
| BulletShotgunMan | 128db2f0781141bcb505d8f00f9e4d47 | BulletShotgunManCorpse；tk2dSprite＋DebrisObject；CorpseShadow=true，palette 非空 |
| Spectre | 56f5a0f2c1fc4bc78875aea617ee31ac | CorpseObject=null |
| Blizzbulon | 022d7c822bc146b58fe3b0287568aaa2 | CorpseObject=null，挂 FreezeOnDeath |
| T-Bulon | ccf6d241dad64d989cbcaca2a8477f01 | 单独只读脚本补核：挂 TBulonController，CorpseObject=null，persistsOnDeath=false |

黑化资源 `assets/resourcesbundle/global vfx/vfx_blackphantomdeath.prefab` 为 VFX_BlackPhantomDeath，含 Transform、MeshFilter、MeshRenderer、tk2dSprite、tk2dSpriteAnimator、SpriteAnimatorKiller；没有 AI／伤害行为。

在成功解析的脚本中没有找到 CorpseSpawnController 挂载者，该分支是源码合同＋离线构造边界，不能称具名实机已覆盖。有一个 pathID=-668544759449612500 的脚本引用 `unity default resources` 未解析；首轮扫描因此报错，后续输出明确列入 unresolvedScripts，不当完整零缺口扫描。游戏反编译源只读，未复制进仓库。
