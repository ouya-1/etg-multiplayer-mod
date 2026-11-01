# 挺进地牢四人联机 Mod

这是已经持续开发数周的联机 Mod，不是从 V1 才开始的项目。当前接管基线为
**v0.9.6 / protocol 131 / V47**，已部署并打包；整体“全部玩家可见机制与效果同步”
目标仍未完成。V1-V47 是最近一轮增量修复与验收记录。

## 最新测试版

[v0.151.0 / 协议151](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.151.0)（2026-11-01）已发布，双包与累计清单已补齐。
- [插件包：已有环境只替换 DLL](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.151.0/EtG-Multiplayer-v0.151.0-20261101.zip)。
- [整包：首次安装，解压到游戏根目录](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/download/v0.151.0/EtG-Multiplayer-v0.151.0-full.zip)，包含 BepInEx 5.4.22、加载器和原生桥。
所有联机端必须一起升级。完整变化见[自 v0.143.1 起的累计发布说明](docs/current/RELEASE-v0.151.0.md)；原四文件升级包已被上述双包替代，不再作为推荐下载。
这是保留已知缺口的测试版；蛇王死亡终帧、同序列取证及像素/整体产品仍未验收，本机正式插件未自动替换。
安装与边界详见[发布台账](docs/current/RELEASES-LEDGER.md)。V47仍是历史接管基线，不是最新下载版本。

## 从这里开始

| 需要了解的内容 | 入口 |
| --- | --- |
| 整体进度、已有功能、证据强度和剩余风险 | [当前项目状态](docs/current/PROJECT_STATUS.md) |
| 每个新会话自动读取 Gitea 进度后接续 | [通用 Goal 提示词](docs/current/NEXT_GOAL.md) |
| 提交、推送、Issue 和发布流程 | [Gitea 协作规则](docs/current/GITEA_WORKFLOW.md) |
| 全部文档怎么找、哪些属于历史 | [文档导航](docs/README.md) |
| 数周开发历史与已退役文档 | [Git 历史入口](docs/history/INDEX.md) |
| 本次整理、归档和上传的核验结果 | [迁移记录](docs/current/MIGRATION_REPORT.md) |
| 当前构建与测试边界 | [开发验证入口](docs/current/DEVELOPMENT.md) |
| 清理结果与每轮测试清理规则 | [存储清理](docs/current/STORAGE_CLEANUP.md) |

Gitea 私有仓库：<http://192.168.5.4:51873/admin/etg-multiplayer-mod>

后续在 Orca 的 **`multiplayer_mod` 项目、现有 `main` 工作树**中开新 Codex 会话。
路径就是本游戏目录下的 `multiplayer_mod`，不需要搬文件。
旧 `Enter the Gungeon` 项目保留历史会话和游戏环境，不再作为新开发主入口。

[V47 测试版与校验文件](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.9.6-p131-v47)
已上传并下载回读核验。完整开发仍由
[#4](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4)追踪，
管理迁移收尾记录在 [#16](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/16)。

## 项目边界

- 已有四人会话、IP/Steam 联机、大厅与原生前厅、独立探索、战斗与奖励、
  环境交互、倒地救援、重连与主机楼层检查点、HUD 与结算等实现。
- “有代码”“离线通过”“同机多进程通过”“真实 Steam 反馈”和
  “真实异地四人连续通关”是不同证据，不能互相替代。
- 旧清单的 59/59、旧 83 项中的 16 项接受、V47 的断言数与八组未关闭状态，
  不是同一个分母，不能换算为整个项目的完成率。
- 当前开发只从 V47 或后续合法检查点继续。九月和十月初旧计划已经退役，
  不再继承其待办；此前实现和已接受结论仍然有效。
- 源码、工具、历史文档和轻量台账入 Git。游戏文件、存档、个人配置、密钥、
  SDK 私有文件和大型实跑/审计原始数据不入 Git；发行包通过 Release 管理。

## 本地构建与同步

仓库须位于合法游戏安装目录下的 `multiplayer_mod`。构建依赖游戏/BepInEx 的
本地程序集和 C# 5 编译环境；Steam 原生桥另需匹配的 SDK 165 与 MSVC。
Git 克隆不包含这些第三方文件。

使用 PowerShell 7，禁用 profile。只编译、不部署和启动游戏：

```powershell
New-Item -ItemType Directory -Path build -Force | Out-Null
.\build_and_run.ps1 -BuildOnly
```

完成一个小任务后，核对差异，更新对应 Issue，再提交明确审核过的路径：

```powershell
.\tools\sync_gitea.ps1 -Message "修复说明，refs #对应编号" -Paths @(
    "src/实际修改的文件.cs",
    "tests/对应测试",
    "docs/current/PROJECT_STATUS.md"
)
```

这里没有后台自动上传器。只有同步命令成功且远端提交号核对一致，才能记录为
“已同步”。NAS 不可用时明确记录待推送提交，不得声称已上传。

旧计划和重复进度文件已实际删除，原文通过 [Git 历史与恢复映射](docs/history/INDEX.md)
查阅。仅 21 份仍被旧审核测试读取的文件保留为固定 fixture，不是当前任务。
`local` 仅保留开发必需文件，已退役测试输出不保证原样恢复，也不另存整套压缩副本。
