# #86 计划（lane 86-a1）：Cannonbalrog 三类烟雾、黑房与眼睛

票：#86 [Boss表现] 加农巴尔罗格 Cannonbalrog：三类烟雾、黑房与眼睛
lane：86-a1 | worktree `<game>/etgm-86-a1` | 分支 `wt/86-a1` | 建 worktree 时 base `8d77a9a`（交付时 rebase 到当时 main） | src epoch=1
阶段：定位完成 → 计划定稿（七字段，sisyphus PLAN-OK）→ 实现。定位阶段只读，计划文本先落 `build/lane-86-a1/PLAN-86.md`（sha256 27404E25…/12,939 B/98 行，sisyphus 已复核）。

## 0. 定位第一判：本票缺的是「独立测试入口」，不是产品实现

| 票面验收项 | 产品通道（main 已存在） | 源码位置 | 判定 |
|---|---|---|---|
| 三类烟雾 intro/main/trail | 0xBD 三系统快照/回放；主系统入场 0→base 发射坡道；trail 入场期禁用、EndIntro 启用；room 系统只在 Mergo 期可见 | `src/EtgMultiplayerCannonbalrogSmokeWire.cs:11`；`...SmokeCapture.cs:83-136`；`...SmokeSampler.cs:45-89`；`...SmokeVisual.cs:83-128`；原生 `decompiled/GiantPowderSkullIntroDoer.cs:77-100,:62-75`；`decompiled/PowderSkullParticleController.cs:35-54` | 实现齐全，无 src 缺口 |
| 黑房 Mergo 进入/离开显隐 | 0x70 BossFrame bit2=根精灵 renderer.enabled；Mergo 期 `ToggleRenderers(false)`→副本隐藏 | 原生 `decompiled/GiantPowderSkullMergoBehavior.cs:124-127,:140-143,:184`；`decompiled/AIActor.cs:2077`；采集 `src/EtgMultiplayerBosses.cs:200`；客机 `:463-464` | 实现齐全，无 src 缺口 |
| 黑房开始与恢复 | 0xB8 房间灯光帧：host 在原生 `HandleBecomeTerrifyingDarkRoom` 每一步（含终步）采样，携带 Dark/Active 与 8 个灯光值；客机直接写 `room.IsDarkAndTerrifying` 与灯光值 | 原生 `decompiled/Dungeonator/RoomHandler.cs:704-730`；采集 `src/EtgMultiplayerRoomLighting.cs:58-129`；`src/EtgMultiplayerLightingEnumerator.cs:24-50`；客机 `src/EtgMultiplayerRoomLightingVisual.cs:67-80` | 实现齐全，无 src 缺口 |
| 清房后不得遗留黑房 | 客机在权威清房状态上补 `END_TERRIFYING_AND_DARK`（原生 `DeregisterEnemy` 链在副本不跑） | `src/EtgMultiplayerRoomDarkness.cs:7-25`；`src/EtgMultiplayerRooms.cs:786` | 实现齐全，无 src 缺口 |
| 独立眼睛可见性 | 0xAD 只镜像两枚 authored 眼（`left eye`/`right eye`，`$etgm-cannonbalrog/left-eye|right-eye`），含 visible 位；眼部闪/停 VFX 走 4/5 类 | `src/EtgMultiplayerBossChildren.cs:168-190,:245-251,:429-430`；`src/EtgMultiplayerCannonbalrogEyes.cs:9-46`；`src/EtgMultiplayerBeholsterChargeWire.cs:9` | 实现齐全，无 src 缺口 |

**缺口 = 票面独立测试 ID `boss-presentation/cannonbalrog-normal` 仍为 `planned_not_implemented`**：
main 无驱动、无 instance 记录、无 wrapper、无 analyzer、无夹具数据（`docs/current/boss-presentation-discovery-20261016.md:671`；#77/#78/#79/#82 均已建入口，本票未建）⇒ 默认 **tests-only** 交付；src 本轮冻结，零改动。

已建立的跨票产品缺口（只登记，不修）：`UNCOVERED(product-gap:client-boss-intro-gull-only)` — 客机入场叠加精灵/入场相位只对 Gatling Gull 放开（`src/EtgMultiplayerBosses.cs:199-233,:588,:791`）；本票客机只判 0x70 bit2 的根精灵显隐（不受此缺口影响），叠加相位判据不写。

## 1. 允许路径

```
tests/RealPlayBossPresentationCannonbalrog*.cs
tests/fixtures/boss-presentation/cannonbalrog/**
tests/analyze_cannonbalrog*.py
tests/projectile-instances/boss-presentation-cannonbalrog.json
docs/current/issue86-*
```
**已获批新增 1 条**：`tests/test_boss_presentation_cannonbalrog_native.ps1`（本票自有 wrapper，非共享；sisyphus PLAN-OK 批准）。

