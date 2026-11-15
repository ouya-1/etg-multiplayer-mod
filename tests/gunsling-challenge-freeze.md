# Gunsling 临时挑战：测试作者交接

专项为#1058。受检WIP随后提交98232a9b，产品无变化；13eaef2b正常接入最新武器及团队接力主线976abf19，OwnerProfile尾4字节新语义使用compat293/plugin0.293.0，wire255不变，最终组合构建另记。

2026-11-15，原冻结测试已由独立执行者完成：**正例7场景101项/0失败，八个行为负控全部检出**。原记录不改写、不重跑。新增同层清场快照次序回归由Fermat独立执行，旧0bade68d为133项14失败，新3afa68c2为133项0失败，两次编译0错/5警告、errors0。测试作者未执行；Erdos负责产品静核。未使用WINDOW。

- 测试树：`C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-tests-20261115`，分支 `test/npc-gunsling-challenge-20261115`，基线 `77b7ffde`。
- 实际执行的产品源：`C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-20261115`，分支 `fix/npc-gunsling-challenge-20261115`，基线 `77b7ffde` 上五个 tracked 改动加新 `EtgMultiplayerNpcGunslingChallenge.cs` 的未提交 WIP。两份报告均记 `sourceRevision=WORKTREE`，不是只编译原始 `77b7ffde`，也不代后续提交或主线组合输入。作者只读产品树，没有复制或改写其产品文件。
- 原测试交付为四路径：`tests/NpcGunslingChallengeFixture.cs`、`tests/NpcGunslingChallengeTests.cs`、`tests/test_npc_gunsling_challenge.ps1`、本说明。本轮只改后三者，保留原 Unity/Driver 替身，不改产品。

## 新增定向冻结：snapshot-retirement-order

旧产品选择 `0bade68d`，新产品选择 `3afa68c2`（compat292不变）。中间 `97bf2ea3` 将发送/接收 snapshot 序号重置从 `ClearNetworkChallengeRooms` 移至 `ClearNetworkRooms`；`3afa68c2` 在旧序拒绝之后、模式设置之前记录 None 的接收序号。新旧均从所选提交提取全部入口，不把当前新行拼进旧 slice。runner 已有的完整 `ClearNetworkChallengeRooms`、`ClearNetworkRooms`、`HandleRoomChallengePacket` 提取仍保留，三个变更均走真实方法体。

单个具名 case 按以下顺序验收：

1. 主机真实 OnEnter 启动，driver 建组并实际发出50个 Temporary 快照；两个客机模型均用真实 receiver 收到50，已有组与高接收序号。继续发51–54但暂缓交付，保留54的真实组包。
2. 主机目标清场，真实 driver 排队销毁 root、停组，再经原生 OnDestroy 与产品 prefix 清理。模型帧结束前的实际广播为55号空组 Temporary；保留该包，验证同层 root 销毁未把发送序号清零。下一实际广播应是递增的 None56，真正交给两个客机。
3. 第一客机收 None 后暂不 FlushDestroy，在旧 root 仍排队销毁时交付55/54；检查 None 水位、原组状态、root 创建数未被旧包改变，再调用模型帧末销毁，检查 root/组退役及接收水位保留。第二客机先收 None并完成销毁，再交付55/54，检查旧包不能重建 root/组。
4. 主机再次实际发出 None57；第一客机已有空 root，验证接收器的空 root 清理分支仍推进并保留水位，再交付54不能恢复挑战。
5. 真实 `ClearNetworkChallengeRooms` 分别保主机发送和客机接收序号，同时原 owner 序号仍清理。再分别调用真实完整 `ClearNetworkRooms`，两端 snapshot 序号归零；下一层实际发出的 None1 可被实际 receiver 接受。

没有手写清序算法，没有直接赋值 snapshot counter、修改包序号或替代产品 receiver/driver。helper 增加可选 `endFrame=false`，仅该新例将若干收包放在同一模型帧；旧七例仍默认每次交付后 FlushDestroy。`Object.Instantiate` 的同步 root 注册仍是既有替身边界，此例不声称覆盖真实 Start/FindObjectOfType 调度。

