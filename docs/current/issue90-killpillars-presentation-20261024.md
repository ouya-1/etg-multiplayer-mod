# #90 杀戮石柱 Kill Pillars 四体→Kali 级别与眼尾 表现夹具（2026-10-24）

票：#90 [Boss表现] 杀戮石柱 Kill Pillars：四体到最后 Kali 的级别与眼尾
lane：hephaestus-90-a1；branch：wt/90-a1；worktree：G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-90-a1
base：6bb6385（本 lane 第一段 #90 合并后）；src epoch=1；src 冻结，未改产品代码；测试加载候选不部署正式插件。

本文件记录夹具与判据的**已提交**状态。原生实机结果必须由 prometheus 的两轴 GO 窗口回填到证据包
（build/lane-90-a1/native-90-<axis>-<UTC>/ 与 docs 更新），本 lane 不自行启动游戏，也不把离线通过当原生通过。

## 1. 夹具与窗口

驱动：tests/RealPlayBossPresentationKillpillars.cs（A=authority 生成并驱动原组件；B=client 只读产品表）。
实例：tests/projectile-instances/boss-presentation-killpillars.json（arena 准入 + argv + 收据布局）。
Case：tests/fixtures/boss-presentation/killpillars/killpillars.case.json；收据约束：同目录 receipt.schema.json。
分析器：tests/analyze_killpillars.py（--run <窗口目录> / --self-test）。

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
候选：local/issue4-20261024-044240026-ccd56dc8/EtgMultiplayerMod.dll sha256=0fb286ff…f84c08 / 4,365,824B（compile 门同一候选）。

## 2. 四阶段判据

- four：4 体存活、m_level 全 0、NumLivingStatues=4；A 记 4×4 LevelData 整表与入场期四体眼 sprite；
  B 记 4 个 etgm-statue 副本（guid/与 dummy 的 LevelData 一致性）与 0xB6 眼帧；0 级必须无战斗拖尾。
- three：真实 ApplyDamage 击杀 allStatues[0]；等 3 体 m_level==1 且 IsTransforming=false；A 记 level1 的
  EyeTrailVFX 与节点/点数、死亡体 actor/controller 退休、owner 表移除、存活 id 不变；B 记三副本 level1 拖尾视图
  （level/resource/nodes）与死亡副本 tombstone/removal；analyzer 按雕像名跨端对齐 level/resource/nodes 与死亡集合。
- two：击杀 allStatues[1]；同上，level2。
- last-kali：先把 allStatues[3] 真实伤害压到 ~50%，再击杀 allStatues[2]；A 在击杀前后各取血量验证 LevelUpCR
  的 75% floor（before<74% 且 after>=74%），单独记录 kaliTransformAnim、爆炸/烟花子物体、level3 EyeTrailVFX、
  idleSprite、IsKali、ForceRegenerate、三体退休与最后一体现存 id；B 记 Kali 副本 level3 视图与三个 tombstone。

同拍保证：B 在 three/two/last-kali 落 stage 行之前，先等对应死亡副本 tombstone/removal（有上限、不阻塞 A），
随后与 A 在 <stage>-recorded 屏障对齐，避免 B 的快照滞后把已对齐的窗口误判为跨端不一致。

## 3. 采信与边界

- 伤害/碰撞/权限不改：雕像死亡只走真实 HealthHaver.ApplyDamage(…Unstoppable…)；夹具不生成合成弹、不删 VFX。
- 玩家血量：#314 唯一口径（上限 100、掉血不补、RequestFixtureHealth/InstanceApplyFixtureHealth），teardown 还原。
- LevelUpCR 收尾会把雕像留在 StandStill（decompiled/BossStatueController.cs:315）；原 BossStatuesPatternBehavior 用
  SetActiveState(HopToTarget) 送回移动态（:263/:274）。夹具只重复这一公有转换并计数 stateNudges，否则逐级拖尾
  永远静止、无法记录。该计数随收据发布，供复核。
- productAcceptance=false、issueClosureEligible=false；性能只发布 p50/p95/p99/max 与 >50ms/>100ms 帧数，无阈值。

## 4. 原生结果（待回填）

| 轴 | 窗口目录 | GO 时间戳 | A status | B status | analyzer verdict | 备注 |
| --- | --- | --- | --- | --- | --- | --- |
| Motion | 待 prometheus | 待 | 待 | 待 | 待 | |
| Performance | 待 prometheus | 待 | 待 | 待 | 待 | |

回填时必须给出：两轴收据路径、analyzer 全文输出、四阶段 stage 行（级别/资源/节点数/死亡集合）、Kali 段
（floor before/after/max、transform clip、VFX 子物体、idleSprite）、UNCOVERED 清单原样、以及清理范围与前后占用。

## 5. 明确未覆盖（不折进通过）

- product-gap:client-boss-intro-gull-only（src/EtgMultiplayerBosses.cs:193-200/:588/:791）
- product-gap:statue-kali-transform-vfx（decompiled/BossStatueController.cs:322-355 vs src/EtgMultiplayerBossChildren.cs:235-238/:262-268）
- fixture-client-intro-eye-draw（arena 无客机本地 Boss 根，只测接收帧）
- arena-trigger-route（arena 无原生触发区，入场为显式 TriggerSequence）
- level-up-screenshake/lighting/audio（不在本夹具通道）
- 若实测子体名字离开 AK47/Shotgun/Uzi/DesertEagle，追加 product-gap:statue-child-identity-names

## 6. 离线门

- analyzer 自测（2026-10-24）：pass→PASS、fail-floor→FAIL_NATIVE、fail-resource→FAIL_NATIVE、missing→INVALID。
- compile-only（不带 -LaunchGame）：compile-1 与 compile-2 均 exit=0，token "COMPILE-ONLY NOT-LAUNCHED"；
  compile-2 时 driver 2,092 行 / 120,264B，ProbeAssembly 0 error（仅旧文件警告）。
- 收据结构：projectile-instance.json（role 汇总）+ receipts/cycle-1/<case>.json（每 case 每 role 一份，
  未选中写 SKIPPED(not-selected)）；字段与 receipt.schema.json 对齐。

## 7. 清理

native 两轴完成后按 AGENTS.md 清理：删除已无用途的 compile-* 输入副本、两轴中间副本与重复快照，保留两轴收据、
analyzer 输出、候选身份与轻量结论；记录清理范围与前后占用。worktree 与分支在签章/合并/native 全部结束后删除。
