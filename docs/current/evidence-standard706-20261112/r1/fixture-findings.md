# 首轮夹具缺陷核验

受检a6ad67ad，原执行首轮整体FAILED、事务178/1。verify-standard706-fixture-r1-claims在8调用/4source后保第一条完整因果unverifiable；主控仅另授权2Read窄补消耗/碎裂，最终两条局部静态claim确认。没有运行命令或观察额外scenario日志，不把静态因果冒实测计数。

1. **新零碎裂断言错误（confirmed）**。fixture1329–1345的scenario2为Glass+Shatters+本地Granted，系统初始inactive/plays0；Shrines993–1009消费仅设使用/复用/移小地图，不提前激活；Transactions865–887消费继承后，896–908原spent+Glass+Shatters+Granted会Play，且不受remote音频gate约束。1345无条件plays0矛盾，应保原行为并期望scenario2=1、其它=0。不删产品碎裂，保声/视觉/类别位其它断言。
2. **合法非成功包覆盖缺口（confirmed）**。fixture904与State548–553/Rules588原样传Spent flags；Rules530–531对Reserved/Rejected/Failed要求flags0。原用例只说明非法形状未播反馈，不能代合法非成功。改为Spent保Spent标志、另外三者0，并在调用真实Handle前正面检查IsStateShape，原零反馈/本机echo断言保持。

第二条仅覆盖无pending的合法非成功静音/no-op，不声称pending状态转换已验；ReadState完整体未在该核补读，原主源核提供818边界来源。r2必须新输出实跑，未跑前不说修正通过。产品三个源文件不需修改；原r1失败与成功子检查不改写。
