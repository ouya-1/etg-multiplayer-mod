# 原PR528当前击杀累计组合检查

refs #506。固定Git 9f40fa682bf11ac4f21af27ca16257a2310427b9
实际候选：G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-af17cd98bd6b29603

执行来源main非editor固定PS7 NoProfile，各命令各一次；installedchecker旧hash冲突BLOCKED不改。
完整命令、来源、超时、退出及原文分别在result/raw；timeout/null/缺字段不当通过。
- product: exit=0, accepted=True, timeoutMs=180000
- clr: exit=0, accepted=True, timeoutMs=120000
- il: exit=0, accepted=True, timeoutMs=120000
- opcode: exit=0, accepted=True, timeoutMs=120000
- badge: exit=0, accepted=True, timeoutMs=120000

首次外层shell启动在登记/创建输出前因Invoke-Expression“字符串缺少终止符: '”exit1，所有五项当时NOTRUN；没有结果目录。改用固定-File入口并逐个拒绝已存在输出后首次执行，以下各项各一次，未重跑结束检查。编辑19次工具（18调查+1收尾），STOP后main具名index/merge候选正常commit。C正常快进同受检9f40fa68，src/tests/tools空差异为main命令来源，不冒独立身份核。

- full466源/63资源/18refs，0diag/100warning为builder摘要；没有逐条诊断审核。
- CLR compile/test0、48具名PASS；IL compile/test0、18具名PASS且Product等于本次fresh retained.path，仅外层120000ms，未新增child30s门。
- opcode基线229声明/203值全可达，27aliases、policy202/reasons0、93deltas/1未分类保；内存mutant unreachable1/exit1及reasons4均caught，storage0/0，不当基线失败。
- badge42/0、wiring5/version0.271.0；另CS0649 warning，不称零警告。

仅当前离线组合；CLR真实Harmony只patch显式stat/session/clock/transport替身，Cecil只ReadAssembly/指令存在或线性顺序，不执行游戏方法体。
原d4/baeb及179/390结果保历史，不冒当前组合。保持2/4、本轮+0、N1/N2和存档持久化/真实Steam/原生副作用未验；不实机/部署/发行，未用WINDOW。
