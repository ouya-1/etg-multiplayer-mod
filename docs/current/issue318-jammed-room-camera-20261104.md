# #318 Ammoconda 黑化节段：room 相机像素窗（2026-11-04）

关联 [#318](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318)
（`product-gap:jammed-replica-body-parts`）。

## 为什么跑这一窗

`docs/current/issue318-jammed-replica-parts-20261103.md` 把边界写得很清楚：

> **截图不是像素证据。** …画面里是玩家和房间中央，**Boss 不在取景框内**
> （那个红色物体是场景里的可破坏物）。所以这两张图只能证明「夹具能截图」，
> **不能**用来证明「客机画面上确实有黑化节段」。

本轮把 `-CameraView room` 给到 roster 窗口（该能力早已在
`tests/RealPlayRoomCamera.cs`，只是没人给 roster 用过），让整间房进画面。

## 窗口 `i318-room4-20261104-002213`

候选 `local/issue4-20261103-225639052-45caaf90`，两端真实 `EtG.exe`，`status=PASS`。
名单 `roster-318-jammed-boss.tsv`（Ammoconda / Bashellisk，`curse=10;phantom=force;dwell=40;attach;parts`）。

```
A ROSTER room=Gungeon Entrance baselineEnemies=60
A ROSTER-CURSE-RESULT isBoss=1 blackPhantom=1 force=0 total=10
A ROSTER-SPAWN at=179.50,21.50 name=Bashellisk ai=1
A ROSTER-PART-SHADER phantom=1 bodies=12 part0..part10 全 = 1:Brave/LitCutoutUberPhantom
B ROSTER-PART-SHADER phantom=1 part0..part9 全 = 1:Brave/LitCutoutUberPhantom
A/B 各落一张 roster-parts PNG
```

room 相机在截图帧已接管：`room-camera-gate.tsv` 第 3591 帧起 `applied=True owner=fixture
zoom=0.703125 viewWidth=42.67`，房间 `165,11 20x20`，Boss 在 `179.5,21.5` 落在房内。

## 像素读数（两端同一区域，按世界坐标裁剪）

以 room 相机几何把 Boss 世界坐标换算到屏幕，两端各裁 240×240 后统计：

| 端 | 红色像素 | 暗像素 | 其它 |
| --- | ---: | ---: | ---: |
| A 主机 | 1603 | 46169 | 9828 |
| B 客机 | 1593 | 36054 | 19953 |

**两端画面上都是同一枚红色 Ammoconda**，红色占比几乎相同（1603 vs 1593）。

## 这一窗真正说明什么

1. **客机画面上确实画着这具 Boss**（不再"Boss 不在取景框内"）。这一点此前没有证据。
2. 但**「读到 phantom shader」不等于「画面变黑」**：主机自己 `bodies=12` 全报
   `Brave/LitCutoutUberPhantom`，而它的画面同样是红色。所以上一轮把
   `ROSTER-PART-SHADER=phantom` 当作「黑化呈现」的读法**不成立**——它证明的是材质槽
   被换到了 phantom shader，不是像素上变黑。
3. 因此本窗**不能**用来勾 `jammed-replica-body-parts`。要判「黑化在画面上成立」，
   需要一个**能把 phantom 与普通一帧分开**的像素判据（例如同一具在 `curse=0` 与
   `phantom=force` 两窗的像素差），本轮没有做。

## 未勾

#318 第 5 项仍不勾，票面 3/6 不变。产品源码本轮**一行未改**（只跑窗口 + 读数）。

## 清理

窗口 `i318-room4-20261104-002213`（58 MB）与两个作废窗（`-001603` 传错
`-ProjectileInstance`、`-001856` 心跳停摆、`-002105` 名单相对路径解析到游戏根）已删除。
保留本文件与两张裁剪图：`docs/current/evidence-318-parts/room-camera-{A,B}.png`。
