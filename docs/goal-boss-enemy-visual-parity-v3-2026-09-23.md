# Enter the Gungeon 联机 Mod —— Boss/小怪四端视觉一致性 **v3**（判据口径 / 影子残项 / 场景稳定）

> 上一轮（v2）的终态、全部读数与逐条定性见台账 **`docs/execution-todo-2026-09-19.md` 的 F.194**（✅ 已完成）。
> 本文件**只写 v3 要做的**，不重复 v2 的过程材料；v2 的未闭清单里与本文件重叠的条目，以本文件为准。

---

## 0. 一句话目标

v2 已把"客户端看不到 Boss/小怪影子/光照/描边/入场光效"修到**通道级可证**（181 行全有 verdict、缺行 0、全行落在候选 `c23ee52a09f9`）。
v3 做三件事：**① 把 `sid` 相位记账从"不一致"升级为可量化的相位对齐判据；② 修掉唯一剩下的影子残项（悬挂类敌人复制体影子 Y 偏移），并承担随之而来的 181 行全量重扫；③ 把 trailer 演出档的两类场景级不稳定改成确定性流程**。
做完后要求：**181 行一行不少、全部落在新候选上、影子通道 181/181 全 1、三类回归全绿（不再依赖"红项有理由"）**。

---

## 0.1 必读文件（完整路径）

