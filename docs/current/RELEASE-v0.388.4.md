# 挺进地牢多人联机 Mod v0.388.4 发布说明（大白话防刷钱版）

- **发布日期**：2026-12-02
- **产品版本 / 标签**：`0.388.4` / `v0.388.4`（提交 `eb4dd333`）
- **兼容代 / 内包版本**：兼容代 **`388`** · 玩法内包 wire byte **`255`** · 原生桥 **ABI 5 (`buildId=2026112704`)**
- **Gitea Release**：[`v0.388.4`（Release 30）](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.388.4)
- **安装整包**：[EtG-Multiplayer-v0.388.4-full-20261202.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.4/EtG-Multiplayer-v0.388.4-full-20261202.zip)（Asset 71，3,577,551 B）
- **插件升级包**：[EtG-Multiplayer-v0.388.4.zip](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.4/EtG-Multiplayer-v0.388.4.zip)（Asset 70，2,981,777 B）
- **上一发行版**：[v0.388.3](RELEASE-v0.388.3.md)

---

## 这一版用大白话讲清楚：解决了什么问题？

本版在 `v0.388.3`（`fc6b6903`）基础上合入 **PR #2104**（对应 Issue `#2103`）：

### 1. 战利品袋（Loot Bag）等「挨打掉钱」不再能全队无限刷钱
- **以前出了什么 Bug**：在联机模式里，A 玩家拿着战利品袋（Loot Bag）受伤时，会按原版逻辑先从 A 的钱包扣钱掉出地上金币（`LootEngine.SpawnCurrencyManual`）。但 Mod 把地上这些金币当成「怪物/罐子掉落的团队收益」处理，于是只要 A 自己捡或者 B 队友捡起来，**A 和 B 两个人钱包都会加一遍钱**，靠故意挨打就能把团队总金币越刷越多。
- **现在改成“双端看得见，钱只退还给掉钱的人”**：
  - **怎么识别是“个人受击掉的钱”**：在 `EtgMultiplayerWorldLoot.cs` 里为 `LootEngine.SpawnCurrencyManual` 挂接前缀/终结器计数器 `personalWalletCoinDepth`，只在玩家受击撒钱调用链上打标（`EtgMultiplayerPersonalCoinRules.cs` 通过 `ordinal` 高位打标签 `0x80000000u | (slot << 24) | seq`），不误伤普通怪物掉落（`SpawnCurrency`）。
  - **大家都能看见，队友还能帮忙接住**：金币依然同步到主机与所有客机画面上、照常弹跳；不管是掉钱的玩家自己捡回，还是队友顺手跑过去帮忙接住，都会播正常的飞向玩家并拾取的画面效果。
  - **钱严格退回原主，绝不多发一分钱**：个人掉落币走全新 `0x1C`（`MsgCoinPersonalCredit`）35 字节个人返还协议（带 `SubTypeCredit` / `SubTypeAck`、`PersonalCoinCreditDedup` 幂等去重与丢包重试），完全绕开 `incomeLedger` 与 `GrantTeamIncome`——因此团队总金币增量严格满足 `ΔTeam <= 0`（捡全退平、漏捡少钱，绝不可能越掉越多）。
  - **关掉隔空吸附 + 守住原版 6 秒落地期限**：自动禁用客机副本上的 `PickupMover` 及 `EtgMultiplayerCoinAttract.cs` 远端磁力吸附；保留原版 6 秒落地寿命及最后 25%（最后 1.5 秒）闪烁提示，超时没人捡即从双端销毁。

### 2. 同机测试隐藏启动时主窗口识别修复
- 测试器 `run_real_play_probe.ps1` 会以 `-WindowStyle Hidden` 拉起游戏。旧版 `FindOwnWindowHandle` 在遇到注入叠层或系统先创建的辅助小窗时，可能提前锁定辅助窗并跳过隐藏中的 `UnityWndClass` 游戏主窗；现已调整为 `EtgMultiplayerMod.cs` 与 `tests/ProbeWindowLayout.ps1` 均优先匹配 `UnityWndClass` 真实主窗口，不再误判。

---

## 本版校验记录
- **全量编译（`.\build_and_run.ps1 -BuildOnly`）**：`BUILD-OK NOT-DEPLOYED`（0 错误）
- **新增个人掉落金币单测（`.\tests\test_personal_spilled_coin.ps1`）**：`PERSONAL_SPILLED_COIN checks=42 failures=0`
- **版本角标自检（`.\tests\test_version_badge.ps1`）**：`VERSION-BADGE checks=42 failures=0`
- **既有金币 / 协议包范围回归**（合入前在同等代码基线上复跑通过）：`test_cross_session_coin_reset.ps1`（`11/0`）、`test_meta_coin_personal_pickup.ps1`（`12/0`）、`test_coin_baseline_pose.ps1`（PASS）、`test_simple_packet_range.ps1`（`87,173` 差比 0 失败、`allocationBytes=0`）、`test_packet_range_2096.ps1`（`123/0`）、`test_state_frame_coalesce.ps1`（`535/0`）、`test_playtest_20261201_regressions.ps1`（`32/0`）
- **双开实机（`1920x1080` 单屏 `800x450` 并排）**：
  - `FrameTimingPair Combat` 3,120 帧（`build/real-play-20261202-214528-432`）：`RESULT status=RECORDED`、`WINDOW-SUMMARY passed=True overlap=False allOnScreen=True`、主客 `0` 异常
  - `PickupSweep Currency`（`build/real-play-20261202-214013-195`）：双端各自拾取 10 枚普通掉落金币、0 残留、0 拒收、`PICKUP-SWEEP PASS`、`PASS real play`（仅无关本 PR 的合成商店高亮预置异常退出）
- **双包打包与下载复验**：`tools/release_packages.ps1` `Build` `468` 项、本地 `Verify` `460` 项、上传 Gitea 后下载回读 `Verify` `460` 项全部通过（未永久部署到游戏正式 `BepInEx/plugins/`）。
