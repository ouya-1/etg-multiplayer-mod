# R6-P12 交付记录：Goop baseline 组装与安装落地（2026-09-14）

批次：R6（计划 §9.3 bulk baseline / §9.5 组装契约 / §9.6「不得半基线 Ready」）。
入口：P11 交付记录 `docs/r6-p11-bulk-window-2026-09-14.md` 第 4 节里强制的 T06-01 产品 FAIL
（`build/four-player/r6-p12-t0601/`），按规则保留、不改成 SKIP，由本批次修复。
最终候选：`r6-11ab69a05ef2`（protocol 23 / recovery 3，与 P09-P11 相同，未改版本号）。
**结论：T06-01 转 PASS**（`infra=PASS product=PASS protected=True`，A 5/0、B 4/0、C 3/0、D 3/0），
判据是**独立原生 oracle 逐 cell 字段匹配 387/387**（`mismatch=none`），不是产品自报计数。

## 1. 现场数据（同一 T06-01 / seed 438270 / 四端同机）

| 阶段 | 候选 | 关键行 | 判定 |
| --- | --- | --- | --- |
| 入口 FAIL | `r6-p12`（P11 末） | 接收端 43 part / 0 chunk / installs=0，baseline 反复 announced | FAIL（P11 记录） |
| 组装修复 | `102f1d046925` | B `in3 ic387 ap1 rp1 ms4.3`，`9 chunks, 387 cells queued for install` | 传输已通，安装落空 |
| 落地区分 | `02bbe43c15c1` | 产品 lens 回读 387，独立 oracle `actN=0` | 判为「计数≠原生状态」 |
| 扫描语义定位 | `3e346c52fb0d` | `blk387:ex381`、`fin3/0`、`mgr=-71250` 与 oracle `#-71250` 同实例 | 根因确认（见 §2） |
| **收敛 PASS** | **`11ab69a05ef2`** | `got=387 resident=387 keep=387 mismatch=none`、`oracleMgrs raw=1+193+193` | **PASS** |

`r6-p12-t0601u`（`3e346c52fb0d`）本身记为 `infra=INVALID`：runner 检测到运行期间工作树
`src/EtgMultiplayerGoopBaseline.cs` 哈希变化（当时我正在写入「keep 按 baseline 只算一次」的修正），
`reason=PROTECTED_INPUT_CHANGED`。该 attempt **原样保留、不采信、不改判**，随后用冻结源码重跑得到 PASS。

## 2. 根因（两条，互相独立，都有反例）

**R6-P12a — 多 part 块里每个 part 声明了整块的 cell 数。**
发送端 `GoopWire.BuildChunk(..., chunk.cellCount, ...)` 把整块 raster 的 256 写进每个 part；
接收端 `ValidateChunk` 要求「解码出的 cell 数 == 声明的 cellCount」，于是多 part 块的**每个 part**
都在 `IsCompletePacket` 完整性闸门被判非法并**静默丢弃**（该闸门只经 `ProfileInvalidPacket`，
而它被 `if (!profileEnabled) return;` 挡住，地下城运行不传 `-etgm-perf` ⇒ 计数永远是 0）。
只有 `partCount==1` 的数据报通过 ⇒ 9 块里多 part 的块永远凑不齐 ⇒ aggregate 永不匹配 ⇒ install 恒 0 ⇒
客户端按保留窗口反复重发同一缓存 baseline（死锁）。
修复：每个 part 声明**自己的**解码 cell 数（`partCells.Count`）。

**R6-P12b — 切片安装的 authoritative 扫描删掉了兄弟切片刚写的 cell。**
安装为了限制单帧成本按 slice 切分（每批最多 64 cell），但每一批都以 `authoritative=true` 调用，
而 authoritative 扫描只认**本批的 wanted 集合**，把它不认识的一切当 stale 删除。于是 slice N 的扫描删除
slice N-1 刚写入的 cell。现场账：`blk387`（写入 387 次）、`ex381`（被后续切片当 extras 删除 381 个）、
排空后 `fin3`（只剩最后一个切片的 3 个 cell）。产品自报的 `cells=387` 是**写次数**，不是**驻留量**；
20s 判定窗口内残余 cell（life≈11.6s）自然衰减后，房间的原生 map 为空，独立 oracle 报 `got=0, actN=0`，FAIL 正确。
修复：`GoopNativeRestoreBatch` 增加 `keep` 参数（authoritative 扫描保留 keep 中的 cell），安装路径传入
**整快照的 keep 集合**，并且**按 baseline 只计算一次**（缓存 `goopBaselineKeep`/`GoopBaselineKeepForId`）——
按 tick 重算只能覆盖「剩余队列」，tick 2 的扫描仍会删 tick 1 的安装（该半修版本实测 `resident` 仍回落 3）。

