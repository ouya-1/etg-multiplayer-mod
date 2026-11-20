# 近战第二轮验证

基线 `origin/main 94188764`；候选 `fix/melee-audit-r2-20261120`，compat330/wire255。产品最终为3d5f6f87；其后5ae9f940仅维护测试提取依赖。未运行游戏、部署、发行或使用WINDOW，N/T不适用。历史PR1328及既有实机证据不改写。

PR1337已正常合入main `1faed80b`；八修复票均已更新正文/真实勾选与≤300字评论并回读关闭状态，源码已合入、实机未验。#1329/#1330/#1331/#1333各3/3，另外四票2/2；父总表不因子票合入关闭。全部待推提交逐一安全检查，明确路径提交，主树原五处修改/untracked未纳入。

## 最后Boss来源反例（已补修）

PR1337后收到独立反驳：实际PlayerController.Start:1329及GameManager重建:1667设ActorName为Player ID 0，原Gun用该字段，HealthHaver的Boss倍率只识别primaryplayer/secondaryplayer。前轮夹具默认primaryplayer，有限通过没有覆盖实际正常玩家名；一律Sword乘Primary倍率是新确认的FAIL，#1329已重开，不改此前24项/旧accept。

限定修复603a6893只对Sword+primaryplayer源乘Primary倍率，Player ID 0不乘，普通flag0旧通路不改；未证正常secondary源不增加fallback。测试b4c013df精确抽原生Start的ActorName赋值驱动模型并保显式primary正控。Herschel编写、Plato独立执行和静核：Current **31/0/0**，真实PR1337合入基线1faed80b **6指定FAIL/0ERROR**、其余25通过；native-source对照主机/客机健康95/93一致。独立完整548源0错误/100警告，来源修复无剩余must-fix。初次把赋值归Awake的表述已校正为Start，因果与源值不变。

最小结果：TEMP直属`etgm-melee-boss-source-independent-current-r1`、`etgm-melee-boss-source-independent-base-r1`和`etgm-melee-boss-source-build-independent-r1`，生成副本清理通过。新增`test_sword_damage_temp.ps1 -Control BossSourceBaseline`固定全部产品于1faed80b；旧94188764模式保18旧失败并另新增6指定失败，作者调试不代独立结果。模型不执行完整PlayerController.Start、真实Unity/物理或Steam。未用WINDOW，未实机/部署发行。

[PR1338](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1338)已正常合入main `d986b3f0`，#1329正文/评论再更新并行政关闭，原3/3、本轮+0；实机未验。两待推提交分别安全检查，未将原生资料/测试二进制入Git。

## 分工与限定来源

主控实现早死语义、主机刀归属及组合安装；Locke实现剑力/死代码、Curie实现拳套清星/授权退租、Aquinas实现刀圈授权尾部、Plato实现Grant队列。Locke与Poincare分别执行非本人实现的套件；Plato另独立执行剑回归。独立静核结论单列，不当作测试通过。CodeGraph先查询，实际生产与decompiled校正；父AGENTS确实不存在，PowerShell7禁profile。

## 独立执行

结果目录均位于 `C:/Users/admin/AppData/Local/Temp/` 的独占直接子目录，各runner结果含实际退出码、命名用例和原文来源跨度。

