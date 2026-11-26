# 联机项目审查验证

2026-11-26，第十七轮，基线`175326b6`，黑洞产品`94eb4137`、夹具`8644e22e`，PR1695已合`66b411fb`；compat374/plugin0.374.0、wire255。独立夹具和合并并行main后的组合构建均通过，本轮离线交付完成；整体Goal未完成。PowerShell7/NoProfile，无游戏/Unity/Wwise/Steam执行、部署或发行；未用WINDOW，N/T不适用。

主线产品、Aristotle隔离工作树夹具、Galileo独立静核、Gibbs独立命令执行。前十六轮原结果在[175326b6验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/175326b6d40d255ad5cea6e037b2db7a182a98ab/docs/current/evidence-project-review-20261125/verification.md)，保旧失败/r5接受及PR1688后处理237/0，不改写。

## 已取得的阶段证据

| 项目 | 结果 | 限制 |
|---|---|---|
| 基础物理候选全量编译 | 637源/63PNG/18引用，0错48警，compiler0，scratch清 | 早于行星计数扩展 |
| 行星计数扩展全量编译 | 同上0错48警，scratch清 | 后有报告有效期/原生分支位置小改，需定稿后重编 |
| 当前产品bd2ddaae完整构建 | 637源/63PNG/18引用，0错48警、compiler0、scratch/DLL清 | 包含原生比较处分派/当前binding租期/完整注册表清理与按新序号更新参数；仍不代玩法夹具 |
| opcode/策略 | 240/240可达，policy237行、237audited、reasons0，SelfTest执行 | 同opcode扩字段的实际内容需行为夹具验证 |
| Hello compat374 | 30/0，compile0/test0，cleanup completed | 实际sender/host admission投影，不代完整握手或Steam |
| 扩协议与表现阶段夹具 | 作者316/0 | 仍是旧表现/新wire参数检查，未运行本轮主机物理与行星闭环场景，不算玩法完成 |
| 当前产品94eb4137最终构建 | 637源0错48警，compiler0、scratch/DLL清 | 包含Nova原生目标条件修正 |
| 主机Nova即时/排队伤害 | Gibbs独立33/0，其中新增3个场景组，其余30组回归保留 | 实际HandleEnemyHit/DrainDeferredHostHits与ACK；HealthHaver、传输是模型，不代原生Health伤害效果 |
| 作者完整黑洞行为 | 最终439/0，九种负控均已取得有效预期失败 | 原生Core/引力/吞弹/碎片/行星比较/爆发回调在CLR执行 |
| 独立完整黑洞行为 | 439/0；九负控全部有效，见下表 | 新提取实际资源，真实四个产品源及原生方法CLR体；Unity/health/传输明确替身 |
| 合并并行main后组合构建 | 0978c2aa：637源0错48警、compiler0，scratch/DLL清 | 保留PR1690/1692/1694全部源与验收记录；未重复其已完成行为测试 |

作者行为正控从396/433/438推进到439；数字变化来自场景和负控异常处理，不是产品完成率。独立最终所有变体compile0，正控test0、负控test1且指定失败标签命中、无ERROR；scratch全部清。

| 独立负控 | 检查/失败 |
|---|---:|
| PrefabStrength | 439/5 |
| NoEnd | 439/11 |
| FrozenCenter | 439/2 |
| ForgetOnPoseFloor | 439/6 |
| NoHostCore | 436/13 |
| ClientReplicaMutation | 439/2 |
| WrongPhysicsCenter | 401/16 |
| WrongNovaDamageFlag | 439/1 |
| NoScopeMapClear | 439/1 |

## 已确认而纠正的候选问题

