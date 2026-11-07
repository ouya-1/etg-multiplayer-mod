# #695 当前构建客机卡顿诊断

## 最新接续：单进程被动记录（启动窗已闭合，非客机对局）

本轮基线自有 `5982008b`，fetch后main为 `35f8c27c` / 协议155，仅较此前main更新其他票文档，产品源码未变。自有分支/开放PR698继续，不合并、不推main、不部署、不关闭#695。本段为当前结果；下面各轮失败与当时未实机的事实保留，不倒改。

### 入口与不操控边界

- `tests/run_real_play_probe.ps1`新增 `-PassiveClient -PassiveSeconds 5..1770`，不放宽普通 `RoleCount=2..4`。固定只启动B、端口18178、正常B槽位；不带autohost、connect、选角、关卡或场景驱动。只接受现有授权/存档豁免、私有ProductPath、预编译bundle、独占输出等记录参数，普通启动/完成口径保留。
- `tests/RealPlayPassiveClient.cs`只安装现有保存/平台准备及可选恢复trace，逐Late帧表、真实IsClient、心跳和一次启动截图。Awake绕过desktop guard、跳intro、帧率/vsync改写、房间镜头及所有fixture安装；Late绕过血量/弹幕/场景驱动，Start复用原迭代/异常包装但只跑被动协程。没有修改src、保存节拍、特效、弹幕或同步频率。
- ready仅表示记录器与**产品自己已放置窗口**，不是主菜单、选角、已连接或接包。`menuReady`独立实际读取，完成为 `RECORDED passive-client`，`productAcceptance=false`。`passive-stop.txt`可请求当前记录器停止；计时/该请求/正常退出均写关闭状态，异常仍FAIL，强制终结仍缺closed、不补造。
- 帧表采样复用 `RecordFrameTiming`，恢复Late点仍在既有帧表之后；关闭先drain trace/关闭writer，再写结果。保持产品clock、不加probe overlay，不强制fps/vsync，启动与关闭记录实际值。默认恢复trace关闭；本轮诊断窗显式 `ETGM_RECOVERY_TRACE=1`，不是无观察器性能基线。
- 窗口布局既有 `Add-Type -TypeDefinition`会在runner隐式编译，不符合本会话唯一编译入口。本轮builder新增 `WindowLayout`：从该实际AST抽源，按显式Framework DLL规则在TEMP编译；不宣称与Roslyn flags等价。runner只在passive以 `Add-Type -Path`加载已验证的第五DLL，直接引用bundle无需复制给游戏；Direct/预编译单端不执行源编译，普通路径保留。PlanOnly的派生源明确parsed/scratchWritten=false，不声称scratch已经存在。
- 存档仍沿既有参数：正式Slot目录只读枚举、B默认只复制options种子；测试保存/配置/恢复目录在本轮runtime。SaveProtectionWaived跳过正式全量备份/隔离验收，**不是已经证明隔离或完全没有读正式目录**。未手工写正式存档、游戏资源/配置/插件，不操作他人进程。

### 本轮验证与真实失败

最终24项实际AST参数/roles/network/completion分支、20项C#源码契约检查通过；9项预编译输入/复制分支含第五DLL存在/缺失，23项builder静态＋10项PlanOnly/入参控制，17＋9个Python用例通过。所有新编译仅经指定入口：Probe **140源/19引用/0资源，exit0、0错误/160警告**；WindowLayout **1个抽取源/2显式Framework引用，exit0、0错误/0警告**。默认Product回归397源/18引用/63PNG，exit0、0错误/73警告。编译scratch和回归DLL已由入口清理。

三个新独占窗口各自只运行一名B；每窗前确认无其他EtG，结束只终结/回收本轮拥有者，不复跑或洗绿旧失败：

|窗口|实际结果|发现/结论|
|---|---|---|
|`build/issue695-passive-smoke-20261107-r10-84ae775d`|FAIL；8974行已flush帧表、六方法trace installed；无ready/done/closed|不替用户按键时主菜单未就绪；旧菜单ready门在runner60s超时，随后仅本owned B/capture终结|
|`build/issue695-passive-smoke-20261107-r11-84ae775d`|FAIL；ready已发但窗口证据null、帧表0行、无closed|ready早于产品窗口放置，原健康检查真实拒绝；改ready顺序，不放宽窗口判据|
|`build/issue695-passive-smoke-20261107-r12-84ae775d`|RECORDED，runner exit0，15秒记录合同；4221帧、4222span|真实clientFrames=0/nonClientFrames=4221；trace closed、所有dropped/offThread/activeSpan=0，窗口fits/960x540、截图实文件、拥有者终结无failure|

r12截图经本轮人工查看为**启动黑屏＋产品时间/155版本标记**，menuReady=false；不是主菜单画面，更不是正常对局。实际targetFrameRate=-1、vSync=1、runInBackground=true；这些是产品/环境事实，探针未覆盖。保存验收/完整隔离保持未验。

同一r12数据显式frame2..4222，剔任一loading、跳120帧、取3000；仅用于验证复算链：

|实际状态|取样|mean/p50/p95/p99/max ms|>50/>100|gc0/1/2|判定|
|---|---|---|---|---|---|
|nonclient启动黑屏|3000/3000|3.5948811 / 3.1672 / 6.3478 / 7.8044 / 44.8893|0/0|1/1/1|OBSERVED，**ENV/量具烟测数字，不是主机改前基线**|
|要求client的同份数据|0/3000，4221帧全被角色过滤|缺证|不作零卡顿解释|不作实际client计数|UNCOVERED(insufficient-frames=0/3000)|

所选nonclient的TickClientRecovery只有3000次入口/no-op，其余Persist/Capture/Encode/Write/Pack均0次；不能说已经测试恢复保存。只是首次得到本候选真实Harmony安装、帧标记/方法记录与关闭的有限证据。完整Update/Late/render堆账、外部同版本真实客机负载、观察成本A/B、长帧归因、单点修复和可见行为复测均仍缺。

独立审查确认原单角色不能冒充客机，要求把被动协程失败纳入原Start包装，已落实。最初“单窗口必拒/尺寸冲突”“第五DLL必须复制”“B默认复制全部正式Slot”的静态判断经实际源/运行反驳撤回，不能列为已修产品缺陷。新r10/r11实际失败独立保留，与这些误判不同。

后续合法真人记录命令（不自动连接，不在他人游戏运行时执行，未提供外部主机时只得nonclient）：

```powershell
$env:ETGM_RECOVERY_TRACE = '1'
& .\tests\run_real_play_probe.ps1 -PassiveClient -PassiveSeconds 300 -TimeoutSeconds 360 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived -ProductPath $privateProduct -PrecompiledProbeDirectory $privateBundle -OutputDirectory $freshOwnedBuild -GameDirectory $gameRoot
```

`$privateBundle`活跃输入为 `%TEMP%/etgm695-passive-bundle-20261107-r12-84ae775d`，含本轮Probe/WindowLayout与前三helper；产品引用沿本轮既有私有155 DLL。实际场景frame范围需真人记录后明确，不能靠role B命名推导IsClient。原始本轮TSV/截图只保本地，不提交Git；轻量证据见 `issue695-passive-recording-20261107.json`。本轮未用WINDOW，N/T不适用。

### 本轮清理实况

私有入口已清各次compile scratch和回归产品DLL。本轮结束拟清r10/r11/r12运行inputs、BepInEx/测试save和helper副本、重复启动截图、被替代r7/r10/r11二进制及新复制控制产物，保r12活跃bundle、私有产品输入和最小帧/span/截图/失败状态。只读盘点/独立依赖核验确认r12运行不依赖r10/r11二进制；拷贝result中的r4/r10 retained路径是历史来源回指，不是消费路径，未来退休可失去重放性但不改原result/FAIL。

实际清理命令**在进程创建前被执行策略拒绝**，命令内核验/删除均未执行，不能记成“已清理/全部安全门已跑”。没有重试或换工具；全部拟删对象暂留并记 `BLOCKED(cleanup-policy)`，不是追加证据。此前被拒路径、local、正式文件及他人目录不碰；自有worktree也因旧拒绝和未完成诊断保留，不重试移除。

**当前进度：已勾 1/4（本轮 +0）**。M3仅保留此前“工具缺口明确”分支，M1/M2/M4未勾；用户原始卡顿诊断/修复目标未完成。

## 当前候选：恢复保存同帧量具（基础probe私有编译通过）

2026-11-07续轮，main仍 `fb92a9be` / 协议155，自有 `fix/695-client-stutter` 已交付基础入口 `80562ad2` 并继续补运行入口的预编译输入。完整基础probe、三辅助产物与默认产品回归均编译通过。未改产品行为、未启动游戏，不把151数字当155改前基线，也不把编译通过当修复完成。

### 修改与采样合同

- `tests/RealPlayRecoveryTrace.cs:12`：`ETGM_RECOVERY_TRACE=1`才安装，默认关闭；只在tests侧观察六个产品方法，不改 `src/`、调用顺序、保存节拍/内容、弹幕/特效或同步频率。解析精确签名/返回类型，目标缺失或安装异常真实暴露。
- 六方法为 `TickClientRecovery`、`PersistClientRecovery`、`CaptureClientJournal`、`EncodeClientJournal`、`WriteRecoveryFile`、`PackRecoveryFile`。prefix只记录数值，finalizer结束同一个调用实例并返回原 `__exception`；Persist另记原bool返回值，不改返回。重试产生多个span，不按方法名合并调用，子span带直接parent id。
- 每span保存方法序号、唯一调用id、parent、进入时Unity frame/IsClient、start/end Stopwatch ticks、三代GC原始计数、used heap原始值、fault和Persist结果。**没有路径、存档内容、地址或玩家身份。** Tick inclusive含其它恢复相关工作；写入inclusive含Pack。最终采样点读数不是多计数器的原子快照，不能用极窄边界差认定引擎顺序。
- 主线程id在安装时获取；非主线程在读取Unity/缓存前仅计数，输出 `offThreadCalls` 并由分析器标UNCOVERED。固定1024个待写span、200000帧/1000000span行上限；达到上限明确计dropped，不扩容。缓冲关闭前drain；关闭时还有activeSpan则收据原值和分析缺证保留，不新增异步补写/备用路径。
- `tests/RealPlayProbe.cs`安装、Late采样、关闭共三处接线，runner仅加入新源的复制/编译清单。新Late标记位于**既有frame-times采样之后**，避免新writer插在既有wall-clock读数与GC/heap之间；新表用自己真实ticks，不能按相同Unity frame直接拼接其它表。旧帧表仍可能受整体诊断开销影响。
- 输出 `recovery-frames.tsv`、`recovery-spans.tsv`、`recovery-methods.tsv`、`recovery-trace-status.json`，只进入既有夹具独占角色输出目录。前者逐相邻Late标记保留两端frame/ticks、loading/IsClient、三代GC和heap。上一个标记后的新writer耗时/净堆/GC单列为observer，它只量writer本身，**不等于全部Harmony成本或随后由探针诱发的GC**。

