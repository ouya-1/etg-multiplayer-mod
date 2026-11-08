# w32 第二处差异：客机多出 `Salvage` 残骸方块（**归因已证伪**）

> **⚠ 归因已被 w34 证伪，以 `w34-salvage-attribution-refuted-20261108.md` 为准。**
>
> w34 的 `PAST-QUAD-DIAG names=` 显示客机 `localPastSceneSources` 里
> `FloatingCrap/Salvage (1)..(5)` **全部 `enabled=0`**——它们早就被
> `TickPastScene` 的让位循环关掉了。本文下面「本地原件没被关」的整套推理不成立。
> 保留原文不改写，仅作历史记录。

## 现象

w32 combat 截图（同一时刻两端）：

- **主机**：巨舰下方左右两侧是空的。
- **客机**：左右两侧各有一块深色方形舱体（约 x=300-400 / x=560-660，y=160-280）。

## 对象是谁

`finalscenario_pilot` bundle 直读（`tools/inspect_finalscenario_renderers.py`），
32 个 renderer 里有 **6 个 `Salvage` / `Salvage (1..5)`**。

`Salvage` 是 `PilotPastController.FloatingCrap` 的子物体
（`CollectPastSceneController` 的 `PilotPastController` 字段名单里有 `"FloatingCrap"`，
`src/EtgMultiplayerPastScene.cs:280`）。

## 主机为什么看不见

`PilotPastController.Start()` 在完整开场分支末尾调用
`ToggleFriendAndJunk(state: false)`（`decompiled/PilotPastController.cs:157`），
`HandleFriendAndJunkToggle`（`:181-222`）在 `state == false` 时把
`crapSprites` 全部 `renderer.enabled = false`（`:218-221`）。

**主机是通过协程把它们关掉的，不是销毁。**

## 客机为什么看得见

客机的 `PilotPastController` 被 `PastSceneStartPrefix` 整体接管、
`Start` 的完整开场协程被跳过（`RegisterPastSceneController` 里
`StopAllCoroutines()`，`src/EtgMultiplayerPastScene.cs:261`），
所以 `ToggleFriendAndJunk(false)` **从未在客机执行**，`Salvage` 保持 prefab 的
`enabled=true`。

而 `localPastSceneSources` 的「本地原件让位」循环只关掉**登记过**的 renderer，
`FloatingCrap` 的 `Salvage` 子物体虽然被 `RegisterPastSceneObject` 登记
（`RegisterPastSceneValue` → `GetComponentsInChildren<Renderer>`），
但 `PastSceneVisual` 的远端复制品用的是 `frame.Visible`
（`renderer.enabled && gameObject.activeInHierarchy`）——主机那边 `enabled=false`，
所以远端复制品也是隐藏的。

**结果：客机本地原件没被关（协程没跑），远端复制品被正确隐藏 ⇒ 客机看得见。**
两个来源叠加，多出来的就是它。

## 配对口径

两张截图相隔约 1.5 秒（w32 主机 12:25:41 / 客机 12:25:43；w33 主机 12:45:43.893 /
客机 12:45:45.464）。**这个跨度对本条成立**，与激光那条不同：

- `Salvage` 的可见性是**静态**的：`ToggleFriendAndJunk` 只在两处被调用
  （`PilotPastController.cs:157` 开场结尾关、`:287` 击杀后开），
  在整段战斗期**不会变**。两端各自全程稳定。
- 两个独立窗口（w32、w33）都复现同一现象，且都已用静态调用图确认
  `:157` 在客机从不执行。

所以这是 **WINDOW(Δt≈1.5s)** 配对，且该跨度内属性确实不会变。

## 归因为什么没站住

上面那套「本地原件没被关 + 远端复制品被隐藏」的推理有一个未验证的前提：
**`Salvage` 的 renderer 真的在客机的 `localPastSceneSources` 里。**

w33 实测客机 `PAST-QUAD-DIAG local=1 disabled=0 tracked=17`，
而主机同期 `sources=26`。**客机只登记了 17 个本地条目，主机有 26 个 source。**
两边的登记集合本来就不一样，不能假定 `Salvage` 在客机的表里。

而且 `RegisterPastSceneObject` 有一个过滤条件
（`src/EtgMultiplayerPastScene.cs:329`）：

```csharp
if (renderer == null || renderer.GetComponent<ParticleSystem>() == null
    && renderer.GetComponent<MeshFilter>() == null) continue;
```

只收带 `ParticleSystem` 或 `MeshFilter` 的 renderer。`Salvage` 是 MeshRenderer，
理论上该被收进来——但**没有读数证明它确实进了表**。

## 目前能确认的与不能确认的

| 结论 | 状态 |
|---|---|
| 客机 combat 截图里左右各有一块深色舱体，主机同一时刻没有 | **已观察**（w32、w33 两窗复现） |
| 那两块是 bundle 里的 `Salvage`/`Salvage (1..5)` | **推断**（外形、位置、数量吻合，未直接验证） |
| 主机用 `ToggleFriendAndJunk(false)` 关掉了它们 | **已确认**（静态调用图 + 两处仅有的调用点） |
| 客机因为跳过 `Start` 协程所以没关 | **推断，未证实**（需要读客机 `localPastSceneSources` 里有没有 `Salvage`） |
| 客机远端复制品被隐藏 | **推断**（`frame.Visible` 来自主机的 `renderer.enabled=false`） |

**真正的缺口是：没有一条按名字列出客机 `localPastSceneSources` 内容的读数。**
现有的 `PAST-QUAD-DIAG` 只数了含 `/Quad` 的条目和总数。

## 与激光那条的关系

**两条独立缺陷，同一个根因家族**：客机跳过原生 `Start` 协程后，
协程里**除渲染状态之外**的副作用没人补。这条是可见性不同步
（激光那条的「缺失」主张已被撤回，见 `beam-missing-not-confirmed-20261108.md`）。

## 未做

- 没有改产品代码。要不要把客机本地的 `FloatingCrap` 也关掉，
  需要先确认它在正常流程里是否**该**一直不可见（电影后期 `ToggleFriendAndJunk(true)`
  会重新打开），本轮没有 w33 之外的读数支撑，不改。
- 没有逐帧比对，只是单帧截图 + 静态归因。
