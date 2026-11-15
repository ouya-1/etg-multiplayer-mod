# NPC 修复验证

2026-11-15。refs #989 #991 #992 #994；PR995/996/997已合入，源码组合 `7ed38f6c`，wire255/compat284。实现、命令执行、静态核验分工独立。未实机、部署、发行或使用WINDOW。

## 行为回归

各runner均以 `-SourceRevision 56237532` 跑真实旧产品源码，再省略该参数跑冻结候选，复用同一夹具。两边全部编译成功，没有把编译错误、崩溃或缺summary当作目标红灯。

| 票／候选 | 修前 | 修后 | 核到的变化 |
|---|---|---|---|
| #989/#991，736f0a08 | 285检查/41失败，test与runner退出1 | 285/0，两退出0 | 20条重复发布目标、12条直接落地目标、9条后续领取失败消失；不表示41个独立缺陷。 |
| #992，最终提交ab4103ea的冻结改动 | 85case、176检查/12失败，两退出1 | 85case、320检查/0失败，两退出0 | dead/ghost/downed×empty/cold-file/cached共9case，另3种提交后身体状态变化。旧case前置失败后不继续后续断言，计数增加不是新功能量。 |
| #994，最终提交8f6cacb8的冻结改动 | 71检查/5失败，两退出1 | 71/0，两退出0；16负控全部编译0/运行1 | 自动Normal/强制Locked、真实setter双向关联与原锁、同状态End→Begin；保旧保护回归。 |

运行入口：

```powershell
$game = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
pwsh -NoProfile -File tests/test_npc_reward_delivery.ps1 -GameDirectory $game
pwsh -NoProfile -File tests/test_npc_host_authority.ps1
pwsh -NoProfile -File tests/test_npc_conversation_locks.ps1 -GameDirectory $game -DecompiledRoot "$game\multiplayer_mod\decompiled"
```

实际分别在 `etgm-npc-reward-route-20261115`、`etgm-npc-host-authority-20261115`、`etgm-npc-scripted-talk-20261115` 工作树执行。原始结果位置：

| 组 | 独占输出（相对各工作树或TEMP） |
|---|---|
| 奖励 before / after | `build/npc-reward-delivery-9f96b3865bad4fd5a03618843fe7fb19` / `build/npc-reward-delivery-18b1782234724bcba4d8eb4afb5328a6` |
| 主机 before / after | `%TEMP%/npc-host-authority-e0cb1ea43461430e96fcfabbe5237f0f` / `%TEMP%/npc-host-authority-4c7586c987bf4b7baf474c4f613fb26e` |
| 对话 before / after | `build/npc-conversation-locks-cc854ebc87bf402299bdad8b20ef7822` / `build/npc-conversation-locks-a3a388ec3a5648dbb181b569c855d06b` |

主机runner的result未存case/check数量，以上直接读其run.log最终汇总。旧红不改写；源码/EXE/Harmony副本及私有测试数据均按runner规则清理，保留报告和日志。

## 完整编译、IL 与静态核验

三候选分别以安装主仓现役 `tools/build_review_candidate.ps1 -SourceDirectory <候选src> -RetainCandidate` 编译：各487源码、63PNG、18引用，0错误/102警告、退出0。目录为 `%TEMP%/etgm-npc-reward-candidate-cc786c6d296e477cb63f4dadc5798c0b`、`etgm-npc-host-candidate-b9eea2cb2c3a4674ade869b3eb18ee49`、`etgm-npc-talk-candidate-ab5c4151bb1b49bc991aca17ea108c7b`。

奖励DLL另用现代 `test_npc_interaction_native_il.ps1` 实际读取：175项/0失败，编译/测试/runner均0。结果在奖励树 `build/npc-native-il-b0d6cc453de84ef59c7bdb61e435bfe9`。新断言检查授权路由、校验、持久化调用，且无普通Track/Publish/重掷/重Spawn；不再要求存在不可达旧尾部。

独立静态核验逐组接受：

