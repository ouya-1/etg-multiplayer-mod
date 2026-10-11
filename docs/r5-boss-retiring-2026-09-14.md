# R5 第七增量：Boss 死亡演出接入 RetiringVisualLedger（计划 8.5.4，R5-E02 Boss 分支）

候选：**`r5-3488b4dc3a9a`**（**协议 22** / recovery 3；build == deployed；profile 98 项
`build/candidates/r5-3488b4dc3a9a.json`；门禁 `R4_CONTRACT_FAILURES 0 cases=23`，
`build/next-round/r4-contracts-20260914-074957-213`）。

第六增量把**通用**死亡演出接进了退役视觉账本，但 **Boss 分支**（`ManualDeathHandling` +
专用 death controller 的多阶段演出）仍然延续旧行为：没有 controller、没有可识别的死亡入口、
或演出抛异常时，**冻结的副本 body 会一直留在场景里**（计划 8.5.4 明确要求“Boss 没有匹配视觉入口
也必须回收”）。本增量把这条路径也统一到账本。

---

## 1. 实现（产品，`src/EtgMultiplayerBossDeath.cs`）

- 进入时先 `Begin(token)`（token = 副本 body 的 `GetInstanceID()`）；重复终态直接销毁多余 body 并返回，
  不会漏出第二个 Boss 尸体。
- **无 death controller** → 打点 + 立即 `RetireBossBody(MissingEntry)`（销毁 body 并记账）；
- **controller 存在但没有可识别的死亡入口**（`OnBossDeath/OnDeath/StartDeathSequence` 全无）
  → 同样 `RetireBossBody(MissingEntry)`；
- **演出启动成功** → 额外启动 `WatchBossDeathShow` 看门狗：固定 6s 上限内等待，
  body 已由演出自行销毁记为 `ClipDone`，否则由上限销毁并记 `Timeout`；
- **异常路径**（反射调用或演出启动抛异常）→ `RetireBossBody(MissingEntry)`；
- 三条出口都走同一个 `RetireBossBody`：销毁 body + `Dispose(token, reason)`，
  换层/断连仍由既有的 `ClearDeathFx → ReclaimAll(Reset)` 覆盖。

离线契约不变（R5-P10 已覆盖 `Begin/Dispose/ReclaimAll` 的幂等、出口原因、gauge 不为负与延迟），
本增量的“机制测试”是实机 Boss 演出路径与旧候选上的真实反例（下节）。

## 2. 实机（四端）

夹具 `tests/FourPlayerBossScenario.cs` 在原有“客户端重放分阶段 Boss 死亡演出”之后，
按**增量（delta）**断言本次 Boss 死亡确实走账本：

```
BOSS-RETIRE role=B active=0 shows=0->1 disposed=1->2 reasons=1->2
```

- `shows` 增量证明走的是 **Boss 分支**（不是通用死亡演出）；
- `disposed`/`reasons` 增量证明这次演出**经由账本释放并记了出口原因**；
- `active=0` 证明演出在固定上限内被回收、没有挂着。

| run | 产品修订 | 结果 |
| --- | --- | --- |
| `build/four-player/20260914-080057-377` | 上一候选 `r5-6f25fbf6f9c8`（有账本、Boss 分支未接线） | **真实反例**：B/C/D 各 2 PRODUCT-FAIL（`disposed=1->1`、`reasons=1->1` 无增量）；`shows=0->1` 在两边都通过，恰好证明判据就是账本增量 |
| `build/four-player/20260914-080240-798` | 新候选 `r5-3488b4dc3a9a` | **四端全绿**：A 96/96、B/C/D 90/90，0 PRODUCT-FAIL；每端 `disposed/reasons` 均有增量 |

> 注意：四端场景 runner 的总判定只看 `Check` 计数，`CheckProduct` 的失败不会推翻
> `FOUR-PLAYER-PASS`；两个 build 的 PASS 行都一致，因此本次判据以 **PRODUCT-FAIL 行与
> BOSS-RETIRE 增量**为准（上表即按此记录）。

## 3. 夹具修正（诚实记录，非产品缺陷）

