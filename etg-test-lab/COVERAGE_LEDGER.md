# EtgMultiplayerMod 自动化测试覆盖进度台账

## 矿车开关连射（#3432）

原版每次弹体碰撞翻转同房轨道。客机不再按开关实例吞掉 150 ms 内的后续命中。`offline/World/test_environment_trap_index.ps1` 在同一开关模拟 0、0、50、100 ms 四发，走真实前缀、建包、发送预算和主机已准入请求处理；核事务、每次发布方向和支路奇偶。另核远端表现弹、幽灵和非玩家弹不上行，主机真弹及离线放行。旧逻辑漏三次，新逻辑通过。

复核发现变道广播会误清同一开关其他命中的重试。五发同拍，第五发等令牌，模拟第二发丢失、两种方向广播及另四发 ACK，原清理逻辑失败；改后仅第二发按原事务重试，精确 ACK 到齐才清空。保留悬挂物同值索引和普通触发的清理。缓存盘点按现存环境集合核对，不再要求已删的节流表。传输与原生对象为替身，未验真实碰撞、主机排队时延、网络丢包和双端轨道表现，未用 WINDOW。

PR #3436 集成复验（`c6f223254`）：机关索引 139 项、终态 ACK 162 项通过。与 #3441 同跑 `offline/World/test_trap_replay_window.ps1`，过期瞬时触发不执行，矿车持久支路仍可重放。五发用例不覆盖极端积压。

## 2026-12-21 全枪双向续查（#3317，`a5257117b`）

同机隔离 UDP，seed 892748981，wire255/compat410。只改实验室，未部署、未用 WINDOW。证据在本机 `C:/workbase/etg-full410-results/`。`headless.csv` 保留 765 行实际方向记录；`guns379.csv` 按目录列出 379 对及来源。用 `python -I -B -X utf8 etg-test-lab/sweep/gun_coverage.py --out <新CSV> <各独立扫测目录...>` 读原双端事件、报告及检查点；同一方向多次实测并列，未执行不填结果，非新门禁。无头和桌面分开导出。

- `runs/yari_*` 两个方向单列。其余用 `sweep/run_sweep.ps1 -Ids <清单> -Directions Both -ShardSize 48 -ShotTrace`，中止后独立进程续未执行项，`scan_001`–`026` 主扫，`027`–`040` 补客发。040 启动超时，未进入第一枪，保留失败；`resume_*` 续最后六个客发和夹具例外。86/89 自带枪冲突按枪手/悖论双向、177 按探针修正后双向、476 主发按一发资金修正后取数，其余均取首次原方向。不按颜色择优，不把单向拼成同片通过。
- 758 个方向均进入，358 把同片双向检查点完成；374 把双向实发且两端 `case_end`，其中局部 `legs.status` 取较差者 **291 GREEN / 34 RED / 49 YELLOW**。其余 5 把：251 双向各实发一枚，等静默前已换枪；574 攻击成功无普通弹体回调（原生斩击不等于射弹）；752–754 双向 `Gun.Initialize` 空引用。整枪原报告含整片否决取较差者 **80 GREEN / 131 RED / 168 YELLOW**，不等于有 131 个产品缺陷。未补勾 379 双向全完成。
- 351 个方向有 0x77，按片、枪、方向和 wire 对齐，1,436 个已发送均观测到 renderer 开启且有正 alpha，层均 22，无仅单端 wire。1,170 个能回连原生回调实例，剩余含衍生弹等，不宣称逐发完整。21 个方向有同视觉实例分时复用，观测帧跨度未交叠。无头不判相机；无 0x77 也不等于没弹，另有影枪、光束和近战。音频、Goop 和缺证不以局部尾窗抵扣。
- `desktop_10` 12 把、23 个方向（129 仅主发），126/126 个 0x77 至少一次进相机。10 水柱截图可见，远端光束与 Projectile 组件同对象，不能以两条路由当两发；29 附带 part 33 电弧，52 主发一枚回调却有 30 个 wire；387 冻结副弹无精灵。旧 `slinger_layer` 404 主发三弹模板 404/7/7，59→699 两 wire 同一视觉帧 3072–3077、3078–3086，不能补作本轮独立发射或删除数量负控。129/723 无头双向末次 0 弹体、1 网格，桌面 129 尾段 part 2 仍更新，顶点 128→64、末次仍进相机，保留残留 RED，不断言永久泄漏。
- `desktop_16` 主发 5 枚，8 秒末 wire 2/3/5 对应原生 `InitialTarget` 无目标，已行 81.0–83.9、射程 90，客机同三个 wire 仍在；无头主发 8/客发 9 枚末次分别剩 4/5。是原生尚未静默，不能据此认定副本超寿，未延后判据。`desktop_519` 本地 4 枚进相机，远端攻击成功 4 次但无实体见证；无头双向各 5 发同样无见证，转 #3319。
- `desktop_476` 主发资金 1→0 消费成功，和修夹具后无头主发一样无远端弹体见证，无头客发却有；17/511 双方能观测原生对象，但采样未见子渲染器，不等价于 519。续 #3320。桌面共 17 ID、28 方向、131/131 个 0x77 至少一次进相机，另有影枪等路线，未作逐帧等价判定。桌面原生错误等整批否决照留，非全枪画面、真实 Steam 或异地验收。

## 2026-12-21 逐弹和持续通电（#3315、#3316）

同机隔离、未用 WINDOW；以下目录均相对本轮独立树 `etg-test-lab/runs/`（本机归档 `C:/workbase/etg-guns410-results/runs/`）。完整门禁与局部观测分列，原始报告不改写。

- `sweep/run_sweep.ps1 -Ids '130,387,6,404,339,621,59' -Directions Both -Gunslinger -ShotTrace -Mode desktop`：`slinger_observe_gun_sweep` 修前 0x77 主发 7/17、客发 5/15 被相机看到（各 10 个 layer 10 从未可见，59 反向未执行）；`slinger_layer_gun_sweep` 修后 14 个方向完成，17/17、15/15 均见，59 反向走 shadow。七张客机主发截图均有弹体，不保证副弹材质、拖尾、数量或宽度逐帧一致。桌面总判 RED：含原生启动/材质等错误，387 冻结副弹没有原生精灵、404 两个鱼弹用模板 7，不能冒充同枪模板；59 两个 wire 先后用同一视觉实例（3072–3077、3078–3086），保留复用告警。旧检查点路径失败及探针崩溃不作产品证据。
- `sweep/run_gun_goop.ps1 -Sustained`：隔离双方各加 20 甲，仍受伤；只延长 608 两方向至 6 秒，每 0.5 秒请求并核实松手前 11 次回执，两端各自核在场带电水，不作跨帧等量判定。原 `hold_full_before` 主发掉电，`hold_live` 无头十项及两组持射过，停火后主发 698、客发 722 格；`hold_desktop` 两方向 608 持射及停火过，截图 3/9 可查，后续 196 主发 5 秒内未静默，客发未验，整批 RED。未放宽静默或错误判据。

- `pilot_layer_gun_sweep` 飞行员/陆战队员无头双向 6 GREEN、387 RED（两端各 2 个 wire 均到，只有 1 个原枪模板见证）。`slinger_headless_gun_sweep` 枪手/悖论同样 14 个方向，5 次 `select_idle` 缺片段经两个日志入口触发 10 个否决，整批 RED。`short_live` 原短射双向十项 GREEN。持射复算额外拒绝同帧补采和跨越下一次请求、松手屏障；用同机单调时钟与明确采样号，不作近邻配对。地面初始清空和水类型验收沿用原门禁。修前掉电仍 RED。
- `all379_layer_gun_sweep` 在 8 弓自动装填止步。按原生 `CeaseAttack` 单发条件允许装填中断静默计数，仍须装填结束后三次清空和尾段无复发。`all379_reload_gun_sweep` 弓两方向均见装填结束、静默成立；前 15 把完成双向流程，10 数量缺证。16 Yari 主发 8 枚，客机 8 个 0x77 见证，8 秒后主端仍有可绘制物、客端仍有 5 个 0x77，未获静默。未强杀，16 反向和本批其余 363 把未执行，整表 379 YELLOW，不等于全测或 379 项产品错误。#3317 续查。

## 积液过期离滩（#3570）

[接触回归](support/native-reference/World/test_friendly_goop_poison.ps1) 以寿命归零、尚未删格为输入，执行原版位置判定、接触及移速效果进出逻辑。基线 `150e39342` 在主机和客机本地玩家模拟中，敌方格与免伤友方格均残留接触，重入漏施加，共 8 败。修后当次移除一次，停留无重复移除或补伤，重入同管理器的有效格再次施加。仅离线，未实机、未用 WINDOW。

## 友方毒液上的毒槽衰减（#3526）

[定向回归](support/native-reference/World/test_friendly_goop_poison.ps1) 传 `-GameRoot` 和 `-NativeRoot`（反编译目录）。HarmonyX 离线执行原版接触循环和 `LateUpdate` 的毒槽分支，记录 `DoGoopEffect` 调用。主机与客机本地玩家分别模拟，每步 0.25 秒。关闭友伤后，从敌方毒液走到同种友方毒液上两步，基线 `ff79cc82a` 毒槽停在 0.25，重入敌方毒液第 4 步就触发毒伤。修后降至 0.125、0，第 5 步才触发。保留积液接触与离滩清理，离地、开启友伤和单机对照通过。未实机，未用 WINDOW。

## 矿车换乘乱序（#3577）

[矿车回归](offline/Session/test_minecart_session_prefix.ps1) 用联机主机生成两辆车的状态，客机按新车上座、旧车迟到心跳、旧车交接顺序接收。基线 89617c7633c 共 3 败。修后新车先到即可驾驶，旧车只保留接任者，回换可坐副座。传输、车体和设备为离线替身，未实机、未用 WINDOW。

## 既有无头记录

