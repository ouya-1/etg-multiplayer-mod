# 链电连线网格与原生材质参数来源

refs #1131 / 父#373；#1130为误建重复票，不代验收。产品39f21367/426959b7基于d2aa9e4a，整合a0f4ca32/6269c31d于独立树etgm-chain-link-integration-20261116，保Blockner主线后候选compat310/plugin0.310.0/wire255；0x79头64B、每顶点14B。真修前基线50f973a8的mesh源码同产品起点。当前0/3，尚未编译、行为或实机验收；产品源审/夹具中，未部署发行。

## 实际读取来源

先使用 CodeGraph 的现有主工作树索引定位 `ChainLightningModifier`、`InstallPlayerMeshHooks` 和 `OverrideMaterialMode`，再读本工作树实际源码。索引位于 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`，对应其他分支，不以索引中的产品实现替代本轮基线，未新建或修改索引。该游戏目录的 `AGENTS.md` 不存在，沿用用户提供的规则，命令使用 PowerShell 7 且不加载 profile。

原生只读输入在上述主工作树的 `decompiled/`，未复制反编译代码入仓库，也未执行原生方法：

- `ChainLightningModifier.cs:89` 的 `UpdateLinkToProjectile`：独立 `SpawnManager.SpawnVFX(LinkVFXPrefab)` 生成 `m_extantLink`，类型为 `tk2dTiledSprite`；原生设置位置、长度、旋转和 Z 深度。该对象不由 projectile 子层级或 TrailController 扫描发现。
- 同方法在创建链接时从实际 renderer 材质写 `_BlackBullet`／`_EmissiveColorPower`。`DamagesPlayers` 分支为 `0.995 / 4.9`，`TESLA_UNBOUND` 分支为 `0.15 / 0.1`；本轮只同步运行时读取值，不把这些分支常量写入产品。
- `ChainLightningModifier.cs:200` 的 `ClearLink` 在 Despawn 后清空链接；`:68` 的 `OnDestroy` 调用它，并清理 backlink；`:273` 的 `PostRigidbodyUpdate` 在无目标时调用它。
- `tk2dBaseSprite.cs:9` 定义 `SpriteMaterialOverrideMode` 的 NONE、SIMPLE、COMPLEX；`tk2dTiledSprite.cs:297` 的 `UpdateMaterial` 仅在 NONE 时按 collection 的 `materialInst` 重设材质。两种 override 模式保留 renderer 材质，不能一律使用 collection 材质。
- 本分支 `EtgMultiplayerPlayerMeshes.cs` 的原 Capture／Read／Build／Handle／Apply／Tick／End 路径，以及 `EtgMultiplayerPlayerShots.cs` 的 `DescribePlayerShot`、`ResolvePlayerShotPrefab`，是这次接入的实际产品消费者。

29／330 的资源事实由 Ohm 独核、用户于2026-11-16转交，工具为 `TEMP/etgm-weapons-audit-deps-20261115` 内的 UnityPy 1.25.4，无下载；本工作者没有重新抽取资源或程序集 IL。两者均为单根 tk2dTiledSprite、无子节点、OverrideMaterialMode.NONE，renderer 与 collection 使用同一材质。因此移除39f21367的三行模板 override 备用选择，直接沿用实际 collection 材质，不扩展通用材质选择。

| 枪／链接 | 材质／shader | 实际属性 |
|---|---|---|
| 29／VFX_Chain_Ghost_001 | beam_bloom_material／Brave/LitTk2dCustomFalloffTiltedCutoutEmissive | shader与材质均无 `_BlackBullet` 属性，不能称其值为0；`_EmissiveColorPower=7`，`_EmissivePower=42`，Color白 |
| 330／VFX_ChainLighting_001 | beholster_beam_bloom_material／Brave/Enemy Projectile Emissive | `_BlackBullet=0`，`_EmissiveColorPower=7`，`_EmissivePower=38`，Color=(0.91176468,0.38213664,0.38213664,1)；动画10帧／12fps，每帧同材质 |

`UsesDispersalParticles` 是否启用不在此次转交的资源结论内，仍不冒粒子实现。缺属性时 wire 的零值仅为字段占位，consumer 的 HasProperty 保证不应用，并非证明资源具有值为零的属性。

## 本轮实现边界

`InstallPlayerMeshHooks` 增加原生 `UpdateLinkToProjectile` postfix 与 `ClearLink` prefix。postfix 通过 Harmony 字段注入取得真正的 `m_extantLink`，仅在 `LocalVitalsReady` 且真实 `modifier.projectile.Owner` 为本端 PrimaryPlayer 时登记；复用 `CaptureLocalPlayerMesh`、`localPlayerMeshes` 和原 tick 的采样、分片、预算及发送。显式 part33 优先于 collection 根匹配，避免同图集被认作 part0；part0–32 的调用方式和解析保持。

Clear prefix 在原生 Despawn 前调用 `ForgetLocalPlayerMesh`，复用原 End；它只查已有登记，不要求清理时仍具备采集资格，因此原生 OnDestroy／无目标／backlink 清理均可结束已登记对象。未添加字典、全局 Spawn hook、额外扫描、邻弹模拟或伤害逻辑，原 owner／回收／过期处理不变。

接收 part33 从原 projectile template 的 `ChainLightningModifier.LinkVFXPrefab.GetComponent<tk2dTiledSprite>()` 解析；接收上界从32扩到33，其余非法输入规则保持。consumer 按两把武器已核实的 NONE 模式直接沿用 collection 材质，克隆后应用，不修改模板材质，没有额外 shader 猜测或备用路径。

0x79 header 从56扩到64字节，旧字段偏移不变，55仍为 reserved 零字节；`_BlackBullet` 为 float@56，`_EmissiveColorPower` 为 float@60，顶点从64开始。采样与 consumer 均只对 part33 使用两个属性，按原 `HasProperty` 风格处理属性缺失；part0–32采样为零且不应用。原 `_EmissivePower` 继续独立同步。

两字段加入 `SameMeshPayload`、`MeshWireSignature`、编码和解码；边界检查与 emission 一致，为 finite 且绝对值不超过50000，仅在原接收校验处检查。稳定几何下的材质变化会参与既有 dirty 判定；同序列分片的材质不一致由既有 payload 比较拒绝。未改变所有者、250ms重组、250ms刷新、750ms远端租期、End和floor/session清理语义。

未实现 dispersal 粒子；敌人 owner 的链电不进入本端玩家 mesh。原生 `DamagesPlayers` 写值只说明采样不应硬编码普通/Tesla值，不代表本轮扩展了敌弹同步范围。旧56字节布局与新布局不兼容，整合时必须由 lead 顺延线级协议兼容版本，本提交自身不宣称可混用旧版本。

## 需维护的测试与后续验收

本轮仅源码阅读和 Git diff 自审，无编译、测试结果或独立 reviewer 通过结论。以下是交给 lead／测试工作者的维护点，没有改动这些文件或执行 runner：

- `tests/PlayerMeshRuntimeTests.cs` 与 `tests/FourPlayerMeshesScenario.cs`：packet builder 的 `56 + count * 14`、顶点起点56、顶点冲突负控写入56需随布局更新；短包及封装长度边界也需检查，55的 reserved 校验继续保留。
- `tests/test_player_mesh_owner_temp.ps1` 会自动抽取除明确排除项外的所有 mesh 成员；新两个 hook 会被纳入。对应 `PlayerMeshOwnerBoundary.cs`／`PlayerMeshLeaseTests.cs` 的假对象尚未提供完整 ChainLightning／Instance／字段注入边界，需维护抽取范围或补真实边界模型，不能把未编译当行为失败。
- `tests/test_player_mesh_lease_temp.ps1` 仍排除 native hooks／resolver／visual，其几何及租期夹具不能证明链电接线或材质 consumer。`PlayerMeshLeaseTests.cs` 的 Material 当前只提供 `_EmissivePower`，需扩展属性模型才能覆盖新参数。
- `tests/test_player_shot_variant_catalog.ps1` 抽取实际 resolver；`PlayerShotVariantCatalogTests.cs` 需提供 ChainLightningModifier／LinkVFXPrefab 的资源边界，保留 part0–32 原覆盖，新增根与链接同 collection 时仍明确 part33的反例。
- 针对本次产品链，后续应以实际 postfix→Capture→Read→packet→Handle→Apply 以及 Clear→End 为被测路径：两项材质独立变化、默认值到 synergy值、29缺属性与330有属性、已核实的collection材质、非本端 owner／未 ready、重用链接、非法part34、两 float 的NaN／Infinity／超范围、同序列分片材质冲突和已有租期行为。专用夹具不为两把武器未使用的override模式扩造case；原生 Harmony 生效、资源材质和像素结果应与离线模型分别记录。

## 专用夹具（2026-11-16）

`tests/test_chain_link_mesh_temp.ps1` 与 `tests/PlayerChainLinkMeshBoundary.cs` 已实现上述路径，25 个 case。要点：

- 原生侧从反编译 `ChainLightningModifier.cs` 用 Roslyn 逐字抽取 `UpdateLinkToProjectile`、`ClearLink`、`ApplyLinearDamage`、`HandleDamageCooldown`、`DoDispersalParticles`（不再裁剪 damage/dispersal 调用）。
- 产品侧整类纳入真实 `EtgMultiplayerPlayerMeshes.cs` class body（不是按成员挑拣），另加真实 `EtgMultiplayerPlayerShots.cs` resolver、`EtgMultiplayerProjectiles.cs` `ProjectileMatches`、`EtgMultiplayerWorld.cs` `HandleWorldEnvelope`、真实 `EtgMultiplayerProtocol.cs`＋`EtgMultiplayerReliableStream.cs`。Harmony 由真实 `InstallPlayerMeshHooks` 安装。
- 接收端门（session/epoch/wire-session/floor/source）走真实 36B 信封，不在 `HandlePlayerMesh` 里假装。同一 case 的材质冲突与顶点分片冲突分开：前者断言 `meshConflictRejects==0`（`SameMeshPayload` 早退），后者断言 `==1`（真实 `SameMeshFragment`）。
- part 编号按产品语义：`GetComponentsInChildren<tk2dBaseSprite>(true)` 中 root 为 0，首个真实子节点是 part2；part0 是"与 root 同 collection 的 sprite"，不是 root body 本身（root body 由 0x77 通道承载）。part32 用 31 个子节点验证 0..31 扫描上界。
- 负控 `-Control Baseline -BaselineRevision 50f973a8` 用 `git show` 取真旧源码，要求失败集精确等于脚本登记的 16 项；`LINK_PART33` 只决定夹具能否命名新字段，基线侧访问器返回 NaN 表示缺失，不补造数值。

当前结果：Current 25/25 PASS、0 error；Baseline 16 项失败、恰为登记的 pre-fix 缺口。两次独立静态复核均无产品缺陷（第二轮无 BLOCKER），结论仅限源码级离线：Unity、资源包、tk2d 真实几何、SpawnManager 池生命周期、像素与 Steam／实机均未验。本轮未用 WINDOW，无 N/T。