| 文件 | 完整路径 | 作用 |
|---|---|---|
| **v3 提示词**（本文件） | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\goal-boss-enemy-visual-parity-v3-2026-09-23.md` | 目标 / 根因 / 判据 / 命令 / 验收 |
| v2 提示词（历史，仍要读 §5.2 关键字表与 §10 未闭清单） | `multiplayer_mod/docs/goal-boss-enemy-visual-parity-2026-09-23.md` | 上一轮口径与矩阵骨架 |
| **实体资料库**（矩阵唯一来源） | `multiplayer_mod/docs/etg-boss-enemy-wiki-catalog-2026-09-23.md` | 27 Boss + 143 小怪 + 6 无害动物 + 5 Past 敌人 |
| **台账**（R2 回填目标） | `multiplayer_mod/docs/execution-todo-2026-09-19.md`（F.194 起） | 每完成一项按 §0.5 格式回填 |
| 矩阵文档（v2 产物） | `multiplayer_mod/docs/boss-enemy-visual-parity-matrix-2026-09-23.md` | 181 行读数 |
| 收尾报告（v2 产物） | `multiplayer_mod/build/tmp/finalize-report.txt` | 九步判据的原始输出 |

## 0.2 开工前 60 秒自检（确认基线未变）

```powershell
cd "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod"
python build\parity_status.py --builds        # 期望：c23ee52a09f9=<N> 只（全部行 = 该候选）
python build\tmp\rollup.py                    # 期望：有复算=181 可见一致=146 可见不一致=35
python build\check_matrix_coverage.py docs\boss-enemy-visual-parity-matrix-2026-09-23.md   # 期望：TOTAL 缺 0
ls build\candidates\r8-c23ee52a09f9-p67-dc2b0e.json   # 当前候选 profile
```

数字与上表不符 ⇒ 先按 §5 重跑基线，不要直接改代码。

---

## 1. 现状交接（**v2 已完成，禁止重做**）

已修并已复跑验证（改动与证据见 F.192/F.193/F.195 + F.194）：

1. 复制体影子门禁按 `HasShadow`（`RestoreReplicaNativeVisuals`）；
2. 定义包 +1 字节 realBody 位；
3. 复制体激活；
4. `realPrefab` 子节点兜底（治 `replica missing`）；
5. 复制体影子**高度**对齐（照抄原生 `AIActor.Start` 的三处收尾）。

v2 终值（**v3 的起跑线**）：

```
构建分布：c23ee52a09f9=196 只（无行停留在改前构建）
有复算=181  可见一致=146  可见不一致=35
分类：{'帧号(相位)': 35, '影子': 1}
覆盖自检：TOTAL 应覆盖 181，缺 0（27 / 143 / 6 / 5 四组）
R3：端次=144 跑批=36  p95 中位=18.0ms 均值=16.8ms 最大=35.3ms  >50ms 端次=0
回归：bosscase(twins/gorgun) PASS；altboss -BossKey OldBulletKing 17/17 PASS；trailer 3 跑 3 红（两类场景原因）
```

**不要重做**：v2 §3.3 已修项、上述 5 条、以及 v2 的 `OldBulletKing` 关键字修正（`oldking` 是错的，实测关键字是 `OldBulletKing`）。

---

## 2. 主线 A：`sid` 相位记账升级（35 行）

**现象**：`rollup.py` 严格口径下 35 行"可见不一致"，`detail` 形如
`B:sid ['38','50','52'] not in host-frames`、`D:sid ['55'] not in host-frames`、`B:sid ['13','15'] not in host-frames`。
典型名单：Bandana Bullet Kin、Blobulord、Bomb Bot、Bombshee、Spirat、Tarnisher、Wallmonger、Western Bullet Kin、Wizbang、m80 Guy、BunkerBoss、Shopkeep_Boss…（完整名单见 `finalize-report.txt` 的 rollup 段）。

**已定位的机制**：`build/parity_judge.py` 的相位容忍是"**客户端采样点的 spriteId 必须出现在主机 ±2 个采样点窗口内**"（见该文件头部口径说明 + `:114-116` 的实现）。
这 35 行是**客户端帧号根本不在主机的 20 点采样集合里**——即容忍窗口**按采样点计数**、而采样是等间隔墙钟采样，动画快时主机那 20 个点覆盖不到客户端出现过的帧。

**修法建议（按顺序试，每条都要出数）**：
1. **先量化相位距离**：在夹具/复算里记录主机与客户端各自的 `sid` **序列**（不是集合），算"客户端第 k 个采样点相对主机序列的最小帧距"，输出分布（中位/最大）。据此判断是"差 1~2 帧"还是"真的不同组帧"。
2. **按帧距而不是采样点定窗口**：把容忍判据改成"客户端帧号出现在主机序列的 ±W 帧内"，`W` 由第 1 步分布决定（建议先取 `W = 2~3 帧`），并把 `W` 写进判据文件头部与台账。
3. **提高采样密度**（可选，与 2 并联）：`-etgm-sweep-samples` 由 20 提到 40~60 并缩短间隔，看 35 行是否自然收敛（若收敛 ⇒ 就是采样稀疏，判据口径无需放宽）。
4. **让 `rollup.py` 与 `parity_judge.py` 口径一致**：现在矩阵记 `PASS(lag)`、rollup 记"不一致"，两套账并存 ⇒ v3 要求**单一口径**（rollup 也按相位对齐判，并把"相位差"作为一列输出）。

**判据**：
- 35 行的 `detail` 从"not in host-frames"变成"相位差 = N 帧（N ≤ W）"或"确实不同组帧（附帧序列证据）"；
- `rollup.py` 输出新增"相位对齐"一列，`可见不一致` 的剩余项**逐条**给出"不同组帧"的帧序列对照。

**验收**：若结论是"采样噪声"⇒ 181 行应全部落在"可见一致（含相位对齐）"；若确有"不同组帧"的实体 ⇒ 每只都要有实测帧序列 + 根因（例如某动画在客户端被 `AIActor.OverrideMotion`/状态机路径改写）。

---

## 3. 主线 B：唯一影子残项（Dead Blow）+ 181 行全量重扫

**现象**：181 行里唯一 `shadowOK=0` 的是 **Dead Blow**（`guid=22fc2c2c45fb47cf9fb5f7b043a70122`，`prefab=GripMaster`）。
四端逐列对差（`<run>/<role>/parity-sweep.tsv`）：

```
DIFF shadowY {host 147.45 | clients 147.75}      ← Δ=0.30 游戏单位 ≈ 4.8px@1080p，即唯一的 shadowOK=0
DIFF posZ    {host 152.0625 | clients 143.8125}  ← 见主线 D
DIFF sprite  {host GripMaster(Clone) | clients EtgmEnemy_59}   ← 预期（客户端持复制体）
```

**为什么是它**：`GripMaster` 是**悬挂类**敌人（贴天花板/挂点），其影子 Y 由挂点高度参与计算；v2 的影子高度对齐（F.195）是按"照抄 `AIActor.Start` 三处收尾"做的，未覆盖"影子 Y 随挂点变化"的情形。

**已定位的代码位置（v2 现场留下的锚点）**：
- 影子创建与反射/兜底：`src/EtgMultiplayerMod.cs:2191-2233`
  （`ResolveBlobShadowBuilder()`；兜底分支里 `shadow.transform.localPosition = body.UnitCenter.ToVector3ZUp() - actor.transform.position.WithZ(0f)`）；
- 计数与诊断：`src/EtgMultiplayerMod.cs:570-580`（`replicaShadowReflectionOk/Missing`、`replicaShadowFallbackOk/Failed`、`replicaShadowSkippedNoHasShadow`、`replicaShadowHeightMatched`）；
- 复制体影子渲染器句柄：`src/EtgMultiplayerEnemyVisuals.cs:337-361`（`shadow` / `introShadowDummy` / `replicaShadowOn`）；
- 原生参考：`decompiled/GameActor.cs:1073-1121`（`GenerateDefaultBlobShadow`）。

**修法建议**：
1. 先加**有界诊断**（计数器优先，禁止用"日志行是否出现"当结论）：对"影子存在但 host/client `shadowY` 差 > 0.1"的实体，落一行 `REPLICA-SHADOW-DY name=… host=… client=… dy=… src=reflection|fallback`；
2. 对比**反射路径**与**兜底路径**的 `localPosition` 公式（兜底用的是 `body.UnitCenter`，原生用的是身体 sprite 的锚点 + 高度项）⇒ 判断 Dead Blow 走的是哪条；
3. 修完后**必须**：
   - `build\make_candidate.ps1 -Note "v3 shadow y for hanging enemies"` 出**新候选**；
   - **全量重扫**（v2 的 22 批链 + 收尾六趟，约 3 小时；入口见 §5）；
   - `parity_status.py --builds` 必须变成"全部行 = 新候选哈希"；
   - 影子通道 181/181 全 1（`shadowOK` 无 0）。

**验收**：Dead Blow 的四端 `shadowY` 差 < 0.1（判据口径见 `parity_judge.py` 头部：位置 < 0.5、高度 < 0.1），且**其余 180 行无回归**（逐行 diff 旧矩阵）。

---

## 4. 主线 C：trailer 演出档的两类场景级不稳定（改测试，不改产品）

v2 三跑三红，两类原因**可复现**且都在 `tests/FourPlayerTrailerScenario.cs` 内：

| 红项 | 代码位置 | 机制 |
|---|---|---|
| `trailer wait timed out: trailer boss died` / `a native boss is present … finishing beat` | `:1130-1175`（`TrailerBossFight` / `TrailerBossDown`）、`:1153`（取 Boss 的 `Check`） | `TrailerBossFight` 的 7 轮"随机走位 4s + 四端合击 2s"**把 Boss 打死**，随后 `TrailerBossDown` 取不到 Boss / 等不到"它死" |
| `trailer wait timed out: trailer native boss intro` | `:1110-1114`（等 `GameManager.IsBossIntro` / 模组 `clientBossIntro`，20s） | 入场未在 20s 内起（同构建上一次入场正常 ⇒ 时序抖动，非产品"入场不触发"） |

**修法建议（用户已同意）**：
1. **伤害封顶**：`TrailerBossFight` 每轮开火前读 `healthHaver.GetCurrentHealth()`，低于阈值（如 15%）就停火或只做瞄准动作 ⇒ 保证 `TrailerBossDown` 一定拿到活着的 Boss；
2. **事件驱动等待**：把 `:1110-1114` 的"等 20s 看布尔"改成"**先等门落位事件**（`TRAILER-BOSS-GATE-STAGE` 的 `landed` 非空且 dist 合格）→ 再等入场"，并把超时从"固定 20s"改成"阶段化预算"（门 15s / 入场 30s），超时时打印**当时的阶段与位置**而不是只报超时；
3. 让击破节拍**不再依赖**开火节拍的结果（例如允许"Boss 已死 ⇒ 直接进击破演出"这一分支，并把该分支记为"演出降级"而非 FAIL）。

**验收**：`trailer` 连跑 2 次全绿（`RESULT: n/n passed; failures=0`），且 `TRAILER-BOSS-ALL`（四端 `ren/active/sprite/pos/dead`）读数照旧产出。

---

## 5. 附属项（与主线耦合，按序做）

**D. z 通道（`posZ`）**：v2 判据不含 z，但四端 z 实测有差：
`Lich 142.8125|137.6875`、`Pirate Bullet Kin 130.5625|130.4375`、`Dead Blow 152.0625|143.8125`。
⇒ 要么把 z 纳入判据（并解释阈值），要么在判据头部**显式豁免**并说明"z 只影响绘制层序、不影响可见一致性"的实测依据（可用 R8 的像素判据在**同房同机位**夹具上验证遮挡关系）。

**E. 多部件 Boss 部件级身份**：`Kill Pillars`（`guid=3f11bbbc439c4086a180eb0fb9990cb4`，`prefab=BossStatuesDummy`）v2 收尾读数为
`posStrict=0 posSteady=0 sidSteady=0 sidLag=60`、detail **恒定** `sid 77!=278`（20 个采样同一对），其余通道全 1。
⇒ 与 v2 §10 的 P1 #4「多部件 Boss 部件级一致性」同源：查 `wireId=57` 枚举到的是**哪一尊**石像、客户端复制体跟的是不是同一尊。

**F. R8 像素判据的前提**：v2 记 `N/A + 原因`——同序号帧四端**不同景**（证据：`build/tmp/shadow-crops/kp17-*.png`，A 在红毯房、B 在另一区域）。
⇒ v3 要求做一个**同房同机位**夹具（四端强制同一房间 + 同一机位，例如 foyer 或强制机位的空房间），让 DoD 的"`avg`/`hot` ≤25% + hot 存在性一致"**真正可判**。
工具：`build/parity_pixel_measure.py <run目录> [--frame N] [--box x0,y0,x1,y1]`（帧配对键是**序号** `visual-<序号>-f<各端帧计数>.png`，不是 `f` 后面的数字）。

---

## 6. 判据与命令（可直接复制）

```powershell
cd "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod"

