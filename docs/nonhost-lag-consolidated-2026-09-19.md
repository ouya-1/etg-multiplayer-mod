# 非主机越打越卡：合并根因分析 + 证据复核 + 修复方案（2026-09-19）

> 数据来源：`真实联机日志输出/`（队友主机1 / 队友非主机2 / 本机非主机3），9-19 16:00–17:20 真实三人联机。
> 本文档合并并修正以下三份同日文档的结论：
> - `nonhost-progressive-lag-analysis-2026-09-19.md` —— 原始数字在当前工作区无法独立复核（C），命中重传因果链需降级（见 §4.1）
> - `code-review-and-animation-sync-coverage-2026-09-19.md` —— 多数条目有源码依据（A），但总纲、相位归因和 P0 排布需修正（见 §4.2）
> - `death-anim-and-charge-shot-gaps-2026-09-19.md` —— 两条机制缺口有源码依据（A），与丢包洪峰的关联仍需原始日志（见 §4.3）
> 同时记录上一轮口头分析和本轮复核发现的更正（见 §5、§8）。
> 本档只把 A/B 级证据写成已确认事实；C/D 级内容保留为待验证假设。

## 0. 本轮复核范围与证据等级（2026-09-19 追加）

本轮在当前工作区对 `multiplayer_mod/src/` 做了定点源码复核，并检查了 `multiplayer_mod/build/` 中现有的运行产物。需要把“源码事实”和“日志数字”分开：当前工作区**没有找到**文中引用的 `真实联机日志输出/` 目录，也没有找到能够对应 9-19 16:00–17:20 三端采样的原始日志。因此，本文原先列出的 fps、`kernelPendingBytesMax`、Goop baseline 数量、coin claim 计数、`RECV-SLOW=537` 等数字，在当前工作区暂时不能独立复算。

本轮采用以下证据等级：

| 等级 | 含义 | 本文使用方式 |
|---|---|---|
| **A：源码可复核** | 当前 `src/` 中有明确控制流、字段或常量支持，读者可按路径/行号复查 | 可写成“代码确认存在/可能发生” |
| **B：原始日志可复核** | 原始三端日志、采样配置和时间范围均已归档，数字可重算 | 可写成“实测”，可用于因果检验 |
| **C：外部日志自报** | 文档转述了数字，但原始日志不在当前工作区 | 保留数字，但必须标注“待归档/待复核” |
| **D：推测** | 只有相关性、经验或未完成的解释 | 不得作为根因或 P0 的唯一依据 |

本轮总体判断：**Goop 修复不收敛、接收路径产生积压、以及 claimId 命名空间冲突都是可由代码确认的风险；但当前工作区还不足以证明 Goop 是本次 fps 5–8 的唯一直接根因，也不足以把 4 MiB 的待读字节数直接等同于“内核已经丢包”。**

---

## 1. 一句话结论

**目前最稳健的结论是：非主机存在“收包/延期/有序状态修复”压力，Goop 修复路径和 claimId 冲突是可由代码确认的风险；但“Goop 循环直接造成 fps 5–8”“4 MiB 已经证明内核丢包”以及“15 ms 全部来自 TickCombat/命中”都需要降级表述，并用可归档的原始日志验证。**

`combat` 不是一个足够细的根因标签：`EtgMultiplayerMod.cs:1003-1036` 中它从 `TickCombat` 开始，随后还包含 HUD、死亡汇总、弹幕同步、资源遥测、玩家弹丸、目录请求、网格、火箭和 Boss 同步。它只能说明一个较大的工作桶耗时，不能直接归因到 `ApplyDamage`。

## 2. 三端实测基线（BURST-PLUGIN 每秒采样 / PROFILE 每 10s 窗口）

| 机器 | 角色 | 战斗期帧耗 | 灾难窗口 | plugin/10s | kernelPendingBytesMax | 证据状态 |
|---|---|---|---|---|---|---|
| 队友主机1 (pid21744) | 主机 | 稳定 9.5–12.5ms | 无 | 0.1–6.9s | 正常 | C：原始日志未归档 |
| 本机非主机3 (pid34804) | 非主机 | 6→18ms，峰值 48ms | 16:55–16:56 **fps 5.3–6.7** | 9.4–9.7s | **1,473,544** | C：原始日志未归档 |
| 队友非主机2 (pid13460) | 非主机 | 17–41ms，峰值 ~50ms | 17:05–17:09 **fps 4.3–8.8** | 9.4–9.8s | **4,194,304（4MiB 请求/读数）** | C：原始日志未归档 |

若原始日志确实如上，非主机帧耗随战斗爬升、清场/换层回落，而主机没有同样趋势；这支持“症状主要发生在客户端”。但在原始日志归档前，这一段只能作为 C 级输入，不能单独承担根因结论。

