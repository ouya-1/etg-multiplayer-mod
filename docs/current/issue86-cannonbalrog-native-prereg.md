# #86 Cannonbalrog 原生窗前置登记（route v2 / 编译硬门 / 证据合规）

状态：**未开原生窗**。本文件记录 #86 原生证据 lane 的前置合同，不代表任何 PASS。

## 基线

- main：`3f7bde5`（epoch 9，含 #78/#83）；lane `wt/86-a3` 已 rebase 到该基线。
- 本轮提交只改 `tests/` 与 `docs/`，不改 `src/`。
- patchHash 口径：`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests` 的 SHA256。

## 六项前置门

1. **route plan**：`fixture.json` 必须显式列 `driverFiles[]`；`route` 的步骤索引连续、kind 合法、最后一步必须是 `boss-door` 且 `expect.bossGuid == fixture.bossGuid`；`bossDoorStep` 等于最后一步；`gatherRequired=true`；`targetFloor > 5`、步骤数 >1 或 `targetTileset` 非空时必须给 `-RoutePlan <path>`，且文件与 fixture.route 逐字段相等。旧 fixture 无 route 时保留 legacy 单步 elevator-direct。
2. **静态扫描**：只扫 `driverFiles[]`，模式为 `AIActor.Spawn`、`WarpToPoint`、`(?<!Teleport)Teleport(?!CoopPlayers)\s*\(`；无静默白名单。任何命中即 `INVALID(fixture-noncompliant:direct-spawn)` 并上报 sisyphus。共享层合法 `WarpToPoint` 不在扫描范围。
3. **gather**：必须在 `bossDoorStep` 完成；缺角色/缺步骤/房间/楼层/tileset 不符分别报 `INVALID(route-step:<n>:missing-<role>|room-mismatch|floor-mismatch|tileset-mismatch)`；缺 gather 报 `INVALID(route-gather-missing:<role>)`。
4. **boss door**：最后一步必须是 `boss-door`；缺失报 `INVALID(route-bossdoor-missing)`。`door/gate/level-load/chest/portal` 的实际触发由 lane driver 负责，共享层只校验与记录。
5. **存档**：默认窗口前后 `Slot*` 指纹严格相等。只有 `route.saveAdvance=true` 且显式 `-AllowSaveAdvance` 才允许；启动前把 `Slot*`/`meta*` 复制到 `$run/save-backup/` 并写 manifest（source/destination/sha256/bytes）；窗口后先列完整差异，任何未在 `saveAdvanceFiles[]` 中逐项解释的 added/changed/removed 文件都报 `INVALID(save-drift:<file>)`。每个窗口仍需 sisyphus 取得用户明确同意，默认不启用。
6. **观察/生命**：`fixtureHealthMaximum` 只限制探针角色初始生命上限，**不是无敌**；角色死亡必须如实报 `INVALID(route-step:<n>:player-died)`，不得改伤害/碰撞去凑窗口。Cannonbalrog 自身的 prefab、生命周期、产品通道仍由现有 observer 观察；只有 A 端权威驱动，B 端只观察复制品。

### 接口对照表（runner 参数 / 门 / 收据 / 负控）

| 层 | 接口 | 行为 | 负控 |
|---|---|---|---|
| runner | `-RoutePlan` | targetFloor>5 / steps>1 / targetTileset 时必填，逐字段比对 fixture.route | route-plan-missing / route-plan-invalid:routePlan |
| runner | `-AllowSaveAdvance` | 仅 route.saveAdvance=true 可开；默认精确快照 | save-drift |
| runner | `-CompileOnly` | 开窗前 csc 真编译 driver，0 error 才继续 | csc exit != 0 / COMPILE_PREFLIGHT_FAILED |
| helper | `Get-BossRoutePlan` | driverFiles 扫描、shape、route 权限、targetTileset 枚举 | direct-spawn / driverFiles / targetTileset |
| helper | `Get-BossRouteReceiptProblem` | role/index 匹配、floor/room/tileset/precondition/gather/bossdoor/player-died | 对应 8 个 route-step 码 |
| C# | `RealPlayBossRoutePlan` | 运行时 Mark/Missing/Mismatch/GatherMissing/Require；receipt 行 | 与 helper 同码 |
| fixture | `route.json` | 与 fixture.route 逐字段相等；最后一步 boss-door + bossGuid | route-plan-invalid:* |
| wrapper | gorgun/template `run.ps1` | launch 前强制 CompileOnly；仅 saveAdvance 时豁免存档 | COMPILE_PREFLIGHT_FAILED |

