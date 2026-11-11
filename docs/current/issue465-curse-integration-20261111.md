# #465 诅咒罐主线整合

## 候选与范围

- 基线main `1aca6ba77247ad52a3dd738a892bdc11e9b8ed3c`（PR733），原PR467 `9c4ab0603640bd512ffb3117bff4640798f5ca5b`。
- 初次整合候选`98a970441dbc8d633ca5900def5c2b490ea50fe2`；单行夹具修复候选`b58c4c0faf7ace52028dee33f8a8abc156296db6`。C=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`。
- 既有40B 0x7D/kind13报告共享占用和罐身idle/curse动画；本地名单及原DoCurse/属性保持原生，独立Peer报告账本不推进普通环境请求水位。不扩修全部旧environment账本。
- 保`mirrorShatters.Clear()`与旧环境清理；协议240/0.240.0。测试固定161改用实际Revision，保全部行为断言。
- 当前进度：已勾 **2/4（本轮 +0）**。合入后按用户要求关闭功能票；旧勾选/失败、R1/R2缺证保留。旧baseline75/49含版本及级联，不能称49个独立缺陷。

## 实际检查与第一轮失败

指定执行器：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive -WorkingDirectory C`。T=`C:\Users\17559\AppData\Local\Temp`。以下C/T仅路径缩写，执行由独立checker在该实际绝对目录完成；各命令一次，无超时。r1前后clean；r2结束时仅主控新建的未跟踪结果文档，非受检输入，HEAD及全部tracked src/tests/runner未变，不称全工作树clean。

r1候选98a97044：

- `-File C\tools\build_review_candidate.ps1 -RetainCandidate -SourceDirectory C\src -OutputDirectory T\etgm-465-build-20261111-r1 -CompileTimeoutSeconds 120`，外限180000ms，exit0；430源/63资源/18引用，0错73警告。候选DLL保留。
- `-File C\tests\test_version_badge.ps1 -Root C -Out T\etgm-465-badge-20261111-r1`，限120000ms，exit0，42/0，visual pending。
- 下表五模型均用`-File C\tests\test_curse_pot_presentation.ps1 -OutputDirectory T\<GUID>`，限120000ms，四负控另加表内`-Mutation`及`-ExpectRegression`。

| 名称/主日志后缀 | Mutation | r1输出GUID | r2输出GUID |
|---|---|---|---|
| current | 无 | 4e9678c3-3d73-4504-a7a8-48e5f8249e26 | c76a9917-cbad-4fa7-82e1-06501bc95a89 |
| no-receive | omit-host-receive-branch | 95253322-3e11-491b-9d4b-8859b8c61e58 | c5aeadd0-4519-494e-afd5-8dd049f774f0 |
| idle-restart | native-idle-restart | 123d1696-44be-4fa1-9674-9b9412286eee | 83a27aa3-b6ab-42f9-9370-3c900f1c1200 |
| no-break-drop | omit-break-drop | 286c8080-a7a1-4665-b7b8-0ce9a73b0456 | 0d01e9e5-3855-4372-8b75-52811a714342 |
| shared-ledger | shared-report-ledger | 0720ff1d-5e2d-4d12-bbae-70b6af8fc288 | ac871445-cd2e-4630-9635-97ef596425ea |

主日志：`C\build\issue465-{后缀}-r1.log`，full/badge后缀为build/badge。各GUID保`result.json`与其中原compileDiagnostics；主log另保原输出。

**r1五模型全部失败在编译，不能算负控检出：** 顶层exit1、compileExit1、testExit=-1（未执行）、checks0/failures=null/failedCases=[]、outcome=UNVERIFIABLE。唯一实际CS0103：生成`EnvironmentIntegrationProduct.cs(504,13)`缺`InstallMirrorShatterHooks`，omit-break-drop为502行。无普通断言FAIL，因为没有执行模型。

独立核验确认原因：runner183–190抽真实InstallEnvironmentHooks前缀会带入镜子安装调用；编译名单无镜子实现，fixture仅有Fireplace/Kickable/Crest安装空桩。修复仅在fixture同组加`private void InstallMirrorShatterHooks(Harmony harmony) { }`，不删真实CursePot/MinorBreak注册或行为断言、不修改产品。五个r1输出已由入口核路径/所有权/活消费者后自清生成源，cleanup.blocker为空字符串，原失败证据保留。

## r2限定复跑

候选b58c4c0f仅复跑表中五模型，参数同r1，主日志换`-r2.log`。五项各执行一次、限120000ms、无超时：

| 项目 | 顶层exit | compile/test exit | checks/failures | outcome |
|---|---:|---|---|---|
| 正例 | 0 | 0/0 | 75/0 | PASS |
| no-receive | 0 | 0/1 | 75/27 | REGRESSION |
| idle-restart | 0 | 0/1 | 75/5 | REGRESSION |
| no-break-drop | 0 | 0/1 | 75/2 | REGRESSION |
| shared-ledger | 0 | 0/1 | 75/13 | REGRESSION |

checker逐份读全部FAIL和failedCases，数量一致，error及cleanup.blocker均为空字符串；主控亦读五份result。no-receive的27项是接收/并集/ACK/水位及楼层离线的级联；idle-restart五项是remote-only excited、连续帧不重启、禁模型DoCurse、另席兴奋和周期回声；no-break-drop仅`break.successful-minor-postfix-drops-curse-state`与`break.successful-minor-postfix-drops-corresponding-kind13-reports`；shared-ledger13项涉及专用账本、待到Break IsNew、重试及清理级联。完整红名保存在各result与原日志，**27/13不是独立产品缺陷数**。

入口不核精确红集，fixture会把异常转FAIL；本次归因依赖checker实读的全部具体断言，而非任意非零退出。src与runner自r1未变，full/badge保为r1原执行，不冒称重新执行。r1五项编译失败不改写。

## 独立静态与未验边界

- 产品verifier完成11调用/5源：原生名单非空放行Update/DoCurse；名单空且其他owner占用才跳过原Update并只播excited。kind13报告用独立`Dictionary<Peer,TransactionLedger>`，不推进旧environmentLedger。实际IsBroken后Drop状态/待发，Tick按CoopSlotConnected清断线位，换层保镜子清理且清新表和旧pending。未发现本范围具体缺陷；未核CoopSlotConnected/断线调用完整链。
- 缺Mirror安装桩已独立确认，补桩方案仅补模型边界；不证明Mirror安装。产品verifier最终复用既有静态及checker交接确认有限整合证据，不新增读取/执行；未亲读r2日志。测试verifier已有静态边界保留，其最后汇总曾因API402中断，未冒称返回通过；产品verifier的最终汇总已在恢复后完成。
- 保原生触发器/完整线上队列、真实+1 Curse、Unity/Harmony/Animator、圆环影子及双端帧相位缺证；没有实机、Steam、WINDOW、部署或发行。N/T不适用。

## 清理

r1/r2共十组入口均已自清生成源及EXE，cleanup.blocker空，保result及主日志，full当前DLL保留。旧抓手掌模型源/EXE/依赖副本已清，旧锤full DLL由PR733基线替代后退役；原result/日志保留。既有旧拒绝目录及local不触碰，不以清理降低验收条件。
