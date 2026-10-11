# SteamNetworkingSockets 虚拟机双账号测试方案

日期：2026-09-28。

## 1. 直接结论

**可以。宿主机保持账号 A，独立 Windows 虚拟机安装 Steam 并登录账号 B，是建立两个 Steam 客户端身份的可行方式。**

它能解决“同一个桌面 Steam 客户端不能同时作为两个账号的独立环境”的问题，但不自动解决：

- B 没有 Enter the Gungeon 许可证。
- 两端 AppID 不一致、版本不一致或缺少有效测试宿主。
- 虚拟机 3D 性能、Unity 渲染/输入问题。
- 四端公平性、真实跨公网 NAT/SDR 路由和弱网验收。

本次只核查方案与官方资料，**没有创建虚拟机、登录账号或实测这台电脑的虚拟化/图形能力**。

## 2. 按验证层拆开

| 层次 | 宿主 + VM 可以做什么 | 不能据此宣称什么 |
| --- | --- | --- |
| 两个真实 Steam 身份 | 分别获取不同 SteamID，使用同 AppID，真实 Lobby/P2P | 不是同账号自连 |
| AppID 480 的 C++ bridge 测试宿主 | listen/connect/accept、4 lane、断连、重连、收发、资源计数 | 不等于产品 managed adapter 跑通 |
| AppID 480 的 managed 集成宿主 | 产品 SteamSocketsTransport + 真 native bridge 的双端生命周期、发送与接收 | 不等于 EtG 游戏对象/基线安装成功 |
| AppID 311690 的游戏双端 | 两端许可有效且 VM 图形可用时，测大厅、开局、楼层、恢复 | 不等于四端、不等于跨公网弱网 |

**针对目前副号无 EtG 许可的情况，优先做 480 双账号 managed 集成测试。** 先补齐产品 adapter 到真 bridge 这一层缺口，投入通常比直接在 VM 里跑完整游戏更低。

Steam 官方 SDK 示例使用 AppID 480。它是示例/网络验证环境，不是把零售游戏改成 480 的许可证替代手段。两端必须都运行相同测试 AppID；不能用一端 480、一端 311690 证明游戏联机。

## 3. 环境建议

### 虚拟机选择

- Windows Pro/Enterprise 且虚拟化已满足时，可以用 Hyper-V 做无图形或轻图形网络宿主。
- VirtualBox 等通用虚拟化方案也可以建立独立 Windows 客体；能否顺畅跑 EtG 要实测其 3D 加速、驱动和 Unity 兼容性。
- 不为本任务自动安装虚拟化组件、改 BIOS、关安全功能或重启宿主。先确认用户选择和当前电脑使用状态。

工程起始配置建议：Windows x64 客体、2-4 vCPU、4-8 GB RAM，预留足够系统盘空间。该配置是测试起点，不是官方性能保证；主机必须还留有运行现有工作和游戏的资源。

Hyper-V 的官方要求包含 SLAT、硬件虚拟化及 DEP；Windows 版本和宿主硬件先核实。不要因为 CPU 是 64 位就直接判断可用。

### 网络

1. 先使用 NAT：允许虚拟机访问 Steam 服务，安装/登录最简单。Steam P2P 可能通过 NAT 穿透或 relay 工作；“用了 NAT”不等于一定走 SDR。
2. 如需区分虚拟 NAT 和局域网因素，再选择桥接/外部交换机并记录变化。桥接受实际网卡和网络管理策略影响，不承诺所有 Wi-Fi 环境都可用。
3. 不使用只连宿主而无法访问外网的纯 Host-only 网络作为唯一 Steam 网络。
4. 不关闭整个 Windows 防火墙。只为指定宿主 EXE 和测试网络配置必要规则，记录变更。
5. 宿主与 VM 通常共享公网出口。即使真双 SteamID 联通，也不能据此声称已覆盖跨运营商 NAT 或强制 relay。

### 账号与文件隔离

- 宿主保留现有登录；账号 B 由用户在 VM 内手动登录、完成 Steam Guard。
- 不复制宿主 Steam 登录数据、令牌或浏览器会话到 VM。
- 不改零售游戏的 `steam_api64.dll`、`steam_appid.txt`、许可证或默认后端。
- 测试文件放独立目录；两端记录各自的 SteamID、AppID、模块路径、DLL hash、ABI、协议和构建版本。
- 宿主启动 480 测试进程也可能影响 Steam 显示状态或正在运行的游戏，所以真实启动前仍确认不影响用户使用。
- VM 暂停、保存状态和快照恢复会制造不自然的时钟/网络中断。可作为故障注入单独标记，不能混作正常基线。

