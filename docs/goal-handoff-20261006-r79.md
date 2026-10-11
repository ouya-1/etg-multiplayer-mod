# 第79轮后跨会话接续

更新：2026-10-06，用户要求生成新会话Goal提示词，然后暂停来源会话。
这份文件记录交接时事实，不是已完成全部任务的声明。新会话收到用户接续目标后独立继续，不继承旧预算，不等待来源会话。

## 总目标和阅读顺序

继续完成 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod` 联机Mod，直到 `GOAL.md` 全部仍适用开放要求都有匹配范围证据。不是仅修乌鸦、仅完成Boss Rush、仅五层通关。

1. 根 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\AGENTS.md`。
2. 本文件，当前项目 `GOAL.md`、`tests/goal-audit.json`、`docs/test-scripts-guide.md`。
3. 原目标 `C:\Users\17559\AppData\Roaming\orca\codex-runtime-home\home-bili\attachments\885da00c-e961-4f10-98e6-70958b4f3d2e\pasted-text-1.txt`。
4. `GOAL_HISTORY_2026-10-06_before_priority_cleanup.md` 第3节全部详细验收要求。其旧状态和优先级不是现行指令，详细范围仍适用；SHA256 `3FE4E9B4B9523339A3B9F93632B0994CE500FEDA9654C578559E59F3F23019E7`。
5. 按当前问题读 `docs/bossrush-batch-20261006.md`、相关测试和原始证据。`docs/goal-handoff-20261006.md` 等旧交接仅作历史，不能从第65/66轮重启。

全83项源码／证据盘点已做，不重做整轮盘点。当前83项稳定ID／顺序，16接受、16候选待回归、36局部、14证据缺口、1停止研究，即67开放（含SAFE-01停止项）。本次没有新关闭大项。
当前GOAL第1.0节顶部和机器清单已补第79轮；下方旧段落或旧批次文档中的“第78轮候选未实机”已经过时，不能据此重跑第79轮。

## 最新用户要求

- Boss Rush是为了修复普通玩法的Boss不同步。产品修复必须在共享路径生效，不能只在诊断路由生效；普通玩法仍是主验收。
- 多截图并实际查看不同步；及时删除普通连拍和重复副本，只留少量问题配对、时间和哈希。未检查图删除不等于视觉验收。
- 用户明确指出的是**主机Gatling Gull Boss死亡后，尸体被鸦群吃掉；客机缺少该过程**，不是玩家死亡。第79轮已配对证实，尚未修代码。
- 目录全解锁存档已提供，双端测试均使用其副本。原生付款真正尝试第72/73/74轮三次失败（货币不足），用户授权此后**仅测试**跳过付款。继续显式 `-BossRushSkipPayment`，不再重复付款三次；付款仍未验收。登梯、战斗、换层、胜利仍原生。
- 水桶／灭火已接受，不再专项检测。Mainline实际调用链已移除受控水桶和天然桶／壁炉绕路，旧 `WaterFixture` 参数会被拒绝。Abbey原生前置独立保留，不能借此重开水桶。
- 旧换层卡死第67轮Weak80未复现，已丰富日志，按用户要求关闭LOG1003-08、LOG1004-03、LOG1005-05。不再加仅复现加载的Direct轮次。LOG1002-09菜单重连／失败退出仍开放。
- SAFE-01停止研究，隔离没有被证明；不要重启隔离研究或把审计差异说成隔离通过。pi由用户管理，不轮询。

## 当前运行身份

- 当前候选 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\EtgMultiplayerMod.dll`：
  `7C490A4CB7D400AF5527742ECE659340C2E292BF756C132A56A5C6E1287D3207`。
- 正式 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\plugins\EtgMultiplayerMod.dll`：
  `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`，未部署。
