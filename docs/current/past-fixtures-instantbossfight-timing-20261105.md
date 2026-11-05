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

## 三、未解决的阻塞：`fs_pilot` 的原生开场不交还输入

原版给这两个场景各留了一个跳过开场的开关：

```
decompiled/PilotPastController.cs:8   public bool InstantBossFight;
decompiled/PilotPastController.cs:48  if (InstantBossFight) { ... TriggerSequence(...); yield break; }
decompiled/RobotPastController.cs:9/:87  同形
```

prefab 上默认 `0`（UnityPy 直读 `dungeons/EndingRoom_Pilot`、`EndingRoom_Robot`）。

**我一开始以为**问题是「驱动在 observer 里置位太晚」。读框架后这是错的，
真正的机制在 `tests/RealPlayBossPastFixture.cs:527-559`：

```csharp
if (BossFixturePastIntroDone != null && BossFixturePastIntroTick != null)
{
    // 场景自己走完开场并交还输入，driver 泵它
    yield return BossFixtureWait("Past native opening reaches its own boss start", ...);
}
else
{
    // 否则等原生开场自己松手
    yield return BossFixtureWait("Past native opening hands input back", ...);
    if (!BossFixtureWaitOk)
        BossFixtureFail("OBSERVED(stage:past-intro-input-held)", "heldBy=[" + ... + "]");
}
```

`fs_convict` 走上面那条（Convict 驱动注册了 `BossFixturePastIntroTick/Done`，
逐帧泵原生对白链）。我给 `fs_pilot` 写的驱动**没有**提供这两个钩子，
于是落到下面那条：等原生开场自己释放输入——而 `PilotPastController` 的开场
由它自己的 `Start()` 协程驱动，在这套夹具的等待窗口里不会交还。

所以 `InstantBossFight` 不是「设晚了」，而是**这两条路径我都没走通**：
设开关要早于 `Start()`，不设开关就要 driver 泵开场。

## 四、我为什么没有硬修

可选做法：

1. 驱动实现 `BossFixturePastIntroTick/Done`，自己泵 `PilotPastController` 的开场
   （照 Convict 的写法）；
2. 用 Harmony prefix 拦 `PilotPastController.Start` 置 `InstantBossFight`；
3. 改夹具框架的初始化时机。

第 1 条是正确方向，但要读完 `PilotPastController.Start()` 的整条协程并逐帧对齐，
我没有验证过；第 2、3 条要动框架或产品挂载点，更不该在没验证时改。

按规则「单次使用的逻辑就近内联、不提前拆分」，我不在没有验证过的前提下动框架时序。

## 五、边界

- 产品源码**本轮未因此改动**（同期另有一个相机租约修复，见提交 `9af68f93`，与本条无关）。
- 两套夹具文件保留（编译通过、身份正确），但**原生窗尚未通过**，不构成任何验收。
- #108 / #112 本轮**不勾**。
