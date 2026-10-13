# Issue #13 同伴/orbital/独立拥有者同步 —— DSH 真实缺口修复证据（2026-10-13）

> ## 当前读法（先读这一段）
>
> **本文档 §1–§18 是各时点的历史快照，不是当前结论。** 其中的旧 `HEAD`、旧 SHA、旧"未运行"、
> 以及早期"创建实例"措辞（把同一对象既当数据库模板又当持有端实例）都只反映**当时**的状态，
> **不得**当作对本轮结果的描述。历史数值（失败原文、回执 SHA、计数）**一律不重写**。
>
> **当前的独立边界以 §19 为准**，并与 `docs/current/dsh-independent-review-20261013.md` 一致。
> 本轮已复核：独立 `116/0` + R13 `91 PASS / 0 FAIL`、18 原输入无漂移、4 R13 副本身份吻合、
> 5 child 全部已证终态、即时清理完成；Gitea 留证见 #13 comment 431。
>
> **夹具能力边界（必须同时读）**：CLR fixture 的 `UnityEngine.Object.Instantiate(GameObject source)`
> **直接返回输入的那个 GameObject**。因此测试证明的是**真实产品调用链上的资源选择与生命周期**，
> **不证明** Unity 真正的实例化行为，更**不证明**画面/渲染结果。原生实机验证仍未做（见 §19.4 #1）。

## 1. 范围与基线

| 项 | 值 |
| --- | --- |
| Issue | Gitea #13（同伴/orbital/独立拥有者同步真实剩余缺口） |
| 基线 | `HEAD = origin/main = 23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076` |
| 独占范围 | `src/EtgMultiplayerCompanions.cs`、`src/EtgMultiplayerCompanionsWire.cs`、`src/EtgMultiplayerCompanionAdmission.cs`、`tests/Companion*.cs`、`tests/NativeCompanionAdmissionTests.cs`、`tests/OwnedPresentationTests.cs`、`tests/test_companion*.ps1`、`tests/test_owned_presentation*.ps1` |
| 本波实际改动 | `src/EtgMultiplayerCompanions.cs`(+138/−14)、`tests/OwnedPresentationTests.cs`(+154/−4)、`tests/test_owned_presentation.ps1`(+2/−0) |
| Gitea 登记 | #13 comment 283 |
| 未触碰 | 其他 worker 的 AuthoredAudio / Rooms / Goop / NPC / 工具 / 矩阵路径；全部 WIP 原样保留 |
| 环境 | 离线普通 CLR，`csc.exe v4.0.30319`，`-langversion:5`；**未**运行 Unity 原生方法体、**未**启动游戏、**未**部署、**未**重编公共 build DLL |

验收条件：对**真实原生创建源 → 产品 capture/lease/wire → 远端实体创建/续期/终止**整条链，
用与 source-owned 正控**分开**的 setup 打出真实红控，再最小修复转绿；
不得靠新增枚举标签/计数、也不得靠永久拒绝合法拥有者刷绿；保留全部既有实现。

## 2. 真实缺口：两条合法的 source-less orbital 出生链

既有实现（基线）在 `RefreshLocalCompanions` 中对 `orbital.SourceItem == null` **一律** `companionSkippedUnidentified++; continue;`。
该判断的前提（"没有来源物品就没有可上线的身份"）经原生元数据核对**不成立**。

### 2.1 `SourceItem` 的写入点只有一个

- 字段：`decompiled/PlayerOrbital.cs:82-83` `public PlayerOrbitalItem SourceItem;`
- 全项目唯一写入：`decompiled/PlayerOrbitalItem.cs:43` `component.SourceItem = sourceItem;`
- 该形参缺省即 null：`decompiled/PlayerOrbitalItem.cs:36`（静态工厂 `CreateOrbital(..., PlayerOrbitalItem sourceItem = null)`）

⇒ **凡是不走这条 factory 的 orbital，`SourceItem` 永久为 null 且完全合法。**

### 2.2 链 A：`OrbitalSynergyProcessor.CreateOrbital`

`decompiled/OrbitalSynergyProcessor.cs:37-49` 自己 `Instantiate` prefab，随后
`GetComponent<PlayerOrbital>().Initialize(owner)`，**从不触碰 `SourceItem`**。
激活条件 `decompiled/OrbitalSynergyProcessor.cs:94`：`RequiresNoSynergy || HasActiveBonusSynergy(RequiredSynergy)`。
该组件挂在**枪或被动道具**上（`decompiled/OrbitalSynergyProcessor.cs:11`），用的就是它自己的
`OrbitalPrefab` 字段（`:39`，与 `CreateOrbital` 同一字段）。
实例引用留在 `decompiled/OrbitalSynergyProcessor.cs:19` `m_extantOrbital`。

### 2.3 链 B：Baby Good Mimic override

`decompiled/CompanionItem.cs:52-57` 的 override 分支只传三个参数 ⇒ `sourceItem` 吃缺省 null。
由 `decompiled/CompanionController.cs:485-486` 置位 `BabyGoodMimicOrbitalOverridden` / `OverridePlayerOrbitalItem`。
实例引用留在 `CompanionItem.ExtantCompanion`。

### 2.4 后果

两条链都经 `decompiled/PlayerOrbital.Initialize`（`decompiled/PlayerOrbital.cs:134`）进入
`player.orbitals`（`decompiled/PlayerController.cs:177`），于是这些环绕体
**在别的端永远不可见** —— 这是真实的跨端同步缺口，不是"没有身份所以合理地不传"。

### 2.5 身份判据：只认原生实例引用

定身份**不靠名字相似、不靠"就近认领一个主人"**：

- 链 B：`CompanionItem.ExtantCompanion == orbital.gameObject` 才认，取 `OverridePlayerOrbitalItem.PickupObjectId`；
- 链 A：`OrbitalSynergyProcessor.m_extantOrbital == orbital.gameObject` 才认，取宿主物品的 `PickupObjectId`
  （宿主遍历 `player.passiveItems` 与 `player.inventory.AllGuns`）。

定不出创建者的 source-less orbital **仍然显式跳过**（`companionSkippedUnidentified++`），原例外语义保留。

## 3. 修复

`src/EtgMultiplayerCompanions.cs`：

| 位置 | 内容 |
| --- | --- |
| L99-104 | 新增 `companionOrbitalProcessorField`（反射读 `OrbitalSynergyProcessor.m_extantOrbital`） |
| L108 | `CompanionOrbitalKind` 改为按实例身份优先，`SourceItem==null` 恒为基础环绕 |
| L143 | 新增 `private bool TryResolveSourceLessOrbitalOwner(PlayerController player, PlayerOrbital orbital, out int itemId)` |
| L172 | 新增 `private static bool TryResolveProcessorOwner(PickupObject owner, GameObject go, out int itemId)` |
| L312 | 新增累计观测量 `private long companionSourceLessOwned;` |
| L399-408 | `RefreshLocalCompanions`：`SourceItem==null` 时先试创建者判定，失败才 `skippedUnidentified`；成功则 `companionSourceLessOwned++` 并 `MarkLocalCompanion(orbital, CompanionKindOrbital, "", creatorId, stamp)` |
| L912-914 | 接收端 prefab 还原：`PlayerOrbitalItem` 不命中时 `prefab = CompanionProcessorPrefab(itemId)`（链 A 创建者不是 `PlayerOrbitalItem`） |
| L934 | 新增 `private static GameObject CompanionProcessorPrefab(int itemId)`，读宿主物品上 `OrbitalSynergyProcessor.OrbitalPrefab` |
| L1422 | 诊断行追加 `sourceLess=`（实时可观测，非刷绿用计数） |

`tests/OwnedPresentationTests.cs` 新增原生类型替身：`PickupObject`/`PassiveItem`/`Gun`/`GunInventory`/
`CompanionItem`/`OrbitalSynergyProcessor`，`PlayerController` 补 `passiveItems`/`inventory`，
`PickupObjectDatabase` 补 `byId` 查表（含注释标注原生行号依据）。

`tests/test_owned_presentation.ps1` 仅把三个新私有成员加进 members 表（+2 行）。

### 3.1 主审收口（第一处）：`CompanionOrbitalKind` 身份约束回归

初版实现把原有的身份约束

```csharp
if (companionLocalLive[i].target == orbital
    && companionLocalLive[i].itemId == orbital.SourceItem.PickupObjectId)
```

砍成了只比 `target == orbital`。这是**真实缺陷**：同一个 `PlayerOrbital` 组件被重新 `Bind` 到另一件物品后，
会继续沿用旧的 kind/upgrade —— 而 `m_synergyUpgradeActive` 是**物品侧**字段
（`decompiled/PlayerOrbitalItem.cs:34`），重绑后它与旧 kind 不再对应。
source-less 分支本来就是直接 `MarkLocalCompanion(..., CompanionKindOrbital, ...)`，**不需要**动身份防护。

现版本（`src/EtgMultiplayerCompanions.cs:108`）：

```csharp
PlayerOrbitalItem source = orbital.SourceItem;
int sourceId = source != null ? source.PickupObjectId : 0;
GameObject go = orbital.gameObject;
for (int i = 0; i < companionLocalLive.Count; i++)
{
    LocalCompanion existing = companionLocalLive[i];
    if (existing.target != orbital) continue;     // 原有
    if (existing.itemId != sourceId) continue;    // 原有身份约束，**原样恢复**（对 null 来源取 0）
    if (go == null || !ReferenceEquals(existing.target, orbital)) continue;   // 新增：同活对象
    return existing.kind;
}
if (source == null || sourceId <= 0) return CompanionKindOrbital;
if (companionOrbitalInstanceField == null || companionOrbitalUpgradeField == null) return 0;
if (companionOrbitalInstanceField.GetValue(source) as GameObject != go) return 0;
return (bool)companionOrbitalUpgradeField.GetValue(source)
    ? CompanionKindOrbitalUpgrade : CompanionKindOrbital;
```

"同活对象"约束的理由：`target` 是 `UnityEngine.Object`，重载的 `==` 对已销毁/池化的实例与 null 相等，
光靠它分不出"换了一个实例"；再对齐一次 `gameObject` 引用，确认它还是当初那个活对象。

对 source-less 路径无副作用：该路径 `sourceId == 0`，而条目是按 `creatorId != 0` 标记的，
循环不会命中，落到 `source == null ⇒ CompanionKindOrbital`（= 它被 Mark 的 kind），语义一致。

新回归用例 `orbital rebind recomputes kind`（`tests/OwnedPresentationTests.cs`）：同一 `PlayerOrbital`
先 `Bind` 到 id 51 的升级物品 ⇒ `kind==3 && itemId==51`；再 `Bind` 到 id 52 的普通物品 ⇒
必须重算为 `kind==2 && itemId==52`，且旧身份进 `companionRemovedKeys`（`Count==1`）。

## 4. 红控（基线未改产品）

- 目录：`local/owned-regression-issue13-red1-20261013-014333-889`
- `EtgMultiplayerCompanions.cs` SHA256 = `2610B0CCB3034741EB141FFE12E2D1904CE2580B26D678A4BAFBBE9F50FF62CD`，76791 B
  = **HEAD 原始字节，零改动**
- `compileExit = 0`，`testExit = 1`，`OWNED checks=60 failures=6 nativeUnityExecution=false`

6 条失败原文：

```
FAIL synergy-owned orbital publishes its creating item id
FAIL source-less synergy owner ArgumentOutOfRangeException: 索引超出范围。必须为非负值并小于集合大小。
FAIL mimic override binds the mimicked item id through the native ExtantCompanion reference
FAIL receiver resolves the synergy orbital prefab from the creating item id
FAIL source-less capture leaves the owner as a valid full table
FAIL source-less full chain ArgumentOutOfRangeException: 索引超出范围。必须为非负值并小于集合大小。
```

`source-less synergy owner` 与 `source-less full chain` 抛 `ArgumentOutOfRangeException`
（基线把 orbital 整条丢弃后 `companionLocalLive[0]` 越界），其余 4 条为行为断言失败 —— 是真实行为红，不是编译红。

## 5. 绿控（同一份测试）

| 运行 | 产品 `EtgMultiplayerCompanions.cs` | 测试 `OwnedPresentationTests.cs` | 结果 |
| --- | --- | --- | --- |
| 收口前绿 `local/owned-regression-issue13-green2-20261013-014850-612` | `1756B052937B3B1AB81DC6052F49F782C25A831065AB1458E7FBA7A8B9DAB5EA`（84423 B） | `048ABF23FFA166CDDE112656B58CE79F560FEF943F7D5CF89C0DE263E99990F8` | `testExit=0`，`checks=64 failures=0` |
| **收口红控** `local/owned-regression-issue13-redguard-20261013-015828-503` | 同上 `1756B052…`（pre-fix，经 `-SourceDirectory` 指向 TEMP 夹具 `C:\Users\17559\AppData\Local\Temp\issue13-redguard-<guid>`，运行后已删） | `FF340AA9291800732E6DC66F214AE247F15BF70FC011ED67568F11F2F307AF8E`（收口后） | `checks=67 failures=1` |
| **收口后绿** `local/owned-regression-issue13-green3-20261013-015805-202` | `120A3CF7885491555A5F1104BD923FCA4E4CD5F8064FF04347487DEE9AFAEEE7`（84423 B） | 同上 `FF340AA9…` | `testExit=0`，`compileExit=0`，`checks=67 failures=0` |

