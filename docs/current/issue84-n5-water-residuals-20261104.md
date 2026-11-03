# #84 N5「水下/枪口/材质残留」补逐项复位读数（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「水下/枪口/材质残留都需实际结束」。

## 这一格原来缺什么

原来的判据只有一条复合布尔 `endCalled && endRestored`，而 `endRestored` 本身是把
四件事塞进一个 `&&`：

```csharp
CollideWithOthers && !IsGone && crawlObject != null && !crawlObject.activeSelf
```

两个问题：

1. 失败时只知道「没收回去」，不知道是哪一项。
2. **完全没看材质和 renderer**。`EndContinuousUpdate` 自己会
   `sprite.renderer.enabled = true`（`decompiled/MeduziUnderwaterBehavior.cs:207`），
   覆盖材质在 `requiresTransparency` 为真时才回退（`:201-206`）——
   这两项此前一条都没读。

## 改法

在 `EndContinuousUpdate()` 返回之后的同一帧，逐项取值：

| 项 | 来源 | 为什么要求它 |
|---|---|---|
| `crawlObject` 已隐藏 | `MeduziUnderwaterBehavior.cs:229/:405` | 爬行化身不许留在场上 |
| `sprite.renderer.enabled` | 同文件 `:207` | 本体必须重新可见 |
| `!IsGone` | `:212` | 不许还是「消失」态 |
| `CollideWithOthers` | `:213` | 碰撞必须回来 |
| `!usesOverrideMaterial` | `:201-206` | 有覆盖材质时必须回退 |

判据把五项分开判，失败时读数能直接指出是哪一项。
覆盖材质那一项按 `requiresTransparency` 门控：它为 `false` 时原作的回退分支本来就不执行，
要求「没有覆盖材质」是恒真，所以只在为真时作为必要条件。

## 实测

窗口 `native84n5s-20261104-045503`（候选 `local/issue4-20261104-023516648-1478f5f1`）：

```
A restoreFrame = 3355（与 GORGUN-CRAWL finished frame=3355 同帧）
  restoredCrawlHidden=True  restoredRendererOn=True  restoredNotGone=True
  restoredCollides=True     restoredNoOverride=True
  requiresTransparency=False   transparencySeen=False
```

两端 `status=PASS`；`analyze_gorgun.py` 复算 `PASS_OFFLINE 37 checks / 0 failed / 0 incomplete`。

（顺带修了一个读数缺口：`requiresTransparency` 此前只在判据文字里出现，
从未写进收据 —— 上一版收据里读到的是 `None`，看起来像「没读」，实际是「没发布」。
本轮补进 `crawl` 段。）

## 边界

- 这一格实际覆盖的是**水下段的三样残留**：crawl 化身、本体 renderer、材质/碰撞/IsGone。
- **「枪口」不在本夹具里**：本夹具不驱动 `SpinAttackBehavior`，所以 `spin_vfx`
  池对象不产生。枪口残留由 N2 那一格的既有结论负责
  （原生 `spin_vfx` 播放/停止、实际池对象 1/3→0，用户确认无残留），
  本文件不重复也不替代它。
- 判据是「同一帧复位」，不是「之后若干秒都不再出现残留」。后者需要跨帧观察，
  本窗口没做，也不拿它当已验。
- 夹具改动，**产品源码一行未动**。

## 整格为什么不勾（2026-11-04 修正）

这条判据写完后我先勾了整格，随后**撤回**（18/34 → 17/34）。理由：

- 这一格的字面要求是「水下/**枪口**/材质残留都需实际结束」。枪口那一样本夹具
  结构上产生不了，不满足「都需」。
- 材质那半：`usesOverrideMaterial` 只在 `requiresTransparency` 为真时才作必要条件，
  而 Meduzi 三个变体在 prefab 里都是 `false`，所以在**这具** prefab 上那条子句恒真，
  不构成证据。
- 水下残留本身（crawl 化身、renderer、IsGone、碰撞、同一帧复位）确实测到了，
  这半留作读数，不冒充整格。

`requiresTransparency=False` 是**实测值**而不是字段默认值：赋值点在
`BossPresentationGorgunSampleCrawl` 的 `crawlObject.activeSelf` 分支里，
而同窗口 `activeSeen=True / activeFrames=339` 证明那个分支确实跑过。
