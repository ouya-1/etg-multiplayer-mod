# 灯光候选应用

refs #892。main在应用前重新核HEAD/MERGE_HEAD、七staged清单、无unstaged/untracked和冻结patch未变；只是主控Git来源不冒独立binding。

- W normalmerge候选commit `f4b80de6228e51026ed676c4fcf1a9bb72226b0d`，原PR896祖先保持。
- cached binary diff经程序stdin应用`git apply --3way`，预检及实际应用干净；全src/tests/tools与受检candidate无差异。
- C application `32fccad1`；normalmerge candidate得到 `76a58ffaa1ba24d8e2170bdee9a47d0edd6e12d8`，Git对src/tests/tools空diff，未reset/rebase/整文件回退。
- 原七paths源/fixture/runner对正式PR896相同；当前Mod/Protocol保持accepted85b885c7的wire255/compat267/0.267.0。
- staged新Visual/Wire/Integration及actualGit85修前结果仅在上述空输入差异后有限沿用，不冒C重跑；应用后另新full/badge，结果在current-r1，不把apply干净当编译证据。旧2290/缺证不改。
