# Boss 表现 analyzer 收据布局审计（F 族，2026-10-24）

范围：只读审计（不启动游戏、不编译），对象为 `tests/analyze_*.py` 中 Boss 表现族的收据根路径与对应 native wrapper。
触发事实：#78 Old King Motion w1（`build/lane-78-a3/native-78-motion-w1-gob3dd`）实测 runner 把每一端的输出写在
`<Out>/A`、`<Out>/B`（role 目录直接位于 runner OutputDirectory 下），而 `analyze_old_king.py` 与 wrapper 都在找
`<Out>/native/<role>`，导致 0 receipt + `INVALID`。

## 0. 写出端的唯一事实

- `tests/RealPlayProbe.cs:103`：`output = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."))`
  ⇒ 每端进程的 `output` 是它自己的隔离运行根，即 `<runner OutputDirectory>/<role>`。
- 因此各驱动写 `Path.Combine(output, "projectile-instance.json")` / `output/receipts/...` 都落在
  `<runner OutputDirectory>/<role>/...`。runner 的 OutputDirectory 由 wrapper 的 splat 决定。
- 实跑证据（#78 w1）：`<Out>/A/projectile-instance.json`、`<Out>/B/projectile-instance.json` 存在；
  `<Out>/native/` 不存在。同类先例：#92 枪龙 w1 之后 `test_boss_presentation_dragun_native.ps1:270-271`
  已把检查路径改成 `<cycle>/<peer>/...` 并注明「window w1 showed there is no native/ level」。
- `tests/analyze_treadnaught.py:43-51` 也把「direct = runner 自己的布局」写在注释里，并把 native 当作 wrapper staging。

结论：**runner 的真实布局是 direct `<run>/<role>/...`；`native/<role>` 只是部分 wrapper 给 runner 选的 staging 子根**
（如 `test_boss_presentation_bulletking_native.ps1:181` 把 runner root 设为 `<Out>/native`）。

## 1. analyzer 期望的收据根（Boss 表现族）

| analyzer | 入口参数（行） | 期望根/路径（行） | 类型 |
| --- | --- | --- | --- |
| analyze_old_king.py | `native_out` :105 | `<root>/native/<role>/receipts/cycle-*/` :85；canonical `<root>/native/<role>/projectile-instance.json` :159 | 严格 native |
| analyze_boss_presentation_bulletking.py | `--receipts RUN_DIR` :186 | `<run>/<peer>/projectile-instance.json` :122 | direct |
| analyze_twins_receipts.py | `--root` :339 | window 目录内扁平 `twins-*.json` :270 | window 扁平 |
| analyze_beholster_presentation.py | `root` :304 | `<root>/native/<role>/projectile-instance.json` :175（golden 写 `:290`） | 严格 native |
| analyze_cannonbalrog_receipts.py | `launch` :351 | `<launch>/native/<role>/cannonbalrog-evidence.json` :71、`.../receipts/receipt-*.json` :81 | 严格 native |
| analyze_gorgun.py | `native_out` :89 | `<root>/cycle-<n>/native/<role>/projectile-instance.json` :107-109 | 严格 native（cycle） |
| analyze_glitchbeholster.py | `argv[1]` :109 | `<root>/native/<role>/receipts` :41；canonical :55 | 严格 native |
| analyze_highpriest.py | `native_out` :272 | `<root>/cycle-<n>/native/<role>/projectile-instance.json` :294 | 严格 native（cycle） |
| analyze_mineflayer.py | `root` :562 | `<root>/cycle-<n>/native/<role>/projectile-instance.json` :416-419 | 严格 native（cycle） |
| analyze_wallmonger.py | `native_out` :543 | `<root>/cycle-<n>/native/<role>/projectile-instance.json` :345 | 严格 native（cycle） |
| analyze_rat_receipts.py | `--run` :359 | direct 优先、native 兜底 :44-48；receipts `<role>/receipts/cycle-1/` :62/:71 | 兼容两布局 |
| analyze_killpillars.py | `--run` :395 | direct 优先、native 兜底 :34-39；receipts :46/:55 | 兼容两布局 |
| analyze_treadnaught.py | `run_dir` :259 | direct 优先、native 兜底 :43-51 | 兼容两布局 |
| analyze_dragun_receipts.py | `launch` :442 | 两布局都接受 :257-262；receipts `<peer>/receipts/receipt-<case>.json` :284 | 兼容两布局 |
| analyze_advanced_dragun.py | `launch` :450 | `<launch>/<role>/receipts/receipt-<case>.json` :294 | direct |
| analyze_gull_presentation.py | `--run` :318 | `<run>/A|B/projectile-instance.json` :123-124 | direct |
| analyze_ammoconda_receipts.py | `--root` :404 | `<root>/ammoconda-*-c*-[AB].json` :37 | 扁平（无 wrapper） |
| analyze_boss_shots.py | `sys.argv[1]` :69 | 任意帧表目录 | 与收据布局无关 |