- 协议106；主机恢复格式10、客户端日志格式10。FullRun产品身份门禁保留。
- 输入 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\全解锁存档\SlotA.save`：
  `828EA95C14B60367BB18EFF46BD532DA1DE260CE277034E1991F9C970D81E8D9`，原件未改。双端源／快照／目标收据在每轮 `explicit-save-inputs.json`。
- 第79轮冻结 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\bossrush-batch-20261006-204713-726`，1266源码／2存档输入，启动前校验source及snapshot。新编辑必须重新冻结，不追改旧manifest。
- 第79轮运行 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\real-play-20261006-204734-046`。
  夹具SHA256 `F0093A2803A23145ECC47770FFABBB98100CD5FF1B85AC77A3529D04D0A15ABC`。
- 旧exec24638已exit1；A29996／B33576及2捕获助手共4所属进程已disposed，无清理错误。交接时没有EtG进程，没有活动worker。不要恢复／轮询旧session或重发旧任务。
- 来源会话只做了交接文件、机器清单和截图清理，没有在第79轮后修复产品或夹具，不存在未运行的Gull修复。

## 第79轮事实

`result.json` 为FAIL：

```text
PROBE_FAILED B: FAIL combat progression incomplete; FAIL System.InvalidOperationException: FULLRUN boss exit follows the cleared room's native connection
RealPlayProbe+<WalkFullRunBossExitRoute>d__1d6.MoveNext
RealPlayProbe+<Start>d__a.MoveNext
```

`B/bossrush-bosses.tsv` 六行PASS：
第一层 `GatlingGullRoom05`、`BulletBrosRoom01`、`BulletKingRoom01`；
第二层 `BeholsterRoom_AG&D_04`、`BashelliskRoom01`、`MeduziRoom01`。
前五个离场有 `B/boss-egress.tsv` PASS；Meduzi离场连接检查失败。
主机末尾549.41s仍在Meduzi原生离场寻路，目标Exit_Room_Basic，不能把客机失败直接认定产品门锁。

这证明当前停用副本修正越过了第77/78轮双子清场阻塞，不证明所有Boss、正常玩法或五层通过。

审计：`process-finalization.json` 4所属进程清理无错误；`formal-files-after.json` 正式5文件不变；
`save-after-audit.json` changed0／missing4／added4／metadataChanged3。
保留 `FORMAL_SAVE_MISSING`、`SAVE_FILE_SET_CHANGED`、`FORMAL_SAVE_METADATA_CHANGED`，不得抹掉或称隔离PASS。

体验报告：
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\real-play-20261006-204734-046\experience-20261006-205716-322\report.md`。
同目录 `summary.json` 是结构化证据。
载入后A33808帧／72.34FPS，p95/p99=26.12/37.99ms，max153.91，>50/100ms=291/64，GC0=276；
B37448帧／79.86FPS，21.95/51.55ms，max109.70，380/4，GC0=365。
RTT p50/p95/max A102/109/453、B12/187/187ms；内核队列峰值2135/57537字节，接收预算耗尽累计峰值17/87。
整房A360有效1无效，B394有效0无效，角点失败0；有效强化动作0，不是ABBA／默认配置／公网性能验收。
扫描运行时异常行0、Windows故障查询完成，不抵消夹具FAIL。

## 截图证据与清理

第79轮已删除2198张普通／重复／联系表PNG，880.87MiB；仅保留3组共6张已查看原图。
清单 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\real-play-20261006-204734-046\screenshot-cleanup.json` 记录每张路径、哈希、操作、检查标记。
两角色 `captures` 的PNG副本全删，JSON、JSONL、敌人／弹幕元数据和日志全部保留。删除的未逐张图不算检查通过。
一次性 `build/cleanup-r79-captures.ps1` 已执行，拒绝覆盖既有收据，不要重跑。

以下相对第79轮目录：

| 主机A | 客机B | 观察 |
| --- | --- | --- |
| `A/bossrush-frame-w1-r0-041.png` | `B/bossrush-frame-w1-r0-043.png` | Gull战斗中A整房、B放大中心且Boss不在取景内。20:50:32.158/.164 HUD；实际捕获12:50:32.2207827Z/.2132689Z，不能仅以request时间对齐。产品／夹具原因未证。 |
| `A/bossrush-frame-w1-r0-063.png` | `B/bossrush-frame-w1-r0-065.png` | 同一capturedUtc `2026-10-06T12:50:52.2175882Z`，主机鸦群出现，客机只有尸体。 |
| `A/bossrush-frame-w1-r0-075.png` | `B/bossrush-frame-w1-r0-077.png` | capturedUtc12:51:04.220358Z/.2213574Z，主机尸体消失、客机仍留尸体。 |

中间原图曾检查过的A069/B071也同样支持差异，已删，不再假装仍有原图。
鸦群阶段配对元数据 `review-latest-pairs.json` 保留，包含已删除原图的历史引用。前三个保留对的捕获序号分别A61/B58、A87/B83、A101/B97，对应 `A/captures/000061.json` 等。
`bossrush-frames.jsonl` 是请求时刻，`captures/NNNNNN.json` 的capturedUtc、requestAgeMs才是助手实际捕获信息；请求敌人元数据不等于图片完全同一帧。
`build/review-bossrush-captures.ps1` 是配对分析工具，不是游戏运行器。使用 `ConvertFrom-Json -DateKind String` 保留亚秒；已有删除证据不要用其重建不存在的帧。新轮可边看边清理。

## 立即下一步

### 1. 修Gull死亡演出缺失

已查到原生链，不必重新猜“玩家死亡”或只查GatlingGullDeathController：

- `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled\GatlingGullOutroDoer.cs:11`，`Start()` 注册 `BossKillCam.hackGatlingGullOutroDoer`。
- 同文件 `:16`，`public void TriggerSequence()` 播 `Play_ANM_Gull_Outro_01`，创建100个CrowVFX和控制器，安排飞行。
- 同文件 `:50`，`private IEnumerator HandleSequence()` 等8秒、缩小3秒、隐藏尸体和阴影、让鸦群离开。是约11秒演出，不是6秒。
- `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled\BossKillCam.cs:132`，`EndSequence()` 触发注册outro，然后清static。
- `GatlingGullDeathController` 只有CleanupSkyRockets，不是鸦群尸体演出。
- 产品 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\src\EtgMultiplayerBossDeath.cs`：
  `HasManualDeathShow` 排除Gull；`ReplayBossDeathShow` 找第一个 `*DeathController` 反射OnBossDeath/OnDeath/StartDeathSequence，6秒watchdog。简单把Gull加入名单不够，会错过Corpse outro或截短。
