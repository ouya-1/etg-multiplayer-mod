# #323 客机出生组复现体 RobotechProjectile.Start 空引用 — 预注册（PREREG v1）

- 票：Gitea #323 P0 产品缺陷（attempt a1；lane `hephaestus-323-a1`）
- 工作树：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\323-a1`
- 分支：`wt/323-a1`（唯一写分支；base = main `25ff0ac92a754484da01c9e9f57ff3643aa17ded`）
- 上游：sisyphus（队列/签章/合入），prometheus（唯一原生执行者；GO-89b 窗口同 seed 10 同夹具）
- 本 lane 边界：只改 `src/EtgMultiplayerProjectiles.cs` + 该路径既有离线门（`tests/test_projectile_creation.ps1`、`tests/ProjectileCreationTests.cs`）+ 本文件。**未动** `EtgMultiplayerMod.cs`、wire/协议/Revision、`tests/RealPlayBossPresentationFixture.cs`（#86 owner）、Gitea、其它 lane；未启动 EtG。
- 状态行：`L323 | 待签章/待原生 | 8eed02f8 | 需要:签章/原生 | epoch_ack:0 | 阻塞:无`

## 0. 结论先行

崩溃点不是「对象池坏了」，而是**原生初始化时机被提前**：客机复现体借池时，`PoolManager.Spawn` 在 `SpawnManager.SpawnProjectile(..., false)` 的调用内部就广播 `OnSpawned`，原生 `Projectile.OnSpawned` 立刻虚派发 `Start()`；此刻本模组还没写 `Owner`，于是 `RobotechProjectile.Start` 的无主分支直接读 `base.Owner.transform`（`decompiled/RobotechProjectile.cs:106`）⇒ NullReferenceException。

修法照抄引擎自己对这类 prefab 的契约（`decompiled/AIBulletBank.cs:327-333,341-352`）：判据 = `BulletScriptSettings.preventPooling` ∨ 「Start 被子类 override」（按 Type 缓存反射）为真时，复现体改**裸 Instantiate**，等 Owner/伤害/碰撞写完之后再手工补 `OnSpawned()`；无主 robotech 复现体按 `SpawnProjModifier.cs:304-308` 同式补 `initialOverrideTargetPoint`。普通 `Projectile`（密弹幕主体）**仍然借池**，#25 的分配优化一行未动。

## 1. 问题（崩溃链，B 侧实测）

| 项 | 事实 |
|---|---|
| 窗口 | `build/lane-89-go89/native-89-20261025-092617`（HighPriest 原生窗，`result.json = FAIL / RUNTIME_EXCEPTION B`） |
| 计数 | A（主机）`NullReferenceException` = 0；B（客机）= 11（`grep -c` 实测；行号 `B/player.log:6523,6569,6642,6716,6743,6767,6796,6818,6853,6872,6905`） |
| 栈 | `RobotechProjectile.Start()` ← `Projectile:DMD<Projectile::OnSpawned>` ← `GameObject:BroadcastMessage("OnSpawned")` ← `SpawnPool:Spawn` ← `SpawnManager:SpawnProjectile` ← `CreateRemoteProjectileCore` ← `PrepareRemoteProjectile` ← `PrepareBirthGroupMembers` ← `TickBirthGroups` ← `TickRemoteProjectiles` |
| 窗口本身有效 | `seedBaseline=matches`、`bossGuidSeen=6c43fddfd401456c916089fdd1c99b1c`、`bossPlacedCount=1`、四行闸全 True、`save.real=unchanged(6/6)`；`HighPriestRoom01`、floor 4、seed 10、`dungeonSha=178CE4F0` |

**为什么「日志有 11 条栈但进程不崩」**：`GameObject.BroadcastMessage` 是 native→managed 边界，Unity 在那里记录托管异常后**继续执行**（不会把它抛回 `SpawnManager.SpawnProjectile` 的调用者），所以本模组 `:1946` 的 `catch` 不会命中、也没有 `initialisation failed` 行；而 `Projectile.Start` 在 `:700-704` 已把 `m_initialized` 置真，模组随后 `:1898` 的显式 `Start()` 对 base 部分是空操作、只把子类体再跑一遍（这次 `Owner` 已有值）。⇒ 弹丸本身仍能用，缺陷是 **11 条 NRE 日志 + 闸门 `RUNTIME_EXCEPTION`**。我们的判据是「B 侧 NRE 计数 = 0 且 `result.json` 不再 `RUNTIME_EXCEPTION`」，不是「进程活着」。

## 2. 根因（源码/decompiled 行号）

1. 池广播在 Spawn 内部：`decompiled/PathologicalGames/SpawnPool.cs:209` `Spawn(...)`，`:230`/`:246` 两条分支都 `BroadcastMessage("OnSpawned", this, DontRequireReceiver)`。
2. 原生 OnSpawned 直接调虚 Start：`decompiled/Projectile.cs:2841-2892`，`:2869` `if (base.enabled)`、`:2871` `Start();`（虚派发到 `RobotechProjectile.Start`）。
3. Start 幂等门：`decompiled/Projectile.cs:698-704`（`if (m_initialized) return; m_initialized = true;`）。
4. 崩溃行：`decompiled/RobotechProjectile.cs:72-131`；`:76-80` 只有 `initialOverrideTargetPoint` 有值才走 override 分支；`:81-108` 三个 owner 分支；`:106` `m_currentTarget = GameManager.Instance.GetPlayerClosestToPoint(base.Owner.transform.position.XY());` —— `Owner == null` 时在此 NRE。`:123-124` 读 `base.specRigidbody` 不是崩溃点（来自 prefab，见下）。
5. 客机这条路径（修前）：`src/EtgMultiplayerProjectiles.cs:1814-1815` 第四实参**写死 `false`**（借池）；`Owner`/`Shooter` 直到 `:1866-1875` 才写；`:1884` 才 `projectile.Start()` ⇒ 时机反了。
6. 主机同 prefab 的原生契约：`decompiled/AIBulletBank.cs:327-333` 用 `ignoresPools = BulletScriptSettings.preventPooling`；`:341-344` `SetOwnerSafe(base.gameActor, ...)`；`:349-352` `if (flag) component2.OnSpawned();`（owner 写好之后才补初始化）。`decompiled/SpawnManager.cs:417-435`：`ignoresPools` 真 = `Object.Instantiate`（不广播），假 = `PoolManager.Spawn`（广播）。
7. **反证该 prefab 在主机是裸建**：客机复现体的模板只可能由主机 `AIBulletBank.CreateProjectileFromBank` 的 postfix（`src/EtgMultiplayerProjectiles.cs:248-250` `EnemyBankProjectileCreated`）登记成网络弹丸；若该 prefab 的 `preventPooling=false`，主机首次池借用会以**完全相同的 null-Owner 条件**在同一行 NRE。实测 A=0 / B=11 ⇒ 主机走的是裸 Instantiate + 延迟 `OnSpawned`。
8. **缺的字段清单（不是猜）**：
   - `Owner`（`m_owner`，`decompiled/Projectile.cs:44-45`，`[NonSerialized] private`）：克隆/池回收后必为 null（`Cleanup` `:2986-2987` 也显式清空）；`Shooter` 同理。
   - `initialOverrideTargetPoint`（`decompiled/RobotechProjectile.cs:47-48`）：无主时必须靠它绕开 owner 分支（`:76-80`）；原生在 `decompiled/SpawnProjModifier.cs:304-308` 用「spawn 位置 + 朝向*10」补它。
   - **不是** `specRigidbody`：`decompiled/BraveBehaviour.cs:360-375` 的组件缓存，prefab 自带，`:123-124` 不炸。
   - **不是** `SpawnedFromPlayer`/`childProj`：本作 `Projectile` 没有这两个字段（只有 `SpawnedFromOtherPlayerProjectile:39` / `PossibleSourceGun:36` / `PlayerProjectileSourceGameTimeslice:42`），与本栈无关。

## 3. 修法（最小 diff，C# 5）

**写域与实际 diff**（`git diff --numstat <base>..<HEAD> -- src tests`）：

| 文件 | +N | −M |
|---|---|---|
| `src/EtgMultiplayerProjectiles.cs` | 88 | 2 |
| `tests/ProjectileCreationTests.cs` | 218 | 7 |
| `tests/test_projectile_creation.ps1` | 35 | 4 |

**产品改动（全部在客机 `CreateRemoteProjectileCore` 内，主机路径 0 行变化）**：
1. `:1828` 新增局部 `bool deferredReplicaInit = PrefabNeedsDeferredReplicaInit(prefab);`，`:1830` 作为第四实参（普通 prefab 求值为 `false` ⇒ 与修前逐字节同序；只有下述判据命中的 prefab 变裸建）。
2. `:1899-1911` 同时序替换单一 `projectile.Start()`：延迟类先 `SeedReplicaSubclassState(...)`，再 `projectile.OnSpawned()`（照 `AIBulletBank.cs:349-352`），`enabled=false` 的 prefab 保留显式 `Start()` 兜底；非延迟类仍是 `projectile.Start()`（行号后移，顺序不变）。
3. `:2025-2076` 新增三个 helper：`PrefabNeedsDeferredReplicaInit`、`HasCustomStart`（`Dictionary<Type,bool>` 缓存 + 计数器 `customStartTypeReflections`）、`SeedReplicaSubclassState`（只补 `initialOverrideTargetPoint`，且只在 `liveOwner==false` 时补，不动有主弹丸的目标点）。

**「prefab 类型 → 判据结果 → 走哪条路径」表**（Lead 条件 4）：

| prefab 类型/标志 | 判据结果 | 客机路径 | 与主机的对应 |
|---|---|---|---|
| 纯 `Projectile`（含继承原生 Start 的子类；`preventPooling=false`） | false | 借池 `ignoresPools=false` → 末尾显式 `Start()`（#25 不变） | 主机对这类 bank prefab 也借池 |
| `BulletScriptSettings.preventPooling=true`（任意类型） | true | 裸 Instantiate → 字段写完 → `OnSpawned()` | 主机 `AIBulletBank.cs:327-333/349-352` 同模式 |
| Start 被子类 override（Robotech / Bee / Spawning / Arc / CerebralBore / Boomerang / Grenade / Momentum / Shark / Tachyon / Tiger，共 11 类） | true | 同上；`liveOwner==false` 时再补 `initialOverrideTargetPoint` | 主机对这些 prefab 要么同样裸建（preventPooling），要么其 Start 必须 owner-null 安全，否则主机早就在同一行炸 |

**契约理由（不是「因为实测炸了」）**：`Start` 被子类重写后**无法证明**其在 `Owner/Shooter` 写入前安全（`RobotechProjectile.cs:106` 是反例）；原生对这类 prefab 的既定答案是 `preventPooling` + 「owner 后补 `OnSpawned`」，复现体只是把同一契约用到客机本地对象上。判据按 Type 缓存 ⇒ **per-spawn 不反射、不分配**（门内计数器断言：同一 Type 第二次查询计数不增）。

**Lead 四条件落实**：
1. 按 Type 缓存 + `customStartTypeReflections` 计数器（门内断言 `=1` 后重复调用仍 `=1`，`typeof(Projectile)`/null 不查）。
2. 普通 `Projectile` 仍借池：门内 `plain-projectile-still-borrows-pool` 三条证据（首借用 `freshCreated=1`、第二次同一对象、第四实参 `lastIgnoresPools=false` 且 `starts=2`）。
3. 三类负控**跑同一份门**（同一 ps1 的 `-Mutation`，只改内存文本，磁盘产品文件不动）：`NoDefer`（第四实参改回 `false`）/ `NoSeed`（删补种）/ `NoGate`（判据恒 `false`），均 `-ExpectFailure`。
4. 上表 + 上段契约理由。

## 4. 离线门（正控 + 负控；同一脚本）

`pwsh -NoProfile -File tests/test_projectile_creation.ps1 -Out <fresh>`：Roslyn 从 `src` 抽取真实成员（新增 `PrefabNeedsDeferredReplicaInit/HasCustomStart/customStartTypes/customStartTypeReflections/SeedReplicaSubclassState`），`csc /langversion:5` 编译后运行。

**正控**：`PROJECTILE_CREATION checks=28 failures=0`（既有 23 条全绿 + 新增 5 条）：

| 用例 | 断言要点 |
|---|---|
| `deferred-init-criterion-caches-per-type` | 判据对自定义 Start/`preventPooling`/纯 Projectile/null 的取值；反射计数 `=1` 且重复调用不增（**per-spawn 不反射**） |
| `prevent-pooling-prefab-defers-with-plain-start` | 原生标志命中的纯 Projectile：`unpooledCreated=1`、`freshCreated=0`、`lastIgnoresPools=true`、池广播异常=0、`starts=1` |
| `custom-start-prefab-defers-native-init` | 有主 robotech：**池广播异常=0**（缺陷本体）、裸建、`Owner/Shooter` 在 Start 前写好、`starts=1`、`ownerDereferences=0`、**未被补种覆盖**（`initialOverrideTargetPoint` 仍为空） |
| `ownerless-custom-start-replica-seeds-target-point` | 无主 robotech：目标点 = spawn + 10×朝向（照 `SpawnProjModifier.cs:307`）、`Owner=null` 不抛、`starts=1` |
| `plain-projectile-still-borrows-pool` | 普通 Projectile 仍借池（三条证据见上），池广播路径下首次+复用各一次 Start |

**负控（必须红；同一脚本 `-Mutation <name> -ExpectFailure`）**：

| 负控 | 内存中删掉的修复 | 实测 |
|---|---|---|
| `NoDefer` | 第四实参改回 `false` | `FAIL_PRODUCT_PATH`，failures=3，含 `FAIL custom-start-prefab-defers-native-init the pool broadcast ran RobotechProjectile.Start with a null owner`、`FAIL ownerless-custom-start-replica-seeds-target-point the pool broadcast ran RobotechProjectile.Start with a null owner`、`FAIL prevent-pooling-prefab-defers-with-plain-start …` |
| `NoSeed` | 删除 `SeedReplicaSubclassState(...)` 调用 | failures=1：`FAIL ownerless-custom-start-replica-seeds-target-point ownerless robotech replica not created` |
| `NoGate` | 判据恒 `false`（等价旧行为） | failures=3：含 `FAIL deferred-init-criterion-caches-per-type custom-Start prefab was not deferred` + 同 NoDefer 的两条 NRE |

**既有门基线红修复（诚实登记）**：`tests/test_projectile_creation.ps1` 在干净 main `25ff0ac9` 上**已经红**（`compilerExit=1`，`7× CS0103`：`TickMeduziProjectileVisuals` / `ForgetMeduziProjectileVisual` / `ApplyMeduziProjectileVisual` / `CaptureMeduziProjectileVisual` / `RetireMeduziArc` / `hosting`；引入提交 `62a41bc7`「wip(#84): park unverified Scream2/Meduzi worktree state」，夹具最后一次更新 `b3e5d890`）。本 lane **只加名字/类型桩**（`private bool hosting;` + 5 个空方法，无行为、无断言增删），把门恢复为可执行；既有 23 条断言未改。读数留档：`build/lane-323-a1/baseline-red/try1/result.json`（`FAIL_EXECUTION_OR_VALIDATION`，`7×CS0103`）。建议 sisyphus/atlas 在 `docs/current/baseline-red-gates.md` 补一行：门名 `tests/test_projectile_creation.ps1`、status `PASS`（修复后 28/0）、引入 `62a41bc7`、修复 `2accee80`（lane）。

**assertions 映射（token → kind → expect → source）**：

| token | kind | expect | source |
|---|---|---|---|
| `PROJECTILE_CREATION checks` | count | 28 | `tests/ProjectileCreationTests.cs`（23 既有 + 5 新增） |
| `PROJECTILE_CREATION failures` | count | 0 | 同上 |
| `customStartTypeReflections` | count | 1（同一 Type 两次判据后仍 1） | `src/EtgMultiplayerProjectiles.cs:2043,2051` |
| `lastIgnoresPools`（robotech/preventPooling） | bool | true | `src/EtgMultiplayerProjectiles.cs:1828-1830` |
| `lastIgnoresPools`（plain） | bool | false | 同上（#25 不回归） |
| `broadcastExceptions` | count | 0（池广播期 NRE 数） | 门桩 `SpawnManager.SpawnProjectile`（模拟 `SpawnPool.cs:230/246`） |
| `robotech.starts` | count | 1 | 门桩 `RobotechProjectile.Start`（`RobotechProjectile.cs:72-131` 语义） |
| `robotech.ownerDereferences` | count | 0 | 同上（`:106` 的解引用计数） |
| `initialOverrideTargetPoint`（无主） | bool | HasValue 且 = spawn+(10,0)（angle=0） | `src/EtgMultiplayerProjectiles.cs:2065-2076` |
| `initialOverrideTargetPoint`（有主） | bool | 未设置 | 同上（`liveOwner==false` 才补） |
| `MUTATION` | token | `NoDefer`/`NoSeed`/`NoGate` 各 1 次且状态 `FAIL_PRODUCT_PATH` | `tests/test_projectile_creation.ps1` `Invoke-Mutation` |

## 5. 判据与失败码（收单门）

| 门 | 命令/读数 | 通过判据 |
|---|---|---|
| 离线正控 | 上述脚本（`gate-base=2accee806c6b575218a5bbe1d89784cfa412145b; lane`） | `checks=28 failures=0`，`status=PASS` |
| 离线负控 | `-Mutation NoDefer/NoSeed/NoGate -ExpectFailure` | 三个都 `FAIL_PRODUCT_PATH` 且 failures 含上表行；`testExit=1` |
| G1' 编译门 | 游戏根同级 detached worktree `..\etgm-323-gate`（预建 `build/`）跑 `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`、`BUILD_EXIT=0`、`error CS=0`、`warning CS=72`（未增） |
| 五夹具 `-CompileOnly` | 同一 gate：gorgun/ammoconda/beholster/bulletking/gull，`run_real_play_probe.ps1 -CompileOnly -BossPresentationFixtureSource <driver> [-RoutePlan <route.json>]` | 每个 `COMPILE_ONLY_SOURCES=133`、`COMPILE_ONLY_FIXTURE_INCLUDED=True`、0 error CS |
| 路线计划 | 同一 gate：`pwsh -NoProfile -File tests/test_boss_route_plan.ps1` | `SUMMARY pass=20 fail=0` |
| 原生验收（不是本 lane 跑） | prometheus 在 sisyphus 的 GO-89b 窗口（同 seed 10、同夹具 `HighPriestRoom01`）复跑 | 见下「GO-89b 判据」 |

**GO-89b 复验判据（出现即成立 / 仍失败）**：

| # | 判据 | 成立（修复成立） | 仍失败 |
|---|---|---|---|
| G1 | B 侧 `grep -c 'NullReferenceException' B/player.log` | `= 0`（本窗基线 11） | `> 0`，且栈仍为 `RobotechProjectile.Start` |
| G2 | A 侧同命令 | 保持 `= 0`（对照不退化） | `> 0` |
| G3 | 窗口 `result.json` | 无 `RUNTIME_EXCEPTION`（failure 不再是 `RUNTIME_EXCEPTION B`） | 仍 `RUNTIME_EXCEPTION B` |
| G4 | 窗口身份 | `seedBaseline=matches`、`bossGuidSeen=6c43fddfd401456c916089fdd1c99b1c`、`bossPlacedCount=1`、四行闸全 True、`save.real=unchanged(6/6)`、`HighPriestRoom01` floor 4 seed 10 `dungeonSha=178CE4F0` | 任一身份不符 ⇒ 本窗不可用于判定，重开窗 |
| G5 | 呈现/行为不回退 | 复现体仍出现（既有读数不低于本窗）、无新增 `initialisation failed` 行 | 复现体缺失或出现新的 `Remote projectile … initialisation failed` |

**边界**：G1-G5 只证明「客机不再在出生组路径打 NRE、窗口闸门通过」。**本 lane 不自我判定原生 PASS**；若 NRE 消失但出现新的失败读数（例如复现体表现差异、性能读数变化），原样上报，不并入「已修」。

**失败码**：
- `INVALID(identity)`：base/HEAD/patchHash/patchBytes/patchFiles/plan 任一与报告不符。
- `INVALID(compile:scope)`：动了 `src/EtgMultiplayerMod.cs` 或未批准写域（本 lane 应只有 1 个 src 文件）。
- `FAIL(offline:*)`：上表离线断言失败。
- `FAIL(compile:cs)`：`error CS != 0`；`FAIL(compile:warnings)`：`warning CS != 72`（多一条须逐条解释）。
- `FAIL(fixture:compile)`：任一夹具不满足 `SOURCES=133/FIXTURE_INCLUDED=True/0 error`。
- `FAIL(route-plan)`：非 `pass=20 fail=0`。
- `PENDING-NATIVE(go-89b)`：原生窗未执行前不得写 PASS。

## 6. G1' gate 与清理记录（执行读数）

- gate：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-323-gate`（detached @ `2accee806c6b575218a5bbe1d89784cfa412145b`；预建 `build/`）。**三组门（G1' / 五夹具 / route plan）的 `gate-base` 一律 `2accee80…(lane)`。**
- G1'：`BUILD-OK NOT-DEPLOYED`、`BUILD_EXIT=0`、`error CS=0`、`warning CS=72`；DLL `4478464 B` / sha256 `a8d2c5face96c2a17032df06f26e4132a03eac6a4288b5807908ad74c9038e78`；`build/product-compile.rsp` `49804 B` / sha256 `da9a5355d4618f4d55e9697d439931d3e89ff7274f065232411d945b44ebb3c4`；`src/*.cs=354`、rsp `.cs` 行 419；构建时刻 `2026-10-25T09:51:58+08:00`。
- 五夹具：5/5 `COMPILE_ONLY_SOURCES=133` + `COMPILE_ONLY_FIXTURE_INCLUDED=True` + rc=0。
- route plan：`SUMMARY pass=20 fail=0`（temp 目录已在脚本内清理）。
- 清理：gate worktree `git worktree remove --force` + `git worktree prune`；lane 侧测试输出仅保留 `result.json`/`test.log`/`compile.log`/`inputs.json`/`spans.json`（轻量回执，合计 < 300 KB），生成 exe 与抽取的 `.cs` 已由门脚本自身删除（`cleanup.status=CLEANED`）。`local/` 不涉及。**未清理项**：lane worktree 内 `tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis*.dll`（26 MB，从主树同源复制，离线门必需；复核可再从主树复制）。

