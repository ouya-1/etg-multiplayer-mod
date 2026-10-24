# #83 故障宝箱双魔眼（Glitch Beholsters）计划定稿（PREREG）

- 票：Gitea **#83** —「故障宝箱双魔眼 Glitch Beholsters：双体与独立故障材质；BeholsterCharge 以主树版本为权威，不得引用旁支」
- 执行人：hephaestus-83-a2（唯一执行人；只与 sisyphus 通信）
- worktree：`.claude/worktrees/83-a2`｜branch：`wt/83-a2`
- **基线 HEAD**：`de8a41ccd0db3ae606a7c2310bee6e102eaed8da`（de8a41c）
- **重排记录**：任务初建 base=`a6b820f`；本会话按 sisyphus 指令 ff 前移 a6b820f→62a41bc→34d2ad1→9f6ab46→850a29a→**de8a41c**（全程只 ff，无 reset/stash/force），并逐条复核本计划引用行号（见 §13）。
- **patchHash**：本轮 `-`（本 worktree 尚无提交；`git diff --binary <base>..HEAD -- src tests` 为空 ⇒ sha256=e3b0c442…），实施后按 sisyphus 口径重算。
- **epoch_ack：4**
- 候选身份口径：构建不可复现；候选 = **本次构建时刻 + HEAD(de8a41c/后续) + 编译 rsp 的 sha256** 三元组，绝不以“同 SHA256/可复现”表述。
- **基线含未验收 #84 WIP**（#84 票仍 open，62a41bc 起 20 个 src 文件属其 WIP）：若 #84 日后被判失败，依赖其改动行号的证据可能作废，按当时新基线重排。
- 旁支 `wip/84-scream2` **全程只读禁止**：未 checkout/merge/cherry-pick，本计划不引用其任何内容；`src/EtgMultiplayerBeholsterCharge.cs` 以主树版本为唯一权威（本票不改该文件）。

---

## 1. 票面判据（可判定形式）

| 编号 | 判据 | 判定方式（离线/原生） |
| --- | --- | --- |
| J1 | **双体**：隐藏房 `DoubleBeholsterRoom01` 同时存在两具真 Beholster，双端各看到两具 | 夹具 host：`body count == expected`；client：`replica wire ids` 计数 |
| J2 | **独立故障材质**：每具身体各有一份材质实例（≠prefab、≠同伴），shader=`Brave/Internal/Glitch`，`usesOverrideMaterial=true` | host 已有断言（夹具 883-940）；**client 本票补断言**（§7 N2） |
| J3 | **相同 GUID 也必须分开**：`EnemyDatabase` 同一 prefab 生成两具时，线上身份/材质实例互不合并 | host `distinct identities` + 本票 client 独立实例断言；见 §3.2 证据 |
| J4 | **故障位**：`Dungeon.IsGlitchDungeon` 在双端为真（血条/卡牌/奖励/图鉴共用） | host `glitch dungeon flag`；client 本票补断言 |
| J5 | **BeholsterCharge 主树权威**：充能 VFX 逐体按 wire id 采样/重放，不读旁支 | 只读核验（§3.3）；本票零改动 |
| J6 | **不判产品失败**：隐藏路线（Glitch Chest）在 runner 楼层约束下不可达时，按 NEEDS_NATIVE 收口 | §8 |

---

## 2. 原生真源（全部取自 `decompiled/`，逐条 file:line）

### 2.1 故障触发只认房间名 `DoubleBeholsterRoom01`
- `decompiled/BeholsterController.cs:68-77`（`Start`）：
  - :70-71 `if (aiActor.ParentRoom.area.PrototypeRoomName == "DoubleBeholsterRoom01")`
  - :72 `GameManager.Instance.Dungeon.IsGlitchDungeon = true;`
  - :73-74 `healthHaver.SetHealthMaximum(GetMaxHealth() * GlitchWorldHealthModifier); healthHaver.ForceSetCurrentHealth(GetMaxHealth());`
  - :75-76 `sprite.usesOverrideMaterial = true; sprite.renderer.material.shader = ShaderCache.Acquire("Brave/Internal/Glitch");`
- `GlitchWorldHealthModifier` 是 public 实例字段、默认 `1f`（`BeholsterController.cs:32`）⇒ prefab 可覆盖，不能写死倍率。

### 2.2 材质机制（为什么必须 override，否则会被换回）
- `decompiled/tk2dBaseSprite.cs:130-150`：`usesOverrideMaterial` ↔ `OverrideMaterialMode=OVERRIDE_MATERIAL_SIMPLE`。
- `decompiled/tk2dSprite.cs:292-330`（`UpdateMaterial`）：override≠NONE 时保留 `renderer.sharedMaterial`（只同步 mainTexture）；override=NONE 且集合变化时 `renderer.material = collectionInst.spriteDefinitions[spriteId].materialInst`。
- ⇒ 只改 `renderer.material.shader` 而不置 `usesOverrideMaterial=true`，任何 `SetSprite`/换集合都会把材质换回集合默认；原生 :75-76 正是“先 override 再改 shader”。

### 2.3 `Dungeon.IsGlitchDungeon` 的全部读取点（Dungeon.cs 内 1 处声明、全树 1 处赋值）
- 声明：`decompiled/Dungeonator/Dungeon.cs:146` `public bool IsGlitchDungeon;`
- 唯一赋值：`decompiled/BeholsterController.cs:72`（**原生全树无复位点**；Dungeon 每层重建，故跨房间保持到换层）
- 读取：`GameUIBossHealthController.cs:183-191`（:188 `bossNameLabel.Glitchy = …`）、`BossCardUIController.cs:137-138`、`RewardPedestal.cs:232`、`AmmonomiconDeathPageController.cs:334`

