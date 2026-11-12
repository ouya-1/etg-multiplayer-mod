# 冰桶引信火花

关联[#608](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/608)/原PR624。当前进度：已勾 **1/4（本轮 +0）**。当前基线已接受PR807/mainfeadca71；原205/5d4的Fusing窄改先语义移植到PR805，再正常merge最新掉盔260，最终Compatibility261/插件0.261.0、wire255。实际0x7D/40B与正式传输策略不改。

只携真实timerVFX.activeSelf为flags bit4，合法0/1/2/4/5/6、拒Rolling|Broken，rolling含Fusing仍50ms。对已有Spark SetActive在原broken早返前，late alive不退已broken，保当前offscreen破裂动画与#642踢物声音；不运行远端timer/Kick/Break/Goop/伤害，不造对象资源或新寿命。与原版Mine_AG&D_Room_035/icecubebomb真资源来源见票面，未原生复现。

原22个Fuse Check站点、Wire/Runtime/Queue及当前BreakAnimation保留。模型真源AST包含全部Kickable/wire、当前环境三queue方法/字段类、Minor分支跳过原lookup赋值后其余语句、ledger/TorchWire及实际常量；Unity/sprite/物理/玩家/房间/网络与未相关回调仍边界。fixture generic-first先提供当前已接受的真实terminal snapshot再走原Minor回放；State按Broken位选sprite，清网络快照不清原broken以直达现役guard。原判据与产品/投影均已限定静态核。

runner显式RunModel/SourceDirectory/ParserDirectory/BepInExCore，模型引用实际Harmony而不执行patch。记录编译和CLR命令、原日志及首次失败名，不把first-failure负例虚报全部case通过；TEMP直属新目录，DirectoryInfo祖先+reparse/SID/全directleaf/消费者检查后只删生成cs/exe/Harmony副本，保light/result，空失败集为[]。

旧205仅AST12/0/Prepare不是编译，原22站点当时未执行。r1当前8667/toolfead：完整455源/63资源/18引用、0诊断102警告compile0，opcode/版本10/角标42退出0。真实模型Candidate compile0/model1首个FAIL invalid state field 7：旧fixture对byte7写255与当前wire255相等、不是异版包；已独立窄核，仅改该输入为revision-1，不改产品/原断言。五行为负控均compile0/model1命中各原首FAIL、cleaned，原raw另独立核。首轮整轮FAILED与前置Root element missing BLOCKED保留，不把后续Wire尾/Runtime/BreakAnimation/Queue未执行段算通过。

当前r2实际93100a1a只跑修后正例到新TEMP根：compile0/model0、PASS kickable checks=146、AST12/[]与原22Fuse站点，完整Fuse/Wire/Runtime/BreakAnimation/Queue模型完成；原生/实际timer未执行。完整编译/opcode/版本/角标按实际不变源/工具输入限定复用，五原负控在未改Fuse段首FAIL保持旧候选来源，不冒修后重跑。模型编译raw含9条CS0649/CS0169警告，执行者后置误断言compile.log必须空而该盘点命令exit1，保留该错误；不把模型通过改为编译失败，也不冒盘点整轮通过。临时cs/exe/Harmony副本自清、raw/result保留，物理归属/祖先与消费者仅执行者报告来源。

Baseline仍static，旧父hash入口BLOCKED/not run不伪称通过。S2含原基线/父回归仍缺完整证据，R1/R2正常Kick/火花像素/时限与生命周期未验。未实机/WINDOW/部署/发行，N/T不适用，旧失败与拒绝保持；合入按用户源码口径关对应功能票，保1/4(+0)，不关父表。