## route 失败词汇（固定）

`INVALID(route-plan-missing)`、`INVALID(route-plan-invalid:<field>)`、`INVALID(route-step:<n>:missing-<role>)`、`INVALID(route-step:<n>:room-mismatch)`、`INVALID(route-step:<n>:floor-mismatch)`、`INVALID(route-step:<n>:tileset-mismatch)`、`INVALID(route-step:<n>:player-died)`、`INVALID(route-step:<n>:precondition-unmet:<why>)`、`INVALID(route-gather-missing:<role>)`、`INVALID(route-bossdoor-missing)`、`INVALID(fixture-noncompliant:direct-spawn)`、`INVALID(save-drift:<file>)`。

## 收据新增字段

- `routeSteps[]`：`role,index,kind,floor|tileset,roomName,bossGuid?,dungeonSha,roomsCleared,at,ok,detail?`；同一 role/index 只记一次；gather 必须在 `bossDoorStep` 完成。
- `routePlan`、`fixtureCompliance`、`driverFiles`、`driverScanHits`。
- 多目标：`bossGuids[]`（第一个为主目标）、`killOrder[]`、`primaryGuid`；击杀线改为“房间内无任何存活目标”，单目标时与原行为等价。
- 存档：`saveBackup`、`saveAdvanceDiff`、`allowSaveAdvance`。

## 编译硬门（#85 事故后）

- `tests/run_real_play_probe.ps1` 新增 `-CompileOnly`：用与真实 launch 相同的 csc、引用集、源文件列表，把 driver 真编译到 `$OutputDirectory/RealPlayProbe.dll`，**在任何桌面/窗口/关卡/进程操作之前退出**。
- gorgun 与 template 的 `run.ps1` 在 `go_precheck`/launch 之前强制调用该预检；失败抛 `COMPILE_PREFLIGHT_FAILED`，不开窗。
- 预检源文件 132 个，包含 `RealPlayBossPresentationFixture.cs`、`RealPlayBossRoutePlan.cs`、`RealPlayBossRoomEntry.cs` 及生成的 guard 前缀。

### 使用说明（可直接复制）

在**游戏根**的 git worktree / gate 中执行（`tests/run_real_play_probe.ps1` 所在 worktree 必须能解析 `..\EtG.exe`）：

```powershell
$gate = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-<ticket>-gate'
New-Item -ItemType Directory -Force -Path (Join-Path $gate 'build') | Out-Null
& (Join-Path $gate 'tests/run_real_play_probe.ps1') -CompileOnly `
  -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\EtgMultiplayerMod.dll' `
  -OutputDirectory (Join-Path $gate 'build/compile-only')
Write-Output ('EXIT=' + $LASTEXITCODE)
Get-Content (Join-Path $gate 'build/compile-only/compile-only-result.json') -Raw
```

期望（0 error）：
```json
{"status":"COMPILE_OK","cscExit":0,"sources":132,"outputBytes":5296128,
 "outputSha256":"<candidate-specific>","productSha256":"<product-specific>"}
```
同时存在 `<gate>\build\compile-only\RealPlayProbe.dll`。

失败表现：
- `csc` 返回非 0，`compile-only-result.json` 中 `status=COMPILE_FAILED`、`cscExit!=0`，并在 `compile-only.log` 中给出 `error CS...`；
- wrapper 路径抛 `COMPILE_PREFLIGHT_FAILED`，**不得进入 go_precheck / launch**。
- 若源文件列表为空报 `COMPILE_ONLY_NO_SOURCES`；若 fixture 编译标记缺失报 `COMPILE_ONLY_NO_FIXTURE_MARKER`。

### 强制顺序（制度化，任何启动路径不得绕过）

```
-CompileOnly（真实 csc，0 error）
  -> go_precheck
  -> launch / native window