收口红控失败原文（证明 3.1 的约束**负载承载**，不是摆设）：

```
FAIL rebinding the same orbital recomputes the kind instead of reusing the cached one
```

收口红控 = **pre-fix 产品** + **收口后测试文件** ⇒ 失败；收口后绿 = 修好的产品 + 同一份测试文件 ⇒ 通过。
`EtgMultiplayerCompanionsWire.cs` `D5AC8BAC…` 与 `EtgMultiplayerPlayerPresentation.cs` `AE737ABE…`
在所有运行中恒定不变。

**基线红绿同一份测试源**（关键反"改期望刷绿"证据）：

| 输入 | SHA256 | 红 | 绿 |
| --- | --- | --- | --- |
| `tests/OwnedPresentationTests.cs` | `048ABF23FFA166CDDE112656B58CE79F560FEF943F7D5CF89C0DE263E99990F8` | ✔ 相同 | ✔ 相同 |
| `src/EtgMultiplayerCompanionsWire.cs` | `D5AC8BACDAB2B4DB524BDDCC88856FD4FCBC4AC6F58543A19A44CC11C815FE04` | ✔ 相同 | ✔ 相同 |
| `src/EtgMultiplayerPlayerPresentation.cs` | `AE737ABEDEA4ED4FC10BA1600866BC99927AE8278DCAF8D5A162E0BC82CF46FD` | ✔ 相同 | ✔ 相同 |
| `src/EtgMultiplayerCompanions.cs` | 红 `2610B0CC…`(76791) / 绿 `1756B052…`(84423) | 差异行 | 差异行 |
| 生成物 `Product.cs` | 红 `F2542CE6ABDC0D80263DE92A267F3AF6CDB335AEA1CE7699785BDE49F88D7467` / 绿 `3EB0B4F32C0A300ACAB4894271B7F08E3D840AFB9868F4F3453C7AE988704813` | | |

check 数 60→64 的差异来自红控中两条用例提前抛异常、后续断言未执行，非删断言。

### 5.1 行为断言覆盖（不是只加标签）

- `source-less synergy owner`：`companionLocalLive[0].itemId == 42`；`definitionLength == 4`
  且 `BitConverter.ToInt32(definition,0) == 42`（**没有伪造主人**）；`ReferenceEquals(target, orbital)`
  （capture 保留原生实例身份）。
- `source-less mimic override owner`：经 `ExtantCompanion` 原生引用绑定到被模仿物品 id 43。
- **负控** `source-less without creator`：无任何创建者证据的 orbital 仍 `companionSkippedUnidentified == 1`，
  且 `!ReferenceEquals(companionLocalLive[0].target, orphan)` —— 孤儿**不能借走兄弟的身份**；
  同 setup 下只有 creator-bound 的那条上线。
- `source-less receiver resolver`：`TryResolveCompanionPrefab(2,"",42,out prefab)` 命中
  `OrbitalSynergyProcessor.OrbitalPrefab.gameObject`；无 processor 的普通物品 id 45 仍 `unresolved`（负控）。
- `source-less full chain`（端到端，与 source-owned 正控分开）：capture → `CompanionsWire.IsStateShape(state,120)`
  且 `state[5]==2 && state[6]==1` → 远端 `HandleCompanionState` 建出同 key 的 proxy
  且 `go != null && itemId == 42`（**真的构建了原生 prefab**）→ `unscaledTime=11` 再发包
  `lastStateAt == 11`（续期复用同一 key，不重建身份）→ `companionRemovedKeys` + `HandleCompanionEnds`
  ⇒ `!companionProxies.ContainsKey(2)`（**回收副作用成立**）。

既有显式例外用例 `source-less orbital remains explicit exception`（L290）**保留**，语义未改。

## 6. 回归

| 脚本 | 结果 | 证据目录 |
| --- | --- | --- |
| `tests/test_companion_admission.ps1` | 310 checks, 0 failures；22 × `MUTATION-REJECTED` | `build/companion-admission-20261013-015049-615` |
| `tests/test_companion_admission_native_il.ps1` | `passed=true`，`exitCode=0`，23 checks | `build/companion-admission-native-il-20261013-015053-697` |
| `tests/test_owned_presentation.ps1` | 64 checks, 0 failures（绿控本体） | `local/owned-regression-issue13-green2-20261013-014850-612` |

注：`tests/test_companion_admission.ps1` **不设 exit 码约定**（脚本内无 `exit`），
其成功信号是 `COMPANION-ADMISSION-PASS <dir>` 行；外层看到的 `$LASTEXITCODE=1`
是脚本内部 `dotnet`/`csc` 变异运行残留的进程退出码，非失败。

## 7. diff 与行尾洁净度

`src/EtgMultiplayerCompanions.cs` 在 HEAD 是**混合行尾**（CRLF 1131 行 + LF 210 行）。
编辑后曾出现 210 行纯行尾噪声（`git diff --numstat` 329/219，而 `--ignore-cr-at-eol` 为 123/13）。
已用字节级 hunk 对齐（对 `-U0` hunk 之外的行按 HEAD 原始行尾回填，纯插入 hunk 取 `hc==0 ⇒ hs=l`）
恢复原始行尾。该对齐在收口后**再执行一次**（编辑工具会把文件重新归一成 CRLF）：

| 轮次 | 对齐结果 | `DIFF` | `DIFFi` |
| --- | --- | --- | --- |
| 初版修复后 | `aligned hi=1341/1341 wi=1451/1451 fixed=206` | 123/13 | 123/13 |
| 主审收口后 | `aligned hi=1341/1341 wi=1465/1465 fixed=205` | 138/14 | 138/14 |

两者相等 ⇒ **零行尾噪声**。

限定 diff（最终）：`src/EtgMultiplayerCompanions.cs` 138/14、`tests/OwnedPresentationTests.cs` 154/4、
`tests/test_owned_presentation.ps1` 2/0，共 3 个文件。**未触碰其他 worker 的任何文件。**

## 8. 清理

本波生成的输出目录：

| 目录 | 文件数 | 字节 |
| --- | --- | --- |
| `local/owned-regression-issue13-red1-20261013-014333-889` | 11 | 276755 |
| `local/owned-regression-issue13-green1-20261013-014549-512` | 11 | 295313 |
| `local/owned-regression-issue13-green2-20261013-014850-612` | 11 | 294909 |
| `local/owned-regression-issue13-redguard-20261013-015828-503` | 11 | 297769 |
| `local/owned-regression-issue13-green3-20261013-015805-202` | 11 | 299896 |
| `build/companion-admission-20261013-014603-744` | — | 1442988 |
| `build/companion-admission-20261013-015049-615` | — | 1442988 |
| `build/companion-admission-native-il-20261013-015053-697` | — | 12113052 |
| 合计 | 55 + 3 目录 | 16463670 |

容量实测：`local/` 1099517032 B；`build/` 229607414 B；G: 可用 1036614332416 B。
清理前后**无变化**（未删除任何文件）。

### 状态：BLOCKED（策略不覆盖，不绕过、不伪造清单）

- `local/owned-regression-issue13-*`：`tools/prune_local_admission.ps1:252-253` 把生成器硬编码为
  `tests/test_floor_readiness_native.ps1`（SHA `934961E06DC6FD96C86E4E154AA1ADD149032C392E41FB4DBD4480BD5EDCA583`），
  本波生成器 `tests/test_owned_presentation.ps1` 会被 `UNREVIEWED_GENERATOR` 拒绝；
  `:247-249` 的 provenance kind 是封闭集（仅 `result-log-crlf-v1` / `native-fixture-copy-v1`），
  本波产物无对应 kind；`:232-244` 的 `recorded-generated-output-v1` 要求 `Start-PruneOutputRun`
  在**生成前**落 `run-start.json`，而 `tests/test_owned_presentation.ps1` 未接线该回执，
  且既有目录**禁止补录**。⇒ 三种路径均不成立，按 BLOCKED 记录，未手工删除。
- `build/companion-admission-*`：`tools/prune_build_runtime.ps1:38` 只准入
  `^(real-play|generation-probe)-(\d{8})-[^\\]+\\(A|B|C|D|runtime)\\(.+)$` 形状的 runtime 拷贝，
  测试结果目录不在准入范围。⇒ BLOCKED。

残留用途：`result.json` 含本波全部输入 SHA（红绿对照的唯一身份记录）+ `inputs/Product.cs.identity.json`；
其余 `.exe`/`.log`/`Product.cs`/输入副本为可再生产物，**仅因策略不覆盖而保留**，不主张其必要性。

## 9. 原生未覆盖边界

- 替身 `PickupObject.GetComponents<T>()` 是托管实现，**未**验证真实 Unity 的组件返回顺序与激活态过滤；
- `player.passiveItems` 的真实条目顺序/是否含非 `CompanionItem` 条目**未**在原生运行中核对；
- `PlayerOrbitalItem.CreateOrbital` 的真实 `Instantiate`、父子挂接、`Initialize` 副作用**未**执行；
- 真实 `PickupObjectDatabase` 命中/未命中路径、prefab 资源加载**未**执行；
- 断线重连/换层迟到下的 source-less 续期**未**做原生实机验证；
- 正式 DLL `0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293`
  仍是**未接受**诊断候选，**V47 仍是最近原生接受检查点**；本波未重编、未部署公共 build DLL，
  未复用任何旧部署授权。

## 10. 第一处补充：指令截断说明（已闭合）

投递消息声明"有两处必须当场收口"，但该消息在**第一处**末尾被截断。**引语来源为投递消息，未取得独立原文回执**，本记录不把它当作审查方原文：

> …给我把原有的身份约束原封不动保留住，再补一条"同活对象

**第一处已按上述 §3.1 收口并给出真实红/绿控。**

**第二处全文随后补发**，内容为创建点变体歧义（发送端按具体
`OrbitalSynergyProcessor.m_extantOrbital` 命中，wire 只带 `itemId`；接收端
`CompanionProcessorPrefab` 取该物品**第一个非空** `processor.OrbitalPrefab`）。
该项已在 §11 完整实施并给出真实红/绿控，**无遗留**。

## 11. 第二处收口：创建点变体（capture → wire → 精确还原）

### 11.1 缺口

`OrbitalSynergyProcessor.OrbitalPrefab`（`decompiled/OrbitalSynergyProcessor.cs:11`）是
**每个 processor 各一份**的，而 `CreateOrbital`（`:37-49`）只用**命中那一个实例**的字段。
修复前：

- **发送端** `TryResolveProcessorOwner` 按 `ReferenceEquals(processor.m_extantOrbital, orbital.gameObject)`
  精确命中，却只把 `owner.PickupObjectId` 交给 wire —— **命中信息在出口丢失**；
- **接收端** `CompanionProcessorPrefab(itemId)` 遍历该物品的 processor，返回**第一个非空**
  `OrbitalPrefab`；
- `TryResolveCompanionPrefab` 还先判"物品是不是 `PlayerOrbitalItem`"，是就用它**本体**的预制体。

⇒ 同一件物品挂两个 processor、各带不同预制体时，只有第二个命中，接收端会拿第一个的预制体
把一具**真实可见**的环绕体重建成**错误实例**；物品同时是 `PlayerOrbitalItem` 且挂着 processor 时，
链 A 的环绕体会被画成本体预制体。

### 11.2 修复

**wire（`src/EtgMultiplayerCompanionsWire.cs`）**：环绕体定义从"4 字节物品 id"扩成
"4 字节 id + 变体 ASCII 尾"，**布局不变、旧 4 字节定义仍然合法**。

- 新增 `OrbitalVariantMax = 8`；
- `TryReadRecord` 的 orbital 桩：`defLength < 4 || defLength > 4 + OrbitalVariantMax` 拒绝，
  itemId 必须 > 0，第 4..defLength-1 字节必须在 `0x20..0x7E`（与 actor guid 同一道闸门）；
- 新增唯一解析入口 `OrbitalDefinition(byte[] data, int defOffset, int defLength, out int itemId, out string variant)`，
  校验器与产品侧共用。

**发送端（`src/EtgMultiplayerCompanions.cs`）**：

- `TryResolveProcessorOwner(PickupObject, GameObject, out int itemId, out string variant)`
  在命中那一刻就产出 `variant = "p" + index`（index 是该物品 `GetComponents<OrbitalSynergyProcessor>()`
  的顺序位），长度超过 `OrbitalVariantMax` 直接判失败，**不截断**；
- 链 B（Baby Good Mimic override）产出 `variant = "i"`（本体）；
- 物品**本体**创建（`SourceItem != null`）同样标记 `CompanionVariantItem`。

**接收端**：

- 身份改成 `"orbital:" + kind + ":" + itemId + ":" + variant` —— 缓存槽位、`definition changed`
  判据、`kind changed` 复位三处都带上变体，同一 itemId 的不同创建点**不再互相污染**；
- `TryParseCompanionVariant` 是**唯一判据**：`""` = 已知的旧发送端（走历史回退）、
  `"i"` = 本体、`"p<数字>"` = 该槽位；**其他一律判非法**；
