# #84 N1「水面 / 入场显隐 / 材质」：三个 prefab 开关的直接读数（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N1 行「水面已有 R 通道；入场显隐和材质待当前证据」。

这一格是三个问题拼在一起的，我分开逐个作答。

## 用的工具

`tools/inspect_meduzi_intro_flags.py`（本轮新增，只读 UnityPy，不启动游戏）：
按 `EnemyGuid` 找到 `Meduzi` prefab，读出它 `GenericIntroDoer` 的入场开关；
`BehaviorSpeculator` 的 `_serializedStateValues["AttackBehaviors"]` 是一段内联 JSON，
三个 `MeduziUnderwaterBehavior` 变体都在里面，工具解析那串 JSON 取出来。
`--scan-all` 同时给出同 bundle 里 `GenericIntroDoer` 的全量对照。

产物：`docs/current/issue84-meduzi-prefab-flags-20261105.json`（1 KB，随本文件提交；
`build/` 是 gitignored，所以没往那里放）。

*（工具第一版按组件名 `MeduziUnderwaterBehavior` 去找，找不到——因为它不是
`m_Component` 里的独立组件，而是 `BehaviorSpeculator` 状态串里的内联数据。
独立核验指出这一点：**当时那张水下变体表没有任何可复现的产物**。
已改成解析内联 JSON，下表每一个数字现在都能由该工具重跑得出。）*

## 一、入场显隐：这具 prefab **没开** `InvisibleBeforeIntroAnim`

原生入场在 `PreIntroAnim` 阶段做这件事
（`decompiled/GenericIntroDoer.cs:618-621`）：

```csharp
if (InvisibleBeforeIntroAnim) { base.aiActor.ToggleRenderers(e: false); }
```

播完再打开（`:246-249`）。所以「入场显隐」这一格要判的是**这个开关对这具是否为真**。

直接读 prefab：

```
Meduzi / GenericIntroDoer
  InvisibleBeforeIntroAnim = 0        （false）
  HideGunAndHand           = 0        （false）
  preIntroAnim             = "idle"
  preIntroDirectionalAnim  = ""
```

**开关为假 ⇒ 原版在这场入场里根本不做「先隐藏、再显现」**。
既然没有这个动作，就没有「客机要不要跟着隐藏/显现」要同步——
这一半判**不适用**，和 N4 死亡灯光那一格是同一类结论。

而且这不是「某个地方漏看了」：`GenericIntroDoer` 里 `ToggleRenderers` 一共**四处**
（`:250`、`:318`、`:620`、`:840`），**四处都在同一个 `if (InvisibleBeforeIntroAnim)` 里**，
没有任何无条件隐藏本体的路径；这个文件里也没有 `usesOverrideMaterial` 那种 alpha 淡出兜底。

**有对照组**：`--scan-all` 读同 bundle 的 37 个 `GenericIntroDoer`，
`InvisibleBeforeIntroAnim` 为真的只有 2 个（`BlocknerMiniboss`、`PhantomAgunim`）。
也就是说这个字段确实会被作者打开，Meduzi 的 `0` 是「作者没开」，不是「读不到」。

## 二、材质：三个水下变体都是 `requiresTransparency=false`

`BehaviorSpeculator.AttackBehaviors` 内联 JSON 里三个 `Underwater Crawl` 变体：

| NickName | GoneTime | crawlSpeed | requiresTransparency | disappearAnim |
|---|---|---|---|---|
| Underwater Crawl (Dash) | 1.5 | 16.0 | **false** | dive |
| Underwater Crawl (Dash x2) | 3.0 | 16.0 | **false** | dive |
| Underwater Crawl (Long) | 5.6 | 16.0 | **false** | dive |

（`reappearAnim` 三个都是 `surface`；工具输出里逐条可查。）

`requiresTransparency` 是水下覆盖材质分支的开关，在
`decompiled/MeduziUnderwaterBehavior.cs` 里一共**三处**读它：

| 行 | 位置 | 作用 |
|---|---|---|
| `:201` | `EndContinuousUpdate` | 有缓存 shader 时把 `usesOverrideMaterial` 回退 |
| `:321` | `BeginState/Disappear` | 缓存 shader、`usesOverrideMaterial=true`、换 `Brave/LitBlendUber` |
| `:410` | `EndState/Reappear` | `usesOverrideMaterial=false`、还原 shader |