### 2.4 生命倍率不进客机本地（避免二次施加）
- 主机权威写入：`src/EtgMultiplayerEnemyHealth.cs:371-377` `WriteEnemyHealth`：`if (health.GetMaxHealth() != max) health.SetHealthMaximum(max); … ForceSetCurrentHealth(current)`；客户端 `ApplyEnemyHealth` 389-424、`DeferEnemyHealth` 304-321。
- Boss 帧每拍也写上限：`src/EtgMultiplayerBosses.cs:528` 附近（`SetHealthMaximum`）。
- ⇒ 客机若照抄 :73-74 会把“主机已乘过的上限”再乘一次，或被随后 0x8B/0xC2/0x70 覆盖；本票**只补材质与故障位**，生命仍走既有权威通道。

### 2.5 隐藏路线（Glitch Chest → 双魔眼房）
- `decompiled/Chest.cs:1096-1125`（`Open` 的 glitch 分支，约 :1111）设 `GameManager.Instance.InjectedFlowPath = "Core Game Flows/Secret_DoubleBeholster_Flow"`、`Pixelator.Instance.FadeToBlack(0.5f)`、`DelayedLoadNextLevel(0.5f)`；消费点 `decompiled/GameManager.cs:2168-2171`（`if (!string.IsNullOrEmpty(InjectedFlowPath)) { targetFlow = FlowDatabase.GetOrLoadByName(InjectedFlowPath); InjectedFlowPath = null; }`；声明 `:732`）。
- 变故障宝箱：`Chest.BecomeGlitchChest()` `decompiled/Chest.cs:1790-1802`（`_GlitchInterval=0.1/_DispProbability=0.4/_DispIntensity=0.01/_ColorProbability=0.4/_ColorIntensity=0.04`，`m_isGlitchChest=true`，`Play_OBJ_chestglitch_loop_01`）；生成期随机：`Chest.cs:649`。
- 该房间的额外奖励底座：`decompiled/Dungeonator/RoomHandler.cs:1462-1475`（`DoubleBeholsterRoom01` ⇒ 追加 8 个 `RewardPedestal`，`GetCenteredVisibleClearSpot(2,2)` 散点）。
- **可达性**：`tests/run_real_play_probe.ps1:14`（`BossPresentationFixtureTargetFloor` 仅 0–5）、`:642`（具名夹具要求 targetFloor 1–5 且 == `BossRoomTargetFloor`）、`:18`（`BossRoomTargetFloor` 1–5）；`tests/RealPlayBossPresentationFixture.cs:40-48`（同界）与 `:53-70`（注册校验同界）⇒ 隐藏路线本会话入口不可达。

---

## 3. 现状（主树 `src/`，de8a41c）

### 3.1 客机复制体为什么不跑原生 Start
- 客机建体：`src/EtgMultiplayerMod.cs:2350` `HandleEnemySpawn` → :2396-2402 `ResolveEnemyResourcePrefab(guid)` → :2440 `Instantiate(prefab)` → :2441 加 `NetworkEnemyReplica` 标记 → :2449-2455 激活 → :2471 落位 → :2474-2502 **逐组件禁用**（仅放行 `tk2dBaseSprite`、`PlayParticleSystemDuringBossIntro`、`AdditionalBraveLight`）。
- ⇒ `BeholsterController` 在客机整段被禁用，`Start` 的 :70-77 永不执行：既没有 `IsGlitchDungeon`，也没有 override 与 Glitch shader。
- 客机“原生外观补件”只做轮廓/影子：`RestoreReplicaNativeVisuals` `src/EtgMultiplayerMod.cs:2632-2737`（outline 2638-2652、shadow 2653-2736），调用点 :2560；多部件补件 :2563 → `src/EtgMultiplayerReplicaParts.cs:35-40`（只认 `BashelliskHeadController`）。

### 3.2 双体 + 相同 GUID 的既有身份链（J1/J3 依据）
- 主机：`src/EtgMultiplayerMod.cs:2260` `OnEnemyEnabled`；客机本地生成流放 :2282-2313；主机身份 :2315 `EnemyResourceIdentity(actor)`（= `EnemyGuid`，`src/EtgMultiplayerEnemyResources.cs:33-41`）；同 actor 去重 :2317-2322；**逐 actor 分配 wire id** :2335 `EntityIdAllocator.TryAllocate` → :2343 `enemyStates[id]=st` → :2345 `BroadcastWorldPacket(BuildEnemyDefinition(id, st))`（builder `src/EtgMultiplayerWorld.cs:779`）。
- ⇒ 全程不按 GUID 做缓存/合并：同 GUID 两具各拿一个 id（J3 的产品前提）。
- 客机：`HandleEnemySpawn` 按 id 建（:2367-2368 已有同 id 则跳过；:2440 每 id 一次 `Instantiate`）⇒ 两具两个 GameObject、两个 `renderer`，`renderer.material` 各自实例化 ⇒ 材质天然独立（J2 的产品前提）。
- 广播范围/剔除：:2320 对已存在条目重播定义；`ApplyEnemyPresence/ApplyEnemyVisibility` :2739-2767。

### 3.3 BeholsterCharge 主树权威（J5，只读核验，零改动）
- 安装：`src/EtgMultiplayerBeholsterCharge.cs:52-56`（postfix `BeholsterController.ChargeFiringLaser`）；postfix :57-84 仅主机、校验 `actor`/tombstone/floor，并按 **id → owner** 记账 :73-80（key=`wire id`，比较 `owner.actor==actor && controller==__instance` ⇒ 双体各自 owner）。
- 采样：:122-178（池 :141-148：`chargeUpVfx/chargeDownVfx/cannonEyeFlashPool/cannonEyeLoopPool/mimicIntroPool`），编码 :168-177（`BeholsterChargeWire`）。
- 重放：:179+ `HandleBeholsterCharge`；:202-215 由 `view.actor.GetComponent<BeholsterController>()` + 池解析模板（**只读原生池，不新建 VFX**）；:242-292 绘制（:275 `GetChargeTemplate`，:279 每段一 GameObject，:286 复制模板 `usesOverrideMaterial`/`sharedMaterial`）。
- Tick：:327-376（:345-351 按 `chargeOwners` 逐 id 采样，:348 校验 `state.actor == owner.actor`；:369 掉落）。
- 结论：主树版本已按 id 独立，且不依赖任何故障材质逻辑；本票**不得**改它，也不得引用旁支版本。