| Issue/范围 | 当前 | 真实94188764负控 | 最小结果目录 |
|---|---|---|---|
| #1329剑伤害/force | 24/0/0，exit0 | 24项中18指定FAIL、0ERROR，fixture exit1、runner成功 | `etgm-melee-r2-exec-sword-current-r1` / `etgm-melee-r2-exec-sword-base-r1` |
| #1330早死/清弹终态 | 57/0/0及23/0/0 | 57项中14指定FAIL、23项中4指定FAIL，0ERROR | `etgm-melee-r2-exec-early-r4` |
| #1331原生清星/ACK | 25/0/0，exit0 | 6指定FAIL、0ERROR，fixture exit1 | `etgm-melee-r2-exec-punch-current-r1` / `etgm-melee-r2-exec-punch-baseline-r1` |
| #1332旧枪号清理 | 剑、拳套及相邻刀伤行为均覆盖，字段/读取无生产消费者 | 不另用断言统计冒功能验收 | 复用上述最小结果 |
| #1333主机刀归属 | 26/0/0，exit0 | 10指定FAIL、0ERROR，fixture exit1 | `etgm-melee-r2-exec-knife-attribution-current-r2` / `etgm-melee-r2-exec-knife-attribution-baseline-r1` |
| #1334光刀原生消耗tail | 10/0/0，exit0 | 4指定FAIL、0ERROR，fixture exit1 | `etgm-melee-r2-exec-tail-current-r1` / `etgm-melee-r2-exec-tail-base-r1` |
| #1335Grant对象寿命 | 12/0/0，exit0 | 9指定FAIL、0ERROR，fixture exit1 | `etgm-melee-r2-exec-grant-life-current-r1` / `etgm-melee-r2-exec-grant-life-base-r1` |
| #1336Grant背压恢复 | 9/0/0，exit0 | 4指定FAIL、0ERROR，fixture exit1 | `etgm-melee-r2-exec-queue-current-r1` / `etgm-melee-r2-exec-queue-base-r1` |
| 相邻刀伤 | 29/0/0 | 未重跑旧1096负控 | `etgm-melee-r2-exec-knife-current-r1` |
| 最终完整产品编译 | 548源/63PNG/18引用，0错误/100警告、exit0 | 不代行为测试 | `etgm-melee-r2-exec-build-r2` |

Poincare独立协议静态gate exit0、9项通过；opcode静态gate exit0、219/219可达、unreachable=0。这些是静态路由/格式检查，不作产品行为验收。tail baseline fixture exit1命中4个指定行为失败，runner也exit1但原因另为cleanup BLOCKED；不声称该runner整体成功。

Plato的第二份独立剑24/0/0及真实基线18指定FAIL也成立，不累计为新功能验收。最后产品编译以后仅更新测试/文档时不重跑同一产品编译；r1编译早于三项反射增量，仅中间资格。

## 可复用命令

在候选/合入源码根调用，每次 `Out` 为尚不存在的TEMP直属目录；独立进程PowerShell7禁profile，不运行游戏：

```powershell
./tests/test_sword_damage_temp.ps1 -Control Current -Out <fresh-TEMP-directory>
./tests/test_sword_damage_temp.ps1 -Control Baseline -Out <fresh-TEMP-directory>
./tests/test_reflection_pause_retirement_temp.ps1 -EarlyDeath -Out <fresh-TEMP-directory>
./tests/test_punchout_source_temp.ps1 -Control Current -Out <fresh-TEMP-directory>
./tests/test_punchout_source_temp.ps1 -Control ResetBaseline -Out <fresh-TEMP-directory>
./tests/test_knife_attribution_temp.ps1 -Control Current -Out <fresh-TEMP-directory>
./tests/test_knife_attribution_temp.ps1 -Control Baseline -Out <fresh-TEMP-directory>
./tests/test_KnifeReflectionTail_temp.ps1 -Out <fresh-TEMP-directory>
./tests/test_KnifeReflectionTail_temp.ps1 -Baseline -Out <fresh-TEMP-directory>
./tests/test_ReflectionGrantLifetime_temp.ps1 -Control Current -Out <fresh-TEMP-directory>
./tests/test_ReflectionGrantLifetime_temp.ps1 -Control Baseline -Out <fresh-TEMP-directory>
./tests/test_projectile_reflection_grant_queue_temp.ps1 -Control Current -Out <fresh-TEMP-directory>
./tests/test_projectile_reflection_grant_queue_temp.ps1 -Control Baseline -Out <fresh-TEMP-directory>
```

完整构建使用安装主仓 `tools/build_review_candidate.ps1`，`SourceDirectory`指候选src，`OutputDirectory`为fresh TEMP。没有向worktree复制游戏程序集或decompiled；它们只作外部只读输入。

## 真实失败与模型边界

