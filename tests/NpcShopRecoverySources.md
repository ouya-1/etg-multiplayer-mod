# 本人商店恢复候选来源与整合边界

refs #1101，继承 #10。独立测试树 `etgm-npc-shop-recovery-tests-20261115`，分支 `test/npc-shop-recovery-20261115`，产品输入基线合并最新main `70455eb7`。初版夹具`28d3c632`的All结果保留 **INFRA_FAILED**；`06abb415`修后Codec正控及五个接线负控另记。2026-11-16已只读核对主代理独立执行`021d7a99`新增Review的5 cases/43 checks/0 failures/infra0，以及十个具名接线负控，结果见下表。本轮另在合并后复跑Review 7 cases/54 checks/0 failures、PurchaseBoundary 1/7/0、BelloState 1/4/0，并确认PurchaseEarlyPersist有效负控1/7/5与BelloStringLost 1/4/2。两项产品确定阻断的定向修复证据见下节；整体仍未实机验收；票面由主代理统一维护，当前进度以Issue最新正文为准。没有使用WINDOW。

## 合并后定向复验与有效负控（2026-11-16）

- Review正控：`7 cases / 54 checks / 0 failures / 0 infrastructure`，输出 `etgm-npc-shop-recovery-03741e2ec8874c02a285ded0f1829016`，源码头 `70455eb7`，compileExit 0、warnings 259（测试桩诊断）、cleanup REMOVED_SCRATCH。
- PurchaseBoundary正控：`1 case / 7 checks / 0 failures`；BelloState正控：`1 case / 4 checks / 0 failures`。
- `PurchaseEarlyPersist` 有效负控：把真实旧缺陷恢复到 `EtgMultiplayerNpcShopRecovery.cs` 的原生购买入口前（`CanUseLocalNpc` fail支后追加 `PersistClientRecovery()`），结果 `1 case / 7 checks / 5 failures / 0 infrastructure`，runner确认目标断言 `purchase writes exactly one recovery file after the automatic drop` 失败；输出 `etgm-npc-shop-recovery-260550d9b4d74417a67ab2addcef1f59`。此前“删除PersistClientRecovery购买门”的旧变异无效，因为调用发生在事务标记置位之后，已由真实旧缺陷变异取代，旧无效结果保留为反证。
- `BelloStringLost` 有效负控：`1 case / 4 checks / 2 failures / 0 infrastructure`，目标断言 `Bello restore retains all six real strings including gun_idle` 失败；输出 `etgm-npc-shop-recovery-8ba144287c45451b80e9a48aab6a1e29`。
- 完整编译：`513 sources / 18 references / 63 PNG / 0 diagnostics / 103 warnings`，源码头 `70455eb7`，输出 `etgm-npc-shop-compile-9bdc7c1bfe5f4bb3aef90ddd97d2115b`，cleanup DELETED，未部署。

## Ampere窄修范围与独立结果

此次独立执行没有重复旧All/Transactions/Lifecycle/Checkpoint/Codec正控或已结束五负控。新增`-Case Review`只运行五个case：修订的`purchase`和新增`random-gun-initialization`、`bello-first-entry`、`unstarted-fsm`、`generation-sampling`。也可分别用`-Case Stock|RandomGuns|BelloEntry|FsmStart|GenerationSampling`选择一个case。新模型/判据的结果来自本次独立执行，旧结果仍只证明对应旧输入。

| 审查项 | 本轮修正与具体判据 |
| --- | --- |
| 货单恒真右支 | 删除旧Contains或saved中存在的宽松判据。真实保存店货单为101×2、102×1、103×1；重生成另有108和仅该重生出现的109；另一真实生成店贡献108、101各1。恢复后完整排序货单必须精确等于101×3、102×1、103×1、108×1，109为0；另店货位仍完整、未Acquired。既能发现未撤旧贡献，也能发现全局Clear误删其它店贡献。 |
| Transform.parent世界位置 | 把字段替身改为重挂时保存world位置的property，未挂父级时localPosition即world；fixture建房/keeper/zone显式localPosition=0保原场景布置。真实Purchase/Restore各自生成并重挂soldout牌后，都比较实际牌world位置与原货架anchor及parent。修的是原夹具模型，不是产品坐标缺陷；无旋转/缩放模型或像素验收。 |
| RandomGuns初始化 | 真实RandomGuns=true、RESRAT原生Start→DoSetup→InitializeInternal枪107→ForceOutOfStock→Purchase；先证新生成消耗一次quota且三个differentiator，未发枪/扣钱。pending旧journal的重生成及真正货架重建分别检查differentiator与Purchase次数均无重复副作用，最后保原quota1、原枪已退役、重复恢复不重做。计数观察真实方法调用，不手设Acquired/额度。 |
| Bello首次入房 | 初货101/102无106，但实际loot table合法候选含106，真实Room.Enter→HandleEnter→ReinitializeFirstItemToKey→Initialize。观察顺序应为reselect/initialize106；journal恢复必须initialize106、initialize102后warp，不能再reselect。HCP按原始入层货架回到101/102且entered=false，下一真实Enter再恰好重选一次，重复Enter不重选。fixture RNG固定首个索引，不声称随机分布或Unity房间激活已验。 |
| 未Started FSM | 新`startFsm=false`从未调用Start，并非启动后伪改Started=false。真实Shop恢复产生未应用binding，OnEnable不能提前消费，随后通过PlayMakerFSM.Start入口的真实产品Harmony hook应用一次；后续enable不得覆盖后来mode。PlayMaker引擎本体仍是既有接口替身（其Start置Started、SetState计数），未提取原引擎/未跑资源action图，不把该边界写成原生FSM资源通过。 |
| 生成期本人采样 | 提取实际CheckpointGenerationFlagPrefix/StatPrefix，经Harmony装在真实GetFlag/GetPlayerStatValue，目标签名与InstallHostCheckpointHooks一致；仅新GenerationSampling case安装，末尾清context验证公共getter回本地值。实际ApplyCheckpointNativeContext给host覆读900/不同flags；先证覆读确已生效，再用真实CaptureClientJournal、CaptureCheckpointPlayer、公共codec和本人restore证采到本地Rat总额300及本地Beetle。未执行完整InstallHostCheckpointHooks中的Load/save-slot接线，也不声明整个生成生命周期可达性或HCP归档。 |