### 3.4 客机与材质相关的其它通道（互不覆盖，写入路径需知）
- Boss 帧：`src/EtgMultiplayerBosses.cs:428-532` 客户端循环（:448-460 awaken、:464 body renderer、:478-485 outline、:486 height、:489 color、:497-503 spriteOffset、:506 scale、:507 `DrawBossIntroActors`、:510 anim sample）；:895-929 `BeginClientBossIntro`；:931-977 入场结束；:979-1013 血条。
- 子相位（0xC4）注册表只含 SnakeGuy：`src/EtgMultiplayerEnemyChildAnimWire.cs:46`、:77-80、:119-121 ⇒ 魔眼的眼/瞳孔/触手不在其中。
- Jammed 重放：`src/EtgMultiplayerJammed.cs:861-891`（按 id 镜像）、:921-943 捕获、:967+ `MirrorJammedShader`（会 `usesOverrideMaterial=true` 并写 `material.shader`）。故障 Boss 若同时被 Jam，会走该通道（与原生一致：原生 `BecomeBlackPhantom` 同样覆盖身体 shader），本票不新增交互。
- 死亡：`src/EtgMultiplayerBossDeath.cs:21` `DeathFlagsBoss=0x01`、:60 `ReplayBossDeathShow`；终结处理 `src/EtgMultiplayerMod.cs:3805`（boss 死亡回放）、:3990-4010（复制体兜底销毁）；`src/EtgMultiplayerBossChildren.cs:59-71`（镜像白名单**不含** Beholster）、:86-90（仅 streamed boss 保留子件）。
- 房间回退（复制体无 `ParentRoom`）：`src/EtgMultiplayerBossDeathView.cs:22-44`（:36 `CheckInBoundsAndValid`，:37 `GetAbsoluteRoomFromPosition`）；API：`decompiled/Dungeonator/DungeonData.cs:781/806/1981/1990`。

---

## 4. 落点方案（最小、逐体、可离线判定）

### 4.1 新增 `src/EtgMultiplayerGlitchBeholsterRules.cs`（Unity-free 纯规则，仿 `JammedRules` 先例）
```csharp
public static class GlitchBeholsterRules   // 无 UnityEngine 依赖 ⇒ 可被 csc v4 直接编译做离线门
{
    public const string RoomName = "DoubleBeholsterRoom01";
    public const string ShaderName = "Brave/Internal/Glitch";
    public static bool IsGlitchRoomName(string prototypeRoomName);      // Ordinal 相等，null/空 ⇒ false
    public static bool ShouldApply(bool isClient, bool hasBeholsterController, string prototypeRoomName);
}
```

### 4.2 新增 `src/EtgMultiplayerGlitchBeholster.cs`（客机复制体补“原生 Start 的故障段”）
- 入口：`private void RestoreReplicaGlitchBeholsterVisuals(EnemyState state)`，**逐具**执行：
  1. 守卫：`!IsClient` / `state?.actor==null` / `actor.GetComponent<BeholsterController>()==null` ⇒ 返回（`ShouldApply` 只用前两项+房名）。
  2. 房名：优先 `actor.ParentRoom.area.PrototypeRoomName`；为 null 时按 `BossDeathView.cs:22-44` 的先例（`transform.position` → `CheckInBoundsAndValid` → `GetAbsoluteRoomFromPosition`）解析，仍不得出 `DoubleBeholsterRoom01` 就返回。
  3. `sprite.usesOverrideMaterial = true;`（`tk2dBaseSprite.cs:130-150`）。
  4. `Material material = sprite.renderer.material;`（**该 renderer 的实例**；逐具独立）→ `material.shader = ShaderCache.Acquire(GlitchBeholsterRules.ShaderName);`（`ShaderCache.cs:8-19`；null ⇒ 记失败返回）。
  5. `GameManager.Instance.Dungeon.IsGlitchDungeon = true;`（`Dungeon.cs:146`；与原生 :72 同语义，只在真正命中故障房时置位）。
  6. 计数器 `glitchBeholsterBodies/glitchBeholsterRooms/glitchBeholsterFailures` + 有界日志（≤8），整体 `try/catch`。
- **不做**：`SetHealthMaximum/ForceSetCurrentHealth`（§2.4）、outline/shadow（已有 :2638-2736）、眼/瞳孔注册（`BeholsterController.cs:78-80` 属 #82 范围）、任何协议/消息改动。

### 4.3 唯一共享文件改动：`src/EtgMultiplayerMod.cs` 插入 1 行（**已落，epoch 6**）
- #93 已合入 main `0522972`，sisyphus 2026-10-25 放行；该行已落在 `src/EtgMultiplayerMod.cs:2563`（diff 仅 +1 行，无其它改动）。
- 实际插入 1 行（方法内部自带 `IsClient` 判定，故行本身不再包 `if`）：
  ```csharp
              RestoreReplicaGlitchBeholsterVisuals(st);
  ```
- 当前上下文（`src/EtgMultiplayerMod.cs:2561-2566`，含 #93 合入后的行号偏移）：
  ```csharp
  2561            ConfigureEnemyHitCollider(st);
  2562            RestoreReplicaNativeVisuals(st);
  2563            RestoreReplicaGlitchBeholsterVisuals(st);
  2564            // 多部件 Boss（Ammoconda 等）：身体节是运行时由头控制器 `Instantiate` 出来的，复制体不跑
  2565            // 原生控制器 ⇒ 客户端只剩头。这里排一次"纯视觉补件"（见 `EtgMultiplayerReplicaParts.cs`）。
  2566            if (IsClient) ScheduleReplicaBodyParts(st.actor);
  ```
- 插入位置在 `RestoreReplicaNativeVisuals` 之后：轮廓/影子先按原生补完，故障材质再覆盖身体 renderer，顺序与原生 Start 的 :75-76 一致（outline 走子 renderer，不受影响）。
- **非追加型共享文件改动**：diff 仅此 1 行 + 2 个新文件；侧写已报 sisyphus 并放行。接线已完成，离线门报 `call-site=wired`（wired 版本 26/26 全绿）。
- 幂等：重复 spawn/重建复制体会再跑一次；同一 renderer 的 `.material` 返回同一实例、再赋同一 shader ⇒ 无副作用。不注册 tick、不加 Harmony patch（本票 **0 个新 Hook**）。