```

gorgun 与 template 的 `run.ps1` 已按此顺序硬接；直接调用 `run_real_play_probe.ps1` 的启动路径仍会在 go_precheck/launch 前执行同一份 driver 编译。禁止用 `-SkipCompile`、缓存或手工复制 DLL 绕过；任何新 wrapper 必须复刻该顺序。

### 原始读数（游戏根 gate，candidate `c459a9d`）

命令（节选）：
```
<gate>\tests\run_real_play_probe.ps1 -CompileOnly \
  -ProductPath <repo>\build\EtgMultiplayerMod.dll \
  -OutputDirectory <gate>\build\compile-only-final
```
读数：
```
status=COMPILE_OK cscExit=0 sources=132
output=<gate>\build\compile-only-final\RealPlayProbe.dll
outputBytes=5296128
outputSha256=c13d9647cc7e9ade6c825de6e45d5236e0698ac1918b58dfa56b381c5ee0554f
productSha256=20b8d6602366ef22ca49b0a4f8762c212ed7aadd6c0f44ba8ab27653c44a502a
```
gorgun wrapper 预检：`compile-preflight-boss-presentation-gorgun-room-*` 产物 `status=COMPILE_OK cscExit=0 sources=132`，证明 wrapper 在开窗前强制编译。

## G1' 合并前编译门（rebase 后）

- gate：`<game root>\etgm-86-compile-gate`，detached `c459a9d`，预建 `build/`。
- 命令：`build_and_run.ps1 -BuildOnly`；`BUILD-OK NOT-DEPLOYED`，`BUILD_EXIT=0`。
- `error CS=0`，`warning CS=72`，src `*.cs`=350。
- DLL `4438016` bytes，sha256 `c9c57c1bd61fda8f605c953a9bbfc0bce9c9065bfda9bcc781401fbf09c42733`。
- `build/product-compile.rsp` bytes 52264，sha256 `ba0d6a2f8327a8061865b11fe5fc06a47848bf47370cbb9548ba1857dab608a5`。

## 旧 gate 绑定证明（sisyphus (a)）

```
$ git diff --name-only 2744eb0..a5a85a7
docs/current/issue86-cannonbalrog-native-prereg.md
$ git diff --binary 2744eb0..a5a85a7 -- src tests | wc -c
0
```
因此旧 gate 2744eb0 的源/测试字节可绑定 a5a85a7；本轮已改用 rebase 后 gate c459a9d 的完整读数。

## 当前离线证据

- `tests/test_boss_route_plan.ps1`：16/16 通过（2 正控 + 14 负控；含 tileset-mismatch、precondition-unmet）。
- gorgun 合同自检：`legacy=false, required=true, driverClean=true, checks=1, steps=2, bossDoorStep=1`；fixture.route 与 route.json 逐字段相等。
- wrapper `-ValidateOnly`：`VALIDATION_OK`，analyzer self-test 4/4。
- G1' 合并前编译门：rebase 后 gate `c459a9d`，BUILD-OK / 0 error CS / 72 warning / DLL 4,428,288 bytes / src 347 files（读数见上节）。
- `RealPlayBossRoutePlan.cs` 单独 csc 编译通过；完整 probe driver 已在游戏根 gate 以 `-CompileOnly` 真编译到 0 error（见上节）。
- **Cannonbalrog 真实房间名/GUID/种子/pin 仍未由原生证据确认**；不伪造，未开窗。

## 边界

- 本轮只做 route v2 基础设施与 F-01/F-02 收据布局修复；Cannonbalrog 原生窗仍需真实房间身份、合规 lane driver 与 sisyphus 逐窗同意。
- 未在 `src/` 写入；未用直接 Spawn/teleport 掩盖入口；未把离线 exit 0 当作原生 PASS。