`ObserveKeySelection/ObserveInitialization/ObservePurchase`是无返回值的观察prefix，只记录真实原生调用顺序；warp仍使用原有窄适配器并触发真实HandleEnter。未替换受测方法或给结果做镜像。新反例均只改scratch中的真实产品接线；以下十个具名目标已逐项在独立日志中确认，均compile0/test1/infra0且`negativeControl.confirmed=true`，不以任意其它失败代替目标检出：

| 新Mutation | 自动选择Case | 修改点及必须命中的具名FAIL（case: detail） |
| --- | --- | --- |
| StockList | Stock | 跳过撤旧货单贡献；`purchase: exact stock multiset removes regenerated contribution and preserves other shop` |
| SoldoutPosition | Stock | 恢复牌重挂后错误归零local；`purchase: restored soldout sign keeps shelf world position` |
| RandomSetup | RandomGuns | 不设pending setup抑制作用域；`random-gun-initialization: pending native setup suppresses differentiator and rat quota side effects` |
| RandomRestore | RandomGuns | 原生副作用门忽略rebuilding；`random-gun-initialization: journal rebuild suppresses differentiator and rat quota side effects` |
| BelloWarp | BelloEntry | 恢复entered错误置false；`bello-first-entry: journal installs selected key before warp without another selection` |
| BelloRollback | BelloEntry | 恢复entered错误置true；`bello-first-entry: first entry after checkpoint reselects exactly once in native order` |
| FsmStart | FsmStart | 不安装Start后缀；`unstarted-fsm: Start hook consumes the saved binding exactly once` |
| FsmOnce | FsmStart | 不检查binding.applied；`unstarted-fsm: later enable preserves native progress after Start binding` |
| PersonalFlag | GenerationSampling | 本人capture误读被覆写GetFlag；`generation-sampling: checkpoint and journal retain local flags under generation override` |
| PersonalStat | GenerationSampling | 本人capture误读被覆写GetPlayerStatValue；`generation-sampling: checkpoint and journal retain local rat total under generation override` |

本次窄正控的入口与输入（按result核对；仅供溯源，不要求重跑，作者未执行）：

```powershell
pwsh -NoProfile -File tests/test_npc_shop_recovery.ps1 -Case Review -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-shop-recovery-20261115'
$LASTEXITCODE
```

负控入口把`-Case Review`替为一个`-Mutation <表中名字>`，由runner自动选唯一相关case；各轮默认GUID，未由本轮重新执行或清理。编译、解析、未捕获异常或缺summary均保ERROR，不当负控行为红。旧产物不清，最终schema协调不在本轮。

逐项只读核对11个目录的`result.json`、`test.log` summary、具名FAIL、`compile.log`和`test.err.log`。result中的产品`sourceHead`均为`f889fd70aaa518194dfb177a4a7aa22e3c7bba38`，产品树为`etgm-npc-shop-recovery-20261115`；fixture为主代理冻结执行的`021d7a99`测试树。每轮compileExit=0、248 warnings、0 compiler errors，日志警告数与result一致；每轮infra0、stderr为空。compileExit是Roslyn Emit映射，testExit为子进程退出，runnerExit取result；**实际outer0/1来自主代理执行回报，result未单独记录outer，不由runnerExit推断**。

以下每行独占目录为`C:\Users\admin\AppData\Local\Temp\etgm-npc-shop-recovery-`加完整后缀，结果均为该目录的`result.json`，日志同目录保留。11轮均`cleanup=REMOVED_SCRATCH`，本轮只读核实各自scratch不存在，没有再删除任何产物。

