# w25 暴露的第二个既有缺陷：`ApplyMaterial` 拿到 null 材质后每帧失败

## 读数（w25 完整窗口结束值）

| 指标 | w22 | w24 | **w25（修复后）** |
|---|---|---|---|
| `GameObject.set_layer` NRE | 89,177+ | 89,177 | **0** |
| `PastSceneVisual.Apply` 总计 | — | 90,555 | 37,500 |
| ↳ `ApplyMaterial` NRE | 1,380 | 1,373 | **37,495** |
| `PastSceneVisual.Describe` NRE | 0 | 189 | **0**（诊断已删） |
| `PAST-VIEW-DIAG` | 0 | 1 | **0**（诊断已删） |

**`set_layer` 归零 = `IsAlive()` 重建生效，本轮修复目标达成。**

`Apply` 的 37,500 次里 37,495 次是 `ApplyMaterial`，另 5 次是
`Apply <0x005e7>`（重建瞬间的另一处）。**也就是说：修掉 `set_layer` 之后，
剩下的异常几乎全部来自同一个独立缺陷。**

`ApplyMaterial` 从 1,373 涨到 37,495 **不是新缺陷**——修复前 `set_layer`
（`Apply` 的第一行）先抛，绝大多数帧根本走不到 `:230` 的 `ApplyMaterial`，
把它遮蔽了。现在遮蔽物没了，真实规模才露出来。

## 异常频率是规整的

```
间隔中位数 14 行，最小 14，最大 37（窗口早期统计，最终 37,495 次）
按 5 万行分桶：3026 / 3565 / 3564 / 3563 / 3564 / 3564 / 2011
```

**全程均匀**，说明是固定数量的坏 view 在高频重试，不是偶发。

## 机制

`PastSceneVisual.Apply`（`EtgMultiplayerPastSceneVisual.cs:208-230`）：

```csharp
bool replace = materials.Length != frame.Materials.Length;
if (!replace)
    for (...) if (shaders[index] != frame.Materials[index].Shader) replace = true;
if (replace)
{
    foreach (Material material in materials) UnityEngine.Object.Destroy(material);
    materials = new Material[frame.Materials.Length];
    for (...)
        materials[index] = new Material(ShaderCache.Acquire(shaders[index]));   // ← :226
    renderer.sharedMaterials = materials;
}
for (...) PastSceneCapture.ApplyMaterial(materials[index], ...);                 // ← :230
```

`ShaderCache.Acquire`（`decompiled/ShaderCache.cs:13-21`）返回 `Shader.Find(name)`，
**找不到就返回 null**（它只做 `m_shaderCache.Add(shaderName, Shader.Find(shaderName))`，
不校验结果）。

`new Material(null)` 在 Unity 里会产出一个 shader 为 null 的材质对象（不抛异常），
随后 `ApplyMaterial` 第一行 `target.shaderKeywords = state.Keywords;` 抛 NRE。

而 `replace` 只在**数量或 shader 名变化**时为真，所以坏材质一旦建出来就
**永远不会被重建**——每一帧都走同一个坏对象，每帧都失败。

## 后果

`ApplyMaterial` 抛异常 ⇒ `:231` 之后的**顶点写入、`renderer.enabled = frame.Visible`
全部被跳过**。那个 view 从建立起来就没被正确填充过。

`TickPastScene` 里 `ApplyPastSceneView()` 排在 `IsClient` 分支第一行，
不受影响（w25 的 combat 截图 338 KB 证明主渲染路径是通的）。

## 为什么本轮没修

1. **它不是本轮修复引入的**（w22/w24 已有），只是被暴露。
2. 修法有多个方向，需要先确认「哪个 shader 找不到」以及「为什么找不到」：
   - 是换层后 Unity 卸载了未使用 shader、`Shader.Find` 暂时为 null？
   - 还是主机发的 shader 名在客机不存在（主机专属 shader 或资源差异）？
   这两种成因的修法完全不同，**在拿到 shader 名之前不该动**。
3. 按项目规则不为「理论上更稳」加防护。

## 下一步需要的读数

在 `:226` 之后记录 `shaders[index]` 与 `materials[index].shader == null` 的情况
（只在失败时打一次，避免刷屏），跑一个窗口即可定位是哪个 shader 名。

## 与 #619 第 3 项的关系

第 3 项是「真实双端正常 Past 全段表现和结局成立」。
本缺陷会让**部分** view 不可见（数量待定），属于该判据的一部分。
因此第 3 项不能因为「主体画面恢复了」就勾。
