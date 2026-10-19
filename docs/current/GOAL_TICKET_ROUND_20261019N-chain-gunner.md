# #238 GunNut_Chain 甩链锤客机卡顿 — N 轮（单敌真实攻击夹具 + 双端原生基线）

- 日期：2026-10-19（Asia/Shanghai）
- 关联：#238（主票，保持 open）；#23（总票，本轮记 N 轮）；#159（Chain GunNut 子动画通道，未派、未改，仍 open）
- 本轮范围：交付可独立运行的单敌真实攻击夹具及双端原生基线；复现与定位证据只记录事实，不把失败改写成通过。
- 产品源码改动：**0**（`git status src/` 为空；候选 DLL 由 HEAD `3e11d87` 用 `tools/build_review_candidate.ps1 -RetainCandidate` 构建）。
- 部署/发布：无。

## 1. 交付物（均在冻结清单内）

| 交付 | 文件 | 说明 |
| --- | --- | --- |
| 夹具驱动 | `tests/RealPlayChainGunnerInstance.cs` | 运行时按 EnemyDatabase 配置 selector 发现 `GunNut_Chain`（entry/prefab GUID 均为 `463d16121f884984abe759de38418e48`，不按 GUID 选择）；同一 `AICharacter`/`AIBulletBank`/真实 `AttackBehavior` 的 ShootPoint 上装 `BulletScriptSource`，由 prefab 自己的 `GunNutSpin1` selector 驱动；节拍取 prefab 的 `Cooldown`；10 次完整攻击；双端观测/Harmony 只读 |
| 用例配置 | `tests/projectile-instances/chaingunner-chain-spin.json` | `-etgm-projectile-instance chaingunner-chain-spin`；attacks=10、seconds=90（runner `-ProjectileSeconds` 上限，首跑前固定）、`fixture_health=20`；groups 四组 |
| 包装入口 | `tests/test_chaingunner_chain_spin_native.ps1` | 唯一原生入口；校验 product/config/driver/probe/runner 哈希，跑后 Assert-Peer→analyzer→receipt；默认 90/10/420 |
| 选项回归 | `tests/test_chaingunner_chain_spin_options.ps1` | 129 项，0 失败 |
| 帧分析 | `tests/analyze_chaingunner_frames.py` | 冻结规则 `238-chain-gunner-v1`；primary=`frame-times.tsv`，cross=`chaingunner-frames.tsv`；四窗 + between_attacks 辅助 |
| 观测器 | `tests/RealPlayProbe.cs`（ChainGunner 段） | 只读 Harmony：`HandleProjectileSnapshot`、`CreateRemoteProjectile` 前后 Stopwatch、`FrameWorkGovernor.TryConsumeCreate/NoteCreateDeferred`（可选）；两张表 `chaingunner-create-frames.tsv`/`chaingunner-create-events.tsv` |
| arena 接线 | `tests/RealPlayProjectileInstanceArena.cs`、`tests/run_real_play_probe.ps1` | 白名单 + 参数透传（单实例/arena/组件真实伤害与碰撞保留） |
| 驱动核查 | `docs/current/238-chaingunner-driver-verification-20261019.md` | Q1–Q5 文件:行号、运行时核对值、两处 fixture 缺陷根因、run1–run4 回执；SHA256 `53064EEB68A9880F30D0EE4A837F0FCCBA00F7261BA18AFE6B774563CDC2BC12` |
| 同步/创建链路判据 | `docs/current/238-chaingunner-sync-create-chain-20261019.md` | C0–C6/N1a/N1b/N2/N4；run2 只读应用见 `local/238-20261019N-c/run2-c0-c6-readonly.md` |

## 2. 冻结链与跑测

