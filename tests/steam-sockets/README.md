# Sockets 迁移测试夹具与操作手册

日期：2026-09-27。对应 [迁移主方案](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets迁移实施方案_2026-09-27.md>) 第 14 章。

## 1. 交付状态与边界

**已经实现并可运行（截至 2026-09-28）：Adapter 产品套件 **59 项**（A01–A63，`-Mode Adapter`，编译 8 个 Unity-free 产品源）、夹具自测 14 项、候选契约 16 项（⚠️ 无产品工厂，实测 16 项**全部** `BLOCKED`，见 §4.1）、native 加载器检查 10 项（`-Mode Native`，加载构建脚本产出的 bridge DLL）、R02 产品准入入口套件 4 项（`tests/test_steam_admission.ps1`）、T01/T02 产品绑定控制流套件 6 项（`tests/test_steam_binding.ps1`）、C# 5 编译运行器、超时保护、输入快照、JSON/CSV 报告，以及运行器的失败/阻塞/超时负对照。**

**当前状态（截至 2026-09-28）**：产品 Sockets adapter 已实现，并由 `-Mode Adapter` 的 59 项用例覆盖（审查 R01–R09、方案 P2.4/P2.5/P3/P4 的修复都落在这些用例里）；bridge DLL 与托管加载层由 `-Mode Native` 覆盖（加载、stamp、架构、导出、ABI/DTO 对照与拒绝路径），原生 POC 的 N04–N13 已在真 Steam 运行时上执行（见 §7）。源码并不是「仍是 Legacy」：新后端是**显式选择**（`-etgm-steam-backend sockets`），默认后端只有在运行时门槛达成后才切换 —— 这就是默认 `Candidate` 仍返回 16 项 `BLOCKED` 的原因（该模式没有产品工厂，见 §4.1），不是迁移未完成。真实 Steam 双账号联机与完整玩法/元数据矩阵仍需真机环境（见 §8）。本文档本身不启动 Steam 或游戏，也不修改 DLL、存档或网络配置。

两种模式不能混淆：

| 模式 | 实际执行对象 | 成功说明什么 |
| --- | --- | --- |
| Fixture | `FakeNativeBridge`、时钟、故障注入、内存账本 | 测试设施按约定工作，不证明产品正确 |
| Candidate | 通过 `ICandidateFactory` 注入的真实产品 adapter/scheduler | 只证明实际执行的 managed 契约，不证明 native ABI/SDR/玩法 |
| Runner Controls | 故意抛异常、不支持、卡住的 factory | runner 不把失败/缺实现/挂死当成功 |
| Native | 构建出的 `etgm_steamnet_bridge.dll` 与产品的托管加载器（`-Mode Native`） | 只证明加载、stamp、架构、导出、ABI/DTO 对照与拒绝路径；不含 Steam runtime、SDR、真实 P2P |
| Real P2P | 真实多账号、真实四端 | 必须另取证，不能由 fake 或 Native 模式替代 |

所有报告 `productVerified=false` 是刻意的：即便 16 项 managed 契约未来全部通过，也不能单凭这套报告宣称整个迁移完成。

## 2. 文件清单

| 文件 | 用途 |
| --- | --- |
| [Contracts.cs](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/steam-sockets/Contracts.cs>) | 独立测试 DTO、INativeBridge、IMigrationDriver、factory、手动时钟 |
| [FakeNativeBridge.cs](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/steam-sockets/FakeNativeBridge.cs>) | 可控连接事件、句柄复用、消息 lease、poll group、发送结果脚本 |
| [FixtureTests.cs](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/steam-sockets/FixtureTests.cs>) | F01-F14，可立即执行 |
| [CandidateTests.cs](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/steam-sockets/CandidateTests.cs>) | C01-C16，接入产品后执行同一套断言 |
| [TestSupport.cs](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/steam-sockets/TestSupport.cs>) | 断言、case runner、结构化结果 |
| [NativeTests.cs](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/steam-sockets/NativeTests.cs>) | N01-N10，加载真实 bridge DLL；只在 `-Mode Native` 编译（引用产品绑定类型） |
| [ProductCandidateFactory.cs.example](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/steam-sockets/ProductCandidateFactory.cs.example>) | 未接入模板，默认不编译，禁止假装产品实现 |
| [RunnerControlCandidates.cs](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/steam-sockets/controls/RunnerControlCandidates.cs>) | 负对照，故意失败/阻塞/卡住，不是参考产品后端 |
| [test_steam_sockets.ps1](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/test_steam_sockets.ps1>) | 主要入口 |
| [test_steam_sockets_runner.ps1](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/tests/test_steam_sockets_runner.ps1>) | 一次检查五种运行器结果 |

