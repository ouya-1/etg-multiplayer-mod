# 旧审核兼容输入

从 `7f10f4164` 恢复 `docs/history/catalog.json` 指定的 21 份固定输入。`probes/run_real_play_probe.ps1` 冻结两份旧计划供覆盖率分析器读取；`probes/goal-audit.json` 引用的 19 份历史证据位于 `docs/`。目录和审核数据中的旧路径指历史提交，不是当前工作树的调用路径。

本目录不定义当前任务、产品版本或验收结果。当前开发入口见 [NEXT_GOAL](../../../docs/current/NEXT_GOAL.md)。
