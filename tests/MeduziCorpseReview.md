# 第十一轮 Meduzi 尸体终点交接

基线 `2a504029`，分支 `review/r11-enemy-20261126`，工作树 `C:/Users/admin/AppData/Local/Temp/etgm-r11-enemy-20261126`。PowerShell 7.6.5，绝对路径、禁 profile；pwd/Git root/branch/HEAD 已核。父游戏目录 AGENTS 不存在；主仓只读 CodeGraph 导航后回当前源码、decompiled 与实际游戏程序集 IL 核实。已 fetch，开场 origin/main 与基线一致。使用主线提供的 `etgm-review11-20261126/open-issues.json`，按 #332/#13 正文、相关完整评论及 EnemyDeathR3Review/project-review 查重；未写 API 或 Issue。本轮仅按主线最新授权提交明确8路径，refs #1679，不push。

专票 **#1679** 已由主线建立，0/3（S1 静核 / S2 独立离线、IL、编译 / R1 实机），本树不更新或补勾。主线已核两条原生 Shatter 来源及首次 diff，并分配 `MeduziCorpseWire.Message = 0xC7`。本树保留基线 compat367；**第十一轮集成统一 compat368 / wire255，由主线修改 Protocol**。本树不修改 Mod/World/Protocol/TransportPolicy，不把本树源码称作完整网络交付；主线现已在 integration WIP 接线，组合核验另记。

## 实际正常来源

- `MeduziDeathController.OnBossDeath` 播死亡动画并启动 `HandlePostDeathExplosionCR`。后者只等死亡动画结束，设置 StealthDeath/persistsOnDeath、完成正常死亡并移除 AIActor/HealthHaver/BehaviorSpeculator；原 GameObject、尸体控制器与碰撞体继续存在。随后启用尸体碰撞并挂 OnRigidbodyCollision。该协程没有 Shatter 或碎裂计时器。
- 碰撞回调只有在 OtherRigidbody.projectile 存在时调用 `Shatter`。另一条真实正常来源是 `RewardPedestal.SpawnBehavior_CR` 落地后的 OverlapCast：重叠刚体带 MeduziDeathController 时直接 Shatter。被动枚举实际 Assembly-CSharp 全部方法，Shatter 调用者恰为这两处。
- `Shatter` 禁用 AIAnimator、调用 `spriteAnimator.PlayAndDestroyObject("burst")`、禁用碰撞体并摘除回调。动画完成由 tk2dSpriteAnimator.StopAndDestroyGameObject → SpawnManager.Despawn 结束身体；不是固定 .75 秒。相关原生源码只作本机/TEMP 输入，不入 Git。

旧 `EnemyDeathR3Review.md`、project-review 第十轮已记录“客机主动 Shatter、原生等碰撞”缺口；本轮不重复 #1318 清场修复，不改 #84/#332 旧勾选、实机证据或失败。

## 产品改动与主线接线

`EtgMultiplayerMeduziCorpse.cs` 在 OnBossDeath **prefix** 保存 `MeduziDeathController → ushort 实体 id`；不等尸体阶段再找 AIActor。原生 Shatter **postfix** 取出并消费此归属，将真实终点记入既有 meduziCorpseTerminals 本层集合并入队；不改返回值、碰撞、伤害或源端死亡过程。重复 Shatter 不再重复生产终点。Flush 消费队列不再丢失主机的终点记忆。

`BossDeath` 从可靠敌人移除处理传入 `st.wireId`，身体仍归 activeEnemyDeaths/现有退休台账。客机死亡后保持原身体，等待此 id 的真实终点；收到后直接播 burst，等动画完成使身体销毁或停用，再走原 RetireBossBody。客机不调用 MeduziDeathController.Shatter，不运行原生死亡、伤害、碰撞；没有替代计时终点。早到终点保留至身体交接，重复终点不重播；尸体与终点状态随现有 Meduzi 清场一起归零。

