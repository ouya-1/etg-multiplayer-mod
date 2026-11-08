# w27：null-shader 修复在真实窗口生效，并拿到了缺失的 shader 名

## 决定性读数（候选 `9adf3678`，基线同 HEAD）

跑过 w25 崩溃点（`rx=130,628`）之后：

```
rx=133,066  views=18  ← 与 w25 崩溃时同条件
rx=138,832  views=27
```

| 指标 | w25 | w26 | **w27** |
|---|---|---|---|
| `GameObject.set_layer` NRE | 89,177 | 0 | **0** |
| `Material..ctor` NRE | 5 | 5 | **0** |
| `PastSceneCapture.ApplyMaterial` NRE | 37,495 | 13,273 | **0** |
| 总 `NullReferenceException` | 37,503 | 13,278 | **3** |

## 缺失的 shader 名

`PAST-SHADER-MISSING` 在 `10:42:47.461` 打出（正是 `views=18` 那次重建）：

```
PAST-SHADER-MISSING count=3
names=Standard | tk2d/LitCutoutVertexColor | Particles/Alpha Blended Premultiply
```

**三个都是通用 shader，不是特殊资源**：

- `Standard` —— Unity 内置
- `tk2d/LitCutoutVertexColor` —— tk2d 常用变体
- `Particles/Alpha Blended Premultiply` —— Unity 内置粒子

`Shader.Find(name)` 只能找到**已被加载**的 shader（`decompiled/ShaderCache.cs:13-21`
直接调 `Shader.Find`，不做别的回退）。这三个在客机当前场景里没有被任何材质引用，
于是取不到。

这解释了为什么 w25/w26 会崩、而 w27 在同一位置只是跳过：**主机与客机的
shader 加载集合不同**，而产品把「主机能拿到的 shader 名」直接当成了客机也能拿到。

## 修复的实际效果

- **不再崩**：两处 NRE 都归零，总异常从 37,503 降到 3（那 3 条是 `ApplyPastSceneCredits`，
  另一条独立路径，见下）。
- **代价**：这 3 个 shader 对应的材质槽位被跳过 —— 那些 view 在客机上**没有材质**。
  它们能不能看见、看起来什么样，**本次没有像素读数**。

## 这留下一个真实缺口（未修）

跳过空槽只是止血。客机仍然渲染不出那 3 类材质的东西。
更正确的做法是让客机在取不到 shader 时**回退到已加载的等价 shader**
（例如从当前场景已有材质里找一个同类），而不是留空槽。

但那需要先知道这 3 个 view 在画面上对应什么，**本轮没有这个读数**，所以不动。

## 仍未解决

- 那 3 条 `ApplyPastSceneCredits` NRE 已在 `d09a38c0` 修（`GameUIRoot.Instance`
  或 `.Manager` 未就绪时先返回），但**没有在后续窗口里复验过**。
- death 阶段的客机呈现仍无读数（夹具只在客机侧采 intro-start/intro-end/combat 三相位）。

## 完整窗口最终读数（`PASS real play`，752.74s）

| 指标 | w22 | w24 | w25 | w26 | **w27** |
|---|---|---|---|---|---|
| `GameObject.set_layer` NRE | 89,177+ | 89,177 | 0 | 0 | **0** |
| `Material..ctor` NRE | — | — | 5 | 5 | **0** |
| `PastSceneCapture.ApplyMaterial` NRE | 1,380 | 1,373 | 37,495 | 13,273 | **0** |
| 总 `NullReferenceException` | — | — | 37,503 | 13,278 | **3** |

客机末值 `rx=356,162 views=25`；`credits=1` 两端都有。

## 像素（w27 与 w25/w26 对照）

| 窗口 | 主机 A combat.png | 客机 B combat.png |
|---|---|---|
| w22（无任何修复） | 485,767 | **26,473** |
| w25（IsAlive 修复） | 465,737 | 338,411 |
| w26 | 490,849 | 307,454 |
| **w27（两处修复）** | 498,442 | **327,361** |

w27 客机画面实见：巨舰本体完整、敌方弹幕（红色）、玩家飞船、Boss 血条、
P1/P2 血量数值（`80.5/100`）、完整 UI。**与主机 A 相比仍是「浅白雾背景 vs 深紫星空」
和「弹幕颜色红 vs 白/橙」两项不同。**

弹幕本身在动（两端密度都高），说明弹幕同步通道在工作，颜色差异另需归因。
背景差异（`EndTimesNebulaController` / Pixelator fade 材质）也不在本轮修复范围。
