# ETG 联机测试脚本速查手册

`etg-test-lab/` 是唯一正式测试根目录，`etg-test-lab/run_offline.ps1 -Suite Core|Affected|Full` 是唯一正式离线入口。下列简写以实验室为当前目录；例如 `pwsh -NoProfile -File ./run_offline.ps1 -Suite Core`。E2E 与 sweep 是另行授权的实机流程，不属于离线套件。

| 离线位置（相对实验室） | 内容 |
|---|---|
| `contracts/` | Core：构建、Harmony、协议等公共契约 |
| `offline/` | Affected / Full：Networking、Session、World、Gameplay、Presentation、Diagnostics 六域的行为用例 |
| `etg-test-lab/fixtures/`、`etg-test-lab/support/`（仓库相对） | 固定样本、模板及共享辅助代码，不独立作为测试运行 |
| `etg-test-lab/probes/`（仓库相对） | 探针，例如 `RuntimeDiffProbe.cs`；禁止离线套件启动实机探针 |

根 `tests/` 已退役，只留作迁移核对。新增长期行为测试放入上述目录，不按重构工单增设 `.ps1`。

| 目标 | 入口脚本 | 离线分析 / 复核 |
|---|---|---|
| 双端单场景 E2E | `run_e2e_duo.ps1` | `compare/compare_run.py` |
| 比较器离线自测 | `compare/test_compare_self.py` | 不启动游戏 |
| 全量枪械扫测（379） | `sweep/run_sweep.ps1` | `sweep/analyze_sweep.py` |
| 枪械协同（目录 440，按套件选取） | `sweep/run_synergy_sweep.ps1` | `sweep/analyze_synergy_sweep.py` |
| 主动/被动道具、同伴与环绕物扫测 | `sweep/run_item_sweep.ps1` | `sweep/analyze_item_sweep.py` |
| 常规敌人与 Boss 扫测 | `sweep/run_enemy_sweep.ps1` | `sweep/analyze_enemy_sweep.py` |
| 大型 Boss、专用房与 Pilot Past | `sweep/run_boss_arena_sweep.ps1` | `sweep/analyze_boss_arena_sweep.py` |
| 地面拾取物 | `sweep/run_pickup_sweep.ps1` | `sweep/analyze_pickup_sweep.py` |
| Cleanse 神龛与 SellPit | `sweep/run_shrine_sell_sweep.ps1` | `sweep/analyze_shrine_sell_sweep.py` |
| YV、Glass 神龛双端交易；可选 Ammo、Dice、Blank | `sweep/run_shrine_pair_sweep.ps1` | `sweep/analyze_shrine_pair_sweep.py` |
| 同伴原生生成、双端可见与退役 | `sweep/run_companion_sweep.ps1` | `sweep/analyze_companion_sweep.py` |
| 共享钥匙：普通 C 锁箱 / D 锁箱转木箱怪 | `sweep/run_chest_key_sweep.ps1` | `sweep/analyze_chest_key_sweep.py` |
| 个人商店与共享钥匙交易 | `sweep/run_shop_sweep.ps1` | `sweep/analyze_shop_sweep.py` |
| 重构实机验证（四例） | `sweep/run_refactor_live_verify.ps1` | `sweep/analyze_refactor_live_verify.py` |
| 四类联机缺陷实机回归（12 例） | `sweep/run_regression_4bugs.ps1` | `sweep/analyze_regression_4bugs.py` / `test_regression_4bugs.py` |
| 五类联机缺陷实机回归（22 例，含外星引擎双向残留与 G1–G5 门禁） | `sweep/run_regression_5bugs.ps1` | `sweep/analyze_regression_5bugs.py` / `test_regression_5bugs.py` |
| 共享钥匙 C# 5 离线回归 | `run_offline.ps1 -Suite Affected -Domain Gameplay` | Gameplay 域，不启动游戏；见 §5.9 |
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

