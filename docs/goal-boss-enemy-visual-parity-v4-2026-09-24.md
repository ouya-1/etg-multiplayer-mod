# Enter the Gungeon 联机 Mod —— Boss/小怪四端视觉一致性 **v4**（判据运动感知 / 现场四个缺陷 / 收尾）

> v3（`docs/goal-boss-enemy-visual-parity-v3-2026-09-23.md`）的三条主线（① `sid` 相位记账升级、
> ② 影子残项 + 181 行全量重扫、③ trailer 演出档稳定化）**已完成**，逐条读数见台账
> `docs/execution-todo-2026-09-19.md` 的 **F.194 ~ F.231**。
> 本文件只写 **v4 要做的**：把"现场反馈暴露出来的四个真缺陷"钉死、把判据改成**运动感知**、
> 把最后一次全量重扫跑到终态并收尾。**不重复 v2/v3 的过程材料。**

---

## 0. 一句话目标

用户现场连续报出四个问题（**队友/角色一直闪烁**、**Boss 不同步**、**小怪站桩不打**、
**三端延迟被设成同一个**），已全部定位并修好（其中"闪烁"是**两处**独立成因）；配套把判据从
"站桩实体口径"升级为**运动感知口径**（轨迹走廊 / 帧距 / 稳态普查 / 取件身份）。
v4 要做的是：**把最后一次全量重扫跑到终态、逐条对照 DoD 收尾、并把剩下的两个量化项（冲锋跟随、
Kill Pillars 取件身份）结案**。

---

## 0.1 必读文件（完整路径）

