# #623 RoarDummy 材质属性承载候选

基线 `ddffe8a4`，独立分支 `ouya_1/623-roardummy-material`，协议213/0.213.0。本票用户要求实际修复代码，而非继续只建跟踪票；Codex交PR，Claude最终审查、真实像素/双端验证并决定合并。未改主树或 #332 持有会话，未运行游戏、部署、发行或合并。

## 最小实现

- 只点名 AdvancedDraGunDeathController 的真实 RoarDummy renderer material `_OverrideColor`，复用0xAD子件通道尾部16B float RGBA，不新建独立消息。
- 不启用原生 `usesOverrideMaterial`；实际原生该位为false，不能改成true制造像素差异。client使用自有材质克隆写真实收到的alpha，保留baseline与原生flag；先SetSprite再Apply到renderer.material，避免collection更新在同帧抹掉承载。
- 尾部只在最后分片，完整重组帧用payload判据而非单MTU包判据，修正32/64子件被当单包拒绝；frame终态与floor清理恢复baseline/销毁自有材质。
- 不回退已有高级枪龙/crack/Jammed表现，也不宣称 `_OverrideColor` 的原生像素影响已证明。

## 最终独立验证

- 实际产品材质成员CLR：36 PASS，源码接线3 PASS，5个mutation rejected；包含falseoverride、真实alpha采样、材质刷新后重绑、baseline不改、恢复与cleanup。
- wire实际CLR684 PASS，覆盖32件含尾部逆序分片、重组、非末片夹尾拒绝与现有材质边界。
- retirement实际CLR：lifetime59、product446 PASS，10个mutation rejected。
- 全产品389源/63资源/18真实游戏引用编译exit0；既有Treadnaught专项上次实际OFFLINE PASS且exit0，本轮不重跑。
- 独立静态指出SetSprite顺序、falseoverride承载与非末片尾边界；按真实路径修正，不作为原生PASS。早期fixture缺类型/using位置、成功runner继承负控退出码等失败保留，只在最终fresh run记通过。

## 票面与未验边界

第1项仍未验：真实双端证明该material alpha是否影响最终可见像素，尤其override=false时的原生shader行为。第3项仍未验：正常死亡末段与退休、实际peer分片、像素和严格相位。第2项的最小属性代码与离线/编译条件已完成，但不能因它勾第1/3项。

未用WINDOW，不提供旧窗口N/T倒填，不改写已有FAIL/BLOCKED或冻结验收。最终源候选及最小证据保留；本轮清理已遇工具策略拒绝，停止不绕过，未碰local、历史被拒目标、正式插件/资源和存档配置，不统计回收量。

## 2026-11-09 原生前置修正（进行中）

当前进度：已勾 **1/3（本轮 +0）**。当前源码基线 `a1d4ee02`（整合协议231），不是已完成原生验收的候选。第1项旧N/A已撤回，见[静态误判更正](issue623-roardummy-override-refuted-20261108.md)。

- `build/native-623-w1` 的实际结果为 `FAIL / EARLY_EXIT_OR_INCOMPLETE A exit=-1073741515 / launched=1`。A 的启动路径是 `.claude/worktrees/EtG.exe`，不是正式游戏根；没有B成功启动或材质/像素证据。
- 独立核验 `verify623-startup` 确认 wrapper 缺少 `GameDirectory`，runner 默认取项目父目录。检查时该目录缺 `UnityPlayer.dll` 和 `winhttp.dll`，但没有 loader 诊断，不能把指定DLL缺失说成本次退出的已证动态原因。
- 同次核验没有确认现有 `build/EtgMultiplayerMod.dll` 的源码来源。runner 的 `candidateCommit=4dbd0b90` 只是启动时HEAD，不能绑定传入DLL；旧DLL不复用。
- 独立核验 `verify623-gauge` 确认现有专用材质行只在A死亡路径采样，B未读实际绘制镜像。`advancedRetired` 也可能在根仍存在、只是没有活Boss时置位，不作为根退休证据。
- 300秒观察从gather前开始，短于360秒战斗预算；death clip后还要等待12.68秒才启动1.33秒fade，根销毁在fade启动后约2.17秒。默认4秒hold不保证覆盖，不能据此反推旧窗确实被截断。

本轮只补入口、双端实际材质/截图绑定、真实根生命周期与观察预算，不改产品表现或伤害。新窗使用新目录；当前没有WINDOW或STRICT配对结论，不给w1补填N/T。

构建前置：当前分支的旧 `build_review_candidate.ps1` 仍有已取消的哈希门及local输出，不调用。已有 #414 / PR417 候选 `c9be5d38` 提供TEMP独占输出与 `SourceDirectory`；已读源码，构建入口及PNG资源与 `a1d4ee02` 无Git差异。本轮已用该工具编译本票实际源码，未合并PR417，不将编译代作原生验收。

