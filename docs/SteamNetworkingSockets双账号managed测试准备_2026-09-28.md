# SteamNetworkingSockets 双账号 managed 测试准备

日期：2026-09-28，UTC+08:00。

## 1. 当前边界

- 用户负责本机 Steam 账号 A；虚拟机使用用户指定的独立账号 B。用户名和密码不作为测试参数，也不写入文档、任务或日志。测试需要实际 SteamID64，不是登录名。
- 用户最新明确接手 Windows 安装。Agent 已停止操作 VM，仅准备本地工具。
- SSH 已只读确认 `192.168.5.4:22` 上 `etgm-steam-win11` 正在运行：2 vCPU、6 GiB、唯一 80 GiB 系统盘，网络为 QEMU user-mode NAT。
- 约 21:00 检查时系统盘文件仍为 197888 字节，QGA 未连接。之后 agent 恢复浏览器控制台并选择 Windows DVD 启动，用户告知安装正在进行。**此后未用旧磁盘大小推断安装进度，也未宣称系统已经安装完成。**
- 控制台地址仍为 `http://127.0.0.1:6081/`，本轮重启后的服务 PID 为 `18396`，只监听当前电脑 loopback。没有注册自启动或后台测试。
- 没有在 Steam 上进行真实测试，没有改零售游戏 DLL、AppID、存档或 NAS 防火墙。

## 2. 新增入口

所有下列路径以 `multiplayer_mod` 为根。

| 文件 | 用途 |
| --- | --- |
| `native/steamnet_bridge/managed/SteamPairHost.cs` | 独立 x64 EXE 生命周期、参数校验、真实 Steam 初始化/回调泵、产品 loader、资源检查与 JSON 报告 |
| `native/steamnet_bridge/managed/SteamPairSession.cs` | 测试专用身份握手、四 lane 可靠双向负载和应用层确认；网络操作全部调用产品 adapter |
| `native/steamnet_bridge/build_managed_host.ps1` | 快照并编译原样产品源，复制 bridge/stamp 与固定 SDK DLL，生成 hash 清单；不启动 Steam |
| `native/steamnet_bridge/tools/prepare_pair_jobs.py` | 生成本机 argv、VM worker job 和计划；默认预检，永不自动投递或执行 |
| `native/steamnet_bridge/tools/run_guest_pair.py` | 投递（`--deploy`）、启动本机 host、提交 VM job、轮询回收并调用核对器；`--cycles`/`--bulk-datagrams` 与生成器同义 |
| `native/steamnet_bridge/tools/deploy_guest_package.py` | 把 6 个包文件逐个投到 VM 目录，再用客体 `Get-FileHash` 复核；目标存在即失败，需换新目录 |
| `native/steamnet_bridge/tools/verify_pair_results.py` | 结合选定包的 hash，检查双方报告和资源账；单端 PASS 不构成双端通过 |
| `tests/steam-pair/SteamPairTests.cs` | 真产品 adapter + 既有 DTO fake 的离线双端夹具 |
| `tests/steam-pair/test_verify_pair_results.py` | 报告核对与任务生成的合成数据测试 |

独立宿主直接编译当前 `SteamSocketsTransport`、`SteamSocketsNative`、传输接口、协议、策略表及 `ReliableStream`。没有复制一份产品 adapter，也没有将独立宿主的 Steam Init/Shutdown 放入游戏 Mod。

## 3. 实现范围

