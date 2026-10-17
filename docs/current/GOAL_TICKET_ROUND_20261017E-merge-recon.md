# 三个夹具编辑器的合并态势（2026-10-17）

**本文件是合并前的核对记录。合并尚未执行。**

## 一、关键事实：三个 worktree 的预置集合不同

三者 HEAD 都是干净基线 `a330223`，但**索引里预置的票集合不一样**：

| worktree | 预置内容 | 结果 |
| --- | --- | --- |
| `etgm-fix36-37` | **无**（3 个共享文件与 `a330223` **逐字相同**） | 只改4个自有文件，不碰共享文件 |
| `etgm-fix41` | #41 + Grenade + InputGuided + Robotech | 共享文件含 3 张兄弟票的行 |
| `etgm-merge12-45` | #45 + Grenade + InputGuided + Robotech | 共享文件含 3 张兄弟票的行 |

⇒ 因此**不能**把某个 worktree 的共享文件整体搬过来（会覆盖别人）。只能按「本票独有的行」挑。

## 二、各编辑器的本票独有交付物

### `etgm-fix36-37`（#36 + #37，4 文件 +127/−20）

| 文件 | numstat | 说明 |
| --- | --- | --- |
| `tests/RealPlayBoomerangInstance.cs` | 86→102 / 17→20 | #37：`ended` 改读专用闩 `destructionEndedAt`；`unbound` 改读产品活表；**`boomerangRowsDropped` 取消阻断**（`projectileCaseFrameDrops` 保留阻断） |
| `tests/RealPlayProjectileInstance.cs` | 16 / 2 | #36：共享证据结构加 `instanceSelfSpawned` |
| `tests/RealPlayRedShotgunInstance.cs` | 26→28 / 2 | #36：自有生成点计数 |
| `tests/test_red_shotgun_capture.ps1` | 1 / 0 | 离线替身字段块补一行 |

**这三个共享文件与 `etgm-batch-int` 里的版本逐字相同**（`afc9a3fa111e` / `ddd76ef165e8` / `212fe331954a` / `9ebf64ee8ed1`），
即 batch-int 已含它们，**这批改动是干净的增量**。

### `etgm-fix41`（#41，只改 robotech 一处）

| 文件 | 说明 |
| --- | --- |
| `tests/RealPlayRobotechInstance.cs` | **1821 行**（batch-int 里是 1360 行）——本票真正的交付物 |
| 其余 14 个文件 | Grenade / InputGuided / Robotech wrapper —— **与 batch-int 已有版本同源，非本票改动** |

#41 编辑器的自查：`gunEnteredFire` / `prefabNull`（三态）/ `ammoBefore-After` / `created` 四项只读插桩；
**并修掉了单帧脉冲**（`DispatchRobotech` 原来在同一次同步调用里按下+松开 → 改成跨帧状态机）。

⇒ 这四项正好对上业务决定对 #41 的要求「下一轮必须留下：Gun 的开火函数是否进入、运行时弹体预制体是否为 null、弹匣是否被扣减」。

### `etgm-merge12-45`（#45）

| 文件 | 说明 |
| --- | --- |
| `tests/RealPlayInstantRoomInstance.cs` | **1975 行**（batch-int **缺失**） |
| `tests/projectile-instances/instant-room-damage.json` | 186 行（batch-int **缺失**） |
| `tests/test_instant_room_damage_native.ps1` / `_options.ps1` | 134 / 122 行（batch-int **缺失**） |
| 其余 | Grenade / InputGuided / Robotech —— 同源，非本票改动 |

#45 编辑器自查：A/B 编译零差异，并揪出修掉两个真实编译错（`CS0119` 大小写导致的同名方法/字段误用）。
**不确定项**：运行库里是否存在带 `InstantlyDamageAllProjectile` 的**普通（非 synergy）Gun 来源** —— 静态查不到正向生产者，
只有 3 处类型排除守卫。夹具准入显式可失败（找不到就 `NOT_OBSERVED`），不静默、不伪造。

## 三、合并要点（未执行）

1. **共享文件不动**：三者的共享文件差异全部来自「预置了哪些兄弟票」，而 batch-int 的版本已经是完整的一份。
   本批**不需要**把任何编辑器的共享文件搬进来。
2. **只搬 3 组自有文件**：
   - #36/#37：4 文件（batch-int 已有同基线版本，直接覆盖）
   - #41：`RealPlayRobotechInstance.cs`（1360 → 1821）
   - #45：4 文件 + **共享文件的 6 处 #45 专属接线**（batch-int 缺失）

### 3.1 #45 的接线已逐字隔离（= #45 相对 #41 的全部差异）

`etgm-fix41` 与 `etgm-merge12-45` 预置了**同一批**兄弟票，故两者共享文件的 diff **恰好就是 #45 自己的接线**，无一多余：

| 文件 | #45 新增 |
| --- | --- |
| `RealPlayProbe.cs` | `:127` `InstallInstantRoomDiagnostics(observation);`、`:191` `ObserveInstantRoomFrame();`、`:817` `else if (InstantRoomMode) yield return InstantRoomDamageChecks();` |
| `RealPlayProjectileInstanceArena.cs` | `:69-73` 5 行注释 + `InstantRoomInstanceId` 常量、`:178` 一行 OR |
| `run_real_play_probe.ps1` | 4 处数组字面量插 `'instant-room-damage'`、冻结源表插 `'RealPlayInstantRoomInstance.cs',`、`:510` `(Join-Path $inputs 'RealPlayInstantRoomInstance.cs')` |

⇒ #45 的接线**可以照抄这 6 处**，不必重新推导锚点。

## 三之二、#41 的 robotech 已核对为 batch-int 的超集

`diff` 结果：batch-int 独有 **23 行**、#41 独有 **484 行**。

逐条核对那 23 行：**21 行在 #41 里仍在**（`robotechDispatched` 条件、`forceAimPoint`/`ForceIdleFacePoint`/`HandleAimRotation`、
`forceFire*` 脉冲、`componentList.IndexOf("RobotechProjectile")`、7 条 `RobotechCheckRow`、`status` 三元表达式）。
**仅 2 行消失**，即那句要求 `robotechConfig.spriteName != null` 的绑定判据与它的续行文案 ——
**这正是业务决定明确批准放宽的那一项**（「`sprite`/`material` 为空，只要 prefab 引用存在且后续锁定/反曲线成立，就不失败」）。

⇒ 直接覆盖**不会**丢 batch-int 的内容，且丢掉的 2 行是**被批准的**放宽。**可以覆盖。**

## 四、未覆盖 / 未核对

- **未编译**：合并后的整夹子编译、offline wrapper 全跑，**均未执行**。
- **未冻结**新身份；上一份冻结身份（DLL `631935319FAE897F...`）对应的是**合并前**的候选。
- **6 张队列夹具的 `rowsDropped` 缺陷**：**#42/#43/#46/#47 同型**（#43 我先前误判为干净，已更正）、#48 判据为空、
  #44 判据诚实（见 `GOAL_TICKET_ROUND_20261017E-rowsdropped-mechanism.md`）。
  机制为**静态确认**；「默认跑一次是否必然触顶」**无运行时证据**，不得写成「必失败」。
  **是否改夹具、怎么改，尚未决定。**
- **未核对** #45 的 `RealPlayInstantRoomInstance.cs` 是否引用了 batch-int 里**不存在**的符号
  （它只在编译器面前才会暴露）。#45 编辑器自报做过 A/B 语法编译零差异，但那是它自己 worktree 里的 47 个文件，
  不等于合并后整夹子能过。
- **扫描 workflow 结论未回**，未与我的静态核对交叉比对。
