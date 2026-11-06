# #95 N1 环境灯：第一次实测，并纠正普查的一条统一结论（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。
本文件同时更正 `docs/current/boss-applicability-survey-20261106.md` §二/§五 的一条判定。

**产品源码本轮一行未改**；改动只在 `tests/RealPlayBossPresentationRatCase.cs` 与
`tests/RealPlayBossPresentationRatChecks.cs`。

## 一、先纠正普查：灯光/屏幕 18 格不是全都「不适用」

普查当时的推理是：「五间 Boss 房的原型事件表只有 SEAL/UNSEAL ⇒ 房间级变暗路径不存在」。
**这条推理漏了一整类调用者。**

`RoomHandler.BecomeTerrifyingDarkRoom` 是 **public 方法**（`decompiled/Dungeonator/RoomHandler.cs:704`），
脚本可以直接调，不需要房间原型里挂 `BECOME_TERRIFYING_AND_DARK` 事件。
反编译树里至少有 4 处这样直调：

| 调用点 | 时机 | 归属 |
|---|---|---|
| `MetalGearRatIntroDoer.cs:51` | **入场** `Init()` | #95 N1（本文件实测） |
| `DraGunSpotlight1.cs:53` | **攻击期**子弹脚本 | #93 N2 |
| `HighPriestMergoBehavior.cs:107` | **战斗** Fading 态 | #119 / 大祭司族 |
| `GiantPowderSkullMergoBehavior.cs:92` | **战斗** Fading 态 | 巨火药骷髅族 |

其中两处是**战斗期**，不只是入场。所以「房间级变暗路径对五个 Boss 全部不适用」
对这四个 Boss 都不成立。

本轮只在 #95（Metal Gear Rat 入场）这一条上取到了实测；另外三条**仍缺证**，
不改写它们原来的判定，只把已知的错标出来。

## 二、N1 读数（窗口 `rat-mech-native-d`，analyzer `verdict=PASS`）

```
A  checks=9/9  caseFailed=0
   darkSeen=True   ambientLit=1.0 → ambientDark=0.1   pointLightMin=0
   introDummy=True  introDummyLights=True  row=dummy=1 lights=1 clip=intro_light
B  checks=3/3  caseFailed=0
   clientDarkSeen=False  clientPointLightMin=0.0     ← 不可归因，见下
```

主机侧逐条对得上原生：

- `MetalGearRatIntroDoer.cs:51` 的 `BecomeTerrifyingDarkRoom(0f, 0.1f, 1f, "Play_Empty_Event_01")`
  ⇒ `IsDarkAndTerrifying=True`、`ambientIntensity 1 → 0.1`、`pointLightMultiplier → 0`；
- `:58` 点亮 `m_introDummy`、`:91-93` 点亮 `m_introLightsDummy` 并播 `intro_light`
  ⇒ 两具替身 `dummy=1 lights=1 clip=intro_light`。

## 三、客机那半边为什么不算证据

这个 arena 是**单房间**：夹具把机甲副本 spawn 在客机的同一间房里，而原生路径里
机甲属于另一个房间。于是客机的 `IsDarkAndTerrifying=False` 有两种解释：

1. 产品的 0xB8 灯光流没送到；
2. 这个房间本来就不该变暗（原生也只对「Boss 房或有敌人的房」生效，
   `RoomHandler.cs:706`）。

两者分不开，所以登记成 `UNOBSERVED(fixture:client-dark-same-room)`，**不判红也不判通过**。
要判客机这一格，需要一个跨房的原生窗口（机甲在另一间、客机人在这间），
那属于 `product-gap:rat-mech-room-transition` 的同一条缺口。

## 四、边界

- 只覆盖 #95 的入场变暗与其两具替身。
- 退场那一半（`EndIntro` 的 `EndTerrifyingDarkRoom`，`MetalGearRatIntroDoer.cs:142`）本轮未触发。
- N3 转阶段（机甲→Punchout）仍未触发，Punchout 场景对象身份仍缺量具。
- 另外三处脚本直调变暗（#93/#119/GiantPowderSkull）未测，仍缺证。
- 只覆盖同机双进程；Steam/异地四端仍属 #15。

证据 `docs/current/evidence-95-mech-intro-light-20261106.json`。
