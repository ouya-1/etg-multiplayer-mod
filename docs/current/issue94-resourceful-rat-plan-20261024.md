# #94 资源丰富的鼠王 Resourceful Rat（一阶段）—— 七字段实现计划（2026-10-24）

- lane：hephaestus-94-a1 | attempt=a1 | src epoch=1（epoch_ack=1）
- worktree：`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-94-a1`（branch `wt/94-a1`，起点 5024d3f）
- baseCommit：交付时 main（建 worktree 时 5024d3f；sisyphus 报当前 75fb510 且在前进，交付前 rebase 到当时 main 重报六项）
- 票面：docs/current/boss-presentation-discovery-20261016.md:59、:1200-1227（`boss-presentation/rat-phase-one`，planned_not_implemented）；关闭条件按 :88-95「独立原生双端观察 + 实际负载性能」。
- 本轮 src 冻结：所有产品缺口只登记 `UNCOVERED(product-gap:…)` + file:line，不改 src。
- 本 lane 不跑原生（原生只有 prometheus）、不写票面、不提交 main、不碰 Gitea 凭据、不动共享三文件（第二段 W-SHARED 另出 patch）。

定位结论（详见 docs/current/issue94-resourceful-rat-locate-20261024.md）：**有实现缺口**——main 无 `boss-presentation-rat` 入口（0 命中），对白/钻地/机甲房衔接三轴客机侧均无产品通道（对白无 TextBox 通道；死亡当帧即从快照移除；房间接管无执行器；客机入场仅 Gull bit3）。

## 1. 允许路径

- `tests/RealPlayBossPresentationRat*.cs`
- `tests/analyze_rat*.py`
- `tests/fixtures/boss-presentation/rat/**`
- `tests/projectile-instances/boss-presentation-rat.json`
- `tests/test_boss_presentation_rat_native.ps1`（本计划不使用：与 #90 一致无 wrapper；路径保留不占用）
- `docs/current/issue94-*`
- 共享三文件（`tests/RealPlayProbe.cs`、`tests/RealPlayProjectileInstanceArena.cs`、`tests/run_real_play_probe.ps1`）**只出 patch、不提交**，等 sisyphus 给 W-SHARED 位次。

## 2. write_files（全部新增；不修改任何他人文件）

| 文件 | 作用 |
|---|---|
| `tests/RealPlayBossPresentationRatCase.cs` | 驱动：`public sealed partial class RealPlayProbe`；自包含静态状态与 3 个 case（dialogue/burrow/mech-transition）；A 端运行时发现/生成/驱动原生链，B 端只读产品副本表；plan/ready/kill 屏障；逐 (case, role) 收据 JSON + 每 role 汇总；采样帧耗时 p50/p95/p99/max |
| `tests/fixtures/boss-presentation/rat/catalog.json` | 三个 case、矩阵格映射、跨端不变式、UNCOVERED 清单、argv 面、receipt layout |
| `tests/fixtures/boss-presentation/rat/receipt.schema.json` | 收据字段/类型约束（与 driver 写出字段一一对应） |
| `tests/fixtures/boss-presentation/rat/selftest/{pass,fail-dialogue,fail-burrow,fail-transition,missing}/native/{A,B}/…` | analyzer `--self-test` 的正控 + 3 类负控 + 缺收据负控输入（内存合成，小文件） |
| `tests/analyze_rat_receipts.py` | 离线复算器：`--self-test`（正/负控）、`--offline`（实例记录/catalog/receipt schema 契约）、`--run <dir>`（原生后跨端复算，输出 tsv/json） |
| `tests/projectile-instances/boss-presentation-rat.json` | 实例记录：schema 1、issue_id=94、`native_entry.admitted=true`、runtime discovery、arena、argv、收据布局、uncovered、closure_requires |
| `docs/current/issue94-resourceful-rat-locate-20261024.md` | 定位（已写） |
| `docs/current/issue94-resourceful-rat-plan-20261024.md` | 本计划 |
| `docs/current/issue94-resourceful-rat-evidence-20261024.md` | 证据回执模板：argv 全量、离线门、`native_status=not_run`、UNCOVERED、清理 |

本地不提交：`build/lane-94-a1/w-shared-<位次>.patch`（共享登记 patch）与编译日志；自测后工作树还原共享三文件。

## 3. watch_files（只读）