### 4.4 测试补强（tests/；冻结令后改为 offline-only）
- **取消**对 `tests/RealPlayBossPresentationGlitchBeholster.cs` 的断言修改：该 arena 自造夹具在冻结令下判 `INVALID(fixture-noncompliant)`（§8.0），改它等于给不合规仪器加判据，本 lane 不做；其既有 client gap 语义（:136-144）保持原样，仅作历史记录。
- **离线门**（`tests/GlitchBeholsterMaterialRulesTests.cs` + `tests/test_glitchbeholster_material_offline.ps1`）是本轮唯一的新增验证：只验纯规则真值表、5 条变异、以及 src 实现文本锚点（三个原生动作各恰 1 次；禁止血量写入/`BecomeGlitchChest`/`wip/`）。该门**不**声称产品 PASS，只证明实现与原生真源同构、且不会越界改生命/旁支。
- 若 §8.0 裁决为 (ii) 且冻结解除、sisyphus 批准新建合规 fixture 目录，再另报"新增/修改文件清单 + 判据是否变化"（按 7 条 a–g 重写，不沿用 arena 路径）。
- 新离线门共 8 组 20 项：AST、文件存在、规则常量逐字符、实现锚点（override / material 实例 / shader 赋值 / ShaderCache.Acquire / IsGlitchDungeon 各恰 1 次、血量写入 0 次）、实现禁项（代码行 0 次 `GlitchWorldHealthModifier`/`BecomeGlitchChest`/`AIActor.Spawn(`/`WarpToPoint`/`LoadLevel(`/`wip/84-scream2`）、接线点（0 次=queued、1 次=wired、>1=FAIL）、csc v4 `-langversion:5` 编译并运行规则单测（16 条断言）、5 条突变（去 client 门、去 controller 门、Contains 代替 Ordinal、shader 常量漂移、空房名返回真）必须被拒绝。
- 构建冻结期以 `-NoCompile` 跑：记 `SYNTAX_OK_COMPILE_DEFERRED`（AST+锚点通过，编译/突变延后），不把"未编译"写成 PASS。
- 既有 `tests/test_glitchbeholster_offline.ps1`：不新增/不改判据（它测旧 arena 驱动的纯函数，与本实现无关）。
- analyzer `tests/analyze_glitchbeholster.py`：**零改动**（PASS 路径已支持无 gap，:203-225）。
- wrapper `tests/test_glitchbeholster_native.ps1`：F-01 修法已获 sisyphus 批准（direct-first + layout preflight，判据/阈值/status 映射零改动），但本票原生已转 `native-secret-flow`（§8.0），**本轮不落**；下一轮附 wrapper diff 摘要再走 minos。

---

## 5. ① 允许路径
- 只写 worktree 内：`docs/current/`、`src/`（仅 §6 列出的 2 个新文件 + Mod.cs 1 行）、`tests/`（仅 §6 列出）、`build/lane-83-a2/`（离线门输出、身份记录，随时可删）。
- 不越界：主树 `G:\…\multiplayer_mod` 工作区、`.claude/worktrees/` 其他 lane、`decompiled/`（只读）、游戏安装目录（只读）、`local/`（无写入；清理只经 `tools/prune_local.ps1`）。

## 6. ② write_files / ③ watch_files

### ② write_files（经 sisyphus 核准后执行）
| # | 路径 | 性质 | 说明 |
| --- | --- | --- | --- |
| 1 | `docs/current/issue83-prereg.md` | 改（本文件） | 计划定稿；重排/实施后追加变更记录 |
| 2 | `src/EtgMultiplayerGlitchBeholsterRules.cs` | 新 | Unity-free 纯规则（§4.1） |
| 3 | `src/EtgMultiplayerGlitchBeholster.cs` | 新 | 客机复制体故障段（§4.2） |
| 4 | `src/EtgMultiplayerMod.cs` | 改 **1 行（已落 :2563）** | 已插 `RestoreReplicaGlitchBeholsterVisuals(st);`（§4.3）；#93 合入 0522972 后由 sisyphus 放行；diff 仅 +1 行 |
| 5 | ~~`tests/RealPlayBossPresentationGlitchBeholster.cs`~~ | **不改** | 冻结令下 arena 自造夹具判 `INVALID(fixture-noncompliant)`（§8.0），只作历史仪器；原生改走 `native-secret-flow`（§8.0），观察器待 #86 route 机制落地后再写 |
| 6 | `tests/GlitchBeholsterMaterialRulesTests.cs` | 新 | 规则单测（真值表 + 变异） |
| 7 | `tests/test_glitchbeholster_material_offline.ps1` | 新 | 新离线门（csc v4 + 变异 + 文本门） |
| 8 | `docs/current/issue83-evidence.md` | 新（实施后） | 证据台账（离线门输出 + G1' 编译门读数 + 候选三元组；无原生 PASS 可写） |
| 9 | `tests/test_glitchbeholster_native.ps1` | **暂缓**（无原生窗） | F-01 修法已获批准（direct-first + layout preflight，判据/阈值/status 零改动）；与 #86 route 基础设施对齐后再落，附 diff 摘要走 minos |

