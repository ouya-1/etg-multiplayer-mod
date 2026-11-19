# 玩家表现开放票只读独立审查

日期：2026-11-19 开始，2026-11-20 交付。限定 #483 #519 #527 #637 #638 #639 #640 #642 #643 #646 #647 #650 #651 #662 #672；不审查或修改其它票产品。

启动实测工作目录：`C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod`；HEAD 与 origin/main 均为 `b36e61bd0af10650146a6e18dc47d50c5f7a239a`；PowerShell **7.6.5**，所有 shell 调用均指定 pwsh 7、`login=false`。末段 `git ls-remote origin refs/heads/main` 也返回同一提交。父游戏 AGENTS 按用户提供的事实不存在，没有编造其内容；已读仓库 AGENTS、NEXT_GOAL、PROJECT_STATUS。

先用只读 CodeGraph CLI 查询，再以当前源码、decompiled、tests 和限定 Git 历史复核。已读指定15票完整正文与全部 **36条评论**，JSON expected/loaded 与 Markdown 评论数逐票一致；另读完整503个 PR 的11页列表及相关 PR 正文、状态/收尾评论。历史共享文件占用仅作为旧记录，未冒称仍为当前阻塞。未编辑主仓、未提交、未改 Issue/PR、未编译、未运行测试或游戏；唯一写入是本报告。无 WINDOW 判定，N/T 不适用。

## 可立即采用的结论

- **#643、#646 是最明确的“代码已在 main、票仍开放”候选，建议按当前行政口径收尾**，分别保留2/4、0/4及原生未验，不补勾。它们并非没有实现，也不需要重新实现旧缓存修复。
- #639、#640、#642、#647 也都有真实生产通路，不能继续沿旧正文写“没有产品/公共接线阻塞”。不过本次找到了投递或生命周期缺口，建议先处理下列窄修；它们不能描述成只差行政关票。
- #519 已有脸谱，但仍用整个 Rage 位周期性重建，未承接真实再次受伤/退休事实，不能凭保留它的 PR737 宣称本票修复完成。
- #483、#527、#637、#638、#650、#651、#662、#672 仍有具名消费者缺口，未找到覆盖这些缺口的已合功能 PR。

“建议先修”针对明确源码缺口，不是要求恢复实机验收。若主流程依现行规则先行政关闭已有合入的功能票，必须在关票说明保留本报告对应缺陷及后续归属；关票不是产品通过。任何父总表都不随这些子票收尾关闭。

## PR 与 Git 对应，避免错认

- `0930799b`（#639）、`f7c1376e`/`d88ebf67`/`cb4f79be`/`54c8e818`（#640/#647）、`a387f77f`（#642）、`2764a75e`（#646）、`707be705`（#643及#642/#646窄修）均为当前基线祖先。`70b6d291` 的第二父是 `fb92a9be`，明确吸收这批主线玩家反馈代码。
- **PR641 是包含这批代码的整合记录，不是各玩家票独立功能 PR。** Gitea 当前 `closed, merged=false`；其关闭评论明确 head `b95c7e99` 已在 main 祖先链，内容经 #332 整合分支进入 main，只做状态收尾。不能把 API 的 merged=false 说成代码未合，也不能虚构每票专属 PR。
- **PR691 → PR715**：691 的 `079af8c1` 将 PlayerItemPoof 改为原调用完成后的 postfix，采实际最终落点，并在池回调后摆位；保留 Blink/Smoke 原字段。691 自身 closed/merged=false，正文明确经715整合；715 merged=true，合入提交 `accddd9b`。
- **PR865 → PR871**：踢击声音发送暂拒处理 `a70b15af` 已随871进入 main，871 merged=true，合入提交 `f10f0212`。这是 #859 的发送修复，不能当作 #642 接收端全部生命周期已正确。
- **PR737** merged=true，`8330afb9`；它只修 #495 黑烟可见门，正文明确“保 face spawn/idle/despawn 不变”“不凭 #519 素材 refs 关 #519/#13/#14”。

## 逐票表

