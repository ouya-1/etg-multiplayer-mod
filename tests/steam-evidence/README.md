# Steam 测量回归（#1282）

基线 `dea93db3`。只验证两项测量修复：Sockets 每个 peer 的成功采样时刻，以及 native SendMessages 实际移交所有权计数。没有改动 ABI 布局、释放流程、协议、Checkpoint 或 #1279 文件。

`TryGetPeerQueueStats` 默认继续读取缓存。指定 `notBeforeSeconds` 时，仅接受该 peer 在门限时刻及之后成功取得的读数。查询失败不推进成功时刻，不清掉缓存或拥塞锁存。PairHost 将进入 drain 的时刻传入该查询；全局查询次数只用于诊断。

native 的 `messagesHandedToRuntime` 在 SendMessages 结果处理后累加 `ownedByRuntime`。三个同连接消息分别成功、LimitExceeded、未尝试时，`deleteFailedMessages=false` 的移交/桥释放数为 1/2，`true` 为 3/0。两种模式都满足 allocated = handed + bridgeReleased。

## 离线入口

PowerShell 7，禁 profile：

```powershell
& ./tests/test_steam_evidence.ps1 -NegativeControl
& ./native/steamnet_bridge/tests/run_registry_fixture.ps1 -NegativeControl -SdkDirectory C:/path/to/sdk/public/steam -Compiler C:/path/to/llvm-mingw/bin/clang++.exe
```

托管入口使用系统 .NET Framework C# 编译器。原生入口接受已配置 MSVC/clang-cl，或带 Windows 头文件和库的 LLVM-MinGW clang++；未传 `Compiler` 时从 PATH 取 cl.exe。SDK 头文件由调用方在仓库外提供，接口为 Sockets013/Utils004。本轮用 LLVM-MinGW 20261117 UCRT x64 和 SteamworksSDK 公共头文件镜像，执行的是直接包含桥接 cpp 的 SDK stub fixture，无需 Steam DLL。

两个入口各创建新的 `%TEMP%/etgm-steam-evidence-managed-*` 或 `etgm-steam-evidence-native-*`。指定输出目录时同样必须是此前不存在的直属 TEMP 子目录。共享辅助脚本检查绝对路径、祖先/树内重解析点、所有者及活跃消费者后清理本轮 scratch，留下编译/运行日志和 JSON。不会删除已有输出，不写共享 exe，不做哈希校验，不访问 `local/`。

## 本轮结果

- 托管 PairTests 26/26；三种采样失败分别覆盖旧零值、其他 peer 新采样、目标 peer 新成功、pending/unacked 非零、时间门限、无额外 SDK 查询、退休与重连。另通过反射给实际 PairSteamRuntime 注入空 SDK callback，运行实际 PairHost.DrainQueue，验证它等到第三轮目标成功才退出。
- 托管反例采用临时源码变异，不冒充基线运行：移除缓存时刻过滤产生四项预期失败；只移除 PairHost 传递门限产生实际 drain 循环的一项失败。其余用例通过。
- 原有 A47/A48/A66 通过，保留 1Hz 预算、hysteresis、失败缓存和 lane 请求语义。
- 实际 C++ fixture 159/159。相同 fixture 编译基线 cpp，恰好两项失败：`deleteFailedMessages=false` 把 3 误计为 handed，导致 3 != 3 + 2；true 模式仍通过。两模式均核对三次实际分配和三次实际释放。
- Pair 报告校验现有 11 项通过；544 产品源编译 0 错误、102 条既有警告。

最小证据目录（TEMP 下）：

- `etgm-steam-evidence-managed-700dcf5252594088a85e2a8568c9a6d4`
- `etgm-steam-evidence-native-b4cb8926e26d4961b371ec80cdf7ee49`
- `issue1282-product-check-2e8ae979429347dcbe193023f348ba3c`

生成的 fixture、临时源码及候选二进制已由入口清理。运行结果只证明离线机制；未执行游戏或真实 Steam，未用 WINDOW，不构成真实网络延迟/排空验收。未 push、未改票面。

独占工具目录 `etgm-steam-evidence-toolchain-a5d0e036812b42619ca82f8713a37e03` 的清理命令被自动审批拒绝，仅返回 `blocked by policy`；未重试或改道删除，保留下载的工具链、压缩包和 SDK 头文件，均在 TEMP，不在 Git。两个 fixture 入口的 scratch 清理通过，复用已有输出目录的调用均被拒绝且证据保留。
