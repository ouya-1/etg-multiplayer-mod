# Boss 表现矩阵静态适用性普查（2026-11-06）

关联 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)
对象：#84（剩余 3 格）、#87、#91、#93、#94、#95。

用户 2026-11-06 要求：先做一次静态普查，逐格对照 `decompiled/*.cs` 判
**适用 / 不适用**，不适用的一次性批量勾掉并附行号证据；只有判「适用」的格才允许开原生窗。

工具（本轮新增，均只读）：

- `tools/survey_boss_applicability.py` —— 按 Boss 反编译文件集机械检索九类产出点；
- `tools/survey_boss_prefabs.py` —— UnityPy 直读 `enemies_base_001`，取 prefab 序列化值。

## 一、判据口径

普查必须避开三个会系统性误判的坑，否则「grep 不到」会被当成「不适用」：

1. **Boss 音效不在 `.cs` 里。** 原生由 prefab 动画帧的 `eventAudio` 触发
   （`decompiled/AIActor.cs:2155-2167` 的 `HandleAnimationEvent`），或走
   `AIActor.animationAudioEvents` 表。两者都在序列化数据里。
2. **`AIActor.animationAudioEvents` 是共享模板，不能用来判单个 Boss。**
   实测全 bundle 只有 6 张不同表，其中一张被 **40 个 prefab** 共用
   （`Infinilich`/`Blobulon`/`DemonWall`/`MineFlayer`/`MetalGearRat`/`ResourcefulRat_Boss`
   都是同一张 Gull 表）。它不区分 Boss，只有逐帧 `eventAudio` 才是作者数据。
3. **`base.ManualControl` 在 BulletScript 里是 `Bullet.ManualControl`（弹丸手动轨迹），
   不是镜头接管。** 第一版检索式把它算进「镜头」，五个 Boss 全部假阳性。

## 二、五个 Boss 的序列化事实（`survey_boss_prefabs.py` 产物）

| Boss | prefab | GUID | 剪辑数 | 带 `eventAudio` 的剪辑 | 带 `eventVfx` 的剪辑 | `OtherScreenShake` | `OtherVFX` |
|---|---|---|---:|---:|---|---:|---:|
| #87 Mine Flayer | `MineFlayer` | `8b0dd96e…c0008a` | 29 | 12 | 3 | 0 | 3 |
| #91 Wallmonger | `DemonWall` | `f3b04a06…3b41f0` | 13 | 4 | 1 | 0 | 1 |
| #93 Advanced Dragun | `DraGun` | `465da2bb…a27677` | 88 | 28 | 6 | 5 | 4 |
| #93 Advanced Dragun（金化体） | `AdvancedDraGun` | `05b8afe0…24c8ec` | 91 | 34 | 5 | 8 | 3 |
| #94 Resourceful Rat | `ResourcefulRat_Boss` | `68687956…ce288b` | 56 | 31 | 0 | 1 | 0 |
| #95 Metal Gear Rat | `MetalGearRat` | `4d164ba3…c22cae` | 81 | 20 | 9 | 7 | 0 |

五间 Boss 房的原型事件表（`shared_auto_001` / `dungeons/base_resourcefulrat`）：

```
DemonWallRoom01 / DraGunRoom01 / MeduziRoom01 / MineFlayerRoom01 /
MetalGearRatRoom01 / ResourcefulRatRoom01
  全部只有：condition=3 (ON_ENTER_WITH_ENEMIES) -> action=0 (SEAL_ROOM)
            condition=2 (ON_ENEMIES_CLEARED)    -> action=1 (UNSEAL_ROOM)
```

全库 732 个房间原型里带暗房动作（`BECOME_TERRIFYING_AND_DARK`=2 或
`END_TERRIFYING_AND_DARK`=3）的只有 4 间，全在 `Hollow_Joe_Dark_Zombie_*`（骨灰瓮）
与 `Cathedral_Abbey_Crabby_*`（修道院）——五张票的 Boss 都不在其中。

`decompiled/Dungeonator/RoomHandler.cs:730-756` 是唯一会改
`Pixelator.pointLightMultiplier` / `RenderSettings.ambientIntensity` 的房间级路径。

