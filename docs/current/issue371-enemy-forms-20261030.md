# #371 通用形态状态通道：实现与双端取证（2026-10-30）

本记录覆盖本轮实现与取证。**不关闭 #371**：11 个 GUID 里 0xD4 通路成立（主机发 16 条、客机 16 条收到并应用、
0 未知、0 非法），但逐 GUID 的「状态序列与时间差」只有 7 个 GUID 拿到客户端窗口读数，其余 4 个未观测；
CoalGuy 的形态材质与 Chicken/Snake 的变形结果也没有形态控制器。按票面「一项完成勾一项」，本轮**不勾任何子票**。

## 基线与范围

- 基线 `f3632847e9dfa3dad62db51947ca1c92cb57fc4a`（#370 合并后），分支 `feat/371-enemy-forms`。
- 候选工作区 `etgm-370`；暂存树 `7f5023aaf132a5a3445bddcfe0eedf23deecbd91`，
  暂存 patch `ab2baf78eac4dc8da5b9b8d751741f8b6c2485c1d372741d4ac66f9d55f7987a`。
- DLL 内容哈希不可复现（见 #370 记录），候选身份绑源码树与暂存 patch。
- 协议 147，新增 `0xD4`。

## 为什么不是「再发一遍 clip」

根动画器已经由 `0x10` 按 clip 索引镜像（`ApplyEnemyBodyFrame`），形态切换的动画名会自己跟着走。
`0xD4` 补的是**状态值本身**：同一 clip 下 Small/Medium 与 Large 的可见差别（影子、goop 半径、材质、
碰撞盒）在 clip 上读不出来。票面的统一方案就是「原生控制器状态值 + 数据表适配器」，本实现照此落地。

## 实现

- `0xD4`（State/UnreliableNoDelay）：8 B 头 + 8 B 记录，单包 ≤144 条。
  记录：`id u16 | adapter u8 | state u8 | flags u8 | seq u8 | 保留 u16`。
- **六个适配器**，编号即契约：`bloodbulon`(Small/Medium/Large)、`tbulon`(Normal/Transforming/Enraged)、
  `shelleton`(Normal/SkullRegeneration)、`gripmaster`(NotEnemy/Enemy)、`transform`(None/InTrans/
  Transformed/OutTrans，Miner 与 Met 共用)、`keybullet`(Idle/Fleeing/WaitingToDisappear/Disappearing)。
- `TransformBehavior` 与 `KeybulletFleeBehavior` 是**行为**不是组件，挂在 `behaviorSpeculator` 的四个列表里。
  第一版按 `GetComponent` 找，永远找不到；已改为扫 `Override/Target/Movement/Attack/Other` 列表。
- 主机 0.1 s 采样，**状态/标志真正变化才发**，每实体一个 1..255 的 seq（0 非法）。
- 客机只贴「隐藏 / 无碰撞」这两个原生动画事件本身会造成的结果（`AIActor.IsGone`、
  `specRigidbody.CollideWithOthers`），**不写控制器私有状态**：这些控制器的进入/退出都是私有协程，
  反射硬写 `m_state` 只会造出「状态对、动画和碰撞都没跟」的残影。其余表现由 0x10 的 clip 与 0xD2 的子动画器各自负责。
- 未知 adapter / 越界 state / 未知标志位一律忽略并计数，绝不猜一种形态来贴。

## 离线

`-BuildOnly` exit 0；`0xD4` 契约 84 项；`0xD3` 回归 75 项；`0xD2` 回归 95 项；
探针 CompileOnly 137 源、errors 0、warnings 154。

## 实机（两轮，同一名单 11 GUID）

| 轮次 | 结果 |
|---|---|
| `native-371a` | 主机 0xD4 已在发（`ROSTER-FORM sent` 逐条递增到 16）；但客机当时没有自己的计数出口，只能证明「发了」。整窗 90,801,317 B 已回收。 |
| `native-371b` | 客机加读出行后：**`FORM-CLIENT recv=16 applied=16 unknown=0 invalid=0`**；11/11 生成，7 被杀、4 由夹具清场。 |

逐 GUID 窗口（主机 `ROSTER-KILL` 时标为界，客机计数差集）：

| 子票 | GUID | 主机发 | 客机收到/应用 | 窗口内观测 |
|---|---|---|---|---|
| #123 Miner | `3cadf10c…` | 0 | 5 / 5 | 5 |
| #142 Bloodbulon | `062b9b64…` | 5 | 1 / 1 | 1 |
| #145/#146 T-Bulon | `ccf6d241…` | 6 | 2 / 2 | 2 |
| #165 GripMaster | `22fc2c2c…` | 8 | 1 / 1 | 1 |
| #185 Shelleton | `21dd14e5…` | 9 | 1 / 1 | 1 |
| #191 Met | `9b4fb8a2…` | 10 | — | **0（未观测）** |
| #197 CoalGuy | `9d50684c…` | 10 | 4 / 4 | 4 |
| #202 Chance 子弹 | `a446c626…` | 14 | 2 / 2 | 2 |
| #202 钥匙子弹 | `699cd242…` | 16 | — | **0（未观测）** |
| #213 Chicken | `76bc4353…` | 16 | — | **0（未观测）** |
| #213 Snake | `1386da0f…` | 16 | — | **0（未观测）** |

「主机发」是该 GUID 窗口结束时的累计值，不是本 GUID 的增量：采样按 0.1 s 全量扫描，
同一帧内多个实体合成一包，所以累计值不能当作单个 GUID 的发送量读。

## 未覆盖 / 不勾的理由

- **#191 Met、#202 钥匙子弹、#213 Chicken、#213 Snake** 在客户端窗口里没有读数（客机计数器在那几段没有变化，
  即那几段里没有新形态被应用）。这不是通过，也不是失败，是未观测。
