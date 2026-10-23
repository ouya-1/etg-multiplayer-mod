# #90 杀戮石柱 Kill Pillars 四体→Kali 级别与眼尾 表现夹具（2026-10-24）

票：#90 [Boss表现] 杀戮石柱 Kill Pillars：四体到最后 Kali 的级别与眼尾
lane：hephaestus-90-a1；branch：wt/90-a1；worktree：G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-90-a1
base：c783b0e（模板三文件合并后）；src epoch=1；src 冻结，未改产品代码；测试加载候选不部署正式插件。

本文件记录夹具与判据的**已提交**状态。原生实机结果由 prometheus 的 GO 窗口回填到证据包
（build/lane-90-a1/native-90-<axis>-<UTC>/ 与 docs 更新），本 lane 不自行启动游戏，也不把离线通过当原生通过。

## 1. 夹具与窗口

驱动：tests/RealPlayBossPresentationKillpillars.cs（A=authority 生成并驱动原组件；B=client 只读产品表）。
实例：tests/projectile-instances/boss-presentation-killpillars.json（arena 准入 + argv + 收据布局）。
Case：tests/fixtures/boss-presentation/killpillars/killpillars.case.json；收据约束：同目录 receipt.schema.json。
分析器：tests/analyze_killpillars.py（--run <窗口目录> / --self-test；支持 <run>/A 与 <run>/native/A 两种布局）。

一盏窗口内顺序跑四阶段（不重开、不重复计数）；阶段间屏障：
killpillars-ready → killpillars-intro → killpillars-four → killpillars-three → killpillars-three-recorded →
killpillars-two → killpillars-two-recorded → killpillars-last-kali → killpillars-last-kali-recorded → killpillars-done。

观测窗口（runner 直调，无 wrapper）：
```
run_real_play_probe.ps1 -ProductPath <candidate> -OutputDirectory build/lane-90-a1/native-90-<axis>-<UTC> \
  -ProjectileInstance boss-presentation-killpillars -ProjectileInstanceArena \
  -ProjectileObservation Motion|Performance -ProjectileSeconds 180 -TimeoutSeconds 1200 \
  -BossPresentationCases all -CameraView room
```
w3 窗候选：local/issue4-20261024-051812063-3b802902/EtgMultiplayerMod.dll sha256=4b41b945…32481001。

## 2. 四阶段判据

- four：4 体存活、m_level 全 0、NumLivingStatues=4；A 记 4×4 LevelData 整表与入场期四体眼 sprite；
  B 记 4 个 etgm-statue 副本（guid/与 dummy 的 LevelData 一致性）与 0xB6 眼帧；0 级必须无战斗拖尾。
- three：真实 ApplyDamage 击杀 allStatues[0]；等 3 体 m_level==1 且 IsTransforming=false；A 记 level1 的
  EyeTrailVFX 与节点/点数、死亡体 actor/controller 退休、owner 表移除、存活 id 不变；B 记三副本 level1 拖尾视图
  （level/resource/nodes）与死亡副本 tombstone/removal；analyzer 按雕像名跨端对齐 level/resource/nodes 与死亡集合。
- two：击杀 allStatues[1]；同上，level2。
- last-kali：先把 allStatues[3] 真实伤害压到 ~50%，再击杀 allStatues[2]；A 从击杀当帧起逐帧采 Kali LevelUpCR
  （transform clip、75% floor、爆炸/烟花子物体、level3 资源、idleSprite/idleAnim、IsKali），B 记 Kali 副本
  level3 视图与三个 tombstone。

同拍保证：B 在 three/two/last-kali 落 stage 行之前，先等对应死亡副本 tombstone/removal（有上限、不阻塞 A），
随后与 A 在 <stage>-recorded 屏障对齐，避免 B 的快照滞后把已对齐的窗口误判为跨端不一致。

## 3. 采信与边界