1. 参数包含 `--role host|join`、`--local-id`、`--remote-id`、`--virtual-port`、`--run-id`、`--out`、`--network`、`--timeout-seconds`、`--cycles`（1..5，默认 1）、`--bulk-datagrams`（0..256，默认 48，0 关闭）。
2. **默认预检**：不传 `--live` 时只校验包、加载真实 bridge、核对 ABI/DTO，结果为 `READY, live=false`。不会初始化 Steam。
3. 真实模式拒绝 Session 0、不同实际 SteamID、非 480 AppID；host 只接受指定远端，并拒绝重复连接。
4. 两端比较测试协议、产品 wire revision、bridge ABI/build/hash、SDK runtime hash、测试 EXE hash、角色、SteamID、virtualPort、run ID。
5. Hello 必须获得对端应用确认才发送负载，避免其他 lane 越过身份握手。
6. State/Control/Event 各 8 条，Bulk 为 384 × 1024 字节有效载荷，即每方向 384 KiB。单条含 6 字节测试头，不超过产品 1200 字节上限。逐字节校验、逐 lane 对账。
7. 每 lane 最多 16 条未应用确认的负载，背压不推进发送游标。`Applied` 是测试接收器确认数据正确的应用层回执，不是 SDK ACK，也不是游戏基线已安装。
8. 完成后排空最终可靠确认，检查 adapter 关闭前后状态、native 资源与消息所有权、context callback sink 和队列。
9. `events.jsonl` 记录事件、lane、SDK 发送结果、token、接收与 Applied；`result.json` 以临时文件再重命名方式写入，不覆盖已有证据目录。
10. **重连循环**：`--cycles N`（1..5）让两端各跑 N 个独立 cycle。每个 cycle 用新的连接代次（generation）重建 listener/connect，必须拿到与前轮不同的连接 token；`cycles[]` 逐轮记录账目、`finishDrain` 证据与关闭后归零证明，顶层字段等于最后一轮。第 2 轮起双方各重放一次「已退休轮次的最终回执」（lane 3 sequence 384 的 Applied 帧）：接收侧必须拒绝且不推进 `RemoteApplied`，并把当时的 `RemoteApplied` 记进 `retiredReceiptRemoteAppliedAtProbe`（必须为 0）；第 1 轮不允许出现该探针。
11. **产品 tracker/governor bulk 阶段**：每个 cycle 在会话完成后追加一段单向 bulk 传输。host 用真 `BaselineTransferTracker` + `FrameWorkGovernor` 打开一个 48 × 1024 字节的 transfer（`streamPeer 0`、`floorEpoch = cycle`、transferId `cycle*100+1`），按 `Peek`/`PrepareCurrent`/`TrySend(lane 3 策略)`/`NoteAccepted` 驱动到 `Complete`，再 `NoteApplied`；join 直接收 lane 3 字节并累计 FNV-1a 校验和。**该阶段用确定性握手收尾、不使用排空窗口**：join 收满后回一帧 `BulkReceipt`（lane 1，载荷 `<bytes>:<checksum16>`，WouldBlock 重试），host 必须读到该回执（轮次、字节数、校验和逐项相等，越界即失败）才进入关闭，并记录 `remoteReceipt`；join 随后等待对端关闭（`peerClosedAfterReceipt`），因为 host 只在读到回执后才关闭 ⇒ 回执必被读取，而这次关闭就是对侧「回执已送达」的证明。任一端在对端消失时立即显式失败，不再等满超时。核对器要求 host 账本归零（`superseded/refusedBy*/malformedOpens/suspensions/expiredRetires/abandoned/staleApplied/trackerActiveAfter/trackerSnapshotBytesAfter/bulkPendingBytesAfter/bulkWindowViolations/peerPendingBytesAfter/peerPendingIndexViolations` 全 0、`bulkTransfersStarted == bulkTransfersDone`）、host 的 `remoteReceipt` 与本轮 `bytes/checksum` 一致、join 的 `receiptSent/peerClosedAfterReceipt` 为真且 `peerGoneAt >= receiptSentAt`，并交叉比对两端字节数与校验和；`--bulk-datagrams 0` 关闭该阶段时两端必须同时关闭，核对器把缺口写进 `notVerified`。

**本版四 lane 均使用 ReliableNoNagle，以便严格逐条核对。它不是完整产品 opcode/调度器/大基线安装测试，也没有验证 State 的 UnreliableNoDelay 行为。** 四 lane 工作负载窗口本身不是产品调度器证据；产品 `BaselineTransferTracker`/`FrameWorkGovernor` 的实机证据来自每个 cycle 的 bulk 阶段（真 tracker/governor + 真 SDK + 真实对端），它只覆盖单向、每轮一个 transfer、48 KiB 的规模，不等于完整基线安装或四端场景。