- 初始把Core后置phase/timer当执行位；原初始化帧未遍历，最后执行帧可扣到非正。改为LateUpdate入口捕获原分支条件，源末段仍是原生代码；未宣称网络严格同tick。
- 原AdjustRigidbodyVelocity吞第三枚BecomeOrbit会爆发，即使OuterLimits标志为false。裸远端执行体直接调用会独立爆发、自毁后再建。已扩为真实累计计数上报源端，由源实例按原资源/原生回调统一爆发和销毁；不缩掉跨玩家弹体交互，不重置计数伪装通过。
- 累计数心跳必须处于当前binding/floor/lease；当前候选在这些条件后发送，失联后不无限重发。
- 行星报告/源触发位移到原生`m_planetsEaten > 2`比较处，避免整个方法postfix改变爆发相对速度修改的先后。安装程序集只读IL确认00c5字段读取/00ca常量2/00cb分支精确匹配；原00ad自增不变。自身中心getter匹配1/2/1处，爆发ApplyDamage为8参数。
- Galileo发现复用爆炸flag4会在主机要求HasBeenEngaged，原OuterLimitsProcessEnemy无此条件。已新增命中子类型0x38，入站32B、即时与排队两条路径都按IsNormalEnemy/health/!IsGone，交原生health处理死亡；保留projectile来源。独立主机33组已过。
- 行星上报边界正数改用Int32解释，匹配原生int计数，不接受超过Int32.MaxValue的uint。
- LifeOrb回调疑虑是审查算术误报：0x38 & 0x10 = 0x10，现役ACK前缀已跳过Nova，Knife/Sword位均0；没有为误报改产品。
- Galileo最终复核94eb4137撤回ACK误报，无其他确认阻塞。反射弹只有同步的一次性重放窗口，仍由主机模拟；未给客机remoteProjectileIds绕过规则。

## 执行失误与边界

- 第一次API翻页发现该NAS在页码越界后重复返回同页，主线自己的Python读取进程已核PID/父PID后停止。改为按实际条数与新增ID结束，26open/1012comments、3milestones、0PR、8commits已存；没有改API工具或凭据。
- 首Hello入口误传src而非仓库根，生成路径src/src，编译未启动；纠正参数后30/0。首结果保留为blocked，不记产品失败。
- 扩展夹具首237/2为旧wire预期失败，随后缺测试桩常量EnemyHitNativePlayerExplosion编译失败；更新实际68B/标志口径与现役常量4后，表现阶段316/0。这不是玩法负控命中。
- 首NoHostCore342/7、WrongPhysicsCenter342/5已触发行为失败，但测试读取空DamageSlots导致异常，不能算有效负控；补空集合断言后NoHostCore435/13有效。WrongPhysicsCenter第二轮392/12又在缺行星报告时索引空发送列表；按已失败断言退出该依赖场景后401/16有效。两个异常均是夹具缺陷，旧结果保留。
- 初次全包扫描脚本引用遇Unity默认资源文件缺失而停止，未产结果；第二次明确计4个未解析脚本引用，匹配9种真实Planet Prefab，不能据此声称全游戏组件扫描完备。

## 输出位置

均在`C:/Users/admin/AppData/Local/Temp/`，只留结果/日志与必要只读资源JSON，不提交游戏资产、反编译文本或生成二进制。

