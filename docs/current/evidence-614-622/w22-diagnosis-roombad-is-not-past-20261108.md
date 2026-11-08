# w22 诊断：`roomBad` 的真因不是 Past 场景，是 boss 帧在客机换层完成前就到达（2026-11-08）

## 决定性读数

w22 装在 `ReportBossRoomMatch` 里加了四项诊断（`descNull` / `descScene` /
`pastScene` / `managerPast` / `pastActive`），第一条输出：

```
08:33:38.679 BOSS-ROOM-MATCH id=39
  frame.room=(116,152) player.Room=(165,11) match=0
  actorRoom=(116,152)
  descNull=0  descScene=tt_castle  pastScene=0
  managerPast=0  pastActive=0
  flags=8 phase=0 intro=0
```

## 这三个判据为什么同时为假——因为客机那时根本不在 Past

```
08:33:29.078  FLOOR-TRANSITION floor=1 target=tt_castle  stage=descriptor-accepted
08:33:29.078  Accepted world 1 destination=tt_castle
08:33:38.679  BOSS-ROOM-MATCH  descScene=tt_castle  ...
```

`currentFloorDescriptor.scene` 是 **`tt_castle`**（城堡），不是 `fs_pilot`。
`managerPast=0`、`pastActive=0` 与之一致——客机**还在城堡楼层的加载流程里**。

而 boss 帧（`frame.room=(116,152)`，Past 场景的坐标）**在这个时刻就已经到达了**。
原因是主机已经在 Past 场景打 boss，客机还没走完换到 Past 的流程。

## 这推翻了我前三轮的全部假设

| 轮次 | 假设 | 结果 |
|---|---|---|
| w20 | `pastSceneActive` 置位太晚（LateUpdate + IsLoadingLevel 早退） | `roomOk=0 roomBad=36` |
| w21 | 改用 `currentFloorDescriptor.scene` + `IsPastScene`，比 pastSceneActive 早 | `roomOk=0 roomBad=29` |
| w22 | 加诊断直接读判据输入 | **`descScene=tt_castle`** —— 判据读数正确，是我的归因错了 |

w20/w21 的「改进方向」都是在一个错误前提上做优化：**我假设客机收到 boss 帧时
已经在 Past 场景里**。诊断证明不是。

`roomBad` 的语义是「客机在**还没进入 boss 所在楼层**时收到了该楼层的 boss 帧」，
不是「客机在 Past 场景里房间坐标不匹配」。

## 那么 `roomBad` 是不是一个真缺陷？

**不一定。** 客机在换层过程中短暂收到目标楼层的 boss 帧，是正常的时序重叠——
只要客机完成换层后房间判据能成立就行。而实测：

```
08:14:19.066  frames=1   roomBad=0    enemyStatesNow=2
08:14:40.693  frames=49  roomBad=29   enemyStatesNow=0   ← boss 副本已销毁
```

`roomBad` 停止增长后 `enemyStatesNow=0`——**boss 副本被销毁了**。
所以真正的问题不是房间判据，是 `:803-808` 的 `actorNull` 早退：
boss 副本在客机换层完成之前就被销毁，之后再也没有可显示的 actor。

## 结论：三条改动都应撤回

- w20 的 `pastSceneActive` 分支：无效。
- w21 的 `currentFloorDescriptor` 分支：无效。
- w22 的诊断字段：只用于定位，不应留在产品里。

**真正该查的是**：为什么客机的 boss 副本在换层完成前就被销毁
（`enemyStatesNow: 2 → 0`）。这属于敌人副本生命周期，不是 boss 房间判据。

## 边界

- 这是**失败的归因**记录，不是修复。
- 本轮三次改动**都没有让 `roomOk` 转正**，已在 `b745d820` 全部撤回
  （`src/EtgMultiplayerBosses.cs` 恢复到 `b6c8c9be` 原样）。
- 诊断读数本身有一项价值：`descScene=tt_castle` 这一条直接证伪了
  「客机在 Past 场景里房间不匹配」这个前提。
- 未查：`enemyStatesNow` 归 0 的原因（`EtgMultiplayerEnemyHealth` /
  副本销毁逻辑）。这是下一条要查的方向。

## 深入一步：`enemyStatesNow` 为什么归 0

`enemyStates` 的条目录移除有几处，其中最关键的是死亡终态：
`src/EtgMultiplayerMod.cs:4281` 起的死亡处理路径，末尾 `:4300` 有
`enemyStates.Remove(id)`。

也就是说 `enemyStatesNow: 2 → 0` 意味着**客机收到了这两具的死亡终态**。
可是同一时刻主机那边 boss 还活着——w21/w22 的主机侧战斗都打到很晚。

但这条线索**还不能当作结论**：`enemyStates` 也可能被 `ClearEnemies()`
（`:5172` 的 `enemyStates.Clear()`）清空，而那个函数在换层时调用。
两条路径都会让计数归 0，日志里目前没有区分它们。

`bossRx` 的 `sendDead` 在客机恒为 0（客机不发），主机侧 `sendPass:2763`
说明主机一直在发。要区分两条路径，需要看客机的 death 处理计数
（`deathDescriptorMisses` / `replicaDiscardFallbacks`）有没有增长——
本轮没有取这两个计数，**留作下一步**。

### 补：w22 已取到这两个计数，排除了一条路径

```
p32=stale:0/discard:0/rmArr:7/rmSend:0/fb:0/rep:0/recent:0/maxPoses:0/hostPruned:0
ehealth[tx=0:spawn0:delta0:snap0:rx512:app59:re0:stale0:miss0:fail0:pend0:defer512/59/1:log59]
```

