# R6-P05 交付记录：相同 fault schedule 对比旧/新状态轨迹（2026-09-14）

计划行：`R6-P05 | 相同 fault schedule 对比旧/新状态轨迹 | 最终业务结果相同，只有调度时刻改变`
（`docs/next-round-implementation-plan-2026-09-13.md` §9.1 表）

产品：**未改**——本轮只改夹具/工具（版本化输入、对比工具、离线用例），产品仍是
`r6-d865108e345f`（协议 23 / recovery 3；build == deployed 已校验，见下）。

---

## 1. 本轮要证明的命题

R6 引入了 per-frame 预算、work class、配额与推迟。P05 要证明的是：
**同一份 fault schedule 下，新旧产品的最终业务结果逐项相同，只有“什么时刻做”不同。**
所以本轮做了两件事：

1. **夹具侧真实缺口（先反例、后修复）**：把 R1 fault engine 的版本化输入上限从 19 提到 23。
   旧夹具对协议 23 的 blank/ACK/goop/shot 报文**解析拒绝**（`error=protocol/80` 等），而
   fault 规则只作用于“解析通过”的报文 → 定向规则在协议 19..23 上是**静默空转**。
   这是“版本化输入”承诺的真实反例，不是猜测：见下“反例”一节的两份二进制输出。
2. **轨迹对比（离线 + 实机）**：同一份 fault 计划分别驱动
   旧语义（无预算、无分类：到达即执行）与当前语义（预算 + bulk 类 + 推迟/续做），
   断言**已执行条目的序列完全相同**、**帧/时刻分配不同**。

---

## 2. 夹具与工具改动（产品源未改）

| 文件 | 改动 |
| --- | --- |
| `tests/R1FaultEngine.cs` | `MaxSupportedProtocol` 19 → 23；`SupportedProtocol` 19 → 23；**按报文族解析各自版本字节**（coin/goop 在 [5]，blank/ACK/shot/mesh 族在 [7]，pose 无版本字节），越界版本直接拒绝而不是夹到 18；信封形状（12B = 17、36B = 18+）与内部版本必须一致（保留原“v18 is not v17”判据）。 |
| `tests/R1FixtureContractTests.cs` | 新增 `revisions` 段（11 条）：计划 23 接受 / 24 与 16 拒绝；协议 23 的 0x01/0x80/0x84/0x85/0x49/0x7A 逐族解析；relay 的 byte5 是作者 slot 而不是版本；未知版本拒绝；定向 drop 只命中“被接纳”的协议 23 报文；协议 23 的 order21 窗口成立。 |
| `tests/P05RevisionCounterexample.cs` | 反例运行器：同一程序分别对**归档的旧 fault engine**与**当前 engine**编译执行（无 Unity、无产品写入）。 |
| `tests/R4GoopContractTests.cs` | 新增 `R6-P05a`：同一份 fault schedule（含 latency/jitter/loss/duplicate/outage + 定向规则）驱动同一串 96 个到达，分别用旧语义与当前 governor 应用，断言序列相同、帧分配不同。 |
| `tests/test_r4_contracts.ps1` | 门禁源列表加入 `R1FaultEngine.cs`（新的离线用例要用真实 fault scheduler）。 |
| `tools/compare_p05_trajectory.ps1` | 轨迹对比工具：按“声明表”把观测 token 分为 outcome（断言相等）/ timing（只报告）/ effort（只报告），身份型 token 只比存在性；id 型 subject 的 kind 按多重集比较；`product-pass/product-fail` 行（检查文本）不参与。 |
| `tests/TestDungeonMechanicCases.cs` | three-way 阶段的 mesh 支路改为**占空比射击（0.4s/3s）+ 慢扫（±8°/4s）**：原“持续开火 + 快扫”在 18s 内单客户端产生 ~30 万条 0x79 / 22–37MB，任何链路都无法在案例自己的 Quiesce 阶段排空（见 §5 的 INVALID 记录）。 |
| `build/_r2-compile-check/make_neg_profile.py` | 新增可选第 4 参数（协议号，默认 22），以便把**归档的产品二进制**与**当前夹具**一起 pin 成候选 profile。 |

---