已实现的 live 场景：主动断连后重连（`--cycles`）、新旧 token/transfer 回执注入（退休回执探针）、循环会话资源回收、每轮产品 tracker/governor bulk 阶段（回执握手收尾，不再用第三方排空窗口）。仍未实现：重复连接故障注入、进程级弱网、四端、公网 NAT/SDR。离线负对照覆盖部分拒绝路径，不等于这些实机门通过。

## 4. 已执行验证

| 检查 | 本轮结果 |
| --- | --- |
| 新宿主离线套件 | 22/22，通过真产品 adapter + DTO fake；含重连轮次与退休回执探针用例 |
| 双方报告/任务生成 Python 测试 | 17/17；含 30+ 组字段突变负对照、轮次矩阵、bulk 负例、缺字段与路径边界 |
| 既有产品 Adapter 模式 | 60/60 |
| 既有 Native loader 模式 | 10/10；27 个导出、29 个 DTO、ABI 4 |
| 独立包预检 | `READY`，`live=false`，`cleanupOk=true` |
| 示例任务生成 | 完成，示例 SteamID，`submitted=false`，未投递 |
| 两个真实 Steam 账号联机 | **PASS**：`build/next-round/pair-live-20260929-0940`（3 轮重连 + 每轮 bulk 回执握手，`cyclesVerified=true`，`scope` 含 tracker/governor bulk phase） |

用户更新 Windows shell 约束前，既有 Adapter/Native 套件在它们原先要求的 PowerShell 5.1 下执行。更新后已核对并统一改用用户指定的 **PowerShell 7.6.5**；新打包脚本和 22 项套件已在 PowerShell 7 重新执行。`tests/test_steam_sockets.ps1` 原先主动拒绝 Core，现已适配 PowerShell 7（唯一差异是 `Out-File -Encoding UTF8` 在 5.1 带 BOM、7 不带），不再需要回退 5.1。

当前首选可搬运包：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\next-round\steam-pair-20260929-093643-664-192fe410\package\
```

同级 `inputs.csv`、`inputs\`、`compile.log`、`test-compile.log`、`tests.log`、`preflight\result.json` 为构建/预检证据。`example-jobs\` 只演示格式，**SteamID 为合成示例，不能投递执行**。

既有回归证据：

```text
build\next-round\steam-sockets-20260928-211958-154-fcea7a1f\  # Adapter 60
build\next-round\steam-sockets-20260928-211958-199-6780c509\  # Native 10
```

较早的 `steam-pair-*` 目录含开发过程快照；其中 `210526-171-80f2df4a` 为失败的夹具负对照开发记录，不要拿它当最终包。修复的是测试转发器错误地转发了 SDK 拒绝的发送尝试，不是把失败改成通过。

## 5. 安装完成后的顺序

1. 等用户确认 Windows 安装完成，核对实际用户名、是否沿用应答盘、Steam B 是否登录。
2. 验收 QGA、vioserial、桌面 worker、目录权限与非零 Session ID。不要把 Session 0 的命令成功当成 Steam 桌面成功。
3. 检查安全启动/TPM、防火墙/Defender/更新；处理安装介质和凭据残留，不破坏登录状态。
4. 核对旧 `Bootstrap.ps1` / `Worker.ps1` 的行为。本轮只阅读，未更改或在客体执行。它们原先调用 `powershell.exe`，**不能因它们已存在就无视最新 PowerShell 7 约束**；新 guest 自动执行通路应先迁移到可验证的 PS7 或获得明确兼容许可。
5. Worker 仍需烟雾测试：原子投递、hash 错误、超时、重复任务、退出码、stdout/stderr、重启恢复及子进程清理。当前版本只杀直接进程、按退出码粗分 PASS/FAIL，不能用它的 PASS 代替宿主报告。
6. 整个相同 `package` 目录复制到两端——**六个文件，含 `package.json`**（宿主 EXE 会自检自己目录的清单；少投 `package.json` 时 guest 会在 0.6 s 内 `FileNotFoundException`，见 `pair-live-20260929-0850`）。投递用 `native/steamnet_bridge/tools/deploy_guest_package.py`（逐文件 `Lab.put` + 客体复核 SHA256；`Lab.put` 是 no-replace move，重跑要用新 guest 目录）。不要两端各自重新编译：EXE hash 必须完全一致。禁止将独立包内容覆盖到零售游戏根目录。
7. 获取实际 A/B SteamID64，生成预检任务并验证两端，再显式生成 live 参数。确认不干扰本机 Steam 游戏后，启动 host，然后启动 join。
8. 收集两份 live `result.json` 和日志，用核对脚本判定。route 没有实测来源时仍为 `unknown`，NAT/relay 初始化不等于 SDR。

## 6. 命令

先使用指定 PowerShell 7，并进入项目目录：

```powershell
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$project = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
& $pwsh -NoProfile -File "$project\native\steamnet_bridge\build_managed_host.ps1" -Test
```

任务生成形状如下。`A_STEAMID64`、`B_STEAMID64` 必须替换为实测数字；不支持密码参数：

```powershell
py -3.13 "$project\native\steamnet_bridge\tools\prepare_pair_jobs.py" `
  --package "完整package目录" --host-id A_STEAMID64 --guest-id B_STEAMID64 `
  --run-id pair-001 --guest-directory 'C:\EtgmAgent\tools\steam-pair' `
  --out-dir "新的任务准备目录"
```

