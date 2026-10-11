# SteamNetworkingSockets 虚拟机部署进度与交接

状态核查时间：2026-09-28 20:27，UTC+08:00。

**后续更新：用户曾授权 agent 接手，agent 已恢复控制台并选择 Windows DVD 启动；随后用户告知“现在正在安装，等下安装操作我来”，再次接手安装。当前 agent 仅准备本地测试工具，不再向 VM 发送按键、重启或修改配置。Windows 安装完成、QGA 和 Steam 登录尚未验收。**

最新工具、验证结果和后续入口见：[双账号 managed 测试准备](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets双账号managed测试准备_2026-09-28.md>)。

**以下第 1–9 节保留 20:27 的历史交接快照；其中“尚未实现 managed 宿主”和“控制台 PID”等信息不能作为最新状态。**

关联方案：[SteamNetworkingSockets 虚拟机双账号测试方案](<G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/docs/SteamNetworkingSockets虚拟机双账号测试方案_2026-09-28.md>)。

## 1. 当前结论

- 已在 `192.168.5.4` 的飞牛 fnOS 上创建并启动独立虚拟机 `etgm-steam-win11`。
- 浏览器控制台已经实际连通并显示 UEFI 画面。
- **Windows 尚未安装。** 当前停在光盘启动超时后的 UEFI 提示，不是 Windows 桌面，也不是已经完成部署。
- Win11 原始 ISO、应答盘、VirtIO 驱动盘均已挂载。
- 已编写 agent 控制、桌面任务执行、Steam 安装引导脚本，但 **尚未在 Windows 客体中运行验证**。
- 未登录 Steam B，未运行双账号网络测试，未运行完整 EtG 游戏测试。
- 虚拟机保持运行；当前电脑上的浏览器控制台服务保持运行。没有配置后台定时测试。

## 2. 已确认的实际环境

### NAS 与虚拟机

| 项目 | 当前值 |
| --- | --- |
| NAS SSH | `192.168.5.4:22`，用户 `1755964223`；密码不记入本文 |
| 宿主系统 | 飞牛 fnOS，Linux x86_64 |
| CPU | Intel Core i3-8100，4 核，VT-x 可用 |
| 宿主内存 | 约 31 GiB；早前检查时约 19 GiB 可用，后续数值会变化 |
| 存储 | `/vol1` 为 NVMe 上的存储卷；部署前约 515 GiB 可用 |
| 虚拟机名称 | `etgm-steam-win11` |
| UUID | `e32e42af-7506-4300-972e-f2be44be7f91` |
| 虚拟机配置 | 2 vCPU，6144 MiB RAM，80 GiB qcow2 系统盘 |
| CPU 模式 | host-passthrough |
| 固件 | Q35、OVMF UEFI、安全启动固件、虚拟 TPM 2.0 |
| 视频 | 模拟 VGA；没有做 GPU 直通或游戏图形性能验证 |
| 网卡 | e1000e |
| 网络 | QEMU user-mode NAT，不是 libvirt default NAT，也不是桥接 |
| 持久化 | libvirt persistent domain |
| 宿主开机自启 | **未启用** |
| 宿主隔离 | libvirt 显示 AppArmor enforcing |

仅凭存在安全启动固件和 TPM 配置，不能替代安装后在 Windows 内确认实际状态。

### 光盘与磁盘

| 设备 | 实际用途 | NAS 路径 |
| --- | --- | --- |
| `sda` | 唯一可写系统盘，80 GiB 虚拟容量 | `/vol1/vms/etgm-steam-lab/system.qcow2` |
| `sdb` | 原始 Win11 安装盘 | `/vol1/vms/isos/Win11_25H2_zh-CN_x64.iso` |
| `sdc` | 本次生成的应答/引导盘 | `/vol1/vms/etgm-steam-lab/seed.iso` |
| `sdd` | VirtIO 驱动与 QEMU Guest Agent 安装盘 | `/vol1/vms/etgm-steam-lab/media/virtio-win-0.1.302.iso` |

交接时 `system.qcow2` 文件长度只有 197888 字节，结合 UEFI 画面判断尚未执行 Windows 安装；80 GiB 是虚拟容量，不是当前实际磁盘占用。

Win11 ISO 已对本地与 NAS 两份文件分别做 SHA-256，结果一致：

```text
7408581e67bc455ebaafb9230e531abf45b1c8864a22114a1b03893f897102e4
```

本地来源：

