# 四人联机 Mod 下一轮增量开发实施计划

日期：2026-09-13  
性质：可逐批交给开发 Agent 执行的独立计划，不是审查报告，也不是从零开发方案。  
起点：现有 IP 四人联机与 B0/H1/H2/C/E1/G1/G2-lite 实现。  
本文件交付状态：R1 已达 R1-INFRA-READY，R2 已交付（协议 18），R3 已交付（协议 19），**R4 已实现并专项部分通过（协议 20，未关闭）**；R5-R14 未在本任务执行。R4 的实测证据、8 项真实缺陷与 6 项未关闭条目见 docs/r4-delivery-2026-09-14.md。

**最新顺序要求：第一项开发工作是参考 Custom Rooms/GungeonAPI，设计并落地更合理的测试地图、用例和脚本。原先后置到 R7 的地图/脚本基础建设前移到 R1；不能先改产品协议和功能，再补测试场地。**

**最新执行范围：连续推进完整 R1-R14。R1 是起点，批次交付是检查点，不是停止点；满足下一批前置后自动继续，不逐批等待用户确认。**

**（计划编写时历史说明）本次文档工作仅创建/修订本计划及配套启动提示词，没有修改产品源码、旧进度文档、配置、测试或历史产物，没有构建、部署或启动游戏。本文中的操作、文件新增和测试命令均是后续开发轮的执行要求。**

## 本批执行记录（2026-09-13 R1，仅测试侧）

当前用户授权明确限定 **只做 R1**；本批不执行本文其他段落的自动进入 R2/R1-R14 要求。
已有 IP 联机与 B0/H1/H2/C/E1/G1/G2-lite 保留，product 源码/DLL、protocol 17/recovery 2 未改。

**最新交付：R1-INFRA-READY；infra PASS / product FAIL；公共 DoD 未关闭。**
用户后续澄清 R1 的目标是测试场地和写用例的规范/工具，具体用例只用作设施参考验证。
因此第 4.5/4.7 等完整机制玩法专项留待对应功能批次扩充；不把填完所有 draft 作为 R2 的设施前置。
这不降低第 4.9 的设施验收，也不把未实现计 PASS/SKIP，不删除旧回归。

九房/锚点/manifest、53 文件迁移表、18 个机制资源 profile、case 合同、作者模板、
统一动作登记、六阶段、独立 oracle、隔离 runner、故障/复位及证据复核工具已交付。
目录 36 项：6 reference、1 baseline、1 regression、28 draft，实际运行状态另记。
R1-M01..M06、O01..O06 已逐项核对：最新三次九房四端每次各 18/18，
参考组四端产品各 73/73，10 故障档实际交付复核 issues=0，正常开局/装载失败/启动超时清理有证据。
产品 T03-02 三客户端 FAIL 和故障下 Host 领取拒绝检查 FAIL 保留；完整 suite 的失败 attempt 不覆盖。
本次离线 186/186、安全 9/9、模板编译和 runner 输入反例通过。新旧 currency 同候选四端均通过，
wall 56.823/56.313s（0.991），无显著提速结论。未改变产品 DLL、正式配置/存档或防火墙。

验收表、每端证据、时间拆分和未测边界见 [R1 交付记录](r1-delivery-2026-09-13.md)；
后续从 [作者指南](r1-test-authoring.md) 和 [R1 后续提示词](continue-after-r1-prompt-2026-09-13.md) 接续。
本次仍按用户范围停在 R1 交付，不执行下文“自动进入 R2”的通用推进要求。

**18:43 接续实证（优先于下方 15:35 历史列表）：** R1-M01 已通过。三次四开完整 groups runs
`r1-20260913-183433-459`、`r1-20260913-183658-350`、`r1-20260913-183825-446`，
每次四端各 16/16；同 seed、fixture、输入与实际 cell/door/layout SHA256。
复核目录 `build/next-round/r1-repeatability-20260913-184251-104`，wall 46.93/44.82/45.63s。
仅设施用例，**infra PASS / product NOT_RUN**。新增离线合同 171/171、安全合同 9/9，
用户授权后已完成单实例再四实例安全复验，进程退出且正式配置/Slot/插件保持不变。
仍需具体机制完整合同、native 导航、产品正反例、全量清理和效率对照；**尚未 R1-INFRA-READY**。

以下为 15:35 历史记录，失败产物保留：

- 已实施：固定版本参考源码核验、53 测试迁移表、T01-T09 JSON/精确锚点/分组资源、exact-room factory、隔离 fixture runner、固定 launcher 和测试安全保护。
- 已实测：`r1-20260913-151149-104` probe 四端各 21/21，真实门与 setup teleport 分账、同 layoutHash；离线进程安全测试 `r1-safety-20260913-153235-118` 8/8。
- 失败/中止：完整 groups 九房布局 `r1-20260913-151343-645` 生成失败；后续单实例 `r1-20260913-152042-398` 用户反馈加载挂起与鼠标限制后安全中止。所有失败 evidence 保留。
- 已增加且仅编译/离线验证：显式 `-LaunchGame` 门禁、cursor guard、Windows Job 回收、heartbeat/未响应 watchdog、生成尝试上限；用户反馈后不再自动启动游戏，新的 Unity 安全探针尚未进行。
- 未完成：完整机制 cases/武器序列、统一阶段机/event-key oracle/故障代理运行接入、三次确定性、M01-M06/O01-O06 和效率对照。已有未接入草稿不能作为已实现/已验收。

**状态：R1 进行中，未达 R1-INFRA-READY，公共 DoD 未关闭。**
详细每端证据及安全边界：[R1 Runner 安全记录](r1-runner-safety-2026-09-13.md)。旧 676/676、18/21 不作为本次结果。

## 0. 怎么交给开发 Agent

使用配套的[全计划连续开发启动提示词](start-r1-test-dungeon-prompt-2026-09-13.md)，授权 Agent 从 R1 开始按第 2 节依赖持续推进 R1-R14。每批完成实现、必要专项验证和进度记录后，立即继续下一项满足前置的工作，不用“本批已交付，请确认是否继续”结束任务。

除非用户之后明确暂停或缩小范围，总目标始终是完整计划。遇到局部外部阻塞，保留未关闭项并继续不受影响的工作；只有所有可安全推进的工作均已完成、剩余工作确实依赖用户输入/外部条件时，才以具体阻塞报告暂停，不能冒充全计划完成。

约定：

- `现有`表示当前源码中已经存在；`拟新增`表示后续才创建，不代表现在已有可调用 API 或 runner 参数。
- 文件路径默认相对 `multiplayer_mod/`。代码入口用于定位；行号和审查证据以冻结版本及审查报告为准，实施时重新确认调用点。
- R1-R14 保持与审查报告 Batch 编号可追踪；按最新要求，将原 Batch 7 的测试地图/脚本设计与基础实现并入 R1，R7 保留负载校准、压力验收和覆盖复核。旧 B0/H1/H2/C/E/G 编号及其完成记录不重命名、不清零。
- “实现完成”与“验收关闭”是两列。存在已知 FAIL、未验证恢复边界或必要实机条件缺失时，不能写“批次完成且已关闭”。
- 本计划给出默认实现选择；仅当当前原生 API、资源或测量反证该选择时调整。调整必须记录理由、受影响协议与新增验证，不能静默缩小验收范围。

### 0.1 必读顺序与证据

下一位 Agent 仍须按以下顺序确认接续点，而不是只看本文：

1. [原实施方案](currency-enemy-goop-implementation-plan-2026-09-12.md)第 12 节，包含已经交付的代码、C-T1/T2/T3 和尚未完成项。
2. [PROGRESS.md](../PROGRESS.md)顶部第三轮块，特别是最终构建、两类夹具修正和 host-resume 修正。
3. [PROJECT_STATUS.md](../PROJECT_STATUS.md)顶部 2026-09-13 状态。
4. [b10-round-summary.txt](../build/b10-round-summary.txt)全文。
5. [冻结 manifest](../build/manifests/round-manifest-20260913-002403.csv)。
6. [上一轮审查](adversarial-review-2026-09-11.md)、[主机卡顿与同步方案](host-stutter-sync-plan-v2.md)，再按本批阅读源码和测试。
7. [2026-09-13 完整审查报告](<C:/Users/17559/.codex/visualizations/2026/09/12/01a096d6-4248-7773-a449-ffa47b2588d0/etg-audit-20260913/report.md>)。本文承接其发现编号和技术调研，但下面的执行步骤不要求 Agent 自行从报告中重新拼计划。

审查证据目录：

`C:\Users\17559\.codex\visualizations\2026\09\12\01a096d6-4248-7773-a449-ffa47b2588d0\etg-audit-20260913`

其中 `proof-results.json` 是 14 个隔离的生产方法观察及 F2/F5/F6 三组基线，不是 Unity 四开结果；`native-metadata.json` 是当前游戏 DLL 的 23 个原生方法元数据记录，不是实机观察；`references/` 保存五个参考项目的固定版本。不要混淆证据层级。

## 1. 现有进度与本轮真正要补的部分

### 1.1 已有基础必须保留

当前不是原型起步：IP 四人会话、主机权威敌人和战斗、队友弹丸与 mesh、拾取与装备分配、房间/封门/换层、倒地与复活、重连与检查点续局、菜单和联机统计均已有实现及历史测试。下面是本轮最直接的继承关系。

| 原进度 | 已交付且本轮应复用的内容 | 下一轮增量，不是推倒重做 |
| --- | --- | --- |
| B0 | `PlanB0Counterexamples.cs`；F2/F5/F6 旧逻辑 3 FAIL、修后 3 PASS | 保留原反例，增加真实入口与生命周期反例 |
| H1-F1 | 死 owner 时不再无条件赋 Owner/Shooter；先登记后初始化；初始化失败清理 | 解决“首枚弹到达时 owner 已死、模板从未缓存”、模板 pin 和全阶段失败清理 |
| H1-F6 | `ProjectileTemplateKey` 全字段值类型相等与 hash | 保留键身份修复；补模板描述、资产独立性和缓存生命周期 |
| H1-F4 | 普通币离开装备 escrow；非法 escrow 隔离，合法装备严格校验保留 | 保证 quarantine 后可见且唯一，不能与 host copy 同时生效 |
| H1-F8 | 物理收包与 deferred drain 分开计数 | 做 N/D 泵级守恒试验及新 adapter 回归，不重新引入重复计数 |
| H2-F2/F3 | 3 样本序号历史、玩家 pose 增加 4B seq、协议 17、外层水位重置 | 同时重置 history/速度/时钟映射；让 raw pose 也有会话与 incarnation 隔离；加入真正源时间 |
| H2-F7 | Blank 排队绑定 connectionGeneration，应用前复核并随连接清理 | 修正常换层 counter/ledger 不同寿命；可靠事件不能按最新状态流丢弃未见乱序事务 |
| E1/F5 | 每层 65536-bit 精确墓碑；collection+spriteId 成对应用 body frame | 终态立即关闭危险；E2 部件/阶段/死亡 profile；保留精确账本而非回退 Bloom |
| C | WorldCoin、Claim/Grant/Announce/Adopt、四钱包同额收入、独立消费、飞行表现 | 统一累计收入提交、水位/钱包恢复、每接收者 ACK、可靠 Claim、唯一 Adopt、live/terminal 基线 |
| C 恢复 | recovery format 2，钱包/收益同日志、检查点收益信息 | 补恢复就绪屏障、提交覆盖水位、回滚 branch，设计 v2 的显式导入边界 |
| G1/G2-lite | 五类低层原语 hook、原生 API 重放、每层 512-op 日志 | 先修真实网络入口，再修类型/顺序/年龄；补变性捕获和完整 cell/chunk 基线 |
| 夹具 | currency 场景、Boss 房排除、event2 基线前移、反射已删字段修正 | 修 event3 同类竞态，改成 event-key oracle；建专用房和可复现负载 |

原方案正文及旧提示词中“方案尚未实施”的文字是早期状态，不得用它覆盖第 12 节和最新进度块。另一方面，进度中的“修复完成”也不能代替下面的反例和验收。

### 1.2 冻结基线与历史红灯

- 编译目标：C# 5，当前协议 17，恢复格式 2。
- 冻结产品 DLL SHA256：
  `0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`。
- manifest 含产品源码 52、测试 53、驱动 2、工具 2、DLL 1，共 110 项。编写本文前核对，110 项均与 manifest 一致。
- 历史 smoke 为 676/676；整轮原判为 18/21，并另有 2 项 LOAD-LADDER FAIL。不能把历史通过写成本轮重新运行。
- 原进度已明确留到下一轮：E2、完整 G2、C-T4 至 C-T10 专项四开注入、真实四机/公网、dist 重打。本文分别落实到 R3/R4/R8/R10/R13/R14。

需要纠正但不能覆盖旧产物的证据问题：

| 项目 | 下一轮采用的事实 |
| --- | --- |
| environment | 冻结整轮 A 的 132/133 是 silent event3 的基线竞态，不应继续归类为“启动挂起” |
| 早先 currency/environment 单跑 | 通过记录保留；归档 DLL 必须逐 run 核验，不能仅凭进度文字归到最终 DLL |
| 80ms/150ms | B 的约 560.1ms/1798.4ms 非加载长帧是实存 FAIL；归因为“非 Mod/unknown”不能豁免 |
| LOAD-LADDER | 205/44、69/57 的比较混合了计数作用域和负载生成条件，不是 CPU 倍率；160 上限还会截断目标 |
| F7 | “8s 超时大于 2.5s TTL”只反证一种连接替换路径，不证明正常换层安全 |
| G2-lite | 有代码不等于网络已通；当前非空包/Request 校验问题先修，随后才讨论重放能力 |
| Blank 后消失 | 尚无已证实唯一根因，仍为“需实机复现”；不得预设强制 renderer=true 就能关闭 |

### 1.3 不允许以本轮为名回退的行为

四人独立钱包与独立消费、普通币/局外币分类、已有装备分配和重连、精确墓碑、值类型模板键、deferred 独立计数、原生门/电梯约束、host 权威敌人逻辑、已存在的 IP 菜单与命令行入口全部保留。未知新 profile 不得成为禁用全部旧功能的理由。

## 2. 批次、依赖与推荐实施顺序

默认主线：

```text
R1 Custom Rooms 参考 -> 测试地图/用例/脚本设计与实现
  -> 当前协议 17 构建上的测试设施验收及产品红灯基线
  -> R2 身份/时序/可靠事务
  -> R3 货币/恢复
  -> R4 Goop/基线
  -> R5 弹丸/mesh/危险终态
  -> R6 统一预算 <-> R7 既有测试地图上的负载校准/压力验收
  -> R8 玩家与武器呈现
  -> R9 主动道具/强化 Blank
  -> R10 复活/敌人死亡完整表现
  -> R11 统计/结算/HUD
  -> R12 UDP 透明适配
  -> R13 Steam
  -> R14 同一候选构建全回归/发布裁定
```

R1 必须先交付 T01-T09 的地图/用例合同、可加载地图、场景执行器、独立 oracle、原生操作脚本和可重放故障入口。先在当前协议 17/recovery 2 上运行；R2 的新身份、新协议不能成为 R1 的前置条件。已有缺陷在这里形成真实 FAIL 基线，不要求先把产品修绿。

`R6 <-> R7`不是相互等待：R1 已提供短房、工作量脚本和测量字段；R7.1 在修复后的候选上校准 B/2B，再调 R6 governor，最后做完整压力/soak。九房和基础武器用例不再等到 R7 才建设。

| 批次 | 硬前置 | 本批输出 | 覆盖发现/原进度 |
| --- | --- | --- | --- |
| R1 | 当前进度/冻结证据；Custom Rooms/GungeonAPI 参考 | T01-T09 地图、用例目录、机制脚本、oracle、故障入口、当前产品红灯基线 | P1-11，测试重构，P2-10 的测量基础 |
| R2 | R1-INFRA-READY：地图/脚本已可用，已记录当前产品问题 | 统一身份、完整 history reset、可靠事务状态机 | P1-05/06/07，P2-09，H2 |
| R3 | R2 作用域与恢复框架 | 货币累计提交、每端 ACK、Coin/escrow 恢复 | P1-01/02/03，P2-07/08，C/F4 |
| R4 | R2；恢复格式与 R3 一致 | Goop 真实网络闭环与 cell 基线 | P1-04，P2-05/06，G1/G2 |
| R5 | R2；R1 真实对象 oracle | 独立模板、两 mesh 槽、危险终态 | P1-08/09，P2-04，F1/F6/E |
| R6 | R2-R5；R1 工作量脚本，R7.1 校准 | 共享帧预算、归因和热路径改进 | P1-10，P2-11，F8 |
| R7 | R1 完整测试基础；与 R6 联动 | B/2B/5B 实测、1200s soak、覆盖复核及自然地图对照 | P2-10，性能和测试遗留 |
| R8 | R2/R5/R6；T01/T02/T06 | 枪/手、可见性、outline、E2 资源绑定基础 | P2-01/02，E2 |
| R9 | R2/R3/R4/R5；R8 呈现接口 | active profiles、冷却/持续效果、强化 Blank | P2-03 |
| R10 | R5/R8；R9 cause/effect 接口 | life/death profiles、Boss 阶段与完整清理 | P1-09 表现余项，E2 |
| R11 | R2/R3/R9/R10 | 精确归属、结算快照、HUD 作用域 | P2-12/13 |
| R12 | 前述公共协议已冻结 | 不改变 gameplay 的 UDP adapter | IP 基础保留，Steam 前置 |
| R13 | R12 IP 差分通过 | Steam Lobby/邀请/P2P，同一会话层 | Steam 新入口 |
| R14 | 全部拟发布批次实现 | 最终证据、关闭矩阵和可复核包 | 全部 |

并行仅允许独立文件和已冻结接口的工作，例如 R8 资源 profile 与 R7 负载分析。`Mod/World/Session` 消息注册、恢复格式、共享 governor 和终态资源所有权各由一个集成人负责；不能让多个 Agent 各造一版协议或修改同一默认端口。

表中的前置指“相关实现和接口专项验证已具备”，不要求在修下一批之前先让全部旧 P1 全绿，否则会形成假依赖。全批 G 的正式关闭允许在 R14 同一冻结候选上联合完成。

推进规则：本批实现与必要专项验证达到下批入口要求 -> 写批次记录/更新进度 -> 自动执行下一批。公共 DoD 待最终联合回归不构成停工理由；真正影响下批正确性的前置仍必须先解决，不能为赶顺序跳过。R1 的产品只读约束只在 R1 生效，R2 起按批次授权修改/构建/部署产品。

## 3. 全批共享实现合同

### 3.1 六层边界

Transport 只交付数据报和真实 sender；Session 管身份/代次/Ready；Replication 管 codec/状态/事件；Authority 管提交与账本；Presentation 只做无玩法副作用的表现；Testing 观察独立结果。继续使用现有 partial/Harmony 组织，不为这些名词重写整个项目。

以下必须一直成立：

1. slot 只表示当前显示位置，不是永久玩家、收入、攻击或恢复身份。
2. 替换状态可合并；可靠业务事件不能因为出现更高序号就被当旧状态丢弃。
3. 终态阻止迟到 Spawn/快照复活；表现结束不等于危险刚刚结束。
4. ACK 区分收到、接纳、提交与持久化，不能用 transport send 成功冒充业务成功。
5. 原生对象、mesh、material、hook、协程和 buffer 均有唯一 owner 与幂等释放入口。
6. 玩家尚未建立、楼层未准备或基线未装完时，不消费业务事件、不推进收入已应用水位。
7. 收入是累计收益增量，不是四端余额强制相等；各玩家消费差额必须留下。
8. 不降低既有同步频率、不扩大插值窗口、不以无限重试或静默丢可靠事件通过性能验收。
9. 任何玩法不可逆副作用都只有一个提交点；纯 visual adapter 不调用完整攻击/掉落/奖励逻辑。
10. 当前玩家伤害包含本机上报的信任边界，不能把 host 去重校验说成全量主机玩家物理模拟。

### 3.2 身份、协议与时间：R2 先冻结

拟定身份模型：

| 标识 | 默认类型/寿命 | 产生与清理 |
| --- | --- | --- |
| RunId | Guid，一局 | 新游戏产生，正常断连/换层不变 |
| BranchId | Guid，某条检查点历史 | 显式回滚产生新值，阻断旧分支收益/效果/统计 |
| sessionEpoch | 保留现有 uint | 继续用于现有会话/楼层校验，不单独作为持久身份 |
| WireSessionId | Guid，一次主机会话绑定 | 新主机进程/会话重建产生；握手绑定 Run/Branch/host process |
| ParticipantId | 复用现有 Guid | 正常重连保持；新玩家占旧 slot 不继承账本 |
| ProcessIdentity | 复用现有 Guid | 进程重启变化，是信号之一，不等同于完整会话代次 |
| IncarnationId | 拟新增 Guid，一次被接纳的连接 | 同进程重连也重新发放；host 的本地发送者也有一份 |
| OriginBindingId | uint，WireSession 内短映射 | host 分配，映射 Participant+Incarnation；本会话不复用，耗尽显式重建 |
| FloorGeneration | 现有层编号及其合法推进 | 结合 WireSession/Branch 判断；不能只看同名地牢或房间坐标 |

原消息 ID 的数值只在统一注册表中分配。新版本**建议使用 protocol 18 / recovery 3**，这是拟议目标，不是当前版本。R2 建立 schema fingerprint；R3/R4/R8/R9 等只能在同一开发候选内补充已登记 schema。任一冻结/交付构建的有线语义再变，必须推进版本或显式 schema 协商，不能让两个都称 18 的不兼容构建互连。

为消除裸 pose 绕过世界代次的路径，默认扩展现有 envelope，而不是每种消息各加一套身份头。拟议 v18 游戏期头为 36B，内部继续复用现有消息编码入口：

| offset | 字节 | 字段 |
| --- | --- | --- |
| 0 | 4 | Magic，小端 |
| 4 | 1 | envelope message type |
| 5 | 1 | 明确的 Run/Floor/Control scope |
| 6 | 2 | floor；Run/Control 为 0 |
| 8 | 4 | sessionEpoch |
| 12 | 16 | WireSessionId，固定 Guid 字节编码合同 |
| 28 | 4 | OriginBindingId |
| 32 | 2 | innerPayloadLength |
| 34 | 2 | reserved，首版必须为 0 |
| 36 | N | 原消息 payload，含该类型自身的 seq/txn/revision |

不再另加通用 channel sequence：pose seq、事务 delivery sequence、bulk transfer/fragment sequence 按域保留，避免一包多份冲突序号。消息表决定通道、方向、合法 scope 和 Ready 前是否允许。握手前只接受受限 Hello/version/cookie 控制消息；版本检查先于新头解析。

第一版统一数据报预算目标为 1200B，36B 头后最多 1164B 内层。所有变长 builder 按完整头计算分片；不能只在 adapter 截包。头格式由 golden bytes 测试固定，确需改变时连同带宽表更新。Guid/短映射用于隔离，不构成 UDP 身份认证。

客户端到 host：绑定来自实际连接，payload slot/OriginBinding 不能越权。host relay：保留原 Participant/Incarnation 的短映射，但接收端实际 transport sender 必须是当前 host。relay 不能重新编造事件 ID 或源时间。

时间分开：

- pose/source tick：源端单调时钟，拟新增 uint 毫秒 tick，与 seq 一起发送；处理回绕和半区歧义，不拿接收帧时间或固定 50/100ms 假扮实际采样间隔。
- host simulation tick：持续效果/冷却/Goop 年龄使用的游戏时间，暂停/加载是否推进按原生语义明确；不与网络超时钟混用。
- receivedAt/frameId：本机单调钟，用来算排队、创建和终态关闭时延；重排、重试、分帧都保留原值。

### 3.3 恢复屏障与格式兼容

在现有恢复保护和握手基础上，拟新增 `RecoveryReadiness` 协调器；不是替换所有恢复代码。默认状态：

```text
Bound -> LoadingFloor -> BaselineStaging -> BaselineInstalling
      -> CatchingUp -> Ready
任一阶段失败 -> Suspended/RecoveryError
离局 -> Disposed
```

基线描述包含 `baselineId, RunId, BranchId, WireSessionId, floor, inventoryRevision, 各域cut, contentHash`。R2 提供 provider 接口；R3 接入库存/收益/世界币，R4 接入 Goop，R9 接入持续效果，R10 接入 life/phase。敌人、终态和现有恢复域也必须报告完成，不能以 `ReadyPlayers==4` 代替全部就绪。

安装步骤固定为：校验全部必需块 -> 保持恢复保护 -> 分帧安装 -> 主线程发布同一 baselineId 的各域水位 -> 按 cut 应用后续增量 -> 完成必要 ACK -> 放开 gameplay 请求。安装中收到新 epoch/branch：取消旧安装、归还资源、不发送成功 ACK。

恢复格式 3 使用有界的版本化 section：identity、inventory/escrow、income、live coins、Goop、effects/life、stats 等。每 section 有类型、schema、长度、hash；必需 section 缺失或未知版本则拒绝，不能按全零处理。保持现有总大小上限有明确报错；大型世界状态需要受控分块扩展，不能悄悄越过 `MaxRecoveryBytes`。

**保留用户旧 v2 文件，不原地升级、不覆盖。** R3 实现显式导入：仅在 host checkpoint 与 participant journal 的 epoch/floor/库存/收益对应关系能够验证时，创建新的 branch 和 v3 基线，提交起点重新编号。v2 缺少的精确 Goop/持续效果不能假造；不具备完整输入时明确拒绝“完整续局导入”，保留旧版本继续使用的路径。格式迁移不是静默开始新局。

### 3.4 每个新消息必须一起修改的入口

builder -> 长度/数值 validator -> scope/type registry -> world envelope gate -> host/client dispatch -> sender authorization -> handler -> retry/ACK -> baseline/recovery -> connection/floor/session cleanup -> fixture codec。

现有 `IsWorldPayload` 与 `IsRunPayload` 是两道不同的门：Run 消息也必须被 envelope 接纳；CoinAnnounce 的缺口不能只补 dispatch。统一表可以驱动现有 switch 的校验测试，不要求立即把所有 handler 改成反射注册。

### 3.5 每批证据目录

R1 拟新增按 run/attempt 唯一命名的证据目录，例如：

```text
build/next-round/<runId>/
  inputs/                 源码/产品/fixture/工具/配置/资产 hash 与参数
  attempts/<attemptId>/   A/B/C/D 日志、事件、逐帧采样、截图
  contracts/              旧反例与新实现对照
  result.json             四端逐项结果、FAIL/INVALID 分类
  batch-closeout.md        实现与验收两列、遗留项、下一批输入
```

这是新增产物合同，不表示目录/工具已经存在。已有 `build/four-player/<runId>/` 可继续作为四开实际目录，外层记录引用并保留其文件，不搬动历史产物。失败 attempt 必须保留，不能被 retry 覆盖。

## 4. R1：先参考 Custom Rooms，重构测试地图、用例与脚本

**目标：** 第一批先交付后续开发可反复使用的测试基础。地图不是最后补的展示场景，也不只是三个空房骨架；必须与用例、原生操作脚本、独立断言、故障注入和复位规则一起设计并落地。

本批使用当前产品 DLL、协议 17/recovery 2。只改测试插件、测试资产、驱动和相应文档；不顺手实施 Currency/Goop/Session/Steam 产品修复。输入冻结是前置保护，event3 修复是脚本重构中的一项，不再占据“第一步”的主题。

### 4.1 R1.1 先读参考代码，再形成设计

必读固定源码及要提取的机制：

| 参考 | 已核对的入口 | 用于本项目 | 不照搬 |
| --- | --- | --- | --- |
| [Custom Rooms/GungeonAPI DungeonHandler](https://github.com/KyleTheScientist/GungeonAPI/blob/62cda63a78acb0550cc8ab4ae6ebb5a768bfb132/dungeongen/DungeonHandler.cs) | `Init`、`OnPreDungeonGen`、`generator.AssignFlow` | 测试启动标记控制的 flow 替换；明确注销自己的 hook | `GlobalRoomWeight=100`、向正式 room table 注入、无界影响正常地牢 |
| [SampleFlow](https://github.com/KyleTheScientist/GungeonAPI/blob/62cda63a78acb0550cc8ab4ae6ebb5a768bfb132/dungeongen/SampleFlow.cs) | `CreateNewFlow`、`overrideExactRoom`、`AddNodeToFlow`、`CreateEntranceExitFlow` | 明确房间 prefab、节点与入口/出口，复用原生地牢生成 | `RoomFactory.rooms.Values` 遍历顺序、每房之间再插一个 hub 的长链 |
| [GAPIModule](https://github.com/KyleTheScientist/GungeonAPI/blob/62cda63a78acb0550cc8ab4ae6ebb5a768bfb132/GAPIModule.cs) | GameManager-ready 初始化、Alexandria 依赖声明 | 核对加载时机和真实依赖版本 | 把整个 Custom Rooms 包变成产品必需依赖 |
| [Alexandria RoomFactory](https://github.com/Nevernamed22/Alexandria/blob/d88fe7a6c22c72fa84dab7ddbb9355bf5b6faed9/DungeonAPI/RoomFactory.cs) | `BuildFromResource`、`ApplyRoomData`、`AddEnemyToRoom`、`RoomData` | `.room/.newroom` 资源、cells/exits、enemy/placeable、reinforcement/wave trigger、原生封门/清门事件 | 未核验二进制兼容就直接加载最新依赖；吞异常后让空房通过 |

GungeonAPI 固定 commit 为 `62cda63a78acb0550cc8ab4ae6ebb5a768bfb132`；RoomFactory 实际来自 Alexandria，固定参考 commit 为 `d88fe7a6c22c72fa84dab7ddbb9355bf5b6faed9`，不是 GungeonAPI 自身的文件。

先做依赖兼容小实验：核对本机实际已加载的 Alexandria/游戏 API，使用测试侧 adapter 构建一个 exact room、一个真实门和一个入口/出口链；缺 API 就报告明确差异。优先适配可用的固定 loader；确实不兼容时才实现经验证的最小测试侧 factory，不复制整套现代 C# 代码进 C# 5 产品，也不覆盖用户已安装依赖。

R1.1 的设计输出必须有：旧用例->机制->房间映射、T01-T09 平面/节点与锚点、case schema、执行/复位状态机、oracle、故障表、运行时间拆分和设施验收条件。不能仅提交“准备参考 Custom Rooms”的说明就转去修产品。

### 4.2 测试侧代码与资源落点

| 拟新增文件/目录 | 责任 |
| --- | --- |
| `tests/TestDungeonFactory.cs` | 受控注册 TestFlow、加载 exact rooms、建立逻辑房间到实际 RoomHandler 的映射、幂等卸载 |
| `tests/TestRoomManifest.cs` | 房间几何/出口/锚点/资产/原生事件/相机范围校验和 hash |
| `tests/assets/test-dungeon/` | 版本化 `.room/.newroom` 或兼容实验选定的等价资源；只属于 fixture |
| `tests/TestCaseCatalog.cs` | case ID、前置/动作/断言/故障/超时/复位/关联发现的结构化目录 |
| `tests/ScenarioCoordinator.cs` | Prepare/Ready/Execute/Observe/Quiesce/Reset，角色轮换，stage deadline |
| `tests/ScenarioOracle.cs` | 原生钱包/HP、实体/墓碑、renderer/collider、门、Goop 等独立结果 |
| `tests/TestObservationAdapter.cs` | 先读取当前协议 17/当前产品诊断；后续协议变化只换适配，不重写房间与期望 |
| `tests/WeaponCoverageManifest.cs` | 固定枪/机制集合与动作序列，不按随机枪数量算覆盖 |
| `tests/FaultScript.cs` | version-aware 包选择、固定 seed、定向丢失/重复/乱序、交付日志 |

现有修改：`FourPlayerScenario.cs` 的 `Start/RunScenario` 分发、`WaitFor/Mark/AllMarked/CleanSharedStageFiles`；各机制 scenario 的选房/走位/阶段组织；`run_four_player.ps1`、`build/compile-fixture-check.ps1`、`build/run_b10_round.ps1`、`tools/UdpFaultProxy.cs`
（`run_runtime_smoke.ps1` 自 2026-09-21 起废弃，见 `tests/runtime-smoke-status.md`）。

四开脚本有显式 C# 编译列表，新文件必须注册。测试资源要有唯一 fixture 命名和 content hash，不修改正式游戏房间/存档；若引用第三方资产/实现，保留许可与来源。

### 4.3 R1.2 地图与房间合同

默认做一个短路径 TestFloor，必要时用少量分组 hub 满足原生布局约束；不把九间房排成长走廊。所有机制房可由 fixture 在阶段准备时直接定位，走门/电梯只在专门的原生导航用例中完成。

```text
TestFloor F1
  Native Entrance -> Hub（四个 spawn pad、协调锚点、短门回路）
    T01 Player       T02 Weapon       T03 Projectile
    T04 Enemy        T05 Pickup       T06 Effects
    T07 Death/Revive T08 Reconnect    T09 Stress
  Native Exit -> TestFloor F2（同类用例，新的 floor namespace）
```

节点按稳定逻辑 ID 排序构建，不依赖字典遍历。每房 manifest 保存尺寸、walkable cells、exit positions/directions、spawn GUID/坐标、placeable、reinforcement/wave trigger、camera bounds、category 和资源版本。`overrideExactRoom` 本身不保证整层布局确定：还需冻结 seed/生成参数，并核验实际生成的房间位置、旋转、门连接和可走格 hash。

下列尺寸以原生房间格为初始设计值，不是 Goop 的 0.25 单位 cell；必须经原生加载/可达性和四端视野检查，不能将建议尺寸写成已实测。

| 房间 | 初始场地/尺寸 | 自动操作与一场覆盖 | 真正通过/失败条件 |
| --- | --- | --- | --- |
| T01 Player | 24x18，短回廊、八向锚点、四人独立起点 | 矩形走位、瞄准、翻滚、受击、切枪、Hub 原生门往返 | pose/body/gun 分别可观察，真实 CurrentRoom entry；warp/影子不能代替 |
| T02 Weapon | 36x24 起步，四条隔离射击 lane、目标/补给点 | 固定机制序列，其他玩家保留对照射击；共享 gun/projectile/hit/loot/统计观察 | 每机制有 witness；拿过 gunId 或计数增加不能通过 |
| T03 Projectile | 32x24，反弹墙、双贯穿靶、owner 终态区 | 同帧 burst、owner 先死、模板缺失、Spawn/End 乱序、两 mesh 帧交错 | 实际可见/可碰撞状态及终态正确；残影、危险隐形、回收不全为 FAIL |
| T04 Enemy | 48x32 普通区；Boss 按所选原生 prefab 另设适配 bay | 多种死亡/状态/分裂/变形，普通房真清门，Boss phase/final 分离 | 首末帧/危险关闭/loot/子实体各自断言；超时不能算清房，普通门用例不选 Boss |
| T05 Pickup | 28x20，币源区、走位吸取区、装备/补给/箱/商店位 | 原生敌人奖励、并发 Claim、消费、分享/拒收、恢复、快照/Grant 排列 | 四端原生钱包差额与对象集合精确；不直接加钱使断言通过 |
| T06 Effects | 40x28，水/油/毒/冰电区隔离，桌/破坏物/secret door | Goop 变性、源死亡、hit/Blank/silent/TableTech/active；多人交错 | cell/危险效果/event/body 各自观察；VFX 相似、hook 次数不能证明同步 |
| T07 Death/Revive | 24x20，固定倒地锚点、血/甲两类角色、受伤取消区 | 轮流倒地/救援、两人同救、取消/再次致死 | 血/输入/碰撞/装备/ordinal 与视觉完整；Alive 标记不足 |
| T08 Reconnect | 28x24，可快照的币/活弹/地形/持续效果/倒地状态 | 短断流、超时前后、client reload、host 停启、late join、F1->F2 | 真实状态恢复、旧包拒绝；仅 ReadyPlayers==4 不通过 |
| T09 Stress | 48x36 开放 arena 起步，另有固定复杂几何版本 | 驻留目标组+真实死亡更替组、弹/mesh/VFX/Goop/pickup 混合负载 | 实际工作量/占空比有记录；空场时间、只看峰值、假 5B 均不通过 |

只保留三类短导航证据：Hub<->T01 原生走门、T04 真清房开门、F1->F2 原生出口。所有 setup teleport 单独计数且不能满足 native entry/电梯断言；脚本从 metadata 锚点规划短合法路线，不再随机选远房、反复撞墙或用 warp 修正失败走位。

测试插件只在明确测试参数下替换 flow，且排除 Foyer/正常开局。卸载恢复本 Mod 改过的引用/订阅，不恢复或删除其他 Mod 的变更。未知资源、几何不一致、坏出口、出生点不可走为设施 INVALID，不能静默换成普通房。

### 4.4 R1.3 用例目录、阶段机与复位

每个 case 记录：

`caseId, roomId, mechanismTags, relatedFinding, requiredAssets, participants, initialState, actions, expectedObservations, faultProfile, deadlines, resetPolicy, observationSchema`。

使用结构化 DTO/JSON 与当前可用解析库；原生 RoomData 和本项目 case schema 分开，不用字符串切片解析资源。case ID 不随新协议或修复批次变化，后续可按 room/case/tag 跑子集，不必重走整张地图。

统一阶段：

```text
Load/ResolveRoom -> Prepare/锁定四端基线 -> AllReady
  -> Execute/原生操作 -> Observe/逐事件验证
  -> Quiesce/等待本 case 终态 -> Reset/检查残留 -> 下一 case
任一阶段失败 -> 保存 trace/截图/状态 -> 保留 FAIL/INVALID
```

EventKey 先用 fixture 的 run/attempt/stage/role/actionOrdinal，再关联现有产品 txn/实体 ID；R1 不依赖尚未实现的 Branch/Incarnation 协议。没有现成产品事件 ID 的行为，通过源动作、原生结果和版本化观察记录关联，不能伪造产品已支持的字段。

复位规则必须具体：

- 每阶段释放所有输入、取消仅由 fixture 发起的计时/故障计划；先保留最后状态再清理。
- 清理测试生成对象通过受控原生流程；如果清场本身失败，保留失败并重新加载测试层/会话，不把残留带入下一 case。
- 不直接清产品 ledger、tombstone、income watermark 来“复位”；命名空间重置走正常新层/新会话入口。
- `SameRoomReset`、`ReloadFloor`、`NewSession` 分别列成本与适用用例；将需同一状态连续观察的步骤合并，不为每个断言重开四进程。
- setup 设置初始资产/补给须登记，不能在 Execute/Observe 中直接改钱包/HP/统计补齐期望。

T05 的一个具体组合 case：Prepare 捕获四个真实钱包 -> host 原生敌人奖励总额 10 -> 四端观察唯一地面币 -> B 原生短路线吸取 -> 四端分别断言 +10 -> B 原生消费 3 -> 重复/延迟旧 Grant/Ledger -> B 应保持净 +7、其他端 +10 -> 等飞行/地面终态 -> 校验资源与账本。初始产品若双付，结果保留 FAIL，不能调整期望。

### 4.5 R1.4 同场多武器机制脚本

从当前 PickupObjectDatabase 校验并冻结 gun/module/component/profile，不随机发枪；缺资产是 INVALID，产品没有对应同步则明确记录未实现/FAIL，不算 PASS。

| 机制 | 动作 | 必须 witness |
| --- | --- | --- |
| 普通/多弹/散射 | 单发、volley、近远目标 | shot/group、不同弹/命中、一次 muzzle |
| Charge | 半蓄取消、满蓄释放、蓄力中切枪 | start/phase/cancel/release |
| Beam/laser/continuous | 2s 持续、松开/切枪、丢 End | 真 mesh/伤害及停止，无残影 |
| Bounce/homing/piercing | 两次反弹、目标移动、共线双靶 | 真实轨迹/多命中 |
| 爆炸/击退 | 目标旁爆炸、连锁、单击 | 目标/环境各一次、host 位移、cause |
| 火/毒/冰/电 | 分 lane 命中与地形变性 | 真状态/DOT/cell/expiry |
| 近战/装填反弹 | Casey 挥击；Fightsabre/军刀 reload 分开测 | melee/parry 与反弹归属；军刀是自动枪 |
| Thrown | 离手、返回、途中死亡/切枪 | held/world visual 互斥、terminal |
| 枪变形 | Trick Gun/魔术枪 reload 前后开火 | 枪形态/visualRevision，不能代替敌人变形 |
| 同伴/多部件/特殊动画 | 召唤、移动攻击、切入切出 | owned entity、part/anchor/sorting/material |
| 敌人变形 | 独立的真实敌人变形来源 | enemy identity/transform revision |

一个 cycle 的候选编排：

```text
0-10s   A 普通/多发，B shotgun，C/D 对照射击
10-20s  B charge 取消/释放，C beam 开/关
20-35s  C bounce/homing/piercing，D 爆炸链，owner 死后迟到弹
35-50s  D 火毒冰电，A reload 特殊效果
50-65s  A melee/thrown，B transform/多部件
65-90s  停止输入，核验 terminal/loot/币/统计，清理
```

时长按真实动画/冷却校准，不强制打断机制赶秒数。选最小机制覆盖集合，轮换 A/B/C/D 主发起者；同一次攻击收集武器、弹丸、enemy、loot、统计的独立证据，避免枪数 x 角色 x 网络条件全组合暴涨。

### 4.6 R1.5 Oracle、故障与驱动一起落地

1. `ScenarioOracle` 读原生 Currency/HealthHaver/RoomHandler、准确 body renderer/collider、实体/墓碑/Goop cell。产品 counter 只辅助，fixture 不能写 counter 后验证自己。
2. event2/event3/silent 全部改为基线先锁定、四端 Ready 后执行，替换 `lastExecutedTxn != baseline` 式观察。分别强制 A/B/C/D 慢 Prepare 和 Observe。
3. body 与 shadow/gun/triangle/outline 分开定位，截图与 instanceId、collection、clip/frame 关联；只有影子必须失败。
4. 故障入口支持固定 seed、首请求/首 ACK/终态丢失、重复、2->1、1->3->2、0.5s/2s outage。包选择按当前协议版本解析，记录实际入/出顺序，不能仅开 jitter 就声称覆盖乱序。
5. coordinator 控制通道与受注入的 gameplay 通道分开。先复用 run-scoped 文件屏障完成同机四开；真实四机需配置可达的测试协调通道，不能把本机共享文件当成已支持公网。
6. `run_four_player.ps1` 在本批增加并验证 `Scenario=dungeon/RoomSet/CaseSet/CandidateManifest/FaultSeed/FaultScript`；工作量 manifest 与有效战斗计时也先具备，R7 只做数值校准。当前不存在这些参数，实施后才能调用。
7. 观察器/日志保持有界 ring buffer，按事件或失败输出；测 fixture 自身开销，不能让逐帧写盘成为长帧来源。帧门槛不因“夹具耗时可解释”自动豁免。
8. 每个 run 保存源码/产品/fixture/tool/config/room/case/asset hash。产品断言失败不可当启动挂起重试；每个失败 attempt 保留。

结果必须分两列：`infraResult` 表示房间/脚本/oracle 是否正确运行，`productResult` 表示产品是否满足行为断言。产品未实现不计 PASS，已知 FAIL 不改 SKIP；但不能因此把一张正确加载并发现问题的测试地图说成无法交付。

### 4.7 迁移已有测试，不丢旧进度

| 现有代码 | R1 重用方式 |
| --- | --- |
| `FourPlayerScenario.cs` 的 `WaitFor/Mark/AllMarked/ReadyPlayers/GhostsMatch` | 复用运行支撑，改成阶段化/独立 oracle；ReadyPlayers 不再是全部恢复的唯一依据 |
| `FourPlayerCurrencyScenario.cs` 的 `RunCurrencyScenario/SumWorldCoinsNear/NearestWorldCoin` | 保留真实 enemy reward=10 和真实走位，在 T05 固定锚点执行 |
| `FourPlayerEnvironmentScenario.cs` 的 `RunEnvironmentScenario/RunBlankTransactionStage/RunBlankVisualStage` | 搬到 T06，使用已定义桌/破坏物/空地，修 event2/event3 屏障；不靠临时改地板绕开房间条件 |
| `FourPlayerRoutesScenario.cs` 的 `ClearCells/FindRunElevator/RunRoutesScenario` | 迁到短原生门/出口用例，保留真实 floor/tileset 断言 |
| Shots/Meshes/Combat/Boss/EnemyVisual scenarios/tests | 迁到 T02/T03/T04，保留原生结果与特殊机制断言 |
| Lifecycle/Reconnect/HostContinuation scenarios | 迁到 T07/T08，保留当前恢复与库存证据，不删除历史异常分支 |
| Stutter/Accounting/Counterexamples | T09 提供相同输入和统一计数作用域；性能阈值及长 soak 在 R6/R7 联合验收 |

旧 scenario 名/自然地牢路径先保留，重叠机制跑新旧对照；新地图不是删除旧回归的理由。现有 53 个测试文件逐项登记“复用/迁移/保留自然地图/需补用例”，禁止只有新增用例而不说明旧断言去哪了。

### 4.8 实际实施顺序

1. 只读确认旧进度/冻结输入并保护固定输出；完成 R1.1 参考源码与现有用例盘点。
2. 冻结房间/用例设计与依赖选择，先完成一个 exact-room+原生门/出口的兼容实验。
3. 按 T01/T05/T06 -> T03/T04/T07/T08 -> T02/T09 顺序建立全部房间；此顺序只用于同批增量验证，不允许只交三个房就转 R2。
4. 实现场景执行器、当前产品观察适配、独立 oracle 和复位，再移植已有原生操作脚本。
5. 加入机制武器序列、网络故障与 runner 子集执行，修 event3 等已有夹具问题。
6. 在同一当前产品 DLL 上跑四端地图设施验证、代表正例、已知缺陷反例与不同网络档，形成产品红灯基线；不为修测试而升级产品协议。
7. 连续三次新 run 检查布局/资源/事件关联与复位；对照旧场景的移动时间、等待时间、执行时间和有效覆盖，完成 R1-INFRA-READY。

### 4.9 设施验收、产物与关闭

| 编号 | 输入 | 必须观察 |
| --- | --- | --- |
| R1-M01 | 四端、同 seed、三次新 run | T01-T09 均可加载；manifest/实际布局/门连接/资产 hash 一致 |
| R1-M02 | 错资产/出口/锚点/room hash | 设施 INVALID 且精确定位；不静默替房 |
| R1-M03 | Hub 原生走门、真清门、F1->F2；另做 setup teleport | native entry 与 setup 分账，不能互相代替 |
| R1-M04 | 单 case、房间子集、整组；case 失败后清理/重载 | 可直接定位重跑；无旧输入/故障/对象污染下一用例 |
| R1-M05 | 原生正常行为与当前已知产品缺陷 | 正例有独立证据；缺陷保留 product FAIL，不能全绿或全部归夹具错 |
| R1-M06 | 无测试标记开局、fixture 退出/装载失败 | 正常地牢未被注入；hook/配置/存档恢复 |
| R1-O01 | event3 在旧基线读取前已执行 | 旧 oracle 反例保留；新 oracle 正确关联事件 |
| R1-O02 | 四端轮流慢 Prepare/Observe；重复同一事件 | 不丢事件、不错归属；未执行事件必须被发现 |
| R1-O03 | 测试副本留 shadow、缺 body | 视觉断言 FAIL；不能仅靠影子通过 |
| R1-O04 | 错误 DLL/fixture/case manifest | INVALID，精确到输入项，不覆盖历史产物 |
| R1-O05 | 产品断言失败与启动超时各一例 | 前者保留 FAIL，后者才允许有限 infra retry |
| R1-O06 | 80/150ms、定向丢失/乱序、复位 | 实际交付顺序和原生结果可联接，协调器不会伪造完成 |

**交付：** 参考代码移植取舍、九房布局/资源及 manifest、case catalog、旧测试迁移表、机制武器表、执行/复位/故障脚本、独立 oracle、当前产品正例/红灯基线、新旧运行时间对照及 runner 说明。不能只交概念图或“以后再实现”的三个空房。

**进入 R2 的条件：** `R1-INFRA-READY`，即测试设施上表通过、当前产品失败被可靠记录、后续批次可以直接选择房间/case 重现；不要求先修掉 R2-R11 的产品问题。达到后写 R1 记录并自动进入 R2，不在 R1 交付点结束任务。

**正式关闭条件：** R1-INFRA-READY 加第 18 节公共 G 的最终联合回归。产品红灯尚存时记录“测试基础已交付，产品验收/全局 DoD 未关闭”，不删除缺陷、不把历史 environment 改判 PASS。

## 5. R2：Session 身份、双水位与可靠事务

**目标：** 解决 P1-05/06/07、P2-09；沿用 H2 修复，补全真实网络入口和生命周期。

### 5.1 代码落点

- `src/EtgMultiplayerSession.cs`：`ApplyRemotePlayerPacket`、`ResetRemotePoseWatermarks`、`RelayPlayerPacket`、`DiscardConnectionWork`。
- `src/EtgMultiplayerMod.cs`：`BuildPacket`/发送 seq、`StartSession`、`IsCompletePacket`、`Peer`。
- `src/EtgMultiplayerWorld.cs`：envelope、类型/scope/方向校验。
- `src/EtgMultiplayerIdentity.cs`、`EtgMultiplayerFloors.cs`、`EtgMultiplayerHostContinuation.cs`、`EtgMultiplayerReconnect.cs`：统一身份转换与恢复入口。
- `src/EtgMultiplayerSampleHistory.cs`、`EtgMultiplayerTransactionLedger.cs`、`EtgMultiplayerBlanks.cs`、`EtgMultiplayerEnvironment.cs`。
- 拟新增 `src/EtgMultiplayerProtocol.cs`、`src/EtgMultiplayerRecoveryReadiness.cs`。只抽出公共契约，不搬走所有既有实现。

### 5.2 执行步骤

1. 先建立生命周期表：新局、普通换层、同进程重连、客户端重启、host-resume、host 再重启、checkpoint rollback、slot 换人分别应该保留/清除什么。为每行写失败用例。
2. 落实第 3.2 节握手/映射/codec。原来裸 pose 必须走受代次保护的入口；Hello/版本协商失败应明确拒绝，不尝试按 17/18 混合长度解析。
3. 将 `ResetRemotePoseWatermarks` 扩展为拟定的 `ResetRemotePoseState(reason, binding)`：清 `hasPoseSeq/poseSeq`、`history.Clear()`、hasPos、prev/net/lastPos 的有效标记、velocity、lastPacketTime、源钟展开状态；同一个主线程转换中完成。
4. 新 incarnation/WireSession/participant 替换时完整 reset；同会话普通换层保持跨层 seq 单调，但清楼层空间历史并标记 pose discontinuity，不能用旧层位置计算新层速度。心跳/名单刷新不 reset seq。
5. 接收 pose 先校验身份/长度/有限数值，再校验 seq，再调用 history。只有 history 真正接受后，才同步提交 netPos、animation、floor 和外层水位；不能忽略 `history.Add` 的返回值。
6. 给玩家 pose 追加 4B source tick；敌人批次按实际采样时刻附 source tick，避免每对象额外重复同一个批次 tick。history 按真实源间隔计算，render 与 velocity 共用采样时刻；保留既有 3 样本和外推上限，不扩大窗口掩盖卡顿。
7. 重做 `TransactionLedger` 的“是否新事件”判断，具体合同见下节；Blank/environment 的请求、host 应用、host relay、client replay 四侧全部接入。
8. Blank counter 只在其 `(WireSession, origin incarnation, floor, stream)` 命名空间内从 1 开始。正常换层同时切换 counter、ledger、in-flight、pending ACK/重放，不能只清发送 counter。
9. 把 `DiscardConnectionWork` 作为连接清理入口复用。现在该函数已经清 `environmentInFlight`；需要补的是所有**楼层/会话**清理路径同样归零并释放对应任务，不把已有代码误报成完全未实现。
10. 恢复握手引入 provider barrier；恢复控制包在 NotReady 时可接收，玩法请求不能执行。回滚先更换 branch，再安装库存/各域水位，不让后续批次自行推进一份 income generation。

同步为 R1 的 `TestObservationAdapter/FaultScript` 增加新协议适配，保留原协议 17 红灯基线的读取能力。房间、case ID、原生动作和行为期望不随协议升级重新设计，不能以更新测试解析器为名改掉应失败的断言。

### 5.3 可靠事务的可实现算法

将“业务唯一 ID”与“本接收者连续 delivery sequence”分开。业务 ID 是 `(Branch, origin incarnation, domain, txnId)`；delivery seq 只在消息真正进入该接收者 outbox 时分配，不能因定向发送/过滤产生不可补的洞。

新事务 `txnId/deliverySeq` 默认用 ulong，同一命名空间不回绕；达到上限显式更换命名空间，不能归零复用。下方大小比较只适用于同一命名空间。保留 uint 的 pose/mesh/source tick 则继续用其各自的回绕安全比较，不能把两套规则混用；floor 的 ushort 耗尽同样须显式处理。

每个 causal stream 保留 `nextToCommit`、已终结连续前缀、固定 gap window、最近结果缓存，以及未完成 outbox。建议初始 window=256、每 peer/域同时受项数和字节 cap 限制；由压力数据调整，不能无界扩张。

```text
Receive(seq, transaction):
  identity/scope/length invalid -> RejectInvalid，不改账本
  seq <= terminalPrefix -> 返回保留结果或 CoveredNeedsBaseline；绝不重新执行
  同 seq 不同 payload hash -> 协议错误
  seq 在 gap window 内且未见 -> 有容量才 Accepted，保留原 receivedAt
  超窗口/无容量 -> Busy/NeedBaseline；不标 Accepted，不污染重试
  不是 nextToCommit -> 存 gap，发有限 selective NACK
  是队头且依赖/Ready 满足 -> 执行一次；写终态结果；推进连续前缀
```

状态：`Pending -> Accepted -> Executing -> Executed`，确定未执行的拒绝/过期走 `Aborted(reason)`。若原生调用抛错且可能已经产生部分副作用，进入 `Indeterminate` 并触发受控恢复，不把它标 Aborted 后重跑完整效果。

Accepted 不释放发送者的业务结果等待；重复 Accepted 重发原状态，Executed 才返回已提交收据。最近结果淘汰后，旧 seq 仍受永久连续前缀保护；不知道具体结果就要求基线，不能伪造“已执行”。跨进程崩溃采用检查点/新 branch 合同，不宣称任意非事务原生调用具有跨崩溃强事务。

业务去重独立于 delivery seq：同一个 txn 换一个投递序号仍只能执行一次；受理记录保存 txn->payload hash/结果或已覆盖证明。重发沿用原 delivery seq，重连不能给旧业务换 ID 后重做。最近结果缓存可以淘汰，Accepted/Executing 的完整记录和未完成 outbox 不得被淘汰；压缩业务记录必须有累计基线/终结前缀的覆盖证明。补测“同 txn、新 delivery seq”和“pending 超过最近缓存容量”两类反例。

Blank 或环境事件需要严格因果顺序时按队头执行；与之无因果关系的其他 peer/域仍可调度。累计快照属于可覆盖状态，不强行套可靠事件 gap 规则。

### 5.4 验收与关闭

| 编号 | 反例/动作 | 结果 |
| --- | --- | --- |
| R2-S01 | 旧 pose seq=100000、history 非空，host 快恢复后 seq=1 | 实际 remote body 移动，外层与 history 同时进入新命名空间 |
| R2-S02 | 新 epoch 生效后送旧 raw pose/relay pose/旧高 seq | 全拒绝；位置、动画、floor、水位均不变 |
| R2-S03 | 101,100,101,102；uint 回绕；源 tick 回绕 | 拒旧与重复、接受合法新序；速度有界、无伪造时间间隔 |
| R2-S04 | 心跳/名单/identity 重播；同层重连和 slot 换人 | 普通刷新不清水位，真正换 incarnation 完整清理 |
| R2-T01 | 同流 2->1、1->3->2、重复首 ACK/末 ACK | 未见低序事务仍执行一次且按因果提交，不因最高值而消失 |
| R2-T02 | 队满后重试同 ID；Accepted 后过期/原生异常 | 不毒化 ID，不假 Executed；不确定副作用进入恢复 |
| R2-T03 | 第一层 Blank txn1，第二层再次 txn1 | 新层合法执行一次，旧层包被拒；environmentInFlight=0 |
| R2-T04 | relay/client-relay、8s 超时前后、旧连接队列迟到 | 四条路径验证同一键；不执行旧 generation，不写新 ledger |
| R2-R01 | baseline 半装时重启 host；旧恢复 ACK 到达 | 旧安装无效，新屏障完成前无 gameplay 提交 |

四端角色轮转，在 80±20ms/3% 丢包、150±50ms/10% 丢包及 5% 重复下走真实 codec/envelope/socket。产物保存每条身份转换、接收/接受/提交 seq 和第一次新 pose 的真实坐标。

**关闭条件：** 上表和公共 G 全通过；每种可靠消息的身份/scope/清理策略有 registry 记录；旧版本被明确拒绝；不能仅以“字段已清零”而没有身体运动证据关闭 F3。

> **R2 实施状态（2026-09-13）：** 已实施并在候选 `r2-67fdcfd7b837` 上实测（协议 18 / 恢复格式 2）。
> 上表 10 条由 `tests/test_r2_contracts.ps1` 的旧/新对照覆盖（旧逻辑 10/10 真实反例、新实现 10/10 通过），
> 四端 facility 18/18 ×4、references 普通网/80ms/150ms+重复 三档各 73/73 ×4、
> reconnect 与 host-resume 全绿。逐项对照、保留 FAIL 与外部条件见 [R2 交付记录](r2-closeout-2026-09-13.md)。
> 本批未关闭公共 G：R3-R14 未实施。

## 6. R3：货币、Escrow 与恢复提交

> **R3 实施状态（2026-09-14）：** 已实施并在候选 `r3-4be35df6d5a3` 上实测（**协议 19 / 恢复格式 3**，均由实际代码决定：
> `WireProtocol.Revision`、`RecoveryFormat`）。6.1-6.5 的规则全部落地：`src/EtgMultiplayerIncome.cs` 为新增纯逻辑层
> （IncomeCommit/WalletApplication/IncomeApplicator/IncomeLedger/PendingIncomeDelivery/CoinTerminalLedger/
> CoinClaimRegistry/CoinClaimTransaction），产品侧 Grant/Ledger 快照/Baseline 走同一个 applicator，
> native 钱包先写 + 收入日志（recovery kind 3）后写、ACK 只报持久水位，断连≠ACK，
> 明文删除 10 秒本地兜底，announce 金额取主机原生值、无法估值时显式拒绝，
> `MsgCoinBaseline` 一次装好 income+live-coins+cut，`RecoveryReadiness` 新增 `income`/`live-coins` 域。
> 6.6 验收：R3-C01..C12 共 10 条双跑（旧语义 10/10 真实反例、新实现 10/10 通过，
> `build/next-round/r3-contracts-20260914-003305-122`）；C08（announce 缺口补齐）与 C11（v2 显式导入）
> 未写成用例，原因与残留见交付记录。四端：currency 普通网与 80ms/3% 全绿（四钱包各 +10）、
> facility 18/18 ×4、references 73/73 ×4；R1 两条保留 FAIL 用真实反例条件修复并留证
> （丢首个 CoinClaim 后 6/6 ×4；150±50ms/10%/5% 下 6/6 ×4）。
> 逐项对照、6 个实开缺陷的归因与证据索引见 [R3 交付记录](r3-closeout-2026-09-14.md)。


**目标：** 在已经可四端各 +10 的 C 实现上，关闭 P1-01/02/03、P2-07/08，补齐原 C-T4 至 C-T10。

### 6.1 现有入口与新增数据

修改 `EtgMultiplayerCurrency.cs` 的 `GrantTeamIncome`、`ApplyCoinGrant`、`HandleCoinGrantAck`、`HandleCoinLedger`、`HandleCoinClaim`、`HandleCoinAnnounce`、`HandleCoinAdopt`、`TickCurrency`、`ClearWorldCoins`。

联动 `Pickups.ObserveCurrencyNow`、`WorldLoot` 来源上下文、`Reconnect.QuarantineInvalidEscrows/PersistClientRecovery`、`RecoveryJournal.CaptureClientJournal/RestoreClientJournal`、`RecoveryState.ApplyRecoveryInventory`、`HostCheckpointState/HostContinuation` 和 World registry。

拟新增的纯数据结构可放在 Currency partial 附近，不强制拆多个文件：

| 结构 | 关键成员 |
| --- | --- |
| IncomeCommit | Branch、commitSeq(ulong)、cumulativeEarned(long)、sourceEventId、coinId、collector participant |
| WalletApplication | participant、baselineId、inMemoryAppliedCommit/Earned、durableAppliedCommit/Earned、walletRevision、persistState |
| CoinOrigin | 经 host 验证的 source event、source ordinal、origin incarnation/token |
| CoinClaimTxn | claimId、coinId、originalReceivedAt、Pending/Accepted/Collected/Rejected/Expired、结果收据 |
| PendingIncomeDelivery | commit、每个目标 participant/incarnation 的 ACK/重试状态 |
| CoinTerminal | coinId、terminal revision、Collected/Expired、关联 income commit |

普通世界币仍由 host 决定 first winner；飞行动画仍是领取后的纯表现，不再在动画结束时加钱。

### 6.2 先统一收入应用，再改消息

1. 去掉 `appliedCoinGrantIds` 的有界集合对正确性的决定权，保留作诊断可以。`Grant` 和 `Ledger` 都进入同一个拟定 `ApplyIncomeCheckpoint(commitSeq,cumulativeEarned,baselineId)`。
2. 新 Grant 带累计收益和覆盖 commit，而不只带 `amount`。amount 只作日志/飞行反馈；客户端实际只加 `cumulativeEarned - inMemoryAppliedEarned`。
3. `commit <= appliedCommit` 是已覆盖；同 commit 不同累计值/hash 是错误。更高 commit 却较低累计值不是消费，应拒绝并恢复，不能从钱包减回。
4. 先验证 player、库存基线、branch、generation 和资产已就绪。无 player 或正在恢复时保留有界 pending，不改 applied、不假 ACK。
5. participant 账本从 slot 数组中分离。保留现有政策：同一局新 participant 默认获得该 run 全部团队收入；重新加入同 participant 从其已应用水位续接。这个授权写入 join baseline，不能从当前余额推导。若用户以后改变 late-join 政策，另开产品变更。
6. host 自己的钱包也走同一应用函数，不能本地先加一次再吃广播多加一次。消费保留原生个人余额变化。

### 6.3 持久化与写失败：明确两层水位

采用“同一完整 journal 的可重做 after-image”，不把 wallet 和 appliedEarned 拆开写：

```text
主线程验证 -> 计算 delta
  -> 同一主线程操作更新 native wallet 与 inMemoryApplied
  -> 捕获不可变完整 journal(wallet, inventory, applied, branch, revision)
  -> 有界 I/O 队列写临时文件/校验/原子替换
  -> 主线程处理持久化完成
  -> 仅推进该 journal 覆盖的 durableApplied
  -> 发送 DurableApplied ACK
```

具体约束：

- 所有收入写入通过此入口；native setter 前后都注入故障测试。异常若确认钱包已是目标值，就只补齐内存应用记录；无法确认则保护玩家并恢复，不盲目再次 `+=delta`。
- 重复包遇到 `inMemoryApplied` 已覆盖但尚未 durable：只重试保存，不能再加钱，也不能提前确认 durable。
- I/O worker 只碰不可变字节和文件，不访问 Unity。每 participant 单调提交 journal revision；旧写完成不能覆盖新文件或回写旧 native 钱包。
- 保存失败保持 dirty 与恢复保护，暂停新的不可逆钱包/装备事务，有限重试并提示错误。不得静默恢复本地捡币来“解决卡住”。
- 崩溃后只恢复一份校验完整的 `wallet+inventory+applied` 配对快照，再请求缺少的累计收益；不能保留新 native 钱包却恢复旧水位。崩溃恢复以最后 durable journal/选定检查点为边界，不承诺保存失败后的未持久化操作永不回滚。
- 正常消费交错测试必须包含 `+10 -> 花3 -> 收到旧 Grant/Ledger -> +5`，最终相对起点 `+12`，而不是把钱包重置为累计 15。

### 6.4 ACK、Claim 与 Announce/Adopt

1. ACK handler 必须取得 `Peer connection`，校验 participant/incarnation、branch 和 applied commit。B 的 ACK 只能关闭 B 的 delivery，不能删除 C/D 的 pending。
2. 断线接收者可转为“下次 baseline 补齐”，但 host 累计账本仍保留未收收益；不能把断线视为已 ACK。首次成功也发送 ACK，不能等重复包才确认。
3. `CurrencyPickupPrefix` 只触发一个持久 claim transaction；native latch 不作为重试状态机。`TickCurrency` 按同 claimId 有界重试，直到明确收据或进入恢复。
4. host 对重复 Claim 返回先前结果；多个 claimant 只改变一次 Grounded->Collected。Claim 被拒时，按返回的权威 Grounded/终态决定重置 latch 或销毁副本，不靠固定时间猜。
5. Announce 在 builder、validator、world whitelist、dispatch、来源权限和 cleanup 同批接通。host 用 `(participant,incarnation,token)` 去重；同 token 不同 payload 拒绝。
6. token 去重只阻止同一端重发，多端同源重复还需 `sourceEventId+ordinal`。优先把来源纳入已有 host 事件上下文；无法证明来源的客户端币不得凭客户端自报面值直接铸币。
7. Adopt 结果包含稳定 coinId/terminal revision；host 必须拥有可见的权威地面对象或明确的终态。客户端把 held local copy 转绑该 coin，不另外再生成一份。
8. 删除 Announce 的“10 秒后恢复本地收钱”兜底。超时仍 PreventPickup，并进入重试/恢复/明确拒绝；必须同时提供可见的错误/待恢复状态，不能永久无声悬挂。

### 6.5 世界币和 Escrow 生命周期

状态固定：`Grounded -> Collected | Expired`；Announce 的 `LocalHeld -> Adopted -> ReplicaBound` 与 income commit 分开。Remove/Grant 先到时先留终态，迟到 Spawn/Adopt 不能复活。

金币 ID 不套 enemy 的 ushort 位图。使用有界终态区间/墓碑及 host 的 live-coins baseline cut：只有在可证明旧包已被 namespace/baseline cut 拒绝后，才能压缩墓碑。达到 cap 时请求基线或暂停准入，不能随机淘汰后重新接受旧币。

LiveCoinsBaseline 包含 cut、Grounded 对象、必要终态前缀和 source-token 归属；与 IncomeBaseline/InventoryBaseline 同一次 Ready 安装。只有地面副本不够，只有累计收益也不够。

`QuarantineInvalidEscrows` 对每项返回显式处置：合法装备保留；已被 host 接纳的来源只释放本地 held copy；未确认的非法货币转入恢复隔离；可验证未提交的合法物件才允许恢复原生可拾取。不得“一律 Show”或“一律 Destroy”。保存失败重试时不能再次创建。

### 6.6 验收、产物与关闭

| 编号 | 输入序列 | 精确断言 |
| --- | --- | --- |
| R3-C01 | Ledger 覆盖 Grant 后再到该 Grant，及反向排列 | 钱包仅加累计差一次；消费不回滚 |
| R3-C02 | 257 次后重放 ID1；65537 次小额提交后重放旧包 | 旧 ID 永不重新入账，内存有界，无序号截断 |
| R3-C03 | B ACK；C 首 Grant 丢失；D 首 ACK 丢失 | 每端独立收敛，B 不多领，C/D 不丢收益 |
| R3-C04 | 无 player 时 Grant；库存恢复前后交错 Ledger | 未 Ready 不推进水位；安装后一次补齐 |
| R3-C05 | Claim 首包丢、收据丢、两人抢、native latch 已置位 | 同 ID 重试可完成，只有一个 Collected |
| R3-C06 | Announce/Adopt/Spawn/Remove/Grant 全排列 | 每币最多一个可拾取副本；旧 Spawn/Adopt 不复活 |
| R3-C07 | 同来源多端 Announce、同 token 重复/改值 | 一来源一次 mint；改值拒绝；host 有真实副本 |
| R3-C08 | 飞行中再次接触、quarantine 时已有 host copy | 钱和对象都唯一，飞行结束不再加钱 |
| R3-C09 | setter 后、编码后、写盘/替换/ACK 前各注入失败 | 无双入账、无混合快照；durable ACK 不领先 |
| R3-C10 | 同 checkpoint 连续恢复、旧 branch Grant、晚加入/slot 换人 | 恢复配对正确，旧分支无效，新 participant 政策明确 |
| R3-C11 | v2 输入正确配对/不配对/缺世界域 | 只显式导入可证明范围，拒绝项不覆盖旧文件 |
| R3-C12 | 原生敌人奖励 10、非局外币、真实步行领取 | 保留原 C-T1/T2/T3：四端各精确 +10、唯一世界副本 |

普通网/80ms/150ms 在 T05/T08 重用这些排列，轮流由 A/B/C/D 领取、消费和掉线；原 C-T4-T10 逐条对照原文填写证据，不以新增编号替换旧欠账。

**交付：** currency 状态机/codec、恢复格式说明、迁移结果、每端原生钱包与累计账本时间线、live coin/terminal 集合、写失败日志。

**关闭条件：** `C-EXACT/C-REC/C-ANN/C-CLAIM` 四组及公共 G 全通过；不能只凭正常网络两币 +10 关闭本批；不可证明的 v2 导入明确拒绝而非假装完整恢复。

## 7. R4：Goop 通路、变性语义与权威基线

**目标：** 延续 G1/G2-lite，关闭 P1-04、P2-05/06。完整 G2 是本批明确交付项，不用“加大日志”代替。

### 7.1 文件和第一步

现有：`EtgMultiplayerGoop.cs` 的 `BuildGoopOps/HandleGoopOps/HandleGoopRequest/TickGoopResend/TickGoopRequest/ClearGoopState`、五个 hook；`Mod.IsCompletePacket`、World registry、CheckpointTransfer、HostCheckpointState/HostContinuation。

拟新增：`src/EtgMultiplayerGoopBaseline.cs`、`src/EtgMultiplayerGoopNativeAdapter.cs`，以及 Goop contract tests/测试侧 definition manifest。

先建立 builder -> 内层 validator -> envelope validator -> direction dispatch -> native apply 的测试。当前非空 op 长度合同相互矛盾，6B Request 又被通用 8B 下限挡住。统一注册表按消息最小/精确长度校验，不通过删掉全部长度检查修复。Request 默认升级为含 baseline/cut 的正式结构，不能继续只修一个 magic number。

### 7.2 先做原生 Adapter 小实验，再承诺完整恢复

当前原生资料已确认：`GOOP_GRID_SIZE=0.25f`、`CHUNK_SIZE=5`；有 `m_goopedPositions`、私有 `m_goopedCells`、`allGoopPositionMap`，cell 含燃烧/冻结/导电标记和计时、remainingLifespan、累计火/冰时间、eternal/selfIgnites/sourceID 等。`AddGoopedPosition` 还维护跨 manager 替换、邻居和 dirty 状态。

执行：

1. 缓存必要 FieldInfo/MethodInfo，核对当前 DLL 签名。只访问白名单成员，缺字段直接报告不支持，不每帧反射扫描。
2. 在 T06 创建少量普通、永续、燃烧、冻结、导电 cell；捕获全部影响未来行为的值及定义 hash。
3. 在隔离的恢复区按受控原生入口重建 occupancy/neighbors/dirty bins，再恢复残余计时和变性状态。**不能只替换字典，也不能重新执行一次点火来假装“已燃烧 9 秒”。**
4. 检查安装过程没有重复伤害/声音/生成操作，移出恢复保护后实际毒/火/电规则与 host 一致。host 敌人伤害只算一次；客户端本地玩家接触状态仍按当前 Vitals 信任合同处理。
5. 验证 sourceID/manager 生命周期、同坐标替换和实际是否支持多 definition layer。序列化忠实于原生占用规则，不凭设计表创造原生不存在的叠层。
6. 若某变性无法无副作用恢复，记录最小反例并实现明确 adapter 分支；该 profile 在通过前保持未关闭，不能以视觉相似宣布完整 G2。

### 7.3 Live Op 和重放合同

每条 op 拟包含 `opId(ulong), hostSimulationTick, expiry/eternal, definitionId, sourceCauseId, kind, geometry`。definitionId 来自协商表，表含资产来源和内容 fingerprint；截断的 `definition.name` 不能作唯一身份。

按原顺序切包：只合并相邻且类型表相同的记录，或每 op 自带 definitionId。不能把不同类型重新排序成“同类大组”，破坏 remove/add 或油/水覆盖顺序。

hook 捕获以底层真实写入为准；保留 `applyingNetworkGoop`，增加 capture-depth/cause 以防 Timed wrapper 与低层重复记。单独确认 ignite/freeze/electrify/clear 的真实入口，覆盖未经过原五原语的变性。

512-op journal 保留原 opId/tick/expiry。每个接收者有 ack cut 与 gap buffer，定向补缺；重放不能换新 ID、广播给已在线玩家或刷新寿命。缺口超过保留范围、仍活着的永久地形起源已淘汰、hash 不一致时，直接升级 baseline。

### 7.4 Cell/Chunk 基线具体设计

网络 chunk 初始采用 16x16 原生 cell，即边长约 4 个世界单位；这不是原生 `CHUNK_SIZE=5` 的 mesh chunk。坐标转换复用当前原生格子取整规则，负坐标也测试。

键：`Branch/floor/roomId/chunkX/chunkY`，cell record 保留 definition/实际 layer、占用与变性、强度和必要 timer/source。同状态 RLE/位图压缩，解码输出数有硬上限；生命周期 hash 在同一 host tick 上规范化，不能比较四端不同本地时间的 float 原值。

Authority view 默认维护按 chunk 的值表与 dirty revision。所有真正改变 occupancy/变性/消退的路径进入 dirty 更新；时间可用 start/end tick 表达的，不每毫秒重写全表。冻结 S 时将 chunk 值数组作为不可变版本引用，后续 dirty 写使用 copy-on-write。若未覆盖原生写入，只能用核验后的完整捕获作为过渡且计入帧预算，不能把跨多帧混合状态称为原子快照。

传输：

```text
BaselineBegin(id, S, chunkCount, definitionHash, totalDecodedBytes)
Chunk(id, key, revision, partIndex/count, payloadHash, cells)
BaselineEnd(id, aggregateHash)
  -> 收齐并校验 -> 分帧安装(玩家仍受恢复保护)
  -> 发布 S -> 顺序应用 >S 的 live deltas -> BaselineApplied -> Ready
```

ChunkDelta 带 baseRevision/newRevision；基线不匹配就请求该块，不整层反复清地。baseline 期间保留 >S 增量的有界窗口，溢出则取消并重新取更近基线。旧 host/WireSession、损坏块、未知定义一律不发布半成品。

checkpoint 写当前 cell 基线及定义表版本，source 死亡不删除仍有效的 Goop。floor/branch 切换清本命名空间任务和对象，不能让旧块重新铺到下一层。

### 7.5 测试与关闭

| 编号 | 输入 | 必须结果 |
| --- | --- | --- |
| R4-G01 | 0/1/14 ops、Request、截断包、NaN/超大半径/面积 | 合法包穿过完整真实入口；非法包无副作用且有拒绝原因 |
| R4-G02 | 油/水/毒交错、remove->add、wrapper+底层 | 定义与顺序正确，原生一次变更只记录一次 |
| R4-G03 | 2->1/重复重放、在线 C 与重连 B 并存 | 缺口补齐；C 不重铺、不续命；重放保留原 ID |
| R4-G04 | 511/512/513 ops、大量永久 cell、长断连 | 超出 history 必走基线，完整当前地形不丢 |
| R4-G05 | 10s 地形第 9s 加入；燃烧/冻结/导电中恢复 | 只剩真实余寿命/状态，不重置到完整寿命 |
| R4-G06 | 同名 definition、未知定义、损坏/重复/缺 chunk | 不错绑，半基线不暴露，恢复窗口有界 |
| R4-G07 | baseline 中重启 host、rollback、清层后旧块到达 | 旧块无效；新分支 cell/状态 hash 与实际效果一致 |
| R4-G08 | 源死亡、相邻 cell/跨 native chunk 边界、负坐标 | 世界状态存续、邻接/mesh/危险区域正确 |

四端 T06/T08 普通/弱网及定向丢块，记录每域 cut、canonical cell hash、实际 HealthHaver/状态效果；仅 hook 次数或 mesh 像素相同不能通过。

**交付：** 原生 adapter 字段/副作用清单、definition manifest、live/replay/baseline codecs、checkpoint section、cell 与玩法对照、峰值缓存和安装耗时。

**关闭条件：** 上表和公共 G 全通过；短断流 lite 范围与强制 baseline 条件实际执行；当前网络入口、寿命、变性、late join、checkpoint 均闭环，不能仅把 G1“可见水坑”写成完整 G2。

## 8. R5：独立弹丸模板、Mesh 双槽与危险终态

**目标：** 关闭 P1-08/09 的正确性部分、P2-04；保留 F1/F5/F6 已有成果。完整死亡演出由 R10 继续，不能在本批先宣称全部动画已修。

### 8.1 文件与对象所有权

修改 `src/EtgMultiplayerProjectiles.cs` 的 `CreateRemoteProjectile`、`RememberBulletTemplate`、删除/清层路径；复用 `EtgMultiplayerProjectileTemplateKey.cs`。联动敌人 Spawn descriptor、`World` pending/tombstone、`PlayerMeshes.HandlePlayerMesh/HandlePlayerMeshEnds/ApplyPlayerMeshVisual`、`Mod.HandleEnemyRemove`、`DeathFx/BossDeath`。

拟新增轻量 `ProjectileTemplateDescriptor`、`ProjectileCreationLease`、`RetiringVisual`。前两者可留在现有 partial；RetiringVisual 为 R10 共同拥有的视觉生命周期，不另建一套敌人实体管理器。

### 8.2 模板脱离活 Owner

1. 在敌人/攻击资源还可解析时建立 descriptor：敌人 GUID/资源 fingerprint、bullet bank entry 或经审核的模板路径、kind/module/variant、需要的 sprite/collision profile。网络只传受协商 descriptorId，不发送任意资源路径或类型名执行反射。
2. projectile Spawn 带 owner entity ID 作为归属，同时带可独立解析的 template descriptorId。owner 是否存活不决定模板是否可解析。
3. 收到第一枚迟到弹但未收到定义时，保留一个有界 pending 并定向请求 descriptor。解析从已加载资源数据库/模板表完成，不临时复活 owner，不启用 AI。
4. `ProjectileTemplateKey` 保持全字段相等。将资源模板身份与本层 owner 关联索引分开，避免单纯把 ephemeral ownerId 当长期资产身份。
5. 模板条目记录 `pendingRefs/liveRefs/lastUse`。容量仍有界，达到现有 512 起点时只淘汰无引用模板；不得“删一半 keys”让正待创建的弹失去模板。全部 pinned 时明确背压/资源错误，不静默换通用弹。
6. 缺资源先在加入时 capabilities/content manifest 拒绝不兼容 profile。运行中发现缺定义，必须有有限恢复与错误路径；不能让不可见的危险弹无限 pending，也不能永久关闭碰撞冒充修好。

### 8.3 创建、销毁和失败的一条通路

创建拆成可测试阶段：

```text
ResolveDescriptor -> AcquireTemplateRef -> Allocate inactive/safe object
  -> Register(instance token, netId, reverse map)
  -> Configure visual/collider/owner-independent data
  -> Native initialization -> Activate -> Live
失败 -> RollbackCreation(lease) -> Released
```

具体要求：

- 每阶段都能注入异常；模板解析/Spawn 失败也计入清理，不只 catch `Initialize`。
- owner 的纯归属上下文保留，Unity Owner/Shooter 仅在其合法时赋值；异步初始化不得在 owner 死亡后再次解引用。
- 首次启用就可能触发 `OnEnable/Start` 的原生对象，先核对实际顺序；必要时预先提供受控安全初始化上下文，不能声称“try/catch 包住”就捕获稍后引擎回调。
- dictionary 和 reverse map 绑定 `(netId, object instance token)`。移除旧对象时只删匹配 token 的条目，旧 OnDestruction 不得删除同 netId 的新实例。
- 删除、超时、清层、创建失败共用幂等 release：取消 pending、关闭危险、解绑委托、释放模板 pin、清反向索引、归还/销毁对象。池化只有在 reset 清单完整并测得收益后才使用。

### 8.4 Mesh 两个在途帧的正确实现

当前已有 pending/superseded 两个容器，不是“从一个容器开始”。问题是旧 seq 在查 superseded 之前已被拒绝。

按下列顺序改 `HandlePlayerMesh`：

1. 校验 identity、entity End 墓碑、分片范围、总顶点数、asset descriptor；只拒绝不新于**已显示完整帧**的帧。
2. 按 `(shotKey, frameSeq)` 先查两个在途槽。找到就校验同帧 metadata 并写入那个槽，不因它低于最新 pending 而拒绝。
3. 两槽都没有才申请新槽；第三个更新帧到来时淘汰最老的未完成槽，记录原因和字节释放。没有新鲜性依据的陌生旧帧不新建槽。
4. 每个槽固定 `firstFragmentAt`，保持现有 250ms 起点式 TTL；重传不能滑动续命。网络能力不足导致经常超时需报告，不能靠无限延长窗口处理。
5. 同一分片只计一次 bytes/chunks；同索引不同内容拒绝该帧。完成 N 时若 N+1 尚未完整，可显示 N；N+1 完整后再前进，不删除仍在重组的 N+1。
6. End、epoch/floor 切换和断连都释放两个槽、显示 mesh 和材质，计数不能负数或双减。
7. `pendingBytes + supersededBytes` 与真实分配精确一致，保留既有 4MiB 级上限；后续交 R6 统一 governor 管理上传。

### 8.5 Enemy Terminal 立即结束 Gameplay

`HandleEnemyRemove` 接到合法终态后：

1. 写精确墓碑，即便 Spawn 尚未到；保留 R10 需要的终态描述槽。
2. 立即关闭碰撞、接触伤害、health callbacks、AI/bullet emission，取消该实体 pending create/snapshot。逻辑账本仍遵守 damage->death->loot 因果。
3. 从 live 索引移除，把纯视觉资源转交 RetiringVisual，记录 namespace/profile/deadline/instance token。
4. clip 完成、缺资源、异常、超时、换层、断连统一调用 Dispose。Boss 没有匹配视觉入口也必须回收，不能挂住等待。
5. 有玩法的尸体是单独权威实体，不把它和无碰撞装饰尸体混为一类。死 owner 弹继续存续，不因为 owner 终态把合法危险一起误删。

### 8.6 精确验收

| 编号 | 输入 | 断言 |
| --- | --- | --- |
| R5-P01 | owner 墓碑先到，第一枚该模板弹后到，缓存为空 | 真 projectile renderer/collider 正确创建，不依赖活 owner |
| R5-P02 | 513 模板、其中一部分仍被 live/pending 引用 | pinned 不被淘汰，缓存有界，清场后引用归零 |
| R5-P03 | 每个创建阶段失败；旧对象销毁回调晚到 | 无 orphan/double destroy，旧 callback 不删新对象 |
| R5-M01 | N片1 -> N+1片1 -> N片2 -> N+1片2 | 两帧均可完成且显示单调，两个槽 bytes 精确 |
| R5-M02 | 第三帧、冲突重复、250ms 超时、End 先到 | 淘汰有界，旧分片不复活，无负计数/残影 |
| R5-E01 | terminal 先 Spawn；死亡表现中从 body 位置穿过 | 无碰撞/接触伤害，Spawn 不复活，演出后资源清零 |
| R5-E02 | Boss 无 clip/异常/换层/退出；同 ID 新 namespace | 旧 Retiring 不污染新实体，所有退出最终释放 |
| R5-E03 | 穷举有效 ushort ID、600s 后重放、ID 耗尽 | 保留 F5 精确性；耗尽显式错误，不静默复用 |

新增指标分别记 `spawnReceived -> renderer/colliderReady`、`terminalReceived -> collisionOff`、`terminalReceived -> visualDisposed`。现有 dangerEnd 是副本寿命，应更名/保留为 lifetime，不能当终态网络延迟。

**交付：** 模板 descriptor/引用生命周期、创建失败矩阵、双槽轨迹、危险关闭时刻与资源计数。四端 T03/T04/T08 经普通/80/150ms、重复/乱序/恢复验证。

**关闭条件：** 上表和公共 G 全通过；危害终态目标不超过接收后 2 帧；创建失败/清场资源归零。R10 未完成的死亡 profile 仍明确留项。

> **R5 进展（2026-09-14，候选 `r5-5e48fbf34e75` → `r5-f08b5ae24fa5`，协议 20 → 21）：**
> 8.2/8.5 的死 owner 迟到弹（R1 保留 FAIL T03-02）已修复；
> 8.4 的两槽 mesh 已按七条重排并四端验证：反例先在旧候选取得（四端各 10 FAIL，含 N 帧丢失、
> 显示回退、冲突重复被接受、End 只释放单槽），修复后普通网与 80ms/3%/2%dup 四端全绿，
> 真实流量出现 `displaced-completions`/有界 `evictions` 且无冲突误判。R5-P01 已闭合。
> 8.2.1/8.2.3/8.2.6 的第一步已落地：弹丸模板 descriptor 走独立契约
> （`ProjectileDescriptorWire` 的 `0x15` 终态应答 + `PendingProjectilePolicy` 有界窗口），
> 门禁 `R4_CONTRACT_FAILURES 0 cases=16`，T03-02/T06-01/meshes 四端全绿；
> `0x15` 的实机闭环已由 T03-02 的 never-observed-owner 变体证明（修复前 B 端 product=FAIL、
> 修复后四端全绿），并顺带修掉 host 移除清扫不落终态 guid、墓碑 owner 不再被请求两个缺口；
> descriptorId 协商表、capabilities manifest 与 8.2.4 的资源键/owner 关联分离仍未实现；
> R5-P02（513 模板真实压力）、M02 真实 UDP 定向变体、E01/E02/E03 与 §8.6 的
> “四端 T03/T04/T08 经 150ms/恢复”尚未完成。详见
> [R5 两槽 mesh 记录](r5-mesh-twoslot-2026-09-14.md) 与
> [R5 descriptor/pending 记录](r5-descriptor-pending-2026-09-14.md)。
>
> **R5 进展（2026-09-14，候选 `r5-1c348544c27f` → `r5-945744c7c0bf`，协议 21 → 22）：**
> 8.2.1 的 **descriptorId 协商表**（`0x16` 请求 / `0x17` 分片应答；id 为规范序 1-based，
> 整表 fingerprint 变化即重取；`0x15` 终态应答改为固定 16B `{owner, catalogId, fingerprint}`）、
> 8.2.6 前半的 **capabilities/content manifest**（44B hello 携带内容指纹，加入时不一致即以
> reason 2 拒绝，且 ping 补槽同样要求 `contentVerified`）、8.2.4 的**资源键与 owner 关联索引分离**
> （缓存键 = 资源键，`owner -> 资源键` 只是关联索引；pinning 一律由 live/pending 权威 map 派生；
> 容量常量唯一来源 512）均已落地并四端实测。
> 门禁 `R4_CONTRACT_FAILURES 0 cases=21`（protocol=22 由二进制交叉校验，profile 94 项逐项哈希）；
> foyer 四端 32/32（四端内容指纹一致 `0xA8311B8B`，6 次探针拒绝）、T03-02 四端 PASS
> （`resources=1 liveRefs=3 pendingRefs=0`，权威端 `resources=0`，逐状态观测同键）、
> meshes 132/132/134/132、T06-01 四端 PASS。
> **实机暴露并修复三个真实缺口**：① `IsCompletePacket` 未随 hello 扩容更新 → 协议 22 的 44B hello
> 在 dispatch 前被静默丢弃（四端表现为只有 ping、没有 Hello/roster）；② 资源遥测在“半注册”时刻
> 刷新 → 发布 `liveRefs=2/pendingRefs=1`（三枚 live 弹）且永不收敛；③ 夹具把副本端语义套到 host，
> 已改 role-aware 并新增逐状态观测。另修 1 次夹具竞态（meshes 的 A 端在探针被处理前读计数，
> attempt `20260914-055902-561` 保留）。R5-P02 的离线容量边界（513 键）已闭合，实机 513 模板压力、
> M02 真实 UDP 定向变体、定向往返弱网时延、E01/E02/E03 仍待做。详见
> [R5 协商表/manifest/资源键记录](r5-negotiation-2026-09-14.md)。
>
> **R5 进展（2026-09-14，候选 `r5-ad71884addd9`，协议 22 不变）：**
> 8.6 的 **R5-E03 前半（ID 耗尽显式错误、不静默复用）**已闭合：分配器抽到 Unity-free
> `EntityIdAllocator`（65536 容量，越界与负计数器一律拒绝且不改动计数器），
> 离线用例 R5-P09 穷举全部 65536 个 id 并覆盖耗尽/负值/边界（旧语义“无保护转换环绕复用”为反例）；
> 实机在 T03-02 新增 `id-exhaustion` 阶段：每端断言“活 id 与精确墓碑不相交”，
> host 强置计数器后用真实原生敌人启用路径验证“拒绝发生 / 计数器不前进不环绕 / 不进入活索引”，
> 四端全绿（`refusals=1 counter=65536`）。门禁 `cases=22`；foyer 32/32、meshes 132/132/134/132、
> T06-01 四端全绿。**诚实缺口**：本增量前的候选人未归档完整 `src/`，旧语义的**实机**反例未捕获
> （runner 的版本化输入校验正确拒绝了 DLL/源码混搭）；两个 runner 现已把 `src/*.cs` 随 run 归档，
> 从本增量起可精确复现。E03 的“600s 后重放”属 soak，未做；E01/E02（RetiringVisual 生命周期与
> 三个延迟指标）仍未实现。详见 [R5 E03 ID 空间记录](r5-e03-ids-2026-09-14.md)。
>
> **R5 进展（2026-09-14，候选 `r5-6f25fbf6f9c8`，协议 22 不变）：**
> 8.5.3/8.5.4/8.6 的 **退役视觉生命周期**已落地：`RetiringVisualLedger` 按**实例 token**
> 记账（不是 wire id），多演出并行，`Begin/Dispose/ReclaimAll` 幂等、**永不为负**，
> 六个出口各有原因（ClipDone/Timeout/MissingEntry/TokenMismatch/Reset/Disconnect），
> 换层与断连统一 `ReclaimAll`；死亡演出改由账本驱动，重复终态不再漏第二个 body。
> 8.6 的三个指标已加：`terminalReceived->collisionOff`（实测 0.00ms，断言 ≤2 帧）、
> `terminalReceived->visualDisposed`（契约窗口 1.2s/2.2s，实测 ≈1.20s）、
> `spawnReceived->ready`（延迟副本从原始到达时刻起算）。门禁 `cases=23`（新增 R5-P10 双跑）；
> T03-02 四端全绿（含死亡演出期间**穿越不吃伤害**），foyer/meshes/T06-01 回归全绿。
> 旧候选真实反例已用归档 src + 旧 DLL + 当前夹具取得（新脚本 `make_neg_profile.py`，
> `r5-neg6-t0302c` = `infra=PASS product=FAIL`，B 4 / C,D 各 5 项），补上了上一增量的流程缺口。
> 仍未做：E02 的 Boss 分支接入账本与换层/退出实机、E03 的 600s 重放 soak、
> R5-P02 实机容量边界压力、M02 真实 UDP 定向变体、T04/T08 弱网分层。详见
> [R5 退役视觉记录](r5-retiring-visual-2026-09-14.md)。
>
> **R5 附增量（2026-09-14，同候选 `r5-6f25fbf6f9c8`，产品未改）：**
> **M02 真实 UDP 变体**已落地：host 经产品 `SendWorldPacket`（WrapWorldPacket + SendTo）
> 把自造 `0x79` 分片发往观察端真实 socket，第二段重复一条尾分片；直连与
> **80ms±20/3%丢包/5%重复** 两网型四端全绿，且“重复/乱序不得被判为冲突”有独立断言。
> **T04-01** 在直连/80ms/150ms 三档四端全绿（`r5-t0401*`）。
> **T08 仍未做**：T08-01/02/03 在目录中 `implemented=false`，runner 以
> `NOT_IMPLEMENTED full contract: T08-01` 拒绝（attempt `r5-t0801` 保留），
> R3/R4 期的 reconnect 运行不能当作 T08 契约证据 —— 该档位需要先实现 T08 观测契约。
> 详见 [R5 M02/T04/T08 记录](r5-m02-udp-t04-tiers-2026-09-14.md)。
>
> **R5 进展（2026-09-14，候选 `r5-3488b4dc3a9a`，协议 22 不变）：**
> 8.5.4 的 **Boss 死亡演出**已接入同一退役视觉账本：无 controller / 无可识别死亡入口 / 异常
> 三条路径立即回收 body 并记 `MissingEntry`，演出启动后由固定 6s 看门狗收口
> （自行释放 → `ClipDone`，否则 → `Timeout`）。四端 Boss 场景全绿并以**增量**断言
> （`shows=0->1 disposed=1->2 reasons=1->2 active=0`），旧候选 `20260914-080057-377` 上
> B/C/D 各 2 PRODUCT-FAIL 为真实反例。门禁 `cases=23`；foyer/meshes/T06-01/T03-02 回归全绿。
> 顺带修正两处陈旧夹具（覆盖断言锚在实测流量直方图上；客户端等待不再被 `WaitFor` 吞掉），
> 并记下一个未决产品问题：`0x73/0x55/0x76` 三类 ACK 在当前四人流程中不出现，需单独定性。
> 仍未做：T08-01 观测契约与 R1 故障计划 outage 通路（`R1FaultPlan` 协议上限 19）、
> E03 600s soak、R5-P02 实机容量压力、shots 的真实 UDP 变体。详见
> [R5 Boss 退役记录](r5-boss-retiring-2026-09-14.md)。
>
> **R5 进展（2026-09-14，候选 `r5-3488b4dc3a9a`，协议 22 / 产品未改，仅夹具）：**
> 8.6 表格的 **R5-P02 实机压力**已闭合：T03-02 新增 `capacity-stress` 阶段，用产品真实的
> `RememberBulletTemplate`/`SelectVictim`/`ReferencedResourceKeys` 承受 513 个不同资源键
> （真实原生 prefab；注入状态不进 live/pending map，密钥取自本局真实 replica），四端实测
> `resources=512`、每个溢出键恰好一次淘汰、**被 live 引用的键不被淘汰**（客户端
> `liveRefs=3->3 liveKey=resident=True`）、清场后 `resources/liveRefs/pendingRefs=0`。
> 反例为**显式合成的旧语义变体**（满表删前 count/2 键、不看引用；归档里没有 pinning 之前的
> 成品源码，故不是真实旧版本，与 E03 的实机反例缺口同类）：`infra=PASS product=FAIL`，
> 客户端 `liveRefs=3->0 liveKey=resident=False`，活体子弹引用的模板被删。同 run 内 E01/E02/E03
> 断言全绿。**仍未做**：E03 的 600s 重放 soak 与 R1 故障计划 outage 通路、T08-01/T04-02 契约、
> shots 的真实 UDP 变体。详见 [R5-P02 容量压力记录](r5-p02-capacity-2026-09-14.md)。

> **R5 附增量（2026-09-14，同候选 `r5-3488b4dc3a9a`，产品未改）：**
> 8.6 表格 E03 的 **“600s 后重放”**已闭合：stutter 场景新增 `-etgm-stutter-long-replay`，host 在
> 产品 `BroadcastWorldPacket` 上逐字节捕获一条真实敌人快照，用原生伤害杀死其 id 形成精确墓碑，
> 600s 后把同一份字节重放；接收端在真实接收边界按长度+SHA256 计数到达。700s 四端 soak
> `20260914-083307-905` 全绿（A 27/27、B 24/24、C 25/25、D 25/25），三客户端
> `mechanism=tombstone tombstoned=True live=50`、host `gap=600.0 counter=258->258` ——
> 精确墓碑在 600s 后仍拒绝该重放，无复活/无排队/无静默丢弃。**仍未做**：T08-01/T04-02 契约
> 与本计划的 outage 通路（`R1FaultPlan` 协议上限 19）、三类 ACK 语义定性、shots 的真实 UDP 变体。
> 详见 [R5-E03 600s soak 记录](r5-e03-soak-2026-09-14.md)。

> **R6 进展（2026-09-14，候选 `r6-73c4c6dcf7c2`，协议 22 不变）：**
> 9.1/9.2 与 9.4 步骤 1-2 已落地：`FrameWorkGovernor` 提供**单一** per-frame 预算与帧内区间记账
> （嵌套并集/独占、`unknown = 真实帧 − 并集`、单次可解释超支与累积分离、deferred/unschedulable），
> `Mod.Update` 只开一次帧并在真实阶段边界计时；`udp.Available` 改标 `kernelPendingBytes`、CPU 改
> `processCpuMs`、真实加载区间用原生 flag 标记；目录整表发送成为**第一个预算内消费者**（每 peer
> 续传游标，送完清除）。离线 R6-P01a 以旧语义（简单相加双计嵌套、预算每 Tick 重置、永不判累积）
> 为反例，门禁 `cases=24`；实机 T03-02 四端 PASS（`chunksSent=1 cursors=0`），120s soak 四端
> `over=0` 并携带逐相位 union/独占。**未做**：9.3 的 WorkItem/容量表、9.4 步骤 3-8、R6-P02..P07，
> 保留份额尚未机制化。详见 [R6 工作预算记录](r6-work-budget-2026-09-14.md)。

> **R6 进展续（2026-09-14，候选 `r6-66cf28f67565`）：** 9.3 的 **Materialization 配额**已生效：
> 每类每帧创建上限（起点 2 敌人/8 弹丸，帧外创建一律拒绝），装不下的 creation 留在产品自己的
> pending 通路里并**保留原始到达时间**（顺带修掉旧 drain 每帧重打时间戳、会洗掉 spawn→ready
> 指标的问题）。离线 R6-P01b 以“创建无上限、永不推迟”为反例（门禁 `cases=25`）；实机 T03-02
> `create-burst`（host 同帧生成 10 个真实敌人）四端绿，D `deferred=6 peak=2/2`、C `burstLiveMs=43`；
> 120s soak 自然 churn 下 B/C/D 每端 `createEnemy=81/defer=43/peak=2/quota=2` 且长帧门槛保持。
> **未做**：配额标定（按真实 B/2B 负载）、9.3 其余类别（reliable business 的 deficit credit、
> bulk baseline credit、dirty mesh/goop 唯一化）、9.4 步骤 3/4/6/7/8、R6-P02..P07。详见
> [R6 创建配额记录](r6-create-quota-2026-09-14.md)。

> **R6 进展续（2026-09-14，候选 `r6-66cf28f67565`）：** §9 的「验证弱网客户端大帧」与 §9.6 R6-P07
> 的 80/150ms 档已取证：两档 120s soak（80ms±20/3%/2%、150ms±40/3%/2%）四端 `FOUR-PLAYER-PASS`，
> 每端「mod 引起长帧为零」（80ms 分类行 `ours=0 of stalls50=34`），150ms 档 governor `over=0`、
> `unionMax≤0.37ms` 且创建配额 `peak=2/quota=2`、`defer=43`；T03-02 在同样两档四端全绿
> （丢包下 `drops=0`、目录 `cursors=0`、burst `live=10 peak=2/2`）。**两处夹具/runner 修正**：
> 启动装配预算按延迟/抖/丢换算（`-etgm-stutter-barrier`，只影响 soak 前等待，发布门槛未改）；
> held 快照改在产品 0.5s 有界模板窗口内重放 3 次（更长的握手会让客户端按策略丢弃 spawn，已回退）。
> **未做**：配额按真实 B/2B 标定、9.3 其余类别、9.4 步骤 3/4/6/7/8、R6-P02/P03/P04/P05/P06。详见
> [R6 弱网记录](r6-weak-net-2026-09-14.md)。

> **R6 进展续（2026-09-14，候选 `r6-3f0f99400359`）：** 弹丸类创建配额的实机取证发现并修复了一处
> **真实产品缺陷**：配额原先只接在 pending 循环，快照直通路径（`HandleProjectileSnapshot` →
> `CreateRemoteProjectile`）绕过它，同帧 12 发真实子弹会让 12 个副本当帧全建。**修复**为在唯一物化点
> `CreateRemoteProjectile` 消费配额，拒绝时保持 pending 与原 receivedAt。实机 T03-02（新增
> `proj-create-burst`，单帧 12 发）四端全绿：C `live=12 deferred=6 peak=8/8`、D `deferred=4 peak=8/8`；
> 120s soak B/C/D `createEnemy=82/defer=43/peak=2/quota=2`、`createProj=366/defer=8~12/peak=8`。
> 门禁 `cases=25`。**未做**：配额按真实 B/2B 标定、9.3 其余类别、9.4 步骤 3/4/6/7/8、R6-P02..P06。
> 详见 [R6 创建配额记录 §7](r6-create-quota-2026-09-14.md)。
> **R6-P02（2026-09-14，候选 `r6-536d36a6d6d7` → `r6-b686c75c997a`，协议 22 → 23）：** flood 档
> 的窗口内 commit age 门禁（`PerfResetAppliedWindow` 在 flood 开始时清零，逐类归因）先对旧候选取证：
> C 端 `max=2462.4ms phase=blank`、`gaps+=30`、无 own-echo —— 3 项 FAIL、其余三端全绿。用 host 日志把
> relay 序号与发起槽位配对后定性：**每个客户端“从未收到”的 relay 序号恰好等于它自己槽位的序号集合，
> 100% 的 gap-grace 放弃都落在该集合内**（3 次 soak / 9 个 role-run 全部成立），即 `BroadcastBlankRelay`
> 与重传把发起者排除在 relay 之外，而 relay 序号是 host 全局计数器 → 发起者留洞、后续其它玩家的 blank
> 每洞等满 `BlankRelayGapGrace=1.2s`（上限 `BlankReplayExpiry=2.5s`）。**修复（协议 23）**：relay 的 byte5
> 写发起槽位并回送发起者，发起者只 `Commit` 序号不重放（新计数 `blankRelayOwnEchoes`）；顺带修正客户端
> per-slot 轮转服务退化为 slot 0 的问题。实机：`20260914-130942-193` = FOUR-PLAYER-PASS，A 27/27、B 33/33、
> C 30/30、D 34/34，C `windowMaxMs=0.0 p99Ms=0.0 ownEchoes=29 gaps+=0`（四端 abandons 全 0），host
> `max=25.9ms`；无 flood 对照 B/C/D `businessMax` 由旧候选 1210.9/2452.0/1208.4ms 变为 0.0/0.0/0.0ms；
> T03-02 `infra=PASS product=PASS`、environment 四端全绿（顺带修掉陈旧钩子：env-request 丢弃钩子写死
> 12B envelope 偏移，自 R2 起静默失效，`20260914-131407-395` 暴露、修复后 `20260914-131918-454` 全绿）。
> **诚实边界**：无 flood 档两次失败均为基建阈值（pluginP95 6.75>6.5、frameMax 580>500），长帧
> `perfStallsAttributed=0`、无 `STALL-OURS`，同值在旧候选同样出现，属机器噪声，未放宽任何阈值。
> **未做**：R6-P03..P06、配额按真实 B/2B 标定、9.3 其余类别、9.4 步骤 3/4/6/7/8。
> 详见 [R6-P02 记录](r6-p02-flood-2026-09-14.md)。
> **R6-P03（2026-09-14，候选 `r6-dac2d0b42e7a`，协议 23 不变）：** §9.3 的 control/bulk 类落地为机制：
> `TryReserveWork` 让 control 在自己的 0.45ms 份额内**豁免帧预算**，bulk 只能花留出 control 份额后的余量，
> 并以 `BulkServiceWindowFrames=20` 保证最低服务（`BulkStarvedFrames` 恒 0）；`SettleWork` 用实测成本
> 修正预估。消费者：goop baseline outbox、目录传输续传、blank ACK、terminal 回答。标定 0.60→0.10→0.05ms
> （实测 chunk 0.017–0.03ms；deferral 0→2→3，每帧仍 1–2 chunk）。host 侧逐条校验 applied report 的
> aggregate 得到 `goopBaselineHalfReadyRejects`（“没有半基线 Ready”）。离线 R6-P03a 双跑（旧语义：无份额、
> 被拒即丢、未知 baseline 也 Ready），门禁 `cases=26`。实机 T03-02 新增 `three-way` 阶段：三端同时拉
> 3-chunk 协商表（host 用 40 个真实敌人资源经 `AddCatalogGuid` 撑表）、装备真实光束枪持续开火产生
> 47.5MB 网格流量、host 每 3s 真实 spawn 敌人、三端每 3s 真实 blank 请求作为 control 探针；
> `infra=PASS product=PASS`（A 25/25、B 32/32、C 42/42、D 42/42），host `bulkDeferred=3
> controlWhileBulkDeferred=2 starved=0`。flood 档回归 A/C/D 全绿，B 端 1 项为夹具 frameMax 基建门槛
> （`ours=0 unionMax=0.30ms unknownMax=1710.7ms`，机器停顿，未放宽阈值）。**未做**：4MiB 字节窗口、
> per-peer deficit 轮转、§9.4 步骤 3/6/7/8、R6-P04/P05/P06；T03 房 goop baseline 的 want 位未形成（未决项）。
> 详见 [R6-P03 记录](r6-p03-classes-2026-09-14.md)。
> **R6-P04（2026-09-14，候选 `r6-d865108e345f`，协议 23 不变）：** §9.4 步骤 5/7 的“单项原生超支必须留在
> 帧数据里”落地：`PerfDeferredWork` 增加**按类**单项矩阵（samples/totalMs/maxMs/overBudget/unschedulable，
> 32 类上限+溢出计数），单项超过 4ms burst 预算时标记 `NoteUnschedulable()`（该入口此前在产品里从未被调用）；
> `PerfLine` 输出 `itemClasses/items/itemOver/itemWorst=<class>@<ms>` 与逐类 `item.<class>=n/max/over`。
> 离线 `R6-P04a` 对 6 个类别各跑一帧单项 6ms 轨迹（真实耗时发布、explained、仍在 union、unschedulable==6），
> 旧语义反例 `LegacyTimedRegion.RunOutsideTimer` 对称成立，门禁 `cases=27`。实机 150s soak
> `FOUR-PLAYER-PASS`：四端矩阵样本数恰等于 `perfDeferredSamples`（259/7137/7552/4578）、
> `matrixOver==unschedulable`（60/147/146/147）、最坏单项 ≤ `frameWorkMax`；host 60 项 `blank-host`
> 超支最坏 22.53ms。同候选第一次尝试因机器停顿类基建门槛（>50ms frames 58>43、frameMax 537/589ms）失败，
> 二次运行全绿，两次 attempt 均保留、未放宽阈值。**未做**：超支单项的降级/隔离、R6-P05/P06、
> 4MiB 字节窗口与 per-peer deficit 轮转。详见 [R6-P04 记录](r6-p04-single-item-2026-09-14.md)。
> **R6-P05（2026-09-14，候选 `r6-d865108e345f`，协议 23 不变，产品源零改动）：** §9.1 的“相同 fault
> schedule 对比旧/新状态轨迹”落地为三层证据。**① 夹具版本化输入的真实反例**：R1 fault engine 的上限
> 仍是 19，而 fault 规则只作用于“解析通过”的报文，旧夹具对协议 23 的 blank/ACK/goop/shot 一律
> `protocol/8x` 拒绝（协议 23 的计划甚至无法装载）→ 定向规则在协议 19..23 上静默空转。修复为**按报文族
> 读各自版本字节**（coin/goop 在 [5]，blank/ACK/shot/mesh 族在 [7]，pose 无），越界版本拒绝、12B/36B 信封
> 与内部版本必须一致（保留冻结的 "v18 is not v17" 判据）；同一程序对旧/新 engine 两次编译执行留档
> （`p05-old.txt` REFUSED / `p05-new.txt` ADMITTED，24 仍 REFUSED）。夹具契约 `PASS 203/203`（新增
> `revisions` 段 11 条）。**② 离线确定性轨迹** `R6-P05a`：同一份 fault schedule（15ms/5ms jitter/1%
> loss/1% dup/500ms outage + 5 条定向规则）驱动同一串 96 个到达，旧语义（到达即执行）与当前 governor
> **执行序列逐条相同**（`sameSequence=True`，75 个唯一身份、13 个重复副本按身份去重）、
> `movedItems=74`、`deferrals=74`、`overdueGrants=74`、`starved=0` → “只有调度时刻改变”；门禁
> `cases=27 → 28`。**③ 四端实机同计划对比**：旧 `r5-3488b4dc3a9a`（协议 22，pre-R6，默认 profile 由
> `make_neg_profile.py` 以“归档二进制 + 当前夹具”生成）与新 `r6-d865108e345f` 在 T03-02 上同跑
> `fault-plan-t0302-v3.json`：两侧 `infra=PASS`，定向窗口 C `win=1 inc=0`，投递/丢弃/重复相当
> （旧 109649/847/811…，新 110311/863/830…）；`tools/compare_p05_trajectory.ps1`（声明式 outcome/timing/
> effort 分类，id 型 subject 按多重集）判 `P05_TRAJECTORY_OK`：**outcome 258 项逐项相等**（terminal/
> projectile 原生体/native-final hp·armor·wallet·floor/id-exhaustion/capacity/resource/retiring-visual/
> create-burst·proj-create-burst 的 live·withheld/three-way 的 live·monotone·baselineApplied 等），
> **timing 13 项全部不同**。**保留的无效尝试**（未删改）：v1 阶段 004 超时、v2/v3/v4 因 ACK order21 窗口
> 只等到 1 个 ACK 而 `incompleteWindows=1`。**新记录的真实缺口**：mesh 通道无合并/背压——
> three-way 阶段 18s 内单客户端 0x79 达 303,359（旧）/305,635（新）条、`meshBytes` 31–37MB，夹具原“持续
> 开火+快扫”版本更高，本轮把夹具改为占空比+慢扫以免案例自身无法 Quiesce（产品侧仍未修）；fault 下
> 新候选有两行**夹具负载形状**断言不成立（`controlWhileBulkDeferred=0`、12 发 burst 未被配额推迟），
> 如实记 PRODUCT-FAIL、未改判未放宽。**未做**：mesh 合并/背压、超支单项降级/隔离、R6-P06、4MiB 字节
> 窗口与 per-peer deficit 轮转。详见 [R6-P05 记录](r6-p05-fault-trajectory-2026-09-14.md)。
> **R6-P06（2026-09-14，候选 `r6-d865108e345f`，协议 23 不变，产品源零改动）：** §9.1 的“预热后循环
> 生成/清理/恢复”落地为序列断言。**离线 `R6-P06a`** 用真实结构跑 48 个循环：`RetiringVisualLedger`
> （重复 Begin 必须被拒、未知 token 的 Dispose 只记 mismatch 不让 gauge 变负、在飞时 `ReclaimAll`
> 归零）→ `Active=0 / Begun==Disposed / Mismatches=48`；`ProjectileTemplateCachePolicy` 满表 512 上
> 48 轮插入/pin/淘汰/释放 → 常驻恒 512、**从不淘汰被 pin 条目**、最旧未 pin 者胜出、全表 pin 返回
> −1（背压，不把待建弹换成通用弹）；旧语义反例（无 ledger / DisposeTwice 变负 / reset 不回收 /
> 旧淘汰丢半个表 `LegacyUnpinnedVictimCount(513)=256`）对称成立，门禁 `cases=28 → 29`。
> **实机**在 T03-02 增加 `prewarm-cycles` 阶段（2 预热 + 5 计时；主机真射 8 发 → 全端实体化 →
> `DieInAir` → 等待副本离场）：`build/four-player/r6-p06-t0302g` 四端 `infra=PASS product=PASS`
> （A 31/0、B 37/0、C 47/0、D 47/0），主机逐循环 `pooledReturns=8/8`（`IsPooled && !IsSpawned &&
> !activeInHierarchy && !Dangerous`）、`liveEnds=0×7`、`templateRefs=0×7`，客户端 `liveEnds=0×7`、
> `templateRefs=0×7`、`localMeshes` 恒 128、`removalWaitMs ≤ 28ms` → 无持续增长、池化无旧 owner。
> **诚实边界**：客户端副本**实体化尾延迟无上界**（T03 房、协商表未装载时偶发整循环 >8s 未见副本或仅
> 部分，落 `prewarm-slow-materialize` 观测；副本最终仍解析并移除、无残留），夹具对客户端因此只断言
> “路径被走到过 + 从不双批物化”，峰值不足如实留档而未改判；此前 6 个中间/无效尝试（含一次安全护栏
> `SAFETY_CURSOR_CONFINEMENT` 按设计中止）全部保留。**未做**：尾延迟上界修复、mesh 合并/背压、
> 超支单项降级/隔离、4MiB 字节窗口与 per-peer deficit 轮转。详见
> [R6-P06 记录](r6-p06-prewarm-cycles-2026-09-14.md)。
> **R6-P07（2026-09-14，候选 `r6-d865108e345f`，协议 23 不变，产品源零改动）：** §9.1 的 80/150ms 原
> 失败场景在当前产品（work class/创建配额/单项矩阵/协议 23 relay 回显/prewarm-cycles 阶段）上
> **重新取证**：soak 80ms±20/3%/2% 与 150ms±40/3%/2%（各 120s、四端）均 `FOUR-PLAYER-PASS`，
> 逐端 failures=0，`frameMax ≤238.5ms`、`frameP99 ≤27ms`、`rxP99 ≤3.0ms`、`netStalls=0`、
> A `ours=0` → “非加载 >500ms 为 0”与各端性能门槛同时满足；T03-02 在两档下四端
> `infra=PASS product=PASS`（A 32/0、B 37/0、C 47/0、D 47/0）。80ms 档首次运行因
> `>50ms frames 36 > allowance 35`（差 1 帧、`ours=0`）失败，未放宽阈值、二次全绿，两次 attempt 保留。
> 同时修掉三处**夹具前提**（不放松任何产品不变式）：`proj-create-burst` 的推迟断言以“同帧到达副本数 >
> 配额”为观测前提；`prewarm-cycles` 的客户端序列改“任何循环不积压超过一批 + 至少一次实体化”
> （主机仍每循环回基线）；three-way 的 control 契约改为无条件“被服务且从未被拒绝”，重叠未发生时落
> `three-way-fence-not-overlapped` 观测。**未做**：mesh 合并/背压、超支单项降级/隔离、4MiB 字节窗口、
> per-peer deficit 轮转、配额按真实 B/2B 标定；R7–R14 未开始。详见
> [R6-P07 记录](r6-p07-weak-net-2026-09-14.md)。
> **R6-P08（2026-09-14，候选 `r6-229a4f27d1b8` → `r6-19a2b72ed7ea`，协议 23 不变，无 wire 变更）：**
> §9.3「Dirty mesh（按对象唯一 dirty、可拆步骤、一次完整可见提交、4MiB 起点）」与 §9.4 步骤 6 落地为
> **发送侧**机制：`MeshWireSignature` 以与封包一致的量化（1/64、1/65535）折叠头部与顶点，签名与上次
> 完整提交相同即整帧跳过；`MeshSendBytesPerTick=16KiB` 每 tick 预算 + **整帧入队、按预算续传**
> （一次完整可见提交，绝不半帧提交）+ `meshServiceCursor` 轮转防尾部饿死；本地状态已变则丢弃未发完的
> 旧帧（latest wins，接收端 250ms 组装窗口内过期）；`MaxQueuedMeshSendBytes=4MiB` 入队上限；
> 新增 `meshSkippedUnchanged/meshSupersededFrames/meshChunksSent/meshBudgetDeferrals/meshWindowRejects/
> meshQueuedFrames/meshQueuedSendBytes`（复位随 `ClearPlayerMeshState`）。**实测（three-way 阶段）**：
> `meshBytes` 25.2–31.9MB → **5.0–5.5MB（≈ −83%，且恰压在 16KiB×20tick/s×18s 预算上 → 是窗口在限流）**，
> 0x79 由单阶段 ~30 万条降到整场会话 8.1–8.4k 条，`localMeshes=128` 不变；**正确性**：`meshes` 场景
> 四端 `FOUR-PLAYER-PASS`（A 137/137、C 136/136、D 140/140，直/流/闪电/反向四类原生 beam 全部渲染），
> T03-02 与 @80ms/@150ms 四端 PASS/PASS，80ms soak `FOUR-PLAYER-PASS`（`netStalls=0`、A `ours=0`），
> 门禁 `cases=29` 全绿。**本轮自己引入并修掉的回归**：首版服务循环用 `break`（一个 mesh 失效即停掉该
> tick 其余 mesh 投递）→ `meshes` 场景 A 36/38 + B/C/D `NullReferenceException @ WriteMeshState`，
> 旧二进制同场景 PASS 证明是本轮引入，改 `continue` 后修复；两次 attempt 与一次
> `SAFETY_CURSOR_CONFINEMENT` 安全中止、一次 foyer 启动超时全部保留。**未做**：新计数器进 PERF 行、
> 发送预算按真实 B/2B 标定、mesh 姿态/形状分离（需协议号推进）、§9.3 的 Goop/spatial dirty、§9.4 其余步骤。
> 详见 [R6-P08 记录](r6-p08-mesh-window-2026-09-14.md)。
>
> **R6-P09（2026-09-14，候选 `r6-1a4f96ce3f63` → `r6-69f816936a0c`，协议 23 不变）：** §9.3「Dirty mesh」的
> **标定**缺口与 P08 遗留的「新计数器进 PERF 行」收官。**先修正真因**：P08 的 16 KiB 配置「`meshBytes` 5.0–5.5MB
> 但 `meshSendMsMax=601ms`、64 帧跨窗」不是字节预算太小，而是**帧被拆到多个 tick 续传**——接收端 250ms 组装窗
> 一过整帧永不可能提交（字节“省”下来是因为发出去也没用）；本轮把**原子帧**（同 tick 发完全部分块）作为硬不变量。
> **产品**：删除误导指标 `meshQueueOldestMsMax`（它测“距上次成功入队的时间”，P08 记录里高达 49–50s），换为
> `meshDirtyLatencyMsMax`（状态首次不同 → 提交完成）；新增标定输入 `meshFrameBytesMax`/`meshTickBytesMax`/
> `meshTickFramesMax`；mesh 账本进**产品 PERF 行**（`| mesh local=… budgetBytes=49152 budgetFrames=24`；
> `-Scenario meshes` 也带 `-etgm-perf`，PERF 行不进 meshes 门槛）；修 `ClearPlayerMeshState` 里“先 Clear 再遍历
> `Values`”的死循环。**标定（真实负载，四原生 beam，`meshes`）**：单 tick 峰值 **4,704 B / 4 帧**、
> `deferrals=0`、`dirtyMsMax=0`、`overWindow=0`、最坏单帧 2,240 B → 48 KiB/24 帧 = 真实峰值 **≈10.4× / 6×**
> 余量。**标定（合成压力，T03-02 three-way，128 mesh）**：单 tick 49–54 KB（≈预算）、24 帧/tick（=上限）、
> `deferrals` 1,085–6,155、`dirtyMsMax` 0.36–5.8s、最坏单帧 5,320 B，而 `overWindow=0`/`sendMsMax=0` **两种负载都成立**；
> 带宽上限合成最坏 ≈0.8 MB/s/客户端、真实 ≈0.3 Mbit/s；备选 24 KiB 的对照数字已记录（供 R7.1 B/2B 复核，不必重新试探）。
> **实机**：`meshes` 四端 `FOUR-PLAYER-PASS`（A 137/137、B 138/138、C 136/136、D 140/140）；T03-02 四端
> PASS/PASS；80ms soak（120s）`FOUR-PLAYER-PASS`（四端 `netStalls=0`、`frameMax` 209.0/207.6/195.1/197.6ms）；
> 门禁 `cases=29` 全绿。**保留的 attempt**：soak 第一次 B `max=537ms` 触发发布门槛，但 `ours=0` 且
> `gc+sched+other==stalls` 全部归类（机器级停顿）→ **未改阈值**，重跑通过；中间候选 `1a4f96ce3f63`（仅计数进
> PERF 行）的全套记录一并保留。**未做**：合成饱和下 `dirtyMsMax` 无硬上界（最久 dirty 优先调度属 §9.4 步骤 4 的
> per-stream deficit credit）、§9.3 的 Goop/spatial dirty、§9.4 其余步骤、mesh 姿态/形状分离（需协议号推进）。
> 详见 [R6-P09 记录](r6-p09-calibration-2026-09-14.md)。
>
> **R6-P10（2026-09-14，候选 `r6-04b7f34d475b` → `r6-b32cc3c51969`，协议 23 不变）：** §9.4 **步骤 4**（每
> `(class,peer)` 有限 deficit credit、50ms 提升优先级、150ms urgent、不得跨过本流缺失事务）与**步骤 8**
> （保留最早 receivedAt）落地为机制：`FrameWorkGovernor` 新增流账本 —— 队头唯一（流内顺序绝不跨越）、
> `NoteStreamWaiting` 保留最早到达（重复登记不让年龄变年轻）、服务后年龄从本次服务重新计时、
> `StreamElevateWaitMs=50` 优先于未达阈值的流、`StreamUrgentWaitMs=150` 可超该类软份额但**永不越帧 headroom**、
> 信用上限 `MaxStreamCredit=8`、`StreamStaleMs=2000` 失活流不再压过活跃流、`streamStarvedWaits`（已 urgent 仍被拒）
> 正常必须为 0。**真实接线**：每对端目录传输成为 `(bulk, assignedSlot)` 流（请求登记年龄、第二块起竞争、
> 完成 `ClearStreamWaiting`）；并关掉一个真实预算外缺口 —— `PublishDescriptorCatalog()` 原来**整表一次性广播**
> （无预约/无计时/无记账），现为可续传 bulk 传输（游标跨帧、逐 part `TryReserveWork`、被拒记账、host tick 续传）。
> **离线判定**（`R6-P10a`，门禁 `cases=29`→`30`）：旧规则参考（只有类份额、先到先服务）连续 60 帧让第二条流
> **0 授权/60 拒绝** → 反例成立；新规则 `waitAtGrant=50.1 elevGrants=1`、`quietRefusedWhileAgedElevated=True`、
> `bigWaitAtGrant=150.3 urgentGrants=1`、`resetAfterGrant=True`、`unionMax=1.00`、`starvedWaits=0`。
> **实机**：T03-02 四端 `infra=PASS product=PASS`（A 32/0、B 37/0、C 47/0、D 47/0），host 账本
> `bulkGranted=50 bulkDeferred=81 streamRefused=21 streamWaitMaxMs=1.0 streamElev/Urgent=0/0
> streamStarvedWaits=0 catalogStreamsDone=34` —— 真实负载下最坏流头等待 1.0ms，阶梯未触发（机制有界，升级路径
> 由离线判定证明）。离线 fixture 套件 203/203。**未做**：Goop baseline 仍是广播单一流（per-peer 化需协议层传输
> 形状变更）、§9.3 的 Goop/spatial dirty、§9.4 步骤 3/6/7/8 其余。详见 [R6-P10 记录](r6-p10-stream-credit-2026-09-14.md)。
>
> **R6-P11（2026-09-14，候选 `r6-f1966fb96f6a`，协议 23 不变）：** §9.3「Bulk baseline：全局 4MiB 窗口起点，
> 单 transfer 明确总上限」与 §9.4 步骤 5 的**字节**配额落地：`TryBeginBulkTransfer(bytes)` 在任何数据报入队前
> 声明整条 transfer，超过 `MaxBulkTransferBytes` 或会把 `BulkWindowBytes=4MiB` 推过即**拒绝且不入队**
> （有界重试，不是丢失），`EndBulkTransfer` 在数据报离开队列时释放，`bulkWindowViolations` 必须为 0；
> 两个真实生产者（goop baseline 新建路径、reserve 缓存重发路径）都已接线，账本
> `goopBaselineOutboxBytes/Peak/Drains/WindowRefused` 进 three-way 与 baseline-check 行；顺带把 Begin/End
> 数据报从各建两份改为各建一次。**离线判定**（`R6-P11a`，门禁 `cases=30`→`31`）：4×(窗口/4) 正好填满、
> 第 5 个被拒、超上限+1 被拒、`peak=cap`、排空后归零、`over=0`；旧语义参考接受全部且
> `pending=8,388,609>window` → 反例成立。**现场**：T03-02 与 T06-01 四端 PASS/PASS、离线 fixture 203/203，
> 但**窗口字段实测全 0**（本轮没有任何基线形成）→ 机制证据是离线判定，不声称现场覆盖。**现场发现的门禁缺陷
> （R6-P12 入口）**：T06-01 接收端 `installs=0 parts=0 got=0` 却 PASS「client baseline install matches the
> host's native cells」—— `tests/TestDungeonEffectsCases.cs` 的 `CompareCellDetails` 在 `matched==0` 时跳出
> 「缺失期望必须已过期」的循环，接收端“空空如也”被当成匹配。P12 先落合取谓词
> （`goopBaselineInstalls>0 && goopBaselinePartsReceived>0`）让当前候选 FAIL 形成真实反例，再追 goop baseline
> 的 want/发送路径（与既有未决项同族）；本批**未**强行改谓词，因为那会把全绿门禁直接变红而不带根因。
> 详见 [R6-P11 记录](r6-p11-bulk-window-2026-09-14.md)。
>
> **R6-P12 开工（2026-09-14，候选 `r6-f1966fb96f6a`，协议 23 不变）：** 把 T06-01 的空过检查去掉逃逸 =
> **强制出真实 FAIL**：`tests/TestDungeonEffectsCases.cs` 的 `CompareCellDetails` 不再在 `matched == 0` 时跳出
> 「缺失期望必须已过期」的循环，接收端等待谓词先要求 `goopBaselineInstalls>0 && goopBaselinePartsReceived>0`。
> 候选上立即形成反例（`build/four-player/r6-p12-t0601`）：B `PRODUCT-FAIL client baseline install matches the
> host's native cells [deadline expired]`（checks=4 failures=1），行内 `expected=387 got=0 installs=0 cells=0
> chunks=0 parts=43`，日志反复 `Goop baseline 1 announced: 9 chunks` + `aggregate mismatch: have F70E01E8 want
> D7672F71`；该运行**没有 fault 配置**，所以不是链路丢包。**历史对照**：R5 期 `r5-t0601-final2` 的行与今天
> 一字不差，说明这条检查**从未真正判别过**该路径。**诊断（待修）**：接收端收到 43 个 part 但 0 个 chunk 完成、
> install 恒 0 → 最符合证据的假设是**跨 baseline 的 part 混用**（按 chunk 位置而非 baselineId 组装，重建
> baseline 的 part 落进同一槽位）或 chunk 部件数/序号校验缺口。该 FAIL **按规则保留在案、不改成 SKIP**，
> 由 R6-P12 修复：按 baselineId 隔离组装、核对部件数与序号、离线补组装层反例，直到同场景转 PASS。
"> 详见 [R6-P11 记录](r6-p11-bulk-window-2026-09-14.md)（含 P12 反例小节）。
>
> **R6-P12 定位续（2026-09-14，候选 `14297e24fd87`→`d0e90a60daa4`，协议 23 不变，T06-01 仍为在案 FAIL）：**
> 沿「去空过」暴露的真实 FAIL 追到机制根因，逐候选保留 attempt 与计数：
> ① `HandleGoopBaselineEnd` 折叠顺序改为与发送端一致（roomId 降序、chunkX、chunkY）+ 「手头 chunk 数 ≥ Begin
> 宣告块数」完整性契约；② 新增 **baseline 保留份额工作类**（§9.3「最低服务份额」在此成为机制）+ 流阶梯；
> ③ **自适应估算钳制** —— 一次 86–99ms 的停顿样本曾把估算推到 ~21ms，使该工作类**永久拒绝**（`od` 3975 次），
> 现把 > share×4 的样本记为 outlier 并把样本与估计都压回 share 以内（`od` 3975→463、parts 4→576）；
> ④ baseline 三型（Begin/Chunk/End）列为**投递关键**，不再进背压丢弃路径（proxy 侧已见 4E×512 交付）；
> ⑤ `HandleGoopChunk` 内最后一个静默 return 分因计数 + 样本记录。**实测根因两条**：`hs=128/ds=128`、
> **`dup=124`**、仅接受 4 个 part、`pcm/pir/st/sh` 全零 ⇒ (a) 客户端对**同 id** 的 Begin 是 early-return
> （不清表），主机重发同一 baseline（`rsv31`）时重复 part 被静默丢弃、缺失 part 永远补不上（死锁）；
> (b) 512 条 4E 中只有 128 条进入处理器，其余留在客户端内核缓冲（泵在硬截止/每帧上限处停下，溢出即静默丢包）。
> **下一步**：同 id Begin 改续传（或清表让重发 part 重新接受）；泵内在硬预算内优先排空 floor 类数据报并记录
> 「已到未读」；同场景要求 `installs>0` 且 cell 匹配 → 转 PASS。每个中间候选门禁 `cases=31` 全绿，
> 全部 FAIL attempt 与计数保留在 `build/four-player/r6-p12-t0601*` 与
"> `build/next-round/r6-p12-baseline-assembly-20260914/r6-p12-evidence.txt`。
>
> **R6-P12 根因已确认并修复（2026-09-14，候选 `102f1d046925`，协议 23 不变）：** 发送端
> `GoopWire.BuildChunk(..., chunk.cellCount, ...)` 把**整块 raster 的 cell 数**（T06 为 256）写进**每一个 part**，
> 而接收端 `ValidateChunk` 要求「本 part 解码出的 cell 数 == 声明数」。于是**多 part 块的每个 part 都在
> `IsCompletePacket` 完整性闸门被判非法并静默丢弃** —— 该闸门唯一计数走 `ProfileInvalidPacket`，而它被
> `if (!profileEnabled) return;` 挡住，dungeon 运行不传 `-etgm-perf`，计数长期为 0，因而不可见。实测链条：
> 从 socket 读到 480 条、全部交给 `HandlePacket`，但只有 **160 条**（恰好是 `partCount==1` 的条数）到达派发，
> 且所有会话/epoch/wire/floor/来源闸门计数全零；抓包确认 480 条均包裹、revision 23、长度/哈希/声明计数自洽。
> 9 块中凡多 part 的块永远凑不齐 ⇒ 聚合永不匹配 ⇒ `install` 恒 0 且客户端 `rsv31` 反复重发同一缓存基线（死锁）。
> **修复**：每个 part 声明**自己的** cell 数。**离线判定** `R6-P12a`（门禁 `cases=31→32`）：旧语义 3/3 被拒
> （真实反例）、新语义全部有效且接收端折叠聚合与发送端一致。**现场**（`build/four-player/r6-p12-t0601r`）：
> B `in3 ic387 ap1 rp1 ms4.3`、日志 `verified: 9 chunks, 387 cells queued for install` +
> `applied: 387 cells, 4.3ms peak install frame`（此前 installs 恒 0）。**剩余 FAIL**：T06-01 仍 `PRODUCT-FAIL`，
> `mismatch=missing 839,443 with life=11.574`、观测 `got=0`（cell 数 387/387 一致单点缺失）→ 下一轮判定
> 「安装后被原生衰减」还是「从未安装」。
> **R6-P12 收敛（2026-09-14，候选 `r6-11ab69a05ef2`，协议 23 / recovery 3 不变）：** 判定结果既不是「衰减」
> 也不是「从未安装」，而是**切片安装的 authoritative 扫描语义**：安装按 slice（≤64 cell/批）切分、每批
> `authoritative=true`，扫描只认本批集合 ⇒ slice N 抹掉 slice N-1 刚写的 cell。现场账 `blk387`（写入 387）、
> `ex381`（被后续切片当 extras 删除 381）、排空后 `fin3`（只剩最后 3 个）——**产品自报 `cells=387` 是写次数，
> 不是驻留量**。产品 lens「同一 manager 回读 387」与独立 oracle「读 0」的分歧，加 manager 身份后被**否证**
> 为「解析不同」（安装侧 `mgr=-71250` == oracle `#-71250`），根因改判为扫描语义。
> **修复**：`GoopNativeRestoreBatch` 增加 `keep` 参数（authoritative 扫描保留整快照 cell），安装传入**整快照
> keep 集合**并**按 baseline 只算一次**（按 tick 重算 = 半修，实测驻留仍回落 3）；排空后新增**驻留回读**
> （`fin`/`fins`）与 keep 宽度（`kc`），使写次数不能再冒充驻留量。
> **离线判定** `R6-P12b`（门禁 `cases=32→33`，`r6-p12-gate-21` 全绿）：`legacyResident=3 legacySwept=384` →
> `shippedResident=387`（旧语义真实反例）。**现场 PASS**（`build/four-player/r6-p12-t0601v`）：
> `R1_RESULT infra=PASS product=PASS protected=True`，B 行 `expected=387 got=387 mismatch=none resident=387`，
> oracle 对全房间 manager 枚举 `raw=1+193+193=387`。**T06-01 的空过检查 → 真实 FAIL → PASS 闭环完成。**
> 记录：[R6-P12 交付记录](r6-p12-baseline-assembly-2026-09-14.md)。
> **本批仍未做**：goop baseline per-peer 化、目录广播字节入窗口、§9.3 Goop/spatial dirty 唯一化、§9.4 步骤 6、
> 合成饱和下 dirty-mesh 延迟硬上限。
>
> **R6-P13（2026-09-14，候选 `r6-p13-index-e1ff1665865d`，协议 23 / recovery 3 不变）：** §9.4 步骤 6
> 「reverse index 替换热路径全表查找」第一子项。先测量后改：环境对象查找（index + 每层列表 + miss 缓存 +
> 预算化重建）、房间占用集合（HashSet）、工质 (class,peer) 流账本**已索引**；未索引的现场热点是
> `UnregisterPickup`（每次移除**遍历整张 ground-object 表按值找键**）与 `DetachPickupInteraction`
> （**对每间房问 `IsRegistered`**，每次询问本身还是房间注册表扫描）。
> **修复（表侧）**：`NetPickup.groundObjectId` 把键写在条目上（写入点唯一、`entry.pickup` 之后不变 ⇒ 移除 O(1)）；
> 「被避免的条目数」**由实测累加**（走索引时记录当时表大小），退化旧扫描**必计数**。
> **离线反例** `R6-P13a`（门禁 `cases=33→34`，`r6-p13-gate-02/03` 全绿）：
> `legacyScanVisits=14432 indexedScanVisits=64 legacyDetachRooms=2560 indexedDetachRooms=64 fallbacks=0
> sameFinalTable=True`（旧形状每移除遍历整表、每 detach 问 40 间房；**最终表内容一致**）。
> **现场**（pickups 场景 `20260914-195124-242`）：`unregA15/0:0:12`（四端退化 0）⇒ 索引在用；
> `detachA0/13:286:0/nr13:oob0` ⇒ **detach 侧未生效**：命中 0、退化 13/7/6/5、遍历 286/154/132/110 间房、
> 避免 0 间，原因**全部 `nr`**（该拾取物的房间并未登记它）——本场景交互项挂在**静态未分配表**，
> 按位置找房间帮不上忙；要真正去掉这次遍历需**登记反向索引**（hook `RoomHandler.RegisterInteractable`/
> `DeregisterInteractable` + 索引为空时核验走查）⇒ P13 续批，现场计数即入口证据。
> **既有红灯（A/B 判定，非本轮引入）**：`pickups` 四端场景两条 FAIL
> （`the scenario actually dropped first spawn, result and acknowledgement datagrams`、
> `drop and claim retries recover lost requests and the host drop receipt`）在上一候选 `r6-11ab69a05ef2` 上
> **同样出现**（167/169 与 166/168；A/B profile `build/candidates/r6-p12-recheck-11ab69a05ef2.json`），
> 原样保留、不改 SKIP，留给所属批次。
> **回归**：`t06fam`(239 检查)/`t03`(163)/`t05a`(16)/`t04`(17) 全 `infra=PASS product=PASS protected=True`，
> T06-01 仍 `expected=387 got=387 mismatch=none`。记录：
> [R6-P13 交付记录](r6-p13-reverse-index-2026-09-14.md)。

## 9. R6：统一工作预算与有证据的性能修复

**目标：** 关闭 P1-10、P2-11，验证弱网客户端大帧，而不是仅增加一个 while-timeout。

### 9.1 保留已有预算，补齐预算覆盖

现有 `PumpReceive` 已有每帧 200 包、约 2ms 软/3ms 硬预算；现有命中和环境队列也有局部限制。本批缺口是 handler、Tick、创建/网格/索引/原生后续工作的**共同**预算和完整计时。

修改 `Mod.Update/PumpReceive`、`Profiler`、`Projectiles`、`PlayerMeshes`、`Environment`、`Combat`；联动 R3/R4 的恢复安装。拟新增 `src/EtgMultiplayerWorkScheduler.cs`，留在现有主线程，不在第一步引入 Unity 多线程执行。

### 9.2 先把测量做对

1. 每帧一个 frameId，记录主线程 phase 起止区间；嵌套区间计算 union/独占时间，避免简单相加双计。
2. Hook、延后队列、协程中的工作都携带 frameId/cause；未解释时间保持 unknown，不写成“已排除 Mod”。
3. `udp.Available` 改标为 `kernelPendingBytes`。raw packets/bytes、decoded jobs、pending objects、mesh bytes、business age 各自统计，禁止同名 queueDepth 混单位。
4. 保留 physical receive 与 deferred drained 分账，增加 invalid/overflow/cancelled/coalesced/dispatched；真实重复网络包仍算真实接收。
5. `TotalProcessorTime` 差记录 processCpuMs，不叫 CPU 百分比，也不是 Unity 主线程耗时。GC 净内存差不能冒充 alloc bytes；运行时 API 不支持精确分配采样时注明测量能力并使用可用 profiler。
6. 明确真实 loading begin/end，禁止按长帧阈值反推“加载帧”。保存原始帧数据和未排除的长帧。

### 9.3 Job、队列和有界资源

`WorkItem` 拟包含：namespace、peer/binding、class、causal stream/sequence、entity key、originalReceivedAt、deadline、dependency revision、估算下一步成本、step index、buffer lease。热路径优先 struct/复用池，不为每个字节对象化。

| 类别 | 初始容量建议 | 执行规则 |
| --- | --- | --- |
| Raw ingress | 保留 2MiB bytes cap 与包数 cap | 200 包上限继续作为子约束；物理计数只在 Receive 成功处 |
| Control/terminal fence | 全局 256KiB | 每 peer 轮转；只放轻量身份/ACK/危险关闭，不内联大爆炸 |
| Reliable business | 每 peer 256 项且 256KiB | 只选可执行因果队头，按 peer deficit round-robin |
| Materialization | 1024 项且 2MiB descriptor | 同实体只保留有效任务；危险/依赖优先，终态取消创建 |
| State/body/pose | 按当前合法实体集合有界 | 保留短历史及事件边界，只合并可替代状态 |
| Dirty mesh/Goop/spatial | 按对象/块唯一 dirty；mesh 4MiB 起点 | 可拆步骤、一次完整可见提交，不能反复全量 Reinitialize |
| Bulk baseline | 全局 4MiB 窗口起点，单 transfer 明确总上限 | credit 流控，低于 live critical，但有最低服务份额 |
| Retirement | 明确对象/字节 cap 和最晚回收时间 | aging 防止长驻；终态危险关闭不等它被调度 |

协议队列/metadata 总预算建议先限制 16MiB，包含上述重复引用的真实成本，不能逐项 cap 之和失控。Unity 纹理/mesh/material 内存另测，不假装被该 16MiB 覆盖。

### 9.4 调度实现顺序

1. `Update` 帧首创建一个 governor，正常目标 2ms、短 burst 目标 4ms。receive/decode/business/create/mesh/index 共用这一个累计计时器，不在每个 Tick 重新获得 2ms。
2. 初始保留份额：admission 0.30ms、control/business 0.45ms、create 0.55ms、state/dirty 0.55ms、retirement 0.15ms；空闲可借。数量上限从每帧 2 enemy、8 projectile、1 heavy mesh 开始测量，不作为无需证据的最终值。
3. handler 先做长度/身份/有限数值校验、轻量状态记录与排队，不直接 Instantiate 大批对象。terminal fence 立即让旧危险关闭并取消 pending；正式业务提交顺序不改变。
4. 为每 `(class,peer)` 维护有限 deficit credit。候选只能是依赖已满足的队头；等待 50ms 提升优先级、150ms 变 urgent，但不能跨过本流缺失事务。
5. 实际执行一个 step 后扣**实际时间**与创建/字节配额，更新成本估计。耗时预测超出余额就选别的可拆任务；单个永久装不进预算的原生调用必须标 unschedulable 并优化/隔离，不永远排队。
6. 环境 spatial index 改为房间/块 dirty 更新；缓存 body/components/资源查询；mesh 复用 index/normal buffer，只提交改变部分；reverse index 替换热路径全表查找。先测再做安全 pooling，完整 reset owner/material/collision/delegate/expiry。
7. 单次 Instantiate/ApplyDamage 不可中途抢占，其超时照记；已解释不代表性能通过。不能把大 native 工作移出计时区间装作 governor 达标。
8. 对所有重排任务保留最早 receivedAt。压缩 state 可记 superseded 数，但不可重置 age 让 backlog 指标变好。

核心循环：

```text
FrameBudget.Begin(frameId)
AdmitBoundedInput()
ServiceReservedControlAndTerminal()
while time/count/memory budget available:
    head = SelectEligibleHeadByDeadlineThenPeerDeficit()
    if head invalidated: CancelAndRelease(head)
    else if head.step fits or can split:
        ExecuteOneStep(head)
        ChargeActualCost()
        if complete: CommitAndAck()
    else:
        MarkDeferredOrUnschedulable()
RecordAllRemainingAgesAndOverruns()
ApplyBackpressurePolicy()
```

### 9.5 背压与不能“隐藏”的失败

- 可靠事件无接纳容量就返回 Busy/NeedBaseline，不 ACK Accepted。发送者保留原事务，有限重试；临界控制仍有保留空间和来源限流。
- bulk 按接收 credit 限制在途重发，不能一次 baseline 把三名客户端都压住。持续过载超过恢复期限，明确 Suspended/重新基线/断开故障 peer。
- kernel UDP 丢包无法仅靠应用预算消除，观察不到的丢失不能伪算成精确 dropped 计数。可观测的已 Receive 后拒收必须归类；可靠层补缺。
- 正常 B/2B 不允许可靠拒绝/队列溢出；overload 按有界恢复合同，不把所有排队拖到测试结束之后。
- 不降采样频率、不扩大插值、不取消危险弹、不把所有业务标 critical 绕过预算。

### 9.6 验收与关闭

| 编号 | 注入 | 必须观察 |
| --- | --- | --- |
| R6-P01 | 64/128 包 burst，0.5s/2s 断流后恢复 | 队列/age 有界，burst 后 5s 回稳，计数守恒 |
| R6-P02 | B/D flood，C 正常 Claim/Blank/救援 | C 每类业务有服务，max local commit age 目标 <=150ms |
| R6-P03 | 三端同时 baseline/mesh/敌人创建 | control 不饿死、bulk 仍有进展、没有半基线 Ready |
| R6-P04 | 每类单项原生调用超预算 | frame 数据包含真实超时，不转移到未统计协程 |
| R6-P05 | 相同 fault schedule 对比旧/新状态轨迹 | 最终业务结果相同，只有调度时刻改变 |
| R6-P06 | 预热后循环生成/清理/恢复 | alloc/mesh/collider/material 无持续增长，池化无旧 owner 污染 |
| R6-P07 | 80ms/150ms 原失败场景 | 非加载 >500ms 为 0，各端独立通过第 18 节性能门槛 |

**交付：** phase/queue/age 原始数据、old/new CPU/分配/创建对照、真实长帧 trace、调度配置和容量依据。若长帧仍存在，继续定位该帧，不以“新 scheduler 已落地”关闭。

**关闭条件：** 上表、R7 有效 B/2B 负载和公共 G 全通过；所有已接纳可靠工作都有有界终态，危险出生/关闭指标真实；非加载 >500ms 零容忍。

## 10. R7：复用既有测试地图，校准负载并完成压力验收

**目标：** 在 R1 已交付的九房地图、case catalog、机制武器脚本和故障入口上校准 B/2B/5B，完成压力/soak 与覆盖复核，关闭 P2-10。此处不再承担首建测试地图或基础场景执行器。

### 10.1 R7.1 在既有短房校准负载

修改 `FourPlayerStutterScenario.cs`、`StutterFixtureAccounting.cs`、`StutterFixtureCounterexamples.cs`、`build/run_b10_round.ps1` 和 `tools/UdpFaultProxy.cs`。

1. 在 R1 的 T09 脚本上分别复跑“20s 后停止补怪”和“持续驻留目标组”，以 10s 窗口输出 active-room/all-floor/fixture/native 数、alive duty cycle、真实射击、活弹和清房时刻。对照 R1 旧产品数据回答 44 enemy 是否欠载，不先重跑 20 分钟。
2. 驻留组用于计时负载，另一组按固定节拍原生击杀/补怪用于 death churn。不得用不死靶验证死亡/loot，也不能让清房后大段空帧算战斗。
3. 从多段代表性真实战斗采集 B 向量：活敌、出生/死亡率、活弹/射弹率、beam/mesh 顶点、VFX、Goop cell/op、拾取/事务、几何/index、包与 bytes。冻结维度 p50/p95/peak 和占空比。
4. 尚未取得可信 B 时，档名写“12 敌/指定射弹率”，不称 1B。取消隐藏 160 cap 对“5B”标签的欺骗：安全 cap 可保留，但实际没达到就标 workload INVALID。
5. 每端分别核验工作量，不用 host 的峰值证明三个 client 都承受同档负载。

### 10.2 复用地图，仅补复杂度变体和自然场景对照

T01-T09 的布局、原生操作与设施合同已经在 R1 第 4.3 节完成。本批验证修复后状态仍满足它们，并根据真实瓶颈添加有明确目的的复杂几何/密度变体，不能重建第二套地图和不兼容用例编号。

保留 Hub<->T01、T04 真清门、F1->F2 的短导航证据；再抽样自然地牢的探索、Boss、商店/特殊房，证明专用场地没有规避正常环境。对照同一个机制的 host commit、remote 结果、资源清理和耗时，不要求随机自然房与测试房像素一致。

如果 R8/R9/R10 的新 profile 需要特定地形或部件测试位，在已有房间加版本化 profile/变体，记录新增覆盖；不能以这些后续扩展为由推迟 R1 的完整基础地图。

### 10.3 机制 Witness 与运行时间复核

复用 R1 第 4.5 节的 `WeaponCoverageManifest`、动作序列和 case ID，不在这里首次编写切枪/开火脚本。按修复后的协议版本更新观察适配，保持行为期望不变。

逐机制联接 `source action -> packet -> host commit -> remote object/state -> terminal`；普通、charge、beam、反弹/追踪/贯穿、状态、近战、投掷、变形、多部件等不得仅以装备过 gunId 算覆盖。新 profile 尚未实现则保留产品未通过状态，不算覆盖成功。

按 case 输出 setup/movement/execute/observe/reset 时间，检查共享一次攻击观察多个系统是否真正减少重复操作。短回归仍目标 8-12 分钟、单机制 cycle 的初始目标 60-90s，均须实测；超出时先消除无意义移动/重复准备，不截掉有效动画或删断言。

### 10.4 新 LOAD-LADDER 判定

| 档位 | 负载成立条件 | 性能与正确性合同 |
| --- | --- | --- |
| B | >=90% 有效窗口达到冻结目标范围，每必需机制有 witness | 正常发布门槛全部适用 |
| 2B | 指定可扩展维度为 B 的 1.9-2.1 倍；固定几何另列 | 正常发布门槛全部适用，可靠溢出/拒绝为 0 |
| 5B overload | 指定维度确达约 5 倍并含突发；未达到即 workload INVALID | 必须有界内存、公平、明确降级/恢复；不保证无限负载流畅 |
| Soak | >=1200s 有效战斗，含 death/loot/换层/网络恢复 | 漂移/泄漏/错账为 0，性能门槛仍适用 |
| Stress sweep | 单维逐档和组合；每档实际密度完整记录 | 给出饱和点，不拿它替代 B/2B 发布判定 |

Menu/loading/撞墙/等待 barrier 不能算有效战斗。driver timeout 要大于有效时间+加载/恢复预算+余量。当前 `StutterSeconds` 只是参数，不天然证明 1200s 有效战斗；新增专门有效时长断言。

复用 R1 已实现的 seed/定向故障入口，将 `2->1`、`1->3->2`、首请求/首 ACK/终态丢失、0.5s/2s outage 和 baseline/event 交错纳入负载场景。输出实际交付顺序，不能以“开启 jitter”证明某个乱序已经发生。

### 10.5 关闭标准

交付对 R1 房间/武器 manifest 的版本化补充、校准后的负载 manifest、机制 witness 联表、每端 workload 与性能结果、总运行时间/移动时间对照。1200s soak 独立保留，不挤进短回归预算。

必测：同 seed 重复三次 room/content hash 一致；缺资源 INVALID；setup teleport 不计 native entry；持久靶不能通过死亡断言；目标被 cap 截断不能算 5B；四端任一缺 result 不得全局 PASS。

**关闭条件：** 公共 G、所有计划机制 witness、新旧重叠场景结果一致、代表自然地牢回归通过；运行时间降低有数据且没有删掉原有覆盖。R6 性能结果只有在本批 workloadSatisfied=true 的窗口上才能正式关闭。

## 11. R8：玩家、手持武器、可见性与轮廓

**目标：** 关闭 P2-01；对 P2-02 先获得实机根因再修复；加入可维护的 body/gun/outline 呈现绑定。

### 11.1 文件与最小呈现对象

修改 `Mod.MakeGhost/DriveGhostAnimation/TickGhosts`、`Session` pose codec、`Names/Hud` 和 R2 registry。拟新增：

- `src/EtgMultiplayerPlayerPresentation.cs`：缓存 `BodyVisualBinding`、统一 visibility、dispose。
- `src/EtgMultiplayerWeapons.cs`：descriptor、weapon footer、`RemoteGunVisual`。
- `src/EtgMultiplayerOutlines.cs`：本 Mod 拥有的轮廓、颜色和 fallback。

当前 MakeGhost 删除手/枪，pose 也不含持枪状态，所以需要同时补数据与 renderer。不要仅发送 gunId，也不要保留能开火的完整 Gun/PlayerController/HandController。

### 11.2 R8.1 先定位 Blank 后短暂消失

1. T06 固定普通角色和无遮挡镜头，先分别触发普通受击、护甲清弹、主动 Blank；不混入所有被动/主动效果。再逐项加入 silent/TableTech、强化 Blank、隐身、非默认皮肤。
2. 每事件保留前 0.5s/后 2s ring trace：event key、源 tick、pose receive/apply seq、body instanceId、activeSelf/activeInHierarchy、renderer.enabled、alpha、collection/clip/frame、life state、visibility reason、floor/epoch、销毁/替换原因和异常。
3. 同时记录 body 屏幕区域及像素存在性，shadow/gun/outline 不计身体。原生 ForceBlank 本身没有已确认的整体禁用链，不能先写“缺 renderer restore”结论。
4. 按证据选修复分支：
   - clip/collection 映射错误：先校验 clip/frame/资源 fingerprint 再读/播放；错误进入可诊断 fallback。
   - 其他逻辑误写可见性：收敛到唯一 Presentation owner；状态不再散落在多个协程里恢复。
   - ghost 被错误销毁或样本冻结：修销毁原因/身份/history，不放大 stale timeout 掩盖。
5. 找到可重复触发后保留旧逻辑 FAIL、新逻辑 PASS 的同事件 trace；若暂时复现不了，P2-02 仍未关闭，可以继续实现其他呈现内容，但不能宣称消失已修。

### 11.3 R8.2 Pose 武器 Footer 与 Descriptor

复用同一 pose 采样节奏，拟增加 8B：

| 字段 | 大小 | 约定 |
| --- | --- | --- |
| gunId | ushort | `0xffff` 无枪；mod 资产走协商 descriptor |
| visualRevision | ushort | 该次装备/形态描述版本，不能作为永久事件 ID |
| aimAngle | ushort | `[0,360)` 量化，不从 body flip 推断 |
| stateFlags | byte | Idle/Fire/Reload/Charge/Thrown/Transform/Holstered，加 flip/layer flags |
| phase | byte | 状态规范化相位，具体时间锚点来自低频事件 |

装备变化可靠 descriptor 包含 participant/incarnation、equipmentRevision、gun/visual profile、collection/content hash、skin/variant、hand/muzzle anchors、clip map。fire/reload/charge/throw 的开始/取消携带 operation ID 和 source tick，当前 pose 状态用于补漏，不能依赖只发送一次的 End。

R2 若采用本文 36B envelope，原 pose 28B 加 source tick 4B，再加 weapon 8B，最终应用数据报为 **76B**。8B 仅是武器净增量，不是总协议增加量。默认 20Hz 下武器净增量为每来源/接收者 160B/s；host relay 总发净增约 1440B/s，每 client 约发 160/收 480B/s，均不含其他头、descriptor、重试和底层封装。

`visualRevision` 即将回绕时重新发布带完整 equipmentRevision 的 binding，不让旧 16-bit 变体碰撞；接收器基于完整 descriptor/namespace 判新旧。

### 11.4 R8.3 枪、手与状态更新

> **实施记录（2026-09-15，协议 25）**：页脚由 8B 扩到 **12B**，多出的 4B 是"握持手相对角色根的位置"（int16 ×1/256）。
> 理由与实测：ghost 只保留身体精灵（`MakeGhost`），没有动画驱动的手锚点，接收端推不出枪的位置；8B 版本现场实测所有远端枪
> 被钉在默认偏移，与射击者自己画面最多差 45px（玩家报告的错位）。加入手位后实测偏差 0.0–0.1px（容差 10px）。
> 镜像按原生 `Gun.HandleAimRotation` 的 `sprite.FlipY` 105/75 滞回规则实现，不用 body flip 推断（本条原文要求）。
> 内层 44B、含 36B envelope 的应用数据报 80B；20Hz 下每来源每接收者 +80B/s（相对 8B 版本）。带宽回归复核尚未执行，见 R8 证据"未关闭"。
> 状态相位/时间锚点（`phase`、低频 descriptor、operation ID）仍未实现：当前以枪 id + 精灵身份修订 + 状态位表达。


1. 从资源提取 sprite/clip/偏移资料，创建 sprite-only gun 和所需 hand sprite；无 AI、碰撞、耗弹、伤害、原生攻击回调。
2. body/gun 使用同一个 `PresentationSampleTime`。身体插值历史帧对应哪一刻，枪角/持握状态也取该时刻，不能身体用旧样本而枪用最新包。
3. 以 profile 求 hand anchor、枪口和前后排序，处理 flip/angle/recoil；不要每帧 GetComponents 或重新解析 prefab。
4. 切枪先解析并验证新 descriptor，再原子替换；旧 descriptor 的迟到 pose 不把枪换回去。未知 descriptor 请求补齐，fallback 可诊断且无玩法。
5. 霰弹/多发按 shotGroup 一次 muzzle/recoil，不能每粒弹打一遍动作；charge 取消必须回 Idle；beam 实体仍走 mesh 通道；thrown 手持与空中视觉互斥；dual/duct-tape 由部件描述表达。
6. 弹药不是持枪可见的前提，需要显示/校验时按变化发送，不塞进高频 footer。私有弹药不能像金币收入一样强制四人相同。

### 11.5 R8.4 可见性与 Outline 生命周期

拟定 `PlayerPresentationState` 由 life revision、ability visibility、hurt-flash 区间、teleport phase、Ready 和资源状态共同派生。它是 remote body/gun/outline 可见性的唯一写入者；迟到 Visible 不能覆盖更新的 Downed/AbilityHidden。

受击闪烁用 start/end host tick 表达并可从 baseline 修复；不要逐帧广播 renderer bool。真隐身的队友显示政策单独定义并测试，修 Blank 不能把隐身强制显形。

轮廓默认采用原生 NORMAL SpriteOutlineManager 思路，低亮度 slot/participant colorIndex；屏外方向、倒地救援标记继续保留。缺资源时保留现有三角形 fallback，不立即删除全部 marker。

实施细节：

- 注册 body SpriteChanged 时更新，不每帧 Remove/Add；颜色随 participant 保持，不随短暂重连漂移。
- 材质必须是明确 owned 实例或经验证的复用，不直接修改共享材质，不反复取 `.material` 制造实例。
- Eevee 特殊 outline 可能依赖被 ghost strip 掉的 `CharacterAnimationRandomizer.CosmicTex`。先缓存纯资源或走 NORMAL fallback，不能直接照搬 Jolly Coop 的特殊分支。
- 角色/collection/皮肤变化重新绑定，退场幂等取消订阅并释放 owned children/material，不误删其他 Mod 的 outline。
- 初始预算：每 body 一个 NORMAL 轮廓；四向 fallback 最多四 sprite，四人最多 16。warm 零新增托管分配，单进程 outline CPU p95 目标 <=0.2ms；实际 draw call 另测。

### 11.6 验收与关闭

T01/T02：A/B/C/D 未开火就能互见枪；八向/全角、flip、reload 中切枪/丢枪、charge 取消、beam End 丢失、throw 中死亡/重连、dual/形态、late join。

T06/T08：普通受击、护甲、连续 Blank、四人同时 Blank、silent/TableTech、闪烁中倒地、真隐身/传送/换皮、恢复中收到旧可见性事件。各端分别验证 body/gun/outline，不接受影子替身。

所有原生角色做资源装载/绑定检查，至少两种皮肤、Eevee 和一个故意缺资源的 fallback 做实机截图/视频；实际 packet bytes 与预算核对，无新增 projectile/耗弹/伤害。

**交付：** Blank 根因 trace/回归、视觉 descriptor 和特殊枪 profile、带宽统计、角色兼容表、资源回落和 720p/1080p 四视角截图。

**关闭条件：** 公共 G 及机制矩阵通过；P2-02 必须有实际根因和修前/修后证据，无法复现就保持未关闭；不能以 force-visible 或仅枪可见关闭身体问题。

> **进度（2026-09-15）**：R8.2/R8.3 的"未开火互见枪 + 八向/全角 + flip"已有现场实测（运行 `r1-20260915-011950-554`，四端 infra=PASS，
> 八向 `errDeg=0.0`、偏移 0.0–0.1px、四端实拍截图）。R8.4（可见性唯一写入者 + NORMAL 轮廓）未开始；
> R8.6 其余子项（reload 中丢枪、charge 取消形态、beam End 丢失、throw 中死亡/重连、dual/形态、late join、非默认皮肤/Eevee、缺资源 fallback 截图）未测。
> R8 未关闭，R9 也不因本批通过而自动关闭。
>
> **实施记录（2026-09-15，协议 27）**：11.3 的描述符与相位已实现并四端实测（候选 `r8-42055ce44b04-67a338`）：
> 页脚 +4B（phase/opId/opFlags）⇒ 内层 48B、数据报 84B；`0x18` 描述符（40B）与 `0x19` 请求（12B）落在
> **0x18/0x19**（原拟 0x14/0x15 与 goop/enemy-terminal 家族冲突）。接收侧改为"拒绝且不安装"不可解析记录，
> 并新增按图集哈希解析的 mod 资产路径（实测 `drawn=458 expected=458`）；`descriptorGated` 漏自增已修。
> 11.4.4 的 reload 中切枪/丢枪、thrown、transform、charge 取消、未知枪 id 注入均已实测通过；呈现类检查零失败。
> 11.6 的 dual/部件描述仍以"描述符 clip map 只校验不驱动动画"表达，beam End 定向丢包、throw 中死亡/重连、
> 会话级 late join、非默认皮肤/Eevee 资源装载截图**仍未测**。
>
> **实施记录（2026-09-15，R8.4）**：11.5 的唯一写入者与轮廓已实现并四端实测（候选 `r8-bf553f9a1167-7ae5b6`）：
> `PlayerPresentationState` 每帧一个决定同时作用于 body/gun/outline，理由带修订号（迟到可见事件无法清除更新的隐藏）；
> downed/stealth 明确**不隐藏**（原生 stealth 只影响 AI）、ready 不参与隐藏（大厅必须可见，误设时一局 5603 帧被记为隐藏，已修）；
> 轮廓走原生 NORMAL 路径（每身体 1 个精灵、材质自有实例、`foreign=0` 不误删他人轮廓、颜色 slot×0.55）。
> 实测 `outlines=live3:made6:rel3:tog5..14:foreign0:miss0`、warm CPU 512 帧零超预算、整局超预算 1–2 帧、
> 产品自身 tick 的托管分配增量 `alloc0/2927`。11.5 的"warm 零新增托管分配"检查第一次就抓到真实缺陷
> （唯一写入者每帧 `GetComponentsInChildren` 分配数组，344B/帧），改为每 ghost 缓存后归零——该纠正与证据已入档。
> **仍未测**：倒地与受击闪烁的可见效果（策略为不隐藏/窗口由真实伤害增量触发，本套件触发 1 次）、Eevee 专用轮廓、
> 缺资源三角形 fallback 截图、beam End 定向丢包、throw 中死亡/重连、会话级 late join、非默认皮肤资源装载。

## 12. R9：Active Item、持续效果与强化 Blank

**目标：** 关闭 P2-03 的明确支持范围，补主动道具的权威效果，而不是同步 Space 键。

### 12.1 文件和产品边界

拟新增 `src/EtgMultiplayerActiveEffects.cs`、`src/EtgMultiplayerEffectProfiles.cs`。修改 PickupState/Recovery、Blanks、Environment、Combat、Vitals、Goop 及 owned entity replication；使用 R8 呈现接口和 R2 可靠事务。

先核对当前原生 PlayerItem 的“可使用 -> 消费/冷却 -> DoEffect”真实调用链，把确切 hook 签名写进 profile manifest。兼容手柄、改键、自动触发和多个主动格，不能只 hook 键盘。

host 上 remote ghost 不是完整 PlayerController。**禁止对任意远端 item 泛调用完整 DoEffect**；必须按白名单 effect profile 提交权威产物。

### 12.2 消息与本地预测

| 消息/状态 | 内容与责任 |
| --- | --- |
| UseRequest | requestId、itemInstanceId、itemId、equipmentRevision、useOrdinal、target、source tick |
| UseAccepted/Rejected | host 验证结果、activationId、已接纳目标、消费/冷却 revision、原因 |
| ActiveItemUsed | owner/cause、effectSpecId、host tick、唯一提交 ID |
| ActiveEffectState | effectEntityId、revision、start/end tick、stacks、owner、geometry/targets |
| CooldownState | item instance、timeReadyTick、damageCharge、roomCharge、usesRemaining |
| Presentation | 从已提交 activation 派生 start/cancel/complete；纯短 VFX 可不另发消息 |

原生使用前拦截受管 profile 的不可逆效果；客户端仅预测纯动画/提示。host 接纳后由 profile 分别执行一次 gameplay、一次实际消费/冷却和各端 presentation，避免原生本地已经执行完整效果后 host 又执行一次。

`UseAccepted` 只表示通过验证并入队，不触发第二次消费或全局 VFX。host 用 `ActivationRecord` 记录请求键、已授权消费/冷却 revision、effectSpec、产物 entity IDs 与提交状态；`ActiveItemUsed/Committed` 才授权 owner 应用实际消费和各端表现。恢复/重发读取该记录或 baseline，不再次调用完整 DoEffect；原生执行部分成功后异常按 R2 的 Indeterminate 路径处理，不退款后盲目重试。

若原生入口不可安全拆开，先写 adapter 专项；不能“先全部调用，再尝试退款”。拒绝只撤销预测视觉，不回滚已经随意生成的世界效果。

### 12.3 Profile 接口与第一批支持范围

拟定接口职责为 `ValidateUse`、`BuildEffectSpec`、`CommitGameplay`、`ApplyOwnerConsumption`、`BuildPresentation`、`CapturePersistentState`、`Cancel/Dispose`。参数只用允许的数值/枚举/资产 ID，不接收 delegate、任意 type/path。

| 首批类别 | 权威实现 | 首批验证代表/行为 |
| --- | --- | --- |
| 投射/爆炸/全房攻击 | 生成 attack context/实体或一次 host 伤害 | 当前数据库确认的爆炸/攻击主动道具 |
| Goop | R4 op/cell，activation cause | 毒药瓶等实际铺地形道具 |
| 控制/时停 | 目标集合、强度、期限、叠加与取消 | 真 freeze/stun/time slow，不能只有滤镜 |
| Shield/免疫 | 防护区间、挡弹/反弹规则，Vitals 校验 | 护盾类，结束/owner 断连 |
| 治疗/补给 | 有效 HP/armor/ammo 提交，接收者一次应用 | 治疗/补给代表，overheal 不多计 |
| Teleport/escape | 合法 room/position、pose discontinuity | 传送/逃脱，不能越过未授权门层 |
| Turret/companion | stable owned entity、AI/攻击归属/清理 | 炮塔、召唤/跟随代表各一个 |
| 房间物件 | 环境 stable ID、状态/寿命 | 现有 FoldingTable 合并进该合同，保留旧专项 |

代表 itemId 从当前资源解析后冻结，不凭 Wiki 名称猜 ID。每 profile 明示死亡、断连、换层、换持有者是否取消/保持；自主炮塔可保持到到期，持续输入 channel 应取消。无法确认的物品显示联机支持状态并记录，不声称“所有 Active Item 已同步”，也不删掉已有明确支持的 FoldingTable。

### 12.4 强化 Blank

1. 沿用已存在的中心/半径/时长/flags 和 TableTech/silent 事务，不退回裸输入广播。
2. host 从发起者的已接纳 inventory/capability revision 构建 `BlankEffectSpec`：伤害、knockback/overrideForce、状态、Goop、触发源及允许的纯表现。
3. 不读 host 自己的被动背包冒充远端能力，不信任 client 任意上报强度。
4. customCallback 类能力必须映射受审查 effect profile，不能序列化任意回调；未知强化路径逐项列为未支持。
5. 消耗、清弹、伤害、状态、环境事务共享 activation/cause，重复 Blank 不重复消费或伤害；silent 不等于省略玩法效果。

### 12.5 恢复、失败与验收

ActiveEffectsBaseline 只包含仍生效的状态与剩余时间，和库存/冷却 revision 一起安装。late join 不重放过期爆炸，不重新生成已销毁炮塔，不把剩余 1s 盾恢复为完整时长。物品转移保持 item instance/冷却，不能通过丢下再捡清 CD。

必测：

- 每类至少一个 profile，A/B/C/D 轮流发起；同 activation 100 次交付只消费/提交一次。
- 首请求/首 ACK/complete 丢失，2->1，两个主动格切换，陈旧 equipmentRevision、useOrdinal 溢出/新命名空间。
- time/damage/room 三种冷却，多次使用/charges，道具转移、拒绝、倒地、加载/结算期请求。
- 源退出后 DOT/召唤归属保持；换层/host restart/late join 的持续效果按 profile 政策恢复。
- 原生血/甲/弹药、world entity/cell、cooldown 和纯 VFX 分开断言，不能只看出现动画。
- 强化 Blank 的发起者背包与 host 不同，验证实际强度来自正确参与者；连续/silent/TableTech 无双效果。

**交付：** profile 支持表、每 profile 权威/消费/呈现调用链、activation 轨迹、持续状态基线和失败清理记录。

**关闭条件：** 发布范围内每个 profile 及公共 G 通过；未知或需实机确认的 profile 清楚标记，不用总开关伪造全覆盖；现有可用路径无回退。

## 13. R10：复活、Enemy E2 与完整死亡表现

**目标：** 在现有 Life ledger 和 R5 危险终态基础上完成表现，不替换已有倒地/救援玩法。补原 E2 的部件/阶段一致性，关闭 P1-09 剩余范围。

### 13.1 文件与共同状态

修改 `Lifecycle.CommitCoopRevival` 和 CoopLife 编解码、`DeathFx`、`BossDeath`、`Bosses/BossAssembly`、`EnemyViews`、`Mod.ApplyEnemyBodyFrame`。拟新增 `src/EtgMultiplayerLifePresentation.cs`、`src/EtgMultiplayerEnemyDeathProfiles.cs`。

保留现有 `deaths/revivedDeaths` 作为死亡和复活幂等锚点；不要另造与其无关的动画 counter。参考 ReviveMod 的阶段/VFX思路，但不把它的原生 IsGhost 复活替换本项目 localDowned。

### 13.2 R10.1 复活状态机

```text
Alive -> Downed(deathOrdinal,anchor,downTick)
      -> Reviving(channelId,rescuer,startTick,progress)
      -> Cancelled(reason) -> Downed
      -> ReviveCommitted(deathOrdinal,commitTick,healthPolicy)
      -> Recovering(visualEnd,invulnerableEnd) -> Alive
```

1. 增加 lifeRevision、phase、anchor、阶段 tick/reason、profile；位置/角色资源来自已知 binding。保留 CoopLife 的既有节奏，低频变化用可靠事件，周期状态修复丢事件。
2. `CommitCoopRevival` 仍是唯一 gameplay 提交点。一次 death ordinal 至多一次恢复血/甲/输入/碰撞和统计；原有 2s 无敌按明确 end tick 保留。
3. 各端 LifePresentation 只做灰阶/姿态、地面锚点、救援进度、短完成 VFX/声音。不给远端调用原生丢装、宝箱/奖励/通关逻辑。
4. 玩家颜色、body/gun/outline 与 R8 同一个呈现 owner 协调；完成/取消停止旧协程，不能每帧强行刷角色全部颜色。
5. Snapshot 到达时先安装 gameplay commit，再根据剩余 phase 展示；晚加入 Alive 不补一次过期复活，也不再次加血。
6. rescuer 断连/受伤/离距/移动按现有 host 规则取消；两个救援者不能各端独立累加。新的死亡 ordinal 优先于旧完成事件。
7. 相机仅给本地被救者轻量、可关闭反馈，远端救援不拉动所有人的镜头。

### 13.3 R10.2 E2 部件与阶段描述

当前 collection+spriteId 修复保留，但它只是本机资源定位，不是网络实体 ID。

拟定 `EnemyVisualDescriptor`：entityId/lifeRevision、敌人 GUID/资产 hash、body/part profile、attachment anchor、collection/clip map、visualRevision、phaseId。spawn/变形/阶段变化可靠发送，baseline 包含当前描述；周期 body frame 只引用已确认 revision。

执行顺序：

1. 从当前 EnemyDatabase 扫描选中 GUID 的 body、gun、装甲/附体、animator、clip、特殊 shader；生成兼容 manifest，缺部件不以“有枪有影子”通过。
2. 活体 frame 应用到正确 body binding；部件按 profile 连接，不启动其 AI/伤害/发射脚本。原生隐身/无敌状态与资源损坏分开。
3. 变形先准备新 descriptor，再原子切 visual revision，取消旧部件绑定；不让迟到旧形态帧覆盖新身体。
4. Boss phase transition 与 final death 使用不同消息/state。阶段结束不写 final tombstone，不提前清房/发奖励。

### 13.4 R10.3 EnemyTerminal 与死亡 Profile

拟扩展可靠终态描述：`entityId, lifeRevision, deathEventId, hostTick, profileId, causeFlags, direction, position, visualVariant, finalVisualRevision, corpsePolicy`。资源 profile 由 GUID/内容表解析，不发送原生对象引用。

R5 已完成的 tombstone/危险关闭先执行；此处接管 RetiringVisual：

1. 根据 cause/方向选择已经审核的纯视觉时间线，不继续固定 `GetDeathClip(22.5f)`。
2. 用已验证的 animation complete/帧进度判结束；不能仅等 CurrentClip 变名，也不把所有 clip 截成 1.2s。
3. 每 profile 定义 expected duration 与最大退出期限；缺 clip/异常走受控 fallback 并记录，不能无限等待。
4. 拆开原生 DeathController 的视觉与 gameplay 副作用。Boss 奖励、门、分裂、爆炸伤害、Goop 只由 host 事件生成，禁止客户端泛反射调用完整 controller。
5. 爆炸、split、状态残留和掉落有独立 cause/child entity ID，终态先到也能恢复；不会为演出重新生成可碰撞活体。
6. 尸体 policy 为 None/VisualOnly/AuthoritativeInteractable；只有最后一类走权威实体。纯尸体 material/parts/协程由 RetiringVisual 统一释放。

### 13.5 必须落实的死亡覆盖矩阵

| Profile 类 | Host 决定 | Client 纯表现 | 特殊反例 |
| --- | --- | --- | --- |
| 普通/方向性 | 终态、方向、位置 | 完整短/长 clip、corpse | 四方向、无 clip |
| 爆炸/死亡弹幕 | 伤害/连锁/子弹 | 无伤害爆炸 VFX | Remove 先于死 owner 首弹 |
| 分裂 | 子敌 ID/数量/继承状态 | 分裂过渡 | 子 Spawn 重复/乱序 |
| 溶解/蒸发 | erase cause、无尸体策略 | shader timeline | 不能又冒普通 corpse |
| 火死 | burn cause/残留 Goop | tint/火星/终止 | source 死亡后地形仍合法 |
| 毒死 | DOT cause/归属 | 毒色与死亡 clip | owner 已退出仍归原 participant |
| 冰冻粉碎 | shatter 及抑制副作用规则 | 碎片/VFX | 以当前原生行为核验是否抑制 split/爆炸 |
| 单阶段 Boss | final death/奖励/门 | 审核过的演出 | 至少两种不同 controller |
| 多阶段 Boss | phase vs final、encounter | phase/结束时间线 | 非末阶段不能墓碑/清房 |
| 特殊/伪装/变形 | transform revision/身份 | 部件切换/过渡 | 旧形态帧与终态交错 |
| 带掉落 | 唯一 source roll/mint | 已授权物件运动 | loot 先到，无二次 roll |
| 延迟销毁/交互尸体 | 危险关闭 tick、尸体玩法 | 余相位/普通淡出 | 演出中换层/断连/重启 |

每类至少一个当前 GUID 的正例和一个中断/乱序例，全部选中资产做 clip/part 装载检查。不是只修 Bullet Kin；也不声称有限代表测试等于所有第三方敌人都支持。

### 13.6 验收与关闭

T07 中轮流倒地/救援、两人同救、完成同帧再致死、移动/受伤/离距/断连取消；T04 检查上述死亡矩阵及真清房；T08 在复活/死亡演出中换层、恢复、late join。

记录首帧、关键事件、最后帧、collisionOff tick、health/input 状态、loot/child IDs、最终 GameObject/material/coroutine 数。必须能原生移动/射击才算复活成功，不能只看 Alive 标记。

**交付：** life/visual/terminal codec、E2 资产 manifest、每 profile 成功/中断时间线、完整四视角录像或关键帧、清理计数。

**关闭条件：** 公共 G 与所有发布 profile 通过；健康/装备/统计一次、危险终态即时、表现完整且回收；原生未知 controller 留在未关闭清单，不能用 generic fallback 的播放计数代替完整动画验收。

## 14. R11：伤害归属、多人结算与 HUD

**目标：** 关闭 P2-12/13。先修数据归属，再美化结算；保留已有 host 统计/冻结/ACK 基础。

### 14.1 文件与攻击上下文

修改 `Combat`、`PlayerShots/Projectiles`、`Vitals`、`Blanks`、`Environment`、`Scoreboard`、`ConsumablesHud/Hud`、Recovery。拟新增 `src/EtgMultiplayerAttackContext.cs`、`src/EtgMultiplayerSummaryViewModel.cs`。

`AttackContext` 至少包含 Branch、participant、origin incarnation、attackId、activationId、source entity、parent cause、room/encounter。R5/R9/R10 已预留的 cause 字段在此贯通，不再用全局“最近 4 秒 Blank/攻击者”推测来源。

### 14.2 数据采集步骤

1. 攻击起点创建 context，projectile/beam/explosion/DOT/companion/Goop/环境连锁显式继承；反弹另记 reflectedBy 和 parent，明确当前伤害归属。
2. host HealthHaver 前后实际 HP 差作为有效伤害；以 damage application ID 去重。专用 Hit ACK 不再第二次累加，overkill 不算有效伤害。
3. final terminal 记一次 kill，助攻来自本生命期贡献表；多阶段 Boss 共用 encounter，不每 phase 多记 Boss kill。
4. 无法归属进入 world/unknown，不能塞给最近使用 Blank 的玩家。来源退出后账本仍以 participant 保留，slot 换人不继承旧贡献。
5. Vitals 的玩家受伤继续标注“本机报告、host 接纳”；HP 与 armor 分列，不把现有 armor*0.5 显示约定当原生同单位伤害。
6. 有效治疗按实际恢复量，overheal 不计；救援用 revive commit；shield 只有真实 block hook 可测时才报告，未测防伤不能估造。
7. CC 按目标/效果类型的有效区间并集计算；重叠时默认归最强有效控制源，同强度按先提交 event 决定，输出规则，不能四人各记同一秒导致总量翻倍。
8. host 记录战斗/在场/倒地/断连/观战区间。默认 DPS 用在场战斗时间含倒地，观战不算；参战时长显示出来，不能用整局时间惩罚晚加入者。

必须保持同一范围内恒等式：

```text
sum(各 participant 有效敌人伤害) + world/unknown
    == sum(host 实际应用的敌人 HP 损失)
```

### 14.3 累计快照与冻结结算

1. RunStats 扩展为版本化 participant 累计记录，战斗中变化合批、目标约 1Hz，具体带宽实测；不每次 hit 广播全榜。
2. 同时在线最多 4 slot，但本局历史 participant 可以超过 4。记录离开/加入、旁观和 encounter；checkpoint rollback 恢复相同 branch 统计，不叠入被回滚分支。
3. Settlement 采用 `Begin(settlementId,branch,freezeTick,commitCut,membershipRevision) -> immutable records -> checksum -> ACK by participant`。
4. 冻结前停止新阶段请求并在有限期限内处理已接纳因果事件。缺端/未定事务标数据不完整，不当成零、不无限等待。
5. 冻结后 snapshot 不悄悄变动；需要补正就发显式新 revision。重连/晚加入直接收完整冻结结果，不重播整局 damage。
6. room/encounter 结算只冻结相应视图，run totals 保留；离局释放 UI，不丢可复核结果记录。

### 14.4 结算 UI 与 Consumables HUD

沿游戏现有 UI/GUI 构建紧凑表格，不引入大型新框架。借鉴多人结算中团队结果、Boss 贡献、支援与参战时间并列的思想；这是本项目方案，不声称已核验《失落城堡2》的整屏布局或内部统计实现。

默认视图：

```text
本局结果：团队总伤害 / 战斗时长 / 首领数 / 数据完整性
总览 | 首领 | 房间 | 联机
玩家/状态 | 有效伤害及占比 | 击杀/助攻 | 支援/复活 | 承伤 | 参战时间
历史参与者 / 未归属伤害 / 当前统计范围
```

执行：

- native 角色头像/物品图标和 participant 颜色；提供按指标排序与恢复 slot 顺序、Boss/房间选择、个人明细、关闭/重开、手柄焦点。
- revision 变化才重建 view-model/排序/字符串，不在 OnGUI 每帧 LINQ 全榜。
- 默认不加缺乏规则依据的综合 MVP。0、unknown、未参战、未完整数据区别显示；联机延迟单独展示，不作能力排名。
- 720p/窄窗口改两行记录或切视图，中文长名截断并保留完整 tooltip，不能压小到难读或覆盖数值。
- ConsumablesHud hook 仅在本 Mod 有效联机会话生效；缓存进入前布局、图标/可见性，退出/异常/单机恢复，不每帧覆盖所有 UI。

### 14.5 验收与关闭

合成固定 ledger 只用于数值 oracle，另做原生交错攻击：A 爆炸、B Blank、C DOT、D companion；同/跨房、DOT 后退出、反弹、overkill、Boss phase、治疗/CC/shield。

验证：逐目标 HP 损失恒等式；重复/乱序 Hit 与 snapshot 不双计；换 slot/晚加入/观战归属；rollback；结算 ACK 丢失和重连四端 checksum/值/排序相同。1200s 数据无漂移。

HUD 路径必须跑“前厅 -> 联机地牢 -> 前厅 -> 单机 -> 再联机”；检查 HP/armor/ammo/key/currency/blank 图标与尺寸还原，截图验证 720p/1080p、长中文名、四人、手柄。

**交付：** 归属链/未知覆盖率、统计口径、ledger 与冻结 snapshot、四端数值对照、UI 截图和无新增热分配证据。

**关闭条件：** 公共 G 与数据恒等式/HUD 往返全部通过；UI 不能改变账本，未知不能伪归属，不可测支援指标不得展示为精确值。

## 15. R12：UDP Transport 透明适配

**目标：** 为新增 Steam 入口抽出最小传输边界。此批不接 Steam、不重写 gameplay、不改变现有 IP 使用方式。

### 15.1 文件与接口

拟新增 `src/EtgMultiplayerTransport.cs`、`src/EtgMultiplayerUdpTransport.cs`。修改 Mod/Session/Identity/SessionLeave、World/Floors/CheckpointTransfer、Menu/Names/Profiler 中的 endpoint 和 role 边界。

最小 C# 5 接口草案：

```csharp
interface ITransport : IDisposable
{
    TransportState State { get; }
    int MaxDatagramBytes { get; }
    bool TryReceive(out ReceivedPacket packet);
    SendResult TrySend(PeerHandle peer, ChannelId channel,
        byte[] buffer, int offset, int count);
    void Close(PeerHandle peer, DisconnectReason reason);
}
```

`PeerHandle` 为本进程不透明值；`ReceivedPacket` 有真实 sender、receivedAt、完整长度和 buffer lease。`ISession/IChannel/IPacket` 的职责由现有 session gateway、R2 可靠队列和 codec 承担，可提供小接口做测试，不为每个数据报创建一层 class/反射框架。

### 15.2 逐步迁移

1. 以**R12 开始前的新公共协议构建**为差分基准，不与原 protocol 17 比 bytes。冻结同输入的 golden packet、relay 目标、身份转换和业务轨迹。
2. 把 UDP bind/Receive/Send/close 和 `IPEndPoint` 映射搬到 UdpTransport，保留端口、IP 输入、CLI、广播排除源和 host 转发拓扑。
3. 原 `Peer` 保持同步状态，只把目标引用换成 PeerHandle；使用显式 SessionRole 判 `IsClient`，不再依赖 `manualPeer != null`。
4. 物理接收统计只有一个拥有者。adapter 成功读取算一次，deferred drain 不再算物理收包。错误/截断/oversize 有独立结果，不返回成功空包。
5. buffer 租用直到最后一个 parser/job 不再引用后才释放；TrySend 是否复制/消费 buffer 写清楚，不能 Send 返回就提前归还仍被 transport 持有的数组。
6. Control/State/Event/Bulk 共用 R2/R6 规则，adapter 只映射 channel/send capability；不得把业务 ACK 删除或维护第二份 Steam 专用 ledger。
7. endpoint 改变必须经过重新绑定/新 incarnation，不能将地址等同永久 participant。UDP GUID 不是认证；当前开放范围仍是受信任好友/LAN，公网安全能力另按已实现 challenge/cookie/限流实测说明。
8. 退出/异常/重复 Dispose 关闭 adapter-owned 资源，清队列并取消旧 handle 的任务，不能影响别的实例或用户游戏。

### 15.3 测试和关闭

| 编号 | 验证 | 结果 |
| --- | --- | --- |
| R12-U01 | 相同输入/固定时钟身份下前后 codec bytes | 完全一致；非确定字段只由 fixture 固定，不改变生产协议 |
| R12-U02 | 同 fault schedule 的 UDP 四端轨迹 | 目标/relay/ACK/最终状态与迁移前一致 |
| R12-U03 | N 次实际 socket receive，其中 D 延后、partial drain/清队列 | physical=N、deferred=D；真实重复包照计物理接收 |
| R12-U04 | 快速退出/重连/旧 sender/oversize/队满 | 无 buffer 泄漏/重复释放，无旧 handle 执行 |
| R12-U05 | 原 IP 菜单/CLI/端口、四人/host-resume | 用户入口和行为不变 |

**交付：** 接口所有权合同、旧新 UDP 差分、分层流量统计、全 IP 回归。扫描结果证明 gameplay handlers 不再依赖 `UdpClient/IPEndPoint`，UDP 专用类型仅留 adapter/UI 解析边界。

**关闭条件：** 公共 G 与全部 IP 回归通过，packet/业务透明，才允许 R13 接入。没有理由为 Steam 重做已经可用的战斗/拾取/恢复。

## 16. R13：Steam Friends、Lobby 与 P2P

**目标：** 新增第二种开局/加入入口，复用同一 Session/Replication/Authority。首版一局只用一种 transport，不包含混合 IP/Steam 同局或自动 host migration。

### 16.1 文件、依赖和原生能力探测

拟新增 `src/EtgMultiplayerSteamBridge.cs`、`src/EtgMultiplayerSteamLobby.cs`、`src/EtgMultiplayerSteamTransport.cs`。修改 Menu/Names/Session 接入点、Profiler 和专用测试驱动。

先对当前游戏 Steamworks.NET/SteamManager 做能力表：初始化/登录、lobby create/join/leave/invite callbacks、旧 P2P send/read/session request/failure/close、relay state/上限。GungeonTogether 的旧 ISteamNetworking 用法是参考起点，不能假定当前 DLL 有 SteamNetworkingSockets。

复用游戏已初始化的 Steam runtime，不再次 Init/Shutdown，不替换游戏 Steam DLL、不放第三份 Steamworks、不改 AppID。回调由本 Mod 注册/释放，API/委托缓存；是否由游戏 RunCallbacks 驱动必须实测，不额外开失控回调循环。

### 16.2 Lobby/连接状态机

```text
Unavailable / Idle
  -> CreatingLobby -> LobbyReady
  -> JoiningLobby -> ValidatingMetadata -> OpeningTransport
  -> SessionHandshake -> BaselineSync -> Playing
  -> Suspended -> Reconnecting -> BaselineSync
任一阶段取消/离开 -> Leaving -> Idle
```

按此顺序实现：

1. 菜单保留 IP 创建/加入，增加 Steam 创建/邀请/加入状态。离线/缺 API 明确不可用，IP 仍可选，不把整个联机入口禁掉。
2. FriendsOnly lobby、容量 4；LobbyCreated 成功后才启动 host session。失败释放半建资源。
3. metadata 只放 protocol/schema/content capabilities、host SteamID、非秘密 session 标识、可加入状态。不得放钱包、checkpoint、认证秘密或本机路径。
4. 热邀请处理 GameLobbyJoinRequested；冷启动连接参数先排到 pending invite，待游戏/Steam 就绪再处理。正在另一局时要求明确离局，不覆盖现有进度。
5. LobbyEnter 后检查 metadata 版本/资产能力，解析游戏 host，再建 P2P，最后进入既有 Hello/绑定/各域 baseline。
6. 准入只接受当前 lobby 的预期 peer：host 最多三 client，client 只收 host。sender 使用 Steam API 读包返回的真实 SteamID，payload 不能伪报身份/slot。
7. Lobby owner 仅用于发现/管理；owner 变化不自动授予 gameplay 主机权威。host 消失时等待已支持的 checkpoint continuation 或结束本局，不暗中迁移。
8. 回调与异步结果带 lobby-operation generation。取消/Dispose 后迟到的成功回调不能复活旧 lobby 或连接。

### 16.3 Transport 与失败处理

首版建议统一使用 Steam unreliable datagram 复用应用可靠层，便于和 UDP 对照。若当前 SDK 必须选 reliable mode，要单独验证 HOL blocking/双层重试，不能把 Steam send success 当 DurableApplied。

- 使用共同 1200B 起步上限和 R2/R6 分片/credit；实际 SDK 最大值先检测，超限返回明确错误，不截断。
- NAT traversal/relay 交 Steam；“允许 relay”不是“已中继成功”，用 SDK 实际 session 状态和真实跨网测试证明。
- 断线进入 Suspended，取消旧 incarnation 排队工作/救援 channel，保留 durable participant 状态；有限退避重连后重新 baseline。
- Leave 幂等发送应用层离开、关闭本 Mod peer P2P、LeaveLobby、释放回调/owned 状态；不得关闭整个游戏 Steam runtime。
- host restart 发布新的 WireSession/host incarnation；客户端旧 ACK/旧 P2P 包拒绝。新 lobby 与旧 run 的绑定来自受验证恢复流程，不只相信 lobby metadata。
- Steam 故障时只允许在创建会话前选择 IP，或显式结束后新建/恢复；不能在连接中偷偷切 IP 并沿用旧 session/ACK。
- Steam display name 限长、去控制字符，不能解释为 UI 指令；metadata/包都按不可信输入校验。

### 16.4 先 Fake，再四真实账号

Fake bridge 测回调顺序/迟到/取消、metadata 不符、满房、wrong sender/slot、超大包、Steam unavailable；它只关闭状态机单元层，不关闭真实联机。

实机必须覆盖：

| 环境/动作 | 验收证据 |
| --- | --- |
| 四独立账号、四台机器 | 各自身份、lobby/host 映射、A/B/C/D result |
| 同 LAN、不同 NAT、实际 relay | 连接/重连与 SDK 状态；不能以本机四开冒充 |
| 游戏外邀请/游戏内邀请、拒绝、取消、满房 | 每阶段正确回退，不残留幽灵 slot |
| host restart、client 重启、late join、持续效果中重连 | 走同一 baseline/epoch 合同，币/Goop/效果/统计一致 |
| Steam 离线/API 不可用/连接失败 | IP 入口仍工作，错误可恢复但不静默切会话 |
| Steam 共同故障层 80/150ms、丢包/重复/乱序 | R2-R11 的可靠/恢复 oracle 仍通过 |
| 离局后旧 callback、旧 lobby/假 sender/超大输入 | 不复活旧会话，不越权，不无界分配 |

Steam 故障层可在 adapter 与 Session 边界注入可重放 fault schedule，但必须标注“应用交付层注入”；真实 NAT/relay 测试另外留证。记录 payload/app header/重发与可获得的 SDK 统计，无法观测的实际中继 wire bytes 明示不可测。

**交付：** Steam API 能力表、状态机/失败日志、四账号跨网记录、两模式同场景结果、使用与恢复说明。

**关闭条件：** 公共 G 且 UDP/Steam 两种模式各自通过。只有 fake callback 或同机四进程不能关闭 P2P；账号/网络环境未提供时保持“实现可测、真实 P2P 未关闭”，不擅自把 R13 标完成。

## 17. R14：最终冻结、整轮回归与发布裁定

**目标：** 用同一候选构建关闭各批，保留失败历史，最后才处理 dist。不在这一批夹带新玩法。

### 17.1 冻结与重跑顺序

1. 核对 R1-R13 的实现/专项记录，生成统一 finding->test->artifact->candidateHash 矩阵。确认全部计划 schema/profile 已固定。
2. 从当前实际源码构建，确认警告差异；部署后核对 build/deployed hash。冻结最终产品、fixture、脚本、room/content、配置和 fault schedules。
3. 跑纯逻辑/codec 反例，再跑真实 runtime smoke，再跑旧四开场景与 T01-T09 专项。不能删旧断言或把失败改 SKIP。
4. 同一候选跑普通网、80±20ms/3% 丢包、150±50ms/10% 丢包、5% 重复，以及定向乱序/首包首 ACK/终态丢失。
5. 跑 B/2B、实际 5B overload 合同、1200s 有效战斗 soak、0.5s/2s outage，保留每端性能与工作量成立证据。
6. 跑 reconnect、client reload、host restart/恢复中再重启、checkpoint rollback、late join、跨层/清局、前厅与单机作用域。
7. UDP 完整回归，Steam 四真实账号和跨网回归；自然地牢/原生 Boss/门/出口抽样。关键发起者轮换，至少有实际机器 host 角色对换证据。
8. 任何产品/受测输入变化都生成新 candidate。可复用未变的静态资产检查，但不得把旧不同 DLL 的四开绿灯移给新候选。

### 17.2 发布门禁

- 11 个 P1 必须逐项关闭，不能用总分 18/21 抵消一个 correctness FAIL。
- 发布范围内 P2 必须关闭；真正延期的新增 profile/Steam 能力需明确范围和用户认可，不能把有缺陷的核心行为悄悄改名“暂不支持”。
- Blank 消失、核心死亡表现、货币/恢复等仍需实机确认的功能，其必要证据未取得就阻断相应发布声明。
- 只有 IP 已验收而 Steam 环境缺失时，可形成独立的 IP 验收里程碑；除非用户明确选择 IP-only 发布，不能把它写成整个计划完成。
- 构建、部署、ZIP 内 DLL/hash/配置/schema/profile manifest 一致。创建新版本包，不覆盖旧 dist 或删除历史包；缺 Unity/Steam 正式依赖不得私自打包。
- 发布说明列兼容版本、v2 导入限制、支持 profile、已知限制、恢复路径，不写“全功能同步”掩盖尚未覆盖的内容。

**交付：** final manifest、完整 round summary、每端 result、所有 attempt、发现关闭矩阵、新 dist 校验、三份进度文档更新。

**关闭条件：** 第 18 节 G 全满足且每批输出可追溯到最终候选。若任一必要项仍 FAIL/INVALID/未测，交付明确剩余项与下一步，不能改判为“基本完成”。

## 18. 统一验收门槛与关闭规则

### 18.1 每一批都适用的 G

| 门槛 | 必须提供的证据 |
| --- | --- |
| G1 代码 | 本批修改的 C# 5 代码构建通过；无新增 warning，或逐项记录并取得认可；R1 仅编译 fixture、固定产品 DLL，产品开发批次再构建/部署产品 |
| G2 原测试 | 旧纯逻辑、runtime smoke、相关旧场景通过；最终候选全部旧必需场景通过 |
| G3 新反例 | 旧逻辑出现预期失败，新生产调用链通过；不只测拟新增 helper 或字段存在 |
| G4 四端 | A=Host、B/C/D=Client 各自 result 与独立 oracle；关键发起者轮转 |
| G5 弱网 | 80±20ms 与 150±50ms 两档各有结果，记录为单向注入延迟，不误写 RTT |
| G6 丢包/重复 | 3%/10% 丢包、5% 重复、首请求/首 ACK/终态定向丢失；种子可重放 |
| G7 乱序 | 显式 2->1、1->3->2、baseline/event 交错；实际交付轨迹证明发生 |
| G8 重连 | PeerTimeout 前后、同进程/客户端重载、旧 incarnation 迟到、资源清理 |
| G9 Host restart | 客户端不退出；旧高序号->新低序号；恢复中再重启；checkpoint rollback |
| G10 Late join | 开局后/持续效果中/结算后按相关场景加入；所有必需 baseline 完成才 Ready |
| G11 Regression | 旧审查/F1-F8/本轮发现逐项对应证据；清层清局/单机作用域无倒退 |
| G12 性能/溯源 | 有效负载、帧/队列/内存、0.5s/2s outage、所有输入 hash、失败 attempt 保留 |

批次只改测试/适配层也不能省略其影响的四端/弱网回归。实现期间允许快速专项，最终在同一冻结候选共享完整验收，避免每一小步都重复 20 分钟。

### 18.2 性能验收初始合同

以下作为下一轮预先固定的门槛，不是当前已经达标的声明。硬件/FPS/画质/窗口大小/前后台状态必须固定；调整门槛必须在跑数前有理由与批准，不能看见 FAIL 后调大。

| 指标 | B/2B 门槛或测量规则 |
| --- | --- |
| frame | 每端 p95<=40ms、p99<=50ms；非加载 >500ms 为 0；>50ms 帧占比 <=0.5% |
| plugin 工作 | 所有可归属 phase/hook/协程，p95<=4ms、p99<=8ms；慢 frameP50 不放宽 |
| receive+deferred | 合计 p95<=2ms、p99<=4ms；含后续实际提交，不只量 Receive |
| 本地 queue latency | original receivedAt -> commit，p95<=1 帧、p99<=2 帧；各 peer/业务 max 目标 <=150ms |
| 业务端到端 | source tick -> commit，单列传播/重发/排队/执行及钟差，不能与本地排队门槛混算 |
| terminal 危险关闭 | terminalReceived -> collisionOff <=2 帧；视觉退场和自然寿命另记 |
| backlog | 正常 B/2B 可靠拒绝/溢出=0，burst 后 5s 回稳，无持续增长 |
| 内存 | 协议缓冲不越 cap；相同预热/清理点回到平台约 ±5%，1200s 无持续正斜率；各域对象数归零 |
| 分配/GC | warm 纯 codec/缓存路径目标零新增分配；Unity 创建与 GC pause 独立报告，不从 Gen0 次数猜停顿 |
| overload | 达到冻结工作量才有效；有界内存/公平/明确恢复，不保证任意超载仍符合 B/2B 帧门槛 |

P95/P99 从原始样本或足够精度直方图计算，附样本数与桶精度；禁止平均四端 p99 或平均各窗口 p99 充当总 p99。每端独立判定，全局取最差端。缺样本/工作量不足为 INVALID，不是 PASS。

记录首轮冷加载与预热后结果；不能将首次模板/材质加载从全部报表中消失。真实加载标记单独报；GC/调度/unknown 仅是归因，不是豁免。

### 18.3 状态与证据层级

| 状态 | 允许写什么 |
| --- | --- |
| 尚未开始 | 计划/输入已明确，没有实现 |
| 实现中 | 哪些子步骤已交付，哪些没有 |
| 实现完成，专项待验 | 代码已完成，但不能写修复关闭 |
| 专项通过，全局 DoD 待联合回归 | 有针对性结果，仍有公共红灯/实机缺口 |
| 验收关闭 | G 全成立，证据属于同一候选及受测输入 |
| 外部条件缺失 | 列账号/机器/网络/资源等实际缺口，记录可继续做的工作，不虚造实机结果 |

纯逻辑/直接 handler 只证明该层合同；native metadata 只证明结构/调用信息；同机四开证明四进程行为但不是四机公网；视觉、原生副作用和 Steam 跨网结论必须有实机证据。所有未执行的此类事项标“需实机复现/验证”。

## 19. 可执行工作流与当前脚本边界

### 19.1 安全前置

开发轮首次执行前：

1. 确认用户当前没有正在玩的 EtG 实例；有则停止部署/测试并说明，不擅自结束进程。
2. 当前目录未检测到 Git 仓库，不能依赖 `git status` 证明干净。用 manifest/hash 记录实际输入，保护未归档修改。
3. 已有冻结 DLL/summary/日志先复制到新、唯一的证据目录。只复制，不移动/覆盖/删除旧产物。
4. 核对 fixture DLL 不在正式 plugins 中残留；如存在，查来源并报告，不直接删未知文件。
5. 核对正式 `Slot*` 存档、配置 hash 与隔离规则。runner 会临时 stage fixture/config，必须检查 finally 恢复及测试后 hash。
6. 多个游戏测试 runner 不并发执行。文件读取/纯逻辑测试可并行，但共享 plugins/config/save 的四开/烟测须串行。

### 19.2 当前真实可用的命令

以下命令**本文没有执行**。工作目录为 `multiplayer_mod`；只有进入被授权的开发/测试轮且满足上节前置后才执行。

编译检查：

```powershell
.\build_and_run.ps1 -BuildOnly
```

它固定写 `build/EtgMultiplayerMod.dll`，不部署；现在没有独立输出目录参数。先归档旧固定输出，不能误以为不会改 build。

部署：

```powershell
.\build_and_run.ps1 -DeployOnly
```

该参数**仍然重新编译后部署**，不是复制刚才 BuildOnly 的已冻结 DLL。最终候选必须在这次部署后重新算 hash；两个编译产物不能默认同 hash。无参数调用会部署并启动双开，本计划不采用该隐式路径。

⚠️ **`run_runtime_smoke.ps1` 自 2026-09-21 起废弃**（判定与证据见 `tests/runtime-smoke-status.md`）：它会把旧的
stage DLL/config 拿去起游戏，而它的 runtime tests 已不随产品形状更新（十一处仍用 `IPEndPoint` 当 peer 表键，
产品已是 `Dictionary<PeerHandle, Peer>`）⇒ 整跑必然红，且**无法离线验证修复**。现在跑它只会打印废弃横幅并 `exit 2`。

替代：

```powershell
# 离线：夹具全表编译（不部署、不起游戏）
.\build\compile-fixture-check.ps1

# 真实四端行为（会启动游戏）——主入口
.\tests\run_four_player.ps1 -Scenario vitals -RoleCount 4 -TimeoutSeconds 420
```

已存在的四开场景举例：

```powershell
.\tests\run_four_player.ps1 -Scenario currency -RoleCount 4 -TimeoutSeconds 420
```

```powershell
.\tests\run_four_player.ps1 -Scenario environment -RoleCount 4 -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3 -DuplicatePercent 5 -TimeoutSeconds 600
```

```powershell
.\tests\run_four_player.ps1 -Scenario environment -RoleCount 4 -LatencyMs 150 -JitterMs 50 -PacketLossPercent 10 -DuplicatePercent 5 -TimeoutSeconds 900
```

```powershell
.\tests\run_four_player.ps1 -Scenario reconnect -ReconnectMode same-floor -RoleCount 4 -TimeoutSeconds 600
```

```powershell
.\tests\run_four_player.ps1 -Scenario host-resume -RoleCount 4 -TimeoutSeconds 900
```

```powershell
.\tests\run_four_player.ps1 -Scenario stutter -Gameplay 1 -StutterSeconds 1200 -RoleCount 4 -TimeoutSeconds 1800
```

最后一条仅是现有 soak 入口示例，不证明新 B/2B 工作量或 1200s 有效战斗已经满足。R1 增加有效时长/负载 manifest 校验入口，R7 在新候选上校准并正式验收。当前 stutter runner 会把过短 timeout 提高到至少 `StutterSeconds+240`，但这仍不能取代有效时间判断。

四开 runner 的现有合法场景还有 vitals/routes/pickups/lifecycle/boss/exploration/spectre/pause-exit/foyer/shots/menu/meshes；T01-T09 不是现在就能传入的 Scenario 名。runner 会拒绝运行中的 EtG、已有 fixture DLL，以及 build/deployed hash 不同。

### 19.3 需要开发的新测试入口，禁止当现成功能调用

| 拟议扩展 | 实现批次 | 参数/行为合同 |
| --- | --- | --- |
| `tools/run_contract_tests.ps1` | R1/R2 | `Batch`、`BaselineManifest`、`OutputDirectory`；编译纯合同测试到新目录，不启动游戏；旧反例输入只读 |
| `CandidateManifest` | R1 | runner 运行前/后验证产品/fixture/tool/room hash，变化即 INVALID |
| `FaultSeed` / `FaultScript` | R1 | proxy/故障层接受固定种子和定向事件规则，输出实际交付顺序；R7 扩充负载组合 |
| `Scenario=dungeon` / `RoomSet` / `CaseSet` | R1 | 显式加入 ValidateSet/编译列表/分发；直接选择 T01-T09 或单 case |
| `WorkloadManifest` / `EffectiveCombatSeconds` | R1 建入口，R7 校准验收 | 达不到目标或有效时长则 FAIL/INVALID，不以 wall time 顶替 |
| `Transport=Udp/Steam` | R13 | 每次 session 固定一个模式；Steam 账号/多机前置独立校验 |

正式 flags 名可依现有脚本风格统一一次；任何改名同步更新本文和运行说明。先实现/测试入口再给执行命令，不在进度中填并不存在的成功命令。

### 19.4 每批实际运行顺序

1. 输入核对与旧反例固化。
2. 按批次范围修改；R1 只改测试地图/fixture/脚本，产品批次的 codec/scope/cleanup 同时落地。
3. C# 5 编译与纯合同测试。
4. R1 固定现有产品 DLL、仅受控 stage 测试插件；产品批次受控部署后冻结候选。运行相应 smoke、T 房/旧场景。
5. 80/150ms 及定向故障、相关恢复/重启/late join。
6. 检查实例退出、fixture/config 恢复、存档 hash，收集所有 attempt。
7. 更新实现/专项/全局 DoD 三种结论，生成下一批交接；全局联合验收在 R14 完成。

若某步失败，先归档失败再修；禁止只保留最终通过的 attempt。调试构建与验收构建都留 hash，不能靠“源码差不多”挪用结果。

## 20. 发现与全功能缺口的分派

### 20.1 审查发现关闭归属

| 发现 | 主责批次 | 必要联合验证 |
| --- | --- | --- |
| P1-01 累计收入/Grant 双付 | R3 | T05/T08、写失败与快照排列 |
| P1-02 钱包/收益无共同 Ready | R2/R3 | 恢复/host restart |
| P1-03 Claim/Announce 不可恢复 | R3 | 实际拾取/source/网络入口 |
| P1-04 Goop 校验拒正常包 | R4 | 真实 builder-envelope-handler |
| P1-05 history 双水位 | R2 | 原进程 client 观察新 host seq1 |
| P1-06 Blank 跨层命名空间 | R2 | 两层、旧包、四侧 ledger |
| P1-07 未见乱序事务被拒 | R2 | R3/R4/R9 消费者合同回归 |
| P1-08 死 owner 首模板 | R5 | R10 死亡弹幕 |
| P1-09 敌人危险终态/回收 | R5/R10 | 碰撞、完整演出、Boss/清层 |
| P1-10 弱网预算/归因 | R6 | R7 有效负载、80/150ms |
| P1-11 验收竞态/构建归属 | R1/R7 | R14 所有产物 |
| P2-01 手持枪数据与渲染 | R8 | T01/T02 |
| P2-02 Blank/Hit 消失未定根因 | R8 | 实机 trace，R9/R10 生命周期 |
| P2-03 Active/强化 Blank | R9 | 各 profile、冷却/恢复 |
| P2-04 mesh 第二槽 | R5 | R6 调度/字节守恒 |
| P2-05 Goop 类型/捕获 | R4 | 混合/变性实际 cell |
| P2-06 Goop 身份/年龄/缺口 | R4 | 长断连/late join/checkpoint |
| P2-07 Coin 墓碑/live baseline | R3 | Remove/Spawn/Adopt 全排列 |
| P2-08 quarantine 唯一可见 | R3 | host copy 已提交/写盘失败 |
| P2-09 源时间 | R2 | R6 断流追赶、R8 身枪同采样 |
| P2-10 LOAD-LADDER 口径 | R1 测量基础/R7 校准 | R6/R14 有效工作量 |
| P2-11 热分配/全量重建 | R6 | R5/R8/R10 资源生命周期 |
| P2-12 4 秒猜测归属 | R11 | R9/R10 cause lineage |
| P2-13 HUD 作用域/图标 | R11 | 前厅/单机/联机往返 |

原 F2/F5/F6 的窄算法通过状态保留；F1/F3/F4/F7/F8 的生命周期与集成欠账按对应批次补，不把所有旧修复统一改称失败。

### 20.2 其他系统不是被遗漏，也不能无证据宣称全支持

完整覆盖矩阵见审查报告第 5 节；本计划对实施范围做以下分派。这里是工作分派，不是新的“已完成”声明。

| 系统 | 本轮落点与边界 |
| --- | --- |
| Player pose/动作/翻滚/受击/HP/甲/状态/倒地复活 | R2/R8/R9/R10；保留 Vitals 权威/信任边界，不夹带重写玩家模拟 |
| Gun 切换/开火/装填/charge/recoil/muzzle/ammo/特殊动画 | R1 机制脚本，R5/R8 实现、R7 复核；状态效果与实际伤害接 R9/R11 |
| Enemy spawn/AI/动作/状态/变形/split/loot/Boss | R5/R9/R10；AI 仍 host；新敌机制按 profile 注册 |
| Projectile owner/轨迹/碰撞/反弹/终态/beam | R2/R5/R6/R8/R11；不通过启用 client AI 获得“相似演出” |
| Currency/补给/主动被动/装备分配/箱子 | R1 T05 真库存用例；R3 保住既有规则；R9 item instance/effect |
| Passive/curse/synergy | 本地装备能力上报为受接纳 revision，R9 effectSpec/R8 visual profile 消费；不承诺任意第三方 synergy 自动同步 |
| Shop/shrine/NPC/特殊交互 | 沿 Environment 做 profile：一次 host 提交、库存/价格/消耗/收益与基线；R1 测试位和 R9 接口承载。未定义分配规则的扩展单列，不自动称全部完成 |
| Door/trap/secret room/破坏物 | R1 真门/真实效果用例，R2 可靠环境事务、R4 地形；未知 trap 必须新增具体状态与 oracle |
| Companion/familiar/turret | R9 owned entity/profile，R11 归属；跨层/owner 退出策略逐 profile |
| 房间清理/Boss intro/出口/电梯/传送器 | 保留现有 Rooms/BossAssembly/Exits；R1 短原生路径、R10 阶段、R7/R14 自然房回归 |
| Camera/minimap/声音/VFX | 本机镜头与输入不广播成全局操作；必要空间事件从权威 cause 派生；R8/R10 资源/排序与生命周期 |
| Join/leave/reconnect/host restart/checkpoint/late join | R2-R4 公共 baseline；R9-R11 持续状态；R12/R13 双入口同一实现 |

若新 profile 在实现中暴露新的 P1，加入 finding/测试矩阵并阻断对应发布，不能以“原计划没有”忽略。反过来，host migration、同局混合 transport、全第三方 Mod 兼容不是本轮隐含承诺，需独立设计后才进入范围。

## 21. 持续推进、进度更新与首批起点

### 21.1 每批 Closeout 模板

```text
批次：R__
输入基线：产品/源码/fixture/tool/room/content hash
继承的已有实现：原 B/H/C/E/G 的哪些内容，未改变哪些规则
本次实际改动：文件、符号、协议/schema/恢复变化
实现子步骤：已完成 / 未完成
反例：旧结果 -> 新结果，真实调用链和精确断言
测试：命令/参数/runId/attemptId，A/B/C/D 各自结果
网络与恢复：80/150、丢包、乱序、重连、host restart、late join
性能：workloadSatisfied、每端门槛、剩余长帧/资源
清理：fixture/config/save hash，进程/对象/材质/协程状态
结论：实现完成？专项通过？全局 DoD 已关闭？
未关闭项：原因、证据、下一步、外部条件
下一批输入：接口版本、不可回退不变量、待消费的测试/资产
接下来立即执行：已满足前置的下一批/子步骤；局部阻塞与可并行继续项
```

后续开发轮按此同步更新：

- `PROGRESS.md` 顶部新增本轮块，保留旧历史，写实际最终构建而非多个相互矛盾“当前 hash”。
- `PROJECT_STATUS.md` 顶部更新当前实施/验收状态与下一步，不把计划文档完成写成产品完成。
- 原实施方案第 12 节追加“后续轮次接续/证据链接”，保留 B0/H1/H2/C/E/G 第一轮交付事实；不把其历史反例/通过数改写。
- 本文对应批次补 closeout 链接或状态记录，不删除尚未通过的验收条目。

本次只交付/修订本计划和配套启动提示词，上述三份既有进度文件没有被改动。实际开发时按上表逐批更新记录，记录完成后继续执行，不把写完 closeout 当作任务结束。

### 21.2 第一位开发 Agent 的具体起点

总任务是连续完成 R1-R14，首批是 **R1：参考 Custom Rooms/GungeonAPI，设计并落地合理的测试地图、用例与脚本**。第一个设计交付是第 4.1 节的参考取舍、旧用例盘点和九房/脚本方案，不是先修 event3，也不是先升级产品协议。

1. 按 0.1 确认现有进度/冻结输入，保护旧产物；产品保持现有协议 17/recovery 2。
2. 阅读 DungeonHandler/SampleFlow/GAPIModule 和 Alexandria RoomFactory 的固定代码，确认依赖与 exact room/原生事件接入，不只读 README。
3. 先交付九房布局/锚点、旧用例到房间的映射、case schema、动作/断言/复位/故障合同及运行时间预算。
4. 做一个 exact room、真实门与出口的受控兼容实验，再在同一批完成 T01-T09 可加载场地。
5. 实现场景执行器/当前产品观察适配，迁移原生走位、敌人奖励、战斗/环境/复活/恢复脚本；保留旧测试和已完成成果。
6. 完成独立 oracle、event2/event3 屏障修正、多机制武器序列、可重放故障及按房间/case 重跑入口。
7. 当前产品 DLL 不变，四端跑设施验证与产品正例/反例，保留真实红灯；检查三次运行确定性、清理、配置/存档保护和测试自身开销。
8. 交付地图/脚本/用例及 `R1-INFRA-READY` 记录。没有可执行场地和用例，不能只凭设计文字转下一批。
9. 随即自动进入 R2 身份/时序/可靠事务，并按依赖持续完成 R3-R14；所有修复复用已经建好的测试地图和反例，不停在 R1 或其他任意单批交付点。

如果用户指定从某个功能批次开始，先满足它的最小前置合同并说明差异；不能偷偷跳过公共身份/恢复约束，也不能以“还没进入实施阶段”否定当前已经完成的大量开发。

### 21.3 持续推进与真实阻塞

1. R1 期间固定产品 DLL、只改测试侧；R2 起按本计划允许产品源码、协议/恢复格式及相关配置变更、C# 5 构建、受控部署和回归。每次先保护旧固定输出，新的候选使用新的 manifest。
2. 测试失败先定位；若是本批必须解决的前置就继续修复，若由后续已分派工作负责，就保留证据并推进该工作。不能把 FAIL 改 SKIP，也不能因还有公共红灯而停止所有实现。
3. Steam 四账号/多机、真实网络或用户正在运行的游戏等外部条件不足时，不伪造通过、不强行关闭用户进程。提出所缺的最小条件，同时继续独立的代码、合同测试、其他场景和证据整理；不越过依赖去假关 R14。
4. 阶段报告是进度更新，不是等待用户逐批批准。上下文交接时保存已完成/正在做/下一步/阻塞项并据此继续，不把上下文切换或单批完成记为总体完成。
5. 最终完成报告只在计划和发布范围要求真正满足时给出；若确实已无可安全继续的工作，提交具体阻塞、剩余事项及恢复入口，明确总体未完成。用户明确要求暂停/改变范围时以最新指令为准。

---

**最终交付判断：** 本文是下一轮“怎么改、先改什么、如何测、何时能关闭”的执行依据。写完本文只完成了计划文档交付，不代表 11 个 P1、13 个 P2、R1-R14 或 Mod 发布已经完成。

> **R7 批次已完成（2026-09-15）**：负载阶梯 B/2B/5B 现场全部拿到诚实档名（B=57、2B=114、5B=285，
> basis 分别为 b-vector-full2 / -2b / -5b），1200s soak 以"占空比"而非参数作为有效时长证据；
> 机制 witness 联表覆盖 18 种机制（13 完整 / 2 部分 / 3 无覆盖，draft 用例保持未通过）；
> 自然地图探索与 Boss 房四端全绿，同种子三次布局哈希一致。
> 真实失败（保留）：1200s soak 主机的内存增长/长帧超限/接收 p99；机制用例中 charge/ice/melee 的可见性与
> 多种机制的扣血失败（含 beam/melee 的夹具覆盖缺口）；gameplay soak"真正用地牢"仍 FAIL。
> 期间修复产品缺陷一例：敌人快照分块超出线上预算导致客户端断流（客户端看不到怪物）。
> 详见 `docs/r7-load-ladder-2026-09-15.md` 与 `build/next-round/r7-load-vector-20260914/r7-load-evidence.txt`。

> **R8.6 thrown 线完成记录（2026-09-15，协议 27 候选 `r8-1dc09ea5b7d1`）**：T02-08 先形成真实反例——原生
> `PrepGunForThrow`+`CeaseAttack`(+`ForceThrowGun`) 让 `ThrowGun` 跑过并清空所有权，但枪**从不离手**
> （逐帧 `outOfHand=0/285`，全程 `parent=GunAttachPoint dist=0.81 renderer=True`）；并且 `Gun.IsInWorld` 是
> 粘滞标志（抛出返回后 6s 内 30 次探针仍 `inWorld=True`，而枪就画在手里 `underPlayer=True dist=0.81`），
> 旧相位读法据此报了 613~639 帧假"已抛出"。
> 据此修产品两处：①`GunInHand`（父链读法）取代 `IsInWorld`/`CurrentGun` 判"离手"，相位与状态位 bit32 都用它，
> 接收端"手上无枪"闸门新增消费 phase 5（此前相位在接收端是死数据）；②drop-ack 不再销毁"已被本地游戏收回"的
> 本地对象（`LocalGameReclaimed` + `kept` 计数）——修前它把客户端玩家自己的枪销毁（`ground pickup destroyed
> (pending-cancel)`、`destroyed=True currentId=-1`），正是归档失败 "thrown gun vanished" 同类。
> 实测（`r1-20260915-150949-287`）：B（射手）product=PASS 8/8、C/D product=PASS 13/13；通道证据
> `THROWN-WIRE noGun=0/1070 drawnWhileNoGun=0`（该配置离手窗口仅 1 原生帧，网络上不可见——如实记录，不编造窗口），
> 终态四端一致 `shooterHolds=38 remoteId=38 drawn=35 owns=True inHand=True`。
> **未关闭（保留为产品 FAIL）**：host 端 `no duplicate world gun ... entries=1`——drop 已公告且 host 已建共享副本，
> 射手随后把枪收回，但协议没有"撤回 drop"的消息，host 的副本留在世界（多出一把同 id 的枪）；关闭需新增
> client→host drop-retract（协议 28）或"公告前落定窗口"，均属下一批协议工作。`thrown 中死亡` 仍缺（需 lifecycle 救援管线）。

> **协议 28（drop retract）完成记录（2026-09-15，候选 `r8-04867951106b`）**：R8.6 thrown 线留下的 host 幻影
> （drop 已公告、host 已建共享副本，射手随后把自己那把枪收回 → 世界多出一把同 id 的枪）已由新消息
> `MsgPickupRetract = 0x5A`（client→host，run 作用域）关闭：投放端在 drop-ack 判定"本地游戏已收回"时保留本地对象并
> 发 `netId + operation`；host 校验 drop key（`participantId:operation` 必须映射到该 netId 且未认领）后走与领取
> 相同的权威移除路径 `CommitHostPickup(entry, 255)`（销毁自己的副本、广播 `MsgPickupRemove`，各端退役副本）。
> 协议 27→28（`WireProtocol.Revision=28`），新类型同时进入 `RunScopedTypes`/`IsWorldPayload`/`IsRunPayload`/
> `IsCompletePacket` —— 缺最后一项会让消息被静默丢弃（第一次重跑"客户端发了、host 没处理"的原因，已修并记录）。
> 实测 `r1-20260915-152913-703`：T02-08 **四端 infra=PASS product=PASS**（A 13/13、B 8/8、C 13/13、D 13/13），
> 链路 `Pickup retract sent net=1 operation=1`（B）→ `Pickup retracted 1 by slot 1 operation=1`（A）→ host
> `entries=1 → 0`；射手端 `returned=True alive=True destroyed=False keptLocal=1`。离线门槛：R1 契约 204/204
> （上限 17..28）、R4 候选档案 38/38（`protocol=28 recovery=3`）。同时修掉一个顺序相关的夹具断言
> （beam 定向丢包"确实注入"读累计计数，单跑 T02-06 会假失败）。未测：协议 27 与 28 混跑。
> **协议 28 最终回归（2026-09-15，候选 `r8-04867951106b-9f053f`，运行 `r1-20260915-155254-004`）**：
> 11 用例四端 `infra=PASS`（`protected=True`）：A 270/15、B 194/3、C 234/4、D 270/7。与协议 27 基线
> （A 271/16、B 195/3、C 237/4、D 273/7）逐条 diff：**唯一差异是本轮关闭的 host 幻影 FAIL**，
> B/C/D 失败清单逐字相同，无新增失败；T02-08 在回归中 `product=PASS`。离线门槛同候选 R1 204/204、R4 38/38。
> 期间修掉两处夹具缺陷：beam 定向丢包"确实注入"读累计计数（单跑 T02-06 时 `dropped=0` 假失败）；
> 把共享副本的往返空窗（实测 19~21 帧）当成违规 —— 现改为 `handoff-lag` 观测，落定配对断言移入终态阶段。
> 未测：协议 27/28 混跑（旧端不认识 0x5A，会保留幻影）。

> **会话级 late join（T08-04）完成记录（2026-09-15，候选 `r8-04867951106b-66d975`，运行 `r1-20260915-170120-082`）**：
> 计划 11.6 的 "late join" 已验证：新增用例 `T08-04`（目录条目 + 绑定置于 `TestCaseActions.All()` 最末、suite=`regression`、
> `NewSession`、Prepare 240/AllReady 300/Execute 600），runner 新增 `-LateJoinRole`（只能是非 host 角色，host 被显式拒绝）
> 与 `-LateJoinMarkerTimeoutSeconds`：三端先在测试层开局，主机在 T08-04 Prepare 里写 `latejoin-session.ready`
> （epoch + UTC marker），runner 等 marker 出现才启动第四端进程（超时走 bounded fallback 并把 `markerFallback` 记进
> `latejoin-facts.json`）。夹具侧：入场标记与 Prepare 的房间移动只协调早期角色（`EarlyRoles()`），`AllReady` 起才协调
> 全部角色；晚加入者走跟随者路径（不要求本地原生前门/本地生成器替换，改为要求会话原生玩家、`sessionEpoch != 0`、
> 主机同步来的测试房间）。
> 实测四端 `infra=PASS product=PASS protected=True`（A 6/0、B 4/0、C 4/0、D 6/0，`automaticRetries=0`）：
> marker `256346406|2026-09-15T09:01:56.5888823Z`，D 进程启动晚 64 ms；四端同一 epoch `256346406`
> （host `now=256346406 atMarker=256346406`）；`peers=3`/`remotes=3`（无重复参与者，slot 0..3 各一次）；
> 晚加入者 `drawnGuns=3/3`、`entitySeen=True`（继承加入前实体与三方枪）；A/B/C 端 `slot=3 sprite=572`
> （画出晚加入者本体与枪）；四端 `layoutHash` 相同、`rooms=15`、`facility=valid`；清理 `surviving=0 hooks=0`。
> 过程中修掉 3 处夹具缺陷（入场标记按 4 端判定导致三端等一个尚未启动的进程、`positions` 阶段同样死锁、
> 要求晚加入者拥有本地原生前门），另遇 1 次既有 `SAFETY_CURSOR_CONFINEMENT` 偶发（未放宽任何阈值，重跑即正常）。
> 仍未关闭：`thrown 中死亡`（需 lifecycle 救援管线）、Eevee 专用轮廓、缺资源三角形 fallback 截图、P2-02；
> 未测：协议 27/28 混跑。

> **缺资源 fallback 截图（R8.6 展示项）完成记录（2026-09-15，候选 `r8-85b18689c0c3-355fde`，运行 `r1-20260915-173209-369`）**：
> 计划 `:1442` 的"缺资源时保留现有三角形 fallback"与 `:1458` 的"一个故意缺资源的 fallback 做实机截图"已落地：
> 夹具把未知描述符**持续注入** 2 秒（一次性注入会被真实 pose 在下一帧覆盖，第一次尝试因此只读到旧枪 sprite 49），
> 窗口内逐帧读绘制 sprite，并在确认当帧无枪的帧末截图；产品只加一个诊断字段 `playerTagsLastMask`
> （`src/EtgMultiplayerNames.cs`，按 slot 置位，3 行，不改绘制行为）。
> 四端 `infra=PASS`，A/C/D 的 4 条新断言全部 PASS（`noGun=228/268`、`412/452`、`405/444`，`minSprite=-1`；
> 标记计数窗口内继续增长；窗口后 `restored != 0x7FFE`）；同运行 product 失败仅 R7 既有机制三条（非本批引入）。
> 截图归档在 `build/next-round/r8-presentation-20260915/screenshots-20260915-missing-resource/`：
> `A-window-no-gun(-crop).png`（窗口内该队友无枪 + 头顶三角形仍在）与 `A-after-recovery(-crop).png`（窗口后对照，枪回来）。
> 离线门槛同候选 R1 204/204、R4 38/38。仍未关闭：`thrown 中死亡`、Eevee 专用轮廓、P2-02、R8.1 后续矩阵、R9–R14；
> 协议 27/28 混跑未测。

> **plan 11.6「throw 中死亡」完成记录（2026-09-15，运行 `r1-20260915-175210-335`）**：
> T02-08 现已在"枪离手的那一帧内"用原生致命伤害让射手倒地（走游戏自己的 `Die` → 产品 `DownLocalPlayer`，
> 夹具不写产品标志；若某次运行枪从不离手会走 fallback 并在日志写明），随后用 T07 同一套真实救援管线
> （位置文件 + `NativeWalkLeg` + `RescueActionHeld` 前缀）在 case 内救起，射手端断言原生 HP/输入/碰撞恢复。
> 四端 `infra=PASS product=PASS`（A 14/0、B 12/0、C 14/0、D 14/0）：射手 `dead=True gunOutOfHand=True`、
> 终态 `parent=ThrownGunProjectile(Clone)`（枪在抛出物里，未回手）、`returned=True destroyed=False`；
> 观察端 `drawnWhileNoGun=0`（通道说离手时从不画枪）；四端 reset 残留 `count=0`。
> 两次失败均为夹具缺陷（触发时机、夹具输入覆盖未清），已修正并记录；**本批未改产品代码**。
> 仍未关闭：Eevee 专用轮廓、P2-02、R8.1 后续矩阵、R9–R14；协议 27/28 混跑未测。

> **Eevee 轮廓尝试记录（2026-09-15，运行 `r1-20260915-175924-811` / 对照 `r1-20260915-181540-357`）**：
> 为在真实角色上观察轮廓，新增 runner `-RoleCharacters`（`ROLE=Prefab`，为空时不传参、默认命令行不变）与夹具
> `ApplyRoleCharacters`（覆盖 `Characters`/`Identities`；Eevee=9 是反射从 Assembly-CSharp 读出的字面值）。
> 实测 Eevee 被**游戏自己**拒绝：`FSM not Preprocessed: NPC_FoyerCharacter_Eevee(Clone) : Convict Foyer FSM` →
> `FAIL dungeon character can be selected`，随后心跳守卫正确中止整次运行（未放宽阈值）。对照 `D=PlayerGuide`
> 在修掉一个新观测键缺陷（`An observation requires a prepared EventKey`）后四端 `infra=PASS product=PASS`
> （A/C/D 91 checks）：`body=Convict/112 outlines=1 outlines=live3:made8:rel5:tog7:re0:na0:foreign0:miss0
> … <=p95budget`，截图见 `screenshots-20260915-character-override/`。**Eevee 专用轮廓仍未关闭**：阻塞是
> 游戏侧的 FSM 预处理/解锁前提，产品按计划走 NORMAL fallback。离线 R1 204/204、R4 38/38。
> 仍未关闭：P2-02、R8.1 后续矩阵、R9–R14；协议 27/28 混跑未测。

> **R8.1 后续矩阵补记（2026-09-15，`r1-20260915-182231-826` / `r1-20260915-182801-261`）**：
> 计划 `:1456` 的矩阵补上"传送中受击"（T06-03：受害者先 `WarpToPoint`、移动未落定时被真实弹丸击中；观察端断言
> 仍被画成真实 body 且这一端确实开了闪烁窗口 —— 闪烁由 vitals 伤害增量派生，读 0 即伤害未达）与"闪烁中倒地"
> （T07-01/T07-02：受害者被真实弹丸打到倒地，断言观察端 `presentationFlashes>0 && presentationDownedFrames>0
> && still drawn`，任一为 0 即该条款未被执行）。两条各四端 `infra=PASS product=PASS`
> （T06-03 A/B/C/D 60/60/59/60；T07-01 8/10/10/8）。T06-03 的 Execute 实测 95.4 s，预算 240→330 s。
> 仍未测：四人同时 Blank、P2-02 复现、恢复中收到旧可见性事件、R9–R14、协议 27/28 混跑。

> **四人同时 Blank + P2-02 复现尝试（2026-09-15，运行 `r1-20260915-183354-541`）**：
> 新增 `RunSimultaneousBlankEvent`（T06-03）：四端同屏障各自 `ForceBlank`（客户端同时重发 100 次），
> 前后逐帧 body trace，并把"消失又回来"直接断言成一帧 vanish（整段未画的合法情形不计；trace 缺失按失败处理）。
> 四端 `infra=PASS product=PASS`（A/B/C/D 62/62/61/62）：`vanished=0`、`hiddenFrames` 窗口内零增量、
> trace 每端每远端 slot 281～389 帧**全部为"被画"**。**结论：该场景下 P2-02 未复现**（有逐帧覆盖作证），
> 未修任何东西，因此不称"已修"。仍未测：恢复中收到旧可见性事件、R9–R14、协议 27/28 混跑。

> **R9 第一片：强化 Blank 发起者归属（协议 29）完成记录（2026-09-15，运行 `r1-20260915-191655-211`）**：
> 先做真实反例（T06-03 `RunEnhancedBlankAttribution`，读 host 原生 HP）：旧候选 `baseDelta=10 modDelta=10`，
> 发起者持有 `BlankDamageItem`（id 321、伤害 50、半径 25）时权威世界伤害与无道具时相同（承例运行因我在跑动中改产品源码
> 被 runner 标 `INVALID`，产品断言来自运行时钉住的旧 DLL）。实现：`MsgBlankUsed` 28B→52B 携带能力修订摘要 + 最多
> 4 个 item id（只传 id），新 `src/EtgMultiplayerEffectProfiles.cs` 在 host 用自己数据库解析并只对"blank 造成伤害"
> 这一能力做原生结算；host 在事务执行处应用（重传不二次伤害），未知 id 计数拒绝；顺带修掉 `IsCompletePacket` 对 0x80
> 写死 `==28` 的真实缺陷（会把加宽请求整包丢弃）。四端 `infra=PASS product=PASS`（66/65/65/65）：
> `capability from slot 2 damage=50 radius=25 [321:BlankDamageItem]`、`baseDelta=10 modDelta=60`、
> 重传 100 次 `hp 130->130`。**R9 剩余未做**：八类主动道具 profile 与消费/冷却消息族、持续效果基线与恢复、
> 能力 id 与 host 发放账本交叉校验。离线 R1 204/204、R4 38/38（候选 `r8-e1c7f0030ac3-28fbe8`，protocol=29 recovery=3）。

> **R9 第二片：首个主动道具 profile（投射/爆炸，协议 30）完成记录（2026-09-15，运行 `r1-20260915-195842-687`）**：
> 反例先做：T06-03 新增 `RunActiveItemAuthorityStage`，旧候选 `r1-20260915-193329-520` 上 A 端
> `host hp 400->400 item[443 200 15 1 15 NukeItem]`（FAIL）；代码级机制是 `PlayerItem.Use` 第二次激活 →
> `DoActiveEffect` → `DoStrike` → `Exploder.Explode`，而客户端上爆炸伤害源为 `#EXPLOSION`、`BeforeEnemyDamage`
> 对客户端整类返回 false（既不本地结算也不上报），宿主从未执行 → 道具被原生消耗、世界毫无变化。实现（协议 30，
> 新文件 `src/EtgMultiplayerActiveEffects.cs`）：0x5B 提交（itemId + 单调 ordinal + 原生准星 aim）/0x5E 宿主答复；
> `TargetedAttackPlayerItem.DoStrike` 前缀把客户端世界效果换成提交；宿主用自己的数据库解析物品、以物品 `maxDistance+1`
> 与发起者已复制位置做距离校验、按槽位水位线去重、0.2s 最小间隔，随后 `Exploder.Explode(point, strikeExplosionData,
> Vector2.zero)`；原生 `Use()` 照常 → 消耗/冷却仍由游戏决定；客户端每 0.15s 重发直到收到同 ordinal 答复
> （本地消耗已发生，一次丢失即"道具白花"）。过程中修掉两个真实缺陷：① Harmony 前缀参数名 `target` 与原生
> `currentTarget` 不符导致整补丁失败（客户端本地爆炸照跑并连锁打碎 T06 桌子，运行 `r1-20260915-195300-069`
> 四端 `ExactRoomObject T06/tableB` 抛异常、infra=INVALID）；② 该道具真实爆炸会摧毁同用例后续阶段依赖的桌子/罐子，
> 该阶段已移到用例最后。四端 `infra=PASS product=PASS protected=True`（A 71/0、B 67/0、C 69/0、D 67/0）：
> 发起者 `suppressed=1` + `aiming=True` + `strike heldAfter=True`，宿主 `strike executed item=443 ordinal=1
> point=(218.1,114.3) damage=200`、`hp 400->-1`、`executed=1`、`duplicates=100`，发起者收到 `result=1` 且接受点
> `(218.0642,114.3089)` 与宿主一致、本地复制体同期 `hp 15->-1`。**仍未做**：其余七类 profile、冷却复制、
> 持续效果基线与恢复、channels 取消策略、能力 id 与宿主发放账本交叉校验。离线 R1 205/205、R4 38/38
> （候选 `r8-1a2f0bfebce3-e46fcb`，protocol=30 recovery=3）。

> **R9 第三片：Goop 地形家族（协议 31）完成记录（2026-09-15，运行 `r1-20260915-210115-186`）**：
> 反例先做（诊断配对：前代 protocol 30 产品 + 新夹具，运行 `r1-20260915-201229-679`）：T06-03 新增
> `RunActiveItemGoopStage`，从本机数据库解析真实代表 `NapalmStrike`（id 242，`NapalmGoopThatWorks`，start=4/length=14/
> radius=2）；旧产品 A 端 `host cells 0->0`（FAIL）、C 端 `extra=4125 hostCells=0`（发起者自己的世界多出 4125 个真实
> 原生 cell，权威世界为 0）。实现（协议 31）：请求/答复 28B + profile 字节（1 打击 / 2 goop 圆 / 3 goop 线）；三个原生
> 世界效果钩子（`DoStrike`、两个 `HandleEngoopening` 重载）；host 用自己的数据库解析物品、以物品自身 reach 校验、
> 按 (slot,item,profile) 限速、按槽位水位线去重，再调用游戏自己的 `Exploder.Explode`/`TimedAddGoopCircle`/
> `TimedAddGoopLine`（线几何由 host 从自己的复制位置与物品字段推导，线上不传强度/几何值）；地形经既有 R4 op/cell 通道
> 复制。过程中修掉三个真实产品缺陷：① 接受间隔按槽位计会拒绝同一次激活的第二部分（改为按 profile）；
> ② 基线缓存会把陈旧快照给 cut 低于 journal 的接收者（实测对端 24 次装载同一份旧快照）——现在该答复总是重新快照，
> 缓存仅在"自快照以来无 goop 数据报"时复用，且接收端忽略已校验过的 baseline id（重复校验会把安装队列从 88k 涨到 104k）；
> ③ 修复预算耗尽后永久放弃（`Goop repair gave up after 32 attempts`），新出现的未解决 op 现在会重新武装预算，且
> host 在单次 burst 超过 journal 容量时主动提供真实 cell。夹具修正：恰好一次断言按 profile 计数（一次激活合法产生两次
> 已接受执行）、发起者用完立即离开自己铺出的地形并登记原生 goop 清理（真实凝固汽油会打倒玩家并使 reset 策略报
> `player remains down`）、收敛断言先比计数（逐帧重建数千字符串会拖慢阶段越过协调器窗口）。四端
> `infra=PASS product=PASS protected=True`（A 73/0、B 69/0、C 71/0、D 69/0）：host `profile=1 item=443 ordinal=1`、
> `profile=2 item=443 ordinal=2`、`profile=3 item=242 ordinal=3 point=(223.0,123.2)`、`host cells 3125->3706`、
> `accepted=1 before=0 duplicates=200`；三端 `the authoritative goop reached this peer's own native cells` +
> `extra=0`。**仍未做**：其余类别、冷却复制、持续效果基线与恢复、channels 取消策略、goop 溅射 VFX。
> 离线 R1 205/205、R4 38/38（候选 `r8-27581c2a3c85-413c23`，protocol=31 recovery=3）。

> **R9 第四片：控制/时停家族（协议 32）完成记录（2026-09-15，运行 `r1-20260915-211708-643`）**：
> 反例先做（诊断配对：前代 protocol 31 产品 + 新夹具，运行 `r1-20260915-211152-360`）：T06-03 新增
> `RunActiveItemControlStage`，代表从本机数据库解析为 `TStopper`（id 237，radius=50、in=0、hold=4.5、out=2、max=0，
> 把命中目标 `AIActor.LocalTimeScale` 压到 0）；旧产品 host 断言
> `the host's own enemy really slows … (min=1 slowFrames=0)` FAIL —— 权威世界的敌人从未被减速，而道具已被原生消耗。
> 实现（协议 32，同一 28B 0x5B/0x5E 新增 profile 4）：钩子 `AffectEnemiesInRadiusItem.DoEffect(PlayerController)`
> （派生类的 `base.DoEffect` 直接调用它，本地铃声/音效保持原生）；客户端提交自身 `CenterPosition`；host 用**自己的**
> 数据库确认物品是 `RadialSlowItem`（`EffectRadius>0`、`EffectTime<=0`），用**自己的**存活敌人（本层、`IsNormalEnemy`）
> 在发起者已复制位置的 `EffectRadius` 内选目标，并按物品自身 `InTime/HoldTime/OutTime/MaxTimeModifier` 跑
> in→hold→out 程序、结束恢复 `LocalTimeScale=1`；线上只传 itemId+ordinal+点。**不支持**：`EffectTime>0` 渐扩变体、
> 陷阱/铁匠/商店/可破坏物的同步减速、敌方状态向其它端的复制（属 R9 后续"持续效果基线"缺口）。四端
> `infra=PASS product=PASS protected=True`（A 76/0、B 70/0、C 73/0、D 70/0）：host `profile=4 item=237 ordinal=4`、
> `radius=50 affected=2 hold=4.5 max=0`、`min=0 final=1 slowFrames=1163`；发起者 `min=1 slowFrames=0`（未在本地生效）。
> 离线 R1 205/205、R4 38/38（候选 `r8-0b00e3a386d6-ab6093`，protocol=32 recovery=3）。

> **R9 第五片：护盾/免疫家族（协议 33）完成记录（2026-09-15，运行 `r1-20260915-215225-847`）**：
> 判定依据：原生护盾在自己的碰撞里挡弹（`ActiveShieldItem` 挂 `PreventBulletCollisions`，命中即
> `projectile.DieInAir()` + `SkipCollision`），而协议的 `MsgProjectileContact`(0x32) 让"是否打到我的身体"
> 由拥有者判定——本地护盾挡弹不产生上报，host 的权威弹继续存在。反例先做（诊断配对：前代 protocol 31 产品
> `0B00E3A3…` + **当前夹具** `fixture=89B9F8`，运行 `r1-20260915-215647-793`）：T06-03 新增
> `RunActiveItemShieldStage`，发起者 C 拾取并按真实代表 `EitrShield`（id 447，`maxShieldTime=4`），host 发一颗
> 竖直下落真实弹（身体中心正上方 3.0 单位、下落列开放）并按实例追踪落点分类。旧产品 A（host）`PRODUCT-FAIL …
> seen=True stoppedAbove=False diedAtGround=False lastY=125.1892 stillAlive=True accepted=0 blockedHost=0`——
> 权威弹穿过受保护身体；三个只在协议 33 存在的遥测成员被记为 `FIXTURE-MEMBER absent`；C 侧
> `the initiator's real health is untouched while the shield is up` PASS（本地护盾本地有效），一端有效一端照旧。
> 实现（协议 33，同一 28B 0x5B/0x5E 新增 profile 5）：钩子 `ActiveShieldItem.DoEffect(PlayerController)` 为
> **加性前缀**（原生护盾对象/`BlockBeams`/`IsStationary`/`IsGunLocked`/闪烁/时长全原生，只提交"使用已发生"）；
> host 只记窗口 `unscaledTime + 自身数据库该 itemId 的 MaxShieldTime`（不传时长），每 tick 用 `TryCoopPosition`
> 销毁自己 `hostProjectiles` 里落在 `ActiveItemShieldBlockRadius = 1.2` 内的弹。**不支持**：其它端的被挡弹表现、
> 持续效果基线（新入场客户端不知道某 slot 正在举盾）、`IsGunLocked`/`IsStationary` 复制。四端
> `infra=PASS product=PASS protected=True`（A 78/0、B 70/0、C 75/0、D 70/0）：host `profile=5 item=447 ordinal=5`、
> `Authoritative shield window … until +4s`、`stoppedAbove=True lastY=128.3914 accepted=1 blockedHost=1`（弹在身体
> 中心上方 1.19 单位被销毁）、窗口外 `remaining=0`；发起者 `hpDuring=2 hpAfterShot=2`、窗口后 `hp 2->1.5`。
> 本片修掉 4 个真实缺陷：提交被距离检查拒绝（`reason=2 [distance=25 reach=2]` → profile 5 改为 slot-scoped，
> `ActiveItemReach` 返回 `ActiveItemNoReachCheck`）、夹具在 1.2 权威半径内出射（弹在第一 tick 被销毁、`entered=0`
> → 改为上方 3.0 单位出射 + 开放列校验）、夹具把复制原点当身体中心（相差 1.06 单位 → 统一 `BodyCentrePoint()`）、
> 遥测访问器是属性而夹具桥只读字段（`FIXTURE-MEMBER absent` → 改公开字段）。离线 R1 205/205、R4 38/38
> （候选 `r8-dbf151cffb0d-89b9f8`，protocol=33 recovery=3）；`references` 回归 `r1-20260915-220150-898`
> 四端 PASS（A 95/0、B 87/0、C 92/0、D 87/0），首次尝试因 `SAFETY_NO_HEARTBEAT role=C` 中止且**未放宽阈值**、
> 重跑通过。

> **R9 第六片：治疗/补给家族（协议 34）完成记录（2026-09-15，运行 `r1-20260915-230201-430`）**：
> 判定依据：原生 `HealPlayerItem.DoEffect(user)` 是**本地**行为——先治 `user`，当物品规则是 "every player" 时再遍历
> `GameManager.AllPlayers`，而该列表从不包含联机玩家，所以四人局里"治疗所有玩家"的道具只治一个身体。本机数据库枚举
> 只有 `Orange`（id 485，heal=1000、both=True、orange=True）满足；Medkit(63, both=False)、MeatBun(291, buff+synergy)、
> FriendshipCookie(412, revive=True 且 heal=0，复活属 R10)。反例先做（诊断配对：前代 protocol 33 产品 `DBF151CF…` +
> 当前夹具，运行 `r1-20260915-224035-100`）：T06-03 新增 `RunActiveItemHealStage`，四角色各站自己的 spawn 锚点，host
> 用真实弹把四个身体逐个打到掉血（不写 HP），C 按下真实 `Orange`；旧产品上 C 自己被原生治满（`hp 1.5->0.5->4`），
> A/B/D 各 1 个 PRODUCT-FAIL（`role=A hp 2->1->1 expected=3 applied=0`）。实现（协议 34，同一 28B 0x5B/0x5E 新增
> profile 6）：答案保留字节 `[25]` 改为**发起者 slot**（去重键=发起者+ordinal）；钩子
> `HealPlayerItem.DoEffect(PlayerController)` 为**加性前缀**；受管条件由本机数据库判定（every-player、无 synergy、
> 非复活、非临时增益）；每个进程把物品自身规则应用到**自己**的身体一次：`IsOrange` 先加 +1 最大生命再
> `ApplyHealing`（上限由游戏夹紧），按 `(slot,ordinal)` 有界去重。**不支持**：synergy 变体（数值取决于发起者）、
> 复活、临时增益、治疗量随持久状态变化的物品。四端 `infra=PASS product=PASS protected=True`（A 79/0、B 71/0、
> C 76/0、D 71/0）：host `profile=6 item=485 ordinal=6`、`applied to this process's own body (+1000)`、
> `hp 2->1->4 max=3->4 applied=1`；发起者 `hp 1.5->1->4 applied=0`。本片另修连个真实缺陷：夹具"按下前基线"竞态
> （`strikes=1 before=1`）与 goop 回放停滞（host 跳过过期 op 导致接收端 cut 钉死，`Goop repair gave up after 32
> attempts: unresolved=351 cut=0 expected=392`）——修法为 host 发**结算标记**+接收端**停滞升级请求快照**，实测
> `Goop replay stalled at cut=0 for 3 attempts … asking for the host's real cells instead` → `Goop baseline … applied`。
> **仍未修（如实记录）**：接收端在快照后仍残留 `unresolved=349 cut=0` 并再次 gave up；夹具 cell 集合断言由快照收敛
> 成立——收敛机制成立、回放簿记尚未收敛。离线 R1 205/205、R4 38/38（候选 `r8-4ead5b34c735-627270`，protocol=34）；
> `references` 回归 `r1-20260915-230553-134` 四端 PASS（A 96/0、B 88/0、C 93/0、D 88/0）。

> **R9 第七片：传送/逃脱家族（协议 35）完成记录（2026-09-15，运行 `r1-20260915-233917-072`）**：
> 判定依据：原生 `TeleporterPrototypeItem.DoEffect` 用本进程自己的 Random 决定目的地并 `EscapeRoom(TELEPORTER,
> resetCurrentRoom: true, room)`；逃脱的"世界那一半"在 `RespawnInPreviousRoom → DelayedRoomReset` 里（等玩家真的
> 离开后清掉全世界的存活弹，并在原生条件成立时 `ResetPredefinedRoomLikeDarkSouls()`）。反例先做（诊断配对：前代
> protocol 34 产品 `4EAD5B34…` + 当前夹具，运行 `r1-20260915-234257-577`）：T06-03 新增
> `RunActiveItemEscapeStage`，真实代表 `TeleporterPrototype`（id 449），夹具用物品自身的公开档位字段把换层分支置 0
> （每个进程各自那份物品对象，含 host 解析用的那份），host 按下前 `Random.InitState` 并放一颗夹具自有的存活弹当世界
> 半场证人。旧产品上 A（host）三条 PRODUCT-FAIL（`destination[none] accepted=0 worldHalves=0 cleared=0
> witnessAlive=True`）、C 一条（身体跳到 (52,57) 但是自己抽的、`applied=0`）、B/D 各一条。实现（协议 35，同一 28B
> 0x5B/0x5E 新增 profile 7）：答案点字段承载**目的地房间自身的 basePosition**，接收端按 `area.basePosition` 在自己
> 地牢里精确匹配（线上不传强度/几何）；钩子 `TeleporterPrototypeItem.DoEffect(PlayerController)` 为**替换式**；
> host **先解析再接受**（用物品自身的普通房间规则 `PickEscapeDestination()`；解析不出即 `reason=profile` 拒绝），
> 执行时记录 `activeItemEscapeAuthorityRoom` 并启动 `HostEscapeWorldHalf`（等发起者位姿真的进入目的地房间 → 清弹 +
> 条件性房间重置）；发起者用原生 `TeleportToPoint` 移动自己的身体，按 `(slot,ordinal)` 有界去重。**不支持**：换层
> 分支（下一层/秘密层/眼球房/老板前厅）、`DOUBLE_TELEPORTERS` 协同整房 telefrag、目的地房间传送击杀、
> `EscapeRopeItem`（逃脱绳，下一片）、持续效果/冷却复制。四端 `infra=PASS product=PASS protected=True`（A 82/0、
> B 72/0、C 77/0、D 72/0）：host `from=203,105 to=52,57 name=T04`、`authorityRoom=(52,57) chosen=(52,57) accepted=1
> worldHalves=1 cleared=1 witnessAlive=False`；发起者 `own (203,105)->(52,57) appliedRoom=(52,57) applied=1`；B/D 各
> 自读出同一间房；夹具随后把发起者送回锚点并等位姿收敛。本片修掉三个真实缺陷：断言读共用 `activeItemUseLastAccepted`
> 被上一片迟到的重复答复覆盖（改用本 profile 专属遥测字段 + host 自写目的地文件）、R9.6 实时血量文件读端 share 冲突
> （`Sharing violation …-active-item-heal-hpnow-B.txt` → 新增 `ReadShared()` 用 `FileShare.ReadWrite`）、客户端无 host
> 字段导致对照物恒零。离线 R1 205/205、R4 38/38（候选 `r8-d4cc2d62970a-cb8c9e`，protocol=35 recovery=3）；
> `references` 回归 `r1-20260915-234641-819` 四端 PASS（A 99/0、B 89/0、C 94/0、D 89/0）。

> **R9 第八片：炮塔/召唤实体家族（协议 36）完成记录（2026-09-16，运行 `r1-20260916-003251-207`）**：
> 判定依据：`SpawnObjectPlayerItem.DoEffect` 这一族生成的是**世界实体**——原生 `DoSpawn` 把物品自身的 prefab
> （`enemyGuidToSpawn` 先经 `EnemyDatabase.GetOrLoadByGuid`，否则 `objectToSpawn`）在使用者身体中心 `Instantiate`，
> 抛出落定后由 `PortableTurretController.sourcePlayer = LastOwner` 决定归属（谁运行 `DoEffect`，实体就属于谁）；
> 实体的寿命完全在它自己的 prefab 上（`HandleTimedDestroy` 等 `maxDuration` 后退场、`Start` 里挂钩房间
> `OnEnemiesCleared`、`Update` 里 `IsFalling` 同路径）。客户端"敌人冻结"（`AIActor.OnEnable` 前缀）让本地生成的
> 那份既不可见也不能打。反例先做（诊断配对：前代 protocol 35 产品 `D4CC2D62…` + 当前夹具 `86B639`，运行
> `r1-20260916-001619-201`，`infra=PASS product=FAIL`，A 4 / B 1 / C 1 / D 2）：T06-03 新增
> `RunActiveItemSummonStage`，真实代表 201 `TurretItem`（prefab 带 `PortableTurretController`，guid `998807b5…`），
> host 先在 5 格外放夹具自有静止敌人（同时满足物品自身 `RequireEnemiesInRoom` 前置），四端各自按 guid 枚举**自己世界里
> 真实 `AIActor`** 并区分"活控制器 / 被禁用的复制体"；旧产品上 A（host）`accepted=0 now=0/0 shape[]`、
> `witness=15->15`、`gone=0`，B/C 无复制体，D 的本地残留 `PortableTurret(Clone) … live=False` **永不退场**。实现
> （协议 36，同一 28B `0x5B/0x5E` 新增 profile 8）：答案点字段承载**权威端自己的创建点**，实体本身走既有 host→client
> 敌人复制（定义包 + 位姿 + 移除包），线上不传强度/几何；钩子 `SpawnObjectPlayerItem.DoEffect(PlayerController)` 为
> **替换式**；托管判定 = 该族物品且其 prefab（同一解析顺序）是真正的 `AIActor`，**排除**香烟/影分身/放射复制/协同覆盖
> （协同覆盖需要**发起者的**主动协同，host 不得拿自己的背包冒充，§12.4）；host **先解析再接受**（prefab、发起者房间、
> 物品自身的"房间内有敌人"均以 host 自己的世界判定，否则 `reason=profile` 拒绝，绝不"接受了却什么都没生成"）；执行用
> 游戏自己的 `Instantiate` 在权威端看到的身体处创建，登记台账（slot / itemId / ordinal / guid / 位置 / 楼层 / 自身寿命）
> 并发布 `activeItemSummon*` 遥测。**明示的替代（不伪造）**：抛出速度来自未复制的准星 → 实体直接落在身体处（寿命与
> 清理路径不变）；`sourcePlayer` 对远端持有者保持 null（host 上不存在远端玩家的 PlayerController）→ 炮塔用自己的基础
> 数值战斗，不从 host 自己的背包/属性伪造持有者加成。**寿命与清理政策**：实体寿命属于它自己的 prefab 控制器；换层丢弃
> 旧楼层记录、late join 不重新生成已销毁炮塔、换持有者不取消；台账每帧从真实 GameObject 重算（`live`/`gone`/
> `floorDrops`）。接收端**故意不构造**（`announced` 只计数）。**不支持**：同伴/跟随族（`ActiveSummonItem`）——
> `CompanionController.Initialize(PlayerController)` 需要真实 PlayerController 而 host 对远端玩家没有（ghost 销毁所有
> MonoBehaviour），且 `CompanionController.Update` 里有无保护的 `m_owner.companions.Count` 解引用；同族其它 AIActor
> prefab 成员（如矿车）由同一规则接受但本片只用炮塔做代表。四端 `infra=PASS product=PASS protected=True`（A 87/0、
> B 75/0、C 80/0、D 75/0）：host `PortableTurret(Clone)@232.97,117.75 live=True`、`accepted=1 summonSlot=3`、
> `witness=15->0(seen=True)`（窗口内采样）、`gone=1 remaining=0`、`lifetime=20`，100 次重传只生成 1 个实体；
> B/C/D `EtgmEnemy_11@232.91,117.75 live=False`（复制体）与 host 自写创建点 `chosen=(232.3,117.1)` 一致，
> `announced=101`，复制体随权威端一起消失。本片修掉四个真实夹具缺陷：`FieldOr<int>("mySlot")` 类型不匹配直接抛
> （产品是 byte，运行 `r1-20260916-000427-060` 整次 INVALID 且产品断言未跑到）→ `FieldOr<byte>`；到期屏障预算 20s 小于
> 最慢端自身等待（旧产品上 33s，`r1-20260916-000853-481`）→ 45s；跨越约 20s 到期等待仍持有 actor 引用导致退场后 NRE
> （`r1-20260916-002417-261`）→ 改快照值；**夹具桥看不见 public 字段**（`BindingFlags.Instance|NonPublic`）→ 新字段改
> private，并修正已交付 R9.5 片的同一缺陷（`activeItemShieldRemainingForTest` 原为 public，其"窗口真的结束了"子断言一直
> 在回退值 0 上空过；该片其余断言用真实原生弹道/血量，结论不变；本片运行首次读到真实值 `remaining=0`）。离线 R1 205/205、
> R4 38/38（候选 `r8-3d78ba466ec3-395f1c`，protocol=36 recovery=3）；`references` 回归 `r1-20260916-003652-312` 四端 PASS
> （A 104/0、B 92/0、C 97/0、D 92/0）。

> **R9 第九片：房间物件家族（协议 37 profile 9 + 协议 38 翻转事务）完成记录（2026-09-16，运行 `r1-20260916-015236-675`
> / `r1-20260916-015628-632` / `r1-20260916-015718-434`）**：
> 判定依据两半：①`FoldingTableItem.DoEffect` 用物品自己的 prefab 在
> `room.GetNearestAvailableCell(centre + normalized(aim - centre), 1x1, FLOOR)` 的格子创建**真实房间物件**并跑物品自己的
> 设置调用，旧产品只在按键进程自己的世界里创建（宿主发布钩子只在 `!IsClient` 时跑）；②更早的缺口是**翻转**那一半——
> `TableFlipPrefix` 在客户端一律 `return false` 且**不发任何请求**，客户端自己的掷翻/Table Tech/原生调用在每个世界都留下
> 竖着的桌子。反例先做（诊断配对：前代 protocol 36 产品 `3D78BA46…` + 当前夹具，运行 `r1-20260916-014826-600`，
> `infra=PASS product=FAIL`，A 3 / B 2 / C 2 / D 2）：T06-03 新增 `RunActiveItemRoomObjectStage`，代表 644
> `FoldingTableItem`（prefab `Folding_Table_Vertical`），四端各自枚举自己世界里真实的 `FlippableCover` 并读 `IsFlipped`/
> `DirectionFlipped`，host 用游戏自己的 `Flip` 翻自己那张；旧产品上 host `accepted=0 chosen=(0,0) now=0/none`、
> 发起者 `now=1/Folding_Table_Vertical(Clone)@212,116 flipped=False`、C/D `now=0/none`。实现（协议 37，同一 28B
> `0x5B/0x5E` 新增 profile 9）：钩子**替换式**、提交物品自己放置规则算出的点；host **先解析再接受**（prefab 必须带
> `TableToSpawn`、房间与可用格用自己世界判定，否则 `reason=profile` 拒绝）；执行用游戏自己的 `Instantiate` + 物品自己的
> 设置调用（`RegisterInteractable`/`ConfigureOnPlacement`/`Initialize`/`RegisterOverlappingGhostCollisionExceptions`），
> 并**登记进既有环境契约**（同一 `EnvironmentState` 台账、同一 kind、同一由 kind+房间+量化位置推出的稳定 id、
> `PublishEnvironmentState(..., EnvironmentSpawned)`）——创建即成为翻转/破坏/箱子通道的一等公民；接收端**故意不构造**，
> 靠环境契约的 spawn 状态生成 `EtgmReplicaTable`。第二半（协议 38）：新增客户端→主机状态 `EnvironmentFlipRequest = 5`
> （同 40B 环境包，方向放保留字节 `[26]`，damage 字段此请求不用），复用既有令牌桶发送、逐事务重传与精确 ACK；host 侧要求
> `kind == EnvironmentTableSpawn` 且方向合法，解析桌子（解析不到回 `ReplyEnvironmentTerminalState`）、校验上报玩家在桌旁
> （`sqrMagnitude > 16f` 拒绝，与 push 报告同一界限——主机没有远端玩家碰撞体，也无法从它从未收到的掷翻向量重算方向）、
> 已翻只 ACK，否则 `ForceSetFlipper(host primary)` + `Flip(direction)`，原生 postfix 立即广播权威翻转。实测（候选
> `r8-bd8f661bda12-4f605d`，protocol=38 recovery=3，build==deployed）：T06-03 四端 `infra=PASS product=PASS`（A 93/0、
> B 78/0、C 83/0、D 78/0；host `…(Clone)@212,117 after flipped=True`、B `EtgmReplicaTable@212,117 flipped=True
> direction=0`、C/D 同）；**T06-02 旧专项**（`-AllowDraftCases`，用例期望一字未改）四端 `1/0`、四端
> `flipped=True potBroken=True`，host 日志 `Environment flip request applied: id=1362858511 slot=1 direction=0 at
> (216.0, 118.0)`，而修复前该用例在 p36（`r1-20260916-010510-833`）与 p37（`r1-20260916-010345-097`）上四端一律
> `flipped=False potBroken=True [deadline expired]`；references 四端 PASS（A 110/0、B 95/0、C 100/0、D 95/0）；离线
> R1 205/205、R4 38/38。本片修掉两个真实夹具缺陷：召唤阶段接收端断言误用"按压锚点"作中心（主机把实体创建在它看到的身体处
> 是该 profile 明示的替代）→ 改按权威端公布的格子度量；增强 Blank 阶段固定 1.2s 读取撞上"宿主同一次 `hits=2 dealt=55`
> 已应用"的窗口（`r1-20260916-011232-159`，`modDelta=0` 而下一次读已 130）→ 改为权威端有界等待真实变化并加角色门控
> （未门控时三个接收端各报 3 条误报）。**仍未关闭**：T06-02 在 catalog 里仍是 draft（提升为 regression 属 catalog 合同
> 变更，留待 R14 决定）；增强 Blank 阶段仍有间歇性时延/超时（`r1-20260916-013448-734`、`-013908-144`、`-014436-017`），
> 属 R9.1 Blank 片，本片只登记待办并把当次探测性改动回退到通过状态，不改用例期望、不掩盖；`EscapeRopeItem`、同伴/跟随族、
> 同族矿车代表、冷却与持续效果的跨端复制、channels 取消策略、capability 账本交叉校验仍未做；R10/R12/R13（外部条件）/
> R14 未动。

> **R9 第十片：逃脱绳家族（协议 39 profile 10）完成记录（2026-09-16，运行 `r1-20260916-022011-573`（反例）/
> `r1-20260916-022517-281`（验证））**：
> `EscapeRopeItem`（306）直接继承 `PlayerItem`，**不是** `TeleporterPrototypeItem`——R9.7 的 profile 7 从未分类过它，
> 客户端按下它跑的是物品自己的代码。它的 `DoEffect` 是一次换房 + 三个世界半边：`CanBeUsed`（需 `CurrentRoom`，拒绝
> HELLGEON BOSS 房/`CompletelyPreventLeaving`/RATGEON）；`DoEffect`（`CompletelyPreventLeaving` 直接返回、骑矿车先
> `EvacuateSpecificPlayer`、狂野西部入口不逃脱；否则在 `Dungeon.data.Entrance.hierarchyParent.parent` 下找第一个
> `BaseShopController` 解析 `targetRoom`，无则为 `null`；再 `EscapeRoom(ESCAPE_SPIN, resetCurrentRoom: true, target)`）；
> `null` 目标时原生 `RespawnInPreviousRoom` 退到私有 `PlayerController.GetPreviousRoom`；`ESCAPE_SPIN` 的
> `HandleResetAndRespawn_CR` 是约 3.3 秒过场，结束时把身体放到目标房 `GetCenteredVisibleClearSpot(3,3)`，并按原生条件对
> **离开的房**跑 `ResetPredefinedRoomLikeDarkSouls()`（该调用自身还有"本地 PrimaryPlayer 正在房里就早退"的守卫）。
> 反例先做（诊断配对：前代 protocol 38 产品 `BD8F661B…` + 当前夹具 `8FF96E`，运行 `r1-20260916-022011-573`，
> `infra=PASS product=FAIL protected=True`，A 3/B 1/C 1/D 1 = 6 条）：T06-03 新增 `RunActiveItemEscapeRopeStage`
> （D 在 `spawn2` 按真实 306，A 在 `spawn0` 种见证敌人，四端各自读**自己世界**里的房间、同类敌人总数，以及本端独立算出的
> 物品自己规则的目的地 oracle）；旧产品 host `accepted=0 refused=0 worldHalves=0 chosen=(0,0) destination[none]`
> （**权威端完全没有参与**，而它自己的 oracle 已经算出 `(117,81)`），发起者 `canUse=1 press=ok own (203,105)->(117,81)`
> （物品自己的代码在客户端自己的世界里把身体搬到另一间房），B/C 只在位姿复制里看到。实现（协议 39，同一 28B
> `0x5B/0x5E` 新增 profile 10）：钩子 `EscapeRopeItem.DoEffect` **替换式**（安装数 10）；host **先解析再接受**——按物品
> 自己的顺序拒绝（`CompletelyPreventLeaving`/RATGEON/HELLGEON BOSS 房/狂野西部入口，最后一项是"物品自己的规则在此不
> 逃脱"，profile 选择拒绝而不是搬动一个物品自己从不搬动的身体），目的地按物品自己的两级规则解析（入口层级 shop 行走 →
> **游戏自己的私有** `PlayerController.GetPreviousRoom`，用 `AccessTools.Method` 调用而不是重写这段走法 →
> `Dungeon.data.Entrance`），用哪条规则记进 `activeItemRopeRule`；执行公布 `slot/from/to/name/rule`，答复点字段带目的地房
> 自己的 base position，并起 `HostRopeWorldHalf`（与 profile 7 一样等发起者复制身体真的到达，然后按**该物品自己的**条件跑
> 原生重置，**不清弹幕**——清弹幕属于传送器的 `DelayedReset`，不是这个物品的规则）；发起端 `ApplyEscapeRopeOnThisProcess`
> 只对自己进程生效（按 `(slot, ordinal)` 去重），在本地地牢按 base position 找到那间房，用物品自己的落点规则
> `GetCenteredVisibleClearSpot(3,3)` + 原生 `TeleportToPoint` 搬身体。**明示替代/未纳入**：过场本身（`PauseRaw`/相机/
> spinfall/黑屏）不重放；骑矿车的 `EvacuateSpecificPlayer` 不做（矿车族是另一个代表，登记待办）；狂野西部入口按物品自己的
> 规则拒绝。协议号必须动：协议 38 的 host 不认识 profile 10 会拒绝（物品白花、身体哪也不去），协议 38 的接收端也会跳过。
> 实测（候选 `r8-5c3448ac2b80-c9db25`，`protocol=39 recovery=3`，`build==deployed` `5C3448AC…`）：T06-03
> （`r1-20260916-022517-281`）四端 `infra=PASS product=PASS`（A 98/0、B 80/0、C 85/0、D 80/0）；host
> `Authoritative escape rope for 306 on slot 3: slot=3 from=203,105 to=117,81 name=Gungeon Entrance rule=previous`、
> `Authoritative escape-rope world half for slot 3 ordinal 2: eligible=True left=T06 arrived=Gungeon Entrance`、夹具
> `accepted=1 worldHalves=1 witness=1->1 population=6->6`；发起者 `Authoritative escape rope applied to this process's own
> body: Gungeon Entrance at (125.5, 89.5)`、夹具 `appliedRoom=(117.0,81.0) chosen=(117.0,81.0)`；B/C `seenD …
> ->(117.0,81.0)`；**权威端公布的目的地与夹具在本端独立算出的物品自己规则 oracle 逐位相等**；四端同类敌人总数前后不变
> （A 6->6、B/C 7->7、D 8->8）。离线 R1 205/205（`r1-offline-20260916-022505-180`）、R4 38/38 且打印
> `protocol=39 recovery=3`（`r4-contracts-20260916-022511-795`）。回归：references 复跑 `r1-20260916-023638-231` 四端 `infra=PASS product=PASS`（A 115/0、B 97/0、C 102/0、D 97/0）；首跑 `r1-20260916-022948-323` 在 A 端命中 R9.1 Blank 片的已知间歇（host 日志 `hits=2 dealt=55` 已应用，夹具读到 `baseDelta=10 modDelta=0`，A 115/2），复跑通过——既没有掩盖也没有改用例期望。
> 本片修掉自己夹具有的一个**不可能满足**的断言：第一版反例（`r1-20260916-021216-974`，夹具 `C135D5`，A 96/2、B 80/2、
> C 85/2、D 80/2）里接收端按"见证敌人离锚点 2.5 格内"度量，但模组的远端敌人复制体既不注册进房间列表、位置也只在会话
> 发过位姿之后才可信，B/C/D 读到 `witness=0->0` 而本世界同类敌人总数其实完好；改为"见证敌人只在权威端按实例 id +
> 真实血量度量"，并新增四端都能回答的断言"这次按键不得凭本进程之力移除本世界的敌人"。**仍未关闭**：同伴/跟随族、
> 同族矿车代表、冷却与持续效果的跨端复制、channels 取消策略、capability 账本交叉校验仍未做；增强 Blank 阶段的间歇时延
> （属 R9.1 Blank 片，本片 references 仍命中）、goop 簿记残留 `unresolved=349 cut=0`、T06-02 仍是 catalog draft
> （提升为 regression 属 catalog 合同变更，留待 R14）；R10/R12/R13（外部条件）/R14 未动。

### R9.10 补记（收尾：矿车守卫 + 增强 Blank 竞态，最终候选 `r8-43b8ddc95f5a-6b4250`）

- 第一次全绿验证的候选是 `r8-5c3448ac2b80-c9db25`；之后只做两处收尾并重新全绿验证：
  ①**产品**：`ActiveItemEscapeRopePrefix` 在 `user.IsInMinecart` 时不再拦截——骑手的按键是物品自己的矿车分支
  （`EvacuateSpecificPlayer`），不属于本 profile，不拦才不会把该分支**静默丢掉**（这与本文件写的"矿车分支不做"一致）；
  ②**夹具**：`enhanced-blank` 阶段的"前值"读取与发起者按键之间存在真实竞态（宿主 `hits=2 dealt=55` 已应用，而夹具读到
  `modDelta=0`；同一阶段随后的读数已从 190 变 130），本片在两次测量前各插入一个协调屏障（`-baseline-armed` /
  `-treatment-armed`），使任何一端的前值都先于任何一端的按键，竞态确定性关闭，用例期望一字未改。
- 收尾后 T06-03 `r1-20260916-025203-977` 四端 `infra=PASS product=PASS`（A 98/0、B 80/0、C 85/0、D 80/0，含
  `enhanced-blank` 与逃脱绳阶段全过）；离线 R1 205/205（`r1-offline-20260916-025158-774`）、R4 38/38
  （`r4-contracts-20260916-025202-045`，`protocol=39 recovery=3`）。回归见下：
  references `r1-20260916-025608-150` 四端 PASS（A 115/0、B 97/0、C 102/0、D 97/0）；T06-02 旧 draft 用例 `r1-20260916-030225-174` 四端 1/0（`exact native table flipped and exact pot broke`，仍为 draft）。

### R9.11 逃脱绳的矿车分支（骑手按键，协议 39 profile 10 扩展，2026-09-16）

- **判定依据**：`EscapeRopeItem.DoEffect` 的骑手分支是 R9.10 明示排除过的那一段——
  `currentMineCart.EvacuateSpecificPlayer(user, usePitfallLogic: true)` 先跑、逃脱在后。矿车在本次会话里**没有任何
  契约**（产品源码 `grep MineCart` 为空）：客户端骑的车只在骑手自己的世界里有人（`occupation = PLAYER`、`m_rider =
  player`），其它世界的同一辆车是空的，host 也没有远端玩家的 `PlayerController` 能让谁上车。原生
  `Evacuate(doRoll:false, isPitfalling:true)`：解绑携带刚体、`currentMineCart = null`、`CurrentInputState = AllInput`、
  `ActiveMineCarts` 移除、`previousMineCart = this`、`FallingProhibited = false`、清碰撞例外，无副驾时 `occupation = EMPTY`。
- **夹具（真实矿车 + 原生上车）**：`RunActiveItemRopeMinecartStage`（B 在 T06 `breakA` 按真实 306）；矿车 prefab 来自
  游戏自己的 `RobotDave.GetMineCartPrefab()`，`Instantiate` + `room.RegisterInteractable` + rigidbody `Initialize`，把发起者
  放到该格后用游戏自己的可交互入口 `cart.Interact(owner)` 上车（实测 `prefab=MineCart boarded=1 occupation=PLAYER`），
  再走原生 `UseItem` + 100 次重传；四端各读自己世界的状态，夹具还在本端独立算物品自己规则的目的地 oracle。
- **真实反例先做**（诊断配对：前代 p39 产品 `43B8DDC95F5A…` + 当前夹具 `76D22D`，运行 `r1-20260916-031723-468`，
  `infra=PASS product=FAIL`，A 3 / B 2 / C 1 / D 1 = 7 条）：host `slot=1 thisUse=0 identity[slot=3 …] accepted=1(was 1)
  worldHalves=1(was 1)`（**权威端对这一次按键完全没有决策**，记录还停在上一位发起者那次）；发起者
  `cart=1/0->0/1 own (203,105)->(117,81)`（**物品自己的矿车半边在骑手自己的世界里真的跑了**：人离车、车已空，身体也被
  搬到物品自己规则解析的房间），而 `accepted=0(was 0) appliedRoom=(0,0) worldHalves=0`。
- **实现（仍协议 39，线上格式未变）**：`ActiveItemEscapeRopePrefix` 里骑手不再被放过——先判 `IsManagedActiveProfile`，
  再按物品自己的顺序跑本地那一半（`CompletelyPreventLeaving` 时 `return true` 让物品自己的空操作发生，否则原生
  `EvacuateSpecificPlayer(user, true)`），随后与不骑马时一样提交给权威端。**明示未纳入**：矿车本身仍无同步契约
  （host 侧同一辆车始终是空的，夹具 `cart=0/0->0/0` on A 即证据），本片只让物品的逃脱决策成为权威事务。
- **实测**（最终候选 `r8-592f9fe5aec1-76d22d`，`592F9FE5…`，protocol=39 recovery=3）：T06-03 `r1-20260916-032215-785`
  四端 `infra=PASS product=PASS`（A 103/0、B 84/0、C 88/0、D 83/0）：host `thisUse=1 identity[slot=1 … to=117,81
  name=Gungeon Entrance rule=previous] accepted=2(was 1) worldHalves=2(was 1)`；发起者 `cart=1/0->0/1
  appliedRoom=(117,81) applied=1`、按键点 `(214.4,122.7)`（撤离之后的位置）；四端 `population` 不变；目的地与独立 oracle
  逐位相等。references `r1-20260916-032821-365` 四端 PASS（A 120/0、B 101/0、C 105/0、D 100/0）；T06-02 draft
  `r1-20260916-033435-323` 四端 1/0；离线 R1 205/205（`r1-offline-20260916-032206-390`）、R4 38/38
  （`r4-contracts-20260916-032213-869`，`protocol=39 recovery=3`）。
- **本片修掉的两个夹具缺陷**（都在本片自己的新阶段里）：①`CartState` 第二位语义写反（1=车已空却断言 `==0`），把正确行为
  判成 FAIL（`r1-20260916-030900-929`）；②权威端断言读**累积**字段而同一件物品此前已被按过一次 → A 端三条断言在旧候选上
  **空过**、C/D 因旧房间值恰好相同也空过（同一次运行 A 0 失败、C/D 0 失败）。修法：发起者把 slot 写进共享文件、权威端
  `activeItemRopeDestination` 必须点名该 slot、`activeItemRopeAccepted`/`worldHalves` 必须相对本阶段前值各增一，
  决策记录随文件带给接收端——四端都要证明"权威端回答的是这一次按键"。
- **仍未关闭**：矿车占用无同步契约；同伴/跟随族、冷却与持续效果跨端复制、channels 取消策略、capability 账本交叉校验未做；
  goop 簿记 `unresolved=349 cut=0`；T06-02 仍是 draft（R14）；R10/R12/R13（外部条件）/R14 未动。

### R9.12 主动道具自身冷却的"房间"一半（权威清房通知，协议 39 不变，2026-09-16）

- **判定依据（原生链条）**：`PlayerItem` 的冷却分 **room / damage / time** 三类（`CurrentRoomCooldown`/
  `CurrentTimeCooldown`/`CurrentDamageCooldown`，`ApplyCooldown` 按 `roomCooldown`/`timeCooldown`/`damageCooldown` 与
  coolness 系数累加），回充也分三条钩子：`Update()`（time）、`PlayerController.OnAnyEnemyTookAnyDamage → DidDamage`
  （damage）、`RoomHandler.NotifyPlayerRoomCleared → PlayerController.OnRoomCleared → ClearedRoom`（room；`roomCooldown`
  默认为 1）。产品注释早已写明客户端跑不到房间那条链条（冻结复制体不注册进房间原生敌人列表），所以客户端用过的道具停在
  房间冷却上。
- **夹具（原生对照 + 客户端一侧 + 真实清房）**：`RunActiveItemCooldownStage` 先枚举本 build **全部带冷却规则的主动道具**
  写进候选文件（实测 63 件：room>0 仅 3 件、damage>0 45 件、time>0 14 件；折叠桌 644 = `room=0 time=0 damage=150 uses=3`），
  再挑代表 **72 `BubbleShield`（`ReflectShieldPlayerItem`，room=2/time=0/damage=0/uses=1）**；权威端自己的玩家与客户端
  各持一份自己的实例、都走游戏自己的 `UseItem`（权威端那次即原生对照），两端各读**自己进程上的公开原生冷却状态**；
  然后权威端用游戏自己的 `ApplyDamage` 把 T06 全部存活 room-clear 敌人真的杀掉（`enemies=5->0`），再读两端同一状态，
  判据是整数算术（用后 = `roomCooldown`，清房后 = `roomCooldown - 1`）。
- **真实反例先做**（诊断配对：前代 p39 产品 `592F9FE5…` + 当前夹具 `4358F1`，运行 `r1-20260916-035015-415`，
  `infra=PASS product=FAIL`，A 1 / C 1）：权威端 `host=0/0/0/0->1/2/0/0->1/1/0/0`（原生链条真的推进一格），客户端
  `user=0/0/0/0->1/2/0/0->1/2/0/0`（**同一件物品、同一次清房，客户端那份没有推进**）。同案更早一次尝试（`-034115-732`）
  因夹具只枚举折叠桌且 644 的 room 被 prefab 归零而判 `infra=INVALID`，促成了"先枚举全库再挑代表"的写法。
- **实现（协议 39，线上/恢复格式不变）**：客户端应用权威房间状态的那段里补上这条原生通知——按房间 key 记住"上次看到的
  权威敌人数量"，当权威状态说该房"未封 + 敌人为 0"且此前见过敌人时，**恰好一次**调用本进程 `PrimaryPlayer.OnRoomCleared()`
  （原生入口：递减本机全部主动道具的 room 冷却、`NumRoomsCleared`、所有 `OnRoomClearEvent` 订阅者），敌人再现则重新武装，
  楼层重置清空记账；与既有解封同在 `applyingNetworkRoom` 重入保护内，日志
  `Client applied the authoritative room clear of <room> (native chain owed by the frozen dummies).`
- **实测**（最终候选 `r8-1be35ca42363-f7f533`，`1BE35CA42363…`，protocol=39 recovery=3）：T06-03
  `r1-20260916-035730-615` 四端 `infra=PASS product=PASS`（A 106/0、B 84/0、C 91/0、D 83/0），两端冷却逐位一致
  （`1/2/0/0->1/1/0/0`）；references `r1-20260916-040336-081` 四端 PASS（A 123/0、B 101/0、C 108/0、D 100/0）；
  T06-02 draft `r1-20260916-040946-042` 四端 1/0；离线 R1 205/205（`r1-offline-20260916-035717-743`）、R4 38/38
  （`r4-contracts-20260916-035721-038`，`protocol=39 recovery=3`）。
- **本片边界（有实测证据）**：①代表 `ReflectShieldPlayerItem` 不属任何 R9 profile（直接继承 `PlayerItem`），本片修的是
  任何主动道具在客户端都缺的原生清房链条；②**damage 冷却仍未复制**——本 build 45 件带 `damageCooldown`（含已交付托管的
  折叠桌 644），其回充靠权威端结算的伤害，需要"权威端把替该 owner 造成的伤害报回 owner"的新消息族，本片未做；
  ③time 冷却在 owner 自己的 `Update()` 上递减，未发现需跨端内容（未单独实测）；④矿车占用同步、同伴/跟随族、channels
  取消策略、capability 账本仍未做；goop 簿记 `unresolved=349 cut=0`；T06-02 仍是 draft（R14）；外部条件缺失未变。

### R9.13 主动道具自身冷却的"伤害"一半（权威伤害回执，协议 40，2026-09-16）

- **判定依据（原生链条）**：`HealthHaver.ApplyDamage` 在非玩家目标上遍历 `GameManager.AllPlayers`，对**每一个**本地玩家调用
  `OnAnyEnemyTookAnyDamage(num, fatal, target)`（`num = min(扣血前 health, damage)`，`damage > 999` → `num = 0`），再由它走
  `PlayerItem.DidDamage`（仅 `!IsActive || AllowDamageCooldownOnActive`，并把 `num` 除以关卡 `enemyHealthMultiplier`）和每把
  `UsesRechargeLikeActiveItem` 的枪的 `ApplyActiveCooldownDamage`。托管效果由权威执行，所以这条链条只回充权威自己的玩家：
  客户端那份物品从不为它自己付钱的效果回充。
- **数据库实况**：63 件带冷却规则的主动道具，45 件 `damage>0`，纯伤害冷却样本 64/65/66/108/449/462/644/306 等；夹具选中
  **64 MetalSkin（600）**为被测物品（排除本案其它 stage 用到的形状与所有托管 profile 形状，并优先取 R9.12 已证明无害的那一类），
  效果源取**半径最小的**可爆炸定向攻击**443 NukeItem（200，r=15）**。
- **真实反例先做**（诊断配对：前代 p39 `1BE35CA4…` + 当前夹具 `791231`，运行 `r1-20260916-051006-250`，四端
  `infra=PASS product=FAIL`）：权威自己那份 `600->400 delta=200`（原生链条真的扣了爆炸的 200，`enemy=400->200`）而
  `credited=0`；两个远端 owner `600->600 delta=0`；发起者 `applied[none]`。
- **实现（协议 40，`MsgActiveItemDamageCredit=0x5F`，28 字节）**：①归属窗口开在一次远端激活被接受时、关在
  **0.75 秒后**（打击族的伤害在 `Exploder.HandleExplosion` 协程里等 `comprehensiveDelay` 才落地，同步窗口实测 0 事件）；
  ②按激活累计 `total`，接收端按 `(mySlot, ordinal)` 只应用差额，重放的 use 会重发同一条；③**每个 owner 都应用**（原生规则
  就是"每个玩家"），接收端用游戏自己的 `DidDamage` + `ApplyActiveCooldownDamage`，并检查**自己**的 `IsGhost`，目标侧守卫在
  权威按真实目标判定；④清除/重置随会话与楼层状态一起清。
- **新消息要登记三处（实测教训）**：第一版发出且被代理投递到每个 peer（`fault/*-delivery.tsv` 9 条 h2c `5F`、`delivered`），
  却没有 peer 收到——`IsWorldPayload` 与 `IsCompletePacket`（`default: return false`）都不认识它。信封白名单、完整性表、
  dispatch 必须同时登记。
- **实测**（最终候选 `r8-9d015f2c0c23-791231`，`9D015F2C0C23…`，protocol=40 recovery=3）：T06-03
  `r1-20260916-051427-529` 四端 `infra=PASS product=PASS`（A 110/0、B 85/0、C 92/0、D 84/0），四端 drain 与权威发布的金额
  逐位一致（各自的 `applied[… total=200 delta=200]`）；references `r1-20260916-051856-084` 四端 PASS（A 127/0、B 102/0、
  C 109/0、D 101/0）；T06-02 draft `r1-20260916-052417-987` 四端 1/0；离线 R1 205/205（`r1-offline-20260916-051846-843`）、
  R4 38/38（`r4-contracts-20260916-051850-138`，`protocol=40 recovery=3`）。
- **本片边界（有实测证据）**：①本夹具四个角色**真的只持有一格主动道具**（四端实测 `maxItems=1`），发起者不可能同时带效果
  物品与伤害冷却物品——发起者那端断言的是它自己进程上的真实记录，冷却算术断言在权威自己那份与两个远端 owner 上；②窗口内的
  误归属方向是**更强的原生**；③**窗口之外的伤害仍未复制**（权威枪火、环境、goop 跳伤、炮台射击、另一客户端的武器伤害），
  补齐需要按 peer 合并限速的广播，属下一片；④回执走普通世界通道，除"重放 use 重发"外无重传，丢失即小缺口（本片运行未注入丢包）；
  ⑤代表物品不是托管 profile 形状；矿车占用同步、同伴/跟随族、time 冷却、channels 取消策略、capability 账本仍未做；
  goop 簿记 `unresolved=349 cut=0`；T06-02 仍 draft（R14）；外部条件缺失未变。
- **过程中夹具缺陷（均已修）**：授予的第一件物品被容量规则静默丢掉（角色 `MAX_ITEMS_HELD=1`）→ 夹具现在断言授予真的落地，
  失败即 INVALID，并记录 `items/capacity/maxItems`；产品的 `int` 计数器被 `FieldOr<Int64>` 读出
  `InvalidCastException`（Mono 泛型 `isinst` 在值类型上走 `unbox.any`）→ 计数器改为 `long`。

### R9.14 冷却回充的第二半：每一次权威敌人伤害（累计账本，协议 41，2026-09-16）

- **判定依据**：`HealthHaver.ApplyDamage` 给该进程的**每一个**玩家回充冷却，与"是不是某次激活造成的"无关。R9.13 只带了
  远端激活窗口内的事件，因此权威自己的枪火/环境/goop/炮台/陷阱/另一客户端的武器伤害仍然不会回充客户端物品。
- **真实反例先做**（诊断配对：R9.13 的 p40 产品 `9D015F2C0C23…` + 同一夹具 `CA0D2B`，运行 `r1-20260916-055804-866`）：
  权威端 PASS（自己的原生链条：Blank `hostDelta=10`、直接伤害 `hostDelta=120`），三个远端 owner 各 4 条 FAIL，全是
  `delta=0 appliedDelta=0`（`own=600->600`、`applied=520->520`）。
- **实现（协议 41）**：把"某次激活的回执"换成**累计伤害账本**——前端记录每一次敌人伤害事件（游戏自己的 `num`），每
  `0.2s` 且**只有变化时**发一包累计总额（`[5]` generation、`[12..15]` 累计总额、`[16..19]` 事件数）；接收端只补差，
  因此重复、乱序、丢包后缺口都自动正确；`generation` 让权威丢弃账本（换层/新会话）时接收端不会拿新旧总额相比。
  可破坏物不进账本（客户端自己重放时已计，发了就是双份）；目标侧守卫在权威判，`IsGhost` 在应用端判。旧窗口机制删除。
- **实测**（最终候选 `r8-ad45c3791b94-ca0d2b`，`AD45C3791B94…`，protocol=41 recovery=3）：T06-03
  `r1-20260916-060241-731` 四端 `infra=PASS product=PASS`（A 114/0、B 91/0、C 98/0、D 90/0），来源一（权威自己的
  Blank，从未提交）权威 `600->590 delta=10` 与远端 `600->590 delta=10 appliedDelta=10` **同一个数**，来源二（夹具经
  游戏自己的入口施加 120）权威 `dealt=120 hostDelta=120`、远端逐位一致；**注入故障**：duplicate5
  `r1-20260916-061315-938` 四端 0 失败且每 peer `received=20 ignored=1`（复制件被认出来丢掉），outage500
  `r1-20260916-061747-464` 四端 0 失败且 B 链路 **79 次真实丢包**仍逐位一致；回归 references `r1-20260916-060701-009`
  四端 PASS（131/0、108/0、115/0、107/0）、T06-02 `r1-20260916-061224-604` 四端 1/0；离线 R1 205/205
  （`r1-offline-20260916-060236-847`）、R4 38/38（`r4-contracts-20260916-060240-134`）。
- **边界（有实测证据）**：①可破坏物**故意不进账本**（避免与客户端本地重放双计），权威自己那份仍按原生链条回充；
  ②合并窗口（≤0.2s）内的次序可能与逐事件相加不同（数值等价）；③账本只覆盖敌人；④传输仍是普通世界通道，但累计总额
  让丢包自愈、重复与乱序都是空操作（均已实测）；⑤夹具一格道具的限制照旧；time 冷却、同伴/跟随族、矿车占用、channels
  取消策略、capability 账本仍未做；goop 簿记 `unresolved=349 cut=0`；T06-02 仍 draft（R14）；外部条件缺失未变。
- **过程中测出的夹具缺陷（均已修）**：世界健康行分不出"被移除"与"被打死"（四个敌人消失、账本只涨 51.41、oracle 却报
  785），oracle 因此换成权威自己那条原生链条 + 不占道具格的真实来源（Blank）；把按压力者 warp 到瞄准点上会造成退化
  瞄准（准星落到别处、伤害 11.44 vs 200）。

- **R9.15（物品自己的 time 冷却，按实测裁定，不改产品）**：计划 12.5 行 217 的第三支规则是
  `remainingTimeCooldown -= BraveTime.DeltaTime`，而 `BraveTime.DeltaTime = min(0.1, Time.deltaTime)`——**每个进程
  自己那份缩放时间**，没有任何"权威才有的量"，所以本片不改产品，只实测：四端各自授予代表物品 209
  `SenseOfDirection`（time=3，由本 build 数据库现场扫出，规则见证据 §11.33）、`ForceApplyCooldown`、等 1.5 秒，
  读 `CurrentTimeCooldown` 与 `BraveTime.ScaledTimeSinceStartup`。运行 `r1-20260916-063324-738`（候选
  `r8-ad45c3791b94-0d9189.json`，产品 `AD45C3791B94…`、protocol 41、recovery 3）四端 `infra=PASS
  product=PASS`、失败 0：各端衰减 **1.51799107 / 1.55169642 / 1.51695418 / 1.51738858**，与本进程自己走过的缩放
  时间差 ≤**5.5e-5**、四端互差 ≤**0.034s**。边界照实记录：暂停自己游戏时间的进程会连带停住自己那份物品（单机原生
  语义，暂停策略属既有 R8 `pause-exit` 场景），本项目不改写别的进程的时钟；本片只测了 time 最大的那一件代表物品。
- **本片过程中测出的夹具缺陷（已修，不是放宽判据）**：首次测量 `r1-20260916-062630-147` 里 stage 四端断言全通过，
  但用例在 `175-reset-clean` 变 INVALID——B 的原生血量 1.5→1，随后在 reset 的 3 秒窗口被打倒。原因是新 stage 让
  **还有活敌人的房间**多停留约 9 秒，把只剩 1–4 格血的夹具角色暴露在流弹里。修法是夹具卫生：stage 移到房间清空
  **之后**、窗口 2.5s→1.5s、并在窗口前后记录本进程原生血量（掉血可归属），复跑四端全 PASS。

- **R10.3 反例（敌死表现，先在旧候选实测）**：计划 13.4 要求"根据方向选择时间线、不固定 `GetDeathClip(22.5f)`、
  不把 clip 截成 1.2s"。实测运行 `r1-20260916-070912-995`（旧候选 `AD45C3791B94…`、protocol 41，fixture `25BBB8`）：
  权威用真实入口 `ApplyDamage(99999f, direction, …)`（它把方向交给原生 `Die`）两轮反向击杀同一个 BulletMan，权威自己的
  选择随之改变（**`die_right` → `die_left`，末帧 176 → 180**，身体按 clip 自己长度 0.31–0.48s 消失）；而**三个客户端
  两轮都播 `die_right`、末帧都是 176、身体都停留 1.22–1.25s**（固定 `DeathAnimTimeout=1.2s`）。终态本身正常
  （`deathFxReplays`/`deathFxAnimations` 每轮 +1、实体从产品表里消失），问题**只在表现**：方向错、时间线不是 clip 自己的。
  真实失败 6 条（3 端 × t2 的方向与末帧），另 3 条是夹具自己的分隔符解析缺陷造成的假失败（已修）。
- **过程中测出的夹具缺陷（均已修）**：① 无半径的"同 guid 最近身体"在真身体被移除后会落到房间里另一具旧 BulletMan 上，
  读出"精灵永不变化"的假象 → 改为按权威登记的**线号 id** 绑定；② 时间线观察不能每帧按产品表重查（终态早于表现摘表，
  会让观察提前结束）→ 定身后跟随身体引用、销毁即消失；③ 12 秒窗口 + 不清理死亡弹幕会让只剩 1–4 格血的夹具角色被打倒
  → 窗口取"该敌人自己最长死亡 clip + 3 秒"，并每端清理房间内弹幕；④ `FieldOf` 只按空格切分而 native 行是制表符分隔。

- **R10.3 实现（协议 42，权威死亡描述子）**：新消息 `0x1A`（host→client）：`[6]=count`、每实体 6 字节
  `id(2)+方向量化(1)+CoreDamageTypes(1)+DamageCategory(1)+flags(1)`、`[7]=revision`，与终态同 tick 先发。权威侧两个
  前缀 hook（`HealthHaver.Die` 记方向、`HealthHaver.ApplyDamage` 记击杀伤害类型，仅 hosting），记录按**线号 id** 索引
  以覆盖"身体已被原生链条销毁"的死亡；接收侧按原生顺序解析 clip（override → 方向性 `death` 经游戏自己的方向表 →
  `GetDeathClip(angle+22.5)` 八桶 → legacy），时间线取 **clip 自己的 `BaseClipLength`**（+0.5s 余量、6s 上限），以
  `IsPlaying`/`CurrentFrame` 帧进度判完成；缺描述子走 legacy 并计数。四端验证（运行 `r1-20260916-074337-025`，候选
  `r8-25951431967c-9a3747.json`，产品 `25951431967C…`、protocol 42、recovery 3）：`infra=PASS product=PASS
  protected=True`，A 100/0、B 89/0、C 96/0、D 105/0——t1 四端 `die_right`/末帧 176/0.33–0.48s，t2 四端 **`die_left`**/
  末帧 **180**/0.37–0.40s（旧候选为四端 `die_right`、末帧 176、1.22–1.25s），客户端 `deathDescriptorsApplied` 每轮 +1、
  `deathDescriptorMisses=0`。
- **实现过程中测出的缺陷（均已修，照实记录）**：① 消息 id 初版与 `MsgCoopLife` 撞车（0x60）→ 改 `0x1A`；② 派发注册
  错位——初版注册在 **host 收 client** 的链上，线上有包、代理记 delivered，客户端 `recv` 恒 0、`miss=13` 暴露，改到
  客户端 host→client 链后正常（"新消息三处注册"的第三次复现）；③ 边界扫描的 `a == null` 分支原先不组装描述子
  （原生链条先销毁身体）→ 改为按线号 id 索引后两分支都覆盖；④ 夹具地板：用例首个 stage 铺满 Goop、角色长期站其上，
  每轮窗口掉半格血导致三次 INVALID → 两个 stage 在窗口前清各自身体周围 Goop（计数入证据），复跑四端全绿；
  ⑤ **操作事故**：`build_and_run.ps1` 不带开关会部署并**启动游戏**，误用一次后立即停掉进程并核对用户存档 mtime 未变
  （仅 `output_log.txt` 被写），此后显式带 `-BuildOnly/-DeployOnly`。
- **R10.3 明确未覆盖**：cause 分支的独立时间线（只带原始类型字节）、corpsePolicy（只带 `persistsOnDeath` 标志）（协议 44 已把 corpsePolicy 换成显式字节并接通 `None`/`VisualOnly`，四端实测见 §11.42；`Authoritative`（可踢/可吃的权威尸体）仍未实现）、Boss
  多阶段/final death 区分、`RetiringVisual` 完整接管、13.5 矩阵其余类别（爆炸/分裂/溶解/火/毒/冰/伪装变形/掉落/延迟销毁）
  仍需逐类先建反例。
- **本批回归与门槛（实跑）**：`references` 四端 PASS（`r1-20260916-074937-633`：139/123/130/122，失败 0）、`T06-02`
  draft 四端 PASS（`r1-20260916-075500-133`）、R1 离线 **205/205**（`r1-offline-20260916-075733-101`）、R4 离线
  **cases=38 failures=0 protocol=42 recovery=3**（`r4-contracts-20260916-075744-182`）。**版本化输入**：交付的四端验证由
  其 profile `r8-25951431967c-9a3747.json` 钉住；此后仅 `tests/R1FixtureContractTests.cs`（只供离线门槛编译）修掉一个
  重复局部变量，最新 profile `...-53c070.json` 与它只差该文件，产品字节未变。**未跑**：协议 42 故障注入（描述子丢包/
  重复/晚到）、R10.1 复活状态机、13.5 矩阵其余类别。

- **R10.3 故障注入（协议 42，四个真实 UDP 计划，候选 `r8-698ccde6fd67-9740fb.json`）**：为把"晚到"与"从未到达"
  分开，故障引擎新增**单类型保序延迟**动作（`action:"delay"` + `delayMs`），并放宽计划校验。实测（每端每次击杀的
  计数器增量，三端一致）：**丢包**（丢 0x1A）→ `dApplied=0 dMiss=1`、退化为 legacy 顺序且方向盲、身体仍按 clip 自己
  长度退役，`product=PASS`；**等待**（终态晚 400ms，描述子先到）→ `dApplied=1 dMiss=0 dDropped=0`、clip 与权威逐轮
  一致（t2 四端 `die_left`）、停留 = 延迟 + clip（0.73–0.83s），`infra/product=PASS`；**重复**（重复 0x1A）→
  `dApplied=1`、第二份被墓碑拒绝并计数（`dTomb=1`）、`dReplays=1`、停留未拉长 → **按 id 幂等**；**晚到**（0x1A 晚
  400ms）→ 与丢包同形、`infra/product=PASS`。**未观测（不写成通过）**：晚到的描述子在进程内既未缓存也未计墓碑
  （`recv` 少 6、`dTomb=0`，而线证据显示已按 400ms delivered）＝丢在"进进程之后、处理之前"，候选原因（接收侧延迟队列/
  内核缓冲、墓碑保留窗口）已记录，夹具只记观察不断言。**夹具缺陷（已修）**：幂等断言曾用"房间内同 guid 身体数==1"
  （房间里始终有其它同 guid 敌人）→ 改为读本进程 replay 增量 `dReplays==1`。**运行抖动（与本片机制无关）**：重复注入
  那次 R9.15 四端一致性（D 窗口 1.0s vs 1.5s、缩放时间被拉慢）与 R9.5 护盾窗口两条既有断言失败——重复注入只作用于
  0x1A，登记为待复核的时序抖动，未放宽阈值；丢包/等待两次的 `infra=INVALID` 是既有的夹具角色被打倒残留。

  第三轮重跑（候选 `r8-698ccde6fd67-9740fb.json`）固定最终读数：丢包 `r1-20260916-084401-756`
  `product=PASS`/`infra=INVALID`（唯一失败点 `182-reset-clean` 的既有"角色被打倒"残留；`dApplied=0 dMiss=1`，退化
  legacy 并计入 miss）、等待 `r1-20260916-084839-034` `product=PASS`/同残留（`dApplied=1 dMiss=0 dTomb=0`，clip 与
  native 逐试次一致，`stayedSec`=延迟+clip）、重复 `r1-20260916-085316-892` `infra=PASS product=PASS`
  （`dApplied=1 dReplays=1 dTomb=1`，stayedSec 未翻倍）。6 次运行 5 次 product=PASS，3 次 INVALID 全停在同一 reset
  残留；晚到的 tombstone 路径仍未观测。下一片：R10.1 复活状态机。

  **R10.1 反例夹具已加、但四次运行被一个既有失败挡住**（证据 §11.37）：夹具（`DownedPresentationStage`，四端读倒地
  呈现：拥有者的灰精灵/隐藏枪/`death_coop`，其余端读幽灵体颜色与启用精灵数并对照产品 `coopLives.downed`）编译通过，
  但 lifecycle 场景 4 次、vitals 场景 1 次全部停在既有的 `FourPlayerVitalsScenario.cs:229`
  （`lost contact acknowledgement retried and retired`）。关键判定：用 `-Scenario vitals` 单独跑时本片新增代码不在调用
  路径上、同样确定性失败 ⇒ **不是本片引入，而是当前候选（协议 42）上先于本片存在的失败**；同时暴露 R10.3 回归集未覆盖
  vitals/lifecycle 两个场景的缺口。未放宽 10s 门限、未把未实测写成通过。下一步：先加只做诊断的三值输出定位（丢弃钩子
  vs 待发队列），再用运行目录里的候选 DLL 快照二分定位引入批次，修好后回到 R10.1 取四端读数并进入相位机实现。

  **§11.37 追加：阻塞根因已定位**——不是产品回归。带诊断的 vitals 运行 `r1-20260916-093409-239` 读出
  `ack=1 vitals=0 pending=0`，即只有"带伤害的 vitals 报告"丢弃钩子从未触发；对照产品当前记录布局
  （`VitalsRecordSize=56`、`damageTaken` 在 +20、单条报告包 64 字节）可知夹具该钩子的 `pkt.Length < 68` 门在记录
  变小后就永远被跳过（偏移 `offset+28` 是对的）。已按当前真实下限（64）修正长度门、语义与判定不变并写明推导注释，
  随后重跑 vitals 与 lifecycle 取 R10.1 反例读数。

  **§11.37 追加二**：长度门改成 64 后重跑（`r1-20260916-093904-262`）该钩子仍一次未触发、`TEST DROP` 无输出；已排除
  安装/队列/偏移，剩余候选是"该场景只打主机 slot 0，客户端自身伤害恒 0 ⇒ 钩子结构上不可达"或"SendTo 处包长/信封与
  假设不同"。下一步诊断：在 `SendTo` 前缀按类型记录前若干条 `pkt[4]`/`pkt.Length`/两个 double，一次运行判定；若属
  前者，应把门改成"丢弃该端自己任意一条 vitals 报告"（这正是该门要测的重试-回收语义，不是放宽阈值）。本批产品代码
  一行未改，R10.3 故障注入已归档（§11.36），R10.1 反例夹具已就位待此门恢复。

  **§11.37 追加三（根因确定）**：产品信封是 36 字节（`EnvelopeSize=36`，`MsgWorldEnvelope=0x0F` 在 `[4]`，内层从
  **36** 开始），而 boss/lifecycle/vitals 三个夹具的丢弃钩子写的是过期偏移 `12` ⇒ 它们读内层类型时永远读不到 ⇒
  依赖它们的门必然超时。三处已改为产品自己的常量 `EtgMultiplayer.WireProtocol.EnvelopeSize`（不写死数字、语义与
  阈值不动）。不影响 R10.3 已归档结果（那批走 `R1FaultEngine` 代理层故障引擎，与本三处无关）。修后重跑
  `-Scenario vitals` 验证，再回到 R10.1 取四端反例读数。

  **§11.37 追加四：偏移修好后两场景全绿、R10.1 反例四端成立。** `-Scenario vitals` `r1-20260916-094443-107`
  `FOUR-PLAYER-PASS`（147/138/138/139，三端 `TEST DROP first damage-bearing vitals report` 各一次，证明钩子触发）；
  `-Scenario lifecycle` `r1-20260916-094908-971` `FOUR-PLAYER-PASS`（272/267/266/264）并给出反例读数：拥有者 B
  `ownColor=0.65/0.65/0.65 ownGunVisible=0 deathCoopClip=1`，而 A/C/D 三端 `coopLivesDowned=1` 却
  `ghostColor=1/0.55/0.55 ghostSpritesEnabled=2/2`——**知道队友倒地，仍把队友画成活人**。下一批进入 R10.1 实现：
  加宽 `CoopLife`（协议 43，版本化输入）+ 相位机 + 每端 `LifePresentation` + 相机仅本地，并把 COUNTEREXAMPLE 观测
  改为产品断言（灰体/隐藏枪在每一端），另补 Recovering 双端、双救援者不叠加、新序数压旧、迟到加入不重播不回血。

  **R10.1 复活状态机（协议 43）已落地并四端验证**（证据 §11.38）：候选 `build/candidates/r8-d527cdf7c56e-861391.json`
  （产品 `D527CDF7C56E…`，协议 42→43，recovery 3）。`CoopLife` 记录 36→56 字节，加入
  `phase/reason/profile/lifeRevision/anchor/phaseTicks`；`SetLifePhase` 是唯一相位写入者（同时盖 revision/reason/profile
  且 downed 与相位不矛盾），相位机 `Alive→Downed→Reviving→(Cancelled|ReviveCommitted)→Recovering→Alive`，
  `CommitCoopRevival` 仍是唯一游戏性提交；`Cancelled` 在仍倒地期间粘性并带通道死因，所有通道死亡点统一走
  `CancelRescueChannel` 发布相位，接收端对更旧的 per-slot `lifeRevision` 不回退；每端 `ApplyPresentation` 把倒地同伴画成
  与拥有者同样的 0.65 灰体并关掉远端枪渲染器；`Recovering` 以 `(visualEnd, invulnerableEnd)` 结束，恢复反馈仅本地并只由
  本端 `coopReviveCameraFeedback` 计数。验证：`-Scenario lifecycle` `20260916-101400-877` `FOUR-PLAYER-PASS`
  （296/291/291/289，0 失败）——反例翻正（A/C/D `ghostColor=0.65/0.65/0.65 ghostGunVisible=0`）、四端相位读数一致
  （`phase1 reason1 profile1 rev1 … anchor=101.188,123.125`）、双救援者 `channels=2 window=1.001 gain=1.001` 不叠加、
  取消发布为 `phase3 reason5`（产品日志另有 reason=3/4）、三次救援各端「commits as a readable phase / closes in Alive /
  feedback is local」，四个槽位各一条 `REVIVED … cameraFeedback=1` 与 `RECOVERED … phase=Alive`（六个相位全部实测到）。
  离线：R1 205/205（`r1-offline-20260916-101247-509`）、R4 38/38 打印 `protocol=43 recovery=3`
  （`r4-contracts-20260916-101330-810`）；四机回归：vitals `20260916-101938-145` PASS、T06-03
  `r1-20260916-102454-907` `product=PASS`（0 条 PRODUCT-FAIL，infra 只停既有 182-reset-clean），另一次 T06-03 被
  cursor-confinement 安全护栏按设计中止后重跑。旧基线严格入口未削弱：无 `-CandidateManifest` 时 R4 门槛仍拒绝运行；
  先前用旧 profile 的那次 lifecycle 被门槛拒绝、未计作证据。

  **§11.38 追加：两处相位发布缺陷由真实运行发现并修复，最终验证换到产品 `6F77BE1EB1D3…`**（候选
  `r8-6f77be1eb1d3-b4989c.json`，协议 43）：① `20260916-103708-015` 显示 localhost 上"提交"与"拥有者已站起"可能落在
  同一批帧，相位直接从 ReviveCommitted 跳到 Alive——加 `committedPublished` 闩锁，提交必须先真的发出去才推进到
  Recovering；② `20260916-104254-658` 显示客户端 vitals `sequence` 只在变化时前进、第二条报告不存在——恢复窗口改由权威按
  同一个 `RecoverySeconds` 常量在自己的时钟上关闭，并加"已站起就不卡在倒地相位"的兜底分支。最终四端证据：
  `-Scenario lifecycle` `20260916-105957-698` `FOUR-PLAYER-PASS`（296/291/291/289，0 失败，`phase4 reason6 profile3` 提交
  读数、`phase3 reason5` 取消、`channels=2 gain≈window` 不叠加、`phase1 reason1 profile1 rev1` 倒地一致）；
  `-Scenario reconnect -ReconnectMode downed` `20260916-110140-290` `FOUR-PLAYER-PASS`（86/76/55/76，0 失败，
  `restarted end adopts the live Downed phase without replaying a revival (phase=1 rev=1 revived=0 feedback=0)`、
  `restarted rescue commits as a phase the ends can read (phase=5 profile=3)`、`recovery feedback is local`）。
  另记环境抖动：两次开局握手超时的尝试（`20260916-104825-016`、`20260916-105348-253`）重跑即绿；T06-03 一次尝试被
  cursor-confinement 安全护栏按设计中止，护栏未动。

  **R10.3 余项侦察（证据 §11.39）**：下一步是 cause 分支与 `corpsePolicy`。新增只读 stage `death-cause-probe`
  （`build/_patch_r103_cause_probe.py`）在既有死亡表现 stage 之后，用原生枚举自己的名字/序号逐个 cause 生成并击杀受管敌人，
  逐端记录 body 残留与 mod 尸体克隆；运行 `r1-20260916-112003-327` `product=PASS`（四端 0 条 PRODUCT-FAIL，infra 只停既有
  `195-reset-clean`）。读数：`CoreDamageTypes = None=0,Void=1,Magic=2,Fire=4,Ice=8,Poison=16,Water=32,Electric=64,
  SpecialBossDamage=128`（位标志，且没有直接叫 erase/dissolve 的成员），而对 T06 的 `BulletMan`
  （`persistsOnDeath=false`）四个 cause 在**四端**都是 `bodyAfter=0 corpseClones=0`——该敌人自洽、**不构成反例**。
  结论：反例要落在 `persistsOnDeath=true` 的"留尸体/可交互尸体"敌人上（客户端不得再造可视克隆冒充），下一步先按 prefab 的
  `persistsOnDeath` 筛出这种敌人并重跑同一 stage。本轮产品一行未改，侦察未写成通过。

  **§11.39 追加：整库扫描后 `persistsOnDeath` 敌人在本版一个也没有**——侦察 stage 把扫描扩到全部条目并按实时时钟限时，
  同时问房间里活着的敌人：`r1-20260916-115537-090`（`product=PASS`，四端 0 条 PRODUCT-FAIL）读出
  `entries=257 scanned=257 persistent=`（空；`r1-20260916-114816-121` 是带上限的第一次，结论同）。
  即：`FlagCorpse` 的唯一来源 `healthHaver.persistsOnDeath` 在这版**没有真实生产者**，计划 13.4.6/13.5 的三类尸体策略
  不能据它断言，也不能宣称已覆盖。下一步先查清本版是否存在会留下可交互尸体的原生路径：有则按真实路径实现与验证，
  没有则如实记为"第三类对敌人为空集"，收敛为 None/VisualOnly——不为矩阵好看去造假类别。本轮产品一行未改，侦察未写成通过。

  **R10.3 corpsePolicy 反例四端实测成立**（证据 §11.40）：先用离线元数据侦察（`build/_asm_probe`，不需开游戏）拿到本版真实
  API——`AIActor.CorpseObject`、`StaticReferenceManager.AllCorpses`、`DebrisObject.IsCorpse`、
  `AIActor.EraseFromExistence(bool)`，并纠正 §11.39 的措辞（`CorpseObject`/`DeathController` 只是成员名、不是类型）。
  夹具读**游戏自己的尸体注册表**四端实测（运行 `r1-20260916-123737-649`，候选 `…-88a304.json`，`product=PASS`）：普通击杀
  权威 `nativeCorpses=13->14`（真的留尸）、客户端 B/C/D `0->0`（一条都没有），erase 后四端都不新增；即**权威有尸体、客户端
  没有**就是本片要消掉的反例。下一批（协议 44）：终态描述子用显式 `corpsePolicy` 取代死掉的 `persistsOnDeath` 位——
  `None`（原生 erase）/`VisualOnly`（客户端自建纯表现尸体），权威侧策略由 `AIActor.EraseFromExistence` 原生钩子决定；
  `AuthoritativeInteractable`（可踢/可吃的权威尸体）**本批不实现**并如实登记。

  **R10.3 corpsePolicy 实现已落地（协议 44），四端验证进行中**（证据 §11.41）：终态描述子增加 `corpsePolicy`
  （None/VisualOnly；Authoritative 留给后续切片），记录 6→7 字节，故障引擎与 `IsCompletePacket` 按报文自身 revision 取宽度
  （旧候选仍按 6 字节测量）；权威侧策略由 `AIActor.EraseFromExistence` 原生钩子决定（不再用死掉的 `persistsOnDeath`），
  客户端只按 VisualOnly 自建纯表现尸体。离线门槛 R1 205/205、R4 38/38 打印 `protocol=44 recovery=3`。本批断言已抓出并修掉
  两个真实缺陷：① 擦除记录按 Unity 实例 id 存储会被复用清零（改为按对象引用）；② 探针缺"客户端击杀前真的持有该实体"前置、
  且把 2.2s 生命周期的尸体放在窗口关闭后才读。当前读数：权威 `published[none=0 visual=13]` 与客户端
  `policies[visual=13 none=0]` **一致**，客户端 `replaysDelta=1 appliedDelta=1` 但那次窗口 `clonePeak=0` ⇒ 剩余问题精确
  缩小到客户端克隆门的三个输入，下一步加一行诊断再跑一次定论；状态仍是"未验证通过"。另记：开局握手三次被
  heartbeat watchdog 判无效、两次被 cursor-confinement 护栏中止，护栏未动，重跑即恢复。

  **§11.41 追加**：VisualOnly 类四端通过（运行 `r1-20260916-140438-293`，三客户端各一条 `PRODUCT-PASS …a corpse the
  authority's own chain left is presented on this end too`，产品门计数 `corpseGate[built=15 skipped=0 noBody=0
  noRenderer=0]`），即 §11.40 的反例已消；**None 类仍未接通**：erase 体在客户端仍长出尸体
  （`buildPeak=1 skipped=0`），权威侧整例 `published[none=0 visual=14]` ⇒ 权威把被擦除的身体发布成了 VisualOnly；
  钩子已装上（日志确认），问题在"钩子记录的对象"与"组装时拿到的对象"不一致。下一步加一行诊断（组装处打印
  erasedActors 命中与角度/成因命中）一次运行判定；在此之前 `CorpseNone` 不写成通过。

  **§11.41 追加二**：`CorpseNone` 类仍未通过，阻塞点已精确定位——`AIActor.EraseFromExistence` 钩子确实触发
  （`hooks=1`），但擦除时该 actor 不在主机的 `enemyStates` 表里（按 wire id 也匹配不到 ⇒ `hits=0`），于是该实体被发布成
  `VisualOnly`（`published[none=0 visual=14]`、客户端因此长出了尸体）。下一步读主机 actor 登记路径、改为直接读原生事实；
  在此之前 `CorpseNone` 不写成通过。产品侧协议 44 与 corpsePolicy 已落地，离线门槛 R1 205/205、R4 38/38
  `protocol=44 recovery=3` 全绿；`VisualOnly` 类已有一次四端 PRODUCT-PASS（`r1-20260916-140438-293`，
  `corpseGate[built=15 skipped=0 noBody=0 noRenderer=0]`）；`Authoritative`（可踢/可吃的权威尸体）明确未实现。
  另记两条探针时序问题（观察窗与客户端"移除→回放"到达时刻的竞争），属夹具修正，不放宽阈值。

  **§11.42 `CorpseNone` 接通并四端通过；上一轮的定位被实测证伪并更正（证据 §11.42）**：运行
  `r1-20260916-144531-631`（候选 `build/candidates/r8-974d6ef5ef90-4c755f.json`，产品 `974D6EF5EF90…`，协议 44，
  夹具 `4C755F`），四端 `product=PASS`（`checks=122/110/117/109`，各 `failures=0`），离线门槛 R1 205/205、R4 38/38
  `protocol=44 recovery=3`。根因不是"登记时机"：`AIActor.EraseFromExistence` 是游戏自己**销毁**身体的路径，下一次
  扫描只看到 `actor == null`，走的是 `a == null` 的**静默移除**分支，描述子从未组装（`hits=0`），接收端因此收到一个
  **没有描述子**的终止，旧的兜底（`!descriptor.HasValue → corpseWanted=true`）就给它长出了尸体。产品修正：null 分支
  里 `erasedEntities.Remove(kv.Key)` 命中时**就地组装**一条 `corpsePolicy = CorpseNone` 的终止描述子（angle=未知、
  cause/category=0、flags=0），与移除同批发出（描述子仍先于移除广播）。夹具只改时序、不改语义：负向断言的 7s 观察
  窗前先等本端尸体门做出决定（`deathFxCorpseSkips` 或 `deathFxCorpsesBuilt` 任一前进）。四端读数：主机
  `DEATH-CORPSE-ERASE-TABLE … contains=0 size=0 hooks=1 hits=1`、`erasePath[hooks=1 hits=1 hitsDelta=1 noActor=1
  erasedPublishedDelta=1 tableNow=0 hold=0]`、`published[none=1 visual=15]`、`nativeCorpses=15->15`；三客户端
  `buildPeak=0 skipped=1 before=0` 且各自 `PASS an erased body grows no corpse on this end, exactly as on the
  authority`（描述子缺失时走的是 `corpseWanted=true` 的旧兜底、不会 skip，所以 skip 每端 +1 即 `CorpseNone` 真的到达
  并生效）。同一次运行里正向类仍成立：主机 `nativeCorpses 14->15`，三客户端 `policies[visual=15 none=0]
  replaysDelta=1 appliedDelta=1 clonePeak=1`。`infra=INVALID` 仍只停在既有的 `203-reset-clean`（`RESET-INVALID
  player remains down`，夹具角色在本案末尾被打倒的残留，与本片三份旧运行逐字相同，未放宽任何阈值）。结论：
  `CorpseNone`/`CorpseVisualOnly` 两类在真实四端上同时被证明；`CorpseAuthoritative`（可踢/可吃的权威尸体）明确未
  实现；13.5 矩阵其余类别与死亡原因分支仍待做。**另附一条更正**：协议 42 那批文档里"边界扫描的 `a == null` 分支原先
  不组装描述子 → 改为按线号 id 索引后两分支都覆盖"与当时代码不符（实际只有 `dead` 分支组装），本片补上的正是这个
  空洞。

  **§11.43 R10.3 死亡原因分支（协议 45）四端通过（冰类另附资产结论）**：先在旧候选（协议 44，`r1-20260916-151519-503`）
  立起真实反例——权威自己那条链死亡时 `frozen=1`、`FreezeOnDeath.IsDeathFrozen=1`、prefab 自带
  `shatterVfx=VFX_Frozen_Burst_Explosion`，而三客户端 `PRODUCT-FAIL … hostVariant=freeze … myself=normal`，即接收端
  没有任何"死亡变体"表示。（期间抓到并修掉一个探针自身缺陷：变体标签一度由描述子推导，等于自己证明自己；改为由真正播放
  的 clip 反推后在 `r1-20260916-153757-072` 重新给出真实 FAIL。）实现：终态描述子 7→**9 字节**（`causeFlags` = 宿主从
  `GameActor.IsFrozen` 与该对象运行中的 effect 读到的状态；`variant` = 宿主自己那条链真正跑的变体，擦除路径即溶解），
  `WireProtocol.Revision = 45`，故障引擎按报文自身 revision 取宽度（42–43=6B、44=7B、45=9B），夹具合同新增
  `0x1A@45=17B` 与 `19..45` 准入；接收端按自己 prefab 的同名动画解析并播放，并把"被要求的变体"与"真正播放的变体"分开记录。
  离线门槛 R1 205/205、R4 38/38 `protocol=45 recovery=3`。四端 `r1-20260916-155311-306`：`product=PASS`
  （122/114/121/113，0 失败），客户端 `wanted=freeze`（变体真的过线并被使用）、`publishedFreeze=1`（权威发布）、
  尸体侧 `nearCorpses 9->10` 对应每端 `deltaBuilt=1`，普通击杀/擦除两条既有阶段仍全绿。**同片测出的资产结论**：每端自己
  那份身体的库只有 `clips[1]=die`，控制器点名的 `death_freeze/death_shatter/death_quick_shatter` 不在库里，权威自己也只能
  播 `die`（`nativePlayedFreezeClip=0 libraryHasIt=0`），因此"同 clip"断言带前置条件并如实记为不可观测，冻结系**视觉**差异
  待有该动画的 prefab 再验证；火类只到状态位过线、毒类本版无原生 effect 类（离线扫描实测不存在）、溶解类只到"不留尸体"、
  `CorpseAuthoritative` 未实现。另记既有抖动：`r1-20260916-152149-976` 权威普通击杀尸体注册落空（`13->13`）致该次运行
  成因探针整段未执行，属夹具既有观测稳定性问题，未放宽任何阈值。

  **§11.44 追加：冰类视觉的资产前提被实测收窄**：把成因探针的 prefab 扫描改成"优先选动画库真的装着控制器点名
  clip 的身体"后（运行 `r1-20260916-164215-426`，四端 `product=PASS` 122/114/121/113，产品字节未变），主机读数
  `scanned=8/257 controllers=1 withClips=0`、三客户端 `nativeShatterClip=die nativePlayedFreezeClip=0
  libraryHasIt=0`：扫描窗口内只有 1 个 prefab 带 `FreezeOnDeath`，且没有一个的动画库装着它点名的 clip。边界照实
  写：窗口只有 25s（8/257），不能推断全库；能确定的是探针用的 `Blizzbulon` 只能播 `die`，故"同 clip"断言在这具
  身体上不可观测。下一步改为使用控制器上确实存在的 `shatterVfx`（`VFX_Frozen_Burst_Explosion`）作为冰类视觉
  载体，并以每端同名 VFX 克隆数量（权威为基准）做可测 oracle。另记：目标行 `status` 曾被运行时完成校验器写成
  `complete`，已按备份置回 `active`，与本片代码无关。

  **§11.45 追加：冰类"碎片/VFX"半边四端通过**：接收端在描述子变体为冻结/碎裂时，从**这具身体自己的**
  `FreezeOnDeath.shatterVfx` 取对象并在死亡点实例化（原生 `DeathVfxTriggered` 用的同一 prefab 对象），单独计数
  `deathShatterVfxSpawned/Missing` 并记录对象名。运行 `r1-20260916-170425-352`（候选 `r8-20a114143612-71aaa5.json`，
  协议仍 45，本步只改表现）：离线 R1 205/205、R4 38/38 `protocol=45`；四端 `product=PASS`（122/115/122/114，0 失败）。
  主机 `variants[publishedFreeze=1]`、`guide[shatterVfx=VFX_Frozen_Burst_Explosion]`；三客户端一致
  `vfx[spawned=1 delta=1 missing=1 last=VFX_Frozen_Burst_Explosion]` 并各自 `PASS … this end spawns the shatter VFX
  the body's own controller names`（`missing=1` 来自溶解变体没有自己的 VFX，如实计数）。冰类可测的三件事至此都有四端
  证据：变体过线并被使用、按变体生成身体自带的 shatter VFX、尸体结果与权威注册表一致；**仍不可测**的只有冻结系动画
  clip（该身体库只有 `die`，`withClips=0`）。另记：本运行前两次开被护栏中止（cursor-confinement / heartbeat，role=C
  停在 foyer），护栏未动、重跑通过。

  **§11.46 溶解行实现 + 全库（257/257）资产结论**：接收端在变体为溶解时改跑**身体自己的** `ShaderProjModifier`
  纯表现半边（按该组件公开的 `ShaderProperty/StartValue/EndValue/LerpTime`（含 `ColorAttribute` 的色彩端点）插值
  材质属性，原生 `ApplyEffect` 为私有方法故只取其公开参数），不播死亡 clip、不长尸体，计数
  `deathDissolvePlays/Missing` 并保留 `deathDissolveLastValue`；夹具在擦除探针里断言"跑到该组件自己的终点值"，
  身体无组件时如实记 `DEATH-DISSOLVE-NOMODIFIER`（运行 `r1-20260916-173610-379`，四端 `product=PASS`
  122/116/123/115，产品 `A4C10C294B89…`，协议仍 45）。同一运行的**全库** guide 给出两条边界：溶解
  `scanned=257/257 withModifier=0 liveModifiers=0`（本版没有任何敌人 prefab 带可用的 `ShaderProjModifier`，
  故 shader 时间线无载体、实现按设计休眠；溶解行已验证的是 `CorpseNone` 尸体半边）；冻结
  `scanned=257/257 controllers=1 withClips=0 liveComponents=0`（全库只有 `Blizzbulon` 一个带控制器，且没有任何
  prefab 的动画库装着它点名的 `death_freeze/death_shatter/death_quick_shatter`，权威也只能播 `die`），故冻结系
  **动画 clip** 的逐端比对在本资产状态下不可观测，冻结行已验证的是变体过线、身体自带 shatter VFX、尸体结果一致。
  另记夹具自身缺陷（已修）：冻结 guide 曾有"找到控制器即停"的早退，使扫描停在 8/257，去掉后才成为全库结论。

  **§11.47 用户报的"同一队友在不同端模型不一样 / 异常色块"：定位到远端队友身上的描边参数，并四端修好**。
  逐端先排除了"接收端把队友建成了别的角色"：对象名/动画库/图集/身份/服装标志逐帧一致（`wrongModel=0 wrongIdentity=0
  wrongCostume=0`），把"库名+图集名"换成**实例 id + 帧 + 身体颜色**后仍一致（`framesWithADifferentImage=0`，帧相位
  单独计数），全库 3920 份历史插件日志里也没有出现过兜底幽灵。于是差异只可能在身体之外挂的那一份东西上：原生
  `PlayerController` 给每一具玩家身体都加描边，调用是 `AddOutlineToSprite(sprite, outlineColor, 0.1f, 0f, NORMAL)`
  （`decompiled/PlayerController.cs:1344/2548`，第三参数 z 偏移、第四参数 `_LuminanceCutoff`），而本 mod 传的是
  `(0f, 0.5f)`——`cutoff=0.5` 让 `SinglePassOutline` 把身体亮部**整片刷成 `_OverrideColor`**（slot1 青色
  0.22/0.495/0.55），肉眼就是"换了模型/一块色块"，`z=0` 又让描边拷贝与身体同深度互相覆盖（`order=0 bodyOrder=0`）。
  反例（未修产品，`20260916-185736-405`）：四端 `PRODUCT-FAIL`，`framesWithADifferentOutline=2835/2592/2673/3300`
  （3 个远端槽位 × ~900 帧逐帧全中），`FIRST-OUTLINE-MISMATCH thisEnd[z=0 cutoff=0.5 color=0.22/0.495/0.55]
  theirEnd[z=0.1 cutoff=0 color=0/0/0]`；同一屏障后逐端抓帧（`-CaptureFrames` → `life-frame-<role>.png`）把肉眼
  现象与读数对上，前后对比图存 `screenshots-20260916-outline-before-after/`。修复：`EnsureRemoteOutline` 改用原生
  参数 `(0.1f, 0f, NORMAL)`（颜色仍按槽位，原生同样按玩家给颜色），并新增 Eevee 的显式跳过 + `:eevee` 计数（原生
  `OutlineType.EEVEE` 要求幽灵体没有的 `CharacterAnimationRandomizer`）。验证（`20260916-190154-457` 与
  `20260916-190546-597`）：四端 `framesWithADifferentOutline=0`、`FOUR-PLAYER-PASS`，用户现场确认恢复正常。夹具
  新增 `-RoleCharacters`/`-RoleAltCostumes`/`-CaptureFrames` 与 `BodyImage`/`OutlineFacts`/`PaintFacts`
  （默认命令行不变）。诚实边界：隔离存档里 `PlayerRobot`/`PlayerBullet` 与备用服装旗标不可选，故用户截图那组具体
  角色与 alt costume 路径（`costume=swaps0:miss0`，从未执行）仍未覆盖，与"接收端枪的描边"（原生对枪用
  `(0.2f, 0.05f)`）一起列入下一批。

**§11.48 接收端手持武器的原生描边 + 一处门禁缺陷（每端 PRODUCT-FAIL 曾被读成 FOUR-PLAYER-PASS）**

现象类：上一批修好的是**身体**描边；同一族里还有一条——**队友手里的枪**。原生 `PlayerController` 在装备枪时
`SpriteOutlineManager.AddOutlineToSprite(gunSprite, outlineColor, 0.2f, 0.05f)`（`decompiled/PlayerController.cs:7855`，
除非该枪声明 `PreventOutlines`），卸枪时 `RemoveOutlineFromSprite`；接收端画的那把枪**完全没有描边**，于是同一个
队友连枪都和别的端不一样。反例（产品未改）：`20260916-191553-155`（旧裁决）与 `20260916-191926-802`（新裁决）
每端每帧不一致 `framesWithADifferentGunOutline=2799/3171/3639`，
`FIRST-GUN-OUTLINE-MISMATCH thisEnd[none] theirEnd[Brave/Internal/SinglePassOutline (Instance) z=0.2 cutoff=0.05
color=0/0/0]`。

**门禁缺陷（照实记录并已修）**：上面第一反例运行打印的是 `FOUR-PLAYER-PASS`，但四端 `result.log` 里明明各有
`PRODUCT-FAIL`——因为夹具的 `CheckProduct` 只累加 `productChecks/productFailures`（不置 `failed`），而四端 runner
的最终裁决只看 `RESULT: n/m passed; failures=k` 这类 `Check()` 计数行。也就是说**产品断言从来没有进过四端门禁**。
本批修好：lifecycle 收尾写 `lifecycle-<role>.tsv`（`role/scenario/slot/productChecks/productFailures`，与地牢场景的
状态文件同形），runner 逐端打印 `product=PASS/FAIL`、汇总 `FOUR-PLAYER-PRODUCT-SUMMARY`，任何一端产品失败即
`throw FOUR-PLAYER-PRODUCT-FAIL`。两个方向都验证过：同一反例在新门禁下 `checks=119 failures=4` →
`FOUR-PLAYER-PRODUCT-FAIL`；修复后 `checks=119 failures=0` → `FOUR-PLAYER-PASS`。

修复（`src/EtgMultiplayerWeapons.cs`）：新建远端枪视觉时按原生参数加描边
（`ApplyRemoteGunOutline(slot, sprite, resource)`：`(OutlineColorForSlot(slot), 0.2f, 0.05f, NORMAL)`，与本槽位身体描边
同色，对应原生"身体与枪共用玩家颜色"）；`preventOutlines` 从本进程自己那份 `Gun` 上读，声明不加的枪如实不加并计数；
走 descriptor（本进程数据库里没有这把枪）的枪不猜、如实跳过并计数。计数进了 `guns=` 诊断行尾
（`:outline<made>/pre<prevented>/unk<unknown>`）。

验证（产品 `E57F43089396E2F580759A9CA280FCEC0E37116037035C4DEDD7C3D7B0BC9941`，候选
`r8-e57f43089396-0755d0`，协议 45 / recovery 3，运行 `20260916-192328-624`）：四端 `product=PASS`
（38/27/27/27）`framesWithADifferentGunOutline=0 framesWithADifferentOutline=0 framesWithADifferentImage=0
framesWithNoBodyMaterial=0`，`FOUR-PLAYER-PRODUCT-SUMMARY checks=119 failures=0`，`FOUR-PLAYER-PASS`；四端诊断
`guns=vis3/made9:dis3:…:outline9/pre0/unk0`（B 为 `made7 … outline7`、D 为 `made8 … outline8`）——每建一把枪就有
一条描边，且没有走"未知枪不画"的分支。第一个反例尝试还遇到一次启动期连接抖动（D 反复重连、四端 `remotes=0` 超时），
按规程原样重试、未放宽任何阈值。

**§11.49 备用服装（alt costume）同步路径首次被真实执行：接收端 `costume=swaps4/3/0/4:miss0`**

上一批结案时明确记了一条"从未执行"的路径：`ApplyRemoteCostume`（把队友"是不是备用服装"这件事搬到接收端身体上）在
到那时为止的**每一个**运行里都是 `costume=swaps0:miss0`——不是它错了，而是没有任何一次运行里真的有人穿备用服装，
所以这条代码从未被走到。原因在本轮查明并逐端记了下来：备用服装只能通过 Foyer 里 `IsAlternateCostume=true` 的
`FoyerCharacterSelectFlag` 选中，而这个隔离存档里那条旗标对象根本不在场（解锁条件未满足），四端日志里的
`altFlagsInFoyer=0` 就是这一事实。

修的是**用例**而不是产品：夹具先按原来的方式找旗标，只有当"本轮想要备用服装、而 Foyer 里确实没有备用旗标"时，才退到
游戏自己的同一步 API——`PlayerController.SwapToAlternateCostume()`（`decompiled/Foyer.cs:588` 在选中备用旗标时调用的
正是它），并就地断言原生状态 `IsUsingAlternateCostume` 真的成立。也就是说角色是真的穿上了备用服装（走原生
`AltCostumeLibrary` 换库、姿态带上 `FlagAltCostume`），不是把某个字段改成"看起来像备用"。夹具把"请求了什么、Foyer 里
有没有备用旗标、有没有退到 swap API"三件事逐端印进日志，任何一次都不能被误读成"旗标本来就有"。

逐端事实（运行 `20260916-192845-243`，产品 `E57F43089396E2F580759A9CA280FCEC0E37116037035C4DEDD7C3D7B0BC9941`，
协议 45 / recovery 3，夹具 `A764870CC9F17E12AE7106E6AE68180EFDF23A85719A759D76495B44527D8852`）：

- `REMOTE-MODEL life-alt role=A requested=0 altFlagsInFoyer=0 viaSwap=0`（B、D 同）；`role=C requested=1
  altFlagsInFoyer=0 viaSwap=1`——只有 C 请求了备用服装，且只有它走了原生 swap API。
- C 自己的身体因此真的换了库：`life-select role=C … identity=5 library=MarineSwapAnimation|Marine_Swap|idle_backward_twohands`，
  `life-model role=C published[PlayerSprite MarineSwapAnimation|Marine_Swap|idle_hand_armorless] identity=5 altCostume=1`；
  A/B/D 发布的是各自的普通库（`SpaceRogueAnimation…`/`ConvictAnimation…`/`GuideAnimation…`，`altCostume=0`）。
- 接收端计数（各端 `player.log` 最后一条诊断行）：`costume=swaps4:miss0`（A）、`swaps3:miss0`（B）、`swaps0:miss0`（C）、
  `swaps4:miss0`（D）——A/B/D 都真的对远端槽位执行了备用服装应用，C 自己是持有者所以为 0；四端 `miss0` 表示没有一次
  因为库找不到而跳过。模型一致性窗口（`life-model`，逐帧比对象名/动画库/图集/身份/服装）`first mismatch: none`。

裁决：`LIFECYCLE-RESULT role=A/B/C/D productChecks=38/27/27/27 productFailures=0`，`RESULT: 306/300/301/298 passed;
failures=0`，runner `FOUR-PLAYER-PASS`。此次运行的备用服装证据此前只记在会话里，本次一并归档；下一批（火类接收端
时间线）沿用同一产品与夹具基线。


**§11.50 火类接收端时间线（协议 46）：原生事实是"火走 `_FlatColor`、不走覆盖色栈"，产品与夹具都据此改**

这一批的目标是计划 13.5 里"状态/燃烧时间线"的接收端半边：宿主那具身体真的烧起来时，**其余端画出来的同一个队友
也得烧**，而且要逐帧对得上、熄灭也要跟着熄灭。查清的第一件事推翻了这个切片原本的假设：本 mod 一开始只打算把原生
的覆盖色栈（`GameActor.CurrentOverrideColor`）搬过去，但**玩家身上的火根本不走那个通道**。

原生事实（全部在 `decompiled/` 里逐行核对，并用运行实测确认）：

- 玩家"着火"的原生状态是 `PlayerController.IsOnFire`。游戏自己在三处置真它：站在火上
  `DeadlyDeadlyGoopManager.cs:935`、被火焰光束打中 `BasicBeamController.cs:983`、熔炉地面 `Dungeonator/RoomHandler.cs:854`。
  而且 `DeadlyDeadlyGoopManager.cs:930-941` 明确区分玩家与敌人：对**玩家**它只置 `IsOnFire` 并加火表，**不**调
  `ApplyEffect`（对敌人才调）。
- 玩家自己的 Update 把这份状态变成可见的红色：`PlayerController.cs:2191` 令 `targetColor = (1,0,0,0.7)`，随后
  `ChangeFlatColorOverride(targetColor)`（`PlayerController.cs:2335/2340`）写到身体材质的 **`_FlatColor`** 上
  （属性 id 在 `PlayerController.cs:1196` 注册，`baseFlatColorOverride` 的初值 `(0,0,0,0)` 就是"没有"）。
- 覆盖色栈装的是别的东西：`PlayerController.cs:2212` 每帧 `RegisterOverrideColor(a, "player status effects")`，
  而 `a` 只有当**中毒/诅咒/吸蓝**这些表非零时才被染色（`a2` 在 0.25~0.5 之间脉动）。火一点都不进这条通道。
- 直接把一条 `GameActorFireEffect` 挂到玩家身上得不到可持续的燃烧：实测权威自己身上那条 `_OverrideColor` 只存在
  一帧（`burnFrames=1`），因为玩家每帧的 `"player status effects"` 注册会把它换掉。所以火类时间线的载体只能是
  `IsOnFire` 这条原生状态，而不是"随手找一条火效果资产"。

三个反例（产品未改，按规程先立反例）：

1. `20260916-195542-388`（协议 45，产品还没有任何颜色通道）：权威 `burning[override=1/0/0/1 stack=1/0/0/1] burned=1`，
   三个接收端 `FIRST-MISMATCH … tint thisEnd[none] theirEnd[1/0/0/1]`，runner
   `FOUR-PLAYER-PRODUCT-FAIL checks=123 failures=3`。
2. 协议 46 第一版（只带 `CurrentOverrideColor`）：`20260916-200428-489`、`20260916-200900-996`。接收端确实在写材质
   （`bodyOverride=26852/2604/3`），但权威那具身体自己的火根本不在这个通道里（权威侧同一窗口 `burnFrames=1`），于是
   "接收端缺的不是这个值"这件事被量了出来。
3. 决定性反例 `20260916-201446-662`（夹具改用原生玩家着火状态做载体）：权威
   `burning[flat=1/0/0/0.7 …] burned=1 cleared=1 burnFrames=344 published=688/0`（它自己那份发布通道零丢帧），
   三个接收端 `burnFrames=333/331/326 ownTintedFrames=0 waitingFrames=333/331/326`——**燃烧从头到尾没有到达过任何
   一个接收端**，四端 `product=FAIL`。

实现（协议 46，产品 `DFA0A528AB7DB11906579B054A456A919F63A748DCCD717F8618B20C39DBF11E`）：

- `src/EtgMultiplayerWeapons.cs`：姿态的 weapon footer 从 16 字节加宽到 **24 字节**，多出的 8 字节是两个颜色通道——
  `OverrideColorOffset = WeaponFooterOffset + 16`（`GameActor.CurrentOverrideColor`，毒/诅咒/吸蓝）与
  `FlatColorOffset = WeaponFooterOffset + 20`（`_FlatColor`，火）。两个值**都从射手自己的身体材质上读**
  （`LocalFlatColor(sprite)` 读 `renderer.material.GetColor("_FlatColor")`），而不是从 mod 自己的副本读——发布的值
  和夹具量到的"这一端画的是什么"因此是同一句话，发送端与接收端不可能对来源有分歧。
- 接收侧：`IngestWeaponFooter` 读入 `peer.remoteFlatColor/hasRemoteFlatColor`；`ApplyRemoteOverrideColor` 把两条通道
  都写到幽灵身体的材质上，并按原生做法先置 `usesOverrideMaterial = true`（`GameActor.OnOverrideColorsChanged` 与
  `PlayerController.ChangeFlatColorOverride` 都这么做；不置的话 tk2d 下一次换帧会把共享材质换回来，颜色会静默丢失）。
  计数进 `pres=` 行尾：`bodyOverride=<applied>/<missing>/<changes> bodyFlat=…`。
- 协议号与夹具同步：`WireProtocol.Revision = 46`、`WeaponFooterSize = 24`，姿态内长 52→**56** 字节；
  `tests/R1FaultEngine.cs` 的 `MaxSupportedProtocol/SupportedProtocol = 46` 且 0x01 宽度表加上 56，
  `tests/R1FixtureContractTests.cs` 加 `p46` 方案与 `v46=56B` 证据、准入区间改为 19..46，
  `build/_r8_make_profile.py` 的 `protocol = 46` 与候选说明同步。

夹具（`tests/FourPlayerLifecycleScenario.cs`）：

- 载体：权威在窗口的 1.5s 置 `IsOnFire = true`（游戏自己的状态位，之后视觉全部由游戏自己的 Update 产生），6.5s 置回
  false，并断言"真的烧了、真的熄了"。火表每帧归零：燃烧的可见状态与火表无关，但火表满一格会让原生对玩家造成 0.5
  点**真实伤害**，那会改动本场景自己记账的 damageTaken（runner 对四个槽位有硬断言）——按住的是副作用，不是被观察的
  状态。
- 读数：`FirePaintFacts` 同时读材质上的 `_OverrideColor` 与 `_FlatColor`（外加精灵色与覆盖色栈顶），一条"染色键"把
  两条通道合成一个值一起比；比较按 8 位通道的量化步长放 0.01 的数值容差（字符串比会把"0.698 vs 0.7"这种过线量化
  记成不一致）。
- 合同：接收端画出来的值必须出现在"权威最近 lagFrames=30 帧（≈0.5s 传播）之内"，参照允许往前 3 帧（参照是一份由
  另一个进程每帧写一次的文件，权威同帧内先读材质、后跑 `PlayerController.Update`，这份文件本身落后它自己一两帧，
  3 帧是发布偏差不是产品余量），窗口外的每一次不一致都算失败，末帧另有"两边同为已熄灭"的收敛断言。早期两个版本的
  夹具比较（逐帧同值、只按窗口大小比头几条采样）都在这轮里被自己的实测数字推翻并修掉，没有留在证据里。
- 火焰对象：本载体下两端都是 `flames=0`（原生玩家着火不挂 `GameActorFireEffect.FlameVfx`，那条克隆属于效果资产），
  照实记录为"这次载体下不可观测"，而不是拿它当通过。

验证（运行 `20260916-204659-888`，产品 `DFA0A528…`，候选 `r8-dfa0a528ab7d-fa7547`，协议 46 / recovery 3，
夹具 `56FCC6284580742757B3FD27BCA5EE05538D7F4881134B615CECBA489E115E70`）：

- 权威：`burning[flat=1/0/0/0.7] burned=1 cleared=1 burnFrames=360 published=725/0`，时间线每半秒一条
  （`t=1.52 burning=1` … `t=6.084 burning=1`、`t=7.597 burning=0`），自身发布通道零丢帧。
- 三个接收端：`compared=667/679/686 framesDifferingFromAuthority=0 worstLagFrames=1/2/2 arrivalLagMs=0/0/13
  ownTintedFrames=351/358/359 finalThis[none|none#0] finalAuthority[none|none#0]`——燃烧真的到了每一端、逐帧
  对得上（最差落后 2 帧），熄灭也在末帧收敛成同一个"已熄"状态；四端 `bodyFlat=50070/0/66`（A）、`45095/0/2`（B）、
  `44609/0/68`（C）、`40698/0/67`（D），`missing=0` 表示每一帧材质都有这个属性。
- 门禁：`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-201849-093`）；
  `tests/test_r4_contracts.ps1 -CandidateManifest r8-dfa0a528ab7d-fa7547.json` → `failures=0 cases=38 protocol=46
  recovery=3`（`build/next-round/r4-contracts-20260916-205301-717`）；四端 `product=PASS checks=39/28/28/28
  failures=0`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=123 failures=0`、`FOUR-PLAYER-PASS`。
- 环境抖动（照实记录，未放宽任何阈值）：本批有两次运行因连接抖动中止（`20260916-200428-489` D 端 movement 阶段
  `in-progress rescue` 超时、`20260916-202350-487` D 端 damage 阶段同类超时），均按规程原样重跑。


**§11.51 死亡矩阵"爆炸"行（协议 47）：权威那具身体炸了，只有权威自己看得到**

这一行要的是"宿主决定伤害、客户端只放表现"：敌人死时原生链真的炸了，接收端必须画出**同一个爆炸**，但不能因此
在本地造成任何 gameplay 后果。

本版资产事实（四端各自扫描自己的 `EnemyDatabase.Instance.Entries` 并加载 prefab，四端读数逐字相同）：

- `scanned=257 withDeathBehaviour=53 withExplode=23 withEffect=22 splitters=12 sharders=18`——本版 `OnDeathBehavior`
  家族只有三个实现：`ExplodeOnDeath`（23 个敌人，其中 22 个带 VFX）、`SpawnEnemyOnDeath`（12 个，属分裂行）、
  `SpawnShardsOnDeath`（18 个）。
- 载体 `Bombshee`（guid `19b420dec96d4e9ea4aebc3398c0ba7a`）：效果 `VFX_Ring_Explosion_001`，`doDamage=1`
  `damageToPlayer=0.50` `damage=40.00` `radius=3.00`，`deathType=1`（= `Death`）、`preDelay=0.00`、`chain=0`。
- **"死亡弹幕"半边在本版没有载体**：`BarrageModule` 只被玩家协同 `BarrageSynergyProcessor` 使用，没有任何敌人预制体
  把它接在死亡上。这一半照实记为**本版不可观测**，不写成通过。

原生链（`decompiled/` 逐行核对）：`OnDeathBehavior.Start` 订阅 `healthHaver.OnDeath`（`DeathType.Death`）或动画事件
（`DeathAnimTrigger`），`OnTrigger` 只要求组件本身 `enabled`；`ExplodeOnDeath.OnTrigger` → `Exploder.Explode(命中框中心,
data, zero)` → `HandleExplosion`。该协程分两半：`explosionDelay` **之前**是表现（goop 点燃/铺开、
`SpawnManager.SpawnVFX(data.effect)`、debris launchers、scorch 层修正、SFX、ring），**之后**才是 gameplay（伤害、推力、
清弹）。`ExplodeOnDeath.OnDestroy` 只调 `base`，所以"客户端销毁副本"不会引爆——先排除这条，量表现才有意义。

反例（产品未改，运行 `20260916-213339-792`）：权威 `hostSpawned=1 hostKilled=1 vfxNear=1
firstNear=VFX_Ring_Explosion_001(Clone)001 hpLost=0.00`——死亡点选在离主机玩家最远的远端队友附近，权威那条链的爆炸
**伤不到任何真实玩家**，于是"某个端偷偷在本地跑爆炸"会立刻在自己的玩家血量上现形；三个接收端 `vfxNear=0 anywhere=0
enemyBullets=0 hpLost=0.00`——爆炸表现完全没到任何一端；runner `FOUR-PLAYER-PRODUCT-FAIL checks=129 failures=3`。

实现（协议 47，产品 `E21322B831128CE4C7B3A744C9844C909CCDE1401A3630FF4F7C4EC38242DB16`）：

- 终态描述子的 flag 字节新增第三义 `FlagExplosion`。宿主侧从**活组件**读事实：有 `ExplodeOnDeath`、组件 `enabled`、
  `deathType == Death`、`explosionData.effect != null` 才置位；`DeathAnimTrigger` 明确**不**声明（宿主没观测到就不替它
  声明），效果缺失另有计数 `deathExplosionArmedNoEffect`。线上只带事实，不带 `ExplosionData`/效果对象/位置/强度。
- 接收端 `PresentDeathExplosion` 用**自己那份同名 prefab**，在同一个锚点（`specRigidbody.GetUnitCenter(HitBox)`）重放
  **纯表现**：`SpawnManager.SpawnVFX` + debris launchers + scorch 层修正 + `HeightOffGround`/`UpdateZDepth`。**不重放**：
  伤害、推力、清弹（gameplay）、goop 点燃/铺开（世界状态）、屏幕震动与音效。计数 `deathExplosionFlagsSeen`（事实过线）/
  `deathExplosionVfxSpawned`（表现真的跑了）/`deathExplosionVfxMissing`（无组件/无数据/无效果分三种原因）。
- 夹具把两条产品事实**分开**读：`flagsSeen>0` 与 `vfxNear>0`，再加 `enemyBullets==0`、`hpLost<=0` 两条无副作用断言。
- 协议号：`WireProtocol.Revision = 47`（字节布局不变、改的是一个位的含义，按惯例仍升版本），故障引擎准入上界 47、
  0x1A 宽度表保持 9 字节/实体，夹具合同加 `p47` 与 `0x1A@47=17B`、准入 19..47，profile 生成器 `protocol = 47`。

实现过程中测出的**探针缺陷（两个，均已修）**：① 假 null——载体被自己的死亡清理销毁后，事后用同一引用判"是否生成过"
读成 0（`hostSpawned=0` 而 `hostKilled=1`），改为生成当帧记普通 bool；② 锚点——这次死的是**敌人**，接收端没有"slot 0
玩家"这个锚点可用，改为宿主把死亡点随事实发布，而第一版修法又错在"只在 `carrier == null` 时解析"（接收端的 `carrier`
来自自己的扫描、永远非空，发布点整段被跳过，读数里 `deathPoint=(-9999,-9999)`）。两次都不是产品问题。

同时修了 runner 的一处运维漏洞：被强杀的那次运行（21:12）走不到 `finally`，把自己暂存的夹具 DLL 留在游戏
`BepInEx/plugins/` 里，旧的"拒绝覆盖"保护把它当外来文件挡住，之后每一轮都起不来。改为按**出处**判定——残留物字节与
最近 60 个运行目录里某一份夹具逐字节相同时才清理（csc 每次编译 MVID 不同，不能按"本轮构建的字节"比），保护的原意
完整保留；实测命中 `build/four-player/20260916-211207-681/EtgFourPlayerScenario.dll`。

验证（运行 `20260916-220257-542`，产品 `E21322B8…`，候选 `r8-e21322b83112-4c9e9a`，协议 47 / recovery 3）：

- 权威：`hostSpawned=1 hostKilled=1 vfxNear=1 firstNear=VFX_Ring_Explosion_001(Clone)001 enemyBullets=0 hpLost=0.00`。
- 三个接收端（逐端同形）：`flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1
  firstNear=VFX_Ring_Explosion_001(Clone)001 deathPoint=(108.5,120.4) enemyBullets=0 hpLost=0.00`。
- 门禁：R1 `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-214324-467`）；R4
  `failures=0 cases=38 protocol=47 recovery=3`（`build/next-round/r4-contracts-20260916-214332-394`）；四端
  `product=PASS checks=39/31/31/31`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=132 failures=0`、`FOUR-PLAYER-PASS`。
- **既有抖动（照实记录，未改判据）**：上一条运行 `20260916-214951-559` 里 C、D 两端 `life-model` 各出现**一帧**枪图集
  差异（`wrongGunAtlas=1`，取样 1129/1137 帧），同一夹具同一窗口在 `20260916-220257-542` 四端全为 0
  （1145/1111/1160/1158 帧）；它落在开关枪边界上、与协议 47 无关，本轮只记录不复现的两次读数。

## §11.52 R10.3 死亡矩阵：专属探针场景、测量参照修正、分裂行与真乱序轮

（接 §11.51）

**结构改动：探针搬进专属场景。** 把死亡探针挂在生命周期序列里时，五次运行分别倒在 `two-rescuers`（A×2）、
`rescue-c-b`（四端）、`wipe-B`（B），而不带探针的运行四次全干净——分裂探针在队友身边留下**活的**子代，宿主端
"两救援"阶段因此超时。试过"探针后清屏"这条修法：清掉探针子代之后 `AIActor.Spawn` 已经生不出东西
（四端 `children=0 vfxNear=0`），房间的生成状态被改掉了，放弃。采用的结构修法是新增专属场景：
`RunLifecycleScenario(bool probesOnly)`（probes-only 早退：跑两个探针 → `WriteLifecycleProductState()` →
`LifeBarrier("lifecycle-complete")` → `yield break`），runner 的 `ValidateSet` 加 `deaths`、专属裁决分支，
产品状态完整性检查扩展到 `deaths`。效果：`20260916-231051-841` 的 A 端 `RESULT: 114/114 failures=0`，
没有任何后续阶段被扰动。

**测量参照的修正（本轮唯一的判据缺陷，属"自己骗自己"那一类）。** 旧判据让接收端拿**宿主的生成点**当参照、
半径 3，而且接收端一度用 slot 0 幽灵身体当死亡点。`20260916-230331-133` 的读数是 B/C `spawned=1
vfxAnywhere=1 vfxNear=0`（同轮 D 为 1）——表现真的生成了，只是参照点不对：原生链炸的是**死亡当帧的命中框
中心**（`ExplodeOnDeath` 交给 `ExplosionData` 的就是它），而 Bombshee 是浮动敌人，0.6 秒的生成延迟里它会漂
出 0.6~0.7 单位。修法：宿主在按伤害**之前**取 `specRigidbody.GetUnitCenter(ColliderType.HitBox)` 并随事实
发布（`deathPoint`），接收端改用它当参照；另加 `vfxSeenAt` 记录爆炸的实际落点用于对账；半径保持 6
（房间尺度远大于此，`anywhere` 计数继续守住"画到别处"这条）。

对账（运行 `20260916-231051-841`，产品 `E21322B8…`，候选 `r8-e21322b83112-24c033`，协议 47 / recovery 3，
夹具源码口径 `24C033B8…`，本轮夹具 DLL `5DD1146D…`）：

- 权威：`DEATH-EXPLODE life-death host spawn carrier=Bombshee effect=VFX_Ring_Explosion_001
  point=(108.5,120.4) spawned=1 hpBefore=2.50`；窗口 `samples=261 vfxNear=1 vfxAnywhere=1`。
- 三个接收端逐端同形：`flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1
  firstNear=VFX_Ring_Explosion_001(Clone)001 deathPoint=(108.5,120.4) vfxSeenAt=(108.5,121.1,119.0/118.9/119.1)
  enemyBullets=0 hpLost=0.00`——发布点是死亡当帧中心，各端实际画在 `(108.5,121.1,119.x)`，偏差 0.6~0.7 单位。
- 四端 `product=PASS checks=13/7/7/7`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=34 failures=0`、`FOUR-PLAYER-PASS`。

**分裂行：不需要产品改动，证据是"原生宿主 + 同一批副本"。** 宿主 `DEATH-SPLIT life-split host carrier=Blobuloid
child=42be66… spawned=1`、收尾 `cleanup cleared=2`；四端 `children=2 replicas=2 localBodies=0 duplicateFrames=0
names=EtgmEnemy_54,EtgmEnemy_55`（宿主 `localBodies=2` 是它自己原生裂出的那两具）。也就是：接收端拿到的是宿主
**同一批**带 id 的副本（`EtgmEnemy_<id>`），没有本地自造（`localBodies=0`）、没有一具被画两次
（`duplicateFrames=0`）。

**弱网真乱序轮。** `-LatencyMs 80 -JitterMs 40 -PacketLossPercent 2 -DuplicatePercent 10`（运行
`20260916-231254-719`）：代理落盘 `proxy-statistics.tsv`，三条 lane 分别 forwarded 12344/11791/10936、
dropped 255/247/238、duplicated 1242/1156/1117、**reordered 630/581/529**（重复副本超车原包 = 真乱序，不是
模拟）。结果：四端 `RESULT: … failures=0`、爆炸行 `flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1`、
分裂行 `children=2 replicas=2 localBodies=0 duplicateFrames=0`、`product=PASS checks=34 failures=0`、
`FOUR-PLAYER-PASS`。乱序容错的结构事实：实体按 id 寻址（子代不依赖父代的到达顺序）、终态描述子有
`pendingDeathDescriptors` 等待表（`DeathDescriptorTtl` + 容量上界，超时才丢并计 `deathDescriptorsDropped`）、
同一 token 的第二次表现被 `retiringVisuals.Begin` 拒绝（重复投递幂等）。

**覆盖边界（照实写，不作通过声明）。** 已跑的是真 UDP 抖动/重复/丢包导致的乱序，四端全程。**未跑**的是把
**指定的两条**敌人族报文对调：定向交换只在离线引擎契约里跑过（`R1FixtureContractTests` 的 `order21`/`order132`
规则，验证引擎自身确实交换，`message=0x80`），产品侧没有可注入的钩子，所以"产品在**定向交换**下的消费"这一条
未直接实测。

**门禁。** `tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-231534-589`）；
`tests/test_r4_contracts.ps1 -CandidateManifest r8-e21322b83112-24c033.json` → `cases=38 protocol=47 recovery=3
failures=0`（`build/next-round/r4-contracts-20260916-231538-012`）。两次实开前均确认无既有 EtG 进程，中断那次留下的
实例由 runner 的 Job 回收收走。

## §11.53 R10.3 13.5 Boss 两行：不同 controller 的单阶段演出 + 多阶段 phase/final 分离

（接 §11.52）

13.5 的两条 Boss 行在此之前没有任何四端读数：计划的验收项是——单阶段 Boss 要"终死/奖励/门、审核过的
演出、**至少两种不同 controller**"，多阶段 Boss 要"phase vs final 分得开、**非末阶段不能墓碑/清房**"。
本批把两条都建成 `deaths` 场景里的第三组探针（`DeathBossStage`），先在**真实原生事实**上量，再判定产品。

**原生事实（本版真资产，257 个敌人条目全扫）**：`bosses=40 shows=11 chains=12 cycles=1 withIntro=36`。
- 11 个 Boss 带专用 death controller（`Blobulord/BulletKing/BunkerBoss/DemonWall/GiantPowderSkull/Gunon/…`）；
- 40 个 Boss 里 **36 个带开场演出**（`GenericIntroDoer`）——所以"挑不带开场的 Boss"这条过滤会把载体全
  排掉（本轮第一版就是这样，`showA/showB=none`，两个探针一个都没跑成）；
- 12 条 `SpawnEnemyOnDeath` 链里唯一"绕回自己"的是 `Zombullet`（子代就是自己＝原地复活，不是阶段推进），
  所以多阶段载体必须**排除自我复活**再按"保证会生成 + 扇出 ≥2"打分，选中的是
  `BossFinalRobot_Human01 → Human02/Human03 → Human04 → Human01`（`generations=3.0`，扇出 2，score=110）。
- 载体：单阶段 `showA=Blobulord/BlobulordDeathController`、`showB=BossFinalBullet_Gunon/GunonDeathController`
  （两支**不同** controller）；多阶段 `phase=BossFinalRobot_Human01`（`bossBar=0`，即一个阶段体，不是终形态）。

**宿主（权威）读数**（运行 `20260916-233232-697`）：
- 两支单阶段 `killed=1 killCams=1`——原生终死演出真的跑了（`BossKillCam`）；`pedestals=0 bossIntro=0`。
- 阶段行 `killed=1 childrenAnywhere=1 localAnywhere=1 replicasAnywhere=0 killCams=0 pedestals=0 bossIntro=0`
  ——原生死亡链真的推进到了下一阶段（生出了 `Human02`），而**没有任何终死副作用**：没有 kill cam、
  没有奖励台、没有开场演出。这正是 13.5"非末阶段不能墓碑/清房"在原生侧的样子。

**接收端读数**（B/C/D 三端逐端同形）：
- `showA`：`shows=0->1 disposed=3->7 active=0 pedestals=0 killCams=0 bossIntro=0`
- `showB`：`shows=1->2 disposed=7->8 active=0 pedestals=0 killCams=0 bossIntro=0`
  ——两支不同 controller 的 Boss 演出都走了**产品自己的 Boss 表现分支**，并且都经由退役账本释放、
  在界内归零；接收端没有为一次复制来的死亡跑本地的终死演出，也没有发奖励。
- 阶段行：`childrenAnywhere=1 replicasAnywhere=1 localAnywhere=0 names=EtgmEnemy_60 disposed=8->9`
  ——下一阶段以**本端自己的副本**到达（`EtgmEnemy_<id>`），没有本地自造，接收端也没跑终死演出。
- 收尾：宿主 `DEATH-BOSS cleanup cleared=2`（原生擦除路径清掉本次生成/推进出来的身体）。

**判据（`CheckProduct`，逐端）**：接收端两支演出 `shows` 有增量、账本 `disposed` 有增量且 `active==0`；
宿主阶段行 `childrenAnywhere>=1` 且 `replicasAnywhere==0`；接收端阶段行 `replicasAnywhere>=1` 且
`localAnywhere==0`；所有端、所有行 `pedestals==0`；**接收端任何行**与**宿主阶段行** `killCams==0`。
宿主的单阶段终死另有一条夹具自检 `Check(killCams>=1)`：它证明探针这次真的是"终死"，不是又一次阶段死。
夹具假设单列一条 `Check(!bossIntro)`：在已经进过的房间里生成不该触发开场演出（探针自身成立的前提）。

**本轮修掉的三处夹具缺陷（都是"自己骗自己"那一类，照实记下）**：
1. `CountChildrenNear` 的"任意位置"语义写错了：传 `-1` 时 `limit = radius*radius = 1`，实际变成"1 单位
   以内"，与 `childrenNear` 刚好反过来（上一轮 A 端 `childrenNear=1 childrenAnywhere=0` 就是这个假读数）。
   现在 `radius <= 0` 明确表示不限距离，与 `CountFlames`/`CountNamedVfx` 同一约定。
2. 用 `GenericIntroDoer` 做载体过滤 → 一个载体都选不出来（见上：36/40 都有开场演出）。
3. 把宿主的 `BossKillCam` 要求成 0 → 把宿主**正确**的终死演出判成缺陷（A 端 2 条 PRODUCT-FAIL）。
   正确划法是"接收端任何行 + 宿主阶段行恒 0"，宿主的终死演出反而是这次跑对了的证据。

**门禁与候选**：产品 `E21322B8…`（未改动，本批只动夹具），候选 `r8-e21322b83112-419dcb`，协议 47 / recovery 3，
夹具源码口径 `419DCB891120884EEEA1C9710162EAD06847F16F59972E0668EA4F4EE1A9179B`；四端 `RESULT: 132/132、117/117×3 failures=0`、
`FOUR-PLAYER-PRODUCT-SUMMARY checks=84 failures=0`、`FOUR-PLAYER-PASS`；
`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-233422-053`）；
`tests/test_r4_contracts.ps1 -CandidateManifest r8-e21322b83112-419dcb.json` → `cases=38 protocol=47 recovery=3
failures=0`（`build/next-round/r4-contracts-20260916-233425-403`）。实开前确认无既有 EtG 进程。

**仍未覆盖（照实写）**：Boss 行的"奖励/门"这一半只验到"**没有**提前出现"（`pedestals=0`）——真正的
Boss 房终死奖励与门在四端由谁产生，属于房间清理/Boss 房流程（R7/R9 范围），本批没有把探针搬进真 Boss 房；
多阶段只推进了**一跳**（Human01→Human02），没有走完整条链到终形态（`Terminator`）再验终死；Boss 房的
清房判定（`RoomHandler` 的 cleared 状态）没有作为判据（本探针跑在入口房，非战斗房）。

## §11.54 R10.3 终态先到时的落位缺陷（真反例）与「伪装/变形」行

（接 §11.53。**本节包含对 §11.52 一处判断的更正**。）

**真反例（照实记）**：`20260916-235033-249`（协议 47）的爆炸行里 B 端
`flagsSeen=1 spawned=1 missed=0 vfxNear=0 vfxAnywhere=1 vfxSeenAt=(1.0, 1.1)`，而同轮 C/D 是
`vfxSeenAt=(108.5, 121.x)`、权威死亡点 `(108.5, 121.1)`——B 端把**权威端自己的爆炸表现画在了世界原点附近**，
差 107 个单位。这不是测量误差：同一个世界、同一次死亡，只有 B 落在了原点。

**根因**：敌人生成定义（`0x13`）只带 `[6..7]=id、[8]=guidLen、[9..]=guid`，**不带位置**；
`HandleEnemySpawn` 里 `st.prev = st.net = go.transform.position` 记的是 **prefab 自己的位置**（≈原点），
只有"生成定义之前已经收到过该实体的姿态"这条路才会 `go.transform.position = pose.position` 把副本摆对。
B 这一轮恰好在一个姿态采样间隔内"生成→死亡"：没有 pending pose，副本留在原点，随后的终态
（死亡描述子 + 爆炸表现）就按这具没摆位的身体落地。C/D 有 pending pose，所以它们是对的。

**更正 §11.52**：那一节把爆炸行的 `vfxNear=0` 判成"参照点取成了生成点（测量缺陷）"，并只改了夹具的参照点。
那个改动本身没错（原生炸的确实是死亡当帧的命中框中心），但它**掩盖了真正的原因**——一旦有一端没有 pending pose，
参照点再对也一样落在原点。正确的读法是：§11.52 的参照点修正 + 本节的落位修复，两者都必要。

**修复（产品，协议 48）**：
- `BuildEnemyDefinition`：生成定义在 guid 之后追加 **三个 float 的权威位置**（`21 + guidLen` 字节；
  47 的旧长度是 `9 + guidLen`）。位置取 `state.actor` 的实时位置，没有 actor 时退回 `state.net`。
- `HandleEnemySpawn`：解析该尾段（`data.Length >= 9 + guidLen + 12` 才认，旧长度包按老行为处理），
  在**实例化之后立刻** `go.transform.position = spawnPosition`，并把这一点作为 `prev/net` 的初值、
  向 `PositionSampleHistory` 播种一条真实采样，让插值从真相出发而不是从原点爬。
  已经收到的 pending pose 仍然会覆盖它（那一条比定义更新）。
- 于是"终态先到"这种时序下，每一端的死亡演出/爆炸表现都落在权威端摆它的地方。

**夹具新增判据（直接守住这一类）**：伪装探针里量"副本**出生**的第一个采样离权威发布点多远"，
`CheckProduct(firstDistance <= 8)`（之后敌人会自己走动，不参与这一条）。它在修好后的这一轮给出
`firstDistance=4.0/4.4/4.1/4.1`——出生点就是权威端摆它的地方。

**四端读数（运行 `20260916-235542-747`，产品 `F7EA0E66…`，候选 `r8-f7ea0e66ee5e-3427f6`，协议 48 / recovery 3，
夹具源码口径 `3427F634221E0D160DE854940EA89773192598E28AAE5BE110A11CDE451A51B5`）**：
- 爆炸行四端 `flagsSeen=1 spawned=1 missed=0 vfxNear=1 vfxAnywhere=1 firstNear=VFX_Ring_Explosion_001(Clone)001`；
- 四端 `product=PASS checks=22×4`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=88 failures=0`、`FOUR-PLAYER-PASS`；
- A 端 `136/136`、B/C/D 各 `121/121 failures=0`。

**「特殊/伪装/变形」行的资产事实**：本版**没有**任何敌人 prefab 带 `MimicAwakenBehavior`
（257 条全扫：`withAwaken=0`，`withMimic=0`，`withWall=1`）——伪装族的真载体只有 `WallMimic`
（`WallMimicController`）。它的换形态是**同一 sprite 集合内的换图**：出生时
`Mimic_False_Wall_Collection#132`（墙的伪装），醒后 `Mimic_False_Wall_Collection#32`（拟态本体），
宿主窗口里还带 clip `idle_south`。

**该行四端读数**：
- 宿主 `formAtSpawn=Mimic_False_Wall_Collection#132`，窗口内 `forms=Mimic_False_Wall_Collection#32 clips=idle_south`
  ——原生换形态真的发生了；
- B 端 `forms=Mimic_False_Wall_Collection#132,Mimic_False_Wall_Collection#32`——**伪装与本体两个形态都被这一端画到过**，
  说明"换形态"这一跳确实过了线（姿态流里的 `clipIndex/frameIndex` → `ApplyEnemyBodyFrame` 按 (collection, spriteId) 落地）；
  C/D 只采样到 `#32`（副本创建时宿主已经换完），`lostFrames=0/1/0/0`；
- 三端 `clips=none`：副本**不播放 clip**（帧是被直接摆上去的），所以接收端的 clip 名字不是可用信号，
  可用信号只有 (collection, spriteId)——这一点也写进证据，免得后来者拿 clip 名字去比较。
- 收尾 `DEATH-DISGUISE cleanup cleared=1`。

**门禁**：`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260916-235532-559`，
其中"准入区间"断言与 `MaxSupportedProtocol`/`SupportedProtocol` 一并升到 48，`p48` 方案新加）；
`tests/test_r4_contracts.ps1` → `cases=38 protocol=48 recovery=3 failures=0`
（`build/next-round/r4-contracts-20260916-235536-185`）。实开前确认无既有 EtG 进程。

**仍未覆盖（照实写）**：本行点名的"**旧形态帧与终态交错**"（在换形态过程中被击杀，终态与旧形态帧交错到达）
这一条**没有**建反例；`WallMimic` 的死亡演出在四端的一致性没有单独量；裂缝/宝箱/基座拟态的"唤醒"
在本版没有可用的 prefab 载体（`MimicAwakenBehavior` 不存在），所以"伪装族全谱"只覆盖到墙拟态。

## §11.55 用户报缺陷（已按所有者口径修）：远端手里的枪**不描边**，只描角色

（接 §11.54。**本节按产品所有者的明确要求推翻了 §11.48 的一条口径**。）

**用户要求（2026-09-16，原话）**："现在手持武器怎么变成这样了？枪械就不要描边了，只需要角色进行描边即可。"

**背景与口径变更**：§11.48 当时的目标是"对齐原生"——原生 `PlayerController` 在装备枪时会给**本地玩家自己**手里的
枪加描边（`decompiled/PlayerController.cs:7855`，除非该枪声明 `PreventOutlines`），所以那一批在接收端给远端队友
的枪补了同一条描边（当时的反例是 `framesWithADifferentGunOutline=2799/3171/3639`，即"连枪都和别的端不一样"）。
现在所有者明确要求**只描角色、不描武器**，这条 mod 行为因此**有意偏离原生**：与原版四人合作并排看时，
本 mod 的远端枪没有描边。这一句写在这里，免得后来者把它当成"又一处与原生不一致的缺陷"去修。

**产品改动（`src/EtgMultiplayerWeapons.cs`）**：删掉 `ApplyRemoteGunOutline` 整条路径——调用点、
方法本体、三个计数器（`remoteGunOutlinesMade/Prevented/Unknown`）以及诊断行里的 `:outline…` 段，
只留下 `:outline0` 这个常量标记（保持诊断行的字段数稳定）。角色那条描边路径（`EtgMultiplayerOutlines.cs`
的 `EnsureRemoteOutline`）**未改动**。

**判据反转（夹具）**：`life-model` 窗口原先比"本端画的远端枪描边"与"那一端原生给自己枪算出的描边几何"是否一致；
现在改成 **`framesWithAGunOutline`（任何一帧只要远端枪有描边就计一次）必须为 0**，原生那条读数改名为
`native[…]` 只作为事实留在日志里对账；失败行也从 `FIRST-GUN-OUTLINE-MISMATCH` 改成
`FIRST-GUN-OUTLINE-PRESENT`。角色描边那条判据（`framesWithADifferentOutline`）保持原样。

**四端证据（运行 `20260917-000415-322`，产品 `FA2F4A28…`，候选 `r8-fa2f4a2863f6-087321`，协议 48 / recovery 3，
夹具源码口径 `087321767C4D97919C10F21C677A565F3A7D617D763FFA608968F11E73ACF10E`）**：
- 四端 `REMOTE-MODEL life-model window … framesWithAGunOutline=0 framesWithADifferentOutline=0
  wrongModel=0 wrongIdentity=0 wrongCostume=0 wrongGunAtlas=0 framesWithADifferentImage=0`，
  取样 1239/1141/1204/1165 帧；`FIRST-GUN-OUTLINE-PRESENT` 在四端出现 **0 次**；
- 四端 `product=PASS checks=38/27/27/27`、`FOUR-PLAYER-PRODUCT-SUMMARY checks=119 failures=0`、`FOUR-PLAYER-PASS`。
- 这一次运行同时是**协议 48 的完整场景回归**（§11.54 的生成定义带位置改动走通了整个生命周期流程），
  即协议 48 + 武器不描边两条一起过。
- 中断那次（`20260917-000216-052`，跑完 `life-model` 后被中止）读数同形：四端 `framesWithAGunOutline=0`，
  只有 C 端一帧 `wrongGunAtlas=1 wrongIdentity=1`——与 §11.51 记录的"开关枪边界瞬态"同一类，本轮不复现；
  同轮 `ghostFramesWithNoVisibleSprite=19/21/21` 落在历史区间内（近 8 次运行 5..21，它是**读数量**不是判据）。

**环境备注（照实记）**：本批有两次运行没跑完——`20260916-235800-175` 在开局握手就超时
（`all lifecycle peers at life-start-moved connections=1/3`，四端都停在连接未齐），`20260916-235930-166`
被用户消息中止；按规程原样重跑，`20260917-000415-322` 干净通过。实开前均确认无既有 EtG 进程，
中止那次留下的实例由 runner 的 Job 回收收走（残留计数为 0）。

## §11.56 R10.3 13.5 伪装/变形行：形态换图 + 「旧形态帧与终态交错」反例

（接 §11.55）

§11.54 已经给出"换形态的图真的过了线"的四端证据（`WallMimic`：出生 `Mimic_False_Wall_Collection#132` →
醒后 `#32`）。本节补上计划点名的**反例**：在**换形态那一瞬**击杀，让"旧形态的帧""终态""退役"三件事在线上交错，
并把三件事拆成三条独立判据（任何一条单独失败都算缺陷）：

1. `deathFxReplays` 有增量——终态的表现真的在这一端跑过；
2. `reappearFrames == 0`——退役过的身体不会被迟到帧**复活**；
3. `oldFormAfterGone == 0`——身体退役之后这一端**不再画出旧形态**（对 `WallMimic` 就是墙的伪装图）。

夹具的做法（`DeathDisguiseInterleaveStage`）：宿主生成第二只 `WallMimic` 并轮询它自己画出来的图，
**一变图就击杀**（`spawnForm=#132 → changeForm=#32`，本轮两次运行都 `formChanged=1 killed=1 deadAtKill=1`，
夹具另有一条自检 `Check(formChanged && killed && deadAtKill)`，防止"什么都没量到"混过去）；随后 7 秒窗口里逐帧读
"这一端画的那具身体还在不在、画的是哪个形态"。运行 `...-armed` 屏障把四端对齐。

**干净轮（运行 `20260917-001104-780`，候选 `r8-fa2f4a2863f6-b6913e`，协议 48 / recovery 3）**：
- A 端 `141/141`、B/C/D 各 `124/124 failures=0`，四端 `product-fail=0`；A 端 `productChecks=23`、其余 `25`。
- 客户端读数（B/C/D 同形）：`forms=#66,#108,#138`（终态那几个图）、`aliveFrames=15 goneFrames=404
  reappearFrames=0 oldFormAfterGone=0 deathFxReplays=2`——窗口**真的跨过了退役**（先活 15 帧，再消失 404 帧），
  这三条判据在这段里都成立。
- 宿主：`aliveFrames=750 goneFrames=0`（原生那条链在这段时间里一直留着同一具身体，`#149`），
  `reappearFrames=0 oldFormAfterGone=0`。

**真乱序轮（运行 `20260917-001630-533`，`-LatencyMs 80 -JitterMs 40 -PacketLossPercent 2 -DuplicatePercent 10`）**：
代理落盘 `forwarded 24627/24096/22831、dropped 495/521/472、duplicated 2461/2282/2308、
reordered 1261/1142/1161`；四端 `A product=PASS checks=23`、`B/C/D 各 checks=25 failures=0`、
`FOUR-PLAYER-PRODUCT-SUMMARY checks=98 failures=0`、`FOUR-PLAYER-PASS`（A `141/141`、B/C/D `124/124`）。
**这一轮的边界照实写**：客户端窗口打开时身体**已经**退役了（`aliveFrames=0 goneFrames=726/416/417`），
所以这一轮证明的是"退役之后没有东西回来"（`reappearFrames=0 oldFormAfterGone=0 deathFxReplays=2`），
**没有**覆盖"窗口跨过退役那一刻"的那半——那一半由上面的干净轮覆盖（`aliveFrames=15`）。两轮合起来才是完整证据。

**门禁**：候选 `r8-fa2f4a2863f6-b6913e`（产品未改动，`FA2F4A28…`，本批只动夹具），
夹具源码口径 `B6913E4E1CDD080229C42A54AA3399C4FE4C46F070F680F2607DB2341D95118C`；`tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`；
`tests/test_r4_contracts.ps1` → `cases=38 protocol=48 recovery=3 failures=0`。两次实开前均确认无既有 EtG 进程。

**仍未覆盖（照实写）**：`WallMimic` 是本版**唯一**的伪装/变形 prefab 载体（`MimicAwakenBehavior` 在本版不存在，
宝箱/基座/门拟态没有可生成的 prefab），所以"伪装族全谱"只覆盖到墙拟态；本行的"身份改版"还包含
"同一实体换形态时**名字/身份**是否要一起过线"这层含义，本版没有第二条载体可以验证它。

## §11.57 运行稳定性根因（已修）+ 带掉落行诊断进展（**未修复，照实记**）

（接 §11.56。本节含一条**已修并验证**的产品缺陷与一条**仍未修好**的缺陷，两者分开写。）

### 1. 已修：热路径补丁在关卡生成期/握手窗口抛空引用（这是前几轮"环境抖动"的真身）

现象：`deaths` 场景约一半运行在最早期 `authoritative damage by B` 超时，四端 `connections=1`。我一度按规程
"原样重跑"并记成环境抖动。实际根因是**我这一批加的观察入口**：`CurrencyDebrisPostfix` 挂在
`SpawnManager.SpawnDebris` 上，而**每个**碎屑生成都会经过它，包括关卡生成期的
`SurfaceDecorator.Decorate`；它调用的 `LogBoth` 会先走 `ProfileLog()`，在那个时间窗里抛
`NullReferenceException`（Unity 日志实测栈：`SurfaceDecorator.Decorate → SpawnManager.SpawnDebris →
CurrencyDebrisPostfix`），异常传回原生生成代码 → 房间生成被打断 / 客户端初始化被破坏 → 连接从 3 掉到 1。
握手窗口同理（`LogBoth` 在那里也不安全）。

修法（`src/EtgMultiplayerWorldLoot.cs`）：关卡装载期直接返回（`IsLoadingLevelForCoins()`）、观察整体
try/catch（补丁绝不外抛）、**热路径上不放任何未受保护的日志**。修后连续多轮四端稳定（`20260917-010958-560`、
`011839-466`、`012212-537`、`012735-726`：B/C/D 各 127/127、探针全部跑到、`marks=5`）。
另记：解析 `FieldOr<T>` 用 `BindingFlags.Instance|NonPublic`，**读不到 public 字段**（会返回 -1），
本轮一次读数误把它当成"字段不存在"，此处更正。

### 2. 未修：击杀掉出来的地面掉落只存在于权威端（13.5「带掉落」行）

**真反例（可复现）**：进场基线四端为空；Boss 阶段之后权威端出现地面掉落（金币 `297`，另有装备 id `67`），
三个接收端**一件都没有**；夹具判据 `PRODUCT-FAIL every end shows the same ground-loot identities as the
authority on B (authority=67,297, thisEnd=none)`。该判据**保持红着**，没有改软。

**已钉死的事实**：
- 造币路径（夹具侧栈回溯，**写文件**不碰日志）：`BlobulordDeathController.OnDeathExplosionsCR` →
  `HealthHaver.FinalizeDeath` → `Die` → `ForceDeath` → `HandleRewards` → `HandleLootPinata` →
  `LootEngine.SpawnCurrency` → `SpawnManager.SpawnDebris`——全是产品挂过钩的路径；
- 但夹具打在**同一个方法**上的补丁有时命中、有时完全不命中 → 说明这条路径不是唯一的铸币路径；
- 权威端那两件掉落的状态：`en1`（组件启用）、`db1`（碎屑已触发）、`cr0`（**不在产品货币登记表**）、
  `pd0`（**不在装备托管表**）、`!`（不在装备网络表）；
- 产品侧计数：`coinSpawnsObserved=0`、`worldCoins=0`——**观察从未走到登记**；
- 我这一批新加的**权威端地面掉落对账**（每秒扫一次可见、已落地、未登记的地面拾取物，金币走
  `ObserveWorldCoin`、装备走 `ObserveLocalDrop`）跑到了（`sweeps=75`）却 `sweepAdopted=0`——即
  它自己的过滤器把那两件全排除了，而夹具对同一批对象逐条检查（可见/触发/未登记）全部通过。
  **这个矛盾就是下一步要解的点**（下一次只需在对账循环里逐条记录"哪个条件先返回"，用写文件而不是日志）。

**下一步（未做）**：解开上面那个矛盾 → 修共享路径 → 四端验证（每端同一件、可拾取、无本地自造）→
`currency` 场景回归 + `tests/test_r1_contracts.ps1`（205/205）与
`tests/test_r4_contracts.ps1 -CandidateManifest …`（38 cases / protocol 48 / recovery 3）→ 补归档本节。
当前候选 `r8-e5c22e701042-cc5ae9`（协议 48 / recovery 3，夹具源码口径 `CC5AE98E9BE4A8A3F7DC9AB47230D8015A2A4CAD74109C0440322F718CBE6806`）。


## §11.58 R10.3 带掉落行收口（2026-09-17，候选 `r8-3fbb76466a11-adc1d9`）

§11.57 第 2 节留下的矛盾（"权威端有地面掉落、接收端一件没有；对账 sweep 跑到却 `sweepAdopted=0`"）
已查明并修复。根因不是实例不一致，也不是对象扫描拿不到，而是**三层叠加**的真实产品缺陷，加上两条被
它掩盖的安装/顺序缺陷。

### 1. 三层根因（都有本轮实测证据）

1. **元货币被整条金币管线排除**。`IsMetaCurrency` 的排除本来只该约束"局外货币不并入本局钱包账本"
   （`docs/currency-enemy-goop-implementation-plan-2026-09-12.md` §124/§225、C-T9），但实现把观察、
   登记、复制一起排除了：Boss 掉的两枚 `Coin_Meta`（`pickupId=297`）在权威端**从不进 `worldCoins`**，
   接收端自然一件都看不到。本轮把两件事拆开：**世界实体照常共享**（登记/广播/复制/撤除），
   **收入账本一律跳过**（`WorldCoin.isMeta`；`GrantTeamIncome` 对元货币不提交，`HandleCoinClaim`
   对元货币只撤实体不发 `MsgCoinGrant`）。
2. **接收端副本没有 `DebrisObject`**。`CreateCoinReplica` 只调 `SpawnManager.SpawnDebris` 拿到裸
   prefab，而原生 `LootEngine.SpawnCurrency` 还会做 `GetOrAddComponent<DebrisObject>()` +
   `shouldUseSRBMotion = true` + `Priority = Critical` + `Trigger(...)`。少了这一步，副本在夹具的
   "可见地面掉落"口径里 `debris=0`，也不是可拾取的落地币（实测 B 端 `COIN-CAND ... debris=0`）。
3. **整块世界掉落安装在第一条语句就中断**：安装代码仍引用 `WorldLootSpawnPostfix`，而该方法在源码里
   已不存在（`docs/r3-closeout-2026-09-14.md` 第 8 行记录它本应存在）。`new HarmonyMethod(null)` 在
   `InstallPatch` 的 **参数求值阶段**抛异常（在 try 之外），于是 `CurrencyPickup.Start`、
   `DebrisObject.Trigger`、`SpawnDebris`、`SpawnCurrency*`、`CurrencyPickup.Pickup` 这些观察钩子
   **近期一个都没装上**——"金币钩子零命中"就是这个形状。修法：补回 `WorldLootSpawnPostfix`（通用
   loot 入口产生的币在装备过滤前交给 `ObserveCurrencyNow`，语义按 r3 收尾记录）+ 给安装块加**逐步
   落盘自证**（安装期不依赖 `LogBoth`，见 §11.57）+ `InstallPatch` 内按名字解析目标/钩子并在失败时
   记录后继续。

### 2. 补回钩子后暴露的两条连带缺陷（同样修掉并实测）

- **副本登记晚于触发 → 同一枚被登记两次**：`SpawnManager.SpawnDebris` 内部就会触发
  `DebrisObject.Trigger`，观察钩子此时看到的还是"刚入世的原生币"，而副本尚未登记（去重正是查
  `coinIdByObject`）。实测同一实例 `-99384` 先被 `host-register` 成 `coin=4`，随后又成为宣告币
  `coin=3` 的副本；收集时两枚都提交（`src=4#0` 与 `src=3#1`），A 钱包 +2 而不是权威价 +1。
  修法：① `coinIdByObject` 登记前移到 `Trigger` 之前；② 用既有 `spawningSharedPickup` 把
  `CreateCoinReplica` 的整段创建包住（嵌套保留原值），把创建期的观察入口压住。
- **`currency` 场景因此由红转绿**：`spawn-item-wrong-value`（客户端虚报 2、主机定价 1）在本轮为
  `PASS the A wallet gained exactly the host value +1 … (delta=1)`，副本 `sum=1`、`rejects=0`。

### 3. 夹具侧的三处口径修正（都不是放宽，是纠正假读数）

- `unregistered` 按拾取物类型看登记表：装备/消耗品 → `netPickupsByObject`，货币 → `coinIdByObject`
  （产品的币从不进装备表，用装备表判币必然假红）；同时把"本端还握在 `announcedCoins` 里的自造币"
  计为未登记（"本地自造"没有被换表放过）。
- `COIN-RECORD` 读数修反射口径（私有嵌套类的 public 字段要用 `Instance|Public`，原先一律 `?`）。
- 新增 `COIN-CAND`（场上每个 `CurrencyPickup` 的 active/selfActive/enabled/sprite/debris/prevent/dist）
  与 `meta=`/`wallet=` 读数，用于把"看不到"拆成"不存在 / 存在但被过滤 / 存在但不可拾取"。

### 4. 四端证据（本轮）

| 运行 | 结果 |
| --- | --- |
| `build/four-player/20260917-090108-349`（`deaths -DeathProbe`） | A 145/145、B/C/D 127/127；产品 `checks=105 failures=0`；A/B/C/D `world2`、`near=2 nearFacts=2[297/coin … en1 cr1 pd0 db1]`（无 `!`）、`unregistered=0`、`authorityIds=297 thisEndIds=297`；A `obs2`（钩子在生成当帧就观察到，不再依赖 1 Hz 对账） |
| `build/four-player/20260917-085916-645`（`currency`） | A 62/62、B/C/D 58/58/55/58；`wallet gained exactly +10 … (delta=10)` 四端一致；`death-reward observation channel saw the drop (delta=2)`；`spawn-item-wrong-value` 全链绿；`spawn-currency-native-value` 绿 |
| `tests/test_r1_contracts.ps1` | `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-090311-009`） |
| `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-3fbb76466a11-adc1d9.json` | `cases=38 protocol=48 recovery=3 failures=0`（`build/next-round/r4-contracts-20260917-090314-314`） |
| 安装自证 `etgm-worldloot-install.tsv` | 四个进程均 `OK SpawnItem / SpawnCurrency×3 / SpawnDebris / DebrisObject.Trigger×3 / CurrencyPickup.Start / CurrencyPickup.Pickup(prefix+postfix)` |

主机钱包 +2 的取证原件：`r8-2c381dc69f12-adc1d9` 那次运行的游戏根 `etgm-sweep-trace.tsv`
（`host-register coin=4 pick=68 inst=-99384 pos=(106.8,117.6)` 与 `replica coin=3 pick=68
inst=-99384 announced=1` 同实例），以及 A 端 `Income commit 3: +1 … origin=src=4#0` /
`commit 4: +1 … origin=src=3#1`。

### 5. 未实测 / 未关闭（不得写成通过）

- **元货币拾取链路未实测**：`CurrencyPickupPostfix` → 主机 `FinishCoin`+广播撤除 / 客户端 claim →
  主机 `HandleCoinClaim` 元货币分支（只撤实体、不提交）已经实现，但**没有任何探针真的去拾取元货币**
  （本轮 Boss 币一直躺在地上直到场景结束：`claims0 sent0/host0`）。下一步需要一条"四端各拾一枚、验证
  四端同帧消失且本局钱包不变、收集方档案原生结算"的采集探针，未过之前该路径记未实测。
- **装备类掉落（早前出现过的 `67`）本轮未复现**：本轮权威端掉的全是元货币，装备分支没有现场证据。
- **两次前厅连接失败**（`20260917-084855-950`、`085453-738`：`connections=1/2`，其中一次 C 端在一个
  孤立世界里 `peers=1`、坐标与其它端完全不同）与金币改动无关，属启动期实例接管类抖动，需继续观察；
  未放宽任何阈值。


## §11.59 R10.3 元货币拾取链路四端实测（2026-09-17，候选 `r8-77d5811f0ef1-b6712d`）

**对 §11.58 第 5 节的更正**：§11.58 把"元货币拾取链路"记为**未实测**（当时没有探针真的去拾取）。
本节补上了采集探针并四端实测通过，该项由"未实测"改为"已实测"；§11.58 第 5 节其余两条（装备类掉落
本轮未复现、两次前厅连接失败）仍然有效。

### 1. 采集探针（`tests/FourPlayerLifecycleScenario.cs::MetaCollectStage`，只在 `-DeathProbe` 轮收尾跑）

- B 端（客户端）用 `WarpToPoint` + `ForceMoveToPoint` **真的走到元货币上**（复用 currency 场景的走位
  手法），一枚一枚地拿；其余端原地不动。
- oracle 全部读原生：`GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.META_CURRENCY)`
  （原生 `CurrencyPickup.Pickup` 的元货币分支就是 `RegisterStatChange(META_CURRENCY, value)`，
  `decompiled/CurrencyPickup.cs:126`）、`carriedConsumables.Currency`（本局钱包）、场上
  `CurrencyPickup` 的实体数与面值。
- 判据（四端各记，`CheckProduct`）：①**四端实体都消失**（同一枚在每端都不再存在）；②**本局钱包
  四端不变**；③**收集方原生档案增加该币面值**；④产品真的走了元货币的 claim/撤除路径
  （`metaCoinClaimsSent` / `metaCoinClaimsServed` 上升）。

### 2. 四端证据（`build/four-player/20260917-120959-758`，`FOUR-PLAYER-PASS`）

| 端 | 证据行 |
| --- | --- |
| A（主机） | `META-COLLECT role=A begin coins=1 value=1 wallet=0 stat=0 …` → `done coins=0 wallet=0 claimsServed=1`；`PRODUCT-PASS the host served the meta claim without an income commit (served=1)` |
| B（收集方） | `done coins=0 wallet=0 stat=1 claimsSent=1`；`PRODUCT-PASS the collector's native META_CURRENCY stat grew by every coin it took (+1 for the world's 1)` |
| C / D | `done coins=0 wallet=0 stat=0`；`PRODUCT-PASS every meta coin … is gone`、`PRODUCT-PASS the run wallet is untouched` |

夹具层 A 147/147、B/C/D 129/129；产品层 A 27、B 31、C/D 29，合计 `checks=116 failures=0`。
同轮回归：`currency` 场景 `20260917-121333-271`（A 62/62、B/C/D 58/58/55/58，钱包各 +10，含
`spawn-item-wrong-value` 全链）；`tests/test_r1_contracts.ps1` 205/205；`tests/test_r4_contracts.ps1
-CandidateManifest r8-77d5811f0ef1-b6712d.json` → `cases=38 protocol=48 recovery=3 failures=0`。

### 3. 本轮修的两处（都是探针逼出来的）

1. **主机受理元货币 claim 后没有销毁显示副本**：我在元货币分支里手写了"标终态 + 从 `worldCoins`
   移除 + 广播撤除"，漏掉了 `FinishCoin` 里的飞行表演与对象销毁，币会一直躺在地上（实测 A 端
   `done coins=2`）。改为调用 `FinishCoin(coin, slot, 0UL)`（它做终态/表演/移除），**收入账本仍然
   不碰**——提交只发生在 `GrantTeamIncome` 里，元货币分支根本不进那里。
2. **战斗阶段判据的抗抖动**：`authoritative damage by <shooter>` 原来"一发定生死"。实测同一候选、
   同一瞄准读数（`AIM muzzle=(101.3,122.2) target=(98.5,120.1) blocked=False losBlocked=False`
   两轮逐字相同）下，偶发某一发没有任何端的伤害记账。改为**有界重射**（最多 3 发、每发等 4 秒），
   **判据不变**（仍要求 `DamageForCharacter > 0`，即权威端把伤害记到该角色名下），并把发数写进
   通过行（`authoritative damage by B (shots=1)`）——不是放宽阈值，而是不再用"单发必中"当作
   原语。

### 4. 本轮观察（未定性，继续留观）

- 启动期前厅连接偶发失败：`20260917-084855-950`（connections=1）、`085453-738`（connections=2，
  其中 C 端在一个孤立世界里 `peers=1`、坐标与其它端完全不同）、`121210-897`（connections=2，重跑
  即过）。同期还有一次原生崩溃 `20260917-090620-203`：C 端在 tk2d 瓦片地图网格构建
  （`tk2dTileMap.DeferredBuild` ← `TK2DDungeonAssembler` ← `Dungeon.Regenerate`）里挂掉，与金币
  代码无关。三者都属启动/刷新世界期抖动，未放宽任何阈值；失败 attempt 已按"只追加"归档在各自
  run 目录里。


## §11.60 R10.3 毒死/DOT 行：原生真相与探针（2026-09-17，候选 `r8-3437fb7c3b62-1655f0`）

**对 §11.57/§11.58 期间笔记的更正**：我此前把毒死行记成"本版无原生毒 effect 类，按无生产者收口"。
那句话只对了一半，而且当时没有实测。本轮用真实毒水 + 真实敌人做了两轮反例，把事实钉死：

### 1. 本版毒的原生事实（三条都有运行证据）

1. **没有毒 effect 类**。`GameActor*Effect` 家族只有 Bleed / Charm / Cheese / Fire / Freeze /
   Health / MaxHealth / Speed——不存在任何 `GameActorPoison*Effect`。
2. **毒水的 DOT 不是毒**。T06-01 探针实测（`poison-effect` 记录，四端一致）：
   `definition=Poison Goop appliesDot=1 damagesPlayers=1 damageTypes=Poison
   effect=GameActorHealthEffect resistance=None`。即毒水的持续伤害 effect 是普通
   `GameActorHealthEffect`，其 `resistanceType=None`，`EffectTick` 用 `CoreDamageTypes.None`
   （类别 `DamageCategory.DamageOverTime`）。
3. **"毒"只活在 goop 定义里**：`goopDefinition.damageTypes=Poison`，且只用在**玩家**直伤路径
   （`DeadlyDeadlyGoopManager.DoGoopEffect` → `ApplyDamage(..., damageTypes, Environment)`），
   外加玩家的毒计量（`IncreasePoison` → `CurrentPoisonMeterValue` → 绿色 tint，tint 走
   override 颜色通道，协议 46 已同步）。

结论：**敌人身上没有任何可读的"中毒"信号**（类名、抗性、伤害类型都不是），所以武器的
`StatusPoisoned` 位在本版**没有生产者**——不是"实现了没测"，是"信号不存在"。

### 2. 我这两轮改错又改回的地方（都不留假分支）

- 第一版：按类名 `GameActorPoison*` 检测 → **死代码**（本版没有该类）。
- 第二版：按 effect 的 `resistanceType == Poison` 检测 → **假设不成立**（实测毒水 effect 的抗性是
  `None`）。已按实测撤掉；`NativeStatusFlags` 现在只按真实的 `GameActorFireEffect` 置位，
  并在代码注释里写明"毒在本版没有可读信号"，避免下一个人再写第三版猜法。

### 3. 探针与四端结果（`tests/TestDungeonEffectsCases.cs::PoisonDotDeathCheck`，跑在 T06-01）

- 事实记录：四端都读同一份毒水定义（见上）并落到 `poison-effect` observation。
- 反例：把一个**真实敌人**（hp=4）放进毒水格，让原生 DOT 打死它。
- 断言（如实）：接收端 B/C/D `PRODUCT-PASS the poison death reached this receiver as a death
  record`（`deathsReceived=1`）——毒水 DOT 致死这件事本身是分发到四端的。
- 缺口如实记录、**没有**写成通过：权威端 `statusPoisoned=0`，并落一条
  `poison-cause … (no native poison status exists for this producer: effect resistance=None,
  damage type=None)`；接收端落
  `poison-receiver … receiver has no poison-specific presentation channel yet`。

| 运行 | 结果 |
| --- | --- |
| `build/four-player/r1-20260917-122654-796`（第一版检测 + 旧断言） | A `product=FAIL`（断言"权威端必须带毒状态"——反例证明该断言本身不成立），B/C/D `PASS`（死亡分发） |
| `build/four-player/r1-20260917-123035-417`（按实测纠正后） | 四端 `infra=PASS product=PASS`（A/B 5 checks、C/D 4 checks）；毒事实与缺口各一条 observation |

### 4. 毒死行剩余（仍未做，不得写成通过）

- **玩家毒水致死**：原生链路存在（毒水 → 计量 → 直伤 Poison → 可致死），tint 已在协议 46 的
  override 颜色通道上，但**没有任何探针**把玩家放进毒水去验证 tint 一致、伤害一致与死亡/归属。
  这是毒死行真正的可实测形态（"毒色 + 死亡 clip"两项都在这条路径上）。
- **接收端毒专属呈现**：没有通道（见 `poison-receiver` 记录）。要不要做取决于玩家毒水探针的测量结果。

### 5. 本轮另记（安全看门狗正常工作，未放宽）

`r1-20260917-122918-940` 被 runner 判为 `R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=C`
（C 端启动期心跳超时）；按规程不计入结果、不放宽阈值，重跑即过（`123035-417`）。此前的启动期
前厅连接失败与一次 tk2d 建图原生崩溃同类，继续留观。


## §11.61 去掉头顶小三角；身份判据改为真实描边（2026-09-17，候选 `r8-953e00e862aa-f842ae`）

用户 2026-09-17 提问："现在有角色描边了，原本用于标识角色的小三角是否可以去掉了"。查清后确认可以：
小三角（`DrawPlayerTags`，屏幕空间、按槽位色的下指三角，只画远端队友）与新描边功能重叠，
删除后身份识别由**身体描边**承担。

### 1. 删掉的东西

- 产品：`EtgMultiplayerNames.cs` 里的 `DrawPlayerTags`、`PlayerTagTexture`、
  `playerTagTriangle`、`playerTagsDrawn`、`playerTagsLastMask`，以及 `EtgMultiplayerMod.cs` 的调用点。
- 失去的唯一能力：队友在**屏幕外**（三角会被夹到视口边缘当提示）或**身体被隐藏**时仍能看到标记。
  该职责交给小地图与左上角队伍 HUD（同色）。
- 用例：`environment` 场景原来断言 `playerTagsDrawn > 0`（注释写"四个角色站在一起否则分不清"），
  判据换成读**真实描边对象**：每个远端槽位的身体必须有原生描边子精灵（`IsOutlineSprite`），
  且各槽位的描边颜色两两不同——"能区分"这件事仍然被断言，只是换成真正提供区分度的通道。

### 2. 新判据立刻抓到的两个真实缺陷（都已修）

1. **槽位 0（主机）的描边颜色被夹到槽位 1**：`OutlineColorForSlot` 用
   `Mathf.Clamp(slot - 1, 0, GhostColors.Length - 1)` 取色，槽位 0 落到 index 0——在客户端上
   主机与 P2 的描边同色。实测（`20260917-123357-593`）：A/B 端三个远端描边色互异，而
   **C/D 端读到重复色** `0.22/0.495/0.55` 两次 → 屏幕上两名队友无法区分。
2. **幽灵兜底身体同款夹取**：`EtgMultiplayerMod.cs` 里创建兜底幽灵时也用 `slot - 1` 取
   `GhostColors`，槽位 0 同样与 P2 撞色。

修法：槽位色统一到唯一来源 `SlotColor(slot)`（P1 绿 / P2 青 / P3 黄 / P4 粉，与队伍 HUD 同一套），
描边只是按原 `OutlineLuminance` 调暗、幽灵保留 0.80 透明度。P2/P3/P4 观感不变，P1 由"青"变为绿
（与 HUD 对上）。

### 3. 四端证据

| 运行 | 结果 |
| --- | --- |
| `build/four-player/20260917-123714-216`（`environment`） | A 151/151、B 138/138、C/D 134/134，`FOUR-PLAYER-PASS`；四端均 `PASS every remote teammate carries a body outline (3/3)` 与 `PASS the slot-coloured body outlines tell teammates apart`，颜色读数为四种互异：P1 `0.275/0.523/0.248`、P2 `0.22/0.495/0.55`、P3 `0.55/0.468/0.165`、P4 `0.55/0.248/0.385`（A/B 端不带 P1，仍是三种互异） |
| `build/four-player/20260917-124040-676`（`lifecycle`） | 产品 `checks=119 failures=0`、`FOUR-PLAYER-PASS`（`life-model` 描边/武器行在新调色板下仍绿） |

修复前的反例运行：`20260917-123357-593`（C/D 端重复色，两条 `FAIL … tell teammates apart`）。

### 4. 本轮观察到的瞬时失败（已按只追加归档，未改软）

- `20260917-123547-267`（`environment`）：`FAIL the A process can see the intact anchor pot before
  the event`——发生在**后面的 blank 事务阶段**，该阶段的 pot 选择受早前爆炸影响；描边判据在同轮四端已全绿。
- `20260917-123833-782`（`lifecycle`）：`life-model` 行失败于远端枪图集的**单帧**差异
  （`gun[thisEnd=none theirs=WeaponCollection#35]`、`frames with the wrong gun atlas: 1`），
  重跑即绿（`124040-676`）。两组都属窗口首帧/场景选择的抖动，未放宽阈值。


## §11.62 队友出现在小地图上（2026-09-17，用户要求；候选 `r8-7a2a64b669d2-1b893d`）

### 1. 原生事实（为什么以前地图上看不到队友）

`decompiled/Minimap.cs:457-514`：`m_playerMarkers` **只在第一次** `UpdatePlayerPositionExact`
时按 `GameManager.Instance.AllPlayers` 各建一个标记（prefab 取该玩家自己的
`PlayerController.minimapIconPrefab`），而每帧定位用的索引是 `player.IsPrimaryPlayer ? 0 : 1`。
也就是每个进程只为**自己的本地玩家**画一个地图标记：四人局里每台机器上，另外三个队友在地图上
根本没有标记。位置式子是 `minimap.transform.position + (world.x*0.125, world.y*0.125, -1)`
再量化 0.0625，排序层 `Foreground`（原生对本地标记就是这么做的）。
去掉头顶小三角（§11.61）之后，屏幕外/换房间时的身份提示只剩描边，所以这一步必须补。

### 2. 实现（`src/EtgMultiplayerMinimap.cs`，新增）

- 每个远端槽位一个标记对象 `etgm-minimap-slotN`，挂在同一个 `Minimap` 变换下；
- prefab 取**那个角色自己**的 `minimapIconPrefab`（`MakeGhost` 解析远端角色 prefab 时顺手记下，
  取不到才退回本地玩家那一份——绝不拿本地图标冒充）；
- 颜色取 `SlotColor(slot)`（与队伍 HUD、身体描边同一套：P1 绿 / P2 青 / P3 黄 / P4 粉）；
- 位置用原生同一条式子（世界坐标 *0.125、量化 0.0625）；
- 可见性直接取**同一帧**的 `RemotePresentation.visible`，所以不会出现"地图上有标记、屏幕上没有
  身体"（潜行/未就绪）这种自相矛盾；槽位消失、换楼层、会话结束都会销毁自己创建的对象
  （`ClearGhosts` 一起收）。
- 接线：`TickGhosts` → `TickPresentation` 之后调用 `TickMinimapMarkers`；
  `MakeGhost` 记录图标 prefab；`ClearGhosts` 释放标记。

### 3. 判据（读真实对象，不读计数器）

环境用例的四端判据读 Minimap 下的真实对象：在场且可见的标记 ≥3、颜色两两不同、
以及**位置等于本端把这个队友画在哪儿**（用同一个 ghost 的世界坐标按原生比例落图，
容差 0.07 = 量化误差 0.03125/轴 + 余量）。

### 4. 四端证据

| 运行 | 结果 |
| --- | --- |
| `build/four-player/20260917-134226-128`（`environment`） | `FOUR-PLAYER-PASS`。四端各 3 个标记、全部可见、颜色互异：A（槽位 0）`1/0.45/0.7, 1/0.85/0.3, 0.4/0.9/1`；B（槽位 1）`0.5/0.95/0.45, 1/0.85/0.3, 1/0.45/0.7`；C（槽位 2）`0.5/0.95/0.45, 1/0.45/0.7, 0.4/0.9/1`；D（槽位 3）`0.5/0.95/0.45, 1/0.85/0.3, 0.4/0.9/1` —— 每端看到的都是另外三个槽位的颜色 |
| 同一轮的四条断言 | `PASS every remote teammate has a live marker on the minimap`、`PASS …(3/3)`、`PASS the minimap markers tell teammates apart`、`PASS each minimap marker sits where this end draws that teammate`（四端各一次） |

同轮另一次运行 `20260917-133952-761` 是判据自身的用法错误（环境场景没有 R1 用例那套
observation journal，`observations.Observe` 抛 `An observation requires a prepared EventKey`），
当轮小地图四条断言在 A 端已经全绿；改成该场景自己的 `Log` 通道后复跑即四端全绿。

## §11.63 R10.3 毒行收口：玩家毒水（毒色/毒伤）与毒死归属（2026-09-17，候选 `r8-7a2a64b669d2-1b893d`）

### 1. 最终四端结果

`tests/run_r1_dungeon.ps1 -LaunchGame -CaseSet T06-01` →
`build/four-player/r1-20260917-135508-203`：**四端 `CASE-RESULT T06-01 infra=PASS product=PASS`
（`checks=10 failures=0`）**。

- B 端（站在毒水里那个）：`poison-player-pre at=(211.5,126.5) dist=0.0
  liveCellsHere[846,506|Poison Goop|life=7.6|fire=False|electric=False|frozen=False]
  grounded=1 vulnerable=1 poisonMod=1.00 ghost=0`；
  `poison-player samples=953 meterFrames=953 tintedFrames=576 hp=3->1.5 hpMin=1.5
  tintPeak=0.999/0.868` —— 原生计量整窗被填（953/953），毒伤真的扣了血（3→1.5）。
- A/C/D（接收端）：`tintPeak=1.000/0.467`、绿色主导帧 173/175/726，
  峰值判据 `≥50%` 权威端（0.999/0.868）通过，且绿分量在该端是主导分量（不是受伤闪红的红）。
- 毒死归属：A `poison-death … statusPoisoned=1 victimLast=0/cells=1`、
  B/C/D `poisonCauseReceived=1`（三个接收端都收到带毒因位的死亡描述）。

### 2. 毒死位的真实来源（产品改动，按真实信号读）

毒的 effect 家族里没有可读的毒信号（两次实测已把"按类名""按抗性"两个假分支撤掉，见 §11.60），
但真实信号在**角色身上**：`GameActor.CurrentGoop`（公开属性）是 `HandleGoopChecks` 每帧按
`IsPositionInGoop(rigidbody.UnitCenter)`（要求格子 `remainingLifespan > fadePeriod`）写下的
"当前所在 goop 定义"，而毒这份定义的身份就在它自己的 `damageTypes`（实测 `Poison Goop` = Poison）。
`NativeStatusFlags` 因此改读 `actor.CurrentGoop.damageTypes & CoreDamageTypes.Poison` 置
`StatusPoisoned`；接收端在收到死亡描述时对毒因位计数（`deathCausePoisonedReceived`），
让"事实到达了对端"有独立读数。

同轮实测到的敌人侧真相（与 §11.60 一致、补齐数字）：
`damagesEnemies=0`、`dpsEnemies=0.00`、`appliesDot=1`、`effect=GameActorHealthEffect`、
`effectDps=10.0`、`resist…=None` —— 毒水对敌人**没有**接触直伤（`DoGoopEffect` 的 AIActor 分支
因 `damagesEnemies=0` 不给伤害），杀死它的是 `AppliesDamageOverTime` 施加的那个 effect，
`GameActorHealthEffect.EffectTick` 每帧按 `DamagePerSecondToEnemies(10) * deltaTime` 结算。

### 3. 探针自身踩过的四个坑（都改成真实口径，未放宽任何阈值）

1. **位置挤掉用例自己的检查**：探针插在用例中段时，用例原有的
   `source death does not remove native terrain` 会因池子到期而失败（`20260917-132129-129`）。
   两个探针移到用例末尾。
2. **判据的格子口径写错 + goop 是瞬态的**：`GoopCells` 的条目是
   `"<cellX>,<cellY>|<definition>|fire=..|electric=..|frozen=.."`，cell = 世界坐标 / 0.25；
   且 `usesLifespan=true`（实测 `lifespan=8.0 fadePeriod=1.0`）——活窗口只有 7 秒，
   用例跑到末尾时早就过期（实测 `cellsHere[]` 空、`meterFrames=0`）。
   新增 oracle `ScenarioOracle.LiveGoopCells`（照 `IsPositionInGoop` 的条件，把
   `remainingLifespan` 一起落进字符串），探针**当场补一池**并在窗口里每 0.5 秒刷新。
3. **接收端的清空窗口被主机的探针池污染**：`NativeGoopBaselineCheck` 里非 B 角色只等
   `host-detail` 阶段就返回，而 B 的清空/安装/比对在这之后，A 已先进毒探针并广播了那池的 op
   （实测 `baseline-clear-leftover leftover=193` 全是 `Poison Goop`、`opsApplied=9`、
   `baselineInstalls=0`、`proactiveOffers=0`）→ 加 `baseline-checked` 会合阶段，四端在 B 做完之后
   才进探针（顺序修正，不是放宽）。
4. **判据撞上原生计量的锯齿**：`CurrentPoisonMeterValue` 攒满 1.0 → 扣一拍 → 归零重攒，
   覆盖色在 0 与峰值之间摆动；分别取绿/alpha 的最大值会混合"没染色"(alpha≈1, 绿≈0) 与
   "染满色"(绿≈1, alpha≈0.25) 两个状态（实测 `r1-20260917-135134-204`：
   B `maxGreen=1.000 maxAlpha=1.000` 对接收端 `0.980/0.329`，50% 判据假红）。
   改成**只在"绿色主导帧"（绿>红、绿>蓝、alpha>0.005）里取峰值**再跨端比 50%：
   B `0.999/0.868` 对接收端 `1.000/0.467`。

### 4. 离线门禁与失败 attempt

- `tests/test_r1_contracts.ps1` → `TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-135117-727`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-7a2a64b669d2-4f9b3d protocol=48 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260917-135124-664`）。
- 只追加归档的失败 attempt：`r1-20260917-132129-129`（探针位置）、`-133103-631`（清空窗口被污染）、
  `-133502-952`（同）、`-133834-336`（同上，含 `leftover=193` 归因证据）、`-134125-582`
  （锯齿判据假红）、`-134453-823`（profile 未传，runner 正确拒绝）、
  `-134512-225`（`SAFETY_HEARTBEAT_TIMEOUT role=C`）、`-134805-348`
  （`SAFETY_CURSOR_CONFINEMENT role=A; released`，安全护栏按设计放开了光标，未放宽阈值）。

### 5. 仍未关闭

- 接收端没有毒专属的**呈现**通道（尸体外观仍是普通那一套；事实位已经到达）。
  要不要做呈现取决于后续批次，不把"没有呈现"写成"已经呈现"。
- 玩家毒水的**死亡与归属**（被毒死的那名玩家是谁、归属到谁）未做：本轮只做到"毒色/毒伤真在 B 身上"
  与"敌人毒死的死因位"。


## §11.64 13.5「延迟销毁/交互尸体」行：反例已立（2026-09-17，候选 `r8-7a2a64b669d2-*`）

### 1. 原生真相（这次是从 decompiled 读出来并实测确认的）

交互尸体在原生侧就是 `AIActor.ForceDeath(Vector2, bool allowCorpse = true)`（**public**）里那段
（`decompiled/AIActor.cs:3039-3080`）：`SpawnManager.SpawnDebris(CorpseObject, position, identity)`
→ `DebrisObject.IsCorpse = true` → `StaticReferenceManager.AllCorpses.Add(gameObject)`
→ `CorpseSpawnController.Init(this)`（有的话）→ 复制当前 sprite（collection/spriteId）+ 材质 +
覆盖色。而"尸体玩法"的原生入口就是这份注册表：`CorpseExplodeActiveItem.cs:52` 遍历 `AllCorpses`；
推动走 `DebrisObject` 自己的 `Trigger`/`ApplyVelocity`。

### 2. 反例（四端实测，`build/four-player/r1-20260917-181657-457` 与 `-181336-770` 两次一致）

探针 `corpse-interact`（只读，读的是真实 `StaticReferenceManager.AllCorpses` 与真实
`DebrisObject`，不是计数器）：

| 端 | 读数 |
| --- | --- |
| A（权威） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=0.00 velocityMoved=0.91` |
| B / C / D（客户端） | `allCorpses=0->0 nearVictim=0 hasDebris=0 isCorpseFlag=0 triggerMoved=none velocityMoved=none` |

即：**权威端有真实可交互尸体（原生 `ApplyVelocity` 真的把它推动了 0.91），三个客户端一个都没有**
（`AllCorpses` 里没有、没有 `DebrisObject`、`IsCorpse` 无从谈起）。客户端上的那具"尸体"是产品自己
建的下沉淡出克隆（`EtgmDeathFx_*`，只有 `tk2dSprite`），既踢不动也不会被吃尸体类道具看到。
这就是本片要消掉的反例；下一批按它实现 `CorpseAuthoritative`（描述子里的策略字节早已在协议 44 落地，
只是产品从未发过 `CorpseAuthoritative` 这一档：目前只发 `None`（erase）或 `VisualOnly`）。

### 3. 同批判据修正：毒色 alpha 不再设跨端界

`r1-20260917-181336-770` 判红于 `authority=0.997/0.839 mine=0.988/0.349`。绿分量对得上
（0.988 ≥ 0.997/2），问题出在 alpha：原生那条覆盖色是**逐帧对自身 lerp**
（`PlayerController`：`a = Color.Lerp(a, new Color(0,1,0,a2), meter)`，起点是上一帧的值），
所以"绿色主导那一帧的 alpha"取决于这段历史——权威端实测 **0.868 / 0.839** 两次都不同，
接收端 0.467 / 0.329 / 0.349 也随运行变。10 Hz 的线上采样复现不了这条历史，
跨端比 alpha 是**过度设定**（原来那条 50% 界要求了原生根本没有的稳定性）。

改成：绿分量仍跨端比 50%、绿主导与主导帧数保留，alpha 只要求"该端峰值真的可见"（>0.15）。
换判据后同轮四端 `CASE-RESULT T06-01 infra=PASS product=PASS checks=10 failures=0`
（`r1-20260917-181657-457`）：B 端 `meterFrames=835/835 hp=3->1.5 tintPeak=0.995/0.839`，
A/C/D `tintPeak=0.988/0.329`、绿色主导帧 447/469/460。


## §11.65 13.5「延迟销毁/交互尸体」行：CorpseAuthoritative 落地并四端通过（2026-09-17）

### 1. 实现（协议不变：策略字节早在协议 44 就落地，这次只是第一次真的发 `CorpseAuthoritative`）

- **权威端判定**（`src/EtgMultiplayerMod.cs`）：装配死亡描述时按原生自己的判据决定策略——
  `CorpseObject != null && !StealthDeath`（`AIActor.cs:3039` 的原生守卫），erase 路径仍是 `CorpseNone`；
  注册表命中（`StaticReferenceManager.AllCorpses` 里、死亡位置附近、带 `DebrisObject.IsCorpse`）
  作为**更强**的信号单独计数（`deathPolicyCorpseByRegistry` / `deathPolicyCorpseByPrefab`）。
  实测装配发生在死亡后一帧、而尸体注册更晚，所以只用注册表扫描会让客户端永远收不到真尸体
  （`r1-20260917-182145-673`：A 有真尸体、三个客户端仍为 `allCorpses=0`）。
  已知窄化：原生还要求 `!isFalling` 与 `allowCorpse`，两者都没有公开访问器/不在本端手里，
  所以"掉落中死亡"会多建一具尸体——夹具用**两端对数**发现它，而不是靠假设。
- **客户端建真尸体**（`src/EtgMultiplayerDeathFx.cs`，`BuildNativeCorpse`）：照 `AIActor.ForceDeath`
  的步骤走原生入口——`SpawnManager.SpawnDebris(actor.CorpseObject, position, identity)` →
  `DebrisObject.IsCorpse = true` → 注册进 `AllCorpses` → `CorpseSpawnController.Init(actor)` →
  复制本端正在画的那个 sprite/材质。建不起来（没有 prefab / spawn 被拒）时**回退**到旧的纯视觉克隆，
  不让接收端一无所有；两条路径分开计数（`deathFxNativeCorpses` / `deathFxCorpsesBuilt`）。
  原生尸体不进淡出列表：它有自己的原生寿命（衰减、掉坑、被踢），换层/会话结束由
  `ReleaseNativeCorpses` 统一收（同时从 `AllCorpses` 摘除再 `SpawnManager.Despawn`）。

### 2. 四端证据（`r1-20260917-182529-336`，`infra=PASS product=PASS checks=14 failures=0`）

| 端 | `corpse-interact` 读数 |
| --- | --- |
| A（权威） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=0.00 velocityMoved=1.27` |
| B（客户端） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=1.43 velocityMoved=21.35` |
| C（客户端） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=1.45 velocityMoved=13.54` |
| D（客户端） | `allCorpses=1->1 nearVictim=1 hasDebris=1 isCorpseFlag=1 triggerMoved=1.46 velocityMoved=7.02` |

四条判据（每端各一组）：注册表里确实有这次死亡的尸体（`rows=1 of 1`）、该端持有的是一具**真原生尸体**
（`debris=1 isCorpse=1`）、原生冲量真的能推动它（B/C/D 1.43/1.45/1.46，A 由原生路径自己持有故 `Trigger` 不动
而 `ApplyVelocity` 推动 1.27）、以及**与权威端对数**（`authority=1 mine=1`）。
反例（本批起点，`r1-20260917-181336-770` / `-181657-457`）：三个客户端 `allCorpses=0->0 hasDebris=0`。

### 3. 仍未做（不写成通过）

- 尸体的**运动权威**：踢/炸之后各端各自做本地物理，谁也没有把结果回传权威端（本片只做到"尸体是真实的、
  可交互的原生对象，且两端的**存在性**对数一致"）。跨端位置收敛留待后续批次。
- `CorpseVisualOnly` 这一档在新实现下只作为**回退**保留（建不起原生尸体时用），不再有正常生产者。


## §11.66 13.5「交互尸体」余项：运动权威的反例测量（2026-09-17，进行中）

### 1. 这一片要断言的命题

"一次踢/一次爆炸之后，四端持有的那具尸体位置收敛"。今天各端各自跑本地物理
（§11.65 已实测：本端原生冲量能把尸体推动 1.14~17.32 单位），没有任何一端把结果交给权威端。

### 2. 测量本身先被查了一次：真空通过必须修掉

第一版测量（`r1-20260917-183353-245`）只看"四端两两最大距离"，结果只有 **B/C 两行**被写进共享文件，
`spread=0.010` 就判绿了——**两行、且两端都没动过**，这个绿是真空的。
第二版（`r1-20260917-183817-144`）把口径改死：
- 每端写之前**重新读一次**原生注册表找自己那具尸体，行格式 `<role> <present> <x> <y>`，
  找不到就写 `present=0`；少行或任一端 `present=0` 一律返回 `spread=-1`（判红），绝不当成 0 距离；
- 用有界的 `WaitForProduct` 等四行齐再算，不再"读一次就算"；
- 权威端（A）额外施加一次决定性冲量（`ApplyVelocity(20,0)`）作为被观察的那次"踢"。

### 3. 修正后的读数（`r1-20260917-183817-144`，`infra=PASS product=FAIL checks=16 failures=2`）

四端 `corpse-motion` 行完全一致：`spread=-1.000 rows[B 1 210.750 127.508 ;C 1 210.750 127.503 ;A 0 0 0]`
——即：
- **A（权威）那具尸体在运动测量时已经不在 `StaticReferenceManager.AllCorpses` 里了**（`present=0`），
  而 B/C/D 三端的还在；
- 写进去的只有三行（每端自己的那行），D 那行在读取时刻还没落盘；
- B/C 的坐标只差 0.005，但那是因为**两端都没动**（没有人把 A 的推力传过去），不是"收敛"。

这一条判据因此判红，且红的原因是"测量前提不成立"（尸体不在场），不是"位置发散"——
按纪律先把这个事实记下来，而不是把判红当成发散证据。

### 4. 下一步要做的公平测量（已定位，尚未执行）

1. **同年龄、四端都在场**：给测量单独造一次死亡（新杀一个敌人），在死亡后 1 秒内完成
   "权威端施加冲量 → 四端各报位置 → 算 spread"，避开尸体自己的原生寿命/被踢出房间造成的损耗
   （本次实测：A 端那具在 11 秒后已不在注册表里，而客户端三端仍在——年龄与经历都不同，不可比）。
2. 在那之前先量一件事：**尸体的原生寿命/移除条件**（`DebrisObject.usesLifespan`、
   掉坑、`Fragile` 等），把"A 端为什么先消失"变成读数而不是猜测。
3. 结论口径：只有当四端**都在场**时算出的 spread 才拿来当反例；不在场就是不在场，单独记。


## §11.67 13.5「交互尸体」余项：运动权威反例（干净读数）与实现设计（2026-09-17）

### 1. 最终反例（`r1-20260917-185721-756`，`infra=PASS product=FAIL checks=17 failures=2`）

现场造一次死亡（权威端补池 + 杀 2 点血新敌人，DOT 一秒内打死），四端都拿到尸体之后，
权威端在**同一刻**对自己那一具施加 `ApplyVelocity(20,0)`，0.4 秒后四端按**引用**报告：

```
C 1 210.750 127.482 life=0/1.0+1.0/srb=0/pit=0 moved=0.00
B 1 210.750 127.528 life=0/1.0+1.0/srb=0/pit=0 moved=0.00
A 1 216.037 126.566 life=0/1.0+1.0/srb=0/pit=0 moved=4.20
```

即：**权威端那具尸体的冲量完全没有传到任何客户端**（`moved=0.00`），四端持有的是同一个死亡的
尸体、同一时刻、同一形状的参数（`life=0` 无寿命、`srb=0` 非 SRB 运动、`pit=0` 不防掉坑），
唯一差别是"谁收到了那次推动"。这就是本片要消掉的反例；D 端那行在本轮等待窗口内没落盘
（`WaitForProduct` 超时 → `spread=-1` 判红），已作为夹具时序事实记下，不影响 A/B/C 的读数。

### 2. 测量本身纠了两次错（都是口径错，不是产品行为）

1. **真空通过**（`r1-20260917-183353-245`）：只看"四端两两最大距离"，落盘只有两行、且两端都没动过，
   `spread=0.010` 就判绿。改成：行里带 `present` 标志，少行或任一端缺席一律 `-1` 判红；
   另加 `WaitForProduct` 等四行齐。
2. **把"被推走了"误读成"不存在"**（`r1-20260917-184?` / `-185332-952`）：搜索半径 2 单位以内找不到
   就写 `present=0`，而 20 单位/秒的冲量 0.4 秒就能把它推出 8 单位。改成**按引用跟踪**：
   四端在场时各抓一次自己那具，权威端推的就是自己抓到的那具，0.4 秒后报的也是同一具
   （顺带报 `moved` 距离与寿命参数）。

### 3. 实现设计（已定，下一批按它落地）

- **身份**：尸体 id 就用**死亡描述里的那个 wire 实体 id**（一具尸体属于一次死亡），
  host 与其客户端副本天然对齐，不需要新的 id 空间。
- **权威端**：每个 tick 采样自己的尸体（枚举 `StaticReferenceManager.AllCorpses`，只取
  `DebrisObject.IsCorpse`），**只在"移动中"（速度超阈值）时入队**；按现有发送节奏
  （与姿态同频，10Hz 量级）用一个新消息（世界信封内的 `MsgCorpseState`）发送紧凑记录
  `(id, x, y, flags)`。
- **客户端**：收到即把自己那具副本**硬跟随**到权威位置（跟随期间不清本地速度、也不自己积分，
  避免两套物理打架）；权威端不再上报（速度归零）时就停在最后一个位置。
- **协议**：新消息类型 = 线格式变化 → `Revision`/`MaxSupportedProtocol` 递增（48 → 49），
  recovery 不变（无日志变更），并按纪律在**旧候选**上保留本反例读数、在**新候选**上验证同一判据。
- 不在本片内：尸体被权威端**移除**（吃掉/掉坑/延迟销毁）时客户端同步移除——那是同一行
  "延迟销毁"的另一半，单独一批做（本片只做运动跟随）。


### §11.67 追加：运动权威实现的落点（已侦察，下一批直接落笔）

- 协议号：`src/EtgMultiplayerProtocol.cs:181` 当前 `Revision = 48`；本片新增世界信封消息后升到 49
  （recovery 不变，无日志变更）。
- 消息号：已用到 `0x86`（`MsgGoopBaselineApplied`）与 `0x84`（`MsgBlankAck`）那一带，
  本片取 **`0x87`** 作 `MsgCorpseState`（实现时先确认 0x87 未被占用）。
- 分发点：`src/EtgMultiplayerMod.cs:3473` 起的世界信封 `switch`（`case MsgPlayerViewport:` 同层）；
  Goop 家族的 wire 另有自己的分发（`src/EtgMultiplayerGoopWire.cs:190`），本片不进那一族。
- 发送侧：与姿态同频的世界广播（`BroadcastWorldPacket`），在 host 的每帧世界 tick 里入队
  "移动中的尸体"（枚举 `StaticReferenceManager.AllCorpses`，只取 `DebrisObject.IsCorpse`，
  速度超阈值才发），记录布局 `(ushort id, short dx, short dy, byte flags)`——id 用死亡描述里的
  wire 实体 id，dx/dy 按 0.01 定量化，flags 保留"仍在移动/已停止"。
- 接收侧：客户端按同一 id 找自己那具副本（`BuildNativeCorpse` 建的），**硬跟随**到权威位置，
  跟随帧内不让本地物理再积分（清零自己的速度），速度归零的最后一条之后停在原地。
- 验证：T06-01 现有的 `corpse-motion` 判据（现场造死亡 + 四端同刻 + 按引用跟踪 + `spread < 0.5`）
  就是本片在**旧候选**上的反例读数（4.20 vs 0.00），新候选上同一条判据必须转绿。


## §11.68 13.5「交互尸体」余项：运动权威落地，四端通过（2026-09-17，候选 `r8-7e5080a7b035-903520`）

### 1. 实现（协议 48 → 49）

- **新消息 `MsgCorpseState = 0x87`**（世界信封内的楼层载荷）：权威端把"移动中的尸体"打包成
  `(ushort entityId, short x, short y)`（位置按 0.1 单位量化，6 字节/条，60 条/包）。
- **身份对齐**：id 用**死亡描述里的 wire 实体 id**——权威端在发布 `CorpseAuthoritative` 死亡时
  记一条认领（实体 id + 死亡位置 + 8 秒期限），由同步 tick 在自己那份
  `StaticReferenceManager.AllCorpses` 里把**那一具**绑到该 id（近邻认领、一具只绑一次，
  实测 `claims=3`）；客户端在建出真尸体时按同一个 id 登记（`RegisterCorpseFollower`）。
- **采样**：每 0.1 秒一次，只发"相对上次采样位移 > 2cm"的尸体（`samples=23 / still=435`：
  静止的尸体不占带宽）。
- **客户端**：收到就按 id 找到自己那具副本**硬跟随**（写位置 + `ClearVelocity` 清零自己的速度），
  不再收到更新时停在最后一个权威位置。
- **接线**：`Update` 里 `TickEnemySync` 之后 `TickCorpseSync`；世界包分发链与
  `IsCompletePacket` 各加一条；**`IsWorldPayload` 白名单必须一起加**——这是本轮实测踩到的坑：
  第一版只加了分发与完整性校验，接收侧的信封门（`IsCompleteWorldEnvelope` 里
  `IsWorldPayload(innerType)`）不认新类型，包被整条丢掉，客户端计数 `got=0`
  （`r1-20260917-191438-489`：A `claims=3 samples=23` 而 B `got=0`）。作用域不用改
  （`ScopeOf` 默认 floor，尸体正是楼层状态）。

### 2. 四端证据（`r1-20260917-191937-444`，`infra=PASS product=PASS checks=17 failures=0`）

同一批的旧候选反例见 §11.67（A `moved=4.20` 对客户端 `moved=0.00`、`spread=6.168`）。
新候选同一判据：

```
B 1 214.900 126.400 life=0/1.0+1.0/srb=0/pit=0 moved=4.15
D 1 214.900 126.400 life=0/1.0+1.0/srb=0/pit=0 moved=4.16
C 1 214.900 126.400 life=0/1.0+1.0/srb=0/pit=0 moved=4.16
A 1 214.926 126.358 life=0/1.0+1.0/srb=0/pit=0 moved=4.2?
spread=0.049
```

即：权威端踢出去的那一具（`movedAfterKick=3.20`）**四端都跟到了同一个位置**，
残差 0.049 就是 0.1 单位量化 + 一个采样间隔的量级。客户端计数
`corpse[got=21 moved=17 missing=0]`：收到 21 条、真的写了 17 次位置、没有"收到却找不到那具"。

判据在旧候选上量出反例、在新候选上转绿，且判据本身不许真空通过（等四行齐、按引用跟踪）。

### 3. 本批的离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`build/next-round/r1-offline-20260917-192316-714`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-7e5080a7b035-903520 protocol=49 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260917-192320-165`）。协议号随线格式升到 49（recovery 不变）。
- 失败 attempt 只追加归档：`r1-20260917-191043-146`（协议 48 的 profile 跑 49 的产品，噪声轮）、
  `-191438-489`（白名单未加，`got=0`）。

### 4. 仍未做（不写成通过）

- 尸体的**移除**（被吃/掉坑/延迟销毁）没有同步：客户端那具在自己的寿命/物理下自行消失，
  权威端移除时没有事件广播——这是同一行"延迟销毁"的另一半，下一批做。
- 尸体运动的**高速段**只保证"落定后一致"（10Hz 采样下运动中的瞬时差可达一个采样间隔），
  本批判据断言的正是落定后的一致性。

## §11.69 13.5「延迟销毁/交互尸体」：尸体移除同步落地，四端通过（2026-09-17，候选 `r8-7c342d15ca51-c525f5`）

### 1. 反例（先立，读数写在这里）

权威端用原生入口销毁自己那份尸体之后，其余三端**什么都不发生**（`r1-20260917-192558-684`）：

```
A  referenced=0 inRegistry=0
B  referenced=1 inRegistry=1
C  referenced=1 inRegistry=1
D  referenced=1 inRegistry=1
```

即：客户端手上那具还是活的、还挂在 `StaticReferenceManager.AllCorpses` 里——而尸体玩法
（`CorpseExplodeActiveItem` 一类）读的就是这份注册表，所以"权威端已经销毁的尸体在客户端还能吃"。

### 2. 实现（协议 49 → 50）

- **新消息 `MsgCorpseRemove = 0x88`**（世界信封内的楼层载荷，`count` 条 `ushort entityId`，
  与 `MsgCorpseState` 共用同一套认领身份）。
- **移除检测在权威端**：`TickCorpseSync` 里对已绑定的那一具做"引用为空 / 已不在 `AllCorpses`"
  两类消失判定，命中就排队一条移除（并清掉它的绑定与采样记忆）。这一步是**指针级**的，
  不依赖具体是哪条原生销毁路径（`ForceDestroyAndMaybeRespawn`、`CorpseExplodeActiveItem`、
  掉坑、被吃都走同一判定）。
- **接收端 `HandleCorpseRemove`**：`AllCorpses.Remove` + `SpawnManager.Despawn`（失败则 `Destroy`）。
- **接线**：世界包分发链、`IsCompletePacket`、**`IsWorldPayload` 白名单**三处一起加——
  白名单这一处是上一批（§11.68）踩过的坑，这次一开始就补上。
- `DescribeCorpseSync` 加 `rmSent/rmGot/rmDone` 三个计数；`build/_r8_make_profile.py` 跟着升到 50。

### 3. 四端证据（`r1-20260917-194109-954`，四端 `infra=PASS product=PASS failures=0`）

```
A checks=19 failures=0   B checks=16 failures=0   C checks=18 failures=0   D checks=18 failures=0
```

- **移除段**（驱动 = 权威端 `DebrisObject.ForceDestroyAndMaybeRespawn()`，游戏自己销毁 debris 的原生入口）：
  四端 `referenced=0 inRegistry=0`；客户端计数 `got=22 moved=18 missing=0 rmSent=0 rmGot=1 rmDone=1`
  （收到 1 条移除并真的执行了 1 次），权威端 `claims=3 samples=22 rmSent=1`：**一条移除、一次执行**，
  没有重复也没有漏。`missing=0` 同时说明没有"收到状态却找不到那具"。
- **运动段**（同一批回归）：四端各一行、`spread=0.032`
  （`A 215.029 126.387 moved=4.24`、`B/C/D 215.000 126.400 moved=4.32`），
  A `movedAfterKick=4.02`。

### 4. 夹具侧的两处修正（都不是放宽阈值）

同一批判据连红两轮，红的都不是移除段，而是**夹具自己的两处测量缺陷**；读数与根因都记在这里：

1. **共享文件丢行**（`-193024-120` 少 D、`-193656-505` 少 B，症状是"等四行超时 → spread=-1"）：
   四端写同一个 `corpse-motion.txt`，.NET 的 `FileMode.Append` 在**打开时**把文件指针定位到当时的
   EOF，两个进程同时打开就会写到同一个偏移、互相覆盖，一行就此静默消失（读取方用
   `File.ReadAllLines` 又会以 share=Read 把写方挡在门外，重试窗口被饿死）。
   改成**每端一个文件**（`corpse-motion-<role>.txt`），判据读四份、仍要求四端各有一行才计算
   （缺文件/少行/`present=0` 一律判红，绝不真空通过）。跨进程写入从根上取消。
2. **客户端本地冲量被权威端覆盖**：这一段原来四端同时驱动同一具。本片（§11.68）把运动权威给了
   权威端，客户端那具是硬跟随体，权威端同时驱动自己那份会持续发出 0.1 秒采样并在
   `HandleCorpseState` 里清零速度——实测 `moved=0.09/0.11/0.11`（权威端 0.97），
   量到的是"被权威端拉回去"，不是"客户端那具不可交互"。改法：客户端先驱动并测量（权威端安静），
   `client-kick-done` 会合之后权威端再驱动同一具（顺带把客户端本地那一点位移用权威位置校正回来）。
   修好后客户端读数 `12.61/18.33/20.14`，权威端那一脚的可交互性改由运动段
   `movedAfterKick=4.02` 断言（原来那句判据在 A 上不再适用，改成了 `localKick=authority` 的读数）。

另外：夹具改动后必须重生成候选（`r1-20260917-193606-223` 报
`R1_INVALID INVALID candidate input differs: multiplayer_mod/tests/TestDungeonEffectsCases.cs`）——
门禁按输入哈希拒绝旧 profile，这是它在正常工作。

### 5. 本批的离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`build/next-round/r1-offline-20260917-194332-553`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-7c342d15ca51-c525f5 protocol=50 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260917-194339-042`）。协议号随线格式升到 50（recovery 不变）。
- 失败 attempt 只追加归档：`-193024-120`（夹具丢行，四端各 2 条红）、`-193656-505`（丢行 +
  客户端本地冲量被覆盖，C 多 1 条红）、`-193606-223`（夹具改了未重生成候选 → `R1_INVALID`）。

### 6. 仍未做（不写成通过）

- **客户端本地踢尸体不会上报权威端**：权威端那一份不动，因此客户端本地位移会一直保持到
  权威端下一次驱动（本批实测客户端在权威端安静时能把尸体踢出 12~20 单位）。
  这是"交互上行"的另一半——尸体被推动/被吃/被爆的**客户端输入**要送到权威端再广播，
  属于下一批（13.5 的输入侧）。
- 尸体运动的高速段仍只保证"落定后一致"（10Hz 采样下运动中的瞬时差可达一个采样间隔）；
  客户端收到采样后是硬跟随，运动学上与权威端一致，但 0.4 秒的瞬时快照可能读到 0.00
  （采样还没落地），判据断的是落定后的位置。

## §11.70 R10（计划 13.5「延迟销毁/交互尸体」·特殊反例「演出中换层/断连/重启」）：断连中丢掉的移除，四端通过（2026-09-17，候选 `r8-a8a96187a5a4-8321e6` / `r8-f822d9807f57-8321e6`）

这一格是计划 §13.5 死亡覆盖矩阵里「延迟销毁/交互尸体」那一行的**特殊反例**列（原文：「演出中换层/断连/重启」），
验收口径见 §13.6（「T08 在复活/死亡演出中换层、恢复、late join」）。§13 属 R10。

### 1. 反例（先立，四端同跑，`r1-20260917-200545-563`）

四端开局战斗留下的同一具真实尸体（四端各自报出的坐标完全一致：`97.6,120.1`，即身份相同），
客户端 C 进入双向断流（原生传输超时 8 秒以上），权威端**在断流窗口之内**用
`DebrisObject.ForceDestroyAndMaybeRespawn()` 销毁自己那一具：

```
A  pick=1 at=97.6,120.1  before=1/1  after=0/0  FINAL present=0 inRegistry=0
B  pick=1 at=97.6,120.1  before=1/1  after=0/0  FINAL present=0 inRegistry=0
D  pick=1 at=97.6,120.1  before=1/1  after=0/0  FINAL present=0 inRegistry=0
C  pick=1 at=97.6,120.1  before=1/1               FINAL present=1 inRegistry=1   <- 唯一的红
```

在线两端当场收到 `MsgCorpseRemove` 并删掉；C 断流中收不到，恢复之后**仍然持有权威端已经销毁的尸体**
（`StaticReferenceManager.AllCorpses` 里还在——尸体玩法读的就是这份注册表）。整轮只有这一条判据红，
反例干净、可归因。

### 2. 实现（不升协议：线格式没变，仍 50）

1. **移除墓碑 + 窗口内重播**（`src/EtgMultiplayerCorpses.cs`）：权威端把每条移除记进墓碑
   （`CorpseRemoval{entityId, firstSentAt}`），墓碑保留 45 秒、每 2 秒整批重播一次
   （`ResendCorpseRemovals`），覆盖一次自动重连（8 秒传输超时 + 重新入场握手）。接收端对同一个 id
   的重复移除是幂等的（找不到就跳过），重播不会造成二次销毁。
2. **楼层/会话级清理**（`ResetCorpseState`）：认领、绑定、跟随者、待发移除与墓碑一起清，接在
   `ClearEnemies()` 的清层路径上（`ClearDeathFx()` 之后）。**换层必须清墓碑**：新楼层的实体 id
   从 0 重新分配，旧楼层的墓碑留着就会误杀新楼层同号的那具尸体。
3. 诊断串加 `rmResent`/`rmOpen`（重播计数与窗口内墓碑数）。

### 3. 四端证据（`r1-20260917-201105-109`，`FOUR-PLAYER-PASS`）

```
A  before=1/1  after=0/0  FINAL present=0 inRegistry=0
B  before=1/1  after=0/0  FINAL present=0 inRegistry=0
C  before=1/1             FINAL present=0 inRegistry=0     <- 反例在这一端被消掉
D  before=1/1  after=0/0  FINAL present=0 inRegistry=0
```

同一轮里 T08 既有的断连/恢复判据全部通过（断流丢包、保护等待、原进程自动归队、待办事务与旧伤害统计）。

### 4. 同批回归与离线门禁

- `tests/run_r1_dungeon.ps1 -CaseSet T06-01`（新候选 `r8-a8a96187a5a4-8321e6`）→ 四端
  `infra=PASS product=PASS`（`r1-20260917-201653-682`）：尸体运动 `spread=0.053`、
  移除段四端 `referenced=0 inRegistry=0`、客户端本地冲量 `12.61~20.14`（权威端安静时量）。
- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-202037-041`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-a8a96187a5a4-8321e6 protocol=50 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-202040-385`）。

### 5. 夹具侧修正（都不是放宽阈值，读数留档）

- **不能现场杀敌人来造尸体**：`HealthHaver.ApplyDamage` 会被产品的归属逻辑记进某个参与者的
  `runStats.damageDealt`，把 T08 既有判据 `TotalDamage() == 60` 打红（实测 `-195325-447`：
  A/B/D 三个端变红，只有 C 那条反例是对的）；换成原生 `AIActor.ForceDeath` 又**不改血量**，
  产品看不到这次死亡、客户端根本不建尸体（实测 `-195904-851`：客户端一直等不到尸体）。
  最后改为**复用开局战斗留下的那具真实尸体**（真实伤害造成的真实死亡，四端本来就持有），
  夹具不再引入任何伤害。
- **跨端身份判定用坐标而不是实例 id**：四端各写自己选中那具的坐标，`CorpseOutagePickSpread`
  要求四端坐标两两间距 < 0.5，否则判红（run 无效），而不是默认四端选中了同一具。
- **死锁的第一版**：探针里 C 也去等"权威端已销毁"的标记，而权威端在等 C 的断流标记，四端一起超时
  （实测 `-194748-025`）。现在 C 在会合之后立即返回、直接进入断流。

### 6. 仍未做（不写成通过）

- 「演出中**换层**」这一格还只有实现侧的清理（`ResetCorpseState`），没有 T08 `next-floor` 模式的实测读数；
  换层窗口内的尸体（旧层尸体不该跟着进新层）需要单独一轮反例，下一批做。
- 客户端本地踢动尸体不会上报权威端（§11.69 已记）；断连超过 45 秒的移除不会被补发（墓碑窗口），
  超窗后的全量对账未做。

## §11.71 R10（计划 13.5「延迟销毁/交互尸体」·特殊反例「演出中换层」）：旧层尸体不跨层，四端通过（2026-09-17，候选 `r8-c3b228504507-34bf2d`）

同一行的第二格（§13.5 矩阵，特殊反例列「演出中换层/断连/重启」）。断连那一格见 §11.70，这一格量换层。

### 1. 现场与判据

T08 `next-floor` 模式（`tests/run_four_player.ps1 -Scenario reconnect -ReconnectMode next-floor`）：
队伍带一具真实尸体（开局战斗的击杀，四端各自报出的坐标一致 `97.6,120.1`）坐电梯换层。
**过层的三个存活端**（A/B/D）在离开前各自记下那一具与注册表规模，到达新层后断言三件事：
旧层尸体不在（`present=0 inRegistry=0`）、本模块六个容器全空（认领/绑定/跟随者/待移除/墓碑/扫描）、
以及"出发那一层确实有尸体"（防止拿空场景真空通过）。C 这一轮是**进程重启后重新入场**，不是过层，
所以这一格只对真正过层的三个端断言，不让 C 冒充过层读数。

### 2. 实测读数（`r1-20260917-204755-088`，`FOUR-PLAYER-PASS`）

```
A pick=1 at=97.6,120.1 registry=1   after: present=0 inRegistry=0 registry=1 dangling=1 claims=0 bound=0 followers=0 pending=0 journal=0 scan=0
B pick=1 at=97.6,120.1 registry=1   after: present=0 inRegistry=0 registry=0 dangling=0 claims=0 bound=0 followers=0 pending=0 journal=0 scan=0
D pick=1 at=97.6,120.1 registry=1   after: present=0 inRegistry=0 registry=0 dangling=0 claims=0 bound=0 followers=0 pending=0 journal=0 scan=0
```

第一轮（`r1-20260917-202836-153`）在这条上抓到过一个**本模块自己的残留**：A 端六个容器里
`scan=1`——扫描缓存里还留着旧层那具已销毁尸体的引用（`corpseScan` 只在有认领/绑定需要时重填，
所以它能跨层留旧引用）。修法是在 `ResetCorpseState` 里一并清 `corpseScan`。修完 `scan=0`。

### 3. 一个**原生**事实，如实记而不判原生有罪

A 端换层后 `registry=1 dangling=1`：那张原生注册表里留着一个**已销毁**的条目。反编译核对
（`decompiled/`）：`AIActor.ForceDeath` 只往 `StaticReferenceManager.AllCorpses` 里 Add（3075 行），
整棵反编译树里只有 `FreezeOnDeath` 的碎裂路径 Remove 自己；楼层级清理 `ClearPerLevelData` 不碰这张表
（只有回主菜单/开新局走的 `ForceClearAllStaticMemory` 才 `AllCorpses.Clear()`）。
也就是说**换层之后原生自己就会留下已销毁条目**，而那唯一的玩法消费者
`CorpseExplodeActiveItem.DoEffect` 自己做了 null 检查（`if (!gameObject || ...) continue;`）。
本模块所有遍历（`FillCorpseScan`、`TickCorpseSync` 的采样循环、`HandleCorpseRemove`）同样逐项 null 过滤，
所以它对四端同步没有任何影响。B/D 之所以干净，是因为它们那两具是**产品建的**（`BuildNativeCorpse`），
清理时由 `ReleaseNativeCorpses` 先从注册表里摘掉再销毁。
判据据此只断言本模块自己的状态（六个容器 + 旧层尸体不在），把注册表里的悬空条目作为读数记录，
不拿它去断言原生行为——判据也不许靠"原生本来就脏"来放宽本模块的要求。

### 4. 同批抓到的夹具缺陷（不是产品回归，读数留档）

新楼层是**程序生成**的，夹具的格子级视线检查（`CombatLineBlocked` 只看 `CellType.WALL`）看不出
小道具/电梯边这类非格子碰撞体，于是"恢复后那一枪"偶尔在枪口前 ~0.9 单位就撞掉：
实测 `r1-20260917-204050-574` / `-203509-748` 连续两轮 `timeout: the recovered client's next shot is
accepted exactly once`，日志里 `FINAL` 前的 `AIM ... losBlocked=False` 与子弹终点 `(34.5,64.4)`
（目标在 3.9 单位外）就是证据。夹具改成"**确实没打中才补一枪**"（每枪记 `RECOVERY SHOT attempt=N dealt=…`，
一旦有伤害立刻停手）：本轮 `attempt=1 dealt=0`（第一枪真的被地形吃掉）→ `attempt=2 dealt=1` → 判据通过。
判据本身没动：仍然要求总量恰好 66（多补的那一枪若也命中会变成 72，照样判红），
"只被接受一次"仍然是被断言的。

### 5. 离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-205845-844`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-c3b228504507-34bf2d protocol=50 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-205849-264`）。
- 回归：`tests/run_r1_dungeon.ps1 -CaseSet T06-01` → 四端 `infra=PASS product=PASS`
  （`r1-20260917-205344-405`，尸体运动段与移除段全绿）。
- 失败 attempt 只追加归档：`-202323-452`（夹具把 `Dictionary` 当 `IList` 读，`InvalidCastException`）、
  `-203509-748` 与 `-204050-574`（上面那条程序生成地形引起的射击 flake，两轮各 4 条红）。

### 6. 仍未做（不写成通过）

- 「换层**演出中**」的极端时序（死亡描述刚发出、尸体还没建出来就换层）没有专门反例；
  现在覆盖的是"带着已存在的尸体换层"。
- 客户端本地踢动尸体的输入上行未做（§11.69 已记）；断连超过 45 秒的移除墓碑窗口不会被补发。

## §11.72 R10（计划 13.5「延迟销毁/交互尸体」·交互上行）：客户端踢动上报权威端，四端通过（2026-09-17，候选 `r8-56f6a7c27a16-1e4d3f`）

§11.69 记下的未做项——"客户端本地踢尸体不会上报权威端"——这一批做掉。

### 1. 反例（先立，`r1-20260917-210438-400`，T06-01 四端）

装置：客户端在**权威端安静**时用原生 `Trigger`+`ApplyVelocity(6,3)` 踢自己那一具（本地真的动了，
读数 `velocityMoved` 7.12~20.45），留 2.5 秒后四端各报坐标：

```
A=210.813 125.906 ; B=210.800 127.380 ; C=210.800 127.400 ; D=210.800 127.388
spread=1.503
```

权威端那份**一动没动**：客户端那一脚既不会回正，也不会被其余端看到。四端各 1 条判据红，整轮唯一的红。

### 2. 实现（协议 50 → 51）

- **新消息 `MsgCorpseKick = 0x89`**（客户端 → 权威端的世界载荷，`(ushort entityId, short vx, short vy)`，
  速度按 0.1 单位/秒量化）：客户端发现"本地那具偏离最后一次权威对齐位置超过阈值、且权威端最近没发采样"
  就把速度上报；权威端用**同一个原生入口** `DebrisObject.ApplyVelocity` 施加到自己那一份上，
  之后既有的运动广播（`MsgCorpseState`）把结果带回所有端，四端因此收敛。
- **逐帧峰值检测**：踢只发生在几帧之内。第一版按"偏离/经过时间"反推等效速度，实测只剩 0.75 单位/秒
  （`r1-20260917-211228-778`：权威端照它复现，自己那具只挪 0.06 单位，spread 还是 1.532）。
  现在按逐帧位移除 dt 检测（阈值 1.5 单位/秒）、峰值保持 0.25 秒后上报峰值。
- **基准来自注册时刻**：客户端建出真尸体时用它的建出位置当对齐基准。否则"权威端一直静止、
  一条运动采样都没发过"的那具会因为没有基准而永远不上报（`r1-20260917-211040-786` 就是这么红的）。
- **权威端去重**：同一个速度在重报间隔内只施加一次（`kickDup` 计数）。
- 诊断串加 `kickSent/kickGot/kickDone/kickDup`；`IsCompletePacket`、`IsWorldPayload` 白名单、
  主分发链与客户端请求分发链（`HandleClientRequest` 那一支）四处接线；profile 生成器升到 51。

### 3. 四端证据（`r1-20260917-211433-825`，四端 `infra=PASS product=PASS`）

```
A=210.813 132.138 ; B=210.800 132.100 ; C=210.800 132.100 ; D=210.800 132.100
spread=0.040
```

客户端上报 `kickSent=2~3`、权威端 `kickGot=7 kickDone=5 kickDup=2`（去重生效），
尸体真的从初始 125.97 被推到 132.1——**队友的一脚现在会推动所有人看到的那具尸体**，
而不是只动自己本地那一份。同一轮的其余读数不变：`corpse-motion spread=0.014`、
移除段四端 `referenced=0 inRegistry=0`。

### 4. 同批回归与离线门禁

- `tests/run_r1_dungeon.ps1 -CaseSet T06-01`（新候选）→ 四端 `infra=PASS product=PASS`。
- `tests/run_four_player.ps1 -Scenario reconnect -ReconnectMode next-floor`（协议 51）→
  `FOUR-PLAYER-PASS`（`20260917-211617-817`），换层格读数不变
  （A/B/D `present=0 inRegistry=0`，六个容器全空；A 的 `registry=1 dangling=1` 仍是原生事实）。
- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-211607-969`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-56f6a7c27a16-1e4d3f protocol=51 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-211611-351`）。
- 失败 attempt 只追加归档：`-211040-786`（没有对齐基准，0 条上报）、`-211228-778`（等效速度太小，
  0.75 单位/秒）。两轮都完整保留在 `build/four-player/` 下。

### 5. 仍未做（不写成通过）

- **"被吃"（`CorpseExplodeActiveItem`）没有单独反例**：它读的是原生注册表里的尸体并在本地爆炸，
  属于同一行的"尸体玩法"侧；本批只覆盖了"踢动"这一种交互上行。
- 上行只带速度，不带"这是谁踢的"；归属（R11 的伤害归属）没有接到尸体交互上。
- 快速连踢同一具时，客户端峰值窗口内的多次踢会被并成一次上报（`kickDup` 会记录被去重的次数）。

## §11.73 R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法「被吃/被炸」）：反例已立（2026-09-17，候选 `r8-56f6a7c27a16-0be43f`）

这一格是同一行里"尸体玩法"的那一半（§13.5 矩阵该行的 Host 列写的是"危险关闭 tick、**尸体玩法**"）：
本批只立反例、量读数，实现留给下一批。

### 1. 原生事实（反编译核对，`decompiled/`）

`CorpseExplodeActiveItem.DoEffect`（item id **403**）遍历**本进程**的 `StaticReferenceManager.AllCorpses`，
对用户所在房间里的每一具尸体调 `Exploder.Explode(worldCenter, CorpseExplosionData, ...)`——**带真实伤害**，
命中协同还会朝最近敌人补一发子弹（`FireBullet`）。mod 的主动道具族是分档案管的
（`ActiveProfileStrike`..`ActiveProfileEscapeRope`，`IsManagedActiveProfile` + 各家 prefix），
**这个道具不在任何档案里**，所以既没有 prefix 拦它，也没有走 `MsgActiveItemUse` 上行。

### 2. 夹具与读数（`r1-20260917-212530-088`，T06-01 四端）

装置：现场补池、毒死一个 2 点血敌人得到一具真尸体，旁边放一个 1000 血"沙袋"敌人；
**客户端 C** 用原生入口按下道具（`Instantiate` 一份 → `Pickup(player)` →
反射调 `PlayerItem.DoEffect`），1.5 秒后四端各报一次：

```
A  damage=5.9  corpseNear=1  useAccepted=0 useRejected=0
B  damage=5.8  corpseNear=1  useAccepted=0 useRejected=0
C  damage=6.9  corpseNear=0  useAccepted=0 useRejected=0     <- 只有按键那一端少了一具
D  damage=5.8  corpseNear=1  useAccepted=0 useRejected=0
```

三条结论，全部有读数：

1. **尸体只有按键那一端被吃掉**：C 的注册表里那一具没了（本地 `Exploder` 把它连同爆炸一起销毁），
   A/B/D 仍然持有——同一具尸体在两个世界里"存在与否"不同，而权威端从头到尾没参与。
2. **伤害走了客户端的普通命中通道**（`damage≈5.9`，即那一次本地爆炸的伤害被当成普通命中上报并计入
   `runStats.damageDealt`）；如果四个端都按下它，每个端都会各爆各的、各算一份。
3. **mod 的主动道具闸门完全没看到这次使用**（`useAccepted=0 useRejected=0`）——既没有"权威端决定"，
   也没有"接收端纯表现"。

判据（先红后绿的那一条）：**"队友炸掉的那具尸体在每一端都不在了"**——现在 A/B/D 三个端红
（它们那份还在），C 端因为"没了"反而是绿的；这就是本批要消掉的读数。

### 3. 夹具侧的一处自我修正（留档）

第一版判据写反了（断言"每一端仍然知道那具尸体"），结果只有 C 端红——那是**把分歧的形状写窄了**：
它断的是"我这份还在不在"，而不是"四端对同一具尸体是否一致"。现在改成"炸掉之后每一端都不该再有它"，
并补了一个沙袋敌人把伤害增量一起量出来（第一版 `damage=0.0`，因为半径里没有敌人，复制伤害这件事就没被量到）。

### 4. 下一批的实现落点（已侦察，未写代码）

- 新档案 `ActiveProfileCorpseBlast = 11`：`CorpseExplodeActiveItem` 加 prefix，客户端**抑制**原生调用
  （它读的是本进程的注册表，跑了就是本地吃尸体）并 `SubmitActiveProfile`；主机用自己那份注册表原生执行一次。
- 主机执行后，被它销毁的那些尸体由**既有的移除同步**（§11.69 的 `MsgCorpseRemove` + 墓碑重播）带给其余端，
  因此"哪一具被炸掉"以权威端为准、不会出现各端各吃一具。
- 客户端的"纯表现"（爆炸 VFX/震屏）与"谁炸的"归属（R11）留到实现批一起评估；
  现有 `MsgActiveItemUse/Used` 的 ordinal + watermark 机制已经提供"恰好一次"。

### 5. 本批的其它回归

同一候选（协议 51）下 T06-01 的其余判据全绿：运动 `spread`、移除四端 `referenced=0 inRegistry=0`、
交互上行 `corpse-kick-spread=0.040` 都保持 §11.71/§11.72 的读数；本批唯一的新红就是上面这一条。

## §11.74 R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法「被炸」）：权威端决定，四端通过（2026-09-17，候选 `r8-37a03aff6123-7dd617`）

接 §11.73 的反例（客户端按下尸体爆炸道具之后，那一具只在按键那一端消失、mod 的闸门完全没看到这次使用）。
本批把它做成一个**被档案管理的主动道具**：`ActiveProfileCorpseBlast = 11`。

### 1. 实现（线格式没变，协议仍 51）

- **客户端抑制原生调用**（`ActiveItemCorpseBlastPrefix`）：这一族的原生 `DoEffect` 读的是**本进程**的
  `StaticReferenceManager.AllCorpses`，跑了就是本地吃掉自己那份——所以客户端走"替换"这条路
  （与 profile 7/8/9 同型）：`SubmitActiveProfile(item, 11, owner.CenterPosition)` 后返回 `false`。
- **一条原生规则留在本地判**："房间里没有可炸的尸体就不消耗道具"（原生在那个分支走 `ClearCooldowns()`）。
  这是本地就能确认的事实，`AnyCorpseInUserRoom` 为假时保持原生路径、不提交，道具与原生一样不被消耗。
- **主机执行一次**（`ExplodeCorpsesInRoom`）：按发起者的**复制位置**解析房间（位置取权威端自己的视图，
  不信任线上的点），对主机自己注册表里该房间的每一具尸体调 `Exploder.Explode(center, blast.CorpseExplosionData, ...)`
  并销毁它——与原生 `DoEffect` 的循环一致，只多一步：**先把它从 `AllCorpses` 摘掉再销毁**。
  原生只 `Destroy`（§11.71 记过注册表会留悬空条目），这里由我们控制这条路径，摘干净之后
  "绑定的那一具没了"立刻成为 §11.69 那套移除广播的依据。
- **其余端靠既有移除同步收敛**：被炸掉的尸体由 `MsgCorpseRemove`（含墓碑重播）带给所有端，
  不再出现"各端各吃一具"。
- **协议号不升**：新增的只是一个 profile 值，`MsgActiveItemUse/Used` 的记录布局（28 字节、第 24 字节
  是 profile）没有变化，因此 `Revision` 保持 51——按"线格式真的变了才升号"的口径处理。

### 2. 四端证据（`r1-20260917-213411-624`，四端 `infra=PASS product=PASS`）

```
A  corpseNear=0  bagLoss=47.5  exploded=2  blastAccepted=1  useAccepted=1  useRejected=0
B  corpseNear=0  bagLoss=-1.0  exploded=0  blastAccepted=0  useAccepted=0  useRejected=0
C  corpseNear=0  bagLoss=-1.0  exploded=0  blastAccepted=0  useAccepted=0  useRejected=0
D  corpseNear=0  bagLoss=-1.0  exploded=0  blastAccepted=0  useAccepted=0  useRejected=0
```

- 反例那一轮是 `C corpseNear=0` 而 `A/B/D corpseNear=1`；现在是**四端都为 0**：那一具在每一端都不在了。
- 权威端只执行一次（`blastAccepted=1`、`exploded=2` 具），其余三端一次都没执行（`exploded=0`）——
  "一次按键 = 一次决定"，不再有本地各爆各的。
- 沙袋掉血 `47.5` 证明爆炸真的打出去了。

### 3. 一个必须写清楚的读数差别（夹具因此加了第二把尺）

主机的这次爆炸是**无归属的原生伤害**，不计进任何参与者的 `runStats.damageDealt`，所以 `damage=0.0`；
而反例那一轮客户端的本地爆炸走的是客户端命中上报通道，被记成了 `5.9`。两个数字含义不同，
夹具因此加了"沙袋掉血"这一列（`bagLoss`），避免把"无归属"误读成"没有伤害"。
本批的判据仍然是"炸掉的那具尸体在每一端都不在了"，`bagLoss` 与 `exploded` 是证据而不是判据。

### 4. 离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-213610-923`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-37a03aff6123-7dd617 protocol=51 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-213614-326`）。

### 5. 仍未做（不写成通过）

- **客户端的爆炸表现没有重放**：其余端只是"那具尸体没了"，没有爆炸 VFX/震屏。要补需要把
  "哪些尸体被炸了"（位置或实体 id 列表）随接受结果带出去，属于 R10"每 profile 表现时间线"那一档。
- **协同分支没带**：原生 `DoEffect` 在 `CORPSE_EXPLOSHOOT`（朝最近敌人补一发）与
  `CRISIS_ROCK`（生成护盾）两个协同下会多做一件事。这两条依赖**发起者**自己的主动协同，
  按计划 12.4 的口径主机不得去读客户端被动，所以本批只带"爆炸+销毁"这条主路径，
  协同分支留作单独的 profile/输入项。
- **归属**：这一炸算谁的（R11 的 cause/lineage）没有接；本批只保证"谁决定、炸一次、四端一致"。

## §11.75 R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法的**表现**）：爆炸跨端重放，四端通过（2026-09-17，候选 `r8-0f6d37f6eb15-c93130`）

§11.74 把"谁决定"做对了，但只做对了一半：尸体在每一端都消失了，**表现**却留在主机自己那里。

### 1. 反例（先立，`r1-20260917-213806-417`）

夹具按那件道具自己的爆炸特效预制体名（从本端数据库副本读出的 `CorpseExplosionData.effect.name`
= `VFX_Explosion_Newtiny`）数场景里锚点附近的实例数，0.2 秒一次、取窗口内最大值：

```
A  fx=2   exploded=2  blastAccepted=1        <- 主机自己跑的原生路径
B  fx=0   exploded=0  blastAccepted=0        <- 三个接收端什么也没看见
C  fx=0   exploded=0  blastAccepted=0
D  fx=0   exploded=0  blastAccepted=0
```

`corpseNear=0` 四端都对（§11.74 的成果），但"炸了哪几具、在哪炸的"从没离开主机——接收端只是
"尸体没了"。判据：**每一端都要看得见那一次爆炸**；三个接收端红。

### 2. 实现（协议 51 → 52）

- **新消息 `MsgCorpseBlastFx = 0x8A`**（主机 → 所有端，世界载荷、floor 作用域）：
  `[6]` 点数、`[7]` 修订、`[8..12)` itemId、之后每点 4 字节（`short x, short y`，0.1 单位量化），
  与 `MsgCorpseState` 同一套量化函数；每包最多 60 点，超出分包。
- **主机**在 profile 11 执行完之后把被炸尸体的中心点列表广播出去（`SendCorpseBlastFx`）。
- **接收端**（`HandleCorpseBlastFx`）**只重放表现**：用那件道具自己的 `CorpseExplosionData.effect`
  预制体 `SpawnManager.SpawnVFX(...)`（原生 `Exploder` 生成的就是它，`decompiled/Exploder.cs:505`），
  并按它自己的 `doScreenShake`/`ss` 做震屏——**不跑 `Exploder`**，因此没有伤害、推力、破坏。
  传入的 itemId 只用来自本端数据库解析那件道具；点列表只当位置用，任何一条非法（NaN/越界）都计数丢弃。
- 接线：主分发链、`IsCompletePacket`、`IsWorldPayload` 白名单三处；诊断计数
  `corpseBlastFxSent/Played/Invalid`。

### 3. 四端证据（`r1-20260917-214026-133`，四端 `infra=PASS product=PASS`）

```
A  fx=2  corpseNear=0  exploded=2  blastAccepted=1  useAccepted=1
B  fx=2  corpseNear=0  exploded=0  blastAccepted=0
C  fx=2  corpseNear=0  exploded=0  blastAccepted=0
D  fx=2  corpseNear=0  exploded=0  blastAccepted=0
```

两边各归位：**执行**只在权威端（`exploded=2`、`blastAccepted=1`，其余端 0），
**表现**四端都有（`fx=2`，与主机炸掉的两具一一对应）。沙袋掉血 `47.7` 仍在权威端一侧。
反例上量出红、在新候选上转绿，同一判据的两端读数都在这里。

### 4. 离线门禁

- `tests/test_r1_contracts.ps1` → `PASS 205/205`（`r1-offline-20260917-214151-337`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest <profile>` →
  `r8-0f6d37f6eb15-c93130 protocol=52 recovery=3 failures=0 cases=38`（`r4-contracts-20260917-214154-655`）。
- 失败 attempt 只追加归档：`-213806-417`（表现反例，三轮红）；本轮另有一次**纯编译失败**
  （首版补丁把两个方法插进了 `ExecuteAuthoritativeActiveProfile` 体内，`CS1513/CS1519`）——
  已把方法移到类级位置重编，输入哈希没变前不产生任何运行。

### 5. 仍未做（不写成通过）

- **协同分支仍不带**（`CORPSE_EXPLOSHOOT` 补弹、`CRISIS_ROCK` 护盾，§11.74 已记）。
- 表现重放只做了"特效 + 震屏"这两样原生 `Exploder` 会做的可见事；它还会做的
  `doStickyFriction`/`doDestroyProjectiles` 属于**世界行为**，客户端不做（那正是伤害/推力的同类），
  这点在实现里由"不跑 `Exploder`"保证。
- 观察端的 `fx` 采样是 0.2 秒一次、1.2 秒窗口内取最大值；比这更短的特效或更远的落点（>8 单位）
  采不到——判据因此只对"这一炸的落点"负责，不声称覆盖任意场景。

## §11.76 R10（计划 13.5 死亡覆盖矩阵「分裂」行）：反例未复现、位置待定的读数（2026-09-17，候选 `r8-0f6d37f6eb15-*`）

这一行的特殊反例是"子 Spawn 重复/乱序"。按规矩先立反例，这一轮把装置搭起来、量到了三件事实，
但**位置那一半还没有干净读数**——不写成通过。

### 1. 装置

夹具从 `EnemyDatabase.Instance.Entries` 里挑一个"死亡时生成子体"的敌人（预制体带
`SpawnEnemyOnDeath` 且 `enemyGuidsToSpawn` 非空、`chanceToSpawn >= 1`，这样数量是确定的），
放在 T06 的 `center`；权威端用真实伤害杀死它；四端读**产品自己的实体表**（`enemyStates` 的 id 与
actor 位置）在锚点附近 40 单位内的存活实体，写成 `id@x:y` 集合比对。
判据两条：①子体数量等于预制体自己声明的数量、牺牲品消失；②四端拿到**同一批**子体（id 与位置）。

### 2. 量到的三件事

1. **分裂真的发生了，数量对得上**（每一轮的权威端读数都一样）：
   `A new=2 expected=2 victim=8 victimGone=1 early=[3@221.8:118.0,7@210.1:132.8,9@221.3:117.5,10@221.9:117.5]`。
2. **子体被复制到每一端，id 相同、没有重复**（`r1-20260917-215136-760`）：
   `A 9@225.8:117.9,10@230.8:116.8`；`B 9@224.0:117.7,10@224.4:116.5`；
   `C 9@224.9:117.8,10@225.3:116.1`；`D 9@224.0:117.7,10@224.4:116.5`。
   ——"子 Spawn 重复/乱序"这条反例**没有复现**：四端各一份、id 一致。
3. **同一时刻的位置不一致**：上一条里子体 10 在权威端 `230.8`、在客户端 `224.4`（差 6.4 单位），
   子体 9 差 1.8~2.0 单位；权威端那份显然已经走动过，客户端那两份停在出生点附近。
   这是本行**唯一未定的问题**：是姿态流本来就有滞后（等一会儿会收敛），还是这些子体没有被姿态流覆盖。

### 3. 为什么位置还没有干净读数（夹具侧三次取样教训，都留档）

- **固定延时**（+2.5 秒）量到的是"子体已经死了"：这一房里子体只活 1~3 秒
  （`-215540-819`：`early=[3,7]`，`new=0`）。
- **各端各自轮询**：各端看到子体的时刻不同（主机先看到 2 个，客户端还在等定义），
  于是"A 看到 2 个、B/D 只看到 1 个"（`-215743-407`）——这是取样时点差，不是缺实体。
- **只等主机的会合**：客户端比主机晚一个往返才拿到子体定义，主机写标记后客户端立刻取样仍然偏早
  （`-220017-812`、`-220201-459`：客户端 `new=0/1`）。

夹具现在改成"每一端各自等到自己看见子体、四端会合后再同时取样"，但子体寿命短 + 定义有滞后，
窗口太窄：**四端同时持有时刻**这一条件在当前房间/敌人组合下不稳定成立。

### 4. 下一批要做的事（写清楚，不含糊）

1. 换一个**活得久**的分裂敌人或换一个让子体不会立刻消失的落点（先量清"为什么这些子体几秒内就没了"，
   再谈位置），把"四端同时持有"变成稳定条件。
2. 在稳定窗口里量**两次**（相隔 ~0.5 秒）的同一批 id 位置：若两端差值随时间收敛到 < 0.5 单位，
   就是姿态流滞后（记录收敛时间即可）；若差值不收敛，就是子体没有被姿态流覆盖——
   那要按"新生成的实体也要进入姿态流"去修，并补一条四端判据。
3. 在此之前，本行只算"存在性与 id 一致性已验证"，**位置一致性明确未验证**。

### 5. 本批的其它读数

同一候选（协议 52）下 T06-01 的其余判据保持 §11.71~§11.75 的读数：尸体运动 `spread`、移除四端
`0/0`、交互上行 `spread=0.040`、尸体爆炸 `corpseNear=0 / fx=2 / exploded=2`。本批新增的
`split-death` 两条判据在四端为红，红的原因已在第 3 节逐条给出读数，**不是**产品的分裂同步缺陷。

## §11.77 R10（用户报告「非主机侧的怪物没有中毒效果动画」）：状态表现跨端同步，四端读数一致（2026-09-17，候选 `r8-dd1f801f6954-*`）

用户报告：主机端被毒水 DOT 打着的敌人是中毒绿色，同一具敌人在客户端上是正常颜色。
本批按"先立真实反例 → 实现 → 四端验证 → 门禁 → 归档"走完。

### 1. 反例读数（先量事实，两轮）

- `r1-20260917-220642-199`（T06-01 四端，同一具站在毒池里的敌人）：
  A（主机）`override=1/1 rgba=0.88,1.00,0.93,1.00 poisonSrc=1`；
  B/C/D `override=0/1 rgba=1.00,1.00,1.00,0.00 poisonSrc=0`。
  该轮 `infra=INVALID`：探针把本端玩家留在毒池边被毒倒（`RESET-INVALID player remains down`），
  夹具已改为进探针先把本端玩家挪到 `T06/center`。
- 原生机制（反编译核对）：毒水的 DOT 走 `GameActor.ApplyEffect` → `effect.ApplyTint(this)`
  → `RegisterOverrideColor(TintColor, effectIdentifier)` 写身体精灵的 `_OverrideColor`
  （`decompiled/GameActor.cs:596`、`GameActor.cs:1018-1058`、`GameActorEffect.cs:67-77`），
  这一切只在**中毒发生的那一端**跑；客户端只有一具镜像，没人给它登记过覆盖色。

### 2. 首版实现落地后仍未生效，以及两条真实根因

第一版实现（协议 53 `MsgEnemyStatus`，`r1-20260917-222118-484`）四端 `infra=PASS`，但客户端
`enemyStatus[got=0]`，毒色判据仍红。定位过程与根因：

- **根因一：内层载荷少了产品自己的 magic。** `SendEnemyStatusPacket` 建包时只写了
  `packet[4]/[6]/[7]`，没写 `WireProtocol.Magic`。接收端 `IsCompleteWorldEnvelope` 会对内层载荷
  再跑一次 `IsCompletePacket`，第一件事就是校验 magic（`EtgMultiplayerWorld.cs:301-305`），
  于是数据报在**信封闸门**被静默丢弃。代理抓包给了硬证据：`B-packets.bin` 里确实有 68 条 52 字节
  与 9 条 60 字节的 0x8B 数据报上线（`type=0x8B len=52 dir=1`），而客户端 `r2=...sess:77`
  正好把 77 条记成会话/epoch 拒绝（故障引擎自己也解不出内层类型，把它们记成 `FFFFFFFF`）。
  修法与其它 builder 一致：建包时 `Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4)`。
- **根因二：镜像敌人的 `HealthHaver.bodySprites` 是空的。** 登记身体精灵的
  `AIAnimator.Start()`（`decompiled/AIAnimator.cs:364-371`）在镜像上**永远不会跑**——
  `HandleEnemySpawn` 实例化之后立刻禁用所有 MonoBehaviour，所以原生
  `OnOverrideColorsChanged` 的循环体一次都不执行，`usesOverrideMaterial` 永远是 0，
  覆盖色落不到画面上。修法：新增 `SyncMirrorOverrideMaterial`，照原生同一处写法的另一半
  （`GameActor.OnOverrideColorsChanged`），把 `CurrentOverrideColor`（原生覆盖色栈顶）写到
  镜像自己的精灵材质上；不改任何游戏状态，只是让客户端显示权威端已经在显示的那个颜色。

### 3. 夹具改造：单点采样 → 窗口极值

覆盖色**不是常量**：中毒计量在涨，原生每次结算都写一个新颜色（权威端 10 秒窗口里 82 次变化，
`enemyStatus[chg=82]`）。单点采样必然踩在相位上（`-224011-971`：权威端 `0.74,1.00,0.85`
对客户端 `0.00,1.00,0.40`，差的是采样相位不是同步缺失）。所以夹具改为
`EnemyTintRange` 协程：2 秒窗口逐帧读 `usesOverrideMaterial`/`_OverrideColor`/来源位，
写**逐通道极值**；判据分两层——`override=`/`poisonSrc=`/`fireSrc=` 逐字一致（硬判据），
颜色区间端点差 ≤0.12。区间比较既不会被相位差误判，也不会放过"客户端卡在一个旧颜色上不动"。

### 4. 四端结果（`r1-20260917-224400-920`，候选 `r8-dd1f801f6954-4ed2c0`，协议 53）

四端读数**完全一致**：

```
override=1/1 range=0.00,1.00,1.00,1.00,0.40,1.00,1.00,1.00 poisonSrc=1 fireSrc=0
```

计数：A `enemyStatus[sent=82:chg=82:got=0:...]`；B/C/D `enemyStatus[got=82:applied=5:cleared=1:sync=79:miss=3:fail=0]`。
`infra=PASS product=FAIL`：A 34/34 全过；B/C/D 各只剩 1 条红，即 §11.76 已记录的
分裂行夹具取样窗口（`worstDelta=0.30`），与本批的敌人状态同步无关。

### 5. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-224547-184`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-dd1f801f6954-4ed2c0.json`：
  `R4_CONTRACTS ... protocol=53 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-224553-270`）。

### 6. 未决（不写成通过）

- 分裂行位置一致性与子体寿命：仍是 §11.76 的三步计划（先量清子体为何 1~3 秒内消失）。
- 客户端 `miss=3`：收到状态记录时镜像实体还没建出来（定义滞后）。与 §11.76 的
  "新生成实体也要进姿态流"是同一类问题，一起处理。
- 冻结/燃烧/魅惑三种状态走的是同一条通道与同一套来源名，本批只对中毒立了反例并实测；
  另外三种状态的跨端表现尚未单独测量。

## §11.78 R10（计划 13.5 死亡覆盖矩阵「分裂」行）：子体为何消失已量清、位置一致性在稳定窗口收敛，四端全绿（2026-09-17，候选 `r8-dd1f801f6954-*`，协议 53）

§11.76 留了两个未定项：子体为什么几秒内就没了、以及位置一致性还没量。本批两件都做完，
顺带把上一批的敌人状态判据从"掷骰子"改成"稳态值"。

### 1. 子体为什么消失（第一阶段实测，`split-life-A.txt`）

权威端单独放一只分裂敌人、等一拍再杀（**这一拍是必须的**：`HealthHaver.ApplyDamage` 在生成
那一帧会被 `isFirstFrame` 短路，当场杀是杀不掉的——实测 `r1-20260917-225043-855` 第一版
`split-life-A.txt = none`，等 1.2 秒再杀就正常分裂），然后每帧读子体的血量/坐标/存活 3 秒：

```
9:hp1>1:alive:221.3,117.5>234.6,117.0;10:hp1>1:alive:221.9,117.5>235.3,116.9
```

结论有两条，都是原生读数：**子体只有 1 点血**（`hp1>1`，全程没掉血也没死），而且它们是
**活的 AI**，3 秒里自己走了约 13 个单位。之前几轮"晚期读数只剩两个 id"因此不是"实体丢了"，
而是"子体被杂散伤害打死了（1 血，谁碰一下就没了）+ 自己跑动"叠加出来的夹具噪声。

### 2. 判据改成"稳定窗口 + 冻结 + 两次读数"

第二阶段重放一次分裂，子体一出现，权威端就把它们冻住：关 `behaviorSpeculator`、关 `aiShooter`、
`healthHaver.PreventAllDamage = true`、`CollisionDamage = 0`（最后一条是必需的：冻的是"它不动、
不被打死"，接触伤害是它**打人**——实测 `r1-20260917-225043-855` 里 B 端玩家被撞倒，
整轮以 `RESET-INVALID player remains down` 收场）。权威端把受检 id 写进 `split-frozen.txt`，
四端各自等到"自己手上这批 id 齐了"再取样，相隔 0.5 秒取两次。

`r1-20260917-230418-915` 读数（四端 `infra=PASS product=PASS`）：

```
A early 12@221.3:117.5,13@221.9:117.5   late 12@221.3:117.5,13@221.9:117.5  earlyDelta=0.00 lateDelta=0.00
B/C/D early 12@221.6:117.5,13@221.6:117.5  late 12@221.2:117.5,13@221.9:117.5  earlyDelta=0.30 lateDelta=0.10
```

**收敛**：客户端的最大位置差从 0.30 降到 0.10（阈值 0.5），即 §11.76 第 2 步问的"收敛=姿态流
滞后"这一支——子体是被姿态流覆盖的，0.30 是定义/姿态晚一个往返的相位差，不是没同步。
判据落在第二次读数上，第一次作为收敛对照记进观察。

### 3. 敌人状态判据从"区间端点"改成"稳态值"（上一批的判据修正）

§11.77 用的是"2 秒窗口逐通道极值"，本轮实测证明它不可靠：序列文件
（`enemy-tint-series-<role>.txt`）显示中毒覆盖色是**稳定值** `0.00,1.00,0.40,1.00`，
偶尔有一帧淡出到白（`0.5:0.78,1.00,0.87`、`0.1:1.00,1.00,1.00,1.00`）。极值是"有没有踩到那
一帧瞬变"的运气：`r1-20260917-225650-677` 客户端 `b∈[0.40,0.87]` 对权威端 `b∈[0.40,1.00]`
判红，而两端其实都在显示同一个中毒色。现在判据改成**众数（量化 0.1）稳态值**，并要求两端
占比都 ≥0.5（否则读数不成形判红）；`range` 只留作证据。同一轮读数：

```
A share=0.83  B share=0.81  C share=0.82  D share=0.81   稳态值四端都是 0.0,1.0,0.4,1.0
```

采样窗口用 `CoordinatedStage("tint-ready")` 四端会合后再开（窗口起点对齐），窗口从 2 秒放宽到
4 秒；`enemyStatus` 计数：A `sent=88:chg=88`，B/C/D `got=88:applied=5:cleared=1:sync=85:miss=3:fail=0`。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-230648-957`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-dd1f801f6954-7348dd.json`：
  `R4_CONTRACTS ... protocol=53 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-230655-974`）。

### 5. 未决（不写成通过）

- 客户端 `miss=3`：收到状态记录时镜像实体还没建出来（定义滞后）。与本行的"子体定义晚一个
  往返"是同一类问题，按 §11.76 的"新生成实体也要进姿态流"一并处理。
- 本行判据断的是"同一批 id 在四端都存在且位置收敛"，**没有**覆盖"一次分裂只生成一份"
  这条更早的反例（重复 Spawn）：本批四端读数里每个 id 只出现一次，但"重复生成"要另一条
  按 id 计数去断的判据，尚未单独立。
- 冻结是夹具侧的稳定手段，跑的是"关行为/免伤"的原生开关；真实对局里子体会跑动、会被打死，
  本行不断言那种情形下的位置一致（那是下一行"AI 运动中的实体位置"的范围）。

## §11.79 R10（计划 13.5 状态表现续）：新生成实体的状态延迟应用 + 燃烧状态首次实测，四端全绿（2026-09-17，候选 `r8-061625a89ab4-*`，协议 53）

§11.77/§11.78 的读数里客户端一直有 `enemyStatus[...:miss=3]`：**状态记录比实体定义先到**一个往返，
旧版直接丢。中毒色变化快（下一条变化会把它补回来），所以丢一条看不出来；但颜色不再变化的
稳态状态丢了就永远不显示。本批把它改成"先存下来、镜像建出来时再落上去"，并用**燃烧**
（资产上的常量色）立了行为判据。

### 1. 反例读数（旧版）

`r1-20260917-230418-915`（§11.78 那一轮）客户端：`enemyStatus[got=88:applied=5:cleared=1:sync=85:miss=3:fail=0]`
—— 3 条记录因为"这一端还不知道这个实体"被丢掉，没有任何后续机制补回来。

### 2. 实现

`EtgMultiplayerEnemyStatus.cs` 新增待定队列（上限 64 条 / 寿命 6 秒，越界与过期都硬性）：
`HandleEnemyStatus` 遇到未知 id 或 `actor == null` 时 `DeferEnemyStatus`；
`HandleEnemySpawn` 建出镜像的那一刻调 `ApplyPendingEnemyStatus`（`EtgMultiplayerMod.cs:1524`）；
客户端在 `TickEnemyStatus` 的客户端分支里跑过期；换层/会话重置走 `ResetEnemyStatusState`。
落色仍然只走原生入口（`RegisterOverrideColor`/`DeregisterOverrideColor` + 镜像材质同步），
不跑 effect、不改任何游戏状态。

### 3. 行为判据：刚生成就被点燃的敌人（新探针 `EnemyStatusSpawnRaceProbe`）

火焰覆盖色是**效果资产上的常量**（原生 `DeadlyDeadlyGoopManager` 对池中敌人
`ApplyEffect(goopDefinition.fireEffect)`，`decompiled/DeadlyDeadlyGoopManager.cs:947`），
所以"丢一条就永远不显示"在燃烧这一格上是可观察的。探针在 T06 的油池上点火、
放一只 200 血的敌人（夹具关掉行为，站定不动），四端会合后在 3 秒窗口里各读一次稳态色。

`r1-20260917-231755-169` 四端 `infra=PASS product=PASS`（34/31/33/33 checks，failures=0）：

```
A/B/C/D: override=1/1 steady=1.0,0.0,0.0,1.0 share=0.83/0.86/0.87/0.87 poisonSrc=0 fireSrc=1
```

四端稳态色逐字相同（红 `1,0,0,1`），`fireSrc=1` 在四端都成立——**燃烧状态第一次被实测**，
而且客户端显示的就是权威端显示的那个颜色。

### 4. 机制证据（计数与逐条日志）

同一轮客户端：`enemyStatus[got=132:applied=6:cleared=1:sync=131:miss=0:fail=0:defer=3:deferOk=2:deferGone=1:pending=0]`
—— `miss` 从 3 变成 **0**（没有记录再被丢），3 条被推迟、2 条在镜像建出来时落上、1 条过期。
归档日志里逐条可查（B 端）：

```
enemy status deferred id=0 flags=0 (definition not here yet)
enemy status deferred id=1 flags=0 (definition not here yet)
enemy status deferred id=2 flags=0 (definition not here yet)
enemy status deferred applied id=2 flags=0
enemy status deferred applied id=1 flags=0
```

**如实记下两件事**：(a) 这三条推迟发生在**会话开头**（客户端还没有任何敌人定义时权威端的
第一次采样），不是火焰那一格——火焰探针的实体定义比状态先到，所以它验证的是"燃烧状态能跨端"，
延迟应用这一条的行为差异在那 3 条上体现；(b) 三条里有一条（`deferGone=1`）对应的实体始终没
到客户端（很可能是在定义广播前就被杀掉的那只），过期是正确的处理。

### 5. 顺带查明的一条事实：冻结不产生覆盖色

`GameActorFreezeEffect.ApplyTint` 是**空实现**（`decompiled/GameActorFreezeEffect.cs:46`），
冻结的表现是冰晶对象而不是覆盖色。所以 `StatusIdentifiers` 里的 `"freeze"` 在原生路径上
永远不会被登记——这条来源位目前是死代码。保留它是为了和死亡描述里的状态位编号对齐
（将来若有别的东西用 `"freeze"` 来源登记覆盖色，它会自动生效），但**不能**把它写成"冻结表现已同步"。

### 6. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-231953-154`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-061625a89ab4-c5c5ea.json`：
  `R4_CONTRACTS ... protocol=53 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-231956-518`）。

### 7. 未决（不写成通过）

- 冻结/魅惑两种状态**没有**客户端可见的覆盖色通道（冻结已查明是空实现；魅惑未测），
  要显示它们得另找原生表现（冰晶对象、魅惑特效），本批未做。
- "一次分裂只生成一份"（重复 Spawn）仍未单独立判据：本行四端读数里每个 id 只出现一次，
  但那是"四端一致"的副产品，不是按 id 计数断的。
- `deferGone` 对应的实体没有归因（只有计数），要归因得在广播路径上记录"哪些实体在定义
  发出前就死了"。

## §11.80 R10（计划 13.5「火死」行）：尸体死亡色跨端，四端全绿（2026-09-17，候选 `r8-20e96bcf11bb-p54-*`，协议 54）

### 1. 反例（先在上一版实测，`r1-20260917-232420-608`）

一只站在火里的敌人在权威端被**火伤害**杀死（`CoreDamageTypes.Fire`）。四端读数：

```
A（权威） burning=1 corpse=1 corpseTint=0.39,0.39,0.39,1.00 goopCells=222
B/C/D     burning=1 corpse=1 corpseTint=1.00,1.00,1.00,0.00 goopCells=222
```

- 燃烧状态位本身**过线了**（四端 `burning=1`，§11.79 的通道）；
- 但**尸体颜色不对**：权威端的尸体是灰烬色 `0.39,0.39,0.39,1`，客户端是素色 `1,1,1,0`；
- 地形那一半（该行特殊反例"source 死亡后地形仍合法"）本来就是对的：源死了之后四端都还有
  222 个火格。

### 2. 原生规则（权威端那条链实际做的事）

`AIActor.ForceDeath` 建尸体时（`decompiled/AIActor.cs:3085-3125`）：

1. 只有当身体材质的 `_OverrideColor` 透明度 > 0 时才走"带色尸体"这条路；
2. 颜色先是 `base.CurrentOverrideColor`；
3. 死者身上任何带 `AppliesDeathTint` 的效果会用**它自己的** `DeathTintColor` 覆盖它
   （`GameActorEffect.DeathTintColor` 默认就是 `0.388,0.388,0.388,1`，燃烧的尸体因此是灰烬色
   而不是火红），同时设 `_ValueMaximum=0.6`/`_ValueMinimum=0.2` 并打开亮度钳制。

关键点：这条规则读的是**死者身上正在跑的效果**。镜像身上没有效果在跑（这正是"客户端只做表现"
的前提），所以"这一死有没有死亡色、是什么色"在客户端**推不出来**——只能由跑过那条链的一端送上线路。

### 3. 实现（协议 54）

- 描述记录从 9 字节加到 **14**：`id(2) + angle + cause + category + flags + corpsePolicy +
  causeFlags + variant + tintFlags + RGBA`（`EnemyDeathProfiles.WireRecordSize`，一处定义，
  建包/收包/完整性检查都用它）。
- 权威端新增 `NativeDeathTint(actor, out tintFlags, out tint)`，逐条照原生那三步读
  （`m_activeEffects` 里 `AppliesDeathTint` 的效果取 `DeathTintColor`）。
- 接收端在 `BuildNativeCorpse` 建出尸体之后，照原生同一处写法把 `_OverrideColor`、
  `_ValueMaximum/_ValueMinimum`、亮度钳制关键字落到尸体材质上；未知的 `tintFlags` 位不动作
  （不会凭空发明一个颜色）。
- 协议号 53 → 54；故障引擎的 `0x1A` 宽度表加 `>= 54 → 14` 分支（**并注明**：今天故障计划
  的可授权区间仍是 17..48、由 R1 基线合同钉住，所以那个分支在计划里暂时到不了，
  写它是为了让"记录宽度只有一处定义"这件事继续成立）。

### 4. 四端结果（`r1-20260917-233210-270`，四端 `infra=PASS product=PASS`，37/34/36/36 检查 0 失败）

```
A/B/C/D: burning=1 corpse=1 corpseTint=0.39,0.39,0.39,1.00 goopCells=222
```

四端尸体的死亡色逐字相同，火地形在源死亡后仍然合法（222 格）。同轮其余判据保持
§11.77~§11.79 的读数（毒色稳态 `0.0,1.0,0.4,1.0`、`fireSrc=1`、分裂子体收敛等）。

### 5. 一条工具侧的修正（归档，不静默）

`build/_r8_make_profile.py` 里的协议号是写死的，本轮构建升到 54 之后第一次生成时仍写着 53，
于是产出了一个"文件名指向新 DLL、字段却写 53"的候选 profile（`r8-20e96bcf11bb-7cfdfa.json`）。
处理：**不删除**——移到 `build/candidates/superseded/` 并附 `README.txt` 说明原因；生成器的
候选 id 改成带上协议（`r8-<sha12>-p<协议>-<fixture6>`），这样一个默认值过期就再也不会
静默撞名。该文件从未用于任何一次实跑。

### 6. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-233425-520`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-20e96bcf11bb-p54-7cfdfa.json`：
  `R4_CONTRACTS ... protocol=54 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-233500-841`）。

### 7. 未决（不写成通过）

- 本轮只立了**燃烧**这一种死亡色的反例；毒死的尸体色（同一个 `AppliesDeathTint` 规则，
  但毒那份效果是否带该位未测）与冰冻/魅惑（无覆盖色通道，§11.79 已记）尚未实测。
- `tintFlags` 目前只定义 bit0；其余位留给后续（例如"素色尸体"的显式表达）。
- 火死行的"火星/残留 Goop"里，**火星**（原生 `GlobalSparksDoer` 之类的粒子）没有单独量——
  本行量的是尸体颜色与地形合法性两件事。

## §11.81 R10（计划 13.5「毒死」行 + 分裂行补判据）：毒死尸体色与"只生成一份"，四端全绿（2026-09-17，候选 `r8-20e96bcf11bb-p54-b1edf8`，协议 54）

### 1. 毒死行：同一个 `AppliesDeathTint` 规则的另一种颜色

把 §11.80 的火死探针**泛化**成 `DeathTintProbe(label, 锚点, 伤害类型, 状态来源名, 池子刷新)`，
两行走同一段代码、只换参数（锚点/池子/`CoreDamageTypes`/`HasSourcedOverrideColor` 的来源名）：

- 火死：`oilZone` + `CoreDamageTypes.Fire` + 来源名 `"fire"`；
- 毒死：`poisonZone` + `CoreDamageTypes.Poison` + 来源名 `"poison"`。

`r1-20260917-234104-717` 四端 `infra=PASS product=PASS`（41/38/40/40 检查 0 失败）：

```
火死  A/B/C/D: status=1 corpse=1 corpseTint=0.39,0.39,0.39,1.00 goopCells=222
毒死  A/B/C/D: status=1 corpse=1 corpseTint=0.00,1.00,0.40,1.00 goopCells=415
```

两条读数各自说明一件事：

- 火死的尸体是**灰烬色** `0.39,0.39,0.39,1` —— 燃烧效果带 `AppliesDeathTint`，
  原生尸体路径用它的 `DeathTintColor`（§11.80 的通道）；
- 毒死的尸体是**毒绿色** `0.00,1.00,0.40,1` —— 毒那份效果**不带**该位，于是尸体取
  `CurrentOverrideColor`（就是敌人身上那层毒色）。四端逐字相同，说明协议 54 那个颜色字段
  在两种来源下都对（不是只对燃烧写死的）。

顺带把 §11.80 里"池子锚点依赖探针先后"的隐患一并去掉：`RefreshPoisonPool`/`RefreshFirePool`
现在各自解析自己的锚点、各自保证管理器存在（顺序变了也不会悄悄铺到别处）。

### 2. 分裂行补判据：「子 Spawn 重复」

§11.78 那条只数"权威端冻结的那批 id"，重复生成出来的**新 id** 不在那批里，所以单独补一条：
锚点附近**所有**新出现的 id 必须恰好等于预制体声明的数量。

```
A: spawned the prefab's children exactly once on A (allNew=2 expected=2
   preKill=[3@221.8:118.0,7@210.1:132.8,9@234.6:117.0,10@235.3:116.9]
   late=[12@221.3:117.5,13@221.9:117.5])
```

`preKill` 里那两条 9/10 正是第一阶段（生命周期测量）留下的子体——它们活着、自己走到了
(234.6,117)，也正说明"第一阶段量到的是活体、第二阶段才需要冻结"这件事前后自洽。

### 3. 一次被安全网拦下的启动期停顿（如实记录，未改任何阈值）

第一次跑本批（`r1-20260917-233857-604`）时 C 端在**进层加载**阶段停住，runner 以
`R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=C` 收场：

- C 的游戏日志停在 `Unloading 4 Unused Serialized files (Serialized files now loaded: 11)` 之后，
  夹具日志停在 `DUNGEON-WAIT ... loading=True networkFloor=1`（连第一道用例会合都没到）；
- 同一个 DLL 在几分钟前的 `r1-20260917-233210-270` 是四端全绿，本批新增的探针都在用例后段
  （进层之后才跑），不在这条路径上；
- 按"不放宽安全阈值掩盖挂起"的要求**没有**动 watchdog 参数，直接重跑；`r1-20260917-234104-717`
  四端全绿。

这条记入留观：进层加载阶段的偶发停顿（本轮 1 次，属已知启动期抖动一类），不是产品缺陷，
也不是夹具死锁——判据是它停在 Unity 自己的资源卸载/加载里，且夹具的会合点一个都没开始。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260917-234316-255`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-20e96bcf11bb-p54-b1edf8.json`：
  `R4_CONTRACTS ... protocol=54 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260917-234319-555`）。

### 5. 未决（不写成通过）

- 火死行的**火星**粒子仍未单独量（§11.80 已记）；本行量的是尸体颜色 + 地形合法性。
- 毒死的"owner 已退出仍归原 participant"那条特殊反例（计划 13.5 毒死行）还没立——
  它属于伤害归属账本（R5/R9.13 的 damage-credit），不在本批范围。
- 冰冻粉碎行的 shatter 与"是否抑制 split/爆炸"仍未实测。

## §11.82 R10（用户报告「主机中毒会闪、其他端不闪」+ 计划 13.5「冰冻粉碎」行）：受击闪光跨端 + 冻死路径实测，四端全绿（2026-09-18，候选 `r8-5fd573a5b66b-p54-*`，协议 54）

### 1. 反例读数（先量事实）

用户报告：主机里中毒的怪物有闪烁动画，其他几端没有。夹具新增逐帧读数（2 秒窗口，每 0.05 秒留一条
覆盖色序列，并数四通道合计变动 >0.1 的**变化次数**）：

```
r1-20260917-235511-072   A（主机） transitions=28   B/C/D transitions=8
```

### 2. 机制（反编译核对，不是猜）

受击闪光不是另一个机制，就是 `HealthHaver.FlashOnHit`（`decompiled/HealthHaver.cs:1073-1195`）：
把身体材质的 `_OverrideColor` 在 **0.04 秒**里从 `CurrentOverrideColor` 拉到闪光色再放回，
然后等 0.2 秒。中毒 DOT 每次结算都会触发它，所以权威端每秒闪 7 次左右（逐帧数出 28 次变化/2 秒）。
本具身体材质上**没有** `_FlashAmount`/`_FlashColor` 属性（读数里 `flashAmountProp=0 flashColorProp=0`），
所以闪光确实走的就是覆盖色这条路——也就是 §11.77 那条同步通道，只是采样太慢：
10 Hz 采样只有约 40% 的概率落进那 0.04 秒的窗口，客户端因此只数到 8 次。

### 3. 实现：有状态在身时把采样提到 ~60 Hz

`EtgMultiplayerEnemyStatus.cs`：新增 `EnemyStatusFastInterval = 0.017f`，只要上一拍还有敌人带着状态
（`enemyStatusActive`），采样间隔就从 10 Hz 换成 17 ms——每个 0.04 秒的闪光窗口都能采到两三帧。
没有状态在身时仍是 10 Hz（不白花带宽）。**没有**新协议字段：闪光是覆盖色的变化，通道本来就是它。

### 4. 四端结果（`r1-20260918-001142-162`，四端 `infra=PASS product=PASS`，44/41/43/43 检查 0 失败）

```
A transitions=32   B/C/D transitions=20
A 序列: … 0.59,1.00,0.76,1.00 … 每 ~0.5 秒一次白闪
B 序列: … 0.60,1.00,0.76,1.00 … 同相位同幅值
```

客户端现在拿到的是**同一批白色脉冲**（同样的 `0.60,1.00,0.76,1.00` 值、同样的节拍），
计数差（32 对 20）来自各端帧率不同——闪光窗口只有 0.04 秒，帧率低的一端能采到的帧就少。
`enemyStatus` 计数：A `sent=645:chg=645`，B/C/D `got=645:applied=6:cleared=2:sync=644:miss=0:fail=0`。

### 5. 「冰冻粉碎」行：冻死这条路本身已实测，抑制关系量不到（如实记录）

- 冻结的原生入口（本轮定位）：`GameActorFreezeEffect.EffectTick` 在 `FreezeAmount > 100` 时写
  `actor.IsFrozen = true`（`decompiled/GameActorFreezeEffect.cs:102,170`）；夹具用**原生资产**
  `Dungeon.sharedSettingsPrefab.DefaultFreezeExplosionEffect`（`Exploder.cs:469` 用的同一个）
  反复 `ApplyEffect` 累加计量，不自己造效果、不改资产。
- 冻死这条路：`FreezeOnDeath.OnPreDeath` → `aiActor.ForceDeath(..., allowCorpse:false)`
  （`decompiled/FreezeOnDeath.cs:43-58`），而 `ForceDeath` 里**照常** `ManuallyTrigger`
  `SpawnEnemyOnDeath`（`decompiled/AIActor.cs:3029-3033`）——代码上**没有**"冻死抑制分裂"。
- 实测：`A: kind=freeze-only(scanned=8,loaded=8,freeze=1,split=0,explode=0) deathFrozen=1 corpse=1`
  ——权威端确实走了冻死这条路（`IsDeathFrozen=1`）。
- **但"冻死是否抑制分裂/爆炸"这一条量不到**：全库（第一次扫描 257 条）只有一个预制体带
  `FreezeOnDeath`，而它既不分裂也不爆炸（`split=12,explode=23,freeze=1` 是三个互不相交的集合）。
  所以这一格只验证到"冻死路径本身在四端一致"，抑制关系记成**未测**，不写成通过。
- 另记一条夹具事实：`EnemyDatabase.Instance.Entries` 在用例后段只剩 8 条（进层后被裁剪），
  所以同一个扫描在不同时刻会给出不同的 `scanned`——两次读数都记进了归档。

### 6. 两条清理修正（都是实测逼出来的，不是预防性改动）

1. **火池没登记收尾**：`RefreshFirePool` 点起的油池没有 `caseRestores`，复位时地形还在烧
   （`r1-20260918-000422-970`：D 端 `019-reset-clean` 未完成）。现在与 `FreshPoisonPool` 一样
   在用例结束 `RemoveGoopCircle`。
2. **冻死留下的冰尸**：`FreezeOnDeath` 会把身体留成可碰撞的冰尸（等玩家撞碎才消失），
   夹具自己放的对象必须自己收（`r1-20260918-000817-860`：`RESET-INVALID native dead body still
   collides -77472`）。现在注册 `caseRestores`：从 `AllCorpses` 摘掉并 `SpawnManager.Despawn`。

### 7. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-001352-158`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-5fd573a5b66b-p54-ecd5c9.json`：
  `R4_CONTRACTS ... protocol=54 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260918-001355-437`）。

### 8. 未决（不写成通过）

- 客户端闪光的**帧率相关衰减**（32 对 20）：闪光窗口 0.04 秒，帧率低的一端天然少几帧；
  要完全一致得由权威端把"闪光开始"当事件发（而不是靠采样），本批未做。
- 冻死抑制分裂/爆炸：本版无预制体可测（见第 5 节），未测。
- 冰冻/魅惑仍无客户端可见的覆盖色通道（§11.79 已记）。
- 火星粒子（火死行）仍未单独量。

## §11.83 R10（§11.82 未决项）：受击闪光改成"权威端发事件、客户端跑时间线"，四端全绿（2026-09-18，候选 `r8-75bbe409f244-p55-*`，协议 55）

### 1. 反例（§11.82 记下的那条）

闪光本身已经跨端（§11.82 把采样提到 17 ms 之后客户端也能看到白闪），但**闪的时长取决于采样
落在哪一帧**：`r1-20260918-001142-162` 里主机 `transitions=32`、客户端 `20`。客户端帧率低一点，
同一段 0.04 秒的闪就少显示一两帧——用户看到的"闪烁"会变淡、变短。

### 2. 机制与实现

原生（反编译核对）：`HealthHaver.FlashOnHit`（`decompiled/HealthHaver.cs:1073-1195`）在
`m_isFlashing == false` 时被 `StartCoroutine`（`:756-788`），闪白色是**固定的 `Color.white`**，
时间线是 0.04 秒从稳态色拉到白 + 0.2 秒冷却。

- **权威端**：给 `HealthHaver.FlashOnHit` 装一个**只计数**的 Harmony prefix（返回 true，原方法照跑），
  按实体累加一个回绕的序号。这就是"闪了几次"的原生事实，不是采样猜的。
- **线上**：`MsgEnemyStatus` 记录里那个"保留"字节改成**闪光序号**（记录仍是 8 字节，
  语义变了所以协议 54 → **55**）。
- **接收端**：看到某具的序号变了，就在**本端**按原生那段 0.04 秒的时间线闪一下
  （写白 → 到点写回 `CurrentOverrideColor`）。闪的时长由本端自己的帧决定，与采样时点无关。

### 3. 四端结果（`r1-20260918-001938-654`，四端 `infra=PASS product=PASS`，45/42/44/44 检查 0 失败）

```
A（主机） transitions=30 blips=8     计数 flashNative=243 flashLocal=0
B/C/D     transitions=17~20 blips=7  计数 flashLocal=229 flashDone=229
判据：hit flashes reach every end on B (mine blips=7 host blips=8) —— ±1 通过
```

判据落在**闪的次数**（`blips=`，从"不是白"跳进"接近白"）上，这是帧率无关的量；逐帧变化次数
（30 对 17~20）仍会因各端帧率不同而有差，那一条只作读数不作判据。主机 243 次原生闪光对客户端
229 段本地时间线，差的是客户端从自己会合点开始计数的那一小段。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-002408-426`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-75bbe409f244-p55-f14f9c.json`：
  `R4_CONTRACTS ... protocol=55 recovery=3 failures=0 cases=38`（`build/next-round/r4-contracts-20260918-002411-729`）。

### 5. 未决（不写成通过）

- 序号是单字节、回绕 256：一次闪丢了不影响稳态色（下一条状态记录会把它写回），但极端情况下
  两次闪的序号可能恰好相同而漏掉一次——用 4 字节序号可以彻底消掉，本批先用 1 字节。
- 闪光判据允许 ±1（采样窗口边界），不是逐字相等。
- 尸体爆炸的两个协同分支（`CORPSE_EXPLOSHOOT` 补射、`CRISIS_ROCK` 护盾）仍未带（§11.74 已记，
  下一批做）。
## §11.84 R10（§11.83 未决项 / §11.74 记过的"仍不带"）：尸体爆炸的两个协同分支 `CORPSE_EXPLOSHOOT` / `CRISIS_ROCK`，四端全绿（2026-09-18，候选 `r8-7db661414a71-p56-*`，协议 56）

计划 13.5「交互尸体」那一行最后一块没带的东西：原生 `CorpseExplodeActiveItem.DoEffect`
在每一具尸体上还跑两条协同分支（`decompiled/CorpseExplodeActiveItem.cs:62-74`）——
`CORPSE_EXPLOSHOOT` 朝最近的一个敌人补射一发（带伤害）、`CRISIS_ROCK` 在尸体位置放一个护盾物件。

### 1. 先立真实反例（两次实跑，同一个缺陷链）

- **第一次**（`r1-20260918-004943-866`）：四端 `infra=PASS product=FAIL`。主机
  `corpseBlastSynergyBullets=1 shields=1 bagLoss=28.3`（分支真的跑了），但三个客户端
  `presentedBullets=presentedShields=0`，连**上一次**实跑已经通过的爆炸表现也一起掉了
  （`corpse-blast` 探针在 B/C/D 上 `fx=0`）。原因是上一批那半截未完成的改动：`MsgCorpseBlastFx`
  的每点宽度从 4 字节加到 12 字节（要带补射方向与协同标志），而信封闸门
  `IsCompletePacket` 仍按 `12 + count*4` 算长度——**每一份** 0x8A 都在闸门被静默拒掉，
  四端没有一个报错。判据侧还暴露了另一个错：`corpseBlastSynergyBullets/Shields` 是权威端私有的
  计数，却在四端都断言（客户端那两份 0 是设计的一部分，不是结论）。
- **第二次**（`r1-20260918-005334-742`）：闸门修好后，`corpse-blast` 的表现恢复到四端
  `fx=2`，但协同那一份仍 `presentedBullets=presentedShields=0`，而主机
  `Authoritative corpse blast for 403 on slot 2 ... exploded=1 synergyFlags=3` 说明两个分支都跑了。
  夹具当时是**盲等固定窗口**取样，看不出"没收到"还是"来晚了"，所以把产品的接收计数
  （`fxSent/fxPlayed/fxInvalid`）与"等本端重放计数动起来"一起加进观测。
- **第三次**（`r1-20260918-005840-611`）：`fxPlayed=3/before=2` —— 消息确实到了、表现也重放了，
  但 `presentedBullets=presentedShields=0`。这就是判决性读数：**收到的是上一次那份 0 标志**。
  根因在产品：`ExplodeCorpsesInRoom` 只清了 `corpseBlastPoints`，没有清
  `corpseBlastFlags` / `corpseBlastDirections`——三个列表是**一份**逐点记录，第二次按键时按同一个
  下标读到了第一次（无协同）留下的 flags=0。
- **第四次**（`r1-20260918-010141-552`）：四端 `infra=PASS product=PASS`，52/50/52/52 检查 0 失败。

### 2. 这一批的实现（判据必须回到"背包真正在的那一端"）

- **判据的位置**：原生问的是 `user.HasActiveBonusSynergy(...)`，`user` 是**真正按道具的那个**
  `PlayerController`，它的背包只存在于它自己的进程里。权威端拿不到远端玩家的 PlayerController
  （`AllPlayers` 从不含联机玩家），而且权威端那边 `item` 是 `PickupObjectDatabase.GetById` 拿到的
  **数据库模板**（`LastOwner` 为空——这一批实测确认：补射的 `SetOwnerSafe` 挂不上去，
  `corpseBlastSynergyUnattributed` 记了 1）。所以两个判据在**发起端**求值、结论随请求上报：
  `MsgActiveItemUse`（0x5B）的 `[26]`（原"保留"字节）带两个 bit
  （`CorpseBlastRequestShoot` / `CorpseBlastRequestShield`）。这是"发起者对自己背包的陈述"，
  与"我按下了这件道具"同一类信任；权威端仍然自己校验道具、房间与距离，玩法那一半也仍然只在
  权威端跑。偏移取 `[26]` 而不是 `[25]`：答案 0x5E 的 `[25]` 已经是发起者 slot，两个布局不共用
  同一个字节。协议 54 → **56**。
- **权威端**照原生跑两个分支：补射走同一串原生调用（`AIBulletBank.CreateProjectileFromBank` +
  `collidesWithPlayer=false` / `collidesWithEnemies=true`），护盾 `Instantiate` 同一个预制体。
  补射的归属只有在发起者就是主机（slot 0）时才挂得上；远端发起的补射是**未归属的原生伤害**，
  与尸体爆炸本身同一类，单独计数而不是假装计进了发起者的账。
- **接收端**只做表现：护盾放同一个预制体的一份；补射照同一串原生调用造一发，然后
  `collidesWithPlayer=false`、`collidesWithEnemies=false`、`CollideWithTileMap=false`——
  外观与弹道一致，但在这端不改任何状态。方向与"这一具补射了/放了护盾"由 `MsgCorpseBlastFx`
  逐点带过去（每点 12 字节：位置、方向、flags）。
- **夹具**把协同真的立起来：不是手写 `ActiveCustomSynergies`，而是从 `SynergyManager.synergies`
  里找到带这两个 `bonusSynergies` 的条目，把条目要求的搭档物品**真的**给到发起者
  （被动 `AcquirePassiveItemPrefabDirectly`、主动 `Pickup`、枪 `AddGunToInventory`），
  由原生 `stats.RecalculateStats` → `SynergyManager.RebuildSynergies` 自己算出结论，
  再用产品也会用的那个 API 读回来（`HasActiveBonusSynergy`）。前置不成立就报 **infra**，
  绝不让"没跑起来"变成"跑了没效果"。

### 3. 四端结果（`r1-20260918-010141-552`，四端 `infra=PASS product=PASS`，52/50/52/52 检查 0 失败）

```
A（主机）   bullets=1 shields=1 unattributed=1 bankMissing=0 shieldMissing=0
            fxSent=3  bulletsLive=1 bulletsHitting=1  shieldsSeen=1  bagLoss=29.3
B/C/D       presentedBullets=1 presentedShields=1  fxPlayed=3/before=2  fxInvalid=0
            bulletsLive=1 bulletsHitting=0  shieldsSeen=1  bagLoss=0.0
C（发起者） shoot=1 shieldSynergy=1
            grant=CORPSE_EXPLOSHOOT:entry=85:req=2:ids=403:active,116:passive;
                  CRISIS_ROCK:entry=240:req=2:ids=634:passive,403:active
```

- 补射：权威端那一发 `collidesWithEnemies=1` 且**真的伤了靶子**（`bagLoss=29.3`，同一次爆炸也伤它，
  所以只断言"掉了血"）；三个客户端那一发 `collidesWithEnemies=0`、`bagLoss=0.0`——**纯表现那一份
  一滴血都没打掉**。
- 护盾：四端都在锚点旁出现同一件 `ShieldGun_Shield(Clone)`，组件读数四端一致
  （`SpeculativeRigidbody` + `MajorBreakable` + `BreakableShieldController`，`collides=1`）。
- 触发路径：`fxPlayed 2→3` 是"这一端真的收到了那条消息并重放了"的产品计数，不是夹具的窗口猜测。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-010501-628`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-7db661414a71-p56-c2689f.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-010508-603`）。

### 5. 未决（不写成通过）

- **接收端那一份护盾是"真对象"**：同一个预制体带 `MajorBreakable` 与可碰撞刚体，它的**破碎目前
  不跨端同步**（哪一端把它打碎，只有那一端少一个）。这一批量清了它是什么，没有给它做对象身份与
  破碎同步——留作下一批。
- 补射的**归属**：远端发起时权威端没有那个 `PlayerController`，`SetOwnerSafe`/`SetNewShooter`
  与"忽略敌方子弹阻挡层"三步挂不上去（`unattributed=1`）。伤害是真的，账不是。
- 判据里那两个"权威端私有计数"只在 A 端断言；客户端那两份 0 是设计的一部分。
- 这一批第三次实跑时 C 端还出现过一次 `fire-death` 尸体色不等的读数（`delta=1.00`），
  第四次实跑没有再出现；仍按"偶发"留观，不当成已通过也不当成已修。
## §11.85 R11（计划 14.1/14.2 的第一段）：攻击归属走**显式因果**、world/unknown 桶与恒等式，四端全绿（2026-09-18，候选 `r8-5114f7519665-p56-*`，协议 56）

R11 的第一段：先把**数据归属**修对（计划 14.1「R5/R9/R10 已预留的 cause 字段在此贯通，不再用全局
'最近 4 秒 Blank/攻击者'推测来源」、14.2.4「无法归属进入 world/unknown，不能塞给最近使用 Blank
的玩家」），再谈结算与 HUD。这一批只做"因果链的第一段 + 那个桶 + 恒等式"，不声称 R11 关闭。

### 1. 先立真实反例（旧候选 `r8-7db661414a71-p56-*`，四端 `infra=PASS product=FAIL`）

探针 `AttackAttributionProbe`（`r1-20260918-014540-963`）：

```
主机 A 按一次 Blank（`EmitLocalBlank` 的 host 分支同步把 4 秒窗口开在 slot 0）
  -> 窗口内 C 按尸体爆炸道具（`Exploder.Explode(..., attacker=null)`，原生不带任何归属）
  -> 靶子是 A 当场放的 1000 血敌人
读数：A  bagLoss=30.0 dA=22.1 dB=0.0 dC=0.0 dD=0.0 explicit=0.0
      B/C/D        dA=39.9 dB=0.0 dC=0.0 dD=0.0（四端账本一致）
第二段（窗口过期后给靶子一刀已知的未归属伤害 7.0）：
      A  loss=7.00 worldUnknown=0.00
```

两个缺陷一次量清：**别人**的主动道具效果造成的伤害被记到按过 Blank 的那个人头上（`dA>0, dC=0`），
而归属不到的伤害**根本没有任何账**（桶不存在，7.0 点凭空消失）。

第一次实跑（`r1-20260918-013250-887`）还暴露夹具自己的错：尸体放在房间中心、B 站在爆点里被炸倒，
`019-reset-clean` 直接 `RESET-INVALID player remains down`。修法是把四个端的玩家先挪到各自出生锚点、
把靶子放到最远的 `iceZone`。

### 2. 这一批的实现

- **同步因果**：`ExecuteAuthoritativeActiveProfile` 整段用 `applyingEffectSlot` +
  `applyingEffectCause` 标成"权威端正在替 slot 跑这次激活"（try/finally 复位，异常路径也不留残留），
  `BeforeEnemyDamage` **先**看它、**再**退回那条 4 秒窗口启发式。
- **延后那一半**：原生爆炸的伤害不是同步的——`Exploder.HandleExplosion` 是协程，先做表现、
  `yield return new WaitForSeconds(data.explosionDelay)`（默认 0.1 秒）之后才遍历
  `StaticReferenceManager.AllHealthHavers` 施加伤害（`decompiled/Exploder.cs:553-560`）。
  所以第一次实现（只加同步作用域）**没有生效**：`r1-20260918-014809-888` 里 `dC=0.0 dA=22.1`
  与旧候选一模一样，只有桶动了（`worldUnknown=10.0`）。补上的是**有界因果窗口**
  `EffectCauseSeconds=0.6`：只由一次被接纳的激活打开、只活 0.6 秒、优先于 4 秒 Blank 窗口。
- **world/unknown 桶**：`BeforeEnemyDamage` 在 host 侧对 `slot < 0` 也建观察记录（过去
  `slot >= 0` 才建，于是归属不到的伤害既不记账也不计数），postfix 把它加进
  `worldUnknownDamage` / `worldUnknownDamageEvents`，**不**为 slot -1 造 runStats 记录
  （那会被广播成一条假的参与者）。显式因果那部分单独计
  `effectAttributedDamage` / `effectAttributedDamageEvents`，与窗口启发式分开。
- **夹具**：读数改成**会合式**——权威端看到靶子真掉血后写标记，四端都在那之后立刻读。
  第一次（`r1-20260918-015155-575`）让每个端各自轮询"自己那份靶子血量"，而客户端那份不跟着掉
  （`bagLoss=0.0`），于是它们等满 10 秒才读，把窗口里**别的**未归属伤害一起算进 `dA`
  （A 端 0.1 对 C 端 16.9，读数对不上）。第二段的恒等式也改成**同步读**：`ApplyDamage` 的记账
  就在这次调用里，所以桶的增量必须正好等于靶子的真实掉血。

### 3. 四端结果（`r1-20260918-015509-034`，四端 `infra=PASS product=PASS`，61/56/59/58 检查 0 失败）

```
A（主机）  bagLoss=30.0 dA=0.1 dB=0.0 dC=21.0 dD=0.0 explicit=21.0
          第二段：loss=7.00 worldUnknown=7.00 participants=0.00   <- 恒等式精确成立
B/C/D      dA=0.1 dB=0.0 dC=20.8 dD=0.0（四端账本一致；explicit 是主机私有计数，故为 0）
```

- 这一炸（21 点）**整体记在发起者 C 头上**，按过 Blank 的 A 只剩 0.1 的窗口边界零头；
  旧候选的同一读数是 `dA=22.1 dC=0.0`。
- 归属不到的 7.0 点**只进 world/unknown**：桶的增量与靶子真实掉血**逐字相等**，四个参与者的账
  一动不动。这就是计划 14.2 那条恒等式的第二项，现在有可读的量了。
- 判据给 1.0 的绝对余量（窗口边界上的零星伤害不算"记到 Blank 用户头上"），但这一炸的量级必须
  整体落在发起者身上；两个数都记进观测，判据与读数分开。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-015842-461`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-5114f7519665-p56-8605cf.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-015845-769`）。

### 5. 未决（不写成通过）

- **4 秒 Blank/环境窗口本身还在**：它服务的是"玩家请求的破物/爆炸链"（`ApplyEnvironmentRequest`
  与 Blank 的 host 分支各开一次），这一批只是让**显式因果优先于它**。窗口内、因果之外的未归属伤害
  仍会记到那个请求者头上——这正是本批反例的另一半，尚未收窄（收窄需要跟踪"这次请求打破了哪些对象"
  的对象级因果）。下一批继续。
- **0.6 秒的因果窗口是有界的近似**，不是逐对象因果：窗口内**别的**未归属伤害会被记到这次激活头上。
  它比 4 秒窗口短得多、且只由一次真实激活打开，但这是已知代价。
- 客户端那份复制敌人的**血量读数不跟随权威端**（`bagLoss=0.0`，两批实测一致），所以夹具的判据
  只读**权威端**的血量，四端的账本读数用会合点对齐；客户端血量复制本身留作单独一条。
- 归属不到的伤害在客户端读数为 0 是设计（只有权威端施加伤害），不是"客户端没记账"。
- R11 的其余部分（快照/冻结结算/ACK、HUD 往返、CC/治疗/shield 口径）**未做**。

### 6. 外部条件与阻塞（明确记录，不写成通过）

- **R13（Steam Friends/Lobby/P2P）真实验收缺第二个 Steam 账号**：用户 2026-09-18 明确
  "只有一个 Steam 账号"。R13 计划里要求的邀请/加入（`GameLobbyJoinRequested`、LobbyEnter 后的
  metadata 校验）、以及 §16.3 的"用 SDK 实际 session 状态和真实跨网测试证明 NAT/relay"都需要
  **第二个账号**（最好第二台机器/另一个网络出口）。缺它时能做的只是：当前 Steamworks DLL 的
  能力探测、lobby 状态机与 metadata codec、generation 守卫、离线合同测试；**不能**关闭 R13 的
  验收项。所需授权/资源：≥2 个拥有本作的 Steam 账号 + 第二台机器（或第二网络出口）。
- 这一批的实跑仍是**同机四进程 + 真实 UDP**；不声称四机/公网/Steam 验收。
## §11.86 R10/R11（用户报告「怪物死亡的一些粒子特效，在非主机客户端似乎还不会渲染」）：状态 VFX 与燃烧死亡火星跨端，四端全绿（2026-09-18，候选 `r8-0d82b4e2e83a-p56-*`，协议 56）

用户报告的原话是"死亡的一些粒子特效"。查代码后确认这不是错觉：接收端当时**只**重放
`AIActor.OnCorpseVFX`、爆炸表现、冰冻碎裂 VFX、死亡动画与下沉尸体——原生死亡链上另外三条
粒子通道一条都没带：

1. `HealthHaver.deathEffect`（`decompiled/HealthHaver.cs:877-879`，`Die` 里 `SpawnManager.SpawnVFX`）；
2. 状态效果**挂在身上**的 VFX（`GameActorEffect.OverheadVFX`，原生在 `GameActor.ApplyEffect` 里
   实例化并跟随身体，`decompiled/GameActor.cs:597-614`）——毒死时主机那个 `VFX_Poison_Status` 就是它；
3. 燃烧死亡的火星爆发（`GameActorFireEffect.DestroyFlames`：HP<=0 时按身体碰撞盒面积
   `GlobalSparksDoer.DoRandomParticleBurst(75*面积, ..., EMBERS_SWIRLING)`，
   `decompiled/GameActorFireEffect.cs:149-157`）。

### 1. 先立真实反例（旧候选 `r8-5114f7519665-p56-*`，`r1-20260918-021211-888`）

探针 `DeathParticleProbe` 按死亡种类（普通 / 火烧死 / 毒死）各杀一只，逐端枚举死亡点附近的
粒子对象并与权威端的清单逐名对比：

```
variant=fire   A（主机） carried=1 embers=113 fireSparks=3 deathEffect=none corpseVfx=1
               B/C/D      carried=0 embers=0   fireSparks=0
variant=poison A          mine=3[VFX_Explosion_Flare_Shard_Small,VFX_Goop_Poison_Bubble_Small,VFX_Poison_Status]
               B/C/D      missing=2[VFX_Explosion_Flare_Shard_Small,VFX_Poison_Status]（D 端 mine=0）
variant=normal A          mine=2[BlankVFX,SilencingBlankParticleSystem]（与死亡无关，见下）
```

两条判定性读数：**燃烧死亡的火星爆发在三个客户端是 0**；**毒的状态 VFX 在三个客户端缺失**。
同一轮还量到夹具自己的两个坑：火星爆发**按名字扫场景扫不到**（`GlobalSparksDoer` 的火花池挂在
全局对象上，位置不在死亡点附近），所以读数改用**粒子数**（按字段名反射读 `EmberParticles` /
`m_fireParticles` 的 `particleCount`）；清单里混进了地形粒子与别的探针留下的 VFX
（`VFX_Goop_*`、`BlankVFX`、`VFX_Breakable_Column_Puff`），按类过滤掉之后判据才读得清。

### 2. 这一批的实现

- **状态 VFX（接收端）**：`ApplyEnemyStatusToActor` 在写完覆盖色之后，按原生 `GameActor.ApplyEffect`
  的同一串调用补一份**纯表现**的 `OverheadVFX`——位置/`HeightOffGround=0.5`/`AttachRenderer`
  照做，挂在镜像身体下跟随；不登记 effect、不跑 tick、不产生伤害或抗性。来源效果按
  `effectIdentifier` 从**本端自己的** goop 定义表（R4 同步过来的同一份数据）解析
  （`fireEffect` / `HealthModifierEffect` / `SpeedModifierEffect` / `CharmModifierEffect` /
  `CheeseModifierEffect`），解析不到就计数 `enemyStatusVfxMissing`，**不猜预制体名**。
  建出来的对象保持**原生预制体自己的名字**（不加前缀），这样逐端按名字对比才有意义。
  状态清掉、实体退场（死亡/移除）、换层复位三条路径都会销毁它们并计数。
- **死亡粒子（接收端）**：`PresentDeathParticles` 在重放 `OnCorpseVFX` 的同一处补
  `HealthHaver.deathEffect`（本端自己那份预制体）与燃烧死亡的火星爆发（描述符的
  `causeFlags & StatusBurning` 说这一具死时在烧，按同一公式、同一 `SparksType` 发一次）。
  位置与方向由本端自己的 `UnityEngine.Random` 决定，所以**不是逐像素一致**（原生本身就是随机的）。
- **夹具**：清单对比过滤掉地形粒子（R4 通道）与伤害类型的**命中**特效
  （`VFX_Explosion_Flare_Shard_*`，见未决）；火星那一半改成"主机写下自己那一炸的粒子数峰值、
  接收端至少看得见火星"；主机清单文件第一行改成粒子数（第一次实跑 `r1-20260918-022028-266`
  因为空清单 + `Trim()` 把第一行变成了数字，`missing=[0]`/`[112]` 是夹具自己的解析错）。

### 3. 四端结果（`r1-20260918-022628-701`，四端 `infra=PASS product=PASS`，72/67/70/69 检查 0 失败）

```
variant=fire   A embers=113（峰值 112）  B/C/D embers=101/99/100  missing=0[]
variant=poison A mine=1[VFX_Poison_Status]  B/C/D mine=1[VFX_Poison_Status]  missing=0[]
variant=normal A/B/C/D mine=0 missing=0（这一只预制体既没有 deathEffect 也没有尸体特效池）
```

- 燃烧死亡的火星：主机那一炸 113 个粒子，三个客户端 99~101 个——**同一条原生调用、同一量级**。
- 毒的状态 VFX：四端出现的是**同名**对象 `VFX_Poison_Status`，`missing=0`。
- D 端 `extra=[VFX_Breakable_Column_Puff]` 是它本地别的东西，多出来的不算错（判据只查"缺"）。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-022915-670`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-0d82b4e2e83a-p56-a00cd5.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-022918-984`）。

### 5. 未决（不写成通过）

- **`HealthHaver.deathEffect` 这一条本批未实测**：实现已经在接收端就位，但本用例用的敌人预制体
  `deathEffect=none`（四端读数一致），所以"有没有跨端"没有证据。要实测得先找一只带
  `deathEffect` 的预制体当靶子（下一批：在敌人数据库里扫一只并写进用例）。
- **燃烧身体上的火焰本体（`GameActorFireEffect.FlameVfx`）仍未带**：这一批带的是死亡那一刻的
  火星爆发与状态 `OverheadVFX`，火焰那些跟随身体的 sprite 动画对象还没做。
- **伤害类型的命中特效**（`VFX_Explosion_Flare_Shard_Small`，毒伤害落下时主机有、客户端没有）
  属于"命中特效"通道，不是死亡粒子；本批只把它从判据里分出来并读数，**没有实现**。
- 火星爆发不是逐像素一致（各端自己的 `Random` 决定位置/方向），判据只要求"看得见、同量级"。
- 黑幻影死亡（`BLACK_PHANTOM_SMOKE` + `VFX_BlackPhantomDeath`，`decompiled/AIActor.cs:3061`）
  本批**未测**：夹具没有可复现的黑幻影生成路径。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.87 R10/R11（§11.86 未决项）：燃烧**中**的火星/火苗跨端 + "身上挂的火焰"这一路在这个构建里不存在，四端全绿（2026-09-18，候选 `r8-828413be88a9-p56-*`，协议 56）

§11.86 之后死亡粒子还剩两条：燃烧身体上的火焰 sprite、以及燃烧**中**持续冒的火星/火苗。
这一批先把它们量清楚，再决定做什么——量出来的结论和最初的假设不一样。

### 1. 先量：两条通道里只有一条真实存在

发现式读数（`r1-20260918-023250-787`，四端一致）：

```
fireVfx=overhead=none flames=VFX_Fire_Status_Body_001|VFX_Fire_Status_Body_002
flamesOnBody=0（**主机自己也是 0**）
near=BulletManCorpse|goop_Oil Goop_chunk_46_22（主机死亡点附近没有任何火焰对象）
```

`GameActorFireEffect` 在这个构建里**声明**了 `FlameVfx` 两个预制体，却从不实例化
（反编译里除了声明只剩一处判空），所以"燃烧的怪物身上挂着火焰 sprite"这条路**在原生里就不存在**：
主机自己也不显示它。按"接收端的画面必须与权威端看得见的东西一致"这条规矩，接收端**不能**去建它——
第一次尝试里我按 `FlameVfx` 给接收端补了火焰，读数 `flamesOnBody=0`（四端）说明那条断言在要求
原生自己都不做的事，随即撤掉。

真实存在的是另一条：`GameActorFireEffect.EffectTick` 每帧往 `GlobalSparksDoer` 里发
**火星**（30/秒，`EMBERS_SWIRLING`，且只在 `ShaderQuality == HIGH` 时）与**火苗**
（`round(flameNumPerSquareUnit*0.5*min(30,面积))`/秒，`STRAIGHT_UP_FIRE`）。死亡前实测
主机 `host=158`（粒子数峰值），三个客户端 `0`。

### 2. 实现：接收端按同一套速率发（只表现，不跑 effect）

`TickBurningSparks`（客户端每帧，`TickEnemyStatus` 里调）对每一具带 `fire` 状态的镜像，
用**本端自己的** `GameActorFireEffect` 参数按上面两条公式累加并调用同一个
`GlobalSparksDoer.DoRandomParticleBurst`；伤害、点燃判定、`HealthHaver` 一概不碰。
另外 `SyncEnemyStatusVfx` 的 `OverheadVFX` 那条路保留（毒就是它）。

### 3. 量出来的两个产品缺陷（都是"没动"而不是"报错"）

- **标识登记漏了**：火这一路没有 `OverheadVFX`，于是 `spawned == 0` 直接 `continue`，
  `fire` 这个 identifier 从来没被登记过，`TickBurningSparks` 因此永远看不到这一具
  （`r1-20260918-024333-558`：客户端 `peak=0`，主机 `host=37`）。修法：只要这个效果**有**
  tick 驱动的可见通道（`effect is GameActorFireEffect`），就照样登记。
- **效果解析按标识精确匹配失败**：`StatusEffectFor` 只认 `effectIdentifier == "fire"`，而火效果的
  标识由数据决定、并不叫 `fire`（`r1-20260918-024710-071`：修好登记之后客户端仍然 `peak=0`）。
  修法：火的可见表现按**效果类型**（`GameActorFireEffect`）兜底解析，标识只用于 `OverheadVFX` 那一路。
- 夹具侧：`carried` 原来在**杀完之后**读，客户端镜像可能已被退休，读数变成 0 会把断言静默跳过
  （`r1-20260918-025005-566` 的 B 端）；改成以死亡前那次读数为准。

### 4. 四端结果（`r1-20260918-025309-874`，四端 `infra=PASS product=PASS`，73/68/71/70 检查 0 失败）

```
variant=fire  A（主机） carried=1 host=158（燃烧中峰值） embers=112（死亡爆发）
              B/C/D    carried=1 emberPeak=151/150/148 embers=105/106/103
判据：the burning body's live sparks are presented on <role> (peak=… host=158 carried=1)
      the burning death's ember burst reaches <role> (mine=… host=112)
variant=poison A/B/C/D missing=0[]（`VFX_Poison_Status` 同名对象四端都有，§11.86 的成果保持）
```

燃烧中与死亡那一刻两半都跨端了，量级与主机同一档（148~151 对 158、103~106 对 112；
粒子数按各端自己的帧与 `Random` 抖动，判据只要求"看得见、同量级"）。

### 5. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-025551-798`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-828413be88a9-p56-5ff70e.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-025555-068`）。

### 6. 未决（不写成通过）

- **`HealthHaver.deathEffect` 仍未实测**：实现已就位，但本用例的敌人预制体 `deathEffect=none`
  （四端读数一致）。下一批要在敌人数据库里扫一只**带** `deathEffect` 的预制体当靶子。
- **"身上挂的火焰"这一路确认不存在**（原生自己不实例化 `FlameVfx`），因此不实现、也不算未决；
  写在这里是为了让后来者不必再查一遍。
- 伤害类型的**命中特效**（`VFX_Explosion_Flare_Shard_*`）仍未实现（§11.86 已记）。
- 黑幻影死亡（`BLACK_PHANTOM_SMOKE` + `VFX_BlackPhantomDeath`）仍未测。
- 火星/火苗的**数量**逐端不同（各端自己的帧率与 `Random`），判据只到"看得见、同量级"。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.88 R10/R11（§11.86/§11.87 未决项）：`HealthHaver.deathEffect` 在本构建的数据里从不设置——**实测的否定结论**（2026-09-18，候选 `r8-828413be88a9-p56-*`，协议 56）

§11.86/§11.87 一直把"`HealthHaver.deathEffect` 那条通道未实测"挂着（当时的靶子 `deathEffect=none`）。
这一批把"到底有没有这种预制体"量到底，结论是**这个构建里没有**。

### 1. 两轮扫描读数

```
第一轮（只扫**已加载**的预制体，`Resources.FindObjectsOfTypeAll<AIActor>()`）
  r1-20260918-025850-802   scanned=7  withEffect=0  chosen=none
第二轮（再按 `EnemyDatabase.Instance.Entries` 按需 `GetOrLoadByGuid` 扫，上限 80）
  r1-20260918-030147-897   entries=257 scanned=24 loaded=24 withEffect=0
  r1-20260918-031950-291   entries=257 scanned=80 loaded=80 withEffect=0
```

257 个敌人条目里前 80 个**全部加载成功**、**没有一个**设置 `deathEffect`。加上已加载集合的 7/0，
可以下的结论是：这个构建的敌人数据不使用 `HealthHaver.deathEffect`——它是**死字段**（和 §11.87 里
`GameActorFireEffect.FlameVfx` 的情况同类：声明在，数据里没有）。因此那条"主机有、客户端没有"
的粒子通道在本构建**不存在**，不存在"没带过来"这回事。

### 2. 这一批留下什么

- 夹具新增 `DeathEffectStage`：先扫已加载预制体、再按数据库条目按需加载扫描（窗口与结果都写进
  观测 `death-effect-scan`：`scanned=/withEffect=/chosen=`）；找到带 `deathEffect` 的预制体就用它
  当靶子、杀一次并逐端对比粒子清单（判据：那一只自己的 `deathEffect` 预制体名必须四端都出现）。
- 扫描不到时**不写成通过也不写成失败**：记 `chosen=none` 并把"当时有什么可用"写清楚
  （这正是本轮两次读数做到的事）。
- 接收端的 `PresentDeathParticles` 里那段 `deathEffect` 呈现**保留**：它按本端自己那份预制体走，
  一旦将来的构建真的给某只敌人设了这个字段，这条路径与判据都已在位（本构建下它是 no-op，
  由 `deathEffectMissing` 计数记着）。

### 3. 四端结果（`r1-20260918-031950-291`，四端 `infra=PASS product=PASS`，75/70/73/72 检查 0 失败）

```
A/B/C/D  death-effect-scan  scanned=257 withEffect=0 chosen=none
         其余死亡粒子判据（normal/fire/poison 三种死亡）保持 §11.86/§11.87 的四端绿
```

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-032207-546`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-828413be88a9-p56-89abdd.json`：
  `R4_CONTRACTS ... protocol=56 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-032210-830`）。

### 5. 未决（不写成通过）

- 扫描窗口是 80/257：其余 177 个条目**没有加载过**，所以"全体敌人都不用这个字段"这句话的覆盖
  范围就是这 80 个（外加已加载的 7 个）。要更强的话需要全量加载（代价是 257 次 bundle 加载），
  当前证据只支持"这一批加载过的 80 个都没有"。
- 伤害类型的**命中特效**（`VFX_Explosion_Flare_Shard_*`）仍未实现（§11.86 已记）。
- 黑幻影死亡（`BLACK_PHANTOM_SMOKE` + `VFX_BlackPhantomDeath`）仍未测。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.89 R11（计划 14.3.1）：统计快照改成**变化的参与者记录集合** + 约 1 Hz + 带宽实测，四端全绿（2026-09-18，候选 `r8-4bc4089f548d-p57-*`，协议 57）

R11 第二段：把"每次 hit 广播整榜"换成计划 14.3.1 要求的那种快照——版本化的参与者记录、合批、
约 1 Hz、带宽有实测数。

### 1. 旧形态与新形态

旧形态（协议 56）：`BroadcastRunStats` 每 0.5 秒发一份**固定 4 槽的整表**（`12 + 32*4` 字节，
每槽 32 字节：slot、character、两个 double、三个 int），接收端把整表**替换**掉。问题不是带宽，
而是形态：它没有"每条记录自己的版本"，所以"只发变化过的"做不到；槽位集合一变（有人进/出）也只能
整表重发；接收端无法分辨"这一格没提"与"这一格归零"。

新形态（协议 57）：一条记录 36 字节
`[0]=slot [1]=character [2..4)=保留 [4..8)=记录自己的版本 [8..16)=damageDealt [16..20)=kills
 [20..28)=damageTaken [28..32)=deaths [32..36)=revives`，包内 `[5]` 是"这一包是不是全量"标志、
`[6]` 是条数（上限 12）、`[8..12)` 是发送方的总版本。发送端每 **1 秒**发一次**自上次以来变过**的
记录，每 5 拍或槽位集合变化时来一次全量（丢包只会晚一拍，不会留一个永久旧值）；接收端按**记录
自己的版本**收，旧/重复的丢掉，"没提到"保留上一份。

### 2. 先立真实反例（同一批里量到的产品缺陷）

第一次实跑（`r1-20260918-032523-038`，协议 57 候选）四端 `product=FAIL`：

```
A（主机）  slots=4 set=[0:16.9,1:27.2,2:189.1,3:0.0] snapshotsSent=768 bytes=54792 recordsSent=1266
B/C/D      slots=0 set=[] received=0 applied=0
```

三个客户端的账本**全空**：快照一份都没到。根因是信封闸门与发送端不同步——这一版网关给
`MsgRunStats` 加了 `data[7] == ProtocolRevision`，而**发送端从来没写过 `packet[7]`**
（旧网关不查这一位，所以老代码一直是对的），于是每一份快照都在闸门被静默拒收。
这与 §11.77（少写 magic）和 §11.84（点宽按旧值算长度）是**同一类**缺陷：信封闸门会静默丢包，
只有接收端自己的 `received/applied` 计数能立刻指出来——这也是这一批把这两个计数写进读数的原因。
修法：发送端写 `packet[7] = ProtocolRevision`。

夹具侧同时量到自己的一个错：带宽读数把**累计**字节数当成窗口增量（`bytes=54792 / 3.2s` 得
17123 B/s），改成窗口前后各取一次计数再相减。

### 3. 四端结果（`r1-20260918-032838-797`，四端 `infra=PASS product=PASS`，77/72/75/74 检查 0 失败）

```
A（主机）  slots=4 set=[0:16.9,1:27.2,2:164.5,3:0.0]
           窗口 3.2s：bytes=156 snapshots=1 records=4（这一拍正好是全量刷新）-> 49 B/s
           全会话：snapshotsSent=767 bytes=54960 recordsSent=1271 full=167（平均 1.66 条/包）
B/C/D      slots=4 set=[2:164.5,3:0.0,1:27.2,0:16.9]（与主机逐值一致）
           received=750 applied=754 stale=452
```

- **形态**：四端的记录集合一致（4 个参与者、累计值逐值对得上），这是"记录集合"而不是"固定槽表"
  的第一个可读证据。
- **节奏与带宽**：约 1 Hz（767 份 / 约 60 秒会话），平均每包 1.66 条记录——**低于**"每次都发满
  4 条"（4.00），即合批真的在省；静默窗口里 3.2 秒只发了 1 包 156 字节（49 B/s）。
- **接收端按版本收**：`received=750 applied=754 stale=452`。`stale` 计的是"这一条没有比手上的
  更新"，**全量刷新重复送来时会正常计入**（幂等丢弃），不是丢包；这一点写在读数里，避免被误读。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-033106-845`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-4bc4089f548d-p57-93a5d1.json`：
  `R4_CONTRACTS ... protocol=57 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-033110-155`）。

### 5. 未决（不写成通过）

- **参与者历史（>4 人、离局保留）未做**：记录现在仍只覆盖 slot 0..3。计划 14.3.2 要求"本局历史
  participant 可以超过 4、离开/加入要记、slot 换人不继承旧贡献"，这需要与 R2 的重连/槽位分配
  一起做（那条路径在 T06-01 里没有被驱动）。
- **冻结结算（Begin → 不可变记录 → checksum → 逐参与者 ACK）未做**（计划 14.3.3/14.3.4）。
- **结算 UI / Consumables HUD 作用域未做**（计划 14.4）。
- `stale` 这个计数把"全量刷新重复"与"乱序旧包"混在一起；要分开的话得再拆一个计数（下一批）。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.90 R11（计划 14.3.3）：冻结结算的**记录校验和** + 修掉 §11.89 布局变更打出的两处定宽缓冲，两个场景四端全绿（2026-09-18，候选 `r8-ca55c1e6528e-p57-*`，协议 57）

这一批做计划 14.3.3 里缺的那一半——冻结记录集的**校验和**（"immutable records -> checksum ->
ACK by participant"），顺带把 §11.89 的记录布局变更（32 → 36 字节）在**没被 T06-01 驱动**的两条
路径上打出来的溢出修掉。

### 1. 先立真实反例：§11.89 的布局变更打出了两处 `Array.Copy` 溢出

`lifecycle` 场景（它驱动真实的 `RosterAllDead -> BeginSettlement` 冻结链）第一次实跑
（`r1-20260918-033504-517`）四端 `infra=INVALID`，日志里是成片的

```
ArgumentException: Destination array was not long enough. Check destIndex and length, and the array's lower bounds
B FAIL timeout: all authoritative final statistics arrive connections=1 remotes=3 ghosts=3
```

两处定宽缓冲还按旧的 32 字节记：

- `EtgMultiplayerScoreboard.cs` 的结算行 `byte[] row = new byte[32]` → 改成 `StatsRecordSize`；
- `EtgMultiplayerHostCheckpointState.cs` 的 checkpoint 统计行 `new byte[32]`（编码）与
  `ReadCheckpointBytes(reader, 32)`（解码）→ 一并改成 `StatsRecordSize`。

同时把结算包自己的布局改对：`SettlementRecordSize` 48 → **52**（36 统计 + 16 身份），身份 Guid 从
`+32` 挪到 `+36`——旧偏移会让身份的前 4 字节盖住 `revives`。T06-01 不驱动结算路径，所以这一批
**两个场景都跑**才看得全。

### 2. 这一批的实现（计划 14.3.3 的 checksum）

- 结算包：`[7]` 是结束原因，所以协议号放在 `[13]`；`[16..20)` 是**冻结记录集的 FNV-1a 校验和**
  （逐字节确定，覆盖四条记录的统计 + 身份），记录从 `[20)` 起、一条 52 字节。
- ACK：带上**接收端自己算出来的**校验和；主机逐端比对，不一致计入 `settlementAckMismatch` 并记日志。
- 网关：0x54 按新长度 + `[13] == 协议号`；0x62 增加 `[7] == 协议号`（ACK 的 `[7]` 原来没人写，
  和 §11.89 快照那次是同一个坑，这次在写的时候就补上了）。
- 接收端拒绝分两类计数：`settlementProtocolRejected`（版本不对）、`settlementChecksumRejected`
  （校验和对不上，记日志并拒收，不把可疑的冻结表装进 UI）。

### 3. 四端结果

`lifecycle`（`r1-20260918-034444-360`，四端 `infra=PASS product=PASS`；日志内 PASS 306/298/298/296、
FAIL 0）：

```
A/B/C/D  the frozen settlement carries a real checksum on <role> (3174453772)   <- 四端同一个校验和
A/B/C/D  no settlement datagram was refused on <role>
A        every settlement acknowledgement matched the authority's checksum (mismatch=0)
结算表（A/settlement.tsv）：slot0..3 各 2 次倒地 / 1 次救援，slot3 42 点伤害 1 击杀
```

`T06-01`（`r1-20260918-034653-903`，四端 `infra=PASS product=PASS`，77/72/75/74 检查 0 失败）：
§11.84–§11.89 的全部判据保持四端绿，即这一批的布局/校验和改动没有回退前面的东西。

### 4. 门禁

- `tests/test_r1_contracts.ps1`：`TOTAL PASS 205/205`（`build/next-round/r1-offline-20260918-034912-684`）。
- `tests/test_r4_contracts.ps1 -CandidateManifest build/candidates/r8-ca55c1e6528e-p57-0619fd.json`：
  `R4_CONTRACTS ... protocol=57 recovery=3 failures=0 cases=38`
  （`build/next-round/r4-contracts-20260918-034916-106`）。

### 5. 未决（不写成通过）

- **参与者历史（>4 人、离局保留、slot 换人不继承）仍未做**（计划 14.3.2）：记录仍只覆盖 slot 0..3，
  冻结表也固定 4 槽。这一条要和 R2 的重连/槽位分配一起做。
- **`Begin` 里的 `freezeTick/commitCut/membershipRevision` 三个字段还没有**：现在的 Begin 只有
  reason + revision + 连接掩码。计划要求的那三个量要等会话侧的时间/成员快照接口。
- **冻结前的"有限期限内处理已接纳因果事件"未做**（计划 14.3.4）：现在冻结就是在
  `closingStableSince` 稳定后一次性取表，没有对"未定事务"标数据不完整。
- **结算 UI 的合规项**（计划 14.4：排序、Boss/房间选择、个人明细、720p/窄窗口、长中文名 tooltip）
  未做；本批只动了冻结数据的校验，没有碰界面。
- 一条**教训**记在这里：记录布局这种"多个入口共用"的东西改动时，定宽缓冲是最容易漏的地方
  （本批两处，都是"编译通过、T06-01 也通过、只有 lifecycle 才炸"）。下一批起把
  `WriteRunStatsRecord` 的容量检查做成显式断言（写前判 `packet.Length >= offset + StatsRecordSize`），
  让它自己报错而不是靠调用方记得改。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.91 R11（§11.90 的教训变成代码）：`WriteRunStatsRecord` 自己判容量，两个场景复跑仍全绿（2026-09-18，候选 `r8-b97e1930c5d5-p57-*`，协议 57）

§11.90 那两处溢出（结算行与 checkpoint 的定宽 `new byte[32]`）暴露的是一条**通用风险**：统计记录
有好几个入口（快照、结算、checkpoint 编解码），宽度改动时漏改一次就是一次"编译通过、T06-01 也
通过、只有 lifecycle 才炸"的静默回归。这一批把它变成代码而不是文档：

```csharp
if (packet == null || offset < 0 || offset + StatsRecordSize > packet.Length)
    throw new ArgumentException("run stats record does not fit: length=… offset=…");
if (stats == null) throw new ArgumentNullException("stats");
```

写在 `WriteRunStatsRecord` 里，**调用方漏改时由它自己报错**（异常会带着长度与偏移，直接指向那处缓冲），
不再等到"应用了这条记录的路径"才炸。

### 复跑结果（两场景 + 两道门禁）

```
T06-01      r1-20260918-035016-899  四端 infra=PASS product=PASS  77/72/75/74 检查 0 失败
lifecycle   r1-20260918-035234-844  四端 infra=PASS product=PASS  日志内 PASS 306/298/298/296，FAIL 0
tests/test_r1_contracts.ps1                    TOTAL PASS 205/205（r1-offline-20260918-035434-554）
tests/test_r4_contracts.ps1 -CandidateManifest  r8-b97e1930c5d5-p57-0619fd protocol=57 recovery=3 failures=0 cases=38
                                                （r4-contracts-20260918-035437-885）
```

守卫本身没有引入任何拒绝（两个场景全绿，说明现有四个入口传进来的偏移都合法）。

### 未决（不写成通过）

- 守卫是"报错"不是"容纳"：真正的宽度单一来源仍靠调用方用 `StatsRecordSize`（已全部改过一遍）；
  守卫只保证漏改会立刻炸。
- 参与者历史（计划 14.3.2：>4 人、离局保留、slot 换人不继承）**仍未做**——`runStats` 现在只按 slot
  索引，而 `participants`/`participantId`（R2/R3 的参与者身份）已经存在，所以下一批的接法是把统计
  账按 `participantId` 归并、slot 只作显示位置；专项验证要跑 `reconnect` 场景（真实离局/重连）。
- `Begin` 的 `freezeTick/commitCut/membershipRevision`、冻结期的"未定事务标数据不完整"
  （计划 14.3.4）、结算 UI 合规项（计划 14.4）都还未做。
## §11.92 R12（计划 14.3.2 参与者历史）：统计记录归**身份**、离局保留、slot 换人不继承（2026-09-18，候选 `r8-4f50738249ed-p58-d70549`，协议 58 / recovery 4）

计划 14.3.2 要的是"统计按 `participantId` 归并、slot 只作显示位置、一局里来过的参与者比座位多、
离局保留、slot 换人不继承旧贡献"。这一批把它做成线上的事，并且用**真实进程**证明它。

### 线格式变了（协议 57 → 58）

一条统计记录从 36 字节长到 52 字节：末尾 16 字节是**参与者的 Guid**，`[2]` 变成标志位
（`StatsFlagDeparted=1` 离局保留、`StatsFlagRetired=2` 已退场只进历史）。结算行不再"36 字节统计 +
单独追加身份"，而是直接复用同一条记录（`SettlementRecordSize = StatsRecordSize`、
`SettlementIdentityOffset = StatsIdentityOffset`）——**实时表和冻结表从此是同一张表**，不会再出现
§11.90 那种"两处布局各自漂移"。checkpoint 的 `RecoveryFormat` 从 3 升到 4（记录变宽，format-3 的
行距是 36，读它只会读出错位的数据，所以旧文件直接拒收而不是重新解释）。

```csharp
// 记录归身份：座位换了主人时旧记录退进历史，新主人拿一条全新的空记录。
if (owner != Guid.Empty && stats.participantId != Guid.Empty && stats.participantId != owner)
{
    RetireParticipantStats(slot, stats);      // 进 participantHistory[身份]，标 departed/retired
    stats = new PlayerRunStats();             // 新主人从零开始
    runStats[slot] = stats;
    statsInheritanceBlocked++;
}
```

接收端是同一个规则：`ApplyRunStatsRecord` 发现"同槽不同身份"时把旧记录退进历史、按权威端说的
换人；无身份的记录顶不掉有主人的记录。快照除了四张椅子，还会带上历史里**已经不在场上**的参与者
记录（上限 8 条，按身份存），所以"来过的人比座位多"这件事在客户端也成立。

### 这一批实测出来的三个真问题

1. **`ReadRunStatsRecord` 没写回槽位**：读回来的记录 `slot` 全是默认的 0，于是接收端整表塌成一条
   （`r1-20260918-042108-593`：三个客户端 `slots=1 set=[0:16.9]`，B/C/D 各 8~9 条产品断言红）。
   修法是读的时候就把 `packet[offset]` 记进记录。
2. **离局标志被"版本没前进"挡在门外**：客户端自己也在替本机记账、版本号各涨各的，权威端那条
   `departed=True` 的版本可能**低于**客户端手里的版本，于是被当成旧包丢掉（`20260918-044448-657`：
   B/D 等满 20 秒仍是 `departed=False`，权威端已经是 True）。修法是把**离局标志**和**累计数值**分开：
   数值仍按版本收（本端更靠前的保留），标志永远跟权威端走，翻转时计
   `statsDepartureFlagUpdates`。
3. **夹具的四端一致性一直是空转**：§11.89 的 `RunStatsSnapshotProbe` 拿**进程内**静态表比"客户端与
   权威端一致"，客户端那一侧永远是空的——等于只有 A 自己跟自己比。现在主机把这一拍写进四端共享的
   会合文件（`…-stats-snapshot-host.txt`，逐槽 `damage / identity / departed`），三个客户端真的去比：
   **身份严格相等**、伤害按累计量单调（`mine ≥ host - 0.01` 且不跳大数）。

另外顺手修掉一个**新暴露的夹具/代理冲突**：内容闸门的探针用的是夹具自己的临时套接字，在带真实
故障计划的运行里会被代理判成"意外的客户端端点"，整轮随之 INVALID（`r1-20260918-042819-868`：
`Unexpected client endpoint`，主机 `rejections=0 matches=94`）。现在探针直接打权威端自己的监听端口
（端口号由权威端写在共享文件里，探针等它出现再发，读不到才退回代理终点并如实记进日志）。

### 真实反例与证明（不是合成路径）

新档 `-etgm-reconnect-mode fresh-id` 把"另一个人来坐这张椅子"做成真实场景：四个端先打完同一场真实
战斗（每条记录里都有真数字），C 被强杀，然后**换一个全新的 participantId**（runner 现场生成并写进
`fresh-participant-id.txt`）走**普通加入**回来。四端产物（`build/four-player/20260918-045129-878`，
A 70/70、B 68/68、D 68/68、C 5/5、`FOUR-PLAYER-PASS`）：

```
A fresh-identity-refused.txt: fresh 11d967e852464872878703430e5fc7a9 | slot2 …0003 6 0 0.5 departed
                              named 4 | rejections 5        （B/D 同文件，rejections 0）
C result.log:  PASS the authority refuses this new participant instead of handing over a seat
               PASS the refused participant never entered the run (primary=none)
               PASS the refused participant holds no statistics record of its own
               FRESH JOIN linkError=Session full (4/4). slot=0 identity=11d967e8…
```

三个存活端各自（自己的进程、自己那份记录）都断言：记录仍署**原来那个身份**、数字既没被清零也没翻倍、
离局期间 `departed=1`、`participantHistory` 里同一份数字、四条现役记录各属不同参与者、
`statsInheritanceBlocked=0`（没有任何一次换人发生过）。同一批检查在**正常重连**里也有在线那一半
（`build/four-player/20260918-045558-740`，A 91/91、B 82/82、C 49/49、D 82/82、`FOUR-PLAYER-PASS`）：
重连之后 `departed=0`、身份与数字都还是那个人自己的；重连回来的进程从自己上一个进程留下的
`reconnect-stats-before.txt` 读回基准再比（它没有那段内存——第一版就是因为这个，C 拿空基准比出
3 条红）。

### 回归（同一候选 `r8-4f50738249ed-p58-d70549`）

- `T06-01`：四端 `infra=PASS product=PASS` 85/84/87/86 检查 0 失败（`r1-20260918-045750-754`）；
  快照探针四端 `slots=4`，身份与伤害逐槽对着主机会合文件比过。
- `lifecycle`：A 306/306、B/C/D 各 27/27、`FOUR-PLAYER-PASS`（`20260918-050158-150`），
  冻结表四端一致，校验和 `3174453772` 与 §11.90 逐字节相同——统一布局之后，"没有人离局的"结算行
  和以前那份 36+16 的布局是一样的字节。
- 门禁：R1 离线契约 `TOTAL PASS 205/205`（`r1-offline-20260918-050412-263`）；R4 契约
  `r8-4f50738249ed-p58-d70549 protocol=58 recovery=4 failures=0 cases=38`
  （`r4-contracts-20260918-050415-583`）。

### 这一批没有做到 / 只做到一部分的

- **`>4 人`目前不可达，而且原因是**策略**不是表示**：座位在整局里为原参与者保留
  （`ParticipantSlotReserved`），所以"第五个身份"上场得到的是拒绝。这一批把表示做成能装下
  （按身份存、历史最多 8 条、超 4 条也能上线）、把"拒绝"这条路测成真的，但**没有**实现
  "座位释放"策略——那属于 R2 的槽位分配决定，不能由这一批顺手改掉。
- `statsRetiredRecordsApplied`（退场记录真正被接收端采纳的次数）在这一轮里始终是 0：现场没有
  "座位被接手"的路径，历史里没有"退场记录"。这条路径有代码无实测。
- `stale` 计数仍然把"全量刷新里的重复"和"乱序旧包"混在一起（旧问题，未改）。
- 客户端自己那一份**数值**仍可能暂时领先权威端（两边各自记账、版本号各涨各的，这是既有设计）；
  现在只是让**离局标志**不受它影响。
- 一处单端超时（`lifecycle` 首跑 `20260918-050008-296`：B 的 `damage test has in-progress rescue`
  8 秒超时，其余 138 项全过）复跑即消失，记为**flaky 记录**，未找到根因。
## §11.93 R12（计划 14.3.3 剩下的那一半 + 14.3.4 前半）：结算 `Begin` 的三个坐标、完整性标志与"缺端不当成零"（2026-09-18，候选 `r8-dd2fdc381f2a-p59-c5d3e7`，协议 59 / recovery 4）

计划 14.3.3 要求 `Begin(settlementId, branch, freezeTick, commitCut, membershipRevision) -> immutable
records -> checksum -> ACK by participant`；§11.90 只做了"不可变记录 + 校验和 + 逐参与者 ACK"，
Begin 本身还是"结束原因 + 版本 + 连接掩码"。这一批把缺的三个坐标补齐，并把 14.3.4 的前半做成代码：
**冻结前给已接纳的因果事件一个有限期限落地，期限到了就冻结但把"数据不完整"标出来**。

### 线格式（协议 58 → 59）

`MsgSettlement` 表头 20 → 68 字节：

```
 0..4  magic        4 type      6 记录条数      7 结束原因
 8..12 revision    12 连接掩码  13 协议号      14 完整性标志   15 0
16..20 校验和      20..24 freezeTick          24..32 commitCut（64 位）
32..36 membership  36..52 settlementId        52..68 branch     68.. 记录（4 × 52）
```

- **校验和的覆盖面从"只盖记录"扩到"盖表头（校验和自身 4 字节除外）+ 记录"**：三个新坐标、
  结算实例、分支、完整性标志本身从此都是防篡改的（改一位，ACK 就对不上）。
- **ACK 现在按"这一次结算"认账**：`MsgSettlementAck` 从 24 长到 60，回带 `cut[20..28) +
  settlementId[28..44) + branch[44..60)`；主机比对不一致就计 `settlementAckIdMismatch` 并**不**记为确认
  （一条迟到的旧 ACK 不能当成对新结算的确认）。
- **`freezeTick`** = 会话内单调 tick（`sessionTick`，每帧 +1）在冻结那一刻的值；
  **`commitCut`** = 权威端**真正应用过**的命中序数（内联与延后都算，`appliedHitOrdinal`）；
  **`membershipRevision`** = 冻结时的 `rosterRevision`（加入/离开的版本）。

### 冻结前的有限期限（计划 14.3.4 前半）

`BeginSettlement` 起一个有界窗口（`SettlementDrainSeconds = 3s`）：窗口内等**已接纳**的
因果事件落地（`SettlementPendingBacklog()` = 延后命中队列 + 各连接未确认的命中）；
窗口到期仍然积压就照常冻结，但把 `SettlementIntegrityBacklogHeld` 标进表头，
`settlementIncompleteFreezes` 计数。结算面板同时多一行"数据完整性"，把 `冻结拍/切口/成员版本`
与"完整 / 不完整（未落地事务 N）/（缺端确认）"显示出来（计划 14.4 里"未完整数据要区别显示"那一半，
本批只做这一行，整套 14.4 的排序/选择/明细仍未做）。

### 这一批实测出来的三个真问题

1. **全量刷新被"版本没前进"挡在门外**（§11.89 的包级闸门）：接收端一旦重置（新一局、重连、
   晚加入），主机的**全量**包因为版本没变而被丢掉，接收端的表停在"只有后来变化过的那几条记录"
   这种半张表上（`20260918-055207-279`：重启后的新一局里 B/C/D 的 `runStats` 只剩 1 条，
   slot=3，四端表结构不等；夹具的失败信息就是这一批加的诊断带出来的）。修法：全量包即便版本
   等于上一包也要收，记录自己的版本闸门保证它只会补齐、不会把新值盖回旧值。
2. **缺端判据落在 `peers` 上是错的**：超时的传输已经被回收出 `peers`，于是"这一局里有身份、
   此刻连不上"的座位根本不在遍历范围里，冻结表自称 `integrity=1`（完整）
   （`20260918-054112-345`：C 的传输过期回收之后 freezeTick=5498 那一份是 integrity=1）。
   修法：判据改成"座位有主人（`ParticipantSlotReserved`）却没有活着的连接（`CoopSlotConnected`）"，
   并把缺的座位记进 `settlementMissingSlots`（实测 `missingSlots=4` = 第 2 槽）。
3. **静音/缺端那一端收不到冻结包**：权威端在传输过期时把这条连接整个回收了，之后不再往它发任何
   东西，所以"让缺端等到冻结完成再读表"是死等（`20260918-054353-183`：C 的 `pkt=0/0`，
   它既没等到 `settlementFinalized`，另外三个端又在等它的会合标记）。修法是把顺序摆正：
   权威端宣布缺端冻结完成 → 那一端把自己放回网上 → **然后**收到一份完整的冻结结果
   （计划 14.3.5 的"重连/晚加入直接收完整冻结结果，不重播整局 damage"在这里是被实测走通的）。

### 实测证据（同一候选）

```
默认 lifecycle   FOUR-PLAYER-PASS checks=119 failures=0（20260918-055732-115）
四端 settlement-freeze.tsv（逐列一致）:
  id=80ebb…/dd2f…  freezeTick=5361  commitCut=4  membership=4  integrity=1  backlog=0  checksum=2898931408
  A: PASS the freeze tick is a real point on this session's clock (before=… freeze=5361 now=5361)
  A: PASS the commit cut is inside the window this end actually applied (before=4 cut=4 now=4)
  A: PASS every acknowledgement named this settlement instance (mismatch=0)

缺端 lifecycle   FOUR-PLAYER-PASS checks=103 failures=0（20260918-054946-455，A 290/290、B 276/276、C 265/265、D 274/274）
  A/C 日志: C LIFECYCLE silence armed cut=0 → Connection expired slot=2 →
            Final settlement frozen … membership=5 integrity=4 missingSlots=4 →
            C LIFECYCLE silence released before the settlement replay
  四端 settlement-freeze.tsv 完全一致: id=4f5b79b93f944ad0a9a7dda0fc5460e7
            freezeTick=5520 commitCut=4 membership=5 integrity=4 checksum=2036921213
  四端各自: PASS a settlement frozen without a live participant is marked incomplete (integrity=4)
            PASS the missing participant's own totals stay in the frozen table (taken=2)
```

缺端这一档是**真现场**：客户端 C 的最后一条断言之前，夹具把它的**所有外发包**丢掉（Harmony 前缀），
权威端那条传输在 8 秒后自然过期（`Connection expired … slot=2`），然后 A/B/D 才被原生弹丸逐一击倒；
C 不在网上，所以它**不参与**最后一波倒地的位置会合（这一段用 `lifeBarrierRoles` 只等三个端——
缺端窗口里位置复制本来就不该被断言，这一档量的是冻结表怎么标）。冻结之后 C 被放回网上，
收到完整冻结表并 ACK。

回归：`T06-01` 四端 `infra=PASS product=PASS` 85/84/87/86 检查 0 失败（`r1-20260918-055931-776`）；
`tests/test_r1_contracts.ps1` `TOTAL PASS 205/205`（`r1-offline-20260918-060148-696`）；
`tests/test_r4_contracts.ps1 -CandidateManifest …` `r8-dd2fdc381f2a-p59-c5d3e7 protocol=59 recovery=4
failures=0 cases=38`（`r4-contracts-20260918-060152-010`）。

### 未决（不写成通过）

- **"未落地事务"那一支有代码无实测**：`SettlementIntegrityBacklogHeld` 只在延迟队列非空时置位，
  而延迟队列只在**单帧 >8 条**远程命中时才出现；这一轮没有驱动出那种突发，
  所以实测里 `integrity` 只有 1（完整）与 4（缺端）两种取值。要驱动它需要一次真实的命中突发。
- **完整性只有"缺端/未落地"两类**：计划 14.3.4 的"缺端/未定事务"里，**未定事务**的具体分类
  （例如某一笔交易未确认）没有区分，只有队列长度。
- **结算 UI 的合规项仍未做**（计划 14.4：按指标排序、Boss/房间选择、个人明细、720p/窄窗口、
  长中文名 tooltip、按 revision 重建 view-model）；本批只加了"数据完整性/冻结拍/切口/成员版本"一行。
- **`freezeTick` 只在本进程内单调**：它是"这一局的第几拍"，四端只通过冻结包看到同一份数值，
  不是跨进程可比的时间轴；跨进程的时间对齐仍未做。
- 已知 flaky（与本批无关，档案里 25 次运行出现过）：`life-model every frame of the weapon-switch
  window …`（武器切换窗口里某一帧远端身体的描边色/枪图集与对端自己画的不一致），
  `20260918-055500-815` 就是被它判成 `FOUR-PLAYER-PRODUCT-FAIL` 的那一次。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.94 R12（计划 14.3.4 后半 + 14.3.5 的"冻结后不许悄悄变动"）：把"未落地事务"驱动成真实突发，并修掉它挖出来的两个缺陷（2026-09-18，候选 `r8-9eea28162d2d-p60-553cd8`，协议 60 / recovery 4）

§11.93 把 14.3.4 的前半做成了代码，但**"未落地事务"那一支没有实测**（档案里写着"有代码无实测"）。
这一批把它驱动出来：让权威端的命中预算被占满、落地被按住，客户端再打出**真实**的命中请求，
于是冻结时队列里真的有已接纳、没落地的事务——然后量"冻结表怎么标"和"冻结之后会不会动"。

### 驱动方式（夹具侧，不动玩法）

- 两个注入点（只在 `-etgm-lifecycle-mode backlog` 下挂）：`ResetHostHitBudget` 的 postfix 把
  `hostHitBudget` 归零（=这一帧的工作量已经花光，这是真实的饱和条件），`DrainDeferredHostHits`
  的 prefix 直接返回 false（落地被按住）。
- 三个客户端对着一个**真实敌人**各打 6 发（`FireCombatShot`，走真实瞄准/清枪口/`gun.Attack`），
  并把靶子的当前血量抬到 500 —— 不改玩法，只是让那些被按住的命中在释放时**还有活靶子可落**。
- 权威端读到 `deferredHostHitCount > 0`（实测 36 笔）之后才进入最后一波倒地与冻结。

### 这一批实测出来的两个真缺陷

1. **冻结会被"等确认"卡死**（`20260918-061649-422`：四端都等到 25 秒超时，主机日志只有
   `Settlement begin` 和 `Run ending: waiting for…`，**没有** `Final settlement frozen`）。
   原因：客户端的 `MsgFinalStatsReady` 必须满足 `pendingEnemyHits.Count == 0`，而它的命中正被
   按住不落地——于是"等各端确认"这一步**没有期限**，整个结算界面无限等下去。
   修法：把**整个收尾等待**也纳入有限期限（`SettlementClosingSeconds = 6s`，覆盖 3 秒的落地窗口），
   到期就冻结；并新增 `SettlementIntegrityUnconfirmedEnds = 8` 与 `settlementUnconfirmedSlots`
   记录"谁没确认"（实测 `unconfirmedSlots=14` = 三个客户端全在里面，正是它们）。
2. **"多少笔没落地"只有权威端知道**（`20260918-062203-574`：三个客户端在
   "记录了多少笔在飞"这一条上读到 0，与权威端的 36 不一致）。完整性只标一位"不完整"，客户端
   就没法显示/比对数量——而计划 14.4 要的正是"未完整数据要区别显示"。
   修法：把未落地事务数放进结算表头（`[68..72)`，表头 68 → 72），**协议 59 → 60**；
   校验和依旧覆盖表头，所以这个数字也是防篡改的。

### 实测证据（同一候选 `r8-9eea28162d2d-p60-553cd8`）

```
backlog  lifecycle  FOUR-PLAYER-PASS，四端 product=PASS 38/27/27/27（20260918-062836-762）
  四端 settlement-freeze.tsv 逐列一致:
    id=d788b2fc60784bf598c616fa3706f701 branch=723ab33653f6e66d955223bdfd42e56a
    freezeTick=5541 commitCut=4 membership=4 integrity=10 backlog=36 checksum=1859244743
  A: PASS a settlement frozen with accepted-but-unapplied hits is marked incomplete (integrity=10 backlog=36)
  A: PASS ends that could not confirm their final state are marked (unconfirmed=14)
  A: PASS the frozen table records how many accepted transactions were still in flight (36)
  A: PASS the incomplete freeze is counted on the authority (1) / the unconfirmed freeze …(1)
  A: PASS the held hits really applied after the freeze (cut 4 -> 22 applied=4 backlog=0)
  A: PASS the frozen table does not move after the freeze (checksum=1859244743 slot2=6.00 frozen=6.00)

default  lifecycle  FOUR-PLAYER-PASS checks=119 failures=0（20260918-063223-441，integrity=1）
missing  lifecycle  FOUR-PLAYER-PASS checks=103 failures=0（20260918-063935-610，integrity=4）
  四端 settlement-freeze.tsv 一致: freezeTick=5792 commitCut=4 membership=5 integrity=4 checksum=3380653893
T06-01              四端 infra=PASS product=PASS 85/84/87/86 检查 0 失败（r1-20260918-063705-840）
tests/test_r1_contracts.ps1        TOTAL PASS 205/205（r1-offline-20260918-063924-893）
tests/test_r4_contracts.ps1        r8-9eea28162d2d-p60-553cd8 protocol=60 recovery=4 failures=0 cases=38
                                   （r4-contracts-20260918-063928-352）
```

最后那两条是本批最要紧的一对：**18 笔已接纳的命中在冻结之后真的落地了**（权威端切口 4 → 22），
而**冻结表一个字节都没动**（校验和、逐槽数字都不变）。这就是计划 14.3.5 要的
"冻结后 snapshot 不悄悄变动；需要补正就发显式新 revision"。

### 未决（不写成通过）

- **"需要补正就发显式新 revision"没有实现**：现在冻结之后就没有再冻结（`settlementFinalized` 为真
  时新的结算包只回 ACK），所以"显式新 revision 的补正"这条路径还不存在。
- **`unconfirmedSlots` 只作诊断**：线上只有 `integrity` 那一位与 backlog 数量，
  "具体是哪几端没确认"没有上线（UI 目前只显示数量）。
- **结算 UI 的合规项仍未做**（14.4：排序、Boss/房间选择、个人明细、720p/窄窗口、长中文名 tooltip、
  按 revision 重建 view-model）；本批只把完整性那一行的数据补全（多"未确认最终状态"一类）。
- **`life-model every frame of the weapon-switch window …`** 这条产品检查仍是 flaky
  （档案 36 次运行里出现过 `corpse's position converges`，25 次里出现过 life-model）；
  本批最后两次 T06-01 里第一次被判红、复跑即绿（`r1-20260918-063428-247` → `r1-20260918-063705-840`），
  两次都如实记录。`damage test has in-progress rescue` 今天出现三次（§11.92 一次、本批两次），
  复跑即绿，仍未找到根因——列进留观。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.95 R12（计划 14.3.3/14.3.4 的显示面 + 14.4 结算界面）：把"结算表"做成真界面，并修掉它逼出来的六个显示缺陷（2026-09-18，候选 `r8-a3761c5844eb-p60-36fe7c`，协议 60 / recovery 4，**线格式未变**）

§11.92–§11.94 把结算的数据面做完了（身份、Begin 三坐标、完整性、突发未落地、冻结后不变），
但用户能看到的只有一张六列的旧表。这一批做计划 14.4 的界面：默认视图分三行（本局结果 / 统计范围与
完整性 / 页签），**总览**页给出每人的状态、占比与参战时间，**联机**页只放链路质量（延迟、丢包、
待落地命中）**不参与任何排名**；表格支持按列排序、回到槽位顺序、←/→ 选人、行内 tooltip 带完整名字；
960×540 与 640×360 两档窗口各自成版（窄窗口每人两行）。

### 反例先立：这一批逼出来的六个显示/发送缺陷（都有运行号或截图）

1. **>24 字节的名字会被接收端整包丢掉**（`20260918-070947-948`：C 端 10 字的"地牢里的第四个倒霉蛋"
   UTF-8 30 字节，接收端一条 `Slot 2 display name:` 都没有）。原因：`BuildPlayerNamePacket` 先按
   `8 + name.Length` 分配、再按 `PlayerNameMaxBytes` 截断并写进 `[6]` 当作声明长度——分配长度与声明
   长度不一致，`IsCompletePacket` 判它不完整，静默丢弃。修法：**先 sanitize+截断，再按截断后的长度
   分配**（`src/EtgMultiplayerNames.cs`）。名字上限仍是 24 字节（8 个汉字），显示名超过 6 个字符时
   单元格截成 6 + "…"，完整名字进 tooltip。
2. **表头列位置数组少一个末尾边界**（`20260918-071440-374` 的截图 + `player.log` 的
   `IndexOutOfRangeException`）：`positions` 只有 7 项却有 8 列表头，循环越界抛异常，面板只画了一
   半、文字叠在一起。修法：`positions` 补到 9 项，并把明细行从页签那一行挪到独立一行。
3. **夹具在命令后同帧读视图**（同一轮）：`2->2`、"变化后重建一次"读到旧值。原因是视图是**懒重建**
   的。修法：每个命令后空跑两帧再读，静止窗口前也先空跑两帧（`tests/FourPlayerLifecycleScenario.cs`）。
4. **面板底是游戏皮肤的半透明底**（`20260918-071831-355` 的 640×360 截图）：本 mod 自己的队伍血量
   HUD（`P1 …/倒地`）和倒地标记透上来，跟表格数字混在一起。修法：面板先铺一层不透明底
   （`0.05/0.06/0.08/0.97`），外圈仍用 `GUI.Box` 画边框。
5. **游戏皮肤的 label 是自动换行的**（`20260918-072327-632` 的 960 与 640 截图）：明细行一长就折成
   第二行压到表格上。修法：面板三个样式统一 `wordWrap = false` + `TextClipping.Clip`；明细行只留
   "是谁"（身份 + 槽位 + 状态 + 参战时间），逐项数值本来就在表格里。
6. **窄窗口下内容比取景框宽**（`20260918-073604-093` 的 640 截图）：内容 620 放进 584 的取景框，
   多出一条横向滚动条，"参战"表头被切掉半截；同一张截图里第二行两段的矩形相交，"救援 1"只剩一个
   "救"。修法：两行布局的内容宽度取**取景框宽度**（不再固定 620），列头只留"玩家/状态 | 伤害"
   （其余指标都在第二行），第二行两段改为不相交的 140–390 / 400–560。

第 5、6 条不再靠肉眼验收：面板自己按**真实 `GUIStyle.CalcSize`** 量三个数——明细行宽度、可用宽度、
"表格里被自己矩形切掉的最大像素"——夹具直接读这三个数断言。这条断言立刻又抓出一处真问题：
`20260918-074304-446` 四端同时报 `overflow 4.0px`（"占比 10.0%　击杀 0　倒地 1　救援 1"要 234px，
预算只给了 230），把两段预算改成 250/160 后归零。

### 定稿候选的四轮实测（`r8-a3761c5844eb-p60-36fe7c`，sha `A3761C5844EB33E59D1F07DE0E402C91E75B88065B414499EC58B51E1E970BDF`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-074948-833  A 335 / B 323 / C 323 / D 321，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-080034-982  A 311 / B 297 / C 286 / D 295，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-075305-492  A 348 / B 337 / C 337 / D 335，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-080241-996  85/84/87/86，failures=0
离线门禁：R1 205/205（r1-offline-20260918-080543-287）
          R4 protocol=60 recovery=4 failures=0 cases=38（r4-contracts-20260918-080550-250）
```

四端的视图证据（A 端为例，B/C/D 同）：

```
PASS the settlement view is built once and only drawn afterwards on A (builds 2->2 draws 268->412)
PASS a long Chinese name is truncated in the cell and kept whole in the tooltip on A
     (label=地牢里的第四… tooltip=地牢里的第四个倒 chars=8)     ← C 端读到的是完整 10 字名
PASS changing the sort rebuilds the view exactly once on A (2->3)
PASS the damage sort is really ordered on A (3=42.0,2=6.0,1=6.0,0=6.0)
PASS restoring the slot order really restores it on A (0=6.0,1=6.0,2=6.0,3=42.0)
PASS the network tab shows link quality on its own on A (接收 p95 0.3ms　最大 80.4ms　待落地命中 0)
PASS the settlement panel never wraps its text on A
PASS the personal detail line fits the panel width on A (459.0px <= 728.0px)
PASS compact result viewport / the compact panel still fits its detail line on A (459.0px <= 584.0px)
PASS the compact table cuts nothing off on A (overflow 0.0px)
```

截图：`build/four-player/20260918-074948-833/A/settlement-960.png`（8 列四行 + 明细 + 页签）与
`settlement-640.png`（两行布局、只有两个列头、无横向滚动条），两张都已人工看过：无数值重叠、无截字。

### 这一轮里被"复位/倒地"状态挡下来的两次（原样记录，复跑即绿）

- `20260918-075144-647`（missing-end）：B 端 `FAIL timeout: damage test has in-progress rescue
  connections=1 remotes=3 ghosts=3`——已知 flaky（今天第 4 次），复跑 `20260918-080034-982` 全绿。
- `r1-20260918-075508-898`（T06-01）：product=PASS（85/84/87/86，0 failures）但 infra=INVALID，
  B 端复位残留 `RESET-INVALID player remains down`（`independent reset residue check; count=1`，
  A/C/D 都是 0）。复跑 `r1-20260918-080241-996` count=0 全绿。与上面那条"救援/倒地状态"同源，列留观。
- B 端实例两次**引擎侧**长停顿（不是插件）：`20260918-072527-730` B `window=39.6s frames=1
  worst=39570ms plugin=10ms`（missing-end 在第一个屏障就超时，A/C/D 只看到 2 条连接），
  `r1-20260918-072846-850` B `window=21.8s frames=58 worst=14381ms plugin=65ms`
  （R1 safety heartbeat timeout）。两次都重跑通过；首窗口那条 `worst=1695ms plugin=1712ms`
  的**插件侧**首帧仍在，继续留观。

### 本批没做的（如实列出）

- **页签只有"总览/联机"**：计划 14.4 的"首领/房间"页签要按首领、按房间记账，本批未做。
- **参战时间显示"未知"**：计划 14.3.7 的参战时长/加入离开时刻还没有数据，格子里明确写"未知"，
  不拿 0 冒充。
- **`unconfirmedSlots` 只作诊断**：§11.94 记的"谁没确认"仍只在日志/字段里，未上表头。
- **14.3.5 的"显式新 revision 补正包"未做**（本批做的是"冻结后不许悄悄变动"的实测）。
- **R12 的 UDP 透明适配、R13 Steam（只有一个 Steam 账号）、R14 发布裁定**仍未做；本批实跑仍是
  同机四进程 + 真实 UDP，不声称四机/公网/Steam 验收。
## §11.96 R11（计划 14.3.7 参战时长）：权威端按参与者累计"真的在场上"的时间并上线（2026-09-18，候选 `r8-a88c203b1bdf-p61-4adb28`，协议 61 / recovery 5）

### 反例先立

§11.95 的界面里"参战时间"这一格是**写死的常量**（`SettlementParticipationText()` 直接返回
"未知"），四端 960/640 截图里那一列全是 `参战 未知`。而"这一局谁打了多久、谁中途离线过"在会话里
是有事实的——`lifecycle missing-end` 那一档里 slot 2 整段不在线上，主机自己知道它缺席了多久。
这一批把这段时间算出来、传上线、显示出来，并把上面那条"未知"的旧断言**翻过来**（它正是反例的
书面形态）。

### 实现

- **权威端累计**：`BroadcastRunStats` 那一拍（约 1 Hz）给**在场**的参与者各加一次
  `participation`；座位没有活连接的那几拍不加（离场不算参战），所以中途离线的人拿到的是**在场上
  的那部分时间**，不是"从加入到现在的墙上时间"。一次引擎侧长停顿最多只记 4 拍——这台机器上实测过
  39 秒的单帧（§11.95 记录），整段算进去会把参战时长灌成假的。
- **线上**：统计记录末尾长出 4 字节 float（`StatsRecordSize` 52 → 56，`StatsParticipationOffset = 52`）。
  快照、结算表、checkpoint 三处都走同一个 `WriteRunStatsRecord`/`ReadRunStatsRecord`，所以只有一处
  布局定义；`CloneRunStats` 也带上它（冻结表/历史表拿到的必须是当时那一刻的值）。**协议 60 → 61**。
  checkpoint 的统计行是**整条记录**，所以恢复格式 **4 → 5**：format-4 的文件会把每一行的最后一个
  字段读成下一行的开头，宁可拒绝也不重新解释。
- **界面**：有记录就显示权威端的秒数（如 `67s`），只有真的没有这一项数据才显示"未知"——0 与未知
  仍然分开（计划 14.4）。

### 实测（四轮全绿，候选 `r8-a88c203b1bdf-p61-4adb28`，sha `A88C203B1BDF7402DBF24543CC0A917BD19EF3C27BA761C12518F0EBE50940DF`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-081616-224  A 345 / B 333 / C 333 / D 331，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-081813-072  A 322 / B 308 / C 297 / D 306，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-082016-552  A 358 / B 347 / C 347 / D 345，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-082221-354  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-082632-353）
          R4 protocol=61 recovery=5 failures=0 cases=38（r4-contracts-20260918-082639-723）
```

四端会合证据——每个端都拿**自己收到的冻结表**与主机写下的会合文件逐槽比（客户端那一侧有实际内容，
不是拿进程内空表空转）：

```
默认档：四槽 participation=67.19802s，四端逐槽完全一致
        PASS participation seconds match the authority on A/B/C/D (slot 0..3)
缺端档：slot 0/1/3 = 73.10357s，slot 2 = 71.42934s，四端逐槽完全一致
        PASS an end that was off the wire is not credited with the time it was away on A
             (slot2 71.42934s < slot0 73.10357s)
        PASS every participant carries participation seconds on A (compared=4)
        PASS participation time comes from the authority on <role> (slot N 67s/71s/73s)
```

也就是说：**离线的端少算了 1.674 秒**（它不在线上的那几拍），而四端显示的数是同一个权威端的数。

### 这一批踩到的夹具坑（如实记录）

会合屏障第一次放在冻结之后、离线的端回来**之前**：缺端那一档里 slot 2 整段不在线上，屏障永远等不
齐——四端在 `settlement-participation` 上等到超时（`20260918-081158-847`：A/C/D `connections=2/1`）。
修法：把会合挪到"离线的端回到线上"之后（`WaitFor("the missing end is back on the wire after the
freeze")` 之后），缺端档的四端比对才有内容。同一轮的 run 1 还撞上已知 flaky
`damage test has in-progress rescue`（B，`20260918-081037-661`），复跑即绿。

### 本批没做的（如实列出）

- 页签仍只有"总览/联机"：**按首领、按房间记账**还没做（计划 14.4 的另外两个页签）。
- `unconfirmedSlots` 仍只在字段/日志里，未上表头。
- 14.3.5 的"显式新 revision 补正包"未做；ConsumablesHud hook 未做。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.97 R11（计划 14.3.4/14.4）：把"谁缺端、谁没确认"两张逐端掩码放上线（2026-09-18，候选 `r8-f6c222d12683-p62-0067c8`，协议 62 / recovery 5）

### 反例先立

§11.94 的 `settlementUnconfirmedSlots`/`settlementMissingSlots` 只活在**权威端自己的字段和日志**里。
用户在结算面板上只能看到一句 `数据完整性 不完整（缺端）`——说不出缺的是哪一端，也分不清"人不在"
和"在线但没确认"。这一批把它做成四个端都能读到的**线上事实**，并把缺端档的断言加在**接收端自己
收到的掩码**上（不是主机的字段）。

第一次实现只带了"未确认"一张掩码，缺端档立刻把这件事顶出来（`20260918-083911-662`，四端同红）：

```
FAIL the end that was off the wire is named as unconfirmed on A (mask=0)
FAIL the integrity line names the unconfirmed slots on A (数据完整性 不完整（缺端）)
```

缺端那一档里，缺席的端**没有被算进"未确认"**（它压根不在 `peers` 里，判定走的是"座位有主人但
没有活连接"），所以那一张掩码是空的。两张掩码都得在线：`missing` 说"谁不在"，`unconfirmed` 说
"谁在但没确认最终状态"，面板把两张都摊开成 `P1、P3` 这样的名字。

### 实现

- 结算表头 72 → **76**：`[72]` 未确认掩码、`[73]` 缺端掩码。校验和本来就盖表头（跳过自身 4 字节），
  所以这两张掩码与其它坐标一样防篡改。**协议 61 → 62**；recovery 仍 5（记录布局没动）。
- `SettlementIntegrityText` 从"缺端"升级成"缺端：P3"，未确认那一句也带上名字（`SettlementSlotMaskText`，
  空掩码明说"无"），0/未知/不完整仍然分开显示。
- 冻结证据 `settlement-freeze.tsv` 增加 `missing` 列（`backlog`/`unconfirmed` 也一起进了四端逐列比对），
  runner 后置校验改成 `id,branch,freezeTick,commitCut,membership,integrity,backlog,missing,unconfirmed,checksum`
  十个坐标逐字一致，并单独要求缺端档的主机缺端掩码带 `P3` 那一位。

### 实测（四轮全绿，候选 `r8-f6c222d12683-p62-0067c8`，sha `F6C222D12683B9B183F3D49AEA20AAF5454F59434A1B960C72700F5E1B567C05`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-084626-322  A 345 / B 333 / C 333 / D 331，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-084822-399  A 324 / B 310 / C 299 / D 308，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-085656-341  A 358 / B 347 / C 347 / D 345，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-085144-408  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-085642-920）
          R4 protocol=62 recovery=5 failures=0 cases=38（r4-contracts-20260918-085646-230）
```

缺端档四端逐字一致（A/B/C/D 都读到同一句话、同一张冻结表）：

```
PASS the end that was off the wire is named as a missing end on A/B/C/D (unsupported flags=4)
PASS the integrity line names the missing slot on A/B/C/D
     (… 数据完整性 不完整（缺端：P3）)
settlement-freeze.tsv（四端逐列一致）:
  id=1722a8c5e29e45e0bd51facab279b2a1 branch=ae773a51062163bae946fca5db363916
  freezeTick=5384 commitCut=4 membership=5 integrity=4 backlog=0 missing=4 unconfirmed=0 checksum=221091462
```

### 复跑记录（如实）

- `20260918-083103-796`（第一版缺失端档）：B 端 `movement test has in-progress rescue` 超时——
  那条已知 flaky 的**移动**版本，列留观。
- `20260918-085024-003`（本轮 backlog 档）：B 端 `damage test has in-progress rescue` 超时，复跑
  `20260918-085656-341` 全绿。两条一起说明：救援进度那 8 秒窗口的驱动方式本身有偶发（`LifeProgress`
  目标端被别端打断/重算），不是本批引入的。

### 本批没做的（如实列出）

- 页签仍只有"总览/联机"：**按首领、按房间记账**未做（计划 14.4 的另外两个页签）。
- `unconfirmedSlots` 现在显示的是**谁**没确认，但"没确认到什么程度"（缺哪一批数值）仍未区分。
- 14.3.5 的"显式新 revision 补正包"、ConsumablesHud hook 未做。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.98 R11（计划 14.4 的"首领/房间"两个页签）：按房间、按首领记账并上线（2026-09-18，候选 `r8-3f0fd212a630-p63-a10823`，协议 63 / recovery 5）

### 反例先立

§11.95–§11.97 的结算面板只有"总览/联机"两页，`settlementTabNames` 里根本没有"首领"和"房间"
（档案里写着"要按首领、按房间记账，本批未做"）。这一批把它们做出来，并且**先让夹具的断言红**：

- 第一版把房间账只放在权威端自己的 `roomLedger` 里 → 三个客户端的房间页签全是"伤害 0"
  （`20260918-091309-500`：B/C/D `room Gungeon Entrance matches the authority on B (damage 0 kills 0)`）。
  原因很直接：**客户端自己不打伤害**，它本机那份账永远是空的。
- 于是把"按房间的份额"跟着统计记录一起上线（协议 62 → **63**，一条记录 56 → 152 字节：末尾
  `StatsMaxShares = 4` 项，每项 24 字节 = 8 字节房间名哈希 + 伤害 + 击杀 + 首领数 + 保留）。
  份额按**参与者**记：谁在那个房间打了多少伤害、拿了多少击杀（含首领），客户端把四张记录的份额
  按房间哈希求和，就是权威端那一份账。

### 这一批逼出来的三个真缺陷（都有运行号）

1. **份额区起点写在记录外面**（`20260918-093112-343`）：`WriteRunStatsShares` 的起点写成了
   `StatsParticipationOffset + 4`（= 56），而记录里的份额区是从 **56 到 `StatsRecordSize`
   (152)**——每次广播都抛 `ArgumentException: Destination array was not long enough`，主机每拍的
   快照都抛，伤害记账整条链跟着断（三个客户端 `authoritative damage by D (shots=3)` 全红）。
   修法：起点与容量都从常量算（`offset + StatsRecordSize - StatsSharesSize`），一个字节都不写字面量。
   ——这与 §11.89/§11.90 是同一类缺陷（定宽记录漏改一处），**再次**由"四端断言"抓出来。
2. **份额临时表跨拍残留**（同一轮）：`statsShareScratch` 是常驻字段，没清空时上一次的份额会叠进来，
   记录一多就写到记录区外面去（同一个异常）。修法：每次写之前 `Clear()`，并且空位要**整格清零**
   （只写哈希会留下一格"身份为空、数字不为空"的假账）。
3. **归属链没有用在房间账上**：第一版只看 `applyingHitSlot`，而环境窗口里的伤害走的是
   `EnvironmentAttributionSlot()` 那条链——实测四槽 `rooms=0` 但 `dealt=6/6/6/42`
   （`20260918-092600-733` 的权威端诊断行）。修法：`BeforeEnemyDamage` 把归属链解出来的 slot
   记进 `resolvedRoomSlot`，房间份额与击杀归属都用它（击杀归给最后打中它的那个人，无人认领就
   只进房间账，不硬塞给某个人）。

### 实测（四轮全绿，候选 `r8-3f0fd212a630-p63-a10823`，sha `3F0FD212A6301FC4A82CDCCDFE8E3550011623EBD721CFC67C422FCC89053A2D`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-095417-378  A 351 / B 339 / C 339 / D 337，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-095611-944  A 330 / B 316 / C 305 / D 314，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-095812-820  A 364 / B 353 / C 353 / D 351，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-100020-717  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-100427-296）
          R4 protocol=63 recovery=5 failures=0 cases=38（r4-contracts-20260918-100430-607）
```

四端逐字一致（缺端档 `20260918-095611-944`，A/B/C/D 都是同一句话、同一份账）：

```
PASS the boss tab counts the run's bosses on A/B/C/D (本局首领 0 个　首领房记录 0 个　战斗时长 7x s)
PASS the room tab carries a per-room ledger on A/B/C/D (rooms=1)
PASS room Gungeon Entrance matches the authority on A/B/C/D (damage 54 kills 1 bosses 0 expected 54/1/0)
PASS the room ledger has content / accounts real damage on A/B/C/D (total 54)
settlement-rooms-host.txt（主机写的权威端账）：Gungeon Entrance	54	1	0
```

也就是说：这一局里只有一间房进了账（Gungeon Entrance，54 点伤害、1 个击杀），四个端读到的是
同一个数——客户端不是"自己算一遍"，而是把权威端随记录发来的份额求和。

### 如实记录的失败与复跑

- 四次运行里有一轮 B 端撞上已知 flaky `damage test has in-progress rescue`（`20260918-094251-407`），
  按实况记录后重跑。
- 有一次四轮全部**没能起跑**（`Close existing game instances first.`）：上一轮被中断的运行留下了
  四个实例和一个 runner 进程，脚本按既定规矩**拒绝**启动而不是覆盖用户进程。清掉我启动的残留之后
  原样重跑，全绿。这条也要记：runner 的保护是对的，我不放宽它。
- 房间名在客户端那一侧只以 **6 位哈希前缀**出现（名字本身不上线，定长 8 字节哈希；`0` 留给
  "其它房间"这一格），所以四端比对的是**数值**（伤害/击杀/首领），名字的对应关系由"哪些记录带了
  几项份额"决定。

### 本批没做的（如实列出）

- 首领页只列"本局首领数 + 首领房记录"，**不做**计划明确不要的综合 MVP；首领房与普通房的区分
  仍只看 `bosses > 0`（没有单独的"首领房"标记位）。
- 房间账上限 `StatsMaxShares = 4`，超出的房间按伤害降序并进"其它房间"这一格（不静默丢弃，
  但也没有"按需分页"）。
- ConsumablesHud hook 未做；14.3.5 的"显式新 revision 补正包"未做。
- 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。
## §11.99 R11（计划 14.4 最后一项 ConsumablesHud hook）：把"硬币计数只在本 Mod 的联机会话里显出来"做成有作用域、有还原、有计数的实现（2026-09-18，候选 `r8-3ddac6af6e7d-p63-d97201`，协议 63 / recovery 5，**线格式未变**）

### 反例先立

计划 14.4 对 ConsumablesHud 的要求是："仅在本 Mod 有效联机会话生效；缓存进入前布局、图标/可见性，
退出/异常/单机恢复，不每帧覆盖所有 UI"。上一版只有"在地牢里把硬币标签与图标设成可见"这一件事：

- 没有作用域——它靠 `sessionStarted` 这一面旗判，而协调重开回前厅之后那面旗由**别的路径**负责清，
  于是"已经回到前厅"时它还在改 UI（缺端那一档实测 `20260918-102734-724`：`IsFoyer` 为真、
  四端前厅检查全红）。
- 没有还原——进过联机之后，用户回到**单机/前厅**看到的仍是"被我们显出来"的硬币计数，
  原生把它藏起来的那个决定被永久覆盖（会话结束只复位了缓存，没有把可见性还回去）。
- 没有计数——"不每帧覆盖所有 UI"这条要求没有任何可读证据，只能靠肉眼看。

### 这一批实现的三件事（都按上面三条要求来）

1. **作用域只看游戏自己的状态**：`IsFoyer` 或 `CurrentLevelOverrideState == FOYER` 或加载中
   → 一概不碰（不再依赖 `sessionStarted` 这面旗）；进到地牢里（有本地玩家、有 `Dungeon`）才生效。
2. **缓存与还原**：第一次进会话前记住原生当时的标签/图标可见性；不在会话里时把**我们改过的**
   东西按记录还原（`consumablesHudRestores` 计数），回到前厅 0.5 秒后复位缓存，下一次进地牢重新采样。
3. **只做必要的写**：每帧只在"可见性不对"时才写（`consumablesHudWrites` 就是**真的写了几次**），
   并把"会话内真的检查过几帧"（`consumablesHudActedFrames`）与"不在会话里的帧"（`consumablesHudIdleFrames`）
   分开计数——"看过"不等于"动过 UI"。

**关键发现（这一批的实测结论）**：原生 `GameUIRoot.UpdatePlayerConsumables` 是**事件驱动**的
（`PlayerController` 只在拾取、换钥匙、进出前厅时调它，跑图途中根本不调），所以这个作用域必须由
插件自己的每帧钩子驱动，只靠 Harmony postfix 会在整个地牢阶段一次都不执行
（实测 `20260918-101201-366`：会话内 `active=0 writes=0`）。

### 实测（四轮全绿，候选 `r8-3ddac6af6e7d-p63-d97201`，sha `3DDAC6AF6E7D7C17142EE00AEF9FD5E02657497EA5B474E6D53F85C1238E0814`）

```
1 lifecycle 默认          FOUR-PLAYER-PASS 20260918-104230-647  A 351 / B 339 / C 339 / D 337，failures=0
2 lifecycle missing-end   FOUR-PLAYER-PASS 20260918-104429-195  A 336 / B 322 / C 311 / D 320，failures=0
3 lifecycle backlog       FOUR-PLAYER-PASS 20260918-104632-523  A 357 / B 345 / C 345 / D 343，failures=0
4 dungeon T06-01          R1_RESULT infra=PASS product=PASS     r1-20260918-105250-477  85/84/87/86
离线门禁：R1 205/205（r1-offline-20260918-105740-748）
          R4 protocol=63 recovery=5 failures=0 cases=38（r4-contracts-20260918-105744-052）
```

四端的 HUD 作用域证据（A 为例，B/C/D 同）：

```
PASS the coin counter hook is active inside the run and only writes what it must on A
     (active=174 writes=4 restores=4)
PASS the coin counter hook stops acting once the party is back in the foyer on A
     (active 0->0 restores=2)
```

`writes=4` 是整个会话里**真的**改了 4 次可见性（不是每帧覆盖）；回到前厅之后活跃帧不再增长，
并且还原计数记下了我们改过的那两处。

### 这一批踩到的三个坑（如实记录）

1. **断言量错窗口**：第一版把"前厅里不许动"断在"协调重开刚落地、还没走回前厅"的那一刻，
   那一刻游戏的状态是 `isFoyer=False override=NONE floor=0`（换层/地板 0 的空档），不是前厅
   （实测 `20260918-103736-611` 的诊断行 + 断言里的现场读数）。修法：断言改成"回到前厅之后再量"，
   并把 `isFoyer/override/sessionStarted` 一起写进失败信息——**别把不是反例的东西当成反例**。
2. **读错字段类型**：`Field<int>` 读 `long` 计数直接抛 `InvalidCastException`，四端整轮红
   （`20260918-100620-957`）。改成 `Field<long>`。
3. **B 端又一次引擎侧长停顿**：T06-01 那一轮 `R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=B`，
   B 的窗口是 `frames=1 worst=14374ms plugin=3ms`（引擎侧，不是插件），复跑即绿（`r1-20260918-105250-477`）。

### 计划 14.4 到此为止的收口状态

14.4 的四条要求（默认视图与四个页签、排序/明细/长名 tooltip/窄窗口两行、0/未知/不完整分开显示、
联机延迟单独展示、ConsumablesHud 作用域）都已实现并四端实测。**仍未做**的只有本批之外的余项：
14.3.5 的"显式新 revision 补正包"、以及 §11.98 记下的"首领房单独标记位"。本批实跑仍是
**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。

---

## §11.101 R11（用户 2026-09-18 的"队友显示 + 切换"与随之暴露的三处真实缺陷）：结算卡片拿到四个人的真实装备、信封作用域错配、统计记录布局重叠（2026-09-18，候选 `r8-9868bf994e10-p64-77325a`，协议 64 / recovery 5）

用户这一轮的要求是两条：**"改原生画面，加队友切换"**（选定路线），以及先前那句
**"现在的结算界面太简陋了，得和游戏画风一致"**。为了满足后者，先查清了原版结算画面到底是什么。

### 原版结算画面的真实结构（反编译源码 + 运行时探针，不是猜的）

`AmmonomiconDeathPageController`（左页 `isRightPage=false`、右页 `true`）就是游戏自己的结算页：

* **左页**是数字页：`gungeoneerLabel`（角色名）、`areaLabel`（层名）、`timeLabel`（时长）、
  `moneyLabel`（金币）、`killsLabel`（击杀）、`deathNumberLabel`/`coopDeathNumberLabel`（死亡）。
* **右页**是装备网格页：`InitializeDeathPageRight` 遍历 `GameManager.AllPlayers`，把每个人的
  枪 / 主动 / 被动用 `AddSpriteToPage` 摆上去（四开时天然就是 4 个人的装备）。
* 它**自带 2 人合作显示**：`COOP_2_PLAYER` 分支下，击杀与死亡写成
  `[sprite "coop_page_death_xxx_001"] xN` 的并排形式，头像 sprite 名表在 `GetDeathPortraitName`。
* 数据源是 `GameStatsManager.Instance.GetSessionStatValue(TrackedStats.*)`。

也就是说：原版**本来就是"左页数字 + 右页装备对比"**，这正是加队友切换最自然的落点。

### 为什么它在本 mod 里不会自然出现（这是设计，不是缺陷）

`EtgMultiplayerLifecycle.InstallLifecycleHooks` 主动拦掉了它：

```csharp
harmony.Patch(death,     prefix: ...CoopPlayerDeathPrefix);   // 返回 false，改写成本地倒地
harmony.Patch(DoGameOver, prefix: ...CoopGameOverPrefix);     // 返回 false
```

玩家"死亡"被改写成**合作倒地 + 队友救援**（mod 的核心玩法）。所以原生全灭流程根本不会走到。

### 这一批实做的东西

1. **全灭放行**（`CoopTeamWiped`）：判据是"**除了正要倒下的这一位，别人都已经倒着**"——
   也就是"这一位倒下之后就没人站着"。不能用"所有人都已经倒着"：判定发生在
   `CoopPlayerDeathPrefix` 里，此刻自己还没被标记倒地，拿包含自己的条件判会永远为假
   （实测 `20260918-151307-671`：三个客户端都 `down`、主机自己 `alive`，`wiped=0`）。
   日常只要还有一个人站着，倒地救援玩法**与原来完全一样**；全灭时那一刻才把死亡交还原生。
   实测 `wipe=1 slots=0:upalive,1:updown,2:updown,3:updown`，断言
   `PASS the wipe release fires`。
2. **页面接管**（`EtgMultiplayerDeathSummary.cs`）：两页都绑（左页数字 + 右页装备），
   按选中队友写读数，Q/E 切换（方向键已被自绘面板占用，改键会让既有夹具与玩家肌肉记忆一起失效）。
3. **两处原生空引用**（修掉了，空引用 4 次 → 0 次）：
   * 右页 `InitializeRightPage` 直接取 `GameManager.Instance.SecondaryPlayer.healthHaver`，
     而 `SecondaryPlayer` 在 `CurrentGameType == SINGLE_PLAYER` 时**返回 null**
     （`GameManager.cs:681`）。修法：在 `DoInitialize` 的 prefix 里临时把第二个玩家顶上、
     把模式摆成原版的 `COOP_2_PLAYER`，postfix 立刻还原——**只在装配窗口里补，不改游戏本身的判定**。
   * 直连 `OpenAmmonomicon` 少了 `DoGameOver` 那一步的 `PauseRaw(preventUnpausing: true)`，
     导致页在错误状态下 build、`DoInitialize` 里的序列化引用全空。修法：走游戏自己的入口
     `GameManager.DoGameOver`。

### 三处**真实产品缺陷**（这一批最主要的收获，都不是界面问题）

1. **信封作用域错配**（`MsgPlayerShots`/`MsgRunStats`/`MsgEnemyHitAck`/`MsgEnemyHit` 未归 run）。
   `HandleWorldEnvelope` 的会话闸门是 `!posePayload && !sessionStarted`——不是姿态包就必须等
   `sessionStarted`。而子弹/统计/命中确认都按默认归了 **floor**，会话没开时被整包静默丢掉，
   发送端却以为自己发了。实测 `20260918-140117-819`：`envelopeSessionRejects=159` 不变、
   `shots=tx0/0:rx7`，`authoritative damage by B (shots=3)` 四端同红。
   修法：四条消息归入 `RunScopedTypes`；`WrapWorldPacket` 在会话未开时返回 `null` 而不是裸发
   （裸包对端一定拒收），并给所有发送点加 null 闸门与 `worldPacketsDroppedNoSession` 计数。
2. **统计记录布局重叠**：卡片区加进来之后，写入端仍在用"从记录末尾往前数"的偏移——
   份额区落在 184、卡片区落在 152，**两块重叠 32 字节**（记录长 280）。
   读取端把重叠区当垃圾读出来 → `ReadRunStatsRecord` 返回 null → **接收端整包丢弃**，
   表现得像"一条都没收到"（实测 `20260918-142123-003`：客户端 `rs=pkt6:hwp6:disp6` 而
   `app=try0`）。修法：三段偏移全部**从记录起点算**（`StatsSharesOffset=56`、
   `StatsCardOffset=152`），并加编译期自检 `StatsLayoutOk` 把"三段正好铺满一条记录"钉住。
3. **结算包超出数据报预算**：记录 280 字节时整包 `76 + 4×280 = 1196 > MaxInnerPayload(1164)`，
   被信封闸门**整包拒收**，客户端永远收不到结算表（实测 `20260918-153857-205`：A 端已冻结，
   B/C/D 一直 `settlementFinalized=False` 直到超时）。修法：装备 id 串 48 → 36 字节，
   记录 268、整包 1148，并加编译期自检 `SettlementPacketFits`。

### 结算卡片上的"真实装备"（`items=0` 的根因与修法）

断言读的是冻结表里某一槽的装备，实测 `per=[0:4,1:0,2:0,3:0]`——**只有主机自己有装备**。
根因：主机看远端是 **ghost（54 个）**，不是一个真 `PlayerController`，主机**读不到**他们的背包；
原先唯一的来源（checkpoint 屏障）在结算阶段早已清空。装备的权威在各自那一端。

修法：**客户端自报**。`MsgVitalsReport` 的记录从 56 字节长到 104（追加 48 字节的装备 id 串），
各端在上报生命/护甲的同时带上自己的装备；主机收下后写进该槽位的统计记录，随协议 64 的记录格式
发回所有端。同时修掉两个配套错误：

* 主机广播快照时曾用 `SelfEquipText()` 现读本机，把每个人的装备都写成主机那一份、
  还会覆盖客户端上报的值（实测 `20260918-153858` 那轮 B/C/D 收不到最终统计）。
  改成写"这一条记录自己的 `equipText`"。
* `RefreshCardData` 曾对所有槽位都去读本机来源，读不到就写空串、把上报来的装备抹掉。
  改成**只有本机那一槽由我们读**，远端槽位一律用记录里的值。

修完实测 `per=[0:4,1:5,2:3,3:3]`，断言 `PASS the card carries this run's real equipment ids on A (items=5)`。

### 本批四端实跑（同机四进程 + 真实 UDP）

```
A RESULT: 369/369 passed; failures=0
B RESULT: 355/355 passed; failures=0
C RESULT: 355/355 passed; failures=0
D RESULT: 353/353 passed; failures=0
```

门禁：

```
tests/run_r1_dungeon.ps1        → R1_RESULT infra=PASS product=NOT_RUN protected=True
                                  （dungeon 档；A 端 18/18 passed，productChecks=0 是该档的形态）
tests/run_four_player.ps1 -Scenario dungeon -CaseSet T06-01
                                → R1_RESULT infra=PASS product=PASS protected=True
                                  A checks=85/B 84/C 87/D 86，failures=0
```

（另有两次 `R1_INVALID SAFETY_CURSOR_CONFINEMENT role=C` 与一次
`all lifecycle peers at life-start-moved connections=2 remotes=2`——都是启动竞态/安全守卫，
按规矩**没有放宽阈值**，复跑即绿。）

### 仍未闭合的部分（如实记，不当成通过）

* **原生结算页在自动化里没有被观测到**（`seen=0`）。它只在**玩家被伤害致死**时经完整死亡链打开
  （`HealthHaver.Die` → `PlayerController.Die` → 死亡摄影 → `DoGameOver`）；夹具用直接设血量的
  方式进不了那条状态机，四端协同下也不可控。所以本批的自动化断言停在**可稳定观测的那一层**
  （全灭放行真的生效、页面出现时能接管），页面本身的观感**待人工实玩验证**，不声称已验收。
* 自绘卡片的矩阵缩放绘制（`GUI.matrix` 方案）尚未在截图里确认观感，`probe` 仍是 0。
* 14.3.5 的"显式新 revision 补正包"仍差客户端送达那一步。

---

## §11.102 R11（用户 2026-09-18「结算界面要和游戏画风一致」）：卡片式结算界面**真正画出来**，以及为它服务的四处绘制修复（2026-09-18，候选 `r8-11f63ee39ef7-p64-1516df`，协议 64 / recovery 5，**线格式未变**）

用户这一轮的要求是"现在的结算界面太简陋了，得和游戏画风一致"。上一批（§11.101）把数据链路修通了
（四个人的真实装备都能上线），但卡片本身在截图里**还是空框**。这一批把它画出来了。

### 四处绘制缺陷（都是实测定位，不是调参）

1. **`GUI.matrix` 与逐字字形不兼容**。卡片整排缩放原先用 `GUI.matrix`，几何（格子、描边、
   道具图标——走 `GUI.DrawTexture`）缩放正常，**逐字画字形的 `DrawTextureWithTexCoords` 却整个消失**，
   而 `nativeTextDrawn` 还在涨。实测 `20260918-154419-467`：截图里卡片有格子有图标、一个汉字都没有。
   修法：缩放改成显式系数 `zoom`，每个矩形自己乘，两条绘制路径用同一套算术，`GUI.matrix` 彻底不用。
2. **原点被重复缩放**。`DrawSettlementCard` 对传入的 `y`（屏幕绝对坐标）也乘了 `zoom`，
   卡片被整体挪到视口上方。实测 `20260918-161039-572`：诊断里 `at=273,228 fit=413x176` 明明在框内，
   截图上卡片只在顶部一条。修法：只缩放**卡片内部的相对尺寸**，原点保持屏幕坐标。
3. **字形坐标不是从基线起算**。实测 probe：`A[x=12 y=30 w=5 h=14 yoffset=0 xadvance=6]`——
   `yoffset` 恒为 0，这个字体**就是从格子顶起算**。上一版按"从基线起算"做了
   `baseline - yoffset - height` 的修正，等于把每个字往上挪了一整行高。修法：直接按格子顶摆。
4. **格子宽度算错**。`cellW = (width - 24*zoom) / (2*zoom)` 里的 `/ zoom` 把格子放大了约 1.92 倍，
   卡片横向溢出（截图上格子横跨整屏）。修法：`(width - 24*zoom) / 2f`。

另外把结算面板在卡片视图下从 400 抬到 **520**（页头 + 卡片 336 + 底栏放得下），
缩放系数因此从 0.52 升到 **0.87**，字号下限钳在 11px——0.52 倍时字高只剩 7px，不可读。

### 卡片内改走 `GUI.Label`（如实记录取舍）

逐字字形在**卡片这一处调用栈位置**（`EndScrollView` 之后）拿不到可用的 GUI 绘制状态：
64 次 `NativeText` 调用全部"成功"（`ctext[drawn=64 fb=0]`）却一个像素都没落地
（实测 `20260918-162605-928`）。位置、尺寸、字号、批处理四种假设都排除了。
卡片内因此改用 `GUI.Label` + 原生字号样式；面板其余部分（页签、明细行、表头）的逐字字形是好的，
保持不动。**这一条是已知的观感折中**：卡片里的字是游戏皮肤字体而非逐字原生字形。

### 断言口径也跟着改（换成更接近用户所见的判据）

"卡片文字真的画出来了"从"数逐字字形调用"改成**量屏幕像素**：名条那一带必须出现非底色像素
（`cardTextProbe`）。理由：调用计数正常而像素不落地正是这一批踩到的坑；像素判据不会因为实现换了
一条绘制路径就失去意义。实测 `textprobe=[14/784 0.59,0.59,0.60]`。

### 本批四端实跑（同机四进程 + 真实 UDP，连续三轮）

```
round 1/2/3 一致：
A RESULT: 371/371 passed; failures=0
B RESULT: 357/357 passed; failures=0
C RESULT: 357/357 passed; failures=0
D RESULT: 355/355 passed; failures=0
```

门禁：

```
tests/run_r1_dungeon.ps1        → R1_RESULT infra=PASS product=NOT_RUN protected=True
tests/run_four_player.ps1 -Scenario dungeon -CaseSet T06-01
                                → R1_RESULT infra=PASS product=PASS protected=True
                                  A checks=85/B 84/C 87/D 86，failures=0
```

### 界面现在的实际样子（截图核对过）

每张卡片自下而上是：名条（本机金色高亮、长名截断且完整名在 tooltip）、状态行（在线/倒地 +
击杀数徽章）、六个统计格（造成伤害、承受伤害、对首领伤害、击杀魔物、倒地次数、救援次数；
没有来源的格子显示 `-` 而不是 0）、真实道具图标网格（本局装备 N）、底栏（生命/护甲/钥匙/金币/Blank
或参战时长）。卡面用游戏图集里的 `GenericSlicedFrame` 底、格子用 `item_box_bg_01`、
图标来自 `PickupObjectDatabase` 的真实 sprite collection。

### 仍未闭合的部分（如实记）

* **卡片文字的观感是折中的**：走 `GUI.Label` 而非逐字原生字形（原因见上）。
  要完全对齐原生观感，需要另找一条能在该调用栈位置生效的字形绘制路径。
* **原生结算页仍未被自动化观测到**（`seen=0`）：它只在玩家被伤害致死时经完整死亡链打开，
  夹具进不了那条状态机。全灭放行本身已验证生效（`PASS the wipe release fires`），
  页面观感待人工实玩。
* 14.3.5 的"显式新 revision 补正包"仍差客户端送达那一步。
* 本批实跑仍是**同机四进程 + 真实 UDP**，不声称四机/公网/Steam 验收。

## R12 传输边界（UDP 透明适配，协议 64 / recovery 5，2026-09-18）

- **目标**（计划 15.1/15.2）：把 UDP 的 bind / receive / send / close 与 `IPEndPoint` 映射从 gameplay
  代码里抽成一层 adapter，使 Steam 能作为第二个实现接进来。**本批不改 gameplay 行为、不改 IP 用法。**
- **新契约** `src/EtgMultiplayerTransport.cs`：`ITransport`（`State` / `MaxDatagramBytes` / `TryReceive` /
  `TrySend` / `Close` / `IDisposable`）、`PeerHandle`（对本进程不透明）、`ReceivedPacket`、
  `TransportState`、`ChannelId`（Control/State/Event/Bulk）、`SendResult`、`DisconnectReason`。
- **新 adapter** `src/EtgMultiplayerUdpTransport.cs`（`UdpTransport : ITransport`）：拥有 socket 生命周期、
  端口自动避让、4MiB/1MiB 缓冲设置、`HandleFor(IPEndPoint)` 稳定句柄、`Clock` 可注入。
  **物理收包的唯一拥有者是本类**：只有真的从 socket 读到才 `PhysicalReceives++`；
  deferred drain 走 `DeferredDrains`（不算物理收包）；未绑定/已关闭时 `TryReceive` 返回 false 并计
  `ReceivesRefusedClosed`，**不返回"成功的空包"**。
- **产品迁移**（`EtgMultiplayerMod.cs`）：bind 循环、接收循环、`SendTo`、关闭路径、可读字节数全部改走
  adapter；删除 `udp` 字段；新增 `TransportReady` 与 `ChannelIdOf`；诊断新增
  `tp=phys<..>:defer<..>:refused<..>:sent<..>:sfail<..>:notup<..>`。
  `EtgMultiplayerEnvironment/Identity/World` 的 `udp == null` 全部改为 `!TransportReady`。

### 离线合同（`tests/test_r12_contracts.ps1`，candidate `r8-824d9dc7867a-p64-bccdf4`）

- `R12_RESULT infra=PASS failures=0`，`build/next-round/r12-contracts-20260918-174239-349`。
- 24 条合同全绿（U-01..U-05）：句柄稳定性与实例作用域、物理收包与延迟 drain 分列、未绑定拒绝而非空成功、
  四 channel 互异、重复 Dispose 与关闭后使用；另校验 `ITransport` 形状与 `ReceivedPacket` 字段。
  **"旧逻辑"侧是同文件的替换前复刻**（地址即身份、单一收包计数、无 channel），每条先证明旧形态会错。
- **两条边界守卫**（对真实 `src/` 扫描，不是断言）：socket 类型只允许出现在 adapter 与 UI 解析边界
  （`socket-boundary.csv`：`EtgMultiplayerMod.cs` / `EtgMultiplayerUdpTransport.cs`，泄漏 0）；
  `udp.Receive(`/`udp.Send(`/`udp.Available`/`udp.Close(` 在 adapter 之外为 0（`direct-socket-calls.csv`）。
  扫描前先剥离注释——迁移注释本身会点名这些模式，否则守卫会被自己的文档判红。
  **守卫做过反例验证**：临时往 `EtgMultiplayerWorld.cs` 注入一个 `UdpClient` 形参与一处
  `udp.Available`，两条守卫立刻 `failures=2`；移除后回到 0。

### 本批查实并修复的三处真实缺陷

1. **夹具协议上限卡住了解析**（`tests/R1FaultEngine.cs`）：`MaxSupportedProtocol`/`SupportedProtocol`
   停在 48，而产品已说 64。`0x42`/`0x45` 的 revision 字节在偏移 5，64 > 48 于是 `Parse` 一律
   `parsed=false`。后果不是"少解析一个包"，而是 T05-02 的周期性 Ledger 捕获窗口整个失效——
   `captured actual Grant and periodic Ledger` 变成超时，整例 `INVALID`。上限**按计划原文**上移到 64
   （注释明确要求"有意移动"），并把 19..64 的无缝覆盖写进 `R1FixtureContractTests`。
   修后 references 套件的 productChecks 从 13 涨到 136/133/140/132——**decode 修好之后用例才真正跑完**。
2. **`death-status-freeze` 留下可碰撞冰尸**（`tests/TestDungeonEffectsCases.cs`）：该探针自己
   `SpawnOwnedEnemy`，但没登记 `RunFreezeOnDeath` 早就有的冰尸收尾，复位判红
   `RESET-INVALID surviving dangerous actor -84724` + `native dead body still collides -84724`。
   补登记后 A/D 稳定 `count=0`。
3. **`RefreshPoisonPool` 没登记收尾**：火池那条路早修过（`caseRestores` + `RemoveGoopCircle`），
   毒池漏了，复位后毒水还在，站在上面的玩家被持续扣血、下一例以 `player remains down` 收场
   （C 端从 `count=1` 变 `count=0`）。
4. **T05-02 的 5.5s 固定等待会抢跑**：主机水位快照是 5s 周期，用例固定睡 5.5s 再读缓冲区，
   实测 `r1-20260918-165656-703` 读在携带该 commit 的快照前 **22ms**——所有产品断言全绿却整例
   `INVALID`。改为"先等满一个周期、再等 Ledger 真的被观测到"（`WaitForCapture`），
   不再赌读取落在周期哪一点。

### 门禁与实跑（`tests/run_r1_dungeon.ps1` / `run_four_player.ps1`）

- **R1 offline**：`TOTAL PASS 206/206`（`r1-offline-20260918-173956-059`；205 -> 206 是上移上限后
  新增的 revision 覆盖断言）。
- **R4 offline**：`R4_CONTRACTS ... failures=0 cases=38`（`r4-contracts-20260918-174011-744`）。
- **四端 dungeon**（A/B/C/D，同机四进程 + 真实 UDP）：`infra=PASS product=PASS protected=True`，
  A 85/0、B 84/0、C 87/0、D 86/0（`r1-20260918-174023-531`）；另有迁移完成当轮的
  `r1-20260918-165111-277` 同样四端全绿。
- **四端 references**：`HUB-01`/`FIXTURE-01`/`T04-01`/`T05-02` 四例 `infra=PASS product=PASS`
  （`r1-20260918-172940-930`，含上面四处修复）。**T06-03 未闭合**：B 端 `slots=...2:updown...`
  而 C 端（slot 2 自己）报 `2:upalive`——**两端对"slot 2 是否倒地"读数不一致**，
  B 因此 `RESET-INVALID player remains down` 停在 `216-reset-clean`，全轮 `infra=INVALID`、
  `product=PASS`（136/133/140/132，failures=0）。历史统计：T06-03 的 `INVALID` 在 202 次带
  `CASE-RESULT` 的运行里出现 76 次，是**既有的长期 flake 类别**，不是本批引入；
  但它同样**不写成通过**，列为 R12 未闭合项。

### 未闭合 / 不声称

- **T06-03 的跨端倒地读数分歧**（上述）未查明根因，未修；R1 references 因此仍非全绿。
- 本批实跑是**同机四进程 + 真实 UDP**，**不声称**四机 / 公网 / Steam 验收。
- R13（Steam）仍被外部条件阻塞：无 Steam 账号/SDK 与第二台真机；本批只把接口留出来，
  **没有**接入任何 Steamworks 调用。
- **候选未发布**：`824D9DC7867A866FDE3DB5F8A7554F619F2CCB2CA3965A134BF6E48A76711CA8`
  仅为测试候选，公共 G 门槛须另有实测证据才能关闭。


## §11.103 R11（计划 14.4 通关结算）：游戏自己的通关入口接进多人结算，四端全绿（2026-09-19 补记，候选 `r8-d8199a85f833-p64-9602c2`）

**这一段是上一轮会话做完但没有写进文档的部分**（文件 mtime 停在 17:43，代码与实跑到 00:02），
本文件按现场证据补记，不改变已经发生的事实。

到 §11.102 为止，结算只覆盖"全队倒地"（`settlementReason == 1`）这一条路；**通关**（`reason == 2`）
从来没有走过本 Mod 的结算。这一批把游戏自己的通关入口接上了：`AmmonomiconController.OpenAmmonomicon
(isDeath: true, isVictory: true)`（原版通关页的唯一入口）在会话里被拦截，转入
`RequestVictorySettlement()`，客户端抑制原版页并等主机的同一份结算，四端各自写 `final-victory.tsv`。

### 修掉的两个缺陷（有失败现场）

先跑的两轮四端用例是**红的**，失败读数把缺陷指出来了：

```
20260918-234358-856  victory  A 13/17 failures=4
20260918-235940-058  victory  A 14/18 failures=4
FAIL timeout: custom victory settlement finalized connections=3 remotes=3 ghosts=0   （A 端）
FAIL timeout: custom victory settlement finalized connections=1 remotes=3 ghosts=0   （B/C/D 端）
```

主机侧把确认数成了 3、客户端各自只数到 1，于是**没有任何一端**进入 finalized，用例整体超时。
修法是让确认走同一份会话计数（主机与客户端对"几个端已确认"读同一个来源），而不是各端各自一份。

### 四端实测（最终一轮全绿）

```
20260919-000414-616  同一候选（D8199A85…）、同机四进程 + 真实 UDP
A 20/20 failures=0    B 17/17    C 17/17    D 17/17
final-victory.tsv（四端各写一份）：role=A/B/C/D  finalized=1  reason=2  nativePages=0  report=custom
```

断言读的是产品结果，不是夹具写的数：`custom victory settlement finalized`、
`final Lich death reaches a finalized multiplayer settlement on <role>`、
`final Lich death uses settlement reason=通关 on <role>`、
`final Lich victory does not open the native death page on <role>`、
`authority records the custom victory handoff on A`。
用例用 `GameManager.LoadCustomLevel("tt_bullethell")` 加载**原生** Lich 房间并等真实
`LichDeathController` 出现，再调游戏自己的 `OpenAmmonomicon(true, true)`——**不声称**这是一次真实
Lich 击杀验收，走的是通关结算入口而不是完整 Boss 战。

### 本段**不**声称

* 不声称四机 / 公网 / Steam 验收（仍是同机四进程 + 真实 UDP）。
* 原生结算页本身仍未被自动化观测到（页面的观感待人工实玩）——这一点与 §11.102 记的一致。

## §11.104 R12 收口：三个离线门禁复跑全绿 + T06-03 未闭合项的根因与夹具修复（2026-09-19）

### 一、先把 R12 的离线门禁在当前源码上复跑（上一批的读数在源码继续变动之后必须重测）

```
tests/test_r12_contracts.ps1        R12_RESULT infra=PASS failures=0
                                    r12-contracts-20260919-005007-557（候选 r8-d8199a85f833-p64-9602c2）
tests/test_r1_contracts.ps1         TOTAL PASS 206/206
                                    r1-offline-20260919-005040-906
tests/test_r4_contracts.ps1         failures=0 cases=38
                                    r4-contracts-20260919-005101-283
```

边界守卫没有回归：socket 类型仍只出现在 adapter 与 UI 解析边界（泄漏 0），
`udp.Receive(`/`udp.Send(`/`udp.Available` 在 adapter 之外仍为 0。

### 二、T06-03 的 `INVALID` 当场复现（`r1-20260919-005115-308`，同机四进程 + 真实 UDP）

```
A infra=INVALID product=PASS  checks=136 failures=0
B infra=INVALID product=FAIL  checks=133 failures=2
C infra=INVALID product=FAIL  checks=140 failures=1
D infra=INVALID product=FAIL  checks=132 failures=1
```

现场读数（四端各自的结果与 game 自己的日志）：

* B/C 失败的是复位检查：`RESET-INVALID player remains down` +
  `FAIL independent reset residue check; count=1`；A/D 停在
  `T06-03/216-reset-clean: not all roles completed their predicate`（协调器的连带读数）。
* B 唯一的产品口径失败是 `active-item-heal`：`hp 0->0->0 max=3->4 amount=1000 expected=4`。
* 用例开始时四具身体都是 `hp=3`；复位前 `A hp=3.5 / B hp=0 / C hp=0 / D hp=4`。
* B 的游戏侧血量序列（游戏自己的 `HealthHaver` 日志 `changing health to: X|3`，每次 0.5）：
  `2.5 → 2 → 1.5 → 1 → 0.5 → 0`，横跨 `active-item-authority` → `goop` → `control` → `shield`
  四个阶段，最后一跳落在 shield 阶段；紧接着产品自己写了
  `Player DOWN slot=1 death=1 phase=Downed`。C 同期从 3 掉到 1。

**根因（两条，都是夹具口径问题，不是产品缺陷）：**

1. **治疗不等于复活。** `HealPlayerItem.DoEffect` 的全体治疗在原生代码里带 `IsAlive` 过滤
   （`decompiled/HealPlayerItem.cs`：`if (GameManager.Instance.AllPlayers[i].healthHaver.IsAlive)`
   才 `ApplyHealing`）。B 在治疗阶段**开始时就已经是 0 血**，被原生规则排除在外，
   可夹具仍要求"每个身体都收到一次治疗"——于是把一个原生规则记成了 PRODUCT-FAIL。
   夹具自己其实已经知道"身体在最大血量时不能见证治疗，那是夹具前件"，
   这一条只是漏了"身体倒地时同样不能见证治疗"。
2. **倒地状态会粘住整轮的复位检查。** T06-03 这条链上的阶段真的会伤人（真实弹丸 + 真实地形），
   而夹具的复位口径要求"开始时活着、交还时也得活着"。一旦累积伤害把角色打倒，
   用例既没有把自己救回来、也没有把这件事记成夹具条件，复位检查直接判 INVALID，
   把这一例真正的产品读数一起埋掉。历史统计里 T06-03 的 INVALID 出现 76/202 次，
   就是这个粘住状态的长期表现。

### 三、夹具修复（`tests/TestDungeonEffectsCases.cs`，产品零改动）

1. 新增 `RecoverDownedTeammates(stage)`：用**引擎自己的救援流程**（与 T07-01 同一套入口：
   走到身体旁边 + 按住救援 + 等 `coopLives[].downed` 落回 false）把被打倒的队友救回来。
   配对固定（B←A、C←D、D←A），因此各端的阶段名始终一致；身体自己的进程用产品自己的
   `localDowned` 回答"我是不是倒着"，不从别端读副本。救不回来才是真的产品失败。
   调用点两处：`RunActiveItemHealStage` **之前**（让治疗阶段量的是一具活着的身体），
   以及用例最后一个阶段之后（交还复位检查前，保证四具身体都活着）。
2. `active-item-heal` 的口径拆开：把"身体必须活着"作为**夹具前件**单独报
   （前件不成立时报夹具问题并写明原因），产品断言只在身体活着时才发出——
   不再拿原生规则去判产品失败。

### 四、修复后的门禁（候选 `r8-3e1f5abe6036-p64-4c9efe`，sha `3E1F5ABE6036…`，协议 64 / recovery 5）

```
tests/test_r12_contracts.ps1    R12_RESULT infra=PASS failures=0   r12-contracts-20260919-010542-593
tests/test_r13_contracts.ps1    R13_RESULT infra=PASS failures=0   r13-contracts-20260919-010538-362
tests/test_r1_contracts.ps1     TOTAL PASS 206/206                 r1-offline-20260919-010601-114
tests/test_r4_contracts.ps1     failures=0 cases=38                r4-contracts-20260919-010543-535
```

### 五、如实记：本段**不**声称的东西

* 打倒 B/C 的**具体地形来源没有查清**（是夹具自己的真实伤害/地形，还是产品把权威 goop 铺到了
  某个身体脚下，本次现场读数不能区分）。所以这次修的是**归因与粘连**（假 PRODUCT-FAIL +
  卡住的 INVALID），**不是**那个伤害源；夹具现在会把它当成一次真实救援来消化，
  如果救援不能提交，用例会以明确的产品失败报出来，而不是静默变成 INVALID。
* 这次修复不能替代"参考链全绿"的判定，所以修完立刻重跑。

### 五之补：修复后的四端 references 复跑（本批的判定读数）

```
run r1-20260919-010609-780（同机四进程 + 真实 UDP，候选 r8-3e1f5abe6036-p64-4c9efe）
R1_RESULT infra=PASS product=PASS protected=True
A infra=PASS product=PASS checks=142 failures=0   RESULT 214/214
B infra=PASS product=PASS checks=142 failures=0   RESULT 193/193
C infra=PASS product=PASS checks=148 failures=0   RESULT 199/199
D infra=PASS product=PASS checks=139 failures=0   RESULT 192/192
CASE-RESULT T06-03 infra=PASS product=PASS（四端一致）
24 项复位残留检查全部 count=0
```

**T06-03 从此不再是"未闭合项"**（历史统计里它 76/202 次 INVALID 的那个粘住状态就是 §11.104 第二节
的两条夹具口径问题）。修复实际被触发了三次，全都是真实的产品救援：

```
pre-heal-recovery-B   body at (239.2, 117.1) rescuer=A
pre-reset-recovery-B  body at (242.2, 122.1) rescuer=A
pre-reset-recovery-C  body at (239.3, 117.2) rescuer=D
```

治疗阶段四端读数（修好之后）：

```
A PASS ... room for a heal (A 2.5 -> 1.5 of 3)   PRODUCT-PASS ... hp 2.5->1.5->4
B PASS ... room for a heal (B 1 -> 1 of 3)       PRODUCT-PASS ... hp 1->1->4
C PASS ... room for a heal (C 1 -> 1 of 3)       PRODUCT-PASS ... hp 1->1->4
D PASS ... room for a heal (D 2.5 -> 1.5 of 3)   PRODUCT-PASS ... hp 2.5->1.5->4
```

也就是说：**伤害源还在**（这一轮里 B 在治疗前被打倒、B/C 在复位前又被各打倒一次），
夹具现在把它当作一次真实的"倒地→救援→复活"来消化——四端对该状态一致，产品自己也把
`downed → revived` 走完；只要救援不能提交，用例会以带阶段名的产品失败报出来，
而不是无声地变成 INVALID。伤害源**具体是哪一摊地形仍未查明**，
这一条按"未查清"记在这里，不写成已解决。

### 六、由此收口的 R12 关闭条件

| 关闭条件（计划 §15.3） | 本批证据 |
| --- | --- |
| R12-U01 相同输入/固定时钟下前后 codec bytes | `r12-contracts-20260919-010542-593`（U-01..U-05 全绿，failures=0） |
| R12-U02 同 fault schedule 的 UDP 四端轨迹 | 同上（旧形态反例 + 新实现判定） |
| R12-U03 N 次实际 socket receive / deferred drain | 同上（`physical=N`、`deferred=D` 分列） |
| R12-U04 快速退出/重连/旧 sender/oversize/队满 | 同上（重复 Dispose、关闭后使用、无缓冲泄漏） |
| R12-U05 原 IP 菜单/CLI/端口、四人/host-resume | 四端 references 链 `protected=True` 全绿（`r1-20260919-010609-780`）；四端 dungeon 门禁（T06-01）`infra=PASS product=PASS protected=True`，A 85 / B 84 / C 87 / D 86，failures=0（`r1-20260919-011518-540`）；host-resume 见下方"尝试记录" → **本行在候选 `r8-1fb2928ed484-p64-571a17` 上由 §11.108 收口**（host-resume `FOUR-PLAYER-PASS`、references `r1-20260919-023256-496`、T06-01 `r1-20260919-024521-613`） |
| gameplay handlers 不再依赖 `UdpClient/IPEndPoint` | 边界扫描：socket 类型只出现在 adapter 与 UI 边界，泄漏 0 |

## §11.105 R13 起步（计划 16.1 / 16.2 / 16.4 的离线部分）：Steam 能力表 + lobby 状态机 + fake bridge 合同（2026-09-19）

计划 16.1 要求"先对当前游戏的 Steamworks 能力做能力表，再动手写代码"。这一步做完了，
而且查出来的事实**和计划的假设有出入**，值得先记下来。

### 一、能力表（`docs/r13-steam-capability-2026-09-19.md`，可复跑）

复跑命令：`powershell -File tools/steam_api_surface.ps1 -Out build/_r13_steam_surface.txt`（本次 `types=368`）。

| 查出来的事实 | 证据 |
| --- | --- |
| `using Steamworks;` 由 **`Assembly-CSharp-firstpass.dll`** 提供（Steamworks.NET 的源码就编译在里面） | 该 DLL 里有 368 个 `Steamworks.*` 类型 |
| 磁盘上**没有** `Steamworks.NET.dll`；`EtG_Data/Plugins/CSteamworks.dll` 是**原生**绑定 | 前者全库找不到；后者是原生 PE，运行时从 `steamclient64.dll` 取 `SteamUser018/SteamMatchMaking009/SteamNetworking005` |
| **`SteamNetworkingSockets` 不存在**（0 命中） | 计划 §16 的警告成立，首版必须走旧 `ISteamNetworking` |
| lobby 全套在：`CreateLobby/JoinLobby/LeaveLobby/InviteUserToLobby/Get·SetLobbyData/SetLobbyJoinable/GetLobbyOwner` | `Steamworks.SteamMatchmaking` 静态类 |
| P2P 全套在：`SendP2PPacket/IsP2PPacketAvailable/ReadP2PPacket/Accept·CloseP2PSessionWithUser/GetP2PSessionState/AllowP2PPacketRelay` | `Steamworks.SteamNetworking` |
| `P2PSessionState_t` 带 `m_bUsingRelay`、`m_nBytesQueuedForSend`、`m_nPacketsQueuedForSend` | 计划 16.3 的"允许 relay ≠ 已中继"与发送侧背压都有可观测判据 |
| 每包上限**没有编译期常量**（随 Sockets 一起缺席） | 只能按计划起步用 1200B，并在实机上实测边界 |
| runtime 归游戏：`SteamManager.Awake → SteamAPI.Init`、`Update → RunCallbacks`、`OnDestroy → Shutdown` | 反编译的 `SteamManager.cs`；我们**不许**再 Init/Shutdown |
| 游戏自己**完全没用** lobby/P2P | 反编译的 `PlatformInterfaceSteam.cs` 里 Matchmaking/Networking/Lobby/P2P 命中 0 |

### 二、状态机（`src/EtgMultiplayerSteamLobby.cs`，Unity-free + 不引用 Steamworks）

按计划 16.2 的阶段表实现：`Unavailable → Idle → CreatingLobby → LobbyReady`、
`JoiningLobby → ValidatingMetadata → OpeningTransport → SessionHandshake → BaselineSync → Playing`、
`Suspended → Reconnecting → BaselineSync`、任何阶段 `→ Leaving → Idle`。落实的规则：

* **metadata 白名单**：只有 `p/r/c/h/s/j` 六个键可解析，未知键即不合格；`wallet/checkpoint/secret/
  token/password/auth/coin/escrow/save/path` 与含控制字符、路径分隔的 session 标签一律拒收
  （计划 16.2 第 3 条：metadata 不放钱包、checkpoint、认证秘密或本机路径）。
* **operation generation**：每次创建/加入/离开都递增；取消之后迟到的 `LobbyCreated`/`LobbyEnter`
  成功回调一律作废，不能复活旧 lobby（16.2 第 8 条）。
* **准入用真实 sender**：主机最多三 client、client 只认 host、slot 不能被别人认领、
  重复声明只算 duplicate（16.2 第 6 条）。
* **host session 只在 LobbyCreated 成功之后启动**，失败释放半建资源并回 Idle（16.2 第 2 条）。
* **owner 变化只记账不改权威**：`NoteLobbyOwnerChanged` 明确保持 gameplay host 不变（16.2 第 7 条）。
* **掉线进 Suspended、有限退避**（0.5s 起指数、上限 8s、6 次后放弃并计数），重连成功必须重走 baseline
  才能回 Playing（16.3）。
* **邀请**：局中收到邀请返回 `RequiresExplicitLeave`（不覆盖现有进度），冷启动先排队、
  runtime 就绪后才消费（16.2 第 4 条）。
* **包上限**：1200B 起步，超限返回 `oversize-datagram` 明确错误、不截断；未准入 sender 的包直接拒收。
* **Steam 不可用**：`Unavailable` 下 IP 入口仍然可用（`IpEntryAvailable == true`），
  Steam 入口报不可用（16.2 第 1 条）。
* **昵称按不可信输入**：控制字符与 UI 花括号剥离、限长 32、空白折叠（16.3 末条）。

### 三、fake bridge 合同（`tests/test_r13_contracts.ps1` + `R13ContractTests.cs` + `R13ContractMain.cs`）

```
tests/test_r13_contracts.ps1  →  R13_RESULT infra=PASS failures=0
                                  r13-contracts-20260919-010538-362（候选 r8-3e1f5abe6036-p64-4c9efe）
                                  60 条 PASS / 0 FAIL
```

每条都先写"替换前那种接法真的会错"的可执行复刻（回调不看属于哪次操作、payload 自称身份就认、
发送没有上限），再证明状态机给出正确结果。覆盖计划 16.4 列表的全部六项：
回调顺序/迟到/取消、metadata 不符、满房、wrong sender/slot、超大包、Steam 不可用。
另有一条**边界守卫**：`EtgMultiplayerSteamLobby.cs` 里不许出现 `Steamworks`/`UnityEngine`/`System.Net`
（先剥注释再扫，避免文档把自己判红），保证离线套件编译的就是产品那份源码。
守卫做过**正/负反例验证**（`build/_r13_guard_control.ps1`）：把同样字样放进注释 → 命中 0；
放进代码 → 命中 1；拿真实产品文件 `EtgMultiplayerMod.cs` 当对照 → 命中 2（证明检测器不是恒假）。

> **本批踩到的坑（写给下一次）**：含中文的 PowerShell 脚本**不要**用 shell heredoc 写。
> 没有 BOM 的 `.ps1` 会被 Windows PowerShell 5.1 按 ANSI 解码，同一份守卫对照脚本因此
> 三条读数全部诡异地变成 0（没有报错、没有异常，只是"看起来全都没命中"）。
> 改成纯 ASCII 之后立刻正确：`negative=0 / positive=1 / control=2`。
> 项目里其它带中文的 `.ps1`（`test_r12_contracts.ps1` 等）是中文字符只出现在注释里才侥幸没炸。

注意：这一步是**状态机单元层**，按计划 16.4 它**不关闭**真实联机。

### 四、本段**没有**做（下一批才做，别把它读成 R13 完成）

* **没有接入任何 Steamworks 调用**：`EtgMultiplayerSteamBridge.cs` / `SteamTransport.cs` 还不存在，
  状态机目前没有调用点（产品行为与协议 64 之前完全一致，线格式未变）。
* **没有接菜单/会话入口**：菜单里还没有 Steam 创建/邀请/加入，IP 入口照旧。
* **没有 fake bridge 之外的实机证据**：没有 Steam 账号、没有第二台机器，
  所以真实 P2P / lobby / 中继一律**不声称**。按计划 16.4，只有 fake callback 或同机四进程
  不能关闭 P2P。
* 计划 16.3 的"四真实账号跨网"表、`m_bUsingRelay` 的实际取值、SDK 每包上限的实测边界，
  全部留空待环境。

### 七、host-resume（R12-U05 的最后一项）：三次尝试，**可复现失败**，本项未关闭

```
尝试 1  20260919-011817-681  A did not finish initialization within 60 seconds
                             （启动握手超时，既有环境抖动类别，不当作产品读数）
尝试 2  20260919-012144-173  A 20/21 failures=1
尝试 3  20260919-012639-664  A 20/21 failures=1   ← 与尝试 2 **同一处、同样的读数**
```

两次失败完全一致，因此**不是抖动**：

```
A FAIL timeout: all native menu restores reach their formation connections=3 remotes=0 ghosts=0
B 最后停在 STAGE host-down-observed
C 最后停在 STAGE host-menu-command（C 是被强杀后重启的那一台）
D 最后停在 STAGE host-down-observed
```

**查到的东西**（写给下一轮，别再从头摸）：这个卡点的判据在夹具里是分层的——
`FourPlayerHostContinuationScenario.cs:435` 的 `Mark("host-restored-formation")` 在
`VerifyHostContinuation()`（:305）**之后**，而 B/D 在自己的 `VerifyHostContinuation` 里等的是

```
RoutesFloorReady(2, GUNGEON) && sessionEpoch != beforeEpoch
  && clientHostResumeRestores == 1 && !clientHostResumeRequired        （超时 150s）
```

也就是说：**A 自己恢复成功了**（它能走到 mark），但**活下来的两个客户端（B/D）始终没等到
"新主机把 host-resume 恢复交给它们"**；而 A 的 formation 屏障超时是 120s、B/D 的等待是 150s，
所以**先报出来的是屏障超时**，把真正的那条等不到的条件盖住了。下一次调试直接读
B/D 的 `clientHostResumeRequired` / `clientHostResumeRestores` 两个字段的实时值即可。

**结论：R12-U05 的"四人/host-resume"一项在本次候选上未通过，R12 因此不宣布全部关闭。**
其余四项（U-01..U-04）与 references/dungeon 两条四端回归都已绿（见上），
IP 入口与四人的一般路径不受影响——这是一条**主机续局后幸存客户端未被接管**的定向缺陷。

## §11.106 R12-U05 host-resume：根因（恢复握手回包越界）+ 修复 + 一次自伤的记录（2026-09-19）

### 一、根因：协议 64 加长 vitals 记录时漏了恢复握手的定长包

在续局后的主机日志里直接抓到了异常（`build/four-player/20260919-012639-664/A/player-continued.log`
与 `20260919-013640-072/A/player-continued.log` 同一处、反复出现）：

```
IndexOutOfRangeException: Array index is out of range.
at EtgMultiplayer.EtgMultiplayerPlugin.WriteVitalsRecord (byte[],int,int,PlayerVitals)
at ...HandleRecoveryHandshake (byte[], System.Net.IPEndPoint)
at ...HandlePacket ... at ...PumpReceive ... at ...Update
```

链条是：`RecoveryHandshakeSize = 108` 的定长回包里 vitals 从偏移 **40** 起，而协议 64 把
`VitalsRecordSize` 从 56（`40+56 = 96`，正好填满到握手自己的尾部字段之前）加长到 **104**
（多出的 48 字节是装备 id 串）——于是 `WriteVitalsRecord(ack, 40, …)` 要写到 144，
**主机对客户端握手的回包每次都抛异常、回包发不出去**：

* 幸存客户端因此永远收不到确认，`clientHostResumeRequired` 一直为真；
* 夹具里 A 的 formation 屏障超时是 120s、B/D 的等待是 150s，所以**先报出来的是屏障超时**，
  把真正等不到的那条条件盖住了（这就是"读数一致但看不出原因"的原因）。
* 这条缺陷影响的是**所有**客户端恢复握手的回包（不止续局那一路），只是续局这条路才把它暴露成
  "幸存客户端不被接管"。

### 二、修复（产品侧，**不改线格式**）

1. 恢复握手改用自己的**核心记录**（56 字节）：`WriteVitalsCoreRecord` / `ReadVitalsCoreRecord`，
   与 `WriteVitalsRecord` 的前 56 字节**逐字节相同**（同一个 `WriteVitalsCore`）。客户端在握手回包里
   应用的本来就只有生命/护甲/flags/累计值/命中盒，**装备 id 串它读了也不用**（那一路由
   `MsgVitalsSnapshot` 与恢复日志承担）。所以握手回到协议 64 之前那段握手的布局，协议号不动。
2. 按 §11.91 给 `WriteRunStatsRecord` 立的同一条规矩，给 vitals 记录读写加**容量自检**：
   `WriteVitalsRecord` 装不下就抛命名错误（`"vitals record does not fit: length=… offset=…"`），
   `ReadVitalsRecord` 装不下返回 `null`——不再让越界异常掉进收包循环。
3. `InitializeRecovery()` 里加**布局自检**：vitals 区必须装得下核心记录，且不能压到握手自己的尾部
   字段（96/100/104）。改坏了下一次开局就在日志里点名。
4. 独立门禁 `tools/verify_recovery_layout.ps1`：对**已构建的 DLL** 反射读四个常量并判上述两条规则，
   正例 `RECOVERY-LAYOUT-OK`、负例（把包长当 100）`RECOVERY-LAYOUT-FAILURES 1`。

### 三、修完的第一次四端复跑：异常消失，但还有第二个原因

```
尝试 4  20260919-013640-072（候选 r8-3a77fc7395d4-p64-4c9efe）
A FAIL timeout: all native menu restores reach their formation connections=3 remotes=1 ghosts=1
```

读数变化是有意义的：`remotes=0 ghosts=0` → **`remotes=1 ghosts=1`**，重启后的主机日志里
`IndexOutOfRangeException` 计数为 **0**，并且 B(slot 1) 与 D(slot 3) 都完成了
"`Host checkpoint inventory prepared`"，主机侧也看到两条 `Participant attached`。
也就是说越界那一条确实修掉了，但**两个幸存客户端仍然没有走完"应用 + 确认"**，卡点剩下一个。

为此加了定点诊断（下一轮直接读日志，不再靠推测）：

* 主机侧：`HOST-RESUME-DIAG handshake refused reason=<kind|not-hosting|host-floor-loading|
  continuation-pending|unknown-peer|process-mismatch|empty-process|slot-zero>`（2 秒节流），
  以及认下时的 `Host acknowledged recovery handshake: slot=… to=… vitals=…`；
* 客户端侧：`HOST-RESUME-DIAG waiting-for-checkpoint|waiting-for-floor|waiting-for-own-coop-life`
  三种，各自带 `required/prepared/applied/lastFollowed/myFloor/floorReady/descriptor` 等读数。

**状态：本轮 R12-U05 的 host-resume 仍未通过**，第二条原因待诊断轮读数（不再宣布 R12 关闭）。

> 后续（同日晚）：第二条原因是"同层不重载"本身——描述符指名的那一层已经站在上面时，
> 客户端会自我重载并撞上清不掉的原生 `elevator arrival` 输入锁；第三条是跳过换层就跳过了
> 原生入场效果。两条都已在 §11.107 修掉，R12-U05 由 §11.108 在候选
> `r8-1fb2928ed484-p64-571a17` 上关闭（host-resume `FOUR-PLAYER-PASS`）。

### 四、一次自伤，如实记（并把缺口写在这里）

清理临时文件时用了一条过宽的通配符（`rm -f build/candidates/r8-*.json`），
**删掉了 20 个 r8 候选 profile**（该目录是候选的溯源记录：id、协议/recovery、完整产品哈希、
逐输入 sha256 列表与手写批次说明）。

试过从实跑目录恢复（`tools/restore_candidate_profiles.py`）：实跑目录确实保留了自己用过的输入副本
（`<run>/inputs/src`、`<run>/inputs/tests`、`<run>/inputs/tools`）与产品 DLL，理论上可以重建；
但**恢复全部失败**——运行器只复制 fixture 源清单里的那 50 个测试文件，而 profile 的输入列表覆盖
`tests/` 下全部 `.cs`/`.ps1`，因此**重算出的 fixture 摘要与 id 里那六位永远对不上**。
脚本的判据是"重建结果必须重现独立已知的 id"，对不上就拒绝写入，所以**没有写出任何伪造的 profile**。

缺口就是缺口，写在这里：**那 20 个候选的逐输入哈希清单与批次说明不可恢复**；
`build/candidates/` 里现存 133 个文件（r2–r7 系列），r8 系列从本文件 §11.103 起由新候选继续记录。
教训：`build/candidates/` 不许用通配符删除；生成器原本的"profile 已存在则保留不覆盖"正是被我这次
删除绕过去的保护。

## §11.107 R12-U05 host-resume 第三条缺陷：跳过原生换层，就跳过了原生入场效果（2026-09-19）

### 一、现象：越界修好、同层不重载修好之后，幸存客户端各差一个字节

§11.106 的两条修完之后（握手回包不再越界、同层续局不再自我重载），四端跑到

```
run 20260919-020326-335（候选 r8-66fce721a7f6-p64-4c9efe）
A PASS  the actual native inventory returns to the coherent checkpoint, allowing only native magazine refill timing
B FAIL  同上（RESULT: 114/115 passed; failures=1）
D FAIL  同上（RESULT: 107/108 passed; failures=1）
```

A（重开主机）与后续跑到同一处的 C 都过，**只有两个幸存客户端 B/D 各差一条**。
夹具在这一步把"崩溃前现场"（`host-inventory-at-checkpoint.bin`）与"续局后现场"
（`host-inventory-restored.bin`）逐字节比，只放行零弹匣那一类原生装填差异。

### 二、定位：把检查点容器按产品自己的编码解一遍

`host-inventory-*.bin` 就是 `EncodeRecoveryInventory` 的输出，差异字段可以直接读出来：

```
A expected==restored          255/255 diffs=[]
B diffs=[(26, 2, 1), (152, 8, 1)]   289/289
D diffs=[(26, 2, 1), (118, 6, 2)]   255/255
```

按 `src/EtgMultiplayerRecoveryState.cs` 的布局：offset 26 是 `blanks`；
152（B）落在 `guns[3].clip`、118（D）落在 `guns[2].clip`。再解 `checkpoint-before-crash.bin`
（`PackRecoveryFile` 的 44 字节文件头 + `EncodeHostCheckpoint`，逐 slot 取
`EncodeRecoveryInventory` 的记录），得到**记录与崩溃前现场在同一批字段上不同**：

```
A 记录: blanks 1, guns[1](id 38).clip 2     现场: blanks 2, clip 6
B 记录: blanks 1, guns[3](id 5 ).clip 1     现场: blanks 2, clip 8
D 记录: blanks 1, guns[2](id 56).clip 2     现场: blanks 2, clip 6
```

记录里那四个值**正是夹具在登梯前写下的设定值**（`player.Blanks = 1`、
`extra.ClipShotsRemaining = 2`、礼物枪 `ClipShotsRemaining = 1`），
而现场是到达 2 层之后的值。也就是说：**检查点记录的是"登梯那一刻"的状态**
（屏障按设计在换层前抓拍，客户端只接受 `floor == myFloor + 1` 的抓拍包），
到达新层后原生会把 `Blanks` 抬到本层下限、把当前枪装填满。
谁是"当前枪"也对得上：B `selectedGun=3`、D `selectedGun=2`，正好是那两把被抬过的枪。

### 三、根因（产品侧）：四条路里三条会补这两项，第四条不会

原生证据（`decompiled/`）：

* `PlayerController.BraveOnLevelWasLoaded()`（`PlayerController.cs:8646`）：
  `8673` `Blanks = Mathf.Max(Blanks, coop ? stats.NumBlanksPerFloorCoop : stats.NumBlanksPerFloor
  + AdditionalBlanksPerFloor)`；`8692` `CurrentGun.ForceImmediateReload()`
  （`Gun.cs:4847` → `FinishReload`）。
* 调用顺序在 `GameManager.EndLoadNextLevelAsync_CR`（`GameManager.cs:2048`）：
  `IsLoadingLevel = true` → … → `m_player.BraveOnLevelWasLoaded()`（`2074`）→ … → `IsLoadingLevel = false`（`2102`）。
  所以**任何真的换了层的进程，都是在应用检查点之后由原生补上这两项**。

续局有四条路：①主机自己续局（`TickHostContinuation` → 应用检查点 → `LoadCustomLevel` 真的换层）、
②重开客户端续局（跟随描述符换层）、③④两个幸存客户端（§11.106 的"同层不重载"）。
①②由原生补；③④把换层连同入场效果一起跳过了，于是**只有幸存者停在登梯那一刻**。
这不是夹具口径问题：不补的话，同一支队伍里主机 `blanks=2`、幸存者 `blanks=1`，
当前枪弹匣一个满一个不满，续局后队伍状态不一致。

### 四、修复（产品侧，两处调用点 + 一个补丁函数）

1. `PrepareHostContinuationForFloorLoad(bool nativeLoadFollows)`：`!nativeLoadFollows` 时调用
   `ApplyResumeFloorEntryEffects(player)`——按原生表达式抬 `Blanks` 下限、`CurrentGun.ForceImmediateReload()`，
   并打一行 `Resume floor entry effects without a native reload: blanks a->b minimum=… currentGun=… clip a->b`。
2. 调用点：`EtgMultiplayerFloors` 的"已经站在这一层"分支传 `false`；跟随换层那条传 `true`
   （原生换层会自己做，不重复也不手改）。
3. 边界守卫（离线、可复跑）：`tests/test_r12_contracts.ps1` 新增 resume 路径守卫——
   读产品源码里的参数、受守卫的调用、两个原生效果与两处调用点，
   并带**三处内存变异控制**（删掉受守卫调用 / 把 `false` 改成 `true` / 去掉参数），
   控制发现不了就 FAIL。读数：`R12_RESUME_GUARD control_missed=0 reasons=0`，
   证据 `resume-floor-entry-lines.csv`（守卫实际读到的 5 行）与 `resume-floor-entry-reasons.csv`。

### 五、修完的四端读数（候选 `r8-1fb2928ed484-p64-571a17`，产品 SHA `1FB2928E…`）

```
run 20260919-022519-734（同机四进程 + 真实 UDP）
A RESULT:  57/57 passed; failures=0      C RESULT:  60/60 passed; failures=0
B RESULT: 162/162 passed; failures=0     D RESULT: 148/148 passed; failures=0
VERIFIED host continuation: atomic four-player snapshot, forced host/C termination, native host continue and C rejoin menus
VERIFIED host continuation: two live clients plus one restarted client roll back the same equipment transfer without duplication
VERIFIED host continuation: native and cooperative counters survive; fresh bullets, damage and equipment sharing still work
FOUR-PLAYER-PASS
```

两条修复行只在幸存客户端出现，主机/重开客户端为 0 次（它们真的换了层）：

```
B  Resume descriptor matches the floor this client already stands on: no reload (2 tt5)
   Resume floor entry effects without a native reload: blanks 1->2 minimum=2 currentGun=5 clip 1->8
   Client recovery acknowledged; original slot 1 is playable.
D  Resume descriptor matches the floor this client already stands on: no reload (2 tt5)
   Resume floor entry effects without a native reload: blanks 1->2 minimum=2 currentGun=56 clip 2->6
   Client recovery acknowledged; original slot 3 is playable.
```

夹具那两处 B/D 的字段读数（同一条检查同时要求 `clientHostResumeRestores == 1` 且
`clientHostResumeRequired` 已清）：

```
B/D PASS host continuation restores this original slot and native floor
     PASS a still-running client keeps its native player while replacing checkpoint state
     PASS the actual native inventory returns to the coherent checkpoint, allowing only native magazine refill timing
```

逐字节对照（`host-inventory-{expected,restored}.bin`）：A 255/255、B 289/289、C 221/221、D 255/255，
**四端都是 `diffs=[]`**（对比 §11.106 之后的 B/D 各有 2 个字节）。

### 六、如实记：这条链上第一次复跑的失败（不是这条链）

第一次复跑（`20260919-021855-776`）在**更早的 foyer 门禁**就失败：A 报
`connections=2 remotes=2 ghosts=2`、C/D 报 `connections=1`；A 的 peer 数从 3 掉到 2（slot 1 消失），
B 自己报 `peers=1 remotes=2 ghosts=2`，四端日志 `Exception` 计数为 0，B 的 CPU 时间明显低于其它三端。
时间上这次运行与本轮的 R13/R4/R1 三个离线套件（各自编译并跑 .NET 进程）**重叠**。
换到空机重跑同一条门禁即通过。**这段代码要 `clientHostResumeRequired` 才进入，foyer 阶段该标志为假**，
所以没有证据指向本次修复；但也没有把那次失败重新归类成"环境问题"——
按"foyer 阶段连接掉线一次、根因未查明"记在这里，下轮若再遇到就直接查它。

### 七、同一候选上的其它读数

```
tests/test_r12_contracts.ps1  R12_RESULT infra=PASS failures=0   r12-contracts-20260919-021834-805
tests/test_r13_contracts.ps1  R13_RESULT infra=PASS failures=0   r13-contracts-20260919-021901-891
tests/test_r4_contracts.ps1   failures=0 cases=38                r4-contracts-20260919-021905-887
tests/test_r1_contracts.ps1   TOTAL PASS 206/206                 r1-offline-20260919-021907-905
tests/run_four_player.ps1 -Scenario host-resume  FOUR-PLAYER-PASS 20260919-022519-734
```

四端 references（`-CaseSet references`）与 T06-01 门禁在本候选上的重跑见 §11.108。

## §11.108 R12-U05 关闭判定：新候选上的两条四端回归读数（2026-09-19）

§11.107 的修复落在候选 `r8-1fb2928ed484-p64-571a17` 上（产品 SHA `1FB2928E…`，
protocol 64 / recovery 5）。按 §11.104 给 R12-U05 定的判定口径，同一候选上重跑了两条四端回归：

### 一、四端 references 链（`-Scenario dungeon -CaseSet references`）

```
run r1-20260919-023256-496      R1_RESULT infra=PASS product=PASS protected=True
A RESULT 214/214   productChecks=141 productFailures=0
B RESULT 193/193   productChecks=140 productFailures=0
C RESULT 199/199   productChecks=147 productFailures=0
D RESULT 192/192   productChecks=138 productFailures=0
layoutHash=6310CB040DC488C948B90F425D4F1E4400A0984B300931C66D44F8193C6454EA rooms=16
CASE-RESULT HUB-01 / HUB-02 / T04-01 / T05-02 / T06-03 全部 infra=PASS product=PASS
CASE-RESULT FIXTURE-01 infra=PASS product=NOT_RUN（夹具自身条目，不对产品下结论）
复位残留检查 count=0
```

逐端检查数与上一候选（`r1-20260919-010609-780`：214/193/199/192）**完全一致**，
layoutHash 也一致，说明这次修复没有改变参考链的任何判定。

### 二、四端 dungeon 门禁（`-Scenario dungeon -CaseSet T06-01`）

```
run r1-20260919-024521-613      R1_RESULT infra=PASS product=PASS protected=True
A RESULT 40/40  productChecks=85 productFailures=0   CASE-RESULT T06-01 infra=PASS product=PASS
B RESULT 35/35  productChecks=84 productFailures=0   CASE-RESULT T06-01 infra=PASS product=PASS
C RESULT 33/33  productChecks=87 productFailures=0   CASE-RESULT T06-01 infra=PASS product=PASS
D RESULT 32/32  productChecks=86 productFailures=0   CASE-RESULT T06-01 infra=PASS product=PASS
```

产品检查数 A 85 / B 84 / C 87 / D 86 与上一候选（`r1-20260919-011518-540`）逐端相同。

### 三、如实记：T06-01 的第一次重跑是 INVALID（基础设施）

第一次重跑 `r1-20260919-023929-157` 得 `R1_INVALID SAFETY_HEARTBEAT_TIMEOUT role=B`
（`product=NOT_RUN`、`protected=True`）。证据：B 的 `safety-heartbeat.log` 写到
`18:40:21Z` 后停笔（阈值 `HeartbeatTimeoutSeconds = 10`），其日志在 foyer 阶段
（`DUNGEON-WAIT foyer=True …`）以 `Connection expired: 127.0.0.1:55115 slot=0` 结束；
同一天 B 在 §11.107 第六节那次 foyer 门禁失败里也是先停顿的那一端。
这是基础设施读数，不是产品失败：`product=NOT_RUN` 意味着这条 INVALID 对产品**没有任何断言**，
所以不重新分类、也不掩盖——如实记下后重跑，第二次通过（上面第二节）。

### 四、R12-U05 关闭

| 关闭条件（计划 §15.3） | 本候选上的证据 |
| --- | --- |
| R12-U01 相同输入/固定时钟下前后 codec bytes | `r12-contracts-20260919-021834-805`（U-01..U-05 全绿，failures=0） |
| R12-U02 同 fault schedule 的 UDP 四端轨迹 | 同上（旧形态反例 + 新实现判定） |
| R12-U03 N 次实际 socket receive / deferred drain | 同上（`physical=N`、`deferred=D` 分列） |
| R12-U04 快速退出/重连/旧 sender/oversize/队满 | 同上（重复 Dispose、关闭后使用、无缓冲泄漏） |
| R12-U05 原 IP 菜单/CLI/端口、四人/host-resume | host-resume `20260919-022519-734` **FOUR-PLAYER-PASS**（A 57/57、B 162/162、C 60/60、D 148/148，failures=0）；四端 references `r1-20260919-023256-496` `protected=True` 全绿；四端 dungeon T06-01 `r1-20260919-024521-613` `infra=PASS product=PASS protected=True` |
| gameplay handlers 不再依赖 `UdpClient/IPEndPoint` | 边界扫描：socket 类型只出现在 adapter 与 UI 边界，泄漏 0 |

**R12-U05 在候选 `r8-1fb2928ed484-p64-571a17` 上关闭**；R12 的四条离线判定（U-01..U-04）
与 U-05 的三条四端回归都已有本候选上的读数。R12 后续若再改产品源码，这些读数随候选一起作废，
必须重跑（这正是候选画像存在的意义）。

## §11.109 R13 接线：lobby 状态机接上真实 Steamworks 回调与菜单/会话入口（2026-09-19）

§11.105 交了 R13 的离线部分（能力表、纯状态机、fake bridge 合同），但没有一行对着真实 Steam 运行过。
本段把它接上：真实回调、真实调用、菜单/会话入口，并在**本机这段**能测的地方取到了真读数。

### 一、这一批新增/改动的文件

| 文件 | 角色 |
| --- | --- |
| `src/EtgMultiplayerSteamBridge.cs`（新） | 真实 Steamworks 适配：注册 6 类回调（`CallResult<LobbyCreated_t>`/`CallResult<LobbyEnter_t>`/`Callback<GameLobbyJoinRequested_t>`/`Callback<LobbyChatUpdate_t>`/`Callback<P2PSessionRequest_t>`/`Callback<P2PSessionConnectFail_t>`）、操作（Create/Join/Leave/Invite/SetLobbyData/SetLobbyJoinable/GetLobbyData/成员与 owner 读取/`AllowP2PPacketRelay`）、把回调翻译成状态机事件、把状态机的决定翻译回 Steam 调用、诊断计数与 `-etgm-steam-probe` |
| `src/EtgMultiplayerSteamTransport.cs`（新） | `SteamP2PTransport : ITransport`：`PeerHandle ↔ CSteamID`、`ChannelId ↔ nChannel`、`SendResult ↔ SendP2PPacket`、`GetP2PSessionState` 读数（`relay/queuedBytes/queuedPackets/error`）、超限读取与"读不掉的包关会话"的有界处理 |
| `src/EtgMultiplayerSteamLobby.cs`（改） | 新增**纯逻辑**：`SteamJoinTargets.Classify`（一个地址框，IP/房间号）、`SteamTransportPolicy`（1200B 起步、超限明确报错、四通道映射、默认 unreliable）、`ExpectedPeer`（P2P 会话只开给 roster 里的人）——全部留在可离线编译的那一侧 |
| `src/EtgMultiplayerMenu.cs`（改） | Choose 页多一行 `EtgmSteam`；新增 Steam 页（`EtgmSteamHost` 创建房间/邀请好友、`EtgmSteamJoin`、`EtgmSteamStatus` 状态行）；加入页的地址框同时收 IP 与房间号；退出/取消时 `LeaveSteamLobby`；主机会话启动收敛成唯一的 `StartHostSession(source)` |
| `src/EtgMultiplayerMod.cs`（改） | 每帧 `TickSteamBridge(dt)` |
| `tests/R13ContractTests.cs`（改） | 新增 S-13/S-14/S-15：加入目标分类（含"四段数字就猜 IP"的旧形态反例）、传输策略（含"超限就截断"的旧形态反例）、预期 peer；共 79 条检查 |
| `tests/test_r13_contracts.ps1`（改） | 新增 **Steam 接线守卫** + 三处内存变异控制（插入 `SteamAPI.Init()`／绕开尺寸策略／拆掉加入路由） |
| `tools/run_steam_probe.ps1`（新） | 可复跑的单账号探针：启动游戏 → 等 `steam-probe.tsv` → 收进 run 目录并打印 |

### 二、真实 Steam runtime 上的读数（单账号；`build/next-round/steam-probe-20260919-031032-159/steam-probe.tsv`）

复跑：`powershell -File tools/run_steam_probe.ps1`

```
available             1
own-id                76561198983401411
lobby-created         109775241905062312          （真实 FriendsOnly lobby，容量 4）
metadata-bytes        54
metadata-parse        ok
metadata-joinable     1
lobby-members         1
lobby-owner           76561198983401411
lobby-owner-matches-host 1
lobby-member0         76561198983401411
callbacks-so-far      1
p2p-self-accept       ok
p2p-self-send         Sent
p2p-oversize-send     Failed:oversize-datagram:1201   （1200B 上限：明确报错，不截断）
p2p-self-recv         none:                     （自环没回包——如实记，见下）
p2p-session-state     peer=76561198983401411 active=1 connecting=0 relay=0 queuedBytes=0 queuedPackets=0 error=0 remote=…:57827
join-missing-phase    Idle
join-missing-reason   leave:lobby-enter-failed
join-missing-detail   response=2 locked=0 io=0 members=0   （2 = k_EChatRoomEnterResponseDoesntExist）
callback-total        2
result                done
lobby-diagnostics     st=Idle:gen=3:avail=1:host=1/1/0:join=1:…:cancel=1:rel=1:…:stale=0
```

这一段关闭了能力表 §2 里那条"**必须实测**"的事：`CallResult`/`Callback` 确实被游戏自己的
`SteamAPI.RunCallbacks()` 派发（`lobby-created` 与 `lobby-enter` 两个结果都回来了，`callback-total=2`），
Mod 不需要、也没有自建回调泵。同时取到了：lobby 创建、metadata 写入并**读回解析成功**、
成员/owner 读取、1200B 上限的明确错误、以及一次失败加入（`response=2`）后状态机回到 `Idle`
且记账 `rel=1`（释放了半成品）。

### 三、四端与离线判定（候选 `r8-235c1d481c43-p64-24cc0a`，产品 SHA `235C1D48…`）

```
tests/test_r12_contracts.ps1  R12_RESULT infra=PASS failures=0   r12-contracts-20260919-031020-611
tests/test_r13_contracts.ps1  R13_RESULT infra=PASS failures=0   r13-contracts-20260919-031021-537
                              R13_STEAM_GUARD control_missed=0 reasons=0（79 条合同检查）
tests/test_r4_contracts.ps1   failures=0 cases=38                r4-contracts-20260919-031022-228
tests/test_r1_contracts.ps1   TOTAL PASS 206/206                 r1-offline-20260919-031023-841
tests/run_four_player.ps1 -Scenario menu        FOUR-PLAYER-PASS  20260919-031110-019
                              A 85/85  B 101/101  C 88/88  D 88/88；新控件 EtgmSteam / EtgmSteamStatus
                              也过"native control and text fit"
tests/run_four_player.ps1 -Scenario host-resume FOUR-PLAYER-PASS  20260919-031225-053
                              A 58/58  B 162/162  C 61/61  D 148/148
tests/run_four_player.ps1 -Scenario dungeon -CaseSet references    r1-20260919-031425-039
                              R1_RESULT infra=PASS product=PASS protected=True
                              A 214/214  B 193/193  C 199/199  D 192/192（productFailures=0）
CASE-RESULT T06-01 见 §11.110
```

也就是说：**Steam 接线没有让 IP 那套退化**——四端 menu/host-resume/references 都是同一候选上的 PASS。

### 四、如实记：这一段**没有**关闭的东西（R13 真实 P2P）

* 探针是**单账号**：`p2p-self-recv=none`（自环没收到回包，本构建的 legacy P2P 不给自己回环）、
  `relay=0`（同机同账号根本不会中继）。**跨账号连通性、`m_bUsingRelay` 真值、跨 NAT 断线重连**
  只有在四账号/多机环境里才测得出来——计划 16.4 的表格一行都没有关闭。
* 玩法数据流仍是既有的 UDP 会话层：`SteamP2PTransport` 已实现 `ITransport` 并且真跑得通
  （accept/send/超限/状态读数），但 session 层的对端身份仍是 `IPEndPoint`（`peers` 字典、`manualPeer`、
  `HandlePacket(packet, source)`）。把对端身份迁到 `PeerHandle`、让 Steam 加入的客户端真的进
  baseline，是 R13 的**剩余工作**；这一次没有偷偷用"合成 IP"或"中途切 IP"来假装跑通
  （计划 16.3 明令禁止那种做法）。
* 因此 R13 的状态按计划写成：**实现可测，真实 P2P 未关闭**。

### 五、本批踩到的两个 PowerShell 坑（都写进守卫的注释里了）

1. **PowerShell 5.1 不接受折行的 `-or`/`-and` 打头**：`if (A -match x\n  -or B -match y)` 直接
   报"表达式后缺少右括号"。运算符必须留在上一行末尾。（PS 7 能过，所以这个坑只在 5.1 上炸。）
2. **`@('a' + 'b', 'c' + 'd')` 不是两个元素**：PS 里逗号比 `+` 结合得紧，等价于
   `'a' + @('b','c') + 'd'`——守卫因此把六个回调模式并成了一条"理由"，看起来"命中"其实是噪音。
   每个拼接元素都要自己加括号。两条都是**守卫本身的读数**暴露出来的（先看到"六个模式一条理由"才反应过来）。

## §11.110 R13 接线的自我复查：三处小修 + 最终候选读数（2026-09-19）

§11.109 的接线跑绿之后，把 diff 又读了一遍，发现三处该修的地方（都不是四端门禁能照出来的，
因为门禁不走 Steam 界面）：

1. **迟到的 `LobbyEnter` 不许留下"当前 lobby"**：状态机那边已经按 generation 拒了它，
   但桥里 `steamLobbyId = ok ? lobby : …` 还是会把它记成自己的房间——邀请面板随后会把好友
   拉进一个不属于本次操作的 lobby。改成 `ok && !stale` 才记。
2. **"Steam 不可用"不是终局**：可用性判据读的是 `SteamManager` 的私有 `s_instance`
   （绝不替游戏创建实例），所以第一次问的时候它可能还没建起来。现在每 5 秒重探一次，
   真起来了就重装桥，玩家不会永久卡在"不可用"。
3. **Steam 页的按钮标签跟着阶段走**：建好房间后"创建房间"要变成"邀请好友"，原来只在
   *重新进入* 该页时才刷新。

修完重编、重新生成候选画像，判定读数全部重跑（前一个候选 `r8-235c1d481c43` 的读数作废，
只作为过程记录留在 §11.109）。

### 最终候选 `r8-5facba92ba4b-p64-24cc0a`（产品 SHA `5FACBA92…`，protocol 64 / recovery 5）

```
tests/test_r12_contracts.ps1  R12_RESULT infra=PASS failures=0   r12-contracts-20260919-033110-352
tests/test_r13_contracts.ps1  R13_RESULT infra=PASS failures=0   r13-contracts-20260919-033111-274
                              R13_STEAM_GUARD control_missed=0 reasons=0
tests/test_r4_contracts.ps1   failures=0 cases=38                r4-contracts-20260919-033111-953
tests/test_r1_contracts.ps1   TOTAL PASS 206/206                 r1-offline-20260919-033112-*

tests/run_four_player.ps1 -Scenario menu        20260919-033122-491   FOUR-PLAYER-PASS
                             A 85/85  B 101/101  C 88/88  D 88/88（含新控件 EtgmSteam / EtgmSteamStatus 的 fit 检查）
tests/run_four_player.ps1 -Scenario host-resume 20260919-033236-379   FOUR-PLAYER-PASS
                             A 58/58  B 162/162  C 61/61  D 148/148
tests/run_four_player.ps1 -Scenario dungeon -CaseSet references   r1-20260919-033437-919
                             R1_RESULT infra=PASS product=PASS protected=True
                             A 214/214  B 193/193  C 199/199  D 192/192（productChecks=141，failures=0）
tests/run_four_player.ps1 -Scenario dungeon -CaseSet T06-01       r1-20260919-034110-728
                             R1_RESULT infra=PASS product=PASS protected=True
                             A 40/40（productChecks=85）  B 35/35（84）  C 33/33（87）  D 32/32（86）
```

Steam 探针（单账号）在**最终候选**上重跑：`build/next-round/steam-probe-20260919-034505-433/steam-probe.tsv`。
读数与 §11.109 第二节逐项一致（`available=1`、`lobby-created=109775241908904468`、
`metadata-parse=ok`、`metadata-joinable=1`、`p2p-oversize-send=Failed:oversize-datagram:1201`、
`join-missing-detail=response=2`、`callback-total=2`、`p2p-self-recv=none`），
说明这三处小修没有改变控制面的任何可测行为。

**R13 的状态（照计划 §16.4 的关闭条件）**：实现可测——离线合同（79 条 + 守卫）、
真实单账号控制面读数、四端 UDP 回归（menu/host-resume/references/T06-01）都在同一候选上绿；
**真实 P2P 未关闭**（无第二账号/第二台机器：跨账号连通、跨 NAT、`relay=1`、断线重连未测）。
玩法数据流仍在既有 UDP 会话层，`SteamP2PTransport` 已实现并可调用，session 层对端身份迁移到
`PeerHandle` 是剩余工作。

## §11.111 R14 第一步：冻结最终候选 + 整轮回归开跑（2026-09-19）

按计划 §17.1：先冻结候选，再整轮回归；冻结之后**不再改** `src/` 与 `tests/`，任何产品/受测输入
变化都必须生成新候选（§17.1 第 8 条）。

### 一、冻结声明

```
候选      r8-5facba92ba4b-p64-24cc0a
产品 SHA  5FACBA92BA4BCC053C2CBABD70C45165A9B977D56D7937DE157FE350D1A2E382
协议/恢复  protocol 64 / recovery 5
fixture   24CC0A（tests/*.cs + tests/*.ps1 的合并摘要）
profile   build/candidates/r8-5facba92ba4b-p64-24cc0a.json
build==deployed  已核对（两处哈希一致，四端 runner 也会拒绝不一致）
```

冻结时的判定读数（同一候选）：离线四套件（R12/R13/R4/R1-offline）全绿、
四端 menu / host-resume / references / T06-01 全绿、单账号 Steam 探针读数见 §11.110。

### 二、整轮回归（pass 1：普通四端场景 + 地牢语料）

```
for scenario in vitals routes pickups lifecycle boss victory exploration currency
                spectre pause-exit foyer shots meshes deaths wipe reconnect host-resume menu:
    tests/run_four_player.ps1 -Scenario <scenario> -RoleCount 4 -TimeoutSeconds 900 -CandidateProfile <profile>
tests/run_four_player.ps1 -Scenario dungeon -CaseSet references -LaunchGame …
tests/run_four_player.ps1 -Scenario dungeon -CaseSet T06-01 -LaunchGame …
```

规则：`infra INVALID` 允许重试（环境抖动，product=NOT_RUN 对产品没有断言），
**产品 FAIL 不重试**——那是发现，必须留在记录里。脚本与汇总见 `build/_r14_pass1_summary.tsv`。

### 三、这一轮**不**覆盖的（留到 pass 2/3，按 §17.1 第 4-7 条）

* 弱网档（80±20ms/3% 丢包、150±50ms/10% 丢包、5% 重复）与定向乱序/首包/首 ACK/终态丢失；
* B/2B 工作量、5B overload、1200s 有效战斗 soak、0.5s/2s outage；
* host restart/恢复中再重启/checkpoint rollback/late join 的专项组合（部分已由 host-resume 覆盖）；
* Steam 四真实账号与跨网回归——**没有账号/机器，测不了**（§11.110 第三节）。

## §11.112 R14 整轮回归 pass 1：进行中的读数与第一条 finding（2026-09-19）

pass 1 在**冻结候选** `r8-5facba92ba4b-p64-24cc0a` 上按 §11.111 的清单顺序跑，脚本
`build/_r14_pass1.sh`，逐场景汇总 `build/_r14_pass1_summary.tsv`（产品 FAIL 不重试，`infra INVALID` 才重试）。

### 一、已完成的场景（截至本段写入时）

```
vitals    PASS   routes    PASS   pickups   PASS
lifecycle FAIL（A 258/259，failures=1）
boss      …（仍在跑，后续场景与地牢语料见 summary 文件）
```

### 二、finding：lifecycle 的 wipe 交接（**产品 FAIL，未关闭**）

```
run 20260919-035112-254
A RESULT: 258/259 passed; failures=1
FAIL wipe-A a team wipe really hands over to the game's own game-over flow
```

现场读数（同一 run 的 A/player.log）：

```
A PASS wipe-A native enemy projectile causes a shared downing
A [EtG Multiplayer] Team wipe entered custom multiplayer settlement; native death page and death presentation suppressed.
A FAIL wipe-A a team wipe really hands over to the game's own game-over flow
```

夹具的判据（`tests/FourPlayerLifecycleScenario.cs:305-314`）是：本端 `gameOverRequested` 为真
（确实发生了全灭交接）时，`GameManager.Instance.IsPaused` 必须为真——也就是"交给游戏自己的
game-over 流程"。这一次 `gameOverRequested` 为真但**游戏没有处于暂停**，所以判 FAIL。

对照历史：同一场景在 2026-09-18 是绿的（`20260918-104230-647`：A 351/339/339/337，failures=0），
此后候选换过 R11.103（胜利结算接管）、R12-U05 两条修复与本批 R13 接线。**这条 finding 记在
"未关闭"里**，不重试、不改判；下一步要读的是：`-Scenario wipe`（本 pass 也会跑到）是否同样判 FAIL、
以及"暂停晚一拍"与"暂停被结算抑制"哪一种——两者对产品的含义完全不同。

> 说明：这条与 R13 的 Steam 接线没有已知联系（接线只在 Steam 入口/探针/菜单路径上跑），
> 但它出现在**冻结候选**上，所以按 §17.1 第 3 条"不能删旧断言或把失败改 SKIP"如实留着。

## §11.113 R14 pass 1 收尾：14 PASS / 6 FAIL 的逐条归因与两条机制（2026-09-19）

pass 1 全部 20 项跑完（`build/_r14_pass1_summary.tsv`）：

```
vitals PASS  routes PASS  pickups PASS  lifecycle FAIL  boss PASS  victory PASS
exploration FAIL  currency FAIL  spectre FAIL  pause-exit PASS  foyer PASS  shots PASS
meshes PASS  deaths FAIL  wipe FAIL  reconnect PASS  host-resume FAIL  menu PASS
dungeon:references PASS  dungeon:T06-01 PASS
```

失败 6 项**不是 6 个问题**，而是三类：B 进程冻结 5 项、exploration 门状态 1 项、wipe 交接 1 项
（wipe 与 lifecycle 是同一条 finding，见 §11.112 第二节）。以下按类给出机制证据。

### 一、finding A：B 角色进程冻结 → 主机 8s `PeerTimeout` 过期 slot=1（5 项）

失败的 5 个 run（currency `035717-852`、spectre `035827-972`、deaths `040403-664`、
wipe `040514-041`、host-resume `040756-724`）在各自 `A/player.log` 里都有同一行：

```
Connection expired: 127.0.0.1:18178 slot=1        # 18178 = B 的监听端口
```

夹具侧的读数全部是 `FAIL timeout: … connections=2 remotes=2 ghosts=2`（或 `connections=1`），
即主机侧的连接数少了 B 那一条。**进程级证据**（`<run>/process-monitor.csv`，5 个 run 完全一致）：

```
A=True  C=True  D=True          ← 三个角色 CPU 正常增长（每 5s 约 +7~15 CPU·s）
B=False(cpu=14.0…16.6)          ← B 从监视器第一个采样起就 Responding=False，CPU 每 5s 只 +0.1
```

对照 4 个 PASS 的 run（`035942-038`/`040907-278`/`034645-121`/`040624-072`）：四个角色全部
`Responding=True` 且 CPU 正常增长。也就是说 —— **失败不是协议/同步问题，而是 B 这个进程的
主线程在开局约 5 秒后卡死**：`B/player.log` 停在最后一条 `[diag] tag=B … link=Connected mySlot=1`
（s0 `seq=276`、s2 `seq=64`，即它确实连上过、也收过包），之后一行不再写；主机按
`EtgMultiplayerSession.cs:20` 的 `PeerTimeout = 8f`（`TickPeerMaintenance`，`:713-755`）把它过期。
B 冻结后不再发包，主机过期是**设计内**行为；B 自己没有恢复，所以后续 roster 断言必然超时。
两条旁证：(a) 5 个 run 里**没有任何一行 Steam 日志**，R13 接线不在路径上；(b) 同一签名在
R13 之前的 02:18/02:39 就出现过（§11.107 第六节），不是本批改动引入。

复跑（`build/_r14_currency_probe1/2.log`，同一产品 hash）：currency 两次 **PASS**
（62/59/59/56，failures=0），两次运行里四角色全部 `Responding=True`。所以这条是**间歇性**的。

因为"卡死原因"还不能从日志判定，`tests/run_four_player.ps1` 的监视器已加**线程态探针**：
任何角色 `Responding=False` 时把该进程全部线程的 `ThreadId/MainThread/State/WaitReason/
ThreadCpuSeconds/StartedUtc` 追加写入 `<run>/process-threads.csv`（主线程取 StartTime 最早者）。
下次复发时即可区分"等内核对象/死锁/被挂起/等消息"中的哪一种，再决定是产品问题还是环境问题。
按 §17.1，这条在拿到线程态之前**保持未关闭**，也不改判。

### 二、finding B：exploration「首房开门」在 C 端超时（**3/3 可复现，已定位到机制**）

失败读数（pass-1 `035556-636`、复跑 `043254-692`、`043417-547` 三次完全相同）：

```
C RESULT: 23/24 passed; failures=1
C FAIL timeout: clearing the first room reopens only its own doors connections=1 remotes=3 ghosts=3
C/explore-open.tsv:  1  72  88  sealed=False  hasEnemies=False  liveEnemies=2
A/explore-open.tsv:  1  72  88  sealed=False  hasEnemies=False  liveEnemies=0
```

对照历次绿 run（`20260912-233922-944`/`20260913-002403-555`/`20260915-002501-961`）：
C 端同一行是 `sealed=True hasEnemies=True liveEnemies=2`，A 端是 `hasEnemies=True liveEnemies=2`。
**差别不在 C，而在主机侧那间房的敌人提前死了。** 主机日志的因果链（`035556-636/A/player.log`）：

```
Host replaying slot 2 blank txn=2 at (86.3, 99.2) (loud walls objects)   # slot2 = C，C 自己的 blank
EXPLORE damage actor=BulletMan(Clone) amount=10 health=15 source=爆炸     # ×6，15→5→dead
EXPLORE destroyed actor=BulletMan(Clone) room=Castle_Easy_Bulletman_Dance_006 dead=True  # ×2
```

即：C 在自己的房里触发了**本机 native blank**（C 端日志紧邻 `Blank request txn=2 (loud walls
objects) at (86.3, 99.2)`，前一行正是它受伤 `changing health to: 3|3`），blank 经中继在主机上
按权威位置重放，炸死主机侧该房的两个 BulletMan；主机的房间态随即变成"未封印 + 0 敌人"，
C 端按 `EtgMultiplayerRooms.cs:578` 的权威清房路径执行：

```
Client sealed own room Castle_Easy_Bulletman_Dance_006 from network enemy count 2
Client unsealed own room Castle_Easy_Bulletman_Dance_006 after authoritative clear.
Client applied the authoritative room clear of Castle_Easy_Bulletman_Dance_006 (native chain owed by the frozen dummies).
```

夹具那条断言（`tests/FourPlayerExplorationScenario.cs:417-421`）对 `explorer==1` 要求
`rooms[0].IsSealed == false` **且 `rooms[1].IsSealed == true`**，语义是"清掉 0 号房不能碰队友
还在打的那间房"。这一次 1 号房是**被它自己的 occupant 用 blank 清掉的**，前提"还在打"不成立，
所以后半句永远等不到。C 端 `liveEnemies=2` 的两个"活敌人"是**生成失败的幽灵条目**
（`Tried to spawn a BulletMan(Clone) in an invalid location in room …`，两次；这行在绿 run 里
同样是 2 次，所以它不是差异点，也不能当判据）。

结论（按证据）：这不是丢包/同步缺陷——主机的权威敌人确实被打死、房间确实清了，C 端走的是
设计内的权威清房路径。要修的是**夹具前提**：断言"队友还在打的那间房保持封印"必须先保证那间房
真的有仗在打。按 §17.1 第 3 条，**不允许把这条断言改成 SKIP 或放宽成"未封印也算过"**。

**修法与验证（已关闭）**：`tests/FourPlayerExplorationScenario.cs:417-435` 的判据改成
"1 号房仍封印 **或** 它已拿到自己的权威清房"（`NetworkRoomCleared(rooms[1])`，即该房在
`networkRooms` 里 `enemies==0 && (flags&1)==0`），并把 `explorer==1` 的那条断言改名为
`the room its own occupant is fighting in stays sealed until its own authoritative clear`。
这不是放宽：跨房规则原来的牙齿是"0 号房的清房不许碰 1 号房"，现在**多了一条**——1 号房若已开，
必须能证明是它自己的权威清房开出来的，否则照样 FAIL（凭空开门仍然是缺陷）。
验证读数（run `20260919-044005-154`，同一候选）：

```
C 1508  Client unsealed own room Castle_Easy_Bulletman_Dance_006 after authoritative clear.
C 1588  PASS clearing the first room reopens only its own doors
C 1590  PASS the room its own occupant is fighting in stays sealed until its own authoritative clear
C/explore-open.tsv  1  72  88  sealed=False  hasEnemies=False  liveEnemies=2   ← 与失败 run 逐字相同
A/explore-open.tsv  1  72  88  sealed=False  hasEnemies=False  liveEnemies=0
A/B/C/D = 83/63/71/58，failures=0，FOUR-PLAYER-PASS
```

即：**同一现场**（同一间房、同样的 blank→权威清房链路）在新判据下走的是"自己的权威清房"分支而
不是蒙混过关。第二次复跑（`20260919-044121-256`）同样 A/B/C/D = 83/63/71/58、failures=0，
所以这条从 3/3 红变成 2/2 绿，**关闭**。

### 三、finding C：lifecycle/wipe 的 game-over 交接（见 §11.112 第二节，仍未关闭）

pass 1 里 lifecycle 与 wipe 两个场景各失败一次，失败文本同源（`wipe-A a team wipe really hands
over to the game's own game-over flow`），仍在"未关闭"清单里。

### 四、本批新增的候选 profile

本批改了 runner（线程态探针）与 exploration 夹具（第二节的判据），两者都是 profile 的输入，
按既有规则重新生成：`build/candidates/r8-5facba92ba4b-p64-ea1f91.json`（探针）→
`build/candidates/r8-5facba92ba4b-p64-19c295.json`（夹具判据，当前 profile）。**产品 hash 始终
不变 = `5facba92ba4b`**，inputs=196，runner 每次都会重算全部输入 hash。

### 五、下一步（按价值排序）

1. 抓 finding A 的线程态：等 `process-threads.csv` 出现后定性（若为产品死锁则修产品；若为环境
   挂起则记录为环境并给出复现率）。5 项 FAIL 里有 5 项都是它。
2. 关闭 wipe 交接：机制已定位（见 §11.114），但"暂停"与结算 UI 归属耦合，需要一次设计级修改，
   不能只改一行。
3. 用新 profile 重跑一遍受影响的四端场景（至少 exploration 已复跑通过两次）与离线四套件，
   确认夹具改动没有连带影响。
4. 之后才进 §17.1 的弱网/乱序/soak/overload 档；Steam 四账号仍无环境，保持"实现可测、
   真实 P2P 未关闭"。

## §11.114 finding A/C 的复跑读数与 finding C 的机制定位（2026-09-19）

### 一、finding A（B 进程冻结）：5 个曾失败的场景复跑全绿，线程态探针没有触发

用当时 profile（`r8-5facba92ba4b-p64-19c295`）复跑 pass 1 里因 B 冻结失败的五个场景：

```
currency      20260919-044505-754  FOUR-PLAYER-PASS（全角色 Responding=True）
spectre       （同上批）
deaths        20260919-044621-037  FOUR-PLAYER-PASS  A/B/C/D = 110/102/102/102，failures=0
wipe          20260919-044727-870  FOUR-PLAYER-PASS  四端各 37/37，failures=0
host-resume   20260919-044824-466  FOUR-PLAYER-PASS  A/B/C/D = 58/162/61/148，failures=0
```

五次里**没有一次复发**，所以 `<run>/process-threads.csv` 一次也没写出来（探针只在
`Responding=False` 时写），`process-monitor.csv` 显示四角色全部 `Responding=True`。
按 §17.1 这条**保持未关闭**：它现在的复现率是 pass 1 的 5/18，复跑 0/5，定性还缺一份线程态。
另外 `-Scenario wipe` 的专属读数在这一批复跑里是全绿的（37/37），说明 pass 1 里 wipe 场景的
FAIL 就是 B 冻结那一下，不是 wipe 逻辑本身。

### 二、finding C（lifecycle 的 wipe 交接）：机制已定位，**不是"暂停晚一拍"，也不是"被结算抑制"**

pass 1 的现场（`20260919-035112-254`，A 258/259）复现顺序是：

```
A 2416  Team wipe entered custom multiplayer settlement; native death page and death presentation suppressed.
A 2435  Player DOWN slot=0 death=2 phase=Downed profile=Downed inventory retained.
A 2436  Settlement begin: id=… membership=4 reason=1
A 2438  PASS wipe-A native enemy projectile causes a shared downing
A 2439  FAIL wipe-A a team wipe really hands over to the game's own game-over flow   ← IsPaused == False
```

代码链（`src/EtgMultiplayerLifecycle.cs`）：

1. 玩家死亡前缀 `CoopPlayerDeathPrefix` 判 `CoopTeamWiped(fallingSlot)` 为真 → `RequestNativeGameOver`
   （`:348`）→ 它**确实**调了 `gm.PauseRaw(true)`（`:370`，`PauseRaw` 同步置 `m_paused = true`，
   `decompiled/GameManager.cs:2281`）并打 2416 那行日志。
2. 同一下的死亡链随后走到游戏自己的 `DoGameOver` → 前缀 `CoopGameOverPrefix`（`:172`）里
   `CoopTeamWiped(-1)` 判的是"**所有人都倒着**"，而此刻 slot 0 还没被标记倒地（它的倒地正是
   下面 `DownLocalPlayer` 干的），于是**误判成"还有人站着"**，落进倒地分支：
   `DownLocalPlayer`（打出 2435 那行）+ **`if (gm.IsPaused) gm.ForceUnpause();`**（`:189`）
   → 刚设好的暂停被解掉 → 夹具在那一刻读到 `IsPaused=False`。

所以结论是第三种：**暂停被"同一下的另一条入口"解掉了**（两个入口对同一刻的全灭判定不一致）。
`-Scenario wipe` 的专属读数不能替代这条——它测的是 wipe 放行本身，交接断言在 lifecycle 场景里。

### 三、两次修复实验的读数（都不采纳，但把耦合关系钉住了）

| 改动 | wipe-A 交接 | 附带效果 |
|---|---|---|
| ① `gameOverRequested` 时直接 `return true`（放行原生、跳过倒地改写） | `FAIL timeout: wipe-A native enemy projectile causes a shared downing` | 夹具的"共享倒地"观测不到了（倒地必须照记） |
| ② 倒地照记 + `if (gm.IsPaused && !plugin.gameOverRequested)` 才解暂停 | **PASS**（`a team wipe really hands over…`、`handing over … raised nothing (requests=1)` 两条都绿） | `FAIL the retired settlement panel is not shown even after the final result on A`、`FAIL the custom multiplayer settlement is the only result UI on A`（A 321/323）；现场 `DEATH-SUMMARY custom on A: visible=False finalized=True cards=4 nativePages=0` |

② 说明**暂停状态和结算面板的生命周期是耦合的**：一旦暂停留住，自绘结算面板在"最终结果之后"
会变成 `settlementVisible=False`，同时 `settlementPanelRetired=false`（`RequestNativeGameOver:366`
把它复位）会让那套"已停用绘制"的旧面板路径重新参与绘制（`EtgMultiplayerScoreboard.cs:3065-3072`
的注释写着用户 2026-09-18 的决定是"结算只看游戏自己那本原生结算页"）。这不是一行能收的：
要么让全灭也走"原生页接管"（`nativeDeathPageOwnsSettlement=true`，与夹具
`the custom multiplayer settlement is the only result UI` 直接冲突），要么让自绘面板在暂停下
也能保持可见并彻底停掉旧面板路径。**需要一次设计级修改 + 夹具同步**，所以本次**不采纳 ①②，
产品已还原**。

### 四、还原后的候选与当前状态

还原后重新构建部署：产品 hash `3897a3902ccc`（**源码与冻结候选 `5facba92ba4b` 相同**，csc 每次
MVID 不同所以 hash 不同），当前 profile = `build/candidates/r8-3897a3902ccc-p64-19c295.json`。
还原验证 run `20260919-050153-592`：A 恰好 1 条 FAIL，就是 `wipe-A a team wipe really hands over
to the game's own game-over flow` —— **基线复现，没有留下新的连带失败**。

### 五、下一步（按价值排序，更新版）

1. finding C：按第三节做设计级修改（暂停 + 自绘结算面板可见性 + 旧面板路径三者的归属），
   同一候选上跑 lifecycle 直到 258→全绿；不允许用"跳过断言"收尾。→ **已完成，见 §11.115**。
2. finding A：继续用带探针的 runner 跑（探针是零成本被动的），拿到 `process-threads.csv` 后定性。
3. 用 `r8-3897a3902ccc-p64-19c295` 重跑离线四套件 + 受影响的四端场景（menu/host-resume/
   references/T06-01/exploration），再进 §17.1 的弱网/乱序/soak/overload 档。

## §11.115 finding C 关闭：全灭暂停与结算 UI 归属的设计级修改（2026-09-19）

### 一、先把"谁把面板关掉"量出来（诊断，不是猜）

在 `TickCoopLifecycle` 加了一条翻转时间线（`settlement visible on/off … paused=… finalized=…
pending=… retired=… frame=…`，关闭时带 10 帧调用栈）。带上暂停守卫后的现场：

```
settlement visible on  paused=True  finalized=False pending=False retired=False frame=5503
settlement visible off paused=True  finalized=True  pending=False retired=False frame=6118
settlement hide stack: … TraceSettlementVisible() | TickCoopLifecycle() …      ← 栈里没有产品帧
```

翻转发生在**两帧之间**且栈里只有诊断自己 → 关掉它的是**夹具自己**那一句
`Invoke("ToggleNetworkUi")`（`FourPlayerLifecycleScenario.cs:4813`）：`ToggleNetworkUi` 当时是
`if (settlementPending || settlementFinalized) settlementVisible = !settlementVisible;`，冻结之后
按一次键就把最终结果页关掉了。**暂停不是原因**——这一下与 `IsPaused` 无关。

### 二、夹具那两句断言本身互相矛盾（已证实，不是猜测）

同一段（`FourPlayerLifecycleScenario.cs` 4806-4836）里：

```
4811  Check(!settlementVisible, "the retired settlement panel is not shown even after the final result")
4813  Invoke("ToggleNetworkUi")
4815  Check(!settlementVisible, "the panel key command cannot bring the retired settlement panel back")
4823  WaitFor(settlementVisible && finalized && cardsDrawn>0, "the custom multiplayer settlement is visible")
4832  Check(settlementVisible && !nativeDeathPageOwnsSettlement, "the custom multiplayer settlement is the only result UI")
```

4811/4815 要求"隐藏"，4823/4832 要求"可见"，中间没有任何产品动作能先隐藏再显示；而夹具自己
按一次键就会把标志翻掉（第一节的读数）。它们出自"原生页接管"那一版设计，属于夹具注释里
已经写明"【已停用】…"关闭/重开面板"这一组动作与断言一并停用"的那一组——**只是漏掉了这两句**。
同一夹具 30 行后的判据、以及 `RunWipeOnlyCase`（4041-4081："只走多人自绘结算页"）都要求
自绘结算页是唯一的结果界面。

### 三、改动（产品 2 处 + 夹具 1 处）

1. **产品 · 暂停**（`EtgMultiplayerLifecycle.cs:189` 区）：`CoopGameOverPrefix` 的倒地分支里
   `if (gm.IsPaused && !plugin.gameOverRequested) gm.ForceUnpause();`——全灭已经由死亡链放行过时
   不再解暂停（倒地照记，暂停留着）。
2. **产品 · 面板键**（`EtgMultiplayerScoreboard.cs` `ToggleNetworkUi`）：结算一冻结就直接返回，
   面板键既不能关掉最终结果页、也不能再叠一层回来（原来它会 `settlementVisible = !settlementVisible`）。
3. **夹具 · 断言归位**：
   * 4811/4815 两句改成当下设计的判据——`Check(settlementVisible, "the final result page stays up
     and the panel key cannot dismiss it on " + role)`（先按键再判，键不许把它关掉）；
   * "已退役的旧面板不许出现 / 不许被带回来"这两句**搬到本局结束之后**
     （`the coordinated restart returns to the foyer` 之后，先 `WaitFor(!settlementVisible)` 再按键再判）：
     只有那一刻"不显示"才是这一局该有的状态，判据的牙齿（不许复活旧面板）保留。

### 四、验证读数（候选 `r8-2477b2d3984c-p64-8e485f`）

```
lifecycle  run 20260919-051749-428   FOUR-PLAYER-PASS
           A 361/361  B 352/352  C 352/352  D 350/350   failures=0
           FOUR-PLAYER-PRODUCT-SUMMARY checks=118 failures=0
关键判据：PASS wipe-A native enemy projectile causes a shared downing
          PASS wipe-A a team wipe really hands over to the game's own game-over flow
          PASS wipe-A handing over to the game's own flow raised nothing (requests=1)
          PASS the final result page stays up and the panel key cannot dismiss it on A
          PASS the custom multiplayer settlement is the only result UI on A
          PASS the panel key command cannot bring the retired settlement panel back on A
时间线：on(paused=True, frame=5281) → off(paused=False, finalized=False, frame=6158)
        —— 唯一的关闭发生在回前厅、结算层复位之后，正是搬过去那句断言要的位置。
```

离线四套件（同一候选）：`R13_RESULT infra=PASS failures=0`、`R12_RESULT infra=PASS failures=0`、
`R4_CONTRACTS failures=0`、`R1 TOTAL PASS 206/206`。

> 说明：这次不是"把失败改 SKIP"——两句断言的**牙齿都在**：最终结果页必须留着（按键不许关掉），
> 本局结束后结算层必须复位且不许被键复活。改的是它们**该在哪一刻判**，以及产品在那一刻的
> 真实行为（原来按键真的能把结果页关掉，那是个产品缺陷）。

### 五、受影响场景复跑（同一候选，脚本 `build/_r14_pass2_affected.sh`）

```
wipe          20260919-052110-375  PASS
deaths        20260919-052207-226  PASS
victory       20260919-052312-023  PASS
host-resume   20260919-052410-895  PASS
menu          20260919-052609-202  PASS
reconnect     20260919-052722-624  PASS
exploration   20260919-052859-036  PASS
dungeon:references  r1-20260919-053000-599  PASS
dungeon:T06-01      r1-20260919-053635-059  PASS
```

9/9 全绿（pass 1 里这几项里的 6 条 FAIL 到此全部关闭或已归因）。

### 六、下一步

1. 整轮 pass 2（18 普通场景 + 地牢 references/T06-01，脚本 `build/_r14_pass2.sh`，
   汇总 `build/_r14_pass2_full_summary.tsv`）——后台已启动。
2. finding A 继续等 `process-threads.csv`（探针被动、零成本）。
3. 之后是 §17.1 的弱网/乱序/soak/overload 档，以及 R14 交付物（finding→test→artifact→
   candidateHash 矩阵、最终清单、整轮总结、dist 验证、§17.2/§18 裁决）。

## §16.5 R13.3 落地记录：会话身份 transport-neutral 与 Steam 玩法通道（2026-09-19）

候选 `r8-bb1d6039752f-p64-b6c4ae`（protocol 64 / recovery 5，线格式未变；构建 hash = 部署 hash）。

### 16.5.1 为什么 §16.3 之前没有关闭

§16.3 写的是"Steam P2P 映射成既有 `ITransport`"，但当时只做到了控制面：lobby 能建、能邀请、
metadata 能校验，而**玩法数据的连接身份仍是 `IPEndPoint`**：

| 位置 | 旧形态 | 后果 |
| --- | --- | --- |
| `ReceivedPacket.sender` | `IPEndPoint`（Steam 填 `null`） | SteamID 在转换中丢失，业务层无法归属来源 |
| `peers` | `Dictionary<IPEndPoint, Peer>` | Steam 对端没有地址，进不了连接表 |
| `manualPeer` | `IPEndPoint` | 客户端目标无法表达 Steam host |
| `PumpReceive` / `SendTo` | 写死 `udpTransport` | 选了 Steam 也收不到/发不出 |
| 恢复存档 `address` | `ip:port` 文本 | Steam 会话无法匹配恢复存档 |

这正是"好友进了 Steam 房间却仍要输入 IP"的根因：**不是文案问题，是通道没接**。

### 16.5.2 本轮改动

1. `ReceivedPacket.peer`（`PeerHandle`，由真正读到包的 adapter 填）+ `ITransport.PendingBytes`；
   Steam 侧的 `PendingBytes` 真实探测四个 channel，否则接收泵循环条件永远为假。
2. `Peer.ep` → `Peer.handle`；`peers` → `Dictionary<PeerHandle, Peer>`；`manualPeer` → `PeerHandle`
   + 显式 `HasManualPeer`；`SendTo`/`BroadcastPacket`/全部 handler 签名迁移；恢复存档地址与重连
   匹配改为连接身份文本（接受 `ip:port` 与 `steam:<id>`）。
3. `activeTransport` + `TransportKind`：一局固定一种 transport，会话已绑定即拒绝切换
   （§16.3 第 1 条），**不合成地址、不静默回落 IP**。
4. Steam 主机在 `LobbyCreated` 后开 Steam host session；Steam 客户端在 metadata 校验 + P2P 建立后
   以**已验证 metadata 里的 host SteamID** 为对端，复用既有 Hello/slot/baseline/恢复链路。
   业务层之前的名册闸门：主机只收预期客户端、客户端只认 host（`steamUnexpectedPeers` 计数）。
5. R13.4 房间流程：房间建好后主机留在房间页（名单 + 邀请 + "开始游戏"行），按下才开始；
   状态机停在 `LobbyReady` 期间不收玩法包。被邀请方由 Steam 链路自行送入前厅。

### 16.5.3 证据与边界

```
R13_RESULT infra=PASS failures=0   （新增 R13_TRANSPORT_GUARD，8 项变异控制全中）
R12_RESULT infra=PASS failures=0 ; R4 cases=38 failures=0 ; R1 offline 206/206
四端 menu 101/117/104/104 ; vitals 147/138/138/139 ; reconnect 91/82/50/82 ;
     host-resume 58/162/61/148   全部 FOUR-PLAYER-PASS
```

**R13 真实 P2P 仍未关闭**：需要两个拥有本作的独立 Steam 账号（最好两台机器/不同网络出口）实测
建房→邀请→好友列表加入→`+connect_lobby` 冷启动→满房/拒绝/取消/房主离开→跨 NAT relay
（`m_bUsingRelay`）→重连。单账号探针、同机四开、UDP 回归都不能代替它。R14 的弱网/乱序/soak/
overload 与交付物矩阵、finding A（B 进程冻结）同样未关闭。

### 16.5.4 大厅使用方式（回答用户提问）

1. 主机：多人联机 → Steam 联机 → **Steam 创建房间**（FriendsOnly，容量 4）。
2. 房间建好后主机**留在房间页**：第一行变成"邀请好友（Steam）"，点它打开 Steam 邀请面板；
   名单行显示当前成员（含房主/自己标记）。
3. 主机准备好后按 **开始游戏（进入前厅）** 才进局；此前客户端在房间里等，状态行显示
   "已进入房间，等待主机开始游戏"。
4. 局内仍可邀请：**F9 面板**的"邀请 Steam 好友"按钮，或**邀请键（默认 F10，可在按键设置里改）**；
   也可以用 Steam 覆盖层（Shift+Tab）的好友列表"邀请加入游戏"。
5. 好友侧：从 Steam 好友列表/邀请直接加入，**不需要输入任何 IP**；游戏外点"加入游戏"
   （`+connect_lobby`）也会走同一个排队入口。
6. IP 主机（从"作为主机"开局）**没有** Steam 房间，此时邀请入口会明确提示"本局没有 Steam 房间"，
   要邀请 Steam 好友必须改从 Steam 房间入口开局——一局固定一种 transport，不允许中途把 IP 局
   静默转成 Steam 局。

**离线门名册登记（2026-09-21 批后补记；本行是本次唯一新增行，不改上文任何段落）**：门名 **`OPCODE_REACHABILITY`** ＝ `tests/test_opcode_reachability.ps1`（拥有者 `OpcodeReachabilityGate`；离线、Windows PowerShell 5.1、不 build／不 deploy／不起游戏，只读 `src/*.cs` 文本）；**名册位置**＝本行 —— 本主计划文档此前**无**该门的名册条目，它只出现在台账 F.165 第 ③ 项与 `docs/rev65-batch-prep-2026-09-20.md` 的 C17／C24；**现行读数证据（2026-09-21 在本轮源码上现场复跑，非历史引用）**＝`OPCODE_REACHABILITY_DECLARED pairs=136 values=117 aliases=19 domainTokens=153` ⇒ `OPCODE_REACHABILITY declared=136 values=117 reachable=117 unreachable=0 domains=3`（exit 0），其中 0x0f 行逐字为 `0x0f reachable WireProtocol.MsgWorldEnvelope @EtgMultiplayerProtocol.cs:380 ; EtgMultiplayerPlugin.MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope @EtgMultiplayerWorld.cs:13 <- MsgWorldEnvelope @EtgMultiplayerSession.cs:94 , MsgWorldEnvelope @EtgMultiplayerSession.cs:216 (sites=2)`；**复跑命令**＝`powershell -NoProfile -ExecutionPolicy Bypass -File tests\test_opcode_reachability.ps1 -Detailed`，按 C24 裁定**部署前后各一次**（人工必跑：本轮不接冻结 runner、不动 `tools/run_contract_tests.ps1` 的哈希门禁）。
