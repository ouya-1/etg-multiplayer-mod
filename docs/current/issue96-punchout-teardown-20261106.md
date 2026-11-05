# #96 N5 Punchout 退场：首次跑通（2026-11-06）

关联 [#96](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/96)、
[#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)。
承接 `issue95-mech-punchout-20261106.md`（那一窗只跑到 `IntroState`，收尾从未触发）。

**产品源码本轮一行未改**；改动只在 `tests/RealPlayBossPresentationRatCase.cs` 与
`tests/RealPlayBossPresentationRatChecks.cs`。

## 一、退场从哪进

胜负两条收尾都是 **public**，而且最终都走同一个 `TeardownPunchout`：

| 入口 | 位置 | 说明 |
|---|---|---|
| `DoWinFade(bool)` | `PunchoutController.cs:296` | 打赢 |
| `DoLoseFade(bool)` | `:332` | 落败 / **计时耗尽** |

本窗用 `DoLoseFade`：它不需要先打完一个回合，是游戏在自己计时耗尽时走的路
（`Update` 里 `Timer <= 0f` 的分支，`:149-163`），不是自造演出。

`DoLoseFadeCR` 的节奏：等 2 秒 → 3 秒黑幕淡入（`_VignettePower` 0.5→10）→ 1.5 秒 →
`TeardownPunchout()`。约 6.5 秒，观察窗给了 10 秒。

`TeardownPunchout`（`:537-570`）做四件事：恢复 Minimap/CoreUI、`SetManualControl(false)`、
`LockToRoom = false` + `SetZoomScaleImmediate(1f)`、逐玩家 `ClearInputOverride("punchout")`。

## 二、读数（窗口 `rat-n5-teardown`，analyzer `verdict=PASS`）

```
A  checks=14/14  caseFailed=0
   frame=4427  parts=player=1 coop=0 rat=1 arena=1 ui=1 timer=1  samples=753
   state=IntroState
   loseFrame=4785   zoomDuring=1.6 → zoomAfter=1.0
   cameraReleased=True   inputReleased=True
B  checks=3/3   caseFailed=0
```

三项都读到了：`LockToRoom` 从 true 翻回 false、`CurrentZoomScale` 从 1.6 回到 1.0、
`SetInputOverride("punchout")` 的 key 从覆盖表里消失。

整条链是原生自己走的：`OnDeathCR` 实例化 → `Init` 接管 → `DoLoseFade` 收尾 → 归还，
中间没有夹具代劳任何一步。

## 三、边界

- **回合本身没打**：状态一直停在 `IntroState`，N2（拳/上勾拳/尾击状态机）与
  N3（`PhaseTransitionState`）未跑。
- N4 只走了落败一条；`DoWinFade` 与 `EscapeState` 未测。
- `DropKey`/`DropReward`/`PlaceNPC` 的奖励掉落没有单独读数。
- 客机侧没有 Punchout 副本——产品没有这条通道，本窗不声称也不要求。
- 只覆盖同机双进程；Steam/异地四端仍属 #15。

证据 `docs/current/evidence-96-punchout-teardown-20261106.json`。
