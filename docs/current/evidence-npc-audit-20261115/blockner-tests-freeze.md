# Blockner 专测冻结说明

2026-11-15，测试作者工作树 `etgm-npc-blockner-20261115`，分支 `fix/npc-blockner-20261115`，产品来源基线为 `57676130`；P2双Harmony prefix修正已单独提交`1fb39198`，最终产品组合`fb33d295`包含其后Popper确认的两项P1修正：对话输入锁不阻断具名tick、真实房间reset回调承接inactive NPC。本文件供该组合独立执行，不把此前 `5ebdd661` 的独立完整编译结果扩展到本变更。关联 #1106 / WIP PR1107，当前0/3（本轮+0）；作者没有编译、运行夹具或实机执行，独核尚未全接受。

## 入口

PowerShell 7 无 profile，执行者从该树运行：

```powershell
pwsh -NoProfile -File .\tests\test_npc_blockner.ps1 `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' `
  -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-blockner-20261115'
```

默认 `All` 包含八个场景，全部都是本轮新写、尚未执行的场景。加 `-IncludeMutations` 执行十一个负控（九个Blockner变异、一个环境tick位置变异和一个会话prefix变异），每个负控只运行其定向场景。局部复核可指定 `-Case conversation-skip-both-hooks`、`-Case conversation-readiness-timeout`或其它具名case；负控要求 `All`。runner 编译隔离输出到新的 `TEMP\etgm-npc-blockner-run-*`，只清理由本次生成的 scratch，保留最小日志与 `result.json`；不写游戏资源或正式插件。

八个具名case为：`client-start-remote-host`、`conversation-skip-both-hooks`、`conversation-readiness-timeout`、`boss-first-last-knight`、`host-start-late-client`、`inactive-reset-stale`、`timeout-duplicates`、`admission-boundaries`。覆盖主机异房请求开战、两组prefix、真实输入锁下超时/快照推进、Boss先死和房间休眠期间最后骑士清场、HostileObject主客双方销毁后成功、主机自选/Boss最后死/晚到NPC绑定、普通停启及原生reset重开、超时和两客机重复确认、换层丢弃与不同NPC旁路。0/65535是codec范围检查，敌人定义复制与ID登记仍是模型；不声称完整Mod.OnEnemyEnable/网络实体通道实测。

## P2 判据

夹具用真实 HarmonyX 安装 `InstallNpcBlocknerHooks` 与 `InstallNpcConversationLockHooks` 两组 hook，读取实际 `BeginConversation` 的两个 prefix，并提取原生 `TalkingPlayer`、`HasPlayerLocked` 属性和 `OverridableBool`。Blockner 的 `Priority.First` prefix 在客机驱动路径返回 false 后，`NpcConversationBeginPrefix` 收到 `__runOriginal=false`，应在 `__state=null` 后立即返回；测试在 `Teleport to Center` 的真实一秒 `Delay` 中多次检查：`TalkingPlayer`/`TalkPartner`/`IsTalking` 无关联、lease 字典为空、原生 input/UI/camera/minimap 均无变化。同房和异房主机都覆盖，且真实 Spawn/BecomeHostile 仍只由主机完成。主机自选路径必须保留原生关联、约束输入/UI lease，并在 `EndConversation` 后释放。

P2负控只去掉早退，要求同一远端Delay观察到关联或lease失败；它不以“锁定永久存在”作为判据。两项P1负控分别恢复环境输入门对具名tick的阻挡、删除房间reset订阅；其余八项覆盖主机动作、清房、终点姿态、休眠reset、RestartOnEnable、迟到奖励、成功重复包和旧序列，不重跑其它套件。采用组合候选加十一项真变异，不建议将修前完整All当成逐缺陷定向红：旧输入门会先挡后续所有开战场景。可单用`-SourceRevision 1fb39198 -Case conversation-readiness-timeout`记录P1输入门修前行为；`57676130`没有新partial，缺文件不能算行为红。

## P1真实入口判据

`EnvironmentSceneReady`、`NativeFloorReady`、`NativePlayerInputReady`、`FloorAlreadyStandsHere`、`IsHostOrClientLoading`和`ReadinessPolicy`全部提取真实源码，连原生`CurrentInputState` getter和真实OverridableBool一起执行。只用等价场景名比较代替更广泛的BossRush/原生索引目的地匹配；对话锁自身没有假就绪返回。原环境队列调用留在原readiness门后，夹具记录环境后段是否到达；锁期间具名tick可释放超时/应用快照，其它环境工作仍不推进。生成窗口、原生生成、加载、描述符缺失/不符及玩家房间不属当前地牢均阻止具名推进。

`GetComponentsInRoom<T>`直接提取原生方法；Unity FindObjectsOfType替身只返回active对象。原Reset方法确实不给inactive NPC发送事件，测试检查该空查询、原生拒绝重置不置PendingReset、OnDarkSoulsReset在实际重置时置pending而不激活NPC、激活后Retry、active广播只推进一次及清层解除订阅。现GunSoulRoomTranspiler静态核对保留OnDarkSoulsReset调用；此专测未安装其完整网络计划/物件重放链，不把它列作运行通过。

## 夹具边界

Environment只提取Blockner所需的真实请求准入、队列、ACK、重试与状态前缀；Tick前缀保原readiness顺序，门后附观察计数和从该方法提取的原队列调用，省略中间其它世界通道。两个hook installer按现NpcInteraction相同顺序调用（conversation后Blockner），不加载外围其它NPC服务。完整原生动作类、房间增援/注销/事件/Reset/查询方法、关联属性和奖励方法在runner中从本机反编译树提取；去掉动作编辑器属性、加NoInlining、去掉部分命名参数标签及把OverridableBool的表达式属性改成等价C#5 getter，均不更改判定。提取清单带源文件/成员/行号写入result.json。

PlayMaker状态转移、逐动作序列/Finish及停启是依据已审实际资产和PlayMaker IL写的具名小模型，未运行PlayMaker引擎；DialogueBox输入与计时、ManfredKnightsSpawned消息、动画动作及遗留缺失SetFsmString目标均为明确边界。Unity渲染、对象销毁帧末、房间可见性停启、输入/UI对象、NPC准入、网络传输和敌人定义用显式替身。Placement按照资产两骑士位置经AIActor.Spawn模型登记，AI与伤害不运行；BecomeGhost调用真实动作但ConvertToGhost只计数。BossFlag包装和2002真实生产者执行，外发ACK链只计数、不称全套BossFlag通道重验。

敌人死亡只提取 `ForceDeath` 的真实 `HandleRewards` 与父房间注销语句，未宣称完整 Unity 战斗或真实 Steam/UDP。测试不手写 `Phase`、`BossDead`、`RoomCleared` 或 `Rewarded` 来制造成功；提取/编译失败记录为 infrastructure error，行为失败才记录 failure。测试exe exit0=通过、1=行为失败、2=执行/模型异常；runner在首编译/运行阻断立即停，保日志和compile/test退出、warning/error原值。前置产品行为断言失败会停止该case后续依赖步骤，保该行为失败，不制造找不到Boss等附带异常。当前没有任何checks/failures实测数字。

该夹具不覆盖教程 Ser Manuel、Albern、其它 NPC、Ox、跨层持久任务或实机全流程；旧 `503 source / 0 error / 102 warning` 结果对应原产品候选，不能作为本 P2 或本冻结夹具的实测证据。未使用 WINDOW 配对。
