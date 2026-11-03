# #94 鼠王钻地死亡演出：客机重放落地（2026-11-03）

关联 [#94](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/94)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

## 修的是什么

`product-gap:rat-burrow-death-show`：主机死亡当帧就把这一具移出 0x10 快照的 alive 表，
客机收不到 move/dodge/pitfall；同时手动死亡演出白名单不含 `ResourcefulRatDeathController`，
移除包不带 `DeathFlagsBoss`，`ReplayBossDeathShow` 根本不触发。

两处一起补：

1. `src/EtgMultiplayerBossDeath.cs` 的 `HasManualDeathShow` 加 `ResourcefulRatDeathController`。
   它与白名单里其它控制器同形：`Start()` 里 `ManualDeathHandling = true` 并订阅 `OnPreDeath`
   （`decompiled/ResourcefulRatDeathController.cs:8-9`）。
2. 客机**不**进原生 `BossDeathCR`，走专用重放 `ReplayRatBurrowDeathShowRoutine`。

## 为什么不能直接放行原生协程

上一轮（窗口 `goal-20261103-i94burrow2`）只加了白名单就放行，客机当场崩：

```
NullReferenceException
  at ResourcefulRatDeathController+<BossDeathCR>c__Iterator0.MoveNext ()
```

`BossDeathCR` 头三句的前提只有真实鼠王房成立，客机三处全不成立：

| 原版语句 | 问题 |
| --- | --- |
| `Object.FindObjectOfType<ResourcefulRatBossRoomController>().OpenGrate()` | 无 null 保护；arena 没有该组件 |
| `OpenGrate()` / `EnablePitfalls(true)` | 本身是**权威写**：房间 `npcSealState`、连接门 `KeepBossDoorSealed`、`Dungeon.data` 4×4 格 `fallingPrevented`（`:73-97`） |
| `base.aiActor.ParentRoom.area.UnitBottomLeft` | 副本不走 `ConfigureOnPlacement`，`ParentRoom` 是 null |

加 null 检查会掩盖「arena 不具备该场景对象」，也与真实对局行为分歧；正确处置是走
Meduzi/Convict 同一条「专用重放」路径 —— 只重放原版时间轴里的三个剪辑与那段位移，
房间/地牢/击杀镜头三项原版副作用不在此端伪造。

## 客机重放的时间轴

对齐 `decompiled/ResourcefulRatDeathController.cs:27-70`：

| 原版 | 客机 |
| --- | --- |
| `WaitForSeconds(0.66f)` → `OpenGrate()` → `(0.33f)` | 保留 0.99 s 等待，跳过 `OpenGrate`（相位对齐，否则客机早近一秒开始走） |
| 锁朝向 → `PlayUntilCancelled("move")` | 同 |
| 朝 `ParentRoom.area.UnitBottomLeft + (17,12)` 以 7 单位/秒走，距 2.5 切 `dodge` | 目标点用 `Dungeon.data.GetAbsoluteRoomFromPosition` 查脚下房间再算（`RatBurrowTarget`），位移逐帧写 `transform.position` |
| `PlayUntilCancelled("pitfall")` | 同 |
| `WaitForSeconds(CurrentClipLength)` | 同（unscaled，副本的 BraveTime 倍率不受本端控制） |
| `EnablePitfalls` / `BossKillCam.SetPhaseCountdown` / `StealthDeath` / `Destroy` | 只做 `RetireBossBody`（原有的退役台账 + 销毁） |

不设 `specRigidbody.Velocity`：副本的刚体在创建链里就被禁了碰撞，写速度不会自动积分。

## 判据（窗口 `native94-burrow-20261103-205844`）

候选 `local/issue4-20261103-205425647-26a0eaa9`（`stage=compiled`）。两个真实 `EtG.exe`。

```
verdict = PASS      failures []      problems []
cases   = {dialogue: SKIPPED, burrow: PASS, mech-transition: SKIPPED}
wrapper = NATIVE_OBSERVED_REVIEW_REQUIRED   runnerExit=0   launched=2
A: preconditions=True  deathFrame=2869  actorGoneFrame=3039
   clipSequence = idle_right>idle_left>run_left>dodge_left>pitfall
   pitfall 0 -> 16 格    killCamSeen=True  countdownSeen=True (4.983)
B: ratId=0  ratGoneFrame=1482
   retiringClips = run_left>dodge_left>pitfall   retiringFrame=1474  retiringGoneFrame=1609
   rat client burrow show complete: move=1 dodge=1 pitfall=1 pitfallLen=0.40 walked=4.5
NullReferenceException 计数：0
```

`retiringGoneFrame=1609` 说明身体在重放跑完后正常退休（不是窗口截断）。

## 量具的修正

客机的重放发生在 `enemyStates.Remove(id)` **之后**，原来的 `RatObserveClient` 只遍历表内存活项，
所以看不到任何剪辑 —— 修好产品也读不出来。新增退休采样：

- `tests/RealPlayBossPresentationRatCase.cs`：对已离开表的 `ratClientRat.actor` 继续读 `RatClipName`，
  记 `retiringClips` / `retiringFrame` / `retiringGoneFrame`。
- `tests/RealPlayBossPresentationRatChecks.cs`：burrow 的客机分支改为等重放跑完（或身体销毁），
  并用与分析器同一套别名族（`move∈{move,run_*,walk_*}`、`dodge∈{dodge,dodge_*,roll_*}`、`pitfall`）
  判完整性；**只有不完整才记 UNCOVERED**。`RatEvaluate` 里原先无条件补的那条缺口行删掉，
  否则会把已经成立的重放又记成缺口。
- `tests/analyze_rat_receipts.py`：`check_client` 读 `retiringClips` 判缺口；完整时写入 `notes`
  而不是 `uncovered`。新增三条自测对照（present / absent / partial），14 条控制全过。

## 两个作废窗口（如实记录）

| 窗口 | 结果 | 处置 |
| --- | --- | --- |
| `native94-burrow-20261103-205124` | 重放首版把目标点写成「自身位置 + (17,12)」（20.8 单位、按 7 u/s 要 3 秒），客机窗口在收尾前关闭，`retiringGoneFrame=-1` | 判据已用尽，删除 |
| `native94-burrow-20261103-205500` | 主机等原生 floor 1 时加载停摆（`frames=4`、`sessionStarted=False`、`foyer=True`），B 端拖到 104 秒；`capture-profile.json` 未写 `close` ⇒ `CAPTURE_PROFILE_RECEIPT_INVALID` | 夹具/加载抖动，非产品，删除 |

## 仍然存在的缺口

- `product-gap:rat-intro-dialogue`：客机 `textboxMax=0`（正控可用）。0x70 不承载 TextBox，
  要修得给定长记录加字段，属跨票协议变更。
- `product-gap:rat-mech-room-transition`：客机 `mechId=-1`、无跨房执行器。
- `fixture:grate-animation-not-authored`、`fixture:pitfall-geometry-not-authored`、
  `UNCOVERED(fixture:staged-same-room)`：arena 无原生格栅与 PIT 格，单房间 staged。
- `UNCOVERED(cell:rat-client-intro-root-sprite)`、`UNCOVERED(cell:rat-dialogue-mouth-animation)`：
  仍未逐帧确认。

**#94 整票不勾**：这三条用例只是 N1–N5 矩阵里的一小部分，票面关闭条件不成立。
本轮关掉的是其中一条产品缺口的**钻地重放**部分。

## 清理

窗口 `native94-burrow-20261103-205844` 51 MB、`-205500`、`-205124` 各约 51 MB，
以及被取代的候选 `local/issue4-20261103-204755039-1bf1ba3b` 5.0 MB，均已删除。
保留 `local/issue4-20261103-205425647-26a0eaa9`（本窗候选）与轻量证据
`docs/current/evidence-94/burrow-native2-summary.json`。
