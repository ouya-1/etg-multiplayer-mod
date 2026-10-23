# #94 资源丰富的鼠王 Resourceful Rat：对白、钻地及机甲房衔接 — 证据回执

- 更新：2026-10-24（hephaestus-94-a1，lane 分支 `wt/94-a1`）
- 票：#94；实例：`boss-presentation-rat`；测试：`boss-presentation/rat-phase-one`
- 状态：**入口已实现 + 离线门已过；原生未跑（`native_status=not_run`）；shared 登记待 W-SHARED 槽**
- `productAcceptance=false`、`issueClosureEligible=false`：本 lane 只交入口、夹具、离线复算器；原生由 prometheus 跑，本 lane 不占原生槽、不起游戏、不部署正式插件。

## 1. 入口与 argv

runner 直接入口（无 wrapper），两窗计划：

```
run_real_play_probe.ps1 -LaunchGame -ProductPath <candidate> -OutputDirectory build/lane-94-a1/native-94-W1-<UTC>
  -ProjectileInstance boss-presentation-rat -ProjectileInstanceArena true
  -ProjectileObservation Motion -ProjectileSeconds 180 -TimeoutSeconds 900
  -ProbeProfile Motion -RoleCount 2 -DifferentCharacters
  -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -CameraView room
  -BossPresentationCases dialogue,burrow

run_real_play_probe.ps1 ... 同上 ... -BossPresentationCases mech-transition
```

第一窗（W1）跑对白 + 钻地（鼠王单具，先对白后击杀）；第二窗（W2）跑机甲房衔接（鼠王 + 机甲同房 staged）。两窗都必须 A/B 双端，运行后由 `tests/analyze_rat_receipts.py --run <dir>` 跨端复算。真实鼠王巢穴跨房窗口**不承诺**：runner 无 floor/room warp 参数，记 `UNCOVERED(product-gap:rat-mech-room-transition)`。

## 2. 交付文件

| 文件 | 作用 |
| --- | --- |
| `tests/RealPlayBossPresentationRatCase.cs`（782 行） | 一阶段夹具：运行时发现、放置、逐帧采样、状态字段 |
| `tests/RealPlayBossPresentationRatChecks.cs`（916 行） | 窗口协程、`dialogue`/`burrow`/`mech-transition` 三个独立 case、评估与收据 |
| `tests/analyze_rat_receipts.py`（385 行） | 离线复算器：`--self-test` / `--offline` / `--run` |
| `tests/fixtures/boss-presentation/rat/catalog.json` | case 选择、矩阵格、跨端不变量、UNCOVERED 清单 |
| `tests/fixtures/boss-presentation/rat/receipt.schema.json` | 收据字段契约（draft-07） |
| `tests/projectile-instances/boss-presentation-rat.json` | 实例记录（schema 1 / issue 94 / native_entry.admitted=true） |

## 3. 运行时绑定（不硬编码 prefab/GUID）

- 鼠王：扫 `EnemyDatabase.Instance.Entries`，取「`AIActorDummy.realPrefab` 或 prefab 自身」上同时带 `ResourcefulRatController` + `ResourcefulRatIntroDoer` + `GenericIntroDoer` + `ResourcefulRatDeathController` 的条目；0 命中 → `FAIL_HARNESS`（票保持 open），不记产品失败。
- 机甲：扫同时带 `MetalGearRatIntroDoer` + `MetalGearRatController` + `GenericIntroDoer` 的 prefab，经 `AIActor.Spawn` 生成。
- 房间控制器：arena 没有原生的 `ResourcefulRatBossRoomController`（它挂在鼠王房 prefab 上），夹具在房间中心补一个**同类型**组件，`grateAnimator` 借用鼠王自己的 animator；真动画库没有 `rat_grate` clip，只记录 `grateClipPresent=false`，不伪造格栅动画。
- 死亡只经真实 `HealthHaver.ApplyDamage(..., DamageCategory.Unstoppable, ...)`；不改伤害/碰撞/权限。