- 早死r1因组合KnifeDamage新增归属字段未入模型，3条编译错误；r2补一处模型字段后57+23正负控通过。最终反射合并后r3因原Request新增TrySendPendingProjectileReflectionGrant依赖未抽取，2条编译错误；按该真实method存在条件补抽后r4通过。r1/r3保持FAIL_EXECUTION_OR_VALIDATION，不写成行为失败或负控成功。
- 刀归属current-r1缺新的Sword能力位原文提取，2条编译错误；current-only补抽真实常量后r2通过。baseline产品/测试未改，保原r1负控结果不重跑。作者早期剑夹具缺Vector3编译失败另保留，不混独立结果。
- 旧chain-lightning/instant-effect扩大夹具仍有ReplicaRootPlayback/AIBeamShooter/Exploder模型依赖失败；即时范围作者调试也缺旧模型字段。未做无关修复，不宣称所有历史测试通过。
- 剑套执行实际Gun.DealSwordDamageToEnemy、Harmony、同次GetCurrentProjectile捕获、真实Combat队列/即时/延后/重试/ACK及实际IsCompletePacket分支。Health/Knockback/Unity/物理传输末端为模型，不代实机位置或像素。
- 早死套执行实际原生剑/Knife/Silencer调用边、真实observer/0x32/退休/0x31与展示方法；DieInAir死亡主体、VFX/Unity池和传输为模型。early override选资源已验，真正像素/原生副作用未验。
- 刀归属套执行真实伤害prefix/postfix、房间账本及致死身份；真实owner和上下文顺序覆盖，Health/房间/连接/存档仍为模型。冷却独立通路未改。
- 光刀tail套抽实际原生OnPreCollision/DestroyKnife，真实反射/调用者Harmony和授权执行；反射算法体/Unity为模型。只在实际成功body后消耗，不重放整碰撞入口；异常/重复/普通刀控制覆盖。
- 寿命套驱动真实DestroyRemoteProjectile及Pooling退租/复用、Restore/Grant/Execute/报告重试，模型池仅停用对象。0x31网络解包、真实Unity池不在执行范围内。
- 背压套使用完整真实transport Tick、16项可靠outbox和业务仲裁/Release/Promote/Grant/Applied/Result；真实storage ACK排容量。客户端body是endpoint委托，主机state恢复实际执行；不代原生ReflectBullet、Owner/Shooter或Agunim往返闭环。

## 独立静核与清理

Plato对#1329/#1330/#1333限定接受；同次force、Boss倍率、早死优先、接触先后和主机归属恢复均对照真实原生。Locke对非本人实现的#1334/#1335/#1336最终组合限定接受：原光刀参数/一次消耗、Grant写入前绑定/退池清执行且保报告、背压恢复不重复停模/提升/执行。Poincare另对#1331/#1335限定接受，清星只取消旧pending、执行中退休保Indeterminate可靠report且不再授权旧对象。Owner/Agunim架构保持未实施。静核不是原生通过，不以作者自核替代。

多数runner已按绝对路径、祖先/重解析点、所有者及活跃消费者核查清掉自有生成源码、EXE/DLL/依赖副本，仅留最小日志/spans/result。`etgm-melee-r2-exec-tail-base-r1`行为负控成立，但cleanup因live consumer检查**BLOCKED**，保四个DLL与EXE及相应输入；未改换方式删除、未将清理阻断改写为通过。失败结果保留不降低功能判定。未碰local、正式插件、资源/存档/配置、他人工作树或.codegraph。当前候选/工作者树的必要用途与最终清理状态另记，不绕过历史owner保护拒绝，不统计回收量。

收尾只读核TEMP直属 `etgm-melee-audit-r2-20261120` 与 `etgm-melee-sword-force-r2-20261120`：绝对范围正确、根非重解析点，但ACL owner不等于当前用户SID，在任何递归删除/git worktree remove前拒绝，**工作树清理BLOCKED**。未放宽owner门或换方式删除；其余本轮实施/测试树也保留，由合法清理入口后续独立核范围，不视为产品运行依赖。初次盘点命令PS解析错误未执行，修正只读盘点后记录此拒绝。新Boss来源补修树仍为活跃候选，不能删除。