```text
G:\workspace_2\虚拟机测试环境\ISOs\Win11_25H2_zh-CN_x64.iso
```

这只能证明两份文件一致，**不是与微软公布的官方散列比对结果**。原始 ISO 未被修改，也未使用旧环境的 remaster 镜像。

VirtIO ISO 从 Fedora 项目分发地址下载完毕，文件长度为 877373440 字节。尚未完成驱动盘内各安装组件的签名/运行验证。

本次 SteamSetup.exe 已在当前电脑验证 Authenticode 为 `Valid`，签名者为 `Valve Corp.`；尚未在虚拟机内执行。

## 3. 浏览器访问

在当前这台 Windows 电脑上访问：

```text
http://127.0.0.1:6081/
```

Codex 内置浏览器已经打开并保留该页面，也可用当前电脑的其他浏览器打开。

连接方式：

```text
当前电脑浏览器
  -> 当前电脑 127.0.0.1:6081，提供 noVNC 页面
  -> 当前电脑 127.0.0.1:5701
  -> SSH 加密隧道，连接 NAS 的 22 端口
  -> NAS 127.0.0.1:5708，QEMU VNC WebSocket
  -> 虚拟机显示器
```

- NAS 的 VNC TCP `5908` 和 WebSocket `5708` 均只监听 `127.0.0.1`。
- 没有向公网开放 VNC，也没有新增 NAS 防火墙放行规则。
- `127.0.0.1:6081` 只指当前电脑；不能拿这个地址直接在另一台电脑或手机访问。
- 当前服务进程 PID 为 `98240`，仅用于本次交接定位，重启后会变化。
- 若显示 `Connection lost`，先确认 VM 在运行，再刷新整个浏览器页面。已观察到刷新能够恢复连接；自制页面的重连按钮仍需回归测试。
- 这套浏览器服务尚未注册为 Windows 服务或开机启动项。

需要重新启动本地控制台时，在当前电脑 PowerShell 执行：

```powershell
& 'G:\workspace_2\虚拟机测试环境\etgm-steam-lab\start-console.ps1'
```

如启动脚本提示端口已占用，不要直接杀死不明进程。先核对监听进程及以下日志：

```text
G:\workspace_2\虚拟机测试环境\etgm-steam-lab\private\console.stdout.log
G:\workspace_2\虚拟机测试环境\etgm-steam-lab\private\console.stderr.log
```

## 4. 用户接下来如何安装

### 4.1 先决定是否使用现有应答盘

**重要：`sdc` 已挂载含 `autounattend.xml` 的应答盘。启动 Windows 安装程序后，它可能直接开始无人值守安装并清空虚拟机的 Disk 0。**

当前 Disk 0 应为本次创建的唯一 80 GiB 系统盘，没有把 NAS 实体数据盘直通给虚拟机。安装前仍应核对设备列表；不要向该虚拟机添加需要保留数据的可写磁盘。

现有应答文件计划执行：

1. 在虚拟 Disk 0 上创建 EFI、MSR、Windows 分区。
2. 安装 Windows 11 Pro。
3. 创建本地 `EtgmTester` 管理员账户，使用随机密码。
4. 配置该账户自动登录，当前应答文件的 `LogonCount` 为 `1000`。
5. 首次登录执行 `Bootstrap.ps1`，安装 QEMU Guest Agent、注册桌面执行器、安装 Steam。

这些步骤是**脚本的设计行为，不是已完成记录**。选择 Pro 版本的安装键不提供 Windows 激活或许可证。

如果希望完全手动安装而不让应答文件接管，先在 NAS SSH 中弹出应答盘：

```bash
sudo virsh change-media etgm-steam-win11 sdc --eject --live --config
```

这只弹出本虚拟机的应答光盘，不删除文件。之后按正常 Windows 安装流程操作。手动安装也不会自动获得上述 agent 控制通路，后续需要单独配置。

### 4.2 从 Windows 安装光盘启动

当前浏览器画面为：

```text
Press any key to boot from CD or DVD......
BdsDxe: No bootable option or device was found.
BdsDxe: Press any key to enter the Boot Manager Menu.
```

这是首次没有及时响应光盘启动提示，空白系统盘又没有操作系统造成的。

