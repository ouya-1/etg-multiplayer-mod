# #101 门之王（Door Lord）— PREREG、合规判定与离线证据回执

- 票号：#101（attempt a1）；执行者 hephaestus-101-a1。
- src epoch：**24**（按 sisyphus 口径）；baseCommit：**`e5481b122cdbd782b41be0b01062f1ea1a46387f`**（当时 main 实测）。ff 轨迹：`a6b820f` epoch0 → `de8a41cc` epoch4 → `69bcc85` → `bd075dc` epoch24（资产表落地）→ `e5481b1`（#80/#92/#78 tests 增量），均 ff-only。
- worktree：`.claude/worktrees/101-a1`；分支 `wt/101-a1`@`de8a41cc`。
- patchHash：**`-`**（本票零提交）。`a6b820f..de8a41cc` 内的 src/tests 差异是 base 前移带来的他人已提交内容，不是本票 patch；本票工作区只新增 2 个未跟踪文件。
- 结论：**裁定 A —— `UNCOVERED(route:door-lord-override-only)`**；票保持 open，不排原生窗，不产 PASS/FAIL，不判产品失败。

## 0. 结论摘要

1. 门之王 = 产品里的 **BossDoorMimic**（`BossDoorMimicIntroDoer`/`BossDoorMimicDeathController`/`Waves1|Burst1|Burst2|Flames1|Puke1`）。**代码侧不生成**：`decompiled/` 内提及 `DoorMimic` 的仅那 7 个 `BossDoorMimic*.cs` 与 `Gun.cs`/`GungeonFlags.cs`，无任何 Spawn 调用 ⇒ 落点完全由序列化资源表决定。
2. 资源表证据指向 **OverrideBosses 覆盖表**：表名字串 `BossTable_XX_`+`DoorMimic`（通配前缀），对照同 bundle 的常规表 `BossTable_02_Bashellisk`/`BossTable_04_Statues`/`BossTable_06_Lich`（均带数字层号）。覆盖表由 `OverrideBossFloorEntry`（`ChanceToOverride=0.01f` + `GlobalPrereqsValid`）+ `BossManager.HasOverriddenCoreBoss` 一次性门 + `BraveRandom.GenerationRandomValue()` 掷点决定。
3. 新合规判据 (c)/(f)（禁 pin、禁传送、禁直接 Spawn、收据 `pinUsed=false` 为硬条件）下，夹具无法把门之王放进真实 Boss 门后；seed 892748981 固定后"该层出哪只 Boss"是定值但离线不可算。⇒ 路线不可达，不是产品失败。
4. 交付物：本文件 + `tests/analyze_door_lord.py`（离线门，`--evidence` 可复现 §8 读数）。**不建夹具目录、不填占位值、不开窗。**

## 1. 允许路径（write_scopes，硬边界）

- `tests/fixtures/boss-presentation-door-lord-room/`
- `tests/analyze_door_lord.py`
- `docs/current/issue101-door-lord-plan.md`（本文件）

## 2. write_files（实际落盘）

| 文件 | 状态 | 说明 |
| --- | --- | --- |
| `docs/current/issue101-door-lord-plan.md` | 已写 | 本 PREREG + 裁定 + 证据回执 |
| `tests/analyze_door_lord.py` | 已写 | 离线门；`--evidence` 复现资源表读数；`--fixture` 为将来夹具的结构门（当前无夹具可检） |
| `tests/fixtures/boss-presentation-door-lord-room/*` | **未创建** | 判据 a 需真实 BossGuid + TargetFloor；二者未证实，填占位值=硬造 ⇒ 裁定 A 下不建 |
| 夹具 `run.ps1` | 未创建 | 若将来建，逐字节复制 `boss-presentation-template/run.ps1`（仅 testId 替换），断言零改动 |

**判据是否变化：无。** 未新增/修改任何既有夹具断言，未改模板，未改共享驱动。

## 3. watch_files（只读，严禁修改）

