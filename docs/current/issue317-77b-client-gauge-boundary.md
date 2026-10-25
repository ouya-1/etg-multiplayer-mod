# #317 / #77-B 客机 N1 字段重定向与观察器矩阵边界（docs-only）

> 目的：回答 Lead 的 `BLOCKED(gauge:n1-client-fields-retargeted)` 拆票问题。本文件**不写码、不动 `src`、不动 `tests`**；
> 只给现状、接口草案与二选一结论。基线：`main` = `b78dd3a0a0b80dfead1d341bffe79623550eb12a`（本 lane 已 rebase 到此；#77 §7.29.2–4 已合）；产品树 `HEAD_src = cb85addb`（#325 后，#77 §7.28.2 记录）。

## 结论先行

**必须两条 lane；边界 Y = `ClientGaugeSource` 契约 + 写域 + 验收分开。**

- **#317（产品半，`src/**`）**：把客机可读的 N1 字段/镜像行稳定、按 `playerSlot`+`bossId` 暴露，并声明 `Capabilities`。
- **#77-B（夹具半，`tests/**`）**：5×6 矩阵骨架、参数包、三态判据、离线门；消费接口，不碰产品。
- **可以并窗，不并 lane**：同一原生窗同时带两份候选；收据分别记 `HEAD_src`、`patch317`、`patch77b` 的 sha8。
- 若强行并成一条 lane（形态 X），会把 `-- src` 的 tests-only 签章边界打破，且失败无法归因；**不推荐**（见 §3.2）。

## 1. #317 的「客户端 N1 字段重定向」现在缺什么

### 1.1 已经有、不要重复造的部分

| 已有 | 位置 | 现有字段/能力 |
| --- | --- | --- |
| 线包 `BossFrame` | `src/EtgMultiplayerBosses.cs:110-140` | `id/flags/phase/camera/height/scale/spriteOffset/introSprite/introPosition/gunSprite/introHeight/shadow*/zoomTarget/zoomCurrent/color` |
| 客机收包解码 | `src/EtgMultiplayerBosses.cs:447-479` | 把 `introSprite/introPosition/gunSprite/introHeight` 解进 `bossFrames[id]` |
| 客机替身绘制 | `src/EtgMultiplayerBosses.cs:754-805` | `bossIntroSprites[id]`、`bossIntroGuns[id]`；枪只按 bit5 建 |
| 替身表字典 | `src/EtgMultiplayerBosses.cs:20-23` | `bossIntroSprites` / `bossIntroGuns` / `bossIntroFeathers`，键都是网络 `id` |
| #316 只读量具 | `src/EtgMultiplayerBosses.cs:1111-1121` | `BossIntroSpriteSnapshot`：`found/id/spriteId/rendererReadable/rendererEnabled/phase/phaseTracked/height` |
| #316 表快照 | `src/EtgMultiplayerBosses.cs:1123-1127`、`:1156-1176` | `count/ids`（**只有 id 数组**） |
| #316 访问器 | `src/EtgMultiplayerBosses.cs:1156-1217` | `SnapshotBossIntroCount/Table/Sprite/Id/SpriteForActor/GunForActor`；**全部 private**；除 Count/Table/Sprite(id) 外均需 `AIActor` 反查 |
| 共享观察器字段 | `tests/RealPlayBossPresentationFixture.cs:240-245` | `ClientIntroFrames/ClientIntroSprites/ClientPhases/X70FlagsRaw/X70Flags/X70FlagsState` |
| 共享观察器采样 | `tests/RealPlayBossPresentationFixture.cs:931-967` | 只读 `bossFrames[*].flags`；扫全场景 `tk2dSpriteAnimator` 里 clip 名含 `intro` 的 sprite |
| 观察器序列化 | `tests/RealPlayBossPresentationFixture.cs:1939-1944` | 上述六字段原样写入收据 |
| 观察器纯逻辑 | `tests/RealPlayBossPresentationFixture.cs:2283-2295` | `Raw/Phase/Record`：`phase=flags&0x1F`、聚合 OR |
| Gull 夹具绑定 | `tests/fixtures/boss-presentation-gull-room/RealPlayBossPresentationGatlingGull.cs:650-661`、`:687-738` | 反射绑定 #316 六个方法；读数 `table/hit/fields/phase/height/animatorEnabled/gunActive/accessor/missing` |

### 1.2 缺口（按矩阵列逐项；这是 #317 真正要补的）

