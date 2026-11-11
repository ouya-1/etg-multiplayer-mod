# 陆战队失甲掉盔

关联[#628](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/628)/原PR630。当前进度：已勾 **1/4（本轮 +0）**，待当前候选检查；原S2/R1/R2缺证不补勾。

基线已接受PR805/main2b576c36（compat259/wire255），先从66a85185隔离移植原PR630/cd4dfe5d，再正常merge最新文本优化。原runtime/wire保持，新增E1/32B真实Marine掉盔事件，Compatibility260/插件0.260.0，内包255；不回退Spice、枪魂、拾取闪光、Superhot、Gate/F9/接纳等。

只承接真实OnLostArmor的SpawnDebris/Trigger；原ForceBlank、Trigger、LostArmor回调保留，按实际prefab、XYZ、height和已随机spin发送，观察者取原Marine base/alt资源。不得用Vitals=0猜事件，不重复清弹/伤害、造远端玩家或固定寿命。主机按实际Peer水位并统一relay序号，ownEcho只前进水位。

原模型全部断言保留，wire206→255及版本负例254；runner显式RunModel/BepInExCore，沿原Prepare投影删除transpiler后编译真实wire/capture/relay/replay与原fake夹具。模型不证明原生IL/Harmony安装，Baseline和NoPrefabCapture仍STATIC/PREPARE，真实Vitals reset只是静态接线、模型重置仅fixture赋值。不扩大成全角色/原生/性能验收。

原206仅AST/Prepare15项，不是编译或25个Check站点执行。本轮完整编译、模型/五行为负控、opcode和版本/角标待独立执行；候选用Git commit，输出fresh直接TEMP子目录，runner先归属/reparse/全列表及消费者预检，再删临时源/EXE，保日志/result。未实机/WINDOW/部署/发行，旧失败和清理拒绝保持；合入按用户源码口径关对应功能票，不关父表。