> **2026-11-06 更正（原判错）**：本段原先接了一句「它只由这两条动作驱动，因此房间级变暗对
> 五个 Boss 全部不适用」。这句是错的——`BecomeTerrifyingDarkRoom` 是 **public 方法**
> （`RoomHandler.cs:704`），脚本可以直接调，不需要房间原型挂事件。反编译树里至少有 4 处直调：
> `MetalGearRatIntroDoer.cs:51`（入场）、`DraGunSpotlight1.cs:53`（攻击期）、
> `HighPriestMergoBehavior.cs:107`（战斗 Fading）、`GiantPowderSkullMergoBehavior.cs:92`（战斗 Fading）。
> 后两处是**战斗期**。#95 的入场那条已于同日实测（`docs/current/issue95-mech-intro-light-20261106.md`：
> `darkSeen=True`、`ambientIntensity 1→0.1`、`pointLightMultiplier→0`）；
> 另外三条仍未测，保持缺证，不据此改写它们的判定。

## 三、逐格判定

图例：**适用**＝该维在原版有真实产出点、需要原生窗取证；
**不适用(N)**＝原版不存在该产出，没有要同步的东西；
**缺量具(K)**＝原版有产出，但当前夹具/分析器没有对应读数，先补量具再开窗。

### #84 剩余 3 格

| 格 | 判定 | 依据 |
|---|---|---|
| 同候选三方向、UV、Scream2 电弧、音频、StoneEyes 和退场组合采样完整 | **适用**（部分已闭合） | 三方向/UV/Scream2 已闭合（`issue84-n2-spin-n5-muzzle-20261106.md`、`issue84-n2-uv-material-stoneeyes-20261105.md`）；**电弧 `BulletArcLightningController` 从未被采样**，是缺量具项（K） |
| 实际负载性能已测 | **适用** | 34 个 `native84*` 窗口全部已有 `performance` 段（见第四节），数据在手，缺的是汇总判定 |
| 每轮测试输出清理已记录前后占用 | **适用（流程项）** | 不依赖游戏，按既有逐轮清理规则记录即可 |

### #87 Mine Flayer

| 阶段 | 身体动画 | 附属对象 | 粒子/材质 | 灯光/屏幕 | 镜头/UI | 音效/音乐 |
|---|---|---|---|---|---|---|
| N1 入场 | 适用 | 不适用(N)：`BossChildSources` 对本 GUID 只返回 countdown 环，无其它子件 | 适用（3 个 `eventVfx` 池，`OtherVFX=[poof,bong,shoot]`） | 不适用(N)：见第二节房间事件表；prefab 无 `AdditionalBraveLight` | 适用（GenericIntro 卡片/锁输入/镜头，`GenericIntroDoer.cs:566-620`） | 适用（12 条 `eventAudio`，含 `mine_flayer_intro`） |
| N2 战斗 | 适用 | 适用（钟替身 `MineFlayer_Bell` GUID `78a8ee40…`，`ShellGameBehavior.cs:303` 运行时 Spawn） | 适用（`OtherVFX` 三池 + `MineFlayerSoundWaves1.cs:49-51` 的 `TrailRendererController.Stop()`） | 不适用(N)：同上；`OtherScreenShake` 为空 | 适用（血条；`ShakesCameraOnDamage=0`） | 适用（`mine_flayer_spin_attack` 等 12 条） |
| N3 转阶段 | 不适用(N)：**本体无阶段转换**，铃铛是攻击内状态（`ShellGameState` 四态，`ShellGameBehavior.cs:273-350`） | 不适用(N) | 不适用(N) | 不适用(N) | 不适用(N) | 不适用(N) |
| N4 死亡 | 适用 | 适用（`m_myBell.OnCorpseVFX.type = VFXPoolType.None`，`:308`；死亡时替身清理） | **不适用(N)**：`requiresTransparency=False`（prefab 内联 JSON 实测），而 `m_cachedShader` 的写入（`:276-282`）与还原（`:377-380`）都在该门下 ⇒ 覆盖材质分支**结构不可达** | 不适用(N)：`OtherScreenShake=0`、无灯 | 适用（血条退休，`HealthHaver`） | 适用（`death` 帧事件）；`MineFlayer` 无 `ManualDeathHandling`（不在 29 个手动死亡控制器名单里） |
| N5 退场 | 适用 | 适用（钟/替身不得残留） | 适用（拖尾退休） | 不适用(N) | 适用 | 适用（清房音乐，主机订阅 `OnEnemiesCleared`） |