| # | 缺口 | 现有 file:line | 影响的 N1 矩阵列 | 完成判据 |
| --- | --- | --- | --- | --- |
| G1 | **没有 `bossId` 键的稳定访问器**：现有主路径按 `AIActor` 反查 `enemyStates`（另有一个 private 的 `int id` 版），全部 private | `src/EtgMultiplayerBosses.cs:1178-1217` | 全部六列（矩阵按 `playerSlot`+`bossId` 遍历） | `TrySlotFields(int playerSlot, int bossId, ...)` 直接按 `BossFrame.id` 取值，不要求夹具先找 actor |
| G2 | **`flags` / `phase` / 客户端入场态没有按 `playerSlot`+`bossId` 暴露**：快照只有 phase（且来自 `bossIntroPhaseSeen`），没有 `flagsRaw/flagsAggregate/clientBossIntro/clientIntroFrames` | `src/EtgMultiplayerBosses.cs:1111-1121`；观察器 `tests/...:950-963` | 灯光·屏幕 `flagSet` | 同 `playerSlot`+`bossId` 一次返回 `flagsRaw/phase/introRunning/hasMaterial/materialVisible` |
| G3 | **入场素材字段不全**：快照没有 `introPosition(x,y,z)`、`gunSprite`、`introHeight` 的 gun 侧；`introSprite/gunSprite` 只在 `BossFrame` 与 wire 里 | `src/EtgMultiplayerBosses.cs:122-125`、`:472-475`；快照 `:1111-1121` | 身体动画 `clipSet`、附属对象 `objectSet` | `ClientGaugeSlotFields` 带 `introSprite/introX,Y,Z/introHeight/gunSprite`；缺值用 `known=false`，不塌成 0 |
| G4 | **镜像行没有导出**：只有 `TableSnapshot.ids`；`bossIntroGuns/Feathers` 无逐行 sprite/gun/feather 计数、位置、renderer | `src/EtgMultiplayerBosses.cs:1123-1127`、`:20-23` | 附属对象 `objectSet`、粒子 `idSet` | `TryMirrorRows(int bossId, out ClientGaugeMirrorRow[])`：每行 `playerSlot/bossId/spriteId/gunSpriteId/featherCount/phase/rendererReadable/rendererEnabled/height/x,y,z` |
| G5a | **能力声明缺失（#317）**：没有 `Capabilities`，矩阵无法区分「产品没供」与「夹具没采」 | 全文件无 `Capabilities` | 六列全部 | 产品返回稳定 token 串；缺 token 时：`source=mirror` 格写 `unobserved(gauge-pending:<N1FieldsRetargeted>)`，`source=product` 格写 `MISSING(n1.boss:<field>)`；**不得**写 `not-implemented`/空 |
| G5b | **观察器 `catch` 静默吞错（#77-B）**：共享观察器 `tests/RealPlayBossPresentationFixture.cs:966` 与 BK 驱动三处 `catch (Exception) { }` | `tests/...:966`、BK driver `:950/:957/:963` | 六列 | 计数 + 原因串；收据能回答「为什么没采到」；门断言不得有空 `catch` 体（#77 §7.29.4 G5） |
| G6 | **观察器不是 boss 作用域**：`ClientIntroSprites` 扫全场景 animator，不按 `bossId` 限定；`ClientPhases` 只从 flags 掩码来 | `tests/RealPlayBossPresentationFixture.cs:938-949`、`:960-962` | 身体动画 `clipSet` | #77-B 侧按 `bossId` 限定 actor/animator；#317 侧只供 `bossId` 字段 + `playerSlot` 维度（不替夹具扫场景） |
| G7 | **三态语义没有落到字段层（#77-B 主责；#317 只供 `known/MISSING` 语义）**：`spriteId=-1` 同时表示「不可读」和「无素材」；`found=false` 没有 `MISSING(field)` 区分 | `src/EtgMultiplayerBosses.cs:1114-1121`、`:1190-1203` | 六列 | #317 产品返回 `known=false`/显式 sentinel，不把 -1 冒充读数；#77-B 把每格落成 `{cell, probe, state, values, samples, reason}`（#77 §7.29.4 G7） |
| G8 | **cap / 零分配约束未延伸到新访问器**：#316 已规定每帧零分配、ids 数组 ≤1 Hz；新 `bossId`/row API 尚无此声明 | `docs/current/issue80-prereg.md:882-898` | 六列（采样率） | 产品声明 `maxPlayerSlots/maxBossRows/rateHz`；每帧路径无 `new`/LINQ/foreach；数组只在低频收据取 |

**一句话**：现状是「Gull 夹具能反射读到一张只读替身表的半张脸」；#317 要补的是**按 `playerSlot`+`bossId` 的 N1 字段面 + 镜像行 + 能力声明**，不是再写一套绘制。G5b/G6/G7 的观察器侧归 #77-B。

