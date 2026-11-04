# #87 铃铛 `lost` 根因定位：待建副本被移除包清理掉（2026-11-05）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

重复窗 `build/mf87-rep-20261105c`（`-Repeats 2`）结果：

```
{"status":"FAIL_NATIVE","cycles":2,"checks":148,"incomplete":0}
FAILED bellsCreate cycle=cycle-1 authority=18 client=17 deferred=[] lost=[18]
FAILED bellSelected cycle=cycle-1 authority=18 client=17 deferred=0 lost=[18]
```

cycle-2 全部通过。**三窗累计两窗丢失 1 个铃铛**，所以这不是偶然抖动。

## 一、归因量具直接指认

新增的 `buriedWithoutReplicaIds`（客机墓碑表里存在、但从未记进 `mineflayerBells` 的 id）：

| 周期 | 客机铃铛 | `lost` | `buriedWithoutReplicaIds` 含 `lost`？ |
|---|---:|---|---|
| cycle-1 | 17/18 | `[18]` | **是**（列表含 18） |
| cycle-2 | 18/18 | `[]` | 否（列表无 18） |

⇒ 客机**收到过 id=18 的移除包并建了墓碑**，但**从未记录到它的副本**。
不是「主机没发定义包」，也不是「还在队列里等」（`deferred=[]`、`pendingSpawn=[]`）。

## 二、根因：产品在移除包里无条件清掉待建队列

`src/EtgMultiplayerMod.cs` 的 `HandleEnemyRemove`：

```csharp
:4149    pendingEnemySpawns.Remove(id);
:4150    pendingEnemySpawnAt.Remove(id);
...
:4161    BuryEnemyId(id);
```

这两行**无条件执行**，不管这一具是「已经建出来了」还是「还在队列里等帧配额」。

于是这条路径成立：

1. 主机生成 9 个铃铛，客机每帧只允许建 2 个（`CreateQuota[CreateClassEnemy] = 2`，
   `src/EtgMultiplayerWorkScheduler.cs:105`）；
2. 排在后面的 id（如 18）留在 `pendingEnemySpawns` 等下一帧；
3. 主机在**同一轮里**把这具移除（`goneFrames=1`），移除包到达；
4. 客机的 `pendingEnemySpawns.Remove(id)` 把它从队列里删掉，`BuryEnemyId(id)` 建墓碑；
5. `HandleEnemySpawn` 的 `IsEnemyTombstoned(id)` 从此拒绝这个 id 的一切包；
6. 结果：这一具**永远不会被建出来**，且队列里也查不到 ⇒ `lost` 而非 `deferred`。

`lost` 与 `deferred` 的区分（`tests/analyze_mineflayer.py:344-355`）本意是
「真丢了」vs「窗口截断还没建」，但产品这条清理让第三种情况被记成了前者：
**队列里被作废**。

## 三、为什么之前两窗结果不同

| 窗口 | early 轮 `bellsFrame` / `earlyKillFrame` | 客机 | 丢失 id |
|---|---|---|---:|---|
| `mf87-native-20261105a` | 5654 / 5655 | 17/18 | 16 |
| `mf87-attr-20261105b` | 5667 / 5668 | 18/18 | — |
| `mf87-rep-20261105c` cycle-1 | 5624 / 5625 | 17/18 | 18 |
| `mf87-rep-20261105c` cycle-2 | 5832 / 5833 | 18/18 | — |

驱动时序四窗**完全一致**，结果不一致 ⇒ 取决于**移除包到达时那一具是否恰好还在队列里**，
也就取决于客机当时的帧预算余量。这是竞态，不是确定性行为。

我此前把 `lost=[16]` 写成「帧内击杀所以没机会建」是错的：
**它有机会建，只是排队期间被移除包作废了。**

## 四、这是产品缺陷还是判据不适配？——我没有单方面定性

产品这边的行为是自洽的：「主机已经移除的实体，客机就不必再建出来」。
它避免为已消失的实体做无用功，也避免建了立刻销毁。

夹具那边的判据是：「主机的每个铃铛，客机都要有对应副本」。
它对**存活超过一帧**的实体成立，对**排队期间就被移除**的实体不成立。

两种都不算错。冲突点在「一个只活 1 帧、客机还没建出来的实体，算不算必须同步」。
这不是我能替产品决定的事：

- 判「必须同步」⇒ 改产品：待建项被移除时仍建出来再销毁，或延迟 bury 到建完。
  这会改变**所有**敌人的移除时序。
- 判「不必同步」⇒ 改夹具判据：给「排队期间被移除」的实例留豁免。
  但这条判据抓到过真丢件（`native87pv2` 18 缺 1），放宽前需要独立证据。

我**两条都没做**。改产品超出本票边界；改判据等于主动放宽一条能抓真问题的检查。

## 五、边界

- 产品源码一行未改。本轮只加了一个只读夹具计数器（`buriedWithoutReplicaIds`）。
- 这条竞态**不只影响铃铛**：任何「生成后很快被杀、且排队超过一帧」的敌人都会命中。
  Mine Flayer 只是碰巧有 9 个同帧生成、配额 2 的用例把它暴露出来。
- 三窗数据在 `docs/current/evidence-87/`。
