# #434 R1 原生窗口：Cold45 真实命中，六颗晶体两端逐个对齐（2026-11-06）

关联 [#434](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/434)、PR #435。
分支 `audit/434-status-crystals`，候选 `cb5bc47c`，协议 162 / 插件 0.162.0 / 0xDE。

## 一、入口

R1 写的是「正常 Cold45 命中普通 GunNut 达到完全冻结且敌仍活」。
`Cold45` = `PickupObjectId 223`（prefab 名 `Cold_45`，实测读到的也是这个名字）。

夹具新增 `crystangun=<id>` 路径：装备该枪 → 既有原生 `CombatTick` 走过去开火 →
产品登记表里出现晶体即停火（继续打会打死，R1 要求敌仍活）。
冻结门限、三类晶体的随机挑选、生成位置全部由原生
`GameActorFreezeEffect`（`decompiled/GameActorFreezeEffect.cs:102/119/123`）决定，
夹具不掷骰、不造晶体。

## 二、读数（窗口 `crystal434-r1`，两端 `RUNNER EXIT=0`）

```
A 69.80 ROSTER-CRYSTALSHOT-BEGIN gun=223 name=Cold_45 actorHp=100.0 frozen=0
  71.38 ROSTER-CRYSTALSHOT-END   crystals=6 dead=0 hp=76.0 frozen=1 shots=5 tc=358681328
```

主机侧六颗（`parent=GunNut(Clone)`、`activeSelf=1`）：

| seq | res | 位置 | dy |
|---|---|---|---|
| 1 | 0 | 177.02, 22.63 | 3.31 |
| 2 | 0 | 176.46, 22.83 | 3.52 |
| 3 | 0 | 176.21, 23.02 | 3.71 |
| 4 | 0 | 175.92, 22.63 | 3.31 |
| 5 | 1 | 176.20, 22.19 | 2.88 |
| 6 | 2 | 176.66, 21.92 | 2.60 |

客机侧六颗（`parent=EtgmEnemy_60`、`activeSelf=1`、`flags=57`）：

| id | res | 位置 |
|---|---|---|
| 1 | 0 | 177.02, 22.63 |
| 2 | 0 | 176.46, 22.83 |
| 3 | 0 | 176.21, 23.02 |
| 4 | 0 | 175.92, 22.63 |
| 5 | 1 | 176.20, 22.19 |
| 6 | 2 | 176.66, 21.92 |

**逐个坐标完全相同，资源分布也完全相同**：`res=0` 四颗、`res=1` 一颗、`res=2` 一颗。
主机 `tc=358681328` 对客机 `tc=358681343`，**Δ15 ms**。

客机的自然解冻脱落（按产品自己的 `statusCrystalClient` 表）：

```
66.28 gone id=6   66.33 gone id=5   66.47 gone id=1/2/4   66.57 gone id=3
```

六颗各自被产品退休，没有残留。

逐条对 R1：

| R1 要求 | 读数 | 结论 |
|---|---|---|
| 正常 Cold45 命中 | `gun=223 name=Cold_45`，5 发 | 成立 |
| 达到完全冻结 | `frozen=1` | 成立 |
| 敌仍活 | `dead=0 hp=76.0`（100→76） | 成立 |
| 两端同资源 | 六颗逐个 `res` 相同 | 成立 |
| 两端同数量 | 各 6 | 成立 |
| 两端同相对根位置 | 六颗逐个坐标完全相同 | 成立 |
| 两端同挂接 | 各自实体根（`GunNut(Clone)` / `EtgmEnemy_60`） | 成立 |
| 两端同可见性 | 两侧 `activeSelf=1` | 成立 |
| 正常解冻脱落 | 客机六颗逐颗 `gone` | 成立 |

## 二·补、第二窗 `crystal434-r1b`：换了一组随机资源，两端仍然逐个相同

原生每次冻结随机挑资源，所以第二窗的分布与第一窗不同，正好当对照：

```
A  ROSTER-CRYSTALSHOT-END crystals=6 dead=0 hp=76.0 frozen=1 shots=5 tc=359047984
   1 res=1 176.69,22.63   2 res=0 176.54,23.04   3 res=2 176.23,22.98
   4 res=0 175.64,22.63   5 res=1 176.21,22.22   6 res=0 176.72,21.77
B  1 res=1 176.69,22.63   2 res=0 176.54,23.04   3 res=2 176.23,22.98
   4 res=0 175.64,22.63   5 res=1 176.21,22.22   6 res=0 176.72,21.77   tc=359048000
```

第一窗是 `0,0,0,0,1,2`、第二窗是 `1,0,2,0,1,0` —— **两窗的资源组合不同，两端却依然逐个相同**，
说明跟随的是同一批实例而不是巧合。

## 三、夹具侧缺陷（本轮修掉两处）

1. **主机侧归属判错**：第一版用 `parent.IsChildOf(actor.transform)` 判「这颗晶体是不是这一具的」，
   而解冻时产品会把晶体移出实体（原生 `DestroyCrystals` 把同一对象移到 VFX 根），
   于是下一帧同一批晶体就被判成「别人的」，**6 颗全在 1 帧内被报 `gone`**。
   改成按产品的 `record.enemyId` 认领（`EtgMultiplayerStatusCrystals.cs:114` 赋值）后消失。
2. `Member<T>` 在这个 partial 里不存在（只在几个测试类里），改为就近的 `CrystalField`/`CrystalText`。

**仍未修的一处（量具噪声，不影响上面的判据）**：主机侧 `state=gone` 不可信——`statusCrystalHost`
的 key 是晶体 GameObject，产品解冻时会把对象移走再建新对象，于是同一帧里刚记过的 6 个 key
一起判成 gone，随后又冒出 seq=7/8 的新晶体。客机侧按产品自己的实例表统计，六颗逐颗 `gone`
是干净的，所以「正常解冻脱落」这一条由客机侧读数回答，主机侧 gone 只当噪声，不写进判据。

## 三·补、R2 奶酪（窗口 `crystal434-r2`）：建出来了，但**没有观测到自然解除**

```
A 68.71 ROSTER-CRYSTALSHOT-BEGIN gun=626 name=Resourceful_Rat_Gun actorHp=100.0
  70.22 ROSTER-CRYSTALSHOT-END   crystals=6 dead=0 hp=71.5 frozen=0 cheezen=1 shots=4 tc=359386687
B 59.62 六颗 res=1,1,1,2,1,0  parent=EtgmEnemy_60  activeSelf=1  tc=359386703（Δ16ms）
```

成立的部分：`Elimentaler`（实际 prefab 名 `Resourceful_Rat_Gun`，`PickupObjectId 626`）
真实命中后 `cheezen=1`、目标存活（`dead=0`，100→71.5），**两端六颗的资源逐个相同**
（1,1,1,2,1,0），挂接与可见性一致。

**未成立的部分**：客机侧整窗没有任何一颗报 `gone`——20 秒驻留窗内没有等到奶酪自然解除，
最后 `killed=0`，这一具是被 roster 清理收走的，不是自然解除。
所以 R2 的「自然解除碎裂」**没有取到读数**，这一条不能勾。

坐标在 R2 有 Δ0.05 左右的偏移（主机 177.22,23.44 对客机 177.27,23.49），
不是量具问题：两次采样相隔 16ms，那一帧敌人自己在动。相对根位置（`dy`）更稳：
主机 `3.31/3.63/4.01/3.31/2.81/2.98`。

## 四、边界

- R2 已跑（`crystal434-r2`）：建出六颗且两端逐个相同，但**自然解除碎裂没有观测到**（驻留窗太短）；
  「与 Freeze 组合的独立终态」仍未跑。
- 「与 Freeze 组合独立终态另记」未覆盖。
- 音效/Goop/冻结伤害/碎裂音效不在本票（票面已写明）。
- 单一窗口、同机双进程；Steam/异地四端属 #15。
- 本轮只覆盖存活普通敌人；Boss、尸体不在范围内。
