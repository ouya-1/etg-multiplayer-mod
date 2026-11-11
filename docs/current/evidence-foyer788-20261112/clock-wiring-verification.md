# 时钟接线断言独立核验

verify-788-clock-wiring（Opus，只读）先因缺具体diff/执行来源返回unverifiable且未源调查；main补原candidate/checker-before/after patch与execution-r1来源后，在同预算内读3源码+原metrics JSON，8调用完成，最终confirmed仅静态接线与默认几何。不是同未变任务绕预算重启。

依据：候选test_lobby_metrics:77–80仍要求旧字面Rect；Clock:42–47真实Rect用HudClockLeftInset/Top/Width/Height与hudCornerShift并用于绘制。HudCorner:15–18,24,35–39默认126/6/120/20、字段零值和非拥挤返回0：shift0严格等于旧Rect，合法非零避让须保。本票未改Clock/HudCorner的Git证据来自main/独立checker，不是verifier执行。

第一轮metrics整体failed保，compile/test0与449/0不代像素。最小建议只改测试完整Rect表达式、四默认常量、非拥挤零偏移并登记HudCorner输入，不改产品或退化Contains('Rect bounds')。后补main空diff说明因该verifier预算未读，历史验收/实时布局未独立核，不扩大结论。

main据此窄改test_lobby_metrics，metrics2新Out待独立执行；没有其它产品或工具输入修改，不重跑已通过full/ping/badge/foyer。最终实际工具补丁仍须独立核验。
