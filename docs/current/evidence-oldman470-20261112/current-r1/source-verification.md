# 老者当前源码核验

`verify-oldman470-current-source`独立Opus：8/10调查调用，5/5源码；无shell/编译/执行。`confirmed`仅限定源码与静态测试结构。

候选C `0ab43ee66b81f522c46fb030ad8a9015d21f93df`，基线PR827 `db5a4879`。主控实际Git确认产品和三测试与原`be1eab69`空差异，clean与提交来源明确交接；verifier未自行Git。已读db5→8f0的产品/测试diff；8f0→0ab仅文档。

- `src/EtgMultiplayerNpcInteraction.cs:48–49`挂TestCoopMode.OnEnter；74–83仅Instance存在/sessionStarted及名称NPC_Old_Man或Clone、Main FSM、Check if Coop Mode状态时Event(isTrue)→Finish→false，其它true。增量15行只using/安装/方法，未改全局GameType、Gift或版本；不是整体运行期安装证明。
- `tests/NpcInteractionBatchTests.cs:318/357–365`Reset建立新会话；572–611静态15次Check=角色2×名称2×检查2+离线2+无插件1+其他NPC2+其他FSM/state2。原375–493计58、502–546计17、548–568计6，合81；差异无删除旧项，共96结构，不是执行结果。
- Event47只追加列表，Finish55只增计数；580–585查最终事件/计数，不观测先后。因此“15项能检出Event/Finish交换”被refuted，未把它当产品缺陷；实际顺序来自产品81–83的静态证据。
- `tests/NpcResponseTests.cs:17/20/30`只补Name/Owner，未改Event/Finish；不据此宣称response套件实跑。
- `tests/test_npc_interaction_batch.ps1:10–11/30–41`用两完整产品源、替身与三提取原生方法编CLR；48–51保nativeUnityExecution=false、realHarmonyInstallation=false、nativeInventoryAndPersistence=false。不是实际老者FSM/UI。
- 明示借用主检出`decompiled/HutongGames.PlayMaker.Actions/TestCoopMode.cs:23–29`原生Event后按!everyFrame Finish。资源everyFrame=false/isCoop拒赠/Gift绑定仅沿历史专题20–25，未重新bundle取证或证明正常放置。

此核没有当前执行证据；编译/NPC96由独立checker与另一个结果核负责。真实Harmony/FSM/拒赠UI/正常放置和N1仍缺证；不添理论guard，不冒历史389源结果为当前通过。
