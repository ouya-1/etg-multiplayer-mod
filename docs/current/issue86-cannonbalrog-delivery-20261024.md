# #86 交付说明（lane 86-a1）：Cannonbalrog 三类烟雾、黑房与眼睛

票：#86 [Boss表现] 加农巴尔罗格 Cannonbalrog：三类烟雾、黑房与眼睛
测试 ID：`boss-presentation/cannonbalrog-normal` | instance：`boss-presentation-cannonbalrog`
分支：`wt/86-a1` | base `dc0b91c`（交付时 main） | src epoch=1，**src 零改动**（tests-only）

## 交付物

| 文件 | 行数 | 作用 |
|---|---:|---|
| `tests/RealPlayBossPresentationCannonbalrog.cs` | 1472 | 驱动：真实 prefab（GUID 5e0af7f7…）→ TriggerSequence 入场 → 战斗烟雾/眼睛 → 真实 BehaviorSpeculator 驱动 Mergo 黑房（只调 cooldown 排序，事后还原并公布）→ 真实 `HealthHaver.ApplyDamage` 死亡/清房；两端观测 + 逐 case 收据/TSV/截图 |
| `tests/projectile-instances/boss-presentation-cannonbalrog.json` | 78 | 实例记录（身份/绑定/验收/case/未覆盖/收据布局） |
| `tests/test_boss_presentation_cannonbalrog_native.ps1` | 240 | wrapper：-ValidateOnly / -CompileOnly / -Cases / -Repeats / -BudgetSeconds；身份 SHA、barrier 静态守卫、调 runner、调 analyzer |
| `tests/analyze_cannonbalrog_receipts.py` | 370 | A/B 收据独立复算 4 case + `--self-test` 正负控 |
| `tests/fixtures/boss-presentation/cannonbalrog/**` | README 32 / cases.json 187 / schema 67 + 4 golden | 夹具数据、收据契约、分析器 golden |
| `docs/current/issue86-cannonbalrog-plan-20261024.md` | 94 | 计划（七字段） |
| `docs/current/issue86-cannonbalrog-delivery-20261024.md` | 本文件 | 交付说明 |

共享登记（append-only，**不进提交**，只作 patch 交 W-SHARED-86 窗口）：
`build/lane-86-a1/w-shared-9.patch` = sha256 F9417E13… / 15,087 B / 107 行；
覆盖 `tests/RealPlayProbe.cs`（每帧派发 + check 组派发）、`tests/RealPlayProjectileInstanceArena.cs`（const + Admission）、
`tests/run_real_play_probe.ps1`（observation/arena allowlist、源清单、csc 清单、**`-cin` 参数转发数组**、argv 转发块）。
compile 槽期间临时应用并已 `git checkout --` 还原。

## 离线门实测（2026-10-24，本 worktree）

| 门 | 命令 | 结果 |
|---|---|---|
| wrapper 自校验 | `test_boss_presentation_cannonbalrog_native.ps1 -ValidateOnly` | exit=0：6 处 `BpCbStageBarrier` 全在 A-only 块外；记录/wrapper 身份一致；analyzer 4 golden 全对 |
| analyzer 正负控 | `python tests/analyze_cannonbalrog_receipts.py --self-test` | exit=0：pass=PASS / fail-blackroom=FAIL_NATIVE / fail-smoke=FAIL_NATIVE / invalid-missing=INVALID |
| 编译门（独占槽） | wrapper `-CompileOnly`（runner 不带 `-LaunchGame`） | exit=0，`COMPILE-ONLY NOT-LAUNCHED`；`RealPlayProbe.dll` sha256 `C90CE14E88ED0CF7855D8D76E5C905FBD9EDB63228D2B32C4089FE690C1D8F6D`，4,311,552 B；首轮 4 类编译错误（重复字段 `bpCbRoom`、`Object.ReferenceEquals` 二义、缺 `using EtgMultiplayer`、三参 `Path.Combine`）已修，二次 exit=0 |
| 共享登记 patch | `git apply --check build/lane-86-a1/w-shared-9.patch` | exit=0（base `dc0b91c`） |

候选产品身份：`multiplayer_mod/build/EtgMultiplayerMod.dll` sha256 `3A77179C…`（#314 epoch3 官方 candidate，compile 槽冻结使用）。
驱动 sha256 `A62119FA…`；analyzer `E89243CB…`；instance `83F782F2…`（wrapper result.json 逐项绑定）。

## 未跑原生

本 lane 只做离线门；原生窗口由 **prometheus 独占执行**（本 lane 不启动游戏、不部署插件）。
窗口计划：1 窗 = 1 次 wrapper 调用，cases `intro,combat,mergo,clear`，`-Repeats 2`，
argv `-ProjectileInstance boss-presentation-cannonbalrog -ProjectileInstanceArena true -ProjectileSeconds 90 -ProjectileObservation Performance -ProjectileFrameRate 60 -CameraView room -RoleCount 2 -DifferentCharacters -ClockSource product -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 600 -LaunchGame`；
单 launch 预估 90–120 s，预算 900 s，到点记 `PARTIAL(budget-truncated)`。

## 未覆盖（如实登记）

- `UNCOVERED(product-gap:client-boss-intro-gull-only)`：`src/EtgMultiplayerBosses.cs:199-233,:588,:791` 客机入场叠加精灵/相位只对 Gull 放开；本夹具客机只判 0x70 bit2 根精灵显隐。
- 票面 U/U：专属灯光/震屏/后处理不由本夹具断言。
- 包丢注入下的客机黑房兜底（`src/EtgMultiplayerRoomDarkness.cs`）不人为制造，只记录清房窗内 dark 帧=0。
- 眼睛 4/5 类 VFX 只在真实眼攻击发生时记数；窗口内未发生不冒充通过。
- 清房 case 在 Mergo 后执行真实 ApplyDamage（Mergo 期 `minimumHealth=1` 不能杀），reconcile 兜底分支不被本夹具强制触发。
- Steam/四端（#15）不在本票范围。

## 清理

本 worktree 的 `build/lane-86-a1/{validate-1,compile-1,compile-2}` 为失败尝试与临时输入，交付前删除；`compile-3` 保留为编译门证据（跑原生前可按需清理）。