表中代码行号均对应本次基线。历史数值只表示票面/已有报告，本轮没有新增验收。

| 票 / 票面进度 | 已有实现与真实缺口 | PR、源码及证据依据 | 关闭建议 |
|---|---|---|---|
| **#483 Jetpack，0/4** | 身体飞行姿态已有；背包、排气焰、地面焰的真实运行实例、帧与挂点/终点仍无消费者。 | 原 `decompiled/JetpackItem.cs:19` 创建、`:29` 撤附着；现 `src/EtgMultiplayerMod.cs:5822` 克隆角色，`:5907` 剥附着逻辑；`EtgMultiplayerPlayerMeshes.cs:302` 仍以弹丸为源。无对应功能 PR。 | **不可凭已有 PR 关闭**；需真实三件附着表现链。 |
| **#519 Rage脸谱，3/4** | 已从353模板创建正确脸谱并附到身体、播放 out；仍仅采 `m_isRaged`。每次一秒退场后计时归零，下帧 Rage 仍真就再造；没有第二次受伤也重复出现。清空 meter 时还直接丢状态引用。 | `decompiled/RagePassiveItem.cs:32` 真实受伤刷新、`:74` 仅一次退休；`src/EtgMultiplayerMeters.cs:189` 重建条件、`:277` 退休归零、`:158` 零位分支。代码 `a3cf855f`/`646808fe` 已在 main；PR737明确不修本脸谱。 | **不作为漏关票**。保原3/4和旧窗口记录，另记本轮源码反证；不能把每秒循环称原生等价。 |
| **#527 战旗，0/4** | 身体/枪角/同伴已有；529真实旗实例、正反精灵、fall显隐和挂点深度仍无消费者。 | `decompiled/BattleStandardItem.cs:33` 失父重建、`:38` fall、`:49` 正反、`:106` 注册；现 `EtgMultiplayerMod.cs:5907` 不运行该附着逻辑，src 无 BattleStandard 采集/消费。PR577的提及不是实现。 | **不可关闭**。 |
| **#637 下井靴红残影，0/4** | 当前已有弹丸残影和 Hollow 蓝残影，不能再笼统写“全无 AfterImage”；315原控制器、生成态/实际身体帧和红色仍未接入。 | 原 `decompiled/DownwellBootsItem.cs:31` 配置 `.05/.3/.05/red`，`:85` 开启；`AfterImageTrailController.cs:152` 复制身体。现 `src/EtgMultiplayerPlayerShotAfterImage.cs:24` 弹丸、`:40` Hollow；`EtgMultiplayerHollowPresentation.cs:69` 只接 Hollow。无315功能 PR。 | **不可关闭**；可复用现有纯渲染能力，但不能拿蓝残影替红残影验收。 |
| **#638 临时Cosmic身体，0/4** | 恢复载荷保临时布尔；live ghost 仍无该布尔→PlayerShaderEevee/CosmicTex消费者。Boss Lich Cosmic 是另一对象。 | 原 `decompiled/ParadoxPortalController.cs:39` 写纹理/临时位，`PlayerController.cs:639` 写 `_EeveeTex`、`:1035` 选shader；现 `src/EtgMultiplayerRecoveryState.cs:144`/`:460` 仅恢复位，live表现 `EtgMultiplayerPlayerPresentation.cs:256` 无此分支。无对应功能 PR。 | **不可关闭**；沿同一根状态补观察端，不把恢复或Boss材质当已完成。 |
| **#639 燃烧红爆点，0/4** | **已有完整0xD7**：LateUpdate scope→真实 radial参数→双向发送/主机转发→仅粒子重放。旧“无实现”已过期。一次性事件仍走不可靠State，发前出队、失败丢弃，接收不使用eventId去重。 | 原 `decompiled/PlayerController.cs:2026`/`:2181` 确为 **LateUpdate**，票旧文的Update称呼不准。现 `EtgMultiplayerPlayerBurnBurst.cs:43`/`:135`/`:213`、`EtgMultiplayerTransportPolicy.cs:402`；wire/wiring两测试在库。`0930799b` 经PR641整合内容入main，无专属功能PR。 | **不是缺实现；建议先修一次性投递/重复边界再收尾**。已有合入可作行政依据，0/4不补勾。 |
| **#640 Blink两poof，正文2/4、清单0/4** | 已捕获原两次调用完成后的实际位置，取原资源、双向转发、只SpawnVFX，保自然动画。实际缺口是按槽位保存的去重水位从不清理，新进程重连同槽低seq会被吞。 | 原 `decompiled/BlinkPassiveItem.cs:88`/`:106`；现 `EtgMultiplayerPlayerItemPoof.cs:70`/`:174`/`:263`/`:342`；PR641整合原实现，**PR691→715**修最终摆位。现 `EtgMultiplayerSession.cs:905`/`:934` 没清 poof seen。 | **有已合入依据，但先修普通重连缺口**；不要重复实现。票面正文/checkbox不一致必须保留说明，不能擅自补2勾。 |
| **#642 踢桶声，2/4** | 主机本人与代远端Interact均捕获，0xDA可靠消息、host位置播放已有；PR871又补发送暂拒保留。接收 `kickableKickAudioSeen[0]` 无会话/主机换代清理，旧高水位会吞新主机低seq。 | 原 `decompiled/KickableObject.cs:175`/`:180`；现 `EtgMultiplayerKickable.cs:127`/`:184`，`EtgMultiplayerKickableKickAudio.cs:58`/`:102`/`:198`。原实现/窄修经PR641，发送修复 **PR865→871**。origin/wire/wiring/backpressure测试在库。 | **有已合入依据，但不能说仅漏关**；先补接收生命周期窄修。保2/4和Wwise/实听未验。 |
| **#643 持续围巾，2/4** | 真实436实例 `m_scarf→m_mesh/m_mr` 每拍采20世界顶点/缺席、原材质/54索引/零UV、层/显隐；逐帧显隐与单槽/all清理均已接通。未发现原票所述源级缺消费者仍成立。 | 原 `decompiled/ScarfAttachmentDoer.cs:56`/`:100`；现 `EtgMultiplayerScarfMesh.cs:77`/`:179`/`:232`/`:271`，`EtgMultiplayerPlayerPresentation.cs:277`/`:408`、`EtgMultiplayerMod.cs:6433`。`707be705` 经PR641整合内容入main；历史wire59/model55及7负控见 `docs/current/player-feedback-candidates-20261107.md:19`。 | **建议行政关闭**：源码已入main、实机未验，保2/4，不因未做R1/R2再实现。PR641是整合关联，非专属PR。 |
| **#646 金属皮，0/4** | 真实身体shader判定→姿态0x10→三个解码点→ghost切shader/还原已齐；原单槽重建遗漏及全体缓存遗漏已修。原共享材质每帧被重置的猜测被现有 `usesOverrideMaterial=true` 反证。 | 原 `decompiled/ReflectShieldPlayerItem.cs:24`/`:40`/`:62`；现 `EtgMultiplayerMod.cs:346`/`:8042`/`:6297`，`EtgMultiplayerSession.cs:582`/`:619`/`:774`，`EtgMultiplayerPlayerPresentation.cs:296`/`:404`，Mod`:6430`。`2764a75e`+`707be705`经PR641整合内容入main；MetalSkinLifecycleTests覆盖真实方法的换体/退会/同槽恢复。 | **建议行政关闭**，保0/4、旧失败、shader画面未验；不把本次静审换成S1/S2勾选。 |
| **#647 烟雾弹两poof，正文2/4、清单0/4** | 462来源字段已进入0xD8，进入/BreakStealth同资源，实际落点与原自然退休已有；共享 #640 的水位不退休缺口。 | 原 `decompiled/ConsumableStealthItem.cs:24`/`:49`；现 `EtgMultiplayerPlayerItemPoof.cs:175`/`:342`，**PR691→715**。接线测试还钉死3类4字段，产品已含第4类TeleporterPrototype。 | **有已合入依据，先与#640共修水位及测试漂移**；不再称无通道。保正文/清单冲突，不补勾。 |
| **#650 纸箱替身，0/4** | 身体隐藏/姿态已有，216箱独立六clip、真实绑定与解绑后off仍无采集/消费者。尤其箱可见不能跟body hidden一同藏。 | 原 `decompiled/CardboardBoxItem.cs:44`/`:119`/`:138`/`:158`；现 MakeGhost `EtgMultiplayerMod.cs:5907` 与 `EtgMultiplayerPlayerPresentation.cs:256` 无箱分支，Poof附着/白名单也不覆盖。无功能PR。 | **不可关闭**；独立箱实例及解绑off需补。 |
| **#651 奶酪轮替身，0/4** | 身体显隐/飞行不是662附着替身；intro/player/outro、实际frame、运动旋转与Despawn仍无消费者。 | 原 `decompiled/CheeseWheelItem.cs:26`/`:57`/`:62`/`:70`/`:85`；现 `EtgMultiplayerPlayerItemPoof.cs:73` 排attached且无该来源，普通ghost表现无替身。无功能PR。 | **不可关闭**；不按固定10秒/hidden猜阶段。 |
| **#662 香烟烟头/烟迹，0/4** | Coolness及普通掉落已有；203烟头不是PickupObject/Projectile，detached smoke也未承接。落地停发与root、尾粒子各自终点仍缺。 | 原 `decompiled/SpawnObjectPlayerItem.cs:192` 抛物、`CigaretteItem.cs:47` 仅停烟/动画；现 `EtgMultiplayerActiveEffects.cs:1255` 排IsCigarettes，`EtgMultiplayerWorldLoot.cs:631` 仅CurrencyPickup。PR523只Coolness，不能代本视觉。 | **不可关闭**。 |
| **#672 Astral父弹消散声，0/4** | 星体/pop视觉及其它爆炸声已存在；父弹真正onDestroyEventName分支仍未采集。既有终态bit4仅指HasProjectileDeathVFX，不能补造zap。 | 原 `decompiled/BulletManMagicAstral2.cs:19`/`:34`、`Projectile.cs:1552`；现 `EtgMultiplayerProjectiles.cs:1042` 仅VFX门，`EtgMultiplayerProjectilePresentation.cs:110`/`:168` 无原销毁声；`EtgMultiplayerEnemyScriptAudio.cs:167` 只找AIActor父链。PR489是瞄准视口、PR669是默认爆炸声，均非本功能。 | **不可关闭**；保pop另一声，不用任意remove补zap。 |