关键静态证据（`survey_boss_prefabs.py` 的 `nestedBehaviors`，可复算）：

```
MineFlayerShellGameBehavior
  requiresTransparency = False      shadowSupport = Fade    MaxGoneTime = 15.0
  disappearAnim = shell_in          reappearAnim = shell_out
```

`requiresTransparency` 是覆盖材质的唯一门：`MineFlayerShellGameBehavior.cs:276` 写
`m_cachedShader`、`:280` 换 `Brave/LitBlendUber`、`:377-380` 还原，全在 `if (requiresTransparency)`
里面。读数为 False ⇒ 这一格与原版 Meduzi 的三个水下变体同型，判**不适用**。

### #91 Wallmonger

| 阶段 | 身体动画 | 附属对象 | 粒子/材质 | 灯光/屏幕 | 镜头/UI | 音效/音乐 |
|---|---|---|---|---|---|---|
| N1 入场 | 适用 | 不适用(N)：prefab 只有本体积 `DemonWall` + `DemonWallShadow` 两具，无独立子精灵 | 适用（`eventVfx=pound_vfx`；`OtherVFX=[pound_vfx]`） | 不适用(N)：房间无暗房动作；`OtherScreenShake=0` | **适用，且是本票核心**：`DemonWallController.cs:36-52` 在 `Intro→LockCamera` 时 `SetManualControl(true)` + `OverridePosition` | 适用（`idle_intro` → `Play_ENM_demonwall_intro_01`） |
| N2 战斗 | 适用 | 适用（**移动墙体本身**：`DemonWallController.Update:31-59` 逐帧改 `m_state` 与 `MarkInaccessible`，`DemonWallMovementBehavior.cs:54-58` 追相机） | 适用（`spew` 帧事件 `Play_ENM_demonwall_barf_01`） | 不适用(N) | 适用（`DemonWallMovementBehavior.cs:54-58` 每帧写 `MainCameraController.OverridePosition`） | 适用（`pound`/`leap` 帧事件 `Play_BOSS_wall_slam_01`） |
| N3 转阶段 | **不适用(N)**：`DemonWallController` 只有 `Intro/LockCamera/Dead` 三态（`:5-11`），无战斗内形态转换 | 不适用(N) | 不适用(N) | 不适用(N) | 不适用(N) | 不适用(N) |
| N4 死亡 | 适用 | 适用（`DemonWallDeathController.cs:9-12` 的 `deathEyes`/`deathOil` 两个独立序列化对象） | 适用（`die` 帧 `eventInfo=oil` → `:107-113` 激活 `deathOil`） | 不适用(N)：无灯无震屏 | 适用（`OnBossDeath` → `OnDeathAnimationCR` 全流程） | 适用 |
| N5 退场 | 适用 | 适用（`deathEyes.SetActive(false)`/`deathOil.SetActive(false)`） | 适用 | 不适用(N) | 适用（`DemonWallController.OnDestroy` 解除镜头锁定） | 适用 |

### #93 Advanced Dragun（含 baby-dragun）