| `021d7a99`运行 | cases/checks/failures/infra | compile/test/runner/实际outer | result状态与判定 | 独占目录后缀 |
| --- | --- | --- | --- | --- |
| `-Case Review` | 5/43/0/0 | 0/0/0/0 | PASSED，仅上述五case | `9811e302e63149e9b4fff6365cb9994c` |
| StockList | 1/13/1/0 | 0/1/1/1 | FAILED，具名货单断言检出 | `01eb7284fd9649d2a37ea3d05597de99` |
| SoldoutPosition | 1/13/1/0 | 0/1/1/1 | FAILED，具名售罄牌位置断言检出 | `16e01804e8a34e5787ba3804a1bb799a` |
| RandomSetup | 1/7/1/0 | 0/1/1/1 | FAILED，具名pending初始化副作用断言检出 | `c8d852e9db86430781c55584cf45473f` |
| RandomRestore | 1/7/2/0 | 0/1/1/1 | FAILED，具名重建副作用断言检出 | `672aca4551e54091a3e077580d9fc3a8` |
| BelloWarp | 1/9/1/0 | 0/1/1/1 | FAILED，具名warp前钥匙恢复断言检出 | `f0e0d5fcf1f04a29b20ec8a6b1f24c28` |
| BelloRollback | 1/9/2/0 | 0/1/1/1 | FAILED，具名checkpoint后重选顺序断言检出 | `a994790086244d3883058f260ad5d847` |
| FsmStart | 1/6/2/0 | 0/1/1/1 | FAILED，具名Start绑定断言检出 | `5b5bcc3b243449f1a8f58f5b01d497dd` |
| FsmOnce | 1/6/1/0 | 0/1/1/1 | FAILED，具名后续enable保留进度断言检出 | `37a532405f1c438dadbde475da6d942a` |
| PersonalFlag | 1/8/1/0 | 0/1/1/1 | FAILED，具名本人flags采样断言检出 | `869f496dee7d492d9a8efcc528f5b09b` |
| PersonalStat | 1/8/2/0 | 0/1/1/1 | FAILED，具名本人Rat总额采样断言检出 | `84d91a296a584473a3631b454cce364d` |

编译警告没有隐藏：Review的248条由CS1701×205、CS0649×33、CS0414×6、CS0169×3、CS0219×1组成；另外`test.log`保留原生`NATIVE_WARNING s_empty?: False`，Review有9条，Stock两负控各3条，RandomGuns/BelloEntry/FsmStart六负控各2条，GenerationSampling两负控为0条。它们与编译warnings分别记录，不写零警告。

## 仍保留的产品阻断

Erdos对产品`f889fd70`的独核发现以下两项确定缺陷，已返产品作者Popper，本次Review结果不消除它们，整体仍未验收：

1. 满active购买经真实授物触发自动Drop时，Pickups内Persist早于旧物移除、扣款及PurchaseItem完成，可能留下货位已售而库存/钱包未完成的混合快照。现有active购买末态断言不能证明中间持久化切面一致，待真实fix后补该链定向组。
2. 实际Bello Shopkeeper FSM使用`Idlin`、`IsBetrayed`及六个对白/动画字符串；当前通用`Idle`/mode模型未覆盖这些资源字段。产品清`AIAnimator.m_currentActionState`还会抹掉`gun_idle`接续。本次Bello首次入房与FSM绑定检查不等于该资源/演出恢复已通过，待真实fix后按实际状态顺序补定向组。

首All **INFRA_FAILED**、修后Codec和五旧负控继续独立保留，不拼成All通过；最终schema/旧writer、完整产品独核与组合构建仍另行协调。仅本次新窄组及其十个变体有上述新增证据，不增加整票验收勾选。

## 旧独立执行结果（分轮保留）

以下逐项核对各轮`result.json`、`test.log` summary和`compile.log`；负控还核对实际日志包含runner指定的具名FAIL及`negativeControl.confirmed=true`。每轮编译均为0退出/221 warnings/0 errors，`test.err.log`为空；`cleanup=REMOVED_SCRATCH`且只读核scratch均不存在。实际outer来自主代理独立执行回报，不由`runnerExit`推断；本轮没有启动这些入口或清理旧产物。

每行目录的绝对路径为`C:\Users\admin\AppData\Local\Temp\etgm-npc-shop-recovery-`加表中完整后缀；结果文件均在该目录的`result.json`，日志同目录保留。

| 输入/运行 | cases/checks/failures/infra | compile/test/runner/实际outer | result状态与判定 | 独占目录后缀 |
| --- | --- | --- | --- | --- |
| `28d3c632` All正控 | 23/123/0/1 | 0/2/2/2 | INFRA_FAILED，原Codec捕获异常，绝不改PASS | `b0a2874b40454651a2799f0d5dd64aff` |
| `06abb415` `-Case Codec` | 1/8/0/0 | 0/0/0/0 | PASSED，仅修后Codec | `9c52b77770834ff5a9e448bec0fc3b68` |
| `06abb415` Capture | 9/52/20/0 | 0/1/1/1 | FAILED，具名捕获断言检出，有效负控 | `acff9f7a51b040a5b03705a98f50c080` |
| `06abb415` Restore | 9/60/19/0 | 0/1/1/1 | FAILED，具名已购货位恢复断言检出，有效负控 | `eeafd6a658fb4313bfa16e2283780f01` |
| `06abb415` CheckpointPersonal | 8/35/5/0 | 0/1/1/1 | FAILED，具名本人概率断言检出，有效负控 | `c18d045fe3194d2bbb38ead596f2455e` |
| `06abb415` RatTotal | 9/60/2/0 | 0/1/1/1 | FAILED，具名永久统计去重断言检出，有效负控 | `43156f0c2fc94b838c7aaa448210d43c` |
| `06abb415` StartGate | 5/18/2/0 | 0/1/1/1 | FAILED，具名Start事务门断言检出，有效负控 | `082f83e385ad4c08818001f400c7d0fb` |

