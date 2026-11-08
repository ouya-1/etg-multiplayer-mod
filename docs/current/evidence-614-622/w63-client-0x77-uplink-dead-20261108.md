# w63：客机 0x77 玩家射击上行**整体不通**（2026-11-08）

## 决定性对照读数

w63 双端 `[shots-make]` 计数（有界日志，实际发射数远大于日志条数）：

```
A send = 8      B recv = 8      ← 主机 → 客机 通
B send = 0      A recv = 0      ← 客机 → 主机 完全不通
```

同一窗口客机侧的伤害记账：

```
B  Damage credit applied on this process: mySlot=1   ×554
```

`mySlot=1` 记了 554 次 ⇒ 客机的攻击**在数值上完全生效**（伤害真的打到 boss）。
但客机的弹丸从未进入 0x77 ⇒ 主机屏幕上、以及任何第三方视角里，
客机都像「没有在攻击」。

## 这不是飞船专属

主机在 Past 里 `playerType=PlayerSpaceshipController` 且 `gunType=Gun gunId=49`；
他发出的 `[shots-make] send: tmpl=0 kind=1` 是 **Gun 的弹**（`gunShots=206`），
不是飞船激光。也就是说主机走的是普通枪械路径，那条路径上行正常。

客机同样持 `gunId=49`，但上行 0 条。所以缺口在**客机侧的捕获入口**，
不是飞船专属——只是飞船让现象更明显（飞船本来就只有 `FireBullet` 一条路）。

## 已排除

| 假设 | 反证 |
|---|---|
| 客机没在打 | `Damage credit mySlot=1 ×554`、`forceFire=1`、`gunShots` 增长 |
| 客机不是飞船 | w66 截图同屏两架蓝飞机 |
| 客机的弹被 `foreignOwner` 挡 | `foreignOwner=0`（该分支从未命中） |
| `myFloor` 在 Past 里异常 | `floor:0` 168 次稳定，`floor<0` 不成立 |

## 待定案

`BeginPlayerShotCapture`（`src/EtgMultiplayerPlayerShotProduction.cs:201`）的六个早退点里
哪一个命中。已加**有界一次性**诊断 `SHOT-CAPTURE-REJECT`（每个原因只打第一次，
`IsClient` 且 `beginCaptureDiagDone` 为假时才打），下一次客机窗口会直接给出原因名，
同时打印 `vitals / production / slot / floor / blocked / loading / primary` 七个量。

## 顺带发现（需要的修复）

`PlayerSpaceshipController.FireBullet` 不走 `DoPostProcessProjectile`，
即使客机上行恢复，飞船激光仍会漏。已在 `12c65d68` 补 `Projectile.Owner` postfix
接管它，与枪械共用同一条 0x77。
