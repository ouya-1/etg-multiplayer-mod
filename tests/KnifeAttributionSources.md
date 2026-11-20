# #1333 主机本端旋转刀归属：测试交接

产品候选 `526f8179eba2a3ec5ebaba50a20bea218d2f425b`；真实负控基线
`94188764b72726a9d4df7cff355286a4b2a16c35`。限定验证主机本端 ID65 Knife Shield 的
真实 owner 作用域、房间/总伤害与击杀身份，以及既有客机路径。

启动核验：工作树 `C:\Users\admin\AppData\Local\Temp\etgm-melee-knife-credit-r2-20261120`，
分支 `test/melee-knife-credit-r2-20261120`，初始 HEAD 为上述候选、无本地差异；PS 7.6.5、禁 profile。
已读工作树 AGENTS/current 入口；指定游戏父目录 AGENTS 实际不存在。CodeGraph 查询在主仓完成，
命中 RecordRoomHit、NoteEnemyDeathCredit、EnvironmentAttributionSlot、KnifeShieldEffect；实现以工作树实际源码为准。
fetch 后 origin/main 为真实基线；已只读 #1333 正文和全部评论（0条），开放票/里程碑列表均读至末页。

本 worker 仅新增两个 KnifeAttribution C# 文件、本 runner 和本说明；未修改 KnifeDamage 文件、
旧 runner、src、docs。Issue/PR、完整插件编译、正式行为执行与独立静态核验交主控/独立 worker；
本轮作者调试不勾票面。未 push、建票、运行游戏、部署或发行，未用 WINDOW。

## 源码链与复用

- 完整编译所选版本 `EtgMultiplayerKnifeDamage.cs`；实际 InstallKnifeDamageHooks 安装 Harmony transpiler。
- 从主仓 decompiled/KnifeShieldEffect.cs 原样提取 HandleCollision、DestroyKnife 及所需字段，
  在 CLR 上执行真实碰撞函数，经 transpiler 压入 m_player，调用真实 ApplyKnifeDamage。
  夹具只设置 owner、刀体和目标；没有复制伤害路径或在模型中决定 slot。
- 对模型 HealthHaver.ApplyDamage 安装真实 NetworkDamagePrefix/Postfix。
  BeforeEnemyDamage、TryFindEnemy、QueueEnemyHit、EnvironmentAttributionSlot、ParticipantForSlot 原样提取。
- GetRunStats、RetireParticipantStats、CloneRunStats、FindRecordedParticipant 与房间/死亡路径
  RecordRoomHit、RoomShareFor、NoteEnemyDeathCredit、RecordEnemyRoomDeath、RecordRoomKill 均使用真实产品成员。
  断言读取真实 runStats、roomLedger、worldUnknownDamage、deathParticipant 与请求字节，未用桩预填账本。
- 产品提取复用 tools/extract_product_members.ps1，每个源文件分别提取；Unity 和基础对象按类型复用
  KnifeDamageStubs.cs，未整体复制旧脚本/模型。提取器临时 sidecar 只用于汇总源位置，结束即删除；无哈希断言。
- Baseline 对所有选取的产品源使用 git show 94188764:src/...，包括完整旧刀补丁；
  与候选共享同一模型、原生碰撞函数和断言，没有移植候选作用域。反编译输入仅在 TEMP 生成，不入仓。

## 行为判据