| 冻结 | 变化 | 结果 |
| --- | --- | --- |
| v1（`build/chaingunner-freeze-20261019-221819`） | 首冻：driver 2D876F1D/config 96604531/wrapper 4F3F831D | run1 `build/238-chaingunner-baseline-20261019-2221` FAIL_NATIVE：A[10][11] (isTellingBolas 被 `WasThrown()` 复位覆盖)、B[17] unbound=9（`BulletScriptSource` 自动 Start 多起 root 的 9 发初始化链弹）。失败全部归因 fixture 驱动，不是产品。 |
| v2（`build/chaingunner-freeze-v2-20261019-223211`） | driver 6BABE66F（两处修复）+ config A7E67B56 | run2 `build/238-chaingunner-baseline-v2-20261019-2235`：双端 validated/passed=true、26/26；wrapper 在 conclusions 的 `$type` 伪键上误判 5≠4 → FAIL_NATIVE（wrapper 解析 bug）。 |
| v3（`build/chaingunner-freeze-v3-20261019-223906`） | wrapper B72D3A78（过滤 `$*`） | run3 `build/238-chaingunner-baseline-v3-20261019-2242`：双端 26/26；wrapper `$attacks` 局部变量遮蔽脚本参数 `$Attacks`（PS 大小写不敏感）→ FAIL_NATIVE（wrapper bug）。 |
| v4（`build/chaingunner-freeze-v4-20261019-224713`，json SHA256 `3C1AAF651239ACF71010382030B67852DEE5A97CFB2A53D627631085920946D6`，md `2C04828CD2795D57DEA261F3502755975162D0865DF625BE8E4FFAB72B027EDE`） | wrapper F797B77F（`$attackRows` 7 处）+ options F2F96069（1 条直接相关断言） | **run4 `build/238-chaingunner-baseline-v4-20261019-2251`：wrapper 成功状态 `NATIVE_OBSERVED_REVIEW_REQUIRED`，native runner PASS，双端 26/26，analyzer 由 wrapper 执行。** |

- v1/v2/v3 清单与 run1/2/3 原始文件保留；四次跑测的 peer 语义证据在 run2/3/4 均全绿，wrapper bug 不影响 native 测量，但不把 FAIL_NATIVE 的 case 当验收通过。
- run4 身份：product `9D2FA938FD1C6A6DF06CF614D953E26EF77BC7057CD262CC3C6BF88C87B11CE7`；HEAD=origin/main=`3e11d87B14E85ABEDA74DFB8D33F7FE8941472C0`；driver `6BABE66F…F49192`；config `A7E67B56…483D3FEA`；wrapper `F797B77F…F6FA40142`；options `F2F96069…C66307F`；runner `797CE269…D6AB8EBC`；analyzer `B5643D2D…6F2470661`；probe `1E6384B9…8D9E95F2`；arena `E5931765…FC0E8AE2`；`build_and_run.ps1` `D2DC93E5…BE5174`。
- run4 独立回执：D 四项验收 `run4/238-four-criteria-acceptance-d.md` SHA256 `9B1EC952EA41AE9C2EC82F291AE15E4D1200C6D85CED75F26B9405AB4AC5AC7B`；B 只读验收核对 PASS（无问题清单）；C run4 最终确认 no-localization（C0/C4/C6 闭合、C1 无 CREATE 型、C3 GC-FULL、C2 本 run 无 deferred 样本、C5 NO-SAMPLE）。
- run4 关键证据 SHA：case-result `1B7727C2F405B435B70F92CA34AC708FAC4AD79408F678891DE5E2ACFD2A4DE9`；analysis `1E4D72439572F7532CB511474C95DD96DCD4970680AD912C67BD0FC460D8973B`；native result `35011CE8…DB86`（全 `35011CE833E2582733C3E968253CBE81A6C9CA3C9DA78AA1817F6E40EE81BB1B`）；source-hashes `113216068349ABEBBB63C6B86CB99378292E9AD3DA4CB66CF568A178E678DB86`；A peer `7BD499F12A6B12AC8302ED1412B6CE5AB36E9A5E2F0CA35607DB68DA15D1DE43`、B peer `456F81B019F6209C3110AE175B39557D936C47B40562B635FDD7552BAAE577D4`；A frame-times `0ED2AF247DBC5FB425615797D9108F17176BE78B99ADAD6B6AA88BB7558551EC`、B `A4EBE7DB014C10691A1DEE9BB9FBBF62D35DBD433CC66F915C202830FDA822FB`；A cross `6FB979F68C6B266E9CA4795032A83B6C37B92F2D1357680A2072DE4880BE5D31`、B `ADA2D1FC0F70713B804DB16B1BB797AC7F819666B1A36246EBC267DD9429DDF4`；D 独立复算 `independent-recompute-d.md` `0CA98A3A…F431AD`、`v4-consistency-check.txt` `75411BA6…15400E`、`run4-baseline-pass-summary.md` `FA529976…C5D35`。
- 回归：`compile-only`（真实源，含最终 driver/config）status COMPILE_ONLY/launched=0/failure 空；`options` 129/0；`motion-observation` exit 0；`test_projectile_instance_arena.ps1` 与 `test_probe_experience.ps1` 为 **HEAD 既有红**（前者断言旧 bashellisk 单实例门，HEAD runner 已多实例；后者断言旧 frame writer 尾部 `+ heapBytes);`，HEAD probe 已加 heapSize 列），非本任务引入，未改他人 harness。
- run4 cross join：A matched=18734、B matched=18818，`maxAbsMsDiff=0.0005ms`、`framesOverTolerance=0`。

