# 弹丸当前执行记录核验

`verify-shot829-current-evidence`独立Opus：`confirmed`仅限当前交接候选的执行记录与固定接受门，不代整体产品正确性或实机验收。9调查Read/3源码或脚本，无shell、未编译或重跑。

候选：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`，Git `0039ae5b1ffd6f3367c689cf8d38ae99d291043b`。外层exit0、tool timeout600000ms与执行前后HEAD/status来自独立执行者/main交接，verifier未自行Git或亲证进程。

- 原模型`test.log:1–33`确有28条PASS、0条FAIL、唯一`checks=28 failures=0`，与当前`raw.json`逐段一致。四TRACE均lastSeq64/advancing48；newest为13.19/13.19/13.55/13.19，holdFrames为0/184/0/184。允许HOLD存在，不承诺消除延迟。
- 原runner result记compilerExit0/testExit0、nativefalse、errornull，原aggregate与归档一致。固定`check_shot829_current.ps1`先核受检commit/clean，再核child0、产品sourceHead/ran/exit、模型双exit0/error空/cleanup非blocked、唯一精确summary且无FAIL，不只相信passed字符串。PS7禁profile/交互，full timeout180000ms、compiler150s、模型120000ms，各一次。
- 完整编译458源/63资源/18引用、compiler0/0diagnostic/100warnings来自builder真实记录和stdout摘要；其编译全文已由入口退役，本核不声称复核全部warning。
- 模型runner真实AST原文切片并编译whole sources后运行CLR，使用`/warn:0`。本轮模型compile.log不存在，已直接读确认；runner无条件的“retained compile.log”文字不能证明文件存在，也不能证明无warning。不补造日志、不为日志重跑。
- CurvedProjectile和visual是边界fake，真实资格/接收/history/Tick路径参与；fixture逐投递检查seq/lastPacket/history/visual单调及上限。TRACE accepted=next只是投递计数，非产品接纳率。模型eligible、负向源钟跳变和真实网络未执行。
- 原db5负控28/10及后四依赖已失败client、旧peer checker BLOCKED均沿历史来源，本轮未重跑或改写。源码scope纠正由独立源码核负责，本执行核未发现需另核的新raw缺陷。

未核后置清理物理残留；未Unity/Harmony/Steam/像素、实机/部署/发行，未用WINDOW。必要日志由Git归档保留，后置清理另记。