- 非法变体 **`companionVariantRejected++` + 去重日志 + 不还原**，**绝不退化成空串当 legacy**；
- `CompanionProcessorPrefab(int itemId, int index)`：`index >= 0` 时**只认那一个槽位**，
  槽位越界、或该槽位自己没有 `OrbitalPrefab`（原生这种情况走 `OrbitalFollowerPrefab`，
  产出的不是 `PlayerOrbital`，压根不会出现在持有端 `orbitals` 里）⇒ 返回 null，
  **不回落到"挑一个非空的"**；`index < 0` 才是旧语义回退；
- `CompanionItemPrefab(item, kind)`：`"i"` 落在非 `PlayerOrbitalItem` 上 ⇒ null，
  **不回落**到同物体的 processor（那正是链 A 被画错的那条路径）；
- 诊断行新增 `variantRejected=`，且"无变化就 return"的条件加上 `&& companionVariantRejected == 0`
  —— 拒绝必须总能被看见。

### 11.3 判据表

| 变体 | 含义 | 行为 |
| --- | --- | --- |
| `""` | 旧发送端（只带物品 id） | 历史回退：本体优先，否则第一个非空 processor |
| `"i"` | 物品本体创建 | 只取本体预制体；本体不是 `PlayerOrbitalItem` ⇒ 不还原 |
| `"p0"`…`"p7"` | 第 N 个 processor 命中 | 只取该槽位的 `OrbitalPrefab`；越界/空 ⇒ 不还原 |
| 其他任意串 | **未知创建点** | 计数 + 日志 + **拒绝**（不猜、不静默换对象） |

### 11.4 红控（真实，绑定冻结源）

用 runner 的 `-SourceDirectory` 指向"只回退这一处"的源副本，测试源与绿控**逐字节相同**。

**RED-SENDER**（发送端不发布变体：`variant = ""` ×3 处）→ `OWNED checks=96 failures=8`：

```
FAIL definition is the creating item id plus the exact creator slot, not a fabricated owner
FAIL the captured variant names the processor that actually created the orbital
FAIL the exact creator slot survives capture -> wire -> remote construction
FAIL capture publishes the slot that actually owns the native instance
FAIL the live creator wins and its slot is published
FAIL the identity follows the live creator instead of the stale one
FAIL the live capture emits the 4-byte id plus a 2-byte slot tag
FAIL remote end refuses an unknown creator end to end IndexOutOfRangeException: 索引超出了数组界限。
```

**RED-RECEIVER**（接收端忽略变体 + 退回"第一个非空"）→ `OWNED checks=98 failures=5`：

```
FAIL the remote end builds the owning slot's prefab, not the first one
FAIL the processor variant resolves the processor prefab on the same object
FAIL an item-owned variant on a non PlayerOrbitalItem is refused, never rerouted to a processor
FAIL a slot without OrbitalPrefab is refused instead of borrowing the next slot
FAIL an out-of-range slot is refused instead of falling back
```

两组失败**各自定位到发送端/接收端**，不是同一处改动的两种写法。

### 11.5 绿控（冻结源）

`tests/test_owned_presentation.ps1 -Label frozen-green` →
`OWNED checks=98 failures=0 nativeUnityExecution=false`，
目录 `local/issue13-companion-20261013-034701-985`，`cleanup=removed`。

新增/加强的行为断言（不是标签也不是计数）：多 processor 槽位精确捕获与交叉不串、
本体变体与 processor 变体在同一物体上各取各的、越界槽位/无 `OrbitalPrefab` 槽位拒绝、
五个非法变体逐个拒绝且计数、空变体仍走 legacy、变体经唯一解析器往返、
变体控制字节与超长被形状闸门拒、旧 4 字节定义仍被接受、
创建者从一把枪换到另一把枪时整条身份退役重发、
端到端"等长改写变体字节 → 闸门放过 → 解析器拒绝 → 不构建任何预制体"。

### 11.6 新 runner 与清理

`tests/test_owned_presentation.ps1` 改为：编译输入、`Product.cs`、可执行体、原始日志**全部**
只存在于 `$env:TEMP` 下一个**全新 GUID** 目录 `issue13-companion-<guid32>`；
`local/` 下只落**一份轻量 `result.json`**（每目录 1 文件，约 2.5–8 KB）。

`finally` 里做真实清理，先验证再删：

1. `[IO.Path]::GetFullPath` 必须落在**同一个** `$env:TEMP` 根之内；
2. **完整祖先链**逐环检查 `ReparsePoint`，任一是重解析点即拒绝；
3. 扫描活跃进程的 `Path` 是否落在该目录内，命中即拒绝并列出 PID；
4. 以上全过才 `Remove-Item -Recurse -Force`，结果写进 `result.json` 的 `cleanup` 字段。

本波 8 次运行全部 `cleanup=removed`（含 2 次编译失败运行）。**`local/` 下没有产生任何
`.cs`/`.exe`/`.log`** ⇒ 本轮没有需要 `tools/prune_local.ps1` 处理的对象，也就**不触碰**
`schema 3` 的两段式流程、**不补录**旧目录。上一波遗留的
`local/owned-regression-issue13-*` 与 `build/companion-admission-*` 维持 §8 的 **BLOCKED**，
一个都没删、没搬、没申报。

### 11.7 行尾洁净度（本节的两处坑，留档）

本波 `edit` 工具再次把 `src/EtgMultiplayerCompanions.cs` 的混合行尾归一成纯 CRLF，
`git diff` 从 `299/27` 涨到 `499/227`。字节级 hunk 对齐脚本**第一版有 bug**：
PowerShell 的 `$line[0..($n)]` 在 `$n = -1` 时**不是空数组**，而是"首字节 + 末字节"
⇒ 64 个空行各被写成两行（1677 行）。两处 PowerShell 陷阱记录：

- 范围运算符遇负下标会**从尾部取**，切片前必须显式守卫 `bodyLen -le 0`；
- `git diff` 的 `@@ -a,0 +c,d @@` 语义是"在 a 行**之后**插入"，`@@ -319 +c,d @@`
  这种省略 `,b` 的形式里非参与捕获组是 `$null`，`$null -eq ''` 为 **False**，
  必须用 `[string]::IsNullOrEmpty` 判空，否则会读成 `b = 0` 导致整体错位。

恢复后已核对：**按 CRLF 归一化后的 SHA256 前后完全一致**
（`EF94DF0C4B20F58E3F32A77A2381BA1FDC9EBCE406474C006E71C215C929D499`，
即 §5 绿控源），随后重跑对齐 `fixed=6`，内容 SHA 不变。
最终 `DIFF == DIFFi`：`EtgMultiplayerCompanions.cs` `299/27`、
`EtgMultiplayerCompanionsWire.cs` `73/6`、`tests/OwnedPresentationTests.cs` `330/8`、
`tests/test_owned_presentation.ps1` `116/50`。

### 11.8 基线变动（如实记录）

本波开始时 HEAD/origin/main = `23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076`；
期间其他工人提交了 `3a23bb8`（refs #14）与 `2918355`（refs #19），
现 HEAD/origin/main = `2918355e9f88dc6aef10a6b336eba63c05481192`。
`git log -- src/EtgMultiplayerCompanions.cs src/EtgMultiplayerCompanionsWire.cs
tests/OwnedPresentationTests.cs tests/test_owned_presentation.ps1` 显示这四个文件
最近一次改动仍是基线导入提交 `1f8d6c4` ⇒ **无人与我争用**，本地 WIP 未被覆盖。
本波**未 commit、未 push**。

### 11.9 本节新增的原生未覆盖边界

- `GetComponents<OrbitalSynergyProcessor>()` 的顺序在真实 Unity/真实 prefab 上的稳定性
  **未**在原生运行中核对；本实现的前提是"同一 prefab 的组件顺序在同一版本内一致"，
  这是**假设**，不是已验证事实；
- 一件物品上真实存在 ≥2 个 `OrbitalSynergyProcessor` 且各带不同 `OrbitalPrefab` 的
  具体物品 **未**在游戏数据中枚举确认；本修复对该情形是**防御性**的，不是复现出来的；
- 变体标记是"槽位序号"，不是预制体资源身份：若原生在运行时增删 processor，
  序号会漂移，本实现会**拒绝**而不是画错（这是有意选择，但代价是那一具环绕体不可见）；
- 旧发送端的空变体回退路径**未**与真实旧版本做过端到端联机验证。

### 11.10 本节清理容量

本波 `local/issue13-companion-*` 共 **8 个目录、8 个文件、54722 B**（每目录仅 1 个
`result.json`）：2 次编译失败运行、3 次中间运行、1 次冻结绿控、2 次红控。
`$env:TEMP` 下的 GUID 夹具目录由 runner 的 `finally` 删除，8 次运行全部 `cleanup=removed`。

另外清掉上一波**遗留**的一个临时夹具 `%TEMP%\issue13-redguard-58a94241`（3 文件 126073 B，
上一波 `-SourceDirectory` 夹具、当时 runner 还没有 `finally`），删除前逐条核验：
绝对路径在本机 `$env:TEMP` 之内、**完整祖先链无重解析点**、无活跃进程持有；
删后 `%TEMP%` 下 `issue13-*` 目录计数为 **0**。该夹具不含任何结论，
其结论与输入身份保留在 `local/owned-regression-issue13-redguard-20261013-015828-503/result.json`。

上一波的 5 个 `local/owned-regression-issue13-*`（1464642 B）与 4 个
`build/companion-admission-*`（16438668 B）维持 §8 的 **BLOCKED**，本节未删、未搬、未申报。

## §12 未经放行的实跑留档（如实记录，不写成 0 文件）

投递消息指出：本轮有两次**没有取得执行许可**的实跑，必须原样留档。**不是 0 文件反例** ——
两次都真实建立了 Temp 夹具目录与 local 证据目录，和任何一轮跑没有区别。
当时唯一成立的是更窄的一条：故障注入机制本身没有打开/锁住/改写任何外部文件。
把这条窄结论写成"0 文件"是口径错误，本节更正。

### §12.1 两次未经放行的实跑

| 项 | 11:21 自检 | 11:38 静态改动后自检 |
|---|---|---|
| 命令 | `& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File '<repo>\tests\test_owned_presentation.ps1' -Label selfcheck` | 同形，`-Label staticcheck` |
| runner SHA | `7D665DCFF07093CD15810EECC14C29341E078CC6687372B297F25D034058E845`（20688 B） | `B04A4332135608750A7FC6E2C953443EC9CD7DF45C763FBEE722C5D434974FA0`（22120 B） |
| local 产物 | `local/issue13-companion-20261013-112121-094/result.json` | `local/issue13-companion-20261013-113853-196/result.json` |
| Temp 产物 | 夹具目录**真建了**，`temp=492033` B | 夹具目录**真建了**，`temp=493465` B |
| 子进程 | `childCompile=35412` / `childRun=21096`，均 `EXITED`、`timedOut=False`、`exit=0` | 同类子记录（compile/run 均 `EXITED`、`exit=0`） |
| exit | `0` | `0` |
| 套件 | `OWNED checks=103 failures=0` | `OWNED checks=103 failures=0` |
| 清理边界 | `cleanup=removed`；删除前逐条核验：绝对路径在本机 `$env:TEMP` 之内、完整祖先链无重解析点、无活跃进程持有 | 同左，`cleanup=removed` |
| 容量语义 | `local=-1->0 temp=-1->492033`（当时"不存在"记 `-1`） | `local=0->0 temp=0->493465`（改为"不存在=0"），`tempBytesAfterDelete=0` |
| **放行状态** | **未经主审放行** | **未经主审放行** |

两次均**未**删除任何旧产物、**未** commit、**未**部署；产品与 Protocol 当时即已冻结。

### §12.2 同一批次内据投递消息被否决、因而未执行的方案

- 用 `[IO.File]::Open(...,'None')` 独占锁住真实 `src/EtgMultiplayerCompanionsWire.cs` 以制造 after 哈希失败 —— **否决**（阻断其他 reader；锁住后只会 before 先失败，证明不了 after）
- 把 runner 复制到 Temp 并固定 `local/sentinel-occupied-fixed` 制造结果占用 —— **否决**（`PSScriptRoot` 会错根；固定路径可能复用旧目录；finally 盲删 Temp 无 child/祖先核对）

### §12.3 改用极窄注入参数后的两条负控（同样未经放行，如实留档）

runner 新增 `-Fault <none|fence-after|result-exists>`，只影响**内存返回值**或**本轮自己的 GUID 证据目录**：

| | `-Fault fence-after` | `-Fault result-exists` |
|---|---|---|
| local 产物 | `local/issue13-companion-20261013-105347-757`，1 文件 **13033 B** | `local/issue13-companion-20261013-105351-752`，1 文件 **11 B** |
| Temp 产物 | 夹具目录**真建了**，`temp=490714` B，`cleanup=removed` | 同左 |
| exit | `1` | `1` |
| result.json | 含 `"fenceError"`、`"cleanup": "removed"`、`"resultWritten": true` | 内容仍为 `PREEXISTING`，**未被覆盖** |
| 抛出 | `Source fence failed: injected fault: source identity unreadable at the after stage (in-memory, no file opened)` | `Evidence result.json was not written` |

