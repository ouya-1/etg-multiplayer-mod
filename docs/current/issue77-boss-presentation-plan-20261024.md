# #77 子弹王表现（王座/侍从/死亡灯光）实现计划与缺口台账（2026-10-24）

- lane：hephaestus-77-a1 | attempt=a1 | baseCommit=6d5293b（main 已前移；原起算 302f7c0） | src epoch=1
- 计划原件：build/lane-77-a1/PLAN-77.md（PLAN-OK：e4772fb4…464c3d5bd / 21,786 B / 156 行）
- 票面矩阵：docs/current/boss-presentation-discovery-20261016.md:97-149；测试 ID `boss-presentation/bullet-king-normal`
- 结论：**实现缺口 = #77 没有可在当前 main 执行的独立表现观测入口**（旧驱动只在未合并分支 w7w16，且 3 次卡在同一前置）。本轮 tests-only 补齐入口；**src 一律不动**（T3）。

## 交付物（自有文件，policy C）

| 文件 | 作用 |
|---|---|
| tests/RealPlayBossPresentationBulletKing.cs | driver：intro/toadie/death 三 case × -ProjectileCount 轮；host 原生调用点 + client 只读复制表；逐 (case,repeat) 收据（expected/observed/equal/reason） |
| tests/projectile-instances/boss-presentation-bulletking.json | 实例记录：admitted、双轴 argv、cases、fixture_health=100、UNCOVERED 清单、关闭条件 |
| tests/test_boss_presentation_bulletking_native.ps1 | wrapper：-ValidateOnly 离线门；native 只给 prometheus；逐 case 校验并写 case-receipts.json |
| tests/fixtures/boss-presentation/bullet-king/cases.json | case 矩阵（host/client item 期望、来源行、UNCOVERED） |
| tests/fixtures/boss-presentation/bullet-king/README.md | 使用与边界 |
| tests/analyze_boss_presentation_bulletking.py | --offline 契约门；--receipts 机器复算 |
| docs/current/issue77-boss-presentation-plan-20261024.md | 本文件 |
| docs/current/issue77-boss-presentation-evidence-20261024.md | 证据回执模板（当前 native_status=not_run） |

共享登记（**W-SHARED-3 开窗后**单独提交，本段提交不含）：tests/RealPlayProbe.cs 3 处、tests/run_real_play_probe.ps1 5 处、tests/RealPlayProjectileInstanceArena.cs 2 处（详见 PLAN-77 §3.2）。

## 历史 3 次失败对照

1. 2026-10-17（native77a 及更早两轮）：A 侧 15s TimeoutException「等待产品登记 king」。旧驱动把「king 进 enemyStates」与「toadie.MyKing==king」合成一条 Wait，测量窗在其后才开。
   → 本轮拆成两条独立前置：king 登记 ≤10s（同 tests/RealPlayBulletKingInstance.cs:299-314 已验证配方）；toadie 绑定 ≤5s，且先确认 king 在 room.GetActiveEnemies 再 spawn toadie。失败记 `INVALID(registration-precondition)` / `INVALID(toadie-binding)` 并发布事实清单。
2. 2026-10-18 第 3 次同一 TimeoutException、测量窗 0 帧。
   → 采样窗与 case 收据在 case 开始前 arm；前置失败也跑满窗口并落 case 行（windowFrames 照实发布）；0 帧判 `INVALID(window-empty)`，不静默、不重跑。
3. w7w16/9810b51 从未进 main。
   → 两段式：第一段只提交自有文件；共享登记第二段（W-SHARED-3）rebase 最新 main 后提交并重报 diffHash；用真实 runner compile-only 证明入口可达（本次已通过：COMPILE-ONLY NOT-LAUNCHED，无 error CS）。事实更正：9810b51 经核是 #78 的 tests/BossIntroOldKingInstance.cs 提交，main/w7w16 均不含；本票旧驱动以 w7w16/5d6677c 为准。

## 产品缺口（不改，仅登记；T3 格式）

| slug | 文件:行 | 现状 | 最小修改建议 | 影响判据 |
|---|---|---|---|---|
| product-gap:boss-intro-sprite-gull-gate | src/EtgMultiplayerBosses.cs:199-233, :588, :791 | 客机 Boss 入场 sprite/相位绘制要求 flags bit3（仅 Gatling Gull 置位），Bullet King 永远进不去 | 把 bit3 门改为按选中 intro 的通用门（或为 Bullet King 增加等价位），并由产品 lane 用两轴验证 | intro 的客机入场 sprite/相位类观测记 UNCOVERED，不判 FAIL |
| product-gap:toadie-child-presentation | src/EtgMultiplayerBossChildren.cs:59-71 | HasMirroredBossChildren 白名单不含 toadie；权杖/帽子子对象没有 0xAD 复制表 | 若要跨端一致：把 toadie GUID 纳入白名单或为权杖/帽子建最小复制表；产品 lane 验证 | toadie 的客机权杖/帽子观测记 UNCOVERED；cry 基本动画仍按 0x10 帧序列观测 |

矩阵 U 格（N1 粒子/材质/灯光、N2 战斗灯光、N3 全部、N5 离体粒子/材质恢复/环境灯光复原）与 F 通道出口、性能轴未跑，均按 UNCOVERED(slug) 记录，不冒充通过。

## native 计划（两轴，1 窗多 case）

- Motion 轴（正确性）：`-ProjectileInstance boss-presentation-bulletking -ProjectileInstanceArena -ProjectileCount 3 -ProjectileSeconds 180 -ProjectileObservation Motion -ProjectileFrameRate 60 -RoleCount 2 -DifferentCharacters -ClockSource product -CameraView room -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 600`；预计墙钟 4.5–5.5 min。
- Performance 轴：同上但 `-ProjectileSeconds 120 -ProjectileObservation Performance`；紧随 Motion 后再排 1 窗（同一 ticket 两 GO，串行）。
- 每个 (case,repeat) 独立收据；A/B 各 cases[]；wrapper 汇总 case-receipts.json。INVALID 分类：registration-precondition / toadie-binding / harness-spawn / intro-trigger / intro-not-running / death-show-timeout / window-empty / cleanup-residue / arena。
- 性能轴未跑时：`UNCOVERED(performance-axis-not-run)`，票不可关闭。

## 离线门（本轮已执行，详见 evidence 文档）

- 真实 runner compile-only：PASS（RUN build/real-play-…041657-191 → COMPILE-ONLY NOT-LAUNCHED，无 error CS）。
- wrapper -ValidateOnly：PASS；负控（fixture_health 改 1000）RED 一次。
- analyzer --offline：PASS；负控（同上篡改）RED 一次。
- analyzer --receipts：合成收据正控 PASS、篡改 windowFrames=0 负控 RED 一次。

## 夹具血量口径

玩家不改血（原生 100）；只走唯一入口 RequestFixtureHealth（上限 100、掉血不补），无 SetHealthMaximum(1000)/逐帧回满/ETGM_FIXTURE_HEALTH 选值；死亡演出 VFX 只视觉。teardown 走 InstanceRestoreFixtureHealth。
