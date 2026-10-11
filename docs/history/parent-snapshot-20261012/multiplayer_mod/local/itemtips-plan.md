# 掉落物"靠近白色描边高亮 + 左侧装备信息面板"实施计划

浏览器对照：https://thunderstore.io/c/enter-the-gungeon/p/Glorfindel/ItemTips/
用户原话要点：①掉落物靠近时**白色边框高亮**；②**左侧显示装备信息**；③信息面板**必须符合本 mod 现有提示风格**（参考图那套太朴素）；
④**文案独立成 json**，方便后期做文本优化。参考图内容：`十字弩 / Quality: D / Style: 半自动的 / 猎人的初始枪`。

本轮性质：**只读调研 + 本文件**。未跑 runner/游戏、未 build/deploy、未改 `tests/`、未改 `src/`。
所有行号均为本轮现场 `grep`/`read` 复核结果；标"不确定"的见 §7。

---

## 0. 结论摘要（先看这三条，它决定工作量）

1. **"靠近变白描边"在原生里已经存在，但不是我们以为的那条路径**：
   `Gun.OnEnteredRange`（`decompiled/Gun.cs:5547`）→ `RemoveOutlineFromSprite` + **`AddOutlineToSprite(m_sprite, Color.white, 0.1f)`**（`:5552`），离开时 `:5558` → 还原 `Color.black, 0.1f, 0.05f`（`:5562`）。
   `PassiveItem`（`:179`/`:184`/`:203`）、`PlayerItem`（`:605`/`:612`/`:201`）、`AmmoPickup`（`:179`/`:183-184`/`:193-194`）、`HealthPickup`（`:257-262`）**同一套**。
   触发者是 `PlayerController` 每帧的最近可交互物查询（`decompiled/PlayerController.cs:8296`），半径 **1f ≈ 一格**（`Gun.GetOverrideMaxDistance()` 返回 `-1`，`:5542-5545` ⇒ 用调用方的 `maxDistance=1f`，`decompiled/Dungeonator/RoomHandler.cs:3807`）。
   ⇒ 所以本功能**不是"造白色描边"**，而是：**(a) 把高亮窗口拉齐到面板窗口**（`2.5f` 这一档，见 §2.2）、**(b) 覆盖原生不生效的物体**（mod 复制体等，见 §2.4）、**(c) 面板本身**。
2. **面板 = 复用 `UiSkin` 已有的"深底金边 + 像素阴影字"**（`src/EtgMultiplayerUiSkin.cs:3643-3669`），尺寸全部 `× HudScale()`（`src/EtgMultiplayerHud.cs:73-81`）。**不新造皮肤、不读外部图片**（`UiSkin` 素材是 base64 内嵌，运行时不读文件，`:5-9` 注释）。
3. **纯客户端本地 UI：零协议改动、零网络同步、零新 cfg 之外的协议面**。
   - 不新增/修改任何 `MsgPickup*`（`src/EtgMultiplayerPickups.cs:14-31`）；不改包布局/长度常量；不改 `PickupState`。
   - 唯一读取的既有联机状态是 `netPickupsById`（`:86`）与 `NetPickup` 字段（`:35-56`），**只读**，用于"这件掉落物是谁的/是否已共享"的文案与就近判定（§3.1）。
   - 无隐形依赖核对：面板与描边都在本地 `OnGUI` / `Update` 里由**本地玩家位置**驱动（§2.2），不需要任何远端输入；断线/单端也能画（只是没有会话内容）。**功能可在单人下自洽**（是否允许见 §6.6）。

### 0.1 涉及文件（实施时）
| 动作 | 文件 | 说明 |
|---|---|---|
| 新增 | `src/EtgMultiplayerItemTips.cs` | partial class，与 `EtgMultiplayerSharing.cs` 同构：JSON 装载 + 就近判定 + 描边驱动 + 面板绘制 |
| 改 1 行 | `src/EtgMultiplayerMod.cs:5112-5119` (`OnGUI`) | 加 `DrawItemTips();`（放在 `DrawTeamVitals()` 之后） |
| 改 1 行 | `src/EtgMultiplayerMod.cs:1285` 附近 (`Update` 尾段) | 加 `TickItemTips(dt);`（紧跟 `TickPickupSharingInput();`，仍在 `PhaseOther` 槽，不新开 `Update`） |
| 改 N 行 | `src/EtgMultiplayerMod.cs:731-772` 区块 | 新增 `Config.Bind("ItemTips", ...)` 若干（§4.6） |
| 事后 | `tests/FourPlayerPickupsScenario.cs`、`tests/FourPlayerMenuScenario.cs:442` | ⚠️ `FourPlayerMenuScenario` 会反射读 `cfgShareKey` 一类 cfg 字段（`:442-443`）：**新增 cfg 字段后要复核它是否需要同步**（本轮不动 `tests/`） |

---

## 1. 现有提示 UI 风格盘点与接入点

### 1.1 皮肤与基元（`src/EtgMultiplayerUiSkin.cs`）
- `internal static class UiSkin`（**`:12`**）。用途注释见 `:5-9`：素材来自用户图 `assets/ui-src.png`，由 `tools/make_ui_assets.py` 裁好以 base64 内嵌；**运行时不读文件、不联网**。
- 调色板（`:3532-3540`）：`Gold (201,160,90,255)`、`GoldBright (232,198,122,255)`、`PanelBg (15,16,27,235)`、`SlotBg (11,14,25,255)`、`Ink (244,240,226,255)`；对外只暴露 `GoldColor/InkColor/SlotBgColor`（`:3538-3540`）。
- 基元：
  - `BannerRect(centerX, topY, w, h)` `:3581`；`DrawBanner(rect, text, fontSize)` `:3586`（三段骨框，左右按 `rect.height/BannerSrcH` 拉伸）；异常/素材缺失走 `FallbackBox` `:3606`（回退 `GUI.skin.box`）。
  - `ShadowLabel(rect,text,style)` `:3616`：这套 Unity 的 `GUIStyle` 没有 shadow，用**两次 Label** 模拟 1px 黑色阴影（`alpha 0.7`）。
  - **`DrawTip(rect, text, fontSize, color?)` `:3643`** = `DrawTipBase` + 居中 wordWrap label + `ShadowLabel`。
  - **`DrawTipBase(rect, hover)` `:3659`**：`GUI.color = hover? GoldBright : Gold` 铺满 + 内缩 1px 的 `PanelBg` 深底 ⇒ **"金边 + 深底"就是本 mod 的提示风格**。
  - `DrawButton` `:3671`（同底色，hover 高亮 `GoldBright`）。
  - 四格等待面板素材 API `:3702-3727`（`SlotsStrip/SlotSourceRect/ScaleSource`）——本功能不用。