## 2. 与 #77-B 的「矩阵列」如何对接

### 2.1 #77-B 的矩阵列（引原文）

`docs/current/issue77-bulletking-prereg.md:1141-1153` 已冻结：行 = N1..N5，列 = 6 个观察面；N1 行六格为
`clipSet(intro)` / `objectSet(introSubParts)` / `idSet(introVfx)` / `flagSet(screenFade/introLights)` / `rectSet(introCamera)` / `handleSet(introCue)`。
探针类型封闭为 7 种；每格三属性 `required/phase/source`；三态产出；行汇总规则不变。

**#77 的新规（§7.29.1 三条、§7.29.2 命名、§7.29.3 R23）必须先遵守**：

- **② 冻结记号单源**：`gauge-pending:<N1FieldsRetargeted>` 的全串全仓只允许一处字面量，由 `ClientGaugeTokens.N1FieldsRetargeted` 常量提供；#317 与 #77 骨架都引用同一常量，**本文件不重复写全串**（否则会触发 #77 门的字面量计数）。建议常量随 #317 的产品访问器放在 `src/EtgMultiplayerBosses.cs`（`public const string`），`tests` 骨架引用产品常量。
- **③ D2 白名单**：`unobserved(phase-absent:*)` 允许；`unobserved(gauge-pending:*)` **只允许出现在 `mirror` 列**，且票面要逐条写「等 #317 的哪项能力」；`must` 格不得用任何 `unobserved(*)` 充当完成。
- **§7.29.2 命名**：`bossId` = 网络 Boss id（`BossFrame.id`）；`playerSlot` = 0=host，1..3=client；本文件全部按两者改写，不使用笼统的单一参数名。
- **与 #77 冻结接口的一处差异（需 #77-B 同步一行）**：#77 PREREG 的接口行 `:1169` 仍写 `TryMirrorRows(out rows)`；sisyphus 2026-10-25 最新裁定为 `TryMirrorRows(int bossId, out rows)`。本文件按后者写；若 #77-B 不改，适配器签名对不上。
- **§7.29.3 R23**：改门后每条断言做「期望值改成不可能出现的值 ⇒ 门必须红」的反向自检，并做双向变异（observed→unobserved 与 unobserved→observed 两侧）；#317 若新增离线门，按同规则留两次读数。

### 2.2 N1 六格由谁供（边界表）

| N1 列 | 探针 | source | 供给方 | 产品字段/接口 | cap token | 缺供时写作 |
| --- | --- | --- | --- | --- | --- | --- |
| 身体动画 | `clipSet(intro)` | `scene` | #77-B（夹具扫 boss 作用域 animator） | 不要求产品供 clip 名；产品只供该 `bossId` 的 `introSprite/phase` 作交叉校验 | `n1.scene.body` | `unobserved(phase-absent:<原因>)` |
| 附属对象 | `objectSet(introSubParts)` | `mirror` | #317 | `TryMirrorRows` 的 `spriteId/gunSpriteId/featherCount/height/x,y,z` | `n1.mirror.subparts` | `unobserved(gauge-pending:<N1FieldsRetargeted>)`（mirror 列允许） |
| 粒子·拖尾·材质 | `idSet(introVfx)` | `mirror` | #317（仅当能给出粒子/材质 id；当前无稳定 id 导出） | 目前只可能给 `featherCount`，但 `idSet` 要的是 id 而非计数；**不得**用计数冒充 idSet（若要计数应走 `eventCount` 探针） | `n1.mirror.vfx` | 当前预期 `=0` ⇒ `unobserved(gauge-pending:<N1FieldsRetargeted>)`（mirror 列允许）；除非 #317 明确新增 id 导出 |
| 灯光·屏幕 | `flagSet(screenFade/introLights)` | `product` | #317 | `flagsRaw` 的 bit0/1/2/4/6 + `introRunning` | `n1.boss.flags` | `MISSING(n1.boss.flags)`（product 列不允许 gauge-pending） |
| 镜头·UI | `rectSet(introCamera)` | `product` | #317 | `cameraX/cameraY/zoomTarget/zoomCurrent`（`BossFrame.camera/zoom*`） | `n1.boss.camera` | `MISSING(n1.boss.camera)`（product 列不允许 gauge-pending） |
| 音效·音乐 | `handleSet(introCue)` | `scene` | #77-B（夹具本地音频句柄） | 不要求产品供；产品无音频通道 | `n1.scene.audio` | `unobserved(phase-absent:<原因>)` |