> 基准目录：`etg-test-lab/catalog/catalog.json`（SHA-256 `0e28c35beeb1fc3f9494f2635b35424e5d50a039b8bbb529013c39411ae1f52e`）
> 下列实测均为无头 Host + Client 双开；本次按 `runs/` 现有清单、双端事件和报告核对，未重新启动游戏。`hostExit=0`、`clientExit=0`、`RESIDUAL_ETG=0` 且 `runnerError` 为空只说明运行正常。用例与整批分别记账；历史复算单列，不覆盖原报告。无头证据不代表画面、听感或完整剧情验收。

---

## 一、已完成情况

### 1. 枪械（`guns`：目录 379）
- **状态**：已完成全量基线扫描、Client 弹道/激光同步观测与复测修复。
- **关键提交**：`775a0e8b`、`5ef427d5`、`d33f33ed`（含 `-Pilot10` 回归 `10/10 GREEN`）。
- **结论**：379 把枪械基线与 Client 同步链路验证完成，核心问题已收敛。

### 2. 枪械协同（`synergies`：目录 440 / `synergyProcessors`：386）
- **状态**：已完成运行时协同目录导出、同 ID 协同 `0x77` 强制中继修复与三大核心套件实测。
- **关键提交**：`3620d606`、`4274c5c3`、`81220a07`（`NeedsSynergyRelay` + `-2 - id` 强制中继编码）、`d33f33ed`。
- **实测结果**：
  - `Golden12`（12 项）：**12 GREEN / 0 YELLOW / 0 RED**
  - `CoreMechanisms`（46 项：DualWield / GunForme / Hovering / Reload / Beam）：**39 GREEN / 6 YELLOW / 1 RED**
  - `Transform`（TransformGun，73 项，3 分片）：**70 GREEN / 1 YELLOW / 2 RED**
- **历史遗留协同 10/10 GREEN**：按协同索引去重，原报告 9 项 + `#228` 历史复算 1 项。分母是 `CoreMechanisms` 和 `Transform` 首轮非绿的 7 + 3 项，不是全部 440 项。
  - `20261215_231119_992_synergy_sweep` 原报告 **3 GREEN / 2 YELLOW / 1 RED**：`#347 #MASTER_CHIEF`、`#326 #BUSTERGUN`、`#229 #DESTINY` 通过，`#182/#369` 缺客机音效证据，`#228 #INSECTKINGDOM` 被误判为缺少 `176→739` 变枪。
  - **`#228` 历史复算 GREEN**：目录和 `analyze_synergy_sweep.py` 将该变枪归于 `#373`。`#228` 是悬浮枪，Host seq 295 与 Client seq 147 均记录 1 个悬浮体，客机有 `#176` 的 `shot77`。因此该批复算为 **4 GREEN / 2 YELLOW**，不是一次新实跑。
  - `20261216_020526_292_synergy_sweep`（94.54s）**2/2 GREEN**：`#182 #CRASHBUSTER`、`#369 #CEREBRAL_BROS` 的 Host 循环音效连续两轮均已结束；Client seq 125 / 146 分别有 `shadow_wwise_suppressed` 证据，判为 `N/A_EXPECTED_SILENT`，不是以缺失事件代替静音。
  - `20261216_101117_086_synergy_sweep`（123.60s）**4/4 GREEN**：`145:169:474` 配对 6 个子光束网格；`230:123:421` 受伤触发和 `290:18:69` 主动道具触发的悬浮枪峰值分别为 3、1；`437:58:593` 换弹触发 1 个悬浮体，客机见 `#593` 的 4 次 `shot77`。

### 3. 同伴与环绕物（`PassivesCompanions`：22 项可执行 / 2 项隔离）
- **状态**：已完成全量扫描，并完成 `PlayerOrbitalFollower` 同步缺口修复与全绿复测。
- **隔离项**：`#451 Pig`（防死消耗型）、`#664 Baby Good Mimic`（需模仿目标夹具）。
- **#3517 跟随物离线回归**：`offline/Diagnostics/test_wf3_orbital_owner_alloc.ps1` 以原件、拟态复制体和枪械跟随物为输入，原实现仅登记原件。修复后主客席位各发三条，接收端按物品和处理器槽还原，覆盖复制体移除、切层重建、错模板与未知实例。原生资源核对了 232、664、563，实机隔离项保留。
- **修复内容**（`src/EtgMultiplayerCompanions.cs`）：
  - 在 `RefreshLocalCompanions()` 增加 `player.trailOrbitals`（`PlayerOrbitalFollower`）采集与 `m_extantOrbital` 精确归属。
  - 在 `CompanionItemPrefab()` 增加 `OrbitalFollowerPrefab` / `UpgradeOrbitalFollowerPrefab` 解析。
  - 在 `ReadLocalCompanionState()` 增加 `PlayerOrbitalFollower` 位置/贴图/动画读取。
  - 在 `EnsureCompanionReplicaHooks()` 增加 `PlayerOrbitalFollower.OnDestroy` 无主副本保护前缀，防止销毁时 `m_owner` 空引用。
- **实测结果**：
  - 修复前：`20 GREEN / 0 YELLOW / 2 RED`（`#232 Space Friend`、`#249 Owl` 未在 Client 生成代理）。
  - 修复后复测：**22 GREEN / 0 YELLOW / 0 RED**（153.24s，全部 `spawn=1, destroy=1`）。
- **Batch 16 同伴专项：4/4 GREEN（精确白名单内存复算），共六个实体。** `20261216_114704_017_companion_sweep`（116.97s）双端每例 `visibleSamples=5, retired=true, status=ok`，wire 配对：`SimpleTurtle` 1、`PortableTurret` 53、`GatlingGull_Summon` 2、`Payday_Shoot/Block/Stun` 分别 3/4/5。Payday 同持 #607/#605/#625，未启动 Drill。
  - 原报告仍为 **RED**：Payday 窗口内 Host seq 340/341 同时记录原版 `PlayerController.RegisterAttachedObject` 的 `FAILED TO FIND ATTACHPOINT center ON PLAYER`。复算白名单只置为非阻断这两条精确正文、无堆栈的 BepInEx/Unity 重复记录；其余证据与错误规则不变。未改原日志、报告或分析器，不代表附着点效果、其他错误或完整作战通过。

### 4. 主动道具（`active_items`：目录 71 / 54 项可执行 / 17 项隔离）
- **状态**：已完成 Client→Host 反向触发模式（`-ActorRole Client`）与全量 54 项 3 分片实测。
- **隔离项（17 项）**：楼层传送/换房/开箱/剧情/不可逆改背包类（`306, 449, 573, 625, 356, 239, 276, 485, 291, 637, 77, 525, 412, 351, 409, 272, 203`）。
- **实测结果（3 分片，每片 18 项，耗时 133.7s–135.4s）**：
  - 分片 0/3：`1 GREEN / 16 YELLOW / 1 RED`
  - 分片 1/3：`2 GREEN / 16 YELLOW / 0 RED`
  - 分片 2/3：`4 GREEN / 14 YELLOW / 0 RED`
  - **首轮基线（54 项）**：`7 GREEN / 46 YELLOW / 1 RED`。
  - **升级探针与夹具后复测（#2409，接入二段按键、`SendEnvironmentAck`、`SendBlankAck` 与 `-TargetMode enemy` 靶敌夹具）**：
    - 批次 1（20 项世界/投掷/瞄准/空响弹主动，run `20261215_194436_262`）：**14 GREEN / 6 YELLOW / 0 RED**（164.48s）
    - 批次 2（4 项带靶敌主动 `-TargetMode enemy`，run `20261215_194722_463`）：**4 GREEN / 0 YELLOW / 0 RED**（128.03s，`#448 Boomerang`、`#320 Ticket`、`#206 Charm Horn`、`#439 Bracket Key`）
    - 批次 3（5 项终检 + 黑洞隔离复跑，runs `20261215_195552_588`、`20261215_195958_276`）：新增 **3 GREEN**（`#136 C4` 二段引爆 `envAck=1`、`#155 Singularity` `bhUplink=40`、`#205 Poison Vial` `envAck=1`），并在 `DriverPlugin.cs` 增加每项后 `BlackHoleDoer` 清理防止跨项串扰。
  - **最终累计已验证 GREEN（27 项，#2409 已收口关闭）**：首轮 7 项（`#447`、`#201`、`#644`、`#65`、`#237`、`#411`、`#662`）+ 复测新增 20 项（`#242`、`#252`、`#443`、`#66`、`#71`、`#108`、`#109`、`#136`、`#155`、`#205`、`#206`、`#234`、`#308`、`#366`、`#438`、`#460`、`#499`、`#448`、`#320`、`#439`）。
  - **最终盘点结论与修复闭环**：
    - **`#432 Jar of Bees`（#2416，已修复关单 `e0219ad0`）**：Client/Host 双端复测 GREEN（`hostShotsReceived: 0→52`、`shot77=16`，`#205/#366` 无回归）。
    - **`#820 Shadow Clone`（#2417，已修复关单 `b96a283c`）**：新增 kind 5 视觉代理与 `CloneShotSource820` 派生弹幕同步，Client/Host 双端复测 GREEN（`paired_lifecycle=1`）。
    - **已验证 GREEN 累计 29 项**（含 `#432` 与 `#820`），主线同步缺口已清零。
    - **已有钩子但需特殊实战条件（4 项）**：`#403 Melted Rock`（已接入 `ActiveProfileCorpseBlast`，待常规击杀落尸夹具）、`#643 Daruma`（闪避近弹）、`#663 Resourceful Sack`（吞弹充能）、`#558 Bottle`（房内拾取物）。
    - **纯本地/其他状态包承载（20 项）**：自回血/护甲/数值 Buff/隐身/飞行等，以及 `#224 Blank`（进入 `player.Blanks`）。

