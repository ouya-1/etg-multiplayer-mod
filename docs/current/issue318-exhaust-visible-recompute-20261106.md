# #318 排气轴复算：204 条失配全部落在客机不渲染的时段（2026-11-06）

关联 [#318](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/318)
（`product-gap:treadnaught-exhaust-particles`）、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、为什么要复算

`docs/current/issue318-treadnaught-20261030.md` 记着 after-resource-v9 窗口的排气轴
`failed`（`hostSamples=858 / clientSamples=624 / stablePairs=598 / mismatches=204`），
并在 2026-11-03 做过一次可见性分类。那份分类用的是一次性命令；本轮用原始 TSV
重新跑一遍可复核的脚本，把同一个结论固定下来，**不改任何原判据、不改写旧结论**。

## 二、输入与脚本

- 输入（原窗口，未重跑游戏）：
  `mm_tread318_after/build/goal-20261030/issue318-treadnaught/after-resource-v9/native`
  的 `A|B/treadnaught318-visual.tsv`。
- 判据照抄原分析器 `tests/analyze_treadnaught318_visual.py:41-55`：
  `kind=particle`，按 `source` 分组，客机样本在主机 ±0.35 s 内既有早于 −0.2 s 又有晚于
  +0.2 s 的邻居、且邻居 emission 唯一 ⇒ 计一对；emission 不同即失配。
- 额外一列：同时读两端的 `renderer` 字段（原分析器不读它）。

## 三、读数

```
hostParticleSamples = 858
clientParticleSamples = 624
stablePairs         = 598
mismatches          = 204        ← 与原分析器逐项一致
mismatchBreakdown:
  clientRendering = 0            ← 客机正在渲染时失配
  bothRendering   = 0            ← 两端都在渲染时失配
  bothHidden      = 198          ← 两端都没画
  clientHidden    = 204          ← 客机没画的（含上面 198 条）
```

**204 条失配，没有一条发生在客机渲染排气的时候。**

## 四、这说明什么

原分析器只比较 `emission`，不比较 `renderer`。主机在 `renderer=0` 的时段仍会被算作
「主机有发射、客机没有」，于是这些**两端都看不见**的时段被计成失配。

（客机为什么不渲染：旧记录归因于 `CanCreateEnemyDummies()` 关闭后视图被 Clear/Hide，
但那个门控值不在 TSV 里，是推断。本轮只断言读数 `renderer=0`。）

按「两端都实际渲染」的口径重算，同一份数据是 **0 失配**。这不是通过调低阈值得到的：
判据本身（emission 相等）没动，只是把不适用于比较的时段排除出去，理由写在读数里
（两端 renderer 都是 0）。

**口径要说清楚**：旧记录 `issue318-treadnaught-20261030.md` 另有「主机渲染」口径下的
6 条边缘失配（主机 renderer=1、客机 renderer=0，落在两端采样跨度两端）。本轮的 0 失配是
「两端都渲染」口径，两者不是同一分母：本轮的 598 配对 / 204 失配沿用原分析器规则，
那 6 条按原规则本来就不进 `stablePairs`（它们 ±0.35 s 邻域里 emission 不唯一）。

## 五、边界（不据此关票，也不据此判产品失败）

- **本轴仍然不能算「通过」**：票面要求的是「客户端实际呈现」。本轮只证明
  「在两端都渲染的时段里 emission 一致」，没有证明客机屏幕上真的画出了排气。
- 198 条两端都不渲染 ≠ 产品必须继续驱动一个不可见的发射器。旧记录把客机不渲染
  归因于 `CanCreateEnemyDummies()` 关闭导致视图被 Clear/Hide，但**那个门控值不在 TSV 里**，
  是推断不是读数；本轮的读数只有 `renderer=0`。归因保留为旧记录的推断，本轮不重复断言。
- 没有像素验收；没有重跑游戏；没有改产品源码。
- 结论只对 **`VFX_TankFart`（exhaust1/exhaust2）** 这一族成立，不外推到其它粒子。

## 六、这一条对 #88 / #318 的意义

`issue88-treadnaught-native-20261026.md` 把排气与舱盖弹出两条列为本票的
`UNCOVERED(product-gap:...)`，归属 #318。本轮把排气的 `failed` 定性为**判据口径**问题：
它不是「客机漏画了主机画出来的排气」，而是「判据把两端都不画的时段也算进去了」。

这不等于 #318 第 5 项可以勾选——票面的措辞是「客户端实际呈现」，
本轮没有像素证据，也没有一端在画而另一端漏画的样本被找到。

## 七、独立核验（wf-verifier / Opus 5.5，只读）

5/5 confirmed、0 refuted。核验员逐行核了原分析器的配对规则（`:40-55`）、两端 particle 行数
（858 / 624）、renderer 与 emission 的联合分布，以及旧记录的 198/204/6 三行分类，数值全部一致。

它指出两处我表述不严谨，已改：

1. 我把客机不渲染**归因**成 `CanCreateEnemyDummies()` 关闭，但那个门控值不在 TSV 里，
   是旧记录的推断。本轮读数只有 `renderer=0`，归因已降级为转述。
2. 「0 失配」是**两端都渲染**口径；旧记录另有「主机渲染」口径下的 6 条边缘失配，
   而那 6 条按原分析器规则本来就不进 `stablePairs`（±0.35 s 邻域 emission 不唯一）。
   两个口径不是同一分母，已在文中写明。

核验员的覆盖边界如实记录：它**没有执行**配对脚本，所以 598/204 这两个数本身是
我方脚本算出的、由它核对了输入与判据；它核对的是行级分布与旧记录的一致性。
