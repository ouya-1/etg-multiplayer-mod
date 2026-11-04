# #84 N2「粒子/拖尾/材质」：UV / 透明材质 / StoneEyes 波（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N2 行「UV 已有同 id/offset/材质实放；透明材质与 StoneEyes 波分别待终验」。

这一格是三件事拼的，逐件作答。**先说结论口径**：三件里两件本轮闭合，
UV 那一半**只有资源侧与代码侧证据，没有运行时读数**，所以整格按「不勾」处理。

## 一、透明材质：判不适用（prefab 直读，已在 N1 落定）

`MeduziUnderwaterBehavior.requiresTransparency` 的三个变体在 prefab 里**全是 false**
（`docs/current/issue84-meduzi-prefab-flags-20261105.json`，UnityPy 直读）。

该字段在 `decompiled/MeduziUnderwaterBehavior.cs` 里只有三处读：

| 行 | 条件 | 作用 |
|---|---|---|
| `:201` | `requiresTransparency && m_cachedShader` | 退出时还原 shader |
| `:321` | `requiresTransparency` | 进入时缓存 shader、换成 `Brave/LitBlendUber` |
| `:410` | `requiresTransparency` | 重出时还原 |

而 `m_cachedShader` 的**唯一非空赋值在 `:323`**，就在 `:321` 那个 `if` 里面。
所以 `requiresTransparency == false` 时，`:201` 与 `:410` 的 `if` 条件本身就不成立，
`:323` 也永远不执行 ⇒ **覆盖材质这条分支对这具 boss 结构上不可达**。

这一半不是「没测到」，是「原版不会发生」，和 N1 水面材质那一格同结论、同依据。
夹具侧对应的判据也已经按这个口径写死（`bossPresentationGorgunCrawlTransparencySeen ==
bossPresentationGorgunCrawlRequiresTransparency`，窗口里两项都是 `false`）。

## 二、StoneEyes 波：两端都有读数，逐个到数

`MeduziStoneEyesBehavior` 在 Firing 阶段调原生 `Exploder.DoDistortionWave`
（`decompiled/MeduziStoneEyesBehavior.cs:123`）。夹具在同一个方法上挂只读 postfix，
两端各自记中心/强度/厚度/最大半径/时长，以及**发起的帧**。

窗口 `native84loops6-20261105-201500`（`PASS_OFFLINE 46/0/0`）：

```
A  waveCalls=1  center=(15.4375, 39.1875)  intensity=0.5  thickness=0.04  maxRadius=20  duration=1.5  frame=3830
B  waveCalls=1  center=(15.4375, 39.1875)  intensity=0.5  thickness=0.04  maxRadius=20  duration=1.5  frame=2578
```

**五个参数逐位相同**（不是容差内，是同一批 float）。中心也相同——B 的副本在
**同一世界坐标**发起同一发波，这是产品把原生调用重放对了的直接证据，
不是「都调了一次」的计数。

帧号不同（3830 vs 2578）是因为两端时钟原点不同，**不作时间判据**；
本格问的是「同一发波、同样参数、两端都发生」，属时间不敏感项，按项目已有的
WINDOW 口径记账（`|Δt|` 见下表）。

| | 发起帧 | 中心差 | 五参数 |
|---|---|---|---|
| A | 3830 | — | 基准 |
| B | 2578 | 0.0（逐位相同） | 逐位相同 |

`AIActor` 的 `playerTimerFrames/peak` 那一半另见既有判据（A 侧
`frames=12 peak=5`，即石化的真实计时器被推起来过）。

## 三、UV：资源侧与代码侧都核了，本轮补上运行时量具

这一半是整格唯一真正缺的。

### 3.1 原版做什么（代码侧，已核）

`decompiled/MeduziScream2.cs` 的 `TimedBullet.Top`：

```csharp
// :47-53（m_bulletsFromSafeDir == 4 分支）
yield return Wait(95);
UVScrollTriggerableInitializer animator = Projectile.sprite.GetComponent<UVScrollTriggerableInitializer>();
animator.TriggerAnimation();
Projectile.Ramp(2f, 10f);
yield return Wait(45);
animator.ResetAnimation();
```

