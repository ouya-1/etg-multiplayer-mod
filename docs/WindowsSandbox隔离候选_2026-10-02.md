# Windows Sandbox 隔离候选

## 当前证据

2026-10-02 只读查询 `Win32_OptionalFeature`：`Containers-DisposableClientVM` 的 InstallState=1，`Microsoft-Hyper-V-All` 为 2。未查询到 `SbieSvc` 服务。功能安装状态不证明虚拟化运行条件、沙盒启动或游戏兼容性。

当前 `tests/run_real_play_probe.ps1` 通过普通 `Start-Process` 启动副本，没有操作系统级正式目录隔离。原生 Analytics 的历史正式目录写入失败不能靠 managed 路径补丁或元数据静态解析消除。

## 配置准备

新增 `tests/prepare_windows_sandbox_candidate.py`，仅生成配置，不执行 `.wsb`，不修改启动安全门：

- 素材目录只读映射到 `C:\ProbeInputs`；空证据目录可写映射到 `C:\ProbeEvidence`。
- 路径必须严格位于项目 `build` 内，拒绝父级跳转、重解析点（包括悬空点）、嵌套映射、配置位于映射内、非空证据目录及覆盖已有配置。
- 使用 XML API 编码路径。关闭联网、剪贴板、音频输入、视频输入和打印机重定向；vGPU Enable，内存 8192 MB；没有 LogonCommand。
- 联网关闭的方案只面向沙盒内双端本地 UDP，不覆盖 Steam 或跨机器网络验收。
- 未检验素材是否为完整可运行游戏包。后续应从只读素材复制到客体内部磁盘执行，不能直接把只读映射当作运行工作目录。

测试：`tests/test_windows_sandbox_candidate.py`，9 tests OK；日志 `build/windows-sandbox-candidate-20261002-142041-422.log`。重解析点使用属性替身测试，并非真实恶意链接或操作系统安全边界测试。首次测试替身缺 st_mode 导致 ERROR，补齐后通过，不计为产品失败或通过证据。

启动安全门再次通过 17 checks / 3 mutations：`build/native-storage-launch-block-20261002-142041-560`，nativeUnityExecution=false。

## 尚未完成

### 14:36 PS7 客体预检准备

- 只读查询发现非本轮创建的 `WindowsSandboxServer.exe`（84644）、`WindowsSandboxRemoteSession.exe`（85580）和 `vmmemWindowsSandbox`（58504）。没有终止、控制或重启这些进程，也没有启动新沙盒。未核实其登录状态，不据此声称属于本轮测试或已可用。
- 新增 `tests/ProbeSandboxPreflight.ps1`，仅允许 WDAGUtilityAccount、固定客体脚本路径及固定 PS7 Home；宿主执行明确报 `PREFLIGHT_GUEST_CONTEXT_REQUIRED`。客体只记录系统、驱动器、指定宿主路径可见性及源码哈希，使用运行编号独占创建回执。不调用游戏、不写注册表、不清理进程；字段始终保留 nativeStorageIsolationVerified=false。上述环境检查只是误启动保护，不是不可伪造的客体身份证明。
- `tests/prepare_sandbox_preflight.py` 复制已验证 PS7 的 658 文件并核对源／目标哈希；预检素材不含游戏，唯一 LogonCommand 调用客体 PS7 和上述脚本。只生成文件，不执行 WSB。
- 查阅[微软 WSB 配置文档](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-configure-using-wsb-file)确认标签为 `vGPU`。旧生成器错误写为 `VGpu`，已修正并补大小写断言。`build/sandbox-stage-20261002-1430/candidate.wsb` 及 `build/sandbox-preflight-20261002-1438` 保留历史，不再用于后续启动，旧配置在新检查中明确 FAIL: schema case for vGPU。没有声称它们曾被 Windows 接受。
- 当前预检包：`build/sandbox-preflight-schema-20261002-143543-930`，runId=`456ca6f957a941fca5ae9450c23c7a9c`。`tests/test_sandbox_preflight.ps1` 通过 1341 checks，其中大部分是 658 文件各自路径及哈希检查，不代表 1341 项玩法覆盖；另有 XML／命令范围／源码解析／宿主拒绝检查。配置生成器 9 tests 通过。
- 无客体回执、无沙盒启动或游戏执行，预检包不是原生存储验收通过。后续仍需不影响现有用户会话的独立沙盒运行机会、启动时路径保护及客体实际结果，不能凭该包解除安全门。