迟到包交付针对现役 `UseUdpTransport` 不保序路径；不是声称 Steam lane2 FIFO 会正常乱序。这里只在内存中保留真实发包并改变交付次序，未执行 UDP/socket/Unity。时间门限及窗口配对均不验收。楼层重置仅核真实清理入口及新楼层包接收，不把旧楼层包直接越过外层会话/楼层信封准入。

Fermat已分别执行旧 `0bade68d` 与新 `3afa68c2`，133项14失败→0；两次errors0、编译退出0，旧test/runner退出1，新退出0。编译、提取、启动、异常仍单列基础设施结果，不计行为红。旧失败保留，未为预期结果修改fixture或源。

最终组合13eaef2b由另一独立执行者完整编译：496源、18引用、63 PNG，0错误/102警告，编译器与runner均退出0。TEMP `issue4-candidate-build-0e11284914fe4e379ea424372626d351`保留result.json及候选DLL，compile scratch已清；未部署。前次0bade68d的495源编译仍为旧组合证据，不代当前。

只执行以下两次具名 case，不执行默认 All，不加 `-IncludeMutations`，不重启原101项和八负控。每次自动使用全新独占 TEMP，旧输出不覆盖；完整 `result.json`、编译/运行日志、checks/failures/errors、两类退出与 runner 退出及 cleanup 均按实际记录。

```powershell
$challengeTests = 'C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-tests-20261115'
$challengeProduct = 'C:\Users\admin\AppData\Local\Temp\etgm-npc-gunsling-challenge-20261115'
pwsh -NoProfile -File "$challengeTests\tests\test_npc_gunsling_challenge.ps1" `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' `
  -SourceDirectory $challengeProduct -SourceRevision 0bade68d -Case snapshot-retirement-order

pwsh -NoProfile -File "$challengeTests\tests\test_npc_gunsling_challenge.ps1" `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' `
  -SourceDirectory $challengeProduct -SourceRevision 3afa68c2 -Case snapshot-retirement-order
