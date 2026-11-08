# `ApplyMaterial` NRE：空 shader 名是第二个来源（静态）

## 两条独立的「shader 取不到」路径

w25 里 `ApplyMaterial` 抛了 37,495 次 NRE，第一行 `target.shaderKeywords = ...`
在 `target.shader == null` 时抛。`target` 来自
`new Material(ShaderCache.Acquire(name))`，而 `ShaderCache.Acquire` 是
`decompiled/ShaderCache.cs:13-21` 的 `Shader.Find(name)` —— 找不到返回 null。

**「找不到」有两种成因，之前只记了一种：**

| 来源 | 名字是什么 | 何时发生 |
|---|---|---|
| A | 某个具名 shader（如 `tk2d/CutoutVertexColorTilted`） | 客机没有该 shader，或换层后被卸载 |
| B | **空串 `""`** | 主机侧 `renderer.sharedMaterial` 或 `material.shader` 本身为 null |

来源 B 的链路（`EtgMultiplayerPastSceneVisual.cs`）：

```csharp
// :17  主机采集
public static PastSceneWire.MaterialState ReadMaterial(Material material)
{
    if (material == null) return new PastSceneWire.MaterialState();   // ← Shader 默认 ""
    ...
    Shader = material.shader != null ? material.shader.name : "",     // ← 也是 ""
```

`MaterialState.Shader` 的声明就是 `public string Shader = "";`
（`EtgMultiplayerPastSceneWire.cs:44`），所以「主机没有材质」这件事传到客机后
表现为**一个空名字**，而不是「这一帧没有材质」。

客机侧 `Shader.Find("")` 同样返回 null，于是建出坏材质，
此后每一帧 `ApplyMaterial` 都抛 —— 与来源 A 的后果完全相同。

## 这条的验证

`tests/PastSceneVisualTests.cs` 新增一条用例：注入空 shader 名，确认
`PAST-SHADER-MISSING` 会把它**单独记下来**（空串与具名 shader 是两条不同的记录）。
`PastSceneVisualTests PASS 25`。

## 仍未定案

**w25 的 37,495 次到底属于 A 还是 B，还没有读数。**
`PAST-SHADER-MISSING` 已经加进产品（`af7dd6a1`），跑一个窗口就能把实际的名字打出来：

- 若打出 `names=` 后面是空的 → 来源 B，修法是主机侧不要为 null 材质发材质帧
  （或客机跳过空名字，保留默认材质）。
- 若打出具体名字 → 来源 A，要先查该 shader 为什么在客机取不到。

**两者修法不同，所以在拿到读数前不改产品逻辑。**