### 离线复算与不能声称的结果

`tools/analyze_recovery_trace.py`按真实 `[startTicks,endTicks)` 归帧，不按span入口Unity frame或日志打印时刻。跨帧span及缺parent保持UNCOVERED；仅因位于首尾区间外而无法包围的span单列，不抹掉已经完整的中段；缺parent、dropped、activeSpan仍是整份采集缺口。parent-inclusive扣直接children只得到自耗时，不能把六方法inclusive求和。帧内只加不重叠的根span，并命名 `instrumentedRoot` 而非“客机保存总耗时”。

CLI必须指定实际 `--client-state client|nonclient`，只选两端IsClient均符合的帧；角色切换或span与帧角色不一明确缺证。共享Write只有自己及Persist祖先都在client时才记 `client-persist`，其它记 `other-or-unobserved-caller`；主机/前厅绝不靠退出role标签当客机。Persist `returnTrue`包含no-op/未变化；只有本次实际Write子span证明进入写入helper，**不证明文件持久化/恢复正确**。内部异常被Persist捕获后，子span仍fault，外层bool仍按原返回，二者分列。

显式选场景起止frame，先剔除任一边界loading、再跳120帧、按顺序取3000；不足不缩分母。输出mean/p50/p95/p99/max、严格>50/>100计数、三代GC分别累计（不相加）、逐方法包围/自耗时、带span id的长帧。净堆允许负值，余量 `frameNetHeap-rootNetHeap-observerNetHeap` 原样输出；不是累计分配字节，也**不是完整Update/Late/render闭合账**。span的GC计数跑到父帧计数外时标UNCOVERED，不能伪造成同帧归因。

```powershell
# 在未来合法夹具运行中设置，不部署到正式插件，不单独启动第二实例：
$env:ETGM_RECOVERY_TRACE = '1'
# 实际夹具入口、场景/相机/帧率、存档保护与唯一输出目录另登记，当前未执行。
python -I -B -X utf8 tools/analyze_recovery_trace.py '<独占角色输出目录>' --client-state client --start-frame <场景起点> --end-frame <场景终点> --warmup 120 --frames 3000 --output '<轻量结果.json>'
python -I -B -X utf8 tests/test_recovery_trace_analysis.py
```

只用于单独诊断臂，不把 `ProbeProfile=Performance` 的名字当零诊断开销证明；本量具不是旧capture-profile十项明细之一，单独状态文件/环境请求必须随报告附上。干净性能基线/复测保持它关闭；需要实测探针开/关自身开销，不能从人工扣除observer后宣称产品帧率改善。真实分配调用栈、文件I/O子段、其它引擎/渲染段仍不足，不能单凭 `WriteRecoveryFile` 自耗时宣布磁盘是根因。

### 本轮授权与私有编译

前轮用户回复“允许”后，仅在自有worktree临时采用PR417 `c9be5d38` 的构建工具和相邻测试，当时两文件未纳入PR698。用户现要求继续补齐完整probe私有入口；本轮在该基础上增加 `-Target Probe -ProductPath <私有产品DLL>`，为使新模式可审查复现，基础工具与本票增量一起进入本票开放候选，不修改#414、PR417或他人分支，也不合并PR417/main。全部编译仍经 `tools/build_review_candidate.ps1`，两个原runner只作AST输入，不执行。

前轮result的 `baseline.toolHead=0383e4a9`、本轮result的 `toolHead=d7832449` 均是运行时工作区HEAD，工具改动当时尚未提交；PR417 `c9be5d38` 是基础依赖，不单独代表Probe扩展。候选以本轮实际提交为准，不将工作区HEAD或计数当字节身份认证。

|实际范围|PlanOnly|真实私有编译|不能代替的证据|
|---|---|---|---|
|当前155完整397个src、63PNG、18引用|通过，未调用编译器|exit0，0错误、73警告；EXITED/drained=true|不含tests，不是probe编译或原生验收|
|仅 `RealPlayRecoveryTrace.cs`、产品18引用/63PNG规则|通过，未调用编译器|exit0，0错误、0警告；EXITED/drained=true|不是完整 `RealPlayProbe.dll`，未实际安装Harmony|
|本轮基础 `RealPlayProbe.dll`，139源/19引用/0资源|通过，未调用编译器|exit0，0错误、160警告；EXITED/drained=true|不含可选具名Boss夹具、helper程序或早期patcher；不是实机验证|
|本轮默认产品模式回归，397源/18引用/63PNG|通过，未调用编译器|exit0，0错误、73警告；EXITED/drained=true|未修改产品，无性能改善含义|

轻量结果与准确输出目录见 [本轮编译记录](issue695-private-build-20261107.json)。单文件源明确复制到独占TEMP目录，工具读取Git基线时两次打印 `not a git repository`，`sourceHead=null` 原样保留；不把它称作源码身份检查通过。工具固定case名 `full-product-compile` 在这一行不代表完整产品，实际只有1源。完整产品候选保留作后续引用，单类DLL与两次compile临时目录已由入口删除。

相邻工具21项纯静态检查通过。Mono.Cecil只读本轮产品DLL元数据，确认六方法的参数、返回类型、实例/静态形态以及 `IsClient` getter、`Instance` 字段匹配；没有执行产品/Unity，不能替代运行时反射、Harmony安装/卸载或观察成本验证。

独立只读复核确认两份编译result的实际源数、错误/警告和进程终态，确认未将单类通过写成probe/原生通过，并要求补明toolHead语义；已落实。其最初“probe引用17个、可直接组合全部源”的判断经本轮源码复核撤回：实际19引用，ScreenCapture缺口不能靠组合源消除。

前轮完整probe缺口现已补齐：`tools/build_review_candidate.ps1:250`直接解析native runner中输出 `RealPlayProbe.dll` 的编译AST及其前置引用赋值，取138个固定源名加裁剪后的guard，16个managed＋2个BepInEx＋产品DLL，共19引用，包含 `UnityEngine.ScreenCaptureModule.dll`。不混入产品src，不嵌产品PNG，不给probe增加产品的optimize/utf8output旗标；`-noconfig`仍由真实csc调用提供。guard仅在实际compile时生成在私有scratch，PlanOnly不生成源码或启动编译器。范围明确为基础probe，不包含可选具名Boss源及extraCompileSources。

`tests/test_build_review_candidate.ps1:44`新增两目标PlanOnly及4个入参错误控制；23项纯静态和6项控制通过。故意缺产品DLL的负例打印 `REFERENCE_MISSING`/FAIL，测试确认未编译、没有误报ok，不是漏记的生产构建失败。另复跑17＋9个离线用例通过。Mono.Cecil只读新probe，确认产品、Harmony2.9、ScreenCapture引用及安装/采样/关闭调用均进入程序集；没有执行这些调用。

```powershell
# 仅私有编译；fresh-*必须换成本轮未使用的TEMP路径。ProductPath指上轮已编译私有155 DLL。
& .\tools\build_review_candidate.ps1 -Target Probe -ProductPath $privateProduct -PlanOnly -OutputDirectory (Join-Path $env:TEMP 'fresh-probe-plan')
& .\tools\build_review_candidate.ps1 -Target Probe -ProductPath $privateProduct -RetainCandidate -OutputDirectory (Join-Path $env:TEMP 'fresh-probe-build')
```

独立接线静态审查未发现必现缺陷，但明确两个运行边界：`ETGM_RECOVERY_TRACE=1`须由实际runner父进程环境传入，不能以编译包含类代替已启用；异常退出不会补写正常Finish的closed状态，缺终止证据仍UNCOVERED，不增加未经证明的退出补救路径。

另一独立审查确认基础probe源/引用/参数/guard及TEMP边界，未发现阻断缺陷；指出 `authority.flags` 只含响应文件参数，本轮新增 `commandLineFlags=["-noconfig"]`明确其余实际命令行参数，未改变编译命令。已有r2实际编译报告保留原貌，不倒填字段；新PlanOnly控制另核该字段。本次只测默认游戏父目录与基础probe，不覆盖runner的非默认GameDirectory、可选命名夹具或完整运行准备。

### 预编译产物接入（仍未运行游戏）

后续只读核对发现原runner即使已有probe DLL仍会无条件编译三个helper和probe，本轮继续在指定私有入口增加 `FailureDump`、`DesktopCapture`、`EarlyIsolation` 三个Target，取各自原native编译AST，而不是用产品规则编译helper。新bundle固定为 `%TEMP%/etgm695-probe-bundle-20261107-r4-84ae775d`：

|目标|源/显式引用|真实编译|产物相对bundle|
|---|---|---|---|
|Probe|139/19|exit0、0错误、160警告|`Probe/RealPlayProbe.dll`|
|FailureDump|1/1|exit0、0错误、3警告|`FailureDump/ProbeFailureDump.exe`|
|DesktopCapture|1/2|exit0、0错误、9警告|`DesktopCapture/ProbeDesktopCapture.exe`|
|EarlyIsolation|3/4|exit0、0错误、0警告|`EarlyIsolation/ProbeEarlyIsolation.dll`|

