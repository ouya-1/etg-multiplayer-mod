

## 0.1 必读文件（**完整路径**，开工先读）

| 文件 | 完整路径 | 作用 |
|---|---|---|
| **实体资料库**（测试矩阵的唯一来源） | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\docs\etg-boss-enemy-wiki-catalog-2026-09-23.md`（仓库内相对路径：`multiplayer_mod/docs/etg-boss-enemy-wiki-catalog-2026-09-23.md`） | 27 Boss + 143 小怪 + 6 无害动物 + 5 Past 敌人的全量清单、血量倍率、单发上限、高风险实体清单 |
| **本 goal 提示词** | `multiplayer_mod/docs/goal-boss-enemy-visual-parity-2026-09-23.md` | 目标 / 根因 / 方法 / 判据 / 矩阵 / 验收 |
| 旧版提示词（历史，已被本文取代） | `multiplayer_mod/docs/goal-boss-enemy-visual-parity-2026-09-22.md` | 仅作历史留档 |
| 台账（R2 回填目标） | `multiplayer_mod/docs/execution-todo-2026-09-19.md` | 每完成一项按 §0.5 格式回填 |
| 矩阵行源 / 生成器 / 覆盖自检 | `multiplayer_mod/build/_matrix_rows.md`、`build/_gen_matrix_rows.py`、`build/check_matrix_coverage.py` | 从资料库解析生成 181 行；收尾对差 |

> 资料库的两条原始入口（资料库文件里也有）：
> Boss：<https://enterthegungeon.wiki.gg/wiki/Bosses>；小怪：<https://enterthegungeon.wiki.gg/wiki/Cult_of_the_Gundead>。

---

## 1. 目标

**同一具身体，主机看到什么，客户端就要看到什么** —— 逐项对齐：位置 / 朝向 / 当前帧 / 颜色 / 影子 / 光照 / 描边 / 粒子光效 / 镜头 / 绘制层序（z）。
覆盖范围（**全部**，不是抽样）：

| 范围 | 条目数 | 清单出处 |
|---|---:|---|
| Boss（普通楼层 + 秘密 + Past + Bullet Hell） | 27 | 资料库 §1 |
| 小怪（主表） | 143 | 资料库 §2 |
| 无害动物 / 非敌对实体 | 6 | 资料库 §3 |
| Past 专属敌人 | 5 | 资料库 §4 |

> **铁律（用户 2026-09-23 强调）**：**每一个 Boss、每一只小怪都要单独测**，不允许用"每族挑一只"代表全族。
> 合计 **181 个实体 = 181 行读数**（Boss 27 + 小怪 143 + 无害动物 6 + Past 敌人 5），缺一行即视为未完成（见 §6、§6.5、§7）。
> 同族换皮（Bullet Kin / Bandana / Veteran / Ashen / Mutant / Fallen / Office / Western / Pirate / Knight / Bullet Fish …）
> 走同一套 prefab 但**精灵集合/配色/变体参数不同**，恰恰是"看起来不一样"最容易漏的地方 ⇒ **逐个生成、逐个记行**。
> 族/楼层分组只用于**排优先级**（资料库 §7 的高风险实体先做）与**复用场景**，不能替代逐实体行。

---

## 2. 资料库怎么用（把清单变成可执行的东西）

| 资料库章节 | 在本 goal 里的用途 |
|---|---|
| §1 Boss 全量目录（27） | 生成 §6.1 的 **Boss 矩阵**（每 Boss 一行）；楼层列决定用哪个场景名去刷（见 §5.2） |
| §2 小怪全量目录（143） | 生成 §6.2 的 **小怪逐实体矩阵（143 行）**；`行为/机制摘要` 里凡是出现"召唤 / 分身 / 投影 / 伪装 / 钻地 / 死亡变形 / 不可杀 / 免疫 / 光环 / 光照"的，一律按**高风险**对待 |
| §3 无害动物（6） | 单独一组：`Chicken / Snake / Rat / Candle Rat / Kernal / Gudetama Crawler` —— 重点是"挡子弹 / 接触即死 / 提供光照"这类与**表现**相关的行为在四端一致 |
| §4 Past 敌人（5） | `Hegemony Soldier / Terminator / Imp / Dr. Wolf / Critters` —— Past 场景下的表现（Past 流程本身已有覆盖，视觉一致性要单独验） |
| §5 血量倍率 | **造场景用**：要让某实体活到能观察，就按 `Base Health × 层倍率` 估它在该层有多硬（例：Bullet Kin 15×1.85=27.75 在 Hollow） |
| §6 单发伤害上限（普通敌人 300 / 绕过的例外） | **造场景用**：想"打几下不死、好看表现"就控制单发 ≤300；要**秒杀**走模组自己的击杀路径或 `ApplyDamage(100000f, …)`（trailer 夹具已有先例） |
| §7 高风险实体 | 直接作为 §6.2 的 **P1 优先级**，并在矩阵里标注 `高风险` |
| §8 数据边界 | 只在资料库列出的范围内做矩阵；不要从 Wiki 详情页临时扩条目 |

---

## 3. 已经定位的根因族与已修项（别再从头查）

### 3.1 根因族：客户端「复制体」不跑原生生命周期

客户端敌人 = 模组 `Instantiate` 出来的复制体，随后**把所有 MonoBehaviour 关掉**
（`src/EtgMultiplayerMod.cs` 的 `HandleEnemySpawn` 内，注释 `Keep sprite geometry, but never replay native AI or animation events`）。
⇒ 原生 `AIActor.Start()/Update()` 永不执行，而下列**表现初始化恰好写在里面**：

| 原生位置 | 作用 | 用户实测症状 | 状态 |
|---|---|---|---|
| `AIActor.Start()` → `if (HasShadow) GenerateDefaultBlobShadow(...)`（`decompiled/AIActor.cs:989-993`） | 脚下**椭圆影子** | 「主机 Boss 有影子，非主机没有」 | **未闭**（见 §4.3） |
| `AIActor.Start()` → `if (procedurallyOutlined) SetOutlines(true)`（`decompiled/AIActor.cs:1029-1036`） | **描边**（一圈微光） | 「主机 Boss 周围有微弱的光芒，非主机没有」 | 已补（`RestoreReplicaNativeVisuals`） |
| `AdditionalBraveLight.Start()`（`decompiled/AdditionalBraveLight.cs:81` 注册进 `Pixelator.Instance.AdditionalBraveLights`） | 身体**进像素光照列表** | 客户端 Boss 是暗剪影 | 已修（复制体白名单放行） |
| `PlayParticleSystemDuringBossIntro.Update()`（`decompiled/PlayParticleSystemDuringBossIntro.cs`） | 演出期**手动推进**光效粒子（演出期时间倍率为 0） | 客户端没有入场光效 | 已修（白名单放行） |

### 3.2 其它根因

- `DrawBossIntroActors`（`src/EtgMultiplayerBosses.cs`）的**影子段**曾被 `flags & 9 == 9`（GatlingGull 专属）挡在门外
  ⇒ 除 Gull 外的 Boss 在客户端**完全不摆影子**。已把影子段提到门禁之前。
- 客户端本地生成的原生敌人被"流放" `+500,+500`；实测 `AIActor.OnEnable` 会对同一具身体走两次 ⇒ 变成 `+1000,+1000`。已加 `exiledActors` 记账。

### 3.3 已修项（**别重做**）

1. 复制体白名单：`PlayParticleSystemDuringBossIntro`、`AdditionalBraveLight` 不再被关。
2. `RestoreReplicaNativeVisuals`：描边补建（`SetOutlines(true)`）+ 影子兜底（反射 `GenerateDefaultBlobShadow`，**当前无效，见 §4.3**）。
3. 影子段移出 Gull 门禁（对所有 Boss 逐帧写 `shadowSprite/shadowPosition/shadowHeight` + bit64 开关）。
4. `exiledActors` 单次流放。
5. Boss 帧协议扩容（`src/EtgMultiplayerBosses.cs`，`BossRecordSize` 80 → **104**）：
   新增 `zoomTarget/zoomCurrent`（演出期逐帧镜像主机 `CameraController.OverrideZoomScale/CurrentZoomScale`，演出结束还原）与 `color`（RGBA 逐帧镜像）。
6. 门（Boss 等待门）站位吸附半径守卫 `TrailerSnapNearDoor`（`tests/FourPlayerTrailerScenario.cs`）：吸附后必须仍在 `ExitGateRadius`=2.5 圈内。

---

## 4. 实测基线（改前改后都用这套口径复测）

### 4.1 坐标**没有**发散（用户原报「卡在初始位置」在坐标层面不成立）

```
run=20260922-232046-465（Abbey / Old King），7 轮 boss-fight：
A fight0 (30.06, 28.63) → fight3 (26.19, 27.69) → fight6 (26.31, 27.75)
B/C/D 同轮 x/y **逐位相同**；只有 z 不同（客户端 z ≡ y，协议里没发 z）
```

⇒ 剩下的可见差异在**表现层**（影子 / 光照 / 描边 / 粒子 / 镜头 / 层序），不是位置同步。

### 4.2 逐项对齐（Abbey / Old King，`run=20260922-232046-465`）

| 项 | 主机 A | 客户端 B/C/D | 判定 |
|---|---|---|---|
| actor 坐标 x/y | (27.25, 32.00) | 同 | ✅ |
| `sprite.transform.localPosition` | 同 actor | 同 | ✅ |
| 渲染器开关 | `ren=1` | `ren=1` | ✅ |
| 当前 spriteId | `sid=48` | `sid=48` | ✅ |
| `sprite.color` | `1.00/1.00/1.00 a=1.00` | 同 | ✅ |
| 镜头缩放 | `1.000/1.000` | 同 | ✅（此 Boss 演出不推镜头） |
| `GameManager.s_bossIntroTime`（→ 全局 `_BossIntroTime`） | `(0.30,6.08,12.15,18.23)` | `(0.30,6.00,12.00,18.00)` | ✅ |
| 影子 | `shadow=1:on:(29.50,32.08,31.35)` | **`shadow=none`** | ❌ **未闭** |
| z（层序） | 真实 z（31.38） | z ≡ y（32.00） | ⚠️ 已知差异 |

像素测量（入场期四端镜头被模组对齐，可直接同坐标比）：

```
修复前 t=26：A avg=46.4 hot=640 | B 30.4/0 | C 29.9/0 | D 29.9/0
放行 AdditionalBraveLight 后
      t=26：A 61.1 | B 55.3 | C 56.4 | D 65.9
      t=29：A 44.2 | B 58.3 | C 50.6 | D 52.8          ← 四端可比