- 历史裁定：`PROGRESS.md:6603-6610` 记录"玩家可见提示**全部脱离白底 `GUI.skin.box`**，统一换皮"（Steam 通知、断线横幅、救援提示、重连横幅、检查点横幅、前厅/Boss/电梯/共享集合提示、倒地头顶框都是这套）。⇒ 新增面板**必须**走 `UiSkin`，否则等于回退到被判过的那套朴素外观。

### 1.2 缩放与坐标（`src/EtgMultiplayerHud.cs`）
- `HudScale()` `:73-81`：`Mathf.Clamp(Screen.height / 1080f, 1f, 2.25f)`（**只放大不缩小**，≤1080p 保持原样）；字号变化时置空 `teamNameStyle` 强制重建。
- `HudOrigin()` `:13-19`：取 `Camera.main.pixelRect` 左上（含信箱黑边补偿）。
- `WorldToHud(camera, world, out hud)` `:30-36`：世界点 → GUI 点（处理 letterbox）。
- 既有提示的尺寸惯例（**照抄这组做法**）：
  - 世界锚定小条：`src/EtgMultiplayerFoyerGate.cs:101-116`（`DrawAssemblyHint`：`240×24×scale`、边距 `8/16/32`、y 偏移 `-50`、字号 `12`、`Mathf.Clamp` 到屏内）。
  - `src/EtgMultiplayerExits.cs:258-265`（电梯 `112×22`，字号 `11`）。
  - 屏幕底部居中大字：`src/EtgMultiplayerNames.cs:336-342`（`460×28`、距底 `130`、字号 `14`）。
  - 倒地头顶框：`src/EtgMultiplayerLifecycle.cs:1068-1076`（`96×22`、字号 `12`）。
  - 顶部横幅：`src/EtgMultiplayerSteamBridge.cs:708-716`（`460×66`、`top = Screen.height*0.14`）。

### 1.3 左侧已被占用的屏幕区域（决定面板放哪）
- **队伍血条 HUD**（`src/EtgMultiplayerHud.cs:99-138`）：`x = origin.x + (12..138)*scale`、`y` 从 `origin.y + 108*scale` 起，每人两行（名字 `19*scale` + 血条步进 `23*scale`）⇒ **4 人时占到 `origin.y + 276*scale`**；它**没有外框**，只有文字/血条/护甲点。
- 顶部横幅从"四格等待面板下沿 + 12"起避让（`PROGRESS.md:6606-6610`）；四格等待面板本身是 **dfGUI 控件、只在菜单/大厅窗口内**（`src/EtgMultiplayerLobbyPanel.cs:190-202`，`py = 104 + ...`）⇒ **联机中左上真正的占用只有 §1.3 那一段队伍血条**。
- 结算页是**全屏遮罩**（`src/EtgMultiplayerScoreboard.cs:3108-3121`：先铺不透明底再居中面板）⇒ 结算期间**不要**再叠任何 HUD（与既有各提示的门一致）。
- 调试面板 `panelOpen` 时 `OnGUI` 直接 `return` 之前会画各提示（`src/EtgMultiplayerMod.cs:5113-5124`），窗口本身在 `(12,12)`（`:5127`）⇒ 我们的面板在 `panelOpen` 时**必须跳过**（否则与调试窗口重叠）。

### 1.4 接入点（精确到行）
- **绘制**：`src/EtgMultiplayerMod.cs:5112` `private void OnGUI()`，现有调用链 `:5114-5125`：
  `DrawTeamVitals / DrawExitGateHint / DrawFoyerGateHint / DrawBossAssemblyHint / DrawPickupSharingHint / DrawCoopLife / DrawRescueHints / DrawNotices / DrawSteamNotice / DrawSettlement / DrawRecoveryNotice / DrawHostCheckpointNotice`。
  ⇒ 新增 `DrawItemTips();` 放在 `DrawTeamVitals();`（`:5114`）之后、`DrawCoopLife();` 之前；函数内部自己判门（§2.5）。
- **每帧驱动（描边 + 选择）**：`src/EtgMultiplayerMod.cs:1123` `private void Update()`；尾段 `PhaseOther` 槽里已有 `TickPickupSharingInput();`（**`:1285`**）⇒ 在其后加 `TickItemTips(dt);`。该文件约定"每帧工作归入既有 Phase 槽，不新开 `Update`"（见 `:1258-1264` 的 D27 注释）。
- **语言/文案惯例**：`src/EtgMultiplayerMenu.cs:105-109` `MenuText(english, chinese)` **永远返回中文**（注释明写"All mod UI prompts are Chinese regardless of the game language"）⇒ 面板的**标签词**（"品质/风格/类型"）遵循该惯例走中文；**内容词**（物品名/风格名/描述）来自游戏字符串表（可能是英文），可被我们的 JSON 覆盖（§3、§4）。
- **就近判定的既有实现（直接复用）**：`src/EtgMultiplayerSharing.cs:12` `PickupShareRadius = 2.5f`；`:36-58` `NearestPrivatePickup()`（遍历 `netPickupsById.Values`、`entry.position.GetAbsoluteRoom() != player.CurrentRoom` 过滤、`sqrMagnitude` 取最近、平局按 `netId`）；`:85-95` `PickupShareInReach`（格坐标 + 同房间双校验）；门 `:26-34` `CanUsePickupSharing()`（会话中、未暂停、非 Boss 开场、非检查点冻结、非结算、面板未开、未倒地、输入未被接管）。

---

## 2. 高亮实现方案

### 2.1 描边 API 与判据（**必须照抄原生参数**）
- 存在判据：**`SpriteOutlineManager.HasOutline(sprite)`**（`decompiled/SpriteOutlineManager.cs:35-46`；`AddOutlineToSprite` 内部判的也是它）。
  ⚠️ **禁止**用 `GetOutlineSprites(...).Length` 当判据：无描边时它返回的不是空数组而是 `new T[4]`（全 null，`:104-124`；只有 `Find("BraveOutlineSprite")` 命中才 `return new T[1]`）。本仓已被这个坑咬过两次，教训写在 `src/EtgMultiplayerEnemyVisuals.cs:119-133` 与 `:509-517`。
