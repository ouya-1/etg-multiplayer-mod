# 本人续局费候选应用

refs #494。main应用前重新核HEAD/MERGE、七staged清单/patch未变、无unstaged/untracked，Cclean；主控Git来源非独立binding。

- 原W正常merge候选commit `538969d7a44e6bcc70edd90478108aeb01408a6f`，保原PR514祖先。
- cached binary diff程序stdin给git apply --3way，预检及应用均干净。应用C `b7f0cd26`，normalmerge `0c79741d4234655cc335eb30f1d7778c5f22121d`，全src/tests/tools与受检候选空diff；未reset/rebase/整文件回退。
- 两源产品净只本轮恢复门/scope；Cecil相对原PR主控Gitshow/diff为两expected255/0.267.0，sourceverifier只核当前14判据与值未独立审该历史维护diff。Mod/Protocol255/267/0.267.0保。
- exactCLR/Cecil输入在空diff后沿用staged新结果，不冒C重跑；应用后full/badge另一次，记录current-r1。不把apply干净当编译通过，旧21/14/389及旧失败/拒清保持。