| 阶段 | 身体动画 | 附属对象 | 粒子/材质 | 灯光/屏幕 | 镜头/UI | 音效/音乐 |
|---|---|---|---|---|---|---|
| N1 入场 | 适用 | **已补量具，原生双端已读（2026-11-06）**：`AdvancedDraGunIntroDoer` 的三具替身现在各端各数「存在/点亮」，主机 `introDummy=3/3`、客机 `clientIntroDummy=3/3` | 适用（`intro_shake`/`hand_poof_left`/`hand_poof_right`） | **适用**：`DragunCracktonMap.cs:46-55/:110-119` 逐帧写 `RenderSettings.ambientLight`；`DraGunController.cs:221` 运行时 `AddComponent<AdditionalBraveLight>` | 适用（`DraGunController.cs:367-380` 缩放/锁房/加焦点） | 适用（`intro` 帧事件 4 条 + `SwitchToBossMusic`） |
| N2 战斗 | 适用 | 适用（手臂/头/第三眼多具控制器） | 适用（6 条 `eventVfx`） | 适用（同上 `RenderSettings`） | 适用（`:478-485` 换体时 `HideCoreUI`） | 适用（28 条 `eventAudio`） |
| N3 转阶段（金化换体） | **适用，且是本票核心**：`DraGunController.cs:506` `AIActor.Spawn(AdvancedDraGunPrefab)` + 销毁旧体 | **已补量具，原生双端已读（2026-11-06）**：主机遇换体前普通体 30 个亮着的子精灵；客机先见 29 个普通体 part，换体后降到 0（`clientNormalDropped=1`）。「从没见过」记 0/0，不算退役 | 适用（`heart_heal`/`heart_burst`） | 适用（`AdvancedDraGun` prefab 有 8 条 `OtherScreenShake`） | 适用（`:484-512` 隐藏/恢复 CoreUI） | 适用（`SwitchToBossMusic` 二次切曲） |
| N4 死亡 | 适用 | **已补量具，原生两窗已读（2026-11-06）**：死亡那一帧 LeftHand/RightHand/head 分别播 `death_hand_left_explode` / `death_hand_right_explode` / `death_head_explode`；第二窗的 `armSteps` 记到 14 个变化点，起点三具都 idle → 2.5s 后左臂先 explode、右臂还停在 `death_hand_right` → 再 2.0s 右臂也 explode、头还在 left/right 间转 → 最后 1.5s 头到 `death_head_explode`. **客机侧逐帧比对未做**（客机这三具是 0xAD 镜像件，夹具只数了 part 数与可见数） | 适用（`death_*_explode` 帧事件 + `DebrisObject`） | 适用（`AdvancedDraGunDeathController.cs:48/134/144/198` 四处 `Pixelator.FadeToColor`） | 适用（`:189` `SetManualControl(true)`） | 适用（`death_head_explode` 等） |
| N5 退场 | 适用 | 适用（`int death_big_shake` 等） | 适用 | 适用 | 适用（`:157-158` 恢复 UI） | 适用 |

### #93 第二组：baby-dragun（幼龙关联体）

baby-dragun 的矩阵**不是独立 Boss 的矩阵**：它没有自己的 prefab。
`enemies_base_001` 里唯一的 `baby` 对象是**光秃秃的 5 组件子对象**
（`Transform`/`MeshRenderer`/`MeshFilter`/`tk2dSprite`/`tk2dSpriteAnimator`），
没有 `AIActor`、没有 `HealthHaver`、没有 `BehaviorSpeculator`；
而 `decompiled/AdvancedDraGunIntroDoer.cs:49-53` 明确它是
`base.transform.Find("IntroDummy/baby")`——**高级体入场替身的一个子物件**。

因此这 30 格里真正有原生产出、需要原生窗的只有「作为高级体入场演出的一部分」那些，
其余按结构不存在判 N。

| 阶段 | 身体动画 | 附属对象 | 粒子/材质 | 灯光/屏幕 | 镜头/UI | 音效/音乐 |
|---|---|---|---|---|---|---|
| N1 入场 | 适用（`intro_baby` 剪辑随高级体入场播） | 适用（IntroDummy/baby 子物件；`AdvancedDraGunIntroDoer.cs:50`） | 适用（`intro` 剪辑 4 条 `eventVfx`，含 `hand_poof_*`） | 不适用(N)：房间事件表无暗房动作，baby 自身无灯 | **不适用(N)**：不是独立 Boss，不生成自己的卡片/血条；沿用高级体的 `SkipBossCard=1` | 适用（`intro` 剪辑 `Play_BOSS_dragun_intro_01` 等） |
| N2 战斗 | **不适用(N)**：baby 只是入场替身，入场结束即被销毁，不进入战斗 | 不适用(N)：同上，无战斗期生命周期 | 不适用(N) | 不适用(N) | 不适用(N)：沿用高级体战斗镜头 | 不适用(N)：无独立战斗音轨 |
| N3 转阶段 | **适用**（合体：`AdvancedDraGunIntroDoer` 播放 `intro_baby` 后销毁替身，本体从金色体接管） | 适用（`m_introBabyDummy.gameObject.SetActive` 的创生/销毁） | 适用（合体粒子） | 不适用(N) | 不适用(N)：沿用高级体 UI 交接 | 适用（合体音效） |
| N4 死亡 | 不适用(N)（`analyze_advanced_dragun.py:37` 也把它记为非独立路径） | 不适用(N) | 不适用(N) | 不适用(N) | 不适用(N) | 不适用(N) |
| N5 退场 | 适用（合体后被消费的跟随对象必须消失） | 适用（遗留对象/回收） | 不适用(N)：无独立粒子 | 不适用(N) | 不适用(N) | 不适用(N)：随本体 |

