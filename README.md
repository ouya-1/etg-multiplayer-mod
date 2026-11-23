# 挺进地牢四人联机 Mod

已有四人会话、IP/Steam联机、大厅与原生前厅、独立探索、战斗奖励、环境交互、倒地救援、重连和HUD/结算实现。**全部玩家可见机制与效果同步仍未完成**；有代码不等于全流程验收。

## 最新下载

[v0.336.0测试版 / wire255、兼容代336](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.336.0)（2026-11-23）：

- [EtG-Multiplayer-v0.336.0-full-20261123.zip 整包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.336.0/EtG-Multiplayer-v0.336.0-full-20261123.zip)：第一次安装用，解压到游戏根目录；会覆盖同名Doorstop配置，自定义过请先备份。
- [插件升级包](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.336.0/EtG-Multiplayer-v0.336.0.zip)：已有BepInEx环境，将根DLL和 `etgm_native` 目录一起复制到 `BepInEx/plugins/`，两样都要换。

简单说：这版包含五项审查修复与另两项表现同步（特殊弹药/枪械表现、双持副枪动画、枪口VFX、主动道具回执与伤害充能、Superhot除零、同伴跟随、环绕体与网格分片、着火粒子装箱、胶带魔灯、投枪撤回与DropInfo缩放，以及DisplacerBeast真身与镜像受击淡化）。所有端必须同为0.336.0，不能只凭内包byte255判兼容。[累计说明](docs/current/RELEASE-v0.336.0.md)用大白话覆盖335到336的全部合入和没修完的部分。551源和上一版桥编译/检查、双包实际下载及独立复验通过；源码已合入，真实Steam/Unity/全流程实机未验，旧失败保留。本版沿用HCP16/CJ17/NPC2，HCP15旧检查点不能直接续局；降级须全员恢复旧插件、桥及升级前资料。本机正式安装仍271。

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