## 3. 反例：旧夹具在协议 23 上的“静默空转”

`build/next-round/r6-p05-fault-trajectory-20260914/counterexample/`
（`p05-old.exe` = 归档 `build/four-player/r6-weak80-t0302g/inputs/tests/R1FaultEngine.cs`，
`p05-new.exe` = 当前 `tests/R1FaultEngine.cs`；两份源码都随目录留档）

| 输出 | planCeiling | 0x80/0x84/0x85/0x49/0x7A | 定向 drop | VERDICT |
| --- | --- | --- | --- | --- |
| `p05-old.txt`（旧） | 19 | 全部 `parsed=False protocol/80…` | 计划本身被拒（`protocol 17..19 and id`） | REFUSED |
| `p05-new.txt`（当前） | 23 | 全部 `parsed=True protocol=23` | `drops=1` | ADMITTED |
| `p05-unknown.txt`（当前, 24） | 23 | 全部 `parsed=False` | 计划 24 被拒 | REFUSED |

即：旧夹具上**协议 23 的 fault 计划根本无法装载**，退一步即使装载，报文也不被解析 →
`R1FaultScheduler.Accept` 只对 `facts.parsed && facts.gameplay` 施加 loss/jitter/定向规则，
所以“定向规则在协议 19+ 上完全没生效”是可复现结论，不是推断。修复后同一份计划在 24 上仍被拒。

离线夹具契约：`build/next-round/r6-p05-r1-contracts-04` → `TOTAL PASS 203/203`
（`revisions` 段 11 条 + 原有 192 条全部保持）。

---

## 4. 离线轨迹用例 `R6-P05a`（确定性载体）

门禁：`build/next-round/r6-p05-gate-03` → `R4_CONTRACT_FAILURES 0 cases=28`
（本批之前是 27；`protocol=23 recovery=3` 由二进制交叉校验）

`R6-P05a the same fault schedule changes only the frame an item runs in, not the applied sequence`
`legacyCounterexample=True newImplementation=True PASS`
`items=96 delivered=88 business=75 duplicates=13 movedItems=74 deferrals=74 overdueGrants=74
starved=0 frames=1482 sameSequence=True planRevision=23`

读法：
- 计划含 15ms/5ms jitter/1% loss/1% duplicate/500ms outage(C) 与 5 条定向规则（含 duty 报文的 duplicate）；
  outage/丢包真的**移除了工作量**（96 → 88 条投递、75 个唯一身份），13 个重复副本按身份去重、只执行一次。
- 旧语义（到达即执行）与当前语义（预算 + bulk 类 + 服务窗口续做）**执行序列逐条相同**（`sameSequence=True`），
  `movedItems=74`：只有 1 条恰好留在原帧，其余全部被推后 → “只有调度时刻改变”。
- `starved=0`：推迟没有变成饥饿（overdue 保证在服务窗口内续做）。

---

## 5. 实机：同一 fault schedule，旧候选 vs 新候选（T03-02）

两侧命令相同（仅候选不同）：

```
tests/run_r1_dungeon.ps1 -Scenario dungeon -CaseSet T03-02 -RoomSet all -TestLayout groups
  -Seed 438270 -FaultSeed 438270
  -FaultScript build/next-round/r6-p05-fault-trajectory-20260914/fault-plan-t0302-v3.json
  -CandidateProfile <profile> -OutputDirectory <attempt> -LaunchGame -TimeoutSeconds 900
```

- 旧候选：`r5-3488b4dc3a9a`（协议 22，**pre-R6**；DLL 取自 `build/next-round/r5-p02-legacy/EtgMultiplayerMod-current-backup.dll`，
  src 取自 `build/next-round/r5-boss-retiring-20260914/src-current`，profile 由 `make_neg_profile.py`
  以“归档二进制 + 当前夹具”生成）
- 新候选：`r6-d865108e345f`（协议 23，R6-P04 已验证的二进制，DLL 取自
  `build/next-round/r6-p04-single-item-20260914/EtgMultiplayerMod-r6d865108e345f.dll`）
