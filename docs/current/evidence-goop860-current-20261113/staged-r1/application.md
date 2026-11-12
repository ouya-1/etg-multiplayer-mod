# 诊断候选应用

主控在实际两个mode完成后重新核W HEAD5faf68a1/MERGE71e665e2、7stage、无unstaged/untracked且cachedbinarydiff与受检export goop860-staged-r1.diff相符。源/fixture限定核已完成，raw核进行中，应用本身不提前声称交付核验完成。

W正常commit `08bf03e59bea34bb3299311c167072e88fed608f`，保原PR891祖先。C原clean5faf68a1按 `git diff --cached --binary` 程序stdin等价传入 `git apply --3way`，七paths应用成功；cached product/tests内容对W相符，commit f07f73ae。正常no-ff merge W为 `2ffc999a57617727a34b68a2b1e7e0582679da28`，无冲突。

main实际 `git diff 08bf03e5... -- src tests tools` 空，相关七productinputs及三个tests保持受检内容；本轮只有tests/docs变更，没有新产品改动/协议版本/构建定义。actual interleaved48/3FAILED和default110/0有限复用，不冒C重跑。#751已接受full只原来源，不记本轮完整编译PASS。

仅main Git/apply/输入匹配来源；Opus未执行Git/测试，不冒独立checker。没有实机/部署/发行/WINDOW，#8600/3+0仍open/产品未修，父9不关。必要ParserRoot/currentcandidate/结果原文保，不续local/旧拒绝/正式资源或三WIP。