## 3. run4 双端基线数字（primary=`frame-times.tsv`，规则 v1）

| 窗口 | A frames | A p50/p95/p99 (ms) | A max | A >100/>150/>250 | B frames | B p50/p95/p99 (ms) | B max | B >100/>150/>250 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| prep_load | 4826 | 5.453/7.197/14.513 | 3327.351 | 14/10/9 | 2626 | 5.299/7.683/25.705 | 4043.547 | 12/10/9 |
| first_attack | 628 | 4.814/5.921/10.330 | 115.748 | 2/0/0 | 684 | 4.823/5.636/12.095 | 106.235 | 1/0/0 |
| repeat_attacks | 5716 | 4.921/5.928/9.386 | 127.084 | 11/0/0 | 6107 | 4.864/5.761/11.160 | 123.684 | 9/0/0 |
| tail | 9282 | 4.661/5.512/8.914 | 135.115 | 18/0/0 | 9288 | 4.613/5.426/11.031 | 123.352 | 20/0/0 |
| between_attacks（辅助） | 2684 | 4.706/5.617/9.096 | 125.364 | 5/0/0 | 2345 | 4.628/5.444/11.625 | 124.126 | 9/0/0 |
| whole_run | 23136 | 4.825/6.419/9.386 | 3327.351 | 50/10/9 | 21050 | 4.742/6.022/11.466 | 4043.547 | 51/10/9 |

- 攻击窗（first+repeat）：A >100ms 13 帧、B 10 帧，**全部与 gc0/gc1/gc2 各 +1 的同一帧 GC 增量同帧**；>150/>=250 均为 0；逐攻 max A 113.9–127.1ms、B 106.2–123.7ms。
- whole GC：A 52 次、B 50 次（约 2.4–2.5s 一次、持续到 tail 空闲段）；`FRAME-SPIKE-CAPS maxGeneration=0`（每次整堆回收），长帧 heap 回收约 77–80MB。
- >250ms 仅在 prep_load 加载段（A 9、B 9）；`>=3` 连续长帧簇 A 2/B 1，均在加载段，不算 #238 战斗帧。
- observer：B `snapshot_received=140`、`replica_created=140`、`replica_deferred=0`、`createCallCount=140`、全 run `createElapsedMsMax=0.4268ms`；A `source_created=140`；双端 observer/frame/event drops 全 0。B 的 140 个 remote 与 A manifest 140 发逐一对上（10 攻 × 14：9 spin=8 link+1 ball、5 bolas=3 link+2 ball_trail）。
- 攻击真实性与候选：A `rootsSeen=10`、`attacksCompleted=10`、每攻 spin=9/bolas=5、`isTellingBolas=true`、`shouldThrowBolas=true`、140 个非零 worldId、`unboundSpawns=0`；B `rootsSeen=0`（不跑本地脚本）、`remoteReceived=140`、`remoteUnbound=0`、`duplicateSpawns=0`；B 10 个复制窗口均由 authority worldId 重建、每窗 `received=14`、10/10 收到至少 1 个（实为全部）。
- 双端 fixture health 20 → restored、arena `64540A3B`/roomIndex 0/identity 一致；正式存档审计无变更。

