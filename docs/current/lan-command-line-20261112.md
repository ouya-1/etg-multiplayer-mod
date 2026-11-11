# LAN 命令行目标修复

## 范围与进度

当前进度：已勾 **3/3（本轮 +3）**。#784 仅替换 `ParseArgs` 的 `-etgm-connect` 手写 Split/TryParse，复用现有 `ParseConnectTarget`。非法/越界/多冒号/IPv6目标告警后继续后置参数，不写默认目标或 Connecting，也不清前一个合法目标。保原 for、其它参数、外 catch 和绑定之后才分配句柄的生命周期；不改版本/协议/709 Foyer/主检出 WIP。

原编辑基线 `5c0ec0f`；实际检查候选基线 `d1f2554c`（协议254），原生 Git patch clean apply 且相同范围，无源冲突。测试源冻结后未改，最终只更新文档与轻量证据。

## 2026-11-12 最新主线组合

基线PR787 `0f1b4042`，协议255/0.255.0。正常merge PR786 `062d0584`，当前产品差异仅connect分支，原手表FE/D9与PoofD8、前厅A不变。受检组合`7690b03d`四命令各一次：完整448源码/63PNG/18引用编译0错误、73警告；真实CLI正98/0，修前与撤共享各98/22，三变体编译0、负项运行1且正常汇总；入口250/0及撤调用guard40/64，地址族60/0及去family12，均正常编译/运行终点。首尾HEAD一致、工作树净；没有用原447/254编译代当前组合。

独立Opus限定核当前connect/延迟绑定、真实两方法/进程参数切片与固定完整负控；亲读当前full/CLI全部JSON及两个原始样本（合法后非法保目标、负端口不吞后参）。42个raw未逐份独立重读，全量由runner完整性规则与每场景JSON支持；入口/地址族采用独立执行者结果，不冒本次静态逐断言核完。清理由原入口完成，主控盘点三目录无CS/EXE/reparse/活消费者；保轻量结果、当前CLI DLL与手表即时回退，旧前厅回退在接受后退役。保3/3（本轮+0），未补新勾；原清理BLOCKED不改写，未用WINDOW、未实机或部署。

## 独立执行与核验

真实 Roslyn 两方法切片，保 `Environment.GetCommandLineArgs()`；14 场景各新进程传真实 connect 参数及后置 `-etgm-tag demo -etgm-listen 7778`。每场景七条：endpoint、ipField、link、tag、listen、warning.count、warning.message。

| 新轮变体 | 编译exit | 场景测试exit | 检查/失败 |
|---|---:|---|---:|
| candidate | 0 | 14个0 | 98/0 |
| baseline | 0 | 5个0、9个1 | 98/22 |
| no-shared | 0 | 5个0、9个1 | 98/22 |

覆盖默认端口、1/65535及trim；abc/0/-1/70000/多冒号/IPv6/hostname；无connect及合法/非法两种顺序。修前来自固定 `git show 5c0ec0f:<Mod>`，撤共享仅把临时切片 connect statement换回该真实旧块；两者同旧逻辑，不冒第二独立差异。精确断言名/唯一summary/失败名单及exit都匹配，编译失败不算负控检出。

完整产品447源/63PNG/18引用，73警告0诊断，编译exit0；source/tool均d1f2554c。关联新候选入口250/0及撤调用方检查40/64；地址族60/0及去family12，全部编译成功后测试0或预期1。未重复已结束754/771/709旧轮，未重跑同输入已通过完整编译。

独立 Opus 读精确patch/候选源码、原绑定调用点、全部结果投影/full原JSON、42个CLI原SUMMARY及负控ACTUAL样本/family两SUMMARY，三原验收范围confirmed。entry逐断言raw未核，只核执行记录完成/退出/计数；不把它扩大为所有entry断言正确。warning.message在零warning时恒真不证明发警告，非法case另有warning.count及精确message共同支持。

## 首轮阻断保留

首次三个slice断言已有结果，但嵌套父 `pwsh -Command` 文字带Out、inner只排当前PID，清理拒绝 `An output consumer is still active.`，整体BLOCKED；entry两个负控未执行。没有现场CIM PID快照，不能确定首次具体消费者。独立静态只确认此启动拓扑会满足原filter条件，不称现场因果全已证实。

第二轮只改外部启动：绝对PS7 `-NoProfile -NonInteractive -File` 固定脚本，同进程调用原runner，Out内部声明新的独占目录；产品、断言、保护和consumer filter未改。新三轮passed/普通cleanup completed，旧result及旧CS/EXE未删除/搬移或洗改。

[轻量结果及原测试stdout](evidence-lan784-20261112/)保命令/exit/失败名单、首轮BLOCKED摘要。CLI按variant拼42个原日志仅加文件名分隔；entry空编译stdout导致原runner未创建三个compile.log，不补造原空日志。完整编译raw流由现役工具退役，无逐73条warning原文。

## 边界与清理

新生成CS/EXE已由原runner在祖先reparse/output owner、全部临时leaf与CIM消费者检查后退役。普通清理完成，未做owner/reparse/活消费者故障注入；旧保护拒绝目录保持BLOCKED，不能换方式删。未实机/socket/真实UDP绑定或延迟句柄运行/Unity/Steam/UI/WINDOW/部署/发行，三条只表示本票离线范围通过，不是全LAN产品终验。
