# 四端弹幕可见性：武器机制覆盖面手册（`-Scenario shots`）

**一句话**：`-Scenario shots` 原先只覆盖"每个 slot 当前持枪的 `DefaultModule.projectiles[0]`"（起始枪），本手册对应的
改动把它扩到 **BSG（蓄力炮）+ 五类会丢弹幕的机制**（charge / secondary / beam / summon / **tiled**）：**每类 4 把代表武器、共 20 条**，每条都给出**机械可判的红/绿**——
"发射端那一半链条 + 三个观察端各自画出来的那发"，按同一套规则（`tests/ShotsVisibilityAccounting.cs`）出
`GREEN` 或 `RED(<原因码>)`。

**两类"declared gap"的边界（显眼处，先说清楚）**：本夹具只有两种**缺口**读数，都**不是产品红**，也**都不允许静默通过**——
①`route=unresolved`（本 build 解析不到该类武器，`reason=no-capability`）；②`reason=offscreen-window`
（窗口内**该 slot 的复现体一次都没进相机视野**，`onScreen=0`）。
**第三类缺口（第 11 轮归位）**：夹具"**造不出**该类的条件"——窗口内原生游戏没生成该类弹丸（`produced no native projectile`）、枪一直没到满蓄（`never reached a full charge`）、解析到的武器其实是另一种（`fires a beam` / `is not a beam projectile`）——同样记成 `no-capability` declared gap（不再是 `not-fired` 红）：这类读数说的是**夹具能力**，不是产品。四条路径都在 `FourPlayerShotsWeapons.cs:DeclareShotClassGap`，日志写 `SHOTS-CLASS-GAP ... detail=`。
**边界**：缺口只在**从未进屏**时成立。一旦复现体进屏（`onScreen=1`）而像素仍不够/根本没画，规则**必须**落
`no-replica`/`stale-replica`/`dim-replica`（产品红），runner 的 `SHOTS-CLASS-GAP` 分支在 `onScreen=1` 时会直接 `throw`
（离线门测试里有一条 `offscreen-cannot-hide-a-drawn-replica` 专门守这个边界）。另外，观察到
`offscreen-window` **同时** `samples=0` 时，含义是"发射端的行在窗口关掉之后才出现"（该类的窗口给短了）——
同样是夹具缺口，不是"产品没画"。

对应代码：
- 覆盖面 / 发火 / 判据实现 `tests/FourPlayerShotsWeapons.cs`（`FourPlayerScenario` 的一个 partial，
  `RunShotClassStages()`；挂点 `tests/FourPlayerShotsScenario.cs:457`，输入脉冲钩子 `:48`，
  裁决 `VerifyShotClassCoverage()` 在最后一道 barrier 之后 `:462`）
- 规则（纯 .NET，夹具与反例共用）`tests/ShotsVisibilityAccounting.cs`
- 反例（纯 .NET，30 条）`tests/ShotsVisibilityCounterexamples.cs`
- 编译清单 `tests/r1-fixture-sources.txt:49-51`；runner 里 `SHOTS-CLASS-FAIL` 共 18 处；门自身的离线性回归测试 `tests/test_shots_class_gate.ps1`（23 例）
- runner 门 `tests/run_four_player.ps1`：`elseif ($Scenario -eq 'shots')` 支
- 既有资产（未改动、被复用）：`ClearBarrelAim` / `LocalPlayerShotFor` / `CheckPlayerShotPixels`（同文件的既有 stage）；
  蓄力释放的**另一条**定向 stage `charged-<slot>`（`RunChargedShotStage`，用"跳 chargeTime + 显式 `CeaseAttack`"发火）

---

## 0. 覆盖清单（武器标识 / 装配方式 / 发火方式 / 应判的可见性）

**通用装配**：每个进程只装配**自己 slot** 的那一条：
`player.inventory.AddGunToInventory(template, true)`（原生克隆并置为当前枪；stage 结束 `RemoveGunFromInventory` +
`Destroy`，避免动到后续判据）。武器**一律在实机数据库上现场解析**，产物里写下解析走的路线（`route` 列）：
`id`（wiki/文档给的 id 且名字对得上）→ `name`（原生 prefab 名与仓库既有 manifest 一致）→ `predicate`（按机制谓词挑）→
`unresolved`（解析不到 ⇒ 该条红，且日志给出 entry/route）。

| 类 | entry | 武器标识（解析方式） | 装配 | 发火方式 | 判据目标（判"队友看得见"的那颗） | 期望 |
|---|---|---|---|---|---|---|
| ① beam | `beam:straight` | 谓词：模块弹丸有 `BasicBeamController` 且 `boneType==Straight` | `AddGunToInventory` | **按住**：`forceFire=forceFireDown=true` 持续按，按住期间 aim 以 ±24° 正弦扫描 | `gun.ActiveBeams[i].beam.projectile`（carrier=`mesh`，走 `0x79/0x7A`） | visible（GREEN） |
| ① beam | `beam:flowing` | 谓词：`boneType==Projectile` | 同上 | 同上 | 同上 | visible |
| ① beam | `beam:lightning` | 谓词：`RaidenBeamController` | 同上 | 同上 | 同上 | visible |
| ① beam | `beam:reverse` | 谓词：`ReverseBeamController` | 同上 | 同上 | 同上 | visible |
| ② charge | `charge:BSG` | **id=21**（wiki BSG 页）+ 名字必须是 `BSG`；否则回退谓词"`LongestChargeTime` 最长的充能枪" | `AddGunToInventory` | **等蓄满再松手**：原生输入按住，直到 `Gun.m_moduleData[module].chargeTime >= module.LongestChargeTime`，再 `forceFireUp` 释放（`Gun.Attack` 的 Charged 分支只起蓄，弹丸在 `CeaseAttack→ShootSingleProjectile` 里生成） | **释放那一次**生成的弹丸。区分办法（不依赖帧号，弹丸自身会换帧）：①快照取自 press 之后、松手之前 ⇒ 目标不可能是 press 那发；②`chargeFull=1` 来自游戏自己的 `chargeTime`；③支撑证据记在 `chargeMode`/`frameKind`/`frameVariant`（BSG 实测 `kind=2 variant=4`，正是满蓄那一档）；多档共用同一 collection 时 `-distinct` 后缀不出现（如实记录，不当判据） | visible + `chargeRequired=1` + `chargeFull=1` |
| ② charge | `charge:charge-shot` | 名字 `Charge_Shot`（`tests/assets/test-dungeon/weapons.json`、`weapon-manifest.tsv` 记录） | 同上 | 同上 | 同上 | 同上 |
| ② charge | `charge:railgun` | 名字 `Railgun`（同上）；**名字对不上时回退机制谓词**：充能枪里"释放的弹丸带 `PierceProjModifier`"（穿透=wiki 口径的 railgun 机制），再退到"未被认领的最长 `LongestChargeTime`" | 同上 | 同上 | 同上 | 同上（本 build 若没有这种枪 ⇒ declared-gap `no-capability`，见 §3） |
| ② charge | `charge:multi-level` | 谓词：`chargeProjectiles.Count` 最大的充能枪（多级蓄力，如 Heroine/Megahand 系） | 同上 | 同上 | 同上 | 同上 |
| ③ secondary | `secondary:missile` | 名字 `Missile_Launcher`（multipart + `SpawnProjModifier`） | 同上 | 单次扣扳机（Charged 枪自动走"等蓄满"） | **父弹命中/消失后**新出现、带原生 `SpawnedFromOtherPlayerProjectile`、**且是"可被看见的子弹"**的那颗：必须有 collection、renderer enabled、alpha>0，并在**快照后仍存活 ≥0.2s**（`ShotClassDurableChild` + settle）。第 11 轮的 `InstantlyDamageAllProjectile` 是**一帧即 `DieInAir()`** 的范围伤害载体（`decompiled/InstantlyDamageAllProjectile.cs` 的 `Move()` 末尾），不算子弹 | visible + `spawnChild=1` |
| ③ secondary | `secondary:in-flight` | 谓词：`SpawnProjModifier.spawnProjectilesInFlight`，得分 = **冷却越短越高**（`1+round((6-clamp(cooldown,0,6))*4)`），再加 on-die(3)/on-collision(2)。依据：`SpawnProjModifier.Update()` 只在**父弹存活满 `inFlightSpawnCooldown` 秒**后才生成子弹，第 11 轮选中的 `Urn_Gun` 冷却 2.0s 而父弹 ~1s 就没了 ⇒ 原生子弹**从未存在**（`target=/-`、父弹本身 `frames=58` 已进 0x77） | 同上＋**staging**：装配后把该实例的 `inFlightSpawnCooldown` 改成 `ShotClassInFlightCooldown=0.15s`（只动夹具自己的克隆，日志 `SHOTS-CLASS staged ... was=2 now=0.15`）；被测机制是"子弹可见"，不是武器计时 | 同上 | 同上 | 同上 |
| ③ secondary | `secondary:on-death` | 谓词：`SpawnProjModifier.spawnProjecitlesOnDieInAir`（3） | 同上 | 同上 | 同上 | 同上 |
| ③ secondary | `secondary:collision` | 谓词：`UsesMultipleCollisionSpawnProjectiles \|\| numberToSpawnOnCollison > 1`（2） | 同上 | 同上 | 同上 | 同上 |
| ④ summon | `summon:tiger` | 谓词：模块弹丸（或其被引用的子预制体）带 `SummonTigerModifier`（Bait Launcher 系） | 同上 | 单次（Charged 则满蓄释放） | **召唤物开出的那颗**：新出现且类型是 `TigerProjectile` | visible（并记录其 owner 是谁） |
| ④ summon | `summon:bee` | 谓词：`ReferencedProjectiles` 里出现 `BeeProjectile`（Bee Hive 系） | 同上 | 同上 | 类型 `BeeProjectile` 的那颗 | visible |
| ④ summon | `summon:shark` | 谓词：`ReferencedProjectiles(gun)` 里出现 `SharkProjectile`（Compressed Air Tank 系）。该遍历**反射**读模块弹丸 prefab 上**所有组件**的 `Projectile`/`Projectile[]` 字段（2 层），所以挂在非 `SpawnProjModifier` 组件上的 summon 标记也能找到；本 build 若没有枪引用它 ⇒ declared-gap `no-capability` | 同上 | 同上 | 类型 `SharkProjectile` 的那颗 | visible |
| ④ summon | `summon:foreign-owner` | 不解析武器（`route=scan`） | 不装配 | 不发火：在活世界上扫 1.5s 的 `StaticReferenceManager.AllProjectiles` | 统计 `Owner != PrimaryPlayer` 的弹丸 | **declared-gap**：允许 `RED(no-capability)` / `RED(owner-not-shooter)`，见 §3 |

