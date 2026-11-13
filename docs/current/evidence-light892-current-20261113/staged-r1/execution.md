# 当前灯光组合执行

refs #892，2026-11-13。main非编辑者执行，不是wf-checker或静态核验者；checker定义仍要求hashreceipt与项目规则冲突，未更改定义/权限、未造哈希。

候选 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\agent-a8903de92670018cf`，HEAD85b885c7640605548f0dcf78e6c8839079e71a6c / MERGE正式PR896 1fabe7e05f99d6a5cb6be4eae4d7383adb5eb426，七路径全staged/STOP，无unstaged/untracked；actualdiff/清单在T light892-staged-r1.diff/paths。main Git核产品、fixture、runner、原result与正式head相同；Mod/Protocol与当前accepted HEAD相同，wire255/compat267/0.267.0保。以上只主控Git来源非独立binding。

## 本轮实际命令

指定PowerShell7/-NoProfile/-NonInteractive；固定五plans，精确executable/arguments/cwd/started/timeout/exit在result.json，全部原文在raw.json。各执行一次，不重跑旧2290。

- full：外层180000ms，compiler150s；outer/compiler0，正常ran/waited/EXITED/drained，464源/63资源/18引用、0diag100warnings（builder摘要而非逐条审计），私有DLL保留、scratch自清，只读游戏引用。
- Visual normal：外层120000ms、child≤30000ms；current compile/run0/0，先原32controls，再累计980checks完成。negative为本轮actualGit85b885c7源+同新fixture，不是旧2290重跑；compile0/run42，原32controls全完成后指定MISSING_REUSE，未执行全新980。外层0是负控合同成立，不是negative产品PASS。
- Wire mode：完整实际Wire/Protocol/ReliableStream C#，compile/run0/0，92checks。
- Integration mode：完整实际业务类+明确Unity/Harmony/clock/transport边界，compile/run0/0，15checks。
- badge：compile/test/outer0，42/0、wiring5、0.267.0，visual未验。

旧Wire/Integration/Transport hashwrappers与mutation NOTRUN，未写旧测试已通过。新三个mode生成source/exe及空目录入口自清completed，processScan仅available_fields_checked不是全机absence证明；不触旧887拒清产物。原2290的980/32+42/92/15/full仅原result历史，不改失败/缺证。当前2/3（+0），第三独立binding未验、GC/FPS/真实弱网/像素/native/wholeSession均未验；无WINDOW、部署或发行。
