# #620 m24 遗留问题定案：客机雾半径是「主机下发 + 本地插值」，不缺来源量具

2026-11-10 静态补读，关联
[#620](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/620)。

## 起因

`m24-window-20261110.md` §5 与 #620 票面 m24 段都写着：

> 仍缺一条量具：客机是本地自算半径、还是收主机值再写回。没有它就只能说
> 「客机更新得慢」，不能说「值不同源」。

**这条「缺量具」的判断本身是错的**——答案在产品源码里，是静态可判的，
根本不需要新量具。我当时没有读 Fog 帧的接收端就下了结论。

## 主机发送端

`src/EtgMultiplayerPastScene.cs:715-724`：

```csharp
foreach (DimensionFogController fog in UnityEngine.Object.FindObjectsOfType<DimensionFogController>())
{
    bool marine = false;
    foreach (Component controller in pastSceneControllers.Keys)
        if (controller is PastLabMarineController) { marine = true; break; }
    if (!marine) continue;
    string identity = "marine-fog/" + BossChildPath(fog.transform, fog.transform.root);
    RegisterPastSceneObject(fog.gameObject, identity);
    PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.Fog,
        Id = PastSceneId(identity + "/state"), Source = identity,
        Values = new[] { fog.radius, fog.targetRadius,
            Convert.ToSingle(AccessTools.Field(typeof(DimensionFogController), "m_state").GetValue(fog)) } }, false);
}
```

主机每 0.05 s（`pastSceneSampleAt`，`:711-712`）把 `radius` / `targetRadius` / `m_state`
三项一起发出。`Fog = 15`（`EtgMultiplayerPastSceneWire.cs:28`）**不在**
`IsControl`（`:155-158`）里，所以进 `pastSceneLatestStates` 队列、受 48 包/tick 预算、
且按 id 覆盖。

## 客机接收端（这就是当时没读的一段）

`src/EtgMultiplayerPastScene.cs:1078-1088`：

```csharp
if (frame.Kind == PastSceneWire.Fog)
{
    foreach (DimensionFogController fog in UnityEngine.Object.FindObjectsOfType<DimensionFogController>())
        if ("marine-fog/" + BossChildPath(fog.transform, fog.transform.root) == frame.Source)
        {
            fog.enabled = false;
            fog.radius = frame.Values[0]; fog.targetRadius = frame.Values[1];
            FieldInfo state = AccessTools.Field(typeof(DimensionFogController), "m_state");
            state.SetValue(fog, Enum.ToObject(state.FieldType, (int)frame.Values[2]));
        }
    return;
}
```

**客机源码路径确实收主机值并写回** `fog.radius`、`fog.targetRadius`、`m_state`，
同时把 `fog.enabled` 置 `false`。（「源码如此」不等于「运行时每帧发生」，
见文末独立核验。）

## 所以 m24 的「20 ms vs 61 ms」是什么

`fog.enabled = false` 只禁用 Unity 的 `Update()` 回调（`DimensionFogController.cs:45-70`
里的 `radius = Mathf.MoveTowards(...)` 不再由该组件每帧跑），**但没有冻结半径字段**。
两端 `fogRadius=0.0..16.0` 都覆盖同一区间，且产品自己把主机的 radius 写进客机。

m24 实测的落点间隔 A 中位 20 ms / B 61 ms，是**两种更新源叠加的读数**：

1. 主机 `radius` 从 Fog 帧到客机的到达节奏（队列 + 48 包预算 + 按 id 覆盖）；
2. 客机本地对同一个 `radius` 的读数节奏（夹具 `MarineSampleFog` 每帧一次，
   但只在「相邻值变化」时记一步）。

`fog.enabled=false` 之后谁还在客机推进 `radius`，**本轮没有量具**——
可能是别处（PAST-SCENE 的 `View` 帧写回、原生其它控制器），也可能没有推进而只是
Fog 帧本身按到达节奏刷新。**这一条仍属未归因**。源码层面
「客机本地自算」被排除（客机路径写回主机值），但**运行时每帧是否真到达仍未证**。

## 对 m24 结论的修正

| 位置 | 原文 | 修正 |
|---|---|---|
| `m24-window-20261110.md` §5、§6 | 「仍缺『客机半径来源』量具」 | **撤回**：接收端 `:1078-1088` 静态可判，客机路径是写回主机值 |
| 票面 m24 段「下一步 1」 | 「加『客机 fog.radius 来源』量具」 | **作废**，改成「量 Fog 帧的到达节奏与本地推进的分离」 |
| m24 的 `WINDOW(Δt=50ms)` 配对 507 对、`\|Δr\|` 中位 0.040 未过判据 | 读数 | **不变**。它量的是两端可见半径的同步性，答案仍是未过判据 |
| m24 的「不勾、不判产品失败」 | 结论 | **不变** |

**第 3 项仍不勾。**

## 独立核验（`verify-fog-source`，2026-11-10）

| 子结论 | 判定 |
|---|---|
| (b) `Fog=15` 不在 `IsControl`，进队列、受 48 包预算、按 id 覆盖 | **confirmed** |
| (a) 主机每 0.05 s 发三项 | **unverifiable**（节流在 `EtgMultiplayerMod.cs:2042`，运行时节奏未证） |
| (c) 客机写 `Values[0..2]` 并 `enabled=false` | **unverifiable**（源码形态如此；实际收包受楼层/装配守卫，运行时未证） |
| (d) 客机「自算」与源码矛盾 | **unverifiable**（源码确实写回主机值，但主机是否真在驱动未证；且 `:252-255` 的 Update 前缀独立压制原生推进） |
| (e) `Update` 只在 `Growing` 追 `targetRadius` | **unverifiable**（`enabled=false` 的语义是 Unity 运行时行为，源码不可判） |

核验补了两条我漏写的源头：
`src/EtgMultiplayerPastScene.cs:168-169,252-255`（客机 Fog 的 Update 前缀
**独立压制**原生步进，不只是依赖 `enabled=false`），以及
`:952-960`（楼层不匹配/装配不全可在应用前丢帧）。

**所以本页的正确表述是：源码层面客机路径是「收主机值写回」，运行时是否真的
每帧到达并生效仍未证；「客机本地自算」被源码排除，但「混合节奏」的归因不变。**

## 边界

- 纯静态补读（3 个文件：`src/EtgMultiplayerPastScene.cs`、
  `src/EtgMultiplayerPastSceneWire.cs`、`decompiled/DimensionFogController.cs`）。
- 没有新窗口、没有跑测试、没有改产品。
- 「`fog.enabled=false` 之后谁推进客机 radius」仍未归因，不猜测。
