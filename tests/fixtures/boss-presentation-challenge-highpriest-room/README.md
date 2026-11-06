# Boss 专属房测试夹具模板

每个 Boss 复制生成一份专属目录，并以同一个名称登记 Issue、配置、观察器、日志和回执。

- 目录：`tests/fixtures/boss-presentation-<boss>-room/`
- `test_id` / 实例选择器：`boss-presentation-<boss>-room`
- 专属观察器：`RealPlayBossPresentation<BossType>.cs`
- wrapper：`run.ps1`
- 回执：`boss-presentation-challenge-highpriest-room.json`、`boss-presentation-challenge-highpriest-room.trace.log`、`A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`；不使用 `floor-progression.json`。

生成示例（替换实际 GUID 与原生房间名，不照抄另一 Boss 的结果）：

```powershell
& .\tests\fixtures\boss-presentation-template\new_fixture.ps1 -BossSlug meduzi -Issue 84 -BossGuid <32位GUID> -TargetFloor 2 -ExpectedRoomName MeduziRoom01 -BossType Meduzi
& .\tests\fixtures\boss-presentation-meduzi-room\run.ps1 -ProductPath <候选DLL> -Out .\build\<新窗口> -LaunchGame
```

`-ObserveOnly` 仅延长表现采样，不提供产品验收。登记文件必须同步发布到对应 Issue；模板目录和 Gorgun 示例均不是另一个 Boss 的观察结果。

## pinBossRoom 与 seed（#86）

- `pinBossRoom` **默认 false**。打开后，共享夹具在目标层生成窗口内每帧调用 `RealPlayBossRoomEntry.Arm`，目标层 ready 后 `Clear` 并 `AuditFloor`，校验生成房 `roomName`、`bossGuid` 与 `placed>0`；`armWrites<=0` 或审计未跑一律 `INVALID(fixture:pin-audit-failed)`，不允许“房间碰巧对”假绿。
- `pinBossRoom` 只改变选中哪间 Boss 房，不改变血量、弹幕、伤害或表现；gorgun 已验收夹具保持 false，不重跑、不改边界串。
- 目标层由原生 `GameManager.GetNextTileset` / `GetTargetLevelIndexFromSavedTileset` 链解析，不硬编码 1–4；解析不出才 `INVALID(fixture:pin-unsupported-floor)`。房间解析失败 `INVALID(fixture:pin-resolve-failed)`。
- `seed` 仅用于**复现/交叉核对**，不是选 Boss 的保证。已确认表只有 `floor 2 + 892748981 -> MeduziRoom01`；`pin=false` 时 seed 与 expectedRoom 不符**开窗前** `INVALID(fixture:seed-baseline-diverged)`；`pin=true` 时只记 `seedBaseline=matches|diverged|unknown`，不阻断，最终判据是 AuditFloor 收据。
- 生成示例：`new_fixture.ps1 ... -Seed 892748981 -PinBossRoom`；wrapper 会把 seed/pin 传给 runner。未确认 seed 的夹具不要写 `seed`（或写 0），不要为了让门变绿伪造 seed 表。

共享模板目录不是测试用例，不注册到原生实例。交通固定为 #84 的原生电梯直达目标 Boss 层，不打普通小怪；角色攻击逻辑和原生伤害不变。专属观察器只增加该 Boss 的真实表现证据，不另写角色战斗。

## 门 PASS 声明与基线

- **禁止孤立写“门 PASS”**。任何报告必须写成 `门名 PASS；gate-base=<commit>[; lane-local|main]`；写不出 gate-base 的 PASS 一律不可引用。若该门近期曾红，同时列红 commit 与修复 commit。
- 新门先在干净 main 上跑一次，记录红/绿；红期间读数标 `pre-existing-red` / `baseline-red:<commit>`，不得当验收依据。lane-local 绿不自动等于 main 绿。
- 台账见 `docs/current/baseline-red-gates.md`；已知 `test_jammed_visual.ps1`、`test_boss_child_coverage.ps1` 已于 `2538fe0; main` 修绿，Ammoconda `static-gate.ps1` 在 `00b9b31` 上为 FAIL/44、`291b383; main` 起为 PASS/46。
- driver 必须 **C# 5**：禁止 `out var`、tuple、字符串插值（runner 使用 `-langversion:5`）。

### token 规范（模板强制）

- **token 名必须精确描述断言范围**：只覆盖方法/分支时写 `STATIC_RETIRE_NO_CATCH`，不能写 `STATIC_NO_CATCH`；数量型写 `STATIC_STAGES=0,1,2,3,4,5,6`，不能写 `1..6`。
- **反例**：`acceptIntact` 只报告不判定，不算断言；任何布尔 token 必须能被负控改坏为假，否则不得进 PASS 条件。
- **token 必须绑定 `throw`/非零退出**，并与断言一一映射；结果 JSON 给出 `assertions=[{token,kind,expect,source}]`，不能只有文字日志。
- 改名示例（#85 已在其夹具执行）：`observer-default-incomplete → OBSERVER_FILE_NO_AUTO_PASS`、`wrapper-binds-fixture-floor → WRAPPER_RUN_PS1_BINDS_FIXTURE_FLOOR`、`driver-compiles-offline → DRIVER_SOURCES_COMPILE_CSC`、`observer-selfcheck → SELFCHECK_SCRIPT_EXIT0_STATUS_PASS`、`harness-api:<name> → HARNESS_API:<name>`。
- **legacy token 名仍存在于 `gull`/`highpriest` 的 `static-gate.ps1`（如 `wrapper-binds-room-name`），待模板统一；本模板不跨写域修改它们。**
- **(c) 能结构化的别用长字面量**：例如 `wrapper-argv-matches-param` 不应断言 130 字符整串；应解析 `param()` 与 `-Argv` 两侧，再比较集合/顺序。重排、换引号不应误伤；长字面片段不得进入 PASS 条件。

