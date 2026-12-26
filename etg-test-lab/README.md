# etg-test-lab（EtgMultiplayerMod 自动化测试实验室）

> **后续会话入口**：完整命令、工作流、参数与场景扩展说明见 [TESTING_GUIDE.md](./TESTING_GUIDE.md)；已知问题、限制与待办见 [ISSUES.md](./ISSUES.md)。

## 离线回归：从这里开始

`etg-test-lab/` 是唯一正式测试根目录。根 `tests/` 已移除，迁移前输入可从 Git 提交 `34fe8d50f` 查阅。新的长期行为测试按业务规则、状态、协议或真实缺陷归档，不为每张重构工单单建 `.ps1`。纯迁移过程检查允许直接退役，只保留具有独立长期回归价值的测试；不设最低保留比例，不要求所有历史测试重新通过。

从仓库根运行唯一正式离线入口 `etg-test-lab/run_offline.ps1 -Suite Core|Affected|Full`（三选一）：

```powershell
pwsh -NoProfile -File ./etg-test-lab/run_offline.ps1 -Suite Core
pwsh -NoProfile -File ./etg-test-lab/run_offline.ps1 -Suite Affected -ChangedPaths src/Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffects.cs
pwsh -NoProfile -File ./etg-test-lab/run_offline.ps1 -Suite Full -JsonOut "full-$([guid]::NewGuid()).json"
```

`Affected` 按变更路径扩到消费域，并用生产源码索引补选跨域消费者；`-Domain` 单独使用时只选指定域及 Core。用 `-ListOnly` 查看实际选集，不执行测试、不算通过。`Full` 只执行已准入的纯离线用例，发现未准入、缺失、超时或明确未跑的项不算通过。报告写入 `runs/offline/`，运行时用仓外独占 TEMP/TMP。

补丁组合另用 `support/native-reference/Gameplay/` 的离线入口。`test_thrown_goop_bounce.ps1` 与 `test_meta_coin_pickup_order.ps1` 传 `-CoreDir`（安装目录的 `BepInEx/core`）；`test_beam_scope_harmony.ps1` 传 `-GameRoot` 和 `-PluginDll`（本候选 BuildOnly 产物）。分别核正反注册顺序和行为；不启动游戏，缺安装依赖不能用默认投影代替。

`World/test_environment_rescue.ps1` 需本机原版参考源码。将 `ETGM_DECOMPILED_ROOT` 指向含 `BasicTrapController.cs` 等文件的只读目录；单跑也可传 `-NativeSource`。夹具在独占临时目录投影原版更新和击退逻辑，不启动游戏，缺输入不算通过。

安装程序集另跑 `pwsh -NoProfile -NonInteractive -File etg-test-lab/support/game-dll/run_game_dll_contracts.ps1 -GameRoot $game`，先在当前树 BuildOnly。存档槽分帧与释放属于纯离线；`installed-metadata` 的 `CompileOnly` 仅证明编译，不能替代完整夹具。弹丸视觉用实际探针源及安装版序列化程序集，不执行游戏。外部素材或原生包装器缺证保留 BLOCKED。

`contracts/` 放构建、Harmony 和协议契约；`offline/` 按 Networking、Session、World、Gameplay、Presentation、Diagnostics 六域组织行为用例。`etg-test-lab/fixtures/` 放固定输入与模板，`support/` 放共享辅助代码，`etg-test-lab/probes/` 放探针。离线套件不启动游戏，也不部署。

以下是静态诊断和经授权的实机流程，不是离线套件的替代入口。命令均在 `etg-test-lab/` 内运行。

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

## 3. 比较器诊断（非套件入口）
```powershell
python ".\compare\test_compare_self.py"
```

## 文档索引
- 所有测试脚本用途与命令行速查手册：[SCRIPTS_REFERENCE.md](./SCRIPTS_REFERENCE.md)
- 各大类实测覆盖进度台账与 Gitea Issues 索引：[COVERAGE_LEDGER.md](./COVERAGE_LEDGER.md)
- 完整使用说明与新场景接入指南：[TESTING_GUIDE.md](./TESTING_GUIDE.md)
- 已知问题、限制与待办追踪表：[ISSUES.md](./ISSUES.md)
