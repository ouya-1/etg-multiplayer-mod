# #86 Cannonbalrog 原生窗前置登记（route v2 / 编译硬门 / 证据合规）

> **共享 runner 声明（标题级）**：`tests/run_real_play_probe.ps1` 是**共享 runner**，本批改动影响**所有夹具窗口的 argv 签名**：新增恒传参数 `-etgm-boss-room-entry-room-allowed ''` / `-etgm-boss-room-entry-room-pattern ''`。对无变体夹具是**语义空转但签名变化**；任何门读数必须带 `gate-base=<commit>`，不得假设旧 argv 签名。
>
> **FreshHost 期望（声明化，不强制全 false）**：`gull=true`（唯一需要存档隔离）；`template/gorgun/ammoconda/beholster/bulletking/dragun/highpriest/treadnaught=false`。conformance 表显示 `freshHost=<true|false>`；`FRESH_HOST_DECLARED` 只要求显式声明，`FRESH_HOST_EXPECTED` 再比期望值。
>
> **compile 期望源数**：九行均 `-ExpectedSources 133`；门用 `COMPILE_ONLY_SOURCES=(\d+)` 解析后与参数比对，不硬编码在正则字面量里。

状态：**未开原生窗**。本文件记录 #86 原生证据 lane 的前置合同，不代表任何 PASS。

> **资产身份更正（2026-10-25，sisyphus #80 实测）**：`Cannonbalrog` 是社区名；资产里的 prefab/表名是 **`GiantPowderskull`**（`BossTable_03_Powderskull` → **`GiantPowderskullRoom01`**，层 **3**/`MINEGEON`，guid **`5e0af7f7d9de4755a68d2fd3bbc15df4`**，prefab pathId `-2378767490298003649`，房 pathId `-211513616214956678`）。本 PREREG 的批 1 harness 能力与资产无关；将来原生窗按此真值取表/房/层，不按票面名 `Cannonbalrog` 搜资产。

## 基线

- main：`58d8c5461ccc2eee9a030af4ff97791e6e92c75f`（epoch 12，含 #80 Gull 表现与 #92 Dragun）；lane `wt/86-a3` 已 rebase 到该基线。
- 注意：G1' 是在 rebase 前的 `3708182`（epoch 11 源，未含 #80/#92）上跑的；epoch 12 的 src 已被 #80 改动，不能把旧 G1' 当作最终源绑定。按 sisyphus 指示不重跑 gate/负控，最终源由 ff 后的主线 compile 覆盖。
- 本轮提交只改 `tests/` 与 `docs/`，不改 `src/`。
- patchHash 口径：`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests` 的 SHA256。

## patchHash（最终代码提交）

- 代码提交：`c166d50`（rebase 后；父 `f7d5cdd`，merge-base `58d8c5461ccc2eee9a030af4ff97791e6e92c75f`）。
- patchHash：`901d4f47dbfe6d1ddadfa5f777a523c354cd504aa6d156719abab8f0da0b1123`
- 字节数：`118496`；文件数：`12`（全部在 `tests/`；docs 不计入口径）。
- tests 绑定：rebase 后 12 个 tests 路径与 rebase 前逐字节相同（`git diff --binary 12ccc62..4caca27 -- <12 paths>` = 0）；patchHash 实测未变。
- 注意：旧 G1' gate 不含 #80/#92 的 src；它只绑定 tests 字节，不绑定 epoch 12 最终源。
- 本 PREREG 的后续提交只改 `docs/`，不改变上述 patchHash。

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

### 客机入场回放入口判据（#86 Cannonbalrog = A 类；Lead 2026-10-25 裁定）

**本票选 A：走通用路径，通用回放的替身/相位素材只有 GatlingGull 有；Meduzi 另有专属通道，但 Cannonbalrog 两者都没有 ⇒ 入场段不可判 PASS。**

先 grep 自证素材来源，不猜：

```text
$ grep -nE 'GatlingGullIntroDoer gull|gull != null \? 8|gull != null && gull.gullAnimator|frame\.introSprite|frame\.flags & 9|TryStartClientMeduziIntro' src/EtgMultiplayerBosses.cs
193:                GatlingGullIntroDoer gull = actor.GetComponent<GatlingGullIntroDoer>();
200:                    | (actor.sprite.renderer.enabled ? 4 : 0) | (gull != null ? 8 : 0));
223:                if (gull != null && gull.gullAnimator != null)
226:                    frame.introSprite = sprite.spriteId;
227:                    frame.introPosition = sprite.transform.position;
228:                    frame.introHeight = sprite.HeightOffGround;
599:            if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }
880:        private void TryStartClientMeduziIntro(BossFrame frame, AIActor actor)
886:                if (actor.GetComponent<MeduziIntroDoer>() == null) return;
```

- 主机广播只在 `gull != null` 时置 bit3（`EtgMultiplayerBosses.cs:193,200`），且 `introSprite/introPosition/introHeight` 只在 `gull != null && gull.gullAnimator != null` 分支写入（`:223-228`）。Cannonbalrog 没有 `GatlingGullIntroDoer` 素材。
- 客机入场回放硬要求 `(frame.flags & 9) == 9`（`:599`）；唯一例外是 Meduzi 专属入口 `TryStartClientMeduziIntro`（`:598` 调用、`:880-886`，门槛 `MeduziIntroDoer`）。Cannonbalrog 两个通道都不走。
- 全仓 grep `Cannonbalrog.*Intro|CannonbalrogPresentation|Cannonbalrog.*DoIntro` 在 `src/` **0 命中**；`src/EtgMultiplayerCannonbalrog*.cs` 只有 Eyes/Smoke 系列，无 Intro/Presentation 文件。故 Cannonbalrog **既无专属入场实现，也不在通用 Gull 素材路径**。
- **窗判据**：原生窗收据/判定必须强制记 `UNCOVERED(product-gap:client-boss-intro-gull-only)`；**本 Boss 客机入场依赖通用路径，通用回放仅对 GatlingGull 生效 ⇒ 入场段不可判 PASS**。该字段不得被总分 PASS 覆盖，也不得用主机入场或 B 端 idle 冒充客机入场回放。

> **脚注（token 语义）**：`gull-only` 是历史命名，**码名不改**；实际语义 = 该 Boss 无专属客机入场通道、通用回放仅对 GatlingGull 生效。  
> 实测两条通道：Meduzi 专属 `TryStartClientMeduziIntro`（`src/EtgMultiplayerBosses.cs:880-886`，门槛 `MeduziIntroDoer`，调用点 `:598`）与 GatlingGull（`:199` bit3 仅 `gull`；`:223-229` `gullAnimator` 素材；`:599` `(flags & 9) != 9` 早退）。  
> Gorgun 在 `Bosses.cs` 无专属入口（`grep -n Gorgun`=0）；「专属只有 Gorgun」错误，专属是 Meduzi。

- 产品票「Gull-only 泛化」落地后，本 A 类判据才可改判；本 PREREG 不预写通过。

## route 失败词汇（固定）