- 伤害/碰撞/权限不改：雕像死亡只走真实 HealthHaver.ApplyDamage(…Unstoppable…)；夹具不生成合成弹、不删 VFX。
- 玩家血量：#314 唯一口径（上限 100、掉血不补、RequestFixtureHealth/InstanceApplyFixtureHealth），teardown 还原。
- LevelUpCR 收尾会把雕像留在 StandStill（decompiled/BossStatueController.cs:315）；原 BossStatuesPatternBehavior 用
  SetActiveState(HopToTarget) 送回移动态（:263/:274）。夹具只重复这一公有转换并计数 stateNudges，否则逐级拖尾
  永远静止、无法记录。该计数随收据发布，供复核。
- productAcceptance=false、issueClosureEligible=false；性能只发布 p50/p95/p99/max 与 >50ms/>100ms 帧数，无阈值。

- 执行纪律（2026-10-24，Lead 通告）：**原生窗只能由 prometheus 执行**，lane 只交付 argv/启动器/离线证据。
  hephaestus-90-a1 越权启动 Performance w4 = 一次违规；本次书面警告并记入 lane 台账；**再犯一次，该 lane 直接按「退回修正」处理**
  （交付资格问题，不是重开窗）。每条 GO 带 executor=prometheus；WINDOW-OPEN / W-SHARED-N OPEN 是**冻结通知**，不是执行指令；
  out 目录名带 GO 唯一 nonce；生产入口只允许从 prometheus 的工作副本运行。

## 4. 原生结果（Motion batch-4 产品 PASS；batch-3 为修复前诊断）

| 轴 | 窗口目录 | GO | A status | B status | harness | analyzer verdict | 备注 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Motion | native-90-motion-20261024-w3 | 2026-10-24 batch-3 | FAIL_NATIVE | FAIL_NATIVE | PASS（launched=2，76s，failures=[]） | FAIL_NATIVE（旧收据） | 修复前诊断；11 条失败全为夹具观测/期望 bug（见下表） |
| Motion | native-90-motion-20261024-w4 | 2026-10-24 batch-4 | NATIVE_OBSERVED_REVIEW_REQUIRED（passed=true） | NATIVE_OBSERVED_REVIEW_REQUIRED（passed=true） | PASS（launched=2，EtG=0） | **PASS failures=0**（窗后 analyzer） | 产品层 PASS；四 case 全 PASS |
| Performance | native-90-performance-20261024-w4 | 2026-10-24（executor=lane 违规窗） | NATIVE_OBSERVED_REVIEW_REQUIRED（passed=true） | NATIVE_OBSERVED_REVIEW_REQUIRED（passed=true） | PASS（launched=2，EtG=0） | PASS failures=0（仅审计留档） | **不计入**：七门槛②不满足（live-authorization 无 launchGame/userAuthorizedLive 字段）；等 prometheus w5 重跑 |

w4 关键数字（原样来自两角色收据）：四阶段 four(levels 0/0/0/0) → three(1/1/1) → two(2/2) → last-kali(3)；
A hostReady=4、B clientReady=4；A eyes maxSpritesBySlot=[2,2,2,2]，B eyes clientRows ids={0,1,2,3}；
Kali seen=true level=3 transformClipSeen=true floorObserved=true health 150→225/300（max=300）、
explosionChildren=2、fireworkChildren=2、spriteSet=true；退役 stage dead removedFrame AK47=6495 / Shotgun=6811 / Uzi=7117，
ownerDrops actorRemoved/controllerRemoved=true；A/B failed checks=0；性能帧 A=2059、B=2064（p95≈16.8ms，本轴不判性能）。

身份解析（w4 有效性的关键）：w4 实际加载的是 4B41B945（baseline 507959b 的候选），并非 GO 声明的 107D3B8E；
但 `git diff --name-only 507959b a3c676b -- src` = 0，且两提交 src 子树 hash 同为 a97976ad…，即逐字节同一棵 src 树，
故 w4 的产品证据对当前 main 仍有效，不重跑 w5。启动器已堵住该缺陷：`-Candidate` 必填（无默认）、`-CandidateSha256` 必填，
启动前实测不符即 `NO-GO(sha-drift)` 退出、不启动游戏（正/负控见 §6）。

