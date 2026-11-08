# w33：几何不是空的——「几何为空」假设被证伪

## 决定性读数（12:43:23，同一秒两端）

**主机**：

```
host sources=23 calls=8280 beamNonNull=540
  rogue-gun/special beam cannon left[0]//  =1:g4/6
  rogue-gun/special beam cannon right[0]// =1:g4/6
  rogue-beam/71/ =1:g100/102
  rogue-beam/69/ =1:g100/102
```

**客机**：

```
client views=22
  [50]rogue-gun/...left[0]//  =on:1:v1:m1/0:g4/6:p(53,45,47)
  [51]rogue-gun/...right[0]// =on:1:v1:m1/0:g4/6:p(64,45,47)
  [70]rogue-beam/69/ =on:1:v1:m1/0:g100/102:p(51,44,43)
  [72]rogue-beam/71/ =on:1:v1:m1/0:g100/102:p(66,43,43)
```

## 逐项对照：**全部相同**

| 项 | 主机 | 客机 |
|---|---|---|
| 炮本体顶点/索引 | `g4/6` | `g4/6` |
| **光束顶点/索引** | **`g100/102`** | **`g100/102`** |
| 光束 renderer.enabled | `1` | `on:1` |
| 层级激活 | — | `v:1` |
| 材质槽 | — | `m1/0`（满槽、零缺失） |
| 位置 | — | `p(51,44,43)` / `p(66,43,43)`，与炮口吻合 |

**w32 得出的「几何为空」是错的。** 顶点数 100、索引 102，与主机逐字节同量。

## 这排除了什么

现在可以确认「数据侧全部正确」：

| 环节 | 状态 |
|---|---|
| 主机登记 | ✓ `sources` 里有 `rogue-beam/69`、`rogue-beam/71` |
| 传输 | ✓ 客机 `rx` 持续增长，`views=22` |
| 视图创建 | ✓ `[70]`、`[72]` 存在 |
| 几何 | ✓ `g100/102` 与主机一致 |
| 可见性 | ✓ `on:1:v1` |
| 材质 | ✓ `m1/0` |
| 位置 | ✓ 与炮口吻合 |

**客机拿到了一份和主机完全一样的数据，却没有画出来。**

## 剩下的唯一方向：渲染层

数据完全一致时画面却没有，只剩三类可能：

1. **`sortingLayerID` / `sortingOrder`**：`ReadRenderer` 读
   `renderer.sortingLayerID`（哈希）与 `sortingOrder`，
   `Apply` 写回 `renderer.sortingLayerID`。若两个 build 的 sorting layer
   表不同，哈希会指向不存在的层，物体被剔除。
2. **`layer`（`root.layer = frame.Layer`）**：`BasicBeamController` 在
   `:553` 显式设 `m_beamSprite.renderer.sortingLayerName = "Player"`，
   而 `Apply` 用的是 `frame.Layer`（GameObject layer，0-31）。
   两者不是一回事：sorting layer 与 physics layer 各有一套索引。
   客机把 GameObject 放到主机的 layer 数值上，**若该 layer 在客机相机
   culling mask 之外，就整体不渲染**。
3. **材质本身不渲染**：shader 取到了但关键字/属性不对。

## 与炮本体一起看

主机的炮本体 `g4/6` 是**可见的**（主机截图里巨舰下沿有炮口），
客机的炮本体 `on:0`（**不可见**，因为 `frame.Visible` 读的是主机侧的
`renderer.enabled`，主机在非开火时确实关了它们）。

所以不能从炮本体推断激光的渲染层，需要单独读。

## 下一步（w34）

`Describe()` 与主机侧读数都已加上 `:L<layer>:<sortingLayerID>:<sortingOrder>`。
跑一个窗口，在同一秒对照两端的这三个数。

**在此之前不改产品代码。**

## 完整窗口结果

```
窗口结果            PASS real play（主机 753.34s / 客机 1162.03s）
候选               91ee997e
客机 NRE           0
主机最终           sources=26
客机最终           views=25        ← 差 1 是 Quad
beam 出现窗口       主机 11 次（每约 25–30 秒一次，每次约 5 秒）
```

## beam 是间歇性的

w33 的 11 次 `rogue-beam` 窗口：

```
12:43:23 / 12:43:28 / 12:43:53 / 12:43:58 / 12:44:23 / 12:44:28
12:44:48 / 12:44:53 / 12:45:13 / 12:45:18 / 12:45:48
```

**规律的 25–30 秒开火周期，每次持续约 5 秒。**

本窗口的 combat 截图拍在 `12:45:43`——正好落在 `12:45:18` 结束与
`12:45:48` 开始之间，**两端都没有激光**（已核对主机读数）。
所以那张截图不能用作任何一方的证据。

## 边界

- `L`（layer / sortingLayer / sortingOrder）读数已加进代码，w33 用的旧候选没有，要 w34。
- 「客机画面没有激光」仍是单帧截图结论。
- w32 的「几何为空」推断已在此更正，旧文档保留原文不改写。
