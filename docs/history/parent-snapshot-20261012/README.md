# 挺进地牢多人联机 Mod v0.9.4 / 协议 80 SteamNetworkingSockets 迁移测试包

日期：2026-09-29。适用 Windows Steam 版 Enter the Gungeon。

## 本包性质

这是一个**测试包**，用于验证 SteamNetworkingSockets 迁移的离线与游戏外运行时证据。

- 默认传输后端**没有变化**，仍是 Legacy P2P；需要显式加启动参数才会走 Sockets。
- 包内含实验性 native 桥 `BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll`
  （ABI 4，buildId 2026092801，SDK 头 SteamworksSDK165:013/004）。
- Sockets 后端**没有在游戏内验证过**，只在离线夹具和游戏外的真实 Steam 双账号宿主上验证。
- 协议号由 79 升到 80、插件版本由 0.9.2 升到 0.9.4：这只表示发行版本身，**没有改动任何线上格式**，
  目的是让混用不同发行版的对端在握手阶段直接拒绝，而不是静默容忍构建差异。

## 本次内容

本轮把清单里的 S2、S3、V01–V05 与第四轮 S4 快速修复一起打进包里：

- S3-01～S3-04：部分安装不再误确认完整 Applied、native context 清理按归属退休、活跃快照的确认哈希随 transfer 生命周期回收、看门狗按阶段与分片完整性判定。
- S2-01～S2-04、V01/V02/V03 的清理与事件边界修复。
- V04：两条没有业务兜底的 opcode（0x9D、0x5A）补重传，策略表注释矛盾修正。
- V05：native 写路径带登记 token 的归属闸门（失配不碰对象、已消失只摘登记）。
- 第四轮 S4-01～S4-07：Goop 零入队结算、空光栅清理、安装中同 ID 幂等、缓存确认哈希保留；native 未验证归属的写操作拒绝、CloseContext 失败保留 token 可重试；ChestCarry 累计多批 ordinal 重放；托管宿主改为收到远端回执后再 NoteApplied。

完整证据、边界和未收敛项见包内 `STEAMNET_SOCKETS_2026-09-29.md`。

## 安装

1. 退出游戏，备份旧 `EtgMultiplayerMod.dll`；备份放在 `BepInEx/plugins` 目录以外。
2. 将包内 `winhttp.dll`、`doorstop_config.ini` 和 `BepInEx` 解压到包含 `EtG.exe` 的游戏目录，合并并覆盖同名文件。
3. 插件目录及子目录中只保留一份本 Mod，不要改名保留旧 DLL；本包会写入
   `BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll`。
4. 保留自己的存档、身份、配置和其他 Mod，再启动游戏。

## 如何启用 SteamNetworkingSockets 后端

- 客户端与主机都加启动参数 `-etgm-steam-backend sockets`（等价别名 `sns`）。
- 不加参数就是默认的 Legacy P2P（等价写法 `p2p` / `legacy`）。
- 两端的选择必须一致；Sockets 初始化或运行失败时 Mod **不会**自动回退 Legacy，日志会给出
  `backend=steam-sockets` 与失败原因，需要重启并改回参数。
- 日志中 `backend=steam-p2p` 表示仍走旧后端。

## 验证范围

离线（本包对应的源码树，证据目录 `build/next-round/dist-verify-p80-20260929`）：

- V01 144/0、V02 21/0、V03 35/0、V04 50/0（findings=3）、V04 重传见证 48/0、V05 55/0。
- S3 基线 22/0（harnessMismatches=0）、S2 15/0、发送边界 6/0、绑定 6/0、准入 4/0、检查点 5/0。
- Sockets 适配器 62/0、native 桥装载 10/0、native 夹具 105/0、托管宿主离线 22/0、核对器套件 18 项 OK。
- 策略门：`reachable=130 unreachable=0`、`rows=129 audited=129 planned=0`。
- R12/R13 契约（Windows PowerShell 5.1）：`infra=PASS protocol=80 recovery=6 failures=0`。

真实运行时（游戏外，真实 Steam + 两个真实账号 + 真实 VM 客户机）：

- `pair-live-20260929-0940`：3 轮全 PASS，含每轮重连、退休回执注入与 48 KiB 产品 tracker/governor 单向 bulk 回执握手。
- `pair-live-20260929-0941-c5`：5 轮全 PASS，回执 5/5，退休轮次的回执探针全部被拒。
- `pair-live-20260929-0939-nobulk`：关闭 bulk 的空白对照 PASS（相应缺口写进 `notVerified`）。

**这三条 live 运行早于第四轮 S4 修复、也早于本次 0.9.4/协议 80 重建**，使用的是当时的托管宿主与桥，
因此它们证明的是传输层/桥的联机行为，不是本包这个字节构建的实机结论。S4 之后的代码只有离线证据。

包内 DLL 与通过上述离线测试的构建字节相同（`0ED782E6…`），打包没有重新编译，也没有替换已安装插件。

## 未覆盖 / 已知边界

- Sockets 后端未在游戏内跑过；四端 Sockets、公网 NAT/SDR（VM 走 QEMU user-mode NAT，`route=unknown`）、
  弱网与丢包注入、换楼、故障注入、游戏内验收都没有验证。
- S4 修复只过了离线套件，没有重跑 live。
- 已知未收敛项：整快照信用只约束发送侧账本，Goop 安装队列没有硬上限（记录为未解释项，本轮没有为此扩大协议）。

## 兼容与包内容

**所有联机玩家必须一起安装本包。协议为 80，不能与协议 79 或更早版本混用。**
插件显示版本为 `0.9.4`，请根据协议、候选号与 `BUILD-INFO.txt` 的 DLL 哈希区分。

本包只含 Mod、加载运行库和说明，不含游戏本体、测试插件、个人配置、身份、存档或日志。
`SHA256SUMS.txt` 可校验包内文件。