- `tests/run_real_play_probe.ps1`（`:640-651` 复制驱动、`:840` 注入 csc、`:641-648` testId/Issue/层等值校验、`:5` `-Seed 892748981`）
- `tests/RealPlayBossPresentationFixture.cs`（共享流程；收据固定 `pinUsed=false, armWrites=0`）
- `tests/RealPlayBossRoomEntry.cs`（`Resolve` 只扫 `BossManager.BossFloorData`；`Arm` 写 `PriorFloorSelectedBossRoom`）
- `tests/fixtures/boss-presentation-template/`（`new_fixture.ps1`/`observer.cs.txt`/`run.ps1`/两个 md 模板）
- 产品只读关注：`src/EtgMultiplayerBossChildren.cs`（`GetComponent<BossDoorMimicIntroDoer>()` 通道）、`src/EtgMultiplayerMimicBeam.cs`（`9189f46c…` 光束身份）

## 4. 验收映射（N1–N5 × 六面；本票全部"未观测"，N3 不适用）

| 阶段 | 期望观察 | 来源 | 状态 |
| --- | --- | --- | --- |
| N1 入场（真实门替换 + 入场光束） | `PlayerWalkedIn` 取最近 `GungeonBossDoor*` → `StartIntro` 收集 `"Eye Fire"` 子 animator；`EndIntro` 关闭 `sealAnimators[0].sprite` 渲染器、复原位置并 `specRigidbody.Reinitialize()`、恢复影子 alpha | `decompiled/BossDoorMimicIntroDoer.cs:81/:115` | 未观测（路线不可达） |
| N1 入场（phantom blocker） | `SpawnDoorBlocker` 在 `ParentRoom` 的 `IntVector2(22,-5)` 实例化 `Dungeon.phantomBlockerDoorObjects` 并 `Seal()` | `decompiled/BossDoorMimicIntroDoer.cs`(约 :215-227) | 未观测 |
| N2 战斗 | 7 波 `teeth_wave`、36×`teleport_burst`、5×36 `burst`、70×`flame`（`"right eye"/"left eye"`）、`puke_burst/puke_snake` | `decompiled/BossDoorMimicWaves1.cs` 等 5 个 | 未观测 |
| N3 转阶段 | 产品无独立阶段控制器（仅 `GuardedSelection` 选择态） | `decompiled/BossDoorMimicIntroDoer.cs:7` | **不适用**（须写"不适用+来源"，不得算通过） |
| N4 死亡 | `HealthHaver.OnPreDeath` → `BossDoorMimicDeathController.OnBossDeath` → `PhantomDoorBlocker.Unseal()` | `decompiled/BossDoorMimicDeathController.cs:15` | 未观测 |
| N5 退场 | `OnDestroy` 解除封印 + 恢复 `sealAnimators` 渲染器 | `decompiled/BossDoorMimicIntroDoer.cs`(OnDestroy) | 未观测 |

## 5. 原生免除与否及理由

- **未免除**，但按裁定 A 本轮**不排窗**：门之王在合规判据下不可达，产出 `UNCOVERED(route:door-lord-override-only)`；不做 PASS/FAIL、不算产品失败、不消耗原生窗。

## 6. 依赖自检（共享注册点/不确定项）

- 注册点：驱动须落在 `tests/fixtures/<test_id>/`（`:645-646` 比较 FullName）；同目录 `issue-registration.md` 正文含 test_id（`:647-648`）；`-BossRoomEntry` == test_id 且无 `-FloorProgression`（`:641`）。
- 观察器接入：`RealPlayBossPresentationFixture.cs:53-83` 反射调用 `RegisterBossFixtureObserver` ⇒ 不改共享驱动即可挂观察器。
- 层号约束：`-BossPresentationFixtureTargetFloor` 与 `-BossRoomTargetFloor` 必须 1–5 且相等（`:642`/`:14`/`:18`）；不得造替代入口。
- 不确定项：①门之王 AIActor 的 `EnemyGuid` **未证实**（`enemies_base_001` 内 `BossDoorMimic` 附近曾见候选 `fa6a7ac20a0e4083a4c2ee0d86f8bbf7`，bundle 为压缩段，**不作绑定值**）；②覆盖表 `AssociatedTilesets`/`GlobalBossPrerequisites` 未离线解开（`brave_resources_001` 仅取到资源名 `AAA_BOSS_MANAGER`）。