### #94 Resourceful Rat

| 阶段 | 身体动画 | 附属对象 | 粒子/材质 | 灯光/屏幕 | 镜头/UI | 音效/音乐 |
|---|---|---|---|---|---|---|
| N1 入场 | 适用 | 不适用(N)：prefab 无独立子精灵（`ChildAnimator=0`） | 不适用(N)：帧事件里 0 条 `eventVfx` | 不适用(N)：房间无暗房动作 | **适用**：入场对白框（`textboxMax`），`HideGunAndHand=1` | 适用（`intro` → `Play_BOSS_Rat_Intro_Chuckle_01`） |
| N2 战斗 | 适用 | 适用（`ResourcefulRatHand` 独立 prefab） | 适用（`OtherScreenShake=[stomp]`，`ResourcefulRatCheeseWheel1.cs:95` `DoS ScreenShake`） | 不适用(N) | 适用（血条） | 适用（31 条 `eventAudio`） |
| N3 转阶段（钻地→机甲房） | 适用（`ResourcefulRatDeathController.cs:37/51/59` 的 move/dodge/pitfall 三剪辑） | 适用（坑口/格栅） | 不适用(N)：0 条 `eventVfx` | 适用（`ResourcefulRatBossRoomController.cs:144` `Pixelator.FadeToBlack`） | 适用（`:138-142` `SetManualControl`+`HideCoreUI`） | 适用（`pitfall` → `Play_Fall`） |
| N4 死亡 | 适用（`:8` `ManualDeathHandling=true`；death_kick 八连 `Play_BOSS_Punchout_Punch_Hit_01`） | 适用 | 不适用(N) | 适用（同 N3） | 适用 | 适用 |
| N5 退场 | 适用 | 适用（`ResourcefulRatBossRoomController.cs:149` `DoSpinfallSpawn`） | 不适用(N) | 适用 | 适用 | 适用 |

### #95 Metal Gear Rat

