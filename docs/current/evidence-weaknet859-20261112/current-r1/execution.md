# 当前踢击音频执行

候选d77b32cd84816730cf524c1af90d2be1e63d2197，基线已接受PR870/main943e55b2。来源：非编辑general-purpose/Sonnet execute-audio859-current-r1，12项操作已结束，未编辑/stage/commit/委派/新增hash/manifest/实机；PowerShell7.6.9。

固定命令（tool timeout600000ms）：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -NonInteractive -File 'C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\check_audio859_current.ps1' -ExpectedCommit d77b32cd84816730cf524c1af90d2be1e63d2197
```

执行者实际包围输出原文：

```text
PRE_HEAD
d77b32cd84816730cf524c1af90d2be1e63d2197
PRE_STATUS
product exit=0 accepted=True
audio exit=0 accepted=True
origin exit=0 accepted=True
OUTER_EXIT=0
POST_HEAD
d77b32cd84816730cf524c1af90d2be1e63d2197
POST_STATUS
POST_HEAD_EXIT=0 POST_STATUS_EXIT=0
```

三入口各一次，cwd为C。完整编译外180000ms/compiler150s；局部外120000ms/暂拒child30000ms，旧origin csc/run由outer限时。完整子参数/result在[result.json](result.json)，存在的真实日志字面保[raw.json](raw.json)。

- product：entry/compiler0、唯一case EXITED/waited/drained，460源/63PNG/18refs、0diag/100warnings，DLL RetainCandidate。只有builder结构摘要，不是100条warning全文；wrapper stderr为空。
- audio：entry/compile/run0、TimedOut=false，四case partial-order-metrics/capacity/scope-connectivity/GunSoul，26Check/0fail。compiler三CS0649（HasManualPeer/manualPeer/Peer.lastRx），两个child stderr实存为空。BaselineExecuted=false，OriginalRef2c5e只是历史字段不是原负控执行。Sent=事件×接受目标，Attempts=事件×尝试目标，Buffered=GunSoul交接事件。
- origin：entry/compile/test0、failures空，唯一timestampchild kickable-kick-audio-origin-20261112-224517-912；compile.log15warnings（2CS0169+13CS0649），run.log仅PASS checks26。outer stderr为空，但child独立stderr未保存，不补造空文件或csc完整argv。

执行者亲核前后HEAD/status一致clean、Git命令0。四输出root到C盘祖先非reparse/owner匹配，可见commandline匹配liveconsumer0；173系统进程无commandline，不能声称全系统无消费者。full只有DLL/result，model只有四logs/result、生成物自清；origin留本轮真实fixture/Magic/exe三生成物及logs/result，尚待主控终态精确清理。未delete/stop进程。

原执行根为TEMP/etgm-audio859-build-current-r1、etgm-audio859-model-current-r1、etgm-audio859-origin-current-r1和T/audio859-current-r1。当前数值原文独立核另记；Git/物理项仅作者来源，不冒无shell verifier亲执行。

未Unity/Steam SDK/nativebridge/Wwise实听/完整GunSoul协程/ready/真实delivery/完整准入/像素/WINDOW/部署发行。旧CS1061/原negative不重跑或洗绿，26Check不是26产品验收项。