### 5. 全量敌人（`enemies`：目录 189 = 151 项常规 + 38 项原排除）
- **状态**：已完成常规 151 项（5 分片）与原排除 38 项（2 批：非宝箱怪 28 项 + 宝箱怪/炮塔 10 项）全量双开实测。
- **常规 151 项首轮（5 分片，每片 30–31 项，耗时 133.7s–135.1s）**：**148 GREEN / 3 YELLOW / 0 RED**
  - **首轮 3 YELLOW**：`FleshCubeGuy`、`GrenadeGuy` 退场前未取得有效样本；`BulletML_Mule_For_Dave` 缺少客机可见证据。
- **原排除 38 项（#2410 实测，2 批）**：
  - 非宝箱怪排除敌人 28 项（`20261215_200929_367_enemy_sweep_NormalEnemies_s0of1`，144.52s）：**27 GREEN / 1 YELLOW / 0 RED**；后续 `BossFinalRobot_Critter01` 单跑复测（`20261215_233547_143_enemy_sweep_Pilot_s0of1`，90.44s）**GREEN**。
  - 宝箱怪与炮塔 10 项（`20261215_201155_926_enemy_sweep_NormalEnemies_s0of1`，127.55s）：**10 GREEN / 0 YELLOW / 0 RED**（6 类箱怪 + `PedestalMimic` + `WallMimic` + 2 类 `Tutorial_Gun_Turret` 全绿）。
- **定向复测**：`20261216_104528_844_enemy_sweep_Pilot_s0of1`（107.96s），整批 **2 GREEN / 1 YELLOW / 0 RED**。
  - 短生命周期两项 **2/2 GREEN**：`FleshCubeGuy`（wire 53、6 个样本）与 `GrenadeGuy`（wire 54、7 个样本）均见子渲染器和动画帧变化。
  - `BulletML_Mule_For_Dave`（wire 55）仍为 **YELLOW**。绑定时两端 `rendererEnabled=0`；随后 5 次 `enemy_probe_renderer_sample`（ordinal 1–5）均为 Host `authorityVisible=true, rendererEnabled=1`，Client `authorityVisible=false, rendererEnabled=0`。不能据此认定为无可见资源的占位体。
- **Batch 14–16 补绿**：`20261216_111846_472_enemy_sweep_Pilot_s0of1`（95.85s）Mule **1/1 GREEN**；P1 阴影同步后 `20261216_113936_047_enemy_sweep_Pilot_s0of1`（94.67s）复测 **1/1 GREEN**。两次均为 wire 53、报告 6 个样本并见子贴图与帧变化；探针独立记录绑定后双端各 5 次 `rendererActiveEnabled=1`。客机该字段为子树渲染计数，不能当作身体 `authorityVisible=true`。
  - P1 复用 `0xC3 PartShadow` 镜像 Mule 原生阴影可见位，不强制显示身体。后次 `client.BepInEx.log` 的合并子包汇总有 4 个 `0xC3`；该计数是整局收包旁证，不能逐包关联到 wire 53。
- **全量敌人 189/189 GREEN**：由归档报告与目录 `myGuid` 去重核对，常规 151/151 + 原排除 38/38；两次 Mule 实跑只计同一项。上述旧批 YELLOW 保留为历史，不计当前缺口。

### 6. Boss 扫测（`bosses`：可玩 37/37 GREEN，目录 37/38 GREEN，1 N/A）
- **通用 Boss 试点（6/6 GREEN）**：`20261215_190526_175_enemy_sweep_BossesPilot_s0of1`（103.57s），覆盖 `Beholster`、`GatlingGull`、`BulletKing`、`Blobulord`、`Meduzi`、`GiantPowderskull`。
- **标准竞技场 Boss 扩展批次（14 项，`20261215_200739_217_enemy_sweep_BossesPilot_s0of1`，108.41s）**：**11 GREEN / 1 YELLOW / 2 RED**
  - **+11 GREEN**：`Bashellisk`、`BulletBishop`、`BulletBrosSmiley`、`HighPriest`、`ManfredsRival`、`MineFlayer`、`OldBulletKing`、`Psychoman`、`TankTreader`、`TutorialKnightBeastMode`、`Shopkeep_Boss`。
  - **该批次 1 YELLOW**：`BulletBrosShades`；后续单跑复算见下表。
- **专项补绿（+3 GREEN）**：
  - `Lich`（`20261215_205510_512_enemy_sweep_Pilot_s0of1`，104.97s）：**GREEN**（`wireId=53, bindMs=429, samples=5, sprite=True`）。
  - `BunkerBoss`（`20261215_230718_912_enemy_sweep_Pilot_s0of1`，103.06s）：**GREEN**（`wireId=53, samples=6, child=True`；同批另有 2 YELLOW）。
  - `BossDoorMimic`（`20261215_233403_487_enemy_sweep_Pilot_s0of1`，102.2s，接入非死亡退场与 `EtgmDeathFx_` 自然销毁等待）：**GREEN**。
- **12 月 16 日补测与归档复算（+7 GREEN）**：

  | 目录实体 | 归档（`runs/`） | 用时 | 判定及证据范围 |
  |---|---|---:|---|
  | `BulletBrosShades` | `20261216_001205_130_enemy_sweep_Pilot_s0of1` | 98.42s | 原归档 YELLOW；只对本 GUID 精确识别 `VFX_BulletBros_ShadesShades(Clone)` 为装饰后，按事件在内存复算 GREEN；未改原报告 |
  | `BossFinalConvict` | `20261216_005238_351_enemy_sweep_Pilot_s0of1` | 88.96s | GREEN |
  | `BossFinalBullet_Agunim` | `20261216_005408_596_enemy_sweep_Pilot_s0of1` | 87.18s | GREEN；`EtgMultiplayerPastScene.cs` 修正非 `fs_bullet` 场景误保留身体，仅证普通退场，不代替 Bullet Past 过场验收 |
  | `BossFinalBullet_Gunon` | `20261216_005537_027_enemy_sweep_Pilot_s0of1` | 90.03s | GREEN |
  | `ResourcefulRat_Boss` | `20261216_005708_388_enemy_sweep_Pilot_s0of1` | 89.87s | GREEN |
  | `BossFinalGuide` | `20261216_005839_523_enemy_sweep_Pilot_s0of1` | 87.86s | GREEN |
  | `BossFinalRobot` | `20261216_010008_641_enemy_sweep_Pilot_s0of1` | 88.45s | GREEN；不是敌人目录的 `BossFinalRobot_Critter01` |

- **12 月 16 日新增双端实测（+6 GREEN）**：

  | 目录实体 | 归档（`runs/`） | 用时 | 判定及证据范围 |
  |---|---|---:|---|
  | `BossFinalMarine` | `20261216_082548_397_enemy_sweep_Pilot_s0of1` | 89.52s | 1/1 GREEN；普通 1 层生命周期，wire 53、6 个样本、子渲染器可见，不代表 Marine Past 剧情 |
  | `Helicopter` | `20261216_082719_336_boss_arena_large_arena_41ee1c85` | 81.17s | 1/1 GREEN；独立 40×30 夹具，wire 0/0 |
  | `MetalGearRat` | `20261216_082908_953_boss_arena_large_arena` | 79.86s | 1/1 GREEN；独立 40×30 夹具，wire 0/0 |
  | `BossFinalRogue` | `20261216_094343_328_boss_arena_past_pilot` | 133.49s | 1/1 GREEN；`fs_pilot / Pilot_End_Room`，wire 0/0 |
  | `DemonWall` | `20261216_094558_770_boss_arena_catacombs_f3b04a06` | 121.08s | GREEN；`tt_catacombs`，wire 51/51 |
  | `BossStatuesDummy`（Kill Pillars） | `20261216_094558_770_boss_arena_catacombs_3f11bbbc` | 136.34s | GREEN；四体 wire 46–49 逐一配对，只计 1 项 |

  以上五次 `boss_arena_sweep` 各体均有双端 5/5 可见样本并退役。后两次双开的合并报告在 `20261216_094558_770_boss_arena_catacombs/boss_arena_summary.json`，**2/2 GREEN**，不另计次数。

- **历史普通房夹具阻断（原 YELLOW，均未生成）**：`MetalGearRat`（`20261216_010138_326_enemy_sweep_Pilot_s0of1`，主机 seq232：`FOOTPRINT_UNVERIFIED`、`footprintSource=groundNotManual`）；`Helicopter`（`20261216_010307_408_enemy_sweep_Pilot_s0of1`，主机 seq233：占地 `10×12`，Entrance `20×20`，99/99 个候选矩形先被主机距离约束拒绝，`rejectHost=99` / `validRectangles=0`，未证明房间地面不可用）。

- **原生阶段链复测（5 个阶段 GREEN，新增 4 个目录实体）**：
  - `20261216_103943_350_boss_arena_forge`（164.85s）**2/2 GREEN**：`DraGun` → `AdvancedDraGun`，双端 wire 依次为 31、87；进阶形态的同步资源为 `etgm-dragun-advanced`。
  - `20261216_105946_549_boss_arena_bullethell`（177.74s）**3/3 GREEN**：修复 `TickEnemyGhosts` 解除停放时的过期清理后，`Lich` → `Megalich` → `Infinilich` 双端 wire 依次为 121、122、123。`Lich` 已有普通房 GREEN，此次只新增后两项。
  - 两次报告均按实体配对，每阶段双端可见样本 5/5，实体、房间注册与 wire 均已退役。夹具以受控伤害等方式推进阶段，不等于正常战斗通关。
  - 保留早期 **YELLOW**：`20261216_083353_621_boss_arena_forge` 缺 DraGun 房间放置对象；`20261216_083536_797_boss_arena_bullethell` 缺阶段房或控制器锚点。后续复测不改写这两份报告。
- **累计可玩 37/37 GREEN，目录 37/38 GREEN**：按 `myGuid` 去重，原报告 36 项 + `BulletBrosShades` 历史复算 1 项。`_BossTemplate` 无 `encounterGuid`，只计入目录，标 **N/A**。普通房结果只证明对应的生命周期。