- 结构：NORMAL 型 = 在目标 sprite 下挂**一个子物体 `BraveOutlineSprite`**（`:140-172`），材质 `ShaderCache.Acquire("Brave/Internal/SinglePassOutline")`，**颜色写进 `material.SetColor("_OverrideColor", outlineColor)`（`:166`）**，亮度阈值 `_LuminanceCutoff`。
  - 也有 4 张 cardinal 的 `OutlineSprite0..3` 变体（`m_outlineNames` `:11`，`HandleSingleOutlineAddition` `:180-215`：EEVEE/Scaled 用；`AddOutlineToSprite` 的 EEVEE 分支 `:309-322`）。
  - `RemoveOutlineFromSprite(sprite, deparent=false)` `:411-448`：先退订 `SpriteChanged`，销毁 `IsBraveOutlineSprite` 子物体；没有时按 `OutlineSprite0..3` 顺序 `break` 销毁。
  - `ToggleOutlineRenderers(sprite, bool)` `:399-410`：遍历该 sprite 的全部子 sprite，`IsOutlineSprite` 的设 `renderer.enabled`。
  - 调试开关 `DISABLE_OUTLINES`：`Add*` 会**直接 return**（`:298`、`:335`、`:278`）⇒ 我们的改动也要尊重它（否则在关掉描边的调试配置里只有我们会去改材质）。
- 原生参数（照抄）：
  | 物体 | 静息描边 | 高亮描边 |
  |---|---|---|
  | `Gun`（掉落枪） | `Color.black, z=0.1f, lum=0.05f`（`Gun.cs:2557`、`:2693`、`:5562`） | `Color.white, z=0.1f`（`:5552`） |
  | `PassiveItem` | `Color.black, 0.1f`（`:94`、`:140`、`:203`） | `Color.white, 0.1f`（`:184`） |
  | `PlayerItem`（主动道具） | `Color.black, 0.1f`（`:201`） | `Color.white, 0.1f`（`:612`）；`SilencerItem` 例外不加（`:610-613`） |
  | `AmmoPickup` | `Color.black, 0.1f`（`:50`、`:194`） | `Color.white, 0.1f`（`:184`） |
  | `HealthPickup` | `Color.black, 0.1f` | `Color.white, 0.1f`（`:257-262`） |
  本仓远程队友描边用的就是这组原生参数（`src/EtgMultiplayerOutlines.cs:56-67` `NativeOutlineZOffset = 0.1f`、`NativeOutlineLuminanceCutoff = 0f`，创建点 `:125-126`）。

### 2.2 靠近判定（复用哪条既有检测）
- **主路径：复用 `NearestPrivatePickup()` 的写法，放宽过滤**。在 `src/EtgMultiplayerItemTips.cs` 新增：
  ```csharp
  // 与 src/EtgMultiplayerSharing.cs:36-58 同构：同房间 + sqrMagnitude 最近 + 平局按 netId。
  // 差别：不要求 entry.owner == participantId（别人掉的、已共享的也要出面板），
  //      但仍然跳过 entry.claimed（已被捡走的）与 pickup == null / 未激活的。
  private NetPickup NearestInfoPickup()   // 返回 null ⇒ 不画面板、不动描边
  ```
  半径：默认沿用 `PickupShareRadius = 2.5f`（`src/EtgMultiplayerSharing.cs:12`），由 cfg `ItemTips.Radius` 覆盖，**下界 clamp 到 1.5f**（理由见 §2.3 冲突分析）。
  位置基准：本地玩家用 `player.specRigidbody.GetUnitCenter(ColliderType.HitBox)`（与 `:38-39` 一致），掉落物用 `entry.position`（联机同步过的落点）——**与"共享键提示"用同一个距离语义**，玩家不会觉得两套提示的距离不一样。
- **补充路径（原生掉落物已在 `netPickupsById` 之外的情况）**：`StaticReferenceManager.AllDebris`（`decompiled/StaticReferenceManager.cs:12`，`DebrisObject.IsPickupObject` `decompiled/DebrisObject.cs:213`，判定在 `:269-271`；同文件 `:700-715` 就是原生自己遍历它做"掉落物互相推开"）⇒ 若实机发现某些掉落物不在 `netPickupsById`（例如非共享的原生掉落），扫描时把两张表合并（`AllDebris` 里 `GetComponentInChildren<PickupObject>()`，本仓既有写法 `src/EtgMultiplayerPickups.cs:767`）。
- **不作为主路径**：`RoomHandler.GetNearbyInteractables(position, maxDistance)`（`decompiled/Dungeonator/RoomHandler.cs:3868-3879`）只覆盖"已 `RegisterInteractable` 到房间"的 `IPlayerInteractable`（注册表 `:211/494`，`RegisterInteractable` `:1808`，静态兜底表 `unassignedInteractableObjects` `:219`）——mod 复制体只在共享时被注册（`src/EtgMultiplayerSharing.cs:124-138`）⇒ 不可靠。可作**兜底**：`GetNearestInteractable` 的当前目标若在我们的半径内且没被上面选中，也纳入候选。

### 2.3 描边驱动（**只改色、不删不加**，这是不冲突的核心）
在 `TickItemTips(dt)` 里：
```
target = NearestInfoPickup()
if (target == null)            -> RestoreOutlines()   // 把上一次改过的还回去，然后清状态
else if (target.netId != last) -> RestoreOutlines(); ApplyOutline(target.pickup)  // 切换目标：先还原旧的
else                           -> ReassertOutline(target)   // 同一目标：幂等重写（原生可能刚 Remove+Add 过）
```
- `ApplyOutline(pickup)`：
  1. `sprite = pickup.sprite`；`if (Dungeon.debugSettings.DISABLE_OUTLINES) return;`（同 `:298` 语义）。
  2. `if (SpriteOutlineManager.HasOutline(sprite))`：
     - 取现有描边子物体：`sprite.transform.Find("BraveOutlineSprite")`（本仓既有 `src/EtgMultiplayerOutlines.cs:153` `FindOutlineChild`；也可用 `SpriteOutlineManager.GetOutlineMaterial(sprite)` `:48-67`，但它对 4 张 cardinal 变体返回的是第一张）。
     - `before = material.GetColor("_OverrideColor")`（缓存到 `tipsOutline` 状态里，**只在进入目标的那一帧取一次**）；
     - `material.SetColor("_OverrideColor", Color.white)`；`sprite.UpdateZDepth()`（原生在 `AddOutlineToSprite` 末尾也做，`:325`/`:345`）；
     - 记 `created=false`。
  3. `else`（**原生没有描边** ⇒ 复制体/被冻结的物体，见 §2.4）：
     - `SpriteOutlineManager.AddOutlineToSprite(sprite, Color.white, 0.1f)`（原生高亮参数）；
     - 记 `created=true` + `material` 引用，用于"只销毁自己建的那一条"。
