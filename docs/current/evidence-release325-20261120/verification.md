# v0.325.0 发行验证

2026-11-20，关联#1285。上一实际发行v0.321.0（Release11，asset33整包），本轮以main `b525e976`为产品基线；采用隔离worktree，保留主工作区既有未提交修改。

已重新完整编译当前托管产品：544源、63PNG、18引用，0错误、102条既有警告。构建入口为主仓 `tools/build_review_candidate.ps1 -SourceDirectory <发行树>/src -RetainCandidate`，输出 `%TEMP%/etgm-release325-managed`，未触正式插件。编译scratch按入口成功清理。原生桥、双包和发布检查进行中，未完成项不记通过。

本轮独立累计审查与包核验分开；不重复已结束的产品回归、不做实机。未使用WINDOW，N/T不适用。旧发布偏差、旧FAIL与清理拒绝保留；本次发行不能将历史未验改成通过。