- fault 计划 v3：`latency=15 jitter=5 loss=1% duplicate=1% outage=500ms(C)`
  + 定向规则 `0x80 c2h C drop×1`、`0x01 h2c C order21×1`、`0x80 h2c D duplicate×2`、`0x84 h2c D drop×1`

| 项 | 旧 `r6-p05-t0302-old-v5` | 新 `r6-p05-t0302-new-v5` |
| --- | --- | --- |
| infra | PASS | PASS |
| product | FAIL（机制行缺席：A 5 / B 2 / C 5 / D 5） | FAIL（负载形状行：A 1 / C 1） |
| 案例检查 | A 25 / B 32 / C 42 / D 42 | 同左 |
| fault 投递/丢弃/重复（B/C/D） | 109649/847/811、106695/976/781、107232/898/936 | 110311/863/830、111047/998/822、107213/887/897 |
| 定向窗口 | C `win=1 inc=0` | C `win=1 inc=0` |

两侧的 product FAIL 都不是“同一业务的两种结果”，而是**各自机制/负载形状的现实**：
- 旧候选缺 R6 机制 → `bulk/control 类、配额、catalog deferral 计数`等断言缺席（设计中的反例侧）；
- 新候选在 fault 下有两行**夹具负载形状**断言不再成立：
  `the host served control work while bulk was deferred (granted=40 whileBulkDeferred=0)`（A）与
  `the projectile quota really deferred part of the burst on C`（C）。机制本身存在（
  `bulkGranted=40`、离线 `R6-P03a/P04a` 仍是 PASS），是“fault 下这次负载没有形成那一次重叠/超配额”；
  两行都如实留在 `result.json` 与 `player.log`，未改判、未放宽。

轨迹对比：`tools/compare_p05_trajectory.ps1`（对 `-old-v5` / `-new-v5`）
→ `build/next-round/r6-p05-diff-v5-03/trajectory-diff.tsv`

```
TOTALS      outcome=258  timing=13  effort=234
P05_TRAJECTORY_OK  failures=0
```

- **outcome 258 项逐项相等**：包括 `terminal`（colliders/replica/state）、`projectile`（visible/renderer/sprite/
  texture/vertices/dangerous，按身份多重集）、`native-final`（hp/armor/wallet/floor/room/sealed/enemies/gun）、
  `id-exhaustion`（liveBefore/liveAfter/refusals）、`capacity-*`、`resource-*`、`retiring-visual*`、
  `create-burst`/`proj-create-burst` 的 `live`/`withheld`、`three-way` 的
  `live`/`monotone`/`vitalsReady`/`dummiesAllowed`/`baselineApplied`/`goopUnserved`/`playerMissing` 等。
- **timing 13 项全部不同**（`appliedMaxMs`、`spawnToReadyMaxMs`、`maxLatencyMs`、`collisionOffMs`、`monotonicSeconds`）。
- effort 234 项只报告不赋值判定（`acks 8↔13`、`meshBytes 31–35MB↔26–37MB`、`bulkGrowth 21↔18`、进度样本序列等）。
- 本次修改过一处**分类**（不是断言）并留痕：`withheld-owner-definition` 的 `target` 是每轮都不同的
  对端临时 UDP 端口（56602↔53704），`suppressed` 是“被抑制的发送条数”（457↔455，随刷怪节奏变化），
  两者都不是终态业务量；该行的业务契约由 `create-burst/proj-create-burst` 的 `withheld=`/`live=0` 断言。
  两个原始值都在 `trajectory-diff.tsv` 中可见。

### 5.1 保留的无效尝试（append-only，未删除、未改判）

| 目录 | 计划 | 结果 | 原因 |
| --- | --- | --- | --- |
| `r6-p05-t0302-old` | v1（3% loss/1200ms outage/ACK order21） | infra INVALID | 案例在 `004-burst-created` 阶段超时（C 落后一阶段）；从未到达产品断言 —— 计划对该案例的阶段窗口过重 |
| `r6-p05-t0302-old-v2` | v2 | infra PASS / product FAIL | 完成 |
| `r6-p05-t0302-new-v2` | v2 | infra INVALID | Quiesce 阶段 `incompleteWindows=1`（ACK order21 窗口只等到 1 个 ACK 就过期） |
| `r6-p05-t0302-old-v3` | v2（占空比夹具） | infra INVALID | 同上 |
| `r6-p05-t0302-old-v4` | v2（慢扫夹具） | infra INVALID | 同上 |
| `r6-p05-t0302-old-v5` / `-new-v5` | v3（把 order21 改到 0x01，窗口必然在 2s 内闭合） | PASS/PASS | 本轮证据 |

