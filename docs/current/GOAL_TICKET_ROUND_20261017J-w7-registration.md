# 收口进度 J 轮（2026-10-17 23:30 – 10-18）：W7 漏登记 + #62 复核发现真竞争

## 先说两条我自己的更正

**更正一：那 14 个 `failed` 不是 agent 失败。** 我上一轮从 journal 读到 `failed 14`，
差点记成「14 个 agent 出错」。查 transcript 结尾是 `[Request interrupted by user]` ——
**21:39 的一次 Ctrl+C**。真数是 `started 45 / result 8 / 中断 14`。

**更正二：我用 `ps_<tag>.txt` 证明「驱动没进编译」的方法本身是错的。**
那个文件里**只有编译器 warning，没有任何文件名**，grep 它当然 0 命中，**与被测对象无关**。
改判据后（`_hpcheck/check-source-list.ps1` 复刻 build2.ps1 自己的正则抽取）：
对照组 fix62b 的驱动 `in-source-list=1`，说明方法可用。

## 平台故障（这轮反复踩）

两个 workflow 都死在同一个 API 错误上，不是 agent 的问题：

```
API Error: 400 The `reasoning_text` in the thinking mode must be passed back to the API.
```

- 派 8 路登记：`agents_error=8`，`tool_uses=390`，`duration 746 s` → **全部阵亡，返回 []**
- W7 原 23 路：`agents_done=12 / agents_error=11`

**教训**：这两个 workflow 在死之前**已经改了文件**（390 次工具调用）。
所以「workflow 失败」≠「工作区没变」。必须回工作区机械核对，不能按「全失败」重做。

## W7 登记的**真实**现状（复扫，不是 workflow 自述）

| worktree | 票 | 源清单 | 实例白名单 | 竞技场 | 共享钩子 | json | wrapper |
|---|---:|---:|---:|---:|---:|---:|---:|
| w06 | #58 | 0→**1** | 0→**3** | 0→**1** | 0→**3** | ✓ | ✓ |
| w09 | #68 | 2 | 3 | 1 | 0→**3** | ✓ | ✓ |
| w11 | #70 | 2 | 3 | 1 | 0→**3** | ✓ | ✓ |
| w13 | #72 | 0→**1** | 0→**3** | 0→**1** | 0→**3** | ✓ | ✓ |
| w16 | #77 | 2 | 3 | 1 | 0→**3** | ✓ | ✓ |
| w17 | #78 | 0→**1** | 0→**3** | 0→**1** | 0→**3** | ✓ | **缺** |
| w19 | #80 | 2 | 3 | 1 | 0→**3** | ✓ | ✓ |
| w21 | #82 | 2 | 1→**3** | 0→**1** | 0→**3** | ✓ | ✓ |

**第 5 处登记（共享 `tests/RealPlayProbe.cs` 三行钩子）是这轮最大的发现。**
驱动虽声明 `partial class RealPlayProbe`，**但不会被自动调用**。缺这三行：
编译过、白名单过、竞技场过，跑起来**一条判定都不产生**（checks 协程从没被 `yield`）。
方法名逐个核出、不是猜的，见 `docs/current/w7-30/hook-table.md`。

**另发现 `w13` 的真实实例 id 是 `circleburst-challenge-links` 而非我先前扫的
`circleburst-challenge`** —— 先前那一列数字是在量一个不存在的 id。
以**驱动自己声明的** `InstanceId = "..."` 常量为准。

## 本轮实际动作

1. 8 个 worktree 补齐**第 5 处**（共享钩子三行），幂等插入。
2. w06/w13/w17 补齐源清单+白名单+竞技场；w21 补白名单 2 处与竞技场。
3. 编译 **8/8 `exit=0 sources=65 errors=0`**，且 `check-source-list.ps1` 逐个确认
   `in-source-list=1`（64 抽取 + guard = 65，即驱动真的进了编译）。
4. 逐 worktree **按文件名** stage 并提交（不用 `git add -A`，见 `subagent-worktree-collisions`）：
   `3c28c08`(#58) `1c75cb6`(#68) `9c959df`(#70) `b72ac44`(#72) `847d43a`(#77)
   `6103e3d`(#80) `9550f42`(#82)；w17(#78) 未提交（缺 wrapper）。
5. 8 条分支已 push 到 Gitea。

## #62：静态复核抓到一个**真的数据竞争**（我先前判「payload 不含 Unity 对象」时漏了）

`verify-fix62b` 给出了反例，我**逐行核过、成立**：

- `:2364` payload 里 `"remoteProjectiles" → cheeseRemoteRows` **是按引用存的**，
  而且行内的 `positions` 列表也是同一个对象。
- `cheeseRunning=true` 在 `:1536`，写线程 `:1572` 启动，`:1579` 的
  `WaitForCheeseEvidence()` **逐帧 yield** 等它，`cheeseRunning=false` 要到 `finally` 的 `:1589`。
- 期间 `ObserveCheeseFrame` 仍被 `RealPlayProbe.cs:223` 每帧调用，
  `:1032` 只挡 `cheeseRunning`、**没有相位挡**，于是 B 侧 `ObserveCheeseReplicas`
  (`:1096` / `:1107` / `:1127-1149`) 继续**写**这些行字典和 positions 列表 ——
  与工作线程 `TrySerialize`(`:2460`) **读同一张图**。

**这解释了为什么它一直是"偶发"**：只有 B 侧 `remoteProjectiles` 里在序列化期间仍有 replica 时才触发。

**修复**（`af126de`，9 行）：在 `ValidateCheese()` 之后、`WriteCheeseEvidence()` 之前
**把 `cheeseRunning` 置 false**，即**先关测量窗口再开写线程**。
逐条核对过为什么这足够：
- `OnCheeseSpawned`(`:539`)、`RecordCheeseTermination`(`:514`)、`ObserveCheeseFrame`(`:1032`)
  **全部**以 `cheeseRunning` 为门，置 false 后无一能再改 payload。
- `CheeseUnobserved` 的**全部**调用点都在 `ValidateCheese` 内，已跑完，不受影响。
- `WriteCheeseEvidence` 自身**不读 `cheeseRunning`**（已实测确认），所以不受影响。
- 不改变任何判定读到的样本（窗口在 ValidateCheese 那刻就已定性）。

编译 `fix62b exit=0 sources=60 errors=0`；驱动 sha256 `F9AD8B8C…`；HEAD `af126de`。
**已派独立 checker 原生复测**（`Performance -Groups 3`），结果未回。

## 抬头

- 并发：本轮串行 + 1 个 checker，远低于上限 10。
- workflow 通道**当前不可靠**（同一 API 错误连挂两次），这轮改为**我直接做编辑**。

## 下一步

1. 等 #62 原生复测；过了就在票上更正并重开/#62 已知会 closed，需如实记录这次补修。
2. w17(#78) 补 wrapper 后提交。
3. 8 票按票号升序**一次一票**原生跑测。
4. 14 张无驱动票（#49/#51/#52/#55/#57/#58… 见扫描）属欠实现，不是收口。
