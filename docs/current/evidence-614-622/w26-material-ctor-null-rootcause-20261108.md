# w26：第二个缺陷完整复现，并证伪了第一版诊断

## 读数（w26，候选基线 `80d09189`，含 `IsAlive` 修复 + 第一版 shader 诊断）

```
set_layer NRE           0          ← 上一个修复持续有效
Material..ctor NRE      5          ← Internal_CreateWithShader
ApplyMaterial NRE       13,273     ← 半填数组的后果
PAST-SHADER-MISSING     0          ← 诊断一次都没打出来
```

对照 w25（同基线族）：`set_layer` 0、`Material..ctor` 5、`ApplyMaterial` 37,495。
**两窗形态完全相同**，`5` 这个数字都对得上。

## 崩溃序列（w25 日志，w26 同形）

```
NullReferenceException
  at (wrapper managed-to-native) UnityEngine.Material.Internal_CreateWithShader
  at UnityEngine.Material..ctor (UnityEngine.Shader)
  at EtgMultiplayer.PastSceneVisual.Apply (Frame) <0x005e7>     ← 建材质这一句
```

紧接着（同一窗口，从第 7517 行起）：

```
NullReferenceException
  at EtgMultiplayer.PastSceneCapture.ApplyMaterial (Material, MaterialState, Func)
  at EtgMultiplayer.PastSceneVisual.Apply (Frame) <0x0069c>     ← 用材质这一句
```

## 完整机制

`EtgMultiplayerPastSceneVisual.cs:239`（修复前）：

```csharp
materials[index] = new Material(ShaderCache.Acquire(shaders[index]));
```

`ShaderCache.Acquire` 是 `Shader.Find(name)`（`decompiled/ShaderCache.cs:13-21`），
客机没有该 shader 时返回 **null**；`new Material(null)` 在
`Internal_CreateWithShader` 里抛 NRE。

**抛出点在赋值语句的右侧**，所以 `materials[index]` 保持 null，
而且后面的条目全部没填 —— **数组停在半填状态**。

下一帧进来时：

```csharp
bool replace = materials.Length != frame.Materials.Length;        // 长度已相等 → false
if (!replace) for (...) if (shaders[index] != ...) replace = true; // shaders 也半填，多数相等
```

`replace` 不再为真 ⇒ 永不重建 ⇒ 每一帧都拿 null 槽位调 `ApplyMaterial` ⇒
`target.shaderKeywords = ...` 抛 NRE。**这就是 37,495 / 13,273 次的来源。**

## 第一版诊断为什么一次都没打出来

我上一轮加的诊断是：

```csharp
materials[index] = new Material(ShaderCache.Acquire(shaders[index]));
if (materials[index].shader == null) missingShaders.Add(shaders[index]);   // ← 永远到不了
```

**写在赋值语句之后。** 赋值本身抛异常时，这一行永远执行不到，
所以 w26 崩了 5 次、`PAST-SHADER-MISSING` 却是 0。

这条是我自己的 bug，不是产品的。已在 `9adf3678` 修：
先 `Acquire` 到局部变量、判断、再建材质。

## 修复（`9adf3678`）

- 取不到 shader 时**留空槽**，不建坏材质；
- `ApplyMaterial` 前跳过空槽。

这是让**已实测发生**的崩溃路径不再崩，不是新加的防御结构。

## 测试

测试桩的 `Material(Shader)` 原来允许 null（与真实 Unity 不符），
**正是它让这条路径一直测不出来**。改为照 `Internal_CreateWithShader` 抛异常后，
旧代码立即在第 22 项失败。

新增一条：取不到 shader 后连续两帧仍能正常走完。
反向对照：回退修复后第 22 项立刻 `Internal_CreateWithShader` 失败。
`PastSceneVisualTests PASS 26`。

## 仍未知的

**是哪个 shader 取不到，还没有读数。** 修好诊断顺序后跑 w27 才能打出来。
但这不影响本次修复的正确性——无论缺的是哪个，行为都是「跳过该槽、不崩」。
