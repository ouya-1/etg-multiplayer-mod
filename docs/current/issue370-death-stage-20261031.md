# #370 死亡脱落阶段：判据第 1 条（客机根 clip/帧）与三半合成（2026-10-31 续二）

上一版（本文件 06:xx 的初稿）只回答了两件事：主机 `OnPreDeath` 之后**通道**把碎片事实送到客机用了多久
（0–16 ms），以及原生死亡链自己把脱落推迟了多久。那一版明确写着「两条 LATE 不勾、判据第 1 条
（客机对应 clip 名一致、帧差 ≤2）本轮没有读数」。本轮补的就是这一条，并且把它写成一个可复算的分析器。

票面判据（各子票关闭条件第 1 条，原文）：

> 主机按 GUID 强制生成…客机在主机进入该相位后 30 帧或 500 ms 内对应 clip 名一致，frame 差不超过 2。

## 一、为什么必须新加一条只读采样

产品的三条相关出口都答不了这一条：

- 0x1B（碎片）只回答「几条碎片、什么时候重放」，不含根 clip/帧；
- #369 的子动画通道按定义**只覆盖根以外**的子动画器，票面也明确禁止拿它代证；
- 0x10 把姿态**应用**进副本（`ApplyEnemyBodyFrame`），但没有任何「客机副本现在是什么 clip/帧」的只读出口。

所以本轮在夹具里加了一段客机侧只读采样（`tests/RealPlayEnemyRoster.cs`，名单选项 `root`）：

```
ROSTER-ROOT-BEGIN  role=B entries=… tc=…
ROSTER-ROOT-STATE  role=B guid=… label=… <id=N|obj=…> <live=1|live=0> frame=… tc=…
                   clip=… frameIndex=… playing=… animEnabled=… spriteEnabled=…
ROSTER-ROOT-END    role=B guid=… label=… spawns=… slots=<key/tag:lines,…> tc=…
```

三处必须写清的事实：

1. **两个来源分开记**。产品在死亡终态时把副本从 `enemyStates` 摘掉，死亡剪辑是在**摘掉之后**
   才在那具 `AIActor` 上播的（`EtgMultiplayerDeathFx.PlayDeathAnimationThenCorpse`）。只看产品表，
   客机 21 具里 20 具的 `die` 一行都不会出现（native-370q/r/s 三轮实测）。所以采样同时扫
   `StaticReferenceManager.AllEnemies`，把「已离开产品表、仍属于名单的那几具」标成 `live=0`。
   两个来源的行都只是**读**，不播放、不 seek、不 enable。
2. **预算按来源分**。同一 GUID 在场景里可能本来就有别的复制体（native-370q：客机场景本来站着
   两具 `AngryBook`），把行数预算按 GUID 一刀切会让真正那一具的死亡段一行不剩。
3. **它不进产品**。这一段完全在夹具里，产品的捕获、发送、重放一行未改；本轮候选 DLL 与上一版一致
   （`61196209…`）。

## 二、判据（`tests/analyze_enemy_root_match.py`，自测 14 项）

- **「进入该相位」** = 主机那一具自己的 `OnPreDeath` 时标（夹具在 `HealthHaver.OnPreDeath` 上加的
  只记时标的委托；同机 `Environment.TickCount`，只有同机才能直接相减）。
- **「对应 clip」** = 主机 `OnPreDeath` **之后**第一次进入、且 `playing=1 && animEnabled=1` 的那条剪辑。
  同一毫秒里产品会先写「死亡前最后一帧」再写「死亡剪辑第 0 帧」（死灵书实测：`tc=646372484` 上
  `clip=charge dead=0` 与 `clip=die dead=1` 并存），所以同刻行优先取**已死**的那一行。
- **「以内」** = 客机第一次出现同名剪辑的 `tc` − 主机第一次出现该剪辑的 `tc` ≤ 500 ms（严格大于判 LATE）。
  另报一条 `delayVsPreDeathMs` = 同一行相对主机 `OnPreDeath` 的时差，两条之差是原生链拖的时间。