### 7. 全量被动道具（`PassivesAll`：194 项可执行 / 25 项隔离）
- **状态**：已完成全量 194 项可还原被动道具双开扫测（6 分片 + 补跑 Pilot 初始被动隔离后的 36 项）。
- **隔离项补充（共 25 项）**：
  - 剧情/防死/不可逆变更类（15 项）：`Clone`、`GunSoul`、`Pig`、`RatNotes`、`RatKey`、`MasterRounds`、`BabyGoodMimic` 等。
  - 自毁型地图/蓝图与 Sprun（8 项）：`137, 296, 418, 429, 497, 501, 575, 578`。
  - Pilot 初始自带被动（2 项）：`#187 Disarming Personality`、`#473 Hidden Compartment`（Host 默认角色自带，重复发放无法还原初始列表；发弹同步本身已实测正常）。
- **实测结果**：
  - 分片 0/6（`20261215_190721_513`）：`33 GREEN / 0 YELLOW / 0 RED`（186.61s）
  - 分片 1/6（`20261215_191029_748`，#187 前）：`5 GREEN`
  - 分片 2/6（`20261215_191223_945`，#473 前）：`23 GREEN`
  - 分片 3/6（`20261215_191505_910`）：`33 GREEN / 0 YELLOW / 0 RED`（186.53s）
  - 分片 4/6（`20261215_191814_007`）：`32 GREEN / 0 YELLOW / 0 RED`（181.97s）
  - 分片 5/6（`20261215_192117_440`）：`32 GREEN / 0 YELLOW / 0 RED`（182.73s）
  - 剩余 36 项补跑（`20261215_192514_524`）：`36 GREEN / 0 YELLOW / 0 RED`（195.13s）
  - **合计 194 项**：**194 GREEN / 0 YELLOW / 0 RED（100% GREEN）**

### 8. 地面拾取物、神龛、SellPit、普通锁箱与商店（#2411）
- **`other_pickups` 累计 12/18 GREEN**：按 `pickupObjectId` 去重，阶段数不等于种类数。
  - 首两批 8 种：`#67` 钥匙、`#68` 铜币、`#73` 半心、`#120` 护甲、`#78` 弹药（`20261215_205656_885_pickup_sweep`，138.04s，含满容量对照 **14/14 阶段 GREEN**）；另有 `#70 Coin_Silver`、`#74 Coin_Gold`、`#85 FullHeart`（`20261216_001006_116_pickup_sweep`，117.38s，**6/6 阶段 GREEN**）。
  - `20261216_020854_712_pickup_sweep`（89.93s）：`#297 Coin_Meta` **1/1 GREEN**，同一枚币先后由 Host、Client 各入个人账一次，团队账无增量。
  - `20261216_024659_220_pickup_sweep`（115.15s）：`#600 Ammo_Pickup_Spread` **4/4**（含双端满弹对照）和 `#727 RatKeyPickup` **2/2**（个人鼠钥匙），两种合计 **6/6 GREEN**。同批 `#147` 两阶段缺 `pickup_key_native`、预制体数量和公共池版本证据，**原整批仍为 YELLOW（6G/2Y/0R）**。
  - `20261216_082229_932_pickup_sweep`（91.97s）：`#147 KeyBullet Placeable` **2/2 GREEN**。Mod 共享钥匙修复后复测：`src/EtgMultiplayerSharedKeysCore.cs` 将 `#147` 与 `#67` 纳入普通共享钥匙，`src/EtgMultiplayerSharedKeys.cs` 按实例或预制体识别并按 netId 去重入账。两端 `pickup_key_native` 均显示公共池与普通钥匙 `1→2→3`、版本 `0→1→2`，鼠钥匙保持 0，地面视图退役。
  - `20261216_104718_318_pickup_sweep`（103.29s）：`#600 Ammo_Pickup_Spread` 队友 20% 分弹 **4/4 GREEN**（双向拾取与满弹对照），不新增拾取物种类。观察方两把有限弹药枪的缺弹量均比分弹量多 1 发，实收 `floor(capacity * 0.20)`：Host 拾取时 Client 分别 +30 / +100（容量 150 / 500），Client 拾取时 Host 分别 +33 / +110（容量 165 / 550）。两次拾取方满弹对照中，未满弹队友均 +0。
  - **余 6 种**：`#76`、`#173`、`#392`、`#415`、`#416`、`#654` 需各自任务或持有物夹具。
- **`shop_sweep` 4/4 GREEN**（`20261216_094159_311_shop_sweep`，102.31s）：`shop_insuff_shells` 余额不足拒付；`shop_buy_dedup` 同帧重复购买只结算一次；`shop_key_buy` 买普通钥匙后公共池和版本各 +1；`shop_flynt_keypay` 从 0 钥匙拒付到夹具补 1 后预留、提交。货架和钱包独立，不含预留后回滚；四例不另计入拾取物或 NPC 目录。
- **`shrine_sell_sweep` GREEN**（`20261215_232918_008_shrine_sell_sweep`，108.52s）：Cleanse（4 壳拒付、5 壳清诅咒、终端 ACK 重放去重）与 SellPit（修复正向 DropAck 未销毁非活动 `DebrisObject` 父壳；`netId=1, operation=1, itemId=51, expected=16`）两例均 GREEN。
- **`chest_key_sweep` GREEN**（`20261216_012717_392_chest_key_sweep`，88.92s；前次 `20261216_005022_886_chest_key_sweep` 同绿）：普通 C 箱，客机同帧两次原生 `Chest.Interact` 合并去重；主机一次开箱、一次扣公共钥匙，余额 `1→0`、版本 `0→1`；且通过严格主机 `DetermineContents >= 1` 正对照与客机 `== 0` 校验。
- **`chest_key_sweep -MimicWood` GREEN**（`20261216_110246_103_chest_key_sweep`，95.10s）：锁定 D 箱原生转为 `Mimic_Wood`（`2ebf8ef6728648089babb507dec4edb7`），不是直接生成敌人。客机两次交互共用 `txn=4`，公共钥匙只扣一次（余额 `1→0`、版本 `0→1`），主机原生生成与抽取掉落各 1 次，客机均为 0。
  - 双端 `chest_mimic_terminal`（Host seq 248 / Client seq 119）均为 `status=12`，源箱销毁、注销并释放占格，箱怪绑定同一 wire 53；`chest_mimic_retired`（250 / 122）确认两端实体销毁、注销及 wire 退役。状态 12 来自终态事件，未捕获 `0x7D` 状态 12 包。只验木箱怪，不重复计入敌人目录。
- **`shrine_pair_sweep` 整套 GREEN**（`20261216_012545_133_shrine_pair_sweep`，90.78s，`yv_case: GREEN` + `glass_case: GREEN`，exit=0）：在接入 `shrine_ledger`（`slot/binding/txn` + 0x97 授权早于生效 + Glass 重试 `Spent`）、`0x9F endsAccepted` 逐键验收与原版 `PlayerOrbital.Initialize`（`^new orbital tier: \d+ and index: \d+$`）精确白名单后实机整套 GREEN。

- **Batch 15 `shrine_pair_sweep -Extra`：6 GREEN / 2 YELLOW，聚合 YELLOW**（`20261216_113745_873_shrine_pair_sweep`，108.64s）。六个 GREEN 为 YV/Glass、Ammo 客机/主机、Dice 客机/主机。Ammo 验证免费、使用者总补弹和诅咒 `+3.5`、双方已用；不证明逐枪补满。Dice 只验原生激活与双方已用。
  - `extra_blank_client`：Host/Client 见 txn 6、主机掷点与 0x97 Granted（`flags=11`），未关联到同一双端奖励宝箱及退役。`extra_blank_host`：双方报 `Peer fixture footprint unavailable: extra_blank_host`，未执行主机用例。两项均不计覆盖，不能据整批进程正常退出改判 GREEN。

### 9. 目录互斥分类（#2411）
下列为 [Wave S9 Task3 设计盘点](./runs/dot_wave_s9_task3_2411_design.md)，类别计数不是通过数；新实测状态见上节。

- **`npcs_and_encounters` 62**：历史 GREEN 2（Cleanse、SellPit）；其余神龛组 13（含 YV、Glass，不另加计）；Forge Hammer / Super Reaper 2；个人吃枪机 2；Tutorial Knight 教学 10；大厅/模式 10；Shortcut Sherpa 8；Jailed 6；Pilot/Soldier 结局房 2；特殊遭遇 7（ManfredRival_001、两种 ResourcefulRat、Blacksmith_Forge、Sorceress_Gang、LedgeGoblin_Dungeon、Truth_Knower）。普通 Chest / ShopItemController 不占这 62，分流也不等于纯单机。
- **`other_actors` 30**：28 个 Companions + 2 个 Fakery。`PassivesCompanions` 22 GREEN 中有 10 个本目录 actor（Dog、SuperSpaceTurtle、R22、Cop、Blanky、Dog_Past #492、Cucco、SackKnight、Turkey、BabyShelleton），另 12 个环绕物不计。Batch 16 新增 6 个同伴 actor 的双端证据（见 §3 精确白名单复算）；其他套件旁证 1（Phoenix）；隔离 2（Pig、BabyGoodMimic）；待证 9（Cop_Robo、Pigunon、SuperSpaceTurtle_Xtreme_Synergy、Puppy、Blankford、BulletMan_Friendly、HungryHungryCaterpillar、Raccoon、Puppy_Wolf）；Fakery 2（BulletManEyepatch、BandanaFakery，未证纯单机或已覆盖）。

### 10. Batch 11–13：协议与 Mod 修复

