# #623 第 1 项「不影响可见像素」判定已被推翻（2026-11-08）

## 结论先行

2026-11-08 白天，我据一条静态链把 #623 第 1 项登记为 **N/A（该 material alpha 不影响可见像素）**，
并在票面勾了该项（2/3）。本轮独立静态核验与 bundle 直读**都推翻了这条链**，因此该勾选已撤回，
票面回到 **1/3**，第 1 项恢复为未验。

被推翻的是**推理**，不是产品。#623 的产品候选（PR649 / 协议213）本身未改。

## 原链错在哪

原文第 3、4 步：

> 3. `tk2dSprite.UpdateMaterial()` 在 `NONE` 时把材质换回**共享 atlas 材质**。
> 4. `FadeBodyCR` 写的是 `renderer.material.SetColor(...)`，拿到的是步骤 3 那条共享材质路径上的实例。

问题在把 `Renderer.material` 当成 `sharedMaterial`。Unity 的 `material` **getter** 是从共享资源
实例化一份 per-renderer 克隆并把它设为该 renderer 实际使用的材质；**那份克隆才是被绘制的材质**。
所以 `tk2dSprite.cs:326-328` 那次赋值不是「让后续 SetColor 落到共享资产上」，
恰恰是「让后续第一次 `renderer.material` 读到一份活的、带同一 shader 与属性的实例」。

仓库里就有同款反例：`HealthHaver.cs:1143-1145`（受击闪白）与 `PlayerOrbital.cs:239-248`
都用 `renderer.material.SetColor("_OverrideColor", …)` 做**可见**着色，且都没有
`usesOverrideMaterial` 前置。`AIActor.cs:3091` 读 `GetColor("_OverrideColor").a > 0f` 判「override 生效」，
说明 alpha 正是该通道的开关量，与 `FadeBodyCR` 的 0→1 白色 lerp 吻合。

## bundle 直读：该材质的关键字变体**确实消费** `_OverrideColor`

新工具 `tools/inspect_roardummy_override.py`（只读、可重跑、`--json`）：

- RoarDummy 上 `dragun_gold_death_body_001`（`CAB-42ab63df…`，collection pathId 7524773646520232135）
  用的材质是 **`lit cutout perp`**（pathId 1692733735613541613），shader **`Brave/LitCutoutUber`**。
- 该材质关键字：**`BRIGHTNESS_CLAMP_ON EMISSIVE_ON PALETTE_OFF TINTING_ON`**。
- shader 属性表含 `_OverrideColor`，默认值 **(1,1,1,0)**（alpha 0 = 不着色）。
- 在该材质的关键字组合下，`LitCutoutUber` 的 **glcore** 子程序读 `_OverrideColor`：
  `u_xlat2.xyz = vec3(u_xlat12) * _OverrideColor.xyz + (-u_xlat1.xyz);`
  `u_xlat1.xyw = _OverrideColor.www * u_xlat2.yzx + u_xlat1.yzx;`
  —— 即 `rgb = lerp(base, _OverrideColor.rgb, _OverrideColor.a)`。
- 对照：**`TINTING_OFF` 的 528 个变体里 `_OverrideColor` 出现 0 次**；`TINTING_ON` 的 176 个里 64 个出现。
  `TINTING_ON` 就是这条通道的开关，而这个材质是 ON。

**证据口径**：UnityPy 把 d3d11 子程序导成占位串
`// shader disassembly not supported on DXBC`，所以直接的反汇编证据来自 **glcore** 子程序。
glcore 与 d3d11 由同一份 HLSL、同一组关键字编译而来，因此「glcore 在该变体里读 `_OverrideColor`」
可以支撑「该变体在 HLSL 里就有这一步」，但**不等于**逐字节看过 D3D11 的 DXBC。

## FadeBodyCR 期间 `spriteId` 会不会把材质冲掉

`death_body_head_explode` 22 帧 / 6 fps。`FadeBodyCR` 在 `Play` 之后 1.67+0.66=2.33 s 起、长 1.33 s，
落在第 13..21 帧（工具 `fadeWindowFrames`）。该窗口内 `spriteId` 只变一次（453→454，发生在淡入起点），
此后 8 帧恒定 454，正好覆盖余下淡入。

`tk2dSprite.spriteId` setter 只在 id 真变时调 `UpdateMaterial()`，而协程里 `yield return null`
在 `Update` 之后、渲染之前恢复，所以即使某帧被 `UpdateMaterial()` 换回共享实例，
该帧的 `SetColor` 仍写在渲染之前、仍生效。

## 仍然未验的

- **真实双端像素**：本票第 1 项要的是「真实双端证明该 material alpha 是否影响可见像素」。
  现在只是把「不影响」这条**否证掉**，静态证据方向指向「影响」；
  把「影响」写成验收仍需原生双端死亡末段像素窗，属第 3 项同批工作。
- 因此第 3 项（适用修复的真实双端死亡末段与退休）也不因本次更正而推进。

## 复核方式

```
python -I -B -X utf8 tools/inspect_roardummy_override.py --json <out.json>
```

退出码 1 表示「该材质变体不消费 `_OverrideColor`」。只读游戏资源，不启动游戏、不改资源、不部署。
