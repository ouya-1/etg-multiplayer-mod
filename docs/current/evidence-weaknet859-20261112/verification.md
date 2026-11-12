# 踢击暂拒独立核验

2026-11-12，refs #859。独立只读 Opus `verify-kick859-final`，12次调查/6个源文件预算，无shell/Git/编译/测试/写入。结论 **confirmed：限定源码与实际源切片机制**；未发现该范围反例，不是整体正确性或实际SDK/Native验收。

## 候选与源码

候选 `.claude/worktrees/agent-a6e4be2d385157c63`，基线 `2c5e744a99b3f9b83795ea4913c613b913c92c6f`，本轮暂存四文件补丁 `candidate859-r2-tested.patch`。完整Audio partial保未接受目标，Sent/BufferConsumed只退休对应目标；旧批未完不建后批，队列和pending共容量32并淘汰最旧待发；会话/楼层先退休旧内容。GunSoul有pending时暂停，无pending时保既有worldPackets交接；sent/attempts以事件×目标计，buffered不是SDK接受。

亲读Audio、World真实包装/TrySend返回、Mod原广播、暂拒runner与四场景fixture。fixture即时把SDK接受包交内层HandleKickableKickAudio，不走完整HandleWorldEnvelope；SDK/Unity/Wwise和GunSoul phase/ready协程为边界桩。

## 已核执行证据

执行者为main非编辑者，非verifier。亲读TEMP暂拒r2 `result.json`、current/original-run.stdout.log：两侧compile0；候选run0，4组26检查0失败；修前run1，4组首错失败，仅5条已执行断言。Original Passed=true为期望负控红灯合同，不是原版测试通过。

亲读来源r2结构result：compile/test0，source指候选；没有亲读来源run.log，26检查由main原命令报告。亲读full r1结构result：458源/63资源/18引用，compiler0、0诊断、100warnings；r1至r2仅Origin fixture三原生声明变化、产品不变为main交接。完整compiler原文/rsp已清，不能全文核警告。

旧Wire45工具stdout、旧wiring result未亲读，作为main已执行报告保留，不虚构独立回执。r1来源CS1061与行为未运行保留，不改写为通过。冻结、执行外层退出码、生成物清理、同基线3way应用交付及四文件内容核验均main报告，不冒verifier运行Git或独立核过合入main。

## 未验边界

SteamSockets/native bridge/实际拥塞频率、Unity/Wwise音效、原生origin、GunSoul完整协程/ready、完整envelope admission、声音或弱网收益未验；未部署、发行或使用WINDOW。旧#629验收不改，父音频总表不自动完成。候选或实际输入变化须检查并按影响重跑；最新主线组合独立接受。
