# #513 默认增援整合

基线`d86fa25f`，原PR516 `7d4225c6`；整合产品`f0b1842a`，旧音频夹具补齐`bb49bec1`。原候选0xD7与已合入玩家着火重复，新增红圈/appear快照迁至**0xFD**，协议/角标升为**232 / 0.232.0**。保留既有D7、F3、FC与所有主线接线，不把193旧候选版本带回main。

观察实际出生VFX的clipTime、fps、暂停、位置、room和存在性；按实际audio capture sequence关联原唯一声音消费。只默认FullVfx路径，不新增PostEvent，不改原协程/资源/预警数值。复现沿原房间资源、相位截断及一次创建；不宣称RTT/2外推等于严格同时。

## 当前执行

独立执行方使用指定PowerShell 7 `-NoProfile -NonInteractive`，C=`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`。下面命令路径相对C；TEMP为用户临时目录，各命令只运行一次。

| 命令 | timeout / exit | 真实结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory C/src -OutputDirectory TEMP/etgm-513-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000ms / 0 | clean f0b1842a，422源63资源18引用，0错误73警告 |
| `python -I -B -X utf8 tests/test_spawn_reticle_audit.py` | 120000ms / 0 | 16项源/族/时钟数学检查 |
| `tests/test_reinforcement_vfx_wire.ps1 -Out TEMP/etgm-513-wire-20261111-r1` | 120000ms / 0 | 四真实源，compile/test均0，294项CLR |
| `tests/test_opcode_reachability.ps1 -SourceDirectory C/src` | 120000ms / 0 | reachable183/unreachable0；policy182 classified/1 unclassified；FD liveEvent→targetState预登记差异，不等全面policy对齐 |
| `tests/test_version_badge.ps1 -Root C -Out TEMP/etgm-513-badge-20261111-r1` | 120000ms / 0 | 42项，版本232一致；非画面验收 |
| `tests/test_authored_audio_capture.ps1 -SourceDirectory C/src -OutputRoot C/build -Label 513-r1 -Transport -Playback -Journal` | 120000ms / **1** | compile1；Time.unscaledTime缺两处、LogBoth缺一处；test/checks=null，模型未运行 |
| 上条仅改`-Label 513-r2` | 120000ms / 0 | clean bb49bec1，compile/test均0，395项，0失败/跳过/blocked/uncovered |

音频两轮各自的只读Cecil IL检查均compile0/exit0、4sites/0failure，listener delegate/direct call各1，不能补r1模型缺证或当Wwise/游戏执行。r2只在旧fixture把unscaledTime接到原Pump推进的realtimeSinceStartup、补诊断LogBoth空边界，不改产品及原测试判据。原r1失败保留。395项夹具没有新reinforcement实例，disposition返回0，**只证明旧音频回归，不证明新红圈音画时序**。

## 独立静态与限制

两个只读核验范围分别确认：FD/既有D7、F3、FC接线共存与232版本；原出生先PostEvent再UpdateZDepth的源码顺序、capture seq取后移除、clipTime帧单位转秒、SetFrame后显式clipTime、每seq一次创建、复用原Hold/Rehold/Consume/唯一发声。未发现有足够证据的当前产品缺陷，不等整体正确性证明。

原PR的[历史结果](issue513-spawn-reticle-validation.json)记录两IL站点、局部槽1/5及193编译；本轮未重跑真实MoveNext IL/实际Harmony安装，不把历史元数据结论改作当前插桩执行通过。RTT/2估计、相位间隙、暂停/丢包与严格端间门限未实测。协议字段/分片模型不是Unity展示器执行；Python源合同不是像素验收。

独立执行方核实际result与日志，静态方读取指定源码并接受执行交接，未代跑。原API/源码映射中的“channel6375”更正：这是IsBudgetExemptDatagram预算豁免，目标State/Unreliable来自TransportPolicy；不改历史运行结果。

## 交付与清理

保持**7/9（本轮+0）**，原C4/C8和听感/像素缺证不补勾。按用户最新要求合入即关闭直接功能Issue/原PR入口，不实机，不部署或发行；未用WINDOW，N/T不适用。

日志`C/build/issue513-{build,static,wire,opcode,badge,audio}-r1.log`与`issue513-audio-r2.log`。音频独占输出`C/build/authored-audio-513-r1-20261111-040249-128`、`authored-audio-513-r2-20261111-040559-496`保原result/compile/run/native-IL日志；生成源、依赖副本和程序核路径/所有权/重解析点/进程/当前依赖后清理。wire/badge入口已清生成物。保当前完整候选与PR723基线，旧PR718–722的五份已被替代DLL退役、原结果保留；不动local/旧拒绝范围/游戏资源/他人WIP。