- 共享：tests/RealPlayProbe.cs、tests/RealPlayProjectileInstanceArena.cs、tests/run_real_play_probe.ps1（W-SHARED）。
- 参考驱动（已合入 main）：tests/RealPlayBossPresentationKillpillars.cs（收据/屏障/case 结构）、tests/RealPlayBossPresentationMineflayer*.cs、tests/MetalGearRatLaserInstance.cs:1354-1437/:2090-2214（EnemyDatabase 发现 + `AIActor.Spawn` 写法）、tests/FourPlayerFoyerInteractionScenario.cs:57-117（原生输入提交）。
- 产品只读：src/EtgMultiplayerBosses.cs、src/EtgMultiplayerBossDeath.cs、src/EtgMultiplayerBossChildren.cs、src/EtgMultiplayerMod.cs、src/EtgMultiplayerEnemyVisuals.cs、src/EtgMultiplayerRooms.cs、src/EtgMultiplayerDungeonLayout.cs、src/EtgMultiplayerBossPresentationLifetime.cs、src/EtgMultiplayerDaggerReticles.cs。
- 反编译只读（本地 decompiled/，不提交）：ResourcefulRatIntroDoer.cs、ResourcefulRatDeathController.cs、ResourcefulRatBossRoomController.cs、ResourcefulRatController.cs、MetalGearRatIntroDoer.cs、SpecificIntroDoer.cs、GenericIntroDoer.cs、TextBoxManager.cs、StringTableManager.cs、HealthHaver.cs、RoomHandler.cs、PlayerController.cs、tk2dSpriteAnimator.cs、BraveInput.cs。
- 发现口径：docs/current/boss-presentation-discovery-20261016.md:1200-1227。

## 4. 验收映射（票面三轴 → 独立 case → 收据判据）

每个 case 独立选择、独立出收据、独立判定；未选中 case 写 `SKIPPED(not-selected)`，不伪造。

| case | 票面格 | 判据 |
|---|---|---|
| `dialogue`（对白） | N1 镜头/UI（B）+ N1 音效（A+R） | **A**：发现 prefab 上 `ResourcefulRatIntroDoer+GenericIntroDoer`；显式 `TriggerSequence` 后 `GameManager.IsBossIntro`/phase 推进；`TextBoxManager.HasTextBox(rat.transform)` 为真，读文本框 `textMesh.text`（非空、∈ 本票候选 `#RATFIGHTINTRO_*` 文本集合、父节点=rat transform、挂点≈pos+(2.25,7.5)）；原生输入 API 逐行推进后框被清、`SuppressSkipping` 复位、intro 收尾。**B**：`textboxCount`/文本实测（预期 0/空，作 product-gap 证据）；客机入场帧（0x70 phase/flags）与合成入场 BOSS-CLIENT-INTRO 记录。**UNCOVERED**：`product-gap:rat-intro-dialogue`、`product-gap:client-boss-intro-gull-only`、`cell:rat-dialogue-mouth-animation`（记录 intro animators 的 clip 名；原生无独立嘴型调用，见 locate §4） |
| `burrow`（钻地） | N3 身体（E+D）+ N3 附属（C+R） | **A**：`ResourcefulRatDeathController` 在位且 Start 后 `ManualDeathHandling/OverrideKillCamTime=5/TrackDuringDeath` 为真；真实 `ApplyDamage` 致死 → `OnPreDeath` 触发 → clip 轨迹含 `move→dodge→pitfall`（顺序/帧/时长）；`EnablePitfalls(true)` 后 4×4 格 `fallingPrevented` 由 true→false；`BossKillCam` 阶段倒计时 0.5；actor 销毁帧。**B**：副本移除帧（相对 A 死亡帧的延迟）、移除后无 move/dodge/pitfall clip 续播（product-gap 证据）。**UNCOVERED**：`product-gap:rat-burrow-death-show`、`fixture:grate-animation-not-authored`（arena 无 `rat_grate` 资源，grateAnimator 借用鼠王自己的 animator，只记录 clip 缺失） |
| `mech-transition`（机甲房衔接） | N3 镜头/UI（B+F）+ N5（B+F） | **A**：arena 内鼠王+机甲两具 actor；补 `ResourcefulRatBossRoomController` 后等 `LateStart`：`TargetPitfallRoom` 非空、`ForcePitfallForFliers` 真、`OnTargetPitfallRoom` 非空；真实伤害致死 → 调原生 `room.OnTargetPitfallRoom()` → `DoMetalGearPitfall` 的可观测前段（相机 `OverrideZoomScale≈0.66`+LockToRoom、`"lich transition"` 输入覆盖置/清、`Pixelator` 淡出、玩家 spinfall、机甲 `GenericIntroDoer` 触发/相位）。**B**：0x70 机甲入场帧、客机合成入场记录、副本表。**UNCOVERED**：`product-gap:rat-mech-room-transition`（真跨房/坑洞物理/客机房间接管/客机机甲镜头均不冒充）；`fixture:staged-same-room`（两具 actor 同房静态接线，不记作跨房通过） |