---

## 6. 本轮暴露的真实缺口（已记录，未修）

1. **mesh 通道无合并/背压（计划 §9 未完成项“dirty mesh 唯一化”）**：three-way 阶段 18s 内
   单客户端 0x79 达 **303,359（旧）/305,635（新）条**、`meshBytes` **31–37MB**；原“持续开火 + 快扫”
   版本更高（~30 万条 / 22MB）。本轮把夹具改成占空比 + 慢扫以免案例自身无法 Quiesce，
   但**产品侧仍未合并/背压**，这是 R6 剩余项，不是本轮的“已完成”。
2. **fault 下两行负载形状断言不成立**（§5 表）：`controlWhileBulkDeferred` 与“12 发 burst 被配额推迟”
   在弱网 + 该负载下不出现。夹具如实记 FAIL，没有把它改判成 SKIP；是否需要为 P05 追加一个
   “故障下也需要形成该重叠”的专门负载，留待 §9 其余步骤。
3. **R1 反例计划（v1）说明阶段窗口对 fault 强度敏感**：这是夹具限制，已留档，未通过降低阈值掩盖。

---

## 7. 证据索引

- 反例：`build/next-round/r6-p05-fault-trajectory-20260914/counterexample/{p05-old,p05-new,p05-unknown}.txt`
  （含 `p05-old.exe`/`p05-new.exe` 与编译用的旧 engine 源 `build/four-player/r6-weak80-t0302g/inputs/tests/R1FaultEngine.cs`）
- 离线夹具契约：`build/next-round/r6-p05-r1-contracts-04/`（`TOTAL PASS 203/203`）
- 离线门禁：`build/next-round/r6-p05-gate-03/`（`R4_CONTRACT_FAILURES 0 cases=28`，含 `R6-P05a`）
- 实机：`build/four-player/r6-p05-t0302-old-v5/`、`build/four-player/r6-p05-t0302-new-v5/`
  （各自 `fault-results.json`、`fault/*-delivery.tsv`、`*/T03-02-1-observations.tsv`、`result.json`）
- 轨迹对比：`build/next-round/r6-p05-diff-v5-03/trajectory-diff.tsv`（`P05_TRAJECTORY_OK failures=0`）
- 归档：`build/next-round/r6-p05-fault-trajectory-20260914/`
  （`fault-plan-t0302.json` v1、`-v2.json`、`-v3.json`、`src-current-r6d865108e345f/`、
  `EtgMultiplayerMod-r6d865108e345f.dll`、`EtgMultiplayerMod-r6-3ecb2b495378-rebuild-of-same-sources.dll`、
  各版候选 profile 的 `*-inputs-v1/v2/v3-preserved.json`、`compare_p05_trajectory.ps1`、`fixture-current/`）

## 8. 边界（本轮未做/未测）

- 未做：超支单项的降级/隔离、4MiB 字节窗口与 per-peer deficit 轮转、§9.4 其余步骤、配额按真实 B/2B 标定（同前几轮）。
- 未做：mesh 合并/背压（§6.1）；旧候选侧没有离线门禁（其协议为 22，门禁样例按当前源编译，天然不回测旧产品）。
- 未测：真实四机/公网/Steam；R14 的 dist/公网 G 仍缺外部条件。
- 产品源本轮零改动：`r6-d865108e345f` 的 `build == deployed`
  （`D865108E345FE37664B24DCA66C63DF42756B3B7922E7BF5A5790463ACB044A4`）。
  说明：期间为换回旧候选做过源码交换，回来后的 `build_and_run.ps1 -DeployOnly` 重建得到字节不同的
  `r6-3ecb2b495378`（源相同、编译器非确定性），该重建二进制已留档，但**本轮实机证据用的是
  R6-P04 验证过的 `D865108E345F` 二进制**，没有把未验证的重建引入证据链。
