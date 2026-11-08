# w36：客机巨型激光缺失的根因确证——`_EmissivePower` 没被复制

## 决定性对照（同一秒两端）

**主机**（`13:47:42.440`）：

```
rogue-beam/71/=1:g100/102:L22:-1981987969:2:
  s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e17.0:on/a:tatlas0
rogue-beam/69/=1:g100/102:L22:-1981987969:2:
  s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e17.0:on/a:tatlas0
```

**客机**（w35，`13:27:46.768`，同一 shader 与几何）：

```
[70]rogue-beam/69/=on:1:v1:m1/0:g100/102:L22:-1981987969:2:
  s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e0.0:cn/a:on/a:tatlas0
[72]rogue-beam/71/=on:1:v1:m1/0:g100/102:L22:-1981987969:2:
  s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e0.0:cn/a:on/a:tatlas0
```

| 项 | 主机 | 客机 |
|---|---|---|
| shader | `...TiltedCutoutEmissive` | **同** |
| **`_EmissivePower`** | **`17.0`** | **`0.0`** |
| `_OverrideColor` | `n/a` | `n/a` |
| mainTexture | `atlas0` | **同** |
| 顶点/索引 | `g100/102` | **同** |
| layer / sorting | `L22:-1981987969:2` | **同** |

**唯一不同的就是 `_EmissivePower`：17.0 vs 0.0。**

## 根因

`PastSceneCapture` 的属性捕获名单（`src/EtgMultiplayerPastSceneVisual.cs:9-14`）：

```csharp
FloatProperties = { "_PositionX", "_PositionY", "_SkyBoost", "_CurvePower",
    "_DitherCohesionFactor", "_StepValue", "_Displacement", "_Gain", "_Brightness",
    "_DistortProgress", "_Saturation", "_LetterboxFrac", "_VignettePower",
    "_Tubiness", "_FreezeFramePower" };
VectorProperties = { "_Color", "_OverrideColor", "_LocalTime", "_WaveCenter",
    "_SaturationColor", "_MainTex_ST", "_FadeColor" };
TextureProperties = { "_EeveeTex", "_NoiseTex", "_AddlTex" };
```

**`_EmissivePower` 与 `_EmissiveColorPower` 都不在其中。**

客机 `new Material(shader)` 建出来的材质，`_EmissivePower` 是 shader 默认值 `0`，
此后 `ApplyMaterial` 只写名单里的属性，**这个值永远停在 0**。

## 为什么这会让整束激光消失

`BasicBeamController.ChangeTintColorShader`（`decompiled/BasicBeamController.cs:2225-2249`）
的 shader 选择逻辑是：

```csharp
bool flag = material.HasProperty("_EmissivePower");
shader = flag ? ShaderCache.Acquire("Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive")
              : ShaderCache.Acquire("tk2d/CutoutVertexColorTintableTilted");
```

**主机与客机都拿到了 Emissive 变体**（`flag=true`，因为 shader 本身有这个属性），
但客机那束的发光强度是 0。这个 shader 的输出**几乎完全来自 emissive 项**，
强度为 0 就等于透明。

这与三张截图完全吻合：几何在、材质在、位置对，就是画不出来。

## 修法

把这两个属性加进 `FloatProperties`：

```csharp
public static readonly string[] FloatProperties = { "_PositionX", "_PositionY", "_SkyBoost", "_CurvePower",
    "_DitherCohesionFactor", "_StepValue", "_Displacement", "_Gain", "_Brightness", "_DistortProgress",
    "_Saturation", "_LetterboxFrac", "_VignettePower", "_Tubiness", "_FreezeFramePower",
    "_EmissivePower", "_EmissiveColorPower" };
```

**两个字符串，没有新结构、没有新分支。** `ApplyMaterial` 已有的
`HasProperty` + `SetFloat` 循环会自动处理它们。

这不是新增防护——是**补上一条本来就应该在名单里的属性**。
`src/EtgMultiplayerBashelliskDeathMaterials.cs:287-289` 早就有同样的一对，
说明这是项目里已认可的做法。

## 边界

- 主机读数只有 w36 一个窗口（刚读到，窗口未跑完）。
- 客机读数来自 w35（该窗口 `FAIL(INCOMPLETE B)`，但材质读数本身有效）。
- 「发光强度 0 导致不可见」是对 shader 语义的推断，**尚未做修复后的像素验证**。
- 修复后需要一个新窗口拍同窗口对照截图。