- 奖励：published只停止已完成发布的重复工作，领取/恢复由Retry推进；同一原始debris落地补记与Applied但未durable的导出分支分别处理，未删仍有消费者的字段/门禁。
- 主机：冷读、读后、写入、提交后沿现有世界条件复核；实际库存编码允许零血，请求/回包链无另一个主机存活门。操作者本身的CanUseLocalNpc仍在。
- 对话：合法空闲PrimaryPlayer通过原生setter关联后再登记租约，避免setter撤销新租约；不抢其他NPC、远端关联或无效玩家。

## 证据限制

奖励夹具执行实际Route/Validate/receipt/Grounded/retry/claim方法，Unity、主机命令处理、存储、装备字段codec和原生入包为替身。主机夹具执行实际ledger、journal编解码/writer及Process/Ensure/Commit，服务查找、库存/贡献codec和文件外封装为替身。对话执行实际提取的Begin/End/setter/OverridableBool和真实Harmony，准入依赖、FSM调度及UI渲染为替身。所有结果均不代原生发奖、付款、个人存档、铁匠剧情或真实Steam四端流程。

独立编译结果不等于组合后的实机验收；最终合并组合另作完整编译和IL接线检查。主总表#10与完整审查Goal保持开放，继续处理范围见专题；后续第二批结果不替代本节历史证据。

## 合入后的组合检查

NPC组合 `7ed38f6c` 完整编译487源、0错/102警告，175项IL通过，所有进程已退出。随后远端合入并行武器PR998；主线正常快进、合并双方短文档，再对真实新增源码组合 `d1e08473` 独立检查一次：**488源码、63PNG、18引用，0错误/102警告，编译退出0；175项IL、0失败，夹具编译/测试/runner均0**。未重复已经结束的三组局部套件，旧7ed结果不冒充新主线结果。

最新候选及result位于 `%TEMP%/etgm-npc-d1e08473-candidate-715c2c6913884e8292d80a45577c0a06`；IL结果/日志位于NPC集成树 `build/npc-native-il-3d6ebfdddf4743489fe99af1f47105ab`。本轮新编译scratch和IL生成物清理成功，不部署候选。

此前baseline/reward/host/talk四个已替代DLL的清理命令被自动审批拒绝，仅返回blocked by policy。主线后来仅针对未被先前拒绝的7ed组合DLL单独准备核验/删除，也在CreateProcess前被拒，故该次核验与删除均未执行，文件保留。对已被拒目标不重试、不以重命名或其他入口绕过。资产venv另有同类拒绝，工作树含local的回收受现役prune旧哈希闸阻断；详见专题。没有把清理阻断写成产品失败，也没有声称全部产物已清。

## 第二批：付款、商店反应、回复和配方恢复

起点`6fdf819d`，refs #1001 #1002 #1003 #1004，已PR1017合入并按原源码/离线判据3/3关票，实机未验。实现、命令执行和独立静核分开；前三组同一夹具使用`-SourceRevision 6fdf819d`与候选各执行一次，产品编译均成功。未用WINDOW，不做实机/部署/发行。

| 票 | 修前 | 候选 | 真实执行与替身边界 |
|---|---|---|---|
| #1001 Daisuke | 112检查/51失败 | 112/0 | 真实Harmony、原生付款/收尾/模式方法和产品安装；具名Foyer FSM8789146499215399806的RESTART进入Idle/End由资产支撑，FSM调度、存档和UI为替身。覆盖前厅sessionStarted=false。 |
| #1002 Bello r2 | 223/111 | 223/0 | 实际产品wire和原生偷窃/State/Update/离店方法；动画完成、货架副作用和transport为替身。未来空店用原Start所选Gone经真实setter，不执行Start/DoSetup。模型/API编译与候选执行均0。 |
| #1003 回复 | 19case、485/142 | 19case、485/0 | 实际HandleReply、ledger/wire、Merge、admission、Persist调度；库存/贡献总快照与编码是计数替身，写入使用私有文件及注入IOException。不变回复免捕获但dirty重试继续，未测实际帧率收益。 |
| #1004 配方 r1 | 289/61 | 310/5 | 真正扣第一枪→Paid/Removed序列化恢复→第二枪→原生固定配方及奖励绑定；余5失败来自换玩家保旧cycle的人工短断线用例，尚核真实生命周期，不报全绿。检查数差来自目标失败后的分支未执行。 |
| #1004 配方 r2 | 275/55 | 296/0 | 同夹具删除未绑定真实入口的人工换人保cycle用例，其余判据不改；两边编译0、infra0，旧test/runner1、新0。保留未重启、三种配方、同slot恢复、重复授权、取消重试与证据/冲突槽反控。 |

