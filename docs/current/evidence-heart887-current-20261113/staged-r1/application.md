# 候选应用

refs #887。main在应用前重新核HEAD/MERGE_HEAD、十staged路径、无unstaged/untracked和冻结patch未变；本记录是主控Git来源，不冒独立verifier执行。

- 停写候选正常merge commit：`4ae846a5b7ba842fad756f8e05da1dae4d7b54a6`，包含原正式PR895祖先。
- `git diff --cached --binary`经程序stdin给`git apply --3way`，实际预检及应用均干净；source/tests与已检候选无差异。
- C application commit：`866c17fd`；正常merge候选commit得到 `8f7870e8bb7291f092910f32613e6e7c12f6f676`。`git diff 4ae846a5 -- src tests tools`为空；目标当前包含全部接受主线与原PR895。
- 首个normalmerge命令误用agent显示名，Git返回`not something we can merge`，未发起merge/未改源；随后用实际已创建candidate提交完成normalmerge，没有reset/force/rebase。
- 应用后完整编译与角标另一次执行，结果在current-r1；不可把应用干净当编译通过。旧局部不重跑，历史BLOCKED和缺证保持。
