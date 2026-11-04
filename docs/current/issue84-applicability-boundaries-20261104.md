# #84 用真 boss 房补三格静态+活体判定的边界（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)

本轮用真 2 层 `MeduziRoom01` 窗口（`native84roomw5-20261104-200000`、
`native84tog`、`native84light`、`native84seal2`）复核了几格「不适用 / 复原」判定。
这里记清楚每格到底靠什么、还差什么，避免把静态结论当活体验收。

## N3 镜头/UI（转阶段）

- 静态：12 个 `decompiled/Meduzi*.cs` 对 `Camera` / `GameUIRoot` / `BossHealth` / `Minimap`
  **全部 0 命中**（逐文件计数均为 0）。
- 活体：真 boss 房两端都采到了镜头状态——`kill.cameraBasis` A=`product-native`、B=`room`，
  `killCam` A=true / B=false。这说明**镜头确实被采样到了**，不是盲区。
- 边界：活体读数落在**入场与死亡**阶段。转阶段（`Disappear/Gone/Reappear`）期间
  Meduzi 自己不碰镜头也不碰 UI，这一点只有静态支撑 + 上述「镜头可观测但无转阶段动作」。
  按票面规矩静态不算验收，所以这一格记为**静态成立、活体未单独取证**，不作为充分验收。

## N5 环境/灯光/后处理复原

- 静态：`MeduziRoom01` 的 `roomEvents` 只有 `SEAL_ROOM` / `UNSEAL_ROOM`，
  **没有 `BECOME_TERRIFYING_AND_DARK`**——后者是唯一会改
  `Pixelator.pointLightMultiplier` 与 `RenderSettings.ambientIntensity` 的房间级路径
  （`decompiled/Dungeonator/RoomHandler.cs:731-752`）。没有这条路，就没有需要「复原」的
  环境/后处理状态。
- 活体：真 boss 房房间层级 `AdditionalBraveLight` 采样 106 / 103 次，全 0
  （见 `issue84-n3-lights-bossroom-20261104.md`）。
- 边界：`PointLightMultiplier` / `ambientIntensity` 这两个具体数值**没有逐帧读**。
  上面是「那条路径不存在」的推理，不是「数值没有变」的测量。
  所以这一格也只能记为静态成立，不勾。

## N1 双枪/头发/子精灵

- 静态：12 个原生行为文件检索 `attachPoint`、`gunSprite`/`handSprite`/`hairSprite`、
  `ChildAnimator` 全 0；产品 `EtgMultiplayerBossChildren.cs:229-230` 对 Meduzi 走专用分支，
  只返回 crawl 一个子对象。
- 这格的活体替代是 crawl 子对象通路的读数（`children` 段），与 N2/N3 的 crawl 格同源。
  本轮尝试在真 boss 房客机侧接入 `SampleChildren`，但**未能取到读数**——
  机器连续 5 次在同一处失败（见下）。

## 阻断：机器当前跑不动这条路径

`native84seal3` / `seal4` / `seal5` / `child3` 四次运行 + 一次重试，
全部在 floor-1 等待阶段出现 3.9–4.0 s 的 `FRAME-SPIKE` / `FOCUS-STALL`，
随后 `runStatus=FAIL`、两端无收据。机器物理内存 31.8 GB、空闲约 4.5 GB，等待后未回升。

同一路径在此前多次跑通（`roomw5` / `tog` / `light` / `seal2`），所以这是环境问题，
不是判据问题。按两轮无进展即停的口径停手，不跑第六次，也不改 runner 超时去绕过。

**结论：本轮不因这次阻断勾任何新格。** 上面三格都保持未勾，理由已写清。