| 文件 | 完整路径 | 作用 |
|---|---|---|
| **v4 提示词**（本文件） | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\goal-boss-enemy-visual-parity-v4-2026-09-24.md` | 目标 / 现状 / 判据 / 命令 / 验收 |
| v3 提示词（历史，§5.2 关键字表仍要读） | `multiplayer_mod/docs/goal-boss-enemy-visual-parity-v3-2026-09-23.md` | 上一轮口径与矩阵骨架 |
| **实体资料库**（矩阵唯一来源） | `multiplayer_mod/docs/etg-boss-enemy-wiki-catalog-2026-09-23.md` | 27 Boss + 143 小怪 + 6 无害动物 + 5 Past |
| **台账**（R2 回填目标） | `multiplayer_mod/docs/execution-todo-2026-09-19.md`（F.223 起） | 每个完成项按 §0.5 格式回填 |
| 矩阵文档 | `multiplayer_mod/docs/boss-enemy-visual-parity-matrix-2026-09-23.md` | 181 行读数（`parity_matrix.py` 重生成，**不要手改**） |

---

## 0.2 开工前 60 秒自检（确认基线 = v4 交接态）

```powershell
cd "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod"
python build\parity_status.py --builds          # 期望：**只有一个哈希**（全量重扫跑完后）
python build\tmp\rollup.py                      # 期望：有复算=181；可见不一致只剩"真分歧"（个位数）
python build\check_matrix_coverage.py docs\boss-enemy-visual-parity-matrix-2026-09-23.md   # 期望：TOTAL 缺 0
python build\parity_status.py                   # 期望：entities with a verdict: 181/181
python build\parity_judge.py                    # 期望：相位分布集中在 ≤3 帧
```

数字不符 → 先按 §3 重跑对应批次，**不要先改代码**。

---

## 1. 现状交接（本会话已完成，**禁止重做**）

### 1.1 现场四个缺陷的定位与修法（都有读数佐证，详见台账）

| # | 现场原话 | 根因 | 修法 | 证据 |
|---|---|---|---|---|
| ① | "队友一直闪烁"（可见性） | 隐藏判据**逐包抖动**（发送端 i-frame 闪烁被 1:1 镜像） | `EtgMultiplayerPlayerPresentation.cs` 给隐藏加 **0.35s 迟滞**（`HideGraceSeconds`） | `ghostFlips` 17 次/秒 → **0**；`hiddenBy[shooter]` 1079 → 0~7；归因计数 `bodyHidden=/invuln:` = 109/91、101/82、121/98、132/76（**81~83% 是无敌帧**） |
| ② | "角色一直闪烁"（动画，**第二个成因**） | `DriveGhostAnimation` 里"相位漂移 >2 帧"和"换 clip"一样处理 ⇒ `anim.Play()` **重启整条 clip**；抖动下每包重启一次 | 换 clip 才 `Play`；同 clip 漂移只 `tk2dSpriteAnimator.SetFrame(frame, triggerEvent:false)` + **限流 0.2s** + 阈值 2→3 帧 | 新计数：`wouldRestart` **1141**（旧逻辑会重启的次数）vs `nudges` **0~31**（新逻辑实际纠正） |
| ③ | "boss 不同步" | 复制体身体节用**链式跟随**（每节只跟上一节保间距）⇒ 转弯**切角**，与原生"沿路径按弧长铺开"不同 | `EtgMultiplayerReplicaParts.cs` 改为**沿轨迹走弧长**（每颗头维护有界轨迹，按 `(order+1)*attachRadius` 落位） | 开打前 `roomSprites` A/B = **34/34**；`pos` 残差 0.36~0.7 → **0.10~0.25 单位（≈1px）** |
| ④ | "小怪应该实际攻击起来" / "三端延迟不该一样" | 非演出档生成后调 `JammedQuiet`（关行为树+射击+弹药库）⇒ 小怪站桩；三段链脚本**都没传** `-LatencyMs` ⇒ 三端全 0 | 夹具新增 `SweepAwaken`（打开三样）+ `SweepKeepTargetAlive`；`resweep-all.ps1`/`resweep-bossroom.ps1`/`dod-regressions.ps1` 全部加 `-LatencyMs 50,120,250 -JitterMs 12,30,62` | `PARITY-SPAWN-AI … ai=1 shooter=1` 五行；位置逐点变化（`158.25→160.43`）；`proxy-statistics.tsv` 逐 lane `B 50/12`、`C 120/30`、`D 250/62` |

### 1.2 判据升级为**运动感知**（`build/parity_judge.py`，全部有实测依据）

小怪真跑起来之后，被测实体**一直在走**，旧口径会把延迟/相位判成分歧。定稿口径：

| 通道 | 口径 | 关键常数 |
|---|---|---|
| `pos` | 尾采样点到**主机最近 6 个采样点连成的折线**的距离 ≤ 容差（静止实体折线退化成一点 ⇒ 与旧口径等价） | `POS_LAG_WINDOW=6`（≈3s）、`POS_TOL=0.75`、`POS_STEADY=0.1` |
| `shadow` X/Y | 同 `pos` 走廊；**走廊容差 0.2**（移动中实测滞后 0.11~0.13），静止实体仍按 0.1 严口径（v2 的**恒定** Δ0.30 照样判红） | — |
| `shadow` `shadowSid` | 与 `sid` 共用**取件身份**回退（见下） | — |
| `parts`（房内精灵普查） | 只在**主机静止**的采样点累计 + 容差 **50%**（`roomSprites` 是"身体节+弹幕+玩家"的混合量） | 连续 ≥3 点 |
| `sid` | 帧距（帧表内下标距离）；**只有"客户端那一帧不在主机帧表里"才判红**并附两端帧序列证据 | `SID_WINDOW=3` 帧 |
| `sid`/`shadowSid` 取件身份 | 多部件 Boss 上夹具读 `actor.sprite` 会取到**不同那一尊**：客户端那一枚只要出现在**主机这一间的 `roomSids` 普查**里就记读数（`sid-part-identity`）不判红；"跟错一尊"仍由 `pos`/`parts` 兜住 | — |
| `posZ` | **显式豁免**（只影响绘制层序），但报 `zDelta` 列使豁免**有数** | — |

**定稿读数**（`rollup.py`，181 只取各自最新一轮）：`可见一致=174 / 可见不一致=7`（v2 基线 146/35）；
相位分布 `{0:136, 1:30, 2:10, 3:3}` ⇒ **179/181 ≤3 帧**；`sid` 通道**零条"不同组帧"**。
剩下 7 行 = 2 例冲锋滞后（§2-①）+ 4 行修复前旧跑（重扫重测）+ 1 行 Kill Pillars 取件身份（§2-②）。

### 1.3 夹具与脚本改动

- `tests/FourPlayerParitySweepScenario.cs`：`SweepAwaken`（小怪真打）、`SweepKeepTargetAlive`（目标保活）、
  `SweepDetail` 位置按**最近 6 点包络**判且**帧号不进 detail**（权威帧距看 `parity_judge.py` 的 `phase` 列）、
  Past 场景分支（`pastScene` 快路径：`LoadCustomLevel` + 原生 `GenericIntroDoer.TriggerSequence`）。
- `build/parity_sweep_launch.py`：新增 `--candidate/--latency/--jitter`。

---

## 2. 主线（v4 要做完的）

### ① 全量重扫跑到终态（**已在跑，最长的关键路径**）

- 入口：`build/tmp/v3-rerun-p68.ps1`（受管长任务名 `v3rescan`），五段：
  1. `resweep-all.ps1` —— 12 批体模档（11 个 `parity-sweep-plan-*.tsv`，154 只）
  2. `resweep-bossroom.ps1` —— 27 批"按 Boss 换房"演出档（`build/parity-bossroom/<nn>-<名>.tsv`，27 只）
  3. `dod-regressions.ps1` —— 6 趟回归（bosscase-twins / bosscase-gorgun / altboss `OldBulletKing` /
     **trailer 连跑两次** / extras2 / extras2-lich / pixel-kp-intro）
  4. `v3-judge-chain.ps1` —— 判据链十步（judge/matrix/fill-goal×2/fill_risk/builds/status/coverage/rollup/r3sum）
  5. `pixel-batch.ps1` —— 同房同机位像素夹具（R8）
- 覆盖算术：**154 + 27 = 181**（`parity-batches.tsv` 181 行含 2 个重名实体，故唯一名 179）。
- 当前候选：`build/candidates/r8-65e75fd93eb0-p68-269665.json`（产品哈希前缀 `65e75fd93eb0`）。
- **注意**：链是**串行**的（四端窗口/端口独占），预计 **4~5 小时**；期间**冻结产品源码**
  （任何产品改动都会让已完成批次作废）。

> **2026-09-24 更新（台账 F.235~F.238）**：② 已定位并改产品（F.236/F.237：带血条实体的根节点被 Boss 帧每帧写回出生点），
> 因此 p68 候选作废，全量重扫改由 `build/tmp/v4-rerun.ps1` 从部署+新候选开始整链重跑（含宣传录制）。进度见 `docs/progress-v4-2026-09-24.md`。

### ② 冲锋型小怪跟随不足（F.227 → **已定位，F.236/F.237，待实跑验证**）

- 现象（run `20260923-231534-424`，`Fuselier`）：主机 s17→s19 从 `159.31` 冲到 `164.5`（≈9 单位/秒），
  同窗口客户端只走 **1.3 单位**；走廊口径下仍红（`corridor=6 best=2.00`）。影子 Y 的差是位置差的**连带**。
- 已知机理：复制体位置 = `最新采样 + 沿最后一段速度外推 min(age, MaxExtrapolationSeconds=0.25s)`，
  再 `Lerp(cur, target, k)`，`k = 1-exp(-16*dt)`（时间常数 62ms），落后 >8 单位才硬吸附；
  姿态**到达率正常**（客户端 `recent=25 / maxPoses=395`）。
- ⇒ 按这套参数滞后应在 **0.25s + lane ≈ 2 单位**（与实测吻合），但客户端**位移速率**只有主机的 ~1/5，
  这一项参数解释不了。**下一步**：专门跑一批 `Fuselier`（或同族冲锋怪），读**逐实体**姿态计数
  （`EnemyState.poses`/`recent`/`lastPoseAt`）区分"目标停住"还是"复制体被本地东西拽住"
  （怀疑点：复制体自身 AI/动画根位移与网络目标互相拉扯）。**改产品前先取证**。

### ③ Kill Pillars 部件级身份（附属 E，**待终态复核**）

- 已定性（台账 F.225）：`posX/posY` 四端**逐位相同**、两端 `clipName` 都是 `shadow_in`、`sid` 77 vs 278
  ⇒ **取件身份**（多部件 prefab 上夹具读 `actor.sprite` 取到不同那一尊），不是"跟错一尊"。
- v4 判据已加 `sid-part-identity` 回退；**两处实测点**：27 批里的 `20-Kill_Pillars`
  与回归里的 `pixel-kp-intro`。跑完把该行四端 `pos/sid/shadow/roomSids/roomSprites` 摘出来结案。

### ④ 收尾

- `finalize.ps1` 第 2b 步**已**指向 v3 文档 ⇒ v4 收尾要**改成 v4 文档**（`--fill-goal`）。
- 台账从 **F.232** 起回填；终报逐条对照 §4。

---

## 3. 判据与命令（可直接复制）

```powershell
cd "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod"

# 跑批前**必须**清干净（否则 runner 会拒跑或代理编译失败 —— 见 §5 坑 1/2）
Get-Process EtG,UdpFaultProxy -ErrorAction SilentlyContinue | Stop-Process -Force

# 单批（手工验证用）
python build\parity_sweep_launch.py 11 --dwell 8 --samples 20 `
  --candidate build/candidates/<候选>.json --latency 50,120,250 --jitter 12,30,62

# 五段链（长任务；建议用受管进程）
powershell -NoProfile -ExecutionPolicy Bypass -File build\tmp\v3-rerun-p68.ps1

# 判据链（可单独重跑；全部只读+回填）
python build\parity_judge.py --write
python build\parity_matrix.py
python build\parity_matrix.py --fill-goal docs\goal-boss-enemy-visual-parity-v4-2026-09-24.md
python build\tmp\fill_risk.py
python build\parity_status.py --builds
python build\parity_status.py
python build\check_matrix_coverage.py docs\boss-enemy-visual-parity-matrix-2026-09-23.md
python build\tmp\rollup.py
python build\tmp\r3sum.py

# 像素（同房同机位；配对键是**序号**，不是 f 后面的帧计数）
python build\parity_pixel_measure.py build/four-player/<像素跑批> [--frame N] [--box x0,y0,x1,y1]

# R1 四窗截图（运行中随机时刻；抓前确认未被前台应用遮挡）
powershell -NoProfile -ExecutionPolicy Bypass -File tests\capture_four_windows.ps1 -Count 8 -MinSeconds 40 -MaxSeconds 140 -Prefix <名字>
```

