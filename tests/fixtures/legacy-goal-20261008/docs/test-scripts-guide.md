# 测试脚本使用手册

2026-10-11 当前增量：候选协议131，已接受检查点仍为V45；全量玩家可见机制与效果同步尚未验收，不能以重启、八组首轮或V46替代完整目标。[重启观察器及原生证据](../local/sync-implementation-20261009-084000/recovery-restart-observer-native-20261011.md)与[恢复失败保护及原生故障证据](../local/sync-implementation-20261009-084000/recovery-failure-protection-native-20261011.md)各自限定证明范围，所有修复前失败保留。下方较早批次是历史记录，不代表当前候选的原生验收。

历史协议115统一实机`build/real-play-20261008-191941-864`已终止FAIL：B在巨龙战斗中倒地，不能恢复旧场次，也不能用下方离线通过覆盖实机失败。[终态与Pi复核](protocol115-native-postrun-20261008.md)记录49输入、正式五文件及四所属进程审计；存档缺失8／新增4／元数据3及失败标签保留。UTC配对战斗分析已独立复现，但不是ABBA或因果证明；原始分析和输入哈希在该场次`review/paired-combat-*`，不是新实机运行器。[以撒经验](isaac-coop-lessons-20261008.md)仅用于借鉴现有模式，不授权换架构或新实验。以下预检、编译与测试记录保留各自历史时间边界。

金蛇目录空槽候选：`tests/test_bashellisk_materials.ps1`通过1064检查／142完整变异，证据`build/bashellisk-materials-20261008-214558-406`；10输入对和7个真实API程序集独立复核无漂移。只读资源检查确认实际引用的`VFX_Enemy_Collection`第11号槽为空、零定义引用；现在仅允许这种双表CLR空值且未引用的槽，被引用／单边缺失／已销毁／后续替换仍拒绝，不退回旧格式掩盖缺失。`tests/test_bashellisk_death_visual.ps1`串联实际采样／B9／资源／视图，通过100集成检查／18完整变异、31诊断检查／15完整变异及40粒子、54旧视图检查／17首失败变异，13输入对／10程序集无漂移；证据`build/bashellisk-death-visual-20261008-214833-532`。相邻资源29／4首失败变异、线格式5608／16通过。均无参数、PS7、不启动游戏；资源脚本的`--resource-catalog`是序列化资产检查，不是Unity运行。未完整构建／部署／冻结，已交付实验包不含修复；原生错误没有槽身份，不能追认唯一原因或关闭实机FAIL。[专题及哈希](bashellisk-death-20261007.md)。

21:26激光重叠分片候选：`tests/test_mimic_beam.ps1`，无参数、PS7、不启动游戏。实际接收器零丢包反例原先259检查／40失败；现以每敌人8代、全局384帧／4MiB有界并发组装，保留0.25秒组装和0.35秒显示期限。419编码／285运行时检查、92完整变异、8接线及真实API编译通过，17输入对／10程序集／原生提取片段独立复核无漂移；证据`build/mimic-beam-20261008-212412-788`。覆盖连续交错、容量、冲突、停止、回绕和清理，不是实机连续性或卡顿改善证明。[专题及哈希](r87-mimic-beam.md)。源码已变化，旧构建／冻结不能代表此候选，已交付实验包不含本次修复。只读复核发现正式插件已变为实验包DLL哈希81A1BE...；本轮未写入或回退，不能沿用此前“正式文件未变”作为当前结论。

协议115[增量审查](protocol115-candidate-review-20261008.md)已完成源码及83任务行复核，审核仅绑定诊断候选，不改变验收状态。当前协议补跑金蛇捕获22／池归属66／17完整变异、视觉89／18与诊断31／15、传输49／10首失败变异、联合生命周期13，以及覆盖分析104／6均通过；输入／API无漂移。既有`run_real_play_probe.ps1`已完成COMPILE_ONLY，证据`build/real-play-20261008-185413-999`，49输入及两端存档无漂移、启动0进程；Boss Rush门禁162／29，另有实际结算方法69检查／34完整变异通过。只清除离线冻结前置门禁，不是实机验收。冻结工具现纳入`.py`及`.cpp`源码，最终数量以新快照清单为准。

协议115批次离线复测及构建身份见[预检记录](protocol115-preflight-20261008.md)：激光419／219／81、金蛇材质1021／130、墙Boss521／252、枪矿者拖尾721／247、骷髅烟雾610／254均在新协议下通过。共用`test_beholster_charge.ps1`复跑310检查／45完整变异／11接线，现增加16输入快照对与10个真实API哈希前后校验及异常拒绝；覆盖蓄力、美杜莎枪口与骷髅眼睛。该记录不是完整审查、启动冻结或原生验收，下面各专题旧证据仍保留其时间边界。

预算诊断按需格式化：`tests/test_work_governor_reporting.ps1`，无参数、PS7、不启动游戏；提取实际Update尾段、报告／帧采样／重置方法及常量，并编译完整预算调度器，仅增加报告次数计数。43检查／14完整变异／4接线通过，5输入对无漂移。覆盖报告时间边界、开关、加载、重置、日志失败、帧统计保留及当前帧输出；3601帧模拟只格式化两次，全部帧样本保留。证据`build/work-governor-reporting-20261008-175355-847`；不是原生分配字节、FPS或卡顿改善证明。详见`docs/work-governor-reporting-20261008.md`。

金蛇材质状态候选：`tests/test_bashellisk_materials.ps1`，无参数、PS7、不启动游戏；实际模块与引擎替身执行1021检查／130完整变异，并以7个真实程序集编译。覆盖受击材质副本、两种描边、精确集合／材质表／平台实例绑定、HDR／浮点位保持、失效绑定及自有材质清理；固定身份目录验证同名／真实哈希碰撞、表快照漂移、1024集合／4096累计材质槽边界，以及独立双端目录经过B9往返后的部件独立材质所有权。160字节材质描述已接入可选B9部件，新格式240字节／4部件，旧格式80字节／14部件保留；覆盖全34参数、非法报文原子拒绝、矛盾分片封锁、相同重传幂等、丢包及序号回绕。共享材质替身提取后10输入对无漂移，全部变异正常退出且跑完1021检查。证据`build/bashellisk-materials-20261008-164334-374`；相邻线格式5608检查／16变异为此前已通过结果。实际采样／资源／绘制接线另由下述visual脚本验证，不代表网络或GPU验收，不能关闭R90材质拒收。详见`docs/bashellisk-death-20261007.md`。

金蛇死亡观察器：`tests/test_bashellisk_death_capture.ps1`，无参数、PS7、不启动游戏；实际捕获／采样／B9代码与引擎替身执行22项捕获检查、66项池化归属检查及17个完整变异。覆盖原生迭代、精确特效对象、嵌套池、原始模板与材质回调、回收／异主复用排除、重新准入分配新ID、已分离子物体独立生存期、绑定失败、128次累计生成及清理。每个变异退出1且跑满66项并出现预期失败；入口不提供跳过变异开关。证据`build/bashellisk-death-capture-20261008-173512-340`含12输入快照对、结果及日志；反射核对7个原生API签名，实际加载的2个程序集哈希无漂移。未执行原生Harmony安装、Unity池行为、网络或GPU，不能关闭实机FAIL。

金蛇原生死亡契约：`tests/test_bashellisk_native_death.ps1`，无参数、PS7、不启动游戏；提取反编译原生协程并在引擎替身上执行12项检查，覆盖逐段顺序／间隔／拾取物伤害及最终销毁。不是客机重放或GPU验收。

更新：2026-10-08。适用于当前工作目录，后续新增或变更测试入口时同步维护。

本文件说明如何运行测试和阅读结果；当前任务、构建身份和验收状态以 [GOAL.md](../GOAL.md) 第1.0节为准。历史测试成功不表示当前源码已经复测，离线通过也不表示实机通过。

原生重叠豁免寻路：`tests/test_fullrun_ghost_obstacles.ps1`，无参数、PS7、不启动游戏；提取实际障碍判定方法，11项定向检查与1个旧逻辑反例验证只读豁免、撤销与角色边界，不执行旧水桶场景，也不替代完整夹具编译或原生通行验收。

死亡异常诊断：`tests/test_boss_death_diagnostics.ps1`，无参数、PS7、不启动游戏或写入构建产物；提取真实日志表达式，9项检查验证身份、内层异常与堆栈保留，结果输出到控制台。不是死亡演出或清理路径的实机验收。

集合行走离线回归：`tests/test_fullrun_assembly_walk.ps1`，无参数、不启动游戏，输出 `build/assembly-walk-*`。提取真实集合点读取方法，验证门口返回集合点、首次行走等待、绑定／登场／提交／异房间边界，保留原房间距离及75秒超时接线，含7个变异。完整夹具仍使用统一入口 `run_real_play_probe.ps1`；编译验证省略两个实机开关，不能绕过产品审查哈希检查。[当前候选与编译证据](assembly-walk-20261007.md)

10-06全83项源码／证据盘点见[批次清单与缺口](goal-audit-20261006.md)和[逐项JSON](../tests/goal-audit.json)。新运行冻结该清单；FullRun产品哈希变化时必须先复核清单，不能机械替换哈希绕过校验。`fullrun-coverage.json`的`auditReview`和各任务`implementationReview`只是计划／实现审查，与本轮`status`分开；旧批次无清单时记`UNAVAILABLE`，不追改旧冻结。

## 1. 环境与安全前提

