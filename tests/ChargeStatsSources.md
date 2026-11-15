# 蓄力终值贯通夹具（#1060）

真实基线 `f46321dd`，产品提交 `d99b52aaba53aa75c478c49f3c1c3cec303c50e9`，与#1061共用PR1062，已合入。执行时组合compat293，后来保留NPC挑战/个人奖励main后最终顺延295，wire255。版本及最终组合编译见专题，不据此重复已结束的focused。

独立执行输入 `ce741eac`：ChargeStats候选23/0、真实基线恰好12指定失败/11通过、0CASE_ERROR；双侧compiler0、警告33/37、test0/1、runner0。Presentation104/0、26警告；StatsConvergence62/0、22警告，两者compiler/test/runner均0。产品与fixture独立审查接受；实现者未执行。完整组合编译按专题记录，未实机、未用WINDOW、无N/T。

## 实际抽取与模型边界

复用 `test_dual_wield_operation_temp.ps1 -Suite ChargeStats`，以 PowerShell AST 读取 `test_weapon_presentation.ps1` 的字面量成员表，不执行其历史 hash/local 流程。完整成员以 Roslyn span 提取；多变量字段按声明 span 去重，不给产品方法注入替代逻辑。候选取当前工作树，负控取真实基线；两侧分别使用对应版本的完整 `EtgMultiplayerStatsWire.cs`，不能给基线拼接新 wire 实现。

新夹具实际经过：

`CollectLocalStatValues → BuildPlayerStatsPacket → AcceptPlayerStats → BuildPlayerStatsSnapshot → HandlePlayerStatsSnapshot → PlayerStatsTable → UpdateRemoteGunVisual → UpdateRemotePrimaryGunVisual → UpdateRemoteChargeVisual → ResolveChargedModule → ProjectileModule.GetChargeProjectile → SpawnRemoteChargeLevel`。

主机接纳方法是 `AcceptPlayerStats`。连接槽位由模型直接传入该真实 handler，包内声明槽位与连接槽位不同的用例检查实际 mismatch 计数及落表归属。字节包直接递送，不运行 SDK、World dispatcher、统计发送节拍或实际网络。统计发送/重发/漂移收敛仍由现役 `test_stats_convergence.ps1` 原用例承担；这里只将其四行快照硬编码长度从408改为428，其余断言不删。

`ChargeStatsTests.cs` 的 `PlayerStats.GetStatValue` 仅返回外部给定的最终属性值，并记录读取索引；不模拟装备重算。实例的 `RecalculateStats` 是计数边界，实际链不得调用。资源与 Unity/tk2d/DB/VFX 出口复用 Presentation 模型；按 footer/descriptor 建立真实产品接收状态，人工推进 `BraveTime.DeltaTime`。VFX 检查观察产品 level、spawn计数及 clone 对模型资源数组的引用，不证明真实 prefab、池对象或像素已生成。

唯一在 CLR 模型中执行的原生方法是外部只读 `decompiled/ProjectileModule.cs:434` 的完整 `GetChargeProjectile(float)`。runner 读取调用者提供的 `-NativeModuleSource`，精确定位一个方法，仅在本次 TEMP 模型内替换同名常量桩，并补模型的 `ChargeProjectile.ChargeTime` 与 `PlayerController.stats` 字段。原生方法正文不入库，源路径及起始行写入 spans。其阈值选择逻辑不在夹具中重写。未执行原生 Gun 输入、计时、攻击、属性重算、prefab加载或 VFX 副作用。

资源输入沿用 Carson 的独立只读核验：354 Military Training 的 stat25 倍率1.2，陆战队初始354；328 Charge Shot 唯一档 `ChargeTime≈0.6`、UsedProperties18含 UsesVfx、池名 `VFX_Charge_Shot_Charge`。模型给这一档 `0.6f`、UsesVfx=true 与同名资源标识，不把命名对象当真实资源。原生 `Gun.cs:4131`／`:4293` 使用 `DeltaTime × ChargeAmountMultiplier`；0.5秒×1.2跨到0.6阈值是源码与模型推导，不是实机测量。

## 固定正反控

ChargeStats固定23个名称，执行结果符合预先冻结的判据：候选23通过，真实 `f46321dd` 仅下列12个断言失败、其余11个通过。12是断言数，不是12种机制；其中7个是新增采集/布局合同，5个是消费者观察，跨档及对应pool两个断言观察同一延迟缺陷。

