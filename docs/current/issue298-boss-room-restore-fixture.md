# #298 Boss 房回卷/Intro/装饰恢复 夹具（lane 298-a1）

- 票：#298 [后续][Boss表现] 精准实机测试夹具：Boss 房回卷/Intro/装饰恢复
- lane：298-a1（owner=hephaestus-298-a1）| baseCommit 见 COMMIT-READY | src epoch=1 | wire Rev 不变
- 性质：**tests-only**。不改 src/**、不改协议、不部署正式插件、不替任何 Boss 表现票下结论。
- 参考边界：只参考 ETG-Gameplay-Dashboard 的**行为/API 面**（重开 Boss 房/回卷/跳过 Intro 的可见行为），
  夹具自写；未复制、未加载其代码/二进制/资源（GPL-3.0-only）。

## 1. 交付物

| 文件 | 作用 |
|---|---|
| tests/RealPlayBossRoomRestoreFixture.cs | 独立 BepInEx 插件夹具（GUID com.local.etg.bossroomrestorefixture）：argv/请求、自有 runtime 树守卫、main menu→新局→foyer 门→floor 1、FLOOR_BOSS 房发现、case×repeat 循环、cycle 收据/suite 收据、负控、INVALID/UNCOVERED 分类、done/fixture-error 落盘、退出 |
| tests/RealPlayBossRoomRestoreObserve.cs | 观测/差异 partial：装饰集合扫描（FlippableCover/MinorBreakable/TallGrassPatch/DecalObject/Light/Other + Door/BossTriggerZone）、Path V 前置核对与反射调用、Intro 逐帧相位/帧/剪辑/音乐/UI、off/on/mid 注入、fixture-replay 重放、装饰逐项 diff、仪器行、负控实现 |
| tests/run_boss_restore_fixture.ps1 | 运行器：-List/-ValidateOnly/-CompileOnly/-LaunchGame/-Analyze/-SelfTest；csc C#5 编译；候选 manifest 门；自有 runtime 树 + 正式存档备份/审计；**一个窗口内 3 次顺序启动**（每 intro path 一次）、等待每份 done、调分析器、清理 |
| tests/analyze_boss_restore.py | 机器复算：收据 v1 必填/硬性不变量、从快照独立重算装饰 diff、Path V 前置、Intro 三路径不变量、intro-trigger 与 pristine 规则、多 suite 片段汇总、N>=3、--self-test 正/负控 |
| tests/fixtures/boss-room-restore/cases.json | case 目录（intro-off/on/mid × repeats>=3，action=rewind，floorScene/seed/装饰/容差） |
| tests/fixtures/boss-room-restore/receipt-contract.json | v1 收据/快照字段、装饰 kind、diff reason、仪器行名、窗口形态（3 次启动）、intro-trigger/pristine 规则、证据口径（N 数）、负控名、INVALID 分类、UNCOVERED 必含项（引用 #297 DTO，不替代它） |

共享 DTO：tests/RoomSnapshotReceipt.cs 归 #297（namespace EtgMultiplayer.Tests，v1 冻结，已进 main）。
本 lane **只读引用**：编译直接用树内 DTO（不在工作树复制、不改、不入库），编译回执记 DTO sha256。
当前 DTO：36DC018F14699048636DDC2651B6495084EA1F45A2C80FD753E0DC07450CE7DF / 8,754 B。

## 2. 一次 native 窗口怎么跑（3 次顺序启动）

    pwsh -NoProfile -File tests/run_boss_restore_fixture.ps1 -CompileOnly      # 离线门（本 lane 执行）
    pwsh -NoProfile -File tests/run_boss_restore_fixture.ps1 -SelfTest         # 分析器正/负控（本 lane 执行）
    # native（prometheus，唯一槽；同一窗口内顺序 3 次启动，不并发、不做 ReturnToFoyer）：
    pwsh -NoProfile -File tests/run_boss_restore_fixture.ps1 -Case all -Repeats 3 -CameraView room -Seed 17317 -TimeoutSeconds 900 -LaunchGame -CandidateManifest <RetainCandidate manifest>

- 启动 1：intro-off；启动 2：intro-on；启动 3：intro-mid。每次启动=新 run，玩家首次进场触发**自然 Intro**。
- 每次启动 3 个 repeat：repeat 0 自然进场 + pristine 装饰基线（破坏→离房→Path V 前置→反射
  ResetPredefinedRoomLikeDarkSouls→重入→after 快照→逐项 diff）；repeat 1/2 用 reset 后新实例的
  GenericIntroDoer.TriggerSequence(player) **重放** Intro（instrumented），装饰基线标
  UNCOVERED(decoration-baseline-not-pristine) 且 damage=0，不参与恢复保真度。
- 预计窗内墙钟 5–7 min，上限 20 min（timeout 900 保留；到点截断记 INVALID(harness-truncated) 或如实 partial，不重跑刷样本）。
- 每次启动写 suite 片段；运行器落到 suites/<case>.json（3 份），分析器按 suitePartsMin=3 校验。
- 窗口 id：runner 接受 -NativeWindowId <id>（可选）。一次 window 内的 3 次启动共用同一个 id，
  只**顺序**复用同一个游戏窗口，不并发；id 写进 request.json / launches.json / run-result.json，
  便于外部 harness（prometheus）按窗口对账。未传时自动生成 window-<runId8>。

## 3. 收据与仪器（v1）

每 cycle 一份 SnapshotReceiptV1（A/cycles/cycle-<case>-<n>.json）+ 三份 RoomSnapshotV1
（A/cycles/snapshots/<case>-<n>-{baseline,after-rewind,intro}.json，sha256 入收据）；每次启动一份
SuiteReceiptV1（suite-result.json → suites/<case>.json）。硬性口径：schema=1、cameraView=room、
productAcceptance=false、uncovered[] 必填、inputRestored="NA" + inputRestoredNote=fixture-injects-no-input、
externalMonitoring 恒在（v1 tool=none/covered=false → uncovered 含 no-coverage）、roleA="A"、
roleB=null（v1 单进程）+ uncovered 含 B_SIDE_NOT_OBSERVED。

DTO 没有专用字段的仪器，复用 SnapshotDiffV1 行（契约见 receipt-contract.json）：

- item=reset-preconditions，observed=playerNotInRoom=..;visibility=..;hasGivenReward=..;visibilityAfterReset=..
- item=intro-skip-injection，observed=requested=<off|on|mid>;injectFrame=<n>;phaseAtInject=<n>
- item=intro-trigger，observed=repeat=<n>;trigger=<natural|fixture-replay|fixture-replay-unavailable>
- item=decoration-damage，observed=pristine=<true|false>;damaged=<n>
- 另含 boss-room-selection 信息行。

差异行：diffs[]{item,expected,observed,equal,reason}；reason 枚举见契约。分析器会从快照**独立重算**
装饰 diff 并与收据对账，夹具自己的结论不单独算数；intro-trigger 与 pristine 由分析器逐份复核。

## 4. 验收映射（票面 → 实现 → 判据）

- **Boss 房快照（灯/地面/王座/触手/门/贴花 + 入场相位/关键帧）** → 每 cycle baseline 快照：
  decorations[]、boss.phases/phaseFrames/clips/musicEvents、room/camera/entry；sha256 入收据。
- **回卷后逐项核对（存在/可见/材质/位置）** → after-rewind 快照 + 逐项 diff；action=rewind 即 Path V。
  判据：每个 baseline 行都有 diff 行；equal=false 必带 reason；分析器重算与收据一致。
- **Intro 三路径 off/on/mid（相位/镜头/UI/音乐起点）** → 每 path 3 份 cycle 收据：
  **Intro 相位 N=3/path（1 natural + 2 fixture-replay）**；off 相位非降序且含 4；on 注入后 <=8 帧到 4；
  mid 先在 phase>=2 注入再 <=8 帧到 4；分析器按 repeat 校验 trigger 类型，replay 绝不当作自然进场。
- **装饰恢复（存在/可见/材质/位置）** → **装饰恢复 N=1/path（仅 repeat 0 pristine）**；
  其余 repeat 的 damage=0 且标 UNCOVERED(decoration-baseline-not-pristine)，不参与保真度判定。
  每 case 必须有 >=1 份 pristine，否则分析器报 no-pristine-sample。
- **N>=3 独立收据** → 9 份 cycle 收据（3 path × 3 repeat）+ 3 份 suite 片段；runId/suiteRunId/caseId/repeatIndex 唯一。
- **机器可复算** → analyze_boss_restore.py 独立重算 + 不变量 + suite 片段对照，exit 0 才是 ANALYZED_REVIEW_REQUIRED。
- **UNCOVERED 诚实** → 见 §6；INVALID 分类落盘一次，不重跑。

## 5. 离线门（本 lane 交付前）

- tests/run_boss_restore_fixture.ps1 -CompileOnly exit 0（csc C#5；DTO sha 入 compile-result.json）。
- tests/run_boss_restore_fixture.ps1 -SelfTest exit 0：正控 9 份合成 cycle 收据 + 3 份 suite 片段零违规；
  负控 12 类全被拒（缺 candidateSha、productAcceptance=true、roleB 冒充、status=INVALID、inputRestored!=NA、
  observationDrops!=0、Intro 相位乱序、快照扰动、重复不足、pristine 无破坏、replay 冒充 natural、缺 suite 片段）。
- PS7 AST 解析 0 错；cases/contract JSON 可被运行器与分析器读取并通过 catalog 校验。
- git status -- src 为空（src 零改动）；wire Rev 不变；无正式插件/存档写入。

## 6. UNCOVERED（首版如实保留）

1. **B_SIDE_NOT_OBSERVED**：v1 单进程 role A；客机侧装饰可见性/Intro 表现留给后续 attempt。
2. **DECORATION_RESTORE_FIDELITY_UNPROVEN**：vanilla 正常路径用 onlyActors=true 重建 placedObjects
   （RoomHandler.cs:2772/2777/2782 + DungeonPlaceable.cs:428/449），非敌人装饰**不会**重建；
   「已破坏物能否恢复」只按观测记录为差异，不假定通过。地板/瓦片像素级材质、粒子/VFX 视觉、音频听感无采集通道。
3. **decoration-baseline-not-pristine**：repeat 1/2 的装饰基线已带伤（reset 不重建），
   只作过程记录，不参与恢复保真度；装饰恢复证据 N=1/path。
4. **fixture-replay**：repeat 1/2 的 Intro 由夹具调用 vanilla TriggerSequence 重放（instrumented），
   不是自然进场；自然进场证据 N=1/path，相位数据仍按同一套不变量校验。
5. **GatlingGullIntroDoer 独立相位机**：若随机到 Gatling Gull 房，Intro 记 UNCOVERED(gatling-gull-intro-uncovered)，
   不按 GenericIntroDoer 相位不变量判定。
6. **产品缺口（不改，仅登记）**：客机 Boss 入场动画只对 Gatling Gull 放开
   src/EtgMultiplayerBosses.cs:199-233/:588/:791 → UNCOVERED(product-gap:gull-intro-phase-machine)。
7. 24 Boss / #77–#121 逐票、3/4 人客机、Boss Rush 场景不逐一覆盖；本夹具是支撑，不替表现票下结论。

## 7. 清理

- 运行器只写 build/boss-restore-* 自有输出目录；native 运行后删除 runtime 的 BepInEx/、save/ 大件，
  保留 A/cycles/、suites/、done.txt、compile.log、launches.json、save-*-audit.json、run-result.json、analysis.json。
  正式存档只读备份 + 审计，不改不还原。
- 编译直接用树内 tests/RoomSnapshotReceipt.cs（#297 DTO），不在工作树复制、不改、不入库。
