# #94 资源丰富的鼠王 Resourceful Rat（一阶段）— a2 lane 定位与离线证据（2026-10-24）

- 票：#94；实例：`boss-presentation-rat`；测试：`boss-presentation/rat-phase-one`
- lane：hephaestus-94-a2；worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-94-a2`（分支 `wt/94-a2`）
- base：`7718bc9`（= origin/main；本 lane 起点。a1 证据在 `main:build/lane-94-a1/`，两段代码 `c0d013c`/`3edd1e3` 已合入）
- 状态：**入口/离线门就绪，等待 compile 槽与一窗 Motion 原生**；`productAcceptance=false`、`issueClosureEligible=false`
- 预算：本票只有一窗（首窗 INVALID 且属夹具缺陷可修一次，共两窗）。

## 1. 定位结论：a1 的共享登记缺了 C# admission 表（窗口必死的根因）

a1 的 `compile-receipt-94-a1.json` 与 evidence 文档声称「fixture arena 白名单追加 boss-presentation-rat」，但
`git show --stat 3edd1e3` 只有 `tests/RealPlayProbe.cs`（+6）与 `tests/run_real_play_probe.ps1`（+16/-4）两个文件；
**`tests/RealPlayProjectileInstanceArena.cs` 的 `ProjectileInstanceArenaPlan.Admissions` 里没有 rat**。

- runner 侧白名单已含 rat：`tests/run_real_play_probe.ps1:240/:253/:961/:1007`（所以离线 CLI 校验能过）；
- 运行时 C# 表没有 rat：`tests/RealPlayProjectileInstanceArena.cs:527-627`（a1 起点 `Admissions`，无 `boss-presentation-rat`）；
- probe 启动边界 `tests/RealPlayProbe.cs:131-143`：`-etgm-projectile-arena true` 且 `AdmitsRequest(...)=false` ⇒ 写
  `instance-startup-failure.txt` 并 `Environment.Exit(86)`。窗口会在 <10 秒内以 `EXIT_CODE A: 86` 判 INVALID，
  一帧夹具数据都拿不到——这正是本票「有夹具、零数据」的第二层原因。
- 修法（W-SHARED）：只加 const + `Admission(Default)`。补丁 `build/lane-94-a2/w-shared-94-a2.patch`
  （2079 B / 25 行，sha256 `7E1A7ACD85BF87BC04DE14CB79D086A2FBED5BF1499C9AEF4A6AAB8888DABA4B`，`git apply --check` 对 b966a93 通过）；
  已由 sisyphus 以 **`7718bc9`** 落 main（`tests/RealPlayProjectileInstanceArena.cs` +7 行：const 在 :168、Admission 在 :624）。
- 防回归：新 wrapper 的 `-ValidateOnly` 在树里缺 const 或缺 Admission 行时直接
  `INVALID(shared:arena-admission-missing)`，GO 漏不过去。

## 2. a2 交付文件

| 文件 | 作用 | 本 lane 变更 |
| --- | --- | --- |
| `tests/test_boss_presentation_rat_native.ps1` | 原生 wrapper：身份绑定 + 布局预演 + 三旗委派 + runner 调用 + analyzer 复算 | 新增 |
| `tests/analyze_rat_receipts.py` | 离线复算器：`--self-test`/`--offline`/`--run`，新增 `--expect-observation` | 空见证 FI-015、轴校验、+2 自测控制 |
| `tests/RealPlayBossPresentationRatChecks.cs` | 窗口/case/收据/评估 | `okBasis` 字段；pitfall/frames 空见证改 UNOBSERVED |
| `tests/RealPlayBossPresentationRatCase.cs` | 夹具主体 | 不改 |
| 共享三文件 | RealPlayProbe.cs / RealPlayProjectileInstanceArena.cs / run_real_play_probe.ps1 | 只登记（前者已合入）；arena 由 `7718bc9` 补齐 |

## 3. wrapper 参数与 GO 口径（一窗一轴）

- `-ProductPath`（必填）、`-Out`（必填，绝对、build 子目录、全新）、`-Cases`（默认 `dialogue,burrow`；
  只允许 `dialogue|burrow|mech-transition`）、`-Seconds 180`、`-Observation Motion`、`-TimeoutSeconds 900`、
  `-BudgetSeconds 1200`、`-CompileOnly`、`-ValidateOnly`。
- 产品窗 wrapper 对 runner 逐字发 `-LaunchGame -UserAuthorizedLive -SaveProtectionWaived`；runner 写
  `<out>/live-authorization.json`（`nativeIsolationVerified=false`、`saveProtectionWaived=true`），wrapper 原样保留，
  **豁免 ≠ 隔离成立**。
- 收据布局 canonical direct：`<out>/<role>/projectile-instance.json`、`<out>/<role>/receipts/cycle-1/<case>.json`；
  analyzer `resolve_role_dir` direct 优先、legacy `native/<role>` 仅兜底（wrapper 会把 fallback 记进 `nativeFallback`）。
- 本窗建议 case = `dialogue,burrow`（a1 的 W1）。`mech-transition` 的 `MetalGearRatIntroDoer.Init` 是 harness 前置，
  同窗失败会让整窗 `harnessFailed` → INVALID，一窗预算下不绑；该轴按 UNCOVERED 记录。

## 4. 离线门（本 lane 已跑）

| 门 | 命令 | 结果 |
| --- | --- | --- |
| wrapper PS-AST | `pwsh -NoProfile -File build/lane-94-a2/_ast.ps1 -Path tests/test_boss_presentation_rat_native.ps1` | `AST errors=0 tokens=3629` |
| analyzer 自测 | `python tests/analyze_rat_receipts.py --self-test` | `controls=8 ok=True`（pass / fail-dialogue / fail-burrow / fail-transition / missing-case→INVALID / client-zero-is-evidence→PASS / empty-witness-performance→INVALID / pitfall-unobserved→INVALID） |
| analyzer 契约 | `python tests/analyze_rat_receipts.py --offline` | `RAT-OFFLINE problems=0` |
| wrapper ValidateOnly | `pwsh -NoProfile -File tests/test_boss_presentation_rat_native.ps1 -ValidateOnly -ProductPath <cand> -Out build/lane-94-a2/validate-scratch/windowX -Cases dialogue,burrow` | exit 0，`VALIDATION_OK`；只写 `%TEMP%\\rat-validate-<guid>.json`，**Out 未创建**（OUT_CREATED=no）；布局预演 runnerDirect/analyzerDirect/analyzerNativeFallback/driverWritesRoleOutput/probeOutputIsRoleDir 全 true |
| compile-only | 待 compile 槽（全新 out，不带 `-LaunchGame`） | 待跑 |
| go_precheck | 待 lane 提交后按 `tools/go_precheck.ps1`（三旗 / case 范围 / out 新鲜 / 候选 sha / patchHash+FileSha / 布局 direct） | 待跑 |

wrapper sha256（提交后以 CR 的 FileShaMap 为准）：`16A8E5F3BE1AFEDAC20B7D0E817DC446EF96F8E47D7023E1D20A78E2C7098D09`。

## 5. 五项快判（本 fixture 的口径）

1. **0 是合法 id**：副本 id 只用 `-1` 作 sentinel（`RealPlayBossPresentationRatCase.cs:642/:648-658`），没有 `!=0`/`>0` 身份判空；
   wrapper 静态守卫把 `id > 0`/`id != 0` 回归列为 INVALID（`fixtureGuard.id0SentinelOk`）。
2. **writeRead 式样**：本夹具是 checks/cases 二元组（没有 frames/groups 量）：
   `ok=(checksRead==checksWritten)&&(casesRead==casesWritten)&&checksWritten>0&&casesWritten>0`
   （`RealPlayBossPresentationRatChecks.cs:839-840`，case 收据 `:915` 为 `ok=(checksRead==checksWritten)&&((checksWritten>0)||(!selected))`）；
   **`okBasis` 已补**（summary/case 各一处），公式与字段均未放宽/未删。
3. **空见证 FI-015**：客机 0/空本来只作 UNCOVERED 证据（analyzer 自测 `client-zero-is-evidence` PASS）；
   本轮把两类「权威端也为 0/缺失」的见证改成 UNOBSERVED/INCOMPLETE：pitfall 4x4 扫描 `-1` sentinel
   （driver 记 `RatUnobserved`，analyzer 归 INVALID）与 frames=0（同）；**不再误判 FAIL_NATIVE**。
4. **聚合由 failed**：driver `total==0→INVALID(incomplete)`、`failed==0→NATIVE_OBSERVED_REVIEW_REQUIRED`、否则 FAIL_NATIVE
   （`RealPlayBossPresentationRatChecks.cs:696-698/:895-897`）；wrapper 只看 analyzer exit（0/1/2），`runnerExit` 强制 `[int]`，
   status 里出现 DIAG 直接 throw。
5. **ValidateOnly 不污染 Out**：只写系统 temp，实测两次 `OUT_CREATED=no`。

## 6. 预算与收口（窗口后填）

- 一窗（Motion，`dialogue,burrow`，候选 sha `4B41B945E5175ACB078C41668A60F15AAC89FE8BB87C8788DA9E2B1A32481001`，4,365,824 B）；
  由 prometheus 执行，本 lane 不启动游戏、不编译产品 DLL。
- 若首窗 INVALID 且属夹具缺陷：允许修一次再跑一窗；两窗都拿不到数据 ⇒ 按「卡住了」收口，写缺陷清单 + file:line + 收据 sha。
- 收窗后只读复核 `<out>/<role>/projectile-instance.json` 的 `writeReadBack`/`binding`/`replica.*` 与 analyzer 原文，
  按四行口径（机器层 / 产品层 / 性能轴 / 部署）写进本文件并交 sisyphus 裁定。

## 7. 边界

不改 `src/`、不改产品/夹具语义、不生成合成弹/演出、不部署正式插件、不提交凭据；共享文件只交 W-SHARED patch（已由 `7718bc9` 落地）。
