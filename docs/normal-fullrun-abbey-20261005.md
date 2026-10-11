# Ordinary Abbey Route: Offline Verification

Status: candidate route, not a completed live run. No game was launched or
formal plugin deployed during this verification. Boss Rush remains an optional
boss-visual test, not a replacement for this ordinary-play route.

## Existing Entry Point

`tests/run_real_play_probe.ps1 -FullRun -FullRunRoute Abbey -FloorCount 5 -PrimaryDisplay`
selects the existing runner's seven-world route. Without `-LaunchGame` this
command only compiles and stages the probe.

| World | Main Chapter | Native Scene | Departure |
| --- | --- | --- | --- |
| 1 | 1 | tt_castle | Fireplace entrance to sewer |
| 2 | 1 | tt_sewer | Elevator, after natural crest collection |
| 3 | 2 | tt5 | Crest altar to Abbey |
| 4 | 2 | tt_cathedral | Old King, then elevator |
| 5 | 3 | tt_mines | Elevator |
| 6 | 4 | tt_catacombs | Elevator |
| 7 | 5 | tt_forge | Native final route and chest interaction |

Mainline remains five worlds. Each world retains the existing native readiness,
generation-authority, layout and static-object agreement checks. Hidden
departures use normal walking and bound native input, not direct load calls.
The route cannot manufacture a crest, force a door open or bypass crest damage.

## Counterexample And Repair

The extracted `FinishFullRunBossExits` method accepted seven generic PASS rows
without an Old King row. The pre-fix test failed with:

`FAIL Abbey egress cannot pass without Old King`

Evidence: `build/fullrun-navigation-20261005-024809-853/result.log`.
This is an aggregate evidence-validation defect. The running combat path already
checked the cathedral boss name; this counterexample does not prove that the
entire live runner could bypass that earlier check, or explain the user's door
failure.

Finalization now also requires the selected route's world count and the
cathedral world's `OldBulletKing_Room_01` egress record. A missing, duplicate,
interrupted or wrong-world record cannot cover the required exit.

## Frozen Verification

- `build/fullrun-navigation-20261005-025419-185`: 445 actual-method checks,
  135 targeted mutations rejected; `nativeUnityExecution=false`.
  Six frozen inputs and the generated extraction matched their SHA256 manifest;
  all six frozen inputs also matched current files.
- The route additions contribute 42 checks and 14 mutations. They exercise
  ordered scene/chapter/world/departure mappings, unknown-route rejection,
  missing/PENDING/invalid stage outcomes, boss-revisit evidence, and seven-world
  egress including Old King in the correct world.
- Coroutine wiring, normal-input usage and forbidden direct mutation are
  source-contract checks, not executed native coroutine or physics tests.
- `build/fullrun-ending-20261005-024950-690`: 52 checks, 13 mutations rejected.
- `build/fullrun-bindings-20261005-024950-902`: 21 checks, 7 mutations rejected.
- Abbey compile: `build/real-play-20261005-025239-349/result.json`,
  `COMPILE_ONLY`, `launched=0`, `expectedWorldCount=7`.
- Mainline compile: `build/real-play-20261005-025419-274/result.json`,
  `COMPILE_ONLY`, `launched=0`, `expectedWorldCount=5`.

The navigation runner now stores compiler warnings in per-case compile logs
and records the baseline check count in `summary.json`. Warnings are retained,
not suppressed or treated as successful mutation detection.

| Current Input | SHA256 |
| --- | --- |
| tests/RealPlayFullRun.cs | 450D1ABF95154CC46C5FD24AD5FE30C818CD45DEA8C552704AE05FE85FD0E563 |
| tests/RealPlayCombat.cs | 1E9A9E50FD6F64313993C3674963D49F377CF95DAA2E554339ED18FCE9EE228E |
| tests/RealPlayProbe.cs | 86FA4597B3596D6A861AA097F6AC80F8CCAD1BE0897223CC71E754858544D6F4 |
| tests/run_real_play_probe.ps1 | B1A6F431279757C276F901A4CA46A82910EEE5FC814FD0924E0A3F346F2A199F |
| tests/FullRunNavigationTests.cs | 69802841A5B807687EDF3840343F2FC557C3FFA60B6BC54776241F6B6230ED42 |
| tests/test_fullrun_navigation.ps1 | 7641A90D7761192FC19832755A8466A3AB1E6A6F0935E4419225850416DDBBFC |

