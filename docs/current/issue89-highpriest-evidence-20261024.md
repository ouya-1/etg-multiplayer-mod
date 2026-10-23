# #89 大祭司 High Priest：证据回执（native_status=not_run，待原生窗口回填）

- lane：hephaestus-89-a1 | worktree：`<game>/etgm-89-a1` | 分支 `wt/89-a1` | src epoch=1
- 测试 ID：`boss-presentation/high-priest-normal` | 实例：`boss-presentation-highpriest`
- 段2 追加修正（同属本 lane）：`entry.introCompleted` 别名（分析器读该键）、head/amulet 晚解析（prefab 的 head 动画器可能晚于 Awake 赋值）。
- 定位第一判：**无 src 实现缺口**（0xAD 头部/项链镜像与 0xB8 黑房通道均已存在）⇒ 本 lane 为 tests-only，src 零改动。
- 产品验收：`productAcceptance=false`；`issueClosureEligible=false`。本文件所有行都是证据位，不是通过。

## 1. 身份

| 项 | 值 |
|---|---|
| 计划 | docs/current/issue89-highpriest-plan-20261024.md（blob sha256 `484ebaea125393b5b0cc48665a86b4d459e95e1a8e4ab070ef26922127086745` / 19046 B / 156 行） |
| 驱动 | tests/RealPlayBossPresentationHighpriest.cs（1958 行；第二段含三处健壮性修正：`entry.introCompleted` 别名、head/amulet 晚解析、收据写读往返自检） |
| 分析器 | tests/analyze_highpriest.py（含 `--expect-observation`，防 #84 的 Performance→Motion 事故） |
| 实例记录 | tests/projectile-instances/boss-presentation-highpriest.json |
| 夹具 | tests/fixtures/boss-presentation/highpriest/case.json + receipt.schema.json |
| wrapper | tests/test_boss_presentation_highpriest_native.ps1（168 行；身份绑定 / Repeats / CompileOnly / ValidateOnly / analyzer；授权委派给 runner） |
| 第一段提交 | `816c0c9`（已 ff 合并；patchHash `7565d911dd62cdb177ab988210abe95fd70b41f8e7239c835f4ddc9c9c423982` / 160072 B，base `6bb6385`） |
| 第二段（登记） | 待 W-SHARED-12：patch `5bf5ef34ffbb0df54aac2503ee60efab3c9fc359bd32bd9e240915254e5c8cb1` / 98 行 / 20015 B（base `329ac58`，10 处插入，apply-check=0） |
| 候选 DLL | `multiplayer_mod/build/EtgMultiplayerMod.dll`，sha256 `3A77179CF7A4192F73569C079C9C7E7E06D570AC9E9247BF81DE9D1EB5FB97A0` / 4365824 B（运行时窗口冻结值待回填） |

## 2. 离线门（已执行；原生门未跑）

| 门 | 命令 | 结果 |
|---|---|---|
| 真实 runner compile-only | 本 lane worktree 临时 apply 登记 patch → `test_boss_presentation_highpriest_native.ps1 -CompileOnly`（不带 -LaunchGame）→ `git checkout --` 还原 | **PASS**：`COMPILE-ONLY NOT-LAUNCHED`，RealPlayProbe.dll **4669952 B**，sha256 `caf2c082fc9d0a1b0b0549b69b31b73b387b1b57518297ac4640551d942b0dc2`（base `329ac58`） |
| 编译期失败（已修） | 首次 compile-only | `RealPlayBossPresentationHighpriest.cs(750,54): error CS0103 当前上下文中不存在名称 ActiveEnemyType` → 该枚举是 `RoomHandler.ActiveEnemyType`（嵌套），已修 |
| python 语法 | `python -m py_compile tests/analyze_highpriest.py` | 0 |
| 夹具/实例记录契约 | JSON 解析 + 断言（schema/issue_id/native_entry.script/wrapper/test_id 交叉一致） | 0 |
| 分析器正负控 | 合成 A/B 收据：PASS 形状 → 期望 0；B 端 measurement=Performance（A=Motion）→ 期望 1 | **PASS**：`PASS_OFFLINE` exit 0 / `FAIL_NATIVE(measurement-mismatch)` exit 1 |
| 收据写读往返自检 | 驱动写 `projectile-instance.json` → 用同进程 FullSerializer 解析回来 → 逐列表比对 written/read 计数并落进收据 `readback`（A 侧要求 checks/darkness.callRows/head.spriteIds/amulet.spriteIds 全部非空且相等；不等 ⇒ `harnessFailed=true` ⇒ `FAIL_HARNESS`，绝不静默通过） | 实现于 tests/RealPlayBossPresentationHighpriest.cs（`BossPresentationHighpriestVerifyReceiptReadback`） |
| wrapper 授权委派 | 补齐三旗（`LaunchGame` + `UserAuthorizedLive` + `SaveProtectionWaived`），形状同 tests/test_bossintro_gull_native.ps1:242-244；缺旗时 fail-closed 抛错（不落到 `NATIVE_STORAGE_ISOLATION_UNVERIFIED`）；`-ValidateOnly` 输出 `authorizationDelegated=true`；授权判据仍由 runner 的 `Assert-ProbeLaunchMode` 执行 | 静态解析 `PS-PARSE-OK`；compile-only 与原生由后续窗口复核 |
| wrapper 语法/绑定 | PowerShell AST 解析 + `-ValidateOnly` 实跑 | PASS：`PS-PARSE-OK`，`VALIDATED_NOT_RUN` / `authorizationDelegated=true` / exit 0。**注意**：`Split-Path -LiteralPath … -Parent` 是非法组合（Split-Path 两参数分属互斥参数集，运行期报 AmbiguousParameterSet），已改为 `[IO.Path]::GetDirectoryName` |

