# #84 N5「环境/灯光/后处理复原」：实测整场未被改动（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「环境/灯光/后处理复原待验」。

## 上一轮我只做了推理

上一轮我写的是「`MeduziRoom01` 的 `roomEvents` 没有 `BECOME_TERRIFYING_AND_DARK`，
所以没有需要复原的环境状态」——那是**从路径不存在推出数值没变**，不是测量。
按票面规矩，这类推理不能算验收，所以当时没勾。

## 这一轮做了测量

两个真实开关，整场逐帧读：

- `Pixelator.pointLightMultiplier`（公开字段，`decompiled/Pixelator.cs:42`）——
  `HandleBecomeTerrifyingDarkRoom` 每帧把它 `Mathf.Lerp(1f, 0f, t)`
  （`decompiled/Dungeonator/RoomHandler.cs:752`）。
- `RenderSettings.ambientIntensity`——同一协程在 `:742-744` 写它。

窗口 `native84env2-20261105-111000`（六线 `all=true`，92.3 s）：

```
A  envReads=3797  multiplier 1.0 -> 1.0  offLevel=0   ambient 1.0 -> 1.0  (3797 次)
B  envReads=3691  multiplier 1.0 -> 1.0  offLevel=0   ambient 1.0 -> 1.0  (3691 次)
```

两端各自逐帧读了三千多次，**两个值从头到尾都是 1.0，一帧都没有偏离**。

这与「这间房没有那条路径」的静态结论一致，但这次是**测出来的**，不是推出来的。

## 这一格为什么仍然不勾

票面那一格是「环境/灯光/**后处理**复原」。本轮的实测覆盖：

- 环境光 `ambientIntensity` ✅
- point light 倍率 `pointLightMultiplier` ✅
- **其他后处理（Pixelator 的材质/阴影系统参数、着色器档位等）没有覆盖** ❌

我只测了这条路径会改的两个值。如果要对「后处理复原」下完整结论，
需要把 `Pixelator` 上其余会在房间切换时变化的参数也纳入，那是另一批读数。
所以整格仍不勾，缺的是明确的那一项。

## 边界

- 夹具改动，产品源码一行未动。
- 采样点在战斗循环与死后 hold 两处，两端都覆盖；每帧一次，不是抽样。
- 判据只判「值等于 1.0」，不判「本应与原版一致」——后者需要原版基准，本窗口没有。
