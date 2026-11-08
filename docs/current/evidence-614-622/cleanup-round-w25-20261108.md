# 本轮清理记录（2026-11-08，w25 之后）

## 清理范围

**已删**（本轮拥有、已结束、可再生的窗口运行副本）：

| 目录 | 大小 |
|---|---|
| `build/native-619-w19` | 286.8 MB |
| `build/native-619-w20` | 287.5 MB |
| `build/native-619-w21` | 287.8 MB |
| `build/native-619-w22` | 288.3 MB |
| `build/native-619-w23` | 281.1 MB |
| `build/native-619-w24` | 291.0 MB |
| 各窗 `*.trace.log` + `build/test-pastscene-*`（16 个） | 0.7 MB |

合计约 **1,723 MB**。

删除前已核实：七个窗口全部 `PASS real play`、无活跃 EtG/RealPlayProbe 进程、
不在任何其他会话的工作目录下、结论已落在 `docs/current/evidence-614-622/` 的
轻量文档里（那些文档在 git 中，不随本次删除失效）。

## 保留

- **`build/native-619-w25`**（202 MB）：本轮结论的直接来源，
  `w25-apply-nre-zero-20261108.md`、`w25-client-pixels-restored-20261108.md`、
  `w25-applymaterial-null-shader-20261108.md` 三份证据都引用它的截图与日志。
  **下一轮修 `ApplyMaterial` 时需要它的 `PAST-SHADER-MISSING` 读数做对照。**
- `build/native-619-w18`、`build/native-621-robot-w3`、`build/native-621-robot-w4`：
  不是本轮产生的，未动。
- `local/issue4-*`：**BLOCKED，见下。**

## BLOCKED：`local/` 未清理

`tools/prune_local.ps1 -InspectPlan` 返回：

```
schema=2  status=BLOCKED  error=EXECUTION_INPUT_SCOPE
applyEnabled=false  deletedCount=0  deletedLogicalBytes=0
result: local/prune-20261108-102026-360/result.json
```

按项目规则「`local/` 只调用 `tools/prune_local.ps1`，不自造删除脚本或直调其 C# 适配器；
只读盘点/旧 schema 不可执行」，**记 BLOCKED，不换方式绕过**。

当前 `local/` 共 60 MB，其中 `issue4-*` 约 12 个候选目录每个 5.4 MB。
它们都是本轮及此前会话编译产生的候选 DLL + result.json，属可再生内容，
但清理入口此刻拒绝执行，保持原样。

**下一轮若 `prune_local.ps1` 支持当前 schema，应优先清掉除最新候选
（`issue4-20261108-100102102-991faa6a`，w25 用的那个）以外的旧候选。**

## 未触

正式插件（`BepInEx/plugins/EtgMultiplayerMod.dll`）、游戏资源、存档、配置、
`.codegraph`、`local/` 之外任何他人目录。

## 删除后未运行的检查

本次删除的是**已结束窗口的运行副本**，不涉及任何检查的重放；
三轮 `test_past_scene_visual.ps1`（PASS 15/18/22/24）与 `build_review_candidate.ps1`
的产物（`local/issue4-20261108-100102102-991faa6a`）均保留。


---

## 追加清理（w28 之后）

**已删**：`build/native-619-w25`（234.8 MB）、`build/native-619-w26`（143.8 MB）、
6 个临时测试构建目录（0.3 MB）。合计约 **379 MB**。

两窗的结论已归档在 `w25-*`/`w26-*` 证据文档里，是中间态（w25 仅 IsAlive 修复、
w26 诊断位置放错），保留运行副本没有继续价值。

**保留**：

- `build/native-619-w28`（最新、三处 NRE 全绿，`PASS real play`）—— 当前基线。
- `build/native-619-w27`（`PAST-SHADER-MISSING` 三个 shader 名的首次来源）——
  下一轮若要做 shader 回退，需要它的读数做对照。
- `build/native-619-w18`、`build/native-621-robot-w3/w4` —— 不是本轮产生的，未动。

**`local/` 仍未清理**：`prune_local.ps1` 依旧返回
`schema=2 / BLOCKED / EXECUTION_INPUT_SCOPE`，按规则记 BLOCKED，不绕过。
本轮的候选目录（`issue4-20261108-103631060-79a5f1c2`、`-105016822-92aed515`）
保留，后者是 w28 实际跑的那个。
