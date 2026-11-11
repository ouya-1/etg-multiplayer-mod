# 陆战队失甲掉盔

关联[#628](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/628)/原PR630。当前进度：已勾 **1/4（本轮 +0）**，当前候选限定检查完成、待正常合入；原S2/R1/R2缺证不补勾。

基线已接受PR805/main2b576c36（compat259/wire255），先从66a85185隔离移植原PR630/cd4dfe5d，再正常merge最新文本优化。原runtime/wire保持，新增E1/32B真实Marine掉盔事件，Compatibility260/插件0.260.0，内包255；不回退Spice、枪魂、拾取闪光、Superhot、Gate/F9/接纳等。

只承接真实OnLostArmor的SpawnDebris/Trigger；原ForceBlank、Trigger、LostArmor回调保留，按实际prefab、XYZ、height和已随机spin发送，观察者取原Marine base/alt资源。不得用Vitals=0猜事件，不重复清弹/伤害、造远端玩家或固定寿命。主机按实际Peer水位并统一relay序号，ownEcho只前进水位。

原模型全部断言保留，wire206→255及版本负例254；runner显式RunModel/BepInExCore，沿原Prepare投影删除transpiler后编译真实wire/capture/relay/replay与原fake夹具。模型不证明原生IL/Harmony安装，Baseline和NoPrefabCapture仍STATIC/PREPARE，真实Vitals reset只是静态接线、模型重置仅fixture赋值。不扩大成全角色/原生/性能验收。

原206仅AST/Prepare15项，不是编译或25个Check站点执行。r1实际fb320838/tool2b576：完整455源/63资源/18引用、0诊断102警告编译0；模型正47/0及NoCapture46/2、NoRelay46/2、NoReplay46/4、WrongCostume47/1、RandomSpin47/1（各compile0、正model0/负model1）。opcode196可达/0不可达、195正式policy/reasons0，版本10及角标42/0。原断言及原始结果已限定独立核，outer1/600000和PS7.6.9仅执行者来源。

六RunModel wrapper均cleanup BLOCKED/exit2：.Parent返回普通DirectoryInfo却无provider的PSIsContainer，误拒TEMP祖先；Candidate失败名另序列化为[null]而15条AST全true。整轮FAILED/modelAccepted=false，不将真实模型结果冒为整轮通过。仅修量具两行后冻结fc40d1cc：r2正例compile0/model0、47/0、AST15/0、failures[]、cleanup Cleaned；主控$error碰只读自动变量使外层BLOCKED/五负控未启动，独立核后r3仅补五项。r3各compile0/model1/wrapper1、46/2、46/2、46/4、47/1、47/1及预期具名失败成立；临时cs/exe已自清，未重跑正例/full/opcode/版本/角标。候选产品与原夹具输入未变，首轮四成功检查限定复用，不冒重跑。

r1六个被拒cs/exe保持原样、不得换方式续删；r2主控阻断与缺汇总保留。物理归属/reparse/零消费者与临时文件实际不存在仅执行者来源，完整编译私有输入已自清。编译无输出时compile.log可能不存在，compile0据真实命令/退出和模型输出，不补造日志。候选用Git commit，未实机/WINDOW/部署/发行，旧失败与清理拒绝保持；按用户源码口径合入关对应功能票，保1/4(+0)、S2含transpiler/原基线/父回归仍缺证，不关父表。
