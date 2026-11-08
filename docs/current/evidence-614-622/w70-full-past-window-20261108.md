# w70：完整 Past 双端窗口 PASS（2026-11-08 晚）

## 窗口与身份

| 项 | 值 |
|---|---|
| 输出目录 | `build/native-619-w70` |
| 候选 | `build/EtgMultiplayerMod.dll`，21:49:28 重建，含 `12c65d68` + `85c0ba0b` |
| 夹具 | `tests/fixtures/boss-presentation-pilot-past-room/`（#108） |
| 路线 | `past-scene` / `fs_pilot` |
| 预算 | `Seconds=900` |
| 结果 | `result.json` → `status=PASS`，`failure=` 空 |

两端收尾：`BOSS-FIXTURE done ... problem=-`，A `elapsed=731.9`、B `elapsed=732.0`。

## 两端判据

```
A  PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED deathFrames=0 drifted=1 pastNewViews=0 credits=1
B  PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED deathFrames=0 drifted=0 pastNewViews=9 credits=1
```

逐项：

| 维度 | A（主机） | B（客机） |
|---|---|---|
| 形态 | `playerType=PlayerSpaceshipController` | 同 |
| Boss 战 | `boss health zero frame=39278 gunShots=249 fightSeconds=118.6` | `client wait ... hp=800→560→328→88` |
| 死亡表现 | `drifted=1`（`BossFinalRogueDeathController` 舰体漂移） | `pastNewViews=9`（PAST-SCENE 新 view） |
| replica/body 退役 | — | `client replica boss gone frame=38626` |
| 结局 | `heldBy=[past,time tube,etgm-results]`、`settlement visible frame=60210` | `settlement visible frame=68124`、`victory=True`、`credits=1` |
| 多人结算 | `victory entered custom multiplayer settlement` | 同 |

`drifted` 为什么不是 `deathFrames`：这具 boss 的动画库里没有 `die`/`death`
（UnityPy 直读 `shared_auto_002`），`BossFinalRogueDeathController.OnBossDeath` 那句
`PlayUntilCancelled("die")` 找不到 clip，`CurrentClip` 一直是 `core_idle`。
它的死亡演出是 `Drift()` + `OnDeathExplosionsCR()`。夹具据此改判据（`PilotWriteVerdict`）。

`pastNewViews` 为什么是客机的等价判据：`TryRetainPastSceneTerminal`
（`src/EtgMultiplayerPastScene.cs:389-404`）收到死亡终态时把 replica 的 renderer 全关、
刚体全停、`SetActive(false)`，改由 PAST-SCENE 通道每帧推状态。读 replica 的动画恒为空，
必须读通道里「退役之后新登记」的 view（w63 就是读错对象才判 INCOMPLETE）。

## 本轮同时验证到的两处夹具缺陷修复

1. `Application.Quit()` 抢在 `RealPlayProbe.Finish()` 之前 → `done.txt` 从不写出 →
   runner 判 `EARLY_EXIT_OR_INCOMPLETE`（`2d8d5eb1`）。本窗口两端 `done.txt` 都存在。
2. 客机重复的 post-kill hold（2×420s）→ 窗口被切断（`24e7881e`）。本窗口 B 端只跑一段，
   732 秒正常收尾。

## 飞船弹通道在真实战斗里也命中

```
A  SHIP-SHOT hook calls=8 matched=8 owner=PlayerSpaceshipController
   name=Pilot_Past_Laser_Projectile(Clone)001
```

配合 w69（`build/ship-shot-w3`）四向读数：
A `sent=1944 recv=146`、B `sent=1366 recv=354`，双向非零。
两个窗口一起证明 `12c65d68` 的 `Projectile.Owner` postfix 在反射调用与真实战斗里都成立。

## 边界（不能据此宣称的东西）

**开火输入不是真实按键。** `PlayerSpaceshipController.Update`
（`decompiled/PlayerSpaceshipController.cs:320-330`）只读
`BraveInput.GetInstanceForPlayer(PlayerIDX).GetButtonDown(Shoot)`；
夹具的 `CombatTrigger`/`forceFire` 对它无效。两窗口一致读数：

```
A  firingCalls=0 firingNullGun=0 pressFrames=0   （而 gunShots=249）
```

伤害是夹具硬塞的 `Gun gunId=49`（Sniper Rifle）打出来的，不是飞船激光。
所以「真实按键驱动飞船开火」这一分句仍是缺口，另需一个把输入喂进 `BraveInput` 的窗口。

**`SHIP-ANIM` 读的是远端 ghost。** `src/EtgMultiplayerMod.cs:5809` 起那段在
`ghostShips.Contains(key)` 分支里，驱动的是远端队友的复制体。本窗口
A `SHIP-ANIM firing=0 clip=idle_se` / B `firing=1 clip=fire_s` 恰好印证：
主机本地飞船没开火（夹具用枪），客机看到的主机 ghost 自然也是 idle。
这不是通道缺陷。

## 与历史窗口对照

| 窗口 | 结果 | 差在哪 |
|---|---|---|
| w63 | B `PILOT-OBSERVE INCOMPLETE clips=[]` | 夹具读被产品停用的 replica |
| w64 | 两端 `NATIVE_OBSERVED_REVIEW_REQUIRED`，但 `FAIL EARLY_EXIT_OR_INCOMPLETE B` | `Application.Quit()` 抢跑 |
| w65 | 飞船弹不进 0x77（对照窗） | 未含 `12c65d68` |
| w69 | 0x77 双向通（最小夹具） | 不跑 boss 战 |
| **w70** | **`PASS`，两端 `problem=-`** | 本轮修复齐备 |