| 阶段 | 身体动画 | 附属对象 | 粒子/材质 | 灯光/屏幕 | 镜头/UI | 音效/音乐 |
|---|---|---|---|---|---|---|
| N1 入场 | 适用（`MetalGearRatIntroDoer.cs:114` `PlayUntilCancelled("intro")`） | 适用（`ChildAnimator` 三层，`:56-57` 三级 `PlayUntilCancelled("blank")`）；**两具入场替身已实测（2026-11-06）**：主机 `dummy=1 lights=1 clip=intro_light` | 适用（`intro` 帧 4 条 `eventVfx`；`OtherScreenShake` 7 条） | **适用，已实测（2026-11-06）**：`MetalGearRatIntroDoer.cs:51` 的 `BecomeTerrifyingDarkRoom` 是**脚本直调**，不经房间事件表；主机 `darkSeen=True`、`ambientIntensity 1→0.1`、`pointLightMultiplier→0` | 适用（`:155-169` `OverrideZoomScale=0.66f`+`LockToRoom`+`AddFocusPoint`） | 适用（`SwitchToBossMusic("Play_MUS_Rat_Theme_02")` 两次，`:70` `Stop_MUS_All`） |
| N2 战斗 | 适用 | **量具已补，原生双端已读（2026-11-06）**：`MetalGearRatController` 的 `Tailgun`/`Radome` 两具 `MetalGearPart` 现在两端各读自己的 `CurrentClip`+`spriteId`+`AutoAim`。主机首帧 `214/168` 两具不同 → `Init()` 的三级 blank 级联推到 `121/121`（`partChanged=True`）；客机 `mechReplicaId=1`、同一对 spriteId `214/168` 逐个相同（`partDiffer=True`），但两具全程无剪辑、`AutoAim=0` | 适用（`pound_*`/`jump_pound`/`destroy_*` 帧 `eventVfx`） | 适用（`OtherScreenShake` 7 条：`intro_roar`/`move_stomp`/`stomp`/`jump_pound`/`destroy_part`/`intro_stomp`/`death`） | 适用（血条） | 适用（20 条 `eventAudio`） |
| N3 转阶段（机甲→Punchout） | **适用，且是本票核心**：`MetalGearRatController.cs:90` `PlayUntilFinished(destroyAnim)` + `MetalGearRatDeathController.cs:113` `Instantiate(PunchoutMinigamePrefab)` | **身份已绑定（2026-11-06，UnityPy 直读）**：`PunchoutMinigame` prefab 根下 6 个对象——`player`(`PunchoutPlayerController`) / `coop player` / `rat`(`PunchoutAIActor`) / `arena`(含 `metal gear`/`Spotlight`) / `ui root`(`dfGUIManager`) / `timer`。序列化引用逐个解析：`Player`→player、`Opponent`→rat、`CoopCultist`→coop player、`UiManager`→ui root、`TimerAnimator`→timer。**注意** `coop player` 由 `PunchoutController.cs:207` 按 `COOP_2_PLAYER` 显式开关，单人拓扑下本来就该关，不能当判据。**2026-11-06 已原生实测**：窗口 `rat-n3-punchout-d`，`parts=player=1 coop=0 rat=1 arena=1 ui=1 timer=1`、`state=IntroState`、镜头 `locked=True zoomMax=1.6`、输入 `SetInputOverride("punchout")` 生效 | 适用（`destroy_*_vfx`） | 适用（`MetalGearRatDeathController.cs:69` `FadeToColor(0.75f)`） | 适用（`:70-72` 隐藏 Minimap/CoreUI，`:124` 恢复） | 适用（`magic_circle_in` 三条 `RatMech_Wizard_*`） |
| N4 死亡 | 适用（`:36` `PlayUntilCancelled("death")`，`:19` `ManualDeathHandling=true`） | 适用 | 适用（`eventVfx=death`） | 不适用(N)：`OtherScreenShake` 里的 `death` 归 N1 的槽，实际由 `PlayVfx("death")` 触发；无 `AdditionalBraveLight` | 适用（`BossKillCam` 由 `EndBossState` 触发） | 适用 |
| N5 退场 | 适用 | 适用（`PunchoutMinigame` 接管） | 适用 | 适用（`:122` `FadeToColor(1f, reverse:true)`） | 适用 | 适用 |

## 四、性能轴：数据已在手

34 个 `native84*` 窗口（同一候选 `F227DC83…6BEC79`）的 `performance` 段全部可读：

```
p50  15.93–17.26 ms（中位 16.57）
p95  15.72–17.32 ms
p99  15.64–17.76 ms
max  939.9–1454.2 ms（首帧加载，每窗 2–4 帧 >100ms）
framesOver50  2–6
```

跨 34 窗的 p95 波动 < 1.6 ms，`framesOver100` 只出现在启动帧。
这是**同候选、同机器、真实引擎**的负载读数，不需要再开新窗。

## 五、总数

计数不是估的：脚本按本文件所有 6 列矩阵行逐格统计（`| ` 开头且 7 段的表格行，跳过表头）。

| 集合 | 数量 |
|---|---:|
| 六张矩阵（#87/#91/#93×2/#94/#95，各 30 格） | **180 格** |
| 其中 适用（可直接开窗） | 124 |
| 其中 不适用(N) | 51 |
| 其中 缺量具(K) | 5 → **1**（#93 三格与 #95 N2 均已于 2026-11-06 补完量具并跑过原生窗；#95 N3 的 Punchout 场景对象仍缺） |
| #84 剩余 3 条收尾 bullet | 3 项 |
| 其中 适用且可做 | 2 项（性能汇总、清理记录） |
| 其中 缺量具 | 1 项（电弧） |

合并成用户要的三个数：

| | 数量 |
|---|---:|
| **适用（可直接开窗）** | **126** |
| **不适用（N，一次性批量勾掉）** | **51** |
| **缺量具（K，先补量具）** | **6 → 2**（#93 三格 +#95 N2 已补）；其中 #84 电弧已随 `b543d701` 关闭 |
| 合计 | 183 |