首轮日志中非Codec的22个case完整执行，共119 checks/0 failures，无该范围INFRA；按原分组为Transactions 9/60/0、Lifecycle 5/24/0、Checkpoint 8/35/0。这些是首轮日志的范围汇总，沿用整轮test/outer2，没有独立的组进程退出码。首轮Codec仅执行4个check后INFRA；修后Codec另记1/8/0/infra0，不拼成一轮All通过，不覆盖首轮异常。修后没有重复其它三个组正控，五负控为各自独立运行；具名目标见执行入口表。完整HCP外层、最终schema/旧writer、PlayMaker资源动作、真实Unity和产品独核边界不变。

## 首轮阻断与窄修

保留原输出 `C:\Users\admin\AppData\Local\Temp\etgm-npc-shop-recovery-b0a2874b40454651a2799f0d5dd64aff`：All，compile0、221 warnings、0 compiler errors，23 cases/123 checks/0 failures/1 infrastructure，test2、runner2，实际outer2由独立执行者报告；result为INFRA_FAILED，scratch已清。其它case已执行不等于整轮或全部功能通过，Codec在初版第549行`CaptureCheckpointPlayer(false)`抛`Invalid checkpoint life counters`，其后判据未到达。原result/日志不修改。

只读归因：`CaptureCheckpointPlayer`从当前`HitboxPixelCollider.UnitCenter - player.transform.position`生成offset，再由`EncodeCheckpointPlayer`调用真实`WriteVitalsRecord/ReadVitalsRecord`。本场景`Shop()`已将玩家移至`(20,0)`，夹具`PixelCollider.UnitCenter`却是未随Transform变化的零值字段，故offset为`(-20,0)`，平方长度400，命中真实`ReadVitalsCore`的`>100`拒绝。其余生成值为sequence2、health/max3、armor/damage/deaths0、size(1,1)，slot为合法client1；该reader不根据slot拒绝本记录。其它Checkpoint helper没有另设playerVitals，而是在进店前于原点捕获，未暴露这个模型缺口。

原生`PixelCollider.cs:124,838`以实际像素位置/尺寸计算世界UnitCenter，`SpeculativeRigidbody.cs:977`更新碰撞体位置。夹具没有这套物理同步。最小修复仅在Codec场景进店后显式提供已同步的碰撞体世界中心：当前位置加非零本地偏移`(.25,.5)`，保原size(1,1)，并增加实际捕获和codec往返后的slot/offset/size判据。没有改localVitals、公共writer/reader或校验，没有伪造CheckpointPlayer输出。此输入不证明原生物理或调度已验，也不据此排除其它尚未执行到的产品问题。

修后Codec已由独立执行者使用以下窄命令完成，命令仅供溯源，不表示再次执行要求；其它三个组正控未重跑。随后五个接线负控的独立结果见上表：

```powershell
pwsh -NoProfile -File tests/test_npc_shop_recovery.ps1 -Case Codec -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-shop-recovery-tests-20261115'
$LASTEXITCODE
```

## 独立测试执行入口

冻结路径为 `tests/test_npc_shop_recovery.ps1`、`tests/NpcShopRecoveryNativeFixture.cs`、`tests/NpcShopRecoveryTests.cs` 和本说明。以下为通用All入口说明，不要求重跑；前述Review窄组及十负控已经独立结束：

```powershell
pwsh -NoProfile -File tests/test_npc_shop_recovery.ps1 -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' -DecompiledRoot 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' -SourceDirectory 'C:\Users\admin\AppData\Local\Temp\etgm-npc-shop-recovery-tests-20261115'
$LASTEXITCODE
```

`SourceDirectory`是包含`src`的产品树根；默认同测试树，可显式指定后续冻结产品树。没有SourceRevision历史红模式，当前负控称接线负控。默认只跑正控；可用`-Case Transactions|Lifecycle|Checkpoint|Codec`选组。每轮自动创建并先打印`%TEMP%\etgm-npc-shop-recovery-<GUID>`，不在外层命令传输出路径。保留`compile.log`、`test.log`、`test.err.log`和`result.json`，只清本轮scratch；创建前及清理前核绝对路径/祖先重解析点、归属和活跃消费者，清理阻断保持BLOCKED，不改旧产物。

编译由Roslyn Emit完成，`compileExit=0/1`是Emit成功/失败值，不是另一个编译器进程退出码；`warnings/errors`为编译诊断。`testExit`取真实子进程退出，`runnerExit`是脚本选定退出；执行者仍须收集真实外层`$LASTEXITCODE`。行为失败test/runner为1，未捕获异常/编译失败/无summary/清理阻断为2。`infrastructure`单独统计，不把基础设施ERROR算负控检出。不得因本轮语法树检查零错误而填写compile0或测试通过。

| 变体参数 | 默认组 | 必须命中的具名行为断言 |
| --- | --- | --- |
| `-Mutation Capture` | Transactions | `purchase: journal contains actual purchased shop` |
| `-Mutation Restore` | Transactions | `purchase: restored purchased anchor is retired` |
| `-Mutation CheckpointPersonal` | Checkpoint | `checkpoint: client restores own checkpoint probability` |
| `-Mutation RatTotal` | Transactions | `rat-key: native total does not double count permanent contribution` |
| `-Mutation StartGate` | Lifecycle | `start-gate: unfinished saved Start prevents transaction and warp` |

