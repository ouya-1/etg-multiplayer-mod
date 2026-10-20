# #215..235 枪侧同步文件级实施方案

日期：2026-10-17。状态：方案交付，未执行构建、测试或游戏。只写本目录的 `plan-spec.json` 和本文；未修改产品/测试、调用 Gitea 写接口、提交或推送。实际独立跑测结果及具体未覆盖由主线程 `delivery.json` 记录，票面评论由主线追加。

本文是逐票可读版；[plan-spec.json](plan-spec.json) 保存完整 `sourceRefs`、逐文件 `changes/when`、41 个 case、验证层级与处置规则。两者都是原票的实施补充，不替换关闭条件。

## 基线与事实

- 发现输入：`docs/current/gun-sync-discovery-20261017/audit-spec.json`，SHA256 `534f0ddcbbfdcc182638a4ff0e0f0e458611b290638d66c7932ed3674729a749`；同目录 `issue-plans.json`，SHA256 `bb20f850928b3e7cfde1d1722d4ce590745152a2a372f91631e0a6b4f611494b`。
- 早期实际核对 HEAD/origin/main：`2aad627f60da2f1144b943f6fbcb7c2e9d75fd80`；产品发现基线：`228538255d782dc0d5d7901b8219cb41410ac45e`。主线程完成阶段回报 HEAD 已到 `6ba986d`，`src` 对原发现基线 diff 为空；本方案未 fetch、构建或以该回报冒称重新跑测。
- 主线程最新已核 #215..235 全 open、无评论。原 21 票为 10 个 G、11 个 U；每票原正文 hash 和原六条关闭条件保存在 JSON，未改写静态缺口、失败或缺样本为成功。
- 产品 C# 与现有 C# 测试通过 CodeGraph 实际读源；未索引的 PS1 和反编译参考用 PS7 只读。源码引用是定位证据，不是功能通过证据。
- 早期夹具读源看到的主枪占位/玩家过滤已在 JSON 标记为读源快照。主线程后来报告：严格 `variantBindings(gun,variant)/ownerRoles`、`PrepareActionWorld` 双端协调且目标 host-only、Run 根冻结 cases、未知 `muzzle/ammo/clip/phase` 写 `NA`、#235 独立读取敌人样本。旧快照不再作为当前阻塞，不据此扩大范围。

## 本轮夹具

以下文件由主线程交付；本文的“补/采集/驱动”描述交付要求，不声称全部分支已完成或验证。各票共同使用 runner、Core、清单、离线入口和分析器，不另造 21 套 runner。

| 文件 | 分工与证据边界 |
|---|---|
| `tests/run_gun_sync_fixture.ps1` | 独立 case 准入、冻结输入、候选身份、编译和受控原生启动；严格枪/variant/owner 配对。 |
| `tests/GunSyncFixture.cs` | 双端原生流程、动作屏障、超时、证据和输入/测试状态恢复；未覆盖不能产产品 PASS。 |
| `tests/GunSyncFixtureActions.cs` | 真实 Gun/Controller 输入；特殊控制器独立驱动、设置后回读。不得直接写远端效果凑一致。 |
| `tests/GunSyncFixtureObservers.cs` | 源原生对象、接收端对象、网络、截图和原生调用分层记录；未知值是 NA，不作零值或成功。 |
| `tests/gun-sync/cases.json` | 保留 41 个 case 与原参数选择器；严格允许的资源/variant/owner 组合，不任意笛卡尔积。 |
| `tests/test_gun_sync_fixture.ps1` | 清单、输入、回执、结果分类及必要真源合同的离线正负控；实现与独立跑测分开。 |
| `tests/analyze_gun_sync_fixture.ps1` | `-RunDirectory` 分析双端身份、样本量、时序及独立帧耗时分位数；不自动判断音画或关闭 Issue。 |

### 已核入口

已实际读取新 runner 的 `param`、候选检查及结果写入，使用：

```powershell
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
& $pwsh -NoProfile -File tests/run_gun_sync_fixture.ps1 -CaseId gun-sync/cycle-magazine -GunId 38 -Variant default -Owner A -Observation Functional -ValidateOnly
& $pwsh -NoProfile -File tests/run_gun_sync_fixture.ps1 -CaseId gun-sync/cycle-magazine -GunId 38 -Variant default -Owner A -Observation Functional -CompileOnly
& $pwsh -NoProfile -File tests/run_gun_sync_fixture.ps1 -CaseId gun-sync/cycle-magazine -GunId 38 -Variant default -Owner A -Observation Functional -LaunchGame -CandidateManifest '<候选构建的result.json>'
& $pwsh -NoProfile -File tests/analyze_gun_sync_fixture.ps1 -RunDirectory '<本轮build子目录>'
```

以上是后续执行示例，本轮未运行。其他 case 按冻结清单选择确切 `GunId/Variant/Owner`，不承诺 `default` 对每把枪都准入。`-LaunchGame` 的 manifest 必须来自 `tools/build_review_candidate.ps1 -RetainCandidate` 的 `result.json`，runner 核候选字节与当前源/资源/引用身份。原生同时只跑一票；A/B 轮换按 `ownerRoles`，不能绕过角色准入。

`-ValidateOnly` 只是 `INPUT_VALIDATED_NOT_RUN`；`-CompileOnly` 是 `COMPILED_NOT_RUN`。原生终态是 `OBSERVED_REVIEW_REQUIRED`、`OBSERVED_PARTIAL` 或 `FIXTURE_ERROR`；所有 `productAcceptance` 都是 false。分析器的 `READY_FOR_CASE_REVIEW` 仍待逐票审查，`INCOMPLETE_EVIDENCE` 不是产品失败。外层状态不能掩盖任一端的 partial/uncovered。

既有 `tests/test_weapon_presentation.ps1` 抽取 Weapons/PlayerPresentation 真源运行替身测试；`tests/test_authored_audio_capture.ps1 -Journal -Transport -Playback` 是离线音频分层。真实路由回归经过 `tests/test_authored_audio_review.ps1 -Mode route`，不绕开父入口单跑薄脚本。它们均不能证明 Unity/Wwise 实机通过。`tests/run_real_play_probe.ps1` 没有 `GunCase`，本任务不改旧 runner，不把新 case 传给它。

## 验证与处置

每票均执行适用的五层，下面逐票补各自判据。不得用一种证据代替另一种：