## 4. 三项独立检查（票据验收映射）

### dialogue（对白）
- A：`GenericIntroDoer.TriggerSequence` → 原生 `ResourcefulRatIntroDoer.DoIntro/DoRatTalk`；私有 `extantTextBoxMap` 观察文本框存在、父节点必须是鼠王 transform、`textMesh.text` 非空；文本与全部 `#RATFIGHTINTRO_*` 键（`GetString`/`GetExactString`）比对；用原生 `MenuSelectAction.CommitWithState` 提交「继续」，每次按下后释放以产生 `WasPressed` 边沿；intro 收尾。
- **发言文本与嘴型分开**：原生 `TalkRaw` 只有 `TextBoxManager.ShowTextBox/ClearTextBox`（`decompiled/ResourcefulRatIntroDoer.cs:96-106`），`SpecificIntroDoer.StartIntro` 空（`:29-31`），没有嘴型/动画调用。因此嘴型登记 `UNCOVERED(cell:rat-dialogue-mouth-animation)`，只用文本出现作「说了什么」的证据，不用它代证嘴型。
- B：预期 0 个文本框 → 只作 `UNCOVERED(product-gap:rat-intro-dialogue)` 证据，不写成 PASS。

### burrow（钻地）
- A：先断言 `ManualDeathHandling=true`、`OverrideKillCamTime=5`、`TrackDuringDeath=true`；真实击杀后采样 `move>dodge>pitfall` clip 顺序、`EnablePitfalls(true)` 的 4×4 `fallingPrevented` 标志（0→16）、`BossKillCam.m_phaseCountdown≈0.5`、actor 销毁帧。
- B：预期只看到副本移除；`move/dodge/pitfall` 续播不可见 → `UNCOVERED(product-gap:rat-burrow-death-show)`（`src/EtgMultiplayerMod.cs:3298-3303` 死亡当帧移出快照；`src/EtgMultiplayerBossDeath.cs:32-49` 手动死亡白名单缺鼠王）。

### mech-transition（机甲房衔接）
- A：夹具组件触发原生 `LateStart` 接线（`TargetPitfallRoom`/`ForcePitfallForFliers`/`OnTargetPitfallRoom`），真实致死后调用原生 `room.OnTargetPitfallRoom()`，覆盖 `DoMetalGearPitfall` 前段：`SetZoomScaleImmediate(0.66)` + `LockToRoom`、`lich transition` 输入覆盖、`DoSpinfallSpawn`、`MetalGearRatIntroDoer.Init`。Init 是 harness 前置（arena 的 runtimePrototypeData 可能为空），失败记 `FAIL_HARNESS` 而不是产品失败。
- B：客机无跨房执行器/机甲房接管通道，只记录副本、相机、合成入场 → `UNCOVERED(product-gap:rat-mech-room-transition)`；不把 0x70 入场帧或合成入场当房间接管。
- 同房 staged、无坑洞物理都显式登记 `UNCOVERED(fixture:staged-same-room)` / `UNCOVERED(fixture:pitfall-physics)`。

## 5. 离线门（本 lane 已跑，全部在本工作树）

