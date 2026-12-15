# etg-test-lab（EtgMultiplayerMod 自动化测试实验室）

> **后续会话入口**：完整命令、工作流、参数与场景扩展说明见 [TESTING_GUIDE.md](./TESTING_GUIDE.md)；已知问题、限制与待办见 [ISSUES.md](./ISSUES.md)。

本目录独立于 `src/`、`tests/` 与玩家正式 `BepInEx\plugins\`，提供两道可直接一键运行的自动化安检门（严格不触碰 Steam 存档、`.codex/` 或产品 `src/`）：

## 1. L0 代码静态审计（PowerShell 7，无需开游戏）
```powershell
pwsh -NoProfile -File ".\etg-audit\run_audit.ps1"
```
- 基于 `BepInEx\core\Mono.Cecil.dll` + `.NET 4.x csc.exe` 编译并扫描 `build\EtgMultiplayerMod.dll` 与原版 `EtG_Data\Managed\Assembly-CSharp.dll`。
- 覆盖 6 类规则：`harmony`、`quarantine`、`deregister`、`loopaudio`、`animator`、`boxing`，产出 `etg-audit\bin\audit.json`。

## 2. L2 无头隔离双开 E2E + 运行时状态探针（五个场景，新增三项待实跑）
旧版 `runner/Invoke-Duo.ps1` 与 `runner/README.md` 已废弃。只使用根目录脚本，串行运行。以下结果均为历史记录。
```powershell
# 场景 1：双端自动进大厅选人 + 本机 UDP 握手烟测（实测 ~60s PASS）
pwsh -NoProfile -File ".\run_e2e_duo.ps1" -Scenario foyer -Mode headless

# 场景 2：一层踢水桶联机 E2E（实测 ~85s PASS）
pwsh -NoProfile -File ".\run_e2e_duo.ps1" -Scenario kickable -Mode headless
```
- 新场景 `-Scenario quarantine`、`drill`、`bullat` 已接入，不代表通过。`run.json` 记录 `modSha256`；`filteredNoiseCount` 不是原始错误数。
- 运行后自动调用 `compare\compare_run.py` 输出三态判定与退出码：`0 = PASS`、`1 = FAIL`、`2 = INVALID`（缺证据绝不假绿），并须核验 `RESIDUAL_ETG=0`。

## 3. 比较器离线自测
```powershell
python ".\compare\test_compare_self.py"
```

## 文档索引
- 所有测试脚本用途与命令行速查手册：[SCRIPTS_REFERENCE.md](./SCRIPTS_REFERENCE.md)
- 各大类实测覆盖进度台账与 Gitea Issues 索引：[COVERAGE_LEDGER.md](./COVERAGE_LEDGER.md)
- 完整使用说明与新场景接入指南：[TESTING_GUIDE.md](./TESTING_GUIDE.md)
- 已知问题、限制与待办追踪表：[ISSUES.md](./ISSUES.md)