**同一个 stage = 四个 slot 同时进行**：4 个 stage × 4 条 entry = 16 条武器；
每个进程发自己那条、并对另外三个 slot 各写一行"观察端读数"。stage-4 的那条 `scan` 只由持有它的那个 slot 写行（不做观察端判据）。

**观察窗的时序**（弹丸寿命决定了它必须这么写）：一次击发的弹幕快照很少（实测 BSG 整条命 `frames=1`，产品侧
回放把它从 ≈0.75s 提到 ≈0.95s），所以三个远端 slot 用**同一个观察窗**并行采样（`ObserveRemoteClassShots`）：

- **窗口从 `-fired` barrier 那一刻开**（`ShotClassStage` 里紧跟其后的那一句），**硬封顶 6s**
  （`FourPlayerShotsWeapons.cs` 的 `ShotClassWindowSeconds`；全测完就提前关，封顶不会再放）。
- **发射端的行在窗口内轮询**（每两帧读一次小文件，`AdoptShotClassShooterRow`）：② 的子弹只有在父弹命中/炸开/到达
  in-flight 冷却之后才存在，早先"先等完三个 slot 的 shooter 行、再开窗"的写法会让窗口在子弹已经死掉之后才打开
  （上一轮 `secondary:*` 三条全是 `shared=0 samples=0`，就是这个时序造成的）。
- **身份 = 产品自己的 wire 帧（`kind`/`variant`）+ 原生 collection**。上一轮只用 `collection`，而本 build 大部分弹丸
  都在同一张通用图集里，于是"同一 slot 的另一颗弹"也会被认成目标（tiger 那条 `shared=1` 有可能就是这个）。
  帧号（`spriteId`）仍然**不**参与比对——同一发大球 0.65s 内会自己走帧（实测 341→343）。
- **目标选择（第 11 轮修正）**：候选子弹必须"可被看见"——有 collection、renderer enabled、`color.a>0`、且**快照后存活 ≥0.2s**（`ShotClassChildSettleSeconds`）。被丢弃的候选会记 `SHOTS-CLASS discarded ... reason=one-frame-effect`，然后继续轮询。理由：一帧即 `DieInAir()` 的效果载体（`InstantlyDamageAllProjectile`）本来就跨不过产品 50ms 的采集周期，要求它进 0x77 是错的口径。
- **只在复现体真的进了相机视野才测像素**（每帧 `ShotClassOnScreen(position)`，粘性置位）。整个屏幕就是测量区，
  所以"窗口内一次都没进视野"只可能是**在屏幕外生成的弹**（`SummonTigerModifier` 在 `GetOffscreenCell` 生成 tiger）：
  这种情况是**夹具缺口**（`onScreen=0` ⇒ 规则给 `offscreen-window`，runner 打印 `SHOTS-CLASS-GAP`），
  既不是产品绿、也不是产品红。
- **位移判据跨 ≥0.25s 采样（`ShotClassMotionSeconds`）且样本 ≥3 帧**。上一轮是"相邻两帧位移 >0.05 就算动"，于是
  C 端在匹配上目标的第 2 帧就退休，`moving=False` ⇒ 三条 `RED(stale-replica)`（同轮 B/D 对同一颗 BSG
  采到 `samples=91/97 moving=True` 证明那条红是判据太急）。

---

## 1. 判据原文（逐字）

**（a）0x77 弹幕通道的可见性判据——沿用既有口径**
（`FourPlayerShotsScenario.cs` 的 `CheckPlayerShotPixels`，本改动一字未改，并在 `MeasureShotClassRenderer` 中复用同一谓词）：

```csharp
if ((pixel.r > 190 && pixel.g > 150) || (pixel.g > 150 && pixel.g > pixel.r * 1.4f)) lit++;
...
Check(lit >= 2, "slot " + slot + " has actual native-bright projectile pixels in its projected screen region");
```

取样区域（**第 11 轮修正**）：原来是"`renderer.bounds.center` 投影后 ±10px 的 21×21 方块"，但截图发生在位置采样之后 1 帧，快速弹丸已经飞出这个方块 ⇒ 第 11 轮出现"复现体被画、在动、在屏、renderer enabled、`shared=1 moving=1` 却 `lit=0 changed=0`"的行（同一类在别的端量到 316 亮像素）。
现在取样区 = **两帧各自把复现体自身世界包围盒投影到屏幕后的矩形之并集**（`ShotClassScreenRect`，8 角投影 + 3px 余量；退化为空时回退到中心 21×21）——**测量框跟着子弹走**，不再赌它停在原地。产物里 `pixelSource` 变成 `target@WxH` / `slot@WxH`（附上取样框像素尺寸，便于复核）。
差分判据本身不变：同一取样区内隐藏复现体一帧，RGB 和差 >80 的像素数 `>=2`；亮像素判据也不变。

**（b）sprite 载体：原生颜色不落在 (a) 的谓词里时的等价判据**——同一取样区内把复现体隐藏一帧、下一帧差分
（阈值 >80、`>=2`）。本夹具那段循环体**逐字**如下（`tests/FourPlayerShotsWeapons.cs:1741-1744`）：

```csharp
if ((pixel.r > 190 && pixel.g > 150) || (pixel.g > 150 && pixel.g > pixel.r * 1.4f)) lit++;
if (comparable
    && Math.Abs(pixel.r - secondPixels[index].r) + Math.Abs(pixel.g - secondPixels[index].g)
        + Math.Abs(pixel.b - secondPixels[index].b) > 80) changed++;
```