### 14:30 双端素材包增量

- `tests/run_real_play_probe.ps1` 无 LaunchGame，产生 `build/real-play-20261002-142441-852`，COMPILE-ONLY NOT-LAUNCHED。夹具重编译通过，既有编译警告未作为失败或实机证据。
- 新工具 `tests/prepare_sandbox_runtime.py` 从原生文件白名单、EtG_Data、该次编译角色 core／两插件／隔离 patcher／角色配置及 Slot 输入构建物理副本。没有复制正式额外插件、正式插件配置、Steam 登录数据或整个宿主目录。AppID 原样复制，不修改其内容。
- 调用已有结构化元数据检查，两个角色副本分别使用 EtGProbe01／EtGProbe02，仅公司字段变化；产品名、GUID 保持。所有来源和目标记录哈希；复制期间源变化或目标损坏拒绝产生成功 manifest，失败目录保留调查，不覆盖重试。
- `build/sandbox-runtime-20261002-1428/runtime-candidate.json` 记录 463 文件；独立 PowerShell Get-FileHash 再验 463 项通过，两端 Mod 为 `286A5039A568BD215F27C2D9DAA8C6B1D5027284B5ADD284EE45C501A4558B82`。没有产品改动。
- `build/sandbox-stage-20261002-1430/candidate.wsb` 只映射上述素材包和同级空 evidence 目录，无自动执行命令；未打开此配置。
- 打包器 6 tests OK，覆盖副本独立、源文件保留、产品不一致、复制损坏、源变化、已有及嵌套输出拒绝。打包测试中的元数据解析使用替身；另跑实际元数据 9 tests 和配置 9 tests，均通过。真实打包使用 UnityPy 实际解析，非替身。

本增量仅准备静态运行素材，不包含已经验证的客体内启动器、PowerShell 7 工具包或游戏运行依赖验收。原生启动入口仍阻断，不能在宿主直接执行副本来补做验证。

配置生成与启动之间仍有路径被替换的时间窗口，不能凭生成时校验解除启动阻断。后续须核验完整运行包、启动时映射身份、客体内正式路径不可达、各角色独立存储与注册表、证据归属及原生最早期写入。不得映射宿主正式存档、用户配置或整个游戏根目录，也不得关闭用户已登录沙盒来占用会话。

已生成静态素材候选，但尚未完成正式验收所需的隔离启动链，也未启动任何沙盒／Unity。无新增 FPS、帧时间、卡顿、连接或稳定性数据；沙盒性能条件必须单列，不能混入旧宿主原生 ABBA 基线。产品未改，完整目标及全部实机验收保持开放。

### 2026-10-02 CLI 独立实例实测

- 本机包 `MicrosoftWindows.WindowsSandbox_0.8.107.0_x64__cw5n1h2txyewy`，CLI 支持 `start --id --config`、`list --raw`。存在实例管理参数不等于支持并行实例。
- 仅用 Mono.Cecil 读取已安装 `wsb.dll` 和 `SandboxCommon.dll`：`StartHandler` 调用 `RecipeManager.LoadUserRecipe(System.String)`，最终通过 `XmlReader`／`XmlSerializer` 解析配置文本；不是配置路径或 JSON。没有加载执行这些被检查程序集。
- 重跑 `tests/test_sandbox_preflight.ps1 -Package build/sandbox-preflight-schema-20261002-143543-930`，1341 checks／0 failures。该包仅 PS7 和观察脚本，两个限定映射、断网、禁用剪贴板，无游戏或 Steam。
- 将包内 `preflight.wsb` 完整文本传入 `wsb.exe start --id 456ca6f9-57a9-41fc-a5ae-9450c23c7a9c --config $config --raw`。实际退出码 1，输出：`应用程序无法多次运行 (0x800401F6 (CO_E_APPSINGLEUSE))`。
- 尝试前后 `wsb.exe list --raw` 都仅返回 `50afdec6-394e-4d10-9948-bf699d8e19e5`。包的 `evidence` 目录仍为空。未创建候选 ID，没有客体 PS7 执行或存储隔离回执。没有对既有 ID 调用 exec、connect、share 或 stop，也不推断其登录状态。

