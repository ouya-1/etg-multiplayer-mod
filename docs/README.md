# 文档导航

本次整理日期：2026-10-11。只从下面的“当前入口”判断今天的状态。

## 当前入口

| 文档 | 职责 |
| --- | --- |
| [当前项目状态](current/PROJECT_STATUS.md) | 全项目分析、精确基线、已有实现、证据边界、剩余工作 |
| [下一轮完整 Goal](current/NEXT_GOAL.md) | 给后续会话的接续目标，不在本次迁移中执行 |
| [Gitea 协作规则](current/GITEA_WORKFLOW.md) | Issue、提交、推送、Release、Orca 与凭据使用 |
| [迁移与整理记录](current/MIGRATION_REPORT.md) | 本次改了什么、保留什么、如何验证 |
| [测试脚本使用手册](test-scripts-guide.md) | 原有工具操作说明；运行前仍须核对当前参数与源文件 |

## 历史与证据

- [历史进度目录](history/INDEX.md)：按开发阶段和技术主题查找数周的原始记录。
- [根目录旧进度原件](history/root-status/)：旧 README、GOAL、PROGRESS、
  PROJECT_STATUS 和 GOAL_HISTORY 的原字节归档。
- [归档校验与恢复说明](history/root-status/archive-manifest.json)：逐文件路径、
  字节数和 SHA256。原件内部的相对链接仍以原仓库根目录为基准。
- [旧 83 项需求逐条快照](history/requirements-20261008.md)：保留原编号和状态；
  这是 2026-10-08 / protocol 115 的历史审核，不是 protocol 131 的新验收。
- [实现台账目录](../local/sync-implementation-20261009-084000/)：
  V1-V47 等增量检查点、候选与清理规则的轻量原件；大体积原始证据仍在本地。
- [V47 冻结检查点](../local/sync-implementation-20261009-084000/checkpoint-v47.md)
  与 [发布收口](../local/sync-implementation-20261009-084000/v47-release-closeout-20261011-2130.md)。

## 阅读规则

1. 文档修改时间新，不等于其结论适用于当前产品。先看它绑定的源码、协议和 DLL。
2. “历史完成”只保留当时验收的具体范围；不能扩成整个同步目标完成。
3. “历史未完成”也不能直接当成今天没有实现。先核对后续修复和当前代码。
4. 静态、离线、同机多进程、真实 Steam、异地四机分别记账。
5. `candidate`、提案、失败审计与未合入 patch 都不是正式产品。
6. 为避免断开历史证据路径，日期化专题文档和冻结台账不随意搬移或改写。
   这些文件仍然保留，但不再是“实时进度入口”。

后续新摘要写入 `docs/current`，历史阶段结论进入 `docs/history`，
原始审计继续遵守既有台账与存储策略。
