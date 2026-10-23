# #87 夺心魔 Mine Flayer：证据回执（native_status=not_run）

- lane：hephaestus-87-a1 | worktree：`<game>/etgm-87-a1` | 分支 `wt/87-a1` | src epoch=1
- 测试 ID：`boss-presentation/mineflayer-normal` | 实例：`boss-presentation-mineflayer`
- 现状：**驱动/夹具/分析器已就绪，原生未跑**（本 lane 不跑原生；prometheus 在 native 窗口执行）。
- 产品验收：`productAcceptance=false`；`issueClosureEligible=false`。本文件所有行都是证据位，不是通过。

## 1. 身份

| 项 | 值 |
|---|---|
| 计划 | docs/current/issue87-mineflayer-plan-20261024.md（SHA256 见 PLAN-READY） |
| 驱动 | tests/RealPlayBossPresentationMineflayer.cs + tests/RealPlayBossPresentationMineflayerDrive.cs |
| 纯判据 | tests/RealPlayBossPresentationMineflayerRules.cs（+ fixtures/boss-presentation/mineflayer/rules-selftest.cs） |
| 分析器 | tests/analyze_mineflayer.py（--selftest 合成正负控） |
| 实例记录 | tests/projectile-instances/boss-presentation-mineflayer.json |
| wrapper | tests/test_boss_presentation_mineflayer_native.ps1 |
| 候选 DLL | 未绑定（原生窗口时才冻结；runner 只接受 basename `EtgMultiplayerMod.dll`） |

## 2. 离线门（待 WINDOW-CLOSED 后执行，此处先落位）

| 门 | 命令 | 结果 |
|---|---|---|
| 判据自检正控 | `csc rules.cs rules-selftest.cs && rules-selftest.exe` | 待跑（期望 exit 0，`failures=0`） |
| 判据自检负控 | 同命令，把 `AnchorTolerance` 变异成 100f | 待跑（期望 **exit≠0**，判据可被证伪） |
| 分析器自检 | `python tests/analyze_mineflayer.py --selftest` | 待跑（9 个合成控制：baseline PASS + 6 个 FAIL + 2 个 INVALID） |
| 真实 runner compile-only | `run_real_play_probe.ps1 ... -OutputDirectory <build 子目录>`（不带 -LaunchGame） | 待跑（期望 `COMPILE-ONLY NOT-LAUNCHED`、无 error CS；需先开 W-SHARED 窗口把实例登记进 runner） |
| wrapper `-ValidateOnly` | `test_boss_presentation_mineflayer_native.ps1 -ValidateOnly` | 待跑（期望 `VALIDATE_OK`） |

## 3. 原生窗口（未跑；prometheus 执行）

- 1 GO = 1 窗：wrapper 一次调用，`-Repeats` 个独立周期；窗内驱动串行跑 S1a/S1b/S2/S3。
- argv：`-ProjectileInstance boss-presentation-mineflayer -ProjectileInstanceArena true -ProjectileSeconds 90 -CameraView room -ProjectileObservation Motion -TimeoutSeconds 600`。
- 收据：`cycle-<n>/native/<role>/projectile-instance.json`；分析器：`python tests/analyze_mineflayer.py <outRoot> --csv ... --json ...`。
- 期望 wall clock：4–6 min。

## 4. 跑完后必须回填的行（不要预先打勾）

- `native_status`：not_run → PASS_NATIVE / FAIL_NATIVE / INVALID(分类)。
- 每周期 A/B 收据 SHA256、分析器 json 的 `checks/failed/incomplete`、实际 argv 与候选 DLL SHA256。
- 未覆盖行：`UNCOVERED(product-gap:mineflayer-bell-selection-no-channel)`、`UNCOVERED(product-gap:replica-frozen-behaviour)`、`UNCOVERED(product-gap:client-boss-intro-gull-only)`、`UNCOVERED(channel-absent:bells-vfx-audio)`、`UNCOVERED(#59-scope)`、`UNCOVERED(performance-axis-not-required-by-ticket)`。
- 明确不做：地雷转敌人（#59）、票面评论/标签、产品验收结论。

## 5. 清理

- 本 lane 收尾时删除 worktree 与分支、删除自己 `build/lane-87-a1/` 临时物；不删除 `build/native-*`（属 prometheus 窗口产物，按窗口清理规则处理）。