Both compile receipts reference unchanged p100 product DLL
`A580BF37AB20CF4568CC9534DDBB0AE297B9B17441631FB6132BF31B3B729E97`.
Their formal installed DLL hash remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

## Remaining Acceptance

Neither offline checks nor compilation prove an available one-kick fireplace
layout, sufficient natural keys, native water/extinguish/collision behavior,
crest survival, synchronized altar consumption/opening, native hidden-floor
loading, Old King combat/actual egress, or final settlement. Those require the
same frozen batch's live evidence from every peer.

Item Pedestal-specific capture and claims, all NPC/special-enemy/performance
scenarios, incompatible-route multi-run orchestration and the full per-task
coverage report remain incomplete. No GOAL task is closed by this document.

## Route-Specific Cooperation Gate (2026-10-06)

The later Mainline cooperation fixture previously also selected the castle,
Gungeon and mines bosses during Abbey. Its intentional Gungeon downing would
destroy the naturally collected crest before the altar. Ordinary crest damage
must remain native; the test must not create that incompatible forced scenario.

`tests/RealPlayFullRunCoop.cs` now requires
`FullRunRouteName == "Mainline"` in `FullRunCoopRoomPending`.
All four Mainline rescue cases and ordinary sharing remain unchanged. Missing
Abbey rescue rows explicitly remain UNCOVERED with the Mainline-only reason.
This does not protect the crest against ordinary combat damage.

The old actual method failed `FAIL: Abbey has no scripted downing: tt_castle`
in `build/fullrun-coop-20261006-004543-595/`.
The corrected method passed 459 checks and 83 mutations in
`build/fullrun-coop-20261006-004739-593/`, `nativeUnityExecution=false`.
The updated fixture also compiled against the native assemblies in
`build/real-play-20261006-010700-916/`; that was Mainline configuration,
COMPILE_ONLY and launched=0, not an Abbey live result.

Round38's same-seed natural barrel was off the current one-kick north path
before the fireplace route and no longer present afterward. A compatible
native-input barrel route and all subsequent Abbey conditions remain unproven.
Do not launch the unchanged route just to repeat this known precondition gap.
Commands, input requirements and future Boss Rush documentation are maintained
in [the test script guide](test-scripts-guide.md).

## 第43轮候选：原生下水道入口（2026-10-06）

第42轮天然运桶、灭火、开关和双端实际进入隐藏房间均已通过，但随后活动对象查找报
`FULLRUN native sewer entrance exists`。这不证明场景不存在入口，也不证明房间裁剪是原因。

只读工具 `tools/inspect_sewer_assets.py` 使用 UnityPy 1.25.4，结果保存在
`build/sewer-assets-20261006.json`。扫描四个原始资源包的类型树，无解析失败；
`base_castle` 的 `CAB-c15ca8ba7c76d9c27e04d7347b815f72` 中，
pathId `6252418923529866082` 是 `GungeonSewersExit` 的
`SecretFloorInteractableController`：`targetLevelName=tt_sewer`、
`IsResourcefulRatPit=1`、`GoesToRatFloor=0`、2×2、两把 WorldLocks、activeSelf=true。
这是零售预制体配置证据，不是第42轮运行实例或激活状态的证据。

原生 `SecretFloorInteractableController` 的坑洞模式对交互距离返回1000；
两锁均解开且动画结束后，Update 才移除原生坑洞防跌落状态。
触发器给角色赋 `LevelToLoadOnPitfall`，普通角色走入后由原生跌落流程换层。
因此原夹具“解锁后再对入口按交互”不适用于该预制体。

候选只改测试夹具：
- 从当前 DungeonData 的房间层级读取入口，包含未激活子对象，记录原生配置；
  拒绝旧世界、错误房间及多个不同入口，不从资源预制体补实例，不主动激活。
