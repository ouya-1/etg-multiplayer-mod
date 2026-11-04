# #87 Mine Flayer 首次 PASS_NATIVE，`lost` 归因量具上线（2026-11-05）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

窗口 `build/mf87-attr-20261105b`，两个真实 `EtG.exe`（A PID=57828 / B PID=63308）。

```
{"status":"PASS_NATIVE","cycles":1,"receipts":2,"checks":74,"incomplete":0}
```

**这是 #87 的第一个 `PASS_NATIVE` 窗口。** 此前最好也只是 `FAIL_NATIVE`（`lost=[16]`）。

## 一、上一窗的解释被本窗直接推翻

上一窗（`mf87-native-20261105a`）的 `lost=[16]`，我一度写成「帧内击杀，客机没机会建副本」，
后来撤回并标为未证实。**本窗证明那个归因就是不成立的**：

| 窗口 | early 轮 | `bellsFrame` | `earlyKillFrame` | `goneFrames` | 客机铃铛 |
|---|---|---:|---:|---:|---|
| `mf87-native-20261105a` | 相同用例 | 5654 | 5655 | 1 | **17/18** |
| `mf87-attr-20261105b` | 相同用例 | 5667 | 5668 | 1 | **18/18** |

两窗的驱动时序**逐字段一样**（差 1 帧击杀、`goneFrames=1`），结果却一个缺一个不缺。
⇒ `lost=[16]` 是**不稳定现象**，不是该用例的结构性必然。

## 二、新增 `lost` 归因量具（夹具侧，产品未改）

上一窗分不清 `lost` 的两种来源，本窗补了一个只读计数器：

- `tests/RealPlayBossPresentationMineflayer.cs` 客机结算时读产品的 `removedEnemyIds`
  （墓碑表），找出「有墓碑但从未记进 `mineflayerBells`」的 id，
  写进收据 `namedVfx.buriedWithoutReplicaIds`（有界 64）。
- `tests/analyze_mineflayer.py` 把它与 `lost` 求交，分两类发布到 `readings.lostAttribution`：
  - `buriedBeforeRecord` —— 客机收到过这一具，移除包先到就 bury 了（产品时序）
  - `neverArrived` —— 定义包从没到过客机

**判据没有放宽**：通过条件仍是 `not lost`。新读数只回答「归属」，不改变红绿。
自检 `MINEFLAYER_ANALYZER_SELFTEST controls=18 failures=0`；
`-Mutations` 三个变异仍全部被拒。

本窗读数：A/B `buriedWithoutReplicaIds` 分别 `[]` 与 `[19,20,21,…,27,0]`——
后者是**别的敌人**的墓碑（铃铛 id 空间是 1–18），不误报成铃铛。

## 三、具名 VFX（与上一窗一致）

| 端 | `vfxCalls` | `vfxCallCounts` | `shootRounds` |
|---|---:|---|---|
| A 主机 | 4 | `poof:2 bong:1 shoot:1` | 2 轮 |
| B 客机 | 4 | `poof:2 bong:1 shoot:1` | `[]` |

两端计数逐项相等，客机 `shootRounds=[]` ⇒ 它没有本地驱动 `ShootBehavior`，
那 4 次只能是主机重放过来的。这一格第二次得到正面读数。

## 四、边界

- 本轮**产品源码一行未改**；改动只有夹具与分析器两处。
- `PASS_NATIVE` **不等于** #87 整票验收：票面的六维矩阵里仍有未观测格，
  本窗只覆盖铃铛/倒计时/拖尾/VFX/音乐/死亡退场这几组判据。
- 两窗结果不同这一事实本身说明 #87 有**不稳定性**，单窗 PASS 不构成稳定性结论；
  要判定得重复跑。