- `sweep/run_*.ps1` 实跑会启动 Host + Client，并调用对应分析器。带 `-ValidateOnly` 的预检命令不启动；适用于 Boss 专用房、下述五套交互入口、同伴专项及重构实机验证（§5.10）。预检成功不算实测通过。
- 每次只跑一对。支持 `-OutDir` 的入口，省略时自动取时间戳加场景标识；指定时使用 `runs\` 下全新、独占、无重解析点的直接子目录。枪械续跑例外见第 2 节。重跑示例前刷新 `$tag`。
- 核对每次双开的 `run.json`：`roles.host.exitCode`、`roles.client.exitCode`、`residualEtgCount` 均为 0，`runnerError` 为空。进程正常退出不等于所有用例通过。
- 连续跑多个分片时，必须用独立子进程 `pwsh -NoProfile -File ...` 串行调用，避免同一进程内 `Add-Type` 重复加载程序集冲突。
- 无头模式（`-Mode headless`）验证网络事件、实体状态与同步逻辑，不替代桌面端画面、Shader 与实际听感检查。
- **离线复核**：示例中的 Python 命令可单独对已有归档执行，须把目录变量指向相应证据。分析器会写入报告；有的会覆盖同名文件，同伴分析器则拒绝覆盖。保留原件时应对副本操作，或使用重构实机分析器的 `--no-write`。唯一会启动游戏的分析器选项是 `analyze_sweep.py --drive`。
- 扫测报告通常用 `0=GREEN`、`1=RED`、`2=YELLOW`（缺证或未完成）。以报告的用例和聚合结论为准；参数错误、路径错误、预检失败不是扫测结论。

### 协同、道具、敌人的分片参数

协同、道具、敌人三个入口固定无头，均可传 `-TimeoutSec`（默认 180，1–3600）、`-OutDir`（名称只用 ASCII 字母、数字、下划线和连字符，双开入口至少要求 2 字符）、`-ShardIndex`（默认 0，0–99）、`-ShardCount`（默认 1，1–100）。索引必须小于片数。按列表下标取模分片，**只对目录生成的列表生效**；显式 `-Specs` / `-Guids`、`Golden12`、`Pilot` 和 `BossesPilot` 不会再切片。

## 1. 核心双开入口与单场景比较器

`run_e2e_duo.ps1` 负责编译 `DriverPlugin.cs` / `RuntimeDiffProbe.cs`、隔离启动 Host + Client、归档 `run.json`、双端 `*.events.ndjson` 与日志。

```powershell
$r = ".\runs\${tag}_foyer"
pwsh -NoProfile -File .\run_e2e_duo.ps1 -Scenario foyer -Mode headless -Seed 892748981 -TimeoutSec 180 -OutDir $r
python .\compare\compare_run.py --run-dir $r --scenario auto --out -
python .\compare\test_compare_self.py
```

- **单场景（`-Scenario`）**：`foyer`（大厅同步）、`kickable`（踢桶滚动）、`quarantine`（客机原生怪隔离）、`drill`（电钻循环音效清理）、`bullat`（子弹蝙蝠动画）。
- **扫测场景**：`gun_sweep`、`synergy_sweep`、`item_sweep`、`enemy_sweep`、`boss_arena_sweep`、`pickup_sweep`、`shrine_sell_sweep`、`shrine_pair_sweep`、`chest_key_sweep`、`shop_sweep`、`companion_sweep`、`refactor_live_verify` 由各自入口传入目标，走 `-SkipCompare` 与专用分析器。
- **`compare_run.py`**：仅用于上述 5 个单场景，退出码 `0=PASS`、`1=FAIL`、`2=INVALID`。`test_compare_self.py` 为合成日志离线自测。

## 2. 枪械扫测（`sweep/run_sweep.ps1`）

用于目录中 379 把枪械的 Host 发射 + Client 影子枪 / `shot77` / `mesh79` 同步验证。

- `run_sweep.ps1` 三选一：`-Pilot10`（默认，`0,1,2,8,10,20,21,54,149,177`）、`-Ids`（逗号分隔、不重复的非负 Int32，无多余前导零）、`-AllGuns`（按目录 ID 升序）。
- 可选 `-Directions`（`Both` / `Host` / `Client`，支持双向发射与停火后尾窗残留门禁 G1–G5，共用 `sweep/sweep_gates.py`）、`-ShardSize`（默认 10，1–500）、`-TimeoutPerShardSec`（默认 180，1–3600）、`-CandidateDll`（仓库内候选 DLL）、`-Seed`（默认 892748981，传给双开入口的范围 1–2147483647）、`-OutDir`（目录名匹配 `[A-Za-z0-9_-]+_gun_sweep`）。
- `analyze_sweep.py` 必填 `--sweep-dir`。默认读取 `sweep_state.json` 和分片证据，写 `sweep_report.md` / `sweep_report.json`。加 `--drive` 会启动或续跑，须同时传 `--candidate`、`--ids`；`--seed`、`--size`、`--timeout` 的默认值分别为 892748981、10、180，分片大小和超时范围同上。续跑要求 DLL、种子、ID 顺序、分片大小和超时与原状态一致。

```powershell
$g = ".\runs\${tag}_gun_sweep"
pwsh -NoProfile -File .\sweep\run_sweep.ps1 -Pilot10 -OutDir $g
python -I -S -B .\sweep\analyze_sweep.py --sweep-dir $g
# 定向枪械 ID：
# pwsh -NoProfile -File .\sweep\run_sweep.ps1 -Ids '2,197,545'
# 全量分片：
# pwsh -NoProfile -File .\sweep\run_sweep.ps1 -AllGuns -ShardSize 10 -TimeoutPerShardSec 180
```

## 3. 枪械协同扫测（`sweep/run_synergy_sweep.ps1`）

用于验证枪械协同激活、双持、切形态、悬浮枪、换弹触发、光束协同与变枪同步。

- **`-Suite`**：`Golden12`（默认）、`DualWield`、`GunForme`、`Hovering`、`Reload`、`Beam`、`Transform`、`CoreMechanisms`。
- `-Specs` 可覆盖套件，逗号分隔 `协同索引:主枪ID:搭档ID`，索引不可重复，每组物品 ID 互异。入口固定配方 `228:176:14`、`229:225:98`、`326:377:39` 和唯一四段式 `347:57:467:468`。分析器另校验 `145:169:474`、`230:123:421`、`290:18:69`、`437:58:593`。
- `analyze_synergy_sweep.py` 仅有两个参数，均必填：`--run-dir`、`--catalog`。从 `synergy_specs.json` 取配方和启动退出码，结合双端事件核对原生效果、远端表现和循环音效，写 `synergy_report.md` / `synergy_report.json`。

```powershell
$s = ".\runs\${tag}_synergy_sweep"
pwsh -NoProfile -File .\sweep\run_synergy_sweep.ps1 -Specs '182:36:362,369:362:304' -OutDir $s
python -I -S -B .\sweep\analyze_synergy_sweep.py --run-dir $s --catalog $cat
# 目录分片示例：
# pwsh -NoProfile -File .\sweep\run_synergy_sweep.ps1 -Suite Transform -ShardIndex 0 -ShardCount 3
```

## 4. 道具、同伴与环绕物扫测（`sweep/run_item_sweep.ps1`）

用于验证主动道具（含 Client→Host 反向请求）、同伴（`CompanionItem`）、环绕物（`PlayerOrbitalItem` / `IounStoneOrbitalItem` / `PlayerOrbitalFollower`）与被动道具同步。

- `-Suite`：`Pilot`（默认 5 项）、`Actives`（54 项）、`PassivesCompanions`（22 项）、`PassivesAll`（194 项，包含同伴与环绕物）。后三组从目录剔除隔离项。
- `-Specs`：逗号分隔的 `active:ID` / `passive:ID`，ID 为无多余前导零的非负整数，同一项不能重复。每项独立执行，不表示同时持有；显式清单不会应用套件隔离表。
- **`-ActorRole`**：`Host`（默认）或 `Client`（反向触发主动道具同步链路，支持二段按键瞄准与 `envAckApplied` / `blankAckAccepted` 观测）。
- **`-TargetMode`**：`''`（默认）、`enemy`（Host 生成静止安全 BulletKin 靶敌并在每项后清理）、`corpse`（生成并击杀靶敌留尸）。
- `analyze_item_sweep.py` 必填 `--run-dir`、`--catalog`、`--specs`（实跑本片的完整清单）。可选 `--suite`（默认 `Pilot`）、`--actor-role`（默认 `host`，可选 `client`）、`--shard-index` / `--shard-count`（默认 0 / 1）；无需另传靶敌模式。输出 `item_sweep_summary.json`、`item_sweep_report.md`。

```powershell
$i = ".\runs\${tag}_item_sweep"
$specs = 'active:448,active:320,active:206,active:439'
pwsh -NoProfile -File .\sweep\run_item_sweep.ps1 -Suite Actives -ActorRole Client -TargetMode enemy -Specs $specs -TimeoutSec 200 -OutDir $i
python -I -S -B .\sweep\analyze_item_sweep.py --run-dir $i --catalog $cat --specs $specs --suite Actives --actor-role client
# 同伴与环绕物全量：
# pwsh -NoProfile -File .\sweep\run_item_sweep.ps1 -Suite PassivesCompanions -TimeoutSec 240
```

## 5. 敌人、Boss 与场景交互

`sweep/run_enemy_sweep.ps1` 在 1 层安全地板验证 Host 生成与 `enemyStates` 绑定、Client 同 GUID / wire 的副本采样，以及双端对象、房间登记与 wire 退役。普通生成不能代替专用原生房、剧情或宝箱触发验证。

- `-Suite`：`Pilot`（默认，5 项冒烟）、`NormalEnemies`（按 `myGuid` 排序并过滤特殊敌人后分片）、`BossesPilot`（固定 6 项通用 Boss）。`-Guids` 可覆盖套件，传逗号分隔的不同的 32 字符十六进制 `myGuid`。
- `analyze_enemy_sweep.py` 必填 `--run-dir`、`--catalog`、`--guids`（本片实跑列表）。可选 `--suite`（默认 `Pilot`）、`--shard-index` / `--shard-count`（默认 0 / 1）。输出 `enemy_sweep_summary.json`、`enemy_sweep_report.md`。与道具分析器一样，双开运行状态异常也退出 1。

```powershell
$e = ".\runs\${tag}_enemy_sweep"
$guid = 'dc3cd41623d447aeba77c77c99598426'
pwsh -NoProfile -File .\sweep\run_enemy_sweep.ps1 -Guids $guid -OutDir $e
python -I -S -B .\sweep\analyze_enemy_sweep.py --run-dir $e --catalog $cat --guids $guid --suite Pilot
# 常规敌人分片见第 6 节；通用 Boss 试点：
# pwsh -NoProfile -File .\sweep\run_enemy_sweep.ps1 -Suite BossesPilot -TimeoutSec 240
```

### 5.1 Boss 专用房（`boss_arena_sweep`）

`sweep/run_boss_arena_sweep.ps1` **必填** `-Mode`，这里选的是场景，不是渲染方式。固定 `headless`；不接受 `-Seed`、`-CandidateDll` 或 `-Suite`。

| `-Mode` / `--mode` | 目标及固定顺序 | 默认双开次数 |
|---|---|---:|
| `large_arena` | `Helicopter`、`MetalGearRat`，各用独立 40×30 夹具 | 2 |
| `catacombs` | `DemonWall`、`BossStatuesDummy`（Kill Pillars 四体合计 1 项） | 2 |
| `forge` | `DraGun` → `AdvancedDraGun` | 1 |
| `bullethell` | `Lich` → `Megalich` → `Infinilich` | 1 |
| `past_pilot` | `BossFinalRogue`，Pilot 结局房 | 1 |

- `-Guids`（可选）：本模式内不重复的 `bosses.myGuid`，可用字符串数组或逗号分隔，省略选全。入口按表中顺序执行；后置阶段自动补齐前置阶段。`-TimeoutSec` 默认 240（1–3600），按每次双开计。
- `-OutDir` 默认 `runs\<时间戳>_boss_arena_<模式>`，名称至少 2 字符，仅用 ASCII 字母、数字、下划线、连字符及非首尾的点。单次双开直接写这里；多次双开时这里只存汇总，每次的证据在同级 `<OutDir>_<GUID前8位>`。`-ValidateOnly` 校验模式、目录、接线和工具，输出 JSON 计划；场景未接通退出 2，不启动。
- `sweep/analyze_boss_arena_sweep.py` 必填 `--run-dir`。单次从归档推断 `--mode` 和 `--guids`（可显式指定，GUID 用逗号分隔）；无筛选的单次 `catacombs` 默认为 `DemonWall`。聚合时 `--run-dir` 指向已有汇总目录，必须指定 `--mode large_arena` 或 `--mode catacombs`，并按表中顺序给每个目标传一次 `--part`，目录不得重复。`--launcher-exit` 为整数，默认 0，已知非零时须传实值。
- 分析器按场景、代次、epoch、种子、布局、资源和 wire 精确配对（wire 0 有效），核对每体双端至少 5 次有效可见采样、间隔至少 100 ms 与退役。输出 `boss_arena_summary.json`、`boss_arena_report.md`，不证明完整通关或画面效果。

```powershell
# 单个目标预检；仅列计划
pwsh -NoProfile -File .\sweep\run_boss_arena_sweep.ps1 -Mode large_arena -Guids '41ee1c8538e8474a82a74c4aff99c712' -ValidateOnly
# 双目标、两次独立双开；最后一行是对应的离线汇总
$ba = ".\runs\${tag}_boss_arena_catacombs"
pwsh -NoProfile -File .\sweep\run_boss_arena_sweep.ps1 -Mode catacombs -TimeoutSec 240 -OutDir $ba
python -I -S -B .\sweep\analyze_boss_arena_sweep.py --run-dir $ba --mode catacombs --part "${ba}_f3b04a06" --part "${ba}_3f11bbbc"
# 仅复核其中一次：
# python -I -S -B .\sweep\analyze_boss_arena_sweep.py --run-dir "${ba}_f3b04a06" --mode catacombs --guids f3b04a067a65492f8b279130323b41f0
```

### 5.2 拾取、神龛、锁箱、商店共用参数

5.3–5.7 的五对脚本均使用下表。另有拾取物 ID（5.3）、神龛扩展（5.5）、木箱怪模式（5.6）与商店用例（5.7）可选。

| 入口 | 参数 | 说明 |
|---|---|---|
| PowerShell | `-Mode` | 默认 `headless`，可选 `desktop` |
| PowerShell | `-TimeoutSec` | 1–3600，拾取物默认 240，其余默认 300 |
| PowerShell | `-Seed` | 默认 892748981，范围 1–2147483647 |
| PowerShell | `-CandidateDll` | 仓库内已有 DLL，默认 `..\build\EtgMultiplayerMod.dll` |
| PowerShell | `-OutDir` | 默认 `runs\<时间戳>_<场景名>`；目录名 2–100 个 ASCII 字母、数字、下划线或连字符 |
| PowerShell | `-ValidateOnly` | 只预检并输出 JSON 计划，不创建运行目录。拾取物仅校验输入和输出路径；Cleanse/SellPit 还检查接线，缺失时报错；其余三套还检查 DLL、启动器、Driver、Probe 与分析器，接线不全退出 2 |
| Python | `--run-dir` | 必填，包含 `run.json` 与双端 `*.events.ndjson` 的已有运行目录 |
| Python | `--launcher-exit` | 可选整数，实跑由入口传入启动器退出码；离线复核不知实际值时省略，不要用分析器退出码代替 |

### 5.3 地面拾取物（`pickup_sweep`）

`sweep/run_pickup_sweep.ps1` 区分共享普通钥匙/铜币与个人生命、护甲、弹药等收益，核对拾取、账本、视图和清理。`-Ids` 默认 `67,68,73,120,78`（14 阶段）；自选按顺序传 1–64 个不重复的非负 Int32，以逗号分隔，不加多余前导零。`#73/#78/#600` 另测双方满容量，`#297` 一个阶段内依次核对两端个人入账。`#147` 进共享池，`#727` 为个人鼠钥匙。