### ③ watch_files（只读依赖；他人改动会动我证据行号）
- 主树 src：`EtgMultiplayerBosses.cs`、`EtgMultiplayerBossDeath.cs`、`EtgMultiplayerBossChildren.cs`、`EtgMultiplayerBossDeathView.cs`、`EtgMultiplayerEnemyHealth.cs`、`EtgMultiplayerEnemyResources.cs`、`EtgMultiplayerBeholsterCharge.cs`（**权威，不改**）、`EtgMultiplayerProtocol.cs`、`EtgMultiplayerWorld.cs`、`EtgMultiplayerReplicaParts.cs`、`EtgMultiplayerJammed.cs`、`EtgMultiplayerEnemyChildAnimWire.cs`、`EtgMultiplayerMod.cs`（除我 1 行外的任何改动）。
- tests：`run_real_play_probe.ps1`（:14/:18/:642/:958）、`RealPlayProbe.cs`（:104 output 根）、`RealPlayBossPresentationFixture.cs`（:40-70）、`analyze_glitchbeholster.py`、`test_glitchbeholster_offline.ps1`、`GlitchBeholsterCaseTests.cs`、`projectile-instances/bossintro-glitchbeholster.json`、`fixtures/boss-presentation/glitch-beholster/`。
- 只读原生：`decompiled/BeholsterController.cs`（:32/:68-92）、`tk2dBaseSprite.cs:130-150`、`tk2dSprite.cs:292-330`、`Dungeonator/Dungeon.cs:146`、`Dungeonator/DungeonData.cs:781/806/1981/1990`、`Dungeonator/RoomHandler.cs:1462-1475`、`GameUIBossHealthController.cs:183-191`、`BossCardUIController.cs:137-138`、`RewardPedestal.cs:232`、`AmmonomiconDeathPageController.cs:334`、`Chest.cs:649/1096-1125/1790-1802`、`GameManager.cs`（InjectedFlowPath 消费）、`ShaderCache.cs:8-19`、`HealthHaver.cs:194/457`。

---

## 7. ④ 验收映射（N1–N5 × 六列；每格给证据或 UNCOVERED/归属）

> 约定：`#82` = 同目录 Beholster 本体 lane（票 #82，task-18），承担“身体逐帧/眼/触手/音效”的整场表现；#83 只对“双体 + 故障材质/故障位 + 充能逐体”新增判据。票面外格子写 `→#82` 表示既有通道归属，本票不重复验收、也不据其判定 #83。

| 事件  列 | 身体动画 | 附属对象 | 粒子/拖尾/材质 | 灯光/屏幕效果 | 镜头/UI | 音效音乐 |
| --- | --- | --- | --- | --- | --- | --- |
| **N1 入场** | 原生 `GenericIntroDoer.cs:48/331-333`；客机 Boss 帧 `Bosses.cs:507/510` | 入场演员绘制 `Bosses.cs:507 DrawBossIntroActors`；清理 `:538-544` | **本票 J2**：复制体逐体 override+Glitch（`BeholsterController.cs:75-76`；落点 §4.2） | `IsGlitchDungeon` 置位（`BeholsterController.cs:72` → `Dungeon.cs:146`） | 客机入场相机/缩放 `Bosses.cs:895-929`；血条/名字 `:979-1013` + `GameUIBossHealthController.cs:188` | 入场音 `GenericIntroDoer.cs:360`（主机原生）→#82 |
| **N2 战斗** | 客机身体帧 `Mod.cs:3983 → 4057-4160`（:4131 Play/:4145 SetSprite）；充能姿态 `BeholsterCharge.cs:57-84` | 眼/瞳孔 `BeholsterController.cs:78-80,94-154`、触手 `:77,161-179,201-211` →#82（复制体组件禁用 `Mod.cs:2474-2502`） | **本票 J2/J3**：双体各自材质实例（`Mod.cs:2440` 每 id 一 GameObject）；充能 VFX 逐 id `BeholsterCharge.cs:242-292,327-376`（J5） | 故障位 `Dungeon.cs:146`；Jammed 覆盖路径 `Jammed.cs:967+`（原生同义） | 血条 `Bosses.cs:979-1013`；Glitchy 标签 `GameUIBossHealthController.cs:188`；卡牌 `BossCardUIController.cs:137-138` | 充能/激光音 `BeholsterController.cs:243/252`（主机原生）→#82 |
| **N3 转阶段** | **无阶段状态机**：`BeholsterController` 无 phase/Phase 字段（全文件 grep=0）；唯一战斗状态 `m_laserActive/m_firingLaser`（:219-229,241-248） | 充能臂/眼闪光池 `:141-148`（主树通道） | 充能 VFX 逐段重放 `BeholsterCharge.cs:242-292` | n/a（原生无阶段屏幕效果；故障位在 N1 已置） | n/a（原生无阶段 UI 切换） | 充能循环音 `:243` →#82 |
| **N4 死亡** | 原生 `OnDamaged` `BeholsterController.cs:213-239`（:221-228 销毁充能 VFX/激光、:230-238 触手 renderer 关闭） | 触手关闭 `:230-238`；子件保留仅 streamed boss（`BossChildren.cs:86-90`，不含 Beholster） | 客机终结 `Mod.cs:3805 ReplayBossDeathShow`（`BossDeath.cs:60`）、兜底销毁 `Mod.cs:3990-4010`；充能视图随 id 消失 `BeholsterCharge.cs:369` | 死亡页 `AmmonomiconDeathPageController.cs:334` 读 `IsGlitchDungeon`（本票置位；**若主客机不同步则该页无 Glitchy**，见 §12 U3） | 死亡镜头 `BossDeathView.cs:22-44`（复制体房间回退） | 死亡音原生 →#82 |
| **N5 退场** | 复制体销毁 `Mod.cs:3990-4010`；房间清理原生 | 奖励底座 `RoomHandler.cs:1462-1475`（DoubleBeholsterRoom01 追加 8 个）→ 拾取同步 `EtgMultiplayerPedestal.cs` 既有通道 | `RewardPedestal.cs:232` 依据 `IsGlitchDungeon` 做故障散点（原生视觉）；客机底座为网络视图（`Pedestal.cs:130-141`），散点是否重放见 §12 U4 | 同上（无独立屏幕效果） | 退场/房间清空沿用既有门/币通道；`IsGlitchDungeon` 保留到换层（原生无复位） | 无专属音轨；底座音走 `Environment.cs:1723` 既有通道 |