`INVALID(route-plan-missing)`、`INVALID(route-plan-invalid:<field>)`、`INVALID(route-step:<n>:missing-<role>)`、`INVALID(route-step:<n>:room-mismatch)`、`INVALID(route-step:<n>:floor-mismatch)`、`INVALID(route-step:<n>:tileset-mismatch)`、`INVALID(route-step:<n>:player-died)`、`INVALID(route-step:<n>:precondition-unmet:<why>)`、`INVALID(route-gather-missing:<role>)`、`INVALID(route-bossdoor-missing)`、`INVALID(fixture-noncompliant:direct-spawn)`、`INVALID(save-drift:<file>)`。

## 收据新增字段

- `routeSteps[]`：`role,index,kind,floor|tileset,roomName,bossGuid?,dungeonSha,roomsCleared,at,ok,detail?`；同一 role/index 只记一次；gather 必须在 `bossDoorStep` 完成。
- `routePlan`、`fixtureCompliance`、`driverFiles`、`driverScanHits`。
- 多目标：`bossGuids[]`（第一个为主目标）、`killOrder[]`、`primaryGuid`；击杀线改为“房间内无任何存活目标”，单目标时与原行为等价。
- 存档：`saveBackup`、`saveAdvanceDiff`、`allowSaveAdvance`。

## 编译硬门（#85 事故后；#82 只读复核后修复）

- `tests/run_real_play_probe.ps1` 的 `-CompileOnly`：用与真实 launch 相同的 csc、引用集、源文件列表，把 driver 真编译到 `$OutputDirectory/RealPlayProbe.dll`，**在任何桌面/窗口/关卡/进程操作之前退出**。
- gorgun 与 template 的 `run.ps1` 在 `go_precheck`/launch 之前强制调用该预检；失败抛 `COMPILE_PREFLIGHT_FAILED`，不开窗。
- **带名夹具**：wrapper 必须显式传 `-BossPresentationFixtureSource <driver 绝对路径>`；`CompileOnly` 在源扫描**之前**把它复制成 `$run/inputs/RealPlayNamedBossFixture.cs`，源搜索同时覆盖 `$PSScriptRoot` 与 `$run/inputs`。不带夹具时共享源 132 个；带夹具时必须 **133** 且 `fixtureIncluded=true`。
- 显式失败码：`COMPILE_ONLY_SOURCE_MISSING:<name>`、`COMPILE_ONLY_FIXTURE_NOT_COPIED`、`COMPILE_ONLY_FIXTURE_NOT_COMPILED`、`CSC_EXIT_<n>`、`COMPILE_ONLY_NO_SOURCES`、`COMPILE_ONLY_NO_FIXTURE_MARKER`、`COMPILE_ONLY_NO_SOURCE_BLOCK`、`COMPILE_ONLY_NO_END`；任何一项都 exit≠0，wrapper 抛 `COMPILE_PREFLIGHT_FAILED`。

### 2026-10-25 #82 只读复核：真漏洞与修复记录

- **漏洞由 #82 lane 独立只读发现、由 #86 修复**；#82 未改任何文件，贡献记入本 PREREG。
- 原状：template 预检只传 `CompileOnly/ProductPath/OutputDirectory`，没传夹具源；`CompileOnly` 分支对自身脚本文本正则抓 `.cs` 名后只从 `$PSScriptRoot` 解析；而带名复制在 `$CompileOnly` 分支之后。于是 `RealPlayNamedBossFixture.cs` 被 `Test-Path` 静默跳过，`sources=132` 是 baseline，observer 语法错会漏过。
- 修复：预检传 driver 绝对路径；编译分支先复制/映射到 `$run/inputs/RealPlayNamedBossFixture.cs`，再扫描（根含 `$inputs`）；任何缺失源直接 FAIL；有夹具时若 `$sources` 不含该文件名，报 `COMPILE_ONLY_FIXTURE_NOT_COMPILED`，**不以 132 当判据**。
- 证明：结果 JSON 新增 `sourceList`、`fixtureSource`、`fixtureIncluded`；stdout 打印 `COMPILE_ONLY_SOURCES=<n>`、逐行 `COMPILE_ONLY_SOURCES_BEGIN/END` 清单、`COMPILE_ONLY_FIXTURE_INCLUDED=true/false` 与 `COMPILE_ONLY_FIXTURE_SOURCE=<path>`。

### 使用说明（可直接复制）

在**游戏根**的 git worktree / gate 中执行（`tests/run_real_play_probe.ps1` 所在 worktree 必须能解析 `..\EtG.exe`）：

```powershell
$gate = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-<ticket>-gate'
$fixture = Join-Path $gate 'tests/fixtures/<fixture-id>/RealPlayBossPresentation<Name>.cs'
New-Item -ItemType Directory -Force -Path (Join-Path $gate 'build') | Out-Null
& (Join-Path $gate 'tests/run_real_play_probe.ps1') -CompileOnly `
  -ProductPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\EtgMultiplayerMod.dll' `
  -OutputDirectory (Join-Path $gate 'build/compile-only') `
  -BossPresentationFixtureSource $fixture
Write-Output ('EXIT=' + $LASTEXITCODE)
Get-Content (Join-Path $gate 'build/compile-only/compile-only-result.json') -Raw
```

期望（0 error，带夹具）：
```json
{"status":"COMPILE_OK","cscExit":0,"sources":133,"fixtureIncluded":true,
 "fixtureSource":"...\\RealPlayBossPresentation<Name>.cs",
 "outputBytes":5297152,"outputSha256":"<candidate-specific>","productSha256":"<product-specific>"}
```
同时存在 `<gate>\build\compile-only\RealPlayProbe.dll`；stdout 必须出现 `COMPILE_ONLY_FIXTURE_INCLUDED=True` 以及 `inputs\RealPlayNamedBossFixture.cs`。
不带夹具的共享源基线是 `sources=132 / fixtureIncluded=false`；带夹具若仍报 132，视为门失效。

失败表现：
- `csc` 返回非 0：`status=COMPILE_FAILED`、`cscExit!=0`、`errorCode=CSC_EXIT_<n>`，`compile-only.log` 有 `error CS...`；
- wrapper 路径抛 `COMPILE_PREFLIGHT_FAILED`，**不得进入 go_precheck / launch**；
- 夹具源不存在：`COMPILE_ONLY_SOURCE_MISSING:<name>`；
- 夹具已给但没进 sources：`COMPILE_ONLY_FIXTURE_NOT_COMPILED`（exit≠0）。

### 负控（原始输出）

**负控 1：语法错的假 driver 必须 FAIL**
```
bad-driver.cs: public sealed class BadDriver { this is not valid C# }
BAD_EXIT=1
{"status":"COMPILE_FAILED","cscExit":1,"sources":133,"fixtureIncluded":true,"errorCode":"CSC_EXIT_1"}
inputs\RealPlayNamedBossFixture.cs(1,33): error CS1519: ... this ...
inputs\RealPlayNamedBossFixture.cs(1,51): error CS1002: ... ; ...
```