| 门 | 命令 | 结果 |
| --- | --- | --- |
| PS7 AST | `pwsh -NoProfile -File build/lane-94-a1/ps-ast-rat.ps1`（解析打了 W-SHARED patch 的 `tests/run_real_play_probe.ps1` 副本） | `PS-AST OK tokens=14079` |
| analyzer 自测 | `python tests/analyze_rat_receipts.py --self-test` | `controls=6 ok=True`（pass / fail-dialogue / fail-burrow / fail-transition / missing-case / client-zero-is-evidence） |
| analyzer 契约 | `python tests/analyze_rat_receipts.py --offline` | `problems=0`（实例记录 schema/issue/admitted、catalog 三 case + 5 类 UNCOVERED、receipt schema 必填字段、driver 路径存在） |
| analyzer 端到端 | 合成 A/B 收据后 `--run` | 正控 `verdict=PASS failures=0`（exit 0）；缺 B `burrow` 收据 `exit 2` |
| JSON 契约 | `python -m json.tool` / `--offline` 内 `json.load` | catalog / receipt.schema / instance 记录均可解析 |
| compile-only | 本地 apply W-SHARED patch → `run_real_play_probe.ps1` 不带 `-LaunchGame`（`-ProjectileInstance boss-presentation-rat -ProjectileInstanceArena -ProjectileObservation Motion -ProjectileSeconds 180 -BossPresentationCases dialogue,burrow`）→ 立即 `git checkout --` 还原 | **exit=0，`COMPILE-ONLY NOT-LAUNCHED`，error CS=0**；`RealPlayProbe.dll` sha256 `098f922ccbafd70aceca16ca0be09be0599ca9653abe9dfa6ea79800f40a727f`，4,905,984 B（`build/lane-94-a1/compile-94-a1c-mvlklm6z/`）；首轮暴露并修掉 3 个真实编译错：`ratTextBoxRows`→`ratTextboxRows`（CS0103×2）、`string problem = null`（CS0165×1） |

## 6. #298 列表污染规避（no-jsonutil）

- 收据写入只用 FullSerializer 托管 writer/reader，不使用 Unity `JsonUtility`：`tests/RealPlayBossPresentationRatChecks.cs:700-702`（注释 + `RatCountJsonList`）、`:822-829`（summary 写读自检）、`:899-906`（case 收据写读自检）。
- 每次写收据前先序列化，再 `fsJsonParser.Parse` 读回并断言 `checksRead == checksWritten && casesRead == casesWritten && 两者 > 0`；结果落进收据 `writeReadBack { jsonUtilUsed=false, checksWritten, checksRead, casesWritten, casesRead, ok }`。读回失败或数量为 0 ⇒ `FAIL_HARNESS` / `INVALID(fixture:empty-list)`，不静默通过。

## 7. W-SHARED 登记（patch-only，不提交共享文件）

- patch：`build/lane-94-a1/w-shared-94-a1.patch`（14,758 B，82 行，sha256 `22dafc13fc8f8d84e04341eec42e30f56da0364ccc64aa6d8bf9ad4e5877d64d`），基于 `origin/main` = `3f4cfb8` 的两份共享文件重新生成（旧 47c8c8c 基准因 #87/#80 已变），`git apply --check` 对 `3f4cfb8`/`2036001` 通过。
- `tests/run_real_play_probe.ps1`：
  1. `-ProjectileObservation` 白名单追加 `boss-presentation-rat`；
  2. fixture arena 白名单追加 `boss-presentation-rat`；
  3. `-cin`（count/observation argv）名单追加 `boss-presentation-rat`；
  4. 源文件复制清单追加两个 driver 文件；
  5. csc 输入清单追加两个 driver 文件；
  6. argv 块：`-etgm-boss-presentation-cases $BossPresentationCases -etgm-boss-presentation-boss resourceful-rat`（不消费 repeats）。
- `tests/RealPlayProbe.cs`：LateUpdate 链追加 `if (BossPresentationRatMode) ObserveBossPresentationRatFrame();`；run 链追加 `else if (BossPresentationRatMode) yield return BossPresentationRatChecks();`（2 处）。
- 未改 `tests/RealPlayProjectileInstanceArena.cs` / `tests/RealPlayProjectileInstance.cs`（本入口不新增两者字段）。

## 8. 未覆盖 / UNCOVERED（原样保留，由 atlas 决定关闭范围）

