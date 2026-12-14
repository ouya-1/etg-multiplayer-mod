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
| **逐个强化 Boss 首版名单与强黑名单** | 首版仅试点 **Gatling Gull（海鸥）** 与 **Bullet King（子弹王）**；**招式强化开关与地狱强制黑化白名单分离审批**，未审计 Boss 保持原招式、不强制黑化 | `decompiled/GatlingGullFanSpray.cs:63-67`、`decompiled/BulletKingHomingRing1.cs:33-46`、`src/EtgMultiplayerBossAssembly.cs:158-171`；原生多体/多阶段/特殊场地见第 5.2 节 |
| **大厅挑战模式（`#2173` 边界）** | **首期大厅仅展示房主当前挑战状态，禁用绕过大助解锁/付费的免费直选**；待解锁与付费复验链路接通后再启用直选（仅映射 `None / ChallengeMode / ChallengeMegaMode`） | `decompiled/ChallengeModeType.cs:1-7`、`decompiled/ChallengeManager.cs:47-97`、`src/EtgMultiplayerNpcModeServices.cs:16-29`、`docs/current/special-modes-redteam-20261205.md:118-130,166-186` |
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
  - **自定义弹窗**：居中 `960×540` `dfPanel`，经 `dfGUIManager.PushModal / PopModal`（`decompiled/dfGUIManager.cs:766-797`）管理焦点，Esc 优先关窗并归还焦点（`src/EtgMultiplayerLobbyNavigation.cs:17-61`）。顶部 4 页签（人数与生命 / 移动与攻击 / 黑化与精英 / 倒地与救援），每页最多 6 行步进器；底部固定当前人数倍率预览、`载入预设`、`恢复预设`、`取消`、`应用`（客机只读可见、禁用修改）。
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
- **入口单次校验**：UI 步进器到端点即停；网络包在解码入口校验 `schema`、`length`、枚举、reserved bits、范围及步长，非法包直接整包拒绝不静默修复；本地配置损坏整组回退普通档。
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

## 5. 逐个强化 Boss 架构与 `#2173` 特殊模式边界

### 5.1 逐个强化 Boss 注册表与生命周期

严格遵守 `AGENTS.md` 不过度抽象原则：使用 C# 5 静态 `Dictionary<string, BossEnhancementEntry>`，键为 `AIActor.EnemyGuid`（`decompiled/AIActor.cs:78`），值仅含 3 项：`AllowPatternEnhancement`、`AllowForceJam`、`Action<AIActor, RunDifficultyRules> BindEntity`。

1. **出生分流（不等 Intro）**：在 `AIActor.Start` / `CheckForBlackPhantomness` 阶段按白名单决定是否加黑/强黑，按最终 `IsBlackPhantom` 分流（黑化不叠未黑化生命与普通招式强化）。
2. **统一绑定入口**：将 `GenericIntroDoer.EndSequence`、静默 Intro `OnIntroFinished` 与海鸥独立 `GatlingGullIntroDoer.EndSequence` 汇入同一绑定入口（`src/EtgMultiplayerBossAssembly.cs:158-171,328-347`、`src/EtgMultiplayerBossSilentIntro.cs:261-263`、`decompiled/GenericIntroDoer.cs:784-796`、`decompiled/GatlingGullIntroDoer.cs:267-307`），在首次允许 `BehaviorSpeculator.Update` 前按实例一次性生效（绝不改 Prefab）；`OnPreDeath` 停改、`OnDeath`/卸层释放。
3. **安全缩冷却**：仅在已绑定叶子 `BasicAttackBehavior.UpdateCooldowns` 写入正 `AttackCooldown` 后，置为 `Mathf.Max(safeMinCooldown, orig * BossIntervalBps / 10000f)`；保留预警时间、弹速、翻滚落脚时间与连续/并行组合原节拍。

### 5.2 首版适配名单、暂缓名单与场地硬豁免

- **首版试点（仅此 2 个，招式与强黑分别审批）**：
  1. **Gatling Gull（加特林海鸥）**：仅微调扇扫（`decompiled/GatlingGullFanSpray.cs:63-67`）收招节奏并保留预警与收招空档；
  2. **Bullet King（子弹王）**：仅微调环形弹幕（`decompiled/BulletKingHomingRing1.cs:33-46`）波次后休息间隔并保留翻滚落脚窗口。
