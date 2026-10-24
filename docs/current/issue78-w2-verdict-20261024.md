# #78 Old King w2（Motion）机器层判定与清理档（2026-10-24）

## 结论口径

- **机器层：仪器规则误判已修（复算 failed=0）**。w2 的 6 格冲突全部来自
  `analyze_old_king.py` 的 `recompute()` 把「0 也是合法通过值」的计数列当成正向计数：
  `client.rxInvalid`/`client.nativeIntro` 的 0 表示「客机没有拒帧 / 没有自己跑 native 入场」，
  收据 `equal=true` 正确；不是收据缺字段，也不是产品缺口。
- **产品层：本窗未产出产品结论（无评级/无缺口）**。n1 既有的 UNOBSERVED/UNCOVERED 记录保持原样，
  不因机器层复算通过而升级或改写。
- **n1 收据自身 `status=FAIL_NATIVE` 来自 `checks`**（manual-death whitelist/OnPreDeath、
  phase trace=none、death-spawn cap 等），这些已记 UNCOVERED/UNOBSERVED；不得与机器层失败混写。

## 证据（w2 out：`build/lane-78-a3/native-78-motion-w2-gob3ef`，只读）

- 收据：`B/receipts/cycle-{1,2,3}/n1.json:162-173`，两列均 `observed: 0`、`equal: true`；
  同一收据 `checks` 里对应断言 `passed: true`。
- driver：`tests/RealPlayBossPresentationOldKing.cs:2791-2796` 明确 `equal=(count == 0)`；
  `:2433-2434` 的 case 顺序是 n1,n2,n4,n5。
- analyzer：`tests/analyze_old_king.py:46-60 truth()` 把数值映射为 `count > 0`，
  `:77-81` 把这 2 列放进正向计数分支 ⇒ `observed=0` 得 False（w2 的 6 格）。
  修复：`:41-43 ZERO_IS_PASS_COLUMNS` + `:72-76` 对这两列反算（0=通过），其余列不动。
- 离线复算（对既有 w2 out 只读，json/csv 写临时目录）：`ANALYZER_EXIT=0`，
  `{"status": "PASS_OFFLINE", "receipts": 24, "cells": 216, "failed": 0, "uncovered": 141}`
  （failed 6→0，uncovered 不变）。

## 布局与用例

- 直接布局 `<Out>/<role>`：A/B 各 12 份收据，24 份全解到，无 `native/` 回退。
- `-Cases all` = 4 个 case（n1/n2/n4/n5）；24 receipts = 3 cycles × 4 cases × 2 roles。
- `capture-profile` A/B 均 `closeReason=probe-close`（w1 是 open）。

## 清理档 A（自本提交起 wrapper 默认）

- 截图：每 `(role, phase)` 只留 first/middle/last（w2 为 24 PNG ≈ 8.85MB）。
- canonical：只留 cycle1 `<role>/projectile-instance.json`；`projectile-instance-cycle2/3.json` 删除
  （与 receipts 冗余，analyzer 只需要 cycle1 canonical）。
- w2 实测：清理前 267,582,287 B / 1,710 files → 旧白名单 192,247,362 B / 495 files；
  档 A 预计 21,466,773 B / 81 files（20.47 MiB）。
- 实现：`tests/test_boss_presentation_oldking_native.ps1` 的
  `Test-OldKingEvidenceKeep` / `Invoke-OldKingEvidenceCleanup`；离线合成目录测试 `CLEANUP_TEST=PASS`。
