# 踢击音频当前静态核验

当前候选d77b32cd84816730cf524c1af90d2be1e63d2197，基线已接受PR870/main943e55b2；来源：独立wf-verifier/Opus `verify-audio859-current-source`，9调查调用、6源+1diff，无命令执行/编辑/委派。

限定static confirmed；未读当前执行回执，execution unverifiable，不以静态代运行或原生音频。

- Audio35–42、147–182：一个pending及目标列表，仅未退休目标尝试；Sent/BufferConsumed移对应目标、计batch.count，旧批未完不能进下批。165–169离座/超时/移除目标也退休，不能写所有退休只能SDK接受。
- 70–95：容量queue+pending，满优先丢pending旧首项，否则FIFO。63–64、104–123捕获前/Tick退休epoch/session/floor旧scope、断会话清。
- 125–145：新批仍BroadcastWorldPacket交接、Buffered单计；partialpending时屏障return不对全体重播。172–180 Sent/Attempts事件×接受/尝试目标，Buffered不是SDK。
- 当前World527–540、559–588真实封装/GunSoul/逐peer入口，Mod8342–8376真实BroadcastPacket；所给patch未改World/Mod/AuthoredAudio/协议。核未另审完整263/255常量或准入，不冒该核证明。
- 控制区runner相对原199行：MandatoryOutputDirectory7、fixture/origin路径12–13、freshdirectTEMP87–91、current-only129、ResultsCount1/BaselineExecutedfalse189–190、准确输出201。45–76完整Audio/四World/Mod/协议/Wire提取、140–142flags、115child30000、158–198cleanup保。original分支148–151不可达；SyntaxOnly79–84若选仍提原源，本核只确认未选switch的正常路径，实际运行参数另由原文核确认。
- BackpressureTests73–95 SDK接受/收端桩，144–252四case成功路径26Check（含固定三peer循环）、259–266四case/失败退出保。GunSoul239–242人工phase/flush，非真实ready协程。OriginTests18–115 Unity/Wwise、119–169新发送依赖仍桩，来源断言未删。

原CS1061/旧负控非本轮重跑。源/候选freeze/Git为main来源，未亲执行；未原生Wwise、完整传输准入、Steam拥塞频率/可听声音/GC-FPS/WINDOW或整体正确。当前执行在途，另外原文核需要真实full/model/origin回执。
