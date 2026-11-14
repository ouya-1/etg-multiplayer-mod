# 2026-11-14 玩家反馈八项回归审查

总表 [#916](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/916)。排查基线 `origin/main 1f4a27cf`，正式用户版本 v0.271.0 / wire255 / compat271。独立工作树，只提交新修复 PR；不部署、不发行、不启动游戏。另一会话合旧 PR，主线当前摘要由其维护，本专题不覆盖未提交工作。待推候选正常融合当时最新 main，旧版本不是回退目标。

## 确定发现与边界

| 问题/子票 | 确定源码反例 | 本轮边界 |
|---|---|---|
| 1 幽灵射击 #917 | `GhostShots:99` 读取 `GetButton`，新按 `ConsumedDown=false`，ghost原生分支不进枪输入，意图不产生 | 保缓冲Down/Hold/Up及点击抑制的窄修准备中；不重写原生枪或灰弹 |
| 2 换层拾币 #921 | `Currency:2115/854` 将主机Collected的remove/Gone统一导入Expired；`Income:823`拒不同终态baseline，跨层保留错误状态 | 需保留主机真实终态，不能清账本洗绿；旧#710 r30根因仍未知 |
| 3 左图鉴图标 #922 | `DropInfoPanel:367/625`丢选中sprite，按pickupId借其他玩家活枪/结算缓存；合法同ID不同变形可错图 | 保实际collection+spriteId；fallback `Scoreboard:2605`翻转原生UV也有确定错误，现场未证走该支路 |
| 4 坑死救援 #918 | `Lifecycle:639`清Falling但漏Others，`:641`保存false；救起`:1028`恢复false，`:1042`因非Falling不再处理 | 一行坑收尾恢复Others先于快照；非坑/替换对象快照不变。2秒血量无敌正常，false物理/LOS不等于所有敌人目标null |
| 5 枪龙弹幕 #920 | `Projectiles:1638`负漂移丢坐标却刷新freshness；`:2293`未知终点后允许旧snapshot建有伤害活弹 | 复用#829单向漂移与现有退休账；已结束短命弹不补危险首显。无本次逐弹证据，不宣称反馈唯一归因 |
| 6 墙怪镜头 #919 | `Bosses:1864/2099`跟随恢复嵌在Manual条件；原生DemonWall.OnDestroy只关manual，租约释放漏tracking | 仅已有owned释放分支解耦tracking，不全局夺锁 |
| 7 枪龙BGM #924/#966 | 修前 `EnemyScriptAudioPrefix` 只按 emitter 判宿主；`SwitchToBossMusic` 的 `Stop_MUS_All`+曲目与鼠机甲入场的 3 次 `Stop_MUS_All` 会误入敌人音效通道，可能在0xCF开曲后全局停曲 | 排除重复音乐，保留尚无0xCF接管的巫妖二/三阶段旧敌SFX路由；本轮例外修正未测试。#924现场定因仍 **UNVERIFIABLE**，不盲目周期Stop/重播 |
| 8 Boss重影 #923 | 0x10 body与0x70 intro双绘；Dragun Dummy又有0xAD副本；dummy source=64与shadow bit6共用 | 需就近分清显示所有权，保Gull/Meduzi真正独立替身，不全删intro或按帧号猜source |

四专域只读审查已完成，覆盖各入口/网络/原生副作用/缓存及清理，并读相关完整票评论；不是逐行审完整仓库或全量功能验收。实施、命令执行、独立静态核验分开；源码反例不等于本次玩家会话实机归因。旧#65只验主机墙几何与客机最多256个复制体存在/看见，不比同id双端坐标/安全空隙；旧#91只在主机端以距离粗判tracking，旧#413 A3缺Others/真实接弹，原PASS及失败均保留、不继承为本次PASS。

## 基线与检查入口

Gitea开放功能票84（2页）、PR32（1页）、里程碑3（1页）和main最新10提交已读。#65/#91/#242/#413/#466/#469/#473/#481/#487/#501/#710/#830/#837正文及全部评论分页读取。PS7/Python启动成立；pwsh内Git被隔离守卫拒，用户授权本轮仅Git例外直接执行后，核自有分支/1f4a27cf和src无改动成立，不把原拒绝命令改写通过。

现役私有构建 **PlanOnly** 实际通过466源/63PNG/18引用，compiler `ran=false`，不是完整编译。工具根为原仓库，明确 `SourceDirectory=<本树/src>`；输出 `%TEMP%/etgm916-plan-baseline-20261114/result.json`，仅保轻量结果，compile scratch由工具核路径/重解析点/进程后清除。原工具HEAD已由另一会话推进，产品sourceHead仍1f4a27cf。

## 交付进度

[首批#917/#918/#919离线交付](player-eight-first-fixes-20261114.md)已PR925合入；幽灵受控切片12/0、坑/镜头13/0及旧入口/负控按预期，完整467源编译0/100警告。[第二批#920/#921/#922/#923/#926](player-eight-second-fixes-20261114.md)已冻结compat276，币116/0、敌弹29/0、开场48/0、音乐缓存5/0及图标方法切片通过，完整467源编译0/100警告、角标42/0；PR927已通过真实祖先组合经原707合mainb6b1e24c/280，相应离线/编译及限定核完成；五实现子票按授权行政关、实机条件不补，部分资源/完整生命周期与缺证保留。

第三批 #951/#955/#966 同在 PR953：图鉴异常纹理释放（30/0）、Boss开场替身归属（7/0，原48项合同0失败）、原音乐过滤候选（428/0，撤修复则5条如实FAIL）；原完整482源/63PNG/18引用编译0错误/101警告，与基线持平。本轮从 `976bd316` 补巫妖路由例外及两条用例，未编译/测试，不继承原结果为本轮通过。#924 真实BGM现场定因仍 UNVERIFIABLE。原玩家条件均不补勾。

当前进度：已勾 0/8（本轮 +0）。子票原玩家验收均未勾。修复与离线结果按各票更新；没有实机、Steam/异地四人、正常流程、像素或同Tick证据。未使用WINDOW，不倒填N/T。总表不随子PR行政合关。正式0.271.0保持原状。

本次积压整合补正Boss以真实source身份去重（8/0、旧源真FAIL），图标合并后31/0；音乐保两Lich旧转发后430/0，新两例对旧源2/2真FAIL。最终完整483源/103警告/0错误；#951/#955/#966各0/2（+0）按用户授权合关，#916/#924保open、现场定因缺证不变。

## #966 音乐通道专题（2026-11-14）

修前 `EnemyScriptAudioPrefix` 装在全局 `AkSoundEngine.PostEvent(string,GameObject)` 上，只按 emitter 能否解析到 `AIActor` 判宿主，没有事件名过滤。原生两处音乐恰好就发在 Boss 自己的 gameObject 上，因此进入敌人 SFX 通道并下发客机：

- `SwitchToBossMusic` 的 `Stop_MUS_All` + 选中曲目（`decompiled/DungeonFloorMusicController.cs:185-186`，emitter 即 `source`）。
- `MetalGearRatIntroDoer.MusicStopperCR` 连发 3 次 `Stop_MUS_All`（`decompiled/MetalGearRatIntroDoer.cs:70`）。

客机在 0xCF 开曲之后再吃一次全局 `Stop_MUS_All`，而 0xCF 幂等判据只比 playing/track/direct，同一状态不会重放 ⇒ 整场战斗静音。`Stop_MUS_All` 在 `SFX.bnk` 里是 `MaxAttenuation=0` 的全局 2D 事件，作用于整条 Music 总线。

声库口径纠正：随游戏的 `SoundbanksInfo.xml` 中，SFX 的 `IncludedEvents` 为 **1196 项，其中81项匹配原音乐命名判据**。旧3166/95混入其他Wwise对象，不能作为事件覆盖数；`SFX.txt` 中无 `Play_` 的 `MUS_Lich_Phase_02` 属于 In Memory Audio，`VOL_MUS` 属于 Game Parameter。它们也不能充当真实PostEvent事件验收。`mushroom`、`Gun_Musical`、`Samus_*` 均不匹配过滤前缀；声库有混合大小写的 `Play_Mus_State_Reset`，比较仍忽略大小写。

已核原生正常Boss音乐调用，最小例外仅两条：`MegalichIntroDoer.EndIntro`（`:76`）直接发 `Play_MUS_lich_phase_02`，`InfinilichIntroDoer.EndIntro`（`:92`）直接发 `Play_MUS_Lich_Phase_03`。0xCF没有这两个钩子；过滤中按完整事件名保留既有敌人SFX捕获，不新增协议或BossMusic抽象。其它既有音乐排除保持，普通敌人SFX仍按原宿主合同捕获。

其它已知调用核对：枪龙二阶段走已接管的 `SwitchToDragunTwo`；拳击鼠正常Init及阶段切曲走 `SwitchToBossMusic`，其无Minimap的直接播放分支位于独立小玩法对象；`LichDeathController` 的过渡曲发在GameManager对象上，不属于本次已联网敌人捕获回归。直升机的 `Play/Stop_State_Volume_Lower_01` 不匹配本次过滤，行为保持。未发现需要追加的第三条已联网Boss直接曲目例外；资源动态事件和剩余专道缺口仍由父#924/#916跟踪，不宣称全部音乐已由0xCF接管。

原候选回归 `tests/test_authored_audio_capture.ps1 -Journal -Transport -Playback` 的428/0、撤修复后5条FAIL及普通SFX对照PASS保留。本轮把无 `Play_` 的音频对象用例改为真实 `Play_MUS_Boss_Theme_Beholster` 排除用例，并新增两条原生Lich事件名经真实prefix保持单条capture和原事件名的用例；未编译/执行，交独立核验与执行者。夹具仍只判捕获，不证明0xCF接管、网络/Wwise发声或阶段切曲实机通过。

#966 当前进度：已勾 0/2（本轮 +0）。按用户口径，主控合入后可行政关实现票，注明源码已合入、实机未验；保留未满足条件及父#924/#916中的专道缺口，不把行政关闭记为条件全部成立。本轮未实机、未使用WINDOW、不部署、不发行。
