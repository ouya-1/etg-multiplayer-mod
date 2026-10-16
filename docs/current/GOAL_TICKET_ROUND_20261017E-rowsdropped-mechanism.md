# 队列 6 票夹具的 `rowsDropped` 缺陷：机制已独立确认（2026-10-17）

**本文件记录我本人逐行核对得到的机制，不是推测。** 独立扫描（6 个 Haiku 扫描者 + Opus 验证）仍在跑，本文件不替代它。

## 一、缺陷机制（可复算）

以 `RealPlayTachyonInstance.cs` 为例，逐字引用：

```
:70    private const int TachyonMaximumSamples = 32;
:431   shot.ordinal = tachyonShots.Count;            // 发序号：0,1,2,...（不是帧号）
:888   tachyonMotionStride = requested <= TachyonMaximumSamples ? 1
:889       : Mathf.CeilToInt((float)requested / TachyonMaximumSamples);
:672   int stride = tachyonMotionStride <= 0 ? 1 : tachyonMotionStride;
:673   if (shot.ordinal % stride == 0 && shot.samples.Count < TachyonMaximumSamples)
:675       { shot.samples.Add(here); shot.rows++; ... }
:679   else if (shot.ordinal % stride == 0) tachyonRowsDropped++;
:1105  TachyonCheck(tachyonRowsDropped == 0 && projectileCaseFrameDrops == 0, "...")
```

**代进去算**：本批实测 `-etgm-projectile-count 6`（即 `requested=6`）。

```
stride = ceil(6 / 32) = 1
ordinal ∈ {0,1,2,3,4,5}
ordinal % 1 == 0        ← 恒真，永远命中
```

⇒ 那个 `stride` **完全没有起到抽样作用**。每一帧只要对象还活着，都会走到判断：
采样数未满 32 就 `samples.Add`，已满就 `tachyonRowsDropped++`。

⇒ **60fps 下 32 帧 = 0.53 秒**。任何**存活超过半秒**的弹体，此后每一帧都在给 `tachyonRowsDropped` 加一。
而 `:1105` 要求它 `== 0`。

**这不是概率问题，是必然后果**：只要被测弹体活得比半秒长，这条 check 必然为 False。

## 二、`stride` 的设计意图本身就是错的

`stride` 想按**发数**摊薄采样，可上限 `MaximumSamples` 是**每个对象**的：

```csharp
shot.samples.Count < TachyonMaximumSamples     // 每个对象各自的计数器
```

两者量纲不同 —— `stride` 用发数（6）、上限用帧数（每对象 32）。就算 `requested` 大到让 `stride > 1`，
`ordinal % stride == 0` 也只决定「**哪些弹体**参与采样」，对一个长寿对象自己的采样数**毫无节制**。
所以这个缺陷在**任何** `requested` 下都存在，只是触发时间随帧率变化。

## 三、波及范围（逐张核对）

| 票 | 夹具 | cap 常量 | `RowsDropped++` | 阻断判据 | 判定 |
| --- | --- | --- | --- | --- | --- |
| #42 | `RealPlayTachyonInstance.cs` | `:70` =32 | `:679` | `:1105` | **同型缺陷确认** |
| #46 | `RealPlayRaidenBeamInstance.cs` | `:106` =512 | `:1026` | `:1658` | **同型缺陷确认** |
| #47 | `RealPlayBlackHoleInstance.cs` | `:91` =32 | `:805` | `:1338` | **同型缺陷确认** |
| #48 | `RealPlayTrailZoneInstance.cs` | `:996` rowCap 动态 | `:1628` | `:1359` | **缺陷不同型，见下** |
| #44 | `RealPlayInstantSingleInstance.cs` | 无 | 无 | `:1467` | **无缺陷，见下** |
| #43 | `RealPlayGrenadeInstance.cs` | `:85` =32、`:86` =8 | 无 | 无 | **干净** |

**已确认同型**：#42、#46、#47（stride 恒为 1、按帧累加、被当通过条件）。

**#48 是另一种毛病，不是同型**：`trailZoneRowsDropped++` 只写在 `TrailZoneRowsDroppedCount()`（`:1626`）里，
而该方法**全仓从未被调用**（`grep -c 'TrailZoneRowsDroppedCount()'` = 1，即只有定义那一行）。
⇒ `trailZoneRowsDropped` **恒为 0**，`:1359` 那条判据**永远为真**，等于装饰。
它不会误杀本票，但这条判据**不证明任何事**——不能当证据读。

**#44 无此缺陷**：`instantSingleRowsDropped` 根本不是独立计数器，
`:1466` 直接 `instantSingleRowsDropped = projectileCaseFrameDrops;`，
`:1467` 判的就是 `frameDrops == 0`。**这条判据是诚实的**，只是变量名起得有歧义（叫 Rows 实为 Frames）。

⇒ 若照原样排队跑，**#42/#46/#47 几乎必然**以同一个与产品无关的原因判失败；
**#48 不会误杀但那条判据是空的**；**#43、#44 不受影响**。

## 四、与 #40 的关系

#40 实机已实证此缺陷的后果：`rowsDropped=2469`、`frameDrops=0`，整票无法判通过，而产品侧运动判据全绿。
#40 是这个缺陷的**已经付过代价的样本**。

## 五、处置建议（待业务/流程决定，本文件不擅自执行）

这批是**夹具**缺陷，改夹具不改产品，与 #37 已获批准的口径同源（`rowsDropped` 不阻断）。
可选：
1. 照 #37 口径，6 张票的 `rowsDropped` 一律**取消阻断**（保留证据输出、`frameDrops` 继续阻断）；或
2. 修 `stride` 使其按帧摊薄、真正控制每对象采样数。

**未执行**：本文件只记录机制与范围，未改任何夹具文件。

## 七、独立扫描的交叉确认（#42 已回）

6 个只读扫描者（Haiku，各自一张夹具）中 **#42 已出结论**，与我的静态核对**独立一致**：

> `self_cap_self_fail` / `tachyon-samples-cap-makes-pass-check-false`
> 位置 `:70, :673, :679, :1105-1107`；该夹具 17 条 check。

它的推理与我的复算**逐步相同**：cap `TachyonMaximumSamples=32`（`:70`）、
每帧每对象采一点（`:673`）、触顶后走 `else` 自增（`:679`）、
`-Throws 6 ≤ 32` 使 `tachyonMotionStride = 1`（`:888-889`）、
凡是活过 32 帧的弹体必然把 `tachyonRowsDropped` 抬过 0，
而 `:1105-1107` 要求它**恰好为 0** 才算通过。

它另外指出一条我**没**发现的：`private const int TachyonMaximumRows = 60000;`（`:69`）**声明后全文件未被引用**（死常量）。

⇒ 同一结论由两条独立路径（我逐行复算 / 扫描者独立读源）得出，**机制确认**。
扫描者还报了另两类发现（`incomplete_termination_hook`、`dispatch-vs-created 无数值相等断言`），
**尚在 Opus 独立验证中，未确认**，本文件不据其下结论。

## 八、未覆盖

- 扫描 workflow 的**验证阶段**（Opus 逐条尝试推翻）**未回**；#42 之外 5 张夹具的扫描结论也**未回**。
- 本文件**未编译、未跑测**，纯静态核对。
- `#48` 那条空判据**是否要补上调用**属夹具质量问题，本文件只记录，未改。
- **是否改这批夹具、怎么改，尚未决定**（见第五节）。
