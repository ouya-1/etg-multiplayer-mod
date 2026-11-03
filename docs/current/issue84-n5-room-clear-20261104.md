# #84 N5「清房通知」：订阅 Boss 房自己的 OnEnemiesCleared（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「清房通知有通道；遗留循环/专曲停止待验」。

## 这一格原来缺什么

票面 N5 音效格分三段：清房通知、遗留循环、专曲停止。后两段已有 `EndBossMusic`
读数（`musicStopped` / `musicStopFrame`），唯独「清房通知」只写了「有通道」，
没有任何读数证明它**真的被走到**。

## 通道在哪

`decompiled/Dungeonator/RoomHandler.cs`：

```csharp
:261  public Action OnEnemiesCleared;
...
:4219  if (!flag || !HasActiveEnemies(ActiveEnemyType.RoomClear))
:4220  {
:4221      ProcessRoomEvents(RoomEventTriggerCondition.ON_ENEMIES_CLEARED);
:4222      GameManager.Instance.DungeonMusicController.NotifyCurrentRoomEnemiesCleared();
:4223      OnEnemiesCleared();
:4224      GameManager.BroadcastRoomTalkDoerFsmEvent("roomCleared");
:4225  }
```

`NotifyCurrentRoomEnemiesCleared()` 全仓**没有别的调用方**（检索 `decompiled/` 只有定义处）。
它与 `OnEnemiesCleared()` 在同一个无条件执行的条件块里、相邻两行，所以观察后者
即证明前者被走到。

## 改法

在主机 spawn 分支订阅一次 Boss 房的 `OnEnemiesCleared`：

```csharp
BossPresentationGorgunWatchRoomClear(room);
```

- 幂等：同一间房重复调用不会重复订阅。
- 摘除：`WriteBossPresentationGorgunEvidence()` 开头调
  `BossPresentationGorgunUnwatchRoomClear()`。订阅建立点（主机 spawn）之后的
  每条退出路径都经过 evidence writer。
- 只读：`OnEnemiesCleared` 是公开委托字段，订阅不改变原生已有的
  `NotifyPlayerRoomCleared` / `HandleRoomClearReward` 两个处理器。

## 客机侧为什么不加判据

`OnEnemiesCleared` 是**主机那具 actor 的 `ParentRoom`** 上的事件。客机副本的
`ParentRoom` 是 null（副本不走 `ConfigureOnPlacement`，这是 #412 同一条已知边界），
所以客机没有对应的房间对象可订阅。客机能不能收到清房效果由产品通道决定，
不是这个夹具能断言的 —— 因此只发布读数、不写恒真断言充数。

## 实测

窗口 `native84clear-20261104-031932`（候选 `local/issue4-20261104-023516648-1478f5f1`）：

```
A  GORGUN-PRESENTATION room cleared frame=4396
A  GORGUN-CHECK role=A group=objectExists passed=True
   name=host observed the room's own OnEnemiesCleared (same frame as the music-clear notify)
```

两端 `passed=False` 计数均为 0；`tests/analyze_gorgun.py` 复算
`{"status":"PASS_OFFLINE","cycles":1,"receipts":2,"checks":31,"failed":0,"incomplete":0}`
（比上一轮多 1 条 check，即本次新增）。

## 边界

- 只补「清房通知」这一段的**主机侧通道证据**。N5 音效格里的「遗留循环」「专曲停止」
  与整格仍不勾。
- 夹具改动，产品源码一行未动。
