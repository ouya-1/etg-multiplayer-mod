# 当前两Goop执行

非编辑general-purpose/Sonnet execute-goop851852-current-r1，12调查工具调用（唯一执行、10文件各一次Read、终态盘点）；未编辑/stage/commit/委派/hash/manifest/重试/实机。实际候选761a777bbcea7d6732ddc2d6c56669f2563817ec。

固定命令：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -NonInteractive -File 'C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\check_goop851852_current.ps1' -ExpectedCommit 761a777bbcea7d6732ddc2d6c56669f2563817ec
```

Tool600000ms；执行者原始输出：product exit=0 accepted=True；tail exit=0 accepted=True；install exit=0 accepted=True；outerexit=0。执行者亲核PRE/POST HEAD均该commit，porcelain v1/untracked all均Count0，四Git命令exit0。该状态仅即时后验，不冒解冻后全树仍不变。完整参数/子exits/result在[result.json](result.json)，实际已有字面/编码注明日志在[raw.json](raw.json)。

- full：外180000ms/compiler150s，唯一case compiler0/diagnostics0、EXITED/waited/drained；460源/63PNG/18refs、100warnings、RetainCandidate DLL。警告全文/rsp已自清，仅builder结构摘要。
- tail：外120000/两child30000，compile/run0，完整22Check/0fail。32warning CS0649/CS0169；两个stderr实存空。旧csc没utf8output，原compile.stdout不是UTF8，主控首次归档严格UTF8解码报错，零写archive；系统zh-CN ANSI936已实核。仅该日志显式cp936解码并保originalBytesBase64，不改原log或重跑，文字原编码损失照留。
- install：外120000/两child30000，compile/run0，完整38Check/0fail；74warnings CS0649/CS0169/CS0414，两stderr实存空，原UTF8 flags保。局部notRun full只指此fixture内部，本轮另full实际已跑。

两fixture baselineExecuted=false/originalRef=null，原negative22/10及38/7没有重跑。22/38为Check次数，不是case/产品验收率。Tail实际World/Mod准入与4完整输入参与，native/SDK/watchdog/catalog为桩；installReport/coverage/fingerprint/SDK为桩。完整ClearGoopState/floor dispatcher、真实hostdelivery/native写入覆盖频率/Unity/Steam/像素NOTRUN，不保证任意拒绝链接受后静默。

执行者于2026-11-12T23:01:36+08盘点四root和叶owner匹配、全部祖先/叶无reparse、残留cs/exe/rsp0。build仅DLL/result，两个model仅四logs/result，aggregate仅checks/product/tail/install.log；runner自清，无手删/Stop操作。可见427进程匹配空，但171缺CommandLine/217缺ExecutablePath，不称全系统无消费者。

独立原文核另记；Git/物理清理保执行者来源，不冒无shell verifier亲证。保当前组合DLL与轻量输入/原文，接受后清本轮duplicate/旧WireDLL；local/旧拒绝/正式插件资源存档配置/.codegraph不碰。未WINDOW，N/T不适用。