- **#197 CoalGuy** 的「形态材质」在原生里是 `CoalGuyController.FlameOn` 的材质/伤害修正，
  控制器的 `m_state` 之外没有可读的形态字段；本通道对它的记录只是「这一具现在有没有形态控制器」，
  不构成材质判据。该子票**不勾**。
- **#213 Chicken/Snake** 的「变形结果」是两个独立 prefab（`76bc4353`/`1386da0f`），它们的 prefab 上没有形态控制器，
  变形由生成路径而不是控制器完成；本通道对它们没有可比的状态值。**不勾**。
- 票面逐项判据要求「状态序列与时间差」。本轮只证明「状态值发出、到达、被应用，无未知/非法」，
  没有逐项比对每个子票要求的具体状态序列与帧差，因此**11 张子票一张也不勾**。
- 客机不跑原生形态机（见上面的边界），所以「客机进入脱落/再生阶段」这类要求本通道不声称满足。

## 本轮清理

- `native-371a` 90,801,317 B → 0（只留最小行 `native-371a-evidence.json`）。
- `native-371b` 101,150,815 B → 0；保留 `native-371b-evidence.json`（10,897 B）与
  `native-371b-form-pairs.json`（逐 GUID 窗口）。
- 被取代的探针与契约输出（`probe371a`、`probe371f`、`fw-371f`/`dw-371f`/`cw-371f`）已回收。
- `local/` 未直接删除；正式插件、游戏资源、存档、配置与 `.codegraph` 不在清理范围。

## 2026-10-30 续：逐记录 trace 与 partial 结果（native-371c）

为 #371 的「逐项判据：状态序列与时间差」补上逐记录只读出口，并跑了一轮实机窗。**结论是 partial（5/11），不是通过。**

### 新增（只读，不改发送/接收行为）

- `src/EtgMultiplayerEnemyForm.cs`：`ETGM_ENEMY_FORM_TRACE=1` 时按记录打一行 `[enemy-form] tx|rx`，
  含 id / guid / adapter / state / flags / seq / 同机毫秒（与 `EnemyVfxClock` 同一把尺子）。
  主机行是「提交给编码器的采样事实」，客机行是「这一条真正被应用之后」的 `gone`/`collides`。
  默认关闭；未设变量时行为与之前完全一致。契约测试 84 项仍通过。
- `tests/analyze_enemy_form_trace.py`：按 guid+adapter 配对两条日志，输出逐 GUID 状态序列、
  配对时差分位数、以及**名单里没有任何形态记录的 GUID**。自检 8 项全过，含两条负控：
  apply 后 `gone`/`collides` 与 flags 不符必须 failed；名单有未观测项必须 partial，不得 passed。

### 实机（native-371c，唯一窗，11 GUID 名单）

`test_floor_progression_native.ps1 -Floors 1 -Seconds 300`，exit 0，EtG 进程收束干净。
产品自己的两条日志：主机 18 条 tx / 客机 18 条 rx。

| 判据 | 实际 |
|---|---|
| 配对 | 18/18，未配对 0 |
| 状态/标志一致 | 18/18 一致，0 不符 |
| 配对时差（同机毫秒） | min 0 / p50 0 / p90 15 / max 16 |

逐 GUID：

| GUID | 适配器 | 主机序列 | 客机序列 | 配对 |
|---|---|---|---|---|
| `062b9b64…` Bloodbulon | bloodbulon | 0→1→2 | 0→1→2 | 5 |
| `ccf6d241…` T-Bulon | tbulon | 0→1→2 | 0→1→2 | 3 |
| `21dd14e5…` Shelleton | shelleton | 0→1 | 0→1 | 2 |
| `a446c626…` Chance 子弹 | keybullet | 0→1→2→3 | 0→1→2→3 | 4 |
| `699cd242…` Keybullet | keybullet | 0→1→2→3 | 0→1→2→3 | 4 |

**未观测 6 项（显式列出，不计通过）**：Miner `3cadf10c…`、GripMaster `22fc2c2c…`、Met `9b4fb8a2…`、
CoalGuy `9d50684c…`、Chicken `76bc4353…`、Snake `1386da0f…`。

初步定位（只报本窗事实，不归因）：

- Met 与 CoalGuy 在主机会话里被产品显式丢弃：`enemy target dropped: … no candidate room=Gungeon Entrance`，
  因此从未进入 `enemyStates`，0xD4 自然没有记录。
- Miner 与 Met 都被主机登记并发出过 `[enemy-vfx] tx`（Miner 4 条、Met 9 条），但 0 条形态记录；
  两者都是 `TransformBehavior` 适配器，说明该适配器在这两具 prefab 上没读到状态。
- GripMaster / Chicken / Snake 本窗没有任何产品记录。

按票面「一项完成勾一项」：本轮只有 5 项拿到状态序列与时差，**不勾任何子票**，整票仍 open。

### 候选身份

- HEAD `dc6f551c7b3169efb824c67e312f900e459abe4d`
- 产品 DLL `008327934d4810a5607af983545f85ab2b7e5d2d3c2d2254280f7a64eba6b29f`
- `src/EtgMultiplayerEnemyForm.cs` `551d05256b6f1874cb22f2e9b24a46ce1f51eb98a4a65f2b13f37c168b145e73`
- 名单 `f1e565cf00ae82f1a42fe3e744aabf5ab5c2b9301e0846da9f3a7d3c5a1fd31c`

### 边界

逐记录 trace 只证明「状态值与其标志按序到达并被应用」，**不**证明客机跑了原生形态机
（本通道本来就不声称），也不判像素、goop 半径、材质或 CoalGuy 的 `FlameOn`。
