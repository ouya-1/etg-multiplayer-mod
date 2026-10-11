# NPC/LOG 目标专项审计（NPC-01..04、LOG1002-05..07）

日期：2026-10-06。范围：`multiplayer_mod/GOAL.md` 中 7 个目标 ID 对当前 source／tests／docs／native 证据。
方法：复现 `tests/test_npc_*.ps1`（PowerShell 7，`-NoProfile`），比对 GOAL 声明计数，grep 原生/产品源码，核读 `build/**/result.json`。
判定口径：**源码存在 + 离线测试计数相符 + 无实机 Unity/网络执行** 只能支持“已落产品前提／离线证据”，不能关闭目标本身。所有 7 个 ID 在 GOAL.md 中仍为开放 `[ ]`。

## 1. 结论表

| ID | GOAL 锚点 | 当前源码证据（file:line） | 测试证据（复现） | 状态 | 缺口 |
| --- | --- | --- | --- | --- | --- |
| LOG1002-05 | `GOAL.md:222` | 生成点钩子吞枪机 `NpcRewardOrigin.cs:63`；确切实例交枪 `NpcGunActions.cs:92-156`；女巫付款 `NpcGunPayment.cs:39-77`；收据 `NpcRewardReceipt.cs`；drop-escrow 风险 `src/EtgMultiplayerPickups.cs:342` | `test_npc_reward_origin`=46/6 ✓、`test_npc_gun_payment`=43/6 ✓、`test_npc_reward_delivery`=49/8 ✓、`test_npc_transactions` ledger-wire=348、native-boundary=114 | **已落前提，未闭环** | drop-escrow 分类、付款、唯一奖励交付未修复；GOAL:233 明文“未修复” |
| LOG1002-06 | `GOAL.md:238` | 首批=装备给物后置提交 `EtgMultiplayerNpcInteraction.cs:186-199`；对话入口 `EtgMultiplayerNpcTalkAdmission.cs`（`EtgMultiplayerNpcInteraction.cs:47` 安装）；选项 `NpcResponses.cs`；原生锁 `EtgMultiplayerNpcConversationLocks.cs:51-72,282-315` | `test_npc_talk_admission`=97/11 ✓、`test_npc_responses`=50/12 ✓、`test_npc_conversation_locks`=52/16 ✓ | **已落前提，未闭环** | GOAL:241 首批“56项/31项”**已过期**（现复现 `test_npc_interaction_batch`=81、`test_npc_interaction_native_il`=174）；裸镜头/Minimap/FOYER/旧 TalkDoer 锁未恢复 |
| NPC-01 | `GOAL.md:371` | 五类服务准入 + Crest 清理 `EtgMultiplayerNpcInteraction.cs:31-56`；Begin/End/TalkingPlayer 归属 `EtgMultiplayerNpcConversationLocks.cs:58-60,72,145,282` | 97/11、50/12、52/16 ✓（三组与 GOAL:377-379 相符） | **部分实现** | `:285` 注释：“Only owned keys are released”；原生 camera/minimap 无 ownership token；无 Unity/FSM 实机（`result.json` `nativeUnityExecution=false`） |
| NPC-02 | `GOAL.md:381` | 装备给物器 `EtgMultiplayerNpcInteraction.cs:93-209`（:112-113 仅 Gun/Passive/PlayerItem）；枪 Encounter 回调后重检 :146-155；确认后才写 flag :186-199；`NpcRewardIsInInventory` :211 | 134 收据、167 主机日志、50 领取、49 原件登记、74 调用方、115 复用（GOAL:387-392）✓ 对应 `test_npc_transactions` / `test_npc_reward_*` | **部分实现** | :184-185 未知原生异常仍隔离；无跨端/持久事务；非装备类型、具体 NPC 映射、实机未完成（GOAL:382/392） |
| NPC-03 | `GOAL.md:395` | **无产品实现**：`grep -rn -iE 'vampire\|patches\|mendy' src/` → 0 命中（唯一命中为无关注释 `EtgMultiplayerWorld.cs:593`）；`ForceSetCurrentHealth` 在 src 仅见于 boss/死亡/重连（`EtgMultiplayerBosses.cs:388`、`DeathSummary.cs:738/780`、`Lifecycle.cs:603`、`Reconnect.cs:451/465`、`RecoveryState.cs:453`），**NPC 生命服务内 0 处** | **无测试**：`tests/` 无 Vampire/Patches/Mendy 脚本；`NpcTradeAdmission.cs:29-35` 仅 GunberMuncher/WitchCauldron | **未实现** | 与 GOAL:396 自述“资格、次数和到账尚未闭合”一致；无 source/test/实机 |
| NPC-04（女巫） | `GOAL.md:400` | 女巫机制存在：`NpcContributions.cs:48`（`WitchCauldronController.DelayedItemSpawn`）、`NpcTradeAdmission.cs:33-35,60`（kind 3）、`NpcGunActions.cs:92-156`、`NpcRewardDelivery.cs:98`、`NpcRewardOrigin.cs:63`、`NpcTradeLedger.cs:30` | 43 交枪 + 167 贡献/检查点/收据/主机日志回归含女巫案例（GOAL:402）✓ | **主机本地前提已落，客机未闭环** | GOAL:402 明文“没有完整付费事务、主机奖励授权或未知结果恢复”；GOAL:403“客机仍缺服务请求与主机授权” |
| NPC-04（Synergrace） | `GOAL.md:400` | **无产品实现**：`grep -rn -iE 'synergrace' src/` → 0 命中（仅 docs 提及：`4p-sync-and-rulings-master-2026-09-19.md:654`、`NPC联机缺口与Wiki主复核_2026-10-03.md:27/111`、`NPC贡献持久证据与协程绑定_2026-10-03.md:54`） | **无测试** | **未实现** | 与 GOAL:402 自述“Synergrace未借此记为实现”一致 |