- **共享钥匙准入**：`PluginVersion = "0.409.0"`，协议兼容号 `ProtocolCompatibilityVersion = 409`（源码常量为 `WireProtocol.CompatibilityRevision`），内包 `WireProtocol.Revision = 255` 不变。`#147` 改走团队钥匙账本后，Hello 与入队校验拒绝兼容号不符的端，避免新旧端按不同规则结算。
- **版本边界**：本批 4 项协同与此前 `#147` 的双端加载日志为 `0.408.0`；本批 Forge、Bullet Hell、敌人、`#600` 和木箱怪均为 `0.409.0`。这些是同版本双开，不是混版拒绝实测。
- **敌人副本过期清理**：`src/EtgMultiplayerMod.cs` 的 `TickEnemyGhosts` 对已采样且未终止的副本，以最近收包、创建和解除停放时间的最大值判断超时，不改真实收包时间。停放过且尚未收到首个姿态的非终态副本继续等待，避免预载阶段体刚恢复就被旧缓存时间戳误删。

### #3290：定时墙面机关弹体重复（2026-12-21）

`etgm-trap-sync/etg-test-lab/runs/`，基线 `fab356529` 与修后独立构建。同机 UDP 隔离，`ETG_LAB_PROJECTILE_TRAP=1`，`run_e2e_duo.ps1 -Scenario enemy_sweep -Seed 892748981 -TimeoutSec 210 -SkipCompare`，显式候选、模式与独占目录。`python -I -B -X utf8 sweep/analyze_projectile_traps.py [--baseline] runs/<目录>`，旧版用 `--baseline` 要求实际复现。仅一层入口同房，两端按相同房间格原生放置两只 `Forge_Face_ShootsEast`，原生 Timer 间隔 1 秒，持续 9 秒后停夹具机关，再等 4 秒让弹体自然结束。未改伤害、弹速、网络或玩家位置。

STRICT 按网络 ID 核主机原生归属、两端活动渲染器、资源字段和水平弹道。客机另查 `TrapOwner` 对应本次机关、无网络映射、渲染器和刚体都启用的本地弹；连续观察到时记录同一客机帧同弹道的网络副本 ID 及两实例坐标，证明共存而非推断两者属于同一发。未用 WINDOW，不比较两端时钟或宣称逐帧坐标一致。

| 运行 | 主机发射 / 客机匹配 | 客机额外本地弹 / 同帧共存实例 | 客机抑制 | 主/客日志错误 |
|---|---:|---:|---:|---:|
| `trap_before_d3d` 旧桌面 | 18 / 18 | 18 / 18 | 0 | 36 / 30 |
| `trap_fixed_headless` 修后无头 | 18 / 18 | 0 / 0 | 18 | 0 / 0 |
| `trap_fixed_desktop` 修后桌面 | 18 / 18 | 0 / 0 | 18 | 36 / 30 |

旧桌面客机帧 961，同道位置 (112.77507,194.5625) 与网络弹 1 (112.375,194.5625)。以上双端 `scenario_done`、退出 0、弹体与进程无残留。初次 `trap_baseline` 无头已见 18 个额外可碰撞实例，未逐对记录同帧位置；补观测时 `trap_before_desktop` 首次夹具字典调用编译失败，未启动。桌面全日志仍非绿。未实测命中扣血、异房、其他机关、资源缺失、弱网或 Steam 四人；不把弹体结果当作所有机关、特效或像素通过。

`offline/World/test_sync_2394_trap_reset.ps1` 增补生产采集与结算方法投影：单机、主机登记一次、客机无近期炮塔仍消除定时弹、解析失败放行、接触触发和炮塔双条件、主机远端邻房推进。旧桌面实测由正常检查拒绝；另在修后证据的内存副本中验证缺弹、错号、重复、错道、资源不符、来源不符、未收尾、未抑制以及无重叠却判旧版复现，9 项均拒绝。

### #3288：战利品（605 Loot Bag）受击钱包（2026-12-21）

`etgm-loot-check/etg-test-lab/runs/`，基线 `be0728571` 独立构建。同机隔离 UDP，`ETG_LAB_LOOT_BAG=1`，`run_e2e_duo.ps1 -Scenario enemy_sweep -Seed 892748981 -TimeoutSec 260 -SkipCompare`，显式候选、模式和独占目录。`python -I -B -X utf8 sweep/analyze_loot_bag.py runs/<目录>`，机制与 `sweep_gates.read_role` 原始错误分列。

一层入口，主客钱包只在开头预置 100/80，原生装备、普通半心伤害、移动接币。自捡对照让队友先走开，互捡在掉钱处接应，伤者走开；不改随机、吸附、拾取保护或寿命。两端同用例、同 coinId 查终态，不按帧配对，未用 WINDOW。每轮等 9 秒游戏时间，按实际拾取者统计，要求指定方向有回收，留币对照要求确有过期。逐轮验扣款=回收+过期，仅原主收到回收额，团队提交序号及金额不增，主机返款数、客机应用数吻合，地币、公告、申领和待回执清零。

早期运行（240 秒上限）：`bag_headless` 用 `RemovePassiveItem` 后重新装备，受击触发 `BankBagItem.HandlePlayerDamaged` 空引用，未完成；改为正常丢弃且不再重装。六组 `bag_touch` 无头 66 枚扣退各 126，代捡 50；`bag_desktop` 桌面 79 枚扣退各 123，代捡 72，原检查失败：客机逐帧地币列表漏见 51/52/53/78。独立核主机逐币返款及客机实际入账日志，四笔均有，不把漏采当漏退或回填通过。改用双方 `CoinTerminalLedger.SnapshotRecords()` 对齐最终 ID、状态，面额与实际拾取者取主机权威记录，新增留币对照。

最终两轮每格为**扣款 / 本人捡 / 队友捡 / 过期**（金额，不是枚数）。实际接触可能由两人分别完成；只看计划行走者会误判。

| 伤者与场景 | `bag_ledger_headless` | `bag_ledger_desktop`（D3D11） |
|---|---:|---:|
| 主机单持自捡 | 26 / 26 / 0 / 0 | 22 / 22 / 0 / 0 |
| 主机单持代捡 | 21 / 0 / 21 / 0 | 29 / 0 / 29 / 0 |
| 主机单持留币 | 23 / 0 / 0 / 23 | 19 / 0 / 1 / 18 |
| 双持主机受伤 | 22 / 0 / 22 / 0 | 24 / 0 / 24 / 0 |
| 双持客机受伤 | 12 / 11 / 1 / 0 | 23 / 1 / 22 / 0 |
| 客机单持自捡 | 12 / 12 / 0 / 0 | 24 / 24 / 0 / 0 |
| 客机单持代捡 | 20 / 17 / 3 / 0 | 12 / 10 / 2 / 0 |
| 合计 | 136 / 66 / 47 / 23 | 153 / 57 / 78 / 18 |

双方终态一致，分别 72、73 枚；两人钱包终值 77/80、82/80，团队提交均 0。另对照主机 61、63 条返款日志与客机 24、31 条实际入账日志，币号、面额、收款方向、拾取槽及次数均吻合。无头证据内存负控：帮捡者多 1、团队入账、重复币号、缺币、未发生互捡、错原主、挂起、重复计数、过期返款、终态不符 10 项均拒绝。

两轮双端 `scenario_done`、退出 0，无残留；**全日志非绿**：无头主客各 2 条 `FAILED TO FIND ATTACHPOINT center ON PLAYER`（同一挂点报错在两路记录），桌面主 38、客 32 条含挂点及启动等诊断，未豁免。未测挂件显示、注入丢包、断线重连、换层、真实 Steam、异地或四人，不能据此保证所有场景。

### #3281、#3285：分房寻路与易碎物空白弹（2026-12-21）

`etgm-room-ai/etg-test-lab/runs/`，旧版 `f61a4977b` 及本轮独立树构建；同机 UDP，`run_e2e_duo.ps1 -Scenario enemy_sweep -Seed 892748981 -TimeoutSec 200 -SkipCompare`，显式候选及独占目录。按原有 `ETG_LAB_BAT_ROUTE` 行走分房，受控原生生成，不改 AI。`python -I -B -X utf8 sweep/analyze_bat_route.py --require-motion runs/<目录>`；STRICT 同楼层、房间基址、GUID、wire、非零 sample 且客机 positionSeq 等于 sample，核网络坐标、片段和帧号，不判插值。未用 WINDOW。

| 运行 / 行走者 | 出生点 | 主机待机有路径 / 采样、实际移动、最高速 | 严格配对 / 不同坐标 | 主客 charge 采样 |
|---|---|---|---|---|
| base_away 旧无头 host | 125.25,187.5625 | 0/431、0、0 | 13/1 | 122/119 |
| final_away 无头 host | 125.25,187.5625 | 336/414、335、4 | 75/70 | 122/121 |
| final_same 无头 same | 124.25,196.5625 | 153/249、152、4 | 39/33 | 122/123 |
| final_reverse 无头 client | 124.25,178.5625 | 8/80、7、4 | 4/2 | 未见，短样本 |
| final_near 桌面 host-near | 124.25,196.5625 | 79/106、74、4 | 45/39 | 47/48 |

旧无头已进 charge 却原地不动，运动负控不能只看攻击。主机实际缓存 Y 上界 182；新版同点从未初始化的 (0,0) 转为 (103,190)–(131,205)，符合目标视口。四组 163 对无差，双端均无待机回跳；桌面客机可见 106 帧。离线投影覆盖原生值保留、失效视口和切换；未人工改变全局相机。初版分析器遇未绑定样本缺 clip 报错，改为单列而非当作待机。中间候选 `ai_away` 33 对无差，不并入最终数字。

**易碎物**：不设敌人列表和路线变量，设 `ETG_LAB_MINOR_BLANK=1`。主机走到邻房，原生默认罐受控复制，客机用原枪各射一次，按两端相同环境 ID 与 `OnBreakContext` 核破坏。驱动只在原随机调用返回后读取抽样值与计数，原值原样入栈，不强制概率。`python -I -B -X utf8 sweep/analyze_minor_blank.py [--baseline] runs/<目录>`。依次无协同、客机独持、双持、主机独持，原生激活实测用 152+321，未持时移除 321。下列 0 指没掷骰，正数是该次唯一抽样的计数。

