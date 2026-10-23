# 测试夹具共性问题清单（可复用）

用途：prometheus / hephaestus 领取任务后、动新夹具或跑新用例前先读本清单，避免重复踩坑；prometheus 在验收中发现「测试夹具共性问题」时用短句报 sisyphus，由 sisyphus 确认后追加进本清单（不改产品源码、不改票面）。

引用方式：新建/派发 prometheus、hephaestus 任务时，在 description 末或派工消息里写「开工前先读 docs/current/fixture-common-issues.md（已知夹具共性问题清单）」。

## FI-001 选角大厅（foyer）集合/寻路超时，导致进不了地牢、无本票读数
- 来源：#21 C21-A1（prometheus-21，2026-10-20 两轮实机，同一参数）。
- 症状：两轮均在进入地牢前卡住；System.TimeoutException: Combat native foyer entrance walk（tests/RealPlayProbe.cs:1152-1162，:1159 throw）；host 卡在 (20.5/20.6, 39.6)、path=0/0 约 50 s+；B 端已到门口 local=(37.8,56.3) 但无法集合进地牢；约 92–94 s 当场抛异常。
- 影响：A/B 两端 [occ-diag]=0、[room-pres]=0 → 门1 NO_SAMPLE，门2/3/4 未评估；按「夹具/超时失败」记（不计退回额度）。证据：build/issue21-live-a-20261020-030057/、build/issue21-live-a-20261020-030331/（prometheus-evidence-c21-a1.md、prometheus-evidence-manifest.json）。
- 复现参数：Combat native foyer entrance walk（tests/RealPlayProbe.cs:1152-1162）；两轮同参数、时间 03:01 / 03:04。
- 规避建议：需要进地牢的原生用例不要依赖该 foyer 走位集合；优先用已在室内的出生点或可重复直达入口；prometheus 遇到同类卡住保留 runner.log/result.json 与进程终态后短句报 sisyphus，不硬重跑。

### FI-003 damage 归因窗口假阴性（#45）
- 位置：tests/RealPlayInstantRoomInstance.cs:942-971 `OnInstantRoomDamage`，:953 要求 `diedFrame`/`firstFrame` == 当前 frame；`diedFrame` 实际由 DieInAir 前缀(:709-715)写入、OnDestruction(:796-799) 只补 ending；Move 内 ApplyDamage 与窗口时序错开。
- 症状：6 发 × 3 目标 healthBefore 99990→99940（每发 −10，共 60）证明原版 ApplyDamage 已落地，但夹具 damaged=0 → A 23 checks 2 错、exit 1。
- 证据：build/native45-motion-20261019-194306Z（Motion -Shots 6 -Seconds 20，exit=1、status=FAIL_NATIVE）；归因窗口假阴性，非产品缺陷。
- 规避建议：下轮 damage 判据改按 Move 实际帧 / 同 actor received 行 + health 差；不要用 diedFrame 窗口。

### FI-004 ambient VFX 观测根 ≠ 生成根（#45）
- 位置：tests/RealPlayInstantRoomInstance.cs:1265-1288 只在 Dungeon.transform 下按 tk2dBaseSprite 名计数；原版 SpawnManager.SpawnVFX 生成对象挂 SpawnManager.VFX（decompiled/SpawnManager.cs:19/:247-254/:412-417）。
- 症状：ambientObjects=0、ambientOutlived 恒 false；不是原版未生成。
- 规避建议：从 SpawnManager.VFX / SpawnVFX 入口取证（或在生成回调处记账），不要只在 Dungeon.transform 搜索。

### FI-005 Combat 房间走位超时 GatlingGullRoom05（#21 A1b）
- 位置：tests/RealPlayProbe.cs `WalkCombatRoom` / `WalkCombatRoute`（HEAD 5f6b773 附近；`Combat native room walk` 路径）。
- 症状：#21 C21-A1b（prometheus-21 非实现者单次跑，Out build/issue21-live-a2b-20261020-044238）A 端 `PROBE_FAILED A: FAIL combat progression incomplete; System.TimeoutException: Combat native room walk GatlingGullRoom05`；A 在战斗房推进阶段走位卡住超时，门1–4 读数未取得。
- 性质：夹具走位/覆盖被砍断（FI-001 同类），非产品失败；按 v4 计划只记不重试、不开 FIX3；C21-FIX2 + A1b 预算已用，下轮继续前必须先解决该走位。
- 证据：build/issue21-live-a2b-20261020-044238（result.json status=FAIL，failure=上述原文；productHash EB39B31E…）。

