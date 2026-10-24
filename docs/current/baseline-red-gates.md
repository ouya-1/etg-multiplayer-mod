# 基线红门台账（baseline-red gates）

用途：记录“在干净 main 上曾经/仍然必红”的门，防止把红门当绿用。任何报告写“门 PASS”时，必须同时写 **基线 = <commit> 起为绿**；不能只写孤立 PASS。

| 门名 | 何时红（commit/日期） | 何时绿（commit） | 谁修的 | 红期间被谁当依据用过（票号+收据） | 现状 |
|---|---|---|---|---|---|
| `tests/test_jammed_visual.ps1` | `1f8d6c4` / 2026-10-11（导入基线即红；缺 `ReapplyEnemyHealthMirror` fixture stub，csc CS0103） | — | 未修（#116） | #116 lane 的门记录；待补具体收据 | `pre-existing-red` |
| `tests/test_boss_child_coverage.ps1` | `1f8d6c4` / 2026-10-11（导入基线即红；`BossChildrenCoverageTests.cs` 缺 `AdvancedDraGunIntroDoer` stub，csc CS0246） | — | 未修（#116） | #116 lane 的门记录；待补具体收据 | `pre-existing-red` |
| `tests/fixtures/boss-presentation-ammoconda-room/static-gate.ps1` | `00b9b31` / 2026-10-25：`status=FAIL / checks=44`（`driver-compiles-offline` 红） | `2b7d421` / 2026-10-25：`status=PASS / checks=46` | #85 / `wt/85-a2` | #85 的 M3b/M3c 前置静态收据 | fixed（当前 main 绿） |

## 本轮审计

- 复跑 `test_jammed_visual.ps1`（当前 worktree）：`EXIT=1`，`Generated.cs(116,21): error CS0103: ReapplyEnemyHealthMirror`。
- 复跑 `test_boss_child_coverage.ps1`（当前 worktree）：`EXIT=1`，`Coverage.cs(15,39): error CS0246: AdvancedDraGunIntroDoer`。
- `static-gate.ps1` 在 `00b9b31` 的 FAIL/44 与 `2b7d421` 的 PASS/46 由 #85 修复；本表只登记门基线，不把修复前的 44 当通过。
- 已 grep `tests/*.ps1` 中 `ReapplyEnemyHealthMirror` / `AdvancedDraGunIntroDoer` 的引用；确认上述两处为 pre-existing-red。其余 csc 门未在本轮全量执行，不能据此声称全绿。

## 声明规则

1. 门 PASS 必须写成：`门名 PASS；基线 = <commit> 起为绿`。若该门在近期曾红，同时列红 commit 和修复 commit。
2. 红期间产生的任何“绿”读数不得作为验收依据；必须标 `pre-existing-red` 或 `baseline-red:<commit>`。
3. 只跑过种子/局部 mutation 不等于门全绿；不得用“次数够多”替代基线。
4. 新门必须在干净 main 上先跑一次，记录红/绿状态；否则不得写 PASS。