```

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

原结果限于当时七个场景的提取入口与替身边界；未覆盖多次高序号后清场实际向客机交付 None、None接收水位与迟到 Temporary，不代新增定向例、产品独立静核、完整产品编译、Unity、真实网络/时序、资源 FSM、任务存档或实机验收。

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
8. `snapshot-retirement-order`：新增定向独立执行133项，修前14失败→修后0；不并入原七场景101项结果。旧输出`etgm-npc-gunsling-challenge-run-4953673880b7436ea020ba839f475715`、新输出`etgm-npc-gunsling-challenge-run-3a5855ded56a410fa8efe48b74a59022`均在TEMP，scratch已清、轻量日志保留。

`-IncludeMutations` 增加八个定向行为负控：不记录 target、profile 尾归零、receiver 忽略 target、离房误删 root、清空不退休 root、楼层保旧 target、禁 fallback、取消临时类型过滤。每项必须 compile=0、test=1、errors=0 且命中对应具名 FAIL 才算检出；提取/编译/异常不作行为红。负控仅改独占 TEMP 提取副本，不改产品或 fixture。

## 替身边界

使用同进程两个隔离模型世界轮流切换静态 GameManager/ChallengeManager/plugin 上下文，包通过内存传递，房间 key 复用原 Driver 的 x 坐标模型。不是 Steam/UDP、真实多进程或时序验收。

Unity Instantiate 只克隆模型 prefab，root 注册同步完成；Destroy 登记后在模型帧结束调用真实 native OnDestroy 与产品 prefix。没有宣称 Unity Start 顺序或销毁时限已验。原生 root getter/setter 仍是真源；模型世界切换只保存各世界静态上下文。

### Singleton 时序只读核对（产品3afa68c2）

原生 `ChallengeManager.cs:35` 的 Instance getter 在缓存为空/已销毁时调用 `FindObjectOfType<ChallengeManager>()` 并写回，不是只能等 `Start:87` 首次登记。setter:47 对旧根只排队 Destroy，Instantiate 新根后不写 m_instance；因此 fixture:63 的同步 `FixtureRegisterRoot` 确有差异。原生 checker `CheckGunslingChallengeComplete.cs:74` 自身也使用“set Temporary→立即 Instance 写 target”。正常无根入口可由 getter 查找刚创建的活动根，未发现新增代码必须依赖 fixture 同步登记的证据。

主机新增 `AcceptNpcGunslingTarget`（`src/EtgMultiplayerNpcGunslingChallenge.cs:19`）先用真实 getter 检查 None；尚存的待销毁 Temporary/普通模式根会使本次返回，不会在其上覆盖/误写新 target。没有旧根时才 set Temporary→getter→写 target；同一 Update 后段 driver 再建组。重复 profile 仍按0.1秒发送，本地 target 不随挑战 root 的 cleanup 清掉。产品 `RoomChallengeManagerStartPrefix`（`src/EtgMultiplayerChallengeRooms.cs:600`）只抑制已绑定组 manager 的 Start，真实 root 的 Start 保留，组不会通过自己的 Start 抢登记。

客机原生 OnEnter 后收到 host None、同一 PumpReceive 内再收到更新的 Temporary，是正常可达序列：`src/EtgMultiplayerMod.cs:6635` 的收包循环没有包间帧末屏障；旧根仍存时，后一包可用旧根创建消费组。帧末旧根 OnDestroy 经产品 prefix 清组，原生 OnDestroy 清缓存；3afa68c2 保同层快照序号和本地 target，主机根/目标不受客机销毁影响。随后严格更新的周期快照先通过 setter 建根并 return，再一份更新快照建立 host 选择的消费组。这里存在可恢复的暂时清组/重建，不能把 fixture 的每包 FlushDestroy 当作真实立即收敛，也未据此找到需要额外 guard 的持续任务丢失。已终止 None 之后迟到的更旧 Temporary 是另一条 UDP 链，3afa68c2 的 None 水位修正及新增定向例专门覆盖。

一般恢复 `src/EtgMultiplayerRecoveryState.cs:481` 只设置原生模式，没有接着向 Instance 写任务 target；:86 的 setter/Start/OnDestroy hooks 仅使 capture 缓存失效，没有额外 singleton 登记。原生普通挑战已激活时，`CheckTargetRoomComplete.ChooseRandomChallenge` 排除临时类型。本核对未发现上述正常入口另有确定缺陷，结论不扩大为所有模式/FSM恢复已验；Unity 实际 Start/销毁调度、包到达间隔及效果显示仍未执行，不把本作者核对当 Erdos 产品独核或 Fermat 实测结果。

`ChallengeManager.TriggerNewChallenges` 复用抽取计数模型，选择一个 fixture modifier，调用真实 `InstantiateRoomChallenge/BindRoomChallenge`，以观测 driver 是否抽取/重抽以及 snapshot 是否传递同一 catalog id。**不是原生随机权重/互斥筛选或 modifier 效果验收。** 效果启动/停止、UI/minimap、统计、场景查询、完整资源 FSM、支付、伤害与奖励、副作用协程均为替身或未执行。原生 fallback 的随机任务类型选择由 fixture 固定为可选的临时挑战，房间回退判断来自原生 CheckRoom。

## 已执行入口（命令留作来源，作者未执行）

原七场景独立执行已完成，不安排重复执行。正例目录对应未加 `-IncludeMutations`，含负控目录对应下列历史命令。当前默认 All 已包含新增场景，本轮只用前节的 `-Case snapshot-retirement-order`。`SourceDirectory` 必填，不隐式读取测试树里的旧产品；可用 `-SourceRevision` 固定全部产品输入。`77b7ffde` 缺新 partial，不能直接选它当行为负控，也不混用新 partial 与旧产品冒充真实旧版。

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