- **`fb:0`** —— `replicaDiscardFallbacks` 全程为 0，说明**不是**
  `replicaDiscardDeadlines`（`Mod.cs:4299`）那条「3 秒兜底强杀」路径销毁的副本。
- `ehealth` 的 `spawn0` —— 客机没有收到任何敌人 spawn 包；`rx512/app59` 只是血量同步。
- `defer512/59/1` —— 512 条延迟里的 59 条被应用。

所以 `enemyStatesNow: 2 → 0` 走的是 `ClearEnemies()`（`Mod.cs:5172`
`enemyStates.Clear()`），而不是死亡或兜底销毁。

而 `ClearEnemies()` 同时清掉了重建所需的队列（`:5180-5185`）：

```csharp
pendingEnemySpawns.Clear();
pendingEnemySpawnAt.Clear();
pendingEnemyPoses.Clear();
missingEnemyIds.Clear();
removedEnemyIds.Clear();
replicaDiscardDeadlines.Clear();
corpseGraces.Clear();
```

**待验证的假设（未证实）**：客机换到 Past 楼层时 `ClearEnemies()` 清空
`enemyStates` 与 `pendingEnemySpawns`，而主机不会为已经存在过的 boss 重发
spawn 包（`ehealth spawn0` 支持这个方向），于是副本再也没有被重建。
这能同时解释 `enemyStatesNow=0`、`actorNull` 持续增长、以及 `roomOk` 永远不转正
（判据根本轮不到跑，`:803-808` 先早退了）。

**但这仍是假设**：没有取到主机侧是否重发 spawn、也没有取 `ClearEnemies` 的调用时刻
与 boss 帧到达时刻的精确先后。

## 本轮教训

三轮修复尝试（w20/w21/w22）全部建立在同一个未经验证的前提上：
「客机收到 boss 帧时已经在 Past 场景里」。w22 的 `descScene=tt_castle`
一行就证伪了它。

正确顺序应该是：**先加诊断读出判据的输入，再决定改什么**。
本轮是先改了三版代码再去猜为什么没用。

## 独立核验推翻了我的一处事实陈述（必须更正）

我对 `pilot-w18-client-room-gate-20261108.md` 与
`client-boss-room-gate-fix-20261108.md` 里写的「`ApplyPastSceneView()` 只同步相机/像素/
材质/输入锁，**不 warp 玩家**」这句话是**错的**。

独立核验者（`verify-past-room-gate`，VERDICT: REFUTED）指出：
`src/EtgMultiplayerPastScene.cs:899-903` 明确有客机位置写入：

```csharp
if (frame.Kind == PastSceneWire.Warp && GameManager.Instance.PrimaryPlayer != null)
{
    PlayerController player = GameManager.Instance.PrimaryPlayer;
    player.WarpToPoint(new Vector2(frame.Values[0], frame.Values[1]), false, false);
    if (frame.Values[2] >= 0f) player.DoSpinfallSpawn(frame.Values[2]);
}
```

已复核，属实。配套还有 `ApplyPastSceneFrame` 里其它帧类型、以及
`decompiled/PlayerController.cs` 的 `WarpToPoint` 会直接写 `transform.position`
并 `specRigidbody.Reinitialize()`，房间归属经 `m_currentRoom = roomHandler` 更新。

**所以「客机在 Past 场景结构上不可能满足房间判据」这个论断是错的。**

### 但本场景下这条通路确实没有生效

条件链：

1. 主机发 Warp 帧：`PastSceneWarpPostfix`（`PastScene.cs:404-412`）要求
   `plugin.pastSceneActive`。
2. 客机应用 Warp 帧：`HandlePastScene`（`:788-790`）第一行是
   `if (!IsClient || BitConverter.ToUInt16(packet, 16) != myFloor) return;` ——
   **包里的楼层必须等于客机自己的 `myFloor`**。

w22 的 `descScene=tt_castle` 说明客机那时 `myFloor` 还在城堡层，
所以即使 Warp 帧到达也会被 `:790` 丢弃。**w22 日志里也确实没有 warp 记录。**

### 更正后的准确表述

- ❌ 错：「客机不会 warp 进 Past 场景」（产品有这条通路）
- ✔ 对：「客机在本次实测的时序下，收到 boss 帧时 `myFloor` 还没切到 Past，
  因此 warp 帧被 `:790` 的楼层检查丢弃，重定位没有发生」

后者是运行时观测，前者是对产品能力的错误推断。

### 核验者的另外两处指正（同样成立）

1. **Boss 音乐不受该门控。** `src/EtgMultiplayerBossMusic.cs:131-200` 全程无
   房间判据，走独立封包。我在 `pilot-w18-client-room-gate-20261108.md` 里
   把「音乐相位」列为被跳过项是错的。
2. **「整段跳过」过强。** `:878 DrawBossIntroActors` 与 `:882 TrackGullIntroPresentation`
   在 `continue` **之前**执行，所以入场贴图帧与 Gull 入场语音在门未命中时**仍会播放**。

### 还有一条自我矛盾被核验者抓到

`verify-past-room-gate` 指出：主机读数 `animSamples:280` 同时 `roomOk:0 roomBad:0`
自相矛盾——按源码 `:884` 之后必达 `:892`，每帧必增其一。这是**对的**，
那几个 `bossRx` 数字是主机侧的（主机 `TickBossSync` 在 `:776` 直接 return，
根本不走这个循环），我把主机侧计数与客机侧判据混在一起读了。