> 注意：上表的 `source` 与 #77-B 原文一致；`scene` 格**不因 #317 缺失而整体退化**，这正是 #77-B §7.29 的「不会整体变 unobserved」要求。

### 2.3 接口签名草案（C# 5；名字沿用 #77-B 冻结的 `ClientGaugeSource`）

**消费侧（#77-B，`tests/**`）**：

```csharp
public interface ClientGaugeSource
{
    // bossId = BossFrame.id（网络 Boss id，与 bossIntroSprites 同键）；playerSlot = 0=host，1..3=client。
    // 两个名字都要显式传，未知用 known=false；不得合并成单一笼统参数。
    bool TrySlotFields(int playerSlot, int bossId, out ClientGaugeSlotFields fields);
    bool TryMirrorRows(int bossId, out ClientGaugeMirrorRow[] rows);   // 行数受 Capabilities.maxBossRows 限制，可空数组
    bool TrySceneObjects(out string[] names);              // #77-B 自己实现
    string Capabilities { get; }                           // 产品串 + 夹具 scene 串，见 2.4
}

public struct ClientGaugeSlotFields
{
    public int playerSlot;          // 0=host，1..3=client（回显入参）
    public int bossId;              // = BossFrame.id（回显入参）
    public bool known;              // false ⇒ 该 (playerSlot,bossId) 不在当前 bossFrames；调用方写 MISSING(n1.boss:<field>)
    public byte flagsRaw;           // 当前帧，不聚合
    public byte flagsAggregate;     // 本次入场以来的 OR（可等于 raw）
    public byte phase;              // wire frame.phase
    public bool introRunning;       // bit0
    public bool hasMaterial;        // bit3
    public bool materialVisible;    // bit4
    public int introSprite;         // -1 = 无
    public float introX, introY, introZ, introHeight;
    public int gunSprite;           // -1 = 无
    public int clientIntroFrames;   // BeginClientBossIntro 次数
    public float cameraX, cameraY, zoomTarget, zoomCurrent;
}

public struct ClientGaugeMirrorRow
{
    public int playerSlot;          // 0=host，1..3=client
    public int bossId;              // = BossFrame.id
    public int spriteId;            // 替身身体 spriteId；-1 = 该行无身体
    public int gunSpriteId;         // 替身枪 spriteId；-1 = 无
    public int featherCount;        // 羽毛/粒子条目数；0 = 无
    public int phase;               // -1 = 未跟踪
    public bool rendererReadable;   // false ⇒ renderer 不可读
    public bool rendererEnabled;
    public int height;              // 与 #316 同源：bounds.size.y*16 取整；-1 = 不可读
    public float x, y, z;
}
```

**产品侧（#317，`src/EtgMultiplayerBosses.cs`，只新增、不改 wire）**：

```csharp
// EtgMultiplayerPlugin 上新增 public 成员；类型为 public 值类型（C#5）。
public bool TrySlotFields(int playerSlot, int bossId, out ClientGaugeSlotFields fields);
public bool TryMirrorRows(int bossId, out ClientGaugeMirrorRow[] rows);
public string ClientGaugeCapabilities { get; }
```

- **命名（sisyphus 2026-10-25 已裁）**：`bossId` = 网络 Boss id（`BossFrame.id`，与 `bossIntroSprites` 同键）；`playerSlot` = 玩家槽位（0=host，1..3=client）。`TrySlotFields` 是方法名（保留），但参数必须显式写 `playerSlot`/`bossId`，**不得**合并成单一笼统参数；`TryMirrorRows` 只带 `bossId`。
- **playerSlot 只接受本机槽位**：产品实现只在 `playerSlot == mySlot` 时返回值；其他槽位（本进程看不到的玩家）返回 `known=false`，调用方写 `MISSING(n1.boss:<field>)`，**不得**拿本机数据冒充别的玩家槽。
- #317 **不实现** `TrySceneObjects`（场景归 #77-B）；#77-B 的 `ClientGaugeSource` 适配器把产品三成员与自己的 scene 方法组合起来。
- 绑定方式沿用 #316/#80 的反射模式（`Gull...:687-738`）：产品方法 private/public 均可，但**签名必须稳定**；本草案建议 public，减少反射脆弱性。
- `ClientGaugeSlotFields`/`ClientGaugeMirrorRow` 由产品定义（数据由产品产生），#77-B 直接引用产品程序集类型；避免两边各定义一份导致字段漂移。
- `ClientGaugeTokens.N1FieldsRetargeted` 常量（`public const string`）随 #317 产品访问器一起定义；#77-B 骨架只引用产品常量，不复写字面量。