- 实际走进房间后要求入口已激活；每把锁使用原生绑定交互，
  提交屏障后等待12秒解锁及动画完成，再等待本端2×2坑洞确实开放。
- 主机先走到原生可达地面，再以不超过2.5单位的短程方向输入走入该坑洞；
  检查原生 `IsFalling` 和目标层赋值，40秒期限不延长。
  不写位置、速度、地形、锁、跌落目标，不直接调用加载。
- 审查发现原 `SuspendFullRunInput` 仅在输入锁开启时释放，
  不能保证普通超时／异常的清理。该段现在捕获自己的角色引用，
  每次等待、退出和 Dispose 都释放夹具输入，保留原生输入锁及战斗生命周期。

`build/fullrun-navigation-20261006-042535-038/summary.json`：
707检查、226变异全部通过，`nativeUnityExecution=false`。
新增36检查及14变异覆盖查找、原生锁／动画／地形／房间、目标层、短程路径、
原生跌落证据及正常／失败／取消输入清理。引擎、输入及加载边界仍是替身。
首轮变异暴露墙体反例同时越过距离上限，已改为上限内的墙体样本；
未放宽运行时检查，历史失败产物保留。

`build/real-play-20261006-042626-410/` 原生程序集编译通过，
COMPILE_ONLY、launched=0、Abbey七世界、原种子892748981及原存档、
PrimaryDisplay、bounded/source/single/glcore/room/window。
产品SHA256仍为 `9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC`，
fixture为 `AEBABE8FFF2CF1874E0148F14AC7306FC8D05A08A727D08111EEF0C0A2F2EC68`。
进程列表为空，收尾和只读存档审计均无失败；未启动游戏，因此帧率、网络、
卡顿与稳定性未采集，不能写零或据此通过实机验收。

OMP本次只读原生流程审计已accepted succeeded后释放；回收列表为空，
累计released=8。其坑洞流程由主代理核对源码及原始资源，
候选实机状态和无证据的生成条件推测未采纳。没有新的任务关闭。

## 第43轮结果与候选状态（2026-10-06）

冻结 `build/combined-live-abbey-sewer-pit-20261006-043004-453/`，1184项输入；
实机 `build/real-play-20261006-043101-623/` 已结束FAIL，session66615退出1。
天然桶先被原生爆炸破坏，壁炉四项均UNCOVERED；随后客机在共享奖励
net=3的台座交互行走阶段超时。下水道查找、开锁、坑洞行走均尚未执行，
不能把前置失败记为下水道候选失败或通过。

奖励台路径失效修复及720检查／232变异、台座66／24和原生引用编译，
见 `normal-fullrun-pedestals-20261005.md` 的第43轮增量。
桶的实际原生爆炸／客户端回放及OMP主审边界、进程和存档审计、
运行体验数据，见 `normal-fullrun-fireplace-20261005.md` 第43轮增量。
原入口资源证据、原生两锁和坑洞流程检查保留，不绕过前置直接加载。
本轮不新增关闭项，完整目标仍为83项、已关闭9项、开放74项。

## 第55轮：原生第一锁主机成功，客机超时

`build/real-play-20261006-092939-723/`最终FAIL，session39976退出1：
`PROBE_FAILED B: FAIL combat progression incomplete; FAIL System.TimeoutException: FULLRUN sewer lock unlocked on this peer`，
栈为Wait d__2到Start d__a。双端天然壁炉四项PASS并实际进入
Castle_Special_SewersEntrance_01，第一层Boss及领奖流程完成后找到原生两锁入口。

A/realplay.log3556～3565：实际房间内入口激活，Lock1#-80944，
516.80秒原生最近交互准入，516.95秒输入提交屏障，
517.48秒本端已解锁且动画完成，等待sewer-lock-0屏障。
B/realplay.log4331～4337：483.26秒房间就绪，484.40秒观察提交，
496.41秒等待12秒后失败。第二把锁、坑洞放行、跌落及下水道加载均未执行；
不是以第二锁钥匙不足解释本次已经观察到的第一锁双端差异。

