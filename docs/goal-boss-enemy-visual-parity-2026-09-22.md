# GOAL 提示词：四端「Boss / 小怪」表现一致性修复与全量测试（2026-09-22 交接）

## 开场语（新会话第一句直接贴这段）

> 读 `multiplayer_mod/docs/goal-boss-enemy-visual-parity-2026-09-22.md`，按里面的 goal 干：
> 修掉「客户端看不到 Boss/小怪影子、光照、描边、入场光效」这一族缺陷，并对**全部 Boss 与全部小怪**逐个实测四端一致
> （判据、命令、探针、已知根因、未闭清单都在文档里）。全程用中文汇报；遵守文档 §3.5 的 R1/R2/R3/R6/R7/R8 规则；
> 每完成一项按 R2 回填 `docs/execution-todo-2026-09-19.md`；不要重做文档 §1.3 里已修的项。

> 用法：新会话开场直接贴本文件（或贴本文件路径 + 「按这个 goal 干」）。
> 工作目录：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`
> 本文件是**自包含**的：结论、证据、代码位置、命令、验收口径都在这里，不依赖对话历史。

---

## 0. 目标（一句话）

**让「主机看到的 Boss / 小怪」与「客户端看到的同一具身体」在四个窗口里逐项一致**（位置、朝向、当前帧、颜色、影子、光照/描边、粒子光效、镜头），
并把这件事**对全部 Boss 与全部小怪逐个验证**，而不是只修用户当场截图的那一只。

参考名单（用户指定）：
- Boss 全表：<https://enterthegungeon.wiki.gg/wiki/Bosses>
- 小怪全表：<https://enterthegungeon.wiki.gg/wiki/Cult_of_the_Gundead>

---

## 1. 已经定位的**根因族**（本会话实测，别再从头查）

### 1.1 客户端「复制体」不跑原生生命周期 ⇒ 原生在生命周期里做的**表现初始化**全部缺失

客户端上的敌人 = 模组用 `Instantiate` 造出来的复制体，随后**把所有 MonoBehaviour 关掉**
（`src/EtgMultiplayerMod.cs` 约 `HandleEnemySpawn` 内、注释 `Keep sprite geometry, but never replay native AI or animation events`）。
于是原生 `AIActor.Start()` / `Update()` 永不执行，而下面这些东西**恰好写在里面**：

| 原生位置 | 作用 | 症状（用户实测） | 现状 |
|---|---|---|---|
| `AIActor.Start()` → `if (HasShadow) GenerateDefaultBlobShadow(...)`（`decompiled/AIActor.cs:989-993`） | 建 Boss/小怪脚下的**椭圆影子** | 「主机 Boss 有影子，非主机是没有的」 | **未闭**：客户端探针仍是 `shadow=none`（见 §2.3） |
| `AIActor.Start()` → `if (procedurallyOutlined) SetOutlines(true)`（`decompiled/AIActor.cs:1029-1036`） | 建**描边**（一圈微光） | 「主机 Boss 模型周围有微弱的光芒，但是非主机没有」 | 已补：`RestoreReplicaNativeVisuals` 调 `actor.SetOutlines(true)` |
| `AdditionalBraveLight.Start()`（`decompiled/AdditionalBraveLight.cs:81` 注册进 `Pixelator.Instance.AdditionalBraveLights`） | 让身体**进像素光照列表** | 客户端 Boss 是**一具暗剪影** | 已修：复制体白名单放行 `AdditionalBraveLight` |
| `PlayParticleSystemDuringBossIntro.Update()`（`decompiled/PlayParticleSystemDuringBossIntro.cs`） | 演出期**手动推进** Boss 光效粒子（演出期时间倍率为 0） | 客户端没有入场光效 | 已修：白名单放行 |

白名单位置：`src/EtgMultiplayerMod.cs` 复制体创建循环（`if (mb is tk2dBaseSprite) continue;` 之后）。
补建函数：`RestoreReplicaNativeVisuals(EnemyState)`（同文件，紧跟 `ConfigureEnemyHitCollider` 调用）。

### 1.2 `DrawBossIntroActors` 的**影子段**曾被 Gull 专属门禁挡住

`src/EtgMultiplayerBosses.cs` 里 `DrawBossIntroActors` 原为：

```csharp
if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }   // bit0=演出中, bit3=GatlingGull
```

⇒ **除 Gatling Gull 之外的 Boss 在客户端根本不摆影子**。已把影子段提到门禁**之前**（影子对所有 Boss 都要跟）。
注意：`actor.ShadowObject == null` 时仍然什么都不做 ⇒ 见 §2.3。

### 1.3 其它本会话已修的项（别重复做）

- **原生体重复流放**：客户端把本地生成的原生敌人挪到 `+500,+500`；实测同一具身体 `AIActor.OnEnable` 会走两次 ⇒ 变成 `+1000,+1000`
  （探针读数 `(1027.25, 1032.00)`）。已加 `exiledActors` 记账，只流放一次（`ClearEnemies` 清空）。
- **Boss 帧协议扩容**（`src/EtgMultiplayerBosses.cs`，`BossRecordSize` 80 → 104）：
  新增 `zoomTarget/zoomCurrent`（主机 `CameraController.OverrideZoomScale/CurrentZoomScale`，客户端演出期逐帧镜像 + 演出结束还原）
  与 `color`（RGBA，主机 `sprite.color`，客户端逐帧写回）。两端同版本，改协议无需兼容旧端。
- **门（Boss 等待门）站位**：`tests/FourPlayerTrailerScenario.cs` 的 `TrailerSnapNearDoor` —— 站位吸附后必须仍在判定圈内
  （`ExitGateRadius` = 2.5，`src/EtgMultiplayerExits.cs:19`），否则「两个人站在范围外 ⇒ 门只认到 2/4 ⇒ 谁也没进去」。

---

## 2. 本会话实测证据（新会话的**基线**，改前改后都要拿同一口径复测）

### 2.1 坐标：**没有**发散（用户报的「卡在初始位置」在坐标层面不成立）

夹具探针 `TRAILER-BOSS-POS` / `TRAILER-BOSS-VIS` 逐轮打印**每一端**那具 Boss 身体的坐标：

```
run=20260922-232046-465（Abbey，Old Bullet King），7 轮 boss-fight 全部一致：
A fight0 (30.06, 28.63) fight3 (26.19, 27.69) fight6 (26.31, 27.75)
B/C/D 同轮 x/y **逐位相同**（只有 z 不同：客户端 z ≡ y，见 §2.2）
```

⇒ 「客户端 Boss 不动」不是坐标没同步。剩下的可见差异在**表现层**（影子/光照/描边/粒子/镜头/绘制层序）。

### 2.2 逐项对齐情况（Abbey / Old Bullet King，`run=20260922-232046-465` + 视频像素测量）

| 项 | 主机 A | 客户端 B/C/D | 判定 |
|---|---|---|---|
| actor 坐标 x/y | (27.25, 32.00) | (27.25, 32.00) | ✅ 一致 |
| `sprite.transform.localPosition` | 同 actor | 同 actor | ✅ |
| 渲染器开关 | `ren=1` | `ren=1` | ✅ |
| 当前 spriteId | `sid=48` | `sid=48` | ✅ |
| `sprite.color` | `1.00/1.00/1.00 a=1.00` | 同 | ✅ |
| 镜头缩放 | `1.000/1.000` | `1.000/1.000` | ✅（此 Boss 演出不推镜头） |
| 全局演出特效 `GameManager.s_bossIntroTime`（写进 `_BossIntroTime`） | `(0.30,6.08,12.15,18.23)` | `(0.30,6.00,12.00,18.00)` | ✅ 同步 |
| 影子 | `shadow=1:on:(29.50,32.08,31.35)` | **`shadow=none`** | ❌ **未闭** |
| 光照/描边 | 有微弱光 | 修复前是暗剪影 | 修复后像素测量已接近（见下） |
| z（绘制层序） | 真实 z（如 31.38） | z ≡ y（32.00） | ⚠️ 协议里没有 z，属已知差异 |

视频像素测量（同一屏幕区域，入场期镜头被模组对齐过 ⇒ 可直接比）：

```
修复前  t=26：A avg=46.4 hot=640 | B 30.4/0 | C 29.9/0 | D 29.9/0     ← 客户端 Boss 明显偏暗
白名单 AdditionalBraveLight 后
        t=26：A 61.1 | B 55.3 | C 56.4 | D 65.9
        t=29：A 44.2 | B 58.3 | C 50.6 | D 52.8                     ← 四端可比