## 7. 七条合规判据对照（a–g）

| 判据 | 结论 | 依据 |
| --- | --- | --- |
| a 具名目录 + `new_fixture.ps1` 生成 + 真实 Guid/Room + Floor 1–5 | 部分（房型可确证，Guid/Floor 未证实） | §6 不确定项；填占位值=硬造 ⇒ 不建 |
| b `mode=native-elevator-direct-boss-room` + run.ps1 强制 + preview 四项 | 可满足 | 模板原样 |
| c 电梯直达→集合→真实 Boss 门；不清房/不传送/不直接 Spawn | 形式可满足，实质不可达 | §9 |
| d 原角色持枪/瞄准/移动/原生扳机/弹道伤害 | 可满足 | 共享驱动拥有该链路 |
| e 观察器默认 INCOMPLETE；到达/击杀/exit 0 不算通过 | 可满足 | `Observation.status` 默认 INCOMPLETE |
| f 双端 roomEntry 一致 + `normalRoomsCleared=0` + `pinUsed=false` + `forbidden=none` | **不满足** | 定点出现只能 pin（`Arm` 写 `PriorFloorSelectedBossRoom`），与 f 冲突；裁定 C 已否决 |
| g 双端收据同目录 + layout preflight | 可满足 | wrapper 保证 |

## 8. 资源表绑定证据（只读；`python tests/analyze_door_lord.py --evidence` 可复现）

来源文件：`<game>/EtG_Data/StreamingAssets/Assets/shared_auto_001`，bytes=23204686，sha256=`b1cd6447a5e9104448d38700abef91817bf875d95f8b94ae3adbdf1239c716fc`。

| 读数 ID | 读数 | 含义 |
| --- | --- | --- |
| EV2 | `BossDoorMimicRoom01` count=1 offset=4266361 | 该 Boss 的房型原型名 |
| EV3 | `a9faf9fe-bfbc-4270-9d68-c54118de0fa6` count=1 offset=4266395 | 房型资源 GUID |
| EV4 | `BossTable_XX_` offset=3573746 与 `DoorMimic` offset=3573762 相邻（≤64B） | 通配层号表名 ⇒ 覆盖表 |
| EV5 | `BossTable_02_Bashellisk`/`BossTable_04_Statues`/`BossTable_06_Lich` 全部存在 | 校准：常规表名带数字层号 |
| EV6 | `9189f46c47564ed588b9108965f975c9` count=1 offset=4266509 | `BossDoorMimic_Beam` 演员 GUID，与 `src/EtgMultiplayerMimicBeam.cs` `MimicBeamGuid` 一致 |
| EV7 | `brave_resources_001`: `AAA_BOSS_MANAGER` count=1；`BossTable`/`DoorMimic` count=0 | BossManager 资源名（`GameManager.BossManager => BraveResources.Load<BossManager>("AAA_BOSS_MANAGER", ".asset")`）；表内容在压缩段内，未离线解开 |
| EV8 | `enemies_base_001`: `BossDoorMimic` 串 3 处；裸 32-hex token 630 个 | 只能给候选，**不作绑定值** |

**未证实项（诚实边界）**：门之王 AIActor `EnemyGuid`；覆盖表 `AssociatedTilesets`/`GlobalBossPrerequisites`/`ChanceToOverride` 实际值；seed 892748981 下 3/5 层是否命中覆盖。

## 9. 为什么合规路径不可达