主线已分配 **0xC7**，主机→客机、floor scope、Event / ReliableNoNagle。`MeduziCorpseWire.Build(revision, id)` 和 `Valid(packet, revision)` 固定使用 Message，不再传入一次性 opcode 参数。载荷12B，magic u32@0、0xC7 u8@4、保留 0@5/6、revision u8@7、entity u16@8、保留 0@10/11。楼层/会话/发送者由既有 World envelope 处理。该终点是每层实体终态，无 seq/时钟阈值，不走墓碑拒绝后续活体动画的入口。源树另有 MineCartKeyKind=0xC7，但只作矿车键种类；不复用已退休0xC5。

主线负责以下接线：

1. 在源端会话运行的发送 tick 调用无参 `FlushMeduziCorpseTerminals()`。没有终点时不发包。
2. 在合法 floor World 载荷形状入口调用 `MeduziCorpseWire.Valid(packet, ProtocolRevision)`；合法主机包分派到 `HandleMeduziCorpseTerminal(BitConverter.ToUInt16(packet, 8))`，不以 `IsEnemyTombstoned` 拒绝死亡后尸体事件。
3. 为 Message 登记 World 白名单与 Event / ReliableNoNagle 策略，兼容版本采用主线统一 368、wire255。
4. `HandleFloorReady` 首次 doctorReplay 及 `HandleRecoveryHandshake` 主机恢复就绪后，调用 `ReplayMeduziCorpseTerminals(peer.handle)`。该方法遍历本层已碎裂 id，使用 `SendWorldPacket(MeduziCorpseWire.Build(ProtocolRevision, id), target)` 定向补发原C7消息；不重新触发 Shatter，不广播给其他对端，也不消费集合。合法目标及当前楼层/会话由现有入口负责，不另加 guard、ticker 或 timeout。

安装已从 `InstallMeduziPresentationHooks` 调用 `InstallMeduziCorpseHooks`，重置已从 `ClearMeduziVisuals` 调用 `ClearMeduziCorpses`；不需另添 Mod 安装/清场入口。主线负责 Mod 路由/shape、World 白名单、Event 策略和 tick flush；接线后仍需集成核验。Issue 更新及 PR 由主线处理。

### 真实断线缺口与补发

主线追加核实：`BroadcastWorldPacket` 的成功返回不能证明所有客机收到。实际 `BroadcastPacket` 在 `peer.lastRx >= PeerTimeout` 时跳过该有席位对端；旧Flush随即出队，若主机没有本层终态，断线时已持有尸体的客机恢复后会一直等不到终点。此前45/0没有覆盖该情况，不能代替本轮重连证据。

已复用 meduziCorpseTerminals：主机在真实 Shatter 后保存，客机接收后去重；两端均由现有 ClearMeduziCorpses 随本层清场。新57项夹具执行实际 BroadcastPacket，以真实 lastRx/PeerTimeout 条件让失联端零发送、队列已空，随后源端动画已结束仍保有终点。恢复时换新 PeerHandle，执行完整 Replay 方法及产品 SendWorldPacket；只向该目标补C7。客机从未碎裂保持状态变为一次 burst，播放中/退休后重复补发不再 burst，清层后同id不继承终点。

重连组的 World envelope 包装、传输就绪/送达及策略分类仍由边界桩提供，实际 SendWorldPacket 保留原包装调用顺序；本轮没有执行 HandleFloorReady/HandleRecoveryHandshake 的完整导演或真实网络。两处就绪接线和最终组合由主线独立核验，不能以本组结果代替实机恢复。

## 全生命周期与 watchdog 核查

CodeGraph 主仓导航后，回本树实际源码交叉核对 activeEnemyDeaths/retiringVisuals 的全部使用点，未把索引缺边当作无调用。结论：**Meduzi 正常交接后没有另一条计时 watchdog 会先清尸体**；本轮没有为此增加防护或改动共享模块。

