# #413 坑致死复活后的复位：A2/A3/B1 落地（2026-11-04）

关联 [#413](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/413)。

## 一、缺陷链（票面已定位，本轮复核）

坑致死时原生 `PitRespawn` 在单机分支提前退出：

```csharp
// decompiled/PlayerController.cs:6130
if (GameManager.Instance.CurrentGameType == GameType.SINGLE_PLAYER && base.healthHaver.IsDead)
{ 恢复渲染/描边/影子; yield break; }
```

`m_isFalling` 的清除（`:6197`）、传回安全格（`:6193`）、恢复
`CollideWithTileMap`/`CollideWithOthers`（`:6225-6226`）、恢复输入（`:6246`）**全在这条
提前退出之后**。本 mod 的倒地前缀让致死不再调原生 `Die`，那一帧 `healthHaver.IsDead` 为真
⇒ 这条分支必定成立 ⇒ `PlayerController.Update` 每帧在 `if (m_isFalling) return;`（`:1623`）
退出：有血、`CurrentInputState` 是 `AllInput`，但移动/瞄准/开枪/交互全不执行。

## 二、A3：`RecoverCoopPitFall`

复位组与顺序照 `CoopResurrectInternal`（`:2526-2528`、`:2566-2571`）：

1. **先选址传送再清标志**。反了会让 `HandlePitChecks` 下一帧原地再 `Fall()` 一次。
   选址与 `PitRespawn:6172-6191` 同一条：队友脚下 → `GetNearestAvailableCell(2x3, FLOOR)` →
   `GetBestRewardLocation`。
2. `RecoverFromFall()`（`GameActor.cs:784`，会一并恢复影子）、`CollideWithTileMap = true`。
3. `ClearDodgeRollState` 三元组：`m_dodgeRollState` / `m_currentDodgeRollDepth` /
   `m_leapInteractables`，后两个与 `m_interruptingPitRespawn` 走反射（复位值同 `:2566-2569`）。
4. `previousMineCart = null`、`specRigidbody.Velocity = 0`、`Reinitialize()`。

只在 `player.IsFalling` 时进入：没掉坑的人不受影响。

## 三、B1：`RestoreCoopStatusLayer`

复活时清：燃烧（`IsOnFire` + meter）、中毒、诅咒罐、吸血、石枪计时、冻结、幻影、隐身。
复活自带的 2 秒无敌照旧。

**不动**：Curse 属性（`PersistsOnCoopDeath` 就是它）、被动道具/枪械的永久属性、
`ownerlessStatModifiers` 整表。票面已定界：数据上没有来源标记，整表清会静默丢掉道具加成。

## 四、A2：诊断

`REVIVE-TRAVERSAL` 增加三个只读字段：

```
falling=False collideTileMap=True rollState=None
```

下次复现能直接读出 `falling=True`，不必再靠代码路径推断。

## 五、验证

| 项 | 结果 |
|---|---|
| 产品编译 | `BUILD-OK` |
| `test_recovery_completion` | **244 checks / 0 failures** |
| `test_boss_coop_death` | **142 checks 通过** |
| 原生双端实机（A4） | **未跑** |
| 属性一致回归（B2） | **未跑** |

`test_recovery_completion` 在本次改动**之前**就已编译失败：它投影
`RestoreCoopPlayerNative` 到一个没有 Unity 类型的 stub 世界，而该函数调用
`ClearCoopGunHideKey`，这个成员从未被投影。本轮在 fixture 的 partial 类里补了
`ClearCoopGunHideKey` / `RestoreCoopStatusLayer` / `RecoverCoopPitFall` 三个空实现，
切片契约不变、转为绿。

## 六、边界

- A4（主机/客机各一次「掉坑致死 → 救起 → 能移动/开枪/上下矿车/进电梯」）与
  B2（复活前后被动道具属性完全一致）都需要实机，本轮没有跑，**不勾**。
- 本轮没有改坑伤害数值、矿车同步、尸体通道。

## 七、反射成员已对着实际出货程序集核验（2026-11-04）

A3 的复位组里有四个成员不是公开 API，是反射写的。只看反编译文本不够——
反编译产物可能与实际 `Assembly-CSharp.dll` 不一致。这里直接对出货程序集做反射核验：

```
FIELD  m_dodgeRollState        -> DodgeRollState
FIELD  m_currentDodgeRollDepth -> Int32
FIELD  m_leapInteractables     -> List`1
FIELD  m_interruptingPitRespawn-> Boolean
METHOD RecoverFromFall         declaring=GameActor
METHOD SetIsStealthed          declaring=GameActor
PROP   CurrentRollState / IsFalling / IsFrozen
FIELD  IsEthereal / previousMineCart
```

八项全部解析成功，而且 `RecoverFromFall` / `SetIsStealthed` 声明在 `GameActor` 上（public），
通过 `PlayerController` 实例调用同样成立。四个私有字段的 `BindingFlags.Instance | NonPublic`
也就是产品用的那一组，能取到。

⇒ **A3 的反射路径不会在运行时静默落空**：`coopDodgeRollStateField` 等不会是 null，
复位组每一项都真的写进去。这是本票在没有实机窗口的情况下能拿到的最强证据。

## 八、A4 为什么没跑

A4 要的是「掉坑致死 → 队友救起」的真实双端窗口。查过全部夹具：

- 现有 arena（`RealPlayProjectileInstanceArena.cs:1542`）**每个格子都显式建成
  `CellType.FLOOR`**，没有任何 pit 格；
- `FourPlayerLifecycleScenario` 全程用 `WarpToPoint` 摆位，没有一处调原生 `Fall()`；
- 没有夹具房间带 `PitRespawn` / `CellSupportsFalling` 的覆盖。

也就是说 A4 需要先有「带坑的房间 + 把玩家推进坑的驱动」这一整套新夹具能力，
不是给现有场景加几行。本轮不做，A4/B2 保持未勾。
