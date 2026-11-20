# 近战修复验证

基线 `1096cf83793d6df10c166e3690106857c580abe6`；候选分支 `fix/melee-audit-20261120`，compat329/wire255。实现、命令执行（Dalton）、独立静核（Einstein）分别进行。所有行为是CLR离线夹具，不运行游戏。未使用WINDOW，N/T不适用。

## 独立执行

| 范围 | 当前结果 | 真实旧基线 | TEMP最小结果目录 |
|---|---|---|---|
| #1322 剑弧查询 | 19/0/0 | 19项中4个指定FAIL、0ERROR | `etgm-melee-targets-current-r1`、`etgm-melee-targets-baseline-r1` |
| #1323 相位/原生装填动画 | 18/0/0 | 18项中11个指定FAIL、0ERROR | `etgm-melee-phase-1323-r3` |
| #1324 清弹/装填/刀组合 | 36/0/0 | 36项中7个指定FAIL、0ERROR | `etgm-melee-blank-1324-r2` |
| #1325 反射引用/编码 | 10/0/0 | 10项中5个指定FAIL、0ERROR | `etgm-melee-reflection-1325-r2` |
| #1326 刀伤害，最终含拳套字段 | 29/0/0 | 29项中16个指定FAIL、0ERROR | `etgm-melee-knife-combined-r2`、`etgm-melee-knife-baseline-r1` |
| #1327 拳套真实来源 | 16/0/0 | 16项中8个指定FAIL、0ERROR | `etgm-melee-punch-current-r1`、`etgm-melee-punch-baseline-r1` |
| 原双持operation回归 | 25/0 | 原runner固定历史基线9个指定FAIL | `etgm-melee-dual-1323-r2` |
| 原武器表现回归 | 104/0 | 本套无baseline | `etgm-melee-presentation-1323-r3` |
| Homing/Chain查询相邻回归 | 10/0/0、18/0/0 | 本轮只current | `etgm-melee-homing-current-r1`、`etgm-melee-chain-current-r1` |
| 最终完整产品编译 | **547源、63 PNG、18引用，0错误/100警告** | 不代运行通过 | `etgm-melee-combined-build-r2` |

前六项合计128个当前行为用例与51个指定基线失败；仅为回归规模，不是产品完成率。当前runner退出0；基线测试程序预期退出1而runner核对指定断言后退出0，异常/编译失败不算基线成功。

最终编译源包含装填微清弹补丁；之后仅修改测试/文档，无后续产品变化时不重跑编译。候选DLL未保留、未部署。第一次完整编译547源也通过，但早于装填微清弹补丁，仅作为中间编译记录。

## 独立静核结论

Einstein最终限定ACCEPT，覆盖#1322–#1327和装填微清弹补修，无必须修改的产品点。首次独核指出原生Reload不设置IsReloading，已补实际动画识别和行为反例；指出测试tail安装优先级与产品不同，已补Priority.Last和刀伤/清弹双装。确认删除旧replay不影响现役整入口、report引用释放不影响兄弟pending或后续序号；刀伤原owner/Boss倍率/目标条件和即时deferred一致；拳套真实订阅来源与上下文恢复成立；装填callback顺序、原筛选和trap执行保持。该结论是源码审查，不是实机通过。

Kepler另只读对照1096基线确认下述两套相邻编译的六条错误均已存在：旧NetworkEnemyReplica字段引用ReplicaRootPlayback、旧EnemyState引用AIBeamShooter、旧共享爆炸桩调用空Exploder类缺少的方法。未重跑旧基线编译，归因仅静态；本轮没有扩大修这些旧依赖。

## 可复核命令

从已包含本轮提交的仓库，以PS7禁profile运行；Out必须为不存在的TEMP直属目录。以下名称与已经存在的结果目录不同，示意新运行必须自行使用新的名称。

```powershell
./tests/test_melee_targets_temp.ps1 -NativeDirectory '<游戏>/multiplayer_mod/decompiled' -CoreDirectory '<游戏>/BepInEx/core' -Control Current -Out "$env:TEMP/etgm-melee-review-target-current"
./tests/test_melee_targets_temp.ps1 -NativeDirectory '<游戏>/multiplayer_mod/decompiled' -CoreDirectory '<游戏>/BepInEx/core' -Control Baseline -Out "$env:TEMP/etgm-melee-review-target-baseline"
./tests/test_dual_wield_operation_temp.ps1 -Suite MeleePhase -Out "$env:TEMP/etgm-melee-review-phase"
./tests/test_reflection_pause_retirement_temp.ps1 -MeleeBlank -Out "$env:TEMP/etgm-melee-review-blank"
./tests/test_projectile_reflection_lifetime_temp.ps1 -Out "$env:TEMP/etgm-melee-review-reflection"
./tests/test_knife_damage_temp.ps1 -Out "$env:TEMP/etgm-melee-review-knife"
./tests/test_knife_damage_temp.ps1 -Control Baseline -Out "$env:TEMP/etgm-melee-review-knife-baseline"
./tests/test_punchout_source_temp.ps1 -Out "$env:TEMP/etgm-melee-review-punch"
./tests/test_punchout_source_temp.ps1 -Control Baseline -Out "$env:TEMP/etgm-melee-review-punch-baseline"
```