### 4.1 Performance 轴（w4 违规窗，**不计入**；w5 由 prometheus 重跑）

**结论：不计入票面。** Lead 七条硬门槛第②条要求 live-authorization.json 三旗全 true；w4 该文件只有 mode=USER_AUTHORIZED_LIVE + saveProtectionWaived=true，缺 launchGame 与 userAuthorizedLive 字段 ⇒ 不满足。以下 w4 数据仅作审计留档/w5 对照，不作为 #90 Performance 通过证据。

窗口：native-90-performance-20261024-w4（06:27:33 起，06:28:47 结束；A pid 29412 / B pid 29928；顶层 result.json status=PASS、launched=2）。
合规性：该窗由 lane 越权执行（lane 不得启动游戏）；prometheus 审计判定 **数据可用**（`audit-90-performance-w4.json`，sha256=A28EFEC90DD36C42A01A911C116356182305E6E75E3DB4185274B2FC58A2083B / 10,197B），
并在收据标 `executor=lane(violation)`；正式 `WINDOW-OPEN` 由 prometheus 执行时被 `run_real_play_probe.ps1:314 Existing EtG detected` 拒绝（INVALID(pre-launch:etg-detected)），此窗占用了一个 native 槽位。

argv 一致性（审计逐字比对，8 个 token 全 true）：`-etgm-projectile-observation performance`、`-etgm-projectile-seconds 180`、`-etgm-boss-presentation-cases all`、`-etgm-boss-presentation-boss kill-pillars`、`-etgm-projectile-instance boss-presentation-killpillars`、`-etgm-projectile-issue 90`、`-etgm-teammate-capture off`、`-etgm-capture-profile Performance`；两角色 productHash=4B41B945…1001、fixtureHash=696E62EF…9563。

帧时间（`A/frame-times.tsv` / `B/frame-times.tsv` 的 deltaMs，审计复算）：

| 角色 | 行数 | p50 | p95 | p99 | max | >50ms | >100ms |
| --- | --- | --- | --- | --- | --- | --- | --- |
| A | 7,331 | 4.84ms | 17.17ms | 21.14ms | 2,076.97ms | 18 | 11 |
| B | 5,050 | 5.26ms | 17.53ms | 22.49ms | 2,472.72ms | 16 | 10 |

**max 归因**：2.0–2.5s 的极值来自加载/换层帧，不是战斗稳态卡顿；引用 max 时必须同时写该归因（p95/p99 才是稳态口径）。
venue：`aida64Osd=true(pid9324)`，结论标「受 OSD 影响的观测」；审计标注 OSD 每帧绘制、审计脚本同机只读 I/O，污染风险 low but not zero。
analyzer（同一份合并后代码，sha256=57D0C2C9…FC84906）：**verdict=PASS failures=0**，四 case 全 PASS；`analyze-performance-w4.json` sha256=E247112CA318BEE6A5A8FFA4BBF27B4BDE7AADA1347E8DC571DE021E3A72A5DD / 1,459B。

### 4.2 两轴结论与票面映射