- **「frame 差不超过 2」** = 客机那一行与「不晚于它的最后一条主机同名采样」（同一窗口内没有就取
  该窗口内最早一条）的帧号之差。
- 客机整段没有出现该剪辑 → `NO_CLIENT_CLIP`（真缺陷方向，不用「没观测」顶替）；
  **主机自己就没播任何死亡剪辑** → `NO_HOST_DEATH_CLIP`（权威端的事实，判据第 1 条对这一具不成立，
  既不判过也不判失败，单独列出）；主机连 `OnPreDeath` 都没记到 → `NO_HOST_PHASE`（未观测）。

## 三、实测 `native-370w`（21 GUID，主机死亡观察 + 客机根采样全开）

候选与输入身份：`main ec005ae1` + 本轮夹具改动；`build/EtgMultiplayerMod.dll` `611962092A74DD15…`
（产品源码 384 文件、`srcDigest 63B27275B53C…`，与本轮前四轮同）。名单
`tests/fixtures/enemy-roster/roster-370-root.tsv`；两端同机、`-Floors 1 -Seconds 300`、停留 30 s。
回执 `build/goal-20261031/native-370w-execution.json`（before/after 输入校验均 True，exit=0）。

| 子票 | GUID | 主机死亡剪辑 | 判据第 1 条 | 时差 ms | 帧差 | 碎片（客机条数 / 资源卡） | `OnPreDeath`→碎片 ms |
|---|---|---|---|---|---|---|---|
| #125 红衣子弹 | `8bb5578f` | `die_front_left` | **OK** | 78 | 0 | 0（无碎片组件，N/A） | — |
| #126 骷髅子弹 | `336190e2` | `die_left` | **OK** | 15 | 0 | 0（N/A） | — |
| #126 骷髅戴盔 | `95ec774b` | `die_left` | **OK** | 79 | 1 | 0（N/A） | — |
| #131 西部子弹 | `5861e5a0` | `die_northeast` | **OK** | 109 | 1 | 0（N/A） | — |
| #135 怒书 | `c0ff3744` | `die` | **OK** | 15 | 0 | 9 / [4,10] | 500 |
| #135 怒书·蓝 | `6f229356` | `die` | **OK** | 47 | 0 | 10 / [4,10] | 265 |
| #135 怒书·绿 | `a400523e` | `die` | **OK** | 31 | 0 | 10 / [4,10] | 250 |
| #135 死灵书 | `216fd3df` | `die` | **OK** | 31 | 0 | 6 / [4,10] | **1141（LATE）** |
| #138 Bird | `ed37fa13` | `die_left` | **OK** | 46 | 0 | 10 / [4,10] | 15 |
| #138 Parrot | `4b21a913` | `die_left` | **OK** | 125 | 0 | 8 / [4,10] | 16 |
| #149 拟态·绿 | `abfb4543` | `mimic_greenchest_die` | **OK** | 109 | 0 | 12 / [5,16] | 390 |
| #149 拟态·银 | `d8d651e3` | `mimic_silverchest_die` | **OK** | 47 | 0 | 12 / [5,16] | 313 |
| #149 拟态·木 | `2ebf8ef6` | `mimic_woodchest_die` | **OK** | 78 | 1 | 9 / [5,16] | 250 |
| #151 拟态·黑 | `6450d201` | `die` | **OK** | 31 | 0 | 9 / [5,16] | 390 |
| #151 拟态·鼠 | `ac9d3455` | `die` | **OK** | 47 | 0 | 10 / [7,10] | 0 |
| #151 拟态·红 | `d8fd592b` | `die` | **OK** | 47 | 0 | 13 / [5,16] | 406 |
| #154 基座拟态 | `796a7ed4` | `die` | **OK** | 62 | 0 | 5 / [5,8] | 0 |
| #157 墙拟态 | `479556d0` | `die_north` | **OK** | 31 | 0 | 7 / [6,8] | 500 |
| #205 Mouser | `be0683af` | — | `NO_HOST_DEATH_CLIP` | — | — | 1 / [1,2] | 0 |
| #212 Chicken | `76bc4353` | — | `NO_HOST_DEATH_CLIP` | — | — | 6 / [6,10] | 0 |
| #212 Snake | `1386da0f` | — | `NO_HOST_DEATH_CLIP` | — | — | 0（N/A） | — |

