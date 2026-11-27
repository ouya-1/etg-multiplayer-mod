# 挺进地牢四人联机 Mod

已有四人会话、IP/Steam联机、大厅与原生前厅、独立探索、战斗奖励、环境交互、倒地救援、重连和HUD/结算实现。**全部玩家可见机制与效果同步仍未完成**；有代码不等于全流程验收。

## 最新下载

[v0.378.0 测试版 · 2026-11-26](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.378.0)。**联机的所有玩家都要用 0.378.0**；348 和 378 的内包字节都是 255，但兼容代不同，不能混用。

- **第一次安装**：下载[整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.378.0/EtG-Multiplayer-v0.378.0-full-20261126.zip)，退出游戏后解压到含 `EtG.exe` 的目录。整包会覆盖 `doorstop_config.ini`，自定义过请先备份。
- **已有 BepInEx**：下载[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.378.0/EtG-Multiplayer-v0.378.0.zip)。本版重建了原生桥；退出游戏，把 `EtgMultiplayerMod.dll` 和整个 `etgm_native` 目录一起换到 `BepInEx/plugins/`，不要只换 DLL。

从 348 升级前请备份旧插件、桥和恢复资料：本版主机检查点为 HCP17，客机日志为 CJ18，NPC 日志仍为 NPC2；降级须全员恢复旧版及升级前资料。[累计说明与已知限制](docs/current/RELEASE-v0.378.0.md)列出了老鼠层、过去关卡、Boss、道具与界面等变化。双包已经发行并下载复验，未作 Unity/Steam 或全流程实机验收。

## 默认 Sockets 测试候选（#1926，未发行）

上面的 **v0.378.0 下载仍默认 LegacyP2P**。以下说明只适用于默认切换候选，不要把 378 的旧桥拷进候选，也不要把两版混用。

- **正常启动：** Steam 启动选项留空即选 Sockets（`t=sns2`），无须加参数。公开房禁用 ICE；只在好友房且实际对端为好友时才允许 ICE。预测 Ping 不代表已经连上，也不证明这次连接走了哪条线路。
- **提示缺桥或旧桥：** 退出游戏。已有 BepInEx 的安装，从同一候选的插件升级包把 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 一起复制到 `BepInEx/plugins/`。确认 `etgm_native/` 里同时有 `etgm_steamnet_bridge.dll` 和 `etgm_steamnet_bridge.dll.build.txt`，然后重启。全新安装用同一候选的整包，解压到含 `EtG.exe` 的目录。不要只补文本文件，也不要用另一个版本的桥。
- **确需旧后端：** 全队退出游戏，在 Steam → 属性 → 启动选项填写 `-etgm-steam-backend p2p`，再重开**非公开房**（`t=p2p1`）。删除该选项并重启即可回到 Sockets。游戏不会因缺桥、连不上或掉线而自动改用 P2P；选择 IP/UDP 是另一个独立入口。旧 `sns1`、`sns2` 和 `p2p1` 房不能混连，能在浏览器看见不表示能加入。

## 新会话入口

工作目录是游戏安装目录下的 `multiplayer_mod`；Gitea私有仓库为上面的发布页所属仓库。

**开场只读**父目录/项目AGENTS、[当前Goal](docs/current/NEXT_GOAL.md)、[短状态](docs/current/PROJECT_STATUS.md)。先检查本地差异、fetch origin并读取Gitea实时待办；专题证据按当前任务读取，不展开历史全文。

| 按需文档 | 内容 |
|---|---|
| [开发验证](docs/current/DEVELOPMENT.md) | 构建、测试与本地依赖 |
| [Gitea协作](docs/current/GITEA_WORKFLOW.md) | API、明确路径提交与同步 |
| [文档导航](docs/README.md) | 专题与授权入口 |
| [Git历史](docs/history/INDEX.md) | 已退役文档与旧接续，只读查询 |

Git不包含游戏/BepInEx程序集、SDK、存档配置、生成二进制或大型测试输出。V47是历史接管检查点，不是最新版本；旧统计不作整体完成率。

只编译，不部署/启动游戏（PowerShell7，禁profile）：

```powershell
New-Item -ItemType Directory -Path build -Force | Out-Null
.\build_and_run.ps1 -BuildOnly
```

原生测试、正式部署和发布分别记账。每个小任务更新Issue与短状态，只提交审过的明确路径，正常同步核对远端；无后台自动上传保证。