- **明确暂缓 / 原样保留（不强黑、不套通用强化）**：
  - 原生多体与特殊场地：Trigger Twins、Kill Pillars、Glitch Beholster、Wallmonger（挤压场地豁免，`src/EtgMultiplayerSpecialBosses.cs:273-333`）；
  - 特殊行为需逐个单独 PR 评估：Beholster（黑化改连发）、Gorgun（潜水）、Ammoconda（分段）、Treadnaught（炮塔）、Cannonbalrog（暗室）、Mine Flayer（藏钟）；
  - 多阶段/换体/特殊死亡链：High Priest、Dragun / Advanced Dragun、Lich、Resourceful Rat（含机甲与拳赛）、Old King、Agunim（`decompiled/DraGunController.cs:506`、`decompiled/LichDeathController.cs:181-236`、`decompiled/ResourcefulRatDeathController.cs:19-65`、`decompiled/MetalGearRatDeathController.cs:60-114`）。
- **场地与模式硬豁免白名单**：
  - 仅在普通主线 5 层启用逐 Boss 强化与霸权币增奖：`Dungeon.tileIndices.tilesetId` 属于 `CASTLEGEON / GUNGEON / MINEGEON / CATACOMBGEON / FORGEGEON`（`decompiled/GlobalDungeonData.cs:7-24`）。
  - 显式排除：`IsGlitchDungeon`、`IsEndTimes`、`InTutorial`、`CHARACTER_PAST`、`TUTORIAL`、`END_TIMES`、`IsGunslingerPast`、`IsCoopPast / CoopPastDuelActive`（`src/EtgMultiplayerCoopPastDuel.cs:206-219`）以及 `CurrentGameMode == BOSSRUSH / SUPERBOSSRUSH`（`decompiled/GameManager.cs:22-45,503-523`）。严禁用 `overrideTileset != NONE` 粗判 Past（会误伤鼠层，见 `docs/current/special-modes-redteam-20261205.md:176-180`）。

### 5.3 `#2173` 特殊模式交互边界与防雷清单

对照 `docs/current/special-modes-redteam-20261205.md`（R）与证据文档（E）：

1. **原版挑战模式（Challenge Mode）**：仅映射 `ChallengeModeType` 前三项（`None / ChallengeMode / ChallengeMegaMode`），不暴露 `GunslingKingTemporary`（`decompiled/ChallengeModeType.cs:1-7`）。首期大厅只读展示房主当前挑战状态；后续开放直选时必须在最终 `CanCommit` 后、`StartSession` 前单次复验房主原生解锁、霸权币付费与 Boss Rush 互斥（客机不付、失败直接取消、已付不重扣，严禁两跳 BFS 或假 Finish 取消，R:A8,A13-16）。
2. **彩虹 / 涡轮 / 祝福独立**：选困难/地狱**绝不**自动开启彩虹、涡轮或祝福；彩虹下保持关闭复活箱（R:A9）；祝福保持个人保存不重删枪（R:A12）；涡轮在客机仅运行期镜像、**不覆写客机本地设置**（修复 `src/EtgMultiplayerHostContinuation.cs:485-486` 的无条件覆写隐患）。
3. **高危叠加自动保护**：当本局同时开启 **Turbo（涡轮）** 或 **持续 Challenge Mode** 时，自动停用本方案新增的 Boss 强制黑化、逐 Boss 招式提速与精英生成（保留原版模式效果与人数血量平衡），避免多重加速导致普通翻滚无解。
4. **旧红队禁踩坑**：严禁复刻旧稿的 `y=536` 坐标、`0x0B[25]` 借位、`0xA6[146]` 借位、Vitals Meter 借位或旧 `C391` 版本号（R:A1-3,§4.5）。

---

## 6. 测试夹具、Harmony 契约与渐进式里程碑拆分

### 6.1 统一编译、单测与 Harmony 契约门禁