生成器即使加 `--live` 也只生成文件，**不会执行**。预检与 live 使用不同输出目录。VM job 应先写临时文件、核验后原子改名进入 worker 的 `jobs` 目录；本轮未实现或验收实际投递器。

多轮 live 用一条命令即可完成投递、执行、回收与判定（`--deploy` 会先把 6 个包文件逐个投到 VM 目录并复核哈希；目标目录已存在会失败，每轮换新目录）：

```powershell
py -3.13 "$project\native\steamnet_bridge\tools\run_guest_pair.py" `
  --lab-directory 'G:\workspace_2\虚拟机测试环境\etgm-steam-lab' `
  --package "完整package目录" --guest-directory 'C:\EtgmAgent\tools\steam-pair-<时间戳>' `
  --run-id pair-live-<时间戳> --out-dir "新的证据目录" `
  --cycles 3 --bulk-datagrams 48 --deploy --live
```

`--cycles`（1..5）与 `--bulk-datagrams`（0..256，0 关闭）必须与 `prepare_pair_jobs.py` 同名参数一致；核对器会要求两端轮数相同、轮内 bulk 计划与校验和一致。

收集双方 live 报告后（`run_guest_pair.py` 在 live 模式下已自动调用；单跑核对或复判旧报告时用）：

```powershell
py -3.13 "$project\native\steamnet_bridge\tools\verify_pair_results.py" `
  --host "本机result.json" --join "收集回来的虚拟机result.json" `
  --package "本轮相同package目录" --run-id pair-001 --out "新的pair-verdict.json"
```

宿主退出码：`0` = READY 或本端 PASS（必须同时看 `live/status`），`1` = 断言/装载/清理失败，`2` = Steam 未就绪或 Session 0 等环境阻塞，`3` = 参数/既有输出目录错误，`4` = 有界联机或退出排空超时。Native 调用卡死、进程崩溃需要外部 watchdog 判定，不能依赖进程内超时；worker 通路尚待验收。

双方核对器：`0` = 所选可靠 adapter 基线通过，`1` = 报告/包/双方对账失败，`3` = 无法创建新判定文件。它核验保存的证据一致性，不是防伪签名系统；日志和结果仍须从两端实际运行中收集。
