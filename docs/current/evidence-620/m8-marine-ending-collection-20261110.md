# #620 客机贴图解析失败：`Marine_Ending_Collection` 的补加载路径必然失效（2026-11-10）

关联 [#620](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/620)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

m6/m7 两窗客机侧各打出 `PAST-SCENE texture unavailable`：m7 是 6 次
`Marine_Ending_Collection` + 1 次 `Default-Particle`。m6 的记录只记了次数、没有归因。
本轮查明两条**静态成立**的机制，并明确**不能**据此断言那 6 次失败的具体成因。

## 一、这个 collection 确实存在

先排除「资源里没有」。11 个 `Assets/` 顶层 bundle 里只有 3 个含 `marine` 的 collection
（`Marine`、`Marine_Swap`、`Boss_Final_Marine_Collection`）。但 `Assets/` 下还有一个
`dungeons/` 子目录，19 个包；`finalscenario_soldier` 里有：

| 项 | 值 |
|---|---|
| 包 | `Assets/dungeons/finalscenario_soldier`，AssetBundle 名 `dungeons/finalscenario_soldier` |
| `tk2dSpriteCollectionData` | `spriteCollectionName = Marine_Ending_Collection`，pathId `6276977119293869510` |
| 图集 | `textures` 1 张（`m_PathID = -5828597763733720982`），`allowMultipleAtlases = 0` |
| 同包内 | `EndingRoom_Soldier`（**场景内已 active**）、`Soldier_End_Room`、`FinalScenario_Soldier`、`PastLabMarineController` |
| 该 collection 的使用者 | **71 个 `tk2dSprite.collection` 指向它**（本包内） |
| 该 collection 的图集 | `atlas0`，1024×2048 |
| `m_IsStreamedSceneAssetBundle` | **`False`** —— 普通资源包 |
| **`m_Container` 条目数** | **1** |

它是 `Pilot_Ending_Collection` / `Jailbird_Ending_Collection` 的同族：后两个在
`shared_auto_002`（该包有 **1365** 个容器条目），Marine 这个在场景自己的包里，且**只有 1 条**。

`fs_soldier` 的 `customFloors` 条目 `dungeonPrefabPath = FinalScenario_Soldier`（非空，UnityPy 直读），
所以 `LoadCustomLevel` 走 `LoadNextLevelAsync_CR`（`decompiled/GameManager.cs:1499/1518-1520`）；
该协程在 `:2157-2159` 调 `DungeonDatabase.GetOrLoadByName(gld.dungeonPrefabPath)`，
后者在 `decompiled/DungeonDatabase.cs:8` 调
`ResourceManager.LoadAssetBundle("dungeons/" + name.ToLower())`。
**由此推出**（不是实测）`finalscenario_soldier` 会进 `ResourceManager.LoadedBundles`。
客机也确实加载了这个场景：m7 客机日志里的
`PAST-SHADER-MISSING ... owners=marine-fog/Room_Soldier_End_Room[0]/EndingRoom_Soldier(Clone)[0]/...`
说明客机本地有这个层级对象。注意这一行**只**证明本地有克隆层级，
不证明 `finalscenario_soldier` 在 `LoadedBundles` 里。

所以问题不是「包没加载」，也不是「资源不存在」。

## 二、根因一：该包唯一的容器路径不是 `<collectionName>.prefab`

`src/EtgMultiplayerPastScene.cs:1079-1102` 的补加载按 tk2d 的容器约定找：

```csharp
string suffix = "/" + collectionName.ToLowerInvariant() + ".prefab";
foreach (AssetBundle bundle in bundles.Values)
    foreach (string path in bundle.GetAllAssetNames())
        if (!path.EndsWith(suffix, ...)) continue;
```

但 `finalscenario_soldier` 的 `m_Container` 只有一条：

```
assets/data/dungeons/finalscenario_soldier.prefab  ->  m_PathID 2613238285245185712
```

`Marine_Ending_Collection`、`EndingRoom_Soldier`、`Soldier_End_Room` 全是**该 prefab 的子资源**，
`GetAllAssetNames()` 里**没有** `marine_ending_collection.prefab` 这条路径。
所以这个循环对该名字永远匹配不上 —— 与包是否加载无关。

对比 `shared_auto_002`：它有 **1365** 条容器路径，`Pilot_Ending_Collection` 这类名字
**有机会**被 `<名字>.prefab` 命中。注意这只是结构差异，不是「它们一直没出问题」——
`src/EtgMultiplayerPastScene.cs:1140-1142` 的既有注释记着 w40（2026-11-08）
客机 `Pilot_Ending_Collection` 失败 16 次。本轮没有核那两个结局集在 `#619` 之后的现状。

## 三、根因二（次要）：负结果被永久缓存，且缓存是 static、从不清空

即使将来补上容器路径，现有缓存语义仍会锁死失败：

1. **`:1084` 在真正查找之前就把 `null` 写进表**。注释写「null 也缓存，避免每帧重扫 bundle」，
   但这样「还没就绪」与「确认不存在」在表里是同一个值。
2. **`pastSceneCollections` 是 `static readonly`（`:49`），全文件没有任何一处清空它。**
   `ClearPastScene()`（声明在 `:1397`）的清理段（`:1441-1449`）逐项清
   `pastSceneViews`/`pastSceneTextures`/`pastSceneTunnels` 等，**唯独不含 `pastSceneCollections`**
   ——对该表只有 `:1083/:1084/:1099/:1119` 四处读写，没有 `Clear()`、也没有换新实例。

**这一条的影响范围要说准确**：`:1083` 的缓存 `null` 只封死它自己那条补加载路径
（`:1085-1123`），**不封** `:1146-1147` 的 `FindObjectsOfTypeAll<tk2dSpriteCollectionData>()`
也不封 `:1167-1168` 的 `FindObjectsOfTypeAll<Texture>()`——那两步每次调用都会重扫。
所以「负缓存」不是那 6 次失败的唯一成因，它只保证**一旦某次补加载失败就再也补不上**。

## 四、`FindObjectsOfTypeAll` 那条路为什么没救回来：未归因

`ResolvePastSceneTexture` 的实际顺序（`:1126-1170`）是：

1. `:1129` 读实例字典 `pastSceneTextures`
2. `:1146-1147` 扫 `Resources.FindObjectsOfTypeAll<tk2dSpriteCollectionData>()`，比 `spriteCollectionName`
3. `:1148` 未命中则 `LoadPastSceneCollection(name)`
4. `:1153-1164` 取 `found.inst` → `materialInsts[0].mainTexture` / `textures[0]`，**这一步成功就直接返回**
5. `:1165-1166` 只有第 4 步没拿到图集才走 `BraveResources.Load("Clockhair")` / `("Global VFX/shatter_mask")`
6. `:1167-1168` 扫 `FindObjectsOfTypeAll<Texture>()` 按名匹配
7. `:1169` 打 `PAST-SCENE texture unavailable` 并返回 null

客机本地确实有 `EndingRoom_Soldier(Clone)`（m7 的 owner 路径里可见），但**核实后它不是候选来源**：
该对象的 5 个组件是 Transform / placeable / 灯光渐变 / `PastLabMarineController` / Boss 子弹，
**没有 `tk2dSprite`**，所以它本身不带 collection。

真正用这个 collection 的是本包内 **71 个 `tk2dSprite`**（`collection` 字段都指向
pathId `6276977119293869510`）。只要这些 sprite 在客机本地实例化了，
`FindObjectsOfTypeAll<tk2dSpriteCollectionData>()` 就应当能命中。

**本轮没有量具能判定第 2 步为何没命中。** `:1169` 那行日志在第 2、4、6 步都失败之后才打，
它**不能**区分是哪一步失手。所以这一条保持**未归因**，不写成结论。

## 四之二、两个根因各自能解释什么（不再声称「叠加」）

- **根因一（容器路径）是静态确定的**：`GetAllAssetNames()` 里没有
  `marine_ending_collection.prefab`，`EndsWith(suffix)` 永不匹配。它证明的是
  **「补加载这条路对该名字从来就无效」**，不证明那 6 次具体失败发生在哪一步。
- **根因二（负缓存）是静态确定的**：一旦补加载路径返回 null，此后恒返回 null。
  它证明的是**「即使补加载某次本该成功也补不上」**。

两者都成立，但**「两者叠加造成 6 次然后停止」是本轮无法证明的因果**——停止也可能是
相关 view 退役后不再调用解析器。`Default-Particle` 只失败 1 次这一点与「失败会被记住」
相容，但同样不足以单独定案（它本来就只走第 6 步，每次都可重试）。

两个修复都值得做（一个让补加载可能成功，一个让失败可重试），但**优先级不由本轮的因果推断决定**，
见第五节。

## 五、已实现的修复（2026-11-10）

改动只在 `src/EtgMultiplayerPastScene.cs`，**2 处实质修改**（另 2 处注释）：

1. **补一条已知宿主**，与既有 `Timefall_Collection` 同构：`host` 的三元表达式新增
   `Marine_Ending_Collection` → `assets/data/dungeons/finalscenario_soldier.prefab`。
2. **失败不再落表**：删掉 `LoadPastSceneCollection` 开头那次
   `pastSceneCollections[collectionName] = null;`。现在只有成功才写表。

**一个被撤销的设计**：我起初还加了「失败最多重试 8 次」的计数器，独立核验指出它引入三个新问题
（计次发生在 `bundles == null` 检查之前，瞬时未就绪即可烧光额度并把名字永久锁死；
`host == null` 的名字要多扫 7 轮；新增 static 容器跨楼层保留），
与该票要消除的死锁属同类后果，只是变有界。已整段撤销。

**代价（如实记录）**：删掉负缓存后，一个**确实不存在**的 collection 名会在每次
`ResolvePastSceneTexture` 调用时重入 `LoadPastSceneCollection`，每 tick 执行
`GetAllAssetNames()` 与 `FindObjectsOfTypeAll<tk2dSpriteCollectionData>()`。
这是本修复的已知代价，未做额外防护——按项目规则，不为「理论上更稳」私自增加有界重试/放弃阈值。
若后续实测确认该重扫造成可见开销，再单独一轮处理。

**验证（全部离线，未启动游戏）**：

| 项 | 结果 |
|---|---|
| `build_and_run.ps1 -BuildOnly` | `BUILD-OK NOT-DEPLOYED`，`error CS` 0 行 |
| `tests/test_past_scene_visual.ps1` | `PastSceneVisualTests PASS 30` |
| `tests/test_past_scene_wire.ps1` | `PastSceneWireTests PASS 260` |
| `tests/test_past_scene_native_api.ps1` | `PastSceneNativeApiTests PASS 27` |

旧失败未改写；上述四行都在改后的工作树上实跑。
**这不构成原生验收**：客机是否真的拿到 `Marine_Ending_Collection`、那 6 次失败是否消失，
必须由真实双端窗口回答，本轮没有跑。

## 六、边界

- 本节一、二、三是 **UnityPy 直读 bundle + `decompiled/` + 现役 `src/`**；
  第五节的修复只做了编译与三套离线测试，**没有启动游戏、没有跑窗口**。
- 「根因一」「根因二」都是**静态确定**的（分别是 `EndsWith` 永不匹配、`:1083` 恒返回缓存 null），
  不依赖运行时假设。但它们**都不构成「那 6 次失败就是这两条造成的」的证明**。
- 「第 2 步 `FindObjectsOfTypeAll` 为何没命中」**未归因**，见第四节；
  `:1169` 那行日志本身不能区分失手发生在第 2、4 还是第 6 步。
- 资源侧数字（`m_Container` 条数、71 个 `tk2dSprite`、`atlas0` 尺寸、
  `Marine_Ending_Collection` 存在于 `dungeons/finalscenario_soldier`、
  `customFloors.dungeonPrefabPath = FinalScenario_Soldier`）**全部来自本轮 UnityPy 直读**，
  独立静态核验者无此能力、判 UNVERIFIABLE，未独立复核。
- 「`finalscenario_soldier` 会进 `ResourceManager.LoadedBundles`」是由
  `decompiled/DungeonDatabase.cs:8` 的调用点推出，**未实测 `LoadedBundles` 内容**。
- `Default-Particle` 那 1 次失败：本轮已核，这个 Texture2D **存在**于
  `brave_resources_001` / `shared_auto_001` / `shared_auto_002` / `base_resourcefulrat` /
  `finalscenario_soldier`（`m_Name = Default-Particle`，64×64，同 pathId `-1921856615950721517`）。
  它只走第 6 步的 `FindObjectsOfTypeAll<Texture>()` 按名匹配，且 `pastSceneTextures`
  只在成功时写（`:1163/:1168`），所以失败本身不会固化——但这只是一个结构性说明，
  本轮没有据此判定它当时失败的原因。
- 哪条 view 各自失败几次，日志不指名，仍缺证。
- #620 第 3 项**不勾**。

## 七、独立静态核验（2026-11-10）

只读、无 shell 的独立 verifier 对本文 6 条断言判定：

| 断言 | 判定 |
|---|---|
| A `EndsWith("/"+name.ToLower()+".prefab")` 在 `GetAllAssetNames()` 里匹配（`:1085/:1092/:1094`） | **CONFIRMED** |
| B `:1084` 先写 null、`:1083` 命中即返回（含该 null） | **CONFIRMED** |
| C `pastSceneCollections` 是 `static readonly` 且全文件无 Clear/换实例 | **CONFIRMED**（列出的 `:49/:1083/:1084/:1099/:1119` 与本文一致） |
| D 清理段清了 `pastSceneTextures` 但没清 `pastSceneCollections` | **CONFIRMED（实质）**，但本文原写的 `ResetPastScene()` **方法名是错的**，实际叫 `ClearPastScene()`（`:1397`）——已更正 |
| E 兜底链顺序与 `:1148` 行号 | **CONFIRMED**，并指出本文漏了 `:1153-1164` 那一步（成功即返回）——已补 |
| F `dungeonPrefabPath` 非空⇒`LoadNextLevelAsync_CR`；`DungeonDatabase.cs:8` 调 `LoadAssetBundle("dungeons/"+name.ToLower())` | **CONFIRMED** |

它同时否决/收窄了本文初稿的 4 处说法，已全部按实修改：

1. `ResetPastScene()` → `ClearPastScene()`（符号不存在，属硬错误）。
2. §3 原写「其余兜底绕不过去」不成立：`:1083` 的缓存只封 `:1085-1123`，
   **不封** `:1146-1147` 与 `:1167-1168`。
3. 「每 tick 重扫 71 个 sprite」→ 实为扫 **collection 对象**，不是 sprite 组件。
4. 「两者叠加造成 6 次然后停止」是**未证因果**；「那两个结局集一直是好的」与 w40 记录矛盾
   （`src/EtgMultiplayerPastScene.cs:1140-1142`：`Pilot_Ending_Collection` 失败 16 次）。

资源侧数字（容器条数、71 个引用、`atlas0` 尺寸、collection 是否存在、
`customFloors.dungeonPrefabPath`）它判 **UNVERIFIABLE**——它无 UnityPy 能力，未独立复核。

## 八、修复改动的独立核验

第五节那 2 处改动单独送独立静态核验（只读、无 shell），**判定 `confirmed`**：
A–F 六项全部 CONFIRMED，G（每帧重扫）主体成立。它同时要求我更正一条注释——
`:1149-1150` 原写「按容器路径补加载**一次**」，已不描述「失败不缓存、后续每次解析都重试」
的新语义，已改为明说重试与已知代价。

它另指出三件**未证但需记录**的事：

1. `:1085` 的缓存命中**不做 Unity 空对象判定**，而 `:1135` 的 `pastSceneTextures` 命中写了
   `&& value != null`。若某个曾成功缓存的 `tk2dSpriteCollectionData` 之后被销毁，
   该名字会永久取不到——与本次要消除的死锁同类。该不对称**改动前就存在**，
   本轮未证其是否真会发生，也未修（不属本票范围）。
2. `Marine_Ending_Collection` 一旦成功，会进入那张 `static` 且永不清理的表，被跨楼层保留。
   结构上与既有成功项相同，但这是新增的保留值。
3. 「每帧重扫」里唯一**新增**的部分是 `GetAllAssetNames()` 与 host 分支内的
   `LoadAsset<GameObject>` + 第二遍 `FindObjectsOfTypeAll`；
   `:1152` 那处 `FindObjectsOfTypeAll<tk2dSpriteCollectionData>()` **改动前就每帧跑**，
   负缓存只短路它之后的路径。它据此判我原稿里把两处都算作「本改动新增」是 **REFUTED**。

对 `host == null`（既非 Timefall 也非 Marine）的名字，核验给了确定结论：
改动前首次扫一遍后写入负缓存、此后**零扫描**直接返回 null；改动后每次解析都扫一遍再返回 null。
返回值与副作用完全相同，差别是「每进程扫一次」变成「每次解析扫一次」——是常量开销变差，
**不是行为回归**。

修复**未部署、未合并、未进发行**；只在工作分支 `fix/641-main-sync-20261107b`。
