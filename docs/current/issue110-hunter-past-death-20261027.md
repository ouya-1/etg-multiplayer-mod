# #110 猎人过去 BossFinalGuide：双端入场、强化、死亡与退场（2026-10-27）

base = `origin/main` @ `bfe04f3c`；lane = `etgm-110`，分支 `feature/boss-guide-110`。
当前原生候选 = `local/issue4-20261027-150600987-75cb60cf/EtgMultiplayerMod.dll`。
SHA256 = `3AFE97F59F974AA32AEEAF235FBE269790C183C063943885093E5A1C20293653`（`sources=364`）。

**`end9` 已取得双端完整回执：N1–N5 全部达标（含双端 `victorySettlement=True`、
`timeTubeFinished=True`、客机 `dogWarped=True`、`blockedWrites=3` 且未写本地 Past 旗标）。
N3 强化周期的 `buffed/unbuffed` 只在主机侧成立，客机副本无 `behaviorSpeculator`。
音频转 #334。**

## 1. 原生控制器审查

`BossFinalGuideDeathController.OnBossDeath` 同时隐藏 `ChildAnimator`、播放 AIAnimator
状态 `death`（实际根 tk2d clip 为 `die`）、启动死亡协程，并对第二具 AIActor Dr. Wolf
施加 10000 伤害。后续协程等待 clip、保持 1 秒、白闪 2 秒，再调用
`DeathAnimationComplete`、销毁组件并进入 `GuidePastController.OnBossKilled()`。

因此通用反射入口在副本上不安全：

- 不能调用 `OnBossDeath`，否则副本自行伤害 Dr. Wolf；
- 不能调用 `DeathAnimationComplete`，否则重入原生死亡结算；
- 不能只拒绝整段 `OnBossKilled`：那也会丢失 Phantom 对白、玩家/合作角色/狗动作、镜头、
  反向白闪、冻结帧、TimeTube credits 和胜利结算入口。

`GuidePastController.HandleBossKilled` 的前三句才是本端不得自行产生的持久化写入：
`KILLED_PAST`、`TIMES_KILLED_PAST`、`BOSSKILLED_GUIDE_PAST`。

## 2. 当前实现

### 死亡与退场

`src/EtgMultiplayerGuideDeathReplay.cs`：

- `BossFinalGuideDeathController` 在通用反射前进入专用重放；
- 副本播放 `death`、关闭 `top half` 子动画器、保持、白闪、退休；
- 退休后在持久 plugin 上运行原生 `HandleBossKilled` 枚举器，不重写剧情；
- 仅在本次重放的同步 `MoveNext` 内，用三个精确 Harmony prefix 拦截
  `SetCharacterSpecificFlag(PlayableCharacters, ...)`、`RegisterStatChange(...)`、
  `SetFlag(GungeonFlags, ...)`；其它时间客户端的原生结局入口仍拒绝；
- 原生 `WaitForSeconds` 在零时标段转为同墙钟时长的 `WaitForSecondsRealtime`，
  原生 `INVARIANT_DELTA_TIME` 的冻结循环不被改写；
- 独立 Update watchdog 不推进 pending yield；异常/中断清除本段拥有的 `past`/`time tube`
  输入锁、镜头、冻结与零时标；正常进入多人胜利结算则不误恢复结局状态。

### 客机狗表演（本轮新增）

`GuidePastController.HandleDogGoingNuts()` 第一句是 `m_dog.ClearPath()`，而 `m_dog` 取自
`m_guide.companions[0]`（`decompiled/GuidePastController.cs:155-166`）。客机的狗是同伴线
proxy，从不进入 `PlayerController.companions`，因此每个客机 Past 都会在场景自己的过场里抛
`NullReferenceException` 并中断。

当前只在**要解引用的对象确实存在**时才跑原生狗协程（狗实例与其 `behaviorSpeculator` 都在）；
否则返回空枚举器，狗的走位继续由同伴线 0x?? 记录镜像主机。主机侧行为不变。

### 清场期不再新建 GameManager（本轮新增）

`ClearBossState()` → `ClearGuideReplays()` 也会从插件 `OnDestroy` 走到。此前的
`RestoreGuideEnding` 直接读 `GameManager.Instance`，而该 getter 在没有存活实例时会
`new GameObject("_GameManager(temp)")` 并跑 `Awake`（`decompiled/GameManager.cs:351-370`），
于是 Steam 平台接口二次初始化并抛 `Tried to Initialize the SteamAPI twice in one session!`。
现在改为先读 `GameManager.HasInstance`，没有真实实例就直接跳过恢复。

