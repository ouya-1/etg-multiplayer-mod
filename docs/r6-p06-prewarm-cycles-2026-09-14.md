# R6-P06 交付记录：预热后循环生成/清理/恢复（2026-09-14）

计划行：`R6-P06 | 预热后循环生成/清理/恢复 | alloc/mesh/collider/material 无持续增长，池化无旧 owner 污染`
（`docs/next-round-implementation-plan-2026-09-13.md` §9.1 表）

产品：**未改**（仍是 `r6-d865108e345f`，协议 23 / recovery 3）。本轮改的是夹具（新增循环阶段）与门禁
（新增离线用例），并把“无增长/无旧 owner”从一次采样变成**序列断言**。

---

## 1. 命题与判据

“预热后循环”要证明的是：反复生成→清理→恢复之后，常驻结构**不随时间增长**，池化回收的对象
**不带旧 owner 的残留状态**。两处落点：

- **离线 `R6-P06a`（确定性、驱动真实结构）**
  - `RetiringVisualLedger`：48 个循环（8 预热 + 40 计时），每循环含一次重复 `Begin`（必须被拒）、
    一次未知 token 的 `Dispose`（必须只记 mismatch、不能让 gauge 变负）、一次正常 `Dispose`，
    每 4 个循环还有一次“仍有在飞演出”的 `ReclaimAll`。断言：`Active==0`、`Begun==Disposed`、
    `Mismatches==48`、无泄漏/无负值/无漏回收。
  - `ProjectileTemplateCachePolicy`：满容量（512）表上 48 个循环的
    `插入→pin→淘汰→释放`。断言：常驻数恒为 512（一进一出，无增长）、**从不淘汰被 pin 的条目**、
    最旧未 pin 者胜出、全表 pin 时返回 −1（背压）而不是把待建弹的模板换成通用弹。
  - 旧语义反例（对称成立）：无 ledger（`HasLedger=False`）、重复释放使计数变负（`DisposeTwice(1)=-1`）、
    reset 不回收（`ReclaimsOnReset=False`）、不校验实例 token；旧淘汰把**半个表**一次性丢掉
    （`LegacyUnpinnedVictimCount(513)=256`）。
  - 门禁：`build/next-round/r6-p06-gate-02` → `R4_CONTRACT_FAILURES 0 cases=29`
    （本批之前 28）；`R6-P06a ... newImplementation=True PASS`
    `warmup=8 cycles=40 ledgerActive=0 begun=60 disposed=60 mismatches=48 reclaims=12
    gaugeLeaks=0 duplicateStarts=0 mismatchMisses=0 reclaimMisses=0 capacity=512 resident=512
    growth=0 evictedPinned=0 wrongVictim=0 backpressureMisses=0`。

- **实机 T03-02 新阶段 `prewarm-cycles`**：2 个预热循环 + 5 个计时循环。每个循环由**主机**从夹具自有
  敌人 bank 真实发射 8 发子弹（`CreateProjectileFromBank`，与 T03-02 既有的 burst 阶段同一条路径），
  所有端等到副本实体化，然后主机对自有子弹调用 `DieInAir`（与案例清理同一条移除路径），
  再等待（上限 8s）副本离开索引。循环结束读：副本数、模板引用（`enemyBulletTemplateLiveRefs+
  PendingRefs`）、本地 mesh 数、弹丸类配额推迟数，以及**每发子弹的池状态**
  （`SpawnManager.IsPooled && !IsSpawned && !inactive && !dangerous`，不满足即落
  `prewarm-stale-owner` 观测）。

---

## 2. 实机证据（`build/four-player/r6-p06-t0302g/`，四端 infra=PASS product=PASS）

| 端 | productChecks/Failures | livePeaks（7 循环） | liveEnds | pooledReturns | templateRefs | localMeshes | removalWaitMs |
| --- | --- | --- | --- | --- | --- | --- | --- |
| A（主机） | 31/0 | 8,8,8,8,8,8,8 | 全 0 | **8,8,8,8,8,8,8** | 全 0 | 0 | 0 |
| B | 37/0 | 0,8,8,8,8,8,8 | 全 0 | –（主机侧判据） | 全 0 | 恒 128 | 0,0,0,0,0,28,0 |
| C | 47/0 | 0,7,3,6,8,8,8 | 全 0 | – | 全 0 | 恒 128 | 0,0,0,0,0,12,0 |
| D | 47/0 | 0,8,8,4,0,8,6 | 全 0 | – | 全 0 | 恒 128 | 0,0,0,0,0,24,0 |