三处**都只管材质/shader，没有一处影响本体可见性**。
（我第一版只列了 `:321`/`:410` 两处，漏了 `:201`；核验指出后补齐，结论不变。）

**三个变体全为 false ⇒ 这条覆盖材质路径对这具永远不执行**。
所以「水下透明材质到正常材质的复原」在这一具上**不存在可复原有对象**：
不是「没测到」，是那条分支按 prefab 配置不会进入。

顺带把 `crawlSpeed=16.0` 记下来（夹具的 11.25° 量化与速度判据读的就是它）。

## 三、水面本身：R 通道已有，且已在真 boss 房实测

这一半票面原文说「水面已有 R 通道」——那是**既有结论**，不是本轮的。
本轮能补的是它现在有存活证据：

```
native84warm1-20261105-060000  A waterCausticFrames=3505 offLevel=0 r=0.5
                               B waterCausticFrames=3378 offLevel=0 r=0.5
native84env5-20261105-130000   A 3555 / 0 / r=0.5     B 3814 / 0 / r=0.5
```

`r=0.5` 是 `MeduziWaterHelper.ToggleToState(true)` 写的那一档
（`decompiled/MeduziWaterHelper.cs:48`），另一档是 1.0（`:54`）。
全 `decompiled/` 树里写 `_LightCausticColor` 的**只有这两行**（已全树检索，非只查该文件），
所以不存在第三个取值。两端各三千余帧、`offLevel=0`，且 `toggles=0`（整场一次都没换过档）。

## 四、独立核验

三条腿的**代码侧**都被独立核验代理确认（`confirmed`）：

- `GenericIntroDoer` 四处 `ToggleRenderers` 全部同一个门，且文件里没有
  `usesOverrideMaterial` 之类的 alpha 淡出兜底；
- `requiresTransparency` 三处读全都只碰材质/shader；
- `MeduziWaterHelper` 的两档取值与四个窗口的水面读数逐位相符。

它同时**否掉了两处我的写法**，都已改正：

1. 水下变体表当时**没有可复现的产物**——工具按组件名去找，而那三个变体是
   `BehaviorSpeculator` 内联 JSON 里的数据，工具根本不会命中。已改成解析内联 JSON，
   现在 `docs/current/issue84-meduzi-prefab-flags-20261105.json` 里逐条可查（含 GoneTime 1.5/3.0/5.6、
   crawlSpeed 16.0、三个 false、dive/surface）。
2. 「37 个 GenericIntroDoer 里 2 个为真」当时也来自一次没记录的一次性运行。
   已把 `--scan-all` 做进工具，现在这个对照是产物的一部分
   （`introControl.genericIntroDoerSeen=37`、`invisibleBeforeIntroAnimTrue=2`、
   `truePrefabs=[BlocknerMiniboss, PhantomAgunim]`）。

它还指出我漏了 `:201` 那处 `requiresTransparency` 读点（结论不变，已补）。

## 结论

- **入场显隐**：prefab `InvisibleBeforeIntroAnim=false` ⇒ 原版不做这个动作 ⇒ 不适用。
- **材质**：三个水下变体 `requiresTransparency=false` ⇒ 覆盖材质分支不执行 ⇒ 不适用。
- **水面**：R 通道既有；本轮补两端存活窗口的逐帧读数（各三千余帧、零偏离档位）。

三件事各有独立证据，合起来这一格可以判**通过**（其中两项是「不适用」，
一项是既有通道的存活实测）。

## 边界

- **不**判「客机水面必须与主机同帧切换」——`toggles=0` 说明这一局两端都没换过档，
  没有切换点可比。切换时刻若要验，需要另造一个会真的换档的场景（例如改
  `GameManager.Options.RealtimeReflections`），本轮没做。
- **不**判「原版入场序列长什么样」——`InvisibleBeforeIntroAnim=false` 只说明
  隐藏/显现那一步不存在，入场本身的相位已由 N1 另一格（GenericIntro 五相位）覆盖。
- prefab 读数来自**游戏安装目录**的 bundle，不进仓库；工具脚本进仓库且只读。
- 本轮未跑原生窗口（用的是既有存活窗口），夹具与产品源码均未改动。
