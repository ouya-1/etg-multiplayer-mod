# #611 石柱挑战 TimedRect Goop 候选

关联 #332 / #117，基线 `54c65059`，独立工作树。Claude Code 会话 `7ce0d51c-08e6-417f-9a71-7b478333f34a` 保持原工作区与原生窗口的独占；不合并、不部署、不启动游戏。

## 最小修复

`BossStatuesChallengeModifier` 的实时渐铺来自 `DeadlyDeadlyGoopManager.TimedAddGoopRect_CR`。原有普通矩形的 postfix 和延后 Goop baseline 不代表逐周期新增已发送。

现在仅在真实迭代器每次 `MoveNext` 内绑定当前 manager，逐格 `AddGoopedPosition` 进入已有 `GoopRecordCell` / 增量批次 / journal。迭代返回后恢复 scope，不把整张最终矩形冒充当拍结果，也不重复普通矩形内的格子。

原生默认 `radiusFraction=0` 具有最长寿命 `GetLifespan(0)`，不是 1，也不乘 `fadePeriod`。保留原值，接收 wire 的 AddCell 合法范围改为 `[0,1]`，beam `AddGoopPoints` 的圆心 0 同样放行。候选协议 204 / `0.204.0`；最终与其它 PR 整合前须统一核号，禁止独立候选混装。

## 真实验证边界

独立全产品 compile-only：389 个源、63 个资源，退出码 0。独立静态复核确认零分数从捕获到 wire / 适配器原值透传，不代游戏验收。

专项旧失败原样保留：首轮 csc 参数形状错误、第二轮 fixture 类分界编译错误；第三轮错误期望完整 16 格并访问不存在的原点导致异常退出；第四轮错误期望 8 格等七条失败。独立执行已实测测试模型为 15 次 Add / 15 格 / 20 次 MoveNext（frameCount 从 100 至 120）。原生算法按 `BraveTime.DeltaTime`、环状增长及严格大于前边界，不会添加原点，不能修改产品补出第 16 格来伪造通过。

最终专项实际执行 28 项、0 失败、退出码 0，包含 `BuildOps→ValidateOps` 分数 0 正控、负分数负控与 beam 同帧新格分数 0 捕获；输出为本工作树 `build/goop-timed-rect-20261107-002354-451`。产品未再改动，前述全产品编译结果继续适用。未运行旧带已取消哈希/身份输出的 `test_goop_cell_capture.ps1` 或构造 Roslyn 依赖；其测试源码仅维护期望，不能声称旧套件通过。

真实双端逐周期的渐铺时限、危险效果、寿命与普通 rect/beam/baseline 回归均未原生验收。未用 WINDOW，没有虚构 N/T 或时间配对。输出仅本工作树独占 `build/`，不触碰 `local/`、正式游戏或他人进程。