共享三文件（append-only，未开 W-SHARED-86 窗口前不写；已存 `build/lane-86-a1/w-shared-9.patch`，工作树已还原）：
- `tests/RealPlayProbe.cs` 2 处：每帧 Step 派发 + check 组派发
- `tests/RealPlayProjectileInstanceArena.cs` 2 行：instance const + `new Admission(id, Default)`
- `tests/run_real_play_probe.ps1` 6 处：observation allowlist、arena allowlist、源清单、csc 清单、**参数转发 `-cin` 数组（#84 教训）**、argv 转发块（`-etgm-boss-presentation-cases/-repeats/-boss cannonbalrog`）

## 2. write_files

| 文件 | 作用 |
|---|---|
| `tests/RealPlayBossPresentationCannonbalrog.cs` | 驱动：真实 Cannonbalrog prefab（GUID 5e0af7f7…）→ TriggerSequence 入场 → 战斗烟雾/眼睛 → Mergo 黑房（真实 BehaviorSpeculator 驱动，只调 cooldown）→ 真实 ApplyDamage 死亡/清房；两端观测 + 收据/TSV |
| `tests/projectile-instances/boss-presentation-cannonbalrog.json` | 实例记录（身份/绑定/验收/产品缺口/收据布局） |
| `tests/test_boss_presentation_cannonbalrog_native.ps1` | wrapper：-ValidateOnly / -CompileOnly / -Cases / -Repeats / -BudgetSeconds；身份 SHA、barrier 静态守卫、调 runner、调 analyzer |
| `tests/analyze_cannonbalrog_receipts.py` | 从 A/B 收据独立复算 4 case + `--self-test` 正负控（golden/） |
| `tests/fixtures/boss-presentation/cannonbalrog/{README.md,cases.json,receipt.schema.json,golden/**}` | 夹具数据/收据契约/分析器正负控 |
| `docs/current/issue86-cannonbalrog-plan-20261024.md` | 本文件 |
| `docs/current/issue86-cannonbalrog-delivery-20261024.md` | 交付说明（离线门实测、COMMIT-READY 身份） |
| `build/lane-86-a1/w-shared-9.patch` | 共享登记补丁（不进提交） |

## 3. watch_files（只读，不写）

- 产品：`src/EtgMultiplayerCannonbalrog*.cs`（11 件）、`src/EtgMultiplayerBossChildren*.cs`、`src/EtgMultiplayerRoomLighting*.cs`、`src/EtgMultiplayerRoomDarkness.cs`、`src/EtgMultiplayerRooms.cs`、`src/EtgMultiplayerBosses.cs`、`src/EtgMultiplayerBeholsterChargeWire.cs` — src epoch=1，冻结
- 共享测试：`tests/RealPlayProbe.cs`、`tests/RealPlayProjectileInstanceArena.cs`、`tests/run_real_play_probe.ps1`、`tests/RealPlayProjectileInstance.cs`（等 W-SHARED-86）
- 参照（不写）：`tests/RealPlayBossPresentation{OldKing,BulletKing,TwinsCase,BeholsterInstance}.cs`、`tests/fixtures/boss-presentation/{old-king,bullet-king,twins,beholster}/**`
- 原生来源：`decompiled/GiantPowderSkull*.cs`、`decompiled/PowderSkullParticleController.cs`、`decompiled/Dungeonator/RoomHandler.cs`、`decompiled/AIActor.cs`、`decompiled/BasicAttackBehavior.cs`、`decompiled/BehaviorSpeculator.cs`、`decompiled/GenericIntroDoer.cs`、`decompiled/HealthHaver.cs`

## 4. 验收映射（票面 → case → 收据字段 → 原生来源）

