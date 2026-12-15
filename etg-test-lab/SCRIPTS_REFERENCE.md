# ETG 联机测试脚本速查手册

本手册记录 `etg-test-lab/` 下所有测试脚本的用途、参数和用法。

| 目标 | 入口脚本 | 离线分析 / 复核 |
|---|---|---|
| 双端单场景 E2E | `run_e2e_duo.ps1` | `compare/compare_run.py` |
| 比较器离线自测 | `compare/test_compare_self.py` | 不启动游戏 |
| 全量枪械扫测（379） | `sweep/run_sweep.ps1` | `sweep/analyze_sweep.py` |
| 枪械协同扫测（440） | `sweep/run_synergy_sweep.ps1` | `sweep/analyze_synergy_sweep.py` |
| 主动/被动道具、同伴与环绕物扫测 | `sweep/run_item_sweep.ps1` | `sweep/analyze_item_sweep.py` |
| 常规敌人与 Boss 扫测 | `sweep/run_enemy_sweep.ps1` | `sweep/analyze_enemy_sweep.py` |
| YV、Glass 神龛双端交易 | `sweep/run_shrine_pair_sweep.ps1` | `sweep/analyze_shrine_pair_sweep.py` |
| 普通 C 锁箱与共享钥匙 | `sweep/run_chest_key_sweep.ps1` | `sweep/analyze_chest_key_sweep.py` |
| 运行时实体目录导出 | `catalog/export_catalog.ps1` | `catalog/summarize_catalog.py` |
| 静态 IL 审计 | `etg-audit/run_audit.ps1` | `etg-audit/test_audit_baseline.ps1` |
| 显式工具链静态审计 | `etg-audit/build_and_run_audit.ps1` | 不启动游戏 |
| 旧版双开入口（已弃用） | `runner/Invoke-Duo.ps1` | 新任务统一使用 `run_e2e_duo.ps1` |

## 运行前须知

环境要求：Windows、PowerShell 7（`pwsh`）、Python 3（命令为 `python`，不要用 `python3`）。默认候选 DLL 为 `..\build\EtgMultiplayerMod.dll`。

```powershell
Set-Location .\etg-test-lab
$cat = '.\catalog\catalog.json'
$tag = Get-Date -Format yyyyMMdd_HHmmss_fff
```

