# Gunsling 临时挑战：测试作者交接

专项为#1058。受检WIP随后提交98232a9b，产品无变化；3271fb07正常接入Albern/任务枪及工具维护主线，OwnerProfile尾4字节新语义使用compat292/plugin0.292.0，wire255不变，最终组合构建另记。

2026-11-15，冻结测试已由独立执行者完成：**正例7场景101项/0失败，八个行为负控全部检出**。作者本轮仅核录现有结果，不重跑、不修改测试逻辑或判据；作者未编译、未执行 runner/测试、未实机。本提交关联 NPC 总审查 #10，专项票号由主线后续建立并引用。本交接不作产品独立静核结论；Erdos 产品静核仍待回。未使用 WINDOW。

- 测试树：`C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-tests-20261115`，分支 `test/npc-gunsling-challenge-20261115`，基线 `77b7ffde`。
- 实际执行的产品源：`C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-20261115`，分支 `fix/npc-gunsling-challenge-20261115`，基线 `77b7ffde` 上五个 tracked 改动加新 `EtgMultiplayerNpcGunslingChallenge.cs` 的未提交 WIP。两份报告均记 `sourceRevision=WORKTREE`，不是只编译原始 `77b7ffde`，也不代后续提交或主线组合输入。作者只读产品树，没有复制或改写其产品文件。
- 本轮只新增四路径：`tests/NpcGunslingChallengeFixture.cs`、`tests/NpcGunslingChallengeTests.cs`、`tests/test_npc_gunsling_challenge.ps1`、本说明。

## 已完成的独立执行

