# #810 r2 独立限定核

verify-810-diag-r2，请求Opus，12/12调查calls、三主控script，只读无执行。confirmed：direct-r1/r2仅诊断新Out与移除旧LASTEXITCODE，在原JSONpassed/cleanupcompleted验证后suiteExit0；当前scratch亲读同r2。原checkertranscript52/54亲读：一次120000ms、d506/27stage、expectedcompare0、outer0、前后HEAD/cached/unstaged/source一致，产品仍85行删除、tests/tools无delta。

亲读原75的完整具名FAIL与三个208行raw：current207/0 test0、fixed625207/48 test1、no-log207/45 test1，FAIL逐名匹配expected；三compile0来源是checkerJSON解析结果，未亲读compile raw。原r1checker27/64本次亲读：原两path23+/85-、前后expectedpatch一致/源输入未变得到补缺confirmed。原r1核的未读结论仍保，不将旧outer1改0。

unverifiable/未覆盖：完整runner/assertion/slicing总体正确性、JSON全文/解析命令73与compile warnings、历史scratch内容运行时是否与当前script完全相同（当前亲读+指定执行路径可核）、新foyer/full执行、Unity/LAN/最新8f组合full。已有product核覆盖实际删除/旧fixture机制，原foyer/full执行来自r1，不冒r2重跑。本结论只是本票限定离线及原receipt补缺，不全产品正确性。后置归档转换/清理不覆盖。
