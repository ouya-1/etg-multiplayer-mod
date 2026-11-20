# #1315 敌怪动画音频三轮审查

发现基线 eb77029b；编辑树从92837a99接续，PowerShell7.6.5、真实启动命令含-NoProfile，启动时工作树干净。原游戏父目录AGENTS不存在；按仓库现行规则工作。CodeGraph仅query/node导航，结论对照当前源码、decompiled和只读原版资源。未运行游戏、Unity或Wwise，未用WINDOW，N/T不适用。

## 三处修复

1. HighPriest的原生DashBehavior在Dash态且enableShadowTrail为true时，向PrimaryPlayer发出Play_ENM_highpriest_dash_01。通用脚本捕获按发射器找敌人，无法找到该敌人；现有特例只处理Zelda。只替换这处真实PostEvent调用，追加原BehaviorBase.m_aiActor/site3，调用既有PostAuthoredAudio。条件、原发射器、本机一次调用及原返回值保留，没有提前按状态猜声音。
2. 普通AIBulletBank的SoundChild先SetSwitch("WPN_Guns", AudioSwitch)再PostEvent；旧switch捕获只接受Meduzi，其他敌弹只把通用枪声事件送到客机。放宽既有bank switch钩子至已联网敌人，继续用site4和原emitter/owner租约；未登记及同伴由现有owner准入排除。普通bank不新增逐弹日志；Meduzi原事件与日志语义保留。协议字段及播放器不变。
3. CaptureEnemyScriptAudio日志预算原在GetMethod之后判断，超过8条仍分配Type[1]并反射。现捕获、增援记账、每id计数结束后，预算用尽直接返回；第8条照常记录，第9条仍捕获但不查诊断方法。

## 真实来源

`tests/inspect_enemy_audio_r3.py`只读已安装的enemies_base_001及shared_auto_001，不写资源。UnityPy1.25.4的六项检查通过：

- HighPriest GUID 6c43fddfd401456c916089fdd1c99b1c，AttackBehaviors中一条DashBehavior，enableShadowTrail=true、InitialCooldown=10、Cooldown=5、dashTime约0.4。
- BulletShark GUID 72d2f44431da43b8a3bae7d8a114a46d，default为PlayAudio=1 / EarthwormGun / Play_WPN_Gun_Shot_01；tellBullet为PlayAudio=0，不能算第二次发声。
- BabyShelleton GUID 3f40178e10dc4094a1565cd4fdc4af56，default为PlayAudio=1 / TinyPew / Play_WPN_Gun_Shot_01。
- Gull入场的六条实际剪辑中，直接eventAudio只在awaken_plucked零基帧14，为PLAY_ANM_gull_intro_01，保留客机本地voice。

原生调用链依据：DashBehavior.cs:450/507/511、AIBulletBank.cs:211/373/469；tk2dSpriteAnimator.ProcessEvents/WarpClipToLocalTime、AIActor.HandleAnimationEvent与AudioAnimatorListener.HandleAnimationEvent分别为原四站点。源内容和资产不复制入Git。

## 离线验证

新增测试通过真实完整捕获/队列/运输/播放模块、真实Harmony补丁执行，Unity对象、敌人表和AkSoundEngine为显式替身；不是Wwise原生或听感结果。

| 范围 | 实际结果 |
|---|---|
| 三轮新23项 | 修前23项6失败，修后23项0失败；准确失败为Dash1、普通bank两入口×1/3peer共4、诊断预算1 |
| 关联音频与子源 | 501项0失败，包含原捕获/租约/journal/运输/播放/回收/枪与duck/child及新23项 |
| 被动原生IL | 九项通过：Dash真实条件、原PrimaryPlayer、枚举、实际transpiler对真实IL的改写及其它指令保留、实际安装入口接线、bank两入口switch在event之前 |
| 原动画站点 | 四站点和listener Start绑定通过 |
| 原版资源 | 六项通过 |
| 完整产品编译 | 545源、63PNG、18引用，0错误100既有警告；编译scratch由入口清理 |

新用例覆盖Dash false/Idle/Charge、客户端/非联网/同伴保本机调用，bank两原生入口、普通敌人与Meduzi、1/3peer、连续EarthwormGun→TinyPew、同一租约和无意外End、播放前switch及无回环、非敌/同伴/客户端/错误group/PlayAudio=false，以及第8/9条日志和捕获计数。诊断测试只在本次方法的GetMethod调用点装计数替身，执行真实分支，不把源码文本匹配当成本测试。