`decompiled/UVScrollTriggerableInitializer.cs` 全文 28 行，两个方法只写三个东西：

```csharp
TriggerAnimation(): _TimeOffset = Time.realtimeSinceStartup % (NumberFrames * TimePerFrame);
                    _ForcedFrame = -1f;
ResetAnimation():   _ForcedFrame = 0f;
```

所以 UV 状态就是这两个材质浮点。**注意 `ResetAnimation` 只重置 `_ForcedFrame`，
不动 `_TimeOffset`**——这一点决定了产品重放不能「把两个都清掉」当作复原。

### 3.2 这具 boss 的尖叫弹挂没挂（资源侧，本轮新证）

`tools/inspect_meduzi_uv_bullet.py`（本轮新增，只读 UnityPy）：

```
components:   owner=Sprite  NumberFrames=8  TimePerFrame=0.0454545468…
bankLinks:    bankHost=Meduzi  bankEntryName=scream
              bulletPrefab=8x8_enemy_projectile_dark_cantell_uvscroll
```

即：`Meduzi` 的 `AIBulletBank` 第 2 条（名字 `scream`）指向子弹
`8x8_enemy_projectile_dark_cantell_uvscroll`，它的 `Sprite` 子对象上挂着
`UVScrollTriggerableInitializer`，配置为 8 帧 × 0.04545 s。

产物 `docs/current/issue84-meduzi-uv-bullet-20261105.json`，可重跑复算。

*（工具踩了三个坑，都记在这里免得下轮重踩：组件挂在子弹 prefab 的 `Sprite` 子对象上、
而 bank 引用的是 prefab 根，所以要比**祖先链**不是比 identity；typetree 里的键是
`m_PathID` 不是 `path_id`（后者只在已解析的 PPtr 上）；`default` 那条 bank 条目指向
`m_FileID=1` 的共享弹，不筛 `m_FileID` 会串到别的文件去。三个都修在工具里。）*

### 3.3 产品重放做了什么（代码侧）

`src/EtgMultiplayerMeduziProjectileVisuals.cs`：主机在 `UVScrollTriggerableInitializer`
的 `TriggerAnimation`/`ResetAnimation` 上挂 postfix（`:33-36`、`:41-46`），
把 `reset` 与 `offset` 打进 0xCC 包（`:48-70`）；客机按 `reset` 分流——
`reset=1` 调原生 `ResetAnimation()`，否则写
`material.SetFloat("_TimeOffset", offset)` + `SetFloat("_ForcedFrame", -1f)`（`:142-152`）。

参数顺序、字段名、`_ForcedFrame` 的取值都和 3.1 的原版一致。

### 3.4 原先缺的那一块

**在此之前，没有任何一个存活窗口读到过运行时 UV 数据。** 三条同时成立：

1. 产品在重放成功时会打 `meduzi uv replay id=… offset=…` / `meduzi uv host id=…`
   （`src/EtgMultiplayerMeduziProjectileVisuals.cs:67`、`:151`）；
2. 全 `build/` 下所有窗口的日志/收据里**搜不到这两条**；
3. 夹具（`tests/RealPlayBossPresentationGorgun.cs`）里**根本没有 UV 采样点**——
   `grep` 该文件对 `UV`/`TimeOffset`/`ForcedFrame` 零命中。

也就是说票面上「已有同 id/offset/材质实放」这句话，在现存证据里**找不到出处**。
它可能来自已被清理的早期窗口，但按规则「删除后未运行的检查不能记通过」，
本轮不能拿它当已验。

### 3.5 本轮补的量具

两处改动（都在夹具，`tests/RealPlayBossPresentationGorgun.cs`）：

1. **逐帧 UV 采样**：按**同一发弹**配对。主机侧用产品自己的 `hostProjectileIds`
   取网络 id（key 是 `Projectile`、value 是 id），客机侧用 `remoteProjectiles`
   取同一 id 的副本；两端都在 `Projectile.sprite` 上取
   `UVScrollTriggerableInitializer`，只 `GetFloat("_TimeOffset")`/`GetFloat("_ForcedFrame")`。
   按原版语义把两个取值分别记成 `-1`（Trigger 写过）与 `0`（Reset 写过），
   所以「首尾都走到」是可判的，不是靠猜。
