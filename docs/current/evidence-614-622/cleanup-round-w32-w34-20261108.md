# 本轮清理记录（2026-11-08 下午，w32–w34）

## 已清理

`build/` 下已结束窗口的运行副本（本 worktree 内、逐个核对绝对路径、
无重解析点、无活跃进程）：

| 目录 | 大小 |
|---|---|
| `build/native-619-w18` + trace | 288.3 MB |
| `build/native-619-w27` + trace | 171.2 MB |
| `build/native-619-w28` + trace | 176.2 MB |
| `build/native-619-w29` + trace | 172.2 MB |
| `build/native-619-w30` + trace | 75.3 MB |
| `build/native-619-w31` + trace | 173.5 MB |
| **合计** | **1056.7 MB** |

删除前确认：路径在本 worktree 的 `build/` 之下、`ReparsePoint=false`、
对应进程已退出。删除用原生 `Remove-Item`，只作用于上述六个目录及其 trace log。

## 保留

| 目录 | 理由 |
|---|---|
| `build/native-619-w32`（199 MB） | 本轮「激光已建可见」的决定性读数来源 |
| `build/native-619-w33`（203 MB） | 本轮「几何不是空的」的决定性读数来源 |
| `build/native-619-w35`（199 MB） | **窗口状态 `FAIL(INCOMPLETE B)`**，客机 995 s 提前退出；保留待查 |
| `build/native-619-w36`（运行中） | 本活跃窗口 |
| `build/run-619-with-game-dir.ps1` | 现役启动入口（wrapper 缺 `-GameDirectory` 的绕过） |

**后续移除**：`build/native-619-w34`（199.9 MB）——其结论已全部落盘
（`w34-beam-missing-confirmed`、`w34-salvage-attribution-refuted`、
`w34-missing-shaders-are-credits-tunnel`），删除时已核对路径与无活跃进程。

## BLOCKED：`local/`

`tools/prune_local.ps1 -InspectPlan local` 返回：

```json
{ "schema": 2, "status": "BLOCKED", "applyEnabled": false,
  "error": "EXECUTION_INPUT_SCOPE", "deletedCount": 0 }
```

与上一轮相同。按规则**记 BLOCKED，不自建删除脚本、不直调 C# 适配器**。

`local/` 现存 25 个 `issue4-*` 候选目录（每个约 5.4 MB，合计约 135 MB），
其中 `local/issue4-20261108-125447691-6699e1de` 是 w34 正在使用的候选，
其余为已结束窗口的构建产物。**本轮不删。**

## 未清理项及用途

- `build/unit-past-visual`：`test_past_scene_visual.ps1` 的输出目录，
  可随时重跑重建，体积小，保留以便复核 PASS 26。
- `local/prune-20261108-*`：prune 脚本自己的回执目录，不属本轮删除范围。

## 没有做的事

- 没有触碰正式插件、游戏资源、存档配置或 `.codegraph`。
- 没有停止任何非本轮拥有的进程：`etgm-695-stutter` 工作区的两个
  `EtG.exe`（PID 6016 / 9680）在 w33 结束后出现，等其自然退出后才启动 w34。
- 没有统计「回收字节」以外的指标，也没有把删除当作功能验收。