为让这条路径能被真正跑到，本增量修了两处**陈旧夹具**：

1. **注入覆盖断言锚在实测流量上**。原断言要求每个客户端“丢过” `0x73/0x55/0x76`
   三种 ACK，而本场景客户端实际发出的类型（新增 `BOSS-OUT-TYPE` 直方图）是
   `0x09/0x02/0x06/0x0C/0x0E/0x4F` —— 三种 ACK 一个都没有：
   `MsgPickupAck` 被 R3 的 `PersistClientRecovery()` 门控、`MsgBossAssemblyAck` 只在 gate owner 路径、
   `MsgRocketAck` 只在客户端自己处理到 rocket end 时发送。原断言因此永远失败并**中断后续阶段**。
   现在丢弃集合改为客户端真发的三类（`0x02` 心跳 / `0x06` 身份 / `0x0C` 楼层就绪），
   断言仍要求“接收 6 类 + 发送 3 类”这一形状（强度不变，锚点改为可观测事实）。
   **未决产品问题**（不当作已修）：这三种 ACK 在四人流程中是否本应出现、由谁发送，
   需要单独定性；本增量只修夹具，不改 ACK 语义。
2. **客户端等待不再用 `WaitFor`**：`WaitFor` 在 `failed` 已置位时 `yield break`
   会终止整个协程，导致“前面的夹具断言失败 → 后面的 Boss 退役证据被吞掉”。
   改为显式有界循环，断言结果照旧如实上报。

## 4. 回归（同候选 `r5-3488b4dc3a9a`）

| run | 场景 | 结果 |
| --- | --- | --- |
| `build/next-round/r4-contracts-20260914-074957-213` | 门禁 23 用例 | `R4_CONTRACT_FAILURES 0 cases=23`（protocol=22 recovery=3 由二进制校验） |
| `build/four-player/20260914-080240-798` | `-Scenario boss`（含 E02 断言） | 四端全绿，见 §2 |
| `<foyer>` | `-Scenario foyer` | 见 §4a |
| `<meshes>` | `-Scenario meshes` | 见 §4a |
| `build/four-player/r5-boss-t0601` | T06-01 | 见 §4a |
| `build/four-player/r5-boss-t0302` | T03-02（通用死亡演出 + 资源键 + E03 阶段） | 见 §4a |

### 4a. 回归结果

四个 run 全部通过：foyer `20260914-080434-370` 四端 `FOUR-PLAYER-PASS`；
meshes `20260914-080523-914` 四端 `FOUR-PLAYER-PASS`（含真实 UDP 变体）；
T06-01 `r5-boss-t0601` 与 T03-02 `r5-boss-t0302` 均四端 `infra=PASS product=PASS`。
门禁 `r4-contracts-20260914-074957-213` = `cases=23`。

## 5. 明确未做（不得当作已验证）

- **T08-01 观测契约与 R1 故障计划的 outage 通路**：R1 侧的 `-FaultScript` 目前只应用
  延迟/丢包/重复/规则，`outage` 命令只有 `-Scenario stutter` 在用，`R1FaultPlan.Validate`
  的协议上限还是 19（当前协议 22）；因此 T08-01 即使有实现（`RunReconnectStateCase`）也无法按
  声明的 “outage:0.5s/2s” 输入运行。**未做**。
- E03 的 600s 重放 soak、R5-P02 实机容量边界压力（513 模板）未做；
- M02 只覆盖 `0x79` mesh 的真实 UDP 变体，shots 等其它玩家类报文未做；
- 上面 §3.1 的三类 ACK 语义未定性。

## 6. 与既有记录的关系

- 通用退役视觉（第六增量）见 [R5 退役视觉记录](r5-retiring-visual-2026-09-14.md)；
  本增量只补 Boss 分支，不改写那份记录。
- 协议仍为 22，recovery 3；R1 冻结基线（协议 17）与其只读记录不受影响。
- 失败/INVALID attempt 原样保留（`20260914-075013-353`、`20260914-075441-960`（夹具等待被吞）、
  `20260914-075700-454`（绝对量断言过弱，被既有账本条目满足）、`20260914-080057-377`（反例））。