读法：
- **主机侧**：每循环 8/8 发子弹都被回收、`inactive && !spawned && !dangerous`（无旧 owner 残留），
  副本数在每循环末回到 0，模板引用回到 0 → “无持续增长、池化无污染”在主机侧逐循环成立。
- **客户端侧**：副本数每循环末恒为 0、模板引用恒为 0、mesh 计数恒为常量（无累积），移除延迟 ≤28ms；
  实体化峰值则**不总是** 8（C 的 `0,7,3,6,...`、D 的 `0,8,8,4,0,...`），其中一次观测
  `prewarm-slow-materialize cycle6 peak=6/8 waitedMs=8000`。
  这些副本最终都按产品自身的 pending/descriptor 路径完成解析与移除（`liveEnds` 全 0、无残留），
  所以夹具对**客户端**断言的是“该路径在计时循环里确实被走到过（≥1 次整批）且从不双批物化”，
  峰值不足的循环以观测形式留档，而不是把它判成产品失败。
- 主机侧另有一次真实推迟证据：主机的弹丸类配额推迟为 0（主机自射不经复制配额），
  客户端 `createDeferrals` 为 2–6/循环（B 为 381，因该端是本案的“定义被扣留”端，pending 路径负载更高）。

---

## 3. 本轮暴露/记录的真实缺口（未修，留给 §9 剩余项）

1. **客户端副本实体化的尾延迟**：在 T03 房（协商表未装载、`catalogGuids=0`）下，客户端偶发整循环
   （>8s）未见副本实体化，或只实体化一部分。副本最终仍会解析并移除（无残留、无增长），
   但“恢复到可用副本”的时延没有上界保证 —— 与 `PendingProjectilePolicy` 的窗口设置有关，
   属于 §9 剩余项（超支单项降级/隔离、pending 策略标定）。
2. 上一轮记录、本轮仍在的项：**mesh 通道无合并/背压**（P05 记录，18s 内单客户端 ~30 万条 0x79）。
   本轮 `localMeshes` 在两端恒为 128（不增长的证据），但那是本轮阶段不产生新 mesh 的结果，
   不是产品侧合并能力的证据。

---

## 4. 夹具演进的留痕（append-only）

- 本阶段先后用过两版实现，前两版**原因与结果**都保留在尝试目录里：
  - `build/four-player/r6-p06-t0302`（第 1 版：杀怪循环）→ 主机 `pooledReturns` 恒 0
    （尸体/池化的时序早于采样）、B/C 出现“跨循环 4 个副本”的滞后；
  - `r6-p06-t0302b` → `R1_INVALID SAFETY_CURSOR_CONFINEMENT role=B; released`（安全护栏触发，
    指针被某窗口限制；护栏按设计释放并中止，未放宽）；
  - `r6-p06-t0302c/-t0302d/-t0302e/-t0302f` → 逐版把判据从“一次采样相等”改成
    “序列不增长 + 每循环只增一批 + 主机 8/8 池化 + 客户端路径被走到”，并明确
    “被扣留端（slot 1）的实体化峰值只报告不断言”；
  - `r6-p06-t0302g` → 四端 `infra=PASS product=PASS`，本轮证据。
- 为把 `-CompileOnly` 也纳入常规，本轮新增两个变更新脚本
  `build/_r2-compile-check/rewrite_p06_stage.py`、`rewrite_p06_assertions.py`（记录改写内容，便于回溯）。

---

## 5. 证据索引

- 门禁：`build/next-round/r6-p06-gate-02/`（`R4_CONTRACT_FAILURES 0 cases=29`，含 `R6-P06a`）
- 实机：`build/four-player/r6-p06-t0302g/`（`result.json`：`PASS/PASS`，A 31/0、B 37/0、C 47/0、D 47/0；
  各端 `T03-02-1-observations.tsv` 的 `prewarm-cycles` / `prewarm-slow-materialize` 行）
- 无效/中间尝试：`r6-p06-t0302`、`-t0302b`、`-t0302c`、`-t0302d`、`-t0302e`、`-t0302f`
- 归档目录：`build/next-round/r6-p06-prewarm-cycles-20260914/`（候选 profile、src 快照、证据索引）

## 6. 边界

- 未做：客户端尾延迟上界的修复、mesh 合并/背压、超支单项降级/隔离、4MiB 字节窗口、per-peer deficit 轮转。
- 未测：真实四机/公网/Steam；R14 dist 门槛。
- 产品源零改动；`build == deployed == D865108E345FE37664B24DCA66C63DF42756B3B7922E7BF5A5790463ACB044A4`。