- `RestoreOutlines()`：
  - `created == true` 且**当前** `HasOutline(sprite)` 且当前子物体就是当时那条（材质引用相同）⇒ `RemoveOutlineFromSprite(sprite, deparent:false)` + `Destroy(material)`（与 `src/EtgMultiplayerOutlines.cs:187-215` 完全同纪律）。
  - `created == false` ⇒ 只 `material.SetColor("_OverrideColor", before)`；若此刻 `!HasOutline(sprite)`（别人已经删了）则**什么都不做**（不重建、不报错）。
  - 状态清空（`last = 0`）。
- 计数器（**有界、按常驻规则不用"日志行出现与否"当结论**）：`itemTipsOutlineApplied / Recolored / Created / Restored / Skipped / Missing`，以及一个窗口行（间隔打印）`itemtips outline: last=<id> state=<recolored|created|none> peakScan=<n>`。
- 每帧成本：一次字典遍历（`netPickupsById.Values`，无分配，与 `:44` 同）+ 命中时 1 次 `SetColor`；**面板文本只在 `netId` 变化（或 JSON 重载）时重建并缓存**（`NEVER avoidably allocate per frame`）。

### 2.4 为什么"原生已经有了"我们还要自己做（覆盖缺口）
- 原生 `OnEnteredRange` 都有前置条件 **`RoomHandler.unassignedInteractableObjects.Contains(this)`**（`Gun.cs:5549`、`PassiveItem.cs:181`、`PlayerItem.cs:607`），并且只对 `PlayerController` 每帧选中的**唯一一个最近目标**生效（`PlayerController.cs:8296-8335`）。
- mod 侧的掉落物有两种来源：`LootEngine.SpawnItem(...)`（`src/EtgMultiplayerPickups.cs:763`）与 `Gun.DropGun`（`:760`）；共享时才把 interactable 注册进房间（`src/EtgMultiplayerSharing.cs:124-138`）。复制体还会被冻结（本仓 `src/EtgMultiplayerOutlines.cs:501-517` 记录过"组件在 Start 之前被禁用 ⇒ 原生 Start 建的描边不存在"这一类不对称）⇒ **复制体可能既没有描边、也不会被原生 `OnEnteredRange` 点亮**。
  ⇒ §2.3 第 3 步（`HasOutline == false` 时自建）与"我们自己的 2.5f 窗口"正好补这两个缺口。**这是本功能对"白色高亮"唯一的真实增量**（原生那 1f 窗口即使生效也不够"靠近就有反应"的观感）。

### 2.5 门（何时不出面板/不动描边）
复用 `CanUsePickupSharing()` 的同等条件（`src/EtgMultiplayerSharing.cs:26-34`）＋补充：`!panelOpen`、`!settlementPending && !settlementFinalized`（结算全屏遮罩，`src/EtgMultiplayerScoreboard.cs:3108-3121`）、`Foyer.DoMainMenu == false`、`GameManager.Instance.IsLoadingLevel == false`、非 Boss 开场 `GameManager.IsBossIntro`。
离屏/不可见时不画：面板用 `HudOrigin()` 定位（避免画到信箱黑边里，`src/EtgMultiplayerHud.cs:13-19`）。

### 2.6 冲突分析（"为什么不会与既有双子手描边/玩家描边互相干扰"）
1. **对象隔离（结构事实）**：描边是"目标 sprite 的**子物体**"，`SpriteOutlineManager` 没有任何全局注册表，只有每个 sprite 自己的 `SpriteChanged` 订阅（`:150-152`、`:325`、`:345`）。
   玩家/双子手描边加在**玩家身体与手 sprite** 上（`src/EtgMultiplayerOutlines.cs:94-127`、`src/EtgMultiplayerEnemyVisuals.cs:501-526`），本功能**只碰掉落物自己的 `PickupObject.sprite`**，两边对象集不相交。
2. **不动 Add/Remove 状态机（主路径）**：我们只 `SetColor("_OverrideColor")`。原生 `OnEnteredRange/OnExitRange` 是 `Remove + Add`（`Gun.cs:5549-5563`），会把材质换掉——但**双方写的是同一个属性**，我们每帧幂等重写（`ReassertOutline`）⇒ 无论谁最后写，结果只是"白"或"黑"，不会出现"描边消失/双描边/报错"。
3. **只销毁自己建的**：仅当掉落物**本来没有任何描边**时才 Add，并把这条件（材质引用）记进状态；退出时只有在"那条还在"时才删（否则跳过）⇒ 不可能删掉原生/别的 mod 加的东西（这与既有 `EnsureRemoteOutline/ReleaseRemoteOutline` 的纪律完全一致，`src/EtgMultiplayerOutlines.cs:94-127`、`:187-215`，它已有 `outlineForeignSkipped` 这个计数器先例 `:209`）。
4. **半径下界 1.5f 的理由（必须写进配置 clamp）**：原生窗口是 **1f**。如果我们的窗口比它**小**，玩家会走到"原生认为在白"而"我们已经还原成黑"的区间 ⇒ 站在物品上却看到黑边（视觉闪烁）。取 `≥1.5f`（默认 2.5f）保证**我们的窗口完全包含原生窗口**：原生在该区间必然已经 `OnExitRange` 并写回黑，我们的 `before`（进入时记录的黑）与之同值 ⇒ 无闪烁。
5. 额外保险：`ToggleOutlineRenderers` 本功能**不使用**（它按 sprite 遍历所有 `IsOutlineSprite` 子物体，语义过宽）。

---

## 3. 物品元数据来源

### 3.1 找到"面板要显示哪件"
见 §2.2。实体 → `PickupObject`（`PickupObject` 是抽象基类：`decompiled/PickupObject.cs:9`）。
分类（决定显示哪些行）：
- `Gun`（`decompiled/Gun.cs:9`，`Gun : PickupObject`）：名称 + Quality + Style + 描述。
- `PassiveItem`（`decompiled/PassiveItem.cs:6`）：名称 + Quality + 类型"被动道具" + 描述。
- `PlayerItem`（`decompiled/PlayerItem.cs:6`）：名称 + Quality + 类型"主动道具" + 描述（可选冷却：`Gun` 同族里 `CurrentActiveItemChargeAmount` `decompiled/Gun.cs:685`，主动道具在 `PlayerItem`）。
- `AmmoPickup/HealthPickup/CurrencyPickup`（`:4`/`:5`/…）：名称 + 描述（Quality/Style 无意义，按 §6.1 决定是否纳入）。