"隐藏一帧再截图"那两步**逐字**取自 `meshes` 夹具（`tests/FourPlayerMeshesScenario.cs:248-250`；
本夹具复用的是**同一技术**，不是同一份函数——同一份函数那种复用发生在 (b') 的 mesh 计数上）：

```csharp
Camera.onPreCull += hide;
yield return new WaitForEndOfFrame();
Texture2D afterFrame = ScreenCapture.CaptureScreenshotAsTexture(1);
```

**（b'）mesh 载体（光束）用 `meshes` 夹具自己的那条判据，而且是**同一份实现**：本改动把它的像素计数从
`CheckMeshPixels` 里抽成 `CountMeshPixels(slot, trail, MeshPixelCount)`（`FourPlayerMeshesScenario.cs`；
`CheckMeshPixels` 改成调用它，判据与阈值一字未改），shots 的 mesh 行直接复用 ⇒ 两份夹具对"mesh 到底画没画出来"
的口径**逐字相同**：按每个 quad 的投影中心 ±2px 取样，把该 slot 的 mesh renderer 隐藏一帧，差分总和 >80 的
样本数 `>= 8`（产物里 `pixelSource=mesh-quads/<样本数>`）。

**（c）位移判据**（与既有 shots stage 同一条）：`(last - first).sqrMagnitude > 0.05f`，取样 ≥2 帧
（观察窗 **6s 硬封顶**、跨 ≥0.25s 采样）。**第 14 轮修正**：位移只对 **sprite 载体**是判据；mesh 载体（光束）
的判定由 meshes 夹具自己的那一条承担（几何存在 + 差分像素 ≥8），位移读数**照记但不门禁**。依据：实测
`beam:flowing`（Super Soaker, gun 10）三个观察端 `travelUnits=0.190 samples=23 observedMs=255`，190 < 0.22
被判"没动"，而同 stage 另三种光束 0.228~0.354 过线 —— 它其实被画得很好（`changedPixels=881 meshVertices=160`），
那只是判据错位（光束的几何本来就可以是静态的）。

**（c'）第 14 轮新增的健壮性口径（判进程不能死）**：复现体会在两帧之间被池化回收/销毁（Unity 假 null ⇒
对已销毁对象取属性抛 `NullReferenceException`）。第 14 轮实测 **B/C 两个进程正是死在
`MeasureShotClassRenderer`/`ShotClassScreenRect` 里**（`Renderer:get_enabled`、`Renderer:get_bounds`），
进程一死 ⇒ 会话塌成 `connections=1` ⇒ stage 3/4 谁都没写出 TSV（`SHOTS-CLASS-NOT-RUN`）。现在所有原生访问
过 `RendererUsable()`（+ try/catch），且"隐藏一帧再截图"改由**手动驱动内层协程**（`yield return` 不能放在
带 catch 的 try 里），任何 Unity 层的抛都降级成具名"没测到"（`pixelSource=none@0x0-visual-destroyed`）。

**（d）规则本体**（`ShotsVisibilityAccounting.Reason`，纯 .NET，两段链条）：
链条按弹丸实际走的顺序取**第一个断点**（所以"产品根本没采到"不会被报成"观察端没画"）。
下面是**顺序转写**（便于读，不是逐字源码；实现 = `tests/ShotsVisibilityAccounting.cs` 的 `Reason`，`tests/ShotsVisibilityCounterexamples.cs` 的 30 条反例逐条钉住它）：

```
!fired                                        -> not-fired
chargeRequired && !chargeFull                 -> charge-not-released            （② 蓄力：必须真的是满蓄释放）
!ownerIsShooter                               -> owner-not-shooter              （④ 召唤物 owner 子类）
presentationJudged && !presented             -> no-replica / no-mesh-geometry （**产品红**，第 14 轮加：本端**从来没拿到过这一发的任何可画复现体**（`presented=0`，不分身份、不看相机）⇒ 队友压根没看到。实测：`charge:charge-shot` gun 328 三个观察端 `presented=0 samples=0`，同窗口里别的 slot 都测得到）
presentationJudged && !onScreen              -> offscreen-window               （**夹具缺口**：复现体**画过了**（`presented=1`）但从没进本端相机视野——注意 `onScreen` 说的是"该 slot 画了东西且在视野内"，不要求身份匹配，所以"画了但身份不对"仍报 `no-replica`，不会被这条缺口吃掉）
carrier == mesh:
    !beamProjectile                           -> carrier-mismatch
    captured                                  -> beam-also-on-sprite            （光束必须**只**走 mesh 通道）
    !presentationJudged                       -> none
    !shared || meshVertices <= 0              -> no-mesh-geometry
    !lit(changed||lit >= 2)                   -> dim-replica
carrier == sprite:
    beamProjectile                            -> carrier-mismatch
    !spriteReady                              -> sprite-not-ready
    !templateResolved                         -> template-unresolved
    !captured                                 -> not-captured                   （没进产品自己的 0x77 表）
    !presentationJudged                       -> none
    !shared                                   -> no-replica                     （观察端没画这颗指定弹）
    !moving                                   -> stale-replica
    !lit(changed||lit >= 2)                   -> dim-replica
```

**runner 的诊断顺序（第 11 轮修正）**：以前某一端的 `RESULT: ... failures=N` 会在 `:656` 直接 `throw "$role failed."`，于是**所有汇总都不打印**（`SHOTS-CLASS-REPLAY` 一行都没有）。现在：
① 该端的失败**立刻**以 `FOUR-PLAYER-ROLE-FAIL <role> <RESULT 行>` 流式打出（不等汇总）；
② 门里的每条 `SHOTS-CLASS*` 行改为**边判边打**（`Emit-ClassEntry`），所以后面某条 entry 抛红时，前面已经打过的行仍在；
③ 角色级失败被记录而不抛出，跑到最后的逐端产品汇总（`FOUR-PLAYER-PRODUCT-SUMMARY`）之后才 `throw "FOUR-PLAYER-FAIL roles=... "`。
`tests/test_shots_class_gate.ps1` 里有一条 `runner-summary-order` 契约检查守这个顺序（并禁止旧的立即 `throw` 回来）。

**产物怎么读**：`verdict=no-replica` 的行，若同一行 `pixelSource=slot`（而不是 `target`），意思是"该 slot 确实画了弹丸、
但画的不是这一类指定的那颗"；`shared=1` 才表示**这一类自己的那颗**在观察端被画出来了。

`presentationJudged=false` 只出现在**发射端那一行**（发射端看不到队友的屏幕，只能判自己这半条链：
`fired` / `chargeFull` / `ownerIsShooter` / `captured` / "mesh 类没有被 0x77 重复占用"）；
**队友到底看没看见，由三个观察端各自的行说了算**——每行 `role=receiver`，各自带 `shared/moving/litPixels/changedPixels/meshVertices/pixelSource`。

**（e）runner 门**（`run_four_player.ps1` 的 `shots` 支）：每个 stage、每个 slot
① 发射端行必须恰好一行、`fired=1`；② `class=charge` 必须 `chargeRequired=1 && chargeFull=1`；
③ `class=secondary` 必须 `spawnChild=1`；④ `class=beam` 必须 `carrier=mesh`；⑤ `class=summon`（非 scan）必须 `selfOwned=1`；
⑥ `class=tiled` 必须真的驱动了产品的平铺捕获分支（`tiledCaptured>=1`，产品计数 `playerShotTiledCaptured` 的窗口增量）；
⑥ `carrier != mesh` 必须 `captured=1`（进过产品 0x77 表，且把 `nrdy/unr/nospr/ownSkip/rxpf/rxsv` 一起打印出来便于归因）；
⑦ 另外三个端对同一 slot/entry 各恰好一行，`entry/gun/carrier` 必须与发射端一致，
`verdict=GREEN && shared=1 && moving=1`，且 `litPixels>=2 || changedPixels>=2`（beam 另加 `meshVertices>=5`）；
⑧ `expect=reported` 的行只允许 `reason ∈ allowed`（且 `scanned>=1`，即确实在活世界上扫过，读数不空转）；
⑨ **declared-gap（`fired=0` + `reason=no-capability`，且该原因在 `allowed` 里）**：不判红，但必须由**三个观察端各自
   写出同一条 declared reading**才算数，runner 打印 `SHOTS-CLASS-GAP ... covered=declared-gap`——静默通过是不允许的
   （`allowed` 里没有它 ⇒ 仍然按"没造出弹丸"抛红）；
⑩ **`RED(offscreen-window)`** 只有在该行 `onScreen=0`（证据列）**且** `offscreen-window` 在 `allowed` 里时才放行，
   同样打印 `SHOTS-CLASS-GAP`；`onScreen=1` 时这条原因不可用（不许拿"没看见"遮掩"画没画"）；
⑫ **第 12 轮补：结构门（与像素门互补）**。像素是"看得见"的终判，结构说明"产品到底建没建、推没推动、在不在屏上"：
   每个观察端在规则判 `GREEN` 时必须同时满足 `shared=1 && onScreen=1 && rendererEnabled=1 && samples>=3 && observedMs>0`
   （否则红 `SHOTS-STRUCT-PRESENCE-FAIL`——身份匹配本身是跨端结构断言：不匹配的复现体在夹具里不会被算成 `shared=1`）；
   `observedMs<250` 记黄 `SHOTS-STRUCT-SHORT`（归因信息，不判红）；
   规则判 `dim-replica`、但结构完整**且夹具连取样区都没有**（`pixelSource=none/@0x0`）时记黄 `SHOTS-STRUCT-ONLY`
   （reported, NOT gated；前提是复现体确实存在，所以产品缺口藏不进来）——这条正是"像素量到 0 但产品其实建了复现体"的正规出口。
⑭ **裁定 3（第 12 轮）：规则红与结构诊断同时成立时，判定取严——以规则红为准**。规则红照旧 `throw`（消息里点名原因码），
   同时先流式打印一行 `SHOTS-STRUCT-NOTE … the rule reds with <reason> and the structure agrees …（this line is attribution only）`；
   两条都在 stdout 里，红/绿只看规则那条。唯一的例外是"规则判 dim-replica + 结构完整 + 夹具**没有取样区**"⇒ 黄
   `SHOTS-STRUCT-ONLY`（那是夹具测量不可得，已在 §1(e)⑫ 写明口径）。
⑮ **裁定 2（第 12 轮）：黄/记账行落盘**。所有黄/记账读数（`TWINS-VISUAL-OUTLINE`/`TWINS-FRAMES-OUTLINE`/`ALT-BOSS-OUTLINE`/
   `SHOTS-STRUCT-SHORT`/`SHOTS-STRUCT-ONLY`/`BOSS-DPSCAP-CLIENT-*` 等）除 stdout 外，还会写进
   `<run>/gate-accounting.tsv`（与 `stutter-summary.csv` 同级）：列 = `run kind source reading`，**每行带 runId 与来源表名**；
   文件只增行、**不改变任何红/绿判定**（门照旧各自 `throw`）。
⑬ **第 12 轮补：`shots-class-summary.tsv` 一致性门**（此表此前只有写、没人读）：四张 stage 表写完之后，
   每端的汇总必须与它们**逐行**一致（`class/entry/slot/gun/verdict/reason` 六列逐字相等、行数相等），否则红 `SHOTS-SUMMARY-FAIL`；
   通过时打印 `SHOTS-SUMMARY <端> rows=N agree row-for-row with the four stage files`。
⑪ 每条 entry 额外打印一行**回放证据**（不参与门禁）：`SHOTS-CLASS-REPLAY ... observedMs=<min..max> samples=<min..max>
   sustained=<n>/3 (criterion: observedMs>=1000 && (lit>=2 || changed>=2); rply=<n> is evidence only)`。

---

## 1(d) 第 12 轮补：红跑也一定有汇总，以及四种红的**归因分层**

### (i) "先汇总、后判红" 的机制（用户裁定）

之前任何一条档位门 `throw` 都会**中断整跑**，于是红跑只剩一行异常：`SHOTS-CLASS-REPLAY`、
`FOUR-PLAYER-PRODUCT-SUMMARY`、`FOUR-PLAYER-FAIL` 三行全都不打印（第 12 轮实测）。现在：

| 环节 | 谁做 | 产物 |
|---|---|---|
| 门的失败 | `run_four_player.ps1` 的 `Add-GateFailure`（shots 支**逐格** try/catch + 整条门链 try/catch） | 失败原文照旧逐字打印；同一条追加进 `<run>/gate-failures.tsv`（列 `run` / `kind` / `source` / `message`） |
| 逐格结论 | 该格的 `SHOTS-CLASS-REPLAY`（**不再被跳过**） | 若该格有接收端判红，额外打 `SHOTS-CLASS-SLOT-FAILED`，**不允许**同格再说 GREEN |
| 汇总 + 最终裁决 | `tests/four_player_verdict.ps1` | 逐端 `product=` 行 → `FOUR-PLAYER-PRODUCT-SUMMARY` → 角色/门失败逐条 → **最后**才 `FOUR-PLAYER-PASS/FAIL` |

**离线反例**：`tests/test_four_player_verdict.ps1`（**24 例**，合成 run 目录、不部署不起游戏），断言
"汇总行一定在 FAIL 行之前"，并覆盖绿色/角色红/门红/产品红/缺端/无 RESULT 行/卡顿摘要顺序。跑法：
`powershell -NoProfile -ExecutionPolicy Bypass -File tests/test_four_player_verdict.ps1` ⇒ `FOUR_PLAYER_VERDICT_TEST 24 cases OK, 0 mismatched`。
红跑事后可重放同一份产物：`tests/four_player_verdict.ps1 -Run <run 目录>`（只读产物）。

### (ii) 四种红的归因分层（判 product 还是 gap）

夹具现在把"没测到"与"画得暗/没在动"写成**不同的读数**：`pixelSource=none@0x0-<原因>`
（`no-visual-at-measure` / `no-mesh-filter`）= 这一次**没有做像素测量**；`moveTarget=unmeasured`
（+ `classSamples=0`）= 连动采样**从没采到本类复现体**。两者都只在**身份结构成立**（`shared=1`、
`onScreen=1`、`samples>=3`、`observedMs>0`）时降为**具名黄**（`SHOTS-STRUCT-ONLY` + 记账行），
**永远不会变绿**；其余一律按规则红。

| 观测量 | 抓哪些行/列 | 期望值 | product / gap |
|---|---|---|---|
| `stale-replica`（如 `secondary:in-flight`） | receiver 行 `moving=` `moveTarget=` `classSamples=` | `moveTarget=class` 且 `moving=1` | `moveTarget=class` + `moving=0` ⇒ **product**（类复现体被采到 >=0.25s 却位移 <0.22 格 ⇒ 位置没被更新）；`moveTarget=unmeasured` ⇒ **夹具 gap**（具名黄） |
| `dim-replica`（如 `secondary:on-death`） | receiver 行 `from=` `lit=` `changed=` | `from=target@WxH`（或 `mesh-quads/N`）且 `lit>=2` 或 `changed>=2` | `from=none@0x0-*` ⇒ **夹具 gap**（测量时复现体已退场 ⇒ 没测到，具名黄）；有真实测量值但 `lit<2 且 changed<2` ⇒ **product**（画得暗/没画） |
| beam（`carrier=mesh`） | receiver 行 `carrier=` `changed=` `mesh=` `from=` | `carrier=mesh`、`changed>=8`、`mesh>=5`、`from=mesh-quads/N` | `from=mesh-quads/N` 且 `changed<8` 或 `mesh<5` ⇒ **product**（几何没到/太薄）；`from=none@0x0-no-mesh-filter` ⇒ **夹具 gap** |
| dim 类综合 | 上面两组 + shooter 行 `fired=` `chargeFull=` `captured=` `nrdy/unr/nospr/ownSkip` | shooter 行必须 `fired=1`、命中类 `captured=1`、蓄力类 `chargeFull=1` | shooter 行的红**先于**接收端（规则顺序 `not-fired → charge-not-released → owner-not-shooter → sprite-not-ready → template-unresolved → not-captured → …`），所以"接收端 gap"绝无可能掩盖 shooter 侧的产品红 |

**红-capable 自检（这些判据真的能红）**：① 规则层由 `tests/ShotsVisibilityCounterexamples.cs` 的离线反例
（含 `stale-replica`/`dim-replica` 的"必须红"用例）钉住，`tests/run_orphan_counterexamples.ps1` 会跑它；
② "汇总仍然打印"由 `tests/test_four_player_verdict.ps1` 的合成必红 run 钉住；
③ 夹具侧"没测到 ⇒ 具名黄、绝不绿"由 `SHOTS-STRUCT-ONLY` 的前置条件（`shared/onScreen/samples/observedMs`
全成立）与 `SHOTS-CLASS-SLOT-FAILED`（同格不许再说 GREEN）两条断言守住；
④ 真红仍可造：把规则红对应的读数（`moving=0` + `moveTarget=class`，或 `lit=0&changed=0&from=target@WxH`）
手工写进 stage 表，再用 `tests/four_player_verdict.ps1` 重放，会以 `SHOTS-CLASS-FAIL` 收尾。

## 1(e) 第 12 轮补：弹幕**寿命/消失距离**（用户 2026-09-21："联机会不会让弹幕飞一小段就消失"）

### (i) 读数（列名 + 含义，全部来自夹具既有的 stage 表，不新造重复列）

| 列 | 含义 |
|---|---|
| `observedMs` | **就是 `lifeMs`**：本类复现体从第一次被画到最后一次被画的时长（ms）。别名不改名，避免同一个数出现两列 |
| `travelUnits` | 本类复现体**首末采样之间**的位移（世界单位；房间里 1 单位 ≈ 1 格。判据只用比值，单位不影响判定） |
| `classSamples` | 连动/位移采样采到**本类复现体**的帧数（<2 ⇒ 这一格是"没测到"，`moveTarget=insufficient`） |
| `samples` | 该端窗口内的采样帧数（`<3` ⇒ 寿命/位移不可测） |
| `moveTarget` | `class` = 采到本类复现体并跨时间比较过；`unmeasured`/`insufficient` = 没测到 |

聚合产物（`tests/summarize_shot_lifetime.ps1`，runner 的 shots 支调用）：

| 文件 | 列 |
|---|---|
| `<run>/shot-lifetime.tsv` | `stage role slot class entry carrier expect reason verdict lifeMs travel samples moveTarget pixelSource eligible exclusion`（逐格原读数 + 是否可判 + 不可判的原因码） |
| `<run>/shot-lifetime-summary.tsv` | `class role samples lifeMsP50 lifeMsP5 travelP50 travelP5 earlyRetire lifeRatioVsHost travelRatioVsHost`（逐端逐类聚合 + 非主机 vs 主机对照列） |

### (ii) 判据与阈值（写死并给理由）

* **粒度是"同一发弹"**：`(class, slot)` 在**主机端**与**某客户端端**的对照。为什么不按类级池：武器覆盖矩阵就是**一格一把枪**，
  类级池会把四把不同枪的寿命/位移混在一起（枪械差异会伪装成联机差异）⇒ 类级 p50/比值只进 `…-summary.tsv` 与
  `SHOT-LIFE-SUMMARY` 行，**只报不判**。
* **红**：同一发弹在两端**都**可判时，客户端 `lifeMs < 0.6 × 主机 lifeMs` **或** `travelUnits < 0.6 × 主机 travelUnits`
  ⇒ `SHOT-LIFE-RED class=… slot=… host=A client=C hostLifeMs=… clientLifeMs=… lifeRatio=… …`。
  **阈值 0.6 的理由**：本轮之前实测的客户端-主机**帧时**差是 +6.2~8.3 ms p95（约 1.6~1.9 倍），而寿命/位移的采样量化
  误差只有一帧 ≈16 ms（折算到 ≥600 ms 的飞行上 <3%）⇒ 砍掉 40% 远超抖动，0.6 既不会在抖动边界上红，又能抓住"飞一小段就没了"。
* **黄/记账（绝不红，也绝不绿）**：单元不可判（`life-not-measured`、`insufficient-motion-samples`、`travel-not-measured`、
  `no-travel-column-legacy-run`）、声明缺口/扫描格（`declared-gap-or-scan`）、规则已红的格（`rule-red-or-gap:<reason>`，
  那是可见性门的事）、类目在排除表里（见 (iv)）、主机端就是作者（`host-is-author-or-missing`）、主机读数为 0（`host-zero-reading`）。
  每条都打 `SHOT-LIFE-ACCOUNTED …` 并写进 `<run>/gate-accounting.tsv`。
* **与既有判据的关系**：这条**只加维度**，不动任何"可见性终判"的阈值（像素 ≥2 / 结构 `shared/onScreen/samples/observedMs`）；
  它读的是同一批列，只是把"活多久、飞多远"变成可判读数。

### (iii) 离线反例（能红）

* `tests/test_shot_lifetime_gate.ps1`（合成 stage 表，不部署不起游戏）：健康 ⇒ `SHOT-LIFE-OK`；**客户端寿命打到主机 40%** ⇒
  `SHOT-LIFE-RED … lifeRatio=0.4` 且 exit 1；**位移打到 32%** ⇒ `SHOT-LIFE-RED … travelRatio=0.32`；样本仅 1 帧 ⇒ **黄不红**；
  主机即作者 / 排除项 / 声明缺口 / 规则红 ⇒ 各自具名记账；缺表 ⇒ `SHOT-LIFE-NOT-RUN`。
* 作者自查（等效证据，跑在 `build/next-round/shot-lifetime-probe/`）：同一份合成 run 里 C 端寿命 360/900、D 端位移 4.0/12.5
  ⇒ **两行 `SHOT-LIFE-RED` + exit 1**；把 D 端位移改回 ⇒ 只剩一行 ✓。

### (iii-b) 存活语义（第 12 轮与 `WorldAppearanceSync` 核对的**原生事实**，直接影响会不会误判）

* **"消失"有两种落地，"还在不在"不能只看 `!= null`**：①**池化回收** = `SpawnManager.Despawn` →
  `PrefabPool.DespawnInstance`（`BroadcastMessage("OnDespawned")` + `SetActive(false)`，
  `decompiled/PathologicalGames/PrefabPool.cs:154-156`）⇒ **引用仍非 null**，只是 `activeInHierarchy=false`、
  `Owner=null`、`specRigidbody.enabled=false`；②组件销毁（`DestroyComponent`/`BecomeDebris`）⇒ Unity 假 null。
  ⇒ 夹具的"这端还在画吗"现在**必须**查 `activeInHierarchy`（+ renderer `enabled`）；本轮的实现就在
  `RemoteClassShotVisual`/`AnyRemoteClassShotVisual`/`ShotClassMeshFilter` 三处（**修之前只看 `!= null`**，
  那会把池化回收当成"还在" ⇒ 寿命被高估 ⇒ 本判据**假绿**）。
* **主机侧有两种"合法提前消失"，属原生预期**：①`baseData.range` 距离用完（`decompiled/Projectile.cs:1416-1424`，
  在移动前判定）；②出界 5 秒计数器（`decompiled/Projectile.cs:1116-1123`）。⇒ 它们**不许**被当缺陷：
  本判据的对照是"同一发弹的**复现体**在各端"（四端同样复现主机那次回收 ⇒ 比值不受影响）；
  若将来量作者端**原生**寿命（现阶段是缺口），这两类必须单列成 `native-expected` 而不是红。
* **客户端副本不受 ①② 影响**：复现体不跑原生 `Projectile.Update`（`src/EtgMultiplayerProjectiles.cs:165-168`
  的 `NetworkProjectileUpdate` 前缀），且 `Projectiles.cs:948` 把除 `Projectile`/`SpeculativeRigidbody`/
  `tk2dBaseSprite` 外的 MonoBehaviour 全 `enabled=false`；`OrbitProjectileMotionModule` 的 `lifespan` 是
  **模块级**、默认 -1=无限（`decompiled/OrbitProjectileMotionModule.cs:44/137`）。
  ⇒ **客户端副本的任何提前消失 100% 是 mod 侧路径** —— `SHOT-LIFE-RED` 行里已把这条归因写死。
* `Owner == null` **不会**让原生弹丸提前终止（无此判据），复现体的 `Owner=null` 只为伤害归属服务。

### (iv) 残余：必须显式排除或单列的类目（照实声明）

| 项 | 处理 | 理由 |
|---|---|---|
| `secondary:on-death` | 排除（`design-spawn-and-die`） | 子弹出生的**前提**就是父弹死亡 ⇒ 它的寿命不是"飞行寿命"，与飞行类不可比 |
| `carrier=mesh`（光束） | 排除（`carrier-not-flight-driven`） | 光束持续时长由按住时长/权威决定，几何由 `meshes` 夹具判；这里只报不判 |
| `summon:foreign-owner` | 自然排除（`declared-gap-or-scan`） | `Fire=scan` 的声明缺口，本来就没有实例 |
| 作者端自己的**原生**寿命/位移 | **未测**（`host-is-author-or-missing`） | 夹具只发布作者的身份/捕获事实，不采作者本机原生弹的寿命 ⇒ 主机自己发的那一发没有主机对照，**这是明确的缺口**，读数落盘但不判红 |
| 一帧即死的范围伤害载体 | 记账（`life-not-measured` / `insufficient-motion-samples`） | 天然短命 ⇒ 不判红；若将来真的把"存活 0 帧"当缺陷，需要另立一条判据 |

### (v) 下一轮抓什么行

`SHOT-LIFE-SUMMARY class=… end=… lifeMsP50=… travelP50=… lifeRatioVsHost=… travelRatioVsHost=…`（逐端逐类读数与对照）、
`SHOT-LIFE-RED …`（哪一发被截断、截到多少）、`SHOT-LIFE-ACCOUNTED …`（为什么没判）、`SHOT-LIFE-OK/FAIL`（总判），
以及产物 `<run>/shot-lifetime.tsv`（逐格原读数 + `exclusion` 原因码）与 `<run>/shot-lifetime-summary.tsv`。

## 2. 跑法与产物

```powershell
# 一次四端实跑（shots 场景）
cd <repo>\multiplayer_mod
powershell -NoProfile -ExecutionPolicy Bypass -File tests/run_four_player.ps1 -Scenario shots -TimeoutSeconds 400

# 弱网档（同一套判据，加丢包/延迟）
powershell -NoProfile -ExecutionPolicy Bypass -File tests/run_four_player.ps1 -Scenario shots `
  -LatencyMs 120 -JitterMs 40 -PacketLossPercent 3 -TimeoutSeconds 400
```

判断标准是 runner 的退出码 + 它打印的 `VERIFIED ...`：
任何一条 `SHOTS-CLASS-FAIL ...` 都会 `throw`（红），并在同一行给出 entry/枪/原因码/读数。

**产物**（`build/four-player/<runId>/<role>/`）：

| 文件 | 内容 |
|---|---|
| `shot-class-<1..5>.tsv` | 该进程这一 stage 的**全部行**：自己那行（`role=shooter`）+ 它判的另外三个 slot（`role=receiver`）。**50 列**，列名见 `FourPlayerShotsWeapons.cs:ShotClassHeader`（枪/名字/解析路线/发火方式/期望/carrier/目标弹类型与贴图/**产品 10 个计数器**/`captured`/`frameKind`/`frameVariant`/`shared`/`moving`/`litPixels`/`changedPixels`/`meshVertices`/`scanned`/`foreignOwners`/`samples`/`observedMs`/`onScreen`/`rendererEnabled`/`verdict`/`reason`）。新增四列语义：`samples`=窗口内该 slot 被采样的累计帧数；`observedMs`=该 slot **自己那颗**复现体被画出来的时长（首末采样时刻之差，ms）；`onScreen`=窗口内是否曾进入相机视野；`rendererEnabled`=测量时刻 renderer 是否 enabled |
| `shot-class-<1..5>-shooter.tsv` | 发射端在发火后**立刻**发布的那一行（观察端靠它拿到"这一条到底该是哪把枪的哪张贴图"，不靠猜） |
| `shots-class-summary.tsv` | 16 条 entry × 每端一行的小结（class/entry/slot/gun/name/route/expect/verdict/reason） |
| `shot-class-<n>.png` | 该 stage 的**观察窗内**截图（每端自己那张；判"看得见"用的是像素读数，图只做人工复核） |
| `result.log` 新增行 | `SHOTS-CLASS staged ... inFlightSpawnCooldown was=/now=`（in-flight 的 staging）；`SHOTS-CLASS discarded ... reason=one-frame-effect`（候选子弹一帧即死，已丢弃重找）；`SHOTS-CLASS-GAP ...`（declared gap） |
| `shot-class-complete.ok` | 该端的武器类 stage 全部跑完（四端 barrier；裁决在这个 barrier 之后，红读数不会把别的端卡在 barrier 上） |
| `result.log` | `SHOTS-CLASS stage=... / equipped ... / shooter ... / receiver ... / scan ...` 逐行读数 |

日志 grep 建议（每条 entry 一行）：

```powershell
Select-String -Path build\four-player\<runId>\*\result.log -Pattern 'SHOTS-CLASS (stage|equipped|shooter|receiver|scan)'
```

**拿到新产物先看这四件事**（按当前产品侧修复后的预期读数）：

| 看哪里 | 期望 | 含义 |
|---|---|---|
| shooter 行的 `frames` / `rply` | 短命弹（BSG）应看到 `frames` 从 1 涨到 ≈3~5 且 `rply>0` | 产品侧做了"结束后 0.2s 内有界回放最后一帧"，弹丸在接收端活得更久 |
| shooter 行的 `nrdy/unr/nospr/ownSkip/beamSkip/rxpf/rxsv` | 与失败原因码对齐（例：某条红=not-captured，就看这几个里谁涨了） | 产品自己的"为什么没进 0x77"分项计数 |
| 产品诊断行 `shots=…`（`BepInEx/plugins/etgm_logs` 或 player.log） | `:rply>0`、`:rxpf==0`、`:rxsv==0`、BSG 的 `:nospr==0` | 端到端回放/解析没有退化；`:nospr>0` 点名 `gun=21` 说明该弹体不是 `tk2dSprite`，需要协议扩展（属待裁定项） |
| receiver 行 | `shared=1 moving=1`、`samples>=3`（跨 ≥0.25s）、`onScreen=1`、`litPixels>=2`（sprite）或 `changedPixels>=8`（beam，`pixelSource=mesh-quads/N`） | 队友屏幕上这一颗**这一类自己的**弹真的被画出来、在动、有像素 |
| **回放判据**（`SHOTS-CLASS-REPLAY` 行） | 至少一个观察端 `observedMs>=1000 && (lit>=2 || changed>=2)`；`rply>0` 只作证据 | "产品侧有界回放让短命弹在接收端活得够久"是**能从产物直接读出来**的结论（上一轮 BSG：B/D `samples=91/97 lit=320/294`，单帧弹不可能活过 1s，这才是回放生效的正面证据） |

---

## 3. 覆盖不到的部分：**缺什么能力**（不假装覆盖）

0. **两类"declared gap"（本轮新增的显式读数，都不是产品红）**：
   - **本 build 解析不到该类武器**（`route=unresolved`）：entry 仍在，行写 `fired=0 / reason=no-capability`，
     三个观察端也必须写同一条 reading，runner 打印 `SHOTS-CLASS-GAP ... covered=declared-gap`；
     `allowed` 里没有这条原因时依旧抛红，所以"某把枪从数据库里消失"不会静默通过。
   - **复现体整个窗口没进相机视野**（`presented=1 && onScreen=0`）：行写 `reason=offscreen-window`，同样
     `SHOTS-CLASS-GAP`。本 build 的已知触发者是 tiger（`SummonTigerModifier` 在屏幕外生成）。
     **第 14 轮收紧**：这条缺口现在**必须**有 `presented=1`（本端确实拿到过可画的复现体）；只有 `onScreen=0`
     而 `presented=0` 时，规则给的是 `no-replica`/`no-mesh-geometry`（**产品红**）——"产品压根没送来"再也
     不能借"相机没看见"过关。runner 缺口分支也同时要求 `presented=1`（`offscreen-without-presentation-is-refused`
     这条自检钉住它）。

1. **④ 召唤类里"Owner 不是玩家"的那个子类 = 本夹具**覆盖不到**，已显式声明为缺口**
   （entry `summon:foreign-owner`，`expect=reported`）：
   - 现状：产品在 `CaptureLocalPlayerShot` 里对 `projectile.Owner != GameManager.Instance.PrimaryPlayer` 直接 return
     （`src/EtgMultiplayerPlayerShots.cs:207`，并有自己的计数器 `playerShotForeignOwner`）。
   - 但**枪打出来的召唤弹都不属于这个子类**：`SummonTigerModifier.ShootSingleProjectile` 里
     `component.Owner = base.projectile.Owner`（玩家），`BeeProjectile`/`SharkProjectile` 是枪自己的模块弹丸（owner 也是玩家），
     `SpawnProjModifier` 的子弹同样 `Owner = p.Owner`。真正的"非玩家 owner"来自**被动/主动道具召唤出来的同伴 AIActor**
     （Wolf / Sack Knight / Cucco / R2G2 这类 `CompanionController`/`AIActor`，用 `AIBulletBank` 开火）。
   - **缺的能力**：①在 shots 这段 first-floor 场景里**装配一个会开火的同伴道具**（现在夹具只会装枪）；
     ②同时**放一具活敌人**当靶子（同伴才会开火）——而 `RunCombatScenario` 之后有
     `Check(Math.Abs(TotalDamage() - 60d) < 0.001d)` 的伤害记账判据，任何额外伤害都会把它打红，
     所以"给同伴放靶"需要先决定怎么把这份伤害从既有判据里排除（改协议？还是让同伴打一个不记账的假目标？**尚未裁定**）。
   - 因此这一段**用两条机械证据顶住**：(i) `summon:foreign-owner` 的 scan 行（活世界扫描 + `scanned/foreignOwners`，
     真出现非玩家 owner 弹丸时按同一规则判 `owner-not-shooter`）；(ii) game-free counterexample
     `counterexample: a projectile owned by the summoned actor is RED as owner-not-shooter`（§4）。
2. **爆炸/范围表现（R6）不在 0x77 协议内**：BSG 的"最大距离后全房间 70×2 爆炸"、RPG 类爆炸的**表现**本轮没有任何判据
   （协议只有 `0x77` 帧 + `0x78` 结束 + `0x71-0x73` SkyRocket）。本夹具判的是**弹丸本体**（可见/会动/有原生亮像素），
   不是爆炸；要覆盖爆炸表现得先决定是否新增爆炸 FX 消息（**未裁定**）。
3. **tiled sprite 的形态**：`playerShotTiledCaptured` 只作为读数记录（BSG 这类的弹丸可能是 `tk2dTiledSprite`，
   接收端画的是**非平铺**的一帧 sprite）。"形状对不对"没有判据（既有 shots 口径只判"亮像素/差分像素 ≥2"）。

---

## 4. red-capable 自检：怎么证明判据真的能红

**(1) 30 条 game-free 反例，每条只改坏一个字段**，断言规则必须给出**那一个**原因码
（`tests/ShotsVisibilityCounterexamples.cs`；`shots` 场景开场用 `Check` 逐条跑一遍，规则异常会立刻让这一轮红）：

| 反例 | 断言 |
|---|---|
| 健康 sprite 弹 | GREEN |
| 亮像素只有 1 | `dim-replica` |
| 满蓄但没释放 / 释放了但没满蓄 | `charge-not-released` |
| owner 是召唤物 | `owner-not-shooter` |
| 产品没采到 | `not-captured`（且**不是** `no-replica`——第一个断点优先） |
| sprite 没有 collection / 模板解析不出 | `sprite-not-ready` / `template-unresolved` |
| 观察端没画 / 画了不动 | `no-replica` / `stale-replica` |
| 光束没走 mesh / 几何为空 / 又被 0x77 采了一份 | `carrier-mismatch` / `no-mesh-geometry` / `beam-also-on-sprite` |
| 发射端那行（`presentationJudged=false`） | 采到=GREEN；没采到=`not-captured`；beam 只看"没被 0x77 重复占用" |
| mesh 几何低于 meshes 夹具自己的 8 像素阈值（同一判据、同一阈值） | `dim-replica`；达到 8 即 GREEN |
| 从未 staged 的类（`Verdict(null)`） | `RED(not-fired)`，永不为 GREEN |
| 窗口内没进过视野（`onScreen=false`、`presented=true`，且 `shared=false`） | `offscreen-window`（夹具缺口，**不是** `no-replica`） |
| **`presented=false`（产品从没把这一发交给本端）** | sprite ⇒ `no-replica`；mesh ⇒ `no-mesh-geometry`（**产品红**；第 14 轮新增两条反例，正好把"产品没送"与"相机没看见"分开） |
| 进过视野（`onScreen=true`）但像素不够 / 没画 | `dim-replica` / `no-replica`（产品红；缺口的边界到此为止） |
| 同一颗缺失但**在视野内**（`onScreen=true`） | 仍然是产品侧的 `no-replica`（`onScreen` 由该 slot 的**任意**复现体置位 ⇒ "画了别的东西"也算在视野内） |
| 发射端行（`presentationJudged=false`）+ `onScreen=false` | 仍是 GREEN/`not-captured`，**不受观察端视野状态影响** |

**(2) 离线跑这 30 条（不启动游戏）**：

```powershell
cd build\shots-rule-check   # 或任意临时目录
copy <repo>\multiplayer_mod\tests\ShotsVisibility*.cs .
# RuleRunner.cs 就是 8 行 Main：ShotsVisibilityCounterexamples.Run(Check) → 打印 PASS/FAIL
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -nologo -codepage:65001 -langversion:5 `
  -out:RuleRunner.exe RuleRunner.cs ShotsVisibilityAccounting.cs ShotsVisibilityCounterexamples.cs
.\RuleRunner.exe
# 实测（第 14 轮重跑）：SHOTS-RULE: all counterexamples verified passed=30（exit=0）
```

**(3) 变异测试（证明反例不是空转）**：把规则里
`if (!reading.captured) return NotCaptured;` 这行删掉再跑 ⇒ 立刻 3 条反例红
（`not-captured` 两条 + 发射端那条），实测 `SHOTS-RULE: 3 FAILED / 24 passed`（exit=1）。

**(4) runner 门自己也能红/也能报缺口**：**可重跑的离线测试** `tests/test_shots_class_gate.ps1`
（它自己在运行时从 `run_four_player.ps1` 里按两个 marker 抽出门那一段、写成临时脚本再喂合成产物，
所以**不存在手抄漂移**；产物是合成的 50 列 TSV）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/test_shots_class_gate.ps1
# 实测（第 12 轮末重跑）：SHOTS-GATE 39 cases OK, 0 mismatched（exit=0）
# 用例数随门扩充而增长（23 → 32 → 39），以当次输出为准，别把这个数字当常量。
```

| 合成的产物 | 门的结论（实测逐字） |
|---|---|
| 全绿（4 stage × 4 slot：charge 满蓄 / secondary `spawnChild=1` / beam 走 mesh 且 `changedPixels=40` / summon `selfOwned=1`） | `PASS`（并打出 `covered=visible receivers=3`） |
| 某观察端 `verdict=RED(no-replica)`（`shared=0`） | `... seen from C is RED(no-replica)` |
| `litPixels=1 && changedPixels=0` | `... has neither >=2 native-bright pixels nor >=2 screen-difference pixels` |
| beam 行 `changedPixels=3`（低于 meshes 阈值 8） | `... contributes only 3 mesh pixels (the meshes criterion needs >=8; ...)` |
| beam 行 `meshVertices=0` | `... carries no mesh geometry (vertices=0)` |
| `moving=0`（复现体不动） | `... is GREEN but shared=1 moving=0` |
| `chargeFull=0`（没等到满蓄） | `... did not reach a full charge release` |
| `spawnChild=0`（不是父弹生出来的那颗） | `... measured a projectile the parent did not spawn` |
| summon 类 `selfOwned=0` | `... the summon's projectile is not owned by the shooter` |
| `captured=0`（没进产品 0x77 表） | `... never entered the product's own 0x77 table` |
| beam 类 `carrier=sprite` | `... did not take the mesh channel` |
| 某观察端枪号与发射端不一致 | `... judged entry=... gun=99 carrier=sprite instead of ...` |
| 某一端少一个 stage 文件 | `SHOTS-CLASS-NOT-RUN D wrote no shot-class-3.tsv` |
| `expect=reported` 行写了 `allowed` 之外的原因 | `... declared a reported reading but wrote verdict=...` |
| `expect=reported` 行 `scanned=0` | `... scanned no live projectile, so its declared gap is vacuous` |
| **⑨ declared-gap（`fired=0`+`no-capability`，三端 adopt）** | `PASS` + `SHOTS-CLASS-GAP ... covered=declared-gap` |
| **⑨ 但某观察端没 adopt（写 `RED(not-fired)`）** | `... seen from C is RED(not-fired) instead of the declared no-capability` |
| **⑨ 但 `allowed` 里没有 `no-capability`** | `... created no native projectile`（缺口不许静默过） |
| **⑩ `RED(offscreen-window)` + `onScreen=0`** | `PASS` + `SHOTS-CLASS-GAP ... reason=offscreen-window` |
| **⑩ `RED(offscreen-window)` 但 `onScreen=1`** | `... seen from C is RED(offscreen-window)`（这条原因不许被滥用） |
| 回放证据行 | `SHOTS-CLASS-REPLAY ... sustained=3/3`；把某端 `observedMs=200` ⇒ `sustained=2/3`（**只作证据，不放行/不放红**） |
| **结构门**（第 12 轮）：`verdict=GREEN` 但 `samples=1`（复现体没被追踪到） | `SHOTS-STRUCT-PRESENCE-FAIL ... carries no drawn replica to judge: shared=1 onScreen=1 renderer=1 samples=1 observedMs=0 ...` |
| **结构门**：`verdict=GREEN` 但 `onScreen=0` | 同上（`onScreen=0`） |
| **结构黄**：`verdict=RED(dim-replica)` + 结构完整 + `pixelSource=none/@0x0` | 放行 + `SHOTS-STRUCT-ONLY ... reported, NOT gated` |
| **结构黄的反例**：同一形状但 `shared=0`（复现体不存在） | 仍然红（`SHOTS-CLASS-FAIL`，规则的原因码）——缺口藏不住 |
| **汇总门**：改动 `shots-class-summary.tsv` 任一行的 `verdict`/`entry` | `SHOTS-SUMMARY-FAIL <端>'s summary row 0 disagrees with the stage files on verdict: summary=… stage=…` |
| **汇总门**：健康数据 | `SHOTS-SUMMARY <端> rows=64 agree row-for-row with the four stage files` |
| （第 11 轮新增）runner 诊断顺序契约 | 源码里 `FOUR-PLAYER-ROLE-FAIL` 必须早于 `FOUR-PLAYER-PRODUCT-SUMMARY`、后者早于 `FOUR-PLAYER-FAIL roles=`，且旧的立即 `throw "$role failed."` 必须不在 ⇒ `OK`（否则 `MISMATCH`） |

**(5) 实跑侧的"红"是真的可红（不是靠上面反例撑着）**：
`-Scenario shots` 里每一条 entry 的观察端行都是**真像素读数**；把产品对应通道关掉（例如
`EtgMultiplayerPlayerShots.cs` 的捕获改写、或 `0x79` 那一支停发）就会在该 entry 上出现
`not-captured` / `no-mesh-geometry`，runner 直接 `throw`。既有 `DropFirstPlayerShot`（丢第一帧/第一个结束包）
仍是同一支里的注入点。

---

## 5. 离线自检（本改动实测）

| 检查 | 命令 | 结果 |
|---|---|---|
| 全表编译（含 `meshes` 夹具的 `CountMeshPixels` 抽取） | `powershell -File multiplayer_mod/build/compile-fixture-check.ps1`（`csc -langversion:5` 编译 `tests/r1-fixture-sources.txt` 全表） | **`FIXTURE-COMPILE exit=0`**；全表 11 条 warning（**全部**是既有文件的历史 warning），**新增 0 条**（`Shots*` / `FourPlayerShotsWeapons.cs` 无 warning） |
| runner 门（第 14 轮 +7 例、第 16 轮 +7 例：`presented` 分离、光束位移非判据、NOT-RUN 继续+带 result.log 尾巴、左侧视野外测量具名、短命复现体、scan 条目的三条契约） | `powershell -File tests/test_shots_class_gate.ps1` | `SHOTS-GATE 53 cases OK, 0 mismatched`（exit=0） |
| 规则反例（离线可执行） | 见 §4(2) | 第 14 轮重跑：`passed=30`（exit=0）；变异（删掉 `presented` 断点）⇒ `SHOTS-RULE: 2 FAILED / 28 passed`（exit=1，正好是两条"产品压根没送来 vs 夹具缺口"的反例）；删掉 `not-captured` 断点 ⇒ `3 FAILED / 24 passed`（第 12 轮的记录） |
| runner 解析 | `[Parser]::ParseFile('tests/run_four_player.ps1')` | `PARSE-OK`；逐行括号深度回到 0；文件仍是 **BOM + CRLF** |
| runner 门（抽出来喂假产物） | `powershell -File tests/test_shots_class_gate.ps1` | **`SHOTS-GATE 53 cases OK, 0 mismatched`（exit=0，第 16 轮；第 14 轮是 46）**：健康、declared-gap（`no-capability`/`offscreen-window`）、结构黄（`SHOTS-STRUCT-ONLY`/`SHOTS-STRUCT-SHORT`）、汇总一致，以及 20+ 例各自被对应判据拦下（含第 12 轮的结构门与汇总门） |
| Boss 档跨端门（第 12 轮新增，见 `four_player_boss_cases.md` §2.4） | `powershell -File tests/test_bosscase_gates.ps1` | **`BOSSCASE-GATES 25 cases OK, 0 mismatched`（exit=0）**；并在**真实归档跑局**上实跑过：`20260920-232705-646`（twins 三张表全 PASS，`drift=0.000%`）与 `20260920-232828-615`（gorgun 原序列 PASS、`DPS-CAP` PASS） |

> 按本轮纪律**没有** build/deploy/跑 runner/起游戏（另有验收轮在跑）；runner 那 15 处 `SHOTS-CLASS-FAIL`
> 的可达性由 `ParseFile` + 括号深度扫描 + 分支结构未改（仍挂在同一条 `elseif ($Scenario -eq 'shots')` 里）保证，
> 且**新分支的逻辑已被 `tests/test_shots_class_gate.ps1` 逐例跑过**（它执行的就是 runner 里那一段源码）；
> 实跑结论留给验收轮。

---

## 5b. 第 14 轮：三处红跑暴露的**判据/夹具**缺陷（已修，实跑复核留给验收轮）

第 14 轮 shots 档（`20260921-022651-067`，gates=3）三条红的裁定与修法：

1. **`beam:flowing`（Super Soaker, gun 10）`is GREEN but shared=1 moving=0 samples=23 observedMs=255`** ⇒ **判据口径**。
   三个观察端都读到 `travelUnits=0.190`（>0.22 才算"动"），而同 stage 另三种光束 0.228~0.354 过线；它其实被画得很好
   （`changedPixels=881`、`meshVertices=160`）。**修法**：`moving` 只对 **sprite 载体**是判据；mesh 载体的判定交给
   meshes 夹具自己的那一条（几何 + 差分像素 ≥8），位移照记但**不门禁**（`SHOTS-STRUCT-NOTE` + 记账）。自检用例
   `beam-motion-is-not-a-criterion` / `beam-motion-is-recorded` 钉住它。
2. **`charge:charge-shot`（gun 328, route=name）`RED(offscreen-window)`** ⇒ **不是缺口，是产品红**。
   三个观察端都是 `presented=0 samples=0 renderer=0 pixelSource=none@0x0-no-visual-at-measure`，而同窗口里别的 slot
   都测得到 ⇒ **产品压根没把这一发交给队友**。**修法**：规则里 `presented` 提到 `onScreen` **之前**
   （`ShotsVisibilityAccounting.Reason`；`presented=0` ⇒ sprite `no-replica` / mesh `no-mesh-geometry`），runner 的
   缺口分支同时要求 `presented=1`；类别表的 `allowed` 里**只**声明 `offscreen-window` 这一个缺口码。
   自检用例：`never-presented-is-a-product-red`、`never-presented-reading-travels`、
   `gap-cannot-claim-what-was-never-presented`（+ 规则侧两条反例，删掉 `presented` 断点会红 2 条）。
3. **`SHOTS-CLASS-NOT-RUN A wrote no shot-class-3.tsv`** ⇒ **夹具 bug（进程被抛死）**。
   实测 B/C 的 `result.log`：`System.NullReferenceException … MeasureShotClassRenderer … Renderer:get_enabled` /
   `ShotClassScreenRect … Renderer.get_bounds` —— 复现体在两帧之间被池化销毁（Unity 假 null），抛死进程 ⇒ 会话塌成
   `connections=1` ⇒ stage 3/4 谁都没写 TSV，A/D 卡在 `shot-class-3-judged` 超时。**修法**：所有原生访问过
   `RendererUsable()` + try/catch，隐藏一帧再截图改由**手动驱动内层协程**（`yield return` 不能放带 catch 的 try 里），
   任何 Unity 层抛都降级成 `pixelSource=none@0x0-visual-destroyed`。
   同时把 gate 的 `SHOTS-CLASS-NOT-RUN` 从 `throw` 改成 `Add-GateFailure`（**记录后继续**），并把该端 `result.log`
   的尾巴带进消息；`SHOTS-SUMMARY-FAIL` 也先查文件存在再读（以前是裸的 `Import-Csv` 错误）。
   **副作用修好**：`SHOT-LIFE-*`（`tests/summarize_shot_lifetime.ps1`，读同一批 stage 表）以前一条都没出现过——
   不是没接上，是被这条 `throw` 挡在门外（整支中断 ⇒ 汇总/寿命/VERIFIED 全不执行）。现在它一定会跑。
   另外：本支的 `VERIFIED teammate shots: …` 两条现在**只在没新增门失败时**打印，否则改打
   `SHOTS-CLASS-VERDICT-WITHHELD`（以前"红 + VERIFIED"会同时出现，读起来自相矛盾）。

---

## 5c. 第 16 轮：六条红跑的裁定（判据口径 4 条 / 产品红 1 条 / 门禁口径 1 条）

跑局 `20260921-031321-223`（shots，A 154/155、B/C/D 155/156）：

1. **`charge:charge-shot` / `charge:railgun` `RED(dim-replica)`** ⇒ **判据口径**（不是产品）。
   实测：A 端两行都是 `shared=1 moving=1 onScreen=1 rendererEnabled=1 presented=1`，但
   `pixelSource=target@70x1` / `target@88x1`（**采样框坍成 1 像素高**）、`lit/changed=0`；同一类在
   B/D 端量到 `changedPixels=251/152`（同一类、同一枪）⇒ 那不是"画得暗"，是**测量发生在弹已经离开
   本端视野之后**（投影矩形退化，钳位后只剩 1 行）。**修法**：新增 `ShotClassPixelRegionUsable`，
   采样框不可用（投影退化且中心已出屏）时交 `pixelSource=none@0x0-left-view` 并保留 `lit/changed=-1`
   ⇒ 门按既有的"没测到"路径记**具名黄 + 记账**（`SHOTS-STRUCT-ONLY`），绝不判绿；真正"在视野内画得很
   暗"的复现体照旧红（`dim-replica`）。
2. **`secondary:in-flight` / `secondary:on-death` `RED(stale-replica)`（5 条）** ⇒ **判据口径**。
   实测：复现体只被画了 **18~37 ms**（1~2 帧，`samples=2..4`，例 B 端 `samples=2 observedMs=18`），
   而它们的身份结构完整（`shared=1 presented=1 onScreen=1 rendererEnabled=1 spawnChild=1`）。
   在 18 ms 的跨度上判"没动"没有归因力。**修法**：`reason=stale-replica` 且 `observedMs<250`（夹具自己的
   `ShotClassMotionSeconds`）⇒ 记具名黄（`SHOTS-STRUCT-ONLY ... the replica lived N ms`）+ 记账；
   `observedMs>=250` 却仍不动 ⇒ **照旧红**。身份门槛对短命路径放宽为 `shared/presented/onScreen`
   （不再要求 `samples>=3`——1 帧的复现体不可能采到 3 次）。
3. **`summon:bee` `RED(offscreen-window)`（A/C/D）** ⇒ **产品红（判据错位的部分已修）**。
   三个观察端都是 `presented=0 samples=0 moveTarget=unmeasured`（本端**从来没拿到过**这发的复现体），
   而发射端 `frames=5 captured=1 target=BeeProjectile selfOwned=1`（产品确实采到了 5 帧）。
   它之所以报成 `offscreen-window` 是**同一行里列与判定不一致**：夹具只在采样路径里写
   `Rule.presented`，而"判定"用的是 `Reading.presented` 的**默认 true** ⇒ 规则以为"送来过、只是相机没看见"。
   **修法**：算判定前同步 `reading.Rule.presented = reading.Presented;` ⇒ 这一行从此报
   `RED(no-replica)`（**队友压根没收到这发**，正是本夹具要抓的那类）。**结论**：bee（Bee Hive 系召唤弹）
   在观察端没有复现体 ⇒ 产品侧待查；`offscreen-window` 只有在 `presented=1 && onScreen=0` 时才是缺口。
4. **`stage 4 slot 3: A wrote 0 receiver rows instead of one`** ⇒ **门禁口径**。
   该格是 `summon:foreign-owner`（`fire=scan expect=reported`）——夹具的既定契约是"**scan 条目只有持有它的
   slot 写行**"，A 的 stage-4 只有 shooter+2 receiver（缺 slot 3 的 scan 行）是**正确**的；而门先把
   `fired=0 && reason=no-capability` 认成"本 build 解析不到该类武器"（那条分支要求每端一行）⇒ 误判。
   **修法**：该分支排除 `expect=reported`（scan 条目走 `reported` 分支），并在 `reported` 分支里加**反向契约**：
   scan 条目**不允许**任何观察端行（有人写了就具名红）。

自检用例（`tests/test_shots_class_gate.ps1`，53 例）：`left-view-measurement-is-named`、
`short-lived-replica-is-not-stale` / `-is-not-gated`、`one-frame-replica-with-two-samples-is-not-gated`、
`scan-slot-without-receiver-rows` / `-still-reported` / `-rejects-a-stray-receiver-row`。

---

## 6. 不确定项（跑之前不要当成事实）

1. **BSG 的 id=21 / 名字 "BSG"**：id 来自 wiki（`enterthegungeon.wiki.gg/wiki/BSG`，oldid 63640），
   **未实机核对过**。夹具会按 `id → name → predicate → unresolved` 的顺序解析，并把 `route` 写进产物：
   跑一次 `SHOTS-CLASS stage=shot-class-2 ... route=id|name|predicate|unresolved` 就知道这个 build 的真相。
   既有 `charged-<slot>` stage 只按 id 21 取枪、**没有核对名字**，本 stage 是唯一会报"id 21 到底叫什么"的地方。
2. **② 里 `Charge_Shot` / `Railgun` 的名字**来自仓库既有 manifest（`tests/assets/test-dungeon/weapons.json`、
   早前一轮的 `weapon-manifest.tsv`），不同 build 可能改名 ⇒ 名字对不上时自动回退谓词，产物里 `route=predicate`。
3. **具体哪把枪被选中**由谓词在实机数据库上的**确定顺序**决定（得分相同取数据库顺序靠前者），四端一致由 runner 逐 slot 比对
   （`entry/gun` 必须相同）；预期里我不写死具体名字（除 BSG/Charge_Shot/Railgun/Missile_Launcher 这四个有据可查的）。
4. **③ 的"哪一颗子弹"**：`SpawnProjModifier` 可能一次生成多颗，夹具取**第一颗新出现且带
   `SpawnedFromOtherPlayerProjectile` 的**；子弹太短命时（<2 帧）像素/位移证据会退回到**同一 slot 的另一颗复现体**
   （产物里 `pixelSource=slot` 而不是 `target`）——这时"这颗指定弹有没有被画出来"仍由 `shared` 决定，
   但"它自己动了没有"不是直接读数。**这条口径写在产物里，不会被误读成直接测量**。
5. **`chargeFull` 的"满蓄"是游戏自己的数字**（`m_moduleData[module].chargeTime >= module.LongestChargeTime`），
   不是墙钟猜测；有些充能枪会在 `maxChargeTime` 处**自动发射**，这时 `chargeMode=auto-max(<chargeTime>/<longest>)`，
   规则按"游戏自己放出来的最深一档"判（`maxChargeTime > 0`），原始数字一并写进产物。
6. **beam 类的可见性判据是 mesh 通道**（几何存在 + quad 采样差分 ≥8），
   "四种光束的原生几何/贴图是否正确"仍由 `-Scenario meshes` 那份夹具负责（本 stage 只加"**必须走 mesh 通道、且不得被 0x77 重复占用**"这条不变量）。
7. **短命弹丸**：蓄力/召唤弹的快照可能只有一帧（实测 BSG `frames=1`），复制体寿命由产品侧回放决定（当前 ≈0.95s）。
   观察窗已在结构上并行化并"一见到就测"，但如果复制体在观察窗开始前就消失，读数会是
   `shared=0 / pixelSource=none`——**那是"没测到"，不是"画得很暗"**；`pixelSource` 与 `reason` 两个字段合起来读能区分。
8. **BSG 多档共用 collection**：wiki/实测显示各蓄力档是同一颗球的不同帧，因此"释放那发 vs press 那发"不能靠 collection
   区分（`-distinct` 后缀不会出现），靠的是"快照取在 press 后松手前 + `chargeFull=1`"，并用产品的
   `frameKind=2/frameVariant=4` 作支撑证据。若哪把蓄力枪真的打出了非满蓄那一档，`chargeMode` 会写成
   `unexpected-variant` 并把期望 collection 与实际 collection 一起记进失败消息。
9. **`charge:railgun` 的机制谓词用 `PierceProjModifier`**：这是"释放的弹丸带穿透"这条 wiki 口径的代码化，
   本 build 是否真有这种枪**未实机核对**；没有 ⇒ 该 entry 变成 declared-gap（不是红）。
10. **② 的 in-flight 谓词优先"也会命中/死亡生成"的父弹**：这是上一轮 `target=/- child=False frames=63`（父弹发了、
    8s 内等不到带原生标记的子弹）之后的修正假设——**根因尚未在实机确认**，产物里新增的
    `SHOTS-CLASS equipped ... spawners=N [0 inflight=1 oncollision=0 ondie=0 numInflight=.. cooldown=.. inflightPrefab=..]`
    这一行是验收轮做归因的入口。
11. **身份改用 `kind`/`variant` 之后**：若产品某类弹的 `kind/variant` 与原生 collection 不匹配（回放/解析路径给出的
    是另一档），接收端会**匹配不到自己的那颗** ⇒ 报 `no-replica`/`offscreen-window`。判据仍按 §1(d) 的优先级，
    但这类"身份对不上"的可能**尚未实机验证**（上一轮所有行的 `collection` 都是 `ProjectileCollection`，
    这正是本轮改身份的原因）。
12. **in-flight 的 staging（第 11 轮新增）**：把夹具克隆的 `inFlightSpawnCooldown` 改成 0.15s 才能让子弹在父弹寿命内出现。
   这**只缩短计时**，不改"子弹由原生 modifier 生成"这件事，但确实动了原生字段 ⇒ 若某轮想回到"完全原生时序"，应改用"选一把父弹寿命 ≥ 冷却的枪"（需要先抓到各枪的父弹寿命分布，当前没有该数据）。
13. **取样框跟随弹丸（第 11 轮新增）**：并集矩形 + 3px 余量在**实机未验证**；预期把 "`shared=1 moving=1 onScreen=1` 却 0 像素" 这类假红消掉，但若某个弹丸的 `renderer.bounds` 与其实际绘制区域不符（例如 VFX 子物体才是真正在画的那个），仍需在下一轮看 `pixelSource=...@WxH` 的尺寸与 `changed` 是否仍为 0。
14. **第 14 轮新增的两处读数口径**（未在实机复核，判据本身已由离线自检钉住）：
   `presented`（"本端到底拿到过可画的复现体吗"，与身份、相机无关）与 `pixelSource=none@0x0-visual-destroyed`
   （复现体在测量途中被销毁）都是**新列/新值**，只有装了这一版夹具的跑局才会出现；
   老产物没有 `presented` 列时，规则默认按 1（老行为）读——所以**回放老 run 目录得到的是老结论**，要看新口径必须跑新的一轮。
15. **本改动顺手改了一处 `meshes` 夹具**：把 `CheckMeshPixels` 的像素计数抽成 `CountMeshPixels`
   （判据、阈值、Check 文案一字未改，`CheckMeshPixels` 改为调用它）以便 shots 侧复用同一口径。
   该文件的行为由 offline csc exit=0 保证编译一致，语义一致性由 `-Scenario meshes` 实跑复核（本轮未跑）。
