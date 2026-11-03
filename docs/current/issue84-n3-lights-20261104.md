# #84 N3「灯光/屏幕」按水下段逐帧判为不适用（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N3 行「灯光/屏幕适用性与精确绑定待核」。

## 为什么不能直接沿用 N4 的静态结论

N4 那一格证明了「这具 boss 死亡时没有灯光/震屏/淡出」，但那是**死亡时刻**的判据。
这一格问的是**转阶段期间**，而且原来的依据只有静态检索（12 个 Meduzi 行为文件
对 `Light`/`Shake`/`Fade`/`PostProcess` 零命中）。静态检索看不出：
组件可能是 prefab 挂的（源码里不出现），也可能在运行时才被加上。

所以我按 N4 修正后的同一条口径，把灯光读数改成**逐帧**。

## 改法

在 `BossPresentationGorgunSampleCrawl` 里每帧数这具 boss 身上的
`AdditionalBraveLight`（本作真正的灯组件，不是 `UnityEngine.Light`——
对照 `decompiled/BulletKingDeathController.cs:64-73` 的 boss 死亡灯用法），
记峰值 `maxLights` 与采样帧数 `lightFrames`。

判据：`lightFrames > 0 && maxLights == 0`。
两个条件缺一不可——只判 `maxLights == 0` 会在「一帧都没采」时也算通过。

## 实测

窗口 `native84n3m-20261104-050427`（候选 `local/issue4-20261104-023516648-1478f5f1`）：

```
A lightFrames = 469   maxLights = 0   activeFrames = 338
A statesSeen  = Disappear, Gone, Reappear, None
```

`lightFrames(469) > activeFrames(338)`：采样覆盖了 crawl 阶段的**全部帧**，
不只是 crawl 精灵可见的那 338 帧——所以 Disappear / Gone / Reappear 三段都被覆盖。
两端 `status=PASS`，`analyze_gorgun.py` 复算 `PASS_OFFLINE 38 checks / 0 failed / 0 incomplete`。

## 边界

- 这条证据的强度是「这具 boss 的层级上，水下那段逐帧没有 `AdditionalBraveLight`」。
  它**不能**证明房间级灯光 / 后处理 / 屏幕特效不存在——那些属于 N5 的
  「环境/灯光/后处理复原」格，不在这里冒充。
- 阴影淡入淡出（`ShadowSupport.Fade`）是**精灵阴影**不是屏幕效果，
  由既有 shadow-alpha 判据覆盖（`MeduziUnderwaterBehavior.cs:12,154,180,220,415`），
  不并进这一格。
- 夹具改动，**产品源码一行未动**。

## 一次被打断的运行

`native84n3l` 判据本身通过，但分析器判 `INVALID`：石化项 `UNOBSERVED`、
`landingCleared=False`、伤害源 `#GOOP`。那是票面已登记的夹具缺陷
（玩家被放进 Goop ⇒ 持续环境伤害重置无敌期），与本次改动无关；重跑取干净窗口。
