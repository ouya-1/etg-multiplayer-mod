# #332 十二候选整合与幼龙双端验收

更新：2026-11-07。关联 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)、
[#613](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/613)、
[PR #641](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/641)。

## 当前候选与交付边界

- PR641 保持同一分支 `integ/332-five-candidates`，**draft/open、未合入 main**。两批共12个候选：首批 PR627/636/633/632/635；第二批 PR644/645/648/649/652/657/659。原 PR 不代关、不代验收。
- 本轮把原 head `1228640d` 与 main `fb92a9be` 整合。产品提交 `70b6d291`，协议 **231 / 0.231.0**；根终点只读观察器 `526118a3`；分析器与六控制 `ba495ca9`（初版 `fd924a13`）。
- **#613：2/3（本轮 +0）**。此前 A 持有三窗已验第2项：同身份、同版本原生采样快照对齐，不是同 TickCount 或当前画面位置零差。本轮 B 单独持有基线未补齐第3项，不关闭整票。
- #332 仍为 **8/33（本轮 +0）**，不因子票局部证据勾整族。未永久部署、未替换正式插件、未发行。正式下载仍 v0.151.0。

## 当前远程持有调用（f窗）

产品仍 `70b6d291`，B 单独真实 Pickup 735、A 不授予。e窗只有身份变化量具，B后续调用仍为unknown；f窗夹具 `d1e615fc` 新增真实 `BecomeEnemy(DraGunController)` 前后钩子及teardown计数，默认关闭，不调用转换、不写原生状态。独立编译139源/cscExit0/errors0/warnings160；源集中的命名生成输入与旧arena通用源共编，不是替代版本。独立静态核验确认新增量具只读，原有Pickup布场未变。

`b613f-native-calls` 实际执行一次，runner exit0/launched2，A34292/B36476均disposed、完整finalization failures=[]；仍是同机loopback-udp、100血上限但保留正常伤害。**机械PASS不是第3项产品通过。**

| 端 | 实际安装→teardown计数 | 真实计数 / 最后身份采样 |
|---|---|---|
| A | `A/realplay.log:251` tick14629093/frame9182 → L1182 tick14893093/frame33229；264.000s | bound1，prefix/postfix/conversions均0；4633次owner采样，末次tick14893046/frame33226，早END47ms/3帧 |
| B | `B/realplay.log:257` tick14635093/frame7859 → L1164 tick14893125/frame26515；258.032s | bound1，三计数均0；4422次owner采样，末次tick14893062/frame26511，早END63ms/4帧 |

B L258原生授予成功，L266 `local=1,735,735,0,1,0,20`；L272命中DraGun为disabled、active、未engaged/未converted/非advanced。A L284/L366只有ownerSlot1/key1的纯表现proxy，根上无BabyDragunController/PlayerOrbital；L366命中的主机DraGun已enabled/active/engaged但未converted。两端PRE/POST、F4 SAMPLE与`ADVDRAGUN-SAMPLE-FAILED`行均0。

`verify-baby613-f-native` 独立确认这个有限命题：**f窗真实零调用是有效观测，调用盲区已解除**；不是缺日志，也不等于转换成功。旧e窗unknown保持。不能从B组件禁用推唯一因果，不能外推其它窗口/永久不调用；未采到F4状态不等于抓取过每个发包尝试。初始instance0 ABSENT不是退休，末次身份时刻不是END时刻，实际计数区间不足300秒。

下一步实现主机根据既有远端同伴slot/key接管的单一路径，再验实际持有端脱离/道具副作用；本轮尚无接管实现，Mimic、离房换层、四人和真实Steam未验，#613仍2/3、#332仍8/33（均+0）。

预登记N=2/T=100ms，**未用WINDOW、未做same-tick验收**；本次不从变化行推固定采样周期。四张战斗/收尾截图已实际查看，不作同刻像素等价判断。输出 `R4=build/baby613-calls-20261107f`；命令 `P -NoProfile -File R4/tools/run-call-window.ps1 -Mode Native`，工具600000ms/runner540s，原始日志 `R4/native.log`。

按路径、所有权、进程终态和依赖检查后，f编译/原生运行副本及重复捕获已清理；保留源码、当前产品DLL、原生/产品日志、完整结果、编译记录和 `R4/minimum-screenshots` 四图。另退役e根目录残留的两份可再生DLL，不改e旧清理记录。详见 `R4/cleanup.json`；不触local或正式游戏内容，不统计回收字节，旧完整回放需重新生成。

[本窗轻量证据](evidence-baby613-20261107/remote-calls-f.json)；[e窗有限基线](evidence-baby613-20261107/remote-baseline-e.json)。以下 A 持有三窗验收与旧失败保持原义。

## 整合与真实修复

1. 合并保留 main 的玩家反馈通道，包括 D7/D8/DA/DB；D9/DC 不占用。解决 `Mod`、`Protocol`、opcode/Treadnaught 测试与当前状态的冲突。Treadnaught/scarf 版本断言跟随当前版本代际，不再写死单候选号。
2. 当时读取126个开放 PR head 的协议声明，最高230，整合取231。LichCosmic 旧 F8 与 PR477 DrillRoomWire 重复，移至 **FC** 并同步策略/可达性测试；不宣称穷尽所有未登记常量。
3. 首个原生窗暴露幼龙仍使用局部 **202**。总门却按231校验，世界封包保留内包第7字节，因此内包在派发前被拒。`BabyDragunWire.Revision` 改为 `WireProtocol.Revision`；birth/pose/terminal 测试改用真实生产参数，校验端仍用全局号。完整拒收链已独立静态核实。
4. compile-only 的历史 TOUCHED 审计把分支独立单测误当探针必编源，第一次在 csc 前被挡。该审计降为 warning，声明源存在、named fixture、RequireCompiledSource 和真实 csc 退出检查保留。不把旧结果默认 `cscExit=1` 说成编译器执行失败。
5. 现役高级枪龙 fixture 增加默认关闭的 `ETGM_BABY613_OBSERVE=1` 只读量具：A 读真实幼龙及产品采样缓存，B 读实际绘制件；最后缓存真实 GameObject，用 Unity-null 观察根终点。没有新增产品 guard、备用通路或伪造 PASS。

## 实际执行及三窗结果

本轮源/编译检查由独立 checker 执行；静态 verifier 不运行命令。

| 检查 | 真实结果与限定 |
|---|---|
| 231 整合全产品编译 | 416源、18引用、63资源，exit0；修幼龙后的产品又编译 exit0 |
| opcode / version / scarf / LichCosmic | 182 reachable、0 unreachable、181 policy行、0 reasons；version42/0；scarf通过；LichCosmic23通过 |
| 修后 `test_baby_dragun.ps1` | Wire33 / Capture32，通过 |
| 三个成功探针编译窗 | 各139源，named fixture已包含，0 errors / 160 warnings，exit0 |
| 原生双端窗口1/2/3 | 各 runner exit0、launched2、双方机械 room/gather/intro/kill 完成；这是运行结果，不能自动当本票表现通过 |
| 初版分析器五控制 | 真实执行通过；不是游戏验收 |
| 当前分析器六控制 | 真实执行 exit0；缺客机/错seq/缺部件/双边MISSING均正确报告缺证，姿态差异仍写出 |

| 窗口 | A 样本 / seq | B 样本 / seq | STRICT 对数 | 判定 |
|---|---:|---:|---:|---|
| `b613b-native1` 修前 | 1434 / 996 | 0 / 0 | 0 | **FAIL 保留**：主机确有转换，客机没有新载体读数；分析 exit2 |
| `b613c-native2` 修后 | 1437 / 995 | 1411 / 985 | 985 | 21件逐版本应用一致；当时只有 state 空，真实根终点缺证 |
| `b613d-native3` 根量具补齐 | 1423 / 984 | 1403 / 977 | 977 | 21件逐版本应用一致，真实根存在→消失；补齐第2项 |

第二、三窗的全部配对均为 `(instance=1, companion=1, owner=0, seqA=seqB)`；
985/977对各含21件。第二窗10个、第三窗7个A观测版本没有B观测配对，未用窗口补造；这不证明丢包，也不声称逐包完整性。
A 的采样缓存→B 的实际绘制件：位置XYZ、角度、scale、HeightOffGround 最大差0，spriteId/显隐翻转位一致。
A 实际件→B 实际件：已记录的 shader、texture、materialName、sprite RGBA、layer 无差；
逐角色所有已解析件的材料 `MISSING` 计数0。每对 rootActive=1，B 旧同伴 proxy 不存在。

**两种姿态比较不能混写：**缓存版本对齐不等于同刻画面。
第二窗实际 A/B 观察差最大 X=0.625、Y/Z=0.641907，spriteId 有166处异时差；
第三窗最大 X=0.667267、Y=0.654125、Z=1.0625，spriteId 有162处异时差。
两窗实际高度、角度、scale、显隐位无差。它们不是同 TickCount 比较，不据异时差判 same-tick 产品失败，也不写“双方当前实际位置零差”。

### 合体、金化与根终点

第三窗 A 原始日志：L363 首次记录曾观测 `HasConvertedBaby`；L364 是首对 seq2。
L2085 仍是 seq985、21件、rootActive=1；L2088 同 instance 的 state 为空、最后根 `rootAlive=0`；
紧邻 L2089 已发现 `isAdvanced=1` 的高级体。`convertedBaby` 是曾观测到的锁存，`crack=1.00` 是真实材质的累计峰值，不能当该时刻即时值。

| 端 | 最后活根采样 | 首个同实例空 state / Unity-null 根采样 |
|---|---|---|
| A | L2085，tick853640，seq985 | L2088，tick853703，lastSeq985，rootAlive0 |
| B | L2026，tick853671，seq985 | L2028，tick853734，lastSeq985，rootAlive0 |

独立核验接受的是**先前 instance=1 的根在各端首次空 state 采样点已经 Unity-null**。
不使用初始 instance0 的空记录；没有观测到空 state/rootAlive1，但这不证明短暂延后销毁从未发生。
两端各最后活根至终点采样相隔63ms、终点观察相隔31ms，均不充当死亡瞬间先后、超时或≤2帧验收。

第一次整项静态复核为 unverifiable：缺金化区间、材料完整性确认与姿态语义说明。
真实根终点由另一个独立 verifier 核实；补齐既有日志的阶段、MISSING红控制和两种姿态报告后，独立窄复核才确认第2项；不追改旧 FAIL/unverifiable。

### 配对与采样口径

三窗开跑前都登记 N=2、T=100ms；**实际未用 WINDOW**，没有把未配上的记录用窗口补齐。
实测采样间隔中位均62ms；第二窗 A46–204/B46–219ms，第三窗 A46–188/B46–204ms。
0.05秒只是观察节流下限，100ms/2seq是预登记的稳定属性备用窗口，不是承诺严格50ms采样。
逐对保留真实 seq、TickCount、frame、差值、源日志行号和两种姿态差。
TickCount 是观察时刻，不是该 seq 的原始发送时刻；不能从差值反推网络延迟。

## 命令与证据入口

[轻量三窗汇总](evidence-baby613-20261107/native-summary.json)、
[1962行逐对记录](evidence-baby613-20261107/native-pairs.tsv)。
原始游戏日志与截图只留本地，不提交 Git。

本次路径约定：`W=.claude/worktrees/boss641-main-sync-20261107b`，
`R2=build/boss332-round-20261107b`，均相对主仓根；`P` 为父目录 AGENTS 指定的 PowerShell7。

- 产品编译与定向测试入口：`R2/tools/check-baby613-fixed.ps1`，输出 `R2/build-baby-fixed-v1/full`；原始日志 `R2/baby613-fixed-checks.log`。
- 第三窗：`P -NoProfile -File R2/tools/run-baby613-20261107d.ps1 -Mode Compile`（120000ms、exit0）与 `-Mode Native`（600000ms、exit0）；前两窗分别为后缀 b/c 的 launcher。
- 分析：`python -I -B -X utf8 W/tests/analyze_baby_dragun_native.py --run W/build/<窗口> --out R2/nativeN-observations.json`（各120000ms，依次 exit2/0/0）。旧 `nativeN-analysis.json` 未覆盖。
- 六控制：`python -I -B -X utf8 W/tests/test_baby_dragun_analysis.py R2/analysis-observation-controls W/tests/analyze_baby_dragun_native.py`（120000ms、exit0）。原始控制日志与 `result.json` 保留。
- Compile/Native 原始输出分别在 `R2/baby613-compile*.log`、`R2/baby613-native*.log`；窗口内保留 `compile-only-result.json` 或 `result.json`、`process-finalization.json` 及两端日志。

命令只记录已发生的执行；**重跑须使用新输出目录并重建已退役输入**，不能直接复用旧窗口。
本次为同机双端 loopback-udp。真门战斗使用原生走位/枪火，玩家100血上限但保留正常伤害，不逐帧回满。
电梯段既有 WarpToPoint/DoDeparture 仅作布场，不验收电梯或全路线。两端最小截图已经实际查看。

## 保留的失败、缺证与清理

- 新修前 wire 断言因 checker 契约冲突**未执行**；不能补造一次 `birth valid` 断言失败。
- compile-only 首次在 TOUCHED 前置审计被挡；随后新输出编译通过，不覆盖原结果。
- 分析补充首次循环封装因数组拍平未执行，之后三条字面命令各真实执行一次；前者不是通过。
- 208/220阶段的离线结果不冒充本轮重跑；Treadnaught变异全套本轮未执行。旧 companion-admission、s2-integration 失败及缺依赖 BLOCKED 保留在 `1228640d` 的本专题历史版本，不改写。
- #613第3项 remote-owned/BabyGoodMimic、合体前同伴、离房换层/四人回归未验；本轮不扩成高级巨龙整段演出、真实 Steam、异地四人、正常难度或全流程验收。
- 三个已结束原生窗口均已核所有权、绝对路径/重解析点、进程终态与依赖；保留原生/产品日志、退出结果、当前候选 DLL 和每端最小截图，删除运行输入副本、临时 BepInEx/存档配置副本、重复可视捕获和窗口 DLL。清理不改变验收结果。
- 四个已结束 compile-only 目录的输入/探针DLL/生成 guard 源，以及三套合成控制组子目录已清理；编译结果/日志、控制汇总及源码仍保留。后续重复这些检查须重新生成输入。
- 未触 `local/`、正式插件、游戏资源、真实存档配置或 `.codegraph`；不统计回收字节，不承诺旧完整回放永久可用。
