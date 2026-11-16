# 390强档范围伤害候选

refs #1142 / PR1143，基线`0bdd6c6c`；产品`1edea2ed`，相邻夹具维护`67eb99f0`，夹具`932b32be`正常合为`1bfddcbd`。主控专用正负执行、产品及夹具独立静态审查完成，当前进度：已勾3/3（本轮+3），仅原票限定源码/离线，实机未验。候选compat312/plugin0.312.0，32B命中包、wire255保持。

PR1143已平台正常合入main `beb2badc`并按用户规则关闭#1142，正文勾选和≤300字结论回读完成。合入后的src/tests/tools与受检1bfddcbd没有差异；保所有祖先，未rebase/覆盖他人工作。所有待推提交逐个安全检查通过，最终文档提交后再核本地HEAD与origin/main一致。

## 实际来源与限定范围

先从安装树CodeGraph只读定位，再核本工作树源码、游戏程序集Cecil元数据和现有UnityPy读取的资源；索引不代当前源码。游戏父目录AGENTS不存在，遵循用户提供规约与仓库规则；PowerShell7禁profile。未启动游戏或加载Unity原生执行。

390/Mjolnir的singleModule强档为1.5秒、耗弹3，Projectile pathID `-1080224101708581372`，资源基础伤害36、speed600/range100、damageTypes None。启用的InstantProjectileEffectModifier半径10、whiteflash/shake/radial为true。弱档基础伤害26且没有此组件。组件实际回调使用运行时ModifiedDamage，不把36写死。

`decompiled/InstantProjectileEffectModifier.cs:23`的Start先yield一帧，随后在弹丸当时位置查房，并调用RoomHandler私有activeEnemies查询；严格距离平方小于radius²，负半径不限距离，回调接实际距离。原回调只检查actor、IsNormalEnemy和healthHaver，不检查IsGone、engaged或碰撞体。来源固定projectile；原HealthHaver只对primaryplayer/secondaryplayer另乘玩家Boss倍率。

复制体裸Instantiate后禁AIActor，不进入房间ConfigureOnPlacement注册；AllEnemies全局登记不能补私有房间表。通用NetworkDamagePrefix的0旗位不将projectile认作本端来源，故只补选敌仍不会上报。范围查询和伤害出口分别需要适配。

真实程序集Start返回`<Start>c__Iterator0`，MoveNext持有`$this`，伤害lambda为该iterator的`<>m__0(AIActor,Single)`。候选installer从MoveNext的ldftn定位真实二参callback，再分别patch两方法；transpiler从声明类取实际modifier字段，源码重新编译时lambda可位于外层组件。没有按编译器生成名称硬编码。

查询复用现有PlayerProjectileNearbyEnemyAction，按实际Projectile本端归属/楼层/房间取副本；伤害仅在实际本端组件调用时带0x20进入现有请求。宿主inline/deferred保持正常敌人判据和原source/projectile，不重复Boss倍率；共同活敌人/楼层及既有ACK重试机制保留。原协程白闪、额外VFX、屏震、径向模块和DieInAir未重做。

径向模块SpecifiedProjectile为Thunderstrike（pathID `5930325806287996448`），Min4/Max6的整数随机为4或5发，AimFirstAtNearestEnemy=false。原生设置Owner/Shooter并post-process，现有捕获与ChainBullets选敌消费者已存在，撤回“整条径向发弹失效”的泛化说法。

## 已执行的相邻检查

| 入口与输入 | 结果 | TEMP目录 |
|---|---|---|
| 完整产品构建，1edea2ed | 516源/63PNG/18引用，0错误/103警告，compiled/ok | `etgm-instant1142-build-644be6f68fad4f74805fbd77ea46c1df` |
| 链电伤害Current，维护后提取真实常量/ACK成员 | 24/24，0错误 | `etgm-instant1142-chain-regression-2be55558caa1406e9dc5e199ccf6e87a` |
| 相机范围Current | 18/18，0错误 | `etgm-instant1142-area-regression-f9ad6d51ade249b1a9bd5b669a86516a` |
| 爆炸Current首轮 | 缺边界AIActor.IsNormalEnemy，4个编译错误，行为未跑 | `etgm-instant1142-explosion-regression-4747ee8536b4452aae095c5ecb63ab75` |
| 爆炸Current修后r2 | 22/22，0错误 | `etgm-instant1142-explosion-regression-r2-1917d1a31313436ca206924f2d85516d` |

