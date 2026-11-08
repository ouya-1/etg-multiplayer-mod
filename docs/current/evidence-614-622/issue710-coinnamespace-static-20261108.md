# #710 票面「可疑点」的第一条已被静态排除

## 票面猜测

> `HandleCoinBaseline`：`generation < coinNamespace` 会静默 return。
> 换层会让 `coinNamespace` 前进；若主机回的 baseline 带更老的 generation，
> 这里会静默 return。

## 静态核查结果：**「换层让 `coinNamespace` 前进」不成立**

`coinNamespace` 全部写入点：

| 位置 | 什么条件下改 |
|---|---|
| `EtgMultiplayerCoinNamespace.cs:8` | 声明，初值 `1` |
| `EtgMultiplayerCoinNamespace.cs:119` | `TryRolloverHostCoins` 里 `coinNamespace++` |
| `EtgMultiplayerCurrency.cs:1815` | `InstallBaselineCoinState` 里 `coinNamespace = installingCoinNamespace` |
| `EtgMultiplayerCurrency.cs:2966` | 重置为 `1` |

**没有一处与换层相关。**

- `:119` 在主机路径，前置条件包含 `coinTerminals.RevisionExhausted`
  （`CoinNamespace.cs:81`）——revision 耗尽才轮转，不是换层触发。
- `:1815` 只在 `installingCoinNamespace > coinNamespace` 时执行
  （`:1812` 的 `replacingCoinNamespace`），而 `installingCoinNamespace` 来自
  **收到并成功解析的 baseline 包**（`:1629`，在 `HandleCoinBaseline` 里）。
  也就是说 **`coinNamespace` 前进本身就需要 baseline 先被接受**，
  不可能反过来成为「baseline 被拒」的原因——那是循环依赖。

所以「换层 → `coinNamespace` 前进 → 旧 generation baseline 被静默拒」这条链
**在代码上不成立**。

## 那么真正的卡点在别处

`UnpackCoinPacket`（`CoinNamespace.cs:21-31`）是 `generation < coinNamespace` 之前的第一道门：

```csharp
if (packet == null || packet.Length < 14 || packet[5] != ProtocolRevision) return false;
generation = BitConverter.ToUInt64(packet, packet.Length - 8);
if (generation == 0) return false;
```

`packet[5] != ProtocolRevision` 会让整个包被丢掉，`generation == 0` 同理。
两者都会让 `HandleCoinBaseline` 直接 return，**且不记任何计数**——
与「每 2 秒请求、39 秒无果、日志零错误」的形态也吻合。

## 尚未定案

本轮只做了这一条静态排除，没有继续深挖 `HandleCoinBaseline` 之后的
`TryPrepareBaseline` / `ApplyLiveCoinBaseline` / `InstallBaselineCoinState` 链路。
**#710 的根因仍未确定**，上面两条候选（`UnpackCoinPacket` 的 revision/zero 拒收，
或 `TryPrepareBaseline` 的连续性要求）都还只是候选。

`HandleCoinBaseline` 里的 `TryPrepareBaseline` 是否要求 commit 连续
（缺号就永久卡死）尚未读。这是票面自己列出的第二个待确认项。

## 与当前工作的关系

本轮主线是 #619 的 Past 呈现修复与 w25 双端窗口；#710 是排队中的独立票。
此文件只固定已完成的静态排除，避免下次接手重复推演那条错误链路。
