# 95候选第一轮执行摘要

执行者为独立命令代理，候选`95f9243c`，干净执行树`%TEMP%/etgm-final280-exec-20261114-r1`；原主工作区codegraph改动与两个untracked未动。PS7禁profile，无实机、部署、发行、存档writer或游戏调用。

61条命令各一次，51个outer exit0、10个exit1，无超时；不是整轮全绿。完整argv/stdout/stderr及各子结果在`build/goal-final280-20261114-r1/`。以下计数采用执行者实际结果，独立raw核验另记。

## 编译与机制

- full482源码/63PNG/18引用，编译0、101警告。只对应95源码，不替代后来产品修补的编译。
- 挑战rooms104、snapshot17、FF115、lifecycle46、hammer67（5负控）、placeables80、circle190；Burst119、Zone191，均0失败。
- Adrenaline92/0仅旧fake结果；已确认连接/角色pose模型错误，不能作产品通过。
- Motion29、Coins116（13负控）、Intro48、Music5、Slot43、SlotIL21、Badge42，0失败。Icon只输出stub检查通过，无数字不补造。
- Opcode210可达、policy209/reasons0及预期变异拒绝。原policy/live差额不代全机制验收。
- Boss324/0、Enemy176/0、EnemyIL45/0。Day84/0，三负控compile0/test1且真实FAIL；DayIL40/1及另1项UNVERIFIABLE保。

## 失败/未跑

| 命令 | 实际结果 | 未跑及处置边界 |
|---|---|---|
| Creation及NoDefer/NoSeed/NoGate | 四次CS0103 projectileUnknownRemovals，checks0/testExit空 | 负控没有成功捕获；补真实抽取依赖后仅这四项另跑 |
| Drill | 原生只读94/0；runtime编译0、354/4FAIL | profile12旧期望两项、版本期望和floorclear顺序各一项；分别核量具/真实顺序，不删控制。正常UDP缺口另已确认 |
| Authority | compile1，cases0/controls0 | Drill新增依赖缺闭包，无290结果 |
| Gunslinger | None CS0176 LogBoth静态实例访问 | 后续variants未执行，IL17/0不替代CLR |
| Jammed正例 | 44/1，有限kind/world范围旧期待 | 新Past合法范围需准确维护，不放宽非法包 |
| JammedIL | Boss48/1，旧条件仍禁止合法RegisterStatChange消费 | 后续Jammed23未执行 |
| DayIL | 40/1，合法producer调用数旧期待 | 另1项UNVERIFIABLE保 |

Jammed三负控各44项，FAIL为13/10/6；该fixture testExit为0，由runner按实际失败检查，不能冒称testExit1。

## Past/Super

下表None为每case数量，乘2表示两个原序列；不是票面新增验收数量。

| 套件 | None | 已跑负控case数 | IL |
|---|---:|---:|---:|
| Hell | 64 | 6 | 24 |
| SuperBossRush | 43×2 | 10 | 18 |
| SuperMeta | 61×2 | 14 | 新session-return1 |
| Pilot | 54×2 | 18 | 25 |
| Convict | 44×2 | 24 | 24 |
| Marine | 41×2 | 24 | 22 |
| Hunter | 44×2 | 24 | 22 |
| Robot | 40 | 8 | 19 |
| Bullet | 38×2 | 18 | 21 |
| Cultist | 32×2 | 22 | 19 |
| Gunslinger | 编译失败 | 未跑 | 17 |

已完成168个Past负控case均compile0/test1且真实FAIL，None均compile0/test0；其中58个负控提前返回、无末尾SUMMARY，不宣称全部跑至结尾。独立raw核逐case PASS+FAIL数量与结果一致。旧#671 IL28/1失败未重跑、不重写为PASS，仅新session-return一项只读观察。

独立只读raw核已完成：计划与61条命令对应，实际出口/timeout、full进程EXITED/drained、关键失败日志及各case结果确认；不代真实游戏运行。

## 产品反例与后续

95源码确认翻滚错查对象、Drill缺号丢包、FF请求与结果单发恢复缺口。旧机制fake绿不能覆盖它们；隔离最小修补后仅受影响检查及本轮failed/unrun另跑，不重启无关成功终态。当前raw读者已结束，TEMP本轮生成C#/EXE/复制工具经绝对路径、祖先/后代重解析、同用户所有权、活跃消费者检查后精确退役；日志/原逐case结果与full95候选保留，未复跑清理后检查。执行树build日志、必要候选/回退及旧local/被拒范围不动，见cleanup-r1.json。

各票保原勾选、FAIL/PARTIAL/BLOCKED，验收+0。原生Harmony/路线/几何/平台/存档/Steam四端及像素未验，未用WINDOW。