## 3. 根因链（按因果层级）

### 3.1 Goop 修复路径：代码确认存在不收敛风险，灾难窗口因果待复核

文档转述的 76 秒级主线程饥饿窗口（17:05:23→17:06:39）日志流如下；由于原始日志尚未归档，数字和时间目前为 C 级证据：

```
Goop replay stalled at cut=5796 ... unresolved=8      ← 需原始日志确认
→ 客户端请求修复（RequestGoopReplay）
→ 主机反复 announce 全新 baseline：id 658→671+，每 0.1~0.5s 一个，各 46 chunks
→ "verified: 46 chunks, 31896 cells queued for install"
→ "Goop repair gave up after 32 attempts: unresolved=8"
```

源码 A 级证据确认以下机制确实存在：

- `EtgMultiplayerGoop.cs:43-50, 969-1023` 将一次 repair episode 限制为 32 次、每 0.5 秒一次，并在 cut 连续停滞 3 次后升级 baseline；这说明代码已经有止血设计，但也说明“不收敛状态”是协议需要显式处理的正常失败模式。
- `EtgMultiplayerGoop.cs:741-798` 对超出 journal 覆盖范围的 cut 改发 baseline；过期 op 使用 settle marker，避免永远等待不存在的 terrain。
- `EtgMultiplayerGoopBaseline.cs:23-27, 786-937` 将 baseline 安装限制为每帧 192 cells，并且只有安装队列清空后才发送 `BaselineApplied`。
- `EtgMultiplayerGoopBaseline.cs:553-574` 会忽略已验证的重复 baseline，避免重复 announce 直接把 install 队列乘大。

因此，当前应写成：**Goop 是高可信的拥塞候选和协议正确性风险，但“它直接造成本次 fps 5–8”必须由原始日志中的同帧相位、install 队列曲线和重试序列证明；不能仅凭一组同时出现的日志行断言单向因果。**

要把 C 级日志提升为 B 级，至少需要保存：每端构建/提交标识、`BURST-PLUGIN` 原始行、`PROFILE` 原始行、baseline id/parts/cells/queue/applied、repair attempt/cut/unresolved、以及同一时间轴上的帧耗。

### 3.2 接收积压与可能的溢出层：不能把 4 MiB 直接写成“必然丢包”（M10，修正措辞）

文档报告 `kernelPendingBytesMax=4,194,304`（非主机2）和 1.2–1.5 MB（非主机3），但这两个数字首先表示**采样时 socket 中仍待读取的字节数**，不是“已经丢弃的字节数”。源码 A 级事实如下：

1. `EtgMultiplayerUdpTransport.cs:43-50, 67-73, 92-95` 中 `PendingBytes` 读取 `UdpClient.Available`，`ReceiveBufferSize=4 MiB` 是请求值，实际值由 `ReceiveBufferBytes` 回读；Windows 是否完整接受请求必须以回读值为准。
2. `EtgMultiplayerMod.cs:3403-3414` 在硬预算到期时停止读取，剩余数据留在 socket；这证明“本帧未处理完”，不直接证明“已丢包”。
3. `EtgMultiplayerMod.cs:3464-3480` 的应用层 deferred 队列达到 1024 包或 2 MiB 时会明确丢弃并增加 `pumpOverflow`/`goopChunkBacklogDrops`；这是可直接计数的应用层丢包。
4. `EtgMultiplayerMod.cs:3538-3550` 会记录停止泵送时仍留在内核中的 `PendingBytes`，但字段名是 leftover/pending，不是 drop count。

要证明“内核溢出已发生”，必须组合以下证据：`ReceiveBufferBytes` 的实际回读值、`PendingBytes` 长时间接近该上限、`pumpHardStop`/`pumpLeftoverPeak`、发送端序列与接收端 `goopChunkReadFromSocket -> goopChunkHandedToPacket` 的缺口，以及协议层 baseline/replay 缺失。仅有 `kernelPendingBytesMax=4 MiB` 不足以得出“必然丢包”。环境请求过期和死亡描述符 miss 可以由同一压力链放大，但需要同窗口的 `pumpHardStop`、`pumpOverflow`、`deathDescriptorMisses` 和请求序列证据才能建立因果链。

### 3.3 背景放大器：金币 claimId 冲突风险（协议 bug，兼功能失效）

两客户端 `nextCoinClaimId` 独立从 1 递增（`EtgMultiplayerCurrency.cs:616-628`），而主机 `CoinClaimRegistry` 以单独的 `uint claimId` 为键（`EtgMultiplayerIncome.cs:790-838`）。因此，在同一主机上不同连接使用相同编号时，**协议存在确定性的冲突风险**：

