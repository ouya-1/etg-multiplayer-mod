# #539：冻结死亡声从诊断补成产品

日期：2026-11-07；[Issue539](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/539) / [PR540](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/540)。原115行诊断和17条源码信号的BLOCKED结论保留，不把旧检查改写成修复通过；继续原PR，不新开空方案。

## 大白话与实际根因

敌人冻成冰块后正常死亡，原版会在玩家身上播放“冰块碎了”的声音。此前联机只按发声物体找敌人，找的是玩家，所以漏掉这声。即便补上敌人归属，普通非签名敌人随后立即销毁，待发送记录又会被当过期丢掉；客机若在临时敌人音源上播，收到敌人结束消息还会StopAll，和原版持续玩家发射器不同。只补第一个钩子不算完整实现。

本轮保留原声音、原发射器、冻结和伤害规则，不按状态位猜该发声，不延时保活敌人，不硬编码声音时长。签名敌人留体和非签名立即Destroy两支都不缩出原票。

## 基线与实际源码

原诊断topic `7ba4e7be`；自有sparse `etgm-539-freeze-runtime` 正常纳入最新main `5e83d57c`，接续点 `89b99374`。产品 `6dc1f696` 相对接续点三个src38增5删，无新增产品文件；既有音频0xBF/0xC0、80B头、site3和协议151保留，没有新报文字段。原同名site1/2和枪/duck通道不改，不能与218钻头候选直接混装。

- `src/EtgMultiplayerEnemyScriptAudio.cs:44`：安装实际 `GameActorFreezeEffect/<OnEffectApplied>c__AnonStorey0::<>m__1`。唯一原PostEvent同栈追加闭包原actor和site3，直接调用既有PostAuthoredAudio；原字符串/PrimaryPlayer emitter已在栈，不另造wrapper，不改后续ForceDeath/Destroy。
- `src/EtgMultiplayerAuthoredAudioCapture.cs:32`：本地observation保存terminalAtCapture；仅site3/具名碎裂声、捕获当刻真实HealthHaver.IsDead时设置。Current对此记录保原floor、managed owner lease与原emitter lease，不再读销毁后的Unity身体；活着时捕获的旧事件仍沿原current。Copy复用同一个Current，不叠重复判断。
- `src/EtgMultiplayerAuthoredAudioPlayback.cs:437`：该site3/具名事件在客机沿原本端PrimaryPlayer.gameObject播放，其他事件仍owned proxy。原End仍清理proxy，不停止持续玩家上的这声；不保存永活emitter或引入回调/秒数框架。

原生锚：`decompiled/GameActorFreezeEffect.cs:62`闭包，`:64`完全冻结条件，`:67`唯一PostEvent，`:69`/`:73`/`:75`原消失分支；`:37`/`:43`Boss/签名敌人不立即消失。`HealthHaver.cs:290`及`:864`/`:866`证明此真实致死回调时IsDead为真，未用强设HP/冻结制造通过。

## 同名声归属核验

原Blizzbulon C39不改。被动UnityPy只内存读取实际 `enemies_base_001`：CAB `42ab63df5f6567654c12f066d52a9200`，AIActor `-3962327165465052275` 的animationAudioEvents为空；animator `2098363641557355687` 指library `2015904348756860245`，`crack_quick` frame0.eventAudio为同名碎裂声、eventInfo=vfx、triggerEvent=1。该旧producer经clip音频site1/2，不进入本片site3裁定。原字面同名另在MirrorController:128/AdvancedShrineController:193，均非本敌人闭包，不扩全局PostEvent。

这是被动资源/源码证据，不是原生听感或真实声音时长。原#434存活晶体、#537魅惑和#372已验范围不改；不据缺原生证据删除原玩法。

## 验证与当前进度

实现、隔离测试编写、独立命令执行和只读STATIC分开。Tesla独立产品STATIC确认S1真实唯一闭包/同栈/原本机调用和S2终态、lease/floor/emitter及End只清owned proxy，没有新具名阻断。只对原票两个source-STATIC子项负责，不冒运行或听感。

Dewey独立唯一#414/c9be工具，新6dc源码显式SourceDirectory/fresh直接TEMP，Plan→full各一次，389src/63PNG/18refs、exit0、0error73既有warning；PID47228 EXITED/waited/drained/noRetain/scratchDELETED。根分别`etgm539-runtime-plan-c6a616b38a2c4943a0a00499d48930d5`/`etgm539-runtime-full-4d2f8a993f8b4045aaa82743ab37d994`，原JSON主线程回读。后续tests/docs不改src，不重复full；旧17诊断仍原BLOCKED。

最终实际source/fake CLR与只读Cecil已回读，S3有限离线条件成立。当前进度：已勾 3/5（本轮 +3，仅S1/S2 STATIC与S3离线/构建）。原S1/S2/S3/R1/R2五项不扩或缩；此前源码先交时2/5的快照保留，R1/R2本会话不执行。源销毁和事件/End严格序列顺序仍需原生，未用WINDOW，N/T不适用。

