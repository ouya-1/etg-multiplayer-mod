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

实际source/fake CLR与只读Cecil待独立收回；没有完整S3结果前不勾。当前进度：已勾 2/5（本轮 +2，仅S1/S2 STATIC）。原S1/S2/S3/R1/R2五项不扩或缩；R1/R2本会话不执行。源销毁和事件/End严格序列顺序仍需原生，未用WINDOW，N/T不适用。

## 交付与清理边界

只正常推原topic并回读open/draft/unmerged，不合PR、不关票、不推main、不发行或部署。未启动/停止游戏Steam或他人进程，不执行Unity/Wwise/游戏方法体，不写正式资源、存档配置、local/.codegraph。新构建/测试用fresh直接TEMP，保轻量原结果，结束核路径/owner/reparse/消费者与实际依赖后清可再生副本；旧freeze-source和所有既有清理拒绝均不续删。

复核此前开放fix类PR时，零src项包括#414工具、#466明确S0设计、#598已证伪撤回以及本#539诊断。前三者不能为凑源码加无收益产品；本#539是真实欠产品，现补同一原PR，文件数与矩阵规模都不当功能完成率。

#476第六片已经实际交原PR477：三个src23增9删、真实回执方法提取CLR354/0与两新负控1/4普通红，Cecil94/0、完整编译0错73警告，原0/4未改。writer及产品两新sparse树均核绝对路径/owner/reparse/clean/消费者/实际集成/远端后正常移除，路径不存在；构建与三CLR副本入口自清，轻量原JSON/log保。其六份新API-only请求暂留本轮末核依赖；旧个人恢复九份与所有此前拒绝路径均未续删。与本#539验证分开，不把#476数字移来勾本票。