跨端不变式（analyzer 复算）：同一 case 的 A/B 收据都要 `status=NATIVE_OBSERVED_REVIEW_REQUIRED` 且 `checks[].passed=true`；`conclusions` 不得把 UNCOVERED 折成 PASS；`binding.guid` 只作期望值、运行时以组件发现为准；`fixtureHealth=100/fixtureHealthNoRefill=true`；`productAcceptance=false/issueClosureEligible=false`（原生通过后由 prometheus/atlas 另判）。

## 5. 原生免除与否

**不免除**。#94 关闭条件要求独立原生双端观察 + 实际负载性能；本 lane 只交付入口与离线门，原生由 prometheus 跑，本 lane 不占原生槽、不起游戏、不部署正式插件。若 sisyphus 判定本票只能先交入口，则 COMMIT-READY 时证据文档记 `native_status=not_run`，票保持 open。

## 6. 依赖自检（交付前全部执行并写入 evidence）

1. **真实 runner compile-only**（应用 W-SHARED patch 后）：`run_real_play_probe.ps1 -CompileOnly … -ProjectileInstance boss-presentation-rat` → 期望 `COMPILE-ONLY NOT-LAUNCHED`、无 `error CS`；随后 checkout 还原共享三文件，patch 存 `build/lane-94-a1/`。
2. **analyzer --self-test**：pass→PASS；fail-dialogue/fail-burrow/fail-transition→FAIL_NATIVE；missing→INVALID（全部 RED 必须是 RED）。
3. **analyzer --offline**：实例记录 schema/issue_id/admitted/script 路径；catalog 三 case + 格集合 + UNCOVERED 清单与 discovery:1200-1227 对齐；receipt.schema 与 driver 字段一致。
4. **依赖存在性**：locate §3 的 src file:line 全部可命中（脚本核对，输出写 evidence）；不引用其他 lane 的子目录；不新增 wrapper。
5. **夹具血量**：#314 唯一口径（上限 100、掉血不补、只走 RequestFixtureHealth/InstanceApplyFixtureHealth；禁 `SetHealthMaximum(1000)`/逐帧回满/`ETGM_FIXTURE_HEALTH`）。
6. **提交自检**：`git diff --cached --name-only` 只含第 2 节自有文件；`git diff --binary --output=<file> <base>..HEAD -- src tests` 后哈希得 patchHash（byte-exact，不经 PS 管道），base 写 rebase 后当时 main；计划三元组用 blob/LF 口径。
7. **共享登记 grep 硬门**：`grep -c 'boss-presentation-rat' tests/run_real_play_probe.ps1` 实际值必须 = 4（两处 allowlist :240/:253、`-cin` :948、argv 块），并在 COMMIT-READY 给逐处前后行。

## 7. nativeWindowPlan（2 窗，每窗 ≤30 min）

- **窗 1（正确性/对白+钻地，鼠王单具）**
  ```
  tests/run_real_play_probe.ps1 -LaunchGame -ProductPath <候选 EtgMultiplayerMod.dll> \
    -OutputDirectory build/lane-94-a1/native-94-dialogue-burrow-<UTC> \
    -ProjectileInstance boss-presentation-rat -ProjectileInstanceArena true \
    -ProjectileObservation Motion -ProjectileSeconds 180 -TimeoutSeconds 900 \
    -ProbeProfile Motion -RoleCount 2 -DifferentCharacters -GraphicsBackend native \
    -GraphicsThreading default -ScreenshotCapture unity -CameraView room \
    -BossPresentationCases dialogue,burrow
  ```
  覆盖：入场对白（原生 `TriggerSequence` → TextBoxManager 文本/继续输入/收尾）+ 真实伤害致死后的钻地链（move/dodge/pitfall、pitfalls 4×4、killcam、销毁）；B 端只读产品副本与收据。预计 3-5 min。
