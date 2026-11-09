# #614 Lich/Megalich 第 3 项前置静态核对（2026-11-09）

本票第 3 项「真实双端正常 P1→P2→P3 输入/镜头/房间/生命周期衔接成立」尚未开窗口。
下面是把窗口跑起来之前必须先定清楚的东西，全部来自只读源码。

## 产品已有

- `PastSceneDeathTypes`（`src/EtgMultiplayerPastScene.cs:99-101`）已含
  `LichDeathController` / `MegalichDeathController` / `InfinilichDeathController`，
  所以三阶段 boss 死亡都进 PAST-SCENE 权威通道（主机发、客机不跑本地导演）。
- `HasManualDeathShow`（`src/EtgMultiplayerBossDeath.cs:80-81`）已认这两具，
  移除包会带 `DeathFlagsBoss`。
- `DeathDirectorUnsafeOnReplica`（`:295`）对 `MegalichDeathController` 返回真：
  客机**拒绝**在副本上跑它的 `OnBossDeath`，直接回收身体。

## 产品没有（本票的真实缺口，待窗口验证）

**没有任何「Lich 跨房间」专用同步。** 全 `src/` 搜索 `LichRoom02` / `LichRoom03` /
`lich transition` 只命中一处注释（`EtgMultiplayerBossDeath.cs:287`），无实现。

原生链路（`decompiled/LichDeathController.cs:104-200`）：

1. `HandlePostDeathCR` 播 `death`、淡影、`HellDragVFX` 逐玩家 `Do(player)`；
2. `Pixelator.FadeToBlack(0.1f)`、`camera.SetZoomScaleImmediate(0.75f)`、`camera.LockToRoom = true`；
3. 对**每个本机玩家** `SetInputOverride("lich transition")`；
4. 找到 `LichRoom02` 的房间，把玩家搬过去，`VisibleRoom` 设成它；
5. 之后 Megalich 出场（P2），再走一次到 `LichRoom03`（P3）。

## 需要先回答的两个问题（窗口前）

### Q1：客机会不会卡在 `lich transition` 输入覆盖上

`"lich transition"` 是**原版自己的**键，不是产品加的。原版由同一段原生协程在搬完人之后
自己清掉；但客机不跑这段协程（客机不跑本地导演），所以如果主机那条 `SetInputOverride`
通过任何路径落到客机玩家身上，客机就没有对应的清除方。

现有就绪谓词（`src/EtgMultiplayerReconnect.cs:346-370`）只认两种过场锁：
字面键 `"past"` 与产品自己的 `etgm-host-past-scene`。`"lich transition"` 不在其中。
这不是「该不该放宽」的问题，而是**要先确定客机到底会不会拿到那个键**——
如果不会，谓词不需要改；如果会，那是产品缺口。

### Q2：`visibilityManager.SuppressPlayerEnteredRoom` 与房间可见性

原生在搬人前设 `megalich.visibilityManager.SuppressPlayerEnteredRoom = true`。
客机的 Megalich 是副本，这个字段不会被设；但客机的房间可见性由产品通道驱动。
需要窗口读数确认客机是否也能看到 P2 的 Megalich（而不是停留在 P1 房间）。

## 一次被自己证伪的「缺陷」（2026-11-09，未改代码）

读 `LichDeathController` 时我先得出过一个结论，**它是错的**，记在这里避免下轮重犯。

**错误结论**：客机会在副本上跑 `LichDeathController.OnBossDeath`（它不在
`DeathDirectorUnsafeOnReplica` 名单里，只有 `MegalichDeathController` 在里面），
该协程给客机玩家挂 `"lich transition"` 输入覆盖，而 `WatchBossDeathShow` 在
`BossShowDeadlineSeconds`（6 秒）时 `Destroy(actor.gameObject)`，
销毁 actor 会终止挂在它上面的协程，于是 `ClearInputOverride` 永远执行不到，
客机永久失去输入。

**证伪依据**（读全段之后）：

1. `HandlePostDeathCR` 是 `GameManager.Instance.StartCoroutine(...)` 启动的
   （`LichDeathController.cs:104`），**宿主是 GameManager，不是 actor**。
   销毁 actor 不会终止它。
2. 该协程自己先做一串 `Object.Destroy`（`:129-152`）——包括 `base.aiActor`、
   `healthHaver`、`behaviorSpeculator`、`specRigidbody`——然后 `RegenerateCache()`
   （`:153`），再走到 `:196-235` 的换房段落。也就是说 **actor 是被协程自己销毁的**，
   看门狗 6 秒时的 `Destroy` 面对的是一个已经销毁的对象，不是打断者。
3. 因此「看门狗抢在清除之前销毁 actor」这个前提不成立，整条推理失效。

**这次撤回的教训**：`BossShowDeadlineSeconds` 与协程里的等待总和（约 17 秒）确实
数值上冲突，但**冲突不等于危害**——必须先确认协程的宿主与 actor 的销毁顺序。
已按「严禁为理论上更稳私自膨胀代码」撤回改动，源码保持原样。

**仍然未知、只能窗口回答的**：客机副本上 `m_megalich`（`LichDeathController.cs:28`）
是否非空。`:184` 有 `AIActor megalich = m_megalich.aiActor;`，若副本不带 Megalich
的控制器，这一句会在客机上抛 NRE。这是 Q2 的一部分，不是本次那条已证伪的推理。

## 窗口需要的最小读数

| 量 | 来源 |
| --- | --- |
| 每阶段 boss guid | `cd88c3ce…`（Lich）/ `68a238ed…`（Megalich）/ `7c5d5f09…`（Infinilich） |
| 玩家 `CurrentInputState` 与 `heldBy` 列表 | `PlayerController.CurrentInputState` + 现有 `BossFixtureInputOverrideKeys()` |
| 玩家所在房间名 | `player.CurrentRoom.GetRoomName()` |
| 阶段切换时刻 | 首选 `AIActor.EnemyGuid` 变化，次选房间名变化 |
| 客机是否停下 | 心跳间隔与 `Time.realtimeSinceStartup` |

## 前置条件

- `-etgm-boss-room-entry-target-floor` 允许 1–8（`tests/run_real_play_probe.ps1:30`），
  第 6 层可用；现有夹具都用 `targetFloor` 直达，本票沿用。
- 一次原生窗口只能跑一票；本票与 #615/#616 共用 Lich 系列但场景不同，需分别排期。
- 夹具血量上限 100 是测试输入，不代表正常难度验收。

## 边界

以上全部是静态结论，不含任何原生读数。第 3 项不勾。
