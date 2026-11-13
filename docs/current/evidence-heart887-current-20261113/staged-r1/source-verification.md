# 限定源码核验

refs #887。独立 wf-verifier（调用指定Opus）`verify-heart887-current-source`；12调查调用、6源文件，无shell/Git/测试/写入，正常收束。候选 `agent-ac4906297c4565f2c`，交接HEAD1f46c2fd / MERGEaac7ecf5，main actual diff:1375–1674。

**confirmed（静态）**：候选HeartStorage.cs:187–201、245–275首次有效请求及HeartTxnSeen仍命中的重发回原slot+txn；duplicate return在Apply/版本更新前。:293–320 exact pending txn且slot相等先Remove，再本槽revision拒旧/equal；txn0/别slot/别txn不清，单槽不降低global。Wire.cs:63–69、101–120、149–184 full20且四槽互异；HeartStorage.cs:300–317 full不进ACK区、四槽水位对齐；:320 full无条件旧revision接纳、原迟到回退保。Mod.cs:103为0.267.0，Protocol.cs:669–670为wire255/compat267。

**confirmed（适配限定）**：HeartStorageTransactionTests.cs:125–149仅旧缺txn与14/18B适配，不替写业务；:290–315 full/equalACK/迟到回退、:318–370正常与拒绝调用实际方法。runner:88–121 current整类复制，original actual Git导出，仅original define；:145–176七指定负控合同。Mod.cs:7121–7123下行及:7517–7520形状接线存在，真实上行/wholeSession未全核。

**refuted（无条件字面）**：所有duplicate once-only。HeartStorage.cs:70、326–340每槽8项环覆盖旧txn后不再Seen；此既有限制未改变，原第一验收不勾。

**unverifiable**：本候选独立执行输入绑定、native/端到端包授权与整体正确。执行记录作者main非editor非wf-checker；新full/badge只如实转述原文，不当本人执行。原局部receipt属于2290/agent-a58…，74/0、70/7、localouter1/cleanupBLOCKED保，当前rerunfalse；main逐名inputMatch非独立binding。此核不是产品/测试整体PASS，无需据此重跑旧blocked入口或改清理守卫。
