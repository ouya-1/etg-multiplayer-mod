# 挺进地牢四人联机 Mod

已有四人会话、IP/Steam联机、大厅与原生前厅、独立探索、战斗奖励、环境交互、倒地救援、重连和HUD/结算实现。**全部玩家可见机制与效果同步仍未完成**；有代码不等于全流程验收。

## 最新下载

[v0.388.5 正式发布 · 2026-12-03](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.388.5)。**联机的所有玩家都要用 0.388.5**（兼容代 **`388`**、玩法内包字节 **`255`**）；兼容代仍为 `388`，原生网络桥接已升级至 **ABI 5（`2026120301`）**，请主机与客机同步升级。

- **第一次安装**：下载[整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.5/EtG-Multiplayer-v0.388.5-full-20261203.zip)，退出游戏后解压到含 `EtG.exe` 的目录。整包会覆盖 `doorstop_config.ini`，自定义过请先备份。
- **已有 BepInEx**：下载[插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.388.5/EtG-Multiplayer-v0.388.5.zip)。退出游戏，**务必把包里的 `EtgMultiplayerMod.dll` 和整个 `etgm_native/` 目录一起替换到 `BepInEx/plugins/`**——千万不要只换 DLL（本次 ABI 5 原生桥已由 `2026112704` 升级为 **`2026120301`**，不换 `etgm_native/` 会被旧桥检查拦住，无需替换外部加载器）。

[累计说明与已知限制](docs/current/RELEASE-v0.388.5.md)用大白话讲清了这次 `v0.388.5` 的两大类改进（[上一版 v0.388.4 说明](docs/current/RELEASE-v0.388.4.md)）：
1. **彻底整治特定楼层卡顿与掉帧**：修好 1.5 层下水道（以及冰/火/电射线、喷火机关、墙魔 Boss 房等类似场景）在没有地面液体变化时狂发空数据包、找不到隐蔽机关就疯狂扫描整张地图、部分重试队列死活不肯放手、以及全层未碰过的火把木桶每 0.75 秒反复广播的问题，减少大量后台“白打工”，不再把客户端网络拖成高延迟。
2. **修复一批隐藏极深的恶性卡关、丢效果与漏水漏洞**：让客机普通子弹的冰冻/燃烧/中毒/退化等附带效果不再神秘消失；修好进 Boss 房瞬间有人倒地全队卡死、鼠王拳击丢一包就永久站桩、自动 NPC 对话卡死、各种异常后整局状态锁死，以及过去关/续局等待退不出；堵住 1 把钥匙连点开双锁与红心存心异常校验漏洞，防止客机崩溃重连后主动道具序号撞车吞掉全队回血，修好 `iBomb` 提前引爆龙枪火箭与快速清房漏充能；同时清掉长局联机的贴图材质/对象内存泄漏、高频音效反射分配，并加固 Steam 原生网络桥接的退出与防崩保护。已通过全量编译、全套离线/Harmony/原生回归以及同机双开 3,120 帧实机战斗与 Steam 真实连通检验。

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
