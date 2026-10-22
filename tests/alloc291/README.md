# tests/alloc291 — 旧 Mono 托管分配事件采集件（票 #291 / lane 291-b1）

只被 #291 使用，**不参与**既有 C# 测试编译（无 .cs 文件）；新增子目录，未改既有 tests 文件。

## 文件

| 文件 | 作用 |
|---|---|
| `agent/alloc291.js` | Frida agent：profiler 分配回调（mono_profiler_install_allocation + set_events(0x80)）为主轨，导出分配入口 hook 为兜底轨；每线程最外层计数；ring 有界缓冲 + 丢弃计数；posctl 受控自证；probeInstall 判词 |
| `tools/frida-alloc-291.py` | driver：`--selftest`（离线门）/ `--dry-run`（不 attach）/ `--attach-check`（只验 frida API）/ `--attach`（需 PREREG 冻结 + `--confirm-prereg` + sha + pid） |
| `tools/analyze_alloc_291.py` | 分析器：bytes/s、objects/s、按类/入口聚合、top 栈、未解析份额、dropRate；`--selftest` 用手算期望比对 |
| `mock-frida.mjs` | 离线 mock（Frida 17 风格 API 替身）：加载/start/hook 注册/记账/ring/类名/栈/posctl/降级/阻断 32 项断言 |
| `fixtures/synthetic-events.jsonl` | 合成事件流（含 1 行 malformed 负控） |
| `fixtures/expected-analysis.json` | 手算期望值 |

## 运行（离线；**不 attach 真进程、不启动游戏**）

```bash
node tests/alloc291/mock-frida.mjs tests/alloc291/agent/alloc291.js
py -3.13 tests/alloc291/tools/analyze_alloc_291.py --selftest
py -3.13 tests/alloc291/tools/frida-alloc-291.py --selftest     # 写 build/lane-291-b1/offline-gate-<ts>/
py -3.13 tests/alloc291/tools/frida-alloc-291.py --dry-run
py -3.13 tests/alloc291/tools/frida-alloc-291.py --attach-check
```

## 真机（排队；由 sisyphus 排期 + 单一执行者）

```bash
py -3.13 tests/alloc291/tools/frida-alloc-291.py --attach --pid <PID> --duration 90 \
  --posctl-count 200 --posctl-size 1024 --confirm-prereg --prereg-sha256 <PREREG sha256> \
  --out build/lane-291-b1/native/<runId>
```

- 前置：`build/lane-291-b1/PREREG-291-b1.md` 冻结（含窗口前 mono.dll 身份/导出集再实测项）；driver 不启动游戏、自带 pid 必需、缺 `--confirm-prereg` 直接拒绝。
- 执行根不是本 worktree 时：从 `tests/alloc291/` 复制到执行根，**两处 SHA 都要记录**。
- 产物（`events.jsonl` / `receipt.json` / `analysis.json` / CSV）写 `build/lane-291-b1/`（`build/` 不入 Git）。
- 判定词只用 OBSERVED / UNCOVERED / BLOCKED / INVALID / ENV；`productPass=false`，诊断数据不得当产品验收。
