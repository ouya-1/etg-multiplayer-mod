# #92 枪龙 High Dragun（普通/濒死心脏形态与裂纹死亡）表现同步 — a2 定位与计划（PREREG）

| 项 | 值 |
|---|---|
| Issue | Gitea #92（attempt a2，执行 lane `hephaestus-92-a2`；a1 已回收、旧候选作废） |
| 工作树 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\92-a2` |
| 分支 | `wt/92-a2`（本 lane 唯一写分支） |
| 计划基线 | `2302016`（本 lane 提交，rebase 到 main **a081604** 之上，epoch 10；rebaseline 链 a6b820f→de8a41c→89bf7d2→a081604） |
| 基线状态 | main 含 #84 的 20 个 src WIP（用户授权合入，**#84 未验收、票仍 open**）与 #82 的 `src/EtgMultiplayerBeholsterChildren.cs`（BUILD-OK） |
| 上游 | sisyphus（计划/签章/合入协调），minos（tests 签章），prometheus（原生执行，独占窗口） |
| 本 lane 边界 | 定位 + 计划 → 产品实现 + 离线测试 + 合规夹具规划；不部署、不启动游戏、不跑原生、不合并、不改票面、不联系他人 |
| 状态行 | `L92 | 观察器离线自证已交，候选待签章 | patchHash8 29ddb63b / 30,306 B / src+tests 3 文件(+1 docs) | 需要:minos 签章 | epoch_ack:24 | 阻塞:无（报后冻结）` |

> **基线声明（随证据保留）**：本计划基线含未验收的 #84 WIP（票仍 open）。若 #84 被判失败/回退，本计划中引用 `src/EtgMultiplayerBosses.cs`/`src/EtgMultiplayerMod.cs` 现状的行号需按当时 main 重新核对；产品改动只依赖 Dragun 原生组件与既有 0x70/0xAD/0xBB/0xAF 通道，不依赖 #84 的 Meduzi 专用分支。
>
> **候选身份口径**：本仓库构建不可按字节复现（同一源码两次构建 DLL 字节/sha256 不同）。候选身份只记录 **构建时刻 + HEAD + rsp sha256** 三元组；DLL sha256 只记为该次构建事实，不宣称可复现。

---

## 0. 冻结令与合规夹具（2026-10-25，立即生效）

> sisyphus 转达 Lead 全量冻结：**所有原生窗冻结**（含已排队的 GO），直到夹具合规门通过。现有 `tests/RealPlayBossPresentationDragun.cs` 的 `AIActor.Spawn` 直生成行（**原 `:301`、现值 `:313`**）**不合规**，不得作为 #92 原生证据，也不得据此判产品 PASS/FAIL 或开窗。
>
> 本 lane 立即停止任何原生计划/排期；产品实现与离线测试照常推进（不占窗）。原生证据必须改用 `tests/fixtures/boss-presentation-dragun-room/` 的合规路线（见 3.2.D），等 #86 route 基础设施落地后接入。

---

## 1. 定位（只读证据）

定位来源限定为：`decompiled/`（反编译运行时）+ 当前 main 的 `src/**` + 本票范围 + 只读 UnityPy 资源检查。未读取旧会话任务文档、旧计划、旧证据或旧候选分支。

### 1.1 触发与入场链（普通 DraGun，`isAdvanced=false`）

| 事实 | 证据 |
|---|---|
| 触发入口是房间里的 `BossTriggerZone`：玩家刚体进入 → `ObjectVisibilityManager.ChangeToVisibility(CURRENT)` → `GenericIntroDoer.TriggerSequence(enterer)` | `decompiled/BossTriggerZone.cs:33-59`（:53-54） |
| `GenericIntroDoer` 由房间注册 `ConfigureOnPlacement`（`room.Entered += PlayerEntered`），`TriggerType.PlayerEnteredRoom` 直接触发；`TriggerSequence` 只启动 `FrameDelayedTriggerSequence`（先做同房间其它 boss 的 `m_isRunning` 互斥检查） | `decompiled/GenericIntroDoer.cs:512-516,518-529,532-535,537-555` |
| 具体入场：`PlayerWalkedIn` 打开 `IntroDummy`、关 `TransitionDummy`、关本体 renderer、关 Neck/Wings/LeftArm/RightArm、`SealRoom`、启动 `RunEmbers` | `decompiled/DraGunIntroDoer.cs:44-66` |
| `RunEmbers` 从房间取 `DraGunRoomPlaceable`（`GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>()[0]`）并开关 `UseInvariantTime`，直到 `m_isFinished` | `decompiled/DraGunIntroDoer.cs:68-77` |
| `StartIntro` 把 `IntroDummy`/`TransitionDummy` 加入 animator 列表并跑 `DoIntro`：`intro` → 关 IntroDummy/开 TransitionDummy → `roar` → `idle` → `DraGunController.ModifyCamera(true)` → `m_isFinished` | `decompiled/DraGunIntroDoer.cs:79-103` |
| `EndIntro`：关两个 dummy、恢复本体 renderer 与四体、`aiAnimator.EndAnimation()`、`ModifyCamera(true)`、`BlockPitTiles(true)`、`HasDoneIntro=true` | `decompiled/DraGunIntroDoer.cs:105-120` |
| `BlockPitTiles` 遍历房间格把 `CellType.PIT` 的 `IsPlayerInaccessible` 写入 | `decompiled/DraGunController.cs:385-405` |

### 1.2 濒死（心脏形态）与裂纹死亡链

| 事实 | 证据 |
|---|---|
| 濒死转换 `ConvertToNearDeath`：`IsVulnerable=false`、`IsNearDeath=true`、**白闪** `Pixelator.FadeToColor(0.01f, white)`、`InterruptAndDisable`、清敌方弹幕、`PreventPausing=true`、**关全部 renderer**、head `OverrideDesiredPosition` 偏移、白色反向淡入 `FadeToColor(1f, white, reverse:true)`、切 `DragunTwo` 音乐、`TransitionDummy` `hit_react`→`roar`（期间 `ConvertToCrackton`）→`blank`、恢复 renderer、`minimumHealth=0`、收窄 `DamageableColliders` | `decompiled/DraGunController.cs:417-472`（:421 白闪、:437 关 renderer、:439 反向淡入、:443-464 dummy 三段、:451 裂纹转换、:467-469 血量/受击面） |
| 裂纹材质：`Start` 给子树每个 `tk2dSprite` 打开 `usesOverrideMaterial` 并按 `(collection, spriteId)` 绑定 `_CracksTex`；`ConvertToCrackton` 在 1.7 s 内抬 `_CharAmount`、再 0.7 s 抬 `_CrackAmount`，同时把 `RenderSettings.ambientLight` 与环境光插值到 (0.92,0.92,0.92)（`HandleAmbient`，2 s） | `decompiled/DragunCracktonMap.cs:15-34,36-40,42-58,60-85` |
| `PreGold()` 只被**高级枪龙**转换路径调用（`advancedDraGun.GetComponent<DragunCracktonMap>().PreGold()`）⇒ 不在本票普通路线 | `decompiled/DragunController.cs:515`；`decompiled/DragunCracktonMap.cs:87-98` |
| 死亡：`Start` 设 `ManualDeathHandling`、挂 `OnPreDeath`；`OnBossDeath` 关 behavior 并播 `Play_BOSS_dragun_thunder_01` | `decompiled/DraGunDeathController.cs:24-35,42-47` |
| 死亡演出：`heart_burst` 动画+`PlayVfx` → `FadeToColor(0.75f, white, reverse:true)` → 关 renderer、开 `DeathDummy`、播 `die`、`_CrackAmount` 1→250（3 s）→ `_CrackBaseColor`→white（3 s）+ `_CrackAmount` 250→50000（3 s）→ `FadeToColor(0.5f, white)` → `ModifyCamera(false)`、`BlockPitTiles(false)` → 骨屑 `SpawnBones` | `decompiled/DraGunDeathController.cs:78-118`（:88-94、:95、:99-107、:109-113）；`LerpCrackEmission/LerpCrackColor` :49-76 |
| 屏幕淡入的客户端权威是 `Pixelator.fade`（1=clear、0=全遮）与 `Pixelator.FadeColor`；`FadeToColor` 协程直接写这两个值 | `decompiled/Pixelator.cs:75,351-357,2651-2703`（shader 写入 :1926-1936） |

### 1.3 真实资源身份（只读 UnityPy 实读）

| 事实 | 证据 |
|---|---|
| 普通枪龙 prefab：`Assets/Data/Enemies/Bosses/DraGun.prefab`，`EnemyDatabase` 的 `myGuid=465da2bb086a4a88a803f79fe3a27677`；位于 bundle `EtG_Data/StreamingAssets/Assets/enemies_base_001` | UnityPy 实读（本会话）；同 bundle 另有 `DraGun_Knife`/`AdvancedDraGun`/`DraGun_Knife_Advanced` |
| 普通 `DraGun` 子树 **0 个 ParticleSystem**；`AIAnimator.OtherVFX` 四组池：`heart_burst`/`hand_poof_left`/`hand_poof_right`/`heart_heal`，四个 VFX prefab 均为**无子节点**的叶子（`Transform,MeshFilter,MeshRenderer,tk2dSprite,tk2dSpriteAnimator,SpriteAnimatorKiller[,InvariantSpriteAnimator]`） | UnityPy 实读（本会话） |
| `DraGunThirdEyeController` 只存在于 `AdvancedDraGun/GreenEye`（3 个 PS：`VFX_Gold_Dragun_Eye_Fire_Exhaust` + `_Interior` + `_Interior_rear`）⇒ **属 #93**，普通枪龙没有该组件、没有对应粒子根 | UnityPy 实读（本会话）；`decompiled/DraGunThirdEyeController.cs:29-61` |
| 第 5 层 Boss 房间原型 `DraGunRoom01`（`category=3`=BOSS）在 bundle `shared_auto_001`；层判定以 `AAA_BOSS_MANAGER.BossFloorData`（pathId 5974075702160152746）为准，5 层 Forge 组含 `05_Dragun` | UnityPy 实读（本会话；层映射由 #80 同读法给出）；枚举 `decompiled/PrototypeDungeonRoom.cs:10-21` |

### 1.4 客户端副本的实际承载（当前 main，HEAD 89bf7d2）

| 事实 | 证据 |
|---|---|
| 客户端复制体 = `Instantiate(真实 prefab)` 后按白名单保留 MonoBehaviour（`tk2dBaseSprite`/`PlayParticleSystemDuringBossIntro`/`AdditionalBraveLight`）；`ParticleSystem`/`ParticleSystemRenderer` 是 Component 不是 MonoBehaviour ⇒ 若 prefab 有粒子根，副本上**仍会激活**（普通 DraGun 没有粒子根，故本票不涉及） | `src/EtgMultiplayerMod.cs:2396-2510`（unwrap :2414-2433、Instantiate :2440、白名单激活 :2449-2451） |
| 0x70 boss 帧（通用，非 Gull 专属）：host 采样 `flags bit4 = actor.sprite.renderer.enabled`；client `actor.sprite.renderer.enabled = (flags&4)`，并写 outline/`HeightOffGround`/`color`/spriteOffset/`UpdateZDepth`/`localScale`/`DrawBossIntroActors`/`BossAnimSample` | host `src/EtgMultiplayerBosses.cs:200,229,232,234,244`；client `:462-506`；镜头/血条 :545-564 |
| 0x70 的 **Gull 专属**部分只有：入场替身 sprite（flags&16）、gun（flags&32）、`flags&9==9` 的入场相位、羽毛爆 | `src/EtgMultiplayerBosses.cs:592-612,793-851` |
| 客户端合成入场（对所有 boss）：`BeginClientBossIntro` 冻结 UI/暂停/镜头手动控制/`GameManager.IsBossIntro=true`，`EndClientBossIntro` 复原（不改时间轴） | `src/EtgMultiplayerBosses.cs:895-929,931-974` |
| 0xAD boss children 白名单含 `DraGunIntroDoer`（⇒ IntroDummy/TransitionDummy/DeathDummy/Neck/Wings/手臂/Head 等全部子 sprite 都进镜像），死亡流式视图要求 `DraGunDeathController + DragunCracktonMap`；材质写 `_CharAmount/_CrackAmount/_CracksTex/_CrackBaseColor` | `src/EtgMultiplayerBossChildren.cs:59-77`（:67、:73-77）、:291-314（含裂纹 collection/纹理）、:332-336、:526-553（:547 `renderer.enabled = shown`） |
| 0xBB 入场 VFX/粒子车道（Dragun 专用）：Header 20 / Record 64 / 每包 17 / MaxParts 255 / `KindSprite=0`/`KindParticle=1` | `src/EtgMultiplayerDragunIntroWire.cs:10-17,93-127`；采样/应用 `src/EtgMultiplayerDragunIntroSampler.cs:45+`、`...Visual.cs:157-199`；调用点 `src/EtgMultiplayerMod.cs:1634,1635,4637,4638,5970,6207` |
| 0xAF 死亡视图**已经**在客户端保存/写入/复原 `Pixelator.fade` 与 `FadeColor` | `src/EtgMultiplayerBossDeathView.cs:122-167` |
| 本体动画（clip/frame）由 0x10 姿态车道承载 | host `src/EtgMultiplayerMod.cs:3495-3576`；client `:4057-4146` |

**缺口事实（本 lane 选定路径）**：`grep -n "FadeToColor|ambientLight|customAmbient" src/**` 在 HEAD **0 命中**（`EtgMultiplayerBossDeathView` 只直写 `Pixelator.fade/FadeColor`，不调 `FadeToColor`，也不碰环境光）。因此普通枪龙 **N3 濒死转场的白闪**（`DraGunController.cs:421,439`）与 **环境光抬升**（`DragunCracktonMap.cs:42-58`）在客机不会发生：客机不闪白、房间保持原亮度。死亡段的两次白闪已由 0xAF 覆盖，不重复实现。

**同时确认的“非缺口”**（不得再声明为缺口）：`UNCOVERED(product-gap:client-boss-intro-gull-only)` 这一既有声明与 HEAD 不符——0x70 的 body/color/zoom/位置/血条对**所有** boss 都写（`Bosses.cs:462-506,545-564`），Gull 专属仅是入场替身 sprite+gun+羽毛；probe 之所以读到 `clientBodyFrames=0`，是因为它读的是 `EnemyState.visible`（姿态车道字段）而不是复制体的真实 renderer。

> **脚注（token 名沿用历史命名）**：`UNCOVERED(product-gap:client-boss-intro-gull-only)` 的 token 名沿用历史命名 `gull-only`；**实际语义 = 该 Boss 无专属客机入场通道、通用回放仅对 GatlingGull 生效**。
> **实测：现有两条客机入场通道**——Meduzi（`src/EtgMultiplayerBosses.cs:880-886` `TryStartClientMeduziIntro`，门槛 `MeduziIntroDoer`，调用点 `:598`）与 GatlingGull（`:199` bit3 仅 `gull != null` 置位、`:223-229` 只有 `gullAnimator` 填 `introSprite/introPosition/introHeight`、`:599` `(flags & 9) != 9` 早退）；**High Dragun 走第三条：0xBB 专属车道（§3.5）**。
> **更正**：若任何票/文档写「专属只有 Gorgun」，那是错的（专属入口是 **Meduzi**）；`grep -c Gorgun src/EtgMultiplayerBosses.cs` = **0**，Gorgun 在 `Bosses.cs` 无专属入口。

### 1.5 本 lane 选择与不做项

- **做**：
  - **P1（证据修正，tests-only）**：删除错挂 #93 的三眼断言；把 0x70 的“Gull 专属”事实修正；把三处基于该错误事实的 `UNOBSERVED` 改成**真实双端判据**（客户端读复制体真实 renderer/镜头，而不是 `EnemyState.visible`）。
  - **P2（产品缺口 G1）**：把**濒死转场的屏幕白闪与环境光**经既有 0xBB 车道补到客机（新增 `KindAmbient`/`KindFade` 两种记录，复用现有 0xBB 消息与 header，**不加新 opcode、Revision 仍为 139**），客户端按 `Pixelator.fade/FadeColor` + `RenderSettings.ambientLight` 重放并在视图销毁/清空时复原。
- **不做（诚实边界）**：
  - 三眼（`DraGunThirdEyeController`）：普通枪龙没有该组件/粒子根，属 #93（高级枪龙）。本 lane 不实现、不声明。
  - 原生音频（`Play_BOSS_dragun_thunder_01`、`SwitchToDragunTwo`）：现有 authored-audio 通道不捕获 `AkSoundEngine.PostEvent` 直发，票保持 open。
  - `BlockPitTiles` 的客户端等价（pit 阻挡属玩法态，不是表现）：只记录，不判。
  - 骨屑 `SpawnBones`（`SpawnManager` 直发 debris）：本 lane 不镜像，按 G2 记账（不冒充通过）。
  - Advanced 枪龙（`AdvancedDraGun*`、`PreGold`、`DraGunThirdEyeController`）：#93 范围，不外推。

---

## 2. N1–N5 × 六列矩阵（当前事实 / 本 lane 目标）

图例：**已有** = 现有通道已承载；**改** = 本 lane 要改；**未覆盖** = 已知缺口、本 lane 不处理（票仍 open）；**不回归** = 本 lane 不改、只验证没坏；**N/A** = 原生该阶段没有该内容（给依据）。

### 2.1 `boss-presentation/dragun-normal`

| 阶段 | 本体动画 | 子对象/dummy | 粒子/材质 | 光照/屏幕 | 镜头/UI | 音频/音乐 |
|---|---|---|---|---|---|---|
| **N1 入场** | 已有：0x10 姿态；不回归 | 已有：0xAD 镜像 IntroDummy/TransitionDummy 与四体（`BossChildren.cs:291-314,526-553`）；不回归 | 已有：0xBB 承载 `hand_poof_*`/`heart_burst`（`DraGunIntroWire.cs:14-17`）；不回归 | N/A：原生入场不改环境光/不做屏幕淡入（`DraGunIntroDoer.cs:44-66,79-120` 无 FadeToColor/ambient 写入） | 已有：0x70 zoom/相位 + `BeginClientBossIntro`（`Bosses.cs:545-564,895-929`）；不回归 | 未覆盖：`Play_UI_boss_intro_01`/Boss Theme 直发（G2） |
| **N2 战斗** | 已有：0x10；不回归 | 已有：0xAD（含 Head 跟随由子 sprite offset 体现）；不回归 | 已有：0xBB；材质 `_CrackAmount` 由 0xAD 写；不回归 | N/A：战斗段无屏幕效果 | 已有：0x70 血条/zoom；不回归 | 未覆盖：战斗直发音效（G2） |
| **N3 濒死转换** | 已有：0x10 播放 `hit_react/roar/blank` 由 0xAD+0x10 体现；不回归 | 已有：0xAD 的 TransitionDummy shown/spriteId + 材质 | 已有：0xAD 的 `_CharAmount/_CrackAmount/_CracksTex`（`BossChildren.cs:332-336,526-553`）；不回归 | **改（G1）**：白闪 `FadeToColor(0.01f/1f, white)` + 环境光抬升（`DraGunController.cs:421,439`；`DragunCracktonMap.cs:42-58`）经 0xBB 新增 `KindFade`/`KindAmbient` 补到客机 | 已有：0x70；不回归 | 已有：`SwitchToDragunTwo` 未捕获（G2） |
| **N4 裂纹死亡** | 已有：0x10；不回归 | 已有：0xAD 的 DeathDummy `die` + shown | 已有：0xAD 的 crack 斜坡（`_CrackAmount` 250/50000、`_CrackBaseColor`→white）+ 0xBB 的 `heart_burst` | 已有：0xAF 死亡视图写 `Pixelator.fade/FadeColor`（`BossDeathView.cs:122-167`）；**不重复** | 已有：0xAF/0x70 镜头复位；不回归 | 未覆盖：`Play_BOSS_dragun_thunder_01`（G2）；骨屑 `SpawnBones` 未覆盖（G2） |
| **N5 退场/退役** | 已有：退役清理；不回归 | 已有：`DropBossChildren`/`ClearBossChildren` 销毁副本（`BossChildren.cs:607-638`，调用点 `Bosses.cs:1026`）；不回归 | 已有：0xBB dispose/clear（`EtgMultiplayerMod.cs:4637,4638`）；**改**：G1 新增的屏幕状态也在此复原 | **改（G1）**：视图销毁时复原 `Pixelator.fade/FadeColor` 与 `RenderSettings.ambientLight`（防残留） | 已有：`EndClientBossIntro`；不回归 | 未覆盖：无 |

### 2.2 `boss-presentation/dragun-near-death`（心脏形态）

| 阶段 | 本体动画 | 子对象/dummy | 粒子/材质 | 光照/屏幕 | 镜头/UI | 音频/音乐 |
|---|---|---|---|---|---|---|
| **N1 进入濒死** | 已有：0x10（`hit_react→roar→blank`）；不回归 | 已有：0xAD（TransitionDummy 三段 shown/spriteId） | 已有：0xAD 裂纹材质；已有：0xBB 池 VFX | **改（G1）**：同 2.1 N3 的白闪 + 环境光 | 已有：0x70；不回归 | 未覆盖：G2 |
| **N2 心脏形态战斗（Weak 窗）** | 已有：0x10；不回归 | 已有：0xAD；不回归 | 已有：0xAD（crack 保持 1）；不回归 | N/A：Weak 窗内无新屏幕效果 | 已有：0x70；不回归 | 未覆盖：G2 |
| **N3 濒死→可击杀** | 已有：0x10/0xAD；不回归 | 已有：0xAD；不回归 | 已有：0xAD；不回归 | N/A | 已有：0x70；不回归 | 未覆盖：G2 |
| **N4 裂纹死亡** | 同 2.1 N4 | 同 2.1 N4 | 同 2.1 N4 | 已有：0xAF；不重复 | 已有：0xAF/0x70 | 未覆盖：G2 + 骨屑 |
| **N5 退场/退役** | 同 2.1 N5（含 G1 复原） | 同 2.1 N5 | 同 2.1 N5 | **改（G1）**：复原 | 已有 | 未覆盖：无 |

> 矩阵中“未覆盖”格不因本 lane 改动变绿；G2（原生直发音频/骨屑）需另立路径或由 sisyphus 裁定范围。

---

## 3. 计划（六项）

### 3.1 允许路径（Allowed paths）

1. `docs/current/issue92-dragun-prereg.md`（本文件）。
2. 产品：`src/EtgMultiplayerDragunIntroWire.cs`（新增两种 kind）、`src/EtgMultiplayerDragunIntroCapture.cs`（采样屏幕状态）、`src/EtgMultiplayerDragunIntroSampler.cs`（采集主机 `Pixelator`/`RenderSettings` 状态）、`src/EtgMultiplayerDragunIntroVisual.cs`（客户端重放+复原）、`src/EtgMultiplayerDragunIntroTransport.cs`（视图生命周期挂钩）。
3. 离线测试：`tests/DragunIntroWireTests.cs`（新增 kind 编解码/拒绝用例）、`tests/DragunIntroSamplerVisualTests.cs`（stub `Pixelator`/`RenderSettings` 的重放与复原）、`tests/test_dragun_intro_wire.ps1`/`tests/test_dragun_intro_sampler_visual.ps1`（运行入口，如需扩展）。
4. 探针（tests-only，需 minos 签章）：`tests/RealPlayBossPresentationDragun.cs`（§4 三处改动 + 双端 IntroDummy 判据）。
5. **合规夹具（规划；等 #86 route 基础设施，本轮不落盘）**：`tests/fixtures/boss-presentation-dragun-room/**`。
6. 不写：`src/EtgMultiplayerBosses.cs`、`src/EtgMultiplayerBossChildren.cs`、`src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerProtocol.cs`、`src/EtgMultiplayerBossDeathView.cs`、`src/EtgMultiplayerDragunBridge.cs`、`tests/RealPlayBossRoomEntry.cs`、`tests/RealPlayBossPresentationFixture.cs`、`tests/run_real_play_probe.ps1`、共享 runner/夹具、主树任何文件、他人分支、Gitea 票。

### 3.2 write_files（逐文件改动点）

**A. `src/EtgMultiplayerDragunIntroWire.cs`（新增两种记录，0xBB 不变）**

- 常量：`KindAmbient = 2`、`KindFade = 3`（保留 `KindSprite=0`/`KindParticle=1` 语义与偏移）。
- `KindAmbient` 记录：**`X,Y,Z` = 主机 `RenderSettings.ambientLight` 的 R/G/B 原值（float，不做量化）**；**`Angle` = `usesCustomAmbient`（0/1）**；`ScaleX/ScaleY/SpriteScaleX/SpriteScaleY/Height` = 0；`Sprite = 0`；`Collection=1`（满足现有非零校验）；记录内 byte 段 `R,G,B,A` **全 0**，`Valid` 不检查这四个 byte（量化会改线格式，明确不做）。
- `KindFade` 记录：`X` = `Pixelator.fade`（0..1）；`Y,Z,Angle` = `Pixelator.FadeColor` 的 RGB；**`ScaleX` = `FadeColor.a`（允许非 0，不清零）**；`ScaleY/SpriteScaleX/SpriteScaleY/Height` = 0；`Sprite = 0`；`Collection=1`；byte 段 `R,G,B,A=0`。
- `Valid()`：kind 白名单扩到 0..3；screen 类（2/3）**保留 `Sprite==0` 与 `Height(at+44)==0`**，**仅跳过粒子专属的 `SpriteScaleX>=0`**；`KindAmbient` 额外要求 `ScaleX(at+28)==0` 且 `ScaleY(at+32)==0`；`KindFade` 额外要求 `ScaleY(at+32)==0`、`SpriteScaleX(at+36)==0`、`SpriteScaleY(at+40)==0`（`ScaleX` 留给 `FadeColor.a`）；12..44 的 float 全须 finite、52..60 对非粒子记录必须全 0；`Finite`、`Collection!=0`、`Id` 唯一性照旧。
- `Assembler.Accept()`：照现有偏移解析 2/3 的字段（不复用 `Age/Seed`）。
- 约束：`MaxParts=255`、`PerPacket=17`、`RecordSize=64`、Header 20 字节 **全部不变**；`WireProtocol.Revision` 仍 139。

**B. `src/EtgMultiplayerDragunIntroSampler.cs`（主机侧采样）**

- `Sample(...)` 增加两个固定 id 记录（`KindAmbient`、`KindFade`），只在**濒死窗口**发送：仅当捕获的 actor 仍是玩家当前房间的 boss 且 `DraGunController.IsNearDeath || IsTransitioning`（或 `m_transitionDummy` 正在播 `roar`/`hit_react`）时附加；离开窗口不再送（避免覆盖 0xAF 死亡淡入与其它屏幕效果）。
- 读值：`Pixelator.HasInstance ? Pixelator.Instance.fade : -1`、`Pixelator.Instance.FadeColor`、`RenderSettings.ambientLight`、房间 `area.runtimePrototypeData.usesCustomAmbient`；任何异常 → 该帧只送能读到的记录。
- 有界诊断：每捕获对象最多 3 条 `DRAGUN-SCREEN sent fade=... ambient=...`（不打每帧）。

**C. `src/EtgMultiplayerDragunIntroVisual.cs`（客机重放与复原）**

- `ApplyAmbient(color, customAmbient)`：首次应用前保存 `RenderSettings.ambientLight`（每视图一份）；之后写 `RenderSettings.ambientLight = color`。
- `ApplyFade(fade, color)`：首次应用前保存 `Pixelator.Instance.fade` 与 `FadeColor`；之后写 `Pixelator.Instance.fade = fade`、`FadeColor = color`（正是 `Pixelator.cs:1926-1936` 读取的字段，等价于原生 `FadeToColor` 的逐帧结果）。
- 复原：`DisposeDragunIntroView`/`ClearDragunIntroStreams` 路径上把保存值写回（幂等、只复原本视图写过的值）。**让路范围收窄**：检测到 0xAF 死亡视图存在时**只对 `Pixelator.fade`/`FadeColor` 让路**（0xAF 拥有这两个值），**`RenderSettings.ambientLight` 照写**（0xAF 不碰全局环境光，已核实）；让路期间不写 fade、不同步释放 ambient 的保存值。
- 不新增 MonoBehaviour、不改共享文件。

**D. 合规夹具（只规划；等 #86 route 落地后接入）**

- **不合规现状（禁止再用）**：`tests/RealPlayBossPresentationDragun.cs` 的 `AIActor.Spawn` 直生成行（**原 `:301`、现值 `:313`**；本 lane 不改该行）绕开“电梯直达 → 双端集合 → 真实 Boss 门”，自冻结令起不得作为 #92 证据（改为新夹具驱动）。
- **目标夹具**：`tests/fixtures/boss-presentation-dragun-room/`，必须由 `tests/fixtures/boss-presentation-template/new_fixture.ps1` 生成（唯一合规范例 `tests/fixtures/boss-presentation-gorgun-room/`）：
  `new_fixture.ps1 -BossSlug dragun -Issue 92 -BossGuid 465da2bb086a4a88a803f79fe3a27677 -TargetFloor 5 -ExpectedRoomName DraGunRoom01 -BossType Dragun -ObservationSeconds 180`
  ⇒ `testId=boss-presentation-dragun-room`、`mode=native-elevator-direct-boss-room`、`bossType=Dragun`、`targetFloor=5`、`expectedRoom.name=DraGunRoom01`。
- **参数证据**：`BossGuid=465da2bb086a4a88a803f79fe3a27677` = `Assets/Data/Enemies/Bosses/DraGun.prefab` 的 `EnemyDatabase.myGuid`（UnityPy 实读）；`DraGunRoom01` = `shared_auto_001` 内的 `PrototypeDungeonRoom`（`category=3`=BOSS，`decompiled/PrototypeDungeonRoom.cs:10-21`）；**层判定以 `AAA_BOSS_MANAGER.BossFloorData`（pathId 5974075702160152746）为准**，5 层 Forge 组含 `05_Dragun`（`BossTable_XX` 前缀不是层号）；`ObservationSeconds=180` 覆盖入场 + 战斗 + 濒死 + 死亡 + 退场。
- **合规 7 条映射**：
  - (a) 独立具名目录 + 模板生成；`issue-registration.md` 含精确 `test_id`。
  - (b) `fixture.json` `mode=native-elevator-direct-boss-room`；生成的 `run.ps1` 强制该 mode，preview 固定 `transport=descend:warp-elevator`、`floorProgressionSwitches=(none)`、`normal-room-combat=false`、`characterAttack=unchanged`；不传 `-FloorProgression`。
  - (c) 路径：原生电梯直达第 5 层 → A/B 电梯口集合（`RealPlayBossRoomEntry.Gather`）→ 真实 Boss 门；不 Spawn、不 WarpToPoint、不 Teleport、不清普通房、不打小怪、不跑 RunFloorProgression、不 pin。
  - (d) 共享驱动保留原角色持枪/瞄准/移动/原生扳机与弹道伤害；observer 只加表现证据。
  - (e) observer 默认 `INCOMPLETE`；到达/击杀/exit 0 都不算通过；同一时刻只跑一个窗。
  - (f) 双端 `roomEntry` 收据：`roomName==DraGunRoom01`、`bossGuid==465da2…`、`normalRoomsCleared==0`、`pinUsed==false`、`forbidden==none`。
  - (g) 双端收据同一目录（direct-first + layout preflight）。
- **driverFiles 静态扫描（自判 NONCOMPLIANT）**：新夹具 driver 与 `run.ps1` 出现 `AIActor.Spawn`/`WarpToPoint`/`Teleport`/`DirectSpawn`/`goto` 立即标 `INVALID(fixture-noncompliant)`，不得开窗。
- **route 不确定性**：默认 seed 在第 5 层是否选到 `DraGunRoom01` 未知（#86 决定）；若 #86 判定不可达，按 `NEEDS_NATIVE`/`UNCOVERED(route:dragun-normal-floor5)` 记账，不硬造、不改成直接 Spawn。

### 3.3 watch_files（只读监视，不改）

- `src/EtgMultiplayerBosses.cs`：`200,229,232,234,244`（host 0x70 采样）、`462-506`（client 通用应用）、`545-564`（zoom/血条）、`592-612,793-851`（Gull 专属）、`895-929,931-974`（合成入场）。
- `src/EtgMultiplayerBossChildren.cs`：`59-77`（白名单闸门）、`291-314`（集合/裂纹纹理）、`332-336`（材质四属性）、`526-553`（client 应用）。
- `src/EtgMultiplayerBossDeathView.cs:122-167`：0xAF 死亡淡入的保存/写入/复原（**只读；G1 必须让位**）。
- `src/EtgMultiplayerMod.cs`：`1634,1635,4637,4638,5970,6207`（0xBB 调用/分发/校验）、`2396-2510`（复制体）、`3495-3576,4057-4146`（0x10 姿态车道）。
- `src/EtgMultiplayerProtocol.cs:563`（Revision=139 不变）、`src/EtgMultiplayerDragunBridge.cs`（kind=7 环境态，只读）。
- `tests/run_real_play_probe.ps1`、`tests/RealPlayProbe.cs`、`tests/RealPlayBossPresentationFixture.cs`、`tests/RealPlayBossRoomEntry.cs`、`tests/fixtures/boss-presentation-template/**`、`tests/fixtures/boss-presentation-gorgun-room/**`：共享 runner/夹具与唯一合规范例，只读。
- `tests/RealPlayBossPresentationDragun.cs`：本 lane 的 tests-only 改动对象（见 §4），改动前先报清单给 sisyphus。
- `decompiled/DraGunIntroDoer.cs`、`decompiled/DraGunController.cs`、`decompiled/DraGunDeathController.cs`、`decompiled/DragunCracktonMap.cs`、`decompiled/GenericIntroDoer.cs`、`decompiled/Pixelator.cs`：身份证据，只读。
- main HEAD 由 sisyphus 推进时重新对齐（fetch + ff/rebase 按令），并复查上述落点行号。

### 3.4 验收映射（每个单元格如何被证明）

| 验收单元 | 证明方式（离线/原生） | 失败判据 |
|---|---|---|
| 合规门（先于任何产品判定） | 原生：新夹具 `boss-presentation-dragun-room` 的 a–g 全满足；driverFiles 静态扫描无绕过词；双端同一目录收据 | 任一不满足 ⇒ `INVALID(fixture-noncompliant)`，不得判产品 PASS/FAIL、不得开窗 |
| `dragun-normal` N1：IntroDummy 双端一致 | 原生：A 端 `IntroDummy.spriteId`/active 采样集合 ⊇ B 端复制体 `IntroDummy.spriteId`/shown 集合（同一 intro 窗口），两边集合非空且 B 端至少 2 个不同 spriteId | B 端集合空或含 A 端没有的 id ⇒ 单元格失败 |
| `dragun-normal` N1：0x70 本体隐藏/镜头 | 原生：intro 窗口内 B 端复制体 renderer 有 off 帧、B 端 `MainCameraController.OverrideZoomScale` 落到 0.75±0.05；与 A 端同窗同值 | B 端无 off 帧或 zoom 未落位 ⇒ 失败 |
| `dragun-normal` N2：战斗本体保持 | 原生：B 端复制体 renderer on 帧 > 0；0xAD parts > 0 | 恒 off ⇒ 失败 |
| `dragun-normal/near-death` N3：白闪 + 环境光（G1） | 离线：`DragunIntroWireTests` 编解码/拒绝 + `DragunIntroSamplerVisualTests` 的 stub 重放/复原；原生：濒死窗口内 B 端 `Pixelator.fade` 最小值 < 0.9 且之后回到 1，`RenderSettings.ambientLight.r` 相对窗口前抬升 > 0.1 | B 端 fade 恒定或环境光不变 ⇒ 失败（G1 未生效） |
| `dragun-near-death` N1：进入濒死 | 原生：A 端 `IsNearDeath`/transition 采样存在；B 端 crack `_CrackAmount` ≥ 0.5（0xAD） | B 端 crack < 0.5 ⇒ 失败 |
| `dragun-normal/near-death` N4：裂纹死亡 | 原生：A 端 `DeathDummy` `die` + crack 斜坡；B 端 crack ≥ 0.5、DeathDummy shown、0xAF 死亡视图出现且 fade 被压暗 | B 端无 crack 或无 fade ⇒ 失败 |
| `dragun-normal/near-death` N5：退场复原 | 原生：B 端视图销毁后 `Pixelator.fade == 1`、`ambientLight` 回到窗口前值（±0.02）、无残留 staging | 残留 ⇒ 失败 |
| 不回归（0xBB sprite/particle、0xAD children、0xAF 死亡、0x70） | 离线：既有 `test_dragun_intro_*`/`DragunBridgeTests`/`BossChildrenWireTests` 全绿；原生：N1/N2 既有格保持 | 任一既有格转红 ⇒ 回退 G1 |
| 依赖/线格式 | 离线：`DragunIntroWireTests` 覆盖新 kind 的合法/越界/乱序；Revision=139 不变；RecordSize/PerPacket/MaxParts 不变 | 编译或单测失败 ⇒ 停止 |

> 旧 `tests/RealPlayBossPresentationDragun.cs` 的 a1 收据（含 `bpDrClientIntroParticleMax` 判据）按本 PREREG §4 作废，不计入本表。

### 3.5 原生豁免（Native exemption）

**否，不申请豁免。** 理由：

1. 这是玩家可见的同步表现（入场 dummy 序列、濒死白闪/环境光、裂纹死亡），必须在真第 5 层标准路线 2 人局按 N1–N5 与主机对照；离线只能证明线格式/重放逻辑，不能证明画面一致。
2. 本 lane 按上游分工只做产品 + 离线测试 + 合规夹具规划；主线编译由 sisyphus，原生由 prometheus 独占窗口执行。当前全量原生冻结，本 lane 不排期、不开窗。
3. Dragun 是第 5 层标准电梯 Boss，合规路线存在（`DraGunRoom01` 已在资源中确认）；因此不按 `UNCOVERED(route:*)` 记账，只等 #86 route 基础设施 + 冻结解除。

### 3.6 依赖自检（含 base/fork 与共享注册点）

| 检查项 | 结论 | 证据/说明 |
|---|---|---|
| 新 opcode / wire Revision | 无 | 复用 0xBB（`DragunIntroWire.Message=0xBB`），只加 `KindAmbient/KindFade`；`EtgMultiplayerProtocol.cs:563` Revision=139 不变 |
| 0xBB 布局/上限 | 不变 | Header 20 / Record 64 / PerPacket 17 / MaxParts 255（`DragunIntroWire.cs:14`）；每帧只多 2 条记录 |
| 共享注册点 | 不改 | `EtgMultiplayerMod.cs:5970` 分发与 `:6207` 校验走 `DragunIntroWire.Valid/Assembler`，不改签名；不加新消息号 |
| 共享文件 | 不写 Bosses/BossChildren/Mod/Protocol/BossDeathView/DragunBridge | 避免 #93（Mod.cs）与 #82（BossChildren）冲突；0xAF 让位只读判断 |
| 共享 runner/夹具 | 不改 `run_real_play_probe.ps1`/`RealPlayProbe.cs`/`RealPlayBossPresentationFixture.cs`/`RealPlayBossRoomEntry.cs` | 新夹具只由模板生成；待 #86 route 接入 |
| base/fork 关系 | 本 lane 从 main `89bf7d2`（ff-only，含 #84 WIP + #82）切出，无提交 | HEAD=base=89bf7d2，仅工作树改动 |
| 测试入口 | `test_dragun_intro_wire.ps1`、`test_dragun_intro_sampler_visual.ps1`、`test_dragun_intro_transport.ps1`、`test_dragun_intro_resources.ps1`、`test_dragun_bridge.ps1` | 离线可跑；不依赖游戏 |
| 编译入口 | 本 lane 不常驻编译；提审前按 sisyphus 令跑 G1'（独立 gate worktree + `-BuildOnly`） | `build_and_run.ps1` 绑定脚本父目录=游戏根；工作树不能直接编译 |
| 合规夹具依赖 | **#86 route 基础设施未落地** | 默认 seed 第 5 层是否 `DraGunRoom01` 未知；不可达则 `UNCOVERED(route:dragun-normal-floor5)` |
| 不确定性 1：`Pixelator` 字段可写性 | `fade`/`FadeColor` 是 public 字段/属性（`Pixelator.cs:75,351-357`），`OnRenderImage` 每帧按 `fade` 写 shader（:1926-1936） | 若写字段不生效（被协程覆盖），改为只在无 `m_fadeLocked` 时写并记录；不通过则回退到「只同步环境光」并在回执声明半覆盖 |
| 不确定性 2：与 0xAF 死亡视图冲突 | 0xAF 同一时刻也在写 `fade/FadeColor`，两者若同时写会打架 | G1 只在 `DraGunController.IsNearDeath/IsTransitioning` 的濒死窗口发；client 检测到 0xAF 视图存在即不写、只释放 |
| 不确定性 3：20 Hz 采样白闪 | 0.01 s 的瞬时白闪在 20 Hz 采样下可能只被采到 1 帧 | 判据只要求「B 端 fade 最小 < 0.9 且回到 1」，不要求逐帧复刻；原生若首帧被跳过，改由 host 侧事件化（沿用 `KindFade` 记录，不加消息） |
| 不确定性 4：环境光 8 位量化 | (0.92,0.92,0.92) 在 8 位下 1/255≈0.004，肉眼无差 | 原生判据用 > 0.1 的抬升幅度，不受量化影响 |
| 不确定性 5：房间 `usesCustomAmbient` | `HandleAmbient` 同时写 `runtimePrototypeData`（`DragunCracktonMap.cs:52-54`） | G1 只镜像全局 `RenderSettings.ambientLight`；房间自定义环境光作为已知半覆盖写入回执（不声明满覆盖） |

---

### 3.5 客机入场回放入口自证（**B 类：本 Boss 有专属实现**）

Lead 裁定：所有 Boss 票必须在 PREREG 就近判据表写清「客机入场回放入口」，二选一（A 通用 Gull-only / B 专属实现）。**本票为 B**，自证如下（全部来自 grep，不猜）。

**先证 0x70 通用回放只对 GatlingGull 成立**（`src/EtgMultiplayerBosses.cs`）；另有 **Meduzi 专属入口** `TryStartClientMeduziIntro`（`:880-886`，门槛 `MeduziIntroDoer`，调用点 `:598`），与本票无关：

| 行号 | 摘录 | 含义 |
| --- | --- | --- |
| `:195` | `: gull != null && (bool)GullIntroRunning.GetValue(gull);` | 入场「正在播」判定只在拿到 Gull 组件时成立 |
| `:200` | `\| (actor.sprite.renderer.enabled ? 4 : 0) \| (gull != null ? 8 : 0));` | flags **bit3（8）只在 `gull != null` 置位** |
| `:223-229` | `if (gull != null && gull.gullAnimator != null) { … frame.introSprite = sprite.spriteId; frame.introPosition = …; frame.introHeight = …; }` | `introSprite/introPosition/introHeight` **只有 Gull 才填** |
| `:599` | `if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }` | 客机入场回放**要求 bit0+bit3 同时置位**（Gull 专属） |
| `:802` | 同名 `(frame.flags & 9) != 9` 早退 | phase 映射同属 Gull 专属 |

⇒ 走 0x70 通用路径的 Boss，客机入场段**没有素材**（这正是 A 类票要记 `UNCOVERED(product-gap:client-boss-intro-gull-only)` 的原因）。

**本 Boss（High Dragun）有自己的客机入场实现：独立 0xBB 车道，不走 0x70 flags 分支**：

| 文件:行号 | 摘录 | 作用 |
| --- | --- | --- |
| `src/EtgMultiplayerDragunIntroWire.cs:10` | `public const byte Message = 0xBB;` | 专属消息（与 `Bosses.cs` 的 0x70 flags bit3 无关） |
| `src/EtgMultiplayerDragunIntroWire.cs:24,26` | `KindAmbient = 2, KindFade = 3` / `ScreenAmbientId = 1, ScreenFadeId = 2` | 入场/濒死的精灵、粒子与屏幕记录 |
| `src/EtgMultiplayerDragunIntroWire.cs:120-141` | kind 白名单 + 按 kind 的保留位校验 | 0xBB 记录的合法性 |
| `src/EtgMultiplayerDragunIntroCapture.cs:108` | `DragunIntroWire.Part[] screen = capture.sampler.SampleScreen(capture.actor);` | 主机侧采集 IntrDummy/TransitionDummy/DeathDummy 与屏幕状态 |
| `src/EtgMultiplayerDragunIntroTransport.cs:158` | `stream.View.YieldToDeathView = delegate { return bossDeathView != null; };` | 客机重放让路 0xAF |
| `src/EtgMultiplayerDragunIntroVisual.cs:90,96` | `ApplyScreenAmbient(part); … ApplyScreenFade(part);` | 客机应用环境光/淡入 |
| `src/EtgMultiplayerDragunIntroVisual.cs:116-117,155-162` | `RestoreScreenAmbient/RestoreScreenFade` | 记录消失或 dispose 时复原 |
| `src/EtgMultiplayerWorld.cs:343` | `\|\| type == DragunIntroWire.Message` | 世界层把 0xBB 路由到 DragunIntro 车道的客机重放 |

**结论（B）**：High Dragun 的客机入场由上述 `DragunIntroWire/Capture/Transport/Visual` 四个文件实现的 **0xBB 专属车道**回放，**不依赖** `Bosses.cs` 的 `gull != null` 分支；因此本票窗判据**不**记 `UNCOVERED(product-gap:client-boss-intro-gull-only)`，入场段可按 0xBB 收据判读。**本自证交 minos 核。**

---
## 4. 三处断言改动（改前/改后判据差异 + 为什么不是放宽）

### 4.1 删除三眼断言（`tests/RealPlayBossPresentationDragun.cs:1450-1451`）

- **改前**：`BpDrCheck("clientIntro", bpDrClientIntroParticleMax > 0, "the authored ThirdEye particle roots reached the client")`。
- **改后**：删除该 `BpDrCheck`；`bpDrClientIntroParticleMax` 读数保留为诊断单元 `thirdEyeParticleMax`（与代码单元名一致），注释写明「普通 DraGun prefab 全子树 0 个 ParticleSystem，`DraGunThirdEyeController` 只在 `AdvancedDraGun/GreenEye`，三眼属 #93」。
- **为什么不是放宽**：该断言在普通枪龙**恒不可能成立**（资源实读：`DraGun` 全子树 0 个 ParticleSystem；三眼组件只在 `AdvancedDraGun`）。保留它等于把 #93 的范围错挂到 #92，并把一个天生不可满足的条件当成必过项——删掉它是**修正错挂**，不是降低阈值。本票真正需要收敛的表现项（入场 dummy、裂纹材质、0x70 本体/镜头）在 §4.2/§4.3 反而被加强。

### 4.2 新增双端 IntroDummy 一致性断言（替代原「单端存在性」）

- **改前**：`clientIntro` 只有单端存在性（`streams>0`、`partsMax>0`、`visibleMax>0`、`childrenMax>0`），没有任何「B 端所示 == A 端所示」的判据。
- **改后**（两边各采一份，交给收据比对/离线 checker）：
  - A 端：intro 窗口内每帧读 `actor.transform.Find("IntroDummy")` 的 `tk2dBaseSprite.spriteId` 与 renderer.enabled，输出 `introDummyIds`（去重升序）与 `introDummyOnFrames`。
  - B 端：同窗口读**产品 0xAD child view** 中 `path` 含 `IntroDummy` 那条的 `sprite.spriteId`（0xAD 才是产品对复制体的真实写入面；复制体可能没有 AIActor，`transform.Find` 在有/无 actor 两种窗口表现不一致），输出 `clientIntroDummyIds` 与 `clientIntroDummyOnFrames`；本体 renderer 状态另读复制体 `BpDrBodyOn`。
  - 判据：两边集合非空；`clientIntroDummyIds ⊆ introDummyIds`；B 端至少 2 个不同 `spriteId`（证明是动画序列而非冻结帧）；B 端 on 帧 > 0 且 A 端 dummy 关闭后 B 端也关闭。
- **为什么不是放宽**：判据从「单端有没有东西」变成「**双端逐值包含 + 序列性 + 起止同步**」——更严格。原判据在 B 端冻结时也能通过，新判据不能。

### 4.3 修正 0x70 的 Gull-only 事实描述，并把三处 `UNOBSERVED` 改成真实判据

- **改前**（`:1452-1458` 及 `:1505-1507`、`:1568-1570`）：注释声称「0x70（running/body/zoom）只对 Gull 入场重放（`src/EtgMultiplayerBosses.cs:199-233`）」，并把 `clientIntro`/`clientCombat`/`clientNearDeath` 的 0x70 本体位都记成 `UNOBSERVED(UNCOVERED(product-gap:client-boss-intro-gull-only))`。
- **改后**：注释改成与 HEAD 一致——0x70 的 body 位/颜色/zoom/位置/血条对**所有** boss 都写（host `Bosses.cs:200,229-244`；client `:462-506,545-564`），Gull 专属只有入场替身 sprite/gun/羽毛（`:592-612,793-851`）；三处 `UNOBSERVED` 改为真实检查：
  - `clientIntro`：B 端复制体 renderer 在 intro 窗口有 off 帧（`>0`）且 B 端 zoom 落到 0.75±0.05；
  - `clientCombat`：B 端复制体 renderer on 帧 `>0`；
  - `clientNearDeath`：B 端复制体 renderer off 帧 `>0`（与 A 端 `ToggleRenderers(false)` 对齐）。
  - `row.body` 在 B 端改为读 `BpDrBodyOn(bpDrReplica)`（真实 renderer）；`EnemyState.visible` 保留为独立诊断单元 `entryVisible`。
- **为什么不是放宽**：**这是收紧**——三格从「不可观测/声称产品缺口」变成「可观测且必须成立的镜像判据」；同时删掉了一条与 HEAD 不符的产品缺口声明，避免用假缺口掩盖真实通过。
- **为什么不是事实性放宽**：原文引用的 `Bosses.cs:199-233` 与 HEAD 不符（那是 host 采样段，不是「仅 Gull」的应用段），属事实性修正，不涉及任何阈值。

---

## 5. 实施步骤（顺序固定）

1. **停止原生计划/排期**：全量冻结期间不开窗、不跑 prometheus。
2. 本 PREREG 先过 sisyphus 格式门。
3. 实现 P2（0xBB 两种记录 + 采样 + 重放/复原）与 P1（probe 三处改动 + 双端 IntroDummy 判据）；补离线测试。
4. 跑离线门：`test_dragun_intro_wire.ps1`、`test_dragun_intro_sampler_visual.ps1`、`test_dragun_intro_transport.ps1`、`test_dragun_intro_resources.ps1`、`test_dragun_bridge.ps1`。
5. 自检 + 单提交（`refs #92`），按 sisyphus 令跑 **G1' 合并前编译门**（独立 gate worktree + `-BuildOnly`），回报 `BUILD_EXIT`/`error CS`/warning/DLL sha+bytes/src 文件数，再 `git worktree remove --force` + prune。
6. `patchHash` 用 **merge-base 口径**：`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests | sha256`，只含本 lane 那条提交的 delta；报 sisyphus → minos 签章 → prometheus（解冻后、合规夹具落地后）跑原生。
7. 原生后按 N1–N5 收据复核；清理 `build/` 临时产物（`local/` 只用 `tools/prune_local.ps1`）；回执 `LANE_IDLE`。

## 6. 失败/回退

- 离线红线：先修产品/测试，不通过不放候选。
- G1' 编译失败：按 sisyphus 回传错误行修到 0 error；不改主线。
- 原生夹具不合规：立即 `INVALID(fixture-noncompliant)`，不开窗、不判产品失败。
- #86 route 不可达：记 `UNCOVERED(route:dragun-normal-floor5)`/`NEEDS_NATIVE`，不改成直接 Spawn、不 pin。
- G1 若与 0xAF 冲突或写字段不生效：按 3.6 不确定性 1/2 回退到「只同步环境光」，并在回执如实声明半覆盖；不得以「看起来差不多」收票。
- 若 #84 被回退：按当时 main 重新核对 `Bosses.cs`/`Mod.cs` 行号；产品改动只依赖 Dragun 组件与 0xBB，预期可移植。

## 7. 证据与清理

- 入库：本计划、产品 diff、离线测试与运行回执、G1' 编译身份（构建时刻+HEAD+rsp sha256）、合规夹具的原生收据（prometheus 产出）。
- 不入库：DLL/临时构建目录/本地日志/截图原始大文件/反编译代码。
- 本 lane 临时产物在 `build/` 与 gate worktree，按令清理；`local/` 只用 `tools/prune_local.ps1`。

## 8. 未覆盖与后续（诚实边界）

1. **G2 直发音频**：`Play_BOSS_dragun_thunder_01`（`DraGunDeathController.cs:46`）、`DungeonMusicController.SwitchToDragunTwo`（`DraGunController.cs:440`）、入场 `Play_UI_boss_intro_01`/Boss Theme 仍无客户端同步；本 lane 不实现，票保持 open。
2. **骨屑**：`SpawnBones`（`DraGunDeathController.cs:114+`）直发 debris，未镜像；按 G2 记账。
3. **房间自定义环境光**：`HandleAmbient` 写的 `runtimePrototypeData.customAmbient` 只作已知半覆盖（本 lane 只镜像全局 `RenderSettings.ambientLight`）。
4. **pit 阻挡**：`BlockPitTiles`（`DraGunController.cs:385-405`）属玩法态，客户端不镜像，只记录。
5. **三眼/高级枪龙**：属 #93，本 lane 不声明、不实现。
6. **原生冻结**：恢复条件 = 合规夹具门通过 + sisyphus 放行 + prometheus 独占窗口。


---

## 9. 变更记录（格式门之后）

### 9.1 格式门与裁决

- sisyphus **格式门 PASS**（六字段具体可验）；裁决 A：**P2 批准**（原始 `DraGunController.cs:421,439` 白闪 + `DragunCracktonMap.cs:42-58` 环境光提升存在，而 HEAD `src/**` 对 `FadeToColor`/`ambient`/`customAmbient` **0 命中**，属真实产品缺口）；裁决 B：**tests-only 清单批准**（probe + 两份 `test_*.ps1`），三处断言改动记为「收紧 vs 放宽」。
- P2 硬条件逐条落实：① 只复用 0xBB，仅新增 `KindAmbient=2`/`KindFade=3`，**不新增 opcode，`WireProtocol.Revision` 仍 139**，`HeaderSize=20`/`RecordSize=64`/`PerPacket=17`/`MaxParts=255` 全部不变（离线 wire 测试断言这些常量）；② 仅在濒死窗口（`IsNearDeath||IsTransitioning`）采样，`0xAF` 死亡视图存在时 `YieldToDeathView` 让路；③ `Dispose`/记录消失时把 `RenderSettings.ambientLight`、`Pixelator.fade`、`FadeColor` 恢复为原始值（N5 无残留，离线测试覆盖）；④ 未触碰 `Bosses`/`BossChildren`/`Mod`/`Protocol`/`BossDeathView`/`DragunBridge`。

### 9.2 ⑤ 原覆盖缺口声明留档（历史）

原 `clientIntro`/`clientCombat`/`clientNearDeath` 三格内容（现已改为真实判据，原文留档，不做静默删除）：

```
UNCOVERED(product-gap:client-boss-intro-gull-only) -- the product does not replay the Dragun
  intro frame on clients; runningFrames=… bodyFrames=… zoomMin=…        // clientIntro
UNCOVERED(product-gap:client-boss-intro-gull-only) -- no 0x70 body replay for Dragun clients;
  bodyFrames=…                                                          // clientCombat
UNCOVERED(product-gap:client-boss-intro-gull-only) -- no 0x70 replay for Dragun clients;
  bodyOffFrames=…                                                       // clientNearDeath
```

- 该声明本身是**测量错误**（B 端读 `EnemyState.visible` 而非复制体 renderer），不是产品缺口；已按 §4.3 换成真实检查，缺口声明按令留档于此，不从历史里抹掉。

### 9.3 实际改动清单（与 §3.2 的差异已声明）

| 类别 | 文件 | 说明 |
| --- | --- | --- |
| 产品 | `src/EtgMultiplayerDragunIntroWire.cs` | `KindAmbient/KindFade`、`ScreenAmbientId=1`/`ScreenFadeId=2`、`Valid` 按 kind 检查保留位：screen 类要求 `sprite=0`、`Height=0`、尾部 52..60 全 0；`KindAmbient` 再要求 `ScaleX=ScaleY=0`；`KindFade` 只要求 `ScaleY/SpriteScaleX/SpriteScaleY=0`（**`ScaleX` 是 `FadeColor.a`，允许非 0**） |
| 产品 | `src/EtgMultiplayerDragunIntroSampler.cs` | `SampleScreen`（濒死窗口读 ambient/fade）、4 参 `Sample` 追加 screen 记录、sprite/particle id 从 3 起 |
| 产品 | `src/EtgMultiplayerDragunIntroVisual.cs` | `ApplyScreenAmbient/ApplyScreenFade` 先存后写、`YieldToDeathView` 让路、记录消失即复原、`Dispose` 复原 |
| 产品 | `src/EtgMultiplayerDragunIntroCapture.cs` | 采样时把 `SampleScreen` 结果随帧带上 |
| 产品 | `src/EtgMultiplayerDragunIntroTransport.cs` | 建视图时挂 `YieldToDeathView = bossDeathView != null` |
| 测试 | `tests/DragunIntroWireTests.cs` | screen 记录编解码/合法性/拒绝 4 例 mutant 目标；未知 kind 变异体改为 4 |
| 测试 | `tests/DragunIntroSamplerVisualTests.cs` | 濒死窗口、双记录落地、窗口关闭复原、让路 0xAF、`Dispose` 不覆盖死亡视图 |
| 测试 | `tests/test_dragun_intro_sampler_visual.ps1` | `$managed` 改为从 `$project` 向上找 `EtG_Data\Managed`（worktree 支持）；14 个变异体不变 |
| 测试 | `tests/DragunIntroTransportTests.cs` | 补 `SampleScreen`/4 参 `Sample`/`YieldToDeathView`/`bossDeathView` 桩，使产品新签名可编译 |
| 测试 | `tests/test_dragun_intro_transport.ps1` | 策略断言由整串 `…Audited)` 改为匹配稳定前缀（该行后来增加了消息标签参数，属断言陈旧，不涉阈值） |
| 测试 | `tests/RealPlayBossPresentationDragun.cs` | §4.1/4.2/4.3：删三眼断言（降为诊断单元 `thirdEyeParticleMax`）、双端 IntroDummy `spriteId` 集合与 on 帧、三格真实判据、B 端 `row.body` 读复制体 renderer、B 端补 `camZoom/fade/ambient` 采样、濒死新增白闪/环境光/0xBB 存活三判据 |

- 与 §3.2 的两点差异（已报 sisyphus）：`tests/DragunIntroTransportTests.cs` 与 `tests/test_dragun_intro_transport.ps1` 不在原 tests-only 清单内，但**必须**改——前者是产品新签名（`SampleScreen`/`YieldToDeathView`）的编译桩，后者是断言陈旧（策略行新增标签参数）导致 transport 门恒红；两处都不改任何验收阈值。
- 双端 dummy 口径与 §4.2 的差异：B 端改读 0xAD child view（见 §4.2 修订句），理由同上（复制体可能无 AIActor）。

### 9.4 离线门结果（本轮，`nativeNetworkExecution=False`/`nativeUnityExecution=False`）

| 门 | 结果 |
| --- | --- |
| `test_dragun_intro_wire.ps1` | `DRAGUN-INTRO-WIRE PASS checks=4735`，`MUTANTS 13 detected` |
| `test_dragun_intro_sampler_visual.ps1` | `DRAGUN-INTRO-SAMPLER-VISUAL PASS checks=42`，`REAL-ENGINE-API-COMPILE PASS`，`MUTANTS 14 detected` |
| `test_dragun_intro_resources.ps1` | `PASS checks=16`，`MUTANTS 6 detected` |
| `test_dragun_bridge.ps1` | `CHECKS 34 FAILURES 0` |
| `test_dragun_intro_transport.ps1` | `DRAGUN-INTEGRATION checks=10`，`DRAGUN-INTRO-TRANSPORT PASS checks=47`，`MUTANTS 7 detected`，`CAPTURE MUTANTS 5 detected` |

### 9.5 仍未覆盖（随 §8 保留）

- 原生未跑：本 lane 无 #92 原生收据，以上均为离线门；合并前编译门身份另行回执。
- §8 的 G2 音频、骨屑、房间 `customAmbient` 原型字段、pit 玩法态、三眼（#93）仍为诚实边界。

### 9.6 策略断言改写（sisyphus 有条件批准；等价性论证）

**改前**（单个整串断言，隐含同时覆盖「audited 行存在」+「消息标签」+「`Audited)` 结尾」三项）：

```powershell
if (-not $policy.Contains('Row(0xBB, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited)')) {
    throw 'Dragun transport policy integration missing'
}
```

**改后**（三条显式断言，分别锁同一行、同一标签、同结尾）：

```powershell
if (-not ($policy -match 'Row\(0xBB, ChannelId\.State, DeliveryKind\.UnreliableNoDelay, TransportPolicySource\.Audited')) {
    throw 'Dragun transport policy integration missing'
}
if (-not ($policy -match 'Row\(0xBB, ChannelId\.State, DeliveryKind\.UnreliableNoDelay, TransportPolicySource\.Audited, "MsgDragunIntro"\)')) {
    throw 'Dragun transport policy message label missing'
}
if (-not ($policy -match 'TransportPolicySource\.Audited[,)]')) {
    throw 'Dragun transport policy audited tail missing'
}
```

**为什么是等价或更强，不是放宽**：

1. 原断言要求源码里出现 `…TransportPolicySource.Audited)` 这一**完整字面**；HEAD 的该行实际是 `…TransportPolicySource.Audited, "MsgDragunIntro"),`（`src/EtgMultiplayerTransportPolicy.cs:336`），所以原断言在 HEAD **恒假**——它不是「更严」，而是**永久红**（陈旧断言），任何实现都无法通过。
2. 改后第 1 条锁的仍是同一行同一枚举四元组（前缀）；第 2 条**把原来隐式覆盖的标签参数显式断言出来**（`"MsgDragunIntro"` 必须与那行同时出现且紧跟在 `Audited` 之后）；第 3 条**把结尾断言补成 `Audited[,)]`**（行尾逗号或右括号都算），保证「行仍以 audited 结尾」这一点没有被前缀匹配吞掉。
3. 覆盖面对比：① 行存在 —— 前后都断言；② 标签参数 —— 改前**根本没有断言**（原字面里不含标签），改后**显式断言**；③ 结尾形态 —— 改前要求恰好 `)`，改后要求 `,` 或 `)`（因为该行现在有后续参数，行尾是逗号），属**事实性对齐**而非阈值降低。
4. 集成检查计数由 `checks=9` 改为 `checks=10`，如实反映新增一条断言。

### 9.7 尚未关闭：`UNCOVERED(route:probe-offline-compile)`（#86 门）

- 现状：`tests/RealPlayBossPresentationDragun.cs` 不参与 `build_and_run.ps1 -BuildOnly`，其真实编译发生在原生 runner 内部；本 lane 离线拼装编译**不能**代表 runner 的真实引用集，故按 `UNCOVERED(route:probe-offline-compile)` 记账（不声称已编译通过）。
- 关闭条件（sisyphus 令）：#86 的 `run_real_play_probe.ps1 -CompileOnly` 进 main 后，必须用它把本票 probe 编到 `COMPILE_OK` / `cscExit=0`，并把读数贴进本 PREREG；**该条 UNCOVERED 必须关闭后**才能申请原生窗（避免像 #85 observer 那样开到窗才炸）。
- 本轮不关闭，只登记义务与触发条件。

---

### 9.8 minos PASS 后的纯文本修正（docs-only，不改 src/tests）

minos 判定 **PASS**（候选 6091bc6a / 55,124 B / 12 文件；代码侧：线格式常量、IDS 分配、让路逻辑、`Pixelator` 判空、三处判据收紧、transport 断言等价性——全部已核并认可）。随后点出 **7 处计划文本与实现不一致**，本轮逐条按**实现**改写（一行 src/tests 未动，patchHash 不变）：

| # | 位置 | 原文本问题 | 现文本（= 实现） |
| --- | --- | --- | --- |
| 1 | §3.2 A（`KindAmbient` 记录） | 写成 `R,G,B` 8 位量化 + `A=255`、`X` = usesCustomAmbient | **`X/Y/Z` = ambientLight RGB（float 原值，不量化）**、**`Angle` = usesCustomAmbient**、byte `R,G,B,A` 全 0 且 `Valid` 不检查 |
| 2 | §3.2 A（`Valid()`） | 同句既说跳过 `Sprite==0` 又说保留，自相矛盾 | **保留 `Sprite==0` 与 `Height(at+44)==0`，仅跳过 `SpriteScaleX>=0`**；并补 `KindAmbient`/`KindFade` 各自额外保留位 |
| 3 | §9.3（`Wire.cs` 行） | 写「screen 类要求 `ScaleX/ScaleY=0`」 | **`KindFade` 的 `ScaleX` = `FadeColor.a`，允许非 0**；强制为 0 的是 `ScaleY/SpriteScaleX/SpriteScaleY` |
| 4 | §4.1 | 诊断单元名写 `particleRootsMax` | 统一为代码里的 **`thirdEyeParticleMax`** |
| 5 | §3.2 D/§0 | 引用 `RealPlayBossPresentationDragun.cs:301` | 改为「**原 `:301`（现值 `:313`），本 lane 不改**」 |
| 6 | 头部状态行 | patchHash 仍写「a462ed21→(rebase 后重算)」 | 填最终值 **`6091bc6a / 55,124 B / 12 文件`** |
| 7 | §3.2 C（让路） | 「0xAF 存在则让位、不再写」过宽 | **只对 `Pixelator.fade`/`FadeColor` 让路；`RenderSettings.ambientLight` 照写**（0xAF 不碰全局环境光，已核实） |

- 另修正口径：本 PREREG 行数/字节以 `wc -l`/`wc -c` 实测为准；tests 实际改动 **6 个文件**（3 个 `*Tests.cs`、probe、2 个 `test_*.ps1`），§9.3 表格按「改动点」分行，不等于文件数。
- 本轮只改 docs：`git status` 干净、`src`/`tests` 零改动，故 patchHash 仍 **6091bc6a / 55,124 B / 11 文件（+1 docs = 12）**。

---

### 9.9 合规夹具与 `-CompileOnly` 预检（2026-10-25，**预检，不作验收**）

**夹具来源声明（按 sisyphus 要求原文保留）**：夹具由 **#86 worktree 的 `new_fixture.ps1`（worktree `86-a3` @ `ae8ab8a`，文件 sha256 `9C84167179997015AF646E40D54F3FD81A04E0399D53DDAD4C9F1E7B8543FD16`）**生成，**main 的生成器尚未合入**（main 版仍有 F1 缺陷：`FloorCount = [int]$config.targetFloor`，与 runner 的 boss-room-entry 要求「恰好 2 层」冲突）；#86 合入后我会用 main 的生成器复演并 diff 复核。生成命令：

```
new_fixture.ps1 -BossSlug dragun -Issue 92 -BossGuid 465da2bb086a4a88a803f79fe3a27677 -TargetFloor 5 \
  -ExpectedRoomName DraGunRoom01 -BossType Dragun -ObservationSeconds 180
```

- 产物：`tests/fixtures/boss-presentation-dragun-room/{fixture.json,route.json,run.ps1,issue-registration.md,README.md,RealPlayBossPresentationDragun.cs}`；`run.ps1` 实测含 `FloorCount = 2`（F1 修复已生效）；`fixture.json` 实测 `mode=native-elevator-direct-boss-room`、`targetFloor=5`、`expectedRoom.name=DraGunRoom01`、`bossGuid=465da2bb086a4a88a803f79fe3a27677`、`observationSeconds=180`、`driverFiles=[tests/fixtures/boss-presentation-dragun-room/RealPlayBossPresentationDragun.cs]`；route 两步（elevator@5 → boss-door@5）。
- driver 是模板原生骨架（`partial class RealPlayProbe` + `RegisterBossFixtureObserver` + `ObserveDragunPresentation`），默认只打印 `observer INCOMPLETE; native presentation bindings required`，不构成任何 PASS。

**预检读数**（临时 worktree `etgm-92-precheck` @ `dc96827`，只读复用 #86 的 `tests/run_real_play_probe.ps1` 与其 `ProbeBossRoutePlan.ps1`/`RealPlayBossRoutePlan.cs`，未启动游戏；**脚本不是 main 的 runner，不作验收**）：

| 场景 | 命令 | 结果 |
| --- | --- | --- |
| 仅 probe（无夹具 driver） | `run_real_play_probe.ps1 -CompileOnly` | `status=COMPILE_OK`，`cscExit=0`，`sources=132`，`fixtureIncluded=false`（run `real-play-20261025-033232-099`） |
| probe + 本夹具 driver | `… -CompileOnly -BossPresentationFixtureSource tests/fixtures/boss-presentation-dragun-room/RealPlayBossPresentationDragun.cs` | `status=COMPILE_OK`，`cscExit=0`，**`sources=133`**，**`fixtureIncluded=true`**；`RealPlayProbe.dll` 5,298,176 B / sha256 `4d8247be199c5a444fc26ad5022762125d28485a8849da3f2d5ef92811ab5c43`（run `real-play-20261025-033251-374`） |

- 结论：`UNCOVERED(route:probe-offline-compile)` 在**预检层面已关闭**——本票 probe 与本夹具 driver 均能编过；但**正式关闭仍以 #86 合入 main 后用 main 的 runner 重跑**（期望 `sources=133 fixtureIncluded=true`）为准，该残留义务保留。
- 原生窗仍未申请：窗口只有 prometheus 在 sisyphus 的 GO 下开；本 lane 不启动游戏、不排窗。

---

### 9.10 main 链路预检与 N1–N5 只读绑定（2026-10-25，base = main 69bcc85）

**基线**：`git rebase 69bcc85` 后 HEAD **`4462d8c`**（只 rebase，无内容改动）；构建在 game-root 临时 worktree `etgm-92-run`@4462d8c，`build/` 预建。

| 构建读数 | 值 |
| --- | --- |
| `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED` |
| 产品 DLL | 4,468,736 B，sha256 `da940e10f0d37e1ff566f51f31c52113922ea7507c06af12f6422e48897f3ce3`，构建时刻 `2026-10-25T04:34:20+08:00` |
| `product-compile.rsp` | sha256 `7dbe8c2840bd5f717ff27683184cf8d61b19a164cdee9433a96b1d6cabbc7411`，354 个 `.cs` 条目 |

**用 main 的 `tests/run_real_play_probe.ps1 -CompileOnly` 实测**（`compile-only-result.json` 原始字段）：

| 场景 | 结果 |
| --- | --- |
| 仅 probe | `COMPILE_ONLY_SOURCES=132`、`COMPILE_ONLY_FIXTURE_INCLUDED=False`、`status=COMPILE_OK`、`cscExit=0`，输出 5,301,760 B / sha256 `a17ade40aa71e511dad1455a629e8077d40301647d0b81ee7cffb46d7b1062e3` |
| probe + 夹具 driver（模板 stub） | `COMPILE_ONLY_SOURCES=133`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、`status=COMPILE_OK`、`cscExit=0`，5,303,296 B / `69374ea6…5df9` |
| probe + 夹具 driver（N1–N5 绑定，首次） | `COMPILE_FAILED`、`cscExit=1`、`sources=133`：`CS1061 Dungeonator.CellArea 不含 name`（我误用 `room.area.name`） |
| probe + 夹具 driver（改 `room.GetRoomName()` 后） | **`COMPILE_ONLY_SOURCES=133`**、**`COMPILE_ONLY_FIXTURE_INCLUDED=True`**、**`status=COMPILE_OK`**、**`cscExit=0`**，输出 5,314,048 B / sha256 `c864b18e56225980b48fbcc7a7668c11cad4b980d3fe503c41c99b62e87a44c0`（`decompiled/Dungeonator/RoomHandler.cs:774` 提供 `GetRoomName()`） |

→ **`UNCOVERED(route:probe-offline-compile)` 在 main runner 上关闭**（上表末行即关闭依据）；首次失败读数一并留档，不隐藏。

### 9.10.1 濒死/心脏/裂纹：观测量与阈值出处（引用原生行号）

| 观测量 | 原生实现（行号） | 本 lane 的读取方式（只读） |
| --- | --- | --- |
| 濒死触发 | `NearDeathTriggerHealth = 150f`（`decompiled/DraGunController.cs:23`）；`if (!isAdvanced && !IsNearDeath && healthHaver.GetCurrentHealth() <= NearDeathTriggerHealth)`（`:204`） | 记录 `bpDrController.IsNearDeath`、`hpFirst/hpLast/hpMax`；不写玩法状态 |
| 濒死白闪（两段） | `IsNearDeath = true`（`:420`）→ `Pixelator.Instance.FadeToColor(0.01f, Color.white)`（`:421`）→ `FadeToColor(1f, Color.white, reverse: true)`（`:439`） | 读 `Pixelator.Instance.fade` 与 `FadeColor`（get/set 见 `decompiled/Pixelator.cs:75,351-357`；shader 每帧写入 `:1926-1936`），记 `whiteFlashMin`；**不写 fade** |
| 心脏转场（hit_react→roar） | `m_transitionDummy.Play("hit_react")`（`:443`）→ `Play("roar")`（`:450`），期间 `IsTransitioning=true`；`m_transitionDummy` 取自 `transform.Find("TransitionDummy")`（`:119`） | 记 host `transitionClip`/`transitionDummyId`、`transitionFrames`、`IsTransitioning` 帧数；client 从 0xAD child view 读同名 dummy 的 `spriteId` |
| 裂纹切换（crackton） | `aiActor.GetComponent<DragunCracktonMap>().ConvertToCrackton()`（`:451`）；实现 `decompiled/DragunCracktonMap.cs:36`（换 crack 贴图/材质） | 逐帧读身体 sprite 材质 `_CharAmount`/`_CrackAmount`（crackton 与死亡 ramp 都会替换 renderer.material，故每帧现取，不缓存） |
| 音乐切换（G2 音频，本 lane 不覆盖） | `DungeonMusicController.SwitchToDragunTwo()`（`:440`，另见 `:503`） | 不采样、不声称覆盖（§8 保留边界） |
| 裂纹死亡段 | `DraGunDeathController`：`LerpCrackEmission`（`decompiled/DraGunDeathController.cs:49`）、`LerpCrackColor`（`:63`）、`OnDeathExplosionsCR`（`:78`） | 记 `hostDead`、`deathClip`（DeathDummy 片段）、`crackMax`、`deathFadeMin`、0xAF `deathView`、`bridgeTerminal` |
| 复原/退役 | 产品侧复原在 `EtgMultiplayerDragunIntroVisual.ApplyScreenAmbient/ApplyScreenFade` 的 dispose 路径 | 记 `ambientRestoredDelta`（末-首）、`fadeLast`、`hostRetired`/`clientRetired`、`barVisible` |

**N1–N5 绑定（`tests/fixtures/boss-presentation-dragun-room/RealPlayBossPresentationDragun.cs`，319 行，未提交）**：

| 单元 | 记录内容 |
| --- | --- |
| N1 入场 | `BossFixtureIntroSeen` 及起止帧、host `introClip`/`introDummyId`、`hostBodyOffFrames`、client phase/intro sprite 数、client `introDummyId`/`introFrames` |
| N2 普通形态 | host 身体片段名与 `bodyOn` 帧数、`_CrackAmount`/`_CharAmount` 最大、shadow、client `bodyOn` 帧数与 replica crack 最大 |
| N3 濒死/心脏 | `nearDeathSeen/nearDeathFrames`、`transitionFrames`、`transitionClip`/`transitionDummyId`、`whiteFlashMin`、`ambientFirst/Max`、client 对应读数 |
| N4 裂纹死亡 | `hostDead`、`deathClip`/`deathDummyId`、`crackMax`、`deathFadeMin`、`deathView`、`bridgeTerminal`、hp 首末、client 退役 |
| N5 退役/复原 | host/client 退役、`ambientRestoredDelta`、`clientAmbientRestoredDelta`、`fadeLast`、`barVisible`、样本数 |

- **约束**：driver 只读；不生成/不瞬移/不传送/不清普通房/不跑 `RunFloorProgression`；`status` 恒为 `INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)`，**无 PASS 分支**。
- **尚未提交**：等 #86 的 `pinBossRoom`/`seed` 合入 main 后，用 main 生成器给夹具补这两字段 → 重跑 `-CompileOnly` → 一次提交并报六项（报前冻结）。

---

### 9.11 pin 落地后的最终预检（2026-10-25，base = main `32ed5e5`）

- rebase 到 **`32ed5e5`**（epoch 23，pin 提交 `4451644` 已在 main 历史），HEAD 变为 `46d4707`（仅 rebase，无内容改动）。
- 夹具用 **main 的** `new_fixture.ps1`（含 `-Seed` / `-PinBossRoom`）重生成：`… -Seed 892748981 -PinBossRoom`；实测 `fixture.json`：`seed=892748981`、`pinBossRoom=true`、`targetFloor=5`、`expectedRoom.name=DraGunRoom01`、`bossGuid=465da2bb086a4a88a803f79fe3a27677`；`run.ps1` 仍 `FloorCount = 2`。

**pin 与第 5 层交互（必报项）**——直接调用 main 的 `Get-BossRoutePlan`（只读，不启动游戏）：

| 字段 | 值 |
| --- | --- |
| `PinBossRoom` | **True** |
| `Seed` | 892748981 |
| `SeedBaseline` | **unknown**（确认种子表当前仅 `2:892748981 = MeduziRoom01`，第 5 层无确认项；`pinBossRoom=true` 时按设计**不阻断**） |
| `SeedRoom` | 空 |
| `RoutePlanSha256` | `47631c24683408d6b80562e5085c19e94c58adf9a74c0ba3361a73f5bbe2e05c` |
| `Route.steps` | 2（`elevator@5` → `boss-door@5`） |

- **未出现** `INVALID(fixture:pin-unsupported-floor)` / `pin-resolve-failed` / `pin-audit-failed`：夹具与 route 在 5 层通过静态校验；**第 5 层 tileset 的实际解析由原生 `GetNextTileset`/`GetTargetLevelIndexFromSavedTileset` 链在窗内发生**，本 lane 不预判、不做原生结论。
- `-RoutePlan` 传夹具自身 `route.json`（`Get-BossRoutePlan` 要求其与 `fixture.route` 逐字段相等，实测通过）。

**构建（新身份，gate worktree @`12843ad`（最终提交），`build/` 预建）**：

| 项 | 值 |
| --- | --- |
| `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`（error CS=0，warning CS=72） |
| 产品 DLL | **4,468,736 B**，sha256 `7b911846354929a0b7694197029a8819f05f7fbbf0224e4bb04312fab1b84e53`，构建时刻 `2026-10-25T04:51:48+08:00` |
| `product-compile.rsp` | **48,968 B**，sha256 `7dbe8c2840bd5f717ff27683184cf8d61b19a164cdee9433a96b1d6cabbc7411`，354 个 `.cs` 条目 |

**main runner `-CompileOnly` 重跑（最终 HEAD，含 N1–N5 driver + pin 夹具 + `-RoutePlan`）**：

| 场景 | 原始读数 |
| --- | --- |
| 仅 probe | `COMPILE_ONLY_SOURCES=132`、`COMPILE_ONLY_FIXTURE_INCLUDED=False`、`cscExit=0`；5,307,392 B / `7a8b143122555cd77d28d01595225a826555a05cceba571910294116a44bc140` |
| probe + pin 夹具 driver + `-RoutePlan` | **`COMPILE_ONLY_SOURCES=133`**、**`COMPILE_ONLY_FIXTURE_INCLUDED=True`**、**`cscExit=0`**（`status=COMPILE_OK`）；5,319,168 B / `7674af8b229bff53ad33aed01ad79e0d30c06cf1a0772d5f2fe4e71d34cd0ab5`；product sha256 `7b911846…4e53` |

- 提交后**冻结**：不再 amend/rebase/提交，等 minos 签章与 sisyphus 合入。

---

### 9.12 观察器离线自证（Lead 新硬规则：开窗前必须交）

**观察器实现位置（文件:行号）**：

| 组件 | 位置 | 职责 |
| --- | --- | --- |
| 采样（host） | `tests/fixtures/boss-presentation-dragun-room/RealPlayBossPresentationDragun.cs:110` `SampleDragunHost` | 读 `DraGunController.IsNearDeath/IsTransitioning`、三个 dummy 的 clip/spriteId、身体材质 `_CrackAmount`/`_CharAmount`、`Pixelator.fade`、`RenderSettings.ambientLight`、hp、0xAF/桥接标志 |
| 采样（client） | 同上 `:211` `SampleDragunClient` | 读复制体 `tk2dBaseSprite` renderer、0xAD child view 的 `IntroDummy/TransitionDummy` `spriteId`、replica 裂纹、fade/ambient |
| 归纳（纯函数，无 Unity 依赖） | `tests/RealPlayBossPresentationDragun.cs:1992-2141`（`DragunObservationSummary`；`Build` 在 `:2065`） | 把快照映射成 N1–N5 与状态串，是**唯一字段组装点**；driver `:319` 调用 |
| 接线 | driver `:263` `SummarizeDragunObservation` | 组装 `Host/Client/Inputs` → `Build` → 写 `BossPresentationFixtureObservation` |

**每个字段的判据条件**：

| 字段 | 相位存在判据 | 数值来源 | 缺失表现 |
| --- | --- | --- | --- |
| N1 入场 | `IntroSeen` 或 `hostBodyOffFrames>0` 或 `clientIntroFrames>0` | intro clip/dummyId、bodyOff 帧、client phase/introSprite 计数 | 相位不存在 → `unobserved(phase-absent)` |
| N2 普通形态 | `hostBodyOn>=0` 或 `CrackMax` 非 NaN | body clip、bodyOn 帧、`_CrackAmount`/`_CharAmount`、client bodyOn/replica 裂纹 | 输入缺失 → `unobserved(input-missing:crack/char/…)` |
| N3 濒死/心脏 | `NearDeathSeen` 或 `transitionFrames>0` 或 `clientNearDeath` | nearDeath/transition 帧、transition clip/dummyId、`whiteFlashMin`、ambient 首/峰、client 对应值 | 相位不存在 → `phase-absent`；fade/ambient NaN → `input-missing:fade/ambient` |
| N4 裂纹死亡 | `Dead` 或 `DeathView` | death clip/dummyId、crackMax、`deathFadeMin`、deathView、bridgeTerminal、hp 首末 | 同上 |
| N5 退役/复原 | `hostRetired` 或 `clientRetired` | ambient 复原 delta、samples、退役标志 | 相位不存在 → `phase-absent`；ambient NaN → `input-missing:ambient` |

**离线自检门**：`tests/test_dragun_observation_summary.ps1`（纯 csc、无 Unity 引用、不启动游戏）。它按标记抽取 `DragunObservationSummary` **同一段源码字节**编译，再用合成快照驱动 4 组场景 + 1 组词表守卫。

**原始输出（2026-10-25 实测）**：

```
DRAGUN-SUMMARY-SELFCHECK finished checks=41 failures=0 failed=[]
DRAGUN-OBSERVATION-GATE-CHECKS checked=41 failed=[] nativeUnityExecution=False
DRAGUN-SUMMARY-S1 introSeen=1 startFrame=10 endFrame=40 hostIntroClip=intro hostIntroDummyId=301 hostBodyOffFrames=30 clientPhases=3 clientIntroSprites=4 clientIntroFrames=24 clientIntroDummyId=401
> 注：本段为 §9.12 当时的原始输出抄本；token 自 §9.19 起改为 `introSeen=1`（原带空格不可解析），新门断言用新名。
DRAGUN-SUMMARY-S1 nearDeathFrames=40 transitionFrames=12 transitionClip=roar transitionDummyId=302 whiteFlashMin=0.01 ambientFirst=0.45 ambientMax=0.92 …
DRAGUN-SUMMARY-S4 hostDead=1 deathClip=death deathDummyId=303 crackMax=unobserved(input-missing:crack) deathFadeMin=0.02 deathView=1 bridgeTerminal=1 hpFirst=1200.0 hpLast=0.0 clientRetired=1
DRAGUN-SUMMARY-STATUS full=INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment) negative=INCOMPLETE(input-missing)
DRAGUN-SUMMARY-SELFCHECK PASS nativeUnityExecution=False
```

- **S1**（全相位合成帧）：`N1..N5` 全部真实数值；`Numeric()` 断言每行含数字且不含 `unobserved(`。
- **S2**（只有入场）：`N1` 有数值，`N3/N4/N5` 恰为 `unobserved(phase-absent)`——区分「相位没发生」与「没实现」。
- **S3**（只有濒死）：`N3` 有数值，`N4/N5` 为 `phase-absent`。
- **S4 负控**：把死亡相位的 `CrackMax` 破坏成 `NaN` ⇒ 状态 `INCOMPLETE(input-missing)`，`N2/N4` 出现 `unobserved(input-missing:crack)`，并断言**不得**出现 `crackMax=0`（不静默 0、不崩）。
- **S5 词表守卫**：任何状态出现 `not-implemented` 即失败（本票禁止该标记）。

- 观察器已无桩路径：`status` 只可能 `INCOMPLETE(native-readings-recorded; …)` 或 `INCOMPLETE(input-missing)`，**无 PASS 分支、无 not-implemented 分支**。

**本轮 gate 复跑（gate worktree @`fdc91e7`，`build/` 预建）**：`BUILD-OK NOT-DEPLOYED`、error CS=0、warning CS=72；产品 DLL **4,468,736 B** / sha256 `18cc0f76e7331ec8afc5b89e561a6bec90a123de9db315828a3bee50a26e95c0`，构建时刻 `2026-10-25T04:59:00+08:00`；`product-compile.rsp` **48,550 B** / sha256 `93f43afba80d2524367868fbb326bd84661e897e16649885188977967aa5b782` / 354 个 `.cs`；`-CompileOnly`（含 driver + pin 夹具 + `-RoutePlan`）= `COMPILE_ONLY_SOURCES=133`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、`cscExit=0`（输出 5,324,288 B）。

### 9.13 资产表对齐（epoch 24，`boss-asset-table-20261025.md`）

- 表文件：`docs/current/boss-asset-table-20261025.md`，125 行 / 27,252 B / sha256 `b6610624c16f3c1bc53cd46caeab141702ad2e925500f3e0e589ef60b366617e`（与 sisyphus 给的口径一致）。
- 本票在表内行：**`:63`（`#92`，High Dragun / `DraGun`）** —— `层=5`、`tileset=FORGEGEON`、`bossGuid=465da2bb086a4a88a803f79fe3a27677`、`房名=DraGunRoom01`、`verified`。
- 夹具与表逐项对齐：`targetFloor=5` ✔、`bossGuid=465da2bb086a4a88a803f79fe3a27677` ✔、`expectedRoom.name=DraGunRoom01` ✔。
- **tileset 说明（不猜、不自造字段）**：main 生成器无 tileset 参数（`grep -n Tileset tests/fixtures/boss-presentation-template/new_fixture.ps1` = **0 命中**），故 route 仅用 `floor=5` 表达，`FORGEGEON` 由 pin 的原生层→tileset 链解析；本 PREREG 记录表值作为判据来源，但不注入路由字段。
- 无 `UNVERIFIED` 行涉及本票（`:63` 为 verified）。

---
### 9.14 口径更正：层判定以 `BossFloorData` 为准（`BossTable_XX` 前缀不是层号）

sishyphus 转达全线更正（#80 用 UnityPy 只读实读 `AAA_BOSS_MANAGER.BossFloorData`，pathId `5974075702160152746`，8 层权威映射）：

| 层 | tileset | 该层 Boss 组 |
| --- | --- | --- |
| 1 | `CASTLEGEON`=2 | `01_BulletBros` / `01_BulletKing` / `01_GatlingGull` |
| 2 | `GUNGEON`=1 | `02_Bashellisk` / `02_Beholster` / `02_Meduzi` |
| 3 | `MINEGEON`=16 | `03_Powderskull` / `03_Tank` / `03_MineFlayer` |
| 4 | `CATACOMBGEON`=32 | `04_DemonWall` / **`02a_HighPriest`** / `04_Statues` |
| 5 | `FORGEGEON`=64 | **`05_Dragun`** |
| 6 | `HELLGEON`=128 | `06_Lich` |
| 隐藏 | `Sewers`(4) / `Cathedral`(8) | `01a_Blobulord` / `04_OldKing` |

- **本票影响**：层判定路径由「`BossTable_XX` 前缀推层」改为 **`BossFloorData` 权威映射**；结论不变——High Dragun 属 **第 5 层 Forge / `FORGEGEON`**（`05_Dragun` 在 5 层组）。已在 §3.2 D 与 §1.x 证据行把「`BossTable_05_Dragun` 证明第 5 层」改为 BossFloorData 口径。
- **不再使用的推理**：`02a_HighPriest` 属 **4 层**、`01a_Blobulord` 属隐藏 `Sewers`、`04_OldKing` 属隐藏 `Cathedral` —— 后缀字母不代表层。
- **身份 guid 交叉**：`AIActor.EnemyGuid` 即身份 guid（#80 同读法 11 个已知 Boss 全等），本票 `465da2bb086a4a88a803f79fe3a27677` 与之独立来源（`DraGun.prefab` 的 `EnemyDatabase.myGuid`）一致。
- 资产表新增 §1.2 的提交为 `578d5b6`（等签章）；本 PREREG 引用其口径，不引用其提交号作为证据。

---
### 9.15 收单形态自评（Lead 收单政策，2026-10-25）

**政策三条充分条件逐条自评**：

| 条件 | 本票现状 | 判定 |
| --- | --- | --- |
| 1) P0/主判据全部有真实原生读数且 PASS（不接受推算、不接受主机侧替代客机侧） | **零原生读数**：本 lane 未开过窗，`tests/fixtures/boss-presentation-dragun-room` 从未在原生跑过；只有离线门（wire/sampler/transport/compile）+ 观察器离线自证 | **不满足**（且不推算、不用主机侧读数冒充客机侧） |
| 2) 每条 `UNCOVERED(...)` 有明确归属（挂 #316/#317/route 能力票，或 Lead 批「超出本票范围」） | 见下表；**G2 音频 / 骨屑 / 房间 `customAmbient` 三项承接票 = `#318`（`[product] 客机 Boss 剩余表现通道`）** | **有归属（#318）；Lead 不批「超出本票范围」** |
| 3) 每条 `INCOMPLETE(...)` 写明「载体退役 / 相位未发生 / 量具缺陷」且不含「没实现当没发生」 | 观察器已无桩路径（§9.12 S5 词表守卫）；`INCOMPLETE` 两类语义见下 | **满足（机制已自证），但当前无窗可产读数** |

**UNCOVERED 归属表**：

| 代码 | 归属 | 状态 |
| --- | --- | --- |
| `UNCOVERED(route:probe-offline-compile)` | 本票自证闭环（main runner `-CompileOnly`） | **已关闭**（`COMPILE_ONLY_SOURCES=133` / `FIXTURE_INCLUDED=True` / `cscExit=0`） |
| `UNCOVERED(product-gap:g2-direct-audio)`（战斗/濒死直发音效 `Play_BOSS_dragun_thunder_01`、`SwitchToDragunTwo`） | 承接票 = **#318**（`[product] 客机 Boss 剩余表现通道`） | 已归属 |
| `UNCOVERED(product-gap:dragun-spawnbones-debris)`（死亡骨屑 `SpawnBones`） | 承接票 = **#318**（`[product] 客机 Boss 剩余表现通道`） | 已归属 |
| `UNCOVERED(product-gap:room-customAmbient)`（房间 `runtimePrototypeData` 原型字段未镜像，只镜像全局 `RenderSettings.ambientLight`） | 承接票 = **#318**（`[product] 客机 Boss 剩余表现通道`） | 已归属 |

> 备注：**Lead 不批「超出本票范围」**（那等于藏缺口）；三条缺口已回填承接票 **#318**（`[product] 客机 Boss 剩余表现通道`，sisyphus 给定票号），本表状态改为「已归属」。
| `UNCOVERED(route:dragun-floor5)`（仅当窗内 pin 解析不到第 5 层 tileset 时启用） | route 能力票（#86 系） | 条件性，未触发 |
| 白闪 0.01 s 首帧漏采风险（20 Hz 采样） | `#316` 帧级采样（若窗内出现漏帧证据） | 条件性，未触发 |

**INCOMPLETE 语义分类**：

- `INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)` —— 有窗、有读数时才会出现；空相位由 `PhaseAbsent[i]` 显式标成 **`unobserved(phase-absent)`**（= **相位未发生**），不是「没实现」。
- `INCOMPLETE(input-missing)` —— 负控路径（S4：删/破坏输入 ⇒ `unobserved(input-missing:crack)`），属 **量具缺陷**暴露，**不会**静默记 0。
- **载体退役** 类：N5 读 `hostRetired`/`clientRetired` 与复原 delta，退役后不再取新值，只在收据里标注「载体已退役」。
- 本票**禁止**「没实现却当没发生」：静态守卫 `tests/test_dragun_observation_summary.ps1` 出现 `not-implemented` 即失败。

**`seed=0` 口径（R2，sisyphus 转达）**：`seed=0` 是 main 生成器 `-Seed` 的默认值，语义为「无种子基线」（legacy），`Get-BossRoutePlan` 跳过 baseline 校验；**目标层没有已确认种子基线时，`seed=0` 是被认可的写法，不要填猜测 seed**。本票当前 `seed=892748981` + `pinBossRoom=true` ⇒ `SeedBaseline=unknown`（按设计不阻断）；若后续要求消除 `unknown`，用 main 生成器 `-Seed 0` 重生成即可，不改任何路由字段。

**收单形态判定（三种之一）**：开窗前为「尚不可收单」；**GO-92 首窗后已定形 = `卡住了` / `BLOCKED(route:elevator-unavailable)`**（详见 §9.16：路由能力缺口、非产品缺陷、不占原生槽，票保持 open）。窗后按结果落：P0 全 PASS ⇒ `通过关闭`；有失败读数且属产品问题 ⇒ `退回修正`；结构不可达 ⇒ `BLOCKED(<具体码>)`。

**关于 `#317`（客机入场泛化）**：本票客机入场走 **0xBB 专属车道**（§3.5 B 类自证：`DragunIntroWire/Capture/Transport/Visual` + `EtgMultiplayerWorld.cs:343`），**不依赖 #317**，故 `#317` 未落地**不阻塞**本票条件 1。**Fallback（写明）**：若 minos 判 §3.5 不成立，则 N1 入场改为 `UNCOVERED(product-gap:client-boss-intro-gull-only)` 并归 **#317**，本票条件 1 随之变为不可能满足，直到 #317 落地。

---
### 9.16 收窗诊断（GO-92，`INVALID(fixture:elevator-unavailable)`）——路由能力缺口，非产品缺陷

**收单形态**：`卡住了` —— `BLOCKED(route:elevator-unavailable)`；票保持 open，本 lane 转入离线诊断，不占原生槽。

**因果方向（先写清，防误读）**：窗在「进电梯去第 5 层」这一步就 fail-closed，**根本没进 boss 房**。因此 `bossGuidSeen=-`、`bossPlacedCount=-1`、`pinUsed=False`、`armWrites=0` 全是「没到那一层」的**必然后果**，**不是** pin 坏了——`pinResolveHow=…match=DraGunRoom01/0a2135dc…/FORGEGEON` 已证明 pin 解析链路通，只是楼层没生成所以没得 arm。产品侧由 `#323` 确认（A/B NRE `0/0`、无 `RUNTIME_EXCEPTION`）。

#### ① `counter-not-advanced before=2 after=2` 在数什么

```csharp
// src/EtgMultiplayerMod.cs:918-919
private int hostFloorCounter;       // host: floors entered this session
private int myFloor;                // client: last floor number told by host
// src/EtgMultiplayerFloors.cs:614
hostFloorCounter = floor.generation;
```

- 夹具读数点：`tests/RealPlayBossPresentationFixture.cs:231-233` `BossFixtureFloorCounter()` → `Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")`。
- **结论**：这是「**本会话已进入的层数/代际**」，**不是**电梯楼层计数、**不是**已解锁楼层数。`before=2 after=2` = 主机本会话只进过 2 个层、离场后层数没推进 ⇒ 没进第 3 层，自然没到第 5 层。

#### ② 电梯捷径解锁：本路径不依赖解锁（源码依据）

- `decompiled/ElevatorDepartureController.cs`：`grep -c GameStatsManager` = **0**；唯一模式/覆盖检查在 `:88`（`CurrentGameMode`、`LevelOverrideState == TUTORIAL`）。
- 捷径解锁只在 **`decompiled/ShortcutElevatorController.cs`**：`:177` `requiredFlag == NONE || GetFlag(requiredFlag)`、`:299` `SetFlag(...)`、`:341-350` `SHERPA_UNLOCK1..4_COMPLETE`。
- 离场链路：`DoDeparture()`（`:494`）→ `TransitionToDoorClose`（`:280`，等动画完成回调）→ `TransitionToDepart`（`:286`，`:324` `DelayedLoadNextLevel(0.5f)`）。
- **结论**：本窗走层内电梯 `ElevatorDepartureController`，其离场链路**不读任何解锁标志** ⇒ 「本路径根本不依赖解锁」；(a)「换真实存档副本+确认捷径字段」对本次失败**无解释力**。
- 诚实边界：本结论是**源码依据**，非窗内读数（本 lane 无原生槽，未读 `SlotA.save` 解锁位）。

#### ③ seed 不一致：请求 `861003981` vs 层内 `861011900` = 正常派生，已传入

```csharp
// src/EtgMultiplayerMod.cs:161
private const int SeedFloorStride = 7919; // derive(floor) = hostSeed + floor*stride
// src/EtgMultiplayerMod.cs:2956-2958
private static int DerivedSeed(int baseSeed, int floor)
{
    return (baseSeed + floor * SeedFloorStride) & 0x7FFFFFFF;
}
// src/EtgMultiplayerFloors.cs:399-400
floor.generation = hostFloorCounter + 1;
floor.seed = DerivedSeed(hostSeed, floor.generation);
```

- 计算：`861003981 + 1 × 7919 = 861011900` ⇒ 与 `DUNGEON-LAYOUT CAPTURE floor=1 seed=861011900`（`src/EtgMultiplayerDungeonLayout.cs:84` 打印 `floor.generation`/`floor.seed`，即**派生值**）**逐位相符**。
- **结论**：seed **已传入且按层派生**，**不是** wrapper 丢参数（≠ #82 的 `$preflightArgs` 缺 `RoutePlan`）。映射：`floor N seed = base + 7919·N`。
- 口径说明：我提交夹具 seed = `892748981`，该窗请求 `861003981` ⇒ 窗经 wrapper `-Seed` 覆盖（`run.ps1:45` 仅 `seed > 0` 时覆盖），属 §9.15 R2 允许路径。

#### ④ 选定改法 + 新增负控

- **不改 seed / 不改 pin / 不换存档**；走 **(b) 真实下层链** 方向，但**先补可观测项再开窗**：离场链任一拍缺失都会永不换层，故新增观测 `m_isArrived`、电梯 animator 当前 clip 与 `AnimationCompleted` 是否挂上、`BossFixtureDepartPath`、产品 `DelayedLoadNextLevel` 记账（`src/EtgMultiplayerFloors.cs:250` 前缀只拦客机，主机 A 不受阻——与「B 无收据」一致）。
- 耗时预算：下层链 3 次（2→3→4→5）离场+加载；`-Seconds` ≥ 现 180 + 3×(离场 0.5 s + 加载 + 走廊行走)，具体值等首窗实测再定，不填猜测。
- **新增负控（离线，`-- src` = 0）**：`tests/test_boss_fixture_elevator_gate.ps1` —— 三处 fail 文案集中到纯函数 `BossFixtureElevatorGate`（`tests/RealPlayBossPresentationFixture.cs` 尾部 `<ELEVATOR-GATE-BEGIN/END>` 区），离线断言「电梯不可用必须 fail-closed 且错误码可读」。

```
ELEVATOR-FAILCLOSED finished checks=9 failures=0 failed=[]
ELEVATOR-FAILCLOSED-C3 INVALID(fixture:elevator-unavailable) detail=counter-not-advanced before=2 after=2 departPath=native-DoDeparture-fallback
ELEVATOR-FAILCLOSED-C4 verdict=<none>
ELEVATOR-FAILCLOSED-CHECKS checked=9 failed=[] nativeUnityExecution=False
```

- C1 `no-player` / C2 `no-elevator scanned=3` / C3 复现窗口原串（逐字相同）/ C4 楼层前进**不误报** / C5 码可读（`INVALID(` + `detail=`）。
- route 门复跑：`tests/test_boss_route_plan.ps1` → **`pass=19 fail=0`**（实测 19 例，不照抄 20/20）。
- 门内复跑：`-BuildOnly` error CS=0，DLL 4,468,736 B / `36e0fb370325ad27fff4d9ff8bd019e8e165618de24f4371bfb72419168a6e80`；`-CompileOnly`（driver + pin 夹具 + `-RoutePlan`）= `COMPILE_ONLY_SOURCES=133` / `FIXTURE_INCLUDED=True` / exit 0；观察器自证 `DRAGUN-OBSERVATION-GATE-CHECKS checked=41 failed=[]`。
- **`-- src` = 0**（只动 `tests/RealPlayBossPresentationFixture.cs` + 新增 `tests/test_boss_fixture_elevator_gate.ps1` + 本 PREREG）。

#### 9.16.1 身份全串与 minos 记录项回应（3 条，均不阻断）

**本轮增量身份的完整串（自算，不推测补全）**：

```
git diff --binary 00702641..7143d1c6 -- src tests | sha256sum
65721f3b867a082971710fc7ecea73a061a76e1287e107af1fcba39a0aeb0bd8
bytes=8739 files=2(全量 3)
```

- HEAD `7143d1c64af5bc913c9d94f0a3d92854e723c9ff`；base `007026410b09d93dcc937f1b1f9ddf9ed74be1a3`（合入前）。minos 首条戳里的 64 位长串是**未经实测的补全**，已由 minos 作废；本条为我本机 `sha256sum` 实测值，两者前 8 位与字节数一致。
- 注：`git merge-base main HEAD` 现等于 HEAD 本身 ⇒ 本提交已被合入 main；**记账身份固定到合入前 base `00702641`**，不用实时 main 重算。

**记录项回应**：

1. **`decompiled/` 引用属本机可复核、非仓库身份**：`decompiled/` 是未跟踪目录，本 PREREG 对 `decompiled/ElevatorDepartureController.cs`、`decompiled/ShortcutElevatorController.cs:177/:299/:341-350` 的引用只在带反编译树的机器上可复核；**仓库内可复核身份只有 `src/**` 与 `tests/**`**（`src/EtgMultiplayerMod.cs:161/918-919/2956-2958`、`src/EtgMultiplayerFloors.cs:399-400/614`、`src/EtgMultiplayerDungeonLayout.cs:84` 均在仓库内）。与 minos 把 `decompiled/` 相关门归 `environment-unavailable` 的口径一致。
2. **新门入台账**：`tests/test_boss_fixture_elevator_gate.ps1` 属 `gate-new`，需在 `docs/current/baseline-red-gates.md` 增一行；**该台账属 #86 lane 写域，本 lane 不写**（minos 已记 #86 待交）。
3. **route `20/20`**：与当前 main 的 20 条吻合（上一基线 19 是因后来新增 `negative-highpriest-wrong-seed`）；本 lane 一律按实测写、不照抄旧数。

- **教训（建议固化进台账）**：跨 worktree 编辑共享夹具前先核 `awk '/\r/'`（或看 `git diff --numstat`），避免 CRLF 造成整文件重写。本轮曾出现 `2129/2093` 假回退，已按 main 的 **LF** 重建，最终 `+41/−6`、blame 保住。

---
### 9.17 下一窗前的可观测前提（离线已实现 + 自证）

按「先补可观测项再开窗」，本 lane 在**不占原生槽**的前提下把电梯离场链的四个盲点做成可读行，并对新观测项做离线自证。

**新增观测行**：`elevator-diag phase=<found|after-depart> elevator-diag role=… arrived=… rawState=… clip=… completedHooks=… departPath=… floorBefore=… floorAfter=… enqueued=… consumed=…`

| 观测项 | 取值来源 | 语义 |
| --- | --- | --- |
| `arrived` / `rawState` | `ElevatorDepartureController.m_isArrived`（反射，`BossFixtureElevatorState`） | `arrived=true` 仅当 `Tribool.Ready`；其他可读状态为显式 `false` |
| `clip` | `elevatorAnimator.CurrentClip.name`（反射） | 离场动画当前片段，判断 `TransitionToDoorClose` 是否真的开始 |
| `completedHooks` | `elevatorAnimator.AnimationCompleted` 的调用列表长度（反射） | `0` ⇒ 门关动画回调没挂上（`TransitionToDepart` 永远不会触发） |
| `departPath` | 夹具自身 | `platform-trigger` / `native-DoDeparture-fallback` |
| `floorBefore/After` | `hostFloorCounter`/`myFloor`（§9.16 ①） | 层数是否推进 |
| `enqueued/consumed` | 产品 `deferredFloorEnqueued` / `deferredFloorConsumed`（`src/EtgMultiplayerFloors.cs:116-117`，反射读） | 产品是否收到/消费了换层请求 |

**三条口径（minos 加的三条）全部落实**：
1. **缺失即失败**：任何读不到的输入 → `unobserved(input-missing:<field>)`，绝不落到默认 `0/false`（`BossFixtureElevatorDiagnostics.Num/Text/Arrived` 三处唯一出口）。
2. **布尔正反两侧**：`arrived=true`（`Ready`）与 `arrived=false`（`Complete`）各一条合成用例；另加 `arrived=unobserved(...)` 一条，并断言此时**不得**出现 `arrived=false`。
3. **合成用例独立失败 + 实际输入 echo**：门直接打印 `ELEVATOR-DIAG-D1/D3/D7` 三行完整输入串，复核者无需猜。

**离线自证门**：`tests/test_boss_fixture_elevator_diagnostics.ps1`（纯 csc，无 Unity 引用，不启动游戏）按标记抽取 `BossFixtureElevatorDiagnostics` **同一段源码字节**编译。

```
ELEVATOR-DIAG finished checks=13 failures=0 failed=[]
ELEVATOR-DIAG-D1 elevator-diag role=A arrived=true rawState=Ready clip=intro completedHooks=1 departPath=platform-trigger floorBefore=2 floorAfter=3 enqueued=1 consumed=1
ELEVATOR-DIAG-D3 elevator-diag role=A arrived=unobserved(input-missing:m_isArrived) rawState=unobserved(input-missing:m_isArrived) clip=intro completedHooks=1 departPath=platform-trigger floorBefore=2 floorAfter=3 enqueued=1 consumed=1
ELEVATOR-DIAG-D7 elevator-diag role=A arrived=true rawState=Ready clip=intro completedHooks=1 departPath=platform-trigger floorBefore=2 floorAfter=3 enqueued=unobserved(input-missing:enqueued) consumed=1
ELEVATOR-DIAG-CHECKS checked=13 failed=[] nativeUnityExecution=False
```

- **`completedHooks=0` 的语义（必读，防误当结论）**：`0` 是**可判读的诊断**（门关动画的 `AnimationCompleted` 回调没挂上 ⇒ `TransitionToDoorClose` 不会走到 `TransitionToDepart`），**不是错误码**。**本诊断只观测，不判定窗口失败原因**——窗内若出现 `completedHooks=0`，只能作为「这一拍没挂上」的证据记录下来，最终归因仍要结合 `arrived`/`clip`/`floorBefore/After`/`enqueued`/`consumed` 与 `DelayedLoadNextLevel` 记账一起判读，不得单凭该字段写结论。
- **不改已签内容**：`INVALID(fixture:elevator-unavailable) detail=…` 的**字符串逐字未改**（minos 已核的 C3 仍成立）；诊断只作为**独立日志行**新增，不进入 fail detail。
- 接线位置：`tests/RealPlayBossPresentationFixture.cs`（`BossFixturePluginCounter` / `BossFixtureElevatorSample` / `BossFixtureLogElevatorDiag`，调用点 `found` 与 `after-depart`）。
- 门内复跑：`-BuildOnly` error CS=0（DLL `fe36cd9a46cb33d4d844771428c9b573c8745f682d5a82beaf4c3f4621425578`）；`ELEVATOR-FAILCLOSED-CHECKS checked=9 failed=[]`；`-CompileOnly`（driver + pin 夹具 + `-RoutePlan`）= `COMPILE_ONLY_SOURCES=133` / `FIXTURE_INCLUDED=True` / exit 0。
- 改动面：`tests/RealPlayBossPresentationFixture.cs` **+121/−0**、新增 `tests/test_boss_fixture_elevator_diagnostics.ps1`（96 行）；**`-- src` = 0**。

**minos 记录项回应（2 条已改，1 条属 #86 写域）**：

1. **哨兵格式收成一处**：新增 `BossFixtureElevatorDiagnostics.Missing(string field)` 作为唯一出口，`Text`/`Num`/`Arrived`/`sample==null` 四处全部改为调用它 ⇒ 格式串不再有 4 份副本、变更不会漂。
2. **反射目标名的静态断言**（新增，防改名静默降级）：`ReflectedProductNames = { deferredFloorEnqueued, deferredFloorConsumed }`、`ReflectedNativeNames = { m_isArrived, elevatorAnimator, CurrentClip, AnimationCompleted }`；门里对应新增两条读数——
   - `ELEVATOR-DIAG-IDENT-PRODUCT names=2 failed=[]`（在 `src/**` 里逐个存在性断言；**`names=` 数标识符、`checked=` 数 `Check()` 调用**，两义不再混用）
   - `ELEVATOR-DIAG-IDENT-NATIVE names=0 expected=4 failed=[] status=environment-unavailable (decompiled/ not in this tree)`（本工作树无 `decompiled/`，按 minos 口径记 `environment-unavailable`，**不记 pass**；`expected=4` 是分母，区分「环境缺失」与「名单为空」）
- **断言结构依赖先后顺序（留字，防后人踩坑）**：`failed=[]` 是**字面量**，其前一行（`:113` 产品 / `:127` 原生）已经 `throw` ⇒「能打到这一行就等价于零失败」成立；**若以后把 `throw` 改成累加，必须同步把这两处 `failed=[]` 改成计数**，否则它会退化成永远为真的装饰。
   - 本机带反编译树的主工作区实测（仅作为证据，不入门）：`m_isArrived` 命中 **2** 文件、`elevatorAnimator` **2**、`CurrentClip` **74**、`AnimationCompleted` **37** ⇒ 四个原生名确实存在。
   - 效果：产品改名 ⇒ 离线门红；原生改名 ⇒ 在任何带 `decompiled/` 的树上门红，不再等到窗口才发现「全是 unobserved」。
   - **两条分支实测（临时 stub 正负控，跑完即删）**：stub 只含 2 个原生名 ⇒ `throw ELEVATOR-DIAG-IDENT-NATIVE-MISSING CurrentClip,AnimationCompleted`；stub 含 4 个 ⇒ `names=4 expected=4 failed=[]`。
3. **`tests/test_boss_fixture_elevator_diagnostics.ps1` 入台账**：属 `gate-new`（`checked=13` + 2 条 IDENT 断言），`baseline-red-gates.md` 是 **#86 写域**，本 lane 不写（minos 已记 #86 待交）。

---
### 9.18 计数语义与分母（minos 两条口径的落地 + 正负控留档）

- **`checked=`/`names=` 两义分离**：`ELEVATOR-DIAG-CHECKS checked=13` 只表示 **`Check()` 调用次数**；标识符核对行一律用 **`names=`**（`ELEVATOR-DIAG-IDENT-PRODUCT names=2 expected=2`、`ELEVATOR-DIAG-IDENT-NATIVE names=0|4 expected=4`）。脚本内已有注释钉住这条区分。
- **分母是独立常量，不由数组长度推导**：`$productExpected = 2`、`$nativeExpected = 4` 与名单数组**分开声明**；两条漂移断言 `ELEVATOR-DIAG-IDENT-PRODUCT-COUNT-DRIFT` / `ELEVATOR-DIAG-IDENT-NATIVE-COUNT-DRIFT` 在名单被误删时先 `throw` ⇒ 分母不会跟着缩水。
- **断言结构依赖先后顺序（留字）**：`failed=[]` 是字面量，其前一行（`:113` 产品 / `:127` 原生）已 `throw` ⇒「打得到即零失败」；**若以后把 `throw` 改成累加，必须同步改成计数**。

**正负控留档（提交内，不依赖会被清理的 `build/`）**：

| 证据文件 | sha256 | 结论 |
| --- | --- | --- |
| `tests/fixtures/boss-presentation-dragun-room/evidence/elevator-diag-ident/negative-stub.txt` | `9baf00bcb8bccbd47421e66969da2142dcbbac4ad95f442710c637fa7668e762` | 临时 stub 只含 `m_isArrived`/`elevatorAnimator` ⇒ 门 `throw ELEVATOR-DIAG-IDENT-NATIVE-MISSING CurrentClip,AnimationCompleted`（exit 1，**fail-closed 而非静默通过**） |
| `tests/fixtures/boss-presentation-dragun-room/evidence/elevator-diag-ident/positive-stub.txt` | `51c8fa54f47e8467a12a8b926eb7037da47d4a89fad67e695771bc7f2f60ba1a` | stub 含 4 名 ⇒ `ELEVATOR-DIAG-IDENT-NATIVE names=4 expected=4 failed=[]`（exit 0） |

- 现网（工作树无 `decompiled/`）读数：`ELEVATOR-DIAG-IDENT-NATIVE names=0 expected=4 failed=[] status=environment-unavailable (decompiled/ not in this tree)` ⇒ 环境缺失**不冒充通过**。
- **这两份 `.txt` 是「门输出抄本」，不是 stub 源**：只保留 token 行，本机绝对路径已替换为 `<abs-path>`（相对化，跨机器可读），非 UTF-8 的 PowerShell 原始输出**不入库**；stub 源用完即删（临时 `decompiled/` 已移除）⇒ **复现方式是重建 stub（2 名 / 4 名）后重跑门，而不是逐字节比对本站文件**。
- 证据存 `.txt` 而非 `.log`：仓库 `.gitignore:55` 忽略 `*.log`，改扩展名以符合仓库边界。

---
### 9.19 开窗前必须补两项 + 三项建议（minos/sisyphus 预审落实）

#### ① 窗口通过判据（闭集 + 分母）

新增一行，由 driver 在收据末尾打印（`DragunObservationSummary.WindowVerdict`）：

```
DRAGUN-WINDOW-PHASES required=1,2,3,4 present=1,2,3,4,5 missing=[] verdict=PASS fields=43 concrete=43 phaseAbsent=0 inputMissing=0 n5=observed
DRAGUN-WINDOW-PHASES required=1,2,3,4 present=1,2 missing=[3,4] verdict=INCOMPLETE(phase-absent:3,4) fields=43 concrete=16 phaseAbsent=27 inputMissing=0 n5=phase-absent:5
```

- **必需相位集** = `{1,2,3,4}`（入场 / 普通 / 濒死心脏 / 裂纹死亡）；**N5 退役为可选**（窗可能在 boss 退役前结束）。缺任一必需相位 ⇒ `verdict=INCOMPLETE(phase-absent:<list>)`，**不再是「看起来干净」**。
- **`verdict=PASS` 的覆盖面写死**：PASS 只覆盖 **N1–N4**；N5 复原状态由行尾 **`n5=<observed|phase-absent:5>`** 显式记录（不参与 required，因此「N5 发生了但未采样」与「N5 根本没发生」可区分）。⇒ PASS 窗口**不得**被读成「N1–N5 全过」；要声称复原必须同时看到 `n5=observed`。
- **`n5=observed` 不构成复原合格**：它只证明「退场相位走过且字段可读」；§2 要求的 `fade==1`、`ambientLight` ±0.02、无残留 staging 属于**窗口判读项**，须在窗后逐项对值判读 ⇒ 不得把「观察到退场」写成「复原通过」。
- **字段清单是闭集**（43 项，分相位列在 `FieldNamesN1..N5`）：每行 token 必须全部命中清单、清单每项必须出现在行里，否则 `verdict=INCOMPLETE(field-set-mismatch)`。
- **分母恒等式** `concrete + phaseAbsent + inputMissing == 43`，门里对三条 verdict 各断言一次（S6），不成立即红。

#### ② 计数器由门自己打印（带分母）

```
DRAGUN-OBSERVATION-GATE-CHECKS checked=66 negativeControls=4/4 phaseAbsentCases=2/2 failed=[] nativeUnityExecution=False
ELEVATOR-DIAG-CHECKS checked=20 triStateCases=4/4 negativeControls=5/5 failed=[] nativeUnityExecution=False
```

- 分母是脚本里的**独立常量**（`ExpectedNegativeControls` / `ExpectedPhaseAbsentCases` / `ExpectedTriStateCases`），数量不符即 `throw …-DRIFT`；不再有人工推断的「4 个负控 / 5 个相位缺失」。

#### ③ `clip` 三态（合法 null ≠ 读不到）

- `clip=<name>` / `clip=none`（animator 当前确实没有 clip，合法间隙）/ `clip=unobserved(input-missing:clip)`（反射失败）。
- 门里三态各一条用例：`D4a` 不可读 ⇒ `input-missing:clip` 且**不得**出现 `clip=none`；`D4b` 合法 null ⇒ `clip=none` 且**不得**出现 `input-missing`；`D4c` 有名 ⇒ `clip=intro`。

#### ④ 哨兵泄漏反查

- 观察器门 `S7` 与电梯门 `D9` 对收据行做机械反查：出现裸 `=-1` 或 `=NaN` 即红（含一条正控 `crackMax=unobserved(input-missing:crack)` 必过）。

#### ⑤ A 组字段 → 断言对照（闭集，`FieldCount = 43`）

| 相位 | 字段数 | 字段名（闭集） | 门断言 |
| --- | --- | --- | --- |
| N1 入场 | 10 | `introSeen, startFrame, endFrame, hostIntroClip, hostIntroDummyId, hostBodyOffFrames, clientPhases, clientIntroSprites, clientIntroFrames, clientIntroDummyId` | S1/S2 数值、S6 present/absent、S8 清单漂移 |
| N2 普通 | 6 | `hostBodyClip, hostBodyOnFrames, crackMax, charMax, clientBodyOnFrames, clientCrackMax` | S1、S4 负控（crack）、S6 |
| N3 濒死 | 12 | `nearDeathFrames, transitionFrames, transitionClip, transitionDummyId, whiteFlashMin, ambientFirst, ambientMax, clientTransitionFrames, clientTransitionDummyId, clientWhiteFlashMin, clientAmbientMin, clientAmbientMax` | S3、S6 phase-absent 侧 |
| N4 死亡 | 10 | `hostDead, deathClip, deathDummyId, crackMax, deathFadeMin, deathView, bridgeTerminal, hpFirst, hpLast, clientRetired` | S1、S4、S6 |
| N5 退役（可选） | 5 | `hostRetired, clientRetired, ambientRestoredDelta, clientAmbientRestoredDelta, samples` | S6（缺 N5 仍可 PASS） |

- `FieldCount = 43` 是脚本常量；`S8` 断言五组清单长度之和 == 43 ⇒ 增删字段会红（防「文档一张表、代码另一份」）。
- `intro seen=1` 已改名 `introSeen=1`（原 token 含空格不可解析），属**收据 token 格式变更**，门内断言同步。

#### 门读数（本批，`-- src` = 0）

- `ELEVATOR-DIAG-CHECKS checked=20 triStateCases=4/4 negativeControls=5/5 failed=[] nativeUnityExecution=False`
- `DRAGUN-OBSERVATION-GATE-CHECKS checked=68 negativeControls=4/4 phaseAbsentCases=2/2 failed=[] nativeUnityExecution=False`（S6 增 `n5=observed` / `n5=phase-absent:5` 各一条断言）
- `ELEVATOR-DIAG-IDENT-PRODUCT names=2 expected=2 failed=[]`；`ELEVATOR-DIAG-IDENT-NATIVE names=0 expected=4 failed=[] status=environment-unavailable`
- `-BuildOnly`：`BUILD-OK NOT-DEPLOYED`、**errors=0 / warnings=72（未增 vs 72）**；`-CompileOnly`：`COMPILE_ONLY_SOURCES=133` / `FIXTURE_INCLUDED=True` / exit 0
- 注：`S8` 的字段清单漂移断言与 `S6` 的分母恒等式是 ⑤ 的机械保证；`D10` 是 ②③ 的计数器保证。

---
### 9.20 GO-92b 收窗（窗口失败，未产生任何产品读数）

#### 窗口事实（原文照抄两行诊断）
```
A2013 phase=after-depart arrived=false rawState=[Tribool] 2 clip=bullet_elevator_open completedHooks=1 departPath=platform-trigger floorBefore=1 floorAfter=2
A4909 phase=after-depart arrived=false rawState=[Tribool] 1 clip=bullet_elevator_open completedHooks=0 departPath=native-DoDeparture-fallback floorBefore=2 floorAfter=2
```
- 1→2 成功；2→3 未推进（`floorBefore=2 floorAfter=2`）。两层 prefab 名不同：`Elevator_Departure_Castle(Clone)`（1 层）/ `Elevator_Departure(Clone)`（2 层）。

#### R11 判读：本窗未产生任何产品读数
- `DRAGUN-WINDOW-PHASES=MISSING(window-never-reached-boss-room)`；`n5=MISSING(同上)`；`windowFull 三值 = observedSeconds=MISSING / threshold=180 / exitReason=MISSING`。
- 因此本窗**不得**记为产品问题，也不得记任何 N1–N5 通过；票面记 `BLOCKED(route:elevator-unavailable)` + 「本窗未产生任何产品读数」。
- **`pinUsed=False` 是「没到房门」的后果，不是 pin 失效**（R2 口径）：pin 只在进入 boss 房时才置位。

#### 阳性项（本窗真实成立，可入账）
- dragun wrapper **`seedArgHits=1`** ⇒ seed 透传存在；`seedBaseline=matches`；`saveIsolation=explicit-dirs`；NRE **A0/B0**；`save.real=unchanged(6/6)`。

#### 电梯差异的机制判读（离线源码核对，`-- src` 0）
- **产品里没有任何按 prefab 名的匹配**：补丁挂在**类型**上（`src/EtgMultiplayerExits.cs:32-47` 解析 `ElevatorDepartureController.DoDeparture` / `ConfigureOnPlacement` 并 `harmony.Patch`），场景扫描是 `Resources.FindObjectsOfTypeAll<ElevatorDepartureController>()`（`:152-159`），唤醒用 `spawnTransform.position`（`:177`、`:209-225`）。全仓搜 `Elevator_Departure` 只命中一处**注释**（`src/EtgMultiplayerMod.cs:1166`）⇒ **`Castle` 与非 `Castle` 变体的名字差异不是匹配条件，无法解释 `completedHooks=0`**。
- 反编译侧：`DoDeparture()`（`decompiled/ElevatorDepartureController.cs:494-513`）**先无条件** `m_isArrived = Tribool.Complete`（`:497`），再 `TransitionToDoorClose(...)`（`:512`）；而 `TransitionToDoorClose`（`:280-285`）在 `:284` 才把 `TransitionToDepart` 挂到 `AnimationCompleted`。
- ⇒ 2 层观测到 `rawState=1`（Ready）且 `completedHooks=0`，**同时** `departPath=native-DoDeparture-fallback`（夹具已反射调用 `DoDeparture()`），**只能意味原方法体没有执行**；产品侧唯一能拦住它的是**我们自己的前缀** `ExitDeparturePrefix`（`src/EtgMultiplayerExits.cs:65-71`：host 侧 `return plugin.EvaluateExitGate(__instance)`，false ⇒ 跳过原方法），而 `EvaluateExitGate` 在「无 blocking 玩家 / 读数不完整」时 **fail-closed**。
- **结论（待票面确认）**：不是「只匹配 Castle 变体」的产品缺陷；是**离场门在跨层后 veto 了 `DoDeparture`**，且当前**没有任何日志说明 veto 原因**（只有成功才打 `Exit gate open`）⇒ 属**可观测性缺口 + 可能的 fail-closed 误拦**，应以「离场门 veto 原因诊断」立**产品票**，不属于 Dragon 票范围。
- **实例身份判读（口径校正）**：fallback 行已带 `target=<name>#<id>`，`found`/`eval` 行带 `instance=<name>#<id>` ⇒ **两者相同只能排除「fallback 打到另一个实例」这一个假设（H2）**；它**不能**单独证明前缀 veto 成立（H1）——H1 必须再结合 `arrived`/`rawState`/`completedHooks`/`floorBefore`/`floorAfter`/`enqueued`/`consumed` 逐项判读（例：`rawState` 仍 `Ready` 且 `completedHooks=0` 只说明 `DoDeparture` 体未执行，仍未区分「前缀 veto」与「`m_isArrived` 未置位/动画回调未挂上/楼层已前进」）。**窗后禁止把「同实例」直接写成「前缀 veto 成立」。**

---
### 9.21 反射自证与 43 字段闭集的关系（R15 落地）

#### ④ 致命问题的答案：**这 8 个电梯诊断字段不在 `fields=43` 闭集内**
- **43 字段闭集只覆盖 Dragon 观察组**：`FieldNamesN1`(10) + `N2`(6) + `N3`(12) + `N4`(10) + `N5`(5) = **43**（`tests/RealPlayBossPresentationDragun.cs:2143-2154`），成员全是呈现观察项（`introSeen`/`crackMax`/`whiteFlashMin`/`deathView`/`ambientRestoredDelta` …）。
- **电梯诊断是另一条收据行**（`elevator-diag …`），8 个字段为：`instance`、`arrived`、`rawState`、`clip`、`completedHooks`、`departPath`、`floorBefore`、`floorAfter`、`enqueued`、`consumed`（实际 10 个 token；不含 `verdict=`/`n5=`）。**它们不参与 `concrete/phaseAbsent/inputMissing` 统计，也不参与 `verdict=` 判定。**
- ⇒ `enqueued`/`consumed` 的 `unobserved(input-missing:…)` **不会**让 `DRAGUN-WINDOW-PHASES` 变成 `INCOMPLETE(input-missing)`；窗口**可以** PASS。但这两项在修复前是**死观测**（永远 `unobserved`），收单里不得据此声称「记账已观测」。

#### 夹具缺陷记录（R11：不是产品问题）
- 记录：**`BLOCKED(fixture:reflection-type-or-member-mismatch)`**。
- 两处独立失配（修复前）：`tests/RealPlayBossPresentationFixture.cs:635` `GetType("EtgMultiplayerPlugin")` 缺命名空间（真名 `EtgMultiplayer.EtgMultiplayerPlugin`）；`:637` `GetProperty("Instance")` 而 `Instance` 是 **public static 字段**（`src/EtgMultiplayerMod.cs:916`）。⇒ `-1` 哨兵 ⇒ `unobserved(input-missing:enqueued/consumed)`。
- 修复：抽出 `// <PLUGIN-COUNTER-BEGIN/END>` 区段（`BossFixturePluginCounterCore`），类型名常量 `EtgMultiplayer.EtgMultiplayerPlugin` + `GetField(Instance, Static|Public|NonPublic)` + 计数器用 `GetField(Instance|Public|NonPublic)`；**读不到仍返回 `-1`**（哨兵语义保留，绝不落 0）。
- **「不可观测」≠「值为 0」**：本窗 2→3 未离场 ⇒ `deferredFloorEnqueued++`（`src/EtgMultiplayerFloors.cs:152`）未执行，修复后本窗应读到 `enqueued=0 / consumed=0`（可观测且为 0）；收单必须分开写。

#### 反射自证（新增离线门，含正/负控）
```
ELEVATOR-DIAG-CHECKS checked=21 triStateCases=4/4 negativeControls=9/9 pluginCases=3/3 failed=[] nativeUnityExecution=False
```
- **正控**：`P1/P2` 用测试替身 `EtgMultiplayer.StubPlugin`（static **字段** `Instance` + `private long` 计数器）断言解析得到 `7` / `3` ⇒ 全限定名 + 字段取值都成立。
- **负控**：`P3` 去掉命名空间 ⇒ `-1`；`P4` 把 `Instance` 改成 **属性** 的替身 ⇒ `-1`；`P5` 未知计数器名 ⇒ `-1`。三者都直接证明「哨兵路径没被删掉」。
- **P6**：`Enqueued=0/Consumed=0` 的样本必须渲染成 `enqueued=0` 且**不得**出现 `input-missing`（0 与不可观测分离）。
- 计数器带独立分母：`ExpectedTriStateCases=4` / `ExpectedNegativeControls=9` / `ExpectedPluginCases=3`，不符即 `-throw …-DRIFT`。
- **R15 对产品自证（不只对替身）**：门静态解析 `src/EtgMultiplayerMod.cs` —— `namespace EtgMultiplayer` 与 `partial class EtgMultiplayerPlugin` 必须命中、`public static EtgMultiplayerPlugin Instance;` 必须命中、`Instance` 后接 `{ get` 必须不命中；并带两条检查器负控（属性声明 ⇒ 假、错类型 ⇒ 假）。输出 `ELEVATOR-DIAG-REFLECT fieldChecks=7 expected=7 names=2 namesExpected=2 failed=[]` ⇒ 产品若把 `Instance` 改成属性，本门立即红，而不是静默降级成 `unobserved`。

#### 反射审计（R15 ①：全仓 `tests/` 调用点）
| 类别 | 计数 | 结论 |
| --- | --- | --- |
| `GetType(` 调用点 | **961** | 绝大多数读**游戏类型**（`GameManager`/`DeadlyDeadlyGoopManager` 等全局名，简单名合法） |
| `GetField(` | **685** | — |
| `GetProperty(` | **53** | — |
| `GetMethod(` | **572** | — |
| 裸 `GetType("EtgMultiplayerPlugin")` | **0**（修复前 1，即本 lane） | 本 lane 已改为全限定名 + 自证 |
| `GetProperty("Instance"` on plugin types | **5**（`PlayerImpactAudioTests.cs:275`、`RealPlayBossPresentationAmmocondaCase.cs:793`、`TwinsCase.cs:890`、`WallmongerRoom.cs:836`、`RealPlayBossRoomEntry.cs:339`） | **未自证成员种类**；若目标类型的 `Instance` 是字段则该处永远拿不到实例（R15 同形状风险，交各 lane 自核） |
| 仅断言名字存在（`ReflectedProductNames`） | 2 名 | **不足以自证解析**；本 lane 已补 `pluginCases` 正负控 |

#### warnings 口径（按路径 + 绑 rev）
- **产品路径**：`warnings=72 baseline=72(product@`4aa05865`..`7d4d52c5`, src/**) 未增`（`-BuildOnly`）。
- **探针路径**：`warnings=147 baseline=147(probe@`077deb18`, tests/**, SOURCES=133) 未增`（本批改动后重测见下方读数）。
- 窗口 `159` vs 探针 `147` 的 **差 12**：**未归因**（缺那次 `COMPILE_ONLY_SOURCES` 清单；不猜）。

---
### 9.22 预注册：GO-92d 窗产物留存清单与可证伪判据（先于观察落盘）

- **落盘时间锚**：`本预注册落盘于父提交 4ee913f6（main），早于 GO-92d 窗产物归档`；提交时间戳本身即证据。

#### 窗内必须当场留存的五样（事后补不出来）
1. `WINDOW-START main=<sha> src=<40 位> product=post-#324 stamp=199a274a@82bae9e8 plan=30cdfedf` 首行；
2. DLL 四值：`sha256=<lower>/<UPPER> bytes=<n> mtime=<iso> rsp=<sha256>`（只有 sha8 ⇒ 写「未取全串」，不补全）；
3. `COMPILE_ONLY_SOURCES` 清单原文（或区段 sha；本地实测 `9cd3c62f4d73d4c0482d56fc7b015be5811764fd0ad8205bb4137f06793a70ba`）；
4. **完整日志**，含所有 `Exit gate eval:` / `Exit gate blocked:` 行，**不过滤**；
5. `DRAGUN-WINDOW-PHASES` 全行（含 `verdict=` / `n5=` / `fields=43` 分母）。

#### 可证伪判据（事前承诺，事后不改口）
- **证伪条件**：窗口里**确有离场尝试**却**没有 `source=prefix` 行** ⇒ **产品侧结论被证伪**（#324「prefix 每次真 `DoDeparture` 尝试必打」不成立），**原样上报**；**不接受**「日志没存到 / 被别的分支吃掉」这类解释。
- **不算证伪**：`tick` 行缺 `allow` 行 —— `src/EtgMultiplayerExits.cs:135` 有同 verdict 去重，属预期行为。
- **判读顺序（先验观察链完整性，再验观察内容）**：
  1. 先数「离场尝试次数」与「`source=prefix` 行数」，**两者不等即按证伪处理**；
  2. 相等后再判 `verdict=allow|veto:<reason>`，并核 `reason` 是否落在 15 值闭集内；
  3. 再读 `mismatch=`（原样上报，不当通过）、`missing=[slot:cause]`；
  4. 最后做 `instance=`（观察器）vs `target=`（夹具 fallback）交叉验证。

#### 失败归因（不变）
- 夹具能力不足 ⇒ 票面 `BLOCKED(fixture:<原因>)` + **「本窗未产生任何产品读数」**，不归因产品。

---
### 9.23 GO-92d 窗读数与判读（post-#324 首窗）

#### 窗内两行（原文）
```
A3983 … verdict=veto:readings-missing:position roster=2 connected=2 dist=[0:0.49,1:unobserved(input-missing:position)] missing=[1:no-pos] source=prefix
A3984 Exit gate blocked: reason=readings-missing:position … missing=[1:no-pos]
```
- 1→2 读到 `verdict=allow`（#324 验收之一）；2→3 读到 `verdict=veto:readings-missing:position`（之二）。**本窗未到 boss 房** ⇒ `DRAGUN-WINDOW-PHASES=MISSING(window-never-reached-boss-room)`、`n5=MISSING(同上)`。

#### ① `no-pos` 触发条件（离线源码核对）
- **出串点**：`src/EtgMultiplayerExits.cs:273` `if (!remote.hasPos) return ExitGateReceipt.CauseNoPos;`（`ExitGatePositionCause`，只对 `connected && blocking` 的远端 slot 求值）。
- **`hasPos` 何时 true**：仅被 `poseGate` **接受**的姿态样本路径 —— `src/EtgMultiplayerSession.cs:558` 与 `:683`；前置链：①slot 连接 ②`poseGate.Ingest` 返回 `Accepted`（session key/epoch 匹配、序列单调、非重复、非陈旧）③**非** `SameSampleRevision` 分支。
- **易漏机制**：`SameSampleRevision`（`:526-549`）更新 `netPos` 但**提前 `return`、不置 `hasPos`** ⇒ 若 B 只重复同一源样本的修订，`no-pos` 恒成立。
- **要让 1 号位可读**：B 必须真加入会话并持续发送**被接受的不同源样本**姿态包，且 `remote.floor == hostFloorCounter`、`lastPacketTime` 在 `ExitGatePositionFreshness` 内。

#### ② B 侧是否真加入：**无收据** ⇒ 视为未加入，veto 属**正确行为**
- 本窗 B 侧日志仅 1 行 `Exit gate hooks applied …`；**未出现** `Connection <reason>: <handle> slot=<n>`（`src/EtgMultiplayerSession.cs:877`）等会话/席位行。
- 交叉印证：`roster=2 connected=2` ⇒ 主机认为 1 号位连接存在；`hasPos=false` ⇒ **从未收到可接受姿态样本** ⇒ 与「B 未真正加入 / 未推姿态」一致。
- 结论：本次 veto **不是误拦**；票面原因栏写 **「门 veto:`readings-missing:position`(`missing=[1:no-pos]`)，B 侧无收据」**，**不写**「前缀 veto 误拦」。缺 B 侧收据的旧窗不得作产品结论。

#### ③ 反射修复生效（本窗关键阳性）
- 本窗读到 **`enqueued=0` / `consumed=0`（可读）**，不再是 `unobserved(input-missing:enqueued)` ⇒ 全限定名 + `GetField` 修复生效。
- 措辞固定：**「可观测且为 0」≠「不可观测」**；本窗 2→3 未离场 ⇒ `deferredFloorEnqueued++`（`src/EtgMultiplayerFloors.cs:152`）未执行，0 是**正确读数**。

#### 票面
- `BLOCKED(fixture:elevator-unavailable)` 成立；原因栏按 ② 的写法。
- **#324 验收已满足**（1→2 `allow` + 2→3 `veto` 两条 `verdict=` 均读到）；**暂不**升格产品缺陷票，先修 B 侧加入/姿态推送能力。

### 9.24 定性规则：`connected=2` + `hasPos=false` 的三种可能（先写规则，再看 A 侧日志）

本窗只有 `roster=2 connected=2` 与 `hasPos=false`，**这两个事实同时与「B 已连接但姿态不被接受」和「B 未真正加入」相容**，不得单独推出结论。

#### A 侧读哪儿（不烧窗，全在本窗 A 日志）
| 判据 | 取法 | 含义 |
| --- | --- | --- |
| 席位行 | `grep "Connection .* slot=" A/player.log`（`src/EtgMultiplayerSession.cs:877`） | 席位/连接变更发生过 |
| 远端条目 | `grep "\[diag\]" A/player.log` 里 `[s1 char=… seq=…]` | `[s1 …]` 存在 ⇒ 主机已登记 1 号位远端 |
| 姿态水位 | 同上 `seq=<n>` / `seq=-` | `seq=-` ⇒ **从未接受过姿态**；`seq=<n>` ⇒ 接受过（水位即最大样本序） |
| 坐标是否可读 | 同上：`[s1 char=… (x, y) …]` 才有坐标（`p.hasPos` 为真才打印） | 有 `seq` 无坐标 = 矛盾组合，需按 §9.24 定性 |
| 拒绝分布 | `staleSeq=` / `dupSample:` / `poseSess:` / `poseOrig:` / `barePose:`（`src/EtgMultiplayerMod.cs:7686,7701-7706`） | 区分「没发」「发了被拒（哪一类）」「只发改订」 |

#### 定性表（按 A 侧证据选一，不允许事后改判）
| A 侧证据 | 定性 | 记法 |
| --- | --- | --- |
| 无 `[s1 …]` 条目，或 `peers=` 里无 1 号位 | 夹具：B **未登记**为远端 | `BLOCKED(fixture:peer-not-registered)` |
| 有 `[s1 … seq=-]` 且五类拒绝计数全 0 | 夹具：B **未发送可接受姿态**；但见下方**可观测性缺口**，无法区分「一包没发」与「只发同源修订」 | `BLOCKED(fixture:no-pose-samples)` + 记缺口 |
| 拒绝计数非 0（`dupSample`/`poseSess`/`poseOrig`/`barePose`/`staleSeq`） | 夹具：包到了但被姿态门拒；按具体计数定位（会话/来源/裸包/陈旧） | `BLOCKED(fixture:pose-rejected:<which>)` |
| 有 `[s1 … seq=<n>]` 且**无坐标** | **产品缺陷候选**：说明接受过姿态却 `hasPos=false`（唯一已知路径 = `SameSampleRevision` 提前 return） | 开产品票（`SameSampleRevision does not set hasPos`） |

#### 本次核对出的可观测性缺口（产品侧，建议单独立项，不并本票）
1. **`SameSampleRevision` 分支无任何计数**：`src/EtgMultiplayerSession.cs:528-544` 更新 `netPos`/`floor` 后**直接 `return`**，既**不置 `hasPos`** 也**不加计数器** ⇒ 「只发同源修订」在日志里**完全不可见**，事后只会看到 `hasPos=false`。
2. **拒绝计数是全局、不是 per-slot**（`src/EtgMultiplayerMod.cs:141-144,577`）⇒ 多远端时无法归到具体席位（本窗仅 1 个远端，尚可归因）。
3. **`hasPos` 的状态迁移不打日志**（只有 `[diag]` 里「有坐标才打印」的间接证据）。
⇒ 结论：`no-pos` 的「缺失」目前**不能与「未发送」区分**，属 R20（更新读数 ≠ 使读数可用）同族；建议措辞：**缺 `hasPos` 可用性标记的迁移日志 + `SameSampleRevision` 计数**。

#### 与 §9.23 的关系
- §9.23 的 ② 判定（「B 侧无收据 ⇒ veto 正确」）**保持**「veto 是按设计要求拒绝」这一层；**但「B 未加入」不得由 B 侧日志单独推出** —— 须由本节 A 侧证据定性后才可写死，`fixture:` 的具体 code 也按上表选。

#### 9.24.1 分支 4 的精确化（4a/4b/4c，先于 A 侧数据落盘）

源码事实（核于 `src` 树 `3312b24a`）：
- `src/EtgMultiplayerSession.cs:349-357 ResetRemotePoseSpatialState`：清 `hasPos=false`、`hasPoseSourceTick=false`，`lastPacketTime = lastPoseRenderTime = poseUpdatedAt = -99f`，**故意保留 `poseSourceTick`**（注释：source sequence/clock 必须跨楼层存活）；
- `:526 player.poseSourceTick = sourceTick;` 先赋值，随后 `:528 if (accepted.SameSampleRevision) { … return; }` —— 该分支更新 `netPos/history/flags/floor`，**不置 `hasPos`、不更新 `lastPacketTime`**；
- `:555-557` 只有**非**修订路径才 `lastPacketTime = arrivalTime; player.hasPos = true;`。

⇒ 换层后若对端**只重复同一 source tick 的修订包**，主机将**永久**停在 `hasPos=false` 且 freshness 也失败 ⇒ 三症状组合：`[s1 … seq=<t>]` 有 tick、`hasPos=false`（无坐标）、freshness 陈旧。

| 分支 | A 侧证据 | 定性 | 记法 |
| --- | --- | --- | --- |
| **4a** | `[s1 … seq=<t>]` 存在 **且** `seq=` 多次采样**不变** **且** 无坐标 **且** freshness 陈旧 | **产品缺陷候选（强）**，落 `:349-357` + `:528-543` 链 | 开产品票；`src` 会动 ⇒ R16 第①类重跑 `-BuildOnly`，产品身份 `3312b24a` 将再翻转 |
| **4b** | `seq=` **在推进**却 `hasPos=false` | 正常路径没走到 ⇒ 包未被接受 | 回分支 3：`BLOCKED(fixture:pose-rejected:<which>)` |
| **4c** | `seq=` 不变 **但** freshness **通过** | 与源码推断矛盾（`:555-557` 与 `hasPos` 同步） | **先回头核对**，不开票、不改判据 |

- 判定所需三项在同一次 `[diag]` 采样里取：`[s1 … seq=…]`（是否有值/是否推进）、有无坐标（`hasPos`）、`staleSeq=`/`dupSample:` 等计数（是否被拒）。
- 本条与 §9.24 原表并存：原表 1/2/3 不变，原「分支 4」由 4a/4b/4c 取代。

### 9.25 A 侧证据与定性结论（GO-92d 窗，落 §9.24 表 **4a**）

#### A 侧读数（窗口日志，A 机 `player.log`）
- `[s1 …]` 共 **29 条**（`[s0 …]` **0** 条）；`link=Connected peers=1 remotes=1`。
- `[s1]` **带坐标仅 3 条**（`seq=6/68/133`）；**无坐标 26 条**，其中 **`seq=156` 连续 25 次采样不变**、另 1 条 `seq=68`。
- 五类拒绝计数（`staleSeq=`/`dupSample:`/`poseSess:`/`poseOrig:`/`barePose:`）在 **32 行 `[diag]` 中全为 0**。
- 同帧另有 `nsReset:2`、`envPoseIn:104/out:2708`、`local=(162.1,161.2)`。
- B 侧 `[s0 …]` **29 条、27 条带三坐标**（末条 `(162.1,161.2,161.7) seq=2729`）⇒ 客机在跑且持续发姿态。

#### 落格（只用 §9.24/§9.24.1 表里的话）
- 非 `peer-not-registered`：`[s1 …]` 存在。
- 非 `no-pose-samples` / `pose-rejected`：`seq` 非 `-`，且五类拒绝计数全 0。
- **命中 4a**：`seq=156` 多次采样不变 + 无坐标（`hasPos=false`）+ freshness 陈旧（重置后 `lastPacketTime=-99`）⇒ **三症状组合成立** ⇒ **产品缺陷候选（强）**。
- 机制落点：`src/EtgMultiplayerSession.cs:349-357 ResetRemotePoseSpatialState` 清 `hasPos` 但**保留 `poseSourceTick`**；`:527/:528` 同 tick 修订分支更新 `netPos` 却**不恢复 `hasPos`/`lastPacketTime`**。

#### 记法
- 本窗票面：**产品缺陷候选**（新票，草案见 `docs/current/nopos-haspos-availability-prereg.md`）；#92 侧维持 `BLOCKED(fixture:elevator-unavailable)` 的路线结论不变，但注明「2→3 被 `readings-missing:position` veto 的**上游原因**是产品缺陷候选 4a」。

#### 9.25.1 更正（minos 三问后）：定性降为「未定」，`4a` 的样本独立性不成立

**① `[s1 … seq=…]` 是定时器快照，不是逐包打印** ⇒ 原文「`seq=156` 连续 25 次采样不变」应改为「**25 条定时打印**（同一快照）」，**n=1**，属**伪重复**。
- 打印点：`src/EtgMultiplayerMod.cs:7658-7660`（`logAccumulator -= dt; if (logAccumulator > 0f) return; logAccumulator = cfgLogInterval.Value;`；`cfgLogInterval` 默认 **5 s**，`:991`）→ `:7672-7684` 的 `foreach (remotePlayers)` 输出 `[s<slot> char=… (x,y) seq=… ob=…]`。
- 结论：`[diag]` 行是**每 5 秒的状态快照**，不在接受路径内部 ⇒ 不能用行数当样本数。

**② 到达计数已存在，但不在我引用的五类里**：`src/EtgMultiplayerSession.cs:440 envelopedPosePacketsIn++`（`[diag]` 打印为 `envPoseIn:`；本窗 **104**）⇒ **A 确实收到过姿态信封**（非 0），所以「包没到达」可先排除；真正需要读的是 **poseGate 之前的丢弃计数家族**：`envelopeRejects`、`envelopeOriginRejects`、`envelopeSessionRejects`、`envelopeFloorRejects`、`wireSessionRejects`（`[diag]` 的 `r2=envRej:/sess:/floor:/orig:/wire:` 段）。
- **两处静默丢弃确认无计数**（= R21 缺口）：`src/EtgMultiplayerSession.cs:441 if (slot < 0 || slot > MaxPeers) return;` 与 `:497-498 if (!RoomFootprintWire.TryRead(data, out footprint)) return;`。

**③ 三条带坐标样本（`seq=6/68/133`）在重置前还是重置后**：需按**日志行序**对齐 `nsReset:` 的首次跳变（`src/EtgMultiplayerSession.cs:377`、`:403` 两处自增）与三行的位置；本窗只给了计数 `nsReset:2`，**行序未提供** ⇒ 目前无法判定。
- 若三行在首次 `nsReset:1` **之前** ⇒ 「重置后从未接受采样」是更简洁解释，指向**会话/传输侧**（不是 `:528` 修订支路）；
- 若在**之后** ⇒ 还需解释「B 侧 tick 已到 2729 而 A 侧停在 156」这一矛盾。

**⇒ 定性（更正后）**：`4a 产品缺陷候选（强）` **撤销**，改为 **未定**；理由三条：①样本独立性不成立（定时快照伪重复）②到达/丢弃不可区分（缺 poseGate 前置丢弃计数，且两处静默 `return` 无计数）③B 的 tick 在推进，与「同 tick 修订」机制**不相容**。
- 票面文案按 minos 建议：`A 侧 reset 后未见接受采样（seq 停在 156），B 侧在推（至 2729）；五类拒绝计数全 0 ⇒ 机制未定；需 envPoseIn 之后的丢弃计数 + 打印语义确认`。
- **不变的部分**：可观测性缺口（定时快照语义未标注 / 两处静默丢弃无计数 / `SameSampleRevision` 无计数 / 拒绝计数非 per-slot）成立，作为 #325 的验收项继续有效。

#### 9.25.2 读数口径更正（minos 撤回「2573 个样本没到」）与新增判读规则

**① `[sN]` 不可跨端相减**：B 侧 `[s0 … seq=2729]` 是 **B 收到的主机姿态水位**（slot 0），A 侧 `[s1 … seq=156]` 是 **A 收到的客机姿态水位**（slot 1）⇒ **两者量的不是同一条流，不能相减、不能当证据**。

**② 可确证的部分（票面只写这些）**：`A 对 1 号位水位停在 156（单次快照，n=1）+ hasPos=false + 五类拒绝计数全 0` ⇒ **机制未定**；此前「4a 产品缺陷候选（强）」**撤销**，改作**可观测性缺口**。

**③ 新增判读规则（建议并入 R19 附则）：快照行只判状态、不判频次**
- `[diag]` 的 `[sN]` 段是 `TickLog(dt)` 节流输出（`src/EtgMultiplayerMod.cs:7658-7660`，默认 5 s），**行数 = 打印次数 ≠ 事件次数**；
- 台账里任何「25 次」「29 条」的表述只能用于**打印次数**；要判事件次数必须有**逐事件计数**；
- 判状态（`hasPos`/水位/坐标）用快照行；判频次（收/发/丢弃）用计数器。

**④ 产品票最小内容（先加计数、不改行为）**
1. **B 侧 `poseTx=<n>`**：序列化之前 +1（证明「发了多少」）；
2. **A 侧 `poseRx1=<n>`**：**任何 gate 之前** +1（证明「到了多少」；现有 `envelopedPosePacketsIn` 在 `:440`，但仍有 `:441`/`:497-498` 两处静默丢弃）；
3. **丢弃原因计数**：含 `SameSampleRevision`、slot 不匹配、epoch 不匹配（把「到了被丢」的每一类分开）。
- 有这三条，下一窗才能把「没发」「没到」「到了被丢」三分；**没有它们不许再写机制结论**。

#### 9.25.3 上游静默丢弃的精确行号；watermark 计数已存在但未打印（更正 §9.25.1 的「无计数」）

**① 行号复核**（我此前引用的 `:497-498` 有误）：
- `src/EtgMultiplayerSession.cs:441 if (slot < 0 || slot > MaxPeers) return;` —— 静默，无计数；
- `:488 ApplyRemotePose(byte[] data, …)` → **`:491 if (!RoomFootprintWire.TryRead(data, out footprint)) return;`** —— **静默，无计数（首要嫌疑）**；
- `:506 PoseAcceptResult accepted = player.poseGate.Ingest(…)` —— 五类拒绝计数都在这之后。

**② `SameSampleRevision` 并非「无计数」，而是「有计数但未打印」**（更正 §9.25.1 措辞）：
- `src/EtgMultiplayerProtocol.cs:1288 result.SameSampleRevision = true; Revisions++;`；同名类里还有 `DuplicateRejects++`（`:1281`）、`StaleRejects++`（`:1296`）、`NamespaceRejects++`（`:997/:1005/:1013/:1021`）与 `LastRejectReason`；
- 但 `[diag]` 只用 `p.poseGate.Watermark.HasPoseSeq/PoseSeq`（`src/EtgMultiplayerMod.cs:7678-7679`）⇒ **这些计数与 `LastRejectReason` 从未被打印**。
- ⇒ 最小修法从「新增计数」缩小为「**打印已有计数**」：`[diag]` 每远端追加 `rev=/dup=/stale=/nsRej=/lastReject=`；**零行为改动**。

**③ Q3 离线判定（按 sisyphus 给的摘要行序即可判，不必再跑）**：
- 带坐标仅 `seq=6/68/133`，其后 26 条无坐标且 `seq` 停在 156 ⇒ `hasPos` 早期为真、后段为假；
- 且 watermark 只在 `Watermark.Accept` 推进（`src/EtgMultiplayerProtocol.cs:1025`），`PoseSeq=156` 说明**曾接受**到 156，若该接受是正常路径则会置 `hasPos=true` ⇒ 现态 `hasPos=false` 只能是**之后发生过重置**（`:349-357` 清 `hasPos`）⇒ **三条带坐标样本在最后一次重置之前**；
- 由此推出：**重置后没有任何包进到 poseGate**（五类计数全 0）⇒ 它们死在 `:441`/`:491` 两处静默 `return` 之一（`:441` 与 `[s1]` 存在相矛盾 ⇒ 指向 `:491`）。

**④ 跨构建判别（未决，需窗口收据）**：若 A/B 两份 DLL 不同且 `RoomFootprintWire` 格式有变，则 100% 包在 `:491` 静默失败，整组症状自洽 ⇒ 属**跨版本静默丢包（健壮性缺陷，可记缺计数 + 明确 reject 原因）**。**当前我没有 B 侧构建收据**，我不下结论。

#### 9.25.4 核心症状：**方向不对称**（A→B 通、B→A 全丢）；行序判定：三条坐标样本在最后一次重置**之前**

**① 本窗三条补事实（sisyphus 从保留日志取，A/B 同一构建、同一次启动、同一 DLL）**：
- A `link=Connected` 29 条（另 3 条早期 `Listening`）；B `link=Connected` 29 条（另 1 条早期 `Connecting`）⇒ **会话建立成功**；
- A `envPoseIn:104/out:2708` ⇒ **A 发 2708、只收 104**；B `[s0 … seq=2729]` ⇒ B 收到 A 的 2700+ 姿态；
- ⇒ **A→B 方向正常，B→A 方向 104 个信封进入后全被丢**，且 poseGate 五类计数全 0 ⇒ 丢失发生在**计数分支之前的静默 `return`**。

**② 排除项（逐条）**：
- **跨版本 footprint 格式不兼容** ⇒ **排除**（同一次启动、同一 DLL，两侧同路径）；
- `:441 slot 越界` ⇒ 与 `[s1 …]` 存在相矛盾；
- `:445-447`（NaN/Inf 检查）⇒ 在 `if (IsClient)` 分支内，A 是主机，**不适用**；
- ⇒ 余下**唯一**已知静默路径：`src/EtgMultiplayerSession.cs:491 if (!RoomFootprintWire.TryRead(data, out footprint)) return;`。

**③ 行序判定（Q3，离线完成，不再挂「无法判定」）**：
- 带坐标仅 `seq=6/68/133`；其后（含末态）无坐标且 `seq` 停 156；
- watermark 只在 `Watermark.Accept` 推进（`src/EtgMultiplayerProtocol.cs:1025`），`PoseSeq=156` ⇒ 曾接受至 156；正常接受会置 `hasPos=true`（`:557`）⇒ 现态 `hasPos=false` 只能由**其后发生重置**解释（`:349-357` 清 `hasPos`、`lastPacketTime=-99`）；
- ⇒ **三条带坐标样本在最后一次重置之前**；重置后**没有任何包进入 poseGate**（五类计数 0）⇒ 卡在 `:491`（或 `:441`，已由 `[s1]` 排除）。

**④ 待办交接（本 lane 不动 `src`）**：
- 计数补丁提案（交给 `hephaestus-325-a1` 实现，属 #325 范围）：①`:491` 失败处 `poseDropFootprint++` + 首帧一条 `pose drop: footprint-read` 日志；②`:441` 处 `poseDropSlot++`；③`ApplyEnvelopedRemotePose` 入口（`:440` 之后、任何 gate 之前）`poseRx1++` 按 slot 分桶；④`[diag]` 打印**已有但未输出**的 watermark 计数：`rev=Revisions / dup=DuplicateRejects / stale=StaleRejects / nsRej=NamespaceRejects / lastReject=LastRejectReason`（`src/EtgMultiplayerProtocol.cs:1281,1288,1296,997-1021`；现仅打印 `seq=`，`src/EtgMultiplayerMod.cs:7678-7679`）。

`rebaselined:a6b820f→de8a41c→89bf7d2→a081604→ae8ab8a→69bcc85→32ed5e5, plan-updated:yes, plan-updated:2026-10-25 (format-gate PASS, P2 approved, §9 change record, §9.6 assertion rewrite, §9.7 probe compile obligation closed, §9.8 minos text fixes, §9.9 fixture, §9.10 main-runner precheck + N1-N5 bindings, §9.11 pin + final precheck)`