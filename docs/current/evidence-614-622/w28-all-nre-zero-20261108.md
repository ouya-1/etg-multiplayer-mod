# w28：三处 NRE 全部归零（完整窗口 PASS）

## 最终读数

```
窗口结果              PASS real play（754.52s）
set_layer NRE         0
Material..ctor NRE    0
ApplyMaterial NRE     0
总 NullReferenceException  0
客机 PAST-SCENE       rx=355,205  views=25
PAST-SHADER-MISSING   count=3 names=Standard | tk2d/LitCutoutVertexColor | Particles/Alpha Blended Premultiply
views=18 出现         1 次（与 w25/w27 的触发条件相同）
```

## 四窗对照

| 窗口 | 候选 | `set_layer` | `Material..ctor` | `ApplyMaterial` | 总 NRE | 结果 |
|---|---|---|---|---|---|---|
| w25 | `991faa6a`（仅 IsAlive） | 0 | 5 | 37,495 | 37,503 | PASS |
| w26 | `8980d391`（+ 坏位置的诊断） | 0 | 5 | 13,273 | 13,278 | PASS |
| w27 | `79a5f1c2`（+ 空槽跳过） | 0 | 0 | 0 | 3 | PASS |
| **w28** | `92aed515`（+ credits 判空） | 0 | 0 | 0 | **0** | **PASS** |

w28 与 w27 跑的是同一夹具、同一场景，且都触发了 `views=18` 重建与三个 shader 缺失
（`PAST-SHADER-MISSING count=3`，名字完全相同）——**条件一致，唯一差别是 credits 判空**，
而那 3 条 NRE 正是 credits 的。

## 三处修复各自针对什么

1. **`IsAlive()` 重建**（`40931263`）—— 换层时 Unity 销毁 view，字典仍复用已销毁对象；
   `root.layer = ...` 每帧抛 NRE（w22/w24 各约 9 万次）。
2. **空 shader 槽位**（`9adf3678`）—— `Shader.Find` 取不到返回 null，
   `new Material(null)` 在赋值右侧抛 NRE，数组半填后 `replace` 永假、每帧用 null 槽。
3. **credits 判空**（`d09a38c0`）—— `GameUIRoot.Instance` / `.Manager` 在 credits 帧到达时
   可能还没建好。

## 仍未解决的（不是这三处）

- **背景**：客机浅白雾、主机深紫星空。星云系统（`EndTimesNebulaController` +
  独立相机 RenderTexture + `SlicedVolume`）**不在 PastScene 通道内**，
  `World` 帧只传一个 bool。这是从未实现过的通路。
- **弹幕颜色**：客机红、主机白/橙。未归因。
- **那 3 个 shader 对应的 view**：客机上没有材质，实见效果未验。
- **death 阶段客机呈现**：夹具只在客机侧采 intro-start/intro-end/combat 三相位，无读数。

## 这证明什么

三处 NRE 都是真实的、独立的产品缺陷，现在全部消除，且是在
**完全相同的原生条件下**（同夹具、同场景、同 `views=18` 重建、同三个缺失 shader）
从 37,503 次降到 0。

**不证明**客机画面已与主机一致——上面四项仍然存在。
