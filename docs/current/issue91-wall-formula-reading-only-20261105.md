# #91 墙推进公式判据降级为只读（2026-11-05）

关联 [#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91)。

`advance-formula` / `wall-formula` 此前一直是「夹墙就整片豁免」。本轮把它改成
**只读**（保留结构要求 + 发布读数，不判过/不过），理由全是实测，不是推测。

## 一、原来的写法错在哪

```python
if wall["formulaRowsBad"] != 0:
    if clamped and expectedTravel > travelUnits:
        UNCOVERED(arena-clamp-wall-formula)   # 整片豁免
    else:
        FAIL_NATIVE(wall-formula)
```

`native91lease13` 实测：`formulaRows=572` 里 `formulaRowsBad=571`。
给了豁免就是把 99.8% 的坏行整片吞掉，窗口还报 `PASS_OFFLINE 118/0`。
这跟上一轮客机摄像机那一维是**同一个毛病**（当时 `clamped` 吞掉 892/895 行）。

## 二、不是产品不跟随，是公式在这个 arena 里不成立

四条实测，全部来自 `native91lease13` cycle-1 A 的 `wall.rows`：

1. **公式自身自洽**：用收据里的 raw 字段（`startY`/`timer`）重算
   `startY - timer*4 + sin(timer/2*π)*1`，与夹具发布的 `expectedY` 逐位相同
   （50.961 / 50.9197 / 50.8805 …）。⇒ 不是夹具算错。
2. **墙从第一帧就被物理阻挡**：60 个采样内实际下降 0.305 单位、公式预期 4.0 单位/秒，
   差 **13 倍**；`transformY` 全程恒 51.0，只有刚体 `UnitPosition` 在极慢滑动。
3. **`clampFrame` 不是「开始被挡」的时刻**，而是「累计差 > 0.5」的阈值时刻
   （`native91lease13` 是 3457，公式行从 3450 就开始）。
   所以拿它切「夹墙前的行」也救不了：切出来的 92 行里仍有 91 行超容差（最大 4.72）。
4. **根因是房型**：arena 是冻结的 40×30 ENTRANCE 房
   （`tests/RealPlayProjectileInstanceArena.cs:225-243`），
   装不下原版 Hollow 房 25+ 单位的行程 —— `expectedTravel` 25–33 对 `travelUnits` 6–8。

⇒ **既不能判过（公式不成立），也不该判失败（不是产品缺陷）。**

## 三、改法

- 夹具：`advance-formula` → `advance-formula-rows`，只要求 `formulaRows >= 30`；
  坏行数与最大残差继续作为读数发布在 observed 里。
- 分析器：删掉 `clamped` 豁免与 `FAIL_NATIVE(wall-formula)`；
  保留 `FAIL_NATIVE(wall-formula-rows)`（缺公式行说明可动性根本没被观测到）。
- `UNCOVERED(arena-clamp-wall-formula)` **不再产生** —— 它不再是覆盖率缺口，
  而是被明确记为「这一维没有有效期望」。房型限制本身另有
  `UNCOVERED(arena-clamp-wall-travel)` 继续登记。

自检 27 → **28 项**：`formula-no-rows`（判红）与
`formula-residual-is-reading-not-verdict`（坏行 571、最大残差 24.93 仍 PASS）。

## 四、顺带修掉一处夹具漏发字段

`movementStarved` 此前没写进收据（`wall.movementStarved` 读到 `None`），
但 checks 里已经在用它（`starved=True`），两个窗口都只能靠 observed 字符串反推。
已补发。

## 五、边界

- 本轮**产品未动**；改的是夹具判据与分析器。
- 「降级为只读」不是「判过」。这一维在换到更大的房原型之前，
  票面不应把它记成已验证的跟随；它现在只贡献读数。
- `UNCOVERED(arena-clamp-wall-travel)` 仍在，且是对的：
  `expectedTravel` 32.3 对 `actualTravel` 7.4 是房型限制的直接读数。
