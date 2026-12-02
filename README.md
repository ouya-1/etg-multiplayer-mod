# 挺进地牢四人联机 Mod

已有四人会话、IP/Steam联机、大厅与原生前厅、独立探索、战斗奖励、环境交互、倒地救援、重连和HUD/结算实现。**全部玩家可见机制与效果同步仍未完成**；有代码不等于全流程验收。

## 最新下载

[v0.388.6 正式发布 · 2026-12-03](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.388.6)。**联机的所有玩家都要用 0.388.6**（兼容代 **`388`**、玩法内包字节 **`255`**）；兼容代仍为 `388`，原生网络桥接为 **ABI 5（`2026120301`）**（与 `0.388.5` 相同）。

- **第一次安装**：下载[整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.6/EtG-Multiplayer-v0.388.6-full-20261203.zip)，退出游戏后解压到含 `EtG.exe` 的目录。整包会覆盖 `doorstop_config.ini`，自定义过请先备份。
- **已有 BepInEx**：下载[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.6/EtG-Multiplayer-v0.388.6.zip)。退出游戏，如从 **`v0.388.4` 或更早版本升级**，**务必把包里的 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录一起替换到 `BepInEx/plugins/`**——千万不要只换 DLL（原生桥已于 `v0.388.5` 升级至 **`2026120301`**，不换 `etgm_native/` 会被旧桥检查拦住，无需替换外部加载器）；从 `v0.388.5` 升级可同样覆盖更新。

[本版大白话说明](docs/current/RELEASE-v0.388.6.md)（[上一版 v0.388.5 说明](docs/current/RELEASE-v0.388.5.md)）介绍了这次 **`v0.388.6`** 的主要性能优化（`#2109` / PR `#2110`）：
- **用上社区“去私有化（Publicized）”游戏程序集 + 六大热点模块全面去掉运行时反射与装箱**：以前联机模组在每帧同步队友影子/枪械方位、美杜莎弹幕弧线、锻造锤机关、Boss 入场与直升机、过去关卡和百余类地图机关/宝箱/炮台时，都要反复走“字符串查表反射 + 装箱”才能摸到游戏内部变量，既费 CPU 又涨堆内存。本版接入社区 Publicized `Assembly-CSharp.dll`（配可移植 `Mono.Cecil` 自动转换兜底）与 `IgnoresAccessChecksTo`，把 6 个最高频热点文件改成直接读写原生字段和直接调用方法，大幅减少无谓性能损耗。已通过全量编译、Mono.Cecil 零反射 IL 复核、18 套离线/Harmony/原生回归以及同机双开 3,120 帧战斗实测（零异常，稳态战斗主/客机 Mod 堆分配分别从 `9.0–9.9 / 7.1–7.5 KB/帧` 降至 `8.5–9.4 / 6.6–6.8 KB/帧`，尾段分配归零）。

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
| [开发与发版工作流](docs/current/WORKFLOW_PLAYBOOK.md) | 多 Agent 审校、Publicized 去反射、双开实机与发版 SOP |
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