旧失败保留：Bello r1旧223/112→候选223/1，唯一非目标失败为malformed协议字节7写255而当前合法协议已是255；r2改xor1真正破坏字段，没有删除拒绝断言。回复runner首次PS解析失败、配方runner两次PS解析失败都发生在编译前，没有输出/行为summary，不计修前红。修正换行运算符后才取得上表执行结果。

前三组原始结果位置：

- Daisuke工作树`build/npc-mode-services-764c58b9990e447cae0aedaf5e7976a3`与`build/npc-mode-services-4d13e7f45c1b49ca839601f6d4219f7f`。
- Bello r2：`%TEMP%/etgm-bello-1002-before-r2-20261115-e7b4c2`与`etgm-bello-1002-after-r2-20261115-e7b4c2`；r1旧结果不改写。
- 回复：`%TEMP%/npc-trade-replies-57effd0bc69c4fd59e38d469952f10c3`与`npc-trade-replies-fdfd6f53488f4877b32072696229084c`，检查数量来自run.log。
- 配方r1：`%TEMP%/npc-muncher-recovery-4c1b7cdc2e274f4b81003fb42ee289b3`与`npc-muncher-recovery-e50a12d010a84f8fbe4697b943712a2a`；r2：`npc-muncher-recovery-361f404652df4825a10e97b4c875fd3e`与`npc-muncher-recovery-9cf62e4525e14f9b88205e263dcfa9a6`，均保result/run.log、scratch已清。

运行入口分别为`test_npc_mode_services.ps1 -GameDirectory <game> -DecompiledRoot <decompiled>`、`test_bello_reaction.ps1 -GameDirectory <game> -NativeSourceDirectory <decompiled> -OutputDirectory <新Temp>`、`test_npc_trade_replies.ps1`；均用PowerShell7/NoProfile。修前另加上述SourceRevision。各runner源码/EXE/引用副本及私有数据已清，保日志/result。

独立静核接受四票限定改动和最终测试设计。#1004额外核实真实生命周期：`ResetCombatSession→ResetPickupSession→ClearPickupState→ResetNpcRewardOrigins→ResetNpcMuncherCycles`，新进程初始字典为空，首次连接/新会话也先清理；`ReconnectCurrentClient/ResetCurrentClientForReconnect`短断线则保同一player/inventory/dungeon和cycle。`RestoreClientJournalTransaction`只修改当前玩家内容，不实例化新玩家。原r1人工“换player且保旧cycle”没有正常入口，不能据此扩产品防御或本票验收；删除该错误case而保已覆盖的同玩家续交和真实新实例恢复，r1记录不改写。第一贡献在奖励factory前operation必须为Guid.Empty，恢复仅填DB prefab和当前运行关联，不伪造旧gun实例，不重扣第一枪。

配方入口：在测试工作树运行`test_npc_muncher_recovery.ps1 -GameDirectory <game> -DecompiledRoot <decompiled> -SourceRevision 6fdf819d`；候选改为`-SourceDirectory <产品工作树>`。真实product admission/payment/action/cycle/contribution/reward-origin/receipt/result验证及原生Toss/DoReward/GetRecipeItem方法执行；Unity对象/时钟/视觉、资源与固定配方输入、LootEngine分配和服务查找/主机授权为替身。重启模拟为同进程的新plugin/player/controller，持久化是内存序列化快照；未执行真实进程重启、文件恢复、服务几何、网络或原生游戏。

