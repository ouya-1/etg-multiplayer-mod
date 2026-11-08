# w37：`_EmissivePower` 修复生效——客机从 0.0 变为 17.0

> **⚠ 本文的「像素验证：修复成功」是错的。** 我只看到颜色从棕色变黄白就下了结论，
> 但两端截图对比显示客机那两块仍只贴着炮口，主机是贯穿全屏的长光柱。
> 颜色修好了，**光束本身仍然不对**。
> 以 `w37-correction-beam-still-wrong-20261108.md` 为准。

## 读数（w37，客机，修复后）

```
[70]rogue-beam/69/=on:1:v1:m1/0:g100/102:L22:-1981987969:2:
    s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e17.0:cn/a:on/a:tatlas0:p(51,43,42)
[72]rogue-beam/71/=on:1:v1:m1/0:g100/102:L22:-1981987969:2:
    s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e17.0:cn/a:on/a:tatlas0:p(66,43,42)
```

**`e17.0`** —— 修复前是 `e0.0`（w35 实测 24 条全是 0.0）。

## 与主机对照

| 项 | 主机（w36） | 客机（w35 修复前） | 客机（w37 修复后） |
|---|---|---|---|
| shader | `...TiltedCutoutEmissive` | 同 | 同 |
| **`_EmissivePower`** | **`17.0`** | `0.0` | **`17.0`** ✓ |
| `_OverrideColor` | `n/a` | `n/a` | `n/a` |
| mainTexture | `atlas0` | `atlas0` | `atlas0` |
| 顶点/索引 | `g100/102` | `g100/102` | `g100/102` |
| layer/sorting | `L22:-1981987969:2` | 同 | 同 |

**两端现在逐项相同。**

## 修复内容

`src/EtgMultiplayerPastSceneVisual.cs` 的 `FloatProperties` 增加两个名字：

```csharp
"_EmissivePower", "_EmissiveColorPower"
```

`ApplyMaterial` 已有的 `HasProperty` + `SetFloat` 循环自动处理，没有新增分支。

## 单测

`PastSceneVisualTests PASS 29`（新增 3 条：两条 emissive 捕获、一条 shader 兜底）。
两条反向对照均成立：
- 移除 emissive 名字 → 立即失败
- 移除 `FindLoadedShader` 兜底 → 立即失败

## 像素验证：**修复成功**

同一窗口的两端 combat 截图：

| | 主机（14:13:43.648） | 客机（14:13:45.150） |
|---|---|---|
| 光束颜色 | **亮黄白色** | **亮黄白色** ✓ |
| 光束宽度/亮度 | 贯穿画面 | 同（客机玩家站得更近，透视略短） |
| 棕色方块 | 无 | **无**（修复前是棕色） |

对照用户修复前的截图（`13:48:40`）：客机是**两块棕色方块**。
现在是**与主机一致的亮黄白光束**。

**`_EmissivePower` 就是客机激光画错的完整原因。**

## 边界

- 只有一对截图，没有逐帧。
- 那一帧主机 `sources=23`（有激光）、客机 `views=22`；两端截图相隔 1.5 秒，
  都落在同一 beam 窗口内（14:13:43.745 有 beam，14:13:48.768 已无）。
- 客机是否仍 `INCOMPLETE` 待窗口结束。
- 结局隧道洋红的修复（`FindLoadedShader`）**在本窗口里没有命中读数**
  （`PAST-SHADER-MISSING` 一条都没打，可能是没走到 credits，也可能回退生效）。

