# 开放票独立只读审查

审查跨至北京时间2026-11-20。基线 `b36e61bd0af10650146a6e18dc47d50c5f7a239a`，仓库为 `C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod`。启动已核 cwd、HEAD、PowerShell 7.6.5，所有 PowerShell 调用 login=false；父游戏 AGENTS 不存在。已读仓库 AGENTS、NEXT_GOAL、PROJECT_STATUS。

只审原指定16票及追加 #598。原16票快照的评论数合计472，逐票均与 issue.comments 相符；输入为本目录 N.json/N.md。按验收条款、相关历史评论、现役专题、当前源码及具名反编译入口定向核查，不声称逐字通读全仓或所有反编译文件。CodeGraph 先定位，但索引有30新增、102修改、3删除待同步，所有现状结论回到源码确认；未重建索引。

本轮未编辑主仓、提交、更新票面、构建、运行测试或游戏。为保持只读，未 fetch；`git ls-remote origin refs/heads/main` 与本地 HEAD、已有 origin/main 一致。唯一新增文件为本报告。已有工作区差异未动，#509/#491由主流程隔离树处理。本轮未用 WINDOW，N/T 不适用；历史离线和实机结果均只是引用。

## 优先结论：#928 / #942 可关闭

两票都是限定源码／离线审查任务，当前清单分别4/4、2/2。现役专题明确覆盖已独立复核、确证项已交付，且用户已要求停止扩审。未找到仍待实现的已确认审计子项。C3 正常中途停播仍缺具名正常触发证据，属于审计已登记的缺证，不应据此无限延长这两张审计票；不改写原缺证，更不认定全部玩家可见效果通过。

建议关票措辞：源码审查及确证子项交付已完成，相关实现已进入 main；实机未验，原失败、C3未证候选及更广产品验收保留。#928保4/4、#942保2/2，本轮+0。票内旧的“2/4／0/2、保持开放”标明历史阶段，不删除旧记录。

| 已入基线的 PR | 合入证据及意义 |
|---|---|
| #968 | Gitea `merged=true`，合入 `43ce3f1f`；整合原947/952/953/956/957/958/959/961/964。其中952/957/958分别对应稳态色、Keybullet、Status/Form稳态恢复；原PR行政关闭不伪填其平台merged标记。 |
| #1230 / #1231 | main历史 `23dbb2c7` / `ecb075b8`：状态与子动画、Meduzi交接；普通枪姿态与挂点。 |
| #1234 / #1235 / #1237 / #1239 / #1242 | main历史 `95ed3e41` / `4031f122` / `ae84f557` / `4316915e` / `79b20e57`：死亡时序、Met/Spectre、碎片清场、根/D2冻结与双枪、采样分配。 |
| #1243 / #1250 | main历史 `0e0c4590` / `71d3e509`：最后明确待交的Fusebomb/Meduzi音频及Tarnisher咬空冻结速率已交。 |
| #1245 / #1249 / #1253 / #1254 / #1255 | 鼠王格栅、直升机爆炸、过去死亡爆炸、高级龙光斑及专用帧成本均有main合入历史；最后三笔为 `ce6de01b` / `58db605a` / `7cfcc21c`。 |

当前源码抽核：`src/EtgMultiplayerEnemyStatus.cs:29` 每秒刷新、`:122` 读取 CurrentOverrideColor、`:431` 回落曲线；`src/EtgMultiplayerEnemyForm.cs:26` 形态刷新；`src/EtgMultiplayerEnemyFormKeybullet.cs:153` 影子绑定与`:169`实际剪辑进度；`src/EtgMultiplayerAuthoredAudioCapture.cs:961` 的site4已分别解析Listener/Bank/Intro。对应原生 `decompiled/AIAnimator.cs:271` 速率递归、`:302` 剪辑进度、`decompiled/HealthHaver.cs:1073` Flash链。完整审计交付依据为 `docs/current/enemy-animation-audit-20261114.md:11`、`:90` 及状态后续专题；这些已有离线结果本轮未重跑。