1. 点击虚拟机画面，使键盘输入进入虚拟机。
2. 按键进入 UEFI Boot Manager，选择 Windows 安装光盘对应的 DVD 启动项。多个 DVD 项中，Windows ISO 对应 libvirt 的 `sdb`；不要选应答盘或驱动盘。
3. 若再次出现 `Press any key...`，及时按键启动安装。
4. 若留着应答盘，观察无人值守安装是否正常推进；若已弹出，应按 Windows 界面完成手动安装。
5. 安装过程中会重启。Windows 已经写入系统盘后，应让它从系统盘继续，**不要再次进入会擦除 Disk 0 的无人值守安装**。

如果无法从当前 UEFI 界面重新选择启动项，可在 **确认仍未开始安装、没有写盘任务** 的当前阶段，用 NAS SSH 重置这一台 VM，然后立即在浏览器响应光盘启动提示：

```bash
sudo virsh reset etgm-steam-win11
```

`reset` 是强制重置；不要在安装写盘、更新或正式测试过程中使用。

如安装器报告 TPM、CPU、固件或应答文件错误，保留完整错误画面。不要运行旧脚本绕过检查、禁用安全功能或覆盖已有系统盘来尝试恢复。

### 4.3 安装完成后

1. 确认能进入桌面且有网络。
2. 如果使用应答盘，检查 `C:\EtgmAgent\bootstrap.log`、`bootstrap-error.txt`、`ready.json`，不要仅凭 Steam 图标判断引导成功。
3. 如果是完全手动安装，先完成系统安装即可，后续 agent 再接入 QEMU Guest Agent 和桌面任务执行器。尽量记录实际使用的 Windows 用户名；当前脚本写死了 `EtgmTester`，需要与真实用户一致。
4. 在浏览器显示的虚拟机桌面内，由用户登录 Steam **账号 B**，完成 Steam Guard。不要把宿主账号 A 的登录文件复制到 VM。
5. 完成后告知 agent：“Windows 已安装，Steam B 已登录”，并说明是否使用现有应答盘、是否改过 VM 名称/配置。

当前自动登录让 VM 可在重启后无人值守执行桌面任务，也意味着有权访问控制台或磁盘的人能够进入桌面。这是测试环境的明确取舍，不代表通用安全基线。不要把已登录 Steam 的磁盘或快照公开分享。

## 5. 已创建文件与敏感信息

所有本次本地工具放在独立目录，未修改零售游戏 DLL、AppID 或游戏存档：

```text
G:\workspace_2\虚拟机测试环境\etgm-steam-lab\
```

| 文件 | 用途与状态 |
| --- | --- |
| `nasctl.py` | SSH/SFTP、QGA 命令、客体文件上传；SSH 主机密钥按当前 `known_hosts` 校验 |
| `secrets_store.py` | Windows 当前用户 DPAPI 加密存储 |
| `prepare.py` | 生成应答文件和 VM XML；不是恢复已有 VM 的脚本 |
| `provision.sh` | 创建新域和新系统盘；已执行，不应重复用于现有 VM |
| `guest\Bootstrap.ps1` | 计划在首次登录安装 QGA/Steam、注册任务；未实测 |
| `guest\Worker.ps1` | 计划在 Steam 所在桌面会话运行测试；未实测 |
| `guest\SteamSetup.exe` | 已验证 Valve 签名，未在客体安装 |
| `console.py`、`console.html` | 本地浏览器控制台与 SSH 隧道；已连通 |
| `start-console.ps1` | 隐藏窗口启动本地控制台；已执行 |
| `novnc\` | 下载的 noVNC v1.7.0 |
| `private\boot.png` | 已保存的 UEFI 启动画面 |

本地 Python 脚本已通过 `py_compile`；两份客体 PowerShell 脚本已通过语法解析。这不是客体功能通过的证据。

敏感材料：

- `private\credentials.dpapi` 内含 NAS 连接密码以及本次生成的 Windows/VNC 密码，使用当前 Windows 用户 DPAPI 加密。
- `private\` 已关闭继承，限制为当前用户、SYSTEM 和 Administrators。
- `private\generated\autounattend.xml` 含 Windows 明文安装凭据；`domain.xml` 含 VNC 密码。
- NAS 上 `seed/autounattend.xml`、`seed.iso` 也含 Windows 安装凭据；`domain.xml` 含 VNC 密码。已限制文件/目录权限，但它们不是“无秘密”的公共构建产物。
- **不要把 `private\`、应答盘、带密码的 XML、登录后的 VM 磁盘提交到仓库、公开日志或附件。**
- 安装后应检查应答文件残留并移除不再需要的凭据副本；该清理尚未执行。

本次工具未沿用旧 `build_answer.py`：旧脚本有关闭 UAC、防火墙、Defender 和更新的逻辑。本次引导没有这些禁用操作。

## 6. 已遇到的问题和未清理项

### 网络方案变更

曾创建专用 libvirt NAT 网络 `etgm-steam-nat`，启动时失败：

```text
iptables v1.8.9 (nf_tables): table `filter' is incompatible, use 'nft' tool.
```

