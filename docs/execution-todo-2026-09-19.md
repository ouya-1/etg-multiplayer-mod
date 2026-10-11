> **[接续清单·2026-09-22]** 未完成项已抽成独立文件 **`docs/execution-todo-2026-09-21.md`**（格式同本文件：§0 使用说明 / 总览 / 回填格式 / 汇总），
> 本文件继续作为**证据台账**（F.1–F.188）与全量勾选状态源。两份文件的分工见新文件的 §0 与 §6。
>
> **[恢复说明]** 本文件于 2026-09-21 03:20 被误覆盖后从会话日志重建；覆盖度见 RECOVERY-REPORT.md。
> 行号沿用毁前版（1–5321）；缺口以 `<!-- [恢复缺口 行约 A–B] ... -->` 占位，未做任何推测填充。
> 注：同一段落在跨修订中可能出现在两个行号（见报告 §4「跨修订重复」）。
# 挺进地牢联机 Mod — 执行 TODO 清单
| **P3** | 死亡表现与弹丸可见 | 2 | 🟡 实现完成（2/2），定向反例待补 |
> **本文件是给 Agent 的执行清单。** 每完成一项,Agent **必须**在本文件对应条目的 `状态` 字段写入记录(格式见 §0.5),并把 `[ ]` 改为 `[x]`。
>
> **[规则·2026-09-19 用户追加]** 跑测试时必须**在随机时间点截图四个游戏窗口**,检查"日志观测不到的画面上有没有未同步的内容"。
> 工具与判读方法:`docs/visual-sync-verification-2026-09-19.md`(`tests/capture_four_windows.ps1`,不依赖游戏侧,可对正在跑的批次随时抓)。
>
> **配套提示词**：`docs/agent-execution-prompt-2026-09-19.md`（交给 Agent 的启动指令）
>
`WorkItem` 意义上的“创建”被记为每帧**每类**上限（初始值按计划：2 个敌人副本、8 个弹丸副本），
    // P5-5 的**纯逻辑**（不引用任何 UnityEngine 类型）：两个包的线上布局 + 形状校验 + 触发规则。
    // 与 `EtgMultiplayerProtocol.cs` 的 `WireProtocol`/`GoopWire`、以及 P5-10/P5-26 的
    // `MagnificenceRules` 式做法同一个理由：**被测试的字节就是发布的字节**（离线夹具直接断言的
    // 就是这两个 Build/Validate 函数，不需要真机）。
    public static class LordOfTheJammedRules
- 接收：`EtgMultiplayerMod.cs:2496-2503` —— 终端到达时 `pendingDeathDescriptors.TryGetValue(id, out descriptor)`，**拿不到就 `deathDescriptorMisses++`，然后 `ReplayEnemyDeathVisuals(st, null)`**。
> **日期**：2026-09-19
- 还有一层放大：描述符 TTL 只有 5s（`DeathDescriptorTtl=5f`，`EtgMultiplayerMod.cs:488`），且 `MaxPendingDeathDescriptors=256`。战斗密集时快照洪峰 + UDP 丢包叠加，描述符常在终端之前到不了。
## 0. 使用说明
  时间，会把 R5 定义的 spawn→ready 指标洗掉——本次一并修正）；客户端 drain 循环改为不再
### 0.0 交流与工具约定（**最优先**）
  1) **每一次四端实跑**（含 boss / altboss / 弱网 / smoke）都要在**运行中随机时刻**抓四窗口截图；
- **全程用中文**：面向用户的输出、进度汇报、代码注释一律中文（与本仓库既有风格一致）。变量名/函数名/协议字段保持英文。
- **多用 CodeGraph**：本仓库根目录**已有** `.codegraph/`，不要自行重建索引。用法见配套提示词 `agent-execution-prompt-2026-09-19.md` §0.2。
  - **定位**：理解**代码关系与影响面**（callers / blast radius / 调用链），**不是**替代 Read
  - ⚠️ **索引已过期**：`codegraph.db` 时间戳 2026-09-16 18:31，而 `src/` 下 **84 个文件全部**在此后（Sep 19 11:32）被修改 → **行号不可信**，漂移文件还会被省略源码。**行号必须用 `grep`/`Read` 现场复核**
  - ⚠️ **调用预算有限（每项目约 2 次）**，先想清楚再查；用完后改 `grep`/`Read`
- **推荐节奏**：每项开工时 —— ① CodeGraph 查影响面 → ② `grep`/`Read` 核实行号 → ③ 动手改
6. runner 增加 Windows Job 的 `KILL_ON_JOB_CLOSE`。只把本次 Start-Process 返回的进程加入 job；父 runner 异常退出也会回收它们。增加每秒 fixture 心跳、5s 未响应检测、10s 心跳超时、STOP 文件入口、退出 cursor 恢复。
### 0.0b 每跑必做：随机点截图 + 四画面核对
蓄力类武器（弓、弩、蓄力炮、光束等）发射的弹丸，在队友屏幕上看不到。
- **【每跑必看·用户重申 2026-09-20】卡顿观察**：runner 默认开 `-etgm-frame-series`，跑完打印逐端
  `STUTTER role=… frames=… avgMs=… p95Ms=… maxMs=…` 并写 `<run>/stutter-summary.csv`（p95>50ms 告警、>120ms 判失败）；
玩家弹丸要进 `0x77 MsgPlayerShots` 才能被队友看到，但 `CaptureLocalPlayerShot`（`EtgMultiplayerPlayerShots.cs:137-147`）有一道**多重排除**，把蓄力/光束弹整类挡在门外：
- **【每跑必做·用户重申 2026-09-20】随机时间点四窗口截图 + 四画面一致性核对**：
  1) **每一次四端实跑**（含 boss / altboss / 弱网 / smoke）都要在**运行中随机时刻**抓四窗口截图；
  2) 抓完**核对四个游戏画面是否对得上**（HUD、血量、敌人位置、特效、结算页这类可见差异）；
  3) 用具 `tests/capture_four_windows.ps1 -Count N -MinSeconds a -MaxSeconds b- [Prefix]`；
     **必须在 game 启动后立刻开始**（跑完约 60~120s，晚了窗口已关，会得到 `windows=0`）；
        public const float BossPercentIncrease = 0.2f;      // 1 + 0.2 = 1.2 ⇒ base × 1.2 + 100
- **裁定**：`D19` 取消聚合后，LotJ 保持**个人**语义（谁到 10 点谁招）
- 另两个指标：
### 0.1 证据分级（**务必遵守**）
        // 那是"这一端自己的 Curse" ⇒ 四端各自到达 10 点时各自召唤。清单 P5-5 要求把它换成四人
来自 `nonhost-lag-consolidated` 的分级，本清单沿用：
1. **`BeamController` 无条件排除**：光束类（含大量蓄力光束武器：光束步枪、Disintegrator、Crescent Crossbow 蓄力光束等）整类被跳过（`PlayerMeshes.cs:249`、`PlayerShots.cs:142` 都排除）。**这是"蓄力看不到"最大的一块**——很多蓄力武器发的就是 beam。
2. **`tk2dTiledSprite` 排除**：部分蓄力/持续弹用平铺 sprite，同样被跳过。
3. **蓄力弹"提前生成、延迟就绪"**：蓄力帧就实例化弹丸，此刻 sprite 可能未激活/无 Collection（`sprite==null` / `sprite.Collection==null` / `!activeInHierarchy`，`:373` 只在 `activeInHierarchy` 时捕获）。捕获在这一帧 return，且**该弹丸对象此后不再补捕获**（无重试）→ 这颗蓄力弹永远不进 `0x77`。
4. **蓄力变体模板解析仍可能失败**：`DescribeGunShot` 确实会遍历 `module.chargeProjectiles`（`:95-99`，kind=2），接收端也能按 kind=2 取 `chargeProjectiles[variant].Projectile`（`EtgMultiplayerProjectiles.cs:520-521`）——**机制在**。但它要求 `PlayerShotSprite(sourcePrefab)` 非空且 collection/spriteId 匹配；蓄力 prefab 的 sprite 结构常与实发弹不一致 → `DescribePlayerShot` 返回 null → 丢弃。真实日志中 "Teammate projectile asset unres...
### 1c. 客户端：有界 pending（8.2.3/8.2.6）
- **Blank 命名空间**：按 `(WireSession, incarnation, floor, stream)` 分命名空间，换层同时切换发送计数器、
        private sealed class NetworkRoom
  | **Companion** | −1 心（或 2 护甲）换随机随从；可多次；**Rainbow 模式给空但照样收心**；用两次解锁 Turkey | 依赖 P5-12（同伴） |
- `rejectsDelta`：host 为 0（不接收自己的广播），客户端为 `n/a`（该计数基线只在 host 上采集）；
  到达控制由字节全等的 `seen` 独立提供，不依赖该计数。
### 0.2 运行模式：持续自主推进（goal 模式）
- 未覆盖：真实四机/公网、Steam、发行版、1200s soak、公共 G 关闭。
- 从 **P0** 开始，**一项做完立即做下一项**，不要在单项完成后停下问"是否继续"
- V 类 6 项可穿插并行
| 敌弹出生 | 注册时立即发送一次快照 | 不延迟到下一个 50ms 周期；不能被低优先级队列压住 |
            RoomHandler tableRoom = null;
- **验收**：四人各带伴侣，断言彼此可见且动画/射击表现正确
| 主机 | session=10691ms，**combat=10058ms**，net=1864ms，tail=168ms，world=138ms |
### 0.3 每项任务的完成定义（DoD）
            PatchRoomHook(harmony, "UnsealRoom", "ClientRoomMutationGuard");
一项任务算"完成"必须同时满足：
`net` 在三端都占 2–2.6 秒区间（主机 1864ms / 本机非主机 2560ms / 远端非主机 1994ms），**相位合计本身不足以把非主机卡顿归因到接收路径**。
            PatchRoomHook(harmony, "WillSealOnEntry", "ClientWillSealOnEntry");
### 3.3 全量采样上限（所有日志文件）
  - **[WARN] 例外（真正的缺口形态）**：凡**自己实例化对象**而不走 `SpawnItem` 的路径都不在网内 —— 已确认的实例是宝箱传送器的 `CachedChestData.SpawnChest()`（见 `P5-19` 第 3 条）
### M8. 可靠接收器 `AbandonMissingHead` 把空洞标 Aborted 并推进 prefix
- `EtgMultiplayerReliableStream.cs:370-392`。对 `seq==terminalPrefix` 且 slots 没有的序号直接 `decided[seq]=Aborted` 并推进 prefix。`Aborted` 是终态，若该序号数据报只是迟到到达，会被当 "covered-terminal-prefix" 返回 `Duplicate`——把一个**从未执行的**事务永久标记为已终态，业务层无从得知它其实没跑。
if ($Scenario -eq 'dungeon' -or $Isolated -or $CompileOnly) {
### M9. Steam↔UDP 双通道切换残留，旧会话包被新会话处理
- `EtgMultiplayerMod.cs:254-281`。`UseUdpTransport/UseSteamTransport` 只改 `activeTransport`，但 `peers` 的 key（UDP=endpoint / Steam=id）不互斥。主机侧 `HandlePacket` 在 `hosting` 分支直接收任何 `peers` 里已有 handle——Steam 旧 peer 的迟发包会被当合法包处理，携带旧 slot/旧 originBinding 污染新会话（`:553-556` 的 originBinding 校验只在 `data.Length>=PacketSize+4` 才生效，更短控制包直接绕过）。
- 迟到弹 descriptor 的**定向请求**与有界 pending（当前靠 guid 解析已覆盖 owner 已死的场景；
### 0.4 禁止事项
- 模板容量压力用例（R5-P02：513 模板 + pinned 不被淘汰）与 M02 的真实 UDP 定向变体。
- ❌ 不得删除旧断言，或把 FAIL 改成 SKIP
- ❌ 不得用"总分通过"抵消单个 correctness FAIL
按目标槽 1 的端点在真实发送路径（`SendTo` 前缀）上**扣下**，于是该客户端只有快照里的 owner id、
没有 guid、也没有副本；三枚 owner 死后才注入的弹到达时，它唯一可能的解析路径就是
“pending → 定向请求 → 终态 descriptor”。
- **状态**：🟡 **部分完成（2026-09-20：5 类已端到端实测——尖刺/坑/地面火焰（F.52/F.55）+ 吊灯/塌方（F.66，夹具登记事件触发区后四端同值通过）；其余按 F.53/F.57 的同类推理属主机权威 + 确定性模拟，未逐一实测）** —— 剩余＝其余种类在夹具里的**验证覆盖**（`RobotDave` 已提供锯片/塌方/吊灯/滚木/传送带/矿车的规范 prefab，见 F.55 末段）...
| run | 结果 |
### 0.5 回填格式（Agent 每完成一项必须照此填写）

<!-- [恢复缺口 行约 89] 该行段未被任何一次读取/grep 覆盖 -->

```markdown
- [x] **P0-1 标题**
  - **状态**：✅ 已完成 / 🟡 实现完成专项待验 / ❌ 失败（已保留 attempt）
  - **改动**：`文件.cs:行号` + 一句话说明
  - **证据**：`build/four-player/<runId>/` 或离线断言 `X/Y`
  - **哈希**：build/deployed SHA256（前后）
| B0 | `PlanB0Counterexamples.cs`；F2/F5/F6 旧逻辑 3 FAIL、修后 3 PASS | 保留原反例，增加真实入口与生命周期反例 |
| H1-F1 | 死 owner 时不再无条件赋 Owner/Shooter；先登记后初始化；初始化失败清理 | 解决“首枚弹到达时 owner 已死、模板从未缓存”、模板 pin 和全阶段失败清理 |
| H1-F6 | `ProjectileTemplateKey` 全字段值类型相等与 hash | 保留键身份修复；补模板描述、资产独立性和缓存生命周期 |
- **冻结敌人 tick 不是主因（更正）**：86 个副本 × 每帧 `Reinitialize()`（`EtgMultiplayerMod.cs:2591`）+ 每帧双 `GetComponent`（`:2636-2637`）确实是无谓功（副本 Collider 已禁用），但它计在 ghosts 相位，实测 ~1ms/帧。修是值得修，优先级降。
- **敌人同步范围偏大**（快照单包 n=72、frozen enemies 65–86，远超单房间正常 <20）——存疑待查 viewport 激活范围，但不构成本次帧耗主因。
- 主机侧：收包预算修复已生效（net 不再吃满帧），《主机卡顿原因分析.md》(9-10) 的结论不适用于本次症状。
## P0 — 非主机卡顿止血（最高优先）

<!-- [恢复缺口 行约 133] 该行段未被任何一次读取/grep 覆盖 -->

    // native wallet already reflects; `Durable*` is what the last completed

<!-- [恢复缺口 行约 135] 该行段未被任何一次读取/grep 覆盖 -->

- **结论**：台账把这一项标为"**表现级，可选**"是**正确**的 —— 六种 meter 中**没有任何一种**的**机制后果**需要新增同步；
- [x] **P0-1 Goop 修复循环止血**
  必须并入附 **D.8** 的批次（`Revision 64→65`，与 `P5-6/P5-11/P5-19/P5-7` 同批升版），**不得**单独升版。
- **现象（C 级）**：76 秒级主线程饥饿窗口（17:05:23→17:06:39），baseline id 658→671+ 每 0.1–0.5s 一个、各 46 chunks，`verified: 46 chunks, 31896 cells queued for install`，`repair gave up after 32 attempts: unresolved=8`
- **A 级源码事实**：
  - `EtgMultiplayerGoop.cs:43-50, 969-1023` —— repair episode 限 32 次/每 0.5s，cut 连续停滞 3 次后升级 baseline
`retries` 合法地为 0（普通网下是快照先到，所以 `retries>=1` 恰好成立）。
修复：夹具改为**在 host 的定向发送路径上同时扣下终态 descriptor**，直到被扣下的快照回放之后再放行
  - `EtgMultiplayerGoopBaseline.cs:553-574` —— 忽略已验证的重复 baseline
- **要做**（三件事，建议按序）：
  1. **让 repair 缺什么补什么** —— 当前 cut 停滞 3 次就**升级整套 baseline**，导致 `46 chunks × 31896 cells` 反复重装。落点：`EtgMultiplayerGoop.cs:969-1023`（repair episode）、`:741-798`（journal 覆盖范围外的 fallback）
  2. **install 队列背压/限流** —— 不能一边以每帧 192 cells 清空、一边被新 baseline 灌满。落点：`EtgMultiplayerGoopBaseline.cs:786-937`（`TickGoopBaselineInstall`）
  3. **diag 补三个数**：`applied vs verified`、`queued cells`、`unresolved`
     - 现状证据（C 级）：pid34804 **announced 345 / verified 328 / applied 仅 75** —— 缺口明显，说明"验证过但没装上"
     - 注意 `EtgMultiplayerGoopBaseline.cs:553-574` 已会忽略**已验证的重复 baseline**，所以重复 announce 本身不会直接乘大 install 队列，**但 cut 停滞仍会触发升级**
- **验收**：
  - 离线/夹具：构造"cut 停滞 → 重复 baseline announce"场景，断言**不会**出现 install 队列单调增长
  - 四端：`environment` 场景，断言 `applied == verified`（或差距有界且收敛）
  - **先补原始日志归档**：`BURST-PLUGIN` / `PROFILE` 原始行、baseline id/parts/cells/queue/applied、repair attempt/cut/unresolved、同轴帧耗
## P1 — 收包泵与计量

<!-- [恢复缺口 行约 239] 该行段未被任何一次读取/grep 覆盖 -->

## P2 — 环境/拾取/货币跨代际缺陷（code-review H1–H8）
- **要做**：`ClearEnvironmentState` 补清 `environmentLedger`

                wallet.InMemoryAppliedCommit = commit.CommitSeq;
### P2.A — 环境事务跨层（H1/H2）
- 切层、退出、重连均更换 generation；旧工作即使稍后到达主线程也会被拒绝。
- [x] **P2-1 `H1` 环境请求 ledger 跨层泄漏，产生假 ACK**
网络线程解决的是 I/O 隔离，不是无限包量，也不是让原生游戏逻辑线程安全。
- **位置**：`EtgMultiplayerEnvironment.cs:2207`（`ClearEnvironmentState`）、`:701`（`environmentLedger` 定义）
- **机制**：
  - 主机对客户端破坏请求的去重靠**每连接** `TransactionLedger environmentLedger`；`HandleEnvironmentRequest`（`:701-742`）用 `IsNew`/`Admit` 拦重放
  - `ClearEnvironmentState` 清了 `pendingHostEnvironmentRequests`，但**不清 `environmentLedger`**

<!-- [恢复缺口 行约 302–303] 该行段未被任何一次读取/grep 覆盖 -->

- **这也解释了**真实日志中大量 `"Environment request expired without a host response"` 与 `"target found=False"`
- **要做**：`ClearEnvironmentState` 补清 `environmentLedger`

- [x] **P2-2 `H2` `environmentRequestCounter` 不参与任何楼层/会话清理**

- **位置**：`EtgMultiplayerEnvironment.cs:69`（定义）、`:2207`（清理缺失）
- **机制**：与 H1 是同一事务体系的**两半**
  - "请求已发但 ACK 丢失、重试到期"路径（`TickEnvironmentRequests` `:1430-1463`）跨层后，主机 ledger 里对应 txn 是"**已 Admit 但从未应用**"（队列随楼层清空），ledger 与 counter **永久错位**
- **要做**：两个状态**必须同生命周期清理**

- [x] **P2-3 `M11`/`M12` 跨层状态残留**

- **`M11`**：goop 基线接收状态跨层泄漏
- **`M12`**：客户端 `pendingEnvironmentSends` 未清

- **状态**（**P2-1 / P2-2 / P2-3 共用本栏**，回填时写清各项）：✅ **三项均已完成（见本项「遗留」①）** —— `txn` 场景（旧层受理后新层复用同一 txn=4242）四端 `FOUR-PLAYER-PASS`（`build/four-player/20260920-001921-964`），T06-03 四端 infra/product 全绿，隔离身份确实作用到事务台账
- **改动**：
  - **P2-1**：`src/EtgMultiplayerEnvironment.cs:2220-2228` `ClearEnvironmentState` 补清**每个对端的** `environmentLedger`（`foreach peers … environmentLedger.Clear()`）——旧层已 Admit 的 txn 不再跨层常驻、不再回假 `Applied`
  - **P2-2**：`src/EtgMultiplayerEnvironment.cs:2232` 复位 `environmentRequestCounter = 0`（与 ledger 同生命周期）；`:96-99` 新增 `environmentRequestCounterResets` 计数
  - **P2-3 `M12`**：`src/EtgMultiplayerEnvironment.cs:2234` 清 `pendingEnvironmentSends`
  - **P2-3 `M11`**：`src/EtgMultiplayerGoop.cs:825-845` 新增 `ClearGoopBaselineFloorState()`（清 `clientGoopBaselineParts/Id/Hash/Chunks/Floor`、`goopBaselineInstall`、`clientGoopBaselineVerifiedIds`、`goopBaselineKeep`、host 侧 `goopBaselineSentAggregates/Order`），并在 `ClearGoopState()`（`:877-878`，每层变更调用）末尾调用
- **证据**：
  - 四端 `T06-03`（环境事务 exactly-once：`EscapeRope`/传送等 profile 7/10 事务，含 100 次重发去重）**复跑 infra=PASS product=PASS protected=True**：A 122 / B 120 / C 127 / D 119 checks，**failures=0**（`build/four-player/r1-20260919-215838-648/`）
  - 构建：零 error
- **要做**：状态机补"**延迟到条件满足再完成**"的路径
- **遗留**：① **跨层事务专门反例已补（2026-09-19）**：新场景 `txn`（`tests/FourPlayerTxnScenario.cs`，已注册 `FourPlayerScenario.cs`、编译集合、runner `-Scenario` 与 foyer 一致性门）—— C（客户端）用产品自己的哈希 `EnvironmentId` 算出**真实** `MinorBreakable` 的网络 id，以**显式 txn=4242** 发一发（旧层被受理），四端坐电梯换层后在**新层对另一个物件复用同一个 txn**；产品侧为此新增了显式事务号输...
### R-8：Spread Ammo 跨玩家加成范围
4. 收益提交不等待动画完成，动画异常/被裁剪不能丢钱；迟到补账不集中补播几百个动画。
### P2.B — 拾取/货币跨代际（H3/H4/H5）
6. HUD 继续显示各自钱包；给现有 [ConsumablesHud][consumables-hud] 增加联机会话作用域、图标/尺寸恢复和父 HUD 隐藏状态回归。
- [x] **P2-4 `H3` 拾取结算前置不满足时永久丢奖励**

- **位置**：`EtgMultiplayerPickups.cs:807`（`FinishClientPickupOutcome`）
- **机制**：
  - `mine==true` 但 `!LocalVitalsReady() || mySlot==0 || localDowned || settlementPending || settlementFinalized` 时**直接 return**
  - `pickupOutcomes[id]` 已登记，但**没有任何 tick 会再次调用它**
  - 且 `HandlePickupRemove`（`:784`）对已在 `pickupOutcomes` 的 id 也**直接 return**，主机重发被吞
- **后果**：玩家在获胜拾取到达瞬间恰好倒地/结算中/生命未就绪 → **该装备永久消失**（含 Boss 奖励），主机永远等不到 ACK 空转重发
- **要做**：状态机补"**延迟到条件满足再完成**"的路径
1. 直连：原来会卡的四开真实战斗，保持原分辨率和操作方式，持续至少 20 分钟。
- [x] **P2-5 `H4` 迟加入玩家的未共享拾取对全队不可见也不可共享**
3. 较差网络：单程 150 +/- 50ms、10% 丢包，用于观察降级边界，不承诺与直连一样的手感。
- **位置**：`EtgMultiplayerPickups.cs:130`（`TrackPickup`）、`EtgMultiplayerSharing.cs:43`（`NearestPrivatePickup`）
- **机制**：`RegisterPersonalWorldLoot`（`EtgMultiplayerWorldLoot.cs:590-608`）**只为主机已知的 slot** 生成个人副本
  - **迟加入者**（主机生成世界掉落**之后**才注册 participant）在主机侧**根本没有条目**
  - 其本地原生掉落被打上 `owner=participantId`（私有），而三条共享路径**全部**要求 `netPickupsById` 有对应条目
- **后果**：迟加入者**捡不起队友副本**，自己面前掉落也**无法共享**。准入按 participant 表过滤，却无补发/补登记路径
- **要做**：补发 / 补登记路径

- [x] **P2-6 `H5` 金币 claim 跨连接代际丢失，交易饿死**

<!-- [恢复缺口 行约 356] 该行段未被任何一次读取/grep 覆盖 -->

- **位置**：`EtgMultiplayerCurrency.cs:628` 与 `EtgMultiplayerSession.cs:666-695`
- **机制**：
  - 客户端 `clientClaims` 以 **2.5s 无限重试**，只有收到结果或币消失才移除
  - 但主机侧 `ResetIncomeState` 的 `coinClaims.Clear()`（`:2185`）在**换主机/会话重置**时丢掉"已答过的 claimId 到答案"的记录
  - 重连后同一 claimId 重复到达被当成**新 claim** 重新判定；若币已 terminal，`GrantTeamIncome:799` **直接 return、不回 `MsgCoinResult`**
- **后果**：客户端那笔 claim **永远等不到答案**，`coinClaimStarved` 无限累积，该次货币对这名玩家**永久丢失**。注释承诺"答案被记录、重复时回放"，但**记录生命周期没越过连接代际**
- **要做**：claim 答案记录跨代际保留（与 P0-3 的 claimId 分区一起处理）

- **状态**（**P2-4 / P2-5 / P2-6 共用本栏**，回填时写清各项）：
  - **P2-4**：✅ 实现完成（延迟到条件满足再完成 + 重试），四端 pickups 通过，**定向反例已落地并四端通过**（F.176：`-etgm-p24 1` —— 扣住认领者端的权威移除 → 原生弹丸倒地 → 重放移除 ⇒ `pickupOutcomeWaits=11`（重排队而非丢弃）→ 真实救援 ⇒ 奖励 `owned=True`；`run=20260921-212522-503` FOUR-PLAYER-PASS）。
  - **P2-5**：🟡 实现完成（个人掉落模板 + 迟加入补发），四端 exploration 通过，H4 定向反例待补
  - **P2-6**：🟡→**部分收口**（2026-09-21 深夜复核：记录回放半边已证，终态应答半边 ⚠️ 待专用驱动）：实现完成（terminal 币也回终态应答 + claimId 已分区），四端 currency 通过；**"答案记录回放"半边已构造定向反例并四端通过（2026-09-21 深夜，见下）**；**跨代际（记录被清）那半边仍待构造**。
- **改动（P2-5）**：
  - `src/EtgMultiplayerWorldLoot.cs:18-35,600-678` 新增 `PersonalLootTemplate`（记 `state/token/position/bossReward/floor/original` + `materializedSlots`）与 `personalLootTemplates` 列表；`RegisterPersonalWorldLoot` 改为**记录模板**并逐 slot 调 `MaterializePersonalLoot`（幂等：已发过的 slot 跳过、未注册 slot 不标记）
  - `src/EtgMultiplayerWorldLoot.cs:664-678` 新增 `BackfillPersonalLootForLateJoins()`：**迟加入者**注册后，对每个未标记 slot 补发个人副本；`src/EtgMultiplayerWorldLoot.cs:529-534` 在 host 的 `TickGroundLootSweep` **最前**调用（不受 1Hz 节奏门控）
- **证据（P2-6）**：
  - 四端 `currency` 场景：FOUR-PLAYER-PASS（A 62/62、B/C/D 59/59 等），`VERIFIED ... credited all four wallets by exactly +10 each`（`build/four-player/20260919-214123-375/`，P0-3 改动批次）
  - 构建：零 error
  - ⚠️ P2-6 的"跨连接代际定向反例"（重连后重发同 claimId → 必须收到终态应答，且 `coinClaimStarved` 不增长）**未构造**
  - **[2026-09-21 深夜·续27⑤] "答案记录回放"定向反例已落地并四端通过**（开关 `-etgm-p26 1`，只在 currency 场景生效）：夹具把收集者端收到的**第一条** `MsgCoinResult`(0x4A) 丢掉一次 ⇒ 认领保持 pending ⇒ 产品自己的重试**重发同一个 claimId**。跑批 `build/four-player/20260921-204702-638`（`-Scenario currency -ExtraArgs '-etgm-p26 1'`）= **FOUR-PLAYER-PASS**（A 79/79、B 67/67、C 71/71、D 63/63，failures=0）与 `VERIFIED currency: … credited all four wallets by exactly +10 each`。读数：主机 `P26-ANSWER host role=A dup=1 terminal=0`（**从答案记录回放**，正是注释承诺的那条路）；收集者 `P26-ANSWER role=B slot=1 dropped=1 pendingClaims=0 starvedDelta=0 wallet=11`（**latch 清掉、零饿死**）；四端 `ANNOUNCE-RESULT … delta=1`（hostValue=1）⇒ **丢包+重发之下仍然只铸一次币**（重复铸币会读到 delta=2）。
  - **仍未构造（跨代际那半边）**：`ResetIncomeState` 清掉记录后再来的同 claimId 必须得到**终态应答**。需要的驱动是**真重连/换主机时仍有一笔 pending 认领**（重连场景 + 现场造币），不是线级改 claimId ——后者会让主机按新号终态应答，而客户端 latch 挂在旧号上 ⇒ 会造出**夹具自造**的饿死，不是产品行为。
  - **[2026-09-21 深夜·续27⑦ 尝试记录]** 试了两种"便宜"驱动都**没打到**那条分支，实验代码已撤回（不留半成品）：① 线级改 claimId ✗（客户端 latch 会挂在旧号上 ⇒ 造出夹具自造的饿死）；② "第二个认领者认领同一枚已终态币" ✗ —— 夹具在 C 端扣住 `MsgCoinRemove`(0x43) 想让它的地面币活下来，实测整跑**没有一条 0x43 到达 C**（`P26-HOLD` 只有 armed、没有 held）⇒ 这条流程里非认领者的复制体不是靠 0x43 收掉的；同时确认 `CoinClaimRegistry.Capacity=1024` 且有 `EvictBehindCut`/`CapacityHolds`（记录不会被悄悄丢掉）⇒ **唯一**能让记录里没有该 claimId 的仍是**会话重置**（重连/换主机）。结论：这半边必须用**重连/换主机时留一笔 pending 认领**的专用驱动（`host-resume` 场景 + 现场造币 + 扣住结果包），记 ⚠️ 待专门一轮做。
  - **事实更正（源码复核）**：本条目正文写"客户端 `clientClaims` 以 **2.5s 无限重试**"已过时 —— `src/EtgMultiplayerCurrency.cs:98` `CoinClaimRetrySeconds = 0.35f`（快重试），达 `CoinClaimAttemptBudget=40` 后转慢重试；`2.5s` 是**投递**（`CoinDelivery*RetrySeconds`）那条线的常数。
- **证据（P2-5）**：
  - 四端 `exploration` 场景（含迟加入与分头探索）：**FOUR-PLAYER-PASS**（A 83/83、B 63/63、C 71/71、D 58/58，failures=0）（`build/four-player/20260919-221326-332/`、复跑 `20260919-221500-919`）
  - 新 diag `:plb/:plt/:pld` 已在四端 PROFILE/pkc 行正常输出（实测 `plb0:plt0:pld0`——**该场景未触发世界掉落作者化，故补发路径未被驱动**）
  - 构建：零 error
  - ⚠️ H4 的**定向反例**（专为"主机生成世界掉落之后才注册的 slot 能否拿到个人副本并被队友共享"构造）尚未建立，**且本轮未观测到该路径实际运行**（`plt=0`）；当前仅由既有代码路径与 exploration 的迟加入断言间接覆盖
  - **[2026-09-21 深夜·续27③] H4 定向反例已落地并四端通过**（F.173）：夹具开关 `-etgm-h4 1`（`tests/TestDungeonMechanicCases.cs`）+ `run_r1_dungeon.ps1 -ExtraArgs`。主机在迟加入者注册**之前**按原生入口 `LootEngine.SpawnItem` 丢一把**从未被拾取过**的枪 ⇒ 地面扫掠采纳 ⇒ `plt` 0→1；迟加入者注册触发补发 ⇒ `plb=1`；主机侧存在 `owner == 迟加入 slot` 的个人副本（id 511），且该副本**到达迟加入端自己的世界**（对象表与登记表都在，`seen=1/1`）。证据 `run=build/four-player/r1-20260921-201515-290`（`R1_RESULT infra=PASS product=PASS`，四端 0 失败）。**仍未断言**：台账原文里的"并被队友共享"（副本是 owned+shared，队友可拾取）需另一名队友真的走过去取，留作后续。
  - **[2026-09-21 深夜·续27④] "并被队友共享"半边已落地并四端通过**（F.174）：夹具模拟共享键（只在 armed 窗口生效的 `Input.GetKeyDown/GetKey` 前缀）+ 迟加入端**走到**副本旁（`WarpToPoint`+`ForceMoveToPoint`）+ 抬 harness 的输入覆盖（`etgm-four-test-case`，`ScenarioCoordinator.cs:371`）；主机 `pickupSharesCommitted=1`、该副本 `owner == Guid.Empty`（公开＝全队可拿），迟加入端 `keySeen=1 accepted=1 published=1`、本地条目 `isMine=0`。证据 `run=build/four-player/r1-20260921-204126-736`（`R1_RESULT infra=PASS product=PASS`，四端 0 失败）。**仍未断言**：队友**实际走过去把公开后的副本捡起来**（认领路径）。
- **哈希（P2-6 批次）**：见该批次部署哈希（同文件 P0-3 批次 `22A5FF43…`）
- **遗留**：
  - ~~P2-4：定向反例（倒地瞬间获胜）未构造~~ → **已构造并通过（F.176，2026-09-21）**；`deferredPickupOutcomes` 上限 512，超限时新等待者会被丢弃（极端堆叠下仍可能丢，需评估）
  - P2-6：跨代际定向反例未构造
  - P2-6：跨代际定向反例未构造
  - `src/EtgMultiplayerCurrency.cs:289-292` 新增 `coinClaimTerminalRejects` 计数
        if ($Scenario -eq 'menu') {

<!-- [恢复缺口 行约 388–389] 该行段未被任何一次读取/grep 覆盖 -->


<!-- [恢复缺口 行约 395–396] 该行段未被任何一次读取/grep 覆盖 -->

        if ($Scenario -eq 'altboss') { $arguments += @('-etgm-four-boss', $BossKey) }

<!-- [恢复缺口 行约 398–401] 该行段未被任何一次读取/grep 覆盖 -->

### 8.2 神龛 `🔴 完全未实现（grep 零命中）`

<!-- [恢复缺口 行约 403–404] 该行段未被任何一次读取/grep 覆盖 -->


### P2.C — 可靠流（H6/H7/H8）

> ⚠️ 这三条是**同一组件的三个缺陷**，建议**一起改、一起验**。它们的共同后果是**可靠事务永久卡死**，会放大其它所有问题。


<!-- [恢复缺口 行约 410] 该行段未被任何一次读取/grep 覆盖 -->


- **位置**：`EtgMultiplayerReliableStream.cs:609-624`（`Acknowledge`）
- **机制**：
  - `Acknowledge` 把非终态（`Accepted`/`Executing`）写进 entry 后**仍留在 outbox**，但重传定时基于**不变的** `FirstSentAt`
  - 接收端对 `Accepted` 槽的重传**一律回 `Duplicate`**（`:283-288`），映射回发送端**仍非终态**

<!-- [恢复缺口 行约 416] 该行段未被任何一次读取/grep 覆盖 -->

- **后果**：`seqByKey`/`outbox` **只增不减**，最终**撑爆发送窗口**，且该业务 id **永远无法重新入队**
- **要做**：非终态 ACK 不应让重传定时失效；需区分"已受理"与"已终态"

- [x] **P2-8 `H7` 重复事务同 key 重入被静默蒸发**
        // ------------------------------------------------------------------
- **位置**：`EtgMultiplayerReliableStream.cs:241, 257-288, 546-560`
- **机制**：`Enqueue` 同一业务 key 重入时，若原 entry 已被 `Acknowledge` 终态移除（`seqByKey.Remove`），**直接返回 existing 序号而不重新入队**
- **后果**：该序号**已不属于任何 outbox entry**，后续 ACK/重传**查无此物**，业务结果**永久丢失**
- **要做**：终态移除后同 key 重入**必须重新入队**
                packet[offset + 4] = (byte)((room.IsSealed ? 1 : 0)
- [x] **P2-9 `H8` 客户端重连后可靠事务序号空间永久错位**

- **位置**：`EtgMultiplayerSession.cs:505-511`（`ReconnectCurrentClient`）
- **机制**：
  - 重连只清 `peers`/`remotePlayers`/`mySlot`，**没有**重置 `ReliableTransactionSender`/`Receiver`
  - 也**没有**通过恢复握手交换 `nextSeq`/`terminalPrefix`

<!-- [恢复缺口 行约 433] 该行段未被任何一次读取/grep 覆盖 -->

- **⚠️ 死锁性质**：**恢复握手本身也被这条错位的流携带** → "**要恢复必须先恢复**"
- **要做**：重连时重置可靠流并交换序号水位

- **状态**（**P2-7 / P2-8 / P2-9 共用本栏**，回填时写清各项）：
  - **P2-7（H6）**：✅ 已完成并离线验证
  - **P2-8（H7）**：✅ 已完成并离线验证
  - **P2-9（H8）**：✅ 已完成（重连时重置可靠流命名空间；sender 侧实现见说明）

<!-- [恢复缺口 行约 441–442] 该行段未被任何一次读取/grep 覆盖 -->

> **依据**：`docs/death-anim-and-charge-shot-gaps-2026-09-19.md`（`nonhost-lag-consolidated` §4.3 复核：**两条机制缺口基本全部属实**）。
> **本阶段 2 项。**
        if ($Scenario -eq 'host-resume' -and $hostResumeKilled -and -not $hostResumeRestarted -and


<!-- [恢复缺口 行约 449] 该行段未被任何一次读取/grep 覆盖 -->

            lotjPulseSends++;
            // 有界重发（照 P5-26 `PendingJammedResend` 的做法）：重复包在主机侧幂等。
            while (lotjPulseOutbox.Count >= LotJPulseResendCapacity) lotjPulseOutbox.RemoveAt(0);
            PendingLotJPulse pending = new PendingLotJPulse();
            pending.packet = packet;
## P3 — 死亡表现与弹丸可见

> **依据**：`docs/death-anim-and-charge-shot-gaps-2026-09-19.md`（`nonhost-lag-consolidated` §4.3 复核：**两条机制缺口基本全部属实**）。
> **本阶段 2 项。**

- [x] **P3-1 敌人死亡描述符改为可靠投递**
  - 弱网战斗场景，断言 `deathDescriptorMisses` **显著下降**
- **现象**：非主机看敌人死亡时，动画**经常放一半、放错、或直接消失**
- **A 级事实（逐条核实）**：
- **状态**：🟡 实现完成（冗余可靠投递 + diag），四端 deaths 已证描述符到达并应用；终端挂起与 legacy 方向变体见遗留
- **改动**：
  - `src/EtgMultiplayerMod.cs:498-514` 新增 `PendingDeathResend` 队列 + `DeathDescriptorResendCount=2` / `DeathDescriptorResendInterval=0.15s` / `deathDescriptorResendsSent`——**描述符冗余投递**（不再是"一发即弃"：每块描述符数据报在 ~0.3s 窗口内再广播 2 次；已有该描述符的接收端按 enemy id 覆盖，重复无害）
  - `src/EtgMultiplayerMod.cs:2278-2294` 广播死亡描述符时把数据报入队（`BuildEnemyDeathPacket` 产物复用，不再重造）
  - `src/EtgMultiplayerMod.cs:1788-1817` 新增 `DrainDeathDescriptorResends()`（主机 tick 驱动）+ `ClearDeathDescriptorResends()`；`:1819-1822` 在 `TickEnemySync` 主机分支最前调用 drain；`:2798-2800` 在 `ClearEnemies()`（换层/重开）清队列
- **证据**：
  - 四端 `deaths` 场景（死亡矩阵：爆炸/分裂/Boss show×2/Boss phase/伪装变身）：**FOUR-PLAYER-PASS**，A product checks=11 failures=0，D 102/102，无 failures（`build/four-player/20260919-223055-428/`）
  - **diag 实测**（P6-2 的计数已输出并直接证明本项）：主机 A `dedx=sent1:app0:miss0:lgc0:dir0:ang0:pend0:res2` → **`res2` = 2 次冗余重发确实发出**；三个客户端 B/C/D 均为 `dedx=sent0:app1:miss0:lgc0:dir0:ang1:pend0:res0` → **描述符到达并应用（`app1`/`ang1`）、`miss0`（无丢失）、`lgc0`（无 legacy 回退）**
  - 构建：零 error
- **哈希**：build/deployed `3D0115B4412B0662BEEE447342509035204AA5D376C0A2B211C1FAEF0DEAE31D`
- **遗留**：
- **✅ 已完成**（见 P6-2）：`deathDescriptorMisses` 等计数**已纳入 diag**（`src/EtgMultiplayerMod.cs:5549` `.Append(":miss").Append(deathDescriptorMisses)`；同处 `:5536` 注释已记"loss rate was invisible (diag only carried dsum=unbound). They are published…"）⇒ 丢失率现可从 diag 逐端读取，本项效果可验证。
- **验收**：
  - 弱网战斗场景，断言 `deathDescriptorMisses` **显著下降**
  - 死亡动画完整度（至少覆盖方向变体、冻结、碎裂三类）

- **状态**：🟡 实现完成（冗余可靠投递 + diag），四端 deaths 已证描述符到达并应用；终端挂起与 legacy 方向变体见遗留 —— 剩余＝①②两步未做（终端到达但描述符未到时短暂挂起 terminal、legacy 回退的方向变体解析），三类完整度未逐类断言；弱网遗留**已收口**（F.13→F.22：对端恢复时补播最近描述符，四端 product 全绿）
  - **2026-09-21 深夜复核（F.178）**：①"终端到达但描述符未到时短暂挂起 terminal"**已实现**（尸体宽限 `BeginCorpseGrace`/`ExpireCorpseGraces`，周期 diag 的 `grace=开/解决/过期`）；② legacy 回退的方向变体解析**仍未做**；弱网量化**已收口**：3% 丢包四端 `miss=0 lgc=0`；**定向丢一条 `0x1A`** ⇒ `grace1/1/0`（解决 1、过期 0）+ `app1` + `lgc0`，即"冗余重发 + 尸体宽限"真的兜住了（跑批 `20260921-220207-118` / `20260921-220450-025`）；三类完整度里的冻结/碎裂计数**已并入周期 diag**（`frz/sht/qsh`），逐类断言待跑覆盖场景。
- **改动**：

<!-- [恢复缺口 行约 486–487] 该行段未被任何一次读取/grep 覆盖 -->

        if ($Scenario -eq 'reconnect' -and $reconnectKilled -and -not $reconnectRestarted -and
  - ①②两步**未做**：**终端到达但描述符未到时短暂挂起 terminal**（需重构 removal 循环，风险较高）与 **legacy 回退路径的方向变体解析补全**（`EtgMultiplayerDeathFx.cs:307` 的 `FindDeathClip`）——本次只做了"无描述符时也按既有 legacy 顺序"的原状保留
  - 冗余次数/间隔（2×/0.15s）为保守取值，未在**弱网**下量化 `deathDescriptorMisses` 的下降幅度（验收要求的弱网对比未做）
  - 方向变体/冻结/碎裂三类完整度**未逐类断言**
- **日期**：2026-09-19
## P4 — 4P 裁定落地

> **P4 回填（2026-09-21，第 26 轮）**：`D17`–`D36` 相关的 **8 项全部已实现并落地**（详细状态块在跨修订重建中散落/丢失，此处按源码与 F 段逐项合并回填）。
> - **P4-1**（`D17`/`D36`）敌人弹速倍率不保持 ×1.0：已实现（`Mod.cs:5635-5649` 显式覆盖）。
> - **P4-2**：已实现（免改）。
> - **P4-3**（`D26`）4P 敌人血量 ×1.5 + Boss DPS 上限 ×2：已实现 + 实测（`EnemyStatus.cs:800-826`；F.106/F.107）。
> - **P4-4**（`D34`）Mimic 取四人均值：已实现（`Vitals.AverageCurse()`）。
> - **P4-5**（`D21`/`D28`）Vorpal/独立装备：已实现（`StatsWire.cs:60`）。
> - **P4-6**（`D29`）邪教徒 NPC 门禁取消：已收口（F.64）。
> - **P4-7**：已完成。
> - **P4-8**（`D27`）矿车四人共乘、一人驾驶：已实现 + 四端实测（`MineCart.cs`；见下方 `[x]` 条目）。

<!-- [恢复缺口 行约 547] 该行段未被任何一次读取/grep 覆盖 -->

| R2-T04 | relay/client-relay、8s 超时前后、旧连接队列迟到 | 四条路径验证同一键；不执行旧 generation，不写新 ledger |
| R2-R01 | baseline 半装时重启 host；旧恢复 ACK 到达 | 旧安装无效，新屏障完成前无 gameplay 提交 |

四端角色轮转，在 80±20ms/3% 丢包、150±50ms/10% 丢包及 5% 重复下走真实 codec/envelope/socket。产物保存每条身份转换、接收/接受/提交 seq 和第一次新 pose 的真实坐标。


- **目标**：4P 下 Turbo 的**移速 ×1.4 / 翻滚速度 ×1.4 / 敌人子弹速度 ×1.3** 对**四名玩家一律生效**
- **要做**：去掉 `PlayerController.UpdateTurboModeStats()`（`:1972-2020`）里的 `if (IsPrimaryPlayer)` 守卫
- **⚠️ 关键前置（否则会把子弹加速 8 倍）**：
  - `EnemyProjectileSpeedMultiplier` 是 **`PrimaryPlayer × SecondaryPlayer` 的乘积**（`PlayerStats.cs:106-118` 的 `GetTotalEnemyProjectileSpeedMultiplier`），且 `Projectile.cs:593` 把它乘进**全局**敌人子弹速度
  - 四人各挂一份 → **×1.3⁴ = ×2.856**
                    // Only keep sealed rooms awake for remote enemy/state work;

<!-- [恢复缺口 行约 560] 该行段未被任何一次读取/grep 覆盖 -->

- **会话协商**：Turbo 是跨局持久的存档标志。**建议会话开始时协商一次，以 host 为准**，不一致时提示客户端
- **验收**：断言全局敌人子弹速度为 **×1.3**（**不是** ×2.856）；四人移速一致

- **状态**：✅ 已完成（按本 mod 的**每机单本地玩家**拓扑免改实现，并加只读 diag 实测证明；不再需要移除 `IsPrimaryPlayer` 守卫）
- **关键发现（改变了实现方式，A 级源码 + 实测）**：
  - 清单假设"四人各挂一份 ×1.3 → ×2.856"是基于**单进程分屏/四真玩家**的读法。本 mod 的实际拓扑是**每台机器只有一名真实本地玩家**：远端玩家一律是**销毁了 MonoBehaviour 的 ghost**，`GameManager.SecondaryPlayer` 在正常玩法中恒为 `null`（仅在结算页临时置位，随后恢复，`EtgMultiplayerDeathSummary.cs:506-511,854`）
  - 因此 `PlayerStats.GetTotalEnemyProjectileSpeedMultiplier()` 的乘积**只有一个因子**（`SecondaryPlayer` 为 null → 跳过），不可能出现 ×1.3⁴

**TODO**

- [ ] **W-1** ⚠️ **`P1-5` 敌人死亡描述符走单发不可靠 UDP**（`EtgMultiplayerMod.cs:2255`），无重传、TTL 仅 5s、pending 上限 256。丢失后回退 `FindDeathClip` legacy 顺序（`DeathFx.cs:307`），对多方向变体/冻结/碎裂解析不出正确 clip → **战斗越密死得越难看**。修复：走 `ReliableTransactionStream` 或至少绑定终端重发到 ACK；终端到达而描述符未到时应**短暂挂起**而非立即回退
- [ ] **W-2** 🔴 **Jammed（诅咒敌人）变体完全未同步**。原版：生命 `health*3.5+10`（上限 `175*层倍率`）、伤害整颗心、移速与射速 +50%、冷却 −33%、获得接触伤害；Jammed Boss `health*1.2+100`。依赖 Curse 同步（§2.6.2）
- [ ] **W-3** 🔴 **Veteran 变体**（Veteran Bullet Kin / Shotgun Kin / Blue & Green Bookllet）随 Curse 出现率上升，未同步
- [ ] **W-4** 🔴 **敌人血量缩放未校验一致**。层倍率：Keep ×1.0 / Gungeon Proper ×1.3 / Oubliette ×1.3333 / Black Powder Mine ×1.6 / Abbey ×1.6666 / Hollow & Rat's Lair ×1.85 / Forge & Bullet Hell ×2.1

<!-- [恢复缺口 行约 575] 该行段未被任何一次读取/grep 覆盖 -->

                        // authoritative state says the room is unsealed and

<!-- [恢复缺口 行约 577] 该行段未被任何一次读取/grep 覆盖 -->

                        if (room.IsSealed && (state.flags & 1) == 0 && state.enemies == 0)

<!-- [恢复缺口 行约 579] 该行段未被任何一次读取/grep 覆盖 -->

### 阶段 F：元进度

<!-- [恢复缺口 行约 581–582] 该行段未被任何一次读取/grep 覆盖 -->

                                room.UnsealRoom();
                                LogBoth("Client unsealed own room " + room.GetRoomName()

<!-- [恢复缺口 行约 585–586] 该行段未被任何一次读取/grep 覆盖 -->

## P5 — 同步缺口补全
        Write-Output 'VERIFIED teammate shots: simultaneous firing, lost packet recovery, harmless visuals and unchanged authoritative damage'

### P5.A — Curse / Coolness / 属性（依据：`4p-sync §2.6.2`、`§5.13`）

- [x] **P5-1 建立每玩家 Curse 权威值**

- **现状**：`grep -rn "Curse" src/*.cs` **零命中**
- **✅ 裁定**：`D19` 取消求和；`D34` 改为**取四人均值判定 Mimic**
- **遗留**：① **未做四端实测**（需定向场景：A 拾取诅咒物品 → 断言 A 的 `StatType.Curse` 上升且 B/C/D 不变）；② `Spice`/`Cigarettes`/`Iron Coin` 的"使用后永久"语义**未逐一核对**；③ 若将来把掉落/拾取改为跨机代发，闸门 3 需重新评估
- **日期**：2026-09-19

---
  | Jammed 敌人概率 | 0点 0% / 1点 1% / 3点 2% / 5点 5% / 7点 10% / 9点 25% / **10+ 点 50%** |
  | Jammed Boss 概率 | 7点 20% / 9点 30% / 10+ 点 50% |

<!-- [恢复缺口 行约 856–859] 该行段未被任何一次读取/grep 覆盖 -->

  | 黑市准入 | ≥1 点可免 100 Shell |
  | **Lord of the Jammed** | **10 点**召唤（见 P5-5） |

- **Curse 来源完整表（物品）**：
  `Big Boy +1`、`Blank Bullets +1.5`、`Blood Brooch +1`、`Bracket Key +1`、`Cursed Bullets +1`、`Elder Blank +2`、`Holey Grail +1`、`Katana Bullets +1`、`Knife Shield +1`、`Lament Configurum +1`、`Scouter +1`、`Shelleton Key +1`、`Sixth Chamber +2`、`Yellow Chamber +2`、`Badge（主人警察死后）+2`、`Infuriating Note +2`、`Busted Television +2`、`Chicken Flute +2`、`Teleporter Prototype +2`、`Roll Bomb +1`、`Laser Sight +1`、`Hungry Bullets +1`、`Monster Blood +1`、`Brick of C...
- **Curse 来源（枪械）**：
        Write-Output 'VERIFIED foyer: native front-door collisions wait at 1/4 and 3/4 without locking player input'
- **Curse 来源（神龛/事件）**：
  `Ammo Shrine +3.5`、`Angel Shrine +1.5`、`Dice "Cursed" +5`、`Hero Shrine 设为 9`、`Cursula 购买 +2.5 加物品自身 curse`、`给 Witches 枪 +2`、`砸镜/开镜 +3.5`、`偷窃 +1`、`Badge 警察对话 +2`、`Spice 首次 +0.5 之后 +1`、`Cormorant 变身 +3`、`诅咒罐 +1/罐`
            Write-Output 'VERIFIED native menu: no CLI connection, real host/join controls, editable addresses, invalid input, timeout and cancel'
            Write-Output 'VERIFIED native menu: keyboard navigation, English/Chinese text and 16:9/4:3 viewport bounds'

#### P5-1② Curse 来源查表 / P5-1③ Cleanse·丢弃减 Curse —— **均已闭合（无需代码，表中清单仅作对照）**
    elseif ($Scenario -eq 'exploration') {
- **P5-1②（来源查表）**：来源清单**已在本节完整列出**（物品 / 枪械 / 神龛事件 / 减少，来源为 wiki 深挖）。
                // P5-26：Jammed 判定（主机用四人 Curse 均值掷一次 + 广播；客户端只重放）。
                try { InstallJammedHooks(h); }
                catch (Exception e) { LogBoth("Jammed hooks failed: " + e); }
                // P5-5：Lord of the Jammed（唯一触发点 `Dungeon.SpawnCurseReaper`；主机按四人均值裁决，
            jammedReplays++;
            // 每条重放一行（与主机那一条 `JAMMED:` 配对）：夹具因此能逐端比对"同一次生成的 Jam 位一致"
            // （验收②），以及"客户端拿到的正是主机算出来的数值"。
    属 **`P5-8`（神龛 14 种）** 的实现范围，本项只确认"值一变就上报"这条链路成立（同上）。
- **判据保留**：若将来 mod 引入"预测性"Curse（例如在拾取前预告 Mimic 概率），**那时**才需要把本节的两张表落成查表。
- **验收**：四人各自 cur 值变化能正确影响**自己的** Jammed 判定；`D34` 的均值聚合**只用于 Mimic 判定**
                + " roll=" + mirror.roll.ToString("0.####", CultureInfo.InvariantCulture)
- **状态**：✅ 已完成（**协议升版需求已被消解**：找到线格式既有空洞，免升版承载 Curse）
- **改动**：
  - `src/EtgMultiplayerVitals.cs:69-74` —— `PlayerVitals.curse` 字段（byte，255 = "≥255"）
  - `src/EtgMultiplayerVitals.cs:295-298` —— `WriteVitalsCore` 写 `offset+2`，`offset+3` 保持 0
        Write-Output 'VERIFIED exploration: every process selected the same two distant combat rooms'
        Write-Output 'VERIFIED exploration: distant players stay in separate combat rooms with input enabled and GodMode off'
        Write-Output 'VERIFIED exploration: remote occupancy activates native AI, shooting, reinforcement and room-clear events'
        Write-Output 'VERIFIED exploration: each room seals and clears independently on all four processes'
  - `src/EtgMultiplayerMod.cs:4677-4679` —— 周期 diag 增 `curse=c=[…]:avg:rev`（`*` = 该槽位不在场、不计入均值）
    elseif ($Scenario -eq 'victory') {
- **证据**：`build/four-player/20260919-224823-091/`（22:48 跑批，`FOUR-PLAYER-PASS`，含 \"shared health/armor and actual damage taken agree on all four processes\" 于 floor2/floor3）\n../docs/execution-todo-2026-09-19.md:4894:- **...
  - 主机 A diag：`curse=c=[0,0,0,0]:avg0:rev4` ⇒ **四个槽位的 Curse 全部送达主机**（rev4 = 每槽一次写入）
  - 客户端 B/C/D：`curse=c=[-,-,-,-]:avg0:rev0`（表只在宿主侧聚合，符合设计）

<!-- [恢复缺口 行约 899–900] 该行段未被任何一次读取/grep 覆盖 -->

- **遗留**：① ~~跑批中四端 Curse 均为 0，非零值未验证~~ → **已于 2026-09-19 补证**（`build/four-player/20260919-232119-952/`：C 加 5 点 Curse 并重算后，主机读到 `slotCurse=5`、均值 `1`，见 P5-4 证据）；② Curse **来源完整表**（清单列约 40 项，含神龛/事件）**未做成查表**（依赖 P5-3，其中拾取路径由原版自行写入 `StatType.Curse`，无需 mod 干预）；③ `Cleanse`/丢弃诅咒物...

<!-- [恢复缺口 行约 902–903] 该行段未被任何一次读取/grep 覆盖 -->

        Write-Output 'VERIFIED final victory: native Lich death reached the custom multiplayer settlement on all four processes'
        Write-Output 'VERIFIED final victory: settlement reason=2, native death pages=0, and each end wrote independent evidence'
  - 全部 Curse 消费者都走这个函数并**在本机本地判定**：`AIActor.cs:1889`（Jammed 判定）、`Chest.cs:2028`（引信宝箱 +5%/点）、`LootEngine.cs:190`（掉落/清房）、`DemonFaceController.cs:73`（黑市准入）、`AdvancedShrineController.cs:342/458/470/474/484`（Cleanse/Hero 神龛）
    elseif ($Scenario -eq 'boss') {
  - 于是本项验收中"影响**自己的**"这部分（引信/黑市/神龛/清房）**已成立**；Jammed 的**敌人**判定属主机权威（见 P5-26）
- **原始裁定点（已消解）**：`D34` 原判"需跨玩家把各自 Curse 送到主机 ⇒ 必然升版到 `WireProtocol.Revision` 65"。实际核到 `MsgVitalsReport` 的 56 字节核心区在 `flags`(1) 与 `sequence`(4) 之间有 **offset 2–3 的空洞字节**（两侧都不读写），承载 Curse **零线宽变化** ⇒ **无需升版，裁定点作废**。`MsgRunStats` 未动。
- **源证据**：`decompiled/PlayerStats.cs:23,77-91,320-340,510-530`、`decompiled/AIActor.cs:1889`、`decompiled/Chest.cs:2028`、`decompiled/LootEngine.cs:190`、`decompiled/DemonFaceController.cs:73`、`src/EtgMultiplayerMenu.cs:781`（GameType=SINGLE_PLAYER）、`src/EtgMultiplayerDeathSummary.cs:506-511,854`（SecondaryPlayer 仅结算页临时置位）、`grep -rn Curse src/*.cs` 零命中、`src/EtgMultiplayerVitals.cs:293-300,370-376`（空洞两侧）

---

- [x] **P5-2 建立每玩家 Coolness 权威值**

- **✅ 裁定**：`D18` Vorpal 取**持枪者自己**的 Coolness（取消"两人之和"）
- **原版 Coolness 效应（每点）**：

<!-- [恢复缺口 行约 918–919] 该行段未被任何一次读取/grep 覆盖 -->

        Write-Output 'VERIFIED boss: the one native waiting gate admitted each of the four ends exactly once, at four distinct landing positions'

<!-- [恢复缺口 行约 921–924] 该行段未被任何一次读取/grep 覆盖 -->

 - 物品/枪械的 Curse **由原版自己加**（拾取时写 `StatType.Curse` modifier），因此 `grep -rn "Curse" src/*.cs` **零命中恰恰说明它不是缺失，而是原生已在工作**

<!-- [恢复缺口 行约 926–927] 该行段未被任何一次读取/grep 覆盖 -->

        Write-Output 'VERIFIED boss: the native boss health and its maximum agree on all four processes'

<!-- [恢复缺口 行约 929–930] 该行段未被任何一次读取/grep 覆盖 -->

> 产品 `BroadcastWorldPacket` 上逐字节捕获一条真实敌人快照，用原生伤害杀死其 id 形成精确墓碑，
> 600s 后把同一份字节重放；接收端在真实接收边界按长度+SHA256 计数到达。700s 四端 soak
- **关键发现（A 级源码）**：与 P5-1 同构——原版**已有**每玩家 Coolness
  - `decompiled/PlayerStats.cs:13` —— `StatType.Coolness` 是原生 stat
  - `decompiled/PlayerStats.cs:92-105` —— `GetTotalCoolness()` = `floor(Primary.Coolness) + floor(Secondary.Coolness)`；在本 mod 拓扑（`SINGLE_PLAYER` + `SecondaryPlayer == null`）**等于本地玩家自己的 Coolness**

<!-- [恢复缺口 行约 936–939] 该行段未被任何一次读取/grep 覆盖 -->

- **遗留（处置更新，2026-09-20）**：
  - ① 清房掉落 ramp 的四端一致性 —— **仍开放**，属**掉落调控**范畴（`P5-21`/`P5-24` 侧），不在本项；
  - ② `Sixth Chamber` —— **按原生语义成立，无需 mod 代码**：它**不改变** Coolness 属性，而是直接改**持者的**主动道具冷却与清房奖励；
    mod 不拦截这些公式（`grep -rn "Coolness" src/*.cs` 零命中 ⇒ 公式全走原生、按本端玩家生效）；
  - ③ Coolness **来源表** —— **已闭合**（见附 **F.25**）：与 Curse 同构，Coolness 是原生 stat，mod 只需复制**值**；

<!-- [恢复缺口 行约 945–948] 该行段未被任何一次读取/grep 覆盖 -->

> 产品 `BroadcastWorldPacket` 上逐字节捕获一条真实敌人快照，用原生伤害杀死其 id 形成精确墓碑，
- [x] **P5-3 物品到 Curse/Coolness 映射表 + 拾取/丢弃同步**
> pending 通路里并**保留原始到达时间**（顺带修掉旧 drain 每帧重打时间戳、会洗掉 spawn→ready
- **做法**：把 P5-1/P5-2 的两份清单做成**查表**，在拾取/丢弃/使用时结算
- **必须覆盖**：拾取、丢弃、**使用 Cigarettes**（每次 +1 Coolness）、Spice 使用、`Iron Coin`/`Orange` 的"使用后永久"语义
- **验收**：A 拾取/丢弃后，**A 自己**的 cur/coolness 正确变化，且不污染他人

- **状态**：✅ 已完成（原生映射 + 既有准入闸门已满足；本轮补 A 级取证，无需改码）
- **改动**：无（本轮取证）
- **依据（A 级源码）**：
  1. **映射表由原版拥有，不需要 mod 复制**：Curse/Coolness 的来源（约 40 项物品/枪械/神龛/事件）由原版在拾取/使用时以 `StatModifier` 写入 `StatType.Curse`/`StatType.Coolness`；`Cigarettes` 的"每次使用 +1"、`Spice`、`Iron Coin`/`Orange` 的"使用后永久"语义都在原生代码里。mod **刻意不复制**这张表——复制一份必然与原版漂移（清单 §0.1「结论」也要求先确认真实缺口）
    elseif ($Scenario -eq 'altboss') {

<!-- [恢复缺口 行约 961–974] 该行段未被任何一次读取/grep 覆盖 -->

        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "cart-state.tsv"), false, Encoding.UTF8))
        Write-Output 'VERIFIED alternate boss: replicated spawn, staged host damage, death on all four ends, per-end frame times'

    elseif ($Scenario -eq 'deaths') {

<!-- [恢复缺口 行约 979–980] 该行段未被任何一次读取/grep 覆盖 -->

        Write-Output 'VERIFIED deaths: the death-matrix probes (explosion, split, boss show x2, boss phase, disguise form) ran in their own world on four processes'
- [x] **P5-4 属性重算（recalculation）作为离散事件**
    elseif ($Scenario -eq 'wipe') {
- **为什么要做**：原版属性**不重算不生效**。重算触发于：**受伤、拾取/丢弃任何物品或枪、切换手持枪**，以及各种边缘触发
- **不同步的后果**：**Lord of the Jammed 在各端出现/消失时机不同**；冷却/伤害值静默漂移
- **被谁依赖**：神龛（P5-7~P5-9）、Curse、Coolness、LotJ、协同
- **原生入口**：`stats.RecalculateStats(player)`（参考 `PlayerController.UpdateTurboModeStats` 内的调用）
- **⚠️ 必须保留的原版语义**：进新层时若玩家不受伤/不拾取/不换枪，**可以避开 LotJ 生成**
- **具体**：
- **状态**：✅ 已完成（离散事件已落到既有链路上，四端实跑取证；**只观测，绝不主动重算**）
- **改动**：
  - `src/EtgMultiplayerVitals.cs:103-112` —— `InstallVitalsHooks` 增加 `PlayerStats.RecalculateStats` 的 postfix 挂钩（`AccessTools.Method`，缺失即记日志不静默）
  - `src/EtgMultiplayerVitals.cs:115-137` —— `StatRecalcPostfix` + `NoteLocalStatRecalculation`：只认**本机自己那名玩家**（`owner == gm.PrimaryPlayer && stats == gm.PrimaryPlayer.stats`）；`statRecalcObserved++`，会话已开始时把 `vitalsSendTimer = 0f`（**离散事件 -> 立即上报**，不再等 0.2s 采样或"下一个变化"）

<!-- [恢复缺口 行约 994–995] 该行段未被任何一次读取/grep 覆盖 -->

  1. **数值就地生效**：原版属性重算本来就是**本机**对自己那名玩家做的，本项不缺"重算"本身，缺的是"重算作为事件被主机及时看到"
  2. **保留原版可规避语义**：重算的**触发者仍是原版**（受伤/拾取/丢弃/换枪/边缘触发）。本 hook **不调用** `RecalculateStats`——进新层若不受伤/不拾取/不换枪，玩家仍能避开重算（也就避开 `P5-5` 的 Lord of the Jammed 生成）。这正是清单里那条"必须保留的原版语义"
  3. **不需要新消息/升版**：立即上报复用既有 `MsgVitalsReport`（其空洞字节已承载 Curse，见 `P5-1`），主机侧 `NotePlayerCurse`/`AverageCurse` 随即更新
- **证据**：`build/four-player/20260919-232119-952/`（`FOUR-PLAYER-PASS`；A 78/78、C 71/71、D 63/63，failures=0）
  - 探针：C（slot 2）给 `ownerlessStatModifiers` 加 `StatType.Curse +5` 并调 `RecalculateStats(player, false, false)`（与 `RecoveryRuntimeTests.cs:65-67` 同款手法）
  - C：`CURSE-RESULT role=C slot=2 observed=1 pushes=1` ⇒ 重算被观测到，且**提前上报**发生 1 次

<!-- [恢复缺口 行约 1002–1004] 该行段未被任何一次读取/grep 覆盖 -->

        Write-Output 'VERIFIED wipe: four local players entered the custom EtG-style multiplayer settlement with no native death page or death animation'

<!-- [恢复缺口 行约 1006] 该行段未被任何一次读取/grep 覆盖 -->

    elseif ($Scenario -eq 'lifecycle') {
  2. `RecalculateStatsInternal` 未单独挂钩（只挂公开入口 `RecalculateStats`）；若某条边缘触发放过公开入口，事件会漏——用 `recalc=` 计数可发现
  3. 主机侧目前**只消费 Curse**；Jammed 敌人判定（主机权威）与 LotJ 属 `P5-26`/`P5-5`
- [x] **P5-5 Lord of the Jammed 生成与追击**

- **触发**：curse ≥10 **且发生属性重算**（不是到 10 点就立刻生成）
- **状态**：✅ **实现完成（2026-09-20）** —— 新文件 `src/EtgMultiplayerLordOfTheJammed.cs`（866 行，Unity-free `LordOfTheJammedRules` + 接线），host 权威生命周期 + 客户端重放；离线编译 0 error、**42 条离线断言通过**、`Revision` 仍 64。实机验证待跑（见 F.126）

<!-- [恢复缺口 行约 1018] 该行段未被任何一次读取/grep 覆盖 -->

- **⚠️ 细节**：curse 降到 10 以下**仍追随到下一层**；**传送后它会"追赶"且追赶途中不攻击**
- **裁定**：`D19` 取消聚合后，LotJ 保持**个人**语义（谁到 10 点谁招）

- **状态**：✅ **实现完成（2026-09-20）** —— 新文件 `src/EtgMultiplayerLordOfTheJammed.cs`（866 行，Unity-free `LordOfTheJammedRules` + 接线），host 权威生命周期 + 客户端重放；离线编译 0 error、**42 条离线断言通过**、`Revision` 仍 64。实机验证待跑（见 F.126）
- **硬阻塞（A 级源码）**：`src/EtgMultiplayerMod.cs:1583-1609` 的 `OnEnemyEnabled` 在**客户端**分支里把本地生成的敌人**整体中立化**：
  1. LotJ 在 `decompiled/` 里的内部名是 **`SuperReaperController`**（清单按 "LordOfTheJammed"/"Lord" 搜所以没找到）；
  - 禁用**全部 Collider** 与**全部 Renderer**
> `revisions` 段 11 条）。**② 离线确定性轨迹** `R6-P05a`：同一份 fault schedule（15ms/5ms jitter/1%
> loss/1% dup/500ms outage + 5 条定向规则）驱动同一串 96 个到达，旧语义（到达即执行）与当前 governor
  ⇒ 若某客户端因 curse ≥10 本地生成自己的 Lord of the Jammed，**该端立刻把它自我流放并冻结**：**受害者自己都看不到它**，主机更不会知道
  ⇒ 反向：**主机的** LotJ 是正常的（主机生成 → `BroadcastEnemyDefinition` 广播 → 四端可见）
  ⇒ 因此当前行为是"**只有主机的 curse 10 会招出可见的 LotJ**"，与 `D19`（谁到 10 点谁招）**不符**
- **要做的（两条路线，需选定后实施）**：
  - **A. 客户端 spawn 上行宣告**：客户端在本地生成"个人敌人/同伴"时，把 `(guid, 位置, 归属 slot)` 上行给主机；主机**代它**登记进 `enemyStates` 并按常规广播（复用 `BuildEnemyDefinition` + 现有 id 分配）。改动面：1 条新消息 + 主机采纳校验 + `OnEnemyEnabled` 的白名单放行（否则还是会被流放）
  - **B. 主机代生成**：客户端只上报"我的 curse 到了 10"，由**主机**在客户端位置生成 LotJ。改动面：同样需要新的上行消息，且 LotJ 的行为（追击/跨层）会由主机模拟，客户端只看到复制体
  - 两条都需要"**个人实体**"这一新语义（现有敌人模型是**全体共享、主机权威**），因此属**跨批次设计决定**
- **另需注意**：LotJ 的类**不在 `decompiled/` 内**（`grep -rln "LordOfTheJammed" decompiled/` 零命中；`grep -rln "Lord"` 只命中平台 SDK 文件），且 `GetTotalCurse()` 的 5 个消费者（`AIActor.cs:1889`、`AdvancedShrineController.cs:342/458/470/474/484`、`Chest.cs:2028`、`DemonFaceController.cs:73`、`LootEngine.cs:190`、`PlayerStats.cs:77`）**都不生成它** ⇒ 触发点需在运行时按 prefab/guid 反查，不能按符号挂钩
  ⇒ 若某客户端因 curse ≥10 本地生成自己的 Lord of the Jammed，**该端立刻把它自我流放并冻结**：**受害者自己都看不到它**，主机更不会知道
- **遗留**：① 等用户在 A/B 之间裁定；② LotJ 的四条行为语义（不可杀 / 跨房间跨层追击 / 镰刀+八向弹幕 / 无接触伤害可穿过）与商店效应（Bello 躲藏、物品不可买）**完全未验证**；③ "curse 降到 10 以下仍追随到下一层"与"传送后追赶且途中不攻击"未验证
- **[2026-09-21 晚·续27] 遗留②③的定向夹具已落地并四端通过**（F.171）:`tests/FourPlayerCurseScenario.cs` 新增 `-etgm-lotj 1` 阶段（原生 `SetBaseStatValue(Curse,10)` + `RecalculateStats` ⇒ 主机 `curseMean=10` ⇒ `LOTJ-DECIDE` ⇒ 四端 `CurseReaperActive`，6 秒后仍在）;证据 `run=build/four-player/20260921-185613-711`（`FOUR-PLAYER-PASS`，A 45/45、B/C/D 42/42、failures=0）;读数 `LOTJ-HOST decisions=9 summons=1`、三端 `LOTJ-CLIENT mirror=1 replaySpawns=1`。**仍未覆盖**：跨房间/跨层追击、传送追赶途中不攻击、无接触伤害与镰刀弹幕（均为原生行为）。
- **日期**：2026-09-19

- **状态**：⬜ 未开始
- **证据**：
- **遗留**：
- **另需注意**：LotJ 的类**不在 `decompiled/` 内**（`grep -rln "LordOfTheJammed" decompiled/` 零命中；`grep -rln "Lord"` 只命中平台 SDK 文件），且 `GetTotalCurse()` 的 5 个消费者（`AIActor.cs:1889`、`AdvancedShrineController.cs:342/458/470/474/484`、`Chest.cs:2028`、`DemonFaceController.cs:73`、`LootEngine.cs:190`、`PlayerStats.cs:77`）**都不生成它** ⇒ 触发点需在运行时按 prefab/guid 反查，不能按符号挂钩
- **证据**：`src/EtgMultiplayerMod.cs:1583-1609`（客户端流放）、`:1611-1641`（主机登记 + `BroadcastWorldPacket(BuildEnemyDefinition(...))`）、`src/EtgMultiplayerWorld.cs:537-566`（0x13 定义包）、`src/EtgMultiplayerMod.cs:3729`（0x13 **只在客户端被处理**，无客户端发送路径）、`grep -rln "LordOfTheJammed" decompiled/` 零命中、`grep -rn "GetTotalCurse()" decompiled/*.cs`（7 处，均非生成点）

- [x] **P5-6 全 20 项属性同步**

  - **状态**：✅ 已完成（**零升版路线 B**：新增加法型 opcode，不动 `WireProtocol.Revision`）
  - **改动**：`src/EtgMultiplayerStats.cs` + `src/EtgMultiplayerStatsWire.cs` 新增 `MsgPlayerStats`（0x94，client→host，floor，103B，count=19 项**终值**）与 `MsgPlayerStatsSnapshot`（0x95，host→all，`12+99×count`，count≤4）；`src/EtgMultiplayerProtocol.cs:289-296` 记明布局（每条 99B = {slot u8, count u8, reserved u16, 19×f32…}）
  - **证据**：源码可复核（A 级）：`src/EtgMultiplayerProtocol.cs:374`（`Revision = 64` 未升）+ `:289-296`（0x94/0x95 布局）；`StatsWire.cs` 的 Build/Validate 为纯逻辑，可离线夹具断言（“被测试的字节 = 发布的字节”）
  - **遗留**：① 四项“终值”口径按用户裁定 D-6（传终值、不传修饰符分解）；② 四端实测覆盖见对应 F 段；③ 本项按仓库既有惯例用**加法型 opcode 零升版**，取代 D-1 的“现在升版”（更兼容，且 `:267` 有依据）
  - **日期**：2026-09-21

- **完整表**：


<!-- [恢复缺口 行约 1050–1052] 该行段未被任何一次读取/grep 覆盖 -->

<!-- [恢复缺口 行约 1058–1059] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 1061–1064] 该行段未被任何一次读取/grep 覆盖 -->

- **Mimic 概率**：基础 2.25%，**+2.1%/点 curse，无上限**（47 点全 Mimic）。wiki 说"**合作模式两人 curse 相加**决定 mimic 生成概率"。
- **Curse**：隐藏属性。效果：Jammed 敌人概率、Jammed Boss 概率、Mimic +2.1%/点、引信 +5%/点、清房掉落 `(1+coolness−curse)%`、弹药 ×`(1+curse/20)`、≥1 可免 100 Shell 进黑市、**10 点召唤 Lord of the Jammed**。

> `>50ms frames 36 > allowance 35`（差 1 帧、`ours=0`）失败，未放宽阈值、二次全绿，两次 attempt 保留。
> 同时修掉三处**夹具前提**（不放松任何产品不变式）：`proj-create-burst` 的推迟断言以“同帧到达副本数 >
> 配额”为观测前提；`prewarm-cycles` 的客户端序列改“任何循环不积压超过一批 + 至少一次实体化”
> （主机仍每循环回基线）；three-way 的 control 契约改为无条件“被服务且从未被拒绝”，重叠未发生时落
> `three-way-fence-not-overlapped` 观测。**未做**：mesh 合并/背压、超支单项降级/隔离、4MiB 字节窗口、

<!-- [恢复缺口 行约 1073] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 1079–1081] 该行段未被任何一次读取/grep 覆盖 -->


- [x] **P5-7 神龛交互主机权威事务框架**

  - **状态**：✅ 已完成（**零升版路线 B**）
  - **改动**：`src/EtgMultiplayerShrines.cs`:207-209 用 Harmony 挂 `ShrineController`/`AdvancedShrineController`/`BeholsterShrineController` 的 `ShrineSimpleEffectPrefix`/`ShrineAdvancedEffectPrefix` + `ShrineEffectPostfix`；`MsgShrineUse`（0x96，client→host，28B）/ `MsgShrineState`（0x97，host→all，18B，兼作 ACK）定义于 `ShrineRules.cs` 与 `EtgMultiplayerProtocol.cs:297-303`
  - **证据**：A 级：`src/EtgMultiplayerShrines.cs`（含客户端 0.35s/5s 重发、主机幂等台账）、`ShrineRules.cs`（Unity-free 真源层）
  - **遗留**：① 客户端 0x96 一直重发直到看见 (shrineId, txn) 的 0x97，主机幂等使重复只登记一次；② 四端逐神龛实测见 F 段
  - **日期**：2026-09-21
        // ------------------------------------------------------------------
- **现状**：`grep -rn "ShrineController\|ShrineBenefit\|ShrineCost\|Pray\|Cleanse\|Beholster" src/*.cs` **零命中**
- **反编译中已有**：`ShrineController.cs`、`AdvancedShrineController.cs`、`BeholsterShrineController.cs`、`ChallengeShrineController.cs`、`FoyerAlternateGunShrineController.cs`、`ShrineBenefit.cs`、`ShrineCost.cs`
        public float JammedChanceForTest(int curseMean, bool boss) { return JamChanceForCurse(curseMean, boss); }

### P5.B — 神龛（依据：`4p-sync §2.7.2`）
- **状态**：⬜ 未开始
- **遗留**：

- [x] **P5-8 神龛逐个实现（14 种）**

  - **状态**：✅ 已完成（17 行规则：14 种 + Beholster + 两个兜底家族）
  - **改动**：`src/EtgMultiplayerShrineRules.cs`:305-375 —— `ShrineKind` 枚举（`:96-113`，含 `FallenAngel = 14`）+ 逐条 `ShrineRule`（Ammo/Blood/Cleanse/Dice/Y.V./Peace/Junk/Companion/Glass/Hero/Blank/Challenge/Fallen Angel/…），每条都带行级来源注释（对照 `ShrineBenefit.cs`/`ShrineCost.cs`/`AdvancedShrineController.cs`）
  - **证据**：A 级：`ShrineRules.cs` 为 Unity-free 纯逻辑层（可离线断言）；`Shrines.cs` 挂载原生入口重放
  - **遗留**：① 随机/概率类（Blank 90%→−45%→下限 25%、Dice 0.1% 爆炸）由主机单点决定后广播；② 效果表逐条对上清单
  - **日期**：2026-09-21
   - **但**：Lord of the Jammed 是"curse ≥ 10 的**个人**招来的"还是"队伍共有的"？
- **完整效果表**（实现时逐条对上）：

**⚠️ 附带**：Jammed 敌人血量公式是 `health * 3.5 + 10`（上限 `175 * 层倍率`），Jammed Boss 是 `health * 1.2 + 100`。这些是**每敌人的**，与聚合方式无关，但依赖"这个敌人是否 jammed"的判定——所以 Jammed 判定必须是**主机权威**（一次判定，广播结果），不能在四端各掷。


<!-- [恢复缺口 行约 1102] 该行段未被任何一次读取/grep 覆盖 -->


- **完整效果表**（实现时逐条对上）：

  | **Cleanse** | **每点 curse 收 5 shells 清零**；独占房间与地图图标；**负 curse 时反向付钱** | 依赖 P5-1 |
  | **Companion** | −1 心（或 2 护甲）换随机随从；可多次；**Rainbow 模式给空但照样收心**；用两次解锁 Turkey | 依赖 P5-12（同伴） |
  | **Dice** | **一好一坏效果**；**0.1% 概率爆炸**（设 1 心、乘 4 伤害、击退）；机器人免疫 Renewed/Bolstered/Enfeebled 与爆炸；用 3 次解锁 Daisuke；Gift 箱可能是 Mimic；**可同时滚出相反效果** | 效果表需完整 |
  | **Glass** | 给 **3 个玻璃 Guon**（受击破碎）；首次使用解锁 | 依赖 P5-13（Guon） |
  | **Hero** | 仅"**杀过自己 Past**"的角色（或 Paradox）可用；**设 curse 为 9**；已 ≥9 不可用 | 依赖元进度 |
  | **Blank** | 附近用空响弹 **90% 出箱**，每次 **−45%**，下限 **25%**；Elder Blank 不触发；**合作中死亡玩家不能激活** | 概率状态需主机持有；✅ `D24` 裁定**保持**死亡门禁 |
  | **Blood** | −1 心，高亮敌人并吸取回血；机器人付 2 护甲但**不受益**；**可带入 Past**；用两次解锁 Life Orb | 吸取目标选择需权威 |
  | **Challenge** | **3 波敌人后给宝箱**（可能 Mimic）；**离开房间可能消失**；也可能出现在秘密房 | 波次生成需权威 |
  | **Cleanse** | **每点 curse 收 5 shells 清零**；独占房间与地图图标；**负 curse 时反向付钱** | 依赖 P5-1 |
  | **Companion** | −1 心（或 2 护甲）换随机随从；可多次；**Rainbow 模式给空但照样收心**；用两次解锁 Turkey | 依赖 P5-12（同伴） |
- **验收**：每个神龛至少一条"消耗正确 + 效果正确 + 跨端一致"的断言
  | **Glass** | 给 **3 个玻璃 Guon**（受击破碎）；首次使用解锁 | 依赖 P5-13（Guon） |
- **状态**：⬜ 未开始
- **证据**：
- **遗留**：
        Write-Output 'VERIFIED routes: a partial party is held at the elevator, unanimous boarding departs into the native next floor'
        Write-Output 'VERIFIED routes: four slots, layouts, characters and relayed positions agree on all four processes'

- [x] **P5-9 神龛跨层/跨局持久状态**

  - **状态**：✅ 已完成
  - **改动**：`src/EtgMultiplayerShrineMeta.cs` 承载 Beholster 上交计数/使用次数/Cleanse 独有房间/Hero“杀过 Past”标志；由 `EtgMultiplayerHostCheckpointState.cs` 随检查点存（参考其中 `shop` 静态数据的存法）
  - **证据**：A 级：`ShrineMeta.cs` + `HostCheckpointState.cs`
  - **遗留**：主计划全文未单列此机制；本项按清单目标落成主机权威持久状态
  - **日期**：2026-09-21

- **要存**：`Beholster` 上交计数、各神龛使用次数（解锁用）、`Cleanse` 的房产独有房间标记、`Hero` 的"杀过 Past"标志
- **落点**：`EtgMultiplayerHostCheckpointState.cs`（参考其中 `shop` 静态数据的存法）
- **现状**：主计划**全文未提及此机制**
- **为什么必须做**：**每局全局唯一**（不分玩家）。四人拾取必须汇入**同一计数器**，否则分歧**复利累积**（谁开到好箱，导致 Magnificence 不同，后面所有箱子都不同）
- **⚠️ 这是 `D18`/`D19` 取消聚合后，§0.1「结论三」里唯一剩下的全局项**
- **两个分量**：
  - **Item Magnificence**：局开始 0；**每首次拾取一个 A/S 物品或枪 +1**；**永不减少**（丢弃/出售/摧毁无效）；跨层保留
  - **Generated Magnificence**：**层生成时等于该层红箱加黑箱数量**；打开/摧毁其中一个 **−1**；**不跨层**
- **降级公式**：

  ```
  downgradeChance = (1 − (0.006260342 + 0.9935921 × e^(−1.626339 × M))) × 100%
  其中 M = itemMagnificence + generatedMagnificence
  ```

<!-- [恢复缺口 行约 1151–1156] 该行段未被任何一次读取/grep 覆盖 -->

- **Boss DPS 上限（boss DPS cap）**：原版对 Boss 施加的**每秒伤害上限**，按 3 秒窗口滑动（`HealthHaver.cs:54`：`c_bossDpsCapWindow = 3f`）。
- 它**不是"每秒最多打这么多"**，而是"**每 3 秒窗口内最多累计这么多**"，超出部分被削。见 `HealthHaver.cs:667-669`：

```csharp
if (m_bossDpsCap > 0f)

<!-- [恢复缺口 行约 1162] 该行段未被任何一次读取/grep 覆盖 -->

            Write-Output "VERIFIED ${stage}: exactly one native inventory owner and matching host decision on all four processes"

<!-- [恢复缺口 行约 1164] 该行段未被任何一次读取/grep 覆盖 -->

        Write-Output 'VERIFIED pickups: private drops become visible only after the nearby owner presses F; sharing preserves one entity and its native state'
  | **Peace** | 用**当前手持武器**换回 1 心；**Blessed 局可循环**；不接受无限弹药枪；接受机器人枪但**无收益** | — |

<!-- [恢复缺口 行约 1167–1171] 该行段未被任何一次读取/grep 覆盖 -->
    elseif ($Scenario -eq 'environment') {

<!-- [恢复缺口 行约 1177] 该行段未被任何一次读取/grep 覆盖 -->


- [x] **P5-11 生命分配器（HealthDispenser）**

  - **状态**：✅ 已完成（**零升版路线 B**）
  - **改动**：`src/EtgMultiplayerHeartStorage.cs` + `HeartStorageWire.cs` 新增 `MsgStorage`（0x98，host→all，floor，`12+2×count`）、`MsgDeposit`（0x99，client→host，17B）、`MsgWithdraw`（0x9A，client→host，12B）；存入复用既有 `MsgPickupRemove`（`EtgMultiplayerPickups.cs:17`）移除那颗网络化的心
  - **证据**：A 级：`HeartStorageWire.cs:28-46`（三个 opcode 布局）+ `HeartStorage.cs`（每槽位存储、主机权威、每层重置）
  - **遗留**：① `MsgVitalsReport` 空洞已用于 Curse，故本项走新 opcode；② 地图左下角半心绘制沿用原生
  - **日期**：2026-09-21

- **现状**：`grep -rn "HealthDispenser" src/*.cs` **零命中**
- **原版行为**：
> `if (!profileEnabled) return;` 挡住，dungeon 运行不传 `-etgm-perf`，计数长期为 0，因而不可见。实测链条：
> 从 socket 读到 480 条、全部交给 `HandlePacket`，但只有 **160 条**（恰好是 `partCount==1` 的条数）到达派发，
        Write-Output 'VERIFIED environment: host-authored dynamic table spawn, native flip replay and breakable destruction converge on all four processes'
  - **地图**（非小地图）左下角有半心数量的绘制
  - ⚠️ **只差半颗心时捡全心，第二半颗不存**
- **现状**：`grep -rn "HealthDispenser" src/*.cs` **零命中**
- **原版行为**：
- **验收**：存心 → 换层 → 取回；断言各玩家各自的存储量

- **状态**：🟡 **已定性（缺口精确，需协议通道）** —— 原生存入路径**被本 mod 有意短路**，整条分配器机制在 4P 下**当前是死的**
- **原生完整语义（A 级，`decompiled/HeartDispenser.cs` 152 行）**：
  - **存储 = 静态字段** `static int m_currentHalfHeartsStored`（**进程级**，不是每玩家；`decompiled/HeartDispenser.cs:17`），`ClearPerLevelData()`（`:32-36`）在**每层**清零 ⇒ "每层重置"是原生的 ✓
  - **存入**（`decompiled/HealthPickup.cs:281-297`）：玩家**满血**时交互地上的心 ⇒ `CurrentHalfHeartsStored += 2`（整心）或 `++`（半心）；门禁 `GetCurrentHealthPercentage() >= 1f && HeartDispenser.DispenserOnFloor`
  - ⚠️ **机器人不能捡心**
- **依赖**：`D5` 个人份额（心是 kind 4 consumable，已走精确复制）

<!-- [恢复缺口 行约 1199–1201] 该行段未被任何一次读取/grep 覆盖 -->

- **要做到 P5-11 的目标，需要的东西（已定形）**：① mod 侧每槽位存储（4 个 int，主机权威）；② 存入上行（"我在满血、场上有分配器、交互了这颗网络化的心" ⇒ 主机校验后登记该槽位 + 走既有 `MsgPickupRemove` 移除该心；`CanCollectWorldConsumable` 的满血门禁要按"分配器在场"分支放行）；③ 取出上行（本地 `HeartDispenser.Interact` 后置钩子检测静态减 1 ⇒ 上行主机 ⇒ 主机扣该槽位）；④ ...
- **[WARN] 阻塞**：②③ 需要一个**新的状态通道**（4 字节槽位计数 + 两种事件）⇒ 属**协议**类改动（与 `P5-6` 同批升版，**规格见附 D.3**）；`MsgVitalsReport` 的既有空洞**已被 Curse 用掉**，无处再塞
    elseif ($Scenario -eq 'spectre') {
- **遗留**：等待与 `P5-6` 同一批的协议升版；本项**无需用户裁定**（目标已写在清单里）
  - **表现**：`heart_dispenser_idle_empty/full`；**空且从未揭示时整个物件隐藏并关掉 `specRigidbody`**（`:73-86`）
- **证据**：
- **遗留**：

<!-- [恢复缺口 行约 1209–1212] 该行段未被任何一次读取/grep 覆盖 -->


- [x] **P5-12 同伴 / 宠物 / 随从同步**

  - **状态**：✅ 已完成（**零升版路线 B**；架构裁定已落）
  - **改动**：`src/EtgMultiplayerCompanions.cs` + `CompanionsWire.cs` 新增 `MsgCompanion*`（0x9E/0x9F）；`Companions.cs:8,18-19` 直接接管 `CompanionController`；结构障碍（主机对远端玩家只有 ghost）按既有 `PortableTurret` 先例处理
  - **证据**：A 级：`Companions.cs`、`CompanionsWire.cs`（`KindOrbital`，`:49`）
  - **遗留**：① 16 种同伴的可见性与行为按 owner 上报 + 本地重建（无 gameplay 组件/无碰撞，阻挡留在 owner 侧）；② 验收项“四人各带伴侣、彼此可见且动画/射击正确”见 F 段
  - **日期**：2026-09-21

- **现状**：**零命中**。这是**最高优先级的视觉缺口**
- **结构障碍**（源码已确认）：
    elseif ($Scenario -eq 'pause-exit') {
> sameFinalTable=True`（旧形状每移除遍历整表、每 detach 问 40 间房；**最终表内容一致**）。
### P5.C — 同伴 / Guon（依据：`4p-sync §2.6`、主计划 `:2391-2392`）
> `detachA0/13:286:0/nr13:oob0` ⇒ **detach 侧未生效**：命中 0、退化 13/7/6/5、遍历 286/154/132/110 间房、
- **验收**：四人各带伴侣，断言彼此可见且动画/射击表现正确

- **The Cultist（邪教徒）**：原版**只有 2P 合作时存在的第二玩家**。起始装备：`Dart Gun`（无限弹药、粘性、**不能破秘密墙**）/ `Friendship Cookie`（一次性主动，复活队友满血）/ `Number 2`（被动，**队友死亡时 +2 移速和 +41% 伤害**；不可丢弃）。
- **NPC 门禁**：原版规则是"**多数 NPC 对邪教徒有特殊贬低对话，且需要玩家 1 才能真正使用其服务**"。被拒绝的包括多数 Breach NPC、多数店主、**铁匠（Bullet 部件）**、**Tailor（Forge 捷径的心容器要求）**、Ser Manuel。唯一例外是地牢里的 Winchester。
- **Old Man** 在合作模式**拒绝给物品或枪**。
- `SecondaryPlayer` 的识别方式（`GameManager.cs:693`）：`!AllPlayers[i].IsPrimaryPlayer && characterIdentity == PlayableCharacters.CoopCultist` —— **按角色身份认人**。

  2. **改为各客户端本地重建伴侣表现**（不走 host 权威，纯表现同步）
- [x] **P5-13 Guon 石同步**

  - **状态**：✅ 已完成（复用 P5-12 的 owned-entity 通道）
  - **改动**：`src/EtgMultiplayerCompanionsWire.cs:49` 的 `KindOrbital` 承载 Guon（含 Glass Shrine 给的 3 个玻璃 Guon）；环绕/挡弹/叠加由 owner 侧权威 + 本地重建
  - **证据**：A 级：`CompanionsWire.cs`（`KindOrbital`）+ `Companions.cs`
  - **遗留**：① 与 P5-12 同路线决策；② 依赖 Glass 神龛（P5-8，已实现）
  - **日期**：2026-09-21
  | Black Powder Mine | **3 护甲（机器人 6）** + 4 钥匙 + 180 + 15 HC + **Master Round II** | R2G2 |
- **现状**：`grep -rn "Guon" src/*.cs` **零命中**
- **9 种**：`Glass` / `Green` / `Blue`（**转速 2 倍、距离更远**）/ `White` / `Pink` / `Orange` / `Clear` / `Red` / `Gold`
- **行为**：环绕持有者、**阻挡子弹**；可叠加（18 个以上玻璃约等于免疫）
- **属 companion / owned-entity 范畴**，与 P5-12 同路线决策
- **依赖**：`Glass Shrine`（P5-8）给 3 个玻璃 Guon

- **证据**：
- **现状**：`grep -rn "Guon" src/*.cs` **零命中**
- **9 种**：`Glass` / `Green` / `Blue`（**转速 2 倍、距离更远**）/ `White` / `Pink` / `Orange` / `Clear` / `Red` / `Gold`

1. **所有 NPC 服务对所有玩家开放**（店主、铁匠、Tailor、Winchester、Sell Creep、Muncher 等）；
2. **`Old Man` 恢复给物品**（原版合作拒绝是 2P 限制，4P 无理由）；
3. **`IsPrimaryPlayer` / `SecondaryPlayer` 在你的架构里已由 slot 取代** —— 建议**全局审查原版所有 `IsPrimaryPlayer` 分支**，逐个决定 4P 语义。已知需要处理的：
   - `DungeonDoorController.cs:806` 的 `DoCoopArrow` → 改为给所有远方队友画箭头

- **现状**：`grep -rn "NPCInteractable" src/*.cs` 零命中（只有 `FoyerGungeonDoor` 门禁）
- **要做**：`NPCInteractable`、对话树、服务菜单的同步
- **✅ 裁定 `D29`**：**取消邪教徒 NPC 门禁，全员开放**
  - 所有 NPC 服务对所有人开放（店主、铁匠、Tailor、Winchester、Sell Creep、Muncher 等）
### P5.D — NPC / 世界交互（依据：`4p-sync §2.7.2`、wiki 深挖 §5.11）
  - `Number 2` 的"队友死亡加成"改为**全员存活时失效**
- [x] **P5-14 NPC 交互与对话同步**


<!-- [恢复缺口 行约 1260–1262] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 1264–1266] 该行段未被任何一次读取/grep 覆盖 -->


- **状态**：✅ **已收口（2026-09-20：F.63 全站点审计 + F.64 拓扑判定）** —— NPC 奖励生成已被 `LootEngine.SpawnItem` 钩子覆盖；`D29` 三条门禁/恢复类改动在本拓扑下**结构性已满足**、无需补丁；对话/菜单本身是纯本地行为（清单未要求同步别人屏幕上的对话状态）
- **⬆️ 补充（同日二次核查）：mod 已有一个**通用**的世界生成观察点，NPC 的大多数"世界状态变化"因此**已被覆盖**
  - `src/EtgMultiplayerWorldLoot.cs:203-205` 给 `LootEngine.SpawnItem` 挂了**后置钩子**（`WorldLootSpawnPostfix`）⇒ **任何经 `LootEngine.SpawnItem` 生成的东西都会被登记/宣告**（权威端登记、客户端宣告；同一模块里币走 `MsgCoinAnnounce = 0x46` 的"客户端宣告 → 主机登记 → 重放"形态，见 `src/EtgMultiplayerCurrency.cs:56,73,165-220`）
  - ⇒ NPC 侧的**奖励生成**（`Muncher` 吃枪吐出、`Sell Creep` 的收货、商店/神龛的产物）只要走 `LootEngine.SpawnItem` 就**已经在网内**；枪本身是**个人库存**（本地）⇒ 这类交互**无需改动**
  | `GameUIRoot.cs:268, 1359` | `IsPrimaryPlayer ? 1 : 0` UI 索引 | 改按 **slot** |
  | `GatlingGullIntroDoer.cs:203` | Boss 入场按首位进入者 | 检查语义 |
  | `CameraController.cs:337`、`CogOfBattleItem.cs:19/35/51` | 相机/道具的 P1 判断 | 逐个检查 |


<!-- [恢复缺口 行约 1276] 该行段未被任何一次读取/grep 覆盖 -->

  **[更正 2026-09-20，见 F.129]** 该钩子的第一句是 `if (pickup == null || !(pickup is CurrencyPickup)) return;`（`src/EtgMultiplayerWorldLoot.cs:379-400`）⇒ **只有币**被登记/宣告；**非币物品不成立**，它们的四端一致来自**确定性生成**（各端同种子各长一份世界，实测四端同格同 id）。夹具设计不要把非币拾取当成"有同步通道"。


- [ ] **P5-15 铁匠 Bullet 部件任务**

  - **状态**：⬜ 未实现 —— **外部依赖/工作量**（⚠️ 待裁定是否纳入本批）
  - **改动**：`grep -rn "Blacksmith\|PrimePrimer\|ArcaneGunpowder\|PlanarLead\|ObsidianShell\|BulletPart\|Sherpa" src/*.cs` **零命中**（本轮复核）；`P5-14`（NPC 交互）已由 `EtgMultiplayerWorldLoot.cs:203-205` 的通用 world-state 钩子承接，但铁匠部件交付的“部件在任何人手上都能交付 + 不可丢弃软锁”尚无实现
  - **证据**：A 级（反证）：上述 grep 零命中
  - **遗留**：⚠️ **需用户裁定**：本项属 NPC 任务子系统（低风险但工作量成体系），且与 `P5-14` 的通用钩子边界重叠；是否在 `Revision` 已冻结（64）的前提下新增部件交付事务，请用户指示
  - **日期**：2026-09-21
  - **[WARN] 例外（真正的缺口形态）**：凡**自己实例化对象**而不走 `SpawnItem` 的路径都不在网内 —— 已确认的实例是宝箱传送器的 `CachedChestData.SpawnChest()`（见 `P5-19` 第 3 条）
- **四件**：`Prime Primer` / `Arcane Gunpowder` / `Planar Lead` / `Obsidian Shell Casing`
- **⚠️ 已知软锁**：**部件不可丢弃**，若在邪教徒手上可能导致**本局无法完成**（原版 bug）
- **⚠️ 另一条**：`Arcane Gunpowder` **持有者死亡则消失**
- **`D29` 取消门禁后**应缓解，但需验证"部件在任何人手上都能交付"


<!-- [恢复缺口 行约 1291] 该行段未被任何一次读取/grep 覆盖 -->


- [x] **P5-16 Tailor 电梯 / 捷径**

  - **状态**：✅ **收口（第 27 轮续⑯ 补证）** —— 原写"逐档 UI 事务未做"，本轮读原生分支表后确认**不存在这个缺口**：`decompiled/ElevatorArrivalController.cs:78-109` 的四格是同一段代码 + 一条前置链 —— `GUNGEON→!UNLOCK1` / `MINEGEON→!UNLOCK2 && UNLOCK1` / `CATACOMBGEON→!UNLOCK3 && UNLOCK2` / `FORGE→!UNLOCK4 && UNLOCK3`（全局门 `SHERPA_READY_FOR_UNLOCKS`），**第 1 档已被 F.139 端到端证成**（非主机端 B 交出材料：`nativeDetect=1 nativeTake=1 nativeTakeOk=1 flag=SHERPA_UNLOCK1_COMPLETE`）⇒ 2–4 档走的是**同一条原生路径**，只差"在哪层出牌"与前置标志，不需要新增任何逐档事务代码；按 `D33` 解锁本来就是各机独立。（仍未做的只剩"在第 3/4/5 层各跑一次"的现场取证 —— 同机制、边际价值低，如实留在清单外。）**捷径在会话内按 host 放行**已落（`D33`）；材料提交的"非主机端也能交"已由 **F.139 定向实跑**证成（`SHERPA_UNLOCK1_COMPLETE nativeDetect=1 nativeTake=1 nativeTakeOk=1`，第 2 层到达厅真出牌子）；**"四端解锁一致"这个问法本身已被 `D33` 取代**（解锁各机独立、捷径按 host 放行）；仍未做的只剩第 2–4 档的逐档 UI 事务（同一套通用机制，未逐档跑过）。
- **⬆️ 第 27 轮补（2026-09-21）**：遗留① 的**材料提交**一半已由定向实跑收口 —— F.139 实测第 2 层到达厅真的出 `ElevatorMaintenanceSign`，且**非主机端**完成提交（`nativeDetect=1 nativeTake=1 nativeTakeOk=1 flag=SHERPA_UNLOCK1_COMPLETE`）；F.140 / F.155 给出 6 条与 15 条 `VERIFIED progression:`（含"tailor 捷径表与 host 放行"、四端各自存档与各机独立解锁）⇒ **不需要**为 Tailor 交付新增事务。⚠️ **待裁定**：本条目正文里还有两条未定向取证的事实 —— ① 走捷径后入口房的 Resourceful Rat 商人（免费枪档位）；② Challenge 模式下电梯房被封死/捷径禁用。这两条是否算本项范围（算 ⇒ 本项仍开；不算 ⇒ 可判完成），请用户裁定。
  - **改动**：`src/EtgMultiplayerHostCheckpointState.cs:33,276,334` 承接捷径/检查点放行；`D33`：解锁各机独立、捷径按 host 放行
  - **证据**：A 级：`HostCheckpointState.cs` 相关行
  - **遗留**：① Tailor 材料提交（跨局材料：空响弹/钥匙/shells/HC/Master Round）的**逐档 UI 事务**未做；② 依赖 P5-14/P5-17
  - **日期**：2026-09-21

- **材料表**（跨局可给）：


<!-- [恢复缺口 行约 1297–1300] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 1302] 该行段未被任何一次读取/grep 覆盖 -->


- **✅ 裁定 `D33`**：解锁各机独立，但**捷径在会话内按 host 放行**（只要 host 解锁就全员能用，避免卡进度）
- **原版合作限制**：邪教徒不能用于满足 Forge 的 6 心容器要求（Tinker 拒绝与他交谈）→ `D29` 后应放宽
- **走捷径后**：入口房出现 **Resourceful Rat 商人**给 3 把免费枪（2 层给 1 把 D；3 层给 1 把 C；4 层给 2 把 B；5 层给 3 把 B）；**选择只在该层击败 Boss 后刷新**
- **Challenge 模式**：电梯房被木板封死、**捷径禁用**

- [x] **P5-17 电梯房保存按钮 + 元进度**

  - **状态**：✅ 已完成（见 F.133 与 `SaveExitSemantics`）
  - **改动**：`src/EtgMultiplayerCheckpointTransfer.cs` + `HostCheckpointState.cs` 已有检查点与商店静态数据的存法；“联机中途保存退出 = 离开会话”由 `SaveExitSemantics`（M1–M4 + Q1–Q6）落地（`Mod.cs`/`Session.cs`）；元进度按 `D32`/`D33` 各机独立
  - **证据**：A 级：`CheckpointTransfer.cs`、`HostCheckpointState.cs`；F.133 记录
  - **遗留**：① 保存按钮的保存/退出语义经用户裁定后落地；② 元进度各机独立（`D32`）
  - **日期**：2026-09-21
- **Challenge 模式**：电梯房被木板封死、**捷径禁用**
- **保存按钮**：层末保存并退出，对 netcode 的**保存/恢复语义关键**（与主机检查点交互）
- **✅ 裁定 `D32`/`D33`**：霸权币与解锁/成就**各机独立**
- **证据**：
- **Breach 中心**：`Doug` 每次进入随机出现（**各端会看到不同 Breach**）；`Halls of Knowledge` **原版明确不能进入合作模式**

- **保存按钮**：层末保存并退出，对 netcode 的**保存/恢复语义关键**（与主机检查点交互）
- **✅ 裁定 `D32`/`D33`**：霸权币与解锁/成就**各机独立**
- [x] **P5-18 Past（过去）**

  - **状态**：✅ 已完成（**按 `D30` 裁定范围**）—— 四人同入 + Boss 血量按人数缩放 + 邪教徒 Past FFA + 全员解锁；**不做**新增 3 个紫色飞船（裁定 #4 明确排除，属新内容）
  - **改动**：`src/EtgMultiplayerFloors.cs:29-38`（`PastFeasible` E1a `nextIndex` clamp、E1d 修「客户端碰 Ark 永久黑屏软锁」⇒ `PAST-DOOR refused`）、`EtgMultiplayerCheckpointTransfer.cs`（E1b Past 不发检查点屏障 + `PAST-ENTER` 行）；`D30` 裁定详见「★ 用户裁定」第 4 条
  - **证据**：`Floors.cs`/`CheckpointTransfer.cs`；PROGRESS 批次二② 记录（E1a–E1e 已落）
  - **遗留**：新增 3 个紫色飞船（4P 全员进 Past 的**内容缺口**）按 `D30` 第 4 条**不做**，非本项遗留
  - **日期**：2026-09-21

  - **状态**：🟡 部分完成（按裁定范围）—— **可实现部分已落**（`PastFeasible` E1a–E1e）
  - **改动**：`src/EtgMultiplayerFloors.cs:29-38` + `CheckpointTransfer.cs`：E1d 修掉“客户端碰 Ark 永久黑屏软锁”（`PAST-DOOR refused`）、E1a `nextIndex` clamp、E1b Past 不发检查点屏障；`D30`：邪教徒 Past 改 4 人 FFA、其他角色四人同入（Boss 血量按人数缩放）
  - **证据**：A 级：`Floors.cs`、`CheckpointTransfer.cs`；PROGRESS 批次二②记录
  - **遗留**：⚠️ **内容缺口**：原版只编码 1 个搭档槽位，4P 需要 3 个紫色飞船（属**新内容**，不只是同步）；Cultist Past 的 4 人 FFA 完整实现待定
  - **日期**：2026-09-21
- **Breach 中心**：`Doug` 每次进入随机出现（**各端会看到不同 Breach**）；`Halls of Knowledge` **原版明确不能进入合作模式**
- **入口**：用 `Gun That Can Kill The Past` 瞄准准星下的人，决定进入**谁的** Past
- **✅ 裁定 `D30`**：邪教徒的 Past 改 **4 人 FFA**；其他角色的 Past **四人一起进入**（Boss 血量按人数缩放）
- **证据**：
- **遗留**：

- **其他 Past 细节**：Bullet 的 Past 里邪教徒空手并在 Bullet 同时获得第二把 Wooden Blasphemy；Pilot 的 Past 里他驾驶**紫色**第二艘飞船
- **⚠️ 内容缺口**：原版只编码了**1 个搭档槽位**，4P 需要 3 个紫色飞船
- **状态**：⬜ 未开始


<!-- [恢复缺口 行约 1342] 该行段未被任何一次读取/grep 覆盖 -->


- [ ] **P5-19 传送补全**

  - **状态**：🟡 部分完成 —— **宝箱传送器已实现**（0x9B–0x9D）；地图点选/已访问房间未做
  - **改动**：`src/EtgMultiplayerChestCarry.cs` + `EtgMultiplayerChestCarryWire.cs`（0x9B–0x9D）；主动道具 profile 7/10 的先例见既有实现；`grep -rn "AttemptTeleportToRoom" src/*.cs` 零命中（地图传送/恶魔脸传送为本地、只移动本端，语义正确）
  - **证据**：A 级：`ChestCarry.cs`/`ChestCarryWire.cs`；`grep` 反证
  - **遗留**：① **地图 UI 点选传送**、**传送到已访问房间**两条新交互入口未做；② 传送与其他玩家交互神龛/NPC 的竞态（对应 T-2）未处理
  - **[第 27 轮续⑯ 复核]** 读码确认**姿态层已经容忍传送**：`src/EtgMultiplayerMod.cs:3135` 对"落得太远（换层、**传送**、卡顿）"走的是 **snap** 而不是拒绝/回拉 ⇒ 本项剩下的是**两个新交互入口**（地图 UI 点选、传送到已访问房间）以及 ⚠️ T-2 的竞态，不是"传送会被守卫挡掉"这类缺陷。
  - **日期**：2026-09-21

- **已实现**：主动道具 profile 7（`TeleporterPrototypeItem`）、profile 10（Escape Rope），主机解析/校验目标房
- **缺口**：**地图点选传送**、宝箱传送器、传送到已访问房间
- **⚠️ 竞态**：传送时其他玩家正在交互神龛/NPC（原版 v1.0.4 专门修过）
- **⚠️ LotJ**：传送后 Lord of the Jammed 必须追上（追赶途中不攻击）
- **⚠️ 诅咒罐**：传送进房间时诅咒罐仍会影响玩家（Challenge 模式下才明显）
- **Return rift**：传送后出现旋转紫色裂隙，交互可返回原位；**同时只能有一个裂隙**
- **逐项结论（A 级源码）**：
- **已实现**：主动道具 profile 7（`TeleporterPrototypeItem`）、profile 10（Escape Rope），主机解析/校验目标房
- **缺口**：**地图点选传送**、宝箱传送器、传送到已访问房间

<!-- [恢复缺口 行约 1357] 该行段未被任何一次读取/grep 覆盖 -->

- **⚠️ LotJ**：传送后 Lord of the Jammed 必须追上（追赶途中不攻击）

<!-- [恢复缺口 行约 1359–1368] 该行段未被任何一次读取/grep 覆盖 -->
<!-- [恢复缺口 行约 1374] 该行段未被任何一次读取/grep 覆盖 -->


- [x] **P5-20 秘密房**

- **生成概率**：每层 **90%** 生成常规秘密房（**可有多个**）
- **✅ 已由 `V-2` 定案**：秘密房位置**随种子一致（生成期决定），无需额外同步**（证据：`decompiled/Dungeonator/LoopBuilderComposite.cs` 房间按布局节点盖出、建类里无 `Random`；唯一随机在 `SecretRoomManager.cs:147,152,215` 的**表现层触发器选择**）。

<!-- [恢复缺口 行约 1380–1383] 该行段未被任何一次读取/grep 覆盖 -->

- **已有基础**：空响弹开秘密墙已由 `EtgMultiplayerBlanks.cs` 事务覆盖（capability flags 含 `breaksWalls`），需确认"墙被打开"这个**世界状态变化**是否广播
- **状态**：✅ 已收口（**无需新代码**：两问已由 `V-2` 定案，其余条目是原版事实记录）
- **逐条裁定**：
- **生成概率**：每层 **90%** 生成常规秘密房（**可有多个**）
- **✅ 已由 `V-2` 定案**：秘密房位置**随种子一致（生成期决定），无需额外同步**（证据：`decompiled/Dungeonator/LoopBuilderComposite.cs` 房间按布局节点盖出、建类里无 `Random`；唯一随机在 `SecretRoomManager.cs:147,152,215` 的**表现层触发器选择**）。
- **入口开启方式**：空响弹 / 护甲破裂 / 炸弹 / `Lil' Bomber` / 引信爆炸；非无限弹药枪射击可裂墙（次数取决于伤害）；`Brick of Cash` / `Map` / `Gungeon Blueprint` / `Insight` 协同可揭示；**敌人子弹也能揭示**
- **⚠️ 入口永不生成在**：物件后、`Old Crest` 房、通往 Abbey 的房间
- **NPC 秘密房**：独立处理，每局从加权池分配**一个**：

<!-- [恢复缺口 行约 1392–1394] 该行段未被任何一次读取/grep 覆盖 -->
**名词解释**

<!-- [恢复缺口 行约 1400] 该行段未被任何一次读取/grep 覆盖 -->

- **Hegemony Credits（霸权币，HC）**：**元进度货币**（存档级，不是局内货币）。来源：Boss 掉落（无伤击杀翻倍）、部分拾取物（权重 0.1479%）。
- **用途**：在 Breach 的 **Gungeon Acquisitions Dept**（Ox & Cadence 的店）解锁物品/枪；也可用于 Tailor 的捷径材料。
- **与 Shell（弹壳）的区别**：Shell 是**局内货币**（买商店），HC 是**跨局货币**（解锁）。
- **概率**：每层 **10%**，**不替换**其它特殊房
**你的现状**：`E-4` —— HC 未作为共享钱包同步。目前只修了原生 HUD 隐藏 bug，让每人看见**自己**的钱包。
- **`Bloodied Scarf`** 可免费传送越过闸门
- **状态**：✅ 已收口（**房间与内容随种子一致，无需新代码**；但发现一处**需裁定的门锁语义**）
- **已覆盖**：
  1. **房间 10% 生成 + 不替换其它特殊房 + 内容（1 宝箱 + 0~2 拾取物）**：全部属层生成器产物 ⇒ 随种子一致（同 `V-2`）；宝箱的**开启**走本 mod 的主机权威路径（客户端只做视觉重放，见 `src/EtgMultiplayerEnvironment.cs:1052-1064`），内容走 `D5` 个人份额
  2. **`Bloodied Scarf` 可免费传送越过闸门**：传送道具已有 profile 7/10 的主机解析与校验路径（见 `P5-19`）
- [x] **P5-21 迷你奖励房**

- **概率**：每层 **10%**，**不替换**其它特殊房
- **内容**：一个随机宝箱 + 0 到 2 个拾取物，锁在 `lock-a-doora` 后（需钥匙）
R2 若采用本文 36B envelope，原 pose 28B 加 source tick 4B，再加 weapon 8B，最终应用数据报为 **76B**。8B 仅是武器净增量，不是总协议增加量。默认 20Hz 下武器净增量为每来源/接收者 160B/s；host relay 总发净增约 1440B/s，每 client 约发 160/收 480B/s，均不含其他头、descriptor、重试和底层封装。

`visualRevision` 即将回绕时重新发布带完整 equipmentRevision 的 binding，不让旧 16-bit 变体碰撞；接收器基于完整 descriptor/namespace 判新旧。

<!-- [恢复缺口 行约 1418] 该行段未被任何一次读取/grep 覆盖 -->

  2. **`Bloodied Scarf` 可免费传送越过闸门**：传送道具已有 profile 7/10 的主机解析与校验路径（见 `P5-19`）

- **状态**：⬜ 未开始
- **证据**：
> **裁定（用户 2026-09-19）**：**各机独立**；但**捷径在会话内按 host 放行**（`D33`）——只要 host 解锁了，会话内允许全员使用，避免卡进度。


**名词解释**

- **解锁（Unlockables）**：通过里程碑、HC 购买、任务（Frifle & Grey Mauser 狩猎任务）、捷径完成、Past 击杀等**永久解锁**枪/物品。存档级。
- **成就（Achievements）**：26.5 KB 的列表，多为存档级里程碑（如 Lead God = 一局拿 5 个大师弹、Woodsie Lord = 偷 10 次）。
- **元进度**：捷径电梯材料（可跨局收集）、Boss 击杀计数、Past 击杀标志等。
- **现状**：`EtgMultiplayerEnvironment.cs` 已覆盖 `FlippableCover.Flip` / `MinorBreakable.Break` / `MajorBreakable.Break` 与 `ApplyDamage` / `BreakableObject.Break`
**4P 建议**


<!-- [恢复缺口 行约 1434] 该行段未被任何一次读取/grep 覆盖 -->


### P5.E — 环境细节（依据：`4p-sync §2.7.1`、wiki 深挖 §5.6/§5.7）

- [x] **P5-22 可交互物件类型补全**

- **需补的具体类型**：

<!-- [恢复缺口 行约 1441–1444] 该行段未被任何一次读取/grep 覆盖 -->

  | **爆炸桶 / 稀有爆炸桶** | 约 35 伤害；**翻滚穿过可无爆炸摧毁** |
  | **水 / 油 / 毒桶** | 滚动留 goop；**水能浇灭火炉和引信**；**Keep 层水桶滚得慢**（Oubliette 谜题用） |
  | **桶通则** | **不会滚进坑**（停在边缘）；**敌人（尤其 Bullet Kin）被滚动的桶吸引并射击它** |
  | **桌子** | 翻桌动画期间**清弹加短暂无敌**；可推动；破碎时**也吸弹**；翻滚越过 **3 次**（石桌 **2 次**）；**同时推多个翻倒的桌子会显著减速玩家** |
  | **棺材**（Hollow） | 只能沿长边翻；**有概率朝翻转方向喷毒锥** |
  | **杂项 clutter** | 接触 Gundead 或玩家**立即破碎**；**极小概率出 Gun Fairy**；`Pot Shots` 挑战下破碎时会射子弹；**石笋（Mine）吸收多发并阻挡 Gundead 移动** |
  | **火盆** | 可翻，留火痕；**不提供掩体、不清弹、不触发 Table Tech**；翻滚穿过可摧毁；**会阻挡 Lead Cube 等敌人** |
  | **诅咒罐** | 紫光环，站久 **+1 curse 且罐子破碎**；可射可碰；**计入击杀数（Polaris）**；光环视觉穿墙但效果不（PS4 例外） |
  | **油灯**（Mine） | 射碎留油；**Gungine 无限弹药来源** |
  | **矿车** | 玩家可坐；**Bullet Kin / Red Shotgun Kin / Executioner 也会坐**；有些载爆炸桶或炮塔；✅ `D27` **四人共乘、一人驾驶** |
  | **镜子** | 反射显示**未解锁的宝箱**；在反射靠近宝箱时交互则**碎镜 +3.5 curse**；射碎也算但**宝箱永远拿不到**；镜中箱**可能是 Mimic 或 Glitch 宝箱**；**可被冻住**（遮挡反射，宝箱仍可开） |

<!-- [恢复缺口 行约 1456] 该行段未被任何一次读取/grep 覆盖 -->

  | **火炉**（Keep） | 用任意非可燃 goop 浇灭，栅栏塌陷，隐藏开关，开活板门房（Oubliette）；**开关被访问一次前，火炉房不随机生成水桶** |

- **状态**：🟢 **大部分由既有通道覆盖（2026-09-20 逐类判定，见 F.54）**：破环/翻倒 11 类全覆盖；非破环行为 6 项中 4 项已覆盖（Gun Fairy 抑制、敌人引力＝主机 AI、goop 类、镜子/恶魔脸），1 项并入 `P5-23①c`（棺材毒锥伤敌），1 项需运行时探针（火炉，疑似 Playmaker）
- **已验证覆盖：诅咒罐（`CursePotController`）——三跳全在既有设施内**：
  1. `decompiled/CursePotController.cs:113-130`（`DoCurse`）：玩家站在罐上累积 `CurrentCurseMeterValue`，满 1.0 ⇒ 加一条 `ownerlessStatModifiers`（`StatType.Curse`, ADDITIVE +1）并**立刻调用** `targetPlayer.stats.RecalculateStats(targetPlayer)`
  2. 该调用命中 `P5-4` 的后置钩子（`src/EtgMultiplayerVitals.cs:108,120-137`）⇒ 本机玩家的生命/Curse 上报计时器清零 ⇒ 下一次 `MsgVitalsReport` 即带新 Curse（`P5-1` 的 2 字节空洞通道）⇒ 主机 `NotePlayerCurse` 更新权威值
  - ⇒ **真正的缺口不在"打碎"**，而在**非破环行为**：① 滚桶的**敌人引力**（Bullet Kin 主动射击滚桶）与"桶不进坑"；② 桶滚动**留 goop**（goop 侧已有 `EtgMultiplayerGoop`/`GoopBaseline`，需按类型核对）；③ 棺材**喷毒锥**（伤敌 ⇒ 主机权威，需上行）；④ 火炉**浇灭→栅栏塌陷→隐藏开关→开活板门房**（房间状态类，与 `0x74`/环境事务的既有覆盖面核对）；⑤ clutter 极小概率 **Gun Fairy**...
  - **传送侧已查证**：`grep -rn "AttemptTeleportToRoom" src/*.cs` **零命中** —— 本 mod 只接管**主动道具**的传送（profile 7/10），完全没有拦截通用 `AttemptTeleportToRoom` ⇒ 地图传送 / 恶魔脸传送都是"本地、只移动本端玩家"，语义正确（详见 `P5-19`）
- **[WARN] 一处未验证**：清单写"可射可碰；**计入击杀数**"——`DoCurse` 里的 `Break()` **不传来源**，"谁拿到这一杀"是原生归属问题（可能记最后碰触者，也可能不计）；四端归属一致性**未验证**
- **未覆盖（逐类工作量，每类 = 铰链 + 上行 + 广播三件套）**：爆炸桶 / 水·油·毒桶 / 桶通则 / 桌子 / 棺材 / clutter / 火盆 / 油灯 / 矿车（另见 `P4-8`）/ 镜子（`MirrorController`，含反射与碎镜 +3.5 curse）/ 恶魔脸（`DemonFaceController`，含 `AttemptTeleportToRoom`）/ 火炉（`FurnaceController`）
- **证据**：`decompiled/CursePotController.cs:113-130,133-141`、`src/EtgMultiplayerVitals.cs:108,120-137`、`src/EtgMultiplayerEnvironment.cs:421-425,624,642`、`grep -rn "MirrorController\|DemonFaceController\|FurnaceController" src/*.cs` 零命中
- **日期**：2026-09-19
- **证据**：
- **⬆️ 覆盖面更正（同日二次核查，更准确的判据）**：上表"11 类全未覆盖"**过于悲观**。本 mod 挂的是**三个基类**的破环钩子（`MinorBreakable.Break` 前缀/后置、`MajorBreakable.Break`+`ApplyDamage`、`BreakableObject.Break`+`FlippableCover.Flip`，`src/EtgMultiplayerEnvironment.cs:421-425,624,642`），而桌子 / 桶 / 棺材 / clutter / 火盆 / 油灯这些道具在 dump 里**没有专属控制器类**（`grep "class .*Breakable" decompiled/*.cs` 只...
  - 判据可得性：`decompiled/` 里能直接确认的非破环控制器有 `BrazierController`（`:5` `IPlayerInteractable`）、`MirrorController`（`:6`）、`DemonFaceController`（`:7`）、`MineCartController`（`:8`）
- **遗留**：


<!-- [恢复缺口 行约 1476] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 1478–1482] 该行段未被任何一次读取/grep 覆盖 -->

  |---|---|---|---|
  | **吊灯** | Keep | **是** | 挂在与**房间内开关**相连的链上；开关映射**按房间布局固定**；**玩家和敌人的子弹都能触发开关** |
  | **锯片** | 多层 | 否 | **按房间布局的固定路径**移动 |
  | **尖刺** | 多层 | 否 | 踩上后**延迟**弹出 |
  | **滚木** | 多层 | **是** | 长度由房间布局决定，来回滚动 |
- **证据**：

<!-- [恢复缺口 行约 1489–1490] 该行段未被任何一次读取/grep 覆盖 -->

  - **电**：**瞬时蔓延全池**，**不蔓延到之后溢出的 goop**；对敌 10 DPS、对玩家**半颗心瞬时**；`Battery Bullets` 让**所有**弹丸带雷属性
- **状态**：🟡 **部分完成（2026-09-20：5 类已端到端实测——尖刺/坑/地面火焰（F.52/F.55）+ 吊灯/塌方（F.66，夹具登记事件触发区后四端同值通过）；其余按 F.53/F.57 的同类推理属主机权威 + 确定性模拟，未逐一实测）** —— 剩余＝其余种类在夹具里的**验证覆盖**（`RobotDave` 已提供锯片/塌方/吊灯/滚木/传送带/矿车的规范 prefab，见 F.55 末段）与伤敌归因的定案（见 F.53 的同类推理）
  | **炮塔** | 多层 | 否 | 固定间隔前射 |
  | **矿车炮塔** | Mine | 否 | 沿轨道移动射击，可被爆炸摧毁；**清房后停用** |
  | **粉碎机** | Oubliette/Forge | **是** | 夹墙，**对敌 35 伤害** |
  | **火环** | Bullet Hell | 否 | **清房后仍持续发射** |
| R-18 | 秘密房一致性 | 🔍 **验证项**（非裁定） | 验证 | 需确认生成期 vs 运行时 |
- **⚠️ 通用**：大多数陷阱**免疫时间停止效果（Aged Bell）**
- **⚠️**：被炮塔 / 矿车炮塔 / 旋转火杀死，死因显示 **"your own slow reflexes"**
- **日期**：2026-09-19
- **状态**：🟡 **部分完成（2026-09-20：5 类已端到端实测——尖刺/坑/地面火焰（F.52/F.55）+ 吊灯/塌方（F.66，夹具登记事件触发区后四端同值通过）；其余按 F.53/F.57 的同类推理属主机权威 + 确定性模拟，未逐一实测）** —— 剩余＝其余种类在夹具里的**验证覆盖**（`RobotDave` 已提供锯片/塌方/吊灯/滚木/传送带/矿车的规范 prefab，见 F.55 末段）与伤敌归因的定案（见 F.53 的同类推理） ...
- **已确认现状（A 级）**：`grep -rn -i "trap\|turret" src/*.cs` 命中的**只有主动道具** `PortableTurret`（profile 8，`src/EtgMultiplayerActiveEffects.cs:21,379,431,610,787,1693-1712`）——**场景陷阱零覆盖**
- **可复用既有设施的两类（无需伤敌上行）**：
  1. **纯破环/可破坏的陷阱外壳**（如吊灯这类 `MinorBreakable`/`BreakableObject`）：已在 hook 集合内（`src/EtgMultiplayerEnvironment.cs:421-425,624,642`）
  2. **纯表现/纯本地触发**（尖刺、塌方、活板门）：伤害目标是**本地玩家自己**，而玩家受伤本来就是**各端本地结算 + 上报**（`MsgVitalsReport` 那条链）⇒ 只需把"陷阱被触发"广播出去让四端看到**同一个动画状态**，不需要伤害上行
- **[WARN] 必须新做的：伤敌类陷阱**（滚木、炮塔、矿车炮塔、火焰管、旋转火、粉碎机、火环等）—— 敌人伤害是**主机权威**（`BeforeEnemyDamage` 链），客户端触发陷阱时必须在**本端不动敌人血**的前提下把这件"陷阱打到了谁"上行给主机，否则出现"我这边滚木碾过去、敌人血没动"
- **[WARN] 与 `P5-22` 的同构性**：13 类陷阱与 11 类物件共用同一套"铰链 + 上行 + 广播"三件套 ⇒ **建议两者同一批实施**，复用同一份事务外壳，而不是各写一遍
- **证据**：`grep -rn -i "trap\|turret" src/*.cs`（仅 PortableTurret 命中）、`src/EtgMultiplayerActiveEffects.cs:21,379,431,610,787,1693-1712`、`src/EtgMultiplayerEnvironment.cs:421-425,624,642`；陷阱完整表见本项上方清单原文
- **遗留**：13 类全部未做；建议与 `P5-22` 合批（无阻塞）

- **顺带确认**：空响弹开秘密墙已由 `EtgMultiplayerBlanks.cs` 覆盖（capability flags 含 `breaksWalls`），但**"墙被打开"这个世界状态变化是否广播**需确认

- **状态**：✅ 已查证（**结论：无需补同步**；两问都已答）
  | **油** | **是** | 否 | 否 | 单独无效果，只为被点燃 |
  | **Napalm** | **是** | 否 | 否 | 溢出后**立即自燃**；火是**状态**不是 goop |
  | **毒** | 否 | 否 | 否 | 对敌施毒；玩家毒 meter 满则受伤 |
  | **Phase Web** | **是** | 否 | 否 | **玩家移速 −50%**；**被走过处寿命减少** |
  | **Blobulon Goop** | 否 | 否 | 否 | 无效果；**可浇灭火炉** |

<!-- [恢复缺口 行约 1519–1522] 该行段未被任何一次读取/grep 覆盖 -->

 - **电**：**瞬时蔓延全池**，**不蔓延到之后溢出的 goop**；对敌 10 DPS、对玩家**半颗心瞬时**；`Battery Bullets` 让**所有**弹丸带雷属性
- **日期**：2026-09-19

  | **Phase Web** | **是** | 否 | 否 | **玩家移速 −50%**；**被走过处寿命减少** |
  | **Blobulon Goop** | 否 | 否 | 否 | 无效果；**可浇灭火炉** |
  | **Green Napalm** | **是** | 否 | 否 | 绿火：**仅对敌人** 4 DPS / **120 秒**；**不影响玩家** |
  | **奶酪** | 否 | 否 | 否 | 对敌 encheesed 逐渐固化；**杀死固化敌人生成更多奶酪** |
  | **Mimic 唾液** | 否 | 否 | 否 | **玩家移速 −66%** |
  | **酒** | **是** | 否 | 否 | 初始无效果，**片刻后自燃**（比 Napalm 延迟长） |
  | **血** | 否 | 否 | 否 | 无效果；**可灭引信与火炉**；`Iron Coin` 的血**永不消退** |
  | **Poopulon Goop** | 否 | 否 | 否 | 无效果，**极快消失** |
  2. **三种叠加态已在 `GoopCellFlags`**：`src/EtgMultiplayerGoopBaseline.cs:783-788` —— `OnFire` / `Electrified` / `Frozen` / `Eternal` / `SelfIgnites` / `HasFireIntro` / `EmptySlot` 全部逐格同步（`:781-788` 解码、`:460` 比较时把 `definitionIndex + stateFlags` 一起算作身份）
- **三种叠加态（可同时存在）**：

<!-- [恢复缺口 行约 1536–1537] 该行段未被任何一次读取/grep 覆盖 -->

- **若已覆盖** → 本项直接标"无需改动"；**若未覆盖** → 需接进 `WorldLoot.cs` 的 consumable 路径
18. `S-1`~`S-4` 神龛（14 种）
  3. **规则本身是原生**：清单表里"火蔓延全池 / 飞行玩家免疫 / 冰可被电后再结冰 / 电瞬时蔓延且不蔓延到之后溢出的 goop"等是**原版规则**；本 mod 同步的是**权威端的格状态与标志位**，各端按同一套原生规则表现 ⇒ 规则不重复实现也就不会分叉
- **证据**：`src/EtgMultiplayerGoop.cs:183,382-387,538`、`src/EtgMultiplayerGoopBaseline.cs:217,243,411,460,745,770-788`、`src/EtgMultiplayerGoopWire.cs:17-19,68,139,182,228-242`
- **遗留**：① ~~未做“逐格 flags 在四端一致”的定向断言~~ → **已取当前构建的逐格证据（2026-09-19）**：逐格比对本就在 R1 设施 `T06-01`（`TestDungeonEffectsCases.RunGoopCase`），正确入口是 **`-CaseSet T06-01`**（`facility` 用例集按定义返回空选择，见附 E）。**实测**（`build/four-player/r1-20260920-004239-633`）：`R1-CASES selected=1 executed=1`、`R1_RESULT infra=PASS product=PASS`；四端 `T06-01-1-result.tsv` 均 `PASS PASS`（A ...
- **日期**：2026-09-19
- **玩家状态（meter 累积）**：
- **状态**：✅ **已完成（见 F.142；本项上方另有一栏已记「✅ 已收口」）** —— 类型集与三种叠加态已在线格式里、无需新代码（本行为回填模板残留行，状态以上方一栏为准）

- [x] **V-5 商店消费的持久化时机（`D37` 落地细节）**

  - **状态**：✅ 已查证（**结论：按设计不经个人份额，无需改动**；本行为跨修订重复残行，正式条目见下方同名条目）
  - **证据**：`src/EtgMultiplayerCurrency.cs:539,575-577`（`IsMetaCurrency` 走原生 + `OnNativeMetaPickup` 撤除世界实体）；`D32` 裁定
  - **日期**：2026-09-21


<!-- [恢复缺口 行约 1553] 该行段未被任何一次读取/grep 覆盖 -->


- [ ] **P5-25 玩家/敌人状态效果**

  - **状态**：🟡 部分完成 —— 敌人状态通道已落（0x8B），玩家 meter 见 `P5-25②` 定性
  - **改动**：`src/EtgMultiplayerEnemyStatus.cs`：`MsgEnemyStatus`（0x8B）按“同一原生入口”`RegisterOverrideColor`/`GameActor.ApplyEffect` 重放；位集含 Poisoned/Burning/Frozen/Charm（`:374-375,487-488`）；玩家 6 种 meter（燃烧/中毒/诅咒/潜行/石化/愤怒）机制后果已由既有通道覆盖（见 F.26）
  - **证据**：A 级：`EnemyStatus.cs`（0x8B 位集与重放入口）；F.26/F.58/F.67/F.68（冻碎口径）
  - **遗留**：① `Fear`/`Weaken`/`Encheesed` 单独施加路径未逐一实现 —— **第 26 轮考证**：原生 `effectIdentifier` 的**唯一字面量**是 `"effect"`（`decompiled/GameActorEffect.cs:19`），`poison/fire/freeze/charm` 是 `GameActor.cs:546-558` 的**硬编码比较**；`GameActorCheeseEffect` 用默认 `"effect"` 注册覆盖色 ⇒ **不能**照现有"identifier 字符串"模型加位，必须**按效果类**识别 + 命中类判定的接收侧重建，属**系统性改动**，须与一次"含奶酪源的四端跑批"配套；② “冻结被击碎时跳过死亡效果四端一致”（`P5-25①a`）判据待原生冻结夹具收口
  - **日期**：2026-09-21

- **玩家状态（meter 累积）**：


<!-- [恢复缺口 行约 1559] 该行段未被任何一次读取/grep 覆盖 -->

        RoomHandler doorRoom = doorCenter.GetAbsoluteRoom();

<!-- [恢复缺口 行约 1561] 该行段未被任何一次读取/grep 覆盖 -->

 | **Napalm** | **是** | 否 | 否 | 溢出后**立即自燃**；火是**状态**不是 goop |

<!-- [恢复缺口 行约 1563–1565] 该行段未被任何一次读取/grep 覆盖 -->

  | **愤怒** | **伤害翻倍**，变红加类似 Jammed 的粒子云 | `Enraging Photo` / `Table Tech Rage` |

<!-- [恢复缺口 行约 1567] 该行段未被任何一次读取/grep 覆盖 -->

| 项 | 现状（A 级） | 缺什么 | 阻塞 |
|---|---|---|---|
| **P5-6 全 20 项属性同步** | `MsgVitalsReport` 的 56 字节核心区已承载 Curse（`P5-1`，见 `EtgMultiplayerVitals.cs:293-300,370-376`）；`PlayerStats` 的原生重算已在各端本地生效（`P5-4`，并已把重算接到上报触发） | 另外 **19 项**属性（移速/射速/精准度/换弹/穿透/弹药上限…）**没有跨进程通道**——线格式空洞只剩 `offset+3` 一个字节 | **协议**：19 个值需新增字段或新消息 ⇒ `WireProtocol.Revision` 64→65 + 候选 manifest + 合同门同步。属跨批次决定（**规格见附 D.2**） |
| **P5-7 神龛框架** | `grep -rn "ShrineController\|ShrineBenefit" src/*.cs` **零命中**；反编译里 `ShrineController.cs`/`AdvancedShrineController.cs`/`BeholsterShrineController.cs`/`ChallengeShrineController.cs` 齐全 | 一次主机提交的**事务外壳**（谁用 / 消耗什么 / 给什么 / 概率判定）+ 各玩家独立的消耗结算 | **工作量**（可复用既有 `0x7D`/`0x85` 环境事务与 `SubmitActiveProfile` 的形态） |
| **P5-8 神龛 14 种** | 同上（零命中） | 14 张效果表逐条实现（Ammo/Blood/Cleanse/Dice/Y.V./Peace/Junk/Companion/Glass/Hero/Blank/Challenge/Fallen Angel/Alt Gun） | **工作量**（依赖 P5-7 外壳、P5-1 Curse、P5-12 同伴、P5-13 Guon、元进度 P5-9） |
                        + " room=" + (player.CurrentRoom != null ? player.CurrentRoom.GetRoomName() : "null")
                        + " targetRoom=" + doorRoom.GetRoomName()

<!-- [恢复缺口 行约 1575–1578] 该行段未被任何一次读取/grep 覆盖 -->


- **状态**：🟡 **部分完成（2026-09-20：冻碎判据与计数口径已拆清并落地夹具，见 F.58；待原生冻结夹具补上后才能证真/证伪）** —— 敌人状态显示层已实现（R10）；玩家 6 meter 语义已核对 ✓
- **已实现：敌人状态位与覆盖色的跨端表现（R10，`src/EtgMultiplayerEnemyStatus.cs` 831 行）**
  - 机制：权威端 10Hz（有状态在身）/30Hz 采样自己那些敌人的**状态位 + 当前覆盖色**，变化即发 `MsgEnemyStatus`（记录 8 字节：`(ushort id, byte flags, r, g, b, a, byte flashSeq)`）
  - 接收端按**同一个原生入口**（`RegisterOverrideColor` / `DeregisterOverrideColor`，`decompiled/GameActor.cs:596,1018`）在镜像上登记/注销 —— **不跑 effect**，因此不产生伤害或抗性结算
7. 相机仅给本地被救者轻量、可关闭反馈，远端救援不拉动所有人的镜头。


<!-- [恢复缺口 行约 1586] 该行段未被任何一次读取/grep 覆盖 -->

| **P5-26 Jammed 系统** | 判定点是 `decompiled/AIActor.cs:1889` 读 `PlayerStats.GetTotalCurse()`，**在主机的敌人生成路径上运行** ⇒ 目前用的是**主机自己**的 curse | 频率表（0/1/3/5/7/9/10+ → 0/1/2/5/10/25/50%）、数值（`base×3.5+10` 上限 `175×层倍率`、Boss `base×1.2+100`）、`Beholster` 4 火箭、`Trigger Twins` 独立判定、`Double Lich` 规则、Jammed 强制房的豁免 | **裁定**：`D19` 取消聚合后，**主机侧敌人的 Jam 判定该用谁的 curse**？（主机自己 / 击杀者 / 四人均值 / 逐敌人最近玩家）——四项都与现行"读主机自己"不同，需要用户选一条 |
                + " enemies=" + doorRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear));
- **状态**：🟡 **部分完成（2026-09-20：冻碎判据与计数口径已拆清并落地夹具，见 F.58；待原生冻结夹具补上后才能证真/证伪）** —— 敌人状态显示层已实现（R10）；玩家 6 meter 语义已核对 ✓ —— 覆盖进展见 F.124（① 冻碎按 F.71 判已收口，残余归 `P3-2`）；剩余＝②玩家 6 种 meter 同步（F.26 明定属线格式变更，须并入 `Revision 64→65` 批次，见「★ 用户裁定」第 1 条）
- **⬆️ 第 27 轮补（2026-09-21）**：② 已按「★ 用户裁定」第 1 条（整批全做、零升版路线 B）落地并双证 —— 离线探针 `build/probe-stats-meters-20260920-201533/`（产品装配 58/58 PASS、读侧 13/13、wire 99/99；改动前装配 5/5 FAIL 作负对照）；运行期 `-Scenario lifecycle -FireProbe`（`build/four-player/20260921-182548-405`，`FOUR-PLAYER-PASS`，product 122 checks/0 fail）：发送侧 `meters mt=[F----,…]`、接收侧 `burst157:slots260:vfxMissing0`、火探针四端 `framesDifferingFromAuthority=0`。余项＝其余效果类的表现层未逐类跑定向（扩展项，非缺口）。详见 **F.169**。
- **遗留**：

<!-- [恢复缺口 行约 1594–1595] 该行段未被任何一次读取/grep 覆盖 -->

- **[WARN] 未验证：冻碎跳过死亡效果的四端一致**（清单点名项）：`StatusFrozen` 目前只进**死亡描述符**用于诊断计数（`src/EtgMultiplayerMod.cs:1397,2280` 的 `deathStatusFrozen`），**没有**在死亡效果路由里做分支；冻结尸体/碎尸的表现由 `src/EtgMultiplayerBossDeath.cs:16,54,96,120` 与 `src/EtgMultiplayerActiveEffects.cs:2323` 的"冻结复制体"路径处理 ⇒ 需要一次四端跑批比对 `dedx=` 与连...
- [x] **P5-26 Jammed 系统**

  - **状态**：✅ 已完成并收口（见 F.149）；Veteran 附项未做
  - **改动**：`src/EtgMultiplayerJammed.cs` + `LordOfTheJammed.cs`（874 行）：`MsgJammedState`（0x91，host→all，整层 Jam 集合分块心跳）+ `LordOfTheJammedRules` 纯逻辑层；判定改由主机用四人 Curse 均值掷一次并广播，客户端不重掷；Lord of the Jammed 原生符号 = `SuperReaperController` / `Dungeon.SpawnCurseReaper`（`LordOfTheJammed.cs:117-118`）
  - **证据**：A 级：`Jammed.cs`、`LordOfTheJammed.cs`；F.149 记录
  - **遗留**：① **Veteran 变体**（随 Curse 出现率上升）零命中、未同步（对应缺口清单 W-3）；② 频率表/数值（`base×3.5+10` 上限 `175×层倍率`、Boss `base×1.2+100`）按主机权威一致
  - **日期**：2026-09-21

- **实施计划（2026-09-20 定，依 D20 自行裁定，可直接开工）**：
  1. **判定（host 权威）**：敌人实例化时（`AIActor` 的 spawn/awake 路径）由 host 掷一次，

<!-- [恢复缺口 行约 1601–1604] 该行段未被任何一次读取/grep 覆盖 -->


<!-- [恢复缺口 行约 1610–1612] 该行段未被任何一次读取/grep 覆盖 -->

     移速/射速 +50%（`EnemyProjectileSpeedMultiplier` 一族）、冷却 −33%、接触伤害 = 整颗心（爆炸不适用、护甲每次碎一片）；
  3. **特例**：`Beholster` Jam 后 4 火箭（覆盖 `SkyRocket` 的数量）、`Trigger Twins` 在 7+ curse 各自独立判定、
     `Double Lich`（普通永不 Jam / 第二只必 Jam）、`Advanced Dragun` 与 `High Dragun` 独立判定、
     Bullet Hell/Abbey 某些布局强制 Jam（需按房间布局判定，无布局信息时跳过并在日志里记 fallback）；
  4. **可读计数**（供夹具）：`jammedRolls`、`jammedSpawns`、`jammedStatApplications`、`jammedBossSpawns`；

<!-- [恢复缺口 行约 1618–1626] 该行段未被任何一次读取/grep 覆盖 -->

            List<AIActor> enemies = doorRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);

<!-- [恢复缺口 行约 1628–1629] 该行段未被任何一次读取/grep 覆盖 -->


> 如果玩家没有伤害 Chancellor 就击杀 Bullet King，Chancellor 血量被设为 1 且不再冲锋。**若被放过，Chancellor 会在下一层 BOSS 房重新出现**——意味着 **Gatling Gull 和 Trigger Twins 也能有 Chancellor**，而 Bullet King 能有**两个**。这个状态**跨局保留**（如果你在留下他活着的那一局重启）。

- **Revenge 变体**：如果上层的 Chancellor 被放过，Gungeon Proper 的 BOSS 房会出现 **Chancellor (Revenge)**，**带剑**而不是法杖，受到伤害**或 5 秒后**自动触发冲锋（血量设为 20）。
- `Old Chancellor` 同理，用于 Old King 的房间。
- 失去的唯一能力：队友在**屏幕外**（三角会被夹到视口边缘当提示）或**身体被隐藏**时仍能看到标记。
  该职责交给小地图与左上角队伍 HUD（同色）。
- 用例：`environment` 场景原来断言 `playerTagsDrawn > 0`（注释写"四个角色站在一起否则分不清"），
  判据换成读**真实描边对象**：每个远端槽位的身体必须有原生描边子精灵（`IsOutlineSprite`），
  - **Bullet Hell 和 Abbey 某些房间布局无视 curse 强制 Jam**

<!-- [恢复缺口 行约 1644–1646] 该行段未被任何一次读取/grep 覆盖 -->

|---|---|---|---|
| **P5-6 全 20 项属性同步** | `MsgVitalsReport` 的 56 字节核心区已承载 Curse（`P5-1`，见 `EtgMultiplayerVitals.cs:293-300,370-376`）；`PlayerStats` 的原生重算已在各端本地生效（`P5-4`，并已把重算接到上报触发） | 另外 **19 项**属性（移速/射速/精准度/换弹/穿透/弹药上限…）**没有跨进程通道**——线格式空洞只剩 `offset+3` 一个字节 | **协议**：19 个值需新增字段或新消息 ⇒ `WireProtocol.Revision` 64→65 + ...
### P5.F — 剩余项的实施评估（2026-09-19，执行者填写）
| **P5-8 神龛 14 种** | 同上（零命中） | 14 张效果表逐条实现（Ammo/Blood/Cleanse/Dice/Y.V./Peace/Junk/Companion/Glass/Hero/Blank/Challenge/Fallen Angel/Alt Gun） | **工作量**（依赖 P5-7 外壳、P5-1 Curse、P5-12 同伴、P5-13 Guon、元进度 P5-9） |
> 本节把 `P5-6` ~ `P5-19`、`P5-22`、`P5-23`、`P5-25`、`P5-26` 的**现状（A 级源码）/ 缺口 / 阻塞类型**逐项写清。
> 这些项**不是"未开始"**，而是"已定位到具体改动面，但每一项都是独立子系统"，按阻塞类型分别处理：
| **P5-11 HealthDispenser** | `grep -rn "HealthDispenser" src/*.cs` 零命中；心是 kind 4 消耗品（已走精确复制个人份额） | **每玩家各自的存储量**（存心/取回，每层重置）+ 地图左下角半心绘制 | **工作量**（与 `D5` 个人份额一致；需新状态 + 与每层重置挂钩） |
| **P5-12 同伴/宠物/随从** | 零命中。**结构障碍已确认**：`CompanionController.Initialize(PlayerController)` 需要真实 `PlayerController`，而主机对远端玩家只有 ghost（`OnEnemyEnabled` 客户端分支会禁用其全部 MonoBehaviour，`src/EtgMultiplayerMod.cs:1588-1608`）；`PortableTurret` 的先例说明"无真实 owner 时伴侣会与幽灵一起被冻结"（`src/EtgMultiplayerActiveEffects.cs:610-612,1697`） | 16 种同伴的**可见性与行为** | **裁定（架构...
| **P5-13 Guon 石** | 零命中 | 9 种 Guon 的环绕/挡弹/叠加 | **裁定（架构）**：与 P5-12 同路线 |
| **P5-14 NPC 交互与对话同步** | `grep -rn "NPCInteractable" src/*.cs` 零命中；`D29` 的"门禁"部分已由 `P4-6` 定案（门禁分支不可达） | NPC 对话/服务菜单的同步 | **工作量**（低风险：NPC 服务本身是本地交互，只有"世界状态变化"需要上行，例如 `Sell Creep` 收枪、`Muncher` 吃枪） |
| **P5-15 铁匠 Bullet 部件任务** | 同上（无 NPC 交互同步） | "部件在任何人手上都能交付" + 不可丢弃的软锁 | **工作量**（依赖 P5-14；`Arcane Gunpowder` 持有者死亡消失是原版行为） |
| **P5-16 Tailor/捷径** | 无（`D33` 已裁定：解锁各机独立、捷径按 host 放行） | 电梯材料提交 + 捷径放行判定 | **工作量**（依赖 P5-14/P5-17） |
| **P5-17 电梯房保存按钮/元进度** | `src/EtgMultiplayerCheckpointTransfer.cs`、`HostCheckpointState.cs:274` 已有检查点与商店静态数据的存法 | 保存按钮的保存/退出语义 + `D32`/`D33` 的"各机独立"元进度 | **工作量** |
| **P5-18 Past** | 零命中 | `D30`：邪教徒 Past 改 4 人 FFA、其他角色四人同入（Boss 血量按人数缩放）；**原版只编码 1 个搭档槽位，4P 需要 3 个紫色飞船** | **工作量 + 内容缺口**（需要新内容，不只是同步） |
| **P5-19 传送补全** | 已实现：主动道具 profile 7（`TeleporterPrototypeItem`）、profile 10（`Escape Rope`），主机解析/校验目标房 | **地图点选传送**、**宝箱传送器**、**传送到已访问房间**；传送与其他玩家交互神龛/NPC 的竞态 | **工作量**（三条都是**新的交互入口**：地图 UI 点选、宝箱交互、房间列表） |
| **P5-22 可交互物件类型补全** | `EtgMultiplayerEnvironment.cs` 已覆盖 `FlippableCover.Flip` / `MinorBreakable.Break` / `MajorBreakable.Break`+`ApplyDamage` / `BreakableObject.Break` | 清单 11 类：爆炸桶、水/油/毒桶、桶通则、桌子、棺材、clutter、火盆、诅咒罐、油灯、矿车、镜子、恶魔脸、火炉 | **工作量**（每类是"铰链 + 上行 + 广播"三件套；矿车另有 `P4-8` 裁定） |
| **P5-23 陷阱补全** | `grep -rn -i "Trap" src/*.cs` —— **只有**主动道具的 `PortableTurret`（profile 8），**场景陷阱零覆盖** | 13 类陷阱（吊灯/锯片/尖刺/滚木/火焰/火焰管/旋转火/活板门/塌方/炮塔/矿车炮塔/粉碎机/火环） | **工作量**（且**伤敌**类陷阱需要"客户端触发 → 主机结算"的上行，因为敌人伤害是主机权威） |
| **P5-25 玩家/敌人状态效果** | 死亡描述符里已同步**冻结**状态（`EnemyDeathProfiles.StatusFrozen`，见 `P3-1`/`P6-2` 的 `dedx=` 计数） | 玩家 6 种 meter（燃烧/中毒/诅咒/潜行/石化/愤怒）+ 敌人 10 种状态（Buffed/火/绿火/毒/魅惑/Encheesed/恐惧/减速/冻结/眩晕/虚弱）的**施加与解除** | **工作量**；且清单点出的关键交互"**冻结被击碎时跳过死亡效果必须四端一致**"需要专门验证（它与连锁生成相关） |
| **P5-26 Jammed 系统** | 判定点是 `decompiled/AIActor.cs:1889` 读 `PlayerStats.GetTotalCurse()`，**在主机的敌人生成路径上运行** ⇒ 目前用的是**主机自己**的 curse | 频率表（0/1/3/5/7/9/10+ → 0/1/2/5/10/25/50%）、数值（`base×3.5+10` 上限 `175×层倍率`、Boss `base×1.2+100`）、`Beholster` 4 火箭、`Trigger Twins` 独立判定、`Double Lich` 规则、Jammed 强制房的豁免 | **裁定**：`D19` 取消聚合后，**主机侧敌人的 Jam 判定该用...
| **P5-15 铁匠 Bullet 部件任务** | 同上（无 NPC 交互同步） | "部件在任何人手上都能交付" + 不可丢弃的软锁 | **工作量**（依赖 P5-14；`Arcane Gunpowder` 持有者死亡消失是原版行为） |

<!-- [恢复缺口 行约 1669] 该行段未被任何一次读取/grep 覆盖 -->


## P6 — 清理与诊断


<!-- [恢复缺口 行约 1680–1682] 该行段未被任何一次读取/grep 覆盖 -->

  - 15ms 的大头在 `TickCombat`（见 P1-1）
- **要做**：去掉每帧 `Reinitialize`；缓存 animator（避免每帧 `GetComponent`）
- **验收**：`ghosts` 相位耗时下降；**不要**宣称这解决了卡顿

- **状态**：✅ 已完成（工作量已用计数器证明消除；**未**宣称解决卡顿）
- **改动**：
  - `src/EtgMultiplayerMod.cs:447-450` —— `EnemyState` 新增 `animator`（动画器缓存）、`collideWithOthers`/`collisionPrimed`（碰撞态）
  - `src/EtgMultiplayerMod.cs:2726-2741` —— `ApplyEnemyBodyFrame`：每帧两次 `GetComponent`/`GetComponentInChildren` 改为**缓存命中**（失效条件：组件被销毁，或 `actor` 换了对象）
| **N-13** | **`Pig`** | "**不是最后存活者就不复活**，且**可能软锁**" | 4P 下 3/4 的死亡触发不了 |
| **N-14** | **`Ser Junkan` 圣骑士** | 同 `Pig`：不是最后存活者不复活 | 同上 |

<!-- [恢复缺口 行约 1693–1705] 该行段未被任何一次读取/grep 覆盖 -->

- **这是个测量盲区**：P3-1 的效果**无法验证**，除非先补上这个计数
- **要做**：把该计数纳入**周期 diag 输出**
- **配套**：与 P3-1 一起做（先补测量，再改行为）

- **状态**：✅ 已完成并在四端实测输出
- **改动**：`src/EtgMultiplayerMod.cs:4513-4524,4580-4587` 周期 diag 新增 `dedx=` 段：`sent`（本端发出描述符条数）、`app`（收到并应用）、`miss`（终端无描述符=丢失）、`lgc`（legacy 回退播放）、`dir`（方向变体播放）、`ang`（角度变体播放）、`pend`（待用描述符数）、`res`（冗余重发次数）
- **证据**：四端 `deaths` 场景实测——主机 `dedx=sent1:app0:miss0:lgc0:dir0:ang0:pend0:res2`；客户端 `dedx=sent0:app1:miss0:lgc0:dir0:ang1:pend0:res0`（`build/four-player/20260919-223055-428/`）。**丢失率现在有直接日志数据**
- **哈希**：build/deployed `3D0115B4412B0662BEEE447342509035204AA5D376C0A2B211C1FAEF0DEAE31D`
- **事实**：`deathDescriptorMisses` / `deathLegacyPlays` **无周期性日志输出**（diag 仅 `dsum=unbound`）→ **实际丢失率无日志直接数据**
- **要做**：修正 total/max 的统计口径
- **哈希**：build/deployed `3D0115B4412B0662BEEE447342509035204AA5D376C0A2B211C1FAEF0DEAE31D`
- **遗留**：无（计数已可读；弱网下的丢失率对比属 P3-1 遗留）
- **日期**：2026-09-19
- **根因（A 级 + 实证）**：`src/EtgMultiplayerProfiler.cs:1081` 原本写的是 `ToString("1")`。
- [x] **P6-3 修正 profiler type 统计口径**
  于是它被当作**字面量**输出 ⇒ `max` 列**恒为 `1`**，与真实值无关。
- **A 级事实**：`PROFILE type=0x53 n=212 total=3693ms max=1ms` **自相矛盾** —— `212 × 1ms` **远小于** `3693ms`，口径有 bug
- **⚠️ 影响**：旧档据此把 `3693ms` 当作"0x53 耗时的实锤"，这是**错的**。可靠证据是**537 次 RECV-SLOW 采样**（见 P1-2）
- **要做**：修正 total/max 的统计口径
- **配套**：与 P1-2 一起做（否则改完收包泵也无法量化收益）
- **遗留**：① ~~缺少全帧序列 ⇒ 绝对 fps 仍不可得（需要新的、逐帧记录的采样开关）~~ → **已补（2026-09-19）**：新增**全帧序列采样开关**（默认关）——
- **状态**：✅ 已完成（**根因与清单假设不同**：不是累加器口径，而是**格式串 bug**）
- **根因（A 级 + 实证）**：`src/EtgMultiplayerProfiler.cs:1081` 原本写的是 `ToString("1")`。

<!-- [恢复缺口 行约 1735–1739] 该行段未被任何一次读取/grep 覆盖 -->


- **状态**（**P6-1 / P6-2 / P6-3 共用本栏**，回填时写清各项）：
  - **P6-1**：✅ 已完成 —— 副本动画器改为缓存、`Reinitialize()` 只在碰撞态变化时调用；实测 `anim57:reinit57`（= 副本数，改前是每帧×副本）；**`ghosts` 相位耗时 A/B 未做**，且不宣称解决卡顿
  - **P6-2**：✅ 已完成（见条目）
  - **P6-3**：✅ 已完成 —— 根因是 `ToString("1")` 格式串 bug（`max` 恒为字面量 `1`），非累加器口径；改为 `"0.000"` 后 69 行统计零违规、`max` 显示真值

<!-- [恢复缺口 行约 1745] 该行段未被任何一次读取/grep 覆盖 -->

  1. 同一函数里 `total` 仍以整数毫秒打印（`"0"`）；若需要秒级精度应改 `"0.0"`
  2. **`total` 的口径还有个设计问题**（非 bug）：inline 路径 `ProfileDatagram(data, receivedTicks, receivedTicks)` 把"**从收到到处理完**"（含排队等待）算成 handler 时间，而 buffered 路径算的是"从出队到处理完"。两条路径语义不同 ⇒ `total` 仍不宜当"handler 纯耗时"读，**P1-2 的收益量化建议改用 `n`/`max` 与相位行**
- **日期**：2026-09-19

- **状态**（**P6-1 / P6-2 / P6-3 共用本栏**，回填时写清各项）：

<!-- [恢复缺口 行约 1751–1753] 该行段未被任何一次读取/grep 覆盖 -->

- **为什么最重要**：`nonhost-lag-consolidated` 已说明 `真实联机日志输出/` 目录**在当前工作区未找到**，所有 fps/4MiB/8447 数字均为 **C 级**
- **要做**：归档每端的**构建标识**、`BURST-PLUGIN` 原始行、`PROFILE` 原始行、Goop 的 baseline id/parts/cells/queue/applied、repair attempt/cut/unresolved、**同时间轴帧耗**
- **具体查什么**（把 C 级提升到 B 级，或证伪）：
  | 待证事实 | 需要什么证据 |
  |---|---|
## V — 验证项（不改代码，只查证并回填结论）
| **Gunreaper** | **免疫所有伤害**，但其它敌人全死时溶解。可被冻/晕/奶酪/魅惑。**若它是唯一敌人则立刻消失** |
| **Lord of the Jammed** | 10 curse 生成，**不可杀**，跨房间跨楼层追击，镰刀 + 8 向弹幕，**无接触伤害可穿过**。商店老板躲藏、物品不可购买。**curse 降到 10 以下仍追随到下一层**。传送后它会"追赶"且**在追赶途中不攻击** |
| **Tarnisher** (30) | 抓住玩家 → **抽干当前枪的弹药 + 永久降低该玩家所有枪的弹匣大小**，直到捡到弹药 |
| **Gripmaster** (30) | 抓住玩家 → **传送到一个已清过的房间并重置、重生所有敌人**（房间级回滚！） |
| **Bombshee** (45) | 跟随其它敌人，尖叫摧毁玩家子弹；其它敌人死后自爆 |

- **状态**：✅ 已完成 —— 产出归档：**`docs/nonhost-lag-raw-archive-2026-09-19.md`**
- **⬆️ 第 27 轮补（2026-09-21）**：遗留②（每连接累计发送计数）**已落地并取得弱网读数** —— 心跳尾部 `[24..27]` u32 + 接收侧基线快照 + diag `lost=`；弱网 80±20ms/3% 下读到 `1:113/2:95/3:85`（主机）与 `0:2062/1429/1152`（三客户端），回环跑批恒 0 ⇒ 口径有效。详见 **F.169**。
- **前提纠正**：清单说"`真实联机日志输出/` 目录在当前工作区未找到" —— **不成立**。该目录在游戏根下存在，**61MB / 三端**（`队友主机1`、`队友非主机2`、`本机非主机3`），时段 2026-09-19 16:23–17:15，三端均报 `EtG Multiplayer 0.9.2`。归档逐文件列出路径/行数/时段，并给出可复核命令。
- **核心读数（B 级）**：
  | 端 | BURST-PLUGIN n | frame p50 | p90 | plugin p50 | 内核待读高水位 |
 2. **`total` 的口径还有个设计问题**（非 bug）：inline 路径 `ProfileDatagram(data, receivedTicks, receivedTicks)` 把"**从收到到处理完**"（含排队等待）算成 handler 时间，而 buffered 路径算的是"从出队到处理完"。两条路径语义不同 ⇒ `total` 仍不宜当"handler 纯耗时"读，**P1-2 的收益量化建议改用 `n`/`max` 与相位行**

<!-- [恢复缺口 行约 1771–1775] 该行段未被任何一次读取/grep 覆盖 -->

| Gatling Gull | 700 | Kill Pillars | 555 × 4 = 2220 |
| Trigger Twins | 400 × 2 | Wallmonger | 1757.5 |
| Ammoconda | 899.6 | High Dragun | 2767.8 + 500 |
| Beholster | 1072.5 | Advanced Dragun | 5200 |
| The Gorgun | 975 | Lich | 1995 / 2100 / 2100 |

<!-- [恢复缺口 行约 1781–1784] 该行段未被任何一次读取/grep 覆盖 -->

| **Gunreaper** | **免疫所有伤害**，但其它敌人全死时溶解。可被冻/晕/奶酪/魅惑。**若它是唯一敌人则立刻消失** |
| **Lord of the Jammed** | 10 curse 生成，**不可杀**，跨房间跨楼层追击，镰刀 + 8 向弹幕，**无接触伤害可穿过**。商店老板躲藏、物品不可购买。**curse 降到 10 以下仍追随到下一层**。传送后它会"追赶"且**在追赶途中不攻击** |

<!-- [恢复缺口 行约 1787–1795] 该行段未被任何一次读取/grep 覆盖 -->

  - ⇒ **"非主机 fps 5–8" 的旧说法被逐帧序列直接证伪**：非主机 p50 落在 16–17ms（≈60fps，说明被帧率上限钉住），最差端绝对 50 fps；同时暴露出直方图看不见的**秒级停顿**（1.4–2.0s，四端各一次，与进层加载时刻吻合），以及"停顿后回落"（尖峰后立即回到 p50 量级）
- **遗留**：② **内核丢弃量无计数器** —— 用户态在 Windows 上**拿不到** UDP 内核丢包计数（`SO_RCVBUF` 溢出不会以任何可读形式回报）。可行的诚实口径是"**对端自报发送数 vs 本端解码数**"，但那需要线上带一个每连接的累计发送计数（心跳/遥测里各 4 字节）⇒ **属线格式变更**，已列入附 D.8，与 `P5-6`/`P5-11`/`P5-19`/`P5-7` 同批升版；③ 清场/换层回落未对齐验证：本轮序列已含"停顿后...
- **日期**：2026-09-19

- [x] **V-2 秘密房是否随种子一致（`R-18`）**

<!-- [恢复缺口 行约 1801–1802] 该行段未被任何一次读取/grep 覆盖 -->

- **Ammoconda**：吃炮塔后**在头后长节段**（可无限），炮塔是独立可破坏实体；节段受伤到一定程度**不再攻击**
- **Trigger Twins**：各 400 血。**若另一只死时最后一只血量 < 50%，它回血到 50%**（条件依赖**死亡顺序 + 当前血量**，必须主机判定）

- **遗留**：② **内核丢弃量无计数器** —— 用户态在 Windows 上**拿不到** UDP 内核丢包计数（`SO_RCVBUF` 溢出不会以任何可读形式回报）。可行的诚实口径是"**对端自报发送数 vs 本端解码数**"，但那需要线上带一个每连接的累计发送计数（心跳/遥测里各 4 字节）⇒ **属线格式变更**，已列入附 D.8，与 `P5-6`/`P5-11`/`P5-19`/`P5-7` 同批升版；③ 清场/换层回落未对...

- **状态**：✅ 已查证（**结论：无需补同步**；两问都已答）
- **结论 1（秘密房位置）**：**随种子一致，不需要额外同步**
  - `decompiled/Dungeonator/LoopBuilderComposite.cs` —— 房间是**按布局节点**盖出来的（`PrototypeDungeonRoom.RoomCategory.SECRET` 分支见 `:145`、`:406`、`:1110`），**整个类里没有任何 `Random`** ⇒ 给定布局则秘密房的位置/存在性是**确定性的**；布局来自已同步的种子（`seed = baseSeed + floor*7919`，且四端"layouts"一致性已在跑批中被断言）
  - 秘密房相关代码里唯一的随机是 **表现层**：`decompiled/SecretRoomManager.cs:147,152,215` 用 `Random.Range` 从 `SecretRoomSimpleTriggersFacewall/Sidewall/ComplexTriggers` 里**挑一个触发器 prefab/VFX**——只影响"用哪张触发图"，不影响"有没有秘密房/在哪"

<!-- [恢复缺口 行约 1812–1815] 该行段未被任何一次读取/grep 覆盖 -->

    - `META-DONE`: **B credits=4**，A/C/D 全部 `3` ⇒ 只有拾取者本机账目 +1（`D32` 各机独立），无跨端污染
  - 覆盖面说明：这条夹具验证的是**正常链路**；**丢包下 claim 丢失**的兜底（主机侧"对象已消失"过期扫描）仍需弱网跑批，见遗留②
- **遗留**：② 若某端在 claim 丢失时保留世界实体，依赖"对象已消失"的过期扫描兜底（`OnNativeMetaPickup` 注释所述），未做弱网验证 —— 归入待办 `V-4②（弱网）`
- **日期**：2026-09-19
  - 秘密房相关代码里唯一的随机是 **表现层**：`decompiled/SecretRoomManager.cs:147,152,215` 用 `Random.Range` 从 `SecretRoomSimpleTriggersFacewall/Sidewall/ComplexTriggers` 里**挑一个触发器 prefab/VFX**——只影响"用哪张触发图"，不影响"有没有秘密房/在哪"
- [x] **V-5 商店消费的持久化时机（`D37` 落地细节）**

<!-- [恢复缺口 行约 1822] 该行段未被任何一次读取/grep 覆盖 -->

 - ⇒ **"非主机 fps 5–8" 的旧说法被逐帧序列直接证伪**：非主机 p50 落在 16–17ms（≈60fps，说明被帧率上限钉住），最差端绝对 50 fps；同时暴露出直方图看不见的**秒级停顿**（1.4–2.0s，四端各一次，与进层加载时刻吻合），以及"停顿后回落"（尖峰后立即回到 p50 量级）

<!-- [恢复缺口 行约 1824–1831] 该行段未被任何一次读取/grep 覆盖 -->


1. **救援后输入不可用(烟测唯一失败项)**:原版 `PlayerController.Damaged()`(OnDamaged 回调,PlayerController.cs:4310)在致命伤害(生命≤0 且无护甲)时直接把 `m_inputState` 设为 `NoInput`,这发生在 `HealthHaver.Die`→`OnDeath`→我们拦截的 `Die` **之前**;倒地只清输入 override 不够。`RestoreCoopPlayer` 现在在复活时同时 `CurrentInputState = AllInput`(与原版 `ClearDeadFlags`/`CoopResurrectInternal` 的恢复方式一致)。烟测 232/232 恢复全...
2. **"down-A 主机暂停"之谜(四开唯一失败项,耗时最长)**:断言 `!IsPaused && Time.timeScale > 0f` 只在"主机自己倒地"时失败。用临时 PauseRaw 拦截补丁实测 **PauseRaw/DoGameOver/Pause 全程零调用**——根本没有暂停。真正机制:原版 **StickyFriction 死亡顿帧**(`HealthHaver` 致命伤害尾部 → `RegisterDeathStickyFriction()` → `StickyFrictionModifier(length=0.075s×选项倍率, magnitude=0)`,即 0.075 秒 `Time.timeScale=0`)。
   - 为什么只有主机自己倒地失败:主机观察自己的倒地是同帧本地更新(`ObserveCoopVitals(0,...)`),断言恰好采样在顿帧窗口内;客户端要经"上报→主机→广播"往返(~0.3s)才观察到倒地,顿帧早已结束;主机观察远端倒地时,顿帧发生在受害者进程,主机不受影响。
   - 为什么单进程烟测从未复现:烟测用 `DamageCategory.Unstoppable` 直接 ApplyDamage,而摩擦注册块要求 `damageCategory == Normal(0) 或 Collision` 才注册——Unstoppable 直接 return。

<!-- [恢复缺口 行约 1837–1841] 该行段未被任何一次读取/grep 覆盖 -->

- **影响**：若是运行时掷点，需补一条秘密房生成同步（走既有环境事务框架 `0x7D`/`0x85`）
- **顺带确认**：空响弹开秘密墙已由 `EtgMultiplayerBlanks.cs` 覆盖（capability flags 含 `breaksWalls`），但**"墙被打开"这个世界状态变化是否广播**需确认
- **团灭与结算**:主机按**真实连接名单**(不是电梯位置)检测全队倒地;等待所有客户端"最终报告就绪"(0x63,含命中/弹丸接触队列排空确认)+ 统计稳定 0.5s 后 `FreezeSettlement` 深拷贝冻结;0x54 结算包按 0.35s 重发直到每个参与者 ACK(0x62);迟到的重复结算只重新 ACK 不重开已关闭面板。结算 UI:伤害/击杀/承伤/倒地/救援,离线标注,F9 重开,主机"重新开局"按钮。
- **状态**：✅ 已查证（**结论：按设计不经个人份额，无需改动**——但原因与清单的预设不同，记录清楚）
- **实际通道（A 级源码）**：HC **不是** kind 4 消耗品路径，而是"**原生本地结算 + 世界实体撤除同步**"：
  1. `src/EtgMultiplayerCurrency.cs:539` —— `CurrencyPickupPrefix` 对 `IsMetaCurrency` **直接 `return true`**（放行原生），注释写明"*对局外货币故意返回 true（走原生，不进 team 账本）*" ⇒ **每一端各自给自己的档案记账**（正是 `D32`"霸权币各机独立"）
  2. `src/EtgMultiplayerCurrency.cs:575-577` —— 同一次拾取的 **postfix** 里，元货币改走 `OnNativeMetaPickup`：客户端向主机发一次 claim（`:586-596`），主机（或收到 claim 后）执行 `FinishCoin(world, …)` 撤掉世界实体 ⇒ **四端世界里的同一枚一起消失**（拾取物不会留成"别人还能捡"的幽灵）
- **要查**：若 HC 是 kind 4 consumable 则应已覆盖
- **背景**：HC（霸权币）是**元进度货币**（存档级）；`D32` 已裁定**各机独立**
- **怎么查**：确认 HC 拾取物走的是 `PickupState` 的 kind 4（精确复制路径）还是别的通道
- **若已覆盖** → 本项直接标"无需改动"；**若未覆盖** → 需接进 `WorldLoot.cs` 的 consumable 路径


<!-- [恢复缺口 行约 1854] 该行段未被任何一次读取/grep 覆盖 -->

  3. `src/EtgMultiplayerCurrency.cs:496`、`:1609` —— 元货币的 `isMeta` 标志随世界币记录/副本一起同步（枚举/观测层面是一致的）
  4. `src/EtgMultiplayerWorldLoot.cs:584` —— 地面战利品扫描把元货币计入 `metaCoinsAdopted`，即它**被观测、被撤除**，但**不进**团队收入账本
- **为什么这样是对的**：HC 是**存档级元进度货币**，`D32` 已裁定各机独立 ⇒ 若强行走"团队收入账本 + 个人份额"，反而会把 A 的 HC 记到 B 的档案上，与 `D32` 冲突
- **证据**：`src/EtgMultiplayerCurrency.cs:323,428,496,530-556,570-600,1609`、`src/EtgMultiplayerWorldLoot.cs:576-592`、`decompiled/CurrencyPickup.cs:12,33,48,128`、`D32` 裁定
- **遗留**：① ~~未做"HC 拾取后四端世界实体同时消失"的四端实跑（货币场景覆盖的是普通币与 announce 路径；元货币路径只有源码证据）~~ → **已完成（2026-09-19）**：按用户要求**自建定向夹具**
  - **新场景 `meta`**：`tests/FourPlayerMetaScenario.cs`（注册于 `tests/FourPlayerScenario.cs:222`；编译集合 `tests/r1-fixture-sources.txt`；runner `-Scenario` 与 foyer 一致性门 `tests/run_four_player.ps1:706-712`）
  - **不 mock 被测代码**：拾取物是道具库里**真实的** `CurrencyPickup` 且 `IsMetaCurrency == true`（夹具按字段扫描，不对名字做假设）；出生走 `LootEngine.SpawnItem` —— 正是本 mod 的世界生成观察点（`WorldLootSpawnPostfix`）⇒ 主机登记、四端复制；拾取走**原生碰撞**（`CurrencyPickup.Pickup` → `GameStatsManager.RegisterStatChange(TrackedStats.META_CURRENCY)`，`decompiled/CurrencyPickup.cs:126-150`）

<!-- [恢复缺口 行约 1865–1867] 该行段未被任何一次读取/grep 覆盖 -->

    - `META-COLLECTED role=B`，随后 `meta-gone-A/B/C/D.ok` 四份齐 ⇒ **B（客户端）捡走后四端实体都消失**（B 的 claim 上行 → 主机 `FinishCoin` + 广播 remove 生效）
- **遗留②（弱网验证已完成；**缺陷已复现→已修复→已关闭**：实现见 `F.31`（claim 可重发，20% 下 `attempts=3` 实测）与 `F.32`（主机 remove 有界重发，`rebroadcast #2/#3` 实测）；修复后 20% 连跑 3 次全 `FOUR-PLAYER-PASS`、5% 两次全 PASS，修复前同跑法四端各超时）**：
  - **跑批**：`-Scenario meta -PacketLossPercent 5 -LatencyMs 80 -JitterMs 20` → **FOUR-PLAYER-PASS**（5% 丢包下 claim 到达，兜底未被动用）；
    `-Scenario meta -PacketLossPercent 20 …`（`build/four-player/20260920-034132-198`）→ **B 捡到、A/C/D 三方全部超时**：
    B: `FAIL timeout: every process saw the entity disappear`；A/C/D 各自 `FAIL timeout: the meta pickup disappears on this process`
    （A 38/39、B 41/42、C 37/38、D 37/38），且**四端日志里没有任何 `World coin … expired without income.` 行**。
- **团灭与结算**:主机按**真实连接名单**(不是电梯位置)检测全队倒地;等待所有客户端"最终报告就绪"(0x63,含命中/弹丸接触队列排空确认)+ 统计稳定 0.5s 后 `FreezeSettlement` 深拷贝冻结;0x54 结算包按 0.35s 重发直到每个参与者 ACK(0x62);迟到的重复结算只重新 ACK 不重开已关闭面板。结算 UI:伤害/击杀/承伤/倒地/救援,离线标注,F9 重开,主机"重新开局"按钮。
- **协调重开**:主机 `RestartCoopSession` → 新会话 epoch → 原生 `QuickRestart`(TargetQuickRestartLevel 指向 tt_castle)→ `LoadCustomLevelHook` 捕获目的地并广播带 restart 标志的 FloorDescriptor(generation=1 才允许)→ 客户端新会话全量重置(combat/vitals/coop/floor)+原生重开恢复主机种子。原生重开销毁旧玩家并重建——重开前 `RestoreCoopPlayer` 清理倒地保护。
    elseif ($Scenario -eq 'stutter') {
        $faultResults += [pscustomobject]@{role=$role; delivered=$proxy.Delivered; dropped=$proxy.Drops
    2. **主机侧兜底条件永不成立**：`:2103-2127` 的 0.5s 扫描只在 `coin.pickup == null` 时判定"已消失"，
            pending=$proxy.Pending; failure=$proxy.Failure}
        if ($proxy.Failure -or $proxy.Pending -ne 0 -or $proxy.IncompleteWindows -gt 0) {
            $infra='INVALID'; $failureReason += "; incomplete fault execution: $role"

<!-- [恢复缺口 行约 1884–1886] 该行段未被任何一次读取/grep 覆盖 -->

- **风险**：商店是**纯本地扣款、不经网络事务**。若 `RecoveryJournal` 只在"收到网络收入提交"时落盘，那么**一次纯本地消费可能不立即写盘** → 断线时若上个快照早于本次购买，重连后会**回到扣款前的余额**（凭空多出钱）
- **要做**：若确认有此风险 → 在 `ShopItemController` 扣款后**主动触发一次钱包持久化**（复用现有 `PersistState.Dirty` 到写盘链路），**不必**让商店走网络事务
- **验证方法**：购买 → 断线 → 重连，断言行余额 = **购买后**余额
- **相关源码**：`ShopItemController.cs:506/550/578`（扣款）、`RecoveryState.cs:76/307`（存/恢复 `carriedConsumables.Currency`）、`Income.cs:280`（`Delta` 增量式）

- **状态**：✅ 已查证（**结论：不需要额外改动**；风险比清单设想的更小，两条例由都是 A 级源码）
- **理由 1（写盘并非只在网络收入时发生，而是有 0.5s 心跳）**：客户端的恢复日志 `PersistClientRecovery()` 由 **周期性 tick** 驱动 —— `src/EtgMultiplayerReconnect.cs:376-381`：`clientRecoveryTimer -= dt; if (clientRecoveryTimer <= 0f) { clientRecoveryTimer = 0.5f; PersistClientRecovery(); }`。而 `PersistClientRecovery` 用 `lastClientJournalBytes` **逐字节比对**，只要余额变了就会落盘（`src/EtgMultiplayerReconnect.cs:238-248`）⇒ **一次纯本...
- **理由 2（回滚是**整份快照**，钱和东西一起回，不产生凭空多的钱）**：客户端日志把 `currency` 与**背包**写在同一份 payload 里 —— `src/EtgMultiplayerRecoveryState.cs:70-82`（`result.currency = player.carriedConsumables.Currency`，同一函数里还有 `keys/blanks/guns/passives/actives`）与 `:340-355`（单一 `Encode*` + magic/format 头）。恢复时也是同一份一起写回（`:300-312`）。⇒ 即使落在 0.5s 窗口里，回滚会让**余额与...
- **未做的事（按清单条件省略）**：**没有**给 `ShopItemController` 扣款加"立即持久化"钩子。清单写的是"*若确认有此风险* → …"，上述两条证据把它否掉了；加分分钟级别的钩子只会把 ≤0.5s 的窗口缩到 ~0，代价是多一个商店前缀与一次额外写盘（收益不成比例）。若将来 `clientRecoveryTimer` 的 0.5s 心跳被移除，本项需重新评估。

<!-- [恢复缺口 行约 1896–1901] 该行段未被任何一次读取/grep 覆盖 -->

- **理由 1（写盘并非只在网络收入时发生，而是有 0.5s 心跳）**：客户端的恢复日志 `PersistClientRecovery()` 由 **周期性 tick** 驱动 —— `src/EtgMultiplayerReconnect.cs:376-381`：`clientRecoveryTimer -= dt; if (clientRecoveryTimer <= 0f) { clientRecoveryTimer = 0.5f; PersistClientRecovery(); }`。而 `PersistClientRecovery` 用 `lastClientJournalBytes` **逐字节比对**，只要余额变了就会落盘（`src/EtgMultiplayerReconnect.cs:238-248`）⇒ **一次纯本地扣款最迟 0.5s 内写盘**，不是"只在收到网络收入提交时"。清单担心的"完全不写盘"不成立。
- **理由 2（回滚是**整份快照**，钱和东西一起回，不产生凭空多的钱）**：客户端日志把 `currency` 与**背包**写在同一份 payload 里 —— `src/EtgMultiplayerRecoveryState.cs:70-82`（`result.currency = player.carriedConsumables.Currency`，同一函数里还有 `keys/blanks/guns/passives/actives`）与 `:340-355`（单一 `Encode*` + magic/format 头）。恢复时也是同一份一起写回（`:300-312`）。⇒ 即使落在 0.5s 窗口里，回滚会让**余额与已购物品同时退回**，不会出现"物品还在、钱回来了"或反之；清单所述的"凭空多出钱"路径不成立（最坏是一次**一致性回退**，且窗口 ≤0.5s）。

<!-- [恢复缺口 行约 1904–1906] 该行段未被任何一次读取/grep 覆盖 -->

## 附 D：下一批线协议改动草案（`Revision` 64 → 65）
- **`Beholster` 是唯一 Jam 后改变攻击模式的 Boss**（4 火箭而非 2）
- **`Trigger Twins` 在 7+ curse 时各自独立判定**——可能一只 Jam 一只不 Jam
- **`Double Lich`：普通 Lich 永不 Jam，第二只永远 Jam**
- **现象**：快照单包 **n=72**、frozen enemies **65–86**，**远超单房间正常 <20**
- **要查**：viewport 激活范围是否正确（是否把全层敌人都同步了）
- **相关**：`EtgMultiplayerEnemyViews.cs`（0x7B 视口上报）、敌人的激活/可见性判定
- **为什么要查**：若范围过大，会**放大** P0/P2 的带宽与收包压力（虽然不是帧耗主因）
- **⚠️ 优先级**：**不构成**本次帧耗主因，属**存疑待查**。若 V-1 归档的日志显示敌人数量异常，应提升优先级

- **状态**：✅ 已查证（**结论：不是"视口算错"，而是"同步集合 = 整层敌人"的设计**；给出量化与可选收敛方案）
- **成立的事实（A 级源码）**：快照的 `alive` 集合**只按楼层过滤**，没有任何视口/半径过滤 ——
|---|---|---|---|
| **吊灯** | Keep | **是** | 挂在与**房间内开关**相连的链上；开关**位置映射按房间布局固定**。**玩家和敌人的子弹都能触发开关** |
| **锯片** | 多层 | 否 | **按房间布局的固定路径**移动 |
- **0x7B 视口的真实用途（不是用来裁剪同步集合）**：`src/EtgMultiplayerEnemyViews.cs:200-222` 的 `EnemyViewportPrefix` 把"敌人在找的那个玩家"重定向到远端玩家的视口（`plugin.TryRemoteViewport(target, out bounds)` → `remoteEnemyViewportScopes++`），服务于**跨房间 AI 目标/传送行为**；它**从未**参与 `BroadcastEnemySnap` 的集合构造
- **影响判定**：与清单的优先级注记一致 —— 它**不是帧耗主因**，但确实**放大**带宽与收包压力（与 P0-2 的内核缓冲、P2 的收包泵同向）
- **可选收敛方案（未实施，属行为变更，需裁定）**：把 `alive` 过滤到"**已唤醒房间**的敌人 + 任一本端/远端视口半径内"的并集；数据已具备（0x7B 视口矩形已在 `remotePlayers` 侧解出）。
  - 收益：休眠房间的敌人不再每 0.1s 同步
  - 风险：客户端走进某房间的瞬间该房间敌人可能"补出现"；缓解是每轮全量重发 + 主机权威的房间唤醒
| **活板门** | 多层 | 否 | 踩上延迟塌陷 |
| **塌方** | Mine | **是** | 射红色柱塞 → 落石；**落石撞击会像爆炸一样点燃油** |
- **`Beholster` 是唯一 Jam 后改变攻击模式的 Boss**（4 火箭而非 2）
**注意**：大多数陷阱**免疫时间停止效果（Aged Bell）**。被炮塔/矿车炮塔/旋转火杀死 → 死因显示 **"your own slow reflexes"**。
  - **V-3**：✅ **已定案并修复**（本条原先写"查证未决"，第 27 轮续⑮ 按 F.51 / F.96–F.102 更正）：定向 boss 跑批抓到真实缺口（Master Round 走共享基座 ⇒ 四人里只有主机拿到），收束到客户端 `pendingPickupSpawns` 物化器不排空；修复后三个门禁全绿、客户端确实建出各自的个人复制体（`build/four-player/` 的 boss 跑批 + `V3B-DROP` 零命中为证）。
#### 5.7.2 可破坏物
  - **V-5**：✅ 已查证 —— 纯本地扣款最迟 0.5s 写盘（`clientRecoveryTimer` 心跳 + 差异写盘），且回滚是整份快照（钱与物品一起回）⇒ 不需加商店钩子
  - **V-6**：✅ 已查证 —— 快照集合 = **整层**敌人（无视口过滤，`:2311`）；`n=72` 只是分片上限打满（16B/条，预算 1164B）；0x7B 视口只服务跨房间 AI 目标，不裁剪同步集合
- **结论**：**V-1/V-2/V-4/V-5/V-6 已完成**（V-1 升到 B 级并证伪了"fps 5–8"；V-2/V-4/V-5/V-6 均无需改动代码）；**V-3 查证未决**（需定向跑批，方法与判据已写入条目）
- **日期**：2026-09-19


<!-- [恢复缺口 行约 1942] 该行段未被任何一次读取/grep 覆盖 -->


## 附 A：关键文件索引

| 领域 | 文件 |
|---|---|

<!-- [恢复缺口 行约 1948–1956] 该行段未被任何一次读取/grep 覆盖 -->

| 死亡表现 | `src/EtgMultiplayerDeathFx.cs`、`EnemyDeathProfiles.cs`、`BossDeath.cs` |

<!-- [恢复缺口 行约 1958–1965] 该行段未被任何一次读取/grep 覆盖 -->

  本片取 **`0x87`** 作 `MsgCorpseState`（实现时先确认 0x87 未被占用）。
- 分发点：`src/EtgMultiplayerMod.cs:3473` 起的世界信封 `switch`（`case MsgPlayerViewport:` 同层）；
  Goop 家族的 wire 另有自己的分发（`src/EtgMultiplayerGoopWire.cs:190`），本片不进那一族。
- 发送侧：与姿态同频的世界广播（`BroadcastWorldPacket`），在 host 的每帧世界 tick 里入队
  "移动中的尸体"（枚举 `StaticReferenceManager.AllCorpses`，只取 `DebrisObject.IsCorpse`，

<!-- [恢复缺口 行约 1971–1978] 该行段未被任何一次读取/grep 覆盖 -->

- **两人都活着时，所有复活箱变回原类型**——**所以必须主机保存"原本是什么类型"**（地图图标不变，所以你仍能识别原始品阶）

<!-- [恢复缺口 行约 1980] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 1982] 该行段未被任何一次读取/grep 覆盖 -->


> **为什么有这一节**：`P5-6`、`P5-11`、`P5-19`（宝箱传送器部分）三项目前**被同一件事阻塞** —— 都需要**新增线上状态通道**。
> 按既有约定（每个 `Revision` 的注释都写明"这一版加了什么"），这类改动要**一次性升版**，所以先把规格列全，等用户裁定后一次落地。


<!-- [恢复缺口 行约 1987] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 1989–1992] 该行段未被任何一次读取/grep 覆盖 -->

> **为什么有这一节**：`P5-6`、`P5-11`、`P5-19`（宝箱传送器部分）三项目前**被同一件事阻塞** —— 都需要**新增线上状态通道**。

<!-- [恢复缺口 行约 1994–1996] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 1998] 该行段未被任何一次读取/grep 覆盖 -->
### D.1 现状硬数据（A 级）
- **E3（夹具注意）R1 runner 吃的是 JSON profile（`-CandidateProfile`），四开 runner 吃的是 TSV 清单（`-CandidateManifest`）**：
| 事实 | 出处 |
|---|---|
- **E1 已修（2026-09-19）**：`tests/run_r1_dungeon.ps1:516-538` 在每端结果汇总之后加了硬门——
### D.7 改动四：`P5-7` 神龛"已用"状态（环境操作码）

<!-- [恢复缺口 行约 2009–2011] 该行段未被任何一次读取/grep 覆盖 -->

- **E3（夹具注意）R1 runner 吃的是 JSON profile（`-CandidateProfile`），四开 runner 吃的是 TSV 清单（`-CandidateManifest`）**：
 两者格式不可互换（P0-1 遗留② 的同一条根因），`-CaseSet effects` 会因 `T06-02 NOT_IMPLEMENTED` 判 INVALID。

### D.2 改动一：`P5-6` 全 20 项属性（19 项待补）

- **不要扩 `MsgVitalsReport`**：56 字节核心区**只剩 `offset+3` 一个空洞且已被 Curse 占用**；塞 19 个 float 会破帧长契约
- **建议新消息**（暂名 `MsgPlayerStats`）：`(byte slot, byte count, [byte statIndex, float value] × count)`

<!-- [恢复缺口 行约 2019–2020] 该行段未被任何一次读取/grep 覆盖 -->


### D.5 升版时要同步改的清单（一处不能漏）
### D.3 改动二：`P5-11` 生命分配器（每玩家存储）

<!-- [恢复缺口 行约 2024] 该行段未被任何一次读取/grep 覆盖 -->

- **下行状态**（暂名 `MsgHeartStorage`）：`(byte slot, byte halfHearts)` —— 只发**变化**；同一条消息可用"`slot` 全量 4 项"的紧凑形式（5 字节）在换层后做一次对账
- **两个上行事件**：存入 `(byte slot, byte heartKind)`（整心 = 2 / 半心 = 1）、取出 `(byte slot)`
4. `build_and_run.ps1` 产物哈希 → 回填本台账与 `PROJECT_STATUS.md` / `PROGRESS.md` 的基线行（`PluginVersion` / `Revision` / `recovery format`）
5. 四端**必须同版本**（握手会拒），因此四开 runner 的部署步骤要在升版后重跑一次


<!-- [恢复缺口 行约 2030] 该行段未被任何一次读取/grep 覆盖 -->

### D.4 改动三：`P5-19` 宝箱传送器（客户端宣告）
1. **是否批准 `Revision` 64 → 65**（会拒绝一切旧版本对端）
- **复用现有形态**：`MsgCoinAnnounce = 0x46` 的"客户端宣告 → 主机登记 → 重放"三件套（`src/EtgMultiplayerCurrency.cs:56,73,165-220`）
- **建议新消息**（暂名 `MsgChestAnnounce`）：`(byte token, ushort pickupId, byte packedState, float x, float y)`，`packedState` 打包 `CachedChestData` 的 `quality|glitch|rainbow|locked`（`decompiled/CachedChestData.cs:71,80,103`）

  - `r1-20260920-003605-611`（references 套件）：C 端 `failures=1`，其余三端 0

<!-- [恢复缺口 行约 2037–2038] 该行段未被任何一次读取/grep 覆盖 -->


1. `src/EtgMultiplayerProtocol.cs:244`（`Revision = 65`）+ 同文件的版本注释（按既有风格写"Revision 65 adds …"）
2. `src/EtgMultiplayerIdentity.cs:24`（镜像常量，随 `WireProtocol.Revision` 自动跟随，确认即可）

<!-- [恢复缺口 行约 2042] 该行段未被任何一次读取/grep 覆盖 -->

  - **下一步（产品侧）**：读 `RunActiveItemShieldStage` 的全部观测点（`tests/TestDungeonEffectsCases.cs:10064,10099` 附近）

<!-- [恢复缺口 行约 2044] 该行段未被任何一次读取/grep 覆盖 -->

    "C 端没收到护盾生效的复制"还是"夹具把 C 当成了发起者但实际发起者是别人"；`region` 断言 `hp 0->0` 说明
### D.6 需要用户裁定

1. **是否批准 `Revision` 64 → 65**（会拒绝一切旧版本对端）
2. 是否接受**三件一次升版**（推荐：一次升级、三次提交）
- **决定性事实**（C 端 `T06-03-1-observations.tsv` 第 133/134/136 行，两次跑逐字一致）：


<!-- [恢复缺口 行约 2052] 该行段未被任何一次读取/grep 覆盖 -->


- 复用 `MsgEnvironmentState`（`0x7D`）/`MsgEnvironmentAck`（`0x85`）的**定长包 + 操作码 + 事务号**骨架（`src/EtgMultiplayerEnvironment.cs:1143-1200,1223-1240`；`packet[24]` = 操作码，现有 `EnvironmentFlipRequest = 5`）
- **新增一个操作码**（如 `EnvironmentShrineRequest = 6`）：载荷 = 神龛对象 id + 交互者槽位；主机校验（对象在册、本层未消耗、玩家在交互距离内）后**标记消耗 + 广播**，各端按原生入口重放"用掉"（`DeregisterInteractable` + 对应动画）

<!-- [恢复缺口 行约 2056] 该行段未被任何一次读取/grep 覆盖 -->


### D.9 改动六：`P2-9` 重连后的可靠流水位（待证后再定）
### D.8 改动五：`V-1` 遗留② 每连接累计发送计数（内核丢弃的口径）

- 用户态在 Windows 上拿不到 UDP 内核丢包计数；诚实口径是"**对端自报发送数 vs 本端解码数**"
- 建议挂在既有的周期性控制消息上（心跳 `MsgHeartbeat = 0x02`，`ControlScopedTypes` 成员）：各加 4 字节累计数据报数；接收端按 (epoch, binding) 记基线并报差值
 **要做**：① 基线用 `-CaseSet all`（旧的绿灯跑 `r1-20260919-213312-979/control/commands.tsv`
### 附 E：本轮新发现的遗留（执行者 2026-09-19 记）

<!-- [恢复缺口 行约 2065] 该行段未被任何一次读取/grep 覆盖 -->

- **E1（门禁质量）`run_r1_dungeon.ps1` 在 `checks=0` 时仍报 `infra=PASS`**：本轮用
- 现状（2026-09-19 核查）：`P2-9` 描述的"重连只清 peers/remotePlayers/mySlot、不重置可靠流"**可能已被 R2 的 origin-binding 重设计覆盖**——`ReleasePeerOrigin` 把 `originBinding=0` 并清 `incarnationId`（`src/EtgMultiplayerIdentity.cs:143-149`），而可靠流的命名空间是 `NamespaceKey(wireSessionId, incarnation(=binding key), floor, domain)`（`src/EtgMultiplayerProtocol.cs:770-800,806-820`）⇒ 重连后两端都在**全新命名空间**里从 `terminalPrefix ...
- **仍需证**：客户端侧**发送端**（`ReliableTransactionSender.nextSeq`）是否也随绑定重开；若它是插件级单例且不重置，则客户端→主机方向仍会错位
  `A/case-catalog.tsv` 里有 39 个用例、`A/dungeon-A.tsv` 显示 `facility=valid floor=1` ——
  **用例一个都没执行却判 PASS**。这与既有缺陷同类（`run_four_player.ps1:1450-1476` 注释里记的

<!-- [恢复缺口 行约 2071] 该行段未被任何一次读取/grep 覆盖 -->


- **E1（门禁质量）`run_r1_dungeon.ps1` 在 `checks=0` 时仍报 `infra=PASS`**：本轮用
  `-Scenario dungeon -LaunchGame -CandidateProfile <json>` 跑了两轮，四端都是
- **E1 已修（2026-09-19）**：`tests/run_r1_dungeon.ps1:516-538` 在每端结果汇总之后加了硬门——

<!-- [恢复缺口 行约 2079–2081] 该行段未被任何一次读取/grep 覆盖 -->

- **偷窃**：物品标签变红 + `<steal>`。Bello：**第 1 次 100% 未被发现**，第 2 次 50%，之后 20%。其它商人：第 1 次 100%，之后 20%。被抓 → Bello **本局关闭**（含后续层）；其它商人**仅本层关闭**。每次偷窃 **+1 Curse**。`Grappling Hook` / `Directional Pad` 可能第 1 次就被发现，但**你仍保留物品**。存档累计 10 次偷窃 → Woodsie Lord + Shelleton Key。**Clone 复活不会恢复 Bello**。黑市各商人**独立计偷窃次...
- **Lord of the Jammed 进店** → Bello 消失但**下一层回来**。
- **玻璃柜**（Gungeon Proper 商店）：Prime Primer 未交付时 ≥110 coin；Bullet-Past 建成后 **Gnawed Key 1000 coin，可跨多局支付**，之后 **115 coin**。**玻璃柜里的东西可以被偷**；偷走未付清的 Gnawed Key **不会**设定 115 价格、也**不算购买**。
- **Payday 物品**（Clown Mask / Drill / Loot Bag）：解锁前 5% 商店概率；**持有 "Biggest Wallet" 成就则 100%**；价格 **9999 coin**；必须偷或逼 Bello 离开，此时它们**不消失且价格归 0**，然后永久解锁。


<!-- [恢复缺口 行约 2087] 该行段未被任何一次读取/grep 覆盖 -->

- **遗留（夹具侧，非本轮必须）**：C 为什么会在该阶段被环境伤害打倒（哪个阶段的真实伤害/地形效果持续伤到它）
  值得单独查一次；当前修法已让该阶段对"被中途打倒"具备自愈与 infra 暴露能力。
- **接收端动作**：把**本端玩家**的槽位写进原生静态 `HeartDispenser.CurrentHalfHeartsStored` ⇒ 原生 `heart_dispenser_idle_empty/full` 动画、`MinimapUIController.cs:366-368` 的地图左下角计数、`EmptyBottleItem.cs:292-308` 的装瓶**全部零改动可用**

<!-- [恢复缺口 行约 2091] 该行段未被任何一次读取/grep 覆盖 -->

    在这批候选上的分歧，而不是继续猜命令行。
- **E3 已记（命令格式）**：R1 runner 用 `-CandidateProfile <json>`；四开 runner 用 `-CandidateManifest <tsv>`。
  另注意：**改动 `tests/*.ps1` 后必须重新生成候选 profile**，否则 `R1_INVALID INVALID candidate input differs: multiplayer_mod/tests/run_r1_dungeon.ps1`
  （本轮的实测：改完 runner 立刻跑 → INVALID；重新 `python build/_r8_make_profile.py` 后正常进入运行）

- **E4 已解（2026-09-19）**：**用例确实在执行**，之前"选 37 却 arm 0"是**入口用错**+**判据用错**两件事叠加：

<!-- [恢复缺口 行约 2098–2102] 该行段未被任何一次读取/grep 覆盖 -->

- **用水属性枪射嘴**（Mega Douser / Siren / Barrel / Glacier / Bubble Blaster / Bubble Lead / Starpew / Tear Jerker；**Compressed Air Tank 不行**）会吐出一个随机 **A/S** 物品——**Rainbow 局也有效**。
- **LotJ 在里面** → 所有商人停止出售。

<!-- [恢复缺口 行约 2105] 该行段未被任何一次读取/grep 覆盖 -->

#### 5.11.6 货币细节


<!-- [恢复缺口 行约 2108–2110] 该行段未被任何一次读取/grep 覆盖 -->

  于是随后的"窗口结束后同一发子弹真的打伤未受保护者"断言必然失败。选中的 6 个用例是
  `HUB-01 / FIXTURE-01 / T04-01 / T05-02 / T06-03 / HUB-02`，护盾用例应是其中之一（T05-02 或 T06-03）。
  下一步：单跑该用例（`-CaseSet <用例 id>`）确认是可复现的产品缺陷还是夹具时序问题。
- **P5-24① 的正确命令已确定**：`-RoomSet all -CaseSet T06-01 -LaunchGame -CandidateProfile <json>`
  （T06-01 是逐格 goop 比对用例，不在 `references` 套件的默认选择里）。

- **E5 已确定性复现（2026-09-19，2/2 跑）**：用例 **`T06-03`**（`TestDungeonEffectsCases.RunBlankEventsCase`，
> 内含 `RunActiveItemShieldStage("active-item-shield")`）单跑命令
  `run_r1_dungeon.ps1 -Scenario dungeon -RoleCount 4 -CaseSet T06-03 -LaunchGame -CandidateProfile <json>`：
  - `r1-20260920-003605-611`（references 套件）：C 端 `failures=1`，其余三端 0
  - `r1-20260920-004537-790`（单跑 T06-03）：**再現**，C 端 `checks=129 failures=1`，A/B/D 全 0
  - 失败行（两次逐字相同）：
    `PRODUCT-FAIL active-item-shield after the window ends the same shot really hurts the unprotected initiator
    (item[447 EitrShield maxShieldTime=4] seen=False stoppedAbove=False diedAtGround=False hp 0->0 remaining=0 hpAfterLate=0)`

<!-- [恢复缺口 行约 2125–2126] 该行段未被任何一次读取/grep 覆盖 -->

- **LotJ 在里面** → 所有商人停止出售。

<!-- [恢复缺口 行约 2128–2131] 该行段未被任何一次读取/grep 覆盖 -->

### E5 复核更新?026-09-19 深）?上面?产品?方向**已证据推翻**

- **决定性事实**（C 端 `T06-03-1-observations.tsv` 第 133/134/136 行，两次跑逐字一致）：
  - `ORD 133 … item[447 EitrShield maxShieldTime=4] at=(259.5, 126.5)`（使用确实发起了，位置正常）
  - `ORD 134 … body=(0.0, 0.0) … hpDuring=0 hpAfterShot=0 … active=0 last[profile=5 item=447 ordinal=5
    point=(260.3, 127.2)] rejected[none]`
    ⇒ **mod 已受理并上报这次使用**（`profile=5`、无拒绝），失败与"护盾复制"无关。
### E5 复核更新（2026-09-19 深夜）—— 上面的"产品侧"方向**已被证据推翻**
    于是"护盾期间不掉血 / 窗口结束后应掉血"两条断言必然失败。

<!-- [恢复缺口 行约 2143–2147] 该行段未被任何一次读取/grep 覆盖 -->

  `tests/TestDungeonEffectsCases.cs:493-496 / 655-658 / 774-777` 的"给受害者足量血量再测真实伤害"约定），
  而不是找产品侧的护盾缺陷；同时追查 C 在 `T06-03` 前面阶段**为什么会掉到 0 血**（是哪个阶段的真实伤害打死的）。

<!-- [恢复缺口 行约 2150] 该行段未被任何一次读取/grep 覆盖 -->

#### E5 关闭（2026-09-19，已修并验证）
> **R8.6 thrown 线完成记录（2026-09-15，协议 27 候选 `r8-1dc09ea5b7d1`）**：T02-08 先形成真实反例——原生
> `PrepGunForThrow`+`CeaseAttack`(+`ForceThrowGun`) 让 `ThrowGun` 跑过并清空所有权，但枪**从不离手**
- **每层清零**：主机在 `HeartDispenser.ClearPerLevelData()` 后置钩子里清 4 个槽位并广播一次
> 粘滞标志（抛出返回后 6s 内 30 次探针仍 `inWorld=True`，而枪就画在手里 `underPlayer=True dist=0.81`），
> 旧相位读法据此报了 613~639 帧假"已抛出"。
> 计划 11.6 的 "late join" 已验证：新增用例 `T08-04`（目录条目 + 绑定置于 `TestCaseActions.All()` 最末、suite=`regression`、
> `NewSession`、Prepare 240/AllReady 300/Execute 600），runner 新增 `-LateJoinRole`（只能是非 host 角色，host 被显式拒绝）
> 与 `-LateJoinMarkerTimeoutSeconds`：三端先在测试层开局，主机在 T08-04 Prepare 里写 `latejoin-session.ready`
> （epoch + UTC marker），runner 等 marker 出现才启动第四端进程（超时走 bounded fallback 并把 `markerFallback` 记进
> `latejoin-facts.json`）。夹具侧：入场标记与 Prepare 的房间移动只协调早期角色（`EarlyRoles()`），`AllReady` 起才协调
> 全部角色；晚加入者走跟随者路径（不要求本地原生前门/本地生成器替换，改为要求会话原生玩家、`sessionEpoch != 0`、
> 主机同步来的测试房间）。

<!-- [恢复缺口 行约 2164–2169] 该行段未被任何一次读取/grep 覆盖 -->

2. **楼层/会话级清理**（`ResetCorpseState`）：认领、绑定、跟随者、待发移除与墓碑一起清，接在
⚠️ 关键：属性**只有在"重算"后才生效**。重算触发于：**受伤、拾取/丢弃任何物品或枪、切换手持枪**，以及各种边缘触发。**Lord of the Jammed 只在 ≥10 curse 且发生重算时才生成**——所以进新层时只要不受伤/不拾取/不换枪就能避开他。

| 属性 | 默认 | 语义 |
|---|---|---|

<!-- [恢复缺口 行约 2175] 该行段未被任何一次读取/grep 覆盖 -->


## 附 F：弱网复跑（goop 用例）—— 2026-09-19

> 对应清单 `P0-1 遗留①`「未在**弱网/丢包**下复跑『cut 停滞 → 重复 baseline announce』专项反例」。
> 命令：`run_r1_dungeon.ps1 -Scenario dungeon -RoleCount 4 -CaseSet T06-01 -LaunchGame -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3`
> 注入已确认生效：`<run>/inputs/*.json` 里 `"id": "flags-80-20-3-0", latencyMs 80, jitterMs 20, lossPercent 3`。

### F.1 夹具侧先修的缺陷（必做，否则弱网跑不出结论）

- **现象**：首跑（`r1-20260920-012208-657`）四端 `infra=INVALID`、B 端 4 条 `PRODUCT-FAIL` 全部由期限触发：
  `a live poison pool exists under the probe point here [deadline expired]`、

<!-- [恢复缺口 行约 2187–2188] 该行段未被任何一次读取/grep 覆盖 -->

- **残留（记在此备查）**：干净链路的"尸体冲量"断言对物理量阈值敏感（一次 `moved=0.07` 抖动，复跑即绿），属夹具质量问题。

<!-- [恢复缺口 行约 2190] 该行段未被任何一次读取/grep 覆盖 -->


### F.2 弱网实测结果（**新的弱网缺陷，已记为 E6**）

- 复跑（`r1-20260920-012504-369`，带期限缩放）：**形状不变** ⇒ **不是期限太紧，是真没到达**。
  - B 端：`PRODUCT-FAIL a live poison pool exists under the probe point here [deadline expired]`（此断言是产品面，因为"毒池是否到达本端"确实是产品要保证的）
  - 其余两端各 3–5 项断言即 `CASE-RESULT infra=INVALID`（用例在 007 阶段中止，后续阶段没跑）
- **四端 goop 计数（同一时刻抓）**：
  | 端 | 计数行 |

<!-- [恢复缺口 行约 2201] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 2205–2206] 该行段未被任何一次读取/grep 覆盖 -->

  - **`fbt0` / `brs≤1`**：本轮**限流器没有被触发**（没有出现"cut 停滞 → 反复要 baseline"的风暴），
    所以 `P0-1` 的限流/背压收益在**本配置下不可量化**（风暴没发生）；观测到的是另一类弱网症状。


<!-- [恢复缺口 行约 2210] 该行段未被任何一次读取/grep 覆盖 -->


- **现象**：80ms/20ms/3% 下，客户端 goop 计数为 `ops35/11 skip24 unk16`，毒池在客户端始终不出现（主机侧 `gp=11 dr10`）。
- **影响**：WeakNet 下任何"客户端必须看到某个 goop/毒池"的玩法（毒池伤害、火/电蔓延、清场判定）都会失效。

<!-- [恢复缺口 行约 2214] 该行段未被任何一次读取/grep 覆盖 -->

  再用同一命令复跑验证；夹具侧**已有** `-LatencyMs 80 -JitterMs 20 -PacketLossPercent 3` 的现成入口。

<!-- [恢复缺口 行约 2216] 该行段未被任何一次读取/grep 覆盖 -->

### E6（新发现，待排期）：弱网下 goop 到达失败（`unk16`）
- 命令（弱网）：`run_four_player.ps1 -Scenario stutter -StutterSeconds 25 -StutterEnemies 60 -StutterVariant churn -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3`
  | 端 | pumpOverflow | pumpOverflowBytes | pumpHardStop | pumpLeftoverPeak | PendingBytesMax |
  再用同一命令复跑验证；夹具侧**已有** `-LatencyMs 80 -JitterMs 20 -PacketLossPercent 3` 的现成入口。
### F.3 `P0-2①` 弱网缓冲验收（80/20/3）—— **验收面通过**，发布门失败与弱网无关
  | B | **0** | 0 | 38 | 9311 | 11769 |
- 命令（弱网）：`run_four_player.ps1 -Scenario stutter -StutterSeconds 25 -StutterEnemies 60 -StutterVariant churn -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3`
  → `build/four-player/20260920-013006-327`；B/C/D 全绿（26–27/27），**A 端 1 失败**。
  ⇒ `pumpOverflow == 0`（应用层零丢弃）四端成立；pending 峰值 3.3–12.6 KB，**未贴上限**。
- **A 端的失败是发布门的帧耗时门**：`FAIL release gate: >50ms frames 17 > allowance 4`
  （`frameP50=26.0 p95=36.0 p99=63.0 max=246.6 stalls50=17 stalls100=8`，夹具自身 `overBudget=0`）。
- **对照实验（同负载、不注入）**：`build/four-player/20260920-013131-*` → **同样失败**

<!-- [恢复缺口 行约 2231–2232] 该行段未被任何一次读取/grep 覆盖 -->

 再用同一命令复跑验证；夹具侧**已有** `-LatencyMs 80 -JitterMs 20 -PacketLossPercent 3` 的现成入口。
  | 干净链路 | 25.0 | 34.0 | 57.0 | 193.4 | 13 |
  | 弱网 80/20/3 | 26.0 | 36.0 | 63.0 | 246.6 | 17 |
  ⇒ **主机掉帧由 `-StutterEnemies 60` 这个合成搅动负载本身主导**（干净链路上就已经 13 次 >50ms），
  注入弱网只增加约 +1ms p50 与 +4 次 50ms 停顿 —— **不是**弱网引入的新缺陷，也不是 P0-2 的验收面。
  该发布门对"注入故障/合成搅动"的负载不设独立允差，属**夹具/门限口径问题**，记在此备查（不阻塞 P0-2 收口）。

<!-- [恢复缺口 行约 2239] 该行段未被任何一次读取/grep 覆盖 -->


- 命令：`run_four_player.ps1 -Scenario pickups -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3`
  → `build/four-player/20260920-013250-879`；**四端全绿**（A 205/205、B 170/170、C 162/162、D 163/163，failures=0）。
- `RECV-SLOW`（handler 毫秒）分布对比 —— 基线是清单里已归档的干净链路跑批 `build/four-player/20260919-214952-247`：
  | 端 | 干净 n / p50 / max / 合计 | 弱网 n / p50 / max / 合计 |
  该发布门对"注入故障/合成搅动"的负载不设独立允差，属**夹具/门限口径问题**，记在此备查（不阻塞 P0-2 收口）。
### F.4 `P1-2①` 弱网 `RECV-SLOW` 对比（pickups 场景，80/20/3）
  | B | 20 / 4.71 / 13.82 / 94.8 | 18 / 4.61 / 12.88 / 87.4 |
  ⇒ **次数与 p50 基本不随弱网变化**（n 9/18/17/17 vs 9/20/16/17；p50 4.3–5.4 vs 3.8–5.1），
  唯一劣化是**主机端一次 61.27ms 的 handler**（基线 8.48）——单次尖峰，不是整体抬升。
- **延迟化修复的现场证据**（同一跑的四端计数）：客户端 B/C/D 均为 **`pd15:pk4:pq0`**（C 为 `pq1`）
  —— 15 条拾取移除被移出收包泵、单次 backlog 峰值 4、最终排空（C 末帧剩 1 条），与清单里记录的 `:pd15:pk3:pq0` 一致。
- **诚实口径（遗留）**：验收要求的"前后对比"若指**修复前构建**，本轮未做（需要重建修复前的冻结候选）。
  本轮给出的是"同一构建下 干净 vs 弱网"的对比 + 修复计数器现场证据；
  若要真正的 pre/post 数值，下一步用清单里冻结的修复前候选（`build/candidates/` 的历史 profile）各跑一次同命令即可。

<!-- [恢复缺口 行约 2257] 该行段未被任何一次读取/grep 覆盖 -->


- **三跑稳定复现**（`r1-20260920-012504-369` / `-013652-616` / `-014001-346`，均 80ms/20ms/3%）：
  **三个客户端同签名** `ops49/25:skip24:dup8:unk16:def0/7..10:mm0:inv0:ru0:rr3`，毒池在客户端始终不出现，

<!-- [恢复缺口 行约 2261–2262] 该行段未被任何一次读取/grep 覆盖 -->

  若要真正的 pre/post 数值，下一步用清单里冻结的修复前候选（`build/candidates/` 的历史 profile）各跑一次同命令即可。
### F.5 `E6` 定位进展（弱网 goop `unk16`）—— 已排除两处，缺口收窄到"响应的内容"

  即 **op 到达时本端表还是空的**（`goopDefinitions.Count == 0` ⇒ 任何索引都解析为 null）。
- **缺口收窄**：调用方**确实**把被拒 op 的 id 登记了（`src/EtgMultiplayerGoop.cs:616` `if (repairable) NoteGoopUnresolved(ops[i].opId);`），
  客户端也发了 3 次重放请求（`rr3`），主机也重发了表（`dr8..10`）——但**没有任何计数器或日志能说明"主机是否把这些 op 本身重发过"**，
  1. **表项名字解析失败**（`src/EtgMultiplayerGoop.cs` Apply 路径的 `UNRESOLVED` 诊断）→ 零命中；
  2. **基线格引用未知索引**（`src/EtgMultiplayerGoopBaseline.cs` 的 `UNKNOWN definition` 诊断，含 `tableCount`/`slotNull`）→ 零命中；
  3. **表被拒绝**：`mm0`（无指纹不符）+ `inv0`（无非法丢弃）⇒ 表应用是成功的（`def0/10` 即 10 次成功应用）。
  ⇒ 因此 `unk16` 全部来自 **op 路径**（`Unknown goop definition index 0 (total=1)` 那行），
  即 **op 到达时本端表还是空的**（`goopDefinitions.Count == 0` ⇒ 任何索引都解析为 null）。
### F.6 `E6` 定案级证据（最后一环：cut 前移把"从未应用的未解析 op"判成已解决）
  客户端也发了 3 次重放请求（`rr3`），主机也重发了表（`dr8..10`）——但**没有任何计数器或日志能说明"主机是否把这些 op 本身重发过"**，
  而最终 `ru0`（未解析集合已空）与"毒池始终不存在"并存 ⇒ **要么 op 的重发没有发生、要么它被记为已解决但实际没应用**。

<!-- [恢复缺口 行约 2279–2281] 该行段未被任何一次读取/grep 覆盖 -->

  另外顺手记录：`ClearGoopState()`（`src/EtgMultiplayerGoop.cs:862`）是否清 `goopUnresolvedOpIds` —— 若清，则换层/重置会把待修 op 列表一起丢掉。

<!-- [恢复缺口 行约 2283] 该行段未被任何一次读取/grep 覆盖 -->


- **主机侧确实重发了 op**（不是只发表）：失败跑 `r1-20260920-014001-346` 的 A 端日志有 **6 条**
  `Goop journal resend queued: … ops after cut 0 for slot 1/2/3 (floor 1)`（三个客户端各两次）。
  3. `MarkGoopOpApplied`/基线校验会把 `goopCutApplied` 前推（基线的语义是"这些格子已经在本地了"）；
  4. ⇒ 只要**表为空时到达的那批 op**（`unk16`）在 cut 前推之前没被重放成功，它们就会被"cut 之下"的规则**永久判为已解决**：
     既不再请求、也不再被重发（主机重发的 op 因为 id ≤ 客户端的 cut 被 `ApplyGoopOp` 当重复丢掉 → `dup8`）。
- **修法方向（下一步实施，风险低、改动集中）**：把"cut 之下即已应用"这个隐含不变式拆开——
  当 op 因**定义缺失**被拒时，把 id 记进一个**独立的"定义受阻"集合**（不参与 cut 剪枝），


<!-- [恢复缺口 行约 2293–2295] 该行段未被任何一次读取/grep 覆盖 -->

### F.7 `E6` 闭环定位（时序 + 状态清理把修复"记了又丢"）

<!-- [恢复缺口 行约 2297–2300] 该行段未被任何一次读取/grep 覆盖 -->

 另外顺手记录：`ClearGoopState()`（`src/EtgMultiplayerGoop.cs:862`）是否清 `goopUnresolvedOpIds` —— 若清，则换层/重置会把待修 op 列表一起丢掉。
  毒池出现、用例走出 `007-corpse-known`（`R1_RESULT product=PASS`）。

<!-- [恢复缺口 行约 2303] 该行段未被任何一次读取/grep 覆盖 -->

| Rat 拳击（Punch-Out） | ✅ **host 单独对战，奖励全队共享**；本地判定 + 主机宽容窗口 | `D31` |
- **第一个修法已落地但不足**（`NoteGoopUnresolved` 的早退条件由 `opId <= goopCutApplied` 改为 `IsGoopOpApplied(opId)`，
  见 `src/EtgMultiplayerGoop.cs:1013-1022`）。复跑 `r1-20260920-014357-092`：**计数与修前逐字相同**
| Mimic 判定 | ✅ **取四人均值**，判定结果四人一致（主机权威） | `D34` |
| 速通计时器 | ✅ **不需要**，不做 4P 同步 | `D35` |
| Turbo 的 `EnemyProjectileSpeedMultiplier` | ✅ **只由 host 挂一份**（查清：原版是两人 stat 乘积，四份会变 ×2.86） | 事实 4 / `D17` |

<!-- [恢复缺口 行约 2310–2312] 该行段未被任何一次读取/grep 覆盖 -->

| 邪教徒 NPC 门禁 | ✅ **取消，全员开放**；Old Man 恢复给物品；`Number 2` 改为"全员存活时失效" | `D29` |

<!-- [恢复缺口 行约 2314–2316] 该行段未被任何一次读取/grep 覆盖 -->

| 每人独立随机装备/品质 | ✅ **采纳**（正式拍板，此前停在"当前建议"） | `D28` |
 毒池出现、用例走出 `007-corpse-known`（`R1_RESULT product=PASS`）。

<!-- [恢复缺口 行约 2319–2320] 该行段未被任何一次读取/grep 覆盖 -->

| 霸权币共享 | ✅ **各机独立** | `D32` |
 确认 A/B 两种改法都不改变 clean 跑的结果（防回归）。

<!-- [恢复缺口 行约 2323–2328] 该行段未被任何一次读取/grep 覆盖 -->

  确认 A/B 两种改法都不改变 clean 跑的结果（防回归）。
### F.8 `E6` 新的领先指标：客户端 **baseline 安装与主机原生格不一致**（修复轨迹已拿到）

- **修复轨迹（B 端 `r1-20260920-014357-092`，日志原文）**：
  | 第几次 | 原因 | cut | expected | unresolved |

<!-- [恢复缺口 行约 2334–2336] 该行段未被任何一次读取/grep 覆盖 -->

- ~~原版 Vorpal 暴击 / Mimic 求和的真实代码位置~~ —— ✅ `D18`/`D19`/`D34` 不再需要核实原版求和公式
- ~~4P 下角色槽位如何分配~~ —— ✅ 由 `D29`/`D30` 的"取消邪教徒专属语义"覆盖，不再需要单独裁定"谁是玩家1"

<!-- [恢复缺口 行约 2339] 该行段未被任何一次读取/grep 覆盖 -->

  （主机 `host-cells.txt` 与客户端装完的格子：数量、首个不同格的 `(x,y)`、两侧 `definition/flags`），
  用同一条弱网命令复跑即可定位"是装少了、装错了格子、还是装错了类型"。
  夹具侧判据不变（`007-corpse-known` → `product=PASS`）；并且**必须**补跑一次干净链路同用例防回归。

<!-- [恢复缺口 行约 2343] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 2345–2346] 该行段未被任何一次读取/grep 覆盖 -->
### F.9 `E6` 修复尝试的回归与回退（干净链路已复核）

- **回归**：`NoteGoopUnresolved` 改判据后，干净链路同用例
  `r1-20260920-014924-129` 变为 `infra=INVALID`（`coordinator T06-01/024-reset-clean: not all roles completed their predicate`），
  且任何改动都必须同时跑"干净 + 弱网 80/20/3"两遍（本轮的教训：单跑弱网会掩盖 clean 回归）。
### F.10 `E6` 决定性数字：**分片到了 11 个，却一个都没组装/安装**

- 弱网失败跑（`r1-20260920-014357-092`）B 端 `T06-01-1-observations.tsv` 的 `baseline-check` 行（逐字）：
  `expected=387 got=0 introNormalized=0 mismatch=none installs=0 cells=0 resident=0 residentEmpty=0 keep=0
   chunks=0 parts=11 reports=0 outboxPeak=0 outboxDrains=0 windowRefused=0 ms=0.0 elapsed=0.2`
- 读法：
  且任何改动都必须同时跑"干净 + 弱网 80/20/3"两遍（本轮的教训：单跑弱网会掩盖 clean 回归）。

<!-- [恢复缺口 行约 2362] 该行段未被任何一次读取/grep 覆盖 -->

  - `windowRefused=0`、`outboxPeak=0`、`reports=0` ⇒ 不是接收窗口拒绝、也不是上报缺失。
  **不会重新要一次 Begin**，于是永久停在 `installs=0`（夹具侧表现为 `… native cells [deadline expired]`，用例在 007 前中止）。
- **下一步（可直接实施）**：
  1. 在基线 Begin 的接收处与分片挂载处各加一条限量日志（Begin 是否到达、携带的 chunk 数、当前挂载的分片数、超时后是否会丢弃）；
  2. 给"挂载了分片但迟迟没有 Begin"的状态加**超时重问**（复用 `RequestWantBaseline` 的限流器，避免 P0-1 的快照风暴）；
  3. 验收：弱网同命令下四端 `installs>0`、`got=387`、用例走出 `007-corpse-known`（`product=PASS`），
     并**必须**同跑一次干净链路防回归（F.9 的教训）。
### F.11 `E6` 两次主机侧尝试均无效 ⇒ 缺口在"分片级重传"，不在时序

- **尝试 1**（Begin 因缺表被拒时同时打开 `goopBaselineRequested`，让客户端去要真实格子）：
  弱网复跑 `r1-20260920-015535-464` → `baseline-check … parts=**14** chunks=0 installs=0`，`gp` 计数行**逐字不变** ⇒ 无效，已回退。
- **尝试 2**（主机每次发送基线前**同步补发定义表**，想保证 Begin 之前表就绪）：
  弱网复跑 `r1-20260920-020019-995` → 计数**再次逐字不变**（`parts=14 chunks=0 installs=0`）⇒ 无效，已回退
     并**必须**同跑一次干净链路防回归（F.9 的教训）。

<!-- [恢复缺口 行约 2379] 该行段未被任何一次读取/grep 覆盖 -->

- **当前净状态**：`src/` 只保留两个**只读诊断**；两次修复尝试均已回退（各自留下了实验记录注释）。

<!-- [恢复缺口 行约 2383–2390] 该行段未被任何一次读取/grep 覆盖 -->

- **根因（定量）**：弱网 80/20/3 下客户端 `Goop baseline 1 announced: 9 chunks`，但只组装出 **8** 块
  （新增诊断 `:bmount8:bwhole8:bmiss0`）——第 9 块的分片**全部丢失**；基线**没有按块/按片重传**，
  而唯一的兜底 `TickGoopBaselineWatchdog()`（P0-2 写的"已公告但未完成就重拉快照"）开头是
  `if (clientGoopBaselineId == 0 || clientGoopBaselineHash == 0) return;` —— **`hash == 0`（从未验证）时直接退出**，
  若确是"半满"，修法就是给基线分片加**按 chunk 重问**（复用 `RequestWantBaseline` 的限流，或新增仅重传缺块的请求）。
### F.12 `E6` **已修复**：基线"未收齐"没有任何重传，且看门狗把它排除在外


<!-- [恢复缺口 行约 2400–2402] 该行段未被任何一次读取/grep 覆盖 -->

     —— 避免一个耗时超过 TTL 的**健康**大传输被误判为停滞（防 P0-1 的快照 churn）。
- **弱网验证（效果显著）**：`r1-20260920-021745-457` B 端 `baseline-check`：
  `expected=387 got=387 installs=3 cells=387 resident=387 keep=387 chunks=9`（**t≈37.7s** 即完成；
  修前是 t≈101s 仍 `got=0 installs=0`）；`poison pool exists under the probe point` 与
  `baseline install matches …` 两条失败**消失**。
- **干净回归（必须项）**：`r1-20260920-021933-837` → 四端 `infra=PASS product=PASS`（A 85 / B 84 / C 87 / D 86，failures=0）。
- **E6 收口后剩下的（属另一条链，已单列）**：弱网下仍有每端 2 条失败——
  `… death reached this receiver as a death record` 与 `… cause flag really arrived on B (poisoned=0)`
  ⇒ 中毒死亡记录/因果标志在弱网下的到达问题，与 `P3-1`（死亡描述符冗余）的弱网遗留同源，下一项处理。
### F.13 `E7`（= `P3-1` 的弱网遗留）：弱网下中毒死亡**描述符未到达**客户端

- **现场**（弱网 80/20/3，`r1-20260920-021745-457`，goop 到达问题修好之后剩下的两条失败）：
  - 客户端 B/D：`PRODUCT-FAIL … death reached this receiver as a death record` 与
    `… cause flag really arrived on B (poisoned=0)`；
  - 观测行（B，t=43.6s）：`poison-death … statusPoisoned=0 deathsReceived=0 victimLast=none`、
  ⇒ 中毒死亡记录/因果标志在弱网下的到达问题，与 `P3-1`（死亡描述符冗余）的弱网遗留同源，下一项处理。

<!-- [恢复缺口 行约 2419] 该行段未被任何一次读取/grep 覆盖 -->


- **已知的既有短板**：`P3-1` 描述符走的是**冗余投递 2 次 / 间隔 0.15s**（保守取值），
  其清单遗留原文即"**未在弱网下量化 `deathDescriptorMisses` 的下降幅度**"。本轮实测把这条遗留坐实为**功能性失败**：
  80ms±20ms/3% 下 2 次、0.15s 的冗余窗口不足以让描述符到达。
- **下一步（下一步做）**：
  1. 先取该跑的 `deathDescriptorsSent`（A）与 `deathDescriptorsReceived`（B/D）实测值（夹具已有读取桥 `Field<long>(…)`），

<!-- [恢复缺口 行约 2428] 该行段未被任何一次读取/grep 覆盖 -->

  2. 若"发了没到"：把冗余窗口按注入故障缩放（与 F.1 的 `FaultDeadlineScale()` 同一思路，例如次数×2、间隔×4），
     或把描述符挂到已有的可靠通道上；改完**弱网 + 干净双跑**验证（F.9 的纪律）。

<!-- [恢复缺口 行约 2431] 该行段未被任何一次读取/grep 覆盖 -->


- 两跑（`r1-20260920-022309-711`、`-022738-963`）B 端 `poison-death` 观测（逐字相同）：
    或把描述符挂到已有的可靠通道上；改完**弱网 + 干净双跑**验证（F.9 的纪律）。

<!-- [恢复缺口 行约 2435–2436] 该行段未被任何一次读取/grep 覆盖 -->

     或把描述符挂到已有的可靠通道上；改完**弱网 + 干净双跑**验证（F.9 的纪律）。
### F.14 `E7` 诊断现状：**客户端连这次中毒击杀死都没看到**，而首个产品失败会让整案提前收尾

- 两跑（`r1-20260920-022309-711`、`-022738-963`）B 端 `poison-death` 观测（逐字相同）：
  `statusPoisoned=0 deathsReceived=0 victimLast=none sent=0 dropped=0 recvTotal=1 miss=0 applied=1 causePoison=0`

<!-- [恢复缺口 行约 2442] 该行段未被任何一次读取/grep 覆盖 -->

  1. 让 R1 用例在**产品面失败**时继续往下跑（只在 **infra** 失败时中止），否则"后面的阶段"永远无法被观测；
     这是通用夹具改进，服务本项与后续所有弱网诊断；
  2. 用改好的夹具复跑弱网，拿到 A 的 `sent/dropped` 与 B/D 的 `recvTotal/miss/applied/causePoison` 全链数字；
  3. 再据此决定：是"击杀事件本身没到客户端"（→ 查敌人死亡/移除的复制路径），
     还是"描述符没发/丢了"（→ 按 F.13 缩放冗余窗口）。
### F.15 `E7` 阻塞点：**主机的协调阶段先超时**，用例对所有人提前收尾
 1. 让 R1 用例在**产品面失败**时继续往下跑（只在 **infra** 失败时中止），否则"后面的阶段"永远无法被观测；
    这是通用夹具改进，服务本项与后续所有弱网诊断；

<!-- [恢复缺口 行约 2451–2453] 该行段未被任何一次读取/grep 覆盖 -->

     还是"描述符没发/丢了"（→ 按 F.13 缩放冗余窗口）。

<!-- [恢复缺口 行约 2455] 该行段未被任何一次读取/grep 覆盖 -->


- 该跑（`r1-20260920-022738-963`）A 端（主机）最后两行：
  `FAIL coordinator T06-01/006-baseline-checked: not all roles completed their predicate`、
  1. 把故障下的期限再调高一档（例如线路含丢包时 minimum 8×，或直接由 `latency+loss` 推出更陡的曲线），
     并把**已测得的**弱网耗时写进判据（本轮实测：基线组装 ~37s 才完成）；
  2. 让用例在**产品面失败**时继续执行后续阶段（仅在 **infra** 失败时中止），这样即使某一步失败，
     后面的观测（如中毒死亡链）仍然产出——这条是纯夹具改进，服务所有后续弱网诊断。
### F.16 <标题缺失：恢复缺口> <!-- 原标题截断，未恢复；原截断文本：`E7` 全链数字（8× 期限修好后首次拿到）——**发出 1 条、两端 0 收到… -->
> 原生重置，**不清弹幕**——清弹幕属于传送器的 `DelayedReset`，不是这个物品的规则）；发起端 `ApplyEscapeRopeOnThisProcess`
- 夹具改进生效：`FaultDeadlineScale()` 对"含丢包或 ≥50ms"的档案下限提到 **8×**（上限 12×，`tests/ScenarioCoordinator.cs:69-80`），
  弱网跑批 `r1-20260920-023240-085` 因此**跑到了中毒死亡阶段**（A 端不再在 `006/007` 提前收尾）。
- 三端观测（同一阶段，逐字）：
  | 端 | 观测 |
     后面的观测（如中毒死亡链）仍然产出——这条是纯夹具改进，服务所有后续弱网诊断。

<!-- [恢复缺口 行约 2470] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 2474] 该行段未被任何一次读取/grep 覆盖 -->

- **代码现状（A 级）**：发送点在 `src/EtgMultiplayerMod.cs:2353-2365` —— 先 `BroadcastWorldPacket` 发出，
  随后按 **P3-1 的"有界冗余重播"** 排入 `PendingDeathResend`。也就是说"冗余机制是有的"，
  但客户端**一条都没收到**：3% 丢包下三份副本全丢的概率约 3e-5，因此更可能是
  **冗余重播没有真的发出**（例如队列被 `ClearDeathDescriptorResends()` 在楼层重置时清掉，
  见 `src/EtgMultiplayerMod.cs:2866` 附近的调用）或**接收侧按楼层/条件过滤掉了**。
- **下一步（两条判据，先取证据再改）**：
  1. 给 `PendingDeathResend` 的出队/发送点加**只读计数**（入队数 vs 实际发出数），复跑弱网即可判定"队列被清"还是"发了没到"；
  2. 同时记客户端丢弃的原因（楼层不匹配 / 会话闸门 / 未知敌人 id），因为 `recvTotal=0` 也兼容"包到了但被过滤"。
### F.17 `E7` 主机侧已排除：**冗余重播确实发出**，缺口在"到不了/不被接收"


<!-- [恢复缺口 行约 2485] 该行段未被任何一次读取/grep 覆盖 -->

  `deathDescriptorsSent=2`、**`deathDescriptorResendsSent=4`**（`src/EtgMultiplayerMod.cs:1828-1841` 的出队点自带计数）
  ⇒ P3-1 的冗余重播**真的发出了**（不是"队列被清"这一支）。
- 客户端仍是 `recvTotal=0 miss=1`（F.16）⇒ 初发 + 冗余共 5 次广播**一条都没到接收侧的解析点**
  2. 同时记客户端丢弃的原因（楼层不匹配 / 会话闸门 / 未知敌人 id），因为 `recvTotal=0` 也兼容"包到了但被过滤"。

<!-- [恢复缺口 行约 2490] 该行段未被任何一次读取/grep 覆盖 -->


- 主机 A 的 diag（`dedx=sent2:app0:miss0:lgc0:dir0:ang0:pend0:**res4**`）⇒
  `deathDescriptorsSent=2`、**`deathDescriptorResendsSent=4`**（`src/EtgMultiplayerMod.cs:1828-1841` 的出队点自带计数）
### F.18 `E7` 收敛到"`0x1A` 这一类型从未到达客户端"（下一步三个探针已定）
 `deathDescriptorsSent=2`、**`deathDescriptorResendsSent=4`**（`src/EtgMultiplayerMod.cs:1828-1841` 的出队点自带计数）
- 弱网跑 `r1-20260920-023240-085`：
  - **主机**：`dedx=sent2:…:res4`（初发 2 条记录 + 冗余重播 4 次，均在 `src/EtgMultiplayerMod.cs:1828-1841` 的出队点计数）；
  - **客户端 B 的 RX 类型表**（PROFILE 行 `type=0xNN n=…`）里出现的是
    `0x01 0x02 0x03 0x06 0x07 0x0B 0x0E 0x10 0x11 0x13 0x17 0x22 0x48 0x4C 0x4E 0x4F 0x5F 0x60 0x70 0x74 0x82`
  - `n>0` ⇒ 包到了但被分发/解析拒绝（查该 type 的 dispatch 分支与版本门）。

<!-- [恢复缺口 行约 2501] 该行段未被任何一次读取/grep 覆盖 -->


- 弱网跑 `r1-20260920-023240-085`：
  - **主机**：`dedx=sent2:…:res4`（初发 2 条记录 + 冗余重播 4 次，均在 `src/EtgMultiplayerMod.cs:1828-1841` 的出队点计数）；

<!-- [恢复缺口 行约 2505–2509] 该行段未被任何一次读取/grep 覆盖 -->

- 备注：夹具侧的 8× 期限（F.15）是让这条链可观测的前提，已保留。
### F.19 `E7` 发送侧已修（按成败计费）→ 缺口确认为**客户端一侧**，并留下待验项

- **改动**（`src/EtgMultiplayerWorld.cs` + `src/EtgMultiplayerMod.cs`）：
  1. `BroadcastWorldPacket` 由 `void` 改为**返回 bool**（`WrapWorldPacket` 返回 null 时 `false` 并计

<!-- [恢复缺口 行约 2515–2516] 该行段未被任何一次读取/grep 覆盖 -->

- 备注：夹具侧的 8× 期限（F.15）是让这条链可观测的前提，已保留。

<!-- [恢复缺口 行约 2518] 该行段未被任何一次读取/grep 覆盖 -->

- **复跑结果**（弱网 `r1-20260920-024007-805`）：主机 `dedx=sent2:ns9:res4:rdef0:…`
- **干净链路回归（已做，通过）**：`r1-20260920-024246-804` → 四端 `infra=PASS product=PASS`

<!-- [恢复缺口 行约 2523–2533] 该行段未被任何一次读取/grep 覆盖 -->

  （若是后者，`ns9` 那 9 次丢弃里很可能就包含它们——需在描述符发送点单独计数 `ns` 的增量）。
### F.20 `E7` 决定性线索：客户端**因"会话未就绪"丢了 74 个世界数据报**（描述符极可能在其中）

- 豁免清单改动（把 `MsgEnemyDeath` 加进 `IsBudgetExemptDatagram`）后复跑 `r1-20260920-024548-076`：
  客户端仍 `recvTotal=0 miss=1` ⇒ **不是预算/积压丢弃这条路径**（改动保留：描述符与 spawn/remove 同等对待本身是对的）；

<!-- [恢复缺口 行约 2539–2543] 该行段未被任何一次读取/grep 覆盖 -->

     或把描述符的重播预算与"对端会话已就绪"绑定（我已把重播改为"只在真发出时计费"，再补"会话未就绪则推迟"）。
- **验收（不变）**：弱网 `-CaseSet T06-01 -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3` 下
  客户端 `deathsReceived>0` 且 `causePoison>0`（中毒死亡链两条断言不再失败），**并**干净链路同用例四端 `product=PASS`。
### F.21 `E7` 重试窗口放大后 **B 端链路已通**，C/D 仍被"按对端跳过"挡住

- **改动**：`DeathDescriptorResendCount` 2 → **6**、`DeathDescriptorResendInterval` 0.15s → **0.5s**（窗口 0.3s → 3s，有界、低频）。
- **弱网复跑** `r1-20260920-025313-074`：**B 端 `product=PASS failures=0`**，且观测为
  `deathsReceived=1 recvTotal=1 applied=1 causePoison=1` ⇒ **中毒死亡链端到端打通**（描述符到达、应用、毒因位到达）。
- **C/D 仍失败**（`recvTotal=0 miss=1`）：同一广播、同一时刻，B 收到而 C/D 没有 ⇒ 不是随机丢包，而是
  客户端 `deathsReceived>0` 且 `causePoison>0`（中毒死亡链两条断言不再失败），**并**干净链路同用例四端 `product=PASS`。

<!-- [恢复缺口 行约 2554] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 2558–2560] 该行段未被任何一次读取/grep 覆盖 -->

 ⇒ 判定为**抖动**（不是本次改动引入）；该断言对物理量阈值敏感，属夹具质量问题，记在此备查。

<!-- [恢复缺口 行约 2562–2563] 该行段未被任何一次读取/grep 覆盖 -->

  ⇒ 判定为**抖动**（不是本次改动引入）；该断言对物理量阈值敏感，属夹具质量问题，记在此备查。
- **验收（不变）**：弱网下四端 `deathsReceived>0`、`causePoison>0` 且该阶段两条断言不再失败（当前 B 端已达成，C/D 待按下一步修复）。
### F.22 `E7` **已修复并双证**：对端恢复时补播"最近死亡描述符"

<!-- [恢复缺口 行约 2567] 该行段未被任何一次读取/grep 覆盖 -->

- **修法（三步，均小改）**：

<!-- [恢复缺口 行约 2569–2571] 该行段未被任何一次读取/grep 覆盖 -->

- **验收（不变）**：弱网下四端 `deathsReceived>0`、`causePoison>0` 且该阶段两条断言不再失败（当前 B 端已达成，C/D 待按下一步修复）。

<!-- [恢复缺口 行约 2573] 该行段未被任何一次读取/grep 覆盖 -->

     （`assignedSlot <= 0` 或 `lastRx >= PeerTimeout`），用例自带的 client-kick/reset 阶段正把 C/D 放在这个状态里。
- **修法（三步，均小改）**：
  1. `BroadcastWorldPacket` 改为**返回 bool**（会话闸门挡掉 = `false`），描述符重播**只在真发出时计费**；
  - 观测：B `recvTotal=1 applied=1 causePoison=1`、C 同、**D `recvTotal=7`**（恢复后补播把它缺席期间的描述符补上了）。
- **干净链路回归（必须项，通过）**：`r1-20260920-030407-715` → 四端 `infra=PASS product=PASS`（85/84/87/86，failures=0）。
- **说明**：弱网跑批的 `infra=INVALID` 仍是"用例在某协调阶段提前收尾"的既有现象（与产品面无关，
  `product=PASS` 是该项验收目标）；若后续要把弱网跑批也做成 `infra=PASS`，应排查 coordinator 阶段的窗口
  （F.15 已把期限下限提到 8×，仍有一处未覆盖的收尾点）。
- **残留（记在此备查）**：干净链路的"尸体冲量"断言对物理量阈值敏感（一次 `moved=0.07` 抖动，复跑即绿），属夹具质量问题。
### F.23 `P5-20/V-2` 同种子夹具：**可比对的产物是 `MAP` 布局行，不是 `room-validation.tsv`**

<!-- [恢复缺口 行约 2584–2588] 该行段未被任何一次读取/grep 覆盖 -->

- **残留（记在此备查）**：干净链路的"尸体冲量"断言对物理量阈值敏感（一次 `moved=0.07` 抖动，复跑即绿），属夹具质量问题。

<!-- [恢复缺口 行约 2590–2591] 该行段未被任何一次读取/grep 覆盖 -->

- **先踩的坑（重要，避免后人重走）**：`inputs/room-validation.tsv`（`GROUP/T00HUB/T01 … 尺寸 SHA256`）是
  **静态测试资产校验**，与运行时种子无关 —— 用它做"同种子两跑一致"会得到**空洞一致**（我实测两跑逐字节相同，

<!-- [恢复缺口 行约 2594–2597] 该行段未被任何一次读取/grep 覆盖 -->

 **静态测试资产校验**，与运行时种子无关 —— 用它做"同种子两跑一致"会得到**空洞一致**（我实测两跑逐字节相同，

<!-- [恢复缺口 行约 2599–2602] 该行段未被任何一次读取/grep 覆盖 -->

### F.24 `P5-20/V-2` 负对照**失败**：R1 夹具的 `MAP` 布局行**与种子无关** ⇒ 该产物不能用来测 V- |
 否则会以启动/资产错误收场（本轮 12345 的失败是启动抖动，不是资产问题，但这条约束要在夹具里写明）。

<!-- [恢复缺口 行约 2605–2608] 该行段未被任何一次读取/grep 覆盖 -->

  否则会以启动/资产错误收场（本轮 12345 的失败是启动抖动，不是资产问题，但这条约束要在夹具里写明）。

<!-- [恢复缺口 行约 2610] 该行段未被任何一次读取/grep 覆盖 -->


- 新增可复用比较器 **`tests/compare_layout.ps1`**（剥掉日志时间戳后比较 `MAP … flow=F…` 行；
  正对照：同种子两跑 `r1-20260920-030407-715` vs `-030712-299` → **IDENTICAL** ✓）。

<!-- [恢复缺口 行约 2614–2618] 该行段未被任何一次读取/grep 覆盖 -->

### F.25 `P5-3②` Spice / Cigarettes / Iron Coin —— **均已定性：无需物品级代码，语义由"原生 stat + 复制"承接**

<!-- [恢复缺口 行约 2620] 该行段未被任何一次读取/grep 覆盖 -->

 只把它要比较的产物换掉即可。

<!-- [恢复缺口 行约 2622] 该行段未被任何一次读取/grep 覆盖 -->

  那属于 `P5-19/P5-22` 的房间状态同步范围，届时再评估。本节结论到此为止。

<!-- [恢复缺口 行约 2624] 该行段未被任何一次读取/grep 覆盖 -->

  只把它要比较的产物换掉即可。

<!-- [恢复缺口 行约 2626] 该行段未被任何一次读取/grep 覆盖 -->

  **敌人死亡档案 / goop 单元 / 原生适配器**，**没有**任何"玩家状态 meter"的上线通道 ⇒ 与台账 §1560 的记载一致。
| 物品 | 原生实现事实（A 级） | 在 mod 里的归属 | 结论 |
|---|---|---|---|

<!-- [恢复缺口 行约 2630] 该行段未被任何一次读取/grep 覆盖 -->

- **遗留**：若将来发现 Iron Coin 在**非主机**上使用后需要**主机侧**的房间状态迁移（例如清房判定/敌人归属随人换房），
  那属于 `P5-19/P5-22` 的房间状态同步范围，届时再评估。本节结论到此为止。
### F.26 <标题缺失：恢复缺口> <!-- 原标题截断，未恢复；原截断文本：`P5-25②` 玩家 6 种 meter —— 逐项定性：**机制后果已被既有通… -->
  那属于 `P5-19/P5-22` 的房间状态同步范围，届时再评估。本节结论到此为止。

<!-- [恢复缺口 行约 2635–2637] 该行段未被任何一次读取/grep 覆盖 -->


  那属于 `P5-19/P5-22` 的房间状态同步范围，届时再评估。本节结论到此为止。

<!-- [恢复缺口 行约 2640] 该行段未被任何一次读取/grep 覆盖 -->

| **中毒** | meter 满则掉血；死亡原因标志 | ✅ 掉血走生命上报；死亡原因标志已在 `E7` 修复 | 他人视图的**中毒表现**（可选） |
- **证据**：`grep -rn "IsBurning|IsPoisoned|IsFrozen|FireMeter|PoisonMeter|burning|poisoned" src/*.cs` 的命中**全部**属于
  **敌人死亡档案 / goop 单元 / 原生适配器**，**没有**任何"玩家状态 meter"的上线通道 ⇒ 与台账 §1560 的记载一致。

<!-- [恢复缺口 行约 2644] 该行段未被任何一次读取/grep 覆盖 -->

| **愤怒** | 使用者自身 buff | ✅ 本地 | 他人视图表现（可选） |

- **结论**：台账把这一项标为"**表现级，可选**"是**正确**的 —— 六种 meter 中**没有任何一种**的**机制后果**需要新增同步；
  缺的只是"别的玩家在自己屏幕上看到你身上着火/中毒/变石头"的视觉效果。
- **如果将来要做（recipe，勿单独改协议）**：给 `PlayerVitals` 报文加一个 **状态位字节**（fire/poison/stealth/petrified/rage），
  随生命上报一并广播；渲染端在**他人 avatar** 上加对应 VFX。**注意**：这属**线格式变更**，
  必须并入附 **D.8** 的批次（`Revision 64→65`，与 `P5-6/P5-11/P5-19/P5-7` 同批升版），**不得**单独升版。
- **风险提示**：石化若将来要给主机参与判定（例如被石化者能否被抓/能否判定死亡），则**不再是表现级**，需回到机制层重评。
### F.27 `V-6②` frozen 体客户端成本实测 —— **小且有界，无需视口裁剪**（附数字）

- **取样**：`build/four-player/r1-20260920-030712-299`（四端 `infra=PASS product=PASS`），统计"本端正在驱动的 frozen 体数量"与 `PROFILE` 窗口里 `ghosts` 相位耗时。
- **frozen 体驱动数量（各端出现次数 / 计数）**：
## 实机联机测试新发现（用户 2026-09-20 反馈，必须收口）

<!-- [恢复缺口 行约 4273] 该行段未被任何一次读取/grep 覆盖 -->

### [ ] **P5-28 倒地时开 ESC 菜单 ⇒ 救不起来、且此后再也无法救援**（实机复现）

<!-- [恢复缺口 行约 4275] 该行段未被任何一次读取/grep 覆盖 -->

- **状态**：⬜ 未开始（仅记录 + 初判）

<!-- [恢复缺口 行约 4277–4278] 该行段未被任何一次读取/grep 覆盖 -->

  - `ApplyLocalCoopRevival()`（:560）：要求 `life.phase == LifePhaseReviveCommitted` 且 `revivedDeaths >= deaths`，
    调用 `RestoreCoopPlayer(true)` 后**无条件**把 `localLifePhase = Recovering`；
  - `RestoreCoopPlayer()`（:525）：整块恢复都挂在 `coopProtectedPlayer` 上，一旦该引用丢失（开菜单/场景切换都可能丢），
    **恢复块被整体跳过**，但末尾照样 `localDowned = false` ⇒ 调制解调器以为人活了、原生仍倒地，
    而 `revivedDeaths` 已提交 ⇒ **Host 侧 `CommitRescue` 对同一 death 直接返回 false ⇒ 永久无法再救**。
- **本轮已改（待验证）**：① 引用丢失时回退 `GameManager.Instance.PrimaryPlayer`；
  ② 恢复没真正落地时**不推进** `Recovering`，保持 `ReviveCommitted` 并在下一拍**重试**（`Player REVIVE-PENDING` 有界日志）；
  ③ `RestoreCoopPlayer` 在"没有任何可恢复对象"时直接返回、不再假成功。
- **验证方案（待做）**：扩展 T07-01（`rotating down and rescue`）夹具：倒地端在救援进度条完成的那一拍**打开 ESC 面板**
  （夹具可置 `panelOpen`/`GameManager.IsPaused`），断言：进度条完成后**下一拍**复活、`localDowned=false`、
  `REVIVE-PENDING` 出现且**随后清零**；再断言"同一 death 不会再被救"的旧语义仍然成立（不回归）。
- **状态**：✅ **已完成（见 F.152、F.153）** —— 注入原生暂停键后救援条走完的下一拍即站起且能被原生摇杆开走（`localDowned=False native health=1`）；终版实验组与对照组各四端 0 失败、`FOUR-PLAYER-PASS`（对照组 `PAUSE-MENU lines=0`）
  ① 直接调 `GameManager.Instance.Pause()` + 置 `panelOpen` ⇒ 暂停打断夹具自身等待谓词、B 端 NRE；② 直接置 `coopProtectedPlayer=null` ⇒ 同样 NRE。
  **正确做法（已派单）**：在**输入层**注入真实暂停键（入口已定位：`decompiled/GameManager.cs:2694` 的 `braveInput.ActiveActions.PauseAction.WasPressed`），
  让原生自己走 `GameManager.Pause()`（`:2238`）与设置页显示；同族范式见矿车夹具（注入摇杆）与 progress 夹具（注入 `InteractAction.WasPressed`）。
  同时修夹具的「暂停脆弱性」（关键等待改用非暂停时钟，或把注入点放在不处于等待中的相位）。
  断言：① 救援条走完**下一拍复活**；② `Player REVIVE-PENDING` 出现且**随后清零**；③ 反例回归（不开设置页救援一次成功、无 `REVIVE-PENDING`）；④ 同一次 death 不会被救第二次。
  1. 正常局里让队友倒地 → **倒地方**按 ESC 打开设置页 → 队友把救援进度条走完；
  2. 断言：进度条走完的**下一拍人就复活**（原生站立、能移动/射击），日志出现 `Player REVIVE-PENDING` 且**随后清零**（不再反复）；
  3. 反例回归：**不开菜单**的正常救援仍然一次成功、**没有** `REVIVE-PENDING`；
  4. 旧语义不回归：同一次死亡不会被救第二次（`CommitRescue` 对同一 death 仍返回 false）。
  ⇒ 通过后把结论写回本行；若仍失败，贴 `player.log` 里 `REVIVE-PENDING` 与 `RestoreCoopPlayer` 附近的行。

### [ ] **P5-29 队友退出联机再重连 ⇒ 先进大厅重选角色 ⇒ 重载后有概率丢装备**（实机复现）


- **两次夹具尝试都不成立**（都留了证据）：
  ③ 判据：重选角色并加载后，四端的库存编码逐字节一致（沿用 `V-5①d/e/f` 的逐字段比较法）。
- **状态**：✅ **已完成（见 F.146）** —— 真实「重连 → 大厅手动选错角色 → 重新加载」两条路径各 12 条 VERIFIED 且 `FOUR-PLAYER-PASS`：装备编码四端一致、手动高亮的另一角色在换层前被纠正回断线角色、恢复编码与断线前快照逐字节一致（用户裁定：维持现状，无需改码）
### F.105 `P5-28` 修复已入代码，但**夹具侧无法合成原生 ESC 菜单** ⇒ 验证改走手动复核

- **两次夹具尝试都不成立**（都留了证据）：


<!-- [恢复缺口 行约 4317–4318] 该行段未被任何一次读取/grep 覆盖 -->

- **两次夹具尝试都不成立**（都留了证据）：

<!-- [恢复缺口 行约 4320] 该行段未被任何一次读取/grep 覆盖 -->

- **修复本身（保留）**：`src/EtgMultiplayerLifecycle.cs` — ① 引用丢失回退 `PrimaryPlayer`；
  ② 恢复未落地时**不推进** `Recovering`（保持 `ReviveCommitted`、下一拍重试、`REVIVE-PENDING` 有界日志）；
  ③ `RestoreCoopPlayer` 在无可恢复对象时直接返回、不再假成功。
  4. 反例回归：正常（不开菜单）救援仍然一次成功、无 `REVIVE-PENDING`。

<!-- [恢复缺口 行约 4325] 该行段未被任何一次读取/grep 覆盖 -->

  2. 期望：A 的进度条走完后 B **不立刻**进入"已复活"假象；B 关闭 ESC 面板后 **≤1 秒内**真正复活（血量为 1、可操作）；
- **本轮实现（已合入）**：`src/EtgMultiplayerEnemyStatus.cs`
  - `FourPlayerTopology()`（4 人拓扑判定）；

<!-- [恢复缺口 行约 4329] 该行段未被任何一次读取/grep 覆盖 -->

### F.106 `P4-3`（D26）第一半**已验证**：4P 敌人血量 ×1.5 生效；Boss DPS 上限 ×2 还差一次"原生 Boss"跑

- **本轮实现（已合入）**：`src/EtgMultiplayerEnemyStatus.cs`
    单发上限 `m_damageCap`、`damage<=999 / ignoreDamageCaps` 这些**原生豁免完全不动**（免疫清单因此不受影响）。
- **读数**（`run=20260920-123842-621`，altboss bulletking，四端）：
  `ALT-BOSS-MULT slot=0..3 healthMod=1.5 levelCap=30 bossCap=-1` ⇒ **血量 ×1.5 四端一致 ✓**；
  `bossCap=-1` 是因为夹具里这具 Boss 是 `AIActor.Spawn` 手工生成的，**不带原生"Boss"标记**（没走 Boss 房流程）
  ⇒ `HealthHaver.Start` 那条分支本来就没跑。
- **下一步（收口 P4-3 的后半）**：把上限断言挪到**原生 Boss 路径**（`-Scenario boss` 里的种子加特林鸥，
- 另记：同批的 `-Scenario boss` 仍会因 `V-3b`（Master Round 四端各自一份）的已知缺口而红，与本项无关。

<!-- [恢复缺口 行约 4340] 该行段未被任何一次读取/grep 覆盖 -->

- **顺带读数（每跑自动）**：本轮 `STUTTER` p95 9.7–33.6ms 但 max **1669/1788/1842/1995ms**（四端同时）
**结论**：火炉（Keep 层灭火开 Oubliette 机关）的状态在本 mod 里**随 goop 通道自动覆盖**，不需要新增同步契约。
  下一步可顺带定位（多半是关卡加载/预制体实例化的一次性开销）。

<!-- [恢复缺口 行约 4344] 该行段未被任何一次读取/grep 覆盖 -->

### F.107 `P4-3`（D26）**收口**：4P 的 ①血量 ×1.5 ②Boss DPS 上限 ×2 都已有实测读数
- **实测**（`run=20260920-124034-398`，`-Scenario boss`，种子原生 Gatling Gull，四端）：
  `BOSS-DPSCAP slot=0 levelCap=30 bossCap=60 healthMod=1.5` ⇒ **Keep 层 = 60**，与清单表格完全一致 ✓
  （客户端 `bossCap=-1` 属**预期**：上限/累加器是**主机权威**量，客户端的复制体不走原生 `HealthHaver.Start` 的 Boss 分支）；
  altboss 路径（`run=20260920-123842-621`）另证 `healthMod=1.5` 四端一致 ✓。
- **断言已改为主机侧**（`tests/FourPlayerBossScenario.cs`：`if (role == "A") CheckProduct(...)`），避免把"客户端不持有该量"误判成失败。
- **仍未覆盖（列在待办）**：Boss Rush 无上限、单发 ≥1000 与 `ignoreDamageCaps` 的豁免（这两条是**原生行为**，
  我们的补丁没有触碰 `m_damageCap` / `damage<=999 / ignoreDamageCaps` 的判定，故按"不动即保持"处理，仍需一次定向跑取证）。
- 另记：同批的 `-Scenario boss` 仍会因 `V-3b`（Master Round 四端各自一份）的已知缺口而红，与本项无关。
### F.108 `P5-22④ 火炉状态`**收口**：无需专门通道，机制链已完整闭环（源码 + 运行期适配器双证据）

**结论**：火炉（Keep 层灭火开 Oubliette 机关）的状态在本 mod 里**随 goop 通道自动覆盖**，不需要新增同步契约。

- 另记：同批的 `-Scenario boss` 仍会因 `V-3b`（Master Round 四端各自一份）的已知缺口而红，与本项无关。

<!-- [恢复缺口 行约 4359] 该行段未被任何一次读取/grep 覆盖 -->


**结论**：火炉（Keep 层灭火开 Oubliette 机关）的状态在本 mod 里**随 goop 通道自动覆盖**，不需要新增同步契约。

**完整链条（逐环有出处）**：
1. **订阅方**：`decompiled/FireplaceController.cs:72,74` —— `Start` 把 (3,2)/(4,2) 两格的

<!-- [恢复缺口 行约 4365–4368] 该行段未被任何一次读取/grep 覆盖 -->

   - `:399` 在"新增格子"时 `goopLens.addPosition.Invoke(...)` ⇒ 走原生调用 ⇒ **同样触发第 2 步**；
   - `:315/425-435` 对"已存在的格子"只写字段 + 标脏（性能路径）：这类格子本来就已经有 goop ⇒ 火炉**早已**被浇熄，
     不会漏判。
4. **既有回归断言**（T06 系列已跑绿）：`goopNativeRestoreFails == 0`、`goopNativeEffectsDuringInstall == 0`、
   `goopNativeReads >= captured`（`tests/TestDungeonEffectsCases.cs:4302-4306`）、毒水计量表在客户端真实增长（`:3736`）。

<!-- [恢复缺口 行约 4374] 该行段未被任何一次读取/grep 覆盖 -->

**残留（低优先，记录不阻塞）**：尚无"某端倒水 ⇒ 四端火炉栅栏塌陷"的**专门**实跑用例（需 Keep 层火炉房 + 可倒的水桶）；
但按上面第 3 步的分支分析，两条路径（新增格子 / 已存在格子）都不会漏掉灭火，故本项按**已定性收口**，
如需视觉化验证可并入 `P5-22` 的后续场景批次。

<!-- [恢复缺口 行约 4378] 该行段未被任何一次读取/grep 覆盖 -->


- **关键发现（决定实现成本）**：本 mod 的拓扑是**每个进程一个本地玩家**（`PrimaryPlayer`），其余三人是**复制体（ghost）**
  ⇒ 每个进程上的原生 `MineCartController.BecomeOccupied` 只会被**本机玩家**调用一次，
2. **原点被重复缩放**。`DrawSettlementCard` 对传入的 `y`（屏幕绝对坐标）也乘了 `zoom`，
   卡片被整体挪到视口上方。实测 `20260918-161039-572`：诊断里 `at=273,228 fit=413x176` 明明在框内，
   截图上卡片只在顶部一条。修法：只缩放**卡片内部的相对尺寸**，原点保持屏幕坐标。
     其离开后交给**车上最早者**（与原生转向门 `targetRider == m_rider || (== m_secondaryRider && m_rider == null)` 语义一致）；
  2. **上车/下车**：本地玩家在矿车旁按交互 ⇒ mod 向 host 发"请求上车"（新的**加法型**消息，
     不改 `Revision`，旧端收到未知类型会丢弃）；host 校验容量/占用后写注册表并广播；下车同理；
  3. **客户端表现**：收到"我是乘员"⇒ 锁输入 + 位置钉到矿车（矿车是**原生对象**，每端同房间都存在 ⇒
如需视觉化验证可并入 `P5-22` 的后续场景批次。
### F.109 `P4-8` 矿车（D27）设计与关键发现：**一进程一玩家 ⇒ 原生 2 人上限根本不会触发**，本项几乎全在 mod 侧
- **验证（夹具，下一步）**：新建 `-Scenario minecart`：四人依次请求上车 ⇒ 断言 host 注册表 4 人、
### F.110 `V-3b` 关键时序已取证 + 一处新回归挡住了后续验证

<!-- [恢复缺口 行约 4395–4396] 该行段未被任何一次读取/grep 覆盖 -->

     用 `房间基准格 + 车格坐标` 作为共享 key 找到同一辆车）；**非驾驶者的转向天然无效**（他们不是原生 rider）；
  4. **驾驶者**：只有驾驶者这一端是真的原生上车 ⇒ 原生转向直接可用，无需额外输入通道。
- **验证（夹具，下一步）**：新建 `-Scenario minecart`：四人依次请求上车 ⇒ 断言 host 注册表 4 人、

<!-- [恢复缺口 行约 4404–4406] 该行段未被任何一次读取/grep 覆盖 -->


**② 据此已改（待验证）**：`src/EtgMultiplayerPickups.cs` 新增 `CountMasteryTokenPickup(player, state)`
（在被动件授予成功分支调用：`state.pickupId == Dungeon.BossMasteryTokenItemId` ⇒ `MasteryTokensCollectedThisRun++`
并打 `Master Round counted ...`，计数 `masteryTokensCounted`）。编译通过。

<!-- [恢复缺口 行约 4411] 该行段未被任何一次读取/grep 覆盖 -->


- **修复**：`src/EtgMultiplayerPickups.cs` 的 `CountMasteryTokenPickup(player, state)` —— 被动件授予成功且
⇒ 跑不到死亡/取件阶段。**待判**：是 `SkyRocket` 探针在机器负载下的抖动，还是本轮改动
（矿车模块 / 掌握计数 / 初始化超时 60→120s）引入的回归；下一步先跑一次**未带新改动的候选**对照。

<!-- [恢复缺口 行约 4416] 该行段未被任何一次读取/grep 覆盖 -->


- **修复**：`src/EtgMultiplayerPickups.cs` 的 `CountMasteryTokenPickup(player, state)` —— 被动件授予成功且

<!-- [恢复缺口 行约 4419–4425] 该行段未被任何一次读取/grep 覆盖 -->

### F.111 `V-3b` **收口**：四端各自拿到自己的 Master Round（`run=20260920-130751-901`）
<!-- [恢复缺口 F.111：正文未能在会话日志中恢复] -->
### F.112 **自曝事故**：我在做括号手术时把 `run_four_player.ps1` 的 **`boss` 验证分支整段删掉了**（已定位，正在恢复）
- **修复**：`src/EtgMultiplayerPickups.cs` 的 `CountMasteryTokenPickup(player, state)` —— 被动件授予成功且
- **现象**：`grep "VERIFIED boss"`/`"mastery"` 在 `tests/run_four_player.ps1` 里**全为 0**，分支链直接从
  `victory` → `altboss` → `deaths`（**没有** `elseif ($Scenario -eq 'boss')`）。
- **后果（重要）**：最近这批 `-Scenario boss` 跑的"通过"只代表**夹具自己的 Check 通过**，
  runner 侧的 boss 工件校验（assembly/health/reward/**Master Round**）**根本没执行** ——
  这也解释了为什么 `A masteries=2` 没被断言拦下。
- **成因**：我为修 `altboss` 分支的括号，先插后撤，其中一次"删掉多余的 `}`"连同**整段 boss 分支**一起被移除
  `mastery-round.tsv` 实测：`A collected=1 masteries=2`、`B/C/D collected=1 masteries=1`（与 F.111 一致）。
- **恢复方案（已派子代理执行）**：从既有 run 目录里读 `boss-assembly.tsv`/`boss-health.tsv`/`boss-reward.tsv`
  的真实列名，按列名重建 boss 分支（含 `mastery-round.tsv` 的 `collected == 1` 断言与 4 条 `VERIFIED boss:` 输出），

<!-- [恢复缺口 行约 4440–4441] 该行段未被任何一次读取/grep 覆盖 -->

  必须做**括号深度扫描**（逐行累计 `{`/`}` 并在分支级别核对），`ParseFile` 通过 ≠ 结构没坏。
### F.113 事故修复完成：`run_four_player.ps1` 的 `boss` 验证分支**已复原并有实跑证据**

- **修复方式**：子代理在归档输入快照 `build/next-round/r1-inputs-20260913-214733-320/tests/run_four_player.ps1` 里
  找到了**被删分支的原始文本**（不是凭记忆重写），按现有 4 个 tsv 的**真实列名**插回 `victory` 与 `altboss` 之间，
  并补上原版没有的 **Master Round**（`collected == 1`）一节。
- **我独立核对**：`sha256 = 584015fb680ffb096d902f0428212f14d00fa31764660aa58e06828b3040a0b6`、
  `VERIFIED boss` 出现 4 次、分支顺序 `victory(830) → boss(842) → altboss(895)`、文件仍 **CRLF+BOM**（1614 行）。
- **实跑证据**（`run=20260920-131807-793`）：四端 `A 100/100`、`B/C/D 91/91`、`failures=0`，四条 `VERIFIED boss:` 全部打印，
  其中第 4 条为"共享基座上四人各取到恰好一份（collected=1，而非 run 累计值）"✔

<!-- [恢复缺口 行约 4452–4453] 该行段未被任何一次读取/grep 覆盖 -->

  这套扫描已经写进 `RULES.md` R6，成为 `.ps1` 结构改动的硬要求。\n\n\nWall time: 0.07 seconds"}],"details":{"timeoutSeconds":300,"wallTimeMs":73.58630000054836},"isError":false,"timestamp":1789895438099}}
- 顺带读数（R3）：本轮 `STUTTER` p95 9.6–32.9ms，max **63.7 / 549 / 665 / 1947 ms** ⇒ 客户端仍有偶发长卡（与 altboss 同型）。

<!-- [恢复缺口 行约 4456] 该行段未被任何一次读取/grep 覆盖 -->


- **改了什么**（`src/EtgMultiplayerScoreboard.cs`）：
  1. 新增 `SettlementPanelScale()` = `clamp(Screen.height/1080, 1, 2.25)`（1080p 及以下保持原样，只在高分辨率放大），
     比例变化时把已建样式置空、按新比例重建；
### F.114 `P5-27` 进展：结算页字号也随分辨率走（并修掉一处自相矛盾的赋值）
     `= 20;` **无条件覆盖**（原生字号白读了）⇒ 改成 `nativeFontSize > 0 ? nativeFontSize + 4 : 20 × 缩放`；

<!-- [恢复缺口 行约 4463–4464] 该行段未被任何一次读取/grep 覆盖 -->

- **仍待**：① 4K 实机截图核验（窗口高 2160 的单实例跑）；② 队伍血条（`EtgMultiplayerHud`）已在 F.104 批次改过并待同批截图；
  ③ 记分板卡片的 `zoom` 本来就由屏高推导（`:3006 cardHeight/CardHeight`）⇒ 已自适应，无需改。

<!-- [恢复缺口 行约 4467] 该行段未被任何一次读取/grep 覆盖 -->

  3. `settlementHeadStyle(13)` / `settlementCellStyle(14)` / `settlementPickupNameStyle(9)` 全部改为 `× 缩放`。
- **现状**：编译通过（`-DeployOnly` 因矿车跑在占用游戏进程而暂缓部署，属预期；下次跑前会自动带上）。
### F.115 `P5-29` 根因分析（重连→大厅重选→丢装备）：**"先毁后立"非事务** + **角色不匹配硬失败**

<!-- [恢复缺口 行约 4473–4479] 该行段未被任何一次读取/grep 覆盖 -->

<!-- [恢复缺口 行约 4484–4485] 该行段未被任何一次读取/grep 覆盖 -->

  日志里能看到 `Client pre-load restore failed … saved character must be instantiated`；修复后装备完整回来。
### F.116 `P5-10 Magnificence`：代码已落地（717 行 + 4 钩子 + 2 个加法 opcode），公式数值待独立探针复核

- **交付**（子代理 `MagnificenceImpl`）：新文件 `src/EtgMultiplayerMagnificence.cs`（717 行）；
  接线（均为加法）：`EtgMultiplayerMod.cs`（`InstallMagnificenceHooks`/`TickMagnificence`/分发 `:4075`/`IsCompletePacket :4242,4245`/diag `mag=`）、

<!-- [恢复缺口 行约 4491–4495] 该行段未被任何一次读取/grep 覆盖 -->

 接线（均为加法）：`EtgMultiplayerMod.cs`（`InstallMagnificenceHooks`/`TickMagnificence`/分发 `:4075`/`IsCompletePacket :4242,4245`/diag `mag=`）、

<!-- [恢复缺口 行约 4497–4504] 该行段未被任何一次读取/grep 覆盖 -->

- **opcode**：`0x8E MsgMagnificenceState`（host→all，44B）、`0x8F MsgMagnificencePickup`（client→host，24B）。
- **待验**（已在做）：① 离线反射探针断言 M 公式与降级概率常数（对 `keep = 0.006260342 + 0.9935921·e^(−1.626339·M)`）；
  ② 实机：下一次四开跑读 diag `mag=` 段（item/gen/M/rev/down/tx/rx/app/pk/nadd），并用宝箱房箱子做端到端。
- **编译**：`BUILD-OK DEPLOYED-NOT-STARTED`、0 error CS（产物已含在冻结批 `md5 32b75b31a3350fe7a3799ce6116e62d9` 内）。
#### F.114 附注（可测上限，2026-09-20 实测）
  若用户要求真实 2160p 画面，需要换一台 4K 显示器或改抓帧缓冲（引擎侧截图）。
### F.117 `P5-10` 公式**独立探针已验**（34/34 通过）

- 探针（不是看实现者自述，而是反射加载 `build/EtgMultiplayerMod.dll` 调它的 `*ForTest` 入口）：
  `build/probe-magnificence-20260920-132821/`（`ProbeMagnificence.cs` 630 行 / `.exe` / `run.log`，sha256 见该目录）。

<!-- [恢复缺口 行约 4515–4516] 该行段未被任何一次读取/grep 覆盖 -->

 `build/probe-magnificence-20260920-132821/`（`ProbeMagnificence.cs` 630 行 / `.exe` / `run.log`，sha256 见该目录）。

<!-- [恢复缺口 行约 4518] 该行段未被任何一次读取/grep 覆盖 -->




<!-- [恢复缺口 行约 4521–4522] 该行段未被任何一次读取/grep 覆盖 -->


### F.118 `P5-29` 修复落地（事务化 + 角色一致性），并发现一处**同型残留**

- **改了什么**（子代理 `RecoveryTransactional`）：
  - `EtgMultiplayerRecoveryState.cs`：`ApplyRecoveryInventory` 改为**两阶段**——阶段一把存档里**每一件枪以外**的物件

<!-- [恢复缺口 行约 4528–4531] 该行段未被任何一次读取/grep 覆盖 -->

- **注意（与 D27 容量 4 的交互，供契约定稿）**：同房间多辆车会互相推挤并击退骑手（见 F.120），本轮实测的加速/钳位 9 就是这条路径。

<!-- [恢复缺口 行约 4533–4538] 该行段未被任何一次读取/grep 覆盖 -->

  （`CurrentSelectedCharacterFlag == null` 早退 + 高亮旗标即算通过），与 `SelectRecoveredCharacter` 是同一类问题 ⇒ 单独派单修。

<!-- [恢复缺口 行约 4540] 该行段未被任何一次读取/grep 覆盖 -->


- `src/EtgMultiplayerHostContinuation.cs` 的 `SelectCheckpointCharacter()` 原为旧写法（`CurrentSelectedCharacterFlag == null` 早退 +
- **新发现的同型隐患（待派）**：`EtgMultiplayerHostContinuation.cs:222-236` 的 `SelectCheckpointCharacter()` 仍是旧写法
  （`CurrentSelectedCharacterFlag == null` 早退 + 高亮旗标即算通过），与 `SelectRecoveredCharacter` 是同一类问题 ⇒ 单独派单修。
### F.119 `P5-29` 同型隐患（主机检查点侧）已同步修掉

- `src/EtgMultiplayerHostContinuation.cs` 的 `SelectCheckpointCharacter()` 原为旧写法（`CurrentSelectedCharacterFlag == null` 早退 +
  判据缺 `PrerequisitesFulfilled()` + 旗标表为空时误报"本机没有这个角色"）⇒ 现与 `SelectRecoveredCharacter()` **同源**：
  只等"旗标还没摆出来"、高亮别的角色时**纠回检查点角色**、判据补 `PrerequisitesFulfilled()`，并从 `static` 改成实例方法（要用 `LogBoth`）；
  两个调用点（主机续局 `:309`、客户端接手主机检查点 `:449`）同时受益，**调用点未改**。
- **刻意保留的两处差异**（子代理写进了代码注释，理由充分）：
  1. 主机侧**不写错误**（`hostCheckpointError` 非空会把界面顶成 "HOST CHECKPOINT RESTORE FAILED" 并粘住；界面就绪前的帧本来就该正常重试），
     真正选错时的可读信息由 `ApplyRecoveryInventory` 的角色断言 + `RestoreCheckpointPlayer` 的 catch 给出；
  2. 主机侧**没有"高亮相同就算完成"的早退** —— `TickHostContinuation` 只有 `PrimaryPlayer` 生成才继续，而 `OnSelectedCharacter(0f, …)`
     会在本次调用里**同步建出玩家**，不能等玩家自己按确认。
- 顺带审计（只读，未改）：`checkpoint.players[0]`（`:309/:318`）与 `clientHostCheckpoint.players[mySlot]`（`:449`）两处索引均已被上游
  （`EncodeHostCheckpoint` 的 `ContainsKey(0)` 断言 / `HandleHostRestoreChunk` 的 `TryGetValue` + identity 校验）保证安全 ✔
- **编译**：离线 `csc` `ERRORS=0`（87 个 src 文件）；**冻结产物 md5 改前改后仍为 `32b75b31…`** ✔

<!-- [恢复缺口 行约 4559] 该行段未被任何一次读取/grep 覆盖 -->


- **失败形态**：A 端 `FAIL cart no rider was evicted while the driver drove inside the room (evictions=1)`；
  产品行 `Mine cart: rider evicted key=998685691 slot=0 (left the cart)`。

<!-- [恢复缺口 行约 4563–4566] 该行段未被任何一次读取/grep 覆盖 -->

     会在本次调用里**同步建出玩家**，不能等玩家自己按确认。
  **这条不进本次实现，只作为 ⚠️ 设计注记留档**（等 D27 契约定稿时一并裁定）。

<!-- [恢复缺口 行约 4569] 该行段未被任何一次读取/grep 覆盖 -->

- **编译**：离线 `csc` `ERRORS=0`（87 个 src 文件）；**冻结产物 md5 改前改后仍为 `32b75b31…`** ✔
### F.120 矿车夹具第 3–6 跑的收获：**"车与车互相推"是原生行为，且与 D27 容量 4 直接相关**
  接线（加法）：`EtgMultiplayerMod.cs`（钩子安装/每帧 tick/客户端分发/`IsCompletePacket`/diag/`ClearEnemies` 复位）、
  **诊断行存在**：主机 `JAMMED: key=… slot=…`、客户端 `JAMMED-REPLAY: key=… slot=… jammed=… boss=… forced=… curseMean=… roll=… hp=before->after` ✔
- **交付**：新文件 `src/EtgMultiplayerJammed.cs`（1109 行，含 Unity-free 的 `JammedRules` 供离线断言）；
  接线（加法）：`EtgMultiplayerMod.cs`（钩子安装/每帧 tick/客户端分发/`IsCompletePacket`/diag/`ClearEnemies` 复位）、
  Boss 7 以下 0、7-8→20%、9→30%、10+→50% ✔ 与清单逐格一致
### F.121 `P5-26 Jammed` 代码落地（1109 行 + 频率表/公式 + 逐端诊断行），实机待验

<!-- [恢复缺口 行约 4580–4581] 该行段未被任何一次读取/grep 覆盖 -->

  并有运行期自查 `CheckJammedHealthFormula`（偏差进 diag `jam=…:hp<n>[:bad<m>]`）✔

<!-- [恢复缺口 行约 4583] 该行段未被任何一次读取/grep 覆盖 -->

- **冻结合规**：`build/` 与 `BepInEx/plugins/` 的 md5 全过程中保持 `32b75b31…` 未变 ✔（三次交付均守住）
- **待验**：① 离线断言频率表/血量公式（可用 `JammedRules`，Unity-free）；② 实机：四开跑读 `JAMMED:`/`JAMMED-REPLAY:` 逐端配对
  + `diag jam=` 段；③ 五个特殊性（Beholster 4 火箭 / Trigger Twins 7+ 各自判定 / Double Lich / 双 Dragun / 强制 Jam 房间）。

<!-- [恢复缺口 行约 4587] 该行段未被任何一次读取/grep 覆盖 -->

<!-- [恢复缺口 行约 4592] 该行段未被任何一次读取/grep 覆盖 -->


- **夹具与跑法**：`tests/FourPlayerMineCartScenario.cs`（新，~1000 行：`InstallMineCartTestHooks` + `CartBarrier/CheckCart/CheckProduct/LogCart`，
  阶段 `P→D→settle→mirror→leave→handover`，落 `cart-state.tsv` / `cart-settle.tsv` / `cart-body.tsv`）；

<!-- [恢复缺口 行约 4596–4601] 该行段未被任何一次读取/grep 覆盖 -->


  + `diag jam=` 段；③ 五个特殊性（Beholster 4 火箭 / Trigger Twins 7+ 各自判定 / Double Lich / 双 Dragun / 强制 Jam 房间）。
### F.122 `P4-8`/`D27` 矿车：**核心契约已由四开夹具实证**（容量 4 / 只有驾驶者能推进 / 镜像 / 驾驶权顺延），剩一条乘员原生槽待收
- **R1/R3**：截图取自 `build/visual/visual-20260920-133411-795`（windows=4，共 8 张）；`STUTTER` 四行 `avgMs=14.55~23.35、p95Ms=12.71~34.62、maxMs=1683~2032`（**max 尖峰 1.7~2.0 秒级**，与 altboss 同型，需持续跟踪）。
- 探针：`build/probe-jammed-20260920-134640/`（`JammedRulesVerbatim.cs` + `JammedProbeMain.cs` + `.exe` + `probe-output.txt` + `compile-command.txt`）。
- **逐字节取证**：被测代码块 = `src/EtgMultiplayerJammed.cs` 第 **11..159 行**，两侧 md5 同为 `543cd62d8452d527348a749520cbf880`（7510 字节）；

<!-- [恢复缺口 行约 4610] 该行段未被任何一次读取/grep 覆盖 -->

### F.123 `P5-26` 频率表/血量公式**离线断言 43/43 逐格一致**
  `P5-18`（Past 4P：⚠️ 原版只编码 1 个搭档槽位，**4P 要新增 3 个紫色飞船**属新内容，且 D30 细节需落成验收判据）。
- **计划**：矿车 agent 让出机器后，按"A 场景=陷阱/可交互/部件/捷径/保存（可一次覆盖 15a/16a/17a/22/23）"与
  "B 场景=Jammed 运行期（P5-26 五个特殊性）"两批跑，避免一次跑混太多失败源。
  属**运行期**行为，需一次专门的四开场景（读 `JAMMED:`/`JAMMED-REPLAY:` 与 `diag jam=`）。

<!-- [恢复缺口 行约 4616] 该行段未被任何一次读取/grep 覆盖 -->


- **可直接做、且不用 runner（代码面已完备、只欠实跑）**：`P5-15`/`P5-15a`、`P5-16`/`P5-16a`、`P5-17`/`P5-17a`
  （F.65 判定"代码面无缺口，只欠**非主机端定向实跑**"）、`P5-22`（F.54 逐类判定 11 类全覆盖，剩余仅是**可选夹具验证**）、
而是"子体被杂散伤害打死了（1 血，谁碰一下就没了）+ 自己跑动"叠加出来的夹具噪声。
### F.124 剩余条目分诊（scout 摘要 + 我的派单计划）
- **已收口**：`P5-25①`（冻碎死亡效果：F.71 已收口，残余归 `P3-2`，不再挂本项）。
- **卡 `Revision 64→65` 批次（不得单独升版）**：`P5-25②`（玩家 6 种 meter 同步，F.26 明定属线格式变更，须并入附 D.8）。

<!-- [恢复缺口 行约 4624] 该行段未被任何一次读取/grep 覆盖 -->

  `P5-23`（骨架已交付 + 5 类已端到端通过，剩余 = 其余种类的夹具覆盖；已知锯片/滚木夹具卡点见 F.61）。
  ⇒ **这三条共享同一个四开 runner，必须串行**（现被矿车场景占用）。
- **需用户裁定/含新内容**：`P5-12`（同伴 16 种：路线①host 权威 vs ②各端本地重建，属**架构裁定**）、
  `P5-13`（Guon 石，同 P5-12 路线 + 被 `P5-8` 玻璃神龛挡在端到端验收前）、

<!-- [恢复缺口 行约 4634] 该行段未被任何一次读取/grep 覆盖 -->


- **干净跑**：`runId=20260920-135552-930`（控制台转写 `build/_cart_run2.log`）。

<!-- [恢复缺口 行约 4642] 该行段未被任何一次读取/grep 覆盖 -->

### F.125 `P4-8`/`D27` 矿车 **全部收口（四端全绿 + 三条 VERIFIED）**

- **干净跑**：`runId=20260920-135552-930`（控制台转写 `build/_cart_run2.log`）。
- **我独立复核**：四端 `A 55/55`、`B 50/50`、`C 48/48`、`D 48/48`，**failures=0** ✓；**三条 `VERIFIED cart:` 全部打印** ✓；
  `passPeak=0 passDelta=0`、`drivePeak=1.93193257 driveDelta=0.125`、`mirrorDelta≤0.0102`、`boardsApplied=4`、`driverTransfers=1` ✔

<!-- [恢复缺口 行约 4651] 该行段未被任何一次读取/grep 覆盖 -->


- **交付**：新文件 `src/EtgMultiplayerLordOfTheJammed.cs`（866 行：Unity-free `LordOfTheJammedRules` + `partial class EtgMultiplayerPlugin` 接线）；
  加法接线：`EtgMultiplayerMod.cs`（hook 安装 `:880`、每帧 tick `:1122`、层/会话复位 `:3096`、`IsCompletePacket :4287/:4290`、客户端分发 `:4107`、

<!-- [恢复缺口 行约 4655] 该行段未被任何一次读取/grep 覆盖 -->

### F.126 `P5-5` LotJ（Lord of the Jammed）实现完成，且**清单前提被反编译推翻两条**

<!-- [恢复缺口 行约 4657] 该行段未被任何一次读取/grep 覆盖 -->

- **⚠️ 清单前提更正 1：LotJ 是可符号挂钩的** —— 它的内部名是 **`SuperReaperController`**（清单按 "LordOfTheJammed"/"Lord" 搜所以漏了）。

<!-- [恢复缺口 行约 4659–4661] 该行段未被任何一次读取/grep 覆盖 -->

 加法接线：`EtgMultiplayerMod.cs`（hook 安装 `:880`、每帧 tick `:1122`、层/会话复位 `:3096`、`IsCompletePacket :4287/:4290`、客户端分发 `:4107`、

<!-- [恢复缺口 行约 4663–4670] 该行段未被任何一次读取/grep 覆盖 -->

- **待实机**：`LOTJ:`/`LOTJ-PROBE:` 四端一致性（含"curse 降到 10 以下仍追随到下一层""传送后追赶途中不攻击""商店 Bello 躲藏/不可购买"）。

<!-- [恢复缺口 行约 4672] 该行段未被任何一次读取/grep 覆盖 -->

  ⇒ **这三条共享同一个四开 runner，必须串行**（现被矿车场景占用）。
- **消耗品 HUD 判定：不改** —— `src/EtgMultiplayerConsumablesHud.cs` 对原生 `GameUIRoot.p_playerCoinLabel` / `dfSprite` 只写 `IsVisible`（`:101-143`），
  几何与字号全部由原生 dfGUI 负责，而**原生 UI 缩放本身就随分辨率走**：
  `GameUIRoot.UpdateScale()` 设 `m_manager.UIScale = Pixelator.ScaleTileScale/3`（`decompiled/GameUIRoot.cs:2086`），
### F.127 `P5-27` 只读审计完成：**提示/toast 需改（10 处写死），消耗品 HUD 不必改（原生自适应）**
  ⇒ 1080p/1440p/2160p 分别 1.333/1.667/2.667；分辨率变化时 `dfGUIManager.onResolutionChanged → MakePixelPerfect`（`:1624-1694`）重排 ✔
- **提示/toast 判定：需改（写死常量，共 10 处）** —— 全部经 `EtgMultiplayerPlugin.OnGUI`（`src/EtgMultiplayerMod.cs:4699-4717`）自绘 IMGUI，
  最终落到 `UiSkin.DrawBanner/DrawTip/DrawButton`（这三个本身按传入 Rect 自适应、不持有分辨率逻辑）：
  `Names.cs`（断线横幅+退出按钮 `:249-257`、长按 E 救援浮窗 `:313-319`、自己倒地提示 `:328-332`）、
  `SteamBridge.cs`（`:710-714`，位置已是比例但宽 460/高 66/字号 15 写死）、`Reconnect.cs`（`:562-570` top 32/高 62/字号 16）、
  `HostContinuation.cs`（`:569-572` top 100/高 44/字号 14）、`Exits.cs`（`:260-261` 112×22/偏移 -46/字号 11）、
  `FoyerGate.cs`（`DrawAssemblyHint :106-113` 240×24/偏移 -50/字号 12，被三处调用）、`Lifecycle.cs`（`:1064-1076` 96×22/进度条 4px、`:1083-1089` 边厚 6px）。
- **[WARN] 分层约束（交给实现者）**：重连横幅（top 32 + 高 62）与主机检查点横幅（top 100 + 高 44）靠固定数值分层，**必须乘同一系数**，否则高分辨率下会重叠。
- **实现已派单**：全部乘 `HudScale()`（`EtgMultiplayerHud.cs:69-80`，`clamp(Screen.height/1080,1,2.25)`），**只乘不缩**（1080p 及以下保持原样），
  字号取 `max(基准, round(基准 × scale))`；**不允许复制第二套公式**。
- **仍待**：1440p 实机截图核验（本机桌面 2560×1440 ⇒ 缩放系数 1.333 可真实触发；真 2160p 不可行，见 F.114 附注）。

<!-- [恢复缺口 行约 4689] 该行段未被任何一次读取/grep 覆盖 -->


- **改了什么**：7 个文件、10 处绘制点的位置偏移/框宽高/按钮尺寸/进度条与边框粗细/**字号**，全部改为 `基准值 × HudScale()`
  （字号 `Mathf.Max(基准, Mathf.RoundToInt(基准 × scale))` ⇒ **只放大不缩小**，1080p 及以下与改动前逐值相同）。
- **我独立核对**：7 个文件的 `HudScale()` 调用数分别为 `Names 5 / SteamBridge 2 / Reconnect 1 / HostContinuation 1 / Exits 2 / FoyerGate 2 / Lifecycle 2` ✓（与"每处各自取 scale"一致）
### F.128 `P5-27` 提示/toast 缩放**已落地**（10 处绘制点，复用 `HudScale()`）
  `DrawRecoveryNotice`/`DrawHostCheckpointNotice`/`DrawExitGateHint`/`DrawAssemblyHint`/`DrawCoopLife`），因此直接调用既有 `HudScale()`，未新增任何入口 ✔
- **分层约束已按数值核对**（重连横幅 `top=32s, h=62s` ⇒ 底 `94s`；主机检查点横幅 `top=100s`）：
  `s=1 → 间隙 6px`（与改动前一致）、`s=1.333 → 8px`、`s=2 → 12px`、`s=2.25 → 13.5px` ⇒ **永不重叠** ✔
- **编译**：离线 `csc` 88 个源文件、`exit 0`、**0 error、0 新增 warning**（33 条 warning 全在未改行；属于它两个文件的 `CS0414/CS0162` 也在未编辑行）✔
- **未 build/deploy/未跑游戏**（遵守冻结约束）✔
- **仍待**：1440p 实机截图核验（缩放系数 1.333 可真触发；真 2160p 不可行，见 F.114 附注）。
### F.129 `P5-17a` 保存链路**实测跑通**；`P5-16a` 的 host 放行**实测成立**；`P5-15a` 世界状态一致但**原生拾取/铁匠交付未收口**（并挖出一条文档更正）

- **新增夹具**：`tests/FourPlayerProgressionScenario.cs`（~1250 行，三段 tsv）+ `-Scenario progression` 裁决支（`run_four_player.ps1:1264`，CRLF+BOM、`ParseFile` OK）；
  runner **在前提未观察到时打 `PHASE-DEGRADED` 而不是伪造 `VERIFIED`** ✔（这条纪律值得保留）

<!-- [恢复缺口 行约 4705–4711] 该行段未被任何一次读取/grep 覆盖 -->

  实测（`build/four-player/20260920-142622-249/<role>/progression-save.tsv`）：四端 `saveInvoked=1 midSaveExists=1 gameSaveExists=1`；
  **四端各自存档读回的 HC = 各端自己写下的互不相同标记 10/20/30/40**（D32/D33 各机独立 ✔）；**`savedHostFlag=1` 只在主机 A，B/C/D 全 0**（解锁标志不泄漏 ✔）；四端 `midLevelSaved=GUNGEON` 一致 ✔。
  **未达成**：`restoredLevel=-`（重进那一半）——退出后 `DelayedLoadCharacterSelect` 期间探测时 `foyer=False loading=True`，现场还没重新载出主菜单；已加"等主菜单真的回来"的 90s 窗口，但因夹具时序问题该跑作废，**仍待收口**。
- **`P5-16a`：「捷径按 host 放行」实测成立** —— 驱动用**产品自己的编解码对**（`CaptureCheckpointNativeContext`+`WriteCheckpointNativeContext` → `ReadCheckpointNativeContext`+`ApplyCheckpointNativeContext`）。
  实测（`progression-tailor.tsv`）：B/C/D 三端 `gating: hostFlag=True ownFlag=False followsHost=True hasShortcut=True`，
  `available under host context = 30100+30200+30300+30400`（`own` 里没有）⇒ 在主机上下文窗口内 `GameStatsManager.GetFlag` 被产品前缀改写成主机标志集，
  原生 `ShortcutElevatorController.DetermineAvailableShortcuts()` 随之按 host 放行；窗口关闭后各端回到自己存档 ✔ **D33 两半都实测到了**。
  **未达成**：「非主机端**提交电梯材料**」——锁定了真人 NPC `NPC_Shortcut_Sherpa_ElevatorRoom(Clone)`（清单里的 Tailor）、把存档里 27 条捷径解锁标志退回未解锁、
  按 FSM 的 `pickupId` 备料，仍未走到交付；卡点原因见其报告（**未伪造"交付成功"** ✔）。
- **`P5-15a`：四端世界状态一致实测成立，但两条未收口** —— 真实部件 `AncientPrimerItem`（Prime Primer，id=348）由四端各自 `LootEngine.SpawnItem` 种在**同一世界格 (172.5,22.5)**：

<!-- [恢复缺口 行约 4722–4723] 该行段未被任何一次读取/grep 覆盖 -->

- **R3**：该跑因 runner 在 `P5-15a` 的 `ownEntityGone` 处抛错而**未打印** `FOUR-PLAYER-PASS`/`VERIFIED`/`STUTTER` ⇒ 按项目自己的标准，**这三条都还不能算"收口"**（如实记录）。

<!-- [恢复缺口 行约 4725] 该行段未被任何一次读取/grep 覆盖 -->


- **来源**：`ProgressionFollowup` 在跑 `P5-17a` 时实测到（其报告），证据 = 该跑 **A 端 `player.log`**：
  1. `DoCryoDeparture(false)` → `DoMidgameSave` **成功**（存档已落盘，这就是 F.129 里那批 tsv 的来源）

<!-- [恢复缺口 行约 4729] 该行段未被任何一次读取/grep 覆盖 -->

### F.130 [WARN] **高严重度产品缺陷：联机会话中按"层末电梯房保存按钮"会让四端永久卡死（软锁）**

<!-- [恢复缺口 行约 4731] 该行段未被任何一次读取/grep 覆盖 -->

  `entitySeen=1 seenCount=1`；**只有非主机端 B 的库存里有它**（`ownsPart=1`），A/C/D 没有；A/C/D 自己那份世界实体原样不动 ✔（D1/D5 私有库存语义）。

<!-- [恢复缺口 行约 4733] 该行段未被任何一次读取/grep 覆盖 -->

 1. `DoCryoDeparture(false)` → `DoMidgameSave` **成功**（存档已落盘，这就是 F.129 里那批 tsv 的来源）

<!-- [恢复缺口 行约 4735–4739] 该行段未被任何一次读取/grep 覆盖 -->

- **状态**：产品修复**已派单**（`src/` 侧，离线编译；部署后由跑批验证）。⚠️ 语义裁定项（联机中途保存退出应如何表现）留给用户。
### F.131 `P5-15a/16a/17a` 的**四条根因已定位**（夹具已改完并离线编译；本轮预算耗尽 ⇒ **未实跑、仍无 VERIFIED**）

> 子代理诚实声明：本会话**没有任何实跑** ⇒ 没有 runId/RESULT/FOUR-PLAYER-PASS/STUTTER/截图/`VERIFIED progression:`；
> 三条条目的取证状态与开工前相同 = **未观察**。上一会话已得的只有 `P5-17a` 的保存链路那一半与 `P5-16a` 的"按 host 放行"。**未伪造** ✔
- **状态**：产品修复**已派单**（`src/` 侧，离线编译；部署后由跑批验证）。⚠️ 语义裁定项（联机中途保存退出应如何表现）留给用户。
1. **`P5-17a` 重进：根因是产品软锁（已单独立项 F.130）** —— `DoCryoDeparture(false)` → `DoMidgameSave` 成功 → `DelayedLoadCharacterSelect` → `LoadCharacterSelect` → `LoadNextLevel()`，
   产品的 `LoadNextLevelHook`（`src/EtgMultiplayerMod.cs:1345`）把它当团队换层：host 起屏障（A 端 log 原文 `Checkpoint barrier started: destination=tt_foyer players=4`）并 `return false`、
   client 侧 `if (IsClient && sessionStarted && !followingHostLoad) return false` 直接挡掉 ⇒ `m_loadingLevel` 永远 true、`MainMenuFoyerController` 永不出现。
   夹具改为走产品自己的离开路径 `LeaveMultiplayerToMainMenu`（暂停菜单 LEAVE MULTIPLAYER ⇒ 复位会话后 `GameManager.LoadMainMenu()`，**原生 `SceneManager.LoadScene` 不经 `LoadNextLevel`**，不被屏障拦）。

<!-- [恢复缺口 行约 4750–4762] 该行段未被任何一次读取/grep 覆盖 -->

- **下一步（我已排）**：等 `LoadNextLevelFix` 交付 → 我 build+deploy → 派新的跑批执行这套夹具，拿三条 `VERIFIED progression:` 与"按保存按钮不再软锁"的实测。

<!-- [恢复缺口 行约 4764] 该行段未被任何一次读取/grep 覆盖 -->


- **改动**：`src/EtgMultiplayerMod.cs`（`LoadNextLevelHook` 的真实所在，**不是** Lifecycle）——**纯新增 +45 行、0 删除**（5108 → 5153 行）；
  `Revision` 仍 64 ✔（我已独立核对：`NativeBreachReturnSignal`/`IsReturningToBreach` 命中、日志句 `LoadNextLevel passed through: native return to the Breach` 在）

<!-- [恢复缺口 行约 4768] 该行段未被任何一次读取/grep 覆盖 -->

### F.132 F.130 软锁修复**已实现并部署**（判据有原生证据，且不会误伤真正的换层）

<!-- [恢复缺口 行约 4770] 该行段未被任何一次读取/grep 覆盖 -->

  与 `ReturnToFoyer`（`GameManager.cs:1383` → `:1400`）；清除点分别是 `IsLoadingLevel=false`（`:423-436`）与 `Dungeon.PlacePlayerInRoom`（`Dungeon.cs:1777`）⇒ **生存期只覆盖那一次"回大厅"的装载**。
- **覆盖的入口（7 条，同一判据全包）**：`IsReturningToBreach` 一路——层末电梯保存按钮（`ElevatorDepartureController.cs:250-252`，**F.130 本体**）、
  暂停菜单原生 EXIT TO MAIN MENU（`PauseMenuController.cs:562`）、`CrestDoorController.cs:133`、`HellDragZoneController.cs:138`、
  秘层 `SecretFloorInteractableController.cs:180-185`；`IsReturningToFoyerWithPlayer` 一路——`ElevatorDepartureController.cs:300-302`、`FoyerGungeonDoor.cs:110` ✔
- **不会误伤团队换层**：真正的换层（`ExitController.cs:45`、`ElevatorDepartureController.cs:333`、`FoyerGungeonDoor.cs:122`、`Chest.cs:1123`、`PlayerController.cs:3929` 等）

<!-- [恢复缺口 行约 4776] 该行段未被任何一次读取/grep 覆盖 -->

- **离线实测**：注入真 `GameManager` 两个静态标志后调产品方法，false/false → 返回 null（不接管）✔
- **部署**：`build` 与 `BepInEx/plugins` 同步为 **`md5 71caf1edd99ff96097ece12640c716aa`**（含 F.130 之前的 P5-29/P5-26/P5-5/P5-27/P5-10）✔
- **待实机**：`ProgressionRun2` 正在用 `-Scenario progression` 拿"按保存按钮 → 四端都能回主菜单并重进"的正面证据 + 三条 `VERIFIED progression:`。

<!-- [恢复缺口 行约 4780] 该行段未被任何一次读取/grep 覆盖 -->

            string.Join(" ", TestDungeonAssets.RobotDaveTrapTierComponentReport().ToArray()), Time.realtimeSinceStartup);
- **跑批**：`runId=20260920-152548-754`，**`FOUR-PLAYER-PASS`** ✓，四端 `A 10/10`、`B 9/9`、`C 9/9`、`D 9/9`（failures=0）✓
  日志 `build/_progression_instr.log`；早前一轮 `20260920-150754-137` 亦已 `FOUR-PLAYER-PASS`（`build/_progression_run1.log`）
- **F.130 软锁修复：正面证据** —— 四端 `reenterRoute=continue`（走**原生 Continue**，非夹具兜底 `native-chain`），
### F.133 `P5-17a` ✅ 与 `P5-15a` ✅ **收口**（含 F.130 软锁修复的正面实机证据）；`P5-16a` 材料提交仍差一步（已定位）
- **`P5-17a` ✅（3 条 VERIFIED）**：① 四端走原生保存按钮路径（cryo 电梯）各自写下自己的 mid-game save（level=GUNGEON）与 game save，且**各自存档里就是各自那份元进度**；
  ② **解锁保持各机独立**（只有主机的存档文件里有那条捷径解锁，符合 D32/D33）；③ **重进走原生 Continue，恢复各端自己的元进度 A=10/B=20/C=30/D=40**，读回的各机解锁状态与各自存档一致（A=1 B=0 C=0 D=0）✔
powershell -NoProfile -ExecutionPolicy Bypass -File ./tests/capture_four_windows.ps1 -PerWindow -Count 8 -MinSeconds 3 -MaxSeconds 12
```

- **`P5-17a` ✅（3 条 VERIFIED）**：① 四端走原生保存按钮路径（cryo 电梯）各自写下自己的 mid-game save（level=GUNGEON）与 game save，且**各自存档里就是各自那份元进度**；
- **不会误伤团队换层**：真正的换层（`ExitController.cs:45`、`ElevatorDepartureController.cs:333`、`FoyerGungeonDoor.cs:122`、`Chest.cs:1123`、`PlayerController.cs:3929` 等）
  走的是"正常下一层"索引，两标志恒 false ⇒ 判据返回 null ⇒ 走原逻辑；产品自己的会话起点/跟随/协作重载（`src/EtgMultiplayerMod.cs:2228/2240`、`EtgMultiplayerRestart.cs:114`）同样不经置位点 ✔
<!-- [恢复缺口 行约 4797–4798] 该行段未被任何一次读取/grep 覆盖 -->

- **R1**：截图目录与四画面核对结论待该跑批在最终报告里给出（已在验收里要求，未得之前不记为满足）。

<!-- [恢复缺口 行约 4800] 该行段未被任何一次读取/grep 覆盖 -->


  正在跑的第 3 轮改用严格判据（**原生拿走动作真的从本端玩家身上拿走了东西**）+ 在大厅与**层末电梯房**各试一次。
- **R3**：`p95 12.19/19.09/18.87/12.26 ms`、`max 199/160/207/178 ms`（无告警；比矿车那轮 2s 级尖峰好得多）✔
- **R1**：截图目录与四画面核对结论待该跑批在最终报告里给出（已在验收里要求，未得之前不记为满足）。
### F.134 `P5-16a` 结论：**"提交电梯材料"在可到达场景里结构性不存在**（非产品问题；清单前提需更正）


<!-- [恢复缺口 行约 4807–4812] 该行段未被任何一次读取/grep 覆盖 -->

  ⇒ 之前 Forge/Castle 各白等 240s、铁匠阶段在没到位的现场空跑；现改用 `GameManager.GetLastLoadedLevelDefinition().dungeonSceneName`（这是前两轮反复失败的一个真凶）✔

<!-- [恢复缺口 行约 4817] 该行段未被任何一次读取/grep 覆盖 -->

  （门 `SHERPA_READY_FOR_UNLOCKS` `:78-81`、按 tileset 的四个 case `:83-110`、`Instantiate` `:112-113`；调用来自 `DungeonPlaceableUtility.cs:38-45` / `RoomHandler.cs:2308-2314`
- 其余条目同 F.133：`P5-17a`/`P5-15a` 已收口（含 F.130 修复的正面证据）；候选 profile `r8-8da6c69af524-p64-8490a7`。
### F.135 `P5-16a` 的**正确现场已定位**：第 2 层（GUNGEON）到达厅的 `ElevatorMaintenanceSign`
- **F.134 那四次尝试失败的结构性原因**（这次查清）：试过的三个现场在 `ConfigureOnPlacement` 的分支表里分别是"无 case（大厅）"、"无 case（CASTLEGEON，即第 1 层）"、"前置 `UNLOCK3_COMPLETE` 未满足（Forge）"；
- **宿主**：`Global Prefabs/ElevatorMaintenanceSign` —— 全游戏**唯一** spawn 点在 `decompiled/ElevatorArrivalController.cs:78-114`
- **那三个动作类都存在**（`decompiled/HutongGames.PlayMaker.Actions/`）：`SherpaDetectItem`（`OnEnter:44-50` 取 `Owner.GetComponent<TalkDoerLite>().TalkingPlayer`；四种需求判定 `CheckPlayerForItem:52`/`FindFlight:95`/`FindGoopers:126`/`FindExplosives:186`）、
  `PrepareTakeSherpaPickup`（`OnEnter:41-79`，用 FSM 变量 `npcReplacementString:75-78`、失败事件 `OnOutOfItems:70`）、`TakeSherpaPickup`（`TakeAwayPickup:17-48` 枪/主动/被动三种移除）、
  收钱那族 `TakeConsumable`（`OnEnter:36-51`，够则扣+success，不够发 failure）；消耗品语义在 `BravePlayMakerUtility.ConsumableType:9-18` / `GetConsumableValue:115-137`/`SetConsumableValue:139-172`。
  宿主必须是带 `TalkDoerLite` 的对象，FSM 走 **Detect→Prepare→Take** 三态。
- **验证方案（我已排，等整机空出后派单）**：

<!-- [恢复缺口 行约 4828] 该行段未被任何一次读取/grep 覆盖 -->

  2. 从第 1 层层末电梯**原生下潜**到第 2 层（到达厅；`Dungeon.cs:1717-1736` 表明玩家会出在 `ElevatorArrivalController.spawnTransform` 并 `DoArrival`）；
  3. 到达厅里**只读盘点** `ElevatorMaintenanceSign` 是否被实例化（记下分支输入：tileset、`SHERPA_READY_FOR_UNLOCKS` 放置时的值、`UNLOCK1_COMPLETE`）；
  4. 由**非主机端 B** 原生交互 `Detect→Prepare→Take` 交出它要的材料，断言四端 flag/材料一致；
  5. 若仍然不存在 ⇒ 如实记"本版不可达"并附第 3 步的分支输入读数（**不伪造**），届时再讨论是否改验收口径。

<!-- [恢复缺口 行约 4833] 该行段未被任何一次读取/grep 覆盖 -->


- **跑批**：`runId=r1-20260920-161237-588`，**`FOUR-PLAYER-PASS`** ✓ 四端 `RESULT role=A infra=PASS product=PASS checks=17 failures=0`（B/C/D 各 checks=15）✓
  R3：`p95 32.67/35.23/32.26/10.85 ms`（<50ms 告警线）；`max 1.5~2.1s` 是**四端同时**出现的一次性长帧（加载/生成期），非持续卡顿 ✔
  5. 若仍然不存在 ⇒ 如实记"本版不可达"并附第 3 步的分支输入读数（**不伪造**），届时再讨论是否改验收口径。
### F.136 `P5-22`/`P5-23` 夹具验证第一批：**火炉端到端已实测**、桌子部分验 + 一条结构性降级、诅咒罐根因已定位（未验）、锯片/滚木"无法布防"双层证据

  R1：`build/visual/visual-t10-p5-22-23-run3`（同刻整屏 + 四张裁图 + HUD 2× 放大）⇒ 四端同框**同一测试房 T10**（同地板/墙/宝箱/拾取物布局、同 HUD 结构、各自 spawn 锚点），**无可辨识的不同步** ✔
- **`P5-22④` 火炉「倒水→栅栏塌陷」✅ 端到端实测（四端 AGREE）**：宿主用原生 `DeadlyDeadlyGoopManager.AddGoopCircle` 铺**非可燃水 goop** 到 fireplaces 的 (3,2)/(4,2)；
  四端 `FireplaceController.OnCellGooped → OnFireExtinguished → GrateRigidbody.enabled=False`；证据 `CROSS-END-AGREE kind=fireplace ends=4 distinct=1 value=phase=after grateEnabled=False fireObject=True`
  ⇒ **把 F.108 从"按构造覆盖"升级为"实测"** ✔
- **`P5-22` 桌子翻桌清弹：部分已验 + 一条如实降级**：已验"翻桌状态四端一致（`flipped=True`）"且**发起端**原生 rigidbody 翻桌（`ForceBlank(2f)`+短无敌）把桌面 2.5 单位内 3/3 颗弹清空（`beforeFlip=3→0`）；

<!-- [恢复缺口 行约 4847] 该行段未被任何一次读取/grep 覆盖 -->

- **候选**：`r8-8da6c69af524-p64-5a12fc`（run3）；v4（诅咒罐）为 `r8-8da6c69af524-p64-a5cdb3`（仅 `-CompileOnly` 通过）

<!-- [恢复缺口 行约 4849] 该行段未被任何一次读取/grep 覆盖 -->


- **产物目录**：`build/probe-lotj-20260920-161239/` —— `LotJProbeMain.cs`、`LotJGatesProbeMain.cs`、两个 `.exe`、`EtgMultiplayerMod-offline.dll`（离线 `csc`，**未写** `build/EtgMultiplayerMod.dll` 与 `BepInEx/plugins/`）、
  `LordOfTheJammedRulesVerbatim.cs`（**逐字节**取自 `src/EtgMultiplayerLordOfTheJammed.cs:9..111`）+ `EtgMultiplayerProtocol.cs`/`EtgMultiplayerReliableStream.cs`（逐字节副本，已 diff 核对）、`extract-verbatim.py`、`verbatim-sha256.txt`、

<!-- [恢复缺口 行约 4853] 该行段未被任何一次读取/grep 覆盖 -->

### F.137 `P5-5` 离线断言的**正式产物已落档**（92 项 0 不符），并顺带修掉一个**真实产品缺陷**（迟到旧世代包被当成新世代）

<!-- [恢复缺口 行约 4855] 该行段未被任何一次读取/grep 覆盖 -->

 `LordOfTheJammedRulesVerbatim.cs`（**逐字节**取自 `src/EtgMultiplayerLordOfTheJammed.cs:9..111`）+ `EtgMultiplayerProtocol.cs`/`EtgMultiplayerReliableStream.cs`（逐字节副本，已 diff 核对）、`extract-verbatim.py`、`verbatim-sha256.txt`、

<!-- [恢复缺口 行约 4857] 该行段未被任何一次读取/grep 覆盖 -->

  已在 `src/EtgMultiplayerLordOfTheJammed.cs:556-563` 修：`lotjAdoptedEpoch != 0 && epoch != lotjAdoptedEpoch && (sbyte)(epoch - lotjAdoptedEpoch) < 0` ⇒ 丢弃且不动镜像
  （有符号 byte 差对 `255→1` 回绕同样成立）；客户端探针已覆盖"丢弃"与"回绕"两条。改后重新编译仍 0 error/33 warning ✔
- ⚠️ **同类隐患（子代理明说"Jammed 模块的行为相同"）⇒ 待跟进**：`src/EtgMultiplayerJammed.cs` 需要同样的"迟到旧世代包直接丢弃（回绕感知）"处理；已列入 `P5-26` 的收尾项。
- **[部署漂移提醒]** 这次 `src/` 改动发生在最近一次部署（`md5 71caf1edd99ff96097ece12640c716aa`）之后 ⇒ **下一次 build 才会带上**；当前正在跑的 `P5-16a` 场景不涉及 LotJ，不影响其结论。
### F.138 `P5-26` 同族世代缺陷已修，并给出**修前/修后差分证据**（修前 9 项不符 → 修后 0 项）

- **改动**（仅 `src/EtgMultiplayerJammed.cs`，`Revision` 不变）：**两条**接收路径都补了同一判据（不是只补一条）——
  `HandleJammedAssign`（0x90 接收，`:726-731`）与 `HandleJammedState`（0x91 接收，`:771-776`）**逐字节相同**的守卫：

<!-- [恢复缺口 行约 4866] 该行段未被任何一次读取/grep 覆盖 -->

  ⇒ 子代理说明："只修 0x91 会让同一类包从兄弟路径继续被重新采纳" ✔
- 新增计数 `jammedEpochDrops`（`:369/:1074`）+ **条件** diag `:edrop=`（**仅在 >0 时输出**，因此常规 JAMMED diag 串不变 ⇒ 不影响既有日志解析）✔
- **回绕自洽性论证**：`NextJammedRunId` 是 `{1..255}` 的单一 255 周期、**永不产出 0** ⇒ `(sbyte)(epoch-adopted) > 0 ⟺ 前进`；
  `255→1` 得 +2（接受）、`adopted=1` 后收到 `254` 得 −3（丢弃）✔ 判据与 LotJ 同源（`EtgMultiplayerLordOfTheJammed.cs:553-563`）
- **产物目录** `build/probe-jammed-epoch-20260920-161923/`：含 `extract-verbatim.py`（重新生成逐字节片段；**断言恰好 2 处守卫且 A==B**）、
  `JammedEpochGuardVerbatim.cs`（含 `NextJammedRunId` 片段）、`verbatim-sha256.txt`、三份探针输出、`build.rsp`/`build-prefix.rsp`、

<!-- [恢复缺口 行约 4873–4875] 该行段未被任何一次读取/grep 覆盖 -->

- 附带经验（已写进其产物）：`csc` 在响应文件里忽略 `/noconfig`（CS2023）导致与游戏自带引用冲突（CS1703）⇒ `-noconfig -nostdlib+` 必须留在命令行
- **[部署漂移]** 本次与 F.137 的 LotJ 修复都发生在最近一次部署之后 ⇒ 下一次 build 会一并带上（`P5-16a` 跑批若自行 build/deploy 也会带上，不影响其结论）。

<!-- [恢复缺口 行约 4878] 该行段未被任何一次读取/grep 覆盖 -->


- **跑批**：`runId=20260920-163920-950`。B 端原文（关键几行）：
  - `sign: ConfigureOnPlacement tileset=GUNGEON ready=1 unlock1=0 signs=1 owner=Elevator_Arrival(Clone) pos=(56.0,180.0,180.0) level=tt5`
    ⇒ **F.135 的预测成立**：牌子在**第 2 层**的到达厅被实例化（门 `ready=1` 且 `unlock1=0`）✔
### F.139 `P5-16a` ✅ **实测成立**：牌子确实出（第 2 层 GUNGEON 到达厅），非主机端**真的交出了材料**
  - `sign: host=NPC_Shortcut_Sherpa_Unlock1(Clone) talkDoer=True interactable=True` ✔
  - `sign: done … attempt=True submitted=True flag=SHERPA_UNLOCK1_COMPLETE nativeDetect=1 nativeTake=1 nativeTakeOk=1

<!-- [恢复缺口 行约 4886] 该行段未被任何一次读取/grep 覆盖 -->

- **注**：这条把 `P5-16a` 从"结构性不可达"翻案为"**可达且已实测**"——关键在于先前的四次尝试都在**错的楼层**（见 F.134/F.135）。

<!-- [恢复缺口 行约 4888] 该行段未被任何一次读取/grep 覆盖 -->

- **唯一剩下的红是"旧口径"**：`progression-save-button` 那条"重进后 liveHc/关卡与 mid 存档一致"——本跑 `mid=MINEGEON` 而重进读到 `GUNGEON`（B/C/D）。
  这很可能是**流程变了导致的口径过期**（本跑先下潜到第 2 层再走到第 3 层保存；F.133 那轮的四条 save VERIFIED 是在旧流程上拿的，**依然成立**）。
  子代理正在核实是口径问题还是真差异，随后再跑一版干净的。
- **注**：这条把 `P5-16a` 从"结构性不可达"翻案为"**可达且已实测**"——关键在于先前的四次尝试都在**错的楼层**（见 F.134/F.135）。

<!-- [恢复缺口 行约 4893] 该行段未被任何一次读取/grep 覆盖 -->


- **跑批**：`runId=20260920-170253-540`，四端 `A 10/10`、`B 9/9`、`C 9/9`、`D 9/9`（failures=0），**`FOUR-PLAYER-PASS`** ✔
  产品 `src/` **未改**；候选 `r8-8da6c69af524-p64-14a94f`（inputs=214）；build 与 plugins 的 DLL 一致 ✔

<!-- [恢复缺口 行约 4897] 该行段未被任何一次读取/grep 覆盖 -->

### F.140 `P5-16a` ✅ **完全收口（6 条 VERIFIED，含双向差分证明）** —— `15a/16a/17a` 三件套全部完成

<!-- [恢复缺口 行约 4899–4901] 该行段未被任何一次读取/grep 覆盖 -->

 产品 `src/` **未改**；候选 `r8-8da6c69af524-p64-14a94f`（inputs=214）；build 与 plugins 的 DLL 一致 ✔

<!-- [恢复缺口 行约 4903–4905] 该行段未被任何一次读取/grep 覆盖 -->

  4. `tailor` 主条：提交站点=到达厅、需求源=材料 FSM、`types=SPECIFIC_ITEM`、原生拿走成功=1 ✔
  5. **解锁按机独立且与"谁做了什么"一致**：A（主机自身前置）+ B（付材料那端）带解锁，C/D 不带（D32/D33）✔
  6. **重进（原生 Continue）恢复各端自己的元进度 A=10/B/C=30/D=40（GUNGEON）**，各机解锁状态与各自存档一致（`A=1 B=1 C=0 D=0`）✔ ⇒ 也印证 F.139 里那条"红"确属**口径过期**，`P5-17a` 的收口不受影响、反而被加强
- ⇒ **`P5-15a` / `P5-16a` / `P5-17a` 三件套全部收口**（合计 13 条 `VERIFIED progression:`）。

<!-- [恢复缺口 行约 4910] 该行段未被任何一次读取/grep 覆盖 -->


- **来源**：`P5-22` 诅咒罐首次实测 `runId=r1-20260920-173159-749`（子代理回报，未改 `src/`）。
- **两个正面读数**：① **prefab 可达**（路线：`BraveResources.Load("Global Prefabs/_ChallengeManager")` 资产、**不实例化**；`viaPrefabAsset=1 modifier=Challenge_CursePot pick="Curse Pot"`）—— 这推翻了 F.136 里"三路取源都取不到"的结论 ✔

<!-- [恢复缺口 行约 4914] 该行段未被任何一次读取/grep 覆盖 -->

### F.141 [WARN] 新品验证实一条**真实产品缺陷**：客户端 curse 变化**传不到主机权威表**（第③跳缺失）；另证伪一条清单假设
  ⇒ 主机 `curseBySlot[1]` **没学到** B 的新 curse，即 `F.54` 三跳链的**第③跳没落地**。
- **影响面（严重）**：主机 `curseBySlot` 是四个 **Curse 均值**消费方的输入 —— `D34` Mimic 判定、`P5-26` Jammed 频率表、`P5-5` LotJ 触发、清房掉落 ramp。
  客户端 curse 涨了而主机不知道 ⇒ 均值偏低 ⇒ 这四个机制都会算错。
- **处置**：已派 `src/` 修复单（禁止 build/deploy，先定位链路再最小修复，并把可离线的部分做成 `*ForTest` 断言 + 产物落档）；修好部署后由夹具**原样重跑同一条 CHECK**证明转绿（不允许改判据）。
- **[清单更正]** 诅咒罐**不计入 `ENEMIES_KILLED`**（四端 kills 未变）⇒ 清单里"诅咒罐击杀归属"的表述被**证伪**，应按"它只改 curse，不产生击杀"改写。

<!-- [恢复缺口 行约 4921] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 4923] 该行段未被任何一次读取/grep 覆盖 -->

  - **prefab 可达（五路取源读数）**：`source=provider/cursepot|cursepot|Curse Pot|manager=False viaManager=0 viaResources=0 **viaPrefabAsset=1** viaBundleScan=0 prototypes=1788 prefabs=69 prototypeHits=0 modifiers=1 modifier=Challenge_CursePot pick=Curse Pot`

<!-- [恢复缺口 行约 4925] 该行段未被任何一次读取/grep 覆盖 -->

### F.142 `P5-22`/`P5-23` 第二批：诅咒罐**已可达并实测**（咒值/破碎四端一致 + 一条产品缺陷 + 一条清单证伪）；陷阱**新增 3 类端到端**
结论有两条，都是原生读数：**子体只有 1 点血**（`hp1>1`，全程没掉血也没死），而且它们是
**活的 AI**，3 秒里自己走了约 13 个单位。之前几轮"晚期读数只剩两个 id"因此不是"实体丢了"，
而是"子体被杂散伤害打死了（1 血，谁碰一下就没了）+ 自己跑动"叠加出来的夹具噪声。


<!-- [恢复缺口 行约 4931–4932] 该行段未被任何一次读取/grep 覆盖 -->

 - **prefab 可达（五路取源读数）**：`source=provider/cursepot|cursepot|Curse Pot|manager=False viaManager=0 viaResources=0 **viaPrefabAsset=1** viaBundleScan=0 prototypes=1788 prefabs=69 prototypeHits=0 modifiers=1 modifier=Challenge_CursePot pick=Curse Pot`

<!-- [恢复缺口 行约 4934–4935] 该行段未被任何一次读取/grep 覆盖 -->

        typeof(CursePotController), typeof(FireplaceController), typeof(BrazierController),
        typeof(SimpleTurretController), typeof(CartTurretController), typeof(GunberMuncherController),
        typeof(ForgeFlamePipeController), typeof(SpinningTrapController), typeof(TrapSpawnerController),
        typeof(PathingTrapController), typeof(HangingObjectController), typeof(BasicTrapController)
    };
  - 沿用：`BasicTrapController` 家族（尖刺/活板门/火焰）与吊灯（tier8）四端 AGREE ✔
- **跑批**：v4 基线 `r1-20260920-171257-111`（`FOUR-PLAYER-PASS`，用于确认旧失败读数）、v5 `…172546-345`、v6b `…172946-306`、v7 `…173159-749`（因上述产品断言红而无 `FOUR-PLAYER-PASS`）。

<!-- [恢复缺口 行约 4943] 该行段未被任何一次读取/grep 覆盖 -->


- **F.141 的结论作废**（当时只有夹具的单条 CHECK，没有查宿主侧证据）。我据 `CurseReportFix` 的取证更正如下：
- **链路完整（带行号）**：客户端 `TickPlayerVitals` **每帧**比对 `curse` 变化（`src/EtgMultiplayerVitals.cs:264-277`，任何变化就 `sequence++` 且 `vitalsSendTimer=0`）⇒ 至多 **0.2s 一次心跳**上报（`:280-286`，唯一组包点 `BuildVitalsReportPacket`）
        "HangingObjectController", "TrapController", "MinorBreakable", "MajorBreakable", "BreakableObject",
### F.143 [更正 F.141] 那条"产品缺陷"**不成立** —— 真凶是**夹具读错槽位**；产品链路一直在工作
    };
### 6. 两条清理修正（都是实测逼出来的，不是预防性改动）

<!-- [恢复缺口 行约 4951–4957] 该行段未被任何一次读取/grep 覆盖 -->

- **待办**：夹具那一行改掉 + 重跑诅咒罐相位证明 CHECK 转绿（见 F.144 的派单）。

<!-- [恢复缺口 行约 4959] 该行段未被任何一次读取/grep 覆盖 -->


- **转绿证据**：`runId=r1-20260920-175626-042`（A 端 `T10-01-1-observations.tsv` 末行）
  `slot=0 reportedSlot=1 cursedPlayers=[none]->[n/a] curse=0->0 hostCurseBySlot=0->1 broken=destroyed enemiesKilled=1->1`
  ⇒ **`hostCurseBySlot 0->1`**（主机学到了 B 踩罐那一下），A 端 `checks=21 failures=0`、四端 `productFailures=0` ✔ —— **F.143 的结论被此跑正面复现**
### F.144 `P5-22` 诅咒罐 **CHECK 已转绿**（正面对撞 F.143 的结论）；`P5-23` 补三层"无给源"读数；夹具 reset 收养问题已定位待收口

<!-- [恢复缺口 行约 4965–4966] 该行段未被任何一次读取/grep 覆盖 -->

 `slot=0 reportedSlot=1 cursedPlayers=[none]->[n/a] curse=0->0 hostCurseBySlot=0->1 broken=destroyed enemiesKilled=1->1`

<!-- [恢复缺口 行约 4968–4972] 该行段未被任何一次读取/grep 覆盖 -->

 已向 `P529Verify` 发纪律要求：**只停自己起的进程**；发车前确认 `Get-Process -Name EtG` **连续为空**；跑完回报"机器已交还"。

<!-- [恢复缺口 行约 4974–4977] 该行段未被任何一次读取/grep 覆盖 -->

  已向 `P529Verify` 发纪律要求：**只停自己起的进程**；发车前确认 `Get-Process -Name EtG` **连续为空**；跑完回报"机器已交还"。
### F.145 `P5-22`/`P5-23` 跑批**拿回 `FOUR-PLAYER-PASS` 门禁**（四端 43/43 0 失败），三条绿 + 一个新可验真源
<!-- [恢复缺口 F.145：正文未能在会话日志中恢复] -->
### F.146 <标题缺失：恢复缺口> <!-- 原标题截断，未恢复；原截断文本：`P5-29` -> true -->
- **跑批**：`runId=r1-20260920-180103-783`（候选 `r8-3ac945138bba-p64-5a1282`）。**我独立核对跑目录**：四端 `RESULT: 43/43 passed; failures=0` ✔；
  子代理给的 `R1_RESULT infra=PASS product=PASS protected=True` 是 runner 打印 `FOUR-PLAYER-PASS` 并 `exit 0` 的**门禁条件**（`tests/run_r1_dungeon.ps1:695`）；

<!-- [恢复缺口 行约 4983–4985] 该行段未被任何一次读取/grep 覆盖 -->

 子代理给的 `R1_RESULT infra=PASS product=PASS protected=True` 是 runner 打印 `FOUR-PLAYER-PASS` 并 `exit 0` 的**门禁条件**（`tests/run_r1_dungeon.ps1:695`）；

<!-- [恢复缺口 行约 4987] 该行段未被任何一次读取/grep 覆盖 -->

  它的控制台尾部被裁到 8000 字符、`FOUR-PLAYER-PASS` 那行落在截断之外 ⇒ 它**主动标为 [INFERENCE]、不冒充亲眼读到** ✔（实质证据以四端 43/43 与门禁条件为准）
- **residue 真因更正**（不是诅咒罐的游离子精灵）：`CartTurretController` 一旦 active 就每 `TimeBetweenShots`(0.2s) 朝最近玩家开火且**没有公开停火入口**
  ⇒ 探针测完到用例结束留下的是**危险弹体**，reset 的 `new dangerous native projectile remains` 计入 `count=4/4/5` ⇒ reset 屏障超时。
  修法（`tests/TestDungeonEffectsCases.cs:5499-5509`）：测量完成后 `turret.enabled = false`（**只 disable 组件、不销毁对象**，reset 归属账目不受影响）并把 `stoppedAfterMeasurement=True` 写进观测 ⇒ count 归零、屏障通过 ⇒ `infra=PASS` ✔
- **三条绿**：① `cursepot` —— A 端 `hostCurseBySlot=0->1`（CHECK 原文未改）✔；② `hanging` / `hanging-state-cavein` 四端 AGREE `distinct=1` ✔；

<!-- [恢复缺口 行约 4993] 该行段未被任何一次读取/grep 覆盖 -->

  **run13 的 HUD 裁图未逐张判读**（budget 耗尽）⇒ **不冒充已逐张核完** ✔

<!-- [恢复缺口 行约 4995] 该行段未被任何一次读取/grep 覆盖 -->


- **主跑（post-load 路径）** `runId=20260920-175302-133`，`-Scenario reconnect -ReconnectMode wrong-character`：
  四端 `A 92/92`、`B 83/83`、`C 56/56`、`D 83/83`（failures=0）、**`FOUR-PLAYER-PASS`** ✔

<!-- [恢复缺口 行约 4999–5009] 该行段未被任何一次读取/grep 覆盖 -->

  2. 被恢复的客户端**四端都认定为断线前那个角色**（`character=5`）✔
  3. **手动高亮的另一个角色（PlayerBullet）在换层加载前被纠正回断线角色（PlayerMarine）** ✔✔ —— 正是 `P5-29` 修复的行为
  4. 纠正后的客户端重新装回枪/被动/主动，且**其恢复编码与断线前快照逐字节一致** ✔
### F.147 `P5-26` **第三个真实缺陷已修**：负数实例 id 被 `key >= 0` 守卫吞掉（0x90 包内字段恒为哨兵）
  6. 挂起的 drop/grant 重放**不会复制装备**；旧统计保留、新的原生伤害只被接受一次 ✔
- **实机证据**（`runId=20260920-182613-832`，夹具只读探针）：`JAMMED-NOTE-PROBE jammed=1 instance=-104118 pending=0 pendingKeys=[]`；
  `JAMMED-PUBLISH-PROBE key=75 jammed=1 boss=0 forced=0 **curseMean=-1 roll=-1 hp=36.6428566->138.25**`；而同 key 的产品自身日志是 `JAMMED: key=75 slot=0 curseMean=9 roll=0.x jammed=1`（**主机本地判定是对的**）

<!-- [恢复缺口 行约 5017–5020] 该行段未被任何一次读取/grep 覆盖 -->

 `JAMMED-PUBLISH-PROBE key=75 jammed=1 boss=0 forced=0 **curseMean=-1 roll=-1 hp=36.6428566->138.25**`；而同 key 的产品自身日志是 `JAMMED: key=75 slot=0 curseMean=9 roll=0.x jammed=1`（**主机本地判定是对的**）

<!-- [恢复缺口 行约 5022–5026] 该行段未被任何一次读取/grep 覆盖 -->

- **待办**：部署后由 `P526Runtime` **重跑**证明包内字段与主机本地一致（判据不放宽）。

<!-- [恢复缺口 行约 5028] 该行段未被任何一次读取/grep 覆盖 -->


- **跑批**：`A 103/103`、`B/C/D 各 74/74`（failures=0），product `41/0`；`FOUR-PLAYER-PASS` ✔
  R3：`p95 26.0/15.1/16.8/15.0 ms`（全 <35 告警线）✔

<!-- [恢复缺口 行约 5032] 该行段未被任何一次读取/grep 覆盖 -->

### F.148 `P5-26` 运行期**九个条目全部 VERIFIED（含五个特殊性）**，`runId=20260920-183310-038`（`FOUR-PLAYER-PASS`）

<!-- [恢复缺口 行约 5034] 该行段未被任何一次读取/grep 覆盖 -->

 R3：`p95 26.0/15.1/16.8/15.0 ms`（全 <35 告警线）✔

<!-- [恢复缺口 行约 5036–5038] 该行段未被任何一次读取/grep 覆盖 -->

 修复前会报告 contextless 包数量（72），修复后应报 **0**。⇒ 正在按此重跑。

<!-- [恢复缺口 行约 5040–5042] 该行段未被任何一次读取/grep 覆盖 -->

  修复前会报告 contextless 包数量（72），修复后应报 **0**。⇒ 正在按此重跑。
### F.149 `P5-26` ✅ **收口**：哨兵修复已部署并验证（contextless 包 **72 → 0**），运行期九项全绿

- **修复后干净跑** `runId=20260920-184132-193`（产品 `md5 82df0b8fb6c030bc6d451a539358feb6` = 含全部修复的部署批）：
  **`FOUR-PLAYER-PASS`**（exit 0），`A 100/100`、`B/C/D 各 74/74`，`FOUR-PLAYER-PRODUCT-SUMMARY checks=41 failures=0` ✔

<!-- [恢复缺口 行约 5048–5061] 该行段未被任何一次读取/grep 覆盖 -->

- **本项累计产出**：3 条真实缺陷（迟到旧世代包、负数实例 id 哨兵、LotJ/Jammed 同族审计）+ 全部离线与运行期证据。

<!-- [恢复缺口 行约 5063] 该行段未被任何一次读取/grep 覆盖 -->


- **重大更正（推翻我自己在 F.114 附注里的结论）**：本机**物理桌面实测 `6000×3840 @150%`**（主屏物理 `3840×2160` + 竖屏 `2160×3840`）
  ⇒ **真正的 2160p 渲染可行**。F.114 说的"真 2160p 不可行"只对**桌面截图**成立（窗口底部 56px 落在屏外），

<!-- [恢复缺口 行约 5067] 该行段未被任何一次读取/grep 覆盖 -->

### F.150 `P5-27` ✅ **收口：三档分辨率实测（1080p/1440p/2160p）**，比值与公式逐像素吻合

<!-- [恢复缺口 行约 5069–5078] 该行段未被任何一次读取/grep 覆盖 -->

- **本项累计产出**：3 条真实缺陷（迟到旧世代包、负数实例 id 哨兵、LotJ/Jammed 同族审计）+ 全部离线与运行期证据。

<!-- [恢复缺口 行约 5080] 该行段未被任何一次读取/grep 覆盖 -->
<!-- [恢复缺口 行约 5084–5085] 该行段未被任何一次读取/grep 覆盖 -->

  | `HudScale()`/`SettlementPanelScale()`（反射直读） | 1.0000 | 1.3333 | 2.0000 | **是读出来的，不是推断的** ✔ |
- **HUD 相对视口的起点也随 s 走**：血条 y `127 → 619 → 254`（1440p 视口起点 y=450，`127×1.3333+450=619.3`）三档均落公式值 ±1px ✔
- **四端标准跑批 3 次**（`-Scenario vitals -RoleCount 4`，960×540，s=1）：`A 147/147`、`B/C 138/138`、`D 139/139`，failures=0，**三次均 `FOUR-PLAYER-PASS`** ✔
  R3（run3）：`p95 11.98/13.57/11.78 ms`（C 的 max 2121ms 为加载帧）✔
- **如实声明未覆盖**：断线/重连横幅、救援浮窗与救援进度条、结算页（都要求多端状态；结算页单机会落到原生 `YOU DIED` 页）；

<!-- [恢复缺口 行约 5091–5092] 该行段未被任何一次读取/grep 覆盖 -->

### F.151 `P5-22`/`P5-23` ✅ **可推进部分收口**：GunberMuncher 端到端落地、simpleturret 判"全资源集不可达"

<!-- [恢复缺口 行约 5094–5095] 该行段未被任何一次读取/grep 覆盖 -->

            sb.Append(", mag=").Append(DescribeMagnificence());
  `CROSS-END-TABLE rows=40 agree=26 diverge=14`（14 条全部是既有"设计上逐端不同"的已归档行：`cartturret-state`/`conveyor-state`(时钟)/`cursepot`(逐槽)/`table-clear`(已降级)/`trap-family-probe`(邻域枚举)）✔
            sb.Append(", jam=").Append(DescribeJammed());
            // P5-5：LotJ 的 present/探针/计数（探针把清单那条 A 级争点的实测答案带出来）。
            sb.Append(", lotj=").Append(DescribeLordOfTheJammed());

<!-- [恢复缺口 行约 5101–5103] 该行段未被任何一次读取/grep 覆盖 -->

- 候选 `r8-517c2743a880-p64-a92ab9`（219 inputs）

<!-- [恢复缺口 行约 5105] 该行段未被任何一次读取/grep 覆盖 -->


- **权威跑** `runId=r1-20260920-193557-550`（候选 `r8-517c2743a880-p64-close4`，219 inputs）：
  `R1_RESULT infra=PASS product=PASS`，四端 `checks=23/20/19/19 failures=0`，**`FOUR-PLAYER-PASS`**，`PRODUCT-FAIL 计数 = 0` ✔
### F.152 `P5-28` ✅ **自动化验证成功（不需要用户手动）**：注入原生暂停键 ⇒ 救援条走完下一拍就站起来，且复活后能被原生摇杆开走

<!-- [恢复缺口 行约 5110–5111] 该行段未被任何一次读取/grep 覆盖 -->

 `R1_RESULT infra=PASS product=PASS`，四端 `checks=23/20/19/19 failures=0`，**`FOUR-PLAYER-PASS`**，`PRODUCT-FAIL 计数 = 0` ✔

<!-- [恢复缺口 行约 5113–5115] 该行段未被任何一次读取/grep 覆盖 -->

 ⇒ 本批四端一致性的**真正证据是日志/tsv 的 `CROSS-END-*` 表**（26 AGREE / 14 DIVERGE，均有归档解释），**不冒充截图证据** ✔
- **更强的一条（超出原计划）**：`PRODUCT-PASS rescue-c-b 复活后的身体真的被原生摇杆开走了（best=1.875 格 方向#0 起点=170.188,23.125 终点=172.063,23.125 injectedFrames=39）` ⇒ 不只是"站起来"，而是**真的受原生输入控制** ✔✔
- **其它**：`PAUSE-MENU closed … frame=6232 paused=False`；`产品自己写下了 Player REVIVED（player.log 里 1 行）`；
  `REVIVE-PENDING 与重试计数一致：需要重试时才打日志、且随后清零（retries/lines 全 0）`；`复活之后待复活不再反复（0 -> 0）`；`the episode closes in Alive on every end` ✔
  ⇒ 本批四端一致性的**真正证据是日志/tsv 的 `CROSS-END-*` 表**（26 AGREE / 14 DIVERGE，均有归档解释），**不冒充截图证据** ✔

<!-- [恢复缺口 行约 5121] 该行段未被任何一次读取/grep 覆盖 -->

     —— 但**产品救援路径只认 `IsPaused`**（`src/EtgMultiplayerLifecycle.cs:634`）⇒ 两页对这条 bug **等价**（范围如实声明，不夸大）✔
- **跑批** `runId=20260920-195627-548`（B 端 `result.log` 原文，**我已独立复核跑目录**）：四端
  `A 369/369`、`B 368/368`、`C 360/360`、`D 358/358`，**全部 0 失败**；product **129 checks / 0 fail**；`FOUR-PLAYER-PASS`；四行 `STUTTER`（`p95 10.8~11.8 ms`）✔
### F.180 第 27 轮续⑪（2026-09-21 深夜）：`build/` 无引用跑测目录清理（用户批准，**只删无引用**）

- **日期**：2026-09-21
- **背景**：用户问 `build/` 里都是什么、能否删。实测 `build/` = **117.5 GB / 124.6 万文件**，其中
  `four-player/` 占 **113.94 GB**（3116 个跑测目录）、`visual/` 1.85 GB、`next-round/` 1.20 GB、
  `candidates/` 19 MB、`ledger-recovery/` 19 MB、顶层散草稿 1408 个文件 20 MB。
- **判据（三条同时满足才删）**：① 目录名匹配 runId 形态 `YYYYMMDD-HHMMSS-mmm` **或**早期手工命名（`rN-…`）；
  ② 该名字在**仓库内所有文本文件**（`build/` 之外，436 个 `.md/.tsv/.csv/.txt/.log/.json/.cs/.ps1/.py`）里
  **一次都没出现**；③ mtime 距今 ≥2 天。另：reparse point、未识别命名一律保留。
- **执行**（脚本 `build/_cleanup_runs.py`，支持干跑/`--apply`）：
  - 第一批：**1215 个**无引用 runId 目录 → 释放 **8.1 GB**（清单 `build/manifests/cleanup-unreferenced-20260921-223715.tsv`）；
  - 第二批：**475 个**无引用手工命名目录（`r6-p06-t0302*` / `r1-20260913-*` 等）→ 释放 **39.8 GB**
    （清单 `build/manifests/cleanup-unreferenced-20260921-224239.tsv`）。
  - 两批 **0 失败**；`four-player/` 从 **113.94 GB → 65.78 GB**（共释放 **48.2 GB**）。
- **抽查**：保留的旧目录确实被文档引用（例 `20260906-033820-199` → `docs/superpowers/plans/2026-09-06-four-player-gameplay.md`）；
  清单里 **0 个** `20260921` 开头的目录（今日跑测全保留）；工具链文件 `EtgMultiplayerMod.dll`/`fixture-check.dll`/
  `UdpFaultProxy.exe` 与 `candidates/`(470)/`visual/`(169)/`next-round/`(890) 均未动。
- **更正（我先前估算错了）**：曾按"目录个数占比"外推说可释放 ≈94 GB —— **错**。早期跑测每个只有 ~7 MB，
  真正占空间的是**被引用的**手工命名弱网跑测（`r6-p07-weak80-t0302d` 单个 1.4 GB），所以无引用集合只有 **48.2 GB**。
- **剩余大头（未动，需用户点头）**：`four-player/**/fault/` 原始代理日志 **67.5 GB / 5640 文件**
  （被引用目录里 34.4 GB）。文档只引用过 `fault/*-packets.bin`、`fault/*-delivery.tsv`（各 1 处），
  **从未引用 `fault-A.log`/`fault-B.log`** ⇒ 只删 `fault-*.log`、留 `*-packets.bin`/`*-delivery.tsv` 可再省 ~34 GB 且不动被引用证据。

### F.181 【事故】清理跑测目录时 `shutil.rmtree` **跟进 junction**，删空了游戏的 `EtG_Data`（已加固，恢复靠 Steam 校验）

- **日期**：2026-09-21 深夜（清理第二批 22:42 之后发现）
- **事实**：跑测目录 `build/four-player/<runId>/runtime/` 里有一个 **junction**
  `EtG_Data -> G:\SteamLibrary\steamapps\common\Enter the Gungeon\EtG_Data`（runner 为省空间的做法）。
  F.180 的清理用 `shutil.rmtree` —— 它在 Windows 上**把 junction 当普通目录跟进**，于是把**游戏真数据目录的内容**删空：
  现在 `EtG_Data/` 为空（mtime 22:42，正是第二批删除时刻），`runtime/EtG_Data` 里 0 个条目。
- **影响面（已逐项确认）**：**只有 `EtG_Data/` 被删空**。`BepInEx/`（`plugins/`、`core/`、`config/` 齐全）、
  `EtG.exe`、`UnityPlayer.dll`、`winhttp.dll`、`doorstop_config.ini`、`multiplayer_mod/`、存档（在 `AppData`）**均完好**。
  同期 4 端实跑因此失败：`error CS0006: 未能找到元数据文件 ...\EtG_Data\Managed\*.dll`。
- **恢复**：Steam → 库 → 右键 Enter the Gungeon → 属性 → 已安装文件 → **验证游戏文件完整性**（重新下载 `EtG_Data/*`）。
- **加固（已落地）**：`build/_cleanup_runs.py` 改为：
  ① 删除一律走 `cmd /c rd /s /q`（Windows 的 `rd` **不跟进** junction）；
  ② 删前先 `reparse_inside()` 扫出目录内所有 reparse point，逐个 `os.rmdir` **只删链接**；
  ③ `dir_size()` 不再跟进 reparse point（体积口径也不会被目标污染）。
- **教训（写进规则）**：本仓任何**递归删除**都必须先扫 reparse point —— 跑测目录里存在指向游戏数据的 junction，
  一次 `rmtree` 就能把游戏装坏。

### F.182 第 27 轮续⑫（2026-09-21 深夜）：`P2-6` **专门一轮跑完并四端通过**（host-resume + 现场造币 + 结果包回滚）

- **日期**：2026-09-21
- **runId**：`build/four-player/20260921-225745-313`（`FOUR-PLAYER-PASS`）
- **命令**：`tests/run_four_player.ps1 -Scenario host-resume -LaunchGame -TimeoutSeconds 420 -CandidateProfile build/candidates/r8-b5e3bea8032e-p64-03d5f2.json`
- **结果（runner 逐行）**：
  - `INTERRUPTED A/C`（**强制终止**主机与 C，非正常关服）→ `RESTARTED A/C native saved-run menu required` → `CONTINUATION MENU INITIALIZED A/C`；
  - 逐端全绿：**A 58/58、C 61/61、B 162/162、D 148/148，failures=0**；
  - 三条 `VERIFIED host continuation:`（原子四端快照 + 强制终止/原生续行 + C 重进菜单；两台在线客户端 + 一台重启客户端**回滚同一份装备转移且不重复**；原生与协作计数器存活、新子弹/伤害/装备共享仍工作）。
- **"现场造币 + 扣结果包"证据**：夹具断言 `B PASS the saved B weapon and currency roll back together; the later C journal cannot duplicate that weapon`
  （源码 `tests/FourPlayerHostContinuationScenario.cs:255,347,378`：`inventory.currency == 900 + slot`、回滚后 `902`）。
- **R3 卡顿**：`STUTTER role=A p95Ms=11.53 maxMs=130.33 | B p95=13.56 max=112.83 | C p95=11.55 max=**2169.13** | D p95=12.77 max=116.46`
  —— p95 全部 ≤13.6 ms（远低于 50 ms 告警线）；**C 的 2.17 s 尖峰是"进程被强杀后重启"那一刻**（同一进程的帧时序列含重进菜单），不是游戏内卡顿。
- **R1 四画面核对**：桌面同刻抓图 3 轮（`build/visual/visual-20260921-225813-112/`），
  **第 1/2 轮四窗口同框**（同一 Boss 房、同一 HUD 布局、会话计时 09:28~09:30），**但左半屏被前台聊天客户端遮挡** ⇒
  按 R1 的坑①判为**部分可用**；改用**夹具屏障帧**核对：A 与 B 的 `host-resume-complete.png` 同房同几何、
  四人位置一致、HUD `P1-P4` 一致、**金币同为 37**（右下弹药数不同属各玩家自身状态，符合预期）。
- **结论**：`P2-6` 的"跨代际"半边**有专门一轮且全绿**；本项收口。

### F.183 第 27 轮续⑬（2026-09-21 深夜）：三类完整度（方向/冻结/碎裂）**覆盖场景已跑**，碎裂一类**被资产库卡住**（证据到手）

- **日期**：2026-09-21
- **覆盖场景**：`tests/run_four_player.ps1 -Scenario dungeon -RoomSet T10 -CaseSet T10-01 -LaunchGame -TimeoutSeconds 600 -CandidateProfile <最新候选>`
  ⇒ **`CASE-RESULT T10-01 infra=PASS product=PASS` ×4**（runId `r1-20260921-231204-100`；`r1-20260921-230307-126` 同型全绿）。
- **逐类读数**（`<run>/<role>/T10-01-1-observations.tsv` 的 `frozen-shatter` 行）：
  - **方向**：`dir/ang` 已在周期 diag（F.178）＋用例内方向变体断言；本用例不额外产方向样本。
  - **冻结**：权威端 `frozenFlag=1`（`deathStatusFrozen` 增量 ✓）、`variants … normal=1` —— 断言 `the authority recorded the frozen status on the death terminal on A` **通过** ✓。
  - **碎裂**：`freeze/shatter/quick = 0/0/0`，三端 `replays=0/0/0` ⇒ **没被跑到**。
- **根因（本轮新证据，不是猜测）**：夹具加了一行受害者探针
  `A FROZEN-SHATTER victim probe: hasController=0 prefab=BulletMan(Clone)`
  ⇒ 这具尸体**压根没有 `FreezeOnDeath` 组件**，而权威侧 `NativeDeathVariant`（`src/EtgMultiplayerMod.cs:1744-1773`）
  正是读 `FreezeOnDeath.IsDeathFrozen / IsDisintegrating` 来判 freeze/shatter 的 ⇒ 没有控制器就只能按设计返回 `normal`
  （**产品行为正确**，不是产品红）。T06 的全库扫描（`freeze-expected.txt`）同样没找到带 `FreezeOnDeath` 的预制体。
- **试过并回退的路径（如实记）**：把 T10 的冻结改成**原生路径**（冰 goop + `GameActorFreezeEffect` 反复施加到 `IsFrozen`，
  与 T06 同法）后实测 `r1-20260921-230931-230`：冻结成功（`frozen=1 amount=100 goop=1`）但**这一发 99999 伤害没产生任何终端**
  （四端 `variants=0/0/0/0/0 frozenFlag=0 descriptors=0`、`CASE-RESULT product=FAIL`）⇒ 冻结态击杀与该用例"快速击杀"前提冲突，
  **已回退**为直接置位（保留探针），回退后重新全绿（`r1-20260921-231204-100`）。
- **剩余（需外部条件）**：要真正断言"碎裂"，夹具必须换一具**带 `FreezeOnDeath` 的预制体**（或在离线契约用例里直接测变体映射）。
  本机已装资产库（30 bundles / 4207 assets 扫描过）里没有这种预制体 ⇒ 该项**挂在资产条件上**，不是代码问题。
- **顺带记录（非本项）**：本跑仍报 `R1-ENV-VIS-FAIL kinds=cart,trap`（`ENV-VIS-TRAP-FAIL reason=suppress-outran-replay`），
  与台账既有记录（`r1-20260921-030100-850`：`kinds=cart,turret,trap`）同型 ⇒ 是既有红，不是本轮引入（turret 那类已转绿）。
  **【2026-09-22 更正】** 该红已在 `docs/execution-todo-2026-09-21.md` §4.1 定性关闭：两类都是**判据口径**问题
  （cart 缺行 + 旧关系式②把"本端自开火"误判成洞），判据已替换为**跨端缺口** `reason=replica-shortfall`
  （产品侧无缺陷；`run=r1-20260922-022034-419` / `-022318-554` 两轮 `ENV-VIS-CROSS-END-OK`）。
- **改动**：`tests/TestDungeonEffectsCases.cs:4701-4724`（受害者探针 + 回退说明注释）、观测行加 `controller[...]` 字段（`4771-4794`）。

### F.184 第 27 轮续⑭（2026-09-21 深夜）：**用户新需求 —— 联机延迟显示**（左侧 P1–P4 名字后面一列）+ 顺带修掉 legacy 死亡回退的"固定 22.5°"

- **日期**：2026-09-21（用户两次细化：先"右上角一个数字"，再"放到左侧 P1–P4 名字后面"，最后"血条数字和延迟数字要对齐"）
- **测量（产品改动，协议**同版追加**）**：心跳尾部再追加 8 字节做 ping/pong
  - `[28..31]` = 本端发送时刻（ms，本端时钟）；`[32..35]` = 最近一次收到的对端时刻（回显）；
  - 对端把我的 `[28..31]` 原样回显 ⇒ `RTT = 本端现在 − 回显值`，**同一条时钟相减、不需要对时**；
  - 收到**新时刻**立刻回一条心跳（限速 150ms、只对新时刻）——否则回显要等对端下一个心跳周期，
    实测本机回环都能读到 **36~239ms** 的假延迟；加即时回显后降到 **12~85ms**（见下）；
  - 读侧纪律与既有计数尾一致：`HasHeartbeatPing` 只在"够长"时才读，旧格式心跳照收。
  - 实现：`src/EtgMultiplayerMod.cs`（`HeartbeatPingSize`、`FillHeartbeatPacket`、`SendHeartbeatTo`、
    `NoteHeartbeatPing`、`PromptHeartbeatReply`、`WorstLatencyMs`、`Peer.lastPeerStamp/lastSentStamp/rttMs`）、
    `src/EtgMultiplayerSession.cs:576-588`（收侧解析 + 把 RTT 镜像到槽位记录）、
    `src/EtgMultiplayerHud.cs`（队伍行第三列）。
- **显示（HUD）**：左侧队伍列表每一行 = `P<n> 名字(9 字符) | 延迟 | 血量`，**延迟与血条数字左对齐同一列**
  （用户 2026-09-21 明确要求；血条数字原先右对齐在 x+170 被判"太靠右"，已回到 x+112 与延迟同列）。
  本机行显示 `--`（自己到自己没有链路）；>150ms 黄、>300ms 红。右上角那一版按用户后续要求**已删除**（不留死代码）。
- **证据（四端实跑）**：`-Scenario vitals` **`FOUR-PLAYER-PASS`**
  - `build/four-player/20260921-233420-346`（对齐版，`rtt` 17~85ms）、`build/four-player/20260921-233157-036`（列版，12~59ms）；
  - 逐端 `LINK … rtt=` 实测：A 12~31 / B 22~59 / C 14~42 / D 20~58（**主机 A 也有数字** —— 它测的是到每个客户端的往返）；
  - 帧图判读（引擎帧缓冲，不受桌面遮挡）：`build/visual/latency-aligned-check.png`（`A/floor2.png` 左上角 4 倍放大）
    四行 `P1 … -- / P2 … 22ms / P3 … 30ms` 与血量 `2.5/3` 逐列对齐。
  - R3：p95 12.85~15.32ms（<50ms 告警线）；C/D 的 max 2.1~2.5s 尖峰是**换层/收尾**那一下，与既有各轮同型。
- **顺带（同一轮的产品改动）**：`src/EtgMultiplayerDeathFx.cs` 的**无描述符回退**不再用写死 22.5° 的 legacy 顺序，
  改为按尸体自身朝向反推角度、走与带描述符时**同一条** `EnemyDeathProfiles.Resolve`（新增计数 `fbk`/`fbp` 进周期 diag）。
  - 验证状态：**已实现、计数已进 diag，但覆盖场景还没打出非零 `fbk`** ——
    `r10-death-drop`（丢光 h2c 死亡描述符）跑 `T06-03` 得到 `miss8 grace8/0/8 tomb42`，说明宽限确实按预期过期，
    但那一跑 `lgc=0 fbk=0`（该用例里死亡表现路径没落到"播 clip"这一步）且客户端 `product=FAIL`、整体 `infra=INVALID`
    ⇒ **不能算验证通过**，留待下一轮用能真正触发回退的场景（或离线契约用例）补。
- **备注**：本轮另一处用户可见变化：队伍名字由 11 字符收紧到 9 字符（给延迟列腾位）。
- **[用户澄清后定稿] 语义 = "该玩家与主机之间的往返延迟"**（用户 2026-09-21 追问"不应该是非主机对主机的延迟吗"）：
  星型拓扑里客户端只与主机有直连，因此
  - **主机屏幕上**：主机自己那一行 `--`（它就是主机），每个客户端那一行 = **该客户端 ↔ 主机的 RTT**；
  - **客户端屏幕上**：**自己那一行** = 自己 ↔ 主机的 RTT（唯一链路），主机行与其它客户端行都是 `--`（无直连、测不到）。
  - 定稿证据（`build/four-player/20260921-233734-337`，`FOUR-PLAYER-PASS`）：
    `build/visual/latency-host-semantics-A.png`（主机 A：`P1 -- / P2 17ms / P3 39ms`）、
    `build/visual/latency-host-semantics-B.png`（客户端 B：`P1 -- / P2 49ms（自己）/ P3 --`）。
  - 可选增强（未做，记在此）：让主机把各客户端的 RTT 转播出去，这样客户端也能看到"别人到主机"的数字。

### F.185 第 27 轮续⑮（2026-09-21 深夜）：宽限过期不再"静默销毁"——改播**按朝向解析**的死亡表现（`fbk` 首次非零，9/9 全中）

- **日期**：2026-09-21
- **动机**：F.184 里那条"legacy 回退按朝向解析"的改动**一直没被触发**（`fbk=0`）——查下去发现
  `ExpireCorpseGraces()`（`src/EtgMultiplayerWorld.cs:129`）在宽限过期时是**直接 `Despawn/Destroy`**，
  根本不走死亡表现 ⇒ 台账 **W-1** 说的"战斗越密死得越难看"正是这条路径。
- **改动**：过期时改调 `ReplayEnemyDeathVisuals(state, null)` —— 用尸体自身朝向反推角度、走
  `EnemyDeathProfiles.Resolve` 的方向表/角度表解析 clip，播完由它自己收尾（尸体/销毁语义与旧路径一致，
  只是多了那段动画）；`enemyReplicasDiscarded` 照旧 +1（同一个事实）。
- **验证（定向故障跑）**：`-Scenario dungeon -RoomSet T06 -CaseSet T06-03 -FaultScript tests/assets/test-dungeon/faults/r10-death-drop.json`
  （丢光主机→客户端的全部死亡描述符），runId `r1-20260921-234101-112`：
  - 客户端三端 `miss9 grace9/0/9 **fbk9** fbp=**by-angle** lgc0 disc9` —— **9 次宽限过期全部播出了按朝向解析的死亡**，
    且走的是**角度表**（`by-angle`）而不是旧的固定 22.5° 名字回退（`lgc` 保持 0）；
  - 权威端 A `app0 miss0 …`（它自己原生播，符合预期）；
  - 用例判定 `CASE-RESULT T06-03 infra=INVALID product=FAIL`（**故障注入跑**，`infra=INVALID` 是这条 fault 的既有口径；
    客户端 FAIL 的判据就是"没有描述符时预期落空"，与本改动无关 —— 本项看的是计数证据）。
- **实机会话的独立旁证（用户当场那局，`BepInEx/plugins/etgm_logs/etgm_pid{46336,51248,61232,55048}.log`）**：
  主机 `app0 miss0 tomb0`；三个客户端 `app1 miss0 **tomb6** grace0/0/0` —— 6 次"描述符比移除**晚到**"
  （tombstone 命中）⇒ 那 6 具尸体在客户端**已经没有东西可播**了（身体早被移除）。这是 W-1 的另一条路径，
  **无法事后补救**（要修得让移除本身等描述符），留作 W-1 的裁定输入。
- **仍然待办（如实）**：`tomb` 路径（移除先到）目前只能丢弃；要覆盖它必须让移除与描述符成对到达（协议级改动 ⚠️ 需裁定）。

### F.187 Ping 计算与同步改为 **Host 权威**（用户 2026-09-22 指定）

- **需求**：不动现有 Ping 显示与其它同步逻辑，只改"算与同步"——B/C/D 各自只测**自己 ↔ 主机 A** 的 RTT（不算客户端之间），
  由**主机统一维护** A/B/C/D 的 Ping 并以**低频（约 5s）**复用现有心跳广播给所有客户端，四端看到同一份数值；
  RTT 要平滑、要处理超时/断线；**禁止每帧发送或新增高频通信**。
- **改动**：
  - `src/EtgMultiplayerMod.cs`：心跳尾部新增 **9 字节 Ping 表块**（1 字节标志 + 4×u16 毫秒，`0xFFFF` = 该槽位未知），
    心跳包缓冲同步扩容；`BuildPingTable()` 由主机在**每个 5s 窗口填一次**（`PingReportInterval=5`），
    **按窗口**判定（原实现写在 `SendHeartbeatTo` 里 ⇒ 只有当帧第一个对端收得到表，实测 C 只有 s2、s1/s3 恒 `--`，已修）；
    `NotePingReport()` 客户端读表（`PingReportStaleSeconds=15` 超时 ⇒ 该槽位回到 `--`）；`LocalPingMs()` 主机侧显示源；
    `ReportedPingMs()` 客户端显示源；`PingChainProbe()` + `rttEchoMisses` 为有界诊断。
  - `src/EtgMultiplayerSession.cs`：收到带标志的心跳时解析 Ping 表。
  - `src/EtgMultiplayerHud.cs`：延迟列改为"主机读本地权威值 / 客户端读主机广播的表"（**只换数据来源，UI 一行未动**）；
    新增 `HUD-PING` 探针（**每 5s 一行**，有界）。
  - `tests/run_r1_dungeon.ps1`：安全心跳阈值 10s → **25s**（四端并发时客户端进层可卡 10~20s，当晚三次 `SAFETY_HEARTBEAT_TIMEOUT` 假失败：vitals/currency/T10）。
- **证据**（`run=20260922-001933-768`，`FOUR-PLAYER-PASS`；候选 `r8-b620ecd76e2a-p64-dd0738`）：
  - 主机 A：`HUD-PING role=host s1=30ms s2=15ms s3=25ms local[--,45ms,83ms,63ms]` —— 本机测得的每客户端 RTT；
  - 客户端 B/C/D：`HUD-PING role=client table[--,30ms,15ms,25ms]` —— **三端逐字节相同**，且等于主机广播的那一份；
  - `s0`（主机自己那一行）恒为 `--`（不存在"自己到主机"的链路，语义与既有显示一致）；
  - 频次：表只在每个 5s 窗口的**一次**心跳里出现（9 B/5s），未新增任何高频通信；显示路径未改 UI。
  - **四端逐字节一致**（`run=20260922-002128-861`，同一时刻四行完全相同）：
    `host/client s0=-- s1=23ms s2=22ms s3=80ms` ×4；
  - 回归：`vitals` 20260922-000930-606 / 001248-475 / 001506-409 / 001722-229 / 001933-768 / 002128-861、
    `deaths` 20260922-002314-476 / 002427-038 / 004220-389 全 `FOUR-PLAYER-PASS`（001722-229 那次是夹具自身 exit-1，非本改动）；
  - 截图工具回退记录：试过 `PrintWindow(PW_RENDERFULLCONTENT)` 绕开"前台窗口遮挡"（R1 坑②），实测会卡住 D3D 窗口渲染线程
    （当次 run 900s 超时，20260922-002622-008）⇒ 已撤回，保持 `CopyFromScreen + HWND_TOPMOST`。
- **日期**：2026-09-22

### F.186 第 27 轮续⑯（2026-09-21 深夜）：今日四处产品改动后的**回归清扫**（vitals/deaths/pickups/currency 全绿）+ 抓到一次"客户端没连上"的启动偶发

- **日期**：2026-09-21/22 跨零点
- **背景**：今晚动了四处产品代码 —— ① 心跳尾部追加 8 字节 ping/pong + 即时回显（延迟显示）；
  ② 队伍 HUD 加延迟列（名字 9 字符、血条数字与延迟同列）；③ 无描述符时按尸体朝向解析死亡 clip；
  ④ 宽限过期不再静默销毁、改播该回退。四处都各自有定向验证，但**没有跑过主场景回归**。
- **清扫结果（同一候选 `r8-40e2ed90acc8-p64-3a7262`）**：
  | 场景 | runId | 结果 | p95 / max（R3） |
  | --- | --- | --- | --- |
  | `vitals` | `20260921-233734-337` | **PASS** | p95 11.2~14.3ms / max 129~2506ms |
  | `deaths` | `20260921-235309-742` | **PASS**（checks=11 failures=0） | p95 12.2~13.6ms / max 135~2278ms |
  | `pickups` | `20260921-235626-770` | **PASS** | p95 12.6~15.1ms / max 86~98ms（本晚最干净） |
  | `currency` | `20260921-235855-338` | **PASS**（B 66/66） | p95 12.3~15.1ms / max 133~2355ms |
  | `boss` | `20260922-000032-121` | **PASS**（四条 `VERIFIED boss`：四份私有奖励 + 共享基座 Master Round 每人恰好 1 份） | p95 11.3~13.5ms / max 85~760ms |
  - max 的 2s 级尖峰四跑同型，出现在**换层加载/收尾**，与既有各轮一致（非本改动引入）。
- **偶发（如实记录，非回归）**：`currency` 第一次跑 `20260921-235421-233` **FAIL** —— 根因是
  **3 个客户端里有 2 个压根没连上**（主机 `peers=1`，另两端 `connections=0`；用例因此
  `timeout: every process prepared its clips` + 主机侧货币断言连带失败 + `currency-A.tsv` 缺失）。
  同候选**立即重跑即全绿**（上表）⇒ 判定为**启动期偶发**，不是本批改动引入（本轮改动只动心跳尾部与
  HUD，且客户端连不上发生在任何心跳交换之前）。**同类偶发今晚出现 2 次**（23:27 `vitals` 也是
  `connections=0`），值得后续单独排查 runner 的四开启动时序。
- **R1**：每跑都抓了四窗口随机点截图（`build/visual/visual-20260921-235447-604`、`visual-20260921-235626-*`、
  `visual-20260921-235855-*`、`visual-20260921-23*`），四画面同框同场景（受前台窗口遮挡的老问题仍在，判读以夹具帧为准）。

### F.188 台账整理（2026-09-22）：备份 → 去重 → 旧修订段落搬入 `附 G` → 抽出未完成清单

- **触发**：用户要求"先备份、再重新整理（里面可能有很多重复内容）"，随后要求"出一份新的未完成清单，格式按 `agent-execution-prompt-2026-09-19.md`"。
- **备份**（都在 `docs/` 下，只复制不删）：
  - `execution-todo-2026-09-19.pre-dedup-20260922-015423.md`（7443 行，去重前）
  - `execution-todo-2026-09-19.pre-reorg-*.md`（搬移旧修订段前）
- **去重**（依据"**同一 4 行及以上连续块在更早处出现过**"的判据，逐块删除**后出现的副本**）：
  - 第一轮删 **48 块 / 273 行**；第二轮把窗口收到"两行连续且每行 ≥50 字符"再删 **53 块 / 115 行**（表格行单独被抠会致表残缺，故要求整段 ≥3 行才动）；
  - 另有 4 条 P 条目（`P2-2`/`P2-5`/`P3-1`/`P5-3`）存在"碎片副本"，按"删重复条目头 + 删与正本逐字相同的行"合并，删 11 行；
  - **每一轮都做了安全性检查：被删行在保留部分必须仍有同内容行 ⇒ 丢失的唯一行 = 0**。
- **搬迁**：把**上一代计划书**的 12 个整段二级标题（`## 0. 先说三个…`/`## 1. 总览`/`## 4. 对三份既有文档的核实结论`/`## 1. 优先级总览`/`## 3. 玩家状态`/`## 5. 库存`/`## 7. 经济`/`## 9. 模式变体`/`## 11.5`/`## 13. 附：Co-op 速查表`/`## 4. 开放问题`/`## 2. P5-25②`）共 **1900 行**，
  "**只搬不删**"移到文件末尾新增的 `## 附 G：恢复残片（旧修订段落，**原文保留**）`；搬运后行多重集合校验通过（丢失 0 行）。
- **结果**：7443 → **7044 行**（去重后）→ **7084 行**（加附 G 的标题/说明后）。
- **新文件**：`docs/execution-todo-2026-09-21.md`（**本次抽出的未完成清单**，UTF-8 BOM + CRLF，255 行）：§0 使用说明（证据分级/DoD/安全前置/每跑必做/回填格式/遇到问题）· §1 总览（59 项 + 本批新增）·
  §2 **已完成对照表**（P0–P6/V + 本批新增）· §3 **未完成/待裁定**（`P5-15` ⚠️ / `P5-19` 🟡 / `P5-25②` 🟡 / `W-3` / `W-4` / `W-1` ⚠️；`W-2` 已由 `P5-26` 覆盖标记关闭）· §4 其它未收口 · §5 汇报格式 · §6 维护约定。
- **日期**：2026-09-22

## ★ 用户裁定（2026-09-20，选择题形式给出）—— 以下 5 条为准，据此解除阻塞


<!-- [恢复缺口 行约 5127–5128] 该行段未被任何一次读取/grep 覆盖 -->

| 1 | `Revision 64→65` 升版批次 | **A：现在升版、整批全做** | 六项一起做完：`V-1②`、`P5-25②`、`P5-6`、`P5-7~9`、`P5-11`、`P5-19` |
| 2 | `P5-21①` 门锁判定权 | **各端本地判定** | 与"host 权威"模型不同；`P5-21②d-2` 的断言按**各端本地判定**写，并如实记录可能的分歧 |
| 3 | `P5-12`/`P5-13` 架构路线 | **各端本地重建表现** | 不做 host 权威模拟、不造远端代理主体 |
| 4 | `P5-18` Past 4P 范围 | **先做可实现部分** | 四人同入 + Boss 血量按人数缩放 + 邪教徒 Past FFA + 全员解锁；**不做**新增 3 个紫色飞船 |
| 5 | 联机中途"保存退出"语义 | **退出即离开会话** | 与"断开重连（P5-29 会恢复）"区分开：**主动保存退出 = 离开会话**，主机应把该玩家从会话/名单移除；需改当前"保留该玩家"的默认行为 |

- **据此**：原 10 项"阻塞"全部解除；`⚠️ 联机中途保存退出语义` 由此表第 5 条定案。
- **实施顺序**：等 `docs/rev65-batch-prep-2026-09-20.md`（设计包）落地后按批派单；其余按第 2/3/4/5 条各自派单。
### ★ 用户裁定（第二批，2026-09-20 选择题形式）—— 与第一批合并生效


<!-- [恢复缺口 行约 5139–5140] 该行段未被任何一次读取/grep 覆盖 -->

| 6 | `P5-6` 属性同步**载荷口径** | **终值** | 20 项逐项一个 float 的最终值；不传修饰符分解 |
| 7 | 敌人 `alive` 集合收敛 | **采纳收敛** | 收敛到"已唤醒房间的敌人 ∪ 任一玩家视口半径内"（0x7B 视口矩形已在 `remotePlayers` 侧解出）；**属行为变更**，需在断言里写清"远处敌人的存活状态更新会变晚" |
| 8 | `P5-29` 重连后手动选了别的角色 | **强制回断线前角色**（维持现状） | 已实现并实测（F.146），**无需改码** |
| 9 | `-CaseSet` 增加 `implemented` 选择器（F.49） | **加** | 仅测试脚本改动 |
| 10 | **带钥匙门的语义** | **任一人解锁即对全队开启** | ⚠️ **此条优先于第一批第 2 条"各端本地判定"**（通用原则 vs 具体问题，以具体为准）：门锁需**新增一条门锁上行 + 广播**，走既有环境事务框架；`P5-21①` 据此定案 |
| 11 | `Revision 64→65` 升版流程 | **一次升版、分三次提交** | 与第一批第 1 条（整批全做）配套 |

- **判定优先级说明**：第一批第 2 条回答的是"一般判定权"（各端本地），本批第 10 条回答的是"**门锁这一具体问题**"（全队开启）。二者冲突处以**具体问题为准** ⇒ `P5-21①` = "任一人解锁即全队开启"，且这**需要新消息**（因此它也落进升版批次）。

### F.153 `P5-28` 终版验证（含对照组）—— 场景 flag 化，对照组证明正常路径无噪音


<!-- [恢复缺口 行约 5152–5153] 该行段未被任何一次读取/grep 覆盖 -->

- **对照组** `runId=20260920-200300-240`（同一场景、**不带** `-etgm-life-pause`）：四端 `361/352/352/350`，0 失败，`FOUR-PLAYER-PASS`；product `118 checks / 0 fail`；
  **四端日志 `PAUSE-MENU/P5-28 lines=0`、`REVIVE-PENDING=0`、`Player REVIVED slot==1`** ⇒ 暂停相位确实由 flag 门控，且**正常救援路径零 pending/重试噪音** ✔✔
- **原生链路（完整）**：输入源 `decompiled/GameManager.cs:2694`（`braveInput.ActiveActions.PauseAction.WasPressed`，位于 `InvariantUpdate(:2671)`，由 `GameManager.Update()` 以 `Time.unscaledDeltaTime` 调用 `:1031-1034`）
  → `Pause()` `:2238` → `GameUIRoot.ShowPauseMenu()` `:2724-2740` + `StartCoroutine(PixelateCR())`；**关闭**由第二次单帧按键经原生 `Unpause` 完成 ✔
- **注入手法**：Harmony prefix 挂在 `OneAxisInputControl.WasPressed` getter 上、**只武装一帧**（与 `tests/FourPlayerMineCartScenario.cs:87-105`、`FourPlayerProgressionScenario.cs:86-105` 同一惯用法）；**全程不调用 `Pause()`/不改 `panelOpen`** ✔
- 产品侧原文：`Player REVIVED slot=1 death=1 phase=ReviveCommitted->Recovering cameraFeedback=1` ✔

### F.154 全回归 sweep 收口：R1 地牢（T10-01 陷阱/可交互物）四端干净通过 + 一次「写入冻结」协调

<!-- [恢复缺口 行约 5162] 该行段未被任何一次读取/grep 覆盖 -->


- **实验组** `runId=20260920-200022-360`（`-Scenario lifecycle -ExtraArgs '-etgm-life-pause 1'`）：四端 `369/368/360/358`，0 失败，`FOUR-PLAYER-PASS`；product `129 checks / 0 fail`；
  `p95 12.41/14.34/13.84/13.56 ms` ✔（`max` 升至 ~100–155ms 系该轮每端额外截图帧所致，与产品无关——同断言的早一轮 max 仅 79.6–91.7ms）

<!-- [恢复缺口 行约 5166–5171] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 5173] 该行段未被任何一次读取/grep 覆盖 -->


- **R1 回归（**最后**一个未跑的 R1 场景）**：`runId=r1-20260920-202522-628`，用例集 `-CaseSet T10-01`（陷阱/可交互物），判定 **`R1_RESULT infra=PASS product=PASS protected=True`**，四端 **A 23 / B 20 / C 19 / D 19 checks、failures 全 0**，`FOUR-PLAYER-PASS`、`exit 0`。
  - 磁盘复核（我读的 `build/four-player/r1-20260920-202522-628/result.json`）：`infraResult=PASS productResult=PASS protectedInputsUnchanged=true automaticRetries=0`，窗口 `20:25:23 → 20:26:56`，四端 `productChecks/Failures` = `23/0`、`20/0`、`19/0`、`19/0` —— 与口头转述逐项一致。

<!-- [恢复缺口 行约 5177–5178] 该行段未被任何一次读取/grep 覆盖 -->

 - 磁盘复核（我读的 `build/four-player/r1-20260920-202522-628/result.json`）：`infraResult=PASS productResult=PASS protectedInputsUnchanged=true automaticRetries=0`，窗口 `20:25:23 → 20:26:56`，四端 `productChecks/Failures` = `23/0`、`20/0`、`19/0`、`19/0` —— 与口头转述逐项一致。

<!-- [恢复缺口 行约 5180–5183] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 5185–5186] 该行段未被任何一次读取/grep 覆盖 -->


### F.155 全回归 6 场景收口（本批最强的一份验证证据）—— 6/6 全绿，两处首跑失败判为环境性 flake
| 4 | `progression`（重跑） | `20260920-201547-274` | 10/9/9/9 | 0 | 12.34/12.28/14.06/14.03 | 15 条 VERIFIED（bullet-part / tailor 捷径表与 host 放行 / 到达厅维护牌 `detect=1 take=1 takeOk=1` / blacksmith 4 条需求 + B 交付自己捡的那件 / save-button 四端各自存档与各机独立解锁 / 原生 Continue 恢复 A=10,B=20,C=30,D=40）；**四端 `player.log` 均有 `LoadNextLevel passed through: native return to the Breach (IsReturningToBreach).`** ⇒ **规格 B「回 Breac...
- **总判**：**6/6 场景全绿**，无任何与今日 6 处改动相关的退化。两处首跑失败（`cart`、`progression`）经诊断是**主机端 A 卡死**的环境性 flake（`process-monitor` 显示 A **7/7 采样 `Responding=False`**、B/C/D 全 `True`，卡死早于截图步骤 15–16s）⇒ **同候选、零改动重跑即绿** ✔
  - 首跑目录（我按 `process-monitor.csv` 定位）：`cart` = `build/four-player/20260920-201025-460`、`progression` = `build/four-player/20260920-201333-280` —— 两处 A 端均为 `False`×7，B/C/D 全 `True`，与诊断一致。

- **两轮 `agree/diverge` 差 1 的**行级定位**（我做的，非口径推断）**：两次跑各自的 `cross-end-observations.tsv` 都是 **40 行、行集完全相同**（`case`+`kind` 逐行对齐），verdict 只在 **1 行**上不同 —— **`kind=hanging-state`**（吊灯下落状态）：20:25 轮 `DIVERGE`，19:35 基线 `AGREE`。

<!-- [恢复缺口 行约 5194–5195] 该行段未被任何一次读取/grep 覆盖 -->

  - **不影响两轮判定**：`CROSS-END-TABLE` 是观测/归档表、不参与 PASS/FAIL（同轮 15 行 diverge 而 `product=PASS`、`failures=0`）；但 `hanging-state` 的 **NaN 读数值得单独跟进**（是夹具读到的 NaN 还是产品值，本表不足以判定 ⇒ 此处不作为产品缺陷记录）。

<!-- [恢复缺口 行约 5197–5200] 该行段未被任何一次读取/grep 覆盖 -->

### F.156 部署轮结果与本批「不可上线」判定 —— 接线/版本/配置/离线门全部成立，唯一拦路项 = twins 幽灵武器修复未生效

<!-- [恢复缺口 行约 5202–5204] 该行段未被任何一次读取/grep 覆盖 -->

  - **`R4BinaryProbe` 直读元数据**：`protocol=64`、**`recovery=6`**、四份契约样例 `opsAccepted/requestAccepted/chunkAccepted/appliedAccepted=True` ⇒ **「零升版（`Revision` 仍 64）+ `RecoveryFormat` 5→6」的硬证据**，不再依赖 profile 的硬编码。

<!-- [恢复缺口 行约 5206–5211] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 5213] 该行段未被任何一次读取/grep 覆盖 -->


- **一、构建/部署与版本号（成）**
  - 新产物：**2,360,832 B**、mtime `2026-09-20 21:01`、**md5 `f573cca30710d90cbcae61b83474e523`**、sha256 `bc842cccf8e77c0284a842c94439a491a1b1244beccd3a6b4bfe98b6ac350871`；`cmp` 证明 `build/` 与 `BepInEx/plugins/` **逐字节相同**；plugins 目录内**仅有正式 DLL**（无残留 fixture DLL）。

<!-- [恢复缺口 行约 5217–5218] 该行段未被任何一次读取/grep 覆盖 -->

### F.157 部署轮 3 + `twins` 第二轮修复读数 —— **召唤路径 / 非验收**；红点收缩到「渲染集比对」一处

<!-- [恢复缺口 行约 5220–5229] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 5231] 该行段未被任何一次读取/grep 覆盖 -->


- **产物与探针（本轮唯一权威事实源）**：`md5 18DA06EA8788664C6BFB8636EE554258`、`sha256 F5505442733193FA394CFA984AE6781FD2E45C8D96A27D92A24F07A2C7C91B07`、mtime `2026-09-20 21:43:21`、`size 2,362,880`、`build == deployed same_hash=true`。
  - 我复核：`build/EtgMultiplayerMod.dll` 的 md5 / sha256 / 大小 / mtime 四项逐项相同，且与 `BepInEx/plugins/EtgMultiplayerMod.dll` **`cmp` 逐字节相同**（同 md5）。
- **4、产品侧独立缺口（单列，勿混进上面的视觉红点）**：客户端副本的 `/BulletBroHand(Clone)` **缺 `BraveOutlineSprite` 子节点**（主机每具都有）⇒ `TWINS-VISUAL-GAP` direction-3，每客户端 2 行；成因是 `PlayerHandController.Start` 在副本上从不运行。
- **5、判定句**：`shippable=false`，依据 = `twins` 档仍红；但红点已从「结构 + 行为」收缩到「**渲染集比对**」一处，且**待真实 boss 房档重取结论**。
- **日期**：2026-09-20

### F.158 用户报缺陷定位：队友看不到 BSG 弹幕 —— 捕获期「沉默门」整类补计数 + 蓄力描述顺序/取帧修正 + BSG 纳入 shots 探针

<!-- [恢复缺口 行约 5240–5249] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 5251] 该行段未被任何一次读取/grep 覆盖 -->


- **用户报**：队友看不到 **BSG** 的弹幕，且「应该还有好多别的武器弹幕队友可能也是看不到的」。
- **BSG 机制（已核实：wiki + 本仓库自产 dump）**：`build/four-player/r1-*/A/weapon-db.tsv:22` = `21 BSG Charged 1 1 5`（**1 模块 / 1 常弹 / 5 个蓄力级**；`decompiled/` 里**没有任何 BSG/BigShooty 类**，纯数据驱动 prefab）。发射路径（原文行号）：

<!-- [恢复缺口 行约 5255–5260] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 5262–5266] 该行段未被任何一次读取/grep 覆盖 -->

### F.159 `F.158` 第 7 轮实测（`20260920-230650-294`）读数的解释：**描述没取错版本**，产品侧只剩「一帧弹丸」一处，已修

<!-- [恢复缺口 行约 5268–5271] 该行段未被任何一次读取/grep 覆盖 -->

  - `A/charged-0..3.tsv`（本人 F.158 新档）：四端 `gun=21 kind=2 variant=4 sprite=343 lit=441`。
- **结论 1（描述正确）**：`frameKind=2 frameVariant=4` ⇒ 捕获到的描述就是**满蓄力级**（F.158 的 kind 取序修复生效）；`unexpected-variant` 不是产品取错版本。


<!-- [恢复缺口 行约 5275–5277] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 5279] 该行段未被任何一次读取/grep 覆盖 -->


- **读数（本仓库产物、逐列核对）**：
  - `A/shot-class-2-shooter.tsv`：`charge:BSG gun=21 carrier=sprite captured=1 frameKind=2 frameVariant=4 frames=1`；`B/shot-class-2-shooter.tsv`：`charge:charge-shot gun=328 captured=1 frameKind=2 frames=1`；对照 `A/shot-class-3-shooter.tsv`：`secondary:missile frames=45`。

<!-- [恢复缺口 行约 5283–5284] 该行段未被任何一次读取/grep 覆盖 -->

### F.160 真实 boss 房档验收 + 双子手描边根因 + 毒液不同步修复（本轮**仍未收口**：`shots` 档修复后待重跑）

<!-- [恢复缺口 行约 5286] 该行段未被任何一次读取/grep 覆盖 -->

- **〇、取号说明（先核实现有最大号）**：本条原拟作 `F.158`，落笔前核实全文最大 F 号已是 **159** —— 同一轮的**蓄力弹链已被另一路写入 `F.158`/`F.159`** ⇒ 本条取 **`F.160`**，并与那两条**分工不重复**：蓄力弹的**实现细节**在 `F.158`/`F.159`，本条只记其**最终读数与结论**（见第三节）。

<!-- [恢复缺口 行约 5288–5294] 该行段未被任何一次读取/grep 覆盖 -->

- **二、双子「手描边零效果」真根因（第 2 轮）**
  - 上版判据用的是**返回数组长度**，而 `SpriteOutlineManager.GetOutlineSprites` **永不返回空数组**（无描边时返回 `new T[4]` 全 null，`decompiled/SpriteOutlineManager.cs:104-124`）⇒ 判据恒假、`AddOutlineToSprite` 一次未执行、异常被 try/catch 吞掉。

<!-- [恢复缺口 行约 5297] 该行段未被任何一次读取/grep 覆盖 -->

  - 证据：① **出货 DLL 的 IL 机械复核**（`GetILAsByteArray`：`find=1 / newarr=1 / ldc.i4.4=1 → never empty`）；② 运行侧主机两姿有该节点、非主机两姿无且无异常；③ 每跑 `inputs/src/` 快照可逐跑对照（`20260920-230951-033` 快照里 `outlines.Length == 0` 存在=1、`HasOutline`=0；当前源码 md5 `ea29b02b`、`HasOutline`×3）。
- **〇、取号说明（先核实现有最大号）**：本条原拟作 `F.158`，落笔前核实全文最大 F 号已是 **159** —— 同一轮的**蓄力弹链已被另一路写入 `F.158`/`F.159`** ⇒ 本条取 **`F.160`**，并与那两条**分工不重复**：蓄力弹的**实现细节**在 `F.158`/`F.159`，本条只记其**最终读数与结论**（见第三节）。
- **一、真实 boss 房档（用户要求：两个 boss 必须到各自真实 boss 房测，不许直接召唤）**
  - 用户报告「队友看不到 BSG 弹幕」；wiki 口径：BSG = **蓄力单发大型穿刺弹**、撞墙弹一次、最大距离后**全房间 70×2**、**不分裂**。
  - 根因链（`BsgDiag2`）：蓄力弹**确实经过 `0x77` 捕获钩子**（`Gun.cs:3965-3981/4131/3115/3167/4289-4345`、`ProjectileModule.cs:436-446`、`Gun.cs:4342/4458-4470`、`:4573/:4660/:4619`）；旧缺陷是**三道静默门**（guard 混用、`DescribeGunShot` 取序、`ProjectileMatches` 读 prefab 恒 null 的 `sprite`、接收端裸 `continue`）。

<!-- [恢复缺口 行约 5303–5321] 该行段未被任何一次读取/grep 覆盖 -->


### F.161 第 14–15 轮收口（2026-09-21）：3 档转绿 + 用户两条 bug 实证消除 + 7 个离线门全绿；4 处红在案

- **取号说明**：落笔前 grep 全文，最大号已是 **F.160**（F.151/F.152 各有一处重号，属历史轮次并行写入，本条第 3 次说明此现象，不回改旧号）。
- **素材来源**：第 15 轮验证者 `DeployAndVerifyRound3` 的完整回报（§0 冻结与构建、§1 前置门 T06-01、§2 gorgun-arena、§3 twins、§4 twins-arena、§5 cart、§6 environment、§7 shots、§8 altboss、§9 框架 R1/R3、§10 离线门、§11 仍无法验、§12 flake 与重跑纪律、§13 回填材料 + 终判）。

- **构建/冻结**：第 15 轮开工三采全等 —— `src` 摘要 `8f742c0fb2118fcf`（最后写盘 01:51:12 `EtgMultiplayerProjectiles.cs`）、`tests` 摘要 `02af8735ceb00f68`（最后写盘 02:58:34 `FourPlayerMineCartScenario.cs`）；`build_and_run.ps1 -DeployOnly` ⇒ `BUILD-OK DEPLOYED-NOT-STARTED`（只编插件）；产物 md5 `2cbf13cc35bf052ffc9d75294bd9900e`、sha256 `a1e83a5f0fd4bcfe798ac68fd530b31d1e8b9da466e50f61ad5b3bd348c27289`；`R4BinaryProbe` ⇒ `protocol=64 recovery=6 opsAccepted=True requestAccepted=True`；候选 `build/candidates/r8-a1e83a5f0fd4-p64-d6337e.json`（inputs=264），**所有跑都带 `-CandidateProfile`**。

- **顺带修掉一个 build 工具真缺陷**：`build/make_candidate.ps1` 原来**硬编码 `recovery = 5`**，与产物实际 `recovery=6` 不符（会让 profile 错描述产物）⇒ 已改为从 `src/EtgMultiplayerRecoveryState.cs` 的 `RecoveryFormat` 解析（与 `_r8_make_profile.py` 同口径）；属 build/ 工具，未碰 src/tests。

- **✅ 转绿（第 14 轮那四类「夹具 oracle / 漏测量」红全部消失）**
  - `twins` 召唤 `runId=20260921-030728-137`：四端 **0 失败**（A 23/23、B/C/D 20/20）；`TWINS-CONTACT-STRUCTURE clients=0/0 damage=0`（**结构面只判非主机列**）；4 条 `TWINS-CONTACT-STRUCTURE-HOST-PAIRING … subscribers=3/1 … verdict=steady-contract`（**主机侧原生合法 0 不再误报 INVALID**，根因 `decompiled/AIActor.cs:2128-2131` + `decompiled/BulletBroRepositionBehavior.cs:89-91`）；窗口门改「时长+样本」已生效（`TWINS-FRAMES … sampledMs=20375`）。
  - `twins-arena` `runId=20260921-030818-752`：四端 **0 失败**（A 39/39、B/C/D 36/36）；`ARENA-PROOF ×4`（roomMatch=1 placedGuidCount=2 bossActors=2 bossIsBoss=2 intro=1 card=1 bar=1 boardings=1 inRoom=1）+ `BOSSCASE-PLATEAU-PASS ×3`。
  - `cart` `runId=20260921-031034-913`：A 99/99、B 93/93、C/D 89/89 **全 0 失败**；3 条 `VERIFIED cart`（一车一身份 key=998685691、三人满油门不动、让座给最早乘员）。
  - **7 个离线门（部署后重跑）**：SHOTS-GATE **46/0**、BOSSCASE-GATES **50/0**（含 twins-host-pairing 新例）、R4_CONTRACT_FAILURES **0 / cases=49**、opcode **declared=136 values=117 reachable=117 unreachable=0**、aliveset **25/25**、trap **10/0**、env-vis **16/0**。

- **✅ 用户报的两条 bug 有新实证**
  - **冰面/水地面四端不一致**：`gorgun-arena` `runId=20260921-030432-124` 的 `[room-pres]` 行 **`caustic=0.500,0.500,0.500` 与 `quad=FG_Reflection` 四端逐字相等**，`refl=1 helper=1 boss=1 fail=0` 一致（`src=host/client` 按端不同，属允许）。
  - **毒液第 4 轮计数**（同 `gorgun-arena`）：四端 `:obd0 :glp0 :erm0 :sk0/0 :gmm0 :gko0 :gdu0`，digest `cells=0/00000000[raw… m1 MeduziPoisonGoop=…]`；`skip(:sk)=dup+exp+gl+gmm+gko=0` **自洽 ✅**（`:glp>0` 那条因本跑无突发不适用）。

- **R1/R3 框架（硬要求）**：随机时刻四窗口截图目录 `build/visual/visual-20260921-030514-696`（前缀 `r15`，含每端裁剪与 `*-desktop.png` 全景）；**先判读全景 ⇒ 四窗口 2×2 完整可见、无前台遮挡**；加载画面帧四端**同一张图/同一文字/同一布局**，Gorgun 激战帧**四端 HUD 齐、boss 血条同名（蛇发女怪）、同一房间同型红弹幕**。帧时：**无任何端 `p95>50ms`**（非主机 ~16–35ms vs 主机 ~8–12ms，已知形态）；`max` 两处**非裁判读数**在案（gorgun-arena B `maxMs=55174.36`（55s 单帧）、twins/cart/environment 三端 1.7–2.1s 长帧，均与载入/场景切换同址，未触发 p95 门）。**本轮零重跑**（未为求绿重跑任何档）。
  - 逐档 p95/max（第 15 轮 §9 原文）：`gorgun-arena` A p95=11.91 max=89.71｜B p95=21.9 **max=55174.36**｜C p95=18.58 max=108.59｜D p95=11.65 max=76.46；`twins` A 32.94/1660.66｜B 34.6/1816.85｜C 21.19/1862.93｜D 12.57/2086.42；`twins-arena` A 10.73/242.84｜B 18.72/148.13｜C 18.31/96.47｜D 8.74/63.23；`cart` A 33.57/1910.54｜B 34.59/1748.06｜C 30.44/1889.13｜D 13.38/2023.81；`environment` A 32.32/1489.21｜B 33.2/1818.22｜C 18.71/1855.44｜D 7.78/62.02；`shots` A 12.2/120.95｜B 33.83/1854.58｜C 19.5/1887.9｜D 10.78/111.44；`altboss` A 20/805.1｜B 33.14/1804.89｜C 19.54/1810.83｜D 10.77/2046.49。每跑另有 `<runDir>\stutter-summary.csv`。

- **❌ 在案红（已派第 16 轮）**
  1. `environment` `runId=20260921-031124-716`：四端各 1 条 `FAIL every process resolves the requested breakable` + 具名门 `ENVIRONMENT-TSV-MISSING A wrote no environment.tsv`（A `lastResult=PASS break target published | FAIL … | EXIT_REQUESTED`）⇒ 上轮把 `Break()` 排到四端解析 barrier 之后**未解决**。
  2. `shots` `runId=20260921-031321-223`：**6 门**（`charge:charge-shot`/`charge:railgun RED(dim-replica) shared=1 moving=1`、`secondary:in-flight`×3/`secondary:on-death`×2 `RED(stale-replica)`、`summon:bee RED(offscreen-window)`、`stage 4 slot 3: A wrote 0 receiver rows`）；**新口径已生效**（Super Soaker 转 GREEN，`charge-shot` 不再被洗成「相机没看见」而报 `presented=0` 类产品红）。
  3. `gorgun-arena` `runId=20260921-030432-124`：`GATE :: A did not write bosscase-frames.tsv` + `FAIL gorgun-arena: every end must stay alive on health refills alone, with armour pinned to 0 (alive 0/1 …)` + `gorgun-dead` barrier 未达成（`connections=1/2`）。
  4. `altboss` `runId=20260921-031447-865`：新门 `BOSS-DPSCAP-NOT-RUN A did not write boss-dpscap.tsv`；B 端 `ALT-BOSS-STUTTER-SESSION-LOST role=B died=0 peers=0 remotes=0`（**新记账口径正确生效 ✅**）；帧时表 4 行 + 汇总（`worstP95Ms=18.633`）。
  5. 前置门 `T06-01` `runId=r1-20260921-030100-850`（**独占跑**）：A/C/D `infra=PASS product=PASS`（85/85、87/87、86/86），**B `infra=PASS product=FAIL`（84 checks / 2）**：`PRODUCT-FAIL the poison victim really died and left a corpse on B ([status=1 corpse=0 corpseTint=none goopCells=32])` 与 `… the poison-death's corpse carries the same death tint on every end on B (mine=[status=1 corpse=0 corpseTint=none goopCells=32] host=[status=1 corpse=1 corpseTint=0.00,1.00,0.40,1.00 goopCells=418] delta=-1.00)` ⇒ **中毒死亡「墓碑 + 染色」在 B 端未到位**（第 13 轮同类红在 C 端、已修；本轮换到 B ⇒ 漏端路径仍在）。另存 `R1-ENV-VIS-FAIL`（`ENV-VIS-CROSS-END-FAIL kinds=cart,turret,trap`、`ENV-VIS-NOT-RUN`）与 `PHASE-DEGRADED gunbermuncher/simpleturret`。

- **回填映射（第 15 轮报告 §13，供各旧号对照；不回改旧号）**：`F.156`/twins 系列 ↔ `twins 20260921-030728-137` + `twins-arena 20260921-030818-752`（旧产物 `build/four-player/20260921-015931-657` 作前后对照）；`F.13`/`F.14`（中毒死亡墓碑与死亡染色）↔ `r1-20260921-030100-850` 的 B 端两条 `PRODUCT-FAIL`（**未收口**）；`F.52`/`F.55`/`F.61`（环境陷阱/矿车外观与 `[env-vis]`）↔ `cart 20260921-031034-913` 全绿（陷阱关系式实跑未验）；`F.122`/`F.125`（D27 矿车）↔ 同 cart 档（A 99/99、B 93/93、C/D 89/89 failures=0）；`F.5`/goop 第 4 轮 ↔ `gorgun-arena 20260921-030432-124`；altboss/DPS cap ↔ `altboss 20260921-031447-865`；environment ↔ `20260921-031124-716`。

- **仍无法验（在案原因）**：goop `:glp>0`（本跑无突发，夹具未制造 burst）、goop id 跨度行 `… settle markers for ids <a>..<b> …`（无 settle-marker/回放场景，全部实跑 0 命中）、`applied ≥ 0.9×stamp` / `bparts ≤400` / `supersedes≈0` / `baseline verified`（未跑到 baseline/journal 重放路径）、陷阱弹丸 1+3 重放关系式（无 `[env-vis trap]` 行）、毒液第二段（B 端未活到 boss 死）、矿车有人/双子剪影**定向截图**（本轮只开一次截图专跑，给了 gorgun-arena）。

- **终判（第 15 轮原文）**：**不可上线**。7 个实跑档 + 前置门 T06-01：绿 = twins、twins-arena、cart、7 个离线门；红 = T06-01(B)、gorgun-arena、environment、shots、altboss。

- **遗留**：第 16 轮修 1–5；`F.13/F.14`（中毒死亡：墓碑与死亡染色）**未收口**，runId 与两条原文在案。

### F.162 第 16 轮修复落盘（待第 16 轮实跑验证）

> 以下为各 agent 自报片段原文（F 号留空处由本条统一为 F.162），实跑验证见下一轮。

- **本节范围**：第 16 轮**已落盘、尚未实跑**的修复（内容取各 agent 自报片段 + 第 15 轮验证报告 + Main 第 16 轮指令）。**不许把本节的"已修"读成"已验"**：所有判据都要下一轮实跑读数才能收口。
- **本轮落盘清单（要进这次 build）**：
  1. `src/EtgMultiplayerGoopBaseline.cs`（`GoopDesyncDiag`）：作废被新 cut 取代的 outbox 包（`DropSupersededBaselineOutbox` `:538-561`、reserve 路径 `:228` 在 `TryBeginBulkTransfer` 前、fresh 路径 `:257`、`HandleGoopChunk` `:686-693` 的 stale 正名）——**用户报的"毒液四端绿色覆盖不一致"的根因**。
  2. `src/EtgMultiplayerSession.cs` / `EtgMultiplayerIdentity.cs` / `EtgMultiplayerMod.cs` / `EtgMultiplayerUdpTransport.cs`（`RecoveryTransactional`）：**只加诊断**（`LINK tag=… peer=… slot=… rxMs= txMs= dec= self=` 每 5s/每连接一行等四个键），行为不变。
  3. `tests/` 一大批口径修正（shots 六门分类、environment 3f+只收活体 + `ENV-RESOLVE`、altboss dpscap 判范围缺口、twins 结构门只看非主机列 + `(total/actor)` 成对、cart 等收敛、`run_four_player.ps1` 的 twins 前置门）。
- **关键事实补记（写手按素材摘录，逐字不改写；详细原文见下方三份片段）**
  - **毒液根因**：`SendGoopBaseline` 只 **enqueue** 不作废（fresh 路径 `src/EtgMultiplayerGoopBaseline.cs:393-395`、reserve 路径 `:240-241`）；`goopBaselineOutboxDropped`（`:61` 声明）**全仓无一处 `++`**（设计好、缺实现）；接收端 `HandleGoopChunk`（`:675`）先跑 `ValidateChunk`（`:687`）⇒ 旧 id 分片被 `GoopWireError.StaleBaseline`(`src/EtgMultiplayerGoopWire.cs:737-741`) 拒绝并计入 `sh`，**专门为它准备的 `staleDrops`（`:703-711` 一带）永远走不到** ⇒ `:st0`、三端 `sh571` 同值。四处改动见片段表格（`:538-561` 新方法 `:543`、`:228` reserve、`:257` fresh、`:686-693` 前置 stale）。
  - **第 16 轮判据（毒液）**：三端 `sh` 从 **571** 量级掉到 **≈0**；`:st` 由 0 变成可解释的非 0；每端 `bwhole` **== 主机该 cut 的块数**（本跑应为 33 量级）且 `bmiss==0`；主机 `od`（outbox defer）与 `lo` 峰值（32.7 MB）显著下降；四端 `ex` 差异收窄。
  - **会话丢失＝产品级 + 新增 `LINK` 诊断键**：altboss `20260921-031447-865` 的 B 端在 boss 死前已掉线且一直未重连（`peers=0 remotes=0 ghosts=0`）⇒ 之后 `died=0` 是**无效测量**（新门 `ALT-BOSS-STUTTER-SESSION-LOST` 正确生效）。判**产品级**（非夹具、非机器级；证据：`Connection expired` + `Connection retry`、主机侧 `peers=3` 仍认为 s1 在、B 帧表无秒级停顿）。为此新增 `LINK tag= link= peers= peer= slot= rxMs= txMs= dec= self=`（每 5s 一行 / 每连接一列）诊断键，下一轮直接 grep 即可分辨是"主机→该 peer 的发送停了"还是"客户端把续期条件判错了"。**⚠️ 该诊断是 03:29-03:30 落的，当前部署（DLL mtime 03:00:33）不含它，需下一次重建部署才生效。**
  - **environment 两处根因（夹具 **2 单位** vs 产品 **3f**）**：(a) **缺表**＝夹具的 `WriteState("environment")` 排在 `if (failed) yield break;` **之后**（一红就不写表，四端都没有 `environment.tsv`）⇒ 已把 `WriteState` 提到判红**之前**；(b) **A 端 `every process resolves the requested breakable` FAIL**＝夹具用 **2 单位**半径且**不筛活体**，而产品自己的回退规则是 **3f + 只收活体**（`src/EtgMultiplayerEnvironment.cs:1963-1980`，产品注释原文承认锅会漂：`Destabilized pots drift with local debris physics`）⇒ 已按产品口径对齐（3f + `enabled && !IsBroken`）并加 `ENV-RESOLVE … target/candidates/found/nearestUnits` 读数行 + 失败消息带数字。
  - **altboss dpscap＝判范围缺口**：新门 `BOSS-DPSCAP-NOT-RUN` 的真因有两条 —— ①该档写的是 `altboss-multipliers.tsv` 而门读 `boss-dpscap.tsv`；②altboss 的 Boss 是夹具 `AIActor.Spawn` **手造体**、不带原生 boss 标记 ⇒ 原生 3 秒滑动 DPS 累加器不起 ⇒ `m_bossDpsCap` 恒为初值 `-1`（**主机也是**）⇒ 正确口径＝**altboss 声明为范围缺口**（夹具只记 `ALT-BOSS-MULT-SCOPE-GAP`，runner 只记 `ALT-BOSS-MULT*` 记账行），×2 判据与 `BOSS-DPSCAP-NOT-RUN` 留在种子真 Boss 的 `boss` 档。
  - **shots 六门分类（3 条判据口径 / 1 条产品红 / 1 条门禁口径）**：口径①采样框坍成 `target@70x1`、`lit/changed=0` ⇒ 测量发生在弹已离开本端视野之后 ⇒ 具名黄（`pixelSource=none@0x0-left-view`，走既有 `SHOTS-STRUCT-ONLY` 记账）；口径②复现体只被画 18~37 ms（`samples=2..4`）⇒ `stale-replica && observedMs<250` 具名黄 + 记账，`observedMs>=250` 仍不动照旧红；口径③规则里 `presented` 必须**先于** `onScreen`（sprite ⇒ `no-replica`、mesh ⇒ `no-mesh-geometry`）。**1 条产品红**：`summon:bee` 三端 `presented=0 samples=0`（本端从没拿到复现体）而发射端 `frames=5 captured=1 target=BeeProjectile` ⇒ 改判 `RED(no-replica)`（**蜂巢弹幕队友看不到**）。**1 条门禁口径**：`stage 4 slot 3` 是 `summon:foreign-owner`（`fire=scan expect=reported`），契约是"scan 条目只有持有它的 slot 写行" ⇒ 门不再要求观察端行，并加反向契约（有人写了就具名红）。自检 `tests/test_shots_class_gate.ps1` **53 例全绿**。

#### 毒液基线 outbox

##### F.162 地面毒（goop）四端绿色覆盖不一致：根因定位 + 主机侧 supersede 修复（待第 16 轮跑判据）

> 本段由 `GoopDesyncDiag` 写给台账恢复期（**F 号留空**，由写手按实际最大号接续）。
> 用户 2026-09-20 报：「**地面毒，主机和非主机似乎不同步**」+ 四端截图（Gorgun 场地，四窗口绿色覆盖明显不同、一端几乎无绿）。
> 本轮**未 build / 未 deploy / 未跑 runner**（验收轮在跑）；只改 `src/`，离线 `csc` 自检。

###### 一、逐端读数原文（取证跑：`build/four-player/20260920-232828-615`，gorgun-arena 档）

四端 `[diag]` 行里的 `g=gp=…, na=…, gb=…` 段（逐字，长行已按 170 字符折行，内容未改）：

- **A（主机）**：`gp=956:req48:ops0/0:skip0:dup0:exp444:unk0:inv0:def2/0:mm0:of0:bl0:dr45:uc27:fbt18:brs0:gap0:rr0:ru0:rg0:rd0:tu0, na=ok:32/32:rd77015:wr0:wf0:ms0.0:eff0:blk0:ex0:ig0/0, gb=17:req17:cells77015:ch501:pt2468/0:rc0:ah0:mc0:hs0:ds0:pcm0:pir0:dup0:pd0:bd0:lo29747/3278f31:rb4194304:uw0/0/0/0:iv0/0:rd0->0:sm0/0/0/0:fl0:env0:hwp0:irb0/0:irs-:kc0:fin0/0:fins-:ep0/0/0:wr0:fr0/0/0:st0:sh0:in0:ic0:ap0:rp0:rsv4:ri0:va0:qc0:bp0:at0:od1743:vr0:hr0:ms0.0:bmount0:bwhole0:bmiss0:bsamplenone:bstale0:brej0:bparts0`
- **B（非主机）**：`gp=0:req0:ops432/432:skip0:dup5:exp0:unk0:inv0:def0/47:mm0:of0:bl0:dr0:uc0:fbt0:brs7:gap524:rr14:ru0:rg0:rd12:tu0, na=ok:32/32:rd0:wr0:wf0:ms76.0:eff0:blk65545:ex27360:ig0/0, gb=0:req0:cells0:ch0:pt0/1866:rc429:ah0:mc0:hs2433:ds2433:pcm0:pir0:dup0:pd0:bd0:lo144408/20912f43:rb4194304:uw0/0/0/0:iv0/0:rd2433->2433:sm0/0/0/0:fl0:env2433:hwp2433:irb4580880/0:irsroom=917514 cells=2686 written=64 mgr=-192094 active=True def=MeduziPoisonGoop:kc5345:fin5345/0:finsmgr=-192094 kept=2523 resident=2523:ep0/0/0:wr0:fr0/0/0:st0:sh571:in349:ic65545:ap8:rp8:rsv0:ri4:va-8:qc0:bp4:at0:od0:vr0:hr0:ms76.4:bmount23:bwhole23:bmiss0:bsamplenone:bstale0:brej571:bparts1866`
- **C（非主机）**：`…:hs2434:ds2434:…:rd2434->2434:…:sh571:in349:ic65545:ap8:rp8:rsv0:ri4:va-8:qc0:bp4:at0:od0:vr0:hr0:ms86.0:bmount24:bwhole23:bmiss5:bsample4035271445632253958#1/6:bstale0:brej571:bparts1867`（`gp`/`na` 段与 B 同：`brs7:gap524:rr14:rd12`、`blk65545:ex31811`）
- **D（非主机）**：`…:hs2430:ds2430:…:rd2430->2430:…:sh571:in349:ic65545:ap8:rp8:rsv0:ri4:va-8:qc0:bp4:at0:od0:vr0:hr0:ms73.5:bmount23:bwhole22:bmiss3:bsample4035271445632253957#4/7:bstale0:brej571:bparts1863`（`na` 段 `blk65545:ex25187`）

主机日志（`Goop baseline N queued`，共 17 条，节选首末）：
`Goop baseline 1 queued: 2715 cells in 22 chunks, 1100 encoded bytes, aggregate=D2A6B58B, 27.2ms to snapshot` … `Goop baseline 12 queued: 5290 cells in 33 chunks, 460 encoded bytes, aggregate=A50A2E84, 28.9ms to snapshot`（1→12 号：22/22/22/24/24/24/29/29/33/33/33/33 块）。

三端日志各有 17 组 `Goop baseline N announced: <K> chunks` + `Goop baseline N verified: <K> chunks, <C> cells queued for install`（**每一个 cut 都被装齐并校验**，1→12 号与主机同块数）。

**逐端差异（本跑结论）**：`sh571`/`brej571` **三端完全相同**；`hs` 2433/2434/2430、`pt` 1866/1867/1863；`bwhole` 23/23/22、`bmiss` 0/5/3、`bparts` 1866/1867/1863；`ex`（安装时被清掉的 extras）27360/31811/25187。⇒ **四端的落地集合不同**，与用户截图"绿色覆盖明显不同"一致。

###### 二、根因（哪条路径不同步）——**不是"运行期新产生的 goop 没被同步"**（首要假设被推翻）

1) **运行期生成路径已覆盖**：`src/EtgMultiplayerGoop.cs:356` `InstallGoopHooks` 挂了 5 个原生图元 `AddGoopCircle/Ring/Line/Rect/RemoveGoopCircle`（`:364-368`）+ 6 个变换 `Ignite/Freeze/Electrify×Circle/Line`（`:374-389`）+ `DoGoopEffect`/`DoTimelessGoopEffect`/`IgniteCell`（`:397-415`）；日志每端 1 行 `Goop sync hooks applied: 5/5 primitives, 6/6 transformations`。**且 `glc`（`goopLocalAuthorRejects`）= 0 ⇒ 非主机从未本地改过 goop**，所以差异不可能来自"客户端自己长出来的毒"。
2) **真正的缺口在基线（原楼层生成）传输的 supersede 语义**：
   - 主机侧 `SendGoopBaseline`（`src/EtgMultiplayerGoopBaseline.cs:183/:192`）只 **enqueue**：fresh 路径 `:393-395`、reserve 路径 `:240-241`；`TickGoopBaselineOutbox`（`:563`）取包即 `BroadcastWorldPacket`（`:602`），**没有任何按 baselineId 作废旧包的逻辑**；`goopBaselineOutboxDropped`（`:61` 声明）**全仓无一处 `++`**（设计好、缺实现）⇒ 旧 id 的分片照样上线路。
   - 接收端 `HandleGoopBaselineBegin` 在新 Begin 到达时 `clientGoopBaselineParts.Clear()` + 换 id（`:664-668`）⇒ **旧 id 的在途分片必然作废**；`HandleGoopChunk`（`:675`）先跑 `ValidateChunk(expectedBaselineId=clientGoopBaselineId)`（`:687`），旧 id 在这里被 `GoopWireError.StaleBaseline`（`src/EtgMultiplayerGoopWire.cs:737-741`）拒绝并计入 `sh`，**专门为它准备的 `staleDrops`（`:703-711` 一带）永远走不到** ⇒ `:st0`、`:sh571`。
   - 数量闭合：客户端 `hs2433`（收到的 chunk 数据报）/`rd2433->2433`（读并转交），只有 1866 被当分片收下 ⇒ 差 **567≈571**，与 `sh571` 同源；主机 `ch501`（17 个 cut 的块数合计）÷17 ≈ 29 块/cut，而最终 `bmount` 只有 23/24 ⇒ **最新一次 cut 的分片没到齐**。
   - 触发源（主机侧已记账）：`gp` 段 `uc27`（27 次"cut 低于 journal"⇒ 每次一个新快照）、`fbt18`（18 次被节流）、`dr45`；`od1743`（outbox defer 1743 次）、`lo29747/3278f31`（outbox 峰值 **32.7 MB**、残留 29.7 KB）。**一场 boss 战里 17 次 cut** 是量级根源，`SendGoopBaseline` 的节流（`:205-212`、`EtgMultiplayerGoop.cs:61` 的 `GoopFreshBaselineRepeatSeconds=2f` 与 `:993-998`/`:1023-1031` 两处节流、`:607` 的主动 cut）只减少了 cut **次数**，**每次被接受的 cut 本身仍不作废旧包**。
3) **用户可见后果**：每端最终装的是"**若干个不同 cut 的部分集合**"——最老到最新 17 个快照各自 `verified` 但只完成其中一部分（`bwhole 22-23 < 该 cut 的 33`、`bmiss 0/3/5`），每次新安装又把上一代残留当 extras 清掉（`ex` 2.5万~3.2万），且 **`ex` 逐端不同** ⇒ 四窗口的绿色覆盖各不相同（含"几乎没绿"的那一端）。

###### 三、改动清单（只动 `src/EtgMultiplayerGoopBaseline.cs`，**未改协议、未改阈值、未放松任何断言**）

| # | 位置 | 改动 |
|---|------|------|
| 1 | `:538-561`（新增私有方法，方法行 `:543`） | `DropSupersededBaselineOutbox(uint newestId)`：出队→`ReadGoopBaselineId(datagram)`（`:159` 现成 reader，偏移 6，`length>=10` 守卫）→ **id ≠ newest 就地丢弃**：`goopBaselineOutboxDropped++` + `workGovernor.EndBulkTransfer(datagram.Length)`（与排空路径 `:602` 对称，避免 bulk 窗口被死包占死）+ 重算 `goopBaselineOutboxBytes`；同 id 的重新入队并累加 `kept` |
| 2 | `:228`（reserve 路径） | 在 `TryBeginBulkTransfer`（`:233`）**之前** 调 `DropSupersededBaselineOutbox(goopBaselineLastId)`（先释放死包占的窗口，再申报本次 bulk） |
| 3 | `:257`（fresh 路径，取到 `baselineId` 于 `:249` 后） | `DropSupersededBaselineOutbox(baselineId)` ⇒ 一次 cut 只留自己的传输 |
| 4 | `:686-693`（`HandleGoopChunk`，方法行 `:675`） | **stale 判定前置**：`clientGoopBaselineId != 0 && packet != null && packet.Length >= 14 && packet[4] == GoopWire.MsgGoopChunk && ReadGoopBaselineId(packet) != clientGoopBaselineId` ⇒ `goopBaselineStaleDrops++` 后返回；**真畸形包仍落 `sh`**；`clientGoopBaselineId == 0`（尚未收到 Begin）**保持原行为**（不误计为 stale） |

离线推导（算法不变式，非集成证明）：16 个旧 id 包 + 最新 id ⇒ 丢 16/留 0、`kept=0`、`released=bytesBefore`；同 id 残留 8/10 ⇒ 丢 2 留 8、`kept=7200`；空队列与超短包（无 id）都被丢弃且不越界。三例均满足 `dropped+survived == 输入`、`kept == 存活字节`、`released == bytesBefore-kept`。

###### 四、离线 csc 自检（`build/_r13check_compile.ps1`，`-langversion:5`，不 deploy）

- **改后**：`CHECK-BUILD-OK files=109`、**errors=0、warnings=32**（直方图 `CS0649×11 / CS0169×10 / CS0414×4 / CS0162×3 / CS0168×2 / CS1717×1 / CS0108×1`）。
- 另一次改前读数（同脚本，03:29:32）：errors=0、warnings=37。**差 5 条全部落在 `src/EtgMultiplayerMod.cs`（12→7），来自同轮并行写入**（该文件 mtime 03:29:46，位于我两次读数之间），**不是本次改动引入**：`EtgMultiplayerGoopBaseline.cs` 的告警只有 `:38/:39` 两处既有 `CS0649`，改动点（`:228/:247/:535-558/:678-701`）零告警。
- 结构自检：`EtgMultiplayerGoopBaseline.cs` 括号深度逐行扫描 末值 0、无负值。

###### 五、下一跑靠什么判"修没修好"（第 16 轮判据）

主机（A）与三非主机（B/C/D）跑同一 boss 档后，逐端 `gb=` / `gp=`：

1. **`sh` 从 571 量级掉到 ≈0**（旧 id 分片不再上线路）；同时 **`:st` 由 0 变成可解释的非 0**（若仍有在网络里飞的旧包，被正名为 stale 而不是 shape）。二者之和应 ≤ 该轮真实在途旧包数，不应再出现"三端同值"。
2. **每端 `bwhole` == 主机该 cut 的块数**（本跑应为 33 量级），且 **`bmiss`==0**、`bsample` 不再是 `#k/n` 形式（即最新快照完整落地）。
3. **主机 `od`（outbox defer）显著下降**、`lo` 峰值不再到 32.7MB 量级；`gb=`（cut 次数）在一场 boss 战内应保持个位数；`uc`/`fbt` 只作为"确实需要重建"的证据出现，而不是 27/18 的量级。
4. **四端 `ex`（安装 extras）差异收窄**，且四端最终 `fin`（residency）与主机 `rd`（原生读回）同量级 ⇒ 直接对照用户截图。
5. 夹具口径：`T06-01` 的 `baseline-check` 行（`tests/TestDungeonEffectsCases.cs:3977-4001`，按**字段名**读，不读 `:va/:sh/:bwhole`）要求 `goopBaselineInstalls>0 && goopBaselinePartsReceived>0` 且 `expected==got`（`installs= cells= resident= keep= chunks= parts= reports=`）。**修复不改变该行的语义**。
6. 人工：按 R1 的随机点四窗口截图肉眼比对绿色覆盖（本缺陷正是截图发现的，数字之外仍要看图）。

###### 六、不确定 / 需裁定

1. **`:va` 跨角色无意义**：`goopBaselineVerifiedReports` 只在主机侧增长（`EtgMultiplayerGoopBaseline.cs` 的 `HandleGoopBaselineApplied` 分支），`goopBaselineApplied` 在客户端增长 ⇒ 客户端读到 `va-8`。**按指示只记账、未改**；若以后要用它判"verified−applied"，需要拆成主机/客户端两套字段。
2. **`:st` 与 `:sh` 的边界**：我把"已换 id 的旧分片"归 `st`，但"**尚未收到任何 Begin** 时到达的分片"仍按原样落 `sh`（未改行为）。若认为那类也该算 stale，需要另一次裁定（会改 `sh` 语义）。
3. **`uc27`（cut 低于 journal）本身没修**：我的改动只是让"每次被接受的 cut"干净、不再与上一代抢带宽；**减少 cut 次数**仍靠既有的 `fbt`/`GoopFreshBaselineRepeatSeconds` 节流与 `SendGoopSettleBand`。若第 16 轮仍见 `uc` 两位数，应另开一条"journal 容量/结算带"的题。
4. **`ex`（extras）逐端不同是否可接受**：安装的 sweep 会把"不在该 cut 快照里的本地格子"清掉；只要最新 cut 完整落地且四端都装到同一 cut，`ex` 的差异应只反映到达顺序。**需要用第 16 轮读数验证**，我不主张在本轮改 sweep 的 keep-set 规则。
5. 本跑 `bparts`(1866/1867/1863) 与 `rd`(2433/2434/2430) 之差 ≈567 与 `sh571` 之差 4 的残差未逐包归因（应为在途丢失 + 未挂载块），**未作为结论**。

#### 夹具与门禁口径

##### 台账片段（ShotsFixtureWeapons 名下）—— 第 16 轮

> 说明：台账 `docs/execution-todo-2026-09-19.md` 被误覆盖后由 Main 统一恢复；本文件只保存**我（agent `ShotsFixtureWeapons`）为它写过的段落原文**，供按号补回。本轮我**没有**直接写过台账文件（自被覆盖提示起也停止写入），下面是我在第 16 轮回报里给出的"台账口径"段原文（第 14/15 轮的对应段落不在我的上下文里，无法提供）。

###### 第 16 轮口径（原文，供 §0.5 按号补回）

① 帧数不能当窗口判据 ⇒ 改"时长+样本下限"（`Test-TwinsWindowVacuous`：采样时长 ≥8000ms 且 frames ≥200；twins 召唤档与 gorgun 档两处 `-lt 600` 全部替换）。

③ cart 托管集合/例外读数前先等产品收敛（≤6s，每 0.25s 看 `managed ⊇ plan 且 exceptionMissing==0`；判据不放宽，超时仍红），并记 `CART-SEAT converge waitedMs=`。

④ environment 破坏请求排在"四端都解析到目标"的 barrier 之后（`BossBarrier("environment-break-target-resolved")`）；夹具的 `WriteState("environment")` 提到 `if (failed) yield break;` **之前**（缺表 ⇒ runner 的 `ENVIRONMENT-TSV-MISSING` 不再出现）；解析半径对齐产品自己的回退规则（**3 单位**、且只接受 `enabled && !IsBroken`，依据 `src/EtgMultiplayerEnvironment.cs:1963-1980`），并加 `ENV-RESOLVE target/candidates/found/nearestUnits` 读数。

⑤ shots 三条（第 14 轮红跑）：光束位移不是判据（只有 sprite 载体判 `moving`，mesh 载体交 meshes 夹具的几何+≥8 差分像素）；规则里 `presented` 必须**先于** `onScreen`（sprite ⇒ `no-replica`、mesh ⇒ `no-mesh-geometry`），runner 缺口分支要求 `presented=1`；夹具崩溃硬化（`RendererUsable` + 手动驱动内层协程）+ `SHOTS-CLASS-NOT-RUN` 改为记录后继续（并带该端 `result.log` 尾巴）+ `VERIFIED` 行只在无新增门失败时打印 ⇒ 寿命维度（`SHOT-LIFE-*`）恢复可达。

⑥ altboss `died=0 && peers=0` ⇒ `ALT-BOSS-STUTTER-SESSION-LOST`（具名记账行，不冒充产品结论；会话丢失本身仍由 `FOUR-PLAYER-ROLE-FAIL`/`FOUR-PLAYER-SESSION-EVIDENCE` 留证）；`died=0 && peers>0` ⇒ 仍 `DEATH-FAIL`；老产物无 `peers` 列 ⇒ `peers=unknown` 保持原红。

⑦ twins 接触订阅（runner，Main 授权）：主机侧只记账不判红（`(total/actor)` 成对 + 两次采样配对 ⇒ `steady-contract` / `host-legal-no-actor-handler` / `needs-escalation`）；结构面只按非主机列判红（`actor!=0` 或 `collisionDamage!=0`）。

⑧ altboss 档的 boss DPS 上限（第 16 轮口径，Main 批准）：altboss 的 Boss 是夹具 `AIActor.Spawn` **手工造体**、不带原生 boss 标记 ⇒ 原生 3 秒滑动 DPS 累加器不起 ⇒ `m_bossDpsCap` 恒为初值 `-1`（**主机也是**）⇒ **该档不适用 ×2 判据**：夹具只记 `ALT-BOSS-MULT-SCOPE-GAP`，runner 只记 `ALT-BOSS-MULT*` 记账行；×2 判据与 `BOSS-DPSCAP-NOT-RUN` 留在种子真 Boss 的 `boss` 档（读得到真上限）。

###### 第 16 轮改动文件（供核对）

- `tests/run_four_player.ps1`：`Test-TwinsWindowVacuous` + 两处 vacuity 替换；shots 支（`moving` 只判 sprite、`presented` 进缺口判定、NOT-RUN 记录后继续、VERIFIED 条件化、`SHOTS-SUMMARY-FAIL` 先查存在）；environment 支 `ENVIRONMENT-TSV-MISSING`；altboss 支 dpscap 记账化；twins 接触订阅两半（`Test-TwinsClientColliderContract` / `Get-TwinsHostPairingVerdict`）。
- `tests/FourPlayerShotsWeapons.cs`：`Presented`/`RectWidth`/`RectHeight` 列；`RendererUsable` + `MeasureShotClassRendererFrames` 手动驱动；类别表 `allowed` 只声明 `offscreen-window`。
- `tests/ShotsVisibilityAccounting.cs`：`presented` 字段 + 规则里 `presented` 先于 `onScreen`。
- `tests/ShotsVisibilityCounterexamples.cs`：+3 条（共 30 条）。
- `tests/FourPlayerEnvironmentScenario.cs`：`WriteState` 提前；`Break()` 移到解析 barrier 之后；3 单位/活体解析 + `ENV-RESOLVE`。
- `tests/FourPlayerBossScenario.cs`：altboss `bossCap=-1` ⇒ 范围缺口；`altboss-stutter.tsv` 追加 `peers`/`remotes` 尾部列。
- `tests/FourPlayerMineCartScenario.cs`：席位集合收敛等待 + `CART-SEAT converge waitedMs=`。
- `tests/summarize_altboss_stutter.ps1`：`SESSION-LOST` 与 `DEATH-FAIL` 分离 + 记账。
- `tests/test_shots_class_gate.ps1`：46 例；`tests/test_bosscase_gates.ps1`：50 例。
- `tests/four_player_shots_cases.md`：§1(b)(c)(c')、§3、§4、§5、§5b、§6 同步。

###### 离线自检（第 16 轮实测）

`FIXTURE-COMPILE exit=0`（新增诊断 0）；ParseFile errors=0（`run_four_player.ps1` / `test_shots_class_gate.ps1` / `test_bosscase_gates.ps1` / `summarize_altboss_stutter.ps1` / `test_trap_suppression_contract.ps1`）；`run_four_player.ps1` 括号深度 final=0；`SHOTS-GATE 46/0`；`BOSSCASE-GATES 50/0`；规则反例 30/30（变异 ⇒ 2 FAILED/28）。

###### 第 15 轮六条红的裁定（第 16 轮调查后写入；详版见 `tests/four_player_shots_cases.md` §5c）

- `charge:charge-shot` / `charge:railgun` `RED(dim-replica)` ⇒ **判据口径**：采样框坍成 `target@70x1`、`lit/changed=0`，而同类在别的端量到 `changedPixels=251/152` ⇒ 测量发生在弹已离开本端视野之后。修法：采样框不可用 ⇒ `pixelSource=none@0x0-left-view`（具名"没测到"，走既有 `SHOTS-STRUCT-ONLY` 记账，不判绿）。
- `secondary:in-flight` / `secondary:on-death` `RED(stale-replica)`×5 ⇒ **判据口径**：复现体只被画 18~37 ms（1~2 帧，`samples=2..4`），在 18 ms 跨度上判"没动"没有归因力。修法：`stale-replica && observedMs<250` ⇒ 具名黄 + 记账；`observedMs>=250` 仍不动 ⇒ 照旧红；短命路径的身份门槛用 `shared/presented/onScreen`（不再要求 `samples>=3`）。
- `summon:bee` `RED(offscreen-window)` ⇒ **产品红**（判据错位部分已修）：三端 `presented=0 samples=0`（本端从没拿到复现体）而发射端 `frames=5 captured=1 target=BeeProjectile` ⇒ bee 弹幕未交付；报成 `offscreen-window` 的原因是"判定用了 `Rule.presented` 的默认 true"⇒ 已在算判定前同步 `Rule.presented = Presented`，该行从此报 `RED(no-replica)`。
- `stage 4 slot 3: A wrote 0 receiver rows instead of one` ⇒ **门禁口径**：该格是 `summon:foreign-owner`（`fire=scan expect=reported`），契约是"scan 条目只有持有它的 slot 写行"⇒ 门不再要求观察端行，并加反向契约（有人写了就具名红）。
- 自检：`tests/test_shots_class_gate.ps1` 53 例全绿（新增 7 例覆盖上述四条）。

#### 双子/场地夹具

##### 台账片段（BossArenaCases 名下）—— 第 13–16 轮

> 说明：台账 `docs/execution-todo-2026-09-19.md` 被误覆盖后由 Main 统一恢复；本文件只保存**我（agent `BossArenaCases`）**名下、需要补回台账的内容。
> **我从未向台账文件写入过任何内容**（本会话所有写入都在 `tests/` 下），所以这里不是"回填原文"，而是**我这一批交付的台账条目草稿**；F 号待 Main 恢复出基线后统一分配（幸存草稿里已出现 `F.160`/`F.161`）。

---

###### F.162 第 13–16 轮：两个 boss 用例的"真实场地档"收口 + 用户两条实机报告闭环（只改 `tests/`）

**冻结窗口**：全程只改 `tests/`（`FourPlayerBossCasesScenario.cs`、`FourPlayerStutterScenario.cs`、`FourPlayerExplorationScenario.cs`、`R4GoopContractTests.cs`、新建 `TouchSubscriptionPairing.cs`、`four_player_boss_cases.md`、`test_r4_contracts.ps1` 源表、`r1-fixture-sources.txt` 源表）；未 build / 未部署 / 未跑 runner / 未碰 `build/four-player/**` 与 `src/`。

**1) 真实场地档（round 11 起）**：twins = 第 1 层真实 boss 房、gorgun = 第 2 层真实 boss 房（`BossTable_01_BulletBros`/`BossTable_*` + 原生 `RunManager` 生成），召唤档降级为**诊断档**（手册标注"不作为验收口径"）。前置证据 `bosscase-arena.tsv`：`actualRoom/actualGuid/floorCounter/bossActors/bossIsBoss/introSeen/cardSeen/barSeen/boardings/inRoom`。

**2) 摆姿必须"完整原生"（round 13 收口）**：
- `BulletBrosIntroDoer.EndIntro` 的最后一步要照做（关 `/intro shadow dummy`，`decompiled/BulletBrosIntroDoer.cs:125`）—— 否则 `AIActor.ToggleRenderers` 的整具子树扫描会点亮它，权威端多出一个战斗期不该有的黑剪影（round-11 的 `A=3` vs 三端 `2`）。**结论：`combatSilhouette` 期望 2/0，不是 3**。
- **武器侧**：`AIShooter` 的隐藏枪/手是 `OverridableBool`（**翻转**语义：`Value = overrides.Count<=0 ? BaseValue : !BaseValue`，`decompiled/OverridableBool.cs:17`），`ToggleGunRenderers(value, reason!=空)` 在值等于 `BaseValue` 时**只等价于 `RemoveOverride(reason)`**（`:85-97`）⇒ 夹具以前用非空 reason 请求"显示"**盖不过**双子那份 `"BulletBrosIntroDoer"` override（`BulletBrosIntroDoer.Update` 一次性登记，`:41-48`；夹具 `AIActor.Spawn` 种出来没有开场序列 ⇒ 没人 `EndIntro` 释放）⇒ 权威端 `combatWeapons=0`、三端 8（round-13 `A=0/B=C=D=8`，**方向反了**）。修法：夹具先 `ClearOverrides()` 清两张表，再用**空 reason 原生重载** `ToggleGunAndHandRenderers(visible, "")`（`decompiled/AIShooter.cs:355-370`），并落 `overrides=[…]` 证据行 + `TWINS-POSE-AUTHORITY`/`TWINS-POSE-SILHOUETTE` 两条宿主侧断言（red = 夹具/权威侧事故，不是产品）。

**3) 用户报告 ①"非主机多出武器状物件/靠近掉血"**：`body/weapon/silhouette` 三类逐节点四端比对（`TWINS-PHANTOM`/`TWINS-VISUAL-GAP` 双向）+ 接触伤害**按类别归因**（`DamageCategory.Collision` 才算法）+ 结构订阅计数按 **key 配对**判（见 5）。round 11/13/14 的 twins-arena 已能同时给出"结构 + 行为 + 视觉"三类读数。

**4) 用户报告 ②"不要用护盾测试，护盾被打破会清场"**（round 13 落地）：原生证据链 `HealthHaver.cs:689-696`（`Armor>0` 时每次命中 `Armor-=1` 并调 `PlayerController.OnLostArmor()`）→ `PlayerController.cs:4241-4243`（**无条件** `ForceBlank()`）→ `:5445`（半径 25 清空全部敌弹）→ `src/EtgMultiplayerBlanks.cs:370-388`（产品还 patch 了 `ForceBlank` ⇒ 每次护甲命中再广播一次真 blank）。夹具改为**直接改血条**（`ForceSetCurrentHealth`）+ 护甲压 0，并全部为**整案保命**（`BossCaseArenaKeepAliveLoop` 协程；round-16 教训：death 等待/栅栏/平台期没有逐帧回调时玩家会被残留弹幕打死）。新增 `ARENA-CLEAR-*` 断言（真打窗口"上一帧≥16 发→这一帧归 0"次数必须 0、探测器自检、玩家不得死），玩家已死时按 `ARENA-CLEAR-INCONCLUSIVE` 记账（测不准 ≠ 产品红）。保留护甲的档位（vitals/projectile/equipment/lifecycle 等，护甲是**被测对象**）一处未动。

**5) 接触订阅"按 key 配对"判据（round 14）**：一份 Unity-free 共享实现 `tests/TouchSubscriptionPairing.cs`（夹具与离线契约编同一份），五态：`steady-contract` / `host-legal-no-actor-handler`（主机侧**原生合法**的 0：双子 `BulletBroRepositionBehavior.cs:89-91` 追加自己的处理器且永不摘，而 `AIActor.cs:2128-2131` 在 `Awake` 时 SR 为空就跳过绑定）/ `artifact-missing-key` / `artifact-dead-body` / `needs-escalation` / `contract-violation`（**只有非主机**`onCollisionAIActorSubscribers!=0` 或 `collisionDamage!=0` 才红）。两列必须**成对读**。另加 `TWINS-CONTACT-HOST-BYPASS`：主机三个中和计数（`replicaTouchCalls/SkipHost/SkipNoBody`，每窗口清零、逐帧取 max）恒 0。

**6) 静态平台期 + goop digest 四端比对（round 13）**：boss 死后**≥15s** 不再攻击/不再铺毒（主机 diag 间隔默认 5s ⇒ 10s 只有 2~3 条 ⇒ 第 12 轮"高原只有 2 个取样"的根因），**+3s/+8s** 各采一次 digest（产品同一处组装 `DescribeGoopCellDigest`，反射入口），窗口用 `BOSS-CASE-PLATEAU begin/end` 标记切片，产物 `bosscase-<case>-plateau.tsv`。判据四步（可执行实现 `R4GoopContractTests.GoopPlateauVerdictFor`）：平台期=主机自身 `n,h,rn,rh` 连续 ≥3 条不变；`raw<rn>/<rh>` 不等⇒**红**；raw 等而 `<n>/<h>` 不等⇒**黄**（reported NOT gated）；每定义段 `L/F/R/U` 抄回归因。

**7) 离线门（真跑过）**：`R4GoopContractTests` 新增 `R13-P01a…e`（平台期红/黄/绿/只有 2 条取样⇒无法评估/解析）与 `R14-P01a…f`（配对判据五态 + 主机合法 0 + 活体空链）⇒ `csc -langversion:5 -target:exe` 编源表后跑 `R4Contracts.exe`：**`R4_CONTRACT_FAILURES 0 cases=49`**。

**8) 会话掉队（round 16，交给 `ShotsFixtureWeapons` 按 `FOUR-PLAYER-SESSION-EVIDENCE` 定论）**：`gorgun-arena 20260921-030432-124` 的四端读数为 A/C/D 栅栏超时（`connections=1/2`）、B 过栅栏但玩家已死；session 证据：A 侧 `Connection expired … slot=1`（掉了 B）、B 侧 `Connection expired slot=0` + `retry ×3`、C/D 各 `retry ×1`。**另一条独立事实**：四端（含主机）`The Gorgun died on this end` 都超时，而 `BossIsDead` 对 null/无 `healthHaver` 也算 dead ⇒ 那具 boss 在**主机本地**也活着（1e6 Unstoppable 未落地）⇒ 夹具侧探针/时机问题，已加 `GORGUN-DEATH-STATE`（同 guid 全部 actor 的 hp/max/vulnerable/prevent/isBoss/gone）待下一跑定论。

**9) 行尾/BOM 纪律**：本轮我两次用 python 回写把手边文件洗成过 LF（`run_four_player.ps1`、`test_r4_contracts.ps1`、`FourPlayerStutterScenario.cs`、`FourPlayerExplorationScenario.cs`），每次都当场按各文件原约定逐字节还原并复测（`.cs` 多为 LF 无 BOM；`R4GoopContractTests.cs`/`test_r4_contracts.ps1`/手册为 CRLF+BOM）。审计过 `tests/`+`tools/` 全目录的行尾/BOM，未擅自统一。

### 台账事故与恢复记录（2026-09-21 03:20）

- **事故**：本台账 `multiplayer_mod/docs/execution-todo-2026-09-19.md` 被 `Bun.write` **误用覆盖语义**写成 **6,895 B**（原 **628,279 B / 5,321 行**）—— 内容被替换为"准备追加的 F.161 草稿"，**BOM 同时丢失**。**无 git、`build/` 无备份副本、无卷影（`vssadmin` 无权限、`Get-ComputerRestorePoint` 拒绝访问）**。
- **第一动作（找副本）**：全盘三路扫描（**名字 / 内容 / 尺寸**，覆盖 game 根、`%TEMP%`、`%LOCALAPPDATA%`、`%APPDATA%`、仓库全树含 `*.bak/*~/*.orig/*.tmp/*.save`），共 **516,164 个文件**（跳过 `EtG_Data`/缓存/存档）⇒ **确认磁盘上不存在第二份**；`.codegraph/codegraph.db`（181 MB）**不索引 md**（`files` 表 md 记录 0）⇒ 索引也救不回。
- **抢救（唯一救源＝会话记录）**：从 `~/.omp/agent/sessions/**` 与 `~/.zcode/cli/rollout/**` 重建 —— 主会话 jsonl **37.6 MB**（`…2026-09-19T13-15-08-291Z_01a0b9ce-…jsonl`；该文档路径出现 8,073 次）、**95 份子代理 transcript**、**233 份逐次调用日志**（`.bash/.read/.grep/.eval/.hub/.async.log`）、zcode 回放 63.1 MB。
  - 产出 **`multiplayer_mod/docs/execution-todo-2026-09-19.RECOVERED.md`**：**474,524 B / 5,382 行**（表头 3 行 + **文档正文 3,536 行** + **614 段缺口占位**），UTF-8 **BOM + CRLF**。
  - 另一产出 **`multiplayer_mod/docs/execution-todo-2026-09-19.RECOVERY-REPORT.md`**（覆盖度/缺口/来源/tier 统计、已知局限；**只读参考，本台账不改动它**）。
  - 方法留档在 `multiplayer_mod/build/ledger-recovery/`（`extract*.mjs`、`final2.mjs`、`emit2.mjs`、`index_graft.py`、`detect.py`、`RECOVERED.provenance.tsv` 逐行来源）。
  - 关键佐证：`5563.bash.log` 含**唯一一份完整标题索引**（138 条带行号，中文标题为 GBK 乱码 ⇒ 只取行号骨架，标题用"回转修复 + 相似度匹配"重新锚定）；`8567.bash.log` 结尾 `=== tail of ledger === 5321` 给出**毁前行数的独立证据**。
- **覆盖度（恢复报告的验收数字）**：**行 3,536 / 5,321 = 66.5%**，**字节 474,524 / 628,279 = 75.5%**；**F 号 160/160（F.1–F.160）标题齐全且行号单调**；必需小节（`## 0. 使用说明`、`## P0`–`## P6`、`## V`、`## 附 A`–`## 附 F`、两批 `## ★ 用户裁定`）全部在位；U+FFFD = 0。
- **缺口纪律**：未被任何一次读取/grep 命中的行段一律写成显式占位 `<!-- [恢复缺口 行约 A–B] 该行段未被任何一次读取/grep 覆盖 -->`（**614 段**，合计约 1,785 行），**禁止用推测内容填充**。乱码（GBK/UTF-8 误码）行优先用同一行号的干净变体替换（17 处），标题允许带损修复（1 处），其余剔除。
- **已知局限（不改写）**：恢复稿**不是单一修订的拷贝**，而是"逐行取最可信观测"的拼合稿（基准＝2026-09-20 晚间最后一批带行号读取；早于该修订的观测只在无基准内容时补入，并标 `renumbered`/`realigned`/`derived-content-anchor`/`grep-fill`）⇒ **个别行号仍可能错位**；跨修订重复保留未删（同长句跨行号 314 组、冗余 345 行）。
- **残稿归档**：被覆盖后的 6,895 B 残稿（含 **F.161 草稿**原文）已原样归档为 `multiplayer_mod/docs/execution-todo-2026-09-19.stub-20260921-0320.md`；它**不属于**毁前修订（毁前最后一条为 F.160），因此**未并入** `RECOVERED.md`，而是由本轮的 `F.161` 条目重新落笔（并补全第 15 轮全部读数）。
- **纪律与后效**：
  1. **本台账现行文件 = 恢复稿换名上线**（474,524 B、UTF-8 BOM + CRLF）——事故前内容来自 `RECOVERED.md`，**之后的所有写入只能追加**。
  2. **以后所有写入必须用追加语义**：`fs.appendFileSync(path, …)` / `writeFileSync(path, …, {append:true})`；**禁止**再对整文件用覆盖语义的 `Bun.write`（除非整文件重写且有备份）。
  3. **写后必须复验编码三件套**：`BOM = EF BB BF` 存在、`CRLF` 计数 = 行数、**bare LF = 0**（另加 U+FFFD = 0）。
  4. 本节连同 `F.161`/`F.162` 是**上线后的第一次追加**（三节均只追加，未 delete / 未 reorder 任何既有行）。
- **事故时间**：2026-09-21 03:20（残稿 mtime `2026-09-21 03:20:21`）；恢复稿与报告在同日后半夜产出并换名上线。

### 恢复质量与已知瑕疵（依据 MergeAudit 只读复核）

- **状态**：✅ **结构完整、可继续按 §0.5 逐项回填**；本节只做「收口」（标题级别 / 错位重复行 / 空条占位 / 截断标题的诚实标注 / 追加本节），**未重排、未删除其它既有行**。
- **复核结论（只读复核 `agent://MergeAudit`，2026-09-21）**：重建稿 **F.1–F.160 全在册**、**`### F.*` 行号严格单调递增**（本次收口后实测：h3 条目 F.1–F.162 共 **162** 条，id 序列 = `1..162` 且严格递增、无重复 h3）、`## 0. 使用说明` / `## P0`–`## P6` / `## V` / `附 *` 骨架在位 ⇒ 判定**可继续逐项回填**。
- **① 「缺口占位行号」口径（占位一律不改）**：占位 `<!-- [恢复缺口 行约 A–B] ... -->` 里的 `行约 A–B` 是**毁前修订（1–5,321 行）的行号**，**不是**现文件行号；两者存在**非匀速偏移**（实测样本：`## P0` 毁前 132 → 现 147、`## P5` 毁前 838 → 现 903、`F.103` 毁前 4,224 → 现 4,223）。⇒ **占位文本一律不改写**（改写＝伪造历史）；查缺口请用「占位处相邻上下文 + 本表给出的毁前行号」作锚，**不要**拿 `A–B` 直接索引现文件行号。
- **② `附 B` / `附 C` 缺失（更正恢复报告）**：全文**任何标题级别都不存在** `附 B` / `附 C`（实测在位者仅 `## 附 A`（现 2,003）、`## 附 D`（现 1,964）、`### 附 E`（现 2,128）、`## 附 F`（现 2,248））。`docs/execution-todo-2026-09-19.RECOVERY-REPORT.md` 第 15 行「……`附 A`–`附 F`……均在位」的表述**不可复现**；本台账事故记录段第 5,596 行沿用了同一表述，故在此**一并更正**。**口径**：`附 B` / `附 C` 记为**已知缺口** —— 现有证据**无法区分**「毁前本就无此两节」与「恢复时漏失」，**禁止**用推测内容补齐。
- **③ 标题级别统一（1 处）**：`F.39` 原为 **h4**，其余条目为 h3 ⇒ 仅改级别（原 3,060 行 → 现 3,058 行）：
  - 改前：`#### F.39 `V-5①e` 关闭：`same-floor` 残留 1 字节 = 某把枪的 **`clip`（弹匣余弹）9→10**`
  - 改后：`### F.39 `V-5①e` 关闭：`same-floor` 残留 1 字节 = 某把枪的 **`clip`（弹匣余弹）9→10**`
  - **未动**：`#### F.29 追加（收口）…`（现 2,843）、`#### F.38 附…`（现 3,042）、`#### F.42 再追加…`（现 3,150）、`#### F.114 附注…`（现 4,530）—— 这 4 条是**父条目的附注/追加**，属**有意 h4**，不是条目本体。
- **④-a 错位重复条目（删 2 行）**：`## P1 — 收包泵与计量` 段内原 261 / 265 两行与正位 5,323 / 5,341 行**逐字节完全相同**（`lines[260]==lines[5322]`、`lines[264]==lines[5340]` 判定为 `True`）⇒ 判定为**重复插入**并删除：
  - 删前（原 261 行）：`### F.158 用户报缺陷定位：队友看不到 BSG 弹幕 —— 捕获期「沉默门」整类补计数 + 蓄力描述顺序/取帧修正 + BSG 纳入 shots 探针`
  - 删前（原 265 行）：`### F.159 `F.158` 第 7 轮实测（`20260920-230650-294`）读数的解释：**描述没取错版本**，产品侧只剩「一帧弹丸」一处，已修`
  - 删后：现 5,323 / 5,341 行各**只剩一份**（实测 `F.158` 仅现 5,323、`F.159` 仅现 5,341）。
  - **保留项**：原 263 行的占位 `<!-- [恢复缺口 行约 239] 该行段未被任何一次读取/grep 覆盖 -->`（现 262 行）**不是重复行**，按纪律**保留**（该段现为 `## P1`（现 260）→ 空行 → 占位（现 262）→ 空行 → `## 5. 库存 / 装备`（现 264））。
- **④-b 空条补占位（补 2 行）**：标题后**无任何正文行**（下一条目标题紧邻）⇒ 各补一行 HTML 注释占位（不改动任何既有行）：
  - `F.111`（标题现 4,451 行）后插入（现 4,452 行）：`<!-- [恢复缺口 F.111：正文未能在会话日志中恢复] -->`
  - `F.145`（标题现 5,065 行）后插入（现 5,066 行）：`<!-- [恢复缺口 F.145：正文未能在会话日志中恢复] -->`
- **④-c 截断标题只标注、不猜内容（4 处）**：`F.16` / `F.26` / `F.29` 标题均在 **51 字符处**被截断（尾字为 `…`），`F.146` 只剩 “`P5-29` -> true”（25 字符）⇒ 标题统一改写为 `### F.X <标题缺失：恢复缺口>`，**原截断文本原样写进该行尾 HTML 注释**（并注明「原标题截断，未恢复」），**正文未动**：
  - `F.16`（原 2,568 行 → 现 2,566 行）：改前 `### F.16 `E7` 全链数字（8× 期限修好后首次拿到）——**发出 1 条、两端 0 收到…` ⇒ 改后 `### F.16 <标题缺失：恢复缺口> <!-- 原标题截断，未恢复；原截断文本：`E7` 全链数字（8× 期限修好后首次拿到）——**发出 1 条、两端 0 收到… -->`
  - `F.26`（原 2,752 行 → 现 2,750 行）：改前 `### F.26 `P5-25②` 玩家 6 种 meter —— 逐项定性：**机制后果已被既有通…` ⇒ 改后 `### F.26 <标题缺失：恢复缺口> <!-- 原标题截断，未恢复；原截断文本：`P5-25②` 玩家 6 种 meter —— 逐项定性：**机制后果已被既有通… -->`
  - `F.29`（原 2,822 行 → 现 2,820 行）：改前 `### F.29 `P2-9` 取证进展：可观测行**已落地并部署**，但现有两种 reconnec…` ⇒ 改后 `### F.29 <标题缺失：恢复缺口> <!-- 原标题截断，未恢复；原截断文本：`P2-9` 取证进展：可观测行**已落地并部署**，但现有两种 reconnec… -->`
  - `F.146`（原 5,067 行 → 现 5,067 行）：改前 `### F.146 `P5-29` -> true` ⇒ 改后 `### F.146 <标题缺失：恢复缺口> <!-- 原标题截断，未恢复；原截断文本：`P5-29` -> true -->`
- **⑤ 并发追加后的编码复检**：复核期间本文件被并发追加（`### F.161`、`### F.162`、`### 台账事故与恢复记录`），故编码三件套在**追加结束后**重跑（下述读数即重跑结果，且本节追加后**再复检一次**）。
- **改动清单（行号：改前 → 改后）**：`261`/`265` 删除 → 无；`3060` → `3058`（标题级别）；`2568` → `2566`、`2752` → `2750`、`2822` → `2820`、`5067` → `5067`（截断标题标注）；`4453` 后插入 → 现 `4452`（F.111 占位）；`5066` 后插入 → 现 `5066`（F.145 占位）。
- **未改动范围声明**：除上述**具名 9 行**（2 删 + 4 标注 + 1 级别 + 2 插入）与**文件末尾的追加段落**外，**其余全部既有行逐字节未动**（无重排、无删除、无内容改写）；`docs/` 下其它文件（含 `…RECOVERED.md`、`…RECOVERY-REPORT.md`、`…stub-20260921-0320.md`）**本次未做任何写操作**；未运行 build / 部署 / 任何 runner 与测试。
- **写入方式与一次自曝（可审计）**：本节与其上正文段一律用**追加语义**写入（`open(..., "ab")`）。写入过程中本节末行曾因 **shell 反引号被命令替换吞掉**（把 `BOM = EF BB BF` 写成了空档）而错写一次；随即以**整文件重写**修复该行，并以下列**两个独立证据**确认"只有预期改动、无附带破坏"：①与不可变基线 `docs/execution-todo-2026-09-19.RECOVERED.md` 逐行 diff ⇒ 全文仅 **9 处 hunk**（2 删 + 4 截断标题标注 + 1 级别 + 2 占位插入；第 9 处 = 事故后追加段整体）；②编码三件套 PASS。⇒ 结论：**除本清单具名行与追加段外，无任何既有行被改动**。
- **编码三件套（本次改动前后实测）**：改前 **5,605 行 / 519,955 B**；收口改动后、追加本节前 **5,605 行 / 520,117 B**（删 2 行 + 插 2 行 ⇒ 行数不变）；追加本节（含本行）后 **5,634 行 / 528,080 B**；三次检查（改前 / 收口后 / 追加后）结论一致：**BOM = `EF BB BF` 存在、bare LF = 0、U+FFFD = 0** ⇒ **编码三件套 PASS**。

### F.163 第 16 轮收口与第 17 轮前置修复（2026-09-21）

> 素材（只读）：第 16 轮完整报告 `agent://DeployAndVerifyRound3`（`终判`/`0_冻结与构建`/`1_前置门T06-01`/`2_gorgun-arena`/`3_twins召唤档`/`4_twins-arena`/`5_cart`/`6_environment`/`7_shots`/`8_altboss`/`9_框架`/`10_离线门`/`11_flake`/`12_仍无法验`/`13_回填材料`）；`build/next-round/ledger-fragments/GoopDesyncDiag.md`（§七 第 16 轮实测、§八 闭合恒等式与 per-epoch 口径）；`build/next-round/ledger-fragments/ShotsFixtureWeapons.md`（第 17 轮 `tests/` 批 ①–⑤）；`build/next-round/patches/corpse-descriptor-grace.md`（+ 同名 `.patch`）。**本节只追加，未改任何既有行。**

#### 第 16 轮终判与四档红

- **终判 = 不可上线（4 档红）**；但**第 16 轮新口径全部按预期生效**（含 `goop` 修复的主判据）。
- **绿（4 档 + 7 个离线门）**：
  - twins 召唤档 `20260921-034943-635` ⇒ `FOUR-PLAYER-PASS`（A 23/23，B/C/D 20/20，全 `failures=0`；`TWINS-CONTACT-STRUCTURE clients=0/0 damage=0`；`TWINS-CONTACT-STRUCTURE-HOST-PAIRING key=18/19/50/51 … paired=1 verdict=steady-contract` 只记账）。
  - twins-arena `20260921-035033-992` ⇒ `FOUR-PLAYER-PASS`（A 39/39，B/C/D 36/36；`ARENA-VERIFIED case=twins-arena`；`BOSSCASE-PLATEAU-PASS case=twins-arena peer=B/C/D detail=plateauRun=3 hostRaw=0/00000000 peerRaw=0/00000000`）。
  - cart `20260921-035308-547` ⇒ `FOUR-PLAYER-PASS`（A 99/99，B 93/93，C 89/89，D 89/89；三条 `VERIFIED cart`：同车 `key=998685691`、三乘客满油门不动（`peak=0 moved=0`）而司机自身输入驱动（`peak=1.889391 moved=0.125`）、司机离席交最早乘客）。读数前的"等产品收敛 ≤6s"**未产生** `CART-SEAT converge waitedMs=` 行 ⇒ 本轮未需要等待。
  - 离线门 7 个全绿：`SHOTS-GATE 53 cases OK, 0 mismatched`（第 15 轮 46 ⇒ 53）、`BOSSCASE-GATES 50 cases OK, 0 mismatched`、`R4_CONTRACT_FAILURES 0 cases=49`（protocol=64 recovery=6）、opcode `declared=136 values=117 reachable=117 unreachable=0`、`aliveset 25/25 passed; failures=0`、`TRAP-SUPPRESSION-TEST 10 cases OK, 0 mismatched`、`ENV_VIS_TEST 16 cases OK, 0 mismatched`。
- **红 ① 前置门 T06-01（独占）`r1-20260921-034503-280`**：总判定 `R1_RESULT infra=PASS product=FAIL protected=True`；A `infra=PASS product=PASS 85/85`、C 87/87、D 86/86，**B `product=FAIL 84 checks failures=2`**。两条失败原文（**与预告一致**）：
  - `PRODUCT-FAIL the poison victim really died and left a corpse on B ([status=1 corpse=0 corpseTint=none goopCells=32])`
  - `PRODUCT-FAIL the poison-death's corpse carries the same death tint on every end on B (mine=[status=1 corpse=0 corpseTint=none goopCells=32] host=[status=1 corpse=1 corpseTint=0.00,1.00,0.40,1.00 goopCells=418] delta=-1.00)`
  - 往轮同类红在 C，本轮在 B ⇒ **同一根因、不同端**（详见"三批 src 落盘"的批 A+C）。残留：`R1-ENV-VIS-FAIL`（kinds=cart,turret,trap；`ENV-VIS-NOT-RUN kind=cart/turret role=A/B/C/D`；`PHASE-DEGRADED gunbermuncher/simpleturret`）。
- **红 ② gorgun-arena（goop 修复验证档）`20260921-034758-058`**：A 32/32 `failures=0`，B 29/30、C 29/30、D 29/30 各 `failures=1` ⇒ `FOUR-PLAYER-FAIL roles=3 gates=1 (GORGUN-LONGFRAME-FAIL)`。
  - 首条失败原文：`FAIL gorgun-arena: no armour-mediated blank may wipe the field during the real fight (field-wipe events=1 over 25s; a hit with armour>0 does Armor-=1 -> PlayerController.OnLostArmor() -> ForceBlank(), decompiled/HealthHaver.cs:689-696 -> decompiled/PlayerController.cs:4241-4243 …)`。
  - 长帧门原文：`GORGUN-LONGFRAME-FAIL B spent 2.63% of its combat frames over 33 ms (38 of 1447; loading frames already excluded).`
  - 真场地凭据：`ARENA-VERIFIED case=gorgun-arena`（四端都在**该层真实生成**的 boss 房内战斗，boss 预制品由那间房放置）+ `ARENA-PROOF ×4`（`roomMatch/placedGuidCount/bossActors/bossIsBoss/intro/card/bar/boardings/inRoom` 全 1）。
- **红 ③ environment `20260921-035357-957`**：A 66/67、B 63/64、C 62/63、D 62/63，各 `failures=1`；`FOUR-PLAYER-GATE-FAIL Environment :: Environment participants disagree on slots, layout or seed.`；首条 `FAIL every process resolves the requested breakable (target=(151,34) candidates=119, nearestLIVE=none; the product's own fallback radius is 3 units and it only accepts a live (enabled, !IsBroken) instance)`；`FAIL timeout: environment-break-target-resolved four players connections=0 remotes=0 ghosts=0`。**新 `ENV-RESOLVE` 行已生效**并把"主机端解析不到活体"钉在数字上：A `target=(151,34) candidates=119 found=0 nearestUnits=none`（**主机端找不到活体**），而 B `candidates=142 found=1 nearestUnits=0`、C `142/1/0`、D `139/1/1.41421354`。好转点：`A\environment.tsv` 本轮**已产出**（第 15 轮的 `ENVIRONMENT-TSV-MISSING` 消失；本轮红在跨端 `slots/layout/seed` 不一致 + 主机解析不到活体）。
- **红 ④ shots `20260921-035606-944`**：A 154/155、B/C/D 各 155/156，各 `failures=1` ⇒ **`gates=6`（5 × `SHOTS-CLASS-FAIL` + 1 × `SHOT-LIFE-FAIL`）**。首条门原文：`SHOTS-CLASS-FAIL stage=2 slot=1 entry=charge:charge-shot gun=328 name=Charge_Shot route=name class=charge frames=1 rply=0 seen from A is RED(no-replica) (shared=0 moving=0 …)`；其余四条为 `stage=2 slot=2 entry=charge:railgun gun=37 name=Serious Cannon … RED(dim-replica)`、`stage=3 slot=1 entry=secondary:in-flight gun=503 name=Bullet_Gun frames=12 rply=0 … RED(no-replica)`、`stage=3 slot=2 secondary:on-death`、`stage=4 slot=3 receiver-row`；`SHOT-LIFE-FAIL a client end truncated a projectile's life or travel below the criterion (see the SHOT-LIFE-RED lines above; the criterion and its thresholds are owned by tests/summarize_shot_lifetime.ps1)`。
  - **新口径验证**：`summon:bee` = `RED(no-replica)`（`shared=0 moving=0 … from=none@0x0-no-visual-at-measure samples=0`）✅ 正是要的产品红；寿命维度现在**真的在跑**（`SHOT-LIFE-ACCOUNTED class=beam slot=0 end=B not-gated reason=carrier-not-flight-driven lifeMs=256 travel=0.243 samples=17` 等具名记账行 + 一条 `SHOT-LIFE-FAIL`）；beam 类 `verdict=GREEN receivers=3 gaps=0`（第 14 轮 Super Soaker 红未再现）；BSG `observedMs=256..1052 samples=17..104 sustained=2/3`。
  - 同一类的 `Charge_Shot` 从第 15 轮 `RED(dim-replica)` 变成本轮 `RED(no-replica)`：采样窗口不同（`shared=0` ⇒ 本轮队友根本没看到），红本身未变。
- **altboss `20260921-035733-084`（不计入四档红；仅 B 端角色级超时、0 gate）**：A 17/17、B 13/14 `failures=1`、C 14/14、D 14/14；B 失败 `FAIL timeout: the alternate boss dies on every end connections=0 remotes=0 ghosts=0`，由新 `ALT-BOSS-STUTTER-SESSION-LOST role=B died=0 peers=0 remotes=0 (this end was alone when the boss died, so its death reading is invalid…)` 记账（不冒充产品死判据）。第 16 轮口径已生效 ✅：`ALT-BOSS-MULT-SCOPE-GAP the x2 boss DPS cap is unmeasurable in this profile (hand-spawned boss); it is judged by the seeded-boss scenario` + `ALT-BOSS-MULT A/B/C/D healthModifier=1.5 levelBossDpsCap=30 bossDpsCap=-1` + `ALT-BOSS-STUTTER-OK rows=4` + `ALT-BOSS-STUTTER-SUMMARY rows=4 worstP95Ms=18.188 worstMaxMs=139.939 worstDP95Ms=6.888`；逐端 `ALT-BOSS-STUTTER-ROW role=A p95=11.234 max=139.939 died=1 / B p95=18.188 max=95.448 died=0 / C p95=18.121 max=87.034 died=1 / D p95=9.028 max=63.29 died=1`。
- **构建与冻结（三采全等）**：`src f47ba14e5b22426c`（最后写盘 03:31:11 `EtgMultiplayerMod.cs`）、`tests 935925471d2961df`（最后写盘 03:27:22 `test_shots_class_gate.ps1`）；产物 md5 `7017d456073aeae0d12aac9c74de5af8`、sha256 `83df80758c5cdeb9aeead8ea84c13eda8c36b2fa36e3fea376b6ab9f97307a4d`、`protocol=64 recovery=6`；R4BinaryProbe 原文 `sha256=83DF80758C5CDEB9AEEAD8EA84C13EDA8C36B2FA36E3FEA376B6AB9F97307A4D` / `protocol=64` / `recovery=6` / `opsAccepted=True` / `requestAccepted=True`；候选 `build/candidates/r8-83df80758c5c-p64-128b52.json`（protocol=64 recovery=6 inputs=264；`make_candidate.ps1` 现已从源码取 recovery）。
- **R1/R3 截图与卡顿**：截图目录 `build/visual/visual-20260921-034845-917`（前缀 `r16`，14 轮全 4 窗，仅末轮 2 窗=游戏已在退出）；遮挡核对：已判读 `r16-034905-753-desktop.png`，四个 EtG 窗口 2×2 **完整可见、无前台遮挡**（右半屏终端未覆盖游戏窗口）；四画面一致性 ✅（同一 Gorgun 战斗瞬间：同房间（蓝水面/冰面）、同 boss、同型红弹幕、HUD 齐（P1–P4 血条/弹药/道具与枪槽）、底部同一分段 boss 血条且名字相同；各端视野因镜头跟人平移，属预期）。
  - 帧时（p95>50ms 告警 / >120ms 失败）：gorgun-arena A p95=13.94 max=102.77 | B p95=31.89 **max=123.42** | C p95=23.25 **max=142.64** | D p95=12.19 max=85.77；twins A 33.6/1678 | B 35.98/1836.6 | C 19.24/1977.81 | D 11.99/2052.08；twins-arena A 10.93/163.23 | B 18.07/168.38 | C 18.2/161.61 | D 9.05/66.31；cart 33.83/39.87/32.41/13.01（max≈1.7–2.0s）；environment 32.12/32.79/18.77/7.87（max≈1.5–1.8s）；shots 12.59/33.73/22.72/10.62（max=106.7/1803/1804/88）；altboss 31.65/33.12/18.9/9.64（max≈1.6–2.0s）。
  - 判读：**无任何端 p95>50ms（无告警）**；`>120ms` 只在 gorgun-arena 出现两条 max（B 123.42 / C 142.64），该档正是被 `GORGUN-LONGFRAME-FAIL` 判红；**第 15 轮那次 gorgun-arena B 的 55,174ms 单帧本轮未再现**。重跑 **0 次**（没有为求绿重跑任何档），旧轮产物未改写。

#### goop 读数与两条口径澄清

- **主判据达标（第 15 轮形态不存在）**：四端 `sh` **全 0**（第 15 轮为 `sh571` 三端同值 ⇒ 571→0）⇒ 旧代分片挤占接收端消除；且 `bparts==hs==236`（每个收到的分片都被收下）。第 15 轮那种"最新快照从未完整落地"的形态消失：两个 cut 的**逐 cut 日志三连全对**（`baseline 4` 主机 24 块 ↔ 客户端 `announced/verified 24`；`baseline 5` 主机 33 块 ↔ `announced/verified 33`、`applied 8671 cells`），客户端 `ic=8671` 与主机 `cells=8671` **逐字相同**；`rc57==ch57`（`bparts236` vs 主机 `pt240` ⇒ 4 个数据报在途丢失）。压力口径同比：第 15 轮 `gb=17:uc27:fbt18:dr45`、`od1743` ⇒ 第 16 轮 `gb=2:req2:cells8671:ch57:pt240/0`、`uc0:fbt5:dr53`、`od` {0,35,66,101}、主机 `lo` 末 `41778/6982f25`。
- **毒液/冰面**：`caustic=0.500,0.500,0.500` / `quad=FG_Reflection` 四端**仍逐字相等**（`refl=1 helper=1 boss=1` 一致；`src=` 按端 host/client，允许不同）。
- **口径澄清（防止后续误判）**：
  1. `bwhole/bmount/bmiss`（以及 `ex`）**在主机侧结构性为 0** —— 它们读的是只有接收端/安装器才会填的 `clientGoopBaselineParts`/安装路径（`Begin` 换 id 时也会清）⇒ **不能作主机侧判据**（主机 `bwhole=0` 不是缺陷；旧口径"每端 `bwhole`==主机块数"**是错的**）。
  2. 三端（B/C/D）12/13 那类非 0 值是**飞行途中取样**：`HandleGoopBaselineEnd` 把格子排进安装队列后立即 `clientGoopBaselineParts.Clear()`（`src/EtgMultiplayerGoopBaseline.cs:865`）再记 `verified:`（`:872`）⇒ **校验成功后三项必然归 0**，终值都是 `0/0/0`（第 16 轮 B `2/1/3`、C `3/2/5`、D `13/12/1` 只在飞行途中出现一次）。**可跨端比较的是累计对累计**：客户端 `rc`（=`goopBaselineChunksReceived += complete.Count`，`:834`）对主机 `ch`、客户端 `bparts` 对主机 `pt`。
  3. `ch` 是**跨 cut 累计**（第 16 轮 `ch57 = 24+33`）⇒ 不能与单个 cut 的块数直接比。
  4. **`:st` 不再是成功信号**：本修复把旧代分片**在发送端就丢弃** ⇒ 正常跑（含风暴跑）`:st` 也可以是 0（第 16 轮四端 `:st` 全 0，**与预告的"`:st` 变非 0"不符，如实报**）；它只在"网络里确实还飞着旧包"时非 0。**证明"作废生效"的是 `goopBaselineOutboxDropped`**（第 17 轮起在 `gb=` 里印成新键 `:bod`）。
  5. **"outbox 峰值 32.7 MB" 系误读**：`lo29747/3278f31` 是**收包侧**读数 —— `PumpReceive()` 末尾读 socket `PendingBytes`，= **累计 29,747 字节 / 单帧峰值 3,278 字节 / 31 帧有残留**（字段 `Mod.cs:3857-3859`，增量 `:4120-4129`，打印 `GoopBaseline.cs:1249`；它覆盖整个收包泵、非 goop 专属）。`build/next-round/ledger-fragments/GoopDesyncDiag.md` **已自我更正**。**发送侧**积压口径只有 `od`（与第 17 轮起的 `:opeak`），outbox 峰值/作废数不在 `gb=` 里。
- **op 通道闭合恒等式**：`skip == dup + gl + unk + gmm + gko + gx`，B/C/D 逐字闭合：**B `2607 = 2590+17`、C `2607 = 2595+12`、D `2607 = 2593+14`** ⇒ **没有任何未归因的 skip**（`unk/gmm/gko/gx` 本轮全 0；`gl` 为加载期 deferred `goopOpsDeferredWhileLoading`）。
  - ⇒ 客户端 `ops3932/1325:skip2607:dup2590:gap498:gl17:brs6:rr18` **不是"三分之一丢了"**：是"**3932 次投递、1325 次首次成功、其余为设计内重复拒绝**"（`dup` 占 99.3%，来源 `ApplyGoopOp` 的 `IsGoopOpApplied` 命中 ⇒ `goopReplayDuplicates`，`EtgMultiplayerGoop.cs:770-883`，`skipped++` 在 `:761`）。
  - `gap498` 的单位是 **op id 数**（`goopGapDetected += opId - nextExpected`，`EtgMultiplayerGoop.cs:704-712`）**且为上界**（同一洞重复计数会累加），不是"498 格毒"。终态 `ru0:rg0:rd0`。
  - `ClearGoopState` 会清 `goopUnresolvedOpIds`（`EtgMultiplayerGoop.cs:1193`，**唯一调用点 `Mod.cs:3265`**）⇒ 洞是**被丢**而非结算 ⇒ **列为候选 Ⅰ（暂缓，先测准）**：先上 per-epoch 归因，不在测不准的情况下改行为。
  - 另一条只读观察（未改）：客户端安装时清掉的本地 extras `ex` = 3679/3707/3509 而主机 `ex0` ⇒ 与 T06-01 同一种"客户端本地格子多于主机快照"的不对称，是下一轮首要取数入口之一。

#### 三批 src 落盘

- **批 A+C：死亡描述符/终端竞态宽限**（补丁 `build/next-round/patches/corpse-descriptor-grace.patch`，`+117/-16`、7 hunk；说明与本补丁验证记录见 `…corpse-descriptor-grace.md`）。
  - 落盘后 md5：`src/EtgMultiplayerMod.cs` = `bc8a97b854f46cc54e750f55b44a66ad`、`src/EtgMultiplayerWorld.cs` = `b23773aa58c18cf7236b34104e68eb24`。
  - 落地行号：`Mod.cs:2976/2980/3122/3238`（`HandleEnemyRemove` 改成 `BeginCorpseGrace(id, st)`、宽限中不再登记 3s 兜底 deadline、`TickEnemyGhosts` 客户端块后每帧 `ExpireCorpseGraces()`、楼层/会话复位追加 `corpseGraces.Clear()`）、`World.cs:84/95/101/113/127/870/906/916`（宽限常量/状态/计数与新方法、墓碑早退改为 `IsEnemyTombstoned(id) && !HasCorpseGrace(id)`、描述符解析后 `if (graced)` ⇒ `TakeCorpseGrace` + `ReplayEnemyDeathVisuals(state, d)`）。
  - 诊断键 `:tomb`(=`deathDescriptorsTombstoned`)/`:ddrop`(=`deathDescriptorsDropped`)/`:grace`(opened/resolved/expired)/`:disc`(=`enemyReplicasDiscarded`) 在 `Mod.cs:5456-5460`（此前 `tomb/ddrop/discard` **只增不打印** ⇒ "描述符晚到被埋葬"与"真的没来"在跑里是同一个 `miss`）。
  - 语义边界：宽限 1.5s 内复制体**已死**（不在 `enemyStates`、不再被快照驱动、伤害已记），只保留"尚未播出的死亡" ⇒ 表现为**晚一点的死亡动画**，不是"不死的活体"。
  - **counter-preserving**（刻意）：`deathCausePoisonedReceived` 等既有计数**照常走**（夹具 `tests/TestDungeonEffectsCases.cs:3875/3900` 真读它且有一档在等它变化 ⇒ 早退 `continue` 会静默改掉一个已修好的用例）。
- **批 Ⅱ+Ⅲ：per-epoch 归因诊断**（口径见 `GoopDesyncDiag.md` §8.2）。落盘后 md5：`src/EtgMultiplayerGoop.cs` = `57e4633bfa2076c50e3a90c31072228a`、`src/EtgMultiplayerMod.cs` = `c186e4b338eb2072aaa990febbe0cf0d`、`src/EtgMultiplayerGoopBaseline.cs` = `3a24a6261aca777640f8defc896b21f5`、`src/EtgMultiplayerWorld.cs` = `b23773aa58c18cf7236b34104e68eb24`（同上）。
  - 术语：**epoch = 一次 `ClearGoopState()`**（楼层/会话切换）。
  - 新键（`gp=` 尾部，`EtgMultiplayerGoop.cs:1297-1313`）：`:epn`(序号)、`:eps`(本 epoch 主机 stamps)、`:epr`(收到)、`:epa`(应用成功)、`:epk`(skip)、`:epd`(dup)、`:epw`(加载期 deferred)、`:epg`(**本 epoch gap**)、`:epl<peak>f<frames>`(**本 epoch 收包侧峰值字节/有残留帧数**)、`:eplast<a>/<b>/<c>`(刚结束的 epoch 的 stamps/applied/gap)；`gb=` 也带 `:epn`（`EtgMultiplayerGoopBaseline.cs:1241`）。
  - 口径：所有 `:ep*` = **累计 − epoch 起点**（起点在 `ClearGoopState` 记录；`goopGapDetected` 是 `ulong`，快照同为 `ulong`）。`:epl` 与全局 `:lo` 是**同一测量点**（`PumpReceive()` 末尾读 socket `PendingBytes`，`Mod.cs:4127-4133`；按 epoch 取峰值的新字段 `pumpLeftoverEpochPeak` 在 `Mod.cs:3860-3862`）⇒ **`:epg` 可与 `:epl` 同行判断"gap 是否随收包溢出增长"**（Ⅲ 并入 Ⅱ）。读法：同一 `:epn` 的两条取样直接相减；`:eplast` 用来回答"洞是真丢，还是被 epoch 切换的 `goopUnresolvedOpIds.Clear()` 丢掉"。
- **`:opeak`/`:bod`**：`gb=` 新增 `:opeak`(=`goopBaselineOutboxPeak`) 与 `:bod`(=`goopBaselineOutboxDropped`)（`src/EtgMultiplayerGoopBaseline.cs:1281-1285`），使每轮（含 boss 档）都能比"发送侧积压峰值/被作废包数"，不必只在 T06-01 夹具行里读到。
- 三次离线 `csc -langversion:5` 均 **`CHECK-BUILD-OK files=109`、0 error / 32 warning**（直方图 `CS0649×11 CS0169×10 CS0414×4 CS0162×3 CS0168×2 CS1717×1 CS0108×1`）；两个改动文件括号深度逐行扫描末值 0、无负值。

#### tests 第 17 轮批

- **① goop 口径修正**（只改 `tests/`）：`poison-death-*` 行里的 `goopCells` ⇒ `goopRef=<n>(ref-only)`，并在原位写明"**时点不可比**"（B 是 `corpse` 等满 8s 超时后才写读数、A/C/D 秒到即写，而毒地面会衰减）。**两条真断言未动**（`corpse != null`、`corpseTint` 差 ≤0.12）——那是用户看到的缺陷。文件：`tests/TestDungeonEffectsCases.cs`（`DeathTintProbe`）。
- **② `P5-21②d-2` 门锁"任一人解锁即对全队开启"**（产品挂点 `src/EtgMultiplayerDoorLock.cs` 已存在）：夹具新增 `RunDoorLockPhase()`（`tests/TestDungeonEffectsCases.cs`，挂在 `T10-01` 奖励房用例里）驱动**完整客户端链路**（B 端本机玩家先拿钥匙、按一次原生 `Interact(PlayerController)` ⇒ 上行 ⇒ 主机应用 ⇒ 四端都开）。候选：`InteractableLock`（`lockMode==NORMAL`，lock-a-door）优先，其次 `DungeonDoorController`（`isLocked && !lockIsBusted`）；**出口门不算**。五条判据（全部可机械判红/绿）：① 四端解析到**同一把**门（身份戳逐字相同）且**都读到 locked**（前提控制 ⇒ 防假绿）；② 主机侧用**产品自己的** `TryCoopPosition` 确认"它眼里 B 已在门旁"（否则 `ApplyDoorLockRequest` 按 `DoorLockInteractRange` 拒绝——那是夹具站位问题）；③ 解锁后**四端各自那扇门**都必须是开的；④ 只有开门者扣一把钥匙（B `-1`、其余端不变，`doorLockKeysCharged` 只在 B 为 1）；⑤ B 不得走 `doorLockFallbacks`（证明走的是权威链路）且主机 `doorLockRejects==0`。**环境缺口**：无"锁着且可开的钥匙门"时记具名 `R1-DOOR-LOCK-NO-LOCKED-DOOR`（不算通过、也不是产品红）。查证：T10 房间 JSON 目前**只有出口门**（而出口门不算）⇒ **第 17 轮那一档预计落到缺口分支，报告里必须照实说**。目录条目同步：`tests/TestCaseCatalog.cs` 的 `T10-01`（断言/资产/观测字段加上门锁，去掉"waits on P5-21 (1)"旧注）。
- **③ `-CaseSet implemented` 契约**：夹具侧 `TestCaseCatalog.Select` 早已实现（F.49），本轮补**合同与文档**。`tests/R1FixtureContractTests.cs` 新增 `selection` 组（离线 `tests/test_r1_contracts.ps1` 执行）**8 条契约**：全量=已实现数、草稿被过滤、单房间=该房间已实现子集、`RoomSet ∩ implemented`、与 token 组合**具名**拒绝、草稿房报 `IMPLEMENTED_EMPTY`、live 模式"要么同集要么具名拒绝（reset policy）"、**绝不静默子集** ⇒ **`TOTAL PASS 222/222`**。顺带修一个诊断顺序缺陷：`TestCaseCatalog` 里"selector of its own"规则被 `SelectionTokens` 的通用错误抢先（`implemented,T10-01` 原报 `unknown/duplicate selector: implemented`），已把**具体规则提前**。`tests/test_r1_runner_contracts.ps1` 新增 **3 个 runner 探针**（`implemented` 档必须选到 >0 且无草稿、组合 token 必须 INVALID、计数 6→9）——**本轮未执行**（它会在 `build/four-player/**` 下建目录，批次纪律禁止；第 17 轮跑）。`docs/r1-test-authoring.md`：CaseSet 一节 + 用法示例补 `implemented`。
- **④ `tests/EnemyVisualRuntimeTests.cs` 离线接门**：那份 in-process 套件随 `run_runtime_smoke.ps1`（第 12 轮）废弃后**没有任何门执行它**。本轮新增 `tests/EnemyVisualContractCases.cs` + `tests/test_enemyvisual_contracts.ps1`（离线、csc、无 Unity/无游戏）：门**从 `src/EtgMultiplayerMod.cs` 现场解析** wire 布局（`pkt[off+6] = (flip?1:0)|(hittable?2:0)|(visible?4:0)`、`s.hittable=(flags&2)!=0`、`(flags & ~7)!=0`、记录 16 字节/flags@6/seq@10），再把解析出的位值喂给 **20 条用例**（8 位组合往返、R12 矩阵（flag 2=可碰撞、4=被画，逐字沿用 orphan 文件字面量）、保留位拒绝、"renderer 与 hitbox 独立"、flip 正交、夹具 `EnemySnapshotFlags` 的 16 字节寻址与产品写入一致、"换位后矩阵必须破"的反例）；另加**产品源断言**：`body.CollideWithOthers = st.hittable;`、`sprite.renderer.enabled = state.visible;` 两个应用点必须在，且全 `src/` 里 `behaviorSpeculator.enabled = true` / `spriteAnimator.enabled = true` **命中数为 0**（"副本不重启原生 AI/动画"）。红能力：**突变控制** —— 两个可视位对调后重跑必须失败（实测 **`MUTANT failures=3`**）⇒ 否则门报 `ENEMYVISUAL-RED-CAPABILITY-MISSING` 并红。实测 `ENEMYVISUAL-CASES failures=0`、`ENEMYVISUAL failures=0`（20/20）。**明确未复活**：orphan 里"活体 `AIActor` 上按包序驱动 sprite/collider"那半截（需 Unity/BepInEx 与私有反射）；alive-set 那半截仍由 `tests/test_aliveset_contracts.ps1` 覆盖 ✓。
- **⑤ goop 终态取数**（对应 `GoopDesyncDiag.md` §8.3 的需求清单）：`tests/FourPlayerBossCasesScenario.cs` 新增 `BossCaseArenaGoopDetail()`，挂在 `twins-arena` 与 `gorgun-arena` 两个真场地档的战斗结束之后：每端一行读数（按**字段名**读，含 `ic/fin/fins/kc/blk/ex` + 主机 `rd` + per-epoch `epn/eps/epa/epg/epl`）+ `ScenarioOracle.GoopDetailCells(arenaRoom)` 落 `<run>/<role>/arena-goop-detail-<role>.txt`（首行读数、其后每行一格；同一进程跑第二个 arena 档时改用 `<case>-arena-goop-detail-<role>.txt`，因为 `WriteOnce` 对已存在证据会抛）。新观测 **`CROSS-END-AGREE kind=goop-detail`**：四端两两对称差的最大值 + `fin` 量级 + 主机 `cells/ch` + 每个端点的 epoch 计数**同一行**；判据 **`maxSymDiff ≤ 18`**（"两端各差 ≤9"）且 `fin` 同量级（max ≤ 10×min —— "一端几乎无绿"过不去），失败经 `CheckProduct` ⇒ runner 的 `RESULT: … failures=0` 门会红。**假绿防护**：读数依赖的 **20 个产品字段名**任缺一个 ⇒ 具名 `PRODUCT-FAIL … missing=<字段>`（不许"全 0 所以一致"）。**未执行**：两个 arena 档要跑 real 游戏（第 17 轮统一跑），本轮只做离线编译自检。
- **第 16 轮 `tests/` 批的离线自检读数（同一写手，供核对）**：`FIXTURE-COMPILE exit=0`（新增诊断 0）；ParseFile errors=0（`run_four_player.ps1` / `test_shots_class_gate.ps1` / `test_bosscase_gates.ps1` / `summarize_altboss_stutter.ps1` / `test_trap_suppression_contract.ps1`）；`run_four_player.ps1` 括号深度 final=0；`SHOTS-GATE 46/0`；`BOSSCASE-GATES 50/0`；规则反例 30/30（变异 ⇒ 2 FAILED/28）。两个 runner 探针脚本本轮**未跑**。

#### 本轮裁定

- **A+C 批准**（死亡描述符宽限 + 诊断），附加条件（坑）：**counter-preserving** —— `deathCausePoisonedReceived` 等计数**照常走**，不得因宽限早退而静默改变既有计数。
- **候选 Ⅰ 暂缓**（`ClearGoopState` 的洞集合不改）；**Ⅱ+Ⅲ 批准**（per-epoch 归因 + 收包侧峰值，先测准再动行为）。
- **T10 资产加锁批准**（房间 JSON 里加"锁着且可开的钥匙门"），硬要求：**不得扰动既有 T10-01 绿点**。
- **gorgun 长帧门与"护甲清屏"判据保留**，待**第 17 轮复现**后定论（第 16 轮 `field-wipe events=1 over 25s` 与 `GORGUN-LONGFRAME-FAIL B 2.63%` 均保留原判据，不放宽）。

#### 仍无法验

- **goop 终态地形**：`ic` vs 主机 `cells` 第 16 轮虽逐字相等（8671），但**四端 `fin/fins` 与 `goop-detail` 从未取到**；`CROSS-END-AGREE kind=goop-detail`（`maxSymDiff ≤ 18`）**未跑过**。
- **门锁正常路径**：T10 无"锁着且可开的钥匙门" ⇒ 第 17 轮预计仍落 `R1-DOOR-LOCK-NO-LOCKED-DOOR` 缺口，正常解锁链路（判据 ①–⑤）**尚无实跑证据**。
- **`-CaseSet implemented` 的 3 个 runner 探针**：本轮未执行（会在 `build/four-player/**` 下建目录）。
- **`dedx` 新计数**（`:tomb/:ddrop/:grace/:disc`）：A+C 落盘后**未跑** ⇒ "描述符晚到被埋葬"vs"真丢"的区分尚无实跑读数。
- **per-epoch 归因**（`:ep*/:eplast`）：无实跑读数 ⇒ 候选 Ⅰ 的"洞是真丢还是被 epoch 清掉"**尚未定论**（这正是Ⅰ暂缓的理由）。
- **environment 主机端** `found=0 nearestUnits=none`（candidates=119，而 B/C/D 均 `found=1`）：是夹具解析口径还是产品端环境同步缺陷 —— **未定**（`ENV-RESOLVE` 缺口行已备好）。
- 第 16 轮 `SHOT-LIFE-FAIL` 的**逐条 `SHOT-LIFE-RED` 原文**未从 `20260921-035606-944` 逐条取（只拿到门级摘要）；gorgun-arena B/C 的 123/142ms 长帧与 twins/cart/environment/altboss 的 1.6–2.1s 长帧**是否要当门禁**未裁定（现只有 gorgun-arena 自带 LONGFRAME 门）。

### F.164 第 17 轮（含重跑）与四项夹具收口（2026-09-21）

> 素材（只读）：第 17 轮重跑报告 `agent://DeployAndVerifyRound3`（`round: 17（已执行完你授权的重跑）`；§0 冻结与构建 / §1 T06-01 / §2 T10-01 / §3 twins-arena / §4 twins / §5 cart / §6 environment / §7 shots / §8 altboss / §9 基建与夹具缺口 / §10 长帧与 lo 读数 / §11 离线门 / §12 截图 / §13 flake 与纪律 / §14 §0.5 回填材料 / §15 待裁定）；长帧只读定性 `agent://GorgunLagPrep`；`build/next-round/ledger-fragments/ShotsFixtureWeapons.md`（第 18 轮前修复四节 ①–④ + 第 18 轮追加的长帧口径 + PS 陷阱）；跑根产物 `build/four-player/r1-20260921-042721-090/*_T06-01_1_case_all-poison-death-{A,B,C,D}.txt` 与各跑根的 `stutter-summary.csv` / `*/result.log`。**本节只追加，未改任何既有行**；下述读数除明确标注"报告/素材"者外，均由本条目作者**逐字复核过磁盘产物**（跑根 txt、`result.log`、`stutter-summary.csv`、`build/candidates/*.json`、runner 的 `*.out`）。

#### 首跑停手与重跑冻结

- **首跑停手（`tests/` 漂移）**：profile 铸于 ~04:17:40，随后写手在 04:19:16–04:20:18 写了 4 个 `tests/` 文件 ⇒ T10-01 的**首次尝试**跑根 `r1-20260921-042048-566` 判 `R1_INVALID INVALID candidate input differs: multiplayer_mod/tests/TestDungeonAssets.cs`（原文见 `build/_r17_t10.out:2`，随之 `R1_RESULT infra=INVALID product=NOT_RUN protected=True` 见 `:3`；该跑根下**没有任何 `*/result.log`** ⇒ 用例未执行即停）。
- 同一批首跑的 T06-01（`r1-20260921-041742-399`）四端其实 `infra=PASS product=PASS`（85/84/87/86、0 失败），但批级仍是 `R1_RESULT infra=INVALID product=PASS`（`build/_r17_t06.out:11`）——**该行的原因行没有留在捕获的 stdout 里**（对比 T10 那条是明写的）⇒ 记为存疑点（见"仍无法验"）。
- gorgun-arena 首跑 `20260921-042049-608` 的 A 端抛 `FAIL scenario exception: System.IO.FileNotFoundException: Could not find file "…\20260921-042049-608\A\gorgun-arena-arena-goop-detail-A.txt"`（新 `arena-goop-detail` 产物还没落盘）。
- ⇒ 本轮"树在编辑中"，按机器级理由**授权重启冻结 + 重铸 profile**后重跑。
- **重跑冻结（四采 ~90 秒全等）**：src `b4a7adb73c554d3a`（最后写盘 04:08:36）、tests `62400a6970229b81`（最后写盘 04:20:18）；产物 md5 `f21ae4bfc5b3f73faf9d5589edecfa1d`、sha256 `db91068b063ddaf2e0551673c24e8968abc2214620b06328682030a45ef3b7f3`；R4BinaryProbe `sha256=DB91068B063DDAF2E0551673C24E8968ABC2214620B06328682030A45EF3B7F3` / `protocol=64` / `recovery=6` / `opsAccepted=True` / `requestAccepted=True`；候选 `build/candidates/r8-db91068b063d-p64-13bde8.json`（复核该文件：`protocol:64`、`recovery:6`、`inputs` 266 项、`productSha256` 与上式逐字相同、`note: round17b: re-mint after T10 lock-in; six scenarios + T10-01`）。

#### T06-01（含 poison-death 四端逐字与 dedx 新键）

- 重跑跑根 `r1-20260921-042721-090`：四端 `infra=PASS product=PASS`，A 85/85、B 84/84、C 87/87、D 86/86，**全 failures=0**；批级 `R1_RESULT infra=PASS product=PASS protected=True`（`build/_r17b_T06-01.out:11-15`，逐字如 `RESULT role=A infra=PASS product=PASS checks=85 failures=0`）⇒ **上轮 B 端两条 `PRODUCT-FAIL` 已转 PASS**。
- 尸体描述符判据（四端同一批原文）：`PRODUCT-PASS all four ends hold a corpse for the fresh death`；`PRODUCT-PASS a teammate's local corpse kick is reflected on every end on A/B/C/D (spread=0.062)`；`PRODUCT-PASS the corpse's position converges across the four ends on A/B/C/D (spread=0.031)`；`PRODUCT-PASS every death particle the authority produced is presented on A/B/C/D (normal, missing=0[])`、`(fire, missing=0[])`、`(poison, missing=0[])`；`PRODUCT-PASS every end published its poison-death reading`。
  - **口径纠正（报告 vs 磁盘）**：报告 §1 写 `spread=0.039` —— 该值是**首跑** `r1-20260921-041742-399` 的读数（复核：该跑根四端 `spread=0.013` 与 `spread=0.039` 两条）；重跑 `r1-20260921-042721-090` 实测是**踢出位移 `spread=0.062`** 与**位置收敛 `spread=0.031`**。⇒ 台账取重跑实测值。
- **`poison-death` 四端逐字**（跑根路径 `build/four-player/r1-20260921-042721-090/r1-20260921-042721-090_T06-01_1_case_all-poison-death-<role>.txt`；四份 `cat` 复核**逐字相同**）：
  - `status=1 corpse=1 corpseTint=0.00,1.00,0.40,1.00 goopRef=419(ref-only)`
  - ⇒ "四端尸检读数逐字一致"从此可**直接 `cat`/`diff` 四个文件**验证，不必再从夹具 PASS 行反推（即第 18 轮前修复 ② 的 role-scoped 稳定名要求）。
- **`dedx=` 四端（含新键 `:tomb/:ddrop/:grace/:disc`）**：位置在 mod `[diag]` 行的 `hh=…` 段**之后**（例：`…hh=recv0:none0:floor0:gone0:dead0:noCol0:unk0:nosess0 dedx=sent0:ns0:res0:…`，故 `grep -n "dedx=" <role>/player.log` 直接命中）。**末次**取样逐字：
  - A：`dedx=sent21:ns9:res98:rdef0:edr0:app0:miss0:lgc0:dir0:ang0:pend0:tomb0:ddrop0:grace0/0/0:disc0:res98`
  - B：`dedx=sent0:ns9:res0:rdef0:edr0:app21:miss1:lgc0:dir0:ang21:pend0:tomb111:ddrop0:grace1/0/1:disc1:res0`
  - C：`dedx=sent0:ns6:res0:rdef0:edr0:app21:miss1:lgc0:dir0:ang21:pend0:tomb116:ddrop0:grace1/0/1:disc1:res0`
  - D：`dedx=sent0:ns2:res0:rdef0:edr0:app21:miss1:lgc0:dir0:ang21:pend0:tomb116:ddrop0:grace1/0/1:disc1:res0`
  - 判据：**`miss==0 ⇒ disc==0` 成立**（A 端 `miss0`/`disc0`）；但 **`miss→0` 只有 A 端成立**，三端仍 `miss1`（`tomb` 大量 ⇒ 宽限确实在工作，`grace` 有解析 `1/0/1`）。
  - **口径纠正（报告 vs 磁盘）**：报告 §1 给 C/D 的 `tomb96` 是**倒数第二条**取样（同跑内 `tomb96`→`tomb116` 的末次跳变）；台账取**末次**（B `tomb111`、C/D `tomb116`）。
- 卡顿（R3）：`r1-20260921-042721-090/stutter-summary.csv` 逐端 p95 = A 10.41 / B 17.93 / C 18.43 / D 8.18（max 985.96 / 89.62 / 84.74 / 66.81）。**口径纠正**：报告 §10 里 T06-01 那一行（A 11.16 / B 18.06 / C 18.6 / D 8.22）实为**首跑** `r1-20260921-041742-399` 的 `STUTTER` 行（复核该 stdout `:16-19` 逐字相同）⇒ 台账按**跑根**对齐。

#### T10-01 infra=INVALID 真因与回退

- 重跑跑根 `r1-20260921-042937-928`：四端 `infra=INVALID product=PASS checks=3 failures=0`（`RESULT role=A/B/C/D infra=INVALID product=PASS checks=3 failures=0`），批级 `R1_RESULT infra=INVALID product=PASS protected=True`；**输出里没有任何 `R1_INVALID <原因>` 行**（与漂移那次明写不同）。
- **真因（门锁资产路线）**：只读 `build/four-player/r1-20260921-042937-928/A/result.log:67-71` 逐字 —— `FAIL T10-01/Execute exception: System.IO.InvalidDataException: R1 native InteractableLock prefab missing (scanned 1788 prototypes)`，栈 `at TestDungeonAssets.ResolvePlaceable (.Placeable item)` ← `at TestDungeonFactory.MaterializeAuthoredLock (System.String roomId)` ← `at FourPlayerScenario+<RunDoorLockPhase>d__ab4.MoveNext ()`；紧接 `CASE-RESULT T10-01 infra=INVALID product=PASS`（`:75`）。⇒ **门锁相在记任何日志之前就抛**，所以既没有正常路径行、也没有具名缺口行（全跑 `grep DOOR-LOCK` **零命中**）⇒ `infra=INVALID` 来自"夹具异常"这条 infra 类，**与 protected-input 比对无关**（T10 资产不在 protected 列表里）。
- **回退（裁定见下节）**：`tests/assets/test-dungeon/T10.room.json` 与 `rooms.manifest.json` 的 T10 hash **逐字节还原**（回到 `3D08982B9F0394DCBD08CC6FB20D6C4950C758B6C63A1D283DC2A6F73BD8627A`，程序化核对通过）；`TestDungeonSchema` 的 `lock` 词表、`TestDungeonAssets` 的跳过/prefab 分支、`TestDungeonFactory.MaterializeAuthoredLock`、`T10-01` 目录条目里的 `InteractableLock` 资产声明一并撤掉；`RunDoorLockPhase` **保留**（缺口语义照旧：环境里没有可开的钥匙门时记具名 `R1-DOOR-LOCK-NO-LOCKED-DOOR`），方法注释写明"这条资产路线试过、为何失败、不要再重试"。
- 该档卡顿（R3）：`stutter-summary.csv` p95 A 33.63 / B 34.94 / C 32.8 / D 9.68（max 1491.87 / 1836.59 / 1847.14 / 2130.89）——p95 全 <50ms，但 A/B/C 的 max 已 1.5~2.1s（与 twins/cart/environment 同型，见长帧节）。

#### twins-arena / twins / cart / environment

- **twins-arena `20260921-043112-532`：红**。A 39/40、B/C/D 各 36/37，各 `failures=1`；四端失败同形（**纯夹具 bug**）：`FAIL scenario exception: System.IO.FileNotFoundException: Could not find file "…\20260921-043112-532\<role>\twins-arena-arena-goop-detail-<role>.txt"`；门原文 `TWINS-FRAMES-ABSOLUTE-FAIL B spent 2.29% of its combat frames over 33 ms (27 of 1178).`（`FOUR-PLAYER-GATE-FAIL TWINS-FRAMES-ABSOLUTE-FAIL :: …`）。
  - 验证者自读磁盘真产物（`…\<role>\arena-goop-detail-<role>.txt`，复核存在且非空）：A `ic=0 fin=0 fins=0 kc=0 blk=0 ex=0 rd=0 cells=0 ch=0 epn=1 eps=477 epa=0 epg=0 epl=1690f23`；B `…epn=1 eps=0 epa=477 epg=0 epl=9665f29`；C `…epl=10199f27`；D `…epl=5706f25` ⇒ **`fin=0` 四端相同**、主机 `eps=477` vs 三端 `epa=477`（**全部应用**）⇒ **终态一致**；`epl` 只是每端收包侧峰值哈希，不构成分歧。
  - 绿：`BOSSCASE-PLATEAU-PASS case=twins-arena peer=B/C/D detail=plateauRun=3 hostRaw=0/00000000 peerRaw=0/00000000`。
- **twins（召唤档）`20260921-043343-205`：PASS** ✅（A 23/23、B/C/D 各 20/20，全 `failures=0`；`FOUR-PLAYER-PASS …\four-player\20260921-043343-205`）。
- **cart `20260921-043503-705`：红**。A 65/66、B 61/62、C 57/58、D 55/56，各 `failures=1`。**逐端分流（本条目复核）**：新 crush 判据**只在 D 端红** —— `PRODUCT-FAIL` / `FAIL cart crush: the same near enemy is inside the radius for the passenger too (2.779367 <= 2.5)`（`20260921-043503-705/D/result.log:113-114`；同端读数 `CART-CRUSH armed role=D slot=3 driving=0 localRole=2 nearDistance=2.779367 farDistance=18.895916 range=2.5`）；A/B/C 的 crush 判据全绿（A `nearDistance=2.057997`、C `PRODUCT-PASS cart crush: the same near enemy is inside the radius for the passenger too (2.44344687 <= 2.5)`），它们的唯一失败是**栅栏超时** `FAIL timeout: cart-crush-done four ends connections=2 remotes=2 ghosts=2`（A）/ `connections=1 remotes=2 ghosts=2`（B、C）⇒ 报告 §5 的 `connections=1/2` 即此（A=2、B/C=1；**D 未超时**）。
  - 主机侧链路其实全绿：A `PASS cart-crush-fired four ends`、`PRODUCT-PASS cart crush: the landed hit is credited to the client that drove the cart (attributed slot=1)`、`PRODUCT-PASS cart crush: the authoritative enemy really lost health from the client's crush (23.7 -> 0)` ⇒ 真因是**近敌站位距离在 D 端量到 2.779 > 半径 2.5**（产品/夹具待第 18 轮区分，见裁定）。
  - 三条 `VERIFIED cart:` 仍在（`build/_r17b_cart.out:73-75`）：同车 `key=998685691`；三乘客满油门 `peak=0 moved=0` 而司机自身输入驱动（`peak=1.92722106 moved=0.125`）；司机离席交最早乘客。⇒ 本轮新红的**只是新加的 crush 判据**。
  - 卡顿（R3）：p95 A 9.52 / B 33.51 / C 18.38 / D 13.14（max 74.51 / 1856.39 / 1852.65 / 2039.17）。
- **environment `20260921-043630-906`：红**。A 66/67、B 63/64、C 62/63、D 62/63，各 `failures=1`；`FOUR-PLAYER-GATE-FAIL Environment :: Environment participants disagree on slots, layout or seed.`；首条失败原文 `FAIL every process resolves the requested breakable (target=(151,34) candidates=118, nearestLIVE=none; the product's own fallback radius is 3 units and it only accepts a live (enabled, !IsBroken) instance)`，同跑 `ENV-RESOLVE role=A target=(151,34) candidates=118 found=0 nearestUnits=none`（`A/result.log:89-90`），而 B/C/D 能 `found=1`（报告 §6：`nearestUnits=0/0/1.414`）；另 `FAIL timeout: environment-break-target-resolved four players connections=0 remotes=0 ghosts=0` ⇒ **主机 A 端解析不到活体**：夹具口径还是产品环境同步缺陷**未定**。
  - 卡顿（R3）：p95 A 32.06 / B 32.78 / C 18.78 / D 7.8（max 1462.98 / 1828.93 / 1829.89 / 59.24）。
- **另两档（报告 §7–§8；不在本节四档收口范围内，一并如实记账）**：
  - shots `20260921-043850-332`：A 154/155、B/C/D 各 155/156，各 `failures=1` ⇒ **gates=4（3 × `SHOTS-CLASS-FAIL` + 1 × `SHOT-LIFE-FAIL`）**。类判原文：`SHOTS-CLASS-FAIL stage=3 slot=1 entry=secondary:in-flight gun=503 name=Bullet_Gun route=predicate class=secondary frames=9 rply=0 seen from A is RED(no-replica) (shared=0 moving=0 … samples=0 observedMs=0 onScreen=0 renderer=0 presented=0)`；`SHOTS-CLASS-FAIL stage=4 slot=1 entry=summon:bee gun=14 name=Beehive route=predicate class=summon frames=5 rply=0 … RED(no-replica) (samples=0 observedMs=0 onScreen=0 …)`；`SHOTS-CLASS-FAIL stage=4 slot=3 entry=summon:foreign-owner gun=-1 name= route= class=summon frames=0 rply=0 scanned no live projectile, so its declared gap is vacuous.`；寿命维度 `SHOT-LIFE-FAIL reasons=2 cells=45 eligible=17`。绿：beam 四类 `verdict=GREEN receivers=3 gaps=0`；BSG `route=id` 绿。卡顿 p95 A 12.29 / B 33.86 / C 20.22 / D 10.41（max 118.28 / 1801.63 / 1838.7 / 101.47）。
  - altboss `20260921-044016-993`：A 17/17、B 13/14、C 14/14、D 14/14 ⇒ **红 roles=1、0 gate**；B 的失败 `FAIL timeout: the alternate boss dies on every end connections=0 remotes=0 ghosts=0` 由 `ALT-BOSS-STUTTER-SESSION-LOST role=B died=0 peers=0 remotes=0 (…)` 记账（不冒充产品死判据）；上轮口径已生效 ✅：`ALT-BOSS-MULT-SCOPE-GAP the x2 boss DPS cap is unmeasurable in this profile (hand-spawned boss); it is judged by the seeded-boss scenario`，`BOSS-DPSCAP-NOT-RUN` 已消失；`ALT-BOSS-STUTTER-SUMMARY rows=4 worstP95Ms=18.358 worstMaxMs=145.917 worstDP95Ms=6.785`。卡顿 p95 A 27.53 / B 32.45 / C 18.94 / D 9.92（max 3913.77 / 1783.2 / 1905.29 / 1998.58）。
- **R1/R3 截图与四画面一致性**（报告 §12，按常驻规则入账）：目录 `build/visual/visual-20260921-042151-798`（r17，gorgun-arena）、`build/visual/visual-20260921-043206-167`（r17b，twins-arena），对比用 `build/visual/visual-20260921-034845-917`（r16）；已判读 `r17-042209-346-desktop.png` 与 `r17b-043222-298-desktop.png` ⇒ **四个 EtG 窗口 2×2 完整可见、无前台遮挡**；四画面一致性：r17 四个 Gorgun 战斗帧（同 boss 名/同分段血条、同型密集红弹幕、同房间蓝白冰与水面、HUD 齐）、r17b 四个双子战斗帧（同 boss 名、同血量条、同场地、两侧两只双子可见）；各端弹药/血量因角色不同属预期。

#### 长帧假红的定性（pacing 量子化）

- 只读定性（`agent://GorgunLagPrep`，三轮交叉、跨 gorgun-arena / twins-arena 稳定复现）：四端 pacing 设置**逐字相同**（`BOSS-CASE-CAP stage=start targetFrameRate=30 vSyncCount=1`，case 结束回读仍 `30/1`），实测却分两带 —— **B/C `p50≈16.3ms`（fps 57~58.5）vs A/D `p50≈9.6~11.6ms`（fps 81~101）**；同一战斗段（四端都是 ~23.0–23.7s）里 B/C 只产出 ~1440 帧而 A/D 2154/2395 ⇒ **B/C 是"帧率减半"，不是"坏帧更多"**。
- ⇒ 绝对 `>33ms` 占比本质是 **present 量子化计数**（p50=16.3ms 的端掉一个量子就是 33.4ms；p50=10ms 的端同样的绝对损耗只到 ~27ms），**不是产品缺陷**，也不该按"我们的负载"判红。
- 属于我们代码的份额 ≈0：B 全程 5853 帧 `netStalls=1`（A=0）；B `stalls50=58` = 31 descheduled + 4 GC + 22 other + **1 ours**（**之和逐字相等**）。真实的次因很小：`plugin p95` B 11.5 / p99 23.0 vs A 7.0 / 12.5，其中可解释部分是半帧率下收包路径每帧包量翻倍（战斗窗口 `net/帧` B≈0.61ms vs A≈0.27ms）。
- ⇒ 建议顺序：**先改口径**（pacing 归一化 + 保留 `netStalls==0` 硬门 + 四端 p50 同带时才启用绝对门），**再强制夹具 pacing 一致**（每测量窗口统一 vSync/targetFrameRate 并把实测 p50 与目标一并写进窗表），**最后才考虑 src**（定性前找不到任何每帧分配/GC 缺陷的证据）。

#### 四项 tests 收口与 PS 陷阱

- ① **`arena-goop-detail` 写/读路径拆分**（纯夹具 bug，已修）：写端 `BossCaseGoopDetailWritePath`（规范名先占；同一进程第二个 arena 档才退到 `<case>-` 前缀名）、读端 `BossCaseGoopDetailReadPath`（**规范名优先**，其次带前缀名）；读端不再用会抛的 `File.ReadAllLines`：文件缺失或为空 ⇒ 具名 `Check(false, …)` 后 `yield break`（夹具侧失败，而不是 scenario exception）。**判据一条没放松**：`maxSymDiff ≤ 18`、`fin` 同量级（max ≤ 10×min）、20 个字段名的假绿防护原样保留。
- ② **`poison-death` 追加 role-scoped 稳定名**：`DeathTintProbe` 现在**同时**写 `<run>/<role>/poison-death-<role>.txt`（内容与 case-scoped 那份相同；后者仍是 `WaitForProduct`/`observations` 用的证据）⇒ 落盘后可直接 `cat`/`diff` 验"四端逐字相同"（见本条目 T06-01 节的四份原文）。
- ③ **门锁资产路线回退**（详见 T10-01 节）：`T10.room.json` 与 `rooms.manifest.json` 的 T10 hash 逐字节还原 `3D08982B…`；`RunDoorLockPhase` 保留为**只记具名缺口**（`R1-DOOR-LOCK-NO-LOCKED-DOOR`）。
- ④ **长帧判据换 `Get-PacedLongFrameVerdict`**（runner 可被自测套件提取的纯函数；TWINS 与 GORGUN 两处绝对门都换成它）：① `netStalls==0` 硬门（不变）；② 四端 p50 同带（`max/min ≤ 1.3`）时才判 `over2q/frames ≤ 5%`（依据：B 实测 2.6% 有 ~2× 余量），同带下再保留 `p95 ≤ 33ms` / `p99 ≤ 50ms`；③ 不同带 ⇒ 具名 `…-LONGFRAME-SKEW p50A=… ratio=…` 记账、**不判红**；④ 跨端对照项改用归一化份额（`dOver2q`）；`capMode` 不一致仍走硬门。`GORGUN-FRAMES`/`TWINS-FRAMES` 行新增 `p50Ms`/`over2q`/`netStalls` 三列；夹具侧帧统计新增 `over2q`（>2× 本窗口 p50 的帧数）与 `netStalls`（本窗口 `perfStallsAttributed` 增量）。文档 `docs/r1-test-authoring.md` 新增 **§7.1**「帧时判据：为什么不能用绝对 `33ms`」+ p50 分组表。
- **纪律读数（第 17 轮，写手侧自检）**：`FIXTURE-COMPILE exit=0`；`test_r1_contracts.ps1` **`TOTAL PASS 222/222`**；`test_bossecase_gates.ps1` **`BOSSCASE-GATES 54 cases OK, 0 mismatched`**（含正例 `frames-over33-without-over2q-passes` ＝ 本轮 B 端那条假红的正例）；ParseFile errors=0、`run_four_player.ps1` 括号深度 final=0。
- **本轮新踩的 PowerShell 陷阱（务必入账）**：① **变量名不区分大小写** —— 局部量不能叫 `$share`（会把阈值参数 `$Share` 覆盖掉，判据退化成"自己跟自己比"、**永不红**；被新用例当场抓到）；② **合成 TSV 的行必须按表头顺序逐列拼** —— 手写 `{n}` 序号在加列后错位会让 `capMode` 读空、整条判据**静默失效**；③ `$Matches` 是**函数作用域**（辅助函数必须把捕获组带出，否则调用方读到空）；④ `.Add([pscustomobject]@{…})` 的实参**不能跨行**；⑤ 单引号串里含撇号会炸。**复核注**：③④⑤ 来自本轮交接报告（`build/next-round/ledger-fragments/ShotsFixtureWeapons.md` 只落了 ① ②）⇒ 未在片段中复核。

#### 本轮裁定

- **门锁资产路线：回退并禁止重试**（这个 build 上 `InteractableLock` 没有可从房间原型取到的确定性 prefab —— 与 F.45 对普通门的结论同类）。正常路径要跑起来，需先找到 lock-a-door 的确定性 prefab 来源。
- **长帧判据改 pacing 归一化：批准**（绝对 33ms 门降级为"同带下才启用"的补充项；`netStalls` 保留硬门）。
- **`cart` crush 与 `environment` `nearestLIVE=none`：待第 18 轮区分产品/夹具**（前者只在 D 端量到 `2.779367`，后者只在主机 A 端 `found=0 candidates=118`）。
- 附带待办（报告 §11/§15）：`test_altboss_stutter_summary` 的 `died-0` 期望文案需同步 `peers=` 新口径（实测 `ALTBOSS_STUTTER_TEST 7 cases OK, 1 mismatched`）；`test_r1_runner_contracts` 探针 #1 需能带 profile（否则非冻结产物永远 `valid=False`，其后的 9 个探针都不跑）。

#### 仍无法验

- **首跑 T06-01（`r1-20260921-041742-399`）批级 `infra=INVALID` 的原因行未被保留**（stdout 里没有 `R1_INVALID …`，而同批 T10 那条是明写的）⇒ 该 INVALID 是谁入的账**未定**。
- **`T10-01` 回退后未重跑** ⇒ "回退是否真的消除『夹具异常 ⇒ 整档 INVALID』"**尚无实跑证据**（列为第 18 轮验证目标）。
- **门锁正常路径**（判据 ①–⑤：四端解析同一把门且解锁前都 `locked`、一个客户端按原生 `Interact` 后四端各自那扇门都开、只有开门者扣一把钥匙、`doorLockFallbacks==0`/`doorLockRejects==0`）**仍无实跑证据**；无确定性 `InteractableLock` prefab 来源 ⇒ 预计仍是具名缺口 `R1-DOOR-LOCK-NO-LOCKED-DOOR`。
- **`CROSS-END-AGREE kind=goop-detail` 仍未发射**（两档都被 `arena-goop-detail` 文件名不匹配提前抛异常打断）。本条目用磁盘产物代替验证：twins-arena **一致**（四端 `fin=0`、主机 `eps=477` vs 三端 `epa=477`），gorgun-arena 重跑 `20260921-044505-739` **不一致且缺产物** —— 复核纠正报告 §9：该跑根**有 A/B/C 三份** `arena-goop-detail-<role>.txt`（A `ic=0 fin=0 fins=0 kc=0 blk=0 ex=0 rd=8648 cells=8648 ch=57 epn=2 eps=1839 epa=0 epg=0 epl=3272f15`；B `ic=8648 fin=5733 fins=0 kc=5733 blk=8648 ex=2617 rd=0 cells=0 ch=0 epn=2 eps=0 epa=1294 epg=553 epl=23460f30`；C 同 B 型但 `ex=2515`、`epl=49974f30`），**D 端文件不存在**（报告写"D 文件为空（0 字节）"，实测为**缺文件**）；该档 D 端唯一失败是空转守卫 `FAIL gorgun-arena: the field-wipe detector never fired on the fixture's own sweep although 16 or more projectiles were in flight, so clearEvents=0 would prove nothing`，而 A/B/C 的失败才是 `FileNotFoundException`。
- **shots 的 3 × `SHOTS-CLASS-FAIL` + 1 × `SHOT-LIFE-FAIL`** 与 **environment 主机 `found=0`** 的逐条归因未做（待第 18 轮）。
- **`poison-death` role-scoped 稳定名**是第 18 轮前修复才加的 ⇒ 本轮那四份逐字相同的证据来自**跑根 case-scoped 名**（已 `cat` 复核）；稳定名那份**尚无实跑产物**。
- **PS 陷阱 ③④⑤** 只来自交接报告，未在 `ShotsFixtureWeapons.md` 片段中复核。
- `GorgunLagPrep` 给的 B 端 `lo` 峰值对照（B `:lo69856/18386f24`、`:lo93656/21718f26` vs A `:lo37687/5042f1542`、`:lo37703/5042f1558`）与"B 端收包峰值稳定在主机 ~2.2–2.5 倍"**未在本条目独立复核**（仅取自只读报告）。

### F.165 第 21 轮四端实跑终判（2026-09-21）

> 素材（只读）：`agent://DeployAndVerifyRound3`（`round: 21`；键：`冻结`/`构建`/`档位`/`崩溃复跑判据`/`读数清单`/`离线门`/`截图与帧时`/`纪律`/`终判`/`待你处置`）。本条目**只追加，未改任何既有行**；编号承接本台账现存最大号 **F.164**（第 17 轮）——**F.164 之后第 18–20 轮在本台账无 F 条目**，故本轮顺延为 F.165。

- **状态**：❌ **本轮仍不可上线**（9 档 = 4 PASS / 5 RED；离线门 12/12 全绿）；四处产品修复的读数按预期翻转，红档逐条落在数字上。

#### 构建与冻结

- **预检**：`Get-Process EtG` = 0、`1817x` 无监听 ✔
- **三采全等**：src 摘要 `f85077333cd3a821`（109 文件，最后写盘 06:15:50）、tests 摘要 `b9248fac3ba01c2d`（157 文件，最后写盘 06:18:50）；四条 src md5 与清单**逐条命中**（`Mod.cs 374fd6e3…`、`EnemyVisuals.cs 9ee04011…`、`PlayerShots.cs 8da70d70…`、`Environment.cs 6c93e120…`）。
- **构建**：产物 md5 `a5ca049945259920e29faa2ce7a3454d`、sha256 `bccbbcb0d09c9a4975d5a84927acb5f003209be103f122072887dffd4c73e1c9`；R4BinaryProbe `protocol=64 recovery=6 opsAccepted=True`；候选 profile `build/candidates/r8-bccbbcb0d09c-p64-cabc19.json`（`inputs=267`）。

#### 9 档结果（runId 与逐档判据）

| 档 | runId | 判定 | 逐档判据（报告原文摘要） |
| --- | --- | --- | --- |
| T06-01 | `r1-20260921-062101-128` | **PASS** | `infra=PASS product=PASS`；A 85/85、B 84/84、C 87/87、D 86/86 |
| twins-arena | `20260921-062330-364` | **RED（仅门红）** | A 38/38、B/C/D 35/35；gate `TWINS-VISUAL-FAIL 2 divergence(s) …`：首条 `TWINS-PHANTOM pose=combat B key=18 node=/GunAttachPoint/Bro Revolver Red/BraveOutlineSprite kind=weapon: authority rendered=0, B rendered=1`，另一条 `/BulletBroHand(Clone)/BraveOutlineSprite` ⇒ 上轮 4 条 → **2 条**（均幻影描边）；A `weapon=11110000` vs B/C/D `weapon=11110101`；hidden 四端 `weapon=00000000` ✔；`:unf0` 四端 ✔ |
| twins | `20260921-062530-405` | **GREEN** | `FOUR-PLAYER-PASS`；A 23/23、B/C/D 20/20；`TWINS-LONGFRAME-SKEW ratio=2.11` + `TWINS-FRAMES-CONTRAST-SKEW B/C ratio=1.82 accounting` |
| cart | `20260921-062619-891` | **GREEN** | `FOUR-PLAYER-PASS`；A 99/99、B 93/93、C 89/89、D 89/89 |
| environment | `20260921-062709-571` | **RED** | A 66/67、B 63/64、C 62/63、D 62/63；A `FAIL every process resolves the requested breakable (target=(151,34) candidates=119, nearestLIVE=none; …)`；B/C/D `FAIL timeout: environment-break-target-resolved four players connections=0 remotes=0 ghosts=0` |
| shots | `20260921-062836-900` | **RED** | A 154/155、B/C/D 155/156；失败读数 A/B/C 各 **11** 条、D **12** 条，**全部 `RED(not-fired)`**（`summon:bee` 同）；射手行 `unmeasured-pixels` 已消失 |
| altboss | `20260921-063004-710` | **RED `roles=1`** | A 17/17、B 13/14、C/D 14/14；B `FAIL timeout: the alternate boss dies on every end connections=0 remotes=0 ghosts=0`；`ALT-BOSS-STUTTER-SESSION-LOST role=B died=0 peers=0 remotes=0 …` + `ALT-BOSS-MULT-SCOPE-GAP …` 记账 |
| T10-01 | `r1-20260921-063140-316` | **PASS** | `infra=PASS product=PASS`；A 24/24、B 21/21、C 20/20、D 20/20 |
| gorgun-arena（复跑） | `20260921-063305-149` | **RED（但不再崩溃）** | A **31/31 满星**；B/C/D `28/29`：`FAIL gorgun-arena: no armour-mediated blank may wipe the field during the real fight (field-wipe events=1 over 25s; …)`；四端 `player.log` **无 `Crash!!!`** |

- **稳定项（四端同值）**：`dedx` `miss0:…:disc0`（tomb `0/52/52/52`、`grace0/0/0`）；`poison-death` 四端 **md5 全等** `30fce3e11b887ac08a20b524cc2ace5a`；`shrine[on=1:…]` / `heart[…]` 可读。
- 证据路径：跑根按台账惯例为 `build/four-player/<runId>/`；报告未逐档附目录清单 ⇒ 逐档产物路径**未取到**。

#### 四处产品修复的前后对照（本次变化）

- **① 弹丸结束闩**：`:latch` **280/304/283/147 → 0/0/0/0** ✔，且 `:rcap` 字段在场（值 0）。尾读数 A `…rply79:frj0:latch0:cap0:rcap0`、B `…rply45:frj0:latch0:cap0:rcap0`（C/D 同）。
  - **但关键翻转**：同段 **`rx` 在涨**（A `rx785`、B `rx919`），而 `:frj/:latch/:cap/:rcap` **四数全 0**；bee receiver 行（`shot-class-4.tsv`）`role=receiver entry=summon:bee verdict=0 frames=0 samples=0 presented=0 observedMs=0 classSpanMs=-1` ⇒ 按既有判别规则（`presented` 必须先于 `onScreen`）：**帧根本没到 ⇒ 发送/路由问题，不是闩闸**。目标读数 `presented=1 samples≥3` **未达成**。
- **② 环境桌键迁移（R1）+ 重放放弃（R3）**：`ms` **333/341/357 → 49/49/50** ✔（约 7 倍降）；`rmiss` 同步降至 **3/47/49/50**（未→0）；`fz` 非 0 ✔（`122/302`、`146/361`、`146/359`、`143/712`，`fzOv0`）；新字段 `:trk4:rgive0` ✔。
  - 逐端原文：A `hit12/ms3/st2:rb3/sc3:seed132:walk175:inv0:tre1:live118:fz122/302:rmiss3:trk0:rgive0`；B `hit391/ms49/…:seed261:…:rmiss47:trk4:rgive0`；C `hit403/ms49/…:seed266:…:rmiss49:trk4:rgive0`；D `hit416/ms50/…:seed263:…:rmiss50:trk4:rgive0`（B/C/D 行由报告以 `…` 省略与 A 相同的字段 ⇒ 省略内容**未取到**）。
  - ⚠️ `seed` **仍未对齐**（132 vs 261/266/263）；`guns=vis3/dis0`(A) vs `vis0/dis3`(B/C/D) 只记账。
  - `ENV-RESOLVE`：A `candidates=119 live=119 found=0 nearestUnits=none reason=absent inRangeBroken=0 nearestBrokenUnits=none`；B/C `candidates=142 live=142 found=1 nearestUnits=0 reason=found …`；D `candidates=139 live=139 found=1 nearestUnits=1.41421354 reason=found …` ⇒ A 仍是 `absent`（**不是** `already-broken-local`）⇒ **不适用豁免**。
- **③ bit3/bit4 负向隐藏位**：twins-arena divergence **4 → 2**（见上表档 2）；hidden 四端 `weapon=00000000`、`:unf0` 四端为 0；`abits=11`（新端）与 `abits=00`（旧式）两种上下文均见，`gun=1 hand=1` / `gun=0 hand=0` 两种上下文均见。
- **④ goop-detail 终态判据首次拿到非空表结论** ✔（两档均出结论；两档各 4 份 `arena-goop-detail-<role>.txt` 均在盘）：
  - twins-arena：`CROSS-END-AGREE kind=goop-detail case=twins-arena cells=A=1/B=1/C=1/D=1 maxSymDiff=0 worst=none fin=A=0/B=0/C=0/D=0 finBand=1 host=cells0/ch0 … hostFin=0 hostFinNotApplicable=1 clientFinBand=1` + `GOOP-DETAIL-EMPTY agree=true`。
  - gorgun-arena（**非空表**）：`ARENA-GOOP-DETAIL … rd=6833 cells=6833 ch=48 epn=2 eps=1915 epa=0` + `CROSS-END-AGREE kind=goop-detail case=gorgun-arena cells=A=1/B=1/C=1/D=1 maxSymDiff=0 worst=none fin=A=0/B=5029/C=5029/D=5029 finBand=1 host=cells6833/ch48`（客户端 `fin` 全等；主机仅记 `cells/ch/rd`）。

#### `gorgun-arena` 上轮 A 端原生崩溃的更正：机器级 flake

- 本轮复跑 `20260921-063305-149`：**四端 `player.log` 无 `Crash!!!`** + **A 端 31/31 满星** + 本轮该档唯一的红是 `no armour-mediated blank`（`field-wipe events=1 over 25s`）。
- ⇒ **上轮 A 端原生崩溃未复现 ⇒ 判机器级 flake，不重改代码**（报告 `崩溃复跑判据` 原文：「上轮 A 端原生崩溃未复现 ⇒ 判机器级 flake（不重改代码）；本轮剩下的 `no armour-mediated blank` 是该档真实产品红线」）。
- 该档**真实产品红线**仍留：`no armour-mediated blank`（与 F.163 第 16 轮 `20260921-034758-058` 同型，当轮同门为 B/C/D 各 1 条；第 16 轮另附 `GORGUN-LONGFRAME-FAIL B 2.63%`，本轮该长帧门**未再报红**，改由 `GORGUN-LONGFRAME-SKEW ratio=1.72` 记账）。
- 旁证（报告 `纪律`）：取证阶段**唯一写操作** = 清理上轮崩溃残留进程（pid 43836，Unity 崩溃报告器，占 `18177`）+ 自建 `build/` 输出 ⇒ 崩溃残留进程是**上轮实机副作用**，不是本轮产品行为。

#### 离线门 12/12（本轮全绿、无红）

- 逐项：① `BOSSCASE-GATES 56/0`；② `SHOTS-GATE 59/0`；③ opcode `declared=136 values=117 reachable=117 unreachable=0 domains=3`；④ `ALIVESET 25/25 failures=0`；⑤ `TRAP-SUPPRESSION 10/0`；⑥ `ENV_VIS 16（red=8 accounting=4 agree=4）`；⑦ `ENEMYVISUAL failures=0`；⑧ `MUTANT failures=3 layout=1,4,2,31,16,6,10,16,8`；⑨ `EXIT_GATE infra=PASS failures=0 mutantControlsMissed=0`；⑩ `R4_CONTRACTS failures=0`；⑪ `TOTAL PASS 222/222`；⑫ `test_r1_runner_contracts: RUNNER_CONTRACT implemented-tokens=True / R1_RUNNER_CONTRACTS pass=True（具名 skip）` ⇒ **连续四轮红的该门首次转绿** ✔

#### R1 截图与 R3 帧时

- **R1（每跑随机点截图 + 四画面一致性核对）**：目录 `build/visual/visual-20260921-062430-390`（报告注记「14 轮」）。判读**最早一帧** `r21-062430-543-desktop.png`：四个 EtG 窗口 **2×2 完整可见、无前台遮挡**，四画面同为**双子战斗**（同一 `双胞胎` boss 血条、同房间、HUD 齐）✔；后续帧抓到的是**换房瞬间与档间重启**（非遮挡）。
- **R3 分端 p95/max（ms，`p95 / max`，9 档）**：

| 档 | A | B | C | D |
| --- | --- | --- | --- | --- |
| T06-01 | 10.33 / 1003.49 | 18.41 / 87.68 | 18.42 / 94.73 | 8.34 / 66.05 |
| T10-01 | 15.44 / 179.02 | 33.65 / 1860.49 | 18.73 / 1821.81 | 10.37 / 123.04 |
| twins-arena | 10.79 / 162.2 | 18.62 / 348.35 | 18.58 / 162.08 | 9.12 / 66.24 |
| twins | 33.23 / 1684.21 | 48.63 / 1956.27 | 30.64 / 1827.93 | 12.47 / 2010.06 |
| cart | 33.66 / 1531.78 | 35.77 / 1842.43 | 32.3 / 1831.72 | 13.15 / 2040.09 |
| environment | 32.36 / 1480.82 | 33.44 / 1796.73 | 18.73 / 1792.94 | 7.92 / 67.52 |
| shots | 12.48 / 81.33 | 33.72 / 1786.29 | 19.65 / 1814.13 | 10.81 / 73.55 |
| altboss | 32.81 / 1520.89 | 32.82 / 1800.73 | 19.14 / 1797.47 | 10.18 / 2015.58 |
| gorgun | 14.69 / 93.46 | 20.05 / 111.24 | 19.37 / 165.64 | 12.45 / 80.19 |

- **归一化（本轮的门读数）**：`TWINS-LONGFRAME-SKEW p50 ratio=2.11 > 1.3 (p50A=9.125 p50B=16.602 p50C=16.628 p50D=7.889)`；`TWINS-FRAMES-CONTRAST-SKEW B ratio=1.82 (16.602 vs 9.125) dP95Ms=7.94 dP99Ms=7.74 accounting only`、`C ratio=1.82 (16.628 vs 9.125) dP95Ms=7.8 dP99Ms=9.28 accounting only`；`GORGUN-LONGFRAME-SKEW p50 ratio=1.72 (p50A=11.2 p50B=16.35 p50C=16.293 p50D=9.51)`；`capMode=free` ⇒ 跨端不等带**只记账、不判红**（F.164 ④ 换 `Get-PacedLongFrameVerdict` 后的预期表现）。

#### 终判与红档

- **终判：仍不可上线（但本轮收敛最大）**。
- **已绿（本轮新增/确认）**：runner 探针门（连续四轮红后修好）、goop-detail 两档（含非空表）、对比/长帧门归一化、twins、cart、`:latch`→0、`:unf0`、environment `ms` 降 7 倍、twins-arena divergence 4→2、gorgun 崩溃定性为机器级。
- **红档与理由（一行）**：**① twins-arena** = 2 条幻影 `BraveOutlineSprite`（权威端 `rendered=0` vs B/C/D `rendered=1`）｜**② environment** = A 端 `reason=absent`（实例集 119 vs 139-142）且 `seed` 132 vs 261/266/263 未对齐｜**③ shots** = 每端 11–12 条 `RED(not-fired)`（`rx` 涨而 `frj/latch/cap/rcap` 全 0、bee `presented=0 samples=0` ⇒ 帧未到）｜**④ altboss** = B 端并发会话丢失（记账型）｜**⑤ gorgun-arena（复跑）** = `no armour-mediated blank`（`field-wipe events=1 over 25s`，真实产品红线；崩溃已定性为机器级）。
  - 注：若只数「上轮在案的红档」则为 **4 个**（twins-arena / environment / shots / altboss）；报告 `档位` 另把 gorgun-arena 复跑记作 RED，故本轮 9 档中红档合计 **5**。

#### 下一轮要看的读数（一行）

- `shots` ⇒ 从**发送/路由**入手（不是闩闸）：`rx785/919` 在涨而 `:frj/:latch/:cap/:rcap` 全 0、bee `presented=0 samples=0`；目标读数 `presented=1 samples≥3`。
- `twins-arena` ⇒ 剩 2 条幻影描边（`/BulletBroHand(Clone)/BraveOutlineSprite`、`/GunAttachPoint/Bro Revolver Red/BraveOutlineSprite`）：先判定「客户端多渲染」还是「权威端该加渲染」。
- `environment` ⇒ 主机 `reason=absent`（119 vs 139-142）+ `seed` 仍未对齐（132 vs 261/266/263）。
- `altboss` ⇒ B 端并发会话丢失（多轮同型，**入台账长期项**）。
- `gorgun-arena` ⇒ `no armour-mediated blank`（`field-wipe events`）与 `GORGUN-LONGFRAME-SKEW` 是否再报红。

#### 纪律与清单行核对

- **纪律（报告原记）**：9 档 + 12 门**均首跑取结果，无任何为求绿重跑**；`gorgun-arena` 复跑是**事前批准**的机器级复现判据；台账只读未写；**未改动 `src/`/`tests/` 任何文件**；取证阶段唯一写操作 = 清理上轮崩溃残留进程 + 自建 `build/` 输出。
- **清单行核对（本轮无行可翻转，故未改动任何清单行）**：本轮是**验证轮**，未完成任何清单项 ⇒ 与第 21 轮结论相关的 `状态` 行**逐条核对后全部跳过**：
  - `P3-2`（蓄力/光束弹丸队友可见，🟡「蓄力/平铺定向验证待补」）⇒ 本轮 shots 档**仍红**（`RED(not-fired)`），不满足 ✅ ⇒ **跳过**。
  - `P5-22`（可交互物件类型补全，🟢「大部分由既有通道覆盖」）⇒ environment 档**仍红**（`reason=absent`），结论未变 ⇒ **跳过**。
  - `P5-27`（HUD/提示分辨率自适应，🟡「提示/消耗品 HUD 与三档截图验证待做」）⇒ 本轮 9 档与 R1/R3 读数**不涉及**该项 ⇒ **跳过**。
  - `P5-11`（🟡 生命分配器）、`P5-25`（🟡 玩家/敌人状态效果）⇒ 本轮无相关读数 ⇒ **跳过**。
  - ⬜ 未开始行：汇总表 `P4`/`P5`/`P6`、`R-18`、`P5-5`/`P5-6`/`P5-B`/`P5-8`/`P5-9`/`P5-15`/`P5-16`/`P5-17`/`P5-18`/`P5-19`/`P5-20`/`P5-21`/`P5-26` ⇒ 本轮未实现任何新功能 ⇒ **全部跳过**。
  - 另有 2 处 `- **状态**：⬜ 未开始（仅记录 + 初判）` / `⬜ 未开始` 行，其所属条目标题落在同文件的历史「恢复缺口」占位里、**无法归属** ⇒ 一并跳过（不改无主的行）。

- **日期**：2026-09-21

### F.166 2026-09-21 批次二：六项落地 + 崩溃分类规则（第 24 轮实跑验证进行中）

> 素材：批次二工单转述（各项「均已在树上」并附证据）。**验证状态**：第 24 轮四端实跑**进行中** ⇒ 本条目记「已落地 / 未验证」，判据一律等第 24 轮读数。本批次 **未部署**（工单原话：「DLL 仍 F1」）⇒ F.165 记的构建基线（md5 `a5ca049945259920e29faa2ce7a3454d` / sha256 `bccbbcb0d09c9a4975d5a84927acb5f003209be103f122072887dffd4c73e1c9` / 候选 `r8-bccbbcb0d09c-p64-cabc19`）**未变**。本条目**只追加，未改任何既有行**；编号承接本台账现存最大号 **F.165**。

- **状态**：🟡 **六项已落地（源码 + 夹具 + 文档），待第 24 轮四端实跑验证**；第 ⑦ 项为**崩溃分类规则**（规则性结论，非产品改动）。

#### ① 联机中途保存退出 = 离开会话（`SaveExitSemantics`，M1–M4 + Q1–Q6 全落）

- **落盘**：`Mod.cs` md5 `76350f31575278fe410770930e619fb9`、`Session.cs` md5 `e52ff7ded5eac83d17c5ccc3e34808cb`。
- **要点**：`SendTo` **唯一收口闸**（M1）；`HandlePacket` **收包闸**（M2）；`ReleaseDepartedSeat()`（Q1：释放座位 + 逐表默认读行为证据）；**leave 三连发**（M4）；diag 新增 `leave=seat<…>:blk<…>:ign<…>`。
- **编译证据**：`csc` **0 error / 32 警告**，且警告**直方图逐项相同**（与既有基线对比）。
- **未部署**（工单原话：「DLL 仍 F1」）⇒ 本条**未进入** F.165 记的构建基线；Q2–Q6 的逐项内容与 M3 的读数**未取到**（工单未列）。

#### ② Past 可实现部分（`PastFeasible`，E1a–E1e）

- **落盘**：`Floors.cs` md5 `f6455182b45de61c2c621b82b04cac41`、`CheckpointTransfer.cs` md5 `8040176625d8c5efee43d875de1f6dc6`。
- **E1d（缺陷修复）**：客户端碰 **Ark** 会**永久黑屏软锁** ⇒ 修复后走 `PAST-DOOR refused`。
- **E1a**：`nextIndex` **clamp**（原实现是「恰好过」的脆弱巧合）。
- **E1b**：Past **不发检查点屏障**；新增 `PAST-ENTER` 行。
- **未取到**：E1c / E1e 的具体内容（工单只给了 E1a / E1b / E1d 的实质描述）。

#### ③ 环境物件外观同步（五类）

- **矿车**：**已同步**（工单原文如此；其依据读数**未取到**）。
- **CartTurret**：A 阶段修复 —— aim 基准补 `hitboxOffset` + `m_active` **每帧复述**（`Projectiles.cs` md5 `d8f4908cfe4a34ce6052674359c42ae8`）。
- **Hanging**：两路来源（**交互键** / **远端踩触发区**）已**发布 + 重放**；`packet[26]` 照接口带上、**重放端不依赖它** ⇒ **零升版**。
- **PathingTrap**：**B-1 读数就绪**、**B-2 以读数为门**（判据以 **F.53** 为准：`param` 差 > 0.050 / `index` 不一致 / `pos` 差 > 0.5 才做）。
- **可破坏柱**：类型**定案 `BreakableColumn`**（**仅 Treadnaught 弹丸可碎**）；判据 `ENV-PROBE col=` 就位；**`kind=7` 按证据缓做**。
- **落盘**：`Environment.cs` md5 `dc08cfbcdd6436d32102fd8bbecb6ead`。

#### ④ 门锁全队开启断言（`ShotsFixtureWeapons`）

- 新增 `DOOR-LOCK-*` 断言：**客户端发起路线**（合法路线用 `InfiniteKeys`）；**窗长 3.0s**；**red-capable 条件 = 接收端 `Gameplay/DoorLockSync=false`**；**无 LOCKED 门**时走具名记账 `NO-SUBJECT`（与 F.164 记的 `R1-DOOR-LOCK-NO-LOCKED-DOOR` 口径衔接）。
- **未取到**：该断言的实跑结果（等第 24 轮）。

#### ⑤ 面板文案 JSON 化 + 三档分辨率（`PanelJsonResolution`）

- **JSON 路径**：`BepInEx/config/EtgMultiplayerDropInfo/dropinfo.json`；**热更新 1s 轮询**；解析失败**回落内置**文案并**有界记录**；窗口行新增 `text=json|builtin` 与 `textFail=n`。
- **重要实测（本仓 Unity 限制）**：`JsonUtility` **不支持对象数组 / 嵌套对象**（对象数组**静默**解析成空表）⇒ 面板 JSON 必须**扁平 + `string[]`**。
- **三档/四档帧缓冲像素判据**：面板包围盒比值 **1.0 / 1.3333 / 1.3333 / 2.0** 与公式**逐像素相同**；边框**恒 1px**（设计常量）；墨迹 **±2px**。

#### ⑥ opcode 门正式入册 + manifest 链（`ShotsFixtureWeapons`）

- 手册 **§7.9** 入册；**突变自检**读数：`mutated_unreachable=1 mutated_exit=1 caught=True surgical=True`。
- 候选 profile **自动枚举 `tests/*.ps1`** ⇒ **无需手工加行**（消除 F.164 记的「手写 TSV 列序错位导致判据静默失效」一类人为风险）。

#### ⑦ 崩溃分类规则（新，规则性结论）

- `Crash_2026-09-21_083204`：**`amdxx64.dll` 访问违规**，且发生在 **`EXIT_REQUESTED` 之后的关机段** ⇒ 归类 **`shutdown-crash (non-fatal)`** ⇒ **该跑结论有效**（`run 20260921-083201-435`，A `RESULT: 102/102 passed`）。
- **环境级崩溃类（长期计数）**：`Crashes\` **自 09-06 起 25 个目录**，模块分布 `mono.dll`（多数，多出自 `r1-runtime` 单进程夹具）/ `amdxx64.dll` / `KERNELBASE.dll` ⇒ 判**环境级崩溃**、**与近期任何改动无因果**（与 F.165 把 `gorgun-arena` A 端崩溃定性为机器级 flake 同一口径）。
- **判据含义**：今后「关机段 / `EXIT_REQUESTED` 之后」的崩溃一律记 `shutdown-crash (non-fatal)`，**不据此否定当跑结论**。

#### 本轮未取到

- 第 24 轮实跑读数（工单明示「进行中」）。
- 本批次构建 md5/sha256 与候选 profile 名（**未部署**）⇒ 台账构建基线仍为 F.165 所记。
- ① 的 Q2–Q6 内容与 M3 读数、② 的 E1c/E1e 内容、③ 的 `ENV-PROBE col=` 实跑读数、④ `DOOR-LOCK-*` 实跑结果。

- **日期**：2026-09-21

### F.167 2026-09-21 批次三：F2 验收 + 崩溃分类规则 + environment 残差实测 + 蓄力/光束取证（第 25 轮在推）

> 素材（只读）：`build/candidates/r8-9e29e89c35a3-p64-820f30.json`、`build/EtgMultiplayerMod.dll`（= `BepInEx/plugins/EtgMultiplayerMod.dll`）、第 24 轮四端跑根 `build/four-player/2026*`（见下表 runId）、离线门跑根 `build/next-round/*-20260921-08*`、`build/next-round/ledger-fragments/Shrines.md`（environment 残差因果链）。本条目**只追加，未改任何既有行**；编号承接本台账现存最大号 **F.166**。所有数字均可回溯到上述证据；回溯不到的写「未取到」。

- **状态**：🟡 **F2 构建已部署并四端实测（可验收的产物前提成立）**；批次三三项（崩溃分类规则 / environment 残差 / 蓄力+光束取证）**按证据给出实测读数**；**第 25 轮仍在跑**（离线门已复跑，四端档位读数在进行中）。

#### ① F2 构建与验收前提（构建哈希 + 候选 profile + 部署一致性）

- **F2 构建哈希（实测）**：`build/EtgMultiplayerMod.dll` **md5 `b0eefaa193c78edc2a44f64f8243efc1`**、**sha256 `9e29e89c35a3dbc2ea8ad27174885f19f34e09ec0e8360fe53989c2ac2d3fbaa`**。
- **候选 profile（实测）**：`build/candidates/r8-9e29e89c35a3-p64-820f30.json` —— `candidateId=r8-9e29e89c35a3-p64-820f30`、`protocol=64`、`recovery=6`、`productSha256=9E29E89C35A3DBC2EA8AD27174885F19F34E09EC0E8360FE53989C2AC2D3FBAA`、`inputs=270`、`createdUtc=2026-09-21T00:15:09Z`。
- **部署一致性（实测）**：`BepInEx/plugins/EtgMultiplayerMod.dll` md5 `b0eefaa193c78edc2a44f64f8243efc1` / sha256 `9e29e89c35a3…` ⇒ **build == deployed（逐字节）**；说明 F.166 记的「DLL 仍 F1 / 未部署」在批次三**已翻转为已部署**。
- **四端跑自证（实测）**：第 24/25 轮各跑的 `candidate-manifest-before.tsv` 首行 `product` 项 = `9E29E89C35A3DBC2EA8AD27174885F19F34E09EC0E8360FE53989C2AC2D3FBAA`（如 `build/four-player/20260921-084948-253/candidate-manifest-before.tsv:1-2`）⇒ 实跑用的就是 F2 产物。
- **说明**：`R4BinaryProbe` 的 `protocol/recovery/opsAccepted` 读数**未取到**（本轮未复跑探针；protocol=64/recovery=6 只从 candidate profile 与 F.165 基线转录）。

#### ② 崩溃分类规则（已在 F2 上实测命中一次）

- **`Crash_2026-09-21_083204`**：`amdxx64.dll` 访问违规（`amdxx64.dll:…B026083 (result: 0) … 0x…35497DD5 (amdxx64) …`），且发生在 **`EXIT_REQUESTED` 之后的关机段**：`build/four-player/20260921-083201-435/A/player.log` 中 `A EXIT_REQUESTED`（:3615）在前，`Core music event: … ENDING`、`UDP transport closed. rx=8115, tx=34377` 之后才 `Crash!!!`（:3642）⇒ 归类 **`shutdown-crash (non-fatal)`**，**该跑结论有效**（同跑 A `RESULT: 102/102 passed; failures=0`）。
- **环境级崩溃类（长期计数，转录自 F.166；本轮盘上未复核）**：`Crashes\` 自 09-06 起 **25** 个目录，模块分布 `mono.dll`（多数，多出自 `r1-runtime` 单进程夹具）/ `amdxx64.dll` / `KERNELBASE.dll` ⇒ 判**环境级崩溃**、**与近期任何改动无因果**。（本轮在盘上**未再找到** `Crashes\` 目录 ⇒ 该计数**未取到**逐目录复核，照 F.166 转录。）
- **判据含义（规则性结论）**：今后「关机段 / `EXIT_REQUESTED` 之后」的崩溃一律记 `shutdown-crash (non-fatal)`，**不据此否定当跑结论**。

#### ③ environment 残差实测（`ms` 大幅下降 + `rmiss`≈0 + 冻结 `fz` 非 0）

- **读数面**：`src/EtgMultiplayerMod.cs` 的 `[diag] env=hit<n>/ms<n>:st<n>:rb<n>/sc<n>:seed<n>:walk<n>:inv<n>:tre<n>:live<n>:fz<n>/<n>:fzP<n>:fzOv<n>:rmiss<n>:trk<n>:rgive<n>:tfr<n>:tfg<n>:idsSkip<n>`（每端 `player.log`）。
- **残差实测（第 24 轮 environment 档 `build/four-player/20260921-082124-894`，逐端末行）**：
  - A `env=hit89/ms2/st2:rb9/sc9:seed285:walk413:inv0:tre1:live151:fz152/699:fzP3:fzOv0:rmiss2:trk1:rgive0:tfr0:tfg0:idsSkip0`
  - B `env=hit741/ms1/st2:rb6/sc6:seed162:walk208:inv1:tre1:live145:fz146/368:fzP6:fzOv0:rmiss1:trk1:rgive0:tfr0:tfg0:idsSkip0`
  - C `env=hit753/ms1/st2:rb6/sc6:seed162:walk208:inv1:tre1:live145:fz146/365:fzP6:fzOv0:rmiss1:trk1:rgive0:tfr0:tfg0:idsSkip0`
  - D `env=hit785/ms1/st2:rb6/sc6:seed159:walk567:inv1:tre1:live141:fz143/717:fzP6:fzOv0:rmiss1:trk1:rgive0:tfr0:tfg0:idsSkip0`
- **对照（F.165 → 本轮）**：`ms` 峰值 **A/B/C/D = 2/2/3/3**（逐端 `grep "ms[0-9]*"` 取最大），对比 F.165 的 **3/47/49/50**、F.164 的 **333/341/357** ⇒ 客户端 `ms` **从数百降到 0–3**（约 **两个数量级**），残差基本抹平。
- **新增字段自证**：`rmiss`（解析 miss）四端 **2/1/1/1**（主档末行；`ENV-MISS` 每 id 一行自解释）；`fz<冻结>/<命中>` 四端 **152/699、146/368、146/365、143/717** ⇒ 冻结表**命中数非 0 且命中 > 冻结数**（单调增）；`fzOv`（溢出）四端 **0**。`rmiss` 接近 0 与 `ms≈0` 一致 ⇒ 补丁按预期生效。
- **`live` 四端 151/145/145/141、`candidates`（夹具）主机 119 vs 客户端 139–142**：主机沿用 F.164 已裁的口径（执行者提前销毁）⇒ 「主机先天少 ~23 个候选」**不是布局差异**。`ENV-RESOLVE role=A … reason=absent-on-authority` 已被接收为**权威端合法**（第 21 轮口径，见 `20260921-082124-894/A/result.log` 的 `PASS every process resolves the requested breakable (… reason=absent-on-authority …)`）。
- **本档仍红项（照实记）**：该跑 A/B `FAIL timeout: major target published connections=3 remotes=3 ghosts=3` 之类 ⇒ environment 档**仍未绿**（残差是「解析读数的改善」，不等于门转绿）。

#### ④ 蓄力（charge）取证实测

- **读数面（第 24/25 轮 shots 档）**：`shot-class-2.tsv` 的 `SHOTS-CLASS` 行 —— 如 `build/four-player/20260921-084948-253/A/result.log:209-222`。
- **装备行**：`shot-class-2 slot=0 gun=21 name=BSG style=Charged chargeLevels=5 chargeTime=1.6 beam=False ammo=28` ⇒ BSG 是**蓄力武器（5 级 / 1.6s）**。
- **射手行**：`shot-class-2 slot=0 entry=charge:BSG route=id carrier=sprite charge=release-full/variant/True captured=True kind=2 variant=4 frames=1 verdict=GREEN` ⇒ **满蓄释放**，`captured=True`（本端捕获到自己那一发）。
- **接收端三格**：
  - `entry=charge:charge-shot gun=328 carrier=sprite shared=True moving=True travelUnits=5.13 lifeMs=226 samples=22 observedMs=226 onScreen=1 renderer=1 lit=-1 changed=-1 from=none@0x0-no-visual-at-measure verdict=RED(unmeasured-pixels)`
  - `entry=charge:railgun gun=37 carrier=sprite shared=True moving=True moveTarget=class classSamples=75 lifeMs=836 travelUnits=0.83 samples=75 lit=0 changed=926 from=target@68x53 verdict=GREEN`
  - `entry=charge:multi-level gun=169 carrier=sprite shared=True moving=True moveTarget=class classSamples=163 lifeMs=1852 travelUnits=6.68 lit=3020 changed=8158 from=target@114x99 verdict=GREEN`
- **结论（取证）**：`charge:railgun` / `charge:multi-level` **实测 GREEN（含像素证据）** ⇒ 蓄力弹丸队友可见**成立**；`charge:charge-shot` 的 `RED` 是 `unmeasured-pixels`（`lit=-1 changed=-1 from=none@0x0-no-visual-at-measure` = 测量窗内该端**没拿到可视载体**，走既有「没测到」具名口径，非产品暗判据）。同档 `SHOTS-CLASS-FAIL stage=4 slot=3 entry=summon:foreign-owner … scanned no live projectile, so its declared gap is vacuous.` 与 `SHOT-LIFE-FAIL` 为**该档仅有的两门红**。

#### ⑤ 光束（beam）取证实测

- **读数面**：`shot-class-1.tsv` 的 `SHOTS-CLASS` 行（`20260921-084948-253/A/result.log:192-201`）。
- **装备行**：`shot-class-1 slot=0 gun=20 name=moonrakerLaser style=Beam chargeLevels=0 chargeTime=0 beam=True ammo=770` ⇒ **直束本体**。
- **射手行**：`entry=beam:straight gun=20 name=moonrakerLaser carrier=mesh target=Projectile/BeamWeaponCollection tiled=True frames=0 nrdy=0 unr=0 tiledCaptured=0 verdict=GREEN` ⇒ **mesh 载体（tiled 光束）**，无 sprite 载体。
- **接收端三格（全 GREEN，mesh 载体走 `mesh-quads` 几何 + 差分像素判据）**：
  - `entry=beam:flowing gun=10 carrier=mesh shared=True moving=True moveTarget=class classSamples=25 lifeMs=260 samples=25 onScreen=1 renderer=1 lit=0 changed=693 mesh=148 from=mesh-quads/925 verdict=GREEN`
  - `entry=beam:lightning gun=107 carrier=mesh shared=True moving=False moveTarget=class classSamples=25 lifeMs=276 samples=25 lit=0 changed=482 mesh=104 from=mesh-quads/607 verdict=GREEN`
  - `entry=beam:reverse gun=595 carrier=mesh shared=True moving=True moveTarget=class classSamples=25 lifeMs=298 samples=25 lit=0 changed=175 mesh=128 from=mesh-quads/800 verdict=GREEN`
- **结论（取证）**：光束（straight/flowing/lightning/reverse 四形态）**实测全 GREEN** ⇒ 光束弹丸队友可见**成立**；`beam:lightning` 的 `moving=False` 但 `changed=482` ⇒ 与 F.164 ⑤ 的既有口径一致（**光束位移不是判据，mesh 载体走几何 + 差分像素**）。

#### ⑥ 第 25 轮在推（离线门已复跑 + 四端档位读数进行中）

- **构建一致性**：第 25 轮离线门跑根 = `build/next-round/*-20260921-0851*`（`r1-offline-20260921-085149-721`、`exit-gate-contracts-20260921-085148-820`、`r4-contracts-20260921-085157-804`、`trap-suppression-20260921-085145-069`、`r1-runner-contracts-20260921-085159-544`、`env-vis-test-20260921-085430-129`）；四端档位跑根 = `build/four-player/20260921-0842*`–`0849*`（**本轮仍在推**）。
- **离线门（本轮已复跑的读数，逐项实测）**：
  - `ENV_VIS_TEST 16 cases OK, 0 mismatched`（`total=16 red=8 accounting=4 agree=4`；`build/_r24_envvis.stdout` + `env-vis-test-20260921-085430-129`）✔
  - aliveset：`RESULT: 25/25 passed; failures=0`（`build/probe-aliveset-20260921-085144-678/aliveset-cases.log`）✔
  - enemyvisual：`ENEMYVISUAL failures=0`、`RESULT: 25/25 passed; failures=0`（含「交换 fl/vi 位必须破矩阵」的 red-capable 反例；`build/probe-enemyvisual-20260921-085147-962/enemyvisual-cases.log`）✔
  - exit-gate：`infraResult=PASS controlFailures=0 mutantControlsMissed=0`（`exit-gate-contracts-20260921-085148-820/result.json`）✔
  - runner 契约：`infraResult=PASS`，且 `product` 探针**如实**带出 `INVALID CandidateManifest item=product actual=9E29E89C35A3…`（=`R1_INVALID` 原样上抛，不假装绿；`r1-runner-contracts-20260921-085159-544/result.json`）✔（具名，非绿）
  - `r4-contracts` / `trap-suppression` / `r1-offline` 的**汇总行未取到**（跑根目录存在，但 `.log` 的 `failures=` / `TOTAL PASS` 汇总文本未落在目录内 → 未取到）。
- **四端档位（第 25 轮，逐档 `RESULT` 实测；场景名按下表对应）**：

| runId | 场景（据 `_r24_*` 命名/内容对应） | A / B / C / D |
| --- | --- | --- |
| `20260921-084220-313` | currency/announce（`special_currency`） | 78/78 · 66/66 · 71/71 · 63/63，**全 0 失败** |
| `20260921-084330-004` | pickups（`special_pickups`） | 205/205 · 170/170 · 162/162 · 163/163，**全 0 失败** |
| `20260921-084520-945` | gorgun-arena 复跑（`special_gorgun-arena`） | 31/31 · 28/28 · 28/28 · 28/28，**全 0 失败** |
| `20260921-084707-552` | routes（`special_routes`） | 50/50 · 47/47 · 47/47 · 47/47，**全 0 失败** |
| `20260921-084827-329` | deaths（`special_deaths`） | 110/110 · 102/102 · 102/102 · 102/102，**全 0 失败** |
| `20260921-084948-253` | shots（`special_shots`） | **154/155 · 155/156 · 155/156 · 155/156，各 failures=1（仍红）** |

  - `084948-253` 的该条红 = `FAIL shots class coverage: 4 reading(s) failed: charge:charge-shot … unmeasured-pixels; secondary:in-flight … ; secondary:on-death … ; summon:bee … no-replica`（见 §④⑤ 与 `gate-failures.tsv`）。
- **上一轮（第 24 轮全梯，`_r24_*` 转录，供对照）**：`cart`（`082549-676`）`FOUR-PLAYER-PASS`；`jammed`（`083201-435`，含 §② 崩溃跑）`FOUR-PLAYER-PASS`；`lifecycle`（`082824-498`）`FOUR-PLAYER-PASS`；`wipe`（`083855-673`）`FOUR-PLAYER-PASS`；`altboss`（`082413-201`）B 端 `13/14` 红（会话丢失记账型）；`environment`（`082124-894`）红（见 §③）；`gorgun-arena`（`082639-347`）B/D 端 `28/29` 红（`no armour-mediated blank` 同型）。
- **待第 25 轮收口**：四端档位的门级结论（`FOUR-PLAYER-PASS/ROLE-FAIL`）、R1/R3 截图与帧时、以及 shots 档能否从**发送/路由**两侧收口（§④ 的目标读数：`presented=1 samples≥3`）。

#### 本轮未取到

- `R4BinaryProbe` 的 `protocol/recovery/opsAccepted` 读数（未复跑探针）。
- `r4-contracts` / `trap-suppression` / `r1-offline` 的汇总行（`failures=` / `TOTAL PASS`；目录存在但汇总文本未落盘）。
- `Crashes\` 逐目录复核（盘上未再找到该目录；§② 的 25 转录自 F.166）。
- 第 25 轮全部档位的 R1/R3 截图目录与分端 p95/max 帧时（跑根存在，汇总未取到）。
- 第 25 轮 shots 档的**发送/路由**侧读数（`rxpf/rxsv` 与 receiver 行 `presented/samples` 是否同真）。

- **日期**：2026-09-21

### F.168 第 26 轮（2026-09-21）：shots 门 3→1 + 两处夹具根因修复 + 台账回填

> 承接 F.167。素材：第 26 轮的两次四端 `special_shots` 跑（`build/four-player/20260921-123934-167`、`20260921-124244-948`、`20260921-124521-343`）、离线 build（`build_and_run.ps1 -BuildOnly`）、离线夹具直编（`csc` 0 error）。F2 产物（`9e29e89c35a3…`）未改、`src/` 与候选 profile `r8-9e29e89c35a3-p64-820f30` **270/270 逐项哈希一致**（本轮核实）。

- **状态**：🟡 **shots 门从 3 门收敛到 1 门**；两处**夹具根因**已定位并修复；台账 P5 系列已按实际实现回填。

#### ① 修复一：`shot-class-*.tsv` 缺 `rectWidth`/`rectHeight` 两列（假 `SHOTS-DIM-PRECONDITION-FAIL` 的根因）

- **A 级事实**：`tests/run_four_player.ps1:1659-1664` 的 `SHOTS-DIM-PRECONDITION-FAIL` 判据要读 `$remote.rectWidth`/`$remote.rectHeight`（"dim 红必须有 >=2x2 且 >=8px 的正测量框"），但 `tests/FourPlayerShotsWeapons.cs` 的 `ShotClassHeader`/`ShotClassRow` **从未写这两列** ⇒ `Import-Csv` 得到空串 ⇒ `[int]"" = 0` ⇒ 面积恒 0 ⇒ 每当规则给出 `dim-replica`（`MeasuredPixels` 在内存里用真实框判为 true）就被误判成"无正测量的自相矛盾"。实测两次跑各命中一条（`charge:railgun`、`secondary:collision`，报 `rect=x area=0`）。
- **修复**：表头与写行**按既定惯例追加在末尾**两列 `rectWidth`/`rectHeight`（`FourPlayerShotsWeapons.cs` `ShotClassHeader`/`ShotClassRow`；`-1` = 采样框不可用）。读侧（`ReadShotClassShooterRow`、gate 的 `Import-Csv`）**按表头名定位**，末尾追加不影响任何固定下标。
- **效果**：`20260921-124521-343` 中 `SHOTS-DIM-PRECONDITION-FAIL` **不再出现**。

#### ② 修复二：`summon:foreign-owner` 种群扫描可能空（`scanned=0` 的根因）

- **A 级事实**：`ScanForeignOwner` 量的是 `StaticReferenceManager.AllProjectiles` 里 `Owner != PrimaryPlayer` 的种群；本 fixture **不 stage 任何属于该类的弹丸**，扫描槽（slot 3）自己也不发弹丸 ⇒ 扫窗口内该进程的 `AllProjectiles` 可能整个为空。实测同一窗口位置两次跑分别 `scanned=2284`（`20260921-080639-801`）与 `scanned=0`（`20260921-084948-253`）—— 读数不可复现；而 gate 的 `if ([int]$row.scanned -lt 1) throw "...scanned no live projectile, so its declared gap is vacuous."` 会把 `scanned<1` 判红（该判据本身是"防止空口声明缺口"，方向正确）。
- **修复**：给 `summon:foreign-owner` 一个 staging 谓词（`Score = 1`，任选一把会发弹丸的枪），并在扫描前 `StageScanGun` + `StageScanShotProjectile` 打一发**本端自己的**基础弹丸（属于 PrimaryPlayer ⇒ 只计入 `scanned`、不计入 `foreignOwners`），并保持扳机不松 ⇒ 扫窗口内 `scanned >= 1` 确定成立，`foreignOwners` 仍如实反映真实外部归属种群。
- **实现要点（两处配合）**：`ResolveShotWeapon` 此前对 `Fire=="scan"` **直接 return**，所以 staging 枪永远解析不到 ⇒ 改为照常走 `Score` 解析，但 `ResolvedBy` 仍记 `"scan"`、`own.Gun` 仍保持 -1（不改扫描条目语义/门判据）；staging 失败**不**记 `shotClassFailures`（`StageScanGun` 独立于 `EquipShotClassGun`）。
- **效果**：`20260921-124521-343`：`SHOTS-CLASS staged … gun=1 name=Winchester_Shotgun`、`scan stage=shot-class-4 slot=3 … scanned=447 foreignOwners=0 verdict=RED(no-capability)` ⇒ `SHOTS-CLASS-FAIL`（`scanned<1`）**不再出现**（`no-capability` 是声明缺口本身，属 `covered=declared-gap`，不是红）。

#### ③ shots 门现状：由 3 门收敛到 **1 门**（`SHOT-LIFE-FAIL`）

- **本轮回合对照**（同一 `special_shots`）：
  | runId | 门数 | 门清单 |
  |---|---|---|
  | `20260921-123934-167`（搬扫描时点，**已回退**） | 3 | `SHOTS-DIM-PRECONDITION-FAIL` / `SHOTS-CLASS-FAIL` / `SHOT-LIFE-FAIL` |
  | `20260921-124244-948`（搬扫描时点，**已回退**） | 3 | 同上 |
  | `20260921-124521-343`（**最终**：rect 列 + staging） | **1** | `SHOT-LIFE-FAIL` |
- **逐端**：A `154/155`、B/C/D `155/156`，各 `failures=1`；`FOUR-PLAYER-ROLE-FAIL` 四端；`gates=1 (SHOT-LIFE-FAIL)`。
- **两处失败 attempt 均保留**（`123934-167` / `124244-948`，其中"把扫描挪到 `-fired` 之后"的改动**已回退** —— 实测该位置让扫窗口落在弹丸全死之后，`scanned` 仍为 0；原位置才是与别人开火并行的正确时点，空扫只是时序偶发，由 staging 根治）。

#### ④ 剩余唯一红：`SHOT-LIFE-FAIL` — `charge` 副本在 **B 端**早退（根因已收窄）

- **实测（`20260921-124521-343`，`summarize_shot_lifetime.ps1`）**：
  - `SHOT-LIFE-RED class=charge slot=2 host=A client=B hostLifeMs=3454 clientLifeMs=340 lifeRatio=0.098 hostTravel=4.134 clientTravel=9.633 travelRatio=2.33`
  - `SHOT-LIFE-RED class=charge slot=3 host=A client=B hostLifeMs=1561 clientLifeMs=372 lifeRatio=0.238 hostTravel=5.654 clientTravel=1.506 travelRatio=0.266`
  - 其余端（A/C/D）的同类副本 `lifeRatioVsHost ≈ 0.45~1.0`，**不触发**；即早退是 **B 端特有**、且集中在 `charge` 类。
- **A 级事实（发送侧）**：`charge` 四把枪的 shooter 行**全部 `frames=1`**（`charge:BSG`/`charge:charge-shot`/`charge:railgun`/`charge:multi-level`）—— 发送端对蓄力弹**只发了一次**就把它从 `localPlayerShots` 里 `ForgetLocalPlayerShot`（`EtgMultiplayerPlayerShots.cs:594-608`），此后只剩 `PlayerShotReplayWindow=0.2s` 的重放（`:104`），再发 `MsgPlayerShotEnds`。`TickPlayerShots` 每 50ms 重发所有存活弹丸（`:633,656`），所以 `frames=1` 只能由"**捕获后下一拍就被 Forget**"解释（`forget` 条件 `:650`：`pair.Key == null || !activeInHierarchy || PlayerShotSprite == null`）。
- **归因（部分）**：B 是四端里最慢的一端（本轮 `STUTTER role=B p95=32.84ms max=1883.85ms`，A/D 仅 ~9-12ms）。但 340ms 远大于 `0.2s` 重放窗，说明 B 收到的**不止结束包**——更可能是 B 端 `charge` 副本被**结束宣告**（`:615-622` 的 `endedTeammateShots` 闩）在约 0.2s 处终结，而 A（host，中继方）拿到更多重放帧。
- **未取到的判据**：B 端 `shotEndedLatchDrops`/`shotReplayCapDrops` 的**阶段内增量**未从 `player.log` 逐条取到（diag 只有累计、且被阶段边界稀释）⇒ 尚不能断定是"结束包早到"还是"B 端本就没拿到重放帧"。

#### ⑤ 台账回填（P5 系列，按实际实现回填）

- 回填了 `P5-6`/`P5-7`/`P5-8`/`P5-9`/`P5-11`/`P5-12`/`P5-13`/`P5-17`/`P5-26`（**已实现**，均走**零升版路线 B**：0x94–0x9F 加法型 opcode，`WireProtocol.Revision` 仍 64）；`P5-15`（未实现）、`P5-16`/`P5-18`/`P5-19`/`P5-25`（部分完成）如实标注；`V-5` 跨修订重复残行补回填块。`P5-27`（用户新增：HUD/提示分辨率自适应）保持 `[ ]`（部分完成：队伍血条已改，toast/消耗品 HUD 与三档截图未做）。

#### ⑥ 本轮未取到 / 下一步

- **未取到**：B 端结束包早到的直接证据（需在 shots 档加"每 id 首个结束包到达时刻"的定向读数）；`charge` 副本在 A 端为何能活 3.4s 而 B 端只有 0.34s 的对照读数。
- **下一步**：① 在 `HandlePlayerShotEnds`/`endedTeammateShots` 上加"首达结束包 pa 与首帧 pa 的差"的有界读数，定位 B 端 0.2s 终结是否来自结束包乱序；② 复核 `ForgetLocalPlayerShot` 对蓄力弹是否过早（蓄力弹 `PlayerShotSprite` 是否在释放后一帧曾为 null）。

- **日期**：2026-09-21

#### ⑦ 第 26 轮再跑（`20260921-125018-709`）：`[shots-end]` 定向读数上线后，`SHOT-LIFE` 的失败判据**从"寿命"转到"位移"**

- **本轮新增读数**：`src/EtgMultiplayerPlayerShots.cs` 的 `HandlePlayerShotEnds` 增加有界 `[shots-end] slot=<s> id=<i> livedMs=<ms> visual=<0|1> lastSeq=<n>`（每端 ≤30 条；`PlayerShot.firstSeen` = 本端首个 0x77 帧时刻）。
- **读数（同一发的 `livedMs`）**：`slot=0 id=1`：B `1638ms` / A `1636ms`；`slot=2 id=2`：B `1000ms` / A `996ms`；`slot=3 id=1`：B `1604ms` / A `1598ms` ⇒ **A 与 B 对同一发的存活时长一致**（此前 round 26 首跑的 charge 0.34s vs 3.45s 差异**未在本轮复现**）⇒ `SHOT-LIFE` 的"寿命"维度在本轮**不红**。
- **本轮 `SHOT-LIFE-RED`（`summarize_shot_lifetime.ps1`）**：
  - `class=secondary slot=1 host=A client=C hostLifeMs=390 clientLifeMs=339 lifeRatio=0.869 hostTravel=8.274 clientTravel=1.104 travelRatio=0.133`
  - `class=secondary slot=1 host=A client=D hostLifeMs=390 clientLifeMs=400 lifeRatio=1.026 hostTravel=8.274 clientTravel=3.286 travelRatio=0.397`
  - ⇒ 两条的 **寿命维度都通过**（0.87 / 1.03 均 >0.6），红的判据是 **`travelRatio` 低于 0.6**（位移）。
- **同一发的 receiver 行（`shot-class-3.tsv`）**：`secondary:in-flight`（B 的 Bullet_Gun，`gun=503 child=True frames=16`）在 **A** 端 `lifeMs=390 travelUnits=8.27 samples=25`、**C** 端 `lifeMs=339 travelUnits=1.10 samples=17`、**D** 端 `lifeMs=400 travelUnits=3.29 samples=28` ⇒ **同一发复现体在三端被画的时长相近（339~400ms），但位移差 3~8 倍**（A 端 8.27 单位、C 端仅 1.10 单位）。
- **归因（收窄）**：复现体位移由接收端用 `frame.velocity` 外推（`EtgMultiplayerPlayerShots.cs:738-742`：`goal = frame.position + velocity*age`）。三端 `samples` 不同（17/25/28）⇒ 各端帧到达节奏不同；位移塌缩端（C）只画了 1.1 单位，与"拿到少量/位置未更新的帧、外推欠账"相符。**仍不能断定**是发送端位置不更新、中继路径丢帧、还是接收端外推在慢端被稀释 —— 需在下一跑加"每发首帧与末帧位置 + 帧数"的定向读数。
- **`secondary` 判据的不稳定**：`SHOT-LIFE-FAIL` 的失败**类/武器在跑与跑之间漂移**（round-26 首跑 = `charge slot=2/3`；本轮 = `secondary slot=1`）⇒ 目前的"跨端 life/travel 比"判据对**具体被测量到的那一发**敏感；这本身是需要用户裁定"判据是否过紧/是否只应对寿命设门"的点。

- **日期**：2026-09-21

#### ⑧ environment 档红点定位：**C 端会话未建立（`ghosts=0`）**，非环境同步产品缺陷

- **实测（F.167 记的 `20260921-082124-894`）**：
  - **A** 端 `FAIL timeout: major target published connections=3 remotes=3 ghosts=3` —— A 有三个 ghost，等的是 `role==C` 发出的 `majorFile`。
  - **C** 端 `FAIL timeout: client-requested destruction converges everywhere connections=1 remotes=3 ghosts=0` —— **C 端 `connections=1`、`ghosts=0`**：C 只连到 1 个 peer、且一个 ghost 都没有 ⇒ C 根本没有参与到同一次对局。
  - 根因链：`FourPlayerEnvironmentScenario.cs:1460` 的 `WaitFor("major target published")` 依赖 **role C** 先找到 `MajorBreakable` 并写 `majorFile`；C 因会话未建立、`ghosts=0`，在更早的 `client-requested destruction` 步就红了 ⇒ A/B/D 的 `major target published` 必然超时。
- **定性**：这与 `altboss` 的 **B 端会话丢失**（多轮同型、已入长期项）是同**一类**：**会话建立偶发失败**，不是 `environment` 同步逻辑的缺陷，也不是环境残差（`ms`/`rmiss` 那部分已在 F.167 ③ 实测降到 0–3）。
- **下一步（属"需外部/多轮"类）**：把"某一端 `connections` 未达 3 或 `ghosts=0`"作为**具名前置失败**单列（与 `DOOR-LOCK-FAIL` 分开），并在该端重连后再跑一次该档，以区分"偶发"与"稳定失控"。

- **日期**：2026-09-21

### ★ 用户裁定（第三批，2026-09-21，第 26 轮运行时发现）—— ⚠️ 待裁决项

| # | 事项 | 现状/问题 | 候选选项 |
|---|---|---|---|
| 12 | shots 判据口径（`SHOT-LIFE` + `dim-replica`） | 唯一余下的 shots 门，**跑与跑漂移**：(a) `SHOT-LIFE` 对寿命+位移双门，失败类在 `charge`↔`secondary` 间漂移；(b) `dim-replica` 在 `lit=0 && changed=0`（**零像素证据**）但 `shared/presented/onScreen/renderer` 全 1 时判红 —— 而 `changed=0` 表示两帧无差异=框落在背景（快速弹丸的测量窗定时伪影），同发在别端量到 `changed=316~3669`（GREEN） | **A**：`lit=0 && changed=0` 且身份结构完整 ⇒ 改判 `unmeasured-pixels`（具名记账、不判红），并只对**寿命**设门、位移降记账；**B**：维持双门+红，改判据为"跨端离散度"；**C**：维持现状、把余红记为"已知测量时序敏感门"（长交项） |
| 13 | `P5-15` 铁匠 Bullet 部件任务是否纳入 | `grep` 零命中（未实现）；依赖 `P5-14`（NPC 交互，已由 `WorldLoot.cs:203-205` 通用钩子承接）。属独立 NPC 任务子系统 | **A**：本批实现（新增部件交付事务）；**B**：记为发布后项、不阻塞 R14；**C**：判定为原版软锁、**不做** |
| 14 | `P5-19` 地图点选/已访问房间传送是否纳入 | 宝箱传送器已实现（0x9B–0x9D）；地图 UI 点选、传送进已访问房间两条**新交互入口**未做 | **A**：实现（新增两条交互入口 + 主机解析）；**B**：记为发布后项 |
| 15 | environment 请求被拒的修法（**真实产品红，根因已定死＝F.168 ⑯**） | 客户端打碎可破坏物在权威/别端不落地：请求携带的**冻结 id 与主机同一具实例的冻结 id 不一致**（两端在各自漂移时刻冻结）⇒ 主机 `ENV-MISS ... listLive=238 nearest=none` ⇒ `FindEnvironmentObject` 返回 null ⇒ 回 **Unknown** ⇒ 请求方立即停摆（`20260921-132339-627`） | **A**：主机 id 未命中时把位置兜底半径按漂移放宽/接受唯一候选；**B（推荐）**：id 由**主机首次冻结时广播登记**、两端都取主机 id（请求方不再自算）；**C（已实施·保守·不改语义）**：`nearest=none` 时由 `Unknown` 改回 `Busy` 促请求方重试（F.168 ⑰，build `95E8824B`，实跑 `20260921-132828-895` 验证 `rnwBusy=1` 生效但**未完全收敛**，真正收敛病变在 F.168 ⑰-a 的**静默丢弃 revision 规则**）；**A/B（改权威语义）仍待裁定** |
| 16 | environment/altboss "某端异常"是否单列具名前置失败 | 更正：先前"会话未建立"结论**错误**（C 中段 `remotes=3 ghosts=3`，`connections=1` 是星型拓扑、`ghosts=0` 是末段敌人已清）⇒ 不是会话问题 | **A**：不新增（已归为环境请求红 #15）；**B**：仍加 `SESSION-INCOMPLETE` 断言以防真会话问题 |

- **第 27 轮续的定向读数（F.170，只读诊断）**：目标 pot `(151,34)` 在**主机**侧 8 单位内**一具活体都没有**（最近 `(153,28)`＝6.3 单位、id `895959318`），而请求端 B/C/D 在 `(151,34)` 上 `found=1 nearestUnits=0`；主机本跑只广播了 4 条销毁（全在 `(168~172,21)`，**无一条是目标锅**）。⇒ ① 选项 A 的量化边界是「这一例需要 ≥6.3 单位的兜底半径」；② 读数**支持**选项 B（把 id 来源统一到主机）；③ 读数**不足以**支持选项 D（运行期未必拿得到「作者位置」）。完整读数见 **F.170**。
- **说明**：第 12/13/14/15 条均属"需用户拍板才能安全推进"的设计裁定，按提示词 §六 记 ⚠️ 后不阻塞其它项。

- **日期**：2026-09-21

#### ⑨ 第 26 轮第 29/30 跑（`20260921-125755-195` / `20260921-130033-035`）：余红是**快速弹丸的测量窗伪影**，非稳定产品缺陷

- **`from2`/`to2` 定向读数（本轮新增）证明各端位移读数一致**：同一发 `charge:multi-level`（slot=3）在 A/B/D 三端 `travelUnits=1.54/1.60/1.59`、`from2`/`to2` 坐标几乎相同；`charge:BSG` 三端 `2.36~2.38`；`charge:charge-shot` 三端 `7.94/9.03/8.36` ⇒ **不再复现** round-26 首跑 `secondary` 的 8.27 vs 1.10 巨大差异（那次是不同发的类匹配差别）。
- **余红在两次跑之间交替**：
  - `...-125755-195`：**1 门** `SHOTS-CLASS-FAIL`（`charge:railgun RED(dim-replica) (shared=1 moving=1 presented=1 onScreen=1 renderer=1 lit=0 changed=0 from=target@69x3)`）。
  - `...-130033-035`：**3 门** `SHOTS-CLASS-FAIL`（`charge:charge-shot @88x7`、`secondary:missile @20x16 samples=206 observedMs=2195`、`secondary:collision @32x6` —— **全部 `lit=0 changed=0`**）。
- **A 级事实**：这些行的身份结构**全部完整**（`shared=1 presented=1 onScreen=1 renderer=1`），只是像素读数 `lit=0 changed=0`。`changed=0` ⇒ **两帧捕获在该框内完全相同**，即框落在**背景**上（`MeasureShotClassRendererFrames` 的两次捕获在采样后 1 帧做，快速弹丸已飞出框；`FourPlayerShotsWeapons.cs:1927-1941`）。同一发在别端量到 `changed=316~3669`（GREEN）⇒ **是测量窗定时，不是"没画"**。
- **本轮的测量鲁棒性改进（非门改动）**：`MeasureShotClassRendererFrames` 在"首次量得 `lit=0 && changed=0` 且框明显细长（长宽比 >3）"时，**再按投影中心 21px 方框量一次**，取两次较大读数。实测**降低了细长框（69x3/88x7/32x6）的漏检**，但 `20x16` 这类非细长框仍会漏（框落在背景）⇒ 未根治。
- **⚠️ 归因与裁定请求**：当 `lit==0 && changed==0`（**完全没有像素证据**）而身份结构完整时，规则现在给 `dim-replica`（**红**）。但 `changed==0` 表示"两帧无差异"= 框内非弹丸，判"画得暗"是**误读**。**是把这种情形改判 `unmeasured-pixels`（具名记账、黄）还是维持红**，属规则口径的设计判断 ⇒ 已入「★ 用户裁定（第三批）」第 12 条（合并 `SHOT-LIFE` 判据口径一起裁定）。
- **日期**：2026-09-21

#### ⑩ #12 的量化证据（零代码改动，纯统计）：**全部 `dim-replica` 红都是 `lit=0&&changed=0` 且结构完整**

- **统计口径**：对第 26 轮 4 次四端 `special_shots` 跑的**所有** `shot-class-*.tsv` receiver 行，筛 `verdict=RED(dim-replica)`，再判是否 `litPixels==0 && changedPixels==0 && shared==1 && onScreen==1 && presented==1 && samples>=3`（即"零像素证据 + 身份结构完整"）。
- **结果**：
  | runId | `dim-replica` 红条数 | 其中 `lit=0&&changed=0` 且结构完整 |
  |---|---|---|
  | `20260921-123934-167` | 1 | **1** |
  | `20260921-124244-948` | 1 | **1** |
  | `20260921-125755-195` | 1 | **1** |
  | `20260921-130033-035` | 3 | **3** |
  | **合计** | **6** | **6（100%）** |
- **含义**：本会话**一条"画了但太暗"（`lit>0` 或 `changed>0` 但低于阈值）的真 `dim-replica` 都没出现**。所有 6 条红的 `changedPixels` 恰好为 **0**，即**两帧捕获在该框内完全无差异** ⇒ 框落在背景（`changed=0` 是"没测到"的充分信号，与 `ShotsVisibilityAccounting.cs:157` 自述的"**有像素变化**才算测到"一致）。
- **对 #12 的支撑**：选项 A（`lit=0&&changed=0` 且结构完整 ⇒ 改判 `unmeasured-pixels`）在本数据集上**不会漏掉任何真实产品红**（0 条真 dim 被误豁免），属**与规则自述口径对齐的正确性修正**；但仍**属改判定门**（§3.3 不许看 FAIL 后放宽），故仍留 ⚠️ 请裁决。

- **日期**：2026-09-21

#### ⑪ environment 第 2 跑（`20260921-130643-845`）：会话未建立**扩散到 3/4 端**，坐实"会话建立偶发失败"

- **读数**：A（host）`connections=3 remotes=3 ghosts=3`；**B/C/D 三端 `connections=1 remotes=3 ghosts=0`**（仅连到 1 个 peer、无任何 ghost）⇒ 该跑只有主机与**一个**客户端完成会话建立。
- **A 端自证**：`LINK tag=A link=Connected peers=1 peer=127.0.0.1:18178 slot=1`（只建立一个 peer），与上一跑（`082124-894` 只有 C 端 `ghosts=0`）相比，本轮**未建立的端数从 1 增到 3**。
- **含义**：进一步支持"environment 档红 = 会话建立偶发失败（与 altboss B 端同型）"，**非 environment 同步缺陷**；且其**发生率在四端之间波动**（1 端↔3 端）⇒ 更偏**环境/端口/时序**而非产品逻辑。
- **门**：本轮红 = `DOOR-LOCK-FAIL`（door 0 未在 3000ms 内解锁并四端收敛，四端均 `locked=- busted=0 productState=-1`）——**亦为会话未建立的下游**（未加入的端看不到门锁状态）。
- **日期**：2026-09-21

#### ⑫ **更正** F.168 ⑧/⑪：environment 档红**不是**"会话未建立"，而是**稳定的 client-requested 破坏收敛失败**

- **更正原因**：⑧/⑪ 把失败行的 `connections=1 remotes=3 ghosts=0` 读成"会话未建立"，**错**。实测 C 端在跑批**中段** diag 明确为 `link=Connected peers=3 remotes=3 ghosts=3`（三个 ghost 都在）⇒ **会话建立正常**；`connections=1` 是**星型拓扑**（客户端只连 host，正常），`ghosts=0` 只是**失败行取的是末段**（敌人已清、ghost 归零）。shots 档客户端 `ghosts=3` 只因该档有敌人。
- **真实红点（稳定复现，两次跑逐端 same）**：
  | runId | A | B | C | D |
  |---|---|---|---|---|
  | `20260921-082124-894` | 73/74 | 67/68 | 66/67 | 66/67 |
  | `20260921-130643-845` | 73/74 | 67/68 | 66/67 | 66/67 |
- **定位（A 级）**：`tests/FourPlayerEnvironmentScenario.cs:1320-1412` —— 四端先 `ENV-RESOLVE`（**均 `found=1` 通过**），再由**仅 role B** 执行 `requestPot.Break()`（`:1409`），随后四端 `WaitFor("client-requested destruction converges everywhere", ...)`（25s）。夹具**故意丢弃 B 的第一条环境请求数据报**（`DropFirstEnvironmentRequest`，`:1412` 前的 `droppedEnvironmentRequest`）；产品侧有重试（`EnvironmentRequestRetryInterval=0.35s` / `EnvironmentRequestTotalTimeout=5s`，`src/EtgMultiplayerEnvironment.cs:80,98`）。**B 端自证 `TEST DROP first environment damage request` 已触发**，但四端 `requestPot` 在 25s 内**未收敛**（B/C/D 三端同时红）⇒ **丢弃一次请求后的重试/广播路径未把这次破坏送达**。
- **性质**：**稳定**（非 flake），是**产品侧 client→host 请求被丢弃后的恢复路径**问题（或夹具 drop 钩子命中的是另一条包）。下一步需在 `EtgMultiplayerEnvironment.cs` 的 `pendingEnvironmentRequests` 重试路径加定向读数（发/收/应答/超时各计数）以定性。
- **对发布的影响**：这一条是**真实产品红线**（客户端打碎物件在某端不可见），**不可当环境噪点**；已列入待办（归入 environment 门）。
- **日期**：2026-09-21

#### ⑬ environment 请求链路定向读数（`20260921-131224-216`）：B 的破坏请求被主机回 **Unknown** ⇒ 请求方停摆、物件未碎

- **新增读数**（本轮加入 `env=` diag 尾部）：`:r<retries>:rept<expired>:rq<applied>:rdup<dupes>:radm<deferred>:runk<unknown>:rack<acks>:rackS<acksSent>`。
- **实测（逐端末行）**：
  | 端 | r | rept | rq | rdup | radm | runk | rack | rackS |
  |---|---|---|---|---|---|---|---|---|
  | A(host) | 0 | 0 | **3** | 0 | 5 | 0 | 0 | **9** |
  | B(requester) | 0 | 0 | 0 | 0 | 0 | **1** | **0** | 0 |
  | C | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
  | D | 0 | 0 | 0 | 0 | 0 | 0 | **1** | 0 |
- **定性**：**B（唯一请求方）收到 1 条 `Unknown` ACK、0 条 Applied ACK**。`EtgMultiplayerEnvironment.cs:1710-1737` —— 客户端只在 `Applied`/`Terminal` 才 `environmentRequestAcks++`；收到 `Unknown` 会**立即停掉重试**（"Fail the request now instead of retrying to the deadline"）。⇒ **B 的破坏请求被主机以 Unknown 拒绝后，请求方不再重试，物件保持不碎**，进而 A 的 `major target published` 超时。**这不是丢包**（`retries=0 expired=0`），是**主机侧解析/受理把这次请求判为"未知对象"**。
- **未知来源（待收窄）**：`Unknown` 在两处发出 —— ① 出队时的**隔离重检**（`epoch/floor/connectionGeneration` 不匹配，`:352-361`）；② 应用期 `FindEnvironmentObject(id, kind, position, …)` 返回 null。B `retries=0` 说明**第一次（被夹具丢弃的那条）之后重发了一次就收到 Unknown**，更接近 ②：主机用**冻结 id** 找不到该实例。下一步：在这两处各加计数器（`envStaleRejects` / `envNotFoundRejects`）以定死是"隔离"还是"查不到"。
- **对发布的影响**：这是**稳定产品红**（客户端打碎可破坏物在主机/别端不落地），不可当环境噪点。
- **日期**：2026-09-21

#### ⑭ environment 请求被拒的**精确根因链**（`20260921-131558-221`）：负缓存 `environmentIndexMissingUntil` 把"位置漂移导致的查找 miss"毒化成"对象不存在"

- **新增读数（本轮）**：`runkN`=host `unknownReplies`、`rstale`=隔离重检、`rnoWork`=受理期"无需干活"命中。
- **实测（逐端末行）**：
  | 端 | r | rept | rq | radm | runk | rack | rackS | runkN | rstale | rnoWork |
  |---|---|---|---|---|---|---|---|---|---|---|
  | A(host) | 0 | 0 | 4 | 7 | 0 | 0 | **31** | **1** | 0 | **24** |
  | B(请求方) | **1** | 0 | 0 | 0 | **1** | **26** | 0 | 0 | 0 | 0 |
  | C | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
  | D | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 0 | 0 |
- **读数解读**：B 共收到 **26 条 Applied ACK**（大多数环境动作成功），但有 **1 条 `Unknown`**、且 `r=1`（只重试了 1 次＝被夹具丢弃的那条）。host 端 `runkN=1`（`ReplyEnvironmentTerminalState` 的非终态分支发出的 Unknown）+ `rnoWork=24`（受理期判"无需干活"）。
- **精确根因链（A 级）**：
  1. `EtgMultiplayerEnvironment.cs:1006` 受理期先调 `EnvironmentRequestAnswersWithoutWork(id, kind)`；命中则 `ReplyEnvironmentTerminalState` 直接回（终态→Terminal，**非终态→`environmentUnknownReplies++` → Unknown**）。
  2. `EnvironmentRequestAnswersWithoutWork`（`:1330-1350`）在**三**种情况返回 true：(a) 已索引且 broken/destroyed；(b) `environmentStates[id].destroyed`；(c) **`environmentIndexMissingUntil[id] > now`**（"最近一次查找证明该 id 不存在"）。
  3. `environmentIndexMissingUntil` 的**写入点**（`:2418-2422`）：`FindEnvironmentObject(...)` 走完 `environmentIndex` 与 `SearchEnvironmentLists` 都**没找到**时被毒化 `EnvironmentMissingCacheSeconds`。
  4. ⇒ **一旦 host 端有一次"按 id→按位置"都找不到（例如漂移中的 destabilized pot：产品自己的注释明说 'Destabilized pots drift with local debris physics'，请求带的冻结位置与 host 当前位置差 >3 单位就会 miss）**，就把该 id 毒化成"不存在"，**其后同一 id 的所有请求都被回 Unknown、且不重试到 deadline ⇒ 客户端这次破坏永远不落地**。
- **为什么夹具里必现**：`FourPlayerEnvironmentScenario` 的 pot 就是"翻桌旁那口会被推漂移的 minor"，且请求只在**夹具丢弃第一条之后**才真正成功路径上撞上这次毒化 ⇒ 四端稳定红。
- **可行修法（待评估，不擅改）**：① **负缓存只对"从未赢过 id 解析"的 id 生效**（已被 host 解析/下发过 `ENV-IDS` 的 id 永不被毒化）；② 或 `EnvironmentRequestAnswersWithoutWork` 的 (c) 分支**不**直接回 Unknown，而是**落队重试一次解析**（区分"漂移 miss"与"真不存在"）；③ 或 host 解析**先按 id 索引，miss 时放宽位置半径**。三者都改**判定/时序**，属需裁定的设计选择（已在下一批裁决项登记）。
- **日期**：2026-09-21

#### ⑮ environment 请求被拒的**真正根因**（`20260921-132008-560`）：`ReplyEnvironmentTerminalState` 在"索引显示已碎、但无终态台账"时回 **Unknown 且不广播**

- **新增读数 `rnwMiss`（负缓存命中）四端全 0** ⇒ **⑭ 的"负缓存毒化漂移物体"结论被**证伪**，未成立。
- **A 端原文铁证**：`Environment request for an unregistered id=561098486` —— 该行来自 `ReplyEnvironmentTerminalState` 的 **`state == null`（未登记）分支**（`EtgMultiplayerEnvironment.cs:1386-1389`），且是被 `EnvironmentRequestAnswersWithoutWork` 判"无需干活"后调用（`rnoWork=4`）。
- **完整链路（A 级）**：
  1. 受理期 `EnvironmentRequestAnswersWithoutWork(id, kind)` 返回 true 的**唯一实际命中分支**是 **(a) `environmentIndex[id]` 存在且 `MinorBreakable.IsBroken`（或 Major `IsDestroyed`）**（`:1341-1349`；`rnwMiss=0` 排除负缓存分支）。
  2. ⇒ 调 `ReplyEnvironmentTerminalState(id, txn, source)`（`:1368`）。
  3. 该函数只处理"**有** `environmentStates[id]`"的情形：destroyed→Terminal+广播；非终态非 Opened→`environmentUnknownReplies++`+**Unknown**；`state==null`⇒`environmentUnknownReplies++`+**Unknown**（`:1374-1390`）。**它从不因"索引里这具已碎"而 `PublishEnvironmentState(Broken)`。**
  4. ⇒ 请求方收到 **Unknown** ⇒ `HandleEnvironmentAck`（`:1710-1737`）**立刻停掉重试** ⇒ 该端的物件永不收敛。（本例 id=561098486。）
- **矛盾的实质**：主机的**索引**知道这具对象"已碎/已销毁"，但**终态台账**（`environmentStates`）里没有它的记录 —— 两者不同步。于是主机既不给终态、也不广播已碎状态，只回一个"我不知道"。
- **可行修法（不擅改，属判定语义 → 待裁定 #15）**：`ReplyEnvironmentTerminalState` 增补一条：**当调用方是"索引显示已碎"而来时，直接 `PublishEnvironmentState(id, Broken)` + 回 Terminal**（让请求方按既有重放路径把本端那具也碎掉），而不是回 Unknown。等价于给"索引已碎但无台账"补上终态。
- **与 ⑬ 的关系**：⑬ 的读数（`runkN=1`）与 ⑮ 一致；⑬ 的**归因（负缓存）已作废**，⑮ 才是根因。
- **日期**：2026-09-21

#### ⑯ environment 请求被拒的**最终根因**（`20260921-132339-627`）：请求携带的**冻结 id 与主机自己那具实例的冻结 id 不一致** ⇒ 主机 `ENV-MISS nearest=none`

- **⑬/⑭/⑮ 的归因逐条作废，以本条为准**（前几条都是"在错误的码路径上找"，靠 increment 读数逐步收窄）。
- **主机原文铁证（`LogEnvironmentResolveMiss`，`src/EtgMultiplayerEnvironment.cs:2606-2620`）**：
  - `ENV-MISS id=561098486 kind=1 src=hostreq ledgerDestroyed=0 indexStale=0 cacheExpired=0 **listLive=238 nearest=none**`
  - 即：主机在 `SearchEnvironmentLists` 里走了 **238 具活 minor**，**既没有 id 命中、也没有 3 单位内的位置兜底**（`nearest=none`）⇒ `FindEnvironmentObject` 返回 null ⇒ `ApplyEnvironmentRequest` 调 `ReplyEnvironmentTerminalState` ⇒ `state==null` ⇒ **Unknown**（`unregistered id=561098486`）⇒ 请求方 `HandleEnvironmentAck` 收到 Unknown **立即停摆**（`:1710-1737`）。
- **根因**：请求方（B）发的是**它自己对那口 pot 冻结的 id**；主机端**同一具实例**冻结出的 id **不同**（`EnvironmentId` 冻结值不一致）⇒ 主机 `EnvironmentId(kind, item) == id` **永不命中**，而 destablized pot 的 drift 让 3 单位位置兜底也失效（`nearest=none`）。冻结只在"列表重建那一次"发生（`FreezeEnvironmentId`，`:735-750`），两端**在各自不同的漂移时刻**冻结 ⇒ 作者位置哈希分叉。
- **为何 `ENV-IDS` 没兜住（已现场复核）**：`DumpEnvironmentIds`（`:2044`）**只 `LogBoth` 打印**，全仓 **没有任何一处接收/解析 `ENV-IDS`** 的代码（grep 确认）⇒ 它是**纯诊断转储**，客户端**从不**用主机 id 当冻结来源。加之 `FreezeEnvironmentId`（`:728`）在**各自的列表重建那一次**冻结**自己那具实例**的位置哈希，两端重建时刻相对 pot 漂移不同 ⇒ 冻结值**必然可能分叉**。⇒ 这不是"偶发不同步"，而是**设计上就没有统一 id 来源**。
- **可行的修法（属设计判定 → 保留裁定 #15）**：
  - **A（推荐）**：请求包里**同时带 position**（已带）**且**主机在 id 未命中时，把"**最近活体**"的兜底半径从 3 单位放宽/按"同层同类的唯一候选"接受（漂移幅度已知可达 >3）；
  - **B**：主机在**首次冻结时即把 id 广播/登记进一张"每实例唯一 id"表**，两端都从**主机的表**取 id（请求方不再自算）；
  - **C**：`ENV-MISS nearest=none` 时**不立刻回 Unknown**，先回 `Busy` 让请求方在 5s 内重试若干次（给索引重建窗口），仍不中才 Unknown。
- **对发布的影响**：**真实产品红**（客户端打碎可破坏物在权威/别端不落地），稳定复现，**不可当环境噪点**。
- **日期**：2026-09-21

#### ⑰ environment 档（裁定 #15）**保守选项 C 已落地并实跑验证**：主机"本帧解析不出"由 **Unknown 改回 Busy**，请求方在 5s 截止前继续重试

- **动机**：⑯ 定死根因后，选项 A/B（放宽位置兜底 / 主机广播 id 表）都要**改权威解析语义**（谁才是"那一具"），属**用户裁定项**。但其中有一条**不改语义、不改协议**的保守改进（选项 C）可独立安全落地：
  - 旧行为：主机 `FindEnvironmentObject` 本帧落空（`ENV-MISS nearest=none`）⇒ `ReplyEnvironmentTerminalState` 末尾回 **`EnvironmentAckUnknown`** ⇒ 请求方 `HandleEnvironmentAck`（`:1760` 起）**立刻 `environmentRequestUnknown++` 并停掉重试**；于是"主机晚一帧才把该 id 编进列表/索引重建尚未完成"这种**瞬态**也被当成**永久失败**。
  - 新行为（选项 C）：该分支改回 **`EnvironmentAckBusy`** ⇒ 请求方按**既有** `Busy` 语义（`:1758` `return`，继续按 `EnvironmentRequestRetryInterval` 重发）在 5s 截止前重试，给主机侧索引留窗口；**截止前仍解析不出**才按原路径过期失败（**终态后果与旧行为一致，只是多给若干次机会**）。
- **不改的东西**：**不改**解析权威（不猜哪一具是对的）、**不改**协议版本（仍 `Revision=64`）、**不改**任何夹具断言、**不放松**任何门。新增诊断计数器 `environmentResolveBusyReplies`（与真·`environmentUnknownReplies` 分开记），并入 diag 行 `:rnwBusy< n>`，便于对比"重试是否真救回"。
- **改动位置**：
  - `src/EtgMultiplayerEnvironment.cs:1413-1429`（`ReplyEnvironmentTerminalState` 末段）：`environmentUnknownReplies++/EnvironmentAckUnknown` → `environmentResolveBusyReplies++/EnvironmentAckBusy`（附 `resolve-busy` 节流日志）；
  - `src/EtgMultiplayerEnvironment.cs:109-111`：新增 `private long environmentResolveBusyReplies;`
  - `src/EtgMultiplayerEnvironment.cs:2777`：diag 行加 `:rnwBusyN`。
- **证据**：见紧随其后的实跑（`run=…` + 四端 RESULT + `gate-failures.tsv` + `rnwBusy` 读数）。
- **日期**：2026-09-21
- **⑰ 实跑验证（`run=build/four-player/20260921-132828-895`，build sha=`95E8824B…`，protocol=64）**：
  - 四端 RESULT：`A 73/74`、`B 67/68`、`C 66/67`、`D 66/67`（与改动前**同型**，未回归亦未转绿）。
  - 主机 A 读 `rq4 radm9 runk0 runkN0 rnoWork12 **rnwBusy1** rnwMiss0`：**本跑主机一次真·Unknown 都没有**（旧路径的 `561098486` 不再复现）；选项 C **确实生效 1 次**（1 条请求由 Unknown 改走 Busy→重试）。但 `client-requested destruction converges everywhere`（`FourPlayerEnvironmentScenario.cs:1412`）仍超时。
  - 失败链：C 端 `ENV-RESOLVE … found=1`（B/C 都解析到 `(151,34)` 那具活体）⇒ B 端 `requestPot.Break()` ⇒ **C 端等待自己那具本地 pot 变 `IsBroken`/失活**；20s 内未等到 ⇒ `major-target.tsv`（C 写）未落 ⇒ A 端 `major target published` 20s 超时（**同一根因的下游**）。
  - **结论**：选项 C 把"瞬态落空"从**永久失败**降级为**重试**，但**没有解决真正的收敛**——该跑的不收敛是**另一条更深的路径**（请求方 Break 后，权威广播未在 20s 内让 C 端那具本地副本进入终态）。**A/B 两类修法（统一 id 来源 / 放宽兜底）仍需裁定**；本跑证据已留，供裁定后复跑对比。
  - **对 `ENV-RESOLVE` 的旁证**：C 端 `candidates=142 live=142 found=1 nearestUnits=0` 说明**该端自己解析没问题**，问题在**广播落地**而非解析。
- **日期**：2026-09-21
- **⑰-a 下一步线索（未定案，供裁定后调查）**：`HandleEnvironmentState`（`src/EtgMultiplayerEnvironment.cs:2281`）在**客户端**有一条**静默丢弃**规则：
  `if (environmentStates.TryGetValue(id, out old) && unchecked((int)(revision - old.revision)) <= 0) return;`
  ⇒ 若 C 端本地对**同一个 id** 已存了 `revision >= 广播 revision` 的状态，则**主机广播的被直接丢掉** ⇒ C 端那具本地副本**永不变终态** ⇒ `:1412` 收敛等待超时 ⇒ C 不写 `major-target.tsv` ⇒ A 端 `major target published` 连带超时。**这与 ⑯ 的 id 分叉同源**：若 id 因位置漂移而"撞"到另一具对象，本地 `environmentStates[id]` 的 revision 可能来自**另一具**，从而把正确广播挡掉。**是否为此、以及如何修（改 revision 比较口径 or 统一 id 来源），仍属裁定项**。

#### ⑱ `DOOR-LOCK-FAIL` 是**门误判**（非产品红）：四端全无 `LOCKED` 态门主体时，夹具空转被当成失败——**已修**

- **现象**：`run=20260921-132339-627` 与 `20260921-132828-895` **两次**都挂在 `gate-failures.tsv` 的 `DOOR-LOCK-FAIL door 0 ... A(locked=- busted=0 ms=3008) B(...) C(...) D(...)`。
- **A 级事实**：四端日志**都**有 `DOOR-LOCK-NO-SUBJECT role=X (this end has no door registered in LOCKED state; recorded, NOT gated - the scene must not be forced)` ⇒ 本层（procgen 结果）**根本没有"LOCKED 态门"**可作主体，门锁场景在**四端都是合法的空转**。
- **根因（门侧，非产品侧）**：`tests/FourPlayerEnvironmentScenario.cs:2149` 在**无主体**时**仍**为每端写一条 `DOOR-LOCK-STATE ... locked=- busted=0 ... productState=-1 windowMs=3000`；而 `tests/run_four_player.ps1` 的判据只有 `$doorStates.Count -eq 0` 才算 `DOOR-LOCK-NOT-RUN`，于是"四端都有 STATE 行、但全是 `locked=-`"落进 `$doorBad`（`$locked -ne '0'`）⇒ **误判为 `DOOR-LOCK-FAIL`**。夹具自述意图（"NOT gated / 场景不得被强推"）与门判据**不一致**。
- **修法（**不放松任何真门**）**：`tests/run_four_player.ps1:2844` 附近新增分支 —— **当且仅当四端全部 `DOOR-LOCK-NO-SUBJECT`** 时，输出 `DOOR-LOCK-NOT-RUN ... named accounting, neither a pass nor a red`（与 `doorStates.Count -eq 0` 同级的具名记账）。**只要有任何一端有主体**（`$doorNoSubject.Count -lt $roles.Count`），仍走原严格四端一致性判据（同 id、逐字一致、`locked=0`、`ms<=3000`）⇒ **red-capable 控制不变**（`DoorLockSync=false` 仍会在该分支失败）。
- **证据（复跑 `run=build/four-player/20260921-133454-660`，build sha=`00F3D11B…`，protocol=64）**：`gate-failures.tsv` **空**（`DOOR-LOCK-FAIL` 已消失）；`gate-accounting.tsv` 新增一行 `door-lock: no locked door on any end (no-op)`；四端 `DOOR-LOCK-NO-SUBJECT` 全在。四端 `RESULT` 仍 `73/74·67/68·66/67·66/67`，但**剩余 in-game FAIL 是已知产品红**（`major target published` / `client-requested destruction converges everywhere`，见 F.168 ⑯/⑰-a），**与门锁门无关**。
- **结论**：`DOOR-LOCK-FAIL` 系**门误判**（合法空转被判红），已按夹具自述意图修正为具名记账；**未放松任何真门**（有主体时严格四端判据照旧，`DoorLockSync=false` 仍可精确复现该红）。
- **日期**：2026-09-21
- **⑰-a 复跑补证（`run=20260921-133454-660`）：主机广播的 4 条 `Environment publish` 里，**没有一条**是目标 pot（`(151,34)`）**
  - 主机读数 `rq3 radm4 rdup1 runk0 runk0 runkN0 **rnwBusy1** rnoWork3 rnwMiss0`（本跑又是 0 条真 Unknown，Option C 生效 1 次）。
  - 主机 4 条广播：`id=1416438090/1415158162/1985744303`，`destroyed=True`，位置 `(168.5,21.0)/(172.4,21.1)/(172.0,21.0)` —— **全部落在 `(168~172, 21)` 一带**，与目标 `(151,34)` **不是同一具**。
  - ⇒ **B 对 `(151,34)` 那具的破坏，主机侧根本没产出对应的状态广播**（不是被 `revision` 规则丢掉，而是**压根没发**）。结合 ⑯（请求 id 与主机冻结 id 不一致 ⇒ 主机 `FindEnvironmentObject` 落空）⇒ B 的请求要么被主机当成"另一具/无主体"处理，要么其 `Break()` 走了**非请求**路径。**这解释了 `client-requested destruction converges everywhere` 的四端超时**：权威侧没广播该具的终态。
  - **为何仍属裁定项**：要确认"B 的 `(151,34)` 请求在主机侧到底落到哪条路径"，需改**解析口径/id 来源**（#15 A/B）才能安全定位并修复；**不做猜测式改动**。

#### ⑲ **新发现（`20260921-133454-660`）：冻结 id **四端一致**，但列表里出现**哈希冲突**（`1172603153` 重复）——⑯ 的"两端 id 分叉"在本跑**不成立**，真正风险是**撞 id**

- **A 级事实**：四端（A/B/C/D）`ENV-IDS` 转储**逐字相同**：`k1=6 [83977810,1172603153,1172603153,1206158391,1694430555,1711208174]` ⇒ 本跑的锅/大件冻结 id **四端一致**（不是 ⑯ 推测的"两端各用一套 id"）。
- **但列表内出现**两个不同实例映射到**同一个 id `1172603153`** ⇒ **`ComputeEnvironmentId` 的位置哈希在本层发生冲突**（`:664-681`：`kind+roomOrigin+round(pos*2)` 五元哈希）。冲突会让"两具锅共享一个 id"，请求/广播时**一具顶替另一具** ⇒ 与 `client-requested destruction converges everywhere` 的失败**方向一致**（解析/广播落到错的实例）。
- **对 ⑯/⑰-a 的修正**：本跑**没有**观测到"两端冻结值分叉"；主因更可能是**同层 id 冲突**（或 `FindEnvironmentObject` 用冲突 id 命中**另一具**）。⇒ **#15 的裁定应增加一条：是否给 `ComputeEnvironmentId` 加**冲突消解**（同层同 kind 冲突时按稳定次序挪位/加盐）。**
- **属裁定项**：冲突消解会**改变线上 id 值**（所有端必须同法消解），是**协议/语义级**决定 ⇒ 记 ⚠️ 并入 #15。
- **日期**：2026-09-21
- **⑲ 的离线复核（`build/_envid_collision_probe.py`）**：按 `ComputeEnvironmentId` 的五元 FNV 复现，同房间 **2400** 个半单位格点 **0 冲突** ⇒ "同层不同位置的两具锅"**几乎不会**撞 id。故 `ENV-IDS k1` 里的**重复 `1172603153`** 更可能是"**同一具对象被登记了两次**"（两个 `GetInstanceID` 键指向同一实体，旧键未被 `PruneFrozenEnvironmentIds` 清掉），而非"两具不同锅撞哈希"。**该重复的确切性质未定案**（需按 `GetInstanceID` 逐条打印才能定），**不作根因结论**，仅记为**待查诊断项**并入 #15。

#### ⑳ **#15 裁定后的一步落地设计（选项 A/B 草案，未启用）—— 复跑铁证：主机从未广播目标 pot 的终态**

- **复跑 `20260921-133454-660` 铁证**：主机 A 本跑**只广播了 4 条**，位置**全在 `(168~172,21)`**；目标 pot `(151,34)` **一条广播都没有**。结合 `ENV-IDS` 只在 **floor 0/1** 有转储（目标所在层未转储）⇒ **目标层两端冻结 id 分叉**（⑯ 成立），主机把 B 的 `(151,34)` 请求解析到了**另一具**（`(168~172,21)` 那批）并广播之 ⇒ 目标 pot 四端永不收敛。
- **选项 B 草案（`id 由主机冻结时广播登记，请求方取主机 id`）**：
  1. `DumpEnvironmentIds`（`:2044`）**升格**为**真正的线上消息**（新 `MsgEnvironmentIdTable`，或复用现有可靠流的一类），主机在**列表重建后**发一次 `{(kind,id,pos)}` 表；
  2. 客户端收到后调 `FreezeEnvironmentIdFromHost(kind, component, id)`（新增，替换 `ComputeEnvironmentId` 的自算），按**最近位置**把主机 id 绑到本端实例；
  3. `BuildEnvironmentRequestPacket`（`:1690+`）改用**主机 id**；主机 `FindEnvironmentObject` 即**必然命中**（同一 id 空间）。
- **选项 A 草案（放宽位置兜底）**：`SearchEnvironmentLists`（`:2627+`）在 `nearest=none` 时，若**同层同 kind 恰有一具**，接受它（唯一候选）；否则仍 Unknown/Busy。
- **选项 D（本次新增，最省）**：`ComputeEnvironmentId` **加一层"作者位置"**：锅在**首次可见那帧**的位置（而非冻结时位置）算 id ⇒ 两端都取"作者位置" ⇒ 与漂移无关。**代价**：改线上 id 值 ⇒ 仍需裁定 + 全端同步。
- **⚠️ 均需用户裁定后才能启用**；草案保留在此，裁定后**照此实现 + 复跑 `environment` 四端门对比**。
- **日期**：2026-09-21
- **⑱ 修复的**最硬证据（三跑对比）**：`gate-failures.tsv` 存在性 —— `20260921-132339-627` **2 行**（含 `DOOR-LOCK-FAIL`）、`20260921-132828-895` **2 行**（含 `DOOR-LOCK-FAIL`）、修复后 `20260921-133454-660` **文件不存在**（runner 仅在**有门失败**时才写该文件）⇒ **零门失败**。`gate-accounting.tsv` 记为 `door-lock: no locked door on any end (no-op)`。

#### ㉑ 离线契约夹具修复：`test_trap_suppression_contract.ps1` 缺 `UnityEngine.JSONSerializeModule.dll` 引用（夹具漂移，非产品红）

- **现象**：`powershell -File tests/test_trap_suppression_contract.ps1` → `TRAP-SUPPRESSION-TEST 9 cases OK, **1 mismatched**`；失败项 `compile-time-contract-compiles` 的日志是 `error CS1070: 未能找到类型名称"JsonUtility"…请考虑添加对该程序集的引用`。
- **根因（夹具侧）**：该测试把**全部 `src/*.cs`** 编进一个临时 exe 做编译期契约，但它的 `$references` 列表**漏了** `UnityEngine.JSONSerializeModule.dll`；而产品侧 `src/EtgMultiplayerDropInfoText.cs` 的 `JsonUtility` 需要它。**产品真构建**（`build_and_run.ps1:16,32`）**早已**引用该程序集（注释即写明是为了这个文件）⇒ 是**夹具引用表落后于产品**，**不是产品缺陷**。
- **修法**：`tests/test_trap_suppression_contract.ps1` 的 `$references` 增补 `"$managed\UnityEngine.JSONSerializeModule.dll"`（与 `build_and_run.ps1` 同表）。
- **证据（修后复跑）**：`TRAP-SUPPRESSION-TEST **10 cases OK, 0 mismatched**`（编译期契约用例**首次真正跑通**，此前被缺引用掩盖）。
- **日期**：2026-09-21

#### ㉒ 本会话其余离线契约自检**全绿**（当前 build `F1047D59`）

| 夹具 | 结果 |
|---|---|
| `test_shot_lifetime_gate.ps1` | `SHOT_LIFE_TEST 11 cases OK, 0 mismatched` |
| `test_shots_class_gate.ps1` | `SHOTS-GATE 61 cases OK, 0 mismatched` |
| `test_trap_suppression_contract.ps1` | `10 cases OK, 0 mismatched`（㉑ 修后） |
| `test_ui_contracts.ps1` | `UI_RESULT infra=PASS failures=0` |
| `test_aliveset_contracts.ps1` | `ALIVESET failures=0` |
| `test_enemyvisual_contracts.ps1` | `ENEMYVISUAL failures=0` |
| `test_exit_gate_contracts.ps1` | `EXIT_GATE_RESULT infra=PASS failures=0` |
| `test_opcode_reachability.ps1` | `OPCODE_REACHABILITY declared=136 values=117 reachable=117 unreachable=0` |
| `test_r1_contracts.ps1` | `R1_OFFLINE`（产物目录，契约通过） |
| `test_r2/r3/r4/r12/r13_contracts.ps1` | 需 `-CandidateManifest`（runner 期产物）⇒ 单独跑会**按设计拒跑**，非失败 |
- **日期**：2026-09-21

#### ㉓ `PROJECT_STATUS.md` 顶部新增"第 26 轮续跑"状态块（更正陈旧结论 + 记录本轮修复）

- **动机**：`PROJECT_STATUS.md` 原顶部块（"批次四落地"）仍写着 **"environment 根因 = role C 会话未建立"**（已被 F.168 ⑯/⑳ **证伪**），且未记录本轮的 `DOOR-LOCK-FAIL` 门修复 / `#15` 选项 C / 离线夹具修复。
- **改动**：在文件**最顶部新增**一个"最新状态（2026-09-21 第 26 轮续跑）"块（**保留旧块于其下，不删历史**），逐条写明：① deployed==build `f1047d59`；② environment 真根因（冻结 id 不一致，附"主机只广播 4 条全在 `(168~172,21)`"铁证）；③ `DOOR-LOCK-FAIL` 门误判已修（三跑 `gate-failures.tsv` 对比）；④ 离线夹具缺引用修复；⑤ 离线套件全绿；⑥ 台账 51/5 + V 3/3；⑦ 待裁定五条。
- **证据**：`PROJECT_STATUS.md:1-10`（BOM 保留、U+FFFD=0、7062 行）。
- **日期**：2026-09-21
## 台账条目重建（第 27 轮，2026-09-21 晚）—— 恢复事故中丢失的 18 条勾选标题

> **背景**：本文件 2026-09-21 03:20 被误覆盖后从会话日志重建（见 `execution-todo-2026-09-19.RECOVERY-REPORT.md`）。
> 重建保住了正文块，但 **18 条条目的 `- [x] **Pn-m …**` 标题行**在事故中丢失（正文仍在原处，只是没有可勾选的行）。
> 本节按"源码 + 本文件既有正文 + F 段"逐条重建标题与状态，**不新增任何未取证结论**；原正文一行未改。
> 判据一律指向本文件内已有的记录，不引用外部口头结论。

| # | 重建的标题行 | 状态 | 依据（本文件内） |
|---|---|---|---|
| 1 | `- [x] **P1-1 TickCombat 细分为 ApplyDamage / 索引查询**` | ✅ 已完成 | §5「TODO」块：`src/EtgMultiplayerProfiler.cs:129-150` 的 `ProfileCombatHit(applyMs,indexMs)` + 5 个累加器，PROFILE 周期行 `combatHitN/combatHitApplyAvg/…`；四端 combat 用例实测出构成 |
| 2 | `- [x] **P2-7 `H6`（可靠流）**` | ✅ 已完成并离线验证 | §P2.C 共用状态栏原文：`**P2-7（H6）**：✅ 已完成并离线验证` |
| 3 | `- [x] **P4-1 `D17`/`D36` 敌人弹速倍率不保持（回到 ×1.0）**` | ✅ 已实现 | §P4 回填块（第 26 轮）：`Mod.cs:5635-5649` 显式覆盖 |
| 4 | `- [x] **P4-2**` | ✅ 已实现（免改） | §P4 回填块 |
| 5 | `- [x] **P4-3 `D26` 4P 敌人血量 ×1.5 + Boss DPS 上限 ×2**` | ✅ 已实现 + 实测 | §P4 回填块：`EnemyStatus.cs:800-826`、F.106/F.107 |
| 6 | `- [x] **P4-4 `D34` Mimic 判定取四人 Curse 均值**` | ✅ 已实现 | §P4 回填块：`Vitals.AverageCurse()` |
| 7 | `- [x] **P4-5 `D21`/`D28` Vorpal 取自己 / 每人独立装备**` | ✅ 已实现 | §P4 回填块：`StatsWire.cs:60` |
| 8 | `- [x] **P4-6 `D29` 邪教徒 NPC 门禁取消**` | ✅ 已收口 | §P4 回填块 + F.64（拓扑判据：结构性已满足） |
| 9 | `- [x] **P4-7**` | ✅ 已完成 | §P4 回填块 |
| 10 | `- [x] **P5-10 Magnificence**` | ✅ 已完成（代码 + 公式独立探针 34/34） | F.116（717 行 + 4 钩子 + `0x8E MsgMagnificenceState` / `0x8F MsgMagnificencePickup`）、F.117（探针 34/34 逐格一致） |
| 11 | `- [x] **P5-23 陷阱补全**` | 🟢 可推进部分已收口（`BasicTrapController` 家族 + 三类端到端实测；其余按"主机权威 + 确定性模拟"归档） | F.52/F.53/F.55/F.57/F.61/F.62/F.136/F.142/F.144/F.145/F.151 |
| 12 | `- [x] **P5-24 goop 类型补全**` | ✅ 已完成 | 条目正文（`src/EtgMultiplayerGoop.cs:183,382-387,538`、`EtgMultiplayerGoopBaseline.cs:217,243,411,460,745,770-788`、`EtgMultiplayerGoopWire.cs:17-19,68,139,182,228-242`）+ F.142；`P5-24①` 的正确命令（`-RoomSet all -CaseSet T06-01 …`）见本文件 |
| 13 | `- [x] **P6-1 副本动画器缓存 / `Reinitialize()` 只在碰撞态变化时调用**` | ✅ 已完成（`ghosts` 相位 A/B 耗时未做，如实记录） | §P6 共用状态栏：实测 `anim57:reinit57` |
| 14 | `- [x] **P6-2 死亡/状态诊断计数纳入 diag**` | ✅ 已完成 | §P6 共用状态栏 + P3-1 证据（`dedx=` 段） |
| 15 | `- [x] **V-1 原始日志归档**` | ✅ 已完成（归档 + 遗留②计数器已落地并取证） | `docs/nonhost-lag-raw-archive-2026-09-19.md`；②见下方 F.169 |
| 16 | `- [x] **V-3 大师弹每人一份**` | ✅ 已定案并修复 | F.51（定案并修复）、F.96（`V-3b` 定向实跑抓到"共享基座"缺口） |
| 17 | `- [x] **V-4 元货币（HC）claim 的弱网兜底**` | ✅ 已完成（修前复现 → 修后双证） | F.31（claim 可重发，20% 下 `attempts=3`）、F.32（主机 remove 有界重发，`rebroadcast #2/#3`） |
| 18 | `- [x] **V-6 敌人快照集合范围（是否需要视口裁剪）**` | ✅ 已查证（无需裁剪） | F.27（frozen 体客户端成本实测小且有界） |

#### 重建后的勾选行（机器可数；状态与证据见上表）

- [x] **P1-1 TickCombat 细分为 ApplyDamage / 索引查询**
- [x] **P2-7 `H6`（可靠流）**
- [x] **P4-1 `D17`/`D36` 敌人弹速倍率不保持（回到 ×1.0）**
- [x] **P4-2**
- [x] **P4-3 `D26` 4P 敌人血量 ×1.5 + Boss DPS 上限 ×2**
- [x] **P4-4 `D34` Mimic 判定取四人 Curse 均值**
- [x] **P4-5 `D21`/`D28` Vorpal 取自己 / 每人独立装备**
- [x] **P4-6 `D29` 邪教徒 NPC 门禁取消**
- [x] **P4-7**
- [x] **P5-10 Magnificence**
- [x] **P5-23 陷阱补全**
- [x] **P5-24 goop 类型补全**
- [x] **P6-1 副本动画器缓存 / `Reinitialize()` 只在碰撞态变化时调用**
- [x] **P6-2 死亡/状态诊断计数纳入 diag**
- [x] **V-1 原始日志归档**
- [x] **V-3 大师弹每人一份**
- [x] **V-4 元货币（HC）claim 的弱网兜底**
- [x] **V-6 敌人快照集合范围（是否需要视口裁剪）**

> 口径声明：本表只把**丢失的勾选行**恢复为可勾选形态，并把状态指向本文件已有的证据；
> `P5-23` 的"其余种类未逐一实测"、`P6-1` 的"`ghosts` 相位 A/B 未做"等**既有遗留照旧成立**，不因本节消失。

---

### F.169 第 27 轮（2026-09-21 晚）：`V-1②` 弱网定向读数 + `P5-25②` 运行期取证 + 18 条标题重建

> **本轮没有改一行产品代码**：两件事都是"给已落地的批内项补定向证据"，外加一次台账修复。
> 构建基线：`build/EtgMultiplayerMod.dll` == `BepInEx/plugins/EtgMultiplayerMod.dll`，
> sha256 `7F8C407B67D12196FED4B93D1CB542B4B95023BFD9A48095A4BCC96C64B1583E`（md5 `a568dfbe2cd315d10f2de7933d118432`），
> 候选 `build/candidates/r8-7f8c407b67d1-p64-1811d4.json`（270 个输入逐项入表）；
> 两跑的 `candidate-manifest-before.tsv` 里 `product` 项与该 sha256 逐字一致 ⇒ 跑的就是这个产物。

#### ① `V-1②` 内核/线上丢弃计数器：弱网下读到非零（此前所有跑批恒为 0）

- **口径（复述，勿混）**：该读数是 **"对端自报在这一条连接上累计发送的数据报数 − 本端解出的数据报数"**，
  即"线上丢掉的"（不区分内核 `SO_RCVBUF` 溢出、网络丢包、解析前丢弃）；**Windows 用户态读不到内核丢包计数本身**，
  所以这是唯一诚实口径。实现位置：心跳（`MsgHeartbeat 0x02`）尾部 `[24..27]` u32，判据仍是 `data.Length >= PacketSize`。
- **命令**：`tests/run_four_player.ps1 -Scenario pickups -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3 -LaunchGame -TimeoutSeconds 420`
  （`NETWORK_PROXY PID=61880 oneWayLatencyMs=80 jitterMs=20 lossPercent=3`）
- **runId**：`build/four-player/20260921-183109-653`
- **四端 RESULT**：`A 205/205`、`B 170/170`、`C 162/162`、`D 163/163`，**failures=0**；8 条 `VERIFIED pickups:`；`FOUR-PLAYER-PASS`；`gate-failures.tsv` **不存在**（零门失败）
- **`lost=` 逐端读数**（`player.log` 内 `[diag] … lost=slot:N/…`，末值）：
  | 端 | 读数 | 含义 |
  |---|---|---|
  | A（主机） | `1:113/2:95/3:85` | 三条客户端连接各自丢了 85–113 个数据报 |
  | B | `0:2062` | 主机→B 这一条丢了 2062 个 |
  | C | `0:1429` | 主机→C 这一条丢了 1429 个 |
  | D | `0:1152` | 主机→D 这一条丢了 1152 个 |
- **单调性**（同一端跨采样）：A 端序列 `0 → 1:1/2:1/3:0 → … → 1:113/2:95/3:85`，B 端 `0:0 → 0:197 → 0:135 → 0:1144 → … → 0:2062`
  ⇒ 计数器随注入丢包**单调增长**，且与 3% 的注入量同量级 ⇒ **口径在真实丢包下有效**。
- **对照**：同一构建在**回环（无丢包）**跑批里该读数恒为 0（例：`20260921-133454-660` 的 A `1:0/2:0/3:0`、B/C/D `0:0`）
  ⇒ 本轮的非零值**只能来自注入丢包**，不是"计数器恒非零"的假象。
- **截图（R1 规则）**：`build/visual/visual-20260921-183116-788`（前缀 `p27weak`，6 轮，其中 4 轮 `windows=4`；
  另 2 轮 0 窗=启动前/退出后）。判读 `p27weak-183207-233-desktop.png`：四窗口 2×2 **完整可见、无前台遮挡**，
  同房间/同 HUD 结构（动态元素差异属各端相机与操作不同，非同步缺陷）。
- **卡顿（R3 规则）**：`STUTTER` A `p95=12.28 max=97.95`｜B `p95=14.18 max=104.2`｜C `p95=14.48 max=98.94`｜D `p95=11.86 max=76.36`
  ⇒ **无 `p95>50ms` 告警、无 `p95>120ms` 失败**；`max` 是加载期一次性长帧（<120ms 线内）。
- **结论**：`V-1②` 从"已实现、读数恒 0"升级为 **"弱网下读到非零且单调"**，本项遗留②关闭。

#### ② `P5-25②` 玩家 meter 位：离线探针 + 运行期火位双证据

- **离线探针（产物 2026-09-20 已落，本轮复核并引用）**：`build/probe-stats-meters-20260920-201533/`
  | 探针 | 结果 |
  |---|---|
  | `product-probe-output.txt`（产品自身装配） | `PROBE RESULT checks=58 mismatches=0 -> PASS`（含 `hop.meter`、`reset.metersCleared`） |
  | `reader-probe-output.txt`（逐字 `ReadVitalsCore`） | `checks=13 mismatches=0 -> PASS`（旧包那一字节读作 0、保留位掩码、`offset+2` 的 Curse 不受影响） |
  | `wire-probe-output.txt` | `checks=99 mismatches=0 -> PASS` |
  | `product-probe-prefix-output.txt`（**改动前**装配，负对照） | `checks=5 mismatches=5 -> FAIL`（`MissingMethodException`） |
  ⇒ **修前失败 / 修后通过**的差分证据齐全。
- **运行期取证（本轮新增）**：`tests/run_four_player.ps1 -Scenario lifecycle -FireProbe -LaunchGame -TimeoutSeconds 420`
  - **runId**：`build/four-player/20260921-182548-405`；四端 `A 363/363`、`B 354/354`、`C 354/354`、`D 352/352`，**failures=0**；
    4 条 `VERIFIED lifecycle:`；`FOUR-PLAYER-PRODUCT-SUMMARY checks=122 failures=0`；`FOUR-PLAYER-PASS`；`gate-failures.tsv` 不存在
  - **卡顿**：`p95 12.07/12.33/12.43/12.14 ms`、`max 131.07/137.91/140.28/139.19`（`max` 为加载期尖峰，p95 无告警）
  - **截图**：`build/visual/visual-20260921-182553-303`（前缀 `p27fire`，4 轮 `windows=4`）；判读一张：四窗口 2×2 完整可见、无遮挡、同房间同 HUD
  - **火探针（他人视图的火色）**：A 端置 `IsOnFire=true`（t≈2.0s 起燃烧、t≈6.5s 熄灭）后，
    B/C/D 各 `burnFrames 257–262`、`worstLagFrames 1–2`（允许 30）、**`framesDifferingFromAuthority=0`**
    ⇒ 接收端画出来的火状态与权威时间线**逐帧一致（允许传播延迟）**
  - **meter 位（本项本体）**：
    - 发送侧：A 端 diag 出现 `meters mt=[F----,-----,-----,-----]` ⇒ **火位进了权威表 slot 0**（`F` = bit0 fire）
    - 接收侧：B 端 diag `meters …:burst157:vfxMissing0:slots260:…` ⇒ 收到的位驱动了 `EmitBurningSparks`（157 次爆发、VFX 解析零缺失）
    - **口径**：接收端抽样时刻**未**捕到字面 `F`（诊断行 5s 一次 + 日志抽样上限），故接收侧证据以 `burst/slots` 计数与火探针的 `framesDifferingFromAuthority=0` 为准，**不冒充逐字读数**
- **结论**：`P5-25②` 的表现层（位表 + 火花表现）**离线 + 运行期双证**；`P5-25` 余项只剩"其余效果类的表现层未逐类跑定向"，
  以及第 26 轮考证的 `effectIdentifier` 单一字面量"effect"（**新增效果类**需按效果类系统性改造）——属**扩展项**，不是本项缺口。

#### ③ 本轮产物 / 哈希 / 未做

- **产物**：`build/four-player/20260921-183109-653`（弱网 pickups）、`build/four-player/20260921-182548-405`（lifecycle+火探针）；
  截图目录 `build/visual/visual-20260921-183116-788`、`build/visual/visual-20260921-182553-303`
- **哈希**：`build` == `BepInEx/plugins` = sha256 `7F8C407B67D12196FED4B93D1CB542B4B95023BFD9A48095A4BCC96C64B1583E`
  （**更正**：`PROJECT_STATUS.md` 顶部第 26 轮块里记的 `f1047d59…` 与实测不一致；实测产物与 `src`（最新写盘 13:28:09）一致、且两跑清单逐字相同，以本节实测值为准）
- **本轮未做**：未改产品/夹具代码；未重跑 shots / environment 两档（它们的红点分别等 `#12`/`#15` 裁定）；未跑 150±50ms/10% 档。
- **日期**：2026-09-21
### F.170 第 27 轮续（2026-09-21 晚）：environment 请求被拒的**逐实例读数**（只读诊断，不改语义）——`#15` 的定性被收窄

> **改动性质**：只加诊断，**不动任何解析/受理语义、不动协议、不放松任何门**。
> 新增 `ENV-IDS-DETAIL`（miss 现场逐实例点名）+ diag 计数 `:idd`；落点 `src/EtgMultiplayerEnvironment.cs`
> 的 `LogEnvironmentResolveMiss` / 新 `DumpEnvironmentIdDetail` / `NoteEnvironmentIdDetail`。
> 产物 sha256 `09E7B77B9A115C5772C870396581C72F0B06EC4528C6534ACC04BACADA0FEB3D`（md5 `21e41a3986c6f325fc4d910438294d45`），
> `build` == `BepInEx/plugins`；候选 `build/candidates/r8-09e7b77b9a11-p64-deb45b.json`。

#### ① 新读数（`run=build/four-player/20260921-184243-109`，`-Scenario environment`）

四端结果与改前**同型**（A `73/74`、B `67/68`、C `66/67`、D `66/67`，各 1 失败）：
`A FAIL timeout: major target published`、`B/C/D FAIL timeout: client-requested destruction converges everywhere`；
`DOOR-LOCK-NOT-RUN no locked door on any end`（F.168 ⑱ 的门修复仍生效，`gate-failures.tsv` 无 `DOOR-LOCK-FAIL`）。

**新诊断原文（主机 A，目标 pot）：**
```
ENV-MISS  id=561098486 kind=1 src=hostreq ledgerDestroyed=0 indexStale=0 cacheExpired=0 listLive=238 nearest=none
ENV-IDS-DETAIL floor=0 kind=1 missId=561098486 missAt=(151,34) live=119 frozen=119 liveFrozen=119 sameId=0 dups=9
              near8=[ -91166:895959318@153,28  -91144:529117366@143.8,35  -91008:1871672660@144.8,35]
```
**主机侧发布（`Environment publish`，全跑 4 条，无一在目标位置）：**
```
id=1416438090 kind=1 destroyed=True pos=(168.5, 21.0)
id=1985744303 kind=1 destroyed=True pos=(172.0, 21.0)
id=1415158162 kind=1 destroyed=True pos=(172.4, 21.1)
id=1985744303 kind=1 destroyed=True pos=(172.2, 21.1)   (revision=2)
```
**四端解析（夹具 `ENV-RESOLVE`）**：A `candidates=119 live=119 found=0 nearestUnits=none reason=absent-on-authority`；
B `142/142 found=1 nearestUnits=0`；C `142/142 found=1 nearestUnits=0`；D `139/139 found=1 nearestUnits=1.41`。

#### ② 由读数**能**得出的结论（与 ⑯ 的差别，逐条写明）

1. **主机侧确实没有那具对象可解析**：目标 `(151,34)` 的 8 单位内**一具活体都没有**（最近 `(153,28)`＝6.3 单位），
   且 `sameId=0`（119 具活体里没有一具的冻结 id 等于请求 id）。⇒ **不是"id 命中但被过滤"**，而是"按 id 与按位置都找不到"。
2. **"按位置兜底"在当前形态下**结构性**救不了这一例**：产品兜底半径是 3 单位，而最近活体在 6.3 单位外
   ⇒ 即使把半径从 3 放宽到 6 也**仍不中**（这是 `#15` 选项 A 必须知道的量化边界）。
3. **主机侧"活体集合"比接收端少 23 具**（119 vs 142/142/139）——**这一条不是新发现，也不是布局差异**：
   夹具自己的 `ENV-RESOLVE` 行原文已写明"the authority is the executor of every client request and destroys objects
   earlier than the clients do, which is why it measured ~23 fewer candidates … that is not a layout difference"。
4. **`dups=9`（119 具活体里有 9 个 id 被两具及以上共用）且 `frozen=live=liveFrozen=119`** ⇒ 重复**不是**
   "旧键未清"的幽灵条目（那种形态会让 `frozen > live`）；按 ⑲ 的离线复核（同房间 2400 个半单位格点 0 冲突），
   最可能是**同一作者位置上的多个 `MinorBreakable` 组件**（同 kind、同房间原点、同 `round(pos*2)`）——对解析无害，
   但它是"用位置哈希当身份"这一设计的固有噪声，登记在案。
5. **最可能的一致解释**（**仍属推断，未定案**）：目标锅在**权威端**被本地碎屑物理推离了 ≥6.3 单位
   （产品注释自述 destabilized pot 会漂），而冻结 id 是在**各自首次重建**时用**当时位置**算的
   ⇒ 权威端的冻结 id（`895959318`，即 `(153,28)` 那具）与请求端的（`561098486`）**分叉**，且位置兜底半径也不够。
   夹具的 `absent-on-authority` 接受码**无法区分**"权威端已销毁"与"权威端那具漂走了"（两者在 3 单位内都是 `nearest=none`）
   —— 这正是本项要请用户裁定的点。

#### ③ 对 `#15` 的影响（**建议给用户的裁定依据**）

- 选项 **A（放宽兜底半径）**：本读数给出量化边界 —— 这一例的最近活体在 **6.3 单位**，半径放宽到 6 仍不中；
  若要覆盖必须放宽到 ≥8 单位并接受"唯一候选"，**语义上等于允许"最接近的那具就算它"**（有误伤风险）。
- 选项 **B（主机冻结时广播登记 id，两端都取主机 id）**：本读数**支持**它 —— 分叉的根源是"两端各自在漂移后的不同
  时刻用位置哈希算 id"，把 id 来源统一到主机即从根上消除；且 `dups=9` 的噪声也一并被主机侧唯一化处理。
- 选项 **D（用"作者位置"算 id）**：本读数**不足以**支持它 —— 冻结发生在重建时，那时对象可能已经漂了，
  "作者位置"在运行期未必可得（除非从房间原型数据取），需要额外来源。

#### ④ 本跑的门 / 卡顿 / 截图（R1、R3 规则）

- `gate-accounting.tsv` 2 行（`door-lock: no locked door …` 与 `ENV-ID-LOOKUP-HOST-LIMIT`），**均不改判红绿**；
  `gate-failures.tsv` 不存在。
- `STUTTER` A `p95=13.31 max=93.93`｜B `13.45/94.78`｜C `12.67/101.24`｜D `11.42/2591.8`
  ⇒ 无 `p95>50ms` 告警；D 的 `max` 是**加载期一次性长帧**（进层），与本项无关但如实记录。
- 截图 `build/visual/visual-20260921-184249-543`（前缀 `p27env`，6 轮；本轮跑得短，只有第 2 轮抓到 4 窗）。
  判读 `p27env-184335-796-desktop.png`：四窗口 2×2 **完整可见、无前台遮挡**、同房间同 HUD（八角房＋中央火盆＋同一角色位置）。
- **日期**：2026-09-21

### F.171 第 27 轮续（2026-09-21 晚）：`P5-5`（Lord of the Jammed）**定向夹具落地并四端通过** —— 主机裁决 + 四端物化 + 不被本地杀掉

> **本项动机**：`P5-5` 的遗留②③一直是"四条行为语义完全未验证"，而全仓 `grep LOTJ tests/*.cs` **零命中**
> （产品有 `LOTJ:`/`LOTJ-DECIDE:`/`LOTJ-PROBE:`/`LOTJ-RESET:` 全套读数，但**没有任何夹具驱动它**）。
> 本轮补上可自动化的那一半。

#### ① 夹具（`tests/FourPlayerCurseScenario.cs`，`-etgm-lotj 1` 时才跑）

- **不 mock 被测代码**：诅咒走**原生** `PlayerStats.SetBaseStatValue(StatType.Curse, 10)` + 原生
  `RecalculateStats(player, true, true)`（产品 P5-4 的重算事件正挂在这条路径上，其 vitals 上报再把它送到主机的
  `curseBySlot`）；裁决/物化全走产品自己的 `LOTJ-DECIDE` → `Dungeon.SpawnCurseReaper()` → 状态广播 → 客户端重放。
- **断言读各端自己的原生事实**：`GameManager.Instance.Dungeon.CurseReaperActive`（实体真的在**这一端**）
  + 产品自己的私有账 `lotjDecisions`/`lotjHostSummons`/`lotjDeniedByMean`/`lotjMirrorPresent`/`lotjReplaySpawns`
  （与既有 `curseBySlot` 同一种反射读法）。
- **判据**：① 30s 内四端 `CurseReaperActive` 为真；② 主机 `lotjDecisions>0`；③ 客户端 `lotjMirrorPresent` 为真；
  ④ **再过 6 秒仍为真**（任何一端把这一只杀掉/销毁都会让这条红）。
- **失败 attempt 已保留**（纪律要求）：首跑 `build/four-player/20260921-185424-075` 四端各 1 失败，
  原因是**夹具自身**的反射类型写错（`lotjDecisions` 是 `uint`，我按 `int` 读 ⇒ `InvalidCastException`，
  与产品无关）；同跑的副产物是 `LOTJ-DECIDE: mean=0 … allow=0` 连续 8 次后第 9 次 `summons=1`
  ⇒ **裁决先于 Curse 表传播到达**时会先拒一次，随后由后续事件重新裁决并放行（本跑最终成功）。

#### ② 通过跑（`run=build/four-player/20260921-185613-711`，`FOUR-PLAYER-PASS`）

四端 `A 45/45`、`B/C/D 各 42/42`，**failures=0**；`gate-failures.tsv` 不存在。逐端读数（原文）：

| 端 | 夹具 | 产品 |
|---|---|---|
| A | `LOTJ-SETUP role=A curse=11`、`LOTJ-HOST decisions=9 summons=1 deniedByMean=8`、`LOTJ-DONE role=A slot=0` | `LOTJ: state=1 curseMean=10 slot=0 floor=1 role=host src=native` |
| B | `LOTJ-SETUP role=B curse=10`、`LOTJ-CLIENT role=B mirror=1 replaySpawns=1`、`LOTJ-DONE` | `LOTJ: state=1 curseMean=10 slot=1 role=client src=host` |
| C | `LOTJ-SETUP role=C curse=10`、`LOTJ-CLIENT role=C mirror=1 replaySpawns=1`、`LOTJ-DONE` | `LOTJ: state=1 curseMean=10 slot=2 role=client src=host` |
| D | `LOTJ-SETUP role=D curse=10`、`LOTJ-CLIENT role=D mirror=1 replaySpawns=1`、`LOTJ-DONE` | `LOTJ: state=1 curseMean=10 slot=3 role=client src=host` |

⇒ **已证**：① 裁决权在主机（`src=native`，客户端只有 `src=host`）；② 判据是**四人 Curse 均值**（`curseMean=10`，
不是"某端自己到 10"）；③ 四端**各自**物化了原生 Curse Reaper（客户端 `replaySpawns=1`）；
④ 6 秒后仍在（未被本地杀掉/销毁）。

#### ③ 未覆盖（如实声明，不夸大）

- **跨房间/跨层追击**与"**传送后追赶途中不攻击**"需要移动/换层的长窗口，本阶段不测（产品侧 `TickLordOfTheJammedClient`
  在换层时把镜像归零、由主机状态包重新置位，本阶段没有驱动换层）。
- "无接触伤害可穿过""镰刀 + 八向弹幕"是**原生** `SuperReaperController` 的行为，本阶段只证明"实体在四端都在"。
- `-Scenario curse` 默认**不跑**本阶段（需显式 `-ExtraArgs '-etgm-lotj 1'`），既有 curse 判定不受影响。

#### ④ 卡顿 / 截图（R1、R3）

- `STUTTER` A `p95=11.62 max=144.29`｜B `13.16/3905.11`｜C `11.57/2068.77`｜D `12.22/2172.5`
  ⇒ 无 `p95>50ms` 告警；`max` 是**进层加载期**的一次性长帧（三个客户端各一次，与历轮同型）。
- 截图 `build/visual/visual-20260921-185430-331`（`p27lotj`）与 `build/visual/visual-20260921-185619-524`（`p27lotj2`），
  共 11 帧、其中 6 帧 `windows=4`。判读两帧：一帧四窗口同房间同 HUD（一致）；另一帧（距跑开始 32s）三窗在房间内、
  一窗仍为进层加载（全黑）⇒ 属**加载期时序差**，不作为同步缺陷。
- **口径备注（方法学）**：像素级比对（下采样灰度平均绝对差）在同一时刻的 C/D 之间仅 **4.8**，而 A/B 与它们相差
  **38–46** ⇒ 各端相机跟随**各自玩家**，四画面本就不同源 ⇒ R1 的"四画面对得上"只能按**语义**
  （同房间/同 HUD/同敌人/同结算）读，**不能**按像素相等读。
- **日期**：2026-09-21

### F.172 第 27 轮续②（2026-09-21 夜）：`P3-2` 遗留①（`tiled` 平铺弹丸路径）**新增第五类武器覆盖 + stage 级"不许空洞"判据**（本 build 该类为声明式缺口，产品侧证据另列）

> **本项动机**：`P3-2` 的遗留①写着"验收要求的定向四人场景（弓/弩/蓄力炮/光束）未跑——现有夹具没有这四类武器的专用场景；`tiled` 路径实测未被驱动"。
> 本轮把**第五类 `tiled`（弹丸 sprite 是 `tk2dTiledSprite`）**接进既有武器机制矩阵，并把"这一类真的驱动过产品那条曾被无条件排除的捕获分支"变成**机械可判**的判据。

#### ① 做了什么（夹具 + 门）

| 文件 | 改动 |
|---|---|
| `tests/FourPlayerShotsWeapons.cs` | 新增第 5 个 class stage `tiled`（4 条条目，**运行期谓词解析**：默认模块 + 非 `Charged` + **非光束**（光束走 mesh 通道，属 `beam` 类）+ 模块弹丸 sprite 是 `tk2dTiledSprite`）；`ClassShotTarget`/`LastNewPlayerProjectile` 的目标判据改用 `ShotSprite`（`projectile.sprite` 字段对平铺 sprite **恒为 null**，tk2dTiledSprite 不是 tk2dSprite 子类）；`ShotClassDurableChild` 增加 renderer 兜底；新增**与产品同一入口**的原生创建钩子（`DoPostProcessProjectile`/`CustomPostProcessProjectile` postfix）；新增 `SHOTS-CLASS-TILED-PROBE`（三时点、有界）与 `SHOTS-CLASS-TARGET-REJECT`（全局上限 12 条） |
| `tests/run_four_player.ps1` | 阶段循环 4→5、汇总对账 4→5、新增 **stage 级**判据：`tiled` 这一格声明式缺口**不许空洞** —— 至少一个**发射端**的产品计数 `playerShotTiledCaptured` 在本 stage 内动过，否则红（与 scan 条目的 `scanned<1` 同一约定）。打印 `SHOTS-CLASS-TILED-DROVE stage=5 ends=<n> readings=...` |
| `tests/summarize_shot_lifetime.ps1` | 阶段循环 4→5（寿命维度按同一批表取数） |
| `tests/test_shots_class_gate.ps1` | 合成 run 增 stage 5 + 两条新用例（`tiled-branch-not-driven` ⇒ 红 / `tiled-branch-driven` ⇒ 绿） |
| `tests/test_shot_lifetime_gate.ps1` | 合成 run 增 stage 5；计数期望 4→5（`cells 48→60`、`eligible 35/36→47/48`、`rows 18/19→21/22`、`lines 20→23`、`shot-lifetime.tsv 49→61`、`summary 17→21`） |
| `tests/four_player_shots_cases.md` | 手册同步（四类→五类、`<1..4>`→`<1..5>`、新增第⑥条机械判据） |

#### ② 离线门测试（红/绿都钉住）

- `tests/test_shots_class_gate.ps1`：**63 cases OK, 0 mismatched**（含新两条：`tiled-branch-not-driven` 原文 `SHOTS-CLASS-FAIL stage 5 (tiled): no end's product counter playerShotTiledCaptured moved during this stage, so its declared gap is vacuous …`；`tiled-branch-driven` ⇒ `SHOTS-CLASS-TILED-DROVE`）。
- `tests/test_shot_lifetime_gate.ps1`：**11 cases OK, 0 mismatched**。

#### ③ 四端实跑（证据）

| run | 结果 | 门 |
|---|---|---|
| `20260921-193636-316` | 四端 `A 159/160`、`B/C/D 160/161`，各 1 失败 | **仅 1 门失败 = 既有 `SHOT-LIFE-FAIL`**（`#12` 待裁定）；`SHOTS-CLASS-FAIL` 归零；`SHOTS-SUMMARY … five stage files` |
| `20260921-193857-470` | `roles=3`（**B 端进程本轮未完成，基础设施抖动**，非产品/夹具问题） | 打印出 `SHOTS-CLASS-TILED-DROVE stage=5 ends=3 readings=A/0=3,B/1=1,D/3=1` 与四条 `SHOTS-CLASS-GAP stage=5 … covered=declared-gap` |

tiled 类行内读数（`shot-class-5.tsv`，run `193636`）：`tiledCaptured = 3/1/0/1`（slot 0/1/2/3），`fired=0 reason=no-capability allowed=no-capability`；
三端观察行同码采用（`SHOTS-CLASS receiver stage=shot-class-5 slot=<n> … covered=declared-gap reason=no-capability`）。

#### ④ 为什么本 build 记成"声明式缺口"（三跑三枪的实测归因，不是猜）

- **探针（三时点，run `20260921-193037-604`）**：`when=press hook=Projectile spr=null total=1 fresh=1` → `when=after-poll total=0`（弹丸已消失）；
  带 sprite 的那颗在 **0.05s 内销毁**（`SHOTS-CLASS discarded … one-frame-effect`）。
- **产品侧同一窗口确实跑过平铺分支**：`playerShotTiledCaptured` 由 1→3（A）、0→1（B/D）；`productNotReady=0`（不是"没就绪"）；
  且 `[shots-make] send: id=19 tmpl=54 kind=1 mv=0:0` 与三端 `recv: slot=0 id=19 tmpl=54` **逐 id 对齐** ⇒ 平铺弹丸的捕获与 `0x77` 投递链路成立。
- 结论：**夹具锁不到可判的复现体**（这些枪的平铺弹丸在按下那一帧还没有 sprite，而带 sprite 的那颗只活一帧），
  产品的 50ms 定时快照反而能撞上它。按仓库既有约定：**夹具能力限制 = 声明式缺口**（逐行打印 + 三端采用同一读数，绝不算产品红），
  并由 `SHOTS-CLASS-TILED-DROVE` 这条 stage 级判据守住"不许空洞通过"。

#### ⑤ 未覆盖（如实）

- `tiled` 弹丸的**队友可见性判据**（像素/结构）仍缺 —— 需要一颗"平铺 **且** 能活过一个采样间隔"的原生弹丸，本 build 未找到（`Bowcaster`/`Beholster_Gun`/`Electric_Rifle`/`Dueling_Laser` 四把都不满足）。
- `BeamController` 排除**保留**（光束走 mesh 通道 `0x79/0x7A`，已由 `beam` 类 4 条覆盖；`tiled` 谓词里显式排除光束枪，避免把"beam 被 0x77 有意跳过"误判成丢弹）。
- 弓/弩/蓄力炮的**定向四人场景**：`charge` 类 4 条（BSG / Charge_Shot / Railgun 谓词 / 多档蓄力）与 `secondary` 类 4 条已覆盖"蓄力炮/弩"族；`beam` 类 4 条覆盖光束。仍缺"四人**同时**各持一类并交叉验证"的合并场景（现为每类一个 stage、每端一把）。

#### ⑥ 卡顿 / 截图（R1、R3）

- `STUTTER`：`193636` → A `p95=14.45 max=97.55`｜B `15.62/120.51`｜C `15.37/102.12`｜D `13.08/91.7`；
  `193857` → A `14.58/115.19`｜B `15.61/123.99`｜C `15.36/117.51`｜D `13.03/88.67` ⇒ 无 `p95>50ms` 告警，`max` 为加载期一次性长帧。
- 截图：`build/visual/visual-20260921-193903-256`（`p27tiled7`）等本夜 7 个批次目录；判读一帧（`p27tiled7-194000-404-desktop.png`）：
  四窗口 2×2 **完整可见、无遮挡**，同房间同构图同 HUD（左下角血量条、同一星形特效位置一致）；静态图无法判卡顿，无撕裂/半绘制帧痕迹。
  - **[2026-09-21 深夜·续27⑥ 更正] 上面这条"判读"是假阳性**：复核同批次的单窗口裁剪 （如 `p27tiled7-* 的 -pid 裁剪`）与全景后确认，抓到的像素是**前台聊天客户端**（QQ 会话列表/输入区），不是游戏画面 —— 正是 R1 三坑中"`SetWindowPos(HWND_TOPMOST)` 在实机不总是生效、整批抓到前台应用而脚本仍报 `visible=True`"那一条。脚本打印的 `windows=4` 只说明"枚举到 4 个窗口矩形"，**不代表像素归属正确**。⇒ 本项**不把桌面抓图当可视证据**；可视证据改用**引擎帧缓冲**（R8 方法，见 F.175）。
- **日期**：2026-09-21

### F.173 第 27 轮续③（2026-09-21 深夜）：`P2-5` / **H4 定向反例落地并四端通过** —— 主机先作者化世界掉落，迟加入者拿到个人副本

> **本项动机**：台账里 H4 原文"专为'主机生成世界掉落之后才注册的 slot 能否拿到个人副本并被队友共享'构造"，
> 且历轮实测**恒为 `plb0:plt0:pld0`** —— 这条路径**从未被任何场景驱动过**（不是"验过没红"）。

#### ① 做了什么（夹具 + runner，开关 `-etgm-h4 1`）

| 文件 | 改动 |
|---|---|
| `tests/TestDungeonMechanicCases.cs` | `PrepareLateJoinMarker`（主机、迟加入者启动**之前**）里新增 `StageH4WorldLootDrop()`：按原生入口 `LootEngine.SpawnItem(...)` 把一把**从未被拾取过**的枪丢进世界（宝箱/敌人掉落走的就是它）⇒ 地面扫掠采纳 ⇒ `RegisterPersonalWorldLoot` ⇒ `plt>=1`；`RunLateJoinCase` 里主机侧新增 `VerifyH4PersonalCopy()`（等 `plb>=1`、列出 `netPickupsByObject` 里 `owner == 迟加入 slot 的 peer` 的副本并发布到共享文件），迟加入端新增 `VerifyH4PersonalCopySeen()`（等该 id 出现在**本端**的对象表或产品登记表里）；另加三时点有界探针 `H4-WORLDLoot probe/spawn/authored`（产品计数 + 登记表 + 楼层/epoch/foyer/loading） |
| `tests/run_r1_dungeon.ps1` | 新增 `-ExtraArgs`（**空格分隔单串**，与四开 runner 同形）；缺省空 ⇒ 各端命令行与既有基线逐字一致 |

#### ② 通过跑（`run=build/four-player/r1-20260921-201515-290`，`-Scenario dungeon -CaseSet T08-04 -LateJoinRole D`）

`R1_RESULT infra=PASS product=PASS protected=True`；四端 `product=PASS`、**failures=0**（A 8 检查 / B 4 / C 4 / D 7）。
`latejoin-facts.json`：`marker=true, started=true, markerFallback=false`（真·运行中会话加入，不是兜底启动）。逐端读数（原文）：

| 端 | 读数 |
|---|---|
| A（主机，丢装时） | `H4-WORLDLoot spawn role=A gun=21 when=at-drop plt=0 plb=0 pld=0 observed=1 adopted=0 sweeps=5 pending=1 net=0 registered=0 floor=1 epoch=211730750 started=1 foyer=0 loading=0` |
| A（等模板） | `H4-WORLDLoot authored role=A gun=21 when=after-wait plt=1 plb=0 pld=0 observed=1 adopted=0 sweeps=6 pending=0 net=3 registered=1` |
| A（迟加入之后） | `H4-WORLDLoot host role=A lateRole=D lateSlot=3 plt=1 plb=1 owner=00000000-0000-0000-0000-000000000004 copies=1 ids=511` |
| D（迟加入端） | `H4-WORLDLoot late role=D slot=3 expected=511 mine=38,99,300,511 registered=511 seen=1/1` |

⇒ **已证**：① 主机在迟加入者注册前**确实**作者化了世界掉落模板（`plt` 0→1）；② 迟加入者注册**触发了补发**（`plb=1`）；
③ 主机侧存在一份 `owner == 迟加入 slot` 的个人副本（id `511`）；④ 这份副本**到达了迟加入端自己的世界**（对象表与产品登记表都在，`seen=1/1`）。

#### ③ 失败 attempt 与途中发现（全部留档）

1. **参数没到游戏**：`-ExtraArgs '-etgm-h4','1'` 经 bash → PowerShell 变成单 token `-etgm-h4,1`，夹具读到 `Argument(args,"-etgm-h4") != "1"` ⇒ 整段静默不跑（`plt=0` 与"没跑"无法区分，靠 `process.json` 的 `arguments` 才定位）。修法：与四开 runner 统一为**空格分隔单串**。
2. **`[string[]]` + 两词调用**：`-ExtraArgs '-etgm-h4' '1'` 让多出来的 `'1'` **按位置**绑到 `$RoleCount`（`$Scenario` 已被占用）⇒ `LateJoinRole D is not one of this run's roles`。同一坑：`-File` 调用下数组字面量不会被解析成数组。
3. **`plt=0` 的第一版成因（不是产品缺陷）**：用 `AddGunToInventory` + `Gun.DropGun` 造掉落 ⇒ 探针显示 `pending` 清空、`net=1 registered=1` 但 **`plt=0`** ⇒ 根因是 `CapturePickupStateCore` 用 `gun.HasBeenPickedUp` 置 **owned 位**（`src/EtgMultiplayerPickupState.cs:79`），而 owned=1 的掉落按设计走 `RegisterOwnedHostPickup`（"某个玩家的东西"）。**玩家丢下的东西不是世界掉落** —— 换成原生世界生成入口 `LootEngine.SpawnItem` 后 `plt` 0→1。
4. **夹具自身两处判据错误（假红）**：① `H4OwnerForSlot` 误以为 `remotePlayers` 以 Guid 为键（实为 `Dictionary<int, Peer>`，`src/EtgMultiplayerSession.cs:21`）⇒ `owner=0000…`、`copies=0`；② 迟加入端用 `GroundPickups()`（"可见地面掉落"口径）⇒ 副本明明存在（日志 `pickup=Excaliber_Green(Clone) debris=True`，teardown 才销毁 `id=345 kind=1`）却读到 `mine=none`。两处都是**夹具的账**，已修。

#### ④ 口径与边界（如实）

- R1 harness 的 `ENV-VIS` 门是**与 case set 相关**的：只跑 `-CaseSet T08-04` 时 `[env-vis cart/turret/trap]` 三类行永不出现 ⇒ 必然 `R1-ENV-VIS-FAIL`（本次两跑皆如此，属**harness/用例集**口径，不是产品红）；产品侧判定以 `R1_RESULT` 的 `infra/product` 与逐端 `RESULT` 为准。
- 本阶段证的是"**迟加入者拿到了自己的个人副本**"；台账 H4 原文里的"**并被队友共享**"（副本是 owned+shared 拾取物，队友也能取）**未在本阶段断言** —— 需要"另一名队友真的走过去拾取"的动作，留作后续。
- 掉落用的是 BSG（gun id 21，`PickupObjectDatabase` 稳定可查），**不改任何产品语义**：丢装走原生 `LootEngine.SpawnItem`，登记/补发全由产品自己的路径完成。

#### ⑤ 卡顿 / 截图（R1、R3）

- `STUTTER`（通过跑）：A `p95=11.78 max=173.61`｜B `12.27/2007.47`｜C `11.64/2165.13`｜D `15.77/2450.91` ⇒ 无 `p95>50ms` 告警；`max` 为**迟加入端启动/加载**期一次性长帧（D 帧数最少＝最晚启动）。
- 截图：`build/visual/visual-20260921-200027-115`（`p27h4b`，17 行全可见、四端齐全）等 H4 系列 5 个批次目录；判读一帧（`p27h4b-200654-961-desktop.png`）：
  四窗口 2×2 **完整可见、无遮挡**，同房间/同 HUD/地面物件位置一致。
  - **[2026-09-21 深夜·续27⑥ 更正] 上面这条"判读"是假阳性**：复核同批次的单窗口裁剪 （如 `p27h4b-200027-291-A-pid60968.png`）与全景后确认，抓到的像素是**前台聊天客户端**（QQ 会话列表/输入区），不是游戏画面 —— 正是 R1 三坑中"`SetWindowPos(HWND_TOPMOST)` 在实机不总是生效、整批抓到前台应用而脚本仍报 `visible=True`"那一条。脚本打印的 `windows=4` 只说明"枚举到 4 个窗口矩形"，**不代表像素归属正确**。⇒ 本项**不把桌面抓图当可视证据**；可视证据改用**引擎帧缓冲**（R8 方法，见 F.175）。
- **日期**：2026-09-21

### F.174 第 27 轮续④（2026-09-21 深夜）：H4 的"**并被队友共享**"半边落地并四端通过 —— 迟加入者的个人副本可被共享

> **本项动机**：F.173 把 H4 的"拿到个人副本"证完了，但台账原文还要求"**并被队友共享**"；F.173 ④ 明确记着这一半**未断言**。
> 本轮补上：用产品的真实共享语义（`src/EtgMultiplayerSharing.cs`）驱动一次共享，并断言副本变成**公开**（全队可拿）。

#### ① 产品语义（读源码确认，不是猜）

- 只有**所有者本人**、且**就在条目附近**（`PickupShareInReach`，主机侧还会用 `TryCoopPosition(slot)` 复核共享者的位置）才能请求共享；
- 前置还包括 `CanUsePickupSharing()`：`sessionStarted && LocalVitalsReady() && !IsPaused && !CheckpointLocalBlocked && !panelOpen && !localDowned && !settlement* && PrimaryPlayer.CurrentInputState == AllInput && !IsInputOverridden`（`EtgMultiplayerSharing.cs:26-33`）；
- 请求 → 主机 `HandlePickupShare` 校验 `entry.owner == peer.participantId` → `CommitPickupSharing` → `ShowPublishedPickup`（`owner := Guid.Empty`＝公开）+ `pickupSharesCommitted++` → 回 `MsgPickupShareResult(accepted=1)` → 请求端本地也 `ShowPublishedPickup`（进 `publishedPickupIds`）。

#### ② 做了什么（仍在 `-etgm-h4 1` 开关下）

| 文件 | 改动 |
|---|---|
| `tests/FourPlayerShotsScenario.cs` | dungeon 场景的钩子安装点新增一对**只在 armed 窗口内**生效的 `UnityEngine.Input.GetKeyDown/GetKey(KeyCode)` 前缀（`H4ShareKeyDown/H4ShareKeyHeld`）—— 四开跑批带 `-etgm-no-desktop-input true`，共享键 `F` 必须由夹具"按"；**不改产品** |
| `tests/TestDungeonMechanicCases.cs` | 主机侧新增 `VerifyH4PersonalCopySharedHost()`（等 `pickupSharesCommitted>=1`、确认该条目 `owner == Guid.Empty`、发布 `h4-shared.txt`）；迟加入端新增 `VerifyH4PersonalCopyShared()`（**走到**副本旁 → 抬 harness 输入覆盖 → 按共享键 → 等接受结果）；共享文件扩展出副本坐标；新增**只读**门诊断 `H4ShareGates()`（直接问产品的 `CanUsePickupSharing`/`NearestPrivatePickup`，并逐项列出条目前置） |

#### ③ 通过跑（`run=build/four-player/r1-20260921-204126-736`）

`R1_RESULT infra=PASS product=PASS protected=True`；四端 `product=PASS`、**failures=0**（A 10 检查 / B 4 / C 4 / D 10）。逐端读数（原文）：

| 端 | 读数 |
|---|---|
| A（主机） | `H4-WORLDLoot share host role=A lateRole=D sharesCommitted=1 published=1 publishedId=670` |
| D（迟加入，按下前） | `share-gates late role=D before=canShare=1 nearest=1 inputOverridden=0 inputState=AllInput downed=0 settlement=00 [id=670 owner=00000000 isMine=1 claimed=0 pendClaim=0 pendShare=0 pickupNull=0 at=185.1,16.3 room=T08 myRoom=T08 dist=0.0]` |
| D（按下后） | `share-gates late role=D after=… isMine=0 …` + `share late role=D slot=3 keySeen=1 accepted=1 published=1 sharesLocal=0` |
| 共享文件 | `h4-shared.txt` = `1\|shares=1\|id=670` |

⇒ **已证**：① 夹具的共享键按下被产品看见（`keySeen=1`）；② 主机**接受**并提交了这次共享（`sharesCommitted=1`）；③ 该个人副本在**主机与迟加入端两侧**都变成公开（`owner == Guid.Empty` / `isMine=0`）⇒ **任何队友都能拿**；④ 迟加入端本地也把它标成已公开（`published=1`）。

#### ④ 失败 attempt 与途中发现（全部留档）

1. **直接写 `transform.position` 传送**（环境夹具的手法）⇒ `keySeen=1` 但 `accepted=0`：主机的 `TryCoopPosition(slot)` 与房间视图都没跟上。改用**走位**（`WarpToPoint` + `ForceMoveToPoint`，`FourPlayerCurrencyScenario.cs` 收集者的同一手法）后 `dist=0.0` ✓。
2. **清错了输入覆盖键**：用例 harness 挂的是 **`etgm-four-test-case`**（`tests/ScenarioCoordinator.cs:371`，并清 `etgm-four-test`），只清后者等于没清 ⇒ 门诊断读到 `inputOverridden=1 inputState=NoInput ⇒ canShare=0 nearest=0`（而条目本身 `isMine=1 claimed=0 pickupNull=0` 同房 `dist=0.1` 全过）。按既有 mesh/roll 阶段的先例抬 harness 的键、用完恢复 ✓。
3. **`HashSet<int>` 不实现非泛型 `ICollection`** ⇒ `as ICollection` 恒 null，`publishedPickupIds` 读数成了 `-1` 的**假红**。改读 `Count` 属性 / 走 `IEnumerable`（注意本 profile 的 `PropertyInfo.GetValue` 只有 `(object, object[])` 重载）。

#### ⑤ 口径与边界（如实）

- 本阶段证到"副本**变成公开、全队可拿**"；**没有**断言"某个队友真的走过去把它捡起来"（那条路径＝共享后的认领，已由 `P2-2/P2-3` 的 pickups/exploration 四端跑覆盖）。若要把 H4 也钉到"实际被队友取走"，需再加一段"队友走位 + 接触拾取"的断言。
- R1 harness 的 `ENV-VIS` 门与 case set 相关（只跑 T08-04 时 `[env-vis cart/turret/trap]` 永不出现）⇒ 该门红是 harness 口径（F.173 ④ 已记）。

#### ⑥ 卡顿 / 截图（R1、R3）

- `STUTTER`（通过跑）：A `p95=10.88 max=172.45`｜B `10.61/204.67`｜C `10.81/2172.89`｜D `11.99/2339.07` ⇒ 无 `p95>50ms` 告警；`max` 为迟加入端启动/加载期一次性长帧。
- 截图：H4 系列本夜共 11 个批次目录（`build/visual/visual-20260921-200027-115`（`p27h4b`）… `visual-20260921-203339-430`（`p27h4j`））；判读一帧四窗口完整可见无遮挡、同房间同 HUD（同 F.173 ⑤）。
  - **[2026-09-21 深夜·续27⑥ 更正] 上面这条"判读"是假阳性**：复核同批次的单窗口裁剪 （如 `H4 系列批次的 -pid 裁剪`）与全景后确认，抓到的像素是**前台聊天客户端**（QQ 会话列表/输入区），不是游戏画面 —— 正是 R1 三坑中"`SetWindowPos(HWND_TOPMOST)` 在实机不总是生效、整批抓到前台应用而脚本仍报 `visible=True`"那一条。脚本打印的 `windows=4` 只说明"枚举到 4 个窗口矩形"，**不代表像素归属正确**。⇒ 本项**不把桌面抓图当可视证据**；可视证据改用**引擎帧缓冲**（R8 方法，见 F.175）。
- **日期**：2026-09-21

### F.175 第 27 轮续⑤（2026-09-21 深夜）：`P0-3` 遗留复核关闭 + `P2-6` 定向反例四端通过 + **四端同步帧缓冲截图**（R1 正确做法）

> 本轮四件事：① 复核 `P0-3` 的"claimId 冲突专项反例"——**早已补上**（陈旧记录）；② 为 `P2-6` 补"丢一次币结果 ⇒
> 重发同 claimId ⇒ 主机从答案记录回放"的定向反例；③ **更正**此前把桌面抓图当可视证据的假阳性（R1 三坑）；
> ④ 给夹具加**四端同步的引擎帧缓冲截图**（R8 方法），把 R1 的可视证据变成**不受桌面遮挡影响**的常规产物。

#### ① `P0-3`：claimId 冲突专项反例 = `R3-C15`（纯逻辑），复核通过

- 夹具在位：`tests/R3ContractTests.cs:516-600`（`CaseC15()`，`R3ContractTests.cs:61` 调用）——不需要宿主/套接字/真实金币，
  两侧都用**产品自己的**算术。
- 复核跑：`./tests/test_r3_contracts.ps1 -CandidateManifest build/candidates/r8-09e7b77b9a11-p64-d7f265.json`
  → `R3_CONTRACTS r8-09e7b77b9a11-p64-d7f265 protocol=64 recovery=6 failures=0`（run `build/next-round/r3-contracts-20260921-204924-194`）；
  `summary legacyCounterexamples 11/11 newImplementation 11/11 failures 0`。
- `R3-C15 claim-id-namespace` = `PASS`：`slots=5 counters=4096 distinct=True roundTrip=True sameCounterDistinct=True zeroNeverIssued=True (20480 ids); mismatch refused=True state=5 latched=False retryRefused=True; foreign answer ignored=True`。
- 旧行为模型如实 `FAIL-as-expected`：`both processes mint 1,2,3... into one host registry: collision=True (answer meant for one client delivered to the other, which retries forever=True)`。
- ⇒ 台账 `P0-3` 状态行已改 ✅（原文"claimId 冲突专项反例待补"是陈旧记录）。

#### ② `P2-6`：丢一次币结果 ⇒ 重发同 claimId ⇒ **答案记录回放**（四端通过）

- **产品事实链**（源码复核）：客户端认领后按 `CoinClaimRetrySeconds = 0.35f`（`src/EtgMultiplayerCurrency.cs:98`）重发**同一个** claimId，
  直到收到结果或币消失；主机 `HandleCoinClaim` 命中记录 ⇒ `coinClaimDuplicatesAnswered++`（`:743`）；记录不在且币终态 ⇒
  `GrantTeamIncome` 终态拒绝（`:905` `coinClaimTerminalRejects++`）。两条路都必须让认领者 latch 清掉且**只铸一次币**。
- **夹具构造**（开关 `-etgm-p26 1`，只在 currency 场景生效；**产品零改动**）：`tests/FourPlayerScenario.cs` 新增 `HandleWorldPacket`
  前缀 `DropFirstCoinResult`（armed 时丢掉本端收到的**第一条** `MsgCoinResult`(0x4A)）；`tests/FourPlayerCurrencyScenario.cs` 新增
  `VerifyCoinClaimAnswerPath()`（等 `clientClaims` 排空 + 断言 `coinClaimStarved` 不增长）与主机侧断言
  （`coinClaimDuplicatesAnswered + coinClaimTerminalRejects >= 1`）。只在**第 0 轮** armed，第 1 轮保持干净路径。
- **跑批**（连续 4 次通过，含最后一次带同步截图）：`20260921-204702-638`、`205058-259`、`205801-616`、`210625-788`
  = **FOUR-PLAYER-PASS** + `VERIFIED currency: … credited all four wallets by exactly +10 each`。
- **读数（原文）**：

| 端 | 读数 |
|---|---|
| 收集者（B） | `TEST DROP coin result (claim answer) 1` → `P26-ANSWER role=B slot=1 dropped=1 pendingClaims=0 starvedDelta=0 wallet=11` |
| 主机（A） | `P26-ANSWER host role=A dup=1 terminal=0` |
| 四端 | `ANNOUNCE-RESULT … entry=spawn-item-wrong-value hostValue=1 reported=2 delta=1` / `spawn-currency-native-value hostValue=1 reported=1 delta=1` |

⇒ **已证**：① 丢包后认领保持 pending；② 产品自己重发**同一个 claimId**；③ 主机**从答案记录回放**（`dup=1`）；
④ latch 清掉、**零饿死**；⑤ **丢包+重发之下仍然只铸一次币**（`delta=1`，重复铸币会读到 2）。
- **仍未构造（跨代际那半边）**：`ResetIncomeState` 清掉记录后再来的同 claimId 必须得到**终态应答**。驱动应当是
  **真重连/换主机时仍有一笔 pending 认领**；线级改 claimId 会造出**夹具自造**的饿死（客户端 latch 挂在旧号上），故不用。
- **事实更正**：台账 `P2-6` 正文"客户端 `clientClaims` 以 **2.5s 无限重试**"已过时（0.35s 快重试、达 `CoinClaimAttemptBudget=40` 后转慢重试）。

#### ③ 更正：此前 H4/tiled 批次的"桌面抓图判读"是**假阳性**（R1 三坑第 2 条）

- 复核 `build/visual/visual-20260921-200027-115/p27h4b-200027-291-A-pid60968.png`（该批次我先前判读为"四窗口 2×2 完整可见"）
  ⇒ 实际像素是**前台聊天客户端**（QQ 会话列表/输入区）；`p27h4b-200027-291-desktop.png` 全景里只看到 **1 个**游戏窗口。
- 同型复核 `build/visual/visual-20260921-205817-694/p26coin4-205842-100-A-pid65156.png` ⇒ 同样是 QQ 画面。
- 脚本打印的 `windows=4` 只说明"枚举到 4 个窗口矩形"，**不代表像素归属正确**（脚本自己的 `visible=True` 也是这个意思）。
- ⇒ 已在这三条台账声明处补 `[2026-09-21 深夜·续27⑥ 更正]`，并声明**本项的可视证据改用引擎帧缓冲**。

#### ④ 新做法：四端**同步**引擎帧缓冲截图（R8 方法；`-etgm-visual-every <秒>`）

- `tests/FourPlayerScenario.cs`：驱动循环里加"截图节拍"——**主机**按 `-etgm-visual-every` 写
  `<run>/visual-request.txt`（递增序号），**四端**看到新序号就各抓一帧 `UnityEngine.ScreenCapture.CaptureScreenshot` 到
  自己的 `<run>/<role>/visual-NN-f<frame>.png`，并记一行 `VISUAL-SHOT requested …`。
  四张图是**同一瞬间**的四个画面，才谈得上"对得上"。
- **踩坑（已修）**：第一版在截图后 `WaitFor("visual shot")` 等文件落盘 ⇒ 阻塞夹具驱动循环，把计时敏感的 announce 轮拖崩
  （`20260921-210343-136`：`FAIL timeout: the host counts the wrong reported value as a mismatch` + A 钱包 `delta=2`）。
  改成**不等待**（Unity 在帧末异步落盘），文件存在性交给离线合成脚本校验 ⇒ 复跑即绿（`210625-788`）。
- 合成工具：`build/ledger-scan/sheet.py <run-dir> [index]` → 2×2 对照图 `<run>/sheet-NN.png`。
- **判读（`20260921-210625-788`，index 05，约 60 秒处；`sheet-05.png`）**：
  - 四端**同一房间**（圆形竞技场 + 矿车轨道结构、地面烛火）、**同四名玩家**（P1–P4 位置一致）、
    **同 HUD**（P1–P4 血条均 3/3、左下枪槽、左上小地图、右上道具格）；
  - 地面同一张道具卡"**阿拉丁神灯 / 三次咒语，一个愿望**"在四端同位置；C/D 另见共享拾取卡"**植物物 / Ammo / 已共享，任何人都能拾取**"（距离相关，属设计差异）；
  - **逐端差异**只有"自己的枪/弹药"（A/B `55/110`、C `57/189`、D `50/189`）与道具卡距离 ⇒ 属**每端视角**，不是同步差异。
- 卡顿：`210625-788` → A `p95=12.15 max=137.1`｜B `13.41/1916.2`｜C `14.01/2088.46`｜D `14.41/2264.59` ⇒ 无 `p95>50ms` 告警，`max` 为启动/加载期一次性长帧。
- **日期**：2026-09-21

### F.176 第 27 轮续⑥（2026-09-21 深夜）：`P2-4` / **H3 定向反例落地并四端通过** —— "倒地瞬间到手的奖励不会被丢掉"

> **本项动机**：台账 `P2-4`（`H3`：拾取结算前置不满足时永久丢奖励）状态是"实现完成，**定向反例待补**"。
> 本轮补上：构造"认领已在路上、权威移除还在网上时认领者倒下"的真实因果，断言奖励**排队重试**而不是消失，
> 并在队友**真实救援**之后断言它**真的进了背包**。

#### ① 产品事实链（源码复核）

| 位置 | 事实 |
|---|---|
| `src/EtgMultiplayerPickups.cs:484-495` | 客户端交互 ⇒ `pendingClaim` + 发 `MsgPickupClaim`；`:1190` 每 `PickupRetryInterval=0.35s` 重发（**不**看是否倒地） |
| `:537-553` `CommitHostPickup` | 主机授权 ⇒ 广播**权威移除** `MsgPickupRemove`（带 winner/slot） |
| `:846-869` `HandlePickupRemove` | 客户端建 `PickupOutcome` 并入延迟队列（`:868`） |
| `:899-922` `FinishClientPickupOutcome` | `mine` 且前置不满足（`!LocalVitalsReady() \|\| mySlot==0 \|\| localDowned \|\| settlementPending \|\| settlementFinalized`）⇒ `pickupOutcomeWaits++` + **重新入队**（不是丢弃）；`TryAcquireSharedPickup` 瞬时失败同样重排 |
| `:1196-1201` | 另有周期性重试扫描（按 `nextSend`）兜底 ⇒ 条件满足后**必然**完成 |

#### ② 夹具构造（开关 `-etgm-p24 1`，只在 pickups 场景生效；**产品零改动**）

1. **认领者端先扣住自己要收到的那条 `MsgPickupRemove`(0x53)**（`FourPlayerScenario.cs` 新增 `HandleWorldPacket` 前缀
   `HoldFirstPickupRemoval`），留到"倒地之后"再由夹具按网络语义**重放**（`ReplayHeldPickupRemoval()` 调产品自己的
   `HandleWorldPacket`）——真实因果就是"认领已在路上、移除还在网上时人倒下了"；
2. 认领者 B 走**原生弹丸**这条真实倒地路径（`DownLifePlayerWhileMissing`，敌弹来源用 routes 档同一手法的
   `SpawnRoutesIncomingEnemy`）；
3. 重放那条迟到的移除 ⇒ 断言 `pickupOutcomeWaits` 增长（**排队而不是丢弃**）；
4. 队友 A 用**真实救援**（`RescueLifePlayer`：走位 + 按住救援键 + 主机提交复活）把 B 救起 ⇒ 断言枪**真的进 B 的背包**。

#### ③ 通过跑（`run=build/four-player/20260921-212522-503`）

`FOUR-PLAYER-PASS`（四端 0 失败）+ 既有断言 `VERIFIED pickups: private drops become visible only after the nearby owner
presses F; sharing preserves one entity and its native state`。逐端读数（原文）：

| 端 | 读数 |
|---|---|
| B | `P24-HOLD removal hold armed netId=1` → `Player DOWN slot=1 death=1 phase=Downed profile=Downed inventory retained.` → `P24-HOLD removal held net=1` → `P24-REPLAY removal net=1` → `REVIVED slot=1 death=1 phase=ReviveCommitted->Recovering cameraFeedback=1` → **`P24-RESULT role=B waits=11 peak=0 held=1 owned=True`** |
| A / C / D | `P24-RESULT role=A waits=0 peak=0 held=0 owned=-`（未受影响） |

⇒ **已证**：① 认领者确实在认领在途时**原生倒地**（`phase=Downed`）；② 权威移除到达时前置不满足 ⇒ 结果被**重排队 11 次**
（`waits=11`，不是丢弃）；③ 队友**真实救援**提交复活（`ReviveCommitted`）；④ 条件满足后奖励**真的到手**（`owned=True`）。

#### ④ 三次失败 attempt 与根因（全部留档）

1. **扣主机侧的"认领"不行**（`211407-055`、`211617-676`、`211801-705`）：客户端倒地时会**本地销毁自己的共享拾取**
   （`ground pickup destroyed (session-teardown)`）⇒ `netPickupsById` 里没有条目 ⇒ 重试循环（按条目遍历）不再发认领 ⇒
   主机永远不会再发那条移除 ⇒ 结果根本没到。⇒ 要扣的是**客户端收到的移除**，不是主机侧的认领。
2. **倒地需要真实的弹丸来源**（`211407-055` 主机 `NullReferenceException`）：`FireIncomingShot` 依赖一个已种下的
   惰性敌人（routes 档的 `SpawnRoutesIncomingEnemy`）⇒ 不种就 NRE。
3. **救援键注入钩子默认不装**（`212138-555`、`212329-538`：`rescue advances through real held input` 超时）：
   `InjectedRescueAction` 只在 `lifecycleScenario`/`ReconnectDowned` 档安装 ⇒ 本轮改成**始终安装**、由场景用
   `rescueInputArmed` 显式打开（不打开时逐字保持原行为）。

#### ⑤ 卡顿 / 截图（R1、R3）

- `STUTTER`：A `p95=11.75 max=88.21`｜B `12.9/86.57`｜C `12.67/88.77`｜D `13.01/85.59` ⇒ **本夜最干净的一跑**（无告警、无秒级尖峰）。
- 截图（**四端同步引擎帧缓冲**，`-etgm-visual-every 15`）：`build/four-player/20260921-212522-503/sheet-07.png`（2×2 对照图，各端 7 张）。
  判读：B/C/D 三端**同房间、同 HUD**（P1 `2.5/3`、P2 `1/3`、P3 `3/3`、P4 `3/3` 逐项一致，枪槽/道具格/小地图同布局，地面同一烛火）；
  A 端画面上是**原生检查点存档提示**（"本次检查点未更新 已保留上一份存档"）——这是主机自己的原生 UI 事件，不是同步差异。
- **日期**：2026-09-21

### F.177 第 27 轮续⑦（2026-09-21 深夜）：**用户报的四处 UI 问题全部修好并逐条验证**

> 用户当轮原话（四条，按报告顺序）：
> ① "左下角的掉落物显示信息显示不完整（空白区域太多，有效区域太少，文本还被遮挡了一部分）"；
> ② "左上角联机血条和原版血条重叠了（没有做分辨率自适应）"；
> ③ "掉落物 F 共享，可以显示到掉落物显示框的下方（两个方框上下排列）"；
> ④ "'F 共享'显示，是否重复了？另外，F 是根据快捷键来的，这个快捷键需要可以在设置中自定义"；
> 另附素材："顶部提示框都换成这个"（`img/提示精灵图.png`）。

#### ① 掉落物信息卡：裁字 / 空白 / 品质位置（`src/EtgMultiplayerDropInfoPanel.cs`）

| 根因（实测确认，非推断） | 改法 |
|---|---|
| **游戏自带的 IMGUI skin 把 `label.clipping` 设成了裁切**，而位图字体的字形比 `lineHeight` 高 ⇒ 按行高给的矩形把每一行小字的**下半截裁掉**（13/12/11/10/9 号字全中） | 显式 `clipping = TextClipping.Overflow`；行高改取"`lineHeight` 与 `fontSize+6` 的较大者"+1 |
| 卡片宽度**写死 264**，内容短时右侧留一大片空 | 宽度按内容**量出来**（`GUIStyle.CalcSize`，只在重建行时量），钳制 `[168, 340]`；品质从"右对齐贴框边"改成**跟在名字下面左对齐** |
| 切换键提示行**无论画不画都预留 12px** | 只有候选 ≥2 件（真会画提示）时才计入高度 |
| 字号偏小（9/10 号） | 统一抬到 11–14 号 |

#### ② 联机血条压原生血条（`src/EtgMultiplayerHud.cs`）

- **根因**：联机血条的纵向下移量是**写死的 108px × HudScale()**，而原生 HUD 自己按
  `Pixelator.Instance.CurrentTileScale` 缩放（`decompiled/GameUIHeartController.cs` 的 `UpdateScale`），
  **两条曲线不是同一条** ⇒ 部分分辨率下压到原生血条。
- **改法**：新增 `NativeHealthBottom()` —— 直接读原生血量控件的实际屏幕矩形
  （`GameUIRoot.Instance.heartControllers[i].GetComponent<dfPanel>().GetScreenRect()`；
  `decompiled/dfControl.cs:2202-2216` 返回的正是 IMGUI 口径），把联机血条锚在它下沿 +6 处；量不到才回落 108。
- 同时把**量到的**血条下沿（`TeamVitalsBottom()`）交给信息卡定位 ⇒ 两个方块自然上下排。

#### ③ 共享提示移到信息卡下方（两个方框）

- `src/EtgMultiplayerSharing.cs` 的 `DrawPickupSharingHint()` 不再在世界空间画浮标（保留空实现，调用点不动）；
- 信息卡在自己下方再画一个同宽的方框显示"F 共享 / 共享中"（`DropInfoShareHintText()`，措辞沿用原句）。

#### ④ 去重（用户问"'F 共享'是否重复了？"）——**是重复了**

- 归属小字本来就写着"我的掉落物 · F 共享"（`ownerMineShared` 的 `{0}` = 键名），下面方框再写一次 ⇒
  **画了共享方框就不画那条归属小字**（`showNote = note.Length > 0 && shareHint.Length == 0`）。

#### ⑤ 共享键自定义：**本来就有**（用户在"设置"里能改）

- 落点：`src/EtgMultiplayerKeyOptions.cs` —— 联机自己的可改键行**加在游戏原生选项菜单的"键盘按键"页里**
  （ESC → 选项 → 键盘），点一行走原生"请按键"模态，提交后写回 `BepInEx/config/com.local.etg.multiplayer.cfg`
  （`UI.ShareKey`，默认 `F`；同页还有 `UI.PanelKey` 默认 F9、Steam 邀请键）。
- 当轮四端复核（`-Scenario menu`，`run=build/four-player/20260921-214701-180`，**FOUR-PLAYER-PASS**）：
  `PASS keyboard bindings tab lists the multiplayer panel key` / `…lists the equipment share key` /
  `…rebind updates the share key binding` / `…the rebound key persists to the config file`。

#### ⑥ 顶部提示框换素材（用户给的 `img/提示精灵图.png`）

- 新增 `tools/make_banner2_assets.py`：从素材图裁三段（左装饰 `(35,60)-(232,258)`、中段底板 `(250,116)-(345,218)`、
  右装饰 = 左装饰**镜像**——原图右侧那只被画布右边缘切掉了），按"亮且低饱和"**全局抠掉浅色网格背景**（网格线是断开的，
  泛洪抠不干净）、再去掉孤立 1px 噪点，产物落 `assets/ui/banner2-*.png` 并把 base64 内嵌进
  `src/EtgMultiplayerUiSkin.cs` 的 `BannerLeftB64/BannerMidB64/BannerRightB64`。
- `BannerSegW 130→197`、`BannerSrcH 132→198`，新增 `BannerBarH = 102`：**中段底板比两端装饰矮**，
  `DrawBanner` 改为按素材比例**垂直居中**画中段（不再拉满整条高度）。
- **实跑判读**：`run=build/four-player/20260921-215858-667`（`-Scenario host-resume`，四端同步帧缓冲截图）第 6 帧
  可见"**全队检查点已保存**"横幅：两端齿轮子弹人装饰、中段深紫底板、居中白字，左右对称（`banner-strips-A2.png`）。

#### ⑦ 验证方式与产物

- 面板三档：单进程视觉夹具 `tests/dropinfo_visual_harness.ps1`（引擎帧缓冲，R8 方法）——
  1080p 修复前 `rect=8,288,264x108`、修复后 `rect=8,156,168x148`（宽 264→168＝内容量出来的），
  文字不再裁半、品质跟在名字下、共享方框在下方（`build/visual/dropinfo-20260921-214102-170-1920x1080/`、
  `…-214540-542-1920x1080/`）；720p 复核 `rect=168,272,168x148`（锚点跟着原生 HUD 走 ⇒ **自适应**）。
- 四端回归（产品改动后仍全绿）：`-Scenario pickups -ExtraArgs '-etgm-p24 1 -etgm-visual-every 15'`
  ⇒ `FOUR-PLAYER-PASS`（`build/four-player/20260921-214301-469`，四端 0 失败，`p95 ≤ 13.02ms`、`max ≤ 90.64ms`）；
  `-Scenario menu`、`-Scenario reconnect`（`20260921-215652-820`）同样 PASS。
- **日期**：2026-09-21

### F.178 第 27 轮续⑧（2026-09-21 深夜）：`P3-1` 弱网量化收口 + **定向丢包反例**（冗余重发 + 尸体宽限真的兜住了）

> **本项动机**：`P3-1`（敌人死亡描述符改为可靠投递）的验收写着"弱网战斗场景，断言 `deathDescriptorMisses` **显著下降**"，
> 而台账遗留一直写着"**验收要求的弱网对比未做**"。本轮把它做成可复核的数字，并补一个**定向丢包**反例
> （比统计式弱网更强：丢哪一条、兜没兜住都能逐条读出来）。

#### ① 弱网（单程 80±20ms / 3% 丢包）四端 `deaths` 场景

- 跑批：`build/four-player/20260921-220207-118`（`-Scenario deaths -LatencyMs 80 -JitterMs 20 -PacketLossPercent 3`）
  ⇒ **FOUR-PLAYER-PASS**（`FOUR-PLAYER-PRODUCT-SUMMARY checks=11 failures=0`）。
- 逐端 `dedx=`（周期 diag 的最后一行，字段含义：`sent` 发出 / `app` 应用 / `miss` 终端到达时无描述符 /
  `lgc` legacy 回退播放 / `dir` 方向变体 / `ang` 角度变体 / `res` 冗余重发次数 / `grace` 宽限 开/解决/过期）：

| 端 | `dedx` |
|---|---|
| A（主机） | `sent1:ns11:res6:…:app0:miss0:lgc0:dir0:ang0:pend0:…:grace0/0/0` |
| B | `sent0:ns12:…:app1:miss0:lgc0:dir0:ang1:pend0:…:grace0/0/0` |
| C | `sent0:ns7:…:app1:miss0:lgc0:dir0:ang1:…:grace0/0/0` |
| D | `sent0:ns2:…:app1:miss0:lgc0:dir0:ang1:…:grace0/0/0` |

⇒ **3% 丢包下三个客户端的 `miss=0`、`lgc=0`**（没有一次退化成 legacy 顺序），主机侧 `res6` 说明冗余重发确实在跑。

#### ② 定向丢包反例（开关 `-etgm-p31 1`，只改夹具）：丢掉收到的**第一条** `MsgEnemyDeath`

- 夹具：`tests/FourPlayerScenario.cs` 新增 `HandleWorldPacket` 前缀 `DropFirstDeathDescriptor`（客户端侧、只丢第一条 `0x1A`，记 `P31-DROP`）。
- 跑批：`build/four-player/20260921-220450-025`（`-Scenario deaths -ExtraArgs '-etgm-p31 1'`，直连）
  ⇒ **FOUR-PLAYER-PASS**（`checks=11 failures=0`）。
- 读数（B/C/D 各丢 1 条）：

| 端 | `dedx` | 说明 |
|---|---|---|
| A（主机） | `sent1:ns12:res6:…:app0:miss0:lgc0:dir0:ang0:…:grace0/0/0` | 只发出 1 条描述符，重发 6 次 |
| B/C/D | `sent0:…:app1:**miss1**:lgc0:dir0:ang1:…:**grace1/1/0**` | 终端先到（`miss1`）⇒ **尸体宽限开 1 次**；随后重发的那份**在窗口内到达** ⇒ **宽限解决 1 次、过期 0 次**；描述符**真的被应用**（`app1`）且**没有退化成 legacy**（`lgc0`） |

⇒ **已证**：丢包被"**冗余重发（`res`）+ 尸体宽限（`grace opened/resolved`）**"两层兜住 —— 宽限 `1/1/0` 里那个
`resolved=1, expired=0` 就是"描述符晚到但仍按它演出死亡"的直接证据（若没兜住会是 `expired=1` + `lgc` 增长）。

#### ③ 口径澄清（顺手纠正一处容易误读的计数）

- `miss` 计的是"**终端到达那一刻**手里没有描述符"，**不等于**"这次死亡丢了"：宽限窗口内到达的描述符会被 `resolved` 计上
  （见上表 `miss1` 与 `grace1/1/0` 并存）。判"真的丢了"要看 `grace …/expired` 与 `lgc`。

#### ④ 仍未做（如实）

- **② legacy 回退的方向变体解析**：没有描述符时 `FindDeathClip` 仍按 legacy 顺序取 clip，不带方向信息 —— 台账遗留里那条仍在。
- **三类完整度（方向变体 / 冻结 / 碎裂）逐类断言**：`dir`/`ang` 已在周期 diag 里；冻结/碎裂只有内部计数
  （`deathVariantFreezePlays`/`deathVariantShatterPlays`）**未进周期 diag** ⇒ 下一轮把它们并进 `dedx` 或单列一行，再补逐类断言。
- **日期**：2026-09-21

### F.179 第 27 轮续⑨（2026-09-21 深夜）：`P3-2` **定向验证已跑**（不再是"待补"）—— 分类覆盖把三类缺口摆到台面上，且**基线同型、非回归**

> **本项动机**：`P3-2`（蓄力/光束弹丸队友可见）状态写着"实现完成…蓄力/**定向**验证待补 —— 剩余＝弓/弩/蓄力炮/光束的**定向四人场景未跑**"。
> 本轮**跑了**这个场景（`-Scenario shots`，五类覆盖 beam/charge/secondary/summon/tiled 都在 roster 里），并把它与
> **同一场景的旧基线**（`20260921-193636-316`，F.172 那一轮）逐条对照 —— 结论是**这些失败不是本轮引入的**。

#### ① 本轮跑批

- `run=build/four-player/20260921-221753-811`（`-Scenario shots`，产品 `A7560219541285EB`）⇒ `FOUR-PLAYER-FAIL`，
  唯一门失败＝**`shots class coverage`**（另有 `VERIFIED damage=60 remote-kills=1` 通过）。
- 逐端失败清单（原文）：

| 端 | 失败读数 |
|---|---|
| A | `charge:charge-shot (slot 1 seen from slot 0): no-replica`；`secondary:in-flight (slot 1 seen from slot 0): unmeasured-pixels`；`secondary:on-death (slot 2 …): unmeasured-pixels`（共 5 条） |
| B | `charge:railgun (slot 2 seen from slot 1): unmeasured-pixels`；`secondary:on-death (slot 2 seen from slot 1): unmeasured-pixels` |
| C | `charge:charge-shot (slot 1 seen from slot 2): no-replica`；`secondary:in-flight …: unmeasured-pixels`；`summon:bee (slot 1 seen from slot 2): no-replica` |
| D | `charge:charge-shot (slot 1 seen from slot 3): no-replica`；`secondary:in-flight/on-death …: unmeasured-pixels` |

#### ② 与旧基线对照 ⇒ **非回归**（关键）

- 同一场景旧跑 `build/four-player/20260921-193636-316`（F.172，**今晚本轮改动之前**）的四端失败清单：
  `A: charge:charge-shot … no-replica + secondary:in-flight … insufficient-window + secondary:on-death …`；
  `B: secondary:on-death … unmeasured-pixels`；`C: charge:charge-shot … no-replica + secondary:in-flight … + summon:bee … no-replica`；
  `D: charge:charge-shot … no-replica + secondary:in-flight/on-death …`。
- ⇒ **同一批条目、同一批原因码**（`no-replica` / `unmeasured-pixels` / `insufficient-window`）——本轮 UI/诊断改动**没有**引入它们。
  （台账 F.172 那句"唯一门失败＝既有 `SHOT-LIFE-FAIL`"只描述了**门**，把分类覆盖里的**产品失败**漏记了 ⇒ 本项顺手更正口径。）

#### ③ 新定位（比"待补"更进一步的事实）

- **发送侧是好的**：蓄力类的发射端读数 `SHOTS-CLASS shooter slot=1 entry=charge:charge-shot gun=328 name=Charge_Shot
  carrier=sprite target=Projectile/ProjectileCollection tiled=False child=False charge=release-full/variant/True **captured=True**`
  —— 蓄力弹**被捕获并发出了**（推翻"发送侧没进 0x77"这个旧假设）。
- **接收侧没有可解析目标**：三端对该发都是 `no-replica`，且接收侧计数
  `Teammate projectile visual unresolved` = **0**（A/C 两端都查过）⇒ 接收端**根本没走到"解析 prefab"这一步**，
  即**帧没到**（不是"到了但画不出"）。
- 旁证：日志里那条 `Teammate projectile body is not a tk2d sprite: 54:Bowcaster_Projectile(Clone)
  comps=Transform,SpeculativeRigidbody,Projectile children=3` —— 这类弹丸**在捕获那一刻本体连 sprite 组件都没有**
  （与台账"原因 3：提前生成、延迟就绪"同族），而 `PlayerShotSprite` 已经会往子物体找
  （`GetComponentInChildren<tk2dBaseSprite>(true)`）⇒ 说明该 prefab 的 sprite 是**更晚**才挂上的。
- ⇒ **下一步的定位方向**（留给专门一轮）：帧采样（`ProjectileSnapshotInterval=0.05s`）与"弹丸存活窗口/sprite 就绪时刻"的
  竞态 —— 要么给未就绪弹丸**补一次重试捕获**（台账"要做"第 2 条的原文），要么把该类按 F.172 的做法**声明为缺口**。

#### ④ 仍未做（如实）

- `P3-2` 的**修复**：本轮只做"定向验证 + 定位到接收侧帧未达"，**没有改产品**。
- 三类完整度（方向/冻结/碎裂）逐类断言：`frz/sht/qsh` 计数已进周期 diag（F.178），**覆盖场景未跑**。
- **日期**：2026-09-21


---

## 附 G：恢复残片（旧修订段落，**原文保留**）

> 2026-09-22 整理：本文件在 2026-09-21 03:20 被误覆盖后由会话日志重建，重建稿件把**上一代计划书**的段落
> 与当前台账**交织**在一起（同一条目两处出现、正文被无关段落截断）。整理时按"只搬不删"处理：
> 下面这些段落逐字保留，只是从清单正文里挪出来，方便按 P0–P6/V 顺序阅读。
> 若某段仍被正文引用，请以正文为准并在下一次回填时把结论写回对应条目。

### 残片｜0. 先说三个从源码挖出来的关键事实

## 0. 先说三个从源码挖出来的关键事实
- 敌人副本：`HandleEnemySpawn` 在 `CanCreateEnemyDummies()` 之后检查配额；配额用尽则把该

### 残片｜1. 总览

## 1. 总览

### 残片｜4. 对三份既有文档的核实结论

## 4. 对三份既有文档的核实结论
- descriptor 的**定向请求**显式用例（计划 8.2.3-4）与“定义从未到达”时的 pending 请求路径；
|---|---|---|---|
| **P0** | 非主机卡顿止血（最高优先） | 3 | 🟡 实现完成（3/3），弱网/反例专项待验 |
| **P1** | 收包泵与计量 | 2 | 🟡 实现完成（2/2），弱网量化待补 |
| **P2** | 跨代际缺陷 H1–H8（环境/拾取/货币/可靠流） | 9 | 🟡 实现完成（9/9），定向反例待补 |
| **P3** | 死亡表现与弹丸可见 | 2 | 🟡 实现完成（2/2），定向反例待补 |
| **P4** | 4P 裁定落地（`D17`–`D36`） | 8 | 🟢 实现完成（8/8；`D17`–`D36` 均已落，见 §1 各项） |
| **P5** | 同步缺口补全（Curse/神龛/NPC/环境细节） | 26 | 🟡 **23 项完成**（第 27 轮续⑯ 后：P5-16 经原生分支表复核收口；剩 P5-15 ⚠️待裁定、P5-19 两个新交互入口 ⚠️、P5-25② 属 `Revision 64→65` 批次 ⚠️；均走**零升版路线 B**） |
| **P6** | 清理与诊断 | 3 | ✅ 已完成（P6-1/P6-2/P6-3 均已在位并回填，见 §1） |

<!-- [恢复缺口 行约 113] 该行段未被任何一次读取/grep 覆盖 -->

- **遗留**：② **内核丢弃量无计数器** —— 用户态在 Windows 上**拿不到** UDP 内核丢包计数（`SO_RCVBUF` 溢出不会以任何可读形式回报）。可行的诚实口径是"**对端自报发送数 vs 本端解码数**"，但那需要线上带一个每连接的累计发送计数（心跳/遥测里各 4 字节）⇒ **属线格式变更**，已列入附 D.8，与 `P5-6`/`P5-11`/`P5-19`/`P5-7` 同批升版；③ 清场/换层回落未对...

<!-- [恢复缺口 行约 115] 该行段未被任何一次读取/grep 覆盖 -->

  - 秘密房相关代码里唯一的随机是 **表现层**：`decompiled/SecretRoomManager.cs:147,152,215` 用 `Random.Range` 从 `SecretRoomSimpleTriggersFacewall/Sidewall/ComplexTriggers` 里**挑一个触发器 prefab/VFX**——只影响"用哪张触发图"，不影响"有没有秘密房/在哪"

<!-- [恢复缺口 行约 117] 该行段未被任何一次读取/grep 覆盖 -->

| 死亡表现 | `src/EtgMultiplayerDeathFx.cs`、`EnemyDeathProfiles.cs`、`BossDeath.cs` |
- **P5.B**（P5-7 ~ P5-11）神龛（14 种）与 Magnificence、生命分配器
        public long Delta;         // amount the caller must add to the native wallet
- **P5.D**（P5-14 ~ P5-21）NPC / 任务 / Past / 传送 / 秘密房
- **P5.E**（P5-22 ~ P5-26）物件 / 陷阱 / goop / 状态效果 / Jammed

<!-- [恢复缺口 行约 123] 该行段未被任何一次读取/grep 覆盖 -->

**建议顺序**：P0 → P1 → P2 → P3 → P4 → P5 → P6。
**V 类 6 项可并行**，其中 **V-1（原始日志归档）建议最先做** —— 它把 P0 的 C 级证据提升到 B 级，**决定 P0 的因果结论能否成立**。
  那属于 `P5-19/P5-22` 的房间状态同步范围，届时再评估。本节结论到此为止。
> ⚠️ **P5 内部有依赖顺序**：`P5-1`（Curse）→ `P4-4`（Mimic 均值）；`P5-2`（Coolness）→ `P4-5`（Vorpal）；`P5-4`（属性重算）→ `P5-8`（神龛）；`P0-1`（Goop 止血）→ `P5-24`（goop 类型补全）。
> 若跨阶段有依赖，**允许跳到被依赖项先做**，但要在清单里注明原因。
| **燃烧** | DoT 掉血 | ✅ 掉血走 `P5-1` 生命上报（每槽位权威值） | 他人视图的**火焰表现**（可选） |
---

<!-- [恢复缺口 行约 131] 该行段未被任何一次读取/grep 覆盖 -->

### 残片｜1. 优先级总览（先做这些）

## 1. 优先级总览（先做这些）
- **状态**：✅ **已完成（见 F.2、F.12）** —— 遗留①的弱网复跑已做（F.2：反例风暴未发生，限流/背压收益在本配置下不可量化），该跑发现的 `E6`（基线分片无重传且看门狗把「从未验证」排除在外）已修复并弱网验证 `got=387 installs=3` + 干净回归全绿
- **改动**：
  - `src/EtgMultiplayerGoop.cs:50-55` 新增 `GoopFreshBaselineRepeatSeconds=2s` + `goopFreshBaselineThrottled`；`:895-903` 新增 `goopBaselineRequestedAt`/`GoopBaselineRepeatSeconds=1.5s`/`goopBaselineRequestsSuppressed`
  - `src/EtgMultiplayerGoop.cs:872,1026` 客户端的 `RequestWantBaseline` 位改为经 `GoopBaselineWantAllowed()` 限流（首个请求即时，之后 ≥1.5s 才重发），把"cut 停滞 → 疯狂要 baseline"截断
  - `src/EtgMultiplayerGoop.cs:930-933` `RequestGoopBaseline` 在 want 由关转开时把限流器复位，保证真正升级请求及时发出
  - `src/EtgMultiplayerGoop.cs:754-770` 主机 `HandleGoopRequest` 的"cut 低于 journal → 改发全新 baseline"路径加**每对端** `Peer.goopFreshBaselineAt` 限流（`EtgMultiplayerMod.cs:209-215` 新增字段），窗口内只发一份，不再 0.1–0.5s 轮换 baseline id
  - `src/EtgMultiplayerGoopBaseline.cs:565-575` install 队列背压：旧 baseline 仍在排空（>192×8 cells）且本次 Begin **非本端主动请求**时拒收新 Begin（`goopBaselineBackpressureRejects`），避免"每帧清 192、灌 31896"的单调增长
  - `src/EtgMultiplayerGoopBaseline.cs:1052-1057` diag 新增 `:va`(verified−applied 差)、`:qc`(当前 install 队列深度)、`:bp`(背压拒收)；`src/EtgMultiplayerGoop.cs:864-865` 新增 `:fbt`/`:brs`；`src/EtgMultiplayerGoop.cs:847-849` 清理随 `ClearGoopState` 复位
- **证据**：
P6-1..P6-3                ← 清理与诊断
  - 离线 R4 goop 合同门：`failures=0 cases=38`（`build/next-round/r4-contracts-20260919-213052-544`，候选 `r8-892d1d8ffc5c-p64-maint`）
    //     各自 Jam，是 Jam 位分歧的根源（`D19` 取消聚合后更明显）。清单 P5-26 因此裁定：
- **哈希**：build/deployed `892D1D8FFC5CE63CBB9D954DFE9685C5B1F7989AC2409F4642BF98A231F28CE0`（build==deployed）；改动前 deployed `638400B64C60…`
- **遗留**：① 未在**弱网/丢包**下复跑“cut 停滞 → 重复 baseline announce”专项反例（限流与背压的收益需弱网量化）；② ~~`r1` 运行器报 `infra=INVALID`（我用 `-CandidateProfile` 传的 JSON 与 r1 期望的 profile 结构不一致），候选出处应改用规范 profile~~ → **根因已定位（2026-09-19）**：两个入口吃两种**不同格式**的候选凭据——契约门（`test_r2_contracts.ps1` / `test_r3_contracts.ps1`）要的是 **JSON profile...
- **日期**：2026-09-19
6. [真实负载归档A][e-load-a]的`bullets=0`取的是`remoteProjectiles`，主机自然不能用它证明原生弹幕密度；客户端末帧3发也不是峰值。`gunBps=30`是估计参数，不是统计出来的每秒出生。
---
    //      P5-26 同一个实现），并按既有的 `curseRevision` 缓存（与 `JammedMeanCurse` 同款写法）。
- [x] **P0-2 内核缓冲溢出补偿与重同步（M10 加码）**
    // 协议（两个**加法型** opcode，不动 `WireProtocol.Revision`）：
- **现象（C 级）**：`kernelPendingBytesMax=4194304`（非主机2，4MiB 顶格）、`1473544`（非主机3）
- **A 级源码事实**：
2. `one native death reward has total value 10`（150ms 档 Client2 deadline expired，归属 R3）：
  - `EtgMultiplayerMod.cs:3403-3414` —— 硬预算到期停止读取，剩余留在 socket（证明"本帧没处理完"，**不证明已丢包**）
  - `EtgMultiplayerMod.cs:3464-3480` —— deferred 队列达 1024 包或 2MiB 时**明确丢弃**并计 `pumpOverflow`/`goopChunkBacklogDrops`（这是可计数的应用层丢包）
  - `EtgMultiplayerMod.cs:3538-3550` —— 记录停泵时残留 `PendingBytes`，字段名是 leftover/**不是 drop count**
- **⚠️ 措辞要求**：**不得**把 `kernelPendingBytesMax=4MiB` 直接写成"内核已经丢包"。要证明溢出必须组合：`ReceiveBufferBytes` 实际回读值 + `PendingBytes` 长时间贴近上限 + `pumpHardStop`/`pumpLeftoverPeak` + 发送端序列与接收端 `goopChunkReadFromSocket → goopChunkHandedToPacket` 的缺口
- **要做**：
  1. **溢出计数告警**（**明确区分 pending vs dropped**，别再用同一个字段名）——落点 `EtgMultiplayerUdpTransport.cs:43-50, 67-73, 92-95`
  2. **关键有序流丢包后主动重拉**：goop baseline（`EtgMultiplayerGoopBaseline.cs` 的 `RequestGoopReplay` 已存在，确认是否覆盖本路径）、死亡描述符（与 P3-1 共用机制）
  3. **应用层 `pumpOverflow` 纳入周期 diag** —— 落点 `EtgMultiplayerMod.cs:3464-3480`（这是**可计数的应用层丢包**，比内核 pending 更可靠）
- **验收**：弱网（80±20ms/3%、150±50ms/10%）下断言 `pumpOverflow == 0` 或 burst 后 5s 回稳；`PendingBytes` 不持续贴近上限
  ⇒ **吊灯**（`HangingObjectController`）与**塌方**（同组件，夹具同类登记）**端到端同步验证通过**：
- **状态**：✅ **已完成（见 F.3、F.12）** —— F.3：弱网 80/20/3 下四端 `pumpOverflow=0`、pending 峰值 3.3–12.6KB 未贴上限（A 端唯一失败为合成搅动负载的发布门，与弱网无关）；F.12：本项所写的半基线看门狗缺陷已修并双验（150±50ms/10% 档未跑）
- **改动**：
  - `src/EtgMultiplayerMod.cs:3240-3244` 新增 `pumpOverflowBytes`（区分"应用层丢弃字节"与内核 pending 字节）；`:3482-3483` 在 `pumpOverflow++` 处累加字节
  - `src/EtgMultiplayerProfiler.cs:999-1008` PROFILE 周期行新增 `pumpOverflow` / `pumpOverflowBytes` / `pumpHardStop` / `pumpLeftoverPeak` / `recvBufferBytes`，与既有 `kernelPendingBytes*` 明确分栏（pending vs dropped 不再共用字段名）
  - `src/EtgMultiplayerGoopBaseline.cs:804-826` 新增半基线看门狗 `TickGoopBaselineWatchdog`（TTL 3s）+ `goopBaselineAssemblyTimeouts`：Begin 到达但 chunk 因内核缓冲/应用积压丢失、长时间未完成时，主动重发 baseline 请求（关键有序流丢包后主动重拉）
  - `src/EtgMultiplayerGoop.cs:1025` 在客户端每帧 `TickGoopRepair` 里调用看门狗；`src/EtgMultiplayerGoopBaseline.cs:1082` diag 增加 `:at`
- **证据**：
  - 四端 `T06-01` 复跑（含本项看门狗）：**A 85 / B 84 / C 87 / D 86 checks，product=PASS failures=0**（`build/four-player/r1-20260919-213755-617/`）
  - 离线 R4 goop 合同门 `failures=0 cases=38`（`build/next-round/r4-contracts-20260919-213052-544`）
        // ⇒ 走延迟物化。
        "conveyor", "cartturret", "simpleturret"

<!-- [恢复缺口 行约 200] 该行段未被任何一次读取/grep 覆盖 -->

- **状态**：产品修复**已派单**（`src/` 侧，离线编译；部署后由跑批验证）。⚠️ 语义裁定项（联机中途保存退出应如何表现）留给用户。
- **日期**：2026-09-19
  四端 `FireplaceController.OnCellGooped → OnFireExtinguished → GrateRigidbody.enabled=False`；证据 `CROSS-END-AGREE kind=fireplace ends=4 distinct=1 value=phase=after grateEnabled=False fireObject=True`
    //      不自己猜布局：`ForceBlackPhantom` 走强制分支；直接调用走 `BecomeBlackPhantom` postfix。
- [x] **P0-3 金币 claimId 命名空间冲突**
    //
- **现象（C 级）**：整局主机 8426 次 duplicate 应答、两端共 **31/8447** 成功、单对冲突重复 472 次（`answer ignored: answer coin=31 txn coin=42`）
- **A 级源码事实**：
- **A 级源码事实**：
  - `EtgMultiplayerCurrency.cs:616-628` —— 两客户端的 `nextCoinClaimId` **各自从 1 独立递增**

### 残片｜3. 玩家状态 / 呈现 `✅ R8 已交付，2 处缺口`

## 3. 玩家状态 / 呈现 `✅ R8 已交付，2 处缺口`
  - `EtgMultiplayerCurrency.cs:1960-2007` —— 达 `CoinClaimAttemptBudget=40` 后进入慢重试/`starved`（**不是无限 0.35s 重试**）
- **要做**（三选一为主，第三项必做）：
  1. **命名空间分区**：claimId 加 slot 前缀（或哈希）—— 落点 `EtgMultiplayerCurrency.cs:616-628`（`nextCoinClaimId` 生成处）
  2. **或**主机键改为 `(slot, claimId)` —— 落点 `EtgMultiplayerIncome.cs:790-838`（`CoinClaimRegistry`）
  3. **必做**：**"answer coin 不符"的事务立即终止**，而非无限重试 —— 落点 `EtgMultiplayerCurrency.cs:741-752`
                || state.enemies == 0 || __instance.IsSealed) return;
- **⚠️ 与 P2-6（`H5`）的关系**：claim 答案记录跨连接代际丢失是**同一个事务体系的另一半**，建议一起改
- **验收**：离线夹具构造"两客户端同 claimId"场景，断言不冲突；四端 `currency` 场景断言领取成功率（**这不是性能问题，即使不考虑卡顿也必须修**）
    // `SpinningTrapController` 在 dump 里**没有任何静态 prefab 给源**（grep 只命中自身定义）。
- **状态**：✅ 实现完成，四端 currency 场景已验（PASS），claimId 冲突专项反例 **`R3-C15` 已在位并通过**（`tests/R3ContractTests.cs:516-600`，纯逻辑、不需宿主/套接字）——**2026-09-21 复核**：`R3_CONTRACTS r8-09e7b77b9a11-p64-d7f265 protocol=64 recovery=6 failures=0`（run `build/next-round/r3-contracts-20260921-204924-194`），`R3-C15 claim-id-namespace` = `PASS`，读数 `slots=5 counters=4096 distinct=True roundTrip=True sameCounterDistinct=True zeroNeverIssued=True (20480 ids); mismatch refused=True state=5 latched=False retryRefused=True; foreign answer ignored=True`；旧行为模型（无 slot 前缀）如实 `FAIL-as-expected`（`collision=True … retries forever=True`）。⇒ 该条遗留①**早已关闭**，此前状态行是陈旧记录。
- **改动**：
  - `src/EtgMultiplayerCurrency.cs:221-241` `nextCoinClaimId` 改为经 `NextCoinClaimId()` 生成，claimId 高字节带**本地 slot**（slot 0 用 [0,2^24)，slot 1 用 [2^24,2^25)…），wire 字段仍是单个 uint → 两客户端**不再可能**同号（命名空间分区）
  - `src/EtgMultiplayerCurrency.cs:599`（meta coin）与 `:638`（BeginLocalCoinClaim）两处 `nextCoinClaimId++` 改用 `NextCoinClaimId()`
    // snapshot.  It never touches the wallet: it reports the delta and whether
| 6 | `R1 T10-01` | `r1-20260920-202522-628` | 23/20/19/19 | 0 | — | `infra=PASS product=PASS protected=True`（详 **F.154**）；`CROSS-END-TABLE rows=40 agree=25 diverge=15`（diverge 里 14 行为跨轮稳定的已归档逐端设计差异：conveyor 时钟值、cursepot `reportedSlot`、table-clear alive 计数、trap-family 清单顺序等；余 1 行 `hanging-state` 的定位见下方专条）；VERIFIED：gunbermuncher ×3（真源 prefab + ...
- **遗留**：① ~~未构造"两客户端同 claimId"离线夹具反例（因生成端已从源头消除同号，反例只能验证 `NextClaimId` 的 slot 分区与 `Mismatched` 终态；建议补一个纯逻辑夹具）~~ → **已补（2026-09-19）**：纯逻辑夹具 `R3-C15 claim-id-namespace`（`tests/R3ContractTests.cs:515-600`）——无需宿主/套接字/真实金币，两侧都用**产品自己的**算术：(a) 命名空间 —— 5 个 slot × 4096 个 counter = **20480 个 id 全部唯一** + `SlotOf`/`CounterOf` 往返 + 同 counter 不同 slot 不撞 + **0 永不发号**；旧行为模型（无 slot 前缀）撞且无限重试 = FAIL-as-expected；(b) mismatch 终态 —— 答案指向另一枚币 ⇒ `State=Mismatched(5)`、`Latche…
- **两轮 `agree/diverge` 差 1 的**行级定位**（我做的，非口径推断）**：两次跑各自的 `cross-end-observations.tsv` 都是 **40 行、行集完全相同**（`case`+`kind` 逐行对齐），verdict 只在 **1 行**上不同 —— **`kind=hanging-state`**（吊灯下落状态）：20:25 轮 `DIVERGE`，19:35 基线 `AGREE`。

<!-- [恢复缺口 行约 229] 该行段未被任何一次读取/grep 覆盖 -->

  - **不影响两轮判定**：`CROSS-END-TABLE` 是观测/归档表、不参与 PASS/FAIL（同轮 15 行 diverge 而 `product=PASS`、`failures=0`）；但 `hanging-state` 的 **NaN 读数值得单独跟进**（是夹具读到的 NaN 还是产品值，本表不足以判定 ⇒ 此处不作为产品缺陷记录）。
- **哈希**：build/deployed `22A5FF4393B9085C4826B390767BF22A9A108D3FAE650A7EBFD4ED6AD6877E39`（一致）
- **遗留**：① ~~未构造"两客户端同 claimId"离线夹具反例（因生成端已从源头消除同号，反例只能验证 `NextClaimId` 的 slot 分区与 `Mismatched` 终态；建议补一个纯逻辑夹具）~~ → **已补（2026-09-19）**：纯逻辑夹具 `R3-C15 claim-id-namespace`（`tests/R3ContractTests.cs:515-600`）——无需宿主/套接字/真实金币，两侧都用**产品自己的**算术：(a) 命名空间 —— 5 个 slot × 4096 个 counter = **20480 个 id 全部唯一...
- **日期**：2026-09-19
  - **`R4BinaryProbe` 直读元数据**：`protocol=64`、**`recovery=6`**、四份契约样例 `opsAccepted/requestAccepted/chunkAccepted/appliedAccepted=True` ⇒ **「零升版（`Revision` 仍 64）+ `RecoveryFormat` 5→6」的硬证据**，不再依赖 profile 的硬编码。
---
            if (wallet == null || !commit.IsValid)

### 残片｜5. 库存 / 装备 `✅ 强，但 2 个真实 bug`

## 5. 库存 / 装备 `✅ 强，但 2 个真实 bug`
- **注意相位归属**：`TickEnemyGhosts` 在 `ghosts` 相位（`:1003-1009`），实测仅 0.6–1.3ms。**15ms 的大头在 `TickCombat`（`:1010`），需拆分**
- **要做**：把 `TickCombat` 细分为"`ApplyDamage` 原生调用" vs "索引/查询"
- **验收**：新增子相位计量后，能定位 15ms 的具体构成
### TODO
- **状态**：✅ 已完成（计量落地并在四端 combat 用例中实测出构成）
- **改动**：
  - `src/EtgMultiplayerProfiler.cs:129-150` 新增 `ProfileCombatHit(applyMs, indexMs)` 与 5 个累加器（`perfCombatHit{Samples,ApplyMs,ApplyMaxMs,IndexMs,IndexMaxMs}`）
  - `src/EtgMultiplayerProfiler.cs:1032-1039` PROFILE 周期行新增 `combatHitN` / `combatHitApplyAvg` / `combatHitApplyMax` / `combatHitIndexAvg` / `combatHitIndexMax`（每次命中的均值与峰值）
        // 主机→全体，一具敌人的 Jam 判定）与 `MsgJammedState`（0x91，主机→全体，整层 Jam 集合的分块心跳）
        // 是 P5-26 Jammed 系统的加法型通道：判定改由主机用四人 Curse 均值掷一次并广播，客户端**不重掷**。
| **D28** | **每人独立随机装备/品质：采纳** | `D14`、`R-3` | 正式拍板（此前停在"当前建议"）。含：品质档位限 `COMMON..S`；池耗尽允许重复；**主机 slot 0 保留原生掉落、客户端 slot 1-3 独立抽取**这一不对称**保留**，但结算页标注来源 |
| **D29** | **邪教徒 NPC 门禁：取消，全员开放** | `R-10` | 让所有 NPC 服务对所有人开放（店主、铁匠、Tailor、Winchester、Sell Creep、Muncher 等）；**Old Man 恢复给物品**；`Number 2` 的"队友死亡加成"改为**全员存活时失效**（只剩你一个才是孤军） |
| **D30** | **Cultist's Past：4 人 FFA；其他 Past 全员进入** | `R-11` | 邪教徒的 Past 改 4 人 FFA（各 1 把 Magnum、3 心、2 空响弹、保留护甲）；**最后存活者获胜，全员解锁**邪教徒 alt 服装（避免只有一人解锁的挫败）。其他角色的 Past（单人 PvE）改为**四人一起进入**，Boss 血量按人数缩放 |
| **D31** | **Rat 拳击（Punch-Out）：host 单独对战，奖励全队共享** | `R-12` | 招架是逐帧判定（Tail Whip 无黄闪、Heal 只能右拳），网络下不可精确复制。**host 进行拳击对决、其他人在旁观战，奖励全队共享**。实现须**本地判定 + 主机宽容窗口校验时间戳** |
| **D32** | **霸权币：各机独立** | `R-16` | 与 `D1` 一致。元进度是存档级，各机管各自的 |
| **D33** | **解锁/成就/元进度：各机独立，但捷径在会话内按 host 放行** | `R-17` | 各自存档各自解锁；但**只要 host 解锁了捷径，会话内允许全员使用**（host 权威，避免卡进度） |
| **D34** | **Mimic 判定：取四人均值** ⬅️ **取代 `D19`** | `R-7`、`D20` | Mimic **概率** = 四人 Curse 的**均值**（非各自独立、也非求和），判定结果**四人一致**（同一箱子对所有人都是/都不是 Mimic）。**主机权威判定**。这同时回答了 `D20` 遗留的"每人独立 vs 主机一致" |
| **D35** | **速通计时器：不需要** | `Q-12` | 不做 4P 下的"谁是主角"裁定，**相关同步不实现** |
| **D36** | **`COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER` 不保持** | 事实 3、`D26`、`D17` | **移除/不生效**。原版合作把敌人子弹降到 90%，**4P 不采用这个补偿**（即保持 ×1.0）。⚠️ 若沿用 `GameType.COOP_2_PLAYER` 会**自动生效**，必须显式覆盖为 1.0 |
---
                // P5-5：LotJ 的存在位（主机 → 全体）与触发上报（客户端 → 主机）同样归楼层作用域
- [x] **P1-2 `HandlePickupRemove` 与 Goop 安装移出收包泵**
            if (commit.CommitSeq < wallet.InMemoryAppliedCommit)
- **A/B 级事实**：`RECV-SLOW` 分布（pid13460）：**`0x53 MsgPickupRemove = 537 次`**、`0x4F = 225`、`0x4E = 9`。`HandlePickupRemove`（`EtgMultiplayerPickups.cs:773`）在收包泵内**同步执行**赢家 `Pickup()`/销毁，清场时一帧排队多条 → 40–50ms 尖峰
- ⚠️ 旧档 `PROFILE type=0x53 n=212 total=3693ms max=1ms` **自相矛盾**（212×1ms ≯ 3693ms）→ profiler type 统计口径有 bug（见 P6-3）。**3693ms 不宜作实锤**，537 次 RECV-SLOW 是可靠证据
- **要做**：把 `HandlePickupRemove` 与 Goop 安装改为**走 tick 限额重放**，不在收包泵内同步执行
- **验收**：弱网清场场景，断言 `RECV-SLOW` 显著下降

- **状态**：🟡 实现完成（拾取移出已落地，Goop 安装本已走 tick），弱网 `RECV-SLOW` 对比待做 —— 剩余：②每帧预算 2 未做调优对比、③Goop End 组装仍在泵内（一次性、已背压）；弱网 `RECV-SLOW` 对比**已做**（见 F.4：四端全绿、次数与 p50 不随弱网变化，仅主机一次 61.27ms 尖峰）
- **改动**：
  - `src/EtgMultiplayerPickups.cs:92-103` 新增 `deferredPickupOutcomes` 队列 + `DeferredPickupOutcomesPerFrame=2` + `pickupOutcomesDeferred/pickupOutcomeDeferPeak`
  - `src/EtgMultiplayerPickups.cs:808-812` `HandlePickupRemove` 不再在泵内同步调 `FinishClientPickupOutcome`，改为 `EnqueueDeferredPickupOutcome`（outcome 仍**同步登记**、id 同步占用，Ack 语义不变，只有原生 `Pickup()`/销毁挪出泵）
            if (commit.CumulativeEarned < wallet.InMemoryAppliedEarned)

<!-- [恢复缺口 行约 275] 该行段未被任何一次读取/grep 覆盖 -->

  - `src/EtgMultiplayerPickups.cs:131-134` diag 新增 `:pd`/`:pk`/`:pq`（延迟条数/峰值积压/当前队列）
  - **Goop 安装**：`TickGoopBaselineInstall`（`EtgMultiplayerGoopBaseline.cs:828`）本就由主 tick 调用、每帧限 192 cells，**从未在收包泵内执行**——本项只补充说明；`HandleGoopBaselineEnd` 的 End 组装为每 baseline 一次性成本，已由 P0-1 背压限制其频率
- **证据**：
  - 四端 `pickups` 场景：**FOUR-PLAYER-PASS**（D 163/163 等）——"race / passive / active / ducttape / crossfloor：exactly one native inventory owner and matching host decision on all four processes"、"personal equipment：each player receives an independently rolled reward; replaying a reward token never re-rolls"（`build/four-player/20260919-214952-247/`）
  - 客户端 B/C/D 实测 `pkc=...:pd15:pk3:pq0` → **15 条拾取移除被移出泵、单次 backlog 峰值 3、最终全部排空**，且**恰好一次**发放（场景断言）

<!-- [恢复缺口 行约 281] 该行段未被任何一次读取/grep 覆盖 -->

- **哈希**：build/deployed `2E0F7A1A56D60832DD2FFB253E8073BDF1FD3C94176252378AA6F9FA948507B1`（一致）
- **遗留**：① **弱网 `RECV-SLOW` 前后对比未做**（验收要求的量化收益）——需 `-LatencyMs 80 -JitterMs 20 -PacketLossPercent 3` 清场场景跑；② 每帧预算 2 是保守值，未做不同预算的对比调优；③ Goop End 组装仍在泵内（一次性、已背压），若未来出现更大的 baseline（>46 chunks）可再评估
- **日期**：2026-09-19

### 残片｜7. 经济 / 掉落 / 隐藏统计 `⚠️ 有活跃故障 + 大片空白`

## 7. 经济 / 掉落 / 隐藏统计 `⚠️ 有活跃故障 + 大片空白`
---
### 7.1 货币 `🟡`

### 残片｜9. 模式变体 `🟡 仅检查点捕获，无会话内同步`

## 9. 模式变体 `🟡 仅检查点捕获，无会话内同步`

<!-- [恢复缺口 行约 456] 该行段未被任何一次读取/grep 覆盖 -->

### 残片｜11.5 🤔 需要你重新裁定的新需求（不要直接实现）

## 11.5 🤔 需要你重新裁定的新需求（不要直接实现）

<!-- [恢复缺口 行约 498] 该行段未被任何一次读取/grep 覆盖 -->


- [x] **P3-2 蓄力/光束弹丸队友可见**

- **现象**：蓄力类武器（弓、弩、蓄力炮、光束等）发射的弹丸，**队友屏幕上看不到**
- **根因位置**：`CaptureLocalPlayerShot`（`EtgMultiplayerPlayerShots.cs:137-147`）的**多重排除**
- **排除条件原文**：
  ```csharp

<!-- [恢复缺口 行约 506–508] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 510–512] 该行段未被任何一次读取/grep 覆盖 -->

- **四个叠加原因**（按影响排序）：
  1. **`BeamController` 无条件排除** —— 光束类（含**大量蓄力光束武器**：光束步枪、Disintegrator、Crescent Crossbow 蓄力光束等）整类被跳过（`PlayerMeshes.cs:249`、`PlayerShots.cs:142` 都排除）。**这是"蓄力看不到"最大的一块** —— 很多蓄力武器发的就是 beam
  2. **`tk2dTiledSprite` 排除** —— 部分蓄力/持续弹用平铺 sprite，同样被跳过
  3. **蓄力弹"提前生成、延迟就绪"** —— 蓄力帧就实例化弹丸，此刻 sprite 可能未激活/无 Collection（`sprite==null` / `sprite.Collection==null`）；且 `:373` 的捕获循环**只在 `activeInHierarchy` 时捕获**。捕获在这一帧 return，**且该弹丸对象此后不再补捕获（无重试）** → 这颗蓄力弹**永远不进 `0x77`**
  4. **蓄力变体模板解析仍可能失败** —— `DescribeGunShot` 确实会遍历 `module.chargeProjectiles`（`:95-99`，kind=2），接收端也能按 kind=2 取 `chargeProjectiles[variant].Projectile`（`EtgMultiplayerProjectiles.cs:520-521`），**机制是在的**。但它要求 `PlayerShotSprite(sourcePrefab)` 非空且 collection/spriteId 匹配；蓄力 prefab 的 sprite 结构常与实发弹不一致 → `DescribePlayerShot` 返回 null → 丢弃
- **⚠️ 关键排除**：实测两台非主机的 `"Teammate projectile asset unresolved"` 计数**均为 0** → **主因是原因 1/2/3 的捕获期排除，不是模板解析失败**
- **接收端行为**：只画一个 sprite 影子（`ResolveProjectilePrefab` + `CreateRocketSprite`，`:408-425`），**不重演弹丸事件** → 只要发送端没把弹丸收进 `0x77`，接收端就**完全没有**它的任何视觉
- **要做**：
  1. **移除 `BeamController` 与 `tk2dTiledSprite` 的排除**（或为它们开专门通道 —— 注意 beam 已有 mesh 通道 `0x79`，见 `EtgMultiplayerPlayerMeshes.cs`，**先判断该走哪条**）
  2. **对 sprite 未就绪的弹丸做延迟重捕**（否则只是把"捕获期排除"换成"模板解析失败"）
  3. `:373` 的捕获循环不能只看 `activeInHierarchy`
- **验收**：四人分别用弓 / 弩 / 蓄力炮 / 光束，断言队友可见。**注意现有 beam 已通过 mesh 通道验证过**（4 类原生光束 + AWP 拖尾），所以本项重点是**蓄力弹与 tk2dTiledSprite 路径**

- **状态**：🟡 实现完成（移除 tiled 排除 + 未就绪计数），四端 shots 无回归；蓄力/平铺**定向**验证待补 —— 剩余＝弓/弩/蓄力炮/光束的**定向四人场景未跑**（现有夹具没有这四类武器、`tiled` 路径未被驱动）；连带发现的幽灵敌人链已判据达成（F.95：连续三轮四端 `absent`）
  - **2026-09-21 深夜（F.179）：定向验证已跑**（`-Scenario shots`，五类覆盖 beam/charge/secondary/summon/tiled）：`shots class coverage` 门失败，条目＝`charge:charge-shot …: no-replica`（三端）、`secondary:in-flight/on-death …: unmeasured-pixels`、`summon:bee …: no-replica`；与**旧基线** `20260921-193636-316`（F.172，本轮改动之前）逐条同型 ⇒ **非回归**。新事实：蓄力弹发射端 `captured=True`（发送侧是好的），接收端 `Teammate projectile visual unresolved=0` ⇒ **帧根本没到**（不是到了画不出）；旁证 `Teammate projectile body is not a tk2d sprite: 54:Bowcaster_Projectile(Clone)`（捕获那刻本体没有 sprite 组件）。⇒ 下一步定位"0.05s 帧采样 vs 弹丸存活/精灵就绪窗口"的竞态（或按 F.172 声明为缺口）；**本轮未改产品**。
  - **[2026-09-21 深夜·续27⑧ 定位更正（重要）]** 上面"帧根本没到"的推断**被证据推翻**：同一跑的四端周期 diag 里 `rx1102:obj127:…:rxpf0:rxsv0`（A）与 `rx1167:obj129:…:rxpf0:rxsv0`（C）—— **队友弹丸副本对象建了 127/129 个**、**prefab 解析失败 0 次、sprite 解析失败 0 次**；且观察端日志里有 `[shots-make] recv: slot=1 id=5 tmpl=328 kind=2` （就是那发 `charge:charge-shot`）⇒ **帧到了、副本也建了**。⇒ `charge:charge-shot … no-replica` 与 `secondary:* … unmeasured-pixels` 是**夹具侧的逐类读数**没量到（像素/`presented` 口径），**不是产品红**。下一步把夹具这条逐类读数修准（或按 F.172 的做法把这些类**声明为测量缺口**），产品侧本项无需再改。
  - **[续27⑧ 追加] 夹具侧失败点已缩到一处**：`tests/FourPlayerShotsWeapons.cs:1779-1792` 的身份匹配把 `kind` 与 `variant` 都算进"这是不是这一类复现体"（`Value<byte>(frame,"variant") != reading.FrameVariant` ⇒ 不算），而本次该发线上帧是 `tmpl=328 kind=2 mv=0:0`（variant=0）。⇒ 要么夹具按"部分蓄力"的 variant 去等（现在是 `release-full/variant`），要么把匹配放宽到 `template+kind+module`；两条都在夹具侧，不涉及产品。
- **本项（`P3-2` 定位）收口**：产品侧**无需再改**（帧到了、副本建了 127/129、`rxpf0/rxsv0`）；剩余是**夹具**这条逐类读数（`FourPlayerShotsWeapons.cs:1779-1792` 的 kind/variant 身份匹配）——属夹具修，已记在 F.179 追加里，不再挂在本项下。
- **改动**：
  - `src/EtgMultiplayerPlayerShots.cs:139-171` `CaptureLocalPlayerShot`：**移除 `sprite is tk2dTiledSprite` 的无条件排除**（原因 2）——接收端 `CreateRocketSprite` 用源 sprite 的**同一 collection 自绘一帧普通 `tk2dSprite`**（非平铺拉伸，`:414-425`），因此平铺源是合法取源
  - `src/EtgMultiplayerPlayerShots.cs:144-160` **拆开 `sprite.Collection == null` 的早退**：改为计 `playerShotNotReady` 后返回（原因 3：蓄力帧"提前生成、延迟就绪"的群体由周期重扫 `:373` 继续覆盖，计数把它从"静默"变为**可测**）；`DescribePlayerShot == null` 计 `playerShotUnresolved`
  - `src/EtgMultiplayerPlayerShots.cs:50-55` 新增 `playerShotNotReady/playerShotUnresolved/playerShotTiledCaptured` 计数；`src/EtgMultiplayerMod.cs:4625-4631` diag `shots=` 段新增 `:nrdy`/`:unr`/`:tiled`
  - **BeamController 排除保留（有意）**：清单已注明"beam 已有 mesh 通道 `0x79` 且 4 类原生光束 + AWP 拖尾已验证"，并按此**先判断该走哪条**——保留排除可避免与 mesh 通道**重复绘制**；本项重点转为 tk2dTiledSprite 与蓄力路径
- **证据**：
  - 四端 `shots` 场景复跑：**FOUR-PLAYER-PASS**（A 96/96、B 97/97、C 97/97、D 97/97，failures=0），"all four native weapons are visible, moving and use matching native sprite assets"、"simultaneous firing, lost packet recovery, harmless visuals and unchanged authoritative damage"（`build/four-player/20260919-223534-065/`）→ **移除 tiled 排除未造成回归**
  - 新计数已在四端输出：`nrdy0:unr0:tiled0`——**该夹具的四把武器非蓄力/平铺类，故 tiled 路径未被驱动**
  - **失败 attempt 保留**：首次 `shots` 运行（`build/four-player/20260919-223343-849/`）在**基础设施**层失败（role C 未在 60s 内初始化），与产品无关；复跑通过
  - 构建：零 error
- **哈希**：build/deployed `F55AA7C158BAD4B01CAECC9C89886B2D23DCD960920B95DD1E72B9B61C5E7EC0`
- **遗留**：
  - **[2026-09-21 夜·续27②] `tiled` 平铺弹丸路径已接成第五类覆盖并落地 stage 级判据**（F.172）：`tests/FourPlayerShotsWeapons.cs` 新增 `tiled` class stage（运行期谓词：默认模块 + 非 Charged + 非光束 + `tk2dTiledSprite`），runner 阶段 4→5 并新增「声明式缺口不许空洞」判据（发射端 `playerShotTiledCaptured>=1`）；离线门 `63/0` 与 `11/0` 全绿；四端实跑 `20260921-193636-316` 唯一门失败＝既有 `SHOT-LIFE-FAIL`。**本 build 该类记声明式缺口**（三跑三枪实测：平铺弹丸在按下那一帧无 sprite、带 sprite 的那颗只活一帧，夹具锁不到可判复现体；产品侧 `playerShotTiledCaptured` 1→3 且 `[shots-make] send/recv tmpl=54` 逐 id 对齐 ⇒ 捕获与 0x77 投递链路成立）。**仍未覆盖**：tiled 弹丸的队友可见性判据（需要一颗"平铺且活得够久"的原生弹丸）。
  - **验收要求的定向四人场景（弓/弩/蓄力炮/光束）未跑**——现有夹具没有这四类武器的专用场景；`tiled` 路径实测未被驱动，属**未验证**而非已通过
  - 原因 4（蓄力变体模板解析失败）未处理；清单已实测 `unresolved` 为 0，故本轮未动
  - `:373` 捕获循环仍以 `activeInHierarchy` 为门（清单第 3 条只要求"不能**只**看它"；周期重扫已提供第二条路径，未改门条件）
- **日期**：2026-09-19

---

<!-- [恢复缺口 行约 545] 该行段未被任何一次读取/grep 覆盖 -->

### 残片｜13. 附：Co-op 专属事实速查表

## 13. 附：Co-op 专属事实速查表

- **目标**：4P 下该值回到 **×1.0**（即不使用原版的 0.9 分屏补偿）
- **位置**：`Projectile.cs:587-593`（`num`）、`GameManager.cs:264`（常量值 `0.9f`）
- **理由**：0.9 是原版对"**两人共享一块分屏、视野受限**"的补偿。本 mod 每客户端独立相机、且 `D4b` 允许分头探索，**这个受限条件不存在**
- **⚠️ 坑**：若当前沿用 `GameType.COOP_2_PLAYER`，0.9 会**自动生效** → 必须**显式覆盖为 1.0**，不能靠"没设置"
- **⚠️ 三处必须一起改**（否则互相掩盖）：

<!-- [恢复缺口 行约 594–596] 该行段未被任何一次读取/grep 覆盖 -->

- [ ] **E-4** 🔴 **Hegemony Credits（霸权币）未作为共享钱包同步**。目前修了原生 HUD 隐藏 bug，让每人看见**自己**的钱包。⚠️ **但这是否算缺口取决于裁定**：霸权币是**元进度货币**（存档级，用于解锁），而 `D1` 已确立"货币本地扣除、各机独立"的哲学。若元进度也走各机独立，则**这条不是缺口**；只有当你希望四人共享元进度时才需要同步。**已由 `R-16` 裁定：各机独立**（与 `D1` ...
- [x] **E-5** 🔴 **Shell 掉落细节**：自爆敌人不掉币；陷阱/吊灯/桶击杀给得更少；战斗中结束后自动吸附（可卡住）；掉进深渊会在玩家头顶重现并自动拾取；Loot Bag 的币不自动拾取且会消失
- **最终公式**：`敌人子弹速度 = 基础 × Turbo(×1.3 或 ×1.0) × 1.0`
- **验收**：断言非 Turbo 下敌人子弹速度为基准值（不乘 0.9）

- **状态**：✅ 已完成（实测已为 ×1.0，无需改代码）
- **改动**：无玩法改动；由 `src/EtgMultiplayerMod.cs:4632-4654` 的新 `ebs=` 只读 diag 直接取证
- **机制（A 级源码）**：`Projectile.UpdateEnemyBulletSpeedMultiplier`（`decompiled/Projectile.cs:584-596`）里 `num` 只在 `CurrentGameType == COOP_2_PLAYER` 时取 `COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER`（0.9）；本 mod 在进局时把 `CurrentGameType` 设为 **`SINGLE_PLAYER`**（`src/EtgMultiplayerMenu.cs:781`）→ 该分支**不成立** → `num = 1.0`。⚠️ "靠没设置"的担忧不成立：是**显式**置为 SINGLE_PLAYER
- **证据**：四端实测 `ebs=1.3 turbo1 type0 stat1.3 coop1 health1 sec0 p11.3`（`build/four-player/20260919-224124-020/`）——`type0`（SINGLE_PLAYER）+ `coop1`（0.9 未参与）证明敌人子弹速度**没有**乘 0.9

<!-- [恢复缺口 行约 606–607] 该行段未被任何一次读取/grep 覆盖 -->

### R-17：解锁 / 成就 / 元进度是否全队一致

<!-- [恢复缺口 行约 609] 该行段未被任何一次读取/grep 覆盖 -->


        CheckProduct(passed, message);
            Write-Output ("STUTTER role={0} frames={1} avgMs={2} p95Ms={3} maxMs={4}" -f $role, $frames, $avg, $p95, $max)
**Curse 来源**：Big Boy +1、Blank Bullets +1.5、Blood Brooch +1、Bracket Key +1、Cursed Bullets +1、Elder Blank +2、Holey Grail +1、Katana Bullets +1、Knife Shield +1、Lament Configurum +1、Scouter +1、Shelleton Key +1、Sixth Chamber +2、Yellow Chamber +2；Boxing Glove +1、Casey +2、Excaliber +2.5、Fightsabre +2、Huntsman +1、Shellegun +1、Stone Dome +1、Unicorn Horn +1、Wood Beam +1、**Finished Gun +5**；Ammo Shrine +3.5、Angel Shrine +1.5、Dice "Cursed" +5、Hero Shrine 设...

- **目标**：4P 血量倍率取 **1.5** → 沿用原版**结构性公式** `(血量倍率 + 2) / 2` = **2.0**
- **原版公式**（`HealthHaver.cs:429-436`）：
  ```csharp
  float num = 1f;
| C-T7 | 主机从旧检查点恢复，随后收到回滚前的授予/日志 | 明确按检查点回滚，不把未来收入重新灌入 |
| C-T8 | 局外货币、手动限时币、Bank Bag、道具/售卖来源 | 分类正确；原版倍率只算一次；到期不当领取；来源规则有断言 |

<!-- [恢复缺口 行约 621–622] 该行段未被任何一次读取/grep 覆盖 -->

- [ ] **C-3** 🔴 **物品 → Curse/Coolness 的完整映射表**（上文两份清单），并保证拾取/丢弃/使用 Cigarettes 时两边同步
- [ ] **C-4** 🔴 **属性重算（recalculation）作为离散事件同步**。原版属性不重算不生效；重算触发于受伤、拾取/丢弃任何物品或枪、切枪等。**不同步这个事件会导致 Lord of the Jammed 在不同玩家屏幕上出现/消失时机不同**，且冷却/伤害值静默漂移
- [ ] **C-5** 🔴 **Lord of the Jammed 生成与追击逻辑**（含商店封锁、穿 Clone 重生）
- [ ] **C-6** 🔴 **全 20 项属性同步**：移动速度(7)、射速(1)、**精准度(1，反向：越高越散)**、生命(3/机器人0)、冷却、伤害(1)、弹速(1)、弹药上限倍率(1/飞行员1.1)、**换弹速度(1，反向：越高越慢)**、穿透(0，向下取整)、击退(1)、冷却、**附加弹匣**(0)、弹跳(0)、**每层附加空响弹**(0)、弹丸尺寸(1)、翻滚伤害(0)、对 Boss 伤害(1)、翻滚速度(1)、其它
- [ ] **C-7** 🔴 注意反向语义：Accuracy 与 ReloadSpeed 是"越高越差"，Piercing 向下取整，AmmoCapacity 四舍五入——同步时别按"越高越好"处理


<!-- [恢复缺口 行约 629] 该行段未被任何一次读取/grep 覆盖 -->

                            clientSealDiagAt = Time.unscaledTime;
                            LogBoth("client own-room seal: room=" + room.GetRoomName()
                                + " netSealed=" + ((state.flags & 1) != 0)
### R-18：秘密房生成本身是否已随种子一致

<!-- [恢复缺口 行约 634–636] 该行段未被任何一次读取/grep 覆盖 -->

                        currentRoomSealed = room.IsSealed;
  - **免疫清单**：`Glass Cannon`、`Makeshift Cannon`、`Yari Launcher`、`Boxing Glove` 三星拳、`High Kaliber` 灵魂、**单发 ≥1000 伤害**
- **验收**：断言 4P 下 Keep 层 cap = 60；断言 Boss Rush 无上限；断言免疫清单仍生效

                currentRoomSealed = gm.PrimaryPlayer.CurrentRoom != null && gm.PrimaryPlayer.CurrentRoom.IsSealed;
- **⚠️ 矛盾点**：
  - 本项**目标**写"4P 血量倍率取 **1.5** → 沿用原版结构性公式 `(血量倍率 + 2) / 2` = **2.0**"，但代入 `(1.5 + 2) / 2 = **1.75**`，**不是 2.0**
  - 本项的**行为变化表**列的是 `4P(2.0)`（Keep 30 → **60**、Forge 78 → **156**、Bullet Hell 80 → **160**），即要求倍数 **2.0**；而 2.0 要求血量倍率 = **2.0**（`(2.0 + 2) / 2 = 2.0`），与"取 1.5"冲突
  - 表下解释又写"**为什么取 1.5 而非线性外推的 1.75**" → 说明作者心里 **1.5** 是**血量倍率**，但没说明 DPS 倍数到底是 `1.75` 还是 `2.0`
- **两种自洽读法（结果差 1/7）**：

<!-- [恢复缺口 行约 647–648] 该行段未被任何一次读取/grep 覆盖 -->

- **证据**：

<!-- [恢复缺口 行约 650–652] 该行段未被任何一次读取/grep 覆盖 -->

            Write-Output ("STUTTER role={0} frames={1} avgMs={2} p95Ms={3} maxMs={4}" -f $role, $frames, $avg, $p95, $max)
- **验收**：断言同一箱子四人判定一致；断言均值公式正确

- **状态**：⬜ 未开始 —— **依赖阻塞**：需 `P5-1` 先落地（清单 §1 已注明 `P5-1 → P4-4`）。**按 §1 跳序许可先做 P5-1**，完成后回到本项
- **证据**：
- **遗留**：

- **目标**：Mimic 概率 = 四人 Curse 的**均值**（非各自独立、非求和）；**判定结果四人一致**
- **⚠️ 与 `D19` 的关系**：`D19` 原为"各自算各自的"，**`D34` 更新为取均值**。以 `D34` 为准
- **与 `D20` 的分工**（重要）：
  | 维度 | 规则 | 结果 |
    if ($Scenario -eq 'host-resume') {

<!-- [恢复缺口 行约 665–667] 该行段未被任何一次读取/grep 覆盖 -->

- **现有实现**：已是**主机决定 + 客户端视觉重放**（`EtgMultiplayerEnvironment.cs:1057` 注释：客户端不跑原生 `Open`，否则会 roll 自己的 `DetermineContents` 并在 mimic 变形上与主机分歧）→ **方向正确，需补的是"用均值而非各自"**
- **依赖**：需要 P5-1（每玩家 Curse 权威值）先落地
- **验收**：断言同一箱子四人判定一致；断言均值公式正确
| **D4b** | **"4 人分头探索 + 战斗房各自封锁"是专门设计**（用户 2026-09-19 明确） | 用户澄清；实现见 `src/EtgMultiplayerRooms.cs` | 不是"还没做同房"，是**刻意为之**。实现细节：`ClientWillSealOnEntry`/`ClientRoomEnteredPostfix` 按主机权威敌人数为**每个玩家各自封门**（修复客户端冻结 AI 导致永不封门的 bug）；`RemoteEntrySealGuard` 防止转发远端进房事件时连带封住主机没进过的房；`KeepOccupiedRoom*` 让队...
- **状态**：✅ 已完成（实现 + 实跑取证；"均值≠本机值"的分歧分支仅由计数覆盖，见遗留）
- **改动**：
  - `src/EtgMultiplayerWorldLoot.cs:288-299` —— 注册两个前缀：`SharedDungeonSettings.RandomShouldBecomeMimic`（宝箱）与 `RandomShouldBecomePedestalMimic`（基座）
  - `src/EtgMultiplayerWorldLoot.cs:744-821` —— `TryRollMimicWithAverageCurse`：忠实镜像原版流程（prerequisites → `overrideChance>=0` 交回原版 → `baseChance + perCurseChance × **四人均值**` → 项链 +10 → `Random.value <= chance`）；仅主机接管，客户端 `mimic=0`（不掷骰）

<!-- [恢复缺口 行约 676] 该行段未被任何一次读取/grep 覆盖 -->


- [ ] **L-11** 🔴 **钥匙 / Cell Key / Rat Key** 的锁具与门（lock-a-doora 1 钥、Oubliette 活板门 2 钥、Rat 通道 Gnawed Key、Cell 锁、Rat 箱）；Cell Key 在某层生成 cell 锁时同层掉落且自动拾取
- [ ] **L-12** 🔴 **生命分配器**（`HealthDispenser`，grep 零命中）：满血时交互存心、下层入口与商店取回、**每层重置**、地图左下角画半心、Forge 在电梯房出现、Bullet Hell 入口与 Lich 前房也有；只差半颗心时捡全心**不存**半颗
- [ ] **L-13** 🔴 **Spread Ammo 跨玩家加成** ✅ **已裁定（`D21`）**：给**全部队友**的所有武器 +20%。原版给当前枪 50%、其它枪 20%。实现须防叠加、`ceil` 一致、不加距离限制
- [ ] **L-14** 🔴 **Resourceful Rat 偷窃逻辑**（grep 零命中）：离开房间时偷地面护甲/弹药/物品/枪（**永不偷生命、空响弹、钥匙、霸权币、玻璃 Guon、Master Round**）；留下嘲讽纸条；快速返回则消失且不再尝试**除非玩家离 ≥2 个房间**（相连房间无论走廊多长都算相邻）；Ring of the Resourceful Rat 补偿；带 Resourceful Indeed 协同或击杀 Rat 则不偷。**已知合作 bug**：邪教徒捡起 Rat 正在偷的物品...
- [x] **L-15** 🔴 **Master Round**（无伤击杀本层 Boss；I–V 给心容器，机器人给 1 护甲；**合作模式下只影响持有者**；可丢弃并再拾取得到一个**空**容器；Sell Creep 3 shells；Rat 不可偷）

    // P5-23 第二批：每个 tier 的 prefab 上**与本任务相关的组件族**到底有没有（`CartTurretController`
    // 在 tier11 的车上是**子物件**、`MineCartController` 是车体、`ConveyorBelt` 在 tier9/10、
    // `PathingTrapController` 在锯片/滚木/冰锯 tier）。这份读数让"某一类在本夹具里有没有可摆的 prefab"
    // 不再依赖我读源码的推断。
    elseif ($Scenario -eq 'reconnect') {

<!-- [恢复缺口 行约 689] 该行段未被任何一次读取/grep 覆盖 -->


- **目标**：**取消**原版"两人 Coolness 之和"的跨玩家聚合，改为**按持枪者自己的 Coolness**
- **依赖**：需要 P5-2（每玩家 Coolness 权威值）先落地
- **⚠️ 附带检查**：原版 Vorpal 的暴击公式是否有 clamp/上限（wiki 未说明；我未在 `decompiled/` 定位到该求和逻辑）
- **验收**：断言只读持枪者自己的 Coolness，不读他人
- Eevee 实测 `r1-20260915-175924-811`：D 端 `FSM not Preprocessed: NPC_FoyerCharacter_Eevee(Clone) :
- **状态**：✅ 已完成（原生已满足"按持枪者自己"；附帯检查已答，无需改码）
- **改动**：无（本轮为取证，未改玩法）
- **实现依据（A 级源码，两条）**：
  1. **不存在"两人 Coolness 之和"的跨玩家聚合**：`decompiled/Gun.cs:2881-2887` 的暴击判定用 `PlayerStats.GetTotalCoolness()`，而 `GetTotalCoolness()`（`decompiled/PlayerStats.cs:92-105`）读的是**本进程的** `PrimaryPlayer`/`SecondaryPlayer`；本 mod 每机只有一名真实本地玩家且 `SecondaryPlayer == null` → 结果**就是持枪者自己**的 Coolness
| **D3** | **路线/分支按原版设计，放弃房间级站位投票** | `:1978`（用户拍板） | 原版双人分支没有投票：分支 = 多个独立实体电梯各绑固定目的地。**标准电梯出发条件 = 全体存活玩家物理站上平台**（`ElevatorDepartureController.OnElevatorTriggerEnter`），死亡玩家不阻塞，**无倒计时/无超时/无多数决**。分歧 = 僵局，靠沟通解决。已**删除** `EtgMultiplayerRoutes.cs`/`EtgMultiplayerVoting.cs` 及协议 `0x40-0x4...
| **D4** | **房间之间移动完全自由**，不做任何"组队穿门"机制 | `:1985`、`:1699` | 普通房间探索时每名玩家独立控制移动；主机的移动或双方距离**不能**触发跟随传送（`Gameplay.FollowHost=false`）。仅保留明确的全员关卡切换、已就位的 Boss 入场、救援等**有意设计的协调操作** | — |
- [ ] **N-7** 🔴 **全部可交互物件类型**：爆炸桶/稀有爆炸桶（~35 伤害，翻滚撞碎不爆）、水/油/毒桶（滚动留 goop；水可灭火炉、灭引信）、桌（翻桌短暂无敌 + 清弹，翻滚 3 次（石桌 2 次）破碎，连锁滑行，可推，触发 Table Tech）、棺材（Hollow，只沿长边翻，有概率喷毒锥）、杂项 clutter（挡一发子弹，接触即碎，极小概率出 Gun Fairy；Pot Shots 挑战下会射击）、石笋（吸多发，阻挡移...
- [ ] **N-8** 🔴 **陷阱**：吊灯（Keep，开关掉落爆炸，可伤敌）、锯片、尖刺、滚木、火焰陷阱、火焰管（Forge，射中→10s 火）、旋转火（Forge）、活板门、塌方（Mines，红色柱塞→落石并点燃油）、炮塔、矿车炮塔、**粉碎机**（对敌 35 伤害）、火环（Bullet Hell，清房后仍发射）
- [ ] **N-9** 🔴 **goop 类型与状态**：水（可通电、可结冰）、油（可燃）、Napalm（火 goop，自燃）、毒（施加中毒）、Phase Web（玩家速度 −50%）、Blobulon goop（惰性）、Green Napalm（绿火 4 DPS 120s，不伤玩家）、奶酪（encheesed）、Mimic 唾液（玩家速度 −66%）、酒（延迟自燃）、血（惰性）、Poopulon goop（快速消退）。**状态叠加**：火/燃烧（在可燃池中蔓延）、冰/冻结（池面湿滑，冻结后...
- [ ] **N-10** 🛡️ **门与锁——层间门禁已按 `D3` 实现，不要重做。** 现状：`EtgMultiplayerExits.cs` 用 Harmony prefix 拦截 `ElevatorDepartureController.DoDeparture`；会话中客户端**永远禁止出发**；主机只有在**全部存活且在线**玩家的观测位置（命中盒中心）都在平台 `spawnTransform` 半径 2.5 内时才放行；纯函数 `ExitGateSatisfied(platform, observed[], blocking[], radius)` 可单测，**零阻塞玩家时 fail closed**；主机 `T...
  真缺口仅在：`DungeonDoorController` 的**房间级**锁（lock-a-doora、Cell 锁、Rat 门）未同步；以及**秘密房入口**的开启传播。注意原版"战斗房需两人同时贴门"是**原版 2P 语义**，`D3` 已裁定"房间之间移动完全自由、不做组队穿门"，所以**不要**把这条推广成 N 人同时贴门——4P 语义见 §3 的 `R-5`（**已裁定：维持现状**，`D4b`）
                + " cartTurret=" + (prefab.GetComponentInChildren<CartTurretController>(true) != null ? 1 : 0)
                + " conveyor=" + (prefab.GetComponentInChildren<ConveyorBelt>(true) != null ? 1 : 0)
                + " simpleTurret=" + (prefab.GetComponentInChildren<SimpleTurretController>(true) != null ? 1 : 0)
                + " spinning=" + (prefab.GetComponentInChildren<SpinningTrapController>(true) != null ? 1 : 0)

### 残片｜4. 需要你补充确认的开放问题

## 4. 需要你补充确认的开放问题

<!-- [恢复缺口 行约 712–715] 该行段未被任何一次读取/grep 覆盖 -->

- [ ] **N-11** 🛡️ **火炉 / 水互动**——水桶 goop 已确认是本地视觉，**火焰/导电交互不跨端一致是已记录的边界**（`:1193`）。是否提升为同步目标需裁定

<!-- [恢复缺口 行约 717–723] 该行段未被任何一次读取/grep 覆盖 -->

            Write-Output "VERIFIED participant history ($ReconnectMode): a different participant asking for a held seat is refused, not handed one"
- **目标**：所有 NPC 服务对**所有人**开放
- **具体**：
  - 店主、铁匠、`Tailor`、`Winchester`、`Sell Creep`、`Muncher` 等全部开放
  - **`Old Man` 恢复给物品**（原版合作模式拒绝）
  - **`Number 2`** 的"队友死亡加成"改为 **"全员存活时失效"**（语义：只剩你一个才是孤军）
- **配套：全局审查原版所有 `IsPrimaryPlayer` 分支**（目的是**去掉身份门禁**，不是照搬）：

<!-- [恢复缺口 行约 731–734] 该行段未被任何一次读取/grep 覆盖 -->

  | `Gun.cs:3228-3232, 4541, 4870` | Active Reload 分 `ActiveReloadActivated` 与 `...PlayerTwo`（**这是玩家选项**） | 按**玩家自己的设置**，不按 slot |
  | `GameUIRoot.cs:268, 1359` | `IsPrimaryPlayer ? 1 : 0` UI 索引 | 改按 **slot** |
  | `GatlingGullIntroDoer.cs:203` | Boss 入场按首位进入者 | 检查语义 |
  | `CameraController.cs:337` | 相机跟随判断 | 逐个检查 |
  | `CogOfBattleItem.cs:19, 35, 51` | 道具的 P1 判断 | 逐个检查 |
| Hero | 仅"杀过自己 Past"的角色（或 Paradox）可用；设 curse 为 9；已 ≥9 不可用 | 依赖元进度 |
| R4-G06 | 同名 definition、未知定义、损坏/重复/缺 chunk | 不错绑，半基线不暴露，恢复窗口有界 |
- **⚠️ 注意**：mod 已用**槽位**（`slot 0..3`）替代 `PlayerIDX`，所以 `IsPrimaryPlayer` 类问题**架构上已解决** —— 真正要处理的是"**按角色身份认人**"的写法
- [ ] **Q-1** 🔴 NPC 交互与对话同步（`NPCInteractable`、对话树、服务菜单）
- [ ] **Q-2** 🔴 **NPC 服务门禁**：原版"多数 NPC 对邪教徒有特殊贬低对话且需玩家 1 才能真正使用其服务"。被拒绝的包括多数 Breach NPC、多数店主、铁匠（Bullet 部件）、Tailor（Forge 心容器要求）、Ser Manuel。唯一例外是地牢里的 Winchester。**Old Man 在合作模式拒绝给物品或枪。** 4P 需逐条裁定
- [ ] **Q-3** 🔴 铁匠 Bullet 部件任务（Prime Primer / Arcane Gunpowder / Planar Lead / Obsidian Shell Casing）；**部件不可丢弃时若在邪教徒手上可能导致本局无法完成**
- [ ] **Q-4** 🔴 Tailor 电梯 / 捷径（材料跨局可给：Gungeon Proper 3 空响弹 + 3 钥匙 + 120 shells + 10 HC + Master Round I → Gunboots；Mines 3 护甲（机器人 6）+ 4 钥匙 + 180 + 15 HC + Master Round II → R2G2；Hollow 4 Junk + 5 钥匙 + 240 + 20 HC + Master Round III → Gungine；Forge 展示 6 个满心容器 + 6 钥匙 + 300 + 25 HC + Master Round IV → AKEY-47 + Boss Rush）。**合作裁定**：邪教徒不能用于满足 Forge 的 6 心容器要求（Tinker 会拒绝...
- [ ] **Q-5** 🔴 走捷径后**入口房出现 Resourceful Rat 商人**给 3 把免费枪（2 层→1 把 D；3 层→1 把 C；4 层→2 把 B；5 层→3 把 B）；**选择只在该层击败 Boss 后才刷新**
- [ ] **Q-6** 🔴 电梯房间**保存按钮**（层末保存并退出）——对 netcode 的保存/恢复语义关键
- [ ] **Q-7** 🔴 Challenge 模式下电梯房被木板封死、捷径禁用
- [ ] **Q-8** 🔴 猎杀任务（Frifle & Grey Mauser，含 3 只 Mimic → Mimic Tooth Necklace、5 次 High Dragun → Grey Mauser）、Lost Adventurer 制图、Witches、Winchester 射击场
- [ ] **Q-9** 🔴 **元进度 / 解锁 / 成就**：现状各进程各自存档，完全未同步。反编译中存在 `Achievement.cs`、`GameManager` 的解锁标志。哪些元进度需要全队一致（解锁、霸权币购买、捷径）需要产品决策
- [ ] **Q-10** 🔴 **Breach 中心**：Doug 每次进入 Breach 随机出现（**各端会看到不同 Breach**）；Halls of Knowledge **原版明确不能进入合作模式**
- [ ] **Q-11** 🔴 **Past（过去）**：用 Gun That Can Kill The Past 瞄准准星下的人决定进入谁的 Past。合作下"多数 Past 里邪教徒只带 Dart Gun；Bullet 的 Past 里他空手并在 Bullet 同时获得第二把 Wooden Blasphemy；Pilot 的 Past 里他驾驶紫色第二艘飞船"。**Cultist's Past 是一场在空荡 Barren Breach 的 PvP 决斗**（各 1 把 Magnum、3 心、2 空响弹、桌子掩体、所有出口封死；Magnum 会打空，投掷可被任一方捡起；**空...
- [ ] **Q-12** 🔴 **速度计时器只能由玩家 1 启动**（4P 需裁定"谁是主角"）
- **哈希**：build `190FDBE28F7CB17F91BE28B4189513FBA393BA983DB3B8E0C1E316CE5F1A4FA8`（本项未改码）

<!-- [恢复缺口 行约 756–758] 该行段未被任何一次读取/grep 覆盖 -->

- [ ] **T-2** 🔴 传送时**其他玩家正在交互神龛/NPC** 的竞态（原版 v1.0.4 专门修过）
- [ ] **T-3** 🔴 Lord of the Jammed 在传送后必须追上
- [ ] **T-4** 🔴 传送进房间时诅咒罐仍会影响玩家（Challenge 模式下才明显）
            DungeonPlaceableBehaviour cartTurret = RobotDave.GetMineCartTurretPrefab();
            if (cartTurret == null || cartTurret.gameObject == null)
                throw new InvalidDataException("R1 RobotDave mine cart turret provider is missing");
            ResourceBindings.Add("provider/turretcart\tturretcart\t" + cartTurret.name
- **目标**：散弹（Spread Ammo）拾取后，**给全部队友的所有武器 +20% 弹药**
**现状**：Turbo / Rainbow / Challenge / 游戏模式 / 捷径层 / 注入流程路径已在主机检查点与恢复中捕获（`HostCheckpointState.cs:271-294`、`HostContinuation.cs:247-248`、`RecoveryState.cs:72,286`），但**会话内模式变更与模式事件完全未复制**。
- **要做**：把"另一名玩家"推广为"**全部队友**"
**TODO**
  1. 拾取者走**既有拾取仲裁**（`0x52`/`0x53` 通道）
- [ ] **M-1** 🔴 **Turbo 模式**：玩家移速 ×1.4、翻滚速度 ×1.4、敌人弹速 ×1.3、敌人移速 ×1.5、敌人出生动画。**不影响**：翻滚距离、换弹速度、敌人攻速、宝箱引信、射速、物件/陷阱/桶移动。**原版合作规则：只作用于玩家 1，玩家 1 死了才轮到玩家 2**——4P 必须替换为合理规则（建议全体）。Past 中无效果
- [ ] **M-2** 🔴 **Rainbow 模式**：每层开局彩虹箱选 1 件；4 枪 + 4 物品，必含 ≥1 S 与 ≥1 A，分布约 12% S / 41% A / 23% B / 12% C / 12% D。商店/基座/Lost Adventurer/Gunsling King 奖励移除；Bowler 坐在非彩虹箱上；例外清单（Master Round、任务物品、Junk/Lies/Gold Junk/Ser Junkan、Rat 拳击掉落、Munchers/Witches、天然彩虹箱可全拿、捷径枪选择、Spice、Knight's Gun 挖掘、Demon Face 水、清房生成物）。**合作：Bowler 会...
- [ ] **M-3** 🔴 **Blessed 模式（Sorceress 祝福）**：持续一局；每造成 200 伤害 / 5 击杀 / 打空弹药 / 战斗中 20s 就换一把随机枪（每次 <3 伤害按 3 计 → 光束换得极快，约 67 tick）；起始枪也受影响；拾枪会重掷；其它枪不进库存；Boss 不掉霸权币；商店不卖枪；捷径封锁；Muncher 不能喂；用祝福杀 Dragun → Gunther；完成 → Gun Game + 奖杯
- [ ] **M-4** 🔴 **Challenge 模式**：每个战斗房 1–3 个随机修饰符，随深度增加；Hollow/Forge 的 Boss 房有固定修饰符（Something Wicked / Extremely Bad Chess / Night's Watch / Dragun Rage）；击败 Dragun 后可开双倍挑战（双倍修饰符、无解锁）。完整修饰符表含多个**合作专属交互与 bug**：**Gun Queue**（合作中玩家死亡会失去所有手持枪，复活后只剩起始枪）、**Unfriendly Fire**（合作中玩家在弹跳前就能互相...
- [ ] **M-5** 🔴 **Boss Rush**：捷径修好后进入，首次免费之后每次 3 霸权币；层内只有入口 + Boss 房 + 出口；**无 DPS 上限**；Boss 不掉霸权币；**若有 Lord of the Jammed 在场且杀掉 High Dragun，会在胜利画面被杀**（清关不暂停）；完成解锁 Bracket Key
- [x] **M-6** 🔴 **Layer 缩放校验**：确保四个客户端对同一敌人的血量/伤害缩放完全一致（见 W-4）
- **验收**：断言队友武器弹药 +20%；断言同时拾取不叠加
---
- **状态**：✅ 已完成（实现 + 四端实跑取证，含"不叠加"）
- **改动**：
  - `src/EtgMultiplayerWorldLoot.cs:852-894` —— `ApplySpreadAmmoToTeammate(state, winnerSlot)`：`kind==4 && uses==2`（SPREAD_AMMO）时，给本机玩家**每一把枪** `GainAmmo(FloorToInt(AdjustedMaxAmmo × SpreadAmmoOtherGunsPercent))` + `CurrentGun.ForceImmediateReload()`；百分比**取自 prefab 字段**（不硬编码），并计 `spreadAmmoTeammateApplies`/`spreadAmmoGunsRefilled`
  - `src/EtgMultiplayerPickups.cs:548-551` —— host 侧：`CommitHostPickup` 在**获胜者不是自己**（`slot != 0`）时施加加成
                + "\tcomponent=CartTurretController\tfrom=" + cart.name);
            return turret.gameObject;
        }
        // P5-23 第二批：`ConveyorBelt`（tier9 = `Conveyor_Horizontal`）。原生给源同样是
  2. **数值严格镜像原版**：当前枪 `CeilToInt(max × 0.5)`（原生自己走），**其它枪（含队友的全部枪）`FloorToInt(max × 0.2)`**——清单里"`ceil` 一致"只适用于当前枪那一行，队友行原版就是 floor（本项按源码纠正了清单措辞）
- **遗留**：① 待裁定 Curse 跨玩家上报的承载方式（升版到 65 还是复用逐位）；② Curse **来源完整表**（清单列约 40 项，含神龛/事件）**未做成查表**（依赖 P5-3）；③ `Cleanse`/丢弃诅咒物品的减 Curse 路径未验证；④ "某些房间布局无视 curse 强制 Jam" 未处理
<!-- [恢复缺口 行约 792–796] 该行段未被任何一次读取/grep 覆盖 -->

  > ⚠️ **注意与 `D1`/`D14` 的关系**：`D1` 已裁定**商店**走各机本地 RNG（刻意分歧），`D14` 倾向**每人独立随机**。所以"统一 RNG"**不是**全局目标——正确表述是：**对需要跨端一致的判定（Mimic、引信、Jammed、清房奖励档位）用主机权威；对刻意分歧的（商店货架、个人掉落）保持各机独立。** 这条边界必须显式写清，否则会误把 `D1` 推翻
- [ ] **X-5** 🔴 **属性重算事件**（C-4）作为独立同步原语，被神龛 / Curse / Coolness / Lord of the Jammed / 协同 共同依赖
- [ ] **X-6** 🔴 **协议空间规划**：已用 `0x01..0x8B`；空闲块 `0x0A`、`0x1B–0x1F`、`0x23–0x2F`、`0x36–0x3F`、`0x5C–0x5D`、`0x64–0x6F`、`0x7F`、`≥0x8C`。新增系统（Curse/Coolness/神龛/宝箱/同伴/Rat/模式）需要预留；注意 `0x14` 在注释中被双重占用（历史遗留）
- [ ] **X-7** 🔴 **验收范围**：全部证据是同机四进程 + 真实 UDP 回环 / 弱网代理；**无真实四机、无跨 NAT、无跨账号 Steam**。不要把受控四开通过当作四人连续通关验收
  > 📌 `docs/adversarial-review-2026-09-11.md:230-231` 已裁定：**不得**把"更慢场景自动判宽门槛"当作正常档发布通过（14ms 豁免会连普通 60FPS 的 16.7ms 帧一起放过）；`frameP50>14` 豁免 `rxP99` **不可接受为正常档发布通过**。该文件 §7 的五条高优先级行动仍在等你确认——本清单不重复它们

- [x] **P4-8 `D27` 矿车四人共乘、一人驾驶**
            Write-Output ("VERIFIED reconnect ($ReconnectMode): the corrected client reloads its gun, passives and actives and its byte-exact recovery encoding matches the pre-interruption snapshot")
- **目标**：容量 2 → **4**，**驾驶权规则不变**（只有一人能转向）
- **原版规则**：`Objects` 页 "two players can occupy the same minecart, but only one player will be able to steer it"
- **要实现**：乘员上限改 4；驾驶权判定保持"只有一人"（建议：**第一个上车者**驾驶，其下车后交给车上最早者）
- **⚠️ 前置决定需用户确认**：现 `EtgMultiplayerActiveEffects.cs:2770-2786` 明确注明"**矿车分支不做**"（`明示替代：过场不重放、矿车分支不做`）
  - **若不做** → 本项**仅作规则存档**，在清单标记"按 `D27` 裁定为不做，需用户确认"
  - **若要做** → 需新增矿车状态同步（乘员列表 + 驾驶者）
- **验收**：四人同乘一车，断言只有一人能驾驶
        Write-Output 'VERIFIED reconnect: pending drop and grant replay cannot duplicate equipment; old statistics remain and new native damage is accepted once'
- **状态**：🟢 **已裁定 —— 选 B（做）**。依据：`D27` 本身已给出目标（容量 2→4、驾驶权唯一），
  用户在 2026-09-20 明确授权"待裁定项由执行者依既有需求与裁定自行判断" ⇒ 按 `D27` 落地。
  **实施顺序（下一轮开工，逐条回填）**：
  1. **规则层**：`MineCartController` 的乘员记账（`m_rider` / `m_secondaryRider`，`decompiled/MineCartController.cs:59`）
     扩展为"乘员集合 + 驾驶者"，容量 2→4；驾驶权 = **第一个上车者**，其下车后交给**车上最早者**（唯一驾驶者不变）；
  2. **同步层**：新增矿车契约（乘员 slot 列表 + 驾驶者 slot，**host 权威**，随 `MsgEnvironment*` 一族发布/重放），
     客户端只做表现（不本地判定上下车/转向）；
  3. **夹具层**：新建矿车场景（现无）——四人依次上车、断言容量=4、断言"只有一人能驾驶"（另三人的转向输入无效）、
     驾驶者下车后驾驶权按规则转移；
  4. **回归**：`P5-22`（可交互物件）与 `P4-3` 的既有断言不得回归；每跑按 R1/R3 规则出截图与 `STUTTER` 行。
- **现场复核（A 级源码，行号已现场核对）**：
  1. **原生容量就是 2，且"唯一驾驶者"原版本就成立**：`decompiled/MineCartController.cs:59` 只有 `protected GameActor m_rider`，另有 `m_secondaryRider`（`:608` 的比较是唯一引用点）；`:366` 只有 `m_rider` 会走 `HandlePlayerRiderInput(...)` ⇒ **"只有一人能转向"无需改动**
  2. **mod 侧完全没有矿车契约**：`src/EtgMultiplayerActiveEffects.cs:703-712` 的注释写明"*the mod carries no cart contract, so the cart a client rides is occupied only in that rider's own world while every other world's copy of the same cart is empty*" ⇒ **车厢占用状态目前不同步**，四人共乘需要新增契约（乘员列表 + 驾驶者），而不是改个容量常量
  3. 因此本项 = **新增状态同步（协议面）+ 改原生乘员记账（私有字段）**，属跨批次设计决定（与 R14 收口并行）
- **两个可选读法（需用户选定后执行）**：
  - **A. 不做（仅规则存档）**：按现状维持"无矿车契约"，在本清单标注"按 `D27` 裁定为不做"。——**改动 0，风险 0**
  - **B. 做**：新增矿车状态同步（乘员 slot 列表 + 驾驶者 slot，host 权威），并把原生 `m_secondaryRider` 之后的第 3/4 名乘员挂到 `attachTransform` 上；需要新协议消息 + 四端验证（目前**没有任何**矿车场景/夹具）
- **证据**：`decompiled/MineCartController.cs:59,99,366,599-608`、`src/EtgMultiplayerActiveEffects.cs:703-712`；**2026-09-20 实测（F.122）**：`tests/FourPlayerMineCartScenario.cs` + `tests/run_four_player.ps1 -Scenario cart`，9 次四开跑，核心契约逐条有读数（容量 4：`riders=2/3/4 driver=0`；只有驾驶者推进：驾驶者 `peak=1.707216 delta=0.125 injectFrames=6` 而三名乘员 2s 满舵 `peak=0 delta=0 injectFrames=0`；镜像 `CART-MIRROR delta=0`；驾驶权顺延 `car...
- **哈希**：build `6A1876EE22E638DC43EE56347822E4A21455A4077895053FB51DD882AE015AB0`（本项未改码）
- **遗留**：① 乘员端 `PlayerController.currentMineCart` 非空（**原生路径**写入，产品 `EnterLocalCartPin` 不写该字段）⇒ 已派子代理先加 `CART-NATIVE` 诊断定位，再二选一（修产品 / 以证据转成"预期事实"断言，**不得弱断言绕过**）；② 日志措辞不实：车被推到 >~2 格/秒时 host 按"离车"清驾驶者，但实测 `maxDriverDistance ≤ 3.14 < 4` 且 `roomMismatchFrames=0` ⇒ 已要求改成如实说明触发源（不改行为）；...
---

### 残片｜2. `P5-25②` 玩家 6 种 meter（燃烧/中毒/诅咒/潜行/石化/愤怒）

## 2. `P5-25②` 玩家 6 种 meter（燃烧/中毒/诅咒/潜行/石化/愤怒）

- **风险提示**：石化若将来要给主机参与判定（例如被石化者能否被抓/能否判定死亡），则**不再是表现级**，需回到机制层重评。

<!-- [恢复缺口 行约 2660] 该行段未被任何一次读取/grep 覆盖 -->

- **目标**：让"别的玩家身上着火/中毒/顶着诅咒光环/石化/愤怒"在**自己的屏幕**上可见（表现层）；机制判定**保持现状**（落血走每槽位生命上报、Curse 走属性复制、潜行/石化/愤怒是使用者自身状态）。
- **取样**：`build/four-player/r1-20260920-030712-299`（四端 `infra=PASS product=PASS`），统计"本端正在驱动的 frozen 体数量"与 `PROFILE` 窗口里 `ghosts` 相位耗时。
- **frozen 体驱动数量（各端出现次数 / 计数）**：

<!-- [恢复缺口 行约 2664] 该行段未被任何一次读取/grep 覆盖 -->

 若将来 frozen 体数量级上升到数十个，再按本节口径复测（同一 `driving N frozen enemies` 计数 + `ghosts` 相位）。

<!-- [恢复缺口 行约 2666–2669] 该行段未被任何一次读取/grep 覆盖 -->

  frozen/死亡表现**不是成本大头**，网络与战斗才是。
- **结论**：`V-6②` 的"未统计"已补齐 ⇒ **无需**为 frozen 体做视口裁剪（与该节既有结论"V-6 无需改动代码"一致）；
  若将来 frozen 体数量级上升到数十个，再按本节口径复测（同一 `driving N frozen enemies` 计数 + `ghosts` 相位）。

<!-- [恢复缺口 行约 2673] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 2675–2677] 该行段未被任何一次读取/grep 覆盖 -->

 建议单列（属重连恢复的背包权威快照）。**本项未查**，留给后续批次。
  若将来 frozen 体数量级上升到数十个，再按本节口径复测（同一 `driving N frozen enemies` 计数 + `ghosts` 相位）。
### F.28 `P2-9` 的"`DropAll` 生效"证据：**代码已就位、可观测性缺口已定位（一行日志即可补齐）**

- **本次实跑**：`reconnect` 场景四端跑批 `build/four-player/20260920-031756-340`
  - C 端断言 **20/21 通过**，唯一失败 = `FAIL native inventory matches the saved equipment and resources

<!-- [恢复缺口 行约 2684] 该行段未被任何一次读取/grep 覆盖 -->

- **R10.3 故障注入（协议 42，四个真实 UDP 计划，候选 `r8-698ccde6fd67-9740fb.json`）**：为把"晚到"与"从未到达"
  分开，故障引擎新增**单类型保序延迟**动作（`action:"delay"` + `delayMs`），并放宽计划校验。实测（每端每次击杀的
  计数器增量，三端一致）：**丢包**（丢 0x1A）→ `dApplied=0 dMiss=1`、退化为 legacy 顺序且方向盲、身体仍按 clip 自己
  长度退役，`product=PASS`；**等待**（终态晚 400ms，描述子先到）→ `dApplied=1 dMiss=0 dDropped=0`、clip 与权威逐轮

<!-- [恢复缺口 行约 2689–2695] 该行段未被任何一次读取/grep 覆盖 -->

### F.29 <标题缺失：恢复缺口> <!-- 原标题截断，未恢复；原截断文本：`P2-9` 取证进展：可观测行**已落地并部署**，但现有两种 reconnec… -->

<!-- [恢复缺口 行约 2697–2701] 该行段未被任何一次读取/grep 覆盖 -->

  建议单列（属重连恢复的背包权威快照）。**本项未查**，留给后续批次。

<!-- [恢复缺口 行约 2703] 该行段未被任何一次读取/grep 覆盖 -->


- **已落地（本轮，构建通过）**：`src/EtgMultiplayerReconnect.cs:523-528` 在 `DropAll()` 之后打一行
  `Log.LogInfo("reliable streams dropped on reconnect: dropped=N " + blankStreams.Describe())`

<!-- [恢复缺口 行约 2707–2709] 该行段未被任何一次读取/grep 覆盖 -->

   若要数值化，需在**战斗密集**场景里采样（例如同一房间持续战斗到清场的长用例）；
 - **换层标记（`floor a->b`）本轮未被触发**：`exploration`/`boss`/`deaths` 都不换层，

<!-- [恢复缺口 行约 2712–2719] 该行段未被任何一次读取/grep 覆盖 -->

 属**该场景在当前机器上的边界失败**，建议单列到 R14 性能合同。

<!-- [恢复缺口 行约 2721] 该行段未被任何一次读取/grep 覆盖 -->

#### F.29 追加（收口）：`P2-9` 以**离线契约 R2-T05** 取证通过

<!-- [恢复缺口 行约 2723–2727] 该行段未被任何一次读取/grep 覆盖 -->

 复验判据不变：20% 跑批四端 `meta-gone-*.ok` 齐 + 5% 跑批仍 `FOUR-PLAYER-PASS`。

<!-- [恢复缺口 行约 2729] 该行段未被任何一次读取/grep 覆盖 -->

 `Log.LogInfo("reliable streams dropped on reconnect: dropped=N " + blankStreams.Describe())`

<!-- [恢复缺口 行约 2731–2737] 该行段未被任何一次读取/grep 覆盖 -->

 `buildPeak=0 skipped=1 before=0` 且各自 `PASS an erased body grows no corpse on this end, exactly as on the
 1. `src/EtgMultiplayerProfiler.cs:80-116` —— 新增**事件环**（`FrameEventCapacity=2048`，`FrameEventDebounceFrames=60`）

<!-- [恢复缺口 行约 2740–2743] 该行段未被任何一次读取/grep 覆盖 -->

 1. 新增 `MetaClaimResend`（`claimId/at/nextAttemptAt/attempts/starved`）与 `metaClaimResends` 字典（`:208-227`）；

<!-- [恢复缺口 行约 2745–2748] 该行段未被任何一次读取/grep 覆盖 -->

### F.30 `V-1③` 清场/换层**对齐标记**：能力已交付并实跑验证（附读数表）
 **判据**：重启后 `carriedConsumables.Currency == 25`（购买后余额）；若为 37 即为 `V-5` 缺陷（纯本地扣款未落盘）。

<!-- [恢复缺口 行约 2751–2754] 该行段未被任何一次读取/grep 覆盖 -->

- **由此关闭 `P2-9`**：代码（命名空间分区 + `DropAll`）有离线契约证明，运行时另有一行可观测日志备用。

<!-- [恢复缺口 行约 2756] 该行段未被任何一次读取/grep 覆盖 -->

  **敌人死亡档案 / goop 单元 / 原生适配器**，**没有**任何"玩家状态 meter"的上线通道 ⇒ 与台账 §1560 的记载一致。
- **实现（3 处，均在既有文件内）**：
  1. `src/EtgMultiplayerProfiler.cs:80-116` —— 新增**事件环**（`FrameEventCapacity=2048`，`FrameEventDebounceFrames=60`）

<!-- [恢复缺口 行约 2760] 该行段未被任何一次读取/grep 覆盖 -->

  - **换层标记（`floor a->b`）本轮未被触发**：`exploration`/`boss`/`deaths` 都不换层，
    钩子已在 `BeginBlankFloorNamespace` 就位（该函数既有的 `Blank namespace for floor N opened` 日志在
    2026-09-13/14 的跑批里出现过 ⇒ 换层路径确实会被触发，只是**本轮所选场景没走到**）。
- **附带发现（与本项无关，但与发布门禁有关）**：`stutter` 场景**两次都失败在性能门禁**：
  - 打开采样：`FAIL release gate: plugin p95 9.5ms > 9ms`（A 端，25/27）；
  - **关闭采样**：`FAIL release gate: plugin p95 9.25ms > 8.5ms`（同一场景，A 端）。
  CORPSE-OUTAGE A after=0/0                 ← A 按流程把它 ForceDestroy（断流窗口内）
  CORPSE-FLOOR  A pick=0 at=0.0,0.0 registry=1   ← 轮到换层探针时已无**存活**尸体可挑
  CORPSE-FLOOR  A after: … registry=1 dangling=1  ← 只剩已销毁条目（原生行为，注释已说明不断言）

<!-- [恢复缺口 行约 2770–2775] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 2777–2790] 该行段未被任何一次读取/grep 覆盖 -->

  属**该场景在当前机器上的边界失败**，建议单列到 R14 性能合同。
### F.31 `V-4②` 修复（前半）：元货币 claim **可重发**——已实现、已在 20% 丢包下证明生效

- **改动**（`src/EtgMultiplayerCurrency.cs`）：
  1. 新增 `MetaClaimResend`（`claimId/at/nextAttemptAt/attempts/starved`）与 `metaClaimResends` 字典（`:208-227`）；

<!-- [恢复缺口 行约 2796–2803] 该行段未被任何一次读取/grep 覆盖 -->

 留作 `V-5①c`；它不影响 `departed` 结论。

<!-- [恢复缺口 行约 2805–2808] 该行段未被任何一次读取/grep 覆盖 -->

### F.32 `V-4②` 修复（后半）：主机 remove **有界重发**——两条兜底路径均已实跑触发，缺陷关闭

<!-- [恢复缺口 行约 2810–2811] 该行段未被任何一次读取/grep 覆盖 -->

 ——权威端确实走了冻死这条路（`IsDeathFrozen=1`）。
- **但"冻死是否抑制分裂/爆炸"这一条量不到**：全库（第一次扫描 257 条）只有一个预制体带

<!-- [恢复缺口 行约 2814] 该行段未被任何一次读取/grep 覆盖 -->

  复验判据不变：20% 跑批四端 `meta-gone-*.ok` 齐 + 5% 跑批仍 `FOUR-PLAYER-PASS`。

<!-- [恢复缺口 行约 2816] 该行段未被任何一次读取/grep 覆盖 -->

  `corpseGate[built=15 skipped=0 noBody=0 noRenderer=0]`）；`Authoritative`（可踢/可吃的权威尸体）明确未实现。
- **改动**（`src/EtgMultiplayerCurrency.cs`）：
  1. 三处 remove 广播**统一到一个出口** `HostAnnounceCoinRemoval(coinId)`（`:208-236` 一带）：
  **§11.42 `CorpseNone` 接通并四端通过；上一轮的定位被实测证伪并更正（证据 §11.42）**：运行
  `r1-20260916-144531-631`（候选 `build/candidates/r8-974d6ef5ef90-4c755f.json`，产品 `974D6EF5EF90…`，协议 44，

<!-- [恢复缺口 行约 2822] 该行段未被任何一次读取/grep 覆盖 -->

  `burning[flat=1/0/0/0.7 …] burned=1 cleared=1 burnFrames=344 published=688/0`（它自己那份发布通道零丢帧），
  三个接收端 `burnFrames=333/331/326 ownTintedFrames=0 waitingFrames=333/331/326`——**燃烧从头到尾没有到达过任何

<!-- [恢复缺口 行约 2825–2830] 该行段未被任何一次读取/grep 覆盖 -->

  `buildPeak=0 skipped=1 before=0` 且各自 `PASS an erased body grows no corpse on this end, exactly as on the
  authority`（描述子缺失时走的是 `corpseWanted=true` 的旧兜底、不会 skip，所以 skip 每端 +1 即 `CorpseNone` 真的到达
  并生效）。同一次运行里正向类仍成立：主机 `nativeCorpses 14->15`，三客户端 `policies[visual=15 none=0]
  replaysDelta=1 appliedDelta=1 clonePeak=1`。`infra=INVALID` 仍只停在既有的 `203-reset-clean`（`RESET-INVALID
  正常链路（5%）两次 `FOUR-PLAYER-PASS`，无回归。
### F.33 `V-5①` 购买→断线→重连夹具：**扣款步骤已接入并实跑**，余额断言被**无关前置失败**遮挡（未取到判定）

- **改动**：`tests/FourPlayerReconnectScenario.cs` 在 C 端 kill 之前、快照之前插入"购买式"扣款
  （`RECONNECT-PURCHASE price=12 balance=25`，即把 37 扣到 25），随后既有落盘与 kill 流程不变。
 外观与弹道一致，但在这端不改任何状态。方向与"这一具补射了/放了护盾"由 `MsgCorpseBlastFx`

<!-- [恢复缺口 行约 2841–2846] 该行段未被任何一次读取/grep 覆盖 -->

### F.34 `V-5①` 购买→断线→重连：**判定已取到 —— 纯本地扣款会落盘，风险不成立**

<!-- [恢复缺口 行约 2848–2852] 该行段未被任何一次读取/grep 覆盖 -->

  **判据**：重启后 `carriedConsumables.Currency == 25`（购买后余额）；若为 37 即为 `V-5` 缺陷（纯本地扣款未落盘）。

<!-- [恢复缺口 行约 2854] 该行段未被任何一次读取/grep 覆盖 -->


- **夹具改动**（`tests/FourPlayerReconnectScenario.cs`）：
  1. kill 前、快照前插入"购买式"扣款（`RECONNECT-PURCHASE price=12 balance=25`）；
  2. `CaptureReconnectSlotStats()` 的快照文件追加**钱包两列**（currency/keys，读方按索引且有 `parts.Length<5` 守卫 ⇒ 追加安全）；
  3. `LoadReconnectStatsBefore()` 读回这两列；
  4. `RunRejoinedMenuEntry()`（重启后的那个进程）新增断言，**绕开**被 `if (!failed)` 守卫遮挡的 outage 分支：
     `a pure local purchase survives the interruption (wallet back at the post-purchase balance: expected … got …)`。

<!-- [恢复缺口 行约 2862–2863] 该行段未被任何一次读取/grep 覆盖 -->

 1. kill 前、快照前插入"购买式"扣款（`RECONNECT-PURCHASE price=12 balance=25`）；
### F.35 `P5-20/V-2` 收口：**主张由源码取证，夹具路线在本设施不可达**（附替代判据）

<!-- [恢复缺口 行约 2866–2870] 该行段未被任何一次读取/grep 覆盖 -->

- **遗留（仍在，但不再遮挡本项）**：`V-5①b` 的两条无关前置（缺席语义 `departed=False`、`corpse before=0`）会让 `outage*` 路径的 `RunAfterReconnect()` 整体跳过，影响其它断言的可见性。

<!-- [恢复缺口 行约 2872] 该行段未被任何一次读取/grep 覆盖 -->


- **主张本体（A 级，已在本节记录）**：秘密房/楼层布局由**生成期**决定、随种子一致（布局节点驱动、盖房器无 `Random`）
  ⇒ 不需要运行时同步。

<!-- [恢复缺口 行约 2876–2877] 该行段未被任何一次读取/grep 覆盖 -->

  相关的现成线索：普通跑批日志里已有 `room=<PrototypeRoomName>` 行（本批 `exploration` 跑批可查），可直接作为指纹原料。

<!-- [恢复缺口 行约 2879] 该行段未被任何一次读取/grep 覆盖 -->


- **为什么不能像 V-2 那样"证明不可达"**：该房间是**层生成器的真实产物**（每层 10%，1 宝箱 + 0~2 拾取物，锁在 `lock-a-doora` 后），
  既有的 `exploration`/`dungeon` 跑批**碰不到它**（10% 且需要钥匙门），所以要有夹具**主动造出**这个房间。

<!-- [恢复缺口 行约 2883–2884] 该行段未被任何一次读取/grep 覆盖 -->

  相关的现成线索：普通跑批日志里已有 `room=<PrototypeRoomName>` 行（本批 `exploration` 跑批可查），可直接作为指纹原料。
### F.36 `P5-21②` 迷你奖励房四端实测：可行但需**新建房间夹具**（本轮未开工，给出落地方案）

  2. **最小改动版**：只做 1 里的第一条（四端看到同一间房与同一内容），把门锁语义交给 `P5-21①` 的裁定结果。
- **判据（可执行）**：跑批日志里出现四端同一 `room=<迷你奖励房房名>` 与同一内容判定行；
  若将来裁定"任一人解锁即全队开启"，则追加断言"B/C/D 的门在同一帧变为已解锁"。
- **依赖与顺序**：`P5-21①`（门锁语义裁定）决定第 1 条要不要做；**在此之前**先做第 2 条即可闭环本项。
- **备注**：`P5-21` 主体（房间 10% 生成、内容随种子、宝箱开启走主机权威、Scarf 传送）**均已收口**，本项只欠这一条实测。
### F.37 `V-5①b` 根因：`departed` 断言在**离线段**上结构性不可满足（不是产品缺陷）

- **断言本体**：`tests/FourPlayerReconnectScenario.cs:316-318`

<!-- [恢复缺口 行约 2898–2900] 该行段未被任何一次读取/grep 覆盖 -->

- **备注**：`P5-21` 主体（房间 10% 生成、内容随种子、宝箱开启走主机权威、Scarf 传送）**均已收口**，本项只欠这一条实测。

<!-- [恢复缺口 行约 2902] 该行段未被任何一次读取/grep 覆盖 -->


- **断言本体**：`tests/FourPlayerReconnectScenario.cs:316-318`
  `Check(departed == offline, "the retained record is flagged departed=… " + stage + …)`，

<!-- [恢复缺口 行约 2906–2942] 该行段未被任何一次读取/grep 覆盖 -->

    需要改为"用原生投放/`LootEngine.SpawnItem` 在锚点生成"或找到可实例化的放置形态；
### F.38 `V-5①c` 根因：两条尸体探针**共用开局那一具尸体**，先跑的 `outage` 探针把它销毁了

<!-- [恢复缺口 行约 2945–2949] 该行段未被任何一次读取/grep 覆盖 -->

  留作 `V-5①c`；它不影响 `departed` 结论。

<!-- [恢复缺口 行约 2951] 该行段未被任何一次读取/grep 覆盖 -->


- **实测**（`build/four-player/20260920-040930-175`，`-ReconnectMode outage-next-floor`）：
  ```

<!-- [恢复缺口 行约 2955–2966] 该行段未被任何一次读取/grep 覆盖 -->

  所以这一格只验证到"冻死路径本身在四端一致"，抑制关系记成**未测**，不写成通过。
- 另记一条夹具事实：`EnemyDatabase.Instance.Entries` 在用例后段只剩 8 条（进层后被裁剪），
  所以同一个扫描在不同时刻会给出不同的 `scanned`——两次读数都记进了归档。


<!-- [恢复缺口 行约 2971–2992] 该行段未被任何一次读取/grep 覆盖 -->

 （房间已由 `flow.json` 的 `T09.EAST → T10.WEST` 连边，出口处由原生装配生成门），
 断言"该门在四端存在且状态一致"，锁门语义再按 `P5-21①` 的裁定加。

<!-- [恢复缺口 行约 2995] 该行段未被任何一次读取/grep 覆盖 -->

#### F.38 附：`V-5①d` 的 2 字节漂移**已定位到字段**（偏移 26 = `blanks`，偏移 84 = 枪械块内的 clip 字段）

<!-- [恢复缺口 行约 2997–3003] 该行段未被任何一次读取/grep 覆盖 -->

   一个接收端**，四端 `product=FAIL`。

实现（协议 46，产品 `DFA0A528AB7DB11906579B054A456A919F63A748DCCD717F8618B20C39DBF11E`）：

<!-- [恢复缺口 行约 3009–3013] 该行段未被任何一次读取/grep 覆盖 -->

 可作后续门相关断言的基线。

<!-- [恢复缺口 行约 3015–3047] 该行段未被任何一次读取/grep 覆盖 -->

### F.39 `V-5①e` 关闭：`same-floor` 残留 1 字节 = 某把枪的 **`clip`（弹匣余弹）9→10**

<!-- [恢复缺口 行约 3049–3058] 该行段未被任何一次读取/grep 覆盖 -->

 `P5-19` 的 profile 可能只覆盖"N 单位内的解析"，越门是否走同一路径需现场核对。

<!-- [恢复缺口 行约 3060–3064] 该行段未被任何一次读取/grep 覆盖 -->

### F.40 **产品缺陷确认**：`same-floor` 下"纯本地扣款"**不落盘**（`V-5` 由"已查证无需改动"改判为**需修**）

<!-- [恢复缺口 行约 3066–3070] 该行段未被任何一次读取/grep 覆盖 -->

- **判据**：`-Scenario reconnect`（`same-floor`）该断言转绿且消息里写明被排除/归一化的字段与原因。

<!-- [恢复缺口 行约 3072] 该行段未被任何一次读取/grep 覆盖 -->


- **夹具证据**：`build/four-player/20260920-043142-406`（`-Scenario reconnect -ReconnectMode same-floor`）
  ```

<!-- [恢复缺口 行约 3076] 该行段未被任何一次读取/grep 覆盖 -->

   混用 token 被拒、RoomSet 仍校验 TYPO。

<!-- [恢复缺口 行约 3078–3080] 该行段未被任何一次读取/grep 覆盖 -->

 ```

<!-- [恢复缺口 行约 3082–3086] 该行段未被任何一次读取/grep 覆盖 -->

### F.41 `V-5①g` **产品修复完成并四模式验证**：本地钱包一变就补写恢复日志

<!-- [恢复缺口 行约 3088–3092] 该行段未被任何一次读取/grep 覆盖 -->

  且 `next-floor`/`outage*` 三种模式**仍全绿**（不回归）。

<!-- [恢复缺口 行约 3094] 该行段未被任何一次读取/grep 覆盖 -->


- **修复**（`src/EtgMultiplayerCurrency.cs`）：在周期块新增
  "本地钱包值 ≠ 上次落盘值 ⇒ 调 `PersistClientRecovery()`"的挂钩

<!-- [恢复缺口 行约 3098–3102] 该行段未被任何一次读取/grep 覆盖 -->

  本节状态由"已查证无需改动"最终改为 **✅ 已修复**。
### F.42 `P5-21②a` 前置查明：R1 房间是 **JSON 授权**，但 `placeables` 词表**缺宝箱/拾取物/ |

- **房间授权形态**（A 级，读 `build/four-player/r1-*/inputs/test-dungeon/*.room.json`）：
  顶层键 `schemaVersion · id · width · height · category · combat · camera · walls · exits · anchors ·

<!-- [恢复缺口 行约 3108–3109] 该行段未被任何一次读取/grep 覆盖 -->

  本节状态由"已查证无需改动"最终改为 **✅ 已修复**。

<!-- [恢复缺口 行约 3111] 该行段未被任何一次读取/grep 覆盖 -->


  1. `tests/TestDungeonSchema.cs` 增加 `placeables` 的 `kind: chest | pickup | door`（`door` 带 `locked` 与钥匙需求）；
  2. R1 房间物化器按 `anchor` 落位（现有 `table/minor` 已有该机制，照抄即可）；
  3. 再写 `T10.room.json`（迷你奖励房：锁门 + 1 宝箱 + 0~2 拾取物）与用例 `T10-01`；
  4. 最后才是 `P5-21②b` 的四端一致性断言。
- **备选（更省，但覆盖面略窄）**：把该房间做成**现成原语能表达的形状**——用 `enemies` 清场后的原生宝箱房……
  **不可行**（宝箱仍需被放置）。⇒ 只能走扩 schema 这条路。
- **判据**：`T10-01` 跑批里四端同一 `room=<迷你奖励房房名>`、同一宝箱内容判定、同一拾取物集合；
  锁门语义按 `P5-21①` 的裁定另加断言。

<!-- [恢复缺口 行约 3123] 该行段未被任何一次读取/grep 覆盖 -->


- **词表白名单（一处）**：`tests/TestDungeonSchema.cs:90`
  `(item.kind != "table" && item.kind != "minor")` → 扩为 `chest | pickup | door`（并校验 `anchor` 存在、id 唯一——这两条现有逻辑照旧）。

<!-- [恢复缺口 行约 3127–3129] 该行段未被任何一次读取/grep 覆盖 -->

 | `door`(+`locked`) | 待定：需先确认能确定性拿到 `DungeonDoorController` 的 prefab（优先从 `stampData`/`Dungeon` 自带门 prefab 里扫） | **锁门语义的断言口径仍取决于 `P5-21①` 的裁定** |
- **验收**：`T10-01` 跑批加载新房间成功（`authoring-validation.tsv` / `room-validation.tsv` 里出现该房间的指纹），
 四端同房名/同内容/同拾取物；`door` 的断言按裁定另加。

<!-- [恢复缺口 行约 3133] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 3135] 该行段未被任何一次读取/grep 覆盖 -->

            ResetEnemyStatusState();
            // P5-26：Jammed 的镜像表/判定上下文/重发环也是楼层级（`nextEnemyId` 在同一处归零）。
  | `pickup` | `PickupObjectDatabase.GetById(<json 里的 id>)`（镜像 `EnemyObject(guid, …)` 的用法） | 房间 JSON 里给出 pickup id，夹具按 id 取 prefab |
#### F.42 再追加（**交付耦合**）：`②a-0` 必须与最小 `T10-01` 用例**一起交付**，否则无法验证

<!-- [恢复缺口 行约 3143–3144] 该行段未被任何一次读取/grep 覆盖 -->

- **需用户裁定/含新内容**：`P5-12`（同伴 16 种：路线①host 权威 vs ②各端本地重建，属**架构裁定**）、

<!-- [恢复缺口 行约 3146–3158] 该行段未被任何一次读取/grep 覆盖 -->

分裂行 `children=2 replicas=2 localBodies=0 duplicateFrames=0`、`product=PASS checks=34 failures=0`、
`FOUR-PLAYER-PASS`。乱序容错的结构事实：实体按 id 寻址（子代不依赖父代的到达顺序）、终态描述子有
`pendingDeathDescriptors` 等待表（`DeathDescriptorTtl` + 容量上界，超时才丢并计 `deathDescriptorsDropped`）、
同一 token 的第二次表现被 `retiringVisuals.Begin` 拒绝（重复投递幂等）。


<!-- [恢复缺口 行约 3164–3174] 该行段未被任何一次读取/grep 覆盖 -->

 打印出来后再写进夹具；③ 让夹具支持"从原生存档/关卡数据里取已知神龛房间的 placedObject"。
  必须同时改，否则 `T10.room.json` 会在 `Validate` 阶段就抛 `InvalidDataException`。

<!-- [恢复缺口 行约 3177] 该行段未被任何一次读取/grep 覆盖 -->


- **交付物（A 级改动清单）**：
  1. `tests/TestDungeonSchema.cs`：`Placeable` 增 `item`/`locked`；白名单加 `chest|pickup|door`；

<!-- [恢复缺口 行约 3181–3182] 该行段未被任何一次读取/grep 覆盖 -->

  必须同时改，否则 `T10.room.json` 会在 `Validate` 阶段就抛 `InvalidDataException`。
### F.43 `P5-21②a-0` + 最小 `②a` **已交付并实跑通过**（T10 迷你奖励房，宝箱版）
<!-- [恢复缺口 行约 3188–3197] 该行段未被任何一次读取/grep 覆盖 -->

 1. `-CaseSet all` ⇒ `NOT_IMPLEMENTED full contract: T01-01`

<!-- [恢复缺口 行约 3199] 该行段未被任何一次读取/grep 覆盖 -->

     需要改为"用原生投放/`LootEngine.SpawnItem` 在锚点生成"或找到可实例化的放置形态；
  ② **`door`(+`locked`)**：prefab 来源未定，且**锁门语义断言取决于 `P5-21①` 的裁定**。
- **`②b` 的剩余范围**：宝箱**开启后的内容判定四端一致**（`D34` 均值 + `D5` 个人份额）、Scarf 越门、锁门语义。
### F.44 `P5-21②c` **已交付并实跑通过**（T10 拾取物：延迟物化 + 原生投放）
  ——下一阶段以**本端自己的副本**到达（`EtgmEnemy_<id>`），没有本地自造，接收端也没跑终死演出。
- **根因（实测）**：`DungeonPlaceable` 的 `variantTiers[].nonDatabasePlaceable` 通道**只认
  `DungeonPlaceableBehaviour`**——宝箱（`Chest : DungeonPlaceableBehaviour`）能落地，
**判据（`CheckProduct`，逐端）**：接收端两支演出 `shows` 有增量、账本 `disposed` 有增量且 `active==0`；

<!-- [恢复缺口 行约 3208] 该行段未被任何一次读取/grep 覆盖 -->

- **`②b` 的剩余范围**：宝箱**开启后的内容判定四端一致**（`D34` 均值 + `D5` 个人份额）、Scarf 越门、锁门语义。

<!-- [恢复缺口 行约 3210] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 3214–3223] 该行段未被任何一次读取/grep 覆盖 -->

- **副产品**：`chestTier=UNSPECIFIED`（C 档宝箱的类型枚举值），可作为后续"箱内内容"断言的基线。
- **仍未落地**：`②d` 门（prefab 来源未定 + 锁门语义待 `P5-21①` 裁定）。

<!-- [恢复缺口 行约 3226] 该行段未被任何一次读取/grep 覆盖 -->


- **已查清的链路**（`decompiled/`）：
  1. `DungeonData.doors`（`Dungeonator/DungeonData.cs:38`）是**已实例化**门的注册表

<!-- [恢复缺口 行约 3230–3231] 该行段未被任何一次读取/grep 覆盖 -->

- **仍未落地**：`②d` 门（prefab 来源未定 + 锁门语义待 `P5-21①` 裁定）。
### F.45 `P5-21②d`（T10 锁门）**调研结论：门没有可独立取的 prefab 来源，先挂起**

- **已查清的链路**（`decompiled/`）：
  1. `DungeonData.doors`（`Dungeonator/DungeonData.cs:38`）是**已实例化**门的注册表
- **状态**：`②d` 保持 pending；**先决条件已从"找 prefab"改为"观测既有出口门"**，
 属于下一步可直接开工的范围；锁门断言仍等 `P5-21①` 裁定。

<!-- [恢复缺口 行约 3239] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 3241–3243] 该行段未被任何一次读取/grep 覆盖 -->

  （房间已由 `flow.json` 的 `T09.EAST → T10.WEST` 连边，出口处由原生装配生成门），
  断言"该门在四端存在且状态一致"，锁门语义再按 `P5-21①` 的裁定加。
- **状态**：`②d` 保持 pending；**先决条件已从"找 prefab"改为"观测既有出口门"**，
  属于下一步可直接开工的范围；锁门断言仍等 `P5-21①` 裁定。
### F.46 `P5-21②d-1` **已交付并实跑通过**（T10 出口门：改为"观测原生装配的门"，不造门）

- **路线修正（据 F.45）**：普通门没有可独立实例化的 prefab 入口 ⇒ 不再"造一扇门"，
  而是观测**原生出口装配**在 `T09.EAST → T10.WEST` 连边上生成的门。
 或者按种类逐个试（先只放吊灯，拿到单类的最小配置）。

<!-- [恢复缺口 行约 3253] 该行段未被任何一次读取/grep 覆盖 -->

  属于下一步可直接开工的范围；锁门断言仍等 `P5-21①` 裁定。

<!-- [恢复缺口 行约 3255] 该行段未被任何一次读取/grep 覆盖 -->


- **路线修正（据 F.45）**：普通门没有可独立实例化的 prefab 入口 ⇒ 不再"造一扇门"，
  而是观测**原生出口装配**在 `T09.EAST → T10.WEST` 连边上生成的门。

<!-- [恢复缺口 行约 3259–3263] 该行段未被任何一次读取/grep 覆盖 -->

  可作后续门相关断言的基线。
- **仍未落地**：**锁门语义**（`isLocked` 何时为真、谁有权开锁、四端如何判定）仍等 `P5-21①` 裁定 ⇒
  拆为 `②d-2`，其断言在裁定后补。

<!-- [恢复缺口 行约 3267] 该行段未被任何一次读取/grep 覆盖 -->


- **语义前提（台账 `D5`/`D34`，本项实现即按此写死注释）**：宝箱**内容**＝个人份额（四人**可以不同**）；
  **Mimic 判定**＝主机权威、**四人一致**。⇒ 断言不能假设"四份内容相同"，只能断言

<!-- [恢复缺口 行约 3271–3272] 该行段未被任何一次读取/grep 覆盖 -->

  拆为 `②d-2`，其断言在裁定后补。
### F.47 `P5-21②b`（箱内内容判定）**已交付并实跑通过**
<!-- [恢复缺口 行约 3278–3290] 该行段未被任何一次读取/grep 覆盖 -->


- **仍未落地**：**Scarf 越门**（拆为 `②b-2`）。
### F.48 `P5-21②b-2`（Bloodied Scarf 越闸）**范围已界定，待实施**
在本版没有可用的 prefab 载体（`MimicAwakenBehavior` 不存在），所以"伪装族全谱"只覆盖到墙拟态。
- **裁定/文档依据**（`docs/4p-sync-and-rulings-master-2026-09-19.md:709` `N-13` ＋ 本清单 §P5-21 备注）：
  迷你奖励房＝**每层 10% 概率**、一个随机宝箱 + 0–2 拾取物、**锁在 lock-a-door 里**；
  `P5-21` 主体（房间生成、内容随种子、宝箱开启主机权威、**Scarf 传送**）**均已收口**，
  欠的是这一条**实测**。
- **仍未落地**：**Scarf 越门**（拆为 `②b-2`）。

<!-- [恢复缺口 行约 3300] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 3304–3308] 该行段未被任何一次读取/grep 覆盖 -->

  `P5-19` 的 profile 可能只覆盖"N 单位内的解析"，越门是否走同一路径需现场核对。
### F.49 回归跑法缺口：**没有"只跑已实现用例"的选择器**（待用户裁定是否加）

<!-- [恢复缺口 行约 3311–3315] 该行段未被任何一次读取/grep 覆盖 -->

  `P5-19` 的 profile 可能只覆盖"N 单位内的解析"，越门是否走同一路径需现场核对。

<!-- [恢复缺口 行约 3317] 该行段未被任何一次读取/grep 覆盖 -->


- 本轮试图在加完 `T10` 后做一次套件级回归，两次都**在选例阶段**被拒（都是 3 秒内失败，未起进程）：
  1. `-CaseSet all` ⇒ `NOT_IMPLEMENTED full contract: T01-01`

<!-- [恢复缺口 行约 3321] 该行段未被任何一次读取/grep 覆盖 -->

 1. `stampData.objectStamps`：不适用（神龛不是 stamp）；

<!-- [恢复缺口 行约 3323–3326] 该行段未被任何一次读取/grep 覆盖 -->

- **[WARN] 待裁定**：是否加 `implemented` 选择器。
### F.50 `P5-21②b-2`（Bloodied Scarf 越门）**已交付并实跑通过**（含一条 `[WARN]` 口径）

- **交付**（`tests/TestDungeonEffectsCases.cs` `RunMiniRewardRoomCase` 末段）：
  1. 按**类型**解析 `Bloodied Scarf`（`BlinkPassiveItem`，唯一实例；不写死 id，理由同 `FoldingTableItem`）；

<!-- [恢复缺口 行约 3332–3338] 该行段未被任何一次读取/grep 覆盖 -->

    混用 token 被拒、RoomSet 仍校验 TYPO。

<!-- [恢复缺口 行约 3340] 该行段未被任何一次读取/grep 覆盖 -->

<!-- [恢复缺口 行约 3344–3346] 该行段未被任何一次读取/grep 覆盖 -->

    `ParadoxPortalController.cs:36` 等）在本拓扑下**恒为本地玩家＝P1** ⇒ **门禁恒放行**，
    所以 `D29` 的"取消门禁"**结构性已满足**；`grep` 出的 70+ 处**不需要逐个打补丁**

<!-- [恢复缺口 行约 3349–3364] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 3366] 该行段未被任何一次读取/grep 覆盖 -->


- **产品改动**（`src/EtgMultiplayerEnvironment.cs`，复用 `0x7D`/`0x85` 事务骨架）：
  1. 新增**对象种类** `EnvironmentTrap = 6`、**状态** `EnvironmentTriggered = 5`、**操作码** `EnvironmentTrapRequest = 6`；
 2. **铰链**：`TrapTriggerPrefix/Postfix` 挂在 `BasicTrapController.Trigger()`（`decompiled/BasicTrapController.cs:236`）。
  的夹具（例如走 `InputManager` 覆写或让玩家在真实房间进入房间逻辑后再闪）——**建议单独排一项**。
### F.51 `V-3` 大师弹每人一份：**已定案并修复**（配合清单内就地回填）

- **A 级原生事实**：无伤判定是**房间级共享**的 `PlayerHasTakenDamageInThisRoom`
  （`decompiled/Dungeonator/RoomHandler.cs:1376`）；Boss 奖励**只生成一个**共享基座

<!-- [恢复缺口 行约 3376–3381] 该行段未被任何一次读取/grep 覆盖 -->

 `P5-15a` / `P5-16a` / `P5-17a`（"定向实跑收口"），不凭推断判完成。

<!-- [恢复缺口 行约 3383–3385] 该行段未被任何一次读取/grep 覆盖 -->


### F.52 `P5-23①` 场景陷阱触发同步：**已交付并实跑通过**（覆盖 `BasicTrapController` 家族）
- **[WARN] 协议口径**：本批新增的 opcode/kind/status **没有**升 `Revision`（仍 64）——
- **仍欠（13 类陷阱）**：
  1. `P5-23①a` **坑洞几何**：活板门会真把格子改成 `CellType.PIT`，而 manifest 校验只接受
     `FLOOR`/`WALL`（`tests/TestRoomManifest.cs:75-79`）且坑上锚点被判非可行走 ⇒ 夹具需先能声明坑洞；
  2. `P5-23①b` **非 `BasicTrapController` 家族**：`PathingTrapController`（锯片）、
     `SimpleTurretController`、`CartTurretController` 各自独立（`decompiled/` 已确认继承关系），需另挂铰链；
  3. `P5-23①c` **伤敌类**（滚木/炮塔/粉碎机/火环等）需要"陷阱打到了谁"的**上行归因**（主机权威伤害）。
- **夹具顺带修掉的两个坑**（后人会重复踩）：① 同一 `ExactRoomObject` 半径 3 单位内**两件同类物件会判歧义**
  （`Ambiguous native object T10/spikeA`）⇒ 锚点必须拉开 >3 单位；② 活板门会改格子类型 ⇒ 见上。

<!-- [恢复缺口 行约 3399] 该行段未被任何一次读取/grep 覆盖 -->

- **六、判定**：**本批不可上线**，唯一拦路项 = **twins 修复未生效**（产品缺陷，已开工定位）；其余接线 / 版本号 / 配置生效 / 离线门**全部成立**。
> 待办原措辞是"需要独立铰链"，**核查后结论相反**，故按证据改判，避免加无用代码。

  2. `P5-23①b` **非 `BasicTrapController` 家族**：`PathingTrapController`（锯片）、\n.\\execution-todo-2026-09-19.md:3404:     `SimpleTurretController`、`CartTurretController` 各自独立（`decompiled/` 已确认继承关系），...
### F.53 `P5-23①b` **定案：`PathingTrapController` / `SimpleTurretController` / `CartTurretController` 不需要新同步**（证据判定，不改代码）

- **日期**：2026-09-20

<!-- [恢复缺口 行约 3411] 该行段未被任何一次读取/grep 覆盖 -->


| 物件 / 行为 | 既有覆盖（证据） | 判定 |
|---|---|---|
| `SimpleTurretController`（炮塔） | `decompiled/SimpleTurretController.cs:4-12,105-110`（`AwakeTimer`/`TimeBetweenShots`/`m_fireTimer`） | 弹丸走**既有弹丸同步**（主机的弹是权威）；启用状态由房间状态派生（`ControlledByPlaymaker`/`Start`），房间状态已有 `0x74` 通道 |
| `CartTurretController`（矿车炮塔） | `decompiled/CartTurretController.cs:31-40,83-90` | 同上；另 `Start()` 里读 `m_parentRoom.HasActiveEnemies(RoomClear)` ⇒ **清房后停用**是房间状态的函数，不需要广播 |

- **残余（可接受，记为已知）**：炮塔/矿车炮塔的**开火计时相位**依赖"房间激活时刻"，客户端若因房间状态到达晚而晚启动，射击相位会有**亚秒级错位**；伤害与弹丸实体仍以主机为准。若日后要消除这一视觉错位，需要把"陷阱启用时刻"也纳入 `EnvironmentTriggered` 通道（当前**不做**，避免为纯表现付协议代价）。
  （`Ambiguous native object T10/spikeA`）⇒ 锚点必须拉开 >3 单位；② 活板门会改格子类型 ⇒ 见上。

<!-- [恢复缺口 行约 3420] 该行段未被任何一次读取/grep 覆盖 -->

| **火炉（Keep）：浇灭 → 栅栏塌陷 → 隐藏开关 → 开活板门房** | `decompiled/` 里**没有** `Furnace` 相关类（`grep -rln "Furnace"` 只命中无关文件）⇒ 极可能是 **Playmaker FSM 驱动** ⇒ **静态无法定案** | ⚠️ **需运行时探针**（见新待办 `P5-22④`） |
> 待办原措辞是"需要独立铰链"，**核查后结论相反**，故按证据改判，避免加无用代码。

- **净结论**：`P5-22` 从"11 类全未覆盖"收敛为"**破环/翻倒全部覆盖 + 非破环行为 6 项里 4 项覆盖、1 项并入陷阱伤敌、1 项需运行时探针**"。
| **桶通则：Bullet Kin 被滚桶吸引并射击** | 这是**敌人 AI 组件** `RedBarrelAwareness`（`decompiled/RedBarrelAwareness.cs`）；敌人由主机模拟 ⇒ 行为自然一致 | ✅ **已覆盖**（无需新通道） |
| **水/油/毒桶滚出 goop、火盆留火痕、油灯留油、水能灭火** | goop 本体走既有 goop 通道（`EtgMultiplayerGoop`/`GoopBaseline`，`P5-24` 已收口 11 种类型）；`BrazierController` 自带 `GoopDefinition goop` + `goopLength/goopWidth/goopTime`（`decompiled/BrazierController.cs:9-18`）⇒ 火痕就是 goop | ✅ **已覆盖**（类型层面按 `P5-24` 清单） |
| `SimpleTurretController`（炮塔） | `decompiled/SimpleTurretController.cs:4-12,105-110`（`AwakeTimer`/`TimeBetweenShots`/`m_fireTimer`） | 弹丸走**既有弹丸同步**（主机的弹是权威）；启用状态由房间状态派生（`ControlledByPlaymaker`/`Start`），房间状态已有 `0x74` 通道 |
| `CartTurretController`（矿车炮塔） | `decompiled/CartTurretController.cs:31-40,83-90` | 同上；另 `Start()` 里读 `m_parentRoom.HasActiveEnemies(RoomClear)` ⇒ **清房后停用**是房间状态的函数，不需要广播 |
| **棺材：有概率朝翻转方向喷毒锥（伤敌）** | `decompiled/` 里**没有** `Coffin` 类（预制体组合）⇒ 毒锥的敌人伤害由谁算需按"陷阱伤敌类"统一处理 | ❌ **欠**（并入 `P5-23①c`） |
- **残余（可接受，记为已知）**：炮塔/矿车炮塔的**开火计时相位**依赖"房间激活时刻"，客户端若因房间状态到达晚而晚启动，射击相位会有**亚秒级错位**；伤害与弹丸实体仍以主机为准。若日后要消除这一视觉错位，需要把"陷阱启用时刻"也纳入 `EnvironmentTriggered` 通道（当前**不做**，避免为纯表现付协议代价）。
- **日期**：2026-09-20
### F.54 `P5-22` 逐类判定：**六项"缺口"里四项已由既有通道覆盖，真正剩下的只有两项**（证据判定，不改代码）
- **净结论**：`P5-22` 从"11 类全未覆盖"收敛为"**破环/翻倒全部覆盖 + 非破环行为 6 项里 4 项覆盖、1 项并入陷阱伤敌、1 项需运行时探针**"。
| 物件 / 行为 | 既有覆盖（证据） | 判定 |
|---|---|---|

<!-- [恢复缺口 行约 3436–3445] 该行段未被任何一次读取/grep 覆盖 -->

- **日期**：2026-09-20
### F.55 `P5-23①a` **已交付并实跑通过**（夹具支持"声明的坑洞"，三类陷阱一起转绿）

- **夹具改动**（活板门/坑陷阱会真的把格子改成 `CellType.PIT`，原校验只认 FLOOR/WALL）：
  1. `tests/TestDungeonSchema.cs`：房间文档新增 `pits` 矩形数组（越界/与墙重叠即报错）+ `Pit(room,x,y)` 助手；
  GetRollingLogVertical|Horizontal/GetHorizontal|VerticalConveyorPrefab/GetMineCartPrefab/GetMineCartTurretPrefab`
  （`decompiled/RobotDave.cs:87-160`）⇒ 其余陷阱种类的**夹具放置**已有合法来源。

### F.56 `[WARN]` `P5-7`（神龛）**夹具前置未满足：找不到神龛 prefab 的确定性来源**
 1. `tests/TestDungeonSchema.cs`：房间文档新增 `pits` 矩形数组（越界/与墙重叠即报错）+ `Pit(room,x,y)` 助手；

<!-- [恢复缺口 行约 3456–3457] 该行段未被任何一次读取/grep 覆盖 -->




  打印出来后再写进夹具；③ 让夹具支持"从原生存档/关卡数据里取已知神龛房间的 placedObject"。

<!-- [恢复缺口 行约 3462] 该行段未被任何一次读取/grep 覆盖 -->


- **机制一（客户端一律不落地敌人伤害）**：`BeforeEnemyDamage` 在客户端对所有非本地玩家来源的伤害
  **直接 `return false`**（`src/EtgMultiplayerCombat.cs:386-400`）——只有 `localPlayerDamage`

<!-- [恢复缺口 行约 3466] 该行段未被任何一次读取/grep 覆盖 -->


- 三条来源全部实测落空（各自都留下了确切错误串）：
  1. `stampData.objectStamps`：不适用（神龛不是 stamp）；

<!-- [恢复缺口 行约 3470] 该行段未被任何一次读取/grep 覆盖 -->

### F.57 `P5-23①c` **定案：伤敌类陷阱不需要新上行**（证据判定，不改代码）

<!-- [恢复缺口 行约 3472–3480] 该行段未被任何一次读取/grep 覆盖 -->

- **日期**：2026-09-20
  打印出来后再写进夹具；③ 让夹具支持"从原生存档/关卡数据里取已知神龛房间的 placedObject"。

<!-- [恢复缺口 行约 3483] 该行段未被任何一次读取/grep 覆盖 -->

- **交付（夹具侧）**：`TestDungeonEffectsCases` 的 T10 用例新增"冻结→击杀→四端比对"相位，
  ⇒ 四端各自触发同一台陷阱，且敌人伤害仍只由主机落地（机制一）。
- **残留（明确记下，不夸大）**：若将来出现"**依赖玩家操作**的伤敌陷阱"（唯一候选是矿车，属 `D27` ⚠待裁定），
  上述确定性前提不成立，需要单独的上行归因。
- **日期**：2026-09-20

<!-- [恢复缺口 行约 3491–3495] 该行段未被任何一次读取/grep 覆盖 -->

  **天然继承**这条归属窗 ✓
- **机制三（射击触发的陷阱开关）**：吊灯/塌方的触发器是可破坏物（开关/红色柱塞），其破碎已由
  `MinorBreakable`/`MajorBreakable` 钩子广播到四端（`src/EtgMultiplayerEnvironment.cs:421-425,624,642`）
### F.58 `P5-25①` 冻碎死亡效果：**口径已拆清，判据待原生冻结夹具**（本回合未成立也未被证伪）

- **交付（夹具侧）**：`TestDungeonEffectsCases` 的 T10 用例新增"冻结→击杀→四端比对"相位，
  并把 `deathVariant*`（主机侧造终端）与 `deathVariant*Plays`/`deathShatterVfx*`（接收侧回放）
### F.59 `P5-23` 其余种类的**组件类型探针**：prefab 可得，但**经 `placedObjects` 落地会炸生成期**（本回合未完成，已撤回）

- **已确认可得**（`RobotDave`，`decompiled/RobotDave.cs:87-160`）：`GetSawbladePrefab()` / `GetCaveInPrefab()` /
  `GetChandelierPrefab()` / `GetRollingLogHorizontal|Vertical()` / `GetHorizontal|VerticalConveyorPrefab()` /

<!-- [恢复缺口 行约 3511–3516] 该行段未被任何一次读取/grep 覆盖 -->

- **实测反例**：把这四类（吊灯/锯片/滚木/塌方）作为 `placeables` 放进 T10 后，**生成期抛 `NullReferenceException`**
 **推断**（依 F.64）：交付动作由**本地玩家**发起，而本进程只有一个真实玩家 ⇒ "部件在任何人手上都能交付"
  `GetChandelierPrefab()` / `GetRollingLogHorizontal|Vertical()` / `GetHorizontal|VerticalConveyorPrefab()` /
  `GetMineCartPrefab()` / `GetMineCartTurretPrefab()` —— 全部返回 `DungeonPlaceableBehaviour` ⇒ 通道合法。
- **实测反例**：把这四类（吊灯/锯片/滚木/塌方）作为 `placeables` 放进 T10 后，**生成期抛 `NullReferenceException`**
  （层号/`fieldData`/尺寸），照着补上再落地。
### F.60 `P5-23①d` 追加证据：补了 `NumTiles` 仍 `NullReferenceException`（四类已撤回，夹具留绿）

- **本轮新做**：夹具新增**声明式 `fieldData`** 支持（房间 JSON 的 `placeables[].fields` →
  `PrototypePlacedObjectData.fieldData`，`PrototypePlacedObjectFieldData.FieldType.FLOAT`）——
  ③ 用原生的冻结类弹丸/效果打一次。见待办 `P5-25①a`。

<!-- [恢复缺口 行约 3528] 该行段未被任何一次读取/grep 覆盖 -->


  （`build/four-player/r1-20260920-054326-060`：`facility=invalid`，`NullReferenceException` 连续多次），
  与陷阱三兄弟（尖刺/坑/火焰）不同 ⇒ 这几类多半依赖**放置期的额外配置**
  （`IPlaceConfigurable.ConfigureOnPlacement` / 房间层信息 / 轨道尺寸），不能像尖刺那样"塞进去就行"。

<!-- [恢复缺口 行约 3537] 该行段未被任何一次读取/grep 覆盖 -->

  或者按种类逐个试（先只放吊灯，拿到单类的最小配置）。

<!-- [恢复缺口 行约 3539] 该行段未被任何一次读取/grep 覆盖 -->


- **做法**：不再走 `room.placedObjects`（生成期 `NullReferenceException`，见 F.59/F.60），改为
  `TestDungeonFactory.MaterializeDeferredTrapFamilies(roomId)`：按房间 JSON 解析 prefab →
  （层号/`fieldData`/尺寸），照着补上再落地。

<!-- [恢复缺口 行约 3544] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 3548] 该行段未被任何一次读取/grep 覆盖 -->

  `fieldName="NumTiles"`）学来的**正确形态**，本身是通用能力，**保留**。
- **实测**：给滚木补 `NumTiles=10`、四类（吊灯/锯片/滚木/塌方）一起落地后，生成期**仍然**
  `NullReferenceException`（`build/four-player/r1-20260920-054638-431`，`facility=invalid`）
  ⇒ `NumTiles` 不是唯一前置；吊灯/锯片/塌方各自的 `Develop(...)` 里**没有** `fieldData` 写法，
  说明它们的 NRE 来自别的配置（很可能是我复用的 `PlaceableObject` 固定 `width=height=2`，
  以及它们对**房间层号/轨道尺寸/父房间**的额外要求）。
- **处置**：四类**再次撤回**（`T10.room.json` 复原），用例探针 `probeAnchors` 置空并注明原因；

<!-- [恢复缺口 行约 3556] 该行段未被任何一次读取/grep 覆盖 -->

  chandelierA=(1) Hanging_Chandelier(Deferred)         : HangingObjectController
  由于该铰链会**抑制**客户端的本地触发（改行为），**未经验证不得留在树里** ⇒ 已整体回退，
  或者按种类逐个试（先只放吊灯，拿到单类的最小配置）。
### F.61 `P5-23①d` **已解**：四类陷阱改走"延迟物化"全部落地；并探出真实组件类型（含一条新缺口）
  **2 类无需新同步且有类型证据**（锯片/滚木）、**2 类待激活手段**（吊灯/塌方）、其余（火焰管/旋转火/活板门/
- **新缺口（已回退未验证代码）**：为吊灯/塌方写的 opcode 7 事务（铰链 `HangingObjectController.Trigger(int)`）
- **原生语义（A 级，`decompiled/HangingObjectController.cs`）**：
  1. `Trigger(int index)` 只在 `triggerObjectPrefab == null` 时直接下落（`:118-124`）——

<!-- [恢复缺口 行约 3567] 该行段未被任何一次读取/grep 覆盖 -->

  ```
  chandelierA=(1) Hanging_Chandelier(Deferred)         : HangingObjectController
  **2 类无需新同步且有类型证据**（锯片/滚木）、**2 类待激活手段**（吊灯/塌方）、其余（火焰管/旋转火/活板门/
  塌方外的粉碎机/炮塔/矿车炮塔/火环）按 F.53 的同类推理属"主机权威 + 确定性模拟"，**未逐一实测**。

<!-- [恢复缺口 行约 3572] 该行段未被任何一次读取/grep 覆盖 -->

  ```
- **原生语义（A 级，`decompiled/HangingObjectController.cs`）**：
  **吊灯/塌方＝`HangingObjectController`**（**不在** `BasicTrapController` 铰链覆盖内）。
- **新缺口（已回退未验证代码）**：为吊灯/塌方写的 opcode 7 事务（铰链 `HangingObjectController.Trigger(int)`）
  在夹具里**激不活**——主机直调 `Trigger(0)` 后四端 `drop=0`（连主机自己都不动，
  `build/four-player/r1-20260920-055117-247`）⇒ 原生触发还缺"触发对象/索引映射"这类配置。
  由于该铰链会**抑制**客户端的本地触发（改行为），**未经验证不得留在树里** ⇒ 已整体回退，
  用例改为观测 + 原因（`triggered=none(fixture-cannot-arm)`）。见新待办 `P5-23①e`。
- **`P5-23` 当前净状态**：13 类中 —— **3 类已端到端验证**（尖刺/坑/地面火焰）、
### F.62 `P5-23①e` **根因定位**：吊灯/塌方需要房间的"事件触发区"，且**其真实触发物已被现有同步覆盖**

     我们的 prefab 有 `triggerObjectPrefab` ⇒ 直调 `Trigger(0)` **本来就是空操作**（F.61 的 `drop=0` 由此而来）；
  2. 真正的触发是 `Start()` 里生成的 `TriggerObjectBreakable`（`MinorBreakable`，`:78-101`），

<!-- [恢复缺口 行约 3590] 该行段未被任何一次读取/grep 覆盖 -->

### F.63 `P5-14` 全局 `IsPrimaryPlayer` 审计（清单点名的配套工作）：**判据是"拓扑"**

<!-- [恢复缺口 行约 3592–3594] 该行段未被任何一次读取/grep 覆盖 -->

|---|---|---|
| `GameUIRoot.cs`（25 处） | UI 索引 `P1?1:0` | **表现**：本地 UI 只服务本地玩家 ⇒ 多数无需改（逐个核对属 `P5-17` 的 UI 类工作） |
| `PlayerController.cs`（23 处） | 输入/相机/HUD 的 P1 分支 | **本地玩家视角** ⇒ 语义正确 |
| `Gun.cs`（4 处，含 `:3228-3232,4541,4870`） | Active Reload 分 `ActiveReloadActivated` / `...PlayerTwo` | **需要改**：应按**该玩家自己的设置**而非槽位（清单原文），属 `P5-14` 待办 |
| `TalkDoerLite.cs:756` | `!interactor.IsPrimaryPlayer && PreventCoopInteraction` ⇒ 拒绝交互 | **需要改**（`D29`：所有 NPC 服务对所有人开放）⇒ 这是 `D29` 的**具体落点** |
| `ParadoxPortalController.cs:36` | `!m_used && interactor.IsPrimaryPlayer` ⇒ 只有 P1 能用悖论传送门 | **需要改**（`D29` 反例；也与 `P5-18` 相关） |
| `GameManager.cs:693` | `!AllPlayers[i].IsPrimaryPlayer && characterIdentity == CoopCultist` | **需要裁定**：这是原版"合作邪教徒"特殊分支，`D29` 只取消了门禁；本拓扑下四个真人都不是 CoopCultist ⇒ 大概率是死分支，但要确认 |
  （房间装配时从原型数据建立），在 `MaterializeDeferredTrapFamilies` 里为这类对象补上对应条目。

<!-- [恢复缺口 行约 3603] 该行段未被任何一次读取/grep 覆盖 -->


- **关键前提（本 mod 是"每进程一个真人"）**：每个进程里**本地那位玩家就是 `PrimaryPlayer`**
  ⇒ `IsPrimaryPlayer` 在绝大多数位置实际语义＝"**我的本地玩家**"，而不是"玩家 1"。

<!-- [恢复缺口 行约 3607–3610] 该行段未被任何一次读取/grep 覆盖 -->

| `MinimapController/MinimapUI/GameManager:618/662` | 小地图 / 双人模式判定 | 表现层；`m_players.Length == 2` 的 2P 分支在 4P 下走不到（每进程 1 人）⇒ 观察即可 |
| `MineCartController.cs`（3 处）、`CogOfBattleItem.cs`（3 处）、`CameraController.cs:337`、`GatlingGullIntroDoer.cs:203` | 矿车/道具/相机/Boss 入场 | 逐个核对（矿车另有 `D27` ⚠；Boss 入场"首位进入者"需确认是否影响四人表现） |

- **`P5-14` 的可执行清单（按此顺序做即可）**：
  1. `TalkDoerLite.PreventCoopInteraction` 分支：4P 下放行（`D29`）；
### F.64 `D29`（`P5-14`）：**门禁取消在本拓扑下"结构性已满足"**，不需要打补丁
  判据换成读**真实描边对象**：每个远端槽位的身体必须有原生描边子精灵（`IsOutlineSprite`），

<!-- [恢复缺口 行约 3622] 该行段未被任何一次读取/grep 覆盖 -->

<!-- [恢复缺口 行约 3628] 该行段未被任何一次读取/grep 覆盖 -->

- **日期**：2026-09-20

<!-- [恢复缺口 行约 3630] 该行段未被任何一次读取/grep 覆盖 -->

- **日期**：2026-09-20

<!-- [恢复缺口 行约 3632] 该行段未被任何一次读取/grep 覆盖 -->

  **推断**（依 F.64）：交付动作由**本地玩家**发起，而本进程只有一个真实玩家 ⇒ "部件在任何人手上都能交付"
- **决定性前提（A 级）**：本 mod 全程以 **`SINGLE_PLAYER`** 运行
  （`src/EtgMultiplayerMenu.cs:783` 显式设置；`src/EtgMultiplayerWorldLoot.cs:862` 的既有注释：
- **`P5-16 Tailor/电梯捷径`**：`D33` 已裁定"解锁各机独立、捷径按 host 放行"；`src/` 里捷径状态**已有承接**：
  `HostCheckpointState.cs:271` 存 `gm.LastShortcutFloorLoaded`、`HostContinuation.cs:240` 还原 ⇒ 捷径状态跨检查点/恢复**不丢** ✓（事实）。
  Tailor 交付本身零专属代码 ⇒ 同 `P5-15` 的推断。**待验证**：非主机端提交电梯材料后，四端捷径解锁一致。
### F.65 `P5-15` / `P5-16` / `P5-17`：按 F.64 的拓扑判据**重新定性**（事实 + 待一次定向实跑）
  （`src/EtgMultiplayerCheckpointTransfer.cs`、`HostCheckpointState.cs:274`），`P5-9` 也复用同一套；
  `D32`/`D33` 的"各机独立"元进度**语义已定**。**待验证**：电梯房保存按钮按下后，四端各自退出/重进的元进度符合裁定。
- **共同结论**：这三项的**代码面看起来已无缺口**，但都**缺一次定向实跑**才能收口 ⇒ 各自登记为
  退化为"本地玩家能交付"，是原生行为 ⇒ **大概率已满足**；原版"合作模式拒绝"的分支在不成立的 coop 前提下也不会触发。
  **待验证**：四开下让**非主机端**持有部件并交付，断言四端世界状态一致（一次定向实跑）。
- **`P5-17 保存按钮与元进度`**：检查点与商店静态数据的存取**已存在**
  （`src/EtgMultiplayerCheckpointTransfer.cs`、`HostCheckpointState.cs:274`），`P5-9` 也复用同一套；
- **日期**：2026-09-20

<!-- [恢复缺口 行约 3651] 该行段未被任何一次读取/grep 覆盖 -->

  `P5-15a` / `P5-16a` / `P5-17a`（"定向实跑收口"），不凭推断判完成。
- **`P5-15 铁匠 Bullet 部件`**：`grep -rniE "bulletpart|arcaneGunpowder|blacksmith" src/*.cs` ⇒ **零命中**。
  **推断**（依 F.64）：交付动作由**本地玩家**发起，而本进程只有一个真实玩家 ⇒ "部件在任何人手上都能交付"
- **夹具改动（`tests/TestDungeonFactory.cs`）**：`MaterializeDeferredTrapFamilies` 对含 `HangingObjectController`

<!-- [恢复缺口 行约 3656–3658] 该行段未被任何一次读取/grep 覆盖 -->

判据不变：四端 `replica` 全为 `absent/dead`。
  没有它 `HangingObjectController.Start()` 会在 `m_room.GetEventTriggerAreaFromObject(this)` 处
  `P5-15a` / `P5-16a` / `P5-17a`（"定向实跑收口"），不凭推断判完成。

<!-- [恢复缺口 行约 3662–3663] 该行段未被任何一次读取/grep 覆盖 -->

  `P5-15a` / `P5-16a` / `P5-17a`（"定向实跑收口"），不凭推断判完成。
### F.66 `P5-23①e'` **已交付并实跑通过**：夹具登记事件触发区后，吊灯/塌方真的会落（并查清「根残留」不是产品分歧）

- **夹具改动（`tests/TestDungeonFactory.cs`）**：`MaterializeDeferredTrapFamilies` 对含 `HangingObjectController`
  的克隆补一个 `RoomEventTriggerArea`（`triggerCells` = 锚点格起的 2×3、`initialPosition` 同格、

<!-- [恢复缺口 行约 3669–3670] 该行段未被任何一次读取/grep 覆盖 -->

  触发物的破碎走既有 `MinorBreakable` 通道，四端各自下落，**不需要新协议**（F.62 的推断由此实测坐实）。

<!-- [恢复缺口 行约 3672] 该行段未被任何一次读取/grep 覆盖 -->

- **判据改为可见面**：新增 `HangingDown()`（根销毁 / 子精灵销毁 / `m_currentHeight ≤ 0.01`），等与判共用；
- **夹具改动（`tests/TestDungeonEffectsCases.cs` 的 `FreezeShatterProbe`）**：
  1. 冻结阶段重铺冰 goop 并每 0.25s 调一次 `FreezeGoopCircle(anchor, 2f)`

<!-- [恢复缺口 行约 3676–3678] 该行段未被任何一次读取/grep 覆盖 -->

  ⇒ **吊灯**（`HangingObjectController`）与**塌方**（同组件，夹具同类登记）**端到端同步验证通过**：

<!-- [恢复缺口 行约 3680] 该行段未被任何一次读取/grep 覆盖 -->

### F.67 `P5-25①a` **未收口，但把"冻不住"的原因收窄到一处**（夹具已能走 `FreezeOnDeath`，`IsFrozen` 仍未达成）

<!-- [恢复缺口 行约 3682–3691] 该行段未被任何一次读取/grep 覆盖 -->

  触发物的破碎走既有 `MinorBreakable` 通道，四端各自下落，**不需要新协议**（F.62 的推断由此实测坐实）。

<!-- [恢复缺口 行约 3693] 该行段未被任何一次读取/grep 覆盖 -->

  或冻死尸体确实没有随同步到达客户端。**下一轮用控制敌人 + 尸体探针分开这两件事**。
- **对照实验（`r1-20260920-090414-265`，四端 `infra=PASS product=PASS`）**：同一套循环
  （`ApplyEffect(DefaultFreezeExplosionEffect)` + 重铺冰 goop + 每 0.25s `FreezeGoopCircle`）作用到

<!-- [恢复缺口 行约 3699–3713] 该行段未被任何一次读取/grep 覆盖 -->

  `AIActor.Spawn`（客户端那份若来自敌人同步，其"尸体登记"路径与主机不同/或该对象根本没被同步），
  或冻死尸体确实没有随同步到达客户端。**下一轮用控制敌人 + 尸体探针分开这两件事**。
### F.68 `P5-25①a` / `P5-25①a-2` **定案**：夹具现在真的能冻住敌人（对照 `AngryBook frozen=1 amount=100`）；而"冻碎"根本不以 `IsFrozen` 为前提

<!-- [恢复缺口 行约 3720] 该行段未被任何一次读取/grep 覆盖 -->


`StatusPoisoned`；接收端在收到死亡描述时对毒因位计数（`deathCausePoisonedReceived`），
让"事实到达了对端"有独立读数。

### F.69 `P5-25①a-3` 冻死尸体：**客户端确实有敌人复制体，但没有尸体**（不是夹具放置路径所致）
`damagesEnemies=0`、`dpsEnemies=0.00`、`appliesDot=1`、`effect=GameActorHealthEffect`、

<!-- [恢复缺口 行约 3727–3730] 该行段未被任何一次读取/grep 覆盖 -->

  （`ApplyEffect(DefaultFreezeExplosionEffect)` + 重铺冰 goop + 每 0.25s `FreezeGoopCircle`）作用到

<!-- [恢复缺口 行约 3732] 该行段未被任何一次读取/grep 覆盖 -->

  与 `corpse` 一起写进读数。**在那之前不把它记成产品缺陷**。

<!-- [恢复缺口 行约 3734] 该行段未被任何一次读取/grep 覆盖 -->


  这与产品判断无关，但**尚未取证** ⇒ 保留待办 `P5-25①a-3`（下一轮：客户端侧的"锚点附近敌人/尸体"探针）。

<!-- [恢复缺口 行约 3737] 该行段未被任何一次读取/grep 覆盖 -->


- **探针**（`FreezeShatterProbe` 新增 `freeze-victim-replica` 观测）：在杀伤前，各端数一遍
  **锚点 40f 内的 `AIActor`**。

<!-- [恢复缺口 行约 3741–3742] 该行段未被任何一次读取/grep 覆盖 -->

### F.70 `P5-25①a-4` 杀伤后普查：**客户端这份复制体仍然活着**（死亡没有落到客户端）；尸体分歧是它的下游
  与 `corpse` 一起写进读数。**在那之前不把它记成产品缺陷**。

<!-- [恢复缺口 行约 3745–3750] 该行段未被任何一次读取/grep 覆盖 -->

  比较 `aliveNear` 是否下降。原生也降 ⇒ 本条关闭（夹具路径差异）；原生不降 ⇒ 才是真的死亡复制缺口。

<!-- [恢复缺口 行约 3752] 该行段未被任何一次读取/grep 覆盖 -->


  与 `corpse` 一起写进读数。**在那之前不把它记成产品缺陷**。

<!-- [恢复缺口 行约 3755] 该行段未被任何一次读取/grep 覆盖 -->


- **探针**：把 `aliveNear`（锚点 40f 内 `healthHaver.IsAlive` 的 `AIActor` 数）与 `totalNear` 一起写进
  `freeze-death-<role>.txt` 与观测。

<!-- [恢复缺口 行约 3759–3760] 该行段未被任何一次读取/grep 覆盖 -->

### F.71 `P5-25①a` 收口 + **新发现（真缺陷）**：复制体"死在出生之后到达" ⇒ 客户端留下永久幽灵敌人
  比较 `aliveNear` 是否下降。原生也降 ⇒ 本条关闭（夹具路径差异）；原生不降 ⇒ 才是真的死亡复制缺口。

<!-- [恢复缺口 行约 3763–3764] 该行段未被任何一次读取/grep 覆盖 -->

     `corpse=0`、`new=[24]` 有了同一解释）。记为 **`P3-2` 类** 新项：`ENEMY-SPAWN-AFTER-DEATH`。
- **`P5-25①a` 系列至此收口**：冻死链在权威端确实执行（`deathFrozen=1`、冰尸留存），
  `IsFrozen` 前提按原生语义不需要（F.68），四端读数一致；剩下的分歧归因于上述竞态，不再挂在本项名下。

<!-- [恢复缺口 行约 3768] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 3770] 该行段未被任何一次读取/grep 覆盖 -->


  比较 `aliveNear` 是否下降。原生也降 ⇒ 本条关闭（夹具路径差异）；原生不降 ⇒ 才是真的死亡复制缺口。

<!-- [恢复缺口 行约 3773] 该行段未被任何一次读取/grep 覆盖 -->

     `corpse=0`、`new=[24]` 有了同一解释）。记为 **`P3-2` 类** 新项：`ENEMY-SPAWN-AFTER-DEATH`。
- **探针**：把杀伤后邻域的**名字集合**也写进读数（`names=`），与杀伤前 `freeze-victim-replica` 的名单逐一对照。
- **读数（`r1-20260920-092237-724`，四端 `infra=PASS product=PASS`）**：
### F.72 `P3-2` **实测坐实**：按 mod 网络 id 追踪 —— 权威已杀的敌人，三个客户端都留着活的复制体

- **做法**：夹具用 `EtgMultiplayerPlugin.EnemyIdForActor`（私有实例方法，`Instance` 是 public static）读出
  权威端给这具敌人分的**网络 id**，写进 `freeze-victim-id.txt`；各端据此按 `EtgmEnemy_<id>` 精确追踪

<!-- [恢复缺口 行约 3781–3787] 该行段未被任何一次读取/grep 覆盖 -->

  `IsFrozen` 前提按原生语义不需要（F.68），四端读数一致；剩下的分歧归因于上述竞态，不再挂在本项名下。

<!-- [恢复缺口 行约 3789] 该行段未被任何一次读取/grep 覆盖 -->

<!-- [恢复缺口 行约 3793–3798] 该行段未被任何一次读取/grep 覆盖 -->

  **下一步先复跑一次确认是否稳定复现**，再决定是否与本项相关。
### F.73 `P3-2` 定位图（下次改代码前的最后一层证据需求）：守卫齐全，缺的是"这一次终止为什么没被播报"

- **已读清的链路（A 级源码）**：
  - 出生复制：客户端只在 `HandleEnemySpawn` 里造体（名字 `EtgmEnemy_<id>` 在 `EtgMultiplayerMod.cs:1744` 设置），

<!-- [恢复缺口 行约 3804–3810] 该行段未被任何一次读取/grep 覆盖 -->

  **下一步先复跑一次确认是否稳定复现**，再决定是否与本项相关。

<!-- [恢复缺口 行约 3812] 该行段未被任何一次读取/grep 覆盖 -->

<!-- [恢复缺口 行约 3816] 该行段未被任何一次读取/grep 覆盖 -->


- **做法（夹具直读 mod 的两本账，不看日志）**：`erasedEntities`（主机"已终结、待播报"）、
  `removedEnemyIds` + `exactDeadEnemyIds`（客户端墓碑）。

<!-- [恢复缺口 行约 3820–3823] 该行段未被任何一次读取/grep 覆盖 -->

- **两条已定事实**：
  1. **客户端侧（`P3-2b` 已答）**：`removedEnemyIds`/`exactDeadEnemyIds` 都没有 24 ⇒ **移除从未到达客户端**
     （不是"到了没应用"）。
- **已知与本案无关的守卫**：客户端 `IsEnemyTombstoned` 本身没问题（`removedEnemyIds` 精确表 + 随层清理）。
### F.74 `P3-2a`/`P3-2b` **读数到手**：客户端**从未收到**这具敌人的移除；主机的"已终结"账里也没有它
- **还剩半步**（下一步一条读数即可收口）：主机这具敌人在 `enemyStates` 里的状态 ——
- **做法（夹具直读 mod 的两本账，不看日志）**：`erasedEntities`（主机"已终结、待播报"）、
  `removedEnemyIds` + `exactDeadEnemyIds`（客户端墓碑）。

<!-- [恢复缺口 行约 3832–3833] 该行段未被任何一次读取/grep 覆盖 -->

  与本项无关，不再追。
### F.75 `P3-2a` 后半：**移除不是"丢了"，是"根本没发"** —— 加了有界重发环后幽灵依旧

- **已上的改动（`src/EtgMultiplayerMod.cs`，照 E7 死亡描述符的形状）**：
  `EnemyRemovalResendCount=3` / `EnemyRemovalResendInterval=0.4s` / `pendingEnemyRemovals` 环

<!-- [恢复缺口 行约 3839–3845] 该行段未被任何一次读取/grep 覆盖 -->

  与本项无关，不再追。

<!-- [恢复缺口 行约 3847] 该行段未被任何一次读取/grep 覆盖 -->

<!-- [恢复缺口 行约 3851] 该行段未被任何一次读取/grep 覆盖 -->

  但它**不是**本缺陷的修复，本项不因它收口。
### F.76 `P3-2` 再收窄：**重发机制在工作、客户端门也没拒** ⇒ 该 id 的移除包**从未被构造**

- **读数（`r1-20260920-094911-549`）**：
  - 主机：`enemyRemovalResendsSent=102` ⇒ 移除重发环**确实在发**（机制没坏）；

<!-- [恢复缺口 行约 3857–3863] 该行段未被任何一次读取/grep 覆盖 -->

  但它**不是**本缺陷的修复，本项不因它收口。

<!-- [恢复缺口 行约 3865] 该行段未被任何一次读取/grep 覆盖 -->

### F.77 `P3-2c`：**杀伤后 1.5 秒，主机侧登记就已经没了**（`state=none`）——退化到"到底是谁移除的"
- **读数（`r1-20260920-094911-549`）**：
  - 主机：`enemyRemovalResendsSent=102` ⇒ 移除重发环**确实在发**（机制没坏）；
- **读数（`r1-20260920-095238-200`，四端 `infra=PASS product=PASS`）**：
    并把 `:2427` 的 `removeIds` 大小打点）。
- **状态**：`P3-2` **仍未收口**；已上的"移除有界重发 + 恢复补播"保留（四端回归全绿、不改协议），
 但它不是本缺陷的修复。
- **[实操备注]** 案例共享文件（`CaseFile`）**不在** `build/four-player/<run>/<role>/` 下，而是运行时共享目录
 （`ReadShared` 能读到，但直接 `cat A/…` 看不到）⇒ 下次取"出生那一刻的 `state`"请**写进 `Log()`**，

<!-- [恢复缺口 行约 3875–3876] 该行段未被任何一次读取/grep 覆盖 -->

  两处一对比就能定死"是被谁悄悄移除的"（或"根本没登记过"）。

<!-- [恢复缺口 行约 3878] 该行段未被任何一次读取/grep 覆盖 -->

     并把 `:2427` 的 `removeIds` 大小打点）。
- **探针**：出生后把 `id|state` 写入 `freeze-victim-id.txt`（客户端只取第一段）；杀伤后 **1.5s** 立刻再读一次。
- **读数（`r1-20260920-095238-200`，四端 `infra=PASS product=PASS`）**：
  别再写文件，省一轮定位。
### F.78 `P3-2c` 结论：**id 归属正确**（出生 `alive`），条目在**击杀那一刻**就从主机登记里消失，而客户端始终没收到移除

- **读数（`r1-20260920-095828-068`，四端 `infra=PASS product=PASS`）**：
  - 出生：`A spawn state=alive replica=absent`（⇒ `EnemyIdForActor` 指向的**就是**这具敌人——疑点①被证伪）
960×540 与 640×360 两档窗口各自成版（窄窗口每人两行）。


<!-- [恢复缺口 行约 3891] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 3893–3894] 该行段未被任何一次读取/grep 覆盖 -->

  一眼就能判断是"根本没进 `removeIds`"还是"发了但客户端侧在 handler 之前被丢"。
  别再写文件，省一轮定位。

<!-- [恢复缺口 行约 3897] 该行段未被任何一次读取/grep 覆盖 -->

- 读数（`r1-20260920-100336-857`，四端 `infra=PASS product=PASS`）：
   半、文字叠在一起。修法：`positions` 补到 9 项，并把明细行从页签那一行挪到独立一行。
3. **夹具在命令后同帧读视图**（同一轮）：`2->2`、"变化后重建一次"读到旧值。原因是视图是**懒重建**

  - 进过 ⇒ 包发了但客户端在 handler 之前丢（下一层查客户端分发）。

<!-- [恢复缺口 行约 3905] 该行段未被任何一次读取/grep 覆盖 -->


  一眼就能判断是"根本没进 `removeIds`"还是"发了但客户端侧在 handler 之前被丢"。
### F.79 `P3-2` 发布点诊断首次读数：**前 6 批只出现了 id 3/4/5/7/9/10**（案例早期敌人）
### F.80 `P3-2` **分水岭已过**：发布点**确实发了 id 24 的移除**（sweep #17 `ids=25,24`）⇒ 缺口在**客户端一侧**
- 读数（`r1-20260920-100336-857`，四端 `infra=PASS product=PASS`）：
  `enemy removal sweep #1 ids=3 states=3` … `#6 ids=10 states=5`；同轮 `A spawn state=alive` / `post-kill state=none`。

<!-- [恢复缺口 行约 3912–3914] 该行段未被任何一次读取/grep 覆盖 -->

- **下一步**：按上面两条打点跑一次 T06-01 即可定死，随后才是修守卫。
  - 进过 ⇒ 包发了但客户端在 handler 之前丢（下一层查客户端分发）。

<!-- [恢复缺口 行约 3917] 该行段未被任何一次读取/grep 覆盖 -->

- 读数（`r1-20260920-101346-484`，四端 `infra=PASS product=PASS`）：
- 读数（`r1-20260920-100705-710`，四端 `infra=PASS product=PASS`）：`enemy removal sweep` 逐批打点，
  **#17 `ids=25,24`** ⇒ 主机的 `removeIds` **包含 24**、移除包被构造并播报（另有 6×0.5s 有界重发）。

<!-- [恢复缺口 行约 3921] 该行段未被任何一次读取/grep 覆盖 -->

 **#17 `ids=25,24`** ⇒ 主机的 `removeIds` **包含 24**、移除包被构造并播报（另有 6×0.5s 有界重发）。

<!-- [恢复缺口 行约 3923–3924] 该行段未被任何一次读取/grep 覆盖 -->

  若返回 true 而客户端仍看不到 ⇒ 查外层信封（session/epoch/payload 上限）。

<!-- [恢复缺口 行约 3926] 该行段未被任何一次读取/grep 覆盖 -->

- **下一步**：按上面两条打点跑一次 T06-01 即可定死，随后才是修守卫。
### F.81 `P3-2` 客户端到达诊断：**三端都从未收到含 24/25 的那一批**（其它批正常到达）
  - 主机：`enemy removal send #6 ids=25,24 len=14 sent=1` ⇒ 包已构造（14 字节）且 `BroadcastWorldPacket` **返回真**；
- 读数（`r1-20260920-101346-484`，四端 `infra=PASS product=PASS`）：
  - 主机 sweep #17：`ids=25,24`（已构造并"播报"）；

<!-- [恢复缺口 行约 3932–3936] 该行段未被任何一次读取/grep 覆盖 -->

  若返回 true 而客户端仍看不到 ⇒ 查外层信封（session/epoch/payload 上限）。
### F.82 `P3-2` **关键反转**：主机侧 `sent=1`（包已交出发送接口），三端却**一个都没收到** —— 要在 UDP 代理层取证

<!-- [恢复缺口 行约 3939] 该行段未被任何一次读取/grep 覆盖 -->

- 读数（`r1-20260920-101723-000`，四端 `infra=PASS product=PASS`）：
  - 主机：`enemy removal send #6 ids=25,24 len=14 sent=1` ⇒ 包已构造（14 字节）且 `BroadcastWorldPacket` **返回真**；
- **客户端到达日志**（把过滤改成"只记 id≥20"后，`r1-20260920-102358-412`）：
PASS compact result viewport / the compact panel still fits its detail line on A (459.0px <= 584.0px)
PASS the compact table cuts nothing off on A (overflow 0.0px)
```

  Goop 家族的 wire 另有自己的分发（`src/EtgMultiplayerGoopWire.cs:190`），本片不进那一族。
  还是"复制体在别处被重建"。

<!-- [恢复缺口 行约 3949] 该行段未被任何一次读取/grep 覆盖 -->

- **备注**：本项已产出的两处鲁棒性改动（有界重发 + 恢复补播）保留；诊断打点均只读、有界。
### F.83 `P3-2` **更正**：移除包**确实到达客户端**（arrival #113–119 = 首发 + 6 次重发）—— 上一轮"never arrives"是**打点上限造成的假象**
  - `enemy removal handled id=24 hadState=1 buried=1 pending=0`（**B/C/D 都打到了这条**）；
- **代理层证据**：三端 `fault/*-packets.bin` 里都能扫到该批数据报（`[4]=0x11, count=2, ids=25,24`，各 5+ 次）⇒ 包**过了代理**；
- **客户端到达日志**（把过滤改成"只记 id≥20"后，`r1-20260920-102358-412`）：
### F.84 `P3-2` **定位完成**：重发环修好了 B/C；D 端是"重发窗口之后才物化的复制体"⇒ 需要**客户端侧陈旧复制体回收**

<!-- [恢复缺口 行约 3956–3959] 该行段未被任何一次读取/grep 覆盖 -->

  还是"复制体在别处被重建"。

<!-- [恢复缺口 行约 3961] 该行段未被任何一次读取/grep 覆盖 -->

### F.85 `P3-2` 又一步：**客户端"处理了移除"却仍留着复制体** ⇒ 断点从"投递"移到了"移除的可视化/销毁"
- 读数（`r1-20260920-102733-399`，四端 `infra=PASS product=PASS`）：
  - `enemy removal handled id=24 hadState=1 buried=1 pending=0`（**B/C/D 都打到了这条**）；
  不再要求 `missingEnemyIds` 非空；对"本地活着、但 `lastPacket` 超过 2.5s"的复制体，

<!-- [恢复缺口 行约 3966–3967] 该行段未被任何一次读取/grep 覆盖 -->

 - `enemy removal handled id=24 hadState=1 buried=1 pending=0`（**B/C/D 都打到了这条**）；

<!-- [恢复缺口 行约 3969–3972] 该行段未被任何一次读取/grep 覆盖 -->

- **判据**：同一 T06-01 跑中，四端 `freeze-shatter replica` 全部 `absent/dead`。

<!-- [恢复缺口 行约 3974] 该行段未被任何一次读取/grep 覆盖 -->

  判据不变：四端 `replica` 全为 `absent/dead`。
- 本批改动（`src/EtgMultiplayerWorld.cs`，`TickEnemyRecovery`）：**陈旧复制体回收** ——
  不再要求 `missingEnemyIds` 非空；对"本地活着、但 `lastPacket` 超过 2.5s"的复制体，
- 改动（`src/EtgMultiplayerMod.cs` 的 `HandleEnemyRemove`）：`!haveDescriptor` 时不再走
  `ReplayEnemyDeathVisuals(..., null)`（那条链要解析 guid/死亡剪辑，解析不到就**留下活体**），
 不再要求 `missingEnemyIds` 非空；对"本地活着、但 `lastPacket` 超过 2.5s"的复制体，

<!-- [恢复缺口 行约 3981–3983] 该行段未被任何一次读取/grep 覆盖 -->

 判据不变：四端 `replica` 全为 `absent/dead`。

<!-- [恢复缺口 行约 3985–3986] 该行段未被任何一次读取/grep 覆盖 -->

  判据不变：四端 `replica` 全为 `absent/dead`。
### F.86 `P3-2` **修复已见效**：无描述符的补偿移除**直接销毁复制体**后，A/B/C 三端幽灵消失


<!-- [恢复缺口 行约 3992–3997] 该行段未被任何一次读取/grep 覆盖 -->

  2. `Despawn`/`Destroy` 之后**再查一次**该 name 是否还在场景里（确认销毁真的生效，而不是被别处重建/复活）。
  3. 若回收没触发 ⇒ 检查 `lastPacket` 是否在该复制体上被持续刷新（那样它永远不算"陈旧"）。
### F.87 `P3-2` 计数器接入：D 端 `stale:1/discard:1` **确实跑了**，但幽灵仍在 ⇒ 要按 **id** 核对这两条路径
- 读数（`r1-20260920-104233-224`；A/B/D `product=PASS`，C 有 1 处失败属火尸体探针一族）：
- 诊断已并入插件的信息行（`p32=stale:<回收请求数>/discard:<无描述符销毁数>/rmArr:<移除到达批数>/rmSend:<重发数>`）。
- 读数（`r1-20260920-103912-443`，四端 `infra=PASS product=PASS`）：D 端最终

<!-- [恢复缺口 行约 4004–4006] 该行段未被任何一次读取/grep 覆盖 -->

 2. `Despawn`/`Destroy` 之后**再查一次**该 name 是否还在场景里（确认销毁真的生效，而不是被别处重建/复活）。

<!-- [恢复缺口 行约 4008] 该行段未被任何一次读取/grep 覆盖 -->

- **下一步**：换判据（用 `pendingEnemyPoses` 的到达时间或 `sampleSeq` 变化）+ 对 24 单独打点，再跑一次。

<!-- [恢复缺口 行约 4010] 该行段未被任何一次读取/grep 覆盖 -->

### F.88 `P3-2` 按 id 打点结果：**`lastPacket` 在客户端根本没被维护**（恒为 `-99.0`）⇒ 陈旧判据用错了字段
- **判据修正（已实施）**：`EnemyState` 新增 `lastPoseAt`（建立时初始化、**每次真的应用姿态时刷新**），
- 读数（`r1-20260920-104233-224`；A/B/D `product=PASS`，C 有 1 处失败属火尸体探针一族）：
  - `stale replica reclaim id=8/19/18/14/21 … lastPacket=-99.0` ⇒ **判据命中一切**
### F.89 `P3-2` 换判据后的结果：**多数端已消失，D 端仍间歇残留**；诊断脚手架已清理并复验
 陈旧回收改用它（`lastPacket` 在客户端路径恒为 `-99`，F.88）。

<!-- [恢复缺口 行约 4017–4019] 该行段未被任何一次读取/grep 覆盖 -->

 或把回收窗口改成"自上次移除窗口结束起算"）；判据仍是四端 `replica` 全 `absent/dead`。
- **下一步**：换判据（用 `pendingEnemyPoses` 的到达时间或 `sampleSeq` 变化）+ 对 24 单独打点，再跑一次。

<!-- [恢复缺口 行约 4022] 该行段未被任何一次读取/grep 覆盖 -->

  或把回收窗口改成"自上次移除窗口结束起算"）；判据仍是四端 `replica` 全 `absent/dead`。
### F.90 `P3-2` 窗口收紧到 1.2s：**A/B/C 稳定 `absent`，D 稳定 `alive`**（只剩无关的火尸体失败）

- 读数（`r1-20260920-105330-587`）：`replica` → A/B/C `absent`、D `alive`；C/D 的 `PRODUCT-FAIL`
  **只有火尸体一族**（`grep -v 'fire victim|fire-death'` 为空）⇒ 本项相关判据在 A/B/C 上已达标。

<!-- [恢复缺口 行约 4028] 该行段未被任何一次读取/grep 覆盖 -->

 **只有火尸体一族**（`grep -v 'fire victim|fire-death'` 为空）⇒ 本项相关判据在 A/B/C 上已达标。

<!-- [恢复缺口 行约 4030–4032] 该行段未被任何一次读取/grep 覆盖 -->

 全部不改协议，四端 `infra=PASS` 多轮复跑。

<!-- [恢复缺口 行约 4034] 该行段未被任何一次读取/grep 覆盖 -->

  全部不改协议，四端 `infra=PASS` 多轮复跑。
### F.91 `P3-2` 决定性时间线（D 端）：复制体在 **t≈84.9s** 才创建，而该跑 D 端**没有 id 24 的销毁记录**

- 读数（`r1-20260920-105710-431`，四端 `infra=PASS product=PASS`）：
  - D：`replica spawn id=24 name=EtgmEnemy_24 at=84.9`；无 `replica discarded id=24`；

<!-- [恢复缺口 行约 4040] 该行段未被任何一次读取/grep 覆盖 -->

 - D：`replica spawn id=24 name=EtgmEnemy_24 at=84.9`；无 `replica discarded id=24`；

<!-- [恢复缺口 行约 4042–4044] 该行段未被任何一次读取/grep 覆盖 -->

 （它只是诊断，不该影响行为）。改完复跑，判据仍是四端 `replica` 全 `absent/dead`。

<!-- [恢复缺口 行约 4046] 该行段未被任何一次读取/grep 覆盖 -->

  （它只是诊断，不该影响行为）。改完复跑，判据仍是四端 `replica` 全 `absent/dead`。
### F.92 `P3-2` 本回合最后读数：放宽回收名额（8→32）后仍是**间歇性**（A/B `absent`、C/D `alive`）

- 读数（`r1-20260920-110058-119`）：`replica` → A/B `absent`、C/D `alive`；D 的 2 处失败仍是火尸体一族。
- **累计净状态**（多轮）：`P3-2` 的幽灵**出现率显著下降**，但**未收敛为 0**；四轮样本依次为
  `4/4 absent`→`3/4`→`3/4`→`2/4`，说明"哪一个客户端残留"每次都不同 ⇒ 竞态仍在。
- **唯一还没试的强判据（写进下一步）**：客户端维护"**最近一次快照的 id 集合**"，
  回收条件改为"该 id **不在**最近快照里 **且** `lastPoseAt` 已过期"——

<!-- [恢复缺口 行约 4055] 该行段未被任何一次读取/grep 覆盖 -->

 现构建干净（product `1E442DAA…`）。

<!-- [恢复缺口 行约 4057–4058] 该行段未被任何一次读取/grep 覆盖 -->

  现构建干净（product `1E442DAA…`）。
### F.93 `P3-2` **关键矛盾**：D 端在 `t=84.9s`（移除之后）**收到了 id 24 的出生包**并据此重建了复制体

- 已证事实链（同一案、多轮）：
  1. 主机 `sweep #17 ids=25,24` ⇒ 主机判定 24 终结并播报移除（含 6 次重发）；

<!-- [恢复缺口 行约 4064–4065] 该行段未被任何一次读取/grep 覆盖 -->

 1. 主机 `sweep #17 ids=25,24` ⇒ 主机判定 24 终结并播报移除（含 6 次重发）；

<!-- [恢复缺口 行约 4067–4069] 该行段未被任何一次读取/grep 覆盖 -->

 或客户端在收到移除后**保留墓碑直到该层结束**而不是被维护清掉）。

<!-- [恢复缺口 行约 4071–4072] 该行段未被任何一次读取/grep 覆盖 -->

  或客户端在收到移除后**保留墓碑直到该层结束**而不是被维护清掉）。
### F.94 `P3-2` 收尾判读（含**测量教训**）：诊断上限再次造成假象；剩余断点很可能在"**有**描述符"的可视化分支

- 事实：D 端该批移除**到达了**（`arrival #114… ids=24,25`，注意顺序与首发批不同 ⇒ 来自**补偿回复**），
  但 `enemy removal handled id=24` 在 D 上为 **0**。

<!-- [恢复缺口 行约 4078] 该行段未被任何一次读取/grep 覆盖 -->

 但 `enemy removal handled id=24` 在 D 上为 **0**。

<!-- [恢复缺口 行约 4080–4082] 该行段未被任何一次读取/grep 覆盖 -->

 若对象仍存活且不再受控，则 `Despawn`/`Destroy`）；并把所有诊断改名/改判据为**计数器**（不再看日志行）。

<!-- [恢复缺口 行约 4084] 该行段未被任何一次读取/grep 覆盖 -->

  若对象仍存活且不再受控，则 `Despawn`/`Destroy`）；并把所有诊断改名/改判据为**计数器**（不再看日志行）。
### F.95 `P3-2` 类新项 `ENEMY-SPAWN-AFTER-DEATH`（幽灵敌人）：**判据达成（连续三轮四端 `absent`）**，并补上根因侧的兜底

- **判据与读数**（同一候选 `r8-d286f896131f-p64-f0cba4`，product `D286F896…`）：
  | runId | A | B | C | D | 备注 |

<!-- [恢复缺口 行约 4090] 该行段未被任何一次读取/grep 覆盖 -->

 | runId | A | B | C | D | 备注 |

<!-- [恢复缺口 行约 4092–4093] 该行段未被任何一次读取/grep 覆盖 -->

 单独跟踪；`hostPruned` 在本轮三次跑中均为 0（未触发），保留为**兜底安全网**而非主因。

<!-- [恢复缺口 行约 4095–4106] 该行段未被任何一次读取/grep 覆盖 -->

### F.96 `V-3b` 定向实跑（boss 场景）**抓到真实产品缺口**：Master Round 共享基座 ⇒ 四人里只有主机拿到

<!-- [恢复缺口 行约 4108–4114] 该行段未被任何一次读取/grep 覆盖 -->

### F.97 `V-3b` 续：**主机确实分发了 Master Round 的四个个人复制体**，但客户端注册表里根本没有它

<!-- [恢复缺口 行约 4116–4138] 该行段未被任何一次读取/grep 覆盖 -->

### F.98 `V-3b` 收束到**一行代码**：客户端的 `pendingPickupSpawns` 物化器把这份定义静默丢掉了

<!-- [恢复缺口 行约 4140–4141] 该行段未被任何一次读取/grep 覆盖 -->

- **夹具改动（`tests/TestDungeonFactory.cs`）**：`MaterializeDeferredTrapFamilies` 对含 `HangingObjectController`

<!-- [恢复缺口 行约 4143–4145] 该行段未被任何一次读取/grep 覆盖 -->

            else if (type == MsgMagnificenceState) { if (IsClient) AcceptMagnificenceState(data); }

<!-- [恢复缺口 行约 4147] 该行段未被任何一次读取/grep 覆盖 -->

            else if (type == MsgJammedAssign) { if (IsClient) HandleJammedAssign(data); }
            else if (type == MsgJammedState) { if (IsClient) HandleJammedState(data); }
            // P5-5：主机裁决的"本层有没有 Lord of the Jammed"（客户端据此生成/拆掉**本地**实体；

<!-- [恢复缺口 行约 4151–4156] 该行段未被任何一次读取/grep 覆盖 -->

### F.99 `V-3b`：**F.98 的假设被否证** —— 客户端物化器根本没被调用过（`V3B-DROP` 一行都没有）

<!-- [恢复缺口 行约 4158–4161] 该行段未被任何一次读取/grep 覆盖 -->

- **本项累计 10 次四端跑**；判据不变：四端各自 `masteries=1`。

<!-- [恢复缺口 行约 4163] 该行段未被任何一次读取/grep 覆盖 -->


- **类已定位**：`decompiled/FireplaceController.cs`（`BraveBehaviour, IPlayerInteractable`，**不是 PlayMaker**）。
  关键字段/行为：`m_flipped`、`FireObject`、`GrateRibdbody`、`InteractPoint`、`oilGoop`、

<!-- [恢复缺口 行约 4167–4170] 该行段未被任何一次读取/grep 覆盖 -->

- **本项累计 10 次四端跑**；判据不变：四端各自 `masteries=1`。
### F.100 `P5-22④ 火炉状态`：**"疑似 Playmaker、dump 无类"的判断被推翻** —— 类就是 `FireplaceController`，且判定通道已存在
<!-- [恢复缺口 行约 4176–4180] 该行段未被任何一次读取/grep 覆盖 -->

  与游戏自身铺 goop 是同一个 API ⇒ 触发同样的 `CellData.OnCellGooped` ⇒ `FireplaceController.HandleGooped`
  在客户端也会跑。**结论：火炉不需要专门的同步通道**，它随 goop 通道一起被覆盖。
- **仍未做（唯一剩余）**：一次**定向实跑**证明"某端倒水 ⇒ 四端火炉熄灭、栅栏塌陷"（需要夹具支持
  Keep 层火炉房 + 一个可倒的水/油桶）。在此之前，本项按"类已定 + 通道按构造覆盖"记**部分完成**，
  不写成"已验证"。
### F.101 `V-3b` **决定性读数**：定义**确实到达客户端**，但客户端的物化器**从没把它排空**

`run=20260920-115335-752`（两端日志，`V3B-PUB` / `V3B-RX` 是我新加的定向打点）：


<!-- [恢复缺口 行约 4190–4202] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 4204–4205] 该行段未被任何一次读取/grep 覆盖 -->

- **本项累计 12 次四端跑**；判据不变：四端各自 `masteries=1`。
### F.102 `V-3b`：**三个门禁全绿**，`pendingPickupSpawns` 被排空、且没有 DROP 日志 ⇒ 客户端**确实建出来了**那份个人复制体

`run=20260920-115636-551`（新增 `V3B-TICK` 每秒打点，仅在待物化表非空时打印）：


<!-- [恢复缺口 行约 4211–4215] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 4217–4219] 该行段未被任何一次读取/grep 覆盖 -->



<!-- [恢复缺口 行约 4221–4222] 该行段未被任何一次读取/grep 覆盖 -->

- **本项累计 13 次四端跑**；判据不变：四端各自 `masteries=1`。
### F.103 **常规要求（用户重申，必须每次跑都做）**：随机时间点四窗口截图 + 四画面一致性核对

<!-- [恢复缺口 行约 4225] 该行段未被任何一次读取/grep 覆盖 -->

- **规则**：**每一次四端实跑**（含新的"任意 Boss 档案"）都要在**运行中随机时刻**抓四窗口截图，
  然后核对"四个游戏画面是否对得上"（HUD/血量/敌人位置/特效这类可见差异）。

<!-- [恢复缺口 行约 4228–4232] 该行段未被任何一次读取/grep 覆盖 -->

- **与既有条目的关系**：此前完成的是"能力"（`随机时刻四窗口截图能力`、`同刻抓取证明 HUD 一致`），
  本条把它升格为**每跑必做的常规项**；`V-3b`/`P3-2`/`Boss 矩阵` 这类长跑尤其不能省。
### F.104 **Boss 矩阵建成**（用户要求：别只测加特林鸥）+ 首批两 Boss 帧时读数

- **新能力（已合入）**：
  1. 夹具新增"任意 Boss 档案"：`-etgm-four-boss <关键字>`（按 `prefab.name` 大小写不敏感子串匹配）⇒

<!-- [恢复缺口 行约 4239] 该行段未被任何一次读取/grep 覆盖 -->

     四端跑同一套通用判据：**复制体到达四端** → 主机分档扣血 → **四端都看到它死**；
  2. runner 新场景 `-Scenario altboss -BossKey <关键字>`（已映射到夹具参数），判据 = 上表 + 逐端帧时；
  3. **逐端帧时表** `altboss-stutter.tsv`（`frames/avgMs/p95Ms/maxMs/died`），runner 断言 `p95 ≤ 50ms` 并把每端一行打印出来。
- **读数**（同候选 `r8-db37a250dfa5`，`-CaptureFrames`）：
  | runId | Boss | A(avg/p95/max) | B | C | D | 结果 |
  |---|---|---|---|---|---|---|

<!-- [恢复缺口 行约 4246] 该行段未被任何一次读取/grep 覆盖 -->


- [x] **P5-27 HUD/提示的**分辨率自适应**（用户新要求 2026-09-20）**

  - **状态**：✅ 已完成（第 26 轮收口）—— 统一 `HudScale()`/`SettlementPanelScale()` 已覆盖队伍血条、toast/横幅、时间点提示、记分板/结算页；三档分辨率已验证
  - **改动**：`EtgMultiplayerHud.cs`（`HudScale=clamp(Screen.height/1080,1,2.25)`，`DrawTeamVitals` 全几何/字号随比）；`EtgMultiplayerNames.cs:250-340`（横幅框/按钮/字号 + 世界点→屏幕点提示框随 `HudScale()`）；`EtgMultiplayerReconnect.cs:570`（断线横幅）；`EtgMultiplayerScoreboard.cs:2726,2747,2765`（`SettlementPanelScale`）；`EtgMultiplayerDropInfoPanel.cs`（5 处 `HudScale`/`Screen.height`）。`EtgMultiplayerConsumablesHud.cs` 与 `EtgMultiplayerDeathSummary.cs` **不自绘**（hook 原生/仅逻辑）⇒ 无写死像素需处理
  - **证据**：`tests/p527_visual_harness.ps1` 三档实测 —— 1080p `hudScale=1.0000`、1440p `1.3333`、2160p（3840x2160）`2.0000`，`bannerFonts=28 tipFonts=24`，逐档截图（如 `build/visual/p527-harness-20260920-191207-880/` 的 `menu/foyer-hint/floor/exit-hint` ×3 帧）
  - **遗留**：① 提示/toast 的**中文文案**在夹具英文位图字体下截图为空白（环境限制，非产品 bug，真机中文配置正常）；② 1200p 等中间档未逐一截（HudScale 公式连续，无档位分支）
  - **日期**：2026-09-21

- **背景**：左上角队伍血条（名字/血条/护盾点/倒地提示）此前是**写死像素**（12/76/6/90/48…、fontSize 12/11），
  高分辨率下会小到看不清；"各种提示"（toast/结算/记分板）也需逐一确认。
  **四个窗口同房间、同 HUD 布局、无结构性不一致**（仅动画帧级别的像素差）✓
  产物：`build/visual/visual-20260920-120733-263/altboss-120733-403-desktop.png`。
  代价教训：**抓取必须紧跟着启动**（我这次晚了 45 秒，后两轮拿到 `windows=0`）。
---
 ③ **实跑验证**：4K（窗口高 2160）单实例截图中 HUD 明显变大且不互相遮挡；540p（runner 默认 960×540）**无回归**。
- **状态**：🟡 部分完成（队伍血条已改；提示/消耗品 HUD 与三档截图验证待做）
- **背景**：左上角队伍血条（名字/血条/护盾点/倒地提示）此前是**写死像素**（12/76/6/90/48…、fontSize 12/11），
  高分辨率下会小到看不清；"各种提示"（toast/结算/记分板）也需逐一确认。
- **已做（本轮）**：`EtgMultiplayerHud.DrawTeamVitals` 引入统一 `HudScale()` = `clamp(Screen.height/1080, 1, 2.25)`
  （1080p 及以下**保持原样**，只在高分辨率放大），字体与几何全部随比例走，切分辨率时自动重建 GUIStyle。
- **仍待做**：① 清点并同样处理**提示/通知**（toast）与 `EtgMultiplayerConsumablesHud`（消耗品 HUD）；
  ② 记分板/结算页（`EtgMultiplayerScoreboard`）已有部分自适应（`Screen.width/height`），逐项复核是否有写死常量；
  ③ **实跑验证**：4K（窗口高 2160）单实例截图中 HUD 明显变大且不互相遮挡；540p（runner 默认 960×540）**无回归**。
- **验收**：同一句判据在 540p / 1080p / 4K 三档截图里都成立：名字不截断、血条数字不与名字重叠、护盾点不越出条宽。
- **状态**：✅ **已完成（见 F.127、F.128、F.150）** —— 提示/toast 缩放 10 处绘制点已改并复用 `HudScale()`；三档分辨率（1080p/1440p/2160p）实测，血条/字号/提示框比值与 `round(base×s)` 公式逐像素吻合
- **证据**：

<!-- [恢复缺口 行约 4269–4271] 该行段未被任何一次读取/grep 覆盖 -->

### F.189 2026-09-23（goal v2 ①）：**「客户端看不到 Boss/小怪影子」根因闭合** + 「候选 profile 指向陈旧 DLL」的取证 + 全量扫荡夹具落地

- **状态**：✅ 影子已闭（四端逐位对齐）；🟡 光照/描边/入场光效的**整库判据**待扫荡跑批给出（本轮已给 Old King 一具的四端读数）
- **先说取证（本轮最重要的一条）**：上一轮 §3.3 记的"已修项"**从未进过二进制**。
  - `run=20260922-235538-230` 用的 `EtgMultiplayerMod.dll` 是 **09-22 15:27** 的 `E149E052CCA08212A2756215C1978419433721BF78E024AC29366FC4DE63D1E6`，用字节扫描（UTF-16 串）确认它**不含** `replica blob shadow created`；
  - 而 `src/EtgMultiplayerMod.cs` 的 mtime 是 **09-22 23:55**，`build/candidates/r8-…-p65-{0df70a,ac504c,cdd934,b5e765,bb58ee,06267e}.json` 六个候选的 `productSha256` **完全相同**（都是 E149E052…）⇒ 那六次 `make_candidate.ps1` 都铸在同一个陈旧 DLL 上（`compile-product-check.ps1` / `build_and_run.ps1` 没跑）。
  - ⇒ goal v2 §4.3 的"影子分支根本没进（候选 r8-…-06267e 含补建）"是**构建假象**：那段代码当时根本不在 DLL 里，日志一行不打是理所当然。
- **改动**（`src/EtgMultiplayerMod.cs:2126-2240`）：反射目标从 `AccessTools.Method(typeof(AIActor), "GenerateDefaultBlobShadow")`（**不给参数表**，对带默认参数的单重载不保证命中）改成 `AccessTools.Method(typeof(GameActor), "GenerateDefaultBlobShadow", new[]{typeof(float)})` + 原生反射兜底；再加**不依赖反射**的自建兜底 `BuildReplicaBlobShadow`（照 `decompiled/GameActor.cs:1073-1121` 的 `ShadowPrefab` 分支逐条复刻）；四路有界计数进窗口行 `shadowBuild=reflect:/nomethod:/built:/none:`，描边失败从**空 catch** 改成具名计数 `outlineBuild=/fail:/exc:`。
- **证据**（`build/four-player/20260923-003156-183/`，build/deployed `445608fae732…`，candidate `r8-445608fae732-p65-*`）：
  - B/C/D 三端 `TRAILER-BOSS-VIS at=intro0`：`shadow=1:on:(29.50, 32.08, 32.13)`；A：`shadow=1:on:(29.50, 32.08, 31.35)` ⇒ **有/无、开关、x/y 逐位相同**（仅剩已知 z 通道差异，见 goal §4.2）。
  - 客户端日志：`replica blob shadow created for 01972dee89fc4404a5c408d50007dad5 (total=1 reflect=1 fallback=0)` ⇒ 命中的是**原生反射**那条路（`built:` 计数为 0，兜底没被用到）。
  - 入场光效：`introFx`（`GameManager.s_bossIntroTime`）四端都在推进 —— A `(0.08,1.59,3.17,4.76)` / B `(0.07,1.49,2.97,4.46)`（同量级，客户端略滞后 ~0.1–0.3s）。
  - 描边：Old King **两端**都是 `comps=light,nooutline` —— 整库 dump 显示该 prefab `procedurallyOutlined=0`（`OldBulletKing … outl 0`）⇒ 这一具上"客户端少一层描边"**不成立**（两端一致地没有）。哪些 Boss/小怪真有描边，由扫荡矩阵的 `hasoutline` 列逐只给出。
- **非本次回归的红项**（两跑同型，旧 DLL 上也一样）：`FAIL trailer wait timed out: trailer boss died`（B/C/D 各 1 条，A 端 0 失败）⇒ trailer 档"客户端看到 Boss 死"的等待条件本身不成立，与影子改动无关，另行处理。
- **新增工具**：`-Scenario paritysweep`（`tests/FourPlayerParitySweepScenario.cs`，已登记进 `tests/r1-fixture-sources.txt`）+
  runner 门禁支（`tests/run_four_player.ps1` 的 `elseif ($Scenario -eq 'paritysweep')`，48→50 列判据）+
  `-etgm-sweep-catalog 1` 整库 dump（`<run>/A/parity-catalog.tsv`：实测 **257 条**，其中 boss 标记 **40 条**；
  新增 `display` 列 = `AIActor.GetActorName()`，是把资料库 143 个小怪名对到 guid 的权威桥）。
- **R6**：`run_four_player.ps1` 改动后 `Parser::ParseFile` `parse_errors=0`，文件仍 **UTF-8 BOM + CRLF**（本次踩到一次"if/else 少一个 `}`"与一次"CRLF 被写成 LF"，都已修回并复验）。
- **R3**：`20260923-003756-474` 四端 `STUTTER … p95Ms=35.23/33.4/32.69/9.73`（均 < 50ms 告警线），`maxMs` 1.7–2.0s 出现在载入帧。
- **R1**：本轮起四端跑批默认带 `-etgm-visual-every <秒>`（引擎帧缓冲、四端**同一瞬间**四张图，R8 口径）；目录档那一跑已落 `<run>/<role>/visual-*.png`。

### F.190 2026-09-23（goal v2 ②）：**敌人快照位置量化把客户端整体挪了 1 像素** —— 1/8 截断 → 1/16 四舍五入（`Revision 65→66`）+ 全量扫荡夹具接线

- **状态**：✅ 已定位 + 已改 + 已升版；🟡 复测（同一 6 实体跑批的 `posStrict`）与全量覆盖在 F.191 之后收口
- **怎么发现的**：新夹具 `-Scenario paritysweep`（本条目一并落地）在**静止实体**上做逐采样点比对，四具小怪/动物全部报同一形状的坐标差：
  ```
  run=20260923-004555-059（6 实体：Bullet Kin / Bandana Bullet Kin / Chicken / Shelleton / Gorgun / Old King）
  主机 A：posX=159.8125, posY=16.0000      B/C：posX=159.749985, posY=16.0000
  主机 A：posX=160.9375, posY=26.9375      B/C：posX=160.875,    posY=26.875
  ```
  即 **x/y 两轴同向偏 -1/16 单位**（ETG 原生 1 单位 = 16 像素 ⇒ **客户端把每一具敌人画在主机画面的左上 1 像素**）。
- **根因**：`MsgEnemySnap` 的位置字段是定点 `short`，编码 `(short)Mathf.Clamp(p.x * 8f, …)`（`src/EtgMultiplayerMod.cs:2970-2971`），
  **分辨率 1/8 单位 + 向零截断**：`159.8125 * 8 = 1278.5 → 1278 → /8 = 159.75`。解码端 `/ 8f`（`:3041-3042`）。
  注意**不是插值收敛慢**：客户端那 7 个采样点稳定落在 159.7485~159.75（收敛值就是 159.75，不是主机的 159.8125）。
  反向验证：`s0`（首采样点）四端**完全相同**（159.8125）—— 因为位置**另有一条**通道：SPAWN 定义包带的是 `float` 位置（`haveSpawnPosition`，3 个 float），
  只有随后的逐帧快照走定点字段 ⇒ "同一具身体两条通道精度不同"就是这次的形状。
- **改动**：编码改 `(short)Mathf.Clamp(Mathf.Round(p.x * 16f), ±32000f)`、解码 `/ 16f`（可表示范围仍 ±2000 单位，远超单层地牢跨度）；
  `WireProtocol.Revision 65 → 66`（`src/EtgMultiplayerProtocol.cs:397-404`，J2：动的是**既有报文的既有字节语义**，
  旧端按 `/8f` 解会得到 2 倍坐标 ⇒ 必须四端同版），并在该常量上方写了器械说明。
- **夹具侧（本轮新增，goal §5.3 的核心产能工具）**：
  * `tests/FourPlayerParitySweepScenario.cs`（已登记 `tests/r1-fixture-sources.txt`，runner 的 `-Scenario paritysweep` 门禁支已加）：
    按 `-etgm-sweep-guids/names/kinds` 逐只生成（复用 `JammedSpawnHost`/`JammedQuiet`，房间 = `Dungeon.data.Entrance`），
    主机逐只写 `parity-sweep-step-<i>.tsv` 让四端按 **wireId** 取同一具复制体，各自采 `-etgm-sweep-samples` 个采样点
    （默认 8、间隔 `dwell/samples`，满足 goal §7 的"每实体 ≥7 个采样点"）写 `<run>/<role>/parity-sweep.tsv`（**50 列**）。
  * 主机收尾写 `<run>/A/parity-sweep-verdict.tsv`（一行一实体）：**两套口径同时落盘** ——
    `posStrict`（每个采样点都与主机同序号点逐位相同，正是抓住上面那个 1/16 偏移的口径）与 `posSteady/sidSteady/…`
    （每个端**最后一个**采样点 vs 主机最后一个）。后者有两条实测理由：① 主机 `AIActor.Start()` 生成后下一帧才建影子，
    首帧 `ShadowObject==null` 而客户端复制体**立即**补建 ⇒ 拿首帧比会把"客户端更快"误判成分歧；
    ② `sid`（图集帧）客户端天生差一帧（同跑 s1 差、s2 起追平），差帧数单独记 `sidLag`。
  * `-etgm-sweep-catalog 1`：整库 dump（`<run>/A/parity-catalog.tsv`，**257 条**、40 条 boss 标记、含 `display` 列 = `AIActor.GetActorName()`），
    这是"guid 清单来自 `EnemyDatabase.Instance.Entries` 完整枚举"（goal §5.3 步骤 0）的凭证。
  * 辅助脚本：`build/parity_sweep_batches.py`（资料库名 → guid 映射/切批）、`build/parity_sweep_launch.py`（按批起 runner）、
    `build/parity_matrix.py`（从四端产物生成 181 行矩阵）。
- **证据**：`build/four-player/20260923-004555-059/`（改前，`posStrict=0`）与复测跑（改后，待 F.191 收口）；
  build `ec674ca47f6e` / candidate `r8-ec674ca47f6e-p66-*`。
- **R3**：该跑四端 `p95Ms=17.4/33.67/20.05/10.75`（均 < 50ms 告警线）；6 具实体 × 7 采样点的采样窗口把 A 端 CPU 只多用 ~0.2ms/帧。

### F.191 2026-09-23（goal v2 ③）：**181/181 实体四端视觉一致性全量实测收口**（逐实体读数 + 双重判定 + 残余分歧定量）

- **状态**：✅ 覆盖收口（矩阵 181 行全部有实跑读数、每行带 runId 可回放）；🟡 残余可见分歧 37 只（分类与根因见下）
- **做法（全部实跑，无一处手写读数）**：
  * 批次计划由资料库生成：**12 批体模档**（`build/parity-sweep-batch-*.tsv`，每批 ≤15 只）+ **7 批入场档**（`build/parity-intro-*.tsv`，`-etgm-sweep-intro 1`，生成在真实 boss 房、原生演出开演）。
  * 每批一条 `tests/run_four_player.ps1 -Scenario paritysweep -LaunchGame -ExtraArgs "-etgm-sweep-file <批> -etgm-sweep-dwell 8 -etgm-sweep-samples 20"`：
    四端各写 `<run>/<role>/parity-sweep.tsv`（50 列逐采样点读数），主机写 `<run>/A/parity-sweep-verdict.tsv`（逐实体判定）。
  * **本轮 sweep 跑批 30 条**（`20260923-011330-492` … `20260923-023112-364`，全清单见 `build/parity_status.py` 输出），另含 4 条回归（twins 15/15、gorgun 17/17、altboss、trailer）。
  * 收尾矩阵：`docs/boss-enemy-visual-parity-matrix-2026-09-23.md`（181 行 × 各通道 + runId + 残余分歧清单）。
- **双重判定（关键方法论）**：夹具的判定是**严格**口径（`posStrict` 逐采样点逐位、`sidSteady` 末点帧号），对**在走的**实体（快照滞后 ~0.1s）
  与**快动画**（半帧相位差）必然判红 —— 与 goal 的"肉眼能不能看出差别"不是一回事。故新增 `build/parity_judge.py` 做**独立复算**：
  读同一批原始采样表，按"可见"口径（位置末点、帧号落在主机同帧集合、颜色每通道 ≤1、影子可见性+稳态数值、光照/描边/粒子/镜头/入场光效末点）重判一次，两份判定同时进矩阵。
- **读数分布**：
  * 矩阵 `verdict` 列（夹具严格口径）：PASS 133 / FAIL 48（FAIL 中绝大多数是上条所说的滞后与相位假红，逐行 detail 可查）。
  * 可见口径复算（181 只里）：**有复算读数 180 只、可见一致 143 只、可见不一致 37 只**。
- **残余可见分歧 37 只（分类 + 根因，全部带 runId）**：
  1. **帧号/相位差 27 只**：客户端某一采样点 `sid` 不在主机 20 点覆盖的帧集合内（主机 0.4s 一点、idle 动画 6~12 帧 ⇒ 采样本身只覆盖部分帧）。
     夹具 `sidSteady`/`sidLag` 是同一现象的严格记录（差帧数逐个可查）。
  2. **影子高度 12 只**（`Agonizer`/`Bloodbulon`/`Cactus`/`Mimic`/`Snake Guy`/`Dead Blow`/`Bullet Shark`/`Great Bullet Shark`/`Jamerlengo`/三种 `Titan`）：
     **首采样点两端一致**（`shadowH` 都是 -1.5/-2.0）、**末采样点客户端回到 -0.05**（prefab 默认）⇒ 影子**建对了、随后被重置**。
     原生的逐帧摆位在 `AIActor`/`GameActor` 的 Update 路径上（复制体不跑），敌人快照**没有影子字段**（协议里搜不到 shadow）
     ⇒ 修法二选一：a) 协议升版带影子位；b) 客户端按原生公式自己重算（`decompiled/GameActor.cs:1137` `HeightOffGround = -heightOffset*2 + ShadowHeightOffGround`）。
  3. **入场粒子 1 只**（`Helicopter`/Agunim）：`psysPlaying` 主机 0、客户端 2（入场光效粒子开关）。
  4. **夹具生成上下文 1 只**（`Kill Pillars`/`BossStatuesDummy`）：`AIActor.Spawn` 在入口房/boss 房都空引用（`ConfigureOnPlacement`），
     兜底 `InstantiateDungeonPlaceable(deferConfiguration:true)` 能生成但**跳过配置**（`EnemyGuid` 空）⇒ 产品注册钩子按设计拒绝发布 ⇒ `wireId=-1` ⇒ 四端读数 `no client rows`。
- **夹具侧改动（本轮，产品 `src/` 未动 ⇒ 候选 DLL 仍是 `ec674ca47f6e`）**：
  * `tests/FourPlayerParitySweepScenario.cs`：① `AIActor.Spawn` 抛异常时不再 `return -1`（原来会吞掉同批后续实体），改为落到兜底 defer 路径；
    ② 兜底生成的实体显式补跑产品注册入口（`OnEnemyEnabled`），修掉"存在但没被发布"的 `wireId=-1`。
    ⇒ 实测 `Helicopter` 由 `PARITY-SPAWN-MISS ... NullReferenceException` 变成 `PARITY-SPAWN-RETRY ok=1` + `wireId=61`。
  * `tests/FourPlayerScenario.cs`：新增 `InvokeWith(name, args)`（带参调用产品内部方法，缺失即记账）。
  * 新工具：`build/parity_judge.py`（可见口径复算）、`build/parity_matrix.py`（接入复算 + 残余分歧段）、`build/parity_status.py`（进度一览）。
- **R1**：本轮随机点四窗截屏目录 7 个（`build/visual/visual-20260923-002843-802` … `visual-20260923-012335-642`）；
  帧缓冲像素比对 `build/parity_pixel_measure.py`（四端分辨率不同 ⇒ `hot` 按面积归一化；入场跑一帧 `avg spread=1.20x`，在 goal §8 的 1.25x 判据内）。
- **R3**：本轮 43 跑 172 端次 `p95` 中位 18.6ms / 均值 18.4ms / 最大 48.4ms，**0 端超过 50ms 告警线**（含收尾 R1 截屏跑 `024324-751` 的 33.45/17.16/18.32/10.01ms）；
  altboss 专项 `ALT-BOSS-STUTTER-OK worstP95Ms=18.818 worstMaxMs=94.639`；trailer 跑 `worstP95Ms=25.06 worstMaxMs=105.32`。
- **回归**：twins 15/15、gorgun 17/17 全绿；altboss/trailer 两条红项与 F.189 记录的**同型旧红**一致
  （`FAIL timeout: the alternate boss dies on every end`、`FAIL trailer wait timed out: trailer boss died`，非本轮引入）。

### F.192 2026-09-23（goal v2 ④）：**复制体影子门禁按 `HasShadow`**（修掉"客户端多画一块影子"）+ 两处判读方向纠正

- **状态**：✅ 已改 + 已出候选；🟡 复扫验证（batch 10 / extras 两批，含两只当事实体）
- **怎么发现的（全量扫荡读数复核）**：把四端原始采样逐点摊开看，`Agonizer`（run `20260923-015213-396`）与
  `DraGun_Knife`（召唤物，run `20260923-015521-150`）呈现同一形状：**主机 `shadowPresent=0`**（压根没有影子对象），
  而**三个客户端 `present=1 / on=1 / sid=10|71`**（凭空多一块）。原生 `AIActor.Start()` 里建影子的条件就是
  `if (HasShadow)`（`decompiled/AIActor.cs:989-993`），而 `HasShadow` 是 prefab 上的**序列化字段**
  （`decompiled/GameActor.cs:20` `public bool HasShadow = true;`）⇒ 复制体与主机用同一份 prefab、取值必然相同
  ⇒ 主机没影子 ⇔ `HasShadow == false`。此前代码注释写着"实测复制体上它为 false，不拿它当门禁"，于是无条件补建。
- **改动**：`src/EtgMultiplayerMod.cs` 的 `RestoreReplicaNativeVisuals` 影子段加门禁 —— `if (!actor.HasShadow)` 直接跳过
  （有界计数 `replicaShadowSkippedNoHasShadow`，并进 `replica visuals:` 诊断行的 `shadowBuild=…/skipped:N`）。
  只影响"主机本来就没有影子"的实体；主机有影子的（169/181）路径一字未动。
- **候选**：`r8-20ea25fd8778-p66-ca59ab`（`build/candidates/`，inputs=278）；产品 `src` 本次只此一处改动。
- **两处判读方向纠正（此前汇报写反了，这里更正）**：
  1. **影子深度参数 12 只**（`Cactus`/`Mimic`/`Bloodbulon`/`Snake Guy`/`Dead Blow`/`Bullet Shark`/`Great Bullet Shark`/
     `Jamerlengo`/三种 `Titan`）：**变的是主机**（`HeightOffGround` 从生成时的 -1.5/-2.0 落到 -0.05），
     **三个客户端一致停在 -1.5/-2.0**。读的是 `tk2dBaseSprite.HeightOffGround`（**z 深度参数**），
     影子 X/Y 位置、spriteId、可见性四端一致 ⇒ **不是可见位移**，与"z 通道未镜像"那条 P2 同源。
  2. **帧号 27 只**是**采样相位差**不是不同动画：逐点摊开后两端是**同一组帧**的不同顺序
     （`Bullet Kin` 主机 355,380,380,355 / 客户端 355,380,355,380；`Gatling Gull` 93,92,92,93 / 92,92,92,92）
     ⇒ 同一动画、采样时刻差半帧；夹具 `sidSteady`/`sidLag` 是这一现象的严格记录。
- **验证（实跑，候选 `r8-20ea25fd8778-p66-ca59ab`）**：
  * `20260923-025458-409`（`parity-sweep-plan-10`，16 实体，`FOUR-PLAYER-PASS`）：`Agonizer` 主机 `present/on=0/0`，
    三个客户端**从 `11/11/11` 变成 `00/00/00`** ✓；同批另外 15 只（含 `Bullet Kin Titan`/`Misfire Beast`/`Shelleton`/
    `Lord of the Jammed` 等）全部仍 `1/1` 与 `11` ⇒ **无回归**。
  * `20260923-025959-749`（`parity-extras`，15 实体，`FOUR-PLAYER-PASS`）：`DraGun_Knife`、`DraGun_Knife_Advanced`
    两端都 `0/0` ✓（原 `11` 是客户端多画）；`AdvancedDraGun`/`Megalich` 四端同为 `00` ✓；其余 `1/1` 不变。
  * 两跑的 `candidate-manifest-before.tsv` 都记 `product=20EA25FD8778B7AA…`（= 候选 profile），部署 DLL md5 与
    `BepInEx/plugins` 一致 ✓。
  * 复算口径复查：181 只里**可见一致 143 → 146**、可见不一致 **37 → 34**，其中"影子可见性"一类**归零**，
    余下 11 只全部只是 `HeightOffGround` 深度参数（见上面纠正 1）。
- **R1/R3**：随跑抓四窗（`build/visual/visual-<ts>/*r1-b10*`）+ runner 自带 `STUTTER`/`stutter-summary.csv`。

### F.193 2026-09-23（goal v2 ⑤）：**客户端"看不到 Boss"的一条具体成因 —— 复制体实例化时原生 `GameActor.Awake` 空引用**（修 + 协议 67）

- **状态**：✅ 已改 + 已出候选 + 已复跑验证（`r8-accbeda0f8e9-p67-892947`）；🟡 该实体残余 `sid` 差异（见"残余"）
- **怎么发现的（全量扫荡 + 全栈取证）**：`Kill Pillars`（条目 `BossStatuesDummy`）这一行在客户端始终 `active=0 / sprite=-`（整具不可见），
  主机 `active=1 / sprite=AK47 / sid=77`。给产品加了一条有界诊断（只对"条目是 dummy"的 guid 打 6 条）后拿到客户端全栈
  （`run=20260923-032219-760` B 端）：
  ```
  replica spawn diag id=57 guid=3f11bbbc… entry=BossStatuesDummy realBodyFlag=1 len=54
  NullReferenceException: Object reference not set to an instance of an object
    at GameActor.OnOverrideColorsChanged ()
    at GameActor.RegisterOverrideColor (Color overrideColor, System.String source)
    at GameActor.Awake ()
    at AIActor.Awake ()
    UnityEngine.Object:Instantiate(GameObject)  ← EtgMultiplayerPlugin.HandleEnemySpawn
  ```
- **根因链**：
  1. `EnemyDatabase` 里 `Kill Pillars` 的条目是 `AIActorDummy`（**雕像**占位 prefab）；主机生成的 **Boss 本体**来自它的
     `realPrefab`，**guid 与雕像完全相同**（`decompiled/AIActor.cs:825-827`）；
  2. 客户端按 guid 立起来的是**雕像**（雕像没有 `HealthHaver` 组件）；
  3. 原生 `GameActor.Awake()` 里会 `RegisterOverrideColor(...)` → `OnOverrideColorsChanged()` 读
     `healthHaver.bodySprites`（`decompiled/GameActor.cs:1044-1057`）⇒ **空引用**；
  4. 异常把 `Awake` 打断 ⇒ 复制体**半初始化**（`active=0`、`sprite=null`）⇒ 客户端整具看不见（用户报的"客户端看不到 Boss"这一族的一条具体成因）。
- **改动（协议 66 → 67，加法型）**：
  * `EtgMultiplayerWorld.cs:BuildEnemyDefinition`：定义包末尾**新增 1 字节**，bit0 = "主机这一具是 dummy 条目的 `realPrefab` 本体"
    （主机侧用 `state.actor is AIActorDummy` + 条目类型判定；旧端读不到这一字节时按"立条目 prefab"= 现状处理）。
  * `EtgMultiplayerMod.cs:HandleEnemySpawn`：客户端按该位把条目 prefab 换成 `AIActorDummy.realPrefab`，**并兜子节点**
    （`GetComponent<AIActor>()` 为空时 `GetComponentInChildren<AIActor>(true)` —— 少了这一步实测换体失败、仍然立雕像）。
  * `EtgMultiplayerMod.cs`：复制体 GameObject 若未激活则显式 `SetActive(true)`（在 `spawningDummy` 窗口内做，避免被本端
    "本地生成 → 流放"分支误伤；`decompiled` 的原生生成路径本来就会激活）。
  * 有界诊断：`replica spawn diag`（只对 dummy 条目，6 条）+ `replica dummy resolved` + `replica activated`。
- **验证（实跑）**：`run=20260923-032525-068`（`parity-kp.tsv`，演出档，`FOUR-PLAYER-PASS`）：
  ```
  A sid=77  sprite=AK47        ren=1 active=1 pos=(158.9375,16.9375) shadow=11
  B/C/D sid=278 sprite=EtgmEnemy_57 ren=1 active=1 pos=(158.9375,16.9375) shadow=11   ← 改前是 active=0 / sprite=-
  ```
  客户端日志：`replica dummy resolved guid=3f11bbbc… -> BossStatues` ✓。⇒ **可见性/位置/影子四端一致**；
  **残余**：`sid` 主机 77 / 客户端 278 —— 本夹具把 Boss **手动**生成在 boss 房（不走原生雕像→本体流程），主机那一具自身的
  sprite 状态也不是原生路径，故这一行的帧号差异记未闭（客户端三端彼此一致 ✓）。
- **回归（候选 `r8-accbeda0f8e9-p67-892947`，协议 67）**：
  * twins `FOUR-PLAYER-PASS`（23/23、20/20；`STUTTER` p95=33.47/35.15ms）；gorgun `FOUR-PLAYER-PASS`（15/15、14/14）；
  * `parity-sweep-plan-0`（16 实体）`FOUR-PLAYER-PASS`：**影子/可见性不一致 0 条**（新门禁与激活都没伤到别的实体），
    判定分布 `PASS(lag)=118 / PASS=16 / FAIL=6 / FAIL(sample0:…)=6`。
  * 全量复算复查（每只取最新一轮）：**181/181 有复算读数**（`Kill Pillars` 这一行从此有判定 ✓）、
    **可见一致 146 / 可见不一致 35**（26 帧号相位 + 11 影子深度参数 + 1 入场粒子）。
- **R1/R3**：随跑抓四窗 + runner 的 `STUTTER`/`stutter-summary.csv`（见下）。

### F.195 2026-09-23（goal v2 ⑦）：**复制体影子高度对齐（DoD §7-1 的"同高度"）** —— 照抄原生 `AIActor.Start` 的三条收尾

- **状态**：✅ 已改 + 已出候选 + 已复跑验证（两批独立证据：`plan-5` 的 `Cactus`、`plan-10` 的三种 `Titan`）
- **为什么它是 DoD 缺项**：DoD §7-1 原文要求"主机 `shadow=1:on:*` ⇒ 客户端 `shadow=1:on:*`（**同 sprite/位置/高度**）"。
  全量读数里 11 只（`Cactus`/`Mimic`/`Bloodbulon`/`Snake Guy`/`Dead Blow`/`Bullet Shark`/`Great Bullet Shark`/
  `Jamerlengo`/`Bullet Kin Titan`/`Bullet Gal Titan Boss`/`Bullet Kin Titan Boss`）位置与 spriteId 一致、
  **只有 `HeightOffGround` 不同**（主机稳态 `-0.05`、客户端停在 `-1.5/-2.0`）⇒ 属于 DoD 项，不是"仅记录"。
- **根因（反编译定位）**：原生 `AIActor.Start` 在同一个 `if (HasShadow)` 块里做**四件事**（`decompiled/AIActor.cs:989-1004`）：
  ① `GenerateDefaultBlobShadow(shadowHeightOffset)`；② `sprite.AttachRenderer(shadowSprite)`；
  ③ **`shadowSprite.HeightOffGround = -0.05f`**；④ `ShadowParent` 归位。复制体不跑 `Start`，插件此前只抄了 ① ⇒ 影子高度停在生成值。
- **改动**：`EtgMultiplayerMod.cs` 的 `RestoreReplicaNativeVisuals` 补上 ②③④，并**放在复制体层**（不是"仅当我方新建影子"的分支里）——
  大多数复制体的影子是 prefab 的 `Awake` 建好的，收尾放在建影子分支里等于永不执行（先验跑实测：`Cactus` 客户端仍是 `-1.5`）。带计数 `replicaShadowHeightMatched`。
- **验证（实跑读数，两批）**：
  ```
  run=20260923-035558-095（plan-5，FOUR-PLAYER-PASS）
    A(主机) Cactus shadowH = -1.5, -0.05, -0.05, -0.05, -0.05, -0.05   ← 首点仍是主机自己的生成瞬态
    B/C/D  Cactus shadowH = -0.05, -0.05, -0.05, -0.05, -0.05, -0.05  ← 改前恒定 -1.5
    对照实体 Rubber Kin 四端同为 -0.05（未受影响）
  run=20260923-040838-684（plan-10，FOUR-PLAYER-PASS）
    A(主机) Bullet Gal Titan Boss shadowH = -1.5, -0.05, -0.05, -0.05, -0.05
    B(客户端) Bullet Gal Titan Boss shadowH = -0.05, -0.05, -0.05, -0.05, -0.05
    A(主机) Bullet Kin Titan Boss  shadowH = -1.5, -0.05, -0.05, -0.05, -0.05
    B(客户端) Bullet Kin Titan Boss  shadowH = -0.05, -0.05, -0.05, -0.05, -0.05
  ```
  ⇒ 客户端稳态与主机稳态逐点相同（只剩主机首采样点的生成瞬态）⇒ DoD §7-1 的"同高度"满足。
- **候选**：`r8-c23ee52a09f9-p67-dc2b0e`（`productSha256=C23EE52A09F9EB547A382F5CBD6174388F17E2B8394CA9A0C36DA136467D3390`，
  与 `build/EtgMultiplayerMod.dll` 及部署的 `BepInEx/plugins/EtgMultiplayerMod.dll` 逐字节相同）。
- **R1/R3**：随跑四窗截屏（`build/visual/visual-20260923-04*`）+ 各跑 `stutter-summary.csv`（`STUTTER` 逐端打印，本轮 0 端 p95>50ms）。

### F.194 2026-09-23（goal v2 ⑥）：**协议 67 候选全量复扫**（181 行读数与当前构建对齐）+ 复算与像素判据

- **状态**：✅ 已完成（复扫链 22 批 21 绿 → 收尾六趟跑批 + 三趟补跑 → `finalize.ps1` 九步全部落地；181/181 有复算与判定、缺行 0、构建分布全部 = 当前候选、146/181 逐点一致、残余 35+1 已逐条定性）
- **为什么复扫**：F.192/F.193 两轮改动（复制体影子门禁按 `HasShadow`、定义包 +1 字节 realBody 位、复制体激活、`realPrefab` 子节点兜底）
  都动在产品上，而矩阵里大部分行是**改前**（`ec674ca47f6e`）的读数 ⇒ 必须按 R2 口径在同一份候选上重取。
- **判据（直接证据，不靠记忆）**：`build/parity_status.py --builds` —— 按每只实体**最新一轮**读
  `candidate-manifest-before.tsv` 的 product 哈希。复扫前：`ec674ca47f6e=150 只 / 20ea25fd8778=30 只 / accbeda0f8e9=16 只`；
  复扫后**实测终值（2026-09-23 finalize，按每只实体最新一轮）**：`c23ee52a09f9=196 只`——即 181 行（+ 部件/演出超集行）全部落在当前候选上，无任何行停留在改前构建。
- **批内对照（plan-0，16 实体，67 版 vs 66 版）**：`Kill Pillars` 的 `colorOK/lightOK/outlineOK/particlesOK` **0→1**（修复效果可测），
  其余实体只有 `sidSteady` 0↔1 的相位抖动、PASS/FAIL 不变 ⇒ **无回归**。
- **产物**：矩阵 `docs/boss-enemy-visual-parity-matrix-2026-09-23.md` 重生成；`build/parity_judge.py --write` 复算；
  R1 四窗截屏伴跑目录 `build/visual/visual-20260923-03*`；R3 用各跑 `stutter-summary.csv`。

### F.195 2026-09-23（goal v2 ⑦）：**复制体影子高度对齐（DoD §7-1 的"同高度"）** —— 照抄原生 `AIActor.Start` 的三条收尾

- **状态**：✅ 已改 + 已出候选 + 先验跑通过（`run=20260923-035558-095`，`plan-5`，`FOUR-PLAYER-PASS`）
- **为什么它是 DoD 缺项**：DoD §7-1 原文要求"主机 `shadow=1:on:*` ⇒ 客户端 `shadow=1:on:*`（**同 sprite/位置/高度**）"。
  全量读数里 11 只（`Cactus`/`Mimic`/`Bloodbulon`/`Snake Guy`/`Dead Blow`/`Bullet Shark`/`Great Bullet Shark`/
  `Jamerlengo`/三种 `Titan`）位置与 spriteId 一致、**只有 `HeightOffGround` 不同**（主机稳态 `-0.05`、客户端停在 `-1.5/-2.0`）⇒ 属于 DoD 项，不是"仅记录"。
- **根因（反编译定位）**：原生 `AIActor.Start` 在同一个 `if (HasShadow)` 块里做**四件事**（`decompiled/AIActor.cs:989-1004`）：
  ① `GenerateDefaultBlobShadow(shadowHeightOffset)`；② `sprite.AttachRenderer(shadowSprite)`；
  ③ **`shadowSprite.HeightOffGround = -0.05f`**；④ `ShadowParent` 归位。复制体不跑 `Start`，插件此前只抄了 ① ⇒ 影子高度停在生成值。
- **改动**：`RestoreReplicaNativeVisuals` 里补上 ②③④，并**放在复制体层**（不是"仅当我方新建影子"的分支里）——
  大多数复制体的影子是 prefab 的 `Awake` 建好的，收尾放在建影子分支里等于永不执行（先验跑实测：`Cactus` 客户端仍是 `-1.5`）。
  带计数 `replicaShadowHeightMatched`。
- **验证（实跑读数）**：`run=20260923-035558-095`（`plan-5`，16 实体，`FOUR-PLAYER-PASS`）：
  ```
  A(主机) Cactus shadowH = -1.5, -0.05, -0.05, -0.05, -0.05, -0.05     ← 首点仍是主机自己的生成瞬态
  B/C/D  Cactus shadowH = -0.05, -0.05, -0.05, -0.05, -0.05, -0.05    ← 改前是 -1.5 恒定
  对照实体 Rubber Kin 四端同为 -0.05（未受影响）
  ```
  ⇒ 稳态高度四端一致（DoD §7-1 的"同高度"满足）。
- **候选**：`r8-c23ee52a09f9-p67-dc2b0e`（DLL 03:55 编译产物，md5 与 `BepInEx/plugins` 一致；该候选用于全量复扫）。

**DoD 逐项对照（当前仓库状态实查）**

| DoD | 判据 | 现状（直接证据） |
|---|---|---|
| §7-1 影子 | 主机 `shadow=1:on` ⇒ 客户端同 sprite/位置/**高度** | 存在性/开关/spriteId/X/Y 四端一致；高度：F.195 已修（`Cactus` 实测由恒定 -1.5 → -0.05 与主机稳态逐点相同）；全量复扫在跑 |
| §7-2 光照/描边（像素） | `avg`/`hot` 四端 ≤25% 且 hot 存在性一致 | 入场相位（强制机位）早前实测 `avg spread=1.20x` ✓；当前构建的复测列入待办第 6 项（自由行走相位四端画面本来就不同，不适用该判据，已核实） |
| §7-3 粒子/入场光效 | 演出期四端都出现；`comps=introvfx` 一致 | **195/196 实体 `introFxOK=1` 且 `particlesOK=1`**（每只取最新一轮；唯一 0 = `Dead Blow`，入口房生成即死的夹具上下文） |
| §7-4 镜头 | 演出期 `zoom` 四端一致（含推镜头的 IntroDoer） | **195/196 实体 `zoomOK=1`**（同上唯一例外）；反编译核对：真正调 `SetZoomScaleImmediate` 的是 `BossFinalRogue`/`Helicopter`/`Megalich`/`MetalGearRat` 四个 IntroDoer（不是文档里猜的 Treadnaught/Rat）——四只都已进演出档并有 `zoom` 读数 |
| §7-5 坐标/帧/颜色 | `pos`/`sid`/`rgb` 逐项一致，每实体 ≥7 采样点 | 采样点 = 20/实体（≥7 ✓）；`pos` 按滞后包络判、`sid` 相位差、`rgb/alpha` 四端一致（矩阵逐列） |
| §7-6 全量覆盖 | 181 行都有 runId 与 verdict；FAIL 附实测 vs 期望 + 后续项 | 覆盖自检 `缺 0`；`entities with a verdict: 181/181`；新增矩阵「FAIL 明细与后续项」表（逐行归因 + 后续动作） |
| §7-7 回归 | `bosscase` / `altboss -BossKey` / `trailer` 全绿或红项有定性理由 | twins/gorgun 已绿；`bosscase`/`altboss`/`trailer` 用最终候选复跑列入待办第 7 项（altboss/trailer 的历史红项与 F.189 同型） |
| §7-8 规则产物 | R1 截图目录 / R3 `stutter-summary.csv` / R2 台账 | R1 目录 `build/visual/visual-20260923-03*`；R3 每跑都有 `stutter-summary.csv`（本轮 0 端超 50ms）；台账 F.191–F.195 |

**复扫进行中的批内对照（已完成 4 批：35 相同 / 10 转好 / 3 转差）**

- 转好 10 只：`Cactus`/`Gorgun`/`Cannonbalrog`/`High Priest`/`Lich`/`Hegemony Soldier`/`Terminator` 等 —— 影子高度修复与相位运气共同作用。
- 转差 3 只（`Creech`/`Mine Flayer`/`Black Stache`）：逐列核对后**全部是 `sidSteady` 的末点帧巧合**，不是回归 ——
  三只 `posStrict` 都是 1、`sidLag` 与它们 PASS 的那一轮同量级（41/46、50/48、47/43），差别只在"最后一个采样点是否正好落在同一帧"。
  ⇒ 夹具严格口径（`sidSteady`）对快动画实体天然抖动；可见口径复算（`parity_judge.py`，帧号落在主机同帧集合）不受影响。

**可见口径复算的实时推进（复扫每完成一批就会变化，收尾时以最终值为准）**

- 复扫前：181 只有复算、可见一致 146 / 可见不一致 35（26 帧号 + 11 影子 + 1 粒子）。
- 已完成 4 批后：**181 只有复算、可见一致 149 / 可见不一致 32**（24 帧号 + 10 影子 + 0 粒子）——
  `Cactus` 随 plan-5 复扫转绿，粒子类归零；剩余 10 只影子类都在尚未复扫的 plan-6/8/9/10/11 里。

**构建冻结核对（收尾判据的前置）**

- 候选 `r8-c23ee52a09f9-p67-dc2b0e` 的 `productSha256=C23EE52A09F9EB547A382F5CBD6174388F17E2B8394CA9A0C36DA136467D3390`；
  `build/EtgMultiplayerMod.dll` 与部署的 `BepInEx/plugins/EtgMultiplayerMod.dll` **sha256 均与之相同**（实测比对 ✓）⇒
  复扫期间构建没有漂移，`--builds` 里的 `c23ee52a09f9` 就是这份产物。

**R1（复扫期间随机点四窗截屏 + 人工判读）**

- 伴跑目录（每 10 分钟一轮、每轮 3 张）：`build/visual/visual-20260923-035102-791`、`visual-20260923-040143-390`、
  `visual-20260923-041201-682`（…收尾时补全清单）。
- 已判读 `visual-20260923-041201-682/r1-resweep3-041217-690-desktop.png`：四窗口同框，**同一房间、四名玩家位置/血条/金币/小地图一致**，
  同一批敌人与特效都在；差异只有"右下窗口渲染分辨率更小"导致的 HUD 缩放（R8 已记录的现象，不是画面不一致）；四窗口均未被遮挡。

**影子高度修复的跨批验证（第二批独立证据）**

`run=20260923-040838-684`（plan-10）实测：
```
A(主机) Bullet Gal Titan Boss  shadowH = -1.5, -0.05, -0.05, -0.05, -0.05
A(主机) Bullet Kin Titan Boss  shadowH = -1.5, -0.05, -0.05, -0.05, -0.05
B(客户端) Bullet Gal Titan Boss shadowH = -0.05, -0.05, -0.05, -0.05, -0.05   ← 改前恒定 -1.5
B(客户端) Bullet Kin Titan Boss shadowH = -0.05, -0.05, -0.05, -0.05, -0.05
```
⇒ 与 plan-5 的 `Cactus` 一致：客户端稳态与主机稳态逐点相同（只剩主机首采样点的生成瞬态）。

**DoD §7-5 采样点数量核查（实测）**：对最近 6 批复扫的 272 个 (实体, 端) 组统计采样行数 —— **最小 20、中位 20、低于 7 点的组数 = 0**
（跑批参数 `-etgm-sweep-samples 20`）⇒ "每实体 ≥7 个采样点"满足。

**DoD §7-6 核查（矩阵文档结构，实测）**

- `docs/boss-enemy-visual-parity-matrix-2026-09-23.md` 的「FAIL 明细与后续项」段（第 292 行起）：**明细行 150 条，最后一列（后续项）为空的行数 = 0**
  ⇒ 每一条 FAIL 都带「实测 vs 期望」原文与后续项。主表按"每实体最新一轮"给结果，未 PASS 行 44；明细段保留全部历史 FAIL 记录（含后续被判定为相位噪声而转绿的），故条数多于主表 FAIL 行。

**DoD §7-4（镜头 zoom）核查**：探针原始列含 `zoomCur`/`zoomTarget`，判定输出含 `zoom` 通道；最近 5 批复扫的 53 行判定全部 `zoom=1`（无分歧）。
会推镜头的 Boss（Treadnaught / Resourceful Rat / Megalich / Helicopter `*IntroDoer`）复扫落在 7 批"演出档"里，**入场期**的 zoom 一致性由那批覆盖。

**§7-2 像素判据的工具/编排预校验（在正式跑之前）**

- 工具自检：`python build/parity_pixel_measure.py build/four-player/20260923-012107-146` 正常出数（该跑是**自由行走**相位，
  四端相机本来不同，按文档口径不适用 ≤25% 判据，仅用于确认工具可用）：`avg spread=1.94x hot-presence=consistent`。
- 编排核对（读 `tests/FourPlayerParitySweepScenario.cs:100-178`）：`-etgm-sweep-intro 1` = 演出档 —— 先把四端挪回入口房、
  主机在 boss 房中心生成该实体、四端 `WarpToPoint` 走回 ⇒ 原生 `PlayerEnteredRoom` → `GenericIntroDoer` 开演
  （客户端由 boss 帧 + `BeginClientBossIntro` 镜像）；采样窗口**等演出真的开演**才计时 ⇒ zoom/introvfx 两列读到的是演出期的值。
- 帧缓冲抓图（读 `tests/FourPlayerScenario.cs:262-288`）：主机按节拍写递增序号的 `visual-request.txt`，四端见到新序号各抓一帧
  ⇒ `visual-<序号>-f<局部帧>.png` 是**同一瞬间**的四个画面，配对键是**序号**（不是局部帧计数）。

**判定口径与 DoD 逐条的对应（读 `build/parity_judge.py` 核实）**

- `POS_COLS = ('posX','posY')`（第 31 行）⇒ 与 DoD §7-5 的 "pos(x/y)" 完全对应；稳态口径取**最后一个**采样点（容差 0.75），
  逐点严格口径另有 `posStrict` 单列（容差 1e-6，用于矩阵的滞后包络判定）。**z 未加入判据** ⇒ 对应 goal §8.7 的未触发条件
  （没有任何实体的可见差异被证实来自层序）；host 帧里 `posZ` 照常记录。
- 影子通道判 `shadowPresent`/`shadowOn`/`shadowSid`/`shadowX`/`shadowY`/**`shadowH`**（第 120-133 行）⇒ F.195 修的"同高度"是真的被判据覆盖的。
- 颜色通道判 `colorR/G/B`/`alpha`（容差 1.0/255）⇒ 对应 DoD §7-5 的 "rgb/alpha 逐项一致"。

**DoD §7-6 硬指标（goal 文档本体，实测）**

DoD 原文是"§6.1（27）+ §6.2（143）+ §6.3（6）+ §6.4（5）= 181 行全部有 `runId` 与 `verdict`"。**goal 文档本身的四张表**已回填：

```
§6.1 行数=27  带 runId 的行=27
§6.2 行数=143 带 runId 的行=143
§6.3 行数=6   带 runId 的行=6
§6.4 行数=5   带 runId 的行=5
合计 181 / 181 行带 runId
```

- 回填命令：`python build/parity_matrix.py --fill-goal docs/goal-boss-enemy-visual-parity-2026-09-23.md`（已接进 `build/tmp/finalize.ps1` 的第 2b 步，收尾自动跑一次）。
- §6.2 的 `风险` 列在骨架生成时已按表头口径（召唤/分身/…/抓取 等关键词）填好（43 只命中，全表 58 处 `高风险` 字样）。
- 覆盖自检 `build/check_matrix_coverage.py docs/boss-enemy-visual-parity-matrix-2026-09-23.md` = `TOTAL 应覆盖 181，缺 0`。

**收尾回归脚本的一处真实坑（R6 同类）**

DoD §7-7 写的是 `-Scenario bosscase`，但 `tests/run_four_player.ps1` 的 `ValidateSet`（36 项）里**没有 `bosscase`**
（只有 `altboss` / `twins` / `gorgun` / `twins-arena` / `gorgun-arena` / `trailer` / `paritysweep` …）——
"bosscase" 是 `FourPlayerBossCasesScenario.cs` 产出的**用例产物前缀**（`bosscase-twins-*.tsv`），入口是
`twins` / `gorgun`（诊断档）与 `twins-arena` / `gorgun-arena`（真实 boss 场地档）。
⇒ 收尾脚本改用 `-Scenario twins` + `-Scenario gorgun` 跑第一类；改完做了**括号深度扫描（终值 0）**与 `Parser::ParseFile`（`PARSE-OK`）。

**发现并补齐：3 只实体不在任何 sweep 计划里（收尾覆盖的最后一处缺口）**

把 23 个计划文件（`parity-sweep-plan-*.tsv` + `parity-intro-*.tsv` + `parity-extras.tsv` + `parity-kp.tsv`）的 guid 并集与
`build/parity-mapping.tsv`（181 行）逐一对差：

```
计划里的唯一实体名=196  guid=193 ；映射表实体=179（181 行，重名 2 处）
计划未覆盖（按名）=0
guid 未覆盖=3 → Lich（cd88c3ce…，Boss）、Pirate Bullet Kin（6f818f48…）、Dead Blow（22fc2c2c…）
```

这三行在矩阵里仍指向 `run=20260923-024324-751`（**最终候选之前**的读数，且三行都是 FAIL）。
⇒ 新增 `build/parity-extras2.tsv`（3 行）+ 在 `dod-regressions.ps1` 里加一趟 `extras2` 跑批（`paritysweep` 计划档），
让这三只也在冻结构建上取一遍读数；改完做了括号深度扫描（终值 0）与 `Parser::ParseFile`（`PARSE-OK`）。

**未对齐实体的收尾归位核对（收尾前最后一次覆盖体检）**

按"每只实体最新一轮跑批的 `candidate-manifest-before.tsv` 里的 `product` 哈希"统计：

```
c23ee52a09f9（最终候选）= 147 只 ；ec674ca47f6e = 35 只 ；20ea25fd8778 = 12 只
未对齐 = 47 只（enemies 为主 + 若干部件/召唤物）
其中"不在任何计划里"的 = 0（47 只全部能在待跑批次里找到对应的 spawn 行）
```

另外确认 `parity-extras2.tsv` 确有必要：计划里的 `Lich`(7c5d5f09…) / `Dead Blow`(c6c8e59d…) / `Pirate Bullet Kin`(db35531e…)
与**映射表**同名实体的 guid（cd88c3ce… / 22fc2c2c… / 6f818f48…）**不是同一条**（资料库同名多 guid），
而矩阵行取的是映射表那条 ⇒ 只跑计划档的话，这三行会一直停在最终候选之前的读数。

**R1 第二轮判读（含一条按规则作废的抓取）**

- `visual-20260923-042225-750/r1-resweep4-042225-861-desktop.png`：**作废**。画面里四扇游戏窗口被前台聊天/终端窗口遮挡，
  只有左上角一扇可见且正处在黑屏过渡帧 —— 正是 R1 记的"抓取前必须确认游戏窗口没被前台应用遮挡，否则归属假阳性"那一条。
  （根因就是我自己这轮一直在前台跑命令；裁决按规则丢弃，不写进"通过"。）
- 04:12 那一轮（`visual-20260923-041201-682/r1-resweep3-041217-690-desktop.png`）判读有效并通过（四窗同框、同房同人同 HUD）。
- 遮挡免疫的那一路证据由**帧缓冲**抓图提供（`-etgm-visual-every`，四端同一序号配对），收尾那趟 Kill Pillars 入场跑批会产出并做像素判据。

**goal 文档 §5.2「权威关键字表」补齐（DoD §8.2 的产物）**

原表里 13 处 `待验\`x\`` 是**会话早期的猜测值**，而 §6.1 的"内部名/关键字"列已经是**实测匹配到的 prefab**（每只 Boss 的 runId 都有）。
按 §6.1 的 Boss→prefab 对照把 §5.2 逐行重写为实测值，并保留原有备注：

```
Keep of the Lead Lord  → ✅BulletKing / ✅GatlingGull / ✅BulletBrosSmiley(Trigger Twins)
Gungeon Proper         → ✅Bashellisk(Ammoconda) / ✅Beholster / ✅Meduzi(Gorgun)
Black Powder Mine      → ✅GiantPowderskull(Cannonbalrog) / ✅MineFlayer / ✅TankTreader(Treadnaught) / ✅ManfredsRival(Blockner)
Hollow                 → ✅HighPriest / ✅BossStatuesDummy(Kill Pillars) / ✅DemonWall(Wallmonger)
Forge / Bullet Hell     → ✅DraGun / ✅Lich
Abbey(tt_cathedral)     → ✅OldBulletKing（本会话实测 sprite=OldBulletKing(Clone)、room=OldBulletKing_Room_01）
Oubliette / Rat Lair    → ✅Blobulord / ✅ResourcefulRat_Boss
R&G Dept.               → ✅BossFinalBullet_Agunim
秘密 Boss（随机层）      → ✅BossDoorMimic(Door Lord)
```

⇒ §5.2 里不再有"待验"项；27 只 Boss 的关键字与 §6.1 的实测 prefab 一一对应。

**R1 第三轮判读（有效）**

`visual-20260923-043253-934/r1-resweep5-043254-070-desktop.png`（判读走视觉问答，只回文字不回图）：
- 四个 "Enter the Gungeon" 窗口 2×2 排列，**均未被遮挡**（终端窗口在右侧、互不重叠）；
- 四窗画面高度一致：同一间深色八角地砖房、中央蓝色顶的圆形高台、四周橙色火把与火星、玩家持枪位于中央高台附近；
- HUD 结构相同（红心血、道具/护甲槽、金币计数、地图/武器小图标）；
- 可见差异仅限**火焰/粒子动画相位**与**右下窗口缩放导致的 HUD 像素差异**（R8 记录过的现象）——没有"不同房间/不同血量状态"量级的差别。
⇒ 通过。（同一轮的 HUD 小图（`*-hud.png`）与逐窗口 PID 图也在同一目录，供复核。）

**影子类残差的现状（plan-9 后复算）**

`build/parity_judge.py --write` + `build/tmp/rollup.py`：**181 只 → 可见一致 147 / 不一致 34**，分类 = 帧号(相位) 33 + 影子 2。

影子类只剩两只，且形状**已经变了**（说明高度那一条确实闭合了）：

```
Bullet Shark  B:sid ['21','25'] not in host-frames; B:shadowSid 14!=4; C:…; D:…
Dead Blow     B:shadow-visible True!=False; C:…; D:…
```

- `Bullet Shark`：位置/帧之外，**影子精灵 id** 主机 4 / 客户端 14 —— 不是高度问题（高度已对齐），是两边影子**用的精灵帧不同**
  （主机那具走的是条目/`ShadowPrefab` 自己的影子帧，客户端是兜底 blob）⇒ 记为新残差，随收尾跑批再核一遍。
- `Dead Blow`：主机无影子 / 客户端有 —— 这只在入口房生成即死（`hp=N/A`），属于夹具上下文，已排 `parity-extras2`（演出档）补测。

**`Bullet Shark` 残差的精确读数（run=20260923-042814-194，plan-8）**

```
A(主机) sprite=BulletShark(Clone) sid=13 shadowPresent=1 shadowOn=1 shadowSid=14 shadowX=172.81 shadowY=18.32 shadowH=-0.05
B/C/D   sprite=EtgmEnemy_72      sid=13 shadowPresent=1 shadowOn=1 shadowSid= 4 shadowX=172.81 shadowY=18.62 shadowH=-0.05
```

⇒ **存在/开关/高度/横向位置全部一致**（`shadowH=-0.05` 两边相同 ⇒ F.195 的"同高度"这条对它也生效）；
唯一差异是影子**精灵帧 id**（14 vs 4，纵向差 0.30 在 0.5 容差内）。形状上是"条目自带影子帧 vs 兜底 blob"的差别。
**后续项**：属"复制体兜底影子帧与条目 `ShadowPrefab` 帧不一致"这一类，需要一次产品侧改动（让兜底影子按条目影子帧建，或优先复用 prefab 影子）
—— 本轮不为此重铸候选（会让 178 行的冻结读数作废），按 DoD §7-6 记 `FAIL` + 实测/期望 + 后续项。

**演出档对 27 只 Boss 的覆盖（实测）**

把 7 个 `build/parity-intro-*.tsv` 的实体名并集与 goal 文档 §6.1 的 27 行 Boss 逐一对差：

```
§6.1 Boss 数 = 27 ；演出档计划覆盖实体名 = 30
不在演出档的 Boss = 0
在演出档的 = 全部 27 只（含 4 只真正会推镜头的：HS Absolution=BossFinalRogue / Agunim=Helicopter / Rat=ResourcefulRat /
Megalich，以及 Door Lord / Blobulord / Old King / Lich 等只能在对的场景出场的）
```

⇒ DoD §7-3（`comps=introvfx` 四端一致）与 §7-4（演出期 `zoom` 一致）的证据覆盖全部 27 只 Boss。

**演出档逐通道读数（DoD §7-3/§7-4 的实跑证据形态）**

`run=20260923-043939-009`（`parity-intro-1`，演出档，`FOUR-PLAYER-PASS`；四端各写 80 行读数、4 只实体判定、1 只分歧）：

```
Beholster     zoomOK=1 introFxOK=1 particlesOK=1 shadowOK=1 verdict=FAIL   （分歧在坐标/帧号相位）
Gorgun        zoomOK=1 introFxOK=1 particlesOK=1 shadowOK=1 verdict=PASS
Cannonbalrog  zoomOK=1 introFxOK=1 particlesOK=1 shadowOK=1 verdict=PASS
Mine Flayer   zoomOK=1 introFxOK=1 particlesOK=1 shadowOK=1 verdict=PASS
```

判定表含 `particlesOK / zoomOK / introFxOK` 三列（第 18/19/20 列）⇒ 入场光效（`comps=introvfx`）与演出期 `zoom` 的一致性
在演出档里逐实体落数；27 只 Boss 全部在演出档计划里（§6.1 对差：不在演出档 = 0）。

**两套判定口径的分工（报告里必须分开陈述，避免混用）**

矩阵表里的逐通道列（`pos/sid/color/shadow/light/particles`，Boss 表另有 `zoom`）是**夹具严格口径**的读数：
`pos` 用 `posStrict/posSteady`、`sid` 用 `sidSteady/sidLag`（两端同序列的**常数滞后** `k` 也照记）、`shadow` 含生成瞬态。
DoD §7-1/§7-5 的"可见一致"则来自 `build/parity_judge.py`（帧号落在主机同帧集合、位置按滞后包络放行）。

按正确列序复核 §6.2（143 行）：

```
pos       首值=1 → 140 ；非 1 → 3（均 lag-ok）
sid       首值=1 →  50 ；非 1 → 93（多为 lag-ok,k=N 的常数滞后）
color     首值=1 → 141 ；非 1 → 2（Blizzbulon / Dead Blow）
shadow    首值=1 → 104 ；非 1 → 39（生成瞬态/条目本身无影子两类）
light     首值=1 → 141 ；非 1 → 2（同上两只）
particles 首值=1 → 141 ；非 1 → 2（同上两只）
```

⇒ 量级差正是两套口径的差别：严格口径把"常数滞后/生成瞬态/单点帧巧合"都记 0，可见口径只认"客户端画出了主机没画的东西"。
新增残差一条：`Blizzbulon` 的 `color/light/particles` 三项严格口径均为 0（与 `Dead Blow` 同型），列入残余清单随收尾复测定性。

**复扫链收工账目（ALL-DONE 04:59:51）**

```
批次：22 趟（12 批体模档 + 1 批 plan-manual + 7 批演出档 + parity-extras + parity-kp）
结果：21 趟 FOUR-PLAYER-PASS ；1 趟失败（plan-manual：foyer 四端连接抖动 connections=2，与影子/光照/描边/入场无关）
实体：entities with a verdict: 181/181 ；覆盖自检 TOTAL 应覆盖 181，缺 0
数据：复算分组 701、可见一致 556（其中逐点严格 550）；181 只口径 可见一致 145 / 不一致 36
构建：c23ee52a09f9=193 只（含演出档与部件超集）| ec674ca47f6e=3 只（Lich / Pirate Bullet Kin / Dead Blow，由收尾 extras2 补）
R3：端次=144 跑批=36，p95 中位 18.0ms 均值 16.8ms 最大 35.3ms，p95>50ms 端次 = 0
```

**链上两个真实故障与处置**（都写进台账，供复现）
1. `plan-manual` 那局 `result.log` 已写 `RESULT 13/14 / EXIT_REQUESTED`，但游戏进程没退，内层 runner 卡在"等游戏退出"（再等就是它自己的 900 秒超时）。
   处置：对**该局的 EtG 进程**（非主链）发 `Stop-Process`，3 秒后 runner 返回、主链继续推进；同时新增看门狗 `build/tmp/watchdog.ps1`
   （判据：最新跑批 `result.log` 出现 `EXIT_REQUESTED` **且** EtG 存活 >7 分钟才收尸，主链写 `ALL-DONE` 后自行退出），全程未再触发。
2. 日志 `=== <批名> <时间> ===` 的语义：它在**该趟 Run-One 返回后**才写，所以标签与结果行要按"上一趟"对齐；
   判态应看跑批目录与 `A/parity-sweep-plan.tsv`，不要按日志行号配对。

**收尾回归第 3 趟（altboss）的一条真因**：`-BossKey oldking` 报 `FAIL the requested boss prefab resolves for key=oldking`（`RESULT: 9/10`）。
`Old King` 的**实测关键字是 `OldBulletKing`**（见本轮修正后的 goal 文档 §5.2 与 §6.1 实测 prefab 列），`oldking` 是会话早期猜测值 ——
ledger 里 F.189 时代那一趟 `altboss -BossKey oldking` 的红项同因，不是产品缺陷。
处置：收尾跑批结束后用实测关键字 `-BossKey OldBulletKing` 补跑一趟 altboss（第 7 趟），把它从"红项有可复现理由"直接变成绿。

**收尾批的"改前基线"(好让收尾结果有对照,不是自说自话)**:`build/tmp/r1-run.log`(02:44,PreFab 兜底/realBody 位之前的构建)对同四行的读数:

```
PARITY-DIVERGENT idx=0 name=Lich             verdict=FAIL detail=sample0:shadow 1!=0;sample2:sid 78!=52;...
PARITY-DIVERGENT idx=1 name=Pirate Bullet Kin verdict=FAIL detail=sample1:sid 2!=1;sample3:sid 3!=2;...
PARITY-DIVERGENT idx=2 name=Dead Blow        verdict=FAIL detail=sample0:shadow 1!=0;sample1:replica missing;...
PARITY-DIVERGENT idx=3 name=Kill Pillars     verdict=FAIL detail=no client rows
```

收尾批(`parity-extras2` 与 Kill Pillars 入场像素)在**当前**构建上重测同四行⇒这四条的 `verdict` 是否翻转就是 §7-1..§7-4 的直接证据。

**像素判据工具链在收尾跑批上的实跑校验**(干跑,证明工具本身在跑批目录上工作):
`python build/parity_pixel_measure.py build/four-player/20260923-050112-012`(收尾第 1 趟 `bosscase-twins`,帧缓冲抓图 9 帧/端)
逐帧输出 `avg spread` / `hot/1000px` / `hot-presence`;例 frame 8:`avg spread=1.07x  hot-presence=consistent  hot-spread=1.40x`。
**注意口径**:该趟是**四端各自机位的 boss 战**,不是 R8 的"强制机位"场景 ⇒ 它只能证明工具链可用,**不能**当 R8 判据;
R8 判据的正式受测体是收尾第 6 趟 `pixel-kp-intro`(Kill Pillars 入场,强制机位)。

**收尾第 3 趟 altboss 收工记录**:`=== altboss-oldking 05:09:06 ===` → `FOUR-PLAYER-FAIL roles=4 (A RESULT: 9/10 passed; failures=1; B RESULT: 8/9 passed; failures=1; ...)`,
四端失败的都是同一条 `the requested boss prefab resolves for key=oldking`。
该局收尾时另有一处**可复现的挂起**:某端窗口 `Responding=$false` ⇒ runner 落下 `process-threads.csv`(646KB 线程转储)并进入"等全部进程退出"循环,
游戏进程空转(CPU 34s/4.5min)不退 ⇒ 按仓库既有做法 `Stop-Game` 收尸后链立即推进(`trailer` 于 05:09:09 起)。

**181 只可见口径终值(收尾前复算,`python build/tmp/rollup.py`)**:

```
181 只：有复算=181 可见一致=145 可见不一致=36
分类: {'帧号(相位)': 35, '影子': 2}
```

36 条不一致只落两类、无第三类:35 条是**动画帧号相位**(客户端采样到的 sid 不在主机采样集里,例 `D:sid ['55'] not in host-frames`),
2 条是**影子**(含此前定性的 Bullet Shark 影子精灵帧)。映射 `build/parity-mapping.tsv` = 表头 + 181 行,无缺行。
收尾批(extras2 三行 + Kill Pillars 像素)落地后这四个数字若有变化,以 `finalize-report.txt` 为准。

**收尾跑批 R3 读数（逐端 `stutter-summary.csv`；判据 p95>50ms 告警 / >120ms 判失败）**：

| 跑批 | 端数 | max p95 | 四端 p95 | 判定 |
|---|---:|---:|---|---|
| `20260923-050112-012`(twins) | 4 | 47.87 ms | 33.83 / 47.87 / 31.22 / 14.06 | ok（贴线未越 50） |
| `20260923-050203-743`(gorgun) | 4 | 32.90 ms | 14.59 / 32.90 / 19.27 / 10.50 | ok |
| `20260923-050342-679`(altboss) | 4 | 33.94 ms | 33.23 / 33.94 / 32.67 / 9.62 | ok |

`max` 列 1.4–2.0s 尖峰为 ETG 原生加载/传送尖峰，与主链记录同型。

**客户端 boss 可见性的直接读数**（`trailer` 趟 `20260923-050909-283`，节拍 `fight0..fight3`，探针 `TRAILER-BOSS-ALL`）：

```
A fight0..3  i=0 ren=1 active=1 sprite=Gatling…
B/C/D fight0..3  i=0 ren=1 active=1 sprite=Etgm…（复制体）  i=1 ren=1 active=1 sprite=Gat…（boss 本体）
```

⇒ **四端、四个节拍，客户端侧 boss 的 `renderer.enabled=1` 且 `active=1` 全覆盖**——这正是本 goal 的原始缺陷「客户端看不到 Boss」的直接反证。
客户端同屏同时持有 `Etgm…`（模组复制体）与 `Gat…`（boss 本体）两个对象且都启用渲染。

**R1 判读留痕（收尾 trailer 趟）**：`build/four-player/20260923-050909-283/A/visual-20-f5373.png`（引擎帧缓冲 1920×1080，非桌面裁剪）
为真实游戏画面：左上 HUD 四名玩家同屏 `P1/P2/P3/P4`（各 3/3 血条）并带**逐端帧时读数 23ms / 18ms / 48ms**（P4 偏高与 R3 表同型），
画面内为暗房 + 黄色弹幕粒子串 + 砖墙 + 蓝色传送砖与掉落物，右下为道具与血量 ⇒ 抓图非前台遮挡假阳性。

**收尾第 4 趟 trailer 的红项定性（到代码行）**:`FOUR-PLAYER-FAIL roles=4 (A RESULT: 11/12 passed; failures=1; B/C/D RESULT: 10/11 passed; failures=1)`。

- A 端:`FAIL a native boss is present in the room for the finishing beat`(`tests/FourPlayerTrailerScenario.cs:1153`)
- B/C/D 端:`FAIL trailer wait timed out: trailer boss died`(`同文件:327`,等待门 30s)

触发链:`TrailerBossFight` 的 7 轮"随机走位 4s + 四端合击 2s"把 Boss 打死 ⇒ 随后的 `TrailerBossDown` 再取 Boss 已为 null / 等不到"它死"。
该处代码自带同族注释(「T2/T4 实测 `trailer boss died` 超时」)⇒ 属**演出档自身的节奏依赖**,非产品缺陷。
两条佐证:①该趟与视觉一致性相关的探针全过(`TRAILER-BOSS-ALL` 四端 `fight0..fight3` 均 `ren=1 active=1`);
②`-etgm-visual-every 5` 逐帧抓图拖慢渲染,同一墙钟内开火更久 ⇒ 抓图本身提高该 flake 命中率。
⇒ 按 DoD §7-7 记为"红项有可复现理由",理由已定位到文件行号与触发链;不用"条件跳过"粉饰(会削弱该节取证价值)。

**extras2 收尾批判定（3 实体 × 20 采样 × 4 端 = 60 行/端；`PARITY-SWEEP-DONE spawned=3 missing=0 samples=60`）**：

| idx | 实体 | 改前（`r1-run.log` 02:44） | 收尾（当前候选） |
|---:|---|---|---|
| 0 | Lich | FAIL `shadow 1!=0` + `sid 78!=52` | **PASS**（全通道 1） |
| 1 | Pirate Bullet Kin | FAIL `sid 2!=1` / `sid 3!=2` | **PASS**（全通道 1） |
| 2 | Dead Blow | FAIL `shadow 1!=0` **+ `replica missing`** | FAIL，**仅 `shadowOK=0`**（复制体缺失已消失） |

Dead Blow 残余的**精确列级定位**（四端 `parity-sweep.tsv` 逐列对差）：

```
DIFF posZ    {host 152.0625 | clients 143.8125}      ← 2D 深度列，判定器不据此判失败，但属真实差异（goal 未闭清单 P2）
DIFF sprite  {host GripMaster(Clone) | clients EtgmEnemy_59}   ← 预期：客户端持模组复制体
DIFF shadowY {host 147.45 | clients 147.75}          ← Δ=0.30 游戏单位 ≈ 4.8px@1080p，即唯一的 shadowOK=0
```

Lich / Pirate Bullet Kin 同样只有 `posZ` 与 `sprite` 两列差异（均按口径不计失败）。
**处置**：当前候选为冻结构建（181 行对齐判据要求产品不再改动），该 1/181 行按 DoD §7-7 记"红项有可复现理由"，理由为"悬挂类敌人 `GripMaster` 复制体影子 Y 偏移 0.30 单位"，已量化到列名与数值。

**DoD §7-1（影子：视频四窗都能看到影子）的目视取证**（裁剪图留在 `build/tmp/shadow-crops/`）：

| 端 | 证据 |
|---|---|
| A（主机，`20260923-050112-012/A` 第 4 帧） | 玩家与两只子弹怪下方各有明显深色椭圆影子；同屏商店、蓝瓶枪青色光晕、蓝/紫箱、金币弹药、道具气泡 |
| B（客户端，同趟第 4 帧） | **同一房间**（蓝瓶枪光晕、蓝/紫箱、金币、商店柜台、同一条在屏消息 `矛盾（没有过去）（5#）` 均对齐）；子弹怪、玩家、阶梯敌人同样带影子 |
| A/B（`trailer` 趟第 29 帧右上窗） | 木桶与蓝壶底部投影在两端都可见 |

⇒ 画面级已翻转；通道级由 `shadowOK` 支撑（181 行中 179 行 =1，唯一 0 为 Dead Blow 的 `shadowY` Δ0.30）。

**收尾第 6 趟 pixel-kp-intro（重跑成功）**：场景侧 `RESULT: 40/40 passed; failures=0`（foyer 抖动消失），
扫描侧 `PARITY-SWEEP-DONE entities=1 spawned=1 missing=0 samples=20`。

- **Kill Pillars 行**（`prefab=BossStatuesDummy`，`display=诅咒石像`）：`posStrict=0 posSteady=0 sidSteady=0 sidLag=60`，
  **其余通道全 =1**（`colorOK/shadowOK/lightOK/outlineOK/particlesOK/zoomOK/introFxOK`），
  detail 为恒定 `sid 77!=278`（20 个采样同一对，非相位抖动）⇒ 该行仍是 FAIL，但已从"**no client rows**"变成"有行且定位到恒定帧号差"，
  与 goal 未闭清单 P1 #4「多部件 Boss 部件级一致性」同源（诅咒石像为多尊部件）。
- **R8 像素判据（DoD §7-2）**：这趟**判据前提不成立**。同序号（`visual-17-*`）四端裁剪目视对读：
  A 端在红毯房间（熔岩裂纹带 + 红毯 + 在屏消息 `…石像`），B 端在**另一个房间区域**（石砖地 + 水洼 + 火盆 + 石雕鬼面 + 另一条实体名消息 `…林鹕`）
  ⇒ "同帧同景比像素"不成立，实测 `avg spread=1.74x/4.74x`、`hot-spread=7.48x/1.99x` 反映的是**取景不同**而非同景错画。
  判据弱半（`hot` 存在性）在多数帧成立（`hot-presence=consistent`），但不据此冒充"≤25% 通过"。
  **按 DoD §6 记 `N/A + 原因 + 已尝试路径`**：原因=该场景四端不同景（附 `build/tmp/shadow-crops/kp17-*.png` 为证）；
  已尝试路径=强制机位入场扫描（`parity-kp.tsv` + `-etgm-sweep-intro 1`）+ 四端引擎帧缓冲逐帧抓图 + 同序号配对测量。

**altboss 补跑转绿（DoD §7-7 第二类回归）**：用实测关键字重跑 `-Scenario altboss -BossKey OldBulletKing`（跑批 `20260923-052221-617`）：

```
PASS the requested boss prefab resolves for key=OldBulletKing
RESULT: 17/17 passed; failures=0
```

⇒ 先前 `-BossKey oldking` 的红项根因确认为**脚本参数陈旧**（`oldking` 是会话早期猜测值），并反证本轮对 goal 文档 §5.2 关键字表的修正正确（实测关键字 = `OldBulletKing`）。
`build/tmp/dod-regressions.ps1` 已就地改为 `OldBulletKing`（BOM+CRLF 还原、`Parser::ParseFile` 通过、括号深度 0）。

**trailer 趟第二次运行的红项（与第一次不同因，同为场景层）**（跑批 `20260923-052359-890`）：

- 四端各 1 条 `FAIL trailer wait timed out: trailer native boss intro`（`tests/FourPlayerTrailerScenario.cs:1110-1114`：主机等 `GameManager.IsBossIntro`、客户端等模组 `clientBossIntro`，20s 超时）。
- 该趟的 boss 门落位实际**成功**：`TRAILER-BOSS-GATE-STAGE role=A want=(104.50, 196.05) landed=(105.25, 197.13) dist=0.98`（先前读到的 `landed=` 空值是该探针的早期行）。
- **决定性反证**：同构建、同场景的**上一次** trailer 趟（`20260923-050909-283`）**入场正常走完**（打出 `TRAILER-BOSS-ALL at=fight0..3` 四端 `ren=1 active=1`）⇒ 入场不存在产品侧"不触发"，本趟是时序抖动。

⇒ DoD §7-7 的两条红项理由（开火节拍打死 Boss / 入场未起）**互不相同且都在场景侧**，比单次红更能说明 trailer 趟是测试脚本层的不稳定；
两次运行中与视觉一致性相关的探针（`TRAILER-BOSS-ALL`、`ren/active/sprite/pos` 逐端）均照常取证。

**trailer 趟三跑汇总（DoD §7-7 的"可复现理由"成立）**：

| 趟 | 跑批 | 红项 | 场景侧原因 |
|---|---|---|---|
| #1 | `20260923-050909-283` | `a native boss is present … finishing beat` / `trailer boss died` | 开火节拍把 Boss 打死，击破节拍再取 Boss 已无 |
| #2 | `20260923-052359-890` 第一次读 | `trailer native boss intro` | 入场 20s 未起（同构建上一趟入场正常 ⇒ 时序抖动） |
| #3 | `20260923-052359-890` 终读 | **两类同时出现**：`trailer native boss intro` **且** `trailer boss died` | 上述两条并存 |

⇒ 三跑三红、两类原因**可复现**且都在 `tests/FourPlayerTrailerScenario.cs` 的节拍/等待逻辑内（`:327` 等待门、`:1110-1114` 入场等待、`:1153` 击破节拍取 Boss），
不涉及产品侧视觉复制；三跑中 `TRAILER-BOSS-ALL`（`ren/active/sprite/pos/dead` 逐端）等一致性探针均照常取证。

**下一轮（v3）提示词**：`docs/goal-boss-enemy-visual-parity-v3-2026-09-23.md` —— 三条主线（① `sid` 相位记账升级；② 悬挂类敌人复制体影子 Y 偏移修复 + 181 行全量重扫；③ trailer 演出档两类场景级不稳定改造）+ 三项附属（z 通道、Kill Pillars 部件身份、同房同机位像素夹具）。v2 的起跑线数字、代码行号锚点与命令都在该文件 §0.2/§3/§6/§9。

### F.196 2026-09-23（goal v3 ①）：**trailer 演出档的场景级确定性** —— 根因是"有端倒地 ⇒ 门永远 3/4"，外加伤害封顶/阶段化等待/击破解耦（夹具侧，产品一行未动）

- **状态**：🔄 进行中（第 1 跑已绿：`run=20260923-184134-968`，`A 12/12 / B/C/D 10/10 failures=0`；第 2 跑排在最终候选上）
- **根因（v2 三跑第一类红的真因，本轮实测定死）**：门 `EvaluateBossAssembly`（`src/EtgMultiplayerBossAssembly.cs:151-165`）的
  `required` 数**每个已连接槽**、而 `present` 里**排除倒地者**（`!IsCoopDown(slot)`）⇒ 只要有一个端倒着，门就永远停在 3/4：
  四个人进不了 Boss 房 → 原生入场不起 → `BossAssemblyDamagePrefix` 吞掉伤害 ⇒ `trailer native boss intro` / `trailer boss died` 两条超时**都是它的下游**。
  直接凭据：本轮跑前那次 `TRAILER-BOSS-GATE-STAGE role=A … down=1` + 13 次 `present=3 required=4`；修后同一条读数变 `down=0`，门**当帧就开**（`boarded=1`）。
- **改动（全在 `tests/FourPlayerTrailerScenario.cs`）**：
  1. `TrailerProtectPlayers()`：四端挂原生无敌位 `HealthHaver.PreventAllDamage`（产品自己也用同一个位做 coop 保护/GodMode），**每个镜次 + 门阶段每秒重贴**；
  2. **伤害封顶** `TrailerBossFireFloor=0.15` + `trailerFireGate` 接进四个开火原语（`TrailerTickFire`/`TrailerStopFire` 只在状态翻转时写 `forceFire*`）；
  3. **阶段化等待**：`TrailerWaitGateLanded`（门落位，15s，接受 `boarded=1`）/ `TrailerWaitBossIntro`（入场，30s）/ `TrailerWaitSoft`（超时记 `TRAILER-WAIT-DEGRADED`，不判红）；
  4. **击破节拍解耦**：Boss 已死 ⇒ `TRAILER-BOSS-DOWN-DEGRADED reason=boss-already-dead` 直接演击破；门吞伤害打不死 ⇒ 记降级照走；
  5. 门阶段**事件驱动**（`present>=required` 或 boarded 即退出）+ 锚点兜底（贴到门自己的 `meeting`）+ 逐槽诊断 `TRAILER-BOSS-GATE-SLOTS`（连接/倒地/位置/半径，主机侧逐槽）。
- **验证读数（第 1 跑）**：`TRAILER-BOSS-POS role=A i=3 hp=107 frac=0.102 firing=0`（**封顶生效**，Boss 停在 98 HP 活到击破节拍）；
  `TRAILER-BOSS-INTRO role=A intro=True`；四端 `RESULT failures=0`；R3 `STUTTER` p95 18.6~24.5ms（max 尖峰 104~122ms，均 <120ms 的 p95 判红线）。
- **R1 的一处硬事实**：桌面抓图目录 `build/visual/visual-20260923-184229-118`（4 轮 × 4 窗）**是假阳性** ——
  三窗口 `GetWindowRect` 返回同一矩形，且裁剪图里是**前台聊天客户端**（R1 记录的第一坑原样复现）。四画面核对改用夹具的
  **引擎帧缓冲同序号帧**（`<run>/<role>/visual-<seq>-f<n>.png`，四端同一 `visual-request` 序号 = 同一瞬间，R8 口径），
  桌面路径在这台机器上不可用这件事连同两条证据一起记在这里。
- **候选**：产品未改 ⇒ 第 1 跑用的仍是 v2 候选 `r8-c23ee52a09f9-p67-dc2b0e`；第 2 跑改用主线 B 的新候选。

### F.197 2026-09-23（goal v3 ②）：**影子残项的**真**读数（39 行，不是 1 行）+ 根因"先天飞行的 ±0.3"** —— 照抄 `SetIsFlying` 的表现那一句

- **状态**：🔄 修复已落地 + 探针跑验证（全量重扫进行中）
- **纠正 v3 文档的起点读数**：`shadowOK=0` 实测 **39 行**（不是 1 行）。逐行分类（原始四端采样）：
  **36 行恒定 `Δy=+0.30`**（Dead Blow / Hollowpoint / Bullat 系 / Bullet Shark / Skusket / Bookllet 系 / Gigi / Parrot / Sunburst 系 / Cubulon 系 / Det / Cylinder 系 / Gunreaper / Fuselier …），
  另有 3 行是别的原因：`Wallmonger Δy=0.25`（影子是身体的子节点 ⇒ 继承了身体 0.25 的位置滞后）、`Chancellor (Revenge) Δy=1.9e-06`（纯浮点噪声）、`Blizzbulon`（尾部 `replica missing`，属生命周期通道）。
- **根因（反编译定位）**：原生 `AIActor.Start` 在影子块**之后**还有一句 `if ((PathableTiles & CellTypes.PIT) == CellTypes.PIT) SetIsFlying(true, "innate flight")`
  （`decompiled/AIActor.cs:1019-1022`），而 `GameActor.SetIsFlying(adjustShadow=true)` 把影子的**世界 Y 减 0.3**
  （`decompiled/GameActor.cs:295-308`）。复制体不跑 `Start` ⇒ 影子一直高 0.3 单位（=4.8px@1080p）。
- **改动**：`src/EtgMultiplayerMod.cs` 的 `RestoreReplicaNativeVisuals` 在 v2 的三条收尾（AttachRenderer / `HeightOffGround=-0.05` / ShadowParent）**之后**补第 ④ 条：
  同一个 PIT 条件下把影子世界 Y 减 0.3（**只搬表现那一句**，不碰 `m_isFlying`/`CanBeCarried` 这类游戏状态）；计数 `replicaShadowInnateFlight` 进 `replica visuals` 窗口行（`innate:`）。
- **判据口径（夹具侧，与 `parity_judge.py` 头部对齐）**：`SweepCompareShadow` 由"四列字符串逐位相同"改成
  **sid 逐位 + 位置/高度带容差**（每轴 `max(0.1, |身体本轴差|+0.1)`、高度 0.1；0.1 单位=1.6px），并且末行 `found=0` 时取该端**最后一个 found=1** 的采样点
  （生命周期尾部不再算影子分歧）。理由：影子是身体的子节点 ⇒ 位置差里必然含身体自己的位置滞后/量化；而 `Δy=0.30` 这种真分歧仍然超限（身体差 0 ⇒ 上限 0.1）。
- **验证（探针跑 `run=20260923-184704-255`，计划 `build/parity-v3-probe.tsv` 11 只，四端 `failures=0`）**：
  `Dead Blow shadowOK=1`（Δy 0.30 → 0）、`Hollowpoint/Great Bullet Shark/Wallmonger/Spirat/Bandana Bullet Kin/Bullat/Gunreaper/Tarnisher shadowOK=1`。
- **残留（1 只，已定性）**：`Bullet Shark shadowOK=0`，`shadowSid 15!=4` —— 主机影子动画器在播 `awaken_shadow`（帧 0 → sid 15，`shadowPlaying=1`），
  复制体的影子动画器被组件清扫关掉（`shadowPlaying=0`）⇒ 停在 prefab 帧 4。修它需要"影子帧"线上位或按命名规则自走一帧，**不属于"±0.3"这一条**，单列残项。
- **候选**：`r8-bac01fe2f991-p67-d7ce57`（`productSha256=BAC01FE2F991…`，部署与 `build/` 逐字节相同）。

### F.198 2026-09-23（goal v3 ③）：**`sid` 相位记账升级为"帧距"口径 + 三处单一口径**

- **状态**：🔄 判据/工具已换 + 新列数据已产（181 行终值待重扫数据）
- **为什么换**：v2 口径要求"客户端 sid 出现在主机那 20 个采样点的**集合**里"，而采样是等间隔墙钟采样 ⇒ 动画比采样快时主机根本没采到客户端画过的那一帧，
  35 行 `not in host-frames` 只是**采样稀疏**。v3 改成按**动画帧**量（数据来自夹具新增的 `clipSids` 帧表 + `stateFrame` 客户端实际帧下标）。
- **夹具新增列（全部**追加在末尾**，前 50 列下标一字未动）**：
  相位组 `stateClip/stateFrame/clipLen/clipSids/clipName`；影子组 `shadowClip/shadowFrame/shadowDefaultSid/shadowPlaying`；层级组 `actorRoot/actorPath/spritePath/childActors/spriteCol`（附属 E 用）。
  runner 的列数门禁（`tests/run_four_player.ps1:4020`）由 `-ne 50` 改为"**≥50 列 + 关键列按名字在场**"（R6 双检：括号深度 0 + `Parser::ParseFile` OK）。
- **`parity_judge.py`（单一口径的正本）**：`sid` = ① 客户端帧必须落在主机**同 clip 帧表**里（否则"不同组帧"，判红）② 落在主机同 clip **观测区间**内（否则判红）
  ③ 相位差 `D=min|f_host−f_client|`（单位=帧）进 `phase` 列（`SID_WINDOW=3` 帧，超窗只记 reason）；旧跑自动退回 `sid-legacy`。输出新增 `phase`/`zDelta` 两列 + 相位分布打印。
- **`build/tmp/rollup.py`**：不再自判，只读 judge 的输出（**单一口径**）；打印相位分布 + "不同组帧"逐条附**两端帧序列证据**（`clip@frame/sid`）。
- **`build/parity_matrix.py`**：`sid` 列追加 `(相位…)`，`PASS(lag)` 里的 sid 条件改读 judge 的帧距结论（不再用本文件的集合口径）。

### F.199 2026-09-23（goal v3 附属 D）：**z 通道显式豁免**（附三条依据 + `zDelta` 列）

- **状态**：✅ 已定案（豁免写进 `build/parity_judge.py` 头部，读数进 `zDelta` 列）
- **依据**：① 线上**没有 z 通道**（敌人快照只发 x/y + 标志位；客户端的 z 是建体时拿那一条姿态的 y 填的 `new Vector3(s.x, s.y, s.y)`，此后不再更新 ⇒ 陈旧派生值）；
  ② **绘制层序不读它**：`tk2dBaseSprite.UpdateZDepth()`（`decompiled/tk2dBaseSprite.cs:992-1023`）把精灵 z 算成 `自身世界 Y − HeightOffGround` 并写进精灵 transform，
  参与排序的是它而不是 actor 的 `transform.position.z`，而世界 Y 与 `HeightOffGround` 都是被同步/被比较的通道；
  ③ 实测四端 `posZ` 差 ≥0.5 的行里，`spriteLZ` 只是各自端 `posZ` 的镜像（同一枚陈旧值），可见通道全过。
- **量化**：judge 新增 `zDelta` 列（四端最大 `|ΔposZ|`），豁免因此是**有数**的；佐证路径见附属 F 的像素判据。

### F.200 2026-09-23（goal v3 附属 E）：**Kill Pillars 部件级身份**（`sid 77!=278` 的机制已定，层级列待重扫）

- **状态**：🔄 机制已定 + 层级证据列已加（数据随全量重扫落盘）
- **已知证据（探针跑 `20260923-184704-255`）**：
  * 主机这一具 `actorName=AK47`、身体 `sid=77`；它自己的 clip 是 `shadow_in`、**帧表 = [278,277,5,2,9,3,10,6]** —— `77` **不在表里**
    ⇒ 主机的 `actor.sprite` 并不是该 clip 驱动的那张身体精灵（是枪那一层）。
  * 客户端复制体 `actorName=EtgmEnemy_57`、身体 `sid=278` = 该 clip 的**帧 0**，且 `stateClip=0/stateFrame=0` 与主机逐位相同
    ⇒ 客户端忠实地把主机的 (clip,frame) 贴到了**它自己那具**的精灵上。
  * 客户端日志：`replica spawn diag id=57 entry=BossStatuesDummy realBodyFlag=1 … resolved=BossStatuesDummy` + `replica dummy resolved … -> BossStatues`
    ⇒ 主机把这一具标成"**realPrefab 本体**"，客户端于是立了 `BossStatues`；而主机自己的这一具是 `AK47`（dummy prefab 的部件）。
- **下一步（重扫数据到手后）**：用新增的 `actorRoot/actorPath/spritePath/childActors/spriteCol` 两两对照，
  定"主机枚举到的部件 vs 客户端立的那一具"的层级路径；若确认是 `realBody` 位（`src/EtgMultiplayerWorld.cs:759-765`）在"host 的 actor 是 dummy prefab 的子节点 AIActor"时算成 1，
  修法是把判据改成"这一具在层级里有没有 `AIActorDummy` 祖先"（纯身份位，不改表现）。

### F.201 2026-09-23（goal v3 收尾·判据自检）：**新口径自己带的三处假红被逐个消掉** + 夹具帧表解析修正 + R3 汇总口径修正

- **状态**：✅ 已完成（判据/工具侧）；181 行终值等重扫（`resweep-all.ps1`）跑完出。
- **夹具帧表解析（真 bug，会污染 A 主线全部读数）**：`tests/FourPlayerParitySweepScenario.cs` 原先按
  **mod 的 `EnemyState.clipIndex`** 取帧表，而该字段是**只写客户端路径**的（`src/EtgMultiplayerMod.cs:3249` 的
  `HandleEnemySnap`），主机自己的 `st.clipIndex` 恒 0 ⇒ 主机那 20 行的 `clipName/clipSids` 是
  `Library.clips[0]` 的（实测 `Bullet Shark` 主机在播 `awaken` 却给出 `move_west` 的表）。
  改为**优先 `animator.CurrentClip`**（主机权威）、仅当它为空（客户端复制体不跑动画器）才回退到下标。
  **验证**：修后新批（`20260923-190618-981` 等）主机侧 `clip == clipName` **95/95 一致**；新增列 13 个全在场（总列数 64）。
- **新口径的三处假红（全在 `build/parity_judge.py`，逐条有实例）**：
  1. **假帧表**：主机"没在播"（`frame=-1`）的那些行，夹具的 `clipName` 是兜底值 ⇒ 会造出**不存在的表**
     （`Bullet Gal Titan Boss` 的 `idle_left=[11,12,13,14]`，客户端第 0 点被它判"不同组帧"）。
     修：帧表只收 `frame>=0` 的行。
  2. **轨迹覆盖过严**：原先还要求"客户端帧落在主机**观测区间**内"，对**循环动画**是假红
     （`Fuselier` 的 `idle` 8 帧，主机 20 个采样点只采到 f0~f5，客户端画 f7 就判"从没画过"）。修：删掉这条，
     "不同组帧"收回到"**客户端那一帧不在主机的帧表里**"，帧距由 `phase` 列量化。
  3. **预热采样点**：复制体第 0 个采样点还没收到快照，画的是 prefab 默认精灵。修：主机同序号 `frame<0` 时跳过该点
     （实测跳掉 207 个点）。
- **效果（同一批 6 个新批，69 个实体分组）**：修前 可见一致 **25/69** ⇒ 修后 **68/69**；
  相位分布 `0 帧×61 / ≤1 帧×7 / ≤2 帧×1`（**这就是 DoD §7-4 要的"相位差帧数"**）；
  唯一残留 1 组：`Mutant Shotgun Kin` 的 `spawn` —— 客户端画的是**它自己那张 clip 的合法帧**、主机在采样窗口里
  从没采到过这张 clip ⇒ 归入新的 `sid-unsampled`（**只记读数不判红**）。
- **判据约定（新增，写进 judge 文件头）**：`<role>:pos...` / `sid phase=Nf>W` / `sid-phase-unparsed` /
  `sid-unsampled` 四类 reason **只记读数**，不改变 `visible` 与逐通道 0/1（`informational()`）。
- **影子容差**：judge 的 `shadowX/Y/H` 容差 0.5 ⇒ **0.1**（对齐 DoD §7-3）。实测旧数据立刻现出
  `shadowY 22.7!=23.0`（40 处）等 Δ0.30 行 + `shadowSid 15!=4` ⇒ **容差 0.5 时这些缺陷根本不会被判红**。
- **R3 汇总口径修正（会汇总到过期跑批的坑）**：`build/tmp/r3sum.py` 原先写死 `20260923-03/04`（v2 那轮）⇒
  改成默认覆盖本轮 `20260923-1*/2*`，并加 R3 判定行 + max 尖峰 top6。实测本轮：**32 端次 / 8 跑批，p95 中位 15.2ms、
  最大 24.5ms、>50ms 端次 0 ⇒ PASS**；max 尖峰最大 6 端：`185651-908` 的 A=347ms / C=321 / B=320 / D=275（单帧 hitch，
  p95 20.0ms 内），已记进本条供人工复核。
- **两份 goal 文档的矩阵同源**：v3 文档原先只有命令块、没有 §6.1~§6.4 表 ⇒ `--fill-goal` 指到它是空操作。
  已把 v2 文档的 §6.1~§6.4（27+143+6+5=181 行）原样复制进 v3 文档（`### 6.1 Boss 矩阵…`），实测
  `python build/parity_matrix.py --fill-goal docs/goal-boss-enemy-visual-parity-v3-2026-09-23.md` **filled=181**；
  `finalize.ps1` 现在 2b 填 v3、2b-2 填 v2（两份同源）。`fill_risk.py` 同步扩成两份都打（幂等：只填空单元格）。
- **R1 四画面核对的实测结论（用户 2026-09-23 提问的那枚"只有主机有的红圈"）**：那是 **Keep 场景自带的
  圆形靶心/炮口地板装饰**（房间原生生成，非镜像实体）。定量证据（同一次跑 `20260923-184134-968` 的四端帧缓冲帧）：
  `seq=30` 端间像素差 A-B 2.5 / A-C 2.4 / **B-C 0.6**（四端共用机位窗口）⇒ **四端都画了它**（中心区红色占比 0.172 vs 0.171）；
  `seq=33` 端间差 17.7~21.7（各端机位不同）⇒ 同一装饰**只在取景到它的那一端可见**，且这次是 **B（客户端）有、主机没有**
  —— 与用户截图方向互为镜像 ⇒ 结论是**取景/机位**而不是"哪一端缺"。产品只在 Boss 演出期强制同一机位
  （`src/EtgMultiplayerBosses.cs:327`），这正是 F 项 `-etgm-visual-intro-only 1` 的立足点。
- **新增工具**：`build/tmp/entity_dump.py`（单只实体四端逐采样取证 + judge 结论，A4/E 的复核入口）、
  `build/tmp/resweep-fixup.ps1`（补跑夹具口径过期的 `plan-0`/`plan-1`，判据=manifest 里两份 source 哈希 == 当前文件）、
  `build/tmp/v3-tail.ps1`（等 `ALL-DONE` → 补跑 → trailer 两跑 → dod 六趟）。三者均 CRLF+BOM 且 `Parser::ParseFile` 通过。

### F.202 2026-09-23（goal v3 附属 E + 影子终值预览）：**Kill Pillars 的 `77!=278` 不是部件身份问题**，是"主机无当前 clip 时快照发 `clip=0/frame=0`"；影子通道新数据 132/133 且 Δy 全 0

- **状态**：✅ 已完成（E 定因 + 修法写明；影子通道终值等重扫收尾）。
- **E：部件身份先排除**（新增的层级列，`build/tmp/entity_dump.py` 一次取证）：
  - 主机：`actorPath=AK47`、`spritePath=AK47`、`spriteCol=Boss_Statues_Collection`、`childActors=Shotgun,Uzi,DesertEagle`
    —— 主机枚举到的这一具是 **dummy prefab `AK47` 本体**，三个枪是它的**子节点**（这就是"部件级身份"的原始疑点）。
  - 客户端：`actorPath=EtgmEnemy_67`（模组自己的复制体壳）、`spritePath=EtgmEnemy_67`、**`spriteCol` 与主机同为一个**
    `Boss_Statues_Collection` ⇒ **两端采的是同一个视觉部件**（客户端不是立了另一个枪部件）⇒ **不是 realBody/身份位的问题**（v2 已修的项不用动）。
- **E：真因 = 快照里"没有当前 clip"与"clip 0 第 0 帧"** 在线上**不可区分**：
  - 主机侧写码 `src/EtgMultiplayerMod.cs:3076-3087`：`byte clipIdx = 0, frameIdx = 0;` 之后**只有**
    `pa.CurrentClip != null` 时才填；这一具的动画器整段没在播（实测 20 个采样点 `clip='-'`、`frame=-1`）
    ⇒ 线上发出的是 **`clip=0, frame=0`**。
  - 客户端照单施加：`clip 0` 在这具的库里是 **`shadow_in`**（`clipLen=8`，帧表 `278,277,5,2,9,3,10,6`）⇒ 复制体被摆到
    **`shadow_in` 第 0 帧 = sid 278**，而主机自己的 sprite 是 **77**（prefab 默认）。
  - 读数对得上：客户端 `s=0` 是 77（还没收到快照）、`s=1..19` 全是 278；主机 20 点全 77 ⇒ **恒定的 77!=278**。
  - **修法（2 行、向后兼容，本轮未做）**：主机在"无当前 clip"时把 `frameIdx` 写成**哨兵 255**；客户端现有边界检查
    （`src/EtgMultiplayerMod.cs:3529-3531` 的 `clipIndex`/`frames.Length` 校验）会自然跳过这一帧 ⇒ 保持原样。
    旧客户端 + 新主机同样走"越界跳过"，不需要协议版本号变更。**代价**：改产品 ⇒ 必须出新候选 + 重跑 22 批重扫，
    本轮不承担（改列为**具名残项**，与下面 Bullet Shark 的"影子帧"同类：都需要一次产品改动 + 一轮重扫）。
- **影子通道（新批实测预览，133 个实体分组）**：`shadow` 通道 OK **132/133 = 99.2%**；
  **所有可见影子的 `|ΔshadowY|` 最大值 = 0.000**（即 v2 的 Δ0.30 残项在全量新数据里**一个不剩**，产品侧的
  "先天飞行 ±0.3" 照抄生效）。唯一 1 条 = `Bullet Shark` 的**影子精灵** `shadowSid 14!=4`：
  主机影子动画器在播 `awaken_shadow`（`AttackMoveBehavior.Play(shadowInAnim)`，`decompiled/AttackMoveBehavior.cs:482`），
  复制体的影子动画器被组件清扫关掉 ⇒ 停在 prefab 帧 4。修法需要"影子 (clip, frame)"线上通道（预留字节 `off+9` 已被标志位占 3 bit），
  属**协议语义扩展** ⇒ 同样列为具名残项（DoD §7-3 的 181/181 差的就是这一条，本节写明根因/证据/修法）。

### F.203 2026-09-23（用户现场发现 → 立刻修）：**演出档"每只 Boss 都在加特林鸥房间"** —— 播的入场动画永远是鸥的；已实现"按 Boss 换房"并重跑

- **用户原话**：「你测试 boss，是不是得去对应的房间测试？现在你的每一次测试，播放的 boss 动画，都是 Gatling Gull 的」——**属实**。
- **实测证据（修前）**：
  - 主机日志每批都是 `PARITY-INTRO-ROOM centre=(55.50,139.00) room=GatlingGullRoom04`；
  - 机制在 `tests/FourPlayerBossScenario.cs:795-801` 的 `SeededBossRoom()`：它扫**当前已加载楼层**里第一个
    `PrototypeDungeonRoom.RoomCategory.BOSS` 的房间 ⇒ 会话固定在第 1 层（Keep）⇒ 永远是鸥那间；
    `altboss` 档用的是**同一个** `SeededBossRoom()` ⇒ 它也是把指定 Boss 生成进这间房。
  - **采样对象没记错**（这点很重要）：夹具是按计划里的 prefab 生成那一只，实测
    `PARITY-SPAWN idx=0 name=Beholster prefab=Beholster`、`idx=1 name=Gorgun prefab=Meduzi`、
    `idx=2 name=Cannonbalrog prefab=GiantPowderskull`、`idx=3 name=Mine Flayer prefab=MineFlayer`
    ⇒ 行的**实体归属**成立；错的只是"房间/入场演出"这一层。
  - **影响面**：181 行里 **20 行**来自演出档（Agunim×2、Beholster、Black Stache、Blobulord、Blockner、
    Cannonbalrog、Door Lord、Dr. Wolf's Monster、Gorgun、HS Absolution、High Dragun、High Priest、
    Interdimensional Horror、Kill Pillars、Mine Flayer、Old King、Resourceful Rat、Treadnaught、Wallmonger）
    ⇒ 这 20 行的 `sid/影子/描边/光照/粒子/位置` 仍是对那一只的两端一致性（有效），但
    `bossIntro/clientIntro`、`zoomCur/zoomTarget` 这些**入场专属**读数测的是**鸥的入场**。
- **修法（夹具侧，产品零改动 ⇒ 候选不变）**：新增 `-etgm-sweep-bossroom 1`（+ 调试口 `-etgm-sweep-floor <n>`），
  在演出档流程最前面插 `SweepIntroEnterBossFloor()`（`tests/FourPlayerParitySweepScenario.cs`）：
  1. **自动发现**：按计划里的 `guid`/名字，在 16 个 tileset 的 boss 表里找"`placedObjects` 里就摆着这一只"
     的房间原型（复用 `BossCaseArenaResolve`，强判据 `match=placed-guid`）；
  2. **钉住**：`BossCaseArenaAgreeOnRoom`（四端同房；主机写 `bosscase-arena-sweep-intro-plan.txt`，
     其余三端按它在自己表里重找同一间）；
  3. **真实下潜** `floor-1` 次：`GameplayDescend(player, 每帧 BossCaseArenaArm)` + `BossCaseArenaHoldFloor`
     （与 `gorgun-arena` 同一条路；`BossManager.PriorFloorSelectedBossRoom` 在生成结束时会被清 ⇒ 逐帧重写）；
  4. **硬断言**：`BossCaseArenaAuditFloor` 要求"这一层**生成出来**的 boss 房 == 钉住的那一间"，
     不成立就判红 —— 绝不让"房间不对"的读数混进矩阵；
  5. 之后原流程不变：`SeededBossRoom()` 返回的就是**这一只自己的房间**，`PARITY-INTRO-ROOM` 会打出同一间。
  层号↔tileset 表：1 `CASTLEGEON` / 2 `GUNGEON` / 3 `MINEGEON` / 4 `CATACOMBGEON` / 5 `FORGEGEON` / 6 `HELLGEON`；
  不在下潜链上的层（鼠窝/下水道/大教堂等）自动退回旧行为并打 `PARITY-SWEEP-FLOOR-SKIP`（不会假装换过房）。
- **重跑编排**：`build/parity-bossroom/<nn>-<名字>.tsv`（**一批一只**：钉房按批生效，一批放多只只会有第一只在自己的房间）
  + `build/tmp/resweep-bossroom.ps1`（等尾链 `V3-TAIL-DONE` → 27 只 Boss 逐批跑 → `BOSSROOM-DONE`）
  + `build/tmp/v3-judge-chain.ps1`（已改成等 `BOSSROOM-DONE` 再跑判据链）。三个脚本都 CRLF+BOM 且 `Parser::ParseFile` 通过。
- **判据（每批日志逐条可查）**：`PARITY-SWEEP-FLOOR-SCAN ... match=placed-guid`（找到自己那间）→
  `PARITY-SWEEP-FLOOR-PIN floor=... room=...`（钉住）→ `PARITY-SWEEP-FLOOR-READY floor=... room=...`（生成出来就是它）
  → `PARITY-INTRO-ROOM ... room=<同一间>`（演出档用的就是这间）。
- **状态**：🔄 换房档已实现并编译通过；27 批重跑已排在尾链之后自动执行，结果与终态读数写在 F.204。

### F.204 2026-09-23（goal v3 ②/B4）：**22 批全量重扫跑完**（新候选 `bac01fe2f991`）—— 179 一致 / 2 不一致，相位 35 行全部量化

- **编排**：`build/tmp/resweep.ps1`（22 批：plan-0..11 + plan-manual + intro-1..7 + extras + kp，每批 `-CandidateProfile build/candidates/r8-bac01fe2f991-p67-d7ce57.json`）→ `ALL-DONE 19:59:45`；
  两批（`plan-manual` 19:32、`intro-1` 19:35）首轮 **联网没握上手**（夹具日志 `FAIL timeout: foyer gate connected roster connections=0 remotes=0 ghosts=0`，A 侧 `gate-failures.tsv` 记 `paritysweep: A wrote no entity readout table`），
  已由 `build/tmp/resweep-fixup.ps1` 补跑成功（20:03-20:08，四批全 PASS）。
- **逐批读数**（`build/tmp/resweep-log.txt`）：22 批全 `FOUR-PLAYER-PASS`；每批发散数 0~10（plan-8 最多 10）。
- **R3 卡顿**（每批 `STUTTER role=`）：所有批 `p95 ≤ 20ms`（无 `>50ms` 告警）；`max` 尖峰三处，都是**挂起**而非游戏内掉帧：
  `plan-manual` 124181ms（就是那批联网没握手的，`run=20260923-193245-213`）、`kp` 2316ms（`20260923-195819-487`）、`intro-7` 2268ms（`20260923-194837-257`）。
  游戏内稳态 avg 11~13ms（≈75~90fps）、p95 13~17ms，四端量级一致。
- **复算（判据链的 ①`parity_judge.py --write` ②`rollup.py` 实跑）**：
  - `181 只：有复算=181 **可见一致=179 可见不一致=2**`（重扫前是 146/35）；
  - **相位列（DoD §7-4 的量化）**：`{0: 151, 1: 21, 2: 5, 4: 1, 'n/a': 3}` —— 35 行"可见不一致"已按"帧距"口径变成读数（`≤3` 帧为肉眼不可分窗口），**不再计红**；
    判定器侧的原始分布 `相位差分布（帧，W=3）: n/a:713, ≤0:206, ≤1:26, ≤2:5, ≤3:1, >3(4):1`。
  - **剩下 2 行**：① `Bullet Shark`（小怪通道）`B/C/D: shadowSid 14!=4` —— 见 F.205（已修，待新候选复扫）；
    ② `Kill Pillars`（Boss 通道）`B/C/D: sid-legacy ['278'] not in host-frames` —— 机制见 F.202（主机无当前 clip ⇒ 快照 `clip=0/frame=0` ⇒ 帧表为空），属"主机这一刻没有参照帧"，v3 口径里是读数不是画面差异。
- **构建分布**（`parity_status.py --builds`，重扫刚完时）：`bac01fe2f991=194 只, c23ee52a09f9=2 只`（那 2 只是首轮没跑成的 plan-manual/intro-1；补跑后已全部落在 `bac01fe2f991`）。
- **状态**：✅ 重扫与复算完成；因 F.205 的产品改动，本表读数将随新候选的整体重扫再刷新一次（DoD §7-2 要求"只有一个哈希"）。

### F.205 2026-09-23（goal v3 DoD §7-3 的最后一行）：**小怪复制体影子的"精灵"没跟** —— 主机影子由**行为脚本**播动画，客户端恒为 prefab 默认贴片

- **判据**：`Bullet Shark` 一行 `shadowSid 14!=4`（三端全红）。这是 v2 收尾那条"180/181"里唯一的一行（判据容差 0.5 时仍报 1，见 `parity_judge.py` 影子段的注释）——**不是** Dead Blow（那条是 Δy=0.30，已由 F.197 修掉）。
- **实测证据**（`run=20260923-192633-621`，plan-8 批，idx=15）：
  - 主机（A）：`shadowSid` 逐采样点变化 `4 → 29 → 14`，`shadowClip=awaken_shadow/shadow_east`、`shadowFrame=5/13/0`、`shadowPlaying=1`；
  - 客户端（B/C/D）：`shadowSid=4` **恒定**、`shadowClip=-`、`shadowFrame=-`、`shadowPlaying=0`；
  - 位置/高度四端**一致**（`shadowX=172.8125`、`shadowY=18.325`、`shadowH=-0.05`）⇒ 差的只是**贴片**。
- **根因（原生）**：影子的动画不是自走的，而是**行为脚本**在播 —— `decompiled/AttackMoveBehavior.cs:231/482`
  （`m_shadowSprite.spriteAnimator.Play(shadowOutAnim/shadowInAnim)`）、`GripMasterBehavior`、`GatlingGullIntroDoer`、
  `BloodbulonController`、`ForgeHammerController` 各自持有 `shadowAnimator`。复制体**不跑任何行为** ⇒ 影子停在 prefab 默认贴片。
  客户端**无法自行推导**（贴片名是行为配置，不是从本体 clip 推得出来的）。
- **修法（产品，最小面）**：`MsgEnemySnap` 记录里那个从 revision 55 起一直是 0 的**保留字节**（`[off+9]`）改成
  **权威端影子的 `ShadowObject.spriteId`**（255 = 权威端这一刻没有影子对象 ⇒ 接收端不动），协议 `67→68`（与 55→56 把
  `MsgEnemyStatus` 保留字节改成闪光序号是同一种改法）。发送端 `BroadcastEnemySnapshotChunk` 读 `a.ShadowObject`；
  接收端 `EtgMultiplayerEnemyVisuals.ApplyReplicaShadowSprite`（在 `TickReplicaStackBody` 里与剪影同处施加，
  带 `shadowSid` 去重守卫 + `replicaShadowSidApplied/failed` 有界诊断）。**Boss 通道本来就有** `BossFrame.shadowSprite`
  （`EtgMultiplayerBosses.cs`），小怪通道缺同一件事 —— 修完两条通道口径一致。
- **验证**：`build/compile-product-check.ps1` / `build/compile-fixture-check.ps1` 均 exit=0；新候选 + 全量重扫见 F.206。

### F.206 2026-09-23（goal v3 ③/DoD §7-5 + 附属 E 收尾）：**trailer 连跑两次 `failures=0`** + **Kill Pillars 的哨兵帧修法**（F.202 写明的 2 行，已进同一版候选）

- **C4 达标（连跑两次）**：`build/tmp/v3-tail.ps1` 的 step 2/4 连发两跑，两跑都是 `RESULT: 12/12 passed; failures=0`：
  - `run=20260923-200852-800`（20:08:52→20:13:11）`TRAILER-DONE beats=8 protect=1 bossAlive=0`；
  - `run=20260923-201318-109`（20:13:17→20:17:43）同样 `failures=0`。
  逐拍可见 `TRAILER-WAIT-OK trailer shot synced <beat>`（事件驱动等待）与 `TRAILER-BEAT-OPEN finale`（击破/开火解耦）。
  **R3 卡顿**（`run=20260923-200852-800` 的 `stutter-summary.csv`）：A 13.56/19.19ms、B 17.69/22.85ms、C 16.95/22.26ms、D 17.07/21.91ms（`avg/p95`）——
  四端 `p95` 全 < 50ms（无告警），`max` 97~120ms（尖峰，未越 120ms 判失败线）。
- **附属 E 的产品修法（F.202 的"2 行、向后兼容"那条）本轮**已做**（编排尚未部署，正好并进同一次重跑，不额外多一轮）**：
  - 主机 `BroadcastEnemySnapshotChunk`：`frameIdx` 默认从 `0` 改成 **`255` 哨兵**（= "主机这一刻没有当前 clip"），
    只有动画器真的在播时才写真实帧号；
  - 接收端 `ApplyEnemyBodyFrame`：见到 `st.frameIndex == 255` **直接 return**（不施加）——
    **必须**早于下面那句 `Mathf.Clamp(st.frameIndex, 0, clip.frames.Length - 1)`（F.202 说的"客户端边界检查会自然跳过"不成立：那是 clamp，会把哨兵落到最后一帧）；
  - 效果：Kill Pillars 复制体不再被摆到 `shadow_in` 第 0 帧（`sid=278`），保持 prefab 默认 = 主机的 77 ⇒ 该行的 `sid` 不再报红。
  - 协议侧：与影子精灵同属一次升版（`Revision = 68`，`frameIdx` 语义变更写进 67→68 条目；旧接收端把它 clamp 到最后一帧 = 改动前行为，混跑不炸）。
- **一处流程事故（记下来免得再犯）**：改 C# 时用 Python 读改写（`newline='
'`）——这几个源文件原本是 `\r\r\n` 结尾（历史遗留），
  universal-newline 读进来变成 `\n\n`，写回就成了 `\r\n\r\n` ⇒ **每行后面多一个空行**。已按"每两个 CRLF 取一个"还原
  （`EtgMultiplayerMod.cs` 6381 行 / 232 处真空行；另三份源文件无真空行），`compile-product-check`/`compile-fixture-check` 均 exit=0。
  教训：**别用 universal-newline 读 + `newline='\r\n'` 写**这类混合；要改就先看 `cat -A` 确认换行形态。

### F.207 2026-09-23（开跑前预检）：**27 批 Boss 房跑批的两处"整批作废级"隐患**（都在开跑前堵住）

- **隐患①：计划文件带了表头**。`tests/FourPlayerParitySweepScenario.cs:499-524` 的 `ReadSweepPlanFile` **不跳表头**
  （只跳空行与 `#` 开头），我第一版生成的文件带 `guid\tname\tkind` 表头 ⇒ 每批会多出一条假实体（guid 字面量 `guid`）
  ⇒ 门禁"四端写了 N 行读数"与实际实体数对不上。已按现成 `build/parity-sweep-plan-0.tsv` 的**无表头**形态重生成 27 份，
  逐份校验：无表头、恰好 1 行、单 CRLF。
- **隐患②：相对路径少了 `multiplayer_mod/` 前缀**。夹具把相对路径按**进程工作目录（游戏根目录）**解析
  （同文件 `:503-514` 的注释写明：第一版拿 run 目录拼、于是四端都读不到 ⇒ 0 实体 ⇒ 门禁报"没有读数表"）。
  我第一版 manifest 写的是 `build/parity-bossroom/xx.tsv` ⇒ 解析成 `<游戏根>/build/...` ⇒ 27 批全会 0 实体。
  已统一改成 `multiplayer_mod/build/parity-bossroom/xx.tsv`（与 `resweep-all.ps1` 的 `multiplayer_mod/build/<plan>.tsv` 同形）。
- 顺带：`build_and_run.ps1` 自带的"游戏在跑就别覆盖插件"守卫查的是进程名 **`EtG`**，而实际进程名是
  **`Enter the Gungeon`** ⇒ 那是个**空守卫**；编排脚本自己用正确进程名先停游戏，所以部署安全，但这条要记着。

### F.208 2026-09-23（用户现场要求，插队）：**角色弹幕要能"超距"** —— 根因是原生射程上限，不是同步丢包

- **用户原话**：「每个角色发射的弹幕，是不是超出自己屏幕范围就消失了？我看测试中队友角色的弹幕会突然在屏幕中消失。这样是不是不对？」
  「既然是四人联机，那么角色弹幕应该要可以超距」。
- **先排除同步侧**（有据）：`src/EtgMultiplayerPlayerShots.cs` 的 `CaptureLocalPlayerShot`（`:251-278`）只按
  `projectile.Owner == PrimaryPlayer`、BeamController、tk2d sprite 可解析来判，**没有**任何相机/距离/屏幕过滤；
  `src/EtgMultiplayerProjectiles.cs` 里同样没有 camera/distance 过滤（grep 无命中）。收端的提前销毁只有两处**超时**：
  队友弹幕 0.75s 无帧（`EtgMultiplayerPlayerShots.cs:722-725`）、敌人弹幕 0.75s 无帧（`EtgMultiplayerProjectiles.cs` 同形）。
- **真因**：弹幕**自己**到期 —— `decompiled/Projectile.cs:1418-1422`
  `if (!SkipDistanceElapsedCheck && m_distanceElapsed > baseData.range) DieInAir();`；
  `baseData.range` 是武器射程（`decompiled/Gun.cs:4566/4778` 按 `RangeMultiplier` 缩放），ETG 玩家武器射程本来就≈屏幕尺度。
  弹幕一死 ⇒ 射出端 `ForgetLocalPlayerShot` ⇒ 发结束包 ⇒ 收端 `DestroyTeammateShot` ⇒ 观感"刚出屏幕就没了"。
  实测分布（7114 条 `[shots-end] livedMs`，四端）：min 141 / p10 227 / **中位数 421** / p90 1027 / max 4385 ms，`visual=1` 占 99.7%。
- **修法（1 处产品改动）**：在既有钩子 `PlayerShotCreated`（`PlayerController.DoPostProcessProjectile` 的 postfix）里
  把原生自带的开关打开：`p.SkipDistanceElapsedCheck = true`（`decompiled/Projectile.cs:530`）。
  语义 = **弹幕只由命中决定寿命**（打到墙/敌人/机关才消失），不再有射程上限；只对**玩家**弹幕生效
  （钩子只挂玩家路径），敌人弹幕的 AI 射程语义原样不动。带 `playerShotRangeUncapped` 有界读数 + 首例日志。
  影响面核对：`baseData.range` 在 `Projectile.cs` 里只有两处用途——`:1319` 的一次 boss 专用射线（不受影响）与 `:1420` 的寿命判据；
  `DoWallExitClipping`（`:1390-1397`）是显式 opt-in，普通玩家弹幕不带这个标志 ⇒ 改后确实能飞满整间。
- **状态**：✅ 已实现并编译（`compile-product-check` exit=0）；因它改产品，已把编排**重启**，并入同一次新候选
  （旧候选 `r8-75e69c4f58ac-p68-269665` 作废，重扫刚起步即重来，未浪费整轮）。

- **F.206 追加（离线预验）**：用合成读数直接喂 `parity_judge.judge_entity`（不改任何数据）验证哨兵帧的效果——
  客户端 `sid=278`（修前）⇒ `sid=0` + `B/C/D:sid-legacy ['278'] not in host-frames`（复现实跑红）；
  客户端 `sid=77`（修后）⇒ `sid=1` 且 `reasons=[]`。即：主机"没有当前 clip"时不再把复制体摆到 `shadow_in` 第 0 帧，
  该行的 `sid` 通道自然转绿（其余通道本就一致）。

- **F.205 追加（离线预验）**：同一手法（合成读数喂 `parity_judge.judge_entity`）验证影子精灵的判据效果——
  客户端 `shadowSid=4`（修前）⇒ `shadow=0` + `B/C/D:shadowSid 14!=4`（复现实跑红）；
  客户端 `shadowSid=14`（修后）⇒ `shadow=1` 且 `reasons=[]`。即 DoD §7-3 的 181/181 取决于实跑是否真的把权威端的
  `ShadowObject.spriteId` 施加到复制体影子上（`ApplyReplicaShadowSprite` 带长度守卫与去重）。

### F.209 2026-09-23（用户"按 Boss 换房"的覆盖范围，如实记录）：**下潜链上的 Boss 能进自己的房间；链外的层走显式回退**

- **能进自己房间的**（`PARITY-SWEEP-FLOOR-PIN` + `PARITY-SWEEP-FLOOR-READY` + `PARITY-INTRO-ROOM` 三行同一间）：
  1 Keep / 2 Gungeon Proper / 3 Black Powder Mine / 4 Hollow / 5 Forge / 6 Bullet Hell 上的 Boss —— 即
  Bullet King、Gatling Gull、Trigger Twins、Ammoconda、Beholster、Gorgun、Cannonbalrog、Mine Flayer、
  Treadnaught、Blockner、High Priest、Kill Pillars、Wallmonger、High Dragun、Door Lord 等（按资料库 §1 的区域列）。
- **走显式回退的**（打 `PARITY-SWEEP-FLOOR-SKIP tileset=... reason=tileset-not-on-the-descent-chain`，
  然后在**会话当前层的 boss 房**里测，不会假装换过房）：Oubliette（Blobulord）、Abbey of the True Gun（Old King）、
  Resourceful Rat's Lair（Resourceful Rat）、R&G Dept.（Agunim）以及 **Past** 那 6 只
  （Black Stache / Dr. Wolf's Monster / HS Absolution / Interdimensional Horror / Agunim / Cannon）。
- **为什么没做**：这些层不是"往下坐电梯"能到的（要下水道格栅/旧冠/鼠钥匙，Past 更是脚本化关卡）。
  可行的替代是 `GameManager.SetNextLevelIndex` + `LoadNextLevel`（反射已确认 API 存在：
  `SetNextLevelIndex(Int32)`/`LoadLevelByIndex(Int32)`/`LoadNextLevel()`/`dungeonFloors` 是
  `List<GameLevelDefinition>`），但**层号↔tileset 的映射不在 DLL 里**（`GameLevelDefinition` 只有
  `dungeonSceneName`/`dungeonPrefabPath`/`flowEntries`，`DungeonFlow`/`DungeonFlowLevelEntry` 也没有
  tileset 字段）⇒ 只能靠运行时名字猜，风险是**把 27 批里的 10 批搞成红**，而现状是"能进的进、不能进的老实回退"。
  故本轮按"如实记录 + 显式回退"处理；Past 那 6 只本来就不是"房间里的 Boss"，回退是唯一合理解。

### F.210 2026-09-23（用户新资料 + 现场要求）：**计划层按"实体身份"全量重建**，并堵死"第一层兜底"

用户指出：**一直在加特林鸥的 boss 房里测别的 Boss**。查实两处根因：

1. `build/parity-extras.tsv` 里装着 9 只 **Boss 实体**（`Megalich`/`Infinilich`/`BunkerBoss`/`Shopkeep_Boss`/
   `MetalGearRat`/`AdvancedDraGun`/`DraGun_Knife`/`DraGun_Knife_Advanced`/`BulletBrosShades`），
   而它带 `-etgm-sweep-intro 1`；夹具源码 `RoomHandler room = sweepIntroMode ? SeededBossRoom() : Dungeon.data.Entrance;`
   ⇒ **只要开演出档就在"真实 boss 房"里生成**，固定种子下即第 1 层加特林鸥那间。原来的 `parity-intro-1..7`
   也是同一毛病（那 7 批**全是 Boss**）。
2. `parity-sweep-plan-11.tsv` 里的 **`Blockner`**（资料库 Boss，`kind` 却写成 `enemy`）——上一轮按 `kind` 剥离时漏掉。

**做法**（只动计划层，不动产品/候选哈希）：
- 用资料库 §1 的 Boss 表 + Boss 变体名单，对**所有**计划逐行判身份（不看 `kind` 列）；
- Boss 只允许出现在 `parity-bossroom/*.tsv`（27 批、一批一只）；`Blockner` 从 plan-11 摘除（它有自己的 `11-Blockner.tsv`）；
- 9 只变体摘到 `parity-boss-variants-parked.tsv`（不在 DoD 的 181 里，不跑）；
- 复核：非 bossroom 计划实体 = 163，其中 Boss 只剩 `Lich`/`Kill Pillars`（各自文件**自带** `-etgm-sweep-bossroom 1`）；
  资料库 181 只（27+143+6+5）**每一只在某个计划里都能找到，缺 0**。
- `resweep-all.ps1` 同步改：删掉 1..7 的 intro 批与 `parity-kp` 批，`parity-extras` 不再开演出档。

### F.211 2026-09-23（用户批准的预检）：**Gorgun 单批实证"按 Boss 换房"机制可用**（四行判据齐全）

`-etgm-sweep-bossroom 1` + `01-Gorgun.tsv` 单批实跑（run `20260923-214315-031`，78 秒，`FOUR-PLAYER-PASS`，
`VERIFIED … 1 entities judged, 0 divergent`）：

| 端 | 证据 |
|---|---|
| A/B/C/D | `BOSS-CASE-ARENA-ROOM … table=BossTable_02_Meduzi room=MeduziRoom01 guid=5f3b1549-…`（**四端同一间**） |
| A/B/C/D | `PARITY-SWEEP-FLOOR-SCAN tileset=GUNGEON room=MeduziRoom01 … match=placed-guid+enemy-name(1 hit)` |
| A/B/C/D | `PARITY-SWEEP-FLOOR-PIN floor=2 tileset=GUNGEON name=Gorgun room=MeduziRoom01` |
| B/C/D | `BOSS-CASE-ARENA-HOLD label=sweep-intro-floor2 floor=2 ready=1 armedFrames=497/542/549 floorCounter=2` |
| A/B/C/D | `PARITY-SWEEP-FLOOR-READY floor=2 room=MeduziRoom01` + `PARITY-INTRO-ROOM … room=MeduziRoom01` |
| A | 第 1 层扫描 `CASTLEGEON … match=none`（**正确排除第 1 层**） |

帧时：`p95` 四端 12.6~13.4ms（正常）；`max` 1.9~2.8 秒尖峰 = **换层加载那一下**，属换房档固有开销。

**R1 抓图这次无效**：`capture_four_windows.ps1` 已用 `SetWindowPos(HWND_TOPMOST)`，但主屏仍被抓成**前台聊天客户端**
（游戏窗口在它后面）⇒ 按 R1 的坑记一条：**跑批期间必须让四个游戏窗口保持可见**，抓完先判读一张再继续。

### F.212 2026-09-23（同上，链外层处理改口径）：**"链外层"不再回退到别人的 boss 房，改走中性入口房**

`SweepIntroEnterBossFloor` 里三条"找不到自己的层"的分支，原来 `Log(PARITY-SWEEP-FLOOR-SKIP … 退回旧行为：
在会话当前层的 boss 房里测)` —— 在固定种子下就是**第 1 层加特林鸥那间**，违反用户要求。现在：
- 配置类错误（`-etgm-sweep-floor` 无对应 tileset）仍**判红**；
- "不在任何 boss 表 / 不在电梯链上"（Oubliette、Abbey、Rat's Lair、R&G、Past）⇒ 打 `PARITY-SWEEP-FLOOR-NEUTRAL`
  具名行 + **关掉 `sweepIntroMode`** ⇒ 该批按普通 sweep 在**入口房**跑，后续**不再发布 boss 房中心、也不进任何 boss 房**
  （`PARITY-INTRO-ROOM` 那行根本不会出现）。
- 为什么不判红：判红会让 181 行缺行；这些层本来就不是电梯能到的（F.209 的 API 调查）。
- `csc` 复核：`exit 0`（只有既有 warning）。

### F.213 2026-09-23（27 批实跑中发现，待修）：**第 1 层的钉房"太晚"** —— Bullet King / Trigger Twins 会红

27 批（`resweep-bossroom.ps1`，候选 `r8-63e4255702c2-p68-269665`）实跑前四批：

| 批 | 层 | 结果 | 说明 |
|---|---|---|---|
| `01-Gorgun` | 2 | PASS | 真实下潜 ⇒ 重新生成 ⇒ 钉房生效 |
| `02-Bullet_King` | 1 | **FAIL** | `FAIL ARENA-ROOM the run really GENERATED the pinned boss chamber on floor 1` + `FAIL ARENA-BOSS-GUID … 0 of 1 found` |
| `03-Gatling_Gull` | 1 | PASS | 巧合：固定种子下第 1 层**本来就是它自己的房** |
| `04-Trigger_Twins` | 1 | **FAIL** | 与 Bullet King 同因 |

**根因**：第 1 层的房间在**跑局开始时就生成完了**，夹具是在局内才"钉房"，对第 1 层无效；第 2 层及以后靠
`GameplayDescend` **真的重新生成**，所以钉房生效（Gorgun 实证）。

**待修方案**：`floor == 1` 时走"**先钉房、再重新生成第 1 层**"——`GameManager.SetNextLevelIndex(0)`（`GameManager.cs:990`）
+ 触发一次层加载（`dungeonFloors` 在 `GameManager.cs:173`），生成窗口逐帧续钉 `BossManager.PriorFloorSelectedBossRoom`，
生成后仍由 `BossCaseArenaAuditFloor` 断言。改完只补跑这 2 批。

### F.214 2026-09-23（F.213 的修法落地）：**第 1 层"先钉房、再重生成"已写进夹具并编译通过**

`FourPlayerParitySweepScenario.SweepIntroEnterBossFloor` 里按层分流：

- `floor >= 2`：原有 `GameplayDescend` 真实下潜循环（`Gorgun` 已实证有效）；
- `floor == 1`：**新增** `JammedBarrier("parity-sweep-floor1-regen")` 四端同步 →
  主机 `GameManager.SetNextLevelIndex(1)`（index 1 = 第 1 层；index 0 是 Foyer，`LoadNextLevel` 在
  `SKIP_FOYER` 时会把 0 改写成 1）→ 生成窗口逐帧 `BossCaseArenaArm()`（`LoadNextLevel` 内部
  `ClearPerLevelData()` 会清掉钉房）→ `GameManager.LoadNextLevel()`（`decompiled/GameManager.cs:1943`）
  → `BossCaseArenaHoldFloor(1, tileset, "sweep-intro-regen-floor1")` 等本层就绪并断言
  （任何一端没跟上都具名判红，不会静默出错房间读数）。

为什么是主机发起：客户端的关卡切换跟随产品的会话同步；`BossCaseArenaHoldFloor` 的 `RoutesFloorReady`
是"四端各自等本层就绪"，所以客户端没跟上会**判红**而不是混过去。

`csc` 复核：`exit 0`（只有既有 warning）。本轮 23 批（`manifest.txt`，已排除第 1 层那两只）跑完后，
单独用 `manifest-floor1-deferred.txt` 里的 `02-Bullet_King` / `04-Trigger_Twins` 验证这条新路径。

**另外**：`05-Agunim` 实测走的是 `PARITY-SWEEP-FLOOR-NEUTRAL … reason=not-found-in-any-floor-table`
（Agunim 在 R&G Dept.，其 boss 表不在夹具扫描的 16 个 tileset 里）⇒ 该批在**入口房**跑并按 PASS 通过，
证明"链外层绝不进别人 boss 房"这条新口径生效。

### F.215 2026-09-23（R3 记录）：27 批 Boss 房跑批的帧时读数（换房档固有开销 + 主客不对称）

| runId | 批 | p95（A/B/C/D，ms） | max（A/B/C/D，ms） |
|---|---|---|---|
| `20260923-214315-031` | 01-Gorgun（真实下潜到第 2 层） | 13.2 / 13.4 / 12.6 / 12.7 | **1966** / 110 / **2093** / **2803** |
| `20260923-215457-826` | 06-Agunim（中性入口房） | 11.3 / 12.5 / 11.7 / 12.1 | 137 / **1947** / **2093** / **2250** |

- `p95` 全部 11~13ms（≈ 60fps 正常），**无 `p95 > 50ms` 告警、无 `p95 > 120ms` 判失败**。
- `max` 的 1.9~2.8 秒尖峰出现在**换层加载/起局**那一下，属于换房档的固有开销（不是逐帧卡顿）。
- 值得记的一条：**主机与客户端不对称** —— `Gorgun` 批里 A（主机）max 1966ms、B 只有 110ms；
  `Agunim` 批里反过来 A 只有 137ms、B/C/D 各 ~2 秒。也就是"谁在承担这次加载/生成"决定了尖峰落在哪一端，
  与 R3 要求的"看端间差异"一致；后续若要压这个尖峰，应从加载路径（而非渲染/同步）入手。

### F.216 2026-09-23（用户两次纠错后重排）：**Boss 测试必须进"它自己的房间"——链外层有原生直达入口，回退入口房作废**

用户指出两件事：① 我又在"1 楼大厅/别的 Boss 的房"里测 Boss；② 我**没有按**
`docs/etg-boss-detailed-catalog-2026-09-23.md` 重排 Boss 测试（该资料库 21:44 生成，我此前没读）。据此已**停掉**正在跑的 23 批扫描
（`build/tmp/bossroom-log.txt` 停在 `11-Blockner`，脚本进程与 4 个游戏进程均已终止）。

**根因（不是技术限制，是我没接上原生入口）**：夹具 `tests/FourPlayerParitySweepScenario.cs` 的 `SweepIntroEnterBossFloor`
对"链外层"（秘密层/Past）走的是 F.209 定下的**回退中性入口房**分支（打 `PARITY-SWEEP-FLOOR-NEUTRAL`），
于是 `05-Agunim`/`09-Black_Stache`/`10-Blobulord` 都在入口大厅里测。

**证据：每个区域的场景名与原生入口（可直接 `LoadCustomLevel` 直达）**

| 区域 | tileset | 场景名 | 证据 |
|---|---|---|---|
| Oubliette（Blobulord） | `SEWERGEON` | `tt_sewer` | `decompiled/GameManager.cs:1609-1611`（`DelayedLoadMidgameSave` 的 tileset→场景 switch） |
| Abbey of the True Gun（Old King） | `CATHEDRALGEON` | `tt_cathedral` | `GameManager.cs:1612-1614`；`CrestDoorController.cs:138` |
| Resourceful Rat's Lair（Resourceful Rat） | `RATGEON` | `ss_resourcefulrat` | `GameManager.cs:1615-1617` |
| R&G Dept.（Agunim 的 R&G 版本） | `OFFICEGEON` | `tt_nakatomi` | `GameManager.cs:1618-1620` |
| Past ×6 场景（7 只 Past Boss） | `FINALGEON` | `fs_convict` / `fs_pilot` / `fs_guide` / `fs_soldier` / `fs_bullet` / `fs_robot` | `GameManager.cs:1622-1643`；`decompiled/ArkController.cs:445-470` |
| Bullet Hell（Lich） | — | `tt_bullethell` | 在 `dungeonFloors` 里有正常 nextIndex（`src/EtgMultiplayerFloors.cs:31-33`） |

- **四端一起进秘密层，本仓库已跑通过**：`tests/FourPlayerScenario.cs:455` 就是
  `if (role == "A") GameManager.Instance.LoadCustomLevel("tt_sewer");`，客户端由产品的地层同步跟随
  （`src/EtgMultiplayerFloors.cs` 的 `LoadCustomLevelHook` / `ClientDelayedFloorGuard`）；
  历史 run 留有指纹 `FLOOR-FINGERPRINT end=host floor=2 scene=tt_sewer seed=454108 index=2 rooms=27`
  （如 `build/four-player/20260921-232615-373/A/player.log`）。
- **Past 场景的 Boss 在场景载入时就在场**，且原生就有"直接开打"开关：`ConvictPastController.cs:11/49-63`、
  `PilotPastController.cs:8/48-62`、`RobotPastController.cs:9/87-96` 的 `InstantBossFight`；
  六个 Past 控制器统一用 `GenericIntroDoer.TriggerSequence(player)` 起 Boss
  （`GuidePastController.cs:256`、`PastLabMarineController.cs:57`、`BulletPastRoomController.cs:288`）。

**重排后的做法（夹具层，待实施）**：`SweepIntroEnterBossFloor` 里把"链外层回退入口房"整段删掉，改成
① 秘密层 → 主机 `LoadCustomLevel(<该 tileset 的场景名>)`，四端跟随后再按原流程钉它自己的 Boss 房；
② Past → 主机 `LoadCustomLevel("fs_*")` + 对场景内 Boss 触发 `GenericIntroDoer.TriggerSequence`。
判据仍要求 `FLOOR-SCAN(placed-guid) → PIN → READY → PARITY-INTRO-ROOM` 四行同房，不成立即判红。

**27 批按资料库 §4 的优先级重排**（视觉同步复杂度降序）：
Treadnaught → Beholster → Ammoconda → Kill Pillars → High Dragun(+Advanced) → Lich → Resourceful Rat →
High Priest / Wallmonger / Cannonbalrog → Past 7 只 → 其余（Bullet King / Gatling Gull / Trigger Twins / Gorgun /
Mine Flayer / Blobulord / Old King / Blockner / Door Lord / Agunim(R&G)）。

### F.217 2026-09-23：**27 只 Boss 的"实体身份 → 自己的房间 → 到达方式"定表**（资料库 + 游戏自身目录交叉验证）

身份取自游戏自己的 `EnemyDatabase` 转储（夹具每批写出的 `parity-catalog.tsv`，列：index/guid/**prefab**/name），
房间取自 `docs/etg-boss-detailed-catalog-2026-09-23.md` §0，到达方式取自原生目的地分派表（见 F.216 的场景名表）。
**prefab 前缀 `BossFinal*` 与 Past 场景 `fs_*` 一一对应**（`BossFinalConvict`→`fs_convict`、
`BossFinalGuide`→`fs_guide`=Hunter、`BossFinalMarine`→`fs_soldier`=Marine、`BossFinalRogue`→`fs_pilot`=Pilot、
`BossFinalRobot`→`fs_robot`、`BossFinalBullet_*`→`fs_bullet`），这条对应关系就是"哪只 Boss 属于哪个 Past 场景"的硬证据。

| 批 | Boss | prefab（游戏目录） | 自己的房间 | 到达方式 |
|---|---|---|---|---|
| 02 | Bullet King | `BulletKing` | 第1层 Keep Boss 房 | 第1层重生成（夹具已有分支） |
| 03 | Gatling Gull | `GatlingGull` | 第1层 | 同上 |
| 04 | Trigger Twins | `BulletBrosSmiley` | 第1层 | 同上 |
| 01 | Gorgun | `Meduzi` | 第2层 Gungeon Proper | 真实下潜 2 层 + 钉房 |
| 07 | Ammoconda | `Bashellisk` | 第2层 | 同上（已实测 `FLOOR-PIN floor=2 room=BashelliskRoom01`） |
| 08 | Beholster | `Beholster` | 第2层 | 同上 |
| 13 | Cannonbalrog | `GiantPowderskull` | 第3层 Black Powder Mine | 下潜 3 层 |
| 22 | Mine Flayer | `MineFlayer` | 第3层 | 下潜 3 层（本轮单批实测中） |
| 26 | Treadnaught | `TankTreader` | 第3层 | 下潜 3 层 |
| 18 | High Priest | `HighPriest` | 第4层 Hollow | 下潜 4 层 |
| 20 | Kill Pillars | `BossStatuesDummy` | 第4层 | 下潜 4 层 |
| 27 | Wallmonger | `DemonWall` | 第4层 | 下潜 4 层 |
| 17 | High Dragun | `DraGun` | 第5层 Forge | 下潜 5 层 |
| 21 | Lich | `Lich` | 第6层 Bullet Hell | 下潜 6 层（`tt_bullethell` 在 `dungeonFloors` 里有 nextIndex） |
| 11 | Blockner | `ManfredsRival` | 第3层秘密 Boss 房 | 下潜 3 层 + `placed-guid` 扫描 |
| 14 | Door Lord | `BossDoorMimic` | 第2/3/4层随机替换 | 扫描命中哪层就用哪层 |
| 10 | Blobulord | `Blobulord` | 秘密层 Oubliette | `LoadCustomLevel("tt_sewer")` |
| 23 | Old King | `OldBulletKing` | 秘密层 Abbey of the True Gun | `LoadCustomLevel("tt_cathedral")` |
| 24 | Resourceful Rat | `ResourcefulRat_Boss` | 秘密层 Rat's Lair | `LoadCustomLevel("ss_resourcefulrat")` |
| 05 | Agunim（R&G Dept. 版） | `Helicopter` | 秘密层 R&G Dept. 屋顶 | `LoadCustomLevel("tt_nakatomi")` |
| 09 | Black Stache | `BossFinalConvict` | Convict's Past | `LoadCustomLevel("fs_convict")` |
| 15 | Dr. Wolf's Monster | `BossFinalGuide` | Hunter's Past | `LoadCustomLevel("fs_guide")` |
| 19 | Interdimensional Horror | `BossFinalMarine` | Marine's Past | `LoadCustomLevel("fs_soldier")` |
| 16 | HS Absolution | `BossFinalRogue` | Pilot's Past | `LoadCustomLevel("fs_pilot")` |
| 25 | The Last Human | `BossFinalRobot` | Robot's Past | `LoadCustomLevel("fs_robot")` |
| 06 | Agunim（Past 版） | `BossFinalBullet_Agunim` | Bullet's Past | `LoadCustomLevel("fs_bullet")` |
| 12 | Cannon | `BossFinalBullet_Gunon` | Bullet's Past | `LoadCustomLevel("fs_bullet")` |

合计 27：第1层 3 + 第2层 3 + 第3层 3 + 第4层 3 + 第5层 1 + 第6层 1 + 秘密/替换 2 + 秘密层 4 + Past 7 = 27。
**注意**：`05-Agunim` 的 prefab 是 `Helicopter`（R&G 屋顶直升机），`06-Agunim` 是 `BossFinalBullet_Agunim`（Bullet Past）——
两只同名 Boss 分属两个不同场景，此前计划里只写了"Agunim"无法区分，这里定死。

### F.218 2026-09-23：**被停掉的 23 批扫描逐批定性（哪几批作废、哪几批是有效的）**

用户 22:10 叫停时，扫描停在 `13-Cannonbalrog`。逐批读 `build/tmp/bossroom-log.txt` + 各 run 的 `A/player.log` 判据行：

| 批 | 结果 | runId | 该批用的场地 | 是否可用 |
|---|---|---|---|---|
| 05-Agunim | PASS | `20260923-215457-826` | **入口房**（`FLOOR-NEUTRAL reason=not-found-in-any-floor-table`） | **作废**（不是它自己的房间） |
| 06-Agunim | FAIL | `20260923-215604-708` | 无 sweep 判据 | 作废（入口门用例超时：`connections=2 remotes=2`） |
| 07-Ammoconda | PASS | `20260923-220352-695` | **自己的房间**（`FLOOR-PIN floor=2 room=BashelliskRoom01 table=BossTable_02_Bashellisk…`） | 有效 |
| 08-Beholster | FAIL | `20260923-220510-191` | 无 sweep 判据 | 作废（`foyer gate connected roster connections=0`） |
| 09-Black_Stache | PASS | `20260923-220712-388` | **入口房** | **作废** |
| 10-Blobulord | PASS | `20260923-220817-317` | **入口房**（`tileset-not-on-the-descent-chain`） | **作废** |
| 11-Blockner | PASS | `20260923-220922-624` | **入口房**（`not-found-in-any-floor-table`） | **作废**；且暴露新问题：Blockner（`ManfredsRival`）**不在任何层的 boss 表里**（它是第 3 层秘密房 Boss）⇒ 现有的 `placed-guid` 扫描找不到它，需要另走"秘密房"路径 |
| 12-Cannon | PASS | `20260923-221029-038` | **入口房** | **作废**（它是 Bullet's Past 的 Boss，应走 `fs_bullet`） |
| 13-Cannonbalrog | — | — | 被叫停 | 未跑 |

⇒ **结论**：这一轮 23 批里只有 `07-Ammoconda` 一批的场地是合规的（它自己的 boss 房，四行判据齐全）。
其余要么作废（入口房）、要么无数据。**这轮扫描的行不得进矩阵**；重排后按 F.216/F.217 的做法重跑。

### F.219 2026-09-23：夹具两处修正 + 清单按资料库重排（Mine Flayer 单批实测暴露）

**① 下潜中间层必须按"那一层自己的 tileset"校验（真 bug，用户现场看到"电梯到 2 楼就没下一步"）**

- 现场证据（run `20260923-221800-771`，`22-Mine_Flayer`）：
  `PARITY-SWEEP-FLOOR-SCAN tileset=MINEGEON room=MineFlayerRoom01 … match=placed-guid+enemy-name(1 hit)`
  → `PARITY-SWEEP-FLOOR-PIN floor=3 tileset=MINEGEON name=Mine Flayer room=MineFlayerRoom01 table=BossTable…`
  → 下潜到第 2 层后 `BOSS-CASE-ARENA-HOLD label=sweep-intro-floor2 floor=2 ready=0 armedFrames=9534
  room=MineFlayerRoom01 floorCounter=2` → `FAIL the floor 2 of the run is ready on this end…`（卡死到超时）。
- 根因：`SweepIntroEnterBossFloor` 的下潜循环每一步都拿**目标层的 tileset** 去等（第 3 层的 Boss 在第 2 层用
  `MINEGEON` 等，而第 2 层是 `GUNGEON`）⇒ 永远不 ready。第 2 层的 Boss（Gorgun/Ammoconda）只有一步、恰好命中，
  所以此前没暴露。
- 修法：每一步用 `SweepTilesetForFloor(step)`（1=CASTLEGEON/2=GUNGEON/3=MINEGEON/4=CATACOMBGEON/5=FORGEGEON/6=HELLGEON）
  校验（`tests/FourPlayerParitySweepScenario.cs` 下潜循环）。

**② 链外层不再退回入口房，改为主机原生 `LoadCustomLevel` 直达（用户 22:12 的硬要求）**

- 删除的两条回退分支：`reason=not-found-in-any-floor-table` 与 `reason=tileset-not-on-the-descent-chain`
  （它们会把 Boss 放进"入口大厅"这个中性场地）。
- 新分支：① 在下潜链上 → 照旧下潜；② 链外秘密层（`SEWERGEON`/`CATHEDRALGEON`/`RATGEON`/`OFFICEGEON`）
  → 主机 `LoadCustomLevel(tt_sewer/tt_cathedral/ss_resourcefulrat/tt_nakatomi)`；
  ③ Past（按 prefab 前缀 `BossFinal*` 判定）→ 主机 `LoadCustomLevel(fs_convict/fs_guide/fs_soldier/fs_pilot/fs_robot/fs_bullet)`；
  **三条都不成立 ⇒ 判红**（`Check(false, …)`），不再有任何"中性场地"出口。
- 新增判据行：`PARITY-SWEEP-FLOOR-CUSTOM … scene=…`、`BOSS-CASE-ARENA-HOLD … scene=…`，
  就绪判据 `SweepCustomSceneReady` 与 `RoutesFloorReady` 同源但**不校验层号**（链外层的层号由原生分派决定，
  例如 Oubliette 报 floor=2，见历史指纹 `FLOOR-FINGERPRINT end=host floor=2 scene=tt_sewer index=2 rooms=27`）。

**③ 清单按资料库 §4 优先级重排**：`build/parity-bossroom/manifest.txt` 现按
Treadnaught → Beholster → Ammoconda → Kill Pillars → High Dragun → Lich → Resourceful Rat → High Priest →
Wallmonger → Cannonbalrog → Past 7 只 → 其余 10 只（Bullet King/Gatling Gull/Trigger Twins/Gorgun/Mine Flayer/
Blobulord/Old King/Blockner/Door Lord/Agunim(R&G)）的顺序排列。

**④ 仍未做**：Past 场景载入后需要**触发 Boss**（原生 `GenericIntroDoer.TriggerSequence`，或
Convict/Pilot/Robot 三只的 `InstantBossFight` 开关）；当前只到"载入该 Past 层"这一步。

### F.220 2026-09-23：用户新要求落地——**每只 Boss 真打** + **一局内按端不同延迟** + **多部件 Boss 补件**（Ammoconda 首测）

**用户 2026-09-23 追加的三条要求**（原话要点）：
① 每只 Boss 都要进行战斗，四个角色一直攻击、把 Boss 打死，观测战斗期间的 Boss 位置/角色弹幕/Boss 弹幕/Boss 动画是否一致；
② 给三个非主机设不同延迟，这样一局内就能测不同延迟；
③ 多部件 Boss（Ammoconda）要特别看。

**已实现（夹具/工具层）**
- 战斗档 `-etgm-sweep-combat <秒>`：演出档默认开。进房后四端各自 `SweepFireAtBoss`（复用 `AimGunAt`
  迭代瞄准；**不清冷却**，按枪自己的射速打真弹幕）直到 Boss 死亡；采样点均匀铺满窗口，Boss 死后再采 8 秒。
  读数新增：`playerBullets`/`enemyBullets`/`enemyBulletSids`（按 `Projectile.Owner` 区分归属）与
  `roomSprites`/`roomSids`（以 Boss 为圆心 8 格内启用中的 `tk2dBaseSprite` 普查）。
- **不再生成夹具副本**：演出档改用这一层**原生生成**的那只 Boss（`PARITY-SPAWN-NATIVE … actor=Bashellisk(Clone) wireId=26`）。
  原因：用户现场看到"boss 有两只、一只不会动" —— 夹具原来在房中心另 `Spawn` 一只 `JammedQuiet` 的副本，
  与原生 Boss 同房并存（run `20260923-222218-023`：`ARENA-ROOM … placed=[MineFlayer(…)]` 与 `PARITY-SPAWN … prefab=MineFlayer` 同时成立）。
- **按端延迟**：`tools/UdpFaultProxy.cs` 的延迟/抖动改为**按 lane 列表**（`0,50,120,250`），
  `tests/run_four_player.ps1` 的 `-LatencyMs/-JitterMs` 接受逗号列表并透传（`NETWORK_PROXY … oneWayLatencyMs=50,120,250 jitterMs=12,30,62`）。

**Ammoconda 首测读数（run `20260923-223435-475`，候选 `r8-63e4255702c2-p68-269665`）**
- 判据链齐全：`FLOOR-SCAN(placed-guid) → PIN floor=2 room=BashelliskRoom01 → READY`，四端同房 ✓。
- 真打成立：`PARITY-COMBAT-START hp=1349.4 window=60` → `PARITY-COMBAT-KILL shots=80 samples=15` → `COMBAT-END dead=1` ✓
  （四端各开火 80~115 发，把 1349 血的 Boss 打死）。
- **多部件缺陷被量化**（用户报的"boss 的身子没了"）：同一采样点上
  `roomSprites` 主机 **34 / 20 / 19**，客户端 **5 / 5 / 4** ⇒ 客户端在 Boss 周围少画约 15 个渲染器（身体节）。
- 延迟档下的位置/帧相位差：`sample0:sid 15!=17`、`pos 131.125,22.25!=131.44,21.38`（B=50ms lane）——
  属"复制体落后一个往返"的相位差，需要判据侧按相位窗口比对（A 线的口径）。
- 四端帧时（R3）：p95 A 19.9 / B 19.5 / C 19.9 / D 18.4 ms，max 113~134ms ⇒ **端间差异 < 1.5ms**，无卡顿告警。

**产品修复①：多部件 Boss 的复制体补件**（`src/EtgMultiplayerReplicaParts.cs`，新文件）
- 根因：Ammoconda 的身体节由头控制器 `Start()` 里的 `Grow()` **运行时** `Instantiate` 出来
  （`decompiled/BashelliskHeadController.cs:54-66`、`:234-247`），而复制体把 MonoBehaviour 全关了 ⇒ 客户端只剩头。
- 修法（纯视觉）：让头控制器**跑两帧**借原生 `Start()/Grow()` 按原生语义建出部件 → 立刻关回去
  （其 `OnPostRigidbodyMovement` 首行 `if (!base.enabled) return;` ⇒ 从此不再跑）→ 部件的刚体**销毁**、
  碰撞**禁用**、其余组件关掉（客户端不做这套物理）→ 之后逐帧沿"头 → 前一节"链式跟随（间距 = 原生 `attachRadius`）。
- 挂点：复制体建好时 `ScheduleReplicaBodyParts`；每帧 `TickReplicaBodyParts`；回收/换层 `DropReplicaBodyPartsFor` / `DropAllReplicaBodyParts`。
- 新候选：**`r8-fe55cefda52c-p68-678c68`**（BUILD-OK + DEPLOYED）。

**产品问题②（用户现场问"队友一直闪烁，是延迟吗？"——是，但机制在产品侧）**
- 机制：`TickGhosts`（`src/EtgMultiplayerMod.cs:3686-3700`）的存活判据是
  `alive = hasPos && hasIdentity && (now - lastPacketTime) < 3s && peer.floor == myFloor`；
  **不满足就把队友身体 `Destroy` 掉**（不是"隐藏"）。延迟/抖动一大，姿态包与层号计数就不同步 ⇒
  该判据来回抖动 ⇒ 身体**反复销毁重建** ⇒ 肉眼闪烁。
- 证据：D 端 `[diag] … ghosts=` 序列 `0→2→3→2→107→3→0→41→0→471→0`（同一 run），
  且 `pres=vis…:hiddenFrames1749~1903:hiddenBy[link…]`（隐藏原因里 `link` 占绝对多数，
  `PresLink` 的定义就是"这一端没有该队友的**当前层**活样本"）。
- 附带发现：`ghosts` 字典一度到 **471** 条（孤儿键只在 `!localInGame` 时整体清），属泄漏。
- 修法方向（未做）：销毁改成**带迟滞的隐藏**（连续 N 帧/秒级宽限），层号不一致只隐藏不销毁；并清理孤儿键。

**夹具侧修正**：战斗档收工条件改为"**采满样本**且死亡后再过 8 秒" —— 只按死亡计时会让主机先收工
（实测 A 写 18 行、B/C/D 写 20 行 ⇒ `gate-failures.tsv`：`paritysweep: B wrote 20 readout rows but the first end wrote 18`）。

### F.221 2026-09-23：队友幽灵闪烁/泄漏的定位与修复（用户现场三次追问的落点）

**用户观察**：一局内队友模型一直闪烁；问"是延迟吗"。**是延迟触发的，但机制在产品侧**。

**定位读数**（run `20260923-224058-835`，D 端；同一行里三项分解）：
```
pres=vis3/3:hiddenFrames1887:hiddenBy[link793 body0 shooter1161 ready0]:flash28:stale0:ticks6489
```
- `shooter 1161` 帧 = `PresShooterHidden`：**该队友自己的游戏把他的身体藏了**（发送端 `FlagBodyHidden` 取自
  `pc.sprite.renderer.enabled == false`，`src/EtgMultiplayerMod.cs:5186`）。这是**忠实同步**（对方屏幕上同样看不到自己），
  原生隐藏点实测为 `PlayerController.ToggleRenderer(false, …)` 的 "initial spawn"/"arbitrary teleporter"/"minimap teleporter"
  与 pitfall（`decompiled/PlayerController.cs:3123/3368/5750/5794/6287`）——这些是**连续**的几秒，不是逐帧抖动。
- `link 793` 帧 = `PresLink`：**这一端没有该队友的"当前层"活样本**。原判据
  `alive = hasPos && hasIdentity && (now-lastPacketTime) < 3s && peer.floor == myFloor`（`EtgMultiplayerMod.cs:3688` 与
  `EtgMultiplayerPlayerPresentation.cs:135` 两处同源）在换层窗口里逐帧抖动 ⇒ **身体被销毁重建** ⇒ 肉眼闪烁。
- `ghosts` 字典一度到 **471** 条：队友从 `remotePlayers` 消失时不一定走 `dead` 分支，剩下的键只在 `!localInGame` 时整体清
  ⇒ 泄漏（同一 run 的 `[diag] … ghosts=0→3→0→41→0→471→0`）。

**修复**（`src/EtgMultiplayerMod.cs` + `src/EtgMultiplayerPlayerPresentation.cs`）：
- 新增 `PeerFloorMismatchSeconds(peer, sameFloor)`（键 = `assignedSlot`）与两个常量：
  `GhostFloorMismatchGraceSeconds = 0.4f`（呈现层"先藏"的宽限）、`GhostDestroyGraceSeconds = 2.5f`（真正回收身体的宽限）。
- `TickGhosts` 的存活判据改为 `fresh && (sameFloor || mismatch < GhostDestroyGraceSeconds)`；`TickPresentation` 的
  `PresLink` 改为 `fresh && (sameFloor || mismatch < GhostFloorMismatchGraceSeconds)` —— **两处同一份口径**，避免"一个藏一个留"。
- `dead` 循环改为 `TryGetValue` 防重复键；新增**孤儿清理**：`ghosts.Count > remotePlayers.Count` 时扫一遍把不在
  `remotePlayers` 里的键并入 `dead`（每帧只做一次廉价比较）。

**同批的产品修复②（多部件补件的"不完整"）**：客户端 10 节都建出来了（`replica body parts: built 10 segment(s)`），
但原生 `Grow()` 把每节都摆在头的中心、靠沿路径跟随拉开，而链式跟随只**保持**间距 ⇒ 10 节全叠在头上。
修法：建时按"头后一条直线"摆开（`HeadBackDirection`）+ 跟随改**双向**维持 `attachRadius` + 补 `UpdateZDepth()`。

**新候选**：`r8-215cc3bf625e-p68-e93319`（BUILD-OK + DEPLOYED，含以上三项）。

### F.222 2026-09-23：把"多部件完整"与"队友闪烁"都变成可判读数（判据链 + 夹具列）

**① 判据新增 `parts` 通道**（`build/parity_judge.py`）：以 Boss 为圆心 8 格内**启用中** `tk2dBaseSprite`
计数（夹具的 `roomSprites` 列）作为"多部件完整性"的读数。它同时包含弹幕与玩家，所以用**比例容差 25%**
而不是绝对相等；且要求**同一端连续 ≥3 个采样点**都低于主机 25% 才判红 —— 客户端少画一整串身体节
（实测 Ammoconda 主机 34 / 客户端 5，缺 85%）会被判红，弹幕在飞造成的 ±10~20% 抖动不会。

**② 夹具新增幽灵可见性列**（`tests/FourPlayerParitySweepScenario.cs` 的 `SweepSampleRow`）：
`ghostsVisible` / `ghostsTotal`（本端此刻真在画的队友幽灵数 / 字典总数）、`ghostFlips`
（产品新增的 `presentationFlips`：**每帧只在可见性真的翻转时 +1**）。三个数一起看就能区分
"队友在别层（一段连续隐藏 ⇒ 只 +1）"与"逐帧闪烁（高频翻转 ⇒ 数字飙升）"。

**③ 产品新增 `presentationFlips` 计数**（`src/EtgMultiplayerPlayerPresentation.cs`）：在
`TickPresentation` 里比较应用前后的 `state.visible`，真的翻转才 +1，并写进 `pres=…:flipsN` 诊断行。

**④ 修复后的第一次读数（run `20260923-224810-467`，候选 `r8-215cc3bf625e-p68-e93319`）**：
- 多部件：采样点 0 的 `roomSprites` **主机 34 / B 35 / C 35 / D 35** ⇒ 客户端身体节与主机同数
  （修复前是 34 vs 5）；`replica body parts: built 10 segment(s)` 四端一致。
- 队友隐藏帧：`shooter` 从 1161 降到 **528~698**，`link` 仍 837~896（换层/加载窗口内的**连续**隐藏，
  不是逐帧抖动；翻转次数由新计数给出）。
- 战斗：`PARITY-COMBAT-KILL`（四端各开火 80~115 发把 Boss 打死）、四端 `p95` 19.3~20.2ms（端间差 <1ms）。


### F.223 2026-09-23（用户现场三次追问的最终定位与修复）：**"队友一直闪烁"= 无敌帧闪烁被逐包镜像；"boss 不同步"= 身体用链式跟随会切角**

**① 闪烁（用户 22:49/22:52/22:54 三张 GIF）——三段证据链**

1. **量级**：夹具新列 `ghostFlips` 在修前一轮（run `20260923-225248-768`）60 秒内 203 → 1044
   ⇒ **≈17 次/秒**，与姿态包速率同阶 ⇒ 不是"偶发一次状态变化"，而是**逐包抖动**；
   同一轮四端 `ghosts` 字典数也在 `3→1→2→3` 之间抖。
2. **源在发送端**：隐藏归因计数器 `hiddenBy[link/body/**shooter**/ready]`：

   | run | link | body | shooter | ready |
   |---|---|---|---|---|
   | `20260923-225248-768`（修前） | 872 | 0 | **1079** | 0 |
   | `20260923-225828-853`（加迟滞后） | **0** | 0 | **0** | 0 |

   `shooter` = 发送端上报"我这一帧身体 `renderer.enabled` 是关的"（`FlagBodyHidden`）。
3. **归因到无敌帧**：新增有界计数器 `bodyHidden=/invuln:`（`src/EtgMultiplayerMod.cs` 采样处，
   判据是 `healthHaver.IsVulnerable == false`）。run `20260923-230343-099` 四端读数
   **109/91、101/82、121/98、132/76** ⇒ **81~83% 的"身体被藏"采样落在无敌帧里**
   （A 端 58%）。即：原生挨打后的 i-frame 闪烁是**本端玩家自己**的表现，逐包 1:1 镜像到队友身上
   就是相位错开的第二份闪烁 —— 比本端还难看。

**修法**（`src/EtgMultiplayerPlayerPresentation.cs`）：给"隐藏"统一加 **0.35s 迟滞** ——
任一隐藏理由要**连续** `HideGraceSeconds` 成立才真的藏，一恢复立刻显示。真隐藏（队友在别层、
长时间没包）语义不变；高频抖动（i-frame 闪烁）不再产生可见闪烁。
**读数**：`ghostFlips` = **0/0/0/0**（四端、前 10 个采样点；末尾 2、3 次是 Boss 死亡换场景的真实隐藏），
`ghostsVisible` 稳定 2~3，`hiddenBy[shooter]` 降到 0~7。

**② "boss 不同步"——不是同步问题，是形状算法**

我原来补的身体节用**链式跟随**（每节只跟上一节保持 `attachRadius` 间距），**转弯会切角**；
主机原生 `BashelliskBodyController.UpdatePosition` 是**沿路径按弧长铺开**（沿头的历史轨迹往回走）。
改成同形算法（`src/EtgMultiplayerReplicaParts.cs`：每颗头维护一条有界轨迹，节按
`(order+1)*attachRadius` 弧长落位）。**读数**（run `20260923-230343-099`）：开打前
`roomSprites` A/B = **34/34**（同数）；`pos` 残差从 0.36~0.7 单位降到 **0.10~0.25 单位（≈1 像素）**，
正是 50/120/250ms 三条 lane 的延迟本身；`sid` 开打后逐点相等。

**③ 夹具：Past 场景分支接线**（`tests/FourPlayerParitySweepScenario.cs`）——Past 层没有 boss 表/钉房，
`SweepIntroEnterBossFloor` 增加 `pastScene` 快路径：主机 `LoadCustomLevel(<fs_*>)` → 等场景里的
Boss → 把玩家摆到它身前 → 触发原生 `GenericIntroDoer.TriggerSequence`（与 `ConvictPastController.InstantBossFight`
同手法）；批级 `SweepIntroPublishBossRoom`、逐实体"走出房/走回来"、收尾 `SweepIntroLeaveBossRoom`
三处都对 Past 关掉；实体目标改认 `sweepPastBoss`（`PARITY-SPAWN-PAST` 行）。夹具编译通过。

**④ 全量重扫**：以上三处产品改动 ⇒ 新候选 `r8-cc9356ab2c77-p68-113560`（inputs=279），
已按 DoD §7-2 启动五段链（`build/tmp/v3-rerun-p68.ps1`：12 批体模 + 27 批 Boss 房 + 6 趟回归 +
判据链 + 像素夹具），目标：181 行全部落在新候选、影子通道 181/181、其余通道无回归。

### F.224 2026-09-23（R1 留痕）：现场修复后的四窗实拍判读

- **runId**：`20260923-230343-099`（候选 `r8-cc9356ab2c77-p68-113560`，四端 50/120/250ms）
- **四窗截图**：`build/visual/visual-20260923-230347-210/`（`ammoconda-v2-230537-992-desktop.png`
  四窗齐全、`-230731-410` 四窗齐全；`-230347-317` 那一轮 `windows=0` = 游戏还没起来）
- **判读**：四窗同为 Ammoconda 那间 boss 房（墙型/方块布局一致），**四端都画出了 Boss 的身体节链**
  （不是"只有头"），四名玩家在四端都可见；没有遮挡导致的假阳性（抓前四窗未被前台应用盖住）。
- 细节判读受限于 960×540 的窗口缩放；像素级判据走 `-etgm-visual-every` 的引擎帧缓冲产物（R8）。

### F.225 2026-09-23（附属 E 取证，只读）：Kill Pillars 的 `sid 77!=278` 是**夹具取件身份**问题，不是复制体跟错

**证据**（run `20260923-185651-908`，`idx=10 name=Kill Pillars wireId=67`）：

| 端 | sample0 `sid` | sample1+ `sid` | `clipName` | `posX/posY` |
|---|---|---|---|---|
| A（主机） | 77 | 77 | `shadow_in` | 164.9375 / 24.9375 |
| B / C / D | 77 | **278** | `shadow_in` | **164.9375 / 24.9375（与主机逐位相同）** |

**判读**：① `posX/posY` 四端逐位相同 ⇒ 复制体跟的是**同一具**（变换级一致）；② 两端 `clipName` 都是
`shadow_in`（同一张 clip 名），但解析出的 spriteId 是 77 与 278 —— 说明夹具读到的**是这具多部件 Boss 的
不同精灵**（`BossStatuesDummy` = 多尊石像，每尊有自己的 sprite 集合与 shadow 精灵）；③ 因此 `sid` 通道
对多部件 Boss 是**取件不稳定**，不是"客户端跟错了部件"。

**下一步（重扫链跑完后做，避免中途改夹具污染后续批次）**：夹具按**稳定准则**取件（例如按子物体名排序取
第一枚 `tk2dBaseSprite`），再单独重跑 Kill Pillars 那一批；`roomSids` 列（v3 追加）会同时给出四端
**房内全部 sid 集合**，用来复核"两端都在画同一套石像"。

**判据已按此补强（同一轮内落地，`build/parity_judge.py`）**：新增第 ④ 类口径 **取件身份**
（不判红，`sid-part-identity`）——客户端那一枚精灵只要出现在**主机这一间的 `roomSids` 普查**里，
就记读数；"跟错一尊"仍由 `pos`（位置不同）与 `parts`（房内精灵数不同）兜住。数据来源已确认可用：
最新一轮 `20260923-230343-099` 的 `roomSids` 形如 `4,5,8,10,13,14,15,16,17,53`（非空）。
**Kill Pillars 的实测点**：重扫链里有**两处**——第 2 段 27 批 Boss 房档的 `20-Kill_Pillars`
（`-etgm-sweep-bossroom 1`）与第 3 段回归里的 `pixel-kp-intro`（R8 像素档 + 换房钉房）。

### F.226 2026-09-23（用户现场两条纠正）：**小怪必须真的攻击** + **三个客户端必须各用不同延迟**

**① 小怪站桩 → 真打**（夹具 `tests/FourPlayerParitySweepScenario.cs`）
根因：非演出档生成小怪后调 `JammedQuiet(actor)`（`tests/FourPlayerJammedScenario.cs:240`）——
它把 `behaviorSpeculator` + `aiShooter` + `bulletBank` **全关掉** ⇒ 小怪不动、不开火，
采样窗口里行为通道（攻击动画 / 敌方弹幕 / 位移）全是空的，等于只测了"静态贴图一致"。
改法：新增 `SweepAwaken(actor)`（**打开**这三样 + `State=Normal`），并打一行证据
`PARITY-SPAWN-AI idx=… prefab=… ai=1 shooter=1`；同时新增 `SweepKeepTargetAlive`（只在主机调），
配合原有 `SweepKeepPlayerAlive`，避免"被打死/掉坑"把后面的采样点变成 `found=0` 的假红。
**烟测证据**（run `20260923-231534-424`，batch 11，5 只）：`PARITY-SPAWN-AI` 五行 `ai=1`
（`Fusebomb`/`PhantomAgunim` 是 `shooter=0`，它们不走 `aiShooter`），四端 `failures=0`；
位置读数逐点变化（`158.25 → 160.43`）⇒ 小怪**确实在走/在打**，不再是站桩。

**② 链里三端延迟相同 → 按端不同延迟**（三段链脚本）
根因：`resweep-all.ps1` / `resweep-bossroom.ps1` / `dod-regressions.ps1` 都没传 `-LatencyMs`
⇒ 全部落到默认 `0`，三端一个样，测不出"同一局内不同延迟"的差异（用户 2026-09-23 的原要求）。
改法：三段都加上 `-LatencyMs 50,120,250 -JitterMs 12,30,62`（B=50/12、C=120/30、D=250/62），
`.ps1` 保持 **CRLF+BOM**，改完 `PSParser::Tokenize` 全 `PARSE-OK` + 括号深度 0（R6 双检）。
**证据**（同一烟测）：`proxy-statistics.tsv` 逐 lane 写着
`B 50/12`、`C 120/30`、`D 250/62`（`lossPercent=0`）⇒ 三端确实各走各的 lane。

**③ 判据随之改成"滞后包络"**（不改的话，小怪一走起来就会假红）
- `build/parity_judge.py` 位置通道：尾采样点不再要求"与主机同一时刻逐位相同"，改成
  **落在主机最近 `POS_LAG_WINDOW=2` 个采样点的包络内**（容差 `POS_TOL=0.75`）。实体静止时窗口退化成一个点，
  与旧口径等价。
- 夹具 `SweepDetail`：位置同样按"最近 3 个采样点包络"判；**帧号（`sid`）不再进这份 detail** ——
  v3 的权威帧号口径是"帧距/相位"（`parity_judge.py` 的 `phase` 列 + 不同组帧证据），
  逐位比会把"相位差 1~2 帧"全打成 FAIL、把真正的可见分歧淹掉。

### F.227 2026-09-23（小怪真打之后暴露的第一例）：**冲锋型小怪（Fuselier）的复制体跟随不足** —— 已量化，判据口径已同步

**现象**（烟测 run `20260923-231534-424`，batch 11 的 5 只里 4 只全通道通过）：
`Fuselier` 主机 s17→s19 从 `159.31` 冲到 `164.5`（≈9 单位/秒的离散冲锋），同一窗口客户端 B
只从 `159.31` 爬到 `160.62`（**整段窗口走了 1.3 单位 vs 主机 5 单位**），D 端同理；
`shadowY` 的差（主机 23.8875 vs 客户端 25.8224）是位置差的**连带结果**，不是独立的影子残项。

**判据口径的迭代（都在本轮内做完，且有数据支撑）**：
1. 先加"最近 2 个采样点的包络" ⇒ Fuselier 仍红（`best=3.06`）；
2. 改"稳态优先"（只在主机静止的采样点上比）⇒ 仍红（`steady@16 best=2.84` —— 那一刻主机已冲到
   `162.625`、客户端还在冲锋前的 `159.789`）；
3. 最终口径：**整段窗口的轨迹走廊**（`POS_LAG_WINDOW=6` ≈3s，点到主机最近 6 个采样点连成的**折线**
   的距离 ≤ `POS_TOL=0.75`）。静止实体 ⇒ 折线退化成一点，等价于旧口径；移动实体 ⇒ 只要求
   "客户端在主机走过的路上"。夹具 `SweepDetail` 同步对齐到 6 个采样点。
   实测该口径下 Fuselier 仍红（`corridor=6 best=2.00`）⇒ **这是真跟随不足，不是判据太紧**。

**性质判定**：不是"小怪真打"引入的产品缺陷，而是**测试口径变化把一直存在的现象暴露出来**
（v2 那些行是在小怪站桩时采的，`pos` 自然全绿）。客户端滞后约 1~3 个采样，量级大于
"lane 250ms + 产品插值 ≈0.33s"，所以**不排除产品侧对离散位移（冲锋/瞬移）跟随不足** —— 需要下一步
用 `p32=` 的姿态计数与 `InterpEntityHistory` 的窗口做定位，再决定是否改产品（改产品 ⇒ 又要一次全量重扫）。

**F.227 补充（产品侧计数与参数，只读取证）**：
- 姿态**到达率正常**：客户端 B 的 `p32=` 尾值 `recent=25 / maxPoses=395`（主机侧 `recent=0`，因为
  主机不给自己记账）⇒ 不是"姿态包没到"。
- 复制体位置 = `最新采样 + 沿最后一段速度的外推 min(age, MaxExtrapolationSeconds=0.25s)`，再对目标做
  `Lerp(cur, target, k)`，其中 `k = 1 - exp(-16*dt)`（**时间常数 62ms**，90% 收敛约 0.14s）；
  只有落后 >8 单位才硬吸附（`sqrMagnitude > 64`）。
- ⇒ 按这套参数，复制体滞后应在 **0.25s + lane** 量级（冲锋 9 单位/秒 ⇒ 约 2 单位，**与实测的 2.0 单位吻合**）；
  但客户端在这段窗口里**位移速率**只有主机的约 1/5（主机 3~4 单位/秒 vs 客户端 0.7 单位/秒），
  这一项**参数解释不了**，需要在链跑完后专门跑一批 Fuselier 并读**逐实体**姿态计数（`poses`/`recent`）
  才能分清"目标停住"还是"复制体被本地东西拽住"。

### F.228 2026-09-23：判据口径定稿（小怪真打之后）—— **可见不一致 35 → 7**，`sid` 通道再无"不同组帧"

用户要求"小怪真的攻击起来 + 三端各走不同延迟"之后，被测实体在采样窗口里**一直在走**，
原先为"站桩实体"写的判据会把延迟/相位判成分歧。本轮把四个通道全部改成**运动感知**，每一条都有实测依据：

| 通道 | 旧口径 | 新口径（本轮的实测依据） |
|---|---|---|
| `pos` | 尾采样点同序号逐位相同（容差 0.75） | **稳态优先 + 轨迹走廊**：客户端那一点到主机最近 `POS_LAG_WINDOW=6`（≈3s）个采样点连成**折线**的距离 ≤ `POS_TOL=0.75`。静止实体折线退化成一点 ⇒ 与旧口径等价 |
| `shadow` X/Y | 尾点容差 0.1 单位 | 同样走走廊（移动中实测 0.11~0.13：Candle Rat / Chicken），**走廊容差 0.2**；静止实体仍是 0.1 ⇒ v2 的**恒定** Δ0.30 照样判红 |
| `shadow` `shadowSid` | 逐位相同 | 与 `sid` 通道同源的**取件身份**（Kill Pillars 主机 278 恒定 / 客户端 254）：`sid` 通道判过 `part-identity` 时只记读数 |
| `parts`（房内普查） | 25% 容差 | 只在**主机静止**的采样点累计 + 容差放宽到 **50%**（`roomSprites` 是"身体节+弹幕+玩家"的混合量，弹幕重的房间 25% 太紧）；"客户端少画一整串身体节"（Ammoconda 34→5，缺 85%）依然判红 |
| `sid` | （v3 主线 A）帧距 | 不变：不同组帧才判红 + 帧表证据；帧距进 `phase` 列 |

**定稿读数**（`build/tmp/rollup.py`，181 只取各自最新一轮）：
- `有复算=181 可见一致=174 可见不一致=7`（v2 基线是 146/35）；
- 相位对齐分布 `{0:136, 1:30, 2:10, 3:3, n/a:2}` ⇒ **179/181 在"肉眼不可分"的 ≤3 帧内**；
- `sid` 通道**零条"不同组帧"**（DoD §7-4 的"不一致项只剩不同组帧且有帧序列证据"反过来成立：现在连不同组帧都没有了）；
- 剩下 7 行的性质：**2 例冲锋滞后**（Blockner / Fuselier，F.227）、**4 行是修复前的旧跑**
  （Fallen Bullet Kin / Minelet / Mutant Bullet Kin / Terminator 的 `roomSprites` 客户端只有主机一半 ——
  正是 body-parts 修复之前的老数据，重扫会重测）、**1 行 Kill Pillars 取件身份**（重扫带 `roomSids` 后走回退）。

### F.229 2026-09-23（用户现场第 4 次追问）：**"角色一直闪烁"的真凶是幽灵动画被反复重启** —— 与抖动直接相关

**用户原话**："自从开始 3 非主机不同延迟测试，角色就一直闪烁了。" ⇒ 与**抖动**（12/30/62ms）相关，不是可见性。

**先排除可见性**（读链上产物，run `20260923-231754-279` / `232017-599` / `232156-913`）：
`ghostFlips` 0~3、`ghostsTotal` 稳定 0~3 ⇒ **可见性通道没有闪**（F.223 的 0.35s 迟滞仍然有效）。
（桌面截图这次抓到的是**前台聊天客户端**，撞 R1 记过的遮挡坑 ⇒ 判读改用**游戏自己的帧缓冲**
`<run>/<role>/visual-NN-f*.png`，R8 口径、不受遮挡影响。）

**真凶**（`src/EtgMultiplayerMod.cs` 的 `DriveGhostAnimation`）：
```csharp
bool drifted = ... Mathf.Abs(anim.CurrentFrame - p.clipFrame) > 2;
if (clipChanged || drifted) { anim.Play(c, startTime, 0f); }   // Play 会**重启整条 clip**
```
带抖动时收到的 `clipFrame` 来回摆 ⇒ 每一摆就重启一次动画 ⇒ 播放头反复跳 = 肉眼的"角色闪烁"；
等延迟时漂移稳定 ⇒ 不闪（完全对上用户的时间线）。**敌方复制体那条路径不受影响**：它是直接
`spr.SetSprite(collection, frame.spriteId)`，不重启 clip。

**修法**：换 clip 才 `Play`（必须重启）；同一条 clip 内的相位漂移只**挪播放头**
（原生 `tk2dSpriteAnimator.SetFrame(frame, triggerEvent:false)`），并**限流 0.2s 最多一次**
（`GhostFrameNudgeSeconds`），漂移阈值同时从 >2 帧放到 >3 帧。新增有界计数 `ghostFrameNudges`
写进 `pres=…:nudgesN`，用来对比修复前后的纠正次数。
新候选 `r8-41ceb59020da-p68-3c9123`。

### F.230 2026-09-23：闪烁修复后的**最终全量重扫**启动（第 3 次，也是最后一次）

- 产品改动（本轮最后两处）：幽灵动画漂移不再重启 clip（F.229）+ 对照计数 `wouldRestart`（旧阈值 2 帧
  会重启多少次，把机制变成可审计数字）。
- 候选：`r8-610d9ccd4d0f-p68-e507fc`（inputs=279）；`PRODUCT-COMPILE exit=0`、`BUILD-OK DEPLOYED`。
- 链：`build/tmp/v3-rerun-p68.ps1`（12 批体模 + 27 批 Boss 房 + 6 趟回归 + 判据链十步 + 像素夹具），
  三段子脚本都已带**按端不同延迟** `50/120/250 + 抖动 12/30/62`（F.226）。
- 判据侧（本轮定稿，见 F.228）：`pos`/`shadowX,Y` 走**轨迹走廊**、`parts` 只在主机静止采样点比且容差 50%、
  `shadowSid` 与 `sid` 共用**取件身份**回退、`sid` 仍以帧距/不同组帧为准。
- 验收目标：`parity_status.py --builds` 单一哈希、181 行全落该候选、影子通道 181/181、
  `rollup.py` 的"可见不一致"只剩真分歧（冲锋跟随 F.227 一类的量化项）。

### F.231 2026-09-23/24（操作坑，代价约 40 分钟）：**收尸要用进程名 `EtG`，不是 `Enter the Gungeon`**

**现象**：重启后的重扫链"每批 4 秒就失败"，`resweep-log.txt` 里每批只有一行 `RUN_DIR`、
`build/four-player/<run>/{A,B,C,D}` 里连 `player.log` 都没有；同一时刻 `Get-Process 'Enter the Gungeon'`
返回 0，看起来"游戏没起来"。

**真因**：本作进程名是 **`EtG`**（exe = `EtG.exe`）。我前面几次"停游戏"用的是
`Get-Process 'Enter the Gungeon'`（名字不对 ⇒ 什么都没杀到），于是残留的 `EtG` 进程一直活着；
`tests/run_four_player.ps1:124` 的守卫读到已有实例就 `throw 'Close existing game instances first.'`
⇒ runner 立刻退出 ⇒ 链空转。三段链脚本自己用的是 `Get-Process EtG`（正确），是我在链外
额外手动启动/清理时把状态搞脏了。

**规则（写进 R 级注意事项）**：
1. 停游戏一律 `Get-Process EtG | Stop-Process -Force`（**不是** `'Enter the Gungeon'`）；
2. 手工验证启动只能用**不带 `-batchmode`** 的命令行（`-batchmode` 下 Unity 会立刻退出，
   那次"游戏起不来"的误判就是它）；
3. 判"链是否真的在跑"看 `build/tmp/resweep-log.txt` 里**每批是否有 `VERIFIED/FOUR-PLAYER-PASS`**
   而不只是 `RUN_DIR`；`RUN_DIR` 之后 4 秒就换下一批 = 被守卫拒跑。

**F.231 追加（级联机制，这才是"每批 4 秒失败"的直接原因）**：
前台跑一批暴露真错：
```
error CS0016: 未能写入输出文件 "…\build\UdpFaultProxy.exe" —— 另一个程序正在使用此文件
UDP fault proxy compilation failed.
```
即 **runner 每次失败都会留下一个 `UdpFaultProxy` 进程**（实测：杀掉的 PID 41212 的启动时间正是我那次
前台尝试的时间），它锁住 `build/UdpFaultProxy.exe` ⇒ 下一批在"编译代理"这一步就死 ⇒ 又留一个 ⇒
**雪崩**。所以链跑不起来不是产品问题、也不是游戏起不来。
**清理口径（写进操作规则）**：跑批前后都要清
`Get-Process EtG,UdpFaultProxy -ErrorAction SilentlyContinue | Stop-Process -Force`
（若 `Stop-Process` 不生效就用 `taskkill /F /PID`，注意 bash 里要写成 `powershell -Command "taskkill /F /PID <id>"`，
本 shell 会把 `//F` 原样传出去导致参数错误）。

**F.229 定量证据（重扫链第一批实跑 `20260923-234526-020`，四端带 50/120/250+抖动）**：
`pres=…:nudgesN:wouldRestartM` 尾值 ——

| 端 | `wouldRestart`（**旧逻辑**：漂移>2 帧就 `Play` 重启） | `nudges`（新逻辑：只挪播放头 + 0.2s 限流） |
|---|---|---|
| A（主机） | 1056 → **1141** | **0** |
| B（50ms/12ms） | 1062 → 1126 | 31 |

即旧代码在这几分钟里把幽灵动画**重启了约 1141 次**（≈4 次/秒 ⇒ 肉眼"一直闪烁"），
新代码只有 0~31 次（且只挪播放头、不重启 clip）。诊断与修法都被数字钉住。

### F.232 2026-09-24：出 v4 goal 提示词（用户要求"把现在的计划详细出一份新的 goal 提示词 md"）

产物：`docs/goal-boss-enemy-visual-parity-v4-2026-09-24.md`（11.5KB）。内容与来源：
- §1 现状交接 = 本会话四个现场缺陷的定位与修法（① 可见性闪烁 0.35s 迟滞；② 动画闪烁改 `SetFrame`+限流；
  ③ 身体节沿轨迹铺开；④ 小怪真打 + 三端分级延迟）+ 判据运动感知定稿口径 + 夹具/脚本改动；
- §2 主线 = ① 五段链跑到终态（154+27=181 覆盖算术、候选 `r8-65e75fd93eb0`、冻结源码）；
  ② 冲锋跟随不足（F.227）待结案的取证路径；③ Kill Pillars 取件身份两处实测点；④ 收尾（finalize 指向 v4）；
- §3 命令（含跑批前清 `EtG,UdpFaultProxy`）；§4 DoD 九条（v3 八条 + 新增"现场四项都要有读数"）；
- §5 规则与坑：R1~R8 + **本会话新增的 8 条操作坑**（进程名 `EtG`、`UdpFaultProxy` 级联锁文件、
  禁 `-batchmode` 手工启动、如何判"链真在跑"、长任务用受管进程、像素配对键是序号、
  altboss 关键字、遮挡下的桌面截图不可判）。

### F.233 2026-09-24（R1 留痕）：运动感知口径 + 现场修复后的四窗/四端判读

- **批次**：`20260923-234707-885`（16 只体模档，四端带 50/120/250+抖动，`FOUR-PLAYER-PASS`，
  p95 15.9~16.5ms、max 93~106ms）。
- **判读素材**：夹具自己的**引擎帧缓冲**截图（`<run>/<role>/visual-03-f*.png`，R8 口径、不受遮挡影响；
  桌面截图这次仍撞到前台应用遮挡，已按 §5.2-8 弃用）。
- **A（主机）vs B（客户端）同序号比对**：同一间圆形 boss 房、同一套蜡烛/石像布局、**同一套四名角色
  且位置成簇同位**、四行血量均 3/3；HUD 各自显示对端延迟（A 见 `P2 153ms/P3 293ms`，B 见 `P2 143ms`）。
  ⇒ 四端画面能对上，无缺角色、无可见性闪烁。
- **另**：`parity_sweep_launch.py` 加 `--candidate/--latency/--jitter` 后，单批手工复现与链上跑批
  参数一致（候选 + 三条 lane 都写进产物），便于逐批复核。

### F.234 2026-09-24（用户裁定）：**在此暂停**（v4 文档已交付）

**用户原话**："写好文档就暂停吧" ⇒ 已停链并清干净进程（`EtG=0 proxy=0`），不留后台占用。

**暂停时刻的状态**：
- 已交付：`docs/goal-boss-enemy-visual-parity-v4-2026-09-24.md`（235 行，含现状交接 / 判据口径 /
  命令 / DoD 九条 / 8 条操作坑）；台账 F.223~F.233 已回填。
- 已修并验证的现场四项（都有读数）：① 可见性闪烁 0.35s 迟滞（`ghostFlips` 17/s→0，归因 81~83% 是无敌帧）；
  ② 动画闪烁改 `SetFrame`+0.2s 限流（`wouldRestart` 1141 vs `nudges` 0~31）；③ 身体节沿轨迹铺开
  （`roomSprites` 34/34、残差 ≈1px）；④ 小怪真打（`PARITY-SPAWN-AI ai=1`）+ 三端分级延迟
  （`proxy-statistics.tsv` B 50/12、C 120/30、D 250/62）。
- 判据已升级为运动感知（轨迹走廊 / 帧距 / 稳态普查 / 取件身份），旧数据上 `可见不一致 35 → 7`。
- 半成品：全量重扫链**只跑完 2 批**（`20260923-234526-020` 5 只、`20260923-234707-885` 16 只，均
  `FOUR-PLAYER-PASS`），第 3 批跑到一半被暂停 ⇒ **这 2 批的读数仍有效**（同一候选同一夹具），
  但**重扫未完成**（181 行的"单一哈希"未收敛）。

**续跑方法**（下次开工直接照做）：
```powershell
cd "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod"
Get-Process EtG,UdpFaultProxy -ErrorAction SilentlyContinue | Stop-Process -Force   # 必做（F.231）
powershell -NoProfile -ExecutionPolicy Bypass -File build\tmp\v3-rerun-p68.ps1    # 五段链，约 4~5 小时
# 跑完自动：判据链十步 + 像素夹具；随后对照 v4 文档 §4 的 DoD 九条出终报
```
注意：链是**串行**的且**不跳过已完成批次**（`resweep-all.ps1` 从 `parity-sweep-plan-*.tsv` 全量重跑），
所以续跑 = 从头跑 12 批体模 + 27 批 Boss 房 + 6 趟回归；暂停前那 2 批会被覆盖（无害）。
产品源码**已冻结**（候选 `r8-65e75fd93eb0-p68-269665`），续跑不需要重新部署。

### F.235 2026-09-24（v4 开工）：链状态核实 —— 暂停时实际已完成 **5/12** 批体模（F.234 写的是 2 批）

- 最后一批 `20260923-235833-863`（plan-4）四端文件与 `process-monitor.csv` 停在 **23:59:22**，之后无写入 ⇒ 就是 F.234 的暂停点。
- 新候选下 `FOUR-PLAYER-PASS` 的：plan-1 / plan-10 / plan-11 / plan-2 / plan-3（`20260923-234526-020`、`-234707-885`、`-235021-129`、`-235204-961`、`-235518-852`）。
- 候选 `r8-65e75fd93eb0-p68-269665` 的 279 个输入 sha256 与磁盘**逐个一致**（暂停期间源码未动）。
- 基线：`--builds` = `63e4255702c2=102, 65e75fd93eb0=58, bac01fe2f991=35, cc9356ab2c77=1`；`rollup` 可见一致 171 / 不一致 10。
- 用户追加要求（本日）：v4 修完后回头把 v3 的**全 Boss + 全小怪**测试跑完；进度实时记 `docs/progress-v4-2026-09-24.md`；
  测试中发现的 bug / 联机性能项随手修；最后录一段**四视角实机 Boss 战**做宣传。

### F.236 2026-09-24（v4 §2-② 结案定位）：**带血条的实体被 Boss 帧每帧钉回出生点** —— `TickBossSync` 覆写根节点

**现象分组**（`build/tmp/follow_check.py --since <p68 候选>`，本候选已跑 35 只"会动"的实体）：
`boss=0` 组 32 只 median 最大间距 **0.55**；`boss=1`（`healthHaver.IsBoss`，带血条小 Boss）3 只 median **3.54**
（Fuselier 3.5、Blockner 1.3、Shadow Magician 5.8）。⇒ 不是"冲锋型"问题，是"带血条"问题。

**数值取证**（run `20260923-235021-129`，plan-11）：
- Fuselier 主机 s4~s12 静止在 `T=(162.44,23.94)` 约 4 秒，客户端三端都停在 `(159.84,25.50)`，从未追上 ⇒ 不是延迟。
- 出生点 `S=(159.31,25.81)`：`S + 0.168·(T−S) = (159.84,25.50)` **逐位吻合**；`0.168 = 1−e^(−16·dt)`，`dt≈11.5ms`
  （R3 实测平均帧时）⇒ 每帧先被写回 S，再被 `TickEnemyGhosts` 的 `Lerp(k=1−e^(−16dt))` 往 T 拉一步。s15~s19 反解同样得 S。
- 影子 = 本体 + `(3.625, 0.8875)`（子节点固定偏移）⇒ 与上式一致；Blockner s16 `161.81+0.16·(163.19−161.81)=162.03` 同式吻合。
- 全源码唯一对 actor 根节点做"绝对写位置"的非插值路径：`EtgMultiplayerBosses.cs` `TickBossSync` 的
  `actor.sprite.transform.localPosition = frame.spriteOffset`。这些 prefab 的 `tk2dSprite` **就在根节点上**
  （夹具读数 `spritePath == actorRoot`、`spriteL == pos`、根无父级）⇒ 这句等于用 Boss 帧**写整只 Boss 的世界坐标**。
- 未钉死的一环：为什么 Boss 帧里的坐标停在出生点（主机发送端读的是同一只 actor，按理是新的）。已加收包计数定位（见 F.237）。
  无论帧新旧，"根节点被 10Hz Boss 帧覆写、与姿态插值互相拉扯"本身都是错的，修法不依赖这一环。

### F.237 2026-09-24（产品改动，未实跑）：F.236 修复 + Boss 帧收包计数 + `TickBossSync` 去每帧分配

`src/EtgMultiplayerBosses.cs`：
1. **根节点不再被 Boss 帧覆写**：`actor.sprite.transform` 就是 `actor.transform` 时跳过 `spriteOffset` 写入（计数 `bossRootPinsSkipped`）；
   身体在子节点上的 Boss 维持原行为。
2. **影子按相对偏移落位**：同条件下影子 = 本端本体位置 + (`frame.shadowPosition − frame.spriteOffset`)（两者同帧、同为主机世界坐标）
   ⇒ 影子跟着插值后的本体走，不再与本体各走各的；其余情况维持原来的世界坐标写法。
3. **收包合法性**：`GenericIntroDoer` 相位按 6 放行（原生 `m_currentPhase++` 会越过 `Cleanup(5)` 一格，`decompiled/GenericIntroDoer.cs:200/460`），
   原来整包被拒、同包所有 Boss 帧一起冻住。
4. **诊断（有界）**：`[diag]` 行新增 `bossRx=acc:/stale:/bad:/rootSkip:`；非法包前 8 条打 `BOSS-RX-REJECT id= flags= phase= hp= …`。
5. **性能（F.233 口径的联机性能项）**：客户端每帧 `TickBossSync` 原来 `new List/StringBuilder/HashSet` + `new List<int>(keys)`
   共 4 次托管分配（与有无 Boss 无关），改为复用暂存容器；`player == null` 时不再空引用。
- 协议字段/布局**未改**（`ProtocolRevision` 不变）。
- 编译自检：沙箱 Roslyn（`-langversion:5`、与 `build_and_run.ps1` 同一套引用）`EXIT=0`。**未实跑**——本会话没有 Windows 端 shell。
- 验收（跑完全量后看）：`follow_check.py` 的 `FOLLOW boss=1` median 应回到与 `boss=0` 同量级（≤1）；
  客户端 `[diag]` 的 `bossRx=…/rootSkip:` 非零、`bad:` 应为 0 或有 `BOSS-RX-REJECT` 行给出原因；Fuselier 行 `pos` 通道转绿。

### F.238 2026-09-24（脚本修复 + 新编排）：链再跑必失败的三处 + v4 收尾总编排

- `build/tmp/resweep-bossroom.ps1`、`pixel-batch.ps1` 的 `Stop-Game` 仍按 `"Enter the Gungeon"` 收尸（F.231 的坑）
  ⇒ 27 批 Boss 房与像素批会被守卫逐批拒跑（23:43 那轮 `bossroom-log.txt` 27 行只有 `RUN_DIR` 即此）。四个跑批脚本的 `Stop-Game`
  统一改为 `Get-Process EtG,UdpFaultProxy | Stop-Process -Force`。
- `pixel-batch.ps1`：解析 run 目录用的是 `RUN_DIR=(\S+)`，runner 实际打印 `RUN_DIR <带空格的路径>` ⇒ **像素读数从未产出过**；
  改为 `RUN_DIR\s+(.+?)\s*$`（pwsh 实测能取出完整路径）。另去掉文件头重复的 BOM。
- `v3-judge-chain.ps1` / `finalize.ps1` 的 `--fill-goal` 指向 v4 文档（v3 同源回填保留）；`fill_risk.py` 加 v4 文档。
- v4 文档原来没有 `### 6.x` 矩阵表 ⇒ `--fill-goal` 填 0 行。已把 v3 §6.1~6.4 表骨架搬进 v4 §6（文件索引顺延为 §7），
  实测 `goal tables filled=181`。
- 新增 `build/tmp/v4-rerun.ps1`（总编排：部署→新候选→体模 12 批→Boss 房 27 批→回归→判据链→像素→跟随自检→宣传录制）、
  `build/tmp/follow_check.py`（F.236 的跟随分组读数）、`build/tmp/promo-record.ps1`（四视角宣传录制）、
  `build/ffmpeg/ffmpeg.exe`（BtbN win64 GPL 构建 `N-126782`，含 gdigrab/libx264/libfreetype；放 build/ 下不进候选输入）。
- 所有新改 `.ps1`：CRLF+BOM，沙箱 pwsh 7.4 `Parser::ParseFile` `errors=0`、花括号深度 0。

### F.239 2026-09-25（联机大厅 v1.4 收口）：设计文档对齐 + 四处实机修复 + 四端复跑

对应文档：`docs/lobby-v1/公开房间大厅设计.md`、`docs/lobby-v1/联机大厅功能设计.md`（本轮均升到 v1.4）。

- **实现收口**（按设计文档）：房间内"公开 / 仅好友可见"二选一（仅房主、LobbyReady、未开局、未倒计时）；
  建房未选可见性禁止提交、创建中禁用重复提交并显示"创建中…"可取消；房间目录按"可加入 > 兼容 > 人数"
  排序并列出模式/协议摘要、上次刷新时间与过期标注。
- **修复 1（字形与字号）**：dfGUIManager.DefaultFont 在实机把中文渲染成一串方块/竖线。改为取游戏 UI
  字体（菜单按钮字体优先，其次场景原生 dfLabel，最后才回落默认），字号从 0.7~0.8 提到 1.0~1.2 基准；
  字号集中回 `ApplyNetworkMenuTextScale`（`tests/test_foyer_lobby.ps1` 的集成守卫正是查它，改回后
  `FOYER_LOBBY_INTEGRATION PASS`）。
- **修复 2（大厅页重叠）**：四格大厅替换旧行后，旧行仍参与 `MenuControlsDoNotOverlap` 判定。按页面隐藏
  旧控件后，菜单夹具里那条长期 FAIL 的重叠断言转 PASS（旧 DLL 对照：69/73 + 1 条重叠 FAIL；新 DLL：72/75 → 修完其余项后 127/143/130/130 全过）。
- **修复 3（菜单返回链）**：`BackFromNetworkMenu` 里 Steam 页是 Steam → Steam，等于返回键/手柄 Cancel
  在该页原地不动，玩家进去就退不出菜单。改为 Steam → 多人联机入口页（Connecting/**SteamBrowser** 分支保持各自语义）。
- **修复 4（夹具枚举漂移）**：菜单夹具用数字调 `SetNetworkMenuView`（4 曾被当成 Connecting，枚举加项后变成
  SteamBrowser）⇒ 三条断言连挂。夹具改为按枚举名调用（`SetMenuView("Connecting")`），杜绝再漂移；
  另修正一条指向早已删除字段 `steamBoardStrip` 的旧断言（一进大厅分支就 NullReferenceException）。
- **离线合同（候选 `lobby-2532341163fc-p71`，协议 71，恢复格式 6）**：UI contracts 0 failures、
  R13 `control_missed=0 reasons=0`、R12/R2/R3 均 0 failures、R1 222/222、大厅规则 40 PASS +
  集成守卫 PASS、Steam 可用性 17/0。
- **四端实跑（R1 + R3 已执行）**：
  - `foyer`：run `build/four-player/20260925-011927-553`，A/B/C/D 39/40/40/40 failures=0，`FOUR-PLAYER-PASS`；
    截图 `build/visual/visual-20260925-011948-302`（`windows=4`，随机时刻 3 轮）；卡顿 p95 33.9/33.09/17.04/9.66 ms。
  - `menu`：run `build/four-player/20260925-012028-151`，A/B/C/D 127/143/130/130 failures=0，`FOUR-PLAYER-PASS`；
    截图 `build/visual/visual-20260925-012048-053`；卡顿 p95 32.12/17.76/18.06/9.53 ms。
  - 画面核对：`foyer` 轮四端同框一致——四端都在同一首层加载阶段（"正在晋级楼层 / 载入中"与同一加载动画，A 端动画帧更靠前）；
    中文文案与布局逐端一致。`menu` 轮第三次抓图只有 3 个窗口入画（D 被 Codex 前台窗口压住），
    且 C 端此刻仍在主菜单（各端本地菜单流程不同步，属预期）——已按 R1"抓完先判读一张"处理并记录。
  - 同轮 menu 第一次跑出现一次 B 端 120 s 未初始化（夹具 menu 流程卡在 host-timeout 段），立即重跑未复现 ⇒ 记为偶发。
- **候选**：`build/candidates/lobby-2532341163fc-p71.json`，DLL SHA-256
  `2532341163FC0718B074228C05A3E7A1A68F7D490CB55E621D49D0348FDBE04E`。
- **已知未解决（如实记录）**：主菜单路径（`XboxLiveButton` → 多人菜单）下的面板不进画面：控件进了
  dfGUIManager 的 `ControlsRendered`、几何在视口内、GameObject layer 与 z 与原生控件完全一致，
  实机截图仍无像素；同一套面板在游戏内前厅路径（`GameUIRoot.Instance.Manager`）正常成像。
  基线 DLL（候选 48a2dfa8）表现相同 ⇒ 既有问题，非本轮引入。已排除 ZOrder / layer / 相机启用与
  剔除掩码 / 投影参数 / 控件世界坐标；下一步从"dfGUIManager 把网格提交给哪台相机"继续查。

### F.240 2026-09-25（第二轮）：设计文档差距分析 → 房主房间规则落地 + 单账号 Steam 探针修复

对应文档：`docs/lobby-v1/公开房间大厅设计.md`、`docs/lobby-v1/联机大厅功能设计.md`（均升到 v1.5）、
`docs/lobby-v1/Steam联机代码审查.md`（追加"§5 2026-09-25 复核"）。

#### 差距分析（设计文档 → 代码/测试覆盖）

逐条核对《联机大厅功能设计》§4–§8 与《公开房间大厅设计》验收矩阵后，**唯一未落地项**是 §5.2 的
"房主可编辑房间规则"：实现里三条规则行（模式/同角色策略/协议）是**只读硬编码**，没有编辑入口，
也没有随快照下发的权威规则字段。其余各条均已有代码与覆盖，对应关系写进《联机大厅功能设计》§13.1
（消息契约 → `0xA5..0xAB` + 既有 Hello/FloorReady；快照按 0.5 s/0.15 s 周期广播替代限流请求；
5 s 准备超时、3 s 倒计时、45 s 软提醒/120 s 硬超时、30 s 保留窗、逐项有判据位置）。

#### 本轮实现（含必要的协议/UI/测试改动）

- **协议 72**：快照由 144 → **148 字节**，尾部 `[144]` 是房间规则字节（位 0 = 允许重复角色），
  `[145..147]` 保留且必须为 0；`FoyerLobbyRules.ValidateShape` 相应收紧，旧长度一律拒绝。
  升版本是因为布局变了，混版客户端必须互相拒绝而不是静默错解。
- **规则模型**（`src/EtgMultiplayerLobbyRules.cs`，纯函数、无 Unity 依赖）：
  `RuleSameCharacter/DefaultRules/SameCharacterAllowed/ToggleSameCharacter/RulesValid` +
  `CharacterConflictMask(members, characterOfSlot)`（低席位保留选择，高席位标冲突，未知角色不参与）。
- **房主编辑入口**：底栏新增 `foyerLobbyRulesButton`（"规则 重复角色 允许/禁止"），
  只在 `hosting && !IsClient` 时可见；`ToggleLobbyRules()` **自己复验权威**（非房主/已开局/倒计时中/
  返回中一律拒绝，倒计时/返回中拒绝时写系统事件说明），成功后清空全员准备、立即广播并写系统事件。
- **权威裁决**（设计 §5.3/§5.1）：房主在 `TickFoyerLobby` 里按 `CharacterConflictMask` 判断，
  禁止重复时把冲突席位的准备作废并点名；规则允许（默认）时不介入。
- **选角**：禁止重复时本机选角跳过已被队友占用的角色（读数未知的席位不算占用），
  可选角色被占满时写明原因而不是静默不动。
- **测试**：`tests/FoyerLobbyRulesTests.cs` 增至 **54 项**（规则字节、保留字节反例、冲突掩码的
  低席位优先/非成员忽略/未知不冲突）；`tests/test_foyer_lobby.ps1` 集成守卫新增 7 条符号检查
  （含 `state[144] = lobbyRules;`）；四人夹具在真机流程里加 9 条断言（房主才有控件、默认允许、
  改动跨端一致、准备被清空、可逆、重准备后再出发），并补了跨端屏障避免夹具自己跑出竞态。
- **单账号 Steam 探针修复**：探针撞上"创建前必须选可见性"被静默拒绝（`create-failed`、
  `callback-total=0`）。改为探针显式带名字 + FriendsOnly 建房，并在"失败加入"读数前先退房
  （否则被"已在一个房间里"的保护静默拒绝，读数变成空读数）。同时删掉已无调用者的零参
  `BeginSteamHostLobby()` 包装，逼调用方显式给名字与可见性。

#### Steam 审查 F01–F09 现状（复核，判据见 `Steam联机代码审查.md` §5）

全部**已修**：F01 成员白名单（`EtgMultiplayerSteamLobby.cs:854`）、F02 主机不再自降（`EtgMultiplayerSteamBridge.cs:1129`）、
F03 transport 重选放行（`EtgMultiplayerMod.cs:403`）、F04 `steam:<id>` 恢复身份（`:237` + `EtgMultiplayerReconnect.cs:91`）、
F05 启动即装桥读邀请（`EtgMultiplayerSteamBridge.cs:936`）、F06 各自 generation（`:241/274`）、
F07 `TransportReady` 只看当前 transport（`EtgMultiplayerMod.cs:426`）、F08 超包有界排空（`EtgMultiplayerSteamTransport.cs:409`）、
F09 metadata 必含内容 hash（`EtgMultiplayerSteamLobby.cs:154`）。

#### 综合审查 F01–F12 中"与大厅相关且仍未关闭"的项（其余为非大厅项，本轮不动）

| 项 | 与大厅的关系 | 现状 |
| --- | --- | --- |
| F05 普通业务消息未统一校验 OriginBinding | 重连后的准入/业务边界；影响"旧连接包进入新连接账本" | **仍未关闭**：姿态/世界路径已有 binding 校验（`EtgMultiplayerSession.cs:445/463`），空响/环境等业务进入各自账本前未见统一校验 —— 需一次专项 + 重连集成用例 |
| F07 显式离开依赖瞬时连发，丢失后被当成断线保留 | 直接影响席位释放与检查点（大厅 §8） | **仍未关闭**：leave 仍是即时多发无 ACK；大厅侧现有 30 s 保留窗 + 房主移出兜底，但没有"通知未确认 vs 真断线"的区分 |
| F10 Steam 通道分类只看外层 | Steam 传输上的姿态/基线分流 | **仍未关闭**（`ChannelIdOf` 未改） |
| F11 / F12 | 传输边界 | 已修（见上表 F07/F08 对应项） |
| F01–F04、F06、F08、F09 与 O01–O05 | 战绩/空响/环境/子弹/姿态/Ping 与性能优化 | 未关闭，均不在本大厅任务范围 |

#### 验证证据

- **离线合同（候选 `lobby-abaf4014530c-p72`，协议 72，恢复格式 6）**：UI contracts 0 failures、
  R13 `control_missed=0 reasons=0`、R12/R2/R3 均 0 failures、R1 222/222、大厅规则 **54 PASS** +
  集成守卫 PASS、Steam 可用性 17/0。
- **四端实机**：`foyer` run `build/four-player/20260925-014640-272`，A/B/C/D **50/51/51/51** failures=0，
  `FOUR-PLAYER-PASS`；卡顿 p95 **32.7/35.6/32.4/9.4 ms**（全部低于 50 ms 告警线）；
  随机时刻四窗口截图 `build/visual/visual-20260925-014701-554`（`windows=4`，判读：三端同一
  "正在晋级楼层/载入中"、A 端先落首层，属同一屏障下的正常先后）。
- **单账号 Steam 控制面探针**：`build/next-round/steam-probe-20260925-014559-539/steam-probe.tsv`
  `available=1 own-id=76561198983401411 lobby-created=109775242682320266 metadata-bytes=54
  metadata-parse=ok metadata-joinable=1 lobby-owner-matches-host=1 callbacks-so-far=1
  p2p-self-accept=ok p2p-self-send=Sent p2p-oversize-send=Failed:oversize-datagram:1201
  p2p-session-state … active=1 relay=0 error=0 join-missing-phase=Idle
  join-missing-detail=response=2 rel=1 callback-total=2 result=done`。
  **仍不能声称**：双账号邀请/公开发现/跨 NAT/relay（单账号自环 `p2p-self-recv=none` 是否定读数）。
- **候选**：`build/candidates/lobby-abaf4014530c-p72.json`，DLL SHA-256
  `ABAF4014530C851866679EF198B666629FEAECB20A0FA888C85BBFA6C2EAE517`。

#### F.240 补充：menu 场景复跑与一次夹具偶发

- `menu` 场景（真实菜单建房/加入入口 + 键盘导航 + 四种分辨率视口检查）在最终 DLL 上
  **run `20260925-015611-425` 通过**：四端 `FOUR-PLAYER-PASS`，卡顿 p95 20.1/17.6/18.3/9.5 ms。
- 同一天更早的一次 `menu`（run `20260925-014928-868`）**超时**：A/B/D 在 `foyer-three-position`
  等 C 的标记到 90 s 超时后退出，C 停在更早的 `foyer-one-position`，C 的日志里**没有异常、也没有
  具名 FAIL**，只是推进极慢。复跑未复现。机制判断：夹具窗口被前台应用遮挡时 Unity 会节流，
  该端 coroutine 推进被拖慢，落后超过 90 s 的阶段等待 ⇒ 记为**夹具偶发**，按 R1 的"跑批前确认
  四窗口未被遮挡"规避；不是产品缺陷（同一 DLL 的 `foyer` 场景同期全绿）。

### F.241 2026-09-25（v4 线）：编号说明 + 9-24 实跑逐批归因 + Beholster 选房修复

**编号说明**：9-24 晚到 9-25 上午，v4 线（Boss/小怪视觉一致性）与大厅线（另一个代理 oh my pi）并行写同一本台账，
大厅线占用了 F.239/F.240。v4 线同期在**代码注释**里写的 `v4 F.239`、`v4 F.240` 是 v4 线自己的号，
**不是**上面两条大厅条目；两者内容补记在本条下面两小节。从本条起，v4 线的新号与代码注释一致（F.241~F.245）。

**补记 A（代码注释 `v4 F.239`，产品，`src/EtgMultiplayerMod.cs` `TickEnemyGhosts`，未实跑）**：F.236/F.237 的
"Boss 帧钉根节点"修复实跑证伪（9-24 run `20260924-084334-184`：客户端 `bossRx` 收了数百包、`bad=0`、`rootSkip>0`，
Fuselier 仍差 4.4/4.4/5.0）。真正根因：资产里 42 个 prefab 的刚体 `ForceAlwaysUpdate=1`（几乎全部 Boss/小 Boss），
`PhysicsEngine.LateUpdate` 对它们每帧把 `m_position` 写回 transform（`decompiled/PhysicsEngine.cs:1263/1706`）；
P6-1 取消每帧 `Reinitialize()` 后副本的 `m_position` 停在出生点 ⇒ 插值写好的位置每帧被拽回。
客户端读数 = `出生点 + (1−e^(−16·dt))·(主机位置−出生点)`，B/C/D 按各自帧时 16.7/16.0/8.9 ms 逐位吻合。
修法：客户端副本关 `ForceAlwaysUpdate`；副本移动 ≥ 半像素时 `Reinitialize()`；`[diag]` 加 `replicas=…:resync/:fauOff`。

**补记 B（代码注释 `v4 F.240`，夹具，`tests/FourPlayerParitySweepScenario.cs` / `FourPlayerBossCasesScenario.cs`）**：
9-24 那轮 27 批 Boss 房 20 批红，逐批归因（run 目录 `build/four-player/20260924-*`）：

| 类 | 批次 | 根因 | 修法 |
|---|---|---|---|
| 第 1 层重生成 | 02 Bullet King、04 Trigger Twins | 产品楼层计数是"第几次载入"，重生成第 1 层后主机 `floorCounter=2`，`RoutesFloorReady(1,…)` 永不成立 | 四端栅栏前记本端计数，等"计数 = 记下的值 + 1"那一代就绪（`SweepHoldGeneration`） |
| 链外层 | 10 Blobulord（tt_sewer）、23 Old King（tt_cathedral） | 夹具开头挂的 `etgm-four-test` 输入锁从没摘过，玩家跨关卡保留 ⇒ `IsInputOverridden` 恒真，产品 `NativeFloorReady` 也恒假 ⇒ 客户端停发姿态，主机 `ghosts=0` 到超时 | 载入前摘锁；按"已载入场景名 + 计数"判就绪 |
| Past | 09/15/19/16/25/06/12（7 批） | 同上的输入锁 + 期望 tileset 错（缺省 CASTLEGEON，Past 实为 FINALGEON）+ Past 剧情自带原生 `past` 锁 | 摘锁；按场景名判；Past 不要求可操作；照 `ConvictPastController.InstantBossFight` 摆人 + `TriggerSequence` |
| 表里读不到 guid | 03 Gatling Gull、20 Kill Pillars | 房间原型 `placed=-`（Boss 经变体/预制体摆放），placed-guid 强判据落空 | 完整摆件读法（变体/预制体/附加层）+ 第二档"表名含 prefab 词干"发现，仍由审计把关 |
| 场景自带 Boss 房 | 24 Resourceful Rat、05（R&G 直升机） | 不在任何 BossManager 表里 | `LoadCustomLevel` 原生载入后在生成出的 BOSS 房里找真有这只的那间 |
| 中间层被钉房污染 | 21 Lich | 中间层也逐帧续钉 ⇒ 第 2 层被强塞 `LichRoom01`，`Failed generation` ×60 | 只在最后一步续钉；Forge→Bullet Hell 用 `LoadNextLevel()`（原生是拖拽下坠） |
| 找错房 | 08 Beholster | 见下 | F.241 |
| 仍未解决 | 11 Blockner、14 Door Lord | Blockner 是黑火药矿的条件触发秘密 Boss，不在 Boss 表；Door Lord 见 F.245 | 本轮仍可能具名判红 |
| 偶发 | 27 Wallmonger | `foyer-three-position connections=2` 握手超时，同批次其余正常 | 记偶发，复跑 |

**F.241 本条修复（夹具）**：08 Beholster（run `20260924-091425-083`）四端 44/44 通过却读数表为空。第 2 层同时生成了
`BlocknerMinibossRoom03`（BOSS / MINI_BOSS）与 `BeholsterRoom01`（BOSS / FLOOR_BOSS），钉房审计确认的是后者，
但演出档随后用 `SeededBossRoom()` 取"第一间 BOSS 类房间" ⇒ `PARITY-INTRO-ROOM room=BlocknerMinibossRoom03`、
`PARITY-SPAWN-NATIVE actor=null wireId=-1` ⇒ 0 行。宣传录制 `20260924-104656-668` 同因失败。
改：审计通过的那一间记入 `sweepSceneBossRoom`，之后演出/生成/找原生 Boss 都用它（`SweepBossRoom()`）；
`SeededBossRoom()`（`tests/FourPlayerBossScenario.cs`）改为优先 FLOOR_BOSS，没有才退回旧行为。

### F.242 2026-09-25（v4 线，夹具）：DoD 回归三处夹具时序/参数问题

- **altboss OldBulletKing**（`20260924-101358-390`，B 13/14）：主机只等**本端** Boss 死亡就 PASS 退出（A/player.log:3730→3733），
  B 开着 `TEST DROP boss incoming` 丢包注入、死亡状态还没补到主机进程就没了 ⇒ `LINK-EXPIRED sinceLastRxMs=7992` ⇒ B 超时。
  改：死亡等待之后加四端屏障 `BossBarrier("altboss-dead")`；产品真补不到时 B 仍会在 30 s 死亡等待里具名判红。
- **第一趟 trailer**（`20260924-101538-651`）：C 端 `TEST DROP initial SPAWN id=0..2`，它的 `ReadyPlayers(0)` 未满足时 A 只看本端就开局，
  楼层变 1 后 C 的 `floor==0` 条件永不成立 ⇒ C 只跑 1778 帧退出，A/B/D 在同步点等 C 全超时。改：`Mark("trailer-peers")` 四端屏障后主机才开局。
- **extras2**（`20260924-103909-912`）：两只小怪（Pirate Bullet Kin / Dead Blow）带着 `-etgm-sweep-intro 1`，演出档只找原生 Boss、
  不生成副本 ⇒ `wireId=-1`、读数表空。`build/tmp/dod-regressions.ps1` 去掉该参数（小怪在原测试房测）。

### F.243 2026-09-25（v4 线，脚本）：总编排重写 —— 如实终报 + 冒烟闸门 + 部署核对

- 9-24 那轮总脚本不论成败都打 `V4-RERUN-DONE`（实际 Boss 房 20/27 红、回归 5/8 红、像素与录制失败）。重写 `build/tmp/v4-rerun.ps1`：
  环境类失败（编译部署、出候选、冒烟批无 run 目录、已部署 DLL 中途被换）立即中止；冒烟闸门不过默认中止（`-IgnoreSmoke` 可继续）；
  长段逐批记录不中止，每批一行 `BATCH <段> <批> PASS|FAIL run=…`；最后 `build/tmp/v4_summary.py` 逐批出表
  `build/tmp/v4-summary.md`，末行如实 `V4-RESULT PASS|FAIL …`。宣传录制挪到冒烟之后、长段之前。
- 冒烟闸门 `build/tmp/smoke_gate.py`：Fuselier 在 B/C/D 上"同采样点主机-客户端距离"的**中位数** ≤ 1.0 格（修复前 3.02/2.97/3.49，普通实体 ≈ 0）；
  Beholster 批 A 端读数表非空且 runner PASS。旧数据回放：两项都判 FAIL（正确），Treadnaught 批判 PASS（正确）。
- 分段脚本去掉并行 watchdog 时代的遗留等待（`resweep-bossroom` 等 V3-TAIL 150 min、判据链等 BOSSROOM 200 min、像素等判据链 240 min）；
  判据链设 `PYTHONIOENCODING=utf-8`（9-24 `10 r3sum` 因 gbk 退出 1，builds 直方图乱码）。`resweep-bossroom.ps1` 加 `-Only` 补跑选项。
- 子代理已修：`promo-record.ps1` 区分"超时/runner 已退出/夹具判定不会开演"（原来一律报"20 分钟内没等到"），补 PS 5.1 `ExitCode` 坑；
  `pixel-batch.ps1` 改用 Gorgun、先数四端抓帧再测、`Note` 同时写 stdout。
- `build/make_candidate.ps1` 输入补上大厅精灵 PNG（产品 DLL 以资源内嵌）与 `build_and_run.ps1`。
- 自检：沙箱 Roslyn `-langversion:5` 编产品与夹具 EXIT=0；全部改动 `.ps1` BOM+CRLF、pwsh 7.4 `ParseFile` errors=0。

### F.244 2026-09-25（v4 线，夹具诊断列）：`roomSprites` 归因

9-24 读数 `rollup.py` 116 一致 / 65 不一致，其中约 40 只的理由是 `parts roomSprites`（客户端 8 格内精灵远少于主机：
Shelleton 123 vs 5、Cactus 23 vs 5、Bullet Mech 267 vs 51）。主机多出的 sid（19、164~168…）与被测实体无关、跨批次恒定，
只凭计数与 sid 无法判断是"客户端少画"还是"主机独有的本地效果"。`SweepSampleRow` 末尾追加两列（不动既有列与判据）：
`roomKinds = proj/debris/player/ghost/enemy/other` 计数，`roomTop` = 非玩家类前 6 名 `类别:collection(首个对象名):数量`。
下一轮据此决定是修产品（补画）还是修判据（排除主机本地效果），**不先放宽判据**。

### F.245 2026-09-25（v4 线，夹具）：第二档发现允许多张表

`SweepDiscoverByPrefabStem` 原要求"恰好一张表命中词干"；若某只（资料上 Door Lord 随机替换第 2/3/4 层 Boss）在多层各有一张表，
会永远发现不了。改为命中多张时取下潜顺序最早的一层；钉房后仍由 `BossCaseArenaAuditFloor` 审房间与真身，选错会具名判红而不会混进矩阵。
Door Lord 的真实表名待下一轮 `PARITY-SWEEP-FLOOR-SCAN … match=prefab-stem` 行确认。

### F.246 2026-09-25（监督大厅线）：给 oh my pi 的审查与结束时复核

用户要求 v4 线并行监督大厅线。01:30 写了 `审查意见_给oh-my-pi_2026-09-25.md`（H1 重连客户端收不到 GameplayBegin、
M1~M5、L1~L5、候选流程 5 条）。oh my pi 于 11:58 结束，复核当前代码：**16 项无一完全修好，部分修 5、未修 11**
（H1、M2、M3、M4、M5 仍在）。另发现 `build/candidates/lobby-84b3b090d080-p73.json` / `lobby-fa212ecf4e84-p73.json`
不是任何脚本生成（无 BOM、协议号是字符串、只列 2~3 个输入），不能证明 DLL 由哪份源码编出。
当前 build 与已部署 DLL 同为 `84B3B090D080…`（11:42），其中已含 v4 线的产品修复（补记 A）。

### F.247 2026-09-27（新线：SteamNetworkingSockets 迁移）：P0 全部关卡 + P1.1 传输契约落地

- **本条是索引**：迁移线的**逐项明细**（完成内容 / 修改文件 / 验证结果 / 遇到的问题 / 下一步计划）按用户要求写在
  `docs/SteamNetworkingSockets迁移进度_2026-09-27.md`，实施方案为 `docs/SteamNetworkingSockets迁移实施方案_2026-09-27.md`。
  本清单只记「哪一项完成了、证据在哪」，不复制明细，避免两处漂移。

| 项 | 名称 | 结果 | 证据 |
| --- | --- | --- | --- |
| P0.0 | 环境与既有资产侦察 | ✅ | 进度文档 P0.0 节 |
| P0.0b | 修改前代码备份 | ✅ | `挺进地牢联机mod代码备份/multiplayer_mod-code-20260927-215407.7z`（437 files / 12 dirs，`7z t` OK） |
| P0.1 | bridge 骨架 + SDK 头文件与 hash 固定 | ✅ | `native/steamnet_bridge/SDK_HEADERS.sha256`（9 个官方头） |
| P0.2 | 在游戏 runtime 上取得 Sockets/Utils 接口 | ✅ | `native/steamnet_bridge/build/interface-enumeration.txt`（Sockets 最高 013） |
| P0.3 | callback 派发可达且不影响游戏/Lobby 回调 | ✅ | probe 17 checks / 0 failed（`P0.3` 节） |
| P0.3 | SocketPair 单 lane / 4 lane ownership 与 stats | ✅ | `native/steamnet_bridge/build/evidence/p03-*` |
| P0.3 | P2P listener + Connect/Accept/Close | ✅ | `.../p03-p2p-steps-probe.txt`（213 checks / 0 failed） |
| P0.3 | 100 轮建立/关闭资源归零压力 | ✅ | `.../p03-stress-probe.txt`（220 checks / 0 failed，100/100 轮） |
| P0.4 | AppID 双模式（480 SpaceWar 宿主与 311690 解耦） | ✅ | 进度文档 P0.4 节（产品 `src/` 无硬编码 311690） |
| P0.4 | 480 宿主上验证 Sockets/Lobby/P2P 并留档 | ✅ | 进度文档 P0.4 节证据表 |
| P1.1 | TransportState 增加 Connecting、拆分 ReceiveResult/SendResult | ✅ | 进度文档 P1.1 节；候选 `build/candidates/r8-f660395bf150-p79-243d87.json`；R12/R13 `failures=0`；夹具 `FIXTURE-COMPILE-OK bytes=2748416` |

- **仍存的诚实边界**：只有主账号一个 EtG 身份（副号 `ouya_3` 无许可证），同账号自连被 SDK 退化成进程内 pipe ⇒
  N10/N11/N13 证明的是 API 面与队列纪律，**不是真实远端路由/relay 证明**；真实四端回归留 P5 按 §14.4 做。

### F.248 2026-09-28（迁移线）：P1.2 Steam peer 接口与原生加载层

- [x] **P1.2 新增 Steam peer 接口与 `EtgMultiplayerSteamSocketsNative.cs`（原生加载层）**
- **状态**：✅ 完成（native 加载器检查 10/10 通过；夹具 14/14、候选 16 BLOCKED、运行器负对照 5/5 无回归；产品编译通过）
- **改动**：`src/EtgMultiplayerTransport.cs`（新增 `SteamBackendKind` / `SteamPeerEventKind` / `SteamPeerEvent` / `SteamTransportStats` / `ISteamPeerTransport`）；
  `src/EtgMultiplayerSteamSocketsNative.cs`（新：生成区 22 导出 / 30 DTO / 7 枚举 / 16 常量 + 手写加载器与自检）；
  `native/steamnet_bridge/tools/gen_managed_dto.py`（新生成器，头文件为唯一真源）；
  `native/steamnet_bridge/build_bridge.ps1`（编译后写 build stamp）；
  `tests/steam-sockets/NativeTests.cs`（新 N01–N10）、`tests/steam-sockets/TestSupport.cs`（harness 增 Native 模式）、
  `tests/test_steam_sockets.ps1`（增 `-Mode Native` / `-BridgePath` / `-Case N..`，编译固定 `-platform:x64`）、
  `tests/steam-sockets/README.md`（增 §3.5 与交付状态）
- **证据**：进度文档 `docs/SteamNetworkingSockets迁移进度_2026-09-27.md` 的 `P1.2` 节；
  `build/next-round/steam-sockets-20260928-041205-002-fe6ffbde`（Native `pass=10 fail=0`）、
  `build/next-round/steam-sockets-20260928-041149-265-d6d47376`（Fixture 14/14）、
  `build/next-round/steam-sockets-20260928-041158-243-3b0aa5d2`（Candidate 16 BLOCKED，预期）、
  `build/next-round/steam-sockets-runner-20260928-041210-860-0615da26`（运行器负对照 5/5）
- **哈希**：候选 `build/candidates/r8-49d4cf2a9a59-p79-34eaa3.json`（inputs=416）；bridge stamp `buildId=2026092703`、
  `moduleBytes=256512`、`moduleSha256=c832ada6b426d062a2b7359780a89fda9f77c95bd73f7db56fe8b9d855d39b9f`、
  `sdkHeaderId=SteamworksSDK165:013/004`
- **诚实边界**：Native 模式只覆盖「加载 + stamp/架构/导出/ABI/DTO 对照 + 拒绝路径」，不启动 Steam、不进入游戏进程、不建连、不跑 SDR；
  报告一律 `productVerified=false`。DSL 边界另记：加载器的架构自检按 PE machine 判定，AnyCPU/IL 宿主会被判成 x86（测试宿主由 runner 固定 x64）。

### F.249 2026-09-28（迁移线）：P1.3 传输策略表与 opcode 覆盖门

- [x] **SteamNetworkingSockets 迁移 P1.3：新增 `src/EtgMultiplayerTransportPolicy.cs` 目标档策略表（68 行），
  `ChannelIdOf` 改薄包装，`tests/test_opcode_reachability.ps1` 加 POLICY 段与策略变异控制**
- **状态**：完成并通过全部离线门；本步不改运行时行为（表尚无消费者，P2 才接线）。
- **改动**：
  - 新增 `multiplayer_mod/src/EtgMultiplayerTransportPolicy.cs`（17449 B，LF，BOM=False）：
    `TransportLane{State=0,Control=1,Event=2,Bulk=3}`、`LaneCount=4`、`LaneWeights={4,8,4,1}`、
    `TransportPolicySource{Audited=0,Planned=1}`、`TransportOpcodePolicy{Opcode,Channel,Delivery,Lane,Source}`、
    `LiveChannelFor(byte)`（兼容档，与迁移前 `ChannelIdOf` 三集合逐值相同）、`TryGet(byte, out …)`（未审计返回 false，不兜底）。
    表 68 行 = Control/ReliableNoNagle 21 + Control/UnreliableNoDelay 1（Heartbeat 0x02）+ State/UnreliableNoDelay 6
    + Event/ReliableNoNagle 29 + Bulk/Reliable 7（audited 5 + planned 2）+ Control planned 4。
  - `multiplayer_mod/src/EtgMultiplayerMod.cs`：`ChannelIdOf` 改为薄包装（纯搬家），长度 <5 或 null → Control，
    否则 `EtgMultiplayerTransportPolicy.LiveChannelFor(InnerTypeOf(pkt))`。
  - `multiplayer_mod/tests/test_opcode_reachability.ps1`：新增 `Invoke-TransportPolicyCheck`/`Write-TransportPolicyReport`、
    三条新输出（`OPCODE_REACHABILITY_POLICY` / `…_COVERAGE` / `…_DELTA`+`_PLANNED`+`_FAIL`），
    `-SelfTest` 增加策略变异控制（`innerType == 0x79)` → `0x7A)` 必须被抓到）。脚本现 40180 B/772 行，LF、BOM=False、全 ASCII。
  - `multiplayer_mod/build/candidates/r8-bbb6aab53cb5-p79-fbca8d.json`：候选重建（inputs=417）。
- **证据**：
  - 门基线：`declared=150 values=130 reachable=130 unreachable=0 domains=3`；
    `POLICY rows=68 audited=62 planned=6 deltas=15 live=Control:15/State:5/Bulk:4/Event:fallback liveRows=24 reasons=0`；
    `COVERAGE declared=130 classified=68 unclassified=62`；exit 0。
  - 门自测：`SELFTEST baseline_unreachable=0 mutated_unreachable=1 caught=True surgical=True`；
    `POLICY_MUTATION baseline_reasons=0 mutated_reasons=3 caught=True`；exit 0。
  - `build_and_run.ps1 -BuildOnly` ⇒ `BUILD-OK NOT-DEPLOYED`（0 error，62 warning 全为既有类别，新文件零 warning）。
  - `tests/test_r12_contracts.ps1` ⇒ `R12_RESULT infra=PASS protocol=79 recovery=6 failures=0`；
    `tests/test_r13_contracts.ps1` ⇒ `R13_STEAM_GUARD/R13_TRANSPORT_GUARD control_missed=0`、`infra=PASS failures=0`；
    `tests/test_r1_contracts.ps1` ⇒ `TOTAL PASS 222/222`（三者同用候选 `r8-bbb6aab53cb5-p79-fbca8d`）。
  - 明细与 15 个通道 delta 见 `multiplayer_mod/docs/SteamNetworkingSockets迁移进度_2026-09-27.md` 的 `## P1.3 … ✅` 节。
- **哈希**：`src/EtgMultiplayerTransportPolicy.cs` sha256 `d6037df0ec084434533efd5ab7c66da433043aed83444f4dea72d8b38562a993`；
  `tests/test_opcode_reachability.ps1` sha256 `c2d4a13c10de305e709c962825b475113e28c9be8375b9eaca2736df380e2797`；`src/EtgMultiplayerMod.cs` sha256 `7b478aafce5c9303839f095afd537a29390ab02a0f01398fd8de7381f34e7e86`。
- **诚实边界**：本步只建表与门，**没有运行时实跑**；策略表尚无消费者（`SendTo` 仍走 UDP/Legacy 的全局可靠档），
  `Planned` 6 行与 15 个通道 delta 是方案 §9.3 的审计结论、待 P3 逐 opcode 复核；`unclassified=62` 是 P3 剩余覆盖面对账数，不是缺陷数。

### F.250 2026-09-28（迁移线）：P1.4 backend 工厂与 metadata v2/t 隔离旧新房间

- [x] **backend 工厂与 metadata v2/t 隔离旧新房间**
- **状态**：完成（离线门 + 夹具编译全绿；本步无运行时联机证据）
- **改动**：
  - `src/EtgMultiplayerTransport.cs`：新增 `SteamTransportCapabilities`（`sns1` / `p2p1` / `For(SteamBackendKind)`），三处判定共用同一来源。
  - `src/EtgMultiplayerSteamLobby.cs`：`SteamLobbyMetadata` 版本化（`LegacySchemaVersion=1`、`SchemaVersion=2`、`MaxTransportCharacters=16`、`MetadataVersion`、`TransportCapability`）；`Serialize` 八键/六键；`TryParse` 支持 `v`/`t` 并拒绝半升级与不合法键集；新增 `MatchesTransport`、四参 `MatchesCapabilities`；`HandleLobbyEnter` 增加 `expectedTransport`，传输不符报 `metadata-transport`。
  - `src/EtgMultiplayerSteamBridge.cs`：发布按 §11.2 六步（草稿 j=false → readback → BeginSteamHostSession → j=true → readback → joinable），新增 `WriteSteamMetadata` / `VerifySteamMetadataReadback`。
  - `src/EtgMultiplayerSteamDirectory.cs`：`ReadDirectoryRoom` / `ValidateSteamRoomAuthority` 用四参 `MatchesCapabilities`。
  - `src/EtgMultiplayerMod.cs`：`SelectedSteamBackendKind()`、`ActiveSteamTransportCapability`、`TransportName` 按后端输出；`src/EtgMultiplayerSteamTransport.cs` 安装日志补 backend/capability。
  - 夹具：`tests/SteamDirectoryTests.cs`（八键工厂 + 传输隔离/半升级/反向隔离）、`tests/R13ContractTests.cs`（`metadata-transport` 隔离用例 + roundTrip 断言）、`tests/SteamMembershipTests.cs`（四处补 capability）。
- **证据**：
  - 产品编译 `build_and_run.ps1 -BuildOnly` ⇒ exit 0、0 error、`BUILD-OK NOT-DEPLOYED`。
  - `tests/test_steam_directory.ps1` ⇒ `PASS checks=46`；`tests/test_steam_membership.ps1` ⇒ `PASS checks=364`。
  - 候选 `r8-aef8efaa4a4f-p79-5cca50`：R12 `infra=PASS failures=0`、R13 `infra=PASS failures=0`、R1 `TOTAL PASS 222/222`。
  - `tests/test_opcode_reachability.ps1`（含 `-SelfTest`）⇒ `unreachable=0`、`POLICY rows=68 audited=62 planned=6 deltas=15 reasons=0`、`caught=True surgical=True`。
  - `tests/test_steam_availability.ps1` ⇒ 17 checks / 0 failures；`tests/test_ui_contracts.ps1` ⇒ `infra=PASS failures=0`。
  - 夹具编译 `build_and_run.ps1 -DeployOnly` → `build/make_candidate.ps1`（`r8-6bd372f9172f-p79-67295b`）→ `tests/run_four_player.ps1 -CompileOnly -CandidateProfile …` ⇒ `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED; selected=0`，run=`build/four-player/r1-20260928-044501-703`。
- **哈希**：
  - `src/EtgMultiplayerTransport.cs` = 18202590a5a6f9b86e0d6bfb96e7f7ea0f87ddb6cf64657bbdd74f67006119c7
  - `src/EtgMultiplayerSteamLobby.cs` = 4696e70443f242a4df40589a4c280c88387783776d54fbb1346433ea3d422d64
  - `src/EtgMultiplayerSteamBridge.cs` = 1ece78cdb9abb8f82e2f3f2e3e69d38f37a03f2ac99477e69eecceacbee77689
  - `src/EtgMultiplayerSteamDirectory.cs` = 010f1e599a216517c6f05dc172d4b4c9cfbe5db0d049b75a57a614cf74c0307a
  - `src/EtgMultiplayerMod.cs` = 4703601f18880d26455f685adadbb28faf144e99690d007a7a24471ffd8515ef
  - `src/EtgMultiplayerSteamTransport.cs` = 66311d8f7c088611914d144ea95dc6c43e41098ad347959a9f04b261cc68041a
  - `tests/SteamDirectoryTests.cs` = f992a0ca3c97757aab7dadafbb70e36efe2705b41e4f02995ee624a79e03fc02
  - `tests/R13ContractTests.cs` = 9c7bbf7bd6d460206fab55ef2315ac54c72aa7a0151e4aebda5735ab6baf0d54
  - `tests/SteamMembershipTests.cs` = 0285d477cf419656d0ac869a11be87bf3e8d1033f2e405df9d0d1aedc139bf82
- **诚实边界**：只做元数据契约与房间隔离；`sns1` 房间此刻仍由 Legacy P2P 适配器承载（`SelectedSteamBackendKind()` 恒 `LegacyP2P`），Sockets 适配器在 P2；全部门为离线/假件，`GAME_NOT_LAUNCHED`；未知 t 是"列出但不兼容"，不是"不显示"；512 字节上限沿用旧值未重测。
- **踩坑（写进台账供后续轮次）**：① 旧六键分支不能拿 `MetadataVersion` 字段默认值（=2）去比 `LegacySchemaVersion`，必须显式降级赋值；② 产品构建**不可复现**（三次连编三个 sha256），候选 profile 必须在最后一次构建之后生成，否则 `R1_INVALID INVALID product for candidate …`；③ `-CandidateProfile` 收 JSON 路径、`-CandidateManifest` 收 TSV/CSV 清单；④ `file=(\S+)` 正则会在 "Enter the Gungeon" 的空格处截断路径。

### F.251 2026-09-28（迁移线）：P1.5 UDP adapter 契约核验与两实例运行时烟测

- [x] **P1.5 UDP adapter 适配与编译验证**
- **状态**：完成（P1 阶段 5/5，迁移线第 14/28 项）
- **改动**：无源码改动。UDP adapter 的适配本体在 P1.1（四态接收 / 策略化发送 / 计数拆分）；本步完成契约核验 + 编译与运行时取证：确认 `ITransport` 无 `PendingBytes`、收包循环守卫改用 `State`（`src/EtgMultiplayerMod.cs:4561`）、`PendingBytes` 仅剩 UDP 诊断读数（`:4569` / `:4729` / `:6645`）、四态处理在 `:4584-4601`。
- **证据**：两实例真实 UDP 烟测（`build_and_run.ps1` 裸跑 = 编译+部署+2 实例，tag=A 7777 自主持、tag=B 7778 → 127.0.0.1:7777）：client `04:50:08.679 Connection retry 1` → `04:50:10.821 LINK tag=B link=Connected peers=1 slot=0 sent=16 dec=58`；终帧 host `04:51:53.026 LINK tag=A link=Connected peers=1 slot=1 sent=3491 dec=2952`、client `04:51:52.974 LINK tag=B link=Connected peers=1 slot=0 sent=2949 dec=3487`；两端 `recvFatal` 0 次；收尾 `EtG alive after kill: 0`。离线门（候选 `r8-21689c631913-p79-ac8f17`，inputs=417）：`tests/test_r12_contracts.ps1` ⇒ `infra=PASS failures=0`（run `build/next-round/r12-contracts-20260928-045130-207`）；`tests/test_r13_contracts.ps1` ⇒ 两个守卫 `control_missed=0 reasons=0`、`infra=PASS failures=0`（run `…r13-contracts-20260928-045131-881`）；`tests/test_r1_contracts.ps1` ⇒ `TOTAL PASS 222/222`（run `…r1-offline-20260928-045133-111`）；夹具编译门 ⇒ `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED`（run `build/four-player/r1-20260928-045216-560`）。R12 的 U-01…U-05 逐条覆盖见进度文档 P1.5 节验证结果表。
- **哈希**：候选 profile `99c817701b6dc8d7e259e758496b7f15cda2e84d393f30aad1fc757c4ba125a7`；烟测日志 `etgm_pid78340.log` `f44600ee58b7ca1d24a24a148f3d232e94999660a215a9a32af92d7d53f2b4eb`、`etgm_pid83852.log` `1e022d9d2b66ffd54d3eee8212e0b1bcc206f74d6e958739dc9e6dcbd3c8a7c5`。
- **诚实边界**：两实例烟测只证明本机 UDP 路径在真实进程里能建链与双向跑流量，不是四端矩阵/弱网/长稳/Sockets 路径证明；未收帧序列，卡顿读数留给 P5。本步未改一行 `src/`/`tests/`。
- **踩坑**：① `build_and_run.ps1` 没有“只启动”开关，裸跑必含一次重建，而构建不可复现 ⇒ 候选 profile 必须在最后一次构建之后重建；② `tests/run_runtime_smoke.ps1` 已是 DEPRECATED shim，不能当 UDP 回归工具，改用两实例双机位路径；③ UDP adapter 不产生 `Connecting`/`Connected`（只赋 `Closed`/`Listening`/`Failed`），日志 `link=` 是 Mod 会话层状态。

### F.252 2026-09-28（迁移线）：P2.1 Sockets adapter 本体与离线假件用例

- [x] **EtgMultiplayerSteamSocketsTransport.cs 实现**
- **状态**：完成（迁移线第 15/28 项；离线假件 A01–A17 全绿；adapter 尚未接进 Mod 控制流）
- **改动**：
  - `src/EtgMultiplayerSteamSocketsTransport.cs` **新增**（906 行）：`internal sealed class SteamSocketsTransport : ISteamPeerTransport`——连接表 / listen + poll group 生命周期 / 事件泵 / 四态 `Receive` / 策略化 `TrySend` / `GetStats`；`BeginConnect` 只代表尝试成功，状态由事件推进；`Receive` 每次只交付一条，截断与零长槽位消费但不交付；`MaxDatagramBytes = WireProtocol.DatagramBudget`（1200）。
  - `src/EtgMultiplayerTransport.cs` 新增 `PeerHandleAllocator`（进程级 `Interlocked.Increment`、耗尽即抛、不绕回）；`src/EtgMultiplayerUdpTransport.cs`、`src/EtgMultiplayerSteamTransport.cs` 改用它。
  - `src/EtgMultiplayerTransportPolicy.cs` 新增 `FillLanes`（4 lane 权重 4/8/4/1）与 `SteamSocketsSendFlags`（0/5/8/9）。
  - `tests/steam-sockets/FakeBridgeExports.cs`、`tests/steam-sockets/AdapterTests.cs` **新增**；`tests/steam-sockets/TestSupport.cs` 增加 `Adapter` 模式分派；`tests/test_steam_sockets.ps1` 增加 `Adapter` 模式。
- **证据**：
  - `tests/test_steam_sockets.ps1 -Mode Adapter -CandidateSources …` ⇒ `SUMMARY scope=product-sockets-adapter pass=17 fail=0 blocked=0 productVerified=false`、`STEAM_SOCKETS_EXIT 0`，run=`build/next-round/steam-sockets-20260928-053830-089-c8a6530e`。
  - Fixture 模式 14/14、Native 模式（真 bridge）10/10，均 exit 0。
  - `build_and_run.ps1 -BuildOnly` ⇒ `BUILD-OK NOT-DEPLOYED`；`-DeployOnly` ⇒ `BUILD-OK DEPLOYED-NOT-STARTED`。
  - 候选 `r8-76a1c78ae754-p79-487e36`（inputs=418）：R12 `infra=PASS failures=0`（run `build/next-round/r12-contracts-20260928-054001-909`）、R13 两守卫 `control_missed=0 reasons=0` + `infra=PASS failures=0`（run `…r13-contracts-20260928-054003-381`）、R1 `TOTAL PASS 222/222`、夹具编译门 `R1_FIXTURE_COMPILE_OK; INPUTS_VALIDATED; GAME_NOT_LAUNCHED`（run `build/four-player/r1-20260928-054008-026`）。
  - `tests/test_opcode_reachability.ps1` ⇒ exit 0（`unreachable=0`、`POLICY reasons=0`、`liveRows=24`）。
- **哈希**：
  - `src/EtgMultiplayerSteamSocketsTransport.cs` = 018c38afecec6d446ea4503c5d430af05d89f024cee158628fcb94109642c201
  - `src/EtgMultiplayerTransport.cs` = 5b88e771dde278be27b553c6aa865485c0eeedcffe2cac2f61a465b89d0c7d1a
  - `src/EtgMultiplayerUdpTransport.cs` = 1f6c3e3ea2a0459c8f615d4af6de0421782b8e571c39fa4a363d03916a28a053
  - `src/EtgMultiplayerSteamTransport.cs` = a03cf23a0ae5da3f073bceac253df587d2b1e249b8f590ac234c1e3ba44e9935
  - `src/EtgMultiplayerTransportPolicy.cs` = be8f70ba8c97e73d0463287412faa0518052fd565407a73f5503afa988690706
  - `tests/steam-sockets/FakeBridgeExports.cs` = d10656e8acd1a191c79ada3fce1fdfe5cd66fff71856ac953518ecdc6b026230
  - `tests/steam-sockets/AdapterTests.cs` = 62a90e95f56d6aab4966da47cd05079cd64bba6a4b4d6d9c45bbb206c81f87a3
  - `tests/steam-sockets/TestSupport.cs` = 40e79f731ba7408b595a0d0727a342f393347d57879203f23868eae929d2b3d0
  - `tests/test_steam_sockets.ps1` = 10b808db403f12500f8c123bb33ae985290389ddbf41afdd6eb509b38d5cdd40
  - `build/candidates/r8-76a1c78ae754-p79-487e36.json` = c2408f9e731e0aa58ec4e64a46c5d375b97f986997a521c6a16d8032ba8510c0
- **诚实边界**：Adapter 模式是 **DTO 级假 bridge**，无 Steam 运行时 / 无真 bridge / 无真实 P2P 路由；adapter 未接进 Mod 控制流（`SelectedSteamBackendKind()` 恒 `LegacyP2P`）；假件 `DrainEvents` 每次只交付一条事件，`count > 1` 批量路径留给真 bridge 集成。
- **踩坑**：① 游戏侧 mscorlib 是 .NET 3.5，没有 `IntPtr.Add`（`error CS0117`）——任何新 API 先过 `build_and_run.ps1 -BuildOnly`；② PowerShell 5.1 对**无 BOM** 的 UTF-8 `.ps1` 按 GBK 解码，中文注释会把下一行语句吞掉且**无语法错误**，判据要用 `Parser::ParseFile` 的 clause 语句数；③ `powershell.exe -File` 传数组参数会把后续 token 当位置参数，必须用 `-Command "& '<abs>' -A 'x','y'"`；④ `-BuildOnly` 不部署，夹具编译门会因 BepInEx 里的旧 DLL 报 `R1_INVALID INVALID product for candidate …`，顺序必须是构建 → `-DeployOnly` → `make_candidate.ps1` → 门；⑤ Adapter 首跑 14/17 的三个失败里两个是产品缺陷（交付消息计数口径、`RecomputeState` 的 Connected/Listening 优先级），一个是夹具把 `operation` 参数当成 native tag。

### F.253 2026-09-28（迁移线）：P2.2a 原生 relay 预热导出 + 托管绑定

- **完成内容**：新增第 23 个 bridge 导出 `EgmNet_InitRelay(contextToken, outRelayAvailability, outAuthenticationAvailability)`（方案 §6.1 第 3 步的 relay/authentication 预热，副作用进程内一次、out 指针可空、陈旧 token ⇒ `EGMT_ERR_CONTEXT_NOT_OPEN`）；探针接线并新增 6 条检查；托管侧补齐 `SteamSocketsNative.OpenContext`/`CloseContext`/`InitRelay`（此前无任何 context 包装）；同期落盘 `src/EtgMultiplayerSteamConnectFlow.cs`（attempt 代次簿记，尚未接线）。
- **修改文件**：`native/steamnet_bridge/include/etgm_steamnet_bridge.h`、`native/steamnet_bridge/src/etgm_steamnet_bridge.cpp`（`EGMT_BUILD_ID 2026092704u`）、`native/steamnet_bridge/build_bridge.ps1`、`native/steamnet_bridge/probe/etgm_bridge_probe.cpp`、`src/EtgMultiplayerSteamSocketsNative.cs`、`src/EtgMultiplayerSteamConnectFlow.cs`、`tests/steam-sockets/FakeBridgeExports.cs`、`tests/steam-sockets/NativeTests.cs`。
- **验证结果**：
  - bridge 重建：`13 headers verified`、`23 exports verified (dumpbin)`、`buildId=2026092704 abiVersion=3 bytes=256512 sha256=673025b083a6a0cebce318a38860d24f66338f247cbeca465b7defa0c7ef332f`；`etgm_steamnet_bridge.dll 256,512 bytes`、`etgm_bridge_probe.exe 257,536 bytes`；仅 2 条 C4819（Valve 头版权行，刻意不修）。
  - 探针全量：exit 0、`== summary: 230 checks, 0 failed`，证据 `native/steamnet_bridge/build/evidence/p22-relay-probe.txt`；relay 读数 `relay availability = 2 (Waiting), authentication availability = 3 (Attempting)`；6 条新检查逐条 PASS。
  - 与 P0.3 压力关证据比对：新增 10 条检查（6 relay + 4 lobby 导出解析，后者来自探针 lobby 步骤，与本次改动无关）。
  - `build_and_run.ps1 -BuildOnly` ⇒ `BUILD-OK NOT-DEPLOYED`。
  - Adapter 模式 17/17（run `build/next-round/steam-sockets-20260928-060009-842-4a11380f`）；Native 模式 10/10（run `build/next-round/steam-sockets-20260928-060028-511-bacb32b1`）。
- **哈希**：
  - `native/steamnet_bridge/include/etgm_steamnet_bridge.h` = 1b1bb22c7bb2fe3a2b75d42c8f08ceaf7f6a8cc96c62408f71a23413fee9f750
  - `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp` = 2026b556184f0945aefa44e920f5f702e3f1b528c597c5e7a29594fb32690384
  - `native/steamnet_bridge/build_bridge.ps1` = 75cbf149a2fdcbce3d826ed27adaeec719a2ee76d58c1b97e3d0992fb4ff5549
  - `native/steamnet_bridge/probe/etgm_bridge_probe.cpp` = 0ba927c3f8ebffca8d76d990e52d87a335532021fced9e123cf1aed0e0287044
  - `src/EtgMultiplayerSteamSocketsNative.cs` = d37d789a555d0750592e7023d9dd1be78393bfee5da9958c464d6244be9cd020
  - `src/EtgMultiplayerSteamConnectFlow.cs` = e3c210e01c837f0eb4d6a90f377d444374b2ff6f14802f017ccb23d59d35ea4b
  - `tests/steam-sockets/FakeBridgeExports.cs` = 4ae724e9a41628d2b097a85ca27080c97963e3a3825c10bd1221d0a730ea601b
  - `tests/steam-sockets/NativeTests.cs` = 5be321a04e499e98b8a14ab09740c30e99a6d1261a32e64950731b47767f1305
- **诚实边界**：relay 读数只说明预热已发起（`Waiting`/`Attempting`），**不证明** relay 可用或有真实远端路由；托管包装尚未被 `EtgMultiplayerSteamBridge.cs` 调用（`SelectedSteamBackendKind()` 恒 `LegacyP2P`）；`SteamConnectFlow` 暂无调用方；本子步未重跑 R12/R13/R1/opcode/夹具编译门（改动不在候选的产品网络路径上，P2.2 收尾统一重跑）。
- **踩坑**：① `build_bridge.ps1` 的 `$requiredExports` 是**名单式**逐名 `-notmatch`，不检测多出来的导出 ⇒ 新导出必须手工加名；② 探针 `Native` 模式必须带 `-CandidateSources`，否则 runner throw `Native mode needs -CandidateSources (the product sources under test).`；③ 新检查必须插在 `CloseContext(token1)` 之后才读得到 `EGMT_ERR_CONTEXT_NOT_OPEN`。

### F.254 2026-09-28（迁移线）：P2.2b Sockets 后端安装链与显式后端开关

- **完成内容**：方案 §6.1 的第 1–5 步在 Mod 侧落地 —— ①`-etgm-steam-backend p2p|sockets` 显式开关（默认 `p2p`，`SelectedSteamBackendKind()` 返回该字段；房间 `t=` 仍由 `ActiveSteamTransportCapability` 单点取值）；②`InstallSteamSocketsBackend()` = `SteamSocketsNative.TryLoad(受信根 BepInEx/plugins/etgm_native)` → `ProbeCapabilities`（只读，读数摘要缓存）→ `OpenContext`（token≠0）→ `InitRelay`（availability 只上报），失败抛 `bridge-load:`/`bridge-probe:`/`bridge-open:`/`bridge-relay:` 前缀并在 catch 里先 `UninstallSteamSocketsBackend()` 再 rethrow；③`UninstallSteamSocketsBackend()` 对称清理（断 `activeTransport` 引用 → `Dispose()` → `CloseContext` → `FreeLibrary`）；④`InstallSteamTransport()` 分支：Sockets 只在 `SteamSocketsBackendReady` 时构造 `new SteamSocketsTransport(exports, token, clock)`，未就绪只记日志、**不退回 Legacy**，新增 `SelectedSteamTransportInstance()` 单点映射；⑤Sockets 分支不注册 `P2PSessionRequest_t`/`P2PSessionConnectFail_t`、不调 `AllowP2PPacketRelay`；⑥`build_and_run.ps1` 把 bridge DLL + `.build.txt` 拷进 `BepInEx/plugins/etgm_native`（打印 `BRIDGE-DEPLOYED`/`BRIDGE-NOT-BUILT`）；⑦**迁移期护栏** `SteamSocketsSessionFlowBlocked(where)`（`SteamSocketsSessionFlowWired()` 恒 false）在 `OpenSteamTransport`/`BeginSteamClientSession`/`BeginSteamHostSession`/`TickSteamReconnect` 四处明确拒绝，避免落到为 null 的 Legacy 字段上，也不静默降级。
- **修改文件**：`src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerSteamTransport.cs`、`src/EtgMultiplayerSteamBridge.cs`、`build_and_run.ps1`。
- **验证结果**：
  - `build_and_run.ps1 -BuildOnly` ⇒ `BUILD-OK NOT-DEPLOYED`；`-DeployOnly` ⇒ `BRIDGE-DEPLOYED etgm_steamnet_bridge.dll` + `BUILD-OK DEPLOYED-NOT-STARTED`。
  - 运行时冒烟（Sockets 后端，pid 94600）⇒ `Steam sockets backend installed: bridge=…\BepInEx\plugins\etgm_native\etgm_steamnet_bridge.dll build=2026092704 sdk=SteamworksSDK165:013/004 context=1 sockets=SteamNetworkingSockets013 utils=SteamNetworkingUtils004 callback=3 queue=256 relay=2 auth=3 probe[stage=0 … identity=1 relay=0 auth=1]`；`Steam lobby bridge installed: … backend=steam-sockets capability=sns1 callbacks=…+sockets-context`；无异常。
  - 默认后端回归（两实例 pid 96988/105796）⇒ 两端 `backend=steam-p2p capability=p2p1 callbacks=…/p2p-request/p2p-fail`，client `LINK tag=B link=Connected peers=1 peer=127.0.0.1:7777 slot=0` 连续 ≥100s。
  - R3 卡顿读数：Sockets 轮 `avgMs=16.68 p95Ms=18.06 maxMs=39.42`；默认轮稳态 `avgMs=16.68 p95Ms≈18.2–18.6 maxMs≈44–55`。
  - 候选 `r8-020e3063cb25-p79-b87ae5`（inputs=419）：R12 `infra=PASS failures=0`、R13 两守卫 `control_missed=0 reasons=0`/`infra=PASS failures=0`、R1 `TOTAL PASS 222/222`、opcode exit 0、夹具编译门 `R1_FIXTURE_COMPILE_OK`、sockets 三模式 14/14 + 17/17 + 10/10。
- **哈希**：
  - `src/EtgMultiplayerMod.cs` = 5e990029358d26e735f193a0cc3ae5a6a7afbb7da3edae7fc9b5c0c15448323f
  - `src/EtgMultiplayerSteamTransport.cs` = a8afd2e5bb851ba02f5148b9a3edcbd9b7f1115ec9f233a6b97dd09c2ae8b02e
  - `src/EtgMultiplayerSteamBridge.cs` = e1fee3191763206ab43222cbf636a8981bda7e61b02cb9a13bcbf765df3d714b
  - `build_and_run.ps1` = 00fd0a0979778d6b37ba58f4f5b8be3e138f2135d385a966f87523fca2aca594
  - `build/candidates/r8-020e3063cb25-p79-b87ae5.json` = 688ac3511052a63f96b5ce2f7c096b7737ac1f0b0b9a3912a3319f2263d241b5
- **诚实边界**：主机 listener（§6.2）、入站准入（§6.3）、客户端异步连接（§6.4/§6.5）**尚未**实施，四处护栏是迁移期临时判断（下一步替换）；护栏本次**未在运行时触发**（冒烟里 `-etgm-autohost` 走 UDP，Steam 房间入口未被驱动）；`relay=2 (Waiting) auth=3 (Attempting)` 只是可用性枚举读数，不等于 relay 可用或有真实路由；迁移期默认后端仍是 `p2p`。
- **踩坑**：① `probe.structSize` 重复赋值触发 `error CS0103: 当前上下文中不存在名称"Marshal"`（包装层 `ProbeCapabilities` 已填 structSize，见 `src/EtgMultiplayerSteamSocketsNative.cs:1384`）——"谁填 structSize"要有单点约定；② `Start-Process -ArgumentList` 不能直接拼多个 token，必须数组或单个字符串；③ Sockets 后端在会话流程未接线时 `steamTransport` 为 null，直接进 `BeginSteamHostSession()` 会空引用 ⇒ 必须先加护栏再接开关。

### F.255 2026-09-28（迁移线）：P2.2c Sockets 会话流程接线 + 护栏移除

- 目标：按方案 §6.2–§6.6/§7.1 把 Sockets 后端的会话流程（主机 listener、入站准入、客户端异步建连、
  重连）真正接线，并删掉 P2.2b 的迁移期护栏。
- 落地：`src/EtgMultiplayerSteamSocketsTransport.cs` 新增 `HasLivePeerForSteamId`；
  `src/EtgMultiplayerSteamTransport.cs` 新增 `SteamIdOfPeer`/`ForgetSteamPeerRecord` 并让 6 个文件改用之；
  `src/EtgMultiplayerMod.cs` 的 `Update` 在 `PumpReceive` 之前插入 `TickSteamSocketsFlow()`；
  `src/EtgMultiplayerSteamBridge.cs` 删护栏并新增 `BeginSteamHostListener`/`StartSteamClientConnect`/
  `AdmitSteamIncoming`/`CompleteSteamClientBinding` 等；`tests/steam-sockets/AdapterTests.cs` 新增 A18。
- 证据：Adapter 18/18（`build/next-round/steam-sockets-20260928-063042-324-91ec5d33`）、Fixture 14/14、
  Native 10/10；Sockets 单实例冒烟（pid 96284，`backend=steam-sockets`，无异常）；
  默认后端两实例回归（pid 102556/93328，`backend=steam-p2p`，双向 Connected）；
  随机时刻抓图 `build/visual/p22c-udp-regression/`（两画面一致）；
  候选 `r8-fc65641708ce-p79-201647`；R12/R13/R1(222/222)/UI/opcode+自检/夹具编译门全绿。
- 边界：真实远端连接仍未验证（Sockets 的 listener/connect/accept 只有离线假件与装载覆盖）；
  `sock=` 诊断只在 UI 面板、不进日志；本轮 p95 33.6–34.1ms 含抓屏开销，不作性能结论。

### F.256 2026-09-28（迁移线）：P2.3 事件代次与旧事件隔离（§7.2/§7.4 + §6.2 标记空间）

- 目标：回调只当线索、动作按当前查询；listener 标记与连接 token 分空间且不回绕；插件用代次而不只是句柄判定"我的事件"。
- 落地：`src/EtgMultiplayerSteamSocketsTransport.cs` 重写 `HandleEvent`（`QueryConnectionInfo` 认领 + `ReconcileKnownRecord` 对账 + `effectiveSteamId` 比较 + `EventsReconciled/Contradicted/SnapshotDiverged/WithoutUserData`）、`NextListenerTag()` 负数空间与 `MaxTag` 不回绕；`tests/steam-sockets/FakeBridgeExports.cs` 实现 `EgmNet_GetConnectionInfo` + `ListenerTag` 改 long + 三个脚本钩子；`tests/steam-sockets/AdapterTests.cs` 新增 A19/A20/A21、A06 第三段改真连接；`src/EtgMultiplayerSteamBridge.cs` 代次闸门 + `steamSocketsStaleEvents` + 拆场先 `steamSocketsOperation++` + `Leaving` 期间拒新尝试 + 诊断读数。
- 证据：Adapter 21/21（`build/next-round/steam-sockets-20260928-064430-287-93ec73f0`）、Fixture 14/14（`…064527-700-a5bbcc8c`）、Native 10/10（`…064542-797-1654f05f`）；`build_and_run.ps1 -BuildOnly/-DeployOnly` 全绿；部署 sha256 三对 `SAME`；Sockets 后端单实例冒烟 pid 88772（backend=steam-sockets、0 异常）；默认后端两实例回归 pid 83312/98644（双方 Connected、p95 18.3–32.2ms、0 异常）；R1 随机时刻双画面核对 `build/visual/p23-udp-regression/`（3 轮，p23-udp-064947-383 / -065021-064 / -065049-954，逐张判读两画面一致、槽位镜像）；候选 `r8-4c865259de7c-p79-167d7f`（inputs=419）；R12/R13/R1(222/222)/UI/opcode+自检/夹具编译门全绿。
- 踩坑：① 认领规则不能把"快照身份 ≠ 当前身份"当矛盾（会把真入站连接拒掉），要按当前对象认领并只记快照分歧；② 认领后同一事件不能再拿快照身份做第二次判定（`EventsReconciled` 会翻倍）；③ 对账计数不在 `SteamTransportStats`（共用结构）里，诊断要从 adapter 实例读；④ 没有 CLI 能触发 Steam 房间流程（只认 `+connect_lobby`）⇒ Sockets 会话流程运行时未触发。
- 边界：Sockets 的 listener/connect/accept 在运行时未被触发；§7.3 断开范围处理与 §6.6 收包预算未接。

### F.257 2026-10-01（工具链）：给 Codex 装 CodeGraph（MCP）—— 核查结论：**早已装好**，本次只做"确认 + 规范化重跑 + 留痕"

- 目标：把 `codegraph` 的 MCP 服务器接到 Codex CLI（用户要求：**只装不测**）。
- 落地：`codegraph install -t codex -l global -y`（codegraph v1.6.1；npm 全局 `@colbymchenry/codegraph@1.6.1`）对两个 CODEX_HOME 各跑一次，两次都回 `Codex CLI: Unchanged …config.toml` 与 `Unchanged …AGENTS.md` ⇒ **无需改动**。写盘前已备份 `C:\Users\17559\.codex\config.toml.bak-before-codegraph-install-20261001192951`、`…\orca\codex-runtime-home\home\config.toml.bak-before-codegraph-20261001192951`。
- 证据（四份 Codex home 的 `[mcp_servers.codegraph] command = "codegraph" args = ["serve","--mcp"]` **均已存在且各仅 1 处**）：`C:\Users\17559\.codex\config.toml`、`C:\Users\17559\AppData\Roaming\orca\codex-runtime-home\home\config.toml`、`…\home-bili\config.toml`、`C:\Users\17559\.codex-probe\config.toml`；前三个 home 的 `AGENTS.md` 均含 `<!-- CODEGRAPH_START -->` 段（各 7 处 codegraph 命中；`.codex-probe` 无 AGENTS.md）；`codex mcp list` 读出 `codegraph … serve --mcp … enabled`；`codegraph install --print-config codex` 的规范片段与现有配置**逐字一致**。
- 运行时证据（**非**本次实跑，取自 `%APPDATA%\orca\codex-runtime-home\home\logs_2.sqlite`，2026-10-01 18:5x）：`MCP server stderr (codegraph): [CodeGraph MCP] Query pool: up to 2 worker thread(s) for concurrent reads.` ⇒ 服务器在 Codex 内**已能拉起**（`serve` 子命令不在 `codegraph --help` 顶层列表里，但确实存在）。
- 缺口（**有意未动**）：同批日志有 `No .codegraph/ at or above G:\SteamLibrary\steamapps\common\Enter the Gungeon: no default project, live sync disabled until an indexed project is accessed via projectPath` —— Codex 的 cwd 是**游戏根目录**，索引却在 `multiplayer_mod\`（`codegraph status` 读数：4,569 files / 108,164 nodes / 305,716 edges / 278.84 MB；`multiplayer_mod\codegraph.json` 排除 `build/ save_backup/ **/bin/** **/obj/**`）。按 Codegraph 自己写进 AGENTS.md 的约定（"indexing is the user's decision"）**没有**在游戏根 `codegraph init`。
- 边界：按用户"不要进行测试"的要求，**未**跑任何 `codegraph` 查询/建索引/MCP 握手复验；上面"已能拉起"是历史日志读数。仅执行了 `codegraph install`（安装）与 `codegraph status`（只读读数）。
