# 房间灯光的采样与显示分配

## 2026-11-27：主机采样编码（#1860）

原版 `RoomHandler.HandleBecomeTerrifyingDarkRoom` 既有按拍渐变，也有鼠王机甲入场的零时长调用。主机在观察步骤完成后采八个 `float`，不是每 0.1 秒重发时重新采样。旧编码器逐个 `BitConverter.GetBytes`；现在从已有的 `float[8]` 一次复制 32 字节到 52 字节包的偏移 20。包头、值域、输入与发出快照独立、入站克隆及序号保持不变。包与包头仍分配。

独立 x64 .NET 10.0.11 对同一组有效输入预热后测 5 轮，每轮保留 8,192 个编码器实际返回的包。修前每轮 3,801,088 B，修后 1,703,936 B，即每次 464→208 B；每轮均核实际序号与 65,536 个字段值。漏写第四个颜色分量的负控准确报 `sampled light field 7`。C# 5 全类托管夹具：wire 100、集成 32、运输 26、迭代器 18，视觉累计 990（含原控制 30）通过；真实游戏程序集引用全编 642 源、0 错 48 警，编译 scratch 已清。没有运行 Unity、Steam 或旧哈希包装，不推断旧 Mono 分配值、GC 停顿或像素结果；未用 WINDOW。

核对原生正向完成保留黑暗，反向完成带回本房恢复值，中断不会伪造终帧。收到终帧不等于会夺回显示：已过 2 秒租约并放权时，既有显示逻辑不再写入；仍持权时才应用终值。未以此改写补发/显示契约、#892/#1514 或 #377 的既有验收。

## 2026-11-13：客机显示数组复用

2026-11-13，refs #892。当前从accepted `85b885c7`（#887已PR900合关及cleanup）正常融合正式PR896 `1fabe7e0`（原sourcef71f4496/base2290e8bd），保原祖先、HeartStorage、#486及全部主线wire255/compat267/0.267.0；当前已完成七项停写候选五入口实际检查及有限源码/原文分核，正常祖先整合为 `76a58ffa`；当前Visual原32后报告980、actualGit85修前原32后MISSING_REUSE/run42、Wire92/Integration15/full464与badge42/5/267通过，应用后full/badge另过，已PR901合main `b8e6e8ad`并关892/原896，正文state回读；原result不改历史。PARTIAL2/3（本轮+0）：原前两项局部接受保留，第三完整独立输入绑定仍缺证；下列980（含原32）、old32后MISSING_REUSE42、Wire92/Integration15/full464仅原2290历史，不冒当前重跑。

原交付基线 `2290e8bd`，隔离候选 `.claude/worktrees/agent-ac38891bf92b23337`，交付分支 `fix/weaknet-light892`；实机与性能收益未验。

## 限定优化

有效灯光 stream、已取得当前房间所有权、无原生本地所有者或外部写入时，原 `TickRoomLightingVisual` 每次合格调用创建 `current/applied` 两个 float[8]。独立静态核确认此 active 路径；“terminal 后长期也有两数组”被反驳，后续 terminal 未持有 owner 时在数组创建前返回。

本次只改 Visual：每个 owner 周期分配 current/saved/applied 三个独立数组；ReadLighting 填入已有数组，先比较 current 和旧 applied 检测外部写入，再用新帧覆盖 applied。saved 保原独立恢复快照，Forget/Clear 释放三引用。首次取得 owner 多一份 current scratch；不是完全零分配，也不改变有效 stream 的52字节 clone。

原租约、host10Hz新序号刷新、双向 clone、房间/地牢/Pixelator/玩家切换、本地原生灯光所有者、外部写入 suppression、逐字段只恢复仍属于本端的值、terminal 原生恢复值保持。无新 guard、try/catch、缓存池或版本修改。旧 #77 的镜头/UI 缺口不由本优化替代；未测 GC/FPS、弱网吞吐或像素收益。

## 原2290实际检查（历史）

三个文件具名暂存并停止写入后，main 非编辑者固定指定 PowerShell7/-NoProfile 执行；现役 wf-checker 强制新增哈希回执仍 BLOCKED，不冒该代理执行。静态核不代命令。

| 项目 | 结果 | 口径 |
|---|---|---|
| 当前 Visual | compile/run0/0；原32行为控制先通过，新累计980检查通过 | 980含原32，不是980纯复用结构断言 |
| actualGit2290 原版，同新完整夹具 | compile0/run42；原32通过后准确 MISSING_REUSE | 仅达到指定目标，没有执行全部新980 |
| 完整 Wire C# suite | compile/run0/0，92检查 | 原 ingress/egress clone、序号、lease、合法值完整行为控制 |
| 完整 Integration C# suite | compile/run0/0，15检查 | 实际协程观测/发送/接收/Visual，Harmony桩不真正patch |
| 完整产品 | compiler0，464源/63资源/18引用，0错误100警告 | 警告数为 builder 摘要，未逐条审计 |