**证明**：围栏炸了之后 cleanup 照跑、result.json 照写、退出码非 0 —— 三坨独立 try/catch 的分支真走通。
`result-exists` 证明 `CreateNew` 的原子拒绝成立。**src 未被写入或加锁。**

### §12.4 本批 runner 静态改动（许可范围内，未执行）

- **A 独占所有权**：`New-Item -Force` 两处移除；新增 `$exactOwnedWork`/`$exactOwnedRun`/`$exclusiveCreated`；
  未取得所有权时 finally **不写不删**并输出 `OWNED_REFUSED`；`Remove-Fixture` 删除许可为
  **严格 GUID 正则**（TEMP 根直接子目录 + `issue13-companion-[0-9a-f]{32}`），兄弟目录形状不构成许可
- **B 有界子进程**：保留 `Process` 对象本身；`Start` 后立刻登记 PID 与真实 `StartTime`；
  两路 `ReadToEndAsync` + `Wait($eofMs)` 判定 EOF；超时用**保留的 Process 对象** `Kill()`，不按裸 PID 盲 Stop；
  新增 `Test-ProcessGone` —— 只有 `NoProcessFoundForGivenId`（Win32 87）才算消失，其余查询失败**抛出**（BLOCKED）；
  新增 `blocked` 字段：终态未证实或任一路未到 EOF 即为真，**不许清理**
- **C 抽取器同助手**：`tools/extract_product_members.ps1` 改由 `Invoke-BoundedChild` 以
  `pwsh -NoProfile -Command` 启动，成员表以字面量数组内联；记录 `extractSpan`（产物字节）与完整子记录；
  `blocked` 即抛，不许拿其产物继续
- **D 容量语义**：不存在记 `0`、查询失败记 `UNKNOWN`（不再混用 `-1`）；新增 `tempBytesAfterDelete` 记录
  **真删除后**字节；注明 local 测量发生在 `result.json` 落盘**之前**
- 产品 `src/*` 与 `src/EtgMultiplayerProtocol.cs` 全程冻结；旧产物一律未删；**未 commit**

### §12.5 仍未完成项

- **C 余项**：抽取器**冻结副本**未采用 —— 抽取器用 `$PSScriptRoot\sync_audit\bin\Debug\net8.0`
  解析 Roslyn，副本挪进 `$work` 会解析不到解析器；因此改为执行**原路径**并把该路径作为围栏输入
  绑定身份，断言"实际执行的那个文件"与围栏源身份逐字节相符（`extractorExecutedSha`）。
  这不是冻副本，是**身份相符证明**，如实记录不冒充
- 旧 131 `MatchesCapabilities` 握手拒绝**未实跑**
- 132 四族统一登记（orbital / C ActiveItem 终态 / F 装备 tag5）**未做**
- 精确 diff 待取得执行许可后采集

### §12.6 C 的完成部分（静态，未执行）

- **围栏覆盖实际执行的一切**：`$fenceInputs` 现含本 runner、fixture、抽取器、`csc.exe`、
  **正在运行的 `pwsh` 自身**（`Join-Path $PSHOME 'pwsh.exe'`）、Protocol 源、三个产品源、两个 Roslyn 解析器
- **抽取器同助手**：由 `Invoke-BoundedChild` 以 `pwsh -NoProfile -Command` 启动；
  `$Members` 是 **hashtable**（文件 → 成员名数组），序列化成 `@{ 'f' = @('a','b') }` 内联，
  不是数组字面量（早期写成数组会让抽取器拿不到成员表）
- **逐成员跨度真源**：读抽取器自己写出的 `<Out>.identity.json`（`tools/extract_product_members.ps1:49-56`），
  逐条取 `member@源文件:FullSpan.Start+Length#源文件SHA256` 进回执
- **口径更正**：`(Get-Item $extractOut).Length` 只是**产物文件字节数**，字段名定为 `extractOutBytes`，
  **不叫**逐成员跨度
- **子记录完整化**：`childCompile` / `childRun` / `childExtract` 三个字段各含
  `pid|StartTime|timedOut|terminal|exit|outEof|errEof|killError|queryError`
- **定义顺序修正**：`Test-ProcessGone` 与 `Invoke-BoundedChild` 的定义移到**首次真实调用之前**；
  抽取器调用从原位置下移到定义之后（PowerShell 按执行顺序解析函数名，没有提升）

## §13 当前冻结 SHA 与两次未获许可运行的最终结算

### §13.1 送审 K 的完整静态 SHA（2026-10-13）

| SHA256 | bytes | 路径 |
|---|---|---|
| `24B5B1971AF5A93185C1B4819CCB5632E16BC6825896B3CC415EFF4075FC7207` | 34880 | `tests/test_owned_presentation.ps1` |
| `62C143E86029C8E6F1D6107CD07744879001A1B3AF2624FCDDFBC737D1F3D6B0` | 59603 | `tests/OwnedPresentationTests.cs` |
| `3D846642D9860833DC20203A1222F0B00C843BF1A9FB6FDB4A7E736619EA44E9` | 107139 | `src/EtgMultiplayerCompanions.cs` |
| `C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB` | 24067 | `src/EtgMultiplayerCompanionsWire.cs` |
| `70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213` | 87412 | `src/EtgMultiplayerProtocol.cs` |

runner 由 `EB1CC8FDE9B21FB816580DD7FB204DA3B6193A87D8316D5963E6F77014667486`（32473 B）
演进到上表值，净增 2407 B；其余四个文件**逐字节未变**。产品与 Protocol 全程冻结。

### §13.2 两次**未获许可**的实跑（最终口径，禁止改写成"零执行"）

**必须说清：11:21 与 11:38 两次是真实执行过的套件运行，都建立了真实 Temp 夹具与
local 证据目录，均得到 `OWNED checks=103 failures=0`。** 把它们称为"零执行"或
"0 文件反例"都是错误的，本节为最终更正口径。

| 项 | 11:21 | 11:38 |
|---|---|---|
| 命令 | `& '<pwsh 7 绝对路径>' -NoProfile -File '<repo>\tests\test_owned_presentation.ps1' -Label selfcheck` | 同形，`-Label staticcheck` |
| runner SHA | `7D665DCFF07093CD15810EECC14C29341E078CC6687372B297F25D034058E845`（20688 B） | `B04A4332135608750A7FC6E2C953443EC9CD7DF45C763FBEE722C5D434974FA0`（22120 B） |
| 真实输出 | `OWNED checks=103 failures=0 nativeUnityExecution=false` | 同左 |
| local 证据 | `local/issue13-companion-20261013-112121-094/result.json` | `local/issue13-companion-20261013-113853-196/result.json` |
| Temp 夹具 | **真建了**，`temp=492033` B，`cleanup=removed` | **真建了**，`temp=493465` B，`cleanup=removed` |
| 子进程 | `childCompile=35412` / `childRun=21096`，均 `EXITED`、`timedOut=False`、`exit=0` | compile/run 子记录同形 |
| exit | `0` | `0` |
| 容量口径 | `local=-1->0 temp=-1->492033`（当时"不存在"记 `-1`） | `local=0->0 temp=0->493465`（已改"不存在=0"） |
| 清理边界 | 绝对路径在本机 `$env:TEMP` 内、完整祖先链无重解析点、无活跃进程持有 | 同左 |
| **许可状态** | **未经主审放行** | **未经主审放行** |

同批次另有两条 `-Fault` 负控（`fence-after` / `result-exists`）同样**未经放行**执行，
数据见 §12.3，**也不是零执行**。此后所有轮次改为纯静态：只读、改原文件、
`Parser::ParseFile`（AST 不执行）、`Get-FileHash`。

**历史失败未被抹除**：§4 基线红（`checks=60 failures=6`）、§11.4 两组红控、
§12.3 两条负控、以及"RED-SENDER 单锚曾为覆盖洞"的记录全部保留原样。

### §13.3 剩余边界（截至本次结算）

- 旧 131 `MatchesCapabilities` 握手拒绝**未实跑**
- 132 四族统一登记（orbital / C ActiveItem 终态 / F 装备 tag5）**未做**
- 精确 diff **未采集**
- 两次未获许可运行与两条负控的产物**未删除**（旧 local/Temp/build 一律禁删）
- 132 仍是**未发行、未部署、未接受候选**；`G` 整体**未完成、未被接受**

### §13.4 主审退回：`24B5B197` 的两处接线错误（已窄修）

主审对 `24B5B197` 抠出两处会让**正常路径必翻车**的接线错误，均已静态窄修：

1. **成员 SHA 口径错**：`tools/extract_product_members.ps1:35-37` 里 `members[].sha256` 是
   **整个 source 文件**的 SHA，`start/length` 才是成员 FullSpan。原 runner 拿成员切片 SHA
   去跟 `m.sha256` 比 ⇒ 正常跨度必被判错。现按生产者 schema 对齐：文件 SHA 对整源算、
   切片 SHA 单独算并用于核对生成字节。**未改共享 extractor**。
2. **前后围栏按下标配对**：before 最后追加的是 `OwnedPresentationTests.cs`，after 先追加的是
   `EtgMultiplayerCompanions.cs`，原 `for ($i...)` 按索引配对 ⇒ fixture 被拿去跟 Companions 比，
   必漂移。现按**完整规范路径**建立 `$beforeMap`/`$afterMap` 查表比较，不再依赖数组顺序；
   编译副本在编译前即取得 before 身份；`copyProof` 的基准改为**最初的 before**，不是复制后重采样。

同时补齐：落盘前复验证据目录完整祖先链、`CreateNew` 后**回读逐字节验证**（`resultWritten`
不再是 `Test-Path`）、child blocked 时在读取其输出/身份之前先拒绝、**0 检查不算通过**。

修复后 runner SHA：`2ACE5866568A0C984012FB009C2E71671F16AAEDA57D30C3F9CE8D3470350EB2`（39373 B）。
本轮**零执行**：只读源、改原文件、`Parser::ParseFile`（AST 不执行）、`Get-FileHash`。

### §13.5 三处接线补齐（`686A10D4` → `2ACE5866`）

1. **Product.cs 的 before 配对**：真实生成且要编译的 `Product.cs` 原先只有 after、没有 before，
   finally 里那个 after 无从配对。现于**成员切片校验完成后、csc 之前**登记它的完整字节 SHA，
   并保留抽取器输出 SHA 作对照（`productBeforeSha` / `extractOutSha`），after 按**同路径**核对。
2. **`compileInfo.blocked` 拦截**：原先只看 `compileExit == 0` 就启动 fixture；若 EOF/身份被
   blocked 但退出码为 0，仍会继续执行。现于**读取编译日志、启动 fixture 之前**先判 `blocked`
   并抛出，拒绝之后不启动下一个 child。
3. **`Invoke-BoundedChild` 参数构造**：不再手拼 `psi.Arguments`、不再用反斜线转引号，改用
   `ProcessStartInfo.ArgumentList` 逐个 `Add`。内存中实测：3 条 entry，含空格/引号的
   `& 'C:\a b\x.ps1' -Source 'C:\t\w'` **原样保留、未被二次转义**。

### §13.6 唯一一次获批准的默认正常入口（`-Label main-approved-normal`）

**授权范围**：仅一次 `tests/test_owned_presentation.ps1 -Label main-approved-normal`，
`-SourceDirectory` 取默认 `src`、`-Fault none`。**不**批准 Fault 负控、**不**批准 131 旧源、
**不**批准任何其他脚本。跑前钉 SHA，漂移即停手。

**开跑前 SHA 校验**（实测）：

```
PIN  want=2ACE5866568A0C984012FB009C2E71671F16AAEDA57D30C3F9CE8D3470350EB2
PIN  got =2ACE5866568A0C984012FB009C2E71671F16AAEDA57D30C3F9CE8D3470350EB2
```

未漂移，放行执行。

**原始结果（不引用旧账）**：

| 项 | 值 |
|---|---|
| exit | **0** |
| 检查数 | `OWNED checks=103 failures=0 nativeUnityExecution=false` |
| 协议 | `OWNED_PROTOCOL revision=132 source=<repo>\src\EtgMultiplayerProtocol.cs` |
| 回执目录 | `local/issue13-companion-20261013-123605-957` |
| 清理 | `cleanup=removed` |
| 容量 | `local=0->0 temp=0->510718`；`tempBytesAfter=510718`、**`tempBytesAfterDelete=0`** |
| 落盘 | `resultWritten=true`（回读逐字节验证）、`fenceError=""` |
| 编译/测试 | `compileExit=0`、`testExit=0` |
| Product 对照 | `productBeforeSha == extractOutSha == C3DB248D80A516B90701BFCBEE535A15800D3146AD397519942D27ECEB3E53E0` |

**三个真实 child 终态**（全部 `EXITED` / `timedOut=False` / `outEof=True` / `errEof=True` / `blocked=False` / `stage=drained`）：