- **编译门禁**：`pwsh -NoProfile -File build_and_run.ps1 -BuildOnly`（`-nostdlib+ -langversion:5`，仅编译 `src/` 顶层 `*.cs`，`build_and_run.ps1:96-117,133-140`）。
- **Harmony 契约门禁**：`pwsh -NoProfile -File tools/check_harmony_contracts.ps1`（临时编译 `tools/HarmonyContractChecker.cs` 经 Mono.Cecil 核验显式 `Harmony.Patch` 注册的目标方法、重载 `Type[]`、static 补丁、`__instance`/`__result`/`___字段` 与参数名匹配；**不扫描 `[HarmonyPatch]` 特性**，新补丁必须走 `EtgMultiplayerMod.cs` 显式安装器，且需核查未解析计数为 0，不能只看 exit 0）。
- **离线单测规范**：新建 `tests/Difficulty<X>Tests.cs` + `tests/test_plan_2367_<x>.ps1`，在独立 `build/` 子目录用 `csc /langversion:5` 直接同编无 Unity 依赖的真实产品策略/编解码文件（参照 `tests/BirthGroupPolicyTests.cs`）；既有回归入口保留 `tests/test_foyer_lobby.ps1`、`tests/test_protocol_revision_sync.ps1`、`tests/test_version_badge.ps1`（勿使用已退役的 `tools/run_contract_tests.ps1`）。

### 6.2 渐进式 7 里程碑拆分（DAG：`M1 → M2 → M3 / M4 → M5 → M6 → M7`）

每个里程碑均具备独立文件边界、可独立编测合入，并支持后续用 Magpie Dot 按无写冲突分组并发施工（公共注册与版本变更由主协调者串行收口）：

