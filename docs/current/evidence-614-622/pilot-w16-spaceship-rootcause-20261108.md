# Pilot w16：`firingCalls=0` —— 根因是夹具注错了输入字段（2026-11-08）

## 决定性读数

```
PILOT-PROBE ... playerType=PlayerSpaceshipController gunType=Gun gunId=49
            firingCalls=0 firingNullGun=0
            accepting=1 shouldFire=0 forceFire=1 forceFireDown=1
            combatHolding=1 heldBy=[none]
```

两项读数直接定案：

1. **`playerType=PlayerSpaceshipController`** —— Pilot Past 的玩家是飞船控制器。
2. **`firingCalls=0`** —— `PlayerController.HandleGunFiringInternal`（`:8428`）
   在整个战斗段**一次都没有被调用**。

## 根因

`PlayerSpaceshipController`（`decompiled/PlayerSpaceshipController.cs:5` 继承
`PlayerController`，`:24` `IsFlying => true`）**override 了 `HandlePlayerInput()`**
（`:248-338`）。它的射击分支是：

```csharp
// :315
else if (base.m_CanAttack
         && BraveInput.GetInstanceForPlayer(PlayerIDX).GetButtonDown(Shoot))
{
    m_isFiring = true;
    m_shouldContinueFiring = true;
    BraveInput.GetInstanceForPlayer(PlayerIDX).ConsumeButtonDown(Shoot);
}
```

**只读真实按键，完全不读 `forceFire` / `forceFireDown`。**

而夹具的战斗循环注入的正是这两个基类字段
（`tests/RealPlayCombat.cs:285` `combatPlayer.forceFire = held; combatPlayer.forceFireDown = held;`），
它们只在基类路径 `HandleGunFiringInternal:8434` 被读。飞船路径根本不走那里。

所以 `forceFire=1 forceFireDown=1 shouldFire=0 ammo=80` 是**必然结果**——
不是产品缺陷，不是输入锁，不是 `SuppressThisClick`，不是预算不足，
而是**夹具对飞船控制器注了一个它不读的字段**。

## 我在本轮走过的弯路（如实记录）

中途我曾用「`gun=狙击步枪 ammo=80`，飞船走 `bulletBank` 不消耗 ammo」推断
玩家不是飞船控制器，并据此作废了正确假设。这个推理是错的：
夹具会给**任何** `PlayerController` 装上配置的枪（`gunId=49`），
`gunType=Gun` 只说明枪装上了，不说明玩家是基类。真正的分辨点是
`playerType` 与 `firingCalls`，两者直到 w16 才被读出来。

同类被证否的假设（都有读数）：
- `SuppressThisClick`：w15/w16 实测 `suppressClick=0`；
  且其唯一设置点 `ConversationBarController.cs:118/127` 需要 `Input.GetMouseButtonDown(0)`。
- `ConsumeCombatPulse` 每帧清零 `forceFireDown`：`RealPlayCombat.cs:163` 的
  `if (!NativeCombatMode) return;` 使该补丁**从未安装**。
- 预算不足：w15 用 600/600 跑满 174 秒战斗、`gunShots=20474`，结论不变。

## 本轮修法（只改夹具）

对 `BraveInput.GetButton` 挂 Harmony prefix（`InjectPilotShipTrigger`），
仅在「主玩家的 BraveInput」且 `PilotShipHoldFrames > 0` 时把 Shoot 报成按下。
战斗期由探针每帧续期。这样飞船控制器走**它自己的原生分支**
（`:315` → `:325 m_shouldContinueFiring = true` → `Update:61` `FireProjectiles()`），
既不直调 `FireProjectiles()`、也不改产品、不伪造弹体。

顺带把 w16 的两个读数（`playerType` / `firingCalls` / `firingNullGun`）留在探针里，
下次再遇到「按了但没反应」可直接分辨是路径问题还是产品问题。

编译预检 `COMPILE_ONLY_DIAGNOSTICS=errors=0`。w17 待跑。

## 补记：w17 —— 挂错方法，`shipHits=0`

w17 在这套修法下 `PILOT-SKIP hooked control=ok firingHook=ok shipHook=ok`、
`shipHold=2`，但 **`shipHits=0`**，`ammo=80` 仍不变。

原因：我挂的是 `BraveInput.GetButton`，而
`PlayerSpaceshipController.HandlePlayerInput():315` 的射击门是
**`GetButtonDown(Shoot)`**。`GetButton` 只在 `:300`
（`if (m_isFiring && !GetButton(Shoot))` 松手检测）里用——那条在
`m_isFiring` 为假时根本不求值，所以补丁一次都不会命中。

已改为挂 `BraveInput.GetButtonDown`（`BraveInput.cs:967`，有真实方法体、不会内联）。
编译预检 `errors=0`。w18 待跑。

## 边界

- **w12–w16 五窗关于 pilot「打不出去」的全部读数，都是这一处夹具缺陷的表现**，
  不能作为任何产品结论。它们现在只能证明「夹具当时的注法无效」。
- 本轮不勾 #619 任何子项。第 3 项要的是双端正常 Past 全段表现与结局成立。
- 尚未验证：飞船开火后 boss 是否真的掉血、死亡演出能否被观测。
  这取决于 w17 的读数，不能预先声称。