# 候选（产品改动后必做；R2 口径）
powershell -NoProfile -ExecutionPolicy Bypass -File build\make_candidate.ps1 -Note "v3 <改动摘要>"

# 单趟跑（例：trailer / altboss）
powershell -NoProfile -ExecutionPolicy Bypass -File tests\run_four_player.ps1 -Scenario trailer -CandidateProfile <新候选名> -ExtraArgs "-etgm-visual-every 5"
powershell -NoProfile -ExecutionPolicy Bypass -File tests\run_four_player.ps1 -Scenario altboss -BossKey OldBulletKing -CandidateProfile <新候选名> -ExtraArgs "-etgm-visual-every 5"

# 实体扫描（例：只扫一只；文件格式见 build\parity-kp.tsv / build\parity-extras2.tsv：guid \t name \t kind）
powershell -NoProfile -ExecutionPolicy Bypass -File tests\run_four_player.ps1 -Scenario paritysweep -CandidateProfile <新候选名> `
  -ExtraArgs "-etgm-sweep-file multiplayer_mod/build/parity-kp.tsv -etgm-sweep-dwell 10 -etgm-sweep-samples 20 -etgm-sweep-intro 1 -etgm-visual-every 4"

# 判据链（收尾九步；注意 finalize.ps1 的第 2b 步写死了 v2 文档路径，v3 要改成 v3 文档或复制脚本）
python build\parity_judge.py --write
python build\parity_matrix.py
python build\parity_matrix.py --fill-goal docs/goal-boss-enemy-visual-parity-v3-2026-09-23.md
python build\tmp\fill_risk.py
python build\parity_status.py --builds
python build\parity_status.py
python build\check_matrix_coverage.py docs\boss-enemy-visual-parity-matrix-2026-09-23.md
python build\tmp\rollup.py
python build\tmp\r3sum.py
python build\parity_pixel_measure.py build/four-player/<像素跑批>

# 全量复扫链（B 之后必做；约 3 小时，22 批 + 收尾）
powershell -NoProfile -ExecutionPolicy Bypass -File build\tmp\resweep-all.ps1     # 12 批体模档 + plan-manual + 7 批演出档 + parity-extras + parity-kp
powershell -NoProfile -ExecutionPolicy Bypass -File build\tmp\dod-regressions.ps1 # twins / gorgun / altboss(OldBulletKing) / trailer / extras2 / pixel-kp
```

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

