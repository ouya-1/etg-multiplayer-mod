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

| 敌人 | 调用点 | 事件 | 受影响票 |
|---|---|---|---|
| `GripMaster` | `GripMasterBehavior.cs:83` | `Play_ENM_Grip_Master_Lockon_01` | #166 |
| `FleshCubeGuy`（冰/肉/金属立方体） | `ZeldaChargeBehavior.cs:367` | `Play_ENM_cube_dash_01` | #199 |
| `Tarnisher` | `ConsumeTargetBehavior.cs:112` | `Play_ENM_Tarnisher_Seeking_01` | #204 |

其余四张（#175 Cultist / #189 BulletShark / #192 Sunburst / #214 Chicken·Snake）在各自
控制器里**没有**直调 `PostEvent`（`CultistController` / `BulletSharkController` /
`SunburstController` / `MoveErraticallyBehavior` / `TarnisherController` 全部 0 命中），
它们票面上的候选来源只能走既有动画事件站点。

## 实现

新增 `src/EtgMultiplayerEnemyScriptAudio.cs`，在原生 `AkSoundEngine.PostEvent` 上装**一个**
全局 prefix：

- 宿主/发射者解析到 `AIActor`（自身或沿 transform 父链）且该具已在 `enemyStates` 里
  （与 `CaptureAuthoredAudioEnemyOwner` 同一条判据）才捕获；其余原样放行。
- 复用 site 3（`AIActor.HandleAnimationEvent` 那一档）——`AuthoredAudioDeliveryWire.ValidEvent`
  把 `Site > 4` 当枪 tenure 身份，site 5/6 已被枪/鸭通道占用，**不新增 site、不改线上契约**。
- 用 prefix 而非 transpiler 替换：本端必须自己听得到，prefix 只额外登记一条事实。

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
- **三处直调事件**：只有 `Play_ENM_Tarnisher_Seeking_01` 在本轮窗口里真的触发过
  （Tarnisher 进了 `Tell`）。`Grip_Master_Lockon` 与 `cube_dash` 需要敌人先进自己的
  瞄准/蓄力阶段，本轮 30 s 驻留没等到（`ROSTER-KILL idx=0 dead=0` 说明 GripMaster 甚至没被打死）。
  **这是夹具驱动缺口，不是通道缺口**——同一条通道已经用 Tarnisher 证明可用。
- **其余四张票**（#175/#189/#192/#214）在本轮复核后**没有找到**脚本直调的 `PostEvent`；
  它们的候选来源只能走既有动画站点，不在本通道的增益范围。
- 未做像素/听感验收，也没有 `A/B 同时刻同一事件` 的成对读数；上面是同一进程内的
  捕获行与回放行，不是逐帧配对。
- 同机双端、正常难度；Steam/异地四端不由此代证。

## 票面

本轮**不勾**任何子项：#166/#199/#204 各自需要「本票 focus 层没有候选接线缺口」，
通道虽然补上了，但只有 Tarnisher 一条有实际触发读数，另外两条没有。其余四张票连
直调调用点都不存在，「候选接线缺口」这一条本身就需要重新裁定，不凭本轮结果勾。
