# #92 枪龙 High Dragun 表现夹具 —— 交付说明（2026-10-24，lane hephaestus-92-a1）

票：[#92](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/92) ｜ 票面测试 ID `boss-presentation/dragun-normal` ｜ 实例 ID `boss-presentation-dragun`
计划：docs/current/issue92-dragun-plan-20261024.md ｜ 定位：docs/current/issue92-dragun-locate-20261024.md
本文件只记录**实测过的事实**；原生结果未回前，票不关、不写产品验收结论。

## 1. 身份

| 项 | 值 |
| --- | --- |
| worktree | `G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-92-a1`（分支 `wt/92-a1`） |
| HEAD | `d5c2662` |
| base | `9cd7d1a`（= 当时 main，已 rebase；未动 main、未 push） |
| patchHash（`git diff --binary base..HEAD -- src tests`） | `74d162a3038ba25cac73bf054b5c7f42a69a6ed3c1af003c3c688e4cc2b9eb30` / 176,300 B / 15 文件 |
| 交付文件 | 17 个（驱动、analyzer、wrapper、instance json、cases/schema/README、4 组 golden、locate/plan/本文件） |
| 编译产物 | `RealPlayProbe.dll` 4,715,008 B / `d51a695c66b62aab074527008bc05dd296b6ea57781d0ed5f526e9f16397ae9a`（`build/lane-92-a1/compile-1`，编译后已清理） |

## 2. 离线门（全部实跑）

| 门 | 命令 | 结果 |
| --- | --- | --- |
| PS7 语法 | `[Parser]::ParseFile(tests/test_boss_presentation_dragun_native.ps1)` | **0 error** |
| wrapper 静态校验 | `-ValidateOnly` | **exit 0**，`VALIDATION_OK`：barriers=6、原生入口检查 11 项、analyzer selftest 4/4 |
| analyzer 正负控 | `python tests/analyze_dragun_receipts.py --self-test` | **PASS**：pass→PASS、fail-intro→FAIL_NATIVE、fail-death→FAIL_NATIVE、invalid-missing→INVALID |
| fixture JSON 契约 | instance/cases/schema/golden cells 交叉核对 | **PASS**（0 问题） |

## 3. 编译门（COMPILE-DONE）

- 做法：worktree 内临时 `git apply` 共享登记 patch → wrapper `-CompileOnly`（**不带** `-LaunchGame`）→ `git checkout --` 还原三个共享文件（已核与 base 零差异）。
- 结果：wrapper exit **0**、runner `status=COMPILE_OK` / `runnerExit=0`、`error CS` = **0**、本驱动 **0 warning**。
- 首次编译失败原文（已修，留档）：`RealPlayBossPresentationDragun.cs(599,24): error CS0103: 当前上下文中不存在名称"bpDrCaseClock"`（2 处大小写笔误 → `BpDrCaseClock`；同时删除 2 个未使用字段后重编干净）。

## 4. 共享登记（第二段，未提交，等 W-SHARED-16）

`build/lane-92-a1/shared/w-shared-16.patch`：sha256 `d546ef478fe5832e04235e324aead29f448df52f717c00218ed96b04b538063b` / 16,121 B / 107 行；base `9cd7d1a` `git apply --check` = OK（+21/−4，4 处 − 均为同一长行原位加长）。

临时 apply 后实测（10 处锚点全部到位）：

| 文件 | 位置 | 实测 |
| --- | --- | --- |
| `tests/run_real_play_probe.ps1` | :240 observation allowlist / :253 arena allowlist / **:948 `-cin` 转发数组** / :1000 per-instance argv（`'-etgm-boss-presentation-boss','dragun'`） | `grep -c 'boss-presentation-dragun'` = **4** |
| 同上 | :631 源清单 / :789 csc 源清单 | `grep -c 'RealPlayBossPresentationDragun.cs'` = **2** |
| `tests/RealPlayProbe.cs` | :537 每帧采样派发 / :1886 check 协程派发 | `BossPresentationDragunMode` = **2** |
| `tests/RealPlayProjectileInstanceArena.cs` | :163 实例常量 / :604 Admission | `BossPresentationDragunInstanceId` = **2** |

未删除或改写任何既有 lane 条目（append-only）。

## 5. 夹具事实口径（避免把不可失败的项当通过）

- 白闪：`Pixelator.fade` 是白屏比例（1=清屏、0=全白，decompiled/Pixelator.cs:2651-2703），判据为 **fadeMin ≤ 0.25**（早期写法的 `fadeMax≥0.5` 恒真，已删除）。
- 裂纹材质：逐帧读**实时**实例材质（`DragunCracktonMap` 与死亡 ramp 都用 `renderer.material` 新建实例，缓存引用会僵死）；死亡段取 DeathDummy 材质、濒死段取本体材质、客机取 0xAD 每个 part 的 `material` 最大值。
- 客户端的裂纹/模型数字都取自客机自己的副本对象，不用宿主数字冒名。
- `renderer.enabled`、材质浮点都是 Unity 组件事实，不作为「像素到达屏幕」的截图证据。

## 6. 未覆盖（原样发布，不折进通过）

- `UNCOVERED(product-gap:client-boss-intro-gull-only)`：src/EtgMultiplayerBosses.cs:199-233/:588/:791（客机入场只对 Gatling Gull 放开）。
- `UNCOVERED(fixture-no-dragun-room-placeable)`：decompiled/DraGunIntroDoer.cs:70、decompiled/DraGunDeathController.cs:121 —— 冻结 arena 无 `DraGunRoomPlaceable`，入场余烬 route、死亡尾声（DraGunKilled/ExtendDeathBridge/DeathAnimationComplete）、实体退休、0xAF 客机死亡视图、kind=7 死亡桥**不可达**；驱动不造 placeable/桥替身。
- `UNCOVERED(near-death-phase-not-a-wire)`、`UNCOVERED(native-audio)`、`UNCOVERED(lighting-and-screenshake)`、`UNCOVERED(arena-trigger-route)`、`UNCOVERED(performance-axis-not-required-by-ticket)`、`UNCOVERED(steam-four-peer)`。

## 7. 原生（待 prometheus，未跑）

本文件写就时，本 lane 未启动游戏、未跑原生。原生窗口计划（wrapper 固定 argv）：
`-ProjectileInstance boss-presentation-dragun -ProjectileInstanceArena true -ProjectileSeconds 120 -ProjectileFrameRate 60 -CameraView room -RoleCount 2 -DifferentCharacters -ClockSource product -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 900 -BossPresentationCases all -BossPresentationRepeats 1`；
wrapper：`-Seconds 120 -Cases all -Repeats 2 -Observation Motion|Performance -BudgetSeconds 1200`。
产物期望：`native-r<k>/native/{A,B}/dragun-evidence.json`、`receipts/receipt-<case>.json`、`dragun-{host,client}-frames.tsv`、`analysis/summary.json|csv`。

**原生结果回来后补**：每 case 的 A/B verdict、exit code、证据路径与文件 sha、原生窗口实际 argv、失败首条原文、清理结果；在此之前 `productAcceptance=false`、`issueClosureEligible=false`。

## 8. 清理记录

- 已删：`build/lane-92-a1/compile-1`（58 MB，编译产物与 inputs 副本；dll 身份已记录）、临时 python 辅助脚本保留在 `build/lane-92-a1/` 供复算。
- 保留：`build/lane-92-a1/shared/w-shared-16.patch`（W-SHARED-16 用）、`compile-1.log`（编译门原始输出）、`patch-9cd7d1a.diff`（patchHash 原始补丁）。
- 本 lane 不删他人物件；worktree/分支在证据包交付后按流程删除。