- 下一处尚未读完的**当前**代码：
  `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\src\EtgMultiplayerDeathFx.cs:444` 附近 `BuildNativeCorpse`、`PlayDeathAnimationThenCorpse`、`RegisterCorpseFollower`。
  当前搜索命中原生CorpseObject／CorpseSpawnController.Init／sprite复制／follower。CodeGraph已提示此文件过时，允许直接读现文件。
  此前CodeGraph返回的 `local/generation-authority-before-20260927-190838` 同名文件不是当前源，不能依其实现修改。

沿实际副本死亡、生成尸体、原生Outro触发和退役生命周期修复表现。不得重跑权威AI、伤害、奖励或完整BossKillCam游戏副作用。
需要原始反例、当前真实方法离线回归／变异、原生IL契约和实际演出验证。资源存在、生命周期、重复消息／世界切换／异常清理不能只靠编译假定。

### 2. 诊断Meduzi离场连接失败

读取第79轮B `realplay.log`、A/B `boss-egress.tsv`、`route-stages.tsv`、地图和原生room连接，及当前：
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\RealPlayFullRun.cs` 的 `WalkFullRunBossExitRoute`，
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\RealPlayBossRush.cs` 的多Boss路由。
六Boss已清，检查是否夹具选连接／房间身份与原生图不匹配，还是产品问题。尚未归因，不跳过assert、不放宽距离、不强开门。

### 3. 诊断Gull战斗取景差异

保留配对图和当时room-camera.tsv。`RealPlayRoomCamera.cs` 是测试整房镜头，`EtgMultiplayerBosses.cs` 是产品开场镜头。
整房几何记录角点通过不一定与稍后的window截图同帧，不用聚合PASS否认截图，不把截图立刻归因产品。
集中修复相关项、离线后统一新冻结，再Boss Rush密集截图。之后普通原生玩法验证共享修复，不能把Boss RushPASS代替普通玩法验收。

## 已做修复，勿丢失或回滚

- R76旧房间phase2反复ClearInputOverride抹掉新Boss集合锁。
  `src/EtgMultiplayerBossAssembly.cs` 的 `ApplyBossBoarding` 现在仅 `localBossBoardingKey == gate.key` 才清锁及key。
  `build/boss-boarding-ownership-20261006-193933-686` 97检查／7变异＋冻结旧源失败反例；相邻门71／16、intro选择23变异。
  R77起已越过双子集合并真实战斗；不能再把之后清场问题叫旧集合卡死。
- R77开场小地图不同步。
  `src/EtgMultiplayerBosses.cs` Begin保存具体Minimap实例与旧flag、Toggle(false)、TemporarilyPreventMinimap=true；
  End在gmnull提前返回前恢复旧实例，重复begin/end幂等，不碰新场景实例。
  28／8、18原生IL；R78 Gull／双子配对图两端均隐藏，普通流程和完整恢复仍未全验收。
- R78主机普通对象inactive，但客机激活、不可见、hittable，导致双子清场剩8或10。
  `src/EtgMultiplayerMod.cs` EnemySnapFlagInactive=64、mask127，独立inactive字段贯穿sample/live/pending/spawn；主机按activeInHierarchy发并排除hittable。
  `ApplyEnemyPresence` 在既有client/world/firstsample门禁后，以保存／恢复spawningDummy的try/finally SetActive(!inactive)，重置collisionPrimed，IsGone独立。
  `src/EtgMultiplayerWorld.cs` PendingEnemyPose.inactive；协议105→106。
  `tests/RealPlayCombat.cs` 仅排除实际inactive，不排除active invisible。原生解封、战斗观察、控制恢复要求未放松。
  563检查／27变异，生命周期21／8、障碍15／6、50原生IL，R2旧11／新11。
  R79实际越过该阻塞，不是整个敌人／普通玩法已验收。