### 已证代码缺口与候选

原生`InteractableLock.Interact(PlayerController)`在正常有钥匙分支直接
写`IsLocked=false`、调用OnUnlocked、按原规则扣钥匙并播放解锁动画，
不调用ForceUnlock。旧`InstallDoorLockHooks`只给Interact安装客户端分流前缀，
解锁后置观察仅安装到ForceUnlock；主机原生普通交互因而漏掉发布。
初始快照发送完即结束，不是持续轮询补救。第55轮两端均有6/6安装日志，
这个计数不能证明被遗漏的方法已观察。

产品`src/EtgMultiplayerDoorLock.cs`现为Interact安装
NativeLockInteractPrefix/Postfix：前缀保存主机会话、同步开启、非回放、
NORMAL、未抑制／未损坏、原来锁住且本地主角的资格，再沿用原客户端分流；
后缀只在观察到解锁后经原发布路径广播。原生钥匙消费、回调、动画保留；
不直接调用Interact／ForceUnlock、不写锁状态／钥匙，不扩大到特殊钥匙模式。
断会话、角色变化、回放及同步关闭仍受后置守卫约束。

离线`build/native-lock-interact-20261006-094642-519/result.json`
31检查／9变异PASS；`build/native-lock-interact-20261006-094720-174/`
恢复旧安装器后命中`FAIL: host native interaction publishes once`。
用实际抽取的原生Interact／ForceUnlock核对扣钥匙、重复／无钥匙、
无限钥匙、两锁、特殊模式、客户端请求及回放；Harmony、Unity和网络边界为替身。
`build/pressure-door-state-None-20261006-094750-809/`相邻193检查PASS。
`build/native-lock-binary-20261006-095145-603/result.json`9项当前程序集
元数据／IL核对通过，不等于Harmony安装或网络运行。
前一次结构检查误以为IsLocked是属性setter；实际为`stfld IsLocked`
且前指令`ldc.i4.0`，修正检查后核验相同DLL哈希，原失败目录095039-088保留。

BuildOnly未部署，新产品SHA256
`F5A27F25AFA670090EA7A7C330D70F8C24826DF0074F8AC6731E3B62B634FE98`。
`build/real-play-20261006-094932-349/result.json`原生引用编译通过，
COMPILE_ONLY、launched=0，fixture
`787A08C1D45AEDC2068AF7756F73FDE92BCD2A87708D5A3FD1D247686A31F023`。
此轮没有运行帧、网络或卡顿数据，不能写零或性能PASS。
第56轮统一批次继续桶／领奖／两锁／坑洞和七世界Abbey，配置及期限不变。
新锁发布仍待实机，完整目标保持9关闭／74开放。

### 第55轮身份、收尾与体验

冻结`build/combined-live-abbey-blocker-repeat-20261006-092931-292/`1187项。
旧产品`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`；
fixture`12A6D106ABCE53DE8DC07231F696C41E379A57797BA2080C60DAC62FFC310DCD`。
正式插件仍`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`。
四GAME/CAPTURE disposed=true、failures=[]、auditsReadOnly=true；
五正式文件unchanged=true。存档只读审计error为空，changed=0、missing=8、
added=4、metadataChanged=3，FORMAL_SAVE_MISSING、SAVE_FILE_SET_CHANGED、
FORMAL_SAVE_METADATA_CHANGED保留，不声称隔离通过。

`experience-20261006-093902-057/report.md`进层后非加载：
A31910帧／68.73FPS，p95/p99 30.56/40.41ms，max340.35ms，
>50/>100ms 259/91，GC重叠251/259；
B36039帧／77.82FPS，25.06/41.74ms，max339.39ms，344/11，GC340/344。
RTT p50/p95/max A90/90/383、B12/12/170ms，接收年龄max777/134，
待收峰值1660/42815bytes，预算用尽峰值10/115，运行时异常相关行均0。
仅本机UDP、glcore/single、room诊断，不替代公网／默认图形／性能ABBA。