## 2. wrapper 的 runner root 与检查路径

| wrapper | runner OutputDirectory（行） | 检查/读取路径（行） | Out 下实际 writer | 判定 |
| --- | --- | --- | --- | --- |
| test_boss_presentation_oldking_native.ps1 | `$outRoot` :89 | `$outRoot/native/<role>/receipts/...` :148；canonical :153 | `<Out>/<role>` | **不一致** |
| test_boss_presentation_beholster_native.ps1 | `$cycleOut` :170 | `$cycleOut/native/<peer>/projectile-instance.json` :190 | `<cycle>/<role>` | **不一致** |
| test_boss_presentation_cannonbalrog_native.ps1 | `$cycleOut` :175 | `$cycleOut/native/<peer>/cannonbalrog-evidence.json` :196 | `<cycle>/<role>` | **不一致** |
| test_gorgun_native.ps1 | `$runDir` :89 | `$runDir/native/<role>/projectile-instance.json` :94 | `<Out>/cycle-N/<role>` | **不一致** |
| test_glitchbeholster_native.ps1 | `$outRoot` :81 | `$outRoot/native/<role>/receipts/...` :114；canonical :119 | `<Out>/<role>` | **不一致** |
| test_boss_presentation_highpriest_native.ps1 | `$runDir` :122 | `$runDir/native/<role>/projectile-instance.json` :131 | `<Out>/cycle-N/<role>` | **不一致** |
| test_boss_presentation_mineflayer_native.ps1 | `$runDir` :175 | `$runDir/native/<role>/projectile-instance.json` :180 | `<Out>/cycle-N/<role>` | **不一致** |
| test_wallmonger_native.ps1 | `$runDir` :149 | `$runDir/native/<role>/projectile-instance.json` :161 | `<Out>/cycle-N/<role>` | **不一致** |
| test_boss_presentation_twins_native.ps1 | `$outRoot` :79 | window `<Out>/twins` 扁平 :110-116 | `<Out>/<role>/twins`（TwinsCase:1028/1031） | **不一致**（无实跑证据） |
| test_boss_presentation_dragun_native.ps1 | `$cycleOut` :234 | direct `<cycleOut>/<peer>/receipts/receipt-*.json` :271 | `<cycle>/<role>` | 一致（w1 后已修，:270 注释） |
| test_boss_presentation_advanced_dragun_native.ps1 | `$cycleOut` :325 | direct :341 | `<cycle>/<role>` | 一致 |
| test_bossintro_gull_native.ps1 | `$runDir` :294 | direct `<runDir>/A|B/projectile-instance.json` :320-321 | `<run>/<role>` | 一致 |
| test_boss_presentation_bulletking_native.ps1 | `$nativeRun=<Out>/native` :181/195 | direct `<nativeRun>/<peer>/projectile-instance.json` :208 | `<Out>/native/<role>` | 一致（wrapper staging） |
| test_bossintro_blobulord_native.ps1 | `<Out>/native` :86 | direct :115-116 | `<Out>/native/<role>` | 一致（wrapper staging） |

