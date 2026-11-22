# #1401：敌人远端目标更新暂存分配

基线 `origin/main` `a101ab4f`（compat335/wire255），关联 #4、#6 与性能总表 #377。范围仅 `EtgMultiplayerPlugin.Update` 每帧调用的 `TickRemoteTargets`。

原方法每次活跃主机tick都会分配一个 `HashSet<int>` 保存符合资格的远端玩家，以及一个 `List<int>` 暂存需移除的代理。改为复用插件实例持有的集合；资格判断、代理更新、逐键剪枝、移除入口和每0.2秒敌人目标选择逻辑保持不变。集合最多容纳三名远端玩家，额外常驻容量有界。

## 验证

`tests/test_enemy_target_scratch_allocations.ps1` 从 `origin/main` 与候选源码提取实际 `IsRemoteTargetEligible`、`TickRemoteTargets` 方法，通过PowerShell 7内存编译并在CLR上测量。Unity/刚体方法、敌人目标消费为stub，`enemyStates`为空；读数只验证远端槽位暂存集合的稳态分配，不代表完整产品tick总分配。预热后各执行2048 tick：

| 远端玩家数 | 基线分配 | 候选分配 |
|---:|---:|---:|
| 0 | 196608 B | 0 B |
| 1 | 409600 B | 0 B |
| 3 | 409600 B | 0 B |

stub回归确认玩家换层、位置失效时 `remoteTargetBodies` 槽位键按原规则剪枝；它不验证 `RemoveRemoteTarget` 的 `OverrideTarget` 释放、代理禁用/销毁副作用。候选仍调用未修改的生产移除helper。基线 `gcCalls=0` 是GC次数，不是分配量；旧profiling的15.4微秒/次不作真实帧收益推断。独立静态复核未发现重入或剪枝顺序反例。

未运行完整产品编译（本机无 .NET SDK/Roslyn 7.3）、Unity或游戏；未实机、未用WINDOW，N/T不适用。测试通过PowerShell Add-Type内存编译，没有生成持久输出文件。

当前进度：已勾 2/2（本轮 +2）。PR #1402开放、源码未合入；未部署/发行，不能据CLR分配读数宣称原生GC或帧率改善。
