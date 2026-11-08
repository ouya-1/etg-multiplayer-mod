# w32 对 #710 无读数：Past 场景不产硬币

## 现场

w32 同一份日志里两端都是空账：

```
主机  baseline=0/1  terminals=0  live=0
客机  Income baseline requested (retry)  ×8
客机  Income baseline installed: ... terminals=0 coins=0   ×2
主机  World coin（硬币生成）计数 = 0
```

## 为什么这不是 #710 的复现

`BuildCoinBaseline`（`src/EtgMultiplayerCurrency.cs:1941-1985`）的快照内容**完全来自
主机的账本**：

```csharp
foreach (... record in ledger.SnapshotRecords())
    if (record.Value.State == CoinTerminalState.Grounded) continue;   // 终结态进 terminals
foreach (... pair in worldCoins)
    if (pair.Value.phase != CoinPhaseGrounded) continue;              // 地面上的进 coins
```

而账本只在**主机原生观察到硬币生成**时才有记录
（`EtgMultiplayerCurrency.cs:616` 的 `coinTerminals.MarkGrounded`）。

本窗口 `World coin` 生成数为 **0** —— Past 场景里没有任何掉落现金的机制：
`PilotPastController.HandleBossKilled` 是脚本化过场，不走 `LootEngine.SpawnCurrency`。
`SpawnCurrency` 的调用方全是普通击杀/道具/商店路径
（`AIActor.cs:2634`、`BasicStatPickup.cs:70`、`SellCellController.cs:186` 等），
Past 场景一个都不经过。

**没有硬币 → 账本空 → 快照空 → 客机装进去还是空 → 继续 retry。**
这条链每一步都是正确行为，不是缺陷。

## 客机持续 retry 是否算缺陷

**不算。** `EtgMultiplayerCurrency.cs:2785` 的判据是
`IsClient && !incomeBaselineInstalled && mySlot > 0`，节流 2 秒。
本窗口 `incomeBaselineInstalled` 确实置过 true（日志有 `Income baseline installed`），
但随后又被下一次 `HandleCoinBaselineChunk` 开头重置
（`EtgMultiplayerCoinBaselineTransfer.cs:129-130`）。空基线反复安装本身不会掉钱、
也不会卡住任何东西——它只是每 2 秒一次的记账握手。

如果这里要判断是否「应该」停止重试，需要一个**有硬币的窗口**来对照，
而不是在空账窗口里下结论。

## 结论

**w32 对 #710 没有任何读数价值。** 不能据此说「#710 复现了」或「#710 修好了」。

## #710 下一步需要的窗口

必须是**普通楼层 + 真实掉落**的双端窗口（不是 Past 夹具）：
主机走过至少一层普通地牢、有敌人死亡掉钱，客机跟到同一层，
然后在换层时读 `HandleCoinBaselineChunk` 的非 `Complete` 分支
（记包内 floor / 本端 myFloor / 结果枚举）。

这个窗口本轮没跑。