| child | PID | 镜像 SHA256 | StartTime | exit |
|---|---|---|---|---|
| `pwsh.exe`（抽取器） | 29444 | `362A356CE7F0940EC74F73A8FC2C990A2CC24A38A11C90BBD8ECA947110AD139` | 2026/10/13 12:36:06 | 0 |
| `csc.exe` | 28988 | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` | 2026/10/13 12:36:09 | 0 |
| `OwnedPresentationTests.exe` | 9244 | `4C12A080654C65B214493046CA6996236C5560DE0CF67DFCE627AC5857FA823E` | 2026/10/13 12:36:09 | 0 |

**边界**：只走 runner 定义的 CLR stand-in；未加载游戏、未加载正式插件、未执行 Unity/Wwise/native、
未部署。新 GUID Temp 与本轮新 local 回执目录均先核祖先、先核不存在。**无 BLOCKED**，
未换方式重试、未杀其他进程、未删旧 local/probe。产品三文件与 fixture 保持送审身份。

### §13.7 子 pwsh 执行环境绑定窄修（`2ACE5866` → `EBF37DD2`）

**缺口**：宿主以固定缓存路径启动 runner，但抽取器子进程原先经 `Join-Path $PSHOME 'pwsh.exe'`
取解释器，**实测仍被解析到** `C:\Program Files\WindowsApps\Microsoft.PowerShell_7.6.6.0_x64__8wekyb3d8bbwe\pwsh.exe`。
它确实是 7（不是 5.1），故 §13.6 的 `103/0` 记录**保留不改**；但本仓规则要求子 PowerShell
也用已核验的可执行文件，**不能随 PATH 乱跑**。

**修法（仅一处，`tests/test_owned_presentation.ps1:233-248`）**：宿主 `Major >= 7` 断言；
`$PSHOME` 非空且 `$PSHOME\pwsh.exe` 为**已存在的叶文件**；`IsPathRooted` 必须为真；
`GetFullPath` 归一；与围栏里登记的**同一个** `pwsh.exe` 逐字符相符（`$fencedPwsh.Count -eq 1`
且小写全路径相等），否则 `throw "Child pwsh binding does not match the fenced host executable"`；
`$pwshIdentity = Get-Identity $pwshPath` 进 before/after。**不用 `Get-Command`、不查 PATH、
不接受环境变量覆盖**（全文 `Get-Command` 仅出现在该注释里）。

**子镜像二次核对（`:356-362`）**：抽取器返回后校验
`GetFullPath($extractInfo.imagePath)` 必须等于绑定的 `$pwshPath`，否则
`throw "Extractor ran under an unbound interpreter: <actual> (bound: <bound>)"`；
再校验 `$extractInfo.imageSha -eq $pwshIdentity.sha256`，否则
`throw "Extractor interpreter image drifted: <actual> (bound: <expected>)"`。
两处都在**读取抽取器输出/身份之前**拒绝。

**本轮零执行**：只读源、改原文件、`Parser::ParseFile`（AST 不执行）、`Get-FileHash`、`Select-String`。
新 runner SHA `EBF37DD2458696850E1CB1A250229A4B5BA2990BD9B0527BDBAAEBE450A61E54`（41186 B）。
**未自跑**；产品三件与 fixture 冻结不变。

### §13.8 提交路径清单（原 G 全部改动）

产品：
- `src/EtgMultiplayerCompanions.cs`
- `src/EtgMultiplayerCompanionsWire.cs`
- `src/EtgMultiplayerProtocol.cs`（仅 `Revision` 131→132 及注释四条）

测试：
- `tests/OwnedPresentationTests.cs`
- `tests/test_owned_presentation.ps1`

文档：
- `docs/current/issue13-dsh-companion-review-20261013.md`

### §13.9 两次正常轮与未经批准运行的分离

| 类别 | 轮次 | 授权 |
|---|---|---|
| **正常轮** | §13.6 `-Label main-approved-normal`（`123605-957`）；另有一轮经独立核实的复核 `123926-721`（`result.json` 31080 B，SHA `DA1E4AC94F4ACB41E90EDBABC53CF7CBC2F7670D5948750CD3105B267D285AA1`，Product 同为 `C3DB248D…`；**执行者未在投递消息中说明**） | **已批准** |
| **未获批准** | §13.2 的 `112121-094`（11:21）、`113853-196`（11:38）；§12.3 两条 `-Fault` 负控（`fence-after`/`result-exists`） | **未经放行** |

两者**分开记账**：正常轮的 `103/0`、57 跨度、三 child `EXITED`/EOF、`510718→0` 属于已批准轮；
未经批准轮的数据保留在 §13.2/§12.3 原样，**不并入**已批准结论，也不被抹除。

### §13.10 未完成的原生 / 131 边界

- 旧 131 `MatchesCapabilities` 握手拒绝**未实跑**（仅有 `src/EtgMultiplayerSteamLobby.cs:231`
  与 `src/EtgMultiplayerSession.cs:149` 的源码级判定）
- 132 四族统一登记（orbital / C ActiveItem 终态 / F 装备 tag5）**未做**
- 精确 diff **未采集**
- 原生未覆盖边界见 §9 与 §11.9（真实 Unity 组件顺序、`passiveItems` 真实条目序、
  `CreateOrbital` 真实 Instantiate/父子挂接、`PickupObjectDatabase` 命中路径、断线/换层迟到续期）
- 132 仍是**未发行、未部署、未接受候选**；`G` 整体**未完成、未被接受**
- 旧 local/Temp/build 产物**一律未删**；未 commit、未 push

## §14 事故记录与身份核对（只读整理）

### §14.1 行尾还原脚本事故（**未验证，不得称已恢复**）

**事故**：机械行尾还原脚本的两个 gap 循环**都做了发射** —— head gap 与 work gap 内容相同，
于是**每个未改动区段被写了两遍**。

| 阶段 | 行数 | `DIFFi` |
|---|---|---|
| 事故后 | **3071** | 2031/301 |
| 贪心连续去重后 | 2234 | 924/31 |
| 滑动（1 行重叠）去重后 | **1766** | **455/31** |
| 事故前实测值 | 1762 | 451/31 |

**当前 `BF5C8A8E` 状态**：Roslyn `CSharpSyntaxTree.ParseText` **0 error**；
`DIFF 455/31 == DIFFi 455/31`（零行尾噪声）；CRLF 1565 / LF 200 / 107944 B；
关键锚点计数在位（`CompanionDecideVariant` 8、`CompanionProcessorSlotsMatch` 3、
`CompanionLegacyTemplatePrefab` 4、`TryResolveProcessorOwner` 3、`recognizedUnpublishable` 3、
`companionVariantUnpublishable` 5、`OrbitalDefinition` 1、`companionPublishable` 7）。

**未证的 4 行**：事故前实测 `eol-free = 451/31`，现为 **455/31，多 4 行**，位置未定位。
已排查的疑似重复区 `:828-890`、`:910-955`、`:1431-1459` 经逐行阅读确认为**合法的惯用重复**
（两个 `for` 循环、`SendCompanionState`/`SendCompanionEnds` 的相同包头、两个 handler 的
`companionStateRejected++`），不是残留。

**结论：恢复未经验证。** 不得宣称"恢复已验"，不得据此放行。

### §14.2 精确旧副本搜寻结果（**不存在**）

只读全盘（仓库根 + `%TEMP%`，递归 `-Filter EtgMultiplayerCompanions.cs`）搜索 ≥105000 B 的副本：

| SHA256 | bytes | 状态 |
|---|---|---|
| `C12E3C3C63EF2A809A524CDBC4BA200F0671C9580DA1C3B5085C84B17ECE05FA` | 107924 | 事故前（含本轮 `i` 守卫）—— **磁盘无副本** |
| `3D846642D9860833DC20203A1222F0B00C843BF1A9FB6FDB4A7E736619EA44E9` | 107139 | 更早冻结态（主审已读）—— **磁盘无副本** |
| `BF5C8A8E0C809D3402BBB39641A356994934C066A31376660862F9469700145B` | 107944 | 当前唯一存在 |

**唯一命中就是当前文件本身。** 事故前的 `C12E3C3C` 与更早的 `3D846642` 均**无任何保留副本**
（`local/` 下所有 `EtgMultiplayerCompanions.cs` 都是第一轮 84423/85546/76791 B 的旧态；
`%TEMP%\issue13-red-sender-eccaa685…` 只剩 Wire 与 PlayerPresentation）。
⇒ **无法做逐字节对比**，4 行差异**只能靠独立复核当前文件来判定**，不能靠差分还原。

### §14.3 "consumer resolves" 断言的真实调用链（**不是完整接收端路径**）

用例 `tests/OwnedPresentationTests.cs:441`：

```csharp
Check(bReceiver.TryResolveCompanionPrefab(2,bVariant,bItemId,bVariant,out bResolved)
    &&ReferenceEquals(bResolved,bDecoy.OrbitalPrefab.gameObject),
    "the consumer resolves the item-owned slot to the very native prefab");
```

**它调用的是真实生产解析 helper**（`src/EtgMultiplayerCompanions.cs:1166`
`private bool TryResolveCompanionPrefab(byte kind, string guid, int itemId, string variant, out GameObject prefab)`），
与生产接收端 `:1085` 调的是**同一个方法**：

```csharp
// src/EtgMultiplayerCompanions.cs:1085
if (TryResolveCompanionPrefab(kind, proxy.guid, proxy.itemId, proxy.variant, out prefab)) BuildCompanionProxy(proxy, prefab);
```

**但完整生产路径是四段**，本用例只覆盖了第 3 段：

| 段 | 生产入口 | 本用例是否覆盖 |
|---|---|---|
| 1 收包准入 | `HandleCompanionState` → `CompanionsWire.IsStateShape` → `TryAcceptCompanionPacket` | ❌ 未走 |
| 2 记录应用 | `ApplyCompanionRecord`（`:1085` 所在，解出 `proxy.guid/itemId/variant`） | ❌ 未走 |
| 3 预制体解析 | `TryResolveCompanionPrefab`（`:1166`） | ✅ **直接调用同一方法** |
| 4 代理构造 | `BuildCompanionProxy(proxy, prefab)`（实际可见对象/销毁副作用） | ❌ 未走 |

**结论**：该断言验证的是**生产解析器的行为**（真方法、真参数语义、真返回值），
**不是**"接收端通过"——它没有经过收包、记录应用与代理构造，
因此**没有断言最终可见对象**。文案 `the consumer resolves …` 应读作
"生产解析器把 item-owned 槽解析到原生那一具"，**不得**扩写成接收端整链通过。
缺失的真实路径：`HandleCompanionState` 的准入、`ApplyCompanionRecord` 的 `variant` 解码与
`definition changed` 判据、`BuildCompanionProxy` 的构造与 `companionProxies[slot][key].go` 身份。

---

## §15 `native upgrade selection` 夹具缺口与确认轮（2026-10-13）

### §15.1 前次批准轮的失败（`E10738B8` 版，回执保留不改）

命令：`pwsh -NoProfile -File tests/test_owned_presentation.ps1 -Label main-approved-prefab-identity`

```
FAIL native upgrade selection ArgumentOutOfRangeException: 索引超出范围。必须为非负值并小于集合大小。
OWNED checks=105 failures=1 nativeUnityExecution=false
OWNED_OUTPUT local\issue13-companion-20261013-132102-860 cleanup=removed
OWNED_PROTOCOL revision=132
OWNED_CAPACITY local=0->0 temp=0->518339
result.json 31555 B  SHA 56375184E572E7C5B5CEFE65421CA8AA0F6ECB229AFC0E95E0DAEDE3F51C6F95
```

该回执与 `105/1` 是**历史事实，不得改写或覆盖**。

### §15.2 根因（逐环实测，**不是新代码，是既有用例的夹具缺口**）

1. `src/EtgMultiplayerCompanions.cs:549` 的 source-owned 分支要求
   `orbital.SourceItem.PickupObjectId > 0`。
2. 用例 `tests/OwnedPresentationTests.cs` 的 `Case("native upgrade selection")` 里
   `new PlayerOrbitalItem()` 经夹具构造函数取得 `PickupObjectId=10` ⇒ **进 source-owned 分支**。
3. 发布前必须过 `CompanionDecideVariant`：
   `native = CompanionItemPrefab(live, 3) = live.UpgradeOrbitalPrefab`，而该用例**从未给 live 设升级预制体 ⇒ null**；
   `legacy = CompanionLegacyTemplatePrefab(10, 3)` 从 `PickupObjectDatabase` 解出**上一个用例
   （`upgrade and missing`）遗留的模板** ⇒ **非 null**。
4. `ReferenceEquals(null, 非null)` = false ⇒ `companionExtendedVariantWireEnabled` 关着 ⇒ 拒绝上线
   ⇒ `companionLocalLive.Count == 0` ⇒ `[0]` 越界。

**结论**：这是产品 fail-closed 的**正确**表现（原生那一具与对端旧 4 字节会解出的那一具不同源
⇒ 不许上线）。错的是夹具没有把模板/live 摆对，**不是** `CompanionDecideVariant` 过严。

### §15.3 夹具窄修（静态，未放松任何产品判据）

`tests/OwnedPresentationTests.cs` 的 `Case("native upgrade selection")` 改为模板/live 分离：

```csharp
PickupObjectDatabase.byId.Clear();
var source=new PlayerOrbitalItem();source.UpgradeOrbitalPrefab=new GameObject();
var sourceTemplate=new PlayerOrbitalItem();
sourceTemplate.UpgradeOrbitalPrefab=source.UpgradeOrbitalPrefab;
RegisterTemplate(sourceTemplate,source.PickupObjectId);
```

- `byId.Clear()` 断掉上一个用例的模板污染；
- live 实例真正持有一具升级预制体（真机升级环绕体就是这样）；
- 独立 `sourceTemplate` **引用同一个 `UpgradeOrbitalPrefab` 对象**再 `RegisterTemplate`
  ⇒ 两端解同一具 ⇒ 发 4 字节 legacy，`CompanionDecideVariant` 的 `ReferenceEquals` 判据**原样不动**；
- 用例原意（实际升级实例选 `kind3`、换回基础变 `kind2`）一条不少。

**本项 setup 属正经新 setup（换掉模板/live 同源假象），`CompanionDecideVariant` 的判据未放松；该口径由投递消息转述，未取得独立原文回执。**

### §15.4 确认轮（`F554B945` 版，一次，已放行）

开跑前四 hash 精确核对，全部 `MATCH`、零漂移：

```
C12E3C3C63EF2A809A524CDBC4BA200F0671C9580DA1C3B5085C84B17ECE05FA  src\EtgMultiplayerCompanions.cs
EBF37DD2458696850E1CB1A250229A4B5BA2990BD9B0527BDBAAEBE450A61E54  tests\test_owned_presentation.ps1
C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB  src\EtgMultiplayerCompanionsWire.cs
70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213  src\EtgMultiplayerProtocol.cs
```

命令：`pwsh -NoProfile -File tests/test_owned_presentation.ps1 -Label main-approved-upgrade-fixture`
（默认 Source / Fault none、新 GUID；未跑旧 131、未跑其他 suite、未碰原生/游戏/部署）

```
OWNED checks=107 failures=0 nativeUnityExecution=false
OWNED_OUTPUT local\issue13-companion-20261013-133117-160 cleanup=removed
OWNED_PROTOCOL revision=132 source=<repo>\src\EtgMultiplayerProtocol.cs
OWNED_CAPACITY local=0->0 temp=0->518992
EXIT=0
```

回执身份：

```
local\issue13-companion-20261013-133117-160\result.json
31519 B  SHA 94346714AE020B6624161F8F1A29E4107E7C4104E3684A07D0B0A520BCD46AB8
schema=issue13-companion-result-v1   label=main-approved-upgrade-fixture
compileExit=0  testExit=0  cleanup=removed  cleanupError=[]  fenceError=[]
resultWritten=True  tempBytesAfter=518992  tempBytesAfterDelete=0
memberSpans=57  inputsChanged=false
```

三个子进程全部**已证终态 + 两路 EOF**（`blocked=False`、`stage=drained`）：

| 子进程 | 镜像 SHA256 | PID | StartTime | 终态 | exit | outEof | errEof |
|---|---|---|---|---|---|---|---|
| `pwsh.exe` | `362A356CE7F0940EC74F73A8FC2C990A2CC24A38A11C90BBD8ECA947110AD139` | 27300 | 2026/10/13 13:31:17 | `EXITED` | 0 | True | True |
| `csc.exe` | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` | 17896 | 2026/10/13 13:31:20 | `EXITED` | 0 | True | True |
| `OwnedPresentationTests.exe` | `6FBD96E6589D58F4C66E00E9062115677322F8EE3F00FCBBC82A7B3C327BBFFF` | 17292 | 2026/10/13 13:31:20 | `EXITED` | 0 | True | True |