1. `BossManager.SelectBossRoom()`：优先 `PriorFloorSelectedBossRoom`（只由 pin 写）；否则覆盖表分支——`HasOverriddenCoreBoss` 且 `GlobalPrereqsValid(tileset)` 且 `BraveRandom.GenerationRandomValue() < ChanceToOverride`（默认 0.01）才替换并打印 `Boss overridden: <Annotation>`；未命中走常规表 `SelectByWeight()`。
2. 夹具 seed 固定（`run_real_play_probe.ps1:5` 默认 892748981）⇒ "该层出哪只 Boss"对该 seed 是定值，但只能由运行得知。
3. 同 seed 既有实机数据：1 层 `GatlingGullRoom05`、2 层 `MeduziRoom01`（`docs/current/enemy-native-presence-inventory-20261019*.json|md`）、4 层 `DemonWallRoom01`（`docs/current/HANDOFF-20261024.md`）——覆盖在这三层未命中。
4. 取舍：要门之王只能碰运气（数量级 1%/层）或 pin（判据 f 明禁）⇒ `UNCOVERED(route:door-lord-override-only)`。

## 10. 裁定结果（sisyphus，epoch 4）

- **A 采纳**：记账 `UNCOVERED(route:door-lord-override-only)`；票 open；不排窗；本 PREREG + §8 资源表为交付物；不产 PASS/FAIL。
- **C 否决**：pin/arm 破坏"房间自然到达"不变式（收据 `pinUsed=false` 是硬条件），不给例外。
- **B 暂缓**：discovery 观测（只记录 3/5 层 FLOOR_BOSS 房名与 `Boss overridden` 行、不作 PASS/FAIL）思路保留，待原生窗解冻 + 用户同意推进存档后由 sisyphus 单独排并标 `discovery-not-evidence`。
- 资源表证据已由 sisyphus 收入票面证据链；缺项一律写"未证实"，**不填占位值**。

## 11. 离线门执行记录

- 命令（在 worktree 根执行）：
  - `python tests/analyze_door_lord.py --evidence --out <temp>/door-lord-evidence.json`
  - 负控：`python tests/analyze_door_lord.py --fixture tests/fixtures/boss-presentation-door-lord-room`、`... --fixture tests/fixtures/boss-presentation-template`
- 读数：evidence 模式 **9/9 PASS**（EV0–EV8，exit 0）；负控 1（目录不存在）→ `FAIL FX1-directory`；负控 2（拿模板目录冒充夹具）→ `FAIL FX1/FX2`（目录名与 testId 不符、无 fixture.json）。
- 回执文件：`%TEMP%\lane101\door-lord-evidence.json`（临时，不入库）。
- 边界：离线门只复现"资源表里有什么"，**不构成原生证据、不构成产品验收**。

## 12. 证据回执（本票交付）

| 项 | 值 |
| --- | --- |
| 交付文件 | `docs/current/issue101-door-lord-plan.md`、`tests/analyze_door_lord.py`（均未跟踪、未 add/commit） |
| 本票提交 | 0（patchHash `-`） |
| baseCommit | `de8a41ccd0db3ae606a7c2310bee6e102eaed8da`（epoch 4；branch `wt/101-a1` 已 ff，HEAD==base） |
| 离线门 | 9/9 PASS + 2 个负控 FAIL（按预期） |
| 未覆盖项 | 门之王 AIActor `EnemyGuid`；覆盖表 `AssociatedTilesets`/`Prerequisites`/`ChanceToOverride`；seed 892748981 的 3/5 层掷点结果；N1–N5 全部实机格 |
| 记账 | `UNCOVERED(route:door-lord-override-only)`，票 open |

## 13. 清理与回滚