| 票面条款 | case | 判据（收据字段，A=authority/B=client） | 原生来源 |
|---|---|---|---|
| intro 烟雾 0→base 坡道 + 显隐 | `intro` | A: `triggerFrame/completed/rateSamples/rateFirst/rateLast/rateMax/rateDrops`、`bodyHiddenMainVisibleFrames`、`trailOffFrames`；B: `clientMainPeak/VisibleFrames`、`clientTrailPeak` | IntroDoer.cs:77-100,:62-75；GenericIntroDoer.cs:532 |
| main 烟雾稳态 / trail 烟雾 | `combat` | A: `hostMainPeak/VisibleFrames/RateMax`、`hostTrailPeak/VisibleFrames/EmissionOnFrames`；B: `clientMain* / clientTrail*` | PowderSkullParticleController.cs:35-54 |
| 黑房开始/恢复 + Mergo 显隐 | `mergo` | A: `hostDarkSeen/Ended`、`mergoStatesMask(1/2/3)`、`bodyOffDarkFrames`、`shadowOffDarkFrames`、`eyesOffDarkFrames`、`main/trailEmissionOffDarkFrames`、`main/trailRateMaxDark`、`roomVisibleDarkFrames`、`roomPeakDark`、`restored*`；B: `clientDarkSeen/Ended`、`clientBodyOffDarkFrames`、`clientEyesOffDarkFrames`、`clientRoom*`、`clientRestored*` | MergoBehavior.cs:92-101,:124-127,:130-165,:246-293；Bosses.cs:200,:463-464；RoomLighting*.cs |
| 独立眼睛可见性 | `combat`/`mergo` | A: `hostEyeBothFrames`、`hostEyeLeftId/RightId`；B: `clientEyeBothFrames`、`clientEyeLeftId/RightId`；analyzer 复算两端 spriteId 相等 | BossChildren.cs:168-190,:429-430 |
| 清房后不得遗留黑房 | `clear` | A: `killed/hostActorDead`、`hostDarkFalse`、`hostDarkFramesInClear==0`、`hostNoEnemies`、`hostEntityRetired`；B: `clientDarkFalse`、`clientDarkFramesInClear==0`、`clientNoEnemies/clientNetEnemies==0`、`clientSmokeGone`、`clientEyesGone` | RoomDarkness.cs:7-25；Rooms.cs:786；HealthHaver.cs:550 |

未覆盖如实登记：客机入场叠加精灵/相位（gull-only 缺口）、票面 U/U 灯光/震屏/后处理、丢包注入下的黑房兜底、未触发的眼攻击 VFX、Steam/四端（#15）。

## 5. 原生免除与否及理由

**不免除**。三条验收都是「主机/客机呈现对照」，编译/离线替身/金样复算不能替代实机读数；本 lane 只做离线门，原生由 **prometheus 独占执行**，本 lane 不启动游戏、不部署插件。

## 6. 依赖自检

1. 驱动单文件 `csc -langversion:5`（refs=游戏 Managed 16 件 + BepInEx/0Harmony + 产品 DLL）→ exit 0（不启动游戏）。
2. wrapper PS7 `[Parser]::ParseFile` → 0 错误；barrier 静态守卫（6 处 StageBarrier 均在 A-only 块外）。
3. `python tests/analyze_cannonbalrog_receipts.py --self-test` → 4 个 golden（pass/fail-blackroom/fail-smoke/invalid-missing）全对。
4. instance 记录 schema=1、issue_id=86、test_id `boss-presentation/cannonbalrog-normal`、`native_entry.admitted=true`，与 wrapper/驱动/analyzer SHA 绑定一致。
5. 共享登记 patch `git apply --check` 于当时 main 通过；未开窗时工作树三文件干净。
6. `git diff --stat -- src` 为空；`git diff --cached --name-only` 只含本票文件；`git status --porcelain` 收尾为空。
7. 夹具血量：只走 `RequestFixtureHealth`（上限 100、掉血不补），teardown 由共享 `InstanceRestoreFixtureHealth` 恢复。
8. 依赖顺序：驱动编译门 → wrapper 静态/自测门 → analyzer → 夹具数据 → instance 记录 → docs；共享登记等 W-SHARED-86。

## 7. nativeWindowPlan（一窗 ≤30min）

- **1 个窗口 = 1 次 wrapper 调用** 覆盖 4 case：`intro,combat,mergo,clear`（默认 `all`），`-Repeats 2`。
- argv：`-ProjectileInstance boss-presentation-cannonbalrog -ProjectileInstanceArena true -ProjectileSeconds 90 -ProjectileObservation Performance -ProjectileFrameRate 60 -CameraView room -RoleCount 2 -DifferentCharacters -ClockSource product -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 600 -LaunchGame`。
- 单 launch 墙钟预估 90–120s；Repeats=2 ≈ 4–6min；预算 900s，到点记 `PARTIAL(budget-truncated)`，不静默重跑。
- 窗口输出：`native-r<k>/{A,B}/cannonbalrog-evidence.json` + `receipts/receipt-<case>.json` + `cannonbalrog-*.tsv` + `cannonbalrog-*.png`；analyzer 逐 case 复核并写 `analysis/summary.json`。

## 8. 不做

不改 src（发现产品缺口只登记 slug+file:line）；不写票面/标签；不合并、不 push、不联系 Lead；不跑原生/不部署；不动其他 lane 文件与共享三文件（未开窗时）；GPL 只参考本机反编译行为与本仓库既有 API 面。