**18 具的判据第 1 条成立**：最大时差 125 ms、最大帧差 1（票面 500 ms / 2）。同夹具的前一轮
`-370u` 是 14 具 OK（31–110 ms / 帧差 ≤1）—— 少掉的正是下面 3.3 节那四具头盔：那一轮用的名单还没有给
它们开主机死亡观察。两轮合起来，21 具里 18 具在这一条上成立，3 具是权威端事实（3.1）。

### 3.1 三条 `NO_HOST_DEATH_CLIP` 是权威端事实，不是客机缺陷

| GUID | 主机 `OnPreDeath` 那一行 | 下一行 |
|---|---|---|
| Mouser `be0683af` | `dead=1 clip=mouser_move_northwest frame=1 animEnabled=0` | 已销毁（`hp=-`） |
| Chicken `76bc4353` | `dead=1 clip=hit_right frame=0 animEnabled=0` | 已销毁 |
| Snake `1386da0f` | `dead=1 clip=snake frame=5 animEnabled=0` | 已销毁 |

主机自己在死亡那一帧把根动画器关了，没有任何死亡剪辑在播。判据第 1 条要求「客机…对应 clip 名一致」，
权威端没有可对齐的相位，所以这一条对有这些具**不成立**（不判过、不判失败）。它们的碎片那一半照判
（见上表：1/6 条落地，均在资源卡内）。

### 3.3 关于 `-370u` 那四具头盔（自我伤，如实记）

`native-370u` 的 `ROSTER-DEATH-BEGIN` 只有 16 条（idx=4…19），四个头盔（idx=0…3）只有
`ROSTER-SPAWN` + `ROSTER-OPTIONS`、没有死亡观察行。独立核验先把它定为「该轮名单未开这四条观察」。

**后续更正（核验原件时发现，原判断不准）**：`native-370u` 的回执**已经不在**（它属于清理掉的那批），
所以无法用回执哈希证明它当时用的是哪份名单；而现存的两份相关名单在仓库里都**从未被改写**——

| 名单 | 首次入库 | 现状 | 前四条的 `death=` |
|---|---|---|---|
| `roster-370-observe.tsv` | `d4bb3461` | 未改（`-370m`/`-370p` 回执哈希与现行文件一致） | **无** |
| `roster-370-root.tsv` | `d4bb3461` | 未改（`-370w` 回执哈希与现行文件一致） | 全部 `death=shards` |

所以「名单被后来覆盖」这一条**不成立**：`-370u` 只可能是用了当时同样存在、且前四条不带 `death=` 的
`roster-370-observe.tsv`（它的 idx=0…3 与 idx=20 正好是五条无 `death=` 的条目，其中四条正是这四个头盔）。
事实层面不变：那四个 GUID 在 `-370u` 里是**未观测**（既非通过也非失败），已由 `-370w` 补齐（四条全 `OK`）。

同时纠正另一处：`-370w` 的 `delayMs` 是 **78 / 15 / 79 / 109 ms**（帧差 0/0/1/1），不是「31–110 ms」。
另外 `channelMs`（主机 `[shard] tx` 与客机 `[shard] rx` 的 `tc` 之差）实测恒为 0，因为两端记录的是
**同一个时标**：它度量的是线上时标的陈旧度，**不能**单独用来证明通道延迟；正文凡以它为「通道时延」
的表述都按此理解。

### 3.2 头盔三张（#125/#126/#131）