## 2. 可运行脚本（复现命令）

环境：PowerShell 7（`pwsh`），项目根 `multiplayer_mod/`。全部脚本要求 csc.exe + `0Harmony.dll`，从 `decompiled/` 抽取原生方法体（签名歧义抛 `NATIVE_NOT_UNIQUE`/`NATIVE_UNBALANCED`）。

```powershell
# 在 multiplayer_mod/ 下执行；NoProfile 禁 profile 保证可复现
$env:WINDIR='C:\Windows'
pwsh -NoProfile -File tests/test_npc_talk_admission.ps1       # NPC-TALK checks=97 failures=0 mutants=11   [GOAL:377]
pwsh -NoProfile -File tests/test_npc_responses.ps1            # NPC-RESPONSES checks=50 failures=0 mutants=12 [GOAL:378]
pwsh -NoProfile -File tests/test_npc_conversation_locks.ps1   # NPC-LOCKS checks=52 failures=0 mutants=16    [GOAL:379]
pwsh -NoProfile -File tests/test_npc_reward_origin.ps1        # NPC-ORIGIN checks=46 failures=0 mutants=6     [GOAL:231 来源46]
pwsh -NoProfile -File tests/test_npc_gun_payment.ps1          # NPC-PAYMENT checks=43 failures=0 mutants=6    [GOAL:228]
pwsh -NoProfile -File tests/test_npc_reward_delivery.ps1      # NPC-DELIVERY checks=49 failures=0 mutants=8   [GOAL:234]
pwsh -NoProfile -File tests/test_npc_interaction_batch.ps1    # NPC-BATCH checks=81 failures=0   → GOAL:241 称 56（过期）
pwsh -NoProfile -File tests/test_npc_interaction_native_il.ps1# NPC-NATIVE-IL checks=174 failures=0 → GOAL:241 称 31（过期）
pwsh -NoProfile -File tests/test_npc_transactions.ps1         # result.json: PASS, ledger-wire=348, native-boundary-adapters=114
```