## 7. 收单形态自评

- 产品改动面：1 个 src 文件、+88/−2；无 wire/协议/Revision 改动；`EtgMultiplayerMod.cs` diff=0。
- 主机不变性：所有新成员只在客机 `CreateRemoteProjectileCore` 内调用；`hosting`/主机捕获/发送路径无 diff；普通 `Projectile` 的第四实参求值仍为 `false`、`Start()` 调用点与顺序不变（门内三条证据）。
- 收益面：修复 11×NRE 的直接原因，同时把「自定义 Start 子类」（Bee/Spawning/CerebralBore/…）的同类隐患纳入同一契约；不依赖「这一次恰好是 Robotech」。
- 代价面（风险登记）：上述 11 类自定义 Start prefab 的**复现体**从借池改为裸 Instantiate（主机对同类 prefab 本身就是裸建；普通弹幕主体不受影响）。若后续性能窗口显示该类复现体分配显著，按新票再评估「池化 + 延迟 OnSpawned」的替代方案，不在本票扩写。
- 未覆盖：原生「同夹具同段序 B 侧 0 NRE + 闸门通过」只能由 prometheus 在 GO-89b 执行；本 lane 不自我判定。

## 8. 六项身份口径（最终报告按此填原始命令与原始输出）

1. `base`：`git merge-base main HEAD` → `25ff0ac92a754484da01c9e9f57ff3643aa17ded`。
2. `HEAD`：`git rev-parse HEAD`（src+tests 提交）→ `2accee806c6b575218a5bbe1d89784cfa412145b`。
3. `patchHash`：`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests | sha256sum` → `8eed02f813a5b2c2d263f8a935d795dedc8e5102f0b6849f0dc1a7dbf9d2542d`。
4. `patchBytes`：同上管道 `wc -c` → `35040`。
5. `patchFiles`：`git diff --name-only <base>..HEAD -- src tests | wc -l` → `3`（`src/EtgMultiplayerProjectiles.cs`、`tests/ProjectileCreationTests.cs`、`tests/test_projectile_creation.ps1`；docs 不计入）。
6. `plan`：本文件 `sha256sum` + `wc -l` + `wc -c`（三字段见 `§9` 与最终收据）。
- **overlapFiles**：`src/EtgMultiplayerProjectiles.cs`（共享产品文件；与 #316 量具、#84 parked 的 Meduzi 段有文本邻接，合并时以函数为界）、`tests/ProjectileCreationTests.cs` + `tests/test_projectile_creation.ps1`（共享离线门；本 lane 的 Meduzi/`hosting` 桩与 #84 恢复后的实现存在合并冲突可能，以「桩删/实现留」为准）。
- 附加读数：G1' DLL bytes+sha256、rsp sha256、构建时刻；五夹具 `COMPILE_ONLY_*` 行；route plan 计数行（见 §6）。

## 9. plan 版本

- v1（本文件首次提交 `0d6ea6e5`）：plan=sha256 `f514871d15aadd29ba9f842100c70dff989c39847e7235bb77224bc2d029fc91` / 175 行 / 21,439 B。
- v2（v1 + 本段三字段 + §6 原始读数与清理口径）：plan 三字段见最终报告（`plan v2`）；产品判据/用例/失败码未变。