`sweep/analyze_pickup_sweep.py` 的 `--ids` 用无空格的同序清单；省略优先读 `run.json` 的 `pickupIds`，缺失或格式无效时回退默认五项。输出 `pickup_sweep_summary.json`、`pickup_sweep_report.md`，按阶段和整批分别判定。

```powershell
$p = ".\runs\${tag}_pickup_sweep"
pwsh -NoProfile -File .\sweep\run_pickup_sweep.ps1 -Ids '147' -OutDir $p
python -I -S -B .\sweep\analyze_pickup_sweep.py --run-dir $p --ids '147'
```

### 5.4 Cleanse 与 SellPit（`shrine_sell_sweep`）

`sweep/run_shrine_sell_sweep.ps1` 依次执行 `shrine_case`（余额不足拒付、足额清诅咒、终端 ACK 重放去重）和 `sellpit_case`（客机丢枪托管、主机受理产币、钱包入账、售卖视图与 `DebrisObject` 父壳退役）。`sweep/analyze_shrine_sell_sweep.py` 复核普通 SellBegin ACK，不验坑口开启和音画；输出 `shrine_sell_sweep_summary.json`、`shrine_sell_sweep_report.md`。

```powershell
pwsh -NoProfile -File .\sweep\run_shrine_sell_sweep.ps1 -ValidateOnly
$ss = ".\runs\${tag}_shrine_sell_sweep"
pwsh -NoProfile -File .\sweep\run_shrine_sell_sweep.ps1 -OutDir $ss
python -I -S -B .\sweep\analyze_shrine_sell_sweep.py --run-dir $ss
```