被动IL测试读取真实游戏程序集，用Cecil解析后交实际产品transpiler；只执行fixture程序集中的产品方法，不执行游戏方法。Dash的原生IL除唯一PostEvent处追加source/site外逐指令保留。bank事件行为由替身驱动，真实原IL的SetSwitch→PostEvent顺序和资源PlayAudio绑定另核。

作者输出目录均为TEMP独占：`etgm-audio1315-author-r2`保501项行为日志；`etgm-audio1315-author-r6`保修正后23项/完整原IL/资源结果；`etgm-audio1315-author-baseline`保同23项6失败；`etgm-audio1315-author-build`保完整编译结果。r1是新23项首次通过；r2/r4的被动IL因测试将顶层TypeReference当带DeclaringType成员而空引用，r3单独运行缺MonoMod.Utils依赖，r5把fixture也加入原生程序集列表造成站点二义，均保原失败。它们都是测试运行器缺陷，不当产品红例；r6已修。

复验命令（PowerShell7、-NoProfile；输出必须新目录）：

```powershell
tests/test_authored_audio_capture.ps1 -GameDirectory <游戏目录> -SourceDirectory <候选src> -OutputDirectory <新TEMP目录> -Journal -Transport -Playback -EnemyR3 -Child
python -I -B -X utf8 tests/inspect_enemy_audio_r3.py --assets <游戏目录/EtG_Data/StreamingAssets/Assets> --unitypy-site <已安装UnityPy目录>
```

只跑新行为组可追加`-Only enemy-r3-`；基线从Git的92837a99取两份产品文件，保持同一测试。组合编译和独立核验、Issue正文/PR合入由主控收口，作者不把本地通过写成第4项已完成。

## 覆盖与排除

- 已通读authored capture→journal→transport/lifecycle→playback，脚本音效、Meduzi适配、原生四动画事件入口及副本root/child静音接线；检查旧音频/动画两轮专题与相关调用者。没有声称每个资源或全项目逐文件均已穷尽。
- #1278子源source/site租约及混合source身份已修，保持；#91死亡摘表宽限、#539冻结致死终态/玩家发射器、#537魅惑来源、#966音乐双路与巫妖例外、#899/#906旧运输修复不重复。
- Gull主机gull_placeholder由原生独立new GameObject建立，无AIActor或敌人父链，直接eventAudio不进authored敌人journal。客机GullIntroVoice本地播放该条是现有唯一来源；不凭MuteAudio=false就判重复。原事件标签由原生Gull handler在boss本体发声，经脚本捕获，是另一类来源。
- DashMoveBehavior.Update是实际启动冲刺后返回RunContinuous的一次性发声，旧专题说“每帧无一次性入口”不准确；但本次enemies_base_001未找到其实际绑定，不扩实现。Cultist/Shark/Sunburst的Dash false旧结论保留，不能外推HighPriest。
- 未为每次owner复查、队列复制、默认同步日志或理论过载增加新缓存/防御。没有帧时证据，不把额外反射消除等同已解释真实Steam卡顿。

## 相关票完整读取

#332正文54,868字符分段完整读取；API本次对limit20/50和各page均返回同71条，按id去重为71，等于票面comments=71。确实没有拿到空末页，不声称“分页到空”。全部71条正文均分段阅读，最新保持8/33开放；PR1309子票只有源码/离线，不补父勾。旧六维/性能/像素/听感缺证保留，旧#95/#96暂缓不擅自取消；关闭或旧planned标签不替代当前实现核对。

#372/#1278/#966/#924/#537/#539正文和全部唯一评论分别10/1/3/7/2/4条完整读取。#372的11/11不等于所有普通bank选择器和所有Boss声音完备；#924用户现场枪龙音乐消失仍未定因。#1315四项正文与创建时0评论已完整读取。

## 清理边界

本轮拟删除上述作者输出中的生成inputs、测试EXE及依赖DLL，保日志/结果；删除前路径、祖先重解析、当前用户SID与活跃消费者核验和删除被自动审批整体拒绝，原因仅为blocked by policy。整条命令未执行，故不声称路径核验或删除完成，不拆分或换路径重试。原输出及`etgm-audio1315-baseline-src`保留，清理BLOCKED。当前编辑树保留供独立验证与主控集成；完整产品编译scratch由已完成的编译入口清理，不受此拒绝倒写。未触local、正式插件、游戏资源、配置或.codegraph。