| 里程碑 | 建议范围与依赖 | 新增文件（`src/` 顶层与 `tests/`） | 修改现有文件 | 离线单测与 Harmony 契约验收 | Magpie Dot 并发派工建议 |
|---|---|---|---|---|---|
| **M1：规则结构、大厅 UI 与协议升级** | 无前置；落地 16 项规则、`RunDifficultyRules` 32B、`C403/0.403.0`、`0xA6(184B)/0xA5(24B)`、主菜单规则卡+自定义弹窗、Steam `etgm_diff` 与本地偏好 | `src/EtgMultiplayerDifficultyRules.cs`<br>`src/EtgMultiplayerDifficultyWire.cs`<br>`tests/DifficultyLobbyTests.cs`<br>`tests/test_plan_2367_lobby.ps1` | `src/EtgMultiplayerProtocol.cs`<br>`src/EtgMultiplayerMod.cs`<br>`src/EtgMultiplayerLobbyRules.cs`<br>`src/EtgMultiplayerFoyerLobby.cs`<br>`src/EtgMultiplayerLobbyPanel.cs`<br>`src/EtgMultiplayerLobbyPresentation.cs`<br>`src/EtgMultiplayerSteamDirectory.cs`<br>`src/EtgMultiplayerBrowserUi.cs`<br>`src/SteamRoomListing.cs`<br>`tests/FoyerLobbyRulesTests.cs`<br>`tests/test_foyer_lobby.ps1` | 16 项预设全等/越界拒收/步长对齐黄金向量；`ConfigRevision` 防旧准备竞态；`test_protocol_revision_sync.ps1` & `test_version_badge.ps1` 通过；无新增 Harmony 钩 | 4 路并发：`[规则+编码]` / `[大厅UI+弹窗]` / `[Steam列表+UI]` / `[单测夹具]`，协议常量与 `Mod.cs` 串行收口 |
| **M2：开局锁定、换层同步与 HCP 19/20 续局** | 依赖 **M1**；落地每层参战人数锁定、`0x0B` 60B 头扩容、热加入/重连不重算、`HCP 19/20` `DIF1` 块与旧档迁移提示、返回组队修改 | `src/EtgMultiplayerDifficultyRun.cs`<br>`tests/DifficultyRunTests.cs`<br>`tests/test_plan_2367_run.ps1` | `src/EtgMultiplayerFoyerLobby.cs`<br>`src/EtgMultiplayerFloors.cs`<br>`src/EtgMultiplayerBossRushFloors.cs`<br>`src/EtgMultiplayerCompatCustomFloor.cs`<br>`src/EtgMultiplayerHostCheckpointState.cs`<br>`src/EtgMultiplayerHostContinuation.cs`<br>`src/EtgMultiplayerRecoveryState.cs`<br>`src/EtgMultiplayerSession.cs`<br>`tests/FloorRuntimeTests.cs`<br>`tests/HostCheckpointRuntimeTests.cs` | `0x0B` 普通/鼠关/自定义键编解码；早发与正式广播一致；热加入/短断/倒地人数不变；HCP 16–18 显式迁移普通与 19/20 缺损拒绝；无新增 Harmony 钩 | 3 路并发：`[DifficultyRun+Floors]` / `[HCP19/20+Continuation]` / `[离线单测]` |
| **M3：人数平衡、攻速与独立黑化概率** | 依赖 **M2**；替换现行四人特例、落地 1–4 人生命与 Boss DPS 上限、小怪移速/攻频、无诅咒副作用黑化与黑化不叠乘 | `src/EtgMultiplayerDifficultyScaling.cs`<br>`tests/DifficultyScalingTests.cs`<br>`tests/test_plan_2367_scaling.ps1` | `src/EtgMultiplayerEnemyStatus.cs`<br>`src/EtgMultiplayerJammed.cs`<br>`src/EtgMultiplayerMod.cs`（补丁注册）<br>`tests/FourPlayerJammedScenario.cs` | 1–4 人与关闭开关算例（四人困难 `1.725 / 1.80`）；无 DPS 上限 Boss 不增上限；后天转黑撤销与解除恢复；`check_harmony_contracts.ps1` 核验 `AIActor.Awake/Start`、`HealthHaver.Start`、`BecomeBlackPhantom` | 3 路并发：`[DifficultyScaling纯算法]` / `[EnemyStatus+Jammed接线]` / `[单测]`（可与 **M4** 跨票并发） |
| **M4：分档救援、战后复活、弹壳与霸权币奖励** | 依赖 **M2**（可与 **M3** 并行）；落地 2人/3–4人读条、拉起与战后心甲（排除热加入复活）、整层弹壳一次缩放、Boss 霸权币 `+1 / ×2` 与自定义奖励资格 | `src/EtgMultiplayerDifficultyRewards.cs`<br>`tests/DifficultyRescueRewardsTests.cs`<br>`tests/test_plan_2367_rescue_rewards.ps1` | `src/EtgMultiplayerLifecycle.cs`<br>`src/EtgMultiplayerBossRevival.cs`<br>`src/EtgMultiplayerMod.cs`（补丁注册）<br>`tests/test_plan_2311_w1_g4_dual_rescue.ps1` | 双人/多人读条、中断、机器人心甲、排除 `LifeReasonMidRunWait`；`AssignCurrencyDrops` 单次整除；`HandleLootPinata` 跨阶段不重发；`EvaluateRewardTier` 全边界矩阵；契约核验 `Dungeon.AssignCurrencyDrops`、`AIActor.HandleLootPinata`、`PlayerController.ResurrectFromBossKill` | 3 路并发：`[Lifecycle+BossRevival]` / `[DifficultyRewards+经济]` / `[单测]` |
| **M5：精英敌人（疾行/坚韧）与 `0x8B` 同步** | 依赖 **M3 + M4**；落地主机每房 0–1 精英抽取、互斥黑化、疾行/坚韧修饰与 `0x8B` 状态同步+客机头顶标识 | `src/EtgMultiplayerDifficultyElite.cs`<br>`tests/DifficultyEliteTests.cs`<br>`tests/test_plan_2367_elite.ps1` | `src/EtgMultiplayerEnemyStatus.cs`<br>`src/EtgMultiplayerJammed.cs`<br>`src/EtgMultiplayerProtocol.cs`<br>`src/EtgMultiplayerMod.cs` | 抽取权重与每房上限；与黑化互斥及后天转黑撤销；`0x8B` 扩展包迟到/重连基线/回收测试；`check_harmony_contracts.ps1` 零未解析 | 3 路并发：`[Elite策略]` / `[0x8B协议+表现]` / `[单测]` |
| **M6：逐个强化 Boss 框架、海鸥/子弹王试点与 `#2173` 特殊模式边界** | 依赖 **M5**；落地 `BossEnhancementEntry` 静态注册表、安全缩 `AttackCooldown`、海鸥与子弹王试点、主线 5 层场地白名单与 `#2173` 特殊模式护栏 | `src/EtgMultiplayerDifficultyBoss.cs`<br>`src/EtgMultiplayerDifficultyModes.cs`<br>`tests/DifficultyBossModesTests.cs`<br>`tests/test_plan_2367_boss_modes.ps1` | `src/EtgMultiplayerBossAssembly.cs`<br>`src/EtgMultiplayerBossSilentIntro.cs`<br>`src/EtgMultiplayerChallengeRooms.cs`<br>`src/EtgMultiplayerHostContinuation.cs`<br>`src/EtgMultiplayerMod.cs` | 未注册 Boss 自动回退；Past/Tutorial/CoopPastDuel/BossRush 硬豁免；Turbo/Challenge 叠加自动降级；涡轮不覆写客机本地设置；契约核验 `BasicAttackBehavior.UpdateCooldowns`、`GenericIntroDoer.EndSequence`、`GatlingGullIntroDoer.EndSequence` | 3 路并发：`[Boss框架+海鸥/子弹王]` / `[Modes边界+Turbo镜像]` / `[单测]` |
| **M7：HUD 徽标、结算 `0x54` 与全量回归收口** | 依赖 **M6**；落地局内 HUD 档位人数徽标、结算页 `0x54` 与原生死亡页展示、全量离线测试与版本契约收口 | `tests/DifficultySettlementTests.cs`<br>`tests/test_plan_2367_settlement.ps1` | `src/EtgMultiplayerHud.cs`<br>`src/EtgMultiplayerScoreboard.cs`<br>`src/EtgMultiplayerTeamSettlement.cs`<br>`src/EtgMultiplayerDeathSummary.cs`<br>`tests/test_scoreboard_wire_alloc.ps1` | `0x54` 冻结快照编解码、新局重置、中英文双语布局；全量 `build_and_run.ps1 -BuildOnly` + `check_harmony_contracts.ps1` + 所有 `test_plan_2367_*.ps1` 绿灯（实机验证单列登记） | 3 路并发：`[HUD徽标]` / `[Scoreboard+Settlement]` / `[回归套件]` |

