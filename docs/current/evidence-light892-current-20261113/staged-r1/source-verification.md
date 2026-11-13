# 限定源码核验

refs #892。独立wf-verifier（调用指定Opus）`verify-light892-current-source`；11调查调用，5候选源文件+actualdiff（6范围文件），纯只读，无shell/Git/编译/测试/写入，正常收束。候选agent-a8903de92670018cf，交接HEAD85b885c7/MERGE1fabe7e0，身份只主控来源。

**confirmed（静态产品/适配）**：Visual.cs:46–69三独立float[8]在取得owner初次分配；后续current读写与旧applied比较，changed清理/抑制返回在applied覆盖前；:84–119 Clear逐字段原归属恢复、Forget释放三引用。actualdiff:952–1014仅改缓冲与Read签名，原guards/terminal/suppression保。RoomLighting.cs:19–32保host0.1s/clone、:69–89保nativeowner；Wire.cs:67–89保lease/clone，非整Mod审核。

fixture:67–104原controls未删，:107–163实际字段/引用/Tick，:165–275同owner/saved/clear/expiry/terminal/localgeneration/外部8字段2flag/4owner，未另写业务算法。runner:99–123三个mode完整源清单；:134–171从实际Git指定commit取normal全部产品源+同fixture，仅32完成、exit42、MISSING_REUSE合同负控，不冒负端全980。

**计数补充 confirmed（已读源码，无新调查调用）**：RoomLightingVisualTests.cs:49–50同一static checks累加，:61–65 Fresh不reset，:102–104原controls后直接ReuseTargets、:276打印同一累计值；980含原32、非32+980。执行数字来自main日志，raw独立核仅stdout无法认定累计关系的限制仍保。

**unverifiable / 未核**：第三独立执行输入绑定、完整IntegrationTests源码（仅核完整列表）、Mod/Protocol版本源码（保持由main Git来源），native/wholeSession/GC-FPS/弱网/像素收益。实际执行来源main非editor非wf-checker，核只转述记录与raw；旧2290/hashwrapper/mutation未冒本轮PASS。原2/3(+0)保持，静态confirmed不代命令或整体产品通过。