1. 离线：新 `tests/test_gun_sync_fixture.ps1` 及逐票列明的既有入口；新增 codec 使用产品真源，不另写替身协议证明自身。
2. 原生：新 runner 的 Functional，证明输入真的触发并记录源/收实际对象、双方候选和资源身份。原生调用、截图请求、包数都不是完整视觉/听感结论。
3. 人工音画：逐票核资源、帧、锚点和启停；声音票必须真实 Wwise 输出加听感，不能只看 playingId、ACK 或调用计数。
4. 网络：同实例/装备 revision/源操作对齐，实测传输延迟与扣除后的表现残差分开。分析器的玩家 weapon 包统计不能代证 owned/敌人通道；缺该层样本诚实记录，只影响该票。仅原具名重连 case 要求一次真实重连，不追加链式恢复。
5. 性能：独立 `-Observation Timing`、同资源/操作数/窗口/画质，分析器报样本量及 p50/p95/p99/max。Functional 的详细观测开销不混作性能基线；Timing 不代证音画。额外对象/分配/队列计数只报实际已采项，不杜撰；不降弹量、关效果或追加所有票统一数值门槛。

审查处置与脚本状态分开：

- 产品失败：输入成立、双方身份对齐后违反本票原判据，保留最小原生复现，才执行对应条件性产品改动；用同一用例复跑。
- `FIXTURE_ERROR`：资源/协同/房间/角色不成立、构造/观察器异常、候选漂移或证据写入失败。修夹具，不记产品缺陷、不关闭。
- 缺样本：零行、未触发分支、无接收端实物、缺音画/网络/性能适用证据，记 partial/未覆盖并保持 open；不把零当通过。
- N/A：必须有具体资源绑定、原生启用门或私有作用域依据。未触发、未实现、缺资源/证据不自动变成 N/A，不删原 case/分母。
- 验收：只有本票原条件及适用分支成立，交主协调独立验收并由主线按授权处置。U 正确则不改协议；G 修对应接线或以原生证据反证静态判断。局部通过不代表整票或全游戏通过。

每轮跑测立即结算清理，保留结果、源码/DLL/资源身份及活跃失败最小证据，记录范围与前后占用。`local/` 只走既有 `tools/prune_local.ps1` 两段式；清理受阻记 BLOCKED，不换方式删除。本方案未产生运行副本/测试缓存，不清理其他会话文件。

## 执行与共享文件

第 0 步是主线程夹具交付和独立核验。以下是建议排期，不是关闭依赖；每个 U 在未针对该票修改的候选先跑，正确即可独立验收。

| 序号 | 票 | 分类 | 工作 |
|---|---|---|---|
| 1 | #215 | U | 弹匣/模块/装填 |
| 2 | #216 | U | 枪角/显隐/手状态 |
| 3 | #224 | G | 合法跨图集形态 |
| 4 | #225 | G | 双持主副枪 |
| 5 | #217 | G | 枪侧池/材质 |
| 6 | #218 | G | 壳/弹夹 |
| 7 | #219 | G | 灯及镜头作用域 |
| 8 | #220 | G | 枪音频来源 |
| 9 | #221 | G | 蓄力效果 |
| 10 | #222 | G | Beam枪口循环 |
| 11 | #227 | G | 独立子动画/粒子 |
| 12 | #226 | G | owned悬浮枪 |
| 13 | #223 | U | 合法挥击 |
| 14 | #228 | U | 装填出物 |
| 15 | #229 | U | 存魂/释放 |
| 16 | #230 | U | 吸入替身 |
| 17 | #231 | U | 星数/覆盖动画 |
| 18 | #232 | U | 锁定目标 |
| 19 | #233 | U | 友情对白 |
| 20 | #234 | U | Mimic源枪/恢复 |
| 21 | #235 | U | 敌人Gun事件 |

`src/EtgMultiplayerWeapons.cs`、`src/EtgMultiplayerPlayerPresentation.cs` 按领票顺序串行；`src/EtgMultiplayerPlayerShots.cs` 的 #218 和控制器归属改动串行；`src/EtgMultiplayerAuthoredAudioCapture.cs`、`Delivery.cs`、`Transport.cs`、`Playback.cs` 由 #220 建立枪来源后串行接入其他票。这里后面三个短名均指 `src/EtgMultiplayerAuthoredAudio` 同前缀文件。`src/EtgMultiplayerCompanions.cs` 与 `src/EtgMultiplayerCompanionsWire.cs` 由 #226 持有。World/Mod/Protocol 和下列建议文件同样串行。复用已交付接口即可，不要求所属整票先关闭，不阻塞独立票。

### 条件性共享接线

以下文件是后续原生失败后的建议落点，未在本轮新增。逐票引用“枪侧适配”时包含这张精确文件表，不是笼统的“相关文件”：

| 文件 | 具体动作 |
|---|---|
| `src/EtgMultiplayerGunPresentation.cs` | 建议新增最小具名采集/消费/退休适配；以枪实例、装备 revision、源操作和子效果身份归属，只建纯表现对象，不在接收端运行扣弹/伤害控制器。 |
| `src/EtgMultiplayerGunPresentationWire.cs` | 建议新增有界编码/解码与校验；只加已证实需要的来源、资源、操作、时间、挂点和启停字段，不预定空闲 opcode。 |
| `src/EtgMultiplayerWeapons.cs` | 复用 WriteWeaponFooter/BuildWeaponDescriptor 身份和同采样挂点；DisposeRemoteGunVisual/DisposeAllRemoteGunVisuals 联动退休。 |
| `src/EtgMultiplayerWorld.cs` | 新消息才登记 IsWorldPayload/HandleClientWorldPacket/HandleWorldPacket；沿来源、会话、楼层和认证转发边界。 |
| `src/EtgMultiplayerMod.cs` | 必要安装/tick/释放与 IsCompletePacket 形状闸门，不借接线重写主循环。 |
| `src/EtgMultiplayerProtocol.cs` | 仅格式确变时升级 Revision/作用域；不让旧 revision 解释不同长度。 |
| `src/EtgMultiplayerGunControllerEvents.cs` | 建议新增仅用于已证实的具名控制器断链，关联拥有者/枪/目标及确认结果；不广播私有 HUD、不重新施加伤害。 |
| `src/EtgMultiplayerCombat.cs` | 仅断链需要时复用 HandleEnemyHit/BuildHitAck 的序号、目标、实际伤害与去重，确认后交接一次。 |

## 逐票明细

### #215 cycle：普通弹匣、多模块、空枪与装填（U，序号1）

核对：`src/EtgMultiplayerWeapons.cs:171/289` 已有实时 sprite 与相位操作；`src/EtgMultiplayerPickupState.cs:48/243` 已有 ammo/clip/extra；`decompiled/Gun.cs:2843/5069` 是射击/装填分叉。不能写成只同步枪 ID。