每个变体只改该轮scratch里的真实产品接线，精确目标必须出现一次；需test1、infrastructure0及上述FAIL同时成立才记有效负控。不得把异常、任意其它失败或未编译成功当行为红。

## 夹具真实链与替身边界

runner通过Roslyn成员选择读取完整真实方法，不复制算法镜像，不按hash放行。完整引入Shop恢复partial、NpcTradeLedger和实际meter/Bello wire；原生提取列表保存在runner/result的`nativeMembers`，产品提取列表为`productMembers`。枚举包括原生完整Direction/ValidTilesets/StatType，避免替身枚举值改变真实codec判据。

| 组 | 真实执行链与预期 | 不冒充的能力 |
| --- | --- | --- |
| Transactions | 原生ShopItem.Interact/ForceSteal→GivePrefabToPlayer→Passive/PlayerItem.Pickup、PlayerController.Acquire/GetEquippedWith/Drop→BaseShop.Purchase及捕获；真正扣款/诅咒/偷窃尾部、persistent重复购买、相同pickup不同anchor、空第二组/副组、Rat额度真实递归售罄、Rat key部分付款与永久统计去重。完整journal往返后真实ApplyRecoveryInventory装配及同层事务恢复。 | 不手设Acquired代购买；受控素材101–109和选货队列代替资源/RNG。主动栏使用实际原生`MAX_ITEMS_HELD=2`先装满，再由真实GetEquippedWith触发Drop；不声称游戏所有角色和容量变化。枪安装/合并枪、物品专属效果和地面溢出物跨进程保存未验。 |
| Lifecycle | 实际Harmony包裹BaseShop.Start迭代器/DoSetup、TickClientRecovery等待门；真实State setter、Talk计时、tk2d Play/SetFrame事件抑制及后续事件；真实恢复清理注销、延迟FSM绑定/重复OnEnable；精确注入post-shop失败验证真实事务清理。 | Unity对象/延迟Destroy/active层级/场景注册/协程时钟为明确模型；PlayMaker.Start/OnEnable/变量/SetState是接口模型，未执行资源action图。碰撞体只验证引用和数量，无真实物理/像素/Wwise。 |
| Checkpoint | 真实CaptureCheckpointPlayer及每人codec，实际host TickHostContinuation、client PrepareHostContinuationForFloorLoad→RestoreCheckpointPlayer→context→本人shop覆盖；主客概率相反、较新journal不覆盖checkpoint、新进程加载/留层两路、Gone/初始Gone连续回滚、先journal后checkpoint原始库存、跨层只装本人值、新局捕获保Rat/Beetle。 | 外层HostCheckpoint对象、receipt/网络/加载目标为窄替身；没有完整HCP归档Encode/Decode、屏障、layout或传输验收。新进程指重新创建全部插件/world并只传实际codec字节，未启动另一Unity实例。 |
| Codec | 真实完整CJ framing/Encode/Decode及原有完整性损坏负控，非空jail+shop+真实NpcTradeCodec非空嵌套；equipment用实际WriteRecoveryEquipment，测试截断/多余尾/NaN/重复anchor拒绝；真实CheckpointPlayer个人shop+交易往返。 | 当前schema按主线合成CJ15/HCP14的草位输入，未宣称旧12/13/14 writer兼容；没有伪写旧writer。Shop之外的实际交易支付执行/escrow、Ox/jail装配明确排除，非空codec不等于这些行为通过。 |

库存清除、stat重算、资源创建、渲染/声音、UI、wallet/receipt外围及其它NPC安装是替身；受测购买/概率/捕获/Shop恢复/公共codec本身均用实际源码。完整产品guard未删；本轮取消hash身份门不删除产品存档完整性逻辑。没有存档/正式插件写入或游戏启动。

正常加载模型按原生Start的首yield及IsGenerating等待推进，root初始active。`BaseShopController.cs:219`、`Dungeonator/Dungeon.cs:497`、`GameManager.cs:2068`和`RoomHandler.cs:580,633`只提供生成及加载门的源码依据；普通加载会发生inactive首yield中断尚未证实。两个条件场景显式制造未Started/首yield后停用：未启动可在显式重新启用后正常开始，已经启动的迭代器被停用后永久取消，不自动续Start。后者只能证明条件模型下门保持关闭，不是正常可达性或必须新增guard的证据。默认正常链不强激活远房造绿。

主线将另行安排Shop最终schema和旧writer兼容；Ox schema15真实task codec/非空task+Ox/旧12–14 writer另做窄适配，本轮不动Ox、不重跑150或七负控。

## 产品作者历史设计记录

原产品设计基线 `3333de2a`，隔离树 `etgm-npc-shop-recovery-20261115`，分支 `fix/npc-shop-recovery-20261115`。当时未编译、未运行专测/负控/实机，未push或改票面，尚无Shop专测fixture/runner。以下保留其来源与待验清单，不把本次静态检查追记为历史通过。

503中断后的已有编辑已保留并明确路径提交为`27a1528b`。随后正常merge指定main `57676130`，提交`c38cb5a4`；唯一冲突在ResetLocalSessionState，保main删除重复ResetCoopSession及shop新增ResetNpcShopRecovery。teleporter的Capture/Commit接线完整保留，未手搬未入main的Gunsling候选。Beetle首次consumer和空action优化随main进入，未重复实现。fetch时origin/main已前进至`5b3091eb`，本轮按明确指定目标合并，未纳入后续提交。