**UNCOVERED（本票不改、不据其判 #83）**：U1 客机眼/瞳孔/触手动画（→#82，依据 `BeholsterController.cs:94-179`、`EnemyChildAnimWire.cs:77-121`）；U2 客机充能/激光音（→#82；`BeholsterCharge.cs` 无 `AkSoundEngine`）；U3 客机死亡页 Glitchy 与主机 `IsGlitchDungeon` 的**时序**（本票置位在复制体创建时，O(1) 早于死亡；只要同层即成立）；U4 客机奖励底座故障散点的逐点复现（既有 pedestal 通道 + `RewardPedestal.cs:232` 读取本端故障位；散点 RNG 在主机 `RoomHandler.cs:1462-1475`，客机不重放 RNG）；U5 真实隐藏路线端到端（§8 NEEDS_NATIVE）。

---

## 8. ⑤ 原生免除与否及理由

### 8.0 全量冻结令（2026-10-25，Lead 直接指令）与本票合规性裁决
- 状态：**所有原生窗冻结**（含已排队 GO）直到夹具合规门通过。本 lane 未排任何窗、不申请开窗；原生证据路径必须满足 7 条 (a)–(g)，任一不满足 = `INVALID(fixture-noncompliant)`，不得判产品 PASS/FAIL。
- 本票现役仪器 `tests/RealPlayBossPresentationGlitchBeholster.cs` 属 **arena 自造**：把 arena 房名改成 `DoubleBeholsterRoom01`（:387 调 :503-509）并 `AIActor.Spawn` 真 prefab（:391 调 :523）⇒ 违反 (b) mode 与 (c) "不直接传送/不直接 Spawn Boss" ⇒ 冻结令下**不可用于判定**，只保留为开发期历史仪器。
- 7 条逐项核对：a) 本票**没有** `tests/fixtures/boss-presentation-<slug>-room/`（仓库唯一合规 fixture = `tests/fixtures/boss-presentation-gorgun-room/`，fixture.json:1-17）⇒ 缺；b) 无 fixture.json/run.ps1 强制 `mode=native-elevator-direct-boss-room`（gorgun run.ps1:15/24-35/51）⇒ 缺；c) 现役路径不满足（见上）；d) 共享驱动保留持枪/扳机/弹道，observer 只加表现——本票若重写 observer 可满足；e) 观察器默认 INCOMPLETE——现役不符合；f) 无 `roomEntry` 收据（合规 exemplar 的 `roomEntry` 字段：`RealPlayBossPresentationFixture.cs:1462-1474`，transport 字段 :1407-1417）；g) 收据同目录——现役 wrapper 还犯 F-01（§8.2）。
- **路线可达性裁决**：合规入口只有"电梯直达 1–5 层 → A/B 在电梯口集合 → 走真实 Boss 门"。`DoubleBeholsterRoom01` **不是楼层 Boss 房**：该房名在全树只出现于 `BeholsterController.cs:70`（故障触发）、`RoomHandler.cs:1462`（额外 8 底座）、`RewardPedestal.cs:429`（故障底座散点）；进入它的唯一路径是打开 Glitch Chest 后注入 `InjectedFlowPath = "Core Game Flows/Secret_DoubleBeholster_Flow"`（`Chest.cs:1119-1124`，消费 `GameManager.cs:2168-2171`），没有任何楼层/电梯/Boss 门会载入它 ⇒ **在 (a)-(g) 现行口径下本票路线无法合规**。
- **2026-10-25 Lead 裁决：批准 `native-secret-flow` 路线**（不是我私造 arena 路径），硬边界五条，逐条照办：
  1. 入口必须是**游戏真实产生/真实存在的 Glitch Chest 对象与其原生传送门**，走 `Chest.cs:1119-1124` 的真实 flow；
  2. **双端必须在宝箱/传送门前集合**，再一起进入，然后完整战斗；**禁直接 Spawn、禁手工切房、禁 pin 掷点**；
  3. 收据必须含 **chest 对象身份、flow 触发事件、两端进入时刻、roomName**（roomName 必须等于 `DoubleBeholsterRoom01`）；
  4. 该模式由 **#86 的 runner 扩展**实现（`kind=chest|portal`，与 boss-door 同等不变式）；本 lane **不改 runner**，只准备**观察器 + PREREG**；
  5. 若"造出这只真实 Glitch Chest"只能靠控制台/改游戏数据/私有 pin ⇒ **退回 `UNCOVERED(route:glitch-chest)`，票保持 open**。
- **当前记账：`UNCOVERED(route:glitch-chest)` + NEEDS_NATIVE**（#86 route 机制落地前）；票 open；不产原生 PASS/FAIL；不判产品失败。
- 本 lane 现在**不新建夹具目录、不写任何原生仪器**；implement 照常（2 个 src 文件 + 离线门）。

### 8.1 不免除（但等 #86 route 机制 + 冻结解除；观察器由本 lane 准备）
- 本票是**客机外观**产品缺陷，最终仍需实机双端验证；入口改为 §8.0 的 `native-secret-flow`（真实 Glitch Chest + 原生传送门 + 门口集合 + 完整战斗），**不再**使用 `tests/RealPlayBossPresentationGlitchBeholster.cs` 的 arena 自造路径（该文件 :523 的 `AIActor.Spawn` 已判不合规，只作历史仪器）。
- 本 lane 负责：观察器（收据字段按 §8.0-3：chest 身份、flow 事件、两端进入时刻、roomName）+ PREREG；runner/transport 由 #86 提供，本 lane 不改 runner。
- 窗口内纪律：0 编译（主机 #85 原生窗占用）；编译由 sisyphus 在主线做（`build_and_run.ps1:12`/`run_real_play_probe.ps1:343` 的根路径推导决定只能在主线跑），本 lane 只报 `需要:编译`。
- 判定链：wrapper → runner → 夹具 → 每端 canonical `projectile-instance.json` + `receipts/cycle-<n>/<case>.json` → `analyze_glitchbeholster.py`（:14 退出码 0=PASS/PRODUCT_GAP、1=FAIL_NATIVE、2=INVALID；:203-225 gap 账）。修复后应无 `client-glitch-material` gap ⇒ 判定 `PASS` ⇒ wrapper 映射 `NATIVE_OBSERVED_REVIEW_REQUIRED`。

