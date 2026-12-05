# 五种特殊模式独立对抗审查（2026-12-05）

关联 [Issue #2173](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/2173)。审查基线 `main 2c841d18`，compat390 / wire255 / PluginVersion 0.390.1；开场工作树干净，fetch 后 HEAD 与 origin/main 一致。四份方案标注的 `1155fd8d` 不是当前 HEAD；两者之间主要为 Steam 桥加载、版本与发行文档变化，不能借基线变化否定下述模式问题。

路径约定：本文 `src/`、`tests/`、`decompiled/` 均相对于 `C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\`。`01`—`04` 位于 `C:\workbase\挺进地牢多人联机特殊模式\`；《难度》为 `C:\workbase\挺进地牢多人联机难度设计方案\挺进地牢多人联机难度设计方案.md`。行号针对上述实读基线。

只读核验使用社区 ILSpy 11.2 的 Mono.Cecil，输入真实 `EtG_Data/Managed/Assembly-CSharp.dll`、publicized DLL 与现有 `build/EtgMultiplayerMod.dll`，没有重新编译或执行游戏。Cecil 对选定方法核了实际 IL，不将“方法存在”冒充 Harmony 安装成功，也不把 publicized DLL 当运行期权威。父游戏目录 `AGENTS.md` 本轮不存在；使用 PowerShell 7 无 profile、CodeGraph 定位、源码逐项复核。未用 WINDOW，N/T 不适用。

## 1. 总体裁定

**存在阻断性硬伤需返工，04 不能原样进入编码。** 可拆出的局部修复不必等待全部重设计，但不得宣称 Phase 1 整包安全、Phase 2 已冻结协议、Phase 3/4 必然无需升级兼容代。

直接阻断原因：

1. `packet[25]` 有两处逐客机整字节覆写，04 的“三行改动”会在发送时清掉全部新增模式。
2. `statusBits 0x20` 在现役 Vitals 写、读两侧都被掩掉；“空闲位即可兼容”不成立。
3. HCP18 已用于稳定物品目录格式，17→18 撞号；《难度》已明确禁止这一升级路径。
4. `Finish()` 仅结束动作，不能证明 FSM 随后进入退场状态；BFS 可达某模式动作也不等于当前付款必属该模式。
5. 全队强制祝福推翻 #575/#634 的明确个人资格裁定；直接置字段、任意删到一把不等价于原女巫逻辑。
6. 04 没有冻结难度合并所需 `lockedPlayerCount`、`0x70` Boss 字段、`0x54` 结算、两个新消息具体格式及发送策略；一句“预留 Opcode”不构成一次性协议冻结。

证据等级：下表“确认”指源码与所列 IL/离线机制成立；“风险”含尚未执行的原生场景；未实机、不写玩家存档、不部署，不补勾旧功能验收。

## 2. 前序结论证伪表

| 前序结论 | 独立裁定 | 依据、反例与最小修正 |
|---|---|---|
| 0x0B 保留28字节、只改951/993/1011及一个测试即可 | **错误，P0方案缺陷** | `src/EtgMultiplayerFloors.cs:788`、`src/EtgMultiplayerSession.cs:1275` 在 Build 后将整个25号字节写成0/1。见§3 A1。 |
| Vitals.flags 0x40 会被拒绝 | **确认** | `src/EtgMultiplayerVitals.cs:662` 的合法生命状态集合不能容纳0x40。原03不可用；但04的新位也需要改完整掩码链。 |
| statusBits 0x20 无需其它改动、兼容旧端 | **错误，P0方案缺陷** | `src/EtgMultiplayerMeterWire.cs:35,71,77`、`src/EtgMultiplayerVitals.cs:526,650`；真实探针写0x20/读0x20均为0。compat390与391本应准入互斥，不能再宣称旧端支持新状态。 |
| ZoneControl ≥7箱必然四人死锁、全队永久缴械 | **严重夸大** | `src/EtgMultiplayerChallengeConsumers.cs:298` 站任一圈立即解锁；`tests/ChallengeZoneProgressTests.cs:441` 已覆盖圈重叠多算。实际抽取方法：7个分散箱进度0、4/4可射击；前两箱中心(0,0)/(6,0)、4人均(3,0)，7箱同样可充满并Pop。确有分散箱进度饥饿，不能称必死软锁。 |
| ZoneControl 新全房公式“复刻原版单人” | **错误描述，可作为新玩法** | `decompiled/ZoneControlChallengeModifier.cs:91` 原版也是逐箱、逐玩家增减并逐次Clamp。新公式应明确是改变合作规则；按唯一玩家计inside，不能重复统计重叠圈。 |
| Adrenaline 跨房相乘击穿单房上限 | **确认，但新规则需限定范围** | `src/EtgMultiplayerAdrenaline.cs:129`、`tests/AdrenalineOfflineTests.cs:414` 原样要求1.5×1.3=1.95；全局BraveTime再钳1.5。硬编码1.3/1.5又会破坏`:463` 的自定义prefab上限1.8。主机与客机已经共用一个镜像时间源，不能另造“原生每房仍叠乘”的缺陷。 |
| HighStress NextShotKills零同步、队友满血显示却暴毙 | **远端警告缺失成立，不能扩大成玩法失效** | `src/EtgMultiplayerChallengeRooms.cs:321` 将其列为owner词缀；`decompiled/HighStressChallengeModifier.cs:17` 在拥有端TriggerHighStress；`decompiled/PlayerController.cs:9065` 设置NextShotKills并本地倒计时。前报告正确指出远端缺位，但并未据此证明承伤统计错误或重连必残留；新bit只能展示拥有端状态。 |
| KingEnemy/BestForLast 客机缺头标 | **确认表现缺口；不能据此证明新VFX会泄漏** | `src/EtgMultiplayerChallengeRoomTransport.cs:105` 客机只对Zone主动Start；`src/EtgMultiplayerChallengeRoomEffects.cs:61` 是原清理入口。未Start意味着当前没有原生头标可清，不等于正确挂载到binding的新对象必泄漏。王冠/最后一人目标需传，但其免疫语义不同。 |
| OwnerProfile首包前客机被漏纳入房间参与者 | **确认，范围应收窄** | `src/EtgMultiplayerChallengeRooms.cs:518` 同时要求房间、remoteTargetBody、profile。补默认profile只解决最后一个条件；没有body仍会跳过，不能承诺消除所有首帧死区。 |
| 客机续局污染isTurboMode | **确认字段覆盖** | `src/EtgMultiplayerHostContinuation.cs:480` 无条件赋值，紧邻rainbow受IsClient保护。Cecil证实stfld。落盘持久化没有实机证据；只加if却不安装运行期Turbo镜像，会使客机续局按自己的旧模式运行。 |
| Turbo getter涵盖所有玩法直读 | **对现有反编译调用点基本成立，非生命周期完整性证明** | `decompiled/GameManager.cs:461`、`GameStatsManager.cs:271`、`SetExoticPlayerFlag.cs:57`、`TestTurboMode.cs:25`；getter覆盖不能代替原生加载重置、既有stat缓存与退出顺序检查。 |
| 单端祝福使Boss币分裂，必须全队统一 | **规则分裂成立，“必须强制”不成立** | `decompiled/AIActor.cs:2587` 按BestActivePlayer决定产币；`src/EtgMultiplayerEnemyKillProgress.cs:128`、`BossFlagProgress.cs:356` 则明确本人Blessing结算。#575/#634已明确禁止复制房主个人资格，改变它属于产品裁定。 |
| StoneWave不可靠，Phase4要改可靠 | **明确假阳性** | `src/EtgMultiplayerChallengeRoomTransport.cs:206` 使用BroadcastWorldPacket；`src/EtgMultiplayerTransportPolicy.cs:399` 对0xEC早已是Event/ReliableNoNagle。未就绪、世代不符、先到事件后到binding仍可丢消费，属于重建时序问题，不能修成“再改可靠”。 |
| GetRidOfBowler有空判断，可无条件调用 | **确认方法内null安全，不能推广成整个重放流程无副作用** | `decompiled/Chest.cs:1087` 和真实IL有m_bowlerInstance判空。仍须在变粉、还原普通箱、开箱重放各分支核对象生命周期。 |
| 新增GroupRecord目标字段会超过1200 | **否：不是包长阻断** | 当前最大12+4×(18+26×2+11×8)=644B；追加两uint32及一byte每房9B，新内包680B，加36B信封=716B，低于1200。真正风险是旧步长、切片校验和目标生命周期。 |
| 17→18并保留turbo/rainbow即可兼容续局 | **错误，P0** | `src/EtgMultiplayerRecoveryState.cs:566` 的stock+1已分配stable18；《难度》206行明确要求19/20。保留两个字段不意味着顺序流可任意追加。 |
| 彩虹复活吞箱 | **确认静态可达，但04修法不治根因** | `decompiled/Chest.cs:1145`实际开箱复活只判COOP/1存活/NORMAL，不检查IsRainbowChest。只阻止变粉仍会吞奖励；`:503`的BecomeRainbowChest没有改ChestIdentifier。三四人局须只剩1人，非任意1人倒地即触发。 |
| GunQueue临时RemoveOverride已兜底祝福换枪 | **不能证伪原缺陷** | `decompiled/GunQueueChallengeModifier.cs:81`临时解锁后调普通ChangeGun(1)，`PlayerController.cs:8593`单枪因1%1=0早退，随后重新上锁；随机换枪`:3661`仍被拦。混合个人祝福是可达反例；每帧Overheat还要求弹夹为0、确实叠出该词缀。 |
| 四位模式NPC可能无RESTART，因此03会卡死 | **针对本地真实资产的推断被证伪** | 四个Foyer FSM均有全局RESTART→Idle且Idle含EndConversation；成功尾链均还有2或2.6秒Wait。04不能以未查资产的假设宣布原方案必死锁。详见A8。 |
| 全部相关测试只是正则，没有真实IL | **错误概括** | `tests/test_challenge_room_snapshot.ps1:98`本轮实际读原生IL；`tests/test_chest_revival.ps1`也包含Cecil核验。其覆盖不足属实，但不能删除或贬成未执行的正则。 |
| MetalGearRat漏挂抑制挑战导致严重失效 | **当前构建假阳性** | `decompiled/MetalGearRatDeathController.cs:15,26`字段默认false，唯一赋值又是false，唯一SuppressChallengeStart setter在OnDestroy写false。真实Cecil未见将m_challengesSuppressed置true；不能因字段名或残留清理分支就判必有活跃抑制。B1-4应撤，不新增无证据挂钩。 |
| Goop派生DoT全归属-1，三条件聚合必降频99.7%且零GC | **过宽且无测量依据** | `src/EtgMultiplayerHealthEffects.cs:43,81`已有healthEffectOwners；cell缺owner不证明所有来源DoT都丢归属。聚合次数取决于实际伤害、击杀与刷新，现无实现，不能宣称定量收益；仅总伤害+击杀计数还丢祝福每hit语义，见A12。 |
| Blobulin CellIsValid直接读BestActivePlayer，所以Phase1必须补Prefix | **绑定房间路径已有替代，属于误报** | `src/EtgMultiplayerChallengeRoomTransport.cs:227`拦整个HandleProjectileDeath并return false；`:168`按全部Participants检查SafeRadius，后续局部valid闭包检查绑定房间、可通行、敌人。原CellIsValid已不在该活跃路径，给它再加Prefix不能修已替换的代码。未绑定原生场景不据此证明存在多人问题。 |

其余玩法与FSM细项在下文给出独立触发条件，不把“现有测试绿”当成跨模式实机通过。

OwnerProfile还有04默认值遗漏：`ChallengeRooms.cs:51`计算`ReportedEntryAge + realtimeSinceStartup - ReportedAt`。只赋GunCount=1、EntryAge=0却不将ReportedAt设为当前时间，启动已100秒的主机会把新进房者当成已入房100秒，仍触发依赖入房年龄的陷阱。应一次性填GunCount=1、EntryAge=0、ReportedAt=当前realtime；客机正常画像周期`:622`为0.1秒，不能把整个缺证窗口固定写成0.25~0.6秒。

## 3. 新打穿的阻断问题与隐蔽盲区

### A1 · P0：模式位在两条发送路径被清零

定位：`src/EtgMultiplayerFloors.cs:779,788,951,993,1011`；`src/EtgMultiplayerSession.cs:1266,1275`。编译DLL对应SendEarlyFloorDescriptor方法token `0x06000B44`、BroadcastSessionState `0x06001D9E`，均保留整字节stelem.i1。

反例：房主Turbo+Blessed+Mega+Hell编码25号字节为0x56；早发给普通客机后变0x00，发给续局客机变0x01。建包/解包单测可全绿，实际广播永远丢五模式。若只修早发而漏心跳重发，新加入/恢复仍失败。

最小修正：两处都改为 `packet[25] = (byte)((packet[25] & 0xFE) | (peer.hostResumeRequired ? 1 : 0));`，解码resume用`(value & 1) != 0`。同层descriptor并非通用模式更新通道：`Floors.cs:1044` 忽略已接收generation，故必须在首次描述符前提交模式，局中不能依赖同generation重发修改它。

全仓检索也核了自定义楼层入口：`src/EtgMultiplayerCompatCustomFloor.cs:203` 的形状校验只检查24号字节与头长，不解释25号字节，没有额外0/1假定。实际遗漏是Session发送者，不是鼠王场景名解析器。`tests/NpcRainbowModeTests.cs:277,399,433,480` 四处均涉及25号字节；仅改480不够新增全模式发包覆盖。

### A2 · P0：HighStress新位双侧丢失，且不得混入Meter特效

定位：`src/EtgMultiplayerMeterWire.cs:35,36,37,71,77,140`；`src/EtgMultiplayerVitals.cs:336,526,650,752,782`；`src/EtgMultiplayerMeters.cs:77,98,131,171`。DLL Mask/Read均为`ldc.i4.s 31; and`。真实源码编译探针返回0x20→0。

最小修正是**分开生命状态字节与五种Meter掩码**：Vitals写读使用0x3F；收集低5位后另OR本机healthHaver.NextShotKills的0x20；MeterWire继续0x1F、BitCount=5，传给MeterTable仍按0x1F。HUD从PlayerVitals.statusBits取0x20。这样不用给fire/rage表硬塞第六种粒子，也不会改错字母表长度。若选择扩大MeterWire，必须同步bits/letters/BitCount与所有消费方；不能仅改KnownMask。

`tests/HotWireWriterTests.cs:127,134` 实际使用statusBits=0xF1、预期输出0x11；新Vitals合法位会输出0x31，属于确定需要改的契约测试。其本轮基线15/0通过。`RecoveryHandshakeTests.cs:510` 的flags非法位测试应保留，它与新statusBits无冲突。

反例：把收到的队友0x20写回本机HealthHaver，或“离开房间统一清NextShotKills”，会绕过`PlayerController.cs:2125,9065`本机计时规则。新位只负责远端警示，不将真实血量伪造为0.5心，也不把一击致死错误记成固定0.5伤害。

### A3 · P0：HCP18撞号；磁盘版本与网络裸body不是同一件事

定位：`src/EtgMultiplayerRecoveryState.cs:43,566,594`；`src/EtgMultiplayerRecoveryPickupRefs.cs:32,44`；`src/EtgMultiplayerHostCheckpointState.cs:376,424,446,489,555,570`。

反例一：现有带第三方物品的检查点以16个零字节+目录stamp开头，磁盘版本已经18。将HostCheckpointFormat设18后，普通新档也标18、稳定新档变19；仅接受旧v17会丢掉仍在用的stable18。

反例二：在NativeContext末尾插runModes/count，但旧reader下一字节正是players.Count。旧4人档会把4当模式，再把玩家长度低字节当count，顺序错位。修改外层版本不能自动通知`DecodeHostCheckpoint(byte[])`：它本来只收body，检查点传输也不依赖磁盘44字节封套。

最小修正：新磁盘普通19/稳定20，兼容原16/17/18，旧NativeContext原位保留；定义能由body自身识别的固定尾部扩展，先处理已有equipment段，再读新增段。见§4.5。不得“只加version==18”后仍让旧body按新布局读。保留现役文件摘要机制，不新增SHA身份回执。

### A4 · P1：ZoneControl要修进度饥饿，不应以假死锁驱动过度改造

定位：`src/EtgMultiplayerChallengeConsumers.cs:264`；`decompiled/ZoneControlChallengeModifier.cs:35,44,91`。原生成只要求箱中心相距至少5，而AuraRadius=5，圈可重叠；并且玩家在圈里无需等全房进度满就能射击。

真实产品方法+现役测试替身的独立反例：7箱中心按20间隔，四人分别站前4箱，10000次更新后progress=0，4人均解锁；保持7箱但第二箱中心改6、四人全站x=3，可达到10.029965并Pop一次。前者确认进度饥饿，后者证伪“≥7必不满”。这不是原生运行，也没有证明随机生成必产生这些位置。

建议新规则明确为`insideUnique/participantCount * dt`，无人站圈时只减一次`DecayScale*dt`；同一玩家在两个圈只计1，0参与者不除零，空箱仍走现有解锁分支。保留每名玩家站圈的开枪资格，不把“有一人站圈”误改成全队任意位置都能射击。

### A5 · P1：Adrenaline硬编码全局Boss上限损坏已有配置语义

定位：`src/EtgMultiplayerAdrenaline.cs:54,68,95,129,141`；`tests/AdrenalineOfflineTests.cs:414,463`。现役OnDodgeRoll Prefix已经阻止原生每房注册时间源，Broadcast先对主机ApplyAdrenalineMirror再发客机，使用同一汇总值；修改该函数的汇总能同时影响两端。没有证据支持“必须重建时间源框架”。

“有Boss房”必须定义为有活人参与、战斗未结束的Boss房，不能按地牢中存在Boss房对象判断；也不能只遍历adrenalineRooms便声称覆盖“无Adrenaline但正在战斗”的Boss房。跨房全局最慢约束是新联机规则，不是原版保证。建议使用真实prefab的Cap，原版值自然是1.3/1.5；不要损坏已有自定义1.8上限契约。此修复改数值语义但可以不改报文布局。

### A6 · P1：04未真正合并难度协议与UI

《难度》158行要求规则行在门caption下方536..620，04写168。`src/EtgMultiplayerLobbyPanel.cs:332,333,358,359` 实际门图y200/288、caption490/38、右侧首卡144/88。**仅y168不能证明必重叠**，因为还缺x、宽高；但不能宣称已对齐。且《难度》的位置本身也不空：`:318,320`在1280×720设计尺寸下已放notice于534..594、status于600..632。应一起重排左列门图、规则、notice/status，并按缩放核矩形，不能仅移到536便称无冲突。

《难度》202—206、262行还要求锁定人数、Boss记录104→105、结算0x54难度字段；04 Phase2未给这些字节。若Phase3再添加，就违背“Phase2全部冻结”。选择：明确把完整难度协议一起纳入391；或将难度实现留到下一兼容代，撤回“一次升级包括两方案”的承诺。不能借位其它保留字段绕开显式升级。

宝箱恢复的执行顺序应为：先按难度计算是否允许宝箱复活→必要时`SetCoopChestMode(false)`解除旧状态→逐箱判断是否可转换→再处理Bowler。`src/EtgMultiplayerChestRevival.cs:54,72,113` 与`src/EtgMultiplayerEnvironment.cs:4206`都要遵守。Normal彩虹箱排除和Hard/Hell禁复活是两个正交条件，不能用一个全局“彩虹跳过更新”留下旧粉箱闩锁。

### A7 · P1：只有“两个目标ID”不足以表达所有敌人无敌状态

`decompiled/KingEnemyChallengeModifier.cs:75` 对当时活动列表的非王、非Mimic设置PreventAllDamage；`:96` 王死时清理。`decompiled/BestForLastChallengeModifier.cs:57,116` 则目标本人先无敌，最后只剩它时解除并把图标切成check。

反例：仅按“不是KingTarget便无敌”推断，会误伤Mimic、王生成之后新增敌人或其它来源的免疫；只传BestForLastTarget不传解锁态，会永久画锁定图标。最小方案先同步正确头标及BestForLast就绪态，伤害仍由既有主机命中确认决定；如果产品要每敌精确无敌反馈，应另定义完整敌人状态通道，不能说一个房间bit已等价同步了全部PreventAllDamage。

目标ID可能先于敌人出生包到达，也可能对应变形/销毁；缓存pending ID，等待当前房间/世代的实体绑定，换ID、标记无目标、组停用及实体销毁都释放本binding的图标。**ID=0是合法首只敌人**（`src/EtgMultiplayerEntityIds.cs:12`），不能用0作无目标；本建议以uint32的0xFFFFFFFF表示缺省。不要通过重新Start随机选王来“补齐”客机状态。

### A8 · P0方案缺陷：FSM拦截位置太晚、照抄BFS少一跳

真实资产：`C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\EtG_Data\StreamingAssets\Assets\shared_auto_001`，UnityPy只读的PlayMakerFSM PathID：Sorceress `-8533549062155487516`、Bowler `-6249310883055155836`、Tonic `1704034995991902809`、Daisuke `8789146499215399806`。二进制没有文本行号，以容器路径+PathID+状态名定位，不伪造文件行号。

四者都存在全局`RESTART -> Idle`，Idle都包含EndConversation。成功链实际是`Set Gun Mode -> Wait -> End Conversation `（末尾有空格），Daisuke Mega为`Set Gun Mode 2 -> Wait 2 -> End Conversation `；Sorceress/Daisuke等待2秒，Bowler/Tonic约2.6秒。End Conversation中的RestartWhenFinished再发RESTART。Cecil对真实PlayMaker确认Finish只结束action，经CheckAllActionsFinished后才触发FINISHED，不直接释放锁；事件还受SuppressGlobalTransitions及当前本地转换优先级影响。

**决定性BFS反例**：`Take Metas -> Be Blessed -> Cast -> Set Gun Mode`，女巫、大助两分支都是三条边。`src/EtgMultiplayerNpcCoopFixes.cs:282,309`被04指定照抄的BFS最多两跳，且不查global转换，必漏当前目标。于是付款已发生，才在最后SetExotic被拦。

中文TextAsset位于`brave_resources_001`、PathID `-4677576406111473011`。Be Blessed先显示：女巫`#SORCERESS_ACCEPTED`“愿你受传奇神枪的庇护，好好享受吧。”；Bowler`#RAINBOWCHESTGUY_ACCEPTED`“{wb}耶～～！{w}”；Tonic`#TONIC_ACCEPTED`“啊，是的！就是这样！”；大助`#DAISUKE_ACCEPTED`“那么，会发生什么呢 ？”。其后才Cast/Set Gun Mode。仅最后动作Finish会出现先接受、再拒绝；此前hasBuffed等状态也不会撤销。没有证据说全部都逐字显示“已开启”，但女巫成功含义和流程误导已经成立。

`decompiled/HutongGames.PlayMaker.Actions/EndConversation.cs:23`的ForceEndConversation确实释放输入/UI/镜头，但不重置FSM、不停止后续action，且与OnEnter里的ClearAlternativeTalkerFromPrevious并不等价。“ForceEndConversation＋Finish”不是泛用取消事务，成功后继仍可能执行。

最小修正：针对已核的四个前厅FSM，在付费/接受成功文案之前走其已存在的取消链；保留现役Daisuke明确匹配(`NpcModeServices.cs:16`)，新增Bowler/Tonic只拦相应模式分支，Tonic金皮肤Take Metas 2/3/4继续原样。女巫是否应拦付款取决于个人祝福产品裁定。无需为四个已知图先建泛用BFS或新的兜底状态机。

### A9 · P0方案缺陷：只排除彩虹变形，仍能开箱复活吞八选一

原入口：`decompiled/Dungeonator/Dungeon.cs:524`生成A箱后设IsRainbowChest；`decompiled/Chest.cs:503`不改ChestIdentifier。实际Open在`:1145`走COOP+单活人+NORMAL复活分支，随后跳过DetermineContents。真实游戏IL `Chest.Open IL_014c`起判断、`IL_01ad`调用复活；现役Mod在`src/EtgMultiplayerChestRevival.cs:211,269`重写GameType与人数，但没排彩虹；`src/EtgMultiplayerEnvironment.cs:4214`也给NORMAL箱发复活标记。

反例：二人彩虹局，一人倒地，按04只给CoopChestTransformPrefix加IsRainbowChest排除，箱子视觉保持彩虹；另一人开箱，适配器仍返回COOP且living=1，原Open照样执行复活并跳过候选奖励。这是**新方案修完仍失败**，比“外观转粉”严重。

最小修正：同一个箱级资格同时控制初始化/变形、实际Open/破箱复活和网络chestRevival标志；Rainbow排除与Hard/Hell禁复活统一落在这个资格源。GetRidOfBowler用于实际普通箱转换/开启；按全局coopChestMode跳过PossiblyCreateBowler会误伤不参与复活的箱子。`:792`破箱已有Bowler清理，正常客机重放`:4329`缺调用才是明确遗漏。

### A10 · P1：祝福初始化不是每次生命周期都重新删枪

`decompiled/HutongGames.PlayMaker.Actions/SetExoticPlayerFlag.cs:89`真实SetGunGame遍历本机AllPlayers、置字段、从索引1删除余枪、保留第一把，可播放特效，**不立即随机换枪**。`decompiled/PlayerController.cs:1595`普通Update发现多枪却从索引0删，保留最后一把；`:2894`InitializeInventory按当时祝福位设置容量和初始装备。因此“出生后只设true”与“按原女巫保留第一把”在猎人/罪犯等多初始枪角色并不等价，不能仅用角色名字推断所有角色库存数量。

角色在`:1314` DontDestroyOnLoad。普通换层是同一对象；Clone`:3897`保留人物/背包再回首层，Mod入口`src/EtgMultiplayerClone.cs:58`使用原协程，不等于新角色创建。每层/Clone都重复删到一把可能删除正在使用的合法枪。个人恢复位已有`src/EtgMultiplayerRecoveryState.cs:142,476`，恢复后用房主bit再覆盖会破坏旧混合祝福检查点。

最小修正：保留现行个人资格，先单独修GunQueue消费；若最终产品明确选择全队模式，首次由false变true且初始背包完成时按原SetGunGame顺序初始化，普通换层只保留状态，Clone/恢复按保存背包继续，不再清枪。#575/#634本人通关判定原样保留，不把行政关票视为允许迁移。

### A11 · P1：深层彩虹热加入“取消礼包”没有闭环替代

定位：`src/EtgMultiplayerMidRunJoin.cs:53,418`与`src/EtgMultiplayerWorldLoot.cs:1239`。普通4层包为A枪×1+B道具×1+钥匙×2，5层及以上为A枪×1+B道具×2+钥匙×2；地面生成，不是保证已收入该槽位。当前层彩虹回填依赖已存在的入口模板且只补本层一次选择，不补缺席层数。两路径叠加确实存在，但“违反原版”不能自动否定多人Mod明确引入的追赶政策。

最小可实施政策建议：Normal普通模式保留既有追赶包；彩虹模式禁普通品质礼包，改为同一玩家身份/本局/到达楼层账本中的**当前层1次入口八选一 + 缺席标准层最多2次八选一补给**，4/5层到达至少能获得3次选择。只补缺席且未领取的标准层，不按隐藏层generation多发；模板未打开时延迟交付，不能记已领。实际数量2是明确的平衡建议而非原版事实，应纳入产品裁定；若未定数量，禁止以“受控补给”四个字开始施工。

祝福且彩虹时，枪选项保持原有“拾枪触发随机换枪”的语义，先核本地锁枪可用性；不得用一把A枪作为仍被GunLocked挡住的保证。已有身份账本区分新玩家补给与同人重连，不能仅按slot重置额度。

### A12 · P1：BlessedDamageCredit聚合丢事件语义；ownerSlot不是完整因果身份

`src/EtgMultiplayerMasteryHiddenFloorRules.cs:842`逐次事件执行`threshold -= Max(appliedDamage,3)`，致命事件先重置threshold，逢第五杀可能先换枪。反例用真实纯函数执行：初始threshold=4，两次非致命1.5伤各扣3，第二次换枪；聚合成damage=3只扣3，不换枪。即便改为累计`Max(damage,3)`，致命事件顺序和阈值重置仍不能由总damage+killCount还原。第5杀后的新枪阈值与DoT同帧先后也不同。

`src/EtgMultiplayerGoopCausality.cs:45`只在goopApplyingCreation且非nativeInstalling时写当前因果表；给结构加字段不会让未经过该路径的本地主机池自动有owner。它以cell为键并校验manager/data，必须明确两种池覆盖、点燃/电化转换的归属，不能把最近进圈的人当施放者。`src/EtgMultiplayerCombat.cs:600`先用healthEffectDamageSlot，`:43` HealthEffects施加时已经记过owner的DoT不应被重算双记。

新盲区反例：A(slot1)放持续池后离开，B复用slot1；只存sbyte slot、晚到的credit就会记给B。现有伤害观测已经记录participantId (`Combat.cs:629`)，应复用现成参与者身份/绑定，不另发新身份协议；对unknown保持unknown。ApplyDamage作用域必须保存并恢复applyingEffectAttributionSlot，不能把一次池伤害的全局字段留给下一次无关伤害。

建议冻结**有序有效事件批次**或主机统一计算后发送累计换枪结果/当前阈值；若选择主机计算，所有直伤ACK与DoT必须同一账本去重，不得两边各算一半后假称等价。固定槽数组本身可以常量内存，但消息/信封的分配、每击杀立即flush突发仍存在，不能声称“热路径零GC”已成立。三条件只有在帧尾统一flush才天然合并同帧击杀，不能在每次ApplyDamage内遇kill立刻new包。吞吐收益待实际候选测量，撤回3600/s与99.7%的无依据精度。

### A13 · P1新增盲区：首次开局并不走EarlyFloorDescriptor

`src/EtgMultiplayerFloors.cs:742,749,753`明确排除Foyer、BossRush、首代早发；真正最终开局提交为`src/EtgMultiplayerFoyerLobby.cs:821,832`。反例：把扣费/设置挑战只放SendEarly之前的早发钩子，第一局根本不执行；为了修它主动直调Early又可能绕过既有checkpoint上传屏障（`:760`）。

最小修正：在最终CanCommit成功、StartSession之前完成有效规则/费用/lockedCount提交，随后使用现有首层加载和BeginHostFloor广播；后续楼层才走符合条件的Early路径。这与“不要让首包包含旧模式”兼容，不需要重排整个检查点事务。

### A14 · P1新增盲区：BossRush只免预设扣费，手动Mega仍能带入

`src/EtgMultiplayerFoyerLobby.cs:832`、`decompiled/ShortcutElevatorController.cs:320`入口未清ChallengeManager；`src/EtgMultiplayerChallengeRooms.cs:550`条件未排BossRush。反例：房主前厅先向大助手动付费开Mega，再坐BossRush电梯；“跳过大厅扣费”不会让它互斥。若依《难度》149行坚持互斥，提交前明确拒绝该组合并解释已付款状态，不能静默清掉，也不能把继续带挑战当成已遵守互斥。

### A15 · P1新增盲区：Past豁免与Shortcut Clone按楼层名判断会错

《难度》148行将`CurrentLevelOverrideState != NONE`当Past类豁免，但`decompiled/GameManager.cs:36,503`还含RESOURCEFUL_RAT等；它与同文139行鼠王前两阶段强制黑化冲突。反例：Hell鼠层被整个跳过难度处理。最小修正是列出真正Past/教程/决斗枚举，不用非NONE总括。

另一反例：`decompiled/PlayerController.cs:3917`的Shortcut Clone回`1+LastShortcutFloorLoaded`，不是总回第一层；`src/EtgMultiplayerClone.cs:141`保留该路线，`tests/ShortcutRouteTests.cs:169`已有契约。如果以tt_castle或层号1重置“双Boss已生成表”，Shortcut Clone遗漏重置、进新轮却不再生副Boss。应以既有Clone事务/新世代重置本轮楼层状态，保留持续模式，不再次付费。

### A16 · P2新增盲区：冷续局会增加“新挑战尝试”，旧库存可覆盖全局挑战

`src/EtgMultiplayerRecoveryState.cs:476,478`分别恢复个人Blessed、全局Challenge；`HostContinuation.cs:536`先恢复库存再native。原生`decompiled/ChallengeManager.cs:93`的Start协程为非临时挑战RegisterStatChange(+1)，真实IL `ChallengeManager/<Start>c__Iterator0.MoveNext IL_004F`；`ChallengeRooms.cs:654`只跳过绑定的房间manager，root仍运行。反例：同一挑战存档反复冷续局会增加尝试次数，影响30次后降价，却未新开挑战。

最小修正：持续挑战由run状态在恢复事务中最终确定；旧客机inventory.challenge=None不能覆盖主机run的Mega；只跳过恢复时那次“新尝试计数”副作用，不能跳过整个Start初始化。04提过客机重复计数，但未覆盖**主机冷续同一局**及与付费阶梯的联动，二者须分开记录。

## 4. 最终冻结契约建议

以下为**可实现的审查建议**，不是已编码版本。统一小端序；compat=391、PluginVersion=0.391.0、内包Revision=255；391拒绝390参与同会话。升级兼容代的目的就是允许清晰改布局，不再以“测试写死所以不能改”主导设计。祝福是否改为全队强制须先作产品裁定，协议中的Blessed可先表示房主选择，不能凭有一个bit便覆盖已接受的个人规则。

### 4.1 · 0x0B FloorDescriptor：推荐29字节固定头

理由：两方案合并要求把lockedPlayerCount发到热加入端；原26号字节是首层lobbyMembers，续局时为0，不能兼作锁定人数。显式加1字节比从动态在线人数猜测稳妥、简单。

| 偏移 | 宽度 | 最终建议 |
|---|---:|---|
| 0 | 4 | Magic，沿用现值 |
| 4 | 1 | 0x0B |
| 5 | 1 | cloneSlot，沿用原0..4 |
| 6 | 1 | destination ASCII字节数 |
| 7 | 1 | pastMode bits0..1、arkReset bits2..3、shortcut bits4..6、firstShortcut bit7，原语义 |
| 8 / 12 / 16 / 20 | 各4 | epoch u32 / generation i32 / seed i32 / nextIndex i32，原范围 |
| 24 | 1 | bit0 restart、bit1 Rainbow、bit2 customDestination，其余0 |
| 25 | 1 | bit0 resume；bit1 Turbo；bit2 Blessed；bits3..4 Challenge=0/1/2；bits5..6 Difficulty=0/1/2；bit7=0 |
| 26 | 1 | lobbyMembers，原约束保持 |
| 27 | 1 | bossRushMode，原路线校验保持 |
| 28 | 1 | lockedPlayerCount=1..4；开局锁定，热加入/暂时断线不重算 |
| 29 | L | destination；鼠层再附现有6字节解法，其它场景不带尾巴 |

编码25：`(byte)((resume ? 1 : 0) | (turbo ? 2 : 0) | (blessed ? 4 : 0) | (challenge << 3) | (difficulty << 5))`。边界拒绝`(flags25 & 0x80)!=0`、`((flags25>>3)&3)==3`、`((flags25>>5)&3)==3`。`GunslingKingTemporary`不进入run级Challenge字段，仍走房间协议mode=3。

两处逐peer赋值只改bit0，不能再覆盖字节。`HeaderBytes=29`必须同时改建包、形状/切片入口、scene拷贝、鼠王解法偏移、自定义floor解析及相关fixture；不要只改常量却留下`28+scene.Length`。构造来源至少包括`Floors.cs:667,984`、`BossRushFloors.cs:29`、`Clone.cs:158`、`HostCheckpointState.cs:513`；不能沿用03“全部四入口”计数。

若暂不实现难度锁定人数，可以保持28字节，但必须明确这是“仅特殊模式版本”，不能同时宣称履行本报告的统一难度契约。

### 4.2 · 0xA6 Lobby：148字节，146为单一有效选择

保持0..145原布局，尤其144仍是同角色规则、145仍为Steam成员来源掩码。146布局：bits0..1 Difficulty；bits2..3有效Challenge；bit4 Rainbow；bit5 Turbo；bit6 Blessed；bit7=0。147=0。最大合法值为0x7A，不溢出byte；用int移位后一次转byte，禁止把不同枚举原值直接OR。

校验：`(value & 0x80)==0 && (value & 3)<=2 && ((value>>2)&3)<=2 && data[147]==0`；仍执行原长度、成员子集、规则、姓名校验。`src/EtgMultiplayerLobbyRules.cs:102` 的`data[146]!=0`必须替换；`FoyerLobby.cs:398,584`分别补写/读。

这里的Challenge必须定义为**有效开局选择**：房主完成前厅手动付款后，覆盖原大厅预设并更新lobbyRevision及目录；不能一份字段既叫“预设”又叫“实际已开启”。房主本地另保留“本次前厅已付款/待扣费”状态，不能从非零Challenge位反推付款完成。若确需同时展示保留的预设与实际值，应另明确字段，147就不再宣称保留。

开局事务：`TickFoyerLobby`最终CanCommit成功→确定手动已付优先/预设费用→余额验证、扣费并Save→提交有效mode与lockedCount→原StartSession及原首层加载/检查点/BeginHostFloor广播。**首局不强行走SendEarly**，它排除了Foyer和首代。重复tick同一开局事务不得再次扣费；BossRush/快捷路线先确定是否允许该挑战组合，不能收费后才发现路线会清模式。保存失败与加载取消行为必须在同一实现任务内定义。

### 4.3 · Vitals核心偏移3

| bit | 值 | 含义 |
|---|---:|---|
| 0..4 | 0x1F | 原Fire/Poison/CurseAura/Petrified/Rage |
| 5 | 0x20 | 拥有端当前healthHaver.NextShotKills，供队友HUD |
| 6..7 | 0xC0 | 保留，发送清零，接收拒绝非法新字节 |

核心长度56、flags偏移1与白名单、curse偏移2不变。Vitals写`statusBits & 0x3F`，读先在边界验证0xC0为0，再保留0x3F；Meter消费只取0x1F。新位不改变本机生命、伤害、计时、复活。更新/清除遵循原sequence顺序与当前槽位incarnation；不将旧重连状态当新一轮高压。

### 4.4 · ChallengeRoomWire 0xEC / Snapshot=0

固定头12字节不变：0 Magic u32，4=EC，5=0，6组数0..4，7房间管理模式0..3，8 sequence u32。原非Snapshot的32字节OwnerProfile/Overheat/BlobImpact/StoneWave布局不变。Temporary=3只在这一路合法。

每组固定头27字节：

| 组内偏移 | 宽度 | 字段 |
|---|---:|---|
| 0 / 4 | 4 / 4 | Room i32 / Generation u32非0 |
| 8 / 9 / 10 / 11 | 各1 | Mode / modifierCount≤26 / zoneCount≤11 / 0 |
| 12 / 16 | 4 / 2 | ZoneProgress有限float / zoneOccupied低zoneCount位 |
| 18 / 22 | 各4 | KingTargetWireId u32 / BestForLastTargetWireId u32；0..65535均为有效ID，0xFFFFFFFF表示无目标 |
| 26 | 1 | TargetFlags：bit0 King选择仍有效；bit1 BestForLast目标仍有效；bit2 BestForLast已解除本词缀免疫、显示check；bits3..7=0 |
| 27 | 2×M | 原modifier catalog ID数组 |
| 27+2×M | 8×Z | 原zone XY float数组 |

有效标志与0..65535的ID成对（包括0）；bit2必须伴随bit1；无有效目标对应ID=0xFFFFFFFF，65536..0xFFFFFFFE拒绝。这里不承诺推导每敌全部PreventAllDamage。所有IDs在客户端当前floor命名空间解析，尚未出生不丢弃整个组。

以上新布局/标志配对是冻结建议，尚无391产品实现可执行，不能冒称其反序列化已通过；已执行的是现役allocator确实分配ID0、现役wire最大包和新增9字节后的预算计算。

边界一次验证：组数、mode、generation、计数、reserved、有限坐标、occupancy、目标标志、唯一Room、最终`offset==length`；语义层沿现有catalog范围检查。统一`GroupHeaderBytes=27`，同步`WriteSnapshot`预分配/写偏移、`ReadSnapshot`、`IsValidSlice`最短长度、重复房间扫描步长和positions起点。`src/EtgMultiplayerTopWorldRange.cs:28`仍调用同一slice校验；不可只修byte[]入口。

极值：`12 + 4*(27 + 52 + 88) = 680`内包，`+36=716`数据报，余484字节。**不需要分片/动态压缩/新预算体系。** 超过4组属于原契约之外，发送方须保持现役参与房间上限。

### 4.5 · Checkpoint：磁盘19/20，原主体后追加3字节

不改现有NativeContext顺序（mode i32、shortcut i32、turbo bool、rainbow bool、injectedFlow及后续run/shop/stats/flags/shrine均原样）。在整个HCP的NPC交易与现有equipment尾段之后追加：

```text
suffix +0 : schema = 1 (byte)
suffix +1 : RunModes (byte)
            bit0 Rainbow, bit1 Turbo, bit2 Blessed
            bit3..4 Challenge 0/1/2
            bit5..6 Difficulty 0/1/2
            bit7 = 0
suffix +2 : lockedPlayerCount 1..4 (byte)
```

注意RunModes.bit0是Rainbow，不能把0x0B的resume位原样复制过来。转换`RunModes = (floor25 & 0x7E) | (rainbow ? 1 : 0)`。新对象只存一份有效模式；native.turbo/rainbow为旧格式投影，编码端由同一状态生成，禁止内部多层反复校验。

读取：按原逻辑先完成已有equipment段；剩0字节为旧body，剩3字节且schema=1为新body，其余拒绝。有目录stamp的旧body也必须先读equipment段再判断suffix。旧body默认Normal，lockedCount用保存的合法roster数，Turbo/Rainbow来自native，Blessed与持续Challenge来自保存的host inventory；旧混合个人Blessing不得被读取器悄悄归一成全队。

`UnpackRecoveryFile`接受普通16/17旧主体、stable18旧主体、新普通19/stable20；版本与目录前缀类型配对，**将读出的磁盘版本/是否必须有新suffix传到解码边界并实际验证**。网络裸body通过suffix自识别，不依赖磁盘版本；`CheckpointTransfer.cs:172`和`HostContinuation.cs:623`的解压后直接Decode路径均覆盖。新版本须有suffix；旧版本不能假装新字段存在。新writer总先写完整equipment段，不给缺equipment的旧body直接粘3字节。加载器不能用“调用新Encode确认旧payload字节完全相同”代替语义迁移。

现役Host落盘路径先EncodeHostCheckpoint，未找到旧Host裸body被直接重新Pack的活跃路径；升级时保持新Encode必产suffix即可，不为假想旧缓存另建Pack元数据框架。若以后需要复制旧文件，先读成对象迁移再新Encode，不能只换外壳版本号。

尾部扩展选择是为了不在NativeContext与roster之间移位；旧程序仍应拒绝新档，新程序读旧档才是这里的向后兼容。不存在“新档仍由旧程序无损读回”的承诺。

## 5. Phase排期与现役测试破坏面

| 阶段 | 确定要调整的契约/fixture | 必须回归但不能称必失败 |
|---|---|---|
| Phase1 | `tests/ChallengeZoneProgressTests.cs:256,292,424,450,465`当前锁定逐箱公式；`tests/AdrenalineOfflineTests.cs:414`当前要求跨房乘积；MetalGearRat挂点任务应撤销，不能再列为必改测试 | `tests/test_challenge_zone_progress.ps1`、`test_adrenaline_offline.ps1`、`test_challenge_boss_lifecycle.ps1`、`test_challenge_rooms_offline.ps1`、`test_challenge_room_snapshot.ps1`、`test_challenge_placeables.ps1`、`test_chest_revival.ps1` |
| Phase2 | `tests/NpcRainbowModeTests.cs:480`不再能把25=2当非法；`tests/FoyerLobbyRulesTests.cs:115`不再能拒146=1；`tests/HotWireWriterTests.cs:134`预期0x11→0x31；`tests/ColdWire2096Tests.cs:197`固定18步长及与旧布局全等的前提失效；HCP旧版本断言本身已有漂移 | `test_compat_custom_floor.ps1`、`test_floor_slot_assignment.ps1`、`test_rat_maze_authority.ps1`、`test_bossrush_floors.ps1`、`test_npc_rainbow_mode.ps1`、`test_foyer_lobby.ps1`、`test_npc_mode_services.ps1`、`test_recovery_challenge_mode.ps1`、`test_compat_recovery.ps1`、`test_recovery_save_slot.ps1`、`test_hot_wire_writers.ps1`、`test_review7_vitals_ordering.ps1`、`test_recovery_handshake.ps1`、`test_npc_gunsling_challenge.ps1`、`test_top_world_range_2096.ps1` |
| Phase3 | `tests/HybridTransportAndMidRunJoinTests.cs:319`追赶包数量契约；`tests/MasteryHiddenFloorRulesTests.cs:522`逐事件祝福阈值，不能用聚合更改来洗掉；新增binding字段可能要求同步同名测试替身，但不是全部旧用例必失败 | `test_challenge_room_snapshot.ps1`、`test_challenge_boss_lifecycle.ps1`、`test_pickup_acquisition.ps1`、`test_rainbow_loot.ps1`、`test_hybrid_and_midrun_join.ps1`、`test_mastery_hidden_floor.ps1`、`test_goop_source_cause.ps1`、`test_goop_cell_capture.ps1`、`test_goop_cell_delegates.ps1`、`test_goop_remove_order.ps1`、`test_boss_flag_progress.ps1`、`test_enemy_kill_progress.ps1` |
| Phase4 | `tests/test_personal_challenge_reveal_static.py`替换为IL测试时原正则证据要保留边界；StoneWave可靠通道项应删除 | `test_challenge_rooms_offline.ps1`、`test_challenge_boss_lifecycle.ps1`、`test_challenge_room_snapshot.ps1`及新增真实FSM资产只读审查 |

Phase1可以保持报文布局、compat390不变；但“全部改动独立安全”未成立：Turbo只删赋值会暂时回退客机运行规则，祝福局部GunQueue兜底不能代替房主抽词缀政策，Adrenaline硬上限会改掉已支持的prefab配置。建议把Turbo隔离和运行期getter一起做，不等Phase2才补半条语义链。

上述runner均在本地存在。表内**确定击穿**与**需要覆盖**有意分列：没有实际候选补丁时，不可能诚实声称列出了每份未来测试的精确失败结果。其它确定迁移点：`tests/CompatRecoveryTests.cs:375`断言stable HCP18，升级后新写档应20且保18读；`tests/NpcCheckpointTests.cs:107`和`RecoverySaveSlotNativeIlTests.cs:79`仍断言HCP16，属于已有漂移，不归咎本轮新方案。28→29头部需同步`CompatCustomFloorTests.cs`、`FloorSlotAssignmentTests.cs`、`RatMazeAuthorityTests.cs`中的硬编码场景/鼠解法偏移；只扩25号位则不会自动击穿这些长度契约。版本准入跑`tests/test_admission_compatibility.ps1`，不是简单把所有测试里的390批量替成391。

现役baseline测试实际结果：

| 检查 | 本轮结果 | 边界 |
|---|---|---|
| `test_challenge_zone_progress.ps1` | 14场景/191检查/0失败 | 原算法测试通过，新增7箱反例另跑；非实机 |
| `test_challenge_room_snapshot.ps1` | 7场景/23检查/0失败；原生IL选择点/互斥/权重核验通过 | 没执行原生游戏方法 |
| `test_hot_wire_writers.ps1` | 15/0；Vitals core热路径额外分配0 | 旧0x1F契约；不是新位已通过 |
| `FoyerLobbyRulesTests.cs`内存编译执行 | 65 PASS | 完整既有规则测试，无UI像素验收 |
| `test_adrenaline_offline.ps1` | 编译失败：缺PacketSlice | 基线fixture漂移，尚未执行测试；清理又被owner规则拒绝，保留原输出 |
| `test_npc_rainbow_mode.ps1` | 编译失败28项 | 缺CompatCustomFloorWire、Rat解法/QueueRecoveryFloor等抽取依赖，不是本轮产品退化 |
| `test_npc_mode_services.ps1` | 编译失败2项 | 缺InstallNpcWinchesterChestRecoveryHooks、CheckGunslingChallengeComplete替身 |
| `tools/audit_special_modes_20261205.ps1` | Cecil及源码探针完成 | Meter丢位、A6拒绝、644/716B、两种真实Zone更新反例均可复现 |

探针追加真实`MasteryHiddenFloorRules`执行：threshold=4时，1.5+1.5两次命中产生1次换枪、最终threshold=200；聚合为3伤则0次换枪、threshold=1。结果证明03/04建议的damage总量聚合会改玩法，并非仅网络频率优化。

测试输出目录与失败保留详见配套轻量结果。没有修改现役测试来强行使基线变绿；没有将编译失败记作功能失败或功能通过。Zone与Adrenaline清理被现役owner检查阻断，不绕过删除；其它runner按自身规则清生成副本、留最小日志。`local/`、正式插件、资源、存档、`.codegraph`未动。

## 6. 交付与复核边界

三份独立子审分别覆盖挑战/伤害、真实FSM与祝福/彩虹、难度/恢复/特殊路线；主线程核协议并运行上述离线反例。最终限域复核接受HCP19/20与主体末尾扩展、指出首局入口和设计尺寸UI冲突，已纳入A6/A13；target0哨兵经主线程实际allocator探针纠正。Blobulin补充由主线程源码+Cecil确认，未声称另外又经子审复验。

本轮原创报告、轻量结果和两个只读复现工具为交付范围；同步时出现他人`tests/r1-fixture-sources.txt`未提交改动，明确排除，不覆盖、不暂存。原四份报告保持原样，新增05作为定稿审查输入。审查完成不等于批准全队祝福迁移、热加入平衡数值或宣称391候选已经存在。