## 4. 当前仓库有什么，还缺什么

现有：

- [prepare_testhost480.py](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/native/steamnet_bridge/tools/prepare_testhost480.py>) 从固定 SDK 压缩包提取并校验 `steam_api64.dll`，生成独立 `steam_appid.txt=480` 和 HOST 清单。
- `etgm_steamnet_bridge.dll`、build stamp 和 POC probe。
- 产品 `SteamSocketsTransport` 及 DTO fake、loader、准入/绑定/发送边界等离线测试。

**prepare_testhost480.py 只准备 DLL/AppID 文件，不会创建虚拟机、登录 B，也不会凭空生成双端 managed 测试程序。** 已有 probe 的自会合结果同样不能改名为双账号验证。

下一 agent 应先检查当前 probe/runner 是否已经支持两进程指定远端 SteamID；没有则补一个受控的双端入口。建议优先复用产品 adapter 和 loader，不重写一套看起来相似的 C++ 客户端来代替产品路径。

建议宿主接口包含 host/join 角色、远端 SteamID 或 Lobby ID、固定测试 virtualPort、run ID、超时、日志目录；这些是待实现的接口要求，**不是当前已有可直接运行的命令行参数**。

独立测试宿主可以拥有自己的 Steam 初始化/回调泵/退出生命周期。游戏内 Mod 仍必须服从原进程的 Steam 生命周期，不能把独立宿主的 Init/Shutdown 代码移入游戏。

## 5. 双端测试顺序与验收

| 步骤 | 操作 | 两端必须留下的证据 |
| --- | --- | --- |
| 0 身份与装载 | A/B 启动同版本 480 宿主 | SteamID 不同、AppID 都为 480、bridge hash/ABI 相同、loader 来源可信 |
| 1 首连 | A listen，B connect A；A 按身份 accept | Connecting -> Connected，绑定只完成一次，无先于 Connected 的业务发送 |
| 2 四 lane | 小 Control、State、Event 与多分片 Bulk 并行 | lane/消息号/字节内容/发送结果/接收数对账；同 lane 与跨 lane 分别记录 |
| 3 大基线型负载 | 超过 128/256 KiB 的分片序列 | 分窗排空；pending 不超限；Applied 为应用层结果，非 SDK ACK |
| 4 断连 | 仅断开 B 或测试网卡，A 保持 | A listener 存活、B 的旧 token 退休、资源对账；不误关其他连接 |
| 5 重连 | B 恢复网络重新连接 | 新 handle/token、稳定 SteamID、旧事件不驱动新连接 |
| 6 重复与失效 | 重复连接请求、旧 token/旧 transfer 回执 | 拒绝原因明确，新连接不被误伤 |
| 7 循环 | 多次退房/重开/断开 | listener/poll group/native 连接/窗口回基线，无逐轮累积 |
| 8 网络变化 | 经授权在 VM 内注入延迟/丢包/暂停 | 注入参数、原始读数、时钟停顿、route 类型和恢复耗时分开记录 |

通过这组测试后可以关闭对应的真实双账号“网络/adapter”门，但游戏会话门仍独立：

1. B 获得有效游戏访问许可，VM 能正常渲染并运行同版 Mod。
2. 两端 AppID 311690，验证大厅、角色/席位、开局、换楼、Goop/checkpoint 实际安装、掉线恢复、显式离开。
3. 完整四端门需要四个并发有效客户端；两个账号/两进程不等于四端。
4. 至少再用独立物理机或不同公网网络补 NAT/SDR/弱网与性能验证，避免把共享 CPU/GPU 抖动全部归因网络。

许可和 Steam 的具体共享可用性以实际账户权益及客户端规则为准；虚拟机本身不会新增一份许可证。不要通过改 AppID、替换认证组件或离线绕过来“补齐测试环境”。

## 6. 官方资料

本次读取并核对：

- [Steamworks SDK 示例应用](https://partner.steamgames.com/doc/sdk/api/example)：示例 AppID 480、Steam 运行与 `steam_appid.txt` 要求。
- [VirtualBox 7.2 虚拟网络](https://docs.oracle.com/en/virtualization/virtualbox/7.2/user/networkingdetails.html)：NAT、Host-only、桥接等网络模式。
- [Microsoft Hyper-V 硬件与系统要求](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/host-hardware-requirements)：系统版本、SLAT、虚拟化与内存要求。

资料支持上述环境机制，不构成本机 EtG/VM 性能或所有 Steam 测试场景的成功保证。