### 8.2 F-01（wrapper 布局）——已获 sisyphus 批准，待落地
- 证据：probe 的 `output` = `BepInEx` 根的父目录（`tests/RealPlayProbe.cs:104`）；runner 每端 runtime 目录 = `<run>/<role>`（`run_real_play_probe.ps1:958`，同处 :967 把 `-etgm-real-root <run>` 传给 probe）⇒ 收据实际在 `<run>/<role>/receipts/cycle-<n>/<case>.json`、canonical 在 `<run>/<role>/projectile-instance.json`。
- 但 wrapper 期望 `<out>/native/<role>/receipts/...` 与 `<out>/native/<role>/projectile-instance.json`（`test_glitchbeholster_native.ps1:114/119/126`）⇒ 原生跑完也会 `INVALID(missing-receipts)`（:164-168）。
- 批准口径：**direct-first 解析**（先查 `<out>/<role>`，再回退 `<out>/native/<role>`）+ **layout preflight**（记录实际布局与解析来源；两者都缺 ⇒ 明确报 layout 失败而非 "missing receipts"）；**判据/阈值/status 映射零改动**。
- 本轮先不落：原生已转 `native-secret-flow`（§8.0），wrapper/runner 的下一次改动与 #86 的 route 基础设施一起对齐；落地时附 diff 摘要再走 minos。

### 8.3 隐藏路线：`NEEDS_NATIVE(route:glitch-chest-pending-route-infra)`（不判产品失败）
- 依 §2.5：runner 楼层参数仅 1–5 且必须等于 `BossRoomTargetFloor`（:14/:18/:642），fixture 身份校验同界（`RealPlayBossPresentationFixture.cs:40-48/53-70`）；Glitch Chest 走 `InjectedFlowPath`（`Chest.cs:1119-1124`）而非楼层表 ⇒ 现行 boss-door 入口不可达。
- 当前记账：`UNCOVERED(route:glitch-chest)` + `NEEDS_NATIVE(route:glitch-chest-pending-route-infra)`；等 #86 的 `kind=chest|portal` route 机制（含 gate/level-load 步）落地后，再按 §8.0 的五条硬边界写观察器，**不私造**。

---

## 9. ⑥ 依赖自检（共享注册点 / 协议 / runner / 夹具）

| 依赖面 | 结论 | 证据 |
| --- | --- | --- |
| 新增 Harmony Hook | **0 个** | 本票只用既有 spawn 路径内 1 行调用（§4.3） |
| 新消息类型/opcode | **无** | `Protocol.cs:563 Revision=139` 不变；World 载荷白名单 `World.cs:336` 不变 |
| 新 wire 结构/字段 | **无** | 不新增 `*Wire` 文件；不复用/不改 `BeholsterChargeWire` |
| 共享 Mod.cs | 1 行非追加型插入（:2560 后） | 需 sisyphus 侧写核准；避免与他 lane 冲突 |
| 共享 Bosses/BossDeath/World | **零改动** | 只在 watch 列表 |
| 其他 lane 依赖 | `#82`（本体）与 `#84`（WIP 基线） | #82 不承担故障材质；#84 未验收风险见文首 |
| runner/fixture 入口 | 复用既有：`-BossPresentationFixtureSource/Id/Issue/TargetFloor/RoomName/Repeats` | wrapper 已接线；布局缺陷见 §8.2 |
| 夹具身份 | `instance id=bossintro-glitchbeholster`，`test_id=boss-presentation/beholster-glitch-pair`，目录须匹配 `tests/fixtures/boss-presentation/glitch-beholster/` | `projectile-instances/bossintro-glitchbeholster.json` 现状；本票不改 |
| 离线门工具链 | csc v4 `-langversion:5`（`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`） | 与 `test_glitchbeholster_offline.ps1:41-42/80` 同口径 |
| 编译 | 主线、sisyphus 执行（窗内本 lane 0 编译） | `build_and_run.ps1:12`、`run_real_play_probe.ps1:343` |

---

## 10. 实施顺序与门禁（本 lane）
0. **epoch 5**：worktree ff-only 前移到 main `89bf7d2`；**epoch 6**：`git rebase 0522972`（#93 已合入），接线 1 行已落（§13.3）；patchHash 用 **merge-base 口径**。
1. 扩权已获（Rules.cs / GlitchBeholster.cs / 2 个 tests）；**Mod.cs 1 行排队 #93**。
2. 写 §6 的 2/3/6/7 四项（Mod.cs 不落）；每次编辑后 `git diff --stat` 自检越界=0。
3. 离线门：`tests/test_glitchbeholster_material_offline.ps1`：冻结期 `-NoCompile` 记 `SYNTAX_OK_COMPILE_DEFERRED`，窗解除后跑全量（csc v4 编译 + 5 突变）必须 `OFFLINE_PASS`；输出只落 `build/`，记输入 SHA256。
4. 提交（`refs #83`）→ patchHash8 = `git diff --binary $(git merge-base main HEAD)..HEAD -- src tests` 的 sha256 前 8 位（docs 不计）。
5. **G1' 合并前编译门**（sisyphus 2026-10-25 要求）：`git worktree add --detach <游戏根>\etgm-83-gate <候选sha>` → `New-Item -ItemType Directory -Force <gate>\build` → 在 gate 跑 `build_and_run.ps1 -BuildOnly` → 报 BUILD_EXIT/error CS/warning/DLL sha+bytes/src 文件数 → `git worktree remove --force` + prune。
6. 离线门 + G1' 绿 + minos 只读签章 → sisyphus 合并；evidence 只写离线读数、编译门读数与代码证据，**不写原生 PASS**（原生按 §8.3 记 NEEDS_NATIVE）。
7. 清理：删本轮 gate worktree 与 `build/` 下本轮输出（留轻量结果与身份），`local/` 有则只经 `tools/prune_local.ps1`。