```

### 4.3 P0 未闭现场：客户端影子

```
run=20260922-235538-230（candidate r8-…-06267e，含"无条件补建影子"）
C 端探针：shadow=none comps=light,nooutline
日志：**没有** "replica blob shadow created" / "failed" / "method not found"
⇒ 影子分支根本没进。两种可能，必须一次定死：
  (a) `RestoreReplicaNativeVisuals` 没被这具 actor 走到（确认它确实在 `HandleEnemySpawn` 里被调用）；
  (b) 建体那一刻 `ShadowObject != null`（不进分支），之后被谁置空/销毁
      ⇒ 建体时与入场时**各打一行**（`actor.name / HasShadow / ShadowObject==null / 反射方法==null`）对比。
修法三条（建议 1+3 一起）：
  1) 修正反射：`AccessTools.Method(typeof(GameActor), "GenerateDefaultBlobShadow", new[]{typeof(float)})`（该方法是 protected，定义在 `decompiled/GameActor.cs:1073`）；
  2) 加有界日志（首次 3 次）；
  3) 兜底：**不依赖原生方法**，用 Boss 帧已带过来的 `shadowSprite/shadowPosition/shadowHeight` 自建影子（参考 `CreateRocketSprite`），按 bit64 开关渲染器。
```

---

## 5. 方法

### 5.1 出候选 + 跑一次四端镜次

```powershell
cd G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
powershell -NoProfile -ExecutionPolicy Bypass -File build/compile-fixture-check.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File build/compile-product-check.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File build/make_candidate.ps1 -Note "<一句话改动>"

