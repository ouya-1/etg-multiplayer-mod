# 挺进地牢四人联机 Mod

已有四人会话、IP/Steam联机、大厅与原生前厅、独立探索、战斗奖励、环境交互、倒地救援、重连和HUD/结算实现。**全部玩家可见机制与效果同步仍未完成**；有代码不等于全流程验收。

## 最新下载

[v0.325.0测试版 / wire255、兼容代325](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.325.0)（2026-11-20）：

- [EtG-Multiplayer-v0.325.0-full-20261120.zip 整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.325.0/EtG-Multiplayer-v0.325.0-full-20261120.zip)：含BepInEx及新版原生桥，首次安装解压到游戏根目录；会覆盖同名Doorstop配置，自定义过请先备份。
- [插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.325.0/EtG-Multiplayer-v0.325.0.zip)：已有BepInEx环境，将根DLL和 `etgm_native` 目录一起复制到 `BepInEx/plugins/`，本版必须同时更新桥。

所有端必须同为0.325.0，不能只凭内包byte255判兼容。[累计说明](docs/current/RELEASE-v0.325.0.md)覆盖321以来鼠层/纹章/菜单、战斗与生命周期、Steam性能修复。544源和当前桥编译、双包实际下载及独立复验通过；真实Steam帧率/Unity/全流程未验，旧失败保留。325不接受321的HCP15主机检查点；降级须恢复旧插件、桥及升级前恢复资料。本机正式安装仍271。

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