## 11. 失败处置 / 回退
- 任一离线门红 ⇒ 按门反馈修正，不改判据；连续两次同因红 ⇒ 停手报 sisyphus REPLAN。
- 原生 FAIL_NATIVE：先判是否我改动导致（对比 host 断言仍绿、client 新断言红），保留原始收据；不擅自改夹具阈值。
- 原生 INVALID(missing-receipts)：先按 §8.2 判定是否 F-01；不是 F-01 则查 runner/fixture 布局与 barrier 超时，报 sisyphus。
- 回退：删 2 个新文件 + 还原 Mod.cs 1 行 + 还原 tests 断言（本 lane 未提交前 `git checkout -- <file>` 只对**本 lane 自有改动**使用；不碰他人文件）。

## 12. 未覆盖清单（诚实登记，不可当通过）
- U1 客机眼/瞳孔/触手（→#82）；U2 客机充能/激光音（→#82）；U3 客机死亡页 Glitchy 时序（本票置位在同层恒成立，若 #82 后续改动 `IsGlitchDungeon` 语义需重核）；U4 客机奖励底座故障散点逐点复现（RNG 在主机，客机不重放）；**U5 真实隐藏路线端到端：冻结令下现行 7 条入口口径无法覆盖（§8.0），按 `UNCOVERED(route:glitch-chest)` + NEEDS_NATIVE 待裁决**；U6 故障宝箱本体开箱动画/黑屏（`Chest.cs:1790-1802`，非 Boss 表现，票面外）。

## 13. 重排复核记录（a6b820f→de8a41c）
- 受影响文件（`git diff --stat a6b820f..de8a41c -- src tests`）：`BeholsterCharge.cs +21`、`BossDeath.cs +76`、`Bosses.cs +53`、`Mod.cs +20/−?`、`World.cs +148/−?`；`Protocol.cs`、`EnemyResources.cs`、`ReplicaParts.cs`、`BossDeathView.cs`、`tests/` 全部夹具/wrapper/analyzer/instance-record **零改动**。
- `Mod.cs` 变更块只在 :5959/:6182 附近（+4/+8）⇒ 本计划引用的 ≤4160 行号**全部不变**（已逐条重读确认：2260/2315/2335/2343/2345/2350/2396/2440/2471/2474-2502/2517/2524/2560/2563/2632-2737/3805/3983/3990-4010/4057-4160）。
- `Bosses.cs` 锚点重定：`BroadcastBossState 182`、`TickBossSync 354`、发送 414、`UpdateClientBossBars 979`、`ClearBossBars 1013`、`ClearBossState 1022`（+53 为 Meduzi 通道，与本票无重叠）。
- `BeholsterCharge.cs` 锚点重定：安装 52-56、postfix 57-84、owner 记账 73-80、采样 122-178、重放 179+/242-292、tick 327-376（+21 为 Meduzi muzzle 相关，主树语义不变）。
- `BossDeath.cs`：`DeathFlagsBoss 21`、`ReplayBossDeathShow 60`（+76 为 Meduzi 死亡秀，不涉 Beholster）。
- `World.cs`：载荷白名单 :336、`DeathFlagsBoss` 用法 :904 不变；`BuildEnemyDefinition` :779 不变。
- 未发现任何“语义变化会让本计划结论失效”的改动；#84 未验收的 caveat 见文首。

### 13.2 epoch 5 重排复核（de8a41c→89bf7d2，2026-10-25）
- 前移方式：**ff-only** `git merge --ff-only 89bf7d2`（无 reset/stash/force）；未跟踪文件仅本 PREREG 与 4 个新文件。
- 本票实现只新增 2 个 src 文件 + 4 个 tests 文件，**不触碰**任何既有 src 行（Mod.cs 1 行仍排队）；因此 main 的 #82 增补（新增 `src/EtgMultiplayerBeholsterChildren.cs` + tests/docs）不会改动本计划引用的既有行号。
- 复核方法：重跑 `git log --oneline de8a41c..89bf7d2 -- src tests`、`git diff --stat`，并按 §2 的锚点逐条 `grep -n` 重读；结果：§2 全部锚点仍命中（BeholsterController.cs 只读、不在树内，天然不变）。
- patchHash 口径变更：本票提交后改用 **merge-base**：`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests` 的 sha256（只含本 lane 自己那条提交的 delta）。

### 13.3 实施记录（2026-10-25，epoch 5→6）
- epoch 5（已被取代）：提交 `8181706a`（父 `89bf7d2`），patchHash8 `507dcfa0`（27308 bytes，4 files/441 insertions），`call-site=queued`。
- epoch 6（当前）：`git rebase 0522972`（#82/#93 已进基线）→ 代码 `3497d26` + 接线 `4e23915`（Mod.cs 仅 +1 行，落 :2563）+ 收尾 `a8ded1e`（注释改已接线、主机侧早退），`refs #83`。
- patchHash（merge-base=0522972）：`355932f401853e1c0767f574ae28f4387c29c59b0227056d8a991c00f063b956`（**patchHash8=355932f4**，**27971 bytes**；`git diff --stat 0522972..HEAD -- src tests` = **5 files, 442 insertions**）。
- 离线门（wired）：`OFFLINE_PASS items=26 failed=0`，`call-site=wired count=1`；单测 `passes=16 failures=0`；5 突变全部拒绝；结果 `build/issue83-material-offline-final/offline-result.json` sha256 `fc39601c…b6ed4`（3750 bytes）。
- G1' 编译门（wired）：gate worktree `<游戏根>\etgm-83-gate` @`a8ded1e3897aa0e8b4c5eeff3ebb2b2c55c03c44`，`BUILD_EXIT=0`、error CS=0、warning CS=72、DLL sha256 `d1aeb46c…014a` / **4430336 bytes**、src 349 files、gate 内 status=0；已 remove+prune。
- 状态：接线已生效；原生按 `NEEDS_NATIVE(route:glitch-chest-pending-route-infra)` 记账（等 #86 route 机制）。

---

## 14. 状态短句（当前）
`L83 | 实施完成(wired 离线门+G1') | 355932f4 | 需要:合并 | epoch_ack:6 | 阻塞:原生=NEEDS_NATIVE(route:glitch-chest-pending-route-infra) | rebaselined:a6b820f→de8a41c→89bf7d2→0522972, plan-updated:yes`
