# #660 / PR #691 静态核验：postfix 改法方向正确，门放宽由白名单兜住（2026-11-08）

## 被核对象

PR #691 `fix/660-macho-brace-vfx`，改 `src/EtgMultiplayerPlayerItemPoof.cs`
（+ 一个已合并通道的三人共享文件）与 `src/EtgMultiplayerPlayerItemPoofWire.cs`。

核心变化：`PlayEffectOnActor` 的 Harmony 挂点从 **prefix 改 postfix**。

```
- prefix: PlayerItemPoofPrefix(__instance, effect, offset, attached, alreadyMiddleCenter, useHitbox)
-   if (!attached && alreadyMiddleCenter && !useHitbox && offset == Vector3.zero)
+ postfix: PlayerItemPoofPostfix(__instance, effect, attached, useHitbox, __result)
+   if (!attached && !useHitbox)
```

并把落点从自己重算（`player.sprite.WorldCenter`）改为读 `__result.transform.position`。

## 为什么这个改法是必要的（原生依据）

`decompiled/MachoBraceItem.cs:67-74`：

```csharp
base.Owner.PlayEffectOnActor(DustUpVFX, new Vector3(0f, -0.625f, 0f), attached: false);
...
base.Owner.PlayEffectOnActor(BurstVFX,  new Vector3(0f,  0.375f, 0f), attached: false);
```

**两个 offset 都不是 zero**，旧 prefix 的 `offset == Vector3.zero` 门把它们全挡掉了。
所以旧实现结构上不可能同步 Macho Brace —— 这不是「补一个字段」，是挂点选错了。

而且落点不能靠自己算：`decompiled/GameActor.cs:920-947`：

```csharp
GameObject gameObject = SpawnManager.SpawnVFX(effect);
Vector3 vector = useHitbox ? hitbox.UnitCenter.ToVector3ZUp() : base.sprite.WorldCenter.ToVector3ZUp();
component.PlaceAtPositionByAnchor(vector + offset, Anchor.MiddleCenter);   // 锚点对齐
...
gameObject.transform.localPosition = gameObject.transform.localPosition.QuantizeFloor(0.0625f);  // 量化
```

最终位置要经过**锚点对齐**和 **0.0625 量化**两步。自己用 `WorldCenter` 重算
一定对不上。读 `__result.transform.position` 是唯一能拿到这两步结果的点。

## 门放宽是否造成回归？——不会，白名单兜住

新门 `!attached && !useHitbox` 比旧门宽（丢了 `alreadyMiddleCenter` 与 `offset == zero`）。
全仓 `attached: false` 的 `PlayEffectOnActor` 调用共 **26 处**，其中 **7 处**显式
`useHitbox: true`（仍被拒）。剩下约 19 处会进入 postfix。

新进来的典型是 `decompiled/AIActor.cs:3061`
（`VFX_BlackPhantomDeath`, `attached: false`）——它**不是**玩家道具字段。

但 `PlayerItemPoofMatch`（`src/EtgMultiplayerPlayerItemPoof.cs`）有两道硬门：

1. `playerItemPoofSources.TryGetValue(item.GetType(), out allowed)` —— 只认
   `BlinkPassiveItem` / `ConsumableStealthItem` / `MachoBraceItem` 三个类型；
2. `ReferenceEquals(value, effect)` —— 字段值必须与传入的 effect 引用相等。

所以放宽的第一道门进来的调用，会在白名单处被拒并计入 `playerItemPoofUnidentified`。
**不是回归。**

代价：约 19 处事件驱动的调用多走一次 `Instance` 判空 + `sessionStarted` 检查再被拒。
不是每帧路径，可接受。按项目「不为理论上更稳私自膨胀代码」的规则，
**不要求**为此再加更紧的门。

## 缓存键改动

`playerItemPoofPrefabs` / `playerItemPoofLookupFailure` 从 `Dictionary<int, …>`
改为 `Dictionary<KeyValuePair<int, string>, …>`（itemId + field）。

这是必要的：Macho Brace 同一物品有 `DustUpVFX` / `BurstVFX` **两个**资源字段，
旧代码按 itemId 缓存会只记住第一个。改动与 `PlayerItemPoofMatch` 的
`out string field` 语义一致。

## 结论

**静态核验通过**（S1）：
- 原生调用形状（两个非零 offset）与 `PlayEffectOnActor` 的偏移+量化链都有源码依据；
- postfix + 读 `__result` 是唯一正确的落点来源；
- 门放宽不造成越权，白名单与引用相等双重兜底；
- 缓存键改为 (itemId, field) 修掉了真实缺陷。

## 边界

- **静态核验，不是原生/像素验收。** 未验证客机的尘爆是否出现在正确位置、
  两次（DustUp / Burst）是否都出现、时序是否对。
- 未验证 `BurstVFX` 与 `DustUpVFX` 在真实 prefab 上确实都非 null
  （只读了源码字段声明与调用处的 `(bool)` 判空）。
- 该文件是 #640/#647 的共享通道，**合并前需确认不会破坏那两个已合并行为**；
  本轮只做了静态推理，没有跑它们的离线测试。
- **#660 的验收项不因此勾选。**