## 3. 判据与反例（离线契约 + 现场）

离线门禁 `tests/test_r4_contracts.ps1`（`build/next-round/r6-p12-gate-21`，33 例 0 失败）新增两例，
都在旧语义上给出**真实反例**（legacy 必须失败）：

| 例 | 新语义 | 旧语义反例 |
| --- | --- | --- |
| `R6-P12a` | `parts=3 cellsPerPart=4 allPartsValid=True aggregateMatches=True` | `legacyAccepted=0 legacyRefused=3`（3/3 被完整性闸门拒绝） |
| `R6-P12b` | `cells=387 slices=7 shippedResident=387` | `legacyResident=3 legacySwept=384` |

现场 PASS 行（`build/four-player/r6-p12-t0601v/B/T06-01-1-observations.tsv`）：

```
expected=387 got=387 introNormalized=0 mismatch=none installs=3 cells=387
resident=387 residentEmpty=0 keep=387 chunks=9 parts=16 reports=1 ms=4.7 elapsed=0.2
oracleMgrs=#-71250 def=Water Goop active=True raw=1 inRoom=1;
           #-71348 def=Oil Goop  active=True raw=193 inRoom=193;
           #-71498 def=Poison Goop active=True raw=193 inRoom=193
```

`1 + 193 + 193 = 387`：oracle 通过对全房间 manager 的枚举读到 387 个原生 cell 并与 host 快照逐 cell 字段匹配。

## 4. 过程中修正的三个「测量错误」（都属于计划禁止的形态）

1. `CompareCellDetails` 在「一个都没匹配上」时 `break`，把「接收端一个 cell 都没有」当成了匹配
   （实测 `expected=387 got=0 mismatch=none installs=0 parts=0` 曾经 PASS）。已移除该逃逸；接收端
   必须真实持有期望 cell 或其确有衰减证据才能通过。
2. 产品用**自己的写次数/lens** 当成功判据（`cells=387` + 同 manager 回读）。现在「写入数」与
   「排空后驻留数」（`fin`）并列出现在同一行，且判据由**独立 oracle**（不调用产品代码）给出。
3. 诊断行缺少 manager 身份，导致「oracle 看不到」被误读成「manager 解析不同」。加了
   安装侧 `mgr=<instance id> active def` 与 oracle 侧 manager 清单后，现场数据**否证**了解析假设
   （两边同为 `#-71250`），把根因改判为扫描语义 —— 这正是「先测量再修」的价值。

## 5. 未做 / 记录

- Goop baseline 的 **per-peer** 化（仍是广播单一流，共享 `WorkClassBaseline` 份额）。
- 目录广播字节仍未纳入 4 MiB 窗口。
- §9.3 Goop/spatial dirty 唯一化、§9.4 步骤 6（spatial index 脏更新、反向索引、测量后 pooling）。
- 合成饱和下 dirty-mesh 延迟的硬上限（P09 已记录）。
- 本批未新增协议/恢复版本（23/3 不变），未触碰任何安全阈值，未安装依赖，未改防火墙。

## 6. 证据索引

- 现场 attempt（只追加）：`build/four-player/r6-p12-t0601{,q,r,s,t,u,v}/`，其中 `u` 为 `infra=INVALID` 保留件。
- 离线门禁：`build/next-round/r6-p12-gate-01…21/`（含 33 例全绿的 `gate-21`）。
- 证据正文：`build/next-round/r6-p12-baseline-assembly-20260914/r6-p12-evidence.txt`（§1-§16，含每轮计数与判定）。
- 候选归档：`build/next-round/r6-p12-baseline-assembly-20260914/src-current-<hash>/` 与
  `EtgMultiplayerMod-r6-<hash>.dll`、候选 profile `build/candidates/r6-p12-assembly-<hash>.json`。