首轮错误属于夹具依赖，不是行为负控；旧失败不改写。两个受影响runner只补真实常量/HandleEnemyHitAck抽取及爆炸的临时IsNormalEnemy边界，不修改产品正文或改写原负控预期。已有爆炸/链电旧基线没有重复执行，不能声称本轮重新验证它们。

上述四轮测试的生成源码/EXE/DLL均由各runner登记来源后清理，保compile/test日志与result/spans；完整编译scratch已由现役入口清理、未保留候选DLL。#987、旧API和LifeOrb输出清理BLOCKED保持，不续删未知来源旧目录。

真实Unity协程时序、HealthHaver无敌/caps/死亡副作用、白闪/屏震/额外VFX、径向子弹完整像素、Steam/LAN/四端均未验，未用WINDOW，无N/T。正式271与发行0.284.0不动。

## 专用夹具主控执行

非夹具作者的主控在`1bfddcbd`执行两组：Current 30/30、0异常、testExit0；git show真基线`0bdd6c6c`编译成功，19项精确FixtureAssertion失败、11项正常对照通过、0异常、testExit1。失败集合及消息由runner登记并核对，编译失败不能充负控。两组stderr为空。

输出为TEMP直属`etgm-instant1142-lead-current-eec6f2d3d9ad4f92b17138cb4dbdbea7`与`etgm-instant1142-lead-baseline-0832db66f6344325b2d7820f70821be3`，仅保compile/test日志、spans、生成来源和result；生成源码、EXE和依赖已按创建时实际owner及路径/消费者核验清理。runner的状态名保守标为SELF_CHECK_NOT_ACCEPTANCE，主控执行身份另记于本段，不篡改原输出。

实际抽取完整原生Start、RoomHandler范围方法、ModifiedDamage属性、真实产品installer/适配器/Combat inline及deferred/ACK分支。覆盖yield后房间与36→54运行时伤害、严格半径/负半径/实距、同房层副本筛选、原生normal/health判据、本人及主机/离线/其他owner、Boss不重复乘、宿主重查/零与致死ACK/去重，以及普通/爆炸/链电/LifeOrb旗位。Unity、HealthHaver效果、VFX、radial与transport均为明确CLR边界，裸内部包不冒真实信封或物理收发。

两组只读Cecil均找到真实Mono `$this`及`<Start>c__Iterator0::<>m__0`；Roslyn重新编译的真实Start和outer callback实际经过Harmony安装并执行。前者是结构读取，后者是CLR夹具运行，不合称游戏Mono安装通过。作者初版yield计数错误及中间28例结果见[夹具来源](../../../tests/PlayerInstantEffectDamageSources.md)，旧失败保留。

独立产品源审限定接受1edea2ed与67eb99f0，无BLOCKER/MAJOR。复核实际Mono IL：Start IL_0007保存$this，MoveNext IL_00a8绑定<>m__0、IL_00b3调用范围查询；callback IL_0037取ModifiedDamage、IL_0041传projectile、IL_005a调八参ApplyDamage。源审核对客户端来源、本层房间、副本识别、宿主inline/deferred及普通旗位、倍率和两runner实际常量/ACK抽取，不代命令执行。夹具独立审查另记，不用产品源审替代其结论。

另一独立审查者只读复核932b32be三文件及主控两组日志，结论为限定接受、无BLOCKER/MAJOR：提取不篡改产品，固定真基线没有移植候选，19项失败名称/异常类型/消息符合登记。多例在“未上报”断言停止，不代表19个独立产品缺陷。换房执行仍以位置和cell模型解析房间；VFX/radial/DieInAir只证明调用顺序、owner、死亡次数和旗位不泄漏，不证明全部参数、副作用与像素。两组夹具编译警告分别179/133，错误均0；与完整产品103警告分开记录。