结论：本机当前的第二沙盒启动已实测被单实例限制拒绝。不能通过重试配置或关闭既有用户会话绕过；需要独立可用的隔离运行环境，才能推进客体预检及之后的游戏验收。这不是游戏失败、隔离通过或性能结果，不解除原生存储启动门，也不减少三项通行修复及完整 GOAL 的范围。

### 14:59 现有会话只读预检

上述独立实例失败仍成立。本轮仅在既有会话执行隔离目录内的观察脚本，不把共享会话替代独立游戏运行环境。

- `prepare_sandbox_preflight.py`、`ProbeSandboxPreflight.ps1` 和对应测试改为每轮 `C:\EtgmPreflight\<runId>\inputs`／`evidence`，解释器仍必须为该轮 inputs 下的 PS7，且用户必须为 WDAGUtilityAccount。执行命令增加 `-WindowStyle Hidden`。没有游戏执行命令。
- 新包 `build/sandbox-preflight-unique-20261002-1500`，runId `5bfc0bcab6584d33a62f2e41915ac757`，658 个 PS7 文件。运行前 1341 项检查通过，主要是逐文件路径与哈希检查，不是 1341 项玩法测试。旧固定目录的包不满足新预检脚本约定，保留历史记录，不用于本次执行。
- `wsb list --raw` 重新确认现有 ID `50afdec6-394e-4d10-9948-bf699d8e19e5`。通过 `wsb share` 仅将新包 inputs 只读映射、evidence 可写映射到该 runId 的唯一客体目录，均退出 0。没有替换现有映射、映射正式存档或整个游戏根目录。两个新增映射保留，没有执行清理或停止会话。
- `wsb exec --id ... --run-as ExistingLogin --command <包内 LogonCommand> --raw` 返回 `ExitCode: 0`。本轮没有调用 start／connect／stop，没有操作 Steam。包内 WSB 网络与剪贴板配置没有应用到现有会话，不能声称该会话断网或剪贴板禁用。
- 真实回执 `evidence/5bfc0bcab6584d33a62f2e41915ac757-preflight.json`：UTC `2026-10-02T06:58:02.2366052Z`，WDAGUtilityAccount，机器 `3052B1A2-ABF1-4`，Microsoft Virtual Machine，OS build 26100，PS7 7.6.5。脚本 SHA256 `ADB5DD297A672DFF30228AC83D9BD589699B59736721D0334FD801C332120286`，PSHOME 为本轮唯一 inputs 下的 pwsh。所查询的宿主正式存档绝对路径和游戏绝对路径均不可见。
- `tests/test_sandbox_preflight.ps1 -Package build/sandbox-preflight-unique-20261002-1500 -GuestReceipt`：1349 checks／0 failures，包括七项内存回执变异拒绝：错误 runId、脚本哈希、PSHOME、两个宿主路径可见、虚称隔离完成，以及用字符串冒充布尔值。校验的是包与回执一致性，不是安全身份认证或不可伪造证明。回执模式仍重验工具文件，宿主执行仍明确拒绝。
- `tests/test_probe_native_storage_block.ps1`：17 checks／0 failures、三项变异拒绝，证据 `build/native-storage-launch-block-20261002-145902-496`。启动安全门未改。

局限：两个原路径不可见不证明别名、UNC 或其他既有共享也不可达；未枚举和证明全部既有映射边界，没有客体原生 Analytics／PlayerPrefs 首次写入或角色隔离证据，也没有运行 Unity。后续游戏执行前仍需解决完整隔离运行条件，不能凭本回执跳过安全门。本轮无新增 FPS、帧时间、卡顿、网络连接或稳定性采样；数据缺失不能记为零或流畅。产品构建未变，完整目标未完成。