本轮：`tests/gun-sync/cases.json` 登记以下三组；`tests/GunSyncFixtureActions.cs` 驱动真实扣动、半夹/空夹装填、打断及 alternateVolley；`tests/GunSyncFixtureObservers.cs` 分开采模块入口、拥有者 ammo/clip、源/收枪帧和 operation。

- `gun-sync/cycle-magazine`，2/15/38/51：单次/持续扣动、半夹/空夹装填、切枪打断；期待消耗、枪帧和起止一致，空枪不是有效射击。
- `gun-sync/cycle-sequence`，340/704/738：完整模块序列、装填、再一轮；期待原生入口顺序/计数与空夹边界一致。
- `gun-sync/cycle-trick`，96/176/363/381/394/395/464/519/823：实际装填切 alternateVolley 后射击；期待模式/枪图/装填结束与拥有者 HUD 一致。

后续仅失败才改：`src/EtgMultiplayerWeapons.cs` 的 GunPhase/UpdateOperation/采样消费；`src/EtgMultiplayerPickupState.cs` 仅修证实有误的 ammo/clip 应用顺序，不让远端模拟扣弹。Weapons 串行，其他票关闭不是前置。

验证：离线加 `tests/test_weapon_presentation.ps1`；原生逐枪/模式回读真实消耗；人工核装填起止/HUD；网络按同操作扣延迟；Timing 固定操作数报分位数。未触发实际模式是 fixture_error，零发射不等于空枪正控通过；无绑定分支须证据才 N/A。正确不改协议，按公共处置独立验收。弹体运动不纳入。

### #216 pose：枪角、枪自身显隐与手状态（U，序号2）

核对：`src/EtgMultiplayerWeapons.cs:774/791` 已有 75/105 度翻转滞回、采样挂点及旋转；`tests/WeaponPresentationTickTests.cs:55` 已有租约/显隐离线回归。

本轮：`tests/gun-sync/cases.json` 分锁向/冷却/手状态；`tests/GunSyncFixtureActions.cs` 在真实动作内转向、进入/退出冷却和用坏分支；`tests/GunSyncFixtureObservers.cs` 分别采 aim 与真实 gunAngle、renderer、Flip、手/根相对坐标。

- `gun-sync/pose-lock`，541/551/594/598/616/741：LockedHorizontalOnCharge 或 preventRotation 动作内转向；期待真实角和挂点一致，0.0625 世界单位内无持续脱手。
- `gun-sync/pose-cooldown`，656：冷却开始/结束、切走/切回；期待枪自身显隐，不把飞行弹体当枪。
- `gun-sync/pose-hands`，88/417/520/540/812/813：持枪/收枪及实际耗尽/用坏；期待单/双/无手和 HideBoth 正确。

后续：只有原生差异才在 `src/EtgMultiplayerWeapons.cs` 采真实角/自身显隐并消费；`src/EtgMultiplayerPlayerPresentation.cs` 组合拥有者整体显隐与枪自身状态，不强制复活 renderer。两文件串行，不改身体状态机。

验证：离线 weapon presentation 的量化/显隐回归；原生回读启用门；人工核手位与冷却短片；网络比较同采样时刻；Timing 固定转向/切枪。未进入动作是 fixture_error，缺角/截图是未覆盖，无绑定用坏分支才 N/A。副枪归 #225，Glaive 飞行不纳入。

### #217 vfx：独立开火/装填池与材质门（G，序号5）

核对：`decompiled/Gun.cs:3292/3315` 实际选择并 Spawn 池；`src/EtgMultiplayerWeapons.cs:967` 只建根 sprite；`src/EtgMultiplayerMeduziMuzzle.cs:105` 的专用范式不等于通用枪实现。

本轮：`tests/gun-sync/cases.json` 保留池/触发门；`tests/GunSyncFixtureActions.cs` 真射击/装填/打断；`tests/GunSyncFixtureObservers.cs` 区分根帧、独立 VFX、实际材质启用门、挂点/持续时间。

- `gun-sync/vfx-fire`，0/15/51/91：普通、多弹丸、最后一发与资源支持的特殊发射；期待正确池/数量/挂点/寿命，Lamp ID0 不无条件跳过。
- `gun-sync/vfx-reload`，149/380/550：普通/空夹装填和切枪；期待池出现/退休，旧效果不跟新枪。

后续：原生确认后在 `src/EtgMultiplayerGunPresentation.cs` 采真实 HandleShootEffects/装填池，纯表现消费/退休；`src/EtgMultiplayerGunPresentationWire.cs` 编码实际池资源、调用序号、源时刻/挂点；`src/EtgMultiplayerWeapons.cs` 提供装备身份与退休。公共接线串行；霰弹不按每个 Projectile 重播整池。

验证：离线选择/ID0/重复事件与旧 revision 负控并保留 weapon presentation；原生证明源池已触发后查收端；人工看资源/材质/寿命；网络按池调用去重；Timing 保持同池负载。构造未触发是 fixture_error，只有根帧是缺样本；无绑定/启用门关闭才 N/A。蓄力/Beam/出物各归本票以外原分工。

### #218 casing：开火抛壳、延迟与装填弹夹（G，序号6）

核对：`src/EtgMultiplayerPlayerShots.cs:636/647/680` 只有新弹丸首帧补壳，拒 slot0、40ms/距离去重；`decompiled/Gun.cs:3454/3470/5069` 是真实延迟和壳/clip 入口。

本轮：`tests/gun-sync/cases.json` 保留资源数量/延迟/挂点配置；`tests/GunSyncFixtureActions.cs` 两端分别开火、半夹/空夹装填和打断；`tests/GunSyncFixtureObservers.cs` 采真实壳/clip 事件及接收端残骸，不用 Projectile 数代替。

- `gun-sync/casing-host-client`，2/38/51：slot0 与客机开火；期待资源、数量、相对动画帧正确，无漏壳/双抛。
- `gun-sync/casing-reload`，2/38/51及原票适用参数：装填/打断；期待非零配置对应壳/clip，不能套开火补偿。

后续：`src/EtgMultiplayerGunPresentation.cs` 在 SpawnShellCasingAtPosition/SpawnClipAtPosition 采/消费；`src/EtgMultiplayerGunPresentationWire.cs` 编码类型/资源/数量或实例序号/源帧/锚点；`src/EtgMultiplayerPlayerShots.cs` 在新事件接管同一改动中退出对应首帧补偿，防双抛。PlayerShots 串行。

