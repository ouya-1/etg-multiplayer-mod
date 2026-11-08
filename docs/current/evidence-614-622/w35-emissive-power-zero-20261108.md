# w35：客机 laser 材质的 `_EmissivePower = 0.0`（待主机对照）

> **窗口状态：FAIL（`INCOMPLETE B`）。** 客机在 995 s 结束，未走完结局流程。
> 因此本窗口**不是**一次完整的双端验收；下面引用的材质读数取自窗口运行期间，
> 该读数本身有效，但不能据此声称「全段通过」。

## 读数（w35，客机，11 次激光窗口全部同形）

```
[70]rogue-beam/69/=on:1:v1:m1/0:g100/102:L22:-1981987969:2:
    s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e0.0:cn/a:on/a:tatlas0:p(51,43,42)
[72]rogue-beam/71/=on:1:v1:m1/0:g100/102:L22:-1981987969:2:
    s{Brave/LitTk2dCustomFalloffTiltedCutoutEmissive}:e0.0:cn/a:on/a:tatlas0:p(66,43,42)
```

字段：`s{shader}` / `e<_EmissivePower>` / `c<_Color.a>` / `o<_OverrideColor.a>` / `t<mainTexture>`。

| 项 | 客机值 |
|---|---|
| shader | `Brave/LitTk2dCustomFalloffTiltedCutoutEmissive` |
| **`_EmissivePower`** | **`0.0`** |
| `_Color.a` | `n/a`（材质无此属性） |
| `_OverrideColor.a` | `n/a`（材质无此属性） |
| mainTexture | `atlas0`（有纹理） |

**shader 是 Emissive 变体，发光强度却是 0。**

## 静态侧：为什么这可能就是原因

`BasicBeamController.ChangeTintColorShader`（`decompiled/BasicBeamController.cs:2225-2249`）：

```csharp
bool flag = material.HasProperty("_EmissivePower");
float value = 0f, value2 = 0f;
if (flag) { value = material.GetFloat("_EmissivePower"); value2 = material.GetFloat("_EmissiveColorPower"); }
Shader shader = flag ? ShaderCache.Acquire("Brave/LitTk2dCustomFalloffTintableTiltedCutoutEmissive")
                     : ShaderCache.Acquire("tk2d/CutoutVertexColorTintableTilted");
if (baseSprite.renderer.material.shader != shader)
{
    baseSprite.renderer.material.shader = shader;
    baseSprite.renderer.material.EnableKeyword("BRIGHTNESS_CLAMP_ON");
    if (flag) { SetFloat("_EmissivePower", value); SetFloat("_EmissiveColorPower", value2); }
}
```

**它会读原值再写回**，说明这个值来自原始材质（prefab 里配好的），不是运行时算出来的。

## 根因链（假设，待证）

`PastSceneCapture.ReadMaterial` 的属性名单：

```
FloatProperties:   _PositionX _PositionY _SkyBoost _CurvePower _DitherCohesionFactor
                   _StepValue _Displacement _Gain _Brightness _DistortProgress
                   _Saturation _LetterboxFrac _VignettePower _Tubiness _FreezeFramePower
VectorProperties:  _Color _OverrideColor _LocalTime _WaveCenter _SaturationColor _MainTex_ST _FadeColor
TextureProperties: _EeveeTex _NoiseTex _AddlTex
```

**`_EmissivePower` 与 `_EmissiveColorPower` 都不在其中**，也不在 `_Cutoff` / `_Perpendicular`
（这三个都在别处被其他通道显式捕获过，见
`src/EtgMultiplayerBashelliskDeathMaterials.cs:288`）。

所以客机建出来的材质只有 shader 与图上那几个属性，`_EmissivePower` 保持新建材质的默认值 `0`。

**若主机的值不是 0，这就是激光画不出来的直接原因：发光强度为 0 的 Emissive 材质。**

## 尚未确认

**主机的 `_EmissivePower` 是多少？** w35 的 `PAST-BEAM-DIAG host` 分支只打了
`g` 和 `L`，没有材质字段。已在 `93ba4c63` 补上，等 w36。

两种可能：

| 主机值 | 结论 |
|---|---|
| `0.0` | **这条不是原因**，要继续找 |
| 非 0 | **这就是原因**，修法是把 `_EmissivePower`/`_EmissiveColorPower` 加进捕获名单 |

## 边界

- 只有客机侧读数，尚无主机对照。
- 「发光强度 0 导致看不见」是对 shader 名称与语义的**推断**，没有渲染层面的直接证据。
