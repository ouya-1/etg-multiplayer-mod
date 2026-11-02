# #369 根姿态同 seq 边界与死后位移缺口（2026-11-02）

## 结论摘要

本轮补了默认关闭的只读根姿态量具，跑了一次同机双端窗口，得到两条可复用的严格结论，并发现一条**尚未修复**的新表现缺口。

| 项 | 结果 | 级别 |
|---|---|---|
| 死亡前根姿态双端一致 | 412 对同 `sampleSeq`，410 对逐轴差 ≤1/32；客机 seq 0..411 连续无漏号 | STRICT（同序号） |
| 死亡后主机根位移 | 从 167.750,28.750 滑到 162.438,28.250 = **5.3355** 单位 | 实测 |
| 死亡后客机根位移 | 8 个样本逐位相同 = **0** | 实测 |
| 两端终点残差 | **5.669** 单位 | 实测 |
| 原 v7 两槽 | 仍 **2 FAIL / max12**（普通口径） | 未改判 |

## 量具

- 路径：`tests/RealPlayEnemyRoster.cs`（+约 100 行）、`tests/fixtures/enemy-roster/roster-369-spectre-apply.tsv`（追加 `rootpose`）。
- 复用既有 `EnemyRosterRootBegin/Sample/Emit` 与 3000 行预算，不新建字典或并行架构；未开 `rootpose` 时去重键与全部旧字段逐字不变。
- 尾追加：实际 `xyz/hp/dead`，仍在产品 `enemyStates` 表时再带同一 `EnemyState` 的 `sampleSeq/net/lastPacket/lastPoseAt`；离表写 `state=missing`，不补 0。
- 位置**不**进去重键，只加真实序号与死亡位；预算上限约 2285 行 < 3000（10 Hz × 228.5 s 最坏情形）。

## 检查与执行

- 离线三门各一次 exit0：候选路径/空白、切片回归 **52 tests OK**、真 probe 编译 **138 源 / csc0 / errors0 / warnings155**。
- 独立静态核验 `confirmed`（5 文件），三项当时 unverifiable 已闭环：`EnemyState` 私有字段名/类型已实读；行预算按发送速率算过；分析器按角色单日志路径读取。
- 应用：`git diff --cached --binary | git apply --3way` 干净应用，两文件与候选逐字一致（blob 相同）。
- 原生：`build/real-play-20261102-spectre-rootpose-r2`，一次 exit0 / **129.8 s**，同机 Direct / seed 892748981 / HP100 诊断 / 单层 / 2 角色；A PID 16828、B PID 4832 均 disposed、failures 空。

## 已确认的产品行为

- 独立核验 confirmed：`decompiled/AIActor.cs:1232-1236` 在 `IsDead` 时仍把 `m_knockbackVelocity` 写入刚体；`HealthHaver.Die` 不清速度；`EtgMultiplayerDeathFx` 只读 actor 位置、写的是独立 corpse；客机副本 `Velocity=0`、`ForceAlwaysUpdate=false`，terminal 后不再驱动。
- 因此客机**不是**漏包或未落根：它在死亡前完整收到了最后一个 live 序号，之后停在最后权威位置；主机那具死亡身体继续被原生击退推动。

## 未修复缺口与边界

- 缺口：产品死亡重放协程不携带死亡后的根位移，最坏约 5.3 单位、持续约 0.6 秒（本窗口）。
- 不修的原因：修复需要新增一条死后位置数据源；协议当前为 151 且已发行 v0.151.0，不为单条表现缺口升版。`#369` 票面本身明确规定“根 0x10 不计”，该缺口不属于本票验收口径。
- 未核：客机运行时刚体标志未打印（只有静止行为证据）；`m_knockbackVelocity` 的具体写入者未读；`HealthHaver.FinalizeDeath` 函数体未读。

## 后续

- 若要修，应作为独立票：定义死后位置通道（或复用尸体位置通道的语义扩展），并给出正常难度与真实四端的呈现证据。
- 原 `4420746d` 的 seq2201/2 边界、N2 与旧 369q 的两 FAIL/seq5457 全部保留，不倒填、不洗绿。