验证：离线 slot0/去重/单位/零配置；原生逐源事件对应收端创建；人工核出手侧与挂点；网络多弹丸不多抛；Timing 保留壳数。无抛壳帧输入属 fixture_error，只有包/弹体属缺样本，零配置有依据才 N/A。随机落点不要求像素相同，不改弹丸。

### #219 light：枪灯及镜头作用域（G，序号7）

核对：`decompiled/Gun.cs:3432/3446` 充能灯曲线和回基值，`4795/4830` 连续震屏起止；`src/EtgMultiplayerWeapons.cs:967` 无 Gun.light。

本轮：`tests/gun-sync/cases.json` 分充能灯、常亮灯、镜头作用域；`tests/GunSyncFixtureActions.cs` 驱动真实档位/取消/切枪/丢弃；`tests/GunSyncFixtureObservers.cs` 采实际灯与相机调用对象。

- `gun-sync/light-charge`，36/617/618/619/620/621/622/623/624/748：起蓄、档位/满蓄、取消/射击/切枪；期待共享灯曲线/位置/启停一致。
- `gun-sync/light-steady`，125/336/444/698/722：持枪/射击/切枪/丢弃；期待 baseLightIntensity=1 的常亮行为，不强造充能。
- `gun-sync/screen-gun-scope`，20/37：射手/观察者记录枪直接震动/震屏；先确定私有或共享，再判启停。

后续：`src/EtgMultiplayerGunPresentation.cs` 采真实灯状态、创建纯灯并退休；`src/EtgMultiplayerGunPresentationWire.cs` 编码灯资源/强度/显隐/挂点。镜头分支仍 U，只有原生证明共享且缺失才在前述适配补启停。

验证：离线作用域/范围/旧装备；原生实际曲线而非静态字段；人工看照明/相机；网络灯身份与延迟；Timing 同灯数/画质。未建立灯/档位属 fixture_error，只有基值属缺样本，私人观察者镜头有依据才 N/A。不广播全部私人镜头，弹体命中闪屏不纳入。

### #220 audio：玩家枪直接音、循环、逐词与混音（G，序号8）

核对：`decompiled/Gun.cs:2849` 设置 WPN_Guns；`src/EtgMultiplayerAuthoredAudioCapture.cs:75/142/246/308` 仅四类主机敌人动画；`src/EtgMultiplayerAuthoredAudioDelivery.cs:9/14/32` 既有 0xBF/C0 及严格 site，缺枪 switch；`Transport.cs:235/281` 原为敌人身份/客机收；`Playback.cs:61` 已有停止/注销/有界 hold。

本轮：`tests/gun-sync/cases.json` 分 core/custom/duck；`tests/GunSyncFixtureActions.cs` 驱动真实拾取、射击/空枪/装填、起蓄取消、词序及有效重装；`tests/GunSyncFixtureObservers.cs` 记录 PostEvent/SetSwitch、实际停止和听感引用，ACK 不作播放证据。

- `gun-sync/audio-core`，15/38/36/20：上述常规动作、切枪；期待正确 switch/事件、源端不双声、循环停。
- `gun-sync/audio-custom`，340/577/738：完整词序、装填重置、Recharge 重复按键；期待逐词/每次有效重装音，不按每弹重播整词。
- `gun-sync/audio-duck`，149/482/506/702 的4条 lowersAudioWhileFiring：开火后松开或切枪；期待混音恢复，不是换 BGM。

后续：`src/EtgMultiplayerAuthoredAudioCapture.cs` 增具名枪来源；`src/EtgMultiplayerAuthoredAudioDelivery.cs` 编码枪 owner/装备/操作与 switch，不伪装敌人 site/guid；`src/EtgMultiplayerAuthoredAudioTransport.cs` 认证客机上行、主机转发及 slot0，射手不回播；`src/EtgMultiplayerAuthoredAudioPlayback.cs` switch-before-event、对应租约停止/注销及适用 duck 恢复；`src/EtgMultiplayerWorld.cs` 接路由，`src/EtgMultiplayerProtocol.cs` 仅格式变更时升版本。四音频文件串行，复用 journal/可靠窗口/公平调度，不重做音频系统。

验证：离线加 `tests/test_authored_audio_capture.ps1 -Journal -Transport -Playback` 和适用 review 路由；原生 Gun 真实事件；人工必须 Wwise/听感；网络主客/slot0/重复送达；Timing 同事件负载。设备/采集未就绪是 fixture_error，只有调用/ACK 无听感是缺样本；无绑定事件有依据才 N/A。不等待复用此接口的其他票关闭。

### #221 charge：蓄力分档效果及取消退休（G，序号9）

核对：`src/EtgMultiplayerWeapons.cs:262` 已有 Charge；`decompiled/Gun.cs:3338/3365` 有延迟销毁和 old/new ChargeProjectile 效果处理，不是统一立即清空。

本轮：`tests/gun-sync/cases.json` 按真实 ChargeTime/UsesVfx/音频绑定；`tests/GunSyncFixtureActions.cs` 驱动每档前后、满蓄、阈值前松开/切枪与一次重连；`tests/GunSyncFixtureObservers.cs` 采实际档资源/池/附加音及唯一发射边界。

- `gun-sync/charge-levels`，36/41/37/390：逐档前/后松开、满蓄、取消；期待档位/枪帧/池/音与唯一发射边界一致。
- `gun-sync/charge-retire`，36/41：循环中断线恢复及换枪各一轮；期待旧池/音退休，新操作不被旧 Stop 误杀。

后续：`src/EtgMultiplayerGunPresentation.cs` 在 HandleChargeEffects 实际档切换采/消费，保留延迟销毁语义；`src/EtgMultiplayerGunPresentationWire.cs` 编码选中效果/操作而非预设必须新 chargeLevel；`src/EtgMultiplayerAuthoredAudioCapture.cs`、`Playback.cs` 复用 #220 枪租约。共享文件串行，已交付接口即可用。

验证：离线档位/取消/旧租约，适用音频回归；原生每档及真实重连；人工分档效果/真实听感；网络分旧新绑定；Timing 同充能时长。未达阈值/未重连是 fixture_error，只有 Charge 位无独立效果是缺样本；无绑定音/VFX有依据才 N/A。不追加过热或二次重连，不验生成后弹幕。

### #222 beam：持续光束枪口循环（G，序号10）

核对：`decompiled/Gun.cs:4761/4816` 开始/ClearBeams；`src/EtgMultiplayerPlayerMeshes.cs:242` 已有 Beam/mesh，不能报整条光束未同步。

本轮：`tests/gun-sync/cases.json` 绑定实际 Beam 模块；`tests/GunSyncFixtureActions.cs` 持续、松开、耗尽、切枪及40一次重连；`tests/GunSyncFixtureObservers.cs` 分开 Gun 调用、枪口池、声音和 Beam 本体。

