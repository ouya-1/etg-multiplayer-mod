# #710 静态追查：两个候选被排除，最可能根因指向「楼层绑定」

## 已排除

### 1. `generation < coinNamespace`（票面原候选）

`coinNamespace` 只有四处写入：声明初值 `1`、`TryRolloverHostCoins` 的 `++`
（要求 `RevisionExhausted`）、`InstallBaselineCoinState` 赋 `installingCoinNamespace`、
重置为 `1`。**没有一处与换层相关。**

而且 `EtgMultiplayerCurrency.cs:1815` 只在 `installingCoinNamespace > coinNamespace`
时执行，而 `installingCoinNamespace` 来自**已成功解析的 baseline 包**（`:1629`）——
`coinNamespace` 前进本身就需要 baseline 先被接受，不可能反过来成为 baseline 被拒的原因。
循环依赖，不成立。

### 2. `TryPrepareBaseline` 要求 commit 连续（票面列的第二项）

已读 `EtgMultiplayerIncome.cs:795-855`。它逐条按 `CoinId` 校验
（ID 非零、Revision 非零、State 合法、frontier 内、同 ID 重复行一致、
与已装记录不冲突），**没有任何序号连续性判据**。不成立。

## 最可能的根因：baseline 传输两端都按楼层号绑定

**主机侧**（`EtgMultiplayerCoinBaselineTransfer.cs:112-117`）：

```csharp
if (peer != delivery.peer || peer == null || peer.incarnationId != delivery.incarnation
    || sessionEpoch != delivery.epoch || wireSessionId != delivery.wire
    || hostFloorCounter != delivery.snapshot.floor)
{ coinBaselineDeliveries.Remove(slot); continue; }
```

正在传输的 baseline 在主机换层后**直接丢弃**。

**客机侧**（`EtgMultiplayerCoinBaselineWire.cs:92`）：

```csharp
if (!Validate(packet) || currentWire == Guid.Empty || currentEpoch == 0
    || BitConverter.ToInt32(packet, 24) != currentFloor) return Result.Rejected;
```

带旧楼层号的包被 `Rejected`。

`QueueCoinBaseline`（`:74-96`）建快照时也用当前 `hostFloorCounter`，
已有 delivery 只在 `existing.snapshot.floor == hostFloorCounter` 时复用。

**这解释了票面「分叉点正好是第一层 → 第二层换层」**，
也解释了为什么 `Income baseline installed` 全程只有开局那一条空账。

## 与票面读数的一处矛盾（未解决）

如果客机持续收到被 `Rejected` 或未完成的分片，重试理由里应该出现
`coin-snapshot-incomplete`（`EtgMultiplayerCoinBaselineTransfer.cs:133`）。
票面记录的理由轮换是 `retry` / `grant-before-baseline` / `coin-grant-ledger`，
**没有它**。

两种可能：

- 主机换层后确实重新 `QueueCoinBaseline` 了（用新楼层号），
  但客机在自己的新楼层上还没准备好接收；
- 或者分片在到达 `Accept` 之前就丢了。

**两者需要读数区分，本轮不做结论。**

## 下一步（不改产品）

在 `HandleCoinBaselineChunk` 的非 `Complete` 分支记一次
「包内的 floor / 本端 myFloor / 结果枚举」，跑一个换层窗口即可定案。
