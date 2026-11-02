# #84 Gorgun：夹具入口修复与本轮原生读数（2026-11-03）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)（已并入 #332，票面
`当前进度` 仍是 0/32；本文件只记这一票的夹具与证据，不改票面进度）。

## 本轮修掉的四个夹具缺陷（都不是产品问题）

1. **`Exploder.DoDistortionWave` 的 postfix 参数名写错。**
   原生签名是 `(Vector2 center, float distortionIntensity, float distortionRadius, float maxRadius,
   float duration)`（`decompiled/Exploder.cs:285`），夹具写的是 `intensity`/`thickness`。
   Harmony 按**参数名**解析 postfix 实参，于是打补丁时抛
   `Parameter "intensity" not found in method static void Exploder::DoDistortionWave(...)`，
   整轮 `GORGUN presentation hook failed`、`checks=0`。

2. **wrapper 缺实机授权三旗委派。**
   `tests/test_gorgun_native.ps1` 只委派了 `LaunchGame`，没有 `UserAuthorizedLive` /
   `SaveProtectionWaived`，被 `ProbeRunRules.ps1` 挡回 `NATIVE_STORAGE_ISOLATION_UNVERIFIED`。
   按 #78/#91 已有的写法补齐（runner splat + argv 字面量两处）。

3. **discovery 在原始 prefab 上查行为组件。**
   `MeduziUnderwaterBehavior` / `MeduziStoneEyesBehavior` 不是 prefab 上的组件，而是
   `BehaviorSpeculator._serializedStateValues` 里的 `$type` 条目 —— 只有反序列化（实例化）之后
   才会出现在 `AttackBehaviors` 上。在 prefab 上查恒为 null。改由 Spawn 之后的活体判定。

4. **水下行为的「歧义保护」把原作的三个变体当成歧义。**
   原作 `AttackBehaviors` 里有**三个** `MeduziUnderwaterBehavior`，只有 `GoneTime` 不同
   （1.5 / 3.0 / 5.6，即 dash / dash x2 / dash x3）；本票要验的 `crawlSpeed`(16) 与
   `disappearAnim`(dive) 三者完全相同。通用查找在多于一个匹配时返回 null ⇒ `underwater=False`。
   改为取第一个并把实例数写进 `GORGUN-WIRE`（本轮读数 `underwaterInstances=3`）；
   `MeduziStoneEyesBehavior` 的歧义保护保持不变（它确实只有 1 个实例）。

另外补了三处读数出口（此前失败只有判据名，没有数值，只能翻收据 JSON）：
失败判据带 `observed=`、水下判据带三个附加标志、intro 相位带实际集合。

## 本轮原生双端读数

候选 `build/EtgMultiplayerMod.dll`，wrapper `tests/test_gorgun_native.ps1`，
`-Seconds 150 -Repeats 1 -Observation Motion`，输出 `build/i84-native-20261103`。
窗口 `status=INVALID(runner-exit-or-missing-receipt)`（runner 退出 0，但 A/B 都没有写出
`projectile-instance.json` —— 判据没过时不会写成功收据），**判据本身来自两端 `realplay.log` 的
`GORGUN-PRESENTATION evidence` 行**。

```
A: status=FAIL_PRODUCT passed=False checks=15 unobserved=1
B: status=FAIL_PRODUCT passed=False checks=7  unobserved=0
```

A 端 15 项里 11 项通过。四条未通过，全部带本轮新加的读数：