## 优先修复建议及可复核反例

### 1. #640/#647 与 #642：清理已有去重状态，范围小、把握高

`EtgMultiplayerPlayerItemPoof.cs:340` 的 `playerItemPoofSeen` 和 `EtgMultiplayerKickableKickAudio.cs:46` 的 `kickableKickAudioSeen` 在整个 src 中只有声明、查询、写入，没有 Remove/Clear。两表是插件实例字段，正常断线/另开会话不会重新创建插件。

确定反例：观察端已记槽1 poof seq=100，旧客机退出后新进程复用槽1、seq从1开始。`AcceptIdentityAnnouncement`（`EtgMultiplayerIdentityAnnouncements.cs:139`附近）会走 `RemoveRemotePlayer`，但 `EtgMultiplayerSession.cs:905` 及其调用的 `ReleasePresentation` 均不清poof水位；新1..100被 `PlayerItemPoof.cs:350` 全判旧事件。踢声同理：同一观察进程进入另一主机的新会话，slot0仍有旧水位，新的0xDA先被`:206`吞掉；发送端的scope清队列不是接收端清水位。

建议在**已有身份/会话退休点**处理：`RemoveRemotePlayer` 清相应poof槽；host槽退休清kick水位；`ClearPeerState` 及现有 wire/epoch 切换入口清本命名空间的两表。沿现有 `ResetRemotePoseState`/身份换代语义接线，不能在每次换身体、每次普通楼层采样都清，以免放过同命名空间重复。无需新恢复协议、额外guard框架或任意超时。