| 用例组 | 独立于实现字段的主要观察 |
|---|---|
| host-ordinary / host-boss | 真实碰撞造成5伤害，slot0总账/房间份额同增5；Knife Shield 来源及全部原生参数保持，Boss不额外乘3；一次记账，无客机请求 |
| host-lethal | 剩余3血承受5伤害：只记3，死亡 participant 为主机身份；总击杀、房间击杀/首领均一次；重复死亡扫描及再次打尸体不重复归属 |
| foreign-environment | 活跃 slot2 环境窗口下，本端刀的伤害/死亡仍属slot0；随后普通环境伤害仍归slot2 |
| effect-contexts / existing-attribution | 同步效果、延后因果及已有归属slot不会抢刀伤；返回后普通伤害沿原上下文记账 |
| nested-knives / nested-other-scope | 两个不同敌人/房间，内层分别为另一把本端刀或显式slot1伤害；真实前后钩子保外层观察，内外伤害/死亡分别正确，返回恢复外层slot2 |
| exception-restore / nested-exception | health模型扣血后抛出指定异常，确认进入刀owner作用域、同一异常传播且恢复外层；后续环境伤害归slot2；不伪造异常调用的成功postfix统计 |
| zero-applied | 免伤时不创建伤害/死亡账，作用域恢复 |
| offline / session-disabled / non-host / plugin-missing | 原生伤害照常，统计与网络不新增；有plugin时不进入刀owner作用域 |
| foreign-owner / null-owner / manager-missing | 不抢slot0，原环境归属与击杀保持 |
| client-local / client-boss | 原生伤害被拦截，真实QueueEnemyHit只发一包，0x40及伤害/方向/类型/标志保持，Boss不额外乘数 |
| client-foreign / client-null / client-disabled | 不新增请求、不在客机扣权威血、不改作用域 |
| source-string-only | 单凭Knife Shield字符串不会取得slot0或客机上报能力 |
| remote-hit-priority / settlement-gate | 既有applyingHitSlot优先级保持；归属作用域不抬高结算伤害门 |

前10项为预先登记的真实基线失败，其余16项必须通过。runner 同时核对全部用例名称、数量、
退出码及精确失败消息；缺用例、编译错误、异常崩溃和超时均为执行失败，不能算负控成立。
remote-hit-priority 明确保留旧远端命中上下文优先级，不将该场景解释为无条件归slot0。

## 独立执行命令

在包含本测试提交及产品修法的工作树运行，每次使用新 TEMP 子目录：

```powershell
pwsh -NoProfile -Command '& ./tests/test_knife_attribution_temp.ps1 -Out (Join-Path $env:TEMP ("etgm-knife-credit-current-" + [guid]::NewGuid().ToString("N")))'
pwsh -NoProfile -Command '& ./tests/test_knife_attribution_temp.ps1 -Control Baseline -Out (Join-Path $env:TEMP ("etgm-knife-credit-baseline-" + [guid]::NewGuid().ToString("N")))'
```

加 `-CompileOnly` 只编译。可显式指定 `-NativeRoot` / `-CoreDirectory`；默认读取主仓反编译输入与游戏
BepInEx/core 的 Harmony 依赖，Roslyn 来自 PowerShell 7，目标 CLR 为 .NET Framework 4。
成功候选输出 PASS_OFFLINE_NOT_NATIVE；真实旧产品应以fixture退出码1产生10项指定FAIL，runner识别后输出
EXPECTED_BASELINE_REGRESSION 并正常结束。

## 作者调试记录与边界

- 候选：26 PASS / 0 FAIL / 0 ERROR，编译成功、fixture退出0。
- 真实94188764：16 PASS / 10指定FAIL / 0 ERROR，编译成功、fixture退出1；负控精确匹配。
- 输出位于 `%TEMP%\etgm-knife-credit-author-debug-current-20261120-a` 与
  `%TEMP%\etgm-knife-credit-author-debug-baseline-20261120-a`，留存 compile.log、test.log、stderr、spans、result。
- 初次 compile 的两个 `etgm-knife-credit-author-compile-{current,baseline}-20261120-a` 因提取顶层类型时
  null/空字符串比较失败；已修runner，失败记录保留。对应 `-b` 两次编译通过。该提取错误不计基线FAIL。
- 所有本轮生成的产品/反编译临时源码、EXE、依赖副本和提取sidecar均按绝对路径、祖先/重解析点、
  所有权和活跃消费者核对后逐文件删除；只留上述最小结果，无local清理。

这里的 PASS 是作者自查，不是正式独立执行/静态核验，也不是完整插件编译或游戏测试。
HealthHaver 为扣血/免伤/死亡阈值/来源对应Boss倍率的模型；嵌套和异常由同步回调输入。
Unity对象等同性、房间名与native实例ID、参与者/连接表由模型提供，实际 ParticipantForSlot 和统计逻辑保持产品源码。
WrapWorldPacket/SendTo 为内存传输边界，不证明Steam收包、主机HandleEnemyHit接纳或重送/ACK。
不覆盖原生Initialize/物理派发、Unity死亡副作用、销毁时序、ID65资源装载、冷却、视觉/声音、真实身份握手或跨端时序。
未使用任何窗口配对，不提供N/T或实机结论。
