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

### #175/#189/#192 的资源卡写着一个**不会发生**的调用

这三张票（另加 #214）的资源卡都列着同一条「特殊原生调用」：

> `decompiled/DashBehavior.cs:511` `AkSoundEngine.PostEvent("Play_ENM_highpriest_dash_01", PrimaryPlayer.gameObject);`

但这一声在 `decompiled/DashBehavior.cs:507-511` 里包在 `if (enableShadowTrail)` 内。UnityPy 直读
`BehaviorSpeculator._serializedStateValues`，三具的每个 `DashBehavior` 都是：

```
#175 Cultist   : toggleTrailRenderer=false  enableShadowTrail=false   （两个 DashBehavior 实例）
#189 BulletShark / #192 Sunburst : 同样
```

`enableShadowTrail=false` ⇒ 分支不执行 ⇒ **这一声在三具身上永远不会发**。它们的完整行为集里
也没有 `ZeldaChargeBehavior` / `ConsumeTargetBehavior` / `GripMasterBehavior`：

```
#175 Cultist      : AttackBehaviorGroup, DashBehavior, RedBarrelAwareness, SeekTargetBehavior,
                    SequentialAttackBehaviorGroup, ShootGunBehavior, TargetPlayerBehavior
#189 BulletShark  : DashBehavior, SmoothSeekTargetBehavior, TargetPlayerBehavior
#192 Sunburst     : AttackBehaviorGroup, DashBehavior, SeekTargetBehavior,
                    SequentialAttackBehaviorGroup, ShootBehavior, TargetPlayerBehavior
#214 Chicken      : MoveErraticallyBehavior
```

`AIBulletBank.PostWwiseEvent`（`decompiled/AIBulletBank.cs:465`）最终也落到
`AkSoundEngine.PostEvent`，且 `SoundChild.transform.parent = base.transform`（`:219`），
所以按发射器的父链解析同样覆盖它——窗口 r2 里的 `Play_BOSS_dragun_*` 就是这条路径。
这三具的 `AIBulletBank` 走的就是它。

**那三张票的「候选接线缺口」在静态资源里不成立**：它们票面上唯一的直调来源是一个被
`enableShadowTrail=false` 关掉的分支。这不是"没有覆盖"，是"本来就没有这个声音"。

## 实现

新增 `src/EtgMultiplayerEnemyScriptAudio.cs`，分成两条互补的入口：

### 1. 全局 prefix（按发射器解析宿主）

在原生 `AkSoundEngine.PostEvent` 上装一个 prefix：

- 宿主/发射者解析到 `AIActor`（自身或沿 transform 父链）且该具已在 `enemyStates` 里
  （与 `CaptureAuthoredAudioEnemyOwner` 同一条判据）才捕获；其余原样放行。
- 复用 site 3（`AIActor.HandleAnimationEvent` 那一档）——`AuthoredAudioDeliveryWire.ValidEvent`
  把 `Site > 4` 当枪 tenure 身份，site 5/6 已被枪/鸭通道占用，**不新增 site、不改线上契约**。
- 用 prefix 而非 transpiler 替换：本端必须自己听得到，prefix 只额外登记一条事实。

### 2. `BasicAttackBehavior.BeginState` 上按实例捕获（发射器是玩家的那一处）

`ZeldaChargeBehavior` 把玩家当发射器，全局 prefix 解析不到敌人。它的发声点在只跑一次的私有
`BeginState(FireState.Charging)` 里，按实例（`BehaviorBase.m_aiActor`，protected 字段，反射读）
捕获，代价为零。事件名与 `decompiled/ZeldaChargeBehavior.cs:363-367` 的 `case` 逐字对应：

```csharp
if (behavior is ZeldaChargeBehavior) return state == "Charging" ? "Play_ENM_cube_dash_01" : null;
```

`DashBehavior.BeginState(DashState.Dash)` 的同名事件**没有**挂：它在 `if (enableShadowTrail)` 内，
而 #175/#189/#192 三具的每个 `DashBehavior` 都是 `enableShadowTrail=false`（见上节），
挂了也永远不会命中——按项目规则不为不存在的路径加代码。`DashMoveBehavior.cs:75` 的同名事件
写在每帧的 `Update()` 里，没有一次性入口，同样不加。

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
- **其余四张票**（#175/#189/#192/#214）的候选来源在静态资源里**不成立**：三具资源卡上唯一列出的
  直调是 `DashBehavior.cs:511`，而它被 `enableShadowTrail=false` 关掉；#214 的行为集里根本没有
  任何直调来源。四具的 `AIBulletBank` 走 `PostWwiseEvent`，已被全局 prefix 覆盖。