## 4. #238 四项验收（逐条，不合并）

1. **客机位置及甩链动作跟随主机** — 位置/同步层：**通过（仅攻击起点 anchor 一致）**（B peersSync：replica=`EtgmEnemy_0`、replicaKey=authority key 0、每次攻击起点 replica 位置与 authority 位置 worstDistance≈4.26e-06（tolerance 0.5）、10/10 攻击收到 authority worldId、攻击时钟 join residual≈22.8ms）。边界：本夹具主机敌人与玩家均静止，只验证复制体在攻击起点的位置一致；**未覆盖运动中/自然场景的位置跟随与“冻结副本”现象**（自然观察里客机副本坐标恒定，本夹具未复现该冻结）。
   **甩链动作视觉层：未覆盖→归 #159**（客机不跑 `GunNutSpin1`（B `rootsSeen=0`），B replica child animator present、renderer 采样 2304/2304 enabled，但 `replicaClip="idle_front"` 不是 twirl；A host child renderer 启用 3213 帧。链锤肢体动画通道归 #159，本轮不改不宣称通过）。
2. **攻击期卡顿** — **未通过/未定位修复**：本夹具 4 次双端跑测均未复现票面的“客机每 6.7s 450+250+250 三连”；攻击窗内 >250ms=0、>150ms=0；但仍存在双端周期性单帧 `~100–135ms`（约每 2.4–2.5s 一次），且全部与整堆 GC 增量同帧（`maxGeneration=0`），tail 空闲段同样发生 → 与甩链攻击无专属关系。C 的 §10 判据结论：**no-localization，不满足任何“可定位到 CreateRemoteProjectile/复制/广播路径”的命中条件**（C0 命中、C1 无 CREATE 型、C2 方向是长帧→预算推迟、C3 GC-FULL、C4/C6 闭合），因此本轮不发生 T7 产品修复。
3. **弹丸来源清楚** — **通过**：host manifest 10 攻 × 14 发（A 每攻 9 spin + 5 bolas，真实 bank/link/ball/ball_trail）→ 双端 worldId 一一对应：A 140 非零 id、B received=created=140、unbound=0、每攻 14/14、observer 四集合相等、`createCallCount=140`（140 created+0 false）、逐帧 0 违例、事件表 280 行、cross join 全匹配 0 超差。
4. **独立小测试** — **通过（夹具/入口/分析链）但 #238 仍 open**：`test_chaingunner_chain_spin_native.ps1` 一次真实双端跑测（run4）成功状态 `NATIVE_OBSERVED_REVIEW_REQUIRED`、native runner PASS、双端 26/26、analyzer 由 wrapper 执行；`options` 129/0；`compile-only` 真实源 COMPILE_ONLY/launched=0；`motion-observation` exit 0；已知 HEAD 红两项如实记录。这是“夹具本身可独立选择/运行/出结果”，不是 #238 攻击期卡顿已修复。

**两句单列（不合并）**：
- “不再稳定出现三连”：**在本夹具 4 次双端跑测中均未出现**；但这是受控单敌 90s 夹具，**不等于自然实机场景已消失**（自然场景/多敌/其它弹幕未覆盖）。
- “零 >100 ms 帧”：**未达成**（whole-run A 50/B 51；攻击窗 A 13/B 10；>150/>250 只在加载段）。