**负控 2：夹具源存在但未进 sources 必须 FAIL**
用临时 mutant（非交付物）：去掉显式 append，并把 csc 块里的带名源替换为已存在的 `RealPlayProbe.cs`；夹具源仍有效。
```
COMPILE_ONLY_FAIL=COMPILE_ONLY_FIXTURE_NOT_COMPILED
NOTCOMPILED_EXIT=1
{"status":"COMPILE_FAILED","cscExit":1,"sources":0,"errorCode":"COMPILE_ONLY_FIXTURE_NOT_COMPILED","fixtureSource":"RealPlayBossPresentationGorgun.cs"}
```

### 强制顺序（制度化，任何启动路径不得绕过）

```
-BossPresentationFixtureSource=<abs driver> -> -CompileOnly（真实 csc，0 error；sources 含 fixture）
  -> go_precheck
  -> launch / native window
```

gorgun 与 template 的 `run.ps1` 已按此顺序硬接，并把 `COMPILE_PREFLIGHT_FIXTURE=<abs driver>` 写到预检日志首行；任何新 wrapper 必须复刻该顺序。禁止用 `-SkipCompile`、缓存或手工复制 DLL 绕过。

### 原始读数（游戏根 gate，candidate `3708182` + fixture 修复；product 为同 gate 的 G1 产物）

命令（节选）：
```
<gate>\tests\run_real_play_probe.ps1 -CompileOnly \
  -ProductPath <gate>\build\EtgMultiplayerMod.dll \
  -OutputDirectory <gate>\build\compile-only-gorgun \
  -BossPresentationFixtureSource <gate>\tests\fixtures\boss-presentation-gorgun-room\RealPlayBossPresentationGorgun.cs
```
读数：
```
status=COMPILE_OK cscExit=0 sources=133
fixtureIncluded=true
fixtureSource=<gate>\tests\fixtures\boss-presentation-gorgun-room\RealPlayBossPresentationGorgun.cs
output=<gate>\build\compile-only-gorgun\RealPlayProbe.dll
outputBytes=5297152
outputSha256=1e3ef03b7d9fde2f80ea152d5b423e80c12ac6802ce877c245abfb9dff2abed8
productSha256=fe9a133d9d78a02ac4c00eb4c7c529cc29780206e5150b84fc459c7de087a4ee
```
gorgun wrapper 预检：`compile-preflight-boss-presentation-gorgun-room-*` 首行 `COMPILE_PREFLIGHT_FIXTURE=<gate>\tests\fixtures\boss-presentation-gorgun-room\RealPlayBossPresentationGorgun.cs`，结果 `status=COMPILE_OK cscExit=0 sources=133 fixtureIncluded=true`。
template 生成夹具（targetFloor=1）预检：首行 `COMPILE_PREFLIGHT_FIXTURE=<gate>\tests\fixtures\boss-presentation-test86-floor1-room\RealPlayBossPresentationTestBoss.cs`，结果 `status=COMPILE_OK cscExit=0 sources=133 fixtureIncluded=true`。
（无夹具共享源基线仍是 `sources=132 fixtureIncluded=false`，仅用于证明差值不是硬编码。）

### Harness 缺陷清单（#95 转来，排期在本 PREREG 之后）

- **a) `build_and_run.ps1` 未先建 `build/`**：`WriteAllLines($response…)` 之前没有 `New-Item -ItemType Directory -Force`，全新 gate 首跑会报 `Could not find a part of the path …\build\product-compile.rsp`（#95 实测）。修法：写入前建目录或 `Test-Path`；本 lane 只登记，不改外部 build 脚本。
- **b) 基线红（非本补丁新增）**：`tests/test_boss_presentation_fixture.ps1` 在 `69bcc85` 上跑出：
  ```text
  status=FAIL checks=27
  failures=["unchanged-attack:BossFixtureKillBoss","unchanged-attack:BossFixtureObserveClientFight"]
  ```
  这两项是 issue85 §12.6 已登记、84ee874 同样存在的基线红；本补丁后仍是同一组 27 项、同一组 2 个失败名，**没有新增失败名**。机读原文在 `build/boss-presentation-fixture-tests/result.json`，不是产品验收。
- **b 的边界**：该 red 来自旧 gorgun 攻击方法对比，不是 pin/seed 路径；不得为把它变绿而改共享 gorgun 行为。需要真正修复时另开票，先由 minos 核对基线差异。

## G1 模板 FloorCount 缺陷（#77 报的 F1，已修）

- 根因：`tests/fixtures/boss-presentation-template/run.ps1` 曾写 `FloorCount = [int]$config.targetFloor`，而 `tests/run_real_play_probe.ps1:232` 对 `-BossRoomEntry` 要求 `FloorCount -ne 2` 即抛；`FloorCount` 参数 `ValidateRange(2,5)`，targetFloor=1（Bullet King）会在编译前抛 `Cannot validate argument on parameter 'FloorCount'`。gorgun/ammoconda 仅因 targetFloor 恰好 2 而侥幸未暴露。
- 修复：template 与 gorgun 都改为 `FloorCount = 2`，并加注释“契约来源 runner:232；不得绑定 targetFloor”。
- 生成器静态检查：`new_fixture.ps1` 生成 `run.ps1` 后检查必须匹配 `FloorCount\s*=\s*2` 且不得匹配 `FloorCount\s*=\s*\[int\]\$config\.targetFloor`，否则抛 `TEMPLATE_FLOORCOUNT_INVALID`。
- 正控（targetFloor=1）：生成 `boss-presentation-test86-floor1-room` 后 `run.ps1` 读数为 `FloorCount = 2`，`targetFloor` 表达式不存在。
- 负控：把 template 临时改成 `FloorCount = [int]$config.targetFloor` 再生成，生成器立即 `GEN_THROW=TEMPLATE_FLOORCOUNT_INVALID`（exit≠0，未生成夹具）；随后模板已还原。

## G2 已知限制：旧 arena 驱动无条件编入

- `tests/run_real_play_probe.ps1` 的共享源清单（约 :819）无条件包含 `tests/RealPlayBossPresentation<Name>.cs` 旧 arena 驱动（约 145 KB），对所有夹具一视同仁；这是既有 harness 行为，不是 route v2 新增。
- 后果：`-CompileOnly` 的 `sources=133` 中包含旧 arena 驱动；它不影响“带名夹具是否真编入”的判定（named fixture 另有独立标记和清单），但会增加编译面。
- 本票**记为已知限制**，不按 `excludedDriverFiles` 过滤，避免破坏 gorgun 已验证路径；后续若要收窄，须单独设计排除并重跑全部预检。

## G3 模板参数表（第 N 层 / 秘密房）

`new_fixture.ps1` 接受 `-TargetFloor 1..8`，生成的 `route.json` 只有 **elevator-direct + boss-door** 两类步骤；模板 wrapper 不传 `-FloorProgression`，由 `BossRoomEntry` 自己跑产品楼层推进。