```

### 2.3 影子仍缺（**第一个要修的**）

```
run=20260922-235538-230（candidate r8-…-06267e，已含「无条件补建影子」的改动）
C 端探针：shadow=none comps=light,nooutline      ← 复制体上确实**没有** ShadowObject
且日志里**没有** "replica blob shadow created" / "failed" / "method not found"
⇒ 影子分支**根本没进**。两种可能，必须用日志一次定死：
   (a) `RestoreReplicaNativeVisuals` 没被这具 actor 走到（确认它确实在 `HandleEnemySpawn` 里被调用）；
   (b) 建体**那一刻** `ShadowObject != null`（所以不进分支），之后被谁置空/销毁了
       ⇒ 需要在建体时与入场时**各打一行**（`actor.name / HasShadow / ShadowObject==null / 反射方法==null`）对比。
```

待办（按顺序做）：
1. 在 `RestoreReplicaNativeVisuals` 里加**有界日志**（首次 3 次即可）：`actor.name / HasShadow / ShadowObject==null / AiActorGenerateBlobShadow==null`；
   并在探针 `TRAILER-BOSS-VIS` 旁边**同时**打印建体时刻的快照（可先只在建体时打一次），确认是 (a) 还是 (b)。
2. 若 `AccessTools.Method(typeof(AIActor), "GenerateDefaultBlobShadow")` 为 null ⇒ 改 `AccessTools.Method(typeof(GameActor), "GenerateDefaultBlobShadow", new[]{typeof(float)})`
   （该方法是 `protected`，定义在 `decompiled/GameActor.cs:1073`）。
3. 兜底方案（推荐同时做）：**不依赖原生方法**，用 Boss 帧里已经带过来的 `shadowSprite/shadowPosition/shadowHeight` 自建影子
   （参考 `CreateRocketSprite` 的写法，影子集合取原生 blob 的集合），并按 bit64 开关渲染器。
4. 影子建出来后，`DrawBossIntroActors` 里那段逐帧写位置/精灵/高度的代码就会自动生效（它已经在门禁外）。

### 2.4 已知的其它表现缺口（新会话要逐个过）

- **Boss 入场演出**：模组只复刻了 **GatlingGull** 的入场精灵/枪（`frame.flags & 8`）。
  原生有 ~28 个 `*IntroDoer`（`decompiled/*IntroDoer.cs`：BulletKing / BulletBros / DraGun / AdvancedDraGun / HighPriest /
  Infinilich / Lich / Megalich / Helicopter(Treadnaught) / Meduzi / MetalGearRat / ResourcefulRat / TankTreader /
  Gunon(Beholster) / Blobulord / Agunim / Bashellisk / DemonWall / GiantPowderSkull / ManfredsRival / BossStatues …），
  **逐个**判定「它的入场表现是靠本体动画（可复刻）还是靠独立精灵/粒子（需要新通道）」。
- **多部件 Boss**：Treadnaught 履带、Beholster 眼球/手臂、Kill Pillars 四柱、Bullet Bros 双子阴影、Ammoconda 身体节、
  Mine Flayer 铃铛/剑、High Priest 蜡烛人 …… 每个部件的复制体是否都建了、表现是否对齐。
- **小怪侧**：约 100 种（Bullet Kin 家族 / Shotgun Kin 家族 / Blobulon 家族 / Gunjurer 家族 / 炸弹类（Bullat/Shotgat/Grenat/Spirat）、
  Shelleton（死后复活）、Lead Maiden（壳）、Cubulon/Cubulead、Gun Nut/Spectral Gun Nut、Chain Gunner、Gripmaster、Tarnisher、
  Killithid（分身/幻象）、Phaser Spider（钻地）、Misfire Beast（伪装/幻影）、Gunzookie、Bombshee、Lord of the Jammed（**每端本地权威**，见 `src/EtgMultiplayerLordOfTheJammed.cs`）……
  ⇒ 逐类验证：影子/描边/光照/粒子/多部件/换皮（jam、elite、黑幻影 `CheckForBlackPhantomness`）/死亡表现。
- **敌方子弹**与敌人表现相关但已有专门通道（`EtgMultiplayerProjectiles.cs`、`ShotsVisibility*`），不在本次范围，除外观契约回归外不要动。

---

## 3. 方法（照做即可复现所有读数）

### 3.1 出候选 + 跑一次四端「trailer」镜次

```powershell
cd G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
# 1) 只改夹具也要重出候选（runner 会校验候选输入一致）
powershell -NoProfile -ExecutionPolicy Bypass -File build/compile-fixture-check.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File build/compile-product-check.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File build/make_candidate.ps1 -Note "<一句话改动>"

# 2) 录一次（take.py 自动取**最新**候选；四窗口必须没被遮挡）
cd dist/promo
python tools/take.py trailer --tag T-<名字> --extra "-trailer-resolution 960x540 -etgm-trailer-floor tt_cathedral -etgm-trailer-direct 1 -etgm-debug true -etgm-godmode true" --max-seconds 600
# 产物：dist/promo/takes/T-<名字>.mkv + .json；跑根：build/four-player/<runId>/{A,B,C,D}/player.log
```

### 3.2 层（floor）→ 场景名对照（实测）

```
TRAILER-FLOORS want=gungeon hit=none scenes=tt_foyer,tt_castle,tt5,tt_mines,tt_catacombs,tt_forge,tt_bullethell
```

| 层 | 场景名（`-etgm-trailer-floor`） | Boss 池 |
|---|---|---|
| 1 Keep of the Lead Lord | `tt_castle` | Bullet King / Gatling Gull / Trigger Twins |
| 2 Gungeon Proper | **`tt5`** | Ammoconda / Beholster / Gorgun |
| 3 Black Powder Mine | `tt_mines` | Cannonbalrog / Mine Flayer / Treadnaught（+ 秘密 Boss Blockner） |
| 4 Hollow | `tt_catacombs` | High Priest / Kill Pillars / Wallmonger |
| 5 Forge | `tt_forge` | High Dragun（+ 秘密 Boss Door Lord 可出现在 2/3/4 层） |
| 6 Bullet Hell | `tt_bullethell` | Lich |
| 秘密：Abbey of the True Gun | `tt_cathedral` | Old King（= 内部名 `OldBulletKing`） |
| 秘密：Oubliette | `tt_sewer`（未在本会话加载列表里出现，需先解锁/换种子） | Blobulord |
| 秘密：Resourceful Rat's Lair | `tt_nakatomi`（同上） | Resourceful Rat（Boss） |
| 秘密：R&G Dept. | 需解锁 | Agunim |
| Past（过去） | 由 Past 流程进入 | Black Stache / Dr. Wolf's Monster / HM Absolution / Interdimensional Horror / Agunim / Cannon / The Last Human |

> 同一层的 Boss 由**种子**决定 ⇒ 想打指定 Boss：换种子重跑，或用 `-Scenario altboss -BossKey <关键字>` 矩阵（仓库已有）刷到为止。
> 另：`-Scenario bosscase`（`tests/FourPlayerBossCasesScenario.cs`）是既有的「Boss 视觉契约」夹具，改动前后都应跑一遍当回归。

### 3.3 判定读数（夹具已内置，直接用）

`tests/FourPlayerTrailerScenario.cs` 的探针（每端各一份，落在 `player.log`）：

```
TRAILER-BOSS-VIS  role=<端> at=<阶段> pos=… spriteLocal=… ren=… active=… hOff=… scale=…
                  sprite=<名>:a<alpha>:rgb<r/g/b> sid=<spriteId> shadow=<1:on/off:pos | none>
                  comps=<light,shadowsys,introvfx,outlined,hasoutline> ai=… zoom=<cur/target>
                  introFx=(<GameManager.s_bossIntroTime>)
TRAILER-BOSS-ALL  role=<端> at=… i=<序号> pos=… ren=… active=… sprite=… dead=…     # 枚举该端**所有** IsBoss 身体
TRAILER-BOSS-POS  role=<端> i=<轮> hp=…
TRAILER-FLOORS    want=… hit=… scenes=…                                          # 选层失败时给全量场景名
```

判定口径（逐端逐项）：
1. `pos` / `spriteLocal`：x/y **逐位相同**（z 允许差，客户端 z≡y，属已知差异；若修了 z 通道则要求全同）；
2. `sid` + `sprite`：同一帧同一图；
3. `ren` / `active` / `alpha` / `rgb`：相同；
4. `shadow`：主机 `1:on:…` ⇒ 客户端必须 `1:on:…`（**当前是 `none`，本 goal 的主修项**）；
5. `comps`：客户端至少要有 `light`；`introvfx` 按 Boss 是否存在该组件比对；
6. `zoom` / `introFx`：数值同量级（`introFx` 允许 1~2 帧差）；
7. `TRAILER-BOSS-ALL`：客户端除复制体外**只允许**出现被流放的原生体（坐标 ≈ 房间坐标 +500），且必须 `ren=0`。

### 3.4 像素级四窗比对（用户口径：截图里"明显不一样"）

```bash
cd dist/promo
# 取一帧（入场期镜头被模组对齐，可直接同坐标比）
ffmpeg -y -ss <秒> -i takes/T-<名字>.mkv -frames:v 1 -q:v 2 work/chk.png
# 四窗在录屏里的位置（采集 bbox 起点 (59,213)，每窗 960x540）：A(0,0) B(984,0) C(0,568) D(984,568)
python - <<'PY'
from PIL import Image
im = Image.open('work/chk.png').convert('RGB')
wins = {'A':(0,0),'B':(984,0),'C':(0,568),'D':(984,568)}
box = (415,150,480,265)          # 目标身体所在屏幕区域（入场期四端同机位）
for name,(ox,oy) in wins.items():
    px = list(im.crop((ox+box[0], oy+box[1], ox+box[2], oy+box[3])).getdata())
    avg = sum(sum(p) for p in px)/(len(px)*3)
    hot = sum(1 for p in px if p[0]>150 and p[1]>120)
    print(name, 'avg=%.1f hot=%d' % (avg, hot))
PY
```

判据：四端 `avg` 同量级（本会话实测"修好"的样子：61/55/56/66、44/58/51/53；"没修"的样子：46/30/30/30 且 hot 只有主机 640）。

### 3.5 强制规则（本仓库既有，别漏）

- **R1**：每一次四端实跑都要在运行中**随机时刻**抓四窗口截图并核对四画面一致
  （`multiplayer_mod/tests/capture_four_windows.ps1 -Count N -MinSeconds a -MaxSeconds b -Prefix <名字>`；
  抓前先确认四窗口**没被前台应用遮挡**，先判读一张再继续）。产物落 `multiplayer_mod/build/visual/visual-<时间戳>/`。
- **R3**：每次实跑看卡顿 —— runner 默认 `-etgm-frame-series`，跑完看每端 `STUTTER role=… avgMs= p95Ms= maxMs=`
  与 `<run>/stutter-summary.csv`（`p95>50ms` 告警、`>120ms` 判失败），并人工看随机点截图有无可见卡顿。
- **R2**：每完成一项回填 `docs/execution-todo-2026-09-19.md`（§0.5 格式：状态/改动/证据/runId）。
- **R6**：改 `.ps1` 必须括号深度扫描 + `Parser::ParseFile` + 跑一次会走到该分支的场景；`.ps1` 保持 **CRLF + BOM**。
- **R7**：编码只认严格解码（`read` 或 Python `utf-8-sig`），**不要**据 `grep` 的乱码改文件。
- **R8**：分辨率相关的视觉判据用**引擎帧缓冲**（`ScreenCapture.CaptureScreenshot`）或视频帧，不要用桌面截图判 HUD 尺寸。

---

## 4. 验收标准（Definition of Done）

1. **影子**：任意 Boss/小怪，主机 `shadow=1:on:*` ⇒ 客户端 `shadow=1:on:*`（同 sprite/位置/高度），视频里四窗都能看到影子。
2. **光照/描边**：像素测量的 `avg/hot` 四端同量级（差值 ≤ 25%，且 hot 的**存在性**一致）。
3. **粒子/入场光效**：演出期四端都出现；`comps=introvfx` 一致。
4. **镜头**：演出期 `zoom` 四端一致（含会推镜头的 Boss：Treadnaught / Resourceful Rat / Megalich …）。
5. **坐标/帧/颜色**：`pos`（x/y）、`sid`、`rgb/alpha` 逐项一致（每轮至少 7 个采样点）。
6. **全量覆盖**：`docs/boss-enemy-visual-parity-<日期>.md` 里**每个 Boss、每一类小怪各一行**，
   列 `runId / 端 / pos / sid / color / shadow / light / particles / zoom / verdict(PASS|FAIL|N/A+理由)`；
   FAIL 必须附「实测 vs 期望」与后续项。
7. **回归**：`-Scenario bosscase`、`-Scenario altboss -BossKey <关键字>`、`-Scenario trailer` 三类跑批全绿（或红项有明确、可复现的定性理由）。
8. **规则**：R1/R2/R3 的产物（随机点截图目录、`stutter-summary.csv`、台账回填）齐备。

---

## 5. 建议的推进顺序（省时间的顺序）

1. **先闭影子**（§2.3）：加日志定位 → 修 AccessTools 或自建影子 → 用 Abbey（`tt_cathedral`）一次跑验四端 `shadow=1:on`。
2. **再扫"单 Boss 一层"**：`tt_castle`（Keep 三选一）、`tt5`（Gungeon Proper 三选一）、`tt_mines`、`tt_catacombs`、`tt_forge`、
   `tt_cathedral` —— 每层各跑 1~3 次（换种子刷 Boss），把 §4.6 的表填起来。
3. **再扫多部件 Boss**：Treadnaught / Beholster / Kill Pillars / Bullet Bros / Mine Flayer / High Priest / Ammoconda / Lich / Rat。
4. **再扫小怪**：优先"有特殊表现"的类（Shelleton 复活、Lead Maiden 壳、Cubulon、Gunjurer 传送、Killithid 分身、
   Phaser Spider 钻地、Misfire Beast 幻影、炸弹四兄弟、Gripmaster、Tarnisher、Boss 房随从（Chancellor / Old Chancellor / 蜡烛人））。
5. **最后补协议层**：如果发现某类表现必须靠新数据（例如 z、影子精灵集合、Boss 专属入场精灵），
   按 `BossFrame`（`src/EtgMultiplayerBosses.cs`，当前 104B/条）或敌人快照的既有形状**扩字段**（两端同版本，直接改）。

---

## 6. 关键文件索引（改哪里一目了然）

| 关注点 | 文件 |
|---|---|
| 复制体创建 / 表现初始化 / 白名单 / 流放 | `src/EtgMultiplayerMod.cs`（`OnEnemyEnabled`、`HandleEnemySpawn`、`RestoreReplicaNativeVisuals`、`ApplyEnemyVisibility`、`TickEnemyGhosts`、`BroadcastEnemySnapshotChunk`） |
| Boss 通道（帧结构/演出/影子/颜色/缩放） | `src/EtgMultiplayerBosses.cs`（`BossFrame`、`BroadcastBossState`、`HandleBossState`、`TickBossSync`、`DrawBossIntroActors`、`BeginClientBossIntro`/`EndClientBossIntro`） |
| 敌人可见性/描边/武器栈表现 | `src/EtgMultiplayerEnemyVisuals.cs` |
| 敌人作用域（哪些敌人被发布） | `src/EtgMultiplayerEnemyScope.cs` + `EtgMultiplayerEnemyViews.cs`（`PublishedEnemyScope`、`EnemyReplicaParked`） |
| Boss 等待门（进场机制） | `src/EtgMultiplayerBossAssembly.cs` |
| 夹具探针 / 演出与镜次 | `tests/FourPlayerTrailerScenario.cs`、`tests/FourPlayerBossCasesScenario.cs` |
| 四端 runner | `tests/run_four_player.ps1` |
| 候选 / 构建 | `build/make_candidate.ps1`、`build/compile-product-check.ps1`、`build/compile-fixture-check.ps1` |
| 录屏工具 | `dist/promo/tools/take.py`（+ `window_rects.py`） |
| 反编译只读参考 | `decompiled/`（`AIActor.cs`、`GameActor.cs`、`AdditionalBraveLight.cs`、`PlayParticleSystemDuringBossIntro.cs`、`GenericIntroDoer.cs`、各 `*IntroDoer.cs`、`SpriteOutlineManager.cs`） |

---

## 7. 交接时的**未闭清单**（按优先级）

1. **[P0] 客户端影子缺失**（§2.3）：所有 Boss/小怪；探针 `shadow=none`；修复路径三条（日志定位 / AccessTools 修正 / 数据自建）。
2. **[P1] 非 Gull Boss 的入场表现**：模组只有 Gull 的入场精灵通道；逐个 `*IntroDoer` 判定并补（含 `BossStatuesIntroDoer`、`HelicopterIntroDoer` 等会推镜头/放粒子的）。
3. **[P1] 多部件 Boss 的部件级一致性**（Treadnaught / Beholster / Kill Pillars / Bullet Bros / Ammoconda …）。
4. **[P2] z 通道**：敌人快照只发 x/y（客户端 z≡y），Boss 帧也没 z ⇒ 绘制层序可能与主机不同（与装饰/影子遮挡相关）。
   若某个 Boss 的可见差异被证实来自层序，就把 z 加进 Boss 帧（或快照）。
5. **[P2] 用户原报「Boss 卡在初始位置」的最终定性**：坐标已证伪（§2.1）；需在修完影子/光照后请用户复看同一段视频确认，
   并补一条「同帧四窗像素差」的自动判据进夹具，避免下次只能靠肉眼。
6. **[P3] 敌人换皮/状态表现**（jam / elite / 黑幻影 `UpdateBlackPhantomShaders` / `DisplacedImageController` 的描边）在四端是否一致。