- `base_minor` 旧无头：主机 0/0/1/1，客机 0/1/1/0；双持同一罐 1648588627 实际各抽一次。`minor_away`（中间候选）、`minor_both`、`minor_down` 修后主机 0/1/2/1，客机均 0，逐个客机射击成功、主客同 ID 均实破。
- 追加 `ETG_LAB_MINOR_BLANK_BURST=both` 或 `down`，每批 12 个原生罐，至真命中或 32 批止。仅此段为主机调用原生 `Break()`，不是客机射击；观察 `TriggerSilencer` 而非伪造特效。`minor_both` 双持 132 次，0.0119912643 命中 2% 而非 1%，主机原生 ForceBlank 一次，双方 (122.71875,200.3125) 各一。`minor_down` 正常伤害倒地主机后仍持有但不贡献，324 次均按客机一份，0.0047099595 命中；主机权威执行不借幽灵 ForceBlank，双方 (119.71875,200.8125) 各一。半径均 25，客机不破墙、不再抽样；不据样本量推断随机分布。未实测壁链或混版。

- `minor_desktop` 桌面同样 0/1/2/1，客机 0。`--require-requests` 核主机实际 `ApplyEnvironmentRequest`：客机独持、双持分别为槽 1 事务 2、3，均同 ID 且 Applied；无持有亦 Applied。主机独持罐只确认实破和抽样，无对应 Applied，另三条不同 ID 不配对。#509 手动路径静核原生 `Interact` → `TriggerFallInteracted` 清回调后落下，无 `Break` 调用。

七组最终专项均双方 `scenario_done`、进程退出 0、无残留。五组无头按 `read_role` 错误 0，两个桌面运行各有主 36、客 30 条诊断（包括镜像），不豁免为全绿。另 `final_minor` 启动时主机驱动状态文件被占用，客机未启动，无效样本单列。未部署、未验真实 Steam 或异地四人。

### #3282、#3283：分房入战魅惑（2026-12-21）

`etgm-split-charms/etg-test-lab/runs/`。同机隔离 UDP，`run_e2e_duo.ps1 -Scenario enemy_sweep -Seed 892748981 -TimeoutSec 200 -SkipCompare`，显式候选与各自独占目录。无 `ETG_LAB_ENEMY_GUIDS`，使用下表 `ETG_LAB_ROOM_CHARM`。`python -I -B -X utf8 sweep/analyze_room_charm.py runs/<目录>` 按同次运行、楼层、房间基址及相同 wire 对照双方实际绑定和生命周期终点，主机另核敌我目标、客机核染色和不可瞄准玩家；不判断跨端帧差，未用 WINDOW。退出码只表专项，日志错误另列。

| 运行 | 场景 | 观测 |
|---|---|---|
| `base_yellow` | desktop / yellow，旧版 | 客机射击 54，主机触手只见 001；53 清房后两端仍在，二次入战另魅惑 56。分析报错。 |
| `duo_yellow`、`head_yellow` | desktop、headless / yellow | 分别魅惑 53、54；客机持 49 原生射击另一只。主机帧 5498、7181 见 010，下一帧对应实体消失；客机对应副本也消失。客机第二次入战，55、56 在两端均仍敌对。 |
| `base_sniper`、`duo_sniper` | desktop / sniper | 仅持 49 时 53 敌对，追加狼 492 后原生协同激活，新狙击手 55 旧版仍敌对、修后主机转向敌人，客机同步；53 不追溯，普通弹人不魅惑。 |
| `walk_sniper` | desktop / sniper-entry | 主机留入口，邻房 119,165 两只生成时未参战；客机持 49+492 从入口走到 Castle_AG&D_Room_040，53 参战后两端魅惑、54 未魅惑。 |
| `head_sniper-stowed` | headless / sniper-stowed | 同持狼，当前枪 86 时协同假、53 敌对；切回 49 后协同真，只有新狙击手 55 被魅惑。 |

除步行进房组外，主机走到邻房，客机留入口，主机在入口原生生成两批怪。黄色膛室 570 仅在实验室固定触发概率为 1，第二批为受控同房再入战，不冒充关卡原生增援层；离线生产片段另核首批后增援、失败不重掷、同槽新事务、跨房、无合格组合、换层和会话重置、狙击手身份与普通魅惑隔离。全程不传送、强开门、强杀或免伤。桌面每对原错误 36/30，按 #3278 保留 FAIL；无头两对按现役规则日志错误 0/0。`fixed_yellow` 启动期主机驱动文件被占用，未成对，单列无效。所有运行无残留游戏进程。非 Steam、异地四端、像素、概率、任意楼层或掉线重连验收。

分析器分别拒绝旧版两组。另做 10 项负控：缺吞噬帧、目标残留、第二批误魅惑、缺二次入战、缺客机、错绑定、缺协同、主机目标阵营未改、收枪对照缺狼，以及未成对启动。只在内存中变更判据输入，原证据未改写。

### #3280、#3281：普通 Bullat 分房、回拨与原生寻路（2026-12-21）

`etgm-bat-split/etg-test-lab/runs/`。同机隔离 UDP，seed 892748981，玩家到第一层后用移动输入沿地面格走出入口房，不传送过门、不强杀。主机在客机所在房原生生成 Bullat，不替换其行为。用独立输出目录调用 `run_e2e_duo.ps1 -Scenario enemy_sweep -Mode desktop -SkipCompare -TimeoutSec 200`，不设 `ETG_LAB_ENEMY_GUIDS`，只设进程变量 `ETG_LAB_BAT_ROUTE`：`same` 同房，`host` 主机离房，`client` 客机离房，`host-near` 主机离房且选点优先靠客机。`python -I -B -X utf8 sweep/analyze_bat_route.py runs/<目录>` 输出观测数据，非桌面总判据。

**STRICT**：逐端连续 Unity 帧查 idle 实际贴图、图集和推进顺序（6 帧、10 fps，5→0 正常）。跨端只在同次运行、同楼层、同房间基址、同 GUID、同 wire、同非零 `sampleSeq` 且客机 `positionSeq` 相同时比网络坐标、片段号和帧号。176 对无差，未用 WINDOW；这不是比较同屏像素，也不判瞬时插值误差。分析器负控检出错坐标、错对象绑定、漏采样、错图集、缺待机段和启动失败。

| 运行 | 配对 / 不同网络位置 | 客机 idle 采样 / 重新入镜 / 异常跳帧 |
|---|---:|---:|
| same 原同房 | 44 / 36 | 247 / 1 / 0 |
| away 原主机离房 | 13 / 1 | 277 / 11 / 9 |
| client_walk 原客机离房（短样本） | 3 / 1 | 60 / 1 / 0 |
| fixed_away 修后主机离房 | 8 / 1 | 125 / 2 / 0 |
| fixed_same 修后同房 | 30 / 24 | 138 / 0 / 0 |
| fixed_near、trace_near 修后主机离房靠客机 | 8 / 1、10 / 1 | 125 / 0 / 0、187 / 0 / 0 |
| ai_same、ai_away 修后无头同房、异房 | 48 / 40、12 / 1 | 368 / 0 / 0、370 / 0 / 0 |

`away` 在 (125.25,187.5625) 同一个体同一快照 69，客机 Unity 帧 1954、1963、1972 三次 5→4，各距上一采样 13 ms。9 次异常均在 `inView` 假→真后的下一 Unity 帧跳到当时的 `wireFrame`，相邻采样间隔 12–15 ms，主机无异常。`fixed_away` 同点客机 16 次正常换帧、无回跳；Unity 帧 1946、1991 均在重新入镜后保持第 5 帧而没跳到快照的 4、2。观察长度和入镜次数较少，不外推全家族。7 对桌面仍有每对主客各 36/30 条原诊断（含镜像），未豁免。另 `bounds_away` 桌面主机就绪前异常退出 −1073741819，未启动客机，未取到样本，原因未定；该次不计入 9 对。全部无 EtG 残留。

`trace_near` 主机 148 个待机样本无路径。无头 `ai_same` 与 `ai_away` 同点 (124.25,196.5625)，基础速度 4，`StayOnScreen=true`。同房游走缓存 Y=190–205，369 个待机样本 181 有路径、最高速 4；异房主机在 Castle_AG&D_Room_040，缓存 Y 上界 183，客机 Gungeon Entrance 整房 Y=187–206。367 个样本已激活、未禁移动、目标距离约 7.09，速度 0、无路径。未修改 AI，未验自然刷怪、四端、丢包或 Steam。

### Architecture V2：#3271、#3272、#3274–#3277（2026-12-21）

`etgm-v2-fixes/etg-test-lab/runs/`，同机隔离 UDP，除特别说明外 headless；滚桶、前厅、Goop、商店 seed 892748981。前次结果不改写，未用 WINDOW。`accept_` 为集成候选，`base_` 为加观测的修复前对照。

**最终受影响场景**（`final_`，真实进程、受控输入）：滚桶 `headless` PASS；`pad` 普通敌人 GREEN，12/12 原生辅助生效，退役无自有登记；`pillars` 四柱 GREEN，wire 46–49 各端各 5 个可见样本，四体均退役；`shop` 丢首个确认后 4/4 GREEN，同一普通钥匙交易收到两次回执，待单清空、余额和版本仅增加一次；`goop` 10/10 GREEN，608 主机发起 506 格、1877/5237 applied，客机发起 490 格、2048/2048 applied，均 0 stale。以终态判收敛，快照覆盖不算逐条应用。五组后仅将房间类型写为全名以保持源码 Harmony 清单，未据此重开旧场景。

本轮共 29 对（24 headless、5 D3D11），全部双端退出 0、无 runnerError、无残留。包含修复前和返工中的非绿组，不按进程计通过率。桌面原生错误和墙王整根残留仍按原判失败。