C1执行：`check623-c1` 在冻结的五文件夹具补丁上实际运行结构回归、既有纯摘要门、工具静态检查、产品及探针编译、索引安全检查，命令均exit0。产品为416源/63 PNG/18引用、73条警告；探针139源、0错误/160条警告。`verify623-c1-compile-source` 核实runner把专用夹具复制到本轮 `inputs/RealPlayNamedBossFixture.cs` 后加入真实csc源集；旧同名基础文件同时编译，不能据它也在sourceList中就推断漏编专用夹具。产品来源记录为tool `c9be5d38` / source `a1d4ee02`，fixture是该基线上的staged候选，不称产品HEAD绑定了未提交夹具。

C1量具静态复核支持参数接线、source→drawn材质读取、Unity根销毁判断和finalize接线；这不是像素验收。日志tick是 `Environment.TickCount`，frame是各进程 `Time.frameCount`，都不是网络seq。截图请求是异步，不等于PNG已完成。

窄复核确认C1的alpha阈值方向反了：原生0→1，旧条件却为≤0.5/≤0.01。C2仅改为≥0.5/≥1并同步边界例、时间说明；独立checker再次完成结构检查与139源探针编译。独立verifier逐例核算低值不消费、中点触发、0.99不消费末点、1触发末点，且读到实际编译副本中的新条件，确认该缺陷已修。56/0为checker报告，verifier所读结构日志只保存命令/exit0，未把该数字冒称亲见原始stdout。

C2五文件补丁已应用到当前候选分支，无代码合并冲突；仅规范化登记文档末尾空行。第1/3项仍缺新原生窗，票面已回读为open、1/3（本轮+0），结论评论133字。下一窗固定输出 `build/native-623-w2-20261109`，从实际提交经PR417工具重新构建TEMP产品，再显式给真实GameDirectory启动；900秒总窗、1800秒runner超时、30秒hold。此窗先逐端核像素变化与根生命周期，不用WINDOW；不把本地frame/tick改称网络序列。

本轮清理：w1已无消费者，绝对路径、全祖先/子树无重解析点、文件归属均已核。删除其inputs、experience临时目录、编译生成物及A/B的core/patchers/plugins运行副本；保留FAIL结果、A启动记录、进程收尾和轻量trace。A/B的save/config副本按不触碰存档配置的边界暂留，未查明后续用途，不视为永久保留；未触正式插件、游戏资源、主存档配置或local。旧w1完整回放已退役，不改写其失败。C1/C2轻量检查结果保留。编辑worktree继承了tracked `local/`，整棵移除受专项清理边界阻断，不用 `git worktree remove` 旁路；其本轮build生成物另按实际依赖清理。应用后检查代理因自身旧模板强制哈希而未执行；主会话接手固定命令，实际应用后的结构56项、139源探针编译（0错误/160警告）均通过，已核实际入编译复制件含修后条件。暂存候选和三个待推历史提交的安全检查通过，两份当前摘要均在大小上限内。不改代理配置、不将该代理记为通过。

## 2026-11-10 w2 双端窗（第 1 项勾选）

窗口 `build/native-623-w2-20261109`，候选提交 `5bb0f940`，产品由该提交 src 重新编译（tool `c9be5d38`，416 源/63 PNG/18 引用/73 警告）。两端都启动在真实游戏根，完成入场、击杀、收尾；runner `PASS/launched=2`，进程收尾无失败。wrapper 仍 `INCOMPLETE(native-presentation-not-implemented)`，`productAcceptance=false`。

第 1 项（material alpha 是否影响可见像素）**勾选**，依据只有一条链：

- A `realplay.log` frame 26662 → 26688 属同一 `sprite454`、同一 `material-633108`、同 entity 85/partKey 4217033233、renderer 可见、keywords 含 `TINTING_ON`，alpha 0.03616015 → 0.259179026。
- 对应真实截图 `A_2205.png`（H19:31:25.247）与 `A_2208.png`（H19:31:25.542）同 sprite 同材质，头/颈局部变浅，且在全屏白闪之前；原生 `FadeBodyCR` 起后 0.67s 才 `Pixelator.FadeToColor(white)`。
- 独立 verifier 实读 4 图、两端日志、回执与索引后给出 confirmed；对 B 最终渲染与第 3 项判 unverifiable。

未采用：旧 `adv623-A-f26635.png` 是 `sprite453`/`material-633038`，不能单独当 alpha 因果对照；全白帧不作材质证据。

第 3 项不勾。B 可见死亡段 1697 条采样 alpha 恒 0、每次 material 实例不同；这既可能是采样早于最终 apply 的相位差，也可能是产品写入被覆盖，尚未定案。`ADVDRAGUN-N4` 的 `clientRetired=1` 也只来自缓存根消失判据，不能单独证明死亡末段表现。

最小证据：`docs/current/evidence-623-w2-20261109/summary.json` + 两张同材质对照图。窗口其余截图（4,739 个 boss-shots 等）、实时日志副本和编译输入按本轮清理退役；不承诺旧窗完整重放。

### w2 之后：B 侧覆盖路径已定位并修复

独立 verifier 在读完产品源码、tk2d 反编译源与原生死亡控制器后给出 **confirmed**：