复现记录（2026-10-06，`nativeUnityExecution=false`，未部署）：以上计数与 GOAL 声明的三项（97/50/52）及三项（46/43/49）**逐一相符**；仅 GOAL:241 的 56/31 与现值 81/174 不符（后续批次扩大了套件）。

## 3. 缺失场景（现有测试未覆盖）

1. **NPC-03 生命服务（P1，完全缺失）**：Vampire“血换钱”、Patches and Mendy“治疗资格／次数／到账”三条路径在 `src/` **无任何实现**（`grep vampire/patches/mendy` = 0），`tests/` **无任何脚本**。现有 `ForceSetCurrentHealth` 测试全部是 Boss/战斗/调试（`tests/BossBarNativeIlTests.cs:37/74/87`、`tests/CombatRuntimeTests.cs:166/267/277` 等），无一是 NPC 扣血到账场景。→ 需补：足血／低血／满血／特殊角色、连续／同时交易、拒绝／重发／重连，只影响正确玩家且不重复扣血到账（GOAL:398）。
2. **NPC-04 Synergrace 付费奖励（P1，完全缺失）**：`src/` 无 Synergrace（0 命中），`tests/` 无脚本；女巫仅有“交枪／贡献”路，**无“完整付费事务／主机奖励授权／未知结果恢复”**（GOAL:402）。→ 需补：原件换枪、费用／诅咒、生成奖励一次完成的付费事务。
3. **实机验收（全 7 项，全局缺失）**：所有 `build/**/result.json` 均标 `nativeUnityExecution=false`、`deployed=false`，且含 `clientPaidResultAuthorization=false`、`durableDeliveryOrClaimReceipt=false`、`hostMidfloorTransactionRecovery=false`、`paidNpcRewardEndToEnd=false`、`unknownOutcomeResolution=false`、`runtimeStability="unverified"`（见 `build/next-round/npc-conversation-locks-reviewed-20261003-103044-383/result.json`）。→ 需补：主客各自／同时对话、取消／拒绝／异常、死亡／NPC 销毁／断线／换层后仍可移动的真实 Unity + Harmony 动态验收（GOAL:373/380/393/398/403）。

## 4. 附带发现（非目标 ID，但影响审计可信度）

- **GOAL:241 计数过期**：首批“56 项行为／31 项元数据”已被现套件 81（`test_npc_interaction_batch`）/174（`test_npc_interaction_native_il`）取代；GOAL 行文未同步。
- **文档缺口**：`docs/test-scripts-guide.md` 350 行内**无 NPC 脚本条目**（唯一 NPC 相关句在 `:277`，还是“不能替代…NPC…验收”的反例警告）；`tests/test_npc_*.ps1` 共 9 个脚本均未被该指南收录。
- **研究 ≠ 实现**：`docs/NPC联机缺口与Wiki主复核_2026-10-03.md` 自述“只读研究，不是实现或实机验收”，且 GOAL:249 规定 34 行矩阵完成不能关闭本项；34 行名册行 110/111/112 分别列 Patches and Mendy / Synergrace / Vampire，与 NPC-03/04 现状一一对应。
- **原生证据缺口**：`decompiled/` 无 `Vampire*`、无 `Synergrace*`（仅 `WitchCauldronController.cs`、`GunberMuncherController.cs`、`BasicInteractItemGiver.cs`、`CrestDoorController.cs` 等），说明 NPC-03/04-Synergrace 连原生动作类都尚未取证。

## 5. 判定汇总

- **7/7 目标在 GOAL.md 仍为开放 `[ ]`**，与 EVIDENCE 一致，无被误标关闭。
- **LOG1002-05/06、NPC-01/02、NPC-04(女巫)**：源码前提 + 离线计数**相符**，可支持“已落前提”；但 GOAL 自身列明的 drop-escrow、持久交付、锁恢复、Synergrace、实机等边界**全部仍开放**。
- **NPC-03、NPC-04(Synergrace)**：source/tests/native **证据为零**，属“未实现”，不得以矩阵或研究关闭。