- `gun-sync/beam-switch`，20/40/87/107/179/474：持续开火后各终止分支；期待枪帧、连续枪口池和音随同操作起止。
- `gun-sync/beam-reconnect`，40：开火中断线恢复、终止旧操作、再开火；期待旧循环不残留且不误杀新操作。

后续：`src/EtgMultiplayerGunPresentation.cs` 在真实 BeginFiringBeam/ClearBeams 采/消费/退休枪口池；`src/EtgMultiplayerGunPresentationWire.cs` 编码操作开始/结束及源时刻；`src/EtgMultiplayerAuthoredAudioCapture.cs`、`Playback.cs` 复用枪音频租约，不每 mesh 分片重播。与 #217/#220 串行复用，不等待整票关闭。

验证：离线操作/旧 Stop/音频租约；原生每把真实入口和终止；人工枪口短片与 Wwise/听感；网络一次真实重连分离租约；Timing 同持续时长。未进 Beam/耗尽属 fixture_error，只有光束线条属缺样本；无循环配置才 N/A。`src/EtgMultiplayerPlayerMeshes.cs` 只作引用，不改形状、长度、碰撞或命中。

### #223 melee：Hero Sword合法挥击（U，序号13）

核对：`decompiled/Gun.cs:2843` 的 IsHeroSword/冷却分支；`src/EtgMultiplayerWeapons.cs:171` 根帧已有；合法挥击不等于新 Projectile。

本轮：`tests/gun-sync/cases.json` 记资源/血量/冷却；`tests/GunSyncFixtureActions.cs` 设置并回读本轮血量后真实扣动/切枪；`tests/GunSyncFixtureObservers.cs` 采合法 HandleSlash、冷却拒绝、枪帧/VFX/SFX和有无剑气。

- `gun-sync/melee-hero`，417/574/813：满血/非满血、冷却中重复扣动、切枪；期待合法挥击的枪帧/握持/效果/声音一致，无 Projectile 仍可验挥击。574合法自然获取仍待证实，构造资源不冒称自然路线。

后续：只有差异才改 `src/EtgMultiplayerWeapons.cs` 短相位采样、`src/EtgMultiplayerGunPresentation.cs` 合法挥击效果或 `src/EtgMultiplayerAuthoredAudioCapture.cs` 有效挥击音；分别串行，不凭无弹体新增发射。

验证：离线区分无弹体挥击与冷却拒绝，加 weapon presentation；原生回读血量/冷却；人工挥击/持握/听感；网络按合法操作对齐；Timing 固定合法/拒绝次数。血量构造错误为 fixture_error，缺574路线证据保留未覆盖；无剑气只是不适用该弹体分支。不改伤害/碰撞/反射权限，不扩展 #17。

### #224 atlas：七条保留ID跨图集形态（G，序号3）

核对：`decompiled/Gun.cs:1032` 保留 ID 变形；`src/EtgMultiplayerWeapons.cs:416/517/859` 已采实际 hash，却按基础 ID 安装/绘制拒绝；`src/EtgMultiplayerScoreboard.cs:2350/2552/2601/2644` 已有实际图集优先和回退。

本轮：`tests/gun-sync/cases.json` 固定七边与正控；`tests/GunSyncFixtureActions.cs` 实际协同启停/原生合并；`tests/GunSyncFixtureObservers.cs` 采前后 ID/hash、拒绝原因、实物/持握与枪图 UI。

- `gun-sync/atlas-synergy`：8->535、33->741、38->505、42->816、175->648、340->649、380->737，逐边 base->target->base；期待同 ID 合法图集均安装/显示/持握/UI 正确，未知资源仍拒绝。
- `gun-sync/atlas-control`，2/128/142：2->685 同图集及128+142->609新ID；期待原实现不退化。

后续：`src/EtgMultiplayerWeapons.cs` 统一采集/安装/绘制的合法资源关系解析、revision 和旧资源退休，优先复用已有 hash/content；`src/EtgMultiplayerScoreboard.cs` 只在实证错 UI 时接实际形态；`src/EtgMultiplayerProtocol.cs`、`Mod.cs` 仅新增字段时同步版本/长度。后续修复配 `tests/WeaponDescriptorTests.cs` 和 `tests/WeaponPresentationTickTests.cs` 真源合法/非法关系、切回及旧 revision 回归。Weapons 串行，接口交付即可给其他票复用。

验证：离线合法边/未知图集/正控；原生七边和两正控；人工外形/持握/UI；网络装备 revision 和旧形态；Timing 同变形次数。协同未成立是 fixture_error，只有静态七边是缺样本；正控不能从分母删掉。不得无条件接受任意图集，不穷举胶带链，不重开 #14/#22。

### #225 dual：主副枪、互换与拆开（G，序号4）

核对：`decompiled/DualWieldSynergyProcessor.cs:121` 实际 PartnerGunID；`src/EtgMultiplayerWeapons.cs:171/416/791/1001` 当前单枪采/收/退休；`src/EtgMultiplayerPickupState.cs:222` 胶带是模块合并，不是双持。

本轮：`tests/gun-sync/cases.json` 固定两配对及 break；`tests/GunSyncFixtureActions.cs` 建真实协同、各自装填、瞄准、互换/拆开/重连；`tests/GunSyncFixtureObservers.cs` 两端按主副身份采实际枪，而非复制主枪样本。

- `gun-sync/dual-pair`，22/35、143/379：两真实双持对开火、分别空夹/装填、左右瞄准；期待各枪资源/帧/偏移/操作独立正确。
- `gun-sync/dual-break`，22/35：主副互换、失去协同/拆开、重连各一次；期待副枪退休不删主枪，单枪仍一把。

后续：`src/EtgMultiplayerWeapons.cs` 采 CurrentSecondaryGun，编码手别/装备身份与独立姿态操作，消费两个记录并按手别退休；`src/EtgMultiplayerMod.cs` 增必要副枪采样/长度闸门；`src/EtgMultiplayerPlayerPresentation.cs` 两枪显隐但不复活旧枪；`src/EtgMultiplayerWorld.cs` 仅独立消息方案加认证路由；`src/EtgMultiplayerProtocol.cs` 升变更格式版本。`tests/WeaponDescriptorTests.cs`、`tests/WeaponPresentationTickTests.cs` 后续补双枪/单枪/互换/退休真源回归。所有共享文件串行，复用 #224 已交付解析。