### 5.5 YV、Glass 与可选扩展神龛（`shrine_pair_sweep`）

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

**扩展：`-Extra` 保留默认两例，按顺序追加 `extra_ammo_client`、`extra_ammo_host`、`extra_dice_client`、`extra_dice_host`、`extra_blank_client`、`extra_blank_host`。** 入口仅在双开期间设置 `ETG_LAB_SHRINE_EXTRA`（开启 `1`，默认 `0`），结束后恢复原值；预检显示用例顺序，不启动。入口实跑自动传 `--extra`，离线复核扩展归档也须显式传该开关。

- Ammo 免费：核对与原生两次收益调用同一事务、使用者补弹及诅咒 `+3.5`、旁观方弹药和诅咒不变、两端已用。原生夹具配置为补充所有可获弹药的枪；事件只记录总弹药量，不证明逐枪补满。
- Dice 核对仅使用者原生计数 `+1` 与双端已用，不等同验证每种随机奖励。Blank 只有原生 `OnBlank` 与主机掷点/授权，缺同一奖励宝箱的双端身份及退役证据仍为 YELLOW。

```powershell
pwsh -NoProfile -File .\sweep\run_shrine_pair_sweep.ps1 -Extra -ValidateOnly
$se = ".\runs\${tag}_shrine_pair_extra"
pwsh -NoProfile -File .\sweep\run_shrine_pair_sweep.ps1 -Extra -OutDir $se
# 单独复核时，将 $se 指向对应归档的副本：
python -I -S -B .\sweep\analyze_shrine_pair_sweep.py --run-dir $se --extra
```

