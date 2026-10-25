# #89 大祭司 High Priest（第 4 层 Hollow 标准 BOSS 房）— 重开轮 PREREG（零原生结论）

- 票：[#89](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/89) ｜ lane：hephaestus-89-a1 ｜ 分支：`wt/89-a1`
- worktree：`<game>/multiplayer_mod/.claude/worktrees/89-a1`（与 #88 Treadnaught lane 的 `etgm-88-a1` / `wt/88-a1` **无关**，不碰）
- base（main = origin/main）：`bd075dce482968dfefa02cd562b94d02f0a11010`（epoch 24；本轮由 `69bcc85` rebase 到 `bd075dc`，docs-only 无冲突）
- 阶段：**PREREG 草稿 → 冻结后交付**。两项前置未就绪前**不生成夹具目录**：①#86 `pinBossRoom`/`seed` 合入；②`docs/current/boss-asset-table-20261025.md` 到货（§4）。
- 本轮边界：**零原生结论**（不开游戏、不跑原生、不占 native 队列）；`src` 零改动（除非发现真缺口并先报批）；不碰他人 lane/主树；报告后不再 amend。

---

## 0. 与上一轮的关系（为什么重开）

| 项 | 上一轮（旧 lane 实例，worktree `etgm-89-a1`，已删除） | 本轮 |
|---|---|---|
| 计划/证据 | `docs/current/issue89-highpriest-plan-20261024.md`、`issue89-highpriest-evidence-20261024.md`（均在 main，**保留、不改、不删**） | 只新增本 PREREG + 纠正段（§2） |
| 夹具 | `tests/fixtures/boss-presentation/highpriest/`（旧式 `case.json`+`receipt.schema.json`，**非**模板生成） | 用 main 模板 `new_fixture.ps1` 一次生成 `tests/fixtures/boss-presentation-highpriest-room/`（§6） |
| 驱动 | `tests/RealPlayBossPresentationHighpriest.cs`（2202 行；含直接生成与瞬移，见 §1.1） | 只读观察器（§9），不触发生成/瞬移/清房/推进 |
| 判定 | 卡住了（§7.1 记 6 条 `FAIL_NATIVE`） | 该 6 条按 §2 明确**推翻**；本轮不出产品判定 |

---

## 1. 复盘：上次「卡住了」的真实原因（证据行号）

结论一句话：**不是产品码问题，也不是「原生不可达」；是夹具不合规（直接生成 boss 演员 + 瞬移玩家进棚内原型房）叠加一条对 boss 永远不成立的清房量具 ⇒ 那批原生结论不可归因产品。**

### 1.1 夹具不合规（硬证据）

| # | 证据 | 说明 |
|---|---|---|
| 1 | `tests/RealPlayBossPresentationHighpriest.cs:1324` `AIActor.Spawn(bossPresentationHighpriestPrefab, bossPoint, room, ...)` | 在冻结 arena 原型房里**直接生成 boss 演员**，不是「电梯直达真实 Boss 层 + 双端 Boss 门集结」 |
| 2 | `tests/RealPlayBossPresentationHighpriest.cs:1313` `player.WarpToPoint(playerPoint, false, true);` | 瞬移玩家进棚，取代原生**电梯下行 + 集合** |
| 3 | `tests/ProbeBossRoutePlan.ps1:82-86`（三条禁用正则 `AIActor.Spawn` / `WarpToPoint` / `Teleport`）+ `:174-177`（抛出点） | 共享校验器对这两处的判词就是 `INVALID(fixture-noncompliant:direct-spawn)`；与 #85 上一窗被判 INVALID 同一族 |

⇒ 该夹具下即使双端收据齐全，也**不是**票面要求的「真实 Boss 房 + 原生传输」证据；原生窗口每开一次都在重复同一类不合规。

### 1.2 量具对 boss 不成立（硬证据）

| # | 证据（原生） | 说明 |
|---|---|---|
| 4 | `decompiled/AIActor.cs:1455` `bool flag = !base.healthHaver \|\| !base.healthHaver.IsBoss;`；`:1461-1464` `if (ParentRoom != null && flag) { ParentRoom.DeregisterEnemy(this); }` | `OnDestroy` 路径**故意**对 boss 跳过注销 ⇒ 任何「注册数归零」类量具对 boss 不成立 |
| 5 | `decompiled/Dungeonator/RoomHandler.cs:4206` `if (!HasActiveEnemies(ActiveEnemyType.RoomClear))` → `:4222-4224` `ProcessRoomEvents(ON_ENEMIES_CLEARED)` / `OnEnemiesCleared()`；谓词实现 `:4106-4120`（过滤 `IgnoreForRoomClear`） | 原生清房谓词是 `HasActiveEnemies(RoomClear)`，**不是** `GetActiveEnemiesCount(All)==0` |
| 6 | `decompiled/AIActor.cs:2949` `Die` → `:2951` `ForceDeath` → `:3185-3203` boss 专属 `Dungeon.FloorCleared()` → `:3218` **无条件** `parentRoom.DeregisterEnemy(this)` | boss 死亡**确实**会走注销，但走的是这条死亡链，不是 `OnDestroy` |

旧窗口的 `death-clear` 判据用的是 `room.GetActiveEnemiesCount(All)==0`（见证据文档 §7.4 原文「量具是 `room.GetActiveEnemiesCount(All)==0`」）⇒ 与 #4/#5 冲突，属量具缺陷。

### 1.3 残留不确定（不当判据，只如实记）

旧读数 `activeEnemiesAfterDeath=1`、`actorDestroyedFrame=-1`（证据文档 §7.4）与 #6「无条件注销」**互相冲突** ⇒ 旧驱动的「death」边沿很可能不是真死亡，或量的不是目标 actor。**本轮不引用任何旧读数作判据。**

---

## 2. 历史结论纠正（明确推翻，不删旧文档）

- **对象**：`docs/current/issue89-highpriest-evidence-20261024.md` §7.1 的 `FAIL_NATIVE 6 条`（3×`FAIL_NATIVE(death-clear)`：A 三 cycle `death=7527/7487/7543`、`roomCleared=-1`；+ 3×配套 `FAIL_NATIVE(status)`）。
- **更正**：这 6 条**不是产品失败**，是**量具缺陷**（判据用了 `GetActiveEnemiesCount(All)==0`，而 boss 的正确清房谓词是 `HasActiveEnemies(ActiveEnemyType.RoomClear)`，依据 §1.2 #4/#5/#6）。`issue89-highpriest-evidence-20261024.md` §7.1 的「机器层 FAIL_NATIVE 6 条」应读作 **`INVALID(fixture-gauge:boss-room-clear)`**，不得计入产品判定。
- **处理**：旧文档**保留原文不改**（不删、不改写失败记录）；本条为唯一纠正记录。上一轮「卡住了」中可归因产品的部分因此在证据上**不成立**；本轮重开取证。
- **提级**：sisyphus 2026-10-25 已就本条提级；正确量具建议见 §13。

---

## 3. 产品码只读核对（main @ `69bcc85`；rebase 到 `bd075dc` 后 `git diff --stat 69bcc85..bd075dc -- src` 为 **空**，引用的 `src/` 行号不变）

### 3.1 票面三条关闭条件 → 现有产品通道

| 票面关闭条件 | main 上已有的通道（只读核对，不改） | 结论 |
|---|---|---|
| 独立头部与项链子对象**分别**记录 | `src/EtgMultiplayerBossChildren.cs:74`（`HighPriestIntroDoer` 进 0xAD 白名单）；`:210-220`（head = `priest.head.sprite`、amulet = `FindHighPriestAmulet` **两个独立源**）；`:164-177`（amulet 只按「直接子节点名 `amulet` + 集合名 `Boss_High_Priest_Collection`」身份解析，同名多实例即返回 null，**不猜**）；`:267-271`（稳定路径 `$etgm-high-priest/head/` 与 `$etgm-high-priest/amulet/` 各自独立）。原生 head 为序列化字段：`decompiled/HighPriestIntroDoer.cs:8` | **在位**，无缺口 |
| Mergo 黑房：战斗进入 / 转阶段进出 / 清房复原**分别**记录 | `src/EtgMultiplayerRoomLighting.cs:62`（patch `RoomHandler.HandleBecomeTerrifyingDarkRoom`）、`:106-112`（采样 `RenderSettings.ambientIntensity` / `dungeon.PlayerLightRadius` / `PlayerLightIntensity` / `Pixelator.pointLightMultiplier` + `IsDarkAndTerrifying`/`PlayerIsLight` 两 flag）；客机应用 `src/EtgMultiplayerRoomLightingVisual.cs:42-78`、复原 `:100-116`；线格式 `src/EtgMultiplayerRoomLightingWire.cs:10`（`Active=1, Dark=2, PlayerLight=4`）；清房复原 `src/EtgMultiplayerRoomDarkness.cs:7-25` | **在位**，无缺口（触发归属见 §11 `UNCOVERED`） |
| 消失/返回按**攻击子状态**，不假定重播入场卡 | 原生状态机 `decompiled/HighPriestMergoBehavior.cs:43`（`m_state`）、`:80`（OutAnim）、`:98-107`（OutAnim→Fading，`:104` `ToggleRenderers(false)`、`:107` `BecomeTerrifyingDarkRoom`）、`:111-115`、`:122-128`（`EndTerrifyingDarkRoom`）、`:144-149`（→InAnim，`:149` `ToggleRenderers(true)`）、`:154`、`:178/:186`（收尾复原）、`:198-204`（`OnActorPreDeath` 在黑中死亡时结束黑房） | 通道在位；「不重播入场卡」是**判据**（§7.3），不是产品改动 |

### 3.2 缺口判定

**本票 `src` 最小缺口 = 0 ⇒ tests-only。** 不改已验收路径（0xAD / 0xB8 / 0x10）。若逐行核对发现真缺口，先报 sisyphus 并单列，不在本轮静默改 src。

### 3.3 跨票产品缺口（独立条目，票号无关，不改 src）

`PRODUCT-GAP(cross-ticket): client-boss-intro-gull-only` —— 本 Boss **没有专属客机入场通道**，而通用入场回放只对 Gatling Gull 有素材：

> **脚注（码名沿用历史命名）**：token 名保留 `gull-only`（多票复用，改名会乱），但**实际语义 = 该 Boss 无专属客机入场通道、通用回放仅对 Gatling Gull 生效**。实测现有**两条**客机入场通道：①**Meduzi（= Gorgun 的内部命名**，`tests/fixtures/boss-presentation-gorgun-room/fixture.json:5,10` bossType=Gorgun / expectedRoom=MeduziRoom01）：`src/EtgMultiplayerBosses.cs:880-886` `TryStartClientMeduziIntro`（门槛 `MeduziIntroDoer`），调用点 `:598`（在 `:599` 早退**之前**）；②**GatlingGull**：`:200`（`:199` 起）bit3 只在 `gull != null` 置位、`:223-229` 只对 `gullAnimator` 填 `introSprite/introPosition/introHeight`、`:599`/`:802` `(frame.flags & 9) != 9` 早退。High Priest 两条都不占 ⇒ 走通用路径。

- host 侧：`src/EtgMultiplayerBosses.cs:200` `| (gull != null ? 8 : 0)` 只在 `gull != null` 时置 bit3；`:222-229` 只对 Gull 填 `introSprite/introPosition/introHeight`（`gunSprite` 在 `:230-237`）。
- client 侧：`src/EtgMultiplayerBosses.cs:599` 与 `:802` 两处 `if ((frame.flags & 9) != 9) { ... return; }` ⇒ 非 Gull 的 Boss 在客机不建/不持入场替身。
- 影响面：所有非 Gull Boss 的客机入场回放（#77/#79/#80/#82/#85/#86/#87/#92/#93/#101 等）。
- 处理：本 lane **只登记**（`UNCOVERED(product-gap:client-boss-intro-gull-only)`，§11），由 sisyphus 提级给 Lead 决定是否开产品票；**不顺手改 src**。

### 3.4 客机入场回放入口自证（Lead 裁定：**A 类** ⇒ 入场段不可判 PASS）

**结论：A 类。本 Boss 在 `src/` 里没有专属入场实现，客机入场依赖通用路径，而通用路径当前只对 Gatling Gull 有素材 ⇒ head/amulet 的 GenericIntro 入场段不可判 PASS。**（现有专属客机入场通道只有两条：Meduzi=Gorgun `src/EtgMultiplayerBosses.cs:880-886`（`:598` 调用）与 GatlingGull `:200/:223-229/:599`；二者都不适用本票，见 §3.3 脚注。）

grep 自证（本 worktree，main @ `69bcc85`，命令与原始输出）：

1. `grep -rnE 'HighPriest|high-priest|highpriest' src/` —— 全部命中只在 `src/EtgMultiplayerBossChildren.cs`（0xAD 子件镜像），**没有**任何 `EtgMultiplayerHighPriest*Presentation*.cs`：
   - `:74`（白名单 `HighPriestIntroDoer`）、`:164/:166/:210/:218`（head/amulet 身份解析）、`:267/:270/:271`（稳定路径 `$etgm-high-priest/head/`/`amulet/`）
2. `ls src | grep -iE 'intro|presentation'` —— 专属表现文件清单：`EtgMultiplayerBlobulordPresentation` / `BulletKingPresentation` / `DragunIntro{Capture,Resources,Sampler,Transport,Visual,Wire}` / `FoyerPresentation` / `GullIntroPresentation` / `GunChildPresentation` / `GunPresentation` / `LobbyPresentation` / `MeduziPresentationWire` / `MimicIntro` / `OldKingPresentation` / `PlayerPresentation` / `RoomPresentation` —— **无 HighPriest**。
3. 通用路径的 Gull 专属事实（判据来源）：
   - `src/EtgMultiplayerBosses.cs:200` `| (gull != null ? 8 : 0)` —— bit3 只在 Gull 置位；
   - `:223-229` `if (gull != null && gull.gullAnimator != null) { ... frame.introSprite / introPosition / introHeight ... }` —— 只对 Gull 填入场素材；
   - `:599` `if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }` 与 `:802` 同形 —— 客机只对 Gull 建/持入场替身。
4. 因此写入窗判据（§7.4 表末行）：**`UNCOVERED(product-gap:client-boss-intro-gull-only)` 是本票入场段的固定未覆盖项**；A/B 两端 head/amulet 的入场段只做只读记录，**不作 PASS 依据**。atlas 的「Gull-only 泛化」产品票落地后本条可改判。

---

## 4. 资产值（**UNVERIFIED，不许猜、不填占位**）

`docs/current/boss-asset-table-20261025.md`（#80 产出）**已合入 main `bd075dc`**（本 lane 于 rebase 后实读）；High Priest 行（`:60`）给出：楼层 `4`、tileset `CATACOMBGEON`、**bossGuid 与房名仍 `UNVERIFIED`**，并附硬约束「不得猜 guid；需窗口用 `GenericIntroDoer+HighPriestIntroDoer+healthHaver.IsBoss` 反查后再回填本表」（`:105` 同口径）。

| 字段 | 用途 | 现状 | 缺什么 |
|---|---|---|---|
| `bossGuid`（32 hex） | `new_fixture.ps1 -BossGuid`、route step 1 `expect.bossGuid`、双端 `roomEntry.room.bossGuid` | **已交付**：`6c43fddfd401456c916089fdd1c99b1c` | 来源：#80 UnityPy 只读实读 `enemies_base_001` GameObject `HighPriest`（pathId 8522427445561518482）→ `AIActor` 组件（pathId -8879347754254379803）→ 字段 `EnemyGuid`；经 sisyphus 2026-10-25 转达。表回填在 #80 的 `578d5b6`（合入后自动生效） |
| `expectedRoomName` | `-ExpectedRoomName`、双端 `roomEntry.room.roomName` | **已交付**：`HighPriestRoom01` | 来源：#80 实读 `shared_auto_001` `PrototypeDungeonRoom`（pathId -3728733765924547173，category=3=BOSS），被 `GenericRoomTable BossTable_02a_HighPriest`（pathId -314566538152979770）`includedRooms[0]` 引用。**注**：`02a` 不是层号（#80 已改表 §1.2）；层判定以 `BossFloorData` 为准 = 4 |
| `targetFloor` | `-TargetFloor`（route step 0/1 `expect.floor`） | **已核**：`4` | 表行 `:60` + `AAA_BOSS_MANAGER`（pathId 5974075702160152746）`BossFloorData[3]` `Annotation=Cataclombs`、`AssociatedTilesets=32`（CATACOMBGEON） |
| `tileset` | route 校验器接受（`tests/ProbeBossRoutePlan.ps1:140-145` 白名单） | **已核（表行）**：`CATACOMBGEON` | 同上；生成器不写 tileset，本轮只用它做一致性核对，未经表批准不写入 route |
| `BossType`（观察器类名） | `-BossType` → `RealPlayBossPresentation<BossType>.cs` | `HighPriest`（取自原生类型 `HighPriestIntroDoer` / `HighPriestMergoBehavior`，**非** GUID 猜测） | 无需表；若表里给了不同命名以表为准 |

> 表到货前：**不建 fixture 目录、不写 fixture.json、不跑 `new_fixture.ps1`**。

---

## 5. 允许路径与 write_files

**允许写**（仅本 worktree 内绝对路径）：

- `tests/fixtures/boss-presentation-highpriest-room/**`（模板生成 + 本 lane 的 `static-gate.ps1`/`compile-gate.ps1`）
- `docs/current/issue89-highpriest-prereg.md`（本文件）
- `build/lane-89-a1/**`（离线门读数、patch 留档；不入 Git）

**只读**（不改）：`src/**`、`tests/RealPlayBossPresentationFixture.cs`、`tests/RealPlayProbe.cs`、`tests/run_real_play_probe.ps1`、`tests/ProbeBossRoutePlan.ps1`、`tests/fixtures/boss-presentation-template/**`、`tests/projectile-instances/**`、`docs/current/issue89-highpriest-{plan,evidence}-20261024.md`、`decompiled/**`。

**不改**：主树、他人 worktree/分支、Gitea、正式插件目录。

### write_files

| # | 文件 | 动作 | 内容 |
|---|---|---|---|
| 1 | `tests/fixtures/boss-presentation-highpriest-room/fixture.json`+`route.json`+`run.ps1`+`README.md`+`issue-registration.md` | 生成（`new_fixture.ps1`，**不手搓**） | 模板产物，含 `mode=native-elevator-direct-boss-room`、`driverFiles`、route v2 |
| 2 | `tests/fixtures/boss-presentation-highpriest-room/RealPlayBossPresentationHighPriest.cs` | 生成后**覆盖**为只读观察器 | 默认 `INCOMPLETE(read-only-sample-only)`，无 PASS 分支（§9） |
| 3 | `tests/fixtures/boss-presentation-highpriest-room/static-gate.ps1` | 新增 | 静态合规门（driverFiles/route/禁用 token/观察器只读），35 条 checks |
| 4 | `tests/fixtures/boss-presentation-highpriest-room/compile-gate.ps1` | 新增 | 真 `csc` 编译门（0 error）+ **观察器离线自证**（调用 `self-check.py`，任一失败即 FAIL） |
| 4b | `tests/fixtures/boss-presentation-highpriest-room/self-check.py` | 新增 | 观察器自证：合成帧序列→每字段真实值 + 6 条负控（§9.2） |
| 4c | `tests/fixtures/boss-presentation-highpriest-room/compile-gate-harness-api.cs.txt` | 新增 | 编译门用 harness API 桩（仅声明观察器用到的共享成员，永不进 mod） |
| 5 | `docs/current/issue89-highpriest-prereg.md` | 新增 | 本文件 |

---

## 6. 合规夹具（模板生成；依赖 #86 + 资产表）

### 6.1 生成命令（main 的模板，唯一允许的生成方式）

```powershell
& tests/fixtures/boss-presentation-template/new_fixture.ps1 `
    -BossSlug highpriest -Issue 89 -BossGuid 6c43fddfd401456c916089fdd1c99b1c -TargetFloor 4 `
    -ExpectedRoomName HighPriestRoom01 -BossType HighPriest -PinBossRoom
```

生成器硬约束（不可绕过）：`new_fixture.ps1:12-16`（目录名 = `boss-presentation-<slug>-room`、已存在即拒绝）、`:34-38`（`FloorCount = 2` 静态契约，runner `ValidateRange`）、`:19-27`（route/config 形状）。

### 6.2 a–g 七条合规映射

| 条 | 要求 | 本夹具如何满足 | 证据 |
|---|---|---|---|
| a | 命名目录 + **模板生成** | `tests/fixtures/boss-presentation-highpriest-room/` 由 `new_fixture.ps1` 生成（不手搓） | `new_fixture.ps1:12-16` |
| b | `mode=native-elevator-direct-boss-room` | 生成器写死 | `new_fixture.ps1:27`；wrapper 守卫 `run.ps1:15` |
| c | 真实路线：电梯→Boss 门，不跳层、不刷普通房、不推进存档 | route `steps=[elevator(floor),boss-door(floor,bossGuid)]`、`allowRoomClears=false`、`gatherRequired=true`、`saveAdvance=false`、`multiActor=false` | `new_fixture.ps1:21-25` |
| d | 共享 driver 保留原生枪/瞄准/移动/触发/伤害 | wrapper 只绑定参数，战斗/伤害/生命全由共享夹具持有：`run.ps1:24-43`；本观察器**不**生成/瞬移/清房/推进 | `run.ps1:24-43`；`tests/RealPlayBossPresentationFixture.cs`（transport/combat 主体） |
| e | 观察器默认 `INCOMPLETE` | 注册时即 `INCOMPLETE(read-only-sample-only)`，全程不改 status | `tests/RealPlayBossPresentationFixture.cs:32`（默认值）；本观察器（§9） |
| f | 双端 `roomEntry` 字段精确匹配 | wrapper 逐字段比对 `test_id/issue/floorAfter/roomName/bossGuid/normalRoomsCleared/forbidden/problem/fourLines.*` | `run.ps1:91-96` |
| g | 收据同目录 + direct-first + 布局 preflight | runner 收据 `<run>/<role>/projectile-instance.json`；窗口布局 `ProbeWindowLayout.ps1` 在 side-by-side 时前置 | `run_real_play_probe.ps1:895-898`（收据冻结身份）、`:1458`（`Wait-ProbeWindowLayout`）、`tests/ProbeWindowLayout.ps1:145-189` |

### 6.3 `pinBossRoom`/`seed`（#86 **已合入 main**）

- main `bd075dc` 的模板已带参数：`-Seed`（`ValidateRange(0,2147483647)`，默认 0）与 `-PinBossRoom`（switch）——`tests/fixtures/boss-presentation-template/new_fixture.ps1:9-12`；配置键 `seed`/`pinBossRoom` 写在 `:30`。
- 共享校验器新增 pin/seed 用例（19 条）：`positive-seed-baseline-match`、`negative-seed-baseline-diverged`（`INVALID(fixture:seed-baseline-diverged) seed=892748981 floor=2 expected=BashelliskRoom01 baseline=MeduziRoom01`）、`positive-pin-overrides-seed-baseline`（见附录 A 原文）。
- 本票生成口径：`-PinBossRoom` 打开（pin 压过 seed 基线）；`-Seed` 先取 0，除非表/上游给出本票确认过的 seed 基线。**注意**：pin 只决定「选中哪间 Boss 房」，不改血量/弹幕/伤害/表现。
- 2026-10-25 / #322 GO-SEED-1b 更新：`seed=10` 已能命中基线 `4:10:fresh -> HighPriestRoom01 / 6BFBF703`（A 窗口），故 `pinBossRoom` 由 `true` 改为 `false`：`pinUsed=false`、`seedBaseline=matches`，去掉人为放行；负控用错 seed（如 11）必须 `INVALID(fixture:seed-baseline-diverged)` fail-closed。
- 生成仍**硬阻塞**于 §4 的 `bossGuid` 与 `expectedRoomName` 两项 `UNVERIFIED`（`new_fixture.ps1:5,7` 两者均为 Mandatory）⇒ 需先把这两项回填进表。

---

## 7. 判据出处（原生行号）

### 7.1 独立头部与项链

| 事实 | 原生出处 |
|---|---|
| head 是序列化字段（独立于本体动画器） | `decompiled/HighPriestIntroDoer.cs:8` `public AIAnimator head;` |
| head 动画器在 clean 前被禁用、cleanup 时重开 | 同文件 `:53-54`、`:64` |
| `show_head` 事件帧：隐藏 head、播放 `gun_appear_intro` | 同文件 `:92-97` |
| `priest_recloak` 播放完成：重新启用 head | 同文件 `:101-107` |
| amulet 只以「直接子节点 `amulet` + `Boss_High_Priest_Collection`」身份存在 | `src/EtgMultiplayerBossChildren.cs:164-177`（产品已按此解析；原生无序列化字段） |

### 7.2 黑房三时刻

| 时刻 | 原生出处 | 收据字段（两端各一份，只读） |
|---|---|---|
| 战斗进入 | `decompiled/HighPriestMergoBehavior.cs:107` `ParentRoom.BecomeTerrifyingDarkRoom()` | `darkness.combatEnter.{frame, isDarkAndTerrifying, ambientIntensity, pointLightMultiplier, playerIsLight, playerLightRadius, playerLightIntensity}` |
| 转阶段退出 | `:128` `EndTerrifyingDarkRoom()`（Firing→Unfading） | `darkness.phaseExit.*`（同上字段） |
| 转阶段再进入 | 第二个 Mergo 攻击实例的 `:107` | `darkness.phaseEnter.*`（同上字段） |
| 清房复原 | `:198-204` `OnActorPreDeath`（黑中死亡）；产品侧 `src/EtgMultiplayerRoomDarkness.cs:7-25` | `darkness.clearRestore.{deathFrame, endFrame, ambientAfter, residualDark, residualAppliedLighting}` |

### 7.3 消失/返回 = 攻击子状态（且不重播入场卡）

| 事实 | 原生出处 |
|---|---|
| 状态机 | `decompiled/HighPriestMergoBehavior.cs:43`（`m_state`）、`:80`（OutAnim）、`:98-107`（OutAnim→Fading）、`:111-115`（Fading→Firing）、`:122-128`（Firing→Unfading）、`:144-149`（Unfading→InAnim）、`:154`（InAnim→Idle） |
| 消失 = 关渲染器 | `:104` `m_aiActor.ToggleRenderers(e: false)` |
| 返回 = 开渲染器 | `:149`、`:178` `ToggleRenderers(e: true)` |
| 判据：全程不得出现第二次入场卡/镜头/锁输入 | 采样 `GenericIntroDoer` 相位与 `GameManager.IsBossIntro`（只读），以「战斗相位且无第二次入场」为记录项 |

### 7.4 客机侧

| 事实 | 出处 |
|---|---|
| 0xAD 子件镜像按身份（head/amulet 两条稳定路径） | `src/EtgMultiplayerBossChildren.cs:210-220`、`:267-271` |
| 0xB8 客机应用与复原 | `src/EtgMultiplayerRoomLightingVisual.cs:42-78`、`:100-116` |
| 客机入场回放**只对 Gull** | `src/EtgMultiplayerBosses.cs:200`、`:223-229`、`:599`、`:802`（§3.3） |
| **客机入场回放入口 = A 类**（本票无专属实现，走通用路径；通用路径仅 Gull 有素材） | **§3.4 自证**：`grep -rnE 'HighPriest|high-priest|highpriest' src/` 只命中 `src/EtgMultiplayerBossChildren.cs:74/164/166/210/218/267/270/271`（0xAD 子件镜像，**非**入场回放）；`ls src | grep -iE 'intro|presentation'` 无 HighPriest 专属文件 ⇒ 入场段记 `UNCOVERED(product-gap:client-boss-intro-gull-only)`，**不可判 PASS** |

---

## 8. 阈值出处（只记录，不据此 PASS）

| 阈值 | 值 | 出处 |
|---|---|---|
| 夹具血量上限 | `fixtureHealthMaximum=100` | `tests/fixtures/boss-presentation-template/new_fixture.ps1:27`（#314 唯一口径） |
| 观察时长 | `observationSeconds`（生成时显式给值，写入 fixture） | `new_fixture.ps1:9`（默认 120）、`:27` |
| 路线预算 | `budgetSeconds=900` | `new_fixture.ps1:25`（校验器区间 60–3600：`ProbeBossRoutePlan.ps1:137`） |
| 集合要求 | `gatherRequired=true` | `new_fixture.ps1:25`（校验器 `:136`） |
| 存档推进 | `saveAdvance=false` | `new_fixture.ps1:25`（校验器 `:138`） |
| 多演员 | `multiActor=false` | `new_fixture.ps1:25`（校验器 `:146-151`） |
| 帧号/精灵 id 对比容差 | `0`（精确相等，只记不等行） | 产品 0xAD 帧按整数发送（`src/EtgMultiplayerBossChildren.cs` 线格式） |
| 照明数值对比容差 | `1e-5` 浮点（只记差值） | 产品 0xB8 直接发送 float（`src/EtgMultiplayerRoomLighting.cs:107-109`） |
| `Pixelator`/`Dungeon` 读取失败 | 记 `unobserved`，不判失败 | 只读采样，缺实例即登记 |

> **本 lane 不设产品通过阈值**：观察器无 PASS 分支（§9），任何「通过与失败」由票面判据 + 原生窗口 + sisyphus/Lead 裁定。

---

## 9. 观察器（只读、默认 `INCOMPLETE`、无 PASS 分支）

生成骨架来自 `tests/fixtures/boss-presentation-template/observer.cs.txt`（由 `new_fixture.ps1:30-32` 替换占位），本 lane 只填采样面：

| 面 | 采样内容（只读） | 原生依据 |
|---|---|---|
| A 端 head | `HighPriestIntroDoer.head` 的 `spriteAnimator` 当前 clip/frame、`enabled`、`sprite.spriteId`、renderer.enabled | `HighPriestIntroDoer.cs:8/92-107` |
| A 端 amulet | 按身份定位的直接子节点 `amulet`（集合名 `Boss_High_Priest_Collection`）的 clip/frame/spriteId/enabled | `src/EtgMultiplayerBossChildren.cs:164-177` |
| A 端 Mergo | `HighPriestMergoBehavior.m_state` 迁移序列 + `ToggleRenderers` 边沿 | `HighPriestMergoBehavior.cs:43/80-157` |
| A 端黑房 | `room.IsDarkAndTerrifying`、`RenderSettings.ambientIntensity`、`Pixelator.pointLightMultiplier`、`Dungeon.PlayerLight*` 四元组 + 边沿帧 | `HighPriestMergoBehavior.cs:107/128/186/202`；`src/EtgMultiplayerRoomLighting.cs:106-112` |
| A 端死亡 | `healthHaver.IsDead`（`decompiled/HealthHaver.cs:290`）边沿、`OnActorPreDeath` 观察行 | `:198-204` |
| B 端副本 | `BossFixtureFindReplicaBoss()` 的 head/amulet spriteId、renderer.enabled、黑房四元组 | 产品 0xAD/0xB8 承载 |
| B 端身份 | 副本 actor 的 `EnemyGuid` 与 A 端一致 | `tests/RealPlayBossPresentationFixture.cs:809` |

禁止项（静态门逐条查）：`AIActor.Spawn` / `WarpToPoint` / `Teleport` / `RunFloorProgression` / 任何 `status = "PASS"` 赋值 / 任何写产品状态（`SetHealthMaximum`、`SetSprite`、`EndTerrifyingDarkRoom` 调用等）。观察器只在**本端**读，不写、不改、不发包。

### 9.1 观察器实现位置与逐字段判据（Lead 硬规则 2026-10-25 第 4 条）

- 实现位置（生成后冻结）：`tests/fixtures/boss-presentation-highpriest-room/RealPlayBossPresentationHighPriest.cs`
  - 采样入口：`ObserveHighPriestPresentation`（协程，注册于生成器产出的 `RegisterBossFixtureObserver`）
  - 逐帧采样：`SampleHighPriestPresentation(RoomHandler, AIActor)` / `SampleHighPriestReplica`
  - 机器行：`HighPriestRow(kind, payload)` → `HPROW|<role>|<frame>|<kind>|<k=v;...>`（kind ∈ head/amulet/mergo/dark/death/replica）
  - 身份解析：`HighPriestFindAmulet`（与产品 `src/EtgMultiplayerBossChildren.cs:164-177` 同规则）、`HighPriestFindMergo`
- 离线解析/判据实现：`tests/fixtures/boss-presentation-highpriest-room/self-check.py`（`parse_rows`/`extract`）

| 字段 | 判据（由 HPROW 行导出） | 相位缺失时 |
|---|---|---|
| `N1.head.present` | 存在任一 `A` 端 `head` 行 | `unobserved(phase-absent)` |
| `N1.head.spriteIds` | `head.sid` 去重（忽略 -1） | 同上 |
| `N1.head.clips` | `head.clip` 去重（忽略 `-`） | 同上 |
| `N1.amulet.present` | 存在 `amulet.present=1` 行 | `unobserved(phase-absent)` |
| `N1.amulet.spriteIds` / `N1.amulet.clips` | `amulet.sid` / `amulet.clip` 去重 | 同上 |
| `N2.head.hiddenFrames` | `enabled=0` 的 head 行帧号列表 | 同上 |
| `N2.head.recloakRestored` | 出现 `enabled=0 → enabled=1` 相邻迁移（原生 `priest_recloak`，`decompiled/HighPriestIntroDoer.cs:101-107`） | 同上 |
| `N3.mergo.states` / `N3.mergo.transitions` | `mergo.state` 有序去重序列 / 迁移数 | `unobserved(phase-absent)` |
| `N3.dark.edges` / `onFrame` / `offFrame` / `reenterFrame` | `dark` 0/1 变化计数与帧号（原生 `HighPriestMergoBehavior.cs:107/128/186/202`） | 同上 |
| `N3.dark.ambientMin` | 黑房期间 `amb` 最小值 | 同上 |
| `N4.death.isDeadSeen` / `N4.death.frame` | `death.isDead=1`，帧取 `hzFrame`（共享夹具 `BossFixtureHealthZeroFrame`）否则行帧（`decompiled/HealthHaver.cs:290`） | `unobserved(phase-absent)` |
| `N5.ambient.restoredFrame` | 黑房结束后首个 `dark=0` 且 `|amb−baseline|≤0.02` 的帧 | 同上 |
| `N5.replica.seen` | 存在 `B` 端 `replica.seen=1` | 同上 |
| `N5.replica.darkOnFrame` / `darkOffFrame` | B 端 `dark` 0/1 边沿帧 | 同上 |

> 设计约束：解析器**只能**产出真实值或 `unobserved(phase-absent)`；**不存在** `unobserved(not-implemented)` 这条路径 ⇒ 桩观察器在全量合成流上必然整列呈 `phase-absent`，自证直接 FAIL。

### 9.2 观察器离线自证（Lead 硬规则第 1–3 条；随 PREREG 交原始输出）

- 命令：`python tests/fixtures/boss-presentation-highpriest-room/self-check.py --self-test --json`（纯标准库、不启动游戏）
- 内容：
  1. **全量合成流**：head（含 `enabled=0→1` 回收）、amulet（两帧两 clip）、Mergo 七态、黑房 on→off→re-on→off、死亡 `isDead→hzFrame`、B 端 replica（dark on/off）。断言 **19 个字段全部**非 `phase-absent` 且数值/序列符合预期（含 `N3.mergo.states` 精确序列、`N3.dark.reenterFrame=440`、`N4.death.frame=648`、`N5.ambient.restoredFrame=420`）。
  2. **逐相位缺失（6 例）**：分别删掉 head/amulet/mergo/dark/death/replica 的合成行 ⇒ **只有该相位的字段**变成 `unobserved(phase-absent)`，其余字段仍为真实值（证明「缺失 = 相位确实没发生」而不是「整段消失」）。
  3. **负控 6 条**（每条必须抛稳定错误码，不得静默 0、不得崩）：`row-kind`（未知 kind）、`row-missing-key`（缺必需键）、`row-type`（非数字/非有限值）、`row-order`（帧号回退）、`row-role`（非法 role）、`row-duplicate-key`（重复键）。
- 输出契约：`SELF-CHECK checked=<n> failed=[...] status=PASS|FAIL`（`--json` 时输出同构 JSON）；`checked` 为断言总数，`failed` 为失败项。
- 已实测原始输出（本 lane，2026-10-25）：
  ```
  positive: 0 SELF-CHECK checked=59 failed=[] status=PASS
  negative: 1 SELF-CHECK checked=0 failed=["row-missing-key", "line=10 kind=dark key=amb"] status=FAIL
  ```
  （negative = 人为把某条 `dark` 合成行删掉 `amb=` 键；恢复后重新 PASS。）
- 门内接线（第 3 条）：`compile-gate.ps1` 在 csc 之后执行 `self-check.py --self-test --json`，把 `selfCheck={status,checked,failed,exitCode,command}` 写进 `compile-gate.json`，且 `status=PASS` 要求 `compileOk && selfCheck.status=='PASS'`。
- 门自证（正/负控，2026-10-25，fake root `build/lane-89-a1/gate-selftest/`，**不含真实资产**）：
  - 正控：`static-gate` `status=PASS / checks=35 / failures=[]`；`compile-gate` `status=PASS / errorCS=0 / dllBytes=17920 / selfCheck.checked=59 / selfCheck.failed=[]`
  - 负控 1（静态门）：把 `AIActor.Spawn(null, Vector2.zero, null);` 写进观察器 ⇒ `status=FAIL / failures=["shared-validator-accepts","observer-no-transport-tokens"]`，detail `INVALID(fixture-noncompliant:direct-spawn) ... line=368 pattern=AIActor.Spawn`
  - 负控 2（自证接线）：删掉自证合成行的 `amb=` 键 ⇒ `compile-gate status=FAIL`、`selfCheck.status=FAIL`、`failed=["row-missing-key","line=10 kind=dark key=amb"]`（csc 仍 exit 0、errorCS 0 ⇒ 证明是自证而非编译在拦）
- 说明：上述正/负控跑在 `build/` 下的**合成夹具**（dummy GUID/房名，仅用于验证门本身），**不是**本票的真实夹具；真实夹具仍等 §6.3/§4 两项依赖，生成后用同一套门复跑并另贴原始输出。

---

## 10. 离线门（四门，全部在本 worktree 内跑，不开游戏）

| # | 门 | 命令（草稿） | 通过判据 |
|---|---|---|---|
| 1 | 真 `csc` 编译门 **+ 观察器离线自证** | `pwsh -NoProfile tests/fixtures/boss-presentation-highpriest-room/compile-gate.ps1`（csc 4.0.30319 + Managed 16 引用 + BepInEx/0Harmony 编观察器副本；随后跑 `python self-check.py --self-test --json`） | `error CS = 0`、`selfCheck.status=PASS`、产出 DLL、退出码 0 |
| 2 | 静态合规门 | `pwsh -NoProfile tests/fixtures/boss-presentation-highpriest-room/static-gate.ps1 -Out build/lane-89-a1/static-gate.json` | 全 checks PASS（含 driverFiles/route/禁用 token/观察器只读/无 PASS 分支） |
| 3 | 共享 route 校验器 | `pwsh -NoProfile tests/test_boss_route_plan.ps1` | `SUMMARY pass=19 fail=0`（含 #86 的 pin/seed 三条） |
| 4 | main runner `-CompileOnly` 真读数 | 由包装 `run.ps1` 的 compile-preflight 调用（`run.ps1:57-63`），或直接 `tests/run_real_play_probe.ps1 -CompileOnly -BossPresentationFixtureSource <observer> -BossPresentationFixtureId <id>` | 原始行：`COMPILE_ONLY_SOURCES=<n>`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、`cscExit=0`（`run_real_play_probe.ps1:435-440` 输出，`:487` 失败码） |

> 四门的**原始命令与原始输出**逐字贴进交付报告；不贴摘要代替。

---

## 11. UNCOVERED 清单（如实登记，不折进通过）

| # | 代号 | 内容 | 依据 | 归属（收单政策条件 2） |
|---|---|---|---|---|
| 1 | `UNCOVERED(product-gap:client-boss-intro-gull-only)` | 本票 head/amulet 的客机入场生命周期不重播：专属客机入场通道只有 Meduzi(=Gorgun) 与 GatlingGull 两条，本 Boss 均不占（**码名为历史命名，语义见 §3.3 脚注**；A 类自证见 §3.4） | §3.3/§3.4（`src/EtgMultiplayerBosses.cs:598/880-886` 与 `:200/223-229/599/802`） | 挂 **#317**（客机入场泛化，atlas 已开） |
| 2 | `UNCOVERED(client-cleared-room-reconcile-not-attributed)` | 清房黑房复原的产品触发归属未验证：真实房间的 `ON_ENEMIES_CLEARED→END_TERRIFYING_AND_DARK` 不在本夹具判据内（本轮只记录观察到的复原行） | `src/EtgMultiplayerRoomDarkness.cs:7-25`；本 lane 不改 | 挂 **#316**（帧级采样/量具） |
| 3 | `UNCOVERED(route:pin-depends-on-86)` | `pinBossRoom`/`seed` 依赖 #86 合入；未合入前不得生成夹具 | §6.3 | **已解除**（#86 pin/seed 已合入；本夹具 pinBossRoom=false，seed=10 命中基线） |
| 4 | `UNCOVERED(asset-table-pending:80)` | 资产值未到货（§4），夹具与六项身份均无法冻结 | §4 | **已解除**（两值已交付并经 UnityPy 实读；表回填在 #80 578d5b6） |
| 5 | `UNCOVERED(native-audio)` | 黑房/入场音乐与 Wwise 事件不在本夹具判据 | 沿用上一轮边界 | **超出本票范围**（需 Lead 追认） |
| 6 | `UNCOVERED(challenge-variant #119)` | 挑战大祭司变体（蜡烛/Goop 清理）不在 #89 范围 | 票面范围 | 挂 **#119** |
| 7 | `UNCOVERED(player-death)` | Mergo 弹幕可能打死玩家；玩家倒地只记录，不作失败判据 | #314 血量口径 | **超出本票范围**（需 Lead 追认） |
| 8 | `UNCOVERED(boss-death-gauge-history)` | 上一轮 `death-clear` 量具缺陷已按 §2 推翻，但正确量具需 harness 侧补（§13） | §1.2/§13 | 挂 **#316**（量具缺陷） |

---

## 12. 失败码表（本 lane 只产生`INVALID`/`INCOMPLETE`，不产生产品 `PASS`/`FAIL`）

| 码 | 含义 | 触发条件 |
|---|---|---|
| `INVALID(fixture-noncompliant:direct-spawn)` | 夹具/观察器含直接生成或瞬移 | `ProbeBossRoutePlan.ps1:174-177`（`AIActor.Spawn`/`WarpToPoint`/`Teleport`） |
| `INVALID(route-plan-invalid:*)` | route v2 形状/id/step/floor/expect/budget 不符 | `ProbeBossRoutePlan.ps1:110-159` |
| `INVALID(route-plan-missing)` | 多步/高楼层/带 tileset 但缺 route.json | `ProbeBossRoutePlan.ps1:193` |
| `INVALID(route-plan-invalid:routePlan)` | fixture.route 与 route.json 不一致 | `ProbeBossRoutePlan.ps1:195-199` |
| `INVALID(fixture-gauge:boss-room-clear)` | 用「注册数归零」类量具判 boss 清房 | §2 纠正；新增码（harness 侧） |
| `INVALID(asset:unverified)` | 资产值非表来源 | §4 |
| `INVALID(compile:observer)` | 观察器编译失败 | §10 #1 |
| `INCOMPLETE(read-only-sample-only)` | 观察器默认状态（**唯一**允许的状态） | §9 |
| `UNVERIFIED(asset:bossGuid\|room\|floor\|tileset)` | 资产字段缺失 | §4 |

---

## 13. boss 死亡/清房量具（可直接抄进 harness 缺陷清单；本 lane 不改共享代码）

> 本节自成一段，供 #316 / #86 harness 缺陷清单直接引用。上一轮 6 条 `FAIL_NATIVE` 的根因即第 0 条。

**0（禁止项）**：不得再用 `room.GetActiveEnemiesCount(ActiveEnemyType.All) == 0`、`GetActiveEnemiesCount()` 全量、或「actor 被销毁」当 boss 清房判据。依据：`decompiled/AIActor.cs:1455` `bool flag = !base.healthHaver || !base.healthHaver.IsBoss;` + `:1461-1464` 只有 `flag` 才 `ParentRoom.DeregisterEnemy(this)` ⇒ `OnDestroy` 对 boss **故意**跳过注销；且 `All` 含 `IgnoreForRoomClear` 项，与原生清房谓词不同源。

**建议替换（5 条，逐一给行号）**：

1. **死亡边沿**：`healthHaver.IsDead` 由 false→true。
   依据：`decompiled/HealthHaver.cs:290` `public bool IsDead => GetCurrentHealth() <= 0f && Armor <= 0f;`
2. **「没有活着的清房敌人」谓词**：`!room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear).Exists(a => !a.healthHaver.IsDead)`。
   依据：`decompiled/Dungeonator/RoomHandler.cs:946-948`（`WillSealOnEntry` 内同形写法 `GetActiveEnemies(RoomClear)?.Exists((AIActor a) => !a.healthHaver.IsDead)`）；谓词实现 `:4106-4120`（只数 `!IgnoreForRoomClear`）。
3. **清房权威边沿**：监听 `RoomHandler.OnEnemiesCleared`（`Action` 字段 `RoomHandler.cs:261`，全库唯一触发点 `:4223`，在 `DeregisterEnemy` 内、`ProcessRoomEvents(ON_ENEMIES_CLEARED)` 之后），或给 `DeregisterEnemy` 加 postfix 记录 `hasActiveAfter`。
   依据：`decompiled/Dungeonator/RoomHandler.cs:4195-4226`（`:4206` 门、`:4222` 房间事件、`:4223` OnEnemiesCleared、`:4224` roomCleared FSM）。
4. **boss 楼层通关（楼层级，与房间级分开记）**：`Dungeon.FloorCleared()` 调用点 postfix（仅当 `healthHaver.IsBoss && !IsSubboss && CurrentLevelOverrideState == NONE`）。
   依据：`decompiled/AIActor.cs:3185-3203`（boss 分支内查同房其它活 boss，再 `FloorCleared()`）。
5. **封印/解封交叉核对**：`RoomHandler.IsSealed`（`RoomHandler.cs:352` `public bool IsSealed => m_isSealed;`）清房后转 false；解封判定见 `:885`。
   ⇒ 与第 3 条同时成立才认「清房」；两者任一未变记 `INCOMPLETE(clear-edge-not-observed)`，不判产品失败。

**boss 死亡真路径**（供 harness 定位）：`decompiled/AIActor.cs:2949` `Die` → `:2951` `ForceDeath` → `:3185-3203` boss `FloorCleared()` → `:3218` **无条件** `parentRoom.DeregisterEnemy(this)`。即：boss 死亡**会**触发清房链，但链在 `ForceDeath`，不在 `OnDestroy`。

---

## 14. 依赖自检

| 检查项 | 结论 | 说明 |
|---|---|---|
| 新 opcode / wire 版本 | 无 | 本 lane 不改产品、不加消息号 |
| `src` 改动 | 0 | 只读核对；真缺口先报批 |
| 夹具生成方式 | 只允许 main 的 `new_fixture.ps1` | 不手搓、不复制其它 Boss 的收据/观察结论 |
| `pinBossRoom`/`seed` | 依赖 #86 合入 | 未合入不生成（§6.3） |
| 资产表 | 依赖 #80 `docs/current/boss-asset-table-20261025.md` | 缺则写 `UNVERIFIED`，不猜（§4） |
| 编译路径 | 共享 runner 既有 csc 路径 | `tests/run_real_play_probe.ps1:371-440`（`-CompileOnly`）+ 本 lane `compile-gate.ps1` |
| 原生执行 | **0 窗**（本轮零原生结论） | 原生由 prometheus 独占；本 lane 不启动 EtG |
| 文件编码 | 只用 `write`/模板 `Set-Content -Encoding utf8NoBOM` | 不用 `Set-Content` 改写既有文件（重编码风险） |

---

## 15. 清理记录

| 阶段 | 内容 | 状态 |
|---|---|---|
| 本轮已创建 | worktree `.claude/worktrees/89-a1`（分支 `wt/89-a1`，base `69bcc85`）；`docs/current/issue89-highpriest-prereg.md` | 保留（lane 资产） |
| 本轮将创建 | `build/lane-89-a1/**`（门读数、patch 留档） | 收单后删 |
| 本轮**不做** | 不删除旧文档 `issue89-highpriest-{plan,evidence}-20261024.md`、不删除旧夹具 `tests/fixtures/boss-presentation/highpriest/`（属历史证据，归 #89 收单方决定） | — |
| 不清理项 | 无临时原生产物（本轮不跑原生） | — |

---

## 16. 六项身份（交付时填；此处为占位说明）

| 项 | 值 |
|---|---|
| base（main） | `69bcc85abcaf588f54cb05083f6b56a875ce2f55` |
| HEAD（40 位） | 交付时填 |
| patchHash | `git diff --binary $(git merge-base main HEAD)..HEAD -- src tests | sha256sum`，交付时填 |
| bytes / 文件数 | 交付时填（同一条 diff 的字节数与文件数） |
| plan sha256 | 本文件行数 + 字节 + sha256，交付时填 |

---

## 附录 A：共享 route 校验器 19/19 原始输出（2026-10-25，rebase 到 `bd075dc` 后）

- 命令：`pwsh -NoProfile -File ./tests/test_boss_route_plan.ps1`（worktree `.claude/worktrees/89-a1`，base `bd075dc`，exit **0**）
- 说明：**数量由 16 变 19** —— #86 的 pin/seed 三条用例已随 main 合入（`positive-seed-baseline-match` / `negative-seed-baseline-diverged` / `positive-pin-overrides-seed-baseline`）。本文件早前报的 16/16 是 rebase 前基线，现按 19/19 重报。
- 原始输出（逐字）：

```
PASS positive-legacy-no-route -> no error
PASS positive-single-step-route -> no error
PASS negative-route-plan-missing -> INVALID(route-plan-missing)
PASS negative-route-plan-mismatch -> INVALID(route-plan-invalid:routePlan)
PASS negative-target-tileset -> INVALID(route-plan-invalid:targetTileset)
PASS negative-direct-spawn -> INVALID(fixture-noncompliant:direct-spawn) file=tests/driver-spawn.cs line=1 pattern=AIActor.Spawn
PASS negative-driver-file-missing -> INVALID(route-plan-invalid:driverFiles)
PASS negative-route-step-missing -> INVALID(route-step:0:missing-A)
PASS negative-floor-mismatch -> INVALID(route-step:0:floor-mismatch)
PASS negative-room-mismatch -> INVALID(route-step:0:room-mismatch)
PASS negative-tileset-mismatch -> INVALID(route-step:0:tileset-mismatch)
PASS negative-precondition-unmet -> INVALID(route-step:0:precondition-unmet:door-closed)
PASS negative-player-died -> INVALID(route-step:1:player-died)
PASS negative-gather-missing -> INVALID(route-gather-missing:A)
PASS negative-bossdoor-missing -> INVALID(route-bossdoor-missing)
PASS negative-save-drift -> INVALID(save-drift:SlotA.save)
PASS positive-seed-baseline-match -> no error
PASS negative-seed-baseline-diverged -> INVALID(fixture:seed-baseline-diverged) seed=892748981 floor=2 expected=BashelliskRoom01 baseline=MeduziRoom01
PASS positive-pin-overrides-seed-baseline -> no error
SUMMARY pass=19 fail=0 temp=C:\Users\17559\AppData\Local\Temp\boss-route-9beb731f9ba54a009ba2f9c1dac4ab18
```

## 附录 B：资产表状态（**已合入 main `bd075dc`**）

- 表：`docs/current/boss-asset-table-20261025.md`（#80 交付，125 行 / 27,252 B / `b6610624…`；已随 main `bd075dc` 合入）。
- 本票行（`:60`，逐字）：
  `| #89 | High Priest / \`HighPriest\` | 4 | \`CATACOMBGEON\` | UNVERIFIED（缺 guid；该票按运行时扫描身份，不硬编码） | UNVERIFIED（缺房名） | ... | unverified | 只有 Boss 表选择行（\`BossTable_04_HighPriest\` 之类，md:242），无 guid、无房名 | **给 lane 的硬约束**：不得猜 guid；需窗口用 \`GenericIntroDoer+HighPriestIntroDoer+healthHaver.IsBoss\` 反查后再回填本表 |`
- 同表 `:105`：「只有 Boss 表选择行、无 guid → #89 High Priest → 原生窗口按 `GenericIntroDoer+HighPriestIntroDoer+healthHaver.IsBoss` 反查 actor guid 后回填（issue89:115 已定此口径）」。
- 现状：**floor=4 与 tileset=CATACOMBGEON 已核**；**bossGuid 与 expectedRoomName 仍 UNVERIFIED**。
- 现状（2026-10-25 晚）：两条值已由 #80 离线反查并经 sisyphus 转达（见 §4 出处）；表回填位于 #80 的 `578d5b6`，**尚未合入 main**（本轮 base `b0992c5` 的表行仍为 UNVERIFIED）。本 lane 按 sisyphus 明示口径先用该两值生成夹具，并在 §17 记录表合入前的这一临时不一致。

---

## 17. 本轮交付结果（夹具 + 四门；2026-10-25，零原生）

### 17.1 夹具（模板生成，**一次**）

- 目录：`tests/fixtures/boss-presentation-highpriest-room/`
- 生成命令（原文，exit 0）：
  ```powershell
  pwsh -NoProfile -File ./tests/fixtures/boss-presentation-template/new_fixture.ps1 -BossSlug highpriest -Issue 89 -BossGuid 6c43fddfd401456c916089fdd1c99b1c -TargetFloor 4 -ExpectedRoomName HighPriestRoom01 -BossType HighPriest -PinBossRoom
  ```
- `fixture.json` 关键字段（实读）：`bossGuid=6c43fddfd401456c916089fdd1c99b1c`、`targetFloor=4`、`expectedRoom.name=HighPriestRoom01`、`mode=native-elevator-direct-boss-room`、`pinBossRoom=true`、`seed=0`、`fixtureHealthMaximum=100`、`driverFiles=[tests/fixtures/boss-presentation-highpriest-room/RealPlayBossPresentationHighPriest.cs]`
- 观察器：生成骨架 + 采样面合并（`using System.Collections.Generic;` 由合并步骤补入）；状态常量 `INCOMPLETE(read-only-sample-only)`，无 PASS 分支。

### 17.2 四门（原始读数）

| 门 | 命令 | 原始结果 |
|---|---|---|
| 静态合规门 | `pwsh -NoProfile -File ./tests/fixtures/boss-presentation-highpriest-room/static-gate.ps1 -Root . -Out ./build/lane-89-a1/offline-gates/real-static` | exit **0**；`status=PASS / checks=35 / failures=[]`；`routePlanSha256=c9557d47c30ef7f3acfba473954342afbdca09dbf81935a7787a4791f9654e5a` |
| 编译门 + 自证 | `pwsh -NoProfile -File ./tests/fixtures/boss-presentation-highpriest-room/compile-gate.ps1 -Root . -Out ./build/lane-89-a1/offline-gates/real-compile` | exit **0**；`status=PASS / errorCS=0 / dllBytes=17920`；`selfCheck.checked=59 / selfCheck.failed=[]` |
| 共享 route 校验器 | `pwsh -NoProfile -File ./tests/test_boss_route_plan.ps1` | exit **0**；`SUMMARY pass=19 fail=0` |
| main runner `-CompileOnly`（带 `-RoutePlan`） | `pwsh -NoProfile -File ./tests/run_real_play_probe.ps1 -CompileOnly -ProductPath <BepInEx/plugins/EtgMultiplayerMod.dll> -OutputDirectory ./build/lane-89-a1/offline-gates/compile-only -BossPresentationFixtureSource <fixture>/RealPlayBossPresentationHighPriest.cs -BossPresentationFixtureId boss-presentation-highpriest-room -RoutePlan <fixture>/route.json` | exit **0**；`COMPILE_ONLY_SOURCES=133`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、`COMPILE_ONLY_FIXTURE_SOURCE=<fixture>/RealPlayBossPresentationHighPriest.cs`；无 `COMPILE_ONLY_FAIL`（失败即抛，见 `tests/run_real_play_probe.ps1:487`）⇒ csc 退出码 0 |

### 17.3 观察器自证（真实夹具内，随编译门）

```
python tests/fixtures/boss-presentation-highpriest-room/self-check.py --self-test --json
=> {"schema":1,"mode":"self-test","checked":59,"failed":[],"status":"PASS"}
```

### 17.4 边界

- 零原生结论：未启动 EtG、未开窗、未跑原生；本夹具**未被 prometheus 使用过**。
- 资产表临时不一致：表回填在 #80 的 `578d5b6`（未合入）；合入后本 lane 的 §4 出处自动变为表源，无需再改夹具值。
- 未做：PR/合入、Issue 评论、任何产品判定。

---

## 18. 收单形态自评（Lead 收单政策，2026-10-25）

### 18.1 三条充分条件逐条对照

| 条件 | 本 lane 现状 | 结论 |
|---|---|---|
| 1) P0/主判据全部**真实原生读数**且 PASS | 本轮**零原生**（无窗口）。夹具与观察器已就绪、四门 PASS，但 N1–N5 与票面三条**一条原生读数都没有** | **不满足**（属「未取数」，不是「取数 PASS」） |
| 2) 每条 `UNCOVERED(...)` 有归属 | 见 §11 新增「归属」列：#317、#316、#119、两处「超出本票范围」、两条已解除（#86 pin、资产表） | 结构上**已满足**；两处「超出本票范围」仍需 Lead 追认 |
| 3) 每条 `INCOMPLETE(...)` 归类（载体退役/相位未发生/量具缺陷），不得「没实现当没发生」 | 本轮**没有产生任何按三类归因的 INCOMPLETE**；观察器状态常量 `INCOMPLETE(read-only-sample-only)` 是**设计态**，不是收单依据。空字段由 §9.1 区分 `unobserved(phase-absent)`，而 `unobserved(not-implemented)` 在本实现里**不可表达** ⇒ 若窗口仍整列空，只能是量具缺陷，按 §13 报 #316 | **不适用/未产生**（设计上已堵住「没实现当没发生」） |