- `base_headless` 静止但保留滚动片段，旧判 INVALID；`base_desktop` 爆炸帧仍报滚动，后续位置不变。`burst_headless`、`guard_headless` PASS；`base`、`burst`、`hud`、`guard` 各自的 `_desktop` 仍 FAIL。`accept_headless` PASS：网络桶 859399114，主客各一次已注册注销，踢后 12/13 个滚动样本，破碎→销毁分别帧 6203→6223、2475→2501，破后均固定 (82.5,74)，终点后零滚动。`accept_foyer` PASS。
- `accept_desktop` D3D11 **FAIL**：同一网络桶，主客实例 −99544/−93074，各一次已注册注销、8 个踢后滚动样本，破碎→销毁帧 5243→5254、1673→1688；破后各自固定 (82.5,70.6875)，终点后零滚动。两端完成场景，原比较器先拒绝错误记录，未过滤。`guard_desktop` 主客 19/16 条 Unity 错误中 GameManager 创建仍由 DrawNotices 引发。移至 OnGUI 总入口后不再从插件绘制触发，消失的是同步 loaded bank；余 18/15 条各有相邻、同帧、同文 BepInEx 镜像，非 66 个独立问题。
- 逐类栈：桌面 XInputInterface32 位数冲突来自 InControl 检测；异步音频来自 FoyerPreloader；中局存档检查 VerifyAndLoadMidgameSave、前厅 StartupFoyerChecks、NONE 标志 MassiveSaveFlagSwitchboard、图鉴 EnsureExistence；Brent 为 FoyerAlternateGunShrineController.Start，材质 `_StencilVal` 为 PlayerController.UpdateStencilVal。种子来自 GameManager 初始化及设置（含受控开局调用），退出存档诊断来自 OnApplicationQuit，未改游戏 DLL、素材或存档。此归因不是原版无 Mod 对照，桌面整体验收未过。
- `base_goop` RED：608_host 等待超时。`burst_goop` 有 4 项因诊断误占 caseId 而缺证，不转绿；`hud_goop` 9 绿 1 红，608_host 重复应用。`integrated_goop`、`accept_goop` 各 10/10 GREEN：384 干控、132、333、608、196 主客全覆盖。后者 608_host 静默期间两端各自 476 格、cut 9052、pending/unresolved/flood 均零，无待快照；终态按原分析器，未用两条异步监测记录冒充同帧比较。
- `integrated_shop` 正常购买、`accept_shop` 设 `ETG_LAB_SHOP_DROP_CREDIT=1`，均 4/4 GREEN。仅测试驱动丢弃首份普通钥匙 Committed；同交易两次实收，待单清空，客机余额 1→2、版本 0→1，未重复入账。余额不足、个人货架、Flynt 同跑。
- `accept_boss_`、修正 Harmony 二参 ABI 后 `abi_boss_` 各跑墓穴两个原生房。`3f11bbbc` 四柱均 GREEN，四体分别配对；`f3b04a06` 墙王均 RED。后者主机 wire 51、对象 −115168 已退网和注销，`wall_terminal` 实测 AIActor、HealthHaver、BehaviorSpeculator 都已销毁，根仍 active 且无三组件，客机整根销毁。核原生死亡协程销毁的正是三组件；不豁免旧严格终点。受控入场、原生伤害与退场不代表自然通关、胜利或画面验收。
- 手柄：`ETG_LAB_PAD_AIM=1` 配合 `sweep/run_enemy_sweep.ps1 -Guids 01972dee89fc4404a5c408d50007dad5`。同一客机有效副本，注入 InControl 右摇杆，按每帧实际目标中心比较原生方法在辅助关/开时的输出，未直接写瞄准点。`pad_base` 登记 0、开关均偏约 5°；`pad_aim` 登记 1、开启后 ≤0.020°，退役 0。两者整组仍 RED：主机出生切待机时各一次 INVALID_ROOT_POSE。`pad_terminal` 与 `final_pad` 整组 GREEN：主机 Once 停播原始游标 4，实际第 3 帧（从 0 起），贴图 363、同图集。最终 12/12 个样本各自满足摇杆有效、非键鼠、唯一目标、关 >1° 且开 <1°；实测关 5.01188°–5.01865°，开 0°–0.01979°，退役登记 0。未验物理手柄、光束武器、异地或真实 Steam。

### Architecture V2：#3270 隔离双开复验（2026-12-20 至 21）

主线 `7f062e76e`，0.410.0，wire255/compat410。同机 UDP，seed 892748981。`etgm-v2-live` 树 `etg-test-lab/runs/` 保留原始 `run.json`、双端事件、日志及各自判定。共 23 对（22 headless、1 desktop），逐次原判 **5 PASS、7 GREEN、4 FAIL、4 RED、3 YELLOW**。均见双端预加载补丁、候选加载、大厅同步、退出 0 和零残留；不把退出码或 headless 日志豁免当成无错误。另有一次混编独立探针导致的编译失败，未启动游戏，不计对数。

原 #2474 的 12 组 headless 按场景去重 **11 过、1 失败**。表内短名指 `v2_3270_` 后缀，四专项用 `20261220_` 后的时间定位。报告取 `result.json`、`*_summary.json` 或 `gun_goop_report.json`，不合并不同运行的事件。

| 范围 | 本次归档与判定 |
|---|---|
| 大厅、滚桶 | `foyer` PASS；`kickable` FAIL，客机破碎后仍报 rolling。另测 `desktop` D3D11 同场景 FAIL，主客错误记录 38/32，详见 #3271。 |
| 重构四专项 | `234610` 挂点、`234738` 复活、`235326` 传送、`235459` 返厅 PASS。`234912`、`235040` 旧反射 FAIL 保留。 |
| 锁箱、同伴、拾取 | `chest_key_sweep` 普通锁箱、`companion_sweep` 乌龟/便携炮塔、`pickup_sweep` 67/147/727 双端六阶段均 GREEN。另测 `coin` 68 双端两阶段 GREEN，提交序号 1、2。 |
| 商店、神龛、卖坑 | `shop_txn` 两种钥匙交易、`shrine_native` YV/玻璃、`sell_credit` 净化/卖坑均 GREEN；卖坑两端四笔 5+5+1+5。`shop_sweep` 旧发号 RED；`shrine_pair_sweep`、`shrine_sell_sweep`、`sell_coin` 缺原生效果、出币或逐币入账证据 YELLOW 保留。烟测不外推全目录。 |
| 另测枪械 Goop | `gun_goop` 旧状态读取、`goop_capture` 旧发布挂点及静默失败、`goop_journal` 608 主机等待客机超时均 RED。末次 384/132/333 双向 6 GREEN，608 主机未完成、其余 3 未运行，4 YELLOW。#3272 继续跟踪，不代完整快照验收。 |

### 11. #2419–#2473 重构收尾实机验证

- **候选与验收工具分开记账。** 12 份归档的 `run.json.modSha256` 均为候选 `aa4c5213` 的 `4016E1550BBC329C663CDC7BB94D18667285192224D476B15217F5549EF63219`，双端 BepInEx 均加载 `0.409.0`；部署事件另证实 `com.local.etg.multiplayer`、wire `255`、compat `409`。`dc9b1c4a` 引入验证套件，`585c4f83` 加强分析和夹具，本节是文档收尾记录；它们不是此表的运行候选，也不表示用这些提交另验了 DLL。
- **统一以 `run.json.elapsedSec` 记耗时，最终状态取对应归档报告。** 六个 sweep 的清单近似耗时与此字段不同，所核归档与准备说明没有独立的外层墙钟记录，不混用。12 次均为 headless，`residualEtgCount=0`；进程退出和 `case_end=ok` 不替代归档判定。

| 场景 / 用例 | 归档（`runs/`） | 用时（秒） | 归档判定 | 证据 / 限制 |
|---|---|---:|---|---|
| `foyer` | `20261216_144216_foyer` | 69.47 | PASS | `result.json` 关联双端大厅就绪及场景结束；不含回厅。 |
| `kickable` | `20261216_144327_kickable` | 93.17 | PASS | `result.json` 关联双端首层事件、客机注销 seq 111 和后续对象快照。 |
| `chest_key_sweep` | `20261216_144521_436_chest_key_sweep` | 94.39 | GREEN | `chest_key_case` 1/1；只计这次普通锁箱回归。 |
| `shrine_pair_sweep` | `20261216_144657_380_shrine_pair_sweep` | 95.17 | GREEN | `yv_case`、`glass_case` 2/2。 |
| `shrine_sell_sweep` | `20261216_144834_197_shrine_sell_sweep` | 96.34 | GREEN | `shrine_case`、`sellpit_case` 2/2。 |
| `companion_sweep`（烟测） | `20261216_145012_117_companion_sweep` | 112.57 | GREEN | `simple_turtle`、`portable_turret`，仅全套 4 项的 2 项，`fullSuite=false`。 |
| `shop_sweep`（烟测） | `20261216_145206_249_shop_sweep` | 96.67 | GREEN | `shop_key_buy`、`shop_flynt_keypay`，仅全套 4 项的 2 项，`fullSuite=false`。 |
| `pickup_sweep`（烟测） | `20261216_145344_623_pickup_sweep` | 105.81 | GREEN | `#67`、`#147`、`#727` 各含 Host/Client 两阶段，6/6；仅 3 种拾取物。 |
| `deploy_hooks` | `20261216_145551_065_refactor_live_verify_deploy_hooks` | 88.10 | PASS（复算） | 双端均见 6 个迁移类型、插件自有挂点 1623/1621（Host seq 230 / Client 106）；最终摘要 `filteredNoiseCount=70`。 |
| `lifecycle_revive` | `20261216_145551_065_refactor_live_verify_lifecycle_revive` | 95.13 | PASS（复算） | 双端记录倒地→救援→复活，`death=1`、`revivedDeaths=1`，恢复后生命值 1/3；最终摘要 `filteredNoiseCount=70`。 |
| `map_teleport_dwell` | `20261216_152125_182_refactor_live_verify_map_teleport_dwell` | 93.57 | PASS（原始实测） | 目标格 (126,46)，客机 `txn=1`，双端同格到达并稳定 1010 ms（Host seq 246 / Client 122），`filteredNoiseCount=70`。`dwellIdle=true` 只证非入口处空闲。 |
| `exit_foyer_cleanup` | `20261216_152125_182_refactor_live_verify_exit_foyer_cleanup` | 89.43 | PASS（复算） | 双端 `foyer_clean`：epoch/楼层归零、会话未运行、输入未锁，分别稳定 1008/1014 ms；最终摘要 `filteredNoiseCount=110`，调用栈见下。 |