## 范围

地牢本人 `BaseShopController`：NONE、GOOP、BLANK、KEY、CURSE、TRUCK、BLACKSMITH、RESRAT_SHORTCUT。普通购买/偷窃直接给本人原物、支付本人钱包，不全队同步货架。原生 `PersistsOnPurchase` 保持可重复购买。

FOYER_META 和独立 MetaShopController 的大厅蓝图货架继续由原生存档和解锁层级生成，现役client journal不恢复Foyer。本轮只保存与地牢/续局有关的本人Beetle概率和必要资格，不将大厅重建补货改成地牢货位恢复。

Beetle首次清层概率消费者和空 `npcTradeActions` 早return已由主线PR1082完成；本树不改这两个消费者。

## 已核原生链

反编译根为安装游戏 `multiplayer_mod/decompiled`；以下都是源码/资源只读证据。

| 来源 | 实际行为及实现约束 |
| --- | --- |
| `ShopItemController.cs:471,668` | Interact/ForceSteal先给物、扣款，再PurchaseItem；偷窃概率、诅咒、IsThief等发生在后续。周期journal一次捕获结束后的完整inventory/钱包/shop值，不在PurchaseItem内提前落盘混合时点。 |
| `LootEngine.cs:413`、`PlayerController.cs:5314` | GivePrefabToPlayer直接Pickup/GetEquippedWith；满active栏掉旧持有物，不走Lost奖励溢出。 |
| `BaseShopController.cs:471` | 非persistent货位注销并Destroy，controller列表保留原索引。RESRAT的PurchaseItem即使actualPurchase=false也增加计数，并可递归ForceOutOfStock。恢复不得调用这些交易入口。 |
| `BaseShopController.cs:578,591` | 非Bello偷成功后概率0.1；被抓写caught、RefuseService及锁货；离房后Gone。主Bello概率/次数是静态，非Bello为实例。 |
| `BaseShopController.cs:219,661,822` | Start给主Bello概率+0.25；首次入房可重选第一组钥匙。恢复保存entered、第一组数量及实际货位，已恢复的延期Start不再加一次概率/重跑Gone。 |
| `ShopItemController.cs:62,504` | Rat key售价读AMOUNT_PAID_FOR_RAT_KEY总额；不够全款也会把本人现有金币投入分期。只保存装备/币不够。 |
| `BaseShopController.cs:1217` | 原MidGameStaticShopData仅主Bello概率/次数、空店和Junkan。context.shop为host值，不能当client本人值。 |
| `GameStatsManager.cs:589` | GetPlayerStatValue = 当前session + 各角色永久统计，不包括savedSessionStats。本候选从真实字段取总额，绕过生成窗口GetStat覆读；恢复只令当前session分量=快照总额−现永久分量，避免重播RegisterStatChange/成就/Save和重复加款。 |
| `BaseShopController.cs:862`、`ShopSubsidiaryZone.cs:79` | 主货架、第二组、副货架可能有空槽；按物理anchor保存，另外保原controller顺序，不用pickupId或压缩index定位物理货位。副组抽空会停用GameObject/刚体，恢复保有货位时恢复该组原可见/碰撞配置。 |
| `ShopItemController.cs:129,259` | InitializeInternal会写differentiator，祝福枪模式还会ForceOutOfStock并可能消耗鼠商quota/发事件；已确认journal商店的原生DoSetup及后续重建作用域抑制这两个初始化副作用，正常新生成不变。DoSetup finalizer恢复作用域。 |
| `BaseShopController.cs:680` | BeginState包含翻倍价格、锁货、事件、传送、Gone永久旗等副作用。journal直接还原已保存字段/物理和显示状态，不重新进入BeginState/NotifyStealFailed。 |
| `UltraFortunesFavor.cs:63,170` | Bello Gone销毁组件，OnDestroy不移除其两个PixelCollider。HCP留层仅当入层快照有护盾才移除保留的原碰撞体引用并用原配置恢复组件；原生Start完成后更新新引用，支持再次回滚。入层本就Gone不复活护盾。 |
| `tk2dSpriteAnimator.cs:609,769`、`AIAnimator.cs:1198` | Play默认处理起始帧事件，SetFrame(int)也默认处理事件。装配限定本人keeper的Play skipEvents=true，恢复clipTime/Playing及SetFrame(frame,false)，避免重放已过动画帧事件。Bello hide/button的AIAnimator动作也处于该作用域。 |
| `TalkDoerLite.cs:187,255,508` | IsInteractable和ForceNonInteractable分别生效；对话结束会暂设不可交互并启动m_setInteractableTimer。快照同时保存真实计时与标记，取消旧对话后还原，避免永久锁死或由旧计时重新解锁。 |
| `RoomHandler.cs:580,633` | 出生入口在生成完成后初始100帧保持各房激活，之后远房停用层级。恢复枚举当前scene含inactive的shop；原恢复tick等待保存过的shop完成Start后才启动事务及warp，避免warp停用远房终止未完成协程。不强激活全部房间，也不在提交后另装货架。 |
| `RewardManager.cs:728` | 后续选货读ExtantShopTrackableGuids。重建时仅撤换本shop原货单贡献并登记保存货物，同时恢复第一组、第二组及副货架m_shopItems，不保留本次重生成货单。 |