需要的最小离线反例就是“旧100→合法新来源1应播→同一新来源重复1不播”，同时保另一个槽。此处仅提出，未编辑或执行。

### 2. #519：先修丢引用，再补真实脸谱事件；两件事不能混算

小修明确在 `EtgMultiplayerMeters.cs:158`/`:164` 两个提前分支：`meterSparks.Remove(slot)` 前对已有state执行 `DespawnRageFace`，再移除。`MeterTable.Set`（`EtgMultiplayerMeterWire.cs:150`）会保留bits=0记录，因此零位分支实际可达。当前直接Remove使仍存活的脸谱失去退休计时/引用，后面的 `ResetMeterSession` 也无法从字典找到它。ghost缺失分支也应完成同样本地清理。

主要缺口不是再调一个计时常量：`:189`允许Rage仍真时每秒重新造；`:284`退休将计时归零，恰使重建条件再次成立。原 `RagePassiveItem.HandleRage` 一秒后清引用，只有真实再次受伤才刷新/重建。必须采实际353实例的存在、刷新与退休事实，不能拿5秒Rage位或累计掉血补推。旧r4读数每1.00–1.01秒重建恰与此源码一致，是偏差证据而非原生等价证据。原3/4及旧记录本轮不改写。

原 `GameActor.PlayEffectOnActor` 的附着分支还初始化 `SmartOverheadVFXController`（`decompiled/GameActor.cs:943`）；目前纯SpawnRageFace没承接其装填条/死亡语义，这与票面R2缺证一致，不能因用了同一prefab宣称R2已完成。

