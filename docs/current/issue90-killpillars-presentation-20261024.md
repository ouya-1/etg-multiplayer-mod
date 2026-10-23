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

## 4. 原生结果（Motion batch-4 产品 PASS；batch-3 为修复前诊断）

| 轴 | 窗口目录 | GO | A status | B status | harness | analyzer verdict | 备注 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Motion | native-90-motion-20261024-w3 | 2026-10-24 batch-3 | FAIL_NATIVE | FAIL_NATIVE | PASS（launched=2，76s，failures=[]） | FAIL_NATIVE（旧收据） | 修复前诊断；11 条失败全为夹具观测/期望 bug（见下表） |
| Motion | native-90-motion-20261024-w4 | 2026-10-24 batch-4 | NATIVE_OBSERVED_REVIEW_REQUIRED（passed=true） | NATIVE_OBSERVED_REVIEW_REQUIRED（passed=true） | PASS（launched=2，EtG=0） | **PASS failures=0**（窗后 analyzer） | 产品层 PASS；四 case 全 PASS |
| Performance | — | 暂缓 | — | — | — | — | 功能通过后再开（sisyphus 2026-10-24） |

w4 关键数字（原样来自两角色收据）：四阶段 four(levels 0/0/0/0) → three(1/1/1) → two(2/2) → last-kali(3)；
A hostReady=4、B clientReady=4；A eyes maxSpritesBySlot=[2,2,2,2]，B eyes clientRows ids={0,1,2,3}；
Kali seen=true level=3 transformClipSeen=true floorObserved=true health 150→225/300（max=300）、
explosionChildren=2、fireworkChildren=2、spriteSet=true；退役 stage dead removedFrame AK47=6495 / Shotgun=6811 / Uzi=7117，
ownerDrops actorRemoved/controllerRemoved=true；A/B failed checks=0；性能帧 A=2059、B=2064（p95≈16.8ms，本轴不判性能）。

身份解析（w4 有效性的关键）：w4 实际加载的是 4B41B945（baseline 507959b 的候选），并非 GO 声明的 107D3B8E；
但 `git diff --name-only 507959b a3c676b -- src` = 0，且两提交 src 子树 hash 同为 a97976ad…，即逐字节同一棵 src 树，
故 w4 的产品证据对当前 main 仍有效，不重跑 w5。启动器已堵住该缺陷：`-Candidate` 必填（无默认）、`-CandidateSha256` 必填，
启动前实测不符即 `NO-GO(sha-drift)` 退出、不启动游戏（正/负控见 §6）。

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

- product-gap:client-boss-intro-gull-only（src/EtgMultiplayerBosses.cs:193-200/:588/:791）
- product-gap:statue-kali-transform-vfx（decompiled/BossStatueController.cs:322-355 vs src/EtgMultiplayerBossChildren.cs:235-238/:262-268）
- client-level-without-authored-trail（某级 LevelData.EyeTrailVFX 为空时产品不发 0xB6 视图，该级客机 level 不可观测）
- fixture-client-intro-eye-draw（arena 无客机本地 Boss 根，只测接收帧）
- arena-trigger-route（arena 无原生触发区，入场为显式 TriggerSequence）
- level-up-screenshake/lighting/audio（不在本夹具通道）
- 若实测子体名字离开 AK47/Shotgun/Uzi/DesertEagle，追加 product-gap:statue-child-identity-names

## 6. 离线门

- analyzer 自测（2026-10-24）：**12 个控制全过**——pass/fail-floor/fail-resource/missing 四组静态夹具，
  另加 level-without-authored-trail(PASS)、eye-slot-uncovered、client-identity-short、trail-node-mismatch、
  retirement-empty、retirement-no-removed-frame（death 行与 stage dead 行都缺 removedFrame ⇒ FAIL）、
  kali-floor-missing、client-eye-short。
- compile-only（不带 -LaunchGame）：compile-5 exit=0，0 error，token COMPILE-ONLY NOT LAUNCHED；编译输入
  RealPlayBossPresentationKillpillars.cs sha256=8fb93315…f49d6803（与工作树一致）。
- 启动器（build/lane-90-a1/launch-native-90.ps1，现要求 -Candidate 必填 + -CandidateSha256 必填）：
  正控 -CandidateSha256=4B41B945…1001 → ValidateOnly candidateSha256Match=true、splatKeyCount=15、missingKeys=""；
  负控 -CandidateSha256=107D3B8E…（GO 声明值）→ 实测不符，抛 NO-GO(sha-drift) 且 EXIT=1、未启动游戏；
  缺 -CandidateSha256 → 参数绑定失败、EXIT=1。
- 收据结构：projectile-instance.json（role 汇总）+ receipts/cycle-1/<case>.json（每 case 每 role 一份，
  未选中写 SKIPPED(not-selected)）；身份新增 hostReady/clientReady，眼睛新增 maxSpritesBySlot，stage 行新增 levelKnown。

## 7. 清理

native 两轴完成后按 AGENTS.md 清理：删除已无用途的 compile-* 输入副本、两轴中间副本与重复快照，保留两轴收据、
analyzer 输出、候选身份与轻量结论；记录清理范围与前后占用。worktree 与分支在签章/合并/native 全部结束后删除。