### 结局重放不再把 credits 判成停滞（本轮新增）

原生 `HandleBossKilled` 的倒数第二句是
`yield return StartCoroutine(ttcc.HandleTimeTubeCredits(...))`（`decompiled/GuidePastController.cs:327`）。
Unity 自己跑那条子协程，父协程在那段时间**不会** `MoveNext`；而驱动的停滞判据原本只看
`MoveNext` 是否发生过，于是把正常的 credits 判成 `exit=Stalled`（`end1` 实测
`steps=665 settlement=0`）。现在驱动接受一个"Unity 自有等待"判据，本次重放把 `Coroutine`
指令声明为它：整体预算仍然生效，停滞只看真正应该持续推进的指令。

### 主机可战斗恢复

原生场景把未激活 WolfBot 留为 `IsGone=true`。专用下落被跳过时，实机读数是
`specificFinished=False`、`driverFinished=True`、`GameManager.IsBossIntro=False`，
若等 `m_finished` 就永远不能战斗。当前在通用 intro 驱动完成后恢复 `IsGone=false`
和 `CollideWithOthers=true`，不改变伤害计算或血量。

### 上半身

`EtgMultiplayerEnemyChildAnimWire` 增加 WolfBot GUID → `top half` 注册，使用现有
0xC4 独立子动画通道；记录仍为 32 字节，没有把子动画塞进根 0x10，也没有扩 0x70。

## 3. 共享夹具修正

- Past 路线允许全部 Past 场景；Gunon 保持 `ROOM_D`，其它场景找各自原生场景控制器；
- `fs_guide` 走 `GuidePastController.TargetInteractable` 的原生前置交互，不直接把玩家
  放到竞技场中心，也不直接调用 `PlayerWalkedIn` 或 Buff 方法；
- 战斗目标只有 WolfBot；Dr. Wolf 是观察和权威终态，不作为四次命中的击杀目标；
- 武器是原生 Sniper Rifle（pickupId 49，range=1000/damage=26/speed=200），仍走正常
  Gun/Projectile 碰撞，不直接 ApplyDamage；
- 死亡观察保留移除前的精确副本，并按 `UnityEngine.Object` 判空，避免伪造比较器把
  已销毁对象继续当作有效实例；
- 原生 Phantom 对白通过 `OneAxisInputControl.WasPressed` 的 Harmony prefix 注入
  `InteractAction`（与 `tests/FourPlayerProgressionScenario.cs` 同一条已验证路径），不直接改
  `IsTalking`；
- `fs_guide` 必须以 Guide 为 1P（`-DifferentCharacters`），否则原生
  `GuidePastController.HandleDogGoingNuts()` 在 `m_guide.companions[0]` 上抛空引用；
- 前置剧情的完成判据是 `GuidePastController.m_hasTriggeredBoss`（原生 `TriggerBoss()` 写入），
  不是 `GenericIntroDoer.m_isRunning`——后者在客机恒为 false，因为产品
  `BossAssemblyIntroPrefix` 对 `IsClient` 直接返回 false。

## 4. 离线证据

- `tools/build_review_candidate.ps1 -RetainCandidate`：PASS，`sources=364`；
- `tests/test_guide_death_replay.ps1`：PASS 47 项；
- 夹具原生程序集编译预检：通过后才会启动对应窗口。

这些不是 Unity 原生通过，也不是整票验收。

## 5. 原生窗口与边界

轻量汇总见 `build/issue110-native-log-20261027.txt`（该文件是临时工作证据，不入 Git）。

- `final2b`：真实击杀；A 根 `die` 7 帧并退休；B `clipStarted=1`、`clipSeen=1`、
  `shows=1`、`completions=1`，`childSeq=544`、topClips=2，未写本地 Past 旗标。
  观察器在 `enemyStates` 移除后丢失精确副本，N3/N5 未验收。
