# #1110 同局重连广播流夹具

产品起始基线 `4d1ce858`，依赖静核另对照组合 `d661cabf`，Issue1110 / PR1111。作者树 `C:/Users/admin/AppData/Local/Temp/etgm-flow-reconnect-stream-tests-20261115`，分支 `test/flow-reconnect-broadcast-streams-20261115`。仅新测试文件；不改产品、旧测试或旧失败记录。作者未编译、执行 runner、启动游戏或部署。由 Wegener 独立执行，当前不补验收勾选。

#1432 相邻维护基线 `8eddd856`（compat342）：首跑 a1 因缺少 `ResetRatMazeRecoveryBaseline` 发生1条 CS0103，未执行用例；保留 TEMP `etgm-1432-blank-reconnect-20261123-a1` 的 compile.log/result.json。该已有产品依赖只增加记录调用的生命周期端点，不模拟或验收 Rat Maze baseline。真实 `BuildBlankDatagram` 使用可选能力数量默认0；无能力 relay 仍52字节，client effect 仍调用七参端点。本套不证明原生 Blank modifier、状态效果或变长包准入。

补依赖后 a2 编译成功，19/0/0；TEMP `etgm-1432-blank-reconnect-20261123-a2` 保留 compile.log/tests.log/result.json。两次运行的生成源码/EXE均已清理，无清理阻断。未运行原生或本轮负控，未用 WINDOW。

用户回报的旧 r1：正向18/0、drop-all 18/11且六目标成立；原日志/结果保留。本次依据 Bohr 独核修正角色模型、补第二连接退休对照及 adapter 错身份场景，静态枚举19项；新版本及新增负控待执行者运行，不沿用旧18项结果声称已通过。

组合依赖维护：作者树正常合入产品分支 `d70a4327`（含最新main及1122产品/测试），仅新增 `BlankAckExecuted` 真实常量提取，满足1122重复ACK映射引用。原1110 r2 `19/2`（bound/zero-binding的幸存请求重投ACK失败）保留，不改断言、不重写原日志，不声称组合已经通过。当前实际抽取的 `DiscardConnectionWork` / `ResetCurrentClientForReconnect` 没有 `ForgetNpcDoctorCursor` / `ResetClientNpcDoctorCatchup` 调用；`RemoveDoctorParticipant` 在未抽取的 `RemoveRemotePlayer` / `ClearPeerState` 内，仍沿既有明确摘字典端点，不新增假定依赖或冒充医生恢复覆盖。

## 实际产品范围

- 完整抽取 `ReconnectCurrentClient`、`ResetCurrentClientForReconnect`、`RebindSteamClientForReconnect`，UDP 完整 `BeginClientConnection` 和 `ParseConnectTarget`，真实 `IsClient` 属性及完整 `SetManualPeer`、`ClearManualPeer`、`DropDeferredPacketsFrom`。host 场景 `hosting=true/mySlot=0` 并调用真实 `ClearManualPeer`，`IsClient` 不再是独立 bool；远端成员按 `assignedSlot` 登记。相同 UDP 目标走实际重连早退，避免新连接清理；Sockets 校验实际入口的角色、backend、host 身份和 adapter 返回，再经相同 reset 尾部。没有抽换 reset 方法体。
- Blank 完整 `HandleBlankRelay` → `TickDeferredBlanks` / `BlankIsCausalHead` → `ExecuteClientBlankReplay` → receiver commit；包含 namespace、payload identity、own echo、floor/epoch/expiry 检查。另抽完整 `BroadcastBlankRelay`、`TickBlankRelay`，观察主机自身计数及六次重发。
- 原文件编译 `EtgMultiplayerProtocol.cs`（真实 `ReliableStreamRegistry`）、`EtgMultiplayerReliableStream.cs`（真实 receiver）和 `EtgMultiplayerDeathStreamWire.cs`。使用产品既有 payload identity 算法；不增加测试哈希工程。
- Death 完整 `OfferDeathPacketToStream`、`ConsumeDeathHoldInOrder`、`TickDeathStreamGap`、`SendDeathAckIfDue`、`HandleDeathAckPacket`；观察消费端点顺序、hold、receiver terminal 和 ACK 实际字节。
- 完整 `BeginBlankFloorNamespace`、`ClearBlankTransactions`、`ClearDeathDescriptorResends`、`ClearDeathStreamState`；完整 `DiscardConnectionWork` / `DiscardHostBlankQueue` / `ForgetDeathAckForSlot`，host 两个请求均通过完整 `HandleBlankUsed` 接纳后退休第一连接。第一连接 `handle1/slot1/binding47/gen3`，第二连接 `handle3/slot2/binding82/gen4` 各收 txn1；检查非零 binding 只退本请求域、保 origin0 广播域，零 binding 不通配删除。两条退休场景都保第二连接 pending/receiver 原引用和 Accepted 状态、slot2 ACK/throttle、成员及绑定，真实重试仍返回 Accepted 且不重排入队。

## 命名投影与端点

`ClearEnemiesStreamCleanup` 是唯一方法体投影：从真实 `ClearEnemies` 的顶层语句按源码顺序抽取 `ClearBlankTransactions();` 和 `ClearDeathDescriptorResends();`，保留原调用名供完整 UDP 入口调用。执行完整被调清理方法，不声称执行其余敌人/场景生命周期。换层用例直接调用真实楼层清理服务后提供新 floor；新目标连接用例从完整 UDP 入口到该投影。完整 floor descriptor 接纳、全会话清理及换层加载不在本夹具验收范围。

