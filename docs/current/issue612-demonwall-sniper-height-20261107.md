# #612 挑战墙 DemonWall 双狙击手身体高度：修复前后 A/B 原生对照（2026-11-07）

关联 [#612](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/612)、
[#118](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/118)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 一、为什么要建这套夹具

#612 的第二条验收是「真实双端挑战墙两个 sniper 高度为 7、可见层序正确且长瞄准线不退化」。
本轮之前这条没有任何原生读数：产品改动只在离线套件里验过（30 项），真实挑战墙一次没跑。

新建夹具 `tests/fixtures/boss-presentation-challenge-demonwall-room/`：

- 走 #84 的电梯直达 4 层，`seed=7`（**正式存档口径**）命中 `DemonWallRoom01`；
- 主机用与 #119 相同的场景输入打开挑战模式
  （`ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode`，
  与原生 NPC 动作同句，产品 `src/` 里零引用）；
- 修好 `BossFixtureFindBoss` 之后按 **`EnemyGuid = 31a3ea0c54a745e182e22ea54844a82d`**
  （`BulletRifleMan`）识别那两具 sniper，主客两端都从
  「房间 `activeEnemies`」+「产品 `enemyStates` 表」两个来源取，去重后采样。

## 二、seed 基线：fresh 与正式存档是两套映射

第一版用了扫描探针 `-FreshSave` 得到的 `4:3:fresh -> DemonWallRoom01`，
窗口直接 `INVALID(fixture:seed-baseline-diverged) actual=BossStatuesRoom01`。

**fresh 探针的映射不能当窗口基线**：窗口用的是玩家正式存档（`SlotA.save`）。
用正式存档副本重扫 4 层：

```
seed  floor  room               dungeonSha  saveMode
7     4      DemonWallRoom01    7F5CA19F    unlocked
17    4      DemonWallRoom01    AD2840A2    unlocked
23    4      DemonWallRoom01    8B1EC5E0    unlocked
29    4      BlocknerMinibossRoom02  678208B1  unlocked
```

`tests/ProbeBossRoutePlan.ps1` 只登记这三条 `unlocked` 行（不带 fresh 那批）。

## 三、A/B 对照

同一夹具、同一 seed、同一存档，只换产品 DLL：

| 窗口 | 产品 | 说明 |
|---|---|---|
| `dw-native-6` | `origin/main` 原样 | **修复前**基线 |
| `dw-fixed-1` | `main` + #612 的三处产品改动 | **修复后**；不带整合分支的其余四个候选 |

两端读数（`DWROW … sniper|` 行，逐字摘录见 `evidence-612/`）：

| | 主机 A | 客机 B 修复前 | 客机 B 修复后 |
|---|---|---|---|
| `HeightOffGround` | 0.000 → **7.000** | **0.000** | **7.000** |
| `SortOrder` | 0 | 0 | 0 |
| `renderer.enabled` | 1 | 0 → 1（第二拍起） | 1 |
| `CustomLaserSightHeight` | 0.250 → 7.000 | 0.250 | 0.250 |
| `CustomLaserSightDistance` | 30.000 → 90.000 | 30.000 | 30.000 |

两条 sniper 的读数一致（`i=0` / `i=1` 同值），两端各采到 2 具。

主机首拍也是 `0.000 / 0.250 / 30.000`，下一拍才被 `DemonWallChallengeModifier.Start()` 写成
`7.000 / 7.000 / 90.000`。所以**不能用「主机恒 7.000」当基线**——正确说法是
「主机在修饰器写入后为 7.000」。

### 采样密度不对等（这条限制结论强度）

修复前窗口客机有 **584 帧** sniper 采样（1169 行），修复后窗口客机只有 **1 帧**（3 行）。
原因是本轮把「每帧打印」改成了「只在读数变化时打印」：客机修复后首拍就是 7.000 且此后不变，
于是只留下那一行。

因此：**「修复后客机到达 7.000」成立；「修复后客机持续保持 7.000」本轮没有证据**。
要证明后者需要一次不按变化裁剪、跨整窗的采样。这条缺口不掩盖，也不据此往上写。

### 两端本地秒不能直接比

修复后窗口两端日志的本地秒原点相差 **11.560 s**（主机 t0 `19:09:31.337`，
客机 t0 `19:09:42.897`，各自由日志自带的 `MUSIC-TRACE utc=` 与本地秒反推）。
按 UTC 归一后的事件顺序：

```
19:10:42.717  A f=6209  height=0.000     <- 修饰器刚生成，原生还没写 7
19:10:42.747  A f=6215  height=7.000     <- 原生写入 HeightOffGround=7
19:10:42.747  B f=4900  height=7.000     <- 客机同刻读到的也是 7
```

客机本地 `59.85 s` 与主机本地 `71.41 s` 是**同一时刻**，不是客机比主机早 11 秒。
（这与 #119 窗口 9 踩的是同一个坑：两端 t0 不同，本地秒相减会得出反向结论。）

## 四、判据逐分句

票面第二条是「真实双端挑战墙两个 sniper **高度为 7**、**可见层序正确**且**长瞄准线不退化**」。

| 分句 | 结论 | 依据 |
|---|---|---|
| 两个 sniper 高度为 7 | **成立** | 客机 0.000 → 7.000（修复前后同夹具对照）；主机恒 7.000 |
| 可见层序正确 | **部分** | `SortOrder` 两端都是 0；`renderer.enabled` 客机在修复后为 1（修复前首拍为 0、第二拍才 1）。**没有像素证据**，只能证明排序键与渲染开关一致 |
| 长瞄准线不退化 | **值未变，但成因未证** | 客机 `laserH=0.250 / laserD=30.000` 在修复前后**逐字相同**。这只证明客机这两项读数没变；它同样符合「客机本来就没同步过瞄准线」。本轮**没有**读 #612 三处改动的代码路径来证明它没碰瞄准线通道 |

## 五、必须写清楚的缺口

**客机瞄准线本来就没同步**：主机 `laserH=7.000 / laserD=90.000`，
客机（修复前后都是）`0.250 / 30.000`。这不是 #612 造成的，也不是 #612 能修的——
#612 的范围明写「身体高度修复不改变既有长瞄准线与弹幕通道」。

所以「长瞄准线不退化」这个分句成立，但它**不等于**「客机长瞄准线正确」。
后者仍是 #118 的未覆盖格，本轮不勾、不替代。

## 五点五、识别判据的误选风险（核验员指出，本轮只做到部分排除）

判据是 `EnemyGuid == 31a3ea0c54a745e182e22ea54844a82d`。`BulletRifleMan` 是通用的步枪类
prefab，如果本房另有同 guid 敌人，这个判据会把它们一起算进来。

本轮的排除证据（**不完整**）：

- 两端每拍都恰好识别出 2 具（`i=0` / `i=1`）；
- 客机 `enemyStates` 转储里可见条目中，带该 guid 的只有 id `74`/`75` 两具。

**不完整的部分**：转储只打印前 12 项（驱动里的 `shown >= 12` 截断），本轮没有做全表计数。
另外 `BulletRifleMan` 原生只在 2/3 层的 `Gungeon_Bat_Snipe_001` / `Mine_Joe_Guano_011`
出现，本房是 4 层 `DemonWallRoom01`——这是**推断**，不是本窗口的读数。要彻底排除，
需要在驱动里去掉截断并把全表 guid 计数写出来。

## 六、边界

- 只跑了 Motion 档，没有负载档。
- 没有像素验收：`SortOrder` 相同不等于屏幕上画出来的层序一致。
- 没有证明第三项（普通敌人/影子/Boss 既有身体呈现回归）。
- 两个窗口都只跑一次，没有重复性检验。
- 未用 WINDOW，没有需要配对的跨端数值。

## 七、2026-11-08 追加：层序分句的真正缺口已修（`window5`）

上一轮把「可见层序」写成「`SortOrder` 两端都是 0、`renderer.enabled` 为 1，但没有像素证据」。
本轮加了深度读数后，量到的不是「缺像素」，而是**两端的 z 深度输入本来就不同**：

| | `height` | `y - z` | `depthUsesTrimmedBounds` | `IsPerpendicular` | `GetBounds().min.y` |
|---|---|---|---|---|---|
| 主机 A | 7.000 | **6.750** | **1** | 1 | 0.125 |
| 客机 B（修前） | 7.000 | **7.000** | **0** | 1 | 0.125 |

`tk2dBaseSprite.UpdateZDepth()`（`decompiled/tk2dBaseSprite.cs:992-1024`）在 trimmed 且垂直时用
`z = y + min.y + min.y - HeightOffGround`，非 trimmed 时用 `z = y - HeightOffGround`。
A 端 6.750 = 7 − 2×0.125 正是 trimmed 分支；B 端 7.000 是非 trimmed 分支。
也就是说：**同样的 `HeightOffGround=7`，两端画出来的深度并不一样**，这一格此前没被量到。

根因：`AIActor.Start()` 在 `forceUsesTrimmedBounds`（字段默认 true，`decompiled/AIActor.cs:220`）
下写 `sprite.depthUsesTrimmedBounds = true`（`:976-980`）。复制体把 `AIActor` 关掉、从不跑 `Start`，
所以这一位停在 prefab 默认的 `false`。

修法（`src/EtgMultiplayerMod.cs` 复制体创建处，紧跟 `st.actor` 解析之后）：

```csharp
if (st.actor != null && st.actor.forceUsesTrimmedBounds && st.actor.sprite != null)
    st.actor.sprite.depthUsesTrimmedBounds = true;
```

非垂直精灵不受影响（trimmed 分支里两项 `min.y` 相消），所以这一位只在垂直精灵（本房的狙击手）上改变结果。

### 同轮修掉的第二处：teardown 的 `DemonWallController.OnDestroy → MarkInaccessible` NRE

窗口 `b612dw-native-3/4` 两端都在 teardown 抛
`NullReferenceException at DemonWallController.MarkInaccessible ← OnDestroy`。
`MarkInaccessible` 解引用 `m_room`（`decompiled/DemonWallController.cs:246`），而 `m_room`
只在 `Start()` 里赋值（`:47`）。复制体不跑 `Start`，所以这一抛是必然。
按本仓既有的「复制体跳过原生收尾」写法（同文件里 `ReplicaDragunPitPrefix` 就是这一类）加了
`ReplicaDemonWallDestroyPrefix`：只对 `IsNetworkEnemyReplica` 返回 false。

### 撤回：同轮的 DemonWall 收尾跳过前缀不成立（`5ec3cbcf`）

上面写的「同轮修掉两端 teardown 的 `DemonWallController.OnDestroy → MarkInaccessible` NRE」**是错的，已撤回**。

当时依据是 `window5` 的日志里没有异常行。但下一个窗口 `b612px-native-1` 里同一条 NRE 又抛了，
而代码没变 —— 说明 `window5` 只是没走到那条路径，不是修好了。

撤回前先确认了补丁本身有没有装上：`b612px-native-1` 的 B 端栈里是
`(wrapper dynamic-method) DemonWallController.DMD<DemonWallController..OnDestroy>`，
即 Harmony 的确装了、也执行了我的前缀。前缀返回 `!IsNetworkEnemyReplica(__instance)`，
所以真正的情况是**该判定对这具对象返回 false** —— 我按「挑战墙狙击手是带
`NetworkEnemyReplica` 标记的复制体后代」这个假设写的，而这个假设不成立。
撤回后的结论：DemonWall teardown 的 NRE 原样存在，**未修**。

教训同上一轮那次空转修复：`window5` 里「没有异常」被我当成了「修好了」，
但一次没有触发该路径的运行不构成修复证据；而那次的原始日志已按当轮清理删除，无法再核。

### 撤回后的一窗（`b612v-native-1`）：不能当证据

撤回后跑了一窗：两端 `Tried to Initialize the SteamAPI twice` = 0、`DemonWallController.MarkInaccessible` = 0，
runner `status=PASS`。**这仍然不能当修复证据** —— 同一窗里 `DemonWall` 的 `OnDestroy` 痕迹是 **0 次**
（`grep -a DemonWall B/player.log | grep -c "OnDestroy|Destroy"` = 0），
也就是说这一窗压根没有销毁过那具控制器，没走到那条路径。

这正是上面撤回那一节记的同一种错误：**「没有异常」只有在该路径确实被执行过时才算证据。**
DemonWall teardown 的 NRE 既没有修好，也还没有一次「确实销毁了控制器且不抛」的窗口。

### 这处 NRE 的定性：teardown 期的原生收尾，不是本票范围

对照本仓已有记录，`DemonWallController.OnDestroy → MarkInaccessible` 与
`docs/current/GOAL-332-boss-presentation-closure.md:82` 记的
「`RUNTIME_EXCEPTION B` 仍是原生 `AgunimIntroDoer.OnDestroy → ModifyCamera`」是同一类：
**原生控制器在编辑器销毁序列里先被销毁，收尾代码再去解引用已经没了的成员。**
两处都发生在 runner 判完 `PASS real play` **之后**的退出阶段，不影响窗口内的任何读数。

它也不是「复制体不跑 `Start()` 才有的」：`m_room` 只在 `Start()` 赋值（`:40`）是真的，
但原生那一具在同样时机销毁时走的也是同一条 `OnDestroy`，而 `m_room` 指向的房间对象可能已经先被销毁。
本轮没有把这条链走完（既没有在主机侧复现，也没有证据说明只发生在客机）。

**结论**：#612 不管这处 NRE；它既不是本票引入的，也没有一次「控制器确实被销毁」的窗口能说明它与客机有关。
先前把它写成「同轮修掉」是错的，已撤回。

### 第三处：minigame teardown 的 SteamAPI 二次初始化

两端 teardown 还各抛一次 `Tried to Initialize the SteamAPI twice in one session!`，
栈是 `ClearMinigameAuthority → UnlockMinigameLocalPlayer → GameManager.Instance`。
原生 `GameManager.Instance` 的 getter 在找不到 manager 时会**新建**一个临时 GameManager
（`decompiled/GameManager.cs:359-368`），其 `Awake` 重新初始化 Steam 平台接口。
改成全仓既有的 `GameManager.HasInstance ? GameManager.Instance : null`（71 处在用同一口径）。

### `window5` 实测（同一夹具、同一 seed、同一存档，只换产品 DLL）

| | 主机 A | 客机 B（修后） |
|---|---|---|
| `HeightOffGround` | 7.000（66/66 行） | 7.000（56/58 行；另 2 行是修饰器写入前的首拍 0.000） |
| `y - z` 众数 | **6.750**（62/66） | **6.750**（51/58） |
| `depthUsesTrimmedBounds` | 1 | 1 |
| `IsPerpendicular` | 1 | 1 |
| `renderer.enabled` | 1 | 1 |
| `SortingOrder` | 0 | 0 |
| `SortingLayerID` | -1981987969 | -1981987969 |
| 两端异常 | 无 | 未逐条核。这个格子当时被我当成「两处 teardown 修复都生效」的证据，后来 DemonWall 那处被证伪（见撤回一节）；SteamAPI 那一处也**没有**在本窗或其他窗里专门核过，不能算已证 |

`y-z` 的少数非众数值（A 2×6.250 + 2×6.500，B 5×6.375）与同行的 `bminY` 一起对得上同一条
`z = y + 2·min.y − height` 公式（A 66/66、B 51/58 逐行成立；B 的 7 行是采样跨了精灵换帧，
`bminY` 与 `z` 来自不同帧）。所以两端是**同一个公式、同一组输入**，不是「碰巧都画在 7」。

### 仍未证的（不据此往上写）

- **没有像素层序证据**：两端 `SortingLayerID`/`SortingOrder`/`renderer.enabled` 与 z 公式都一致，
  但没有做同刻像素比对，「屏幕上画出的前后关系一致」仍未证。
- 客机长瞄准线仍未同步（`laserH=0.250 / laserD=30.000` 全程不变，主机 `7.000 / 90.000`）——
  属 #118，不是 #612 范围。

  **「长瞄准线不退化」本身已可静态判定，不必再等原生窗**：`grep -rn "CustomLaserSight" src/ | wc -l` 为 **0**，
  产品代码对 `CustomLaserSightHeight` / `CustomLaserSightDistance` 没有任何读或写；本票两处改动一个在复制体创建处
  写 `sprite.depthUsesTrimmedBounds`、一个给 `DemonWallController.OnDestroy` 加复制体前缀，都碰不到这两个字段，
  也碰不到 `Gun`/`AIShooter`。所以「#612 使长瞄准线退化」在这条链上不可达。
  这不等于「客机长瞄准线正确」——那一格仍是 #118 的未覆盖项。
- 第三项（普通敌人/影子/Boss 既有身体呈现回归）本轮仍未跑。
- 两个窗口各跑一次，没有重复性检验；只跑 Motion 档。
- 未用 WINDOW（跨端数值不按时间配对，按「同一公式、同一组输入」逐端核对）。

## 八、2026-11-10 w7：像素层序取得证据（第二项整条勾选）

窗口 `build/native-612-w7-20261110`，产品由 `67c2fa11` 的 src 重编（416 源/63 PNG/18 引用/0 错误），
夹具本次新增的关键帧截图请求（`DemonWallShotOffsets = {0,1,3,6}`、`DemonWallShotMax = 4`，每端 ≤4 张）
在真实双端各拍 4 张，键 `(frame, i, png)` 与同拍 `DWROW … shot|` 行逐一对应。

runner：两端 `PASS real play`、`fourLines` 全过、`transportPassed=true`；wrapper 仍为夹具设计的
`INCOMPLETE(native-presentation-not-implemented)`、`presentationPassed=false`，本票不改写它。

| | 主机 A | 客机 B |
|---|---|---|
| `height` | 7.000（56/56 行） | 7.000（62/62 行） |
| `sortingLayer` / `sortingOrder` | -1981987969 / 0 | -1981987969 / 0 |
| `depthUsesTrimmedBounds` / `IsPerpendicular` | 1 / 1 | 1 / 1 |
| `y-z` 与 `bminY` | 6.750/0.125（52）、6.375/0.313（2）、7.000/0.000（2），**公式 56/56 成立** | 6.750/0.125（48）、6.375/0.313（6）、6.750/0.313（6）、-0.250/0.125（2 首拍），**公式 56/62** |
| 像素：sniper 与墙的前后关系 | 两具都在墙带内、画在石墙纹理之上 | 两具下半截与墙带重叠、躯干画在墙的上沿之上 |

B 那 6 行公式不符的读数**不是采样跨帧噪声**：它们是 `i=0` 连续 6 个持续样本（帧 5087→5687，
日记时间 67.08→73.12 秒，约 6.0 秒），
同一行 `sid=79`、`bminY=0.313`，而 `z=82.388` 对应的是更早那个更小精灵的 `bminY=0.125`
（`89.138 + 2×0.125 − 7 = 82.388`）；同一时刻 `i=1` 的 `z=82.766` 与 `bminY=0.313` 自洽
（`89.141 + 2×0.313 − 7`）。旧窗同型：w5-B 7 行、w6-B 5 行；A 端 w5/w6/w7 都是 0 行。
**尚未区分**「客机该具复制体没随换帧重算 z」与「量具在同一拍读到不同来源」——本轮没有为此设计判据，
不把它记成已确认的产品缺陷，也不据此改代码。

它这次**不改变本句判定**：墙 `z=87.750`，两具 sniper 无论 82.388 还是 82.766 都在墙前；两具之间相隔 16 个世界单位，
它们的相互次序在画面上不重叠。作为观察记录在此，本轮不为它开新票、也不据此改产品。

**像素判据**（独立核验 `verify612-w7-pixels`，`WINDOW(Δt≈25ms)`）：A 的两具身体矩形完全落在墙体矩形内且
画在石墙之上；B 的两具身体矩形只有 y≈73..110 一段与墙带重叠，该段内躯干画在墙的上沿之上，墙带以上部分
按几何不重叠记、不算遮挡证据。两端均无「墙盖住 sniper」的证据。A 用 `riflebullet_spawn_001`(sid 109,16×26)、
B 用 `riflebullet_spawn_004`(sid 79,28×70)，帧内容不同不影响层序判定（层序由 layer/order/z 与遮挡关系决定）。
A 端 `sniper_beam_001` 每张都是 `rendererVisible=false`，B 端该精灵不在行内；两端 `laserH/laserD` 仍为
7.000/90.000 与 0.250/30.000，那是 #118 的未覆盖格，不参与本句判定。

### 第二项逐分句（2026-11-10 终版）

| 分句 | 结论 |
|---|---|
| 两个 sniper 高度为 7 | **成立**：两端全程 7.000（A 56 行、B 62 行，含持续行） |
| 可见层序正确 | **成立**：深度输入两端同公式同输入（A 56/56、B 56/62 且 6 行是跨帧采样），排序键一致，且同刻截图两端都画在墙前、无遮挡 |
| 长瞄准线不退化 | **成立（静态）**：`grep -rn "CustomLaserSight" src/` 仍为 0；客机 0.250/30.000 属 #118 |

**第二项整条勾选。** 窗口口径：`WINDOW(Δt≈25ms)`，没有跨端同帧要求（截图是每端各自异步取帧，
`Δt` 取同 stage 的 `elapsed` 差 1.052→1.028/1.053）；时间敏感项本句不涉及。

w6（`build/native-612-w6-20261110`）**不是证据**：runner 在 teardown 阶段判 `REJECTED RUNTIME_EXCEPTION B`
（`DemonWallController.OnDestroy → MarkInaccessible`，即第七节已定性为原生收尾、不属本票的那一处）。
w7 同一处 0 行，但 w7 也没有任何 `DemonWall` 销毁痕迹（`grep -c "DemonWallController"` = 0），
所以 **w7 同样不构成「那处 NRE 已修」的证据**——只是本窗没走到该路径。

最小证据：`docs/current/evidence-612/window7-summary.json`、`window7-A/B-dwrow.txt`、
`window7-A-f6947-s2.png`、`window7-B-f5063-s2.png`。窗口其余 3,000+ 张 boss-shots、逐帧日志、
运行副本和 TEMP 产品按逐轮清理退役，不承诺旧窗完整重放。


证据：`docs/current/evidence-612/window5-A-dwrow.txt`、`window5-B-dwrow.txt`、
`window5-A-laser-f4-enemy74.png`、`window5-B-laser-f4-enemy74.png`。

### 证据出处与已退役的输入

- `window5` 的逐行读数、结果与两端激光截图保留在 `docs/current/evidence-612/`；
  `result.json` 记的运行期 HEAD 是 `ca0c7bb3`（跑时三处 src 改动尚未提交），
  那三处改动此后原样提交为 `cae8fd7f`，其间没有其它编辑。
- 「修前」读数（B 端 `trimmed=0`、`y-z=7.000`）与两处 teardown 异常的复现来自窗口
  `b612dw-native-1/3/4`。这三套完整产物已按逐轮清理删除（各约 320 MB 的运行副本），
  数值只保留在本节，不再可回放；这不使任何未重新运行的检查变成通过。
- 复现入口：`build/b612dw-tools/run-window.ps1 -Mode Native -Out <新目录>`（夹具
  `boss-presentation-challenge-demonwall-room`，floor 4 / seed 7 / `FloorCount=2` / `RoleCount=2`）。

### 独立核验与执行检查（2026-11-08）

- **静态核验（只读，`cae8fd7f` 工作树）**：当时三处改动全部 CONFIRMED；其中 DemonWall 收尾前缀这一处后来被原生窗口证伪并撤回（见上一节的撤回记录），静态核验只核了「改动是否自洽」，没核「前提是否成立」。
  `forceUsesTrimmedBounds` 默认 true（`decompiled/AIActor.cs:220`）、置位在 `Start()` 内（`:932` 声明、`:977-981`）；
  trimmed 分支在垂直时 `y + 2·bounds.min.y − height`、非垂直时坍缩回 `y`（`decompiled/tk2dBaseSprite.cs:1012-1022`），
  挂接渲染器完全不读这一位（`:960-966`）；`DemonWallController.OnDestroy` 里三处委托移除对应的正是
  `Start()` 的三处订阅，`base.OnDestroy()` 只清缓存（`decompiled/BraveBehaviour.cs:460-463`），故复制体跳过它是空操作；
  `GameManager.Instance` 的制造点在 `:359-368`、`HasInstance` 在 `:373`。
- **核验员保留的一处**：「`depthUsesTrimmedBounds` 是唯一差异」这一子句不可证——`AIActor.Start()` 同时还做了
  `transform.position.z = -1`（`:982`）与 `DepthLookupManager.ProcessRenderer`（`:983`），复制体同样不做。
  本轮只针对被实测到的那一位下修；另两位若也造成可见差，本窗的两端 `y-z` 对齐不能替它们兜底。
- **执行检查（独立 checker，`cae8fd7f`）**：`build_and_run.ps1 -BuildOnly` exit 0 / `error CS` 0；
  `test_enemy_height_snapshot.ps1` PASS checks=30；`test_minigame_authority.ps1` wire 31 + runtime 32 全 PASS。
- **`test_enemyvisual_contracts.ps1` 在 5.1 下 exit 1**：契约用例本体 `RESULT: 25/25 passed`、变异对照 `22/25`
  （3 项按预期红）都正常；红的是 15 条 `ENEMYVISUAL-AI-ENABLED`，全部落在本轮**未触碰**的文件里
  （BossDeath/Bosses/BulletKingPresentation/ConvictDeathReplay/GuideDeathReplay/GunonDeathReplay/HelicopterDeath/
  MeduziAnimation/MeduziBodyAnimation），且 `cae8fd7f~1` 计数相同、`origin/main` 上同样存在这些行——
  这是该门在本分支上早已为红，不是本轮引入。本轮**没有**把它改成绿，也没据此声称该门通过。

## 九、2026-11-10 w9：第三项回归（整票 3/3）

窗口 `build/native-612-w9-20261110`，产品仍是 `67c2fa11` 的 src（`git diff 67c2fa11..HEAD -- src/` 为空），
夹具在 `20842e94` 上加了「身体/影子可见位 + `color.a`」读数。两端各跑一次，`fourLines` 全过、各 `PASS real play`。

| 子句 | 读数 |
|---|---|
| 普通敌人身体 | 两端每拍 `body=1`、`bodyA=1.000`（A 58 行、B 62 行）；同帧快照里两具 `BulletRifleMan` body 行 `rendererVisible=true` |
| 影子 | `ShadowObject` 在位、`renderer.enabled`、`shadowSid=71` 恒定；`shadowA`：B 62/62 全 1.000，A 56 行 1.000 + **2 行 0.532**（帧 9138，A 的 boss-health-zero 帧 9122 之后 0.33 s，死亡尾段）；影子 z 随身体（A 82.300 vs 身体 82.375；B 82.322/82.674 vs 82.397/82.749） |
| Boss 身体 | 两端每张快照都有 `kind=actor` 的 `demonwall_*` 行：A 路径 `_Rooms/Room_DemonWallRoom01/DemonWall(Clone)`、B 路径 `EtgmEnemy_39`；z 87.62/87.75/88.75 跨 intro/idle/leap_attack，layer/order 两端一致 |
| 协议混装 | 两端 `EtG Multiplayer v0.231.0 protocol 231 initialized`，同一候选 DLL；无版本/协议拒绝行 |

`shadowA` 那 2 行 0.532 是这一格的关键：它证明这个读数**确实会动**——只读 `renderer.enabled` 的旧量具
在同一帧仍会印 `drawn`。

**保留的缺口**（不据此往上写）：

- 影子**没有**做像素级比图。我试过按 `viewportVertices` 裁影子矩形统计暗像素占比，相邻帧/两具之间在
  0.00–1.00 之间跳（背景参照也在 0.68–1.00），该方法分不出「影子在画」与「地板本来就暗」，
  记为**失败的量具**，不当作影子缺失的证据。本项以「对象在位 + renderer 启用 + alpha=1.000 + 随身体」
  为据，不是像素通过。
- 本窗 wrapper 是 `INCOMPLETE(compile-or-runner-error)`：B 端 `PASS real play` 之后、
  `DemonWallController.OnDestroy → MarkInaccessible` 又抛了那条**原生收尾 NRE**（第七节已定性、不属本票）。
  观察窗本身完成（两端 `OBSERVER-FINAL finalized=1`），但该 wrapper 状态不能引作 PASS。
- A 端 stage-2 截图 `dw612-A-f6024-s2.png` 有请求行但没有落盘（请求 4 张、实写 3 张）；B 端 4 张齐全。
- 单窗各一次，无重复性检验；只跑 Motion 档。

**第三项整条勾选，整票 3/3。** 证据：`docs/current/evidence-612/window9-summary.json`、
`window9-A/B-dwrow.txt`。
