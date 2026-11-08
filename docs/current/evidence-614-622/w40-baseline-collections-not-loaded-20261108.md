# w40：修复前的干净基线——两个 collection 在客机内存里不存在

日期：2026-11-08
候选：`60405f28`（含「传 collection 名」修复，**不含**补加载）
窗口：`build/native-619-w40`，原生双端 A=38076 / B=39928

## 这一窗证明了什么

上一轮我只改了「纹理身份用 collection 名」，但 `FindObjectsOfTypeAll` 只看
**已加载**对象。w40 直接回答了这个悬而未决的前提：

```
客机 PAST-SCENE texture unavailable: Boss_Final_Pilot_Collection   × 5
客机 PAST-SCENE texture unavailable: Pilot_Ending_Collection        ×16
```

**两个 collection 都不在客机内存里。** 客机不跑本地导演
（`PastSceneNoLocalDirector` 直接 `yield break`），boss 与结局演出从不实例化，
它们的 tk2d collection 因此永远不会被带进内存。

## 客机光柱当时的读数

```
[88]rogue-beam/87/=on:1:v1:m1/0:g100/102:b42.9x34.2:L22:-1981987969:2:
    s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e17.0:cn/a:on/a:tatlas0:p(66,43,43)
```

几何、可见性、层级、发光强度都与主机一致，但 `:t` 是 `atlas0`——
因为按名回退到了 `FindObjectsOfTypeAll<Texture>()`，命中 303 张同名图集之一。
这正是用户截图里「重复菱形」的来源。

## 主机侧

`PAST-BEAM-DIAG host sources=21 calls=35616 beamNonNull=12088` ——
激光确实发了，`rogue-beam` 视图在两端都存在。

## 边界

- 本窗口是**修复前基线**，不构成验收。
- `Boss_Final_Pilot_Collection` 的 5 次失败来自火炮本体视图；
  光柱视图本身也在用同一个 collection（`spriteId=62`），失败原因相同。
- 未取得本窗口的客机光柱截图；结论依据是产品自己的 `PAST-BEAM-DIAG` 读数，
  不是截图判读。
