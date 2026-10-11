# 本地整理与 Gitea 迁移记录

日期：2026-10-11，Asia/Shanghai。本文记录管理迁移，不是新一轮产品修复或实机验收。

## 整理范围

- 根目录 README 变成唯一主入口；PROGRESS、PROJECT_STATUS 变成简短导航。
  GOAL 保留 83 个旧任务编号、顺序及 16 项原关闭状态，避免破坏既有门禁。
- 9 份根目录旧文档的原字节已归档，逐一校验 SHA256。
  [清单](../history/root-status/archive-manifest.json)记录原路径、归档路径和历史重放要求。
- 新中文状态、接续 Goal、协作规则和本记录集中在 `docs/current`。
  324 份历史/专题文本通过[按阶段/主题目录](../history/INDEX.md)检索，
  不再把旧文里的“当前”当作现状。
- 五份 GOAL_HISTORY 根目录原件仍受测试/历史证据引用，因此保留原路径及原哈希。
  其他冻结台账、失败证据和历史提案也不移动或改写。
- 新同步工具、文档索引器与 Gitea API 助手均在 `tools`。
  日常提交用明确文件列表，不使用整盘监听或后台自动上传。

## 当前核验

| 核验 | 结果与边界 |
| --- | --- |
| 当前 287 个产品源码对 V47 manifest | 全部匹配；没有应用所有权候选或其他产品变更 |
| 新同步工具 Python 3.7 | 15 测试通过 |
| 新同步工具 Python 3.12 | 同样 15 测试通过 |
| 原 GOAL 审核兼容测试 | 128 检查通过；83 项、16 关闭保持一致 |
| 新入口本地链接 | 11 份入口文档中的 448 个链接均有效 |
| 私有仓库与认证 | 已创建并核验；凭据位于 Windows Credential Manager |
| API 路径限制 | 本仓库读取成功，其他仓库访问被拒绝 |
| 首轮暂存安全检查 | 2,328 文件、80,010,096 唯一 blob 字节通过；最终推送前还会重检 |
| 游戏、编译、正式部署 | 本次未执行 |

第一次同步工具测试的失败是 Python 3.7 清理 Windows 只读 Git 临时对象造成，
不是游戏测试失败。修复后两版 Python 均通过；旧工具输入和原始失败日志留在
`local/gitea-migration-20261011`。18 个可再生测试库共 285,466 字节；
删除命令在进程启动前被执行策略拒绝，没有删除任何文件，也未绕过限制。
[保留路径及重建输入](../../local/sync-implementation-20261009-084000/gitea-migration-cleanup-20261011.json)
已记入台账，这项小型缓存清理仍待允许时处理。

## Gitea 结构

仓库：<http://192.168.5.4:51873/admin/etg-multiplayer-mod>，私有，主分支 `main`。
中文追踪已导入 15 个 Issue，3 个记录已关闭、12 个工作项开放；
V47 既有发行物与远端文件回读正在核验，完成后补充结果。
首次导入前没有本地 Git 历史，所以只建立真实的当前基线提交，不伪造历史提交日期。

| 入口 | 用途 |
| --- | --- |
| [#1 数周实现历史](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1) | V1 以前的能力、交付与证据 |
| [#2 旧 83 项要求](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2) | 历史关闭状态和完整细则 |
| [#3 V1-V47 验收记录](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/3) | 已接受增量及发行边界 |
| [#4 完整目标](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4) | 后续全部同步工作的总入口 |
| [#5 所有权候选](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/5) | 优先复核但尚未合入 |
| [开放 Issue](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues?state=open) | #6-13 八组、#14 分母映射、#15 完整终验 |
| [里程碑](http://192.168.5.4:51873/admin/etg-multiplayer-mod/milestones) | 历史归档、V47 增量已关闭；全部同步终验开放 |

编号及导入时状态保存在 [追踪导入快照](gitea-tracking-import.json)。
后续以 Gitea 实时状态为准；关闭历史记录只表示归档完成，不表示原任务全部完成。

Git 与 Gitea REST 负责仓库、Issue、里程碑和 Release；Orca 负责本地仓库登记与后续会话。
不会把包含游戏、存档和 SDK 的父目录转成 Git，也不会关闭原 Orca 终端。

## 未上传边界

Git 保存源代码、维护工具、历史进度原文、文档素材和经过范围检查的轻量台账。
`build`、大型 `local` 审计/源冻结、数据库/缓存、原始游戏日志、个人配置/存档、
游戏/BepInEx 程序集和 SDK 私有头文件仍在本机。
已审核的 V47 ZIP 单独走 Release；不能把上传源码和进度称为全盘灾备。

克隆后构建需要匹配的合法游戏安装及 BepInEx，项目须处于原约定目录层级，
先创建 `build` 再运行 `build_and_run.ps1 -BuildOnly`。
完整旧审核重放需要未入 Git 的原始依赖；缺少它们时不能伪称重放通过。

## 后续规则

以后每个小任务都要结合 Issue、源绑定证据、中文文档和审查后的提交推进，
推送后核对远端 HEAD。NAS 故障明确记为 `UNSYNCED`，不能静默省略同步。
后续可直接使用 [NEXT_GOAL.md](NEXT_GOAL.md) 最后一节的提示词设置完整 Goal。