---

## 4. 验收标准（DoD）

1. **181 行硬指标**：§6.1(27)+§6.2(143)+§6.3(6)+§6.4(5) 全部有 `runId` 与 `verdict`，
   `check_matrix_coverage.py` 缺行 = 0；**不接受**族行代替实体行。
2. **构建对齐**：`parity_status.py --builds` **只有一个哈希**，行数 ≥ 181。
3. **影子**：`shadowOK` **181/181 全 1**；Dead Blow 的 `shadowY` 四端差 < 0.1。
4. **相位**：不一致项只剩"不同组帧"（且附帧序列证据）或**已量化的**真分歧；
   `rollup.py` 与 `parity_judge.py` **单一口径**（矩阵 `verdict` 取 judge 的 `judged.tsv`）。
5. **回归**：`bosscase`、`altboss -BossKey OldBulletKing`、`trailer`（**连跑两次 `failures=0`**）三类全绿。
6. **像素判据**：同房同机位夹具上 `avg`/`hot` 四端差 ≤25% 且 hot 存在性一致；不可判则写明**新的**原因与已尝试路径。
7. **现场四项**（v4 新增，都要有读数）：
   ① 可见性闪烁：`ghostFlips` 每端每轮 **≤ 个位数**、`hiddenBy[shooter]` 接近 0；
   ② 动画闪烁：`wouldRestart` 与 `nudges` 同轮打印，且 `nudges` 受 0.2s 限流约束；
   ③ 多部件身体：开打前 `roomSprites` 四端同数（Ammoconda 34/34）；
   ④ 分级延迟：`proxy-statistics.tsv` 三 lane 各不同值；小怪 AI：`PARITY-SPAWN-AI ai=1`。
8. **规则产物**：R1 随机点四窗截图（`build/visual/visual-<时间戳>/`，抓前确认未被遮挡、**先判读一张**）、
   R3 `stutter-summary.csv`（每跑必看；`p95>50ms` 告警、`>120ms` 判失败）、R2 台账回填齐备。
9. **不可回退**：v2 已达成项（影子门禁 / realBody 位 / 复制体激活 / realPrefab 兜底 / 影子高度对齐 /
   客户端 boss `ren=1 active=1`）逐条复测**不得变红**。

---

## 5. 坑与规则（v4 必须遵守；★ = 本会话新增，付过代价）

### 5.1 常驻规则

- **R1**：每次四端实跑都要在**运行中随机时刻**抓四窗截图并目视核对；★**抓前必须确认游戏窗未被前台应用遮挡**
  （本会话整批抓到的是**前台聊天客户端**，脚本仍报 `visible=True` ⇒ 假阳性）；产物写 `build/visual/`，目录 + runId 记台账。
- **R2**：每完成一项**必须**回填台账；产品改动后必须出候选并带 `-CandidateProfile` 跑；
  `.ps1` 必须 **CRLF+BOM**（改完 `PSParser::Tokenize` + 括号深度 0 双检）；诊断日志**有界**（计数器优先）。
- **R3**：每跑必看卡顿（默认开 `-etgm-frame-series`；看 `p95`/`max` 与**端间差异**；异常连 runId 记台账）。
- **R6**：`.ps1` 的 `if/elseif` 链改动**绝不能**靠删/加一行 `}`；必须括号深度扫描 + `ParseFile` + 跑一次走到该分支的场景。
- **R7**：判编码只认 `read` 或 Python 严格解码；**禁止**据 `grep` 乱码去"修"文件。
- **R8**：分辨率/像素类验证只用**引擎帧缓冲**（`ScreenCapture.CaptureScreenshot`）并做像素级测量，不用桌面截图判高分辨率 HUD。

### 5.2 ★ 本会话新增的操作坑（每条都真实卡住过）

1. **进程名是 `EtG`，不是 `Enter the Gungeon`**：收尸必须 `Get-Process EtG | Stop-Process -Force`；
   用错名字等于什么都没杀，`run_four_player.ps1:124` 会 `throw 'Close existing game instances first.'`
   ⇒ 链**每批 4 秒就失败**（日志里只有 `RUN_DIR`、没有 `player.log`）。
2. **`UdpFaultProxy` 会锁文件并**级联**：runner 每次失败都会**留下一个代理进程**，它锁住
   `build/UdpFaultProxy.exe` ⇒ 下一批在"编译代理"就死（`error CS0016`）⇒ 又留一个 ⇒ 雪崩。
   跑批前后都要清 `EtG,UdpFaultProxy`；`Stop-Process` 不生效就用 `taskkill /F /PID <id>`，
   且在本 shell 里必须写成 `powershell -Command "taskkill /F /PID <id>"`（直接写 `//F` 会报"无效参数"）。
3. **手工验证启动不能带 `-batchmode`**：Unity 会立刻退出（本会话据此误判过"游戏起不来"）。
4. **判"链是否真在跑"**：看 `build/tmp/resweep-log.txt` 每批是否有 `VERIFIED/FOUR-PLAYER-PASS`；
   只有 `RUN_DIR` 且 4 秒换下一批 = 被守卫拒跑。
5. **长任务用受管进程**：`hub start`（本会话 bash `async` 多次未真正启动链）；跑完 `hub logs` 读输出。
6. **像素抓图配对键是序号**（`visual-<序号>-f<各端帧计数>.png`），不是 `f` 后面的数字。
7. **altboss 关键字是 `OldBulletKing`**；`finalize.ps1` 第 2b 步的 goal 路径要指向**当轮**文档（v4）。
8. **别用桌面截图判遮挡下的画面**；夹具自己的 `<run>/<role>/visual-NN-f*.png` 才是权威视角。

### 5.3 矩阵口径

`docs/boss-enemy-visual-parity-matrix-2026-09-23.md` 由 `parity_matrix.py` 重生成，**不要手改**；
goal 文档 §6 由 `--fill-goal` 回填；矩阵的 `verdict` 取 `parity_judge.py` 的 `parity-sweep-judged.tsv`（单一口径）。

---

## 6. 终态读数矩阵（181 行；由 `build/parity_matrix.py --fill-goal` 回填，**不要手改**）

> 表骨架搬自 v3 §6.1~6.4（同一张映射表 `build/parity-mapping.tsv`）；v4 判据链与 `finalize.ps1` 的 `--fill-goal` 已指向本文件。

### 6.1~6.4 终态读数矩阵（181 行；`build/parity_matrix.py --fill-goal` 自动回填，**不要手改**）

> 与 v2 文档 §6.1~§6.4 同源同口径：本表由 `parity_matrix.py --fill-goal` 从判据产物重生成，
> `runId` 一律指当次跑批目录名，`verdict` 一律取 `parity_judge.py` 的逐通道结论（影子/位置/帧号/特效/层级）。

