# #87 具名 VFX：调用点量具与两窗可重复的产品缺口（2026-11-06）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)。

上一轮驱动了 `ShootBehavior`，行为跑起来了（218/348 帧 `RunContinuous`），
但三个具名 VFX 池的存活对象数全程 0，分不清「帧事件没到」与「池计数读不到」。
这一轮把量具装在**调用点**上。

## 一、`PlayVfx` 调用点量具

`AIAnimator.PlayVfx(string, Vector2?, Vector2?, Vector2?)` 是唯一重载
（`decompiled/AIAnimator.cs:923`）。夹具装只读 postfix，记录每次调用的名字与帧号，
不读也不改任何参数。安装失败会把原因写进 `namedVfx.vfxPatchProblem`。

## 二、读数（两个独立窗口，形态一致）

```
窗口 native87pv3-20261107-011500     窗口 native87pv4-20261107-021500
A  vfxCalls=4  names=[poof,bong,shoot]      A  vfxCalls=4  names=[poof,bong,shoot]
   计数 poof=2 / bong=1 / shoot=1             计数 poof=2 / bong=1 / shoot=1
B  vfxCalls=0  names=[]                     B  vfxCalls=0  names=[]
两端 pendingSpawnIds 均为 []                  两端 pendingSpawnIds 均为 []
```

**主机 4 次、客机 0 次**，两窗一致。这是可重复的，不是偶发。

## 三、为什么池计数读不到（量具的第一版为什么是 0）

`VFXComplex.InternalSpawnAtLocation` 只在下面这个条件下把对象收进 `m_spawnedObjects`
（`decompiled/VFXComplex.cs:221`）：

```csharp
if (keepReferences && !effects[i].persistsOnDeath)
{
    m_spawnedObjects.Add(gameObject);
}
```

而 `VFXPool.ForEach` 遍历的正是 `m_spawnedObjects`（`VFXComplex.cs:109-118`）。
所以「池里有没有」这个读法本身有两层盲区：`persistsOnDeath` 为真时不入表；
对象放完还会被停用。

`PlayVfx` 调用计数绕开了这两层——它直接回答「原版有没有要求播」。

## 四、这是产品缺口，且已在代码里确认

```
src/EtgMultiplayerEnemyVfx.cs:386
    if (owner.healthHaver != null && owner.healthHaver.HasHealthBar) { skip = "boss"; return -1; }
```

通用具名 VFX 通道**明确跳过 Boss**。Mine Flayer 是 Boss（`HasHealthBar`），
所以它的 `poof`/`bong`/`shoot` 三个池不在通用通道内；产品对这个 Boss 的专用支持只有拖尾
（`src/EtgMultiplayerMineFlayerTrailResources.cs:8` 那个 GUID）。

客机 0 次是**可预期的**，与两窗实测一致。这不是回归，是尚未实现的能力。

## 五、判据的选择

分析器新增三条，都在 `namedVfx` 组：

| 判据 | 方向 |
|---|---|
| 两端装了调用点量具 | 装不上就红（否则整组静默失效） |
| 主机这一窗确实产生了调用 | `calls=0` 说明样本没到，红 |
| 客机调用数 | **只发布读数，不判通过/失败** |

第三条刻意不判：写成 `pass=true` 等于给一个已知缺口发通行证；写成 `false` 会把
「尚未实现」误报成「回归」。两者都不对，所以只在 `readings.namedVfx` 里记录
`authority calls=4 ... client calls=0 (EnemyVfx.cs:386 skips bosses)`。

## 六、顺带修掉的三处判据缺陷

驱动这一格的过程中撞到三处会误伤真缺陷的判据，都改了：

1. **客机铃铛 id 判等 → 按队列结账**。窗口 `native87pv2` 18 缺 1，
   而 `shoot8`/`pv1` 同条件 18/18。改成对每个缺失 id 查产品的 `pendingEnemySpawns`
   （`src/EtgMultiplayerMod.cs:2653-2666` 的帧配额队列，夹具只读发布为
   `namedVfx.pendingSpawnIds`）：在队列里 = 窗口截断（放过），不在 = 真丢（红）。
   **收据里没有这个读数时不放过**——否则「没装量具」会变成免检通道。
2. **位姿采样判等 → 容忍 1 只**。位姿每 2 帧采一次，窗口最后一帧才建出的副本
   可能 0 条位姿（`native87pv3` 的 id 18：`firstFrame == lastFrame == 4873`）。
   夹具与分析器两处同口径改。
3. **倒计时 sprite 集合判子集 → 判同池且九成重合**。两端各自逐帧采样
   （`native87pv4` mine 27：440 vs 444 次），动画边界那一帧天然一侧采到另一侧没采到
   （24 个 id 里 23 个相同，只差 `#722`/`#716`）。判子集会把这个相位差读成缺陷。

`analyze_mineflayer.py --selftest` 11 项控制全过。每处放松都配了能让它红的控制。

## 七、结论

| 项 | 状态 |
|---|---|
| `ShootBehavior` 驱动 | 完成（上一轮） |
| 具名 VFX 调用点量具 | 完成，两窗一致 |
| 客机具名 VFX | **产品缺口**：通用通道跳过 Boss，无专用通道 |
| #87「粒子/材质」格 | **不勾**：缺口在，等产品实现 |

「不勾」是因为这一格现在有明确的、可复现的缺口读数，而不是缺证。
缺的是**产品能力**，不是证据。

## 八、边界与清理

- 产品源码一行未动。量具是只读 postfix + 只读字段快照。
- 两窗都 `PASS_NATIVE 59/0/0`（判据未覆盖客机 VFX，见第五节）。
- 清理：`native87pv1`/`pv2`/`pv3` 删除（中间窗）；`native87pv4` 保留收据。
  `native87shoot8` 保留（上一轮的基线读）。
