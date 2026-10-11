# R5 第三增量：弹丸模板 descriptor 定向应答 + 有界 pending（计划 8.2.1/8.2.3/8.2.6）

候选：**`r5-f08b5ae24fa5`**（**协议 21** / recovery 3；build == deployed；profile 92 项
`build/candidates/r5-f08b5ae24fa5.json`；门禁 `R4_CONTRACT_FAILURES 0 cases=16`，
`build/next-round/r4-contracts-20260914-052349-846`）。

本增量把“dead owner 迟到弹”从 **依赖曾见过 owner 的 guid** 推进到
**可从 host 定向取回资源身份**，并把“模板一直不到”的路径从“永久 pending”改为
**固定窗口 + 显式失败记录**（协议 20 → 21）。定向应答的实机闭环已由 T03-02 的
“never-observed owner” 变体证明（含修复前 FAIL → 修复后 PASS 的真实反例对）。

---

## 1. 实现（产品）

### 1a. 独立 descriptor 契约（新文件 `src/EtgMultiplayerProjectileDescriptorWire.cs`）

Unity-free、与离线合同套件同一份字节定义（沿用 `GoopWire` 的模式）：

- `MsgEnemyTerminalDefinition = 0x15`：`magic(4) type(1) revision(1) owner(2) guidLen(1) guid(n) template(2)
  kind(1) module(1) variant(1)`，长度精确 = `14 + n`，`1 ≤ n ≤ 64`；
- 资源身份（第 8.2.1 条：guid + bullet bank entry + kind/module/variant）**与 owner 引用分离**：
  owner 只作应答路由，不进入缓存键的长期身份；
- `ValidateShape` 供 `IsCompletePacket` 使用；`owner == 0`、`kind > 2`、长度不符、revision 不符一律拒绝，
  绝不半解码进终态槽；
- 只在**客户端** dispatch 分支处理（`HandleWorldPacket`），host 不设该分支：客户端永远不能借它让
  host 缓存外来 guid；
- `PendingProjectilePolicy`：`TemplateDeadlineSeconds = 1.5s`、`PendingCapacity = 512`，
  决策只有 `Retry / DropTemplateMissing / DropOverflow` 三种（8.2.6 的“有限恢复与错误路径”）。

### 1b. Host 端：owner 已死也能回答（8.2.3）

`HandleEnemyRequest` 对“已不在 live 索引”的 id：若终态描述槽 `DeadEnemyGuid(id)` 有值，
先回 `MsgEnemyTerminalDefinition`（资源身份），**再**回原有 removal 补偿包。
新计数：`terminalDescriptorReplies`。
接收端 `HandleEnemyTerminalDefinition` 只写终态槽（`RememberDeadEnemyGuid`）并清掉该 owner 的
missing 记录：**不生成副本、不启用 AI、不加碰撞**，不是 Spawn。新计数：
`terminalDescriptorsReceived` / `terminalDescriptorRejects`。

**实机用例暴露并修复的两个真实缺口**（候选 `r5-3755fae12fff` 上的 B 端 `product=FAIL`，
run `build/four-player/r5-desc-live5`：`descriptors=0 retries=714 drops=6`，三枚弹全部不可见）：

1. **host 自己的移除路径没有落终态 guid**：`BroadcastEnemySnap` 的死亡/掉线清扫直接
   `enemyStates.Remove`，而 `RememberDeadEnemyGuid` 只在客户端 `HandleEnemyRemove` 里调用 →
   host 对“自己移除的 owner”根本答不出 descriptor。现在在移除前捕获 `st.guid` 入终态槽。
2. **客户端对被墓碑化的 owner 不再请求**：`TickEnemyRecovery` 用
   `!IsEnemyTombstoned(id)` 过滤，而“先收到 removal（墓碑）、后收到迟到弹”正是本用例的顺序 →
   请求从未发出。现在改为：墓碑但**无终态 descriptor** 的 id 仍可请求；
   若 removal 到达时确实没有任何资源身份，则停止请求并记 `missingOwnerDescriptorDrops`
   （有限错误路径，不是无限请求循环）。

### 1c. 客户端：有界 pending（8.2.3/8.2.6）

`TickClientProjectiles` 的 pending 重试改为：

- 先判 `ResolveProjectilePrefab` 是否可解析：
  `DropTemplateMissing`（超过 1.5s 仍未解析）→ 移除并 `pendingProjectileTemplateDrops++`，
  同时把 owner 留在 `missingEnemyIds`（定向请求继续，后续弹仍可解析）；
  `DropOverflow`（> 512）→ `pendingProjectileOverflowDrops++`；
  未解析但未到期 → `pendingProjectileTemplateRetries++`；
  已解析 → 正常创建。
- 关键修正：旧代码用 `lastPacket`（每个快照刷新）当窗口，等于**永不超时**；
  现在窗口从 `receivedAt`（首次见到）起算，不可被刷新滑移（与 8.4 的 mesh 窗口同一原则）。

## 2. 离线证据（门禁 16 用例）

