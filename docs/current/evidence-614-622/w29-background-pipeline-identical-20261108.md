# w29 背景读数：渲染管线开关两端完全一致

## 读数（`PAST-BG-DIAG`，同窗口两端各第一条）

| 指标 | 主机 A | 客机 B |
|---|---|---|
| `DoRenderGBuffer` | 1 | 1 |
| `DoFinalNonFadedLayer` | 0 → 1 | 0 → 1 |
| `DoOcclusionLayer` | 1 | 1 |
| `AdditionalBGCamera` | 0（null） | 0（null） |
| `cameras` | 7 | 179 → **7** |
| `negDepthCameras` | 3 | 3 |
| `pixelator.fade` | 1.00 | 1.00 |
| `pixelator.FadeColor` | 黑 | 黑 |

**客机那 179 只是换层过程中的瞬时值**（旧场景相机还没销毁），后续每次都回到 7，
与主机一致。不是缺陷。

## 结论：背景差异不在渲染管线开关上

三项 `Pixelator` 开关、`AdditionalBGCamera`、相机数量、fade 状态，
**两端逐项相同**。所以「客机少开/多关了某个渲染层」这个假设**排除了**。

## 已排除的全部候选

| 候选 | 怎么排除的 |
|---|---|
| 星云系统 `EndTimesNebulaController` 不同步 | `BecomeActive()` 全代码库只有两个调用点，`PilotPastController` 一处都没有 |
| `localPastSceneSources` 每帧关掉背景 | 该表只登记 `RegisterPastSceneObject` 显式传入的对象（boss 身体、beam、death-effect 等），背景不在其中 |
| `TryRetainPastSceneTerminal` 关掉背景 | 它只作用于带 `PastSceneDeathTypes` 组件的 AIActor，且整 actor `SetActive(false)` |
| `TalkDoerLite` 禁用 | 只关对话组件 |
| Pixelator 渲染管线开关不同 | **w29 实测两端逐项相同**（上表） |
| `fade` / `FadeColor` 不同 | 两端都是 1.00 / 黑 |

## 仍然没有读数能区分的

- 客机场景里那块背景美术对象**到底存不存在**（没有按名字查场景对象）。
- 如果存在，它的 `renderer.enabled` / `material` 是否是主机那份。
- 客机那张截图里的「浅白雾」到底是**背景缺失后 Pixelator 的默认底色**，
  还是**背景存在但颜色被调成了白**。

## 下一步需要的读数

按名字在客机 Past 场景里枚举 renderer，记录 sortingLayer / sortingOrder / 位置 /
`enabled`，与主机比。这需要一个能列场景对象的读数——**本轮没有加**，
因为不确定应该列哪些名字（背景对象的名字还未知）。

**先要确认背景对象叫什么名字。** 可以从 `fs_pilot` 场景资源里读出来
（`tools/inspect_past_nebula_assets.py` 那个工具的同一套 UnityPy 手法可以复用）。

**在此之前不改产品代码。**