### FI-006 Boss actor 的 AIBulletBank 无可直接生成的普通 Projectile（#71）
- 来源：#71 Performance r2b（build/native71-perf-r2b-20261020-020325Z；HEAD a3bb5b9f、productSourceCommit 07dce08、status=FAIL_NATIVE、childExit=1）。
- 症状：Meduzi(Clone) 自身 AIBulletBank 经 #47 同款过滤 0 命中 → driver `RealPlayProbe.InstanceFatal`（tests/RealPlayProbe.cs:1618-1622）抛 `System.InvalidOperationException: the spawned actor's own AIBulletBank carries no spawnable original projectile`；Performance 轴无样本（native/A|B/projectile-instance.json 未生成），按 FAIL_HARNESS 记。
- 证据缺口：未公布 actor bank 逐条 Entry 扫描。tests/projectile-instances/meduzi-stone-eyes-wave.json:107 明确要求「公布 Entry/prefab/speed/逐发位置方向/存活峰值；bank 无可用 Entry 记 FAIL_HARNESS 并公布扫描」，本轮只有结论、没有扫描明细。
- 性质：夹具资源/绑定前置缺口，**非产品失败**；Boss bank 不能假定提供普通弹（窄过滤、特殊弹种、ramp、脚本弹都可能 0 命中）。
- 规避建议：真实背景弹改用 live EnemyDatabase 里的真实普通 Projectile（或走 #47 先例路径）；先公布 actor bank 逐条 Entry 扫描与拒绝原因，再作 FAIL_HARNESS 判定；禁伪造弹体、禁手工 Fire BulletScript。

### FI-007 共享 tests 树内他票 WIP 文件编译错误打断无关 runner（#71）
- 来源：#71 Performance r2（build/native71-perf-r2-20261020-015942Z；HEAD ceb49ed8、productSourceCommit 07dce08、status=FAIL_NATIVE、childExit=1）。
- 症状：native/inputs 冻结副本 `HelicopterLightningInstance.cs(1259,57): error CS0266: 无法将类型“float”隐式转换为“int”（是否缺少强制转换?）` → Probe 编译失败，native/ 下无 A/B projectile-instance.json、无两端读数，整轮落到 wrapper 层 FAIL_NATIVE。
- 性质：共享 tests 树里他人/他票 WIP 文件导致本票 runner 编译失败；**非本票产品/夹具判据失败**（该文件属他票待提交内容，证据冻结在当时快照）。
- 规避建议：跑前在槽内先做 `-CompileOnly` 自检；发现他票未完成/WIP 文件编译错误，先报 Lead（附文件:行+错误码），**不要重试硬跑**，也不要改他票文件。
### FI-009 共享 runner live-authorization schema 缺三旗字段（#90 Performance w4/w5）
- 位置：tests/run_real_play_probe.ps1:862-873 的 [ordered]@{mode='USER_AUTHORIZED_LIVE'; nativeIsolationVerified=$false; ... saveProtectionWaived=...} 固定字段表，未写 launchGame/userAuthorizedLive。
- 症状：#90 Performance w4（lane 违规窗）与 w5（prometheus 合规窗）的 live-authorization.json 均只有 8 键 / 611B；GO 七门槛②「三旗全 true」字面失败。实际 launcher splat 三旗=true、checker 三 true、mode=USER_AUTHORIZED_LIVE、saveProtectionWaived=true。
- 裁定：Lead 按 A（证据链）接受 w5 计入，但**不得写成“三旗齐备”**。修复排下一批 W-SHARED：在 :868 对象补 launchGame=[bool]$LaunchGame; userAuthorizedLive=[bool]$UserAuthorizedLive; 两个 bool（不改变行为、只补证），之后重跑窗口 gate2 才能字面通过。
- 证据：build/lane-90-a1/native-90-performance-w5-goa91c/live-authorization.json sha256=84e8889b57523378ee617363557573b7661d06c9518f2e8963184e35e45b427f；receipt-native-90-performance-w5-goa91c.json sha256=1b8c7b79d85d1ef608f2f4c126d31860d11661dfecc0ed395ba9955accdcdac2；native-90-performance-20261024-w4 的 audit-90-performance-w4.json。
- 规避建议：新票涉及 live-authorization 三旗时先查本清单；用 launcher splat + checker + mode + saveProtectionWaived 证据链并在收据注明 schema 缺口，不伪造字段、不宣称三旗齐备。
