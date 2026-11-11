# 金币与拾取审查

2026-11-11；基线 `6db9c5fd`，只在独立分支 `fix/coin-pickup-review-20261111` 修改。未启动游戏、未部署、未发行；未用 WINDOW。主检出已有修改未动。

## 本轮交付：#751 暂阻金币锁存

[Issue #751](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/751)。普通币原生碰撞先置 `m_hasBeenPickedUp`，通用拾取前缀在恢复/检查点阻塞期间先返回 false，Harmony 跳过后面的金币前缀，失去原来的归还锁机会。短暂阻塞解除后，同一实例仍不能触碰拾取；吸附可能继续。独立静态反驳核验确认该限定路径，不把所有玩家现场归因于它。

修复：仅在 `FilterEquipmentPickup` 的暂阻拒绝块归还金币原生锁，仍拒绝拾取。不改 `PreventPickup`、claim 半径、账本与协议；非金币边界不变。

## 检查与限制

| 检查 | 结果 |
|---|---|
| 独立完整产品编译 | 439 源，0 错误、73 警告；exit 0 |
| 独立已有金币认领回归 | `COIN-RECOVERY checks=58 failures=0`；exit 0 |
| 新双前缀入口回归 r1 | 编译 CS0246：缺 System.Core 引用，未运行断言 |
| 新入口 r2 | 编译 CS0012：缺 System 引用，未运行断言 |
| 新入口 r3 | 编译 CS1502/CS1503：测试字典键 uint/int 不匹配，未运行断言 |
| 入口最终编辑 | 已补引用/改键；两轮连续无进展后停止，**未重跑** |
| 修前入口负对照 | 前置入口失败，**未执行** |
| 游戏/双端/Steam/画面 | **未测试** |

因此交付为 **PARTIAL**：修复源码和已有检查可用，新入口与修前负对照缺证。新测试提取真实 `OnPreCollision`、两个产品前缀和筛选方法，计划使用本机 0Harmony；不能因引用了 Harmony 就声称已跑通。

复跑入口（必须从最终 PR 候选取测试和源码，单独新输出目录）：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File tests/test_coin_pickup_entry.ps1 -GameDirectory 'G:\SteamLibrary\steamapps\common\Enter the Gungeon' -OutputDirectory '<新的TEMP目录>'
```

r1 输出：`%TEMP%/etgm-coin-review-1aec/latch-r1`，独立 checker；r2/r3 同前缀，主会话执行。保留轻量结果/错误日志，不改旧失败。`test_coin_claim_recovery.ps1` 改为独占 TEMP 输出及可指定目录，移除当前回执的旧哈希生成，不改历史证据。

## 其余范围

审查覆盖 CoinAttract、Currency 的观察/认领/授予/钱包/生成/收回/维护、Pickups、WorldLoot 消耗品入口、PickupSources、Acquisition 入口，并对照原版 CurrencyPickup/PickupMover。不是全仓每行或全部机制已验收。

- #710 已有独立票：金币 Accepted 但换层后钱包未应用，**不是** #751；旧 namespace/连续 commit 猜测已排除，不重开 #239 或洗绿其缺证。
- #529/PR531、#534/PR536 在其它会话处理个人池/彩虹箱，本轮不覆盖其在途修改。
- 其余审查候选须独立反驳核验后才发布为缺陷；不把 RAW 直接当确认结论。