| 路径 | 实际检查与结论 |
| --- | --- |
| `BossDeath.ReplayBossDeathShow` → 专用回放 | Meduzi 分支调用专用入口立即 return；后面的反射入口才启动 `WatchBossDeathShow`。原6秒 watchdog 不为 Meduzi 启动；专用协程只等真实终点与 burst 自然结束。 |
| `DeathFx.activeEnemyDeaths` | 记录仅含 body/routine，没有时间或逐帧到期扫描；Meduzi 保有该记录直到 RetireBossBody 或 ClearDeathFx。普通死亡协程只删除自己的 token，不遍历清理其他身体。 |
| `RetiringVisualLedger` | 完整实现仅 Begin/Dispose/ReclaimAll 和延迟统计，没有 TTL、Tick、Unity 对象或销毁函数。记录时间用于统计，不能自行退休身体。新夹具已改用完整产品台账，未再使用计数桩。 |
| `Mod.HandleEnemyRemove` / 3秒兜底 | Meduzi 交接后虽会登记 replicaDiscardDeadlines，但同一同步处理末尾 `enemyStates.Remove(id)`。到期块先移除 deadline，再只从 enemyStates 查身体；查不到便 continue，不查 activeEnemyDeaths。新夹具执行原块，180秒后尸体/token仍在；另有活体对照证明该块确实执行且仍会回收留在活体表的身体。 |
| `BossChildren` 生命周期 | 唯一登记退休表的 RetainBossChildrenForDeath 要求 DragunCracktonMap 和普通/高级龙死亡控制器；Meduzi 不走该退休表。其普通子件到期只毁 CreateRocketSprite 建的镜像，不毁源 root。 |
| `EnemyVfxDying` 8游戏秒 | Prune/Evict 只从 VFX 归属字典移除记录，不销毁身体。C7 捕获与消费不依赖这张有期限的表。DropMeduziRoot 也只退播放/音频/待用状态，不销毁 root。 |
| 会话/换层清场 | ClearBossState 的唯一产品调用来自 ClearEnemies；前者清 C7 状态，后者继续 ClearDeathFx，停止持有协程、毁身体并 ReclaimAll。正常终点消费不经过全局 clear。新夹具同时验证等终点和播 burst 两个阶段的实际 ClearDeathFx/台账回收。 |

这属于实现者静核和 CLR 机制补证，不代替 #1679 的独立 S1/S2 或实机 R1。

## 已执行命令与结果

所有命令 shell 为 `C:/Program Files/PowerShell/7/pwsh.exe`，login=false，`-NoLogo -NoProfile -NonInteractive`。下列 runner 均以 `-File` 调用；`R` 表示上述隔离树，`M` 表示主仓 `C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod`，`G` 表示游戏安装目录，`T` 表示 `C:/Users/admin/AppData/Local/Temp`。

| 入口及参数 | 输出 T 下目录 | 结果 |
| --- | --- | --- |
| `R/tests/test_meduzi_corpse.ps1 -OutputDirectory <新绝对路径> -NativeRoot M/decompiled -HarmonyPath G/BepInEx/core/0Harmony.dll` | `etgm-r11-meduzi-c7-reconnect-20261126-a1` | 当前固定C7、实际广播跳过与定向补发，57 checks / 0 failures，compileExit0/testExit0 |
| `M/tools/build_review_candidate.ps1 -SourceDirectory R/src -OutputDirectory <新绝对路径>` | `etgm-r11-meduzi-c7-reconnect-build-20261126-a1` | 当前602源、0错48警，未留候选DLL |
| `R/tests/test_meduzi_corpse_native_il.ps1 -GameAssembly G/EtG_Data/Managed/Assembly-CSharp.dll -CecilPath G/BepInEx/core/Mono.Cecil.dll -OutputDirectory <新绝对路径>` | `etgm-r11-meduzi-native-il-20261126-a1` | 6/0，纯被动 IL，未执行游戏 |
| 历史入口曾有 `-TestMessage 254`，追加 `-BaselineReplayRevision 2a504029` | `etgm-r11-meduzi-old-20261126-a1` | 原compileExit0/testExit1，41 checks / 10 failures；保原结果，不再运行该已结束场景 |

