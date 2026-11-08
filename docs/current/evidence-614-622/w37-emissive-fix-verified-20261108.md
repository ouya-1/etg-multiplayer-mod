# w37：`_EmissivePower` 修复生效——客机从 0.0 变为 17.0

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

## 边界

- **像素效果待截图确认**（w37 combat 截图还没生成）。
- 客机是否仍 `INCOMPLETE` 待窗口结束。
- 结局隧道洋红的修复（`FindLoadedShader`）在本窗口里**是否有对象命中，尚无读数**。