| 场景 | targetFloor | 模板可生成？ | 说明 / 失败码 |
|---|---:|---|---|
| 第 1 层（Bullet King） | 1 | 是 | `FloorCount=2` 修复后可通过参数校验；compile-only 可过。 |
| 第 2 层（Ammoconda） | 2 | 是 | gorgun/ammoconda 已验证路径。 |
| 第 3–5 层（Mine/Hollow/Forge） | 3–5 | 生成器接受，**未逐层验证** | 代码路径仍走原生电梯下降；本轮只对 floor1/2 做过 compile-only，3–5 未逐层生成/预检，不能声称原生或模板已支持。 |
| 第 6–8 层 | 6–8 | 生成器接受，**但未证明** | 常规电梯/楼层推进未必到达；若电梯不可用会 `INVALID(fixture:elevator-unavailable)`，到层后无 boss 房会 `INVALID(fixture:room-not-ready)`。必须用自定义 route/driver 并单独原生验证后才能声称支持。 |
| 秘密房/隐藏层（Glitch Chest、Rat、R&G、Bullet Hell） | 不适用 | **不支持** | 模板只生成 elevator-direct + boss-door，不生成 chest/portal/gate 入口；需自定义 fixture + `kind=chest|portal` route。若误用模板，运行时会在目标层失败：`INVALID(fixture:elevator-floor-not-ready)` 或 `INVALID(fixture:room-not-ready)`；route 校验阶段则可能 `INVALID(route-step:<n>:precondition-unmet)`。不要向生成方宣称可直接生成。 |

- `route.saveAdvance` 默认 `false`；模板不生成 save-advance 路径。需要存档推进时必须显式改 route、wrapper 传 `-AllowSaveAdvance` 并做 pre-window 备份；未备份/未显式允许一律拒绝，不能把“能生成”当成“已允许”。
- 结论：第 1–2 层已按模板生成并完成 compile-only；第 3–5 层生成器接受但未逐层验证；第 6–8 层与秘密房/隐藏层标记为不支持（或未证明），不得对外说“模板已支持”。

## G1' 合并前编译门（epoch 11 历史读数；epoch 12 不重跑）

- gate：`<game root>\etgm-86-compile-gate`，detached `3708182`（rebase 前 epoch 11 源；**不含** #80/#92），预建 `build/`。
- 命令：`build_and_run.ps1 -BuildOnly`；`BUILD-OK NOT-DEPLOYED`，`BUILD_EXIT=0`。
- `error CS=0`，`warning CS=72`，src `*.cs`=351（含 #81 Blobulord）。
- DLL `4442112` bytes，sha256 `fe9a133d9d78a02ac4c00eb4c7c529cc29780206e5150b84fc459c7de087a4ee`。
- `build/product-compile.rsp` bytes 52382，sha256 `24da32c9fcda355d76fd41db39c702e7f282cfdd2947279146d1ea02f64980d9`。
- 范围：该 G1' 只证明 lane 的 tests 改动不引入编译错误；epoch 12 的 #80 src 变更不在该 gate 中，最终源由 ff 后主线 compile 覆盖。按 sisyphus 指示**不重跑** gate/负控。

## 旧 gate 绑定证明（sisyphus (a)）

```
$ git diff --name-only 2744eb0..a5a85a7
docs/current/issue86-cannonbalrog-native-prereg.md
$ git diff --binary 2744eb0..a5a85a7 -- src tests | wc -c
0
```
因此旧 gate 2744eb0 的源/测试字节可绑定 a5a85a7。本轮 G1' 是 epoch 11（`3708182`）历史读数；epoch 12 的最终源绑定由 ff 后主线 compile 负责，不用旧 gate 冒充。

## 当前离线证据

- `tests/test_boss_route_plan.ps1`：**19/19** 通过（新增三例 `positive-seed-baseline-match`、`negative-seed-baseline-diverged`、`positive-pin-overrides-seed-baseline`；旧 16 项布局轮次见 14.3 历史）。
- gorgun 合同自检：`legacy=false, required=true, driverClean=true, checks=1, steps=2, bossDoorStep=1`；fixture.route 与 route.json 逐字段相等。
- wrapper 预检：gorgun 与生成的 floor1 夹具均 `COMPILE_OK`、`sources=133`、`fixtureIncluded=true`（见上节；wrapper 本身没有 `-ValidateOnly` 参数，不伪造该读数）。
- G1' 合并前编译门（epoch 11 历史）：gate `3708182`，BUILD-OK / 0 error CS / 72 warning / DLL 4,442,112 bytes / src 351 files（未含 #80；最终源由主线 compile 覆盖）。
- `RealPlayBossRoutePlan.cs` 单独 csc 编译通过；完整 probe driver 已在游戏根 gate 以 `-CompileOnly` 真编译到 0 error（见上节）。
- **Cannonbalrog 真实房间名/GUID/种子/pin 仍未由原生证据确认**；不伪造，未开窗。

## 边界

- 本轮只做 route v2 基础设施与 F-01/F-02 收据布局修复；Cannonbalrog 原生窗仍需真实房间身份、合规 lane driver 与 sisyphus 逐窗同意。
- 未在 `src/` 写入；未用直接 Spawn/teleport 掩盖入口；未把离线 exit 0 当作原生 PASS。

## 14. 单屏双窗布局前置（#86，离线门；原生段并入下一张真实票窗）


### 14.1 契约（票中立；不以任何 Boss 夹具当布局探针）

- **客户区固定 960×540**；外框 cell = 960+frameW、540+frameH；frame 由 `AdjustWindowRectExForDpi` 实测；列数 = `min(RoleCount, min(2, floor(屏宽/cellW)))`，不写死。单屏 2 角色必须是 `columns=2`、`rows=1`，左窗 x=0、右窗 x=cellWidth、y=工作区顶部。
- 本机离线派生（`derived=true`，不是原生收据）：Windows Forms 读数 SCREENS=1、`\\.\DISPLAY1`、2560×1440、primary=True、144 dpi；DPI-aware 枚举工作区 3840×2160、frame=22×56 ⇒ `columns=2 rows=1`、`cell=982×596`、`client=960×540`；预期外框 `(0,0)-(982,596)` 与 `(982,0)-(1964,596)`。该派生只用于离线门，不冒充原生读数。

### 14.2 代码范围（tests-only；不造新中止码）

