# w31：背景修复生效，客机星空与弹幕颜色恢复

## 读数

| 指标 | w30（修复前） | **w31（修复后）** |
|---|---|---|
| `PAST-QUAD-DIAG local` | 1 | 1 |
| **`PAST-QUAD-DIAG disabled`** | **1** | **0** |
| 客机 combat 截图 | 浅白雾背景 | **深紫星空 + 星云** |

## 像素对比（w31 combat）

| 元素 | 主机 A | 客机 B |
|---|---|---|
| **星空背景** | 深紫 + 星云 | **深紫 + 星云** ✓ |
| 巨舰本体 | ✓ | ✓ |
| **敌方弹幕** | 白/橙圆形 | **白/橙圆形** ✓（w27 时是红色） |
| Boss 血条 | ✓ | ✓ |
| 玩家飞船 | ✓ | ✓ ×2 |
| P1/P2 血量数值 | `60.5/100`、`62/100` | `100/100`、`61.5/100` |
| **两道巨型激光** | ✓ | **✗** |

**背景和弹幕颜色两项差异同时消失了。**
弹幕颜色之前不同，很可能是因为它们在半透明白背景上被调色了；背景恢复后，
弹幕回到与主机相同的白/橙。

## 修复内容

`EtgMultiplayerPastScene.cs` 的「本地原件让位给远端复制品」循环跳过 key 含 `/Quad` 的条目：

```csharp
foreach (KeyValuePair<string, Renderer> entry in localPastSceneSources)
    if (entry.Value != null && entry.Key.IndexOf("/Quad", StringComparison.Ordinal) < 0)
        entry.Value.enabled = false;
```

一条循环的最小改动，没有新增结构。

## 为什么这是对的修法（不只是「让背景亮回来」）

`PilotPastController.Update()`（`decompiled/PilotPastController.cs:162-175`）每帧执行

```csharp
m_backgroundOffset += BackgroundScrollSpeed * BraveTime.DeltaTime;
material.SetFloat(m_scrollPositionXId, m_backgroundOffset.x);
material.SetFloat(m_scrollPositionYId, m_backgroundOffset.y);
```

**背景滚动是每端自己的时间积分。** 远端复制品拿到的是主机那一刻的 `_PositionX/_PositionY`，
与客机的时间轴无关。所以让客机显示本地原件不仅「能看见」，而且**才是正确的行为**。

而且 `Update()` 不检查 renderer 是否 enabled——客机关掉后它照样在累加偏移，
只是不画。也就是说修复前客机在**为一张看不见的背景持续计算**。

## 剩下的一项差异

**两道巨型激光**（`BossFinalRogueLaserGun`，w31 主机截图里那两根贯穿画面的黄色光柱）
客机没有。这是动态攻击，与背景无关，需要单独的读数。

## 边界

- w31 尚未跑完整个窗口，death/胜利页的客机呈现仍无读数。
- 「弹幕颜色恢复正常」是从**单帧截图**读出来的，没有逐帧比对。
- 激光缺失未归因。

## w31 完整窗口结果

```
窗口结果              PASS real play（752.03s）
客机 NRE              0（三处修复持续有效）
PAST-QUAD-DIAG local=1 disabled=0   全程稳定，Quad 保持可见
主机 PAST-QUAD-DIAG host=1→2        后期出现第二个 controller 实例
```

`host=2` 是过场后期才出现的（`11:45` 之后），对应第二个 `PilotPastController`；
客机 `local` 仍是 1。那一段是 credits/结局阶段，本章节没有它的截图，**未验**。

## 边界（更正）

上面写「w31 尚未跑完整个窗口」已不成立：窗口跑完了（752.03s，PASS）。
仍成立的是：death/胜利阶段的客机呈现没有截图读数；弹幕颜色是单帧读出。