## 3. 验收映射（票面 → 收据字段）

| 票面要求 | 证据字段（receipt） | 判据 |
|---|---|---|
| 头部与项链分别记录 | `head` 与 `amulet` 两块（`present`/`sprite`/`collection`/`clips`/`spriteIds`/`rows`），B 端 `children.head` / `children.amulet` 各自帧集合 | 两块都存在、各自 `spriteIds` ≥2、B 的帧集合 ⊆ A 的集合、稳定路径 `$etgm-high-priest/head/` 与 `$etgm-high-priest/amulet/` 都要出现 |
| 黑房：战斗进入 | `darkness.combatEnterFrame` | ≥0 且最早 |
| 黑房：转阶段进出 | `darkness.phaseExitFrame` / `phaseEnterFrame` | 两个独立时刻，`phaseExit < phaseEnter` |
| 黑房：清房黑暗复原 | `darkness.clearRestoreFrame` + `preDeathEndFrame` | 最晚；`preDeathEndFrame` 必须由原生 `OnActorPreDeath` 路径产生（若走了兜底则记 `clearRestoreForced=true` 且判据失败） |
| 四时刻不合并 | 四个 frame 值 | 四个都 ≥0 且严格递增、互不相等 |
| 消失/返回=攻击子状态 | `mergo.attackSubState` + `renderersOffFrame`/`renderersOnFrame` + `introViolationFrames` | 同一次攻击内向消失并返回、`introViolationFrames=0`、`introReplayedOnVanish=false` |
| 「黑房恢复已存在」≠ 整演出通过 | `checks`/结论分组 + `uncovered` | 只有全部组通过且无 unobserved 才 PASS；`UNCOVERED(product-gap:client-boss-intro-gull-only)` 永不计入通过 |
| 客机一致 | B 端 `replica`/`children`/`roomState` + 交叉校验 | B 看到复制体、头部/项链路径、黑房进入与复原；A/B `measurement` 一致（`--expect-observation`） |

## 4. 原生窗口（未跑；prometheus 执行）

- 2 GO = 2 窗：Motion 与 Performance 各一窗，每窗 `-Repeats 3` 独立周期。
- argv：`-ProjectileInstance boss-presentation-highpriest -ProjectileInstanceArena true -ProjectileSeconds 90 -CameraView room -ProjectileObservation <Motion|Performance> -TimeoutSeconds 600`。
- 收据：`cycle-<n>/native/<role>/projectile-instance.json`；分析器：`python tests/analyze_highpriest.py <outRoot> --expect-observation <Motion|Performance> --csv ... --json ...`。
- 期望 wall clock：3–6 min/窗。

## 5. 跑完后必须回填的行（不要预先打勾）

- `native_status`：not_run → PASS_NATIVE / FAIL_NATIVE / INVALID(分类)（两窗分别记）。
- 每周期 A/B 收据 SHA256、分析器 json 的 `checks/failed/incomplete`、实际 argv、运行时候选 DLL SHA256。
- 未覆盖行（收据与本文一致）：`UNCOVERED(product-gap:client-boss-intro-gull-only)`、`UNCOVERED(client-cleared-room-reconcile-not-attributed)`、`UNCOVERED(arena-trigger-route)`、`UNCOVERED(native-audio)`、`UNCOVERED(challenge-variant #119)`、`UNCOVERED(player-death)`。
- 明确不做：票面评论/标签、关闭 Issue、产品验收结论、改 src。

## 6. 清理

- 本 lane 收尾：删除 worktree `etgm-89-a1` 与分支 `wt/89-a1`，删除 `build/lane-89-a1/` 全部临时物（含 compile-1/2/3、analyzer-selftest、selftest、commit-ready、shared patch 备份）；不删除 `build/native-*`（属 prometheus 窗口产物）。