- `tests/ProbeWindowLayout.ps1`：只在单屏分支（`$displayCount -eq 1 -and $RoleCount -eq 2`）新增上述 960×540 计算；multi-screen 仍走原 `960+frame` 通用分支，仅追加只读字段名（`screenCount`、`displaySource`、`sideBySide`、`windowCount`、frame/work 字段）。
- 单屏几何在**开窗前**不成立（屏宽不足以放两列、屏高不足、frame 为零）时，沿用 runner 既有 fit 语义：`Selected test displays cannot fit all 960x540 windows including borders; no fallback from the selected display policy.`；不再新造 `INVALID(layout-preflight:*)`。
- 开窗后布局不达标时，沿用 runner 既有 `WINDOW_OUTSIDE_TEST_CELL <role>`；**如实记录「布局失败发生在开窗之后」**，该窗判**窗口作废**（receipt 写 `code=WINDOW_OUTSIDE_TEST_CELL`、`failure=WINDOW_OUTSIDE_TEST_CELL <role>` 与原因），不把它写成产品 FAIL/PASS。runner 内部 `done.txt="PASS real play"`、`result.json status` 只是 harness 握手，可原样引用，永远不得作为产品验收证据（红线⑤）。
- `tests/run_real_play_probe.ps1`：仅当 `$windowGrid.sideBySide` 为真时调用 `Wait-ProbeWindowLayout`；写 `window-layout-preflight.json` 与 `window-layout-summary.json`，并把每窗 `window-layout.json` 扩为含 `hwnd`、`clientWidth/clientHeight`、`clientIs960x540`、`layoutPreflight=true`、`productAcceptance=false`、`ticketAcceptance=false`。
- 收据的 `overlap` 为**实算**：对每对窗口用 `A.left < B.right && B.left < A.right && A.top < B.bottom && B.top < A.bottom`，来源为 `Get-ProbeWindowState` 的 `GetWindowRect`；写入 `overlapDerived=true`、`overlapFormula`、`overlapSource`，并在离线测试中断言正例 `overlap=false`、重叠负例 `overlap=true`。`allOnScreen` 判据为**实际显示器工作区**（本机 (0,0)-(3840,2160)），同样写 `allOnScreenDerived=true`、公式和来源。
- **行尾归一化（minos 记录项 d）**：该布局补丁 `git diff -w` 为 150/6、非 `-w` 为 245/101，其中 95 行为纯行尾变化（base CRLF+LF 混合、新文件纯 LF）。功能无害，但本补丁明确标注**含行尾归一化**，不要按非 `-w` 的 101 行删除反查行为。

### 14.3 离线门读数（2026-10-25，本 lane）

- 布局测试：`pwsh -NoProfile -File tests/test_probe_window_layout.ps1` → `PASS window-layout checks=58; no windows launched or moved`；本机只读枚举行：`ACTUAL SCREENS=1 displayCount=1 layout=single device=\\.\DISPLAY1 cell=982x596 client=960x540`。这是离线选择器+本机枚举，不是原生窗口收据。
- 负控原始行：
  - `NEGATIVE displays=null -> layout=single sideBySide=True screenCount=0 (3/3, no StrictMode error)`
  - `NEGATIVE two-window-overlap -> overlap=True code=WINDOW_OUTSIDE_TEST_CELL`
  - 额外 pre-launch fit 负例：`NEGATIVE single-screen-too-narrow -> Selected test displays cannot fit all 960x540 windows including borders`
- 五夹具 `-CompileOnly` 回归（每个 `EXIT=0`、`STATUS=COMPILE_OK`、`cscExit=0`、`sources=133`、`fixtureIncluded=True`）：`gorgun`、`ammoconda`、`beholster`、`bulletking`、`gull`；原始行均为 `COMPILE_ONLY_SOURCES=133` / `COMPILE_ONLY_FIXTURE_INCLUDED=True`。
- 共用离线路线门：`tests/test_boss_route_plan.ps1` → `SUMMARY pass=19 fail=0`（pin/seed 轮次；原 16 项布局轮次见 14.3 历史）。
- gorgun 共享层离线 compliance：`tests/test_boss_presentation_fixture.ps1 -Root <gate>` → `status=FAIL`、`checks=27`、`failures=@('unchanged-attack:BossFixtureKillBoss','unchanged-attack:BossFixtureObserveClientFight')`。这是 issue85 §12.6 已登记、84ee874 同样存在的**基线红**（27 项固定 2 项）；本补丁代码只动三个布局 tests 文件（另加本文档），不触碰 `RealPlayBossPresentationFixture.cs` / `RealPlayBossPresentationGorgun.cs` / gorgun 夹具，故不新增失败，也不把它伪装成绿。
- multi-screen 未变物证：在 84ee874 的 base `ProbeWindowLayout.ps1` 与本补丁上，对同一组 synthetic primary+portrait 显示器跑 RoleCount=1..4 及 `-PrimaryDisplay` 共 8 个 case，共同字段（device/primary/cellWidth/cellHeight/clientWidth/clientHeight/columns/rows/originX/originY）逐项相同：`MULTI-SCREEN-BASE-VS-CURRENT cases=8 identicalCommonFields=True`。新增的 `displayCount` 等只是附加只读字段。

### 14.4 原生段（下一张真实票窗首段，不由本 lane 执行）

- 按 Lead 纪律，本 lane **不启动 EtG**；真正原生部分并入下一张真实票窗（首推 `GO-85-M3`）作收据第一段：开窗后立刻取每窗 `HWND`、`GetWindowRect`、`GetClientRect`、client 是否 960×540、`overlap`、`allOnScreen`，然后才继续票流程。收据必须带 `layoutPreflight` / `productAcceptance` / `ticketAcceptance`（默认 false）、`SCREENS`、`layout=single`、`sideBySide`、`columns=2`、`cellWidth/cellHeight`。本 lane 不写原生结论。

### 14.5 红线⑤与清理

- 红线⑤只约束 prometheus 自己交付的收据；runner 的 `done.txt="PASS real play"`、`result.json status=PASS/FAIL` 是 harness 握手，可原样引用，**永远不得作为产品验收证据**。
- 本轮已删除本 lane 产生的所有原生窗口目录/日志（含作废的 gorgun 跑动收据）；本 lane 最终 `Get-Process EtG` 计数为 0，未再启动任何游戏进程。

### 14.6 基线

- `base=84ee8745ff6af6dc2d8a2b2f601451a9f2c239da`（epoch 19）；本补丁提交后冻结，不 amend。

### 14.7 行尾归一化说明（minos 记录项 d）

- 上一版布局补丁（patchHash `86796940`）的 `git diff -w` 为 **150/6**，非 `-w` 为 **245/101**：其中 **95 行是纯行尾变化**（base 该文件 CRLF+LF 混合，新文件纯 LF）。功能无害，但本 PREREG 明确记一句：**该布局补丁包含行尾归一化**，不要按非 `-w` 的 101 行删除去反查“删了什么行为”。本轮 pin 补丁再次触及这两个脚本：`ProbeWindowLayout.ps1` 为 36/24（-w 33/21，3/3 行尾差异）、`run_real_play_probe.ps1` 为 25/3（-w 25/3，无行尾差异）；同样按含行尾归一化记录。

## 15. pinBossRoom / seed（#86，离线实现；原生段并入 GO-85-M3b）

### 15.1 基线与范围

- 本轮分支基于当时 `main` = `b7ee4efa8e4989ef7e9ebec38c04c85910c076c8`；交付前已 rebase 到当前 `main` = `69bcc85abcaf588f54cb05083f6b56a875ce2f55`。只改 tests/fixtures/docs，不写 `src/`。
- `pinBossRoom` 是**共享夹具 opt-in**，默认 **false**；打开的夹具在目标层生成窗口内每帧 `Arm`，目标层 ready 后 `Clear` + `AuditFloor`，然后再走原有 Gather/门/进门流程。
- pin 只决定“选哪一间房”，不改血量、弹幕、伤害、碰撞、相机或表现判据；gorgun 已验收夹具不 pin、不改其行为。

### 15.2 代码落点

