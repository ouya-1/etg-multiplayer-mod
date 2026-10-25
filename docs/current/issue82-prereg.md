# #82 枪弹魔眼 Beholster（普通二层）表现同步 — a2 定位与计划（PREREG）

| 项 | 值 |
|---|---|
| Issue | Gitea #82（attempt a2，执行 lane `hephaestus-82-a2`） |
| 工作树 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\82-a2` |
| 分支 | `wt/82-a2`（本 lane 唯一写分支） |
| 计划基线 | `996fe34cefbbaf56a39fe170d65fadfa1a60a490`（sisyphus 指定 base ≥ `996fe34`；lane 已 rebase） |
| 当前 main / gate-base | `84630d5614b6b0b29224d379f656f6419ccf470c`（epoch 67；lane 已 `git merge main`，含 #322 seed/identity、#82 observer、#80 判据、#86 route） |
| 基线状态 | main 含 #84 的 20 个 src WIP（用户授权合入，**#84 未验收、票仍 open**）；#82 产品源已合入 `89bf7d2`；本 lane 在 `6c9ce4d` 之后追加合规夹具、observer 与离线自证；Boss 身份/层/tileset 按资产表取；2026-10-25 已 merge `84630d56`（#322 GO-SEED-2 后） |
| 上游 | sisyphus（计划/签章/合入协调），minos（复核），prometheus（原生执行） |
| 本 lane 边界 | 定位 + 计划 → 产品实现 + 离线测试 + 合规夹具规划；主线编译由 sisyphus 做；不部署、不启动游戏、不跑原生、不合并、不改 Gitea 票 |
| 状态行 | `L82 | 待签章/待原生 | - | 需要:签章/原生/route | epoch_ack:24 | 阻塞:GO-82 route seed 未定 + 原生窗` |

> **基线声明（必须随证据保留）**：本计划的基线包含未验收的 #84 WIP（#84 票仍 open）。若 #84 日后被判失败/回退，本计划中依赖该基线的证据（尤其 `src/EtgMultiplayerBeholsterCharge.cs`、`src/EtgMultiplayerBosses.cs` 的现状描述）可能作废，需要按当时 main 重新定位；产品实现本身只依赖 Beholster 原生组件与 0xAD 既有线格式，不依赖 #84 的 Meduzi 专用分支。
>
> **候选身份口径**：本仓库构建不可按字节复现（同一源码两次构建的 DLL 字节与 sha256 不同，产物大小可能相同）。候选身份只记录 **构建时刻 + HEAD + rsp sha256 三元组**，DLL sha256 只记为该次构建事实，不宣称“同一候选 SHA256”。

---

## 0. 冻结令与合规夹具（2026-10-25，立即生效）

> sisyphus 转达 Lead 全量冻结：**所有原生窗冻结**（含已排队的 GO），直到夹具合规门通过。现有 `RealPlayBossPresentationBeholsterInstance.cs` 用 `AIActor.Spawn` 直生成 Boss（如 :1478），**不合规**，不得作为 #82 原生证据，也不得据此判产品 PASS/FAIL 或开窗。
>
> 本 lane 立即停止任何原生计划/排期；产品实现与离线测试照常推进（不占窗）。原生证据必须改用 `tests/fixtures/boss-presentation-beholster-room/` 的合规路线（见 3.2.D），并等 #86 的 route 基础设施落地后接入。

---

## 1. 定位（只读证据）

定位来源限定为：`decompiled/`（反编译运行时）+ 当前 main 的 `src/**` + 本票范围。未读取旧会话任务文档、旧计划、旧证据或旧候选分支。

### 1.1 原生装配：眼睛、瞳孔、六触手、六枪

| 事实 | 证据 |
|---|---|
| Beholster 用 `GetComponentsInChildren<BeholsterTentacleController>(true)` 收集触手数组，注册 `eyeSprite`/`pupilSprite` 为 body sprite，固定朝向 -90，订阅 `OnDamaged` | `decompiled/BeholsterController.cs:68-92`（字段 :7-66；`m_tentacles`、`eyeSprite`、`pupilSprite`、`chargeUpVfx`/`chargeDownVfx`、`m_laserBeam`） |
| 每根触手在 `Start` 里用序列化 `GunId` 实例化 `Gun`，挂到自己的 `transform.Find("gun")`，再 `Initialize(aiActor)`、`sprite.AttachRenderer(m_gun.sprite)`、给自己和枪加 outline、把自己注册为 body sprite | `decompiled/BeholsterTentacleController.cs:142-195`；`GunId` 字段 :28-29，公开属性 `Gun` :92 |
| 触手 `Update` 按朝向选 idle/shoot 方向动画、翻转、贴地/深度、把枪瞄向目标或激光中心（`HandleAimRotation`/`HandleSpriteFlip`） | `decompiled/BeholsterTentacleController.cs:197-284` |
| 本体 `Update` 只在 body clip 名含 `"idle"` 时写瞳孔局部位移，否则归零；`m_firingLaser` 时播放 `"eyelaser"` | `decompiled/BeholsterController.cs:94-138` |
| `LateUpdate` 由 body sprite 名经 `GetEyeSprite` 推导眼睛 sprite 名并 `SetSprite`，找不到则禁用 renderer | `decompiled/BeholsterController.cs:140-154,395-412` |
| 充能/开火/停火：`PrechargeFiringLaser`（charge 动画、锁朝向、`Play_ENM_beholster_charging_01`）、`ChargeFiringLaser`（`chargeUpVfx`、`Play_ENM_deathray_charge_01`）、`StartFiringLaser`（`Play_ENM_deathray_shot_01`）、`StopFiringLaser`（`Stop_ENM_deathray_loop_01`、`m_laserBeam.StopBeam`） | `decompiled/BeholsterController.cs:241-297`；光束协程 `FireBeam` :299-393 |
| 死亡时 `OnDamaged`：销毁充能 VFX、停激光、`DestroyBeam`，并**禁用每根触手子树下全部 Renderer** | `decompiled/BeholsterController.cs:213-239`（:230-238） |
| 入场是通用 `GenericIntroDoer`：`PreIntroAnim` 播 `introAnim` 或 `introDirectionalAnim`；`CameraIntro`/`Cleanup` 对全部子 renderer 做 `ToggleRenderers(false/true)` | `decompiled/GenericIntroDoer.cs:315-356,443-457`；`AIActor.ToggleRenderers` `decompiled/AIActor.cs:2077-2106` |
| 直接 `AkSoundEngine.PostEvent`（充能/死亡射线/停 loop）不被现有 authored-audio 钩子捕获 | `decompiled/BeholsterController.cs:243,252,278,291`；`src/EtgMultiplayerAuthoredAudio*.cs` 只挂 `tk2dSpriteAnimator`/`WarpClipToLocalTime`/`AIActor.HandleAnimationEvent`/`AudioAnimatorListener.HandleAnimationEvent` |

结论：普通二层 Beholster 的“六触手 + 六枪 + 眼 + 瞳”是**运行时由被禁用的组件创建的**，不是 prefab 上现成的渲染对象；客户端复制体只保留了 `tk2dBaseSprite` 等白名单组件，组件 `Start/Update` 不跑，因此既没有六把 `Gun`，眼睛/触手也不会动。

### 1.2 客户端副本的实际状态（当前 main）

| 事实 | 证据 |
|---|---|
| 客户端 spawn 后关闭所有 `MonoBehaviour`，仅白名单 `tk2dBaseSprite`、`PlayParticleSystemDuringBossIntro`、`AdditionalBraveLight` 保持 enabled | `src/EtgMultiplayerMod.cs:2474-2499` |
| 每帧从 0x10 采样 host 的根 `tk2dSpriteAnimator` clip index/frame，客机 `ApplyEnemyBodyFrame` 重新启用并播放/纠偏 | host 采样 `src/EtgMultiplayerMod.cs:3495-3576`；client `src/EtgMultiplayerMod.cs:4057-4146`；`TickEnemyGhosts` 无条件执行 :3896-3930 |
| 0xAD BossChildren 的 host 白名单**不含** `BeholsterController` | `src/EtgMultiplayerBossChildren.cs:59-71` |
| 0xAD 通用分支取“全部非 outline 子 `tk2dBaseSprite`”，专用分支只有 Cannonbalrog 双眼、MineFlayer 环、HighPriest 头/护符、Meduzi 爬行、BossStatue 眼 VFX | `src/EtgMultiplayerBossChildren.cs:166-241`；路径 `BossChildPath` :130-143；特殊路径 :243-269 |
| host 10Hz 采样每个 child：renderer enabled/active、flip、perpendicular、相对 actor 的 offset、euler z、lossyScale、HeightOffGround、color、crack 材质；client 建独立 sprite 副本并隐藏源 renderer，drop 时销毁 | `src/EtgMultiplayerBossChildren.cs:281-320,382-453,455-606,607-638` |
| 0xB2 充能 VFX 已在（host 钩 `BeholsterController.ChargeFiringLaser`，client 按 owner 重放 sprites；结束帧/超时收尾） | `src/EtgMultiplayerBeholsterCharge.cs:52-54,81,101-121,122-168,170-177,179+,327-351` |
| 停光束已在（`MimicBeam` 钩 `BeholsterController.LateUpdate`，捕获 `LaserBeam` 的 start/stop/cease；beam 为空或 actor 死时 cease） | `src/EtgMultiplayerMimicBeam.cs:26,136-137,150-159,186+`；GUID `4b992de5b4274168a8878ef9bf7ea36b` |
| 客户端 boss 入场镜头/血条/演出相位已由 0x70 驱动；`DrawBossIntroActors` 只给 GatlingGull 建替身；#84 为 Meduzi 新增了 client intro clip 特例 | `src/EtgMultiplayerBosses.cs:508,547,564,570,591,871-931,1026` |

**缺口事实（本 lane 选定路径）**：`grep -n "Tentacle|tentacle|eyeSprite|pupilSprite"` 在 `src/**` 为 0 命中；客户端 Beholster 复制体的眼/瞳孔/触手停在 prefab 默认帧，六把枪根本不存在；host 在 CameraIntro 把全部子 renderer 关掉时，客户端子 renderer 从未被关（`GenericIntroDoer` 不跑）⇒ 入场期间客户端反而能看到“悬空”的眼/触手。0xAD 是唯一现成且语义匹配的通道（有 host→client 的 renderer/transform/材质全量采样与销毁语义），无需新消息。

### 1.3 本 lane 选择与不做项

- **做**：普通二层 Beholster 的“附属物”路径——眼、瞳孔、六根触手本体 sprite、六把枪 sprite——在 N1–N5 的 host→client 镜像；覆盖入场隐藏/显示、战斗帧与瞄准、充能阶段（触手 cease + 枪口跟随）、死亡 teardown、退场清理。
- **不做（明确留给后续，不冒充通过）**：
  - G2 直发音频（`Play_ENM_beholster_charging_01` 等 4 个事件 + 入场 `Play_UI_boss_intro_01`/Boss Theme 直发）：现有 A 通道不捕获，需另立 audio 路径；本 lane 不改，票据因此保持 open。
  - N1 本体入场动画：0x10 已在协议层承载（host 采样 root clip/frame，client 播放），本 lane 不改代码，只作为“不回归”证据；原生证据单元格见 `3.4。
  - Glitch 双体 Beholster：不把普通二层结论外推到它；本 lane 的验收只声明普通二层路线。
  - 0x70 入场镜头/血条、0xB2 充能、MimicBeam 光束：不重写，只做回归。

---

## 2. N1–N5 × 六列矩阵（当前事实 / 本 lane 目标）

图例：**已有** = 现有通道已承载；**改** = 本 lane 要改；**未覆盖** = 已知产品缺口、本 lane 不处理（票仍 open）；**不回归** = 本 lane 不改、只验证没坏；**N/A** = 原生该阶段没有该内容（给出依据）。

| 阶段 | 身体动画 | 附属物（眼/瞳/六触手/六枪） | 粒子/拖尾/材质 | 光照/屏幕 | 镜头/UI | 音频/音乐 |
|---|---|---|---|---|---|---|
| **N1 入场**（`GenericIntroDoer` CameraIntro→…→Cleanup） | 已有：0x10 采样 root clip/frame（`Mod.cs:3495-3576`），client `ApplyEnemyBodyFrame`（`:4057-4146`）；不回归 | **改**：host `ToggleRenderers(false)` 使子 renderer 全关（`GenericIntroDoer.cs:443-457`/`AIActor.cs:2077-2106`），0xAD 采样 `shown=0` ⇒ client 副本隐藏；Cleanup 后恢复；六枪在入场时尚未开火，但对象已存在并应随本体隐藏/显示 | 不回归：入场粒子由 prefab 的 `PlayParticleSystemDuringBossIntro` 白名单组件本机播放（`Mod.cs:2474-2499`）；原生入场无充能 VFX（`BeholsterController.cs:241-297` 只在战斗行为里调用） | 不回归：房间光照/屏幕效果走世界/房间同步；副本保留 `AdditionalBraveLight`（`Mod.cs:2493-2497`）；本 lane 不改 | 已有：0x70 相位 `flags`、client `BeginClientBossIntro`/`EndClientBossIntro`（`Bosses.cs:547,564,895,931`）、BossCard/血条；不回归 | 未覆盖：`GenericIntroDoer` 直发 `Play_MUS_Boss_Theme_Beholster`/`Play_UI_boss_intro_01`（`GenericIntroDoer.cs:34,360,563`），A 通道不捕获；G2，不在本 lane |
| **N2 战斗** | 已有：0x10；不回归 | **改**：眼/瞳/6 触手本体/6 枪共 14 个 source，10Hz 全量镜像（frame/offset/flip/scale/color/HeightOffGround）；替代当前“冻结 + 无枪” | 已有：0xB2 充能 VFX（`BeholsterCharge.cs`）；材质/outline 由 0xAD 的 crack 材质与副本 outline 跟随；不回归 | 不回归：同上 | 已有：0x70 血条/相位；不回归 | 未覆盖：`Play_ENM_beholster_charging_01`/`Play_ENM_deathray_charge_01`/`Play_ENM_deathray_shot_01` 直发（`:243,252,278`）；G2 |
| **N3 相位转换/充能→激光→恢复** | 已有：0x10（charge/eyelaser clip 同步）；不回归 | **改**：触手 `CeaseAttack`/aim 变化、眼睛 `eyelaser` 换帧、枪口朝向在 0xAD 帧里体现 | 已有：0xB2 chargeUp/chargeDown；停光束 `MimicBeam` cease（beam 空/actor 死）；不回归 | 不回归：同上 | 已有：0x70 相位 + 血条；不回归 | 未覆盖：`:252,278,291` 直发；G2 |
| **N4 死亡** | 已有：0x1A/0xA4 死亡与 0x10 收尾；不回归 | **改**：`OnDamaged` 关掉每根触手子树所有 Renderer（`:230-238`）⇒ 0xAD `shown=0` ⇒ client 副本隐藏；随后 actor 退役 `DropBossChildren` 销毁副本与合成枪 | 已有：`OnDamaged` `chargeUpVfx.DestroyAll()/chargeDownVfx.DestroyAll()`（`:221-222`），BE 收尾；`DestroyBeam`（`:224-228`），MimicBeam cease；不回归 | 不回归：死亡演出/黑屏由现有 death/0x70 通道；不改 | 已有：BossDeathView/血条退役；不回归 | 未覆盖：死亡直发音频（`HealthHaver` 直发）；G2 |
| **N5 退场/换层** | 已有：退役；不回归 | **改**：`ClearBossChildren`（`Bosses.cs:1026`）+ `DropBossChildren`（`:607-638`）销毁全部 `EtgmBossChild_*` 副本；本 lane 额外释放字典里的合成枪对象（无残留） | 已有：BE 结束、MimicBeam 清理、换层清理；不回归 | 不回归：换层清理既有 | 已有：血条/演出清理；不回归 | 未覆盖：`Stop_ENM_deathray_loop_01`（`:291`）直发；G2 |

> 矩阵中“未覆盖”格不因本 lane 产品改动变绿；票据验收需等 G2 音频路径另立任务/或由 sisyphus 裁定范围。

---

---

## 3. 计划（六项）

### 3.1 允许路径（Allowed paths）

1. `docs/current/issue82-prereg.md`（本文件）。
2. 已批准的产品/离线测试路径：`src/EtgMultiplayerBeholsterChildren.cs`（新）、`tests/BossChildrenCoverageTests.cs`、`tests/test_boss_child_coverage.ps1`、`tests/BeholsterChildrenPathTests.cs`（新）、`tests/test_beholster_children.ps1`（新）。
3. **合规夹具（规划；等 #86 route 基础设施，本轮不落盘）**：`tests/fixtures/boss-presentation-beholster-room/**`（由模板生成；含 `fixture.json`、`run.ps1`、`RealPlayBossPresentationBeholster.cs`、`issue-registration.md`、`README.md`）。
4. 不写：`src/EtgMultiplayerBossChildren.cs`（令牌队列已由 sisyphus 取消，恢复 #93→#77）、`src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerBosses.cs`、`src/EtgMultiplayerBeholsterCharge.cs`、`src/EtgMultiplayerMimicBeam.cs`、`src/EtgMultiplayerProtocol.cs`、`src/EtgMultiplayerBossChildrenWire.cs`、`src/EtgMultiplayerReplicaParts.cs`、`tests/RealPlayBossPresentationBeholsterInstance.cs`、`tests/analyze_beholster_presentation.py`（本轮不改；待 #86 收据 schema 稳定后另行报批）、共享 runner/夹具、主树任何文件、他人分支、Gitea 票。

### 3.2 write_files（逐文件改动点）

**A. `src/EtgMultiplayerBeholsterChildren.cs`（新，partial class `EtgMultiplayerPlugin`，约 500 行；自装、不改共享文件）**

- **自装入口**：`[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] private static void BeholsterChildBootstrap()`。不用 partial class static ctor（时机/顺序不可控、异常会变 TypeInitializationException）。
- `InstallBeholsterChildHooks()`：静态闩锁 `installed/failed`，Harmony id `etgm.beholster.children`；六处 `Harmony.Patch` 一次装完；幂等；任何异常 catch 后 `Debug.LogWarning("BEHOLSTER-CHILDREN installed=0 ...")` 并停手（六处全不生效 = 旧行为）。
- `UninstallBeholsterChildrenHooks()`：`UnpatchSelf()`，留作生命周期接口（不修改 `Mod.Awake`）。
- **六个 hook**（每个都先过 `actor.EnemyGuid == "4b992de5b4274168a8878ef9bf7ea36b"` **且** `GetComponent<BeholsterController>() != null` 的双闸门；非 Beholster 完全放行原方法，保留其它 Boss 的行为）：

| 目标方法 | 方式 | Beholster 行为 |
|---|---|---|
| `HasMirroredBossChildren(AIActor)` | prefix | 双闸门命中 ⇒ `__result=true` 并跳过原方法（原方法不加 Beholster 分支） |
| `BossChildSources(AIActor)` | prefix | 双闸门命中 ⇒ `__result=BeholsterChildSources(actor)`，跳过原方法 |
| `BossChildSourcePath(tk2dBaseSprite, AIActor)` | prefix | 双闸门命中 ⇒ `__result=BeholsterChildSourcePath(source, actor)`，跳过原方法 |
| `GetBossChildren(int, AIActor)` | prefix | 未就绪 ⇒ `__result=new BossChildren{actor,valid=false}`、**不缓存、不打 mapped 日志、下一帧重试**；就绪 ⇒ 记录 `id` 放行原方法 |
| `DropBossChildren(int, bool)` | postfix | 按 `id` 释放该 actor 的合成枪与 set；非 Beholster 无匹配即 no-op |
| `ClearBossChildren()` | postfix | 清空全部 Beholster 子对象 set 与合成枪；非 Beholster no-op |

- **14 个 source 的顺序与路径**：eye、pupil、t0.body、t0.gun … t5.body、t5.gun；路径 `$etgm-beholster/eye/`、`.../pupil/`、`.../tentacle/<0..5>/body/`、`.../tentacle/<0..5>/gun/`。纯函数 `BeholsterChildPath(int kind,int index)` 可离线提取。
- **host 就绪**：`eyeSprite`/`pupilSprite` 非空；`GetComponentsInChildren<BeholsterTentacleController>(true)` 恰 6 根，按层级 path 排序（`GetSiblingIndex` 稳定键）；每根 `sprite != null`、`Gun != null && Gun.sprite != null`。
- **client 就绪与合成枪**：同样 6 根；`EnsureClientBeholsterGuns` 为每根在 `transform.Find("gun")` 下建 `EtgmBeholsterGun<i>`：`PickupObjectDatabase.GetById(tentacle.GunId)` → `Gun.sprite`（回退 `prefab.GetComponentInChildren<tk2dSprite>(true)`）→ `tk2dSprite.AddComponent(go, asset.Collection, asset.spriteId)`，复制 sorting layer/order、`IsPerpendicular`、`independentOrientation`、`ignoresTiltworldDepth`、`depthUsesTrimmedBounds`、`HeightOffGround`、color、override material、`SpriteOutlineManager.AddOutlineToSprite`，并立刻关闭该对象全部 Renderer（等 0xAD 第一帧再按 host 状态显示）。
- **完整性闸门**：14 个 source 必须两两不同；14 个 `BossChildrenWire.Key(path + "#0")` 必须两两不同；任一缺失/重复 ⇒ `ready=false`，返回 null，**不缓存半成品**；下次调用重试（client 合成枪保留复用）。
- **释放**：`ReleaseBeholsterChildSet` 销毁合成枪 GO 并从两个字典移除；`DropBossChildren` postfix 按 id、`ClearBossChildren` postfix 全清。
- **诊断（有界）**：成功一次 `BEHOLSTER-CHILDREN installed=1 guid=...`、每 actor 一次 `beholster children ready id=... owner=host|client parts=14`；skip/gun 缺失最多 3/6 条；未就绪不打 `mapped` 日志。
- **深度不确定项**：`src/EtgMultiplayerBossChildren.cs:536-540` 的 `ignoresTiltworldDepth` 是局部表达式，Harmony 无法只改这一行；本 lane 先按 0xAD 通用 `true` 走，原生若枪/触手深度错误，再向 sisyphus 申请 BossChildren 令牌只改这一处，不预支。

**B. 共享文件零改动（原六处编辑取消）**

- `src/EtgMultiplayerBossChildren.cs` 保持 main 原样；本 lane 不写它，BossChildren 令牌队列恢复为 #93→#77。
- 原计划对 `HasMirroredBossChildren`/`BossChildSources`/`BossChildSourcePath`/`BroadcastBossChildren`/`TickBossChildren`/`DropBossChildren`/`ClearBossChildren` 的追加全部改由 A 的 prefix/postfix 实现；非 Beholster 行为不变。
- `GetBossChildren` 的未就绪短路只返回 `valid=false`，调用点原有的 `if (!children.valid) return/continue` 语义即可阻止缓存与广播；不需要改调用点，也就不会产生 `mapped` 日志。

**C. 离线测试（不依赖游戏、不编译整个产品）**

- `tests/BossChildrenCoverageTests.cs` + `tests/test_boss_child_coverage.ps1`：**保持现有提取与所有正反例/变异不变**（原方法仍不加 Beholster，覆盖测试继续证明其它 Boss 不被误纳入）；不把新 hook 行为塞进该提取测试。
- `tests/BeholsterChildrenPathTests.cs` + `tests/test_beholster_children.ps1`（新）：
  - 从源码提取纯函数 `BeholsterChildPath`，csc 编译后断言：eye/pupil 互异；6 body + 6 gun 共 14 个路径两两互异；索引 -1/6/99 返回空串且不抛；路径不含 `#`；前缀统一。
  - 静态合同扫描（PowerShell 正则/字符串）：文件含 `RuntimeInitializeOnLoadMethod`、`BEHOLSTER-CHILDREN installed=0`、`UnpatchSelf`、普通 Beholster GUID `4b992de5b4274168a8878ef9bf7ea36b`、六个 `Harmony.Patch`、四个 `__result` prefix、`beholsterChildSets`/`beholsterClientGuns`、`valid = false`、`installed=1`；且 `src/EtgMultiplayerBossChildren.cs` 不含 `BeholsterChild`/GUID（证明共享文件零改动）。
  - 不真正运行 Harmony/Unity；用 fake 类型只编译纯函数。
- 回归：`tests/test_beholster_charge.ps1`、`BossChildrenWireTests`（0xAD 编解码/上限）保持原样跑通；不新增游戏内自动化。

**D. 原生证据：合规夹具（只规划；等 #86 route 基础设施落地后接入）**

- **不合规现状（禁止再用）**：`tests/RealPlayBossPresentationBeholsterInstance.cs` 在 `AIActor.Spawn` 直接生成 Boss（:1478 附近），绕开“电梯直达 → 双端集合 → 真实 Boss 门”；自冻结令起不得作为 #82 证据。本 lane 不写该文件。
- **目标夹具**：`tests/fixtures/boss-presentation-beholster-room/`，必须由 `tests/fixtures/boss-presentation-template/new_fixture.ps1` 生成（唯一合规范例：`tests/fixtures/boss-presentation-gorgun-room/`）：
  `new_fixture.ps1 -BossSlug beholster -Issue 82 -BossGuid 4b992de5b4274168a8878ef9bf7ea36b -TargetFloor 2 -ExpectedRoomName BeholsterRoom01 -BossType Beholster -ObservationSeconds 120`
  ⇒ `testId=boss-presentation-beholster-room`、`mode=native-elevator-direct-boss-room`、`bossType=Beholster`、`targetFloor=2`、`expectedRoom.namePattern=BeholsterRoom`、`allowed=['BeholsterRoom_AG&D_04']`。
- **房间名证据**：`tests/FourPlayerParitySweepScenario.cs:679-684` 实测注释确认第 2 层会生成 `BeholsterRoom01`（BOSS / FLOOR_BOSS），并把它与 `BlocknerMinibossRoom03`（MINI_BOSS）区分；`tests/scenarios.json` / `decompiled/BeholsterController.cs:68-92` 的 `DoubleBeholsterRoom01` 只属于 Glitch 双体（#83），不在本票普通路线。
- **合规 7 条映射**：
  - (a) 独立具名目录 + 模板生成：见上；`issue-registration.md` 含精确 `test_id`。
  - (b) `fixture.json` `mode=native-elevator-direct-boss-room`；生成的 `run.ps1` 第 15 行强制该 mode，preview 固定 `transport=descend:warp-elevator`、`floorProgressionSwitches=(none)`、`normal-room-combat=false`、`characterAttack=unchanged`；wrapper 不传 `-FloorProgression`（probe :216-223/:641 会拒绝），不使用 `floor-progression.json`。
  - (c) 路径：原生电梯直达目标层 → A/B 在电梯口集合（`RealPlayBossRoomEntry.Gather`）→ 真实 Boss 门进入；共享 fixture 流程 `RealPlayBossPresentationFixture.cs:1554-1698` 负责；**不直接 Spawn、不 WarpToPoint、不 Teleport、不清普通房、不打小怪、不跑 RunFloorProgression、不 pin**（`BossFixtureForbiddenTransport` 检查 `-etgm-floor-progression`/`startFloor>1`）。
  - (d) 共享驱动保留原角色持枪/瞄准/移动/原生扳机与弹道伤害；`BossFixtureKillBoss`/`BossFixtureObserveClientFight` 走原生伤害链；observer 只加表现证据，不另写攻击。
  - (e) observer `BossPresentationFixtureObservation.status` 默认 `INCOMPLETE(native-presentation-not-implemented)`；到达/击杀/exit 0 都不算通过；同一时刻只跑本任务一个窗。
  - (f) 双端都写 `projectile-instance.json` 的 `roomEntry`；wrapper 校验 `room.roomName == BeholsterRoom01`、`room.bossGuid == 4b992…`、`transport.normalRoomsCleared==0`、`transport.pinUsed==false`、`transport.forbidden=="none"`、`fourLines.room/gather/introCardBar==true`。
  - (g) 双端收据同一目录：`run.ps1` 从 `Out/A`、`Out/B` 读取；analyzer 改 direct-first（`root/<role>` 优先，回退 `root/native/<role>`）并输出实际 layout。
- **driverFiles 静态扫描（自判 NONCOMPLIANT）**：生成/修改后的 driver 与 `run.ps1` 若出现 `AIActor.Spawn`、`WarpToPoint`、`Teleport`、`DirectSpawn`、`goto` 等绕过词，立即标 `INVALID(fixture-noncompliant)`，不得开窗；扫描结果写入 PREREG/回执。
- **观察字段（接入时）**：只在 observer 的 `SampleBeholsterPresentation`/阶段回调里读 client replica 的 `bossChildren` 字典（maps、parts、path 分解 eye/pupil/bodies/guns、shown、spriteId、offset、shotFrame），写入 `roomEntry.observation`（或 `presentation`）新字段；不新建大表、不改既有 1Hz 采样口径；默认 INCOMPLETE。
- **analyzer（暂不改）**：等 #86 收据 schema 稳定后，按 sisyphus 条件改 direct-first + layout preflight、字段缺失 UNCOVERED、零改既有判据/阈值；当前没有合规收据，先不写 analyzer，避免用旧格式伪造通过。
- **路线可行性（GO-SEED-2 更新）**：默认 seed `892748981` 的二层是 `MeduziRoom01`，不是 Beholster；GO-SEED-2 实测 `2:3:fresh` 与 `2:10:fresh` 都到 `BeholsterRoom_AG&D_04`（guid 命中、`placed=1`）。本批取 `2:3:fresh`，`2:10` 只作 PREREG 备用；`pinBossRoom=false`，共享表新增 `2:3:fresh` 后 `seedBaseline=matches`；详见 §3.4.2。
- **#83 边界**：Glitch 双体 `DoubleBeholsterRoom01` 不在本票；普通 GUID 闸门不向 Glitch 外推。

**E. 本轮执行结果（2026-10-25，离线；原生仍冻结）**

- **#86 已进 main**：main = `6c9ce4d502af6fd1755ef86d1861bfbba66941a0`（epoch 15），`new_fixture.ps1` 已含 F1 修复与 route v2；本 lane 已 rebase 到该 main。
- **夹具生成**：夹具由 **main 的** `tests/fixtures/boss-presentation-template/new_fixture.ps1` 生成；以 main 生成器复演输出与 lane 夹具 `diff -ru` 为 0（main 已含 #86 全部内容）。#86 worktree `12ccc62` 只作历史记录，不再作为当前生成器身份比较。临时模板副本 `.template-86-a3`、`.beholster-fixture-from-86` 已删除，未入 commit。
  命令：`new_fixture.ps1 -BossSlug beholster -Issue 82 -BossGuid 4b992de5b4274168a8878ef9bf7ea36b -TargetFloor 2 -ExpectedRoomName BeholsterRoom01 -BossType Beholster -ObservationSeconds 120`
  产物：`testId=boss-presentation-beholster-room`、`bossType=Beholster`、`targetFloor=2`、`expectedRoom.namePattern=BeholsterRoom`、`allowed=['BeholsterRoom_AG&D_04']`、`seed=3`、`saveMode=fresh`、`pinBossRoom=false`、`bossGuidSeen=4b992de5…`、`bossPlacedCount=1`、`mode=native-elevator-direct-boss-room`；`route.json` 的 2 步（elevator floor 2 + boss-door floor 2/Beholster GUID）与 `fixture.route` 完全一致；`run.ps1` 的 `FloorCount=2` 是硬编码契约，不绑定 targetFloor。GO-SEED-2 后 `seedBaseline` 指向 `2:3:fresh` 的 `BeholsterRoom_AG&D_04 / 52C6F13C`，2:10 只作备用候选；`namePattern` 保留前缀兜其它变体（见 §3.4.2）。
- **observer 实现**：`tests/fixtures/boss-presentation-beholster-room/RealPlayBossPresentationBeholster.cs` 已替换骨架，只读采样：host 的六 `BeholsterTentacleController`/`Gun`/`GunId`/sprite、`eyeSprite`/`pupilSprite`、`LaserActive`/`FiringLaser`/`LaserBeam`、`HealthHaver`；client 的 `bossChildren` 14 part 路径（`$etgm-beholster/...`）、`beholsterClientGuns`、`chargeViews`、replica 根动画与 `BossFixtureBarVisible`；共享 intro/phase 字段。所有 N1–N5 只写读数，状态固定 `INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)`，不因到达/击杀/包到达自动 PASS。observer 本身不含 `AIActor.Spawn`/`WarpToPoint`/`Teleport`，不新增攻击路径。
- **离线编译门（main 链路）**：工作树嵌套在 `.claude/worktrees`，main runner 的 `$game` 会解析错；因此在游戏根建立 detached gate `G:\...\etgm-82-a2-compile`（HEAD=`6c9ce4d`），复制夹具后运行 **main** `tests/run_real_play_probe.ps1 -CompileOnly`，`ProductPath=multiplayer_mod/build/EtgMultiplayerMod.dll`（当前 main 产物）：`COMPILE_OK`、`cscExit=0`、`sources=133`、`fixtureIncluded=true`、observer driver warning 0。gate 与输出只用于预检，**不是**原生验收，清理见收尾。
- **路线门**：`Get-BossRoutePlan`（main `ProbeBossRoutePlan.ps1`）返回 `Legacy=false`、`Required=true`、`RoutePlanSha256=702b4b15daf6fafefc4cd886cfcb64db6c1d281292ed826c735ca71c915fc5fe`、driver scan `clean=true`；`tests/test_boss_route_plan.ps1` `pass=16 fail=0`。
- **已知基线红（非本 lane 引起）**：`tests/test_boss_presentation_fixture.ps1` 在 main `ae8ab8a` 上 `checks=27`，失败 `unchanged-attack:BossFixtureKillBoss` 与 `unchanged-attack:BossFixtureObserveClientFight`；在 clean main gate 复现同一结果，未由本 lane 的夹具/observer 修改触发。已报 sisyphus，避免把它误记为 #82 回归。
- **原生状态**：仍为冻结；本 lane 不启动游戏、不排窗、不写 Gitea、不把 #82 结论外推到 Glitch 双体（#83）。

### 3.3 watch_files（只读监视，不改）

- `src/EtgMultiplayerMod.cs`：`2474-2499` 组件关闭、`2563` `ScheduleReplicaBodyParts` 调用、`3495-3576` host 采样、`4057-4146` client 播放、`3896+` ghost tick。
- `src/EtgMultiplayerBossChildren.cs`：`59-71`、`166-241`、`243-269`、`281-320`、`382-453`、`492-638`（**只读；本 lane 不写**）。
- `src/EtgMultiplayerBosses.cs`：`508/547/564/570/871-931/1026`（入场/退场/BossChildren 清理）。
- `src/EtgMultiplayerBeholsterCharge.cs`、`src/EtgMultiplayerMimicBeam.cs`：充能/光束现状（回归，不改）。
- `src/EtgMultiplayerProtocol.cs:563`（Revision=139）、`src/EtgMultiplayerBossChildrenWire.cs:8-12`（0xAD/MaxParts/PartsPerPacket）。
- `tests/run_real_play_probe.ps1`、`tests/RealPlayProbe.cs`、`tests/RealPlayBossPresentationFixture.cs`、`tests/RealPlayBossRoomEntry.cs`、`tests/fixtures/boss-presentation-template/**`、`tests/fixtures/boss-presentation-gorgun-room/**`：共享 runner/夹具与唯一合规范例，只读。
- `tests/RealPlayBossPresentationBeholsterInstance.cs`：**只读，标为非合规反例**，不作为证据来源。
- `decompiled/BeholsterController.cs`、`decompiled/BeholsterTentacleController.cs`、`decompiled/GenericIntroDoer.cs`、`decompiled/AIActor.cs`：身份证据，只读。
- main HEAD 由 sisyphus 推进时重新对齐（fetch + ff/rebase 按令），并复查上述落点行号。

### 3.4 验收映射（每个单元格如何被证明）

| 验收单元 | 证明方式（离线/原生） | 失败判据 |
|---|---|---|
| 合规门（先于任何产品判定） | 原生：新夹具 `boss-presentation-beholster-room`；7 条 a–g 全满足；driverFiles 静态扫描无绕过词；双端同一目录收据 | 任一不满足 ⇒ `INVALID(fixture-noncompliant)`，不得判产品 PASS/FAIL、不得开窗 |
| Boss 身份/路线（资产表） | `docs/current/boss-asset-table-20261025.md:53` #82 verified：层 2 / `GUNGEON` / guid `4b992de5b4274168a8878ef9bf7ea36b` / 房名 `BeholsterRoom01`；本夹具 `fixture.json` 与 `route.json` 使用同一组值 | 与表不一致 ⇒ `INVALID(fixture:asset-table-mismatch)` |
| `n2.attached.client` 14 parts（眼1/瞳1/体6/枪6） | 离线：`BeholsterChildrenPathTests` 路径 14 唯一 + 静态合同；原生：合规夹具 `observation` 的 `parts`/path 分解 | parts≠14 或 path 分解不符 ⇒ 单元格失败 |
| 眼/瞳/触手/枪 跟随帧与位置 | 原生：合规夹具同一采样行内 `spriteId`/`offset` 与 host 相位/激光状态对齐；战斗段至少两个不同 `spriteId` 或 offset 变化 | 全窗口恒定（冻结）⇒ 失败 |
| 枪对象真实存在 | 原生：`guns==6` 且每把 `spriteId>=0`、renderer 由 0xAD 控制；产品日志 `parts=14` | guns<6 ⇒ 失败 |
| N1 入场隐藏/显示 | **A 类：入场段不可判 PASS**（见下一行自证）；只记录 host/client intro phase/shown 读数，门回执固定 `UNCOVERED(product-gap:client-boss-intro-gull-only)`[^gullonly]；不把 intro 读数用于 PASS | 入场段被判 PASS 或未记 `UNCOVERED` ⇒ 收据无效 |
| **客机入场回放入口自证（A 类，Lead 2026-10-25）** | **A：本 Boss 无专属客机入场通道；现有两条客机入场通道是 Meduzi（`Bosses.cs:598` 调 `TryStartClientMeduziIntro`，`:880-886` 定义，门槛 `MeduziIntroDoer`）与 GatlingGull 通用回放（`:199` bit3 仅 gull、`:223-229` 仅 `gullAnimator` 填三字段、`:599` `(flags & 9) != 9` 早退）；Beholster 走通用路径，通用回放仅对 GatlingGull 生效 ⇒ 入场段不可判 PASS。** 门判据：强制记 `UNCOVERED(product-gap:client-boss-intro-gull-only)`，不得因到达/击杀/收据 exit 0 判 PASS。grep 证据：`grep -n Gorgun src/EtgMultiplayerBosses.cs` = 0；`grep -n 'Beholster.*Intro|Intro.*Beholster' src` 未发现 Beholster 专属入场实现（`EtgMultiplayerBeholsterCharge.cs:148` 的 `MimicIntro` 是 Mimic 充能素材，不是 Boss 入场回放）。 | 入场段判 `UNCOVERED`，不得判 PASS；若未来 Gull-only 泛化落地，重开 PREREG 改判。 |
| N3 充能/停光束期间触手状态 | 原生：charge cycle 行内 `bodies` shown/帧变化；停光束后回 idle | 充能期冻结 ⇒ 失败 |
| N4 死亡 teardown | 原生：死亡后 `shown==0`；无残留 `EtgmBossChild_*`；screenshot `death` | 死亡后仍可见 ⇒ 失败 |
| N5 退场清理 | 原生：换层后 `maps==0`、无合成枪 GO | 残留 ⇒ 失败 |
| 不回归（本体/充能/光束/血条） | 现有 `analyze_beholster_presentation.py` 既有单元格保持通过（analyzer 适配后）；不做阈值放宽 | 任一既有单元格转红 ⇒ 回退产品改动 |
| 依赖/线格式 | 离线：`BossChildrenWireTests`（0xAD 编解码、>MaxParts 拒绝）；Revision=139 不变 | 编译或单测失败 ⇒ 停止 |

[^gullonly]: token 名沿用历史命名 `gull-only`；实际语义 = 该 Boss 无专属客机入场通道、通用回放仅对 GatlingGull 生效。现有两条客机入场通道：Meduzi 专属（`Bosses.cs:598,880-886`）与 GatlingGull 通用（`:199,:223-229,:599`）；Gorgun 在 `Bosses.cs` 无专属入口（`grep -n Gorgun` = 0）。

### 3.4.1 观察器离线自证（Lead 2026-10-25 硬规则）

本票票面无 P0–P6 字段；按票面覆盖 N1–N5。实现位置：observer `tests/fixtures/boss-presentation-beholster-room/RealPlayBossPresentationBeholster.cs:549`（汇总入口）、`:613-617`（N1–N5 赋值）、`:676-805`（可抽取的 summary contract）；driver 生命周期 `:133-197`，log formatter `:640-674`；自检 fixture 为 `tests/beholster-observer-selfcheck/BeholsterObserverSelfCheck.cs`，离线门为 `tests/test_beholster_observer_offline.ps1`。

| 字段 | 观察器实现（行号）与判据 |
|---|---|
| N1 | `:752`；`IntroPhasePresent = BossFixtureIntroSeen`。逐项检查 `introSeen/start/end/clientPhases/clientIntroSprites/hostBodyClip/clientBodyClip/hostEyeClip/clientEyeClip/hostEyeSeen/hostPupilSeen` 真实值。 |
| N2 | `:763`；`CombatPhasePresent = BhHostSeen || BhClientSeen`。逐项检查 host `tentacles first/max`、`guns/visible/attached`；client `parts first/max`、`tentacles/bodyPaths/gunPaths/gunsAttached/guns/visible`。 |
| N3 | `:774`；`TransitionPhasePresent = 任一 host laser/beam 或 client charge 标志/views>0`。逐项检查 host `laserStart/stop/beam/edges`；client `chargeStart/stop/edges/views/parts/visible`。 |
| N4 | `:783`；`DeathPhasePresent = BhHostDeathSeen || BhClientDeathSeen`。逐项检查 host `death/tentaclesAtDeath/gunsAtDeath/eyeAtDeath/pupilAtDeath`；client `death/partsAtDeath/visibleAtDeath`。 |
| N5 | `:791`；`ExitPhasePresent = BhHostRetired || BhClientRetired`。逐项检查 `hostRetired/clientRetired/barVisible/hostMapRetired/clientMapRetired/samples`。 |

- **合成帧序列**：`BeholsterObserverSelfCheck` 离线构造 5 个相位（intro/combat/transition/death/exit），每个字段有独立断言；`fields=48`。相位没发生才输出 `unobserved(phase-absent:N1..N5)`（本自检 5 条）。
- **禁止 not-implemented**：`Implemented=false` 时 `BeholsterObservationSummary.Build` 直接抛 `InvalidOperationException`，不会输出 `unobserved(not-implemented)`；负控已断言。
- **负控**：`missing-complete`、`not-implemented`、`missing-N1-clip`、`missing-N5-map` 四个输入缺失/破坏用例均必须显式抛错（不是静默 0、不是崩溃）——`negativeControls=4`。
- **离线门原始输出**（`pwsh -NoProfile -File tests/test_beholster_observer_offline.ps1`；该门已接入 `tests/test_beholster_children.ps1` 的 static/self-check 门）：

```text
negative missing-complete -> InvalidOperationException:missing observation fields
negative not-implemented -> InvalidOperationException:unobserved(not-implemented) is forbidden
negative missing-N1-clip -> InvalidOperationException:missing observation field: N1.hostBodyClip
negative missing-N5-map -> InvalidOperationException:missing observation field: N5.hostMapRetired
BEHOLSTER-OBSERVER LIFECYCLE STATIC PASS
OBSERVER_SELFCHECK PASS checked=57 failed=[]
frames=5 fields=48 phaseAbsent=5 negativeControls=4
OBSERVER_OFFLINE PASS checked=57 failed=[]
OBSERVER_SOURCE location=tests/fixtures/boss-presentation-beholster-room/RealPlayBossPresentationBeholster.cs:549 contract:676
```

`unobserved(phase-absent:N1..N5)` 与 `unobserved(not-implemented)` 的区分由 `Build` 的相位标志和 `Implemented` 门共同保证；后者被禁止出现在收据中。

**`phaseAbsent=5` 的逐相位映射**（自检每次只关闭一个相位标志；native 只能在同一条条件真实成立时使用）：

| phaseAbsent | 相位（字段） | 观察器条件 | 为什么允许 / 边界 |
|---|---|---|---|
| N1 | intro | `BossFixtureIntroSeen == false` | 观察窗在 intro 结束后才接上，或该次 Boss 没有 intro 触发；只表示入场段不可判，不判 PASS（且本票 A 类入场本就 `UNCOVERED`）。 |
| N2 | combat | `BhHostSeen == false && BhClientSeen == false` | 窗口在 Boss 可见前结束；若 `roomEntry` 已成立但 boss 缺失，必须记 `INVALID(fixture:boss-missing)`，不得用 `phaseAbsent`。 |
| N3 | transition | 无 host laser/beam，且无 client charge 标志/views | 窗口内没有发生 charge/laser 相位（Boss 未选到该行为或提前死亡）；只是“没发生”，不判 PASS。 |
| N4 | death | `BhHostDeathSeen == false && BhClientDeathSeen == false` | 窗口在击杀前超时退出；只表示死亡段未发生，不判 PASS。 |
| N5 | exit | `BhHostRetired == false && BhClientRetired == false` | 窗口在退役/换层前结束；只表示退场段未发生，不判 PASS。 |

上述 5 条是自检的 5 个独立 empty case；native 收据若出现 `unobserved(phase-absent:N1..N5)`，`notes` 必须同时给出对应 phase flag 的真实读数与窗口结束原因，否则按缺失处理。

### 3.4.2 GO-82 修复：seed/route、driver 接线与判据词表

**seed→房间映射（只写已实测/已核，不猜）**

| floor:seed:saveMode / 输入 | 实测房间 | dungeonSha | 证据 | 结论 |
|---|---|---|---|---|
| `2:3:fresh` | `BeholsterRoom_AG&D_04` | `52C6F13C` | GO-SEED-2 实测（sissyphus 2026-10-25T10:20） | **主 seed**，写进 fixture |
| `2:10:fresh` | `BeholsterRoom_AG&D_04` | `51BB057A` | GO-SEED-2 实测（同上） | **备用候选**，只入 PREREG，不进 fixture |
| `2:892748981` | `MeduziRoom01` | `268572BE` | #84 原生窗 | 默认 seed 不命中 Beholster，不沿用 |
| `3:35069069`（AG&D 模式） | `BeholsterRoom_AG&D_02` | — | 历史主机日志 | 旧 AG&D 历史证据，不作 GO-82b 主 seed |

- **GO-SEED-2 判据**：`2:3` 与 `2:10` 都实测到 `BOSSROOM BeholsterRoom_AG&D_04 guid=4b992de5b4274168a8878ef9bf7ea36b placed=1`；本夹具取 `seed=3 / saveMode=fresh`，`2:10` 仅作 PREREG 备用。
- **房间判据**：`expectedRoom.namePattern='BeholsterRoom'` **必须保留**，`allowed=['BeholsterRoom_AG&D_04']` 是本次实测变体；不能只写枚举而丢前缀。
- **身份判据**：`bossGuidSeen=4b992de5b4274168a8878ef9bf7ea36b` 且 `bossPlacedCount=1`；负控：改 `bossGuid` ⇒ `INVALID(fixture:boss-guid-mismatch)`，改 `namePattern` ⇒ `INVALID(fixture:seed-baseline-diverged)`。
**共享表本批变更（原值 / 现结论 / 依据）**

| 项 | 原值 | 现结论 | 依据来源 |
|---|---|---|---|
| `2:3:fresh` | 表中无行；#322 `7e38d549` 用 `pinBossRoom=true`，route plan 记 `SeedBaseline=unknown` | 增行 `room=BeholsterRoom_AG&D_04 / dungeonSha=52C6F13C / saveMode=fresh`；fixture `pinBossRoom=false`，route plan `SeedBaseline=matches` | `build/generation-probe-20261025-101217-389-f9ca07/seed-room.tsv`（sha256 `06a53a9a…`，行 `3 2 BeholsterRoom_AG&D_04 52C6F13C fresh`） |
| `2:10:fresh` | 未入表 | 仅 PREREG 备用：`BeholsterRoom_AG&D_04 / 51BB057A` | 同 tsv，行 `10 2 BeholsterRoom_AG&D_04 51BB057A fresh`；不入共享表/夹具 |

- **pin 移除理由**：`seed=3` 已由 GO-SEED-2 `2:3` 实测命中 `BeholsterRoom_AG&D_04 / 52C6F13C`，`pinBossRoom=false` 以排除人为放行；若窗内 `pinUsed=true`，本窗作废并查 why。
- **收据**：必须分别打印 `seedBaseline=` 与 `pinUsed=`（未观测写 `unobserved(...)`，不写 false）；本批 `pinUsed=false`，`seedBaseline=matches` 由共享 route gate 产出，不接受本地自算冒充。
- **禁止**：用历史 AG&D 模式房间替代普通二层、直接 Spawn/Warp/Teleport、或用 `pinBossRoom` 掩盖未命中。

**driver 接线点（GO-82 修复，写法对齐 gul 已验收形态）**

| 形态 | 本 driver 落点 | 不可省字段 |
|---|---|---|
| attach 行 | `ObserveBeholsterPresentation` 开头，`BEHOLSTER-OBSERVER attach` | `role/room/samples`；attach 必须先于首采样，区分“已接上无相位”与“从未接上” |
| 每相位一行 | 0.25 s 采样循环检测 `BeholsterPhase()` 变化，`BEHOLSTER-OBSERVER phase` | `role/phase/room/samples`；intro/fight/death/retired 至少各自可判 |
| 覆盖发布 | 采样间隔 **0.25 s**；5 s 心跳 `BEHOLSTER-OBSERVER alive` | `observedSeconds/samples/phase/room` |
| 结束摘要 | `try/finally` 内 `Sample(...,"final")` + `SummarizeBeholsterObservation(observedSeconds,exitReason)` | `BEHOLSTER-SUMMARY` 与 `BEHOLSTER-OBSERVER exit` 都带 `observedSeconds/exitReason` |
| 满窗 | `WindowFull = observedSeconds >= budget && exitReason=="deadline"`；`budget` 由 `fixture.json.observationSeconds` → `run.ps1` 导出 `ETGM_BOSS_OBSERVATION_SECONDS` → `BeholsterObservationBudgetSeconds()` 读取，**不在 driver/WindowFull 硬编码 120** | `windowFull=0/1`；death-chain/retired/exception 均不算满窗；缺 env 直接抛 `missing fixture observationSeconds`，不静默 0 |
| 缺量具 | `bossChildren`/`chargeViews` 访问器缺失时 | 输出 `PENDING(#316)`，不得静默 0 |

**判据词表（native 收据/汇总必须使用）**

- `match`：同一字段 host/client 都取到真实读数且值一致（数值按字段容差）；才可作为 PASS 的字段级证据。
- `mismatch`：两端都有读数但不一致；单元格失败，不得用“次数多”或另一字段抵掉。
- `unobserved(phase-absent:N1..N5)`：相位确实未发生；必须同时写对应 phase flag 与窗口结束原因，否则按缺失。
- `unobserved(gauge-missing:<field>)`：相位发生但量具读不到；不是 PASS。
- `PENDING(#316)`：客机替身表/共享访问器未就绪；不是 PASS，也不是产品失败。
- `UNCOVERED(product-gap:client-boss-intro-gull-only)`：只用于 N1 的 A 类入场缺口，承接票 **#317**；不得改成 PASS，也不得改写为“超出本票范围”。
> 旧 `RealPlayBossPresentationBeholsterInstance.cs` 的收据（含 a1 的 `clientChildren`）按冻结令作废，不计入本表。

### 3.5 原生豁免（Native exemption）

**否，不申请豁免。** 理由：

1. 这是玩家可见的同步表现，必须在普通二层实机 2 人局按 N1–N5 与主机对照；离线测试只能证明路径/白名单/线格式，不能证明画面一致。
2. 本 lane 按上游分工只做产品 + 离线测试 + 合规夹具规划；主线上编译由 sisyphus，原生由 prometheus 独占窗口执行。当前全量原生冻结，本 lane 不排期、不开窗。
3. 隐藏/Glitch 路线不在本票普通二层验收内；若 #86 route 判定 `BeholsterRoom01` 不可达，按 `NEEDS_NATIVE`/`UNCOVERED(route:*)` 记账，而不是产品失败。

### 3.6 依赖自检（含 base/fork 与共享注册点）

| 检查项 | 结论 | 证据/说明 |
|---|---|---|
| 新 opcode / wire Revision | 无 | 复用 0xAD、0xB2、0x70；`EtgMultiplayerProtocol.cs:563` Revision=139 不变 |
| 0xAD 布局/上限 | 不变 | `BossChildrenWire.cs:8-12`：Header 16/Record 72/包 15 片/MaxParts 64；14 parts ⇒ 2 包 |
| 共享白名单/注册点 | **不改共享文件** | 六个 hook 只对 Beholster GUID 短路；其它 Boss 走原方法；`HasMirroredBossChildren` 原函数不新增 Beholster |
| 共享 runtime 路径 | postfix/prefix 注入，不改调用点 | `GetBossChildren` 未就绪返回 invalid（不缓存/不打 mapped）；`Drop`/`Clear` postfix 释放；非 Beholster no-op |
| 共享文件 | 不写 Mod/Bosses/Charge/MimicBeam/Protocol/Wire/ReplicaParts/BossChildren | 避免 Mod.cs 令牌冲突（#93 独占）与 #84 文件冲突；`ScheduleReplicaBodyParts` 调用点不变 |
| 共享 runner/夹具 | 不改 `run_real_play_probe.ps1`/`RealPlayProbe.cs`/`RealPlayBossPresentationFixture.cs`/`RealPlayBossRoomEntry.cs` | 新夹具只由模板生成；待 #86 route 接入；analyzer 暂不改 |
| base/fork 关系 | 本 lane 从 main `de8a41c`（含 #84 WIP）切出，无提交；不 cherry-pick 旧分支 | HEAD=base，仅工作树改动 |
| 测试入口 | `test_boss_child_coverage.ps1`、`test_beholster_children.ps1`、`BossChildrenWireTests`、`test_beholster_charge.ps1` | 离线可跑；不依赖游戏 |
| 编译入口 | **工作树嵌套不能直接跑 main runner；用游戏根 detached gate** | `build_and_run.ps1:12` 与 `run_real_play_probe.ps1:343` 硬绑定脚本父目录=游戏根；本轮在 `G:\...\etgm-82-a2-compile`（HEAD=`ae8ab8a`）以 main runner `-CompileOnly` 通过：`COMPILE_OK cscExit=0 sources=133 fixtureIncluded=true`；gate 不是原生验收，清理见收尾 |
| 合规夹具依赖 | **GO-SEED-2 已给普通二层 seed→Beholster 映射** | `2:3:fresh -> BeholsterRoom_AG&D_04 / 52C6F13C`；共享表已增行，`pinBossRoom=false`，route plan `seedBaseline=matches`；`2:10` 仅备用；见 §3.4.2 |
| 不确定性 1：prefab 触手数量/命名 | 输入未知（来自实际 prefab） | `tentacles!=6` 或 `transform.Find("gun")==null` → 不就绪 + 有界日志，保留旧行为；原生显式记 `tentaclesFound` |
| 不确定性 2：client `PickupObjectDatabase.GetById(GunId)` 可用性 | 6 把枪 GunId 来自 prefab 序列化字段；数据库开局已加载 | prefab/sprite null → 不就绪 + 日志；不半镜像 |
| 不确定性 3：合成枪 collection/outline 保真 | 用 prefab collection+spriteId+outline，与 RocketSync 既有做法一致 | 原生截图对比；异常则回退“仅 6 触手本体、枪留缺口”，票仍 open |
| 不确定性 4：14 parts 的 key 一致 | 同一 `BeholsterChildPath` + `BossChildrenWire.Key` 唯一校验 | 离线路径测试 + host/client 日志 `parts=14`；不一致不缓存 |
| 不确定性 5：死亡/换层销毁顺序 | `DropBossChildren` postfix 释放 set/枪；replica 销毁随 actor | 原生 N4/N5 行 `shown=0/maps=0`；残留则修 release |
| 不确定性 6：入场时序 | host 关 renderer 早于首个 0xAD 帧 | 最多 100ms 旧画面；原生 intro 行/screenshot；不改线格式 |
| 不确定性 7：深度标志 | `BossChildren.cs:536-540` 局部 `ignoresTiltworldDepth` 无法只 hook 该行 | 先按通用 `true`；原生深度错再申请 BossChildren 令牌，不预支 |

> F-01（收据目录布局）仍按 sisyphus 条件处理：analyzer 适配时 direct-first + layout preflight；当前不写 analyzer、不改既有判据。

---

## 4. 实施步骤（顺序固定）

1. **停止原生计划/排期**：全量冻结期间不开窗、不跑 prometheus；已有原生队列不认领。
2. 写 `src/EtgMultiplayerBeholsterChildren.cs`（自装 hook，不改共享文件）+ 离线测试。
3. 跑离线静态门（不编译整个产品）：
   - `pwsh -NoProfile -File tests/test_boss_child_coverage.ps1`（现有覆盖不回归）；
   - `pwsh -NoProfile -File tests/test_beholster_children.ps1`（路径 14 唯一 + 静态合同）；
   - `pwsh -NoProfile -File tests/test_beholster_charge.ps1`、`BossChildrenWireTests`（回归）。
4. **编译门已过（gate）**：main `ae8ab8a` 的 runner 在游戏根 detached gate 以 `-CompileOnly` 得到 `COMPILE_OK`、`cscExit=0`、`sources=133`、`fixtureIncluded=true`，observer 0 warning。后续正式候选的 `BUILD_EXIT`、`error CS` 数、源文件数、rsp sha256、DLL sha256、构建时刻/HEAD 由 sisyphus 在主线上给读数；本 lane 不部署、不启动游戏。
5. 整理工作树 diff（`src tests`，docs 不计）交 sisyphus；`patchHash` 按 sisyphus 指定口径计算（本 lane 不 commit、不 merge、不 push）。
6. 合规夹具：已由 main 生成器生成 `boss-presentation-beholster-room`、实现 `RealPlayBossPresentationBeholster.cs` observer；driverFiles 扫描 clean，route probe 通过，离线编译通过。原生窗仍冻结，等 sisyphus GO 后由 prometheus 执行；不开窗、不把离线结果当原生通过。
7. 原生后按 N1–N5 收据复核；清理 `build/` 临时产物（`local/` 只用 `tools/prune_local.ps1`）；回执 `LANE_IDLE`，确认无 in-flight。

## 5. 失败/回退

- 任一离线测试红：先修产品/测试；不通过不放候选。
- 主线编译失败：由 sisyphus 回传错误行，本 lane 修到 0 error；不部署。
- 原生夹具不合规：立即标 `INVALID(fixture-noncompliant)`，不开窗、不判产品失败；按冻结令重做夹具。
- #86 route 不可达：记 `UNCOVERED(route:beholster-normal-floor2)`/`NEEDS_NATIVE`，不改成直接 Spawn、不 pin。
- 原生若显示半镜像/材质异常：按不确定性 3 回退到“仅触手本体”或整体关闭 Beholster 分支（hook 卸载/闩锁停用），把证据和回退提交 sisyphus；不得以“看起来差不多”收票。
- 若 #84 被回退：按当时 main 重新定位（尤其 `Bosses.cs`/`BeholsterCharge.cs` 行号），产品分支只依赖 Beholster 原组件，预期可移植，但需重跑离线/签章。

## 6. 证据与清理

- 证据只入库：本计划、产品 diff、测试脚本/新增离线测试、主线编译身份记录、**合规夹具**的原生收据（prometheus 产出）。不入库：DLL/临时构建目录/本地日志/截图原始大文件。
- `RealPlayBossPresentationBeholsterInstance.cs` 的旧收据按冻结令作废，不写进验收。
- 本 lane 临时产物在 `build/`（编译产物、rsp、patch bin）由 sisyphus/本 lane 按需清理；`local/` 只用 `tools/prune_local.ps1`。
- 完成后回执 `LANE_IDLE`，并确认无 in-flight 构建/进程。

## 6.1 收单形态自评（Lead 2026-10-25 政策）

> 本票票面没有单独标注 `P0`；按票面矩阵把 **N1–N5 视为主判据**。当前尚无原生读数，以下只是预检自评，不是收单结论。

| 收单充分条件 | 当前自评 |
|---|---|
| 1) P0/主判据全部有真实原生读数且 PASS，不接受推算、不接受主机侧替代客机侧 | **不满足（0 条原生）**。N1–N5 都未取原生读数；N1 客机入场依赖 A 类通用路径 `UNCOVERED(product-gap:client-boss-intro-gull-only)`，且 #317 未落地 ⇒ **N1 不可能满足 PASS**；N2/N3/N4/N5 需要 host 与 client 各自真实读数，主机侧不能替代客机侧。 |
| 2) 每条 `UNCOVERED(...)` 有明确归属 | **未完成（原生前）**。`client-boss-intro-gull-only` → #317 客机入场泛化；G2 直发音频（`beholster-direct-postevent-audio`）→ **#318**（客机 Boss 剩余表现通道伞票）；其余 `UNCOVERED(product-gap:…)` 统一挂 **#318**，不再写“超出本票范围”；`beholster-tentacle-children` 是本票 N2 产品/原生验证项，不挂 support 票；`UNCOVERED(route:...)` 仅在 route 能力失败时挂 route 能力票（#86 / route v3）。 |
| 3) 每条 `INCOMPLETE(...)` 写明载体退役 / 相位未发生 / 量具缺陷，且不含“没实现却当没发生” | **当前 observer 的 `INCOMPLETE(native-readings-recorded; ...)` 只是原生前占位，不能作为收单态**。原生后必须逐条判定：无相位 → `相位未发生`；actor/房间退役 → `载体退役`；观察器缺字段 → `量具缺陷`；不得把“没实现”写成“没发生”。 |

- **当前尚未开窗，收单形态尚未触发**（不把预检当第四种收单形态）。原生 GO 后只允许三选一：`通过关闭`（N1–N5 主判据全 PASS + 所有 UNCOVERED 有归属）、`退回修正`（窗口有失败读数且属产品问题，保持 open 回 lane）、`卡住了`（结构不可达，打标签并写 `BLOCKED(<具体码>)`，保持 open）。
- **#317 依赖**：本票 N1 客机入场依赖 `#317` 的客机入场泛化；在 #317 落地前，条件 1 不可能满足，**不得以任何方式判 PASS 或关闭本票**。
- **禁止**：把 `UNCOVERED` 当 PASS、把 `INCOMPLETE` 当通过、用“次数够多”替代判据、用主机侧读数冒充客机侧读数。
## 7. 未覆盖与后续（诚实边界）

1. **G2 直发音频**：`Play_ENM_beholster_charging_01`/`Play_ENM_deathray_charge_01`/`Play_ENM_deathray_shot_01`/`Stop_ENM_deathray_loop_01` 与入场 `Play_UI_boss_intro_01`/`Play_MUS_Boss_Theme_Beholster` 仍无客户端同步；本 lane 不实现，承接票 **#318**，票保持 open。
2. **N1 本体入场动画证据**：0x10 已在协议层承载，但当前 analyzer 的 `n1-body` 仍以“client intro sprite”判据记缺口；本 lane 不改该判据，若后续要闭合需另立证据单元（不得把本 lane 的附属物证据冒充本体证据）。
3. **Glitch 双体 Beholster**：不在本票普通二层验收内；GUID 闸门只对齐普通 GUID，`DoubleBeholsterRoom01` 另案（#83）。
4. **合规夹具/analyzer 接入**：等 #86 route 基础设施与收据 schema；本 lane 本轮只规划，不写 `tests/fixtures/boss-presentation-beholster-room/**`、不改 analyzer，避免无合规收据时伪造。
5. **原生冻结**：所有原生窗冻结，本 lane 不排期；恢复条件=夹具合规门通过 + sisyphus 放行。
6. **深度标志**：`ignoresTiltworldDepth` 先按通用 `true`，原生深度错再申请 BossChildren 令牌。

---

`rebaselined:a6b820f→de8a41c, plan-updated:yes`