cd dist/promo
python tools/take.py trailer --tag T-<名字> --extra "-trailer-resolution 960x540 -etgm-trailer-floor tt_cathedral -etgm-trailer-direct 1 -etgm-debug true -etgm-godmode true" --max-seconds 600
# 产物：takes/T-<名字>.mkv + .json；跑根 build/four-player/<runId>/{A,B,C,D}/player.log
```

### 5.2 层 ↔ 场景名（实测）与 Boss 池

```
TRAILER-FLOORS want=gungeon hit=none scenes=tt_foyer,tt_castle,tt5,tt_mines,tt_catacombs,tt_forge,tt_bullethell
```

| 资料库区域 | `-etgm-trailer-floor` | Boss（资料库 §1） | 内部名/关键字（**✅=本会话实测；其余=待验**，见下方"权威关键字表"） |
|---|---|---|---|
| Keep of the Lead Lord | `tt_castle` | Bullet King / Gatling Gull / Trigger Twins | ✅`BulletKing`（Bullet King）／✅`GatlingGull`（Gatling Gull）／✅`BulletBrosSmiley`（Trigger Twins） |
| Gungeon Proper | **`tt5`** | Ammoconda / Beholster / Gorgun | ✅`Bashellisk`（Ammoconda）／✅`Beholster`（Beholster；其 intro 组件是 `GunonIntroDoer`）／✅`Meduzi`（Gorgun，runner 实测） |
| Black Powder Mine | `tt_mines` | Cannonbalrog / Mine Flayer / Treadnaught（+ 秘密 Boss Blockner） | ✅`GiantPowderskull`（Cannonbalrog）／✅`MineFlayer`（Mine Flayer）／✅`TankTreader`（Treadnaught）／✅`ManfredsRival`（Blockner，秘密 Boss） |
| Hollow | `tt_catacombs` | High Priest / Kill Pillars / Wallmonger | ✅`HighPriest`（High Priest）／✅`BossStatuesDummy`（Kill Pillars）／✅`DemonWall`（Wallmonger） |
| Forge | `tt_forge` | High Dragun | ✅`DraGun`（High Dragun） |
| Bullet Hell | `tt_bullethell` | Lich | ✅`Lich`（Lich） |
| Abbey of the True Gun（秘密） | `tt_cathedral` | Old King | ✅`OldBulletKing`（Old King）　（本会话实测：`sprite=OldBulletKing(Clone)`、`room=OldBulletKing_Room_01`） |
| Oubliette（秘密） | `tt_sewer`（需解锁；本会话未加载到该场景名） | Blobulord | ✅`Blobulord`（Blobulord） |
| Resourceful Rat's Lair（秘密） | `tt_nakatomi`（需解锁；本会话未加载到该场景名） | Resourceful Rat | ✅`ResourcefulRat_Boss`（Resourceful Rat） |
| R&G Dept.（秘密） | 需解锁 | Agunim | ✅`BossFinalBullet_Agunim`（Agunim） |
| 秘密 Boss（随机层） | 随层 | Door Lord | ✅`BossDoorMimic`（Door Lord） |
| Past | Past 流程 | Black Stache / Dr. Wolf's Monster / HS Absolution / Interdimensional Horror / Agunim / Cannon / The Last Human | 各 Past 入口 |

- **同层 Boss 由种子决定** ⇒ 想打指定 Boss：换种子重跑，或用 `-Scenario altboss -BossKey <关键字>` / `-Scenario boss -BossKey <关键字>`（runner 默认 `bulletking`）刷到为止。
- **权威关键字表**：运行时枚举 `EnemyDatabase.Instance.Entries` 里 `healthHaver.IsBoss` 的 prefab 名（既有机制：`BOSS-CASE-SURVEY`，`tests/FourPlayerBossCasesScenario.cs:641`；`ResolveBossPrefab(key)` 按名字子串匹配，`tests/FourPlayerBossScenario.cs:782`）。**第一件事就把这张表打全并写进矩阵**。

### 5.3 敌人：**guid 驱动全量扫荡**（新夹具，本 goal 的核心产能工具）

已有能力可直接复用：
- 按 guid 取 prefab：`EnemyDatabase.GetOrLoadByGuid(guid)`；
- 在指定房间生成：`AIActor.Spawn(prefab, cell, room, false, AIActor.AwakenAnimationType.Default, false)`（既有用例：`tests/FourPlayerBossCasesScenario.cs:935`、`FourPlayerBossScenario.cs:682/861`）；
- 全量枚举：`foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)`（`tests/FourPlayerBossCasesScenario.cs:563`）。

设计（建议新增 `-Scenario paritysweep`，或扩 `bosscase`）：
0. **目标是"全量"**：guid 清单必须来自 `EnemyDatabase.Instance.Entries` 的**完整枚举**（不是手挑的名单），
   并按资料库 §2/§3/§4 的 154 个名字逐条对上；`EnemyDatabase` 里存在但资料库没写的条目也要**额外记一行**（标注"资料库外"）。
   按每跑 16 只算，小怪 143 只 ≈ **9 跑**，加无害动物 6 + Past 敌人 5 ≈ 1 跑 ⇒ 合计 **10~12 跑** 可覆盖全部小怪侧实体。
1. 每跑**只扫一组**（例如 8~16 只），把 guid 列表从命令行/文件传入（`-etgm-sweep-guids "guid1,guid2,…"` 或 `-etgm-sweep-batch 3`）；
2. 每只在**同一房间、同一格**生成，主机权威；四端用现有探针格式逐只打一行：
   `SWEEP-VIS guid=<guid> name=<prefab> pos=… sid=… rgb/alpha=… shadow=… comps=… light=… particles=… zoom=…`；
3. 用 `Base Health × 层倍率`（资料库 §5）控制"活多久"；要观察死亡表现就按 §6 的单发上限打，或走模组击杀路径；
4. 扫完写 `build/four-player/<runId>/parity-sweep.tsv`（一行一实体一端的全部读数），矩阵直接从它生成；
5. **每跑必须**：R1 随机点四窗截图 + R3 帧时表（`STUTTER … p95Ms`）。

### 5.4 判定读数（现有探针，直接用）

```
TRAILER-BOSS-VIS  role=<端> at=<阶段> pos=… spriteLocal=… ren=… active=… hOff=… scale=…
                  sprite=<名>:a<alpha>:rgb<r/g/b> sid=<spriteId> shadow=<1:on/off:pos | none>
                  comps=<light,shadowsys,introvfx,outlined,hasoutline> ai=… zoom=<cur/target>
                  introFx=(<s_bossIntroTime>)