首tests9ad集成0e9后，执行前主审发现source变异栈非法、删除整root丢原结果、误打印native0；writer定向2e79集成3bf，pop/ldnull保合法四参、原日志/result保根外scratch、真实exits/异常分类与原运行依赖补齐，旧版未执行不称测试FAIL。首次实际Dewey运行3bf的fresh根`etgm-539-freeze-757899f8994c423dbf66ab9653815915`：四CLR变体compile1，均fake Time缺unscaledTime两CS0117、runtimeNA/killfalse；新Cecilcompile0/run2因baseline exe未生成而FileNotFound、unexpected1/closureIl0，旧Cecil4sites/0fail。原session自然exit1，fatalError=null，compile scratch入口removed，轻量原result/log主线程回读保留。只修fake Time/Pump及编译失败后的Cecil依赖处理，不改6dc产品/旧失败，也不再full。

bf8ad仅fake Time/Pump与Cecil依赖处理集成5f9。第二独立fresh根`etgm-539-freeze-54ab103957a245cd97e218b988791a0e`：四compile0，正向389/1，唯一line77组合断言读actor.gameObject.destroyed；fake Component getter按Unity销毁null判断又造新对象，所以末端读的不是原Destroy目标。其余378旧回归与新检查未异常；native旧4sites/0fail、新5/0/closure45。三针只跑11新case、普通红8/6/2，unexpected0，但含共同正向FAIL，整体仍失败、不勾S3、不称有效完整红绿。原sessionexit1/fatalnull、scratchremoved，原JSON/log回读保。下一修只在用例保存原actor GameObject引用，保持ForceDeath/Destroy期待、不改产品/原fake通用getter，不重跑full。

最终用例修正集成`55e5c10e`，只保存原Destroy目标引用。独立执行fresh根`etgm-539-freeze-dc861a4a254a4ee7b61d97efaa3af69b`，原result.json/status=passed，主线程回读：

| 实际检查 | 结果与范围 |
|---|---|
| 正向真实8份音频产品源＋fake CLR | compile0/run0，389检查/0失败＝378旧回归＋11新case，unexpected0 |
| 去freeze source负控 | compile0/run1，11新case中8条普通断言失败，unexpected0，mutant被检出 |
| 去捕获时终态负控 | compile0/run1，11新case中6条普通断言失败，unexpected0，mutant被检出 |
| 去原玩家发射器负控 | compile0/run1，11新case中1条普通断言失败，unexpected0，mutant被检出 |
| 旧/新增Cecil只读检查 | 旧4sites/0失败；新增5检查/0失败、真实闭包45指令、unexpected0；均compile0/run0 |

三负控不再夹带正向失败；原前两次FAIL和旧17条诊断BLOCKED均不改写。四CLR变体均为正常结束，fatalError=null，compile scratch入口已自清，根仅轻量原JSON/log；再次核scratch不存在、该根EXE无活跃进程，没有重启已结束检查或重复full。

证据边界：真实Harmony实际作用于手写`FreezeDeathClosure`，八份产品源完整编入fake环境；真实游戏闭包仅Cecil被动读IL/绑定候选，未在Unity安装或执行。签名/非签名在fake用vanish参数覆盖两支，真实资源事实独立核，不把fake当原生。Carson独立只读结论为有限接受此离线声明；原115行诊断未改未重跑，其17条BLOCKED不是新runner的当前blocked。实际发收相位、听感/PCM、真实SDK和四端仍未验，未用WINDOW，N/T不适用。

## 交付与清理边界

只正常推原topic并回读open/draft/unmerged，不合PR、不关票、不推main、不发行或部署。未启动/停止游戏Steam或他人进程，不执行Unity/Wwise/游戏方法体，不写正式资源、存档配置、local/.codegraph。新构建/测试用fresh直接TEMP，保轻量原结果，结束核路径/owner/reparse/消费者与实际依赖后清可再生副本；旧freeze-source和所有既有清理拒绝均不续删。

此前有限开放fix类PR复核的零src项包括#414工具、#466明确S0设计、#598已证伪撤回以及本#539诊断。前三者不能为凑源码加无收益产品；本#539是真实欠产品，现补同一原PR，文件数与矩阵规模都不当功能完成率。这不是全部开放PR的零src穷尽结论；最新列表另有#555/556、#560/562、#565/567、#572/573诊断，需要区分同步缺口会话与本适配目标后逐项核，不能声称所有欠账均已清零。

#476第六片已经实际交原PR477：三个src23增9删、真实回执方法提取CLR354/0与两新负控1/4普通红，Cecil94/0、完整编译0错73警告，原0/4未改。writer及产品两新sparse树均核绝对路径/owner/reparse/clean/消费者/实际集成/远端后正常移除，路径不存在；构建与三CLR副本入口自清，轻量原JSON/log保。其六份新API-only请求暂留本轮末核依赖；旧个人恢复九份与所有此前拒绝路径均未续删。与本#539验证分开，不把#476数字移来勾本票。