## 逐票结果

“保留开放”针对各总表或原反馈尚未满足的范围，不是要求本轮补跑实机，也不重开已行政关闭的实现子票。无固定清单的宽范围票不编造分母。

| Issue | 可关闭性 | 已有实现／合入与真实剩余判据 |
|---|---|---|
| #942 | **可关，2/2** | 候选反驳分类及确证项交付均已完成，PR968、1230/1231/1235/1239/1243/1250等已在main。C3无具名中途停播写者保留缺证，不再当确证待修。 |
| #928 | **可关，4/4** | 限定身体、武器、专用/通用子动画、死亡/状态链的审查交付完成；上表PR已入基线。不能由此关闭#332或推导像素、同tick、全游戏审查通过。 |
| #924 | **不建议关，0/2，UNVERIFIABLE** | 枪龙二阶段0xCF直切已存在；失败写成功缓存已修；音乐/SFX双路过滤及两Lich例外已修，PR927内容、PR968已入main。缺的是本次玩家BGM消失的主机事件→传输→客机播放/停止因果及原反馈持续正确证据，不能再报“未实现枪龙BGM”。未发现有把握的新BGM产品小修。 |
| #916 | **保留，0/8** | PR925、PR927内容经PR707、PR968及后续PR1243已有源码修复。旧Meduzi site4漏传/额外音乐调用已被后续修掉，不能继续报当前缺陷；仍有#924现场未知、#923未绑定资源的歧义/完整生命周期未收口及八项原玩家条件缺证。另有仍在的图标材质生命周期缺陷，见下节。 |
| #332 | **保留，8/33** | PR641内容已在main，后续鼠王格栅、直升机、过去爆炸和高级龙光斑PR已合；不是仍全缺这些产品通道。剩25条整族判据及intro/combat/transition/death/end各适用表现未整体闭合；如幼龙离房换层/四人、Past时序与完整结局的原缺证仍在。不能用单个光斑/爆炸修复补整族勾选。旧#436主1客0保留为修前失败，当前Scoreboard已经传冻结首领总数，不再报缺字段。 |
| #373 | **保留，0/22** | 通用敌弹0x30/0x31、玩家特殊运动采样已有；钻头选敌/爆炸等有PR1070/1105增量，PR1114补链电选敌。22条半径/间距/相位/数量/寿命及特殊组件副作用、链锤/批量绘制性能未统一收口。黑洞仍需闭合disabled副本、持续伤害来源、主机吸力/吞弹；不能仅放宽aiActor.enabled就认全修。 |
| #374 | **保留，0/2；有源码缺口** | PR1080蓄力口焰、PR1114持续口焰已合，不能重做。原#219的枪灯实际强度/枪触发屏幕效果消费未闭合；原#233的Mask对白挂点、友情阶段和切枪清除未找到现役对应通道。原生是Gun.HandleChargeIntensity及TalkingGunModifier；远端gun呈现/子件通道并不等价于运行该逻辑。 |
| #375 | **保留，0/3；主要差证据** | 三来源统一枚举已在main `28984a40`，后续双端四来源取证 `ec005ae1`；当前PickupSources仍区分内容、真实展示sprite及候选身份。不是漏实现子级Gun/台子/货位。最后评论明确只缺#294双端货币排除/吸取回归、#295/#296双端离开/售罄清理及双端V切换；已有单进程证据和旧#239 FAIL不改写。 |
| #376 | **保留，2/7** | #287/#328原接受保留。#297/#298等已有DTO/runner/实现，不能说文件尚不存在；仍缺五层超时、房间回卷、Boss恢复、epoch2四端收敛、专房集结等未勾范围的最终收口。旧BossRestore runner仍含哈希入口，未运行；OFFLINE_FAST等当前未跟踪工作不是已合交付。 |
| #377 | **保留，0/15** | PR385/386、698以及近期1237/1242/1255已有局部分配/引用修复。专题明确长局/第五层GC、非GC残差、堆根/碎片尚未归因；引用释放后约103ms暂停仍存在。离线少分配不等于整票帧时收益，不重启已停止的#695追测。 |
| #4 | **保留** | 总目标仍覆盖机制、路线、Boss/NPC、经济、恢复、音画和性能。近期PR1257发行及1271等增量不能替代#6/#10/#13/#14/#15和各专题剩余范围；不按合PR数/关票数计算完成率。 |
| #6 | **保留** | Combat命中请求/ACK、世界裁决与原生爆炸等已有，PR1105等是有效增量。仍需逐机制闭合原生生产者/归属、投递去重、取消恢复、实际副作用与终态。具体待核：原ShaderProjModifier写HasBeenGlittered、原AIActor Boss死亡读该位，当前32B QueueEnemyHit及src未见该效果状态的上行闭环；不凭缺字段宣称现场已FAIL，也不改原成就条件。 |
| #10 | **保留** | PR1093 Ox、1102医生旁观、1103商店、1129鼠戒、1147及1160 Winchester等已交。当前专题及恢复源仍缺Lost本人领奖阶段、Synergrace已付款/选定物/箱终态、医生本人实际完成/机器人赠物的同层新进程恢复。旁观sprite与个人奖励来源恢复不能代本人服务FSM恢复；商店原0/4保留。 |
| #13 | **保留；有明确未覆盖拥有者** | SourceItem为空不再等于不支持：当前TryResolveSourceLessOrbitalOwner已覆盖processor与BabyGoodMimic来源，PR641内容也含幼龙接管。Companions仍只枚举orbital/companions支持集，PlayerOrbitalFollower在trailOrbitals，未知创建者/裸召唤物仍跳过；Past专场移动followers不等于一般生命周期同步。全音频、粒子/复合表现、特殊路线与换层恢复未整体收口。 |
| #14 | **保留；分母仍未知** | 现有机制目录工具与历史专题已交付，但合同明确partial=true、denominatorKnown=false、notCompletion=true。近期src继续增长且源码声明/资源/owner/变体/原生副作用与证据层级尚未形成完整映射；旧627/792候选、83项或文件数均不作当前分母。不要求先穷尽全游戏才继续实现。 |
| #15 | **保留；完整终验缺证** | 现有four_player、原生/路线专项runner与历史双端窗口存在，PR698等工具增量也已合。主线、Abbey、BossRush、隐藏/特殊路线、故障恢复、正常流程与默认后端性能的完整矩阵仍未齐；同机双端、同机四端、真实Steam、异地四端必须分别结算。发行/编译/源码审计不代这张终验票，本轮不排实机。 |
| #598（追加） | **支持撤误报行政关，保0/3** | 当前没有全局GetTotalCurse替换，也没有神龛相关调用点的个人/团队getter替换。原个人化补丁已撤；PR600回读closed、merged=false，不能称修复已合。正常网络神龛交互的REFUTED结论成立，无需产品防护，详见末节。 |