均先PlanOnly再真实编译，子进程EXITED/drained=true，scratch已清；只编译、不执行helper或patcher。两个Framework exe沿原runner使用默认csc框架配置，1/2是**显式**引用数，不是包含csc默认引用的总数；没有给它们强加 `-noconfig`/`-nostdlib`。默认产品再回归一次，397源/18引用/63PNG、exit0/0错误/73警告，DLL不保留。

`tests/run_real_play_probe.ps1`新增 `PrecompiledProbeDirectory`：入口检查四个实际文件，后续只复制到本轮运行目录，跳过原native四个csc；没改原普通编译路径、角色数量、存档准备或授权条件。只接受基础probe，不接 `CompileOnly`、具名Boss/extra源和C++窗口采集。当前只测试Direct/default game范围；非Direct网络与窗口布局等外围PowerShell Add-Type尚未执行，不能据跳过四个csc宣称完整runner没有其它编译/副作用。

新增 `tests/test_probe_precompiled_inputs.ps1`直接提取真实runner的preflight与copy分支执行7项：既有四编译调用确实留在else、预编译复制/消费者变量、默认不启用及4类拒绝均通过。未执行完整runner，未创建游戏运行树或读取存档；copy测试只在本轮TEMP生成4个副本，未加载它们。最新构建控制为23项静态＋9项PlanOnly（5个target＋4个输入负例），17＋9个分析用例仍通过。

独立增量审查确认三个helper参数/引用、copy后的四消费者路径与原runner一致，未发现阻断缺陷。只核存在/复制，不声称入口验证了四产物跨文件同源；本轮来源由四次明确构建命令及各自result记录。没有新增哈希或跨文件身份门，也没有将分支测试当成插件加载通过。

实机仍有明确边界：runner的 `RoleCount=2..4` 与本会话“不启动第二实例”不兼容，不能直接 `LaunchGame`。本轮没有修改角色/健康检查为伪单端，也没有操控其它会话；后续需要单端采样接入同版本外部主机或明确可用的真实对局窗口。编译齐全不等于原生启动已就绪，M1/M2/M4继续未勾。

### 验证、剩余缺口与接续

- 17个合成Python用例及独立复跑通过，覆盖归帧、父子不重算、负净堆/三代GC、loading两端/120预热、严格阈值、跨区间、缺parent、状态丢样、schema、原异常位、共享helper来源、角色切换、成功no-op、GC边界及首尾缺样；接线检查只是字符串/表头一致性，不是C#编译或真实Harmony验证。此前151分析的9个用例仍通过。
- 独立合同审查指出并落实：必须用finalizer/调用实例父链、精确时钟区间、非主线程计缺证、共享helper来源。独立代码审查的角色混入/祖先角色不够/成功不等写盘已补合成反例修正；关闭期间不新增理论补救，`activeSpan`缺证保留。新代码尚未取得实际游戏安装/卸载证据。
- 早先 **BLOCKED(build-entry)** 是当时未获临时采用授权的真实结果，不改写；前轮解除选择阻塞，本轮补齐基础probe编译。#414/PR417仍open/未合并；真实Harmony、运行成本与原生依旧缺证。
- 本轮不启动、停止、暂停或控制游戏/Unity/Wwise；不写游戏资源、正式插件或存档配置。只创建独占TEMP编译输入/输出，没有游戏运行副本或原生日志。此前两次清理拒绝不重试/不换路径，自有worktree和已存在API草稿暂留并沿用BLOCKED(cleanup-policy)。
- 本轮新增单文件TEMP源副本已核绝对路径、祖先/后代无重解析点、所有权及无活动消费者，但删除命令也被执行策略拒绝；未执行、未重试、不换方式，保留 `etgm695-trace-src-20261107-84ae775d-c9be5d38` 并记BLOCKED(cleanup-policy)。四份result与产品候选是后续输入/最小证据；两次编译scratch及单类DLL已由获准入口清除，不能与该拒绝混为一谈。
- 本轮新probe和产品回归的scratch/guard、回归产品DLL已由入口清理；基础probe候选、上轮产品输入与轻量result留作后续使用。没有生成新的游戏副本或人工源复制目录；此前拒绝路径未重试。
- r4 bundle现为活跃候选；复制测试的4产物与被替代r2 probe DLL均核绝对路径、祖先/后代无重解析点、所有权及无活动消费者后，删除命令整体被策略拒绝。未执行、未重试/换方式，暂留 `%TEMP%/etgm695-precompiled-inputs-20261107-r4-84ae775d/copied-inputs` 及 `etgm695-probe-build-20261107-r2-84ae775d/RealPlayProbe.dll`，BLOCKED(cleanup-policy)不能写成已清。
- 上轮Git差异检查真实报过内存不足并中断，未把它写成通过；本轮重查环境后同项通过，没有停止他人进程、修改系统内存设置或回退别人的工作。
- **当前进度：已勾 1/4（本轮 +0；M3此前仅按“工具缺口已明确”分支勾选）**。本轮17个恢复分析用例与9个日志分析用例复跑均通过，不增加产品验收。未用WINDOW，N/T不适用。缺155同场景定量基线、闭合堆账、真实分配归因、单点产品修复和可见行为复测，原目标仍未完成；不因编译成功猜测优化或削减保存/表现能力。

本轮按原票四项逐项审计，历史0/4仍留在下面对应轮次，不倒改旧结论：

- [ ] M1 当前构建同场景主/客固定窗口帧表已采样、可复算。151非受控日志不能代155。
- [ ] M2 每帧heap、gc0/1/2与Update/LateUpdate/render段账有据，残差按实标注。完整原生账仍缺。
- [x] M3 至少一条长帧→段→调用点证据链成立，或明确无法归因的工具缺口。此前只满足后者；当前真实安装、分配栈及完整段账仍缺，未认定具体根因。
- [ ] M4 证据指向的单点修复完成同法复测与可见行为回归；若只能诊断则保持未勾。

## 新证据：2026-11-07 协议151群友实际对局

**OBSERVED：客机确有间歇长帧，但不是持续低帧率；主机同样存在长帧。优先继续量客机恢复存档通道，不把它直接宣布为根因。** 本节只读用户本轮指定的 `真实联机日志输出/20261107-1` 中两份今日文件，不使用目录中的旧日志，也不沿用旧性能结论。先前155未运行结论保留在下一节。

### 输入、版本与会话

- 主机 `etgm_logs(主机）/etgm_pid780.log`：41,570行，13:34:46.872–14:43:33.314；第63行自报 `v0.151.0 protocol 151`。
- 客机 `etgm_logs（客机）/etgm_logs/etgm_pid14132.log`：52,011行，13:32:05.826–14:45:07.287；第64行同版本。文件首行时刻由结果JSON保存，文件修改时间不代替最后事件时间。
- 发行tag `v0.151.0` 为 `a6b41111`；当前main为 `fb92a9be`、协议155。日志版本字符串不能证明玩家DLL逐字节身份，本轮不做哈希核验。
- 主机第202行是 `native-menu-ip`，客机第732行明确 `over udp`；双方有Steam桥不等于本局使用Steam P2P。本轮是用户提供的真实双端日志分析，不是代理新跑的实机验收。
- 双方相同wire会话及epoch，六个楼层的scene/seed/房间数相符：castle→sewer→tt5→mines→catacombs→forge。只据此确认同一局；不据跨机器墙钟推导单向延迟或same-tick配对。
- 主机第41458行、客机第51680行已经返前厅；客机第51760行主动离开会话，第51774行回到Listening。启动、换层及此后前厅/退出不能当作战斗卡顿样本。

### 可复算口径与数字

工具 `tools/analyze_play_stutter.py` 只接收两个明确文件路径，原地只读，不递归搜旧日志，不复制原文、玩家身份或地址，不计算哈希。轻量结果在 `docs/current/issue695-real151-summary.json`，保存原日志行号及筛选锚点；缺少的全帧指标为null。

每层从ready之后第一条FRAME-STATS继续等待至少120个累计有效帧，再用下一条报告作计数起点；终点为换层/返前厅前最后一条。累计 `frames` / `over100Total` 相减，不累加重叠ring计数。只保留整个4096帧ring都落在该内段的报告。**这是回顾性楼层内段分析，不是精确剔除前120帧、固定3000帧、同相机/同帧率的受控A/B；暂停、Boss出场等也不能完全剔除。**

|指标|主机|客机|
|---|---|---|
|六层累计计数内段|221,652帧 / 3,768.537秒|405,497帧 / 3,676.318秒|
|内段 `>100ms` 帧数|178（约2.83次/分钟）|167（约2.73次/分钟）|
|保留的完整4096帧ring报告|227条|234条|
|各ring平均帧时的中位数|16.94ms|9.405ms|
|各ring p95的中位数|19.80ms|13.99ms|
|各ring p99的中位数 / 最大值|25.96 / 55.22ms|24.685 / 49.61ms|
|保留ring里最大引擎帧间隔|251.95ms|182.30ms|
|全内段精确mean/p50/p95/p99/max、`>50ms`|UNCOVERED：没有逐帧表|UNCOVERED：没有逐帧表|

不能把“各ring指标的中位数”写成“全部帧的分位数”，不能把ring最大值写成全局最大值；两个内段时长/帧数不同，不是修复前后对照。总体上客机帧率更高，仍可感受到突然停顿；这也否定了“主机完全没有长帧”的字面解释，不否定玩家主观体验差异。