1. `UNCOVERED(product-gap:client-boss-intro-gull-only)`：客机入场根精灵只对 Gatling Gull 放开（`src/EtgMultiplayerBosses.cs:193-200`、`:588`）。
2. `UNCOVERED(product-gap:rat-intro-dialogue)`：0x70 只发 Boss 状态、无 TextBox（`src/EtgMultiplayerBosses.cs:182-285`）；客机副本组件全冻结（`src/EtgMultiplayerMod.cs:2473-2498`）。
3. `UNCOVERED(product-gap:rat-burrow-death-show)`：死亡当帧 `IsDead` 即移出快照 alive 表（`src/EtgMultiplayerMod.cs:3298-3303`）；手动死亡白名单缺鼠王（`src/EtgMultiplayerBossDeath.cs:32-49`；`src/EtgMultiplayerMod.cs:3314`）。
4. `UNCOVERED(product-gap:rat-mech-room-transition)`：无跨房执行器（`src/EtgMultiplayerRooms.cs:13` 只有 0x74 房间状态；`src/EtgMultiplayerDungeonLayout.cs:332/:506` 只静态带 `TargetPitfallRoom`/DarkSouls 依赖）。
5. `UNCOVERED(cell:rat-dialogue-mouth-animation)`：原生对白协程无嘴型/动画调用（`decompiled/ResourcefulRatIntroDoer.cs:96-106`；`decompiled/SpecificIntroDoer.cs:29-31`）。
6. `UNCOVERED(fixture:grate-animation-not-authored)`：arena 无原生格栅资源，`rat_grate` clip 不存在。
7. `UNCOVERED(fixture:staged-same-room)`：arena 单房间，鼠王与机甲同房 staged；只触发原生回调后的导演链。
8. `UNCOVERED(fixture:pitfall-physics)`：玩家未真的坠入 PIT 格，pit respawn/warp 半段不在本夹具。
9. `UNCOVERED(fixture:rat-intro-writes-gamestats-flags)`：原生 `SelectIntroString` 会写 `GameStatsManager` 标记（`decompiled/ResourcefulRatIntroDoer.cs:30-75`），重复窗口会选不同台词；只影响 runtime save，正式存档由 runner 备份/还原，夹具不改产品统计。

`INVALID(harness:…)`（发现/生成/Init/静态列表等前置失败）只作 harness 无效，不登记为产品缺口。

## 9. 夹具健康

- 唯一口径 #314：上限 100、掉血不补，只走 `RequestFixtureHealth()` / `InstanceRestoreFixtureHealth()`（`tests/RealPlayProjectileInstance.cs:1470/:1539`）；禁止 `SetHealthMaximum(1000)`、逐帧回满、`ETGM_FIXTURE_HEALTH`。
- 收据 `fixtureHealth { rule, armed, restored, value=100, noRefill=true }`。

## 10. 清理

- 本轮临时产物在 `build/lane-94-a1/`（patch 生成副本、AST 脚本、合成收据、自测输出）；COMMIT-READY 后除 W-SHARED patch 与必要身份文件外删除。
- 不删除正式插件、游戏资源、存档、配置、`.codegraph`；不跨 shell 删除。
- 原生窗口后按 runner 规则清 `build/real-play-*`；worktree 与分支在票关闭/交接后删除，删前核对绝对路径。

## 11. 提交身份

- base：`origin/main` = `2036001`（compile 后最终 rebase）
- `git diff --binary 2036001..HEAD -- src tests` → `build/lane-94-a1/patch-94-a1.bin`，132,070 B，sha256 `b771707f6b37ca6cb445d278eec49f262b28125af43e1eca492dfd23889e10ed`
- numstat（tests）：6 文件 +2,368 行（driver 801 + 931、analyzer 385、catalog 102、schema 87、instance 62）
- compile：**exit=0，error CS=0**（详见第 5 节）；本文件为 doc-only amend，不影响 patchHash

## 12. 边界

本 lane 只交入口/夹具/离线复算器；不改 `src/`，不改共享文件（登记走 W-SHARED patch），不跑原生、不部署正式插件、不提交凭据。原生通过与否、票关闭范围由 prometheus/atlas 另判。