`sweep/analyze_shrine_pair_sweep.py` 接受必填 `--run-dir`、可选 `--launcher-exit` 和 `--extra`，分别报告用例与整套结论，输出 `shrine_pair_sweep_summary.json`、`shrine_pair_sweep_report.md`（同名报告会被覆盖）。运行结果 `0=GREEN`、`1=RED`、`2=YELLOW`；`-ValidateOnly` 的 0 只表示接线就绪，接线不全退出 2。默认实测 `20261216_012545_133_shrine_pair_sweep` 整套 GREEN；扩展实测 `20261216_113745_873_shrine_pair_sweep` 为 **6 GREEN / 2 YELLOW**，整套 **YELLOW**。

### 5.6 普通 C 锁箱、木箱怪转化与共享钥匙（`chest_key_sweep`）

**默认：普通 C 锁箱。** `sweep/run_chest_key_sweep.ps1` 在双端同格放置普通 C 锁箱，由客机近身双次原生 `Chest.Interact` 验证同 txn 去重、主机一次开箱和公共钥匙 `1→0`、版本 `v→v+1`。校验 0x7D 请求/Opened、0x85 Applied 与 0xA1 Snapshot，无强制下行包顺序；两端 `IsOpen/pickedUp`、交互注销、托管清零，客机仅重放开箱、不重抽掉落。

