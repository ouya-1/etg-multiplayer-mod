# 挺进地牢四人联机 Mod

已有四人会话、IP/Steam联机、大厅与原生前厅、独立探索、战斗奖励、环境交互、倒地救援、重连和HUD/结算实现。**全部玩家可见机制与效果同步仍未完成**；有代码不等于全流程验收。

## 最新下载

[v0.151.0测试版 / 协议151](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.151.0)（2026-11-01）：

- [插件包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.151.0/EtG-Multiplayer-v0.151.0-20261101.zip)：已有BepInEx环境，只替换 `BepInEx/plugins/EtgMultiplayerMod.dll`。
- [整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.151.0/EtG-Multiplayer-v0.151.0-full.zip)：含BepInEx及原生桥，首次安装解压到游戏根目录。

所有端须同为协议151。原四文件升级包已被双包替代；本机正式插件没有自动升级。已知失败/partial与累计变化见[发布说明](docs/current/RELEASE-v0.151.0.md)，不把测试版发布当产品终验。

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
