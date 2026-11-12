# Hero 失败标志位链独立核

2026-11-13，Opus独立窄核，8调用、3源码+3证据，未执行测试或编辑。结论 **confirmed（静态因果）**，不是修后执行通过。

Lifecycle815进入ghost；真实RestoreCoopPlayer939–949调用native恢复、清localDowned并递增sequence，956–958不受heal/ownsSnapshot限制清IsGhost。Hero fixture386–401同名恢复桩漏清该字段，fake death/pit也不清。596–640四robot×falling组合最后经TickReport438–442真实Vitals往返再断言，原文Hero1434/4、compile0/test1已读。恢复后血量6/localDownedfalse，但Vitals261–270仍因IsGhost使down位1；合法新sequence报告被接纳，却不能进入658–664仅down位0的Hero清kind/直接Alive分支。

最小修法仅fixture恢复入口if(heal)前 `player.IsGhost = false;`，同步产品真实字段效果，不改产品、不删断言、不手写Alive。这条专用终结链不需要额外模拟Recovery时钟；首核关于缺Tick可能性的保留，已由本窄核解除，旧首核记录不改写。

Hero产品199–203恢复后清localHeroFinished仅依据主控真实Read片段，不冒亲读第四源码。执行者是主控，核验者只审diff/checks/raw；8调用用完停止。修后实际编译/行为尚未运行，r1保持FAILED。
