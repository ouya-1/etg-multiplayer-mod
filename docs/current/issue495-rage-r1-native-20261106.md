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

**根因已定位**：roster 的敌人生成点按**主机玩家**的位置算
（`EnemyRosterSpawnPoint(room, player, ...)` 里的 `player` 是主机侧 `PrimaryPlayer`），
而客机玩家在另一处。`r7` 实测 GunNut 生成在 `179.50,21.50`，客机玩家那一带在
`138–152` 附近，**相距 30 格以上**，站在那儿永远不会被它打到。
夹具加的「朝最近敌人副本走」也没能把玩家送过去（`ForceMoveToPoint` 被房间地形挡住，
没有寻路）。

**这是输入条件缺失，不是产品缺陷，也不该靠更多窗口去碰运气。** 本票 R1 的
「隐藏后无新增黑烟」需要一条能稳定让玩家受伤的输入，本轮没有做出来。

这条阻塞同样卡着 #519（受伤愤怒脸谱）——它也要「真实 353 本人正常挨打」。
要一次解决两张票，得先给 roster 补一条「让指定端玩家稳定挨真实敌人伤害」的输入
（比如把敌人直接生成在目标玩家身边，而不是主机玩家身边）。

## 四、下一步（留给下一次）

要验「隐藏后停止新增黑烟」，必须先让客机玩家**真实受伤**触发 Rage。可选的干净路径：
让客机玩家站到 GunNut 的射击线上等它命中（不关伤害、不强杀、不传送），
或者用 216 `CardboardBoxItem` 那条附着路径做对照。这两条本轮都没做。

## 五、边界

- 只跑了同机双进程。
- 「隐藏后无新增黑烟」「恢复不补隐藏时间」「火粒子不受影响」「各槽互不串」全部**未验**。
- 画面未截。
