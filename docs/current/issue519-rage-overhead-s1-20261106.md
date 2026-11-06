# #519 S1 静态：353 的头顶愤怒脸谱只在本机执行（2026-11-06）

关联 [#519](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/519)。

## 一、原生事实（逐行核对 `decompiled/RagePassiveItem.cs`）

```csharp
public GameObject OverheadVFX;                                  // :12  物品 prefab 上的引用
private GameObject instanceVFX;                                 // :16
private PlayerController m_player;                              // :18

public override void Pickup(PlayerController player) {
    if (!m_pickedUp) {
        base.Pickup(player);
        player.OnReceivedDamage += HandleReceivedDamage;        // :21  订阅
        m_player = player;                                      // :22
    }
}

private void HandleReceivedDamage(PlayerController obj) {
    if (m_isRaged) {
        if (OverheadVFX && !instanceVFX)
            instanceVFX = m_player.PlayEffectOnActor(OverheadVFX,
                new Vector3(0f, 1.375f, 0f), attached: true, alreadyMiddleCenter: true);  // :36-38
        m_elapsed = 0f;
        ...
```

- 对象由 `GameActor.PlayEffectOnActor`（`decompiled/GameActor.cs:920`，public）创建：
  `SpawnManager.SpawnVFX(effect)` → `PlaceAtPositionByAnchor(sprite.WorldCenter + offset, MiddleCenter)`
  → `attached: true` 时挂到角色身上；
- 偏移 **`(0, 1.375, 0)`**，`alreadyMiddleCenter: true`；
- 同一个偏移在 `SetIsStealthed`（`:286`）里也用于 `VFX_Stealthed`，是这一作的通用头顶挂点。

**它只在持有 353 的那台机器上跑**：`HandleReceivedDamage` 订阅的是本机
`PlayerController.OnReceivedDamage`，`m_player` 是本机玩家。

## 二、产品现状（`src/EtgMultiplayerMeters.cs`）

`meterTable` 的 **bit4 `MeterWire.Rage = 0x10`**（`src/EtgMultiplayerMeterWire.cs:34`）携带
Rage 状态，客机侧拿到后只做两件事：

1. 红色平色 —— 走协议 46 的 `_FlatColor`（`RagePassiveItem.cs:8` 的
   `flatColorOverride = (0.5,0,0,0.75)`），已有；
2. 黑烟 —— `EmitRageSparks`（`src/EtgMultiplayerMeters.cs:251-270`，`dt*40/s`
   `BLACK_PHANTOM_SMOKE`），已有。

**头顶脸谱没有对应实现**。产品注释（`src/EtgMultiplayerMeters.cs:50`）写的是：

> 那个 `OverheadVFX` 是**物品实例**上的 prefab 引用，接收端解析不到 ⇒ 不造替代物。

## 三、这句「解析不到」需要重新核

「物品实例上的引用」不等于「接收端取不到」：产品里已有成熟的
`PickupObjectDatabase.GetById(id)` 取模板再读 prefab 引用的模式，例如
`src/EtgMultiplayerCompanions.cs:320`（`GetById(itemId) as PlayerOrbitalItem`）、
`:331`（`GetById(itemId) as PickupObject` 后比对 `OrbitalPrefab` 引用）。

而且 `id=353` 在本仓库里**实测可取**：`tests/RealPlayEnemyRoster.cs` 的
`EnemyRosterRageApply` 用 `PickupObjectDatabase.GetById(353)`，原生窗口
`rage495-r17`/`r18` 都打出 `ROSTER-RAGE-APPLY item=Rage id=353`，
说明返回非 null 且 `as PassiveItem` 成功。

所以真正的缺口是：**协议只发了一个 bit4，没有发「是 353」**；但由于 Rage 只有 353
这一件物品，bit4 本身已经足以定位 prefab。剩下要确认的是
`GetById(353) as RagePassiveItem` 的 `OverheadVFX` 是否非空——这需要探针实测，
不能靠读源码断言（资源绑定在 bundle 里）。

## 四、本轮结论与边界

- S1 未勾：还差「`OverheadVFX` 非空」这一条实测读数。
- 已确认的静态事实：入口是 `PlayEffectOnActor(prefab, (0,1.375,0), attached:true,
  alreadyMiddleCenter:true)`；偏移与 `SetIsStealthed` 的头顶挂点一致；
  客机侧目前完全不建这个对象。
- 不声称已实机复现原现象；不涉及愤怒伤害/强制装填的重做。

## 五、下一步

1. 探针加一行：`(PickupObjectDatabase.GetById(353) as RagePassiveItem).OverheadVFX != null`；
2. 非空则在 `TickMeterPresentation` 的 Rage 分支里，按 `PresentationFor(slot).visible`
   门控建/收同一 prefab（与 `EmitRageSparks` 同门）；
3. R1 原生双端核「客机出现头顶对象、资源/偏移/可见性与主机一致、随 Rage 结束退休」。
