# 收口进度 G 轮（2026-10-17 22:00– ）：并发受限中的在途工作

## 用户新指令（已记入记忆）

1. **并发上限 = 10**（原 20）。「目前已经在跑的就不管了，后面在没有少下来之前，就不要加了。」
   → 在跑数量降到 10 以下之前，**不开任何新 agent**。
2. **夹具/runner 由我自己决定**，不必再问用户。已记入 [[fixture-runner-autonomy]]。
   这条推翻了我此前把 #62 挂在「卡住了·需用户三选一」的处理——那本来就是我能定的。

## #62 的处置已定：走方案 A（改夹具），不是 C

诊断过的两个方案里，**C 是错的**：

- `run_real_play_probe.ps1:261` 的 `!$p.Responding` 判定确实没有窗口保护，但**把判定限制在测量窗口内并不会修好 #62**——那 18 秒的帧**就是**夹具自己的写盘，发生在 `ValidateCheese()` 之后、`Barrier("rat-cheese-evidence")` 之前。把检测范围缩掉只会**掩盖**一次真实的 18 秒停顿，而不是解决它。
- **A 才对**：把序列化+写盘移出主线程。已核实可行——整个 payload 是 `Dictionary<string,object>` 与基元（world id / tick / float），由**已采样完的字段**拼成，**不含活的 Unity 对象**，故 `fsSerializer.TrySerialize`、`fsJsonPrinter.PrettyJson`、`File.WriteAllText` 都不碰 Unity API。本驱动 `:1148` 的 `CaptureCheeseInFire` 已是「异步落盘 + 有界等待」的现成范式，照抄即可。
- **就绪门约束**：`Barrier("rat-cheese-evidence")` 是双端汇合点，必须等文件**可观察地写完**，不能只等「已发出」。

→ 待并发降下来后派 `briefs/fix62.txt` 给 worktree `etgm-w1-61-63-fix62`（分支 `w1-fix62`，基线 `fc83e94`，**已建好**）。

## 在途工作（不动，等它们自己跑完）

| 项 | 状态 | 观察点 |
|---|---|---|
| W7 编辑器 workflow | 重跑中，active 14–16 | `wf_ccfaddef-237/journal.jsonl`（已 16 个 done 事件） |
| #61 修复 | 编辑中，worktree 有 37 insertions 未提交 | `etgm-w1-61-63-fix61`（分支 `w1-fix61`） |
| #63 修复 | **已完成** `afa26cc` | 已验证：3×240 桶 → 9×80 桶、walls 36/36、编译 exit=0 sources=60 errors=0 |

## 已清理

停掉三个死掉的后台 shell：`b213c4rzl`、`bz79uqpr8`（旧 watcher，输出 0 字节）与 `b3gne79ke`——后者是个 `find /` 全盘扫描，已空转一小时，属残留。

## 下一步（并发降到 ≤10 后）

1. 派 #62 写盘修复（`briefs/fix62.txt`）。
2. #63 修复已就绪，**只欠一次原生复测**（`-Measurement Performance -Groups 3`）。
3. #61 修复同理，**只欠原生复测**。
4. 实机一次只跑一张，三张修复的原生复测排队。

## 下一批候选（按票号升序，跳过 #17 与伞票）

- **#52**（c=0，待验收+证据与范围）：Blue 5+4 —— 属于 W7 批次，正由 workflow 处理。
- **#57 / #58 / #59 / #60**：同属 W7 批次（Gatling Gull BigShot1 / SkyRocket、MineSeeking1、TankTreader AreaDenial1）。
- **#64 / #65 / #66 / #67**：DraGun 家族，多数属 W7 批次。
- **#38 / #39**（c=4/c=5，卡住了+部分覆盖）：已贴「卡住了」，且分别在 `wf-ae58e834`/`wf-4a67f9b1` 有在途静态核验，暂不进。
- **#30 / #33 / #34**（c=11/37/7）：弹幕实例，已有部分覆盖贴纸；#33 有 `tests/RealPlayBashelliskPressure.cs` 与几何脚本在工作区（git status 里带 M/?? ）。
