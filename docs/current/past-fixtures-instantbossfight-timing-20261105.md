# Past-scene 夹具：两套新驱动编译通过，但 InstantBossFight 时机未解决（2026-11-05）

关联 [#108](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/108)、
[#112](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/112)。

## 一、本轮新增（真实产出）

两套此前完全没有的 Past-scene 夹具，**驱动一次编译通过**：

| 夹具 | Issue | Boss GUID | 场景 |
|---|---|---|---|
| `boss-presentation-pilot-past-room` | #108 | `b98b10fca77d469e80fb45f3c5badec5`（`BossFinalRogue`） | `fs_pilot` |
| `boss-presentation-robot-past-room` | #112 | `880bbe4ce1014740ba6b4e2ea521e49d`（`BossFinalRobot`） | `fs_robot` |

编译预检：`errors=0`、`PILOT_FIXTURE_STATUS COMPILE_OK_NOT_LAUNCHED` /
`ROBOT_FIXTURE_STATUS COMPILE_OK_NOT_LAUNCHED`。

驱动内容：死亡剪辑族、credits+结算、fade/shake/zeroScale/freeze、身体退役、
音乐起停；客机副本按主机分配的 wire id 记账。

## 二、修正了一个身份错误

首版把 #108 的 Boss 写成 `BossFinalMarine`（`dc3cd416…`）。
实测 `INVALID(fixture:past-boss-not-found)`：`fs_pilot` 里没有那个 GUID。

`docs/current/boss-presentation-discovery-20261016.md:1992` 写明
「BossFinalRogue 系列与 PilotPastController；**Rogue 是内部角色名**」。
`BossFinalMarine` 是**陆战队员**过去的 Boss，我认错了。

guid 已改为 `b98b10fca77d469e80fb45f3c5badec5`，driver 注册与 fixture/route/run 同步。

## 三、第一次失败：`past-intro-input-held`

`fs_pilot` 的原生开场由 `PilotPastController.Start()` 驱动
（`decompiled/PilotPastController.cs:36`），它在 `Dungeon.IsGenerating` 之后立刻读
`InstantBossFight`（`:48`）。我最初把置位写在 observer 协程里——**太晚**，
`Start()` 早读过，所以开场没被跳过，夹具等输入交还等到超时：

```
BOSS-FIXTURE FAIL OBSERVED(stage:past-intro-input-held)
```

## 四、修法：把置位挂到框架的 pastIntroTick 钩子

`tests/RealPlayBossPastFixture.cs:527-559` 有两条路径：driver 提供
`BossFixturePastIntroTick/Done` 就由它泵开场，否则等原生自己松手。
`fs_convict` 走前者（逐帧喂对白输入）。

`fs_pilot` 没有对白链，正确做法是前者 + `InstantBossFight`：
把置位放到 tick 上（它在 `Start()` 之前每帧跑），开场终点判据改成
「Boss 已被 `TriggerSequence` 推起来」，而不是 Convict 那种「输入交还」。

实测 `pilot108-20261105e`：`PILOT-INSTANT set=1` 后 observer 立刻开始采样
（`clips=[core_idle]`），**不再卡在开场**。

## 五、第二次失败：Boss 打不死，因为 `fs_pilot` 根本不是自由战斗

开场打通后暴露出更根本的问题：

```
gun combat gun=… hp=5200.0 distance=14.5 ammo=80
  bossSprite=(59.0,46.5) body=(59.0,38.5) bodyEnabled=1 bodyCollide=0
  vulnerable=1 state=Inactive gone=1 shots=0 hits=0 liveShots=0 input=NoInput
```

`input=NoInput`、`shots=0`：玩家的输入被 `"past"` 覆盖锁着，夹具的枪根本开不出去。

`"past"` 锁的来龙去脉（**这是原版行为，不是夹具或产品的缺陷**）：

```csharp
decompiled/PastCameraUtility.cs:19-26
  public static void LockConversation(Vector2 lockPos)
  {
      GameManager.Instance.PrimaryPlayer.SetInputOverride("past");   // ← 真的禁输入
      ...
      mainCameraController.SetManualControl(true);
  }
decompiled/PastCameraUtility.cs:8-17
  UnlockConversation()  → SetManualControl(false)，**不清 `past` 覆盖**
```

`PlayerController.SetInputOverride` 是 `m_disableInput.AddOverride(reason)`
（`decompiled/PlayerController.cs:1154-1157`），即**真的禁用玩家输入**，
不是只挡一部分。

所以原版 Pilot Past 的 Boss 战本来就不是自由射击，玩家由过场推进。
产品侧也明确把这个当事实处理：`src/EtgMultiplayerReconnect.cs:349-352` 的
`onlyCutsceneLock` 分支写着「场景自带的过场锁不归我们管，也不代表加载没完成」。

⇒ 「驱动玩家开枪打死 Boss」这个夹具模型对 `fs_pilot` **不成立**，
不是参数不对、不是补几行能解决。

## 六、结论

- 两套夹具**编译通过、身份正确、开场能过**（`InstantBossFight` + tick 钩子），
  这部分是真实进展，`ROBOT` 侧同形改动也已落地。
- 但 `fs_pilot` 的战斗模型与「输入驱动击杀」不符，**原生窗仍未通过**，
  #108 不勾。
- `fs_robot` 未验证是否同病（`RobotPastController` 的输入处理没读到底）。
- 若要继续，需要换一种击杀驱动（例如原生 `HandleBossCutscene` 的推进路径），
  那是夹具模型的重新设计，不是补几行。

## 七、边界

- 产品源码**本轮未因此改动**（同期另有一个相机租约修复 `9af68f93`，与本条无关）。
- 本窗口由我启动，结束时已停止（`Get-Process EtG | Stop-Process`，只停自己这两个）。