- `etgm-review17-20261126`：开场API与`issue47.json`、`orbit-components.json`（9匹配/4未解析）。
- `etgm-r17-independent-fullbuild-32d3d356587d4829b7c1204d3cf33742/result.json`：基础物理637源构建。
- `etgm-r17-current-fullbuild-73930741201444e7b1cd1e22bdd0ed63/result.json`：行星扩展637源构建。
- `etgm-r17-final-fullbuild-0e9506edb02442159b6e29cf9d1843ad/result.json`：bd2ddaae最终当前产品637源0错48警，cleanup DELETED。
- `etgm-r17-final-fullbuild-d040d4086f6d4c53a8e26d3ed8756e46/result.json`：94eb4137最终637源0错48警，cleanup DELETED。
- `etgm-r17-integrated-fullbuild-768ca5038fa842d8afdc9ea71c07dbf0/result.json`：0978c2aa组合637源0错48警，cleanup DELETED。
- `etgm-r17-blackhole-nova-hit-69ef265490e74b248f3957c4287fc99e/result.json`：主机Nova扩展33/0、生成物全清。旧runner报告issue1142，命令实际带-BlackHoleNova及新增三组；后续仅将该选项的报告归属标47，未改执行代码、未据元数据重跑。
- `etgm-r17-opcode-candidate-fc5419af45874db19a06940d4e227659`及`etgm-r17-current-opcode-304482347d4b470f840646ecb5a5c117`：阶段/扩展路由stdout/stderr。
- `etgm-r17-hello374-bdbc766d6f954ecf8f216988f5241046/result.json`：首参数失败；`etgm-r17-hello374-ac0bfac832784b0ea2963eeb79d218a5/result.json`：正确仓库根30/0。
- 作者阶段仍用旧runner前缀：`etgm-r16-black-hole-d2721e8b751f433b87cab14e5826d690`（237/2），`etgm-r16-black-hole-5dc43418b23545c194d621bc14b03aa0`（缺桩常量编译失败），`etgm-r16-black-hole-d93b8b5ee741453d946b33a426f1b064`（316/0）；scratch均清、结果保留，不改旧失败。
- 作者最终正控`etgm-r17-black-hole-4ce2ff31c0b942c9a17d785501920263`（439/0）；NoHostCore有效`etgm-r17-black-hole-f6514977bba14cc399e6f64ad40eccaf`（435/13），WrongPhysicsCenter有效`etgm-r17-black-hole-6a803cf24f17488f85e6f3e2656cbbe6`（401/16）。无效负控根分别`etgm-r17-black-hole-b3488c23fc8b42b1b9d9443e659115f9`、`etgm-r17-black-hole-e39c1d506a1b46e69d57836d6d633dc8`、`etgm-r17-black-hole-c20dad7687ab46669c962d7e4093282e`。
- 作者其余有效负控同`etgm-r17-black-hole-`前缀：PrefabStrength`bef8b57c17ba4828b6dcb449893e929d`433/5、NoEnd`6640953ca4ef43c68bd3d018187f7d93`433/9、FrozenCenter`6e59d1e8fbb84db7ab4d4bae27131be6`433/2、ForgetOnPoseFloor`1dccf4e03caa420d8b352a9e6117f984`433/6、ClientReplicaMutation`98abd43942dc46608ec76dd488d90f49`433/2、WrongNovaDamageFlag`1a4d72a224894113ada498c95636f1e3`433/1、NoScopeMapClear`ea180c201df64f06a08cc2728b6c21ce`433/1。后续只重跑受夹具修正影响项。
- 独立实际资源`etgm-r17-actual-blackhole-resources-2e483b9a0f564ef8a96c756c1d5b8a8a.json`；下列最终结果均`etgm-r17-black-hole-final-<变体>-<后缀>/result.json`：None`6e082cdaf9c54d4ca4c59f67f9aa8f12`、PrefabStrength`3abb307b6c694bebaa6ac1bb160cc918`、NoEnd`c6af5f2ac2e84d9a91f7485aaf927ea2`、FrozenCenter`9f680be3caf3470b8ac2a31c6749b014`、ForgetOnPoseFloor`9d49d78d7fca4a2a94652bb914225d4f`、NoHostCore`15bc2994619248aa88ce1cb7584861d1`、ClientReplicaMutation`e90c6f776b004a92bd5e8c47a538fc6d`、WrongPhysicsCenter`c40b4857ea8e42f39492d62e8547e170`、WrongNovaDamageFlag`71b06882329144f38900f23ef0bde706`、NoScopeMapClear`295b430e4332493893211f191b56596f`。

## 交付与清理

#47/#373分别0/8（本轮+0）、0/22（本轮+0），原r5接受和3/5缺证保。PR1695合入前发现并行PR1690/1692/1694已进main`8ea96d5f`，已读三票正文/全评论、正常merge为0978c2aa，仅状态文档冲突保两边结果，四个非黑洞源/测试文件原样并入，组合编译通过。不reset/rebase、不覆盖并行工作。

PR1695实际合入66b411fb，#47正文/≤300字结论已更新，按“源码已合入、实机未验”行政关闭，不补勾；父#373正文/结论已更新且继续开放。逐待推提交安全检查，正常推送/合并，主仓合法快进并核HEAD=origin/main；历史未跟踪工具不动。

本轮编译/CLR scratch由现役runner删除，三工作者已关闭；集成工作树clean，核绝对TEMP路径/祖先后代无reparse/归属/无消费者后移除。作者测试工作树`etgm-r17-blackhole-authority-tests-worktree`内`tests/__pycache__/BlackHoleResources.cpython-313.pyc`由作者语法检查生成，删除遭自动审批拒绝，未给更具体原因；保留该缓存与包含它的工作树，不跨方式或递归整树重试。该新增清理BLOCKED不改变行为结果。前十四轮16文件、前十三轮七根、前十二轮14文件、前十一轮八DLL及更早拒绝不重试。unitypy_site13当前依赖保，不触local、正式插件、资源、存档配置或.codegraph。