未尝试切换 NAS 全局 iptables 后端、清空规则或修改现有网桥。该失败网络定义已经移除，VM 改为 QEMU user-mode NAT。

交接时 `virsh net-list --all` 仅列出原有 `default`，状态为 `inactive`。没有因此启用默认 NAT。

当前虚拟机出网、Steam 登录、P2P 路由均仍待客体安装后验证。后续日志必须记录 `network=user-mode NAT`；不能据此声称验证了真实跨公网 NAT 或 SDR。

### 临时检查挂载

原始 Windows ISO 还以只读 loop mount 挂在 NAS：

```text
/vol1/vms/etgm-steam-lab/install-mount
```

这是为了检查 ISO 内的 UEFI 文件，不是虚拟机实际使用的光盘源。检查已经确认 ISO 内存在 `efisys_noprompt.bin`，**但未重制镜像，也未继续执行该替代安装路线**。

无人使用这个检查目录时，可在 NAS 清理该挂载：

```bash
sudo umount /vol1/vms/etgm-steam-lab/install-mount
```

不要删除原始 ISO 或覆盖 VM 系统盘。不要运行旧环境中的 remaster/清理脚本。

### 不要盲目重跑生成/部署

`provision.sh` 会拒绝覆盖现有域或现有系统盘；应通过 libvirt 继续使用已经创建的 VM。

最新实际设备状态以 `virsh domblklist` 为准。`prepare.py` 生成的初始 XML 保留了空 `sdd` 光驱，而本次在创建后已热插入 VirtIO ISO；重新生成并覆盖域配置可能丢失后续修改。它还保留了未使用的旧 NAT XML 生成片段，不应当作当前网络配置依据。

## 7. 后续 agent 自动测试路线

目标是：**除用户登录 Steam/处理验证外，由 agent 负责投递、执行、故障注入、收集和判定测试。**

### 阶段 A：先验收控制通路

- [ ] 确认用户实际安装方式、Windows 用户名、已登录的 Steam 身份，避免覆盖手动改动。
- [ ] 在客体安装并验证 VirtIO serial 驱动、QEMU Guest Agent 服务。
- [ ] 通过 NAS `virsh qemu-agent-command` 验证 `guest-ping`、读写测试目录、执行一个无副作用命令。
- [ ] 核对 Windows 防火墙、Defender、Windows Update 仍启用；检查 TPM、安全启动及系统版本。
- [ ] 安装/验证 `EtgmSteamInteractiveWorker` 任务，确认它与 Steam 位于同一用户、同一个非零桌面 Session ID。
- [ ] 核对桌面用户对 `C:\EtgmAgent` 的必要目录权限，不能仅以 SYSTEM 执行成功判断桌面 worker 可用。
- [ ] 用一个小型烟雾测试程序验证任务接收、SHA-256 校验、stdout/stderr、退出码、超时和重复任务处理。
- [ ] 验证重启后 Windows 桌面、Steam 和 worker 的恢复行为；Steam Guard 或重新登录仍交给用户。
- [ ] 安装完成后弹出安装/应答介质，处理凭据残留；不要破坏必要的用户登录状态。

设计上的执行链：

```text
Agent（当前电脑）
  -> SSH/SFTP 到 NAS
  -> libvirt / QEMU Guest Agent
  -> 文件投递至 C:\EtgmAgent
  -> 以已登录用户身份运行的桌面 worker
  -> 测试 EXE
  -> JSON 结果 + stdout/stderr
  -> Agent 收集并判定
```

QGA 的 Windows 服务执行通道用于管理和文件投递；**不要直接把 Session 0 中运行的 Steam 测试当成用户桌面 Steam 环境**。

worker 当前读取 `C:\EtgmAgent\jobs\*.json`，设计字段为：

```json
{
  "executable": "C:\\EtgmAgent\\tools\\example.exe",
  "sha256": "<实际 EXE SHA-256>",
  "workingDirectory": "C:\\EtgmAgent\\tools",
  "arguments": "<由目标程序支持的实际参数>",
  "timeoutSeconds": 120
}
```