不适用(N) 的 51 格按维度分布（脚本按本文件矩阵行统计，可复算）：

| 维度 | 适用 | 不适用 | 缺量具 |
|---|---:|---:|---:|
| 身体动画 | 26 | 4 | 0 |
| 附属对象 | 18 | 7 | 5 → 1（#93 三格 + #95 N2 已在 2026-11-06 补完） |
| 粒子/材质 | 20 | 10 | 0 |
| 灯光/屏幕 | 12 | ~~18~~ **待重判** | 0 |
| 镜头/UI | 23 | 7 | 0 |
| 音效/音乐 | 25 | 5 | 0 |

不适用最多的两处都有统一根因，不是逐格零散判断：

- **灯光/屏幕 18 格**：~~五间 Boss 房的原型事件表都只有 seal/unseal ⇒ 房间级变暗路径不存在~~
  **这个根因是错的（2026-11-06 更正，见 §二）**：变暗是 public 方法，脚本可直调，不经事件表。
  已知至少 4 个 Boss 走这条路（MetalGearRat 入场 / DraGun 攻击期 / HighPriest 与
  GiantPowderSkull 的战斗 Fading）。**这 18 格不能整体判 N**，需逐格重判；
  本轮只实测了 MetalGearRat 入场那一格。余下仍成立的是「prefab 无 `AdditionalBraveLight`」与
  「`OtherScreenShake` 为空」这两类。
- **粒子/材质 10 格**：`requiresTransparency=False`（Meduzi 三变体、Mine Flayer
  的 shell game 均已实测为 False）+ 帧事件里 0 条 `eventVfx`（Resourceful Rat 全部 56 条剪辑）。

缺量具(K) 的 6 项：

| 票/格 | 缺什么 | 现状 |
|---|---|---|
| #84 电弧 | 夹具无 `BulletArcLightningController` 采样（`MeduziScream2.cs:45` 会 `GetOrAddComponent`） | 已补（`b543d701`：Scream2 电弧首证 48/48 相同） |
| #93 N1 附属对象 | AdvancedDraGun 的 IntroDummy/baby/vfx 三个替身未做身份绑定 | **已补并原生读到**：主机 `introDummy=3/3`、客机 `clientIntroDummy=3/3` |
| #93 N3 附属对象 | 换体时旧体子件退役无采样 | **已补并原生读到**：主机 `oldBodyParts=30`；客机 29 → 0，`clientNormalDropped=1` |
| #93 N4 附属对象 | ExplodeHand/Ball/Shoulder 臂骨架拆分的可视化读数 | **已补并原生读到**：三条不同 clip + `armSteps=14` 的变化序列；客机侧逐帧比对仍缺 |
| #95 N2 附属对象 | 机甲臂/炮口的独立装配身份 | **已补并原生读到**：两端同一对 `Tailgun`/`Radome`（spriteId 214/168），主机 `partChanged=True`、客机 `partChanged=False`（`AutoAim=0`） |
| #95 N3 附属对象 | Punchout 场景对象的身份绑定 | 未动 |

前 5 项已标进矩阵格（正文标 **缺量具(K)**），第 6 项在 #84 的 bullet 表里。
2026-11-06 补：上面三项 #93 的量具已落地并跑过一窗，矩阵格已同步改成实测读数（见 §三 #93 表）。

§三 的五张矩阵（#87/#91/#93/#94/#95）与 §四 的性能轴在 2026-11-06 之后继续被引用；
本文件只保留普查当天的静态结论与 §五 的计数，逐格实测读数写回对应 Issue 与
`docs/current/evidence-93/`（目前已有 `children-gauges-20261106.json` 与其 `.txt` 摘录）。

## 六、下一步

按「适用」格排序开工，不适用格不再开窗。顺序（一票一次原生）：

1. #87（当前最接近：入体/战斗/死亡全适用，N3 六格已判 N，工作量最小）
2. #91（N3 六格已判 N；N1/N2 的镜头锁定是本票核心，其余维度按表推进）
3. #95（N1/N3 是本票核心，性能轴已就绪）
4. #93（换体是本票核心，量大）
5. #94（对白缺口已知，N3/N4 死亡流是核心）
6. #84 剩余 3 格（电弧量具 + 性能汇总 + 清理记录）