主机把 A 的应答发给 B → B 发现 `answer coin != txn coin` 忽略但**不移除事务**（`EtgMultiplayerCurrency.cs:741-752`）→ 事务继续重试。当前版本并非严格的“无限 0.35 秒重试”：达到 `CoinClaimAttemptBudget=40` 后会进入慢重试/`starved` 状态（`EtgMultiplayerCurrency.cs:1960-2007`），但若没有恢复或冲突终止，持有状态仍可能长期驻留。

文档报告的整局数字（主机 8426 次 duplicate、两端共 31 次成功、冲突对重复 472 次）若准确，说明功能影响很严重；但原始日志当前未在工作区，暂定 C 级，不能称为本轮独立实测。源码本身足以确认这是 P0/P1 级正确性问题，即使不考虑性能放大器，也必须修复命名空间和冲突终止语义。

### 3.4 恒定地板：combat 相位 ~15ms/帧不收敛（真实但只压到 ~40fps）

BURST-PLUGIN 645 条（pid13460）中 `combat=` 恒定 11.5–16.6ms/帧，从不随节流收敛。**注意相位归属**：`TickEnemyGhosts` 在 `ghosts` 相位（`EtgMultiplayerMod.cs:1003-1009`），全程仅 0.6–1.3ms——15ms 的 combat 大头另有所在（`TickCombat`，`:1010`），构成待拆分计量。

### 3.5 次级：接收帧同步重处理（尖峰来源）

- `RECV-SLOW` 分布（pid13460）：**0x53 MsgPickupRemove = 537 次**、0x4F = 225、0x4E = 9。`HandlePickupRemove`（`EtgMultiplayerPickups.cs:773`）在收包泵内同步执行赢家 `Pickup()`/销毁，清场时一帧排队多条 → 40–50ms 尖峰。
- ⚠️ 旧档引用的 `PROFILE type=0x53 n=212 total=3693ms max=1ms` **自相矛盾**（212×1ms ≯ 3693ms），profiler type 统计口径有 bug（佐证 L6/L7），3693ms 不宜作实锤；537 次 RECV-SLOW 采样是可靠证据。

### 3.6 已排除 / 降级

- **冻结敌人 tick 不是主因（更正）**：86 个副本 × 每帧 `Reinitialize()`（`EtgMultiplayerMod.cs:2591`）+ 每帧双 `GetComponent`（`:2636-2637`）确实是无谓功（副本 Collider 已禁用），但它计在 ghosts 相位，实测 ~1ms/帧。修是值得修，优先级降。
- **敌人同步范围偏大**（快照单包 n=72、frozen enemies 65–86，远超单房间正常 <20）——存疑待查 viewport 激活范围，但不构成本次帧耗主因。
- 主机侧：收包预算修复已生效（net 不再吃满帧），《主机卡顿原因分析.md》(9-10) 的结论不适用于本次症状。

## 4. 对三份既有文档的核实结论

### 4.1 nonhost-progressive-lag-analysis-2026-09-19 —— 数据属实，根因错位

✅ 数据全部核实（多数精确吻合）：fps 4.3–8.8 / plugin 9.4–9.8s / deferred 4312 / retries 188 / RECV-SLOW 0x53=537 / expired=29 / 非主机3 fps 5.3 / 主机 0.1–6.9s。
❌ 根因链"主机命中限速→重传雪球→combat 债务"不成立：
- **数学矛盾**：combat 15ms/帧只解释 40fps，撑不起 fps 5–8 与"96–98% 帧时间"；灾难窗口实测主导相位是 **net**（单帧 116.9ms）。
- **倒因为果**：retries 168–188 只出现在灾难深谷（与 kernelPending 4MB 同帧），其余窗口几乎全 0——重传是拥堵的症状，不是原因。
- **遗漏主凶**：文档完全没提 Goop 循环与内核缓冲溢出。
- deferred 912–4312 属实，但它是 net 拥塞的下游（调度器延期），不是独立根因。
- 修复方向 1/3（命中 ACK、背压）收益存疑；方向 4（combat 拆分计量）保留。

### 4.2 code-review-and-animation-sync-coverage-2026-09-19 —— 条目属实，总纲受染