它们没有 `SpawnShardsOnDeath`，碎片那一半按 N/A。判据第 1 条本轮**首次有读数**：`die_front_left` /
`die_left` / `die_left` / `die_northeast`，78 / 15 / 79 / 109 ms，帧差 0/0/1/1。头盔脱落本身走 0xD3：
主机 `[death-drop] tx` 三条、客机 `rx … ok=1` 三条，`OnPreDeath`→客机重放 16/16/16 ms，
`dropUnpaired=0 dropNotReplayed=0 dropNeverLanded=0`。

## 四、碎片那一半（判据第 2/3 条）

`tests/analyze_enemy_death_drop_trace.py` 对同一轮复算：

| 判据 | 读数 |
|---|---|
| 附属物（头盔）tx / 客机 rx | 3 / 3，配对 3、未配对 0、未重放 0、从未落地 0 |
| 碎片 tx / 客机 rx | 137 / 137，配对 137、未配对 0、未重放 0、从未落地 0 |
| 配对时差 | min 0 / p50 0 / p90 16 / **max 16 ms**，越 500 ms 门限 0 |
| 每具碎片数 vs 资源卡 | 16 具有碎片组件的身体全部落在区间内 |

**唯一还 LATE 的一条是死灵书 `216fd3df`：`OnPreDeath`→客机落地 1141 ms**，其中配对时差 0 ms、线上时标陈旧度 16 ms。
成因已在上一版钉死并且本轮再次复现：它的 `SpawnShardsOnDeath` 是 `deathType=1`（`OnDeath`），
原生触发点在 `HealthHaver.FinalizeDeath` = 死亡剪辑**播完**；这一具的 `die` 是 9 帧 @8 fps = 1125 ms。
即：判据第 1 条（clip 帧）它 OK，判据第 3 条（500 ms 内可见碎片）它按票面判 LATE，账单在原生剪辑上。

**#157 墙拟态本轮不再 LATE**：上一版 `-370m` 的 515 ms 是 15 ms 时标陈旧度 + 500 ms 原生事件帧
（`die_*` 第 6 帧 @12 fps）。本轮 `-370w` 是 500 ms 且时标陈旧度 16 ms —— 同一夹具下三轮里有两轮
（`-370n` 500/0、`-370p` 500/0、`-370w` 500/16）落在门限内，一轮（`-370m` 515/15、`-370u` 515/15）
刚过 500 ms 一点。**如实写：这一条是贴着门限的，不是稳过。** 它的机制（隐藏态动画器被关、事件帧
结构不可达；用原生 `BecomeMimic` 显形后事件帧可达）见上一版。

## 五、判据第 2 条（独立子物体相位）

`-370p` 的子动画逐槽分析（`build/goal-20261031/370p-child.json`，两端同机 12 槽）：

| 子票 | 槽 | 路径 | 判定 | 切换延迟 max | 帧差 max | clip 不一致 | missed |
|---|---|---|---|---|---|---|---|
| #156 墙拟态 | 2/2 | `vfx#0`、`vfx#0/spit vfx#0` | **PAIRED** | 16 / 15 ms | 2 / 1 | 0 | 0 |
| #154 基座拟态 | 1/1 | `shadow#0` | **PAIRED** | 15 ms | 1 | 0 | 0 |
| #150 拟态·黑 | 0/2 | `guns#0`、`shadow#0` | PAIRED_PARTIAL | 31 / 16 ms | 1 / 1 | 0 | 0 |
| #150 拟态·鼠 | 2/2 | `guns#0`、`guns#0/vfx#0` | **PAIRED** | 16 ms | 2 / 0 | 0 | 0 |
| #150 拟态·红 | 1/1 | `guns#0` | **PAIRED** | 16 ms | 1 | 0 | 0 |
| #159 Chain GunNut | 4/4 | `vfx#0`、`vfx#0/bullet limbs#0` ×2 | **PAIRED** | — | 0 | 0 | 0 |

