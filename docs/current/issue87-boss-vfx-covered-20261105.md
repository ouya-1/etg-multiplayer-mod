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

## 二、产品结论 2：铃铛副本缺 1 个，但那是**帧内击杀**，不是产品缺陷

三条失败：

```
FAILED bellsCreate   authority=18 client=17 extra=[] deferred=[] lost=[16] queueMeasured=True
FAILED bellSelected  myBellId=16 clientIds=[1..15, 17, 18]
FAILED bellSelected  authority=18 client=17 deferred=0 lost=[16]
```

主机第二轮读数说明原因：

```
kind=early  bellIds=[10..18]  myBellId=16
bellsFrame=5654  goneFrame=5655  earlyKillFrame=5655  goneFrames=1
earlyKillTriggered=True  spawnedActorsCleared=True
```

即：这一轮是**「提前击杀被选中铃铛」用例**，铃铛在被选中的**同一帧**就被打死了
（`bellsFrame` 与 `earlyKillFrame` 差 1 帧）。客机这一端还没建出 id=16 的副本，
主机就已经把它移除。**没有窗口可以建出它。**

这是夹具**故意驱动**的极端时序（用例名就叫 `early`），不是产品漏建。
判据 `lost=[16]` 把「选中铃铛在生成帧即被击杀」当成失败，缺一条针对该用例的豁免。

### 我没有改这条判据

改分析器判据属于该票自己的夹具工作，且要区分「真的丢了」与「从来没机会建」，
需要新读数（比如主机的 `definition→remove` 间隔帧数）才能判准。
本轮只如实记录，不擅自放宽判据——放宽会让真正的丢失也混过去。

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