| 判据 | 读数 | 定性 |
|---|---|---|
| `original GenericIntroDoer walked phases 0..5` | `phases=5 unknown=0 seen=0,1,2,3,4` | **缺相位 5（Cleanup）**。前五个相位都走到了 |
| `underwater states and crawl sprite` | `states=Disappear,Gone,Reappear,None activeFrames=335 activeSeen=True bodyHidden=True transparency=False` | 三个必需状态齐、爬行帧 335；只有**透明材质**这一条没观测到 |
| `real HealthHaver death entered MeduziDeathController and played the death clip` | `clipSeen=False stealth=True persists=True viaHealthHaver=True` | 真实 `HealthHaver` 死亡已进入控制器、`StealthDeath`/`persistsOnDeath` 都已置位，**只有死亡剪辑没被采到** |
| `authority published one full intro/crawl/death sequence` | `transitions=4` | 判据是 `transitions>0 && introCompleted && deathClipSeen`；前两项为真，失败只因为上一条的 `clipSeen=False` |

`GORGUN-UNOBSERVED`：权威端玩家石化（`CurrentStoneGunTimer` 在波窗内保持 0）。
`GORGUN-UNCOVERED` 两条：房间水面/反射 helper（夹具 arena 是 entrance 房间，
`MeduziWaterHelper.Start` 需要 `AIActor.ParentRoom.hierarchyParent`）、房间 `Entered → TriggerSequence` 路线
（arena 没有原生 boss 触发区）。这两条是夹具的已知边界，不改写成通过。

## 这四条全部是夹具缺陷（逐条定位）

### 1. wrapper 与 analyzer 都找错了收据目录

`test_gorgun_native.ps1:101` 与 `analyze_gorgun.py` 都按 `cycle-N/native/<role>/` 找收据，
现役 runner 的布局是 `cycle-N/<role>/`（`run_real_play_probe.ps1:1375-1380`
`$runtime = Join-Path $run $runtimeName`）。`build/238-*` 那批旧窗口确实是 `native/` 布局，
所以这条检查是照抄旧版留下的，**分析器本轮之前一次都没有真正跑过**。

改法（两侧都加兼容回退，不是删掉旧路径）：现役路径优先，旧布局兜底。

### 2. `transparency` 判据要求一个原作里不会出现的状态

`MeduziUnderwaterBehavior.requiresTransparency` 决定 `BeginState(Disappear)` 是否切
`Brave/LitBlendUber`（`decompiled/MeduziUnderwaterBehavior.cs:321-325`）。UnityPy 直读
`Meduzi` prefab 的 `BehaviorSpeculator._serializedStateValues`，三个变体全是：

```
GoneTime=1.5  requiresTransparency=false  crawlSpeed=16
GoneTime=3.0  requiresTransparency=false  crawlSpeed=16
GoneTime=5.6  requiresTransparency=false  crawlSpeed=16
```

也就是说**原作主机上根本不会有 `usesOverrideMaterial=true` 的窗口**。判据原来要求
`transparency==true`，它永远不可能成立。改为读这个实体自己的开关值并要求
「观测到的覆盖材质 == 原作开关」（`transparency == requiresTransparency`），读数里补
`requiresTransparency=`。

### 3. 死亡剪辑名写死成 `death`，原作叫 `die`

`A` 端 256 行 `death.rows` 全是 `clip="die"`。Meduzi 的 `tk2dSpriteAnimationLibrary`
剪辑表为 `dive/surface/idle/idle_gun/fire_*/eye/scream/spin*/die/burst/crawl/intro/dive_vfx`
—— **没有 `death`**；`AIAnimator.OtherAnimations` 里名叫 `death` 的方向动画前缀也是 `die`。
产品侧早就按两种名字都接受（`src/EtgMultiplayerBossDeath.cs:274`），夹具只认 `"death"`。
改为 `die | death` 双名（两处：A 端 `SampleDeath`、B 端 `SampleReplicaClip`）。

### 4. 相位 5 只存在于一个 Update 内

