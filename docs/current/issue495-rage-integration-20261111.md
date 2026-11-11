# #495 Rage黑烟主线整合

## 候选与范围

- 基线PR736 main `05fd5276237ce9b9d673188ab97acbecba3b6994`，原PR498 `e12e1ad6533fa99127a9a7fe7de2ae2b0c16e286`。
- 冻结受检候选 `e9fb63e24ba823dd09c547a495de2be9aff9108e`，C=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`。
- 当前Rage外层还驱动已合入#519脸谱；原旧补丁不能机械门控整个分支。本次只在EmitRageSparks前加 `if (PresentationFor(slot).visible)`，保outer、脸谱spawn/idle/despawn、火粒子、shader、采集和协议241/0.241.0。
- Roster双保Rage与此前knight/lute/green/stun/crystal，方法冲突保完整括号，共用CrystalText保main实现。#519历史素材随原分支保留，不凭refs关闭#519。
- 模型仅补现役MetalSkin/Scarf未激活接口及脸谱无资源端口，真实完整现代Tick/Apply仍抽取。负控针对新内层if，基线用PR736同代输入以隔离该门，未重跑旧509e基线。
- 当前进度：已勾 **3/4（本轮 +0）**。保已有S1/S2/R1及R2 r17–r19整窗FAIL；源码合入后行政关票，不补勾、不把关闭或局部读数当实机通过。

## 本轮实际检查

独立执行方在冻结C运行 `C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\check_495.ps1` 一次（外限600000ms）。shell为指定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive -File`，工作目录C。T=`C:\Users\17559\AppData\Local\Temp`。

| 检查 | 实际入口与关键参数 | 限时ms | 结果 |
|---|---|---:|---|
| 产品 | `C\tools\build_review_candidate.ps1 -RetainCandidate -OutputDirectory T\etgm-495-build-20261111-r1 -CompileTimeoutSeconds 150` | 180000 | exit0；430源/63PNG/18引用，compile0、诊断0、73警告 |
| 黑烟 | `C\tests\run_etg495_rage_hidden_regression.ps1 -SourceRoot C\src -BaselineRevision 05fd5276237ce9b9d673188ab97acbecba3b6994 -OutputDirectory T\etgm-495-rage-20261111-r1` | 120000 | 顶层0；下表三组实际执行 |
| 探针 | `C\tools\build_review_candidate.ps1 -Target Probe -ProductPath T\etgm-495-build-20261111-r1\EtgMultiplayerMod.dll -OutputDirectory T\etgm-495-probe-20261111-r1 -CompileTimeoutSeconds 150` | 180000 | exit0；144源/0资源/19引用，compile0、诊断0、161警告；只编未运行 |

前后 `git -C C diff --check` 各一次、限120000ms、exit0。所有入口各一次、无超时、无DEFERRED；HEAD前后e9fb63e2/pending空。exact参数/退出/原日志索引在 `T\etgm-triage-20261110\checks-495-r1\checks.json`，同根product/rage/probe及前后diffcheck.log。三独占根各保result。

| CLR组 | compile/程序exit | 实际结果 |
|---|---|---|
| baseline PR736 | 0/1 | 3PASS/4FAIL，8警告 |
| candidate | 0/0 | 7PASS/0FAIL，8警告 |
| memory-negative | 0/1 | 3PASS/4FAIL，8警告 |

三组state=EXECUTED、ran=true，完整21 CHECK与detail在 `T\etgm-495-rage-20261111-r1\result.json`；expectations全true/allMet=true。baseline及memory-negative四红一致且由执行方逐项实读：

- hidden-rage-suppressed：hidden slot emitted black smoke。
- hidden-resume-preserves-remainder：hidden interval emitted smoke。
- visible-other-slot-emits：visible slot burst mixed with hidden slot。
- fire-rage-hidden-fire-only：hidden Fire/Rage emitted black smoke。

其余三项在负控亦PASS，不用任意非零或编译失败当负控命中。生成根另有原compile.txt/stdout.txt，不声称存在独立*.log。

## 独立核验与界限

- 产品有限静态：现代Rage整个分支门控会误改脸谱；实际候选仅182–183门控烟，face189–201及Fire178–179保持。PlayerPresentation先Apply/写state.visible再TickMeters。没有形成需修具体缺陷，不是完整正确性保证。
- 测试有限静态核真实源提取、当前/同代基线、去门负控和精确7名/4红集合。编译失败/未执行不能allMet；具体隐藏0烟/累积0、余0.8隐藏保持/恢复1烟余0.2、slot2 rectangle及Fire3embers/24flames非恒真。异常也会记CHECK FAIL，归因依赖上述实际detail，不只结果数量。
- `final-visible-stealth`里的peer是局部受控输入，未进入真实remotePlayers：只证final-visible时模型发烟，不证明生产stealth可见推导。整体TickPresentation、IsVisible/Falling、0.35秒迟滞/传输未执行。脸谱返回null表示无资源，MetalSkin/Scarf为端口；不把源码保留或模型通过写成这些视觉行为验收。
- 独立执行receipt交静态核验方，明确转交来源非核验方亲读/执行。本轮不实机、不用WINDOW，N/T不适用；旧原生R1及R2失败不重跑/洗绿，不部署发行，不提前删除已生成烟。

## 清理

产品/探针入口清scratch，当前full DLL保留，探针不留DLL。结束后核黑烟输出绝对路径、祖先/重解析点、所有权、result/证据依赖及活消费者，清三组生成.cs/.exe，保完整原CHECK/compile/stdout及result。旧拒绝/local和正式游戏文件不触碰；推送前安全检查全部原PR祖先及本轮提交。