组合`5dbbe2e3`包含并行PR1008及四产品候选，完整编译**489源/18引用/63PNG，0错/102警告，退出0**；现役IL**175/0**、夹具编译/检查/runner均0。结果在`%TEMP%/etgm-npc-pass2-candidate-20261115-113859-6da341cd50084d63a4d3779ee3782c7f/result.json`，候选DLL同目录保留。IL结果在集成树`build/npc-native-il-732d9d53d97a4156b54588602f0bc85b`。两工具scratch清理完成；完整编译和IL不改写r1行为失败，也不代真实Unity/Harmony交互。

随后接入并行流程PR1010/1012/1014，`a1fe111b`新增Lifecycle/Menu/PastScene/Scoreboard改动，NPC四候选未变。对新组合独立完整编译仍为**489源/63PNG/18引用，0错/102警告，编译/runner退出0**；显式引用新DLL的IL**175/0**，三个退出均0，未重复局部套件。构建结果在`%TEMP%/etgm-npc-flow-candidate-dc651697b1d44f3296f38d6cf1dbb6e0`，IL在集成树`build/npc-native-il-flow-eb1def57f7a84595b054627859e94d92`。scratch已清、无活跃消费者，候选及轻量结果保留，不部署。

第二批已被新组合替代的`etgm-npc-pass2-candidate-20261115-113859-6da341cd50084d63a4d3779ee3782c7f/EtgMultiplayerMod.dll`单独清理也被自动审批拒绝，仅返回blocked by policy；该命令在CreateProcess前阻断，路径/所有权/消费者核验和删除均未执行。文件保留，不重试或换方式。其余已拒旧目标未触碰。

## #1013 Sell Creep成功回应

起点`fe398b5d`，已PR1020合入，按原源码/离线判据3/3关闭，实机未验。`DeferSellPickupRemoval`复用现有当前楼层、售卖终包、缩小结束及outcome去重，只给实际出售者客机补`playerSoldSomething`；不再执行出售、出币或计数。旁观**客机**不新增事件，主机代卖的原生一次回应保留。源绑定为原生SellCellController.HandleSoldItem和实际PitDweller FSM-2918128703257155121的Passive/Unlocked On Sold。

独立执行`test_sell_presentation.ps1 -GameDirectory <game>`，分别加`-SourceRevision fe398b5d`、省略参数、`-Mutation Feedback`、`-Mutation FeedbackOwner`：

| 输入 | 检查/失败 | compile/test/runner退出 | 独占目录（%TEMP%下） |
|---|---|---|---|
| 修前 | 116/4 | 0/1/1 | etgm-sell-presentation-8a8184d8ce324c238412cde0a9e1783e |
| 候选 | 116/0 | 0/0/0 | etgm-sell-presentation-ad3980e50f6149eebfa9e6f9b7cd743e |
| 移除回应负控 | 116/4 | 0/1/0 | etgm-sell-presentation-23a1d9df4bfb4c03a9b2d0034e7632d8 |
| 移除owner条件负控 | 116/8 | 0/1/0 | etgm-sell-presentation-4fb4dcb13830453bb7e2baf5afac2e78 |

每轮夹具编译38警告，无基础设施错误；负控runner按预期测试失败返回0，不能把runner0写成产品行为通过。各scratch已清，保result/compile/run日志。

独立静核确认产品`HandlePickupRemove`在新增调用前先检查completedPickupGrants/pickupOutcomes，首次随后登记outcome，覆盖终包重传与后续Tick。测试真实执行HandlePickupDrop→HandleSellPickup→HandlePickupRemove/Tick及原生售卖方法；CommitHostPickup、deferred销毁、存储/传输和事件接收为替身。只验证事件名/次数，未执行真实PitDweller FSM/UI；client实际丢枪请求、换层和重连全链不在该夹具内。

候选`a9db8e50`并最新main后的`06247f77`独立完整编译：**489源/18引用/63PNG、0错/102警告，编译/runner均0**。结果与保留DLL在`%TEMP%/etgm-npc-sell-candidate-957ea94d39a343589de4e79b24c0b671`；compile scratch已清，不重跑已结束局部套件或IL。仅源码/离线，未实机、部署、发行或使用WINDOW。