完整编译使用主安装仓库 `tools/build_review_candidate.ps1`，`-SourceDirectory`指候选src，`-OutputDirectory`指独占TEMP；源码检查点和输入计数见result。安装目录可用各runner公开的NativeRoot/CoreDirectory参数覆盖，未提交游戏程序集或反编译源。

## 真实失败及边界

- phase/dual首次编译缺death presentation入口模型；Presentation首次缺AfterImage类型，第二次缺hollow成员。补齐既有模型依赖后分别通过r2/r3；旧失败目录保留，不伪装负控。death/hollow/AfterImage在这些武器夹具中是明确空模型，不宣称相关机制已验。
- #1325首次在Harmony安装阶段因fixture的foreach/Debug返回IL不符合现役Range尾部检查而失败，未执行用例。修模型为与原生一致的索引循环、以Release编译，产品shape检查未放宽；r2完整正负控通过。另有作者安装smoke，只计安装，不计行为。
- 扩展的`test_player_chain_lightning_damage_temp.ps1`、`test_player_instant_effect_damage_temp.ps1`本轮仍**FAIL_EXECUTION_OR_VALIDATION**。前者缺ReplicaRootPlayback/AIBeamShooter模型；后者再缺Exploder.Explode，未执行行为。结果保留于`etgm-melee-chain-lightning-current-r1`、`etgm-melee-instant-effect-current-r1`，不能写全部历史相邻套件通过。Knife组合夹具另实际执行旧flag4/8/16/32的即时和延后宿主分支，不能代替上述两套完整验证。
- #1322真实Gun方法/Room查询/几何与Harmony执行；物理射线、Unity对象和伤害末端为模型，未验主机击退。
- #1324实际原生剑、刀及Silencer方法；Reload只抽取英雄剑首分支，其余Reload为模型。tail按产品Priority.Last；knife两transpiler同装。0x32重试/ACK/宿主退休为实际产品成员，死亡回调/传输/资源为模型。主机killedEarly=false与原剑true的特效差异未修；陷阱选择只验本机原生调用，不代陷阱网络权威。
- #1325验证多弹同父乱序授权、失败报告释放、后续序号、whole passive与Agunim标量；原生反射体和父方法为声明过的模型，不代完整#17。
- #1326抽取刀生成、双圈、投掷、碰撞与原始伤害数值，实际请求/宿主即时和延后/重试/ACK；HealthHaver、物理分发和传输为模型。
- #1327抽取完整原生拳套控制器和Projectile伤害方法，真实订阅来源与pending/ACK执行；致死ACK数值由夹具给定，未验完整宿主伤害与满星尸体/变弹丸。

## 清理

各runner已按独占TEMP绝对路径、祖先/重解析点、所有者和活跃消费者核查后清理自有生成源码、exe及依赖副本，保留最小日志、spans/result及必要IL记录。失败目录保原结论。未触碰local、正式插件、游戏资源、存档配置、他人工作树或.codegraph；历史清理BLOCKED仍保留。

PR1328已合入，六功能Issue正文与结论评论已回读，均3/3（本轮+3，仅限定源码/离线），明确源码已合入、实机未验。原工作区修改/untracked保留。

本轮工作树收尾**BLOCKED**：对TEMP直属`etgm-melee-targets-20261120`的所有权校验发现owner为Administrators（SID S-1-5-32-544），与当前用户SID不一致，在执行git worktree remove之前拒绝。未放宽校验或改换删除方式。其余本轮`etgm-melee-blank-20261120`、`etgm-melee-reflection-20261120`、`etgm-melee-knife-20261120`、`etgm-melee-punch-20261120`、`etgm-melee-audit-20261120`工作树及`etgm-melee-api-20261120`请求/回读JSON亦保留待独立清理；均不是产品运行依赖。各工作者已关闭，工作树最后只读检查干净，所需源码已合main；最小测试记录继续用于复核。不统计回收量，不将清理受阻改写为完成。