- 本轮无 `build/` 输出、无 `local/` 改动、无入库产物；临时文件只在 `%TEMP%\lane101\`。
- 回滚：删两个未跟踪文件即可（`docs/current/issue101-door-lord-plan.md`、`tests/analyze_door_lord.py`）；分支保留在 `de8a41cc`。
- 未触碰主树、`wip/84-scream2`、共享驱动与模板。
## 14. epoch 24 增量：Boss 资产表、离线解包、BuildOnly/CompileOnly 真读数

### 14.1 权威取值表（main `bd075dc`）

`docs/current/boss-asset-table-20261025.md:72` 的 #101 行原文：层=`隐藏（替代 Boss，具体层/房待资源表）`、`tileset=UNVERIFIED`、`bossGuid=UNVERIFIED（缺 guid）`、`房名=UNVERIFIED（缺房名）`、验证方式=`仓库内无 32hex、无房名（grep -rn "DoorLord" 命中 0）`。本 PREREG 与该表一致：**没有可用的 bossGuid / 房名 / 层**，因此不建夹具、不填占位值。该表 §1 给出层↔tileset 权威对应（1=`CASTLEGEON`、2=`GUNGEON`、3=`MINEGEON`、4=`CATACOMBGEON`、5=`FORGEGEON`；隐藏层见原表），本票将来取层只能引用该表。

### 14.2 离线资产解包（只读；来源=离线资产解包，非原生观测）

- 方法：自写 UnityFS 读取器（Bundle `v6`、`flags=0x43 ⇒ LZ4HC`、`blocksInfo` 紧跟 header、块表 2892 项且压缩块总长恰等于文件余量 16,511,279 B）→ 解压 `enemies_base_001` 得 378,980,684 B 明文。
- 命令：`python <temp>/unityfs.py <game>/EtG_Data/StreamingAssets/Assets/enemies_base_001`（临时脚本与中间文件均不入库）。
- 复核素材：`shared_auto_001` bytes=23204686 sha256=`b1cd6447a5e9104448d38700abef91817bf875d95f8b94ae3adbdf1239c716fc`；`enemies_base_001` 解压后 sha256=`5c78091c9a30a6ff5763a0c8db379a218fe4b444a87d5a6804b5cc3da570aec5`。
- 命中：`Assets/Data/Enemies/Bosses/BossDoorMimic.prefab` @11119020；GameObject 名 `BossDoorMimic` @36911652；显示名 `Boss Door Mimic` @10803872；`BossDoorMimic_Beam` @45867428。
- **结论：EnemyGuid 仍未证实。** 用表内 11 只已知 Boss 的真 guid 做校准后，只有 10 只的「显示名 → 32hex」相邻关系成立；而 `5e0af7f7d9de4755a68d2fd3bbc15df4`（表内=`Cannonbalrog`）在包内与显示名 `Boss Door Mimic` 相邻 ⇒ 纯字符串相邻**不能**证明绑定（相邻名可能属于上一个对象）。故不把 `fa6a7ac20a0e4083a4c2ee0d86f8bbf7`（`BossDoorMimic` 名附近候选）或 `5e0af7f7…` 写成 bossGuid，改记 `UNVERIFIED(asset:enemyguid-string-adjacency-insufficient)`。
- 追加取证（同一读取器，`shared_auto_001`）：blockCount=2642、解压 346,281,900 B、sha256=`0e2648aee651226e319fd556f18b3a90a7533eee9076813000e0da559ec6b29b`；`BossDoorMimicRoom01` 仅 1 处 @71,347,968，±800B 内**只有** `a9faf9fe…`（房型资源 GUID）与 `9189f46c…`（光束演员），**没有**门之王 boss actor 的 GUID 明文 ⇒ 该房的 boss actor 不是以明文字符串形式放在这里，进一步说明必须做对象级解析才能取 guid。
- 若要拿真值需要「对象级」解析（`m_Container` → pathID → AIActor MonoBehaviour 字段序），属新的工具工作，不在本轮交付内。

### 14.3 `build_and_run.ps1 -BuildOnly`（G1）读数

| 项 | 读数 |
| --- | --- |
| BUILD_EXIT | 0（`BUILD-OK NOT-DEPLOYED`） |
| error CS / warning CS | 0 / 72 |
| src 文件数 | 354 |
| DLL | bytes=4468736 sha256=`09e513c7fdeebde22d48c6f71aa2fa9534e1915347f8d478f4d0fc885d29f5c4` |
| rsp | bytes=61702 sha256=`dc8c523d6e8debb0a50d10f1bc0236cb257abf92599a03c48d7ad3bc16d9fceb` |
| 构建时刻 | 2026-10-25T04:34:59+08:00 → 04:35:01（2.1 s） |
| 日志 | `build/g1p-101-20261025-043459/build-only.log`（worktree 内，gitignored） |

### 14.4 main runner `-CompileOnly` 基线读数

命令：`pwsh -NoProfile -File tests/run_real_play_probe.ps1 -CompileOnly -OutputDirectory build/g1p-101-compileonly`（无夹具源，故 `-BossPresentationFixtureSource` 为空）。

| 项 | 读数 |
| --- | --- |
| `COMPILE_ONLY_SOURCES` | 132 |
| `COMPILE_ONLY_FIXTURE_INCLUDED` | False |
| cscExit / status | 0 / COMPILE_OK |
| probe DLL | bytes=5301760 sha256=`93e085b65b3b22d2e3e9ce5670227b31f2764f8ad53344bbb580cf869bc88f93` |
| 引用产品 DLL | `build/EtgMultiplayerMod.dll` sha256=`09e513c7…`（同 14.3） |
| 收据 | `build/g1p-101-compileonly/compile-only-result.json` |

### 14.5 离线门（`tests/analyze_door_lord.py`）读数

命令与结果（worktree 根）：

- `python tests/analyze_door_lord.py --evidence --selfcheck` ⇒ **21/21 PASS**，exit 0：证据 9 项（EV0–EV8）+ 自证 12 例（1 正控 + 11 负控），末行 `OBSERVATION-GATE-CHECKS checked=12 failed=[]`（对齐 #80 口径）。
- 负控（真实路径）：`--fixture tests/fixtures/boss-presentation-door-lord-room`（目录不存在）⇒ `FAIL FX1-directory`，exit 1。
- 交叉核对（真实 main 夹具）：`--fixture tests/fixtures/boss-presentation-gorgun-room --test-id …` ⇒ FX1/FX2/FX4/FX7/FX8 PASS；FX3/FX5/FX9 因本 gate 固定 #101 身份而 FAIL（预期）；FX4b FAIL 因该夹具生成于 `seed`/`pinBossRoom` 落地之前（预期）；FX6 FAIL 因其 `run.ps1` 出自旧模板（预期）。
- 判据面：FX4 校验 main 生成器的 route 包装（`schema`/`id`/`kind=elevator-direct`/`steps[2]`/`bossDoorStep=1`/`gatherRequired=true` + 两步 `allowRoomClears=false`）；FX4b 校验 `seed` 与 `pinBossRoom=false`；FX6 校验 `run.ps1` 与当前模板逐字节一致（仅 testId 替换）；FX7 校验 `FloorCount = 2` 且无 `floor-progression.json`；FX11 负向禁止 pin / 直生成 / 瞬移 / `RunFloorProgression` / PASS 分支。

### 14.6 记账与待验项

- 记账（sisyphus 已裁定接受）：**`BLOCKED(entry-capability)`** + `UNVERIFIED(asset:enemyguid-string-adjacency-insufficient)` + `UNCOVERED(route:boss-door-mimic-override-rng)`；不建 `fixture.json`/`route.json`/`driver`/`run.ps1`，不填任何占位 guid。能力缺口说明：——缺 bossGuid（解包未证实）+ 缺真实房名的可复核来源；`BossDoorMimicRoom01` 来自 `shared_auto_001` 明文串可作房型证据，但该房在固定 seed 892748981 下不自然生成。票保持 open，不排窗、不产原生结论。
- 待验项（sisyphus 已转 #86 评估，我不开窗）：`pinBossRoom` 走 `BossManager.PriorFloorSelectedBossRoom`（生成窗口内逐帧 Arm）能否**绕过** `OverrideBosses` 的 1% 掷点直接选到 `BossDoorMimicRoom01`。若能，则在 pin 合规口径变更后可重新评估建夹具；若不能，维持 `UNCOVERED(route:door-lord-override-only)` / `BLOCKED(entry-capability)`。
- 未改动：`src/`（本轮零改动，scope 已批但无真值可写）、模板、共享驱动、主树、`wip/84-scream2`。
