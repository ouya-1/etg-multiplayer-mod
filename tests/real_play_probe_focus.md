# 实机跑测：焦点与卡住的观测（#241）

本文件说明 `tests/RealPlayProbe.cs` 里新增的两类日志行与截图点的有界等待，以及它们**不能**证明什么。
脚本侧没有任何改动：跑测脚本从不最小化、不抢焦点、不激活窗口，只读校验窗口位置，
所以「是不是失焦/被遮挡导致卡住」只能由游戏内部的日志回答。

## 1. `FOCUS` —— 每秒一行

- 位置：`tests/RealPlayProbe.cs` 的 `LateUpdate` 心跳块（`nextHeartbeat = Time.realtimeSinceStartup + 1f`，约每秒一次），
  排在 `frame-heartbeat.txt`、`ProbePlatformIsolation.Record` 之后，与 `FOCUS-STALL` 共用同一套节拍。
- 格式：

```
FOCUS runInBackground=<true|false> focused=<true|false> screen=<w>x<h> frame=<n> lastDeltaMs=<ms>
```

| 字段 | 含义 | 来源 |
| --- | --- | --- |
| `runInBackground` | 本进程是否允许后台运行 | `Application.runInBackground`（`tests/RealPlayProbe.cs` 的 `Awake` 里设为 `true`） |
| `focused` | 引擎自己认为本窗口是否处于激活状态 | `Application.isFocused`，原样上报，探针不激活窗口 |
| `screen` | 当前渲染分辨率 | `Screen.width`/`Screen.height` |
| `frame` | 帧号 | `Time.frameCount` |
| `lastDeltaMs` | 上一帧到本帧的间隔 | `LateUpdate` 里与 `frame-times.tsv` 同一对 `Stopwatch` 时间戳，单位毫秒，一位小数 |

## 2. `FOCUS-STALL` —— 每段卡顿一行

- 触发：`LateUpdate` 每帧比较 `Time.realtimeSinceStartup - lastFrameUtc`，大于 **3 秒**即打一行；
  同一段卡顿只打一次（flag 由下一帧「间隔回到阈值内」清掉，连续慢帧合并成一段）。
- 格式：

```
FOCUS-STALL stalledMs=<ms> focused=<true|false> runInBackground=<true|false> frame=<n>
```

### 语义限制（必须一起读，单看这一行会误读）

真卡在「等一帧被呈现」时，**Unity 主线程根本不跑**，探针的 `LateUpdate` 也不跑。
所以这一行**只能在恢复后的第一帧打出来**。它给的是两件事：

1. 这一段卡了多久（从最后一个真正跑过的帧算起）；
2. 恢复运行那一刻 `Application.isFocused` / `Application.runInBackground` 的读数。

它**不是冻结期间的实时证据**：它不能证明冻结期间窗口失焦或被遮挡，也不能证明「用户点了一下画面」
与恢复之间有因果关系。要证明那种因果，需要采样发生在冻结期间——本探针结构上做不到。
能说的是：`FOCUS-STALL` 的 `focused=` 只代表**恢复时**的状态；冻结中是否失焦属于未知。

## 3. 截图点的有界等待（替掉 `WaitForEndOfFrame`）

`WaitForPhotoFrame(string label)`（`tests/RealPlayProbe.cs`，紧接 `Barrier`）

- 为什么换：`yield return new WaitForEndOfFrame()` 的满足条件是「当前帧被呈现」，**没有上界**；
  #241 的现象就是整轮跑测卡在半途。有界等待保证最坏情况会失败退出，而不是无限挂住整层流程。
- 界为什么是 2 秒：`Awake` 里 `Application.targetFrameRate = 30`，正常帧间隔约 10-33 ms，
  2 秒约等于 60 帧没来；只要帧还在推进就碰不到这个界（哪怕单帧很慢，只要帧号推进就算呈现过），
  所以它只会在「帧号 2 秒不动」时失败。
- 超时处理：先打 `FOCUS-STALL ...`，再 `Check(false, "photo frame never presented <label> ...")`，**如实失败**；
  不静默跳过、不无限等待。
- 截图行为不变：每个调用点仍然照原样调用 `CaptureProbeScreenshot`（或 `ScreenCapture.CaptureScreenshot`），
  只是把无界等待换成有界等待。

调用点：

| 文件 | 位置 | 截图 |
| --- | --- | --- |
| `tests/RealPlayCombat.cs` | 每间房清房 → 截图 → 屏障 这条链 | `combat-f<floor>-room<step>.png` |
| `tests/RealPlayProbe.cs` | 楼层校验之后 | `floor<n>.png` |
| `tests/RealPlayProbe.cs` | `ObserveTable` | `table-<stage>.png` |
| `tests/RealPlayProbe.cs` | `TablePush` 找桌子之后 | `table-unflipped.png` |
| `tests/RealPlayFullRun.cs` | 基座未领取 / 已领取 | `pedestal-f<floor>-net<id>-before.png` / `-after.png` |
| `tests/RealPlayFullRun.cs` | 宝箱结算 | `fullrun-chest-settlement.png` |
| `tests/RealPlayPickupHotfix.cs` | 按键冲突提示 | `hotfix-conflict-bottom.png` |
| `tests/RealPlayRound2.cs` | 每层 | `round2-floor<n>.png` |

## 4. 这份观测不能覆盖的东西

- 冻结期间的实时焦点状态：见 §2，探针在冻结中不运行。
- 「点一下画面」这个动作本身：脚本不碰窗口，日志里没有任何用户输入证据。
- 帧**呈现**与帧**计数推进**的区别：`Time.frameCount` 推进不等于这一帧真的显示到了屏幕上；
  有界等待只保证主循环在转，不保证画面已呈现（GPU 侧的呈现时刻本探针测不到）。
- 截图内容会相对旧的 `WaitForEndOfFrame` 点晚一帧采样（旧写法在当帧末采样，新写法在下一帧推进后采样）；
  截的仍是同一个阶段，但帧号差一，逐像素对比旧图要注意这一点。