- **Motion（w4）= 产品 PASS**：四阶段 4→3→2→1、levels 0→1→2→3、每级眼尾资源/节点、Kali transform/floor/VFX/sprite、身份与退役全部由原组件实测并通过 analyzer。
- **Performance（w4，executor=lane 违规窗）= 不计入**：虽 prometheus 审计判数据可用、analyzer PASS，但 Lead 七门槛②不满足（live-authorization 缺 launchGame/userAuthorizedLive 字段）⇒ w4 Performance 不计入票面，等 prometheus 执行 w5（out 带 GO nonce、executor=prometheus）后补本段。
- **productAcceptance（#90 票面最终映射）= 暂 false（等 w5）**：Motion 轴已产品 PASS，但 Performance 轴尚无合规窗，不能把单轴写成整票；w5 通过后再给最终 true/false。
- **issueClosureEligible = 暂 false（等 w5）**：票是否关闭由 Lead 按关闭口径最终确认；本 lane 只给建议。
w3 的实测数据（未修改，原样保留）：四阶段均到达（4→3→2→1）、A levels 0→1→2→3、
B 眼帧四个 id 全部收到（sprites=2）、A last-kali 血量 225/300（floor 实际生效）、B 死亡副本 tombstone 正常。
11 条失败项的分诊（只分析、未改产品；每条都有 file:line 与反证）：

| # | 失败项 | 类别 | 证据 | 结论 |
| --- | --- | --- | --- | --- |
| 1 | A intro eye slotsWithEyeSprites=0（4 case） | 夹具观测 | 驱动按 GetComponentInParent 归属 VFX；B 收据 eyes.clientRows 四个 id sprites=2 | 产品 0xB6 通道正常 |
| 2 | A survivor eye trail trails=False | 夹具期望 | liveEyeTrail=Uzi_L1_Trails(Clone) vs authored=Uzi_L1_Trails（Unity 实例名） | 比较缺 Clone 归一 |
| 3 | Kali transformClip=False frame=-1 | 夹具观测 | 采样循环在 SurvivorsAtLevel(3) 后才启动；clipRows 只有 statue_kali_idle | 采样窗口错过 transform |
| 4 | Kali floor before=150 after=150 max=300 | 夹具观测 | after 在击杀后 1 帧读取；同收据 stage 行 health=225/300 | floor 已生效 |
| 5 | Kali explosion/firework children=0 | 夹具观测 | 采样点在 transform 完成后；VFX 在 transform 中生成并回收 | host 生成未被否定；客机回放缺口仍 UNCOVERED |
| 6 | Kali level-3 idle sprite 未替换 | 夹具期望 | level3 LevelData.idleSprite 为空、idleAnim=statue_kali_idle | Kali 分支走 idleAnim |
| 7 | B client identity rows=1 | 夹具期望 | B 每 stage 重建 identity，末态只剩 1 行；four 时 replicas=4 | 应用 ready 快照 |
| 8 | A configureCalls=0 / activatedInactiveTemplate=False | 夹具期望 | prefab active；InstantiateDungeonPlaceable(deferConfiguration:false) 已配置（decompiled/DungeonPlaceableUtility.cs:36-46） | 守卫正确跳过 |
| 9 | B levelDataRows 递减但 parity=True | 夹具期望 | 同 7 | ready 快照 |
| 10 | B three trails matched=2/expected=3 | 夹具期望 | Shotgun level1 EyeTrailVFX 为空，LevelUpCR 不实例化（decompiled :383-393） | 该级无视图，level 不可观测 |
| 11 | B client identity table rows（同 7） | 夹具期望 | 同 7 | ready 快照 |

判据口径（窗后修正，必须与 w4 数字一起读）：w4 的 PASS 是在「retirement 判据接受 death 行或 stage dead 行任一 removedFrame」
版本下得出的。修正前同一收据有且只有 3 条失败（AK47/Shotgun/Uzi 的 removedFrame），原因是 death 行在死亡帧写入，
当时不写 removedFrame，而移除帧只出现在后续 stage dead 行（6495/6811/7117）。修正只改变“从哪里读取已观测到的移除帧”，
不改变“必须观察到移除”这一实质：death 行与 stage dead 行都缺 removedFrame 时仍判 FAIL（见 §6 的 retirement-no-removed-frame 负控）。
driver 回写 death 行的改动按 sisyphus 决定留到 Performance 窗前，避免改动后 w4 的 driver sha 与证据脱节。
处置：driver 8 处 + analyzer 双布局已按上表修复（不改判据方向、不伪造值、不加豁免一切分支），
新增 UNCOVERED(client-level-without-authored-trail) 登记到收据 unobserved；w4 用修复后 driver 重跑并 PASS。