### 3.2 名称（**中文来源 = 游戏自己的物品字符串表**）
- 唯一入口：**`PickupObject.EncounterNameOrDisplayName`**（`decompiled/PickupObject.cs:97-108`）：有 `EncounterTrackable` 就走 `GetModifiedDisplayName()`，否则回退 `itemName`。
- `EncounterTrackable.GetModifiedDisplayName()`（`decompiled/EncounterTrackable.cs:296-330`）：额外处理诅咒前缀 `#CURSED_NAMEMOD`、`-1` 枪、Gunderfury `Lv`——**正好是我们想要的"和游戏一致的显示名"**。
- 再往下：`EncounterTrackable.journalData`（公开属性，`:119-146`，含 proxy 处理）→ `JournalEntry.GetPrimaryDisplayName()`（`decompiled/JournalEntry.cs:168-188`）→ **`StringTableManager.GetItemsString(key, 0)`**。
- 语言：`StringTableManager.CurrentLanguage => GameManager.Options.CurrentLanguage`（`decompiled/StringTableManager.cs:207-211`）、`GetItemsString` `:437`、`SetNewLanguage` `:675` ⇒ **中文与否取决于玩家语言设置**（本 mod 其它 UI 硬编码中文，`src/EtgMultiplayerMenu.cs:105-109`）。
- 常量（代码里写死的小工具名等）：`EncounterDatabase.GetEntry(guid)`（`decompiled/EncounterDatabase.cs:43-51`）**是按 guid 不是 pickupId** ⇒ **不要用它**做 id→元数据查表；我们直接访问手上的活体对象即可。

### 3.3 Quality
- 字段：`decompiled/PickupObject.cs:28 public ItemQuality quality;`；枚举 `:11-20`：
  `EXCLUDED=-100, SPECIAL=-50, COMMON=0, D=1, C=2, B=3, A=4, S=5`。
- **游戏没有品质的本地化文案**：全仓 `grep "QUALITY_"` 零命中；`CachedChestData.cs:71` 那处只是 `chestQuality.ToString()` 的缓存键（也不是 UI 文案）。
  ⇒ 品质文案**由我们的 JSON 提供**（`D/C/B/A/S/COMMON/SPECIAL/EXCLUDED`），这也正是"文本独立成 json"的第一个实际收益（§4.2）。
- 品质颜色：JSON 里给（可选），默认沿用 `UiSkin.Gold`。

### 3.4 Style（射击风格）
- 取：`Gun.DefaultModule`（`decompiled/Gun.cs:689`）→ `ProjectileModule.shootStyle`，枚举 `decompiled/ProjectileModule.cs:8-15`：
  `SemiAutomatic / Automatic / Beam / Charged / Burst`。
- **原生已有对应实现可以照抄**：`EncounterDatabaseEntry.GetShootStyleString`（`decompiled/EncounterDatabaseEntry.cs:102-112`）把枚举映射到
  `StringTableManager.GetItemsString("#SHOOTSTYLE_AUTOMATIC" / "#SHOOTSTYLE_BEAM" / "#SHOOTSTYLE_BURST" / "#SHOOTSTYLE_CHARGE" / "#SHOOTSTYLE_SEMIAUTOMATIC")`；该字段的填法在同一文件 `:126`：`shootStyleInt = (int)gun.DefaultModule.shootStyle`。
  ⇒ 我们**照抄这 5 个 key** 直接走 `StringTableManager.GetItemsString`（中文由游戏本地化给，参考图里的"半自动的"就是这个 `#SHOOTSTYLE_SEMIAUTOMATIC`）。
  方法本身是 `private`（`:102`）⇒ 不反射调用，复制 5 行 switch（这比反射稳，也符合本文件"按原生行为照抄"的惯例）。
- 非枪械：不显示 Style 行。
- ⚠️ 分层枪（`Volley.ModulesAreTiers`）取哪个 module 未确认 ⇒ §7.2。

### 3.5 描述
- **短描述（参考图最后一行"猎人的初始枪"就是它）**：`JournalEntry.GetNotificationPanelDescription()`（`decompiled/JournalEntry.cs:190-206`）——含 `#PIGITEM*`/`#BRACELETRED_*`/`#JUNK_*` 的变体处理（和游戏通知面板完全一致）。
- **长描述（Ammonomicon 全文）**：`JournalEntry.GetAmmonomiconFullEntry(isInfiniteAmmoGun, doesntDamageSecretWalls)`（`:72`）／入口封装 `EncounterDatabaseEntry.GetModifiedLongDescription()`（`decompiled/EncounterDatabaseEntry.cs:57-60`）。默认不用（会长到遮屏），留给 §6.3 裁定。
- ⚠️ 描述里可能含游戏富文本标记（本仓 `decompiled/JournalEntry.cs:160-167` 就有 `[sprite "..."]` 形式的段子）⇒ 显示前做一次轻量清洗（§7.5）。

### 3.6 面板内容（默认布局，全部 `× HudScale()`）
```
┌──────────────────────────────┐  ← UiSkin.DrawTipBase（金边 1px + PanelBg 深底）
│ 十字弩            [D]        │  ← 名称：Ink 色/SemiBold；品质角标：GoldBright
│ 品质 D  风格 半自动的        │  ← 标签词来自 JSON.labels（中文）；值来自 §3.3/§3.4
│ 猎人的初始枪                 │  ← 短描述（wordWrap，最多 2 行，超出省略）
│ 掉落物 · 队友掉落（F 共享）   │  ← 可选一行小字（§6.9；`cfgShareKey` 提示与 §2.2 半径同源）
└──────────────────────────────┘
```
- 位置：**左边缘垂直居中**（参考图那样），`x = HudOrigin().x + 8*scale`，`y = clamp(origin.y + (Screen.height - origin.y*2 - H)*0.5, 队伍血条下沿 + 8*scale, 屏底 - 8*scale)`；宽度 `W = 240*scale`（可 cfg 覆盖），高度按行数算并 clamp（`H ≤ min(0.4*Screen.height, …)`）。
- 断言（§5）：与队伍血条矩形（`origin.x+12*scale .. +138*scale` × `origin.y+108*scale .. +276*scale`）**无交集**。

