# 非主机卡顿 —— 真实联机日志归档（V-1）

> 本文把 `docs/nonhost-lag-consolidated-2026-09-19.md` 里**只有 C 级**的 fps / 4MiB / Goop 数字，
> 用**真实联机日志**升级为 **B 级**（原始日志存在、计数可复核），或明确记为**未证实**。
> **归档日期**：2026-09-19 ｜ **执行项**：`docs/execution-todo-2026-09-19.md` §V-1

---

## 1. 证据来源（原始文件，未修改）

目录：`<游戏根>/真实联机日志输出/`（**清单里"当前工作区未找到"的前提不成立** —— 该目录存在，共 61MB）

| 端 | 角色 | 主日志文件 | 大小/行数 | 时段（当日） |
|---|---|---|---|---|
| `队友主机1/` | **主机**（真实远端队友的机器） | `etgm_logs/etgm_logs/etgm_pid21744.log` | 23.6 MB | 16:23–17:13 |
| `队友非主机2/` | **远端非主机**（真实远端队友） | `etgm_logs/etgm_pid10360.log` | 10,798 行 | 16:41–17:15 |
| `本机非主机3/` | **本机非主机**（同一台机器上的另一个进程） | `etgm_logs/etgm_pid34804.log` | 16,736 行 | 16:23–17:08 |

- 三端均报 **`EtG Multiplayer 0.9.2`**（`grep -m1 "EtG Multiplayer [0-9.]*" LogOutput.log`）。
- 每端另有 `etgm_logs/etgm_pid*.log` 历史进程日志与 `udp-ready-<pid>.txt`（端口就绪标记）。

## 2. 方法（可复核的命令）

```bash
# 逐帧耗时与插件耗时（只取 BURST-PLUGIN 行，注意 PROFILE 行也含 plugin= 字段，不能混算）
grep "BURST-PLUGIN" <log> | sed -E 's/.*frame=([0-9.]+)ms plugin=([0-9.]+)ms.*/\1 \2/'
# 相位合计（BURST-PLUGIN 行尾 phases:）
grep "BURST-PLUGIN" <log> | sed 's/.*phases: //' | tr ' ' '\n' | awk -F= '/=/{gsub("ms","",$2); s[$1]+=$2} END {for(k in s) print k, s[k]}'
```

> **⚠️ 采样偏差（必须随读数一起引用）**：`BURST-PLUGIN` 只对**值得记录的帧**打点（尖峰帧），
> 因此**不能**由它推出绝对 fps；但三端受同一偏差影响，**端间比较**仍然有效。

## 3. 逐帧读数（B 级）

| 端 | n | frame p50 | p90 | p99 | max | plugin p50 | p90 | p99 | max |
|---|---|---|---|---|---|---|---|---|---|
| **远端非主机** | 745 | **22.1ms**（≈45fps） | **39.8ms**（≈25fps） | 47.5ms | 49.6ms | **16.1ms** | **28.0ms** | 89.8ms | 149.0ms |
| 本机非主机 | 1292 | 9.2ms（≈109fps） | 11.8ms | 40.0ms | 49.8ms | 12.7ms | 17.3ms | 58.9ms | 88.8ms |
| 主机 | 1778 | 10.9ms（≈92fps） | 12.4ms | 19.6ms | 42.7ms | 12.7ms | 13.7ms | 36.0ms | 153.3ms |

**结论**：卡顿**只出现在远端非主机**（p50 22.1ms / p90 39.8ms），而同机非主机（9.2ms）与主机（10.9ms）正常。
该端插件自身耗时占掉帧时间的大头（p50 16.1/22.1 ≈ **73%**，p90 28.0/39.8 ≈ **70%**）。

### 3.1 会话内时间趋势（远端非主机，按分钟）

| 分钟 | n | 平均帧 | 最大帧 |
|---|---|---|---|
| 16:42 | 26 | 17.3ms | 29.4ms |
| 16:43 | 56 | 23.9ms | 49.5ms |
| 16:44 | 59 | 26.6ms | 43.3ms |
| 16:47 | 59 | 19.6ms | 29.7ms |
| 16:49 | 55 | **35.3ms** | 48.4ms |
| 16:51 | 51 | 27.8ms | 49.4ms |
| 16:57 | 6 | **41.5ms** | 48.8ms |
| 16:58 | 52 | 32.0ms | 46.2ms |