两次独占输出均位于 `C:\Users\admin\AppData\Local\Temp\`，完整目录分别为：

- 正例：`C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-run-d5a621eeb25949b090c22f977097b8df`，`includeMutations=false`，7场景/101项/0失败/0异常，compile/test/runner 退出均0。
- 含负控：`C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-run-ca5c02d3faa84e62876150a4ca71b9ee`，`includeMutations=true`。此入口自身先执行正例，再执行八负控；正例仍为7场景/101项/0失败/0异常，compile/test退出0/0。八负控逐项结果如下，总 runner 退出0、status=PASS。

| 负控 | 场景 | checks / failures | compile / test 退出 | errors / 编译errors / warnings | 目标断言检出 |
| --- | --- | --- | --- | --- | --- |
| no-target-record | 7 | 86 / 16 | 0 / 1 | 0 / 0 / 5 | 是 |
| profile-zero-tail | 7 | 86 / 10 | 0 / 1 | 0 / 0 / 5 | 是 |
| receiver-ignores-target | 7 | 86 / 7 | 0 / 1 | 0 / 0 / 5 | 是 |
| departure-kills-root | 7 | 101 / 2 | 0 / 1 | 0 / 0 / 5 | 是 |
| clear-keeps-root | 7 | 101 / 4 | 0 / 1 | 0 / 0 / 5 | 是 |
| floor-keeps-target | 7 | 101 / 2 | 0 / 1 | 0 / 0 / 5 | 是 |
| no-native-fallback | 7 | 101 / 2 | 0 / 1 | 0 / 0 / 5 | 是 |
| temporary-only-filter-removed | 7 | 101 / 6 | 0 / 1 | 0 / 0 / 5 | 是 |

两次正例编译也均为0错误、5警告。两份 `result.json` 的 cleanup 均为 `SCRATCH_REMOVED_LOGS_RETAINED`；正例目录仅留 JSON及4份日志，含负控目录仅留 JSON及36份日志。负控真实失败保留，未把编译失败或异常算作行为检出。作者此次只读核录这些既有结果，没有新增测试执行。

结论限于本说明所列提取入口与替身边界；不代产品独立静核、完整产品编译、Unity、真实网络/时序、资源 FSM、任务存档或实机验收。Erdos 待回不因局部测试绿而改为已接受。

## 真实提取入口

| 来源 | 执行入口 |
| --- | --- |
| 新 NpcGunslingChallenge partial | 整文件，真实 postfix 注册 target 与 host 接受 injection/fallback |
| NpcModeServices | 真实 `InstallNpcModeServiceHooks`，用实际 Harmony 给 native checker.OnEnter 安装 postfix；同安装方法所需 Daisuke prefix 一并提取，不重测 Daisuke 服务 |
| ChallengeRooms | 完整 `TickNetworkChallengeRooms`；真实 `CreateRoomChallengeGroup`、`StopRoomChallengeGroup`、`SetLocalRoomChallenge`、catalog/bind/instantiate、`ClearNetworkChallengeRooms`、`RoomChallengeManagerDestroyPrefix` 与相关字段 |
| ChallengeRoomTransport/Wire | 真实 OwnerProfile writer/IsValid、host receiver、snapshot writer/reader、Broadcast/HandleRoomChallengePacket，不用 fixture 拼写 target 字节代替生产者 |
| Rooms | 完整 `ClearNetworkRooms`，其它子系统清理为无副作用替身 |
| 原生反编译 | 完整 `CheckGunslingChallengeComplete`、完整 `CheckTargetRoomComplete`，包括真实 Awake/OnEnter/OnExit、CheckRoom fallback；原生 ChallengeManager `Instance`、`ChallengeModeType`、`OnDestroy` 与所需字段/枚举 |

原生方法体不改写；完整 class 放入普通 namespace 外壳，checker.OnEnter 额外加 NoInlining 供 Harmony。ChallengeManager.OnDestroy 经现役产品 prefix，组销毁与 root 销毁不共用一个手写清理方法。测试替身没有实现 checker.OnEnter 或 TickNetworkChallengeRooms，也不替产品清理 target；FsmStateAction 基类与同安装入口涉及的 TakeConsumable 为声明形状替身。

沿用 `ChallengeRoomDriverTests.cs` 的占房、玩家存活、抽取次数模型；runner 直接提取其 Time/Random/BraveTime/IntVector2/SpeculativeRigidbody/GlobalDungeonData/ChallengeFloorData 类型。原有 Driver 测试及 runner 未改、未重跑。扩展玩家/房间类型以承载原生 checker 所需字段，组创建/停止/激活使用真实产品方法。

## 具名场景

1. `entry-profile-snapshot`：真实 checker 经 postfix 记录 target；普通 OnExit 保留；host None snapshot 先到使 native root 消失但 target 仍可按0.1秒 profile 重报；host 接受→真实 driver 建组→Temporary snapshot 先切模式、后续同组快照生成/激活消费组。重复 profile 不换 root、不增加 generation、不重抽；client 不自行抽取。
2. `departure-and-target-clear`：最后占房成员离开时停止组而保留 temporary root；重入沿现有 driver generation 规则；再次离开后目标房清空，虽无组仍退休 root；None 在现有发布周期内发出；client 清空后不再报告 target。
3. `clear-without-any-group`：host 接受尚无人进入的目标，不伪造组；房间已清空时无任何历史组也退休 root，不增加参与/击杀前提。
4. `host-start-and-floor-reset`：主机原生 OnEnter 直接启动，无需上行；目标清空时清组/root；挑战子系统 cleanup 保 target，完整楼层 ClearNetworkRooms 清 target，下一 profile 尾字节为零。
5. `other-challenge-types`：无伤、翻滚、指定枪走真实 OnEnter/OnExit 与原生订阅分支，均不注册 temporary target；未开 session 时仅保原生行为，不发 profile。不是四任务成功/失败、奖励或付款专项。
6. `native-fallback`：完整原生 CheckTargetRoomComplete.OnEnter 调用 CheckRoom 改 client injection，checker 使用其实际结果；host 未改 injection 时接受等价 fallback。保持首个符合条件的 connected room、可见性条件，不接受 obscured/reobscured 或另一分支。
7. `admission-and-wire`：普通 Challenge/Mega root 不被临时请求覆盖；真实 King 名称/目标房匹配/当前房 receiver 条件保留；已清空 target 不重启。OwnerProfile 尾四字节可非零，其余既有事件仍要求零尾。

`-IncludeMutations` 增加八个定向行为负控：不记录 target、profile 尾归零、receiver 忽略 target、离房误删 root、清空不退休 root、楼层保旧 target、禁 fallback、取消临时类型过滤。每项必须 compile=0、test=1、errors=0 且命中对应具名 FAIL 才算检出；提取/编译/异常不作行为红。负控仅改独占 TEMP 提取副本，不改产品或 fixture。

## 替身边界

使用同进程两个隔离模型世界轮流切换静态 GameManager/ChallengeManager/plugin 上下文，包通过内存传递，房间 key 复用原 Driver 的 x 坐标模型。不是 Steam/UDP、真实多进程或时序验收。

Unity Instantiate 只克隆模型 prefab，root 注册同步完成；Destroy 登记后在模型帧结束调用真实 native OnDestroy 与产品 prefix。没有宣称 Unity Start 顺序或销毁时限已验。原生 root getter/setter 仍是真源；模型世界切换只保存各世界静态上下文。

`ChallengeManager.TriggerNewChallenges` 复用抽取计数模型，选择一个 fixture modifier，调用真实 `InstantiateRoomChallenge/BindRoomChallenge`，以观测 driver 是否抽取/重抽以及 snapshot 是否传递同一 catalog id。**不是原生随机权重/互斥筛选或 modifier 效果验收。** 效果启动/停止、UI/minimap、统计、场景查询、完整资源 FSM、支付、伤害与奖励、副作用协程均为替身或未执行。原生 fallback 的随机任务类型选择由 fixture 固定为可选的临时挑战，房间回退判断来自原生 CheckRoom。

## 已执行入口（命令留作来源，作者未执行）

本轮独立执行已完成，不安排重复执行。正例目录对应未加 `-IncludeMutations`，含负控目录对应下列命令。`SourceDirectory` 必填，不隐式读取测试树里的旧产品；若后续选择已提交产品，可追加 `-SourceRevision <该产品提交>`，须另记实际输入。`77b7ffde` 缺新 partial，不能直接选它当行为负控，也不混用新 partial 与旧产品冒充真实旧版。

```powershell
$challengeTests = 'C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-tests-20261115'
$challengeProduct = 'C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-20261115'
pwsh -NoProfile -File "$challengeTests\tests\test_npc_gunsling_challenge.ps1" `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' `
  -SourceDirectory $challengeProduct -IncludeMutations
```

输出自动创建独占 `%TEMP%\etgm-npc-gunsling-challenge-run-<GUID>`，首行打印绝对目录。保留 result.json 与逐项 compile/run 日志，分记编译/测试退出、checks/failures/errors/编译警告。首阻断回传作者/主线，执行者不原地修夹具；旧失败保留。

清理仅针对本次登记的输出直接子文件（提取源、fixture副本、依赖副本、exe），删除前核路径/祖先重解析点、owner、编译与测试子进程退出以及活跃消费者。失败即 cleanup=BLOCKED，不绕拒绝、不碰原工作树、旧输出、`local/`、安装/存档资源。作者未创建运行目录。