## #924 / #916：避免沿用旧缺陷

- `src/EtgMultiplayerBossMusic.cs:61` 安装SwitchToDragunTwo postfix，`:209`客机调用同一原生方法；`decompiled/DungeonFloorMusicController.cs:164`为原实现。不能再补一次二阶段钩子。
- `src/EtgMultiplayerBossMusic.cs:181`等待pending/session/loading，`:232`仅在try正常完成后记录hasApplied，finally只释放applying。PR927的异常缓存修复仍在；它不证明Wwise实际发声或有效playingId。
- `src/EtgMultiplayerEnemyScriptAudio.cs:208`音乐过滤保留两条Lich阶段曲，`:221`在入journal前过滤。PR968已纠正早期过宽过滤。不能把MaxAttenuation=0直接解释为全总线停止，也不能据捕获桩定玩家现场根因。
- `src/EtgMultiplayerAuthoredAudioCapture.cs:961`现site4分别解析AudioAnimatorListener、AIBulletBank、GenericIntroDoer；`src/EtgMultiplayerMeduziAudio.cs`已无旧MeduziBossMusicPostfix重复本机播放接线，PR1243交付可从历史与当前源交叉确认。
- Gitea精确状态：PR927、PR641均为closed/merged=false，但其head分别`90e68ceb`、`b95c7e99`，均经`git merge-base --is-ancestor`确认在本次HEAD内。PR927内容经PR707组合；PR641内容早已纳入main。报告中的“内容已入main”不得改写成原PR平台merged=true。