---

## 7. 关联 Gitea 实施 Issues

本蓝图已拆分为 7 张可独立推进的里程碑实施票（均关联 `refs #2367` 与 `#2173`），按 `M1 → M2 → M3 / M4 → M5 → M6 → M7` 顺序推进；后续新增其他 Boss 强化时，按“每个 Boss 一张独立 PR/Issue”的方式挂载到 `EtgMultiplayerDifficultyBoss.cs` 静态注册表即可：

- **M1**：[#2379](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2379) `[大厅难度·M1] 规则数据结构、主菜单地牢规则 UI、Steam 列表展示与协议升级（C403）`
- **M2**：[#2380](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2380) `[大厅难度·M2] 开局锁定、每层人数同步（0x0B）、HCP 19/20 续局与返回组队修改`（依赖 `#2379`）
- **M3**：[#2381](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2381) `[大厅难度·M3] 人数动态平衡、小怪移速攻频与零诅咒副作用黑化机制`（依赖 `#2380`，可与 `#2382` 并行）
- **M4**：[#2382](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2382) `[大厅难度·M4] 分档救援读条、Boss 战后复活、整层弹壳与霸权币奖励资格`（依赖 `#2380`，可与 `#2381` 并行）
- **M5**：[#2383](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2383) `[大厅难度·M5] 精英敌人首版（疾行/坚韧）主机判定与 0x8B 状态同步表现`（依赖 `#2381`、`#2382`）
- **M6**：[#2384](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2384) `[大厅难度·M6] 逐个强化 Boss 框架、海鸥/子弹王试点与 #2173 特殊模式边界`（依赖 `#2383`）
- **M7**：[#2385](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2385) `[大厅难度·M7] 局内 HUD 徽标、结算页 0x54 展示与全量离线回归收口`（依赖 `#2384`）