### 18.2 收单形态

- 本 lane 这次交付**不是收单**：它是「合规夹具 + 只读观察器 + 离线门」的 lane 交付物，票 #89 仍 **open**。
- 三选一：**不能**判 `通过关闭`（条件 1 不满足）、**不能**判 `退回修正`（无任何原生失败读数，无产品问题证据）；也不属`卡住了`（阻塞已解除：pin 已合入、两值已交付、夹具已生成）⇒ 建议记 `WAITING_NATIVE` 并由 sisyphus 排窗；这不是长期悬置，而是缺一窗外不可补的读数。
- **依赖客机入场的 P0 项**：票面 N1（head/amulet 入场生命周期）含客机入场，属 A 类（§3.4）⇒ **#317 未落地前，即便开窗也不可能满足条件 1**。开窗前二选一：①先落 #317；②开窗时把该子项从 P0 降为 `UNCOVERED(product-gap:client-boss-intro-gull-only)`（挂 #317），只以 A 端 + B 端 0xAD 子件镜像作**部分证据**，不得算 PASS。

### 18.3 自我禁止项

- 不把 `UNCOVERED` 当 PASS（§11 八条未折进任何通过口径）。
- 不把 `INCOMPLETE` 当通过（状态常量仅设计态记录）。
- 不用「次数够多」替代判据（本轮零窗口）。
- 不用主机侧读数冒充客机侧（`HPROW|A|…` / `HPROW|B|…` 分列，§9.1 逐字段区分）。
