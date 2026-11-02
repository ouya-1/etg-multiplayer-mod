# #372 敌人脚本直调音效：通用捕获通道（2026-11-03）

关联 [#372](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/372)。合并 7 张
「脚本直调音效」小怪票（#166/#175/#189/#192/#199/#204/#214）+ 4 张音频票。

## 缺口（票面已写明，本轮独立复核）

`src/EtgMultiplayerAuthoredAudioCapture.cs:132-138` 的四个站点全是**动画事件**入口：

| site | 原生方法 |
|---|---|
| 1 | `tk2dSpriteAnimator.ProcessEvents(int,int,int)` |
| 2 | `tk2dSpriteAnimator.WarpClipToLocalTime(clip,float,bool)` |
| 3 | `AIActor.HandleAnimationEvent(animator,clip,int)` |
| 4 | `AudioAnimatorListener.HandleAnimationEvent(animator,clip,int)` |

敌人脚本在自己逻辑里直接调的 `AkSoundEngine.PostEvent` 不经过这四个入口。本轮从
`decompiled/` 逐个确认的**真实**直调（不是从组件名反推）：

| 敌人 | 调用点 | 事件 | 发射器 | 受影响票 |
|---|---|---|---|---|
| `GripMaster` | `GripMasterBehavior.cs:83` | `Play_ENM_Grip_Master_Lockon_01` | 敌人 | #166 |
| `FleshCubeGuy`（冰/肉/金属立方体） | `ZeldaChargeBehavior.cs:367` | `Play_ENM_cube_dash_01` | **玩家** | #199 |
| `Tarnisher` | `ConsumeTargetBehavior.cs:112` | `Play_ENM_Tarnisher_Seeking_01` | 敌人 | #204 |
| （`DashBehavior.cs:511` / `DashMoveBehavior.cs:75`） | `DashBehavior.BeginState(Dash)` | `Play_ENM_highpriest_dash_01` | **玩家** | #189 相关 |

**发射器不一定是敌人**是这一轮新发现的事实：全库有 14 处 `AkSoundEngine.PostEvent(..., PrimaryPlayer.gameObject)`，
其中 3 处是敌人行为触发的（上表后两行），其余 11 处是环境/UI（`ChallengeManager`、`DeadlyDeadlyGoopManager`、
`GameActorFreezeEffect`、`HangingObjectController`、`LightCookieAnimator`、`TallGrassPatch`），不在本通道范围。

`AIBulletBank.PostWwiseEvent`（`decompiled/AIBulletBank.cs:465`）最终也落到
`AkSoundEngine.PostEvent`，且 `SoundChild.transform.parent = base.transform`（`:219`），
所以按发射器的父链解析同样覆盖它——窗口 2 里的 `Play_BOSS_dragun_*` 就是这条路径。

其余四张（#175 Cultist / #189 BulletShark / #192 Sunburst / #214 Chicken·Snake）在各自
控制器里**没有**直调 `PostEvent`（`CultistController` / `BulletSharkController` /
`SunburstController` / `ChickenController` / `SnakeController` / `MoveErraticallyBehavior`
全部 0 命中），它们票面上的候选来源只能走既有动画事件站点。

## 实现

新增 `src/EtgMultiplayerEnemyScriptAudio.cs`，分成两条互补的入口：

### 1. 全局 prefix（按发射器解析宿主）

在原生 `AkSoundEngine.PostEvent` 上装一个 prefix：

- 宿主/发射者解析到 `AIActor`（自身或沿 transform 父链）且该具已在 `enemyStates` 里
  （与 `CaptureAuthoredAudioEnemyOwner` 同一条判据）才捕获；其余原样放行。
- 复用 site 3（`AIActor.HandleAnimationEvent` 那一档）——`AuthoredAudioDeliveryWire.ValidEvent`
  把 `Site > 4` 当枪 tenure 身份，site 5/6 已被枪/鸭通道占用，**不新增 site、不改线上契约**。
- 用 prefix 而非 transpiler 替换：本端必须自己听得到，prefix 只额外登记一条事实。

### 2. `BasicAttackBehavior.BeginState` 上按实例捕获（发射器是玩家的那两处）

`DashBehavior` / `ZeldaChargeBehavior` 把玩家当发射器，全局 prefix 解析不到敌人。
这两处的发声点都在一个只跑一次的私有 `BeginState` 里，按实例（`BehaviorBase.m_aiActor`，
protected 字段，反射读）捕获，代价为零。事件名与 `decompiled/` 的 `case` 逐字对应：

```csharp
if (behavior is ZeldaChargeBehavior) return state == "Charging" ? "Play_ENM_cube_dash_01" : null;
if (behavior is DashBehavior) return state == "Dash" ? "Play_ENM_highpriest_dash_01" : null;
```

`DashMoveBehavior` 的同名事件写在 `Update()` 里，没有一次性入口 —— 不为它加逐帧判定。

装在 `src/EtgMultiplayerMod.cs` 的 `InstallAuthoredAudioCaptureHooks` 之后。

### 同一次事件被记两条的问题（本轮发现并修）

站点 1..4 的 transpiler 把原生 `PostEvent` **替换**成 `PostAuthoredAudio`，而后者内部
最后仍要调真的 `AkSoundEngine.PostEvent`（`EtgMultiplayerAuthoredAudioCapture.cs:893`）。
所以全局 prefix 会看见站点路径的那一次调用，把同一个事件记第二条。修法：那一次调用包进
既有的 `authoredAudioNativePlaybackDepth`（客机重放本来就用它挡回环）——

```csharp
AuthoredAudioBeginNativePlayback();
try { playingId = AkSoundEngine.PostEvent(eventName, emitter); }
finally { AuthoredAudioEndNativePlayback(); }
```

窗口 r1 里 `Play_ENM_wing_flap_01` 被记成脚本直调，就是这条重复；修后不再出现。

## 原生双端读数

### 窗口 `build/goal-20261103-i372r1`（名单平铺驻留 25 s）

- 三具正常生灭（`ROSTER-SPAWN`/`ROSTER-KILL` 各 3）。
- 主机捕获 8 条，全部来自 `id=60`（就是名单 idx=0 的 GripMaster）；
  事件是 `Play_BOSS_dragun_*` / `Play_WPN_Magnum_shot_01` / `Play_ENM_wing_flap_01`。
- 0xBF 通道真的在发：`PROFILE type=0xBF n=743 bytes=131278`。
- 客机无回放日志——`[audio] client post` 默认关闭，要 `ETGM_AUDIO_TRACE=1`。

### 窗口 `build/goal-20261103-i372r2`（方位 + `steps=3` + `dwell=30`，开 trace）

**目标事件真的被捕获到**：

```
04:29:30.676 enemy script audio captured id=62 event=Play_ENM_Tarnisher_Seeking_01 captured=5 skipped=0
```

`id=62` 是名单 idx=2 的 Tarnisher（`ROSTER-SPAWN idx=2 guid=475c20c1…`）。这一条**只能**
来自 `ConsumeTargetBehavior.cs:112` 的脚本直调——它不在四个动画事件站点里。

**客机真的发出去**：

```
04:28:22.789 [audio] client post name=Play_ENM_death        target=EtgmAudio_1_2
04:28:22.789 [audio] client post name=Play_CHR_general_death_01 target=EtgmAudio_1_2
04:28:56.468 [audio] client post name=Play_ENM_statue_stomp_01  target=EtgmAudio_1_4
```

## 判据与边界（如实保留）

- **通道成立**：主机捕获 → 0xBF 投递 → 客机 `AkSoundEngine.PostEvent` 三步都有实测读数。
- **两条真实直调事件都有成对读数**（窗口 `build/goal-20261103-i372r4`，`status=PASS`）：

  ```
  主机 04:40:29.795 enemy script audio captured id=60 event=Play_ENM_Tarnisher_Seeking_01
  客机 04:40:29.806 [audio] client post name=Play_ENM_Tarnisher_Seeking_01  Δ11 ms

  主机 04:41:10.371 enemy script audio captured id=61 event=Play_ENM_cube_dash_01
  客机 04:41:10.400 [audio] client post name=Play_ENM_cube_dash_01            Δ29 ms
  ```

  `id=60`/`id=61` 分别是名单 idx=0 的 Tarnisher 与 idx=1 的 FleshCubeGuy
  （`ROSTER-SPAWN` 同一 `tc` 段内）。客机该窗共回放 1154 条 authored audio。
- **`Play_ENM_cube_dash_01` 这条只能来自新的 `BeginState` 入口**：它的发射器是
  `PrimaryPlayer.gameObject`，按发射器解析宿主的全局 prefix 会直接放行。
- **`GripMasterBehavior:83` 在夹具里不可达**：GripMaster 的 prefab 是
  `Grip_StartAsEnemy=0` / `BecomeEnemyChance=0.2`（UnityPy 直读），名单里生成的是**旅店 NPC 形态**，
  `m_isEnemy=false`。夹具的 `endform` 调 `GripMasterController.End()`，走的正是 `else` 分支
  → `healthHaver.ApplyDamage(10000)` 自杀。窗口 r3 实测：`ROSTER-KILL idx=0 dead=0`、
  `ROSTER-DEATH-OWNER wireId=-1`、没有任何 `ROSTER-ENDFORM` 行。要覆盖它得像真实对局那样先翻
  形态，这属于产品行为，夹具不代做。
- **其余四张票**（#175/#189/#192/#214）在本轮复核后**没有找到**脚本直调的 `PostEvent`；
  它们的候选来源只能走既有动画站点，不在本通道的增益范围。
- 未做像素/听感验收。上面的成对读数是主机捕获行与客机回放行的时间差，不是像素级同步证明。
- 同机双端、正常难度；Steam/异地四端不由此代证。

## 票面

本轮**不勾**任何子项：#166/#199/#204 各自需要「本票 focus 层没有候选接线缺口」，
通道虽然补上了，但只有 Tarnisher 一条有实际触发读数，另外两条没有。其余四张票连
直调调用点都不存在，「候选接线缺口」这一条本身就需要重新裁定，不凭本轮结果勾。