### 2.4 `Capabilities` 串与三态

产品串示例（分号分隔，无空格）：

```text
n1.boss.flags=1;n1.boss.phase=1;n1.boss.intro=1;n1.boss.camera=1;n1.mirror.rows=1;n1.mirror.gun=1;n1.mirror.vfx=0;n1.maxPlayerSlots=4;n1.maxBossRows=64;n1.rateHz=10
```

- 读法：token 不存在或 `=0` ⇒ 该供给不可用；**不得**假定“没写=支持”。
- 缺 token 时：`source=mirror` 格写 `unobserved(gauge-pending:<N1FieldsRetargeted>)`（与 #317 的 BLOCKED 记号同名，且只允许 mirror 列）；`source=product` 格写 `MISSING(n1.boss:<field>)`（#77 §7.29.1③ 禁止 product 列用 gauge-pending）；`source=scene` 格照常 `observed/unobserved(phase-absent)`。
- 字段不可读：`MISSING(n1.boss:<field>)` / `MISSING(n1.mirror:<field>)`；相位未发生：`unobserved(phase-absent:<原因>)`；正常：`observed(<probe>=<值> samples=n)`。
- `not-implemented` / `native-presentation-not-implemented` / 空串一律红（#77-B D1）。

### 2.5 数据流（一帧）

```text
Host 10Hz 0x70 ──> 客机 HandleBossState (src:447-479) ──> bossFrames[id]
                                                        ├─ DrawBossIntroActors (src:754-805) ──> bossIntroSprites/Guns/Feathers
                                                        └─ #317 TrySlotFields(mySlot, id)/TryMirrorRows(id) ──> #77-B ClientGaugeSource 适配器
                                                                                             └─ 矩阵 N1 六格 ──> 收据行（三态）
```

## 3. 结论：必须两条 lane，边界 Y

### 3.1 边界 Y（建议形态）

| 项 | #317（产品半） | #77-B（夹具半） |
| --- | --- | --- |
| 写域 | `src/EtgMultiplayerBosses.cs`（唯一产品文件；只新增访问器/值类型，不改 wire/绘制时序） | `tests/**`（矩阵骨架、参数包、离线门、适配器） |
| patch 口径 | `git diff --binary base..HEAD -- src` = 1 文件 | `git diff --binary base..HEAD -- src` = **0**（tests-only） |
| 接口 | 提供 `TrySlotFields/TryMirrorRows/ClientGaugeCapabilities`；不实现 scene | 定义 `ClientGaugeSource` 并组合产品三成员 + `TrySceneObjects` |
| 验收 | 构建门 + P0 原生 A/B（Gull/非 Gull）；`bit3`/`introSprite` 真实读数 | D1 三态、D2 BK 实证、D3 骨架不变性、D4 静态禁令（全离线） |
| 失败归因 | 产品没供 / 供错 ⇒ #317 | 矩阵没采 / 判错 ⇒ #77-B |
| 签章 | 本次新增 `-- src` 1 文件 + PREREG（既有 #317 单测/PREREG 不重写） | `-- src` 0 + tests 文件清单 |

### 3.2 为什么不并成一条 lane（形态 X 的代价）

1. **签章边界**：#77-B 的 tests-only 口径是 `-- src` = 0；把 #317 的 `src` 改动并进来，minos 无法再用同一口径签，必须改成混合签，历史收据不可比。
2. **验收不可合并**：#317 需要原生 P0 窗判 A/B；#77-B 的 D1-D4 全是离线矩阵判据。一条 lane 会让「离线绿」被误读成「产品已验收」。
3. **失败不可归因**：矩阵某格 `unobserved` 时，必须能分清「产品没供」（#317）还是「夹具没采」（#77-B）；两条 patch 的 sha8 是唯一干净的归因键。
4. **并行收益**：#317 的实现与 #77-B 的骨架可同时开工，只共享接口；并 lane 会把串行依赖强加给两边。

**若 Lead 仍要一条 lane（形态 X）**：建议形态 = 「一个元 lane、两个独立 commit（src commit + tests commit）、两个 patch sha8、一次并窗验收」，但明确记录这是**例外**，不改变两条线的验收口径；仍不推荐。

### 3.3 交给 Lead 的一句话

`#317` 的产品半与 `#77-B` 的矩阵半是同一接口的两端：**必须两条 lane，边界在 `ClientGaugeSource`（`bossId`+`playerSlot` 字段 + 镜像行 + Capabilities）**；可以并窗，不能并签。