TRAILER-BOSS-ALL  role=<端> at=… i=<序号> pos=… ren=… active=… sprite=… dead=…   # 枚举该端所有 IsBoss 身体
TRAILER-BOSS-POS  role=<端> i=<轮> hp=…
TRAILER-FLOORS    want=… hit=… scenes=…
```

逐项判据：
1. `pos`/`spriteLocal`：x/y 逐位相同（z 允许差；修了 z 通道则要求全同）；
2. `sid`+`sprite`：同帧同图；
3. `ren`/`active`/`alpha`/`rgb`：相同；
4. `shadow`：主机 `1:on:…` ⇒ 客户端必须 `1:on:…`（**当前是 `none`**）；
5. `comps`：客户端至少要有 `light`；`introvfx` 按该实体是否具备比对；
6. `zoom`/`introFx`：数值同量级（`introFx` 允许 1~2 帧差）；
7. `TRAILER-BOSS-ALL`：客户端除复制体外只允许出现被流放的原生体（≈ 房间坐标 +500）且必须 `ren=0`。

### 5.5 像素级四窗比对（"截图里明显不一样"的机器判据）

```bash
cd dist/promo
ffmpeg -y -ss <秒> -i takes/T-<名字>.mkv -frames:v 1 -q:v 2 work/chk.png
python - <<'PY'
from PIL import Image
im = Image.open('work/chk.png').convert('RGB')
wins = {'A':(0,0),'B':(984,0),'C':(0,568),'D':(984,568)}   # 每窗 960x540，采集 bbox 起点 (59,213)
box = (415,150,480,265)                                     # 目标身体所在屏幕区域（入场期四端同机位）
for name,(ox,oy) in wins.items():
    px = list(im.crop((ox+box[0], oy+box[1], ox+box[2], oy+box[3])).getdata())
    avg = sum(sum(p) for p in px)/(len(px)*3)
    hot = sum(1 for p in px if p[0]>150 and p[1]>120)
    print(name, 'avg=%.1f hot=%d' % (avg, hot))