`d661cabf` 已含 #1108：完整 `BeginClientConnection` 的替换目标分支调用 `LeaveNetworkSession`，runner 按实际入口是否含该调用抽取完整 helper，不补造旧基线没有的方法。helper 的 `BuildPacket` / `WritePacketHeader` / `ClearManualPeer` 为真实方法；SendTo/Steam teardown 为记录或空端点。`ResetLocalSessionState` 是明确边界替身，只调用上面的真实流清理投影、摘 peer/目标、清本地会话标志；不声称验证完整离会、NPC/装备复位或握手恢复。组合里的 `NpcGunslingRecoveryReady` 位于未抽取的 `TickClientRecovery`，本套没有用恒真 stub 冒充其验收。

`UseUdpTransport`、UDP HandleFor、Sockets IsPeerConnected/TryGetSteamId 为输入可控 adapter 端点；未执行完整 Steam `CompleteSteamClientBinding`、lobby reconnect/backoff 或 socket。`RemoveRemotePlayer` 仅摘 fixture 字典；角色复活清理、保护、存档、profile/perf、baseline、环境/hit 清理、origin/pose 解绑为边界替身。`CurrentBranchId` 返回预置稳定 branch，重新发槽位后 fixture 手工设 `mySlot=1` 和新的 envelope binding；这不代表握手/授权成功。检查 wire、branch、epoch、floor 在真实 reset 前后保留。

`ExecuteBlankEffect` 只计效果端点次数并检查 `authoritative=false` / `replayingBlank=true`；不模拟伤害、弹幕清除、声音或 Unity VFX 成功。`ParseDeathRecords` 只记录实际被消费的包序号；不模拟原生死亡演出。`SendWorldPacket` 记录实际 ACK/relay 字节和目标；无真实网络及 envelope dispatcher/source 认证验收。host request ACK 是独立记录端点，Death ACK 构造/读取/接纳为真实产品。

## 用例与负控

静态枚举 19 个业务用例，非运行结果：

- UDP/Sockets 各三条 Blank：已执行7重连后重发不重复；未执行7重发仍保同一 pending、只执行一次；未重发的 pending 仍能执行。随后新序号继续。
- UDP/Sockets 各两条 Death：消费10、缺11、hold12；重连先13再11，或直接11。前者消费/ACK 不越过缺口；两者消费12时 receiver 必须实际 commit，终端 ACK 与消费游标相符，重复包不重播，后续序号继续。缺口等待均小于产品3秒 grace；不以超时跳洞制造通过。
- 真楼层清理服务、新目标连接的流清理投影、host 请求 binding 非零/零两条退休及另一 binding/generation 保留；主机 Blank 六次真实重发；Death 主机 ACK 不信自称 slot、不倒退；Sockets 错参数 host 拒绝及旧 deferred 队列定向清理。
- 新增 Sockets adapter 错身份：调用参数/bound host 均9001，adapter connected=true 却返回9002；确认真实 `TryGetSteamId` 调用到达、返回拒绝。拒绝前后 manual/boundPeer/admission/slot、成员/握手/会话、持久化和保护调用不变；Blank 已执行7/pending8、Death 消费10/hold12的 receiver/状态/游标、ACK时钟及旧 transport deferred 队列不变。随后真实执行8、补11并消费12，ACK仍到原连接。不声称运行了真实 Steam adapter。

`-NegativeControl drop-all` 只在生成副本的完整 `ResetCurrentClientForReconnect` 最后 `ProtectForRecovery()` 前恢复 `blankStreams.DropAll()`。不改队列/hold/游标，不注入业务结果。runner 要求编译成功、无 ERROR、业务 exit1，且 UDP/Sockets 都命中三种具名业务 FAIL：已执行 Blank 重放、Death13 越过11、直接11后旧hold12缺 receiver commit。额外 FAIL 原样保留。编译异常、缺成员、任意非目标断言失败不能代替负控成立。

新增 `host-generation` 仅从生成副本 `DiscardHostBlankQueue` 去掉 generation 不同则跳过的条件，要求 bound/zero-binding 两条都命中“另一 binding/generation 已接纳工作被改”业务 FAIL；`adapter-host` 仅去掉生成副本 `RebindSteamClientForReconnect` 的 `actualHost != host` 条件，保留 TryGetSteamId 调用，要求新场景命中“接受 adapter 错身份”业务 FAIL。二者同样要求编译成功、19项全部结束、无 ERROR、业务 exit1；不放宽产品 guard 或用异常充当负控。原 drop-all 的六个目标不变。

## 执行与清理

交执行者在产品组合树使用同一入口，可显式传 `-SourceDirectory`：

```powershell
pwsh -NoProfile -File tests/test_reconnect_broadcast_streams.ps1 -OutputDirectory "$env:TEMP/etgm-flow1110-streams-r3"
pwsh -NoProfile -File tests/test_reconnect_broadcast_streams.ps1 -NegativeControl drop-all -OutputDirectory "$env:TEMP/etgm-flow1110-drop-all-r3"
pwsh -NoProfile -File tests/test_reconnect_broadcast_streams.ps1 -NegativeControl host-generation -OutputDirectory "$env:TEMP/etgm-flow1110-host-generation-r3"
pwsh -NoProfile -File tests/test_reconnect_broadcast_streams.ps1 -NegativeControl adapter-host -OutputDirectory "$env:TEMP/etgm-flow1110-adapter-host-r3"
```

要求全新 TEMP 直接子目录，PSHOME Roslyn；不使用 local、旧 hash runner 或游戏程序集。结束核绝对路径、祖先/子文件无重解析、所有权及活跃消费者，finally 删除生成 C#/EXE，保留 compile.log、tests.log、result.json；保护拒绝保持 BLOCKED，不换方式。作者仅源码审查与 Git 安全检查，运行/完整产品编译由执行者记录。未用 WINDOW，N/T 不适用。
