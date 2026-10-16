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
| #43 | `RealPlayGrenadeInstance.cs` | `:85` =32、`:86` =8 | `:526` | `:951-953` | **同型缺陷确认 + 另有一条禁止写法** |

**已确认同型**：#42、#46、#47、**#43**。

### ⚠️ 我先前把 #43 判为「干净」是**错的**，此处更正

我第一次用 `grep -E 'RowsDropped'` 扫，**大小写敏感**，漏掉了 `grenadeMotionRowDrops`（名字里是 `RowDrops` 不是 `RowsDropped`）。
逐行重读后确认 #43 **同样有这个缺陷**，且还不止：

```
:85     private const int GrenadeMaximumSamples = 32;
:170    private int ... grenadeMotionRowDrops, grenadeBounceRowDrops;
:498    int stride = p.grenadeMotionStride <= 0 ? 1 : p.grenadeMotionStride;
:499    int rowIndex = shot.frames - 1;        // ← 这个确实按帧
:500    if (rowIndex % stride == 0)
:502        if (shot.motionRows.Count < GrenadeMaximumSamples) { ... }   // 每对象 32
:525-526    else { shot.planRowDrops++; p.grenadeMotionRowDrops++; }
:951-953    GrenadeCheck(grenadeMotionRowDrops == 0 && grenadeBounceRowDrops == 0
                && projectileCaseFrameDrops == 0, "bounded evidence has no dropped rows ...")
```

#43 的 `stride` 是**按帧**的（`:499` 用 `shot.frames`，比 #42/#47 用 `ordinal` 正确），
但 `GrenadeMaximumSamples` 仍是**每对象**上限（`:502`），两者量纲依旧不同 ⇒ **同样的自判失败结构**。

### #43 另有第二条：`:599` 是 #37 明令禁止的写法

```
:597-599  // A live object the product never gave a real world ID ...
          if (shot.worldId == 0) grenadeUnbound++;
```

这行在**逐帧遍历活体对象的循环里**（`:591` 起），`worldId == 0` 就累加，
而 `:958-960` 又要求 `grenadeUnbound == 0`。

**#37 的业务决定原文禁止的正是这个**：「**禁止**再因 `worldId==0` 按帧累加」。
#37 的编辑器已在 boomerang 夹具里删掉同款行；**#43 这份还留着**。

⚠️ 该禁令的**票面范围是 #37**，不自动顺延到 #43——所以这是**记录下来待你决定**，不是我现在就去改 #43。

**#48 是另一种毛病，不是同型**：`trailZoneRowsDropped++` 只写在 `TrailZoneRowsDroppedCount()`（`:1626`）里，
而该方法**全仓从未被调用**（`grep -c 'TrailZoneRowsDroppedCount()'` = 1，即只有定义那一行）。
⇒ `trailZoneRowsDropped` **恒为 0**，`:1359` 那条判据**永远为真**，等于装饰。
它不会误杀本票，但这条判据**不证明任何事**——不能当证据读。

**#44 无此缺陷**：`instantSingleRowsDropped` 根本不是独立计数器，
`:1466` 直接 `instantSingleRowsDropped = projectileCaseFrameDrops;`，
`:1467` 判的就是 `frameDrops == 0`。**这条判据是诚实的**，只是变量名起得有歧义（叫 Rows 实为 Frames）。

⇒ 若照原样排队跑，**#42/#43/#46/#47** 存在同一个与产品无关的自判失败结构；
**#48 不会误杀但那条判据是空的**；**#44 不受影响**。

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

## 九、被测身份回执（补上验证者所指的缺口）

**所有 Opus 验证者拒答的第一理由都是同一句**：「未提供冻结候选的 diff/身份回执，无法确定扫描结论对应的完整候选内容」。
这是**我的交接缺口**，不是它们的失职。此处补上：