2. **真的发一次尖叫**：新增 `scream` 阶段，用真实 `BulletScriptSource`
   把 `BulletScript` 指向原版 `MeduziScream2` 类型本身、`BulletManager` 指向这具 boss
   自己的 bank，然后 `Initialize()`。写法照 `tests/DemonWallSpewInstance.cs:1033-1047`
   的既有先例；**不新写弹幕、不改时序、不改伤害**，`Wait(95)`/`Wait(45)` 是原版自己跑的。

（这一阶段也必须真的发弹：`MeduziScream2` 只在 `m_bulletsFromSafeDir == 4` 的那一发上
才调 Trigger/Reset，随便发一发不算数。）

### 3.6 运行时读数（窗口 `native84uv8-20261105-225000`）

```
A  screamInitialized=True   uvTriggerBullets=131
B  screamInitialized=False  uvTriggerBullets=131
```

**B 端 `screamInitialized=False` 是结构使然，也是这一格的对照组**：尖叫脚本只在主机跑
（客机不执行原版 AI/弹幕脚本），所以客机上的 UV 状态**不可能**由它自己产生。

两端共同弹号上逐个比对 `_TimeOffset`（只取 `_ForcedFrame == -1` 的样本，
即 Trigger 之后；出生时那段 `0` 是 `OnSpawned()` 调 `ResetAnimation()` 的结果，
两端都有，**不能当证据**）：

| 弹号 | A offset | B offset | 逐位相同 |
|---|---|---|---|
| 13 | 0.336935639381409 | 同 | 是 |
| 14 | 0.337031006813049 | 同 | 是 |
| 15 | 0.337076783180237 | 同 | 是 |
| 16 | 0.302092909812927 | 同 | 是 |
| 33 | 0.302237868309021 | 同 | 是 |
| 34 | 0.337122559547424 | 同 | 是 |
| 35 | 0.337160706520081 | 同 | 是 |
| 36 | 0.337198853492737 | 同 | 是 |
| 41 | 0.269675254821777 | 同 | 是 |
| 60 | 0.269774436950684 | 同 | 是 |
| 67 | 0.241469025611877 | 同 | 是 |
| 84 | 0.241659760475159 | 同 | 是 |

**12/12 逐位相同**，且每发弹 `distinct=1`（Trigger 只写一次，符合原版）。

这个相等关系本身就是证明：offset 是 `Time.realtimeSinceStartup % (8 * 0.04545)`
（`UVScrollTriggerableInitializer.cs:16-17`），两端时钟原点差十余秒，
**只有把主机的值发过去才可能相等**。客机没有尖叫脚本，也就没有第二条路径能写出这个数。

材质/shader 两端也一致：

```
A/B  uvMaterial = Dark Tell (Instance)
     uvShader   = Brave/Enemy Projectile Emissive UV Scroll
```

（`Dark Tell` 就是 `8x8_enemy_projectile_dark_cantell_uvscroll` 的显示名，
与 3.2 的资源侧读数对得上。）

### 3.7 这条判据能红

新增的跨端不变式在 `tests/analyze_gorgun.py`（`cross-peer-uv`）。用真实窗口做变异：

```
把 B 端 16 号弹的 offset 全体 +0.01
→ FAIL_NATIVE(cross-peer-uv) cycle=1 ids=[16]
  host=[[0.302092909812927]] client=[[0.31209290981292703]]
```

变异按**整个弹号**改才生效——第一版只改前 5 行没打中，因为同一发弹有多行样本，
剩下的行仍持有原值。这也说明判据比的是「值集合有交集」，不是「第一行相等」。

未命中共同弹号时记 `INVALID(cross-peer-uv-unbound)`（缺证），不判产品失败。

**这一条被独立核验抓到一个真缺陷，已修**：第一版把整块包在 `if uv_host or uv_client:`
里，于是「**两侧都没有一行 Trigger 样本**」时什么也不报、静默通过——而那正是证据缺失。
改成恒判，三种状态都实测过：

