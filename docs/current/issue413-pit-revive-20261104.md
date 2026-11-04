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

## 九、A4 夹具落地（2026-11-04/05）

上面那条结论**已作废**：不需要新房间，原版 Castle 第一层本来就有 open pit，
夹具只需要找到它并把低血量的受害者放上去 —— 坠落由原生 `HandlePitChecks` 自己判。

### 判据链（全部读原生对象，不伪造 `m_isFalling`）

| 环节 | 原生依据 |
|---|---|
| 存在可坠落格 | `PrototypeDungeonRoom.m_serializedCellType` 全库 732 个房间里 **194 个**带 2x2 open-pit 块；Castle 前缀 **22 个**（bundle 直读） |
| 真的会掉 | `PlayerController.cs:1833` 每帧调 `HandlePitChecks()`；`GameActor.cs:830-843` 只在**五个采样点全在 open pit** 时 `Fall()`；`Dungeon.cs:1828` 要求 `type==PIT && !fallingPrevented` |
| 坠落致死 | `PitRespawn` 施加 0.5 点坑伤害（`PlayerController.cs:6072`），受害者血量压到 0.5 |

### 窗口实测（`i413-pit-a4-r12-20261104`，四端原生）

```
PIT scene  role=A blocks=7 cell=184,98
PIT warp   pit-A from=(169.5,20.5,21.0) to=(185.0,98.9) halfHeight=0.125 collider=0.875x0.25
PIT landed pit-A at=(185.0,98.9,99.4) delta=0
PIT downed pit-A falling=True collideTileMap=False input=NoInput native health=0 dead=True
PIT attributes-before pit-A ownerless=0 curse=0 guns=1 passives=2 actives=1
PIT attributes-after  pit-A ownerless=0 curse=0 guns=1 passives=2 actives=1
```

**pit-A（主机当受害者）全链路通过**：
1. 原生 `Fall()` 真的触发（`IsFalling=True`）；
2. 坑伤害走共享倒地（`Player DOWN slot=0 death=1`）；
3. 队友救起后 `IsFalling=False`、`CollideWithTileMap=True`、`CurrentInputState=AllInput`；
4. 复活落点不在 open pit 格上（无二次坠落）；
5. 复活后原生摇杆真的把身体开走（`WalkAfterRevive`）；
6. **B2**：复活前后 `ownerlessStatModifiers` 条目数/取值、Curse、枪与道具数完全一致。

pit-D（客机当受害者）在**同一窗口**里没走完：D 本端日志确有
`Player DOWN slot=3 death=1`（`downedFrames767`，`dstrm=1` 也已发出），
但 **20 秒内主机日志里从未出现 slot=3 的倒地**，于是救起段超时。

已排除「夹具自己丢包」这个解释：lifecycle 夹具确有一条故意丢第一条 `0x34` 的钩子
（`tests/FourPlayerLifecycleScenario.cs:338-343`），但 r12 四份 `player.log` 里
**没有任何一端打出 `TEST DROP first native death report`**，`lifecycleSilent` /
`LIFECYCLE silence armed` 也都是 0 条 —— 那两个钩子这一轮根本没生效。

因此这是**客机倒地传播到权威端**这一跳的缺口。它与本票修法无关：复位代码在救起时才执行，
而救起段从未开始。该缺口不在本票范围内，本节只留证，不在此修复。
按票面口径：**A4 记「主机侧已验收、客机侧缺证」**，不整条勾。

### 仍然不勾

- **A4** 需要主机 + 客机**各一次**；目前只有主机那一次成立。
- **B2** 只在主机侧测到（见上），客机侧没测到，不勾。

### 顺带修掉的夹具/外壳缺陷（都不是产品缺陷）

1. `tests/TestDungeonAssets.cs` 的 `ToSpec()` 从来没读 `room.json` 的 `pits` 数组，
   声明的坑全部静默变成 FLOOR（`TestRoomManifest.cs:75` 一直在按 `CellType.PIT` 断言）。
   本票不在它上面跑，已按用户口径还原，未提交。
2. `run_r1_dungeon.ps1` 的汇总器对非 `dungeon` 场景（lifecycle/boss/…）不解析场景自己那行
   `RESULT: n/m passed; failures=k`，导致 `checks=0/failures=0`；`gameLaunched` 又因为
   赋值在嵌套函数 `Start-Role` 里而恒为 false。已改为按 `RESULT:` 行聚合、按
   `runtime/<role>/BepInEx/LogOutput.log` 里的 `Chainloader ready` + `UDP_READY` 判定，
   实测 r12 读出 `launched=True roles=[A,B,C,D]`、逐端 `checks=34/30/30/32`。
3. 同文件的保护输入哈希门按用户 2026-11-04 指令**降级为告警**（只写
   `protectedInputChanges`/`candidateInputChanges`，不再改 `infraResult`）。