## 7. 验收标准（DoD）

1. **181 行硬指标**：§6.1(27) + §6.2(143) + §6.3(6) + §6.4(5) **全部有 `runId` 与 `verdict`**，且 `check_matrix_coverage.py` 缺行 = 0；**不接受**用族行代替实体行。
2. **构建对齐**：`parity_status.py --builds` 输出**只有一个哈希**（新候选），行数 ≥ 181。
3. **影子**：`shadowOK` **181/181 全 1**（v2 是 180/181）；Dead Blow 的 `shadowY` 四端差 < 0.1。
4. **相位**：35 行全部给出"相位差帧数"或"不同组帧"的**量化**结论；`rollup.py` 与 `parity_judge.py` **单一口径**（不一致项只剩"不同组帧"且有帧序列证据）。
5. **回归**：`bosscase`、`altboss -BossKey OldBulletKing`、`trailer` 三类**全绿**（不再是"红项有理由"）。
6. **像素判据**：在同房同机位夹具上给出 `avg`/`hot` 四端差 ≤25% 与 hot 存在性一致；若仍不可判，必须写明**新的**原因与已尝试路径。
7. **规则产物**：R1 随机点四窗截图（`build/visual/visual-<时间戳>/`，抓前确认窗口未被遮挡、先判读一张）、R3 `stutter-summary.csv`（**每跑必看**，`>50ms` 告警、`>120ms` 判失败）、R2 台账回填齐备。
8. **不可回退**：v2 已达成的项（影子门禁/realBody 位/复制体激活/realPrefab 兜底/影子高度对齐/客户端 boss `ren=1 active=1`）逐条复测**不得变红**。

