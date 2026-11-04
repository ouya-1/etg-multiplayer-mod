# #87 Mine Flayer：Boss 具名 VFX 通道已覆盖（实证），铃铛 1 条判据需按帧内击杀修正（2026-11-05）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

窗口 `build/mf87-native-20261105a`（`-Seconds 90 -Repeats 1`），两个真实 `EtG.exe`
（A PID=35272 / B PID=54744）。wrapper 报
`{"status":"FAIL_NATIVE","checks":74,"receipts":2,"incomplete":0}`。

## 一、产品结论 1：Boss 具名 VFX **已被通用通道覆盖**（票面记录已过时）

#87 票面 2026-11-06 那段写：

> 产品的通用具名 VFX 通道**明确跳过 Boss**：`src/EtgMultiplayerEnemyVfx.cs:386` 的
> `if (owner.healthHaver.HasHealthBar) { skip = "boss"; return -1; }`

**这条现在不成立。** 当前源码里 `HasHealthBar` 跳过分支已不存在，
`EnemyVfxClassify`（`src/EtgMultiplayerEnemyVfx.cs:376`）改由三个判据决定：
`EnemyVfxExcluded` / `EnemyVfxNameKnown` / `EnemyVfxChainDepth`。

`EnemyVfxExcluded`（`:533`）是**按具体 GUID 点名排除**：

```csharp
if (actor.EnemyGuid == MeduziMuzzleGuid) return true;
if (actor.EnemyGuid == "465da2bb086a4a88a803f79fe3a27677") return true;   // DraGun
if (actor.EnemyGuid == "05b8afe0b6cc4fffa9dc6036fa24c8ec") return true;   // AdvancedDraGun
if (name == "intro_shoot" && HasMimicIntro(actor)) return true;
if ((name == "eyeflash" || name == "shoot_vfx") && actor.EnemyGuid == CannonbalrogEyeGuid) return true;
```

Mine Flayer（`8b0dd96e…`）**不在**排除表里 ⇒ 走通用通道。

### 实测（本窗 `namedVfx` 段）

| 端 | `vfxPatchInstalled` | `vfxCalls` | `vfxCallCounts` | `shootRounds` |
|---|---|---:|---|---|
| A 主机 | True | 4 | `poof:2 bong:1 shoot:1` | 2 轮（212 / 342 帧） |
| B 客机 | True | 4 | `poof:2 bong:1 shoot:1` | **`[]`** |

**两端计数逐项相等**，且客机的 `shootRounds` 是空表——
客机**没有自己驱动过** `ShootBehavior`（驱动只在主机侧跑）。
所以客机那 4 次调用不可能是本地自播，只能是**从主机重放来的**。
分析器判据「client replayed every named VFX the authority played」**通过**。

帧号不同（A `3629/5647/8196/8605` vs B `2254/4273/6822/7231`）是两端进程帧计数原点不同，
属时间不敏感项的窗口配对，不影响「同名同次数」这条判据。

### 重放链路（源码核对，闭合到同一调用点）

客机侧 `ReplayEnemyVfx`（`src/EtgMultiplayerEnemyVfx.cs:691`）在 `:760` 调

```csharp
if (record.kind == EnemyVfxWire.Play) animator.PlayVfx(name, normal, velocity, position);
```

与主机**同一个 `AIAnimator.PlayVfx` 调用点**，所以夹具挂在它上面的 postfix
（`RealPlayBossPresentationMineflayerDrive.cs:80-95`）在客机同样数得到。
量具在两端装（`vfxPatchInstalled=True`），统计的是真实调用，不是推断。

这是 #87「粒子/材质」格此前**完全没有读数**的那一格的第一次正面读数。

注意：三个池的 `plays` 仍是 0/0/0（`maxTracked` 也是 0）。这不是量具失效——
`AIAnimator.Update` 每帧调 `vfxPool.RemoveDespawnedVfx()`（`decompiled/AIAnimator.cs:436-439`），
播完即回收的特效在下一次采样前就离开 `m_spawnedObjects`。所以判据建在**调用点**上，
这也是分析器 `:450-455` 明确写下的取舍。