- 同一时间只能运行一个双端实例；输出目录必须是 `runs\` 下全新、独占的直接子目录。
- 每次实测后必须核对 `hostExit=0`、`clientExit=0`、`RESIDUAL_ETG=0` 且 `run.json` 中 `runnerError` 为空。
- 连续跑多个分片时，必须用独立子进程 `pwsh -NoProfile -File ...` 串行调用，避免同一进程内 `Add-Type` 重复加载程序集冲突。
- 无头模式（`-Mode headless`）验证网络事件、实体状态与同步逻辑，不替代桌面端画面、Shader 与实际听感检查。

## 1. 核心双开入口与单场景比较器

`run_e2e_duo.ps1` 负责编译 `DriverPlugin.cs` / `RuntimeDiffProbe.cs`、隔离启动 Host + Client、归档 `run.json`、双端 `*.events.ndjson` 与日志。

```powershell
$r = ".\runs\${tag}_foyer"
pwsh -NoProfile -File .\run_e2e_duo.ps1 -Scenario foyer -Mode headless -Seed 892748981 -TimeoutSec 180 -OutDir $r
python .\compare\compare_run.py --run-dir $r --scenario auto --out -
python .\compare\test_compare_self.py
```

- **单场景（`-Scenario`）**：`foyer`（大厅同步）、`kickable`（踢桶滚动）、`quarantine`（客机原生怪隔离）、`drill`（电钻循环音效清理）、`bullat`（子弹蝙蝠动画）。
- **扫测场景**：`gun_sweep`、`synergy_sweep`、`item_sweep`、`enemy_sweep` 的目标列表由 `sweep\run_*.ps1` 注入；`pickup_sweep`、`shrine_sell_sweep`、`shrine_pair_sweep`、`chest_key_sweep` 也用各自入口与专用分析器。
- **`compare_run.py`**：仅用于上述 5 个单场景，退出码 `0=PASS`、`1=FAIL`、`2=INVALID`。`test_compare_self.py` 为合成日志离线自测。

## 2. 枪械扫测（`sweep/run_sweep.ps1`）

用于全量 379 把枪械的 Host 发射 + Client 影子枪 / `shot77` / `mesh79` 同步验证。

```powershell
$g = ".\runs\${tag}_gun_sweep"
pwsh -NoProfile -File .\sweep\run_sweep.ps1 -Pilot10 -OutDir $g
python -I -S -B .\sweep\analyze_sweep.py --sweep-dir $g
# 定向枪械 ID：
# pwsh -NoProfile -File .\sweep\run_sweep.ps1 -Ids '2,197,545'
# 全量分片：
# pwsh -NoProfile -File .\sweep\run_sweep.ps1 -AllGuns -ShardSize 10 -TimeoutPerShardSec 180
```

- 输出目录名须以 `_gun_sweep` 结尾；分析器生成 `sweep_report.md` / `sweep_report.json`。

## 3. 枪械协同扫测（`sweep/run_synergy_sweep.ps1`）

用于验证枪械协同激活、双持、切形态、悬浮枪、换弹触发、光束协同与变枪同步。

```powershell
$s = ".\runs\${tag}_synergy_sweep"
pwsh -NoProfile -File .\sweep\run_synergy_sweep.ps1 -Suite Golden12 -OutDir $s
python .\sweep\analyze_synergy_sweep.py --run-dir $s --catalog $cat
# 指定组合（格式：协同索引:主枪ID:搭档ID）：
# pwsh -NoProfile -File .\sweep\run_synergy_sweep.ps1 -Specs '40:22:35,8:153:298'
```

- **`-Suite`**：`Golden12`（默认）、`DualWield`、`GunForme`、`Hovering`、`Reload`、`Beam`、`Transform`、`CoreMechanisms`。
- 支持 `-ShardIndex` / `-ShardCount` 分片；输出 `synergy_report.md` / `synergy_report.json`。

## 4. 道具、同伴与环绕物扫测（`sweep/run_item_sweep.ps1`）

用于验证主动道具（含 Client→Host 反向请求）、同伴（`CompanionItem`）、环绕物（`PlayerOrbitalItem` / `IounStoneOrbitalItem` / `PlayerOrbitalFollower`）与被动道具同步。

```powershell
$i = ".\runs\${tag}_item_sweep"
# Host 触发同伴与环绕物全量：
pwsh -NoProfile -File .\sweep\run_item_sweep.ps1 -Suite PassivesCompanions -TimeoutSec 240 -OutDir $i
# Client 反向触发主动道具（分片 0/3）：
pwsh -NoProfile -File .\sweep\run_item_sweep.ps1 -Suite Actives -ActorRole Client -ShardIndex 0 -ShardCount 3 -TimeoutSec 240
# 带靶敌夹具触发目标型主动道具（如 Boomerang / Ticket / Charm Horn / Bracket Key）：
pwsh -NoProfile -File .\sweep\run_item_sweep.ps1 -Suite Actives -ActorRole Client -TargetMode enemy -Specs 'active:448,active:320,active:206,active:439' -TimeoutSec 200
# 离线重算报告：
python .\sweep\analyze_item_sweep.py --run-dir $i --catalog $cat --specs 'active:64,active:63' --suite Actives --actor-role client
```

- **`-Suite`**：`Pilot`（5 项冒烟）、`Actives`（54 项可执行主动道具）、`PassivesCompanions`（22 项同伴与环绕物）、`PassivesAll`（剩余可还原被动道具）。
- **`-ActorRole`**：`Host`（默认）或 `Client`（反向触发主动道具同步链路，支持二段按键瞄准与 `envAckApplied` / `blankAckAccepted` 观测）。
- **`-TargetMode`**：`''`（默认）、`enemy`（Host 生成静止安全 BulletKin 靶敌并在每项后清理）、`corpse`（生成并击杀靶敌留尸）。
- 输出 `item_sweep_summary.json` 与 `item_sweep_report.md`（退出码 `0=全绿`、`1=含RED或运行异常`、`2=含YELLOW`）。

## 5. 敌人与 Boss 扫测（`sweep/run_enemy_sweep.ps1`）

用于在 1 层安全地板生成敌人，验证 Host `enemyStates` 绑定、Client 副本可见性与移动/贴图抽样，以及 `EraseFromExistence(true)` 清理与房间零残留。

```powershell
# 5 项冒烟：
pwsh -NoProfile -File .\sweep\run_enemy_sweep.ps1 -Suite Pilot -TimeoutSec 180
# 常规敌人分片（0/5）：
pwsh -NoProfile -File .\sweep\run_enemy_sweep.ps1 -Suite NormalEnemies -ShardIndex 0 -ShardCount 5 -TimeoutSec 260
# 通用 Boss 试点：
pwsh -NoProfile -File .\sweep\run_enemy_sweep.ps1 -Suite BossesPilot -TimeoutSec 240
# 定向 GUID：
pwsh -NoProfile -File .\sweep\run_enemy_sweep.ps1 -Guids '01972dee89fc4404a5c408d50007dad5'
```

- 输出 `enemy_sweep_summary.json` 与 `enemy_sweep_report.md`。

## 5.5 地面拾取物扫测（`sweep/run_pickup_sweep.ps1` 与 `sweep/analyze_pickup_sweep.py`）

用于在 1 层隔离房间生成真实地面拾取物，验证共享资源（钥匙/铜币双端共同退役）与个人消耗品（半心/护甲/弹药仅受益者入账、对端保留可见副本直至清理）及满容量不消耗对照。

```powershell
# 默认 5 项（#67 钥匙、#68 铜币、#73 半心、#120 护甲、#78 弹药，14 个阶段）：
pwsh -NoProfile -File .\etg-test-lab\sweep\run_pickup_sweep.ps1
# 指定自定义 ID 顺序：
pwsh -NoProfile -File .\etg-test-lab\sweep\run_pickup_sweep.ps1 -Ids "67,68,73"
```

- `analyze_pickup_sweep.py` 自动输出 `pickup_sweep_summary.json` 与 `pickup_sweep_report.md`（缺证据为 YELLOW；重复/丢账、未清理残留或运行异常为 RED）。

## 5.6 神龛与 SellPit 扫测（`sweep/run_shrine_sell_sweep.ps1` 与 `sweep/analyze_shrine_sell_sweep.py`）

用于在 1 层隔离房间依次验证 **Cleanse Shrine（净化神龛）**（余额不足拒付、足够铜币清零诅咒、延迟终端 ACK 重放去重）与 **SellPit（售卖坑）**（客机丢枪托管、主机受理并产币、客机原始托管 `DebrisObject` 外壳与售卖视图共同退役、钱包入账校核）。

```powershell
# 默认无头双开执行 Cleanse Shrine + SellPit 全链路验证：
pwsh -NoProfile -File .\etg-test-lab\sweep\run_shrine_sell_sweep.ps1
# 仅静态校验前置接线不启动游戏：
pwsh -NoProfile -File .\etg-test-lab\sweep\run_shrine_sell_sweep.ps1 -ValidateOnly
```

- `analyze_shrine_sell_sweep.py` 自动输出 `shrine_sell_sweep_summary.json` 与 `shrine_sell_sweep_report.md`（证据完整且无违规为 GREEN，缺证据为 YELLOW，重复结算/视图或外壳残留/运行异常为 RED）。

## 5.7 YV 与 Glass 神龛（`shrine_pair_sweep`）

`sweep/run_shrine_pair_sweep.ps1` 在隔离房间依次跑 `yv_case`、`glass_case`。YV 核对 9 壳拒付、10 壳支付及在途重入去重，两端报价 `10→20→30`、仅付款人扣费和获得属性。Glass 核对一次授予、双方已用且碎裂、客机 +3/主机 +0，以及主机三个不同 `#565` 环绕代理的 0x9E kind 2 定义、创建、0x9F 移除与同实例销毁。不作 UI 或渲染验收。