---

## 4. JSON 方案

### 4.1 路径与装载
- 运行期路径：`Path.Combine(Paths.ConfigPath, "EtgMultiplayerItemTips", "itemtips.json")`——与既有 `EtgMultiplayerRecovery` 目录同惯例（`src/EtgMultiplayerReconnect.cs:52` `Path.Combine(Paths.ConfigPath, "EtgMultiplayerRecovery")`，`using BepInEx;` 在 `:5`）。
- CLI 覆盖：`-etgm-itemtips-file <path>`，照抄既有 `-etgm-recovery-dir` 的解析（`src/EtgMultiplayerReconnect.cs:53-56`：`Environment.GetCommandLineArgs()` 顺序扫描 + `Path.GetFullPath`）。**夹具用例走这条，不污染用户配置。**
- 首次运行：文件不存在 ⇒ 写出**内嵌默认模板**（源码常量字符串，与 `UiSkin` 把素材做成 base64 内嵌同思路、零 IO 也能工作，`src/EtgMultiplayerUiSkin.cs:5-9`），日志一条 `itemtips: wrote default template path=… entries=N`（成功路径只打一次，用计数器防刷屏）。
- 装载时机：`sessionStarted` 后首个 tick 懒加载一次 + 文件 mtime 变化时重载（**热重载**，方便用户改文案后不重启游戏也能见效；若实现代价高则退化为"开局装载一次"，见 §6 裁定）。

### 4.2 解析器与编码
- 解析：**`UnityEngine.JsonUtility`**（UnityEngine 自带，**零新依赖**）。已核实仓内 `src/` 目前**没有任何 JSON 读取代码**（`grep JsonUtility src/` 零命中），且 `Enter the Gungeon_Data/Managed` 与 `BepInEx/core` 里**没有 Newtonsoft.Json**（只有 `0Harmony/BepInEx/Mono.Cecil/MonoMod` 一族）⇒ 用 `JsonUtility` 是当下唯一不需要引入 DLL 的选择。
- `JsonUtility` 的硬限制：**不支持 `Dictionary`/`map`**、只吃 `[Serializable]` 的类/数组 ⇒ 表格写成"固定字段名的对象"（§4.3），**这是刻意的**，不要用 `{"15":{...}}` 这种 id→对象的写法。
- 编码：**UTF-8 无 BOM**（仓内既有 JSON 就是无 BOM：`multiplayer_mod/codegraph.json` 前三字节 `7B 0A 20`＝`{\n `；`build/candidates/*.json` 同）；Markdown 同样无 BOM（`local/*.md` 实测）。读用 `File.ReadAllText(path)`（.NET 默认 UTF8 探测，有无 BOM 都能读）；**写回统一 `new UTF8Encoding(false)`**。
  ⚠️ 不要用 PowerShell 重定向生成该文件（本仓对 `.ps1` 的 CRLF+BOM 极敏感；JSON 这边要求恰好相反）。

### 4.3 字段结构（示例，可直接作为默认模板）
```json
{
  "version": 1,
  "labels": { "quality": "品质", "style": "风格", "type": "类型", "dropped": "掉落物" },
  "qualityText": { "EXCLUDED": "特殊", "SPECIAL": "特殊", "COMMON": "普通", "D": "D", "C": "C", "B": "B", "A": "A", "S": "S" },
  "qualityColor": { "D": "#E8E8E8", "C": "#59C15B", "B": "#4FA8E8", "A": "#C06FD8", "S": "#F0B429" },
  "styleText": { "SemiAutomatic": "半自动的", "Automatic": "全自动的", "Beam": "光束", "Charged": "蓄力", "Burst": "点射" },
  "typeText": { "gun": "枪械", "active": "主动道具", "passive": "被动道具", "ammo": "弹药", "health": "生命", "currency": "货币", "other": "物品" },
  "items": [
    { "id": 15, "name": "十字弩", "quality": "D", "style": "半自动的", "type": "枪械",
      "desc": "猎人的初始枪", "color": "#C9A05A" }
  ],
  "itemsByName": [
    { "match": "Crossbow", "name": "十字弩", "desc": "猎人的初始枪" }
  ]
}
```
- 主键 `items[].id` = **`PickupObject.PickupObjectId`**（`decompiled/PickupObject.cs:26`）——与 `PickupObjectDatabase.GetById` 同键（本仓既有用法：`src/EtgMultiplayerWorldLoot.cs:74`、`src/EtgMultiplayerPickups.cs:739`）。
- `itemsByName[].match` 是**英文原名/贴图名兜底**（应对不同游戏版本的 id 漂移），匹配串取 `itemName`（`PickupObject.cs:65`）与 `JournalEntry.PrimaryDisplayName` 的原始 key。
- 覆盖优先级：`items(id)` > `itemsByName(match)` > 游戏字符串表；表类字段（`styleText/typeText/qualityText/labels/qualityColor`）**对所有条目生效**（即使 `items` 里没写这一项）⇒ "只改 JSON 就能统一文案风格"。
- 颜色用 `#RRGGBB`，**装载时一次性 `ColorUtility.TryParseHtmlString` 并缓存**（绝不每帧解析）。

### 4.4 缺失回退（逐字段）
| 字段 | 拿不到时的回退 | 依据 |
|---|---|---|
| `name` | `PickupObject.EncounterNameOrDisplayName` | `PickupObject.cs:97-108` |
| `quality` | 枚举名（`D/C/B/A/S/COMMON/SPECIAL/EXCLUDED`）；`qualityText` 也没有 ⇒ 直接显示枚举名 | `PickupObject.cs:28` |
| `style` | 原生 `#SHOOTSTYLE_*` 本地化串 | `EncounterDatabaseEntry.cs:102-112` |
| `type` | 由 C# 类型判定（`Gun/PassiveItem/PlayerItem/…`），无中文时显示 `other` | `PickupObject.cs:9` 子类 |
| `desc` | `JournalEntry.GetNotificationPanelDescription()` | `JournalEntry.cs:190-206` |
| 整份文件缺失/解析失败 | **内嵌默认模板**，日志 `itemtips: parse failed … using builtin defaults`（有界计数 `itemTipsLoadFailures`），**面板照画、不崩** | — |