- 观察修正：`ProbeObservationWorld()` 在NativeCombatMode用hostFloorCounter/myFloor，避免BossRush原生CurrentFloor=-1污染报告；
  enemy-visuals匹配ParentRoom或物理room，避免ParentRoomnone副本全漏；BossRush每5秒记录最多32个所有state的transform/body/active/nativevisible/nativehittable。CombatEnemies标准未改成忽略不可见。

当前产品测试：
`build/enemy-presence-20261006-203823-996`、`build/enemy-replica-lifecycle-20261006-204018-655`、
`build/native-enemy-obstacles-20261006-204018-650`、`build/bossrush-native-il-20261006-204043-759`（candidate.json）、
`build/next-round/r2-contracts-20261006-204118-722`，fingerprint `C108FE56F86FE6A0`。
最后整夹具编译 `build/real-play-20261006-204614-567` COMPILE_ONLY／0启动；
`build/bossrush-probe-20261006-204642-604` 153检查／29变异。离线均不是Unity执行。

## 执行与冻结

统一 `tests/run_real_play_probe.ps1`，不另造重复运行器。现有 `build/freeze-floor-network-batch-20261006.ps1` 支持BossRush及付款例外。
第79轮 `batch-config.json` 是可参考配置，不允许不修复就无限重跑。
关键参数：FullRun、FullRunRoute BossRush、FloorCount5、RoleCount2、Seed892748981、
HostSaveDirectory／ClientSaveDirectory均为用户全解锁目录、PrimaryDisplay、GenerationTrace、PerfCounters、
GenerationScheduler bounded、RemotePoseClock source、GraphicsThreading single、GraphicsBackend glcore、
CameraView room、ClockSource product、ScreenshotCapture window、TimeoutSeconds1800、NetworkSeed892748981、
NetworkProfile Direct、BossRushSkipPayment、LaunchGame、UserAuthorizedLive。

先代码与反例、相关离线／变异／编译，审查增量、更新reviewedProductHash，再冻结源码／DLL／夹具／存档／seed／配置并核验，最后一批实机。
不为每个小改独立启动游戏。每轮即便FAIL也读result／process／formal／save／experience／coverage，保留反例、缺失和未知。
不要重新跑包含已退役水桶专项的旧fullrun_coop全套作为泛用检查；针对所改模块选相关测试。

PowerShell仅 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`，禁用profile；不可用Windows PowerShell5.1或bash替代。
本机危险全访问且审批never，工具调用不要传sandbox_permissions。手工代码用apply_patch，保留用户改动。
无.git（之前git status报not a git repository），可用 `git diff --no-index` 对冻结源码增量审查。
`.codegraph` 存在，先 `codegraph explore`，无索引或提示过时才直接读；不要重建索引／查SQLite。
Windows rg路径通配需 `rg ... src -g '*.cs'`，不要给不存在的 `src/EtgMultiplayer*.cs` 字面路径。
不要在build全树宽泛搜索，历史冻结和本地旧源会淹没当前结果。

无正式部署授权。不改零售AppID／默认玩法，不关闭用户Steam、VM或无关终端。
已有实机和所需存档变化授权，无需重复询问，仍要备份和审计。显式PrimaryDisplay，不抢焦点、不发全局键鼠，整房视野及原生过场保留。
除了已明确授权付款例外，不传送、强杀、强开门／桥、强制ready／换层／胜利，不删弹幕、不关伤害。
救援HP／临时施救盾／共享／最终宝箱按GOAL现行规则，不因新会话丢失边界。

若用OMP：先加载orca-cli和orchestration，最多10个；执行证据不是accepted/ready/input_accepted。只在rendered screen确认原任务缓冲才给同一handle一次Enter，不能重发／复制Dispatch。accepted settlement后释放。现无在跑worker，不需要重新管理旧handle。

## 后续范围不缩水

隐藏层／老国王／NPC服务及本地永久进度界限、全部命名Boss／特殊敌人、统计、性能、真实网络和全部历史反馈仍在83项中。
两存档不同解锁导致客机门厅木板封路尚未作为产品兼容问题关闭；双端全解锁仅为当前诊断准备。
统计R64的room death重复仍开放：`build/real-play-20261006-143759-586/death-receipt-analysis-preserved.json`，187 death记录／190 room记录，3重复，UI计数未证明错误。分析脚本 `build/inspect-round64-death-receipts.ps1` 虽有Run参数却硬编码A pid22876，不可直接当通用脚本。
网络区分本地UDP弱网、公网UDP、480 relay-only双账号四人、retail311690；没做的数值是未知不是0。
性能要求同冻结ABBA至少2层／每端32有效强化动作、local input与remote display分别量化；当前截图跑不满足。
仅匹配反例／修复／当前回归／原生证据或用户明确接受才能关闭相应项；编译、文档、一次通关不代表整个Goal完成。