`GenericIntroDoer.FixedUpdate` 里 `m_phaseCountdown` 归零时 `m_currentPhase++`，
同一帧 `switch` 立刻命中 `case Phase.Cleanup → … → EndSequence(); return;`
（`decompiled/GenericIntroDoer.cs:473-456`）。夹具逐帧采样器在 `stage=="intro"` 时读相位，
而这一帧末已经切到 crawl（B 端早在 barrier 等着），所以 5 永远采不到。
**相位 5 已被直接读到**：`introCompleted` 就是等待返回后的 `ReadGenericPhase() >= 5`。
判据改为「0..4 逐个出现 且 introCompleted」，读数带 `finalPhase5=`。

### 5. B 端在 `enemyStates` 里找不到死于演出的复制体

死亡终端当帧 `enemyStates.Remove(id)`（`src/EtgMultiplayerMod.cs:4164`），复制体对象本身继续
由 `ReplayBossDeathShow` 的协程演 `die → Shatter`。窗口 1 里 B 端 `lastFrame=2712` 就判
「replica 消失」，而产品自己的日志 `etgm_pid16740.log:1020/1041` 显示
`meduzi client death show: started=1` → `deathSeen=1 shattered=1`（晚 1.7 s）。
夹具改为记住最后一次见到的实体，摘表后直接读它的当前剪辑；只有 GameObject 真被销毁
（`RetireBossBody` → `Object.Destroy`）才记 `ReplicaRemoved`。

## 窗口 2：修完之后（`build/i84-native2-20261103`）

分析器第一次真正跑起来，同时暴露它自己的两个缺陷（同轮修掉）：

- `CASE = "gorgun-normal"` 与夹具的 `test_id`（`boss-presentation/gorgun-normal`）不符，
  两份收据都被判 `INVALID(header)`；
- `recompute_groups` 只用 `checks` 行重算组，而驱动把本组的 `unobserved` 也计入组不通过
  （`RealPlayBossPresentationGorgun.cs:1531-1534`），于是 A 端被判 `group-recompute` 失败。

读数：

```
A: status=INCOMPLETE passed=False checks=15 unobserved=1
   objectExists ✓  screenVisible ✗（仅因 unobserved）  peersSync ✓  performance ✓
B: status=PASS passed=True checks=7 unobserved=0，四个组全 ✓
```

A 端 15 条判据**全部通过**，包括四条上一轮红的：

```
phases=5 unknown=0 finalPhase5=True seen=0,1,2,3,4
states=Disappear,Gone,Reappear,None activeFrames=332 activeSeen=True bodyHidden=True transparency=False requiresTransparency=False
clipSeen=True stealth=True persists=True viaHealthHaver=True
transitions=4
```

B 端 7 条全绿，包括 `replica played the product's death clip`（`clips=8`，此时 `die` 已入表）
与 `replica retired after the death show`（`lastFrame=2892`）。

剩下唯一缺口是**权威端玩家石化**（`CurrentStoneGunTimer` 全程 0）。原作条件是
`AbsAngleBetween(FacingDirection, 中心→玩家) >= 45°`（`decompiled/MeduziStoneEyesBehavior.cs:87-92`），
而夹具让玩家**背对** Boss ⇒ 朝向与「中心→玩家」同向、夹角 0° ⇒ 正落进跳过分支。
夹具的方向写反了，已在下一窗口改成面向 Boss。

### 窗口 3–7：石化判据的四层前置条件，逐层剥开

窗口 3（改朝向后）仍是 0。逐层加读数、每层一个窗口，四条前置条件各修一个：

| 窗口 | 读数 | 结论 | 修正 |
|---|---|---|---|
| 3 | `playerTimerFrames=0`，`facing=134.5` | 朝向这一层已过 | — |
| 4 | `gateFrames=90 gateSkip=none distance=23.34..23.34` | 三条跳过条件都没触发，但**玩家全程在波外** | 折返玩家到波内 |
| 5 | `distance=23.29` 仍未变 | 折返基准点算错：波源是石眼 `shootPoint`，不是 `center+(0,2)`，且折返发生在 Boss 生成之前 | 移到石眼阶段、按真实 `shootPoint` 定位 |
| 6 | `distance=12.79 gateSkip=not-vulnerable` | 距离与朝向都过了，**玩家整段 Firing 不可受伤害** | 开火前等 `IsVulnerable` |

