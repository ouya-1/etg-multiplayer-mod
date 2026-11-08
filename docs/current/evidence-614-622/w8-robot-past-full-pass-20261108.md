# w8：Robot Past 完整双端窗口 PASS（2026-11-08 晚）

## 窗口

| 项 | 值 |
|---|---|
| 输出目录 | `build/native-621-robot-w8` |
| 候选 | `build/EtgMultiplayerMod.dll`（含 `40931263` 的 Past view 重建、`2b481568` 的 BOSS-BAR 读数） |
| 夹具 | `tests/fixtures/boss-presentation-robot-past-room/`（#112） |
| 路线 | `past-scene` / `fs_robot` |
| 预算 | `Seconds=900` |
| 结果 | `result.json` → **`status=PASS`，`failure=` 空** |

两端收尾完全一致：

```
A  BOSS-FIXTURE done role=A stage=combat        problem=- elapsed=665.7
B  BOSS-FIXTURE done role=B stage=combat-client problem=- elapsed=665.7
B  BOSS-FIXTURE evidence line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
```

## 判据

| 判据 | 读数 |
|---|---|
| 双端都进 Robot Past | `line1Room=1`（两端） |
| 集结/登船 | `line2Gather=1` |
| 入场卡片条 | `line3IntroCardBar=1` |
| 击杀 | `line4Kill=1`、A `boss health zero frame=8894 gunShots=1 fightSeconds=52.9` |
| 客机看到 boss 掉血 | `client wait ... hp=284 → 155 → 51` |
| 结局 | A `PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED deathFrames=92 credits=1` |
| `set_layer` NRE | **两端都是 0**（修复前 w4 客机 41,720） |

`line1..line4 all=1` 是夹具自己的四项判据，不是本文另造的。

## 与本轮修复的对应

- `40931263`（`PastSceneVisual.IsAlive()` 重建）：`set_layer` NRE 41720 → 0，本窗口再次确认。
- `09ceed4a`（夹具补 `GameDirectory`）：w5 的 `exit=-1073741515`（0xC0000135）不再出现，
  本窗口游戏正常启动。
- `2b481568`（BOSS-BAR 读数）：本窗口提供了血条链路的定位数据（见下）。

## 血条：本窗口定位到主机侧，未定案

```
B  BOSS-BAR rebuild visible=0 ... clear=1 skipNoFlag=0
B  BOSS-BAR rebuild visible=0 ... clear=2 skipNoFlag=1
B  BOSS-BAR rebuild visible=1 ... reg=1 clear=3 skipNoFlag=3098
B  BOSS-BAR prune   visible=0 ... clear=4 skipNoFlag=3098
```

已排除（都有读数）：主 boss 有血条配置（`BOSS-SEND-SET id=0:bar=MainBar boss=最后的人类`）；
血条位发了也收到了（主机 `flags=6` / 客机 `flags=70`，bit1 均正常）；
客机注册成功（`reg=1`）；replica 有 `HealthHaver`（`skipNoHealth=0`）。

定位到：**主机侧 `(flags & 2)` 极少为真**——客机约 3100 帧里只有 1 帧见到血条位；
且 `visible` 一旦变空就落到 `ClearBossBars()` 整体关闭（`clear=4`），
`dereg=0` 说明不是逐个注销。

待测（w9）：主机 `ui.IsActive` / `actor.HasBeenEngaged` 哪个不满足（已加 `BOSS-BAR-HOST`），
以及客机 replica 的实时 `hp=`（已加进 `BOSS-BAR` 行）。

## 边界

- 本窗口证明 **Robot Past 全段在联机下能走完、四项夹具判据两端都成立**。
- **不**证明 boss 血条显示正确（未定案），**不**证明客机画面像素级正确。
- 夹具的开火仍走 `forceFire` 通道（`gunShots=1` 是枪，不是飞船激光）；
  与 `#619` 一样，「真实按键驱动」这一分句不在本窗口证据内。