|层|主机计数起止 / 帧数 / >100ms|客机计数起止 / 帧数 / >100ms|
|---|---|---|
|1 castle|13:37:48.134–13:45:18.394 / 26,697 / 14|13:37:56.198–13:45:26.358 / 52,485 / 20|
|2 sewer|13:45:48.416–13:57:35.126 / 41,546 / 43|13:45:56.369–13:57:41.635 / 84,848 / 37|
|3 tt5|13:58:09.253–14:09:24.635 / 39,847 / 32|13:58:31.637–14:09:16.819 / 81,359 / 27|
|4 mines|14:09:54.660–14:18:40.064 / 30,460 / 29|14:10:01.833–14:18:32.066 / 49,954 / 21|
|5 catacombs|14:19:10.438–14:27:55.734 / 30,965 / 25|14:19:32.233–14:27:47.392 / 51,924 / 23|
|6 forge|14:28:25.756–14:43:11.241 / 52,137 / 35|14:28:32.406–14:43:02.724 / 84,927 / 39|

客机最差p99报告在第30578行，14:16:16.982：4096帧、平均11.12ms、p95 14.20ms、p99 49.61ms、>50ms 35帧、>100ms 2帧、最大142.17ms。主机同一楼层也有较重尖峰，第24737行14:16:09.964的p99为55.22ms；这两条仅各自描述，**不是严格同时间窗比较**。

### 长帧、GC与候选归因

1. **OBSERVED：15条可以明确落在客机楼层内的Top20样本全部 `gc0=1`，wall为162.6–182.9ms，heapDelta全部为负。** 主机保守同法得到15条、223.4–253.4ms，也全部 `gc0=1`。锚点包围完整 `[t-wallMs/1000,t]`，两端各留0.101秒容纳最粗0.1秒打印舍入；这是单端区间定位，不是跨端WINDOW。这是长帧与GC同一区间共现，不是“全部长帧都由GC造成”，更不是某个调用点造成分配的证明。
2. 客机第51990行的事件 `t=3707.5`：`wallMs=179.2`、`gc0=1`、`heapDelta=-106450944`、主线程 `cpuMs=140.6`、`pre=168.9ms`；其前后普通报告锚点是第45000/45064行，均在forge。`pre`包含window/net/session，**不是单指收包**。15条客机样本的最长段分别为pre 9、preRender 2、mid/present/late/tail各1，不应把落在哪段就当作谁分配最多。
3. **OBSERVED：session有真实耗时尖峰。** 客机第45043行14:33:51.108：插件119.3ms、session117.2ms；第45057行14:33:52.168：插件171.3ms、session168.5ms。同附近第45087行的10秒TICKS汇总，`TickClientRecovery`平均0.648ms/调用、占session+tail tick总时长64.5%。**10秒汇总与单帧没有共同frame id，不能拼成已证实的逐帧调用链。**
4. 在所选完整TICKS窗口里，客机 **326/362** 个窗口的session/tail最大累计tick是 `TickClientRecovery`。源码 `src/EtgMultiplayerReconnect.cs:621`、`:691` 每0.5秒进入恢复保存；`:448`依次Capture/Encode，在payload改变时Write。`src/EtgMultiplayerRecoveryJournal.cs:197`保存位置/背包等，`src/EtgMultiplayerRecoveryState.cs:546`在调用线程同步 `WriteThrough`/Flush/Replace。**这是证据最强的下一轮候选，不是已证明磁盘慢，也不授权直接取消保存/改线程/加缓存。** 缺少Capture、Encode、写入、替换各段同帧耗时/分配栈/GC，不能区分CPU、I/O或落在此处的GC暂停。
5. 完整PROFILE窗口主/客分别369/353个，而同段TICKS有370/362个，缺少的低长帧窗口不是零开销。仅已打印窗口插件平均2.5447/1.9529ms；不是整个插件（包括Harmony/LateUpdate/渲染钩子）的全局平均，更不是GC独占耗时。BURST/STALL的 `frame=` 是进入当前Update时拿到的引擎间隔，`plugin=`是当前Update执行时间，两者并非同一个时间区间，不能按字段名字直接比较占比。
6. 完整ALLOC窗口主/客371/362个，`gc`累计143/164；帧加权 `modKB/f` 为50.5988/29.9744，其中 `preKB/f` 为25.6300/25.9918。这里单位实际是KiB，值是**截零后的正净堆差**，不是累计申请字节或泄漏量。它们的采样范围与帧计数不同，不能用gc数除长帧数判因果；缺gc1/2和闭合逐帧堆账。

### 网络、其它异常与环境

- 内段LINK轮询的平滑RTT：主机753个观测，中位167ms、观测p95 426ms、最大828ms；客机734个观测，中位157.5ms、观测p95 474ms、最大927ms。它是心跳回显经0.3指数平滑的应用层值，包含双端调度/处理；不是单向网络时延，也不是独立逐包RTT分位数。不能宣布网络已排除，亦不能仅凭它断言运营商丢包。
- 全日志慢handler打印样本主机11条、客机30条（13种内层类型）；客机最大154.79ms是0xAD，第50216行。`SLOW PACKET`在HandlePacket前后计时，>20ms且约1秒限频，**不是网络在途时延，也不是慢包总次数**；GC/抢占可能计入。
- 客机15条Goop异常打印不等于15次错误：`src/EtgMultiplayerGoop.cs:1559`前三次及每50次才打印，`:2551`的`gx`是累计故障。第46794行14:35:52.384首次观测 **gx613**，第51519行及退出后仍为613。另8条Statue trail node-count异常集中在14:26:26.516–26.582，第38948行起；没有总计数，不能声称只发生8次。它们是实见功能异常，尚无与长帧同frame的因果证据；不顺手改与本票无关的表现代码。
- 主机还打印1条启动网络地址枚举异常、第19904行1条蛇王死亡材质捕获异常；不能拿稀疏错误名解释整场客机顿挫。
- 两端均有失焦/回焦记录；所选内段分别51/33条状态变化。未采机器配置、帧率上限、垂直同步、录制/overlay和GPU等待，不归咎环境，也不称ENV已排除。音频/敌弹/隔离体旧静态疑点仍是候选，不能因这次session热点就声称已排除所有其它路径。

### 量具语义与缺证

- `src/EtgMultiplayerProfiler.cs:521`每15秒打印最近4096有效帧，`frames`/`over100Total`累计；`:1141`只滤native loading，不滤前厅/暂停/出场。`:1237`仅max>22ms出PROFILE，所以全局精确帧表仍UNCOVERED。
- `src/EtgMultiplayerAllocRecorder.cs:258`以Update起点到下一Update起点结算wall/gc0/heapDelta；`engineMs`来自前一引擎间隔。`:494`取**退出当时**IsClient，`:529`才统一打印。故客机行首role=host并非真实游戏角色变化，前缀14:45:07也不是尖峰发生时间；不能用 `wallMs-engineMs` 算插件开销。
- 退出Top20中客机四条351.1–1283.2ms发生在返前厅/离开会话阶段，另187ms在退出会话后，均不纳入楼层样本。3081.5ms是独立LOADING样本，不能冒充战斗冻结。主机两个启动样本和三个跨返厅/换层边界样本保留原值但不纳入15条归因样本。
- light模式方法计时/分配栈未开，`presentMs`只是最后相机回调到下一Update的间隔，不等于纯GPU/驱动；`gapMs=0`由时间段定义闭合，不代表堆账闭合。CPU/GC的PROFILE采集又受 `perfReportAlways` 开关限制（`src/EtgMultiplayerProfiler.cs:802`），日志的 `cpu=unknown` 不能用来排除GC。
- 本节测量/恢复源码与tag151的对应文件 `git diff --exit-code` 为0；Mod入口新增的155表现路径不投射到151。引用行号指本轮main源码；旧注释中的历史数字不作证据。

### 复算、交付与下一步

```powershell
python -I -B -X utf8 tools/analyze_play_stutter.py --host '<今日主机etgm_pid780.log>' --client '<今日客机etgm_pid14132.log>' --output 'docs/current/issue695-real151-summary.json'
python -I -B -X utf8 tests/test_play_stutter_analysis.py
```

9个合成离线用例通过：累计计数/重叠ring、PROFILE缺窗、跨界尖峰、退出角色、预热不足、明确输入去隐私、focus安装日志、限频错误计数、尖峰起点跨界。首次真实提取发现focus安装行没有focused字段，已按实际事件前缀修正并增加回归；不掩盖首次失败。没有执行含旧哈希/递归旧日志的归档工具。

独立只读复核确认主/客保守15/15条、代表样本、engine/wall错位、pre与present边界及累计差分；另一个侧审确认Goop最大计数613、首次/末次行号和15条限频打印关系。前8个用例也由独立核验复跑；新增完整跨度/舍入处理由主线程运行第9用例及重新提取，15/15计数不变，未冒称该新增部分已独立审过。静态/离线通过不代原生改善。

**当前进度：已勾 0/4（本轮 +0）**。新增的是151真实对局观察，不是155受控A/B、完整堆账或修复复测；不改变先前BLOCKED(build-entry)结论。本轮未编译、未启动/控制游戏、未改产品/存档/配置/正式插件；没有实测改善。未用WINDOW，N/T不适用，不能给这次离线分析倒填跨端配对门限。

下一步先在可用构建入口/合法游戏窗口补**同一frame id的帧时、GC与恢复保存内部阶段**；同时补Goop inner exception及计数，确认它是否落在长帧。先量再确定一票一个成因和唯一改动，不降低内容、同步/保存能力或把高帧率当作无需修复。独立核验、源码解释和离线测试各自记账；PR698保持open，不合并、不发版。

## 先前S0结论（协议155，未跑原生，保留）

**BLOCKED(build-entry)，没有本轮原生性能数字，也没有产品优化。** 本文只使用2026-11-07当场读取的源码、Git、Gitea与进程查询；未读历史卡顿专题，源码旧注释中的性能数字也不作依据。诊断成功不等于修复成功。