- `tests/RealPlayBossRoomEntry.cs`：新增 `SelectBossRoom`（Resolve 的薄封装）与 `Clear`。
- `tests/RealPlayBossPresentationFixture.cs`：新增 `BossFixtureResolvePin` / `BossFixtureArmPin` / `BossFixtureFinishPin`；`BossFixtureWait` 与 descend 的等待循环逐帧 `Arm`；目标层 ready 后 `Clear` + `AuditFloor`，要求生成房 `roomName`、`bossGuid`、`placed>0` 三者同时成立。
- 目标层 tileset 由 `GameManager.GetNextTileset` 与 `GetTargetLevelIndexFromSavedTileset` 的原生正常层链解析，**不硬编码 1–4**；解析不出才 `INVALID(fixture:pin-unsupported-floor)`。
- 失败码：`INVALID(fixture:pin-resolve-failed)`（带 Resolve 的 how）、`INVALID(fixture:pin-audit-failed)`（带生成/钉住房名、guid、placed、fp、how）。`armWrites<=0` 或 AuditFloor 未跑一律失败，不允许“房间碰巧对”假绿。
- `tests/fixtures/boss-presentation-template/new_fixture.ps1` 增 `-Seed` / `-PinBossRoom`，生成 `fixture.json` 的 `seed` / `pinBossRoom`；template 与 Ammoconda wrapper 把 seed/pin 传给 runner；Ammoconda 夹具为 `seed=892748981, pinBossRoom=true`。

### 15.3 seed 语义与表

- 已确认基线只有：`floor 2 + seed 892748981 -> MeduziRoom01`（#84 原生窗；默认 seed 恰好出 Gorgun）。**没有**为 Bashellisk 猜 seed；Bashellisk 由 pin 保证。
- `pin=false`：`expectedRoom` 必须等于 seed+floor 推导值；否则 runner 在**编译/开窗前**（`Get-BossRoutePlan`）报 `INVALID(fixture:seed-baseline-diverged)`。未知 seed/floor 同样 fail-closed。
- `pin=true`：只记录 `seedBaseline=matches|diverged|unknown`，不阻断；最终判据是 `AuditFloor` 的 roomName+guid+placed。Ammoconda 用默认 seed 时 `seedBaseline=diverged` 是预期读数，不是失败。
- `seed` 只作复现/交叉核对；不得为了门变绿伪造 seed 表或把 seed 当 pin。

### 15.4 离线读数（本 lane，2026-10-25）

- 交付 HEAD：以交付报告的冻结 40 位值为准；diffHash 以 `git diff --binary $(git merge-base main HEAD)..HEAD -- src tests` 为准（tests 15 文件，61,121 B）。
- `tests/test_boss_route_plan.ps1`：**19/19 PASS**（含 `positive-seed-baseline-match`、`negative-seed-baseline-diverged`、`positive-pin-overrides-seed-baseline`）。
- `tests/test_probe_window_layout.ps1`：**58/58 PASS**（含 grid-null → bounds=null、allOnScreen=unknown、passed=False，绝不伪造 2560x1440）。
- `tests/test_analysis_missing_fields.ps1`：**4/4 PASS**（缺 `over50Ms` 显式 `<missing:over50Ms>`，不抛异常）。
- 五夹具 `-CompileOnly`：gorgun / ammoconda / beholster / bulletking / gull 均 `COMPILE_OK`、`cscExit=0`、`sources=133`；Ammoconda 带 pin + seed 也 `COMPILE_OK`。
- `tests/test_boss_pin_offline.ps1`：**10/10 PASS**（编译、Arm(null) 零写、pin 失败码/零写守卫/原生层链源码断言、gorgun 旧收据 pin=false 三字段、边界串保留）。

### 15.5 负控口径（必须分清两栏）

**离线源码级断言（3 条）**：
1. `pin=false` + 错 `expectedRoom` → `INVALID(fixture:seed-baseline-diverged)`，由 route gate 在开窗前拒绝。
2. `pin=true` + Resolve 失败 → `INVALID(fixture:pin-resolve-failed)`；`test_boss_pin_offline.ps1` 检查共享代码路径与 Resolve 失败码，**不是原生执行**（C# 调 `SelectBossRoom` 会触发 Unity ECall）。
3. `pin=true` + `armWrites<=0` 或 AuditFloor 未跑 → `INVALID(fixture:pin-audit-failed)`；同上为源码级断言。

**原生收据断言（M3b 产出，不在本 lane 开窗）**：
- Ammoconda / floor2 / seed=892748981 / pin=true / expectedRoom=BashelliskRoom01 ⇒ 收据必须 `pinUsed=true`、`armWrites>0`、`AuditFloor` 的 roomName=BashelliskRoom01、bossGuid 匹配、placed>0。
- 若 pin 未生效（仍出 MeduziRoom01 或 `pin-*` 码），该窗作废，原样交 `pin.resolve.how` / `armWrites` / AuditFloor 读数；不写产品 PASS。

### 15.5.1 M3b 实测：pin 成功、wrapper 误判（本 lane 修复）

- M3b 收据（外部 gate `etgm-85-m3b/build/native-85-m3b-20261025-044727/wrapper-result.json`）：A/B 都是 `pinUsed=true`、`pinAuditMatched=true`、`roomName=BashelliskRoom01`、`placed=1`（armWrites A=498 / B=1145），但旧 wrapper 因 `template/run.ps1:96` 的 `pinUsed -ne $false` 判 `transportPassed=False`，status=`INCOMPLETE(native-transport-or-runner)`。
- 修复：template 与 ammoconda wrapper 都改为 `pinUsed -ne [bool]$config.pinBossRoom`（期望 vs 实际）；同时补上 FullSerializer 把第二份 `fourLines` 写成 `{"$ref":"1"}` 的 fallback，避免修完 pin 仍被 fourLines 判 false。
- `go_precheck -Argv` 现按 config 追加 `-Seed`（仅 seed>0）与 `-BossPresentationFixturePinBossRoom`（仅 pin=true）；template/ammoconda wrapper 均声明对应参数。
- 离线正控：`tests/test_template_pin_generation.ps1 -M3bResult <上面的收据>` → `status=PASS checks=13 failures=[]`，其中 `m3b-pin-window-transport-fixed=True`；该收据只是离线复算，不是新产品验收。
- 负控：同一门把 template 的 `pinUsed` 判定临时改回 `-ne $false`，生成器抛 `TEMPLATE_PIN_ARGV_INVALID`（门红）；另把 `$precheckArgv += '-BossPresentationFixturePinBossRoom'` 删掉，同样门红。两次都在临时 copy 上执行，未改交付模板。

### 15.6 gorgun pin=false 既有字段值不变证据（新增只读键另计）

- 旧 #84 原生收据 `tests/fixtures/boss-presentation-gorgun-room/evidence/native-template-01/wrapper-result.json`：A 端 `transport.pinUsed=false`、`armWrites=0`、`priorFloorSelectedBossRoomTouched=false`；当前共享层 pin=false 时分别由 `BossFixturePinUsed`（false）、`BossFixturePinArmWrites`（0）、`BossFixturePinArmWrites > 0`（false）产出，表达式逐项对应。
- 边界字符串在 pin=false 时仍为原文 `tests-only real dedicated boss room; native elevator; no pin; no src change; no deployment`（条件分支保留）；新增字段只追加，不覆盖既有字段。
- gorgun 不传 `-etgm-boss-pin-room`，runner 不传 pin=true；`BossFixtureResolvePin` 第一行 `if (!BossFixturePinBossRoom) return true;`，后续 pin 代码全为 no-op。

