# #92 枪龙 High Dragun 表现夹具 —— 交付说明（2026-10-24，lane hephaestus-92-a1）

票：[#92](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/92) ｜ 票面测试 ID `boss-presentation/dragun-normal` ｜ 实例 ID `boss-presentation-dragun`
计划：docs/current/issue92-dragun-plan-20261024.md ｜ 定位：docs/current/issue92-dragun-locate-20261024.md
本文件只记录**实测过的事实**；原生结果未回前，票不关、不写产品验收结论。

## 1. 身份

| 项 | 值 |
| --- | --- |
| worktree | `G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-92-a1`（分支 `wt/92-a1`） |
| HEAD | `d5c2662` |
| base | `9cd7d1a`（= 当时 main，已 rebase；未动 main、未 push） |
| patchHash（`git diff --binary base..HEAD -- src tests`） | `74d162a3038ba25cac73bf054b5c7f42a69a6ed3c1af003c3c688e4cc2b9eb30` / 176,300 B / 15 文件 |
| 交付文件 | 17 个（驱动、analyzer、wrapper、instance json、cases/schema/README、4 组 golden、locate/plan/本文件） |
| 编译产物 | `RealPlayProbe.dll` 4,715,008 B / `d51a695c66b62aab074527008bc05dd296b6ea57781d0ed5f526e9f16397ae9a`（`build/lane-92-a1/compile-1`，编译后已清理） |

## 2. 离线门（全部实跑）

| 门 | 命令 | 结果 |
| --- | --- | --- |
| PS7 语法 | `[Parser]::ParseFile(tests/test_boss_presentation_dragun_native.ps1)` | **0 error** |
| wrapper 静态校验 | `-ValidateOnly` | **exit 0**，`VALIDATION_OK`：barriers=6、原生入口检查 11 项、analyzer selftest 4/4 |
| analyzer 正负控 | `python tests/analyze_dragun_receipts.py --self-test` | **PASS**：pass→PASS、fail-intro→FAIL_NATIVE、fail-death→FAIL_NATIVE、invalid-missing→INVALID |
| fixture JSON 契约 | instance/cases/schema/golden cells 交叉核对 | **PASS**（0 问题） |

## 3. 编译门（COMPILE-DONE）

- 做法：worktree 内临时 `git apply` 共享登记 patch → wrapper `-CompileOnly`（**不带** `-LaunchGame`）→ `git checkout --` 还原三个共享文件（已核与 base 零差异）。
- 结果：wrapper exit **0**、runner `status=COMPILE_OK` / `runnerExit=0`、`error CS` = **0**、本驱动 **0 warning**。
- 首次编译失败原文（已修，留档）：`RealPlayBossPresentationDragun.cs(599,24): error CS0103: 当前上下文中不存在名称"bpDrCaseClock"`（2 处大小写笔误 → `BpDrCaseClock`；同时删除 2 个未使用字段后重编干净）。

## 4. 共享登记（第二段，未提交，等 W-SHARED-16）

`build/lane-92-a1/shared/w-shared-16.patch`：sha256 `d546ef478fe5832e04235e324aead29f448df52f717c00218ed96b04b538063b` / 16,121 B / 107 行；base `9cd7d1a` `git apply --check` = OK（+21/−4，4 处 − 均为同一长行原位加长）。

临时 apply 后实测（10 处锚点全部到位）：

| 文件 | 位置 | 实测 |
| --- | --- | --- |
| `tests/run_real_play_probe.ps1` | :240 observation allowlist / :253 arena allowlist / **:948 `-cin` 转发数组** / :1000 per-instance argv（`'-etgm-boss-presentation-boss','dragun'`） | `grep -c 'boss-presentation-dragun'` = **4** |
| 同上 | :631 源清单 / :789 csc 源清单 | `grep -c 'RealPlayBossPresentationDragun.cs'` = **2** |
| `tests/RealPlayProbe.cs` | :537 每帧采样派发 / :1886 check 协程派发 | `BossPresentationDragunMode` = **2** |
| `tests/RealPlayProjectileInstanceArena.cs` | :163 实例常量 / :604 Admission | `BossPresentationDragunInstanceId` = **2** |

未删除或改写任何既有 lane 条目（append-only）。

## 5. 夹具事实口径（避免把不可失败的项当通过）

- 白闪：`Pixelator.fade` 是白屏比例（1=清屏、0=全白，decompiled/Pixelator.cs:2651-2703），判据为 **fadeMin ≤ 0.25**（早期写法的 `fadeMax≥0.5` 恒真，已删除）。
- 裂纹材质：逐帧读**实时**实例材质（`DragunCracktonMap` 与死亡 ramp 都用 `renderer.material` 新建实例，缓存引用会僵死）；死亡段取 DeathDummy 材质、濒死段取本体材质、客机取 0xAD 每个 part 的 `material` 最大值。
- 客户端的裂纹/模型数字都取自客机自己的副本对象，不用宿主数字冒名。
- `renderer.enabled`、材质浮点都是 Unity 组件事实，不作为「像素到达屏幕」的截图证据。
- 入场镜头：arena 初始 zoom=1.0，原生 `ModifyCamera(true)` 把它拉到 0.75，所以判据是**窗口内最小 zoom**（0.7–0.8），不是最大值（w1 的 `cameraZoomMax=1.0` 误报由此修正）。
- 客户端 replica 识别：产品用 `Instantiate(real prefab)` 造复制体（src/EtgMultiplayerMod.cs:2440-2462），所以夹具按 `DraGunIntroDoer`/`DraGunController`/Dragun sprite collection 认，而不是靠客机端不存在的 `EnemyGuid` 发现结果。
- Spawn 时序：产品只在 `AIActor.OnEnemyEnabled` 捕获一次并广播（src/EtgMultiplayerMod.cs:2260-2345），若客户端尚未加载完就广播，客机永远收不到（w1 的 `enemyStates=0`）；夹具改为两端先过 `ready` barrier 再由权威端 spawn，然后两端过 `spawned` barrier。

## 6. 未覆盖（原样发布，不折进通过）

- `UNCOVERED(product-gap:client-boss-intro-gull-only)`：src/EtgMultiplayerBosses.cs:199-233/:588/:791（客机入场只对 Gatling Gull 放开）。
- `UNCOVERED(fixture:dragun-death-bridge-not-simulated)`：冻结 arena 原生没有 `DraGunRoomPlaceable`，而 `DraGunIntroDoer.RunEmbers`（decompiled/DraGunIntroDoer.cs:70）与 `DraGunDeathController.OnDeathExplosionsCR`（decompiled/DraGunDeathController.cs:121）都按 `[0]` 索引它。夹具**只补一个原生 `DraGunRoomPlaceable` 组件**（`AddComponent`，不克隆 prefab、不复制任何视觉字段、不加 `MovingPlatform` 子物体），并用夹具房间调用 `ConfigureOnPlacement`；因此 `RunEmbers` 的 `UseInvariantTime` 与死亡 `DraGunKilled` 变为**可达且被断言**。`ExtendDeathBridge` 仍需要 `MovingPlatform` 子物体（decompiled/DraGunRoomPlaceable.cs:95-101），桥延伸、kind=7 复放、实体退休流仍不可达，只声明不判。
- `UNCOVERED(near-death-phase-not-a-wire)`、`UNCOVERED(native-audio)`、`UNCOVERED(lighting-and-screenshake)`、`UNCOVERED(arena-trigger-route)`、`UNCOVERED(performance-axis-not-required-by-ticket)`、`UNCOVERED(steam-four-peer)`。

## 7. 原生

### 7.1 窗口 w1（#92 Motion，nonce gob3d4，2026-10-24 07:39-07:46，executor=prometheus）

- 裁定：`INVALID(fixture:arena-missing-DraGunRoomPlaceable:native-ArgumentOutOfRangeException)`；analyzer exit=2；wrapper 记 `INVALID(missing-receipt)`（`repeatsRun=0`），原因是 wrapper 当时按 `<cycle>/native/{A,B}` 找收据，而 runner 实际写在 `<cycle>/{A,B}`。
- 产品链：hostDeath 8 条全 True、`done.txt=PASS real play`（产品本体死亡链成立，不被夹具缺口否定）。
- 夹具缺口：A/B `player.log` 的 `DraGunIntroDoer+<RunEmbers>c__Iterator0.MoveNext()`（A L1532-1539）与 `DraGunDeathController+<OnDeathExplosionsCR>c__Iterator2.MoveNext()`（A L2945-2948）各抛 `ArgumentOutOfRangeException`，因为 arena 无 `DraGunRoomPlaceable`。
- 客机侧：`enemyStates=0` ⇒ `replicaSeen=false`，0x70/0xAD 全 0；0xBB 通道本身正常（`streams=1`），0xAF 在 w1 已到达（`deathViewSeen=1`），说明客机死亡视图不依赖 placeable。
- 修法（本次 CR）：§6 的 placeable 声明 + spawn 时序 + 客户端识别 + `-ValidateOnly` 不写目标 out（改用 `%TEMP%/dragun-validate-<guid>`）。

### 7.3 窗口 w2（#92 Motion，nonce gob3db，2026-10-24 08:10-08:13，executor=prometheus）

- prometheus 裁定 `INVALID(probe:runtime-exception-B:RobotechProjectile.Start-NRE)`；wrapper result.json 停在 `INCOMPLETE`（runner 终止性错误绕过记录；CR-2 已把该路径落成 `INVALID(runner-exception)`）。
- 权威端 A：intro/combat/near-death/death **4/4 PASS**（analyzer 独立复算）；A/player.log 异常数 0，w1 的两处 `ArgumentOutOfRangeException` 消失；`roomPlaceableCount=1`、`placeableInvariantSeen=true`、`cameraZoomMin=0.75`、`draGunKilled=true`、`crackColorMax=1.0`。
- 客机 B：产品侧注册与下发正常——B etgm log 的 `replica visuals: ... tracked=1` 就是 `enemyStates.Count`（src/EtgMultiplayerEnemyVisuals.cs:488-490），`replica silhouette id=0 guid=465da2bb...`（src/EtgMultiplayerEnemyVisuals.cs:745）与 `boss children mapped id=0 ... count=29 valid=True` 说明 id=0 的复制/0xAD 都在；w2 的 `replicaSeen=false` 是旧夹具**依赖 AIActor**的解析所致，不是上游未注册（对照 #77 的 `boss-not-registered-in-enemy-states`，本票不属同一根因）。0x70 的 running/body/zoom 对该 Boss 不生效，与 `UNCOVERED(product-gap:client-boss-intro-gull-only)` 一致；0xBB（streams=1）、0xAD（children=29）、0xAF（deathViewSeen=1）实际都在。
- 产品侧信号（本票只记录、不判、不折进通过）：B/player.log **15 处 NullReferenceException**，首处 **L1182**；栈 **L1183 RobotechProjectile.Start** ← L1189 `CreateRemoteProjectileCore` ← L1191 `TickRemoteProjectiles`（完整栈见 prometheus 收据 `receipt-native-92-motion-w2-gob3db.json`）。已由 sisyphus 另立票上报。
### 7.2 后续窗口计划（wrapper 固定 argv）
`-ProjectileInstance boss-presentation-dragun -ProjectileInstanceArena true -ProjectileSeconds 120 -ProjectileFrameRate 60 -CameraView room -RoleCount 2 -DifferentCharacters -ClockSource product -GraphicsBackend native -GraphicsThreading default -ScreenshotCapture unity -TimeoutSeconds 900 -BossPresentationCases all -BossPresentationRepeats 1`；
wrapper：`-Seconds 120 -Cases all -Repeats 2 -Observation Motion|Performance -BudgetSeconds 1200`。
产物期望：`native-r<k>/{A,B}/dragun-evidence.json`、`receipts/receipt-<case>.json`、`dragun-{host,client}-frames.tsv`、`analysis/summary.json|csv`（端目录直接在 cycle 下；analyzer 两种布局都接受）。

**原生结果回来后补**：每 case 的 A/B verdict、exit code、证据路径与文件 sha、原生窗口实际 argv、失败首条原文、清理结果；在此之前 `productAcceptance=false`、`issueClosureEligible=false`。

## 8. CR-2（客机判据收敛 + runner 异常落账）

- 客机采样不再依赖 AIActor：用 `dragunIntroStreams`/`bossChildren` 的 wire id 取 `enemyStates[id]`；children 计数与 `_CrackAmount` 从 `bossChildren[id].parts` 的实时材质读。
- 客机判据只保留产品实际会做的通道：0xBB（streams/parts/visible/particle）、0xAD（childrenMax/childrenParts/crackMax）、0xAF（deathViewSeen>=1）；0x70 的 running/body/zoom 与 bodyOffFrames 记 UNOBSERVED 并引用 `UNCOVERED(product-gap:client-boss-intro-gull-only)`。
- wrapper：`& run_real_play_probe.ps1` 包 try/catch，异常落 `INVALID(runner-exception)`（w2 的 INCOMPLETE 成因）。
## 8. 清理记录

- 已删：`build/lane-92-a1/compile-1`（58 MB，编译产物与 inputs 副本；dll 身份已记录）、临时 python 辅助脚本保留在 `build/lane-92-a1/` 供复算。
- 保留：`build/lane-92-a1/shared/w-shared-16.patch`（W-SHARED-16 用）、`compile-1.log`（编译门原始输出）、`patch-9cd7d1a.diff`（patchHash 原始补丁）。
- 本 lane 不删他人物件；worktree/分支在证据包交付后按流程删除。