子 pwsh 的镜像正是宿主已核验缓存路径
`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`，
**无 PATH 回退**。

### §15.5 冻结身份（未 commit / 未 push）

```
C12E3C3C63EF2A809A524CDBC4BA200F0671C9580DA1C3B5085C84B17ECE05FA  107924  src\EtgMultiplayerCompanions.cs
F554B945AC604F5B090055543E6B2DAC3D6525C8F4E7B1892A190253FD310587   63127  tests\OwnedPresentationTests.cs
EBF37DD2458696850E1CB1A250229A4B5BA2990BD9B0527BDBAAEBE450A61E54   41186  tests\test_owned_presentation.ps1
C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB   24067  src\EtgMultiplayerCompanionsWire.cs
70171C7A4F6CEEBCC17A16BF29791BD8725BE299959E7F43CD866CDC01D06213   87412  src\EtgMultiplayerProtocol.cs
HEAD == origin/main == 12a626adaf552adaefff68fd8b744cb9784acde8
```

### §15.6 口径（必须分开记的三件事）

1. **`103/0` 仍只绑定旧源**（回执 `DA1E4AC94F4ACB41E90EDBABC53CF7CBC2F7670D5948750CD3105B267D285AA1`，
   Product `C3DB248D80A516B90701BFCBEE535A15800D3146AD397519942D27ECEB3E53E0`），
   本轮 **107/0 不转移、不覆盖**它。
2. **事故恢复是否逐字节可证**：结论不变——`C12E3C3C` 与事故前已报前缀匹配，但
   **不能靠 `451/31` 独自证明全源逐字节恢复**；§14 的"未验证，不得称已恢复"继续有效。
3. **本轮只证明行为**：107 条检查全绿、三子进程已证终态、57 跨度对齐、输入围栏无漂移、夹具真清理。
   **132 仍是未发行、未部署、未接受候选**；本轮**不是**已接受产品。

### §15.7 清理与残留

- 本轮夹具 Temp 目录已真删：`tempBytesAfter=518992 → tempBytesAfterDelete=0`，`cleanup=removed`。
- 未删残留（按规则不动）：`local` = 1354331594 B、`build` = 242091442 B；
  `local/issue13-companion-*` 共 **46** 个目录；`%TEMP%` 下 `issue13-*` **1** 个（非本轮）。
- 未 commit / 未 push / 未删旧产物 / 无新 Run / 无代理。

### §15.8 待办（不在本轮范围）

- §13.10 未完成的**旧 131 `MatchesCapabilities` 拒入实跑**仍未做。
- 132 候选需统一登记 orbital、C10 ActiveItem 终态、F 装备 tag5 的依赖与 131 握手拒绝证据。
- 原任务结算关闭须等主审独立复核本轮证据后办理。

---

## §16 主审独立轮、两轮失败与事故边界（本批收尾记录）

### §16.1 经独立核实的复核轮（**与本轮自跑相互独立**）

```
local\issue13-companion-20261013-134646-099\result.json
31522 B  SHA 02408A9638FD3756DB1328520834B57E3828CC93203878A8E370C1331648B7B0
OWNED checks=107 failures=0
memberSpans=57   三 child 全部 EXITED + 两路 EOF   temp 518992 -> 0
```

该轮回执已获独立核实，与本轮 §15.4 的自跑（`94346714…`）**是两次独立观测**，不互相替代。
**该轮的执行者未在投递消息中说明，本记录不作断言**（只记"已核实"，不记"由谁执行"）。

### §16.2 本批两轮失败（**历史事实，保留不改**）

| 轮 | 标签 | 结果 | 回执 SHA |
|---|---|---|---|
| 批准轮 1 | `main-approved-prefab-identity` | `105/1`，`FAIL native upgrade selection` 越界 | `56375184E572E7C5B5CEFE65421CA8AA0F6ECB229AFC0E95E0DAEDE3F51C6F95` |
| 确认轮 | `main-approved-upgrade-fixture` | `107/0`（夹具窄修后） | `94346714AE020B6624161F8F1A29E4107E7C4104E3684A07D0B0A520BCD46AB8` |

失败根因与窄修见 §15.2 / §15.3；**`CompanionDecideVariant` 的 `ReferenceEquals` 判据全程未放松**。

### §16.3 事故边界（**不得称已恢复**）

- 行尾还原脚本事故：`3071 → 2234 → 1766` 行，过程见 §14.1。
- `C12E3C3C` 与事故前已报前缀匹配，但**不能靠 `451/31` 独自证明全源逐字节恢复**。
- §14 的"未验证，不得据此放行"继续有效。本批只做卫生与静态兼容记录，**不改行为**。

### §16.4 131 拒绝机制的原源码路径与拒绝关系（真实源，非推断）

| 环节 | 原源码路径 | 行为 |
|---|---|---|
| 记录解析 | `src/EtgMultiplayerCompanionsWire.cs`（HEAD 版 `:83`） | `if (defLength != 4) return false;` —— 环绕体定义**必须恰好 4 字节** |
| 整包形状 | 同文件 `:134-135` | `IsStateShape` 内 `if (!TryReadRecord(...)) return false;` ⇒ **一条记录读失败即丢整包** |
| 会话准入 | `src/EtgMultiplayerSteamLobby.cs:231` | `if (Protocol != protocol \|\| Recovery != recovery) return false;` —— 协议号**完全相等**才准入 |
| 拒绝提示 | `src/EtgMultiplayerSession.cs:149` | `linkError = "Host protocol version differs; update every end."` |
| 协议常量 | `src/EtgMultiplayerProtocol.cs:501` | `public const byte Revision = 132;`（本批 BOM 恢复后行号） |
| 常量转发 | `src/EtgMultiplayerIdentity.cs:24` | `private const byte ProtocolRevision = WireProtocol.Revision;` |

**拒绝关系**：131 端 `TryReadRecord` 对 `defLength != 4` 直接拒 ⇒ `IsStateShape` 整包 `return false`
⇒ 带变体尾的记录会让 **131 端丢掉整个同伴状态包**；而准入按协议号完全相等，所以 132 与 131
**不会**进同一局。产品侧由 `ProtocolRevision >= CompanionVariantWireRevision`（132）自动启用，
测试才用开关模拟旧端。

### §16.5 本批卫生窄修（两条，均为静态兼容记录，不新增功能）

1. **`src/EtgMultiplayerCompanions.cs` 过时叙述删除**：开关上方原同时写着
   "该文件不在本任务独占范围内，本轮未改动，已上报" / "要启用它，必须先在
   `src/EtgMultiplayerProtocol.cs` 里提升协议号"，与实际的 `= ProtocolRevision >= CompanionVariantWireRevision`
   自动启用**直接矛盾**。已删除这两段过时叙述；**131 拒绝机制说明（`defLength != 4` + 整包拒绝 +
   准入完全相等）原样保留**。
2. **`src/EtgMultiplayerProtocol.cs` UTF8 BOM 恢复**：本人在此前的编辑中误删了 HEAD 既有的
   BOM。已按 HEAD 恢复 `EF BB BF` 前缀，**132 常量与其他字节一字未动**（`Revision = 132` 仍在 `:501`）。

两条均保持 EOL 与其他 WIP：`src/EtgMultiplayerCompanions.cs` 的 `DIFF 448/31 == DIFFi 448/31`
（字节级 hunk 对齐，`fixed=200`，零行尾噪声）；`src/EtgMultiplayerProtocol.cs` 的 `DIFF 5/1 == DIFFi 5/1`。
**未重新转码整源。**

### §16.6 本批后冻结身份

```
36B2A41B1C2630ABA965A5CAB323D5688CCA557F42DFC1DB943DBFEEF118089B  107404  src\EtgMultiplayerCompanions.cs
C3C742C425D414FEA4EAA8FDC2D5D4554D148A542AA25E744F0968699AA13AA6   87415  src\EtgMultiplayerProtocol.cs
F554B945AC604F5B090055543E6B2DAC3D6525C8F4E7B1892A190253FD310587   63127  tests\OwnedPresentationTests.cs
EBF37DD2458696850E1CB1A250229A4B5BA2990BD9B0527BDBAAEBE450A61E54   41186  tests\test_owned_presentation.ps1
C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB   24067  src\EtgMultiplayerCompanionsWire.cs
HEAD == origin/main == 6af0425accba2cff5a6824f2d24b807d95e30a64
```

`src/EtgMultiplayerCompanions.cs` 与 `src/EtgMultiplayerProtocol.cs` 均 Roslyn `ParseText` **0 error**；
本批**未编译、未跑套件**。

### §16.7 待同步精确路径（**不含本文档自身 hash，避免自引用循环**）

```
src/EtgMultiplayerCompanions.cs          448/31
src/EtgMultiplayerCompanionsWire.cs       73/6
src/EtgMultiplayerProtocol.cs              5/1
tests/OwnedPresentationTests.cs          547/16
tests/test_owned_presentation.ps1        626/55
docs/current/issue13-dsh-companion-review-20261013.md   （本文档，untracked 新文件）
```

### §16.8 边界声明

- C / F / E 的未接受 WIP **不属于本人交付**，本批未碰、未声明。
- 本轮**不声明"全部 132 已验"**：132 仍是未发行、未部署、未接受候选。
- 旧 131 `MatchesCapabilities` 拒入**实跑**仍未做（§16.4 只给原源码路径与拒绝关系，不是实跑证据）。
- 未 commit / 未 push / 未删旧 local/Temp/build / 无新 Run / 无代理。
- 待核对注释/BOM 窄差异后办理原任务结算归档关闭；**本轮无下一轮任务**。

---

## §17 引语客观化更正与 FIFO 恢复（只读 + 仅本文档）

### §17.1 缺口性质

专项文档在早前轮次里把**投递消息中的口述**写成了**审查方的直接引语**，并把"**已核实**"
升格为"**独立执行**"。本轮**未更改任何技术数据**（SHA、回执、计数、容量均保持原值），
且**未经全量复核**——本轮只做措辞归属更正，技术数据是否逐项正确不在本轮结论内。