### 4.5 "改文本免重编译"的验证方式（本轮不跑，写清步骤）
1. 启动一局 → 确认 `BepInEx/config/EtgMultiplayerItemTips/itemtips.json` 被创建，日志 `itemtips: wrote default template path=… entries=N`。
2. 把 `items[0].desc` 改成任意串（如 `测试文案-1`），**不重编译**，回到游戏（若实现了 mtime 热重载则无需重开；否则重开一局）→ 面板该行变成新文案（截图留证），日志 `itemtips: loaded path=… items=1`。
3. 故意写坏 JSON（删一个 `}`）→ 面板退回内嵌默认文案**且不崩**、日志给出 `parse failed`（这就是"能红"的反例之一）。
4. 用 `-etgm-itemtips-file <fixture>.json` 指向另一份文件 → 面板文案随之改变（夹具用例走这条）。
5. 边界：`labels` 整段缺失、`items` 为空数组、`id` 写成字符串 `"15"`（`JsonUtility` 会取默认 0 ⇒ 该条不命中；**要在计划/文档里写明 id 必须是数字**）。

### 4.6 cfg 与 JSON 的分工（避免两套都改）
- **行为**走 `Config.Bind`（`src/EtgMultiplayerMod.cs:731-772` 区块，例如 `Config.Bind("ItemTips","Enabled",true)`、`"Radius"`、`"ShowQuality"`、`"ShowStyle"`、`"ShowLongDescription"`、`"PanelWidth"`）——沿用既有 `("UI"/"Gameplay"/"Debug", key, default, desc)` 风格。
- **文案**走 JSON。⇒ "改文本不用动 cfg、改行为不用动 JSON"。
- ⚠️ 新增 cfg 字段会影响以反射读 cfg 的既有用例（`tests/FourPlayerMenuScenario.cs:442-443` 反射取 `cfgShareKey`）⇒ 实施后要复核该用例（本轮不改 `tests/`）。

---

## 5. 验收方式

### 5.1 三层判据
**L1 单进程视觉夹具（受控分辨率 + 引擎帧缓冲截图）**
- 沿用既有夹具的 CLI/结构：`tests/P527VisualHarness.cs:7-15`（`-etgm-p527-visual / -out / -window / -hold / -frames / -foyer-hint / -exit-hint / -kill / -settle`）、解析在 `:48-84`、窗口设置在 `:59-77`（菜单就绪后 `Screen.SetResolution(W,H,false)`）、截图在 `:193-197`（`ScreenCapture.CaptureScreenshot(path, 1)` ⇒ PNG 尺寸＝真实渲染分辨率，**不受桌面裁切**）。
- 加一个同构 stage（`-etgm-itemtips`）：在前厅或一层用 `PickupObjectDatabase.GetById(...)` + `LootEngine.SpawnItem(...)`（同 `src/EtgMultiplayerPickups.cs:763` 的本地生成路径）放一把枪 + 一件被动道具，再把玩家走到 2.5f 内。
- 期望：截图出现**左侧面板**（金边+深底+四行文本）+ 掉落物**白色描边**；走开后（>2.5f）面板消失、描边回到静息黑。

**L2 三档像素测量（照 P5-27 方法；方法学见常驻规则 R8）**
- 三档：`1920×1080`(scale 1.0000)、`1280×1440`(1.3333)、`3840×2160`(2.0000)。
- 判据（每项都要**逐像素**吻合，不是"看着差不多"）：
  1. 面板金色边框的**连通域包围盒**（连通域含 1px 膨胀，测量值要减 2px 还原）宽高 ≈ `基准 × clamp(Screen.height/1080, 1, 2.25)`；基准 = 面板 `240×H`（H 由行数定，1080p 四行取 `104`）、`x=8`、字号 `12`、行距 `18`（首次跑完后用 1080p 截图**定标**并写进台账）。
  2. **不越界**：`x ≥ origin.x`、`xMax ≤ Screen.width`、`y ≥ origin.y`、`yMax ≤ Screen.height`（用 `HudOrigin()`，避免信箱黑边，`src/EtgMultiplayerHud.cs:13-19`）。
  3. **不遮挡**：与队伍血条矩形（`origin.x+(12..138)*scale` × `origin.y+(108..276)*scale`，`src/EtgMultiplayerHud.cs:99-138`）无交集；像素判据 = 血条红色像素数在面板出现前后**完全一致**。
  4. 描边正确性（图像判据）：掉落物像素外圈出现**白色连通域**，其厚度 ≥1px 且**不发生位移**（描边与本体对齐，不能像早期 `z=0` 那样互相覆盖——那条教训见 `src/EtgMultiplayerOutlines.cs:56-63`）。

**L3 四端实跑（常驻规则 R1/R3）**
- 场景：`tests/run_four_player.ps1 -Scenario pickups`（现成场景 `tests/FourPlayerPickupsScenario.cs`，`:96` 已有 `SetResolution`）。
- 随机时刻四窗口截图：`tests/capture_four_windows.ps1 -Count N -MinSeconds a -MaxSeconds b -Prefix itemtips`（**抓前先确认游戏窗口未被前台遮挡、抓完先判读一张**，R1 的三坑）；核对四画面一致性、每端**只**显示自己玩家附近那件的面板（本地显示）。
- 帧时：读 runner 默认输出的 `STUTTER role=… p95Ms=…` 与 `<run>/stutter-summary.csv`（R3：`p95>50ms` 告警、`>120ms` 失败）；本功能新增的每帧成本必须体现在 `itemtips` 窗口行（`peakScan`）里。
- 台账：目录 + `runId` 写进 `docs/execution-todo-2026-09-19.md` §0.5（本轮不写）。

### 5.2 "能红"反例设计（每条都必须让实现失败，否则判据不算数）
| # | 反例（故意做错） | 期望的失败现象 |
|---|---|---|
| R1 | 面板宽度基准临时改成 `Screen.width*0.9` | 2160p 下 `xMax > Screen.width`，越界判据红 |
| R2 | 故意漏 `HudScale()` 乘法 | 2160p 面板宽实测 240 而应为 480 ⇒ 比值 1.0 ≠ 2.0，测量判据红 |
| R3 | 面板 y 强设在 `origin.y + 120*scale` | 与队伍血条相交 ⇒ 血条红色像素数在面板出现后**变少**，遮挡判据红 |
| R4 | 删掉"离开时还原描边" | 走开后掉落物仍是白边（截图）+ `Restored < Recolored`（计数器不变量红） |
| R5 | 站在掉落物上（原生 ≤1f 高亮态）再走到 1.5f（我们的窗口内） | 白描边**不能**消失；`HasOutline` 恒 true、描边子物体数恒为 1（若把半径下界放宽到 <1f，这里会看到黑边闪烁 ⇒ 正是 §2.3 第 4 条的守卫） |
| R6 | JSON 写坏 | 面板退回内嵌默认文案且不崩；`itemTipsLoadFailures > 0` |
| R7 | `items[].id` 写成字符串 | 该条不生效（命中回退链）⇒ 文档与用例都要覆盖（防"改了 json 没反应"的误判） |

