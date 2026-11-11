# #784 第二轮独立直接调用结果

execute-784-direct：9calls已结束，每组一次；candidate etgm-lan784-f9@d1f2554c，初末同4staged362+/7-、cachedcheck0/quiet0。没改source/fixture/guard/阈值/旧结果、没stage/commit/API/hash/游戏。

三个实际外层命令固定 `& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -File "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-784-direct.ps1" -Suite cli|entry|family`，各timeout120000、tool退出0。脚本内部同一pwsh进程&真实runner，不嵌套字面Out的父-Command。

- CLI：三compile0，candidate98/0/14scenarioexit0；baseline和no-shared98/22、5scenarioexit0+9exit1、accepted全部；真实CLI参数/固定baseline5c。status/checkStatuspassed/errornull，cleanupcompleted、六CS/EXE退役。两控制同旧connect逻辑不是两种独立不同缺陷。
- entry：candidate250/0exit0，missing-join-check250/40exit1，missing-host-check250/64exit1；compile全0/completedtrue，resultpassed，cleanup各completed。新Outonly，旧首轮没跑负控不倒填。
- family：candidate60/0exit0、no-family60/12exit1，compile全0，status/suiteStatuspassed/cleanupcompleted，四CS/EXE退役。

真实结果/rawstdout位于candidate/build/lan784-{check2,entry2,family2}-direct-20261112-f9。第一轮旧三目录blocked/旧CS/EXE未动；缺当时CIM快照，不把新passed当首轮现场PID因果完全确认。完整产品编译继续复用同source冻结后的首轮447/63/18、73warnings0diagnostics/exit0，tool/source d1；没有重跑已passfull，原compilerraw流已退役、只有JSON统计及runnerstdout。

无native/socket/UI/Steam/load/WINDOW/部署，cleanup没有故障注入。familytestCommand含null参数按原记录保不手改，不影响真实compile/test/计数，但不夸精确native空参行为已验证。
