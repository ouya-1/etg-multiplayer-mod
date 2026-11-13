# #941 小怪动画旧实现退役（2026-11-14）

父审查 #928；最初发现 b801cc46，实际候选/检查基线为已接受 f0994aa6。自有工作树正常快进到该点，再恢复仅本票编辑，不触他人主区。

## 退役范围

删除无产品调用或反射/测试抽取消费者的 PresentDeathExplosion、ClearEnemyStatusTint，及只写/清却没有读取的 shardDeathWireTimes、未使用的8秒TTL常量。清掉挨着粒子方法的旧爆炸说明，Profiles/Mod相关注释改为当前实际合同；零号owner、容量上限和实际捕获/重放不改。capture测试仅删unused times桩字段。

现用原生Trigger爆炸stream、颗粒、状态应用、wire FlagExplosion均保留。三个旧deathExplosion反射字段仅为FourPlayerLifecycleScenario兼容；没有现役计数更新，不以它们作当前stream证据。旧Scenario门及历史结果不改成功；不新增TTL、guard或理论保护。

## 独立静态与实际命令

独立最终窄diff核验无阻断，确认两个函数/时间表没有必须保留的调用/反射/runner依赖；六源/测试路径+5/-88，不把删除行数当功能进度。

首次候选执行全部exit0：
- 零号碎片真实capture：8 checks，无warnings。
- 状态sequence/容量：600 checks / 0 failures、9/9 mutations caught；主1warning，mutations共12。
- death-drop wire：80 checks，真实MaxInner1164，无warnings。
- corpse grace：15 checks / 0 failures，4warnings。
- 完整私有编译一次：482源码、63PNG、18依赖；compiler/runner0，103warnings、0error diagnostics。

这是无调用代码退役，不制造修前红控。静态、局部和完整编译分责；相关wire/capture/grace回归不代原生颗粒/爆炸像素或完整死亡链。

## 边界和清理

实机未验，未用WINDOW，不倒填N/T，不部署/发行。保 #369/#370/#371及全部旧失败/缺证。旧Scenario不作现役stream通过证据。

已核自有TEMP绝对路径、祖先重解析点、owner与活跃消费者，清生成源码/桩/EXE和编译scratch/DLL，无BLOCKED；保result.log/result.json的全部输出/失败/清理轻量记录。local、正式插件、游戏资源、存档配置、.codegraph与他人产物未触。自有提交/PR由实际合并轮接纳，不保证无人值守同步。