### 15:02 映射观察增量

- CLI 帮助没有会话完整配置／映射查询命令。扩展 `ProbeSandboxPreflight.ps1`：仅读取 `C:\` 与客体桌面的直接子项名称、属性、链接类型／目标，以及 `Get-SmbMapping`。不递归、不读取目录中的文件内容；每个查询分别记录 succeeded、entries、error，失败不转换成“没有映射”。始终记录 `mappingSurveyComplete=false`。
- 新包 `build/sandbox-mapping-survey-20261002-1502`，runId `c8b2f237221a4828b2350badf226e02a`；运行前 1345 checks 通过。仅为该 runId 增加 inputs 只读和 evidence 可写映射，仍在同一既有会话执行包内隐藏窗口的 PS7 命令，`ExitCode: 0`。映射保留，未运行游戏或操作用户进程。
- 回执 UTC `2026-10-02T07:01:52.0515080Z`，脚本 SHA256 `763A14BBFEAD0E9985025C5DF593E1CA914BEC51DE0FBF1390D8A5AFB3A05520`。两次目录查询成功；根目录可见既有 `C:\EtgmInput`、`C:\EtgmOutput`、`C:\EtgmPair`、`C:\EtgmRelay`，属性仅显示 Directory，无 LinkType／Target。SMB 查询成功但 entries 为空。两个指定宿主原路径仍不可见。
- 只读查看项目的 `native/steamnet_bridge/tools/prepare_sandbox480.py`，旧配置生成器确实使用 EtgmInput／EtgmOutput 映射名称。这只是来源线索，不证明当前目录必然由该配置创建，也不能证明未添加其他映射。该旧工具含 PS5.1 启动命令，本轮没有执行它、没有修改 AppID 或启动旧桥接测试。
- 当前回执校验 1355 checks／0 failures，包含九项内存回执变异拒绝；新增拒绝虚称或缺失 `mappingSurveyComplete`。旧 14:59 回执没有该新增字段，只保留为历史证据，不满足扩展后的回执要求。检查数量主要来自 PS7 文件核验，不是玩法或安全断言数量。

结果：常规目录属性和空 SMB 列表不能用于证明沙盒映射为空。完整映射来源、权限及别名仍需权威配置或其他完整证据，未因此解除原生启动门。本轮没有原生游戏、帧时间、卡顿、联网稳定性或双端胜利证据；产品保持 14:54 冻结版本，完整目标仍进行中。

### 18:50 原生目录句柄反例

本轮重新确认只有既有沙盒 ID `50afdec6-394e-4d10-9948-bf699d8e19e5`，未创建、关闭或重启会话。宿主当前令牌不在管理员角色，Hyper-V CIM 查询返回“目标命名空间不存在。”；`hcsdiag list -raw` 退出 1 且无清单，不能把这次空输出解读为零实例，也未据此请求提权。现有 CLI 没有提供完整映射查询。

- 新增 `tests/ProbeSandboxPathObservation.cs`，使用零访问权限、OPEN_EXISTING、目录句柄语义打开指定路径，调用 `GetFinalPathNameByHandleW` 的 NT 卷名模式。只查询元数据，句柄由 SafeFileHandle 释放，不创建被观察路径、不读取文件内容。每项保留输入路径、成功值、NT 路径、原生错误码和失败阶段，不将查询失败伪装成不存在映射。
- 打包器同时复制、核验该 C# 源码；客体仍要求本轮固定 PS7 路径和 WDAGUtilityAccount，输出始终为 `mappingSurveyComplete=false`、`nativeStorageIsolationVerified=false`、`launchGateChanged=false`、`nativeUnityExecution=false`。这些字段和环境守卫不是安全认证。
- 包 `build/sandbox-native-path-20261002-1847`，runId `fcdad90b22f749ed95baa435fa4e442c`，658 个 PS7 文件。首次误用默认旧 Python，报 `AttributeError: 'WindowsPath' object has no attribute 'is_relative_to'`，在输出创建前失败；明确改用已安装 `py -3.13` 后成功，没有降低路径检查。启动前包检查 1349 项通过。
- 仅新增本轮唯一 inputs 只读映射和 evidence 可写映射；`wsb exec --run-as ExistingLogin` 执行包内隐藏 PS7 命令，返回 `ExitCode: 0`。未应用包内网络配置到既有会话，不能声称该会话断网。新增映射保留，未操作 Steam 或游戏。
- 真实回执 `build/sandbox-native-path-20261002-1847/evidence/fcdad90b22f749ed95baa435fa4e442c-preflight.json`，UTC `2026-10-02T10:47:35.6627459Z`，客体 `3052B1A2-ABF1-4`，PS7 `7.6.5`。脚本 SHA256 `256D756A94BA084B72F4E103406E1CFA272637242910E340E0CE2EAA57E7B389`，观察器 `4804CA04E06758E2B8061029A4F79F10A5AADA17CB8C9F7EAEF39A90C1071C11`。

观察结果：Windows、WDAGUtilityAccount、LocalLow、四个既有 Etgm 目录，以及本轮两个已知共享目录，九项均成功返回 `\Device\HarddiskVolume2\...`。两个指定宿主原始路径查询失败，均为 open 阶段、Win32 错误 3。常规属性仍为 Directory，SMB 列表仍为空。**已知共享也呈现本地卷 NT 路径，因此该方法不能识别共享后端，更不能证明 LocalLow 没有别名映射。** 这是一项反证，不是隔离通过。

验证与修复：

- `tests/test_sandbox_path_observation.ps1`：106 项通过，覆盖目录／文件元数据、缺失路径保留错误且不创建、100 次重复查询、源码哈希未变。日志 `build/sandbox-native-path-20261002-1847/local-path-tests.log`；不是性能基准或句柄泄漏压力证明。
- 首次回执校验失败 `FAIL: reject native path mutation path`。原因是路径、布尔类型检查与整数类型的 `-and` 未显式分组；补括号后拒绝路径及字符串布尔变异，并新增失败观察负控。未更改真实客体回执。诊断脚本曾因动态执行缺少 PSScriptRoot 而失败，补明确目录后定位问题；仅内存诊断，不重写预检包。
- 最终 `tests/test_sandbox_preflight.ps1 -Package build/sandbox-native-path-20261002-1847 -GuestReceipt`：1383 项／0 失败，包含 22 项回执变异拒绝，日志 `receipt-verification.log`。大部分检查仍是 PS7 文件路径和哈希，不能解释为安全／玩法覆盖数量；人工构造的负控只验证校验器一致性。
- 启动阻断：`build/native-storage-launch-block-20261002-184733-286`，17 项／三项变异拒绝通过。无 Unity 执行。结束查询 EtG 进程数为 0；一次组合查询因 Get-Process 未找到 EtG 返回退出 1，随后显式空数组计数确认，不属于本地测试失败或游戏崩溃。

体验分析：本轮包括旧 Python 打包失败、回执负控失败及修复后测试，均没有游戏加载、进层、战斗、网络连接、帧时间、FPS、GC 或稳定性采样；这些指标是缺失，不是零或流畅。客体预检命令成功不证明游戏在沙盒中的兼容性或性能。下一步需要独立可用隔离环境及启动时完整边界证据，不能继续以这些目录元数据推断安全；在此期间产品侧仍有真实踩板请求等未完成代码工作。

本轮未修改产品源码或部署。协议 90 构建和冻结 DLL 均为 `7CF988896BEE15045D6949AA034B6C4F0E23CB7D7854FAB313535C5C7F0C9C2D`，18:36 冻结的 247 项源／快照差异 0；正式 DLL 仍为 `0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05`。本次预检脚本不在该产品冻结清单内。原生存储隔离、双向踩板、全部具名显示、强化采样与 ABBA、五层双端胜利及结算验收均未因此完成。