### §17.2 已更正的七项（逐条对照）

下表标题里的"六处"是**先前的错误计数**：实际为**七项**（第 7 项同时改了 §16.1、§13.9 两处标题）。

| # | 原措辞 | 更正后 | 更正理由 |
|---|---|---|---|
| 1 | `主审将核对注释/BOM 窄差异后办理…结算归档关闭` | `待核对注释/BOM 窄差异后办理…；本轮无下一轮任务` | 原句是投递消息里的第一人称表述，**不是审查方原文**；去掉未证主体 |
| 2 | `主审已明确：这是正经新 setup…谁想借机松口就是混过去` | `本项 setup 属正经新 setup…判据未放松；该口径由投递消息转述，未取得独立原文回执` | 原句是投递消息的措辞，属**转述**；去掉直接引语形式与煽动性尾巴 |
| 3 | `主审在本波指令里声明"有两处必须当场收口"` | `投递消息声明"有两处必须当场收口"…引语来源为投递消息，未取得独立原文回执` | 同上；且该消息**确实被截断**，已在文中标注 |
| 4 | `主审指出：本轮有两次没有取得执行许可的实跑` | `投递消息指出：…` | 同 #1；事实本身（两次未获许可实跑）**保留不动** |
| 5 | `同一批次内被主审明确否决、因而未执行的方案` | `同一批次内据投递消息被否决、因而未执行的方案` | 同 #1；"未执行"这一事实**保留不动** |
| 6 | `精确 diff 待主审放行后采集` | `精确 diff 待取得执行许可后采集` | 去掉未证主体，保留许可语义 |
| 7 | `§16.1 主审独立复核轮` / `该轮由主审独立执行` / `§13.9 主审独立轮` | `经独立核实的复核轮` / `该轮回执已获独立核实…执行者未在投递消息中说明，本记录不作断言` / `另有一轮经独立核实的复核` | 投递消息只说了"**已核**"，**没说谁执行**；"核实"不得升格为"执行" |

### §17.3 明确保留、未删的历史

以下三类**原样保留**，本次更正**不触碰**：

- **失败记录**：`105/1` 的 `FAIL native upgrade selection` 原文、两轮回执 SHA。
- **未经许可的执行事实**：`112121-094`（11:21）、`113853-196`（11:38）与两条 `-Fault` 负控，
  仍标 **未经放行**，未并入已批准结论、未抹除。
- **清理 BLOCKED 历史**：旧 `local/owned-regression-issue13-*`、`build/companion-admission-*`
  维持 BLOCKED 记录，未补录、未绕过、未删。

### §17.4 FIFO 恢复

- 旧批 6 条（`msg_6b77a9454c33`、`msg_dcc2514a6b28`、`msg_c74e7602cbe6`、`msg_74e15ab7dde4`、
  `msg_57d8952557cb`、`msg_b9161962cc2a`）以 `--ack delivery_2fe5520e5028` 整批确认；
  **旧许可只作历史，不重执行**。
- 确认后 `check` 返回新批 `delivery_d38b8fd5078a`，共 **9** 条，其中
  `msg_54e06ab6e5e0`（`G原任务：仅文档客观更正与 FIFO`）与 `msg_5a19a289bcce`（`G最后审查：保持源码冻结`）
  即本次作业依据。
- **未新建、未切换 Run**；Run 仍为 `run_d6efcfa69096`。

### §17.5 本批边界

- **仅**编辑 `docs/current/issue13-dsh-companion-review-20261013.md`；
  `src/*` 与 `tests/*` **保持冻结**，一字未动。
- **未编译、未跑套件、未动原生、未删旧产物、未 worker_done**。
- 实时 HEAD 与文档哈希见交付正文（不写入本文档，避免自引用循环）。

---

## §18 R13 兼容补齐：131 对 132 拒绝 + 132 对 132 合法正控（静态落地）

### §18.1 缺口

`tests\R13ContractTests.cs` 的 S-04 原先比的是 **`64` vs `63`** 这对**历史占位号**，
不是本候选真实的 `132` vs `131`。原 runner `tests\test_r13_contracts.ps1` **不可执行**：
`:4` 强制 Windows PowerShell 5.1（Core 直接 throw）、`:17-19` 依赖九月 manifest
`build\manifests\round-manifest-20260913-002403.csv` + `build\EtgMultiplayerMod.dll` 冻结哈希
`0DBECB82…`、`:86/:90` csc 后 `& $dll $out` **无界子进程**。

### §18.2 源闭包（内存 C#5 预查，未 Emit）

四份文件**整文件编译**（**不经**成员抽取），闭包自足、**零语义错误**：

```
src\EtgMultiplayerTransport.cs
src\EtgMultiplayerSteamLobby.cs
tests\R13ContractTests.cs
tests\R13ContractMain.cs
引用：mscorlib.dll / System.dll / System.Core.dll（Framework64 v4.0.30319）
选项：LanguageVersion.CSharp5 + OutputKind.ConsoleApplication
结果：CSharpCompilation::GetDiagnostics() errors=0
```

**不需要任何 stub**；`tests\R13ContractMain.cs` **未改**。

### §18.3 实际类型（更正）

```
SteamLobbySession（不是 StateMachine）
  src\EtgMultiplayerSteamLobby.cs:228  public bool MatchesCapabilities(int protocol,int recovery,string contentHash,string expectedTransport)
  src\EtgMultiplayerSteamLobby.cs:231  if (Protocol != protocol || Recovery != recovery) return false;
  src\EtgMultiplayerSteamLobby.cs:747  public SteamLobbyDecision HandleLobbyEnter(int generation,bool ok,string lobbyId,…)
  src\EtgMultiplayerSteamLobby.cs:808  if (!meta.MatchesCapabilities(protocol,recovery,contentHash,expectedTransport))
  tests\R13ContractTests.cs:54-69     private static string GoodMetadata(int protocol,int recovery,string transport=SteamTransportCapabilities.Sockets)
  tests\R13ContractTests.cs:18        private static void Check(bool ok,string what)  → lines.Add("PASS "/"FAIL " + what)
  tests\R13ContractTests.cs:122       public static int Run(string outDir)
  tests\R13ContractTests.cs:589       File.WriteAllLines(Path.Combine(outDir,"r13-contract.log"), …)
```

### §18.4 S-04 改动（`tests\R13ContractTests.cs`，仅此段）

| 控制 | metadata | 会话侧 | 断言 |
|---|---|---|---|
| **132 对 132 合法**（新） | `GoodMetadata(132,5)` | `2, 132, 5` | `decision.OpenTransport && joiner.Phase == SteamLobbyPhase.OpeningTransport`，文案 `join: the current protocol (132) and matching metadata open the transport` |
| **131 对 132 拒绝** | `GoodMetadata(131,5)` | `2, 132, 5` | `!wp.OpenTransport && wp.ReleaseHalfBuilt && wrongProtocol.MetadataRejected == 1`，文案 `join: a 131 peer is refused by a 132 session and releases the half-built state` |
| recovery 反例（**保留**） | `GoodMetadata(132,5)` | `2, 132, 4` | `!wa.OpenTransport && wrongAssets.MetadataRejected == 1`，原文案不变 |

两条被拒路径都走**同一个** `Protocol != protocol` 分支（`:231`），证明的是"132 会话拒 131 peer"
这一真实关系，而不是历史占位号。

### §18.5 接入安全 runner（`tests\test_owned_presentation.ps1`）

| 项 | 实现 |
|---|---|
| 输入 | 新增 `$r13Names`（4 文件）+ `$r13TestPath`；**不并入** `$sourceNames`（那三个走成员抽取） |
| 围栏 | 4 文件全部进 `$fenceInputs` ⇒ before/after 整源身份对照 + 冻结副本证明 |
| 编译 | **第二次** `Invoke-BoundedChild -FilePath $compiler`，参数 `-nologo -noconfig -utf8output -codepage:65001 -langversion:5 -out:$r13Exe -r:System.dll -r:System.Core.dll` + 4 文件；**不读任何 rsp**，不隐式引入未围栏输入 |
| 运行 | `Invoke-BoundedChild -FilePath $r13Exe -Arguments @($work)` —— **显式传本轮 GUID work**，`Run(outDir)` 的 `r13-contract.log` 绝不落到 `.` 或 `local/` |
| 子进程 | 两个新 child 走**同一个**有界助手：Start 前登记 → PID+真实 StartTime → 有界 `WaitForExit` → 超时用保留的 Process 对象 `Kill` → 两路 `ReadToEndAsync` 有界 EOF → `blocked` 进统一裁决 |
| 五 child | 收尾要求 `$compileInfo/$runInfo/$extractInfo/$r13CompileInfo/$r13RunInfo` **五个都非空**且 `@($childRecords).Count -eq 5`（**不再**遗留"3 child"常量） |
| R13 摘要 | 恰好一条 `^R13_CONTRACT_FAILURES \d+$`；缺/多都非零 |
| R13 检查数 | 从 `r13-contract.log` 数 `^PASS `/`^FAIL `；**总数必须 > 0**，`FAIL 行数必须等于摘要报的数`，且 `!= 0` 即非零退出 |
| 目标断言存在性 | 源码里必须实际匹配 `GoodMetadata\(131, 5\), 2, 132, 5` 与 `GoodMetadata\(132, 5\), 2, 132, 5`，**不靠 failure=0 推断** |
| 协议身份 | `$protocolIdentity = Get-Identity $protocolPath` 同轮保存并写入回执 `r13ProtocolSha`/`r13ProtocolRevision`；`$protocolRevision -ne 132` 直接 throw（未来改版不得仍冒称当前版本通过） |
| 回执字段 | **单独**记录 `r13Pass` / `r13Fail` / `r13Checks` / `r13Reported` / `r13CompileExit` / `r13Exit` / `r13ProtocolRevision` / `r13ProtocolSha` / `r13Sources[]`；**不塞进** `checks`/`failures` |
| 清理 | 新 exe / 4 份日志 / `r13-contract.log` 全在本轮 GUID Temp，随既有 `Remove-Fixture` 即时清理 |

OWNED 正控的 `checks`/`failures` 语义**未变**（116/0 那条仍只由 OWNED 摘要裁决）。

### §18.6 本批 SHA 与冻结核查

```
481E7C00A0047FFCC8DFC4B64128256F4F21E620AF01236D04094FA3A47157DF   37592  tests\R13ContractTests.cs
9944BDF32ABD91C5D8E0F60999A2A6BD9325441E438C126A222A6F5F992A2CEA   48353  tests\test_owned_presentation.ps1
```

冻结未动（同批核对）：

```
6B79D37B0BA06077BD3DA8DB72BCDD48FCE50AEEA159BA30B85F832D78AF6CB4  src\EtgMultiplayerCompanions.cs
C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB  src\EtgMultiplayerCompanionsWire.cs
C3C742C425D414FEA4EAA8FDC2D5D4554D148A542AA25E744F0968699AA13AA6  src\EtgMultiplayerProtocol.cs
D0C62722CD06F0C1DA143CD96EB5092384782C061953800889762EEE0C79569F  tests\OwnedPresentationTests.cs
```

### §18.7 本批边界

- 只做**静态编辑 + 内存语义**：**未** Emit / csc / exe / 创建 Temp / 删除；`Parser.ParseFile` **PARSE OK**；
  R13 四文件闭包 `GetDiagnostics` **errors=0**。
- **未执行**旧 `test_r13_contracts.ps1`（PS5.1 强制 + 九月 manifest + 无界子进程），**未执行**安全 runner。
- 待主审**一次执行许可**；`n-verify.ps1` 越界事实保留，**不称零副作用**。
- 132 仍是**未发行、未部署、未接受候选**。

### §18.8 主审退回的两处「板上钉钉」（已窄修）

**退回 1 —— 清理后仍去读 work 里的日志（原 `:720-724`）**：`finally` 里 `Remove-Fixture` 已经把
GUID work 真删，之后又 `Test-Path` / `Get-Content` `work/r13-contract.log` ⇒ 清干净了就**必 throw**；
而且两处目标控制只匹配**源字串**，没要求本轮实际输出。

修法（快照前置）：
- 快照在**本轮 try 内、清理之前**一次性捕获进内存：`$r13LogInfo = Get-Identity $r13LogPath`
  ⇒ `r13LogBytes` / `r13LogSha`；`$r13Log = @(Get-Content …)` 逐行内容；`$r13Pass` / `$r13FailLines`；
  源字串证明改读**本轮冻结副本** `$work\R13ContractTests.cs`（`$r13CopyText`）⇒ `$r13SourceHasControls`。
- 最终裁决**只读这份快照**：不再 `Test-Path $work`、不再 `Get-Content` 日志、**不再读 live 源码**。
  新增两条硬门：`r13LogSha -eq 'MISSING' -or r13LogBytes -le 0` ⇒ throw；
  `-not $exclusiveCreated` ⇒ throw（无独占所有权就没有证据可读）。
- 两条 131/132 控制升级为**实际输出断言**（精确 `-ceq` 全行相等，各**恰 1** 条）：
  - `PASS join: the current protocol (132) and matching metadata open the transport`
  - `PASS join: a 131 peer is refused by a 132 session and releases the half-built state`