### 6.1 Boss 矩阵（27 行，资料库 §1）
| # | 区域 | Boss | 内部名/关键字 | 场景 | runId | pos | sid | color | shadow | light | particles | zoom | verdict |
|---:|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Keep of the Lead Lord | Bullet King | `BulletKing` | `tt_castle` | `20260923-211439-417` | 1/1(lag-ok) | 1/0(lag-ok) | 1 | 1 | 1 | 1 | 1 | PASS |
| 2 | Keep of the Lead Lord | Gatling Gull | `GatlingGull` | `tt_castle` | `20260923-215106-119` | 1/1(lag-ok) | 0/31(lag-ok,k=6) | 1 | 1 | 1 | 1 | 1 | **FAIL**(sample2:sid 92!=93;sample3:sid 92!=93;sample6:sid 92!=93;sample7:sid 92!=93;samp) |
| 3 | Keep of the Lead Lord | Trigger Twins | `BulletBrosSmiley` | `tt_castle` | `20260923-211439-417` | 0/0 | 0/0 | 0 | 0 | 0 | 0 | 0 | **FAIL**(sample0:replica missing;sample1:replica missing;sample2:replica missing;sample3:) |
| 4 | Gungeon Proper | Ammoconda | `Bashellisk` | `tt5` | `20260924-091547-370` | 0/0(OUT) | 0/58(OUT) | 1 | 1 | 1 | 1 | 1 | **FAIL**(sample5:pos 113.875,27.5!=113.875,28.3125;sample9:pos 128.3125,25.6875!=130.4454) |
| 5 | Gungeon Proper | Beholster | `Beholster` | `tt5` | `20260924-091425-083` | 0/0 | 0/-1 | 0 | 0 | 0 | 0 | 0 | **FAIL**(no client rows) |
| 6 | Gungeon Proper | Gorgun | `Meduzi` | `tt5` | `20260924-095903-843` | 0/0(lag-ok) | 0/51(OUT,tail=9) | 0 | 1 | 0 | 0 | 0 | **FAIL**(sample5:pos 112.1875,26.3125!=111.201859,26.4448185;sample17:replica missing;sam) |
| 7 | Black Powder Mine | Cannonbalrog | `GiantPowderskull` | `tt_mines` | `20260924-093244-811` | 0/0(lag-ok) | 1/36(OUT) | 1 | 1 | 1 | 1 | 1 | **FAIL**(sample5:pos 55.125,75.1875!=51.8022842,74.69395;sample18:pos 61,70.75!=62.44454,) |
| 8 | Black Powder Mine | Mine Flayer | `MineFlayer` | `tt_mines` | `20260924-100111-913` | 1/1(lag-ok) | 1/33(OUT) | 1 | 1 | 1 | 1 | 1 | PASS |
| 9 | Black Powder Mine | Treadnaught | `TankTreader` | `tt_mines` | `20260924-091205-984` | 0/0(lag-ok) | 0/51(lag-ok,k=6,tail=9) | 0 | 1 | 0 | 0 | 0 | **FAIL**(sample5:pos 89.375,137!=89.375,136.176514;sample17:replica missing;sample18:repl) |
| 10 | Hollow | High Priest | `HighPriest` | `tt_catacombs` | `20260924-092618-242` | 0/1(OUT) | 1/45(OUT) | 1 | 1 | 1 | 1 | 1 | **FAIL**(sample10:pos 81.5,224.875!=80.44845,227.9295;sample11:pos 81.5,224.875!=80.69218) |
| 11 | Hollow | Kill Pillars | `BossStatuesDummy` | `tt_catacombs` | `20260923-213540-902` | 0/0(lag-ok) | 1/0(lag-ok) | 1 | 0 | 1 | 1 | 1 | **FAIL**(sample0:shadowOn 278!=254;sample1:shadowOn 278!=254;sample2:shadowOn 278!=254;sa) |
| 12 | Hollow | Wallmonger | `DemonWall` | `tt_catacombs` | `20260923-211844-217` | 1/1(lag-ok) | 0/42(OUT,k=6) | 1 | 1 | 1 | 1 | 1 | **FAIL**(sample0:sid 39!=38;sample2:sid 39!=38;sample3:sid 39!=52;sample4:sid 39!=50;samp) |
| 13 | Forge | High Dragun | `DraGun` | `tt_forge` | `20260924-091849-806` | 1/1(lag-ok) | 0/29(lag-ok) | 1 | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 14 | Black Powder Mine | Blockner | `ManfredsRival` | `tt_mines` | `20260923-220922-624` | 1/1(lag-ok) | 0/39(lag-ok,k=4) | 1 | 1 | 1 | 1 | 1 | **FAIL**(sample1:sid 11!=2;sample9:sid 11!=2;sample11:sid 13!=17;sample19:sid 2!=13;sampl) |
| 15 | Gungeon Proper / Black Powder Mine / Hollow | Door Lord | `BossDoorMimic` | 2/3/4 层 | `20260923-212039-911` | 1/1(lag-ok) | 1/18(lag-ok) | 1 | 1 | 1 | 1 | 1 | PASS |
| 16 | Oubliette | Blobulord | `Blobulord` | `tt_sewer`（需解锁） | `20260923-220817-317` | 1/1(lag-ok) | 1/47(lag-ok,k=5) | 1 | 1 | 1 | 1 | 1 | PASS |
| 17 | Abbey of the True Gun | Old King | `OldBulletKing` | `tt_cathedral` | `20260923-212236-326` | 1/1(lag-ok) | 1/0(lag-ok) | 1 | 1 | 1 | 1 | 1 | PASS |
| 18 | Resourceful Rat's Lair | Resourceful Rat | `ResourcefulRat_Boss` | `tt_nakatomi`（需解锁） | `20260923-212236-326` | 1/1(lag-ok) | 1/0(lag-ok) | 1 | 1 | 1 | 1 | 1 | PASS |
| 19 | R&G Dept. | Agunim | `Helicopter` | 需解锁 | `20260923-215457-826` | 1/1(lag-ok) | 1/30(lag-ok) | 1 | 1 | 1 | 1 | 1 | PASS |
| 20 | Past | Black Stache | `BossFinalConvict` | Past 流程 | `20260923-220712-388` | 1/1(lag-ok) | 1/29(lag-ok) | 1 | 1 | 1 | 1 | 1 | PASS |
| 21 | Past | Dr. Wolf's Monster | `BossFinalGuide` | Past 流程 | `20260923-212432-577` | 1/1(lag-ok) | 1/0(lag-ok) | 1 | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 22 | Past | HS Absolution | `BossFinalRogue` | Past 流程 | `20260923-212432-577` | 1/1(lag-ok) | 1/0(lag-ok) | 1 | 1 | 1 | 1 | 1 | PASS |
| 23 | Past | Interdimensional Horror | `BossFinalMarine` | Past 流程 | `20260923-212432-577` | 1/1(lag-ok) | 0/55(lag-ok,k=2) | 1 | 1 | 1 | 1 | 1 | **FAIL**(sample6:sid 28!=39;sample7:sid 17!=16;sample8:sid 1!=28;sample9:sid 17!=16;sampl) |
| 24 | Past | Agunim | `BossFinalBullet_Agunim` | Past 流程 | `20260923-212432-577` | 1/1(lag-ok) | 1/0(lag-ok) | 1 | 1 | 1 | 1 | 1 | PASS |
| 25 | Past | Cannon | `BossFinalBullet_Gunon` | Past 流程 | `20260923-221029-038` | 1/1(lag-ok) | 0/45(lag-ok,k=4) | 1 | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample3:sid 27!=58;sample4:sid 9!=27;sample5:sid 18!=9;sampl) |
| 26 | Past | The Last Human | `BossFinalRobot` | Past 流程 | `20260923-203720-437` | 1/1(lag-ok) | 1/44(lag-ok,k=5) | 1 | 1 | 1 | 1 | 1 | PASS |
| 27 | Bullet Hell | Lich | `Lich` | `tt_bullethell` | `20260923-202637-852` | 1/1(lag-ok) | 1/0(lag-ok) | 1 | 1 | 1 | 1 | 1 | PASS |