- 原生在点亮 RoarDummy 后、`Play("death")` 前无 yield 地置 `usesOverrideMaterial = false`（`decompiled/AdvancedDraGunDeathController.cs:52-55`），所以客机 `CreateRocketSprite` 复制不到该标志，副本 `OverrideMaterialMode` 为 `NONE`。
- `TickBossChildren` 原先把 `ApplyBossChildOverrideColor` 放在 `:758`，之后 `:771 sprite.IsPerpendicular = …` 每帧无条件执行；setter 直接 `ForceBuild()`（`decompiled/tk2dBaseSprite.cs:268-272`）→ `UpdateMaterial()`，在 `NONE` 分支把材质换回共享 `materialInst`（`decompiled/tk2dSprite.cs:292-330`），override alpha 因此从未留在绘制材质上。
- 修复：把该调用移到 `sprite.color` 之后，让它成为本 tick 最后一次材质写入；不改原生 `usesOverrideMaterial=false`，不新增通道或 guard。相邻 `tests/test_boss_child_material.ps1` 增一条顺序合同，并实际通过（36 项 + 5 个变异拒绝）。
- 先前文档写“先 SetSprite 再 Apply 即可避免同帧抹掉”只覆盖了 `SetSprite`，漏掉 `IsPerpendicular`，该说法已修正。
- w2 的“每帧新 material ID”本身不能区分两种假设：探针读 `renderer.material` 时 getter 会实例化；真正症状是绘制材质不是 `overrideColorMaterial`。

该修复提交为 `bf4e5198`。第三窗从该提交重新构建后运行，结果见下节。

## 2026-11-10 w3 双端窗（整票 3/3）

窗口 `build/native-623-w3-20261110`，候选 `bf4e5198`，产品由该提交 src 重编（416 源/63 PNG/18 引用/73 警告）。runner `PASS/launched=2`，wrapper 按夹具设计仍 `INCOMPLETE`、`productAcceptance=false`。

- 适用修复：`ApplyBossChildOverrideColor` 移到 `sprite.color` 之后。独立 verifier 核 `UpdateZDepthInternal`（`decompiled/tk2dBaseSprite.cs:1026-1062`）只改 transform z 和 attached renderer 深度，不碰材质，故它确为 tick 内最后材质写入。
- 双端末段：A `realplay.log:1141` native-health-death，alpha 0.0063→1.0，N3 `deathClip=death_body_head_explode/deathView=1`；B `realplay.log:1539` replica-death-retained，drawn alpha 0.0384→1.0，同 entity 87/partKey 4217033233/sprite454。各端独立时钟。
- 退休：A `:1608` 起 source/drawn root 均空、material=0、retired=1、N4 advancedRetired=1；B `:3299` 同形、drawnRoots 30/30→0/30、retired=1、N5 clientRetired=1。
- 无回归：alpha>0 期间两端 `Brave/LitCutoutUber`+`TINTING_ON`、renderer 可见。
- 保留缺口：B 的 N3 三列为 `MISSING(field-absent)`（客机死亡 clip 名未读）；`clientBodySeen=0` 是退休后“当前采样”，`clientBodyOnFrames=16719` 是累计，两者不矛盾，但不据此单列逐帧本体可见。

独立 verifier 三句均 confirmed（静态+读本窗日志，未自己编译/运行/像素）。最小证据 `docs/current/evidence-623-w3-20261110/summary.json`；5,053 张截图、逐帧日志、运行副本和临时产品已退役，不承诺旧窗完整重放。修复只在 `bf4e5198`（本工作分支），未进 PR #641 head，未合并、未部署、未发行。

## 2026-11-10 w4：合并主线后的回归复验

`origin/main` 在 w3 之后新增 125 个提交（含 #414 构建工具整改合入）。本分支已合并该基线为 `6341c09c`，冲突只涉及文档：幼龙证据保留本分支的 `retired` 段并集，整合专题以主线新版为准，状态页手工合并并压缩到 8 KiB 内。合并树用合入后的新 `tools/build_review_candidate.ps1`（不再有旧哈希门）编译 416 源/63 PNG/18 引用、0 错误。

第四窗 `build/native-623-w4-20261110` 从 `6341c09c` 重编产品后跑双端：

- runner `PASS/launched=2`；wrapper 仍为夹具设计的 `INCOMPLETE`、`productAcceptance=false`。
- A：death-observed 材质行 401，正 alpha 143 行，最大 1.0；缓存 source/drawn root 消失后 `retired=1`。
- B：death-observed 材质行 1,747，正 alpha 211 行，最大 1.0；同样在根消失后 `retired=1`。
- 结论：`bf4e5198` 的材质顺序修复在合入 #414 工具整改与其他 main 改动后仍然成立；这是对已关闭票的回归复验，不新增验收条款、不改变原 3/3。

证据 `docs/current/evidence-623-w4-20261110/summary.json`；本窗 5,000+ 截图、逐帧日志、运行副本和临时产品按同规则退役。