### 15.7 清理与边界

- 本 lane 未启动 EtG；2026-10-25T05:45 外部 lane 有 EtG 进程 2 个（PID 3140/28532），本 lane 不管理、不终止。未创建原生窗口目录。
- 离线测试输出只写 `build/` 临时目录，报告后删除；不提交二进制、日志或缓存。
- 原生段由 prometheus 在 GO-85-M3b 一窗执行；本 lane 不自行开窗，不把离线 exit 0 当产品验收。

## 16. 共享 harness 能力（#85/#86，tests-only）

### 16.1 postKillHoldSeconds（默认 4，保持旧行为）

- `fixture.json` 可选 `postKillHoldSeconds`（1..120；缺省 4）。wrapper 校验后只在该字段存在时把 `BossPresentationFixturePostKillHoldSeconds` 传给 runner；runner 参数 `[ValidateRange(1,120)]`，只有非 4 才附 argv `-etgm-boss-post-kill-hold-seconds`。
- 共享夹具 `BossFixturePostKillHoldSeconds` 从 argv 读取，缺省返回 4；非法值在 `BossFixtureChecks` 明确 `INVALID(fixture:post-kill-hold-invalid)`。默认路径不改变任何既有字段。
- 负控：不写字段 ⇒ 不附 argv、C# 用 4（既有字段值不变；新增只读键另计）；`120` ⇒ fixture.json/wrapper 携带 120；`999` ⇒ wrapper 显式拒绝（ValidateRange/INVALID）。只接受整数秒：小数/非数字在 C# 解析为 -1，fail-closed。
- 批 1 只改必要文件；`new_fixture.ps1` 的 `-PostKillHoldSeconds` 生成器参数属批 2，未合入本批。

### 16.2 fixtureHealth 三字段

- `roomEntry` 顶层新增 `fixtureHealth`、`fixtureHealthRequested`、`fixtureHealthNoRefill`。driver 调用 `BossFixtureProvideFixtureHealth(...)` 后按 `"0.0"`/true/false 原样写；未调用时字段仍存在但为 `MISSING(fixtureHealth)`、`MISSING(fixtureHealthRequested)`、`MISSING(fixtureHealthNoRefill)`，不补 0/false。
- Ammoconda/Bashellisk driver 在观察器入口提供 `InstanceFixtureHealth / InstanceFixtureHealthNoRefill`；gorgun 等未调用的 driver 保留 MISSING（不改既有判据）。
- 关系：#316 是**帧级 instrument 采样**；本项只是**采集通道**，不冒充 #316。
- 负控：未调用 provider ⇒ 三字段 MISSING；调用 100/true ⇒ 原样进收据。批 1 用 `build/batch1-negative-controls.ps1` 跑 9/9（`BATCH1-NEGATIVE-CONTROLS checked=9 failed=[]`）；`tests/test_shared_fixture_capabilities.ps1` 属批 2。
- **C# 5 硬约束**：共享/模板 driver 必须 C# 5（runner `-langversion:5`）；模板 observer 首行与 README 的提醒属批 2。
- 已做（批 2 第一段）：`fixture.extraCompileSources[]`，详见 §19；route v3 与 observer 模板化/生成器新参数/test_shared 仍按排序留待后续。

## 17. 批 1 合入记录（固定基准，不用实时 main）

- 固定 base：`8cb31e3`（本 lane rebase 后冻结的当前 main；之后 main 再移动不重算）。
- 交付 HEAD：`55281f5b52228f456692cff4b60c5a6d6bd6f835`。
- patchHash：`b4fc8b738e2be0a1ae36792f4a3115bfb8a4c811c41c542962b18ae96204bea8`。
- 字节/文件：`28,411 B`，`7` 个 tests 路径（`git diff --binary 8cb31e3..55281f5 -- src tests`；固定基准，未用实时 main）。
- 门：五夹具 `-CompileOnly` 全绿（`COMPILE_OK`、`cscExit=0`、`sources=133`）；`test_boss_route_plan.ps1` `19/19`；`test_boss_pin_offline.ps1` `10/10`；批 1 负控 `BATCH1-NEGATIVE-CONTROLS checked=9 failed=[]`。
- **pin 修复**：template/ammoconda `pinUsed -ne [bool]$config.pinBossRoom`；pin=true M3b 离线复算 `m3b-pin-window-transport-fixed=True`；pin=false gorgun 旧收据 `pinUsed=false / armWrites=0 / boundary 原文` 的既有值不变。两个新负控：缺省 postKillHold 不附 argv/C# 4；fixtureHealth 三字段缺值 `MISSING(...)`。
- **口径更正（minos）**：不得说“逐字节/逐字段不变”。正确表述是「既有字段值不变 + 新增只读键 3 个 + argv ±1 对（仅提供非 4 值时）」。按此口径，gorgun 的旧值不变，但收据不是逐字节相同。
- 层/表/guid 一律以 `docs/current/boss-asset-table-20261025.md` + `BossFloorData`（pathId 5974075702160152746）为准，**不按 `BossTable_XX` 前缀推层**。

## 18. 收单形态自评（Lead 2026-10-25 政策）

- **P0/主判据真实原生读数**：本 lane **没有** Cannonbalrog 原生窗读数；只有离线编译、pin/模板/harness 与外部 M3b Ammoconda 收据。因此不满足「P0 全部真实原生 PASS」，不能按「通过关闭」收单。
- **UNCOVERED 归属**：唯一 `UNCOVERED(product-gap:client-boss-intro-gull-only)` 明确挂到 product-gap / #317（客机入场泛化）；不当作 PASS，也不以主机侧或 B 端 idle 替代。
- **INCOMPLETE 分类**：若后续窗出现 `INCOMPLETE(observe-only)` 属**相位未发生**；`INCOMPLETE(native-presentation-not-implemented)` 属**量具/实现缺陷**；`INCOMPLETE(native-transport-or-runner)` 属**载体/交通缺陷**；均不算通过。当前只有未开窗状态。
- **客机入场依赖**：本票 A 类 P0 的入场段依赖通用客机入场通道；#317 未落地前不可能满足「P0 全部真实原生 PASS」条件 1。正确形态是保持 open，记 `BLOCKED(product-gap:client-boss-intro-gull-only)`，等 #317 落地后再开窗；不得用窗次数替代判据。
- 本票当前不是「通过关闭」，也不是「退回修正」（没有产品失败读数），而是**卡住了（结构不可达：产品通道缺口；BLOCKED(product-gap:client-boss-intro-gull-only)）**，不宣称收单。

## 19. 批 2 第一段：fixture 额外编译源 + C# 5 模板提醒