```powershell
pwsh -NoProfile -File .\sweep\run_chest_key_sweep.ps1 -ValidateOnly -Mode headless
$ck = ".\runs\${tag}_chest_key_sweep"
pwsh -NoProfile -File .\sweep\run_chest_key_sweep.ps1 -TimeoutSec 300 -Seed 892748981 -OutDir $ck
python -I -S -B .\sweep\analyze_chest_key_sweep.py --run-dir $ck
```

**木箱怪：`-MimicWood` 替换默认用例，不追加第二场。** 入口将 `ETG_LAB_CHEST_MIMIC_WOOD=1` 传给双端，并自动给分析器加 `--mimic-wood`。预检计划中的 `caseId` 为 `chest_mimic_wood_case`。单独复核该归档时也要显式加 `--mimic-wood`，否则按普通 C 箱判定。

```powershell
pwsh -NoProfile -File .\sweep\run_chest_key_sweep.ps1 -MimicWood -ValidateOnly
$wood = ".\runs\${tag}_chest_mimic_wood"
pwsh -NoProfile -File .\sweep\run_chest_key_sweep.ps1 -MimicWood -OutDir $wood
# 仅离线复核时执行下一行，$wood 指向对应归档的副本
python -I -S -B .\sweep\analyze_chest_key_sweep.py --run-dir $wood --mimic-wood
```

锁定的 D 箱经原生交互转为 `Mimic_Wood`（`2ebf8ef6728648089babb507dec4edb7`）。同一事务只扣一次钥匙；仅主机原生生成并抽取掉落各一次。双端 `chest_mimic_terminal` 都须为 `status=12`，源箱已销毁、注销并释放占格，`epoch/revision/wireId` 一致；之后各自的 `chest_mimic_retired` 须证明同一箱怪已销毁、注销且 wire 退役。状态 12 是终态观测，不要求抓到 `0x7D` 状态 12 包；若抓到仍校验，误报 `Opened` 不通过。

两种模式均由 `sweep/analyze_chest_key_sweep.py` 输出 `chest_key_sweep_summary.json` 和 `chest_key_sweep_report.md`。木箱怪通过不代表其他箱怪变体通过。

### 5.7 个人商店与共享钥匙（`shop_sweep`）

`sweep/run_shop_sweep.ps1` 由客机购买，双端货架、钱包与护甲各自独立，只有普通钥匙账本共享。`-Cases` 接受字符串数组或逗号分隔清单，默认四例全跑；区分大小写、拒绝重复或未知名称，子集也按下表顺序执行。

| 用例名 | 验证内容 |
|---|---|
| `shop_insuff_shells` | 10 壳买 25 壳的 `#120` 护甲，拒付且不发货 |
| `shop_buy_dedup` | 25 壳买 `#120`，同帧二次交互只扣款、发货一次 |
| `shop_key_buy` | 25 壳买 `#67`，主机公共池余额和版本各 +1，双端镜像一致 |
| `shop_flynt_keypay` | 0 钥匙先拒付，夹具补 1 后预留并提交，花 1 钥匙买护甲；不证明已预留后的回滚 |

`sweep/analyze_shop_sweep.py` 交叉核对双端快照、原生交互、订单与主机账本，写 `shop_sweep_summary.json`、`shop_sweep_report.md`。`--cases` 传逗号分隔的用例名，默认上述四例；复核子集时必须显式传相同子集，不能靠归档自动推断。

```powershell
$shop = ".\runs\${tag}_shop_sweep"
pwsh -NoProfile -File .\sweep\run_shop_sweep.ps1 -ValidateOnly
pwsh -NoProfile -File .\sweep\run_shop_sweep.ps1 -OutDir $shop
python -I -S -B .\sweep\analyze_shop_sweep.py --run-dir $shop
# 仅两例时，入口与复核使用同一清单：
# $sub = ".\runs\${tag}_shop_keys"
# pwsh -NoProfile -File .\sweep\run_shop_sweep.ps1 -Cases 'shop_key_buy,shop_flynt_keypay' -OutDir $sub
# python -I -S -B .\sweep\analyze_shop_sweep.py --run-dir $sub --cases 'shop_key_buy,shop_flynt_keypay'
```

### 5.8 同伴原生生命周期（`companion_sweep`）

`sweep/run_companion_sweep.ps1` 在隔离双端实测主机原生生成、匹配 owner 与 wire、双方各至少 5 个可见样本，以及同一实例和映射确实退役。仅验证可绘制状态与生命周期，不验证实际画面或作战。便携炮塔走敌人同步（wire 0 有效），其余走同伴同步。

| `-Cases` 名称 | 原生触发 / 覆盖实体 |
|---|---|
| `simple_turtle` | 被动 #645 → `SimpleTurtle` |
| `portable_turret` | 主机使用 #201 → `PortableTurret` |
| `gatling_gull` | 主机使用 #320 Ticket → `GatlingGull_Summon` |
| `payday` | 同持 #607、#605、#625，**不用 Drill** → `Payday_Shoot`、`Payday_Block`、`Payday_Stun` |

