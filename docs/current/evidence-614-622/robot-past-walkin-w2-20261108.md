# Robot Past 窗口 w2：Boss 首次真正激活并受到伤害（2026-11-08）

## 一句话结论

**两窗以来第一次，`fs_robot` 的 boss 真的活了、也真的挨了打。**
`hp` 由 835 掉到 758、`state=Normal`、`bodyCollide=1`、`gone=0`，
`heartbeat` 里出现 13 个攻击剪辑（`uzi_attack` / `poison_attack` /
`grenade_attack` / `m16_attack` / `move_left` / `move_right` /
`teleport_in` / `teleport_out` / `torch_in` / `torch_out` 等）。
本窗**仍不是 #621 验收**：窗口在 boss 死亡前就被客机侧失败中止。

## w1 → w2：找到了真正的阻塞点

w1 的读数把问题定死：

```
heldBy=[past]   × 5
heldBy=[none]   × 55      ← 直接跳到这里
BossIntro 出现次数 = 0
boss: hp=1200 bodyCollide=0 state=Inactive gone=1（全程）
```

**没有 `BossIntro` ⇒ `TriggerSequence` 从未被调用 ⇒ boss 从未激活。**
`InstantBossFight` 分支也从未生效（设置时 `overrides=[past]` 已存在，
说明 `Start()` 已进入完整开场分支）。

原因是 `HandlePastIntro`（`decompiled/RobotPastController.cs`）里有两道原生门：

```
:171-173   while (WelcomeBot.IsTalking) yield return null;      ← 第一段对话
:177       PastCameraUtility.UnlockConversation();              ← 在这里清掉 "past"
:178-180   while (m_robot.CenterPosition.y < EmperorBot.transform.position.y - 12f)
               yield return null;                               ← 走位门：玩家要自己向上走 12 格
:181       PastCameraUtility.LockConversation(...)              ← 第二段锁
:186       EmperorBot.Interact(m_robot);                        ← 第二段对话
:238       StartCoroutine(StartBossFight(...))                  ← 到这里 boss 才激活
```

w1 只推了对话，卡在 `:178` 的走位门，所以 `[past]` 一清就再无变化。

## w2 的修法

夹具在「输入已交还且非 PreventPausing」时，用**原版自己在 `:192` 用的同一个
移动 API** 把玩家向上送：

```csharp
player.ForceMoveInDirectionUntilThreshold(Vector2.up,
    player.CenterPosition.y + 2f, 0.1f, 1f);
```

不传送（夹具守卫禁止 `WarpToPoint`）、不动输入覆盖、不改 timeScale。

## w2 实测：两道门都过了

`heldBy` 序列出现了**第二轮**，正是第二段锁与第二段对话：

```
5  heldBy=[past]                      ← 第一段（WelcomeBot）
2  heldBy=[none]                      ← :177 解锁，走位门期间
1  heldBy=[past]                      ← :181 第二段锁（EmperorBot）
1  heldBy=[past,etgm-npc-response-1]  ← 第二段对话的选项 UI
51 heldBy=[none]                      ← 全部走完
```

随后：

```
212.15 combat begin vulnerable=1 bossIntro=0
212.15 gun combat hp=835.0 ... bodyCollide=1 vulnerable=1 state=Normal gone=0 input=AllInput
214.15 gun combat hp=758.0 ammo=78 ... 同上
```

boss 血量在掉、`state=Normal`、碰撞体打开、`ammo` 在消耗。
`heartbeat` 的剪辑族从 `[idle]` 扩到 13 个攻击/移动剪辑 —— **boss 在打玩家**。

## 为什么仍不是 #621 验收

1. **窗口在 boss 死亡前中止**：客机侧 `stage-timeout:past-scene-load` 触发整体失败，
   A 端日志止于 215 秒，没有 `death>0`、没有 `credits`、没有 `settlement`。
2. **客机未就绪**（与 w1 同因，见下）。
3. **关机呈现零读数**：`#621` 第 3 项要「正常 Past 全段表现和结局」，
   含机器人关机（`RobotPastController.m_extantRobots` / `EmperorBot.renderer.enabled`）。
   该夹具对关机**一个字段都不读**（`grep -c 'extantRobots|EmperorBot|RobotsOff'` = 0），
   本轮没有新增该读数。

## 客机侧：`past-scene-load` 仍未过

```
past-ready hinge ... floor=2 followed=1 room=Robot_End_Room inRooms=True
FLOOR-NATIVE-WAIT floor=2 ... destinationReady=True roomInDungeon=True
  inputReady=False overrides=[etgm-host-past-scene]
```

判据 `tests/RealPlayBossPastFixture.cs:73` 要求 `floor == followed`，
客机的 `lastFollowedFloor` 停在 1，因为 `floor=2` 从未 `FLOOR-NATIVE-READY`。
`inputReady=False` 来自产品自己挂的 `etgm-host-past-scene`
（`src/EtgMultiplayerPastScene.cs:13,1014`），而
`NativePlayerInputReady` 的过场锁豁免 `onlyCutsceneLock`
（`src/EtgMultiplayerReconnect.cs:353-354`）只认原生 `"past"`；
客机上原生 Past `Start` 又被产品整体跳过
（`PastSceneStartPrefix` → `PastSceneNoLocalDirector()`，`src/EtgMultiplayerPastScene.cs:190-198`；
`PastSceneRobotStartPrefix` `return !plugin.IsClient`，`:200-206`），
所以客机根本不会有 `"past"` 键。

**这是一条待独立核验的缺陷候选**，本轮未据此改产品、也未改夹具判据。

## 边界

- 只改夹具（`tests/fixtures/boss-presentation-robot-past-room/`），产品源码未动。
- 未传送、未锁/解输入覆盖、未改 timeScale、未直接调 `Gun.Attack` 或 `ApplyDamage`。
- 只停自己 `OWNED` 的 PID（A=29392、B=8600）。

## 对票面的影响

**#621 第 3 项不勾。** 但本轮把「Past boss 战根本打不起来」这一长期阻塞
从「归因于原版过场锁不可解」推进到「夹具缺一段走位推进」并实际打通，
boss 首次进入可观测的战斗状态。这是可复用的夹具能力，不是验收。