- [Issue #695](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/695)：当前进度 **已勾 0/4（本轮 +0）**；静态盘点不替代帧表、归因和可见行为验收。
- 自有分支 `fix/695-client-stutter`；主树不切分支、不提交、不stash、不restore。PR只供审阅，保持open；不推main、不合并、不关闭票、不发Release。
- 唯一指定构建入口仍有旧身份门：`tools/build_review_candidate.ps1:124` 固定写 `local/issue4-*`，`:466` 获取全输入身份，`:548`/`:552` 比较候选SHA256，`:555`/`:572` 比前后身份，`:672`/`:715` 无论是否保留候选都写local结果。**PlanOnly也不能执行**。本轮只做PowerShell AST检查，没有运行此入口、`build_and_run.ps1`或替代编译命令。
- [#414](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/414)已有工具整改，[PR417](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/417)实时为open、merged=false。本轮未使用它，不修改他票，不借用未接受入口绕过阻塞。文档交付不依赖该PR，PlanOnly/完整编译/原生仍受阻。
- 本轮未启动、结束、暂停或控制游戏/Unity/Wwise/录制进程，未部署插件、未修改存档配置。未使用WINDOW；不存在实测采样间隔或N/T依据，不补造。

## S0-1 基线与实时状态

2026-11-07本轮执行：

```text
git fetch origin                                      exit 0
git rev-parse --short HEAD                             fb92a9be
git rev-parse --short origin/main                      fb92a9be
git status --short --untracked-files=no                空
src/EtgMultiplayerProtocol.cs:604                       Revision = 155
PowerShell                                            7.6.9，禁profile
Get-ChildItem Env: | Where-Object Name -like ETGM_*     空（仅本会话环境）
2026-11-07T14:41:09.6463258+08:00 进程查询               未见EtG/Unity/Wwise/obs/obs64
```

进程查询仅证明该时刻未发现这些进程，不证明随后无人游玩或实机窗口已独占；已经给实机会话的信箱发送“本轮不占实机”通知，入队不当作对方确认。运行游戏前仍须协调窗口。用户“不启动第二个游戏实例”的硬边界未被本轮解释成双开许可。

Gitea使用 `tools/gitea_api.py` 与用户安全存储，不回显凭据：开放Issue全4页 `50/50/50/28`，开放PR全3页 `50/50/27`，里程碑全1页3项。当前相关开放票为#377性能总表、#8时钟预算、#15终验与#414构建前置；前三票历史性能正文/评论按本次禁读指令不展开、不取数、不修改。#414正文、全部1条评论和PR417正文已读。最新提交与origin/main当前两入口文档已核对；版本不等于接受的产品候选。

自有worktree从 `origin/main` 创建，使用 `--no-checkout` 后的worktree独立sparse配置不展开 `local/`、`decompiled/`，因此不产生需删除的历史local副本；原生源码仅在主树只读。未改共享sparse配置或原有worktree。

## S0-2 客机独有路径

“每帧”是入口频次，不是测得的执行次数或成本；内部条件见表。主机/客机共有的收包泵、队友化身、HUD不假称客机独有。

|路径与方法|当前源码依据|频次与客机条件|主机对应项|
|---|---|---|---|
|敌人复制体运动/动画/刚体 `TickEnemyGhosts`|`src/EtgMultiplayerMod.cs:3244`、`:3285`、`:4327`|非loading客机每Update，遍历enemyStates；移动或碰撞态变化才Reinitialize|`TickEnemySync`的hosting分支采集/发送，原生AI驱动身体|
|敌弹待建队列、出生组、逐弹姿态 `TickRemoteProjectiles`|`src/EtgMultiplayerProjectiles.cs:1264`、`:1277`|客机每Update；pending排序/资源解析、live逐弹外观/采样/速度写入|原生弹运动+0.05秒快照采集（`:1229`、`:1262`）|
|敌弹快照解包 `HandleProjectileSnapshot`|`src/EtgMultiplayerProjectiles.cs:1520`|有效0x30包，每条记录；已有state原地更新，新id才建对象（`:1598`、`:1602`）|生产0x30；`PumpReceive`本身两端都有|
|本端原生敌人隔离 `NativeEnemyQuarantine.LateUpdate/Suppress`|`src/EtgMultiplayerMod.cs:2587`；`src/EtgMultiplayerNativeEnemyQuarantine.cs:15`、`:25`|客机本地生成非复制体；每LateUpdate检查，首4帧/子层级变动/0.5秒重扫|不装该隔离组件；它是产品本地生成处理，不是夹具自spawn证据|
|子动画/具名VFX/死亡附属物重放|`src/EtgMultiplayerMod.cs:3257`；`src/EtgMultiplayerEnemyChildAnimator.cs:719`；`src/EtgMultiplayerEnemyVfx.cs:789`；`src/EtgMultiplayerEnemyDeathDrop.cs:789`|每Update处理pending及生命周期；子动画收包`:515`，死亡附属物收包`:607`|主机采样与事实发送，不跑这些客户重放循环|
|状态火星/火苗补偿 `TickEnemyStatus`|`src/EtgMultiplayerEnemyStatus.cs:171`|非hosting每帧走pending、`TickBurningSparks`与flash；只在有状态时有内容|读原生状态后按10/30Hz发送；原生效果自行发粒子|
|多部件和隐藏武器复述|`src/EtgMultiplayerReplicaParts.cs:163`；`src/EtgMultiplayerBossChildren.cs:634`；`src/EtgMultiplayerEnemyVisuals.cs:874`；`src/EtgMultiplayerEnemySubParts.cs:379`|IsClient每Update；按实际parts/stack/pending数量工作|采样实际主机部件，不跑上述纯复制体消费者|
|音频主机流重放 `TickAuthoredAudioPlayback`|`src/EtgMultiplayerAuthoredAudioTransport.cs:164`、`:170`；`src/EtgMultiplayerAuthoredAudioPlayback.cs:441`|客机每Update有界消费inbox/held；本端枪声上行另走UplinkSend|主机有另一条客机上行消费路径，不能说主机无音频网络开销|
|本地原声快速路径 `PostAuthoredAudio`|`src/EtgMultiplayerAuthoredAudioCapture.cs:842`、`:855`|每个被替换的原声事件；客机默认现场读ETGM_AUDIO_FAST再PostEvent|主机做owner/journal捕获；全局Ak钩子仍可能执行|
|激光保持/尾迹区/锁定补偿|`src/EtgMultiplayerEnemyBeamHold.cs:127`；`src/EtgMultiplayerPlayerShots.cs:1175`；`src/EtgMultiplayerPredatorLockOn.cs:49`|IsClient；具体装备/敌人/激光/尾迹存在才有负载|原生控制器，而非客户补偿|

`TickGhosts`（`src/EtgMultiplayerMod.cs:5196`）、`TickPlayerMeshes`、`TickPlayerShots`与`TickConsumablesHud`是共享入口；需要按分支/角色实测，不能因名字含remote就列成客户端独有。`TickConsumablesHud`在两端每帧都会调用（`:1820`）。

## S0-3 src 中全部 ETGM 环境开关

当场检索 `Environment.GetEnvironmentVariable`，再追 `AllocRecorderMode.EnvName`、`BirthGroupPolicy.OffEnvironmentVariable`、`ReadPerfSwitch`和`PerfArms.ReadEnv`四种间接读取，共52个具名键。下表是**当前消费者**，不是源码注释的历史宣称；只列开关，不启用任何改变内容的诊断臂。

|键|作用/默认/限制|源码|
|---|---|---|
|`ETGM_ALLOC_A1_LEGACY`|非负整数mask，bit16选择旧玩家弹序列化；默认0|`src/EtgMultiplayerAllocA1Pilot.cs:24`|
|`ETGM_ALLOC_SPIKE`|读取为非0开启，但当前allocSpikeEnabled无消费者；不能用来控制记录仪|`src/EtgMultiplayerAllocAttribution.cs:61`、`:76`|
|`ETGM_ALLOC_FRAME_MB`|读取正数/default8MiB，但当前allocSpikeBytes无消费者|`src/EtgMultiplayerAllocAttribution.cs:62`、`:81`|
|`ETGM_ALLOC_SPIKE_MS`|读取正数/default100ms，但当前allocSpikeMs无消费者|`src/EtgMultiplayerAllocAttribution.cs:63`、`:92`|
|`ETGM_ALLOC_INTERVAL`|ALLOC-ATTR/缓存普查报告节拍；0.5–60秒，默认10秒；AUDIO-HOOK仍固定10秒|`src/EtgMultiplayerAllocAttribution.cs:103`、`:266`、`:269`|
|`ETGM_ALLOC_HOOKS`|1启用Projectile.Update、animator.LateUpdate净堆增量/调用数；默认关，不是累计分配字节|`src/EtgMultiplayerAllocHooks.cs:33`、`:65`|
|`ETGM_RECORDER_MODE`|仅显式heavy开启方法/相机/GAP重型诊断；默认light，未开字段disabled|`src/EtgMultiplayerAllocRecorderMode.cs:17`、`:52`|
|`ETGM_CACHE_CENSUS`|1周期反射集合Count；默认关，排除数组，Count不是字节|`src/EtgMultiplayerCacheCensus.cs:18`、`:98`|
|`ETGM_TICK_DETAIL_LINES`|session/tail明细总行预算0–4000，默认400|`src/EtgMultiplayerTickSections.cs:142`|
|`ETGM_TICK_WORLD`|1启用world段18个tick计时/残差；默认关，还要求profileEnabled|`src/EtgMultiplayerTickSections.cs:160`、`:200`|
|`ETGM_AUDIO_FAST`|客机默认快速原声路径，0回旧捕获路径；每次事件读取|`src/EtgMultiplayerAuthoredAudioCapture.cs:856`|
|`ETGM_AUDIO_TRACE`|1扩展音频重放证据日志，默认关|`src/EtgMultiplayerAuthoredAudioPlayback.cs:55`|
|`ETGM_BACKGROUND_INPUT_GUARD`|默认开，0关闭后台鼠标/镜头输入抑制；不是模拟开关|`src/EtgMultiplayerBackgroundInputGuard.cs:21`、`:41`|
|`ETGM_BIRTH_GROUP_OFF`|1关闭出生组协调；默认开。改变呈现时序，不用于性能验收|`src/EtgMultiplayerBirthGroupPolicy.cs:20`、`:23`|
|`ETGM_BIRTH_GROUP_DIAG`|1出生组汇总诊断；默认关|`src/EtgMultiplayerProjectiles.cs:141`|
|`ETGM_BIRTH_GROUP_TRACE`|1保留出生组逐记录环形追踪；默认关|`src/EtgMultiplayerProjectiles.cs:139`、`:2553`|
|`ETGM_DEATH_DROP_TRACE`|1逐条死亡附属物日志，上限4096；默认关不代表调用者不拼字符串|`src/EtgMultiplayerEnemyDeathDrop.cs:63`、`:70`、`:626`|
|`ETGM_ENEMY_CHILD_TRACE`|1子动画收发/实际应用与现场观测；默认关|`src/EtgMultiplayerEnemyChildAnimator.cs:867`|
|`ETGM_ENEMY_CHILD_OBSERVE_FRAMES`|trace开时每1–60帧观测，默认6；不能当逐帧帧时间表|`src/EtgMultiplayerEnemyChildAnimator.cs:767`|
|`ETGM_ENEMY_FORM_TRACE`|1取消默认512条限制，并输出未匹配适配器原因|`src/EtgMultiplayerEnemyForm.cs:43`、`:55`|
|`ETGM_ENEMY_VFX_TRACE`|1扩展具名VFX及跳过原因日志；默认仍有有界日志|`src/EtgMultiplayerEnemyVfx.cs:364`、`:860`|
|`ETGM_SHARD_TRACE`|1逐条碎片归属/重放日志，上限4096；默认关|`src/EtgMultiplayerEnemyShardFx.cs:90`、`:102`|
|`ETGM_JAMMED_PROBE`|1黑化身体/子部件材质证据，周期采样且有上限；默认关|`src/EtgMultiplayerJammed.cs:243`、`:1034`|
|`ETGM_ROOM_DIAG`|1恢复房间/遮蔽诊断扫描与日志；功能性房间材质复述不受它控制|`src/EtgMultiplayerRoomPresentation.cs:72`|
|`ETGM_GOOP_CAPTURE_SELFTEST`|1启用Goop捕获自测注入；默认关。不是静默观测|`src/EtgMultiplayerGoop.cs:217`、`:1325`|
|`ETGM_NET_LATENCY_MS`|出站UDP劣化固定延迟；未设0，不用于干净基线|`src/EtgMultiplayerUdpTransport.cs:282`|
|`ETGM_NET_JITTER_MS`|出站UDP劣化抖动；未设0|`src/EtgMultiplayerUdpTransport.cs:283`|
|`ETGM_NET_LOSS_PCT`|出站UDP丢包0–100%；未设0|`src/EtgMultiplayerUdpTransport.cs:284`|
|`ETGM_NET_SEED`|出站UDP劣化随机种子；四项有非法值则该层关闭并报原因|`src/EtgMultiplayerUdpTransport.cs:285`、`:296`|
|`ETGM_PERF_ARMS`|1–4臂，默认1；帧首选择，候选只在arm1|`src/EtgMultiplayerPerfArms.cs:29`、`:39`|
|`ETGM_PERF_ARM_SECONDS`|每臂1–120秒，默认14|`src/EtgMultiplayerPerfArms.cs:30`、`:113`|
|`ETGM_PERF_ARM_ITEM`|A/B/C/D/E或none；当前src仅A网格扫描、B敌弹序列化有Candidate消费者，不能把C/D/E当已实现|`src/EtgMultiplayerPerfArms.cs:31`；`src/EtgMultiplayerPlayerMeshes.cs:265`；`src/EtgMultiplayerProjectiles.cs:1106`、`:1456`|
|`ETGM_PERF_P2`|1安装玩家网格发现的复用列表/0.10秒扫描前缀；默认不安装，改变工作方式的实验臂|`src/EtgMultiplayerPerfSwitches.cs:43`、`:164`|
|`ETGM_PERF_P2_EQUIV`|1等价观测请求；src读取并在回执标注，不单独启用产品替换|`src/EtgMultiplayerPerfSwitches.cs:44`、`:238`|
|`ETGM_PLAYER_SHOT_MODEL`|legacy恢复全记录/无模型续算；默认模型资格路径|`src/EtgMultiplayerPlayerShots.cs:1330`|
|`ETGM_PLAYER_SHOT_MODEL_DIAG`|1每5秒模型分类/收发/耗时计数；默认关|`src/EtgMultiplayerPlayerShots.cs:1332`、`:1542`|
|`ETGM_PLAYER_SHOT_MODEL_TRACE`|1模型详细追踪；默认关|`src/EtgMultiplayerPlayerShots.cs:1334`|
|`ETGM_SOURCE_CLOCK_LEGACY`|1改用旧到达时间语义；默认源时间，不用于本轮基线|`src/EtgMultiplayerProjectileMotion.cs:171`|
|`ETGM_SOURCE_CLOCK_DIAG`|1源端停顿/网络缺口等分类诊断；默认关|`src/EtgMultiplayerProjectileMotion.cs:174`|
|`ETGM_SOURCE_CLOCK_TRACE`|1源钟逐条观测；默认关|`src/EtgMultiplayerProjectileMotion.cs:176`|
|`ETGM_REPLICA_LEGACY_CLOCK`|1复制弹按墙钟而非游戏Delta推进；默认关|`src/EtgMultiplayerProjectiles.cs:1150`|
|`ETGM_REPLICA_STARVE_DIAG`|1记录取样超过最新样本的饥饿窗口；默认关|`src/EtgMultiplayerProjectiles.cs:1155`、`:1191`|
|`ETGM_REPLICA_NO_JUMP_CAP`|1取消单帧回正限速；默认保留，不用于本轮基线|`src/EtgMultiplayerProjectiles.cs:1158`|
|`ETGM_REPLICA_NO_PROJECTILE`|1关复制弹Projectile组件；改变更新，不能当优化通过|`src/EtgMultiplayerProjectiles.cs:1825`|
|`ETGM_REPLICA_NO_ANIMATOR`|1关复制弹动画器；削减动画，本轮不使用|`src/EtgMultiplayerProjectiles.cs:1827`|
|`ETGM_REPLICA_NO_RENDER`|1隐藏复制弹Renderer；削减可见内容，本轮不使用|`src/EtgMultiplayerProjectiles.cs:1831`|
|`ETGM_REPLICA_NO_RIGIDBODY`|1禁复制弹刚体；失去正常碰撞，本轮不使用|`src/EtgMultiplayerProjectiles.cs:1836`|
|`ETGM_REPLICA_OFF`|1不创建复制弹；削减内容，本轮不使用|`src/EtgMultiplayerProjectiles.cs:1841`|
|`ETGM_REPLICA_VISUAL_ONLY`|1用transform代替原生物理步；行为不同，本轮不使用|`src/EtgMultiplayerProjectiles.cs:1848`|
|`ETGM_REPLICA_STRICT_OFF`|1连敌人副本白名单表现组件一起禁用；削减内容，本轮不使用|`src/EtgMultiplayerMod.cs:1059`、`:2807`|
|`ETGM_ENEMY_BEAM_HOLD_OFF`|1禁客机持续激光补偿；削减表现，本轮不使用|`src/EtgMultiplayerEnemyBeamHold.cs:55`、`:127`|
|`ETGM_TRAIL_ZONE_CLIENT_OFF`|1禁客机队友尾迹区重放；削减表现，本轮不使用|`src/EtgMultiplayerPlayerShots.cs:1173`、`:1175`|

注意：当前记录仪资格是 `AllocRecorderPlan.GameplayWallMs=100` 和 `GameplayHeapDelta=8MiB`（`src/EtgMultiplayerAllocRecorderPlan.cs:22`），经 `EtgMultiplayerAllocRecorder.cs:353`调用；不能照三个已无消费者的ALLOC_SPIKE开关名字声称采集覆盖改变。Top20也不能拿来算全帧分位数。

## S0-4 每帧入口与热补丁

### 自有入口

- `EtgMultiplayerPlugin.Update`，`src/EtgMultiplayerMod.cs:1695`：每Unity帧一次。开头PerfArms/HUD/NPC/重放准备后，AllocFrameBegin/ProfileBeginFrame开始计时。顺序为window→net→session→ghosts→combat→vitals→rooms→world→ui/tail；profileStart之前的准备不属于其Update计时，不能把记录值称为整个插件成本。
- `net`为PumpReceive/transport recovery（`:1755`）；`session`含退出/peer/recovery/hello/send/session/Steam/loot/foyer（`:1770`）；`ghosts`含玩家化身、同伴、敌人复制体、状态/Jam/LotJ/尸体（`:1799`）。
- `combat`含战斗、子部件、HUD、死亡摘要、敌弹/反射、资源遥测、玩家弹/音频/poof/kick、玩家网格/围巾、火箭、Boss身体/子物体/死亡/烟/拖尾、激光/预警/爆炸/音频（`:1813`、`:1826`、`:1837`、`:1846`、`:1854`、`:1880`）。
- `vitals`为生命/视口/复活/目标（`:1894`）；`rooms`为网络房间/可见性诊断（`:1900`）；`world`为Boss房/房间表现、环境/NPC交互、神龛、心罐、矿车、门、宝箱、传送、blank/道具/伤害/死亡清理/召唤/慢handler（`:1904`）。`ui/tail`含名字、菜单、拾取/货币、Goop、catalog、信息卡/描边、结算（`:1950`）。
- `EtgMultiplayerPlugin.LateUpdate`，`:2003`：每帧堆锚点后FlushBirthGroupBatch。`NativeEnemyQuarantine.LateUpdate`见上一节；`EtgmRemoteGunChildFollower.LateUpdate`，`src/EtgMultiplayerGunChildPresentation.cs:832`，每个远端枪附属物每帧跟随翻转/显隐/粒子挂点，**两端都可能有**。
- `NetworkAddressTextbox.Update`，`src/EtgMultiplayerMenu.cs:16`，继承UI更新/编辑键重复，非战斗客机专有。`TransactionLedger.Update(uint,byte)`，`src/EtgMultiplayerTransactionLedger.cs:85`是普通事务方法，不是Unity回调。src未找到自有`FixedUpdate`声明；原生物理仍在引擎阶段，不能据此说没有物理负载。

### 实际热目标

|目标/插件钩子|安装源码|频次与范围|
|---|---|---|
|Projectile.Update→NetworkProjectileUpdate|`src/EtgMultiplayerProjectiles.cs:262`、`:846`|每个启用原生弹每帧；registered remoteProjectileIds返回false，普通复制弹跳过原生Update|
|AIBulletBank.CreateProjectileFromBank/BulletSpawnedHandler、SpawnManager.SpawnProjectile|`src/EtgMultiplayerProjectiles.cs:256`、`:298`|每次真实出生；含bank/trap归属捕获，不是每帧固定数|
|BehaviorSpeculator.Update→BossAssembly/Meduzi|`src/EtgMultiplayerBossAssembly.cs:66`、`:197`；`src/EtgMultiplayerMeduziBodyAnimation.cs:53`、`:65`|每启用AI每帧；两者重工作分别被IsClient或!hosting提前挡掉|
|DungeonDoorController.Update→BossAssemblyDoorPrefix|`src/EtgMultiplayerBossAssembly.cs:76`、`:213`|每启用门每帧；按已绑定Boss门和phase裁决，非客机独有入口|
|PickupMover.Update→CoinAttractPostfix|`src/EtgMultiplayerCoinAttract.cs:93`、`:142`|每启用拾取物每帧；有效会话、远端成员、已登记币才继续|
|AIBeamShooter.LateUpdate / BeholsterController.LateUpdate|`src/EtgMultiplayerMimicBeam.cs:128`|每启用实例每帧，另含Start/StopFiring事件；身体采集主要主机，不能统称客机负担|
|MineCartController.LateUpdate|`src/EtgMultiplayerMineCart.cs:207`、`:917`|每启用矿车每帧；座位/表现接管|
|PredatorGunController.Update|`src/EtgMultiplayerPredatorLockOn.cs:32`、`:49`|客机持枪控制器每帧找副本靶；没有该装备时不适用|
|PlayerController.LateUpdate / GlobalSparksDoer.DoRadialParticleBurst|`src/EtgMultiplayerPlayerBurnBurst.cs:46`、`:55`|前后设/清来源scope；实际径向爆点事件才进入捕获，不是每帧强发|
|SkyRocket.Update|`src/EtgMultiplayerRocketSync.cs:83`、`:114`；`src/EtgMultiplayerRockets.cs:14`|每启用火箭每帧；终态采集在客机提前返回，另有marker转译|
|MainMenuFoyerController.Update|`src/EtgMultiplayerMenu.cs:150`|启用主菜单每帧，不应解释同场战斗客机独有卡顿|
|tk2d动画ProcessEvents/WarpClipToLocalTime、AIActor/AudioAnimatorListener动画事件；AkSoundEngine.PostEvent|`src/EtgMultiplayerAuthoredAudioCapture.cs:132`、`:145`、`:383`、`:842`|逐动画事件/原声调用；全局枪声前缀和站点转译不能混成单个计数|
|观测专用Projectile/Animator/Sprite方法与camera回调|`src/EtgMultiplayerAllocHooks.cs:31`；`src/EtgMultiplayerAllocRecorder.cs:122`；`src/EtgMultiplayerMethodTimers.cs:48`|ALLOC_HOOKS/heavy显式开启才增加诊断钩子；按实例/帧/相机，不把观测开销当产品|

以上为直接逐帧目标与本轮候选相关出生/音频热目标，不声称列完所有事件型Harmony补丁；实际安装成功与调用数需本轮运行回执。

## S1 当前代码提出的候选与静态否证

按**影响面×可验证性**排序，而非估计的毫秒收益。优先级不是已观察热点。所有保留项均未达到“长帧→段→调用点”的实测归因。

|候选|代码依据|频次|能静态否掉吗|所需测量/当前判定|优先级|
|---|---|---|---|---|---|
|客机隔离本地敌人的重复全子树扫描|`src/EtgMultiplayerNativeEnemyQuarantine.cs:15`、`:25`；`src/EtgMultiplayerNativeEnemyObstacles.cs:35`|每具首4帧/0.5秒，分别GetComponentsInChildren获取Renderer/Blocker数组|不能；角色独有且分配调用真实，场景里数量与影响未知|长帧同frame的Suppress次数/耗时/净堆增量、隔离体数量，落在Late段；UNCOVERED(未采样)|P1：整层候选，调用点明确|
|敌弹出生组物化、pending排序及逐弹应用|`src/EtgMultiplayerProjectiles.cs:1277`、`:1288`、`:1335`、`:1354`|每客机帧；pending>1才排序，成功创建才物化；live逐弹应用|不能；不能从循环数量推断CPU/GC成本|同frame birthGroupCreate/commit指标、pending/live数量、TickRemoteProjectiles/CreateRemoteProjectileCore耗时与net/combat段；UNCOVERED|P1：弹幕覆盖广，已有计数可联查|
|敌人刚体随插值移动Reinitialize|`src/EtgMultiplayerMod.cs:4397`、`:4406`；`decompiled/SpeculativeRigidbody.cs:627`|每客机帧×移动或碰撞变化副本；原生还Register/UpdatePosition|“所有副本每帧无条件重建”已否；移动分支仍需测|replicaBodyResyncs/replicaReinitializes同帧与调用耗时；不能取消命中盒同步换帧率；UNCOVERED|P2：普通移动面广，分支明确|
|碎片pending每帧构造record；关闭trace仍先拼字符串|`src/EtgMultiplayerEnemyShardFx.cs:513`、`:537`、`:405`；`src/EtgMultiplayerEnemyDeathDrop.cs:626`|每pending每帧new；收包每record字符串先求值再入关闭的trace|没有pending时构造项可否；不能泛化为稳态每帧|pending长度、PendingToRecord次数、GC分配调用栈、death-drop/shard burst与长帧同frame；UNCOVERED|P2：分配点明确，但只在死亡/迟到条件|
|默认快速音频分支逐事件读环境变量及层级隔离检查|`src/EtgMultiplayerAuthoredAudioCapture.cs:848`、`:856`、`:910`|客机被替换原声事件每次；不是所有Wwise调用|不能；环境未设置时也不能据此断言每次分配字符串|同帧aaHookCalls/aaHookTicks和PostEvent自身耗时、分配调用栈；UNCOVERED|P3：限音频密集场景，现计数包含原声成本|
|Boss子部件每帧解析旧packet/材质；VFX池每帧修剪|`src/EtgMultiplayerBossChildren.cs:634`、`:647`；`src/EtgMultiplayerEnemyVfx.cs:439`、`:789`|客机每帧×有部件Boss/VFX池|不能；无该Boss/池则不成立|boss-presentation/ghosts段→TickBossChildren/PruneVfxPools计时与部件数；UNCOVERED|P3：内容条件较窄，不为可能更快提前缓存|
|普通复制弹又执行一遍原生Projectile.Update|`src/EtgMultiplayerProjectiles.cs:846`|理论每弹每帧|**静态否证**：已登记复制弹prefix返回false；具体子类覆写需另读，不能外推到全部组件|不是本轮优化对象；仍有物理/尾迹/Animator及prefix开销|排除该笼统说法|
|每个0x30快照都new NetworkProjectile|`src/EtgMultiplayerProjectiles.cs:1598`、`:1602`|每包每记录|**静态否证**：live/pending/prepared命中都复用previous，仅新id分配|不改现有state复用；出生分配仍另测|排除该笼统说法|
|每次给同值scale/Flip都必然重建网格|`src/EtgMultiplayerProjectiles.cs:2216`；`decompiled/tk2dBaseSprite.cs:186`、`:303`|每live弹每帧有setter调用|**静态否证同值部分**：scale在`:194`比较value；Flip转成scale。真实scale/翻转变化仍会更新|不能盲加第二层相等guard；正负scale中间值是否往返需逐样本另证|排除“同值无条件重建”|
|Boss/Meduzi行为捕获与HUD是客机专有重工作|`src/EtgMultiplayerBossAssembly.cs:200`；`src/EtgMultiplayerMeduziBodyAnimation.cs:70`；`src/EtgMultiplayerConsumablesHud.cs:88`|逐帧入口|**静态否证角色假设**：前两者客机提前返回，HUD两端共有|只排除客机独有解释，不说共享工作绝无性能成本|排除该角色归因|

**优化预登记：没有产品改法。** 当前不知道哪条是热点，不承诺百分比或目标分位数。量到热点后另开一票一个成因，先写改善指标、唯一变量和成功门槛，再做最小就地修改；不得通过减少弹幕、特效、同步频率、复制体更新或新增未经证明的缓存/池取得改善。

## S0-5 夹具与冻结测量合同

|现有工具|可提供内容|参数/局限|
|---|---|---|
|`tests/run_real_play_probe.ps1`|实际源码DLL加载、2–4端、场景、存档保护、独占输出|`ProductPath`、`GameDirectory`、`OutputDirectory`、`LaunchGame`、`UserAuthorizedLive`、既有存档保护参数；有多进程副作用，当前不执行|
|`tests/RealPlayProbe.cs`|逐帧wall/unscaled、gc0/1/2、used heap/capacity、loading|`frame-times.tsv`，仅真实开关生效并有数据才算采集；需要外部固定窗口筛选|
|`tests/RealPlayFramePhase.cs`|Update/Late/渲染提交/帧间空档时间和堆锚点|`ETGM_PHASE_TRACE=1`；必须核frame归属、stride和row limit；不能凭render+present拆出GPU/驱动责任|
|`tests/RealPlayFrameLedger.cs`|固定used-heap锚点、分桶残差与capacity旁列|`ETGM_PROBE_FRAME_LEDGER=1`；需核完整有效marks，跨锚点/乱序残差不算闭合，capacity增量不是实际分配字节|
|`tests/RealPlayMethodAllocSweep.cs` / `tests/RealPlayCoroAllocSweep.cs`|方法/协程净堆增量归因|分别`ETGM_PROBE_METHOD_ALLOC=1`/`ETGM_PROBE_CORO_ALLOC=1`；不是累计分配调用栈，不替代每帧账，也不直接用作验收帧率|
|`tests/analyze_probe_experience.ps1`|现有mean/p50/p95/p99/max、>50、>100汇总|不能直接把其整场非loading汇总当“跳过120帧、固定帧数”口径|
|`-ProjectileInstance`具名模式|如`chaingunner-chain-spin-live`主机攻击与客机产品弹观察|`ProjectileActors`、`ProjectilePerActorAttacks`、`ProjectileStaggerSeconds`、`ProjectileClientMove`仅live项有额外合同；逐场检查A生成、B只消费，不能拿本端AI替代|
|`-ProjectileCase`模式|固定弹类数量/波次/时长、轻帧表|`ProjectileCount`、`ProjectileSeconds`、`ProjectileFrameRate`、`ProjectileWaveMode`；显式`FrameTiming`只允许此模式，普通run/Instance传它在入口`:144`直接throw；Performance自动追加帧表argv（`:168`），不需要该switch|
|普通`-FloorProgression`/Boss具名夹具|实际房间/整段流程观察|场景更广但相机、内容与帧数控制更复杂；不是具名微场景A/B的可互换输入|

### 现有量具不能直接给出的证据

- **没有现成固定120/3000筛选**：`tests/RealPlayProbe.cs:411`帧时间是相邻Late起点差，`:424`记录当前loading；分析必须剔除跨loading边界并按预登记固定取帧，不能用整场汇总代替。
- **ledger只拆插件Update后到插件Late的区间**：`tests/RealPlayFrameLedger.cs:145`/`:146`取`allocMarkD`/`allocMarkLate`，`:174`父量是`bh-ah`。这不是整个Update→Late→render→下一帧的总账，渲染与其它阶段还需同frame相位锚点；有ledger文件不代表完整闭合。
- **负残差有漏判**：`:173`先对每段Clamp0，`:175`计算`residual=(bh-ah)-sumClamped`，`:176`只判断`residual>4096`。例如相邻增量+100/-100时父量0、正项和100、残差-100；负值不是已闭合。这里只是源码代数反例，不是本轮原生FAIL。
- **capacity列错位**：表头`:89`含`capL1`，但`:214`该位写参数`capLate`；调用`:186`传的是`:181`的`capAtLateFirst`，不是真正的`capL1`。表头与行均52列，不是“字段数量不齐”；不能凭该列证明Late末堆容量。
- **同帧时钟不够排序**：`:106`、`:110`、`:111`、`:112`、`:113`的U/R/Late时间取`Time.unscaledTime`，不是高分辨计时；`:163`要求严格`ts>prevT`，不能凭同帧相同时间重建内部先后。P0/P1虽用Stopwatch映射，不能补造其它锚点。
- **分配计数不足**：`GC.GetTotalMemory(false)`净堆变化、capacity台阶、method sweep都不是累计分配；GC回收会掩盖期间申请。定位到调用点后仍需实际分配栈/调用计数，不因三代GC可能是别名就猜总次数。

这些量具缺口记UNCOVERED；没有借机修改量具或产品，也没有新增“每段必须有gc0/1/2”的验收条件。独立核验与主线程复核分开，初审中“字段数量不齐/每段缺gc2”的说法已被本轮源码核对否掉，不纳入产品结论。

### 跑前固定，不在看见结果后挑帧

1. **计划采集场景**：当前155产品，`chaingunner-chain-spin-live`，同seed `892748981`。入口固定要求`ProjectileActors=2`、`ProjectilePerActorAttacks=10`、`ProjectileStaggerSeconds=2.2`、`ProjectileClientMove`、`ProjectileCount=20`（攻击次数，不是减少到20颗弹）、`ProjectileSeconds=90`、`ProjectileObservation=Performance`、`ProjectileInstanceArena`，见`tests/run_real_play_probe.ps1:388`。90秒是夹具固定观测时长，不是可任意变短的上限。计划相机room、两端960×540、目标60fps、正常伤害/特效，客机仅消费产品复制体且不自spawn原生AI仍待运行核实。
2. **计划分析窗口**：在上述完整采集内，每端按下述规则固定取3000有效帧。固定90秒不保证能取足；取不足3000帧或缺共同攻击/相机范围则标UNCOVERED，不缩帧数、延长旧窗或声称合同已经达成。使用`ProbeProfile=Performance`自动请求帧表，Instance不传显式`FrameTiming`。这些是未执行的配置预登记；构建、正常伤害存活及双端并发边界未解决前不启动。
3. **基线/候选**：同场景、相机、目标帧率、帧数、网络模式Direct与轻量探针。基线无内容削减或候选臂；诊断重型模式另跑并标ENV，不能把关诊断所得改善算产品修复。尚无候选变量，因此当前没有A/B修复比较。
4. **取样**：先排除loading及跨loading边界；每端窗口前120个有效帧不计，再按时间顺序取3000。使用全部保留帧，不仅Top20。提前结束、缺相机/内容证据、frame不连续分别标明，不能补帧。
5. **帧表**：mean为算术平均；p50/p95/p99用升序第`ceil(q*n)`个（1-based），max为最大；严格`>50ms`、`>100ms`计数。同表报告主/客与原始帧数/排除数/最终帧数。引擎墙钟与插件Update测量边界分列；不得把二者简单相减后的全部差额称GPU或ENV。
6. **堆账**：每frame保留used heap、capacity、gc0/1/2原值及相邻差；三代不相加，先确认当前Mono语义。段级只要求堆增量，不额外要求每段三代GC。所有有符号段增量、父块、子块、未覆盖残差同时出表；缺锚点与无法闭合写UNCOVERED，不能将负值截零后声称闭合。used/capacity/实际分配严格分开。
7. **归因**：长帧与段/调用点采用同一真实frame；要证明分配消失需当前运行调用计数或实际分配栈。仅堆台阶、集合Count、独立汇总窗口、源码new语句均不够。无原生采样时不写OBSERVED改善。
8. **行为回归**：弹幕数量/类型、可见VFX、材质/动画、伤害/碰撞、接包与出生/死亡/退休路径一致。测不到的边界照实留待实机；不强杀、不传送、不强开门、不禁正常伤害制造通过。

所选live入口仍只是**待准入的受控微场景**：`tests/RealPlayChainGunnerInstance.cs:3044`只在A生成两具原生演员，`:3067`在B读取产品remoteProjectiles，满足客机产品路径的静态形状；但`:3002`请求夹具血量、`:3013`准备期摆放玩家、`:3165`关闭原生选攻击并由真实脚本驱动。不能说它就是自然AI/正常难度对局，也不能用准备期传送或血量调整制造正常战斗验收。当前没有执行；后续须按用户边界确认微场景仅归因的适用范围，必要时改选正常房间，不凭名字中的live放行。该场景不覆盖隔离本地敌人扫描候选，P1隔离扫描仍需真实生成房间的独立基线。

输出预留 `build/issue695-s0-20261107-84ae775d/`，只归本票；**当前没有启动夹具，没有生成frame-times、heap-ledger或原生收据，目录不冒充已跑结果**。工具阻塞解除与合法实机窗口确认后须登记新的唯一运行目录，并沿既有存档保护参数执行；不得手写存档。

### 本轮帧表与归因等级

|角色|原生有效帧数|mean|p50|p95|p99|max|>50ms|>100ms|gc0/1/2|插件Update|
|---|---|---|---|---|---|---|---|---|---|---|
|主机|未采样|N/A|N/A|N/A|N/A|N/A|N/A|N/A|N/A|N/A|
|客机|未采样|N/A|N/A|N/A|N/A|N/A|N/A|N/A|N/A|N/A|

- `BLOCKED(build-entry)`：现役唯一编译工具与当前边界冲突，阻塞本轮真实源码候选。
- `UNCOVERED(no-current-run)`：没有当前主/客帧表、堆账、调用栈或可见行为对照，链条尚未从长帧出发。
- `INVALID(changed-content)`：禁用复制弹/渲染/动画/物理、减频或以本端AI冒充复制体的运行不能做产品优化证据；本轮未执行这些运行。
- ENV未排除：无OBS进程不等于无overlay、驱动等待、后台录制或焦点差异；没有归咎环境，也没有称环境已排除。
- 改后帧表与实测改善项：**不存在**。没有将预期改善冒充实测。

## 交付与清理

本票只提交本专题与PROJECT_STATUS的一行导航，不含游戏二进制、原生源码、原始游戏日志、存档或凭据。文档/清单验证与独立静态核验单列；PlanOnly、完整私有编译、原生A/B、修复回归均未运行。共享文件与他人票/分支不操作。

收尾保留Git分支/开放PR及票面这份最小诊断证据，删除自有worktree和TEMP的本票API草稿；不删除任何他人的build目录或local，不触碰正式插件/资源/配置/.codegraph。删除前核绝对路径、祖先/后代重解析点、工作树归属、活动进程与真实依赖；实际清理结果在票面补记，不提前声称已删。

下一步仍是原目标：解除现役构建阻塞，确认合法独占实机窗口，采当前同场景改前数据；按最长帧证据选一条成因建单点修复票，再同法复测。静态疑点不授权结构性重构。