⇒ **随会话推进而爬升**（17ms → 26–41ms）与"非主机帧耗随战斗爬升"一致；"清场/换层回落"未单独验证（需要清房/换层的时间戳对齐）。

### 3.2 相位合计（BURST-PLUGIN 行内 `phases:`）

| 端 | 主导相位 |
|---|---|
| 远端非主机 | **combat=9588ms**，net=1994ms，session=585ms，world=479ms，ghosts=415ms，tail=373ms |
| 主机 | session=10691ms，**combat=10058ms**，net=1864ms，tail=168ms，world=138ms |
| 本机非主机 | session=7233ms，combat=5533ms，net=2560ms，world=1807ms，tail=1150ms，ghosts=75ms |

⇒ 非主机的插件时间**以 `combat` 相位为主**（不是 `net`），与 `P1-1`（combat 相位拆分计量）要解决的问题同向。
`net` 在三端都占 2–2.6 秒区间（主机 1864ms / 本机非主机 2560ms / 远端非主机 1994ms），**相位合计本身不足以把非主机卡顿归因到接收路径**。

### 3.3 全量采样上限（所有日志文件）

| 文件 | BURST-PLUGIN 行数 | 最大帧 |
|---|---|---|
| `队友非主机2/etgm_logs/etgm_pid13460.log` | 645 | **49.9ms** |
| `队友非主机2/LogOutput.log` | 645 | 49.9ms |
| `队友非主机2/etgm_logs/etgm_pid10360.log` | 745 | 49.6ms |
| `队友非主机2/etgm_logs/etgm_pid15880.log` | 311 | 46.9ms |
| `队友非主机2/etgm_logs/etgm_pid18256.log` | 116 | 35.1ms |
| `本机非主机3/etgm_logs/etgm_pid34804.log` | 1292 | 49.8ms |
| `本机非主机3/etgm_logs/etgm_pid33552.log` | 229 | 49.9ms |
| `本机非主机3/LogOutput.log` | 229 | 49.9ms |
| `本机非主机3/etgm_logs/etgm_pid20860.log` | 175 | 18.4ms |
| `队友主机1/etgm_logs/etgm_logs/etgm_pid21744.log` | 1778 | 42.7ms |
| `队友主机1/LogOutput.log` | 1778 | 42.7ms |
| `队友主机1/etgm_logs/etgm_logs/etgm_pid12660.log` | 423 | 49.3ms |
| `队友主机1/etgm_logs/etgm_logs/etgm_pid12092.log` | 3 | 11.6ms |
| `队友主机1/etgm_logs/etgm_logs/etgm_pid3348.log` | 1 | 6.1ms |
| **合计** | **8370**（其中 `LogOutput.log` 与对应 `etgm_pid*.log` 是同一会话的两份拷贝，去重后约 4,257） | **49.9ms = 20.0 fps** |

## 4. 内核接收缓冲（4MiB 的正确读法）

| 端 | `kernelPendingBytesMax`（会话内最大值） |
|---|---|
| **远端非主机** | **4,194,304 = 恰为 4 MiB（接收缓冲上限）** |
| 本机非主机 | 1,703,519（≈1.7 MiB） |
| 主机 | 20,444（≈20 KiB） |

**读法**：这是**待读字节数的高水位**，**不是丢包计数**（与清单 ⚠️ 一致）。但远端非主机把它**顶到 4MiB 上限**，而主机只有 20KB —— 相差三个数量级 ⇒ 该端的内核接收队列**长期处于饱和**；UDP 无流控，队列满时后续数据报**在内核层被丢弃**，所以"读到 4MiB ⇒ 该端已发生内核丢弃"是成立的**推断**（丢弃量本身日志里没有）。

> 本批次日志**没有** `pumpHardStop` / `pumpLeftoverPeak` / `ReceiveBufferBytes` 字段（这三个名字来自后续构建的诊断口径），因此**无法**在本归档里给出"发送端序列 vs 应用层收到"的缺口。

## 5. Goop 修复循环（只在非主机上跑，且**放弃**）