这只是控制通路格式示意，不代表 `example.exe` 或双账号测试宿主已经存在。结果计划写入 `results`；任务移入 `running` / `completed`。尚需测试原子投递、结果持久化、异常恢复以及超时子进程清理。

### 阶段 B：补齐真实双账号 managed 测试宿主

- [ ] 重新检查当前仓库进度。上次检查的 `run_probe_host.py` 和 C++ probe 不是完整的双账号 managed host/join 入口。
- [ ] 复用产品 `SteamSocketsTransport` 与真实 native bridge/loader，不能另写一套相似客户端替代产品路径。
- [ ] 实现 host/join、远端 SteamID、virtualPort、run ID、日志目录、超时等受控入口。
- [ ] 明确拒绝相同 SteamID、错误 AppID、不同 bridge hash/ABI/协议或版本。
- [ ] 生成同版本独立 AppID 480 包，在宿主 A 和 VM B 各放一份；不要修改零售 EtG 的 AppID 或 DLL。
- [ ] 加入可机器读取的分步骤结果和退出码，失败、超时、阻塞不能都输出 PASS。

此阶段尚未实现；本轮只准备了虚拟机和控制脚手架。

### 阶段 C：全自动双端执行

- [ ] 在确认不打断宿主现有 Steam 游戏后，agent 启动 A 端 listener 和 B 端 join。
- [ ] 记录不同 SteamID、相同 AppID 480、模块路径、DLL hash、ABI、协议、run ID。
- [ ] 执行首次连接、按身份 accept、四 lane 收发、大分片负载及对账。
- [ ] 执行 B 断开/重连、旧 token 失效、重复连接、循环资源回收。
- [ ] 收集双方日志、连接状态、SDK 发送结果、队列与资源计数；区分 SDK ACK 和应用层 Applied。
- [ ] 先完成无损网络基线，再采用只作用于测试进程/VM 的受控故障注入；不要误断 NAS 的 SSH/宿主网卡。
- [ ] 记录实际 route；未知就写 unknown，不把 NAT 或 relay 初始化视为已走 SDR。

宿主 A 和 NAS B 虽是不同物理机，仍在同一局域网，通常共享公网出口；不能用这轮通过替代跨公网或四端验收。

### 阶段 D：完整游戏验证，独立验收

- [ ] 确认账号 B 的有效 EtG 访问许可和两端相同游戏/Mod 版本。
- [ ] 先实测 VM 图形和输入；当前模拟 VGA 不构成游戏可玩性保证。
- [ ] 补齐 agent 可驱动的真实游戏场景、观察点与明确断言，不能只依赖网络宿主通过。
- [ ] 在 AppID 311690 下验证大厅、开局、楼层、基线安装、掉线恢复和离开。
- [ ] 独立补四端、公网 NAT/SDR、弱网和性能门。

## 8. 接手时的只读检查命令

先在当前电脑连接 NAS：

```powershell
ssh -p 22 1755964223@192.168.5.4
```

在 NAS 中分别执行：

```bash
sudo virsh dominfo etgm-steam-win11
sudo virsh domblklist etgm-steam-win11 --details
sudo virsh domiflist etgm-steam-win11
sudo virsh net-list --all
sudo virsh qemu-agent-command etgm-steam-win11 '{"execute":"guest-ping"}'
```

当前未安装系统时，最后一条预计不能成功，这不是新的回归。QGA 安装后成功返回才构成通路证据。

如果 NAS 重启后 VM 是关闭状态，只需启动现有域，不要重建：

```bash
sudo virsh start etgm-steam-win11
```

## 9. 当前验收口径

| 项目 | 结论 |
| --- | --- |
| NAS 硬件与 KVM 能力检查 | 已完成 |
| 原始 Win11 本地/NAS 文件一致性 | 已通过 SHA-256 比对 |
| 独立虚拟机创建与启动 | 已完成 |
| 浏览器可见 UEFI 画面 | 已确认 |
| Windows 安装 | 未开始，由用户接手 |
| Steam B 安装与登录 | 未完成 |
| QGA 管理通路 | 已配置虚拟串口，客体安装/验证未完成 |
| 桌面 worker | 脚本已写，客体运行未验证 |
| 全自动 managed 双账号测试程序 | 尚需实现/重新检查仓库 |
| 真双账号、完整游戏、四端、公网弱网 | 均未通过本轮验收 |