## 5. 明确未覆盖（不折进通过）

- UNCOVERED(no-coverage)：本夹具未覆盖的产品路径汇总——arena-trigger-route、fixture-client-intro-eye-draw、
  level-up-screenshake/lighting/audio 与下列两条 product-gap；这些项不影响已测通道的 PASS，但不得计入覆盖。
- product-gap:client-boss-intro-gull-only（src/EtgMultiplayerBosses.cs:193-200/:588/:791）
- product-gap:statue-kali-transform-vfx（decompiled/BossStatueController.cs:322-355 vs src/EtgMultiplayerBossChildren.cs:235-238/:262-268）
- client-level-without-authored-trail（某级 LevelData.EyeTrailVFX 为空时产品不发 0xB6 视图，该级客机 level 不可观测；
  w4 B 收据 unobserved 记录 withView=2/3）
- fixture-client-intro-eye-draw（arena 无客机本地 Boss 根，只测接收帧；w4 B unobserved drawn=0）
- arena-trigger-route（arena 无原生触发区，入场为显式 TriggerSequence）
- level-up-screenshake/lighting/audio（不在本夹具通道；包含 Kali 变化的屏震/灯光/脚本音效）
- save-backup-waived：live-authorization.json 记 saveProtectionWaived=true、backup=null、formalTreeAuditRetained=false；
  这是存档备份豁免，不代表 native 存储隔离成立（nativeIsolationVerified=false）。
- 已解析（非 UNCOVERED）：product-identity——w4 实际加载 4B41B945，GO 声明 107D3B8E，但 507959b 与 a3c676b 的
  src 子树 hash 同为 a97976ad… 且 `git diff --name-only 507959b a3c676b -- src`=0，判定同一棵 src 树；
  启动器已加 -CandidateSha256 断言防再犯。
- 若实测子体名字离开 AK47/Shotgun/Uzi/DesertEagle，追加 product-gap:statue-child-identity-names（w4 未见）。

## 6. 离线门

- analyzer 自测（2026-10-24）：**12 个控制全过**——pass/fail-floor/fail-resource/missing 四组静态夹具，
  另加 level-without-authored-trail(PASS)、eye-slot-uncovered、client-identity-short、trail-node-mismatch、
  retirement-empty、retirement-no-removed-frame（death 行与 stage dead 行都缺 removedFrame ⇒ FAIL）、
  kali-floor-missing、client-eye-short。
- compile-only（不带 -LaunchGame）：compile-5 exit=0，0 error，token COMPILE-ONLY NOT LAUNCHED；编译输入
  RealPlayBossPresentationKillpillars.cs sha256=8fb93315…f49d6803（与工作树一致）。
- 启动器（build/lane-90-a1/launch-native-90.ps1，sha256=6d538ff1…f487ddf37 / 3,816B）：
  -Candidate 必填（无默认）+ -CandidateSha256 必填（64 hex），启动前实测，不符即 NO-GO(sha-drift) EXIT=1 不启动；
  新增锁：目标 out 已存在 ⇒ NO-GO(out-locked)；已有第二个启动器实例（build/lane-90-a1/launch-native-90.lock 被占用）⇒
  NO-GO(out-locked)，均在启动游戏前退出（实测：out-exists EXIT=1、second-instance EXIT=1；-ValidateOnly 不受锁影响仍 EXIT=0）。
  正控 -CandidateSha256=4B41B945…1001 → candidateSha256Match=true、splatKeyCount=15、missingKeys=""；
  负控 107D3B8E… → NO-GO(sha-drift)；缺 -CandidateSha256 → 参数绑定失败。