- 未做像素/听感验收。上面的成对读数是主机捕获行与客机回放行的时间差，不是像素级同步证明。
- 同机双端、正常难度；Steam/异地四端不由此代证。

## 票面

本轮**不勾**任何子项。票面「未跑本用例：不得判通过」是硬条件：

- **#175/#189/#192/#214**：静态资源已经证伪它们的候选来源（上面的 `enableShadowTrail=false`
  与行为集清单），但这只是"读资源"，没有跑原生用例。按票面规则不能据此勾。
  要勾它们需要一次针对这三具的原生窗口，证明「它们在该窗里本来就没有脚本直调音效，
  客机也没有少听任何东西」——本轮没做。
- **#166**：`GripMasterBehavior:83` 的调用真实存在，但夹具里不可达（prefab 是 NPC 形态）。
- **#199**：`Play_ENM_cube_dash_01` 已有成对读数（Δ29 ms），是本轮唯一有实证的一条；
  但票面要求的是「本票 focus 层没有候选接线缺口」，而它的切片夹具覆盖还没做。
- **#204**：`Play_ENM_Tarnisher_Seeking_01` 有多次成对读数（Δ11 ms），同上。

## 本轮实际交付

1. 通用捕获通道（全局 prefix + `ZeldaChargeBehavior.BeginState` 按实例捕获）。
2. 两条事件的原生双端成对读数。
3. **一处证伪**：#175/#189/#192 资源卡上唯一的直调来源被 `enableShadowTrail=false` 关掉，
   #214 的行为集里没有任何直调来源。
4. 撤掉上一轮加的 `DashBehavior` prefix——它永远不会命中，属于为不存在的路径加代码。

## 四张票的原生用例（窗口 `goal-20261103-i372r6`）

上一节说静态证伪不足以勾选，因为票面要求「跑本用例」。本轮跑了。

名单：`roster-372-static.tsv` = Cultist(#175) / BulletShark(#189) / Sunburst(#192) / Chicken(#214)，
四具各 `dwell=25`，`-FloorProgression -ProgressionFloors 2 -ProgressionSeconds 220`。

```
ROSTER end role=A entries=4 spawned=4 missing=0 killed=3 erased=0 tc=106340171
  … scriptAudioCaptured=109 scriptAudioSkipped=0
```

**这改写了上一轮的判断。** 上一轮说"这三具资源卡上的直调来源被 `enableShadowTrail=false` 关掉，
所以本来就没有声音"——那条 `DashBehavior` 的确实不会发，但这一窗里四具合计被捕获了 **109 条**
脚本直调音效：

```
id=60 event=Play_WPN_gun_shot_01     （7 行明细，计数在汇总行的 109 里）
id=60 event=Play_WPN_gun_reload_01
```

`id=60` 是第一个生成的 Cultist（`ROSTER-SPAWN idx=0`）。这两条来自 `AIBulletBank.PostWwiseEvent`
→ `AkSoundEngine.PostEvent`（`decompiled/AIBulletBank.cs:465-475`）——**正是本票 focus 层要的
那种「脚本直调音效」**，而且已经被通用 prefix 捕获、经 0xBF 发到客机（客机该窗收到 2249 个
0xBF 包，共 445394 字节）。

### 但仍然不勾，因为判据数据不足

- 捕获全部来自 `id=60`（Cultist）。BulletShark / Sunburst / Chicken 三具在该窗内**没有**任何捕获。
- 这不等于"它们本来就没有"——只等于"这 25 秒里它们没开过枪"。`scriptAudioCaptured=0` 对一个
  没出手的敌人是必然结果，不构成证据。
- 要勾这三张，需要它们各自在窗口里真的开火（像 Cultist 那样），然后再看有没有对应捕获。
  本轮的名单只是驻留 25 秒，没有驱动它们攻击。

### 本轮这条通道的实际增益

`AIBulletBank.PostWwiseEvent` 这条路**本来就在全局 prefix 覆盖范围内**（prefix 装在
`AkSoundEngine.PostEvent` 上，`PostWwiseEvent` 最终调它）。所以这 109 条捕获不是新代码带来的，
而是证明这条通用路径对小怪射击音效确实生效——这是本轮唯一新增的、关于该通道的正面证据。