```powershell
# 从 etg-test-lab/ 执行。仅校验，不启动：
pwsh -NoProfile -File .\sweep\run_shrine_pair_sweep.ps1 -ValidateOnly
# 接线就绪后，无头双开：
$sp = ".\runs\${tag}_shrine_pair_sweep"
pwsh -NoProfile -File .\sweep\run_shrine_pair_sweep.ps1 -OutDir $sp
# 已有归档离线重算（会覆写该目录下同名报告）：
python -I -S -B .\sweep\analyze_shrine_pair_sweep.py --run-dir $sp
```

`sweep/analyze_shrine_pair_sweep.py` 同时报用例与聚合结论，输出 `shrine_pair_sweep_summary.json`、`shrine_pair_sweep_report.md`。两例断言 GREEN 不代表整套必绿；例如 `20261216_004850_845_shrine_pair_sweep` 原归档因客机 Glass 原生 `new orbital tier` 调试日志未列入白名单，聚合仍 YELLOW。

## 5.8 普通 C 锁箱与共享钥匙（`chest_key_sweep`）

`sweep/run_chest_key_sweep.ps1` 在双端同格放置普通 C 锁箱，由客机近身双次原生 `Chest.Interact` 验证同 txn 去重、主机一次开箱和公共钥匙 `1→0`、版本 `v→v+1`。校验 0x7D 请求/Opened、0x85 Applied 与 0xA1 Snapshot，无强制下行包顺序；两端 `IsOpen/pickedUp`、交互注销、托管清零，客机仅重放开箱、不重抽掉落。