PY
```

判据：四端 `avg` 同量级（"好"的样子：61/55/56/66、44/58/51/53；"坏"的样子：46/30/30/30 且 hot 只在主机 640）。

### 5.6 强制规则（本仓库既有）

- **R1**：每次四端实跑都要在运行中**随机时刻**抓四窗截图并核对四画面一致
  （`tests/capture_four_windows.ps1 -Count N -MinSeconds a -MaxSeconds b -Prefix <名字>`；抓前确认四窗**未被前台应用遮挡**，先判读一张再继续；产物落 `build/visual/visual-<时间戳>/`）。
- **R3**：每次实跑看卡顿（runner 默认 `-etgm-frame-series` ⇒ 每端 `STUTTER role=… avgMs= p95Ms= maxMs=` + `<run>/stutter-summary.csv`；`p95>50ms` 告警、`>120ms` 判失败），并人工看随机点截图。
- **R2**：每完成一项回填 `docs/execution-todo-2026-09-19.md`（§0.5 格式）。
- **R6**：改 `.ps1` 必须括号深度扫描 + `Parser::ParseFile` + 跑一次会走到该分支的场景；`.ps1` 保持 **CRLF + BOM**。
- **R7**：编码只认严格解码（`read` / Python `utf-8-sig`），不要据 `grep` 乱码改文件。
- **R8**：分辨率相关视觉判据用**引擎帧缓冲**或视频帧，不用桌面截图判 HUD 尺寸。

---

## 6. 全量矩阵（**逐实体**，一行都不能少）

> **铁律（用户 2026-09-23 明确要求）**：本 goal 的验收对象是**每一个实体**，不是抽样、不是每族挑一只。
> 合计 **181 行**：Boss 27 + 小怪 143 + 无害动物 6 + Past 敌人 5。
> * 族/楼层分组**只**用于排优先级与复用场景，**不能**代替逐实体行；
> * 每行必须有 `runId`（可多行共用同一次 run，前提是那次 run 真的生成过该实体并打出了四端读数）；
> * 确实无法自然生成/无法验证的实体，必须写 `N/A` + **原因** + **已尝试过的路径**，**不允许留空**；
> * 覆盖自检见 §6.5：缺一行即未完成。

产物文件建议：`docs/boss-enemy-visual-parity-<日期>.md`（每行 = 一实体；列 = 四端读数 + 判定）。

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

### 6.5 覆盖自检（机器判据，收尾必跑）

```bash
# 从资料库重新解析实体清单，与矩阵行名对差（缺行/多行都报）
cd multiplayer_mod && python build/check_matrix_coverage.py docs/boss-enemy-visual-parity-<日期>.md
```

> 参考：`build/_matrix_rows.md` 是本矩阵的**行源**（由资料库解析生成，2026-09-23 一次生成；
> 资料库更新后重跑 `build/_gen_matrix_rows.py` 即可）。扫荡夹具侧另要求：
> `parity-sweep` 的 guid 清单必须来自 `EnemyDatabase.Instance.Entries` 全量枚举，逐 guid 至少落一行读数。

## 7. 验收标准（DoD）

1. **影子**：任意 Boss/小怪，主机 `shadow=1:on:*` ⇒ 客户端 `shadow=1:on:*`（同 sprite/位置/高度）；视频四窗都能看到影子。
2. **光照/描边**：像素测量 `avg`/`hot` 四端同量级（差值 ≤25%，hot 的**存在性**一致）。
3. **粒子/入场光效**：演出期四端都出现；`comps=introvfx` 一致。
4. **镜头**：演出期 `zoom` 四端一致（含会推镜头的：Treadnaught / Resourceful Rat / Megalich / Helicopter 等 `*IntroDoer` 里调 `SetZoomScaleImmediate` 的）。
5. **坐标/帧/颜色**：`pos`(x/y)、`sid`、`rgb/alpha` 逐项一致（每实体 ≥7 个采样点）。
6. **全量覆盖（硬指标）**：§6.1（27）+ §6.2（143）+ §6.3（6）+ §6.4（5）= **181 行全部有 `runId` 与 `verdict`**；
   逐实体判定，**不接受**用族行代替实体行；FAIL 必须附「实测 vs 期望」与后续项；无法验证的写 `N/A + 原因 + 已尝试路径`。
   收尾必须跑 §6.5 的覆盖自检（缺行数必须为 0）。
7. **回归**：`-Scenario bosscase`、`-Scenario altboss -BossKey <k>`、`-Scenario trailer` 三类跑批全绿（或红项有可复现的定性理由）。
8. **规则产物**：R1 随机点截图目录、R3 `stutter-summary.csv`、R2 台账回填齐备。

---

## 8. 推进顺序

1. **[P0] 闭影子**（§4.3）：加日志定位 → 修反射或自建影子 → Abbey（`tt_cathedral`）一次跑验四端 `shadow=1:on`。
2. **[P1] 打全 Boss 关键字表**（§5.2 的运行时枚举），填 §6.1 的"内部名/关键字"列。
3. **[P1] 逐层刷 Boss**：`tt_castle` → `tt5` → `tt_mines` → `tt_catacombs` → `tt_forge` → `tt_cathedral` → `tt_bullethell`；每层换种子刷满该层 Boss 池；多部件 Boss 单独一轮。
4. **[P1] 非 Gull 入场表现**：逐个 `*IntroDoer`（`decompiled/*IntroDoer.cs` 共 28 个）判定"靠本体动画可复刻"还是"需要新通道（独立精灵/粒子/镜头）"，并把结论写进 §6.1 的 `particles`/`zoom` 列。
5. **[P1] 高风险小怪族**（资料库 §7 + §6.2 里标 `高风险` 的行）。
6. **[P2] 其余小怪族**（按 §6.2 从上往下扫）。
7. **[P2] z 通道**：若某实体的可见差异被证实来自层序（与装饰/影子遮挡相关），把 z 加进 Boss 帧或敌人快照。
8. **[P2] 用户原报「Boss 卡在初始位置」的最终定性**：坐标已证伪（§4.1）；修完影子/光照后请用户复看同一段视频确认，并把"同帧四窗像素差"做成自动判据进夹具。
9. **[P3] 换皮/状态表现**：jam / elite / 黑幻影（`UpdateBlackPhantomShaders`）/ `DisplacedImageController` 描边在四端是否一致。

---

## 9. 关键文件索引

| 关注点 | 文件 |
|---|---|
| 复制体创建 / 表现初始化 / 白名单 / 流放 | `src/EtgMultiplayerMod.cs`（`OnEnemyEnabled`、`HandleEnemySpawn`、`RestoreReplicaNativeVisuals`、`ApplyEnemyVisibility`、`TickEnemyGhosts`、`BroadcastEnemySnapshotChunk`） |
| Boss 通道（帧结构/演出/影子/颜色/缩放） | `src/EtgMultiplayerBosses.cs`（`BossFrame`、`BroadcastBossState`、`HandleBossState`、`TickBossSync`、`DrawBossIntroActors`、`BeginClientBossIntro`/`EndClientBossIntro`） |
| 敌人可见性/描边/武器栈表现 | `src/EtgMultiplayerEnemyVisuals.cs` |
| 敌人作用域（发布集合） | `src/EtgMultiplayerEnemyScope.cs` + `EtgMultiplayerEnemyViews.cs`（`PublishedEnemyScope`、`EnemyReplicaParked`） |
| Boss 等待门（进场机制） | `src/EtgMultiplayerBossAssembly.cs` |
| 探针 / 镜次 | `tests/FourPlayerTrailerScenario.cs`、`tests/FourPlayerBossCasesScenario.cs` |
| 四端 runner | `tests/run_four_player.ps1`（Scenario 白名单含 `altboss/boss/twins/gorgun/*-arena/jammed/deaths/shots/meshes/dungeon/trailer`…） |
| 候选 / 构建 | `build/make_candidate.ps1`、`build/compile-product-check.ps1`、`build/compile-fixture-check.ps1` |
| 录屏 | `dist/promo/tools/take.py`（+ `window_rects.py`） |
| 反编译只读参考 | `decompiled/`（`AIActor.cs`、`GameActor.cs`、`AdditionalBraveLight.cs`、`PlayParticleSystemDuringBossIntro.cs`、`GenericIntroDoer.cs`、各 `*IntroDoer.cs`、`SpriteOutlineManager.cs`、`ShadowSystem.cs`、`Pixelator.cs`） |
| 实体清单 | `docs/etg-boss-enemy-wiki-catalog-2026-09-23.md` |

---

## 10. 交接时的未闭清单（按优先级）

1. **[P0] 客户端影子缺失**（§4.3）：所有 Boss/小怪；探针 `shadow=none`；三条修法见 §4.3。
2. **[P1] Boss 关键字表未打全**（§5.2）：需要一次运行时枚举，把 27 个 Boss 的内部名写进矩阵。
3. **[P1] 非 Gull Boss 入场表现**：模组只有 Gull 的入场精灵通道；逐个 `*IntroDoer` 判定并补。
4. **[P1] 多部件 Boss 部件级一致性**：Treadnaught / Beholster / Kill Pillars / Bullet Bros / Ammoconda / Mine Flayer / High Priest。
5. **[P1] 高风险小怪族**（资料库 §7 全列）：Misfire Beast、Killithid、Shelleton、Ammomancer、Lead/Fridge Maiden、Phaser Spider、Tarnisher、三种 Cube、Gunreaper、LotJ、各种死亡弹幕/伪装/召唤。
6. **[P2] z 通道**（层序）与 **[P2] 用户原报的最终定性**。
7. **[P3] 换皮/状态表现**（jam / elite / 黑幻影 / displaced）。