**#238 状态：保持 open**。理由：攻击期卡顿（第 2 项）未定位到可修复产品路径、未修复；客机甩链肢体动画归 #159；两项视觉/性能项未同时满足关闭条件。

## 5. 归因与边界（C 只读判据摘要，run2 与 run4 同形态）

- 长帧形态：整堆（非分代）GC 停顿；每次 GC pause mean ≈114.7ms(A)/115.5ms(B)，回收 ≈76MB(A)/71.6MB(B)，分配率 ≈30MB/s；A/B 各自独立周期、prep/tail 都有、攻击不改变频率 → 不是甩链攻击专属，也不是 product 的 create/copy 路径 CPU。
- create/receive 路径：B 唯一 5 个 defer（run2 ids 103–107）方向是“GC 长帧→预算推迟”，不是“创建导致长帧”；run4 全 run max createElapsed=0.4268ms。
- A 的 3 帧 `pluginFrame≈106ms`（run2）：2 帧与 GC 同帧（session 相≈GC 停顿，相位归因）、1 帧在 prep 段一次性 +18.4MB 且 host-only，B 无 pluginFrame>30 → 不构成客机可修复产品点。
- 未归因/未覆盖：① ~80MB/2.4s 堆波动与 ~30MB/s 分配来源未分离（game vs fixture，需隔离跑）；② 2 个非 GC ~103ms 帧（run2 有，run4 攻击窗已全为 GC 帧）；③ C5 remove/墓碑无样本；④ 仅 arena/单敌/10 攻/90s，不能外推 live 场景；⑤ 记录仪子任务已收口，本轮不重跑旧 A/B、不追加自然两层观察。

## 6. 清理与提交

- 本轮清理（2026-10-19 22:56–23:00）：4 个 run 目录 88+87+87+89=351MB → 12+11+11+12=46MB（删 native 游戏副本/BepInEx 副本/inputs/experience/截图与相机 TSV/正式存档备份 16MB/独立复算 10MB JSON，保留 case-result、analysis、peer JSON、frame-times、cross/create 表、realplay.log、复算 md）；删除 compile 目录 6 个（约 30MB/个）、options/freeze 中间目录与 regression 目录约 0.1GB；删除自建本地预览目录 `local/238-20261019N/analysis-preview-v2`（约 2MB）。本轮定向清理合计约 **0.58GB**（build 19572MB→19504MB，另首轮 run 副本回收计入 351→46MB）；保留 v1–v4 冻结清单（各约 1MB）与 run1–run4 轻量证据。`local/` 既有 2.6GB 内容属旧轮次（sync-implementation/session-history 等），不属本轮产物，未动；本轮新增回执均为小文本。
- 提交：`tools/sync_gitea.ps1 -Message "refs #238 ..."`（不关闭 #238）；HEAD=origin/main 核对见回执。
- Gitea：#238 评论四项验收与保持 open 的理由；#23 评论 N 轮记录；#159 不派、不改。

## 7. 接续建议

0. 已确认：本夹具两轮有效双端基线（run2/run4）均复现“周期性整堆 GC 100–135ms 单帧（约 2.4–2.5s 一次，双端，非甩链专属）”，未复现“450/250/250 客机三连”；需要把“fixture 未复现”与“需更接近 live 场景复现”分开记录。
1. 若继续 #238：需要更接近 live 的受控场景（多敌/真实房间流/legacy 弹幕负载）或另立“周期性整堆 GC 停顿（2.4s/~110ms，双端，非甩链专属）”性能票，先做隔离实验分离 game vs fixture 的 30MB/s 分配来源；不要直接把本夹具结果当自然实机已消失三连。
2. #159：客机链锤肢体/子动画可见性由该票负责，需要独立夹具入口。
3. 本轮夹具可直接复用：`tests/test_chaingunner_chain_spin_native.ps1 -ProductPath <候选> -Out <新 build 子目录>`（默认 90s/10 攻/420s，wrapper 自设 `ETGM_FIXTURE_HEALTH=20`）。