验证：离线两资源/空副枪/旧版拒绝；原生两配对全分支；人工两把实物/手位；网络手别/revision/一次重连；Timing 保持两枪负载。未成立双持/没观察副枪是 fixture_error，只有双弹流是缺样本。胶带不能代证，不改 Projectile 飞行/伤害。

### #226 hover：owned悬浮枪及寿命（G，序号12）

核对：`decompiled/HoveringGunSynergyProcessor.cs:217` 创建目标枪及 Position/Aim/Fire/寿命；`src/EtgMultiplayerCompanions.cs:523/538/597/610/669` 已有 key/退休但跳过非 PlayerOrbital；`src/EtgMultiplayerCompanionsWire.cs:30` 已有 0x9E/9F，不是 owned 全缺。

本轮：`tests/gun-sync/cases.json` 保留23条 hoverTriggerVariants；`tests/GunSyncFixtureActions.cs` 真实协同及各绑定 Trigger；`tests/GunSyncFixtureObservers.cs` 按每个 HoveringGun/owned 代理采资源/位置/aim/枪口/音/退休。

- `gun-sync/hover-constant`，16/30/90：单枪/多目标枪、持枪与实际 FireType；期待独立枪体/位置/朝向/效果/声音，不用弹丸代证。
- `gun-sync/hover-lifetime`，选择器 `hoverTriggerVariants` 23行：CONSTANT/ON_DAMAGE/ON_ACTIVE_ITEM 适用启停、到时/切枪/失去条件；期待无旧枪/循环音，原生无绑定 Trigger 才 N/A。

后续：`src/EtgMultiplayerCompanions.cs` 在实际创建登记创建者/目标索引，以新 kind 采真实位置/枪角，纯表现代理消费并沿 key 退休；`src/EtgMultiplayerCompanionsWire.cs` 明确新 kind/身份/位置角，不能拿 Orbital 相位冒充 aim。`src/EtgMultiplayerGunPresentation.cs`、`Wire.cs` 绑定 owned 子键枪口；`src/EtgMultiplayerAuthoredAudioCapture.cs`、`Delivery.cs`、`Playback.cs` 复用枪来源并区分子 emitter；`src/EtgMultiplayerProtocol.cs` 配套格式。此处短名均沿所在段完整前缀。Companions 独占串行，音频/枪适配也串行。

验证：离线23行/新kind/旧Actor-Orbital正控；原生每绑定适用Trigger；人工每枪实物与真实听感；网络专门对齐owned key而非主枪包；Timing 同枪数/寿命。Trigger未成立或只看主枪是 fixture_error，只有子弹是缺样本。SourceItem为空的原支持不重开，道具只作直接产枪输入，弹体后续不纳入。

### #227 children：待机子动画与枪身粒子（G，序号11）

核对：`decompiled/GunIdleVFX.cs:14` 独立动画/Flip/位置；`decompiled/GunderfuryController.cs:87` 等级资源；`decompiled/GunParticleSystemController.cs:63` Emit/画质门；`src/EtgMultiplayerWeapons.cs:967` 单根 sprite。

本轮：`tests/gun-sync/cases.json` 固定三类资源；`tests/GunSyncFixtureActions.cs` 待机/转向/开火/装填/切换与原生画质分支；`tests/GunSyncFixtureObservers.cs` 实采子 clip/frame/Flip/位置/显隐及粒子 Emit。

- `gun-sync/child-tachyon`，562：待机、左右、开火、切枪；期待子循环/位置/显隐正确。
- `gun-sync/child-gunderfury`，732/730/728/729：LV10无VFX负控、LV40/50/60具名idleVFX与形态切换；期待对应资源出现/消失。
- `gun-sync/child-planet`，597：原生支持画质下射击/装填/翻转/切枪；期待 TargetSystem 按开火/装填门和数量范围发射，低画质原生不发射不误判。

后续：`src/EtgMultiplayerGunPresentation.cs` 采精确子资源/状态及实际 Emit，纯表现消费/退休；`src/EtgMultiplayerGunPresentationWire.cs` 编码子身份/动画/局部姿态/Emit数量；`src/EtgMultiplayerWeapons.cs` 形态与实例退休联动。公共文件串行，不执行经验控制器或通用序列化对象树。

验证：离线资源/空绑定/画质/旧revision；原生三类分支；人工看子动画及粒子；网络按子身份对齐不求随机粒子像素锁步；Timing 保持等级/粒子数/画质。等级资源或门未建立是 fixture_error，只有根帧是缺样本；LV10为负控不删。Tachyon返回归 #42，经验逻辑不扩展。

### #228 reload-scene：装填出物与挖洞（U，序号14）

核对：`decompiled/SpawnObjectOnReloadPressed.cs:62` 真装填门/动画/延迟/对象分支；`decompiled/ShovelGunModifier.cs:86` 0.75秒挖洞与次数；`src/EtgMultiplayerPickupState.cs:243` 和 World 已有装备/出物交接，不能报世界奖励全缺。

本轮：`tests/gun-sync/cases.json` 绑定对象类型/延迟；`tests/GunSyncFixtureActions.cs` 真装填、打断、固定本轮挖掘计数/房间；`tests/GunSyncFixtureObservers.cs` 采源创建时刻/资源/锚点及世界或Projectile身份。

- `gun-sync/reload-fossil`，196：按 RequiresActualReload/AnimToPlay/DelayTime 装填与打断；期待枪动作/挂点/一次创建时序正确。
- `gun-sync/reload-shovel`，550：非空/空夹装填、固定 HoleVFX/计数及已绑定协同；期待0.75秒表现正确，奖励以 #10 实际结果为准。
- `gun-sync/reload-object`，149/380/702/737：各 ObjectToInstantiateOnReload；期待资源及出现/退休正确，无绑定有依据 N/A。

后续仅失败：`src/EtgMultiplayerGunControllerEvents.cs` 补具名触发/创建交接；`src/EtgMultiplayerGunPresentation.cs`、`Wire.cs` 补纯枪侧延迟VFX/挂点；`src/EtgMultiplayerWorld.cs` 只在已证实路由缺口接原权威创建/去重，不双造实体。共享文件串行，已有 #10 不重做。

验证：离线门/延迟/类型/重复；原生源触发后比交接；人工HoleVFX/枪口时序；网络同装填/创建身份；Timing同次数。房间/计数/门不成立是 fixture_error，只有掉落或根帧是缺样本。Projectile后交 #23，奖励交 #10，不自然找罕见奖励。

### #229 life-orb：存魂、释放与头顶/枪口效果（U，序号15）