| 类别 | 精确基线失败名 | 观察 |
|---|---|---|
| 采集/布局 | charge-stat25-appended | 尾部追加25，count20 |
| 采集/布局 | charge-actual-collect-final-value | 实际采集读取25并保留1.2终值 |
| 采集/布局 | charge-uplink-108-count20 | 0x94为108B，尾项索引25及其终值 |
| 采集/布局 | charge-snapshot-104-per-row | 0x95每行104B，单行快照116B |
| 采集/布局 | charge-snapshot-mirrors-final-value | 接收表第20项保留1.2 |
| 采集/布局 | charge-rejects-old-uplink-shape | 当前新布局拒绝旧103B/count19 |
| 采集/布局 | charge-rejects-old-snapshot-shape | 当前新布局拒绝旧单行111B/count19 |
| 跨档延迟 | charge-training-reaches-at-half-second | 首帧初始化后累计0.5秒应为elapsed0.6、level0、spawn1；基线仍0.5、未跨档 |
| 跨档延迟 | charge-training-uses-resource-pool-clone | 同一0.5秒时刻应已有对应模型资源的独立pool wrapper |
| 倍率语义 | charge-zero-keeps-zero-clock | 已有0终值必须保持0，不回退为1 |
| 槽位归属 | charge-slot-two-uses-own-final-value | slot1为0、slot2为2时，直接调用真实slot2消费者，0.3秒累计0.6 |
| 镜像更新 | charge-new-mirror-value-updates-live-clock | 同charge先0倍率0.3秒，再收到1.2并推进0.5秒；elapsed应0.6且不重建state，基线为0.8 |

11个通过对照保留原19索引、连接槽位权威、非finite拒绝、不主动重算、到档前等待、稳定档仅生成一次、无行默认1、其他槽位不污染主手、离开charge退休、新operation从0开始、真实stats会话reset恢复无行默认。

基线19项仍能编译并正常运行：夹具不直接引用新 `ChargeAmountPosition`／`ValueFor`。`collected[19]` 与镜像 `row[19]` 均在长度等于20的短路条件之后；108B／116B尾字段也先检查实际长度。负控的旧包是候选/基线各自实际编码包截取到旧布局并恢复count19，基线应正常接纳，不靠越界异常制造失败。跨档前pool检查先判levels.Count，未创建level只返回false。

runner 要求总数及完整名称集合一致，基线退出码1且失败名称精确等于上述12个；候选退出码0且零失败。任何编译失败、CASE_ERROR、异常、超时、漏项、多项或其他失败均是执行失败，不能当作预期负控。

## 相邻依赖与范围

- `-Suite Presentation` 仍使用原始共享 `GetChargeProjectile` 常量桩，固定原104项；原生替换仅在 `-Suite ChargeStats` 分支作用于内存/TEMP副本。共享 `WeaponPresentationTests.cs` 没有修改，旧104项不证明真实阈值。新增真实 `statsTable` 字段抽取及完整 StatsWire 依赖，无表默认1来自产品表，不用新常数getter冒充。
- 原 Presentation 依赖的完整 PastSceneWire/Protocol/ReliableStream 保持；Past flags/ghost材质仍是原未验模型边界。新套同样编译这些依赖，不扩Past验收。
- 另一个读取同成员表的 `test_primary_weapon_playout.ps1` 补完整 StatsWire；同时补共享模型已有 PastSceneWire 类型的完整源码依赖。只做依赖接线，不要求重跑历史 #868 正反控，也不把旧hash runner列为新增验收。
- `ResolveChargedModule` 消分配只静核：保持gun为空返回null，Volley或其projectiles为空时尝试DefaultModule，非null空列表不回退；按现有顺序返回首个非null、Charged且chargeProjectiles非空的模块，不按UsesVfx重排。每个合法主手显示帧可达本消费者，修改消除临时模块List/复制，不报告GC/FPS收益。原生完整多模块/副手charge、274 override muzzle及起点误差不在本票范围。

## 已执行入口与清理

以下三套已由独立执行者完成，不重复；实现者没有运行。实际独占TEMP目录依次为 `etgm-charge1060-current-20261115-r1`、`etgm-charge1060-presentation-20261115-r1`、`etgm-stats-837-charge1060-20261115-r1`：

1. `pwsh -NoProfile -File tests/test_dual_wield_operation_temp.ps1 -Suite ChargeStats -Out "$env:TEMP/etgm-charge1060-r1" -NativeModuleSource 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled/ProjectileModule.cs'`：候选23项与真实基线精确12败/11通过。
2. `pwsh -NoProfile -File tests/test_dual_wield_operation_temp.ps1 -Suite Presentation -Out "$env:TEMP/etgm-charge1060-presentation-r1"`：新编译输入的104项回归，不拿 #1050 旧结果替代。
3. `pwsh -NoProfile -File tests/test_stats_convergence.ps1 -OutputDirectory "$env:TEMP/etgm-stats-837-charge1060-r1"`：保原收敛用例，仅四行长度按428B。

最终完整插件编译由 lead/executor 在组合候选另行执行。旧 #1050 DualWield、Batch73、Dedupe28、LifeOrb及历史失败结果不改写，本票不要求重跑。

TEMP runner 沿用既有清理：先核输出绝对路径、祖先非重解析点、所有者、活跃消费者；只逐个删除本次登记的源码/exe，保日志、spans及result，不递归删目录。含原生方法的模型副本进入同一登记清单；外部原生源码只读，不作为清理目标。不触碰local、游戏资源、正式插件或共享工作树。

三套生成物均已清理，保原日志/spans/result（Stats套仅有compile.log/test.log/result）。独核已只读核正反控原日志，不把七项新布局断言当七个产品行为缺陷，也不把真实档位选择的CLR执行当原生游戏输入/像素验收。