- **窗 2（机甲房衔接 staged，鼠王+机甲同房）**
  ```
  tests/run_real_play_probe.ps1 -LaunchGame -ProductPath <候选 EtgMultiplayerMod.dll> \
    -OutputDirectory build/lane-94-a1/native-94-mech-transition-<UTC> \
    -ProjectileInstance boss-presentation-rat -ProjectileInstanceArena true \
    -ProjectileObservation Motion -ProjectileSeconds 180 -TimeoutSeconds 900 \
    -ProbeProfile Motion -RoleCount 2 -DifferentCharacters -GraphicsBackend native \
    -GraphicsThreading default -ScreenshotCapture unity -CameraView room \
    -BossPresentationCases mech-transition
  ```
  覆盖：房间控制器 `LateStart` 接线 + 原生 `OnTargetPitfallRoom` → `DoMetalGearPitfall` 可观测前段；同房 staged 与真跨房差异如实写收据。预计 3-5 min。
- **真实跨房窗口：不承诺**。main 的 runner param 面无 floor/room warp（tests/run_real_play_probe.ps1:1-33），无通往鼠王巢穴的夹具路线；该项以 `UNCOVERED(product-gap:rat-mech-room-transition)` 记录，若后续要补须另立票先做路线夹具。
- 两窗串行、由 prometheus 逐窗 GO/NORETRY；本 lane 不自行启动游戏/原生。任一窗 >30min 视为 harness 问题停窗报 sisyphus。

## 8. W-SHARED 共享登记（本地 patch，等位次）

| 文件 | 位置 | 改动 |
|---|---|---|
| tests/RealPlayProbe.cs | :536 后 | `if (RealPlayBossPresentationRatCase.Mode) RealPlayBossPresentationRatCase.Step();` |
| tests/RealPlayProbe.cs | :1861 后（Killpillars 分支后） | `else if (RealPlayBossPresentationRatCase.Mode) yield return RealPlayBossPresentationRatCase.RunChecks(output, role);` |
| tests/RealPlayProjectileInstanceArena.cs | :157 后 | `public const string BossPresentationRatInstanceId = "boss-presentation-rat";` |
| tests/RealPlayProjectileInstanceArena.cs | :596 后 | `new Admission(BossPresentationRatInstanceId, Default),` |
| tests/run_real_play_probe.ps1 | :240 allowlist | 增 `'boss-presentation-rat'` |
| tests/run_real_play_probe.ps1 | :253 allowlist | 增 `'boss-presentation-rat'` |
| tests/run_real_play_probe.ps1 | :948 `-cin` 数组 | 增 `'boss-presentation-rat'` |
| tests/run_real_play_probe.ps1 | :1000 后 argv 块 | `if ($ProjectileInstance -ceq 'boss-presentation-rat') { $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,'-etgm-boss-presentation-boss','resourceful-rat') }` |
| tests/run_real_play_probe.ps1 | 源列表（:631/:783 附近） | 增加 `RealPlayBossPresentationRatCase.cs` |

风险：与 #92/#87/#89/#91 同段冲突；rebase 后按 sisyphus 口径重报六项（base/patchHash/文件+行数/离线门/argv/status）。

## 9. 实施顺序

1. 本计划过格式门 → 2. 写 Case/fixtures/analyzer/instance/evidence → 3. 本地 apply W-SHARED patch + runner compile-only → 4. 还原共享文件、只提交自有文件 → 5. 离线门 3 项全绿 → 6. COMMIT-READY（绝对路径/branch/baseCommit/patchHash 全值/文件+行数/离线门/argv/status 空）→ 7. 等签章/合并 → 8. W-SHARED 第二段等位次 → 9. 等 native（prometheus）→ 10. 证据包 → 11. 删 worktree+分支 → LANE_IDLE。

## 10. 风险与回退

- 鼠王 prefab 发现 0 命中：FAIL_HARNESS，不记产品失败、不改 src。
- arena 无 `ResourcefulRatBossRoomController`：驱动补同类型组件 + 借用 animator（记录 fixture 装配）；若原生 `OpenGrate` 仍 NRE，则 `burrow` 记 `INVALID(harness:rat-room-controller)`，不伪造 clip 轨迹。
- 机甲 prefab/Init 失败：`mech-transition` 记 `INVALID(harness:…)`；不把缺少机甲证成鼠王产品缺口。
- 输入提交时机（`InputManager.OnUpdate` + `CommitWithState`）不稳：对白 case 用行数上限 + 每行"框在→推进"状态机；等不到推进就 `INVALID(harness:dialogue-advance)`，不静默跳过。
- 原生 `BossPresentationLifetime.MaximumSeconds=45` 类上限：机甲入场以 `GenericIntroDoer` 相位为准，不依赖产品 lifetime。
- W-SHARED 冲突：rebase 后重算 patchHash 并重报六项。