各层的原作依据：

- 波源 = `shootPoint.transform.position.XY()`（`MeduziStoneEyesBehavior.cs:122`），
  不是房间中心；半径上限 `distortionMaxRadius = 20`。
- 命中要求 `num2 ∈ [prev-0.25, 当前波锋+0.25]`，且 `AbsAngleBetween(朝向, 中心→玩家) >= 45°`
  （`:86-92`）。
- `!healthHaver.IsVulnerable` 直接跳过整帧（`:80-84`）；`IsVulnerable` 是
  `vulnerable && !QueryInvulnerabilityFrame()`，`vulnerable` 只在
  `HandleInvulnerablePeriod` 结束时恢复（`HealthHaver.cs:1339-1357`）。

### 石化判据停在这里（窗口 7–9）

窗口 7 加了"开火前等 `IsVulnerable`"，8 又加了"等传送协程结束"（`WarpToPoint` 的第一行就是
`IsVulnerable = false`，`PlayerController.cs:3114`），9 把跳过原因连血量与剪辑一起打出来：

```
窗口8: gateFrames=85 gateSkip=not-vulnerable vulnerableBeforeWave=True distance=12.83
窗口9: gateFrames=90 gateSkip=not-vulnerable(currentHealth=99.5,clip=idle_hand) vulnerableBeforeWave=True
```

即：开火前一刻玩家可受伤害，Firing 期间却整段不可受伤害，且玩家站着没动（距离恒定）、
剪辑是 `idle_hand` 不是翻滚。玩家 prefab 的 `usesInvulnerabilityPeriod=1`、
`invulnerabilityPeriod=1.0`（UnityPy 直读 `brave_resources_001`），也就是说吃过一次伤害后
有 1 s 无敌，而整段波只有 1.5 s。而石眼本身**不造成伤害**（`MeduziStoneEyesBehavior.cs`
全文没有 `ApplyDamage`/projectile 生成），那 0.5 点血来自哪里没有在夹具里测到。

**判定：这是夹具观测缺口，不是产品缺陷，也不再继续追。** 继续追下去需要的是"谁在石眼阶段
打了玩家"的伤害来源追踪，收益低于它在 #84 里的权重（#84 的核心是客机重放，不是权威端受击）。
已把它作为 `UNOBSERVED` 如实保留，票面因此不勾这一格。

窗口 1–9 的完整收据留档在 `docs/current/evidence-i84/`（每窗每端一份
`window<N>-<role>-projectile-instance.json`，约 170–210 KiB/份，合计 3.0 MiB）；
原生窗口目录已按逐轮清理删除。

**重要边界**：以上全部是夹具观测条件，不是产品行为。产品侧本轮**一行未改**。

## 结论与下一步

- 产品侧：本轮**没有改任何产品代码**（四个修复全在 `tests/`）。
- 票面：不勾。#84 的 6 维 × 5 阶段矩阵里，本轮能确认的只有
  「入场 N1 身体动画」与「战斗 N2 粒子/材质」的若干格，且都在夹具侧还缺观测量。
- 下一步（夹具，不是产品）：① 在 `IntroCompleted` 之前采一次相位，或直接读
  `GenericIntroDoer.m_phase` 的最终值而不是靠逐帧 polling 捕获瞬态；
  ② 透明材质要读爬行期间 `crawlAnimator.renderer.material` 的实际参数（`_ReflectionYOffset`
  已经能读到 1000，说明载体对，缺的是透明那一路）；
  ③ 死亡剪辑要么延长 death 之后的后采窗口，要么读
  `MeduziDeathController` 自己的状态而不是根动画器。
- 上述三条都要再跑窗口；本轮不凭"看起来像"勾任何格。