---

## 6. 需用户裁定项

1. **高亮/提示的对象范围**：只枪/主动/被动道具？还是含弹药/生命/货币（`AmmoPickup`/`HealthPickup`/`CurrencyPickup`）？要不要含**宝箱/商店/基座奖励**（`Chest`/`ShopItemController.cs:294`/`RewardPedestal.cs:479`——它们已有各自的价格/名称提示）？
   *默认建议*：装备三件（`Gun/PassiveItem/PlayerItem`）+ 弹药/生命/货币；宝箱/商店/基座**不做**。
2. **是否显示 Quality 与 Style 两行**：参考图有 ⇒ 建议都显示；Style 只对枪械显示。
3. **描述行**：只显示短描述（`GetNotificationPanelDescription`），还是允许"按住某键展开长描述"（`GetAmmonomiconFullEntry`）？多行会长到遮屏，需定 cap。
4. **高亮半径**：默认 `2.5f`（与共享键提示 `src/EtgMultiplayerSharing.cs:12` 一致），还是更大（4f）？**下界必须 ≥1.5f**（§2.3 第 4 条）。
5. **多人语义**：确认"**各自本地显示**"（每端只看到自己玩家附近的那件，零协议改动）。是否还要"队友附近的高亮对我不可见"以外的任何共享语义？（若有，就不再是纯本地 UI，需另开一轮。）
6. **非联机是否显示**：建议与 mod 其它 HUD 一致，仅 `sessionStarted` 时显示；若要单人可用需显式批准（会扩大"联机 mod"的既定范围）。
7. **品质配色**：用 JSON `qualityColor` 自定义（D 白/C 绿/B 蓝/A 紫/S 金），还是统一沿用 `UiSkin.Gold`？边框一律金色（`DrawTipBase`）。
8. **面板位置**：左侧垂直居中（参考图）vs 固定在队伍血条正下方？建议前者 + 保留"与血条无交集"的硬断言。
9. **是否显示"这是谁的掉落物/可按 F 共享"**：可结合 `NearestPrivatePickup` 与 `cfgShareKey` 的既有提示（`src/EtgMultiplayerSharing.cs:181-190`，现在画在掉落物头顶）；建议面板里加一行小字并允许 JSON 关闭。
10. **热重载**：改 JSON 后是否要求"无需重开游戏"生效？（实现成本更高，但体验好；影响 §4.1 的装载策略。）

---

## 7. 不确定项（实施前/实施中必须现场核实）

1. **原生白描边在 mod 复制体上是否生效**：`OnEnteredRange` 有 `unassignedInteractableObjects.Contains(this)` 前置（`Gun.cs:5549`、`PassiveItem.cs:181`、`PlayerItem.cs:607`；表在 `RoomHandler.cs:219/1804-1805`），mod 只在共享时注册（`src/EtgMultiplayerSharing.cs:124-138`）。
   ⇒ 需实机核对（把复制体摆在玩家 1f 内看是否变白）。**不确定**；我们的 `HasOutline == false` 自建分支正好兜住这个缺口（§2.4）。
2. **`Gun.DefaultModule` 对分层枪（`Volley.ModulesAreTiers`）返回哪一层**（`Gun.cs:689-720` 只读到开头）：若返回 tier0，Style 可能显示的是第一层风格；需要核对后决定是否改读 `singleModule`（`decompiled/AIShooter.cs:571-573` 用的是 `CurrentGun.singleModule.shootStyle`）。
3. **`quality` 是否被 mod 的复制体重掷改过**：`src/EtgMultiplayerWorldLoot.cs:100-123` 的 `RollRewardPickupId` 按质量选池；`ApplyPickupState` 是否覆盖 `quality` 未核对 ⇒ 面板显示的品质必须与**实物**一致（以实物字段为准即可，但要确认显示的是实物而非模板）。
4. **`StaticReferenceManager.AllDebris` 的存活期**：`:98` 有 `AllDebris.Clear()`（换层时），落地后的掉落物是否仍在表里（`onGround` 后应仍在，但不确认）⇒ 若发现被移出，扫描要改成 `netPickupsById` + `AllDebris` 合并；这会影响 §2.2 的主/辅路径权重。
5. **描述文本里的富文本标记集合**：`JournalEntry` 里有 `[sprite "..."]` 这类（`decompiled/JournalEntry.cs:160-167`），IMGUI label 会原样显示 ⇒ 需要一次清洗（正则），**具体标记集合需实机抽样**才能定死。
6. **中文语言下 `#SHOOTSTYLE_*` 是否真有译文**：取决于本机游戏语言与字符串表；若缺，走 `styleText` JSON 覆盖（默认模板已含中文）。
7. **`PickupObjectId` 的稳定性/范围**：`int PickupObject.PickupObjectId`（`:26`）与 `PickupObjectDatabase` 下标不一定一致 ⇒ 用 `PickupObjectDatabase.GetById` 反查验证（本仓既有用法 `src/EtgMultiplayerWorldLoot.cs:74`）。
8. **`SpriteOutlineManager.GetOutlineMaterial` 对 4 张 cardinal 变体只返回第一张**（`:48-67`）：若掉落物恰好是那类描边，"改色只改了 1/4"⇒ 实施时优先 `Find("BraveOutlineSprite")`（NORMAL，掉落物的实际形态），并在实机上确认复制体用的是哪种。
9. **`JsonUtility` 对本仓 Unity 版本的行为**（顶数组/嵌套 `[Serializable]` 类）：需要一次最小夹具自证（写→读回比对），再落到默认模板上；已确认 `Managed`/`BepInEx/core` 里没有 Newtonsoft（§4.2）。
10. **面板文本的每帧分配量**：缓存策略（§2.3 末）依赖"仅在 `netId` 变化时重建"；实施后要用既有 `PerfFrameItem`/workGovernor（`src/EtgMultiplayerMod.cs:1130-1133`、`:1293-1296`）核对 `PhaseOther` 没有新增尖峰（R3 的 p95 判据要一起看）。