四外层命令各120000ms，child各30000ms（完整产品编译90秒），均无超时/exit0。测试输入未变，三文件同2290基线 `git diff --cached --binary | git apply --3way` 后核交付内容与受检内容一致。Git绑定是main来源，不冒独立核验执行或最新组合重跑。

```powershell
# P：指定PowerShell7；C：上述实际候选worktree。三个mode各用独占输出。
& $P -NoProfile -NonInteractive -File "$C\tests\test_room_lighting_visual.ps1" -SourceRoot $C -OutputDirectory "$env:TEMP\etgm-light892-normal-r1" -OriginalRef 2290e8bddcfea29879f15c6f639bd124348b9bb0 -Mode normal
# 同入口 -Mode wire / integration；输出分别etgm-light892-wire-r1 / etgm-light892-integration-r1。
& $P -NoProfile -NonInteractive -File "$Main\tools\build_review_candidate.ps1" -SourceDirectory "$C\src" -OutputDirectory "$env:TEMP\etgm-light892-build-r1" -CompileTimeoutSeconds 90
```

原 Visual C# 行为断言未删除；新目标读 actual 字段引用、实际灯光八字段、外部逐字段及布尔接管、重新取得 owner、期限、terminal、原生所有者和对象替换。核心全类直接编译，不切片；Unity/Harmony/时钟/运输边界为原 C# 桩。

维护现 Visual 入口移除 Get-FileHash/inputs.csv，新增完整局部模式与明确输出。旧 Wire/Integration/Transport 哈希包装及 mutation 套件没有执行，不能记这些入口通过。不运行原生、部署、发行或 WINDOW。

## 独立核验与限制

产品当前owner周期源码4调用/4源限定确认，另3Read核实际diff确认普通active少两数组及首次多一scratch；适配新核8Read/6源确认原32控制未删、目标非恒真、完整源编译路径和指定旧负控。raw合同与另行92/15/full原文均限定核完。首次缺实际patch交接而0源码unverifiable及当时计数未读事实保留，不追溯改写。第三历史完整输入/执行/delivery绑定仍缺独立核，现场清理为main来源，旧wrapper/mutation/native未验；不把静态当命令通过。精确运行模型ID无法认证，编辑清理窄跟进超预算1次如实保留。

## 当前85组合与应用后检查

当前W七paths STOP，fixed五plans实际full464/63/18/0diag100warn、Visual原32后报告980、actualGit85修前compile0/run42在原32后指定MISSING_REUSE、Wire92/Integration15及badge42/5/267均outer0。980包含原32由已读fixture计数器限定核确认，raw单独不能认定累计；负端未完成全部980，不说未执行任何新目标。新原始来源见[暂存](evidence-light892-current-20261113/staged-r1/execution.md)，旧2290仅历史未重跑。当前normal明确OriginalRef85b885c7，newfreshTEMP；其它mode不负控，旧hashwrappers/mutationNOTRUN。

candidate `f4b80de6`、application `32fccad1`与normalmerge `76a58ffa`保原PR896祖先；main实际src/tests/tools空diff后有限沿用新局部结果，应用后full/badge另0/0，42/5/267和full464/0diag100warn。[应用](evidence-light892-current-20261113/staged-r1/application.md)/[当前](evidence-light892-current-20261113/current-r1/result.json)保来源。源码/适配及两轮原文分立限定核，第三独立binding仍缺证，2/3(+0)，未实机。无GC/FPS/弱网收益、native/wholeSession验收或WINDOW。

## 清理

本次两full scratch、三个mode生成source/EXE/空目录与两badge生成物均入口自清；字面归档后本轮重复日志已按绝对路径/owner/祖先与叶重解析点/可见消费者/证据依赖限定退役。PR901接受后staged灯光DLL与更旧死亡统计回退已清，保当前灯光/回退存心及Git输入/轻量原文。不可读process字段非全机absence；旧887拒清范围/local/正式资源存档不动，inactive编辑W有trackedlocal未force移除。下列旧2290历史清理不改。

三个局部入口实际核本轮 SID、绝对路径/祖先及叶重解析点、生成集合、子进程终点，再检查可取得的进程路径/命令行没有引用输出，删除生成源/EXE及空目录，保轻量 raw/result。不可读取的其他进程字段不证明全机无消费者，结果明确留缺证；列表获取失败或实际引用会 BLOCKED。没有改动或删除 #887 已被拒清理的输出。

完整产品 private DLL 和 scratch 已入口删除。随后逐项核对正式 Git `f71f4496` 所收四份 result 和编译/运行原文与 TEMP 一致，独立读者均结束；重新核绝对范围、owner、祖先/叶重解析点、固定文件集合和可取得的进程消费者后，normal/wire/integration/build 四份重复 TEMP 输出已实际退役。原 result、raw 和未验边界不改；当前候选/回退和最小证据保。不可读进程字段仍是限制，不宣称全机无消费者。正式插件、游戏资源、存档配置、local、.codegraph、#887 已拒清输出与用户三原 WIP 未动，无字节统计。

整体项目弱网审查未完成。