- `fixture.extraCompileSources[]` 可选，缺省空 ⇒ 既有夹具仍编译 `sources=133`（gorgun 实跑）。
- 声明解析：fixture 相对或 repo 相对；必须存在、必须是 `.cs`、必须落在 repo 内；绝对路径/缺失/越界/非 `.cs` 均在开窗前显式失败（`INVALID(fixture:extra-compile-source-*)`）。
- 正控：临时 Ammoconda 派生夹具 + `ExtraCompileSource.cs` ⇒ `COMPILE_OK`、`cscExit=0`、`sources=134`；缺源 ⇒ `INVALID(fixture:extra-compile-source-missing:Missing.cs)`；绝对路径 ⇒ `INVALID(fixture:extra-compile-source-invalid)`。
- 模板 `observer.cs.txt` 首行已写死：`// C# 5 only: no out-var, no tuple, no string interpolation.`（#77 的 11 条 CS 坑）。
- 本段固定基准 `8e01993` → HEAD `a98f78d`：`2` 文件、`4,660 B`、sha256 `cf6d70612cda0901487bb187d0348e11ee45fc41c5c7756a470be5e6142fd14f`（`git diff --binary 8e01993..a98f78d -- tests`）。
- post-kill-hold 只接受整数秒；小数/非数字在 C# 解析为 `-1` 并 fail-closed。
- 口径：不得说「逐字节/逐字段不变」；正确说法是「既有字段值不变 + 新增只读键 3 个 + argv ±1 对」。

## 20. 基线红门台账与 gate-base 规则

- 台账：`docs/current/baseline-red-gates.md`，十列（门名/status/checks/gate-base/引入提交/绿为 commit/红期间依据/现状/真实路径跑过/redKind）；当前 55 行、9,491 B、sha256 `13a2647b66256ab4e30455045ea9c384ae722798160595f2ae1ea76d79e1bc48`；含 Pedestal 第 4 例（引入 `ee55a41`，绿 `e48cd1c; lane-local`）与 gull static-gate 第 5 例（`628f0520 → 6edfdf59`，introduced-then-fixed）。
- **硬规则**：任何 PASS 必须附 `gate-base=<commit>[; lane-local|main]`；写不出 gate-base 的 PASS 不可引用。lane-local 绿不等于 main 绿。
- #116 两门：`test_jammed_visual.ps1` / `test_boss_child_coverage.ps1` 在 `2538fe0; main` 修绿（checks 29 / 14）。
- Ammoconda `static-gate.ps1`：红基线 `00b9b31`（FAIL/44，唯一红项 `driver-compiles-offline`，4×CS0103 `BossFixtureProvideFixtureHealth`/`InstanceFixtureHealth*`），绿 `291b383; main`（PASS/46）；**红因是本 lane 批1 `55281f5` 的 stub 漂移，#85 是修复者**。
- 本轮干净 main e999d69 扫描另发现 pre-existing-red：`test_boss_presentation_fixture.ps1`（FAIL/27，2 个 unchanged-attack）、`test_boss_intro_minimap.ps1`（compile）、`test_boss_children_retirement.ps1`（compile）、`test_boss_statue_identity.ps1`（extraction）。未全量执行 476 个门；缺 `decompiled/`/game 布局的门标 `environment-unavailable`，不得当红门或绿门。
- 新红门必须当场登记，不得攒批；模板编写须知已同步。

## 21. 门脚本规范（Lead 全 lane 强制）

1. token 名精确描述断言范围：只覆盖某方法/分支的 token 必须带范围（如 `STATIC_RETIRE_NO_CATCH`，不能写 `STATIC_NO_CATCH`）；数量型写 `STATIC_STAGES=0,1,2,3,4,5,6`，不能写 `1..6`。
2. 每个布尔 token 必须有负控：把被断言对象改坏后 token 必须变假；做不到的 token 不准进 PASS 条件；只报告不判定不算断言。
3. 数量型 token 两边都有读数：文件级 `catch=2` 要列具体行号；`methods=4`/`files=4` 要能对上清单。
4. token 必须绑定 `throw`/非零退出，并与断言一一映射；结果 JSON 给 `assertions=[{token,kind,expect,source}]`。
5. 改名样板（#85 已执行）：`observer-default-incomplete → OBSERVER_FILE_NO_AUTO_PASS`、`wrapper-binds-fixture-floor → WRAPPER_RUN_PS1_BINDS_FIXTURE_FLOOR`、`driver-compiles-offline → DRIVER_SOURCES_COMPILE_CSC`、`observer-selfcheck → SELFCHECK_SCRIPT_EXIT0_STATUS_PASS`、`harness-api:<name> → HARNESS_API:<name>`。
6. 自查现有门：`test_template_pin_generation.ps1` 的布尔 token 有 `negative-pin-argv-gate-red` / `negative-old-pin-predicate-gate-red` 负控；`test_boss_pin_offline.ps1` 的 pin 失败码/零写有对应断言。未发现需改名的 token；后续新门按本规范执行。
7. **legacy token 名仍存在于 `gull`/`highpriest` 的 `static-gate.ps1`（如 `wrapper-binds-room-name`），待模板统一；本 lane 不跨写域修改。**

## 22. compile-only 预检与真实启动同参（RoutePlan）

- 缺陷：`ProbeBossRoutePlan.ps1:236-238` 在 `fixture.route.steps.Count > 1` 且无 `-RoutePlan` 时，会在建 `-Out` 之前抛 `INVALID(route-plan-missing)`；部分 wrapper 的 `$preflightArgs` 漏传。
- 修复（本 lane 写域）：模板 + `beholster`/`bulletking`/`dragun`/`gorgun` 的 `$preflightArgs` 均带 `RoutePlan = $arguments.RoutePlan`；共享门脚本未改。
- 负控（beholster，直接 runner 不带 `-RoutePlan`）：`EXIT=1`、含 `INVALID(route-plan-missing)`、`OUT_EXISTS=0`。
- 正控（不 `-LaunchGame`）：四个夹具 + 模板生成夹具均 `COMPILE_ONLY_SOURCES=133`、`COMPILE_OK_NOT_LAUNCHED`、`INVALID(route-plan-missing)` 计数 0。

## 23. conformance 负控原始输出

- 临时把 beholster 的 `SaveProtectionWaived` 改回旧写法，再跑 `tests/check-fixture-conformance.ps1`：
```text
beholster PASS PASS FAIL PASS PASS
EXIT=1
```
- 恢复 `$true` 后九行全 PASS；原始日志现场已清理，按本段文本留证。

## 24. RoutePlan 形态 C 的历史状态（防误修）

- `tests/check-fixture-conformance.ps1` 的 `ROUTE_PLAN_SHAPE_*` 中，**C 形态（纯 `route.json` 自动发现、无 `$RoutePlan` 参数）当前零实例**；advanced-dragun 已从 C 改为 B（显式优先 + route.json 回退）并 honor `-RoutePlan`。
- **C 仅作历史形态记录，不代表当前目标形态，也不得把任何 wrapper 修回「声明但不 honor」的 C 状态。** 当前 10 个 wrapper 的期望形态为 A（7 个）或 B（3 个：template/gull/advanced）；C 分支若将来重新启用，必须先证明显式 `-RoutePlan` 被实际 honor。