无 NuGet 依赖，使用当前 Windows 的 .NET Framework 编译器，`-langversion:5`。不引入 NUnit/xUnit，也不借机升级 Mod 框架。

## 3. 现在怎么运行

### 3.1 先检查测试设施

在 Windows PowerShell 5.1 中运行；不使用 `pwsh`：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_steam_sockets.ps1" -Mode Fixture
```

预期：`PASS F01` 到 `PASS F14`，汇总 `pass=14 fail=0 blocked=0 productVerified=false`，`STEAM_SOCKETS_EXIT 0`。

`ExecutionPolicy Bypass` 仅作用于该子进程，不修改用户全局执行策略。

只重跑收包故障注入设施：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_steam_sockets.ps1" -Mode Fixture -Case F07
```

### 3.2 确认缺少产品实现不会误报通过

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_steam_sockets.ps1" -Mode Candidate
```

当前预期：C01-C16 全部 `BLOCKED`，原因是 candidate factory 未接入，退出码 2。将来即使新增了文件，runner 也不会自动扫描并假定它就是候选；必须显式提供候选输入。

### 3.3 检查运行器本身

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_steam_sockets_runner.ps1"
```

预期五项均 `PASS runner-control`：

1. 夹具模式退出 0。
2. 缺少产品退出 2。
3. 故意异常退出 1。
4. 明确未支持的 driver 退出 2。
5. 故意挂死的测试在 1 秒后被终止，退出 3。

负对照子报告出现 `FAIL` 是预期输入，父报告应验证它确实失败。超时只终止本 runner 启动的测试进程，不杀游戏或 Steam。

### 3.4 结果在哪里

