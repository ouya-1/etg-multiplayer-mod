# #84 N4「死亡灯光/震屏/淡出」判为不适用（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N4 行「死亡灯光/震屏/淡出适用性待核」。

## 结论

Meduzi 死亡路径上没有场景灯光、没有 authored 震屏、没有屏幕淡出。
这一格记**不适用**，并给出活体读数，而不只是静态检索。

## 为什么第一版判据是错的（记下来，别重犯）

我第一版只数了两样东西：

```csharp
actor.GetComponentsInChildren<Light>(true).Length          // 0
actor.healthHaver.shakesCameraOnDamage                     // false
```

两条都成立，但**这个游戏里 Boss 的灯根本不是 `UnityEngine.Light`**。

正确类型是 `AdditionalBraveLight`（`decompiled/AdditionalBraveLight.cs:6`），
它注册进 `Pixelator.Instance.AdditionalBraveLights`（`:81`），并且自带
`FadeOnActorDeath` 的死亡钩子（`:14`、`:82-89`）。对照证据是子弹王：
`decompiled/BulletKingDeathController.cs:64-73` 在死亡演出里
`GetComponentsInChildren<AdditionalBraveLight>()`，再用它们逐盏点亮。
所以「`Light` 数为 0」对上「boss 有没有死亡灯」这个问题什么也没说。

震屏也漏了一条来源：`AIAnimator.OtherScreenShake`
（`decompiled/AIAnimator.cs:182` 字段、`:957-965` 在 `PlayVfx` 里
`MainCameraController.DoScreenShake`）。那是 prefab 上的作者数据，
`HealthHaver` 的布尔开关看不见它。

独立核验（Opus，静态）驳回了第一版，两条都指出了；本文件与夹具按此修正。

## 修正后的判据：四条活体来源全空才记不适用

spawn 到 authority 本体之后、只读地数：

| 来源 | 读法 | 含义 |
|---|---|---|
| `AdditionalBraveLight` 数 | `GetComponentsInChildren<AdditionalBraveLight>(true)` | 这游戏真正的 boss 灯 |
| 其中 `FadeOnActorDeath` 为真的盏数 | 逐个读字段 | 死亡淡出（灯光淡出） |
| `AIAnimator.OtherScreenShake.Count` | `actor.aiAnimator` | 动画/VFX 触发的震屏 |
| `HealthHaver.shakesCameraOnDamage` | 需要 `healthHaver != null` | 受伤震屏 |

判定写成四条全空 **且** `shakesCameraKnown`（真读到 `HealthHaver`）。
第四条的 null 情形不能当「不需要震屏」用——那样会在什么都没检查时通过。

屏幕淡出（不是灯光淡出）在 Meduzi 死亡路径里确实没有独立来源：
`MeduziDeathController`（全 70 行）、`BossKillCam`、`HealthHaver.Die` 都没有 fade。
`BossKillCam` 的震屏属于**另一格**（死亡镜头 / 退场镜头），不并进这一格。

## 实测

窗口 `native84n4c-20261104-042327`（候选 `local/issue4-20261104-023516648-1478f5f1`）：

```
A braveLights=0  fadeLights=0  otherShake=0  dmgShake=False  known=True
B braveLights=0  fadeLights=0  otherShake=0  dmgShake=False  known=False
```

- A 端 `known=True`：四个值都是**真读到的**，不是默认值。
- B 端 `known=False`：这些字段只在 authority 分支采样，客机不会跑这条判据
  （判据本身在 `role == "A"` 分支里），所以客机的默认值不会被当成结论。
- 两端 `status=PASS`，`analyze_gorgun.py` 复算 `PASS_OFFLINE 35 checks / 0 failed / 0 incomplete`
  （比上一轮多 1 条，即本次新增）。

## 边界

- 夹具改动，**产品源码一行未动**。
- 这一格只覆盖 N4 的「灯光/震屏/淡出」。N4 的「死亡镜头」「血条退休」是别的格，
  `BossKillCam` 的震屏与运镜不拿来充这一格。
- 「不适用」的强度限于**这具 actor 层级**：如果将来有 Boss 房的场景级灯光接管，
  那属于环境/后处理格（N5），不在本文件的结论里。
