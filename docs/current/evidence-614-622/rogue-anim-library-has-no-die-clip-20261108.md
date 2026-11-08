# BossFinalRogue 的动画库里根本没有 `die` clip

日期：2026-11-08
方法：UnityPy 直读 `shared_auto_002`，未跑窗口（结论用于解释 w43/w44 的 `death=0`）。

## 事实

`BossFinalRogueDeathController.OnBossDeath`（`decompiled/BossFinalRogueDeathController.cs:33-40`）里写的是：

```csharp
base.aiAnimator.PlayUntilCancelled("die");
```

但 BossFinalRogue prefab 上那个 `tk2dSpriteAnimator.library`
（pathID `-8274894153465655573`，在 `shared_auto_002`）**一共 28 个 clip**：

```
launcher_right_open / launcher_right_close / launcher_left_close / launcher_left_open
squaregun_fire / rocket_launch / rocket_reload
biggun_on / biggun_off / biggun_fire / biggun_muzzleflash
bargun_fire / teethgun_fire
beam_charge_start / beam_start / beam_middle / beam_start_fade / beam_middle_fade
bargun_idle / biggun_idle / launcher_left_idle / launcher_right_idle
rocket_idle / squaregun_idle / teethgun_idle / beam_charge_middle
core_idle / intro
```

**没有 `die`，也没有 `death`。** `PlayUntilCancelled("die")` 在这具 boss 上
找不到 clip，`CurrentClip` 保持 `core_idle` 不变。

## 这解释了 w43/w44 的读数

两个窗口都在 2 秒内稳定掉血 96 点，血量到 0 时打 `boss health zero
frame=... fightSeconds=121.0`，进入 `post-kill hold`——**boss 确实死了**。
但心跳全程：

```
主机 74 次  clips=[core_idle]
客机 74 次  clips=[]
```

`death=0` **不是客机缺陷，也不是夹具读错对象**：这具 boss 的 `AIActor`
本体就是没有死亡剪辑可播。它的死亡演出是
`BossFinalRogueDeathController` 的另外两条协程：
`Drift()`（舰体漂移）和 `OnDeathExplosionsCR()`（爆炸特效）。

## 对 #619 子项 3 的影响

「死亡演出」这条不能用 `PilotDeathClipFrames > 0` 判。要判就得换判据，
例如：

- `BossFinalRogueDeathController` 已触发（`OnPreDeath` 被调）；
- `Drift()` 在跑（舰体位置每帧 `+ (1,-1) * DeltaTime`）；
- `OnDeathExplosionsCR()` 的爆炸 VFX 双端都有。

## 夹具已改（`d61a9493`）

`PilotWriteVerdict` 的 `body` 门槛从 `PilotDeathClipFrames > 0` 改为
`PilotDeathClipFrames > 0 || PilotBodyDrifted`，其中 `PilotBodyDrifted`
在 **`!healthHaver.IsAlive` 之后**采舰体位移（阈值 `sqrMagnitude > 0.01`）。
只在死后采，避免把战斗期正常位移误判成漂移；用显式 `PilotBodyPosKnown`
而非拿 `(0,0)` 当哨兵。

verdict 行加了 `drifted=`，N1 文案区分 `observed:death-clip-family` 与
`observed:death-drift`。

## 边界

- clip 清单由 UnityPy 直读资源得出，可复核。
- 「`PlayUntilCancelled("die")` 找不到 clip 时会静默返回」是对
  `AIAnimator.PlayUntilCancelled`（`decompiled/AIAnimator.cs:490-501`）
  与 `HasDirectionalAnimation` 的源码推断，未在原生里逐帧验证。
- 未排除「另一个 animator（ChildAnimator）播了 die」——但那也要求 clip 存在于
  某个库；Census 里这具 boss 只挂了这一个库。
- 漂移判据**尚未跑原生验证**（见下一窗）。
