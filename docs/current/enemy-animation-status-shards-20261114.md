# #934/#935 碎片零号与状态批容量（2026-11-14）

父审查#928，合法审查/修复基线 `b801cc46`，独立 `fix/enemy-status-shards-20261114`。两个产品路径不交叉；只合一次完整私有编译，命令与静态核验分责。

## #934 零号碎片归属

Allocator明确0..65535合法。NoteDeathShardOwner拒0、ShardWireIdFor用0作缺失、postfix拒0，让首次合法敌人碎片没进0x1B捕获。只改内部query为int/-1，允许0记账，postfix拒负值，record/trace在确认合法范围后转ushort。原wire/slot/force/原生生成不变。

新增回归编译真实四方法（owner/query/prefix/postfix）；Unity、slot/force、actorId lookup与最终CaptureShardRecord是明确观测桩，不代完整发包/接收/原生碎片。覆盖死亡owner零号、活体零号、未知/空、最大ID。

实际执行：前两次测试编译缺System.Core / System引用分别CS0246/CS0012，BLOCKED保，不作红控。修正引用后真实修前FAIL `death owner stores valid wire zero checks=1`；修后8checks/exit0，无warnings。独立窄静态核确认值域/cast与真实prefix/postfix边界，无阻断。

## #935 状态批容量

TickEnemyStatus按预算装144，真实MsgEnemyStatus形状入口最多60。61合法变化样本的496B包预算合法但入口拒绝；Envelope不重新切记录。发送改min(60,原预算)，不放宽rx或新增心跳。

现sequence桩补既存stun跟随shape，表为空不冒充渲染；测试实际Tick/Send，runner抽Mod当前唯一MsgEnemyStatus return和四个WireProtocol声明。检查1/60/61/144/300各包形状、记录唯一与总数，不声称覆盖整个信封/magic gate。

实际执行：旧测试预算桩1200生成149/149失败保；改读真实MaxInner1164后修前595checks/4fail（61、144、300的144/144），exit1。修后600checks/0fail，9/9mutants被捕获，exit0；局部1条CS0649，mutant总12warnings。独立静态核确认实际分片与shape提取，无阻断。

## 组合编译、边界和清理

两票组合完整私有编译一次：467源、63PNG、18依赖，compiler/runner0，100warnings/0errors，不保DLL不部署。局部红/绿分别记账，静态不代实跑。

仅源码/离线，不实机/像素/Steam/四端，不撤#369/#370/#371历史；#940垂直力仍缺兼容实现，不混进此次零号修。未用WINDOW。

所有自有TEMP源码/exe/编译scratch已核绝对路径、祖先重解析、owner与活跃consumer后清掉，无清理BLOCKED；保全部修前BLOCKED/FAIL及修后result.log、共享编译result.json。local/正式游戏/.codegraph和其它会话产物未动。