### 6.2 小怪矩阵（143 行，资料库 §2；`风险` = 资料库行为描述命中「召唤/分身/投影/伪装/钻地/变形/复活/不可杀/免疫/光照/瞬移/消失/爆炸/分裂/阶段/轨道/激光/跨房/追随/抓取」等关键词）
| # | 名称 | Base HP | Ammonomicon | 风险 | runId | pos | sid | color | shadow | light | particles | verdict |
|---:|---|---|:---:|---|---|---|---|---|---|---|---|---|
| 1 | Bullet Kin | 15 | 有 |  | `20260924-084510-022` | 1/1(lag-ok) | 0/53(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 2 | Bandana Bullet Kin | 15 | 有 |  | `20260924-084510-022` | 0/0(lag-ok) | 0/48(OUT,k=6) | 1 | 1 | 1 | 1 | **FAIL**(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 3 | Veteran Bullet Kin | 15 | 有 |  | `20260924-084510-022` | 1/1(lag-ok) | 0/8(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 4 | Tanker | 18.8 | 有 |  | `20260924-084510-022` | 0/0(lag-ok) | 1/54(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 5 | Minelet | 15 | 有 |  | `20260924-084510-022` | 0/0(lag-ok) | 1/54(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 6 | Cardinal | 22.5 | 有 |  | `20260924-084510-022` | 0/0(lag-ok) | 0/53(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 7 | Shroomer | 30 | 有 |  | `20260924-084510-022` | 1/1(lag-ok) | 0/49(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 8 | Ashen Bullet Kin | 15 | 有 | 高风险 | `20260924-084510-022` | 1/1(lag-ok) | 0/36(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 9 | Mutant Bullet Kin | 20 | 有 |  | `20260924-084510-022` | 1/1(lag-ok) | 1/49(OUT) | 1 | 1 | 1 | 1 | PASS |
| 10 | Fallen Bullet Kin | 20 | 有 |  | `20260924-084510-022` | 1/1(lag-ok) | 0/50(lag-ok,k=5) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 11 | Office Bullet | 20 | 无 |  | `20260924-084816-844` | 0/0(lag-ok) | 1/43(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 12 | Office Bullette | 20 | 无 |  | `20260924-084816-844` | 0/0(lag-ok) | 0/53(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 13 | Western Bullet Kin | 22.5 | 无 |  | `20260924-084816-844` | 0/0(lag-ok) | 0/54(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 14 | Pirate Bullet Kin | 15 | 无 |  | `20260924-103909-912` | 0/0 | 0/-1 | 0 | 0 | 0 | 0 | **FAIL**(no client rows) |
| 15 | Bullet Fish | 15 | 无 |  | `20260924-084816-844` | 0/0(lag-ok) | 0/43(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 16 | Red Bullet Fish | 15 | 无 |  | `20260924-084816-844` | 0/0(lag-ok) | 0/50(OUT,k=5) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 17 | Knight Bullet Kin | 25 | 无 |  | `20260924-084816-844` | 1/1(lag-ok) | 0/53(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 18 | Brollet | 15 | 无 | 高风险 | `20260924-084816-844` | 0/0(lag-ok) | 0/24(lag-ok,tail=36) | 0 | 1 | 0 | 0 | **FAIL**(sample8:replica missing;sample9:replica missing;sample10:replica missing;sample1) |
| 19 | Chancellor | 1000 | 无 |  | `20260924-084816-844` | 0/1(lag-ok) | 0/45(lag-ok,k=3) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;sample42:pos 171.375,21.1875!=172.659714,20.185318;) |
| 20 | Chancellor (Revenge) | 1000 | 无 |  | `20260924-084816-844` | 0/0(lag-ok) | 0/51(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample36:pos 172.8125,21.0625!=173.06575,20.2535286;sample40:shadow 0!=1;sample4) |
| 21 | Old Chancellor | 1000 | 无 |  | `20260924-084816-844` | 0/1(lag-ok) | 0/46(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 22 | Red-Caped Bullet Kin | 15 | 无 | 高风险 | `20260924-084816-844` | 0/0(lag-ok) | 0/51(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 23 | Chance Kin | 20 | 有 | 高风险 | `20260924-084816-844` | 1/1(lag-ok) | 0/53(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 24 | Keybullet Kin | 20 | 有 | 高风险 | `20260924-084816-844` | 0/1(lag-ok) | 0/59(OUT) | 0 | 1 | 1 | 1 | **FAIL**(-) |
| 25 | Confirmed | 45 | 有 |  | `20260924-084816-844` | 1/1(lag-ok) | 1/34(OUT) | 1 | 1 | 1 | 1 | PASS |
| 26 | Red Shotgun Kin | 30 | 有 |  | `20260924-084816-844` | 0/1(lag-ok) | 0/31(lag-ok,k=6) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 27 | Blue Shotgun Kin | 40 | 有 |  | `20260924-085124-510` | 0/0(lag-ok) | 0/47(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 28 | Veteran Shotgun Kin | 33.8 | 有 |  | `20260924-085124-510` | 0/0(lag-ok) | 0/46(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample46:pos 162.3125,13.6875!=162.598,14.6222811;) |
| 29 | Mutant Shotgun Kin | 32 | 有 |  | `20260924-085124-510` | 0/0(lag-ok) | 0/48(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 30 | Executioner | 55 | 有 | 高风险 | `20260924-085124-510` | 0/0(lag-ok) | 1/50(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 31 | Ashen Shotgun Kin | 20 | 有 | 高风险 | `20260924-085124-510` | 0/0(lag-ok) | 0/43(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 32 | Shotgrub | 20 | 有 |  | `20260924-085124-510` | 0/0(lag-ok) | 0/49(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 33 | Pirate Shotgun Kin | 30 | 无 |  | `20260924-085124-510` | 1/1(lag-ok) | 0/47(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 34 | Western Shotgun Kin | 40 | 无 |  | `20260924-085124-510` | 0/0(lag-ok) | 0/49(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 35 | Sniper Shell | 18.8 | 有 | 高风险 | `20260924-085124-510` | 1/1(lag-ok) | 1/29(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 36 | Professional | 21 | 有 | 高风险 | `20260924-085124-510` | 1/1(lag-ok) | 0/36(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 37 | Gummy | 26.3 | 有 | 高风险 | `20260924-085124-510` | 0/0(lag-ok) | 0/55(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample8:outline 1!=0;sample9:outline 1!=0;sample10:outline 1!=0;sample11:outline) |
| 38 | Skullet | 15.8 | 有 |  | `20260924-085124-510` | 0/0(lag-ok) | 0/52(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 39 | Skullmet | 21.1 | 有 |  | `20260924-085124-510` | 1/1(lag-ok) | 0/56(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample20:shadow 0!=1;) |
| 40 | Spent | 4.2 | 有 |  | `20260924-085124-510` | 1/1(lag-ok) | 0/26(lag-ok,k=4) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 41 | Zombullet | 4.2 | 无 | 高风险 | `20260924-085124-510` | 1/1(lag-ok) | 1/4(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 42 | Bomb Bot | 10 | 无 | 高风险 | `20260924-085124-510` | 0/0(lag-ok) | 0/49(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;sample43:pos 171.4375,16.125!=171.4375,17.6598816;) |
| 43 | Mouser | 1 | 无 |  | `20260924-085431-711` | 0/0(lag-ok) | 0/53(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample37:pos 167.0625,21.9375!=166.194244,21.7979641;) |
| 44 | Creech | 20 | 有 |  | `20260924-085431-711` | 0/0(lag-ok) | 0/59(OUT,k=1) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 45 | Hollowpoint | 25 | 有 | 高风险 | `20260924-085431-711` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 46 | Bombshee | 45 | 有 | 高风险 | `20260924-085431-711` | 0/0(lag-ok) | 0/27(OUT,tail=33) | 0 | 1 | 0 | 0 | **FAIL**(sample9:replica missing;sample10:replica missing;sample11:replica missing;sample) |
| 47 | High Priest Candle Man | 1 | 无 | 高风险 | `20260924-085431-711` | 1/1(lag-ok) | 0/48(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 48 | Candle Guy | 15 | 无 |  | `20260924-085431-711` | 0/0(lag-ok) | 0/52(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 49 | Cactus | 30 | 无 |  | `20260924-085431-711` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 50 | Rubber Kin | 13 | 有 |  | `20260924-085431-711` | 0/0(lag-ok) | 0/59(OUT) | 1 | 1 | 1 | 0 | **FAIL**(sample7:outline 1!=0;sample8:outline 1!=0;sample9:outline 1!=0;sample10:outline ) |
| 51 | Tazie | 12 | 有 |  | `20260924-085431-711` | 0/0(OUT) | 0/57(OUT,k=6) | 1 | 1 | 1 | 0 | **FAIL**(sample7:outline 1!=0;sample8:outline 1!=0;sample9:outline 1!=0;sample10:outline ) |
| 52 | Musket Ball Guy | 12 | 无 |  | `20260924-085431-711` | 0/0(lag-ok) | 1/45(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample10:outline 1!=0;sample11:outline 1!=0;sample12:outline 1!=0;sample13:outli) |
| 53 | King Bullat | 26 | 有 |  | `20260924-085431-711` | 0/0(lag-ok) | 0/57(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 54 | Bullat Gargoyle | 45 | 无 |  | `20260924-085431-711` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 55 | Pinhead | 13 | 有 | 高风险 | `20260924-085431-711` | 1/1(lag-ok) | 0/52(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;) |
| 56 | Nitra | 10 | 有 | 高风险 | `20260924-085431-711` | 0/0(lag-ok) | 0/15(OUT,k=5,tail=45) | 0 | 1 | 0 | 0 | **FAIL**(sample0:shadow 1!=0;sample5:replica missing;sample6:replica missing;sample7:repl) |
| 57 | Claymore | 15 | 无 | 高风险 | `20260924-085431-711` | 0/0 | 0/15 | 0 | 1 | 0 | 0 | **FAIL**(sample4:shadow 0!=1;sample4:pos -,-!=173.841232,14.37848;sample5:replica missing) |
| 58 | m80 Guy | 10 | 无 | 高风险 | `20260924-085431-711` | 0/0(lag-ok) | 0/18(OUT,k=6,tail=42) | 0 | 1 | 0 | 0 | **FAIL**(sample0:shadow 1!=0;sample6:replica missing;sample7:replica missing;sample8:repl) |
| 59 | Mine Flayer Bell | 15 | 无 | 高风险 | `20260924-085738-471` | 0/0(lag-ok) | 0/53(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 60 | Arrowkin | 15 | 有 |  | `20260924-085738-471` | 0/0(lag-ok) | 0/57(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 61 | Blobulin | 1 | 有 |  | `20260924-085738-471` | 0/0(lag-ok) | 0/18(OUT,k=6,tail=42) | 0 | 1 | 0 | 0 | **FAIL**(sample6:replica missing;sample7:replica missing;sample8:replica missing;sample9:) |
| 62 | Blobuloid | 10 | 有 | 高风险 | `20260924-085738-471` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 63 | Blobulon | 20 | 有 | 高风险 | `20260924-085738-471` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 64 | Blobulord Death Crawler | 15 | 无 |  | `20260924-085738-471` | 0/0(lag-ok) | 0/53(lag-ok,k=3) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 65 | Poisbulin | 1 | 有 |  | `20260924-085738-471` | 1/1(lag-ok) | 1/4(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 66 | Poisbuloid | 10.8 | 有 | 高风险 | `20260924-085738-471` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 67 | Poisbulon | 19.2 | 有 |  | `20260924-085738-471` | 0/0(OUT) | 0/59(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;sample45:pos 165.75,21.6875!=164.138382,21.9916954;sample59) |
| 68 | Blizzbulon | 21.1 | 有 |  | `20260924-085738-471` | 1/1(lag-ok) | 1/4(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 69 | Leadbulon | 22.7 | 有 |  | `20260924-085738-471` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 70 | Poopulon | 20 | 有 |  | `20260924-085738-471` | 0/0(lag-ok) | 0/56(OUT,k=4) | 1 | 1 | 1 | 1 | **FAIL**(sample19:pos 162.125,10.9375!=160.65686,10.4880409;sample39:pos 162.125,10.9375!) |
| 71 | Bloodbulon | 30 | 有 |  | `20260924-085738-471` | 0/0(lag-ok) | 1/49(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample36:pos 169.6875,22.6875!=170.2105) |
| 72 | Skusket | 13 | 有 | 高风险 | `20260924-085738-471` | 1/1(lag-ok) | 0/45(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 73 | Bookllet | 25 | 有 |  | `20260924-085738-471` | 0/0(lag-ok) | 0/56(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 74 | Blue Bookllet | 25 | 有 |  | `20260924-085738-471` | 1/1(lag-ok) | 0/53(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 75 | Green Bookllet | 25 | 有 | 高风险 | `20260924-090045-724` | 0/0(lag-ok) | 0/53(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 76 | Angry Tablet | 25 | 无 |  | `20260924-090045-724` | 0/0(lag-ok) | 1/52(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 77 | Angry Necronomicon | 35 | 无 |  | `20260924-090045-724` | 0/0(lag-ok) | 0/57(OUT,k=6) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 78 | Gigi | 12 | 有 |  | `20260924-090045-724` | 0/0(lag-ok) | 0/59(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 0!=1;) |
| 79 | Parrot | 12 | 无 |  | `20260924-090045-724` | 0/0(lag-ok) | 0/45(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 80 | Muzzle Wisp | 19 | 有 |  | `20260924-090045-724` | 0/0(lag-ok) | 0/59(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample4:shadow 0!=1;sample4:pos 163.1875,18.875!=163.1875,17.6256466;sample5:sha) |
| 81 | Muzzle Flare | 15.9 | 有 |  | `20260924-090045-724` | 1/1(lag-ok) | 0/56(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample6:shadow 0!=1;sample7:shadow 0!=1;sample8:shadow 0!=1;sample20:shadow 0!=1) |
| 82 | Cubulon | 30 | 有 |  | `20260924-090045-724` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 83 | Chancebulon | 50 | 有 |  | `20260924-090045-724` | 1/1(lag-ok) | 0/57(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;) |
| 84 | Cubulead | 18.2 | 有 |  | `20260924-090045-724` | 1/1(lag-ok) | 0/58(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 85 | Apprentice Gunjurer | 18.8 | 有 |  | `20260924-090045-724` | 0/0(lag-ok) | 0/56(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample5:shadow 1!=0;sample25:shadow 1!=0;sample45:shadow 1!=0;) |
| 86 | Gunjurer | 15.8 | 有 |  | `20260924-090045-724` | 0/0(OUT) | 0/58(OUT) | 1 | 1 | 1 | 0 | **FAIL**(sample5:pos 172.21875,11.6875!=172.700821,10.1736193;sample8:outline 1!=0;sample) |
| 87 | High Gunjurer | 24 | 有 | 高风险 | `20260924-090045-724` | 1/1(lag-ok) | 1/55(OUT) | 1 | 1 | 1 | 1 | PASS |
| 88 | Lore Gunjurer | 30 | 有 | 高风险 | `20260924-090045-724` | 1/1(lag-ok) | 0/50(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 89 | Gunsinger | 15 | 有 |  | `20260924-090045-724` | 0/0(lag-ok) | 0/53(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 90 | Aged Gunsinger | 17.5 | 有 |  | `20260924-090045-724` | 0/0(lag-ok) | 0/56(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 91 | Ammomancer | 20 | 有 | 高风险 | `20260924-090352-059` | 0/0(lag-ok) | 0/58(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample17:pos 171.625,22.375!=171.465836,21.5002422;sample57:pos 171.625,22.375!=) |
| 92 | Jammomancer | 15 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 1/54(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 93 | Jamerlengo | 15 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 0/58(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample49:pos 163.625,23.3125!=164.28445) |
| 94 | Wizbang | 25 | 有 | 高风险 | `20260924-090352-059` | 0/0(lag-ok) | 0/57(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample9:pos 174.4375,26.9375!=175.746246,27.3401928;sample29:pos 174.4375,26.937) |
| 95 | Mimic | Vary | 有 | 高风险 | `20260924-090352-059` | 0/1(lag-ok) | 0/46(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample32:shadowOn 58!=59;sample40:shado) |
| 96 | Gun Fairy | 15 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 0/6(OUT,k=2,tail=54) | 0 | 1 | 0 | 0 | **FAIL**(sample2:replica missing;sample3:replica missing;sample4:replica missing;sample5:) |
| 97 | Bullat | 1 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 0/27(OUT,k=6,tail=33) | 0 | 1 | 0 | 0 | **FAIL**(sample9:replica missing;sample10:replica missing;sample11:replica missing;sample) |
| 98 | Shotgat | 2 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 0/38(OUT,tail=22) | 0 | 1 | 0 | 0 | **FAIL**(sample0:shadow 0!=1;sample12:replica missing;sample13:replica missing;sample14:r) |
| 99 | Grenat | 3 | 有 | 高风险 | `20260924-090352-059` | 0/0(lag-ok) | 0/24(lag-ok,tail=36) | 0 | 1 | 0 | 0 | **FAIL**(sample5:pos 164,26.6875!=164.669189,25.8289585;sample8:replica missing;sample9:r) |
| 100 | Spirat | 5 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 0/24(OUT,tail=36) | 0 | 1 | 0 | 0 | **FAIL**(sample8:replica missing;sample9:replica missing;sample10:replica missing;sample1) |
| 101 | Coaler | 19.2 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 0/53(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 102 | Gat | 12 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 0/53(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample40:shadow 1!=0;) |
| 103 | Det | 18 | 有 | 高风险 | `20260924-090352-059` | 1/1(lag-ok) | 0/56(OUT,k=5) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 104 | Gunzookie | 15 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 0/57(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 105 | Gunzockie | 15 | 有 |  | `20260924-090352-059` | 0/1(lag-ok) | 0/55(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 106 | Bullet Shark | 15 | 有 |  | `20260924-090352-059` | 0/0(lag-ok) | 0/58(lag-ok) | 1 | 0 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;sample41:pos 172.9) |
| 107 | Great Bullet Shark | 18.2 | 有 |  | `20260924-090659-185` | 0/0(lag-ok) | 0/59(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample1:shadowOn 47!=41;sample2:shadowOn 47!=41;sample3:shad) |
| 108 | Tombstoner | 20 | 有 |  | `20260924-090659-185` | 0/0(lag-ok) | 0/51(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample51:pos 165.375,16.625!=166.56131,17.3584442;) |
| 109 | KBullet | 20 | 无 |  | `20260924-090659-185` | 0/0(lag-ok) | 0/53(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 110 | Kalibullet | 20 | 无 |  | `20260924-090659-185` | 0/0(lag-ok) | 0/56(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 111 | Gun Cultist | 22.7 | 有 |  | `20260924-090659-185` | 0/0(lag-ok) | 0/59(OUT,k=6) | 1 | 1 | 1 | 1 | **FAIL**(sample19:pos 165.9375,19.375!=165.126953,18.55009;) |
| 112 | Beadie | 20 | 有 | 高风险 | `20260924-090659-185` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 113 | Snake Guy | 30 | 无 |  | `20260924-090659-185` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 114 | Ammoconda Ball | 75 | 无 | 高风险 | `20260924-090659-185` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 115 | Cylinder | 15 | 无 |  | `20260924-090659-185` | 0/0(lag-ok) | 0/54(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 116 | Red Cylinder | 15 | 无 |  | `20260924-090659-185` | 0/1(lag-ok) | 0/35(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 117 | Gun Nut | 100 | 有 |  | `20260924-090659-185` | 0/0(lag-ok) | 1/54(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 118 | Spectral Gun Nut | 54 | 有 |  | `20260924-090659-185` | 0/0(lag-ok) | 0/56(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 119 | Chain Gunner | 90 | 有 | 高风险 | `20260924-090659-185` | 1/1(lag-ok) | 0/53(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;) |
| 120 | Fungun | 15 | 有 |  | `20260924-090659-185` | 0/0(lag-ok) | 0/59(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 121 | Spogre | 60 | 有 |  | `20260924-090659-185` | 0/0(lag-ok) | 0/55(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 122 | Mountain Cube | 21.1 | 有 | 高风险 | `20260924-090659-185` | 1/1(lag-ok) | 0/45(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample40:shadow 0!=1;) |
| 123 | Lead Cube | 20 | 有 |  | `20260924-084026-141` | 1/1(lag-ok) | 1/0(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 124 | Flesh Cube | N/A | 有 | 高风险 | `20260924-084026-141` | 1/1(lag-ok) | 0/41(lag-ok,k=6) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 125 | Dead Blow | N/A | 有 | 高风险 | `20260924-103909-912` | 0/0 | 0/-1 | 0 | 0 | 0 | 0 | **FAIL**(no client rows) |
| 126 | Lead Maiden | 60 | 有 | 高风险 | `20260924-084026-141` | 0/0(lag-ok) | 1/39(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;) |
| 127 | Fridge Maiden | 60 | 无 | 高风险 | `20260924-084026-141` | 0/0(lag-ok) | 0/60(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;) |
| 128 | Misfire Beast | 48 | 有 | 高风险 | `20260924-084026-141` | 1/1(lag-ok) | 1/32(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;) |
| 129 | Phaser Spider | 60 | 有 | 高风险 | `20260924-084026-141` | 0/0(lag-ok) | 0/58(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;sample55:pos 162.6) |
| 130 | Tarnisher | 30 | 有 | 高风险 | `20260924-084026-141` | 0/0(lag-ok) | 0/56(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;sample51:pos 168.5) |
| 131 | Shambling Round | 96 | 有 | 高风险 | `20260924-084026-141` | 0/0(lag-ok) | 0/55(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 132 | Shelleton | 78 | 有 | 高风险 | `20260924-084026-141` | 1/1(lag-ok) | 0/55(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 133 | Agonizer | 50 | 有 |  | `20260924-084026-141` | 1/1(lag-ok) | 0/58(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 134 | Revolvenant | 90 | 有 |  | `20260924-084026-141` | 1/1(lag-ok) | 0/52(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 135 | Bullet Mech | 60 | 无 |  | `20260924-084026-141` | 1/1(lag-ok) | 1/3(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 136 | Gunreaper | N/A | 有 | 高风险 | `20260924-084026-141` | 0/0(lag-ok) | 0/3(lag-ok,tail=57) | 0 | 1 | 0 | 0 | **FAIL**(sample1:replica missing;sample2:replica missing;sample3:replica missing;sample4:) |
| 137 | Lord of the Jammed | N/A | 有 | 高风险 | `20260924-084026-141` | 0/0(lag-ok) | 1/6(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 138 | Bullet Kin Titan | 80 | 无 |  | `20260924-084026-141` | 0/1(lag-ok) | 1/50(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;) |
| 139 | Bullet Kin Titan Boss | 100 | 无 |  | `20260924-084334-184` | 0/0(lag-ok) | 1/52(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;) |
| 140 | Bullet Gal Titan Boss | 80 | 无 |  | `20260924-084334-184` | 0/0(lag-ok) | 0/54(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;) |
| 141 | Fuselier | 450 | 有 |  | `20260924-084334-184` | 0/0(OUT) | 0/49(OUT,k=6) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample8:pos 162.625,23.5625!=160.065521,25.3010082;sample9:p) |
| 142 | Blockner | 450 | 有 |  | `20260924-084334-184` | 0/0(lag-ok) | 0/59(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample17:pos 163.9375,22.0625!=162.317139,22.5390778;sample18:pos 163.9375,22.06) |
| 143 | Shadow Magician | 450 | 有 |  | `20260924-084334-184` | 0/0(OUT) | 1/56(OUT) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample28:pos 159.9375,16.25!=160.014923) |

### 6.3 无害动物 / 非敌对实体（6 行，资料库 §3）
| # | 名称 | Base HP | 风险 | runId | pos | sid | color | shadow | light | particles | verdict |
|---:|---|---:|---|---|---|---|---|---|---|---|---|
| 1 | Chicken | 40 | 高风险 | `20260924-084510-022` | 0/0(lag-ok) | 0/54(lag-ok,tail=6) | 0 | 1 | 0 | 0 | **FAIL**(sample18:replica missing;sample19:replica missing;sample38:replica missing;sampl) |
| 2 | Snake | 1 | 高风险 | `20260924-084510-022` | 1/1(lag-ok) | 0/51(lag-ok,k=2) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 3 | Rat | 5 |  | `20260924-084510-022` | 0/0(lag-ok) | 0/58(OUT,k=4) | 1 | 1 | 1 | 1 | **FAIL**(sample20:shadow 0!=1;sample40:shadow 0!=1;) |
| 4 | Candle Rat | 2 |  | `20260924-084510-022` | 0/0(lag-ok) | 0/58(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 5 | Kernal | 5 |  | `20260924-084510-022` | 1/1(lag-ok) | 0/36(lag-ok,k=6) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 6 | Gudetama Crawler | 1 |  | `20260924-084510-022` | 0/0(lag-ok) | 0/52(lag-ok) | 1 | 1 | 1 | 1 | **FAIL**(-) |

### 6.4 Past 专属敌人（5 行，资料库 §4）
| # | 名称 | Base HP | 风险 | runId | pos | sid | color | shadow | light | particles | verdict |
|---:|---|---:|---|---|---|---|---|---|---|---|---|
| 1 | Hegemony Soldier | 15 | 高风险 | `20260924-083847-824` | 0/0(lag-ok) | 0/54(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 2 | Terminator | 55 | 高风险 | `20260924-083847-824` | 1/1(lag-ok) | 1/6(lag-ok) | 1 | 1 | 1 | 1 | PASS |
| 3 | Imp | 25 | 高风险 | `20260924-083847-824` | 0/0(lag-ok) | 0/59(OUT) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 4 | Dr. Wolf | 4 |  | `20260924-083847-824` | 1/1(lag-ok) | 0/48(lag-ok,k=3) | 1 | 1 | 1 | 1 | **FAIL**(-) |
| 5 | Critters | 40 |  | `20260924-083847-824` | 0/0(lag-ok) | 0/53(lag-ok,k=2) | 1 | 1 | 1 | 1 | **FAIL**(sample0:shadow 1!=0;sample20:shadow 1!=0;sample40:shadow 1!=0;) |

---

## 7. 关键文件索引

| 关注点 | 文件 / 位置 |
|---|---|
| 玩家幽灵表现（隐藏迟滞 / 闪烁计数） | `src/EtgMultiplayerPlayerPresentation.cs` |
| 幽灵动画驱动（漂移只挪播放头） | `src/EtgMultiplayerMod.cs` 的 `DriveGhostAnimation` |
| 敌方复制体位置/插值 | `src/EtgMultiplayerMod.cs` 的 `InterpEntityHistory` + `src/EtgMultiplayerSampleHistory.cs` |
| 多部件身体节补件 | `src/EtgMultiplayerReplicaParts.cs` |
| 扫荡夹具（AI/保活/读数/Past 分支） | `tests/FourPlayerParitySweepScenario.cs` |
| 判据（单一口径） | `build/parity_judge.py`（`POS_*`/`SID_WINDOW`/取件身份） |
| 汇总与矩阵 | `build/tmp/rollup.py`、`build/parity_matrix.py`、`build/parity_status.py` |
| 链编排 | `build/tmp/v3-rerun-p68.ps1`（五段）、`resweep-all.ps1`、`resweep-bossroom.ps1`、`dod-regressions.ps1`、`v3-judge-chain.ps1`、`pixel-batch.ps1` |
| 台账 | `docs/execution-todo-2026-09-19.md`（F.223~F.231 是本会话的定位与修法） |