## 二、铃铛副本缺 1 个（`lost=[16]`）——**根因未定**，不能算产品缺陷也不算夹具缺陷

三条失败：

```
FAILED bellsCreate   authority=18 client=17 extra=[] deferred=[] lost=[16] queueMeasured=True
FAILED bellSelected  myBellId=16 clientIds=[1..15, 17, 18]
FAILED bellSelected  authority=18 client=17 deferred=0 lost=[16]
```

已知的确定事实：

- 客机 `shellGame.bells` 是**整窗累积**（`analyze_mineflayer.py:63` 直接读 `bells`，不分轮），
  17 项 = 第一轮 9 个 + 第二轮 8 个。所以客机第二轮**确实建了 8 个副本**，只漏 id=16。
- 主机第二轮 `kind=early`、`bellIds=[10..18]`、`myBellId=16`、
  `bellsFrame=5654 / goneFrame=5655 / earlyKillFrame=5655 / goneFrames=1`。
- 客机 `pendingSpawnIds` 为空 ⇒ 分析器把 id=16 记成 `lost` 而不是 `deferred`。

**我上一版把这里写成「帧内击杀所以没机会建」，那是未经验证的解释，已撤回。**
核对源码后该解释站不住：

- 主机的移除包走 10 Hz 快照节拍（`src/EtgMultiplayerMod.cs:3581-3742`），
  不是当帧发出，所以定义包与移除包**不可能同帧**。
- 客机 `CanCreateEnemyDummies()` 为假或帧配额（`CreateQuota[CreateClassEnemy]=2`）用尽时，
  包会留在 `pendingEnemySpawns`（`:2654-2672`），不会被丢弃；而收据里该队列是空的。
- `HandleEnemySpawn` 唯一的静默丢弃是 `IsEnemyTombstoned(id)`（`:2651`），
  即「移除包先到、客机已为这个 id 建墓碑」。

所以候选根因只剩「移除先于定义到达并建了墓碑」，但那需要客机侧
`SPAWN-RX id=16 ... tombstoned=1` 这条诊断行来证实。

### 一个更可能的读法缺陷（源码可读，未在本窗证实）

夹具记录铃铛用的是 `MineflayerObserveHostBells`（`tests/RealPlayBossPresentationMineflayer.cs:1117`），
它对每个铃铛调 `MineflayerEnemyId(bell)`，**`id < 0` 直接 `continue`**（`:1126-1128`）。
而 `MineflayerEnemyId`（`:612`）是**从 `enemyStates` 反查**（遍历字典找 `actor` 相等项）。

于是：**如果客机建出了 id=16 的副本、随后 `BuryEnemyId(16)` 把它移出 `enemyStates`，
夹具就永远看不到这个铃铛**——即使那个 actor 还在场上。

这与观测到的形状一致：客机 `bells` 有 17 项且没有任何一项的 id 是 16，
而 `pendingSpawnIds` 为空（不是「没建出来」）。

这条要证实需要客机侧读数：`m_spawnedActors` 的实际条目数 vs 能反查到 id 的条目数。
现有收据不记这两个数，所以**仍属未证实**。

我不在没有证据的情况下把它记成产品缺陷，也不记成夹具缺陷。

## 三、其余读数

`checks=74`，`incomplete=0`：除上面三条外全部通过，包括
`countdownFollow`（倒计时环两端同 id）、`trail`（原生拖尾）、`bossPoses`。

## 四、边界

- 本轮**产品源码一行未改**。
- `namedVfx` 的 4 次调用是**本窗实际驱动** `ShootBehavior` 出来的
  （`MINEFLAYER-SHOOT nick=Spiral Bong frames=212`、`nick=Shoot frames=342`），
  不是静态推断。
- 该窗 `FAIL_NATIVE`，因此**不勾** #87 任何格；但「Boss VFX 被跳过」这条**产品侧结论已作废**。
- 单窗单次，不做稳定性结论。
