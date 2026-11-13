# #930 炸药怪禁用子状态快照（2026-11-14）

关联 [#930](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/930)，父审查 [#928](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/928)。合法基线 `b801cc46`，专用隔离工作树；无版本、采样或原生行为改动。

## 缺陷与修法

原生 `DynamiteGuyController.Update` 在唤醒且 spawn 播完后才启用 `SparksDoer`。正常入场的禁用 spark 发 `flags=0`，原 Build照发，而 ReadRecord/Validate拒非零条件导致同包 vfx 一起丢弃。移除两处“flags必须非零”条件，保留未知位、child、seq、长度、保留位等既有边界。两个布尔位同时false是合法状态，不是空记录。

测试实际执行 Build→Validate→ReadRecord，覆盖 vfx + disabled spark同包、四种vfx布尔组合；没有把Applied诊断当画面。runner使用必传绝对且独占输出，直接编译当前源；取消原hash/源码复制。另修旧接线断言末尾分号：当前budget条件后面已有其它类型，原needle过时，不是产品缺接线。

## 实际验证

1. 修前真实源编译后用新合法组合测试失败：`FAIL spawn vfx plus disabled spark accepted together`，exit1；7mutations/15wiring未执行，不报编译失败。
2. 首次修后主回归45项、7/7mutations成立，但第5接线失败：`mod-budget got=0 want=1`，exit1；后10接线未验。原结果保留。
3. 仅更正过时needle后完整runner重跑一次：45项、7/7mutations、15/15wiring，exit0；mutant编译1条CS0168 warning。
4. 完整私有产品编译：467源、63PNG、18依赖，compiler/runner exit0，100warnings、0errors。needle修改未改产品，不重复完整编译。
5. 独立静态核验confirmed：产品两处零状态修正及测试wire读取正确；首次指出needle阻断，后续仅该行修正确认。静态不代命令通过。

## 边界与清理

实机未验，不部署/发行，不补#194粒子散布结论；原#369/#370/#371接受/失败保留。未使用WINDOW。

自有TEMP的test/mutation源码与exe、编译candidate/compile目录已在绝对路径、祖先重解析点、owner、活跃consumer核对后清掉，无清理BLOCKED。仅保留完整三阶段日志、最终runner结果及编译结果；#928 baseline两目录的生成exe/stub也已按明确来源清掉，日志不删，#929证据未动。local/正式插件/游戏资源/存档配置/.codegraph与其它会话产物未触。
