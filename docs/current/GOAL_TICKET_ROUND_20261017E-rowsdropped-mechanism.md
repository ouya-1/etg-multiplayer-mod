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

**这不是概率问题，是代码形状的必然后果**：只要被测弹体在 32 帧（60fps 下 0.53 秒）后仍存活，
此后每一帧都在给计数器加一，而那条判据要求它恰好为 0。

⚠️ **但「默认跑一次就会触顶」需要运行时证据，我尚未取得** —— 见第七节 7.1。
本节的机制是**静态确认**的；触发事实**未测**。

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

## 七、独立扫描 + 验证的交叉结果

### 7.1 机制：两条独立路径一致，但「是否必然触发」**我没证明**

#42 的扫描者（Haiku，独立读源）与我**逐步相同**地推出机制
（cap `:70`、每帧采样 `:673`、触顶自增 `:679`、`stride=1` `:888-889`、`:1105-1107` 要求为 0），
并另外指出 `TachyonMaximumRows`（`:69`）是**死常量**（我漏了）。

**但 #42 的 Opus 验证者把我的结论判为 `unverifiable`，我接受这个纠正。** 它的理由：

> 这些证据只建立「**若**同一被选对象被有效观察超过 32 次，则失败」。
> ……运行时发现的实际速度、距离及结束前观测帧数均未提供，
> 因此不能确认默认正常运行确实触顶。

它同时指出我**引用扫描者时的一处推理错误**：我写「弹体飞完 outbound leg 再倒飞」是错的——
`decompiled/TachyonProjectile.cs:17-23` 实际是**直接传送到 endpoint 后反向飞行**，不能用两段飞行推寿命。

⇒ **修正我的表述**：机制是**静态确认**的（代码形状三段证据齐备）；
但「默认 Motion 跑一次就会触顶」**需要该候选身份绑定的执行证据**，我**没有**，故不得写成「几乎必然」。
触发所需的运行时事实（目标对象在 32 帧后是否仍存活）**未测**。

**已验证的经验旁证（但属于另一张票、另一套夹具）**：#40 的原生运行实测 `rowsDropped=2469`、`frameDrops=0`
（`native40-20261017-0520`，身份 `631935319FAE897F...`）。这证明**这个形状在实机里确实会触顶**，
但**严格说只对 #40 那套夹具成立**，不能直接外推到 #42/#46/#47。

### 7.2 #42 另有一条**已确认**的缺陷（与我无关，是验证者自己核实的）

`tachyon-termination-hook-dieinair-only-no-collision-cover` → **confirmed**

夹具只挂 `DieInAir` 结束前缀（`:397-398`），`:469-475` 的 `OnDestruction` **只写 `endedAt`/`lastFrame`**，
只有 `:545-574` 的 `RecordTachyonTermination` 才写 `ended`/`end`/`terminations`，而它的调用方**只有那个 DieInAir 前缀**。

引擎侧反证（`multiplayer_mod/decompiled/`）：
`Projectile.cs:2164`、`:2169-2297`、`:2337-2367` —— 正常刚体销毁走 `HandleNormalProjectileDeath`→`HandleDestruction`，
**普通不反弹的 tile 销毁直接调 `HandleDestruction`，不必经过 `DieInAir`**；`:1485-1488` 从 `HandleDestruction` 触发 `OnDestruction`。

⇒ 后果：碰撞结束**可能**完成 drain（`:1092-1097` 按 `endedAt` 判存活），却**不计入**通用 `ended` 统计（`:1124-1134`）。
且 `:535-544` 那句「碰撞路径都经过 DieInAir」的注释**与引擎源码矛盾**。

**这与 #40 第 2 项缺口是同一类**（终止钩子覆盖不全），但在 #42 上已被**确认**，且带引擎源码行号。

### 7.3 一条**否定**结论

`tachyon-dispatch-vs-created-no-equality-assertion` → confirmed（**负向**结论）
#42 夹具**没有**要求 `dispatched == created` 的相等断言（`:462`/`:902-911` 分别计数，`:1100-1170` 无比较，`:1110-1111` 只要求 `>0`）。
⇒ 这类「计数相等导致自失败」在 #42 上**不存在**。我先前对 #40 的第 3 项归因是**单帧脉冲**，与此不同，不受此结论影响。

## 八、未覆盖

- **#42/#46/#47 的触顶是否在真机发生：未测**，需执行证据。本文件不得据此宣称它们「必然失败」。
- 其余 5 张夹具（#44/#46/#47/#48/#43）的扫描与验证**未全回**（#43 三条均 `unverifiable`）。
- 本文件**未编译、未跑测**，纯静态核对。
- `#48` 那条空判据**是否要补上调用**属夹具质量问题，本文件只记录，未改。
- **是否改这批夹具、怎么改，尚未决定**（见第五节）。