- `-Cases` 省略按表顺序全跑；接受逗号字符串或 PowerShell 字符串数组，保留输入顺序，拒绝重复或未知名称（区分大小写）。另接受 §5.2 的 `-Mode`、`-TimeoutSec`（默认 300）、`-Seed`、`-CandidateDll`、`-OutDir`、`-ValidateOnly`；预检还检查 Python、Driver 和启动器的 `CompanionCases` 接线。
- `sweep/analyze_companion_sweep.py` 必填 `--run-dir`（`runs/` 内含 `.lab-claim`、`run.json` 和双端事件的归档）；可选 `--cases`（逗号清单，与 `run.json.companionCases` 顺序一致，省略从清单读取）及 `--launcher-exit`（整数）。输出 `companion_sweep_summary.json` 和 `companion_sweep_report.md`，不覆盖已有同名文件。退出 `0=GREEN`、`1=RED`、`2=YELLOW/无法读取或输出`；预检 `0=计划可用`、`2=拒绝启动`，不是实测通过。

```powershell
pwsh -NoProfile -File .\sweep\run_companion_sweep.ps1 -ValidateOnly
$cs = ".\runs\${tag}_companion_sweep"
pwsh -NoProfile -File .\sweep\run_companion_sweep.ps1 -Cases 'portable_turret,payday' -OutDir $cs
# 离线复核：$cs 须指向保留 .lab-claim 且不含同名报告的归档副本。
python -I -S -B .\sweep\analyze_companion_sweep.py --run-dir $cs --cases 'portable_turret,payday'
```

### 5.9 共享钥匙离线回归（Gameplay）

**离线运行，不启动游戏。** 依赖 Windows `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（`/langversion:5`）。使用独占临时目录，编译并运行 `SharedKeysTests.Main()` 和三例地面钥匙回归（`#67×1`、`#147×1`、`#147×2`），结束时清理临时源码和程序。

从 `EtgMultiplayerSharedKeys.cs` 提取实际方法，配合账本和桩对象验证实例/预制体查找、相同 netId 只入账和广播一次、快照余额与版本、排除鼠钥匙。全部成功显示 `PASS shared ground keys: 3 cases`；编译或测试失败抛错。不能代替 `pickup_sweep`、`chest_key_sweep` 或 `shop_sweep` 的双端证据。

```powershell
# 当前在 etg-test-lab/；用例迁入并注册后，由 Gameplay 域覆盖。
pwsh -NoProfile -File ./run_offline.ps1 -Suite Affected -Domain Gameplay
```

### 5.10 重构实机验证（`refactor_live_verify`）

用四次独立的双端运行检查重构后的关键路径。每个用例从同种子 F1 开始，分别归档到 `runs\yyyyMMdd_HHmmss_fff_refactor_live_verify_<用例>`；不接受 `-OutDir`。双端须正常退出、无残留、Driver 均完成且事件顺序正确；F1 会话凭据与入口格必须一致。无头模式不替代画面或听感验收。

| 用例名 | 分析器要求的证据 |
|---|---|
| `deploy_hooks` | 双端插件 `0.409.0`、wire `255`、compat `409`、六个迁移类型和至少一个该插件自有的 Harmony 挂点；不证明每个挂点均已加载。 |
| `lifecycle_revive` | 主机倒地、槽位 1 救援、双端按顺序看到复活；同一次死亡计入一次复活，F1 双端恢复存活且生命值为正。 |
| `map_teleport_dwell` | 双端识别同一个非入口原生传送格且通过准入检查；客机有请求事务、获准后执行一次，主机有批准记录；双端到达同一格并稳定至少 1 秒，准备和到达时均报告驻留空闲。不等于覆盖隐藏楼层入口的实际驻留流程。 |
| `exit_foyer_cleanup` | 从同一 F1 纪元返回大厅，双端确认同一重启序号；纪元、双方楼层归零，楼层会话和描述符清除，成员状态一致、输入解锁。双端 `foyer_clean.loading=false`、`foyer_clean.paused=false`，稳定至少 1 秒。 |