## 3. 一致 / 不一致清单

**一致（不改）**：dragun、advanced_dragun、gull、bulletking、blobulord；以及兼容两布局的 analyzer
（dragun/killpillars/rat/treadnaught）。

**不一致（需要收敛）**：oldking、beholster、cannonbalrog、gorgun、glitchbeholster、highpriest、mineflayer、
wallmonger、twins —— 都是 wrapper/analyzer 多期望了一层 `native`，而 runner 实际写 `<run>/<role>`。
其中 oldking 已由 #78 w1 实跑证实（0 receipt）。

## 4. 收敛建议（以「已吃通」的一族为准）

「已吃通」的一族是 **direct + 兼容两布局的 analyzer**（#92 w1 实跑后 wrapper 已改成 direct；treadnaught/rat/killpillars
analyzer 明确同时接受 direct 与 native；bug 只存在于还在读 `native/<role>` 的旧 analyzer 与旧 wrapper）。

1. **canonical 布局 = `<runner root>/<role>/...`**；不新增 `native` staging（bulletking/blobulord 的 staging 属
   wrapper 自己的选择，保持现状，归为「wrapper-staged」例外，不算冲突）。
2. analyzer 侧：把严格 native 的 8 个 analyzer 改成 `resolve_role_dir()`（direct 优先、native 兜底），
   与 rat/killpillars/treadnaught/dragun 已有的兼容函数同形；twins 改成同时接受 `<root>/twins` 与 `<root>/<role>/twins`。
3. wrapper 侧：把上表 9 个不一致 wrapper 的检查/读取路径改成 direct，或在 wrapper 内把 runner root
   staging 成 `<Out>/native`（二选一；推荐 direct，因为 #92 w1 已验证且不改 prometheus 的 out 结构）。
4. 最小改动面：#78 本票只改 `analyze_old_king.py` + oldking wrapper（见下）；其余每票由各自 lane 按同一
   函数形状修，不跨票抢改。twins/ammoconda/rat/killpillars/treadnaught 目前没有 wrapper 实跑路径，先记 UNCOVERED。

## 5. #78 本票落地（本次改动）

- `tests/analyze_old_king.py`：`find_receipts` 与 canonical 读取改为 direct 优先 + native 兜底。
- `tests/test_boss_presentation_oldking_native.ps1`：收据检查改为 `<Out>/<role>/...`；同时完成 C5 其余项。
- 不改 `tests/RealPlayProbe.cs`（共享文件）——见 C5-2 的 W-SHARED 请求。

## 6. F 族条目草稿（挂 fixture-common-issues.md，交由 sisyphus 统一合，勿单独提交）

- **F-01 analyzer/wrapper 多期望一层 `native`**：runner 实写 `<run>/<role>`（tests/RealPlayProbe.cs:103），
  oldking/beholster/cannonbalrog/gorgun/glitchbeholster/highpriest/mineflayer/wallmonger 的 analyzer+wrapper
  仍读 `native/<role>`，老 layout 下 0 receipt。收敛：analyzer 改 resolve_role_dir（direct 优先），wrapper 检查路径对齐 direct；
  先例 tests/test_boss_presentation_dragun_native.ps1:270-271（#92 w1 实跑发现）。
- **F-02 twins window 根**：TwinsCase 把收据写在 `<role>/twins`（RealPlayBossPresentationTwinsCase.cs:1028/1031），
  wrapper/analyzer 读 `<Out>/twins`；无实跑证据，先记 UNCOVERED。
- **F-03 兼容函数重复实现**：resolve_role_dir 已在 rat/killpillars/treadnaught/dragun 各写一遍；
  后续可抽 `tests/_receipt_layout.py`，本次不做（跨票）。