- `observe3`：夹具把 bool 当 long，观察器 `InvalidCastException`，无效；
- `observe4`：夹具编译失败，未启动原生；
- `observe5`：伪造比较器让宿主已销毁 actor 继续计数，宿主死亡帧读数无效；
- `ending1`：当前 N5 候选在 B 启动原生退场，三处持久化写入按序拦截；
  原生 Phantom 对白进入，但夹具未推进对白，credits 未到，观察器另有 NullReferenceException。
  不是通过。
- `ending2`：未进入 Past，主机大厅反复“出发已取消”、B 心跳超时；启动/路线失败，不是产品 Past 证据。
- `precut10`：前置对白泵生效（`drSpoken=3`），A 走完前置并进入战斗；B 已到
  `TriggerBoss`，但夹具当时等的是 `GenericIntroDoer.m_isRunning`——客机恒为 false。判据改为
  `GuidePastController.m_hasTriggeredBoss`。
- `precut12`：判据修好后双端都到 `TriggerBoss`。发现两个夹具缺陷（buff 采样在宿主 actor
  销毁后解引用、`fs_guide` 用了没有狗的 Pilot），均已修。
- `guide1`：换成 Guide 后暴露两个**产品**缺陷，见下文两节；runner 判 B
  `RUNTIME_EXCEPTION`。
- `dog1`（`EBCD44AC…`）：只含客机狗修复。双端 `NATIVE_OBSERVED_REVIEW_REQUIRED`、
  `error=-`、无 `RUNTIME_EXCEPTION`。
- `dog2`（`3AFE97F5…`）：加入清场期 `HasInstance` 修复。双端同为
  `NATIVE_OBSERVED_REVIEW_REQUIRED`，两端 `NullReferenceException=0`、
  `SteamAPI twice=0`（此前客机各一次）。A `die=338`、`buffed=1224/unbuffed=4953/wolfBuff=1562`、
  `dogWarped=true`；B `die=638`、`replay completions=1`、`blockedWrites=3`、
  `credits+creditsScrolled+timeRestored=true`、无本地 Past 旗标。
- `end1`（`3AFE97F5…`）：观察窗抬到 120 s 后仍停在 credits 内，且客机重放以
  `exit=Stalled steps=665` 结束——据此定位上文第三条驱动缺陷。

## 6. 关闭条件

### 已取得的双端读数（`dog2` / `end3`）

| 项 | 主机 | 客机 |
| --- | --- | --- |
| 原生前置剧情到 `TriggerBoss` | 是（`precut12` 起稳定） | 是（同一判据） |
| 根 `die` | `deathClipFrames>0`、`lastRootClip=die` | 同样为 `die` |
| `top half` 子动画器关闭 | `childAnimatorOff` 与死亡帧数一致 | 同 |
| 上半身 clip 序列 | `topClips` 覆盖 `bod_*`/`intro`/`hit_front`/`clap_attack` | 同（0xC4 通道） |
| 博士 `buff` 动作 | `buffClip=True`、`drwolf_buff_right` | 同（clip 由子动画通道到达） |
| Buff `10000/4` → `1/8` | `buffed`/`unbuffed` 两段都出现 | 不适用：副本无 `behaviorSpeculator` |
| 博士死亡 | `drwolf_die_left`、`companionKilledLocally>0` | 同 clip，本地不击杀 |
| 白闪 | `fadeMin=0.00 / fadeMax=1.00` | 同 |
| 退休 | `native-body-retired` | `replay-exit completions=1` |
| N5 表现链 | 玩家/狗位移、镜头、冻结、credits、`timeRestored` | 同，且 `blockedWrites=3` |
| 团队胜利结算 | `settlement reached` + `Normal victory entered custom multiplayer settlement` | `settlement reached` → `Victory page intercepted` → 同样进入 |
| 本地 Past 旗标 | — | 未写（`localPastFlag=False`） |

`end3` 客机结局重放：`exit=Completed steps=920 settlement=1 completed=1 aborted=0`。

### `end4`：窗口内取得结算（决定性）

候选 `1904EBE7B4E69E2C431A7D9AE2E90162F39A6F55939C5437005E559055DE4F72`。
观察窗口改为读 `-etgm-boss-presentation-seconds`（592 s），并在结算发生时提前收尾：

- 主机 `HUNTER-OBSERVE settlement reached at=289.9`，`HUNTER-RESULT clip=306
  buffed=1229 / unbuffed=4752 / wolfBuff=1535 companionAwake=2977 error=-`；
