# w32：客机巨型激光「可见但画面为空」

## 决定性读数（同一秒，12:25:41）

**主机**（`PAST-BEAM-DIAG host`）：

```
12:25:41.510 host sources=23 rogue=
  rogue-gun/special beam cannon left[0]//=1
  rogue-gun/special beam cannon right[0]//=1
  rogue-beam/87/=1
  rogue-beam/85/=1
```

**客机**（`PAST-BEAM-DIAG client`）：

```
12:25:41.519 client views=22 rogue=
  [50]rogue-gun/special beam cannon left[0]//  =on:1:v1:m1/0:p(53, 45, 47)
  [51]rogue-gun/special beam cannon right[0]// =on:1:v1:m1/0:p(65, 45, 47)
  [86]rogue-beam/85/=on:1:v1:m1/0:p(53, 43, 42)
  [88]rogue-beam/87/=on:1:v1:m1/0:p(65, 43, 42)
```

字段含义：`on`=renderer.enabled、`v`=enabled 且 activeInHierarchy、
`m 槽数/空槽数`、`p`=世界位置（取整）。

**客机两道 beam：renderer 开着、层级激活、材质槽 1 个且非空、位置正确。**
但 12:25:41.458 的主机截图里那两根贯穿画面的黄色光柱，客机截图（12:25:43.063）
里没有。

## 这排除了什么

| 候选 | 排除依据 |
|---|---|
| 主机没发 | `sources=23` 里明确有 `rogue-beam/85`、`rogue-beam/87` |
| 客机没建 | `views=22` 里明确有 `[86]`、`[88]`，Source 就是那两条 |
| 客机把 view 关了 | `on:1:v1` |
| 客机没有材质 | `m1/0`（满槽、零缺失） |
| 位置算错 | `p(53,43,42)` 与主机的炮口位置吻合 |

**剩下唯一可能：收到的网格几何本身是空的（或退化）。**

## 为什么这是新结论

w31 时我把 `sources`/`views` 的差值当成判据，得出「beam 没进通道」——
**那是错的**。那个 ±2 的振荡在开打前就存在（是别的对象），
和 beam 无关。按名字列的读数才是有效判据。

w32 之前的所有推论（「没发」「发了没建」「建了不可见」）现在全部被证伪。

## 几何为空的可能原因（待 w33 读数）

`PastSceneCapture.ReadRenderer`（`src/EtgMultiplayerPastSceneVisual.cs:41-123`）
读的是 `filter.sharedMesh`：

```csharp
MeshFilter filter = renderer.GetComponent<MeshFilter>();
Mesh mesh = filter != null ? filter.sharedMesh : null;
if (mesh == null) return null;
Vector3[] vertices = mesh.vertices;
```

`tk2dTiledSprite` 的 `Awake()`（`decompiled/tk2dTiledSprite.cs:94-99`）是
`mesh = new Mesh(); GetComponent<MeshFilter>().mesh = mesh;`，
之后 `UpdateGeometryImpl()`（`:220,235`）往同一个 `mesh` 写顶点。

`BasicBeamController` 的 `m_beamSprite` 是 `tk2dTiledSprite`，
它的可见长度由 `m_beamSprite.dimensions` 决定，而 `dimensions` 由
`SetTiledSpriteGeom`（`decompiled/BasicBeamController.cs:2305+`）按
`base.Direction` 和 bone 位置现算。

**待读：** 两端各自的 `vertexCount` / `triangles[0].Length`。
如果主机是 `(N, M)` 而客机是 `(0, 0)`，就确认是几何没传过去；
如果两边都是 0，说明这个 mesh 本来就不靠 MeshFilter 出图。

## 完整窗口结果

```
窗口结果            PASS real play（1163.26s）
候选               2d8ef214
客机 NRE           0（延续 w28 的三处修复）
主机最终           sources=26
客机最终           views=25    ← 差 1 是 Quad（背景板客机保留本地那份）
PAST-BEAM-DIAG     主机/客机各 12 次出现 rogue-beam，窗口逐次对齐
```

**beam 出现窗口两端完全对齐**（各 12 次），说明通道、登记、视图创建
三步都正常。缺的只在最后一步：画出来的几何。

## 附带的第二个差异（独立缺陷，已另文）

客机 combat 截图里多出左右两块 `Salvage` 残骸方块，主机没有。
见 `w32-client-extra-salvage-20261108.md`。

## 边界

- 本轮只跑了 w32 一个窗口；几何读数要 w33。
- 「客机画面没有激光」是从**单帧截图**读出的，没有逐帧。
- 方块舱体差异已归因（`Salvage`），但未修。