当前 runner 已删除 TestMessage 参数，固定执行生产 C7；旧254结果只作历史保留，未重写。行为夹具执行本轮完整捕获 partial、wire、真实 TryFindEnemyActor/Meduzi 入口与协程/RetireBossBody/ClearDeathFx 方法，以及本机 decompiled 完整 MeduziDeathController 和 RewardPedestal 实际重叠块；实际 Harmony 安装前后缀。C7轮另纳入完整 RetiringVisualLedger，并用 Roslyn 抽取 Mod 的原3秒兜底块执行，不改其主体。重连轮进一步纳入产品 PeerHandle、BroadcastPacket、SendWorldPacket；不是另写 lastRx 过滤算法作为替身。只在 CLR 里提供 Unity/物理/调度/发送边界桩，不加载游戏程序集执行、不运行游戏/Unity/Wwise/Steam。

41 项覆盖死亡前归属、AIActor/HealthHaver 移除后真实源端碎裂、普通非弹丸碰撞、弹丸与奖励台两来源、长时间未碎裂保尸体、早到/重复/id 定向、清场和 id 跨层复用、burst 自然结束后双边退休、纯表现不进入原生 Shatter/死亡完成/碰撞，以及 wire 长度/消息/修订/保留字段边界。没有依赖 wall clock 伪造源端终点。

旧反例是**旧回放方法 + 本轮捕获/wire**的定向组合，隔离旧主动碎裂缺陷；不是把本轮新模块伪称基线既有实现。首次旧反例 10 败中，6 项真实旧行为（两来源的提前碎裂与提前释放、早到终点、id 定向），另4项受夹具 GameObject.Destroy 没标记组件销毁影响。原结果完整保留，不将这4项算产品反例；已结束旧场景未重跑。随后仅修夹具销毁桩，并增加对原生 Shatter 进入的观察；最终绿测不能称与旧反例完全同夹具红绿。

其他已结束结果：normal-a1 缺 System/System.Core 引用，compileExit1，**不算负控**；normal-a2 为41项4败（上述销毁桩）；normal-a3 修桩后41/0；normal-a4 为移除未使用 controller 参数后的41/0（当时仍用测试254）。旧 build-a1/a2 同为602/0/48；固定C7首轮 `etgm-r11-meduzi-c7-lifecycle-20261126-a1` 为45/0，其 `etgm-r11-meduzi-c7-build-20261126-a1` 为602/0/48。各轮日志/结果保留，未改写失败。C7及重连增量没有改变原生程序集或被动IL判据，因此沿用已结束6/0，不无故重跑。

## 清理与未验边界

行为 runner 每轮记录创建时 owner，实际为 **BUILTIN\Administrators**，结束核绝对 TEMP 路径、祖先无重解析点、owner 未变、无活跃消费者及逐文件所有权，删除本轮 generated/native 源、EXE、复制的 Harmony/Cecil 依赖，仅留 compile/test/result 轻量记录。当前C7及旧完整编译入口均已删除各自 scratch/DLL。IL 入口只生成轻结果。未触历史拒绝目录、local、正式插件、游戏资源、存档/配置或 .codegraph，不统计回收量；清理后没有再运行已结束输出内的测试。

当前为可供主线接线的源码候选，**未完成生产网络接线、独立静态核验及 compat368 组合核验**。没有游戏/Unity/Wwise/Steam、真实收发、物理、像素、死亡瞬间顺序或完整流程证据；未部署、未发行。未用 WINDOW，N/T 不适用。保留旧失败及缺证，不据本轮离线结果补勾 #332/#13 或关闭总表。

本轮8个路径已使用现役 `gitea_sync.path_problem/content_problem` 检查，结果无问题；`git diff --check` 和两个新 PowerShell runner 语法解析通过。主仓原未跟踪 `tools/_review_ildump.ps1` 保留。主线仅授权本树明确8路径提交 refs #1679 及revision安全检查，未授权本树push或改票。
