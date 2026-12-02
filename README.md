# 挺进地牢四人联机 Mod

已有四人会话、IP/Steam联机、大厅与原生前厅、独立探索、战斗奖励、环境交互、倒地救援、重连和HUD/结算实现。**全部玩家可见机制与效果同步仍未完成**；有代码不等于全流程验收。

## 最新下载

[v0.388.3 正式发布 · 2026-12-02](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.388.3)。**联机的所有玩家都要用 0.388.3**（兼容代 **`388`**、玩法内包字节 **`255`**）；兼容代仍为 `388`，本版在弹幕池化/减卡、主线程防冻结、内存防 GC 与长局流量上做了大幅减负，请主机与客机同步升级。

- **第一次安装**：下载[整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.3/EtG-Multiplayer-v0.388.3-full-20261202.zip)，退出游戏后解压到含 `EtG.exe` 的目录。整包会覆盖 `doorstop_config.ini`，自定义过请先备份。
- **已有 BepInEx**：下载[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.3/EtG-Multiplayer-v0.388.3.zip)。退出游戏，把包里的 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录一起换到 `BepInEx/plugins/`，不要只换 DLL（当前使用 ABI 5 原生桥 `2026112704`，无需单独降级/替换外部加载器）。

[累计说明与已知限制](docs/current/RELEASE-v0.388.3.md)用大白话讲清了这次 `v0.388.3` 的全面流畅度升级（[上一版 v0.388.2 说明](docs/current/RELEASE-v0.388.2.md)）：满屏敌弹/激光/残影/爆炸特效自动降频合并池化、去掉每帧重算全层地图哈希与每 2.5 秒全堆扫隐藏层机关、静止代理刚体和门锁不再乱触发重扫、日志改为缓冲写入且砍掉 ~85% 冗余字节、收包缓冲池不再开局 2 秒卡死、没人拿超热表/血围巾/反射道具就停发空转包，并大幅压低过去场景、Boss 子部件、陷阱搜索和音频 ACK 开销。双包已通过完整编译、回归测试、双开实机对比与离线打包校验。

## 默认 Steam Sockets 使用说明（v0.383.0 起）

- **正常启动：** Steam 启动选项留空即选 Sockets（`t=sns2`），无须加参数。公开房禁用 ICE；只在好友房且实际对端为好友时才允许 ICE。预测 Ping 不代表已经连上，也不证明这次连接走了哪条线路。
- **提示缺桥或旧桥：** 退出游戏。已有 BepInEx 的安装，从 v0.383.0 插件升级包把 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 一起复制到 `BepInEx/plugins/`。确认 `etgm_native/` 里同时有 `etgm_steamnet_bridge.dll` 和 `etgm_steamnet_bridge.dll.build.txt`，然后重启。全新安装用 v0.383.0 整包，解压到含 `EtG.exe` 的目录。不要只补文本文件，也不要用 378 或其他版本的旧桥。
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