`PAIRED_PARTIAL` 的残差只有 Mimic_Black 两个槽的 `appliedNotObserved`（客机收到了 `rx`，但在自己
的观测里没有独立看到那一段），`missed` 全 0、clip 不一致 0、帧差 ≤1 —— 按 #369 的口径这不算
「据以勾选」的 PAIRED。**所以 #151 的判据第 2 条本轮不勾。**

**#149 的判据第 2 条有结构性缺口**：票面列了 `Mimic_Green/left hand`、`right hand`（`GunHandController`）
与 `shadow`，但子动画清单里它的 `children: []`、本轮两端 `slots=0`。

`-370aa` 的挂点清点（只读，`ROSTER-ATTACH`）把缺口的**确切形状**读出来了：

| 端 | `Mimic_Green/left hand`、`right hand` | `WallMimic/right hand`、`left hand` |
|---|---|---|
| 主机 A | 节点在、`enabled=1`、**没有 `gun` 子节点** | 节点在、`enabled=1`、没有 `gun` 子节点 |
| 客机 B | 节点在、**`enabled=0`**（副本冻结段关掉了组件） | 节点在、`enabled=0`；且这一具生成时就 `activeInHierarchy=0` |

也就是说：**节点在两端都在**，缺的是「谁去驱动它」。`GunHandController.Start()` 才是创建枪
（`PickupObjectDatabase.GetById(GunId)` + `m_gun.Initialize`）和手（`AttachNewHandToTransform`）的地方，
而副本的组件在 `Start` 之前就被冻结了（`EtgMultiplayerMod.cs` 的副本组件循环），`Start` 永不执行 ⇒
两端都表现为「手节点在、枪节点不在」，客机还没人把枪画出来。补法沿用既有那条
「客机在副本上只跑一次原生 `Start`、之后只按权威位开关 renderer」的形状（与 `AIShooter.Initialize`
那条路同构），属于 #369 的产品改动，本票不做。**#149 本票的判据第 2 条不能勾。**

## 六、本轮勾了什么、没勾什么

子票的关闭条件不止「clip 一致」一条。逐条对判据（不是笼统说「通过」）：

| 子票 | 判据第 1 条（根 clip/帧） | 判据第 2 条（独立子物体） | 判据第 3 条（碎片/脱盔） | 本轮 |
|---|---|---|---|---|
| #125 红衣子弹 | OK 78 ms / 帧差 0 | 票面「0 个独立子动画」→ 无此项 | 脱盔 16 ms，`ok=1` | **可勾** |
| #126 骷髅子弹 | Skeleton OK 15 ms；戴盔 OK 79 ms | 同 #125 | 脱盔 16 ms（仅戴盔变体） | **可勾（戴盔变体）**，本体 N/A |
| #131 西部子弹 | OK 109 ms / 帧差 1 | 同 #125 | 脱盔 16 ms，`ok=1` | **可勾** |
| #135 怒书四色 | 四具全 OK（15/47/31/31 ms） | 票面无子物体项 | 死灵书 1141 ms **按票面判 LATE**；其余 250–500 ms | **不勾**（一条 LATE） |
| #138 Bird/Parrot | OK 46 / 125 ms | 票面无子物体项 | 10 / 8 条，均在 [4,10] | **可勾** |
| #149 木/银/绿拟态 | OK 109 / 47 / 78 ms | 票面列 `GunHandController`×2 + `shadow`；两端节点都在但**枪子节点都不存在**（`Start` 被冻结），客机 `enabled=0` | 9–12 条，均在 [5,16] | **不勾**（第 2 条无实现） |
| #151 红/黑/鼠拟态 | OK 47 / 31 / 47 ms | 黑 2 槽 `PAIRED_PARTIAL`；鼠 2 槽、红 1 槽 PAIRED | 9–13 条，均在 [5,16] | **不勾**（第 2 条非 PAIRED） |
| #154 基座拟态 | OK 62 ms | `shadow#0` PAIRED；两个 `ExplosionDebrisLauncher` 由 0xD3 的 debris 记录覆盖（本轮无 debris 行，见注） | 5 条，在 [5,8] | **可勾** |
| #157 墙拟态 | OK 31 ms（`-370w`）；另两轮 78 ms | 2/2 槽 **PAIRED** | 7 条，在 [6,8]；门限 500 ms 贴边 | **可勾**（见下） |
| #205 Mouser | 权威端无死亡剪辑 → 不适用 | 票面无子物体项 | 1 条，在 [1,2] | **可勾**（第 1 条不适用而非失败） |
| #212 Chicken/Snake | 权威端无死亡剪辑 → 不适用 | 票面无子物体项 | 6 条在 [6,10]；Snake 无碎片组件 | **可勾** |