---

## 8. 推进顺序

1. **[P0] 主线 C（trailer 场景改造）**：不改产品、无重扫代价，先把三类回归变绿，后续所有验证都靠它；
2. **[P0] 主线 A 第 1 步（相位距离量化）**：只读数据，先出分布再决定窗口；
3. **[P0] 主线 B（影子 Y 修复）**：改产品 → 出新候选 → **立刻**启动全量重扫（最长的关键路径）；
4. **[P1] 主线 A 第 2~4 步**：口径统一 + `rollup` 改造（可与重扫并行做，重扫结束后复算）；
5. **[P1] 附属 E（Kill Pillars 部件身份）**：在重扫批次里顺带取证；
6. **[P2] 附属 D（z 通道）与 F（同房同机位像素夹具）**；
7. **[P2] 收尾**：`finalize.ps1 -PixelRun <新像素跑批>`（记得把第 2b 步指向 v3 文档）→ 回填台账 F.196 → 终报（逐条对照 DoD）。

---

## 9. 关键文件索引

| 关注点 | 文件 / 位置 |
|---|---|
| 影子创建与反射/兜底 | `src/EtgMultiplayerMod.cs:2191-2233`（`ResolveBlobShadowBuilder`、`GenerateDefaultBlobShadow` 兜底） |
| 影子计数与诊断 | `src/EtgMultiplayerMod.cs:570-580` |
| 复制体影子渲染器 | `src/EtgMultiplayerEnemyVisuals.cs:337-361` |
| 原生影子参考 | `decompiled/GameActor.cs:1073-1121` |
| 相位判据实现 | `build/parity_judge.py:114-116` + 文件头口径说明 |
| 严格一致率口径 | `build/tmp/rollup.py`（读 `build/parity-mapping.tsv` + 各跑 `A/parity-sweep-judged.tsv`） |
| trailer 节拍与等待 | `tests/FourPlayerTrailerScenario.cs:327`（等待门）、`:1110-1114`（入场等待）、`:1130-1175`（交战/击破）、`:1153`（取 Boss 的 Check） |
| 四端跑批入口 | `tests/run_four_player.ps1`（`ValidateSet` 场景名、`-CandidateProfile`、`-ExtraArgs`） |
| 收尾九步 | `build/tmp/finalize.ps1`（`-PixelRun <跑批>`；第 2b 步的 goal 文档路径需改成 v3） |
| 复扫/回归链 | `build/tmp/resweep-all.ps1`、`build/tmp/dod-regressions.ps1`、`build/tmp/finish-reruns.ps1` |
| 实体清单 | `docs/etg-boss-enemy-wiki-catalog-2026-09-23.md` |

---

## 10. 坑与规则（v3 必须遵守）

- **R1**：每次四端实跑都要在**运行中随机时刻**抓四窗截图并**目视核对四画面对得上**；抓前确认窗口未被遮挡（曾整批抓到前台聊天客户端）；产物写进 `build/visual/`，把目录与 runId 记进台账。
- **R2**：每完成一项**必须**回填台账；产品改动后必须出候选 profile 并带 `-CandidateProfile` 跑；`.ps1` 必须 **CRLF + BOM**（改完用 `Parser::ParseFile` + 括号深度 0 双检，R6）；诊断日志**有界**（计数器优先），不要用"日志行有没有出现"当结论。
- **R3**：每跑必看卡顿（默认开 `-etgm-frame-series`；看 `p95`/`max` 与**端间差异**；异常连同 runId 记台账）。
- **R7**：判编码只认 `read` 或 Python 严格解码，**禁止**据 `grep` 的乱码去"修"文件。
- **R8**：分辨率/像素类验证只用**引擎帧缓冲**（`ScreenCapture.CaptureScreenshot`）并做**像素级测量**，不要用桌面截图判高分辨率 HUD。
- **已知坑**：runner 赛后采样阶段（`process-*.csv` 仍在写）**不要**收尸；只有"已写 `EXIT_REQUESTED` **且** 采样产物停写 >3 分钟"才是真挂起；`trailer`/`altboss` 的 `RESULT` 行落盘后游戏可能仍在收尾，属正常。
- **矩阵口径**：`docs/boss-enemy-visual-parity-matrix-2026-09-23.md` 由 `parity_matrix.py` 重生成，**不要手改**；goal 文档 §6 由 `--fill-goal` 回填。
