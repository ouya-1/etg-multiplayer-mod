# 2026-11-14 玩家反馈八项回归审查

总表 [#916](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/916)。排查基线 `origin/main 1f4a27cf`，正式用户版本 v0.271.0 / wire255 / compat271。独立工作树，只提交新修复 PR；不部署、不发行、不启动游戏。另一会话合旧 PR，主线当前摘要由其维护，本专题不覆盖未提交工作。待推候选正常融合当时最新 main，旧版本不是回退目标。

## 2026-11-20 图标材质归属限定修复

基线 `b36e61bd`，隔离分支 `fix/settlement-icon-material-916-20261120`。产品只改 `NormalizeSettlementIconMaterial`：正常 clean 分支从 `sharedMaterial` 读取图集，不先取得会实例化的 `material`；fallback 仍取得自有 `material`，登记到现有 `settlementIconDisplayMaterial`，替换时回收旧实例，重复处理同一实例不自毁。现有 `ClearSettlementIconCache` 负责最终释放，无新增释放入口或协议变化。下文旧材质P2记录属于当时的审查基线，保留其历史结论。

沿用 `test_dropinfo_icon_identity.ps1` 和 `SettlementIconRenderFakes.cs.txt`，归一化调用由原先替换掉改为实际执行；提取当前产品的归一化、渲染、缓存清理及既有图标身份/UV方法。Unity材质按共享资源与renderer自有实例建边界桩，换图模拟tk2d重新绑定definition材质，销毁只标记，不执行Unity原生体。

| 实际执行 | 结果与限制 |
|---|---|
| 当前源码 | C#5编译exit0；64项通过，覆盖clean换图/重复处理、fallback自有实例及颜色/浮点属性、两方向切换、真实缓存清理方法、原身份/UV与渲染异常纹理释放。 |
| 同夹具抽取 `b36e61bd` Scoreboard | 编译exit0、test1，第二项 `clean render never instantiates source` 如实失败；不是编译或基础设施失败。 |
| 四个变异 | `InstantiateSource`、`SharedFallback`、`UntrackedFallback`、`MissingRetirement` 均编译exit0/test1，分别命中source实例化、共享fallback、fallback未登记、换图未退休断言。 |

复跑入口：`pwsh -NoProfile -File tests/test_dropinfo_icon_identity.ps1 -OutputDirectory <全新独占TEMP目录>`；真实基线追加 `-ScoreboardRevision b36e61bd`，负控分别追加 `-Mutation <上述名称>`。入口记录 `compile.log/test.log/result.json`，失败保持非零退出，不以预期失败伪装产品通过。

作者本轮六份证据位于 `C:/Users/admin/AppData/Local/Temp/etg-916-material-checks-20261120-{baseline,candidate,InstantiateSource,SharedFallback,UntrackedFallback,MissingRetirement}/`。随后独立执行同六种模式：当前64项通过，基线及变体分别在第2/2/9/11/5项命中指定失败，不声称负控跑完64项；静态限定接受。证据见[本轮索引](evidence-open-review-20261120/verification.md)。组合完整544源0错102警告。生成CS/EXE已由入口删除；未做Unity内存/像素、网络或实机测试，未用WINDOW、未部署。

父#916保持open，**当前进度：已勾 0/8（本轮 +0）**。本窄修不代八项玩家验收，不关闭#924或更改旧FAIL/缺证。

## 当前源码复核（Claude会话0aaa869b）

用户本轮要求核查会话`0aaa869b-8ba6-40d4-959f-444aa70eb343`此前处理是否正确。审查基线为已合PR968的main `ac791695`（源码0.281.0），读取会话原文、原提交、相关完整票面/评论、当前产品与原库`decompiled`。五个独立只读子范围与主控对照，未修改产品、运行测试或实机；上轮通过数只作已有证据，不冒本轮重跑。下列行号均固定于该基线。

结论：八反馈中六项窄修（幽灵、金币、错图、坑救援、敌弹、墙镜头）有源码依据；BGM和Boss开场原提交各有确定错误，已在PR968纠正。另有当前遗留的Meduzi音频接线和图标材质生命周期缺口，不能以行政关票或离线通过概括为全正确。

| 问题/子票 | 原生依据与当前修复 | 核查结论与限制 |
|---|---|---|
| 1 幽灵射击 #917 | `decompiled/BraveInput.cs:75/1019`新Down未消费，GetButton需ConsumedDown且Held；`PlayerController.cs:8086`幽灵提前返回。当前`src/EtgMultiplayerGhostShots.cs:98`按Up/Down/Hold消费 | 原缺陷及修法成立。原生多条缓冲/UI更新顺序未实测，不能只凭单记录桩推全输入正确 |
| 2 换层拾币 #921 | `CurrencyPickup.cs:126/167`区分META与钱包；原客机把Collected记成Expired，换层保账后与baseline冲突。当前`Currency.cs:279/848/2102/2803`保真终态并持续恢复 | 窄修成立；cut、namespace、累计差额去重保持。#710 r30及玩家现场全部换层问题仍未唯一归因 |
| 3 左图鉴 #922/#951 | `Gun.cs:1032`变形改sprite而不改PickupObjectId；当前`DropInfoPanel.cs:418/735`按实际资源对取图。`tk2dSpriteGeomGen.cs:195`直接插值UV，当前fallback用vMin | 资源身份/UV及异常RT释放修法成立。材质实例遗失是更早已有的另一缺口，见下文；Unity像素/GPU未验 |
| 4 坑死救援 #918 | `PlayerController.cs:6249`坠落关两种碰撞，`GameActor.cs:784`RecoverFromFall不恢复碰撞；当前`Lifecycle.cs:1055`先补Others再保存保护快照 | 修法成立；现`GhostForm.cs:144`坑伤后网络幽灵还会提前结束协程，不能指望原生后段补救。穿弹/LOS不等于所有敌人目标为空或永久HealthHaver无敌 |
| 5 枪龙弹幕 #920 | `Projectiles.cs:1639`保合法负drift历史，`:2294`未知可靠终点也退休；创建/出生组均拒退休id，换层清表前有信封楼层门 | 两条窄修成立，不证明现场所有错位已解。`DraGunNegativeSpace2.cs:182`本就会随机补中心弹；75ms缓冲对应位移不等于双端总误差上限 |
| 6 墙怪镜头 #919 | `DemonWallController.cs:68/224`销毁只关Manual；`CameraController.cs:499/729/734`Tracking独立。当前`Bosses.cs:1887/2120`在原租约所有权内分别恢复 | 修法成立，不全局夺镜头；真实死后移动镜头仍未验 |
| 7 BGM #924/#926/#966 | #926只在原生调用不抛异常后记applied，正确；原#966会误吞`MegalichIntroDoer.cs:76`/`InfinilichIntroDoer.cs:92`直接阶段曲，0xCF没有对应钩子 | 原过滤不完整，PR968已保两Lich旧路由。捕获双路属实，不证明玩家那局整场静音；Meduzi“重复下发”判断被反驳，见下文 |
| 8 开场重影 #923/#955 | 本体/子件与0x70重复所有权、dummy/shadow位复用成立；原#955比较`IntroDummy[0]/#0`，实际`BossChildPath`只存`IntroDummy[0]/` | 原客户端去重不命中，PR968改按真实source身份，旧源已触发负控。Dragun优先原生IntroDummy正确；其它未知独立dummy仍保资源歧义partial |

### 当前遗留缺口与原会话结论更正

1. **Meduzi site4源解析分支不可达（P2，未修）。** `src/EtgMultiplayerAuthoredAudioCapture.cs:963`对site4只cast为AudioAnimatorListener并立即return，`:968`的AIBulletBank/GenericIntroDoer分支永远不执行。三者的原生继承不同（`decompiled/AIBulletBank.cs:7`、`GenericIntroDoer.cs:8`、`AudioAnimatorListener.cs:3`）。`MeduziAudio.cs:16/27/69/84`正常安装的入场/开火替换因owner空不能进journal（Capture`:755`），Transport`:213`又只消费journal；观察日志增长不等于下发。原生入场事件在GenericIntroDoer`:229/360`、开火事件在AIBulletBank`:374/378/470`。仅这条替换链缺传，不声称全部Meduzi音效消失。
2. **Meduzi音乐postfix是主机重复调用，不是额外客机下发。** `MeduziAudio.cs:41/42`传入的source对象是DungeonFloorMusicController；`PostAuthoredAudio`在Capture`:909`确实调用本机PostEvent，随后`:1035`类型门拒绝该source；播放深度还阻止通用prefix补捕获。原会话“只上传、不本地播放”和“0xCF外重复下发”均不成立。原生`DungeonFloorMusicController.cs:185`已调用一次Stop/Play，postfix再调用一次；可听重启未验，不能归为枪龙现场根因。
3. **图标材质实例生命周期缺口（P2，未修，早于本会话）。** `Scoreboard.cs:2479`读取Renderer.material取得实例，`:2490`替换为clean；只保留并销毁clean，先前source实例无人持有/释放。原生`tk2dClippedSprite.cs:279`换图重新绑definition材质，下一次归一化再次实例化；`:118`销毁仅清mesh。按Unity Renderer.material的实例所有权语义，正常换图会遗失材质；尚未量测Unity内存。现图标测试在`test_dropinfo_icon_identity.ps1:23`替换了归一化调用，31/0不覆盖该缺口。#922身份修复、#951异常RT修复仍成立，不将它们误记为引入者。
4. **BGM证据口径需收窄。** 声库XML实际SFX IncludedEvents为1196，其中81条命中过滤命名；原3166/95混入音频对象/参数，已更正。MaxAttenuation=0本身不说明Wwise停止动作的对象/总线作用域；现源码与捕获桩能证双路，不证明“必然整场静音”或现场因果。#926也只处理抛异常，不检测原生PostEvent返回无效playingId或实际发声。#962两条候选本来已被序号门、loading保pending推翻，没有修复。

本轮关联#916仍`当前进度：已勾 0/8（本轮 +0）`，#924仍0/2/UNVERIFIABLE；相关子票保原关闭状态与原验收。未用WINDOW，无N/T；无新测试生成物，不重试此前清理拒绝。以下原批次结果保留来源，不能用本次静态复核改写旧FAIL或补实机勾选。

本轮API临时请求/辅助脚本位于`%TEMP%/etgm-session-review-0aaa869b`；删除命令被自动审批以`blocked by policy`拒绝，未提供具体原因。保留这些文件并记清理BLOCKED，不换方式重试；不含凭据。

## 基线与检查入口

Gitea开放功能票84（2页）、PR32（1页）、里程碑3（1页）和main最新10提交已读。#65/#91/#242/#413/#466/#469/#473/#481/#487/#501/#710/#830/#837正文及全部评论分页读取。PS7/Python启动成立；pwsh内Git被隔离守卫拒，用户授权本轮仅Git例外直接执行后，核自有分支/1f4a27cf和src无改动成立，不把原拒绝命令改写通过。

现役私有构建 **PlanOnly** 实际通过466源/63PNG/18引用，compiler `ran=false`，不是完整编译。工具根为原仓库，明确 `SourceDirectory=<本树/src>`；输出 `%TEMP%/etgm916-plan-baseline-20261114/result.json`，仅保轻量结果，compile scratch由工具核路径/重解析点/进程后清除。原工具HEAD已由另一会话推进，产品sourceHead仍1f4a27cf。

## 交付进度

[首批#917/#918/#919离线交付](player-eight-first-fixes-20261114.md)已PR925合入；幽灵受控切片12/0、坑/镜头13/0及旧入口/负控按预期，完整467源编译0/100警告。[第二批#920/#921/#922/#923/#926](player-eight-second-fixes-20261114.md)已冻结compat276，币116/0、敌弹29/0、开场48/0、音乐缓存5/0及图标方法切片通过，完整467源编译0/100警告、角标42/0；PR927已通过真实祖先组合经原707合mainb6b1e24c/280，相应离线/编译及限定核完成；五实现子票按授权行政关、实机条件不补，部分资源/完整生命周期与缺证保留。

第三批 #951/#955/#966 同在 PR953：图鉴异常纹理释放（30/0）、原Boss开场归属（7/0，原48项合同0失败）、原音乐过滤候选（428/0，撤修复则5条如实FAIL）；原完整482源/63PNG/18引用编译0错误/101警告。7/0漏真实路径、428/0漏Lich阶段，不作为正确性终结；后续修正与最终组合检查见下一段。#924现场定因仍UNVERIFIABLE，原玩家条件均不补勾。

当前进度：已勾 0/8（本轮 +0）。子票原玩家验收均未勾。修复与离线结果按各票更新；没有实机、Steam/异地四人、正常流程、像素或同Tick证据。未使用WINDOW，不倒填N/T。总表不随子PR行政合关。正式0.271.0保持原状。

本次积压整合补正Boss以真实source身份去重（8/0、旧源真FAIL），图标合并后31/0；音乐保两Lich旧转发后430/0，新两例对旧源2/2真FAIL。最终完整483源/103警告/0错误；#951/#955/#966各0/2（+0）按用户授权合关，#916/#924保open、现场定因缺证不变。

## #966 音乐通道专题（2026-11-14）

修前 `EnemyScriptAudioPrefix` 装在全局 `AkSoundEngine.PostEvent(string,GameObject)` 上，只按 emitter 能否解析到 `AIActor` 判宿主，没有事件名过滤。原生两处音乐恰好就发在 Boss 自己的 gameObject 上，因此进入敌人 SFX 通道并下发客机：

- `SwitchToBossMusic` 的 `Stop_MUS_All` + 选中曲目（`decompiled/DungeonFloorMusicController.cs:185-186`，emitter 即 `source`）。
- `MetalGearRatIntroDoer.MusicStopperCR` 连发 3 次 `Stop_MUS_All`（`decompiled/MetalGearRatIntroDoer.cs:70`）。

原会话由“0xCF开曲后再收到Stop_MUS_All、同状态不重放”推断“必然整场静音”，并由MaxAttenuation=0推断作用于整条Music总线。**本轮撤回该证据外推**：现有反编译和捕获桩能证重复通道；XML没有给出停止动作的对象/总线作用域，不能据此证明整场静音或用户现场因果。#924继续UNVERIFIABLE。

声库口径纠正：随游戏的 `SoundbanksInfo.xml` 中，SFX 的 `IncludedEvents` 为 **1196 项，其中81项匹配原音乐命名判据**。旧3166/95混入其他Wwise对象，不能作为事件覆盖数；`SFX.txt` 中无 `Play_` 的 `MUS_Lich_Phase_02` 属于 In Memory Audio，`VOL_MUS` 属于 Game Parameter。它们也不能充当真实PostEvent事件验收。`mushroom`、`Gun_Musical`、`Samus_*` 均不匹配过滤前缀；声库有混合大小写的 `Play_Mus_State_Reset`，比较仍忽略大小写。

已核原生正常Boss音乐调用，最小例外仅两条：`MegalichIntroDoer.EndIntro`（`:76`）直接发 `Play_MUS_lich_phase_02`，`InfinilichIntroDoer.EndIntro`（`:92`）直接发 `Play_MUS_Lich_Phase_03`。0xCF没有这两个钩子；过滤中按完整事件名保留既有敌人SFX捕获，不新增协议或BossMusic抽象。其它既有音乐排除保持，普通敌人SFX仍按原宿主合同捕获。

其它已知调用核对：枪龙二阶段走已接管的 `SwitchToDragunTwo`；拳击鼠正常Init及阶段切曲走 `SwitchToBossMusic`，其无Minimap的直接播放分支位于独立小玩法对象；`LichDeathController` 的过渡曲发在GameManager对象上，不属于本次已联网敌人捕获回归。直升机的 `Play/Stop_State_Volume_Lower_01` 不匹配本次过滤，行为保持。未发现需要追加的第三条已联网Boss直接曲目例外；资源动态事件和剩余专道缺口仍由父#924/#916跟踪，不宣称全部音乐已由0xCF接管。

原候选428/0、撤修复后5条FAIL及普通SFX对照PASS保留。后续PR968整合时将无Play_音频对象用例改为真实Beholster事件，补两Lich真实prefix用例；最终430/0、旧源新两例2/2 FAIL及完整编译已由独立执行者完成。本次纯源码复核没有重跑这些检查。夹具仍不证明0xCF接管、网络/Wwise发声或阶段切曲实机通过。

#966 当前进度：已勾 0/2（本轮 +0）。源码已由PR968合入并按用户口径行政关闭；实机未验，未满足条件及父#924/#916专道缺口保留，不将关闭记为全部成立。本次仅复核，未用WINDOW、未部署发行。
