# 当前 Ark 执行证据核验

候选`566d9e68e4798eb65fb6e61ca7d779da4107d2d2`，基线PR823 `c414193c7f3b4ac0e4168b1dd43277a020aff100`。独立执行者`execute-ark655-current-r1`；`verify-ark655-current-evidence`有界静态结果 **confirmed**，只限当前执行记录与接受契约，不代表整体产品/实机正确。

- 当前完整构建原result 6–14、69–87、98–103：455源/63资源/18引用，source/toolHead为候选；ran/waited/EXITED/exit0/drained、0 diagnostic/100 warning及retained DLL。raw.json:7仅构建摘要，未独立重数编译器流，数值/终态是builder报告。
- raw.json:17亲读22/0完整正例；22/27/32/37/42/47/52为七个指定FAIL；67为IL12/0完整输出。七负控在首FAIL停止，未运行其余用例，不是七个产品PASS。
- `tests/test_ark_settlement.ps1:18–23`真实两方法regex投影；25–29正向编译/执行非零即拒；35–40、48–57、63–72要求七负compile0/test1/指定FAIL后才写最终PASS。固定`check_ark655_current.ps1:13–15,28–45`关联本轮DLL和两个snapshot套件，要求三个child0、22/0+七负、12/0；原checks:38/162/234三个child0，250 accepted=true，与归档人工所读字段一致。
- `tests/test_ark_notice_il.ps1:16–31`编译/执行退出与CandidateDll传递；`ArkNoticeNativeIlTests.cs:19–20,44–77`读args[1]并核局部IL字符串/调用/常量存在或数量，不证明完整CFG/可达性、参数关联或UI寿命。
- raw:70明确主控原样复制，无重跑。主控另亲读wrapper原文：八次编译各一条mySlot CS0649，missing-settlement额外一条CS0642；IL compile.log为空。不是全量产品零警告。

verifier 8次Read、8文件其中4源，另向checker请求已有外层来源及最终Send共10calls；没有运行命令、Git、编译、测试或清理。outer0及前后HEAD/status空最初仅主控转述，随后checker直接交接已有命令及stdout：两次Git stdout只有候选，固定script正常返回并打印三个child exit0/accepted=True。此补充不重跑，不是verifier执行或独立读取工具转录；工具成功未另印外层数字字段。五Git输入副本由主控制备，未在本次逐份比对；real Harmony stand-in实现未在证据核预算内重审，源码核另记。构建scratch DELETED仅runnerreported，当前生成物仍待接受后清理。

无本范围阻塞。原失败/缺证不改；无Unity、真实UI五秒、玩家输入、存档/Past、实际运输、Steam、部署或WINDOW。更强主张保持unverifiable，本次无需重跑。