`tests/R4GoopContractTests.cs` 新增两条，均为“旧语义真实反例 + 新实现通过”的双跑：

| 用例 | 内容 | 旧语义反例 |
| --- | --- | --- |
| R5-P03 | 终态 descriptor 往返、revision 精确、7 种畸形（截断/空 guid/超长 guid/owner=0/kind=3/错类型/null）全部拒绝 | `R5LegacyDescriptorReference.CanAnswerTerminalDefinition` 恒为 false：旧 host 无终态应答，未见过 owner 的端拿不到任何资源身份 |
| R5-P04 | 有界窗口：已解析→重试、窗口内→重试、超期→`DropTemplateMissing`、超容量→`DropOverflow`、已解析不受容量计时影响、窗口与容量有界 | 旧 pending 恒重试且从不到期（`RetriesForever`） |

门禁结果：`R4_CONTRACT_FAILURES 0 cases=16`（protocol=21 recovery=3，profile 逐项哈希校验通过），
R4 的 14 条用例在协议 21 下仍全绿；`R4BinaryProbe.ps1` 的层守卫新增 `0x15` 白名单断言与
`ScopeOf(0x15) == ScopeOf(0x11)`（同为楼层作用域）。

## 3. 四端实机（协议 21，最终候选 `r5-f08b5ae24fa5`）

### 3a. 定向应答的实机闭环（T03-02 “never-observed owner” 变体）

夹具（`tests/TestDungeonMechanicCases.cs`）：T03-02 阶段里 host 把 owner 的**定义数据报**
按目标槽 1 的端点在真实发送路径（`SendTo` 前缀）上**扣下**，于是该客户端只有快照里的 owner id、
没有 guid、也没有副本；三枚 owner 死后才注入的弹到达时，它唯一可能的解析路径就是
“pending → 定向请求 → 终态 descriptor”。

| run | 结果 |
| --- | --- |
| `build/four-player/r5-desc-live5`（修复前构建） | B **product=FAIL**：`descriptors=0 retries=714 drops=6`，三枚弹全部不可见；A/C/D PASS |
| `build/four-player/r5-desc-live6`（修复后） | **四端 infra=PASS product=PASS**；B 4/4：host 确实扣下定义、host 用终态 descriptor 应答、pending 路径确实等待过、窗口结束前解析成功；三枚弹 `visible && dangerous` |
| `build/four-player/r5-desc-live7`（最终夹具哈希） | 同上，四端全绿（门禁同版 `r4-contracts-20260914-052700-334`，`cases=16`） |

其余 attempt 原样保留：`r5-desc-live`（夹具在客户端侧误扣了房间敌人的定义，3 FAIL，已改为
host 侧精确扣压）、`r5-desc-live3`（陈旧 profile 导致 INPUT_CHANGED INVALID）、
`r5-desc-live4`（Harmony 前缀参数名不匹配抛异常，fixture 侧，已修）。

### 3b. 回归

| run | 用例/场景 | 结果 |
| --- | --- | --- |
| `build/next-round/r4-contracts-20260914-052349-846` | 门禁 16 用例 | `R4_CONTRACT_FAILURES 0 cases=16`，protocol=21 recovery=3，profile 逐项哈希校验通过 |
| `build/four-player/20260914-052351-262` | `-Scenario meshes`（含 R5-M01/M02 与全部既有可视化阶段） | 四端 129/130/128/128，**0 FAIL** |
| `build/four-player/r5-desc-t0601-final` | T06-01（R4 goop） | 四端 `infra=PASS product=PASS` |

## 4. 明确未做（不得当作已验证）

- **descriptorId 协商表（8.2.1 的“网络只传受协商 descriptorId”）仍未实现**：当前传的是
  guid + 元组（自描述），双方没有协商 id、也没有 capabilities/content manifest 的加入时拒绝（8.2.6 前半）。
- **资源身份与本层 owner 关联索引的彻底分离（8.2.4）**：`ProjectileTemplateKey` 仍含 owner 字段；
  缓存键改为资源键（guid + 元组）并保留 owner→资源关联索引是下一增量的工作，
  以便同一 guid 的多 owner/多次死亡共享模板条目、减少淘汰。
- 本增量的实机覆盖只到 T03-02（普通网）；弱网（80/150ms、重复/乱序/恢复）下的定向请求-应答往返未测。
- R5-P02 的真实容量压力、M02 真实 UDP 定向变体、E01/E02/E03 仍待做。

## 5. 与既有记录的关系

- 修复前反例与 mesh 证据见 [R5 两槽 mesh 记录](r5-mesh-twoslot-2026-09-14.md)；
  死 owner 首增量见 [R5 死 owner 记录](r5-dead-owner-2026-09-14.md)。
- 协议版本由 20 升到 21：R4 交付记录里的“协议 20”是其历史时点的候选描述，未改写；
  本批最终候选以 21 记录。R1 冻结基线（协议 17）与其只读记录不受影响。
- 全部失败 attempt、门禁目录、四端 run 目录原样保留（append-only）。