## 有把握的小修，仅报告

**#916范围的图标材质实例遗失仍在。** `src/EtgMultiplayerScoreboard.cs:2479`的NormalizeSettlementIconMaterial在`:2487`读取renderer.material，生成/取得实例；`:2498`又换成clean，只登记并销毁clean。`decompiled/tk2dClippedSprite.cs:279`换sprite会重新绑定definition材质，下一轮归一化可再次生成并遗失source实例。这是正常换图的实际路径，不是罕见竞态；尚无本轮Unity内存量测，不能声称卡顿根因。

建议最小修法：正常clean分支只读sharedMaterial的纹理；只有确需就地修改的fallback才取得并登记自有实例，沿既有释放点回收。不能无条件把material改sharedMaterial后继续执行fallback SetColor/SetFloat，否则会污染共享材质。本轮未改代码；原#922身份/UV与#951异常纹理修复仍有效。

确定的文档小修：#928/#942当前状态与旧“保持开放”收尾相冲突；旧八反馈专题的Meduzi未修段应注明后由PR1243解决；#332的旧首领总数漏传应注明已修但旧实机失败保留。无需改冻结历史或重跑旧测试。

## #598 追加反驳

`decompiled/PlayerStats.cs:77`只相加本地Primary/Secondary，并保留UpdateMaximum副作用；正常网络交互进程无真实Secondary，interactor为本人Primary。原`ShrineCost.cs:78/:145`、`ShrineBenefit.cs:128`、`AdvancedShrineController`仍通过这个原生getter取数。

当前`src/EtgMultiplayerShrines.cs:232`安装DoShrineEffect授权、Beholster、Blank及成本结果钩子；`:346`只记成本拒绝，`:1423`仍沿实际pending.player调用原生收益。未见GetTotalCurse方法本身或这些神龛读取点的替换。原`EtgMultiplayerShrinePersonalCurse.cs`不存在；历史`2abfd1fa`撤除35行该文件及9行安装代码。

团队诅咒只局部用于：`EtgMultiplayerJammed.cs:402`的AIActor.CheckForBlackPhantomness、`EtgMultiplayerLordOfTheJammed.cs:274`的Dungeon.SpawnCurseReaper、`EtgMultiplayerWorldLoot.cs:335`两种Mimic判定。这些实际是专用prefix/postfix入口，并非全局getter改写。另有PlayerStats.RecalculateStatsInternal的NumberTwoStatsTranspiler，但只替合作道具加成资格，没有改GetTotalCurse。

反向检查发现`EtgMultiplayerDeathSummary.cs:455`的结算装配可临时放入Secondary，`:822`清回；`EtgMultiplayerBossRevival.cs:104`只在复活协程替换Secondary读取。这些不构成普通神龛交互时的实际反例，也不支持为未来local-coop拓扑加防护。

因此支持在主流程审查处置PR中记录REFUTED_NO_PRODUCT_CHANGE并行政关#598，保留0/3、本轮+0、PR600未合入、原生四端未验及原失败/未执行草稿；不能记为功能修复通过。本审查者未操作票面。