只读UnityPy 1.25.4：`shared_auto_001`五种非Bello商店的Main FSM均以Idle开始，Caught Stealing动作先SetMode为`modeCaughtStealing`，再说话；不应重放caughtStealing。RESRAT的Main有`currentMode`及`talkedThisTime`。本候选一次装回具名变量，等真实FSM Started/激活后设置Idle；绑定applied后不在每次房间re-enable重置后续状态。

Beetle资源为 `shared_auto_001` 的 `NPC_Beetle_Merchant_Foyer`，BaseShop type6、IsBeetleMerchant=true、forced tiers=true、两货位；不是地牢当层商店。原生 `Dungeon.FloorCleared` 按本端真实SHOP_HAS_MET_BEETLE将五主层概率写成.2/.4/.6/.8/1；`StartupFoyerChecks`读取两概率与SHOP_BEETLE_ACTIVE，售罄会清active及两概率。永久蓝图旗不跟随主机context复制。

## 接口与数据

专用实现 `src/EtgMultiplayerNpcShopRecovery.cs`。

- `CaptureNpcShopPersonal(PlayerController)` / `RestoreNpcShopPersonal(PlayerController, NpcShopPersonal)`：Bello stealChance/stolen/empty、本人IsThief、Rat key已付总额/选货seed、AccumulatedBeetleMerchantChance/AccumulatedUsedBeetleMerchantChance、真实m_flags的SHOP_HAS_MET_BEETLE/SHOP_BEETLE_ACTIVE。永久已见资格只补已有true；活动旗按快照true/false还原。没有抹除较新永久解锁，没有GameStatsManager.Save。
- `CaptureNpcShopRecovery(PlayerController)` / `RestoreNpcShopRecovery(ClientJournalRestore)`：个人块加本层shops及对应入层初始货位块。每shop保存类型/位置、购买数、偷窃概率次数/被抓、state/计时、first entry、锁货/keeper启用状态、禁交互及恢复计时、具名FSM mode、动画位置/Playing；每slot保存anchor位置、原index、实际pickup、币种、价格/override、acquired/售罄牌及原显示参数。初始货位随journal保存，用于“先journal新进程恢复、后HCP留层回滚”的连续路径，避免回到新进程随机重生的货架。
- `Write/ReadNpcShopPersonal`供每人CheckpointPlayer；`Write/ReadNpcShopRecovery`供ClientRecoveryJournal。缺块为null未知，不清空货位或推断从未购买。
- 运行期缓存当层实际货位、已销毁货位的状态和HCP留层所需的keeper配置；原生对象/组件引用不入盘。随Dungeon切换/显式session reset退役，没有新增交易或领取ledger。

同层journal在生成时仅识别pendingClientJournal里的旧shop，阻止其Start重复加概率/重跑Gone，不在预加载安装货架；clientHostResumeRequired时不采用较新的journal。`TickClientRecovery`的worldReady增加`NpcShopRecoveryReady`，等本次保存过的商店原生Start完成再进入既有事务。原RestoreClientJournalTransaction先装本人静态值，在warp前装货位，避免warp触发首次入房重选或停用尚在初始化的远房。新建root/售罄牌加入原restore.created，异常仍由原事务写failed并清理；取消时注销可交互、清待恢复状态。没有提交后的第二套安装事务或新恢复账本。

跨层预加载只还原个人块，不把旧层货架/免费次数装到新层；新层原生Start照常发生一次。HCP由每人CaptureCheckpointPlayer采个人块，主/客事务均先应用context，再用对应participant快照覆盖个人静态；不读较新的client journal。留在目的层的客机恢复本层初始货架和keeper，补与一次原生Start相同的Bello +.25，清对应Bello旧反应缓存，避免回滚后再次套入旧Hostile/Gone。FOYER/新局捕获清Bello当局次数/概率/IsThief，不清永久Rat/Beetle数据。

## 原产品冻结路径（历史）

- 新产品：`src/EtgMultiplayerNpcShopRecovery.cs`。
- 既有接线：`src/EtgMultiplayerNpcInteraction.cs`、`src/EtgMultiplayerRecoveryJournal.cs`、`src/EtgMultiplayerRecoveryCommit.cs`、`src/EtgMultiplayerReconnect.cs`、`src/EtgMultiplayerHostCheckpointState.cs`、`src/EtgMultiplayerHostContinuation.cs`、`src/EtgMultiplayerMod.cs`。
- 原产品提交唯一新增测试目录文件为本来源设计文档；当时未创建`NpcShopRecoveryTests.cs`/runner。九份既有fixture补无shop依赖，见下节。该次未生成DLL/测试目录，不能据此宣称专测通过或可部署；现役独立夹具见本文开头。

## 主线schema协调（未完成，不能部署）

本树合并最新main后，实际格式为 `ClientJournalFormat=15`、`HostCheckpointFormat=14`、`compat309/0.309.0`；本分支没有自行增号。当前新增尾部只是整合草位：CJ在jail后追加shop；CheckpointPlayer在npcTransactions后追加personal。主线须把最终顺序/格式/compat与其它并行schema一并确认，并生成可部署候选。

旧CJ12无jail/shop，旧CJ13无shop，均保null未知；旧HCP个人无shop也保null，保原有行为，不能猜成全新概率。格式放行只在主线已有UnpackRecoveryFile入口完成，不自建schema框架。原kind和完整性逻辑保持。