```powershell
pwsh -NoProfile -File .\sweep\run_chest_key_sweep.ps1 -ValidateOnly -Mode headless
$ck = ".\runs\${tag}_chest_key_sweep"
pwsh -NoProfile -File .\sweep\run_chest_key_sweep.ps1 -TimeoutSec 300 -Seed 892748981 -OutDir $ck
python -I -S -B .\sweep\analyze_chest_key_sweep.py --run-dir $ck --launcher-exit 0
```

`sweep/analyze_chest_key_sweep.py` 输出 `chest_key_sweep_summary.json`、`chest_key_sweep_report.md`。示例 `--launcher-exit 0` 仅适用于已核实 launcher 成功退出的归档；不知道则省略，不要填假值。

**两套共用参数与退出码**：

| 参数 | 用法 |
|---|---|
| `-Mode` | `headless`（默认）或 `desktop` |
| `-TimeoutSec` / `-Seed` | 默认 `300` / `892748981`；范围分别为 `1–3600` / `1–2147483647` |
| `-CandidateDll` | 仓库内已有 DLL；默认 `..\build\EtgMultiplayerMod.dll` |
| `-OutDir` | `runs\` 下全新、不经重解析点的直接子目录；名称 2–100 个 ASCII 字母、数字、下划线或连字符。省略时使用时间戳和场景名 |
| `-ValidateOnly` | 检查路径、launcher 场景/独占输出标记、Driver 分派、Probe 就绪事件及分析器；输出 JSON 计划，不创建运行目录、不启动。接线完整退出 0，仅指预检通过；接线缺失退出 2 |
| `--run-dir` / `--launcher-exit` | 分析器必填已有归档路径、可选 launcher 实际退出码（整数）；只读 `run.json` 与双端事件，写同目录报告。用 `--help` 查看字段契约 |

实跑/分析器退出 **0=GREEN**（证据完整且无违规）、**1=RED**（实际违规或残留）、**2=YELLOW**（缺证、判定未完成或接线未就绪）；有证据的 RED 优先于 YELLOW。两个入口都走 `run_e2e_duo.ps1 -SkipCompare`，不用通用比较器。参数绑定或路径非法会直接报错，不是运行结论。

## 6. 多分片串行模板

```powershell
foreach ($n in 0..4) {
    pwsh -NoProfile -File .\sweep\run_enemy_sweep.ps1 -Suite NormalEnemies -ShardIndex $n -ShardCount 5 -TimeoutSec 260
    $res = @(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count
    if ($res -ne 0) { throw "分片 $n 后发现残留 EtG 进程！" }
}
```

## 7. 运行时目录导出（`catalog/export_catalog.ps1`）

启动隔离实例导出游戏内所有枪械、协同、道具、敌人、Boss、NPC 清单，生成 `catalog/catalog.json` 与 `catalog/catalog_summary.md`。

```powershell
pwsh -NoProfile -File .\catalog\export_catalog.ps1 -TimeoutSec 120
python .\catalog\summarize_catalog.py --raw .\catalog\catalog_raw.json --out-json $cat --out-md .\catalog\catalog_summary.md
```

## 8. 静态 IL 审计（`etg-audit/`）

无需启动游戏，基于 Mono.Cecil 扫描 Mod DLL 的 Harmony 补丁、热点装箱、循环音效配对、非幂等 API 与隔离入口规则。

```powershell
$b = ".\etg-audit\baseline_$tag.json"
pwsh -NoProfile -File .\etg-audit\run_audit.ps1 -Rules all -SaveBaseline $b
pwsh -NoProfile -File .\etg-audit\run_audit.ps1 -Rules all -Baseline $b
pwsh -NoProfile -File .\etg-audit\test_audit_baseline.ps1 -Cecil .\etg-audit\bin\Mono.Cecil.dll
```

- `build_and_run_audit.ps1` 用于显式指定 `-Compiler`、`-Cecil`、`-FrameworkRefs`、`-Mod`、`-Native` 路径的离线编译与审计。
- 退出码：`0=无失败或未知`、`1=FAIL`、`2=UNKNOWN`、`3=ERROR`。

## 9. 旧版入口（已弃用）

`runner/Invoke-Duo.ps1` 仅保留历史兼容，日常所有 E2E 与扫测请统一使用根目录 `run_e2e_duo.ps1` 及 `sweep/run_*.ps1`。
