# #79 扳机双子 Trigger Twins 表现夹具（lane 79-a1 交付说明）

票：[#79](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/79)「[Boss表现待核] 扳机双子 Trigger Twins：双体、两种单存活者与狂暴」
票面来源：[Boss 表现探索](../current/boss-presentation-discovery-20261016.md) 的 `trigger-twins` 条目（该文件 208-273 行）与 `enemy-presentation-discovery-20261016-coverage.md:237-238`。
lane：79-a1 | worktree `<game>/etgm-79-a1` | 分支 `wt/79-a1` | base = 当时的 main（见提交信息）| src epoch=1

## 1. 定位判定（先判「实现缺口 vs 仅原生证据缺口」）

**无 src 实现缺口；有「单存活→狂暴」观测入口缺口 ⇒ tests-only，不写 src。**

| 验收项 | 产品通道 | 源码位置 | 现状 |
|---|---|---|---|
| 双体独立身份 / 两条血条 | 0x70 BossFrame 按 actor id 分帧；原生 CombinedBar 分母 | `src/EtgMultiplayerBosses.cs:529` | 已实现，离线覆盖 `tests/BossBarTests.cs:202,209-210` |
| 单体死亡不提前清另一体血条 | 死体注销后段数仍 2 | `tests/BossBarTests.cs:207-216`（含 :195 两种顺序） | 已实现，离线覆盖 |
| 狂暴回血不改刻度 | 权威端 health 直传 | `src/EtgMultiplayerBosses.cs:529`；`tests/BossBarTests.cs:214-216` | 已实现，离线覆盖 |
| 狂暴染色 | 0x8B EnemyStatus bit4 + 合成 key `etgm-other-tint` | `src/EtgMultiplayerEnemyStatus.cs:36-44,141-157` | 已实现，**无原生样本** |
| 狂暴动画 / 藏枪窗口 | 0x10 快照 clip + `BroController.enrageAnim` 窗口 | `src/EtgMultiplayerEnemyVisuals.cs:1009-1024,1066-1074`；原生 `decompiled/BroController.cs:133-134,163` | 已实现，**无原生样本** |
| 死体退休 | 通用 0x11 敌人移除（双子不在 0x1A/0xA4 白名单） | `src/EtgMultiplayerMod.cs:57,79,83` | 已实现，**无原生样本** |
| 狂暴 VFX / 头顶 rage face / 音频 | **无线上通道** | 原生 `decompiled/BroController.cs:145-158` | UNCOVERED（不冒充通过） |

现有入口进不了单存活态：`tests/run_four_player.ps1 -Scenario twins|twins-arena` 的 twins 用例只在全部探针之后**一次性杀两具**（`tests/FourPlayerBossCasesScenario.cs:1118-1129`），没有单杀与狂暴观测窗；`run_real_play_probe.ps1` 的 `-ProjectileInstance` 表里也没有双子实例。所以本票缺的是**夹具/观测能力**，用 tests 代码补齐。

## 2. 交付物（本 lane 自有文件）

| 文件 | 作用 |
|---|---|
| `tests/RealPlayBossPresentationTwinsCase.cs` | 用例主体：一窗内跑完全部 selector，每 sub-run 两端各写一份收据 + 逐帧 TSV |
| `tests/RealPlayBossPresentationTwinsChecks.cs` | 纯判据（TwinsRules）+ 确定性 JSON 写出；不引用 Unity，原生侧与分析器共用同一套定义 |
| `tests/fixtures/boss-presentation/twins/catalog.json` | 三 selector、argv 面、一窗计划、UNCOVERED 清单 |
| `tests/fixtures/boss-presentation/twins/receipt-schema.json` | 收据字段契约（分析器按它校验） |
| `tests/fixtures/boss-presentation/twins/twins-*.json` | 每 selector 一份冻结记录（kill 顺序、观测窗、判据、原生来源行） |
| `tests/fixtures/boss-presentation/twins/golden/` | 分析器正负控（pass / fail-tint / fail-retirement / invalid-missing） |
| `tests/analyze_twins_receipts.py` | 从**原始数值**复算每条判据（含跨端染色/clip 对照），`--selftest` 跑 golden 负控 |
| `tests/projectile-instances/boss-presentation-twins.json` | 入口记录（schema 1，`native_entry.admitted=true`） |
| `tests/test_boss_presentation_twins_native.ps1` | 原生 wrapper（一窗多 case、身份绑定、调用 runner、调用分析器） |
| 本文件 | 交付说明与验收映射 |

共享登记（append-only，最小行）：`tests/RealPlayProbe.cs` 2 处（每帧 Step 派发 + check 组）、`tests/RealPlayProjectileInstanceArena.cs` 2 行（const + Admission）、`tests/run_real_play_probe.ps1` 5 处（两条允许表各加 id、复制清单、编译清单 2 行、argv 转发块）。

## 3. 一窗多 case 计划（nativeWindowPlan）

- **1 个窗口**覆盖 7 个 sub-run：`twins-pair` ×1 + `twins-smiley-enraged` ×3 + `twins-shades-enraged` ×3。
- 两端（`-RoleCount 2`）、`-CameraView room`、`-GraphicsBackend native`、`-ClockSource product`、`-ScreenshotCapture unity`、`-ProjectileInstanceArena`、`-TimeoutSeconds 900`，预计墙钟 **7–9 min**。
- 每 sub-run：A 解析两具 prefab（`BroController` + `BulletBrosIntroDoer` 区分兄弟，不猜 GUID）→ 写 plan → 两端屏障 → A 归一化枪手基线 → 两端各 2 具到场 → A 把幸存者压到 30% 再杀指定兄弟 → 8 s 观测 → A 清场 → 两端写收据。
- 整窗 INVALID 按分类记账（`INVALID(entry)`/`INVALID(prefab-unresolved)`/`INVALID(timeout:*)`），不静默重跑、不刷样本。

## 4. 验收映射（票面 → 判据）

| 票面要求 | 判据（收据字段） |
|---|---|
| 双体 | `pair.bodies`（两端各 2 具、guid 两两不同且两端一致）、`pair.bars`（控制档 bossBars=2 / bossSegments=2） |
| 两种单存活者分别选择和出结果 | `twins-smiley-enraged` 与 `twins-shades-enraged` 各 3 次重复全部 PASS（单次不足即 FAIL，不取最好一次） |
| 狂暴 | 权威端 `enrage.clip`/`enrage.heal`/`enrage.gunHand`/`enrage.moveSpeed`/`enrage.behavior`；客机 `clientEnrage.tint`/`clientEnrage.clip` |
| 单体死亡不提前清另一体血条/演出 | `singleSurvivor.barSegments=2`、`noIntroReplay` |
| 死体退休 | `retirement.deadBrother`（只退该 guid、≤180 帧、幸存者副本保留） |

## 5. UNCOVERED（如实记录，不冒充通过）

- `enrage-vfx` / `overhead-rage-face`：`channel-absent` —— 0xAD 白名单不含 Bro 的狂暴 VFX（`src/EtgMultiplayerBossChildren.cs`），客机无通道。
- `enrage-audio`：`channel-absent` —— 0xBF 只捕获四处动画 callsite（`src/EtgMultiplayerAuthoredAudioCapture.cs`）。
- `color-lerp-shape`：0x8B bit4 只送终值色，渐变形态不判。
- `post-enrage-speed-on-client`：客机只有位置流这一间接量。

## 6. 离线门与状态

- 编译门：`csc -langversion:5` 单文件（两个测试文件，refs=游戏 Managed 16 个 + Assembly-CSharp/firstpass/PlayMaker）→ `TwinsFixture.dll`，exit 0。
- 脚本门：PS7 `[Parser]::ParseFile` 对 `run_real_play_probe.ps1` 与本 wrapper 均 **0 错误**。
- 分析器门：`python tests/analyze_twins_receipts.py --selftest` → 4 个 golden 负控全对（pass/fail-tint/fail-retirement/invalid-missing）。
- **原生状态：未运行**（原生只有 prometheus 执行；本 lane 不跑游戏）。收据齐备前不提「通过」。

## 7. 不做

不改 src（含不修跨 Boss/跨票表现缺口；发现即记 `UNCOVERED(product-gap:<slug>)` + file:line）；不写票面/标签；不合并、不 push；不跑原生；不清理 local/build；不碰其他 lane 的 worktree 与文件。
