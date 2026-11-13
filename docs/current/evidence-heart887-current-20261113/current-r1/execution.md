# 应用后存心组合执行

refs #887。main非编辑者执行；候选 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`，commit `8f7870e8bb7291f092910f32613e6e7c12f6f676`，原PR895正常祖先已保。执行前clean；main实际Git比较src/tests/tools与已受检W候选4ae846a5无差异，仅主控来源，不冒verifier执行绑定。

固定指定PowerShell7/-NoProfile/-NonInteractive，只新跑full与badge各一次，准确executable/arguments/cwd/started/timeout/exit见result.json，字面原文见raw.json。

- full外层180000ms、csc预算150s：outer/compiler0，ran/waited/EXITED/drained；464源/63资源/18引用、0diag、100warning（builder摘要，非逐条审计）。只读游戏引用，无游戏方法执行。私有当前DLL保，scratch自清。
- badge外层120000ms：outer/compile/test0，stdout42/0，wiring5、0.267.0；生成源码/EXE自清completed。没有额外terminal/drained逐字段回执，不夸大该项独立证据。

原2290局部74/0、Git原版70/7只相同局部输入历史证据，没有新跑；旧localouter1/cleanupBLOCKED及8项环覆盖限制保，独立binding缺证。wf-checker哈希定义冲突依main读定义来源仍BLOCKED，实际命令不是其执行。未实机、WINDOW、部署、发行或wholeSession/真实native验收。