| 端 | `Goop repair` 行数 | 最后一行 |
|---|---|---|
| 远端非主机 | 33 | `Goop repair gave up after 32 attempts: unresolved=512 cut=3856 expected=7813` |
| 本机非主机 | 7 | `Goop repair gave up after 32 attempts: unresolved=512 cut=0 expected=8404` |
| 主机 | **0** | — |

样本（本机非主机）：`Goop repair 1 (new-gap): cut=0 expected=5313 unresolved=512 gaps=5306`、
`Goop repair 2 (new-gap): cut=0 expected=5417 unresolved=512 gaps=5308`。

⇒ **修复循环真实存在**，`unresolved` 很快触及 **512** 并**重试 32 次后放弃**；该循环**从不发生在主机上**。
（`P0-1` 的止血工作正是针对这里。）

## 6. 金币 claim 风暴（整局影响）

| 端 | `Coin claim` 相关行 |
|---|---|
| **主机** | **8447** 行，其中 **8426 行是 `duplicate answered`**（**7074 Rejected** / 1352 Accepted） |
| 远端非主机 | 1054 |
| 本机非主机 | 653 |

样例（主机）：
```
Coin claim 1 duplicate answered: stored coin=6  outcome=Rejected requested coin=6  slot=2
Coin claim 2 duplicate answered: stored coin=7  outcome=Rejected requested coin=8  slot=2
Coin claim 3 duplicate answered: stored coin=8  outcome=Rejected requested coin=7  slot=2
```

**两个要点**：
1. 主机把**同一个 claim 反复作答 8426 次**，绝大多数是 `Rejected` ⇒ 客户端在**反复重发已被拒绝的 claim**（与 `P2-6`/`H5` 的答案记录生命周期同族），这是**实打实的带宽浪费**，且集中在**同一个饱和端（slot 2 = 远端非主机）**。
2. 样例里 **`stored coin` 与 `requested coin` 不一致**（存 7 请求 8、存 8 请求 7）正是 **claimId 命名空间冲突**的签名（`P0-3`）。

## 7. 对 C 级结论的逐条裁定

| C 级说法 | 裁定 | 依据 |
|---|---|---|
| 非主机帧耗随战斗爬升、清场/换层回落 | **部分支持（B 级）** | 远端非主机逐分钟均值 17→41ms 爬升；相位以 `combat` 为主。"回落"未单独验证 |
| Goop 循环**直接造成 fps 5–8** | **未证实** | Goop 修复循环真实存在且放弃（unresolved=512），但归档内**全部 8,370 条** BURST-PLUGIN 采样中**最差帧 49.9ms（= 20.0 fps）**，**没有任何 125–200ms（5–8fps）样本**（见 §3.3） |
| 4MiB 表示内核已丢包 | **升级为 B 级（读数已定位）** | 远端非主机 `kernelPendingBytesMax=4194304` 恰为缓冲上限，主机仅 20,444 ⇒ 该端内核队列饱和；**数字本身是待读字节高水位，不是 drop count** |
| coin claimId 风暴的整局影响 | **B 级取证** | 主机 8426 次重复作答（7074 拒绝）、样本显示 claimId 错配、风暴集中在本就饱和的 slot 2 |
| 非主机卡顿帧耗主因是接收路径 | **与相位读数部分不符** | 非主机的相位合计**以 `combat` 领先于 `net`**；`net` 在主机上也有 1864ms。需要 `P1-1` 的拆分计量才能进一步归因 |

## 8. 本归档**不能**回答的问题（诚实边界）

1. **绝对 fps**：`BURST-PLUGIN` 是尖峰采样，无全帧序列 ⇒ 只能做端间比较。
2. **内核丢弃量**：日志没有 drop 计数（也没有 `pumpHardStop`/`pumpLeftoverPeak`），只能由"顶到 4MiB"推断。
3. **清场/换层的回落**：需要房间清空/换层事件的时间戳与帧序列对齐（本日志无此对齐字段）。
4. **本次是否包含 `P0-1`/`P0-3` 的修复**：日志时段为 16:23–17:15，早于本次会话对 `P0-3`（claimId 命名空间）的落地 ⇒ 第 6 节的 claimId 错配**不代表当前构建仍存在**，它是修复前的基线证据。
