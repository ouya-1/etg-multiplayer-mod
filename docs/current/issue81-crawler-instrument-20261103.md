# #81 Blobulord：客机 crawler 判据从全 0 到全绿（2026-11-03）

关联 [#81](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/81)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 推翻了上一轮的结论

上一轮把「客机没有 crawler」归因到 **0x13 通道运行期从不被消费**，理由是四窗
`SPAWN-RX` 合计 0 条。本轮窗口 `native81-crawler-20261103-211421` 直接证伪：

```
21:15:21.763 SPAWN-RX id=1 guid=d1c9781fdac54d9e8498ed89210a0238 len=54 tombstoned=0 existing=0 canCreate=1
21:15:21.764 dummy[1] tree guid=d1c9781fdac54d9e8498ed89210a0238: EtgmEnemy_1<-root[sprite=86,rendered=False]
```

**0x13 是活的**：crawler 定义包到达客机，三道闸门（墓碑/已存在/可创建）全过，
产品随即建出 `EtgmEnemy_1`。上一轮的 `SPAWN-RX=0` 是因为那四窗的采样链根本没跑到
（见下），不是通道死了。

## 真正的缺陷在量具，不在产品

`ObserveBossIntroBlobulordClientCrawlers` 有两处挡住自己：

1. **第一句 `if (clientScaler == null) return;`** —— 这一窗客机 `scaler=0`，
   整段采样一次都没跑（`BLOBULORD-CAPTURE-DIAG … crawlerRows=0 scaler=0`）。
2. **只扫 `room.GetActiveEnemies()`** —— 副本走 `Instantiate` 而不是 `AIActor.Spawn`，
   从不登记进房间活跃敌人表，所以即使采样跑起来也扫不到主机发来的任何对象。

修法：去掉 scaler 门；新增 `BossIntroBlobulordClientActors(room, states)`，把
房间活跃表与产品自己的 `enemyStates`（副本的真正来源，与 `BossIntroBlobulordBindReplica` 同源）
合并。

修后同一夹具客机 `clientCrawlerRows` 从 **0 条变 1 条**、`poseFrames` 0 → 4543、
`onScreenSamples` 0 → 4543、`clientCrawlerOutlivedRoot` False → True。

## 另外三处「读活对象」的判据缺陷

Boss 在 `bossRootDestroyFrame≈3932` 就销毁了，而判据在 117–128 s 才评估。Unity 的伪造
null 让已销毁对象上的组件读成 null ⇒ 明明成立的事实被判 False。

- **客机副本绑定**：`ReplicaActor` 已销毁但 `ReplicaEntry`/`BindFrame` 有值。改为读绑定历史
  （`ReplicaBindFrame >= 0 && ReplicaEntry 非空`）。
- **客机副本的 `BlobulordDeathController`**：同上。绑定时把结果记成
  `ReplicaHadDeathController` 布尔。
- **主机十条绑定判据**：`bothDoers` / `isBoss` / `guidMatches` / `hasShadow` /
  `specificIntroWired` 在绑定点（组件确实在场的时刻，有 `FAIL_HARNESS` 保护）快照成
  `BossIntroBlobulordBindingSnapshot`，判据读快照。

## 一条对客机不适用的判据

`PreventAutoKillOnBossDeath`（`decompiled/BlobulordDeathController.cs:85`）唯一消费者是
`decompiled/BossKillCam.cs:285-300`：boss 死亡时遍历 `currentRoom.GetActiveEnemies()`
击杀「没设这个标志」的敌人。客机副本不进房间活跃表，那条 kill 循环扫不到它 —— 实测
客机 crawler `poseFrames=4542`、活过 root 退休。因此记 **N/A**，不是「客机没照做」的产品失败。

## 读数

| 窗口 | 客机 crawler | 客机判据 | 主机判据 |
| --- | --- | --- | --- |
| `native81-crawler-20261103-211421`（修前） | 0 条 | 全 0 | 12 False（读活对象） |
| `native81-crawler5-20261103-213024`（量具修后） | 1 条 / 4540 帧 / 屏内 4540 | **20/20 全过** | 12 False（读活对象） |

客机通过项包括：crawlerGuid 解析到真实 prefab、恰好生成一只、观测到的一只全部存活、
作为活体移动 4540 帧、投影落在视口内、活过副本 root 退休。

## 边界

本轮**只改夹具**，产品源码一行未动。上一轮的产品结论（`BlobulordCrawlerSpawnPrefix`
注释里「host-spawned crawler arrives through the enemy-spawn channel」）经本轮证实**成立**，
无需再走「客机本地生成」那条需要验证房间补全的改法。

#81 整票仍不勾：票面矩阵的其余格（入场粒子、缩放、死亡 VFX 等）与性能轴不在本窗判据内。
