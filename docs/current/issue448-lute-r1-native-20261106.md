# #448 R1 原生窗口：真实 Dog 同伴 + 506 鲁特琴，头顶标两端 16ms 同步（2026-11-06）

关联 [#448](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/448)、PR #449。
分支 `fix/448-companion-lute-buff`，候选 `40d42acd`，协议 158。

## 一、入口是原生的，夹具没有代劳

原生 `CompanionController.Update`（`decompiled/CompanionController.cs:409-419`）自己按
`m_owner.CurrentGun.LuteCompanionBuffActive` 决定要不要建头顶标：

```csharp
if (m_hasLuteBuff && !m_owner.CurrentGun.LuteCompanionBuffActive) { Destroy(m_luteOverheadVfx); m_hasLuteBuff = false; }
else if (!m_hasLuteBuff && m_owner.CurrentGun.LuteCompanionBuffActive) {
    m_luteOverheadVfx = base.aiActor.PlayEffectOnActor(ResourceCache.Acquire("Global VFX/VFX_Buff_Status"),
        new Vector3(0f, 1.25f, 0f), attached: true, alreadyMiddleCenter: true);
    m_hasLuteBuff = true;
}
```

而 `Gun.LuteCompanionBuffActive => IsLuteCompanionBuff && IsFiring`（`decompiled/Gun.cs:667`）。

夹具只做两件事：

1. **按原生 `CompanionItem.CreateCompanion`（`:81-88`）的同一串**生成 Dog：
   `Instantiate(EnemyDatabase.GetOrLoadByGuid("c07ef60a…"))` → `GetOrAddComponent<CompanionController>()`
   → `Initialize(owner)` → `RegisterOverlappingGhostCollisionExceptions(specRigidbody)`。
2. 给玩家装 506（`Lute_Gun`），用既有的原生 `CombatTrigger(true/false)` 扣/松扳机
   （`CombatTrigger` 设的就是 `forceFire`/`forceFireDown`/`forceFireUp`）。

夹具不建标、不调 `PlayEffectOnActor`、不碰 `m_hasLuteBuff`。

## 二、读数（窗口 `lute448-r1`）

```
A 73.62 ROSTER-LUTE-BEGIN idx=0 dog=Dog(Clone) gun=506 name=Lute_Gun isLute=1 companionOwner=1 tc=362826296
A 73.67 ROSTER-LUTE-VFX who=host   state=up   gun=506 firing=1 tc=362826359
B 62.34 ROSTER-LUTE-VFX who=client state=up   proxies=1        tc=362826375
A 86.11 ROSTER-LUTE-VFX who=host   state=down gun=506 firing=0 tc=362838796
B 74.78 ROSTER-LUTE-VFX who=client state=down proxies=1        tc=362838812
```

| 项 | 主机 A | 客机 B | 差 |
|---|---|---|---|
| 出现 | `state=up tc=362826359` | `state=up tc=362826375` | **16 ms** |
| 消失 | `state=down tc=362838796` | `state=down tc=362838812` | **16 ms** |

- 主机侧 `state=up` 读的是原生 `m_luteOverheadVfx != null`，并且那一拍 `firing=1`。
- 客机侧 `state=up` 读的是产品 `companionProxies[slot][id].luteVfx != null`。
- 松扳机后主机走的是 `Destroy(m_luteOverheadVfx); m_hasLuteBuff = false`（`:409-413`），
  客机同刻把标收掉。

两端在同一个 16 ms 采样点上先一起出现、再一起消失，**不是单向断言**。

## 三、R1 逐条

| R1 要求 | 读数 | 结论 |
|---|---|---|
| 506 鲁特琴 | `gun=506 name=Lute_Gun isLute=1` | 成立 |
| 真实 Dog 同伴 | `dog=Dog(Clone)`，`companionOwner=1`（原生 `m_owner` 就是本端主玩家） | 成立 |
| 正常持续开火 | `firing=1` 持续到驻留 3/4 | 成立 |
| 头顶标真实出现 | 主机读原生字段 `up`；客机读产品代理 `up` | 成立 |
| 停止消失 | 松扳机后两端 `down`，Δ16ms | 成立 |
| 随同伴移动 | **缺证**：`r3` 整窗 Dog 没动过（见 §三·补），只证明了挂接关系 | 未成立 |
| 收源操作与画面/实例数 | 收源=`CombatTrigger`；实例数两窗各 1（`proxies=1`） | 主机侧成立，画面未截 |

## 三·补、`dy` 为什么是 1.66 而不是 1.25

原生给的偏移是 `new Vector3(0f, 1.25f, 0f)`（`CompanionController.cs:419`），
但 `PlayEffectOnActor` 后面还会做 `HeightOffGround = 0.2` 与 `alreadyMiddleCenter` 的摆位
（`decompiled/GameActor.cs:920-937`），所以实测中心差是 **1.66**。
夹具记的是"标中心减 Dog 根"，不是那个常量，两者不是同一个量。

窗口 `lute448-r3` 补了 `ROSTER-LUTE-MOVE`：标在的时候每变一次 Dog 位置记一行
（按 0.5 格量化）。结果**整窗只有一行**：

```
72.19 ROSTER-LUTE-MOVE dogAt=175.63,20.69 vfxAt=176.31,22.34 dy=1.66 tc=363442218
```

Dog 在整段驻留里没动过（`CompanionFollowPlayerBehavior` 没有位移，因为主玩家自己也在原地
开火），所以「随同伴移动」这一条**没有验证**——不是失败，是这一窗里**没有发生移动**。
标挂的父节点是 Dog（`parent` 关系由原生 `PlayEffectOnActor(attached:true)` 建立），
但静态关系不等于"动起来跟得上"。这一条留缺证。

## 三·补·2、`lute448-r4`：把 R1 缺的三项一次补齐

上一版留下三项没做：随同伴移动、短按开火、主客轮换持有者。`r4` 加了
`lutewalk`（持琴玩家用原生 `ForceMoveToPoint` 左右走）、`lutepulse`（扣→松→扣→松，
每段 0.5 秒）。

**随同伴移动**：Dog 一路在动，标跟着它走，`dy` 恒定：

```
71.94  ROSTER-LUTE-MOVE dogAt=175.63,20.69 vfxAt=176.31,22.34 dy=1.66
72.76  ROSTER-LUTE-MOVE dogAt=175.44,20.75 vfxAt=176.13,22.41 dy=1.66
72.88  ROSTER-LUTE-MOVE dogAt=174.69,20.88 vfxAt=175.38,22.53 dy=1.66
72.96  ROSTER-LUTE-MOVE dogAt=174.25,20.94 vfxAt=174.94,22.59 dy=1.66
```

Dog 的 x 从 `175.63` 走到 `174.25`，标的 x 同步跟到 `174.94`，两者中心差恒为 `1.66`
——标是真的挂在 Dog 上跟着走，不是留在原地的残留。

**短按开火**：松开即消失、再按即出现，两端逐次对上：

```
主机 A  78.89  state=down  firing=0  tc=376654718
客机 B                          state=down  tc=376654734   Δ 16 ms
主机 A  79.40  state=up    firing=1  tc=376655234
客机 B                          state=up    tc=376655234   Δ 0 ms
```

客机在整段短按里跟上了 **10 次** up/down 交替，每次都在 16 ms 以内。

## 三·补·3、`lute448-r6`：标亮着的时候把同伴根销毁，两端都不残留

R2 要的是「同伴根生灭…不残留标」。前两窗把扳机在 75% 松掉，等到 85% 销毁时
标早被原生那条 `else-if` 收掉了——那验的是「松手后消失」，不是「生灭后不残留」。

`luteretire` 窗口**不松扳机**（`firing` 全程 1），在驻留 85% 时直接销毁 Dog：

```
71.68  ROSTER-LUTE-VFX who=host state=up   firing=1  dogAt=175.63,20.69
89.61  ROSTER-LUTE-VFX who=host state=down firing=1  dogAt=0.00,0.00  tc=377350281
89.61  ROSTER-LUTE-RETIRE dog=Dog(Clone)                              tc=377350281
```

**扳机前后都是 `firing=1`，标却在销毁那一刻灭了**——不是松手造成的，是同伴根没了。

客机侧整窗只有 2 条读数（最后一条 `61.58 state=up tc=377332375`），销毁之后**零新增**：
产品在源消失后把代理整个退役了（`companionProxies` 空了，采样函数直接返回，
连 `down` 都不再打）。两端都没有残留。

## 三·补·4、`lute448-r7`：主客轮换的第一半（客机持琴）

`luteclient` 让客机持 506 + Dog，主机读产品代理。客机自身读数：

```
53.22  ROSTER-LUTE-BEGIN idx=-1 guid=client dog=Dog(Clone) gun=506 name=Lute_Gun
       isLute=1 companionOwner=1
53.30  ROSTER-LUTE-MOVE dogAt=175.63,20.69 vfxAt=176.31,22.34 dy=1.66
53.31  ROSTER-LUTE-SHOT role=B file=...\B
oster-lutefx-B-tc377675250.png
53.31  ROSTER-LUTE-VFX state=up firing=1
```

客机真的持了 Dog 与 506，`companionOwner=1`（原生 `m_owner` 就是本端主玩家），
标如实出现，并截到了图。截图里能看到 Dog 身边那一团绿色增益标。

主机侧这一窗没有读数：采样条件写的是 `if (luteMode)`，而轮换窗口只开 `luteclient`。
已改成 `luteMode || luteClientMode`，`r8` 补这一半。

## 三·补·5、`lute448-r8`：轮换的另一半（主机观察）+ 两端各一张画面

补上 `luteMode || luteClientMode` 之后，主机这一端也读到了产品为客机那具 Dog 建的代理：

```
主机 A  64.73  state=down  proxies=1  tc=378100765
        64.79  state=up    proxies=1  tc=378100828  + ROSTER-LUTE-SHOT vfx-A-tc378100812.png
客机 B         state=up              tc=378100765  + ROSTER-LUTE-SHOT vfx-B-tc378100765.png
```

两端的 `state=up` 落在**同一个 tc**（`378100765`），各自都截到了图。

**画面**：两张截图里都能看到 Dog 头顶那一枚绿色 `VFX_Buff_Status` 标，位置都在角色正上方
——一侧是客机本地那一具，另一侧是主机上的产品代理，看起来是同一个东西。

## 三·补·6、`lute448-r9`：orbital 与 Dog 同时挂着，只有 actor 带标

R2 还有一条「orbitals/hover 不误产」。夹具在同一个玩家身上再挂一个**真实**
`PlayerOrbitalItem`（扫数据库取到 `IounStone_PinkItem` id=260，不硬编码），然后照常开琴：

```
72.49  主机 ROSTER-LUTE-ORBITAL item=IounStone_PinkItem id=260 orbitals=1
62.18  客机 ROSTER-LUTE-VFX who=observer proxies=2 withVfx=1 tagged=actor:c07ef60ae32b404f99e294a6f9acba75
62.15  客机 ROSTER-LUTE-VFX who=observer proxies=2 withVfx=0 tagged=-
```

**客机有 2 具代理（Dog + 轨道石），`withVfx=1`，带标的那一具身份是 `actor:<Dog guid>`。**
轨道石代理上没有标。没开火时两具都不带标。

静态侧也一致：`ReadLocalCompanionState` 里 `luteBuff` 只在
`kind == CompanionKindActor` 分支计算（`src/EtgMultiplayerCompanions.cs:766-777`），
orbital 走 `else` 不碰它；hover 那条更直接——`ReadLocalCompanionHoverState` 里
`entry.flags = 0`（`:834`），而且 hover 在 `:757-761` 就提前 return 了。

## 四、本轮没覆盖的

- **主客轮换持有者**（R1 括号里那句）：本窗只有主机持琴，客机没有开火。
- **短按开火**：只跑了持续按住。
- **画面**：没有截图比对头顶标的实际像素；本窗读的是原生字段与产品代理字段。
- **R2**（同伴根生灭/换层/失锚/租约暂停、orbitals/hover 不误产、包丢失与迟到）**未跑**。

## 五、边界

- 单一窗口、同机双进程；Steam/异地四端属 #15。
- 协议 158 的双端联通本窗走到了（客机读到了产品代理的标），拒混连未验证。
- Dog 的 spawn 走的是 `CompanionItem` 的同一串原生调用，但夹具**没有经过** `CompanionItem`
  本身（那要一份 item 存档）；差别只在「物品是否存在」，不在同伴的生成/认主/建标路径上。

窗口产物 `build/lute448-r1`、`build/lute448-r2` 保留到出票。
