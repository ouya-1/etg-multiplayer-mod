# #434 R2 原生窗口：Elimentaler 真实命中，自然解除碎裂（2026-11-06）

关联 [#434](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/434)、PR #435。
分支 `audit/434-status-crystals`，候选 `cb5bc47c`，协议 162 / 插件 0.162.0 / 0xDE。

## 一、先说结论

R2 的两个判据里，**两端集合已成立且窗口完整**；**自然解除碎裂的读数已取到，但所在窗口被系统内存中止、没有 `result.json`，因此不记作完整原生窗口**。

| 判据 | 读数 | 结论 |
|---|---|---|
| 正常 Elimentaler 达到 `IsCheezen` | `gun=626 name=Resourceful_Rat_Gun`、`cheezen=1`、`dead=0` | **成立** |
| 两端核集合 | 六颗逐个同 `res` 同坐标，两端同一 `tc` | **成立**（`crystal434-r11`，见下） |
| 自然解除碎裂 | `CheeseAmount` 平滑 100→0 用 5.00 秒（= 100/20），六颗 `Attached→Debris`，两端 Δtc=16ms | **读数已取到，窗口不完整** |

**「碎裂」在原生里不是对象消失，是阶段翻转**：`GameActorCheeseEffect.DestroyCrystals`
（`decompiled/GameActorCheeseEffect.cs:283-310`）把晶体移出实体、挂 `DebrisObject` 并
`Trigger` 飞散。夹具只读产品的 `record.phase`，不写任何字段。

## 二、窗口 `crystal434-r11`（读数完整，但窗口被中止）

**窗口状态**：`build/crystal434-r11/result.json` **不存在**——runner 跑到 246 秒时被 harness
因系统内存告急中止（不是产品失败、不是游戏崩溃；两个 EtG 进程已随之退出，无残留）。
所以本窗**没有 `status=PASS`**，按「缺证即缺证」不记作完整原生窗口。

下面全部读数都是在窗口运行期间由游戏自己写进 `realplay.log` 的，不是事后补的。
A 端 `realplay.log` 205 KB / B 端 138 KB，双双停在 `246.6s` 的同一处。

夹具 `roster-434-cheese-heal.tsv` = `crystangun=626;crystalheal;dwell=45`。
`crystalheal` 让停火后每帧 `actor.healthHaver.FullHeal()`（`HealthHaver.cs:502`，原生公开 API），
把「死亡」这个变量摘掉——理由见第三节。

`CheeseAmount` 的完整衰减（主机侧，`hp` 全程满值）：

```
77.48  amount=100.00  cheezen=1  hp=81.0   effects=1  tc=382631187
82.46  amount=0.35    cheezen=1  hp=100.0  effects=1  tc=382636156
82.47  amount=0.18    cheezen=1  hp=100.0  effects=1  tc=382636171
82.48  amount=0.02    cheezen=1  hp=100.0  effects=1  tc=382636171
82.49  amount=0.00    cheezen=0  hp=100.0  effects=0  tc=382636187
```

- **平滑降到 0，无跳变**；`100.00 → 0.00` 用 **5.00 秒**，正是 `100 / FreezeDispelFactor(20)`；
- `hp` 全窗 583 行读数为 `100.0`（死亡路径排除）、`falling=0` 全窗 596 行（掉坑路径排除）；
- 归零那一刻 `effects 1→0`、`cheezen 1→0` —— `IsFinished` → `RemoveEffect` → `OnEffectRemoved`。

两端建出（**逐个相同**）：

| id | 主机 res / 坐标 | 客机 res / 坐标 |
|---|---|---|
| 1 | 2 / 177.41,23.38 | 2 / 177.40,23.37 |
| 2 | 0 / 177.20,24.18 | 0 / 177.20,24.17 |
| 3 | 0 / 176.77,23.64 | 0 / 176.77,23.63 |
| 4 | 0 / 176.31,23.38 | 0 / 176.31,23.37 |
| 5 | 1 / 176.79,23.17 | 1 / 176.79,23.16 |
| 6 | 1 / 177.11,22.80 | 1 / 177.11,22.79 |

主机挂 `GunNut(Clone)`、客机挂 `EtgmEnemy_60`（同一具敌人的两端副本），`activeSelf=1`、`flags=57`。
坐标差 ≤0.01 是两端各自主循环的时刻差，落在同一 `tc=382631187`。

自然解除碎裂（**同一帧六颗全翻**）：

```
A  82.49 tc=382636187  seq=1..6  phase=Attached->Debris
B  71.69 tc=382636203  id=1..6   phase=Attached->Debris instance=1 parent=VFX at=…,25.98…
```

- 主机 `parent` 从 `GunNut(Clone)` 变成 VFX 根（原生 `DestroyCrystals` 的
  `first.transform.parent = SpawnManager.Instance.VFX`，`:283`）；
- 客机 `parent=VFX`、`instance=1`（对象仍在，不是被抹去）；
- 两端 **Δtc = 16ms**；从建出（77.48）到碎裂（82.49）共 **5.01 秒**，与衰减时长一致。

## 三、r8/r9 为什么看起来成立却作废

`crystal434-r8`（`status=PASS`）的主机侧读数与本窗形状相同：

```
76.94 tc=381603265  六颗 Attached   CheeseAmount=100.00
79.91 tc=381606234  六颗 Attached->Debris   CheeseAmount=0.00
B 69.50 tc=381606265  六颗 Attached->Debris  parent=VFX   （Δ31ms）
```

**但它不可归因**：`GameActorCheeseEffect` 有**两条**清 `CheeseAmount` 并 `DestroyCrystals`
的路径，读数上完全同形——

- `:93` `OnEffectRemoved` —— 自然解除（`IsFinished` 判 `CheeseAmount <= 0`，`:84-87`）；
- `:56` `OnActorPreDeath` —— **敌人死亡**。

`crystal434-r10` 加了 `hp` 读数后暴露污染：

```
76.34 CRYSTALSHOT-END hp=74.0 cheezen=1 shots=4
78.50 amount=56.71 falling=0 dt=0.0063 hp=11.5 effects=1
78.54 amount=0.00  falling=0 dt=0.0205 hp=0.0  effects=1
```

停火后 2.2 秒内 `hp` 从 74 掉到 0（`74→68.5→63→48→42.5→34.5→19.5→11.5→0`，
每档约 33 个采样）。**停火不等于不掉血**：Elimentaler 命中在地面留下奶酪 Goop，
目标持续受伤害。血归零走的就是 `OnActorPreDeath` 那条死亡路径——不是自然解除。

r8/r9 没记 `hp`，无法排除，**那两窗的碎裂读数作废**。`crystal434-r6` 同样有跳变
（`51.47→0.00`），也不作数。三窗的跳变点各不相同（51.47 / 41.11 / 62.17），
正是「采样空隙 + 死亡路径」的表现，而 r11 的平滑曲线（100→0，无跳变）与之形成对照。

**`ROSTER-KILL dead=0` 不能当活着的证据**：r10 的 `hp=0.0` 在 78.54，
`ROSTER-KILL` 到 108.59 才记——那个 `dead=0` 是 roster 收尾时的返回值语义。

## 四、R2 判据逐条

| R2 原文 | 读数 | 结论 |
|---|---|---|
| 正常 Elimentaler 达到 `IsCheezen` | `gun=626`、`cheezen=1`、`dead=0` | 成立 |
| 两端核集合 | 六颗逐个同 `res`、坐标差 ≤0.01、同一 `tc` | 成立 |
| 自然解除碎裂 | 平滑 5.00s 衰减 + 两端六颗 `Attached→Debris`、Δtc=16ms | 成立 |
| 不伪造 same tick | 两端各记自己的 `tc`，差值如实写 | 成立 |

## 五、夹具侧本轮修掉的三处（都会让读数失真）

1. **`crystalreset` 是死代码**：`GameActorCheeseEffect.IsFinished` 重写了基类，只看
   `actor.CheeseAmount <= 0f`（`:84-87`），**完全不读 `duration`**。
   上一轮「把 `duration` 调短 2 秒」对奶酪是空操作（`crystal434-r3`：reset 后 28.5 秒
   才 gone，且那不是 reset 造成的）。已删除该选项与助手函数。
2. **主机侧身份键用错字段**：产品每 50ms 重采一次 `CaptureStatusCrystal`，每次都
   `++statusCrystalSequence`（`src/EtgMultiplayerStatusCrystals.cs:158`），拿 `sequence`
   当键会让每颗晶体每 50ms 被判成「新晶体 + 上颗消失」——`r3` 因此写出 3126 条「在册」
   + 3120 条「gone」，全是假的。改用 `record.instance`（创建时分配一次，`:117`）。
3. **客机侧把 `instance == null` 直接跳过**：产品的 `ApplyStatusCrystal` 在 Gone 时
   `Destroy(crystal.instance); crystal.instance = null;`（`:257-261`），跳过就等于
   这条永远不在 `alive` 里、永远判不出 gone。已改为不跳过。

## 六、边界

- **`crystal434-r11` 没有 `result.json`**：runner 被系统内存中止（246 秒处），
  读数已在盘上但窗口不算完整。要记作正式原生窗口，需在内存充足时复跑一次同夹具。
- 「与 Freeze 组合独立终态另记」未跑：本窗口只有奶酪一种 `kind`。
- 音效/Goop 按票面归属原票，不在本窗——但 Goop 的**伤害**已用 `FullHeal` 隔离，
  并在读数里以 `hp` 如实记录。**本窗因此不回答「奶酪伤害/Goop 伤害」是否同步**。
- 单一窗口、同机双进程；Steam/异地四端属 #15。
- 本轮只覆盖存活普通敌人；Boss、尸体不在范围内。
- 未用 WINDOW 配对：所有比对都是同一采样点逐个字段，没有靠 Δt/Δseq 窗口推断的判据。
