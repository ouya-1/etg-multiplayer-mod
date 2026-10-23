# tests/alloc291 — #291 旧 Mono 分配事件采集件（R1）

**轨道**：lane 291-b1｜**基线**：`046c7cc`（已由 sisyphus 按合并协议推入 origin/main）｜**schema**：`etgm-alloc291/1`

## 文件

| 文件 | 作用 |
|---|---|
| `agent/alloc291.js` | Frida 17 agent（工厂 `createAllocAgent(host,cfg)`；rpc：start/stop/status/flush/aggregate/markWindow/posctl/probeInstall/forceGc/gcUsedSize） |
| `tools/frida-alloc-291.py` | driver：`--selftest`（13 门）、`--dry-run`、`--attach-check`、`--verify-window-identity`、`--attach`（离线阶段不执行） |
| `tools/analyze_alloc_291.py` | analyzer：`--events/--out`、`--selftest`；窗内聚合 + 全量/抽样分列 |
| `mock-frida.mjs` | 离线替身：46 断言（S1–S11），不 attach |
| `fixtures/` | 合成事件（带 window marker + 窗内 agg 快照）与手算期望 |
| `README.md` | 本文件 |

## R1 关键口径

1. **容量**：profiler 回调内做全量计数/字节/按 class 指针聚合；明细事件只按 `1/sampleEvery`（默认 1024）抽样入 ring（容量 50000）。ring 满只丢样本。
2. **drops 唯一定义**：`sampleDropped`（`pushSample()` ring 满分支计数）；`dropRate = sampleDropped / (sampleDropped + sampleEvents)`；不含全量计数。
3. **窗**：driver `posctl → pre-roll(10s) → markWindow('window-start') → window(60s) → markWindow('window-end') → stop`；analyzer 只按 marker 的 ts 区间聚合，posctl 自证在窗前、结构性剔除。
4. **分轨账本**：`profilerBytes` 与 `entryBytes` 分开；两轨事件互斥，混轨 ⇒ `INVALID(mixed-track)`。
5. **停止**：`stop()` 循环排空 ring，残留计入 `residualDropped` 并上报。
6. **判词**：只使用 OBSERVED/UNCOVERED(原因)/BLOCKED(原因)/INVALID(分类)/ENV/FIXTURE_ERROR；`productPass=false`；mock 结果不充当采集证据。

## 离线命令

```
node mock-frida.mjs agent/alloc291.js        # 68/68（S13 类型、S14 entries、S15 节点读回、S16 entries 免读回）
py -3.13 tools/analyze_alloc_291.py --selftest   # 11/11
py -3.13 tools/frida-alloc-291.py --selftest     # 19/19（G13 冒烟/G14 late/G15 events/G16 entries/G17 node readback/G18 entries 免读回）
```

## 已知未覆盖

- 真机 `mono_profiler_install_allocation` 回调是否真触发：只能 native 窗证（P1），mock 不算证据。
- Unity 2017.4 内嵌 Mono 2.x profiler ABI 的 `MonoProfiler*` 首参是否可传 NULL：ABI 风险条目见 PLAN/PREREG §2.1。
- 帧级区间（frame ledger）本轮未接：窗界用 wall clock marker，PREREG 如实标注。