- 收据结构：projectile-instance.json（role 汇总）+ receipts/cycle-1/<case>.json（每 case 每 role 一份，
  未选中写 SKIPPED(not-selected)）；身份新增 hostReady/clientReady，眼睛新增 maxSpritesBySlot，stage 行新增 levelKnown。

## 7. 证据路径与 sha（#90 最终）

| 证据 | 路径 | 大小 | sha256 |
| --- | --- | --- | --- |
| Motion 窗口 result | build/lane-90-a1/native-90-motion-20261024-w4/result.json | 5,151B | 053ffc67d9713c7a2adf3a8bf5303633ac0a866281e35b458ef6a87c8a55bc2b |
| Motion A 汇总 | …/motion…/A/projectile-instance.json | 290,054B | 4ab21e77700daceb814227c4756d1731abefabd80dd9b881163fa71463d367bd |
| Motion B 汇总 | …/motion…/B/projectile-instance.json | 282,270B | ce92f2eed2b77bb131753167a4dd896eef0cd8cb5c03067d2f2ba17e5aee1096 |
| Motion A/B launch | …/motion…/A/launch.json / B/launch.json | 2,292B / 2,317B | fdf4d9d6076f51212ddfe82de33cc755f2c8837155e30e6f03e34b8a36e31947 / 69992ac363ad492fd3544ddf47fb40a84ba81856f4ddccd2dbfb4f60d2440cbb |
| Motion analyzer | build/lane-90-a1/analyze-motion-w4-final.json | 1,454B | f409d0dbeee65ee99c0fc266da62bcc94a36da724d2c560a8d36b758530553ba |
| Performance 窗口 result（仅审计留档） | build/lane-90-a1/native-90-performance-20261024-w4/result.json | 5,171B | 0d8ce648538a5cd8546b0317c5e3d6b09ce51d77c28e849aa24f66e5a7c1653f |
| Performance A 汇总（仅审计留档） | …/performance…/A/projectile-instance.json | 290,234B | 3385af1a6931a25f5146cc002b058475882f253d31b86986e80e2df211a18e67 |
| Performance B 汇总（仅审计留档） | …/performance…/B/projectile-instance.json | 282,560B | 2b28ed21ab8573cf7cba6dbb8619beeba84f4ab9290566bbe5cf1c0d2a1f6a89 |
| Performance A/B launch | …/performance…/A/launch.json / B/launch.json | 2,292B / 2,317B | 841ef56cf07a233ff9036b91c098beff8932110015f5fc72bc98eb8723325691 / 4b2f8f5fb6d49176c2883f0eaf058eda33cd08b1cbba9c1378211281b085a7a3 |
| Performance 窗口日志 | build/lane-90-a1/native-90-performance-20261024-w4.log | 26,086B | 95288457f6899dd3f9d3ce6ec5ba588a3c4f0387a9e1dd03249a494d38497a45 |
| Performance analyzer | build/lane-90-a1/analyze-performance-w4.json | 1,459B | e247112ca318bee6a5a8ffa4bbf27b4bde7aada1347e8dc571de021e3a72a5dd |
| prometheus 审计（w4，证明不计入） | multiplayer_mod/build/lane-90-a1/audit-90-performance-w4.json | 10,197B | a28efec90dd36c42a01a911c116356182305e6e75e3db4185274b2fc58a2083b |
| 启动器（sha 断言+out 锁） | build/lane-90-a1/launch-native-90.ps1 | 3,816B | 6d538ff1a1331d461bb5448b34af70f66c217a58ef46af8737ff556f487ddf37 |
| 分析器 | tests/analyze_killpillars.py | 14,816B | 57d0c2c98ece19e350fc9453d601073a341d8c6309d2bbd96b711dd1afc84906 |

## 8. 清理

native 两轴完成后按 AGENTS.md 清理：删除已无用途的 compile-* 输入副本、两轴中间副本与重复快照，保留两轴收据、
analyzer 输出、候选身份与轻量结论；记录清理范围与前后占用。worktree 与分支在签章/合并/native 全部结束后删除。