### 3. #640/#647：修一处确定的现役检查器漂移

`tests/test_player_item_poof_wiring.ps1:60` 断言3类，`:66`只列4字段；生产 `src/EtgMultiplayerPlayerItemPoof.cs:180` 已合法新增 `TeleporterPrototypeItem.TelefragVFXPrefab`，所以现在是4类5字段。建议同步这两处期望，保留原禁止来源与“不重跑玩法”的断言。该结论来自直接比较当前代码，并未运行runner，不能记为本轮测试FAIL或PASS。

### 4. #639：补一次性事件的投递语义，不能再当周期状态

`EtgMultiplayerTransportPolicy.cs:402` 将0xD7配置为State/UnreliableNoDelay；`EtgMultiplayerPlayerBurnBurst.cs:149`发送前出队，`:213`重放只计数，不用record.eventId拒重复。世界信封入口只核session/epoch/floor及发送端（`EtgMultiplayerWorld.cs:628`起），没有替此消息做事件去重。

最小策略改动可对齐相邻0xD8/0xDA的Event/ReliableNoNagle，并同步 `tests/test_player_burn_burst_wiring.ps1:70` 的现行不可靠策略断言。**这一行不等于全部修完**：发送暂拒仍须保留未接受的事件，事件去重须随真实来源/会话退休；不应复制本报告刚发现的永久slot水位错误。不需要另造游戏伤害、计时/恢复体系。当前不可靠行为是可读源码边界，未声称本轮实测丢包。

## 证据边界与收尾

- #643旧wire59/model55、#646旧18项、#642旧26/45/22等来自票面和专题记录，本轮只核测试实际所覆盖的源码范围，**没有重跑，更不称当前组合全绿**。
- #640/#647正文自述2/4但四个checkbox仍全空；#642正文有后来的2/4更正，旧当前摘要仍0/4。报告不替主流程修票面、不补勾、不改写历史FAIL。
- #643/#646可以按源码已入main行政收尾；其它已实现票若按规则先关，必须明确实际缺口仍在，不能借PR号抹掉它们。#483等八票没有覆盖本功能的已合实现依据。
- 没有采双端时刻、帧、像素或声音；没有STRICT/WINDOW新结论。没有执行旧清理入口或触碰正式插件、资源、存档、.codegraph。主仓开场已有的tracked/untracked改动均未修改。