**退回 2 —— `r13Sources` 直接喂原文件给 csc（原 `:478`）**：整个脚本**没有** r13 复制循环，
"冻结副本证明"当时只是口头声明。

修法（真复制 + 全链身份）：
- 新增 `$r13CopySpecs`（4 条）⇒`Copy-Item` 复制进本轮**唯一** `$work`；
  **两个产品源来自 `$SourceDirectory`**（`EtgMultiplayerTransport.cs` / `EtgMultiplayerSteamLobby.cs`），
  **两个 fixture 来自 `$project\tests`**（`R13ContractTests.cs` / `R13ContractMain.cs`）—— 不混两套源。
- 每份记 `fromBefore = Get-Identity 原文件`（before 绑定）+ `copy = Get-Identity 副本`（copyBytes/copySHA）。
- **csc 的输入只准是副本**：`$r13Sources = @($r13Copies | ForEach-Object { Join-Path $work $_.name })`。
- 跑完逐份复核 `$now.sha256/bytes == $c.copy.*`，漂移即 throw（"R13 frozen copy drifted during the round"）。
- 回执新增 `r13Copies[]` **完整映射**：`name / fromPath / fromBytes / fromSha256 / copyPath / copyBytes / copySha256`，
  另加 `r13LogBytes` / `r13LogSha` / `r13Legal132Pass` / `r13Reject131Pass` / `r13CopySourceHasControls`。

**另修**：`Protocol != 132` 的 gate 由"跑完再拒"**移到正式执行之前**（读完 `$protocolRevision` 立刻判），
不再白跑一轮。五 child、有界 EOF、独立摘要、断言强度**一条未降**；旧 runner **未重跑**。

```
7E092FE88DF502E8A9626295ADA6CA16463667FB464E860F7681D44EAA64D0D9   52926  tests\test_owned_presentation.ps1
481E7C00A0047FFCC8DFC4B64128256F4F21E620AF01236D04094FA3A47157DF   37592  tests\R13ContractTests.cs
```

`Parser.ParseFile` **PARSE OK**；本轮**未** Emit / csc / exe / 创建 Temp / 删除。

### §18.9 最后两处源身份缺口（已窄修）

**缺口 A —— 围栏路径与实际副本来源不一致**：`$fenceInputs` 仍把 **全部** `$r13Names`
`Join-Path $project`，而两份**产品**副本（旧 `:493/:494`）却来自 `$SourceDirectory`。
一旦用 `-SourceDirectory` 指红控源，**围栏绑的是 project 原文件、编译读的是另一份**，
"冻结副本证明"证明的不是同一份东西。

修法（拆成两组，围栏与副本同源）：

```powershell
$r13ProductNames = @('EtgMultiplayerTransport.cs','EtgMultiplayerSteamLobby.cs')
$r13FixtureNames = @('R13ContractTests.cs','R13ContractMain.cs')
$r13Names = @($r13ProductNames | ForEach-Object { 'src\' + $_ }) +
    @($r13FixtureNames | ForEach-Object { 'tests\' + $_ })
# 围栏（L165-166）：
@($r13ProductNames | ForEach-Object { Join-Path $SourceDirectory $_ }) +
@($r13FixtureNames | ForEach-Object { Join-Path $project ('tests\' + $_) }) +
```

⇒ **两份产品源的初始围栏路径来自 `$SourceDirectory`，两份 fixture 来自 `$project\tests`**，
与副本来源**逐条同源**。

**缺口 B —— `fromBefore` 是复制**之后**重新采样的值**：`(Get-Identity $spec.src)` 只能证明
"复制没坏"，**证明不了"复制的就是被围栏的那一份"**；也没有断言 `初始 before == copy`。

修法（改为查初始 beforeMap）：

```powershell
$srcKey = [IO.Path]::GetFullPath($spec.src).ToLowerInvariant()
if (-not $beforeMap.ContainsKey($srcKey)) {
    throw ('No initial before identity for fenced R13 input: ' + $spec.src)
}
$b0 = $beforeMap[$srcKey]                       # 复制**之前**查表所得的最初身份
if ($b0.sha256 -eq 'MISSING' -or $b0.bytes -lt 0) {
    throw ('Fenced R13 input had no readable initial identity: ' + $spec.src)
}
Copy-Item -LiteralPath $spec.src -Destination $dst -ErrorAction Stop
$c = Get-Identity $dst
if ($b0.sha256 -ne $c.sha256 -or $b0.bytes -ne $c.bytes) {
    throw ('R13 frozen copy does not match its initial fenced identity: ' + $spec.name)
}
```

三条硬门：**复制前**查初始 `beforeMap`，**缺失即拒**、**`MISSING` 即拒**；复制后字节与 SHA
**必须等于该最初身份**；运行后再比**同一份**最初身份（文案 `drifted from its initial fenced identity`）。
四条副本一并进 `$copyProof`（`name|bytes|sha256|fromBefore=…`）。
**表字段名不构成证明 —— 证明来自查表时机与两处相等断言。**

```
37E24FFE2D4B7E75E4662D640E5656447019BF7A36BCC65DB3DBA556A3FAE0F6   54110  tests\test_owned_presentation.ps1
```

`Parser.ParseFile` **PARSE OK**；R13 四文件 `CSharpCompilation::GetDiagnostics()`
（C#5 / OutputKind.Exe / mscorlib+System+System.Core）**errors=0**；
清理前日志快照与两条精确 PASS 各 1 的修复**保留**；本轮**未** Emit / csc / exe / 创建 Temp / 删除。

---

## §19 最终证据与收尾边界（主审本轮执行，2026-10-13）

### §19.1 本轮实测结果

runner 身份 `37E24FFE2D4B7E75E4662D640E5656447019BF7A36BCC65DB3DBA556A3FAE0F6`，
正常入口 `-Label r13-compat-131-132`，`exit 0`：

| 项 | 值 |
|---|---|
| OWNED | **116 / 0** |
| R13 | **91 PASS / 0 FAIL** |
| 132 合法入场目标 | **恰 1** |
| 131 拒入目标 | **恰 1** |
| Protocol 真实 pin | **132**（从真实源正则读出，非夹具常量） |
| 成员跨度 | **57** 真成员 |
| 原输入复核 | **18** 条，无漂移 |
| R13 复制身份 | **4** 条，完全吻合 |
| 编译警告 | 28（信息性，非错误） |

回执：

```
local\issue13-companion-20261013-160446-543\result.json
51408 B   SHA 1265283E80D8DE53398A7A1C68BDE30909B71CC07345BC9CCDF6A3C33197AC89
```

### §19.2 五子进程与清理

| PID | 终态 | exit | 双 EOF |
|---|---|---|---|
| 556 | `EXITED` | 0 | ✅ |
| 30960 | `EXITED` | 0 | ✅ |
| 31408 | `EXITED` | 0 | ✅ |
| 30164 | `EXITED` | 0 | ✅ |
| 27708 | `EXITED` | 0 | ✅ |

主审另做 **OS 级复核：五个进程均已消失**（不只是回执自报）。

- 夹具 Temp 目录 `issue13-companion-1f8c830c911c4ab9aab279b99cc6df90`：**719021 B → 0，根不存在**。
- 清理前 R13 日志 **7222 B**，SHA `4BEA6A14F655199905100E2D614158ADAE79FFC9CFF28FE9105B1A9EB01A1993`
  已**在回执中捕获**，随后随夹具删除 —— 这正是 §18.8 快照前置修复的实际效果。
- `local/issue13-companion-20261013-160446-543/` 目录最终**仅** `51408 B` 回执一份
  （**限定为本轮该目录**，不代表整个 `local/`；`local/` 另有历史目录与旧 BLOCKED 残留，见 §19.4 #5）。

### §19.3 七路径最终冻结身份

```
6B79D37B0BA06077BD3DA8DB72BCDD48FCE50AEEA159BA30B85F832D78AF6CB4   107675  src\EtgMultiplayerCompanions.cs
C928D4854AAB5093AB062D036E514C13F3B256DE10712E78A051E7B7DA3EFBFB    24067  src\EtgMultiplayerCompanionsWire.cs
C3C742C425D414FEA4EAA8FDC2D5D4554D148A542AA25E744F0968699AA13AA6    87415  src\EtgMultiplayerProtocol.cs
D0C62722CD06F0C1DA143CD96EB5092384782C061953800889762EEE0C79569F    67986  tests\OwnedPresentationTests.cs
37E24FFE2D4B7E75E4662D640E5656447019BF7A36BCC65DB3DBA556A3FAE0F6    54110  tests\test_owned_presentation.ps1
481E7C00A0047FFCC8DFC4B64128256F4F21E620AF01236D04094FA3A47157DF    37592  tests\R13ContractTests.cs
（本文档自身哈希不写入本文档，避免自引用循环）
```

`src/EtgMultiplayerCompanions.cs` 的 `DIFF 649/231` vs `DIFFi 449/31` 表示**仍有 200 行纯行尾噪声**；
**本轮按指示不做行尾再整理**，如实登记为未完成边界（§19.4 #2）。

### §19.4 当前真正未完成（**与旧快照分开**）

| # | 未完成项 | 与旧快照的区别 |
|---|---|---|
| 1 | 原生实机验证（真实 `PassiveItems` 顺序、`PlayerOrbitalItem.CreateOrbital` 真 `Instantiate`、真实 `PickupObjectDatabase` 资源加载、断线重连/换层迟到） | 同 §9/§11.9/§15.**未变** |
| 2 | `src/EtgMultiplayerCompanions.cs` 200 行行尾噪声 | **本轮新增登记**，按指示不再整理 |
| 3 | 132 四族统一登记（orbital / C10 ActiveItem 终态 / F 装备 tag5 / E Goop 43 字节） | 同 §13.10，**未做** |
| 4 | 事故恢复逐字节可证 | §14，**仍不可证** |
| 5 | 旧 BLOCKED 残留（`local/owned-regression-issue13-*` 5 个、`build/companion-admission*` 4 个） | **未重试、未补录、未绕过** |

**已由本轮闭合、不再声称"尚未运行"的两项**：
- **131 对 132 的真实准入**：§16.4 此前只给原源码路径与拒绝关系；**本轮已实跑**（`91 PASS / 0 FAIL`，131 拒入目标恰 1 条）。
- **R13 兼容补齐**：§18 静态落地后**已执行**，`37E24FFE` 正常入口 `exit 0`。

### §19.5 越界与历史留档（**保留，不抹除**）

- **未经放行的两次实跑**：§12.2 的 `112121-094`（11:21）、`113853-196`（11:38）与 §12.3 两条 `-Fault` 负控，
  仍标 **未经放行**。
- **`n-verify.ps1` 越界**：曾落 Temp 脚本并起子 pwsh，**不是零文件控制**，如实保留；
  **不得称本项目全程零副作用**。
- **历史失败**：§15.1 的 `105/1` 与 §16.2 的两轮回执 SHA，原样保留。
- **矩阵交错章节**（§11–§16 的编号穿插）**不再重排**，以免抹掉既有引用。

### §19.6 边界声明（**不得扩写**）

- **不声明**原生已验、Steam 已验、**全部 #13 已接受**、或**完整 Goal 已接受**。
- 132 仍是**未发行、未部署、未接受候选**；正式 DLL `0305E2F2…` 仍为未接受诊断候选，V47 仍是最近原生接受检查点。
- 本轮**仅**修改本文档；产品 / 测试 / runner 保持**最终测试字节冻结**，**未做行尾再整理、未新运行**。
- 旧 131 拒入的**实跑证据**已在 §19.1 落地，但**不**据此声称两代构建的完整互通性已验。

## §20 主协调归档前核验

本节由主协调追加，不改写上文失败、越界或验收边界。工作者最终交付文档为
89227 B、SHA256 `1F21DA731702E8C49E241861B4398A5F853F2420393F6B0F240FC99C6CF5120E`；
本次仅追加生命周期回执并移除多余末尾空行，六项产品与测试输入保持 §19 身份。

- 原 Run `run_d6efcfa69096`，Task `task_fa541c0a2f39`，Dispatch `ctx_25030082d04e`。
- 工作者本人发送 `worker_done`：`msg_584dc177d2a5`、`outcome=succeeded`。
  Orca 已于 `2026-10-13T08:34:24.719Z` 结算并撤销该 Dispatch 权限。
  此结果仅对应原 Task 选定的离线增量，不代表整个 #13 或完整 Goal 接受。
- 原终端 `term_539bc44c-b9d7-4acb-8d8e-fa391fcb8c69` 的 `/jobs`
  实时显示 0 个运行中、40 个已完成任务。
- `worker-release` 回执 `69c1638f-b59d-479f-b235-8c9166ad4e46`：
  `retained / user_takeover / processAction=none / archive=null`。
  这不是自动归档或关闭，也没有 `release_pending` 或 `release_unknown`。
- 主审结果、五个子进程终态、输入身份及即时清理见 Gitea #13 评论 426、431；
  本人结算与关闭前核验见评论 441。
- 本次只同步本专项文档。六项产品及测试候选仍保留为 WIP，
  协议 132 仍须联合核验 G/C/F/E，不把证据提交当产品合并或原生接受。

用户已授权在证据持久化后关闭精确已结算终端。此节写入时尚未关闭；
实际关闭回执由主协调另记，不再向 G 派发工作。