| 项 | 值 |
| --- | --- |
| 候选目录 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-batch-int` |
| 候选提交 | `03298eba9a4ebe24996b8097f5a2f002ebe446a3` |
| 工作区 | **干净**（`git status --porcelain` 空） |
| 上游基线 | `a330223aad9c6513fa71424255c12bfd1b059e0b` |
| 改动范围 | **`tests/` 43 文件 +17534 −29；`src/` 等产品源码零改动** |

⇒ **产品源码在两冻结点之间逐字未变**（`git diff --name-only 9e5da04 HEAD -- src` 为空），
所以 `src/` 那一侧的冻结身份 `631935319FAE897F...` **依旧有效**，本批只需重编夹具 DLL。

夹具文件 SHA256（前 16 位）：

```
C93266A25EC81421  RealPlayTachyonInstance.cs      (#42)
80CD3D1C3D7C0F4D  RealPlayRaidenBeamInstance.cs   (#46)
0B59F0617DFD4F25  RealPlayBlackHoleInstance.cs    (#47)
E85494EAD45D057B  RealPlayGrenadeInstance.cs      (#43)
2A0B2857718CD020  RealPlayTrailZoneInstance.cs    (#48)
92E9ECEFA111DC11  RealPlayInstantSingleInstance.cs(#44)
```

## 十、独立扫描新增的**已确认**缺陷（非 rowsDropped 型，各自独立）

### 10.1 #46 `R3-sourcepeak-monotone-as-final-state` → **confirmed**

`raidenSourcePeak`（`:213`）是**单调不减的历史存活峰值**（`:954` 「仅在 live 更大时更新」，无复位）。
而 `:1538-1540` 拿它当**最终存活判定**：`==0` 才算完成，非零解释为「结束时仍有对象」。

⇒ 成功完成观测（`:1685-1686` 要求几何行，只能由活对象分支 `:929-954` 建立）**必然让峰值 ≥ 1**，
此后即使全部退休也不归零 ⇒ **这条收尾判据与它自己的成功路径互斥**。
`RealPlayProbe.cs:202` 确认观察器逐帧被调用。**这是与 rowsDropped 无关的第二类自失败。**

### 10.2 #46 `R2-unbound-counts-own-beam` → `unverifiable`

`:719-727` 在**尚未释放**时就把自有的已绑定光束计入 `raidenUnbound`，而 `:1665-1669` 要求 `raidenUnbound == 0`。
验证者无法排除「释放后才完成绑定」的路径（指定候选目录下无 `decompiled/`），故不确认。
**需要引擎实现或带身份的运行时创建时序才能定。**

### 10.3 #48 `TZ-2` → 与我第三节的结论**独立一致**

验证者独立复现了我对 #48 的判断：`trailZoneRowCap`（`:996`）**只被赋值/发布，从不参与任何比较**；
`TrailZoneRowsDroppedCount()`（`:1626-1629`）**全仓无调用者** ⇒ `trailZoneRowsDropped` 恒为 0。
⇒ `:1359` 的 `trailZoneRowsDropped == 0` **恒真，量不到任何东西**（与 #40 同族但方向相反：一条永远可满足的判据）。

### 10.4 #48 `TZ-1` → 结构性缺陷，但**不是**「几乎必然」

`projectileCaseFrames = new List<ProjectileCaseFrame>(20000)`（`RealPlayProjectileCases.cs:153`），
`:171/179` 触顶后 `projectileCaseFrameDrops++`，而本夹具**从不复位**这两个量，
`:1359` 又把它并入通过条件。验证者同时给出**减轻事实**：20000 行 ≈ 60fps 下 333 秒，实测只跑约 50 秒
⇒ **声明负载下不太可能触顶**。属**结构缺陷**，不得写成「几乎必然为假」。

## 十一、`worldId == 0` 按帧累加的**完整清单**（#37 已明令禁止的写法）

| 票 | 位置 | 形态 |
| --- | --- | --- |
| #37 | boomerang | **已由 #37 编辑器删除**（改用逐弹身份闩） |
| #42 | `RealPlayTachyonInstance.cs:602` | `if (shot.worldId == 0) tachyonUnbound++;` |
| #47 | `RealPlayBlackHoleInstance.cs:738` | `if (field.worldId == 0) blackHoleUnbound++;` |
| #43 | `RealPlayGrenadeInstance.cs:599` | `if (shot.worldId == 0) grenadeUnbound++;` |
| #48 | `RealPlayTrailZoneInstance.cs:800,812` | `record.worldId == 0` → `unbound++` |
| #46 | — | **无**（Raiden 用自有光束绑定判据） |
| #44 | — | **无** |

⚠️ #37 的禁令**票面范围是 #37**，上表其余 4 票**不自动顺延**——记录待决，未擅自修改。

## 十二、验证者拒答的**根因已消除**

九个验证者中 **8 个**给出的核心理由是「缺 diff/身份回执」。第九节已补齐该项。
若需重验，**带上第九节的提交号与文件哈希**再发一次即可，不必重跑扫描。

## 十三、#42 首次原生运行：**FAIL_ARENA**（夹具缺陷，非产品）

**被测身份**：候选 `03298eb`（工作区干净）+ 产品 DLL `631935319FAE897F...`（`local/issue4-20261017-045839877-539ff3e5`）

**原生命令**：
```
tests/test_tachyon_endpoint_reverse_native.ps1 `
  -ProductPath local/issue4-20261017-045839877-539ff3e5/EtgMultiplayerMod.dll `
  -Out build/nat42-20261017-1
```

**原始输出**（`build/nat42-20261017-1/native/A/realplay.log`）：
```
1.69  PROJECTILE-INSTANCE-ARENA installed name=T00ARENA33 ... size=40x30 ... exits=1x2 cells=1200 clearance=23.333
30.37 TACHYON-CONFIG gunId=562 gun=Tachyon_Gun prefab=Tachyon_Projectile speed=35 prefabRange=30 tiles=False spawnVfx=True/VFX_Tachyspawn sprite= material= ...
30.37 INSTANCE-CHECK false FAIL_ARENA tachyon reverse fixed lane search has sufficient flight clearance positive=8.000 required=32.000
30.38 FAIL System.InvalidOperationException: ... positive=8.000 required=32.000
```

`childExit=1`；`REJECTED PROBE_FAILED A`；**两个 peer 进程均已退出**（`remainingGamePids` 空）；
存档审计与备份照常完成（wrapper 的 `finally` 跑了）。

### 13.1 机制（可复算，全部有源码行号）

```
:832   tachyonRequiredClearance = Mathf.Max(tachyonConfig.prefabRange, 6f) + TachyonSafetyMargin
                            = max(30, 6) + 2   [:66 TachyonSafetyMargin = 2f]   = 32
:741   if (InstanceBoundsClearance(room, origin, axis) < required || ... ) continue;   ← 每个候选先入 32 的闸门
:837   tachyonPositiveClearance = 8f;                  ← 硬编码兜底值
:838   bool lane = SelectTachyonLane(room);
:839   InstanceFatal(lane && tachyonPositiveClearance >= tachyonRequiredClearance, "FAIL_ARENA", ...)
```

**`positive=8.000` 就是 `:837` 那个硬编码初值** —— 它没被覆盖，说明
`SelectTachyonLane` **一个候选都没扫到**（`tachyonLaneScans` 保持 0），
即 `:741` 的闸门把所有候选都 `continue` 掉了。

**为什么全被拒**：arena 是 `RoomWidth=40 × RoomHeight=30`（`RealPlayProjectileInstanceArena.cs:117-118`，
`WallInset=1`、`MaximumScanDistance=40`），日志自报 `clearance=23.333`。
而 `required=32 > 23.333`。**夹具要求的净空超过它所用场地能提供的净空** ⇒ **构造上不可满足**。

⚠️ 注意：这不是「arena 太小」的定论——扫掠本身不限在中心（`InstanceBoundsClearance` 用角落原点可得约 47），
而**实测扫描数为 0**，说明被拒发生在**候选生成/守卫阶段**，不是「扫遍了但都不够长」。
具体是哪一条 `continue` 拦下的，**本轮未取得逐候选计数**，需要夹具补一行 `tachyonLaneRejectReason` 才能定。
⇒ 我现在能确定的是**「这条 FAIL_ARENA 由夹具自己的净空闸门与场地几何冲突产生」**，
不能确定是闸门太严还是原点枚举太窄。

### 13.2 归因：**夹具缺陷**，不是产品

- 失败发生在**夹具自己的场地筹备**（`InstanceFatal(..., "FAIL_ARENA", ...)`），
  在枪被装进背包（`:862`）**之前**，产品通路**根本没被走到**。
- 夹具自己的分类就叫 `FAIL_ARENA`，与产品失败分离。
- **#42 的票面关闭条件（端点扫描、反向飞行、VFX、离房、worldId 集一致）一条都未触及** —— 全部**未覆盖**。

### 13.3 与同类的关系

7 个夹具共用「候选净空 vs 需求净空」这一形状（`return best >= required`）。
但**只有 #42 与 #47** 把需求绑到 **prefab 自报值**（#42 `prefabRange=30`；#47 `prefabRadius`），
其余（#46/#43/#48/#41/#37）用的是**按帧数/时长算出的较小 reach**。
⇒ **#42 的 `prefabRange=30` 是这批里最苛刻的一个**，它与 40×30 场地是**本次唯一的实测冲突**。
#47 是否同样冲突，**未测**，不得由 #42 外推。

### 13.4 未覆盖（#42）

- 端点扫描 / 反向飞行 / VFX / 离房 四项目标观测：**未覆盖**（未走到）。
- host/client `worldId` 集一致性：**未覆盖**。
- 第三节的 `rowsDropped` 触顶问题：**本次仍未测**（连一环都没跑到）。
- `tachyonLaneScans` 的实际值、逐候选拒绝原因：**未取**。

## 十四、#44 首次原生运行：**夹具证据写入器崩溃**（`ArgumentException`）

**同身份**（`03298eb` + DLL `631935319FAE897F...`），命令：
```
tests/test_instant_single_target_native.ps1 -ProductPath <同上> -Out build/nat44-20261017-1
```

**#44 走到了产品通路**（与 #42 不同）。`A/realplay.log:129`：
```
47.16 INSTANT-SINGLE process ordinal=0 chosen=AngryBook(Clone) ... distance=1.1875
      candidateA=0 candidateB=1 expected=100 healthBefore=99900 healthAfter=99900
      aDamaged=False bDamaged=True lastVelocity=(1.0, -0.1)
```
150 行处 20 条 `INSTANT-SINGLE-CHECK` 有 12 True / 8 False，**随后崩溃**：
```
49.55 FAIL System.ArgumentException: An element with the same key already exists in the dictionary.
  at RealPlayProbe.InstantSingleObjectRecord (System.Object[] fields)
  at RealPlayProbe.WriteInstantSingleEvidence ()
  at RealPlayProbe+<InstantSingleTargetChecks>d__576.<>m__Finally588 ()
```

### 14.1 根因（确定，附行号）

`RealPlayInstantSingleInstance.cs:1488-1493`：
```csharp
private static Dictionary<string, object> InstantSingleObjectRecord(params object[] fields)
{
    Dictionary<string, object> value = new Dictionary<string, object>();
    for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);   // :1491
    return value;
}
```
**同一个 `shot` 记录里 `"oneFrameLife"` 被写了两遍**：
- `:1523` `"oneFrameLife", shot.diedFrame == shot.firstFrame,`
- `:1538` `"oneFrameLife", shot.diedFrame != 0 && shot.diedFrame == shot.firstFrame,`

`:1491` 用 `Dictionary.Add`（重复键即抛），`shot.diedFrame == 0 && shot.firstFrame == 0` 时两值相同但不重要 —— **键重复本身就必抛**，与取值无关。

⚠️ 崩溃点在 **`<InstantSingleTargetChecks>` 的 `finally` 里**（`WriteInstantSingleEvidence`），
即**所有检查都跑完之后**才炸 ⇒ **整轮结果无法落盘**，`case-result.json` 与本票证据全部丢失。
这是**夹具缺陷**，且是「最后一刻毁掉证据」的类型。

### 14.2 顺带暴露的两条（属 #44 票面，需在修复轮一并处理）

| 检查 | 结果 | 含义 |
| --- | --- | --- |
| `the drive really published a press and a release on separate frames` | **False** `attempts=1071 pressFrame=2218 releaseFrame=0` | **与 #40 同型的单帧脉冲** —— 同帧按下并松开，`releaseFrame` 恒 0 |
| `the original's own direct damage really landed through HealthHaver.ApplyDamage` | **False** `damaged=0 of 1` | 伤害未落 |
| `the original's own HandleKnockback really pushed the chosen enemy` | **False** `knockbacked=0 totalForce=0` | 击退未落 |
| `the original's own DamagedEnemyVFX really played` | **False** `vfx=0` | VFX 未播 |
| `only the source-side-chosen enemy was hit: consistent=False` | **False** `choseA=0 choseB=1 wrongSide=1 aimedOrds=1` | 打到了另一侧 |

⚠️ **这 5 条 False 现在不能当产品失败读**：证据写入崩溃使本轮**未落盘**，
且「按下/松开同帧」这一夹具驱动缺陷**足以单独解释**「伤害/击退/VFX 都没落」——
**必须先在修复轮修掉脉冲与重复键，重跑之后才能判断产品**。

### 14.3 未覆盖（#44）

- 主客机逐 ID 比较、性能分位：**未覆盖**。
- `rowsDropped`：本条 `frameDrops=0` 为 **True**，与第 13.4 节 #42 情况不同，**本轮未见触顶**。

## 十五、#47 首次原生运行：**FAIL_ARENA —— 与 #42 同型**（实测确认）

**#47 的原生入口竟然是 `-RoleCount 2` 且失败发生在 peer B**（#42 是 A）。原始输出：
```
REJECTED PROBE_FAILED B: FAIL System.InvalidOperationException:
  black hole field fixed lane search has sufficient field clearance positive=8.000 required=31.000
```
`build/nat47-20261017-1/native/A/realplay.log`：
```
60.54 BLACKHOLE-CONFIG gunId=169 gun=Black_Hole_Gun prefab=BlackHoleProjectile speed=4 damage=10 range=1000
      radius=21 damageRadius=1 ... components=...;BlackHoleDoer;... 1 Gun(s) carry it, plain configuration chosen
60.55 INSTANCE-CHECK false FAIL_ARENA black hole field fixed lane search has sufficient field clearance positive=8.000 required=31.000
```

### 15.1 机制

```
RealPlayBlackHoleInstance.cs:996   blackHoleRequiredClearance = Mathf.Max(prefabRadius=21, 8f) + <margin>
                                   ⇒ 21 + 10 = 31
                            :1003  InstanceFatal(lane && positive >= required, "FAIL_ARENA", ...)
```
`positive=8.000` 又是那个**硬编码兜底初值**（`tachyon:837` 的同款写法）⇒ **扫描候选数为 0**。
`required=31` 对 arena 自报 `clearance=23.333` ⇒ **同 #42：需求超过场地几何**。

### 15.2 我在第 13.3 节的静态预测被实测证实

我当时写：「**只有 #42 与 #47** 把需求绑到 prefab 自报值（#42 `prefabRange=30`；#47 `prefabRadius`），
其余用按帧数/时长算出的较小 reach」⇒ 实测：#42 `required=32` 失败、#47 `required=31` 失败，**两者都炸**。
⚠️ 但**仍是两个孤立实测点**，不能由它们外推说「绑 prefab 值的都必炸」。

### 15.3 未覆盖（#47）

- 引力、吞弹、后处理区域、主客机逐 ID 比较、性能分位：**全部未覆盖**（在枪被装进背包前就失败了）。
- `worldId == 0` 按帧累加（`:738`）：**未测**。
- `BlackHoleMaximumSamples=32` 触顶：**未测**。
- 本票在 peer **B** 失败而 A 未报 —— 双 peer 归因差异的原因**未查**。

## 十六、队列 6 票首次原生运行总表（同一冻结身份）

**身份**（全部五张一致）：候选 `03298eba9a4ebe24996b8097f5a2f002ebe446a3`（工作区干净）
+ 产品 DLL `631935319FAE897FEF38FBC2B6FEB12FE02F1F571AB8E21FBB6DC32C88C60C53`。
全部 `pids=[]`（进程均已退出）、存档备份均落盘（约 16.09 MB）、无 `local/` 新增。

| 票 | 夹具 | 结果 | 失败点 | 走没走到产品 |
| --- | --- | --- | --- | --- |
| #42 | `RealPlayTachyonInstance.cs` | `FAIL_NATIVE` / `FAIL_ARENA` | `positive=8.000 required=32.000` | **未走到**（枪入包 `:862` 之前） |
| #43 | `RealPlayGrenadeInstance.cs` | `FAIL_NATIVE` / `FAIL_ARENA` | `positive=4.000 required=28.833 speed=20 airtime=0.4472136` | **未走到** |
| #47 | `RealPlayBlackHoleInstance.cs` | `FAIL_NATIVE` / `FAIL_ARENA` | `positive=8.000 required=31.000`（peer B） | **未走到** |
| #44 | `RealPlayInstantSingleInstance.cs` | `FAIL_NATIVE` / 夹具崩溃 `ArgumentException` | 重复字典键 `"oneFrameLife"`（`:1523` + `:1538`） | **走到了**（`created=1 processed=1 ended=1`） |
| #46 | `RealPlayRaidenBeamInstance.cs` | `FAIL_NATIVE` / `STARTUP_NO_FRAME_HEARTBEAT` | **启动期**，夹具逻辑一行未跑 | **未走到** |
| #48 | `RealPlayTrailZoneInstance.cs` | `FAIL_NATIVE` / 终局判据 False | A 1 False / B 2 False | **走到了**（A 15 True、B 6 True） |

### 16.1 系统性发现：**3/6 票卡在同一道净空闸门**（不是三张独立缺陷）

三票的失败**形状逐字相同**：`positive=<夹具的硬编码兜底初值>`、`required=<按 prefab 算出的需求>`，
且**都远小于 arena 自报的 `clearance=23.333`**：

```
#42  required = max(prefabRange 30, 6) + 2          = 32       > 23.333
#43  required = speed 20 × airtime 0.447 × (2×2−1) + 2 = 28.833  > 23.333
#47  required = max(prefabRadius 21, 8) + 10        = 31       > 23.333
```

**arena 规格在三个 peer 上完全一致**（`T00ARENA33`，`40x30`，`clearance=23.333`，`RoomWidth=40/RoomHeight=30`）。
⇒ **同一场地、同一道闸门、三张票各自算出超过它的需求。**
这不是三张互不相干的夹具缺陷，而**很可能是**同一个系统性错配（夹具需求口径 vs 共用 arena 规格）。

⚠️ **但我仍不能断言根因**：三次都报 `positive` 恰为硬编码初值 ⇒ **扫描候选数为 0**，
即每个候选都在守卫处被拒。**是闸门定得太高、还是候选枚举太窄（原点/轴线空间不足），本轮没有逐候选计数**，
无法区分。**不得**把这条写成「arena 太小」或「夹具都错」的定论。

### 16.2 两个可修方向（待定，本文件不擅自执行）

1. **改夹具需求口径**（放宽 margin / 按可用净空自适应）；或
2. **改候选枚举**（扩大原点范围 / 放开轴线）；或
3. **改共用 arena 规格** —— 但这会同时影响 7 张夹具，**代价最大、需单独评估**。

### 16.2.1 根因**已定位到具体机制**（16.1 里「无法区分」的疑问已解开）

`RealPlayTachyonInstance.cs:735` 把候选原点限制在**房间中心 ±1 单位**（`ring<=4`，步长 `0.25`）；
净空是**从该原点沿射线到「内缩 1 单位的墙矩形」**的距离（`RealPlayProjectileInstance.cs:309-321`
`InstanceBoundsClearance`，`InstanceWallInset=1`、`InstanceMaximumScanDistance=40`）。

⇒ **从 40×30 房间中心出发，到内缩墙矩形的最大可能净空有一个硬上界**，与射线角度无关：

```
中心 = (20, 15)；内缩墙矩形 = (1,1)–(39,29)
最大净空 = max over θ of  min( (39−20)/cosθ, (29−15)/sinθ )  =  √(19² + 14²)  =  23.600
```

**穷举 3600 个角度实测得 23.592**，与 arena 自报的 `clearance=23.333` 吻合（差值是候选原点的
离散偏移与扫描步长）。⇒ **arena 的几何上界 ≈ 23.6**，而且这个上界**与角色无关、三 peer 完全一致**。

### 16.2.2 三票的需求**都越过该上界** ⇒ 构造上不可满足

| 票 | `required` | 来源 | 对比 23.592 |
| --- | --- | --- | --- |
| #42 | **32** | `max(prefabRange 30, 6) + 2` | **超出 +8.4** |
| #47 | **31** | `max(prefabRadius 21, 8) + 10` | **超出 +7.4** |
| #43 | **28.833** | `speed 20 × airtime 0.4472136 × 3 + 2` | **超出 +5.2** |

⇒ **不是「运气不好没找到长通道」，而是「要求的长度超过房间对角线能提供的长度」** ——
`positive=8.000`/`4.000` 那种硬编码兜底值正是「扫描候选数为 0」的表现（闸门在守卫处就全拒了）。

⚠️ **仍未确定**的是**哪一侧该改**：是需求算错（该用更小的 reach），还是房间该更大。
本文件只证明**二者当前不相容**，不裁定谁对。

### 16.2.3 一个直接可验证的推论

因为上界 `≈23.6` 是**几何必然**，**任何** `required > 23.6` 的夹具在这套 40×30 arena 上
**永远**报 `FAIL_ARENA`，与运行次数无关。⇒ 这三票**重跑无意义**，必须先改一处。

### 16.3 #46 的 `STARTUP_NO_FRAME_HEARTBEAT` 是**环境性**的，与前三种不同

夹具逻辑一行未跑，失败在游戏启动阶段 ⇒ **可直接重跑**，不必先修夹具。
（本轮单次样本，**未重试**，故「是否偶发」未定。）

### 16.4 对照：第 13.4 节我未取到的 `tachyonLaneScans` —— 仍未取

三票都未打印逐候选计数，这个缺口**依旧存在**。

## 十七、`rowsDropped` 缺陷：本轮**一次都没触发**

| 票 | 实测 | 说明 |
| --- | --- | --- |
| #48 | `rowsDropped=0 frameDrops=0` → **True** | 与 TZ-2 一致：那条判据是**空的**，恒真 |
| #44 | `frameDrops=0` → **True** | #44 本就用别名，判据诚实 |
| #42/#43/#47 | **未测**（未走到采样阶段） | 不得据此说它们「不会触发」 |

⇒ 第三、五节记录的 `rowsDropped` 机制**仍是静态确认**，本轮**没有取得任何运行时触发证据**。
**#42/#43/#47 是否触顶，依旧未测。**

## 十八、另一条**跨票潜在**缺陷（尚未在本轮任何一票上触发）

`"oneFrameLife"` 重复键不只存在于 #44：
`grep` 全夹具后确认 **`RealPlayInstantRoomInstance.cs`（#45）也有 `"oneFrameLife"` ×2**。
⇒ **#45 有同样的潜伏崩溃点**，只是本轮 #45 不在队列、未运行，**未验证**。
其余 `"ordinal"`/`"worldId"` 的多次出现多为**不同对象/不同记录**，不构成同一字典内的重复键，未逐一排除。
