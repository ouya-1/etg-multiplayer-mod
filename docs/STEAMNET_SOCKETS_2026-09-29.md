# SteamNetworkingSockets 迁移测试包（2026-09-29）

适用：Windows Steam 版 Enter the Gungeon。协议 **80**、插件版本 **0.9.4**。

协议号 79→80 与版本 0.9.2→0.9.4 只标识本次发行本身（79 的代码 + 第四轮 S4 离线修复），**没有改动任何线上格式**：
升号是为了让混用不同发行版的对端在握手阶段直接拒绝，而不是静默容忍构建差异。

本包是**测试发行**，默认传输后端仍是迁移前的 Legacy P2P；Sockets 后端为显式选择、实验性。

## 本包内容

- `BepInEx/plugins/EtgMultiplayerMod.dll`：当前源码构建（第二轮 S2-01～S2-04、第三轮 S3-01～S3-04、V01～V05 离线收口，以及第四轮 S4-01～S4-07 快速修复：Goop 零入队结算/空光栅清理/安装中同 ID 幂等/缓存确认哈希保留，native 未验证归属的写操作拒绝、CloseContext 失败保留 token 可重试，ChestCarry 累计多批 ordinal 重放，托管宿主改为收到远端回执后再 NoteApplied）。
- `BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll`（+ `.build.txt`）：实验性 native 桥，`buildId=2026092801`、`abiVersion=4`、SDK165。**默认不加载**，只在显式选择 Sockets 后端时使用。
- 运行时（`winhttp.dll`、`doorstop_config.ini`、`BepInEx/core/*`）与上一版发行一致，未改动。

## 如何启用 Sockets 后端（两端都要）

启动参数 `-etgm-steam-backend sockets`（也接受 `sns`）；默认 `p2p` = 迁移前的 ISteamNetworking 数据 API（写 `p2p` 或 `legacy` 显式回到旧后端）。

- 要求**两端选择相同**：房间 metadata 的 `t=`（传输能力串）跟着选择走，日志 `backend=` 会打印 `steam-sockets` / `steam-p2p`，不一致时能被看出来。
- **不静默回退**：Sockets 安装失败会显式失败并上闩锁（需要显式重试或重载 Mod），不会偷偷退回 Legacy。
- 桥只从 `BepInEx/plugins/etgm_native/` 加载（受信根），loader 会再校验架构、导出表与 `.build.txt` 戳；放错位置或戳不匹配会拒绝加载。

## 证据（与随包 DLL 同源）

- 候选：`r8-0ed782e6a7fd-p80-103324`（inputs=444，protocol 80，recovery 6）。打包脚本会逐条核对这 444 条输入在磁盘上的哈希，不匹配就拒绝出包。
- 插件 DLL：`0ED782E6A7FD6B8946FA6A0B341E2A5555A52FEDFBA8124EE1F7CA47CBCFFE05`；协议 80、版本 0.9.4、内嵌资源 63。重编译只改变 MVID 与由它派生的合成类型名，类型/方法体/资源指纹在剥离 MVID 后逐项相等。
- native 桥：`2DB9C0E7E76D67D899F75A2C6CDB56F7968074F1FE981D8CDE7D9ACB4DCE63F7`（buildId 2026092801 / ABI 4 / 260096 B）。桥构建不是字节可复现的：本包模块与同一份源码在 2026-09-29 12:47 的构建只在 `.rdata` 上不同，`.text`/`.data`/`.pdata`/`.reloc`/`.fptable` 逐节相等。
- 离线套件（本包源码树，证据目录 `build/next-round/dist-verify-p80-20260929`）：V01 144/0、V02 21/0、V03 35/0、V04 生产者矩阵 50/0（findings=3）、V04 重传见证 48/0、V05 契约 55/0、S3 基线（修后）22/0（harnessMismatches=0）、S2 组合 15/0、Adapter 62/0、Native loader 10/0、发送边界 6/0、绑定 6/0、准入 4/0、检查点 5/0、策略门 exit 0（`reachable=130 unreachable=0`、`rows=129 audited=129 planned=0 deltas=52`）、R12/R13 PASS（`infra=PASS protocol=80 recovery=6 failures=0`，Windows PowerShell 5.1）。
- native 夹具（当前源码）：修后 105/0；`-PreFix`（第四轮之前的还原树）此前测得 71/19。
- 双端宿主离线 22/22（当前宿主源 + 本包桥）、python 核对器 18 项 OK。
- 真实双账号 managed 宿主（本机 A `76561198983401411` + VM B `76561198634611182`，AppID 480）：单轮 PASS `pair-live-20260929-0935`、3 轮重连 PASS `pair-live-20260929-0940`、负对照（`--bulk-datagrams 0`）`pair-live-20260929-0939-nobulk`、5 轮稳定性 PASS `pair-live-20260929-0941-c5`。**注意：这些 live 运行发生在第四轮 S4 修复之前、也早于本次 0.9.4/协议 80 重建**，用的是当时的托管宿主与桥；它们证明的是传输层/桥的联机行为，不是本包字节构建的实机结论，S4 之后只有离线证据。

## 边界（未验证）

- **未在游戏内验证 Sockets 路径**：双账号跑的是 managed 宿主 + 真 Steam runtime 桥，等价于适配器/传输层基线，不是游戏内四端联机（核对器记 `productVerified=false`）。
- 未验证：四端、弱网、公网 NAT/SDR 中继（宿主读数 `route=unknown`）、换楼、超时/丢包注入。
- 已知未收敛项：整快照信用不约束接收/安装队列上界（见迁移进度记录的 D6）；单槽事件泵问题已修。

## 安装

1. 退出游戏，备份旧 `EtgMultiplayerMod.dll`；备份放到 `BepInEx/plugins` 目录之外。
2. 把包内 `winhttp.dll`、`doorstop_config.ini` 和 `BepInEx` 解压到含 `EtG.exe` 的游戏根目录，合并并覆盖同名文件。
3. 试用 Sockets 时确认 `BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll` 与 `etgm_steamnet_bridge.dll.build.txt` **一起**存在，再用 `-etgm-steam-backend sockets` 启动。
4. 不要覆盖游戏自带的 `steam_api64.dll`，也不要改 AppID。
5. 所有联机玩家必须一起安装本包；协议 80 不能与 79 或更早版本混用。
