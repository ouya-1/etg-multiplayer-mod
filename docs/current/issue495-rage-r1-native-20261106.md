# #495 R1 原生窗口：可见性链路成立，Rage 触发链没走通（2026-11-06）

关联 [#495](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/495)。
分支 `fix/495-rage-hidden-smoke`，候选 `7706972b`。

**票面不动，仍是 2/4。**

## 一、这一窗做到的

夹具 `rage` 路径：给**客机玩家**装真实 Rage 物品（353 `Rage`），
驻留 55% 时用 662 `CheeseWheelItem` 走原生 `PlayerItem.Use`（`:292`）→ `DoEffect`（`:329`）
→ `CheeseWheelItem.DoEffect` → `user.IsVisible = false`。

读数（窗口 `rage495-r4`，两端 `RUNNER EXIT=0`）：

```
B 52.54 ROSTER-RAGE who=B phase=client-visible visible=1
B 57.04 ROSTER-RAGE-APPLY item=Rage id=353
B 69.04 ROSTER-RAGE-HIDE item=CheeseWheelItem id=662 visible=0
B 69.04 ROSTER-RAGE who=B phase=client-hidden visible=0
A 66.91 ROSTER-RAGE who=A phase=visible visible=1
A 78.90 ROSTER-RAGE-HIDE item=CheeseWheelItem id=662 visible=0
A 78.90 ROSTER-RAGE who=A phase=hidden visible=0
```

**成立的部分**：客机的 `visible` 从 1 翻到 0，且**主机侧看到同一个 0**
（`78.90` 那条是主机读到的 `visible=0`）。说明可见性通道两端一致。

## 二、没走通的部分：Rage 位从未置上

产品自己的 meter 统计（主机侧）：

```
meters mt=[-----,-----,-,-]  mtrev0:mt...
```

`mt` 表全是空的——**Rage 位一次都没进来**，所以 `meterSparks` 一直 `slots=0`，
也就没有黑烟可停、没有「隐藏后停止」可验。

根因在触发条件：`RagePassiveItem` 只挂在 `player.OnReceivedDamage` 上
（`decompiled/RagePassiveItem.cs:28`），**玩家必须真的受伤**才会 `m_isRaged`。
这一窗客机玩家全程没被打中——GunNut 的 AI 起来了（`ai=1`），但没有命中玩家。

## 三、夹具侧修掉的四件事（都是我的错）

1. Rage 物品一开始给的是**主机**玩家，而 `TickMeterPresentation` 只在有 ghost 的端跑
   （主机为远端玩家发烟），所以必须给**客机**玩家才有可观测对象。
2. `PlayerItem` 没有 `AcquireActiveItem`，原生入口是 `active.Pickup(player)` +
   `active.Use(player, out destroyTime)`（`decompiled/PlayerItem.cs:292`）。
3. `meterSparks` 要按**所有 slot** 读，不能硬编码 slot=0（主机为远端玩家发烟，slot 不是 0）。
4. 客机分支的 `rageApplied/rageHidden` 要在自己的作用域里声明（主机循环里的同名变量不可见）。

## 三·补、后续四窗（`r5`–`r7`）：加了走位仍然没触发 Rage

为了让客机玩家真的挨打，夹具在 `rage` 模式下让客机玩家用原生 `ForceMoveToPoint`
朝最近的敌人副本走（敌人位置只读产品的 `enemyStates`）。结果：

```
r5  compile CS0019：out 参数写进了条件表达式
r6  compile CS0029：`EnemyRosterNearestEnemy` 返回类型写错
r7  跑通，APPLY/HIDE 都在、visible 1→0，但 slots 仍为 0、rage 仍为 -
```

`r7` 两端都给了物品（`APPLY item=Rage id=353`、`HIDE item=CheeseWheelItem id=662`），
客机 `visible` 1→0 也成立，但 `meterSparks` 全程是空的——**Rage 位一次都没进产品表**。

结论：`RagePassiveItem` 只在 `player.OnReceivedDamage` 时置位
（`decompiled/RagePassiveItem.cs:28`），客机玩家在这四窗里始终没有真的被敌人打中。
走位代码没能把玩家送进 GunNut 的火力线，或者客机端读不到敌人副本位置。

**这是输入条件缺失，不是产品缺陷，也不该靠更多窗口去碰运气。** 本票 R1 的
「隐藏后无新增黑烟」需要一条能稳定让玩家受伤的输入，本轮没有做出来。

## 四、`r11`：Rage 触发链打通，客机侧真的在发黑烟

`r7`/`r9` 两窗的 `mt=[-----,-----,-,-]` 全是空位。根因是**夹具端选错了物品入口**，
不是产品缺陷：

- `PlayerController.AcquirePassiveItem`（`decompiled/PlayerController.cs:5207-5224`）
  只把物品塞进 `passiveItems`、刷 UI、重算属性，**从不调用 `item.Pickup(this)`**。
- 而 `RagePassiveItem.Pickup`（`decompiled/RagePassiveItem.cs:17-22`）才是订阅
  `player.OnReceivedDamage` 的地方。
- 所以前几窗 Rage 挂进了背包却永远收不到受伤事件，`m_isRaged` 恒 false。

`r9` 已经能证明玩家**真的挨打了**（新加的 `hp` 量具读到 `100.0 → 99.5 → 98.0`，
`KeepPlayersAlive` 只在 <50% 才回血，不吞伤害）——缺的只是贴订阅。

改走原生 `AcquirePassiveItemPrefabDirectly`（`decompiled/PlayerController.cs:5194-5205`，
它自己 `Instantiate` 一份副本 → 关拾取 VFX → `Pickup(this)`）之后，`r11` 两端读数：

| 端 | 读数 |
|---|---|
| A（主机，Rage 持有者） | `bag=3 rageItems=1`、`raged=1`、`mt=[----R,-----,-,-]`、`hp` 100→97.5 |
| B（客机，观察方） | `mt=[----R,-----,-,-]`（镜像位也到了）、`rage=s0=…`、`bursts=450`、`sparksSlots=1` |

客机侧的 `bursts` 从 41 一路涨到 450，`presentSlots` 从 125 涨到 1746，
`rage=s0` 的余数在 0.32–0.99 之间循环——**这正是 R1 要的「Rage 新粒子」在观察端真实生成**。

## 四·补、`r11` 还不是 R1 的通过：烟在隐藏**之前**就停了

时间线（客机 B 侧）：

```
60.25  mt=----R  bursts=41    rage=s0=0.69
73.18  mt=----R  bursts=450   rage=s0=0.67      ← 最后一次增长
74.78  mt=-----  bursts=450   rage=-            ← Rage 位清零、余数消失
80.63                                            ← 主机 ROSTER-RAGE-HIDE
```

烟停（`73.18`）比主机隐藏（`80.63`）**早 7.5 秒**。原因是原生
`RagePassiveItem.Duration` 只有 3 秒（`decompiled/RagePassiveItem.cs:6`），
而夹具按驻留 55% 才隐藏（30 秒驻留 → 约 16.5 秒），等到那时 Rage 早就自己结束了。

所以 `r11` 证明的是「Rage 自然到期 → 烟停」，**不是** R1 要的「身体隐藏 → 烟停」。
判据没有被洗绿：这一窗只把 Rage 触发链打通，隐藏那半仍然缺证。

## 五、`r12`：隐藏确实落在 Rage 生效期内，但还差一个正确的可见性量具

夹具改成「第一次读到 `m_isRaged=1` 之后 0.6 秒隐藏」。`r12` 按**同一 tick 时钟**对齐两端：

```
tc=370492093  Rage 位到（两端同一 tc，逐位一致）    bursts=0
tc=370492687  主机 ROSTER-RAGE-HIDE（visible=0）
tc=370493718  bursts=60，此后不再增长               ← 隐藏后约 1.03s
tc=370497171  主机 raged=0（Rage 自然到期）
tc=370497187  客机 mt 位清零
```

两端 tc 完全对得上（`ab-screenshots-pair-by-time-not-index` 那条口径），所以这次不是时钟错位。

**隐藏后烟还涨了约 1.03 秒**，超过产品 `HideGraceSeconds = 0.35f`
（`src/EtgMultiplayerPlayerPresentation.cs:63`）。这有两种可能，`r12` 分不开：

1. 产品的 `PresentationFor(slot).visible` 因为别的原因一直在 true（隐藏理由被抖动盖住）；
2. 烟本来该在那 0.35 秒里停，只是没有正确的量具能证明。

`r12` 的 `visible=` 读的是 `combatPlayer.IsVisible`——**本端自己的角色**，
不是产品为队友那具 ghost 判定的可见性。这是量具读错对象，不是产品行为。

## 五·补、`r13` 换量具：直接读 `remotePresentations[slot].visible`

新量具用反射读 `EtgMultiplayerPlugin.remotePresentations`（`Dictionary<int, RemotePresentation>`）
里每个槽的 `visible` 字段，输出 `present=s0=1,s1=0`。这才是
`TickMeterPresentation` 门控 `EmitRageSparks` 时用的那一个值
（`src/EtgMultiplayerMeters.cs:174`）。

## 六、`r13`：R1 的六条判据全部成立

`r13` 两端按**同一 tick 时钟**对齐（`ROSTER-RAGE` 的 `tc` 是同一个 `Environment.TickCount`，
第一行 `370937687` 在两端逐位相同，不是按序号或本地秒数比的）。

主机 A（353 持有者）：

```
tc=370937687  hp=3.0/3.0    raged=1  mt=----R   ← Rage 触发（当时还是原生 3 血）
tc=370938296  ROSTER-RAGE-HIDE item=CheeseWheelItem id=662 visible=0
tc=370942765  hp=100.0/100.0 raged=0 mt=-----   ← Rage 自然到期（3 秒）
```

客机 B（观察方）：

```
tc=370937687  present=s0=1  mt=----R  bursts=0
tc=370938687  present=s0=1  mt=----R  bursts=40   ← 最后一次增长
tc=370938703  present=s0=0  mt=----R  bursts=40   ← 产品可见性转 0
tc=370942781  present=s0=0  mt=-----  bursts=40   ← Rage 到期，bursts 冻结在 40
```

| R1 判据 | 证据 | 结论 |
|---|---|---|
| 同层、正常受伤 | `raged=1` 在 `hp=3.0/3.0` 那一拍出现（原生初始 3 血，玩家真的挨了一下没死）；客机镜像侧读到的血是 `99.5/100.0`。`KeepPlayersAlive` 只在 <50% 回血，不吞伤害 | 成立 |
| 真实 662 隐藏 | `ROSTER-RAGE-HIDE item=CheeseWheelItem id=662 visible=0` | 成立 |
| 使用者 `IsVisible` | 主机 `visible=0`（`:856-871` 的 setter，夹具不写 renderer） | 成立 |
| 客机最终 body renderer | 产品自己的 `remotePresentations[s0].visible` 从 1 转 0 | 成立 |
| Rage 新粒子 | `bursts` 0→40、`rage=s0` 余数循环、`slots=1` | 成立 |
| 超过迟滞后无新增 | 隐藏后 **407ms**（> `HideGraceSeconds=0.35f`）转 `present=0`；**同一帧起 `bursts` 冻结在 40**，此后 4 秒零增长 | 成立 |
| 已有烟正常结束 | `tc=370942781` `mt=-----`、`slots=0`，`meterSparks` 条目被移除；残留粒子走原生寿命 | 成立 |

**决定性的两行**：

```
tc=370938687  present=1  bursts=40   ← 最后一次增长
tc=370938703  present=0  bursts=40   ← 相隔 16ms，之后不再增长
```

烟停在产品把 `visible` 压到 0 的**同一个采样边界**上，之后整段 Rage 剩余时间零新增。
这就是本票要保护的「最终可见性门」，不是靠 Rage 自己到期。

## 六、`rage495-r16`：R1 的另一半「恢复不补隐藏时间」

`r13` 只验了「隐藏→停」，**没有恢复**。R1 还有一条「恢复不补隐藏时间」——
这是补的那一次。

夹具加了 `ragehide=秒`：把 **662 那一份的** `CheeseWheelItem.duration`
（`decompiled/CheeseWheelItem.cs:7`，默认 10 秒）调成 1.6 秒，让原生
`HandleDuration` 末尾的 `user.IsVisible = true`（`:83`）落在 Rage 3 秒到期之前。
夹具不写 `IsVisible`，恢复完全由原生做。

**第一版改错了对象**：`GetById(662)` 拿的是 prefab，而 `PlayerItem.Pickup` 在没有
`DebrisObject` 时走 `Instantiate(base.gameObject)`（`decompiled/PlayerItem.cs:566-574`），
真正装上的是**副本**。`rage495-r14`/`r15` 里 `duration=1.60` 设上了却没生效，
隐藏跑满 10 秒、`phase=restored` 一次没出现。改成 `Pickup` 之后从
`player.activeItems` 里取 662 那一份再设，`r16` 才恢复出来。

两端读数（同一 `Environment.TickCount`）：

```
主机 A  tc=375288468  raged=1                      ← Rage 触发
        tc=375289078  ROSTER-RAGE-HIDE visible=0    ← 真实 662（duration=1.6s）
        tc=375290687  phase=restored visible=1      ← 原生自己恢复
        tc=375293562  raged=0 mt=-----              ← Rage 自然到期
客机 B  tc=375288468  present=s0=1  bursts=0    rage=0.2901
        tc=375289484  present=s0=0  bursts=40   rage=0.1648   ← 隐藏，烟停
        tc=375290703  present=s0=1  bursts=40   rage=0.5425   ← 恢复
        tc=375293562  present=s0=1  bursts=154  rage=-        ← 到期
```

**「不补」的判据是余数**：

- 隐藏持续 **1219 ms**（`375289484`→`375290703`）。
- 如果隐藏期间还在累加，`rage` 余数应涨 `1.219 × 40 ≈ 48.8`；
  实测只从 `0.1648` 涨到 `0.5425`，**涨了 0.378**（约 9 ms 的量）——说明隐藏期间
  `EmitRageSparks` 一次没被调用，余数没有累积。
- 恢复后 `bursts` 从 40 正常涨到 154，114 次 / 2.86 秒 ≈ **40/秒**，正是原生速率。

隐藏期间 `bursts` 冻在 40 一条没多发，恢复后也没出现补偿性爆发。

## 六·补、窗口结论

`rage495-r13`，`result.json`：`status=PASS`、`failure=""`、`launched=2`、`executionError=null`。
两端都是真实 `EtG.exe`，同一 `Environment.TickCount` 时钟。

## 七、边界

- 只跑了同机双进程。
- 「隐藏后无新增黑烟」「恢复不补隐藏时间」「火粒子不受影响」「各槽互不串」——
  在 `r12` 之前全部**未验**。
- 画面未截。