核对：`decompiled/LifeOrbGunModifier.cs:39` 具名伤害上下文/full_idle/OverheadVFX/OnBurstGunVFX；`src/EtgMultiplayerCombat.cs:518/645/783` 已有确认结果；`src/EtgMultiplayerActiveEffects.cs:2989/3053` 通用回充不是目标上下文。

本轮：`tests/gun-sync/cases.json` 绑定595；`tests/GunSyncFixtureActions.cs` 真伤害/击杀、装填、空魂负控、切枪；`tests/GunSyncFixtureObservers.cs` 关联目标/确认/魂值/根帧及两挂点效果。

- `gun-sync/life-orb-soul`，595：一次具名目标伤害与击杀后装填、空魂负控、切枪；期待魂来源、full/empty帧与头顶/枪口VFX出现清理一致，不用任意累计伤害代替。

后续：只有断链才在 `src/EtgMultiplayerGunControllerEvents.cs`、`src/EtgMultiplayerCombat.cs` 交接同枪具名目标/实际伤害/击杀一次；`src/EtgMultiplayerGunPresentation.cs` 只补实证独立VFX；`src/EtgMultiplayerWeapons.cs` 只修实证根帧问题。共享文件串行，原伤害去重不变。

验证：离线上下文/重复/空魂；原生两端真伤害来源；人工full/empty与头顶/枪口效果；网络确认关联而非只看0x5F；Timing同目标/释放负载。直接写魂不能代证回调，缺目标/效果是未覆盖，空魂负控有原生依据。正确不改协议，不改伤害/魂阈值。

### #230 big-shotgun：吸入替身与一次回弹药（U，序号16）

核对：`decompiled/BigShotgunController.cs:43` TargetEnemies、0.5秒缩放旋转到 PrimaryHandAttachPoint、GainAmmo(1)；`src/EtgMultiplayerPickupState.cs:48/243` ammo已有；敌人消失不证明替身存在。

本轮：`tests/gun-sync/cases.json` 绑定601合法/不匹配目标；`tests/GunSyncFixtureActions.cs` 构造后真实装填；`tests/GunSyncFixtureObservers.cs` 分开主体/替身ID、资源/起点/手终点/时长及回弹药。

- `gun-sync/big-shotgun-reload`，601：TargetEnemies内一个目标和不匹配负控各装填；期待替身、手终点、0.5秒及一次加弹对应同操作，不在两端手工删除敌人凑结果。

后续：`src/EtgMultiplayerGunControllerEvents.cs` 仅补实证确认交接；`src/EtgMultiplayerGunPresentation.cs`、`Wire.cs` 采/编码/消费纯替身并退休，不复用身体包冒充；`src/EtgMultiplayerPickupState.cs` 只修实证覆盖一次GainAmmo结果的应用顺序。文件串行，不回放吸怪/伤害玩法。

验证：离线匹配/不匹配/重复回弹/终点；原生实际替身；人工0.5秒短片；网络装填/目标/替身关联；Timing同目标次数。正控不合法是 fixture_error，只有移除或ammo是缺样本；不匹配负控不能代证正控。既有敌人主体不重开。

### #231 punchout：星数与满星覆盖动画（U，序号17）

核对：`decompiled/PunchoutGunController.cs:88` OnHitEnemy fatal积星、满3星覆盖/消星；`src/EtgMultiplayerCombat.cs:518` 与 `src/EtgMultiplayerPlayerShots.cs:133` 已有权威结果/捕获，普通回充不能代证星回调。

本轮：`tests/gun-sync/cases.json` 分星档及清星；`tests/GunSyncFixtureActions.cs` 可重复目标真fatal后回读，再满星发射/真受伤/丢枪；`tests/GunSyncFixtureObservers.cs` 关联原Projectile、目标fatal、星HUD、预发射选择和覆盖动画。

- `gun-sync/punchout-stars`，539：0/1/2/3星逐档、满星蓄力发射、受伤/丢枪各清星；期待拥有者状态/入口/消星一致，观察者只验共享枪帧，不强制他人HUD。

后续：仅断链改 `src/EtgMultiplayerGunControllerEvents.cs`、`src/EtgMultiplayerCombat.cs` 的一次具名fatal交接；`src/EtgMultiplayerPlayerShots.cs` 只在实证缺原Projectile关联时补身份；`src/EtgMultiplayerWeapons.cs` 只修实证覆盖帧采/收。四类共享文件串行。

验证：离线fatal/重复/私有HUD；原生逐星档/两清星；人工HUD及满星枪帧；网络原发射/确认关联；Timing固定次数。直接写星只可作表现构造不证明回调，缺档保留open；观察者私有HUD可N/A。弹体生成后不验，不重开身体受伤。

### #232 predator：锁定目标、标记及发射输入（U，序号18）

核对：`decompiled/PredatorGunController.cs:25` 按aimPoint选目标/VFX/预发射LockOnHomingModifier；`src/EtgMultiplayerEnemyVisuals.cs:383` 受控副本存在不等于已证实无法锁定。

本轮：`tests/gun-sync/cases.json` 绑定543两个具名同房目标；`tests/GunSyncFixtureActions.cs` 改真实aim再开火/移开/切枪；`tests/GunSyncFixtureObservers.cs` 同帧采当前目标、标记和发射入口目标及作用域。

- `gun-sync/predator-lock`，543：两目标间移动准星、开火、移开/切枪；期待拥有者标记与入口目标一致、无旧标记，后续转向归 #23。

后续：只有原生断链才在 `src/EtgMultiplayerGunControllerEvents.cs` 映射既有敌人身份到本机目标；`src/EtgMultiplayerPlayerShots.cs` 只补丢失的预发射目标交接；`src/EtgMultiplayerGunPresentation.cs` 仅确认共享且缺失的标记才广播/退休，私有则不广播。文件串行，不重启敌人AI。

验证：离线双目标/无目标/作用域；原生真实选择链；人工标记位置与清理；网络只评共享层；Timing同两目标/切换次数。目标不可选或直接写弹体目标是fixture_error，只有弹体方向是缺样本；作用域未知仍U，不能自动N/A。

### #233 talking：友情对白、talkPoint与清理（U，序号19）

核对：`decompiled/TalkingGunModifier.cs:112/198/206` 独立TextBox、友情分段、OnDisable及四整数原生序列化；`src/EtgMultiplayerPickupState.cs:48`、`src/EtgMultiplayerRecoveryState.cs:78` 已有extra/原生恢复。

本轮：`tests/gun-sync/cases.json` 记录三个原生区间/四整数/可重复概率输入；`tests/GunSyncFixtureActions.cs` 固定测试实例输入后真实清房触发、转向/切枪/丢枪；`tests/GunSyncFixtureObservers.cs` 采实际对白、talkPoint、旧框清理及四整数回读。