使用 PowerShell 7，禁用 profile。当前机器启动命令：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile
```

以下命令均在这个 PowerShell 7 会话内执行：

```powershell
Set-Location -LiteralPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
```

- 需要完整游戏目录、`EtG_Data\Managed`、`BepInEx\core` 和 .NET Framework C# 编译器。脚本使用游戏原生程序集或从实际源码提取的离线夹具，不是通用 `dotnet test` 工程。
- 先离线回归，再冻结源码、产品 DLL、脚本、配置、种子和存档输入，最后统一实机。不要因交接重复已经完成、输入未变的同一批测试。
- 当前用户已要求停止隔离研究并豁免存档保护；本任务实机显式使用 `-SaveProtectionWaived -PrimaryDisplay`，记录 `saveChangesAllowed=true`、`nativeIsolationVerified=false`，不再要求存档备份或原生存储隔离门禁。详见[当前授权策略](../local/sync-implementation-20261009-084000/native-test-policy-20261011-113312.md)。不带豁免开关的历史严格模式仍保留，但不是当前任务的前置条件。
- 存档豁免不授权部署正式插件、改动配置或游戏资源、重置基线、回写正式文件、清除旧失败或日志。候选身份、正式五个非存档文件、所属进程、窗口与运行异常仍需核验；实机仍须同时提供 `-LaunchGame -UserAuthorizedLive`。
- 实机显式使用 `-PrimaryDisplay`，保留整房视野及原生过场，不抢焦点、不发全局键鼠。不得强杀 Boss、传送、强制门或 ready、移除危险弹幕来获取 PASS。
- 下文 FullRun 的100血、指定降血及临时盾属于历史专项设置，不适用于当前全量同步任务。当前任务禁止用加血、改伤害、强制推进或改变原生 AI/物理制造 PASS；选择入口前须审查实际可达夹具路径，不能仅凭模式名称认定符合要求。
- 不部署正式插件；不要使用 `build_and_run.ps1` 的默认模式或 `-DeployOnly`。

## 2. 入口速查

| 目的 | 当前入口 | 是否启动游戏 |
| --- | --- | --- |
| 构建候选产品 | `build_and_run.ps1 -BuildOnly` | 否，不部署 |
| 协作、路线、物品、统计等离线回归 | 下文第3节的 `tests/test_*.ps1` | 否 |
| 普通 FullRun 夹具编译与运行准备 | `tests/run_real_play_probe.ps1 -FullRun ...`，不带 `-LaunchGame` | 否，但会创建运行目录、备份和准备测试运行环境 |
| 客户端完成握手专项 | `tests/run_real_play_probe.ps1 -RecoveryCompletion -SaveProtectionWaived -PrimaryDisplay -ProductPath <候选DLL>` | 无实机开关时为 COMPILE_ONLY，启动0进程；受控同角色恢复，不是进程重启 |
| 客户端进程重启专项 | 同一入口，使用 `-RecoveryRestart` | 先 COMPILE_ONLY，再用其 `inputs/EtgMultiplayerMod.dll` 加两个实机开关；运行器负责原B中断和替代B的生命周期 |
| 原生恢复失败专项 | 同一入口，使用 `-RecoveryFault HealthCallback`、`InventoryAfterDestroy`、`InputRelease` 或 `Persistence` | 各自先 COMPILE_ONLY，再冻结DLL实机；普通第二层检查先完成，故意失败的保护态不冒充可玩恢复 |
| 主机检查点原生失败专项 | 同一入口，使用 `-HostContinuationFault` | 先 COMPILE_ONLY，再冻结DLL实机；实际持久检查点、原生上下文后置故障及三次重试，属于同进程受控检查，不是主机进程重启 |
| 主机进程重启专项 | 同一入口，使用 `-HostRestart -FloorCount 3` | 先 COMPILE_ONLY，再冻结DLL实机；运行器中断原A并保留B，替代A点击原生续局菜单，双方恢复第二层后继续第三层；入口和楼层切换仍是受控场景 |
| 普通主线实机 | 同一入口，增加 `-LaunchGame -UserAuthorizedLive` | 是 |
| Abbey 隐藏路线 | 同一入口，设置 `-FullRunRoute Abbey` | 由 `-LaunchGame` 决定，当前仍待天然路线实机验收 |
| 已结束批次的体验分析 | `tests/analyze_probe_experience.ps1 -Run <目录>` | 否 |
| 全量任务覆盖报告 | `tests/analyze_fullrun_coverage.ps1 -Run <目录> [-OutputDirectory <新报告目录>]` | 否；拒绝覆盖已有报告，重分析使用独立输出目录 |
| 83项清单完整性与关闭状态检查 | `tests/test_goal_audit.ps1` | 否；不是83项实机测试 |
| Boss Rush | 第8节维护专栏 | 统一入口尚未提供可用参数 |

不要把所有 `test_*.ps1` 或历史 `run_*.ps1` 不加区分地批量执行；部分旧脚本有历史兼容性要求、停用标记或独立场景限制。

## 3. 常用离线回归

先构建产品，仅编译、不部署：

```powershell
& .\build_and_run.ps1 -BuildOnly
```

输出应包括 `BUILD-OK NOT-DEPLOYED`，候选 DLL 为 `build/EtgMultiplayerMod.dll`。它不会自动把随后所有夹具都编译一遍。

按改动范围选择下表，不需要每次全跑。无参数脚本通常已经包含自己的变异检查，不能统一追加 `-Mutations`、`-BaselineOnly` 或 `-SkipMutations`。

| 脚本及推荐调用参数 | 检查范围 |
| --- | --- |
| `tests/test_probe_recovery_restart.ps1` | 164项物理连接观察器/回执契约及14个编译变异；拒绝显示用Peer、旧连接、错误身份、未就绪与过期对象，不是Unity执行 |
| `tests/test_recovery_completion.ps1 -OutputRoot <台账目录> -Label <标签>` | 当前244项精确源码投影回归；恢复失败后即时输入/伤害保护、租约退役、重入、二次保护异常及失败收据保留。原生和传输为替身 |
| `py -3.13 -B tests/test_recovery_protection_review.py --before <244项旧结果> --after <244项新结果> --source-before <完整冻结源码> --build <完整构建> --equipment <479项结果> --post <90项结果> --nonce <83项结果> --out <新目录>` | 31个匹配旧反例、9个编译变异、21项证据拒绝、8项投影拒绝及287源文件/17真实API引用；独立离线产品路径核验，不是原生验收 |
| `tests/test_probe_recovery_fault.ps1 -OutputRoot <台账目录> [-NativeRuns <实际场次目录数组>]` | 1020项严格类型、身份、配对、故障边界、持久化字节与观察器契约；可复核已有场次的原始回执及文件哈希，不重新执行Unity，不把失败场次改成通过 |
| `tests/test_recovery_journal_income.ps1 -HostContinuation -Label <标签>` | 63项检查点原生准备、失败隔离、身份退役、重入、容量和语义重复检查；原生对象/NPC/检查点编码为替身 |
| `py -3.13 -B tests/test_recovery_host_continuation_review.py --before <63项旧结果> --after <63项新结果> --source-before <完整冻结源码> --build <完整构建> --equipment <479项结果> --post <90项结果> --completion <244项结果> --out <新目录>` | 53个匹配旧反例、22个编译变异、17项证据拒绝、8项投影拒绝及287源文件/17真实API引用，详见[检查点原生增量台账](../local/sync-implementation-20261009-084000/recovery-checkpoint-native-20261011.md)；不是Unity或进程重启验收 |
| `tests/test_probe_host_continuation_fault.ps1 -OutputRoot <台账目录> [-NativeRuns <实际场次目录数组>]` | 268项严格回执/配对/哈希契约；仅复核原始证据，不重新执行Unity |
| `tests/test_probe_host_restart.ps1 -ProductPath <候选DLL> [-NativeRuns <实际场次目录数组>]` | 749项回执、受管中断、角色楼层、检查点字段/名册类型及物理连接契约，含24项投影观察器用例和3个编译变异；复核不是Unity执行 |
| `tests/test_environment_identity.ps1 -Label <标签>` | 50项精确环境身份、请求种类、漂移、负缓存与查找预算控制；原生容器、扫描、踢动物绑定和传输为替身 |
| `py -3.13 -B tests/test_environment_identity_review.py --before <50项旧结果> --after <50项新结果> --source-before <完整冻结源码> --build <完整构建> --terminal <41项终态控制> --out <新目录>` | 18个匹配旧反例、9个编译变异、20项证据拒绝、8项投影拒绝及287源文件/17真实API引用；[主机重启与环境身份台账](../local/sync-implementation-20261009-084000/recovery-host-restart-environment-20261011.md)分别记录实机证据与限制 |
| `tests/test_shrine_identity.ps1 -Out <新目录>` | 42项实际名册/身份公告到神龛准入、结算、恢复和旁观补发回归，真实连接与已接纳身份分离；匹配旧版39失败、当前零失败，28个编译变异见[神龛身份候选台账](../local/sync-implementation-20261009-084000/shrine-identity-candidate-20261011.md)。完整身份产品与22项精确源码投影、真实Harmony执行，原生/时钟/传输仍为替身，不执行外层world envelope或Unity |
| `py -3.13 -B tests/test_shrine_identity_review.py --before <旧结果> --after <新结果> --source-before <旧完整源码> --lifecycle <153项结果> --build <完整构建> --out <新目录>` | 独立验证42项匹配回归、28个实际编译变异、16项证据拒绝、6项投影拒绝、153项共享控制、285到285源文件精确差异及26项真实API/IL契约；拒绝覆盖旧目录，不授权部署或原生启动 |
| `tests/test_shrine_transactions.ps1 -Out <新目录>` | 当前协议130的神龛事务、同身份恢复结算、旁观端补发、回放积压及共享预算；153项匹配回归、78个编译变异、14项证据拒绝和26项真实程序集契约见[神龛投递候选台账](../local/sync-implementation-20261009-084000/shrine-delivery-candidate-20261011.md)。完整源码在真实Harmony与受控原生/传输替身上执行；`-Source <冻结源码目录> -ExpectFailure`保留旧路径反例，不是Unity或双端实机验收；前118项和94项历史证据见[恢复台账](../local/sync-implementation-20261009-084000/shrine-recovery-candidate-20261011.md)及[初轮台账](../local/sync-implementation-20261009-084000/shrine-transactions-candidate-20261011.md) |
| `py -3.13 -B tests/test_shrine_transaction_review.py --before <协议129旧结果> --after <新结果> --recovery-before <初轮协议130结果> --delivery-before <恢复候选结果> --source-before <协议129旧完整源码> --build <完整构建> --out <新目录>` | 独立核验神龛完整源码、三个冻结基线、编译器/程序集/产物身份、匹配用例、全部编译变异和原生API/IL；`--recovery-before`及`--delivery-before`均为必需参数，须用同一153项夹具运行相应冻结源码；拒绝覆盖旧目录，失败记录保留，不授权部署或原生启动 |
| `tests/test_player_shot_production.ps1 -Out <新目录>` | 普通射击有界捕获、合并、发送预算、队列时效、终态保留、ID耗尽和准确连接/身份；74项匹配回归及44个编译变异见[生产端候选台账](../local/sync-implementation-20261009-084000/player-shot-production-candidate-20261011.md)。完整产品源码编译执行；`-Source <冻结源码目录> -ExpectFailure`保留旧路径反例，原生对象/SDK/资源为替身，不执行Harmony或Unity |
| `py -3.13 -B tests/test_player_shot_production_review.py --before <旧结果> --after <新结果> --source-before <旧完整源码> --build <完整构建> --lease <61项结果> --identity <80项结果> --out <新目录>` | 独立验证匹配74项、44个实际编译变异、15项证据拒绝、285源文件/17真实API引用，以及61/80项控制的精确源码投影；拒绝覆盖旧目录，不授权部署或实机启动 |
| `tests/test_player_shot_lease.ps1 -Out <新目录>` | 当前候选61项实际envelope、relay、接收和清理路径，含新生产端完整源码和99项精确投影；`-Source <冻结源码目录> -ExpectFailure`用于旧路径反例。当前证据见生产端候选台账，协议128历史见[旧租约台账](../local/sync-implementation-20261009-084000/player-shot-lease-candidate-20261011.md)；资源、Unity与传输仍是替身 |
| `tests/test_player_shot_lease.ps1 -IdentityProbe -Out <新目录>` | 当前80项身份生产、完整外层分发、名册、姿态准入与射击调度集成，验证物理连接与已接纳身份分离，含142项精确投影；当前证据见生产端候选台账，协议129的73项/27变异历史见[身份台账](../local/sync-implementation-20261009-084000/identity-announcement-candidate-20261011.md)。传输、时钟、Unity及姿态正文/历史仍是替身，不是原生联机验收 |
| `tests/test_reliable_identity.ps1 -Lifecycle -ExpectedProtocol 130` | 245项共享可靠事务、blank/death调用方及生命周期检查；显式预期协议，不从被测源码推导。默认125及显式128/129保留历史运行契约；不是原生联机验收 |
| `tests/test_fullrun_coop.ps1`，无参数 | 原生救援证据条件、100血恢复、临时盾清理、双向共享、固定水桶、Mainline/Abbey 倒地场景选择 |
| `tests/test_fullrun_navigation.ps1`，无参数 | 原生格子路径、楼层阶段、壁炉与隐藏路线前置条件、Boss 离房；不是天然路线实机证明 |
| `tests/test_sewer_native_il.ps1`，无参数 | 实际游戏DLL的坑洞触发目标、Fall缓存后清空、PitRespawn读取缓存加载；含结构变异，不启动Unity，也不证明隐藏层已加载 |
| `tests/test_fullrun_pedestals.ps1`，无参数 | Boss 台座显示、领取和库存收据 |
| `tests/test_fullrun_ending.ps1`，无参数 | 最终宝箱原生交互及直接联机结算边界 |
| `tests/test_fullrun_bindings.ps1`，无参数 | FullRun 使用的输入绑定约束 |
| `tests/test_fullrun_gun_selection.ps1` | 枪械选择；默认运行变异，调试时可用 `-SkipMutations` |
| `tests/test_room_damage_accounting.ps1` | 实际伤害、总击杀/房间击杀、归属、离场身份、去重和序列化；默认运行变异，可用 `-SkipMutations` |
| `tests/test_meduzi_crawl.ps1`，无参数 | Meduzi 独立水下爬行图像的定位、材质及相关契约 |
| `tests/test_mimic_beam.ps1`，无参数、PS7 | 实际激光协议419项／运行时219项、81完整变异、8处接线及真实API编译；17输入对、10程序集和提取的原生容量代码无漂移。覆盖原生顶点／索引独立增长、空尾分片、完整退化索引保留、双Boss持续采样、矛盾分片退役及只读重复比较，并保留期限／回绕／有界诊断回归。变异须正常exit1、完成对应基线检查数并触发目标断言。证据`build/mimic-beam-20261008-155859-722`，不是激光连续性或性能实机验收 |
| `tests/test_native_corpse_capture.ps1`，无参数 | 实际尸体观察钩子、0／65535精确原生对象绑定、延迟死亡身份、嵌套／异常清理和24个变异；不是Unity实机证明 |
| `tests/test_native_corpse_il.ps1`，无参数 | 当前游戏DLL的ForceDeath／SpawnDebris／AllCorpses调用链及候选DLL钩子契约；运行前先BuildOnly |
| `tests/test_gull_outro.ps1`，无参数 | Gull纯表现分帧、资源边界、生命周期与变异；原生尸体来源另由上述测试覆盖，像素仍需双端实机 |
| `tests/test_companion_admission.ps1`，无参数 | 同伴精确创建调用、真实移除包/补发/接收路径、迟到归属与22个变异；不启动Unity |
| `tests/test_companion_admission_native_il.ps1`，无参数 | 四个原生入口共五处Instantiate调用与候选DLL生命周期/分支顺序；运行前先BuildOnly |
| `tests/test_desktop_capture.ps1`，无参数 | 请求格式／有限容量、R81第1001号原始请求、3个容量变异及4个看门狗检查；不启动游戏或真实图形捕获 |
| `tests/test_rescue_interaction.ps1 -Mutations` | 原生交互键的救援选择及边界 |
| `tests/test_revival_receipts.ps1 -Mutations` | 持续复活收据、乱序／丢失瞬时提交、精确身份／死亡序号／楼层及重试；可用`-CapturePath <network/B-packets.bin>`回放第63轮捕获，原生恢复为替身，不启动Unity |
| `tests/test_rescue_hud.ps1 -Mutations` | 救援 HUD 数据和布局契约，不等于所有分辨率视觉验收 |
| `tests/test_probe_clock.ps1`，无参数 | 夹具时钟生命周期、产品时钟模式不遮盖／不抑制、时间日志及启动参数；不是产品时钟像素验收 |
| `tests/test_floor_transition_trace.ps1 -Mutations` | 加载前／原生加载阶段、消息分派计数、有界日志与重置；不是加载修复实机证明 |
| `tests/test_door_state_replay.ps1 -Mutations` | 实际门锁状态接收、结构场景门禁、有界重试、钥匙扣减及换层清理；原生对象／传输为替身，不等于Abbey双锁实机通过 |
| `tests/test_datagram_faults.ps1 -Mutations` | 全数据报延迟／抖动／丢包／重复、真实回环UDP、日志损坏清理及旧R1契约；使用PS7，不调用旧WinPS运行器 |
| `tests/test_probe_network_faults.ps1`，无参数 | 弱网档位、三客机端口与异常清理、统一入口连线检查；不启动游戏 |
| `tests/test_crest_state.ps1 -Mutations` | 徽章状态、持有者和库存边界 |
| `tests/test_fullrun_coverage.ps1 -Mutations` | 83项稳定任务、冻结总账/本次证据区分、覆盖失败和变异检查 |
| `tests/test_combat_response_readiness.ps1`，无参数 | 移动/翻滚候选的原生条件及轨迹评估，不是实机反应延迟结论 |
| `tests/test_fireplace.ps1` | 壁炉权威状态；`-Mutation` 是单个变异选择，不是统一的全变异开关 |
| `tests/test_kickable.ps1` | 水桶/可踢物权威状态；`-Mutation` 是单个变异选择 |
| `tests/test_replica_minor_collision.ps1` | 远程弹体与小型场景物接触的权责边界；默认含变异，`-SkipMutations`仅基线，`-Original`运行旧路径反例 |

常用调用示例：

```powershell
& .\tests\test_fullrun_coop.ps1
& .\tests\test_room_damage_accounting.ps1
& .\tests\test_fullrun_coverage.ps1 -Mutations
```

每个脚本把证据写入自己的 `build/<测试名>-<时间戳>/`，以控制台打印的实际目录为准。查看 `summary.json` 或 `result.json`、输入哈希、baseline 和变异日志。变异用例被预期断言拒绝是成功；编译错误、未命中预期断言或变异意外通过都不是成功。`nativeUnityExecution=false` 必须按离线证据解读。

脚本参数以当前 `param(...)` 为准；无参数脚本不要靠多传一个看似通用的开关来改变测试范围。

## 4. 普通 Mainline FullRun

### 4.1 配置

下列为已使用的双端主线诊断配置，不是默认图形模式性能结论：

```powershell
$fullRun = @{
    FullRun = $true
    FullRunRoute = 'Mainline'
    FloorCount = 5
    RoleCount = 2
    Seed = 892748981
    HostSaveDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\real-play-20261005-091831-873\real-save-backup'
    PrimaryDisplay = $true
    GenerationTrace = $true
    PerfCounters = $true
    GenerationScheduler = 'bounded'
    RemotePoseClock = 'source'
    GraphicsThreading = 'single'
    GraphicsBackend = 'glcore'
    CameraView = 'room'
    ClockSource = 'product'
    ScreenshotCapture = 'window'
    TimeoutSeconds = 1800
}
if (-not (Test-Path -LiteralPath (Join-Path $fullRun.HostSaveDirectory 'SlotA.save'))) {
    throw '指定的存档输入不存在，先核对批次计划，不要静默换存档。'
}
```

`HostSaveDirectory` 是本项目固定回归输入，换机器时必须指向已审查且含 `SlotA.save` 的输入目录，并记录新输入哈希。不要为了让某次测试通过而无记录地更换种子、存档或角色。

`ClockSource` 可选 `probe`（默认，保持旧行为）或 `product`。产品模式不抑制产品时钟，也不绘制夹具时钟或背景，适合普通流程的实际时钟截图；`result.json` 和各端启动参数记录来源。两种模式都保留 `frame-times.tsv` 的夹具系统时间采样，只有 `probe` 的画面与该采样严格同值，产品自行在重绘时采样。仅启用 `product` 或日志存在不能证明时钟可见，仍须检查实际截图；旧批次未指定此参数时不改判为产品时钟证据。

### 4.2 先只编译

```powershell
& .\tests\run_real_play_probe.ps1 @fullRun
```

没有 `-LaunchGame` 就不启动游戏；不要同时传 `-UserAuthorizedLive`。正常回执是 `COMPILE_ONLY`、`launched=0`。此入口会冻结本次使用的产品 DLL、夹具和分析器等到 `inputs/`，写 `source-hashes.json`，但不能代替批次级完整源码、配置与存档清单。

修改产品源码后先重新 `-BuildOnly`；运行器只使用现有候选 DLL，不会替你重建产品。

`-ProductPath <已审查候选DLL>` 可指定账本中的真实 API 构建，按字面路径解析并冻结到本次 `inputs/`，无需覆盖共享 `build/EtgMultiplayerMod.dll`。省略时仍使用该默认路径。编译入口也会创建存档备份和隔离目录；`COMPILE_ONLY` 不是无文件副作用，也不证明原生存储已隔离。

### 4.3 审查冻结后实机

确认无现存游戏、无另一测试持有互斥锁，并完成本批次审查/冻结后：

```powershell
& .\tests\run_real_play_probe.ps1 @fullRun -LaunchGame -UserAuthorizedLive
```

脚本创建 `build/real-play-<时间戳>/`，启动自己拥有的游戏及捕获进程，收集心跳、退出状态、存档/正式文件审计，并运行冻结的分析器。

主线四个指定救援场景为：一层主机战后；二层主机和客机分别战中，获救本人再次命中存活 Boss；三层客机战后。当前共享夹具在普通流程一层到达电梯附近，按用户授权生成两把原生武器（item15／38），经原有共享按键和原生拾取完成双向流程；不直接发入库存或提交事务，不“共享台座”。该场景执行一次，后续Boss领奖不重复共享；生成物不能冒充自然Boss奖励证据。该共享修正已在第62轮双端实机通过；第63／64轮已完成加载诊断与弱网对照，复活／门锁候选第65／66轮虽启动但在旧壁炉／桶路线停止，未完成目标回归。用户已验收水桶，新Mainline不再执行受控水桶或天然壁炉绕路。最终宝箱须实际抵达并原生交互，然后直接联机结算，不走普通终局 Clockhair。

第67轮新Mainline／Weak80已完成五层、四次原生换层和四项救援，LOG1005-08按匹配回归关闭。弱网未复现旧加载卡死，依用户要求补充有界日志后关闭对应换层反馈，不再安排仅为复现卡死的Direct场次。新增日志含阶段耗时、收包／分发新鲜度、缺失快照块和原生协程状态；诊断构建在第67轮之后，不能追认为该轮已实机使用。Abbey锁／隐藏路线、菜单重连和失败退出仍独立开放。[关闭依据与本轮体验／审计](floor-loading-closure-20261006.md)

GOAL现为简明总账，细则保留在`GOAL_HISTORY_2026-10-06_before_priority_cleanup.md`；运行器同时冻结两份文件。用户已验收的时间显示、客机翻桌方向、Meduzi奖励／Item Pedestal不再安排关闭前重测。当前转入Boss同步及Boss Rush专项，统一入口及边界见第8节。

### 4.4 参数边界

| 参数 | 当前约束 |
| --- | --- |
| `-FullRun` | 必须 `-FloorCount 5`；不能混用 `-Combat`、`-Response`、`-Round2`、`-Tables`、`-PreplacedTables` |
| `-FullRunRoute` | `Mainline`、`Abbey`、`BossRush`；后者仅普通原生Boss Rush五层，不是Super Boss Rush |
| `-RoleCount` | 接口支持2至4；当前指定双向救援用例是2人场景，不能把参数改成4就声称四人协作全覆盖 |
| `-WaterFixture` | 已按用户验收退役；传入即在启动前拒绝。Mainline不执行受控水桶或天然桶／壁炉绕路；Abbey仅保留原生入口前置 |
| `-CombatResponse` | 必须配合 FullRun，属于额外观测模式，不是普通批次默认参数 |
| `-Seed` | 1至2147483647；不同种子必须单独记录，模拟布局数不能当作游戏种子数 |
| `-TimeoutSeconds` | 60至1800；外层上限不放宽内部救援、原生加载等等待条件 |
| `-GraphicsBackend` / `-GraphicsThreading` | `native`/`glcore` 与 `default`/`single`；默认是 `native`/`default`，上例显式使用诊断组合 |
| `-CameraView` | `native` 或 `room`；当前批次用 `room` |
| `-ScreenshotCapture` | `unity`、`desktop`、`window`；默认 `unity`，上例用 `window` |
| `-FreshHost` | 会改变角色存档准备方式；固定回归上例不使用，不应随意与既定存档配置混用 |
| `-HostSaveDirectory`、`-ClientSaveDirectory` | 分别覆盖主机、所有客机的测试存档来源，必须含SlotA.save；逐端保存原件快照及哈希到explicit-save-inputs.json，不改来源文件。未指定时保留原有新档／进度分配。 |
| `-RelayRoot` | 仅接受指定拥有目录内、已验证的双端 Steam helper；不填时本机 UDP 测试不构成真实公网/Steam 验收 |
| `-NetworkProfile` / `-NetworkSeed` | `Direct`默认不注入；`Delay80`／`Weak80`仅用于FullRun本机UDP，不兼容RelayRoot或IsolationOnly；种子范围1至2147483647，默认892748981 |
| `-IsolationOnly` | 不是玩法验收模式，不能与 `-UserAuthorizedLive` 混用；本任务不重新开展隔离研究 |
| `-PickupHotfix` | 独立双端受控回归，不得与 FullRun 混用或替代普通路线 |

### 4.5 可复现弱网

新入口已完成同冻结的第63轮Weak80和第64轮Direct实机对照：弱网第三层战后救援恢复控制FAIL，直连普通五层PASS。实际弱网丢包8336、重复4120；不是公网／Steam验收。修正后第67轮Weak80四项救援和实际离场PASS，LOG1005-08已关闭；详见[弱网复活记录](weak-network-revival-20261006.md)。每个新候选仍须完成增量审核和批次冻结，不能绕过FullRun哈希门禁。

| 档位 | 单向附加延迟 | 抖动 | 丢包 | 重复 |
| --- | --- | --- | --- | --- |
| `Direct` | 0，无代理 | 0 | 0 | 0 |
| `Delay80` | 80ms | 0 | 0 | 0 |
| `Weak80` | 80ms | ±30ms | 2% | 1% |

弱网档从角色连接前开始，覆盖每个客机双向的**全部UDP数据报**，包括连接、加载控制、空包和未知协议；重复副本额外延后2ms。没有针对消息类型的选择性规则，也不宣称解码当前产品协议106。旧R1解析器仍只支持其原有协议范围，旧玩法定向测试语义不变。

每次弱网运行使用新的PowerShell 7进程，按4.1准备同一`$fullRun`，避免复用旧动态程序集。选择一个档位先编译：

```powershell
& .\tests\run_real_play_probe.ps1 @fullRun -NetworkProfile Delay80 -NetworkSeed 892748981
```

审查冻结后，在新的进程中使用同样配置加`-LaunchGame -UserAuthorizedLive`；改为`Weak80`时单独保留运行目录。不要同时运行多个批次，也不通过加大内部超时或强制ready应对故障。Boss Rush按第8节执行，不以网络档位代替原生入口证据。

- `inputs/network-plan.json`：冻结配置与网络种子；`source-hashes.json`包含配置、代理和调度器源码。
- `network-ports.json`：实际绑定的前／后端、主机和客机端口；每个客机独立代理。
- `network/<角色>-delivery.tsv`：接收、排队、丢弃、重复、转发和取消记录，含单调时钟、到期时间、原始数据哈希。`parsed=False/protocol=0`表示未解码，不是产品使用协议0。按输入序号关联接收／转发时间才能计算实际驻留延迟。
- `network/<角色>-packets.bin`：逐个原始入站数据报；按`Int64输入序号＋Byte方向(0客到主/1主到客)＋Int32字节数＋原始字节`读取，不能当作消息级应用收据。
- `network-result.json`：实际转发／丢包／重复数、剩余队列和逐代理释放结果；失败计入整轮FAIL。`COMPILE_ONLY`没有代理和注入证据。

固定种子只保证相同角色／方向／包序列下的调度决策可复现，不保证原生游戏产生相同流量或时间。真实公网、Steam、四人游戏表现与默认图形性能仍需独立验收；回环代理的记录开销不能归为产品性能。

## 5. Abbey 隐藏路线

沿用第4节配置，只更改路由即可先做编译核验：

```powershell
$abbey = $fullRun.Clone()
$abbey.FullRunRoute = 'Abbey'
& .\tests\run_real_play_probe.ps1 @abbey
```

满足天然路线条件并审查冻结后，实机语法是：

```powershell
& .\tests\run_real_play_probe.ps1 @abbey -LaunchGame -UserAuthorizedLive
```

虽然 `FloorCount` 仍为5，但路由期望7个世界场景：

`tt_castle -> tt_sewer -> tt5 -> tt_cathedral -> tt_mines -> tt_catacombs -> tt_forge`

必须走天然水桶灭壁炉、开关/暗门、钥匙入口、自然徽章、祭坛和老国王，随后回到主线。徽章仍会因原生受伤丢失，不得脚本补发或强制保留。

当前候选已把主动降血/指定倒地的协作场景限制为 Mainline，避免 Abbey 到祭坛前被测试脚本主动打掉徽章；这些救援行在 Abbey 应为 `UNCOVERED`，不是 PASS。此路由选择改动已离线通过，尚未以新候选实机验证。

当前夹具只读遍历全部可碰撞桶／玩家体对，为挡停站位加入方向性的1/16原生像素间隔，记录精确中心／目标。导航861项／288变异、台座66项／24变异及原生编译通过；第55轮挡停及双端天然壁炉四项实际PASS，但不证明第53轮另一条路线或所有布局通过。保留有界`FULLRUN ROUTE-DIAG`／`ROUTE-GRID`／`ROUTE-OBSTACLE`，不能把诊断当作寻路修复。方向性桶／开关仍要求精确站点，20秒踢桶／45秒交互期限及领取收据检查不变。没有新增启动参数，不得清除障碍、生成水桶、传送或强开入口。详见 [Abbey 路线](normal-fullrun-abbey-20261005.md)、[天然壁炉](normal-fullrun-fireplace-20261005.md) 和 [台座路线](normal-fullrun-pedestals-20261005.md)。

第55轮实测在第一把下水道锁结束FAIL：主机原生解锁及动画完成，
客机12秒等待超时。新产品候选观察主机NORMAL锁的原生locked→unlocked，
经既有通道发布；不另行消费钥匙、强开锁或延长等待。离线入口
`.\tests\test_native_lock_interact.ps1`（31检查／9变异）及`-Original`
旧安装器反例已通过预期判定；这些测试替代了Harmony／网络边界，不是实机证明。
第56轮未到锁：116.5路线挡停／北踢／灭火通过，开关请求txn58被拒，
20秒原生揭示超时。第57轮诊断确认txn48在主机距离1.06800044被拒，
具体位置包时序未证。第58轮合并锁候选与同事务有界位置等待统一冻结，
沿用上述Abbey入口和配置复测。`.\tests\test_fireplace.ps1`为134项离线检查；
25种`-Mutation`反例含队列等待、原始期限、容量、身份和日志异常保护。
`.\tests\test_kickable.ps1`相邻队列回归74检查／17变异通过。
`.\tests\test_fireplace_native_il.ps1`为20项原生程序集结构核验。
`Fireplace request rejected reason=...`使用既有限流，区分绑定、位置、房间、
距离及原生回调未完成。仅距离暂不满足时，主机可在首次入队0.5秒内
保留原事务等待最新位置，不重置计时、不另发请求；每次执行仍要求原生
距离<1及既有世界／房间／存活条件。0.5秒后不再等待，仍可在首次后续
检查已经合法时执行。夹具20秒期限、钥匙消费和原生动作不变。
不补桶，不把单层成功或重复运行当作全量验收。

`FULLRUN BARREL-CONTACT`只表示接触观察，须与同实例／帧号的`BARREL-BREAK`及栈配对。第49轮起只读观察范围独立于战斗输入范围，延续到踢桶路线结束；`BARREL-MOTION`有界记录位置、速度和返回阶段，`KICK-RESULT`记录事务结果。返回钩子本身不证明原生动作发生，仍须配对权威结果和实际运动；客机镜像速度为零不能当作主机停桶证据。

参数名必须按表或配置示例填写：当前脚本可能忽略未声明的额外参数，不保证替你报拼写错误。编译后应检查`result.json`中的`graphicsThreading`、`screenshotCapture`等实际值；`COMPILE_ONLY`只证明编译，不能代替配置核对。

## 6. 如何判断结果

先以脚本输出的运行目录设置 `$run`，以下用第38轮历史目录示例：

```powershell
$run = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\real-play-20261005-234427-807'
Get-Content -LiteralPath (Join-Path $run 'result.json') -Raw | ConvertFrom-Json
Get-Content -LiteralPath (Join-Path $run 'process-finalization.json') -Raw | ConvertFrom-Json
Get-Content -LiteralPath (Join-Path $run 'save-after-audit.json') -Raw | ConvertFrom-Json
Get-Content -LiteralPath (Join-Path $run 'formal-files-after.json') -Raw | ConvertFrom-Json
```

| 文件 | 阅读重点 |
| --- | --- |
| `result.json` | `status`、`failure`、`launched`、种子/路由/配置、产品/夹具 SHA、故障查询是否完整 |
| `inputs/`、`source-hashes.json` | 本次真实使用的输入；不能用随后工作区改动冒充这次运行 |
| `process-finalization.json` | 每个所属 GAME/CAPTURE 是否收尾、是否有失败、审计是否执行；`done.txt` 出现并不等于收尾完成 |
| `real-save-backup/`、`save-before.json`、`save-after-audit.json` | 正式存档备份及变化；当前入口无论是否授权实机均将变化记为失败，`saveChangesAllowed=false`；历史运行报告保留原样 |
| `formal-files-before.json`、`formal-files-after.json` | 五个正式程序/插件/配置输入是否发生变化 |
| `A/`、`B/` 中的 `realplay.log`、`player.log` | 夹具流程和产品事件，按会话/世界/身份关联；两端秒数起点不同，不能直接相减 |
| `coop-rescue.tsv`、`coop-sharing.tsv` | 每个指定救援/分享的实际状态，不能只看第一层 |
| `water-fixture.tsv`、`fireplace-route.tsv` | 前者仅保留历史证据；新Mainline不生成两项专项报告，Abbey天然入口证据不作为重开水桶任务的依据 |
| `boss-egress.tsv`、`pedestal-route.tsv` | 实际离房及自然台座领取；没有自然样本应保留 UNCOVERED |
| `settlement-stats.tsv` | 双端明细一致只是同步证据，还需检查击杀/伤害归属及总量与房间明细关系 |
| `experience-*/report.md` | 非加载帧时、RTT、队列、GC相关性、实际图形后端和故障日志 |
| `fullrun-coverage.json`、`fullrun-coverage.md` | 冻结总账状态与本次证据状态分开；整局 PASS 不表示83项全验收通过 |

所有角色都完成、正常退出且收尾审计齐全，才讨论本批次 PASS。`COMPILE_ONLY` 是编译完成；`UNCOVERED` 是未覆盖；`FAIL` 保留失败原因。不得把缺文件、超时或未到达的后续楼层改成 PASS。

特别注意：`combat.tsv` 的 `deaths` 是夹具观察到的敌人死亡计数，不是玩家倒地次数。没有新敌弹计数也不能排除旧弹、陷阱或接触伤害。

发现某项反馈已有匹配范围的实证，及时更新 GOAL 对应稳定 ID，并把依据和未验证边界写入 [关闭记录](task-closure-20261005.md)。不得等待全部任务完成才逐项关闭，也不得仅凭离线绿色关闭实机要求。

## 7. 报告重读与故障处理

正常运行已自动调用本批次冻结的分析器，优先读取现有报告，不因接续重复分析。确有新分析需要时：

```powershell
& .\tests\analyze_probe_experience.ps1 -Run $run
```

这会创建新的 `experience-<时间戳>/`，不启动游戏。若指定 `-OutputDirectory`，该目录必须不存在。新分析器版本不能冒充原批次自动生成的版本。

覆盖分析器默认在运行目录输出，现已拒绝覆盖已有 `fullrun-coverage.json/md`。对已有冻结报告使用独立输出目录；仍从原运行目录读取结果、输入清单、角色日志/TSV和冻结 GOAL：

```powershell
& .\tests\analyze_fullrun_coverage.ps1 -Run $run -OutputDirectory $newCoverageDirectory
```

`$newCoverageDirectory` 不得包含已有同名报告。schema2记录实际分析器路径及哈希，不把新分析结果冒充冻结分析器输出。Boss Rush每端仍要求覆盖与可见结算完成；`nativeVictory` 每端必须是布尔值，只有主机A必须为true，客机使用现有夹具验证过的最终结算。`build/fullrun-coverage-test-20261008-115627-298` 的104检查／6变异是合成回执回归。R90原始FAIL报告保留，独立重分析为UNCOVERED而非全部验收通过，详见[实机与审计](r90-native-postrun-20261008.md)。

- `Existing EtG detected; nothing stopped or launched.`：已有游戏，脚本未帮你关闭；先确认进程归属，不要按进程名全杀。
- `Another controlled probe is active.`：另一受控测试持有互斥锁；监测原运行，不启动替代批次。
- `HostSaveDirectory must contain SlotA.save.`：核对存档输入，不要静默退回其它存档。
- `FRAME_HEARTBEAT_STALLED`、`UNRESPONSIVE`、`EARLY_EXIT_OR_INCOMPLETE`、`PROBE_FAILED`：查看对应角色日志和收尾审计，不放宽断言、强制 ready 或单凭等待超时重启。
- `Mutation not detected`、`Compile failed`：测试未通过，保留目录。变异自身无法编译不等于成功拦截产品缺陷。
- `NATIVE_STORAGE_ISOLATION_UNVERIFIED` 或要求 Windows PowerShell 5.1：这是所选旧入口的限制，不能删保护或自动换成5.1。
- 需要中止时停止原测试运行并等待其 `finally` 收尾，检查所属进程和四类结果/审计；不要仅关闭游戏窗口便认定已经安全结束，也不要动用户自己的其它会话。

### 历史入口

`run_runtime_smoke.ps1` 已标记 DEPRECATED；不要作为当前验收入口。`run_r1_dungeon.ps1`、`run_generation_probe.ps1`、`run_four_player.ps1` 保存着旧夹具、兼容性和启动保护，不能绕过限制复用历史启动命令。尤其旧 R1 入口要求5.1时，本项目仍遵守 PowerShell 7 约束，先处理兼容性，不静默回退。

## 8. Boss Rush 维护专栏

**当前状态：第87轮已按审核后的协议112候选冻结并运行，第四层祭师战因B倒地结束FAIL，11个Boss房／3次换层；石像和巨龙未覆盖。新反馈及描边缓存优化仍在修复审核，不能沿用已结束会话或把旧冻结当成新源码。第72至74轮原生付款累计三次失败后的测试跳过付款授权继续有效，不追加付款重试。**
使用`-FullRunRoute BossRush`，不是`-BossRush`。产品须为同批审查候选；
协议必须以最终审核的本批DLL及冻结清单为准，不可与旧协议端混用。PowerShell 7禁用profile，
先`.\build_and_run.ps1 -BuildOnly`，不部署，再按第4.1节准备固定配置：

```powershell
$rush = $fullRun.Clone()
$rush.FullRunRoute = 'BossRush'
$rush.NetworkProfile = 'Direct'
$rush.HostSaveDirectory = (Resolve-Path -LiteralPath '..\全解锁存档').Path
$rush.ClientSaveDirectory = $rush.HostSaveDirectory
$rush.BossRushSkipPayment = $true
& .\tests\run_real_play_probe.ps1 @rush
```

编译回执须为`COMPILE_ONLY/launched=0`，核对结果中的BossRush路由。
源码、DLL、夹具、两端存档输入、种子和配置审核冻结后，使用同一配置：

```powershell
& .\tests\run_real_play_probe.ps1 @rush -LaunchGame -UserAuthorizedLive
```

仍必须FloorCount=5、显式PrimaryDisplay；角色接口2至4，首轮固定2。
采用第4.1节的seed、room/glcore/single/product/window配置，存档按用户指明改为目录中的全解锁SlotA.save，两端均使用副本；当前SHA256为`828EA95C14B60367BB18EFF46BD532DA1DE260CE277034E1991F9C970D81E8D9`。不把本专项当作不同进度存档入口验收。Direct是
Boss视觉专项，不是重开已关闭的加载复现。无Boss或阶段跳过参数：
必须原生已解锁Boss Rush选择，经压力板旋转和全员登梯。
`-BossRushSkipPayment`默认关闭，只允许FullRun BossRush；本批经三次原生付款失败后，
按用户授权仅由主机测试夹具设置本次电梯付款有效，不写永久flag／货币，不直接出发或加载。
省略此参数仍执行原生NPC付款。跳过付款的结果明确记录`bossRushSkipPayment=true`，
`bossrush-native-payment`必须为UNCOVERED，不能计为原生付款验收。
缺解锁或路线仍FAIL/未覆盖。

五层遍历全部实际生成Boss房间，不是每层只取第一个。每个非终局Boss
要实际离房，奖励收据按房间区分；最终DraGun原生胜利回调进入联机结算，
不冒充普通最终宝箱验收。初始100HP及后期原生武器沿用已授权夹具；
不启用Mainline指定降血／救援流程，不提供无敌、额外护甲、删弹或强杀。
普通双向武器共享沿用既有入口，不拿生成武器冒充Boss自然奖励。

| 产物 | 核对内容 |
| --- | --- |
| 各角色`bossrush-entry.txt` | 原生选择、付款观察、集合登梯收据；仍需关联产品与原生日志 |
| 各角色`bossrush-payment.txt` | NATIVE或DIAGNOSTIC_BYPASS，必须与启动参数／结果相符；后者不是付款验收 |
| `bossrush-bosses.tsv`、`boss-egress.tsv` | 五世界全部实际Boss、唯一房间、逐房清场／离场，双端清单一致 |
| `bossrush-frames.jsonl`、`bossrush-frame-*.png` | 每房间每端每秒请求及阶段变化补帧，最小250ms间隔、最多240张 |
| `captures/*.json`及同名敌人／弹体采样 | 实际捕获时间／请求滞后；请求帧不是截图帧，按同世界／房间／实体／阶段配对 |
| `result.json`、`fullrun-coverage.*`、`experience-*`及第6节审计 | PASS/FAIL、未覆盖、性能和所属进程／正式文件／存档变化 |

按用户要求边看边清理：看完及时删除普通连拍，只保留少量不同步对照图，
记录保留／删除的图名，保留日志与时间索引。不删除冻结输入、存档或无关图片；
已删除图片不再作为可重新检查的视觉验收依据。
窗口捕获会在角色根目录和`captures/`保留PNG副本，两处均须清理；
只对已结束捕获、明确属于本轮的图片做绝对路径校验后删除，保留JSON索引。
BossRush世界编号以产品hostFloorCounter/myFloor记录，不用原生CurrentFloor=-1。
`COMBAT-ACTOR`每5秒最多32条，含当前房间外的原生状态、transform／bodyCenter及房间；
遗漏数明确记录，不把不可见副本直接排除来强行清场。

离线入口：`test_bossrush_floors.ps1 -Mutations`、
`test_foyer_bossrush.ps1 -Mutations`、`test_bossrush_native_il.ps1`、
`test_fullrun_coverage.ps1 -BossRushOnly -Mutations`、
`test_bossrush_probe.ps1 -ProbeRun <本次编译目录> -Mutations`（均在tests下）。
该入口也编译实际胜利输入判定、战斗分支和CombatTick保护前置断言：
R89后候选为162项原检查／29旧变异，加69项胜利边界检查／34完整变异。
客机仅在当前第五层巨龙空房收到最终胜利结算后交出夹具输入；
主机仍要求原生胜利回调，pending不算完成，原伤害／倒地断言不改。
有效最终胜利结算也不能绕过任一角色的原生死亡／联机倒地断言。
结果新增`victoryBaseline`／`victoryMutants`，每个新增变异须正常退出1、
完成全部检查并命中预期失败；源码及快照哈希必须一致。
`BeforeProbeRun`旧反例副本按`BeforeRealPlayProbe.dll`单独审计。
这不是原生胜利验收，见[结算输入候选](r89-victory-input-20261008.md)。
连续房间输入锁用`test_boss_boarding_ownership.ps1 -Mutations`，
开场小地图用`test_boss_intro_minimap.ps1 -Mutations`及`test_boss_intro_native_il.ps1`，
整房采样用`test_probe_room_camera.ps1`；这些均不代表原生画面验收。
详细输入身份／检查数见[候选记录](bossrush-batch-20261006.md)。
Boss Rush只作专项，不替代普通路线、NPC、隐藏层、老国王、两种Twins击杀顺序、
统计、当前ABBA性能或真实公网四人验收。Super Boss Rush未提供夹具入口。

## 9. 维护记录

| 日期 | 变更 |
| --- | --- |
| 2026-10-10 | 新增可选 `ProductPath`，允许直接冻结账本候选；正式存档变化不再因 `UserAuthorizedLive` 而豁免。当前全量任务不继承历史加血、降血或临时盾设置。COMPILE_ONLY 成功不证明原生隔离，历史失败报告不改写。 |
| 2026-10-10 | 原生存储启动门禁不再因 `UserAuthorizedLive` 跳过；实际门禁调用与启动前块的匹配回归由 2 项失败变为 8 项全部通过。此修复防止误启动，不宣称原生隔离或双端验收完成。 |
| 2026-10-06 | 首版：PowerShell 7、离线回归、普通 Mainline/Abbey、参数与审计、报告解读、历史入口限制；预留 Boss Rush 同步维护专栏。 |
| 2026-10-06 | Abbey开关夹具新增相对站位选择及就位／提交屏障：选点和走近合计45秒，提交后开门观察20秒，命令与原生交互范围不变。649检查／204变异及COMPILE_ONLY通过，不代表暗门实机通过。见天然壁炉专项文档第41轮候选。 |
| 2026-10-06 | 第41轮Abbey实机FAIL：天然桶战斗中被主机原生爆炸破坏，客机回放破碎；开关候选尚未执行，不能把前置失败写成开关失败或通过。现有命令、超时及保护条件不变，完整证据见天然壁炉专项文档。 |
| 2026-10-06 | 第42轮输入战术候选按当前原生爆炸推力范围选择远离桶的可达站位、暂缓危险近距开火，不改桶或爆炸。导航671／212、合作459／83及原生引用编译通过，尚未实机；命令和超时不变，详见天然壁炉专项文档。 |
| 2026-10-06 | 第42轮已结束FAIL：天然运桶、灭火、开关及双端实际隐藏房间通行PASS，随后`FULLRUN native sewer entrance exists`失败，尚未进入下水道。入口查找是新断点；命令不变，不用直接加载替代原生进入。 |
| 2026-10-06 | 第43轮下水道候选：查当前房间层级入口、原生解锁后走入坑洞，40秒行走及12秒原生状态等待不放宽；中止释放夹具输入。707检查／226变异、原生引用COMPILE_ONLY通过，尚未实机，现有Abbey命令不变。详见Abbey专项文档。 |
| 2026-10-06 | 第43轮最终FAIL：桶被原生爆炸破坏，随后客机共享奖励台行走超时；下水道候选未执行。交互行走新增“目标合法但路径失效”重选，保留剩余路径／临时绕障，共用原45秒期限。导航720／232、台座66／24和原生引用COMPILE_ONLY通过，未实机复测，命令及保护条件不变。详见台座与天然壁炉专项文档。 |

首版核验：12段 PowerShell 示例通过语法解析，Mainline 示例17个配置键全部存在于当前入口，4个相对文档链接有效。相同配置的原生引用编译见 `build/real-play-20261006-010700-916/`，`COMPILE_ONLY`、`launched=0`；所属进程为空，收尾及存档审计无失败，五个正式文件未变。没有为手册核验启动实机，也没有据此验收 Abbey 或 Boss Rush。

维护规则：脚本改参数、默认值、保护条件、输出文件或验收范围时，同步修改本手册相关命令、表格与维护记录；已冻结的历史运行报告保持原样。

第44轮候选补记：保桶战术房间判定兼容客机无ParentRoom但实际位于当前房间的镜像，
不改敌人AI、伤害或爆炸。与奖励路径候选合并后导航729／235及原生引用编译通过，
尚未实机；Abbey命令、期限、备份和保护条件不变。详见天然壁炉专项文档。

第44轮最终FAIL：客机Mask_Gun弹体碰桶并请求破碎，非后续爆炸直接破桶。
第45轮候选在保桶路线前通过原生换枪键切到角色原有初始枪，观察生效并同步后战斗，
正常清房再切回测试枪；不新增枪、不修改弹道属性。导航739／239、换枪57／16及
原生引用COMPILE_ONLY通过，尚未实机。既有Abbey命令、期限、保护及输出文件不变；
GunDown取消释放、精确枪实例和非直线修饰器检查见天然壁炉专项。

第45轮在增强前起始枪资格检查FAIL，尚未执行切枪或下水道。原生属性重算会创建
modifiedVolley，现按有效单模块检查，而非拒绝全部非空Volley；仍拒绝多模块、
分级及非直线弹体。第46轮候选换枪66／18、导航739／239和原生引用编译通过，
未实机；新增`FULLRUN starter admission`日志，命令、期限及其它保护条件不变。

第46轮已结束FAIL：两端实际通过有效单模块资格、原生切至枪89及清房后切回338，
共享／台座／受控水桶通过；天然桶仍被破坏，壁炉四项及下水道未覆盖。
客机记录敌方弹体接触，主机由环境请求执行Break，不能与第44轮玩家弹体混写。
入口、期限及授权范围不变；不通过屏蔽敌弹破坏或修改桶属性绕过前置条件。
完整证据及审计见天然壁炉专项第46轮记录，Boss Rush仍待实际入口实现后补充。

第47轮候选增加上述镜像接触回归：35检查／6变异PASS，旧路径反例被拒绝，
原生引用COMPILE_ONLY通过。接触分发、网络和伤害边界仍由离线替身提供，
不代表原生碰撞、玩家伤害和主机破碎回放全部验收。Abbey入口与参数不变。

第47轮已结束FAIL：主机原生敌弹OnPreCollision破坏天然桶，客机回放；
这次不是第46轮的环境请求路径。主机伤害和破坏未被关闭，两端共享、
台座及受控水桶PASS，天然壁炉／下水道未覆盖。守卫逐次命中仍缺记录，
不能把桶是否存活当权责修正全部验收。入口、期限、授权范围不变；
下一步普通敌弹阶段站位仍只用原生输入，完整证据见天然壁炉专项第47轮。

第48轮候选保持普通敌人及空波次的本房间站位距离，至少8并保留已观察
爆炸距离要求的最大值；没有改变伤害、碰撞或桶属性。导航752／245及
原生引用COMPILE_ONLY通过，尚未实机。既有Abbey命令及期限不变；
目标点通过不能代替整段路线或下水道加载验收。

第48轮最终FAIL：原桶存活并完成侧踢／主机身体挡停，北踢交互后20秒未灭火。
旧只读观察在战斗后结束，无法从该轮判定请求、运动或破碎原因。
第49轮候选分离战斗输入与观察生命周期，增加有界原桶位置、
Kick／StopRolling返回和主机事务结果；路线结束／取消／日志关闭均清理引用。
导航778／256、日志关闭18／10、时钟23／8和原生引用COMPILE_ONLY通过。
尚未实机，既有Abbey统一入口、20秒期限、原生物理及授权范围不变。
Boss Rush仍待实际入口实现后补充，不新增未实现的参数。

## 2026-10-07 Bashellisk Death Wire Gate

`.\tests\test_bashellisk_death_transport.ps1` now also executes terminal/view
lifecycle with fake view/resources: early/late/end-first packets, collision
retirement, departure/world/session/deadline/reset and failure cleanup. It does
not prove native resource compatibility or render pixels. Current result:
49 checks / 10 detected mutants, including catalog disposal with or without a
constructed view. Mutants stop at the first failing assertion, not all 49
checks. Ten source/snapshot pairs, the runner and ten shipped assemblies are
hash-checked; real API compilation passes. Evidence:
`build/bashellisk-death-transport-20261008-165258-799`.

`.\tests\test_bashellisk_death_visual.ps1` compiles the actual view, resolver
and codec with engine stand-ins, covering owner/order, pose, removal, visibility,
terminal and failed-draw cleanup: 54 checks and 17 legacy mutants. The
2026-10-08 failure-context extension adds 31 diagnostic checks and 15 mutants
that must each exit 1 normally, finish all 31 checks and emit the expected
failure. It covers sampler/wire override mismatch, bounded candidate details,
nonzero failed-part index and preserved disposal/exception chains. The material
integration stage adds 89 checks / 18 complete mutants through actual sampler,
B9, resource and view code with independent peer tables. It covers the three
shader schemas, local texture ownership, post-setup state, owned material
cleanup and strict legacy material/sorting-layer capture. Thirteen input pairs,
the runner and ten API assemblies are hash-checked. Legacy view mutants stop
at their first failing assertion; integration and diagnostic mutants must
complete their respective counts and emit the expected failure. Real API
compilation runs, but does not call Unity's renderer or prove native matching.
See `docs/r89-bashellisk-resource-diagnostics-20261008.md`.
Evidence: `build/bashellisk-death-visual-20261008-165258-722`.

`.\tests\test_bashellisk_death_resources.ps1` compiles the actual read-only
resource resolver with engine stand-ins: declared pools/animation collections,
missing/ambiguous resource, material and collider guards: 29 checks plus four compiled
mutants. It does not load actual Unity assets or test the client renderer.
Evidence: `build/bashellisk-death-resources-*`.

`.\tests\test_bashellisk_death_transport.ps1` compiles actual publication and
receive-cache methods with stand-in engine/broadcast dependencies. The 49
checks above cover authority, complete frames and bounded lifecycle, not native
networking/rendering. The current material wire change needs a coordinated
protocol bump before the next freeze; earlier protocol111 and unused-codec
notes below are historical. No game launch or formal deployment occurs.

`.\tests\test_bashellisk_death_sampler.ps1` compiles the actual sampler and codec
against engine stand-ins, checks native-field projection, stable identities and
terminal lifetime: 433 checks and eight detected mutations. Evidence:
`build/bashellisk-death-sampler-20261008-173119-888`, six unchanged input/snapshot
pairs. Pooled-lease integration is covered by the capture runner above; neither
suite is native/GPU execution.

`.\tests\test_bashellisk_death_wire.ps1` snapshots and compiles the actual new
sprite-frame codec and assembler, then runs count/chunk boundaries and seven
compiled negative mutations. It does not launch Unity, modify the formal
plugin, or test native VFX/transport/rendering. Evidence is written under
`build/bashellisk-death-wire-*`. B9 is now wired into the candidate transport;
this codec-only test does not exercise that integration.

`.\tests\test_bashellisk_death_lifecycle.ps1` compiles the actual transport,
codec, resource resolver and view together with engine stand-ins. It checks
terminal admission, authored resource replacement and cleanup, not native
capture or GPU output. Its compile inputs now include the material module and
shared material stubs. Current evidence:
`build/bashellisk-death-lifecycle-20261008-173119-766`, 13 checks and 11
unchanged input/snapshot pairs; no mutation suite.
See `docs/bashellisk-death-20261007.md` for remaining native/resource coverage.

### R87 Focused Offline Checks

All commands below use PS7 with no parameters and do not launch the game.
They are engine-stand-in evidence, not native visual acceptance.

- `tests/test_work_governor_clocks.ps1`: compiles the actual governor with
  restricted, fail-closed clock-expression extraction from live callers.
  Checks milliseconds, nested union/budget, stream ages and the unchanged
  seconds-only pending-byte API. Current rerun:
  `build/work-governor-clocks-20261008-175355-895`, 215 checks, 51 callsites,
  102 expression counterexamples and 12 unchanged source/snapshot pairs;
  not whole-Mod/native execution or 102 compiled product mutants.
  Historical review: `docs/r88-live-governor-review-20261008.md`.
- `tests/test_mine_flayer_countdown.ps1`: actual exact-child resolver,
  B6 identity and native tilt, including the Cannonbalrog eye pair;
  negative and compiled mutation checks.
- `tests/test_mine_flayer_trails.ps1`: actual `bounce` bank/serialized-trail
  resolution, native mesh sampler, host frame-end capture lifecycle,
  exact float wire codec, bounded reassembly, world transport and client
  pure mesh driver and budgeted host sender.
  Covers connected strip topology, world-space transforms, float UV/color
  preservation, every vertex/index at capacity, atomic rejection,
  pre-Start/empty/hidden/stopped-emission states, buffer reuse and owned
  resource cleanup, actual uint registries, pool reuse, surviving native
  bullets after owner loss, world/session invalidation, capacity and stale
  coroutines. Wire cases cover canonical fragments, malformed payloads before
  allocation, loss/reordering/duplicates, sequence and expiry, immutable
  identity, early retirement and pending plus published memory limits.
  Transport cases exercise actual capture/send/receive/view, authority and
  replica identity, late descriptors, stale/readiness recovery, end/tombstone
  cleanup, silent clear and unrelated-removal capacity preservation.
  Sender cases use actual transport result types, owned encoded frames,
  per-peer progress, original sample deadlines, byte/datagram/memory bounds,
  backpressure, fatal receipts, partial loss, sequence wrap and cleanup.
  Host cases compile the actual frame work governor and exercise budgeted
  encoding/datagrams, original sample deadlines, per-frame pump limits,
  pending capacity, end retention after capture removal and world/session
  invalidation through the real publisher/sender chain with a send adapter.
  Current evidence: 721 checks/247 complete mutants and 27 stable input pairs,
  `build/mine-flayer-trails-20261008-180810-705`, with eight API assemblies
  independently checked for drift and final API hash checks in the runner.
  Conflicting headers or duplicate payloads discard the pending sequence
  without restarting it or refreshing the previous complete frame. Exact
  duplicates are read-only, including signed-zero bits. Tests cover every
  position/UV/color field, short final slices, owned ingress, complete retry
  rejection and newer recovery, plus actual transport/view upload and expiry.
  The complete native CustomTrailRenderer source is compiled with documented
  C#5/list adapters and engine stand-ins. It reproduces equal-age collapsed
  NaN-UV creation/reuse, strict near-miss rejection and subsequent recovery
  through actual capture, sender, replay and pure view. Native arithmetic
  and adapter hashes are retained; this is not Unity/GPU execution.
  Protocol-113 cases retain previous-revision rejection and verify that a
  wrong-revision pump does not consume unstarted frames for any of three
  peers; subsequent correct pumps recover exact geometry without repetition.
  Requires complete-count compiled mutants, 11 source callsite guards and
  shipped-game API compilation. Manually stepped coroutine tests do not
  prove native scheduling. Callsite checks do not execute the native envelope
  or network stack. Native projectile lifetime, materials/GPU output,
  network delivery and measured performance remain separate gates.
- `tests/test_boss_statue_identity.ps1`: actual statue/Priest/Cannonbalrog
  child identity, exact resources and ambiguity negatives, complete-count
  compiled mutants and shipped-game API compilation.
- `tests/test_breakable_column.ps1`: actual column helpers plus environment
  receiver, publisher, deferred replay and reset. Covers state ordering,
  terminal regression, late objects, bounded retries and adjacent states.
- `tests/run_column_mutants.ps1`: compiles and requires detection of every
  column mutation; failures exit nonzero.
- `tests/test_boss_children_retirement.ps1`: includes repeated ordinary-child
  waves, tombstones, actor replacement, capacity, expiry and reset.
- `tests/test_boss_child_outlines.ps1`: actual owned-replica outline cache,
  visibility, replacement and ownership negatives, compiled mutants and
  shipped-game API compilation. No native frame-time improvement is implied.
- `tests/test_replica_body_motion.ps1`: actual body receiver/render path,
  relative offset and angle smoothing, immediate scale/height, packet gaps,
  topology/actor changes, terminal cleanup, compiled mutants and shipped-game
  API compilation. Native motion and performance remain separate gates.
- `tests/test_beholster_charge.ps1`: includes exact Meduzi rotating-muzzle
  spawn observation, finalized sprite state, scoped exception handling,
  codec/replay/view and lifecycle negatives, alongside existing Beholster
  charge and Cannonbalrog native eye-flash/loop coverage. Every compiled
  mutant must complete the baseline check count with its expected failure.
  Includes shipped-game API compilation, not native smoke or GPU acceptance.
- `tests/test_cannonbalrog_smoke.ps1`: actual resource resolution and
  read-only authoritative particle sampler, lossless snapshot codec and
  standalone pure-particle replay, host frame-end capture lifecycle and
  bounded fragment wire/reassembly, per-peer sender, client world receiver
  lifecycle and host work-governor integration,
  exact controller/path identity,
  component safety, full 11000-particle capacity, atomic double buffering,
  evaluated native particle state, sampler/codec/view bit-exact roundtrip,
  raw/compressed bodies, invalid/truncated/source-loss cases and bounded
  decompression. Synthetic compression sizes do not prove native bandwidth.
  Includes inactive-parent controller removal, complete-set upload without
  autonomous simulation, source preservation, replay ordering and failure
  cleanup, complete-count compiled mutants and shipped-game API compilation.
  Capture coverage includes first-read deferral, cadence/invalid clocks,
  host/floor/actor admission and replacement, destroyed source cleanup,
  closed-slot/error bounds and stale coroutine continuations after clear.
  Source checks cover the Update/clear call sites; manually stepping the
  fixture coroutine is not native Unity scheduler verification.
  Wire/reassembly cases include 358-fragment maximum raw frames, canonical
  metadata and complete SHA-256/body identity checks, out-of-order/lost/
  duplicate fragments, fixed expiry and wrap-safe ordering, pending-slot/
  decoded-publication budgets, independent codec/publication arrays,
  terminal/retirement/clear cleanup and malformed input before allocation.
  Sender cases cover pinned/latest ownership, adapter receipts, cached retries
  without busy loops, peer fairness/incarnations, fixed enqueue deadlines,
  terminal preemption, charged memory and datagram/inner-byte budgets,
  exceptions, reentrancy, and synthetic loss followed by a complete frame.
  The three-peer 60 Hz high-entropy case deliberately verifies incomplete
  delivery under the 32-datagram limit: 342 fragments required per peer,
  384 total accepted, all three flights expired. It is not a bandwidth pass.
  Receiver cases cover first-fragment world/floor binding, delayed descriptors
  and templates, authoritative room admission, complete-only/single uploads,
  stale/newer replay, actor/room/world/session/role invalidation, clocks,
  early terminal frames, capacity, bounded errors and owned-view cleanup.
  Six source-integration guards cover lifecycle calls, dispatch, validation
  and world/transport classification, not actual authenticated networking.
  Host cases use the actual governor for encoding and per-datagram admission,
  millisecond timing, original-capture deadlines, same-open-frame pump limits,
  scope invalidation, peer eligibility, deferred work and exception settlement.
  Capture-to-view delivery uses a synthetic per-peer adapter, not a real socket.
  Both sender suites include stepped-clock sustained-load tests for service
  before replacement encoding, terminal preemption, pending classification
  and one pump per frame. These do not prove native throughput.
  Diagnostic cases cover sampled visible-count peaks without extra particle
  reads, owned encoded-size metrics, SDK-accepted bytes/whole flights versus
  receiver completion, duplicate-safe application counts, ten-second/eight-owner
  logging bounds, clear resets and contained logging exceptions. SDK-complete
  flights and live views are not remote delivery or visible-pixel proof.
  Current evidence: 610 checks, 254 complete compiled mutants;
  `build/cannonbalrog-smoke-20261008-051158-403`. Positive fixtures use the
  actual protocol revision; previous/wrong-revision negatives remain.
  Source/script
  and API hashes must remain unchanged through the suite.
  Preserved UV configuration is not native paused-renderer UV verification.
  Work admission does not preempt an expensive encode. Real network loss
  recovery, bandwidth sufficiency and native CPU/GPU acceptance remain open.
- `tests/test_probe_experience.ps1`: includes conservative combat-window
  boundaries, malformed sample gaps, loading exclusion and GC correlation.
  `tests/analyze_probe_experience.ps1 -Run <directory>` writes a new report;
  it does not replace original reports or turn GC coincidence into causality.
- `tests/test_fullrun_navigation.ps1`: includes inaccessible in-range targets,
  continued strafing, reachable/distant approach and unchanged survival gates.
  It also extracts the actual observed-throne ordinary-input helper, preserving
  native damage, collision margins, barrel protection and the walk timeout.
  Latest `build/fullrun-navigation-20261008-063551-490`: 918 checks / 329
  mutants (35 throne cases); mutants require normal exit 1 and the expected
  fail-fast assertion. Real-assembly COMPILE_ONLY is
  `build/real-play-20261008-062911-423`, with matching Boss Rush gate
  `build/bossrush-probe-20261008-063300-454` (153 checks / 29 mutants).
  These do not prove native throne destruction or passage. See
  `docs/r88-throne-navigation-20261008.md`.
- `tests/test_dragun_intro_wire.ps1`: bounded 0xBB sprite/particle frames,
  full particle orientation, raw uint seed, ordering and malformed input.
- `tests/test_dragun_intro_sampler_visual.ps1`: actual sampler/codec/view
  path, continuous sprite frames, paused particle age/seed/pose and safe
  clone ownership; also compiles seven sources against shipped game APIs.
- `tests/test_dragun_intro_transport.ps1`: actual host capture and client
  receiver methods, world/actor/terminal lifecycle, bounded owners, freshness
  without duplicate renewal, and recovery only from newer complete frames.
- `tests/test_dragun_intro_resources.ps1`: exact pool/controller resources,
  ambiguous/unsafe admission rejection and prefab-versus-live distinctions.

R86 capture retention is recorded in
`build/real-play-20261007-161135-942/reconcile/r87-r86-retention-cleanup.json`.
The one-run tool `tools/complete_r86_capture_retention.ps1` refuses to run
again after that report exists. It removed only the reviewed ordinary PNGs;
all 21 missing-receipt evidence images and the failure labels remain.

`tools/audit_r88_postrun.ps1` is restricted to the terminal R88 run
`build/real-play-20261008-054821-285`. Its `-ApplyDuplicates` operation has
already completed: 637 hash-identical top-level PNG copies removed, all
637 source captures retained. Do not rerun apply. It verifies receipts,
hashes, containment and non-reparse paths, not image content; raw OMP
reports and source captures remain available for temporal review.
The navigation failure, save-audit failures and coverage limits are in
`docs/r88-native-postrun-20261008.md`.

`tools/audit_r89_postrun.ps1` is restricted to terminal R89
`build/real-play-20261008-065232-350`. Its one-run `-ApplyDuplicates` already
removed 2705 hash-identical top-level copies while retaining all 2765
original PNGs and verifying 14296 retained files. Do not rerun apply.
It matches repeated request names by actual bytes, audits original
request/receipt hashes and worker metadata, and checks path containment
and non-reparse ancestry. It neither views pixels nor authorizes deletion
of source captures. Six raw worker hash transcription/prefix issues and
the native failures remain in `docs/r89-native-postrun-20261008.md`.

- `tests/test_demon_wall_death.ps1`: actual Wallmonger sampler, host capture,
  standalone codec, bounded replay, authored material resolver and pure view,
  exact six body/effect parts plus the authored runtime shadow, atomic full pose/style samples, inactive versus
  missing parts, component-only retirement and retained body, invalid clocks
  and resources, exact death-entry enrollment, frame-end cadence, retained corpse,
  actor replacement, bounded closed identities, native-exception preservation,
  world/session cleanup and stale-coroutine generation isolation. Wire cases
  cover exact float bits and identity fields, malformed/truncated packets,
  borrowed-sample copying, stale/duplicate/wrap/end/retirement and owner bounds.
  View cases cover exact material slots, foreign/unknown resources, table drift,
  Physics2D rejection, owned material reuse and replacement, full pose/style,
  hidden/absent state, destroyed components and failure/disposal cleanup.
  Client cases exercise the actual receiver and terminal helper with both message
  orders, no pre-terminal display, synchronous replica collision disposal, late
  descriptors/templates, room/world/session/actor lifecycle, stale/newer recovery,
  invalid clocks, bounded identities/errors and failed-admission consumption.
  Host cases use the actual work governor and a substituted world-send adapter:
  receipt/backpressure, independent peers, sample deadlines, terminal time,
  scope invalidation, bounded work/fairness, measured settlement and cleanup.
  Continuous clock-cost cases reject encode-before-send starvation, cached
  deadline renewal, wrong receipt sequences and repeated same-frame attempts.
  Shadow cases also cover exact live versus prefab references, independent client
  collections, authored/instanced material aliases, part-specific keys,
  visible/hidden/absent/end host-to-client states, retained shadow lifetime and
  bounded renderer diagnostics without weakening unknown-renderer rejection.
  `build/demon-wall-death-20261008-132948-943` passed 521 checks /
  252 complete compiled mutants, nine source integration checks and eight-assembly
  game/Harmony API compilation. The fixture includes current-revision and previous
  revision rejection before replay allocation, but the new seven-record,
  660-byte candidate requires a protocol bump before the next review/freeze;
  R90 protocol114 receipts cover only the older six-record format. All mutants
  must exit normally with code 1, full baseline count and the expected failure;
  23 source/script snapshots and eight API hashes must remain stable. The fixture does not run
  Unity's scheduler, real Harmony interception, the native death coroutine,
  networking or GPU rendering. It directly exercises the actual hook methods and
  sampler/resolver/wire/view and receiver/terminal-helper code,
  and manually advances the capture iterator. The full removal call chain is
  source-checked, not executed. Opcode 0xBE now has world/State registration;
  the budgeted host sender now uses the real world-send method in product code,
  but the fixture substitutes that adapter. These checks are not native network or
  animation proof.
  `tools/inspect_demon_wall_death_assets.py` is a read-only UnityPy asset
  inspector; output records authored references, sprite/animation data and
  input bundle hashes, not visual acceptance.
  See `docs/r89-demon-wall-death-20261008.md`.

Current evidence and rejected candidate details are in
`docs/r87-boss-visual-batch-20261007.md`. Do not reuse the historical head-only
BuildOnly hash as the identity of the changing batch.
