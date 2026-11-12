# S1 实际应用来源

主控执行来源：应用前实际cachedbinarypatch仍等于r2已测补丁（Git diff --no-index退出0）。24路径仍全部stage，HEADfd7/MERGE97678、无unstaged/untracked。应用脚本同时核r2记录accepted/frozen/pathstate未变后，通过 `git diff --cached --binary` 的补丁流交 `git apply --3way`，不回贴旧整文件。

W正常merge候选commit `22f33efaf08c4352a5b3aa54c00e83fdad700a1a` 的父为fd7与97678；应用至C79e445doc后继，src/tests匹配该候选。C应用提交`4099e10b`后以正常no-ff merge记录原候选父链，受检组合`825bd9171ffccbda681a1c59c38eb562efe3b844`。合并没有新增src/tests/tools变化；源码测试与原W-r2一致，原S1/S2祖先仍在。

应用后不是以干净merge代编译：主控实际又执行current full461/0diag100warnings及badge42/0+wiring5/version0.264.0。候选前后clean；产品/fixtures与已测W一致，才允许复用W-r1/r2有限执行，不复跑旧negative，不改失败原文。后继只文档/轻量结果更改时应登记source/input空diff，不冒重新运行。

以上Git/application/freeze为主控执行，不是readonly verifier亲跑；不新增hash/identity manifest。候选最终以commit/PR，未实机部署或发行。保main三原WIP与历史untracked，未整库stage/reset/rebase。W含385tracked local，未force删除/绕prune，原拒绝范围不续删。