- `gun-sync/mask-dialog`，338：三区间各一次可重复清房，再左右/切枪/丢枪；期待适用对白与挂点正确，旧框消失；四整数按 #22 既有合同，不自然跑20房。

后续：只有共享对白失败才用 `src/EtgMultiplayerGunPresentation.cs`、`Wire.cs` 传实际选词/挂点/启停并退休，不远端重掷概率；`src/EtgMultiplayerPickupState.cs`、`RecoveryState.cs` 仅在原生四整数传递/顺序实证失败时改。此处短名为相应完整前缀。共享文件串行。

验证：离线区间/概率/四整数；原生每区间真对白；人工内容/跟随/清框，适用声音另需听感；网络同清房/枪操作，不各自随机；Timing同触发/时长。概率不可重复是fixture_error，只有整数往返是缺样本，随机未抽到不是N/A。不改写已有恢复成功、不重开 #22。

### #234 mimic：指定源枪、补弹、解除与一次恢复（U，序号20）

核对：`decompiled/MimicGunController.cs:30/91/139` Initialize绑定源枪/锁枪、耗尽笑声自补、伤害或外部补满解除；没有IGunInheritable。`src/EtgMultiplayerRecoveryState.cs:259` 的通用恢复/拒绝不代证该对象引用。

本轮：`tests/gun-sync/cases.json` 分独立cycle分支和部分伤害恢复；`tests/GunSyncFixtureActions.cs` 真Initialize指定源枪、真耗尽/阈值/外部补满及一次重连；`tests/GunSyncFixtureObservers.cs` 采源枪库存/实例、锁、伤害进度、intro/laugh/outro、音画与接受/拒绝。

- `gun-sync/mimic-cycle`，734：指定源枪后耗尽自补、DamageRequired、外部补满分别独立；期待同拥有者锁枪/补弹/音画/切回，不随机另选源枪。
- `gun-sync/mimic-recovery`，734：源枪绑定+部分m_damageDealt保存后一次重连；期待明确支持合同、不悬空；若设计不支持须可见拒绝并保留库存，不能沉默称完整恢复。

后续：`src/EtgMultiplayerGunControllerEvents.cs` 只补实证具名交接；`src/EtgMultiplayerPickupState.cs` 若确认支持恢复才记可解析源枪库存身份/伤害/阶段；`src/EtgMultiplayerRecoveryState.cs` 验证后应用或可见拒绝，不传裸Unity引用；`src/EtgMultiplayerWeapons.cs`、`GunPresentation.cs` 仅修实证根帧/VFX；`src/EtgMultiplayerAuthoredAudioCapture.cs`、`Playback.cs` 复用枪租约处理实际intro/laugh/outro。均串行，不升级成全库存恢复任务。

验证：离线支持/拒绝/重复解除/音频；原生三cycle分支及真实一次重连；人工源枪/拒绝UI/音画听感；网络旧新装备与锁租约；Timing分别同窗口。未Initialize或重连不成立为fixture_error，只有selectedGun恢复属缺样本；设计不支持不是无证据N/A。保留阈值，不测链式重连。

### #235 enemy-gun：敌人Gun枪口、壳与声音（U，序号21）

核对：`decompiled/AIShooter.cs:677/715` 与 `decompiled/BeholsterTentacleController.cs:145/287` 是两种入口；`src/EtgMultiplayerEnemyVisuals.cs:383/541/864` 已有枪手栈；`src/EtgMultiplayerMeduziMuzzle.cs:36` 专线不代证通用Gun。主线程已将本票敌人观测与玩家字典分开，早期过滤限制不再作为当前结论。

本轮：`tests/gun-sync/cases.json` 保留75条enemyGunOwners、33个GunID及归组；`tests/GunSyncFixtureActions.cs` 分别构造AIShooter/触手小场景并真实Attack/ContinueAttack/停止及适用reload；`tests/GunSyncFixtureObservers.cs` 按enemyId/GUID/子枪关联真实枪口/壳/音。`tests/run_gun_sync_fixture.ps1` 仍用 CaseId/GunId/已声明Variant，适用时加该行 `-EnemyGuid`；严格ownerRoles，目标host-only，不在客机另造独立敌人。

- `gun-sync/enemy-gun-events`，选择器 `enemyGunOwners` 75行/33枪：按gunId、shouldUseGunReload、枪口/壳配置归组，AIShooter和BeholsterTentacle分别小场景；期待实际Gun起止/适用reload的资源/时序一致。无reload触手不强加装填。

后续：仅U复现后，`src/EtgMultiplayerGunPresentation.cs`、`Wire.cs` 采/编码/消费主机实际Gun事件，身份包含enemy及具体触手/shooter枪，沿该枪退休；`src/EtgMultiplayerEnemyVisuals.cs` 只提供既有挂点/退休绑定，不改身体相位；`src/EtgMultiplayerAuthoredAudioCapture.cs`、`Delivery.cs`、`Playback.cs` 补实证Gun直接site/switch/子emitter，复用敌人owner/租约防动画与Gun双播。公共World/Mod/Protocol只按必要新消息接线，文件串行。

验证：离线75行归组/来源/子枪/旧音频回归；原生两持枪者及每组适用事件；人工枪口/壳与真实Wwise听感；网络采敌人事件而非套玩家weapon延迟；Timing固定小场景负载。未成立触手/权限/观察器是fixture_error，静态归组不是样本；无reload/无壳配置具体行才N/A。75引用不是75新缺陷，不改身体/Boss旧票正文，不等待它们关闭。

## 交付边界

原关闭条件继续全部有效：当前候选/真实资源绑定、逐具名输入及参数分支、主客适用角色与源操作对齐、逐票判据与时序/音画证据、U先证实/G修复或反证、仅枪侧到射出/出物、结果/N/A/未覆盖及必要兼容回归。JSON 中保存的是原六条逐字文本，不以本文摘要取代。

现有实时sprite/phase/operation/挂点、ammo/clip/extra/胶带、原生恢复、0x5F回充、0x9E/9F owned、Beam/mesh、音频journal/租约和敌人枪手栈都保留。玩家与敌人身体不纳入，#17不提高优先级；罕见场景用专项夹具，不自然闯关、不穷举组合、不追加链式边界。

本工作只完成文档结构/输入一致性核对；没有原生、网络、音画或性能结果。阶段发布需引用主线 `delivery.json` 的实际独立结果和明确未覆盖，不能把本方案、准入、编译、OBSERVED 或分析就绪当作关闭证据。
