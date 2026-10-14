# 四个 DSH 的主审独立记录

## 2026-10-15：g46/g47 原生结果与 #23 用户反馈

基线b68348831dc9077cbdf8c33dc359fb39f61c45ce。g46正常PrivateCompile/
RetainCandidate编译通过，386实际输入核同，Temp3952521B即时清零；
活跃候选3895296B/SHA256 950E043340AAC5FBCE529CA55B99FC7CF7BC5580FFF945A959519949373591D5，
与438398B构建result同存local/issue4-20261015-003916295-15cb5ff1，总4333694B。

g47运行前#17评论1012，结果/清理1016。00:42:52至00:45:59，
指定PS7.6.5、原生Unity2017.4.27f1/Direct3D11/default multithreaded，
四端不同角色、Combat两层请求、product时钟/native相机/Unity截图。
实际runner和外层exit1：各端清4房，A倒地，B/C/D的recoveryOwner=true/
overridden=true被正常伤害门拒绝，0楼层完成/0Boss/0换层。
godMode/fixtureWarps/directFloorLoads均false或0；外层failure=null不是内层PASS。
原exec59137终态确认，四GAME disposed、finalization无失败，无遗留EtG/捕获/转储/csc；
faultCheckCompleted=true/error空，无WINDOWS_FAULT失败标签。
四端DLL与g46一致、夹具26AB3D257C27BEE75825C9431740112027F8D8328F7B93D65DF9EAB0E2B8E5E8一致。
60输入副本匹配manifest，59原输入匹配当前盘，另1为生成network-plan；
386构建输入和冻结客户端核同。五项正式文件不变，正式插件仍0305E2F2…696293。
存档内容changed=[]，新增12/缺失8/元数据3项均在Unity Analytics；保留原失败标签，
不自动恢复、不宣称隔离。70文件16089684B正式存档备份仍有回退用途。

用户新报[#23弹幕跳变](issue23-projectile-motion-20261015.md)成为当前优先项。
g47固定范围清理计划97FC3C1D62B0D8FEFCE5ECED8D4C215C5507A630AFE1B0A7D9ECB6CB53CF9349，
一次删除450可再生单文件67916038B，710文件83125533B -> 260文件15209495B。
逐项确认删除不存在、全部保留哈希未变；未删目录、存档、配置或local，旧BLOCKED未重试。
结果09DBD7BA25FC934E743F4F59B9E8873F6D32B83EB83ECC6ECD38BB5631D70F2E；
控制台OrderedDictionary投影的null字段已从实际JSON/磁盘核正，不重试删除。
保留107弹丸样本、12截图、时序/失败证据及配置/恢复状态，支持#23逐帧诊断；
不将本轮随机截图或源码线索当根因/修复证明，#17和完整Goal均保持开放。

## 2026-10-15：g45 既有全量构建复核与实机授权

从会话01a13abb-1899-7b41-8952-29fc455b361f接续，基线
df9b7e72393a3aeeb2ed372ee786f850e5a067f6，#17评论1003/1004为运行前，
1005为本会话独立核验。原会话最后编译已完成，compiler/wrapper退出0，
没有仍需等待的编译进程；本会话未重复编译。

正常PrivateCompile，非PlanOnly/非Synthetic，301源码7999122B、63PNG、17引用。
compiler23828于00:22:25.2285425+08:00启动，EXITED/exit0/drained=true；
错误诊断0，未统计warning，不写0警告。候选3895296B，
SHA256 D21FECEC70325ED3F64FDD9E5CB7F809A727FD4BD5B0FAD61A4EDC255B9E7384。

#1003预登记shell是外层WindowsApps PS7.6.7，301360B/
FA2C8BB1E35CDD62AD15CD06A1D8F2C5961E9725A9BFA1E7CFD2C322F49E9619；
实际显式子进程为指定cache路径PS7.6.5，301368B/
362A356CE7F0940EC74F73A8FC2C990A2CC24A38A11C90BBD8ECA947110AD139。
前/后/fence的实际shell及其余385输入与当前盘全部核同；
仅其余385项与预登记完全一致，不把预登记差异静默归一或改写历史result。

输出`local/issue4-20261015-002224744-80748bff/result.json`为438111B，
SHA256 A264FBC521689FC56E8A90D0FE690CB8F1DEBE48BDFA18D475A60C166D425D40。
原runner即时删除Temp/issue4-candidate-build-94bf416569d345a2b10fd7228bef7646，
4文件3952521B到0B；本会话只读确认根不存在，local仅上述结果438111B未变，
候选DLL未保留，没有新增删除或旧BLOCKED重试。共享build DLL/RSP及正式插件与#1003核同。
本结果只证明全量编译，尚未实机运行。

用户随后授予本项目所有Issue及后续会话按需实机的长期授权，原话及边界见
[实机测试授权](NATIVE_TEST_AUTHORIZATION.md)。旧禁止游戏/Unity/Wwise及逐轮申请限制
不再生效；备份/审计、存档豁免、进程归属和即时清理保持。下一步生成活跃私有候选，
核当前多端原生运行，再推进#17反射实际场景及早prefix/容量/终止。
不重开A/K2，不以构建或启动成功接受完整A线或玩家可见Goal。

## 2026-10-15：g44原16父形状与调用栈平衡通过

基线d63dbb9025f87c493f641454421ff5c214931cde；#17评论996运行前、998结果，
完整78输入沿#982重核，未改源码/测试/runner。ReviewParentShapes，无ExpectFailure。
完整16/0，compiler=0/fixture=0/runner=0，原15项逐条PASS，g39第16项在原断言下通过。
真实after-owner晚finalizer：count1/outerCalls0/innerCalls1/finalizerCalls1，
removed0/postprocessed0，取消外层不再借内层成功；并通过完整卸载后的空调用栈断言。
元数据、安装、卸载及owner零残留成立，无capture异常；不改写g39/g40失败记录。

输出`local/issue17-parent-shapes-20261015-g44-resume`，115记录/78唯一路径独立核同。
真实Start/Complete同runId1ec8fe3f-52a2-45b3-8bf0-778d1c3a3a12/PASS，
16:11:34.8061839Z至16:11:37.7949927Z；开始/生成物/producer/recorder身份一致。
runner3880已退出，祖先无reparse、无可见消费者，不借用client有界PID/EOF证明。
8文件501329B到501329B、0删除，464559B生成物清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，
其余36770B为必要结果/输入/成员跨度/最小日志/真实回执，未Prepare/Apply或绕过。
result10655B/235FD707548E5D93119BDC1478FDEC0622E6B953A0BB231714B6FB9021F1F41B，
test.log4301B/D2A24F38FC75F6DC4F3087DCA4090F1B9689DEE07372A0BC79C9B2524278880D；
完整16项和8输出身份见#998。g41至g44完成当前源码有界顺序复核；
当前全量构建、更早第三方prefix重入、容量/终止及原生终验仍待覆盖，
不外推完整A线或玩家可见Goal完成，无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-15：g43当前原3退休反例逐字核同

基线de76d4693bc169cb9a3cdbc7fece8ff908ad4c18，#17评论991运行前、993结果，
完整78输入沿#982重核；未改源码/测试/runner，ReviewRetirement/ExpectFailure。
231/3、228 PASS，三条失败与g37逐字同序；已修客户端等待授权项唯一PASS。
compiler=0/fixture=1/runner=0，result与真实完成回执均FAIL，不称业务全绿。
输出`local/issue17-retirement-20261015-g43-resume`；
113记录/78唯一路径独立核同，真实Start/Complete同runId
0df0edc5-442c-4ec9-b742-ec2c641b0b49，16:07:15.8566909Z至16:07:18.8505936Z。
开始/生成物/producer/recorder身份一致，无capture异常，runner31036已退出，
祖先无reparse、无可见消费者，不借用client有界围栏。
8文件473587B到473587B、0删除；433327B生成物清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，
其余40260B为必要记录，无Prepare/Apply、改名、移位或旧BLOCKED重试。
result6683B/34D5086ABA88B498B84CD87D7F04DC9A68511E9AF73E14059AF5CFAB42AD08FA，
全部输出身份和三失败原文见#993。下一步原16父形状及栈平衡；
当前47/0、225/0及原3反例不外推g39或完整Goal完成，无游戏/Unity/Wwise/部署。

## 2026-10-15：g42同单prefix源码正常native225/0

基线d2abd55002bdf32e718980c515454a7bb5d48c02，#17评论986运行前、988结果，
78输入完整身份见#982；未改源码/测试/runner，正常BUSINESS225/0，225 PASS。
compiler=0/fixture=0/runner=0，无capture异常；CLR/Harmony及Unity/原生body替身。
输出`local/issue17-native-20261015-g42-resume`，113记录/78唯一路径独立核同；
35直接输入另与运行前依赖联合核验，不能借用client有界PID/EOF证明。
真实Start/Complete同runId0720dbda-4230-4e10-b8c7-330bf53d8459/PASS，
16:02:50.6405765Z至16:02:53.5224698Z；开始/生成物/producer/recorder身份一致，
runner28940已退出，祖先无reparse、无可见消费者。
8文件472453B到472453B，0删除；CS/exe433327B清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，
其余39126B为必要结果/输入/成员跨度/最小日志/真实回执，未Prepare/Apply或绕过。
result6139B/91C6C9B170060D848986CEE4B2803DDE5D9A42C94F2A7967D9FAD26B4D8E3C60，
全部输出见#988。下一步当前原3反例，再原16父形状及栈平衡，g39仍未销账。
完整Goal开放，无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-14：g41单prefix与早finalizer候选47/0

基线0c1b7984e5ed07cfbe1d1df5cf00c12a08ff3f86；#17评论980范围、982输入、983结果。
仅Native产品调整，133430B/A87EC03A753B3B50FB98FDA5E06F4D25D070129DA0BD1E8D4C5766CC865625CB。
额外观察prefix已移除，原权限prefix保留Priority.Last；早取消的独立记录由早finalizer
写回ref __state，晚finalizer不以栈顶回退推断身份。冻结47项及其原断言不改。
正常BUSINESS47/0，compiler=0/fixture=0/runner=0；单prefix及主授权用例恢复通过。
输出`local/issue17-client-authority-20261014-g41-resume`；
153记录/78唯一路径核同，75实际依赖与3额外只读输入匹配，所有关闭围栏完整。
真实Start/Complete同runId607e3731-9594-4382-a540-1acbabba4495/PASS，
15:57:04.6139816Z至15:57:08.2586658Z；compiler34740、fixture31448已退出且EOF完整。
Temp436150B到0B并独立确认根不存在；local四文件76504B到76504B，无CS/exe。
成功日志全文已删除，只保留身份；result57701B/2254FEF42145CD88F61D7EFADB103CC9B72F5AB2DDA7852E07D7A1917E7B3CA3。
输入及全部输出身份见#983；无需local删除，旧BLOCKED不重试。
g40失败不改写；g39父形状尚未复跑，任意更早第三方prefix重入不在本轮已证范围。
下一步同源码正常225/0、原3反例、原16父形状及栈平衡。
无游戏/Unity/Wwise/部署，A/K2不重开，完整Goal开放。

## 2026-10-14：g40正常客户端47/1，额外prefix违反冻结合同

基线dfe0abff234823040fc3f20d9bf4ee0eb3c92200；#17评论974范围、976输入、977结果。
Native候选133491B/4606BF045C2FD9652859EE07B6E64FAD4F9E247EAF8A2DD2BCCB0C76411DC43D；
ParentShapeTests45679B/A201DFE59C4657CED2555C749374B45E87A8E628780146FAE06C47C20F8E5B03，
后者只补平衡断言，本轮未执行；冻结客户端169841B/9BF77563...A164FA32未变。
输出`local/issue17-client-authority-20261014-g40-resume`，正常BUSINESS，无诊断/预期失败。
compiler=0/fixture=1/runner=1，47/1，唯一失败
`client-parent-entry-earns-one-authorized-native-execution`：
`ReflectBullet carries 2 copies of the product prefix.`。
该用例在计数处提前退出，不以其他46项PASS补造其业务结果；g39反例未复跑。

153输入记录/78唯一路径独立核同，75项实际依赖及3额外只读输入均匹配运行前身份。
真实Start/Complete同runId f368b251-34d2-4364-a2f4-3e2b74a6905e/FAIL，
15:48:18.5870634Z至15:48:22.1961895Z；开始及生成输出身份核同。
compiler30620、fixture11076已退出，EOF、源围栏、关闭及身份检查完整，无capture异常。
Temp436205B到0B，独立确认原根不存在；local六文件80017B到80017B、无CS/exe残留。
保留输入、结果、两回执、2878B失败日志及0B编译日志，均为当前最小失败证据；
未执行local删除，旧BLOCKED不重试。result57975B/54AF8FEF224D396D8BC22136C8E38DB5D5CD619A50A9A2D83454C7126F1B3C6E。
本候选失败留档，不接受、不跳后续门；下一步单prefix逐调用归属，
不改冻结断言、不换owner隐藏额外观察prefix、不改已修尾部transpiler凑绿。
无游戏/Unity/Wwise/部署，A/K2不重开，完整Goal开放。

## 2026-10-14：g39真实after-owner晚finalizer重入16/1

基线2a8ad082c575ca5389fa8c2d025064cfc31d9522；#17评论968范围、970输入、971结果。
仅ParentShapeTests新增1反例及probe，原15断言/产品/冻结47项/runner未改；
夹具45535B/FDF740C642A28E46EEF2C920221B212A25466F94CFAC732FF0E2FA6DAB01CADE。
固定PS7.6.7，ReviewParentShapes，新输出`local/issue17-parent-shapes-20261014-g39-resume`，
3.3047669秒；compiler=0/fixture=1/runner=1，16/1、原15条PASS逐条核同。
新用例以真实Harmony after=产品owner保证晚finalizer顺序，外层早prefix取消；
count1/outerCalls0/innerCalls1/finalizerCalls1，却removed1/postprocessed1。
唯一失败为`parent-shape-late-finalizer-cannot-lend-cancelled-outer-tail`：
`The cancelled outer tail borrowed a later finalizer's nested result.`，FAIL_PARENT_SHAPES。
安装/卸载完整，无capture异常，不改写g38有界15/0。

115输入记录/78唯一路径独立核同；真实Start/Complete同runId
26ff34a9-27bd-4858-b2f4-900b014e8d78，15:33:01.1395624Z至15:33:03.9949427Z/FAIL。
开始SHA及生成物核同，runner28520已退出，祖先无reparse、无可见消费者。
8文件501086B到501086B、0删除；464047B生成物清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，
其余37039B为必要记录；不借用client围栏，不Prepare/Apply、改名、移动或重试旧拒绝。
result.json10818B/8C052BDF06299371FDC54E91B6B67A1309CF3A5E1DB7989E7D2B59F841E1EC5B，
test.log4405B/8D0C696430FBC6C9AA94BB7708748A3266B7C94107F8480272490B17377A729C；
全部输出身份见#971。下一步入口绑定独立记录、逐线程栈与父scope单次消费，
补平衡检查；修后重新47/0→225/0→原3反例→16项，不靠收尾优先级假装独立。
无游戏/Unity/Wwise/部署，A/K2不重开，完整Goal开放。

## 2026-10-14：g38独立父形状原9加6全部通过

基线662568f632ef0d3dfd87df312099638f7bf4941c；#17评论963前置、965结果。
未改源码/夹具/runner，固定PS7.6.7，native runner的ReviewParentShapes，
输出`local/issue17-parent-shapes-20261014-g38-resume`，3.3325569秒；
compiler=0/fixture=0/runner=0，15/0，PASS_OFFLINE_PARENT_SHAPES_NOT_UNITY。
原9用例断言全保留；Range两授权各执行1次，总尾部3次且scalar均1f，
客户端/主机各自damage97；取消用例count2/body0/local1但remove/postprocess各1，
仅属于未取消对象。原两条业务失败在相同断言下通过，不改写g34失败回执。
新增6项早取消相邻、Sword取消、双向嵌套scope、直接嵌套及吞body异常均通过。
Cecil只读元数据、真实安装和依赖卸载完成，owner零残留，无capture异常。

115输入记录/78唯一路径独立核同；Start/Complete同runId
9d3ced13-5390-488f-a9ca-ffcb7881366e，15:24:09.8118504Z至15:24:12.6880231Z/PASS，
开始SHA及生成物核同，runner13640已退出，祖先无reparse、无可见消费者。
不借用client有界PID/EOF证明；即时清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，
8文件498483B到498483B、0删除，461999B生成物受阻，其余36484B为必要记录。
未Prepare/Apply、改名、移位或重试旧拒绝；全部15用例及8输出身份见#965。
result.json10540B/D0BAFF34491BF5D92F4767B367B911045E32C7E0EFA516D9402E57D7F0938701，
test.log4128B/3C7DE9C579782A1D2336711FB934E0C065BEBB81239493F5AF692D8875877CC2。
当前源码正常47/0→225/0→原3退休反例→父形状15/0完成有界回归；Unity生存语义、
Gun非反射工作及物理世界仍为探针，不等原生/完整A线或完整Goal。
后续继续晚finalizer重入、容量和终止等边界；无游戏/Unity/Wwise/部署，A/K2不重开。

## 2026-10-14：g37同尾部源码当前原3退休反例

基线3e7c4d7afeb5f4223ea96e5f2d167274f47444bf；#17评论958前置、960结果。
未改源码/测试/runner，固定PS7.6.7，native runner的ReviewRetirement/ExpectFailure，
新输出`local/issue17-retirement-20261014-g37-resume`，3.3853027秒。
compiler=0/fixture=1/runner=0，231/3、228 PASS，FAIL_PROPOSED_RETIREMENT_SEQUENCE；
三条失败与g31逐字同序，客户端等待授权项唯一PASS，没有恢复旧第四反例。
真实完成回执仍FAIL；预期包装退出0不代表业务通过。
110输入记录/76唯一路径独立核同，Start/Complete同runId
bccc898d-9111-4b79-a415-1abf54b236df，15:11:59.5598059Z至15:12:02.4535378Z/FAIL。
开始SHA与生成物核同；runner10380已退出，祖先无reparse、无可见消费者，
不借用client的PID/EOF围栏。8文件473075B到473075B、0删除，
432815B生成CS/exe清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，其余40260B为必要记录。
无Prepare/Apply、改名、移位或旧BLOCKED重试。
result.json6683B/E52BA7D2E7087AB5015D2DF808006F36FF8D8A2B13143EAAE41E51CFB901CFAB，
test.log12253B/305B84886F6323D2FD45E812ED3751511CA89A090400A2393C30E3E8DA8903A0。
完整失败及全部8输出身份见#960；同源码正常47/0→225/0→原3反例顺序门完成。
下一步独立父形状原9+6，仍非完整A线/Goal或原生接受，无游戏/Unity/Wwise/部署。

## 2026-10-14：g36同尾部源码正常native225/0

基线58129784348d2c65911c0df2017f36063b82df47；#17评论953前置、955结果。
未改源码/夹具/runner，固定PS7.6.7，正常native runner输出
`local/issue17-native-20261014-g36-resume`；3.4661131秒，compiler=0/fixture=0/runner=0。
225条PASS及唯一225/0摘要，PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY，无capture异常。
75依赖加35直接输入共110记录/76唯一路径独立核同，冻结客户端未动。
真实Start/Complete同runId cfeea14f-c6fc-4db3-b190-cf8cf09367ab，
15:05:57.8155888Z至15:06:00.7701194Z/PASS，开始SHA及生成物核同；
runner30588已退出，祖先无reparse、无可见消费者，不借用client的PID/EOF围栏。
8文件471941B到471941B、0删除，生成CS/exe432815B清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，
其余39126B为必要记录；没有Prepare/Apply、改名、移动或重试旧拒绝。
result.json6139B/C4D76F878A0EADEDC4B07CC00B36A1B58A55EE531F64DE9A0BF6E39CD1E5CBA2，
test.log11683B/DA06F409733C6DBD358CE66696B1ED516AE7F09D8C1E88848337B61101CABAB8；
全部输出身份见#955。g35正常47/0有效，下一步当前原3退休反例，再独立父形状原9+6。
本轮仍为CLR/Harmony/Unity替身，不是Unity/Wwise原生或完整Goal验收；无游戏或部署。

## 2026-10-14：g35逐调用尾部候选正常客户端47/0

基线09ffc6ec411b992d02d25e5e11c929a6cb4cabc1；#17评论947范围、949输入、950结果。
Native新增每次ReflectBullet自己的Invocation __state，不复用Host权限账目作完成标记；
早finalizer观察body/异常，晚finalizer向该父scope发布，早取消缺记录则清空旧结果。
Callers尾部门禁一次性读取所属scope的本调用完成记录，Range授权后处理匹配游戏1f；
已完成的ReflectTailTranspiler不改。独立ParentShapeTests保留原9用例断言并新增6对照，
本轮未编译/执行该独立profile，不能据客户端门关闭g34两条失败。

| 变更输入 | 字节 | SHA256 |
| --- | ---: | --- |
| src/EtgMultiplayerProjectileReflectionNative.cs | 132707 | 31C007C5AA6D19CF08648577342ECB4DF9B148D98206A7238C21DF6012B1A246 |
| src/EtgMultiplayerProjectileReflectionCallers.cs | 70207 | 9482B287B893F1EB285F13063E2F683BE129FFFA4C0C48C86FAA987FA629311F |
| tests/ProjectileReflectionParentShapeTests.cs | 42514 | 8E8E982661ACB86BF0CEDE674F5432770DD7CB2A14170079CDC3A365BA2CAB56 |

固定PS7.6.7，正常client runner，输出`local/issue17-client-authority-20261014-g35-resume`，
4.1946675秒，compiler=0/fixture=0/runner=0，47/0，PASS_OFFLINE_CLIENT_ARBITRATION_NOT_UNITY。
无TraceEntry/InstallOnly/ExpectFailure，冻结169841B/9BF77563...164FA32未改。
75实际输入独立核同；#949另3项native/父形状/游戏元数据仅只读核同，不冒称执行。
source/identity/进程/EOF/关闭围栏完整，csc36000和fixture27692均退出0且排空；
真实Start/Complete同runId72441666-a690-40fd-8a32-80b388df97f1，
14:59:19.6880655Z至14:59:23.3682683Z/PASS。Temp435638B到0B并独立确认根不存在。
local4文件76504B保留输入身份、结果和两回执；成功日志未复制，原2823B/
3298D1857B23632378E3AE1C65F43EF0F90154CE6257FD260B0FE7F1D09B2029只保留身份。
identity.json16958B/08E48989229BDBB0E662FB2913C5D129D3CA76EF637C8CDABCFFF7CEA6BB0B82，
result.json57701B/4BCCC0E7D362216D511D4FFB36DAD9183BCF9ADE98D31C5C1F21261B29D89796。
完整4输出和PID/EOF事实见#950，没有额外local删除或旧BLOCKED重试。
下一步同源码正常225/0、当前原3退休反例，再独立父形状；无Unity/Wwise/游戏/部署。
原A/K2不重开，完整Goal开放，本轮源码及尚未运行的新夹具仅按此验收边界归档。

## 2026-10-14：g34真实业务接线与完整父形状9/2

基线374b0c62487f4d3cbb3c2950e15df540df508c0c；#17评论941范围、943当前输入、944结果。
只改ParentShapeTests：两个LeasePair分别给H/C绑定真实业务处理器，产品owner
先卸载Finalizer再UnpatchSelf，最后Require零残留。原9用例断言、产品和冻结47项不改。
夹具31947B/CDF32EFE27BA1F045A77768EB5D670844E5F093EB38E571DD8996EA29429060E。
固定PS7.6.7，native runner新输出`local/issue17-parent-shapes-20261014-g34-resume`，
ReviewParentShapes，3.3500506秒；compiler=0/fixture=1/runner=1，FAIL_PARENT_SHAPES，
完整摘要9/2、7 PASS/2 FAIL。metadataVerified/installCompleted/unpatchCompleted均true，
没有capture异常，不改写g33或历史安装异常。

Range与Sword各2账户grant/consumed/bodyCompleted/confirmed=true，applied=2，
两端inbox均0。Range次数正确，但原参数/最终伤害断言失败；Sword两投影slash=73，
outside工作和hit各1次，原批量用例通过。取消用例仍count2/body0/local1/remove2/postprocess2。
本轮两条完整失败：

- `FAIL parent-shape-range-client-batch-grants-own-complete-tails: System.InvalidOperationException: Granted range tails or host adoption changed the shipped scalar/final damage.`
- `FAIL parent-shape-range-cancelled-body-cannot-borrow-next-tail: System.InvalidOperationException: A cancelled reflection borrowed a tail from its neighbour.`

78绑定输入加37直接输入共115条/78唯一路径独立核同。真实Start/Complete同runId
50eaf6b8-bd4a-4357-8b5d-37d7adf52e84，14:35:16.5533839Z至14:35:19.4305212Z/FAIL，
开始SHA、producer/recorder及两生成物核同；runner27876已退出，祖先无reparse、无可见消费者。
result.json10873B/2521CC8AEA7304796F6774279075B2CD0F178319D3E23DBC29C402B142BB6722，
test.log3951B/F4BD1D65864BE90D8FA98FDA379A613E8647432187BE0634EB1FFFC7BAE4324E；
完整8输出身份见#944。即时清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，
490959B到490959B、0删除；生成CS/exe454319B受阻，其余36640B为必要轻量证据。
未Prepare/Apply、改名、移动或重试旧BLOCKED，不将进程扫描当排他句柄证明。
下一步限定产品逐调用尾部和Range参数，并补正常/取消/嵌套对照，再按固定顺序复核。
无游戏/Unity/Wwise/部署，不重开A/K2，完整Goal开放。

## 2026-10-14：g33账户和卸载阶段的独立取证

基线3fa01b07473b33cde263bd0967a2bfaae0e18ac5；#17评论937运行前78输入、938结果。
仅ParentShapeTests增加只读状态/阶段，native runner在摘要验证前保全原文并独立解析
metadataVerified/installCompleted/unpatchCompleted；产品、冻结47项和原9项断言不改。
固定PS7.6.7，`-NoProfile -File tests/test_projectile_reflection_native.ps1
-Out local/issue17-parent-shapes-20261014-g33-resume -ReviewParentShapes`。
3.3787346秒，compiler=0/fixture=70/runner=1，FAIL_EXECUTION_OR_VALIDATION；
6条PASS、原3条FAIL后缺完整摘要，checks=null，不写成完整9/3或业务通过。

Range/Sword各2 pending、2 forwarded、0 rejected；settle后hostInbox=2/clientInbox=0，
所有grant/consumed/bodyCompleted/scopeCompleted=false，尚未进入已授权尾部。
取消用例count=2/cancelledCalls=0/localCalls=1，却removed=2/postprocessed=2。
INSTALL_DONE及UNPATCH_CANCEL_DONE存在，只有UNPATCH_PRODUCT_BEGIN、没有DONE。
完整4层capture前三层HarmonyException/IL Compile Error，末层System.Exception/
`Parameter __runOriginal does not contain a valid index`；确认在产品卸载阶段，
不是历史安装异常重现。具体异常targetType/method/tailName仍unknown，不补猜测。
metadataVerified/installCompleted=true，unpatchCompleted=false；原文保存在parentShapes.raw。

| 本轮两测试输入 | 字节 | SHA256 |
| --- | ---: | --- |
| tests/ProjectileReflectionParentShapeTests.cs | 31053 | CA4932A9252849B5DBBB606B70BE79D7EBA761D2B0C819B2225ED74951FFE3DD |
| tests/test_projectile_reflection_native.ps1 | 29090 | ADF073FF12DB2FCD496B85E774783F5ADBFEFB26B72E1805CFD734E271855374 |

当前78输入与runner37直接输入共115条/78唯一路径独立核同，未改旧环境清单。
真实Start/Complete同runId e59d9d71-81f9-488e-8158-8e5d572f2f4f，
14:19:58.1163622Z至14:20:00.9562257Z/FAIL；开始SHA及生成文件身份核同。
result.json为12414B/3BB51571C07C61549E56171CDCE0A51CFF659AF03D658F8DD9DDC4B58AF83427，
test.log为4467B/96127BE4EB3A24121C4E6F461E8EE3B17C053B6444B6F63B51E90A1DA5EB3226。
全部8文件身份见#938；runner11804已退出，祖先无reparse、无可见运行消费者。
即时清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，492504B到492504B、0删除；
生成CS/exe453807B受阻，其余38697B保留结果、输入、阶段异常和真实回执。
没有Prepare/Apply、改名、搬移或绕过，不把进程扫描当排他句柄证明。
下一步核对并修正LeasePair的业务处理器接线及既有Finalizer优先卸载顺序，
再验证实际授权尾部，不把静态0f线索当两个批量失败的已证根因。
无游戏/Unity/Wwise或部署；A/K2不重开，完整Goal开放。

## 2026-10-14：接管 g32 失败 WIP 与环境身份差异

从指定Codex会话`01a135a4-ef82-78d0-ab37-1f11094644c3`恢复任务，
已读取原提示词、后续实时#17/#4/#8评论、开放Issue/里程碑/提交及origin/main当前文档。
接管HEAD=origin/main=`ff8bbccfbf77ef0277593e08b4adba2b7cf72340`，索引为空；
当前g32四测试、四文档未提交，其余无关WIP不纳入。#17评论932登记本次范围。

对#931八输出独立重算字节/SHA256全部一致，共483637B；结果仍FAIL、fixture70、
runner1、checks=null，三失败和四层异常不改写。冻结客户端169841B/
9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32不变。
对#930的78个输入复核，38项（含仓库源码/测试、游戏与Harmony依赖）核同；
40项Windows .NET编译器/框架文件不同，不声称历史身份在当前机器仍完整可重放。
具体新旧40项身份已写入#932；原因/变化时点未经证明，不推测系统更新。

| 当前环境代表输入 | 字节 | SHA256 |
| --- | ---: | --- |
| C:/WINDOWS/Microsoft.NET/Framework64/v4.0.30319/csc.exe | 2569576 | ECA02E6B15CDE93009A59A3D129D5A77FB5008F2E1CF62CF573B6737C747ECC3 |
| C:/WINDOWS/Microsoft.NET/Framework64/v4.0.30319/mscorlib.dll | 5495096 | 94715F6991E2B9DC7481532C05AA99E74A5FFF4EE147BE541BCA27F99E003FC7 |

当前固定PowerShell入口实测7.6.7，禁Profile；新测试重新绑定实际输入。
先提交四测试及四文档作为未接受检查点，再补实际账户/尾部和卸载证据。
没有运行旧g32、补录或删除；新增测试输出0B到0B，既有483637B保持，
清理仍BLOCKED_ACTIVE_ISSUE17_EXCLUDED，无Prepare/Apply或绕过。
本次静态diff检查及仓库检查通过。原A/K2不重开，主审直接继续，完整目标未完成。

## 2026-10-14：g32真实父形状门与三失败、卸载异常

基线ff8bbccfbf77ef0277593e08b4adba2b7cf72340；#17评论929范围、930运行前78输入、931结果。
本轮仅四个测试文件：新增独立REFLECTION_PARENT_SHAPES配置、Cecil只读游戏签名和尾部形状门、
CLR反射切片及9个用例、native runner独立ReviewParentShapes模式。默认兼容方法体不变，
冻结客户端169841B/9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32核同。
Unity生存语义、集合存储、Gun的blank/伤害/可破坏物等仍是明确探针，不称全游戏方法复现。

| 本轮输入 | 字节 | SHA256 |
| --- | ---: | --- |
| tests/ProjectileReflectionCallerTests.cs | 61939 | 8135BB36D723117A2854DD50C5FBB9A4A8F0267D5D03532F0AC6D354E2CA84FF |
| tests/ProjectileReflectionNativeTests.cs | 51522 | 1A534A59486962647D684A43AC121455F4DCE6646F9DE34AEEE0A2B00DFE87AB |
| tests/ProjectileReflectionParentShapeTests.cs | 27734 | 87ABD8B478E995B4D6D45BF6DDECB23657A5E04C9DC9ED20FDB0B35029A868DB |
| tests/test_projectile_reflection_native.ps1 | 28497 | DD0336BB4CF23E5F65F1F054FE1FEF6EF9446875C3AA16DF42D6CDDF134BF7F0 |
| ../EtG_Data/Managed/Assembly-CSharp.dll | 7888896 | C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3 |

产品未改：Callers70996B/4B2AF2F2F32A5A7946E210ABCE4959F6A93E22B7A846335162F36D427C5192B7，
Native130863B/76E4AA5ED2A8DA48351FF3F2D01CC54E76BD3B706176724C1AE1CA612179A02B。
固定PS7 `-NoProfile -File tests/test_projectile_reflection_native.ps1`，当前src，
`-Out local/issue17-parent-shapes-main-20261014-g32-main-791120cf -ReviewParentShapes`。
3.2149902秒，compiler=0/fixture=70/runner=1，FAIL_EXECUTION_OR_VALIDATION，checks=null。
元数据真实标记`PARENT_SHAPE_METADATA=VERIFIED RANGE_REFLECT=175 RANGE_REMOVE=214 RANGE_POST=232 GUN_REFLECT=305 GUN_SLASH=313`，
两个父方法均有真实产品TailTranspiler。观察到6 PASS、以下3 FAIL，然后卸载抛异常，没有完整套件摘要：

- `FAIL parent-shape-range-client-batch-grants-own-complete-tails: System.InvalidOperationException: Granted range bodies and tails did not execute exactly once per shot.`
- `FAIL parent-shape-gun-client-batch-does-not-replay-outside-work: System.InvalidOperationException: Granted sword tails were missing or replayed the whole parent.`
- `FAIL parent-shape-range-cancelled-body-cannot-borrow-next-tail: System.InvalidOperationException: A cancelled reflection borrowed a tail from its neighbour.`

4层异常capture完整、truncated=false：前三层`HarmonyLib.HarmonyException`/
`IL Compile Error (unknown location)`，末层`System.Exception`/
`Parameter __runOriginal does not contain a valid index`。targetType/method/tailName缺直接证据仍unknown。
runner错误`Missing, ambiguous or mixed parent-shape review evidence.`不覆盖原capture。
metadataVerified=false是未到摘要分支的初值，raw已经证明元数据门执行，下一轮修正独立事实的记录时机。
不是历史InvalidOperationException重现；先补阶段/账户状态取证，不根据0f静态线索直接判定唯一根因。

37直接输入与#930实际78输入清单共115记录/78唯一路径逐条核同。
#930预计112是37+75口径，实际检查含新增3条独立输入，不改g29原始identity。
输出根`local/issue17-parent-shapes-main-20261014-g32-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| inputs.json | 9087 | 6C80189C890700A9D883A1C8ED947AADA5E87F572EFE1CF0AC0AB7D46E1EB4DE |
| result.json | 9008 | AFD06162BC2573E6FE4D33AE7BF074B4B5A2DF0CA1310DCB593F5E64A430B0AD |
| test.log | 1506 | 294D1255C1975816D5FC91AEDBDC291200F76D345B4C6C9EBB6DA6FF91E9F340 |
| spans.json | 10460 | DE0B8E6146CCD90B0FA0E7AF417F7E91794F9E192F278E0AEABADEEC40D83DC7 |
| run-start.json | 871 | D71F54F53F0B70EDCB1465FE3411DC52BA80A7F64481ED0A11148E4C6E87ECBE |
| run-completed.json | 1458 | C5F35C462697949699DEF8BB283A4903CD1947A38E0A80F594C7157D36A0FC07 |
| ReflectionNativeProductMembers.cs | 25263 | 2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0 |
| projectile-reflection-native.exe | 425984 | 352EBB6B65F1AE2832061A8481112415B20A3A7ED11082469AB2862D12BB3C2F |

真实Start/Complete：042ee905-79c6-48cf-8217-96201fc46315，
2026-10-14T10:51:45.7520024Z至10:51:48.4802697Z/FAIL，start SHA绑定核同。
runner35032/start10:51:45.3778352Z已退出，范围无可见消费者、祖先无reparse；
不借用client有界PID/EOF围栏。即时清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED，
8文件483637B到483637B，删除0；临时CS/exe451247B仍在，其余6文件32390B为活跃证据。
没有compile.log、Prepare/Apply、改名、移动或绕过；无游戏/Unity/Wwise/部署。
下一步定位实际失败，不能删卸载、改旧断言或缩小完整Goal。A/K2不重开。

## 2026-10-14：g31当前原3退休反例精确匹配

基线9cebb3cbc428a5dc872979e22721997b5a4d307e，#17评论924前置、925结果。
本轮未改源码、夹具、runner或断言。固定PS7，
`-NoProfile -File tests/test_projectile_reflection_native.ps1`，当前src，
`-Out local/issue17-retirement-main-20261014-g31-main-791120cf -ReviewRetirement -ExpectFailure`。
3.2614548秒，compiler=0/fixture=1/runner=0，FAIL_PROPOSED_RETIREMENT_SEQUENCE，
231项/3条FAIL/228条PASS；唯一摘要为
`REFLECTION_NATIVE_CHECKS=231 FAIL=3 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`。
`PASS review-require-client-execution-waits-for-grant`出现一次，没有第4条失败。
runner0只证明下列原3反例精确匹配，fixture1/result FAIL/完成回执FAIL均保留：

- `FAIL review-require-registered-host-stopped: Network removal left the old native object active: updates=1, projectileEnabled=True, bodyEnabled=True.`
- `FAIL review-require-retired-endpoint-gate-stays-closed: Closed endpoint was forgotten by the native Update gate: allowed=True, updates=1.`
- `FAIL review-require-retired-object-cannot-register-again: The same live enemy-owned object acquired another world id: old=1, new=2, births=2.`

35直接输入和g29的75完整依赖基线共110条记录/76唯一路径逐条独立核同，无漂移。
g29持久identity.json为16959B/
A6AD1D17D50C2A9ADDC6CD6D6B99EAC4D2E2BE163754F8FE2F3F7168A230AF0C，原清单未改。
冻结客户端未动。输出根`local/issue17-retirement-main-20261014-g31-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| inputs.json | 8610 | 89454B76E18329AD9A1D35786701F544E4CB84B0CC08A2E5414059BD4F6E316E |
| result.json | 6719 | 80702613A535D558CD9EA4094FDF0C3A9876C6EE36762AA308C2CEDAC09FE13F |
| test.log | 12253 | 305B84886F6323D2FD45E812ED3751511CA89A090400A2393C30E3E8DA8903A0 |
| spans.json | 10460 | DE0B8E6146CCD90B0FA0E7AF417F7E91794F9E192F278E0AEABADEEC40D83DC7 |
| run-start.json | 867 | BBEFB2EFD38E6CF7FE69348DC315F2F8F5F8F047A020D337F9CE8131C97A8DBA |
| run-completed.json | 1445 | B5891E755DC3E116FE99AA862FAB910B23B4B57C01BBB1036380C8DCCA477617 |
| ReflectionNativeProductMembers.cs | 25263 | 2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0 |
| projectile-reflection-native.exe | 407040 | D97D9619A9E61FB3BCCAC35CDE2A696BBE09616096FF831F4759E8DAE0FFEB27 |

真实Start/Complete同runId0a680a32-5112-4429-a437-2fd7af12d40e，
10:32:20.6849298Z至10:32:23.5146976Z/FAIL，开始回执SHA绑定核同。
runner3136/start10:32:20.3232106Z已退出，范围无可见消费者、祖先无reparse；
不借用client有界PID/EOF证明，不将进程扫描当排他文件句柄证明。
清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED：8文件472657B前后不变、删除0，
临时CS25263B/exe407040B共432303B仍在；其余6文件40354B保留输入、结果、日志、
成员范围和真实回执。没有compile.log、Prepare/Apply、改名、移动或策略绕过。
本次源码顺序门47/0、225/0、当前原3反例已复核，g28传输69/0仍有效；
下一步继续Range/Gun真实夹具形状、账户容量与终止等边界，不以离线检查数替代
完整玩家可见Goal。没有Unity/Wwise、游戏或部署，A/K2不重开。

## 2026-10-14：g30同源码正常native225/0

基线4d5648d2522ca4245e64645f41e20f6a7105dd96，#17评论919前置、920结果。
本轮未改源码、夹具或runner。固定PS7、`-NoProfile -File tests/test_projectile_reflection_native.ps1`，
当前src，`-Out local/issue17-native-main-20261014-g30-main-791120cf`，正常BUSINESS，
无InstallOnly/ExpectFailure/ReviewRetirement。3.2091913秒，compiler=0/fixture=0/runner=0，
PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY，225条PASS/0条FAIL，唯一摘要为
`REFLECTION_NATIVE_CHECKS=225 FAIL=0 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`。
本轮无CAPTURE异常；真实Harmony安装与调用仍在CLR/Unity替身边界内，不是原生实机验收。

35直接输入及g29持久75依赖清单共110条记录/76唯一路径逐条独立核同，无漂移。
g29的identity.json为16959B/
A6AD1D17D50C2A9ADDC6CD6D6B99EAC4D2E2BE163754F8FE2F3F7168A230AF0C，未修改原清单。
冻结客户端身份保持不变。输出根`local/issue17-native-main-20261014-g30-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| inputs.json | 8610 | 89454B76E18329AD9A1D35786701F544E4CB84B0CC08A2E5414059BD4F6E316E |
| result.json | 6175 | D572A6C5DDFB1DE58C1C1BBABEE6355C2D57C51EA4B51FA73C9963D1132BBAC0 |
| test.log | 11683 | DA06F409733C6DBD358CE66696B1ED516AE7F09D8C1E88848337B61101CABAB8 |
| spans.json | 10460 | DE0B8E6146CCD90B0FA0E7AF417F7E91794F9E192F278E0AEABADEEC40D83DC7 |
| run-start.json | 864 | 44D893F6B49F955AA7C7C78EFE3E89A44714EE5F02A1F75807DE885CF0766940 |
| run-completed.json | 1430 | CBA6722A82C2A7BF1413271998472E755836087BBC70A6AF4E948C01E120F074 |
| ReflectionNativeProductMembers.cs | 25263 | 2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0 |
| projectile-reflection-native.exe | 407040 | F99295D08BD066BDDB03DE05B39BF3977D6E40768C52E1072FB609A6B27F3F92 |

真实Start/Complete同runIdf78c793e-d687-4fd3-b391-caec4e50e5bc，
10:26:12.8871907Z至10:26:15.6730541Z/PASS，开始回执SHA绑定核同。
runner21804/start10:26:12.5281887Z已退出，范围无可见消费者，祖先无reparse；
不借用client runner的有界PID/EOF证明，不将进程扫描当排他文件句柄证明。
清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED：8文件471525B前后未变、删除0，
临时CS25263B/exe407040B共432303B仍在；其余6文件39222B保留结果、输入、
日志、成员范围和真实回执。没有compile.log、Prepare/Apply、改名、移动或策略绕过。
下一步同源码当前原3退休反例，再剩余A线边界。不部署或执行Unity/Wwise/游戏，
不以正常47/0与225/0关闭#17或完整玩家可见同步Goal。

## 2026-10-14：g29新传输源码正常客户端47/0

基线939cac6f12e28cb80ba79a24bc7ebc39e2014ace，#17评论914前置、915结果。
本轮未改源码、夹具或runner。固定PS7、`-NoProfile -File tests/test_projectile_reflection_client_authority.ps1`，
当前src，`-Out local/issue17-client-main-20261014-g29-main-791120cf`，正常BUSINESS，
无TraceEntry/InstallOnly/ExpectFailure。3.9843655秒，compiler=0/fixture=0/runner=0，
PASS_OFFLINE_CLIENT_ARBITRATION_NOT_UNITY，checks47/failures=[]。
冻结客户端169841B/9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32未改。
75输入/75唯一路径逐条独立核同；sourceFenceIntact/processesExited/identityVerified/
finalizedClean均true，closingErrors=[]，编译及夹具EOF、日志回读均有界且完整。

输出根`local/issue17-client-main-20261014-g29-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 57704 | EE24C99F4E14297AD30D38C92C7188C1101D5096929D910D692C5E6B184E451C |
| identity.json | 16959 | A6AD1D17D50C2A9ADDC6CD6D6B99EAC4D2E2BE163754F8FE2F3F7168A230AF0C |
| run-start.json | 828 | 8CCD98C4B42BF3D6E98A72F591539B06B86EC2EDF25E5897AFDDDFA0EFFF14FF |
| run-completed.json | 1023 | 3C303FEC91FF96610AB224A364487B2B422B23A5750210D2697FE2FDC408D5E8 |

真实Start/Complete同runId325058c1-18bb-41a1-a4aa-32ada413e2a2，
10:21:34.5572475Z至10:21:38.1041863Z/PASS，开始回执SHA绑定核同。
runner18592/start10:21:34.1890991Z、compiler21956/start10:21:36.7901891Z、
fixture20776/start10:21:37.0115314Z均独立确认已退出。
原runner的GUID Temp
`C:\Users\17559\AppData\Local\Temp\etg-reflection-12152e3b96e24e3192647f453dcd12ff`
435126B到0B，独立Test-Path=false。exe407040B/
85E3AABE1B317DF66EC220BCAAD9A7EC3F9880BA0DC89C0F54F5C3A0BEA11217已删除；
原test.log2823B/3298D1857B23632378E3AE1C65F43EF0F90154CE6257FD260B0FE7F1D09B2029
经原runner摘要/退出码核验后依成功策略删除，不能声称全文仍保留。
local4文件76514B为结果、完整输入身份及真实回执；notProduced只表示未生成local日志副本。
没有额外local删除或Prepare/Apply。下一步同源码正常native225/0及当前原3退休反例；
没有Unity/Wwise、游戏或部署，不以正常47/0关闭A线、#17或完整Goal。

## 2026-10-14：g28正常传输69/0，缺席与拒绝分开

基线7fbc63967353fa8de069fb3d59a90f0c6fe250b1，#17评论908范围、909前置、910结果。
`src/EtgMultiplayerProjectileReflectionTransport.cs`新增6行：业务消息在两个业务处理器
都缺席时保留原队首；存在处理器后的明确拒绝仍是终态，不改变Grant预消费、
共享8入站/8发送预算或Snapshot/LeaseQuery背压保留。文件27732B，
SHA256为71CD2335BD14A97BBD2869404653505C72F23FD1A281EA93AB00AE1680970659。
`tests/ProjectileReflectionTransportTests.cs`仅新增3项，54667B，
SHA256为02876260DAE949BA8EA57F2EFD5FCBF258DBEF596F4FAE916E221B13887B9343。

固定PS7、`-NoProfile -File tests/test_projectile_reflection_transport.ps1`，当前src，
`-Out local/issue17-transport-main-20261014-g28-main-791120cf`，无ExpectFailure。
3.59966秒，compiler=0/fixture=0/runner=0，PASS_OFFLINE_WORLD_TRANSPORT_NOT_NATIVE，
69检查/0失败，69条PASS；原g27全部66个用例名在本轮PASS中逐项存在。
新增三项为`transport-business-waits-for-handler-registration`、
`transport-business-refusal-is-terminal`、`transport-handler-removal-retains-next-grant`。
前两项分别遍历六类业务消息，第三项验证回调移除消费者后下一Grant仍保留。
唯一摘要为`REFLECTION_TRANSPORT_CHECKS=69 FAIL=0 WORLD_ENVELOPE=1 PARENT_DISPATCH=0 UNITY=0 NETWORK=0 NATIVE_REFLECTION=0`；
7项AST接线检查不代表父dispatcher实跑，Unity时钟和物理发送等边界仍为显式替身。

22直接输入及g24持久75依赖清单按评论909明确替换传输源码这一项，共97条记录/
81唯一路径逐条核验无漂移；未修改g24原始identity.json，其SHA仍为
A80CBD2C600F45A3906650BEFA272D649593F978EB7FF6B7A98BAEEB459BF7FD。
冻结客户端169841B/9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32未改。
输出根`local/issue17-transport-main-20261014-g28-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| inputs.json | 5399 | E598247391CAA9552B3DE8CC35FB852E391C037C978DB692B55E9D4A1C94789A |
| result.json | 3528 | 946A0570512DBEC5F3C90C96BF8A01DAE25EB82F13F0E3F41BA293A23ECD91A8 |
| test.log | 3207 | 52A87B7014F133771B566460AED9F66E395C44978EFD60D9DF9F464C3D89DEEE |
| spans.json | 3968 | AA66A0E939F53C8982627838540A05F0759DA489F9B11FCA6AD0E72BAD2B5B6A |
| wiring.json | 2150 | 22BC3DF629D286E63CB9465190492DF6DD916E514912A906FC33D2071A4C2420 |
| run-start.json | 874 | 300480DE6002F2250DDB41095661CC57849AE7DDD53AB3082105D7FD0A2A1F23 |
| run-completed.json | 1449 | A50EDAA3E9D8BF5E54083A8719408DE55BE69213D568B05F813B970C2D825A82 |
| ReflectionTransportWorldMembers.cs | 17303 | EA71649C4B7FF9421103685F2E5C693DEA937115812EB45F8CA8FDDCE951205B |
| projectile-reflection-transport.exe | 135680 | E5754CA38663B706DD239C9CF0085DFB6BD7708FE2DAC6D801B4E6DBF9906A3A |

真实Start/Complete同runIdb0cda524-6dfc-459b-983b-8ff3c4a6d431，
10:16:05.6094602Z至10:16:08.8045565Z/PASS，开始回执SHA绑定核同。
runner22360/start10:16:05.2699951Z已退出，输出范围无可见消费者，祖先无reparse；
不借用client runner有界PID/EOF围栏，不将进程扫描当排他句柄证明。
清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED：9文件173558B前后不变、删除0，
临时CS/exe152983B仍在，其他7文件20575B保留结果、输入、日志、范围、接线及真实回执。
无compile.log、Prepare/Apply、改名、移动或策略绕过。
下一步新源码按47/0→225/0→当前原3退休反例复核，再继续A线剩余边界。
本轮不执行Unity/Wwise、游戏或部署，不关闭#17或完整玩家可见同步Goal。

## 2026-10-14：g27传输66/1，保留原队首消费反例

基线92b01c6a52dbe8a30f1bf234c934bc9b300b78f5，#17评论902范围、903前置、904结果。
仅`tests/test_projectile_reflection_transport.ps1`接入真实Start/Complete，
记录器加入输入清单，未修改产品、业务入口或断言。runner11237B，
SHA256为F5BFEAD2C0411EFBE8B191C090BE0CD1AEC548C612DE5D868352E1487C2798DC。
固定PS7、`-NoProfile -File tests/test_projectile_reflection_transport.ps1`，
当前src，`-Out local/issue17-transport-main-20261014-g27-main-791120cf`，无ExpectFailure。
3.7388848秒，compiler=0/fixture=1/runner=1，FAIL_EXECUTION_OR_VALIDATION，
66检查/1失败、65条PASS，7项AST接线检查不是父dispatcher实跑。
唯一摘要为`REFLECTION_TRANSPORT_CHECKS=66 FAIL=1 WORLD_ENVELOPE=1 PARENT_DISPATCH=0 UNITY=0 NETWORK=0 NATIVE_REFLECTION=0`。

唯一失败原文：`FAIL transport-snapshot-does-not-consume-executable-head: Snapshot consumer discarded an executable transaction.`。
新增`transport-grant-reentry-shares-inbox-and-send-budgets`、
`transport-nongrant-callback-cannot-reenter-tick`、
`transport-grant-exception-restores-root-tick`均PASS；不等完整传输候选接受。
静态复核该失败用例没有安装业务处理器，Grant仍被消费，下一步区分缺席与明确拒绝。
result的worldEnvelopeExecution/transportAdapterExecution仍是成功分支未到达时的默认false，
不能用来否认日志已记录的执行；不改原结果来掩饰这个报告字段边界。

22直接输入及g24保留的75完整依赖基线共97条，81唯一路径逐条独立核同。
产品及冻结客户端身份未变。输出根`local/issue17-transport-main-20261014-g27-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| inputs.json | 5399 | 7638D2A111E543944851CB290A435D18D3C160536EAB7778C061FD774A1B913A |
| result.json | 3839 | C3B1737D8D7A44BFFC0B943AD27C35F56EB9D60252C66E45DED5CF210413CB0A |
| test.log | 3111 | C43079DAE98A942B88E3F1392DD2CC2F2CCB87D67DB878440DDCD45222F0ABAB |
| spans.json | 3968 | AA66A0E939F53C8982627838540A05F0759DA489F9B11FCA6AD0E72BAD2B5B6A |
| wiring.json | 2150 | 22BC3DF629D286E63CB9465190492DF6DD916E514912A906FC33D2071A4C2420 |
| run-start.json | 873 | EC07E5415F197D84662A0251273EB1FFD09D050EE63AD19F6B559EAC9A45F516 |
| run-completed.json | 1448 | 2049C89AE62D1C9ABD7886EE534B11CB43869FA26D5019A5C60C3113E93CC531 |
| ReflectionTransportWorldMembers.cs | 17303 | EA71649C4B7FF9421103685F2E5C693DEA937115812EB45F8CA8FDDCE951205B |
| projectile-reflection-transport.exe | 131584 | A04F57519A4CB9D530EF12AA1D603609FF2B622D28BA8F571F02B8ED69723B11 |

真实Start/Complete同runIdce1fecc1-1a93-49a7-b6cf-220fd4737bfa，
09:57:29.4523113Z至09:57:32.6465429Z/FAIL；runner1092/start09:57:29.1092940Z已退出。
范围内无可见消费者、祖先无reparse；不借用client runner的有界PID/EOF围栏。
清理BLOCKED_ACTIVE_ISSUE17_EXCLUDED：9文件169675B前后未变、删除0，
临时CS17303B与exe131584B共148887B仍在；其余7文件20788B保留失败、输入、
成员范围、接线及真实回执。没有compile.log，没有Prepare/Apply、改名、移位或策略绕过。
不执行Unity/Wwise、游戏或部署；先归档本轮失败再修复，不关闭#17或完整Goal。

## 2026-10-14：g26恰好原3退休反例，保持真实FAIL

基线e8132697267c82f9f70debc7d734ecc52a3eef12，#17评论897前置、898结果。
未改源码、夹具或runner。固定PS7、`-NoProfile -File tests/test_projectile_reflection_native.ps1`，
当前src，`-Out local/issue17-retirement-main-20261014-g26-main-791120cf`，
`-ReviewRetirement -ExpectFailure`，没有InstallOnly或修复前输入。
3.2170801秒，compiler=0/fixture=1/runner=0，FAIL_PROPOSED_RETIREMENT_SEQUENCE，
231检查/3失败、228条PASS。唯一摘要为
`REFLECTION_NATIVE_CHECKS=231 FAIL=3 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`。
`PASS review-require-client-execution-waits-for-grant`明确存在，不恢复旧231/4。

三个失败及原文如下；没有第四项，也不把预期反例改写成业务PASS：

- `review-require-registered-host-stopped`：`Network removal left the old native object active: updates=1, projectileEnabled=True, bodyEnabled=True.`
- `review-require-retired-endpoint-gate-stays-closed`：`Closed endpoint was forgotten by the native Update gate: allowed=True, updates=1.`
- `review-require-retired-object-cannot-register-again`：`The same live enemy-owned object acquired another world id: old=1, new=2, births=2.`

35直接输入及g24完整75依赖基线共110条逐项独立核同，76唯一路径无变化。
冻结客户端及先前47/0、225/0的产品身份保持不变。
输出根`local/issue17-retirement-main-20261014-g26-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| inputs.json | 8610 | 26F3EC6815866425B0B4B3D682CCF5B93D221A5C5FAF33E174AD7EB4F66DBAE4 |
| result.json | 6719 | 36A6BA207C8863DCBBA3BCD52D816C4736C3E6ABD6A24B311B8F5C1C364814AF |
| test.log | 12253 | 305B84886F6323D2FD45E812ED3751511CA89A090400A2393C30E3E8DA8903A0 |
| spans.json | 10460 | DE0B8E6146CCD90B0FA0E7AF417F7E91794F9E192F278E0AEABADEEC40D83DC7 |
| run-start.json | 868 | 856600C296A29FC8C550D20FB6433B82FB2BCCF5CB6BEB4C68DF577AC2E240D3 |
| run-completed.json | 1446 | 6BCCA90098608AD8A39E34619DAEB6596CC8100CADAA305624784342360B2786 |
| ReflectionNativeProductMembers.cs | 25263 | 2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0 |
| projectile-reflection-native.exe | 407040 | CB6E53EC5CAAEDD2C6E30701BAF54AE9C2C9208D6FDC9C25C68D23A1F48690B6 |

真实Start/Complete同runId539613a0-991c-480b-aa58-f007ccb8dabe，
09:43:15.9366198Z至09:43:18.6578509Z，完成回执保留FAIL，开始SHA绑定核同。
主runner35284/start09:43:15.5911012Z已退出；输出范围无可见消费者，祖先无reparse。
不将进程扫描冒充排他句柄证明，不借用client runner的有界子进程PID/EOF围栏。

清理仍BLOCKED_ACTIVE_ISSUE17_EXCLUDED：8文件472659B前后不变、删除0，
临时CS25263B及exe407040B共432303B仍在。其余6文件40356B保留结果、日志、
输入、成员范围及真实回执；本轮没有compile.log。没有Prepare/Apply、旧策略重试、
改名、移动或替代删除方式，没有改写输入、结果或原始FAIL。

47/0→225/0→当前原3退休反例已按序完成对应离线门。下一步给既有Transport runner
补齐生成前/完成回执，再运行新增3个重入回归，并继续容量、终止和真实父方法语义审查。
不等整个A线、#17或完整玩家可见Goal验收；未运行Unity/Wwise/游戏或部署。

## 2026-10-14：g25正常native225/0，临时产物清理BLOCKED

基线27edcba022eae25d929c211709e9e6f8b0cb2cdd，#17评论892前置、893结果。
本轮未改源码、夹具或runner。固定PS7、`-NoProfile -File tests/test_projectile_reflection_native.ps1`，
当前src，`-Out local/issue17-native-main-20261014-g25-main-791120cf`，
正常BUSINESS，无InstallOnly、ExpectFailure或ReviewRetirement。
3.2537841秒，compiler=0/fixture=0/runner=0，PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY；
225条PASS、0条FAIL，唯一摘要
`REFLECTION_NATIVE_CHECKS=225 FAIL=0 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`。
补充首查时序断言随既有`lease-discovery-first-query-is-not-execution`实际通过，未改变225计数。

原runner35直接输入前后绑定；另以g24的75输入identity.json为完整编译依赖基线，
两清单110条逐项独立核同，合计76唯一路径，没有以去重隐藏冲突。
该基线16959B/A80CBD2C600F45A3906650BEFA272D649593F978EB7FF6B7A98BAEEB459BF7FD。
冻结客户端及g24通过时的产品身份未改。原native runner没有client有界子进程
PID/EOF围栏，本轮不能借用那些证据；直接同步csc/exe均实际返回0。

输出根`local/issue17-native-main-20261014-g25-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| inputs.json | 8610 | 26F3EC6815866425B0B4B3D682CCF5B93D221A5C5FAF33E174AD7EB4F66DBAE4 |
| result.json | 6175 | CD31892380C3681F9AD988D3E6163F61B5F5CAAEC9094A959EEB51B2394D8BE4 |
| test.log | 11683 | DA06F409733C6DBD358CE66696B1ED516AE7F09D8C1E88848337B61101CABAB8 |
| spans.json | 10460 | DE0B8E6146CCD90B0FA0E7AF417F7E91794F9E192F278E0AEABADEEC40D83DC7 |
| run-start.json | 864 | AC1AD35713B2895055F55B16A504AA928C01F5EA7A1FAEE5551497A3764210B5 |
| run-completed.json | 1430 | F04B12DE39BA11DB30E153A14D660B8779B40D566160477EFA73D7427838F997 |
| ReflectionNativeProductMembers.cs | 25263 | 2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0 |
| projectile-reflection-native.exe | 407040 | 214AB490DC57F9C3563671549FD213F4920EA93BCA0A638BF5C9EDF37EF94F0F |

真实Start/Complete同runId7e98e3c0-17b0-49c6-8140-2fddcbfc4af5，
09:37:16.0843129Z至09:37:18.8411585Z/PASS，开始回执SHA绑定核同。
主runner18408/start09:37:15.7380745Z已退出；按输出绝对路径无可见消费者，
祖先无reparse，但进程扫描不是完整消费者或句柄证明。

清理范围是该根的提取CS与exe，共432303B。现有`tools/prune_local_admission.ps1:89`
及`tools/prune_local_policy.json`明确排除local/issue17-*，因此清理记
BLOCKED_ACTIVE_ISSUE17_EXCLUDED。没有对已知排除范围发Prepare/Apply，没有改规则、
改名、移动或直接删除；8文件471525B前后不变，删除0。两个临时生成物仍在，
不宣称已清理，也不把策略残留作为永久保留许可。其余6文件39222B保留当前结果、
输入身份、成员范围、测试日志及真实回执；本轮未产生compile.log文件。

正常client47/0与native225/0按序通过，下一步当前套件原3退休反例，
然后新增Transport回归及其他未覆盖边界。只接受离线CLR/Harmony与协议范围，
不等Unity/Wwise/实机或完整玩家可见同步验收，没有部署，完整Goal仍开放。

## 2026-10-14：g24正常客户端47/0，第一验收门通过

基线84043c87c049527a05aa1e71043048001df9526a，#17评论887前置、888结果。
本轮只改`src/EtgMultiplayerProjectileReflectionNative.cs`，130863B/
76E4AA5ED2A8DA48351FF3F2D01CC54E76BD3B706176724C1AE1CA612179A02B。
报告跟踪显式标识为reportTracker；新调用新建账户，旧未确认报告独立保留，
确认且已有更新记录时才移除旧跟踪。客户端事务ID与每投影连续投递序号分离，
计数仅在入队成功后提交，没有修改消息格式、冻结用例或真实确认清理语义。
`tests/ProjectileReflectionClientAuthorityTests.cs`仍169841B/
9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32。

实际命令为固定PS7、`-NoProfile -File tests/test_projectile_reflection_client_authority.ps1`，
`-Source G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\src`，
`-Out G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-client-main-20261014-g24-main-791120cf`。
正常BUSINESS，无TraceEntry、InstallOnly或ExpectFailure。3.8336831秒，
compiler=0/fixture=0/runner=0，PASS_OFFLINE_CLIENT_ARBITRATION_NOT_UNITY，
checks=47/failures=[]。原runner核对唯一摘要、失败行数与fixture退出码。
75输入独立字节/SHA核同；sourceFenceIntact/processesExited/finalizedClean=true，
closingErrors=[]，EOF、日志回读及关闭围栏完整。

输出根`local/issue17-client-main-20261014-g24-main-791120cf`现存4文件：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 57704 | 8E49E51919B32A619F641F6C704FC91D2F510DA88664B8B66DAA86BAFAA1BAB3 |
| identity.json | 16959 | A80CBD2C600F45A3906650BEFA272D649593F978EB7FF6B7A98BAEEB459BF7FD |
| run-start.json | 827 | 3726CBC7326C4355C2CB67AC5B00AEE3C12937282416E6FA38AC771A138EC5BC |
| run-completed.json | 1022 | FC2FF7852F1D469B70CA85E754BFDFD3EED0AEB29790CA64B5C5528F3E1223C6 |

真实Start/Complete同runIdb2d0a53c-6251-4e6b-86fd-cc6aa928e612，
09:20:41.1027326Z至09:20:44.5030320Z/PASS。
compiler33888/start09:20:43.2107963Z、fixture33060/start09:20:43.4233066Z均已退出。
Temp`C:\Users\17559\AppData\Local\Temp\etg-reflection-b685697597254bd3b7f5c71081b73fbf`
435126B到0B且独立不存在；local4文件76512B保留为当前基线、输入身份及回执。
没有额外local删除、PrepareManifest或ApplyPlan。

成功日志依原runner规则未复制到local，不能声称保留了原日志全文。
原test.log2823B/3298D1857B23632378E3AE1C65F43EF0F90154CE6257FD260B0FE7F1D09B2029、
compile.log0B及生成物身份仍保存在result中；完成回执outputs=[]、
notProduced=[test.log,compile.log]描述的是未生成的local副本，不是否认真实测试日志。
已删除exe407040B/A2F2B64A764EED30D93B4EEC865AC840C47FBE7A4EF61904B4AD9D269E5052D1，
提取CS25263B/2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0。

下一步按当前源码正常native225/0，再当前原3退休反例，然后独立Transport回归。
native补充首查断言及新增3个传输回归尚未执行；未确认报告容量、终止清理、
真实Range/Gun完整语义与完整玩家可见同步终验仍须审查，不把本门通过写成#17全部、
Unity原生、发布或完整Goal完成。没有启动游戏、执行Unity/Wwise方法体或部署。

## 2026-10-14：g23分离候选正常47/2，未接受

基线2926b5f73db6b60dbf363aa2eae0790da04c9986，#17评论882前置、883结果。
`src/EtgMultiplayerProjectileReflectionNative.cs`129166B/
719D19EBB693271E3572B96121BDF0E1B463B1EFC413ABF962E5B5A7712A359B。
CreateReportTracker保留完成调用记录并复制可变重传状态，新请求重置bodyCompleted。
固定PS7、`-NoProfile -File tests/test_projectile_reflection_client_authority.ps1`、当前src，
`-Out local/issue17-client-main-20261014-g23-main-791120cf`，正常模式，无观察器。
3.8703529秒、compiler=0/fixture=1/runner=1，FAIL_EXECUTION_OR_VALIDATION，47/2，无CAPTURE。

- `two-reflections-keep-their-own-adopted-results`：旧报告引用confirmed=False，虽然
  confirmedCount/resultsSent/resultsSeen/cApplied/hGrants均2，adopted为
  2:101382941,3746132308，trace=101382941:ok,3746132308:ok。完整失败原文在#17评论883。
- `a-body-driven-nested-contact-keeps-its-own-account`：
  `Both invocations carried the same transaction key.` 已越过request空引用和不同ProjectileId断言。

连续反射还在复用旧report tracker，第二次复制后旧引用不再收到自己的确认；
请求又把每投影sequence同时当transactionId，而TransactionKey不含ProjectileId。
下一步新调用使用新账户、旧报告独立保留到确认；事务身份与每投影连续投递序号分开。
不改冻结用例、确认清理行为或伪造返回，不因前一错误消失接受整个候选。

输出根`local/issue17-client-main-20261014-g23-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 58343 | 3E35972CFB909F05519CFDDDF45896D98A7C76EC73CC2ED0C53B19BCB4A6FD8B |
| identity.json | 16959 | 56F3CB3436C7E8C1A6A595A0F0F6F4BD1E6AC8674D644B3245145CFD22E19ECF |
| test.log | 3192 | 487D75D582463A5D4C6695EF8F1572AACBEEF1C9437F1C2332F4C07E918ACF50 |
| compile.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| run-start.json | 828 | E443FA26038C925D3A6C831412808CF28A12EA1A8EFA5B65A9F93492A4C697E0 |
| run-completed.json | 1388 | 1D87AD561031B922FC334A6C84165ED05BB2E1DA2930FE90F17A1408A21169E4 |

75输入独立0变化，compiler31840/start09:09:59.8925494Z、
fixture7720/start09:10:00.106924Z已退出，源/进程/EOF/日志/关闭围栏完整。
真实Start/Complete runId1f88071d-645f-42e7-9ef9-c45c622fb52a，
09:09:57.8222356Z到09:10:01.2178692Z/FAIL。
Temp`C:\Users\17559\AppData\Local\Temp\etg-reflection-3b17ca59c510454d9ff5a944e3f0f8ad`
即时434983B到0B且不存在；local6文件80710B保留两个活跃失败与输入证据。
无额外local删除/Prepare/Apply，不运行后两套、游戏/Unity-Wwise或部署。

## 2026-10-14：g22只读确认执行记录与重传收尾混用

基线65017d183efa295324a9a178007557e820e374cb，#17评论877前置、878结果。
仅`tests/ProjectileReflectionCallerTests.cs`增目标用例FirstChance只读TargetSite与
账户收尾字段，62020B/DC593D071A025EA309C27274B8F0CBEC1D33AA41592A3841637E7A5D53E05EFB。
runner仍53393B/08D16FE46364CE0A35EB06751652A73062319C226F28EB347708F98C666195E0。
固定PS7、`-NoProfile -File tests/test_projectile_reflection_client_authority.ps1`、当前src，
`-Out local/issue17-entry-main-20261014-g22-main-791120cf -TraceEntry`。
4.2207175秒，compiler=0、fixture=1、runner=1，FAIL_ENTRY_TRACE_DIAGNOSTIC、47/1；
原PASS/FAIL/摘要48行与g21按序逐字相同，仍是原空引用失败，不是正常通过。

12挂点、55观察，faults=[]、truncated=false、complete=true仅证协议闭合。
seq30/40进入外/内层replay，seq42/43两个bodyCompleted=true；
seq52真实System.NullReferenceException，Message“未将对象引用设置到对象的实例。”，
TargetSite为EtgMultiplayer.EtgMultiplayerPlugin::<RunClientAuthorityTests>b__2ca。
seq53/54两个账户consumed/bodyCompleted/confirmed=true、grant各自不同，
request/applied均为空。结合执行结束清request、确认清applied及冻结用例读取请求身份，
确认执行记录和可变重传状态混用。无ToString/StackTrace、异常改写或历史安装异常重现。
下一步分离记录，既保留调用自身证据，也保持真实确认清理重试状态的行为；冻结输入不改。

输出根`local/issue17-entry-main-20261014-g22-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 108437 | 5ECF0A580AD673F91AAFB9216408A7D949831684D309775A1DAA816F9F3AB329 |
| identity.json | 16959 | E134E70E05EFBDD0CDA428AD38D1FF33609F138E63D804D740614790F9BB0586 |
| test.log | 51817 | 0A3F620FE4D51ED252C539B55417995F678ABF7822A52359990DEAB61C92E3E0 |
| compile.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| run-start.json | 827 | A57EB8947FFCB32EFE0D34F10FD3C2924F9BBB6334A5F695468461E6CE4F5163 |
| run-completed.json | 1385 | 5EE477FE65D5E979DEEA996DEA517A6955C5903E69F05F7BD2F6B84547B6850E |

75输入独立0变化，compiler27504/start08:59:30.2352784Z、
fixture23352/start08:59:30.4457993Z已退出，源/进程/EOF/日志及关闭围栏完整。
真实Start/Complete runId6d2b3da5-a815-434f-9de7-be394a51c461，
08:59:27.9858066Z到08:59:31.7267763Z/FAIL。
Temp`C:\Users\17559\AppData\Local\Temp\etg-reflection-adcab47ccbbf455492fa1810fb4792b2`
即时483608B到0B且不存在；local6文件179425B保留活跃异常及调用记录证据。
无额外local删除/Prepare/Apply；后两套及独立Transport新增回归未运行，无原生/部署。

## 2026-10-14：g21有界重入候选出现未定位的空引用失败

基线b3bf39cb151b899bb7d809b8de7a2f60c38abcd7，#17评论872前置、873结果。
`src/EtgMultiplayerProjectileReflectionTransport.cs`27192B/
E0465254265C7E6D9CD2E1AE25F9F8BEDCB8B7A9B7F16C41AE13D69BBE161A14，
仅客户端Grant回调可重入，当前Grant先消费，按peer共用8入站/8发送预算，
非Grant仍拒重入、快照/LeaseQuery拒绝仍留队、周期维护只外层执行，finally恢复状态。
`tests/ProjectileReflectionTransportTests.cs`48837B/
CEDC51B1811A96B72F2B9F9D4EEE4652E85ED842AE80BA44DAA512B14E0D0517，
新增预算/一次消费、非Grant拒重入、异常恢复3个回归，本轮未执行该独立套件。
冻结客户端未改；两个候选尚未接受。

固定PS7、`-NoProfile -File tests/test_projectile_reflection_client_authority.ps1`、当前src，
`-Out local/issue17-client-main-20261014-g21-main-791120cf`，正常模式。
4.0170937秒，compiler=0、fixture=1、runner=1，47/1、FAIL_EXECUTION_OR_VALIDATION。
唯一实际失败：`a-body-driven-nested-contact-keeps-its-own-account: 未将对象引用设置到对象的实例。`
用例内部捕获异常，没有CAPTURE链；尚未取得具体类型/抛出方法，不替失败捏造原因。
下一步读取真实TargetSite及request/applied/confirmed收尾，不读StackTrace，不改冻结期望。
静态看到ApplyGrantedClientReflection清空pending.request，而用例随后读取request；
此处仍待运行证据核实，不声称内层执行或本候选已通过。

输出根`local/issue17-client-main-20261014-g21-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 57963 | F9625262D5F388791C4C4347F17CE6F736F3FEFC11843B6B1DE715C9A6511CE5 |
| identity.json | 16959 | 87D8D0C39C3B0003AFE18C55E446231175B2CE48E3DEAD173257C22D30C0F662 |
| test.log | 2870 | 91C1DA6459635F70BF1F338A989EB687CE5D1F310677E67416F5CA1F46387BE2 |
| compile.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| run-start.json | 828 | 53E295D6EC1D6BFC7C6A99A1A72E642C2C7178B084FC94D3BBD832C21CFCF2E6 |
| run-completed.json | 1388 | 908A7754C17691EB6EDFEE5D0831963357BB58D8F1D3CBADAC43F7449E240965 |

75输入独立重算0变化，compiler26508/start08:48:10.9555764Z、
fixture33048/start08:48:11.1681094Z均已退出；源/日志/EOF/关闭围栏完整，closingErrors=[]。
真实Start/Complete同runIdf87be3fb-f3c3-4710-82cc-613404a55640，
08:48:08.7420521Z至08:48:12.2586462Z/FAIL。
Temp`C:\Users\17559\AppData\Local\Temp\etg-reflection-1ecc0e15d67e44b8b86191f1c78924ca`
即时433125B到0B且独立不存在；local6文件80008B保留活跃失败和输入证据。
没有额外local删除、Prepare/Apply、native/退休后门、游戏/Unity-Wwise或部署。

## 2026-10-14：g20越过独立账目失败，内层执行仍未完成

基线7ab731312b277f846e19b8006c6fe511099b43ee，#17评论867前置、868结果。
`src/EtgMultiplayerProjectileReflectionLeaseDiscovery.cs`12036B/
829BE61F3242FC49E510476B9D306E7626B4DF2426809736A3FEDC2E7BB308BE，
将首次发现与已尝试对象重试节流区分，原4项/窗口/nonce/对象/通道/租约门保留。
`tests/ProjectileReflectionLeaseDiscoveryTests.cs`44103B/
58A9EF2374FF9FEFAC2DD66BB39BCDE4BDCFCA16BFE3B75E9A1534594E600215，
在已有首查Case补同tick及间隔内新增投影、不重复/不执行断言，Case数与原断言不变；
这些补充断言本轮仅编译，尚未运行native门，不声称测试通过。
冻结客户端仍169841B/9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32。

固定PS7、`-NoProfile -File tests/test_projectile_reflection_client_authority.ps1`、当前src，
`-Out local/issue17-client-main-20261014-g20-main-791120cf`，正常模式，无诊断/预期失败开关。
4.0666192秒，compiler=0、fixture=1、runner=1，47/1、FAIL_EXECUTION_OR_VALIDATION。
唯一失败：`a-body-driven-nested-contact-keeps-its-own-account: The inner invocation did not complete inside the outer body, so the inner grant was never applied there.`
冻结用例中此前innerAccountOwn断言已通过，但内层bodyCompleted尚未成立，不称全用例修复。
没有ENTRY_TRACE/CAPTURE；历史安装异常仍未重现。下一步核对授权处理期间
Tick的busy门和消费顺序，保持一次消费、共享工作预算及快照/租约查询背压。

输出根`local/issue17-client-main-20261014-g20-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 58022 | 45310912809EF8F224CDDFE71DDE1E20B7C11A092D3373F5B536D3D20775E46A |
| identity.json | 16959 | 8883657F5D1BC104B195C142F445FE187CDDCAC8CDA904F219B98CFBBB20DC87 |
| test.log | 2929 | D058D7D7BD298189FBB1C9CCA3A1BBAD8302CEDB2DD7DAA3C9ABF03BAEE5CA26 |
| compile.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| run-start.json | 828 | 7E9773BF216DEE3FDF1FDAD626019BEF2D7A85C078D6518723A62D89C7B8985A |
| run-completed.json | 1388 | 6ED6413B6BFB6C2DD89F99A4CBFAA4DA79668513CBCE3547F8E4C58DD4877F40 |

75输入独立重算0变化，compiler32300/start08:33:40.6534999Z与
fixture18748/start08:33:40.8674418Z均已退出；源/日志/EOF/关闭围栏完整，closingErrors=[]。
真实Start/Complete同runIdfd6718c9-3c07-4172-b877-dda7510b52e1，
08:33:38.4207691Z至08:33:42.0024518Z/FAIL。
Temp`C:\Users\17559\AppData\Local\Temp\etg-reflection-0e71a851f82d4468a35a5056b8e2f19e`
即时432672B到0B且独立不存在；local6文件80126B保留当前内层执行失败证据。
没有额外local删除、Prepare/Apply、native/退休后门、游戏/Unity-Wwise或部署。

## 2026-10-14：g19证实首次查询延迟及租约接受顺序

基线247c1cc2cd41938a353d1b9b811bab012ad20dbf，#17评论862前置、863结果。
两测试新增Queue前后、ReadHost与ApplyReply按值只读观察及实际Time时间戳；
产品和冻结客户端未变。Caller59607B/
DA013BE9E15E7345353BF5EEAF3DB88D8F22242995A5FC98CACDD0C8C7136FFF，
runner53393B/08D16FE46364CE0A35EB06751652A73062319C226F28EB347708F98C666195E0。
固定PS7、`-NoProfile -File tests/test_projectile_reflection_client_authority.ps1`、当前src，
`-Out local/issue17-entry-main-20261014-g19-main-791120cf -TraceEntry`。
4.1787625秒，compiler=0、fixture=1、runner=1，47/1、FAIL_ENTRY_TRACE_DIAGNOSTIC；
唯一失败仍为`a-body-driven-nested-contact-keeps-its-own-account: The nested contact did not open an account of its own.`
原PASS/FAIL/摘要48行与正常g15按序逐字一致，不能称业务通过。

12挂点、43条观察、faults=[]、truncated=false、END闭合。seq9/11与13/15的
id2在10.15、lastQuery=10.1、elapsed=0.0499992371，Queue前后queryPending均false、
attemptAt=0；全局间隔早退使首次发现没有排队。seq27到10.2才入队nonce2，
seq28主机Available。seq29先执行外层授权；seq31/32嵌套接触id2仍缺lease、
Classify=Unavailable。seq38到外层返回后的10.26才ApplyReply=True/Available。
由此坐实首次发现节流和回包顺序，不再把此处失败归因于同一回放令牌门。
下一轮将新投影首次查询与已尝试对象的重试节流分开，保留每tick4、窗口、
nonce及全部对象/通道/租约门；不硬编码夹具时间，不预先宣称独立嵌套已通过。

输出根`local/issue17-entry-main-20261014-g19-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 92535 | 28D3582E4AC9167CB726D2A304A5AE9D1F8AAD2971AAFE4893F000C81D186B92 |
| identity.json | 16959 | B19C3C09E4D13BF415D3E6D1343A4559E6C892957AC7EB96374C8AFF9519B7A6 |
| test.log | 36079 | B45C6D9926547C956608D74B2DC383690D631EF66A05E9FFDD1867084E01D712 |
| compile.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| run-start.json | 827 | BBC4BFD710CCD83418255C872A908ACF9D6977AFF734014508DC215ABCF08C1A |
| run-completed.json | 1385 | 5FC9FB0C60E61A4A70D0D025DD8E0E2780D7B268443EEA581C5801CAAC62F190 |

75唯一路径输入独立重算0变化，compiler29056/start08:24:26.8898569Z、
fixture12636/start08:24:27.1019689Z均已退出。sourceFenceIntact/processesExited/
identityVerified/finalizedClean均true，closingErrors=[]。真实Start/Complete同runId
e8725cdf-0d2e-42ab-a7c7-6eccda50213b，08:24:24.6925108Z至08:24:28.3763179Z/FAIL。
Temp`C:\Users\17559\AppData\Local\Temp\etg-reflection-aa1646a364804371b42314501564564c`
即时464798B到0B、独立不存在；local6文件147785B保留当前时序缺陷和正常对照证据。
没有额外local删除、Prepare/Apply、native/退休后门、游戏/Unity-Wwise或部署。

## 2026-10-14：g18恢复原47/1，第二投影缺租约的实际证据

基线3ffcf5d055cd1b4b9091c3fa7416ea7b215e4c27，#17评论856前置、858结果。
仅改`tests/ProjectileReflectionCallerTests.cs`两观察postfix为显式索引按值参数：
54687B/2EFE84609CE365D633574B7F7D427A493B3F7872E5DD4A41E5635FBCB6F30ECA。
`tests/test_projectile_reflection_client_authority.ps1`仍为
53252B/F6900F78D2A7533DDE11BD59E6645F1154854D1AA2798B3862D406735509776D。
产品及冻结客户端未改。固定PS7、`-NoProfile -File tests/test_projectile_reflection_client_authority.ps1`
和当前src，以`-Out local/issue17-entry-main-20261014-g18-main-791120cf -TraceEntry`执行一次。
4.2407秒，compiler=0、fixture=1、runner=1，checks=47、failures=1，
FAIL_ENTRY_TRACE_DIAGNOSTIC。唯一失败：
`a-body-driven-nested-contact-keeps-its-own-account: The nested contact did not open an account of its own.`

PASS/FAIL/摘要共48行与正常g15按顺序逐字相同，不仅比较总数。9挂点真实patched，
19条观察、faults=[]、truncated=false，END contactsOpen=0/replaysOpen=0。
第一投影ReadFields=True时owner=PlayerController#6，CallerPrefix=False并返回真实scope。
seq12第二投影id2/Projectile#10进入外层replayDepth=1；seq13 Classify=Unavailable，
seq14 TryDefer=false，seq15 CallerPrefix=true且新scope，seq16仍Unavailable，无Forward。
worldPresent=True、worldObject/leaseObject对应同一投影，retired/removed/quarantined均False，
但lease=null。可据此定位到租约发现/接受链，尚不能断言缺失的具体原因。
观察协议complete只证明记录闭合，本轮对照恢复不能外推所有观察器都无扰动。

输出根`local/issue17-entry-main-20261014-g18-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 73210 | 921CBBE2415342C88A931AE06483A2B582E52F02792937AB536062A97641098F |
| test.log | 17241 | DAC45D1E316F5AD609AAB2E95CCC91E3B702D1FBAE57ABF8E4D9BE09D1DC9FBE |
| identity.json | 16959 | 60C2A3AF97A549548F31E982B8A0C43A048874D417A6D280EAC3BAE91B40D349 |
| compile.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| run-start.json | 827 | 91B9AC9EF9634A863FF46FF0BADF14C4BB2B4B747614879A26533CAE1A729F1F |
| run-completed.json | 1385 | 5BBBCA34717FB339A15AE651CE558FFC964D23B87481272B9041D5558B652C54 |

75输入独立SHA/字节0变化，compiler4720/start08:13:07.0377612Z与
fixture29516/start08:13:07.2556753Z均已退出，原EOF/日志回读/源身份围栏完整。
真实Start/Complete同runId19a95997-52a1-44d2-a9fd-dc94e63e02fc，
08:13:04.7684885Z至08:13:08.4916495Z/FAIL。
Temp`C:\Users\17559\AppData\Local\Temp\etg-reflection-8544133c167d430e8c10b9c17106d6de`
即时443400B到0B且独立确认不存在；local6文件109622B保留当前缺租约及正常对照证据。
没有额外local删除、Prepare/Apply、native/退休后门、游戏/Unity-Wwise或部署。

随后只读计算证实10.1f实际为10.100000381469727、10.15f为10.149999618530273，
差为0.049999237，小于0.05f；相加后的单精度deadline为10.150001，同样可能迟到。
这只是待真实Queue/ReadHost/ApplyReply观察核实的时序线索，不据静态运算修改产品。

## 2026-10-14：g17观察器干扰，拒绝作为产品根因证据

基线32917ad05771aff1088a170c39fb5a867b6f15fd。固定PS7、原client runner、
`-Source`当前src、`-Out local/issue17-entry-main-20261014-g17-main-791120cf -TraceEntry`。
#17评论852登记前置，853记录全部26条失败及原文；实际4.1859秒，
compiler=0、fixture=1、runner=1、checks=47、FAIL_ENTRY_TRACE_DIAGNOSTIC。
Caller54534B/6402B6877271E9947410CD3F43FD4F66FFED843A6A4FAA29B4382DCFFDA5CF44，
runner53252B/F6900F78D2A7533DDE11BD59E6645F1154854D1AA2798B3862D406735509776D。
两产品与冻结客户端未改，不能将诊断47/26替换正常g15的47/1基线。

9挂点patched、faults=[]、truncated=false、complete=true，仅表示输出协议闭合。
目标case seq3 Classify=Live，seq4 ReadFields=True却owner=null，seq6 Forward=False，
seq8 CallerPrefix=True，seq10后备Forward=True，seq11 ClientReflectionAbort逃出。
尚未走到第二颗投影，不能声称找到原嵌套拒绝点。第一条失败为
`client-parent-caller-holds-no-execution-permit: The client parent caller was not registered as deferred.`，
其余25条原文均为“应用程序中的错误。”，全部名称见评论853和绑定test.log。
CallerPost/FieldsPost请求Harmony特殊 `__args`，可能把out/ref旧值写回；
这是观察器扰动的待验证机制，不替25项虚构具体产品根因。主审下一轮改按值读取，
不依据这些受干扰结果改产品、断言或冻结输入。

输出根 `local/issue17-entry-main-20261014-g17-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 69787 | 2E58E6072F6AB795ED7CBF5AF30451679349AE1443FABDD782E1CA37BB30302D |
| test.log | 12289 | 04EB7280FA45BC13D192D16F749DB5320869BC1AD7ACF4A621ADFB15B796CDB9 |
| identity.json | 16959 | 57598863217703117C81CBCE18E68F76266924BEBFD33016CBCC697B09671832 |
| compile.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| run-start.json | 827 | 5801AB894E1062767897CE1644658D794CB0D11F636D822675CA781A75CFB176 |
| run-completed.json | 1385 | CFAC89D8CD41230BAE1D047C3857AEF8AEBD5988BFF8A4EA9FBD8F46D7095E17 |

75输入独立SHA/字节核对0变化。真实Start/Complete同runId
`a0431d93-48b7-4e3b-89b6-349e5538cb67`，07:59:40.0680115Z到07:59:43.748846Z/FAIL。
compiler34832/start07:59:42.3442827Z、fixture21312/start07:59:42.5556503Z均退出，
有界EOF、日志回读及输入围栏完整；复核两进程不存在。
原runner即时清理Temp
`C:\Users\17559\AppData\Local\Temp\etg-reflection-eb5800d6fb084de283cccb4af4defaeb`，
438448B到0B、独立路径不存在；local6文件101247B保留当前缺陷、原始输出、身份和回执。
无额外local删除/Prepare/Apply，无游戏、Unity/Wwise或部署。按失败WIP归档，不称验收。

用户其后授权关闭原A。先worker-stop返回stop_unknown/user_owned/退出1但已于
2026-10-14T08:06:31.743Z撤销能力；再terminal close返回ok=true/closeMode=tab/
ptyKilled=false。最终Dispatch=failed、worker=failed/process_exited，
completedAt=2026-10-14T08:07:13.943Z，终端断连只读孤立，exitCause=operator_close。
这是用户要求的终止，非本人成功交付；不改#17任何功能结论，不重开，不再等待worker_done。

## 2026-10-14：g16主审诊断编译失败及即时清理

#17评论848。实际执行前段登记的固定PS7命令，runner=1、compiler=1、fixture未启动，
checks=null、status=FAIL_ENTRY_TRACE_DIAGNOSTIC。新增观察器的
`tests/ProjectileReflectionCallerTests.cs:810` / `tests/ProjectileReflectionCallerTests.cs:811`
将 `deferred.projectile` 的object传给Projectile参数，报CS1502/CS1503；
`tests/ProjectileReflectionCallerTests.cs:870` 五参数Harmony.Patch报CS0619：
`Use newer Patch() instead`。日志中文编译消息存在编码损失，原始713B保持不改，
不以重新编码文本替换真实日志。无ENTRY_TRACE/CAPTURE、没有执行47项。
这两处由主审修复，产品/冻结客户端不动；不将编译失败误写为产品47/1或0/0。

输出 `local/issue17-entry-main-20261014-g16-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 55854 | FA0C3EE6E3567C0864548CE6F88BEA5DF7C8BE1B239C970500AFE778B2A61592 |
| compile.log | 713 | C2B1DE3E00A0E81D16083B8A16E705B2168674722CE36DB7E727A9B2DC036F3E |
| identity.json | 16959 | 81CDF1C69F7335BBCC706F6C04DC047E82A384A1E5255914C1CE516338A4312E |
| run-start.json | 827 | DC484991D5E27F094402933B6F3604F8CFF7D0F6EEFD43CB08BDD776997B3AF8 |
| run-completed.json | 1206 | BBCE76082F065D8C4A36833D51BA49C6B3135E974AF491979504BEAFC4CD4CE5 |

75项输入独立重算SHA与字节，0变化；源围栏及结果回读成立。
真实Start/Complete同runId `c7d25330-e436-44c2-9718-5ac705e9d647`，
07:53:12.1559832Z至07:53:14.9052683Z，Outcome=FAIL。compiler PID14608，
start07:53:14.1974667Z，exit1、有界EOF及日志回读；复核compiler和runner PID22240已不存在。

清理仅原runner排他GUID Temp围栏：
`C:\Users\17559\AppData\Local\Temp\etg-reflection-5cff43b9b99d4d24a2be7ebb0a5e4e49`，
提取cs25263B与compile.log713B，共25976B到0B，独立Test-Path=false，未生成exe。
local保留5文件75559B用于当前编译缺陷和下一轮输入对比，无额外local删除或Prepare/Apply。
两测试及四当前文档按失败WIP同步，未接受候选、未运行后门、未部署或原生执行。

## 2026-10-14：用户授权主审接手A及g16诊断前静态修正

基线 `bbb42c9975dc04dc5a585d21f8a086ed199c7975`，#17评论846/847。
用户明确允许主审自行完成A任务并调整Goal；原DSH独占实现及12次余额耗尽门已被覆盖，
完整玩家可见同步Goal不缩小。`msg_c373c218642b`撤销原A写权限，
只要求停手/只读交接；提醒回合出现上游502，尚无实际已读或handoff回执。
原A上一完成回合已停手，主审核最后两文件身份未变后接手，未代为结算。

主审仅编辑 `tests/ProjectileReflectionCallerTests.cs` 与
`tests/test_projectile_reflection_client_authority.ps1`：

- 挂点改为真实Plugin.ClientCase、CollisionLifecycle.Contact及六个产品门和真实replay；
  字段读取放在测试partial的嵌套观察器中，不调用产品帮助方法，不改任何业务状态。
- 外层先注册AssemblyResolve，再经NoInlining边界进入Harmony依赖代码；
  仍直接调用冻结原47项入口一次，参数、顺序、断言、摘要、返回码未改。
- 仅目标嵌套用例输出有界记录，按引用分配观察器编号，记录实际门返回、out参数、
  lease/pending/replay字段及接触/replay栈。独立owner只解除自身挂钩。
- runner先保全raw再处理timeout/摘要/身份；真实END证明截断和栈关闭，
  未证明值保持null/unknown及原因，TRACE成功状态与正常业务分离。

静态ParseFile零语法错误，限定两路径diff检查通过；未据此声称已运行。
g16运行前身份：

| 路径 | 字节 | SHA256 |
| --- | ---: | --- |
| tests/ProjectileReflectionCallerTests.cs | 54514 | 2ECB1ADB46C94B497AE6D84225078AC075D8F5993E291C644180CA8D4385A971 |
| tests/test_projectile_reflection_client_authority.ps1 | 53252 | F6900F78D2A7533DDE11BD59E6645F1154854D1AA2798B3862D406735509776D |
| tests/ProjectileReflectionClientAuthorityTests.cs（冻结未改） | 169841 | 9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32 |
| src/EtgMultiplayerProjectileReflectionNative.cs（未改） | 128616 | 47DEC394782CCDBB4745C19B99FBEA4B2D405289D0B356067B765552813C2DF2 |
| src/EtgMultiplayerProjectileReflectionCallers.cs（未改） | 70996 | 4B2AF2F2F32A5A7946E210ABCE4959F6A93E22B7A846335162F36D427C5192B7 |

计划输出 `local/issue17-entry-main-20261014-g16-main-791120cf` 已核不存在，不预建。
使用固定PS7 `-NoProfile -File tests/test_projectile_reflection_client_authority.ps1`
配合原src、该全新Out及 `-TraceEntry`；真实Start/Complete和排他Temp清理围栏不放宽。
此段是运行前登记，尚无新结果/删除；最新正常仍g15 47/1，不推进后两套。

## 2026-10-14：TraceEntry首版静态未接受，K2授权关闭核验

refs #17 refs #4 refs #8。基线 `bbb42c9975dc04dc5a585d21f8a086ed199c7975`；
重新fetch后HEAD=origin/main，index为空。#17评论843为两文件观察授权，评论844为本轮结果。
原A首次只交设计文字，主审实际核两文件仍同基线、diff为空，未执行；经
`msg_4b896109322f`纠正后首版真实落盘。以下仅是被审首版身份，不冒充后续修订身份：

| 载体 | 字节 | SHA256 |
| --- | ---: | --- |
| tests/ProjectileReflectionCallerTests.cs | 42110 | 7046D4F956FFB848EA3662921FC0DDB13A2A28A7998C1CDD85C4E2BFB2AA9D70 |
| tests/test_projectile_reflection_client_authority.ps1 | 51116 | AD9CEB50FC80085A5AB56CFB83045A46392473563902C861BFE723EAB0D4B014 |

静态未接受的具体原因：

- 只挂五个返回门，Postfix仅方法名/result；缺ClientCase、Contact和CallerPrefix的
  实际调用关联，不能区分47项或嵌套的两颗投影，更不能以计数推拒绝门。
- TraceCaptureEntry先Observe，AssemblyResolve仍在随后冻结Main内；没有实现声称的依赖顺序。
- runner第623行已可能因缺摘要throw，第628行以后才解析entryDiagnostic；
  truncated硬编码false，无关闭或截断证据。主审没有运行该候选。

`msg_9e5656776d05`要求同两文件一次补齐真实参数/out/返回、对象和租约引用关系、
未知原因、依赖bootstrap及验证失败前保全原始观测。pwsh-728真实读取
`delivery_37712332d4da`，随后Caller有实际编辑；投递本身不作已读证明。
仍禁止原A编译/自测/扩范围，冻结客户端169841B/
9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32不变。

另为Range/Gun后续形状审查，只用Mono.Cecil读取现盘游戏元数据，没有执行游戏方法体：
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\EtG_Data\Managed\Assembly-CSharp.dll`
7888896B/C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3；
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\core\Mono.Cecil.dll`
339456B/7AE470288FFF4A402899C254D0A76CEFEF55877F5C54F96E83C797CC5BB6E2F6。
Range计数仍local0，末尾直接ldloc.0/ret；ReflectBullet、池Remove、
CustomPostProcessProjectile锚点为0x00af/0x00d6/0x00e8。Gun的ReflectBullet与
LastReflectedSlashId setter为0x0131/0x0139。一次元数据命令因PowerShell解析错误未执行，
修正枚举表达式后只读成功；没有生成反编译文件、编译、运行原生或修改产品。

用户单独授权关闭K2原页签。实际命令使用固定Orca入口、原handle及--tab，返回：
ok=true、closeMode=tab、ptyKilled=false，tabId=a86bf014-a171-4ca2-a0a8-a600881ecc50。
随后show为connected=false/writable=false/orphaned=true/exitCause.kind=operator_close，
列表无该handle。未用worker-release、不冒充PTY kill证据、不改K2本人settled及三Host接受，
不重开任务；旧“保留终端”状态由本次授权操作覆盖。

本轮无套件或诊断输出，新增测试产物0B到0B；没有删除、Prepare/Apply或部署。
g14/g15最小证据继续保留；正常最新仍g15的47/1，历史安装异常Message未知。
主审没有实现产品或测试；完整Goal与client47/0→native225/0→原3条退休反例均不缩小。

## 2026-10-14：g15双门候选正常client仍47/1，失败WIP归档

refs #17 refs #4。基线 `324a07dd7337f43b2857b1c623fc604ad61c1e6d`；
#17评论836登记原A两产品文件窄恢复，评论837为运行前登记，评论838为本轮结果。
原A仅改Native：ForwardClientReflectionRequest只拒同deferred的在途replay，
TryDeferProjectionEntry只拒method/instance/args同原replay的入口。候选先静态审查，
限定diff检查通过；原A停止后主审独立运行，未修改产品、测试、断言或清理围栏。

实际命令，不带InstallOnly或ExpectFailure：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_projectile_reflection_client_authority.ps1' -Source 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\src' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-client-main-20261014-g15-main-791120cf'
```

结果 `FAIL_EXECUTION_OR_VALIDATION`，mode=BUSINESS、checks=47、failures=1，
compiler=0、fixture=1、runner=1。唯一失败：

```text
FAIL a-body-driven-nested-contact-keeps-its-own-account: The nested contact did not open an account of its own.
REFLECTION_CLIENT_AUTHORITY_CHECKS=47 FAIL=1
```

test.log与g13同字节/SHA，两个门收窄尚未解决问题；其余46项绿不等于47/0。
不推进native/retirement。本轮capture.captured=false、complete=false、
truncated=null、depth=0、levels/captureRaw为空，目标字段均unknown，原因为
`The capture entry recorded no exception for this run.`。这不是安装崩溃重现，
历史InvalidOperationException真实Message仍未知。g14仅安装通过结论不扩大。

本轮实际Native输入及拟WIP归档身份：
`src/EtgMultiplayerProjectileReflectionNative.cs` 128616B/
47DEC394782CCDBB4745C19B99FBEA4B2D405289D0B356067B765552813C2DF2，
Git blob `7d4608ee403864e97d8cc724a2612b4c43e75162`。
`src/EtgMultiplayerProjectileReflectionCallers.cs` 70996B/
4B2AF2F2F32A5A7946E210ABCE4959F6A93E22B7A846335162F36D427C5192B7及冻结
`tests/ProjectileReflectionClientAuthorityTests.cs` 169841B/
9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32未变；
五个归档测试也未变。只将Native失败候选和四份当前文档共五个路径归档为WIP，
不是业务接受；旧专项报告及无关工具不纳入，不重复外部a22的55路径。

输出根 `local/issue17-client-main-20261014-g15-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 57775 | 25C7320BF7FA3CC0071776B5486E00877E16CB5D7A501A1CE5A6982A12BD700B |
| identity.json | 16959 | 4E14B293BFD6CB8E5D84C4AE57B164F3D546C5A4CB584D401AC649BE03EE7D0F |
| test.log | 2879 | 784BF8DF4DDDFD05F77ADAC1A8FA9E4ADC44722AC29EADF8A5242924508A7B9B |
| compile.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| run-start.json | 828 | 503CB8383242A9F7EA5B9CCF664F4A75079F55F795C49599295DE514EBA40F0B |
| run-completed.json | 1388 | B8F243608C82155BB4328E1D776C0698D9CA34A650CCF96D6EE775E18DF8D843 |

75项/75唯一路径的路径、字节、SHA在identity.json，主审全部重算零变化；
sourceFence=75/intact=true，identityVerified/processesExited/receiptWritten/
receiptCreatedExclusively/finalizedClean=true，closingErrors为空。
result.invocation.command为空，实际命令以上述工具调用为准，不补写旧result。
真实Start/Complete的runId=`6217afba-655b-40cc-8b91-74871866bab0`，
startedAtUtc=`2026-10-14T06:53:19.6619407Z`，
completedAtUtc=`2026-10-14T06:53:23.057422Z`，outcome=FAIL；runId、start及完成
输出的字节/SHA均独立核同。runner PID30532/start=`2026-10-14T06:53:19.296708Z`。

原runner按既有围栏即时删除
`C:\Users\17559\AppData\Local\Temp\etg-reflection-548465f55e8a44a587bdbbf44bd751f1`，
419310B到0B，主审Test-Path=false。compiler PID34900/
`2026-10-14T06:53:21.7318443Z`及fixture PID15208/
`2026-10-14T06:53:21.9409826Z`均已不存在；exit分别0/1、未超时、
stdout/stderr EOF/logVerified/quiescent均true。清理前exe391168B/
A5F07F90948095EEB5CA468E2418202955F5DE016789FDCD2AD0B97A13B8B25F，
提取cs25263B/2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0，
日志合2879B。local保留6文件79829B到79829B，为本轮活跃失败结果、输入、两真实
回执和最小日志；没有额外local删除、Prepare/Apply、旧目录操作或部署。

下一步原A先定位第二颗投影在创建pending前的实际拒绝点，必要诊断方案先审，
不改冻结期望或盲删保护。主审仍按client47/0、native225/0、当前原3退休反例
依次验证；K2三Host及本人结算不重开，完整玩家可见同步Goal仍未完成。

## 2026-10-14：g14仅安装诊断、即时清理及A五载体WIP归档

refs #17 refs #4。基线 `f172b2bae7a188da22afb3a2e546b7cadee7f3f0`，
#17评论830为运行前登记，评论831为本轮结果/清理及归档范围。原A此前已停止
编辑，主审没有自行修改产品、测试、冻结断言或清理围栏。

主审实际命令：

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_projectile_reflection_client_authority.ps1' -Source 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\src' -Out 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-install-main-20261014-g14-main-791120cf' -InstallOnly
```

运行前已核输出不存在，实际子PowerShell为指定路径7.6.5。结果为
`PASS_INSTALL_ONLY_DIAGNOSTIC`，compiler=0、fixture=0、runner=0；唯一实标记为
`REFLECTION_NATIVE_INSTALL_ONLY=PASS INSTALLED=1 DIAGNOSTIC=1 INSTALL_ONLY=1 CHECKS=0`。
result的mode/diagnostic=INSTALL_ONLY、checks=null，Harmony和插件安装路径=true，
Unity/nativeReflection/network=false。它只证明真实InstallProjectileHooks在CLR
替身上的本次安装，不证明真实游戏IL、正常业务或Unity/Wwise原生。

capture.captured=false、complete=false、truncated=null、depth=0、levels/captureRaw
为空，targetType/targetMethod/targetTailName均unknown；原因为
`The capture entry recorded no exception for this run.`。历史InvalidOperationException
未重现，真实Message仍未知，没有故意改坏输入。捕获失败分支、独立native runner、
正常client/native/retirement本轮均未运行。g13正常client仍47/1，不能销账。

输出根为 `local/issue17-install-main-20261014-g14-main-791120cf`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 57839 | E2F9A7D39FB17328513E5FE25C0767643C4BEF98ED28F5C0A2BD31D1C2CEE541 |
| identity.json | 16959 | 25E070FE280C37D79EEC4EF141B43A77A6C2B2168219911727CE86FEE7635C20 |
| test.log | 86 | 5850FF7DC161F3B477D60C58279298BE5301F9EA8B40B33A5BD244BB791E7242 |
| compile.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| run-start.json | 829 | C4CBE3B7FD8646385D6D057717C0AAE7B4C0D02D9C0E7732094E51C28E5B5BD1 |
| run-completed.json | 1390 | BDBDB224AF1A3817BE26DC43B6C0B9BCB3E344EB7233F61F18CAA2880FE56F6C |

75项/75唯一路径的完整路径、字节、SHA在identity.json，主审全部独立重算无变化；
sourceFence=75、mismatch=0、intact=true。identityVerified/receiptWritten/
receiptCreatedExclusively/finalizedClean/processesExited=true，closingErrors为空。
result没有receiptVerified字段，不把打印缺字段得到的null记成true。

真实回执runId=`262690d3-dc52-461a-bc3d-7fe47320b4b1`，
startedAtUtc=`2026-10-14T06:28:07.1857929Z`，
completedAtUtc=`2026-10-14T06:28:10.6197396Z`、outcome=PASS；主审独立核runId、
start字节/SHA及完成回执两输出均同，无补录。runner PID26460，
start=`2026-10-14T06:28:06.7890728Z`。

原runner按既有围栏立即清理
`C:\Users\17559\AppData\Local\Temp\etg-reflection-f4572dddcad343818ba4bb884badf3d2`，
416517B到0B，主审Test-Path=false。编译器PID12500/
`2026-10-14T06:28:09.4474421Z`及夹具PID32936/
`2026-10-14T06:28:09.6620467Z`均已不存在；两者exit0、未超时、stdout/stderr EOF/
logVerified/quiescent均true。被清理exe为391168B/
43B20306D58981B1F482450AA1B817B02EFC8D90F000372B9054E23B486947AA，
提取cs为25263B/2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0。
local保留6文件77103B到77103B，分别是活跃诊断结果、输入身份、两真实回执、86B
实标记及0B编译日志；没有额外local删除、Prepare/Apply或旧目录操作。

本轮审核后按现字节归档以下五个测试载体，连同四份当前文档共九路径。它们是
工作检查点，不是业务通过；没有格式化Caller原有行尾，另用ignore-space-at-eol
核对语义。旧Lease业务增量未据安装诊断接受；独立native runner只静态/语法门，
不在g14实际输入内，不能声称被本轮执行。其他四载体均在g14输入清单且SHA相同。

| 路径 | 字节 | SHA256 | Git blob |
| --- | ---: | --- | --- |
| tests/ProjectileReflectionCallerTests.cs | 38253 | 7EC8F21087743D2A6FC69DE1EBC33543040EF0FDED7CC59BEB1E8EE3E551093B | 7aca29a3d03a0afdabf2f58fc977b8519efa93f5 |
| tests/ProjectileReflectionNativeTests.cs | 51350 | 3EF71D36A188D8894DB945D47D24A96D129ECB781BD37120B2E5FF2B0D6E35B2 | 3a07d61f016e9cf86a9715ff1aa169d05c3619c8 |
| tests/ProjectileReflectionLeaseDiscoveryTests.cs | 42846 | 507481C72C5674FB075A025E9B5AD47E5F399C2A598ACB916FF680D6A0E6E035 | 22ed97c12d7d87c1657868c52492656593dbe103 |
| tests/test_projectile_reflection_client_authority.ps1 | 49255 | 914E37BFD9C1317107CC4ECF05DC8B89C84553CBA3650D270A8A9799AACC21B0 | ab465b28b40d6d6866475fed40c233dd63eba3be |
| tests/test_projectile_reflection_native.ps1 | 25416 | 64B6ECAB3F911C40EA2E7CC424DC522B60E55B94F3F7CCA79C9CE5FEFAC79303 | d89b6790fb6859d1ff436d4c9789e7d3018b7fbc |

冻结 `tests/ProjectileReflectionClientAuthorityTests.cs` 仍169841B/
9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32；
`src/EtgMultiplayerProjectileReflectionCallers.cs` 仍70996B/
4B2AF2F2F32A5A7946E210ABCE4959F6A93E22B7A846335162F36D427C5192B7；
`src/EtgMultiplayerProjectileReflectionNative.cs` 仍127634B/
1606E1EBABEE166DCBE0B9ECD6C4E3602E7D245D45D9BB82C39ACCB6FB0BFFEC。
未跟踪 `docs/current/issue17-dsh-authority-review-20261012.md` 是60195B/
B5B62EF6808F79A606E5E53D7073EB42E927ABD22EADDF1009CA04E3BF6CC318的旧DSH报告，
仍待独立审查，不混入此次九路径；无关工具不纳入，不重复外部a22的55路径。

下一阶段由原A在g14真实证据之上继续Range/Gun实际形状及嵌套接触独立账目，
先主审静态接受，再独立按client47/0、native225/0、当前源码原3条退休反例验证。
K2已本人结算/保留和三Host接受不重开；本轮没有部署，完整Goal仍未完成。

## 2026-10-14：外部非A非K2归档的独立接收回执

refs #4 refs #6 refs #8 refs #9 refs #11 refs #13 refs #14 refs #21 refs #22。
#4评论812为集中记录，不逐Issue重开评论或改变验收状态。

收到用户外部归档通知后，主审重新 `git fetch origin`，核实
HEAD=origin/main=`a22fceabdb01f1369e4d98fa63d57f8df324a187`；
此前远端main及Gitea提交API也已核为同一SHA。直接父提交为本会话
`69dbc3ff0ff0214ab178153149481d855d604e05`，两次推送串行落地。
用户通知给出55条显式路径；主审从真实Git提交独立计得72文件、28451增/418删，
其中 `tests/fixtures/sync-mechanism-inventory-20261013/` 展开18文件，
唯一src为 `src/EtgMultiplayerRoomVisibilityDiagnostics.cs`。完整文件清单以
该不可变提交为准，不另复制一套载体或重新暂存原55条路径。

主审逐个比较父/子提交，四份当前文档Git blob均相同：

| 路径 | 父/子提交共同Git blob |
| --- | --- |
| `docs/current/PROJECT_STATUS.md` | `c6db9be187358f11cc0ae1eff8d3e44bbc1033ab` |
| `docs/current/NEXT_GOAL.md` | `80fb0199ed87ddb0206a6b8bb1499f05c0558959` |
| `docs/current/DSH_HANDOFF_20261013.md` | `f24b55f9c5f4c95701be5ba3240ba51b0e7bc156` |
| `docs/current/dsh-independent-review-20261013.md` | `9c7439fb9096f19e6d50a7b7a4cdeb5111b2eb06` |

独立运行 `tools/sync_gitea.ps1 -Check` 得到
`PASS: 2223 files; 73858968 unique blob bytes checked`，暂存区为空。
17份审查记录、测试载体/runner、机制清单夹具、两工具和实现台账的入库性质
仍为WIP检查点；没有独立重测、新增通过或验收，不能以仓库检查代替产品验证。
后续修改只在该提交之后追加，不reset、覆盖、rebase或重复提交这批载体。

`tests/ProjectileReflectionCallerTests.cs`、`tests/ProjectileReflectionNativeTests.cs`、
`tests/ProjectileReflectionLeaseDiscoveryTests.cs`、两个client_authority/native runner
及 `docs/current/issue17-dsh-authority-review-20261012.md` 未包含，仍由本线处置。
bill、watch_bili_context、fetch_palettes、build_palette_gallery等无关工具不纳入。
原A修正版两runner此时只读语法检查已通过，尚未做独立安装诊断；
冻结client47/0、native225/0、当前源码原3条退休反例的门不变。
K2三Host已接受且本人结算保留，不重开。本次无新增编译、测试、诊断、删除
或部署，新增测试占用0B到0B；完整玩家可见机制与效果同步Goal仍开放。

## 2026-10-14：原A安装捕获候选的静态控制流复核

基线HEAD=origin/main=`725f8b60bf5ea3a1b37c44e504a3c9c380fa7d7c`；
#17评论799/800登记范围、反馈与验收边界。主审只做静态审查、身份核对及协调，
未修改四个候选文件，也未编译、诊断或运行业务套件。

### 最后交付身份与语法结果

| 路径 | 字节 | SHA256 |
| --- | ---: | --- |
| `tests/ProjectileReflectionCallerTests.cs` | 38253 | `7EC8F21087743D2A6FC69DE1EBC33543040EF0FDED7CC59BEB1E8EE3E551093B` |
| `tests/ProjectileReflectionNativeTests.cs` | 51350 | `3EF71D36A188D8894DB945D47D24A96D129ECB781BD37120B2E5FF2B0D6E35B2` |
| `tests/test_projectile_reflection_client_authority.ps1` | 48166 | `C2754A95C576136A77C24161366037C25685384465D1ADA55E650D488EE3129F` |
| `tests/test_projectile_reflection_native.ps1` | 24854 | `3DBDAF2987E0458BAAB7597DA4AF6CAE6C1F9228EBD898F9C68A4D80354AA122` |

主审使用 `[System.Management.Automation.Language.Parser]::ParseFile` 只读解析，
两个runner均返回 `哈希文本中不允许重复的键“checks”。`，没有执行脚本。
原因是新增按模式初始化的checks后，原有checks=0仍在同一哈希中。
诊断执行标志也不得预填true或以false断言部分安装从未执行；失败必须明确未知，
只有真实PASS/INSTALLED=1且fixture exit0才能置true，业务模式原语义不变。
`msg_64878e7869cd` 已由原A在pwsh-712实际读取，pwsh-713开始只读定位；
当前候选未接受，主审不运行语法失败版本。

### 已看到的接点与边界

- `ReflectionEntryCapture.Run(string[] args, System.Func<string[], int> entry)` 从outer
  保留异常链，逐层UTF8/base64记录type/message，最多8层并由实际剩余链决定truncated；
  不调用异常ToString或StackTrace，正常透传原返回码，捕获返回70，缺入口返回71。
- 两runner在缺摘要判定前挂入captureRaw/result.capture，逐层保存已解码证据，
  标记或base64错误保留parseError，不把截断链标为complete。
  targetType/targetMethod/targetTailName无法由入口证明，保留unknown及原因。
- `RunNativeHookInstallOnly()` 只调用真实 `Plugin().InstallProjectileHooks(harmony)`，
  成功写安装标记，失败写标记后原样 `throw;`；client包装复用有AssemblyResolve的
  `ReflectionNativeTestEntry.Main(string[] args)`，不绕Resolver制造加载异常。
- 安装模式与ExpectFailure/ReviewRetirement互斥，不能落入业务套件。
  两模式共用原输入/生成源码散列核验，capture先于安装判定；安装marker必须唯一且
  PASS/INSTALLED=1或FAIL/INSTALLED=0一致，成功还须fixture exit0。
- 完成回执已接入PASS_INSTALL_ONLY_DIAGNOSTIC映射；诊断失败在结果、关闭围栏及
  完成回执之后非零退出。既有进程、输入及Temp清理围栏未放宽。

这些是源码静态结论，不是捕获协议实跑验证、安装通过或业务测试通过。
冻结 `tests/ProjectileReflectionClientAuthorityTests.cs` 仍169841B /
`9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32`；
`src/EtgMultiplayerProjectileReflectionCallers.cs` 仍70996B /
`4B2AF2F2F32A5A7946E210ABCE4959F6A93E22B7A846335162F36D427C5192B7`；
`src/EtgMultiplayerProjectileReflectionNative.cs` 仍127634B /
`1606E1EBABEE166DCBE0B9ECD6C4E3602E7D245D45D9BB82C39ACCB6FB0BFFEC`。
最新正常g13仍47/1，唯一嵌套接触账目失败未修，真实历史安装异常Message仍未知。
静态预读的全局replay围栏只是后续取证线索，不能充当本轮运行根因。

### 正式磁盘与清理

只读Get-Item/Get-FileHash核验
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\plugins\EtgMultiplayerMod.dll`：
3824640B，SHA256=`0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`，
LastWriteTimeUtc=`2026-10-12T13:14:19.2735562Z`。此身份与旧V47预发布DLL不同，
本轮未写入、部署或启动游戏，不沿用旧文档“正式插件仍为已接受版本”的结论。
本轮没有新增测试输出或临时运行副本，新增测试占用0B到0B，无删除、
PrepareManifest或ApplyPlan；既有输入、结果和回执保留作活跃身份与失败依据。
K2已本人结算保留且四载体归档，不重开；原A及完整玩家可见同步Goal尚未完成。

## 2026-10-14：K2四个已接受载体的原样归档

基线HEAD=origin/main=`d53618aa34c4c3ecfcb4ce72ffe9896e70bb6960`；
#8评论791登记范围、身份与验收条件。主审不编辑下表四个文件，只把已接受且
尚未入库的载体及时原样保存。K2已本人结算并保留终端，本轮未派新工作。

| 路径 | 字节 | SHA256 | Git blob |
| --- | ---: | --- | --- |
| `tests/CannonbalrogSmokeCaptureTests.cs` | 13776 | `B8B18B16E7BB2CC3F8AC939B534ED57756F701E88CCB02163E32B9AB0F8FC739` | `97d0261566083ba4291131dc6d8e096f9bd4da55` |
| `tests/test_cannonbalrog_smoke.ps1` | 115401 | `F8D2A42E3BB8D67FC4B1FD3E1BE645E026051A56096A681440BF0F560320095B` | `1f571b3ec005bd253032ddef6abaece67a88a8a3` |
| `tests/test_demon_wall_death.ps1` | 119689 | `7606456BCFC8DFEB48284F417AEB67B742C1D150D9A3260F2A348D01C4EAA767` | `571af0d514c678558afa73c102a3ac5c9c63a565` |
| `tests/test_mine_flayer_trails.ps1` | 120364 | `86D1EE5D0C5ECEBED7A619EEA4C9FDC58334BFA49D1C04D0A69EBB9CD7120287` | `2f96f71adffc9a2f7394edbe9215dfb6b6465fc3` |

现盘与下列已接受轮次真实输入逐个SHA核同：

- Cannon第6轮：`C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-929fb69ef22245b2bfa8770328012bc3\frozen-CannonbalrogSmokeCaptureTests.cs`
  及同根 `test_cannonbalrog_smoke.ps1`；611/0、254变异、runner0。
- Demon第3轮：`C:\Users\17559\AppData\Local\Temp\etgm-k2-dw-4a173a0d870f421ebe9fbcc90226095c\test_demon_wall_death.ps1`；
  564/0、256变异、runner0。
- Mine第3轮：`C:\Users\17559\AppData\Local\Temp\etgm-k2-mf-c99d3406b17945ac8fee4c4e4a1f41d3\test_mine_flayer_trails.ps1`；
  721/0、247变异、runner0。

四载体相对基线合计3595增/180删。捕获夹具13行增量验证Clear后generation token
不可复用null及旧continuation不得继续采样；三个runner包含已接受的输入/进程/
文件身份围栏与即时清理接线。归档前限定路径diff空白检查通过；只读PowerShell AST
解析三个runner均无语法错误，未执行脚本。既有已接受完整字节身份是归档依据，
不把静态语法检查或旧轮结论冒充本轮功能/原生验证，也不声称所有当前产品输入已核同。

接受边界仍是既有离线功能、仅API编译与证据清理；Mine缺独立生成前落盘回执的
格式缺口经用户等效接受，不补录、不重跑、不动旧根。V04/S2仍未验，本次不是
#8全部完成、当前四端原生通过或完整Goal完成。输入、结果及回执继续保留作活跃
归档身份证据；本轮新增测试输出0B→0B，无删除、部署或游戏启动。

### 原A并行静态反馈

第三增量仍未接受：depth直接强转可跳出解析；坏marker且层可解码时可能残留
“no exception”；未证截断仍默认false；截断原因解码失败未明示。已在
`msg_1e22aa800463`逐项反馈；`msg_adf0c1ba0551`明确两个runner是csc选入口后
直跑exe，并要求完整实现真实仅安装模式。A在pwsh-694读到
`delivery_a126704571d9` 两条消息，仍只授权四文件静态修补、禁止自测。
真实InvalidOperationException Message未知，g13正常client仍47/1。

## 2026-10-14：K2本人结算核验与A第二增量静态复核

本轮基线HEAD=origin/main=`80132886a3e2f4399aa244804f5a5523cd5f6213`，
fetch成功。#8评论782、#17评论783及#4评论784记录两个边界不同的小任务；
主审未修改产品或测试实现，没有编译、诊断、正常套件或游戏启动。

原K2本人 `term_0691afc8-4acd-46ac-b289-855cef8fe3f8` 发出
worker_done `msg_3c5b267d7f9e`，Task `task_0dc440580d38` /
Dispatch `ctx_6f82641bf874`，outcome=succeeded；worker-show证明
dispatch=completed、worker=succeeded/settled，完成及能力撤销时间均为
`2026-10-14T05:35:28.221Z`。不是主审代发，也未手工task-update。
主审核对全页合同、原终端及incarnation后明确保留，worker-retain request
`2bef6710-98dd-4a84-a014-633cf501b632` 返回retained/user_requested、
processAction=none；随后ack `delivery_c61884c3a748` 成功，下一页为空。
该终端继续保留，不释放、不复用、不派新工作。

三runner只读核同：Cannon115401B /
`F8D2A42E3BB8D67FC4B1FD3E1BE645E026051A56096A681440BF0F560320095B`，
Demon119689B / `7606456BCFC8DFEB48284F417AEB67B742C1D150D9A3260F2A348D01C4EAA767`，
Mine120364B / `86D1EE5D0C5ECEBED7A619EEA4C9FDC58334BFA49D1C04D0A69EBB9CD7120287`。
沿用Cannon611/0+254、Demon564/0+256、Mine721/0+247及runner0、CLEAR/DONE。
Mine独立生成前回执的格式缺口仍以用户接受的真实前/后回执等效处理，
不补录、不重跑、不动旧目录；V04/S2仍未验WIP，不是此次结算门。

原A第二增量主审只读身份如下，未视作测试通过：

| 相对路径 | 字节 | SHA256 |
| --- | ---: | --- |
| tests/ProjectileReflectionCallerTests.cs | 37717 | 474D563A03D3C83F35DE14FFE34ABFCE6B43D0BDBC8D9DDCDBB16A9ED672415D |
| tests/ProjectileReflectionNativeTests.cs | 49245 | 2D217DC35BE55828EE7252B526A4774707D9B79F94CBF12859F230BF042E2883 |
| tests/test_projectile_reflection_client_authority.ps1 | 39904 | D1EA2B04BBC0ECCFD5EF5631F644A7FCD86752114BF601EE3E3C2E3E576AC6EA |
| tests/test_projectile_reflection_native.ps1 | 16183 | ED818147924941DFFA9268F0AF41D742966E67275A6F55929162404E7C55A518 |

冻结客户端仍169841B /
`9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32`。
CallerTests:576已从outer起链，:590-596由入口输出截断及原因；两runner已在
缺摘要throw前挂captureRaw/result.capture。但client:412-417/native:148-153
仍将缺失截断marker默认false、重复True当有效；异常marker不唯一会保留
“no exception”假结论，未解码截断原因，levels直到全层成功才挂入。
仅安装模式也未落，因此本候选未接受，不独立运行。

第三轮 `msg_9d1110baeb60` 正常发往原A Dispatch，自动重定向其子Run；
要求修上述判定并完整补齐两runner的真实InstallProjectileHooks仅安装模式。
只允许原四文件静态编辑，不改src、业务夹具、断言、冻结客户端或清理机制，
不得编译、内存诊断、自测、提交或worker_done。一次读信提醒仅证输入接收；
随后pwsh-691确实读到 `delivery_1fb98b5da9f0` 中该消息完整正文，
并出现两个parser的实际编辑；候选仍未完整交付，不以此视为静态接受。

本轮新增测试输出及删除均为0，新增测试占用0B到0B；既有必要输入、结果、
回执及活跃WIP保留，没有待清理的新运行副本。g13仍47/1，真实
InvalidOperationException Message仍未知；原A、#8全体及完整Goal均未完成。

## 2026-10-14：第6代主审接管与原A捕获范围登记

本轮关联#17评论776。已读用户附件、父目录/仓库规则、当前文档和实时Gitea
开放Issue、重点评论、里程碑、最新提交及Release；fetch成功。
HEAD=origin/main=`0ecd8f2e28c54942571619903ccb740c7bc17561`，
指定28文件的代码归档 `46fdee42b45ba5b990cb3cd8e3e2cd0f6dfcd6d6` 已确认。
其余tests/tools/新源码与专项文档WIP未被覆盖、暂存或当成已验收。

真实协调者 `term_791120cf-985c-437e-a9a6-4c4b31dd54b1` 正常run-use原
`run_d6efcfa69096`，consumer_generation=6、legacy=0；
request `dbed9fbc-f9e0-4784-8b18-909f3314ab20`。没有冒用旧主、新建Run、
takeover-legacy或新增/重启/替换DSH。原Run本次check为空不证明子Run或Task完成。
一次对A的check --peek被consumer_fenced拒绝、effectsApplied=false；
没有冒用重试，后续使用inbox/terminal只读接口观察他端。

恢复消息 `msg_9a2706405ee2` 以当前真实身份发往 `dispatch:ctx_26247a4990b9`，
不带--from/--run，实际重定向至 `run:run_4566fdc3b35d`。
一次terminal读信提醒返回input_accepted、provider=unsupported，
request `dd1ec2be-de1c-4c03-9f57-7ebd14fe1b53`，仅作输入回执。
随后原A的真实pwsh-686读取delivery_738e30c6e24c内该消息完整正文，
才确认读到。未把旧任务表、静默、PTY live或入队当作有效工作/完成。

接管前主审只读核对四文件及冻结输入，字节/SHA256如下：

| 相对路径 | 字节 | SHA256 |
| --- | ---: | --- |
| tests/ProjectileReflectionCallerTests.cs | 37097 | 207EFE6D33D794B3D26C623A8A131ED0E6889669FD66831391822690A66EFC48 |
| tests/ProjectileReflectionNativeTests.cs | 49245 | 2D217DC35BE55828EE7252B526A4774707D9B79F94CBF12859F230BF042E2883 |
| tests/test_projectile_reflection_client_authority.ps1 | 35760 | 9FC7FA867584628884332EA97DCA3AB353A1FAAD59A6612E78949735469859A1 |
| tests/test_projectile_reflection_native.ps1 | 12039 | B700125AF2B24C82B7E493CF56E1370B2F39CF5E4A474D3E9DEDF688CACFB663 |
| tests/ProjectileReflectionClientAuthorityTests.cs | 169841 | 9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32 |
| src/EtgMultiplayerProjectileReflectionCallers.cs | 70996 | 4B2AF2F2F32A5A7946E210ABCE4959F6A93E22B7A846335162F36D427C5192B7 |
| src/EtgMultiplayerProjectileReflectionNative.cs | 127634 | 1606E1EBABEE166DCBE0B9ECD6C4E3602E7D245D45D9BB82C39ACCB6FB0BFFEC |

现盘旧捕获在CallerTests:571先剥离TargetInvocationException，
:575链长上限8却未给truncated；两个runner仍先在缺摘要处throw，未落result.capture，
仅安装模式也未接入。此为候选缺口，不是产品测试失败或新异常实证。
原A仅获上述四文件静态编辑许可：保留Main(string[] args)/原返回码，
outer起始链及显式truncated、不用ToString/StackTrace、缺证据字段unknown+原因、
摘要throw前解析CAPTURE_*并落result.capture、调用真实InstallProjectileHooks的仅安装模式。
禁止其编译/内存诊断/任何套件；禁止改产品、业务夹具、断言、冻结客户端或清理机制。

主审静态接受后才独立诊断。真实InvalidOperationException的Message仍未知，
未重现须诚实记录，不制造旧崩溃。g13仍47/1，正常回归门保持
client47/0到native225/0再到当前源码原3历史退休反例。
K2三Host已按#8评论760/763接受，不重跑或补录；两原Task仍无accepted worker_done，
资源user_owned/retained不授权释放。完整Goal、真实四端/原生及发布边界仍开放。

本轮尚未编译、运行诊断或测试，测试新增/删除均0文件0B，清理前后0B到0B。
未动旧local/Temp、正式插件、游戏资源、存档或配置。每一后续实跑轮继续逐轮
保存真实输入/退出码/结果身份，立即按授权清理并单独记录占用，不沿用旧目录。
本节和另三份当前文档将以四个精确路径同步，不携带候选代码。

## 2026-10-14：用户要求先归档，28文件检查点核验

用户要求在任何进一步A验证前，先提交指定5项未跟踪测试与23项已修改src。
本轮仅做归档及入库安全/范围核验，不运行测试，也不因候选未完成而延后提交。
原A已实际读取msg_d649c7ecac79并确认全部编辑/运行停止；不是仅凭消息入队判断。

实际代码提交 `46fdee42b45ba5b990cb3cd8e3e2cd0f6dfcd6d6`，
父提交 `07c84d7aa1831da0f0e16729ca92b14e3ff8e3f1`，提交时间为
2026-10-14 12:54:22 +0800。提交信息：
`wip: 保存五项客户端测试载体及23项源码检查点 refs #17 refs #4`。
使用 `tools/sync_gitea.ps1 -Message <该信息> -Paths <下表28个字面路径>`；
同步工具返回1个待推送提交已检查。#17评论769及#4评论770记录实际结果。

提交实际为28文件、8809行增加/419行删除；git diff-tree清单与下表集合完全相同。
提交前逐项读取字节、SHA256与Git blob；提交后28项Git blob与提交树逐项一致，
工作区文件字节和SHA256也全部未变。下表为现盘原始字节的SHA256，不混同Git blob：

| 相对路径 | 字节 | SHA256 |
| --- | ---: | --- |
| tests/ProjectileReflectionClientAuthorityTests.cs | 169841 | 9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32 |
| tests/test_projectile_reflection_client_authority.ps1 | 35760 | 9FC7FA867584628884332EA97DCA3AB353A1FAAD59A6612E78949735469859A1 |
| tests/test_projectile_reflection_client_authority_memory.ps1 | 12150 | 43994FAEC9A85AD60DEFB697155BBC289F6E655F7DB1CDF132DA77D5A203B72A |
| tests/test_projectile_reflection_client_wire.ps1 | 13186 | 9F333FC434B46397974F2145144A3EF1CFCB2AEBA2EC63B013F42074A49CDDE4 |
| tests/ProjectileReflectionClientArbitrationWireTests.cs | 18454 | 70A32588699F25E6E057BB135353552F232ADFA1A4E883771E446BEC19CF5BB1 |
| src/EtgMultiplayerActiveEffects.cs | 216673 | FFD5766270249928585D71572DF5CF727FF84A6D81FA366920A71716D868C3B5 |
| src/EtgMultiplayerBlanks.cs | 63685 | 634EAD929B225050A29C863988CFE39D5FDDBA81057068D7853204766B8BB9B3 |
| src/EtgMultiplayerCannonbalrogSmokeHost.cs | 9303 | B357EDAF06DD639C05D165925143F71FC4BB922B18E3D627433DE484BECEB137 |
| src/EtgMultiplayerCompanions.cs | 107675 | 6B79D37B0BA06077BD3DA8DB72BCDD48FCE50AEEA159BA30B85F832D78AF6CB4 |
| src/EtgMultiplayerCompanionsWire.cs | 24067 | C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB |
| src/EtgMultiplayerDemonWallDeathHost.cs | 8303 | 00F6FBDBF8B42AC897290EFACB7E2AAE97388CF9FC7F5432AB562C46B7765D0F |
| src/EtgMultiplayerGoop.cs | 114796 | A22A1DB3B4B1AD9796042FF3DAC3A6D52076EAFC181797B44E9B8AEB4DA6C10B |
| src/EtgMultiplayerGoopBaseline.cs | 108721 | 5E97F7F36AE55448A62DE79DFCA62F77E1BAACC71830F4A03927413667426058 |
| src/EtgMultiplayerGoopWire.cs | 48470 | DA9EC7D6BD5E6F4A522DE12187D414861EEB239AA57EBC888464C6E1DC60A7FA |
| src/EtgMultiplayerMineFlayerTrailHost.cs | 8159 | DDDFC563D0F8B56B76D2324DAC5C1BD4961D8842D51F9EF99CED9A6F8F04B5CF |
| src/EtgMultiplayerMod.cs | 448488 | E2B54D89466621D26B7E319D9533B2AD5A875343B3E08058D35AD1EF1D1BECC2 |
| src/EtgMultiplayerPickupState.cs | 14956 | 9C4A8BC84BA73AAFD22A0AC2FA93D1E6263F73866F3603C11D396A68F932711A |
| src/EtgMultiplayerProjectileReflectionCallers.cs | 70996 | 4B2AF2F2F32A5A7946E210ABCE4959F6A93E22B7A846335162F36D427C5192B7 |
| src/EtgMultiplayerProjectileReflectionHandoff.cs | 31599 | 778B19201B98BDE0DE9B2B25FDC7C1B5F86001D9EA1479B45E75FE81EE2FCF38 |
| src/EtgMultiplayerProjectileReflectionNative.cs | 127634 | 1606E1EBABEE166DCBE0B9ECD6C4E3602E7D245D45D9BB82C39ACCB6FB0BFFEC |
| src/EtgMultiplayerProjectileReflectionReplicas.cs | 11884 | C16483A79077DA1CE7A4AD33FC5AF4E1C5B65E3DE43E1DEF8D55435A811F6293 |
| src/EtgMultiplayerProjectileReflectionTransport.cs | 25117 | C70963992F87CE22B9BEE7AA73497486DBBE10E8178B10F80A75C7864BBA55C1 |
| src/EtgMultiplayerProjectiles.cs | 81385 | 25E55254C1193CFC459EC22A7E62F5DB93398EDE05FFEB592C65AF396BB274EA |
| src/EtgMultiplayerProtocol.cs | 87415 | C3C742C425D414FEA4EAA8FDC2D5D4554D148A542AA25E744F0968699AA13AA6 |
| src/EtgMultiplayerRoomPresentation.cs | 28665 | E59E9F7D213A3DF8A584C441DF74EC10377549088B4BCEAAB56C515F879CAD8C |
| src/EtgMultiplayerRooms.cs | 49180 | 98725AD78E8C81833AB1A3FF50892AD8042538E2C45CB0004349F165263AA766 |
| src/EtgMultiplayerWorkScheduler.cs | 57580 | 1ABC739CC8627FDB7ED6A1C41CF3094EF01BF4C34D113153F0621D00300DC2D4 |
| src/EtgMultiplayerWorld.cs | 87714 | 011A77AC65888A60DDDDE264B53D31EC687504B8DF17530F5A8C03EF6EEF4F87 |

独立执行git rev-parse HEAD、git rev-parse origin/main及
git ls-remote --heads origin refs/heads/main，三者均为代码SHA
`46fdee42b45ba5b990cb3cd8e3e2cd0f6dfcd6d6`；暂存区为空。
提交后五项测试已跟踪，23项指定src没有未提交差异；其他WIP原样保留。

明确未纳入本次28文件：`tests/ProjectileReflectionCallerTests.cs`、
`tests/ProjectileReflectionNativeTests.cs`、`tests/test_projectile_reflection_native.ps1`，
以及未跟踪 `src/EtgMultiplayerRoomVisibilityDiagnostics.cs` 等其余现有WIP。
新client runner的包装入口属于CallerTests中的未提交改动，房间源码也有未纳入的
诊断依赖，所以本提交只是用户点名范围的现状归档，不声称干净克隆可独立构建。
未擅自扩展提交清单，没有回滚或覆盖其他修改。

验收边界保持：本轮未运行编译、内存检查、诊断或正常套件，无新测试结果。
#17评论766的捕获缺项和未经授权自测记录仍有效；历史pwsh-682只保存了
外层组合工具退出0，内层脚本退出码未单独留证，不能根据原A再次自述补推。
实际InvalidOperationException尚未捕获，不能猜测触发的守卫。
47/0、225/0、当前源码原3条退休反例仍待后续按序验收，冻结客户端字节未改。

本轮无生成测试目录、无新增清理或旧目录操作；没有部署、游戏/原生方法执行、
新增DSH、代worker_done或释放终端。K2三Host认可不重开，完整Goal未完成。
四份当前文档在代码检查点之后单独精审同步，不追加到28文件代码提交中。

## 2026-10-14：按用户调整硬门确认K2三Host收尾完成

对应#8评论760。最新用户明确接受Mine第三轮清理前/清理后两张真实回执，
作为该轮生成前证据的等效凭据；缺失“独立生成前落盘回执”如实记为格式缺口，
不因此扣留通过。评论752严格BLOCKED及下面同口径记录已被本次接受覆盖，
仅保留历史，不改写旧回执、时间、结果或目录，也不外推其他轮次豁免。

本次只读取已有评论及复核三个runner现盘字节/SHA，没有重跑、补录、清理、
产品或测试修改。接受的既有三轮：

| Host及轮次 | 检查/失败 | 变异全部符合预期 | runner退出 | 输入/子进程/删除项 | 证据 |
| --- | --- | --- | --- | --- | --- |
| Cannon第六轮 | 611/0 | 254 | 0 | 77/511/1043 | #8评论708/709 |
| Demon第三轮 | 564/0 | 256 | 0 | 74/515/1048 | #8评论693/696 |
| Mine第三轮 | 721/0 | 247 | 0 | 77/497/1014 | #8评论721/729/752 |

三轮PASS/CLEAR/DONE成立；Cannon/Demon认可不动。当前runner身份均与接受时一致：
- `tests/test_cannonbalrog_smoke.ps1`：115401B /
  `F8D2A42E3BB8D67FC4B1FD3E1BE645E026051A56096A681440BF0F560320095B`。
- `tests/test_demon_wall_death.ps1`：119689B /
  `7606456BCFC8DFEB48284F417AEB67B742C1D150D9A3260F2A348D01C4EAA767`。
- `tests/test_mine_flayer_trails.ps1`：120364B /
  `86D1EE5D0C5ECEBED7A619EEA4C9FDC58334BFA49D1C04D0A69EBB9CD7120287`。

Mine既有完整命令如下，仅记录历史命令，此次没有执行：
```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_mine_flayer_trails.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-mf-c99d3406b17945ac8fee4c4e4a1f41d3"
```
runId=`201ee320920d45a5acbad37caad40acc`，直接runner0，159.8721082秒。
77项输入、497个子进程和1014项删除凭据核验一致，247变异全部checks721、
exit1、failures>0，无FAIL-UNEXPECTED；基线0失败来自当轮stdout，不从缺失字段推定。
原结果：
`C:\Users\17559\AppData\Local\Temp\etgm-k2-mf-c99d3406b17945ac8fee4c4e4a1f41d3\result.json`
173514B / `67D112FAF831E2F2184BFF73FED39B738FC3C9DE0BE3F6ABB90A8F2D5A685B29`。

格式缺口的真实时间不变：adapter完成于`2026-10-14T01:40:04.6916156Z`，
清理前回执写于`2026-10-14T01:42:39.5234222Z`，不能称其独立落盘早于生成。
当时adapter的249项消费者包含248次编译及清理前最终报告读取，
最终result使用已读缓存；生成、用途、身份、删除的已有核验仍有效。
此次仅依据用户明确授权接受两张回执等效证明，不伪造新的生成前记录。

历史清理账保持：1050文件50597960B，加pre回执5333840B，删除1014文件
48678574B，余37文件7253226B；再加post回执8052563B和result173514B，
最终39文件15479303B。这里只引用原轮结果，没有重新测量或续删；
先前失败、UNKNOWN及所有旧目录不动。

结论：K2三Host收尾完成。范围是离线功能、真实API仅编译及输入/子进程/
报告消费/清理证据闭环，不等于整个#8、原生验收或完整Goal完成。
V04/S2仍为未验收WIP，不属于此次门槛；无原K2本人worker_done的新证据，
此次不代结算、不释放终端。A的真实异常捕获与47/225/当前3验收保持。
只将#8及四份当前文档按同一结论精审同步，并另核HEAD=origin/main。

## 2026-10-14：g13A1实测闭环，冻结客户端与守卫捕获前置门

对应#17评论751/753、#4评论754；此次只补四份当前文档，不修改产品/测试。
g12三项崩溃已在#17评论736及提交
`9a3d2b264df5053e7c1699aff8f88d4b89ffb728`闭环，仍未恢复实际守卫Message，
不能把静态列出的四条throw或事件1026当成已命中证据。

g13A1命令原文（#753显示时的换行不改变此路径）：
```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_client_authority.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-client-main-20261014-g13-main-e487cdbd"
```
实测47/1，compiler0、fixture1、直接runner1，4.0734239秒，唯一失败：
```text
FAIL a-body-driven-nested-contact-keeps-its-own-account: The nested contact did not open an account of its own.
```
全部47检查名称及顺序保持；相对g11的parent-tail-before-grant、local-entry、
Range real count三项转绿，nested仍失败。最初四历史红例均PASS，不算整套通过。

75项事前输入清单在#751，全部与identity/sourceFence/现盘SHA和字节相同；
当前关键身份：
- `src/EtgMultiplayerProjectileReflectionCallers.cs`：70996B /
  `4B2AF2F2F32A5A7946E210ABCE4959F6A93E22B7A846335162F36D427C5192B7`。
- `tests/ProjectileReflectionClientAuthorityTests.cs`：169841B /
  `9BF7756310570593C92C52D2F5AEE49041916EDD24698E35D0284BDBA164FA32`，本轮完成前冻结。
- `tests/ProjectileReflectionNativeTests.cs`：49245B /
  `2D217DC35BE55828EE7252B526A4774707D9B79F94CBF12859F230BF042E2883`。
- `tests/ProjectileReflectionCallerTests.cs`：33659B /
  `737E45AFFA0EC46932B7BCB7DB105491F9AD6CB2DE7066150FE73BB83E9C5303`。
- `tests/test_projectile_reflection_client_authority.ps1`：35757B /
  `89B53730E283AE2648643076E73357CF31B098695A95D4980A4731D806130170`。

runId=`72d598e3-84cb-443c-b068-9f3d547e1cd7`；producer6724，
真实Start=`2026-10-14T02:59:04.9687805Z`，
Complete=`2026-10-14T02:59:08.5492236Z`，outcome=FAIL、notProduced空。
compiler17756与fixture19296均登记、退出、限定EOF、日志身份核同；
identityVerified/sourceFenceIntact/processesExited/finalizedClean全真、closingErrors空。
结果文件：
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-client-main-20261014-g13-main-e487cdbd\result.json`
57252B / `95FF62119445DDD1EB84A479F09A82C1FA01624060290FC1AB454F754183EB30`；
test.log2879B / `784BF8DF4DDDFD05F77ADAC1A8FA9E4ADC44722AC29EADF8A5242924508A7B9B`。
run-start827B / `3F2DBE7576D47B5DC29F869A5F28E0604084494613D8423095893D464693C3E4`；
run-completed1387B / `CA70092F74FFE10A74D876E85F8C86943798317D2D1E8C19D84DEDE39A65785A`。

Temp `C:\Users\17559\AppData\Local\Temp\etg-reflection-b2886442c4be45f084e8e67faf1a5dd9`
由当轮runner清理417262→0B，主审确认不存在。local六文件79304→79304B，
按ACTIVE_ISSUE17_EXCLUDED保留为活跃失败证据；无消费者、子目录或重解析。
未Prepare/Apply、删除local、补录或重试旧根；result.command空字段保持历史原样。

最新用户验收为client47/0、native225/0、retirement当前源码和原3历史反例，
按client→native→retirement；g13后两项尚未运行。先在非冻结夹具入口捕获完整
异常链Message与类型，带目标类型/方法/tailName写入test.log及result.json，
取得实际消息之前不得再开正常轮次。捕获必须跨越hook安装点，不能只包现有
安装后的try；172方法的DefineLabel修复不动，只靶向327与真实Range/Gun形状。
原A已读msg_d86a39fbc262，尚未开放实现；当前返回边证明未接受。

只保留K2已完成复核快照#8评论752，不并列推进：固定Mine86D1/120364的既有
721/0、247变异、runner0与CLEAR/DONE不改写；生成前落盘回执门缺失，
收尾BLOCKED。Cannon/Demon认可不动、V04/S2停放，不补录旧目录或增加收尾代码。
完整Goal、原Task结算及所有未验收合同仍开放。

## 2026-10-14：DB5F 返回负控及 V04/S2 移植接入缺口

#17评论744绑定src/EtgMultiplayerProjectileReflectionCallers.cs，
65828B / `DB5F6448931BBB98E2B2140318F083524518501C2D69B7AE4061EA2DA1E67430`。
指定pwsh7.6.5零文件同语义控制确认直接count/V8临时量通过，
旧覆写及两ret不可达反例现已拒绝；新增形状仍误接受：
`ldc.i4.0; stloc.s V8; br.s Lret; [不可达ldloc.0; stloc.s V8]; Lret: ldloc.s V8; ret`。
492-500只按文字向前找store，未证明可达；实际返回0而retCount=countedRets=1。
这不是执行产品或Harmony的证明。msg_da84c7b31f83交原A窄修真实标签路径，
保留计数/tail/断言/优化参数及全部负控；没有主审产品编辑或正常套件。

#8评论745绑定tests/test_v04_producers.ps1，
77006B / `9C6112CC70C8F964A07D174C2B7539A869E491BD1D2D2BD137C01E52D038ABAE`，
及tests/test_s2_integration.ps1，
76509B / `64F556BCBF6BA2579F25E8400053846511FDA051E27AC73203DBCC5ED56DF28A`。
19个安全函数的AST文本SHA与Cannon全部相同，两文件parse0，三Host身份未变。
但S2 1128/1136调用只给Path及compile/run字面量，缺真实输出/Role/Source；
AST与7.6.5参数绑定控制一致。V04 1168把string[]交给[string]也会折叠日志行，
日志来源还需真实childId。V04 1186/S2 1142的Export-Csv未登记生成。
V04 885的baseline在本runner未赋值，StrictMode抛错后903吞掉失败result；
S2同源trap丢统计，成功checks还固定null，而夹具实际输出pass/fail摘要。
V04 646-649/S2 638-641递归删除目录不符本次边界；两success的
realApiCompile=true没有真实游戏API编译支撑，不能扩大执行来填字段。
派生输入还须关联已读原/冻结源及抽取/clock账；日志消费区分内存和读盘。

msg_54849942aa4a已发原K2，完整消息和后续实际读码活动已核；
delivery_82888235b4c8处理后已ack，无本人结算或释放。
两runner仍由原K2修，三Host/fixture/src保持；未正常运行、生成输出或删除，
0→0B，无Prepare/Apply、补录或旧根重试。三Host通过不撤回，完整Goal不缩减。

## 2026-10-14：g12 第三项失败闭环及 K2 原 Task 范围复核

按#17评论735登记75输入，实际命令：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -ReviewRetirement -ExpectFailure -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-retire-20261014-g12-main-ea219210"
```

直接runner1，2.9003972秒，compiler0/fixture -532462766；
runner122报Missing or ambiguous native-hook fixture summary.。
result5723B / `DD658375CE6E359FF72E61A18E8B518E7BAD1BB3A2D67D19F847E7DE00BADA00`，
status=FAIL_EXECUTION_OR_VALIDATION，expectedFailure/retirementProposalReview=true；
checks0/failures空只是初值，未产生231摘要或四条反例，command空不补录。
test.log82B / `5A17F4B13137DB2D39786F28966EB3E887D038C6BEEBF4FB08F538E8BE96D5B0`，
只有Exception.ToString失败文字。#17评论736保存全部八文件及原事件栈。

runId=a07ebf50-2b0b-4c79-8e48-0e2994cb934c，
producer14564/start2026-10-14T02:02:45.4471251Z，
Start02:02:45.8148757Z、Complete02:02:48.2384522Z/FAIL/notProduced空。
Start866B/0118D040、Complete1438B/3A2A9D0E及两个真实输出已核同；
exe387072B / `6AB04889FB2DA69BDC9EEAAC669908827298D7E019C88EEEF05460E978B22E9F`。
75登记/current、35记录全匹配，native逐child/有界EOF账缺口仍披露。
Windows事件1026/Record62122/PID32016/02:02:48.2001889Z再次指向
TailTranspiler内InvalidOperationException经Harmony安装链，非已证明非法emitted IL。
本轮无Temp，local八文件439514→439514B，ACTIVE_ISSUE17_EXCLUDED；
串行CIM无消费者，目录/重解析0，无Prepare/Apply/补录/删除或旧根重试。
g12三项均真实尝试但无检查摘要，历史红绿不挪到本输入。
msg_b89d75afcd73解除原A固定，先修真实返回数据流、保持计数/tail合同及反例，
不改优化参数、断言或硬编码返回；继续七父/逐pending/Gun，主审再从A1验证。

原K2的实时task-list明确task_0dc440580d38同时包含三Host及V04/S2。
当前tests/test_v04_producers.ps1为42916B /
`587FB9A5189A4104C5128E54D659E035AB8412E51C67C3BFB70277E771B07D12`；
tests/test_s2_integration.ps1为42412B /
`0863E37892FAC833864CE7D6B32A169A50E422C803DDAC945461F8E0617B5E13`。
旧42/0与15/0绑定145DECFB/537BF117，旧独立记录已明确不验证后改csc.rsp围栏。
当前两文件parse0不等于安全；主审仅AST/源码读取，未运行或产生新文件。
V04 Fence318起、S2 310起先收集drift/hashProblem/toolProblems，
却仅以liveness=CLEAR及unproven=0开清理门，删除后才汇总前述身份错误。
V04 Cleanup260-315、S2 252-307按PASS/保留文件名前缀判断删除，
没有生成代次、实际用途、删除前SHA/bytes绑定；清理后才写回执且trap可再次Fence。
V04 Get-K2LiveConclusion216起仍以Get-Process的PID存在判活，未比较start。
这些缺口不因三Host新版本的成功自动消失，#8评论737记录0→0B静态拒绝。

msg_db5af60abe94仅解冻原Task内这两runner，要求复用三Host已验证helper，
覆盖全部复制/抽取/clock/log/CSV/回执和真实报告消费，保持Smoke/RegressionOnly、
时钟及断言，不递归删目录；新候选审后再正常运行，不恒BLOCKED或跳过来凑完成。
三HostF8D2/7606456B/86D1、fixture、产品及旧BLOCKED根保持不动。
原K2未结算，没有给完成者新任务，三Host既有接受不撤回，完整Goal仍开放。

## 2026-10-14：第三 Mine 完整通过及 g12 native 安装失败

第三Mine按#8评论721登记77输入，实际完整命令：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_mine_flayer_trails.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-mf-c99d3406b17945ac8fee4c4e4a1f41d3"
```

直接runner0，159.8721082秒；实际基线stdout721 checks/0 failures，
247个唯一变异均checks721/exit1/failures>0、无FAIL-UNEXPECTED，
11源集成门/API仅编译0，无安装游戏/Unity/Wwise方法体或正式部署。
成功result的mutants为数值247，mutationResults是247项数组；
不存在failures字段，基线0取实际stdout。#8评论729保存全部247摘要及39文件身份。
result173514B / `67D112FAF831E2F2184BFF73FED39B738FC3C9DE0BE3F6ABB90A8F2D5A685B29`。

真实runId=201ee320920d45a5acbad37caad40acc，497个唯一childId全部
PID/start/imageSHA/EXITED/drainComplete/streamsEnded，250 exit0、247 exit1。
首csc33064/start2026-10-14T01:40:04.9820682Z，baseline35132/01:40:05.2437102Z，
API31052/01:40:05.7575402Z，末replay-compare-a14188/01:42:38.315287Z。
77登记及27源输入核同；55工具账行对应51路径，包含重复runner及不同role，
前后完整多重集0差异、每行当前bytes/SHA和sha256After核同，八API全部入前置账。
主审曾用唯一path/role假设误报重复登记，已按实际多重集纠正，不是源漂移。

adapter唯一completed代次g1b2f75726c18，completedBy相同，8352B /
`FF88AF25C8C152F0629F9195BADBE7052266674CE11279419FF83DF57B82843D`。
01:42:39.5234222Z的pre-cleanup回执有249项消费者，含248编译及已完成的
final report nativeTrailAdapter读取；最终result使用相同SHA缓存。
86D1实际先Get-FileHash/Length、唯一代次/身份绑定及Add-K2Consumer，再Fence，
不是仅写用途文字而仍在删除之后读取。前轮715失败不改写。
前后PASS/CLEAR/ownedRootProven/cleanupGate成立，problems/unproven空。
预回执1050文件50597960B，加pre5333840B，删1014文件48678574B，
余37文件7253226B；加post8052563B及result173514B后39文件15479303B。
pre SHA=`C67C93A6D33F20CD4A863F7BF6789DE2C0DF0F0570AEFDC1FDEE8FEC87EB17E5`，
post SHA=`78AB2A9BC3F9815E66F519E91B9D02332B97B97FCE9EB06804E2E80AABB8E40B`。
1014项凭据/实际删除及38条前驱链核同，串行复查无消费者/目录/重解析，
保留输入及必要回执，无主审续删、补录或旧根重试；仅离线闭环接受。

g12第二项按#17评论727登记同75输入，实际命令：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-main-20261014-g12-main-b84ef709"
```

直接runner1，compiler0/fixture -532462766，缺少native-hook摘要；
result的checks0/failures空为初值，非0/0或225已执行，command空不补录。
result5719B / `1E52E4D77215C494387A4946BC857591F3A04515F72F00887EADA025A94A44C2`。
runId=ef62a963-9143-4de9-8a7c-cac2c67f5c39，producer19960/start01:40:45.5561192Z，
Start01:40:45.92053Z、Complete01:40:48.3848041Z/FAIL/notProduced空；
75当前/35记录、Start及两生成输出核同。native逐child/有界EOF缺口仍披露。
事件1026/Record62120/PID16348/01:40:48.3465386Z保存于#17评论728，
从TailTranspiler的InvalidOperationException经Harmony安装链终止。

仅Cecil读取本轮exe387072B/4BDE38BC及游戏Assembly-CSharp.dll元数据；
Cecil7AE47028、游戏C6C0ECA9及exe完整SHA读取前后不变，无方法体执行或写入。
夹具IL_00BB ldloc.0/00BC ldc.i4.1/00BD add/00BE stloc.0确实递增local0，
但0114 ldloc.0/0115 stloc.s V_8/0117 br.s 0119/0119 ldloc.s V_8/011B ret；
游戏00B4..00B7计数、00FD ldloc.0/00FE ret。当前455-479只接受直接返回，
拒绝夹具正常临时变量；纠正“计数槽不是0”推测，不改优化参数或删除合同凑过。
无Temp，local八文件439500B按ACTIVE_ISSUE17_EXCLUDED保留，无Prepare/Apply/重试。
msg_9acc3359e5ec要求原A保持输入待第三项；msg_c5549dc42ca6请原K2只读准备
最终报告、暂不结算。三Host、本人结算、候选归档与完整Goal不可混为一谈。

## 2026-10-14：g12 第一项在 TailTranspiler 安装阶段异常退出

按#17评论720登记75输入实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_client_authority.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-client-main-20261014-g12-main-626cdac4"
```

直接runner1，3.6525984秒，compiler0、fixture -532462766，未产生任何用例摘要。
runner386报`Missing or ambiguous client-authority fixture summary.`；
result的checks=0/failures空是初值，不记0/0或47已执行。
result57063B / `8BFE612F154D519B0FD98465570E58CF81C6863CB8C85EF0D8BF8458FB2CA715`；
test.log79B / `3D9F5C9EC297847FA5AF26F1C39ACE8AD4CDCB6BA1F910FE37C723F949F33911`，
仅含“由于 Exception.ToString() 失败，因此无法打印异常字符串。”。
Windows Application/.NET Runtime事件1026/Record62118/PID8984、
2026-10-14T01:29:46.3820179Z的完整栈已保存#17评论722：
InvalidOperationException位于ProjectileReflectionTailTranspiler，经
PatchProjectileReflectionTailCallSite/InstallProjectileReflectionCallerHooks终止。
不把这一明确抛出臆断为非法emitted IL。

真实runId=fe8978d0-65e8-4b70-9cdd-271fa5db12a3，producer21808/start01:29:43.3673755Z，
Start01:29:43.7312344Z、Complete01:29:46.9057764Z/FAIL/notProduced空。
Start828B/F2679C4E4ADA04F670326EDF6F7B91FCAEE67B4D7FC9A7D001ACA006F99A8B40，
Complete1386B/70616423CB080E3823C3E3DF7FCEFE35BE4B76891022A3419FCB1824A158CD74。
csc29944/start01:29:45.8620167Z/0，fixture8984/start01:29:46.0821846Z/-532462766，
均registered/quiescent、两流完整、有界EOF和日志SHA核验；75输入全部核同。
identityVerified/sourceFenceIntact/processesExited/finalizedClean为true，closingErrors空；
invocation.command仍空，不补写。Temp412414→0B，主审确认目录不存在；
local六文件76315→76315B，ACTIVE_ISSUE17_EXCLUDED，无Prepare/Apply/补录/重试，
路径消费者/重解析/子目录均0。原A保持输入，闭环后继续原顺序后两项，
原g11的47/4不冒充本轮结果，完整七父、其他候选与Goal保持开放。

## 2026-10-14：第二 Mine 完成247变异后因报告读取顺序失败

按#8评论714的77输入实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_mine_flayer_trails.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-mf-ad5ae084e1ed420d92312e3088c297a1"
```

直接runner1，156.3314598秒；baseline721/0、compiler0/fixture0、API仅编译0。
11项源集成及247条变异已完成，各exit1/checks721/failures>0，无UNEXPECTED。
实际1585先Invoke-K2Fence清理，1600的`(Get-FileHash -LiteralPath $nativeSnapshot).Hash`
随后报告`Could not find file`，目标是本轮NativeCustomTrailRenderer.cs。
result173743B / `FDE5BA29197ACC1A21DDF38DA2EDE0EE0EF2CB4B2996265165277A6888E4FE59`为FAIL；
其中failures=0仅表示baseline。#8评论715保存完整错误、247摘要与39现存文件身份。
adapter实际生成g5cebba56c856、8352B /
`FF88AF25C8C152F0629F9195BADBE7052266674CE11279419FF83DF57B82843D`，
248条消费者只有编译读取，漏了最终报告仍需读取文件的用途。
这是提前删除未来输入，不是未生成；不能用两个先前PASS阶段回执覆盖最终FAIL。

真实runId=67204544e1234869843b5d7e60bd2b73，497唯一子PID/start/imageSHA/EXITED/EOF完整，
250退出0、247退出1，无error/timeout。2026-10-14T01:07:07.9800775Z的
baseline-csc12136、01:07:08.2203418Z的baseline25048、01:07:08.6992347Z的API31052均0，
末replay-compare-a17132/start01:09:38.0687567Z退出1。
77登记输入未变，55工具链中的八API初末/当前bytes-SHA核同。
38条前驱genId/路径/旧SHA及结构化bytes绑定核同，1014项物理删除身份核同且现不存在；
但adapter未来用途遗漏，物理凭据一致不等于完整用途核验通过。

预回执5333379B / `7BB05904EDFD0D2CECEFB9D4E3664FD881DE0ED4E448D38EC7EEF053F4BE4475`，
后回执8052102B / `D924427E667C1F94F40786E308D2E354273E850120287B39B3507370C633F932`。
预回执前1050文件50596088B，加预回执后已删1014文件48678574B，余37文件7250893B；
加后回执和失败结果后39文件15476738B，字节守恒。无非主审CIM消费者/重解析/子目录。
主审只读审计并保留当前故障证据，不补录、续删、恢复重跑本根或重试其它旧根。
原K2仅Mine解除固定，修真实报告消费与清理顺序，保留nativeTrailAdapter字段、
247变异和所有安全门；新候选审查后再登记新根完整验证，不自跑。
无已安装游戏/Unity/Wwise方法体执行或部署，原A及所有候选和完整Goal继续。

## 2026-10-14：Cannon 第六轮同输入新根完整通过

按#8评论708登记77项实际输入执行，F8D2源与第五轮相同，未放宽身份或清理门：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_cannonbalrog_smoke.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-929fb69ef22245b2bfa8770328012bc3"
```

直接runner0，269.6985601秒，baseline611/0、compiler0/fixture0，
254变异全部exit1/checks611/failures>0，capture-generation611/1，
六项源集成及真实API仅编译通过。#8评论709保存全部变异与37文件身份。
result28759B / `1D5B80F3686BAD9D9FAFE822B714EA33F5A5CC7A54FE5074F57A730A69625491`；
该摘要与旧轮相同并非新运行证明，真实runId=f3fb8201eb4b40c08269715dc55d725f。
511唯一子均有PID/start/imageSHA、EXITED/drainComplete/streamsEnded，无error/timeout；
257退出0、254退出1。2026-10-14T00:38:07.3045526Z的baseline-csc35456、
00:38:07.5774357Z的baseline26916、00:38:08.4658524Z的API34284均退出0，
末replay-clear-bytes10392/start00:42:30.1148454Z退出1。
77登记输入结束未变，55项预后工具链中的八api-ref初末/当前bytes-SHA一致。

预回执5707416B / `6E15CE1DE98887B931232EAC95154F54E1FB7B488FAC48846836DFBCBA11DBAD`；
后回执8627236B / `6E39B9E64DAC95353710FC0456522CD09097581C6A90667E15C0B2FC736EC339`。
预后PASS、liveness CLEAR、无problems/unproven，cleanup DONE。
1043项删除均关联唯一完成凭据、SHA/bytes/genId/source及真实消费者，
38条superseded链前驱和旧身份核同，已删项现均不存在。
预回执前1077文件56811989B，加预回执后回收1043文件55047218B，
余35文件7472187B；加最终回执及result后37文件16128182B，字节守恒。
必要输入与证据仍保留，CIM消费者/重解析/子目录0，DONE不表示根空。
主审未补录、续删或重试旧根；第五轮UNKNOWN与79676892B残留仍是原结论。
真实API只编译，不运行已安装游戏/Unity/Wwise方法体，无部署或新DSH。

原K2 Mine FD3A/118492相对旧条件只窄修方法识别与顺序守卫。
主审显式调用指定pwsh7.6.5，按当前条件和AST字面量复刻12项纯内存对照：
正常源接受，错误实参、重复允许语句、重复清理、重复声明、错误签名、
删除/重复目标、额外return、实际清理调序、未知间句、移到映射删除后均拒绝。
没有文件输出或套件编译；该对照不替代完整Mine基线/变异/最终Fence。
已固定FD3A候选待新根运行，CannonF8D2与Demon760保持；K2未本人结算。
原A双投影夹具仍缺inner实际grant在outer回调内完成的证据，继续原合同，
所有其他候选和完整玩家可见Goal保持开放。

## 2026-10-14：Mine 首轮721/0后被调用点紧邻检查拒绝

按#8评论702登记77输入实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_mine_flayer_trails.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-mf-c9b85d3506094c27bef8cef3c3326ecb"
```

直接runner1，2.9469829秒，baseline721/0，baseline-csc/fixture/API-csc均exit0。
原runner1187报`Mine Flayer trail capture callsite integration missing`，
变异尚未开始，result.mutants=null，不能把721/0记成完整套件通过。
result554B / `15CAD9A6E96E6DABA9483080A7CA413A58034909414BA6FF489D18571A282185`；
#8评论703保存39文件身份及完整错误。
runId=e58f2235f5c3417d86bb141b901db6af；2026-10-14T00:18:53.7986533Z的
baseline-csc34268、00:18:54.0387497Z的baseline25544、00:18:54.5151659Z的API22168，
均有PID/start/imageSHA、EXITED/drainComplete/streamsEnded，无error/timeout。
77登记输入未变，55项工具链中八api-ref初末/当前bytes-SHA一致，无missing。

主审逐条件检查1184 tick组true、1185 lookup紧邻清Mine为false、1186首句清Capture为true。
实际src/EtgMultiplayerProjectiles.cs的RemoveHostProjectile在651查无return后，
652先RetireHostProjectileReflection(state.projectile)，653清Mine，654/655才移除映射。
同文件1303清Capture，1304/1305清Reflection，1306Streams、1307Sender；
原1202也要求Capture/Streams/Sender完全相邻，独立只读计算后续transport组7/8true。
脚本未运行到该组，静态计算不补写为当轮通过。原产品调用存在且顺序保持，
不能删反射清理来迎合旧文本检查，也不能改成不限定方法/唯一性的宽泛搜索。
原K2仅Mine解除固定，做窄顺序检查及删调用/调序/重复/移出方法纯内存负控；
其他runner及src不改，稳定身份后主审新根完整复跑。

预回执163447B / `BE360D0E1ECE101EDE4DCBEEA627C5380D164C33CFEE9ADBC0ECD271375278FC`，
最终回执197963B / `BB293A26C4686E90233E6E5AF932FD5E78F15836B5B4EAE7B703F46ACCFB78FA`。
预回执前62文件2530349B，加预回执后回收26文件667510B，余37文件2026286B；
加最终回执及result后39文件2224803B，字节守恒。
26项唯一生成/完成SHA/bytes/genId/source/消费者凭据和四条替代链核同，
已删项均不存在；FAIL/CLEAR、无problems/unproven，cleanup DONE仅指处置完成。
当前失败/必要输入与身份保留，CIM消费者、重解析、子目录均0；
主审未补录、续删或重试任何旧根。离线副本在测试引擎中执行轨迹算术，
真实API阶段仅编译，不执行已安装游戏/Unity/Wwise程序集方法体，无部署或新DSH。
原A与其余候选继续，三Host和完整Goal尚未接受。

## 2026-10-14：g11 退休231/16 与第三 Demon API 前置门通过

按#17评论692登记75输入实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -ReviewRetirement -ExpectFailure -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-retire-20261014-g11-main-5bbda4ea"
```

直接runner1，3.2724341秒，compiler0/fixture1，231/16。
13条非review失败与第二项逐字符串相同，另3条退休FAIL保持原原因；
`review-require-client-execution-waits-for-grant`仍PASS，未达到用户231/4。
原runner报`Retirement review did not reproduce exactly its three expected counterexamples.`，
没有改变期望、删除用例或倒退已修复产品。全部16条及八文件身份见#17评论694。
result7528B / `2FDF7F95FD323932728CA1E8F380A0457B86D6EDB6E4EBB2C1C649F03814127E`，
test.log12865B / `45058C548B263FB149957025B5D328073E12E56A3C9C49C8F6872CB5643B0CE5`。
runId=3d29131b-b453-4b69-b2af-c691761dcb9c，producer3340/start23:52:57.6003709Z，
Start23:52:57.9565946Z、Complete23:53:00.7585023Z/FAIL/notProduced空；
Start及输出、75登记/35manifest当前身份均核同，原native子进程账目缺口未补写。
无Temp副本，local8文件449492B至449492B，ACTIVE_ISSUE17_EXCLUDED，
CIM消费者/重解析/子目录0，不Prepare/Apply/补录/删除重试。
g11三项已顺序执行未接受，msg_657be020606f解除原A输入固定。
其后3D803D/75569夹具仅静态：Reached有写点，但旧delegate驱动仍绕过inline点，
不能把null/calls条件当真实参数准备；已要求明确两种覆盖边界并继续剩余合同。

按#8评论693的74项正确输入实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_demon_wall_death.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-dw-4a173a0d870f421ebe9fbcc90226095c"
```

直接runner0，129.1097851秒，baseline564/0、compiler0/fixture0；
256变异均exit1/checks564/failures>0，resource-collection仍564/1及`FAIL resource 14`，
声明次数2不变。九项源集成门与真实API仅编译通过；成功schema的mutants为数值，
完整256项在mutationResults，baseline0来自真实stdout，不从缺失failures字段推断。
result102149B / `A26A13A5A5163DD06CA62F45865B2473F9498AB44AC361B9EF8914ECFD66256B`；
摘要与第二轮相同，不用它单独证明新运行。#8评论696保存36文件身份和256摘要。
本轮runId=1814c66995b74eeeb47c2d7d566e6fac，515个唯一childId均有PID/start/imageSHA，
EXITED/drainComplete/streamsEnded完整、无error/timeout，259退出0、256退出1。
baseline-csc18356/start23:54:13.1538267Z，baseline26972/start23:54:13.4037932Z，
API33936/start23:54:13.7429198Z均exit0；末host-attempt-reset2172/start23:56:15.9674425Z/1。
74登记输入全部未变；55项预后工具链中八api-ref初末/当前bytes-SHA一致，无missing，
含0Harmony且不含Demon未用ParticleSystemModule；旧660/669遗漏不回填。

预回执5282722B / `B8385D0C00ACFF25A06ABC5ED01E5CE8179B31A3591CBE63772AD444160AFF7C`，
最终回执8039092B / `5F0F2F5A594F84B19ED070032D9FC57893963936D8329F0C18625F3F910F7B89`。
预回执前1081文件53214638B，加预回执后删除1048文件51320607B，
余34文件7176753B；加最终回执和result后36文件15317994B，字节守恒。
1048项唯一当前生成凭据/完成SHA/bytes/genId/source/消费者均核同且现已不存在，
32条superseded链唯一且旧SHA吻合；预后PASS/CLEAR，无problems/unproven，cleanup DONE。
DONE不表示根为空，未证消费者输入和必要证据保留；CIM无非主审消费者，重解析/子目录0。
未补录、续删或重试任何旧根；Cannon第五轮UNKNOWN不因Demon通过而改写。
闭环后继续Mine新根完整回归，原A继续实现，三Host与完整Goal尚未接受。

## 2026-10-14：g11 native225/13 与第五 Cannon UNKNOWN 保守拒绝

按#17评论684登记75输入实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-main-20261014-g11-main-65c2ac85"
```

直接runner1，3.1648434秒，compiler0/fixture1，225/13。
全部225名字/顺序保留；13条均为“未将对象引用设置到对象的实例。”，
涉及Passive结果、递归体、其他postfix/finalizer及返回/epoch/floor/binding/
session/role/branch/incarnation后scope检查，全文及八文件身份见#17评论687。
不能因怀疑夹具参数而把失败改记PASS，g10的225/0不适用于新输入。
result7168B / `22FD7B378391145A2D9DCF1E0620C0E2DACD55BCE189C4FCE0F2880F82394AEF`，
test.log12295B / `5D845E400CFC496203DD5E9FDCE8192ACD28D732C918AE016B90007D2312DC6E`。
runId=8deff4f4-5441-4e3e-a0a1-6511a89de8ea，producer22880/start23:38:13.7778239Z，
Start23:38:14.1304784Z、Complete23:38:16.8288244Z/FAIL/notProduced空；
Start及outputs身份、75登记输入和35项manifest均独立核同。
command空字段不回填，native逐子PID/start/有界EOF缺口仍披露。
无Temp副本；local8文件448554B至448554B，ACTIVE_ISSUE17_EXCLUDED，
独立CIM消费者0、重解析/子目录0，不Prepare/Apply/补录/删除重试。
当前输入与g11第一项相同，闭环后继续退休第三项。

按#8评论678登记77输入实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_cannonbalrog_smoke.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-09628df987e548d8896ff09735202338"
```

直接runner1，263.4579718秒；baseline611/0、254变异全部exit1/checks611/failures>0，
capture-generation611/1，六项源集成门和API编译0；完整记录见#8评论685。
唯一最终失败为`liveness unknown for child client-dispose pid 10036: live start time unavailable`。
旧child#175原start2026-10-13T23:31:34.1419835Z、EXITED/exit1/EOF完整，
不能证明查询时同PID的现时身份；UNKNOWN应拒绝，后查PID消失不回填CLEAR。
result29165B / `F1B2DBE634E6464FD59E441A64BA9569449F3D3B72531B10F5D979659186ECCD`，
status=FAIL，failures=0仅是baseline值。真实runId=4af100794d894c87a9164f9752725b1a。
511子全部登记、EXITED/drainComplete/streamsEnded，无error/timeout，
257退出0、254退出1；1077当前生成物逐项SHA/bytes/genId核同，
38条superseded链唯一、旧SHA匹配。77登记输入未变。
新增8项api-ref在真实预清理与最终55项工具链中初末/当前SHA一致、无missing，
证实API前置身份门已接入；此次拒绝不是API漂移或功能变异漏捕。

根内四回执依次为5707423、5708590、5709069、5710656B，
SHA依次为`9661DCBCC7E5172C9364F3A5D8077F6964A56853B10F237552CBCE29926C256B`、
`0BAD2D7B6E22CF53ADD474F239EE5F12B7A1B26B1A66F66E6CE333C05DBC0A8A`、
`35D293BC7746BC0DB55ED81E73E08F688C805AA0365D7EB7E4B8FAE15466C855`、
`4644F5A0C406884B76BD9C99621CF4E62B9C27E0D5FBFD45F155B3780E15EFBD`。
首预回执前1077文件56811989B，加四回执与result后1082文件79676892B；
两次Fence均UNKNOWN/cleanupGate=false/BLOCKED/removed0，只有证据写入，没有续删。
首预回执传入status=PASS不是接受结果，其liveness和gate本来即拒绝。
主审CIM无非主审路径消费者，无重解析/子目录；旧根全部保留，不补证续删或重试。
原K2保持门和F8D2/7606/84DE三输入，无需因此放宽或改代码。
闭环后继续Demon、Mine新根完整回归；无原生体、部署、新DSH或完整Goal验收。

## 2026-10-14：g11 第一项主审实际47/4

按#17评论677登记的75输入执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_client_authority.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-client-main-20261014-g11-main-1ade4565"
```

直接runner1，3.9051951秒，compiler0/fixture1，47/4。
47个名字及PASS/FAIL与gg完全一致，四条失败全文见#17评论679及下方gg记录；
不能把两处静态修改当探针已修复。原四个历史失败仍PASS，全47/0未达成。
结果57685B / `FA5300CF7BA3FFC289C726D6D5F3F15BB9302451DC29E66D3AC368B3E53AFB6E`，
test.log3116B / `E5198F5E68AFE73AE21E48D830E89B7587BCD4743B7719A0AE8850C4F661979D`。
真实runId=e44ad663-436e-4ece-a83a-ddc6593e0e6b，producer23060/start23:30:04.4261454Z，
Start23:30:04.7946761Z、Complete23:30:08.214828Z/FAIL/notProduced空。
compiler13396/start23:30:06.8840281Z/0，fixture6060/start23:30:07.0946409Z/1；
两子registered/quiescent/eofBounded/streams/logVerified全true。
75登记/identity/fence/current bytes-SHA相符，sourceFenceIntact/finalizedClean=true，
closingErrors空；真实来源及产物身份已核，command空字段不回填。
677仅在启动命令之前修正Markdown围栏，原输入/Out未变，工具核Out仍不存在。
Temp410843B至0且独立核不存在，local六文件79976B政策保留，
无非主审根消费者、重解析或子目录，不Prepare/Apply/补录/删除重试。
当前Native1606E1EB、Callers91927A53、CallerFixtureF866DD00、ClientFixture85836F18，
native runner仍EC4B682C；单轮同步后继续同输入后两项，不提前解冻或更改期望。
第五Cannon尚未终止，不从进度输出提前接受结果；完整Goal继续。

## 2026-10-14：第二 Demon 功能通过与 API 前置门缺口，原 A gg 核查

按#8评论669执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_demon_wall_death.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-dw-29ee58438c854f86a0b93e711fce243e"
```

直接runner0，128.6004288秒，baseline564/0、compiler0/fixture0；
256变异均exit1/checks564/failures>0，resource-collection真实`FAIL resource 14`，
次数2仍保留。九项源集成检查、真实API编译通过，无原生体/产品整构建/部署。
以下文件均在上述根内，#8评论670保存完整36文件身份及256项摘要：

- result.json：102149 B / `A26A13A5A5163DD06CA62F45865B2473F9498AB44AC361B9EF8914ECFD66256B`。
- k2-harness.json：5279593 B / `61C0B53CF85FE74F957DF81711EF51FD452F40E5D968C23698EFF265454B6CCC`。
- k2-harness-1.json：8035963 B / `4AAD4247F1A5360E2B44EC136E3CB0252BAA758EB2D4D0F9B61737C9C8CB2000`。
- inputs.json：19456 B / `43CFFBBE2039B6D83D09F14B1D813E298619FE901D7D90D31CBD30C7DD5BDEFD`。

真实runId=f41c1fb99da7401eb974ccbbd75d9cb5，515子均有PID/start/imageSHA，
EXITED/drainComplete/streamsEnded=true；259退出0、256退出1，无timeout/error。
baseline-csc#1 PID8732/start2026-10-13T23:02:13.1437566Z；
baseline#2 PID336/start23:02:13.3872955Z；API-csc#3 PID29760/start23:02:13.699267Z；
末项host-attempt-reset#515 PID12600/start23:04:15.4210558Z。
74登记输入、24源码账目、47已登记工具链项结束时核同；
liveness=CLEAR，live/reused/unproven/drift/problems空，CIM无非主审根消费者。
预回执前1081文件53213800B，加5279593B预回执，删除1048文件51320607B，
余34文件7172786B；最终回执和结果加入后36文件15310898B，等式守恒。
1048删除项及32条superseded唯一旧SHA链核实；无重解析/子目录，不补录或续删。

接受边界不能遗漏：登记669沿用了Cannon外部集合，漏Demon真实0Harmony引用，
并带入未用ParticleSystemModule；第一Demon登记660也有该问题，不改写历史。
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\core\0Harmony.dll`
当前204800B / `1A21CC03424FC82C3DD1346905D16494536B9595AE4162228D99FB7C285C1031`。
第二轮api-inputs.json的真实生成完成23:02:13.5809533Z早于API编译开始，
已记录该SHA，当前核同；但工具链回执没有它的前后记录。
进一步逐项核对，八项实际API引用都不在toolchain或inputs Fence。
`tests/test_demon_wall_death.ps1`的01E98DF6基底1596行已Invoke-K2Fence清理，
1605-1606才API drift检查；因此本轮真实PASS不证明API漂移时删除前拒绝。
原K2按msg_51c796a71d7b在实际编译前用既有工具链函数绑定全部实际API引用，
保留初始SHA及既有拒绝门。该共同修正需三runner新根完整验证；
不把Cannon旧功能绿灯或主审事后核同替代安全验收，不重试旧根。

原A gg由只读v4 seq22333/call_00_lf56cunde3rcqbgi2trjwfn4定位，
结果seq22338与落盘文件核同；完整原命令及75输入在#17评论672。
compiler0/fixture1、47/4，Out-Null及后续命令使独立runner退出未记录，
result.command仍空，不回填或从工具输出推断成功。取消原体一项转绿，
另外四条完整失败为：

- `FAIL client-parent-tail-writes-nothing-before-the-grant: The parent entry never reached the reflection it is supposed to arbitrate.`
- `FAIL client-local-entry-keeps-its-whole-original-path: A local projectile stopped running its native reflection.`
- `FAIL a-body-driven-nested-contact-keeps-its-own-account: The inner body never ran to completion, so no independent completion happened. calls=1`
- `FAIL the-range-entry-keeps-its-stack-and-returns-its-real-count: The range entry returned 1 instead of the two it actually reflected.`

`local/issue17-client-main-20261014-gg-3dba10bfe322/result.json`：
57685B / `5E13A057B66C31075B42C49F593B82B0B5D0A95DE69B6D6C967029E6143A48C8`。
runId=27467f93-8281-4f63-aa8c-0da91f6aecfe，producer18216/start23:00:26.8438875Z，
真实Start23:00:27.2159257Z、Complete23:00:30.7888462Z/FAIL/notProduced空。
compiler20464/0、fixture16696/1均注册、退出、EOF及日志核对完整；
75身份/fence相符、sourceFenceIntact/finalizedClean=true、closingErrors空。
Temp410843B至0已核不存在，local六文件79966B政策保留，不Prepare/Apply/续删。

主审对共享CallerFixture依赖的质疑在核真实producer后撤回：
native runner当前与g10均12036B/EC4B682C590C39D35654F56AF64812F8AB856BCA5F14E7005EE0DC9EEFD4D3EA，
本来包含clientFixture，不要求无关解耦。原A保持原直接/本地用例修真实观测，
继续真实调用点契约与剩余合同；新静态候选不能借gg结果当通过。
其他WIP未回滚，主协调未实现产品，无新DSH/结算/原生体/部署，完整Goal继续。

## 2026-10-14：Demon 首轮与原 A 额外轮核查

按#8评论660的74输入实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_demon_wall_death.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-dw-e46b70645387462fb8fc27cdcf165199"
```

直接runner1，11.6503452秒，baseline/compiler/fixture为564/0、0、0，API编译退出0。
前17变异门通过；第18resource-collection实际compiler0/fixture1、564/1，
输出`FAIL resource 14`，却在runner1239行抛出`Mutation not caught completely`。
1190行元组尾部同时有标签和次数2，1223行多变量解包使最后expected为Object[]；
1238行插值变成`FAIL resource 14 2`。指定cached pwsh7.6.5纯内存控制完整复现，
未执行历史脚本或写文件。声明标签及次数约束均应保留，后续变异未执行。

#8评论661保存完整失败、17已过变异、第18子结果及36现存文件身份：

- result.json：4762 B / `BBEBF926316BC280212D315F093891311CB9E0A3C4B49172B5375FD55D24AE20`。
- k2-harness.json：501072 B / `37B11F14447019693C5D1B902DE8581978C7FF64901AA0ECF6309BE6507842D8`。
- k2-harness-1.json：723348 B / `740C9E35A2C451ABCC7D8FB606EB5B0D872EBB2512BEDF2A6366C98FB3315374`。
- inputs.json：19456 B / `A80174F362E197D19F0ABBD90459C7897D51953A57674EFF3C148F2AD153AD49`。

真实runId=fdb0296e6bb14688b2a8c6fb6ea2840e，39子全部EXITED，
PID/start/imageSHA及drainComplete/streamsEnded齐全，无timeout/error；
21退出0、18退出1。第18resource-collection#39为PID3580/
start2026-10-13T22:30:34.4400297Z。74登记输入结束时未变，
liveness=CLEAR，unproven/drift/problems为空。预后回执status=FAIL，cleanup=DONE。
预回执前129文件6111272B，加预回执501072B后删除96文件4273023B，
余34文件2339321B；再加最终回执723348B和结果4762B，现36文件3067431B。
96删除项唯一当前generation、SHA-byte、来源/消费者及已不存在逐项核实，错误0；
无重解析/子目录/非控制祖先路径进程。32项用途关系未记录的输入和身份回执保留，
不补录、续删或重试旧根。K2的50B控制文件原SHA仍UNKNOWN，重建hash不是实测，
首次175B守卫拒绝后又删除仅有工作者补充报告，不能借它证明本轮安全。

原K2新Demon119270B/01E98DF63583F1B414C779BFB10B31A10F5CC9B323BA651734A5C286A4EF54DA
对真实冻结源仅六处按字段提取变化；Mine115163B/
9AB32D39CAF1DBE6EE9936C92105752C15A8948A99E92197681B419CAB6F1810同类窄修。
标签/次数/来源/身份/清理门未改，Cannon CE0D不变；回信msg_f37069990970已核实并ack。
新候选仍须正常入口完整Demon/Mine，本轮同步前不串跑。

原A另有两次自行运行，主审只读原v4命令与实物，未重放，也未补事前登记：

- gd-31b0c9a4bbfc：47/20，result60130B /
  `072D3C6D66889A6D5F61CFBC54B0073FED6D02C53A68DA519451FEA60ED0B222`；
  原seq21931/call_00_dvwvyzvq99l366gbf9ara0si。不是First12截断误报的47/12。
- ge-d6bacae8d421：47/3，result57542B /
  `0ABC78694FE23BC7B9B8C208CFDC1E21D77151D12659CEFF98B2FC040FCA066F`；
  原seq21975/call_00_whjaa8dolh3rbbjh8fwn8cph，三条失败与g10相同。

#17评论663/664分别保存完整命令、20/3失败、75输入与六文件身份。
compiler0/fixture1均有证，独立runner退出没有捕获，command空白不回填。
两轮75身份与本轮fence一致，真实Start/Complete均FAIL、notProduced=[]；
两子registered/quiescent/eofBounded及日志验证为true，closingErrors=[]。
Temp410715/409237B至0并已确认不存在；local83819/79753B各自政策保留，
无Prepare/Apply、补录、续删或旧BLOCKED重试。后来两源变化不作当轮输入漂移。
新235129/CDBD仅候选：Passive新transpiler使用未分配Label，且无反射点的模拟体
静默return，不能用其潜在离线绿证明生产插桩。msg_95ebc186d3ef要求原A继续修正，
Range仍保持无Handshake的local+projection93、count2且projection.calls0合同。
无原生体执行、部署或结算，七父及完整Goal继续。

## 2026-10-14：第四 Cannon 主审完整离线通过

#8评论654先登记77输入，实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_cannonbalrog_smoke.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-eb01d5be20ee4918b2c53be94a24dbce"
```

直接runner0，266.1865924秒；baseline/compiler/fixture为611/0、0、0。
254变异均611checks、exit1、failures>0，capture-generation为611/1。
六项源集成门和真实API仅编译通过，产品整构建/Unity原生/部署均false。
成功result无failures字段；baseline#2真实stdout明确611 checks, 0 failures。
#8评论656保存完整变异及37现存文件身份，核心证据位于该输出根：

- result.json：28759 B / `1D5B80F3686BAD9D9FAFE822B714EA33F5A5CC7A54FE5074F57A730A69625491`。
- k2-harness.json：5704611 B / `BCBDC903ADF124317A57106C6B05AD43446064117E7A93B844DA44D015D1C49B`。
- k2-harness-1.json：8624431 B / `CA0C8979589FBDE76520792E9C35B12AE73C31020A0A20AC4629AD672AA7B270`。
- inputs.json：21765 B / `E6C24E14D4B4B69328A11833180C1CE8B61FEE1843FAFEE84C701749869421FF`。
- clock-provider.json：59672 B / `B939E3DFA207C5DD6B403EE17AC1A5F71B491C40733A5715FABA43B055027690`。
- runner：114982 B / `CE0D5A493001A8443347B5E3687B0104CD9B57890B78EFA306458F530F2B693D`。

77登记输入结束时bytes/SHA未变，27源项和47工具链项的前后SHA也相同。
真实runId=88626592454c4d2cbb38c198df0971ca，511子全部EXITED，
PID/start/imageSHA完整、drainComplete/streamsEnded=true，无timeout/error。
退出0共257个，退出1共254个；baseline-csc#1 PID34424/
start2026-10-13T22:03:18.7283423Z，baseline#2 PID8968/start22:03:18.9803491Z，
real-engine-api-csc#3 PID19640/start22:03:19.8350762Z，
末项replay-clear-bytes#511 PID2264/start22:07:38.0293903Z。
PID21328的原client-packet-header start22:04:19.4710865Z与新start22:07:36.219386Z
不同，实际标记recorded-child-instance-ended-pid-reused；未把复用PID当原子存活。
liveness=CLEAR，孤儿/unproven/drift/problems为空；主审CIM排除自身准确祖先后无根消费者。

预回执phase=pre-cleanup、cleanup=NOT-STARTED，含1077 completed及38 superseded代次。
38条替代链唯一、predecessorGenId/路径/旧SHA相符；最终status=PASS、
cleanupGate=true、cleanup=DONE。主审对1043删除项逐个核唯一当前generation、
completedBy、完成SHA-byte、source/generator/用途和消费者，现均不存在，错误0。
时点与大小不能混写：

1. 预回执创建前1077文件/56811570B，预回执自身新增5704611B。
2. 清理实际删除1043文件/55047218B，余35文件/7468963B。
3. 新增最终回执8624431B及结果28759B，现37文件/16122153B，等式均守恒。

无子目录/重解析。保留预回执和clock身份结果，以及33项未记录消费者关系的
来源/输入/API日志/runner；DONE不表示根目录全清。无主审补录、续删或三个旧根重试。
这仅为Cannon离线回归通过；Demon/Mine须各自新根完整验证，原K2未结算，
原A七父/三个红例、其余候选及完整Goal未完成。无原生体、游戏、网络或部署。

## 2026-10-14：主审 g10 退休实际231/3

A2已在c3060cca闭环，按#17评论646同一75输入实际执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -ReviewRetirement -ExpectFailure -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-retire-20261014-g10-main-fff70e38"
```

直接runner0，3.147031秒，compiler0/fixture1，231checks/3failures：

```text
FAIL review-require-registered-host-stopped: Network removal left the old native object active: updates=1, projectileEnabled=True, bodyEnabled=True.
FAIL review-require-retired-endpoint-gate-stays-closed: Closed endpoint was forgotten by the native Update gate: allowed=True, updates=1.
FAIL review-require-retired-object-cannot-register-again: The same live enemy-owned object acquired another world id: old=1, new=2, births=2.
PASS review-require-client-execution-waits-for-grant
```

第四项为真实PASS，result.repairedCounterexample已标明，用户231/4并未通过。
75登记输入结束时均未变；35 manifest与g10 A2的inputs.json同SHA，源为1606E1EB/0CBFD8。
#17评论647保存八文件完整身份，输出`local/issue17-native-retire-20261014-g10-main-fff70e38`：

- result.json：6190 B / `B6737D2B73B4D52A433AECD77791F383188FD3FAE617414BEC16B3E72C24E4A3`。
- test.log：12253 B / `305B84886F6323D2FD45E812ED3751511CA89A090400A2393C30E3E8DA8903A0`。
- inputs.json：8610 B / `21D6744B4DDD7C5FA533F4E4BAF110E5CB36788A4AF7BCC4E17B8E855475C607`。
- run-start.json：866 B / `371A7F0FE9934D50D1FED8E7F587F5CEAD9E91D886C22B8DEE903E7420866854`。
- run-completed.json：1438 B / `10FCB03CB9FD11198977D66DB71A1DB18B0D4272632761E9AB93399BEC193691`。

真实Runc760c076-2fcc-44d9-aede-43c4a290a330，producer31840/
start2026-10-13T21:43:21.4976684Z，Start21:43:21.8568009Z，
Complete21:43:24.5756761Z/FAIL，notProduced=[]，回执与实际产物身份独立核实。
command空白不补写；native逐子PID/start/有界EOF账缺口仍在。
无Temp，local八文件446008->446008B，ACTIVE_ISSUE17_EXCLUDED，
无消费者/重解析/子目录，未Prepare/Apply、补录、删除或旧BLOCKED重试。
g10有序47/3->225/0->231/3执行完而未验收；已解除原A输入固定，继续原完整合同。

## 2026-10-14：第三 Cannon 在最终计数处失败

按#8评论638登记77输入真实运行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_cannonbalrog_smoke.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-6f07ec4707734247a0433b2f6a6ec729"
```

直接runner1，266.0317513秒；baseline611/0，254mutants均exit1/checks611/failures>0，
capture-generation611/1，CLI依次报告全部MUTATION-CAUGHT。整体result.status=FAIL，
其中failures=0只属于基线。最终准确错误：

```text
OperationStopped: G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tests\test_cannonbalrog_smoke.ps1:768
768 | $k2LiveCount = if ($live) { @($live.orphans).Count } else { 0 }
    | Argument types do not match
```

该C90新增表达式仍包装Generic.List[object]；先前7.6.5纯内存对照只核receipt空数组，
没有覆盖它。不能切7.6.6取绿。#8评论648保存254项实际摘要和35现存文件身份。
本轮root为`C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-6f07ec4707734247a0433b2f6a6ec729`：

- result.json：29069 B / `9E27E819B2583D1530A182A1A729CF02039B9EAB186D607FF0B17458E434F2AE`。
- inputs.json：21765 B / `2FC1C560F3C46ECC5CFB977869CF97698ADCD99E1C3764C44251B71B951A63E3`。
- clock-provider.json：59672 B / `B939E3DFA207C5DD6B403EE17AC1A5F71B491C40733A5715FABA43B055027690`。

77登记原输入在结束时全部匹配。清理已发生，但错误早于首次harness落盘，
故没有k2-harness*.json；删前大小、精确删除文件/字节、持久逐子PID/start/EOF账
为缺失/UNKNOWN，不能借用第二轮511子或从残留反推，也不写成0或DONE。
当前35个平面文件1789237->1789237B，BLOCKED保留，无消费者/重解析/子目录。
不回填生成/删除凭据，不续删或重试，前两个旧根也不动。
msg_259d76175b2d已要求原K2窄修三runner并在真实清理前持久保存生成、
输入、消费者、当前身份及进程结论，易失败计数/状态组装前置，保留所有拒绝门及最多一次。
新候选须独立核查后全新根正常完整Cannon->Demon->Mine；无Unity/Wwise体、
游戏、网络或部署，本轮与完整Goal均未验收。

## 2026-10-14：主审 g10 native 225/0

A1已在20e0ef67闭环，按#17评论640登记75输入执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-main-20261014-g10-main-b9ff1e04"
```

直接runner=0，3.1506607秒，compiler=0/fixture=0，225checks/failures=[]。
全部225条case日志与g9正常轮逐项一致；75登记输入及35 manifest项匹配。
Native1606E1EB/Callers0CBFD8与g10 A1相同，74个共享输入未变。
#17评论642保存八文件完整路径/身份，输出
`local/issue17-native-main-20261014-g10-main-b9ff1e04`：

- result.json：5652 B / `799267BAF54B9ED27822982C70D18C492E4D0504C07754A75075A57E0938C3AF`。
- test.log：11683 B / `DA06F409733C6DBD358CE66696B1ED516AE7F09D8C1E88848337B61101CABAB8`。
- inputs.json：8610 B / `21D6744B4DDD7C5FA533F4E4BAF110E5CB36788A4AF7BCC4E17B8E855475C607`。
- run-start.json：863 B / `95AC990B9CD0A7C2C48873154A587DF47B781F099877624033F15AE8820020BB`。
- run-completed.json：1429 B / `F3977413FF029232703377FDDD9CB9DF5340D9DC1980C68C607CCD77DC3AE719`。

真实Run1a2d10d1-ebc9-470d-b5f6-bc69788a561f，producer3536/
start2026-10-13T21:38:27.1563301Z，Start21:38:27.5123001Z，
Complete21:38:30.2422974Z/PASS，notProduced=[]；回执与两实际产物绑定已核。
invocation.command仍空白，不补录；native逐子PID/start/有界EOF账不足仍如实披露。
本轮未建Temp；local八文件444888->444888B，ACTIVE_ISSUE17_EXCLUDED，
无路径消费者/重解析，未Prepare/Apply、补录、删除或旧BLOCKED重试。
同步后同源继续退休，不改用户231/4；客户端47/3及七父完整合同仍失败，
仅CLR/Harmony显式替身边界，无游戏/Unity/Wwise/网络执行或部署。

## 2026-10-14：主审 g10 客户端 47/3

g9三轮及第二Cannon已在7fedc211闭环，按#17评论633登记的75输入执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_client_authority.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-client-main-20261014-g10-main-f8b07225"
```

直接runner=1，3.923236秒；compiler=0、fixture=1，47checks/3failures。
对g9逐行比对，全部47case名字、顺序保留；仅以下两项FAIL->PASS：
`an-accepted-contact-survives-the-round-trip`、
`a-reentrant-contact-inside-the-replay-stays-native`。
原40/4四项已全PASS，但新增三个失败不能丢掉，整轮仍未通过：

```text
FAIL a-cancelled-body-never-records-completion: The cancelled body or its tail still ran. calls=0 reflections=1
FAIL a-body-driven-nested-contact-keeps-its-own-account: The inner body never ran to completion, so no independent completion happened. calls=1
FAIL the-range-entry-keeps-its-stack-and-returns-its-real-count: The range entry returned 1 instead of the two it actually reflected.
```

Native127634B/1606E1EBABEE166DCBE0B9ECD6C4E3602E7D245D45D9BB82C39ACCB6FB0BFFEC，
Callers55795B/0CBFD8E451E53873B1466B03F0FBE13C0F56B85DFA660163968D048BDD5231E1。
75登记输入=75 identity项=当前文件字节/SHA；sourceFenceIntact、
identityVerified、processesExited、finalizedClean均true，closingErrors=[]。
#17评论635保存六文件完整路径和身份；输出
`local/issue17-client-main-20261014-g10-main-f8b07225`：

- result.json：57546 B / `9A61CADF26D81D1EB3F9B7A68DBF7EC0B38BD26B4BEFA42D0234211E0250E032`。
- test.log：3046 B / `AB0F428514BED9E35E7243032436B6F59FA8073536F6871D706B873969D9D5C9`。
- identity.json：16959 B / `5DC1E70D3173AFD68A710AB856838843CCB34B39391B842E19E26A229BD19CAC`。
- run-start.json：827 B / `E4E6A1EA1BB5AF270B499F6DBC38DE85741B8D1CF55F1884A4FE9723DE5791B7`。
- run-completed.json：1387 B / `EA2CFCE791E2994317CDE7AA5BC9D8AFDAC63BD4508A4F0B74C1637599B3DC55`。

真实Run13b5d89d-e8aa-4c47-85a4-911dd42e98e5，producer3248/
start2026-10-13T21:26:33.9891348Z，Start21:26:34.3610272Z，
Complete21:26:37.7965247Z/FAIL，notProduced=[]；两回执及日志绑定核对通过。
compiler20904/start21:26:36.4757584Z/0，
fixture33484/start21:26:36.6851212Z/1，
registered/quiescent/eofBounded/stdoutComplete/stderrComplete/logVerified均true。
invocation.command仍空白，不补写；以上命令来自主审本次真实调用。
Temp `C:\Users\17559\AppData\Local\Temp\etg-reflection-7b750f68116a420483a9284044a31bca`
409237->0B且独立确认不存在；local六文件79765->79765B，
ACTIVE_ISSUE17_EXCLUDED，无路径消费者、重解析、Prepare/Apply、补录或删除重试。
本轮同步后同源继续native、退休；未执行Unity/Wwise/网络或部署，
不更改用户231/4及反例期望，七父完整合同与完整Goal均未验收。

## 2026-10-14：主审 g9 退休实际 231/3

g9 A2 已闭环后，按 #17 评论625登记的同一75输入执行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -ReviewRetirement -ExpectFailure -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-retire-20261014-g9-main-73989b18"
```

直接 runner=0，compiler=0、fixture=1；231 checks/3 failures。当前 runner
接受三反例，所以退出0；用户要求的231/4并未满足，第四项仍PASS。
完整失败不变：

```text
FAIL review-require-registered-host-stopped: Network removal left the old native object active: updates=1, projectileEnabled=True, bodyEnabled=True.
FAIL review-require-retired-endpoint-gate-stays-closed: Closed endpoint was forgotten by the native Update gate: allowed=True, updates=1.
FAIL review-require-retired-object-cannot-register-again: The same live enemy-owned object acquired another world id: old=1, new=2, births=2.
PASS review-require-client-execution-waits-for-grant
```

75登记输入及35 manifest项逐项匹配；Native75511070 / Callers0CBFD8仍为g9同源。
#17 评论626保存全部身份。输出 `local/issue17-native-retire-20261014-g9-main-73989b18`：

- result.json：6187 B / `560CFFF59E3798198C41E585E50388B855FD8C0CAFB87C61C87DDDBAA1C04680`。
- test.log：12253 B / `305B84886F6323D2FD45E812ED3751511CA89A090400A2393C30E3E8DA8903A0`。
- inputs.json：8610 B / `A88FB6CFD21A9CF3AF46F1B6789D2A3EB104EC9D91A676E66C7CA178CAF753BC`。
- run-start.json：865 B / `1F21A5CCAA9683D44854C7CAF02EAF59E81D5E44B181165EC55A8F0B02907A9E`。
- run-completed.json：1434 B / `42CE7DEF10CB7265384752719709CFBB50A36F47E410C2119FE7F39A2BF82F0B`。

真实 Run4539327e-e4b6-47c2-a42a-970668bf999a，producer21168 /
start2026-10-13T21:00:41.9248369Z，Start21:00:42.2749459Z，
Complete21:00:45.0178652Z/FAIL，notProduced=[]。invocation.command空白不补写；
native逐子PID/start/有界EOF账仍不足。无Temp，local八文件445488 ->445488 B，
ACTIVE_ISSUE17_EXCLUDED，无路径消费者，未Prepare/Apply、补录、删除或旧BLOCKED重试。
g9有序47/5 ->225/0 ->231/3已执行但未验收；原A继续五失败和七父完整合同。
历史四反例基线的澄清未获用户答复，不擅自换输入/改期望/回退产品凑四红。

## 2026-10-14：第二 Cannon 捕获254变异但最终Fence失败

按 #8 评论619登记的77输入，在新根实际正常运行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_cannonbalrog_smoke.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-00f32f01a33a43ae9a6f19c9e0b7d2fa"
```

runner=1，baseline compiler/fixture均0，611/0；真实API编译0，六项源码集成门通过。
254变异均checks611/exit1/failures>0且经过各自精确标签门，
capture-generation611/1。此轮与旧207捕获/208存活/46未跑分开记录。
runId=1df87bf726fc4caabea142d9c47ad5c0；511子均有childId/PID/start/imageSHA，
EXITED/drainComplete/streamsEnded，退出257个0、254个1，无超时或杀进程。
首子6076/start2026-10-13T20:54:38.2984633Z，末子17664/start20:58:56.7885506Z。
原77输入结束时逐项不变；后续K2获准编辑，不能把旧输入身份当永久盘面身份。

实际失败在runner:1480的 `FINAL FENCE problems`：38个路径各有2 entries /
2 completed，包括clock-provider.json、Mod/World/Host三个转换源及34个Host变异源。
#8 评论627保存全部38条原因。不是变异未捕获，也不是三Host通过。
首次harness.status错误写成PASS，但自身problems38、cleanupPARTIAL；
trap第二份harness为FAIL/BLOCKED，不能只读第一个status字段。
另静态发现receipt.liveProcesses/liveReused为null；其条件分支展开空集合后，
后续 `@($receipt.liveProcesses).Count` 为1。此校验门尚未到达，不冒称另一次运行。
pathMatched仅33524/17984两known-controller，无孤儿或未证实子。

必要证据都位于上述全新Temp根，完整绝对路径亦见评论627：

- result.json：33514 B / `D721B6F6309A7C87AA4B6ADF1C9055F04C38D791D586E54054D395F221B611A3`。
- k2-harness.json：8523931 B / `509A2DF0FC81B21568463B244493A3232D2BC1E355D1A2BB250830A5DD8F10C9`。
- k2-harness-1.json：5621496 B / `D9BA624B580D656CF1A9C33EDAE98DCF07D8B186CD4623AFF83C27E4B16E8F32`。
- inputs.json：21765 B / `88A92871E1FB4B6BE0BC3E2BFA8708BCC7C19566A110193B717D211CA3A52D14`。
- api-inputs.json：1663 B / `97150F169086D239974A040C8B3ED812659C4CDC9D028777FB4F4D5389253A1F`。
- clock-provider.json：59672 B / `B939E3DFA207C5DD6B403EE17AC1A5F71B491C40733A5715FABA43B055027690`。
- real-engine-api.log：6507 B / `4F15105300FA332BE48E68920A80B31099E994F31423FC1746E8E0F812987D0C`。

即时清理首次1077文件56802504 B ->69文件2071380 B，删除1008文件54731124 B，
PARTIAL。保留38歧义文件及31无已记录consumer关系项：27冻结副本、API日志、
API输入表、输入表、runner。第二Fence没有续删；22项derived drift只是已删副本，
不是原输入漂移。两份harness及result落盘后72平面文件16250321 B，
无子目录、重解析点或路径消费者。此PARTIAL根及首轮旧BLOCKED根不补录或重试。
原K2继续真实逐代凭据、最终状态、删除后衍生物与空集合修正，修后全新根完整三Host。
无游戏或Unity/Wwise原生执行、部署、新DSH；全部候选与完整Goal仍开放。

## 2026-10-14 04:52：主审 g9 第二项 native 为 225/0

在 g9 A1 已逐轮闭环后，按 #17 评论 617 登记的同输入正常运行：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-main-20261014-g9-main-74676f26"
```

实跑 3.309 秒，立即捕获 G9_A2_RUNNER_EXIT=0；compiler=0、fixture=0。
`REFLECTION_NATIVE_CHECKS=225 FAIL=0 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`。
225 个 case 与 g5 的名称集合相同，无 FAIL。本轮该套件没有未通过项，
但不能据此覆盖 g9 客户端五失败、完整七父合同和后续退休验收。

75 项主审登记输入及 35 项 runner manifest 均与当前盘面匹配；
其中 74 项与 g9 A1 相同，另一个为本 native runner。Native 75511070、
Callers 0CBFD8 及夹具保持不变，#17 评论 620 保存全量结果与边界。
输出 `local/issue17-native-main-20261014-g9-main-74676f26`：

- result.json：5649 B / `6CD8D7176594C7C32F597DB4F413152B011C08FC679E883D142E8FB08129A664`。
- test.log：11683 B / `DA06F409733C6DBD358CE66696B1ED516AE7F09D8C1E88848337B61101CABAB8`。
- inputs.json：8610 B / `A88FB6CFD21A9CF3AF46F1B6789D2A3EB104EC9D91A676E66C7CA178CAF753BC`。

真实 Run `5b356f93-137c-459e-b033-43ba76fbdccf`，producer PID29564 /
start `2026-10-13T20:52:41.2559541Z`；Start `20:52:41.6103531Z`，
Complete `20:52:44.3784413Z` / PASS，notProduced=[]。
run-start.json 863 B / `D553719597018C24F5CE6667EEA55113BF99FA5EBA12731BA45F8CABEDEB48BA`；
run-completed.json 1426 B / `93DB617A7BDCED4B2A28A237947A2DBA596F148094CD4F387D5B119220D9E197`。
exe 380416 B / `E51054A981B0D49FEF447DCB9FAE55FDB690B0027B3772955A1BDDA2B8C7A37B`；
生成 C# 25263 B / `2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0`。
空 invocation.command 不补写；原命令保存在登记、本记录与结果评论。

即时清理：无本轮 Temp；local 八文件 444370 -> 444370 B，无路径消费者。
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`，未 Prepare/Apply、补录、删除或重试旧 BLOCKED。
保留输入身份、当前离线基线、生成回执、结果和日志。原 native runner 缺逐子
PID/start/有界 EOF 账，不将其描述为 A1 的同等进程证据；实际外层 exit 已独立捕获。
本轮限 CLR/Harmony 与显式替身，不部署或执行 Unity/Wwise 体。
文档同步后同源继续退休；用户 231/4、客户端目标与完整 Goal 未完成。

## 2026-10-14：主审 Cannon 首轮在编译前失败

按 #8 评论 612 预登记的 77 个输入和全新 Temp 根，执行原正常入口：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_cannonbalrog_smoke.ps1" -OutputDirectory "C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-469dc68b6c7246b8afb6c98af39c4e73"
```

直接捕获 runner exit=1，耗时 1.947 秒。checks/failures/mutants 均为 null，
compiler 尚未启动，baseline、API 和变异全部未到达；不记成 0/0，也不借历史 610/0。
#8 评论 613 保存完整交数，唯一实际启动失败为：

```text
OperationStopped: tests/test_cannonbalrog_smoke.ps1:300
foreach ($k2Tool in @($script:k2Toolchain)) {
Argument types do not match
```

错误发生在 Invoke-K2Child 的 Process.Start 之前。失败收束也没有写出
`k2-harness*.json`，本轮不存在编译器、测试进程或清理完成的回执。
`result.json` 可解析，status=FAIL，未到达项目保留 null。

全部 77 个原输入逐项复核无变化。runner 为 105846 B /
`E368ED605EC990476CFF77CE967D1CA4CFFC28C279555786D6501247FE558EB4`。
输出根 `C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-469dc68b6c7246b8afb6c98af39c4e73`：

- result.json：500 B / `DD8B51A6F9D8E9C5EB293C14FC32067714C50FDEE495615F0506C597D026B57B`。
- inputs.json：21765 B / `96043309344241B28C8A4F487C4FDC77DCC3839C36B4FDBD248B60C7399BF941`，27 项代码/runner 快照。
- clock-provider.json：8841 B / `DE47E6CC45371D9544F299E46D4FF4A5632D1ACA03067DC85666196A9D104B43`。

解释器差异已实测，而非猜测：外层工具环境 7.6.6 的单项 List<object> 包装成功；
显式执行上述绝对 pwsh.exe，版本为 7.6.5，`@($items)` 复现同一异常，
`[object[]]$items` 成功得到 1 项。对照没有执行仓库 helper、写文件或游戏方法体。
不能换解释器凑绿；原 K2 须使用实际 runner 解释器修三套同类枚举，
包括 toolchain、artifacts 和部分结果，不能以空集合或吞异常绕过门禁。

即时清理核查：56 个平面文件，0 子目录、0 重解析点、0 路径消费者；
2112141 -> 2112141 B。因 harness 生成账/清理结论缺失而 BLOCKED，
保留失败结果、输入快照及该缺失现场；未补录、删除、重试此根或触碰旧 BLOCKED。
本轮无 local 新输出。文档同步后仅对修正的新输入、新目录继续正常回归。
用户正常许可仍有效，A 线按同输入继续 native、退休；完整 Goal 未完成。

## 2026-10-14 04:16：主审 g9 正常客户端 47/5

本轮按 #17 评论 606 登记直接执行正常入口，未用 Source/ExpectFailure：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_client_authority.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-client-main-20261014-g9-main-375e5ff8"
```

立即捕获 runner exit=1，compiler=0、fixture=1，47 检查 / 5 失败。
评论 607 保存全量交数；606 的 75 项输入与 identity/盘面独立逐项一致。
Native 为 126346 B / `75511070B48E078C36F196526A1F53D6AC3A612CC687873B9E56B135BAF768B9`；
Callers 为 55795 B / `0CBFD8E451E53873B1466B03F0FBE13C0F56B85DFA660163968D048BDD5231E1`。
47 个 case 均保留，相对 g8 仅重复请求项转绿，没有新增失败。
原四项中的异常关闭窗口、重复请求已绿，动画变化与重入记录仍红。
全部未通过项：

```text
FAIL an-accepted-contact-survives-the-round-trip: The authorized entry was dropped when the animation state changed during the round trip. reflections=0 calls=0
FAIL a-reentrant-contact-inside-the-replay-stays-native: The nested contact destroyed the record of the invocation that ran.
FAIL a-cancelled-body-never-records-completion: The cancelled body or its tail still ran. calls=0 reflections=1
FAIL a-body-driven-nested-contact-keeps-its-own-account: The inner body never ran to completion, so no independent completion happened. calls=1
FAIL the-range-entry-keeps-its-stack-and-returns-its-real-count: The range entry returned 1 instead of the two it actually reflected.
```

输出 `local/issue17-client-main-20261014-g9-main-375e5ff8`：
result.json 57847 B / `D430B46A9BD4E717196F71B78A60E78254446289999BCE4E22D869ADE5E3125D`；
test.log 3227 B / `C39F2BAABF1664DDADC33DDC0FEED5D92B349D4222993510BD50C80881ED467F`；
identity.json 16959 B / `D881D34C861E5972E6D81DEA606857E793F994F3993823426DD51D2CC6D7805A`。
真实 Run `36802661-39b6-4e30-8749-707051ad36ce`，producer PID32136 /
start `2026-10-13T20:16:18.0155107Z`，Start `20:16:18.3841837Z`，
Complete `20:16:21.7876091Z` / FAIL，notProduced=[]。
run-start.json 827 B / `186341DB7C895D62293ED3A105A396CADCBF22A80F5428247D165DC5A0B3E165`；
run-completed.json 1384 B / `39FFF4430D8A504200E5B6481DD2D78225A303C200A4E96C09556554456DC714`。
compiler PID18364/start `20:16:20.4602703Z`/exit0；fixture PID35752/
start `20:16:20.6694164Z`/exit1，注册、quiescent、有界 EOF、两路流和日志校验均完整。
sourceFenceIntact/finalizedClean=true、closingErrors=[] 不改变 FAIL 结论。

Temp `C:\Users\17559\AppData\Local\Temp\etg-reflection-2e891f9c6d9a455480e32a14e99c634b`
408906 -> 0 B，独立确认不存在；local 六文件 80244 -> 80244 B，
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`。未见路径消费者，未 Prepare/Apply、改名、删除、
补录或重试旧 BLOCKED；保留输入、真实来源回执和当前五失败最小记录。
result 的空命令字段保持不变，原命令及直接退出码在本段和评论 606/607 留证。
本轮文档同步后同输入继续 native、退休，完整七父与完整 Goal 仍未完成。

## 2026-10-14 03:24：原 A g8 客户端 47/6

原 A v4 事件 seq21446 / `call_00_og0sflkjersc0kwsnzs9felr` / result21451 的
完整命令和 75 项输入已直接记录于 #17 评论 599，未重放历史脚本。
实际 compiler=0、fixture=1、47 检查 / 6 失败，状态 `FAIL_EXECUTION_OR_VALIDATION`。
原命令通过管道过滤后又读日志，独立 runner exit 未即时保存，不从 isError=false 或
最后命令推定；result.invocation.command 仍为空，不补写原回执。

相对主审 g5，47 个 case 保留，13 个 FAIL 转 PASS、1 个 PASS 转 FAIL。
原四个失败中 `a-replay-that-fails-closes-the-guard-window` 转绿，其余三个仍红。
全部六个失败原文：

```text
FAIL an-accepted-contact-survives-the-round-trip: The authorized entry was dropped when the animation state changed during the round trip. reflections=0 calls=0
FAIL a-reentrant-contact-inside-the-replay-stays-native: The nested contact destroyed the record of the invocation that ran.
FAIL a-cancelled-body-never-records-completion: The cancelled body or its tail still ran. calls=0 reflections=1
FAIL a-body-driven-nested-contact-keeps-its-own-account: The inner body never ran to completion, so no independent completion happened. calls=1
FAIL a-second-request-while-awaiting-application-is-a-duplicate: A second request during AwaitingApplication was not refused as a duplicate. phase=AwaitingApplication leaseVersion=2 expectedVersion=1 requesterMatches=True inboxHead=none afterPhase=AwaitingApplication afterLeaseVersion=2 stale+1 duplicate+0 foreign+0 applied+0
FAIL the-range-entry-keeps-its-stack-and-returns-its-real-count: The range entry returned 1 instead of the two it actually reflected.
```

核查时 75 项输入全部与盘面匹配。Native 为 123795 B /
`A3C24211E0569BEE4DD85B1979BDD3A94E6C424947609BB9041F729A7D2D1298`；
Callers 为 55433 B / `3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E`；
CallerTests 为 31390 B / `1751A41EEE66A9132DFE776AAFD456F97B23472C6F6486405346FB74E47B439D`；
client fixture 仍 162713 B / `6E41551F1617331FD77F26C23B86475D694DB750BBE4A4EBBC7979D9E9AF1A26`；
runner 为 35757 B / `89B53730E283AE2648643076E73357CF31B098695A95D4980A4731D806130170`。

输出 `local/issue17-client-main-20261014-g8-b229a73b30ae`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 58182 | `B470D625826DC3A8A94DAE3D7C5FA80E01E860DFCEE8955912773BC69ACB646A` |
| test.log | 3491 | `DC10E1B316B7236111761EBA11A1D5E608A56F7DC68EB1C76945332A114A9D59` |
| identity.json | 16959 | `CBE9B511FC22CC2E720FE7E90FB375809CAC31D3CAC9A89BA336E7920F42E8BF` |
| run-start.json | 826 | `FC32F4111C47936621D61419D3503D6FAAE6562AC40D236608AEC882B2C0B96A` |
| run-completed.json | 1380 | `EF3FAC2EC52A839C42D3ADA277A83CA4AC79F1B998823DBC9C10BEAFF3637C14` |

真实 Run `5d001af8-18f3-4afc-acf0-982fa4fd9287`，producer PID28448 /
start `2026-10-13T19:24:54.4022711Z`，Start `19:24:54.7596831Z`，
Complete `19:24:58.1177767Z` / FAIL，notProduced=[]。
compiler PID23540 / start `19:24:56.7965466Z` / exit0，fixture PID19996 /
start `19:24:57.0065174Z` / exit1；均 registered、quiescent、有界 EOF、
stdout/stderr complete、logVerified=true。sourceFenceIntact/finalizedClean=true、
closingErrors=[] 是基础设施证据，不把六个失败变成通过。

Temp `C:\Users\17559\AppData\Local\Temp\etg-reflection-bc1353203e634cd2b9e390d7894dfb3f`
409170 -> 0 B，主审确认不存在；local 六文件 80838 -> 80838 B，
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`，未 Prepare/Apply、删除或旧 BLOCKED 重试。
扫描未见引用两个路径的进程，保留结果、日志、输入身份和真实来源回执。

产品复核：`ExecuteGrantedClientReflection` 以 `scope.immediate` 分流，else 整父调用覆盖所有
非 immediate，而不是只覆盖已在任何副作用前延期的 Passive 入口。
`!immediate` 不能证明父体尚未开始，#3-6 仍须真实提前延期或准确续体，不能重复父前半。
取消原体项的新红说明尾部已经执行，仅事后报失败不足以保住授权边界。
duplicate 场景确实原样复用 first.Request/Invocation；当前版本门先于非 Stable 分支，
须精确识别已记录的进行中事务，不放行第二次 grant/application 或任意旧版本。
其余 guard、reentry、逐 pending、Range/Gun 真消费者仍未完成；继续原 A 实现及主审真跑，
不改变期望、删除反例或把旧 g7 结果迁移到新源码。完整 Goal 未完成。

## 2026-10-14 02:56：原 A g7 两轮实际结果

这是原 A 的额外诊断，不是新的主审三连。#17 评论 593/594 保存从原 v4 日志直接读取的
完整命令和 35 项输入，主审没有执行历史脚本，也没有补写原 result 的空命令字段。
native 原事件 seq21311 / `call_00_wm8sg56438q7o7xaf6467qr4` / result21316；
退休原事件 seq21333 / `call_00_8dq8dx4dlu9xj4kooqidiu5c` / result21338。
两次均未即时单独记录 runner exit，不能把后续管道、日志或 SHA 命令的退出状态作为替代。

### native g7

`REFLECTION_NATIVE_CHECKS=225 FAIL=0 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`，
compiler=0、fixture=0，result 为 `PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY`。
输出 `local/issue17-native-main-20261014-g7-32d42605`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 5634 | `FE9CC327253ABFE5661133FBD465B25671A84C2E6CE7C4E427B48FA50BB825DE` |
| test.log | 11683 | `DA06F409733C6DBD358CE66696B1ED516AE7F09D8C1E88848337B61101CABAB8` |
| run-start.json | 858 | `1044C6B9FF93EA43FBA270E2FBF0B44F2CF3976A78976DA9830B3787E1671534` |
| run-completed.json | 1406 | `BAB0114A4DF7937478FEB473F6EB1475D2BCA2C9020EF4588CD5FDF37DC4E0BE` |

真实 Run `bab0ea39-125e-4a72-a346-e94921d99764`，producer PID30992 /
start `2026-10-13T18:56:57.5034183Z`，Start `18:56:57.8549703Z`，
Complete `18:57:00.5869989Z` / PASS，notProduced=[]。

### 退休 g7

`REFLECTION_NATIVE_CHECKS=231 FAIL=3 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`，
compiler=0、fixture=1，result 为 `FAIL_PROPOSED_RETIREMENT_SEQUENCE`、error=null。
输出 `local/issue17-native-retire-20261014-g7-70c98ca6`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 6172 | `50C8945792562CE39B1100C7841B736CA4ED841C258D79225D218C130EC9E233` |
| test.log | 12253 | `305B84886F6323D2FD45E812ED3751511CA89A090400A2393C30E3E8DA8903A0` |
| run-start.json | 860 | `AD2D3C9EB276FDDBF94C2477AD0E116E47E95EFFF48E20D90B2026206AB01E1E` |
| run-completed.json | 1414 | `B9FF6ED3C4EF3AFE997B38E6A0273AB92ED3EEEAF9FCFA4954C877653A80A487` |

真实 Run `4dc85651-d2d0-4ed8-a1f7-1d7e191092f7`，producer PID33812 /
start `2026-10-13T18:57:17.1119108Z`，Start `18:57:17.4541553Z`，
Complete `18:57:20.1388981Z` / FAIL，notProduced=[]。四个指定控制原文：

```text
FAIL review-require-registered-host-stopped: Network removal left the old native object active: updates=1, projectileEnabled=True, bodyEnabled=True.
FAIL review-require-retired-endpoint-gate-stays-closed: Closed endpoint was forgotten by the native Update gate: allowed=True, updates=1.
FAIL review-require-retired-object-cannot-register-again: The same live enemy-owned object acquired another world id: old=1, new=2, births=2.
PASS review-require-client-execution-waits-for-grant
```

没有其它失败，缺少用户要求的第四个 FAIL。原 runner 的三反例结果不等于用户 231/4。
未修改期望、删除反例或回退产品；历史反例绑定修复前不可变输入的建议尚未获确认。

### 身份与清理边界

主审核查时，两轮 35 项输入均匹配。CallerTests 为 31390 B /
`1751A41EEE66A9132DFE776AAFD456F97B23472C6F6486405346FB74E47B439D`；
Native 当时为 122311 B / `5870ADA8465755A025E3121AAFBD37F4DDE17B8E55532702F64FCF265FB8566B`，
Callers 为 55433 B / `3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E`。
后续原 A 修改产品后，必须按新身份验证，不能把 g7 绿灯迁移到新候选。

无本轮 Temp；native local 八文件 444330 -> 444330 B，退休八文件 445448 -> 445448 B，
均为 `BLOCKED: ACTIVE_ISSUE17_EXCLUDED`。未 Prepare/Apply、另法删除或重试旧 BLOCKED，
扫描未见引用两个输出路径的进程。保留结果、日志、来源回执、必要输入及生成二进制；
缺少逐 child PID/start/有界 EOF 的证据边界仍在。
原 A 未等逐轮收尾而紧接运行退休，本记录不追认规程已满足。正常许可保持开放，
后续由主审统一执行有序复跑并当轮同步，原 A 继续实现；完整 Goal 未完成。

## 2026-10-14 02:46：原 A 额外 native 225/1 的独立核查

原 A 在固定输入的三连跑结束后修改 CallerTests，额外运行 native。
这不是主审再次执行的 A2，也不替代下一次 A1 -> A2 -> 退休复核的完整顺序。
原会话 seq21198 / `call_00_8ya0b8hrktjtdh1p1m9o7cmd` 的命令原文及完整
35 项输入已记录于 #17 评论 587；主审只读原日志，没有重放历史脚本。
原结果 seq21203 为外层 `[exit code: 1]`，但命令使用管道过滤，未独立即时捕获
runner 退出码。实际 result 的 compilerExit=0、testExit=1，invocation.command 为空，
不补写历史回执。

实际 `REFLECTION_NATIVE_CHECKS=225 FAIL=1 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`。
唯一失败原文：

```text
FAIL caller-return-and-empty-call-preserved: Empty caller was replayed or its return changed.
```

主审比较 A2 和本轮日志，225 个 case 名称、顺序完全相同，22 项 FAIL 转 PASS。
本轮 35 项输入路径/字节/SHA256 全部与当前盘面匹配。CallerTests 为 29336 B /
`4AC8629376ADB26F87470D7262D685AB044B928FAB4DB259B2443015DC6F9644`，
Native 仍为 `5870ADA8465755A025E3121AAFBD37F4DDE17B8E55532702F64FCF265FB8566B`，
Callers 仍为 `3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E`。
这是夹具准备/驱动的修正证据，不是七父产品行为已修复或原生验收。

输出 `local/issue17-native-main-20261014-g6-3e23d093`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 5918 | `39AE22E5359764837BD9660176DBA0597F8A2005F73488A2AFB71943B1E56201` |
| test.log | 11733 | `9A11DF55847CB3BF6DE5E82C93D59CC6B30A17949DBA5FD4233F6D4BA9DA9254` |
| run-start.json | 858 | `5C397D34A30670781880911E2C3E874240A315C79E706BF8A8884E8F1E0E3910` |
| run-completed.json | 1406 | `7C4D5367D94521D11022D80B4258E6C7A1BD5BC7F464FE6504FF2E114AADDD90` |

真实 Run `e438b5ca-b735-4b1e-a9f7-ca95c1bb2090`，producer PID31388 /
start `2026-10-13T18:46:47.3111151Z`，Start `18:46:47.6517004Z`，
Complete `18:46:50.410822Z`，outcome=FAIL，notProduced=[]。
无本轮 Temp；local 八文件 444152 -> 444152 B，政策
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`，未 Prepare/Apply、未另法删除或重试旧 BLOCKED。
核查时未见引用输出路径的活跃进程。保留结果、日志、来源回执和必要失败输入/二进制；
旧 runner 无逐 child PID/start/有界 EOF 账，不能声称与主审 A1 同等完整。

给原 A 的结构裁定是保留原合成 scope 的 23/entries1/无 host 工作控制，
使用明确测试专用入口走同一真实 scope 钩子并观察进出，同时继续验证真实空 Range 返回 0。
不能把 23 写进产品或真实 Range，不能删 case、改期望或用未进入钩子的合成返回凑绿。
实现后仍须真跑；三连跑既有失败及完整 Goal 的未完成状态不变。

## 2026-10-14 02:14：主审 A3 退休 231/26

A2 文档同步 `42abae62a6b27bca1403eaa0ba4cb7a86559ee6c` 后，主审执行第三轮，
关联 #17 评论 580（登记）、581（全部结果与失败原文）、#4 评论 582
（本轮文档收尾）。命令原文：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -ReviewRetirement -ExpectFailure -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-retire-20261014-g5-a60417bc"
```

实际 `REFLECTION_NATIVE_CHECKS=231 FAIL=26 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`，
compiler exit 0、fixture exit 1，独立捕获 `A3_RUNNER_EXIT=1`。
状态 `FAIL_EXECUTION_OR_VALIDATION`。原 runner 报：
`Retirement review did not reproduce exactly its three expected counterexamples.`
现存 runner 只期待三个反例的差异在开跑前已披露，不能替换用户要求的 231/4。
本轮未更改产品、期望或反例；result 内 invocation.command 仍为空，
实际命令由直接执行及 #580/581 外部记录，不补写历史回执。

完整 75 项输入路径/字节/SHA256 在 #580 登记，运行后 75/75 同身份；
runner 的 inputs.json 实际含 35 项，亦逐项一致。另 40 项为主审独立补充的
响应文件和隐式框架，不冒称 runner 内部已绑定。runner 仍为 12036 B /
`EC4B682C590C39D35654F56AF64812F8AB856BCA5F14E7005EE0DC9EEFD4D3EA`；
源码、夹具与 A1/A2 相同。

四个用户指定反例逐条实际结果：

```text
FAIL review-require-registered-host-stopped: Network removal left the old native object active: updates=1, projectileEnabled=True, bodyEnabled=True.
FAIL review-require-retired-endpoint-gate-stays-closed: Closed endpoint was forgotten by the native Update gate: allowed=True, updates=1.
FAIL review-require-retired-object-cannot-register-again: The same live enemy-owned object acquired another world id: old=1, new=2, births=2.
PASS review-require-client-execution-waits-for-grant
```

缺失预期失败恰为 `review-require-client-execution-waits-for-grant`。另外 23 条
非退休失败经完整字符串比较，与下节 A2 的 23 条一一相同；原因仍为父 caller
绑定、嵌套和异常收束、生命周期变更及后处理发布错误。#581 逐条保存全部 26 条
FAIL 原文，不能以相同失败重用为由计为通过，也不能故意回退产品恢复第四个红项。

本轮目录 `local/issue17-native-retire-20261014-g5-a60417bc`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| result.json | 8782 | D783892CE2D20B6C4CC2CA746CFCBF688A0AE1B25E3D25DAEFA97CDF55B5C03F |
| inputs.json | 8610 | 1E11768C75D35F4DEBB31E2696FB78168BC8CB2920407508D3BD5688B00F2369 |
| test.log | 13519 | 010297C204722BC35F1E9FA0F738B2B0519C4447C40D4B2073C6BFD2A1AF68FD |
| run-start.json | 859 | 6A8716D3C16ECAFB893A3E28130FC79BF6BDCC1F173AEABC23F941E52423354B |
| run-completed.json | 1413 | D5B662D5F1857ACA1F5480E54641CF984702320A4E6F482A720494E5CCF07323 |
| projectile-reflection-native.exe | 379904 | 547289D5400AD8D1388D4772D1D62C9300F8158D62E99911C863BAD688E722DC |
| ReflectionNativeProductMembers.cs | 25263 | 2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0 |
| spans.json | 10460 | DE0B8E6146CCD90B0FA0E7AF417F7E91794F9E192F278E0AEABADEEC40D83DC7 |

真实生成 runId=`cf2ec538-0703-4e87-824a-e73be5a27386`，producer PID 3996，
startTimeUtc=`2026-10-13T18:14:54.7457984Z`；生成前回执时间
`2026-10-13T18:14:55.1024903Z`，完成时间 `2026-10-13T18:14:57.8503929Z`，
outcome=FAIL。声明的生成 C# 和 exe 均有真实完成身份，notProduced 为空。
没有 compile.log，不补造。旧 runner 缺少逐 child PID/start/有界 EOF 记录，
这一边界不因命令正常退出而消失。

即时清理：无本轮 Temp；local 八文件 **448810 -> 448810 B**，
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`。结果、输入、来源回执、日志和 spans
保留供失败复核；可再生 exe/生成 C# 受现行策略限制滞留。独立 CIM 扫描未发现
引用本轮目录的进程；未 Prepare/Apply、替代删除、改名绕过或重试旧 BLOCKED。

三条命令已按用户顺序真实执行，结果 A1 47/18、A2 225/23、A3 231/26。
这仅完成一次运行序列，不是 A 线验收。输入固定阶段结束，已将实际失败交回原 A
继续实现完整七父、逐颗授权和真实返回消费者；正常复跑授权继续有效。
原 K2 的三 Host 仍须先满足用户列明的生成/来源/用途/删除前身份条件。
本轮只提交当前文档，不提交产品或测试 WIP；完整 Goal 和发行收尾均未完成。

## 2026-10-14 02:00：主审 A2 正常 225/23

A1 文档已同步 `8942b5dd3500ece3153dbdc68cf4687100678f09` 后，主审按顺序
执行 A2，关联 #17 评论 574（登记）、575（完整结果）、#4 评论 576
（本轮文档收尾）。命令原文：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_native.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-native-main-20261014-g5-f42ed76a"
```

实际 `REFLECTION_NATIVE_CHECKS=225 FAIL=23 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0`，
compiler exit 0、fixture exit 1，主审独立捕获 `A2_RUNNER_EXIT=1`。
状态 `FAIL_EXECUTION_OR_VALIDATION`，225/0 目标未达到。没有带
`ReviewRetirement` / `ExpectFailure`，没有修改期望或删除反例。
结果内 invocation.command 为空，命令由直接执行及 #574/575 独立保存。

完整 75 项原路径/字节/SHA256 已在 #574 登记，运行后全部一致；
其中 runner 实际 inputs.json 为 35 项，也与登记逐项一致。
另 40 项为主审补充的 csc.rsp 和隐式框架输入，不冒称旧 runner 内部已有
这些输入门。runner 为 12036 B /
`EC4B682C590C39D35654F56AF64812F8AB856BCA5F14E7005EE0DC9EEFD4D3EA`；
产品和夹具保持 A1 的身份。

本轮目录 `local/issue17-native-main-20261014-g5-f42ed76a`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| `result.json` | 8416 | `457F4E949B2CA92748EA295E418A4D73EDC084D736350FF9C16CAE48391C24BC` |
| `inputs.json` | 8610 | `1E11768C75D35F4DEBB31E2696FB78168BC8CB2920407508D3BD5688B00F2369` |
| `run-start.json` | 858 | `5A9AEEC87A7CE0D92A08C58BEB6FCF465A90D4758176A32F2DF30464E9C267A6` |
| `run-completed.json` | 1406 | `CA43B0A39EF671568F28A98C11FD873477A1F74BE6D8245D914D998C5295394A` |
| `test.log` | 12949 | `0A37316772C9586740DC4C3C90E09CCCDEAE03F42FBC501D3BD3A26DDB70BE63` |
| `projectile-reflection-native.exe` | 379904 | `36EE633D20F30E48FABCF25138B8281C955A932E9F36D1AA18CCFB8357354409` |
| `ReflectionNativeProductMembers.cs` | 25263 | `2EA88CBC0737FCEAA60033DFCAE57E03A94915DFAEC3FE9FBE12B43FEC2CFBE0` |
| `spans.json` | 10460 | `DE0B8E6146CCD90B0FA0E7AF417F7E91794F9E192F278E0AEABADEEC40D83DC7` |

真实 runId `fce95452-8877-4ace-94e5-a8e953793702`，前后回执 outcome=FAIL，
两项声明产物均实际生成，notProduced=[]。没有补造不存在的 compile.log。

23 条失败及实测原因：

1. `caller-result-after-PassiveReflectItem.OnPreCollision`：No host native-call binding.
2. `caller-result-after-PassiveReflectItem.ReflectBulletsInRange`：No host native-call binding.
3. `caller-return-and-empty-call-preserved`：Empty caller was replayed or its return changed.
4. `caller-nesting-waits-for-outer-postprocessing`：An inner caller published before the outer postprocessing.
5. `caller-sequential-same-object-is-not-native-reentry`：Sequential native calls were suppressed or exported as a single invocation.
6. `caller-still-rejects-recursive-native-body`：Native-body recursion acquired a second execution.
7. `caller-caught-inner-failure-remains-indeterminate`：Catching a partial inner failure converted it to success.
8. `caller-other-postfix-is-in-the-result`：No host native-call binding.
9. `caller-other-postfix-exception-is-preserved`：A caller postfix exception was committed or suppressed.
10. `caller-later-finalizer-state-is-in-the-result`：No host native-call binding.
11. `caller-suppressed-exception-cannot-become-success`：Another finalizer suppression falsely certified partial work.
12. `caller-scope-does-not-leak-after-return`：A completed caller held the next standalone reflection.
13. `caller-clear-does-not-attach-new-world-to-old-scope`：An old caller finalized the new world or published a retired result.
14. `caller-scope-change-after-native-epoch`：Caller scope change retained an executed result or a simulating body.
15. `caller-scope-change-after-native-floor`：Caller scope change retained an executed result or a simulating body.
16. `caller-scope-change-after-native-binding`：Caller scope change retained an executed result or a simulating body.
17. `caller-scope-change-after-native-session`：Caller scope change retained an executed result or a simulating body.
18. `caller-scope-change-after-native-role`：Caller scope change retained an executed result or a simulating body.
19. `caller-scope-change-after-native-branch`：Caller scope change retained an executed result or a simulating body.
20. `caller-scope-change-after-native-incarnation`：Caller scope change retained an executed result or a simulating body.
21. `replica-publication-waits-for-parent-postprocessing`：No inbox snapshot.
22. `replica-parent-failure-does-not-publish`：An indeterminate caller emitted an executable-looking result.
23. `replica-motion-includes-parent-postprocessing`：No inbox snapshot.

即时清理核对：本轮无 Temp 产物；local 八文件 447866 -> 447866 B，
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`。结果/输入/来源回执/日志/spans 用于失败复核；
可再生 exe 和生成 C# 因策略仍在，不称已清理。独立 CIM 扫描没有引用本轮
目录的活跃进程；旧 native runner 没有逐 child PID/start/有界 EOF 记录，
不得写成 A1 同等证据。未执行 Prepare/Apply 或其他删除，没有重试旧 BLOCKED。

完成四当前文档同步并核 HEAD=origin/main 后，按用户顺序继续 A3。
没有提交产品或测试 WIP，没有部署、游戏启动或 Unity/Wwise 原生执行，
A 和完整 Goal 均未通过。

## 2026-10-14 01:50：主审 A1 正常 47/18

关联 #17 评论 567（开跑登记）、568（完整结果）及 #4 评论 569（本轮文档
收尾）；基线提交 `fb3408e907b947dc32172e008c76a1fbef6e5a3b`。
主审实际执行，不带 `ExpectFailure`，没有改期望或删除反例：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -File ".\tests\test_projectile_reflection_client_authority.ps1" -Out "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\issue17-client-main-20261014-g5-32b8c6af"
```

实测 `REFLECTION_CLIENT_AUTHORITY_CHECKS=47 FAIL=18`，compiler exit 0，
fixture exit 1，主审独立捕获 `A1_RUNNER_EXIT=1`。
`FAIL_EXECUTION_OR_VALIDATION` 是正常入口拒绝产品失败后的结果状态，
这轮已有完整 fixture summary，不是前三次无 summary 的启动崩溃。
`result.invocation.command` 仍为空；准确命令由此次直接执行和 #567/568
独立保存，不向结果补写来源。

输入原路径、字节及完整 SHA256 的 75 项清单在 #567 和本轮 `identity.json`。
主审逐项比较：登记 75/75、实际 75/75、运行后 75/75 全部相同。
关键当前输入：

| 路径 | 字节 | SHA256 |
| --- | ---: | --- |
| `tests/test_projectile_reflection_client_authority.ps1` | 35757 | `89B53730E283AE2648643076E73357CF31B098695A95D4980A4731D806130170` |
| `src/EtgMultiplayerProjectileReflectionNative.cs` | 122311 | `5870ADA8465755A025E3121AAFBD37F4DDE17B8E55532702F64FCF265FB8566B` |
| `src/EtgMultiplayerProjectileReflectionCallers.cs` | 55433 | `3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E` |
| `tests/ProjectileReflectionNativeTests.cs` | 49245 | `2D217DC35BE55828EE7252B526A4774707D9B79F94CBF12859F230BF042E2883` |
| `tests/ProjectileReflectionCallerTests.cs` | 28317 | `9DAD9BF5AD96CF1605DA951C0959B7E070D42C3AA133C6B7EE1BE953DDF27DBB` |
| `tests/ProjectileReflectionClientAuthorityTests.cs` | 162713 | `6E41551F1617331FD77F26C23B86475D694DB750BBE4A4EBBC7979D9E9AF1A26` |

本轮目录 `local/issue17-client-main-20261014-g5-32b8c6af`：

| 文件 | 字节 | SHA256 |
| --- | ---: | --- |
| `result.json` | 60041 | `0B26D8A9AFCEB42BFB2DEB38FA3DFD46CB1B3299E5F5E9576E17A8B4BD147356` |
| `identity.json` | 16959 | `DA71C4DD33F15244A856C6953689CA94D3C981E0488551485DB9175D5EDFCFEE` |
| `run-start.json` | 822 | `BEBC3D5D7C63EFD06F37132EC2E4084FA6A9DBF1710B2AD769FAEB19AC5FD9CE` |
| `run-completed.json` | 1364 | `8FFCA20F1DE6358292D80F7592464B718DFAB7D288E9D44E115585F184C1EA41` |
| `test.log` | 4549 | `DF0969A59DA5CD9368CDE175EB6794C4F84842FE4B3F9FBE2D419AA339F4C95B` |
| `compile.log` | 0 | `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855` |

真实生成 runId 为 `904b78ef-471c-4dd3-b6c9-e2897b82c77c`，
完成回执 outcome=FAIL、notProduced 为空。没有给前三次失败补录。

全部 18 个未通过项，原因保持实测含义：

1. `client-parent-entry-earns-one-authorized-native-execution`：`reflections=0 calls=1 reached=0 applied=0 indeterminate=1`，授权父入口未完成。
2. `client-reflects-the-authorized-release-not-a-stale-replica`：`reflections=0 calls=1 indeterminate=1`，未完成授权释放态反射。
3. `one-lease-is-owned-by-one-end-only`：Host 为 Indeterminate、CanSimulate=false，未按报告取回模拟权。
4. `a-lost-applied-report-is-resent-until-the-host-confirms`：重发仍 `confirmed=False`，未收到最终确认。
5. `the-authorized-reflection-reads-the-whole-released-state`：`reflections=0`，未验证完整释放态。
6. `the-host-adopts-the-whole-reflected-post-state`：授权反射未从释放态开始。
7. `a-report-bound-to-another-lease-is-never-adopted`：夹具读不到 state block。
8. `a-result-that-is-not-the-reported-one-is-never-confirmed`：夹具读不到 state block。
9. `two-reflections-keep-their-own-adopted-results`：第一次 `adopted=0`。
10. `both-ends-end-on-the-same-post-state-after-two-reflections`：第一次 `reflections=0 calls=1`。
11. `a-deferred-contact-does-not-hurt-and-does-not-consume-the-next-one`：授权效果 `reflections=0 calls=1`。
12. `an-accepted-contact-survives-the-round-trip`：旧失败仍在，动画状态变化后 `reflections=0 calls=1`。
13. `a-reentrant-contact-inside-the-replay-stays-native`：旧失败仍在，重入未发生，窗口未覆盖。
14. `a-replay-that-fails-closes-the-guard-window`：旧失败仍在，故意失败重放未到达尾部。
15. `a-body-driven-nested-contact-keeps-its-own-account`：新增失败，内层只观察到 `calls=1`，没有独立完成。
16. `a-second-request-while-awaiting-application-is-a-duplicate`：旧失败仍在，leaseVersion=2 / expectedVersion=1，`stale+1 duplicate+0`。
17. `a-real-spawn-of-a-pooled-object-restores-its-native-path`：`The fixture tail failed on purpose.`。
18. `the-range-entry-keeps-its-stack-and-returns-its-real-count`：真实返回为 1，检查要求其已反射的两颗对应 2。

和 `local/issue17-client-main-9425f3f56ada4ddcb6522c8e496f90d5/test.log`
逐名比较，40 条旧检查全部仍在；上列 12/13/14/16 是旧四个失败，
另有 13 条原 PASS 退化。新增 7 项为 6 PASS / 1 FAIL；不能通过删除新增
检查凑回 40，也不能把 47/18 当作达到原 40/0。

即时清理：Temp
`C:\Users\17559\AppData\Local\Temp\etg-reflection-21b26287119c47feb2d616c0db86e095`
为 409716 -> 0 B，主审独立核对路径不存在。csc PID24632，
start `2026-10-13T17:50:31.1089634Z`，exit 0；fixture PID11236，
start `2026-10-13T17:50:31.3260363Z`，exit 1。两者均已退出、双流有界
EOF、日志读回相同；当前 PID 查询 ABSENT，未发现引用本轮路径的活跃进程。
sourceFenceIntact/processesExited/finalizedClean=true 仅为基础设施收束证据。

本轮 local 六文件 83735 -> 83735 B，清理记为
`BLOCKED: ACTIVE_ISSUE17_EXCLUDED`。result/identity 保留失败与输入身份，
前后回执保留真实来源，test.log 保留全部失败原文，空 compile.log 保留编译
结果。未执行 Prepare/Apply，也未用其他方式删除或重试旧 BLOCKED。

完成这一轮四文档精审同步后，下一步按用户顺序 A2 native、A3 退休复核；
原 A 暂保持输入稳定以便比较，之后继续修复真实失败和七父完整同步合同。
没有提交未接受的产品或测试，没有新增 DSH、部署、Unity/Wwise 原生执行，
完整 Goal 未完成。

## 2026-10-14：开闸后三轮启动失败

用户已明确批准正常复跑，全线解冻；下方历史“不批准复跑”“静态 only”
均不再是当前指令。原 A/K2 继续，原 Run、第五代协调者和 `0/12` 余额门不变。
禁止新建/重启/轮换 DSH、改期望凑绿、删反例、包装失败；不得自动部署、
启动游戏或执行 Unity/Wwise 原生方法体。主协调只审查、独立验证、记录和同步。
范围登记 #17 评论 555、#8 评论 556、#4 评论 557，失败补录于
[#17 评论 558](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-558)。
此前已同步基线 `2d5e0f38c9226a9ce1695069ea67155403d5c1f6`。

### A：实际结果与交付缺项

以下路径均相对仓库根
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`。
三轮 `compilerExit=0`、`testExit=-532462766 (0xE0434352)`、
`status=FAIL_EXECUTION_OR_VALIDATION`、`checks=0`。断言尚未执行，
`failures=[]` 不是 `0/0`，不能沿用历史通过数或把启动失败算成预期反例。

| 轮次 / result.json | 字节 | SHA256 |
| --- | --- | --- |
| client：`local/issue17-client-main-ed4c3007f848/result.json` | 57051 | `F91F5B98102404977125985BBEB39FA606A7A6BFF0AAF13D0C2F37FF3DD4776C` |
| native：`local/issue17-native-main-20261014-ee66bced/result.json` | 5692 | `80539C5417898F005C95EACBCFF203EDA2CFB7462AB4B0AF170847657C671F4D` |
| retirement：`local/issue17-native-retire-20261014-56b56af3/result.json` | 5696 | `4ED9AE70EF95EF3A240F974C62433BC2B3C2F85392AACB405C001EA6CA4D1F6C` |

- Client 错误：`Missing or ambiguous client-authority fixture summary.`。
  输入清单 `local/issue17-client-main-ed4c3007f848/identity.json`，
  `16959 B / C8BF957997E0D78DD5607C325CF131577F59F52A036B6806FC1B6C2605EE8F7C`；
  主审核完 75 项原输入的路径、字节和完整 SHA256，均与核查时现盘相符。
  本轮未接生成前/完成回执，不补录，不能称交付完整。
- Native/retirement 错误均为
  `Missing or ambiguous native-hook fixture summary.`。
  两目录各自 `inputs.json` 均为
  `8610 B / E5EF687C8503EF8B88A67021D85BEF8684E1306FDEB09C181F1946A39F25479E`；
  各 35 项输入独立核对一致。两轮有 `run-start.json` / `run-completed.json`，
  但结果没有 Client 轮同等完整的子进程/EOF/结束输入围栏事实。
- 三份 `invocation.command` 都为空。原 A 提供的 pwsh601/602 摘要仍有
  省略号，尚欠无省略原始工具命令及每个 runner 退出码证据。已要求提取原
  记录，不回填旧结果，不把外层管道 `0` 等同实际 fixture 崩溃码。
- 首次两个无日期 native Out 在任何输出生成前被
  `NEW_DECLARED_OUTPUT_SCOPE_REQUIRED` 拒绝；已核目录不存在。改用日期后
  才产生上表两个 native 结果。此前未经逐轮记录/同步就串跑属于流程缺失，
  此记录不伪称当时已符合要求。后续须逐轮闭环后再下一轮。

这轮输入的主要候选身份：

| 路径 | 字节 / SHA256 |
| --- | --- |
| `src/EtgMultiplayerProjectileReflectionNative.cs` | `122311 / 5870ADA8465755A025E3121AAFBD37F4DDE17B8E55532702F64FCF265FB8566B` |
| `src/EtgMultiplayerProjectileReflectionCallers.cs` | `55433 / 3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E` |
| `tests/ProjectileReflectionClientAuthorityTests.cs` | `162713 / 6E41551F1617331FD77F26C23B86475D694DB750BBE4A4EBBC7979D9E9AF1A26` |
| `tests/test_projectile_reflection_client_authority.ps1` | `32898 / 0EB1923F70B704A7CC128BF9B6AC73F9416FA9FB785D01095E1107B75194B22D` |
| `tests/test_projectile_reflection_native.ps1` | `12036 / EC4B682C590C39D35654F56AF64812F8AB856BCA5F14E7005EE0DC9EEFD4D3EA` |

### 运行时崩溃定位和修复边界

主审只读取对应测试进程的 Windows Application/.NET Runtime 1026 事件，
时间为本地 `00:55:29.0980388`、`00:56:52.7063619`、`00:56:55.5580314`。
首个异常是 `System.InvalidOperationException`，位置：
`ProjectileReflectionTailTranspiler(IEnumerable<CodeInstruction>, MethodBase, ILGenerator)`；
经 `TargetInvocationException` / `HarmonyException` 包装，调用链经过
`ApplyTranspilers`、`PatchProjectileReflectionTailCallSite`、
`InstallProjectileHooks` 后到各 suite 入口。没有足够证据把根因写成“非法 IL”。

当前 `tests/ProjectileReflectionCallerTests.cs:94` 的 Range 夹具只有反射与计数，
没有 postprocess、PoolManager/Remove/CustomPostProcessProjectile 尾；
`tests/ProjectileReflectionCallerTests.cs:150` 的 Gun 只有委托调用，
没有真实 ReflectBullet 和属性 setter。产品 transpiler 要求这些锚点，
必须保持 hook 和反例，修忠实夹具/真实匹配后重跑，不能通过取消 hook 过启动。

`5870ADA8...` 另有已反馈的产品问题：四个 1:1 父入口仍在
`ClientReflectionEntryAbortable` 路径抛 Abort，KnifeShield 的真实
`DestroyKnife` 尾未执行，新增空尾 `return true` 不能算实际成功。
独立双 pending 嵌套、七父、逐颗授权、真实返回消费者仍开放。
正常复跑授权不以全部静态问题先完成为条件，但每次结果必须如实报告。

历史 client 四个失败仍需逐条验证，未被此次启动失败“修复”：

1. `an-accepted-contact-survives-the-round-trip`：接受后动画变化导致授权入口丢失。
2. `a-reentrant-contact-inside-the-replay-stays-native`：实际重入未发生。
3. `a-replay-that-fails-closes-the-guard-window`：失败重放后的 guard 窗观察未满足。
4. `a-second-request-while-awaiting-application-is-a-duplicate`：AwaitingApplication 重复请求未被正确拒绝。

原生离线 `225/0` 和退休 `231/4` 也未被本轮改写。现盘退休 runner 与用户指定
四失败的期望差异须照实交数，不改期望凑绿，不删除或“修绿”原四反例。

### 每轮清理与残留用途

Client 独占 Temp
`C:\Users\17559\AppData\Local\Temp\etg-reflection-fa7f4d6527b345fbb6957181f58f82ac`
已核实 `404734 -> 0 B`，目录不存在；注册编译器 PID 13840 和 fixture PID 31208
均退出，EOF/stdout/stderr/log 核验完成。该事实只覆盖本轮 Client。

| local 目录 | 清理前 / 后 | 结果及用途 |
| --- | --- | --- |
| `local/issue17-client-main-ed4c3007f848` | `74089 / 74089 B` | 4 文件，失败结果/输入身份/编译与崩溃日志 |
| `local/issue17-native-main-20261014-ee66bced` | `431748 / 431748 B` | 8 文件，输入/生成前完成回执/失败 exe、生成 cs 与结果 |
| `local/issue17-native-retire-20261014-56b56af3` | `431762 / 431762 B` | 8 文件，对应退休轮的独立身份和崩溃证据 |

合计 `937599 -> 937599 B`。现行 `tools/prune_local_admission.ps1:89` 对
`local/issue17-` 返回 `ACTIVE_ISSUE17_EXCLUDED`，因此 local 清理 `BLOCKED`。
未执行 Prepare/Apply，未改名、搬移或换删除方式，旧 BLOCKED 未重试，
也不把新文件说成已被旧计划逐文件拒绝。失败 exe/生成源码暂用于当前启动
崩溃定位，轻量输入与来源回执保留。后续清理仍只能调用既有 schema 3，
逐文件实际用途审查、精确计划 SHA、一次尝试和中断 Inspect 规则不变。

### K2：授权有效，执行前提尚未齐备

原 K2 已收到开闸指令；重复读取未 ack 的旧 FIFO 页不撤销用户授权。
Cannon 当前报告 `92765 B / AADE13CF902D385AE5F0C0AE323B010141A9A75530B2071BC497E37F9F4EF787`，
接入 generation/child 及部分输入闭包；Demon/Mine 同步、删除门
genId/completedBy 一致性、最终 cleanup/intent/未知终态拒绝及身份 cleanupGate
仍待完成。依用户要求记真实前提 `BLOCKED`，不硬跑、不补录；
齐备后运行 Cannon、Demon、Mine 完整独立回归，逐轮交全数并闭环。
本次主审未运行新 Host 套件、未改产品、未创建测试输出、未删除文件。

## 2026-10-14：新生成账拒绝与未合并身份复核

本节是 `df75da1adcb25810e534229d5b1b451ed702ad38` 之后的静态增量，
优先于下方旧候选状态。只继续原 A/K2，12/14 已归档关闭、余额耗尽 `0/12`；
主协调无产品实现。本次四文档范围见 [#4 评论 545](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4#issuecomment-545)。

### A：双端绑定已补，两个新场景仍不足以证明逐调用归属

所审静态快照（原 A 仍继续编辑，使用前须重新核对）：

| 输入 | 字节 / SHA256 |
| --- | --- |
| `src/EtgMultiplayerProjectileReflectionNative.cs` | `120540 / 824859561C66413493505BC3AB91E205EA29C0A6172D2360B5424D759397C226` |
| `src/EtgMultiplayerProjectileReflectionCallers.cs` | `55433 / 3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E` |
| `tests/ProjectileReflectionClientAuthorityTests.cs` | `160735 / 68862FCF51F837D3E8CE618EC57AE7BE1EBDCC29B36FA17BD56C7D420C0F486D` |

此前 `590F8F25...` 已为独立本体异常用例补 H/C 两端 inbound 绑定，并在 Pump
前取得 pending，以真实 `p.reflected` callback 抛错；Tick/Pump 本身并不绑定
处理器。此增量见 [#17 评论 547](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-547)。
随后 `6886` 在 `tests/ProjectileReflectionClientAuthorityTests.cs:1477` 接入 veto，
在 `:1521` 接入本体内再次 Contact，但仍有以下可定位的证明缺口：

- `:1537-1541` 只对同一 `pair.Replica` 再接触，`nested++` 不证明内层原体
  完成或独立 pending 存在；`:1552` 仅在全部返回后要求 outer 完成，旧全局
  槽也能满足。须观察外层尚未完成时的账，且实际驱动独立内层完成。
- `:1496` 的 veto 与产品 prefix 都是 `Priority.Last`，单凭相同优先级不能
  证明产品先消耗令牌；还须绑定真实 patch 顺序和被取消的授权调用，并验证
  本体/尾部未执行，不能把第一次 Contact 或其他调用的 veto 当目标证据。

已反馈 `msg_4a048bcaae3e`。原 A 仍须实现七父完整副作用、逐 pending 寿命、
Gun 真实返回消费者与多弹/乱序/单拒/重复/重入。当前不批准正常复跑；
最新实际结果仍 **40/4**，内存诊断为零不等于行为通过。

### K2：生成 helper 不等于真实生成点和清理用途已闭合

所审快照见 [#8 评论 546](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-546)：

| 输入 | 字节 / SHA256 |
| --- | --- |
| `tests/test_cannonbalrog_smoke.ps1` | `87754 / 426DBC7BABAEEEC1C671865C52E87540EA09AF7546F3D7664FFC9CCBF9D9898B` |
| `tests/test_demon_wall_death.ps1` | `90796 / AF8817D8703AEBAA12E3E6D5D5484232B76E305EA06789B6FB1A2399A70066F3` |
| `tests/test_mine_flayer_trails.ps1` | `88032 / 0077B96F27A437D19CAA85CDA5E003D9075E46F660C17616DAC335114EB1D8F7` |

以下行号绑定上述 Cannon 快照，不追认后续编辑已经通过：

1. `tests/test_cannonbalrog_smoke.ps1:615` 的 clock 写入、`:639/645/665` 的
   复制及 `:663/672/727/735/759/765/1221/1236/1256` 的 JSON/日志/mutant/结果
   写入仍绕过生成账。禁止清理时补录或按扩展名放行。
2. `:397-399` 删除前未核当前 bytes/SHA 与完成凭据；`:468` cleanupGate
   只看判活和 child 终态，不能替代逐目标身份复验。
3. `:376/385` 用最后 case 名代替失败与剩余用途，PASS 也会保留最后成功
   case，FAIL 无法据此保留共享输入/脚本/回退；不同 case 且 completed
   不是删除许可。生成账还缺唯一 generation/child 与完整输入关联。
4. `:205-208` 对缺失输入只是跳过；最终门须拒绝缺失 cleanup 或生成终态。
   精确校正：已有 `unprovenChildren -> problems -> FINAL FENCE problems`
   失败链，不能误报完全未接或在修改时删掉它；真实字段为
   `children/unprovenChildren/livenessConclusion/cleanupGate`。

已发 `msg_784f6a99352d` 与校正 `msg_352583d3fc46`，原 K2 继续三 runner
静态修改，未批准套件、Emit/csc、Temp 或删除。精确恢复和独立 PID `13/0`
不重做；原 Cannon 第 208 个变异失败及后 46 个未跑仍保留，三 Host 未接受。

### F20 与 G：证据支持的范围不扩大

- [#22 评论 541](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/22#issuecomment-541)：
  只读 Cecil 元数据支持 BankBagItem/BankMaskItem/PaydayDrillItem 的 nullable
  string ID 序列化/反序列化合同，不能据此认定某次用户日志的实际来源。
  `src/EtgMultiplayerPickupState.cs:139-143` 的 Chest null-consumer 说明不成立：
  `CachedChestData.Serialize()` 返回 `String.Concat`，Deserialize 的 IL000C
  无保护调用 `String.Split`。RecoveryFormat 10/ClientJournalFormat 11 未变，
  老解码器遇 tag 5 返回 null，进入 `Malformed recovery item.`；wire 132
  不证明持久化格式边界已处理。F20 runner 仍不运行，不复活已结算工作者。
- [#13 评论 544](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/13#issuecomment-544)：
  G 六候选路径与既有独立轮次全部 18 原始输入，当前完整 SHA/字节数一致。
  `local/issue13-companion-20261013-160446-543/result.json` 仍为
  `51408 B / 1265283E80D8DE53398A7A1C68BDE30909B71CC07345BC9CCDF6A3C33197AC89`。
  原 `116/0 + R13 91/0`、57 成员跨度、5 child EXITED/EOF、两个版本目标
  标签各 1 均保留原 stand-in 离线边界；不是本日新测试或联合 132/持久化/
  四端原生接受。原 Temp `0 -> 719021 -> 0 B` 是旧轮事实，不是本轮清理。

本次静态复核无新测试输出，`0 -> 0 B / NOT_CREATED`；没有删除或原生执行，
旧 BLOCKED 不重试，必要回执继续保留。全部候选、预发布和完整同步 Goal 开放。

## 第五代后续：判活 13/0 与未合并 runner 预审

本节记录文档提交 `fd987c0451442eaf9405241394e3061d710fa59f` 之后的新证据，
优先于下方候选快照，不改写恢复事故、历史失败或原生验收边界。
只继续原 A/K2，12/14 已归档关闭、余额明确耗尽 `0/12`；主协调无产品实现。
本次四文档小闭环登记在 [#4 评论 531](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/4#issuecomment-531)。

### K2：当前判活函数的独立受控验证

Demon/Mine 精确恢复及逆原 Edit 核验已经完成；下表是恢复之后原 K2 新修
PID 判活与 Cannon 失败标签的候选，不再要求它等于恢复 POST 身份。

| 输入 | 字节 / SHA256 |
| --- | --- |
| `tests/test_cannonbalrog_smoke.ps1` | `81539 / 5FBAAF0C80E3A9D313FD3A050D45402906F2A23A5FFA83B5F574670510CE3CA5` |
| `tests/test_demon_wall_death.ps1` | `84771 / 33653CA4103A64D568DE05469D9C42F4E7525673E32BC91A6678091000676766` |
| `tests/test_mine_flayer_trails.ps1` | `82007 / C003575C0E5ADA97225095721A638D7ACA3134EAECFBB4CB5C6B7D0213538CAE` |

先审查当前 `Get-K2LiveConclusion([string]$Root)` 的完整函数，再从冻结字节
解析 AST。三份函数逐字一致、ParseError 为 0；仅定义这一函数，以进程查询/
CIM/控制者链替身提供观测，不执行整个 runner、历史脚本或实际进程管理。
函数 UTF-8 SHA256 为 `49B475B8A29D81F53808A961F71F7D065DB3FE2C796CEB730CD22E43F7EDDA70`。
登记见 [#8 评论 529](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-529)，
结果见 [#8 评论 530](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-530)。

控制使用 PID `32312`、登记时间 `2026-10-13T09:33:16.3411336Z` 与复用时间
`2026-10-13T09:34:36.4709450Z`；下表为期望且实际一致的 orphan/unknown/reused：

| 控制 | 结果 |
| --- | --- |
| 明确不存在 / 同一实例 / 确认 EXITED+EOF 后复用 | `0/0/0` / `1/0/0` / `0/0/1` |
| 复用缺退出确认 / 复用缺 EOF / 缺登记启动时间 | 各 `0/1/0` |
| 当前启动时间不可读 / 进程查询拒绝 | 各 `0/1/0` |
| 复用且新实例镜像位于 root | `1/0/1` |
| 复用且命令行引用 root / 消费者镜像不可读 / CIM 拒绝 | 各 `0/1/1` |
| 记录 PID 已不存在但仍有命令行消费者 | `0/1/0` |

同时断言同实例的 `recorded-child-alive`、复用的
`recorded-child-instance-ended-pid-reused` 及两端完整时间。结果 **13/0**，
退出码 0、`K2_LIVENESS_INDEPENDENT_13_0`，三 runner 前后完整 SHA 稳定。
不将这个受控模型写成实际操作系统 PID 重用实测或整个 runner 安全验收。

Cannon 原夹具新增重复 Clear 后旧 continuation 不得采样控制，要求标签已改为
`capture generation token never null across clears`；旧单次控制仍保留。
尚未重跑变异：最后正常套件仍是基线 `610/0`、前 207 个变异捕获、
第 208 个存活、后 46 个未运行，不追认当前候选已经杀死变异。

正常三 Host 仍受清理门阻挡：当前 `Invoke-K2Cleanup` 把任意失败整根保留为
`minimal-repro-on-failure`，不满足 2026-10-12 的按实际用途保留要求。
原 K2 须静态补生成来源、必要冻结输入/当前失败最小证据、已无用途生成物处置
及 `reused` 最终回执，见 [#8 评论 528](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-528)。
不按扩展名或失败状态推断删除许可；无实际 Temp/删除许可，不重试旧 BLOCKED。

### A：已修空引用，但负控还未接完整

已复核 Native `120540 B / 824859561C66413493505BC3AB91E205EA29C0A6172D2360B5424D759397C226`
构造逐调用 client 载体，并在 Host 完成入口对空 entry 分流；Callers 仍为
`55433 B / 3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E`。
这解决下方 A391 的两处确定空引用，不代表七父合同已经成立。

`535A280E...` 夹具在 `RunParentTail` 先调用 ReflectBullet，再重入/抛尾部异常，
却要求 `!failed.bodyCompleted`，属于错误期望；它与“本体内部失败”不是同一层。
原 A 后续已更正该期望，但只增加未接入用例的干涉 helper 还不是完整负控：
prefix 抛错发生在本体之前，`Priority.Last` 相同本身也不能证明谁先执行。
原 `ProjectileReflectionNativeTests.cs` 的 ReflectBullet 本体在增加调用计数后
调用 `p.reflected(p)`，已要求 A 用该真实 callback 驱动本体异常与嵌套；
只在往返结束后断言 completed 为 true 仍不能区分旧全局槽实现。

仍需逐调用/两 pending 隔离、其他 prefix 拒绝、逐 pending 寿命、七父同步
副作用、Gun 外层真实返回消费者和多弹/乱序/单拒/duplicate/重入控制。
只允许原两反射源及原夹具继续静态修改，runner/其他源码冻结；最新正常实跑
仍 `40/4`，没有新 Emit/csc/套件，诊断为零不是通过。

### 其他候选：新 runner 预审拒绝点

- Goop `tests/test_goop_source_cause.ps1` 为
  `54910 B / 75285BD30A0D52D7B1CE6FCA3DADCBB357661074760550DC3906496FE110C94E`，
  `tests/test_issue9_goop_suite_replay.ps1` 为
  `23375 B / 3FF04728C6084DF1E123F15B54DE2B15C956B70EFEA728BB209D604B246D6F6C`。
  前者 `Invoke-BoundedChild` 在 Start 后缺总 finally，异步读取/等待异常可在
  返回账目之前失去已启动子进程；`New-OwnedScratch` 创建后、返回所有权前的
  异常可能留下未登记根。清理前无内部重解析点完整证明，子进程门未要求管道
  排空，框架/隐式引用未完整绑定。这些共享 helper 也影响回归 runner。
  详见 [#9 评论 526](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/9#issuecomment-526)。
- F7 `tests/test_enemy_explosion_lifecycle.ps1` 为
  `18539 B / 78A81C0D628AA2678195C619C0BA541D414D6058B8F0BFF47D443B0867861A0C`，
  `tests/EnemyExplosionLifecycleTests.cs` 为
  `26003 B / 92306277121AABCBB0FB0348B6D2F3DE9A8B134A762B7D6D39E1BB649E6CC118`。
  `Start-Process -Wait` 无界且无启动即登记/流收尾；进程或镜像查询失败被忽略，
  无命令行/后代/未知消费者证明。检查存在后 New-Item -Force 不是独占所有权，
  finally 目录存在即递归删除不能证明归属；local 结果根缺同等边界/所有权门。
  csc.rsp/框架输入未绑定，变异接受任意 FAILED 标签而不是各自精确标签。
  详见 [#11 评论 527](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/11#issuecomment-527)。

两者本轮都没有运行，不把工作者旧自证改写为新失败或新通过；不复活已完成
工作者，不缩小剩余候选或完整 Goal。F7 旧防御性产品改动已退役的边界不变。

### 本次输出与同步

13 个控制只用内存、无文件及额外测试子进程，`0 -> 0 B / NOT_CREATED`；
其余均为静态审查，没有实际清理。必要当前输入身份及控制矩阵保留在本节和
对应 Issue，所有旧 BLOCKED 保持原状。仅四文档按 #4 评论 531 提交；
产品、runner、夹具和其他工作者 WIP 均不夹带。未部署、未执行游戏/原生体，
原 Task、整批候选、下一版预发布与完整玩家可见同步 Goal 均未完成。

## 第五代主审：精确恢复通过，A 与 Host 验收仍开放

主审 `term_88874a93-4d52-46ca-b759-350c95d394ce` 已正常接管原
`run_d6efcfa69096`，消费代次 5。本节是新证据，不将下方旧失败改写为成功。
只接续原 A/K2；没有新工作者、轮换、主协调产品实现或原生执行。

### K2：恢复来源、写盘与独立逆向核验

- 真实调用链为已安装 `@deepseek-ai/dsh-tool-fs` `0.2.0-rc.2` 的
  `parseEditArgs -> ctx.fs.editText`。`dsh-fs-local` 同版本先将整份 UTF-8
  文本与 old/new 的 CRLF 规范化为 LF，再按原始前 4096 字符的 CRLF 与
  LF-only 计数恢复；只有 CRLF 严格更多才恢复为 CRLF。
  根包与嵌套包实现 SHA256 均为
  `63FBB41D2C33E07111884B798BE507E68C2752ACAB8249C821C20ADE436E894F`。
  这是原工具的确定语义，不是枚举换行凑 hash。
- 原 K2 `NEW4223 / chatcmpl-tool-bff9577277fc11df` 的完整命令与
  `NEW4228` 结果经主审只读核对：计算和比较均用完整 SHA256，
  Demon 六个、Mine 三个历史锚点相等。此前 `pwsh385` 的前缀比较及漏掉
  OLD2955 后 NEW489 身份仍是不足证据，不追认其当时通过。
- 最后成功 Edit 为 Demon `NEW2415 / call_62d524b51d64459dbd78e8da`
  与结果 `2420`，Mine `NEW2424 / call_f096f40e88544d33ac69df44`
  与结果 `2429`；分别将策略检查固定为完整五参行及 opcode 唯一性，
  精确增加 `475/505 B`。主审核对原 `toolCallId`、`isError=false`、
  原绝对路径和 old/new 字面量，没有执行任何历史命令。

| 文件 | PRE 字节 / SHA256 | 当前 POST 字节 / SHA256 |
| --- | --- | --- |
| `tests/test_demon_wall_death.ps1` | `82711 / 2B7F20496C3680254E42079B7C67303A794949799BAEBA648C9DD9C6F2DB3080` | `83186 / CE0DCDADD934EADC5A061ACB938B465B7C424B22234AA899416FE3A43EC2DAB0` |
| `tests/test_mine_flayer_trails.ps1` | `79917 / B09030C59AFC4882A00006EA7D62C00E7A19D3282594C3DA065D92C0928B02CA` | `80422 / 43D5465012427F28146E7F4A21D1BEDBF53E5B1B5A6463FEFDD6E9D8E79D03DF` |

限定写回登记在 [#8 评论 519](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-519)。
原 K2 `pwsh391` 在当前盘、内存 PRE/POST 硬门后只写两个最终文件，
没有中间文件或历史脚本执行。主审随后独立读盘，在内存逆唯一的原
`new_string` 得到上表 PRE，再正向还原与磁盘逐字节相等，末次回读稳定。
两文件均无 BOM、UTF-8/LF，目标及全部祖先到卷根无重解析点。
Cannon 当时仍 `79943 B / F8C4EC1DCFC80A1C9F836D01AB064EB739834FAA983117D6C9AEAB324442724E`。
独立结果见 [#8 评论 520](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-520)。

只接受“历史候选精确恢复”，不接受 runner 安全或 Host 行为。Cannon 第三轮
仍是基线 `610/0`、前 207 个变异捕获、第 208 个 `capture-generation` 存活，
剩余 46 个未运行。原 K2 继续重复生命周期控制与 PID 复用身份判断，再经
静态审查、冻结、Issue 登记后安排三个 Host 完整回归；没有继承旧单轮许可。

### A：逐调用载体仍有确定错误

本次已核对的候选身份为：

| 路径 | 字节 / SHA256 |
| --- | --- |
| `src/EtgMultiplayerProjectileReflectionNative.cs` | `120000 / A391017D4291E52599220A21C5788122D6EECAEF5D858657F1C990E3B0DE3085` |
| `src/EtgMultiplayerProjectileReflectionCallers.cs` | `55433 / 3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E` |
| `tests/ProjectileReflectionNativeTests.cs` | `48861 / D01951F4E3F5350D4104638233D1B52CF8A5B251E38EE611FBA5F1FB417999D5` |
| `tests/ProjectileReflectionClientAuthorityTests.cs` | `148497 / 045C1B321EFE1CEB262BBA72A5C5DEF79B090A53D3C82DBF3125AF66F5AA8AAB` |
| `tests/test_projectile_reflection_client_authority.ps1` | `32898 / 0EB1923F70B704A7CC128BF9B6AC73F9416FA9FB785D01095E1107B75194B22D` |

真实元数据复核仅通过 Cecil 读取程序集，未执行游戏程序集方法体：
`PassiveReflectItem.ReflectBulletsInRange` 是 static、返回 Int32、八参；
`SilencerInstance.DestroyBulletsInRange` 是 static、返回 void、九参；
`Gun.HandleHeroSwordSlash` 是 instance、返回 void、三参；
`Projectile.LastReflectedSlashId` 是 instance Int32 property。
元数据输入 `Assembly-CSharp.dll` SHA256
`C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3`，
Cecil SHA256 `7AE470288FFF4A402899C254D0A76CEFEF55877F5C54F96E83C797CC5BB6E2F6`，
前后均稳定，无磁盘输出。

此前 `9C8C...` 候选把 Range/Silencer 误判为 instance，已经改正；此前
global `deferred.executing` 完成归属已移除，但当前 `A391...` 在
`BeforeProjectileReflection` 中先 `call=null`，授权分支却直接写
`call.granted=granted`，尚未构造该载体。其 finalizer 又先进入
`CompleteProjectileReflection` 的 Host 完成路径，client 没有 Host `entry`，
后续 `entry.pendingCaller` 仍会空引用。两处已通过原 Dispatch 邮件
`msg_67de8de15f8a` 反馈，不以编译诊断为零替代执行正确性。

仍须完成 THIS-call 状态绑定与嵌套/拒绝/异常负控、逐 pending 寿命、
七父完整副作用、Gun 外层真实返回消费，以及多弹/乱序/单拒/duplicate/重入夹具。
正常实跑仍 `40 检查 / 4 失败`；本轮没有 Emit/csc/套件。

### 清理与同步边界

本次静态、原日志与内存逆 Edit 核验没有新临时文件，额外占用 `0 -> 0 B`。
恢复脚本为必要开发输入，原 v4、当前基线和活跃失败最小证据继续保留；
所有旧 `BLOCKED` 不重试、不绕过。仅 #4 评论 516 登记的四份当前文档进入
本次同步，产品/runner/夹具 WIP 不提交或接受。原 A/K2 均未结算，
余额明确耗尽仍 `0/12`。完整玩家可见同步 Goal、其他候选与下一版预发布仍开放。

## 再次换会话前：A/K2 最新未接受边界

用户要求交接新会话，本节记录当前未完成工作，优先于下方早期 A/K2 快照；
不改变 H4 已限定接受的 90/0 或任何历史失败。交接范围见 #4 评论 508，
实际文件身份和原 Task/Dispatch/incarnation 见 [交接顶部](DSH_HANDOFF_20261013.md)。
没有新主审套件/Emit/csc/Temp/文件产物，本次额外临时占用 `0 -> 0 B`。

### A：有真实父载体，不等于七父合同成立

当前 Callers `55433 B / 3C17459F5DC9B1D0B8344B237352883686CAD5D4AC18A605AC198838EDF4687E`，
Native `113614 B / A64BCAA7460D2335B74499060DFDA1EA875FB59E9EC1FF525D78539C8773778A`。
静态复核发现：

- `src/EtgMultiplayerProjectileReflectionCallers.cs:638-641` 的 immediate 分支
  已先创建真实父 method/instance/完整 args 载体，不再跳过 deferred 赋值。
  `CompleteNativeReflectionCaller` 仍按整 scope/record 的 replayed/waiting 标志保活，
  必须验证一个 grant 到达后其余 pending、拒绝/超时及嵌套 finalizer 的寿命。
- `src/EtgMultiplayerProjectileReflectionNative.cs:999` 的
  `ExecuteGrantedClientReflection(ClientReflectionPending pending)` 仍用
  `executed = pending.consumed` 代表完成；恢复上下文后才调用
  `RunGrantedReflectionTail(ClientReflectionPending pending, NativeReflectionDeferredCall deferred)`。
  这不能代替原体、尾部、异常及授权窗口的行为证据。
- 尾部分派只按 `deferred.method.Name == "HandleHeroSwordSlash"`，未完整绑定父类型/签名；
  其他父一律把 `arguments[7]` 当 applyPostprocess。
  真实 `SilencerInstance.DestroyBulletsInRange` 的参数 7 是 `useCallback`，
  参数 8 是 callback；反射分支绕过 callback/DieInAir，不应执行范围反射的池/后处理尾部。
  SpawnManager 缺失仍可能跳过池操作后返回后处理成功。
- `tests/ProjectileReflectionNativeTests.cs` 新增的是
  `public int LastReflectedSlashId;` 字段，但真实 Projectile 为 Int32 property，
  有 `get_LastReflectedSlashId/set_LastReflectedSlashId` 且无同名字段。
  静态编译通过不能验证依赖 setter call 的 transpiler。
- KnifeShield 的 IL_0024 SkipCollision 属于 Owner 是 PlayerController 的不反射分支；
  实际反射分支为 m_lightknife 判定后的 IL_0055 ReflectBullet、IL_005C DestroyKnife。
  不能把别的分支副作用当成反射前置动作。A 对 #3/#4/#5/#6 和 Gun 返回消费者
  及多弹/乱序/单拒/duplicate/重入夹具仍自报未完成。

元数据核验只用 Cecil.ReadAssembly，不加载游戏程序集或执行方法体。
工具 `BepInEx/core/Mono.Cecil.dll` SHA256
`7AE470288FFF4A402899C254D0A76CEFEF55877F5C54F96E83C797CC5BB6E2F6`，
输入 `EtG_Data/Managed/Assembly-CSharp.dll` SHA256
`C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3`，
前后稳定、InMemory/ReadSymbols=false/Dispose。最新实跑仍 40/4；
44 例、26 trees/43 refs 的内存诊断零错误不是正常套件通过。

### K2：后续成功 Edit 链的精确锚点

`pwsh-371/372` 已在纯内存走过旧机械链，Mine 已按目标跳过 2091/2109。
终端只打印多数 SHA 前缀，不能据此宣称整链完整 SHA 已验证。
Demon PRE-FIVE 82727/2EA4C189...、POST-FIVE 83202/AE648A33...，多 16 B；
Mine 末尾 80443/AD68801C...，多 21 B。无目标文件写回。

主审只读原新 v4 日志的 command/result 数据，得到以下原落盘身份：

| 原调用/结果 | 目标 | 字节 | 完整 SHA256 |
| --- | --- | ---: | --- |
| NEW489/result494 | Demon | 79665 | `8F6558C248073747693D6B780AF7B00753AFB0D20238C483CA54D854F73FDF1C` |
| NEW1056/result1061 | Demon | 80613 | `C61750A1655B6025CAADB337790255694AB845EF37CD3ED104C97E61A641C794` |
| NEW1083/result1088；NEW1092/result1097 | Demon | 80997 | `3C6C5EA25F91915A299BC6A6560A67A441DB558844B0CEC3EE31CA722E412D3D` |
| NEW1218/result1223 | Demon | 82170 | `737CA19063DA4469F7410CEA2F3009B76A8525E8C6AA9D0F50DBC8DF7454762F` |
| NEW1218/result1223 | Mine | 79376 | `70980F4CF2FF06C1F03413B2D3CFA33B488F1EC5E77896BFD955A8C937867343` |
| NEW1344/result1349 | Demon | 82711 | `DB2DD539BFD9921A65FC732876781AE9DF316F5C687F3DC3A7E2CAA2D88C5966` |
| NEW1344/result1349 | Mine | 79917 | `6CA6A21268436EBE07C4958752F59542D60FA45066763D3B0C181967412C85F7` |
| NEW2241/result2246 | Demon | 82711 | `2B7F20496C3680254E42079B7C67303A794949799BAEBA648C9DD9C6F2DB3080` |
| NEW2241/result2246 | Mine | 79917 | `B09030C59AFC4882A00006EA7D62C00E7A19D3282594C3DA065D92C0928B02CA` |

NEW1344 与 NEW2241 字节数相同但 SHA 不同，中间 NEW2106/2115 是各 40→40 B
的 clock expectation 修正，必须保留；NEW2415/2424 才是最后五参 Edit，增 475/505 B。
K2 在 NEW1065 后推算 81013，而原 NEW1083 已明确为 80997，
因此“只在 NEW1137→1308 出现 16 B 偏差”的说法错误。
不得枚举 OLD2118/2163/2955 的 LF/CRLF 组合凑最终 hash。

下一核验应定位 NEW1056 以前及 NEW1065 的成功 Edit 语义/次数，保持原序：
NEW894 replace_all=true、old155/new259；NEW903 old87/new397；
NEW1065 replace_all=true、old78/new142。NEW1137/1146 old760/new1933，
NEW1308/1317 old752/new1293。相关 Edit 参数为 LF，不能自行归一化历史混合换行。
仍须先两遍建立最终 tool/result 表过滤失败，再按成功 Edit/真实机械转换交织；
hook pass 不等于写成功，shell exit1 也可能发生在目标已写之后，须逐目标核原结果。

日志均在
`C:\Users\17559\.dsh\sessions\--G-SteamLibrary-steamapps-common-Enter~0020the~0020Gungeon-multiplayer_mod--\`，
OLD=`df251671-2a8a-4f23-8dcc-f5441dcd2b14/session.v4.jsonl.zstd`，
NEW=`ea2597c8-c935-46e3-8454-00366b86093d/session.v4.jsonl.zstd`。
只读 reader 为
`C:\Users\17559\.dsh\profiles\dsh-tui\node_modules\@deepseek-harness-tui\dsh-tui\lib\types\dsh-adapter\compat\sessionLog.js`，
接口 `readSessionEventsFromFile(path, 200000, 900000)`。
历史命令只作数据，不执行/IEX、不生成中间文件、不改已拒清理方式。

## H4 第二轮正常 route：90/0，有限范围归档

当前接受记录以本节为准；下方首轮 `90/3` 和各次静态红控是保留的历史，
不得改写为成功。运行前范围/冻结复验见 #13 评论 496/497，正常结果与清理见
[#13 评论 498](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/13#issuecomment-498)，
五路径同步及生命周期闭环见 [评论 500](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/13#issuecomment-500)。

### 真实生成体与冻结资格

- 统一生成器的真实 `FullSpan/ToFullString`、manifest 的
  `sourceSliceSha256` 和 parent 消费合同，不修改旧 receipt 或 7 SUT。
  三个错误夹具按真实 wire 语义修正：spawn 使用真实 Magic 和非空完整 payload；
  零 OwnerId 是合法 wire 正控，两 lease 与 capture sequence 零仍拒绝；
  name 上限按实际 17 字符 guid 长度计算，不降低 256/257 边界。
- 主审调用真实 `New-RouteAdapter`，内存生成文本 `182885` 字符，
  SHA256 `F89C16C73ECCF89277BEBAD0F9638923E0750C8472C3B4AD8F07E65584024BDC`。
  执行真实 child 的 memberSpans projection 和 parent 完整 `entryRow` foreach；
  只将三个读取文件的 AST 节点换为内存读取边界，并映射存在/枚举边界。
  不是手填理想 manifest，也不是声称整个 parent 源码未改写运行。
- baseline 为 `validated=3/problems=0`；缺生成文件为 `0/6`，
  错生成切片、片段不在生成体、错签名摘要、半截源跨度、重复跨度及缺源摘要
  六项各为 `validated=2` 且有真实拒绝问题，八控均符合预期。
  首次联调因已授权的 A 两源并发修改，307 项输入中两项漂移，整体 `exit1`；
  这是调度重叠，不是 A 越权。重新冻结后的独立轮 `exit0`，
  307 项输入哈希及 301 src 文件集合均稳定，未 Emit/csc、未写文件或产生 fixture。

### 正常运行及输入身份

2026-10-13 21:14:37 至 21:17:22，主审 `session47558` 正常模式终止 `exit0`：
`SUMMARY checks=90 failures=0 nativeUnityExecution=false`，`passed=true/problems=[]`。
仍使用 `-Mode route -SourceDirectory src -Label main-h-route
-ChildTimeoutSeconds 900 -AllowBomOnlyProtocol`，未用预期失败模式。

| 路径 | 字节 | SHA256 |
| --- | ---: | --- |
| `tests/test_authored_audio_review.ps1` | 81648 | `5118975761CC5338BA7E9E5DC605D195B800C294C4D4CF31CDD9AF8732D9B074` |
| `tests/test_authored_audio_world_route.ps1` | 19377 | `FBEB2F76B286C26A0D752F307F8C11E52F487301695A90EFE65FF1887BE5A528` |
| `tests/extract_authored_audio_route.ps1` | 60956 | `8FF6C7C4AD28EAD7D04F5DB85A85AF9CEAA8CA35836835FF0FCA99E1303D2EBE` |
| `tests/AuthoredAudioWorldRouteTests.cs` | 16915 | `15935704848ADDC5F6E9699F9438E4D1190C5D6EBC53ADF1495A5F61F32D5781` |

结果文件为
`local/issue13-audio-20261013/route-e6ade6bc7ac34c0f83ec3f70053abe15.json`，
`390493 B / EDF43CC94C87F42A76FD73F3A5E01F8B4F0F27FAFAC87AE6F3896E056EA260F9`。
独立核验 333 条 before/after 记录、319 唯一路径的当前 SHA/bytes，
以及 301 src 文件集合全部稳定。`routeEvidence=COLLECTED`、`records=2`、
`problems=[]`，三个完整入口跨度 `validatedCount=3/validated=true`；
manifest SHA 为 `9DB2A98FAC6D443B2A930E376F0D0FF47AF917380A674CBF65A53711906D2C6F`。

Protocol BOM-only 显式证明仍完整序列化：旧 `87412 B /
70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213`，
当前 `87415 B / C3C742C425D414FEA4EAA8FDC2D5D4554D148A542AA25E744F0968699AA13AA6`，
去除唯一头部 BOM 后精确等同旧值，其余六个 SUT exact。
旧 receipt `5303C84D54795D037CA83F48E619EFD1EFCA9FD4B324727A480AFF9E963E42F0`
和 candidate `90774D9609FB00476C6014C17EF00D7190F0B141C1B11DEE59EB2243B2B23B66`
均未改；candidate 只核身份，不加载。

parent PID23260、csc PID33296、fixture PID16696 全部终止，
compile/run 均 `exit0/terminal/drained/confirmed=true/timedOut=false`。
编译仅三个 framework 引用和冻结自有源码；实际加载仅 mscorlib 与自有 fixture，
无游戏程序集、Unity/Wwise 原生体、部署或网络执行。

### 即时清理、归档及剩余范围

本轮只清理 fresh Temp
`C:\Users\17559\AppData\Local\Temp\i13-review-cc48aa1a81fd49acb3af706565259e6e`，
`8653145 -> 0 B`，`verified/removed=true/blocked=[]`；
主审复查目录不存在且三个精确进程均已终止。保留正常回执 `390493 B` 和
首轮失败回执 `391575 B`，合计 `782068 B`，分别用于当前基线和失败追溯。
旧 BLOCKED、必要 candidate/receipt 和其他 WIP 均未清理；归档阶段额外临时输出 `0 -> 0 B`。

精审上述四测试路径及 `docs/current/issue13-dsh-audio-review-20261013.md` 后，
用 `tools/sync_gitea.ps1` 同步为 `1e2a6a66a9d9a3227152656c6961b9a16d76385f`，
仅五路径、`refs #13`，没有夹带其他产品/测试。仓库检查为
`2159 files; 70572717 unique blob bytes checked`，逐检查一个待推提交；
HEAD、origin/main 与 Gitea 最新提交三方一致。

H4 本人有效 `worker_done=msg_d28412024a7c`，
`task_1c4693cc36c8 / ctx_72cb57d35e4d` 已自动结算 `succeeded/settled`。
`worker-release` request `ca917f5c-2a21-4c17-9d43-4e8a95207ac9`
返回 `retained/external_terminal/processAction=none/archive=null`。
归档后按既有授权精确关闭 `term_0cfec538-01c2-4562-a785-e195c62b6056`，
`ptyKilled=true`，同一 incarnation `b1f96d76-8b5e-45fe-a503-2a3f9d29a2c5`
回查 `observation=exited/exactWorker=true/connected=false/writable=false`。
资源投影仍保留 external/not_requested，不伪称 Orca 自动归档或自动释放。
累计 12/14 已归档关闭，不给 H4 新任务。

期间 Orca runtime 从 `e007f088-6fd8-4aca-9504-5b45cba87a80` 变为
`1bd1172d-77ac-4132-bfbb-2280cedf8b22`，收件箱出现 `consumer_fenced`。
核实真实协调终端仍为 `term_f1ad19a9-c5cf-416e-897f-248b3e30dc14`、
原 Run 归属未改后正常 `run-use`，消费代次 3 -> 4；未新建 Run 或重启工作者。

只接受 H4 的源绑定 World 路由离线任务；默认 capture 全套未重新执行，
声音听感、Unity/Wwise、原生、四端、Steam、性能和 G/C/F/E 协议 132 联合仍未验收。
A 两反射源及原夹具已解冻，最新实跑仍为 40/4，七父完整合同尚未完成；
K2 仍在原会话纯内存恢复 Demon/Mine，未到两个检查点，不写回或运行旧基底。
完整 Goal、本批剩余候选审查及全部收尾后的预发布均继续开放，余额耗尽确证 `0/12`。

## H4 正常 route 首轮：90/3，未接受

本节保留基于已同步文档检查点 `e3f6fe44a36664b5ea34c4378bccc6ef699a6b4c`
的首轮独立执行记录；下节是更早的静态审查历史，不再表示 route 尚未启动。
范围/运行前登记见 #13 评论 490，结果、清理及返修见
[#13 评论 491](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/13#issuecomment-491)。
原 A/H4/K2 的 Task/Dispatch/incarnation 均未更换，未结算或关闭。

### 运行身份与边界

- parent `tests/test_authored_audio_review.ps1` 为 `81641 B /
  16B5B85B11E0614E189EE1455FB9AE908A9D96AC293217374FE3588E3ABF4A62`；
  child `tests/test_authored_audio_world_route.ps1` 为 `19377 B /
  FBEB2F76B286C26A0D752F307F8C11E52F487301695A90EFE65FF1887BE5A528`。
- extractor `tests/extract_authored_audio_route.ps1` 为 `60796 B /
  2536D750C9B0BE082EE389EFA736DF176431A3A268A6CF7FC8355BE4786DDB8C`；
  fixture `tests/AuthoredAudioWorldRouteTests.cs` 为 `15697 B /
  53ED8B2D7ADA65A49345F75286783E9BD4ADF36FCE78F72F4F8F05417D5F4041`。
- 原 A 冻结两反射源和夹具、H4 冻结四测试输入后，主审使用经核 PowerShell 7
  正常运行 `-Mode route -SourceDirectory src -Label main-h-route
  -ChildTimeoutSeconds 900 -AllowBomOnlyProtocol`，未使用预期失败模式。
  旧 receipt 为 `local/issue4-20261013-072458977-278b0bee/result.json`
  (`5303C84D54795D037CA83F48E619EFD1EFCA9FD4B324727A480AFF9E963E42F0`)；
  同目录 candidate DLL 为
  `90774D9609FB00476C6014C17EF00D7190F0B141C1B11DEE59EB2243B2B23B66`。
  二者未改，candidate 只核身份，不加载。
- 运行前，主审在真实未改写的 entry foreach 上完成正常及六负控：
  正常计数 `2 -> 3`，缺生成文件、错生成片段、片段不在生成体、错签名 SHA、
  半截源跨度及重复跨度均保持 `2` 并拒绝。真实 finally 五态和 BOM 五态亦经内存控。
  这些局部控不等于 extractor 实际输出与 parent 已端到端兼容；本轮正是发现该缺口。

### 真实结果与问题

2026-10-13 20:25:12 开始，20:27:54 `session71025` 已终止 `exit1`。
结果为 `SUMMARY checks=90 failures=3 nativeUnityExecution=false`，三个失败为：

- `route-msg-enemy-spawn-complete-family`
- `route-audio-zero-owner-id-refused`
- `route-audio-name-limit-boundary-accepted`

另外，三个入口均被 parent 拒绝：parent 读取 `entry.spanSha256`，
extractor 仅输出 `sourceSliceSha256`；extractor 使用 `Span` 的 offset/length，
parent 独立 Roslyn 校验要求 `FullSpan/ToFullString`，三项不一致。
总计 10 个 problems 包含 child exit/testExit/runExit/summary 的层级重复报告，
不能解释成 10 个独立产品缺陷。须依据真实协议语义分类上述三个失败，
不删控、不改产品迎合错误夹具、不降低完整方法/唯一性/摘要校验。

唯一结果文件为
`local/issue13-audio-20261013/route-c76bcad0f88a4dd78f0daebfa862f30e.json`，
`391575 B / F7F24F93AFD15E92FD228A2D7142911E1130FF06E100A0E97A4808FBAEBD6CB7`。
`routeEvidence=COLLECTED`，真实 children/compile/run/result 均保留；
三项 adapter span 的 `validatedCount=0`、`validated=false`，符合失败事实。
333 条围栏记录（319 唯一路径）前后稳定，主审逐条比对并事后复哈希无漂移；
Protocol 仅允许新增 BOM，批准值已完整写入 `route.bomOnly`，其余六个 SUT 精确一致。

父 PID4768 已终止；csc PID4948 `exit0`、fixture PID8820 `exit1`，
均为 `terminal/drained/confirmed=true`、`timedOut=false`。
显式编译仅引用三 framework，实际加载仅 mscorlib 与自有 fixture；
无游戏/Unity/Wwise 执行，无部署或四端/声音实机验收。

### 即时清理与接续

只清理本轮 fresh Temp
`C:\Users\17559\AppData\Local\Temp\i13-review-09bb0217e5434cc4a0443fa04064e42d`，
`8644376 -> 0 B`；回执为 `verified/removed=true`、`blocked=[]`。
主审 `Test-Path=false`，20:28:26 相关消费者进程扫描为空。
保留上述 `391575 B` 必要失败回执用于返修与身份追溯；未重试旧 BLOCKED 根，
未清理旧 receipt、必要 candidate 或其它 WIP。

主审已明确解除 A 两反射源及夹具冻结继续原任务，正常 runner 和其它 src 不动；
A 最新实际反射套件仍为 `40/4`，逐颗 ClaimReplay 与整父 Invoke 不等于七父
完整同步尾部/真实返回合同已完成。原 H4 仅四测试输入解冻静态返修，
7 SUT/旧 receipt/candidate 不动，未许可下一轮套件/Emit/csc/Temp。
修后须以 extractor 真实内存生成体和 manifest 联调 parent 消费者，再重新冻结独验。
K2 仍在原会话纯内存恢复，不写旧基底或中间文件。余额耗尽确证仍 `0/12`。

## 新主接管后的静态审查与重排

本节是基于 `5bc6189aa17dc307649fc00e614b778cb7bb3730` 的已执行只读审查，
不是 route 或反射套件通过记录。原 Run 已由新主真实终端
`term_f1ad19a9-c5cf-416e-897f-248b3e30dc14` 接管，generation 为 3。
Issue 范围和接管记录见 #4 评论 476、#13 评论 472/474、#17 评论 473。
三个原 Task 未结算，没有新增、重启或再轮换工作者。

### H4：尚未达到正常单轮门槛

已完整阅读 parent、child、extractor 的真实代码。原 parent `tests/test_authored_audio_review.ps1`
62909 B / `D24BBBA74FA7A13F1898AAA4E128DF732211C4071FCE1940B625087D1A674AD9`
存在以下缺口，已交原 H4 返修：

- 预检按问题文本白名单决定是否拒启，漏掉重复 fence 行、BOM 拒绝及输入身份失败；
  被拒的结果路径也不能成为仍然运行 child 的理由。
- child 实际编译引用为 `mscorlib.dll`、`System.dll`、`System.Core.dll`，
  parent 的真实输入围栏原先未包含其中全部三项。
- 独立 `Read-ChildRecords` 原先仅保留 problems；缺 announce 或 stage 抛错时，
  真正的 children、compile/run 及 adapter 身份可能随 fixture 清理消失。
- 完整方法体不能仅以 child 声明的任意 offset/length 与非空哈希证明；
  父端须独立定位三个准确签名的唯一完整方法，并核对真实源及生成体。

H4 第一轮静态修改为 parent 65233 B /
`3F9CA50481057F69165B5BE852D883EA72CFD587F5981B4696BE2C1C30A002AE`。
主审确认三 framework 已入围栏，但还查出 approved BOM 漂移分支仅写
`bound=false`、未加拒绝问题；预检仍漏 before 身份及结果路径状态；
adapter 快照仍在 announce 分支赋值，独立读取的 child result 未完整持久化。
静态 JSON 字段回读不证明这些失败路径已正确接线。

随后本人报告 parent 68709 B /
`CA78B092C0E9B154E8726F4AFEAB1113AF4A1B0268A628A5726A9BD02DC0699D`，
并明确 Roslyn 独立方法定位尚未完成。此为待审中间身份，不是接受检查点。
继续要求：全部预检在 fixture 创建前拒绝；所有 cleanup 路径前独立收集预定
child 目录中的真实记录；未验证跨度明确标记，不能因缺少期望列表而以 `0 == 0`
报通过；用真实 C# AST 而非花括号计数验证完整命名方法。
正常 route 仍未批准或启动，下一轮仍须重新核身份并协调全 src 冻结。

本轮审查时另外三输入未变：`tests/test_authored_audio_world_route.ps1` 19342 B /
`46B4BC0CA24A2DEDD802C31C8F31F1E4E6E357260C3932DC6AA9D8DF6BD5B727`；
`tests/extract_authored_audio_route.ps1` 60796 B /
`2536D750C9B0BE082EE389EFA736DF176431A3A268A6CF7FC8355BE4786DDB8C`；
`tests/AuthoredAudioWorldRouteTests.cs` 15697 B /
`53ED8B2D7ADA65A49345F75286783E9BD4ADF36FCE78F72F4F8F05417D5F4041`。
旧候选 DLL 和构建回执未更改，BOM-only 仍默认关闭，不放行正文差异。

### A 与 K2 的具体接续

A 已收到两反射源及原客户端夹具的明确解冻令，原终端有真实工具活动；
正常 runner 和其它 src 未解冻。scope 修正未独立复跑，最新实跑仍为 40/4；
七父的多弹授权、同步副作用和返回合同仍须完成，不接受仅异步 ReflectBullet。

K2 的 OLD2955 已用 JSON 传输及 AST 常量值确认 old72/new1096。
其内存恢复新报告曾把 OLD1770 当成功，导致 OLD1800 同一 old401 再次匹配为 0。
主审重读原日志证明 call `call_01_X5bSD387qbidJrGKJI4P1246` 在 seq1775 的
`tool/result` 为 `isError=true` / `FS_STALE_VERSION`，正文为
`file changed since it was read`；seq1772/1774 的 hook pass 不证明写入成功。
已要求只用真实 tool/result 建结果表并过滤失败后连续恢复，不改空白或换行掩盖。
Demon/Mine 仍未到最终检查点，不写回、不运行；OLD1956 及后续机械转换继续仅在内存等价。

本节主审操作未生成测试文件、未编译或执行任何原生体，清理 `0 -> 0 B`。
所有旧 BLOCKED 根保留原拒绝结论，未重试。C16/F20 的既有失败入口仍不接受，
不因工作者已归档而夹带进新版已修复范围。

## 范围与基线

本页记录 2026-10-13 接管后的已完成审查轮次，不是新执行许可。
执行时 HEAD 为 `9996cf38ea43126a86615b865b744dd070271f87`；
更早的 S2 轮执行于 `1231847e342e6a5b8f6a0eaab6e518cdbf4f1d18`。
两者均为文档基线，工作区产品及测试候选尚未随这些提交合并。
下文前两次 Cannon 轮执行于 `16333b0b69fe307e8254481e13cbd48d0d8027da`；
第三次 Cannon 及两次 A 的 40 检查轮执行于
`92441008a3533b293e8a7edd523b7b04949305d0`。
当前调度和未完成项以 [项目状态](PROJECT_STATUS.md) 及实时 Gitea 为准。

G 随后本人结算并完成证据归档关闭，A/H4/K2 仍未结算。
仅 K2 按用户单次授权在原终端换了 DSH 会话；
A/G/H4 未轮换。没有新增工作者、部署插件、启动游戏或执行 Unity/Wwise 原生方法体。
连续明确余额耗尽的确证仍为 0，产品和测试实现继续由原 DSH 负责。

## K2：S2 独立轮

- Issue：[#8 评论 419、420](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-420)。
- 正常入口：PowerShell 7 下执行 `tests/test_s2_integration.ps1`，未传
  `OutputDirectory`、`SourceRoot` 或 `RegressionOnly`。
- 结果：`exit 0`，`pass=15 fail=0 productVerified=false`；
  S201 的 63/64/65/127/128/129/255/256/257/1024 KiB 输入中，
  `peakWirePending=64660`。这是普通 CLR 与受控替身，不是产品、Steam 或四端验收。
- runner SHA256：
  `537BF117149E38E248386346A57C0292DA79C274DE0DE335A332E9502BE8F8D6`；
  `tests/S2IntegrationTests.cs` SHA256：
  `359DA3D3EA99A23C7802A178E2A19731942E3A39B652483CB29B4462191C1432`。
- 回执：
  `C:\Users\17559\AppData\Local\Temp\etgm-k2-s2-66918d7cc0fc4132bfe67d5bc1b02bea\k2-harness.json`，
  44981 B，SHA256
  `C872D8EF21BA79C1D0ADB81F4296500CD72F5E3BBAB3CF28BC5B76005884C160`。
- 33 项输入、20 项冻结副本无漂移；主审另复核 18 项原始输入。
  csc PID 20960 和 fixture PID 12072 均真实 EXITED、exit 0、双流排空，
  运行后 OS 复核均不存在。编译有 21 项 CS0649/CS0414 警告，不能写成零诊断。
- 即时清理：27 文件/1772304 B，删除 25 个再生产物/1754178 B，
  剩 2 文件/18126 B；随后写入结果，最终为 3 文件/63107 B。
  保留 `inputs.csv`、`clock-provider.json` 和回执，分别用于输入、时钟及结果身份。
  旧 S2 失败目录和两处旧 V04 BLOCKED 目录未动。

该轮之后 K2 又修改了五个 runner 的完整 `csc.rsp` 引用围栏。
上述结果不验证后来修改的 runner，也不证明三 Host 或 B/J 联合候选已经通过。

## G：默认 132 与合法 p1 接收链

- Issue：[#13 评论 425、426](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/13#issuecomment-426)。
- 正常入口：PowerShell 7 下执行
  `tests/test_owned_presentation.ps1 -Label g-main-p132`。
- 结果：`exit 0`，`OWNED checks=116 failures=0 nativeUnityExecution=false`。
  相比前一轮增加默认开关、合法 p1 完整接收、第二槽资源选择、续期和回收控制。
  夹具的 `Instantiate` 返回源资源，只证明普通 CLR 的资源选择与产品调用链，
  不证明真实 Unity 实例、画面或四端行为。

| 本轮输入 | SHA256 |
| --- | --- |
| `src/EtgMultiplayerCompanions.cs` | `6B79D37B0BA06077BD3DA8DB72BCDD48FCE50AEEA159BA30B85F832D78AF6CB4` |
| `src/EtgMultiplayerCompanionsWire.cs` | `C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB` |
| `src/EtgMultiplayerProtocol.cs` | `C3C742C425D414FEA4EAA8FDC2D5D4554D148A542AA25E744F0968699AA13AA6` |
| `tests/OwnedPresentationTests.cs` | `D0C62722CD06F0C1DA143CD96EB5092384782C061953800889762EEE0C79569F` |
| `tests/test_owned_presentation.ps1` | `EBF37DD2458696850E1CB1A250229A4B5BA2990BD9B0527BDBAAEBE450A61E54` |

- 回执：`local/issue13-companion-20261013-153347-738/result.json`，
  32084 B，SHA256
  `5BBDA58D54FF1F18C556E10F598ED18E9630AAA7243F83525A8B34FFDFD57C85`。
- 57 个真实成员跨度；14 项原输入与冻结副本围栏无漂移。
  主审在运行后再次复核 14 项原输入，未发现漂移。
- extractor PID 18148、csc PID 35180、fixture PID 12760
  均真实 EXITED、exit 0、双 EOF，无超时或强杀；OS 复核均不存在。
- 即时清理：
  `C:\Users\17559\AppData\Local\Temp\issue13-companion-690a6db07f8a4593be917550e1a19c5b`
  为 `0 -> 526436 -> 0 B`，实际目录已不存在。
  本轮 local 仅留 32084 B 回执用于结果、输入及子进程身份；
  stdout 的 local `0 -> 0` 测量发生在回执落盘前，不能当最终占用。

该轮没有执行 131/132 准入控制。下节记录后来修正初始源身份、冻结副本和
`SourceDirectory` 一致性后，使用新 runner 的独立兼容轮。
更早的 105/1、未经许可执行、编辑事故及旧 BLOCKED 记录不因通过而改写。

### G：131/132 准入兼容轮

- Issue：[#13 评论 430、431](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/13#issuecomment-431)。
- 正常入口：PowerShell 7 下执行
  `tests/test_owned_presentation.ps1 -Label r13-compat-131-132`。
- 真实 `exit 0`；同伴 `116/0`，独立 R13 合同 `91 PASS / 0 FAIL`。
  132 合法入场、131 被 132 会话拒绝并释放半建状态，两条目标 PASS 各恰好 1；
  冻结夹具中的控制也已核实。协议从真实源绑定为 132。编译有 28 项警告。
- 新 runner SHA256：
  `37E24FFE2D4B7E75E4662D640E5656447019BF7A36BCC65DB3DBA556A3FAE0F6`。
  G 产品、协议和 Owned 夹具与上节身份相同；R13 输入如下。

| R13 输入 | SHA256 |
| --- | --- |
| `tests/R13ContractTests.cs` | `481E7C00A0047FFCC8DFC4B64128256F4F21E620AF01236D04094FA3A47157DF` |
| `tests/R13ContractMain.cs` | `8BAC69EB8B82F5AEE26BD6C6886AC1DE1D436D3B35D46CE685001C0CB58291D1` |
| `src/EtgMultiplayerTransport.cs` | `133F9A6B62A7578C5CE0EC6D06E057898044DCB4B6B90DA183D7140966B2CDED` |
| `src/EtgMultiplayerSteamLobby.cs` | `4696E70443F242A4DF40589A4C280C88387783776D54FBB1346433EA3D422D64` |

- 回执：`local/issue13-companion-20261013-160446-543/result.json`，
  51408 B，SHA256
  `1265283E80D8DE53398A7A1C68BDE30909B71CC07345BC9CCDF6A3C33197AC89`。
  57 个真实成员跨度，18 个原始输入主审运行后复核无漂移，
  R13 四个冻结副本与最初 bytes/SHA 全部相符。
  回执另列的 7 项本轮 scratch 输入已按清理合同退役，不是源漂移。
- extractor PID 556、Owned csc PID 30960、Owned PID 31408、
  R13 csc PID 30164、R13 PID 27708 均 EXITED、exit 0、双 EOF，
  无超时、强杀或查询错误；OS 复核均不存在。
- 即时清理：
  `C:\Users\17559\AppData\Local\Temp\issue13-companion-1f8c830c911c4ab9aab279b99cc6df90`
  为 `0 -> 719021 -> 0 B`，实际根不存在。
  清前 R13 日志 7222 B，SHA256
  `4BEA6A14F655199905100E2D614158ADAE79FFC9CFF28FE9105B1A9EB01A1993`，
  已捕获到回执后删除。local 最终仅留 51408 B 回执用于输入、进程及结果身份；
  stdout 的 local `0 -> 0` 仍是写回执前测量。旧 BLOCKED 和其它候选未动。

该轮执行真实 `SteamLobbySession` 源码合同，但不连接 Steam；
同伴实例仍用普通 CLR 替身。没有验证全部 G/C/F/E 协议家族、真实 Unity/Wwise、
四端或整套产品，不能由此关闭 #13 或完整 Goal。

## A：36 检查与 7 个失败

- Issue：[#17 评论 427、428](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-428)。
- 正常入口：PowerShell 7 下执行
  `tests/test_projectile_reflection_client_authority.ps1`，未用 `ExpectFailure`。
- csc exit 0，fixture exit 1，runner exit 1；
  36 检查中 29 PASS、7 FAIL，`status=FAIL_EXECUTION_OR_VALIDATION`。
  编译缺失已不再阻止执行，但这不是反射产品验收通过。

| 本轮输入 | SHA256 |
| --- | --- |
| `tests/test_projectile_reflection_client_authority.ps1` | `0EB1923F70B704A7CC128BF9B6AC73F9416FA9FB785D01095E1107B75194B22D` |
| `tests/ProjectileReflectionLeaseDiscoveryTests.cs` | `02A1C68CA2A0D71200304827FD964D9E7BC32D7C52A0721C2EAE1DE013770A23` |
| `tests/ProjectileReflectionClientAuthorityTests.cs` | `99D6A49CB3EA8E260818251D7A4D824B585683578CFDD3527A4FB81675023DC6` |

七个失败分别为：动画变化后已接受碰撞丢失；旧租约重放未进入出站；
等待应用时重复请求未进入出站；外来所有者请求未进入出站；
旧代请求未进入出站；路由不覆盖租约的请求在主机判断前被拒；
仅清表便让退休投影恢复为本地权威。
其中五个拒绝控制必须验证真实主机入站边界，不能放松正常客户端出站校验凑绿。

- 回执目录：`local/issue17-client-main-6911ae7415cf485a9c2de7158f18847c/`。
  `result.json` 58111 B，SHA256
  `C26756036AD596A10F7BB72B2FAABD0AA15B12F609B21459CF5CC274A3F0DAF6`；
  `test.log` 2680 B，SHA256
  `EF8899D6385D1D130586E8FB4D70F2CC6B2F02F367D9519F677330EF5993DCE5`。
  同目录 `identity.json` 16959 B、`compile.log` 0 B，总计 4 文件/77750 B；
  分别用于失败明细、输入身份和编译空输出证据，未尝试 local 删除。
- csc PID 31720、fixture PID 16156 均真实 EXITED、双 EOF、日志回读通过；
  OS 复核均不存在。75 项输入围栏运行后再次复核无漂移，完整框架/显式引用为 39+4。
- 即时清理：
  `C:\Users\17559\AppData\Local\Temp\etg-reflection-f01a63e63aaa4c7bb433ae69a1428c63`
  中 4 个生成件共 375489 B 已删至 0，实际根不存在，无活跃后代或消费者。
  `closingErrors=[]`、`finalizedClean=true`；
  stdout 的 `RECEIPT_VERIFIED=True SCRATCH_REMOVED=True` 来自真实写后校验，
  没有把回执自验证字段预填为 true。旧 BLOCKED 未动。

### 随后只读发现

[#17 评论 429](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/17#issuecomment-429)
记录主审通过 Mono.Cecil 读取真实游戏元数据及 IL 的结果。
`EtG_Data/Managed/Assembly-CSharp.dll` SHA256 为
`C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3`。
`PassiveReflectItem.condition` 是 `PassiveReflectItem/Condition` 枚举，
底层为 `System.Int32`，唯一命名值 `WhileDodgeRolling=0`，不是 bool。
`OnPreCollision` 在 `IL_0006` 对该值执行 `brtrue IL_0021`；
为 0 才查询无敌帧，结果为 false 时在 `IL_0020` 返回。
`m_owner` 属于 `PassiveItem` 基类，访问属性为 Family。

因此当时新候选的布尔夹具、`value is bool` 和 `FieldType == typeof(bool)`
不能证明真实门禁；回放恢复接触时旧值还会覆盖 RTT 期间的合法状态变化。
此外，夹具直接调用新增的投影登记 helper，而产品只在分类时调用，
不能证明尚未分类的投影在清表后仍被保护。两项均已退回原 A，
要求真实产品生命周期绑定与类型对齐；本次只读核验无输出目录、无清理动作。

### A：后续 40 检查两轮

原 36 检查/7 失败未覆盖。补充真实枚举、局部门禁适配和入站控制后，
主审正常入口先得到 40 检查/21 失败，修正五处夹具前置和观察时点后，
再得到 40 检查/8 失败。两轮均 compiler exit0、fixture/runner exit1，
没有使用 `ExpectFailure` 将失败包装为成功。

- 40/21：目录 `local/issue17-client-main-7fe033d053934ac6aabffe6c55139f48`；
  `result.json` 59961 B、
  `FC4E7C49EBEA6C722BBD8FEFAFB21030BEFDBC5732E9B2054DA04F440EA339A6`。
  `test.log` 3865 B、
  `216E78E9AE0051401E03B91CCED4FC4ED82470B15D0EF2D999C4CB75F9388E0A`，
  加 `identity.json` 16959 B 和空 `compile.log`，共四文件/80785 B。
  csc PID13940、fixture PID21216 均 registered/quiescent、双 EOF/logVerified，
  无 timeout/queryError，主审 OS 回查均不存在。
  Temp `C:\Users\17559\AppData\Local\Temp\etg-reflection-bf7acab98588404a927f2581e64e6162`
  的四生成件 387016 B 已清至 0，根不存在。详见 #17 评论 455。
- 40/8：目录 `local/issue17-client-main-463c72a674f04a92878f1e30cc50a9dc`；
  `result.json` 58316 B、
  `390DCBCD65C3A79AD635582635096DAA0AA9282154A515D5A8F71E40C4C3F065`。
  `test.log` 3059 B、
  `1F09214334DAA2D47F5EF5A9683D8AF2D408155BCA7DCD3B2A3BACC711E32EC8`，
  加 `identity.json` 16959 B 和空 `compile.log`，共四文件/78334 B。
  csc PID10104、fixture PID35220 均 registered/quiescent、双 EOF/logVerified，
  无 timeout/queryError，主审 OS 回查均不存在。
  Temp `C:\Users\17559\AppData\Local\Temp\etg-reflection-7c45b820380e4737807d3aa6f70ef034`
  的四生成件 386722 B 已清至 0，根不存在。详见 #17 评论 457。
- 两轮 runner 均为
  `0EB1923F70B704A7CC128BF9B6AC73F9416FA9FB785D01095E1107B75194B22D`，
  75 项围栏按 `expected` 字段独立复核无漂移，`closingErrors=[]`、
  `finalizedClean=true`，真实写后 `RECEIPT_VERIFIED=True`。首次复核脚本误用
  不存在的 `sha256` 字段，已纠正重查，未采信那次全量假漂移。
  本轮 local 四文件分别用于失败、输入身份及编译空输出证据，未尝试删除。
- 40/8 的 fixture 为 139469 B、
  `211F95D88B0BCC6E79B000286B8648AA434F1ADDC81CCA282FA9E08130AC1177`。
  修正内容是合法无敌帧前置、销毁前保存对象引用、重入计数采样时点、
  未获 grant 前不得反射的断言，以及首轮完成后的 stale 伤害快照；
  不是放松产品门禁。剩余八项涉及授权前进入父体、迟到门禁、重入/异常和 duplicate。
  主审又查实 `ReflectionEntryGuardAllows` 仍残留 `value is bool` 假设及只读
  animator property 的旧路径，已退回原 A 按真实枚举与既有 helper 修正。
  七个父入口完整合同和原生四端仍未完成。

### A：生产枚举修复后的 40/4

#17 评论 464、465 记录最新正常轮。Native 源为 102998 B/
`68D72DA66D41FEB6A6BF051407C670628C5CFF5A0D88A26E47E683E5B6E055A7`，
真实结果 40 检查/4 失败，compiler0、fixture/runner1。
结果 `local/issue17-client-main-9425f3f56ada4ddcb6522c8e496f90d5/result.json`
57711 B/`5C0C80420C5C4D3CD1655505144DADC7F6ADA7B66430FAC02E511BE3A0CCEC56`；
test.log 2742 B/`318AF101C36CD484436E5ED13C075AB7BD8A2AF7991A354C5DFC1AD493F8E0CF`，
加 identity16959 B 和空 compile.log，共四文件77412 B。
csc31880/fixture20976 均 registered/quiescent、双 EOF/logVerified、无超时或查询错误，
主审 OS 回查消失，75 项输入复核无漂移。
Temp `C:\Users\17559\AppData\Local\Temp\etg-reflection-b9279f4da8af47d59378f9120ad1e954`
四生成件386405 B清至0，根不存在，closingErrors=[]、finalizedClean=true，
真实写后 RECEIPT_VERIFIED=True；旧 BLOCKED 未动。
剩余 late contact、reentrant、异常观察和 duplicate，未接受。
随后 A 只改夹具异常增量断言与诊断，新夹具未复跑；最新身份见交接文档顶部。

## K2：Cannon 三次失败

均由主审使用指定 PowerShell 7 执行 `tests/test_cannonbalrog_smoke.ps1` 正常入口，
不执行 Unity/Wwise 原生方法体。原始失败回执未覆盖。

### 第一次：编译前计数不符

- runner `A48EA0DF26F2FA34CAA154E6C6E9E320CC33FB2D6F48B408F30444E0CFD95474`，
  79331 B。真实整体 `exit 1`，0 个子进程、0 个用例。
- 错误：`Non-provider Stopwatch site count changed: src\EtgMultiplayerMod.cs (0 != 1)`，
  来自 runner 第 503 行；原表 `@(26,0,1)` 不符当前 `26ms/0sec/0 residual`，
  不是产品用例失败。
- 输出根 `C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-91c1e0a254364d7dbbac78d7f48d4638`。
  `k2-harness.json` 14372 B，
  SHA256 `521A2064496EFA75BE11C7271537F7D6F82637D3763F2F76361AA216031BDBF3`。
  `inputs=0` 但已有 11 项冻结 mutation 源，不能将空输入列表当完整围栏验证。
- 22 份本轮源副本 1112388 B，加回执后实际 23 文件/1126760 B。
  独立清理命令在 CreateProcess 即被 `rejected: blocked by policy` 拒绝，
  命令正文及其中删除前检查没有执行，0 删除，记 `BLOCKED`。
  全部残留是失败轮输出，未获最小化；不换方式、交工作者或新脚本重试。
- Gitea #8 评论 438 保存范围、结果及清理拒绝。

### 第二次：基线通过，接线检查失败

- runner `37627B9AF8BA8BD0BA15174DCD1C44BFF11A846F4DC6AB9D2ACB094103374067`，
  79331 B。基线真实 `610 checks/0 failures`，真实 API 元数据编译 `exit 0`。
  随后 `Smoke bounded replaceable state policy absent`，整体仍为 `exit 1`；
  254 个变异未开始。
- 原第 675 行按四参数 `Row(...)` 匹配，但
  `src/EtgMultiplayerTransportPolicy.cs:335` 的真实策略为
  `Row(0xBD, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgCannonbalrogSmoke")`。
  这是测试接线漂移，不是产品策略消失。
- 输出根 `C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-04f6a44b8e2541659d7ae607a9426334`。
  `k2-harness.json` 86095 B，
  SHA256 `080BC684734D33D53BDC13B6F1F740872F95A80CB5E8748111C134D5534BF0FC`。
  27 inputs、26 冻结 mutation 源、47 toolchain，运行末 `drift=[]`、`problems=[]`、`CLEAR`。
- baseline-csc PID 23244、baseline PID 25656、real-engine-api-csc PID 21604
  均 `EXITED/exit0`、双 EOF/drain、无超时，主审 OS 回查均不存在。
  八个游戏 API 程序集仅作为元数据引用，独立前后哈希无漂移。
  编译警告和本地化日志编码失真均保留，不称零 diagnostics。
- runner 失败路径保留 61 文件/2391907 B，写回执后实际 62 文件/2478002 B。
  主审另行只读核绝对 Temp 直子路径、无重解析点/子目录、子进程终态与 CIM 无消费者；
  拟删 53 份已审再生副本/二进制 2232441 B，保留九份结果、身份和失败定位输入 245561 B。
  但删除命令在 CreateProcess 即被 `rejected: blocked by policy` 拒绝，
  正文未执行，0 删除；回查仍为 62 文件/2478002 B，故本根也记 `BLOCKED`。
  不能把自动 `minimal-repro` 文案当人工最小化，不换路重试。
- Gitea #8 评论 440 保存结果、具体下一步及残留；原 K2 仅继续三 Host 接线静态修复。
  旧两处 V04 和上述第一次 Cannon `BLOCKED` 根均未动。

### 第三次：变异未被捕获

- runner 79943 B、
  `F8C4EC1DCFC80A1C9F836D01AB064EB739834FAA983117D6C9AEAB324442724E`。
  基线 `610/0`、API 仅元数据编译 exit0、接线检查通过；实际运行 208 个变异，
  前 207 个被捕获，第 208 个 `capture-generation` 为 `610/0`、exit0，
  触发 `Mutation not caught completely: capture-generation`，整体 exit1。
  其余 46 个未执行，不称完整套件通过。范围及结果见 #8 评论 452、453。
- 输出根
  `C:\Users\17559\AppData\Local\Temp\etgm-k2-cb-6321360cd5f14b02a7744d4637fda08a`；
  `k2-harness.json` 1327861 B、
  `429284CAC4D4FFF0E69224C24DE71CCD74CF34143BE3A1432CFBC12BC402D662`。
  419 个 child 均 EXITED、双 EOF/drain、无 timeout，
  `unprovenChildren=[]`；27 原输入、47 工具及八个 API 引用独立复核无漂移。
- 唯一变异锚点将 `ClearCannonbalrogSmokeCaptures` 中的 generation 更新改为 null，
  字段初始 new object 保留。第一次 Clear 仍能从旧对象换为 null，既有单次换代控制
  不能使该变异失败。冻结源
  `95E1996100761235516AFD12C7933CFB7D02C3661F22F7FF29197759C8827410`，
  变异源 `2C3BDCEAA1A519B3F5225FB73E4CD23D3397599DFEEF163B806377ED77D6579B`；
  主审核对只含该替换及 runner 写入时追加的末尾换行。
  后续须保持换代隔离目标，审清变异语义与重复生命周期控制，不删变异或放宽预期。
- 清理门返回 `ORPHANS`、`cleanupGate=false`、`cleanup=BLOCKED`，0 删除；
  清理前后均 893 文件/46939067 B，加回执后实际 894 文件/48266928 B。
  不重试本根清理，不把残留称为人工最小化。
- 主审发现确定的 PID 复用误判：runner 仅凭 PID 存在就报告旧 child 活着，
  不比较已登记 startTime。PID32312 原为 csc，启动于 `09:33:16.3411336Z`，
  复查已是创建于 `09:34:36.470945Z` 的 `svchost.exe`。
  其余四个所报 PID 后来不存在，不能仅凭消失推定当时身份。
  未来修复须区分精确子进程身份、复用 PID、真实消费者与 UNKNOWN；
  本次回执和 BLOCKED 不改写，未停止任何无关进程。

## K2：三个 runner 误删与恢复

[#8 评论 445](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/8#issuecomment-445)
记录本次事故。主审在 16:58 发现三个 Host runner 缺失，未从旧 HEAD 覆盖；
随后仅通过 DSH 安装版 `readSessionEventsFromFile` 读取 v4 日志，没有导出原始会话、
安装解压器或执行历史命令。

- 当前会话 `ea2597c8-c935-46e3-8454-00366b86093d` 的三个策略接线 Edit
  分别于 `08:52:27.724Z`、`08:52:45.316Z`、`08:52:52Z` 成功。
  `08:54:25.528Z` 实际读回 Cannon/Demon/Mine 为 79943/83186/80422 B。
- `seq2505 / call_d091a1c095e240f5b4bbd3ab / 2026-10-13T08:55:53.911Z`
  定义 `function RD($rel)` 为读文本，随后对三个 runner 调用 `RD`。
  主审仅用 `Get-Command RD -All` 核实内置 `Alias rd -> Remove-Item` 优先于同名函数；
  三次调用实际命中删除别名，不能再声称外部删除或工作者零删除。
  `seq2510` 随后输出 `extracted: cannon paths=0 demon paths=0 mine extra=0`，
  `seq2514` 开始出现 Read not found。
- 新旧会话均可完整只读解码；旧会话
  `df251671-2a8a-4f23-8dcc-f5441dcd2b14` 含 K2 harness、冻结 helper、
  清理函数的机械写入正文及逐次 Edit，原成功结果可按 callId 关联。
  “本机没有 zstd 命令，所以不可恢复”不是成立的结论。
  历史命令含写入和删除，只读分析其转换，不重新执行整段脚本。
- Cannon 已由原 K2 从第二轮主审保留的 `test_cannonbalrog_smoke.ps1`
  恢复。主审独立读取该 79331 B 副本，SHA256
  `37627B9AF8BA8BD0BA15174DCD1C44BFF11A846F4DC6AB9D2ACB094103374067`，
  在内存应用原成功 `call_08db3c72b3dc477c80127a9b` 的 Edit，
  `old_string` 恰好命中一次；所得 79943 B、SHA256
  `F8C4EC1DCFC80A1C9F836D01AB064EB739834FAA983117D6C9AEAB324442724E`
  与当前文件逐字节相等。主审没有写文件，此项只证明恢复身份，不证明运行通过。
- 17:15 附近核对时 Demon/Mine 仍缺失，原 K2 获准沿精确来源恢复原 WIP，
  不以 43607/40962 B 的旧 HEAD 直接覆盖，不新建任务或实例。
  没有 csc/exe/Emit/新 Temp 许可；所有 BLOCKED 文件只读，不移动、删除或换路重试。
  读助手改用唯一函数名或直接 `IO.ReadAllText`，不再使用冲突别名 `RD`。
- 本次与此前另一次 IEX 副作用 UNKNOWN 分开记录，不能用新根因抹除旧不确定性。
  主协调两次 Temp 清理请求均在 CreateProcess 前被策略拒绝、正文未执行，
  与工作者本次三个源文件误删不是同一事件；两个 Cannon 根仍分别保留
  23 文件/1126760 B、62 文件/2478002 B。

随后恢复过程又发生了独立的覆盖事故，详见 #8 评论 451：
`seq2815 / call_2e2e892e235b45f4a6d288f5` 先用 `checkout-index -f` 写入三个旧基底，
再因 `op_Subtraction` 错误退出；Cannon 已核字节也被覆盖。
主审第三轮的准备动作被 `Cannon runner changed since review.` 拦下，
当时未创建输出、未编译或执行测试，不算一次实际运行轮。
原 K2 随后于 17:29 按精确副本和原成功 Edit 恢复 Cannon，主审再核字节后才执行上述第三轮。

本次核对时 Demon/Mine 在磁盘上仍是 43607/40962 B 的旧基底，不是恢复完成。
纯内存恢复器已经逐项纠正绝对/相对路径错配、遗漏 `replace_all`、
JavaScript 替换串解释 PowerShell 文本中的特殊美元符号，以及误用失败 Edit：
`OLD:1770` 的结果 `seq1775` 明确 `data.message.isError=true`，因读后文件变化拒绝写入。
主审不执行历史脚本，只用成功 Edit 独立得出 Demon 42 条/62329 B/
`56B6E56E169FD20CC7627F90A3B01A3013DA7ABA7669B0B7EF3077977853AA24`、
Mine 37 条/59535 B/
`46F0BE95B33F43D6589D95C560597B62D10BC119EB4E5ACEBD84A3D6D9869406`；
原 K2 已复现这两个中间身份，继续补真正缺失的机械转换，尚未写回最终 WIP。
搜索到写入关键字不代表该命令修改过 runner，Temp 对照探针和只读检索不得混入恢复链。

## G：结算、证据归档与关闭

- 本人完成消息 `msg_584dc177d2a5`：
  Run `run_d6efcfa69096`、Task `task_fa541c0a2f39`、Dispatch `ctx_25030082d04e`，
  `outcome=succeeded`，`2026-10-13T08:34:24.719Z` 结算并撤销权限。
- 工作者文档交付身份为 89227 B、
  `1F21DA731702E8C49E241861B4398A5F853F2420393F6B0F240FC99C6CF5120E`。
  主协调仅追加结算回执并整理末尾空行，专项文档同步至
  `18f7cf021943f7e4321a438a8e9aef80b918d3d2`，新文档 SHA256
  `A6EB5B9A1263D9F8961ADAD96B2EAA1F5F0A12B7DCC240925F470D0F0DA72716`。
  该提交只有 `docs/current/issue13-dsh-companion-review-20261013.md`。
- 精确终端 `term_539bc44c-b9d7-4acb-8d8e-fa391fcb8c69`，
  incarnation `8bfab1ac-d809-4e68-88d8-eb209464a8a5`；
  关闭前 `/jobs` 实时 0 个运行中、40 个已完成任务。
- `worker-release` 回执 `69c1638f-b59d-479f-b235-8c9166ad4e46`：
  `retained/user_takeover/processAction=none/archive=null`。
  证据已在 Git/Gitea 归档，不声称 Orca 自动归档或 release 回执已关闭进程。
- 核实文档 `HEAD == origin/main` 后，按用户授权仅关闭上述终端。
  关闭回执 `08b2e3e3-2897-408f-ac32-0b19ff68c0a8`、`ptyKilled=true`；
  随后读取为 `exited/screen-unavailable`，终端清单已不含 G。
  A/H4/K2 的原句柄和 incarnation 均仍在，没有重启、轮换或新派任务。
- 六项产品/测试候选原样保留；需联合核验 G/C/F/E 后才可明确路径同步。
  原 Task 的离线增量结算不关闭整个 #13、原生四端验收或完整 Goal。

## 未完成边界

H4 在生成器 `1E3E037EF4454B674DBF7B7242F48253897F7BCF7EAB6A47846F2E4CDB710595`
上报告七树/CSharp5/ConsoleApplication/三引用的内存诊断为 0，未执行套件。
主审发现父子跨度字段不一致、generatedFragment 只有签名而非完整方法体，
以及异常收集路径未阻止清理，已退回原 H4 静态修正；零诊断不代表这些入口通过。
K2 三次 Cannon 正常入口整体均失败，Demon/Mine WIP 尚在精确恢复中。
A 七个父调用者的完整同步副作用与返回合同仍未完成，当前 40/8 不能代替全部合同。
G 的上述兼容控制已独立通过且原任务已归档关闭，联合候选审查和产品同步仍未完成。
全部 Issue、原生四端验收、候选归档同步和本批预发布均继续按原 Goal 推进，
不把本文记录或文档提交当作产品已合并。