- 客机 `settlement reached at=278.2`，`clip=596 shows=1 completions=1 localPastFlag=False error=-`；
- 客机原生结局重放 `exit=Completed steps=875 settlement=1 blockedWrites=3 completed=1 aborted=0`；
- 双端产品日志：主机 15:34:12.391「Normal victory entered custom multiplayer settlement」；
  客机 15:34:10.813「Victory page intercepted on client」后同样「Normal victory entered」。

### `end6` 主机回执（已落盘）

`build/.../end6/A/projectile-instance.json`，`NATIVE_OBSERVED_REVIEW_REQUIRED`：

- N1 `deathClipFrames=312`, `lastRootClip=die`, `topClips` 5 项，`childSeq=455`；
- N2 `childAnimatorOff=312`，博士 5 种 clip（含 `drwolf_buff_right` / `drwolf_die_left`），
  本地击杀计数 170；
- N3 `buffClip=True`、`buffed=1069` / `unbuffed=4854` / `wolfBuff=1381`；
- N4 `native-body-retired`；
- N5 `phantomTalked=True`、`phantomActive/Sprite/SpriteActive=True` 而 `phantomRenderer=False`
  （`HandleBossKilled` 反向白闪前会移除其轮廓渲染器），`dogWarped=True`
  （`dogSource=local-companion`）、镜头/位移/冻结/credits/`timeTubeFinished=True`、
  **`victorySettlement=True`**、`timeRestored=True`。

`end7` 主机回执（`1904EBE7…`）独立复现同一组读数：`victorySettlement=True`、
`timeTubeFinished=True`、`dogWarped=True`、`phantomRenderer=False`（其余 phantom 链为 True）。

### `end8`：双份回执落盘（同候选 `1904EBE7…`）

`HUNTER_FIXTURE_STATUS NATIVE_OBSERVED_REVIEW_REQUIRED`，两端 `error=-`，两份
`projectile-instance.json` 均落盘：

| 格 | 主机 A | 客机 B |
| --- | --- | --- |
| N1 根 clip | `die`，313 帧，`topClips` 6 项 | `die`，584 帧，`topClips` 6 项 |
| N2 子动画器关闭 | 313（与死亡帧一致） | 584（同） |
| N3 强化周期 | `buffClip=True`，`buffed=1069`/`unbuffed=4824`/`wolfBuff=1382` | 不适用（副本无 `behaviorSpeculator`） |
| N4 退休 | `native-body-retired` | `replay-exit completions=1` |
| N5 结算 | `victorySettlement=True`、`timeTubeFinished=True` | 同，且 `endingCompleted=1`、`blockedWrites=3` |
| 本地 Past 旗标 | — | 未写 |

`end8` 唯一未达标的格：客机 `dogWarped=False`，`dogSource=companion-wire-proxy`、
`dogProxyDistance=4`。`AIActor.CompanionWarp` 末尾会 `CorrectForWalls()`
（`decompiled/AIActor.cs:1471-1480`），几格偏移是原生结果，不是同步缺陷；判据改为两端统一
6 格容差后由 `end9` 复核。

### `end9`：全格达标（同候选 `1904EBE7…`）

`HUNTER_FIXTURE_STATUS NATIVE_OBSERVED_REVIEW_REQUIRED`，双端 `error=-`，两份回执落盘：

| 格 | 主机 A | 客机 B |
| --- | --- | --- |
| N1 根 clip | `die`，226 帧，`topClips` 5 项，`childSeq=442` | `die`，460 帧，同一组 `topClips` |
| N2 子动画器关闭 | `childAnimatorOff=226`（与死亡帧一致） | `460`（同） |
| N2 博士 clip | 5 种（`intro`/`move_left`/`move_right`/`buff_right`/`die_left`），本地击杀 110 | 同一组，本地击杀 0 |
| N3 强化周期 | `buffClip=True`，`buffed=1296`/`unbuffed=4236`/`wolfBuff=1522` | 不适用（副本无 `behaviorSpeculator`） |
| N4 退休 | `native-body-retired` | `replay-exit completions=1` |
| N5 白闪 | `fadeMin=0.00`/`fadeMax=1.00` | 同（`fadeSeen=True`） |
| N5 位移/镜头/冻结 | 均 `True` | 均 `True` |
| N5 狗 | `dogWarped=True`（`local-companion`） | `dogWarped=True`（`companion-wire-proxy`，4 格） |
| N5 credits | `timeTube=True`/`creditsScrolled=True`/`timeTubeFinished=True` | 同 |
| N5 结算 | `victorySettlement=True`、`timeRestored=True` | 同，且 `endingReplays=1`/`endingCompleted=1`/`blockedWrites=3` |
| 本地 Past 旗标 | — | 未写（`blockedWrites` 只拦截本端自写） |

