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

票面「真实资源」一节已经给出更硬的证据：UnityPy 1.25.4 从当前
`PickupObjectDatabase` 的 824 项里读出

> `Objects[353] PickupObjectId 353`、脚本 `RagePassiveItem`、`Duration 5`、
> `DamageMultiplier 2`、**`OverheadVFX` 是非空 prefab 引用**
> （GameObject，pathID `2851210042008772492`）

也就是说「接收端解析不到」不成立——prefab 就在数据库里，且引用非空。
产品里也早有同型做法：`src/EtgMultiplayerCompanions.cs:320`
（`GetById(itemId) as PlayerOrbitalItem` 后读 `OrbitalPrefab`）、
`:331`（`GetById(itemId) as PickupObject` 后比对 prefab 引用）。

而 `id=353` 在本仓库里**实测可取**：`tests/RealPlayEnemyRoster.cs` 的
`EnemyRosterRageApply` 用 `PickupObjectDatabase.GetById(353)`，原生窗口
`rage495-r17`/`r18` 都打出 `ROSTER-RAGE-APPLY item=Rage id=353`。

所以真正的缺口是：**协议只发了一个 bit4，没有发「是 353」**；但由于 Rage 只有 353
这一件物品，bit4 本身已经足以定位 prefab。

## 三·补、票面另外几条关键事实（已写在 #519 正文里）

- `RagePassiveItem` 的 `Duration` 是 **5**（不是 `RagePassiveItem.cs:6` 那个默认 3f
  被资源覆盖后的值），`m_isRaged` 也是 5 秒；
- 愤怒结束时游戏会调 `rage_face_vfx_out`（`decompiled/RagePassiveItem.cs:70-77`），
  所以客机侧除了「建」还要「退休」；
- `GameActor.PlayEffectOnActor` 建的实例带 `SmartOverheadVFXController`，
  后者在 reload UI/换层/despawn 时会自己收——客机侧建的对象要跟同一套生命周期。

## 四、本轮结论

S1 的资源事实与入口**成立**：

- `OverheadVFX` 非空（UnityPy 直读 bundle：GameObject pathID `2851210042008772492`）；
- 运行时也取得到：夹具窗口 `rage519-r1` 打出
  `ROSTER-RAGE-APPLY item=Rage id=353 ... overhead=VFX_Rage`；
- 入口与偏移：`PlayEffectOnActor(OverheadVFX, (0,1.375,0), attached:true, alreadyMiddleCenter:true)`。

## 五、阻塞状态（已解除）

票面原记 `BLOCKED_SHARED_PROTOCOL_OWNERSHIP`。2026-11-06 复核：**主检出 `src/` 完全干净**
（`git status --short src/` 无输出，HEAD `cb449b38`），`etgm-508-audit` 工作树也已提交干净。

## 六、实现（提交 `a3cf855f`，只改 `src/EtgMultiplayerMeters.cs`）

不能直接调 `PlayEffectOnActor`：ghost 是剥了逻辑的视觉体（`MakeGhost` 销毁所有
`MonoBehaviour`），没有 `GameActor`。所以照 `decompiled/GameActor.cs:920-944` 的
`attached:true` 分支做同样三件事：

```csharp
GameObject face = SpawnManager.SpawnVFX(rage.OverheadVFX);
tk2dBaseSprite sprite = face.GetComponent<tk2dBaseSprite>();
sprite.transform.position = body.WorldCenter.ToVector3ZUp() + new Vector3(0f, 1.375f, 0f);
face.transform.parent = ghost.transform;
sprite.HeightOffGround = 0.2f;
body.AttachRenderer(sprite);
```

- 身体 sprite 用产品自己的 `BodySpriteFor(slot, ghost)`（`EtgMultiplayerPlayerPresentation.cs:325`），
  不是 `GetComponentInChildren`——ghost 上还有别的 tk2d 对象；
- 生命周期跟着 `meterTable` 的 Rage 位：位在则建一次（`state.rageVfx == null` 去重），
  位消失则 `Destroy`；`ResetMeterSession` 一并收掉，避免换局残留。

## 七、原生验证

### 窗口 `rage519-r2`（`status=PASS`、`launched=2`、`executionError=null`）

夹具 `roster-495-rage.tsv`（`rage;dwell=30`），主机持 353 被 GunNut 打，
客机读产品 `meterSparks[slot].rageVfx`。

客机侧脸谱生命周期与 Rage 位**严格一一对应**：

```
53.62  mt=-----,-----,-,-  face=-                       ← 位关，无脸谱
59.26  mt=----R,-----,-,-  face=VFX_Rage(Clone)001      ← 位开，客机建出脸谱
64.35  mt=-----,-----,-,-  face=-                       ← 位关，脸谱退休
```

- 出现到退休 **5.09 秒**，与原生 `Duration = 5` 一致；
- 建的是同一 prefab（`VFX_Rage(Clone)001`），不是替代物；
- 位与对象之间没有滞后、没有残留；`ResetMeterSession` 另有一道收尾。

### 待补：主机侧原生脸谱

r2 的夹具还没有 `selfFace` 读数（主机侧脸谱是**原生自己造的**，不走产品的
`meterSparks`）。已加 `EnemyRosterSelfFace`：扫本机玩家根节点下名字以 `VFX_Rage`
开头的子对象（原生 `PlayEffectOnActor(attached:true)` 就是把对象 parent 到角色根）。
`rage519-r3` 正在补这一条。

## 八、下一步

R1 还差「两端资源/偏移/可见性一致」的画面级核对，以及 R2 的「再次受伤刷新」。
本轮先拿 `r3` 的 `selfFace` 对齐两端。