## 共享fixture依赖提示

依用户授权，以下现役提取入口的既有fixture已最小接线；无shop场景使用null/缺块替身，非空shop输入明确不支持，不代shop真实实现或codec验收。没有运行这些入口，也没有改历史fixture或hash脚本。

- `test_npc_jail_key.ps1`、`test_npc_ox_recovery.ps1`：CaptureClientJournal/RestoreClientJournalTransaction/CleanupClientRecoveryStage新增shop捕获、安装和取消方法。
- `test_recovery_journal_income.ps1`、`test_recovery_floor_receipt.ps1`、`verify_recovery_journal_spans.ps1`及依赖它的completion/handshake入口：真实journal类型/codec和预加载增加shop成员/方法。
- 上述income/floor入口的TickClientRecovery新增`NpcShopRecoveryReady`明确true替身；HostContinuation选项还需本人覆盖/留层恢复空实现。
- `test_recovery_save_slot.ps1`、`test_npc_gun_payment.ps1`：CheckpointPlayer类型/codec及CaptureCheckpointPlayer增加personal块。
- `test_ark_route.ps1`：PrepareRecoveryForFloorLoad增加个人块消费。通用ApplyCheckpointNativeContext保持原接口，NpcRainbowMode/Shortcut直接调用它的语义不改；真实HCP事务外围增加本人覆盖。
- 需要实际完整编译确认所有声明/提取消费者；本次没有运行或宣称通过。

实际修改九份：`NpcJailKeyTests.cs`、`NpcOxRecoveryTests.cs`、`RecoveryJournalIncomeTests.cs`、`RecoveryCommitFixture.cs`、`RecoveryInventoryFailureTests.cs`、`RecoverySaveSlotTests.cs`、`NpcGunPaymentTests.cs`、`ArkRouteTests.cs`、`TeleporterEyeTests.cs`。HostContinuation所用CheckpointPlayer声明实际在RecoveryInventoryFailureTests，未改RecoveryHostContinuationTests。SaveSlot的capture提供仅供既有newRun字段赋值的空个人对象，writer显式编码缺块，不验shop个人值；ResetLocalSessionState新增reset空入口。gun-payment同时提取CJ与CheckpointPlayer，两个codec尾部都只接受缺块。TeleporterEye保真实位置链，仅新增shop capture=null/restore空边界。

main的teleporter新增Capture/Commit引用也影响上述旧夹具：income/save-slot/jail补明确无teleporter位置的tick/字段，Ox补对应事务字段；这些不是teleporter行为测试。jail schema截断反例改为同时去掉空shop尾字节及jail末字节，仍检验截断jail拒绝，未改变旧12历史writer或合法nested codec。

冻结检查只做Git差异、现役gitea_sync安全检查和C#5语法解析（partial及九fixture共十文件，零语法错误）；没有语义绑定/编译或行为证据。全合并diff-check命中main已存在证据JSON的CRLF，保历史文件不改；候选相对main的diff-check通过。专用partial为937行/38方法，RestoreNpcShopState为180行；其货位重建、keeper状态/FSM及Bello动画处理是独立复杂度审查重点。本轮未为缩行另建通用框架，也未扩展产品范围。

## 待独立验收

1. 真ShopItem Interact成功购买及普通/ForceSteal后，完整journal roundtrip，新player重建同层：物品/钱包/诅咒保留，已买物理货位不再卖；同类重复pickup不同货位、persistent物、空第二组/副组均区分。禁止将给新物/旧active掉落替成Lost成功。
2. 非Bello偷一次0.1、失败拒售、离房Gone恢复；捕获后mode继续自然更新，inactive启用只装一次，不重播对话、支付、概率变化或旗。对话结束短暂不可交互计时与ForceNonInteractable须分别验证；动画已有帧事件不重放，后续正常帧继续。
3. RESRAT第四层已领1/2、第五层额度、达到额度递归售罄恢复；不通过ForceOutOfStock造绿。Rat key部分支付扣款与真实总额一致，已有永久分量/正常退出已写入分量后仍不双算。
4. HCP host/client概率不同；checkpoint之后journal较新；新进程真实加载和仍站本层两路径都按各自checkpoint回到入层状态。检查Bello曾Gone及入层已Gone两种碰撞体、行为/显示恢复、连续两次回滚和旧反应帧退役，不把本轮内存原生Start缓存伪造成磁盘历史证据。保存过的商店Start须完整结束后才启动恢复事务及warp，异常不能放行。
5. 两个Beetle概率、本人已见/active false保存，新进程及HCP按本人值；主线首次消费者另验，不能仅恢复旧0值就宣称首次产生进度已解决。
6. 真实CJ15/旧12/13合法payload，真实嵌套NpcTradeCodec；HCP14真实个人codec、其它kind拒绝规则。旧writer兼容与最终部署格式确认完成前不跑旧hash入口。
7. 分别关闭实际capture、restore、HCP本人覆盖、Rat统计修正作接口负控。若无历史旧源码结果，明确称接口负控，不称真实修前源码红。

Bello物理index错位没有已证真实生成反例，不在本轮新增缺陷结论；Gone原生解锁Payday结论不撤回。瞬态魅惑/隐身来源自身生命周期、全量永久商店成就统计及大厅完整存档事务不由本候选冒充完成。