每次产生独立目录，路径由 `STEAM_SOCKETS_EVIDENCE` 输出，位于：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\next-round\steam-sockets-<time>-<random>\
```

| 产物 | 说明 |
| --- | --- |
| `runner.json` | runner 状态、退出码、超时、说明；编译失败/超时也生成 |
| `results.json` | 每个实际选择用例的 PASS/FAIL/BLOCKED、断言错误及耗时 |
| `cases.csv` | 便于比较用例结果 |
| `inputs.csv` | 本次真正编译输入、候选引用、编译器和 runner 的 SHA256 |
| `000-*.cs` 等 | 编译的源文件快照，不受随后并行改动影响 |
| `compile.log`、`run.log`、`stderr.log` | 诊断输出 |
| `SteamSocketsTests.exe` | 本次测试程序，不是游戏 Mod DLL |

超时/编译失败可能没有 `results.json`，此时以 `runner.json` 的 ERROR 为准，不得沿用上次结果。runner 不覆盖旧输出，也不读取已部署 Mod DLL 来判断当前源码能不能测。

源码在快照复制期间发生变化会明确报错，请重新运行本次测试，不需要冻结其他会话或同步整个项目。

退出码：0=选定范围通过；1=断言/候选异常失败；2=未接入/未支持/无匹配 case；3=编译、运行器或超时错误。外层工具可能只显示通用非零状态，应查看 `runner.json.exitCode`。

### 3.5 Native 模式（bridge 加载器）

这条命令真正加载构建脚本产出的 bridge DLL，并对照产品托管绑定声明的 ABI/DTO：

```powershell
$project = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
$bridge = "$project\native\steamnet_bridge\build\x64\Release\etgm_steamnet_bridge.dll"
& "$project\tests\test_steam_sockets.ps1" -Mode Native -BridgePath $bridge -CandidateSources @(
    "$project\src\EtgMultiplayerTransport.cs",
    "$project\src\EtgMultiplayerSteamSocketsNative.cs"
)
```

预期：`PASS N01` 到 `PASS N10`，汇总 `pass=10 fail=0 blocked=0 productVerified=false`，`STEAM_SOCKETS_EXIT 0`。单跑一项用 `-Case N09`。

覆盖范围：N01 真实加载 + 22 个导出 + 29 个 DTO + ABI/字段偏移对照；N02–N06 拒绝缺 stamp、受信根之外、stamp 与文件不符、stamp 不完整、stamp ABI 不符；N07 是 x64 但没有 bridge 导出的模块；N08 不是 PE 文件；N09 Dispose 真卸载并可重新绑定；N10 进程内没有 Steam runtime 时 `ProbeCapabilities` 明确失败而不是假装成功（读数 `nativeResult=-3`、`failureStage=2`）。

两条硬约束：

- 测试宿主必须是 x64：runner 已固定 `-platform:x64`。产品的架构自检读 PE machine，而 AnyCPU 的 exe 在 PE 头里写的是 `0x14c`（IL），会被（正确地）判成 x86 宿主并拒绝加载。
- `-Mode Native` 必须显式给出 `-BridgePath` 与 `-CandidateSources`，缺任一项直接 throw；不猜路径、不自动扫描 `build/`。

这一模式不启动 Steam、不进入游戏进程、不建立连接，只证明「加载 + 契约对照 + 拒绝路径」，因此报告仍然写 `productVerified=false`。

## 4. 新后端写完后怎么接入

### 4.1 不是把 template 改成 `return new Fake...`

新增真正的 `ProductCandidateFactory.cs`，实现 `ICandidateFactory`。factory 创建**产品**的 `SteamSocketsTransport` 及必要 scheduler，把环境中的三个外部依赖注入：

```text
environment.Native      -> 产品 native bridge interface 的测试实现
environment.Clock      -> 产品单调时钟
environment.IsAllowed  -> 产品连接准入回调的可控外部输入
```

如果产品采用不同的接口命名，写一层只做 DTO/枚举转换的 forwarding adapter。该层不能自行：

- 合成 Connected、维护另一份连接状态机或吞掉旧事件。
- 复制消息后立即假装 Release，或者把 Release 计数硬编码为期望值。
- 实现一份测试专用 outbox，使产品本来的背压问题不可见。
- 返回 `true` 代替调用产品授权入口。
- 在 `Dispose` 里替产品额外清理遗漏资源，隐藏产品泄漏。

`IMigrationDriver` 的作用是暴露产品入口和只读观测点：

| Driver 成员 | 连接到什么 |
| --- | --- |
| `Listen/Connect` | 产品 BeginListen/BeginConnect 及必要当前操作上下文 |
| `PumpEvents` | 产品事件消费；不是 fixture 帮产品完成连接 |
| `CurrentPeer/ConnectedNotifications` | 产品当前 peer、实际完成回调订阅计数 |
| `TokenForPeer/PeerForToken` | 产品连接映射只读查询；原生 handle 不当业务 id |
| `Receive` | 产品真实 adapter 收包入口 |
| `Send` | 产品真实发送入口；lane/Delivery 只作契约 DTO 转换 |
| `QueueReliable/FlushPending/PendingCount` | 产品既有或新增 outbox/scheduler |
| `Leave` | 产品真实退出停发路径，包括已排队消息 |
| `Dispose/ClosePeer` | 产品真实关闭路径，不做额外测试补救 |

测试需要的只读观测可通过同程序集 `internal` 测试入口或事件订阅取得。不要为了过测试把私有状态复制成另一份不受产品控制的模拟状态。

### 4.2 未实现的能力怎么办

例如 adapter 已完成，但 scheduler 尚未改造，则 QueueReliable/FlushPending/PendingCount 明确 `throw new NotSupportedException("product scheduler not integrated")`。

这样 C12/C13/C15 显示 `BLOCKED`，其他能执行的测试仍可暴露失败。不得用空方法或硬编码返回 0 让它们通过。真正的产品异常不能滥用 NotSupportedException 掩饰成“还没接入”。

工厂模板就是明确抛出 NotSupportedException 的待接入标记，不是可运行的参考后端。默认 runner 不编译 `.cs.example`。

### 4.3 接入后的命令形状

以下是**将来创建候选文件后的命令示例**，其中新增产品文件当前不存在，不要将其当成本次已经跑过：

```powershell
$project = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
$candidate = @(
    "$project\src\EtgMultiplayerTransport.cs",
    "$project\src\EtgMultiplayerSteamSocketsTransport.cs",
    "$project\tests\steam-sockets\ProductCandidateFactory.cs"
)
& "$project\tests\test_steam_sockets.ps1" -Mode Candidate -CandidateSources $candidate
```

还要列入候选真实依赖，例如新策略表、native abstraction 和 scheduler 文件。纯托管契约测试不要加载真实 native DLL。需要外部托管程序集时使用 `-References`，runner 会快照并记录 hash。

源码可以经产品正式的测试编译开关暴露 Unity 无关的类；不要无声 regex 改写业务方法，也不要从旧版本复制出一份固定“产品”。如果 adapter 仍嵌在巨大的 plugin partial 中，应先按迁移方案把无 Unity 的传输职责隔离，再接入测试。

只跑背压：

```powershell
& "$project\tests\test_steam_sockets.ps1" -Mode Candidate -CandidateSources $candidate -Case C12
```

只跑副本释放异常：`-Case C08`。超时默认 30 秒，`-TimeoutSeconds` 控制测试子进程上限，取值 1-600；虚拟时钟不受真实等待影响。

## 5. 故障具体怎么注入

下面的代码使用已创建的测试环境 `e`、真实产品 driver `d`，属于当前 C# 夹具 API，不是虚构的 SDK 函数。

### 5.1 Connected 晚到/重复/旧代次

```csharp
int peer = d.Connect(FixtureEnvironment.Host, 7, 1);
long token = d.TokenForPeer(peer);
// At this point, d.IsConnected(peer) must be false.
e.Native.QueueState(token, NetState.FindingRoute, true);
d.PumpEvents();
e.Clock.Advance(0.5);
e.Native.QueueState(token, NetState.Connected, true);
d.PumpEvents();
e.Native.QueueState(token, NetState.Connected, false);
d.PumpEvents();
```

`updateCurrent=true` 修改 fake SDK 当前状态并排事件；`false` 只排历史通知，用于模拟 callback 快照与当前查询不同。

复用 raw handle：关闭 old token，保存其 RawHandle，赋给 `e.Native.NextRawHandle`，再创建新连接。旧 callback 仍携带 old token；C04 检查新连接没有被错误关闭。**这不验证真实 bridge 的入站 userdata 竞态，后者仍属于 Native POC。**

### 5.2 批量中途异常与释放

```csharp
long first = e.Native.QueueMessage(token, FixtureTests.Bytes(80), 0, 80);
long middle = e.Native.QueueMessage(token, FixtureTests.Bytes(80), 0, 80);
long last = e.Native.QueueMessage(token, FixtureTests.Bytes(80), 0, 80);
e.Native.ThrowOnCopy.Add(middle);
```

随后从产品 `Receive` 读取。断言必须同时检查：

- `CopyFaultsTriggered==1`，证明确实走到了故障点，不是产品完全没读取。
- `OutstandingMessages==0`。
- `ReleaseCalls==DequeuedMessages`，只对真正取出并拥有的消息计账。
- `DoubleReleaseAttempts==0`。

Header 异常改用 `ThrowOnHeader.Add(middle)`。Release 会把 fake native 原始 buffer 填成 `0xDD`，C10 据此检测别名/释放后使用。Fake 的 SendCopy 模拟同步复制，不测试 Valve 的真实 free callback。

### 5.3 背压与慢 peer

```csharp
e.Native.ScriptSend(token, SendStatus.WouldBlock, SendStatus.Sent);
d.QueueReliable(peer, 3, FixtureTests.Bytes(80));
d.FlushPending(1);
Assert.Equal(1, d.PendingCount(peer), "must retain the unsent item");
e.Clock.Advance(0.05);
d.FlushPending(1);
Assert.Equal(0, d.PendingCount(peer), "advance only after SDK acceptance");
```

Fake 默认其后返回 Sent，因此需要持续阻塞时显式注入足够多的 WouldBlock。C15 同时建立两个入站 peer，令 A 阻塞、B 可发，并检查一次有限尝试中 B 仍能前进。

### 5.4 包长、lane、时钟

- `QueueMessage(token, bytes, lane, declaredSize)` 可让 metadata 长度与实际 payload 不一致。
- C09 当前覆盖 0B、4B、1201B、非法 lane，**不覆盖坏 world envelope**。
- F/C 中的 `FixtureTests.Bytes` 是原始传输 payload，不是已编码的游戏消息；测的是 parser 之前的 adapter。若产品将完整协议解析放进 adapter，应使用当前产品 serializer 构造等价有效包，而不是放宽 parser。
- `ManualClock.Advance` 只推进虚拟时间，不会自动替产品执行 tick；每次推进后显式调用相应 Pump/Flush。
- 不靠 Thread.Sleep 等待产品回调；唯一有意 Sleep 是运行器挂死负对照。

## 6. 与原 28 项验收的对应关系

**⚠️ 本表已过时（写作于 2026-09-27，当时 C 套件尚未接入）**：当前逐项覆盖状态以 `docs/SteamNetworkingSockets迁移进度_2026-09-27.md` 的「T01–T28 离线覆盖追踪审计」章为准（2026-09-28 口径：21/28 有离线证据，7 项留有缺口，T09 结构性不适用）。C01–C16 至今**没有产品工厂**（`-Mode Candidate` 实测 16 项全部 `BLOCKED`，run=`build/next-round/steam-sockets-20260928-171222-280-5addd438`），不能当作证据；下表只保留当初的设计意图。

下表是覆盖边界，不是通过记录。C 用例只有实际接入候选后才有产品结果。

| 原验收 | 已写候选用例 | 仍需补的证明 |
| --- | --- | --- |
| T01 | C01 | Bridge 不发 HELLO、不推进 SessionHandshake/Playing 的业务断言 |
| T02 | C02 | admissionAttemptId/manualPeer 业务绑定只发生一次 |
| T03 | C03 | 真实 bridge callback 事件来源 |
| T04 | C04 | native userdata/原生 handle 复用竞态 |
| T05 | 无 | 入站尚未设置 userdata 时的原生事件处理 |
| T06 | C06，部分 | 实际 Lobby、host、踢人、重复 peer、容量上限 |
| T07 | C05 | 四端真实掉线与恢复 |
| T08 | C16，部分 | metadata 不可加入、所有初始化失败点 |
| T09 | C07/C08 | native bridge 本身异常/所有权测试 |
| T10 | C09，部分 | world envelope、完整包结构、物理预算 |
| T11 | C10 | 后续池化启用时的不同 buffer 生命周期 |
| T12 | 部分在 C09/C10 | Empty/Rejected/Fatal 全路径和原 PumpReceive |
| T13 | 无；F13 只测 fake 事件上限 | 产品垃圾流限额与公平性 |
| T14 | C10 | 帧级预算下的完整 staging 行为 |
| T15 | C11，部分 | native SendMessages 逐条负结果、释放恰好一次 |
| T16 | C11，部分 | 真实 SDK flag 映射、禁止 Reliable+NoDelay |
| T17 | C12 | 实际 Goop cursor、预算 reservation |
| T18 | C15 | 持续多帧/真实带宽/接收端信用 |
| T19 | 无 | deferred 满时可靠业务不静默丢失 |
| T20 | C13 | 原生保存退出/菜单/全部业务上行路径 |
| T21 | 无 | 重连及旧楼层 baseline/状态队列 |
| T22 | 无 | 新 metadata parser 与所有加入入口 |
| T23 | 无 | 实际 opcode registry 与 dispatcher 全覆盖 |
| T24 | 无 | 应用 ACK 丢失与事务幂等/结算 |
| T25 | 无 | 真实 SDK lane 顺序与跨 lane 应用屏障 |
| T26 | C14 及每例 Dispose 后检查 | 真 native 内存、回调注销、游戏 runtime 所有权 |
| T27 | 无 | 迁移后真实 UDP adapter 回归 |
| T28 | 无；F13 只测 fake 注入能力 | 产品 overflow/reconcile/加载 Accept 延迟 |

不能用这套 16 项测试覆盖率替代 T01-T28 全通过。特别是完整业务测试必须编译/执行当前产品方法，不能在测试文件里另写一份 metadata parser 或事务账本充数。

## 7. Native POC 的操作步骤

**N01–N03** 那层「加载 Mod 自有 bridge、查询 ABI/架构、反复创建关闭」已由 `-Mode Native` 实际执行并留证（命令与覆盖范围见 §3.5）；**N04–N13 已在真 Steam 运行时上全部执行并归档**：最近一次是 ABI 4 桥 + AppID 480 独立宿主（`native/steamnet_bridge/build/evidence/p5-abi4-testhost480-probe.txt`：`== summary: 246 checks, 0 failed`、exit 0，宿主与各二进制身份见该文件头部）；更早的 ABI 3 证据为 `p04-testhost480-probe.txt`（240 checks / 0 failed）、`p04-gamehost-probe.txt`、`p03-*-probe.txt`、`p22-relay-probe.txt`。下表是**步骤目录**（不是执行状态表）。

| 步骤 | 操作 | 通过条件/记录 |
| --- | --- | --- |
| N01 | 加载 Mod 自有 bridge，查询 ABI version/size/offset、架构 | 与所选 SDK/managed DTO 一致；不修改游戏 DLL |
| N02 | 在游戏已经初始化的 user/pipe 取得 Sockets/Utils | local SteamID 与游戏一致；记录接口版本；不二次 Init |
| N03 | 测唯一 callback 接入，反复创建/关闭 | 连接回调能到，Lobby/游戏 Steam 回调继续正常 |
| N04 | `CreateSocketPair(false)`，单 lane 发 80/1200B 内容 | 两端立即 Connected；消息内容一致；两端都 Close |
| N05 | 4 lanes，Reliable 与 Unreliable，poll group 批量收 | reliable 同 lane 顺序；不要求跨 lane 排序 |
| N06 | `SendMessages` 混合有效/已关闭/超限目标 | 逐条结果准确；包括失败在内所有权转移正确，无双重 Release |
| N07 | 对 Copy/ReadHeader/分配/配置阶段注入错误 | 已取出所有消息及部分创建资源被清理 |
| N08 | 100 轮建立、收发、关闭；100000 条压力消息 | outstanding leases 回到 0；无 handle/heap 持续增长 |
| N09 | `CreateSocketPair(true)`，限定测试进程的网络模拟 | fake loss/lag 确实作用于网络 loopback；不当作 SDR 证明 |
| N10 | 真实两账号 CreateListenSocketP2P/ConnectP2P | 实际远端身份、FindingRoute/Connected、关闭原因和路由有证据 |
| N11 | 在入站初始 callback 前断开，复用场景反复执行 | 历史 userdata 通知不影响新连接 |
| N12 | 卸载/重装 bridge 资源 | 没有回调进入已释放对象；游戏 Steam runtime 仍可用 |

测试结果至少记录 candidate/build/header hash、测试场景、step、开始结束时刻、失败原因、message allocated/submitted/dequeued/released、live connection/listener/pollgroup、callback overflow。示例数据不得混入实测文件。

**执行状态（截至 2026-09-28）**：上表 N01–N12 全部已在真 Steam 运行时上执行通过（含 N11「入站侧上报关闭而不是停在 Connecting」），最近一次 ABI 4 全量 = 246 checks / 0 failed；100 轮完整性与 100000 条压力读数见 `p04-*probe.txt` / `p03-stress-probe.txt`。**真实双账号变体**（N10 的另一半）属于 §8 的真实联机矩阵。

FakeNativeBridge 是 C# 外部边界假件，**不能检测 C++ struct packing、真正的 SendMessages free 责任、native 越界或错误 SDK vtable**。这些必须在 N01-N12 及 native 调试/内存诊断中验证。

## 8. 真实四端与弱网怎么测

### 8.1 前置条件

四个真实 Steam 账号/客户端环境，H 主机、A/B/C 客户端；合法游戏/SDK 环境；各端同一个候选兼容版本。使用专门测试存档/配置，不要求现在覆盖其他会话正在运行的安装。

每个端保留自己的日志，先测无弱网基线。同步的是测试候选和场景，不是要求停止整个工程开发。

### 8.2 一轮完整流程

1. 启动 H，打开 Steam 联机入口，记录 capability 与 `backend=steam-sockets`。
2. H 创建房间，确认 listener 成功后房间才可加入；A/B/C 分别通过目录、邀请、LobbyID 加入。
3. 在所有 peer Connected 前观察 HELLO/业务阶段；不得提前 Playing。
4. 四端完成握手和基线安装，检查 participant/slot/floor/transfer id；由应用确认进入 Playing。
5. 同时产生状态快照、玩法事件和基线/checkpoint 流量，持续 10 分钟，采集每 peer/lane 队列及帧耗时。
6. 只让 A 短断网 5 秒，B/C 保持连接。恢复后检查 A 新 token、稳定参与者不变、无重复结算。
7. A 加入/恢复基线时保持 B/C 游戏流量，确认 B/C Control/State 有进度，H 不全局挂起。
8. 让 B 主动退出，再让 C 被主机移除。观察他们不自动加回、旧 outbox 不再提交。
9. H 正常退房，检查 native owned resource 为 0，游戏 Steam 功能仍可用。
10. 冷/热建连各重复至少 20 次；正式稳定性一轮持续至少 60 分钟。

先把无弱网流程跑通，再进入下一节。单机四开不替代真实 Steam 多账号路由。

### 8.3 弱网档位与归因

| 档位 | 注入参数 | 预期观察 |
| --- | --- | --- |
| W0 | 无额外损伤 | 冷/热建连及队列基线 |
| W1 | 每方向额外 50ms，合计约 +100ms RTT | 控制消息与状态 queue age，应用超时误判 |
| W2 | 每方向额外 100ms，合计约 +200ms RTT | 重连退避、事务幂等 |
| W3 | W1 + 每方向独立 1% 丢包 | reliable 恢复、状态丢弃不积压 |
| W4 | W2 + 每方向独立 5% 丢包 | WouldBlock、SDK/本地队列有界 |
| W5 | W1 + 指定分布的抖动，幅度 30ms | 记录分布/随机种子，比较 p50/p95/p99 |
| W6 | 只限 A 的链路 256kbps，再 512kbps | B/C 不被 A 的 bulk 拖住 |
| W7 | 只让 A 中断 5 秒并恢复 | 新旧 token 隔离，恢复不重复应用 |

采用专门测试环境中已核验的网络模拟工具或选定 SDK 的调试配置。参数必须说明方向、单位和作用范围；**不能未经核验把全局 SDK fake-loss 配置说成 per-peer 配置**。无法按 peer 隔离时使用独立测试进程/机器。本文没有替你修改系统网络。

每个档位先确认损伤确实生效，例如 RTT 增量/限制方向符合预期，再解释产品表现。不要把主线程 callback 停顿误标成网络丢包。

### 8.4 保存什么数据

每端用单调本机时间记录连接事件，跨端用 session/attempt/transaction/transfer id 关联，不直接相减不同机器的本地 timestamp。

建议日志记录列：

```text
run_id, case_id, endpoint_role, candidate_hash, backend,
local_time, operation, attempt, connection_token, event,
lane, sdk_result, message_number, local_pending_bytes,
sdk_pending_reliable, sdk_pending_unreliable, sdk_unacked_reliable,
queue_age_ms, deferred_bytes, handler_ms,
transfer_id, transaction_id, application_stage, end_reason
```

保留所有原始样本，再计算成功率、p50/p95/p99、最长排队、每 peer 进度和资源峰值。Native route 未确认时写 unknown，不能因为调用了 InitRelay 就填 relay。

合格结论分开写：

- managed 契约是否通过、有无 BLOCKED。
- native ABI/所有权/回调是否通过。
- 真实双端/四端/弱网是否通过。
- 玩法正确性、基线安装、旧代次隔离是否通过。

缺少任何一层不得将 `Fixture PASS` 或 `Candidate PASS` 写成“新 API 迁移全部通过”。