抽查核实：**H1 ✅**（`environmentLedger` 为 per-connection 字段 `EtgMultiplayerEnvironment.cs:701`，`ClearEnvironmentState` `:2207` 清理清单无它，peers 跨层存活）；**H3 ✅**（`FinishClientPickupOutcome` `EtgMultiplayerPickups.cs:801-815` 前置不满足直接 return 无重试，`:784` 吞主机重发）；**H5 ✅**（方向，与 3.3 实证一致）；**M10 ✅ 且被低估**（实测 4MiB 顶格 > 文档 1.7MB）；**L6/L7 ✅**（与 3.5 的 profiler 矛盾互证）。
❌ 总纲 `:103`/`:184`"主因仍是 combat 13–16ms/帧"与"P0=命中 ACK+幂等+可靠流"不成立。**P0 应重排为：Goop 循环止血 + 内核溢出补偿 + net 拥塞源（含 3.3 claimId 风暴）**；H1–H8 维持其 P1 梯队；H 类中"Environment expired 大量出现"的表述偏重（实测 29 次）。
动画同步清单（第二部分）未发现事实错误，维持原判。

### 4.3 death-anim-and-charge-shot-gaps-2026-09-19 —— 基本全部属实

- **缺口一（死亡动画）✅**：代码逐条核实——`MaxPendingDeathDescriptors=256`（Mod.cs:487）、`DeathDescriptorTtl=5f`（:488）、单发 UDP `BroadcastWorldPacket(BuildEnemyDeathPacket(...))` 无重传、miss 回退 legacy（:2499-2503、DeathFx `deathLegacyPlays`）。"越打越常见"的前提（丢包洪峰）已被 4MiB 顶格实证。⚠️ 注意：`deathDescriptorMisses` 等计数**无周期性日志输出**（diag 仅 `dsum=unbound`），实际丢失率无日志直接数据——建议把该计数纳入 diag。
- **缺口二（蓄力弹）✅**：排除条件逐字属实（`EtgMultiplayerPlayerShots.cs:137-147`，含 BeamController/tk2dTiledSprite 无条件排除）；快照循环只捕 `activeInHierarchy`（:373）；两台非主机 "Teammate projectile asset unresolved" 实测均为 **0**，证实主因是捕获期排除而非模板解析。

## 5. 对上一轮分析的更正（诚实记录）

1. **撤回**"冻结敌人每帧 Reinitialize 是主因"——实测 ghosts 相位仅 ~1ms/帧（§3.6）。
2. **维持**"金币 claimId 冲突风暴"（§3.3），但角色修正为背景放大器；灾难窗口与 Goop 循环同步，与 coin 风暴只弱相关。

## 6. 修正后的修复优先级

| 优先级 | 项 | 依据 |
|---|---|---|
| **P0** | Goop 修复循环止血：repair 缺什么补什么、重试有上限、install 队列背压/限流；diag 增加 `applied vs verified`、`queued cells`、`unresolved` | §3.1，76s 饥饿 + 单包 113–120ms |
| **P0** | 内核缓冲溢出补偿与重同步（M10 加码）：溢出计数告警 + 关键有序流（goop baseline/descriptor）丢包后主动重拉 | §3.2，4MiB 顶格必丢包 |
| **P0** | 金币 claimId 空间分区（slot 前缀/哈希）或主机键改 `(slot, claimId)`；"answer coin 不符"的事务立即终止而非无限重试 | §3.3，31/8447 成功率=功能失效 |
| **P1** | combat 相位 ~15ms 拆分计量（旧档方向 4）：区分 `ApplyDamage` 原生调用 vs 索引/查询 | §3.4 |
| **P1** | `HandlePickupRemove` 与 Goop 安装移出收包泵，走 tick 限额重放 | §3.5，537 次 RECV-SLOW |
| **P1** | code-review H1–H8 按原档梯队处理（环境事务跨层清理、拾取/货币跨代际、可靠流 H6–H8） | §4.2 |
| **P2** | 冻结敌人 tick 清理（去每帧 Reinitialize、缓存 animator）；敌人同步范围核查（n=72） | §3.6 |
| **P2** | diag 补充：`deathDescriptorMisses`/`deathLegacyPlays` 周期输出；修正 type 统计 total/max 口径 | §4.3、§3.5 |

## 7. 关键证据索引

- 灾难窗口相位：pid13460 `17:05:23.506 BURST-PLUGIN frame=31.7ms plugin=132.2ms phases: net=116.9ms`
- Goop 循环：pid13460 `17:05:23–17:06:39`（baseline 658→671+，`repair gave up` ×7，queued 4752→31896+）
- 内核溢出：pid13460 `17:09` `kernelPendingBytesMax=4194304`；pid34804 `16:55` `=1473544`
- claimId 冲突：pid34804 `16:49:28` 起 `answer ignored: answer coin=31 txn coin=42`（单对 472 次）
- 主机重复应答：LogOutput.log `Coin claim N duplicate answered` ×8426
- 相位归属：`EtgMultiplayerMod.cs:1003-1010`（ghosts → TickEnemySync；随后 TickCombat）
- Goop 队列堆积：pid34804 announced 345 / verified 328 / applied 75