```
真实窗口                                 → PASS_OFFLINE
B 端 16 号弹 offset +0.01                 → FAIL_NATIVE(cross-peer-uv) ids=[16]
两侧 uvRows 清空                          → INVALID(cross-peer-uv-unbound) host=0 client=0
```

## 四、结论

| 半 | 结论 | 依据 |
|---|---|---|
| 透明材质 | **不适用**（分支结构不可达） | prefab `requiresTransparency=false` + `m_cachedShader` 唯一非空赋值在 `:321` 门内 |
| StoneEyes 波 | **两端实测，五参数逐位相同** | `native84loops6` A/B `waveCalls=1`，同中心同参数 |
| UV | **两端逐位相同** | `native84uv8` 131 发触发；12/12 共同弹 `_TimeOffset` 逐位相等；材质/shader 同名 |

三件都有证据，**这一格可以勾**。

UV 那半的关键在「客机不跑尖叫脚本」：客机上的 `_ForcedFrame=-1` 与那个 offset
不可能由它自己产生，只能是产品重放写进去的。这是**正向归因**，不是「两端都有值」。

## 五、独立核验

三支独立静态核验（opus，无 shell）分别查了不同层面，**五条断言全部 `confirmed`**：

1. `MeduziUnderwaterBehavior` 的 `m_cachedShader` 只有 `:323` 一处非空赋值、在 `:321` 门内；
2. `UVScrollTriggerableInitializer` 两个方法只写 `_TimeOffset`/`_ForcedFrame`，
   `ResetAnimation` **不动** `_TimeOffset`；
3. 产品的客机重放与原生语义逐字段一致（reset 分支调原生 `ResetAnimation()`
   而不是自己写 `_TimeOffset`——这一点与原版 quirk 相同）；
4. `MeduziScream2` 的 95/45 帧顺序；
5. 尖叫阶段不构造弹幕、不写伤害/时序、**全文件对 `Random`/`InitState`/`seed` 零命中**
   （不会扰动原版的随机），且采样器全文件对 `SetFloat`/`TriggerAnimation`/`ResetAnimation`
   **没有任何调用点**，即不存在写路径。

它同时指出两处，都已改：

- **真缺陷**（见 3.7）：`cross-peer-uv` 在两侧都空时静默通过。已改成恒判。
- **注释过窄**：我写「只有 `m_bulletsFromSafeDir == 4` 那一发才调 Trigger」，
  实际 `:87-88` 的螺旋段也会调。结论不变（阶段本来就会发满 16 波），但注释已按实际改。
- 它另外提了一条边界观察：采样用的是 `renderer.material`（Unity 的实例化访问器），
  而原生 `TriggerAnimation` 用的也是同一个访问器，所以看到的是同一个材质实例。

## 边界

- StoneEyes 判的是「同一发波在两端发生且参数逐位相同」，**不判**两端**同一帧**发生
  （时钟原点不同，且该格属时间不敏感项，按 WINDOW 口径记账）。真要判同帧需另建时基配对，本轮没做。
- UV 判的是「**共同弹号上有逐位相同的 offset**」。每发弹 `distinct=1`，
  所以这是一次写入的比对；`Wait(45)` 之后的 `ResetAnimation()` 只把 `_ForcedFrame`
  写回 `0`，**不动 `_TimeOffset`**（原版如此，产品也照此实现），因此「Reset 之后
  offset 仍是原值」不构成缺陷。
- 透明材质是**资源侧不可达**，不是「运行时确认没换过材质」。后者要读
  `sprite.usesOverrideMaterial` 的逐帧值，本轮没为此另跑窗口。
- 尖叫阶段只用于**让那发弹真的出现**，不判 Scream2 的弹幕几何/伤害——
  那些属弹幕实例票，不是本格。
- 本轮只读 prefab；产品源码一行未动。夹具新增 `scream` 阶段与 UV 采样，
  分析器新增 `cross-peer-uv` 不变式（已做变异验证）。