- **归档合计：12/12 PASS/GREEN（6 PASS、6 GREEN）。** 摘要来源：前两项 `result.json`、六个 sweep 的 `<scenario>_summary.json`、末四项 `refactor_live_verify_summary.json`。`deploy_hooks`、`lifecycle_revive`、`exit_foyer_cleanup` 以最终版分析器对原始实机日志离线复算为 PASS，未重跑游戏；`map_teleport_dwell` 原实测即为 PASS。
- 回厅用例双端 `foyer_brent`（Host seq 244 / Client 127）的原始调用栈为 `FoyerAlternateGunShrineController+<Start>c__Iterator0.MoveNext()` → `Dungeonator.RoomHandler.DeregisterInteractable`（DMD 包装帧）→ `Debug.LogError`，没有 EtG Multiplayer 调用帧。最终分析器按该证据过滤本次回厅噪声，不把其他同文告警一律豁免。
- 同伴、商店、拾取物的三次烟测不增加全量目录覆盖数。隐藏入口真实停留 **2 秒**及触发转换仍需专门实机场景；地图传送 PASS 不代替该验收。

### 12. 五类联机缺陷修复与测试实验室门禁升级实机回归（`0.409.1`）

- **候选与版本**：`PluginVersion = "0.409.1"`（wire `255`、compat `409` 不变），最终实机候选 `build/EtgMultiplayerMod.dll` 的 `modSha256 = 9291A1B877534A3151BA8D168FB71707C68574FA49F30AB323E770305FB00BAD`。
- **实机双端回归归档**：
  - `runs/20261216_194240_346_regression_4bugs`（`run_regression_4bugs.ps1`，`hostExit=0`, `clientExit=0`, `residualEtgCount=0`）：**12/12 GREEN**（Bullat 家族 4 例、神光飞镖/回旋镖 3 例、共享钥匙 `#67/#147` 音效 4 例、小丑面具 `#607` 双端 2 例）。
  - `runs/20261216_215032_592_regression_5bugs`（`run_regression_5bugs.ps1`，`elapsedSec=184.84`, `hostExit=0`, `clientExit=0`, `residualEtgCount=0`）：**22/22 GREEN（0 YELLOW / 0 RED）**：
    - 持续枪口焰 & 停火尾窗 0 残留（双向）：`gun_177_{host,client}`（peaks `shadow=3, muzzle=2`，尾窗 0 残留）、`gun_345_{host,client}`（peaks `shadow=5, drawable=5, muzzle=1`，尾窗 0 残留）、`gun_21_{host,client}`（充能释放 + 排空 `drawable=1, shot77=1`，尾窗 0 残留）。
    - 拾取音效（双向）：`pickup_67_{host,client}`、`pickup_147_{host,client}`、`pickup_74_{host,client}`（6/6 GREEN）。
    - 短循环动画：`Bullat`、`Shotgat`、`Grenat`、`Spirat`（4/4 GREEN）。
    - 增援过滤与追踪选敌：`glaive-{host,client}`、`boomerang-client`、`homing-client`（`#284`: `hooked=True, births=1, itemCalls=1, changes=1, gathers=7, moves=7, normalHit=True, retired=True`，4/4 GREEN）。
    - 跨端动画库安全：`mask-{host,client}`（2/2 GREEN）。
- **实验室门禁升级（`sweep_gates.py` + G1–G5）**：`run_sweep.ps1` 支持 `-Directions Both|Host|Client` 与停火尾窗残留门禁，且同步接入 `analyze_{sweep,enemy_sweep,pickup_sweep,item_sweep,synergy_sweep}.py`；离线单测 `test_regression_4bugs.py`（214 项）与 `test_regression_5bugs.py`（388 项）全部通过，Harmony 契约校验 `Errors=0, Warnings=0`。

---

## 二、Gitea Issues 进度索引

**关单记录来源**：本地审计 `audit_gitea_and_npc_tail.md:1–4` 依据 Gitea 的 `closed_at` 记录，#2410、#2411 均于 **2026-12-16 11:54:26（北京时间）**关闭。本次仅按该审计同步工单状态，未直接查询 Gitea 或重跑实机。#2411 是核心专项关单，不是全目录通过；待测项见第三节。

| Issue | 状态 | 标题 | 范围 / 结论 |
|---|---|---|---|
| [#2406](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2406) | `closed` | 枪械全量（379）与枪械协同双开扫测及 0x77 中继修复 | 枪械 379 + `Golden12` 12/12 + `CoreMechanisms` 39G/6Y/1R + `TransformGun` 70G/1Y/2R |
| [#2407](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2407) | `closed` | 同伴与环绕物（22/22）全量扫测及 `PlayerOrbitalFollower` 同步修复 | 修复 `#232 Space Friend` / `#249 Owl`，复测 22/22 GREEN |
| [#2408](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2408) | `closed` | 主动道具（54）、常规敌人（151）与通用 Boss 试点（6/6）双开扫测 | 主动 7G/46Y/1R；常规敌人首轮 148G/3Y/0R；通用 Boss 试点 6/6 GREEN |
| [#2412](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2412) | `closed` | 全量被动道具（`PassivesAll` 194/194 全绿）双开扫测与 Pilot 初始被动隔离 | 194/194 GREEN（0 YELLOW / 0 RED），补齐自毁地图与 Pilot 初始被动隔离 |
| [#2409](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2409) | `closed` | `[P1]` 主动道具 41 项 `client_local_only` 同步盘点与 5 项目标型道具带靶敌夹具 | 已收口：累计 **27 GREEN**，真实剩余缺口仅 `#432 Jar of Bees` / `#820 Shadow Clone` |
| [#2410](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2410) | `closed` | `[P2]` 剩余 32 项特殊/多阶段 Boss 与 38 项特殊排除敌人专属夹具 | 敌人 189/189 GREEN（含原排除 38/38）；Boss 可玩 37/37 GREEN（含 Shades 复算），目录 37/38，`_BossTemplate` N/A；受控推进不等于完整剧情通关 |
| [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | `closed` | `[P3]` 其他目录实体（拾取物/NPC/机关）覆盖与遗留协同边界项收口 | 拾取物 12/18 GREEN（含 `#600` 队友分弹）；商店 4/4、Cleanse/SellPit、普通 C 锁箱与木箱怪转化 GREEN；神龛扩展 6G/2Y；同伴 4/4（精确白名单复算）；历史遗留协同 10/10 GREEN（含 1 项复算） |
| [#2416](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2416) | `closed` | `[主动道具同步]` 客机使用 `#432 Jar of Bees` 砸碎后未在房主端生成同步蜜蜂 | 已修复关单（`e0219ad0`），客机/房主双端实机复测 GREEN |
| [#2417](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2417) | `closed` | `[主动道具同步]` `#820 Shadow Clone`（影分身）在对端不可见与复制弹幕同步补齐 | 已修复关单（`b96a283c`），客机/房主双端实机复测 GREEN |

---

## 三、未完成情况与后续优先级

以下为关单后待测项。夹具和预检结果据 `close_2411_blank_pickup_mimic.md:1–16`，未新增实机 GREEN。

| 优先级 | 关联 Issue | 类别 / 项目 | 规模 | 当前状态 | 建议推进方式 |
|---|---|---|---:|---|---|
| P3 | [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | **Blank 神龛奖励** | 2 项 YELLOW | 旧归档中客机掷点已见授权但缺同一奖励箱及退役证据，主机因占格未执行。新夹具对同一候选逐格做主客双端完整 4×4 检查，任一端拒绝就换候选，不清占格；`-Extra -ValidateOnly` 退出 0，不是实测 | 双向复测：证明双端同一掷点结果；中奖时须关联真实奖励箱创建、双端身份及退役。回放描述匹配不能代替实际收发和箱体证据 |
| P3 | [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | **任务型拾取物** | 6 种 | 仍为 12/18 GREEN；`#76`、`#173`、`#392`、`#415`、`#416`、`#654` 未接原生夹具，`run_pickup_sweep.ps1 -ValidateOnly` 请求其一即提前退出 2，不启动 | 补任务或持有物夹具；`#76` 先确认其原生来源和可达性 |
| P3 | [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | **其他 NPC/机关** | 见 §9 | 其余神龛、Forge Hammer/Super Reaper、吃枪机、教学、大厅/模式、Sherpa、Jailed、结局房及特殊遭遇未被已通过的核心用例覆盖 | 按实际任务或机制建专用双端场景，不把目录条目数当作通过数 |
| P3 | [#2411](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2411) | **其他 Mimic 原生转化** | 5 种箱怪及基座分支 | 仅木箱怪的原生转化已验。Black、Green、Rat、Silver、Red 和 Pedestal 未接原生夹具；`run_chest_key_sweep.ps1 -ValidateOnly` 对这些变体提前退出 2，不启动 | 按来源验证真实转化、双端同一敌体、源物注销与退役；直接生成敌人的 GREEN 不替代转化测试 |

**不在 Batch 14–16 范围**：Foyer NPC、Tutorial Knight 的教学 NPC（不等于已测 Boss `TutorialKnightBeastMode`）、Shortcut Sherpa，以及跨楼层/剧情道具 `RobotArm`、`GunSoul`、`FragileGunPiece`。不记为本批已覆盖，也不把缺夹具等同于产品缺陷。

> 全量脚本用途与命令行用法请参见 [SCRIPTS_REFERENCE.md](./SCRIPTS_REFERENCE.md)。