- **PowerShell**：`-Mode headless|desktop`（默认 `headless`）、`-TimeoutSec`（每对默认 110，范围 1–3600）、`-Seed`（默认 892748981，范围 1–2147483647）、`-CandidateDll`（仓库内 DLL；从本目录看默认为 `..\build\EtgMultiplayerMod.dll`）、`-Cases`（默认按表跑四例；逗号清单或字符串数组，保留顺序，区分大小写，拒绝空项、重复或未知名称）、`-ValidateOnly`。
- **预检** `-ValidateOnly` 只打印 JSON 计划，不创建归档目录、不启动游戏。脚本接线通过返回 0，接线缺失返回 2；须另看 `candidateReady` 和 `missingRuntime`，而且预检不检查 Python。启动器从仓库上一级寻找游戏和运行依赖，不会回退到其他安装。
- **Python**：`--run-dir` 必填；`--case` 可选，省略则读 `run.json.refactorCase`；`--launcher-exit` 可选，用于提供启动器的退出码。默认打印 JSON 并写入或覆盖归档中的 `refactor_live_verify_summary.json`；加 `--no-write` 只输出 JSON，不改归档（按示例保留 `-B`，不生成 Python 字节码缓存）。
- **判定**：`0=PASS`、`1=FAIL`、`2=INVALID`（如缺证、运行不完整或启动器非零但未发现可判定的失败）。实测总耗时超过 `run.json.timeoutSec` 算 FAIL；旧归档缺此字段时，只有省略 `--launcher-exit` 的独立复核才用 180 秒。批次 FAIL 优先于 INVALID；启动器非零即停止后续用例。参数错误或预检退出码不是实测结论。
- **日志与噪声**：分析器检查双端 BepInEx、Unity 和事件流；不会把 Mod/Harmony 错误、`probe_hook_warn` 或异常归为正常启动噪声。普通原版无头白名单（例如 SteamAPI、XInput）与 Brent 分开。Brent 沿用启动期过滤，仅限 `headless`、精确文案 `Deregistering an unregistered interactable. Talk to Brent.`，日志与事件共用每端最多 4 条的额度。
- **回大厅的 Brent 例外（仅事件流）**：`exit_foyer_cleanup` 在 `floor=0` 可凭相邻的同端 `foyer_brent` 豁免上述精确文案。该事件及载荷均须标记 `floor=0`，载荷 `caseId` 须为 `exit_foyer_cleanup`，`caller` 须包含原版 `FoyerAlternateGunShrineController+<Start>`，且不含 `EtgMultiplayer` 或其他 Mod 标记。`unity_error` 须紧跟该事件，且为 `level=Error`、消息及栈无异常或 Mod 标记。如还要豁免对应的 `bepinex_error`，序列必须是 `bepinex_error` → `foyer_brent` → `unity_error`，两条错误须同帧、同楼层、同文案；`foyer_brent` 自身可以不同帧。此例外仍受上述模式和额度限制，不用于放宽纯文本日志的过滤。

```powershell
pwsh -NoProfile -File .\sweep\run_refactor_live_verify.ps1 -ValidateOnly
# 不传 -Cases 则串行实跑全部四例；以下仅跑两例。
pwsh -NoProfile -File .\sweep\run_refactor_live_verify.ps1 -Mode headless -TimeoutSec 110 -Cases 'deploy_hooks,map_teleport_dwell'
# 将目录名换成实际归档，只读复核其中一例。
$rv = '.\runs\YYYYMMDD_HHMMSS_fff_refactor_live_verify_map_teleport_dwell'
python -I -S -B .\sweep\analyze_refactor_live_verify.py --run-dir $rv --case map_teleport_dwell --no-write
```

### 5.11 五类联机缺陷专项实机回归（`regression_4bugs` / `regression_5bugs`）

在 `sweep/sweep_gates.py` 基础上，将实机联机暴露的 5 类问题（持续枪口焰/短射程弹幕残留、共享拾取音效、短循环子动画/实体动画停滞、未出场增援追踪过滤、跨端动画库失效除零）固化为严格顺序栅栏与停火尾窗门禁，并同步回灌到 `analyze_{sweep,enemy_sweep,pickup_sweep,item_sweep,synergy_sweep}.py`：

- `sweep/run_regression_4bugs.ps1`（12 例）：覆盖 Bullat/Shotgat/Grenat/Spirat 动画推进、神光飞镖 (`#656`) / 回旋镖 (`#448`) 增援过滤、共享钥匙 (`#67`/`#147`) 双端拾取 `PostEvent`、小丑面具 (`#607`) 双端无除零异常。
- `sweep/run_regression_5bugs.ps1`（22 例）：在 4bugs 基础上扩展外星引擎 (`#177`)、持续枪口焰对照 (`#345`)、充能单发对照 (`#21` BSG) 主客双向开火与停火尾窗 0 残留校验、金币 (`#74`) 大额音效校验、以及客机 `#284 Homing Bullets` 真实选敌/命中/退役校验。

```powershell
# 仅预检，不启动游戏：
pwsh -NoProfile -File .\sweep\run_regression_5bugs.ps1 -ValidateOnly
# 无头双开实跑 22 例并自动分析：
pwsh -NoProfile -File .\sweep\run_regression_5bugs.ps1 -CandidateDll '..\build\EtgMultiplayerMod.dll'
# 离线单测（不启动游戏）：
python -I -S -B .\sweep\test_regression_4bugs.py
python -I -S -B .\sweep\test_regression_5bugs.py
```

## 6. 多分片串行模板

```powershell
foreach ($n in 0..4) {
    pwsh -NoProfile -File .\sweep\run_enemy_sweep.ps1 -Suite NormalEnemies -ShardIndex $n -ShardCount 5 -TimeoutSec 260
    $code = $LASTEXITCODE
    $res = @(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count
    if ($res -ne 0) { throw "分片 $n 后发现残留 EtG 进程！" }
    if ($code -ne 0) { throw "分片 $n 退出码 $code，请先检查报告。" }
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
