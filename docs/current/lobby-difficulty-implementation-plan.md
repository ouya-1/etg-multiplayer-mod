# 《挺进地牢》联机大厅难度、人数缩放与逐个强化 Boss 实施蓝图

2026-12-14 · 实施蓝图 · 关联 [#2367](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2367)、[#2173](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2173)

- 设计原稿：[联机大厅难度设计](lobby-difficulty-design.md)（本文与其互补互链，不覆盖原设计稿）
- 特殊模式红队审查：[特殊模式独立红队审查](special-modes-redteam-20261205.md)（[离线核验入口](special-modes-redteam-20261205-evidence.md)）
- 调研基线：`main 850f7ee4`（`PluginVersion = 0.402.0` / `CompatibilityRevision = 402` / `WireProtocol.Revision = 255`，依据 `src/EtgMultiplayerMod.cs:150`、`src/EtgMultiplayerProtocol.cs:681,724`）
- 交付边界：本文为只读源码与反编译（`decompiled/`）核对后的可直接施工蓝图；尚未修改任何 `src/`、`tests/` 或构建脚本，亦未实机验证。所有新增 C# 源码必须位于 `src/` 顶层（`build_and_run.ps1:96-117` 非递归收集 `src/*.cs`）并严格遵守 `.NET 4.x csc /langversion:5` 与 `AGENTS.md` 代码复杂度原则（防过度防御、入口单次校验、拒绝提前抽象、控制复杂度）。

---

## 1. `#2367` 待定项与候选值最终拍板

下表汇总设计稿中全部待定项/候选值的最终工程裁定与源码/反编译依据：

| 项目 | 最终拍板 | 源码与反编译依据 |
|---|---|---|
| **协议号与插件版本** | 升至 `CompatibilityRevision = 403`、`PluginVersion = "0.403.0"`；内包 `WireProtocol.Revision = 255` 不变 | `AGENTS.md:25-33,41`、`src/EtgMultiplayerMod.cs:47-48,150`、`src/EtgMultiplayerProtocol.cs:681,724`；不借用旧保留位，显式扩包并同步更新契约测试 |
| **自定义面板字段范围与步长** | 4 分组共 16 项整型/布尔字段，详见第 2.2 节；外部入口一次校验，非法包整包拒绝、坏本地配置回退普通档 | `src/EtgMultiplayerMod.cs:1491-1526`、`docs/current/lobby-difficulty-design.md:53` |
| **地狱档小怪弹速（`×1.08` 候选）** | **取消默认加速，拍板 `×1.00`**（自定义保留 80–120% 选项但严禁改全局 `EnemyBulletSpeedMultiplier`） | `decompiled/BulletScriptSource.cs:45`、`decompiled/Brave.BulletScript/Bullet.cs:243-259`：`EnemyBulletSpeedMultiplier` 直接乘脚本时钟，会连带加快发射节奏；触发设计稿“连带加速优先恢复原速”条款 |
| **Boss 攻击间隔缩短（`-5% / -10%`）** | **仅缩短已审计白名单 Boss 叶子行为收招后的正 `AttackCooldown`**（`max(safeMin, orig * ratio)`），不改 `GlobalCooldown`/组冷却/预警 | `decompiled/BehaviorBase.cs:84-91`、`decompiled/BasicAttackBehavior.cs:164-175,340-357`、`decompiled/BehaviorSpeculator.cs:337-353`：`CooldownScale` 乘扣减速度（乘 0.95 反变慢）且不控制全局/组冷却 |
| **精英敌人首版方案** | **互斥黑化、每房最多 1 个、普通关闭**；普通战斗房按层 1 / 2–3 / 4+ 抽取（困难 10/15/20%、地狱 15/25/30%），词条二选一：**疾行**（青色双箭头，移速 ×1.15）或**坚韧**（金色盾，生命 ×1.20） | `src/EtgMultiplayerEnemyStatus.cs:209-214,563-609,1246-1300`、`src/EtgMultiplayerTransportPolicy.cs:358`：扩展 `0x8B` 状态包增加独立精英类型字节 `0/1/2`，不加接触伤/弹幕/死爆，不覆盖中毒与黑化材质 |
| **Boss 霸权币奖励** | **困难 `+1`，地狱 `×2`**（基于原生无伤翻倍后的正数）；仅普通地牢正式 Boss 最终奖励生效，按 `(epoch, generation, encounterRoomKey)` 消费一次 | `decompiled/AIActor.cs:2550-2598,2608-2634,2968-2982`：`HandleLootPinata` 唯一 `SpawnCurrency(..., true, ...)` 处改值；`src/EtgMultiplayerWorldLoot.cs:376-386`、`src/EtgMultiplayerCurrency.cs:932-943` 已按币 ID 同步，禁挂 `Die` 或按人数重复发 |
| **整层弹壳预算（`+10% / +20%`）** | 在 `Dungeon.AssignCurrencyDrops` 算出整层整数预算后、分池前做**一次**整数缩放 `(num * budgetBps + 5000) / 10000` | `decompiled/Dungeonator/Dungeon.cs:504,556-566,606-641`：避免按每只怪零散取整失真，不修改独立 +50 奖励或受伤扣钱逻辑 |
| **自定义模式奖励资格** | **整档逐项达标判定**（纯函数 `EvaluateRewardTier`）：满足地狱全项下限享地狱收益，否则满足困难全项下限享困难收益，其余按普通收益 | 见第 4.4 节规则；防止调低血量（如 50%）白嫖高难收益，同时允许硬核自定义保留应得奖励 |
| **全量 Boss 逐个强化与强黑裁决** | **一次性覆盖全部 17 场正式 Boss 战**（主线 1–6 层 + 隐藏层 + 门领主，共 22 个主体实体 + 四杀柱根调度器，零“暂缓”尾巴）；仅 **Gatling Gull** 允许地狱 `AllowForceJam=true`，其余 16 场均 `AllowForceJam=false`（且不吃额外黑化百分点）并配专属可无伤叶子收招缩短 + 地狱未黑化生命补偿 | 详见第 5.2 节全量 Boss 规格表（含全部精确 `EnemyGuid`、`decompiled/` 招式类行号、`safeMinCooldown` 及现有 Mod 同步隔离边界）；场地白名单扩展至 10 层（含 `HELLGEON / SEWERGEON / CATHEDRALGEON / RATGEON / OFFICEGEON`），战斗白名单与霸权币增奖名单分离 |
| **大厅挑战模式完整直选（`#2173` 边界）** | **完整直选 `关闭 / 标准 / 双倍`**（映射 `None / ChallengeMode / ChallengeMegaMode`）；房主资格核验 `DAISUKE_ACTIVE_IN_FOYER` / `DAISUKE_CHALLENGE_COMPLETE`，费用按 `CHALLENGE_MODE_ATTEMPTS < 30` 为 6/12 币、`>= 30` 为 1/2 币（仅房主付、客机零扣），在 `CanCommit` 后/`StartSession` 前单次复验+可逆扣费+`try/finally` 失败回滚+`foyerRushFrozen` Boss Rush 互斥；镜像/冷续在 `ChallengeManager/<Start>c__Iterator0.MoveNext` 绕过 93–97 行防重复计次 | `decompiled/ChallengeModeType.cs:1-7`、`decompiled/GungeonFlags.cs:246-252`、`decompiled/AmmonomiconDeathPageController.cs:647-705`、`decompiled/ChallengeManager.cs:87-109`、`src/EtgMultiplayerFoyerLobby.cs:870-885`、`src/EtgMultiplayerFoyerBossRush.cs:540-595`、`src/EtgMultiplayerNpcModeServices.cs:8-29`（详见第 5.3 节） |
| **旧版续局存档（HCP 16/17/18）** | 升 HCP 至 **19 / stable 20**（尾部追加 `DIF1` 36B 块）；旧 16/17/18 显式迁移为**普通档 + 存档参战席位数**并提示且保留原档，**绝不读取本地偏好**；新 19/20 缺损 `DIF1` 严格拒绝 | `src/EtgMultiplayerRecoveryState.cs:40-53,645-688`、`src/EtgMultiplayerHostCheckpointState.cs:500-510,583-603`、`src/EtgMultiplayerHostContinuation.cs:266-355` |

---

## 2. 大厅 UI、自定义配置结构与持久化

### 2.1 主菜单组队页与弹窗落点（Steam 与 IP 直连共用）

Steam 与 IP 直连已通过 `EtgMultiplayerTeamEntry.ShowTeamRoom` 共用同一套 dfGUI 组队页（`NetworkMenuView.Steam`，`src/EtgMultiplayerTeamEntry.cs:15-109,161-173`、`src/EtgMultiplayerLobbyPanel.cs:57-142,300-396`），**不另建 LAN 房间页**。

- **坐标系与布局替换**（设计基准 `1280×720`，`s = max(0.25, min(W/1280, H/720))`，`w = W/s, h = H/s`，`src/EtgMultiplayerLobbyPanel.cs:305-365`）：
  - 仅在组队页（board）隐藏左侧门图与题字（`src/EtgMultiplayerLobbyPresentation.cs:505-521`），**不沿用 12 月 5 日旧稿的 `y=536` 坐标**（已与右下按钮碰撞，`docs/current/special-modes-redteam-20261205.md:102-106`）。
  - 放置「地牢规则」主卡于 `(x=36, y=176, width=w-422, height=344)`（720p 下底边 `y=520`，距提醒区 `h-186=534` 留白 14px）：
    - `y=188`：标题「地牢规则」+ 右侧「当前 N 人队伍」
    - `y=228`：档位切换 `◀ 普通 / 困难 / 地狱 / 自定义 ▶` + `[ 自定义难度设置 ]` 按钮
    - `y=284`：两行当前规则与收益摘要（语言走 `MenuText(en, zh)`，`src/EtgMultiplayerMenu.cs:241-280`）
    - `y=352`：快捷复选框 `[✓] 人数动态平衡`、`[✓] 强化 Boss`、`[✓] 精英敌人`
    - `y=408`：复用现有「友方火毒伤害」按钮（移除原右下 `y=h-122` 定位）+ 原版挑战模式状态/控件
    - `y=464`：两行实时倍率预览（如 `本队预计：普通小怪生命 ×1.725，未黑化 Boss 生命 ×1.80`）
  - **自定义弹窗**：居中 `960×540`，顶部 4 页签（人数与生命 / 移动与攻击 / 黑化与精英 / 倒地与救援），每页最多 6 行。房主点击轨道或拖动滑块选档，也可点两侧的 `<`、`>` 或在滑块聚焦时按左右键逐档微调。开关只有两档，战后复活最左端为「原样」。下方显示人数倍率预览，可载入或恢复预设。只有「应用」提交草稿，「取消」或 Esc 丢弃修改并归还焦点；客机只读。
  - **#3442 离线验证**：[大厅规则测试](../../etg-test-lab/offline/Session/test_plan_2367_lobby.ps1)以控件替身触发实际规则绑定和步进逻辑，覆盖跨页重用、换预设不回写、心甲联动与只读刷新。未验实机拖动、焦点或画面，未部署，未用 WINDOW。
- **两阶段锁定与回页修改状态机**：
  - 组队页点「开始」仅提交选角授权进入前厅（`teamEntryCommitted`，`src/EtgMultiplayerMenu.cs:804-813,1410-1424`）；前厅站齐门前触发 `RequestLobbyStart`（`src/EtgMultiplayerFoyerGate.cs:14-21,95-129`），经历 `stage 0 → 1（等 ACK，超时 5s）→ 2（3s 倒计时）→ CanCommit → StartSession`（`src/EtgMultiplayerFoyerLobby.cs:654-727,849-887`）。
  - **编辑权限**：仅在主菜单组队页、本机为房主、`!teamEntryCommitted`、`stage == 0` 且非 `returning`/运行中/续局时允许提交修改。进入前厅即预锁，`stage >= 1` 冻结；前厅不挂第二套设置面板。
  - **返回组队修改**：`CancelLobbyStart` 仅将 `stage` 退回 0（不回主菜单）；新增「返回组队修改」操作联动全队退回同一队伍页，保留连接与当前权威规则、重置选角授权与准备状态并重发 `0xA6`，实际回到组队页才恢复编辑。
  - **火毒按钮对齐**：`ToggleFriendlyGoopDamageRule`（`src/EtgMultiplayerFoyerLobby.cs:341-385`）统一走房主提交管线（清准备、递增 revision 与 `configRevision`、广播完整 `0xA6`），且不再误触发重复角色提示。

### 2.2 自定义 16 项字段定案与预设判定规则

新增纯 C# 5 值结构文件 `src/EtgMultiplayerDifficultyRules.cs`（不依赖 Unity/GameManager，供离线单测直接编译）。下表为 UI 展示与内部字段映射：

| 分组 | 字段名 | UI 单位与类型 | Min..Max / Step | 普通 | 困难 | 地狱 | 对应 32B 线协议字段 |
|---|---|---|---|---:|---:|---:|---|
| 人数与生命 | `ScaleByPlayers` | `bool` | `0..1 / 1` | `true` | `true` | `true` | `Flags bit0` |
| | `MobHpPct` | `ushort` (`%`) | `50..300 / 5` | `100` | `115` | `130` | `MobHpBps = pct * 100` |
| | `BossHpPct` | `ushort` (`%`) | `50..300 / 5` | `100` | `120` | `140` | `BossHpBps = pct * 100` |
| 移动与攻击 | `MobMovePct` | `byte` (`%`) | `75..150 / 5` | `100` | `105` | `110` | `MobMoveBps = pct * 100` |
| | `MobAttackRatePct` | `byte` (`%`) | `75..150 / 5` | `100` | `110` | `120` | `MobAttackRateBps = pct * 100` |
| | `MobShotPct` | `byte` (`%`) | `80..120 / 5` | `100` | `100` | `100` | `MobShotSpeedBps = pct * 100` |
| | `BossIntervalPct` | `byte` (`%`) | `80..120 / 5` | `100` | `95` | `90` | `BossIntervalBps = pct * 100` |
| | `EnhancedBoss` | `bool` | `0..1 / 1` | `false` | `true` | `true` | `Flags bit1` |
| 黑化与精英 | `MobJamPp` | `byte` (`pp`) | `0..100 / 1` | `0` | `5` | `12` | `MobJamPp` |
| | `BossJamPp` | `byte` (`pp`) | `0..100 / 1` | `0` | `25` | `100` | `BossJamPp` |
| | `ForceJamEligibleBoss` | `bool` | `0..1 / 1` | `false` | `false` | `true` | `Flags bit3` |
| | `Elites` | `bool` | `0..1 / 1` | `false` | `true` | `true` | `Flags bit2` |
| 倒地与救援 | `DuoRescueDs` | `byte` (`0.1s`) | `20..60 / 5` | `30` | `30` | `35` | `DuoRescueMs = ds * 100` |
| | `TeamRescueDs` | `byte` (`0.1s`) | `20..60 / 5` | `30` | `35` | `40` | `TeamRescueMs = ds * 100` |
| | `RescueHalfHearts` / `RescueArmor` | `byte / byte` | `1..4 / 1` | `2 / 2` | `1 / 1` | `1 / 1` | `RescueHalfHearts` / `RescueArmor` |
| | `BossReviveHalfHearts` / `BossReviveArmor` | `byte / byte` | `0(原样), 1..4 / 1` | `0 / 0` | `2 / 2` | `1 / 1` | `255/255` 表原样，否则原值 |

> 注：表中 `BossShotSpeedBps` 固定为 `10000`（UI 不暴露控件）；`ShellBudgetBps` 由档位/达标收益档自动派生（普通 `10000`、困难 `11000`、地狱 `12000`），不单独开放滑块以免刷钱。

- **预设等价判定**：对上述全部核心整型/布尔项做逐项精确相等比较（不比较浮点、模板来源、人数、火毒开关或特殊模式）；全等普通/困难/地狱即自动归为对应预设，任一项偏离即标记为「自定义」，手动改回全等则自动恢复预设标签。
- **入口单次校验**：滑块与左右按钮共用原步长，到端点即停；网络包在解码入口校验 `schema`、`length`、枚举、reserved bits、范围及步长，非法包直接整包拒绝不静默修复；本地配置损坏整组回退普通档。
- **持久化隔离**：复用 `src/EtgMultiplayerMod.cs:1491-1557` 的 `BepInEx Config.Bind`，新增单键 `Gameplay.HostDifficultyV1`（定序十进制字符串）。仅本机房主新建房间初始化读一次、点击「应用」时写一次；**客机、重连、热加入、续局绝不读取或写入该本地偏好**。严格分离 5 份状态：`LocalHostPreference` / `ModalDraft` / `LobbyAuthoritativeRules` / `LockedRunRules` / `ActiveFloorPlayerCount`。

---

## 3. 联机同步协议与协议号变更详单

### 3.1 版本与准入升级

- `src/EtgMultiplayerProtocol.cs:724`：`CompatibilityRevision = 402 → 403`（`WireProtocol.Revision = 255` 保持不变，`src/EtgMultiplayerProtocol.cs:681`）。
- `src/EtgMultiplayerMod.cs:150`：`PluginVersion = "0.402.0" → "0.403.0"`。
- 保持 `0x09` Hello（80 B，compat 在 +60）与 `0x03` SlotAssign（68 B，compat 在 +48）结构与能力位检查不变（`src/EtgMultiplayerIdentity.cs:346-355,493-535`、`src/EtgMultiplayerTeamEntryWire.cs:5-16`）；拒绝码 4 提示本地化并附本端兼容代，不虚构远端版本（`src/EtgMultiplayerSession.cs:11-17,232-235`）。
- 外层包络（envelope）结构不变，不改其字段指纹（`src/EtgMultiplayerProtocol.cs:871-896`）。

### 3.2 统一固定 32 B `RunDifficultyRules` v1 二进制布局

小端序、显式字节读写、零浮点，大厅 `0xA6`、楼层描述符 `0x0B`、主机检查点 `0x0E`/磁盘 `HCP` 三处**共用同一份 32 B 结构体**：

| 偏移 | 类型 | 字段 | 语义与校验 |
|---:|---|---|---|
| `0` | `byte` | `SchemaVersion` | 固定 `1` |
| `1` | `byte` | `PayloadLength` | 固定 `32` |
| `2` | `byte` | `PresetId` | `0=普通, 1=困难, 2=地狱, 3=自定义`（必须与字段派生一致） |
| `3` | `byte` | `Flags` | `bit0` 人数平衡、`bit1` 强化 Boss、`bit2` 精英、`bit3` 适配 Boss 强制黑化、`bit4` 彩虹、`bit5` 涡轮、`bit6` 祝福提示、`bit7=0` |
| `4` | `byte` | `ChallengeMode` | `0=关闭, 1=标准, 2=双倍`（禁用 `3=GunslingKingTemporary`） |
| `5` | `byte` | `ActiveFloorPlayerCount` | 大厅阶段固定 `0`；入局/换层/续局严格 `1..4` |
| `6..19` | `7 × ushort` | 倍率组（万分比，`10000 = ×1.00`） | `+6` 小怪生命、`+8` Boss 生命、`+10` 小怪移速、`+12` 小怪攻击频率、`+14` 小怪弹速、`+16` Boss 攻击间隔、`+18` Boss 弹速（固定 `10000`） |
| `20..23` | `2 × ushort` | `DuoRescueMs` / `TeamRescueMs` | 2 人 / 3–4 人现场救援毫秒（`2000..6000`，步长 `500`） |
| `24..25` | `ushort` | `ShellBudgetBps` | 整层弹壳预算倍率（`10000 / 11000 / 12000`） |
| `26..27` | `2 × byte` | `MobJamPp` / `BossJamPp` | 小怪 / Boss 额外黑化百分点（`0..100`） |
| `28..31` | `4 × byte` | `RescueHalfHearts` / `RescueArmor` / `BossReviveHalfHearts` / `BossReviveArmor` | 现场复活 `1..4`；Boss 战后 `255/255` 表原样，否则 `1..4` |

### 3.3 既有消息与存档扩容点（不新增消息号）

1. **大厅状态 `0xA6`（148 B → 184 B）与准备 `0xA5`（20 B → 24 B）**：
   - `0xA6` 原前 148 B 不动（`+144` 同角色/友伤规则、`+145` Steam 来源掩码、`+146..147` 保留零，`src/EtgMultiplayerFoyerLobby.cs:418-459,603-654`、`src/EtgMultiplayerLobbyRules.cs:94-118`）；`+148` 追加 32 B `RunDifficultyRules`，`+180` 追加 `uint ConfigRevision`（仅规则改动时递增，避免与高频全局 `lobbyRevision` 混淆）。
   - `0xA5` 在 `+16` 追加 `uint ConfigRevision`；客机携旧 `ConfigRevision` 发来的准备包直接丢弃并提示重新准备，彻底消除“刚点准备房主改难度”的竞态。
2. **楼层描述符 `0x0B`（28 B 头 → 60 B 头，总长上限 188 B）**：
   - 在原 28 B 头后（`+28`）插入 32 B `RunDifficultyRules`（含本层已锁定的 `ActiveFloorPlayerCount`），后续 ASCII 场景名/自定义键与鼠关 6 B 尾部整体后移 32 B（`src/EtgMultiplayerFloors.cs:1083-1178`、`src/EtgMultiplayerCompatCustomFloor.cs:47,174-268`）。
   - 严禁借用 `+25`（早发/心跳会整字节覆写按客机 resume 标志，`src/EtgMultiplayerFloors.cs:915`、`src/EtgMultiplayerSession.cs:1584-1598`）或 `+26`（首层成员掩码，续局为 0）。原 `+24` 彩虹位统一由 `Flags bit4` 导出，消除双份真相。
   - 禁用绕过规则的旧 `0x04/0x05` 降级路径（`src/EtgMultiplayerMod.cs:8640-8642`）。客机仅在 `ApplyRecoveryFloor`（`src/EtgMultiplayerFloors.cs:1376-1404`）安装权威规则，绝不本地推算。
3. **主机检查点 `0x0E` 与磁盘续局 `HCP`（17/18 → 19/20）**：
   - 保持 `RecoveryFormat = 10`、`CJ = 20/21` 及 `0x0E` Deflate 分块传输不变（`src/EtgMultiplayerRecoveryState.cs:40-53`、`src/EtgMultiplayerCheckpointDeflate.cs:8`）。
   - `HCP` 升级为普通 `19` / 稳定 `20`：在正文尾部可选 `CFK1`、`LBR1` 之后追加必需 `DIF1`（4 B 魔数）+ 32 B `RunDifficultyRules`（正文增 36 B），更新顺序解析与严格 EOF 校验（`src/EtgMultiplayerHostCheckpointState.cs:500-510,583-603`）。
   - 续局恢复先读保存规则再切新 epoch，确保 `0x0B` 与 `0x0E` 规则严格一致（`src/EtgMultiplayerHostContinuation.cs:226-355,629-692`）；且禁止客机个人恢复日志覆盖全局 `ChallengeMode`（`src/EtgMultiplayerRecoveryState.cs:551`）或原版 `MidGameSaveData.InitializePlayerData` 回写挑战状态（`decompiled/MidGameSaveData.cs:101-106,132-143`）。
4. **Steam 房间列表元数据**：
   - 保持 `etgm` schema2 八键白名单与 512 B 上限（`src/EtgMultiplayerSteamLobby.cs:55-72,204-229`），新增独立展示键 `etgm_diff`（值为 `"0"|"1"|"2"|"3"`，缺失/未知显示「未知」）。在建房、应用规则、返回组队与续局时随 `PublishSteamDiscovery` 刷新（`src/EtgMultiplayerSteamDirectory.cs:235-275,407-447`），`SteamRoomListing` 与 `EtgMultiplayerBrowserUi` 列表第二行前置显示档位再截断房主名，详情页同步显示。
5. **HUD 与结算 `0x54`**：
   - HUD 在 `DrawTeamVitals` 队伍栏新增简短徽标行（如 `困难 · 4人`），同步计入 `totalHeight` 与 `teamVitalsBottom`（`src/EtgMultiplayerHud.cs:208-297,357`）。
   - 结算包 `0x54`（现 88 B 头，`src/EtgMultiplayerScoreboard.cs:44,778-837`）追加冻结 `PresetId` 与实际生效特殊玩法位掩码，同步更新自绘结算顶栏（`src/EtgMultiplayerTeamSettlement.cs:70-91`）与原生死亡页旁路（`src/EtgMultiplayerDeathSummary.cs:166-230`）。

---

## 4. 人数缩放、精英怪、救援与奖励机制

### 4.1 每层参战人数锁定与数值倍率注入

- **去重人数口径（主机唯一计算）**：
  - 首层取最终 `CanCommit → StartSession` 锁定的 `startingMembers` 数量（`src/EtgMultiplayerMod.cs:4480-4519`）。
  - 后续换层按主机正式身份槽位去重计数：`1(主机自身) + participants.Values 中已分配有效身份槽数`（`src/EtgMultiplayerIdentity.cs:550-566,720-750`、`src/EtgMultiplayerSession.cs:1487-1532,1693-1705`）。**严禁**使用 `CountAssigned()`、客机 `remotePlayers`、同房人数或存活人数。
  - **锁定点**：按 `(epoch, generation)` 在首次对外发布目的地或建立换层检查点前锁定一次，覆盖正常换层、Boss Rush、热加入与续局（`src/EtgMultiplayerFloors.cs:737-742,790-813,858-909,1021-1045`、`src/EtgMultiplayerBossRushFloors.cs:29-37`），取消加载丢弃候选。倒地、观战、短暂断线重连、热加入均不重算本层；正式离队与已接纳热加入者自下一层起计入。
- **人数缩放表（彻底替代现行四人特例）**：
  - 删除 `src/EtgMultiplayerEnemyStatus.cs:1385-1423` 中的硬编码四人 `×1.50` / Boss 限伤 `×2.00`。
  - 1 / 2 / 3 / 4 人：生命基准 `1.00 / 1.15 / 1.35 / 1.50`，Boss DPS 上限倍率 `1.00 / 1.35 / 1.70 / 2.00`；关闭「人数动态平衡」时两项均为 `1.00`。
- **生命与限伤安全注入点**：
  - `decompiled/AIActor.cs:386-401,903-917` 的 `BaseLevelHealthModifier` 原生含双人加成，且会被 `MajorBreakable.cs:156` 与 `MirrorImageBehavior.cs:130` 读取。因此将人数生命项收窄到敌人 `AIActor.Awake` 的层倍率计算与 `BecomeBlackPhantom` 封顶读取，重建为 `level.enemyHealthMultiplier * playerScale`（彻底消除原生双人叠加与四人二次相乘），不全局污染可破坏物。
  - **未黑化难度生命**：主机在 `AIActor.Start` 黑化判定完成后按敌人类型施加**一次**（小怪乘 `MobHpBps`，主 Boss 乘 `BossHpBps`，如四人困难为 `1.50 × 1.15 = 1.725` / `1.50 × 1.20 = 1.80`），调用 `HealthHaver.SetHealthMaximum(target, null, true)` 保比例（`decompiled/HealthHaver.cs:511-538`）；保留按击数计生命（`UsesSimpleHealth` 等）例外，不拦通用 `SetHealthMaximum` setter 以防破坏 `BeholsterController`、`ShelletonRespawnController`、`TBulonController` 等原生语义。
  - **Boss DPS 上限**：仅在 `HealthHaver.Start` 后对正式 Boss 且原 `m_bossDpsCap > 0` 的实体覆写 `m_bossDpsCap = level.bossDpsCap * playerDpsScale`（`decompiled/HealthHaver.cs:412-437,667-670`）；不改动无上限 Boss，不叠加难度倍率，不动单次 `damageCap` 与三秒衰减池。

### 4.2 移速、攻速、黑化概率与不重复叠加

- **小怪移速与攻击频率**：普通未黑化小怪移速乘 `MobMoveBps / 10000f`（`decompiled/AIActor.cs:1139-1160`），攻击冷却推进乘 `MobAttackRateBps / 10000f`（仅对普通小怪叶子冷却生效，注意 `GameActorFreezeEffect.cs:209,267` 会临时覆写 `CooldownScale`）。
- **独立黑化概率（零诅咒副作用）**：在 `src/EtgMultiplayerJammed.cs:489-565,606-617` 主机单次掷点处改为 `min(1f, baseChance + extraPp / 100f)`（小怪 +5/+12 pp，困难适配 Boss +25 pp，地狱白名单 Boss 强制）；保留 `PreventBlackPhantom`、原生强制与同伴门禁，客机不掷点。绝不修改玩家 `PlayerStats.GetTotalCurse`（`decompiled/PlayerStats.cs:77,515-524`），不触发诅咒之主（`src/EtgMultiplayerLordOfTheJammed.cs:381-387`）或拟态怪/黑化宝箱变动。
- **黑化不重复叠加**：黑化敌人/Boss 保留本层人数项，但**不叠加**未黑化难度生命、移速、攻击间隔或精英加成（沿用 `src/EtgMultiplayerJammed.cs:65-72,313-327` 与 `decompiled/AIActor.cs:1903-1974`）。若敌人后天被转黑（如 `src/EtgMultiplayerChallengeConsumers.cs:222`），在 `BecomeBlackPhantom` 前先撤销已施加的普通难度/精英修饰，解除黑化时再按记录状态恢复一次；客机解除黑化时同样回填主机权威生命（补齐 `src/EtgMultiplayerJammed.cs:931-957`）。

### 4.3 精英敌人首版规范

- **生成规则**：普通档关闭；困难/地狱仅在普通战斗房按楼层（1 层 / 2–3 层 / 4+ 层）抽一次（困难 `10% / 15% / 20%`，地狱 `15% / 25% / 30%`），每房**最多 1 名**，在合格的未黑化常规小怪中等权抽选（排除 Boss、副 Boss、召唤物、分身、按击数怪与特殊房）。
- **词条与互斥**：**与黑化互斥**（后天转黑自动撤销精英且本房不补）。二选一各 50%：
  1. **疾行（Swift，类型 1）**：青色头顶双箭头标识，移速额外 `×1.15`；
  2. **坚韧（Tough，类型 2）**：金色头顶盾牌标识，最大生命额外 `×1.20`。
  不增加接触伤害、额外弹幕、死亡爆炸或新无敌机制，确保可无伤。
- **网络同步**：扩展 `src/EtgMultiplayerEnemyStatus.cs` 的 `0x8B` 状态包增加 1 字节 `EliteKind (0/1/2)`，随差分、周期刷新、待绑定缓存与重连基线同步（因 `0x8B` 走不可靠通道，`src/EtgMultiplayerTransportPolicy.cs:358`，绝不能只发一次）；客机仅渲染独立图标/描边，不覆盖中毒、闪白与黑化材质。严禁借用 `EtgMultiplayerEnemyHealthWire` 血量包夹带精英位。

### 4.4 现场救援、战后复活与经济奖励资格

- **现场救援**：按本层锁定人数选用 `DuoRescueMs`（`<=2` 人：3.0 / 3.0 / 3.5 s）或 `TeamRescueMs`（`>=3` 人：3.0 / 3.5 / 4.0 s），同步更新完成判定、协议校验上限与进度条分母（`src/EtgMultiplayerLifecycle.cs:23-28,1081-1089,1313-1321,1575-1608,1787,2068`）。拉起后血/甲按 `RescueHalfHearts / RescueArmor` 生效（普通 1 心 / 2 甲，困难与地狱半心 / 1 甲）；保留移动/受伤中断、2 秒无敌与 0.75 秒演出，**不修改换层复活路径**（`src/EtgMultiplayerLifecycle.cs:1917-1955`）及专属复活道具（`:1230-1266`）。
- **Boss 战后自动复活**：在 `src/EtgMultiplayerBossRevival.cs:19-61,258-278` 原生 `ResurrectFromBossKill` 协程完成（`decompiled/PlayerController.cs:2495-2533,2575-2593`）后，仅对真实 Boss 战后复活应用 `BossReviveHalfHearts / BossReviveArmor`（普通原样、困难 1 心 / 2 甲、地狱半心 / 1 甲）；**显式排除复用同类型的热加入等待复活 `LifeReasonMidRunWait`**（`src/EtgMultiplayerMidRunJoin.cs:580-597`）。复活箱保持关闭（`src/EtgMultiplayerChestRevival.cs:29-40`）。
- **经济与霸权币**：
  - **整层弹壳**：在 `decompiled/Dungeonator/Dungeon.cs:556-641` `AssignCurrencyDrops` 算出整层整数预算（Sherpa 修正后、分池前）乘 `ShellBudgetBps` 并四舍五入整除一次。
  - **Boss 霸权币**：仅主机在 `decompiled/AIActor.cs:2550-2598` `HandleLootPinata` 最终正数、最后一只主 Boss 且原生无伤翻倍后，调整唯一 `SpawnCurrency(..., true, ...)` 参数：困难 `+1`、地狱 `×2`；按 `(epoch, generation, encounterRoomKey)` 记账一次（换体沿用、续局保留已兑集合），零奖/副 Boss/教程/捷径/Boss Rush 原样。
- **自定义奖励资格纯函数 `EvaluateRewardTier(RunDifficultyRules r)`**：
  - 若 `ScaleByPlayers && Elites && EnhancedBoss` 为真，且 `MobHpBps >= 13000 && BossHpBps >= 14000 && MobMoveBps >= 11000 && MobAttackRateBps >= 12000 && BossIntervalBps <= 9000 && MobJamPp >= 12 && BossJamPp >= 100 && ForceJamEligibleBoss && DuoRescueMs >= 3500 && TeamRescueMs >= 4000 && RescueHalfHearts <= 1 && RescueArmor <= 1 && BossReviveHalfHearts <= 1 && BossReviveArmor <= 1`（非 `255`）→ 判定为**地狱收益档**（弹壳 +20%，霸权币 ×2）。
  - 否则若 `ScaleByPlayers && Elites && EnhancedBoss` 为真，且上述各项均达到或严于困难档标准（`MobHp >= 11500, BossHp >= 12000, MobMove >= 10500, MobAttackRate >= 11000, BossInterval <= 9500, MobJam >= 5, BossJam >= 25, DuoRescue >= 3000, TeamRescue >= 3500, Rescue <= 1/1, BossRevive <= 2/2` 非 `255`）→ 判定为**困难收益档**（弹壳 +10%，霸权币 +1）。
  - 其余全部归为**普通收益档**（原样）。

---

## 5. 全量逐个强化 Boss 架构与 `#2173` 特殊模式完整规格

### 5.1 逐个强化 Boss 公共框架与安全缩冷却规则

严格遵守 `AGENTS.md` 不过度抽象原则：使用 C# 5 静态 `Dictionary<string, BossEnhancementEntry>`（键 `AIActor.EnemyGuid`，`decompiled/AIActor.cs:78`），**并在 GUID 查表前设一处 `BossStatuesController` 特判入口**（四杀柱四子体均走空 `EnemyGuid` 路径，`src/EtgMultiplayerEnemyResources.cs:9-10,35-54`，严禁填假 GUID）。每个条目包含：`AllowedTilesets`、`AllowPatternEnhancement`、`AllowForceJam`、`HellUnjammedHpBps`（地狱预设未黑化替代生命万分比，替换基础 `14000`）与 `Action<AIActor, RunDifficultyRules> BindEntity`。

1. **出生分流（不等 Intro）**：主机在 `AIActor.Start` / `EtgMultiplayerJammed.cs:489-565` 单次掷点内按条目分流。`AllowForceJam == false` 的 Boss **同时禁吃困难 +25 pp 与地狱 +100 pp 额外黑化**（仅保留原版自然黑化与 `PreventBlackPhantom`），避免概率路径变相强黑；已黑化只留人数项，后天转黑前撤销普通难度生命与叶子绑定，解黑按基数恢复一次。
2. **统一绑定与释放**：正常 `GenericIntroDoer.EndSequence`、静默 `OnIntroFinished`、`GatlingGullIntroDoer.EndSequence`、`AdvancedDraGunIntroDoer.EndIntro` 统一汇入 `EtgMultiplayerBossAssembly.cs:158-171,339-347` 首次放行 `BehaviorSpeculator.Update` 前的实例去重绑定（绝不改 Prefab）；`OnPreDeath` 停缩、`OnDeath`/销毁/卸层释放，换体静默退役不计击杀。
3. **统一安全缩冷却（唯一钩子）**：仅沿普通选一 `AttackBehaviorGroup` 下钻匹配独立 `ShootBehavior.BulletScript.scriptTypeName`（遇串行 `SequentialAttackBehaviorGroup`、并行 `SimultaneousAttackBehaviorGroup`、无敌/位移/心脏组即止）。仅在完整自然结束、无同场残留威胁且叶子原值 `orig > safeMin` 时，在 `BasicAttackBehavior.UpdateCooldowns`（`decompiled/BasicAttackBehavior.cs:340-357`）原生写入后修改 `speculator.AttackCooldown = Mathf.Max(effectiveMin, orig * ratio)`（困难 `0.95`、地狱 `0.90`；`effectiveMin = Mathf.Max(tableSafeMin, maxActiveDodgeRollTime + 0.10f)`，依据 `decompiled/DodgeRollStats.cs:34-47`）；绝不回写叶子模板，不改 `CooldownScale`、`GlobalCooldown`、组冷却、预警或弹速。

### 5.2 全量 17 场正式 Boss 逐个强化规格表与 10 层场地白名单

#### 完整场地白名单与硬豁免（战斗白名单 vs 霸权币增奖名单分离）

- **10 层战斗启用白名单**（对 `Dungeon.tileIndices.tilesetId` 做精确枚举 `switch`，拒绝组合值，`decompiled/GlobalDungeonData.cs:6-25`）：
  `CASTLEGEON`、`GUNGEON`、`MINEGEON`、`CATACOMBGEON`、`FORGEGEON`、`HELLGEON`、`SEWERGEON`、`CATHEDRALGEON`（注：Abbey 枚举为 `CATHEDRALGEON = 8`，原版无 `ABBEYGEON`）、`RATGEON`、`OFFICEGEON`。
- **必须同时满足的覆盖态与模式硬豁免**：
  - `CurrentLevelOverrideState == NONE || (tileset == RATGEON && CurrentLevelOverrideState == RESOURCEFUL_RAT)`（严格排除 `CHARACTER_PAST / TUTORIAL / END_TIMES / FOYER / DEBUG_TEST`，严禁用 `override != NONE` 粗判 Past）；
  - 任一 `d.IsGlitchDungeon || d.IsEndTimes || d.SetTutorialFlag || gm.InTutorial || GameManager.IsGunslingerPast || GameManager.IsCoopPast || CoopPastDuelActive()` 或 `CurrentGameMode == BOSSRUSH / SUPERBOSSRUSH`（`decompiled/GameManager.cs:22-45,503-524`、`src/EtgMultiplayerCoopPastDuel.cs:206-219`）一律硬豁免；
  - 鼠王 P3 拳赛硬豁免：`PunchoutController.IsActive || IsParallelPunchoutActive() || (minigameAuthority.IsActive && minigameAuthority.Kind == MinigameKind.Punchout)`（`src/EtgMultiplayerMinigameAuthority.cs:99-182`），P2 拆体即停，绝不改拳赛帧窗/星星/输入/结算。
- **霸权币增奖名单分离**：每场共用奖励键 `K = (epoch, generation, encounterRoomKey)`（多体/换体/鼠 P1→P2/双龙共用初始房键，续局保留已兑集合）。仅在主机最终正式主体 `AIActor.HandleLootPinata` 唯一正数 `SpawnCurrency(..., true, ...)` 处调整（困难 `+1`、地狱 `×2`）；**`HELLGEON`（巫妖三体）、`RATGEON` 原生基础币置零且 `SHORTCUT` 捷径禁增奖，最终 0 币不消费、不补币**（`decompiled/AIActor.cs:2550-2598,2608-2634`）。

#### 全量 17 场正式 Boss 逐个施工表（零暂缓）

> 下表 `D/`=`decompiled/`、`S/`=`src/EtgMultiplayer`；`AllowForceJam=false` 行的地狱未黑生命为**替代**基础 `1.40` 的预设系数（困难保持 `1.20`，自定义按锁定 `BossHpBps`），再乘本层人数基准一次。

| 层 / 场地 | Boss 与精确 `EnemyGuid` | 绑定、阶段切换与现有 Mod 隔离边界 | 唯一准缩叶子与 `safeMin`（绝不缩项） | `AllowForceJam` 与地狱替代 |
|---|---|---|---|---|
| 1F `CASTLEGEON` | **Gatling Gull**<br>`ec6b674e0acd4553b47ee94493d66422` | 独立 `D/GatlingGullIntroDoer.cs:267-307` 绑定；跳跃落地不重绑，濒死保留清场；沿用 `S/GullIntroPresentation.cs`、`S/GullOutro.cs` | `D/GatlingGullFanSpray.cs:36-67` → **0.95s**（须计时自然耗尽；禁缩火箭/跳跃/近战/走射/濒死） | **`true`**（原生黑化，不叠未黑化倍率） |
| 1F `CASTLEGEON` | **Bullet King**<br>`ffca09398635467da3b1f4a54bcfda80` | 通用开场只绑王（随从/权杖非换体）；沿用 `S/BulletKingPresentation.cs`、`S/BossDeath.cs:134` | `D/BulletKingHomingRing1.cs:19-63` → **1.25s**（整波完成；禁缩旋扫/砸地/吸附） | `false`；地狱未黑 **×1.50**（黑弹 600 tick 追踪叠压） |
| 1F `CASTLEGEON` | **Trigger Twins**<br>Smiley `ea40fcc863d34b0088f490f4e57f8913`<br>Shades `c00390483f394a849c36143eb878998f` | 同房两 GUID 分别绑定、共用 K；首死预告起停缩，幸存者 `D/BroController.cs:159-216` 狂暴回血至 `maxHp×0.5` 不再乘血；沿用 `S/BossActorVisuals.cs` | `D/BulletBrosTridentAttack1.cs:8-17` **1.15s** / `D/BulletBrosSweepAttack1.cs:13-29` **1.20s**（仅双方未黑且同伴未出招；禁缩狂暴/跳射/换位/增援） | `false`；双方各 **×1.45**（双体独立黑化交错封路） |
| 2F `GUNGEON` | **Beholster**<br>`4b992de5b4274168a8878ef9bf7ea36b` | 出生按房名排除同 GUID 的 `DoubleBeholsterRoom01`（漏洞双魔眼）；沿用 `S/BeholsterChildren.cs`、`S/BeholsterCharge.cs`、`S/MimicBeam.cs` | `D/BeholsterShootBehavior.cs:52-83` → `D/BeholsterWave1.cs:8-28` **1.25s**（激光/召唤弹/小眼均不在场；禁缩火箭/触手/激光） | `false`；地狱未黑 **×1.55**（黑化使火箭 `2→4` 齐射且子体强黑） |
| 2F `GUNGEON` | **Gorgun (Meduzi)**<br>`c367f00240a64d5d9f3c26484dc35833` | `D/MeduziIntroDoer.cs:46` 绑定；潜入出水保留同实例禁重加血；沿用 `S/SpecialBosses.cs:67-106`、`S/MeduziCrawl.cs` | `D/MeduziSpinFire1.cs:14-24` → **1.10s**（仅水面独立旋射 29×6 结束；禁缩潜水/石化波/Scream1&2） | `false`；地狱未黑 **×1.50**（潜水换位+石化波挤压背身窗口） |
| 2F `GUNGEON` | **Ammoconda**<br>`da797878d215453abba824ff902e21b4` | 只绑头（身节共享 `HealthHaver` 无独立 GUID），炮台独立阻黑不套 Boss 倍率；沿用 `S/ReplicaParts.cs`、`S/BashelliskDeathCapture.cs` | `D/BashelliskShootBehavior.cs:17-31` → `D/BashelliskCircleBursts1.cs:10-18` **1.30s**（单节且全身 `IsShooting` 清零；禁缩吞噬/buff 期/蛇形/侧波） | `false`；头 **×1.45**（吞噬加速 buff 与黑化叠压走位） |
| 3F `MINEGEON` | **Treadnaught**<br>`fa76c8cfdf1c4a88b55173666b4bc7fb` | `D/TankTreaderIntroDoer.cs:52-67` 绑定本体（炮塔为部件，援兵 `47bdfec2...` 不入表）；沿用 `S/TreadnaughtPresentation.cs`、`S/EnvironmentColumns.cs` | `D/TankTreaderGuySpray1.cs:9-19` → **1.50s**（非召唤弹、42 发完且无存活援兵；禁缩跟踪导弹/散射/封区/冲锋） | `false`；地狱未黑 **×1.50**（炮塔+破柱+黑弹召唤强黑援兵） |
| 3F `MINEGEON` | **Cannonbalrog**<br>`5e0af7f7d9de4755a68d2fd3bbc15df4` | `D/GiantPowderSkullIntroDoer.cs:62-83` 同体绑定；暗室 Mergo 隐身/传送不重绑；沿用 `S/CannonbalrogEyes.cs`、`S/RoomLighting.cs` | 仅明室 `D/GiantPowderSkullEyesSprinkler1.cs:6-23` → **1.35s**（禁缩 Mergo 暗室/滚撞反弹/CannonVolley） | `false`；地狱未黑 **×1.50**（暗室随机射点+复明碰撞叠加） |
| 3F `MINEGEON` | **Mine Flayer**<br>`8b0dd96e2fe74ec7bebc1bc689c0008a` | 同体绑定；藏钟 `78a8ee40...` 与地雷 `566ecca5...` 不重绑不增奖；沿用 `S/MineFlayerVisuals.cs`、`S/MineFlayerTrailCapture.cs` | `D/MineFlayerShoot1.cs:19-51` → **1.75s**（5 轮完且无活钟/雷/残环；禁缩藏钟/MineCircle/MineSeeking/SoundWaves） | `false`；地狱未黑 **×1.50**（反射波+半血 12 雷封回程） |
| 4F `CATACOMBGEON` | **Kill Pillars**<br>父 `BossStatuesController`（四子体空 GUID） | GUID 查表前按 `BossStatuesController + allStatues` 识别，根调度器仅绑一次；末柱变 Kali 补至 75% 不二次乘血；沿用 `S/StatueEye.cs`、`S/StatueTrail.cs` | 仅 4 体存活全落地队列空时缩根 `D/BossStatuesLineBehavior.cs:46-55` → **1.80s**（3/2/1 体与狂暴不缩；禁缩圆阵/踩踏/准星/Kali 螺旋） | `false`；各柱 **×1.45** 一次（四体已有强黑脉冲与末柱回血） |
| 4F `CATACOMBGEON` | **High Priest**<br>`6c43fddfd401456c916089fdd1c99b1c` | `D/HighPriestIntroDoer.cs:44-75` 同体绑定（传送动画非换体）；不覆写 `S/ChallengeRooms.cs:336-353` 保存的 Mergo 冷却 | 仅明室 `D/HighPriestCrossSprinkler1.cs:6-17` → **1.50s**（无追踪/墙弹残留；禁缩 Mergo 暗室/墙弹/AmuletPulses/FaceShoot） | `false`；地狱未黑 **×1.50**（暗室双计时出弹与墙弹叠加） |
| 4F `CATACOMBGEON` | **Wallmonger**<br>`f3b04a067a65492f8b279130323b41f0` | `D/DemonWallIntroDoer.cs:15-25` 同体绑定；沿用 `S/SpecialBosses.cs:273-435`、`S/DemonWallDeathSampler.cs` | 仅走廊前半程、无中线火/横墙残留时缩 `D/DemonWallBasicWaves1.cs:16-39` → **1.80s**（禁缩推进/铺火/全宽横墙/变速列） | `false`；**维持 ×1.40**（不额外加血以免压缩顶墙前输出窗） |
| 5F `FORGEGEON` | **High Dragun**<br>`465da2bb086a4a88a803f79fe3a27677` | `D/DraGunIntroDoer.cs:105-118` 绑定；进入 `NearDeathTriggerHealth` 心脏阶段即停常规叶子且不重赋血；沿用 `S/DragunBridge.cs` | `D/DraGunFlameBreath1.cs:9-17` → **1.25s**（排除 `DraGunHeadShootBehavior`；禁缩飞刀/火箭/扫息/心脏负空间） | `false`；地狱未黑 **×1.45**（飞刀实体+火箭残弹挤压落脚） |
| 5F `FORGEGEON` | **Advanced Dragun**<br>`05b8afe0b6cc4fffa9dc6036fa24c8ec` | 幼龙金化时旧体静默退役解绑、新体 `D/AdvancedDraGunIntroDoer.cs:106-120` 独立绑定（`isAdvanced` 无普通心脏）；两龙共用龙房 K | `D/DraGunFlameBreath2.cs:16-73` → **1.60s**（慢弹消退后；禁缩 `DraGunRocket2`/刀炎/Mac10/BigNoseShot2） | `false`；地狱未黑 **×1.50**（二型插波缺口防后招占用） |
| 6F `HELLGEON` | **Lich Ⅰ / Megalich Ⅱ / Infinilich Ⅲ**<br>Ⅰ `cd88c3ce60c442e9aa5b3904d31652bc`<br>Ⅱ `68a238ed6a82467ea85474c595c49c6e`<br>Ⅲ `7c5d5f09911e49b78ae644d2b50ff3bf` | 枪手过去双体整支排除；Ⅰ→`LichRoom02`→Ⅱ→`LichRoom03`→Ⅲ 各体 `IntroDoer` 独立绑定、前两体死亡拆组件不结奖、**三体均不增奖**；沿用 `S/LichCosmic.cs`、`S/BossDeath.cs:284-294` | Ⅰ：`D/LichNormalShoot1.cs:9-24` **1.10s**<br>Ⅱ：`D/MegalichSpew1.cs:25-84` **1.60s**（尾弹已清）<br>Ⅲ：`D/InfinilichBasicSwingLeft1/Right1.cs:11-26` 各 **1.25s**（禁缩快拔追踪/烟环/砸击/负空间扇区/转束/链墙/变形） | `false`；Ⅰ **×1.45** / Ⅱ **×1.50** / Ⅲ **×1.45** |
| 隐藏 `SEWERGEON` | **Blobulord**<br>`1b5810fafbec445d89921a4efb4e42b7` | `D/BlobulordIntroDoer.cs:44-50` 绑定；死后爬行体 `d1c9781f...` 不绑不计奖；沿用 `S/BlobulordPresentation.cs` | `D/BlobulordFirehose1.cs:19-42` → **1.25s**（210 发喷完；禁缩分裂/移动喷洒/反弹环/四波砸地） | `false`；地狱未黑 **×1.50**（移动加成与残弹压退路） |
| 隐藏 `CATHEDRALGEON` | **Old King**<br>`5729c8b5ffa7415bb3d01205663a33ef` | 同体绑定，侍从 `02a14dec...` 不另绑；沿用 `S/OldKingPresentation.cs`、`S/Bosses.cs:1869-1887`（禁按共享控制器套普通王） | `D/BulletKingQuadShotHard1.cs:4` → **2.20s**（留 30+90 tick 偏转消隐余量；禁缩旋扫/砸地/吸附/追踪环/酒杯） | `false`；地狱未黑 **×1.45**（已有高速分支与强制黑弹追踪环） |
| 隐藏 `RATGEON` | **Resourceful Rat P1 / Metal Gear Rat P2**<br>P1 `6868795625bd46f3ae3e4377adce288b`<br>P2 `4d164ba3f62648809a4a82c90fc22cae` | P1 钻地解绑不结奖，P2 `D/MetalGearRatIntroDoer.cs:132-149` 独立绑定（Tailgun/Radome 不另加血），两房共用 P1 房键（`RATGEON` 零基础币不补币）；**P3 拳赛拆体即停硬豁免**；沿用 `S/RatBossRooms.cs` | P1：`D/ResourcefulRatQuickDaggers1.cs:21-84` **1.30s**（独立单轮；禁缩多段飞刀/陷阱/奶酪轮/鼠尾）<br>P2：`D/MetalGearRatIconStomp1.cs:33-109` **1.60s**（双部件破损后静止独立叶子；禁缩位移/光束/导弹/转轮/尾炮） | `false`；P1 **×1.45** / P2 **×1.45**（跨陷阱落位与破件残弹窗） |
| 遭遇 `2F/3F/4F` | **Door Lord**<br>`9189f46c47564ed588b9108965f975c9` | 仅原生 `OverrideBosses` 命中，`D/BossDoorMimicIntroDoer.cs:81-112` 绑定、传送不重绑；沿用 `S/DoorLordScene.cs` | `D/BossDoorMimicWaves1.cs:14-31` → **1.10s**（7 波全完；禁缩传送回旋/多波/喷火/激光） | `false`；地狱未黑 **×1.50**（传送落点与挡门空间受限） |
| 隐藏 `OFFICEGEON` | **R&G Agunim (Helicopter)**<br>`41ee1c8538e8474a82a74c4aff99c712` | 并核 `D/HelicopterDeathController.cs:23-110` 与 `D/HelicopterIntroDoer.cs:29-49`；**严格排除 Past Agunim `2ccaa1b7...` 与 Cannon `39dca963...`**；沿用 `S/HelicopterDeath.cs` | `D/HelicopterRandomSimple1.cs:16-65` → **1.35s**（两轮完；禁缩连发/长驻火焰/递归闪电/追位） | `false`；地狱未黑 **×1.50**（追位叠火焰+递归闪电侵占落脚点） |

### 5.3 大厅原版挑战模式完整直选规格与 `#2173` 防雷清单

对照 `docs/current/special-modes-redteam-20261205.md`（R）与证据文档（E），彻底清除挑战模式暂缓项：

1. **大厅挑战模式（`关闭 / 标准 / 双倍`）完整直选与扣费规格**：
   - **房主原生解锁核验**（读房主 `GameStatsManager.Instance`，`decompiled/GungeonFlags.cs:246-252`）：
     - 标准（`ChallengeModeType.ChallengeMode`）：`GetFlag(GungeonFlags.DAISUKE_ACTIVE_IN_FOYER)`（56505，不可用 `DAISUKE_IS_UNLOCKABLE` 56520 替代）；未解锁置灰提示「房主尚未解救大助 / The host must rescue Daisuke.」。
     - 双倍（`ChallengeModeType.ChallengeMegaMode`）：同时满足 `DAISUKE_ACTIVE_IN_FOYER && GetFlag(GungeonFlags.DAISUKE_CHALLENGE_COMPLETE)`（56515，不以 `ITEM_UNLOCK` 替代）；未通关置灰提示「房主须先在挑战模式击败枪龙 / The host must defeat the Dragun in Challenge Mode.」。
   - **霸权币价格与零重复扣费**：
     - 采用原版快速重开阶梯（`decompiled/AmmonomiconDeathPageController.cs:647-705`）：按购买前 `n = GetPlayerStatValue(TrackedStats.CHALLENGE_MODE_ATTEMPTS)` 计价，`n < 30` 为标准 **6 币 / 双倍 12 币总价**，`n >= 30` 为标准 **1 币 / 双倍 2 币总价**（注：无“通关即 1 币”源码依据；仅房主付费，客机零扣）。
     - 若房主已在前厅大助处付款开启同档持续挑战，应付为 `0` 且禁止大厅免费覆盖已付档；当大厅已选非零档自动结算时，`EtgMultiplayerNpcModeServices.cs:8-29` 在大助 `Take Metas / Take Metas 2` 前发 `RESTART → Idle/EndConversation` 防二次扣费（严禁两跳 BFS 或假 Finish）。
   - **唯一提交点、互斥与可逆回滚**（`src/EtgMultiplayerFoyerLobby.cs:870-885`）：
     - 仅在 `CanCommit` 通过后（L877）、`StartSession`（L880）前按 `(lobbyEpoch, lobbyStartId)` 主线程一次性提交；严禁在 ACK、倒计时、Early 或 `StartSession(true)` 扣费。
     - 互斥检查：读取 `foyerRushFrozen && (foyerRushSelection.Value.IsBossRush || foyerRushSelection.Value.IsSuperBossRush)`（`src/EtgMultiplayerFoyerBossRush.cs:540-595`，不能只看会被重置的 `gm.CurrentGameMode`）；与持续挑战冲突时拒绝启动并保留已付状态。
     - 可逆扣费与回滚：仅当房主 `IsInSession && balance >= cost > 0` 时调用 `RegisterStatChange(TrackedStats.META_CURRENCY, -cost)` 并回读差额，用局部 `try/finally` 包裹扣款、冻结规则与 `StartSession`；若未越过 `sessionStarted = true` 中止，立即补回实扣差额一次并 `CancelLobbyStart` + 清准备；成功后刷新 `GameUIRoot.Instance.UpdatePlayerConsumables(...)` 并调用 `MoveSessionStatsToSavedSessionStats() → GameStatsManager.Save()`。
   - **零重复计次与恢复权威**：
     - 仅在房主大厅新购首次创建 root 时让原生 `ChallengeManager.Start` 计一次尝试；**客机镜像、热加入、重连与 HCP 19/20 冷续**按具体 root 实例标注，在 `ChallengeManager/<Start>c__Iterator0.MoveNext` 仅绕过 L93–97 计次与阈值解锁块（保留 L89、92、98–109，`decompiled/ChallengeManager.cs:87-109`）。
     - 改造 `src/EtgMultiplayerChallengeRoomTransport.cs:63-85` 丢弃持续档不符快照（仅全局关闭允许枪王临时 `3`）；移除 `src/EtgMultiplayerRecoveryState.cs:551` 全局回写，联机屏蔽 `decompiled/MidGameSaveData.cs:132-143` 全局 setter。
2. **彩虹 / 涡轮 / 祝福独立与高危叠加保护**：
   - 选困难/地狱**绝不**自动开启彩虹、涡轮或祝福；彩虹下保持关闭复活箱（R:A9）；祝福保持个人保存不重删枪（R:A12）；涡轮客机改运行期镜像、**不覆写客机本地设置**（修复 `src/EtgMultiplayerHostContinuation.cs:485-486`）。
   - 当本局开启 **Turbo（涡轮）** 或 **持续 Challenge Mode** 时，自动停用本方案新增的 Boss 强制黑化、逐 Boss 招式提速与精英生成（保留原版模式效果与人数血量平衡）。
   - 严禁复刻旧红队禁踩坑：`y=536` 坐标、`0x0B[25]` 借位、`0xA6[146]` 借位、Vitals Meter 借位与旧 `C391` 版本号（R:A1-3,§4.5）。

---

## 6. 测试夹具、Harmony 契约与渐进式里程碑拆分

### 6.1 统一编译、单测与 Harmony 契约门禁

- **编译门禁**：`pwsh -NoProfile -File build_and_run.ps1 -BuildOnly`（`-nostdlib+ -langversion:5`，仅编译 `src/` 顶层 `*.cs`，`build_and_run.ps1:96-117,133-140`）。
- **Harmony 契约门禁**：`pwsh -NoProfile -File tools/check_harmony_contracts.ps1`（临时编译 `tools/HarmonyContractChecker.cs` 经 Mono.Cecil 核验显式 `Harmony.Patch` 注册的目标方法、重载 `Type[]`、static 补丁、`__instance`/`__result`/`___字段` 与参数名匹配；**不扫描 `[HarmonyPatch]` 特性**，新补丁必须走 `EtgMultiplayerMod.cs` 显式安装器，且需核查未解析计数为 0，不能只看 exit 0）。
- **离线单测规范**：新建 `tests/Difficulty<X>Tests.cs` + `tests/test_plan_2367_<x>.ps1`，在独立 `build/` 子目录用 `csc /langversion:5` 直接同编无 Unity 依赖的真实产品策略/编解码文件（参照 `tests/BirthGroupPolicyTests.cs`）；既有回归入口保留 `tests/test_foyer_lobby.ps1`、`tests/test_protocol_revision_sync.ps1`、`tests/test_version_badge.ps1`（勿使用已退役的 `tools/run_contract_tests.ps1`）。

### 6.2 渐进式 9 里程碑拆分（DAG：`M1 → M2 → M3 / M4 → M5 → M6a → M6b / M6c → M7`）

每个里程碑均具备独立文件边界、可独立编测合入，并支持后续用 Magpie Dot 按无写冲突分组并发施工（公共注册与版本变更由主协调者串行收口）：

| 里程碑 | 建议范围与依赖 | 新增文件（`src/` 顶层与 `tests/`） | 修改现有文件 | 离线单测与 Harmony 契约验收 | Magpie Dot 并发派工建议 |
|---|---|---|---|---|---|
| **M1：规则结构、大厅 UI 与协议升级** | 无前置；落地 16 项规则、`RunDifficultyRules` 32B、`C403/0.403.0`、`0xA6(184B)/0xA5(24B)`、主菜单规则卡+自定义弹窗、Steam `etgm_diff` 与本地偏好 | `src/EtgMultiplayerDifficultyRules.cs`<br>`src/EtgMultiplayerDifficultyWire.cs`<br>`tests/DifficultyLobbyTests.cs`<br>`tests/test_plan_2367_lobby.ps1` | `src/EtgMultiplayerProtocol.cs`<br>`src/EtgMultiplayerMod.cs`<br>`src/EtgMultiplayerLobbyRules.cs`<br>`src/EtgMultiplayerFoyerLobby.cs`<br>`src/EtgMultiplayerLobbyPanel.cs`<br>`src/EtgMultiplayerLobbyPresentation.cs`<br>`src/EtgMultiplayerSteamDirectory.cs`<br>`src/EtgMultiplayerBrowserUi.cs`<br>`src/SteamRoomListing.cs`<br>`tests/FoyerLobbyRulesTests.cs`<br>`tests/test_foyer_lobby.ps1` | 16 项预设全等/越界拒收/步长对齐黄金向量；`ConfigRevision` 防旧准备竞态；`test_protocol_revision_sync.ps1` & `test_version_badge.ps1` 通过；无新增 Harmony 钩 | 4 路并发：`[规则+编码]` / `[大厅UI+弹窗]` / `[Steam列表+UI]` / `[单测夹具]`，协议常量与 `Mod.cs` 串行收口 |
| **M2：开局锁定、换层同步与 HCP 19/20 续局** | 依赖 **M1**；落地每层参战人数锁定、`0x0B` 60B 头扩容、热加入/重连不重算、`HCP 19/20` `DIF1` 块与旧档迁移提示、返回组队修改 | `src/EtgMultiplayerDifficultyRun.cs`<br>`tests/DifficultyRunTests.cs`<br>`tests/test_plan_2367_run.ps1` | `src/EtgMultiplayerFoyerLobby.cs`<br>`src/EtgMultiplayerFloors.cs`<br>`src/EtgMultiplayerBossRushFloors.cs`<br>`src/EtgMultiplayerCompatCustomFloor.cs`<br>`src/EtgMultiplayerHostCheckpointState.cs`<br>`src/EtgMultiplayerHostContinuation.cs`<br>`src/EtgMultiplayerRecoveryState.cs`<br>`src/EtgMultiplayerSession.cs`<br>`tests/FloorRuntimeTests.cs`<br>`tests/HostCheckpointRuntimeTests.cs` | `0x0B` 普通/鼠关/自定义键编解码；早发与正式广播一致；热加入/短断/倒地人数不变；HCP 16–18 显式迁移普通与 19/20 缺损拒绝；无新增 Harmony 钩 | 3 路并发：`[DifficultyRun+Floors]` / `[HCP19/20+Continuation]` / `[离线单测]` |
| **M3：人数平衡、攻速与独立黑化概率** | 依赖 **M2**；替换现行四人特例、落地 1–4 人生命与 Boss DPS 上限、小怪移速/攻频、无诅咒副作用黑化与黑化不叠乘 | `src/EtgMultiplayerDifficultyScaling.cs`<br>`tests/DifficultyScalingTests.cs`<br>`tests/test_plan_2367_scaling.ps1` | `src/EtgMultiplayerEnemyStatus.cs`<br>`src/EtgMultiplayerJammed.cs`<br>`src/EtgMultiplayerMod.cs`（补丁注册）<br>`tests/FourPlayerJammedScenario.cs` | 1–4 人与关闭开关算例（四人困难 `1.725 / 1.80`）；无 DPS 上限 Boss 不增上限；后天转黑撤销与解除恢复；`check_harmony_contracts.ps1` 核验 `AIActor.Awake/Start`、`HealthHaver.Start`、`BecomeBlackPhantom` | 3 路并发：`[DifficultyScaling纯算法]` / `[EnemyStatus+Jammed接线]` / `[单测]`（可与 **M4** 跨票并发） |
| **M4：分档救援、战后复活、弹壳与霸权币奖励** | 依赖 **M2**（可与 **M3** 并行）；落地 2人/3–4人读条、拉起与战后心甲（排除热加入复活）、整层弹壳一次缩放、Boss 霸权币 `+1 / ×2` 与自定义奖励资格 | `src/EtgMultiplayerDifficultyRewards.cs`<br>`tests/DifficultyRescueRewardsTests.cs`<br>`tests/test_plan_2367_rescue_rewards.ps1` | `src/EtgMultiplayerLifecycle.cs`<br>`src/EtgMultiplayerBossRevival.cs`<br>`src/EtgMultiplayerMod.cs`（补丁注册）<br>`tests/test_plan_2311_w1_g4_dual_rescue.ps1` | 双人/多人读条、中断、机器人心甲、排除 `LifeReasonMidRunWait`；`AssignCurrencyDrops` 单次整除；`HandleLootPinata` 跨阶段不重发；`EvaluateRewardTier` 全边界矩阵；契约核验 `Dungeon.AssignCurrencyDrops`、`AIActor.HandleLootPinata`、`PlayerController.ResurrectFromBossKill` | 3 路并发：`[Lifecycle+BossRevival]` / `[DifficultyRewards+经济]` / `[单测]` |
| **M5：精英敌人（疾行/坚韧）与 `0x8B` 同步** | 依赖 **M3 + M4**；落地主机每房 0–1 精英抽取、互斥黑化、疾行/坚韧修饰与 `0x8B` 状态同步+客机头顶标识 | `src/EtgMultiplayerDifficultyElite.cs`<br>`tests/DifficultyEliteTests.cs`<br>`tests/test_plan_2367_elite.ps1` | `src/EtgMultiplayerEnemyStatus.cs`<br>`src/EtgMultiplayerJammed.cs`<br>`src/EtgMultiplayerProtocol.cs`<br>`src/EtgMultiplayerMod.cs` | 抽取权重与每房上限；与黑化互斥及后天转黑撤销；`0x8B` 扩展包迟到/重连基线/回收测试；`check_harmony_contracts.ps1` 零未解析 | 3 路并发：`[Elite策略]` / `[0x8B协议+表现]` / `[单测]` |
| **M6a：Boss 公共框架、1–3 层全量 Boss 与 `#2173` 挑战直选** | 依赖 **M5**；落地 10 层场地白名单、静态注册表、`AttackCooldown` 安全钩子、1–3 层 9 场全量 Boss 与大厅挑战完整直选/扣费回滚/零重复计次 | `src/EtgMultiplayerDifficultyBoss.cs`<br>`src/EtgMultiplayerDifficultyBossF1To3.cs`<br>`src/EtgMultiplayerDifficultyModes.cs`<br>`tests/DifficultyBossF1To3Tests.cs`<br>`tests/DifficultyModesTests.cs`<br>`tests/test_plan_2367_boss_f1_f3.ps1`<br>`tests/test_plan_2367_modes.ps1` | `src/EtgMultiplayerBossAssembly.cs`<br>`src/EtgMultiplayerBossSilentIntro.cs`<br>`src/EtgMultiplayerFoyerLobby.cs`<br>`src/EtgMultiplayerNpcModeServices.cs`<br>`src/EtgMultiplayerChallengeRooms.cs`<br>`src/EtgMultiplayerChallengeRoomTransport.cs`<br>`src/EtgMultiplayerHostContinuation.cs`<br>`src/EtgMultiplayerRecoveryState.cs`<br>`src/EtgMultiplayerMod.cs` | 1–3 层 9 场 Boss 绑定与 `safeMin`；挑战资格/计价/Rush 互斥/失败回滚/冷续零重复计次；契约核验 `UpdateCooldowns`、`EndSequence`、`ChallengeManager/<Start>c__Iterator0.MoveNext`、`MidGameSaveData.InitializePlayerData`、`TakeConsumable.OnEnter`、`SetExoticPlayerFlag.OnEnter` | 4 路并发：`[Boss框架+1-3层]` / `[挑战直选+扣费回滚]` / `[Boss单测]` / `[Modes单测]`，`Mod.cs` 串行收口 |
| **M6b：4–6 层全量 Boss 逐个强化** | 依赖 **M6a**（可与 **M6c** 并行）；落地四杀柱、大祭司、墙王、高阶/高级枪龙、巫妖 Ⅰ/Ⅱ/Ⅲ | `src/EtgMultiplayerDifficultyBossF4To6.cs`<br>`tests/DifficultyBossF4To6Tests.cs`<br>`tests/test_plan_2367_boss_f4_f6.ps1` | `src/EtgMultiplayerDifficultyBoss.cs`（仅追加 1 行注册挂载） | 四杀柱 `BossStatuesController` 识别、墙王前半程与 `1.40` 上限、双龙金化退役、巫妖三体跨房换体与零增奖、枪手过去整支排除；`check_harmony_contracts.ps1` 零未解析 | 2 路并发：`[4-6层Boss实现]` / `[4-6层单测]`（与 **M6c** 跨票并发，零写冲突） |
| **M6c：隐藏层与遭遇全量 Boss 逐个强化** | 依赖 **M6a**（可与 **M6b** 并行）；落地 Blobulord、Old King、鼠王 P1/P2（P3 拳赛硬豁免）、Door Lord、R&G 直升机 | `src/EtgMultiplayerDifficultyBossSecret.cs`<br>`tests/DifficultyBossSecretTests.cs`<br>`tests/test_plan_2367_boss_secret.ps1` | `src/EtgMultiplayerDifficultyBoss.cs`（仅追加 1 行注册挂载） | 6 主体 GUID 正例与错层、`CATHEDRALGEON`、Past Agunim/Cannon、Glitch 双魔眼、Rat Punch-Out P3 拒绝例；鼠 P1/P2 共键与零基础币；`check_harmony_contracts.ps1` 零未解析 | 2 路并发：`[隐藏层Boss实现]` / `[隐藏层单测]`（与 **M6b** 跨票并发，零写冲突） |
| **M7：HUD 徽标、结算 `0x54` 与全量回归收口** | 依赖 **M6a + M6b + M6c**；落地局内 HUD 档位人数徽标、结算页 `0x54` 与原生死亡页展示、全量离线测试与版本契约收口 | `tests/DifficultySettlementTests.cs`<br>`tests/test_plan_2367_settlement.ps1` | `src/EtgMultiplayerHud.cs`<br>`src/EtgMultiplayerScoreboard.cs`<br>`src/EtgMultiplayerTeamSettlement.cs`<br>`src/EtgMultiplayerDeathSummary.cs`<br>`tests/test_scoreboard_wire_alloc.ps1` | `0x54` 冻结快照编解码、新局重置、中英文双语布局；全量 `build_and_run.ps1 -BuildOnly` + `check_harmony_contracts.ps1` + 所有 `test_plan_2367_*.ps1` 绿灯（实机验证单列登记） | 3 路并发：`[HUD徽标]` / `[Scoreboard+Settlement]` / `[回归套件]` |

---

## 7. 关联 Gitea 实施 Issues

本蓝图已拆分为 9 张可独立推进的里程碑实施票（均关联 `refs #2367` 与 `#2173`），按 `M1 → M2 → M3 / M4 → M5 → M6a → M6b / M6c → M7` 顺序推进，全部 17 场正式 Boss 战与大厅挑战模式直选均已纳入当前完整施工计划：

- **M1**：[#2379](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2379) `[大厅难度·M1] 规则数据结构、主菜单地牢规则 UI、Steam 列表展示与协议升级（C403）`
- **M2**：[#2380](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2380) `[大厅难度·M2] 开局锁定、每层人数同步（0x0B）、HCP 19/20 续局与返回组队修改`（依赖 `#2379`）
- **M3**：[#2381](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2381) `[大厅难度·M3] 人数动态平衡、小怪移速攻频与零诅咒副作用黑化机制`（依赖 `#2380`，可与 `#2382` 并行）
- **M4**：[#2382](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2382) `[大厅难度·M4] 分档救援读条、Boss 战后复活、整层弹壳与霸权币奖励资格`（依赖 `#2380`，可与 `#2381` 并行）
- **M5**：[#2383](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2383) `[大厅难度·M5] 精英敌人首版（疾行/坚韧）主机判定与 0x8B 状态同步表现`（依赖 `#2381`、`#2382`）
- **M6a**：[#2384](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2384) `[大厅难度·M6a] 逐个强化 Boss 公共框架、1–3 层全量 Boss 与 #2173 大厅挑战模式完整直选`（依赖 `#2383`）
- **M6b**：[#2390](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2390) `[大厅难度·M6b] 4–6 层全量 Boss 逐个强化（四杀柱、大祭司、墙王、双枪龙、巫妖三阶段）`（依赖 `#2384`，可与 `#2391` 并行）
- **M6c**：[#2391](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2391) `[大厅难度·M6c] 隐藏层与随机遭遇全量 Boss 逐个强化（史莱姆领主、老王、鼠王双阶段、门领主、R&G直升机）`（依赖 `#2384`，可与 `#2390` 并行）
- **M7**：[#2385](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2385) `[大厅难度·M7] 局内 HUD 徽标、结算页 0x54 展示与全量离线回归收口`（依赖 `#2384`、`#2390`、`#2391`）

---

## 8. 后续修订：地狱全 Boss 强制黑化、全队共享钥匙池与 Boss 战个人空响限次（方案 B，Compat 405）

兼容目标：`CompatibilityRevision 404 → 405`，`PluginVersion = 0.405.0`。与前文冲突时，以本节为准。

### 8.1 地狱：全部正式 Boss 强制黑化

- §5.2 所称的「17 场正式 Boss 战」全部纳入，不再只强黑 Gatling Gull。按注册表匹配主体及换体（23 个非空 GUID，另有四杀柱专用入口），不按场次数截断。主机仅在命中难度强黑规则时越过 `PreventBlackPhantom`，不改原字段。取消旧表的地狱未黑化生命补偿；黑化后保留人数倍率，不叠加未黑化生命或招式提速。
- 沿用 §5.2 的场地与模式限制：教程、过去/决斗、末日场景（`END_TIMES`）、漏洞层及双魔眼房、两种 Boss Rush、鼠王 P3 拳赛均不强黑。副 Boss、同伴、镜像/移位分身和蛇身拾取体不算正式主体。涡轮或持续挑战停用难度强黑，不影响原生黑化。

### 8.2 方案 B：全队共享普通钥匙

| 项目 | 规则 |
|---|---|
| 开局与拾取 | 所有难度（含自定义）全队开局共 1 把普通钥匙。清房掉落保留 100%，同一把只入池一次；换层不补发。 |
| 商店 | 库存和弹壳各自独立，各买各的，买到的普通钥匙归全队。仅普通商店的普通钥匙按下表加价，固定覆盖价、非弹壳交易及偷窃除外。 |
| 首层下水道双锁 | 主动开锁时先用池中钥匙。仅当没有待结算的扣钥匙操作、全队无可拾取或买得起的普通钥匙且无人持有无限钥匙，才豁免剩余缺口，每局一次，不向池中发钥匙。 |
| 特殊钥匙 | 鼠钥、牢钥不入池，按原规则使用。骷髅钥匙只让持有人开锁免扣，队友照常扣池。 |

**商店倍率（首层 / 后续）**：按本层冻结人数计。仅城堡首层算首层，下水道算后续。自定义按收益档取 `B`（普通 1.00、困难 1.10、地狱 1.20）。倍率先取两位小数，再乘原生修正价，结果就近取整，恰好半数取偶。

| 冻结人数 | 普通 | 困难 | 地狱 | 自定义 |
|---|---|---|---|---|
| 2 人 | 1.00 / 1.00 | 1.00 / 1.00 | 1.00 / 1.00 | 1.00 / 1.00 |
| 3 人 | 1.00 / 1.20 | 1.00 / 1.32 | 1.00 / 1.44 | 1.00 / (1.20 × B) |
| 4 人 | 1.33 / 1.60 | 1.47 / 1.76 | 1.60 / 1.92 | (4 × B ÷ 3) / (1.60 × B) |

### 8.3 方案 B 简化版：每场 Boss 战个人空响额度

| 场景（按本层冻结人数） | 2 人 | 3 人 | 4 人 |
|---|---|---|---|
| 困难、地狱预设的正式 Boss 战 | 每人 2 次 | 每人 1 次 | 每人 1 次 |
| 普通、自定义或非 Boss 战 | 不限 | 不限 | 不限 |

- 仅限本人所在的正式 Boss 战，单人不限。双子、四杀柱、双龙换体、巫妖三阶段、鼠王 P1/P2 各自按一场计算，换体不重置额度。
- **0 RTT**：本地即时判定，不等主机往返。手动空响和长老空响共用个人额度，成功使用才记 1 次。被动触发、非 Boss 战和地面空响复制完全豁免，既不限用也不扣额度。