**#157 的保留**：碎片那一条在四轮里贴着门限（500/500/500/515 ms；三轮的线上时标陈旧度 0–16 ms，见 §3.3 的口径说明）。
本文件不把「刚好 500」写成「稳过」；判据本身按「严格大于 500 判 LATE」，三轮通过、一轮 515 判 LATE。

注（#154）：本轮 `-370w` 的 0xD3 记录只有 3 条 helmet，**没有** `ExplosionDebrisLauncher` 的 debris 行；
`src/EtgMultiplayerEnemyDeathDrop.cs` 确实挂了这个组件的 `Launch`，但 PedestalMimic 这一具在夹具路径下
没有产生 debris。所以它的判据第 2 条我只能说「`shadow` 槽 PAIRED」，debris 这一半按未触发记，
不写成通过。

**不勾的三张**各有明确原因，不是「没观测」：死灵书是原生 1125 ms 死亡剪辑（LATE 成立）、
#149 是 `GunHandController` 的枪/手没有驱动（读数据见上文）、#151 是 Mimic_Black 两个槽只是
`appliedNotObserved`。

## 七、卸载、归档与清理

- 过滤后的逐端读数（`ROSTER-*`、`[shard]`、`[death-drop]`、子动画 `[enemy-child]`）按 gzip 归档到
  `build/goal-20261031/issue370-native/`：14 个文件、**3,252,029 B**，逐文件 SHA256 / 源文件字节数 /
  保留行数见 `build/goal-20261031/issue370-native-archive.json`。这不是原始日志，是能复算本文件
  每一张表的那些行。
- 本轮 11 次原生运行（`-370g`…`-370w`）与 7 次离线编译目录逐项退役；只保留 `-370m`（#157 的
  隐藏态反证）、`-370n`（全条目观察，头盔时标）、`-370p`（子动画 12 槽）、`-370w`（本轮主证据）。
  清理前后占用与退役清单见 `build/goal-20261031/cleanup-370-round2.json`。
- **本轮有一个已知的自我伤**：`roster-370-root.tsv` 在 `-370u` 之后被改写成「21 条全开」，
  `-370u` 那四具头盔因此只有 `ROSTER-SPAWN` 没有死亡观察行。该事实已由独立核验确认为
  「名单未开观察」，并已用 `-370w`（同一夹具、名单全开）补齐。`-370u` 的 JSON 不携带名单快照，
  这一点也记在这里，避免被读成「产品那四具没有死亡」。

## 八、身份

- 源码：`main ec005ae1` + 本轮夹具/分析器改动（工作区未提交前，身份以
  `build/_native-370w-identity.json` 的 `srcDigest 63B27275B53CC871…` / `inputs` 为准）。
- 候选 DLL `build/EtgMultiplayerMod.dll` `611962092A74DD15CD58375EF68B744FEC6B88AA452D4CBA9A5A44CBD583914F`
  （DLL 字节不可复现，身份以源码树为准）。
- 夹具 `tests/RealPlayEnemyRoster.cs`；分析器 `tests/analyze_enemy_death_stage.py`、
  `tests/analyze_enemy_root_match.py`、`tests/analyze_enemy_death_drop_trace.py`；
  剪辑预算 `tools/enemy_death_clip_budget.py`；名单 `tests/fixtures/enemy-roster/roster-370-*.tsv`。