`end9` 之后 N1–N5 全部格两端口径均达标；唯一恒不适用的是客机 N3（副本无
`behaviorSpeculator`，产品本身不在客机跑强化逻辑）。

### 收尾窗口（`end5` / `end6`）

多人胜利结算是终结性 UI：进入后不返回游戏，两端不主动退出，runner 就永远写不出回执
（`end4` 因此只有 `realplay.log` 读数）。已让 Past 路线在观察结束后**两端各自**
`Application.Quit()`（`end5` 只加了客机侧，主机仍判 `EARLY_EXIT_OR_INCOMPLETE`）。

`end6`（同候选）已在同一窗口内取得双端 `settlement reached`（A 289.6 s、B 277.3 s）与客机
`exit=Completed steps=910 settlement=1`，但主机 600 s 的 post-kill hold 排在退出之前，
回执仍要等 hold 结束才落盘；`end7` 让主机 hold 在结算后立即结束，用于取得两份回执。
在回执落盘前，结算格只按「产品日志 + `realplay.log` 读数」记，不按夹具回执通过记。

夹具异常、空读数、只到对白、或被 watchdog 中断的窗口均不通过。

音频转 #334；不能用音频延期代替上述任何非音频验收。正式插件未部署。

## 7. 独立核验（2026-10-27，wf-verifier / Opus 5.5，只读静态）

| 断言 | 结论 | 依据 |
| --- | --- | --- |
| C1 专用死亡分支先于通用反射 | confirmed | `EtgMultiplayerBossDeath.cs:133-137` 分支、`:147-164`；`EtgMultiplayerGuideDeathReplay.cs:205-207` 不调 `OnBossDeath`、`:212-271` 自播 death clip 后跑 `HandleBossKilled` |
| C2 三处持久化写入只在本段同步 MoveNext 内拦截 | confirmed | `EtgMultiplayerGuideDeathReplay.cs:55-63`、`:140-143` 与 `:339-344`；`GuideClientEndingPrefix` `:72-81` 对其它客机结局仍拒绝 |
| C3 客机狗 NRE 根因与修复 | confirmed | `decompiled/GuidePastController.cs:155-166`；修复 `EtgMultiplayerGuideDeathReplay.cs:95-138` |
| C4 OnDestroy 期读 `GameManager.Instance` 会新建实例 | confirmed（路径）/ **unverified**（Steam 二次初始化的静态依据） | 调用链 `EtgMultiplayerMod.cs:8186→8199→4718→EtgMultiplayerBosses.cs:1523`，`HasInstance` 在 `:364`/`:421`；静态侧只有 `:416-420` 的注释支持，未核到 `GameManager.cs:351-370` 的初始化副作用本身 |
| C5 credits 需 Unity 自有等待谓词 | confirmed | `decompiled/GuidePastController.cs:327` 嵌套 `StartCoroutine`；`EtgMultiplayerBossNativePresentationDriver.cs:110-119` 只累加 `elapsed`，`:128` 判 Stalled、`:127` 总预算仍生效 |
| C6 夹具用 `OneAxisInputWasPressed` 前缀注入对白 | unverifiable（静态） | `RealPlayBossPresentationHunterPast.cs:144-179` 路径存在，但「不改变产品行为」无法从代码静态证明；需靠原生 `drSpoken=3` 与 `m_hasTriggeredBoss=True` 的行为证据 |
| C7 三处 hold 早退均限定 Past 路线 | confirmed | `RealPlayBossPresentationFixture.cs:1638`、`:1920`、`:1945`，均在 `:1935` 的 `BossFixturePastRoute` 门内 |

无 refuted 项。C4 的 Steam 二次初始化部分不靠静态结论：`guide1` 原生在客机侧实际打出
`Tried to Initialize the SteamAPI twice in one session!`，修复后 `dog2`/`end9` 两端该计数为 0，
这是行为证据而非静态推断。
