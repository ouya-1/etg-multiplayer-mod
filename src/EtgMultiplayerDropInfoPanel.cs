using System;
using System.Text;
using UnityEngine;

// 左侧"掉落物信息"卡（用户需求 2026-09-20 第②项；经用户三次更正后的最终语义）。
//
// 用户原话（最终）："地面有当前角色可见的装备，角色靠近后，对应装备描边高亮，并显示装备信息，
// 若地面有多个装备，则只显示最近的那一个（或者允许使用某个按键对附近装备进行显示切换）"；
// "目前左下角的角色身上装备显示，需要移除，这个一直显示太遮挡游戏画面了"。
//
// ⇒ **本文件只画"当前被描边的那一件"的单条信息卡**：
//   * **只在有目标时出现**；没有候选（附近没掉落物 / 走远 >2.5f / 被捡走）时**一个像素都不画**
//     （`SyncDropInfoRows` 得到空行集就直接返回，屏幕上只剩原生 HUD）。
//   * 目标由 `src/EtgMultiplayerPickupHighlight.cs` 的**唯一选择层**给出（自动=最近；按切换键
//     `PickupCycleKey`=在附近候选中轮换），因此"白描边围着哪件，这张卡就写哪件"是结构保证的。
//   * **没有任何"常驻角色装备面板"**：本文件不读 `inventory` / `CurrentGun` / `activeItems` /
//     `passiveItems`（那些代码路径已随上一版整体删除，日志 token 也从 `EQUIP-PANEL` 换成 `DROP-INFO`）。
//   * **不触碰原生 HUD**：本文件不引用 `GameUIRoot` / `MinimapUIController` / `GameUIHeartController` /
//     `HealthHaver` / 任何 dfGUI 控件或原生 HUD 字段（可 grep 复核），只画自己的 IMGUI 卡。
//
// 位置与避让（用户要求："血条 / 小地图 / 原生物品栏全部保持原样，你的卡别压在上面"）：
//   * 锚在**左侧**、`origin.y + 288*scale` 起（`HudOrigin()` 已处理信箱黑边）⇒ 在 mod 自己的队伍血条
//     HUD（`origin.x+12..138 × origin.y+108..276`，4 人，`src/EtgMultiplayerHud.cs:99-138`）**下方 12px**，
//     不压它。
//   * 卡片很轻：宽 264*scale，高 ≈ 110*scale（标题 + 单行 + 至多两条小字）⇒ 只占左边缘一小块，
//     既不到画面中部，也离原生"左下角物品栏/血条"（屏幕底部一带）与"右上角小地图"很远。
//   * 调试窗口固定在 `(12,12)`（与卡片同角）⇒ `panelOpen` 时整块跳过；结算页是全屏遮罩 ⇒ 同样跳过。
//   * 高度先按可用高度收，放不下就不画（rect 记 0）—— 宁可什么都不显示，也不越界、不压别的 UI。
//
// 风格来源（与 mod 既有提示同一套，不是朴素占位）：
//   * 底/边：`UiSkin.DrawTipBase(rect, hover)`（金边 1px + PanelBg 深底，`src/EtgMultiplayerUiSkin.cs:3659`）
//   * 文字：`UiSkin.ShadowLabel`（1px 黑阴影，`src/EtgMultiplayerUiSkin.cs:3618`）
//   * 尺寸：全部 × `HudScale()`（`src/EtgMultiplayerHud.cs:73-81`）
//   * 图标：从选中展示 sprite 的 collection/spriteId 复用 `ResolveCollectionIcon` 渲染，
//     只缓存当前资源对，不借结算页按 pickupId 保存的图标、不读外部图片
//   * 键位提示沿用既有提示措辞风格（"F 共享"那套，`src/EtgMultiplayerSharing.cs:186-190`）
//
// 元数据来源（前置研究 `local/itemtips-plan.md` §3 的结论，逐条复核过）：
//   * 名称：`PickupObject.EncounterNameOrDisplayName`（`decompiled/PickupObject.cs:97-108`，跟随游戏语言）
//   * 品质：`PickupObject.quality`（`:28`；枚举 `:11-20`）。游戏没有品质文案（全仓 `grep QUALITY_` 零命中）
//     ⇒ 词表来自 JSON（`qualityText`，第③项），内部回落链见 `src/EtgMultiplayerDropInfoText.cs`
//   * 风格（仅枪）：`Gun.DefaultModule.shootStyle`（`decompiled/Gun.cs:689-712`）→ JSON `styleText` 覆盖层，
//     没写则原生同组 key `#SHOOTSTYLE_*`（照抄 `decompiled/EncounterDatabaseEntry.cs:102-112`），
//     再没译文则内置中文
//   * **本文件自己的字**（标题/`品质`/`风格`/分隔符/切换键提示/省略号/归属小字）：全部来自 JSON，
//     装载 + 热更新 + 回落见 `src/EtgMultiplayerDropInfoText.cs`（用户需求第③项）
//   * 描述：`EncounterTrackable.journalData`（`decompiled/EncounterTrackable.cs:119-146`）→
//     `JournalEntry.GetNotificationPanelDescription()`（`decompiled/JournalEntry.cs:190-206`）
//   * 归属（次要行，可选）：`netPickupsByObject`（`src/EtgMultiplayerPickups.cs:87` 的**本地**反查表，
//     键 = `PickupObject.GetInstanceID()`）→ `NetPickup.owner/pendingShare`。**无网络读取**；
//     查不到（原生掉落物不在 mod 表里）就不画这一行。
//
// 残余 / 未覆盖：
//   * 文案走 JSON（`BepInEx/config/EtgMultiplayerDropInfo/dropinfo.json`，可由 `-etgm-dropinfo-file` 覆盖）；
//     改完存盘最迟 1s 生效（1Hz mtime 轮询），装载失败回落内置默认且不白屏 —— 见
//     `src/EtgMultiplayerDropInfoText.cs` 文件头。
//   * 卡片只写"选中那一件"：附近还有别的掉落物时**只有最近那件被描边、被写卡**（用户要求）；切换键的
//     提示行只在候选 ≥2 件时出现（只有一件时按键无事可做，就不提示）。
//   * 宝箱 / 商店货架商品 / 基座奖励（含 Boss 奖励台）不是 `DebrisObject`，天然不在候选里；货币
//     （`CurrencyPickup`）按描边那边的既定口径跳过（`PickupHighlightIncludeCurrency = false`）。
//   * 不做距离数值显示（距离只在 `DROP-INFO` 窗口行 `dist=` 里，供实跑判据用）。
//   * 归属行依赖 mod 自己的掉落物表：原生掉落物没有这一行。
//   * 卡片不跟随 `sessionStarted`（与描边一致）；若要像队伍血条那样只在会话内显示，改 `DropInfoPanelGate` 一处。
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // ---- 尺寸（全部 × HudScale()）--------------------------------------
        // 用户 2026-09-21 反馈（原话）："左下角的掉落物显示信息显示不完整（空白区域太多，有效区域太少，
        // 文本还被遮挡了一部分）"。两处根因：① 卡片宽度**写死 264**，内容短时右边留一大片空；
        // ② 字号 13/12/11/10/9 配行高 18/34/14/14/12 —— 行高小于字体自己的行高，小字被**裁掉下半截**。
        // ⇒ 宽度改为**按内容量出来**（钳制在 [min,max]），行高一律取样式的 `lineHeight`，
        //   品质从"右对齐贴到框边"改成**跟在名字下面、左对齐**。
        private const float DropInfoPanelMinWidth = 168f;
        private const float DropInfoPanelMaxWidth = 340f;
        private const float DropInfoPanelIconSize = 30f;
        private const float DropInfoPanelPad = 8f;
        private const float DropInfoPanelGap = 6f;          // 行间距；两个方框之间也用它
        private const float DropInfoPanelTopOffset = 288f;  // 量不到队伍血条时的回落锚点（见文件头）
        private const float DropInfoLogInterval = 10f;
        // 每次绘制最多解析 1 个新图标：卡片只有一行，绝不为了一个图标多付一次离屏渲染。
        private const int DropInfoIconResolvePerDraw = 1;

        private sealed class DropInfoRow
        {
            public int pickupId;
            public tk2dSpriteCollectionData collection;
            public int spriteId;
            public string name = "";
            public string quality = "";
            public Color qualityColor = Color.white;
            public string sub = "";      // 风格（仅枪）+ 短描述
            public string note = "";     // 归属/共享（拿不到就不画）
            public float distance;
            public float contentWidth;   // 上面几行的最大像素宽（量出来的，用来定卡片宽度）
        }

        private DropInfoRow dropInfoRow;
        private int dropInfoSignature = -1;
        private float dropInfoLayoutScale = -1f;
        private int dropInfoIconResolveBudget;
        private tk2dSpriteCollectionData dropInfoIconCollection;
        private int dropInfoIconSpriteId = -1;
        private SettlementIcon dropInfoCurrentIcon;
        private bool dropInfoIconResolved;
        private GUIStyle dropInfoTitleStyle, dropInfoNameStyle, dropInfoQualityStyle, dropInfoSubStyle,
            dropInfoHintStyle, dropInfoIconFallbackStyle;
        private float dropInfoHintWidth;
        private long dropInfoBuilds, dropInfoDraws, dropInfoIconMissing;
        private float dropInfoLogAt;
        private int dropInfoRectX, dropInfoRectY, dropInfoRectW, dropInfoRectH;
        private int dropInfoScreenW, dropInfoScreenH;
        private float dropInfoRectScale = 1f;
        private bool dropInfoVisible;
        private long dropInfoAppearLogs, dropInfoDisappearLogs;
        private const int DropInfoTransitionLogCap = 8;

        private void DrawDropInfoPanel()
        {
            float scale = HudScale();
            if (!DropInfoPanelGate())
            {
                ClearDropInfoIcon();
                dropInfoVisible = false;
                RecordDropInfoRect(0, 0, 0, 0, scale);   // rect=0,0,0x0 = 没画任何东西
                EmitDropInfoLine();
                return;
            }
            SyncDropInfoRow(scale);
            if (dropInfoRow == null)
            {
                ClearDropInfoIcon();
                // 附近没有可见掉落物 ⇒ 屏幕上不得出现任何本 mod 面板（用户要求"只剩原生 HUD"）。
                if (dropInfoVisible)
                {
                    dropInfoVisible = false;
                    if (dropInfoDisappearLogs < DropInfoTransitionLogCap)
                    {
                        dropInfoDisappearLogs++;
                        LogBoth("DROP-INFO off reason=no-candidate");
                    }
                }
                RecordDropInfoRect(0, 0, 0, 0, scale);
                EmitDropInfoLine();
                return;
            }
            dropInfoDraws++;

            Vector2 origin = HudOrigin();
            EnsureDropInfoStyles(scale);
            float x = origin.x + DropInfoPanelPad * scale;
            // 锚点：优先"队伍血条**量出来的**下沿 + 6"，量不到才回落写死偏移（用户 2026-09-21 报
            // "联机血条和原版血条重叠（没有做分辨率自适应）"——原生 HUD 自己按 `Pixelator` 的 tile scale
            // 缩放，与 `Screen.height/1080` 不是同一条曲线，所以两个方块都必须跟着**量到的**位置走）。
            float top = origin.y + DropInfoPanelTopOffset * scale;
            float teamBottom = TeamVitalsBottom();
            if (teamBottom > 0f) top = origin.y + teamBottom + DropInfoPanelGap * scale;
            float available = Screen.height - DropInfoPanelPad * scale - top;

            float lineHeight = DropInfoLineHeight(dropInfoTitleStyle);
            float nameHeight = DropInfoLineHeight(dropInfoNameStyle);
            float qualityHeight = DropInfoLineHeight(dropInfoQualityStyle);
            float subHeight = DropInfoLineHeight(dropInfoSubStyle);
            float hintHeight = DropInfoLineHeight(dropInfoHintStyle);
            float iconSize = DropInfoPanelIconSize * scale;
            float nameBlock = nameHeight + qualityHeight;
            float rowHeight = Mathf.Max(iconSize, nameBlock);
            // 提示行只在"确实有可切换的候选（≥2 件）"时占高度 —— 以前无论画不画都预留 12px，
            // 那正是用户看到的"空白区域太多"。
            bool showCycleHint = pickupHighlightCandidates.Count >= 2;
            string shareHint = DropInfoShareHintText();

            float textWidthMax = (DropInfoPanelMaxWidth - DropInfoPanelPad * 2f
                - DropInfoPanelIconSize - 4f) * scale;
            float contentWidth = dropInfoRow.contentWidth;
            if (showCycleHint) contentWidth = Mathf.Max(contentWidth, dropInfoHintWidth);
            if (shareHint.Length > 0) contentWidth = Mathf.Max(contentWidth, dropInfoShareWidth(shareHint));
            float width = Mathf.Clamp(contentWidth + DropInfoPanelIconSize * scale + 4f * scale
                + DropInfoPanelPad * 2f, DropInfoPanelMinWidth * scale, DropInfoPanelMaxWidth * scale);
            bool showNote = dropInfoRow.note.Length > 0 && shareHint.Length == 0;
            float height = DropInfoPanelPad * 2f * scale + lineHeight + rowHeight
                + (dropInfoRow.sub.Length > 0 ? subHeight + DropInfoPanelGap * scale : 0f)
                + (showNote ? subHeight + DropInfoPanelGap * scale : 0f)
                + (showCycleHint ? hintHeight + DropInfoPanelGap * scale : 0f);
            float shareBoxHeight = shareHint.Length > 0
                ? DropInfoPanelPad * 2f * scale + hintHeight : 0f;
            if (height + shareBoxHeight > available)
            {
                showCycleHint = false;                    // 屏幕太矮：先舍弃提示行
                height = DropInfoPanelPad * 2f * scale + lineHeight + rowHeight
                    + (dropInfoRow.sub.Length > 0 ? subHeight + DropInfoPanelGap * scale : 0f)
                    + (showNote ? subHeight + DropInfoPanelGap * scale : 0f);
            }
            if (height + shareBoxHeight > available)
            {
                shareHint = "";
                shareBoxHeight = 0f;
            }
            if (height > available)
            {
                ClearDropInfoIcon();
                RecordDropInfoRect(0, 0, 0, 0, scale);
                EmitDropInfoLine();
                return;
            }

            Rect panel = new Rect(x, top, width, height);
            RecordDropInfoRect(Mathf.RoundToInt(panel.x), Mathf.RoundToInt(panel.y),
                Mathf.RoundToInt(panel.width), Mathf.RoundToInt(panel.height), scale);

            UiSkin.DrawTipBase(panel, false);
            float cursor = panel.y + DropInfoPanelPad * scale;
            UiSkin.ShadowLabel(new Rect(panel.x + DropInfoPanelPad * scale, cursor,
                panel.width - DropInfoPanelPad * 2f, lineHeight), DropInfoTextTitle(), dropInfoTitleStyle);
            cursor += lineHeight;

            float textX = panel.x + DropInfoPanelPad * scale + iconSize + 4f * scale;
            float textWidth = panel.xMax - DropInfoPanelPad * scale - textX;
            dropInfoIconResolveBudget = DropInfoIconResolvePerDraw;
            DrawDropInfoIcon(dropInfoRow, new Rect(panel.x + DropInfoPanelPad * scale,
                cursor + Mathf.Max(0f, (rowHeight - iconSize) * 0.5f), iconSize, iconSize));
            // 名字 + 品质**上下排**（用户报"空白区域太多"：品质原来右对齐贴到框边，中间空一大片）。
            dropInfoNameStyle.normal.textColor = dropInfoRow.qualityColor;
            UiSkin.ShadowLabel(new Rect(textX, cursor, textWidth, nameHeight),
                dropInfoRow.name, dropInfoNameStyle);
            dropInfoQualityStyle.normal.textColor = dropInfoRow.qualityColor;
            UiSkin.ShadowLabel(new Rect(textX, cursor + nameHeight, textWidth, qualityHeight),
                DropInfoTextQualityLabel() + " " + dropInfoRow.quality, dropInfoQualityStyle);
            cursor += rowHeight + DropInfoPanelGap * scale;
            if (dropInfoRow.sub.Length > 0)
            {
                UiSkin.ShadowLabel(new Rect(textX, cursor, textWidth, subHeight),
                    dropInfoRow.sub, dropInfoSubStyle);
                cursor += subHeight + DropInfoPanelGap * scale;
            }
            // 用户 2026-09-21："'F 共享'显示，是否重复了？" —— 归属小字本来就写着"我的掉落物 · F 共享"，
            // 下面那个共享方框再写一次"F 共享"就是同一件事说两遍。⇒ **画了共享方框就不画这条归属小字**。
            if (showNote)
            {
                UiSkin.ShadowLabel(new Rect(textX, cursor, textWidth, subHeight),
                    dropInfoRow.note, dropInfoSubStyle);
                cursor += subHeight + DropInfoPanelGap * scale;
            }
            // 底部一行小字：切换键提示。只在"确实有可切换的候选（≥2 件）"时出现，不常驻、不遮挡。
            if (showCycleHint)
                UiSkin.ShadowLabel(new Rect(panel.x + DropInfoPanelPad * scale, cursor,
                    panel.width - DropInfoPanelPad * 2f, hintHeight),
                    DropInfoTextCycleHint(), dropInfoHintStyle);
            // 第二个方框：共享提示（用户 2026-09-21：从"浮在物品上方"改成"贴在信息卡下方，上下排列"）。
            if (shareHint.Length > 0)
            {
                Rect shareBox = new Rect(panel.x, panel.yMax + DropInfoPanelGap * scale,
                    panel.width, shareBoxHeight);
                UiSkin.DrawTipBase(shareBox, false);
                UiSkin.ShadowLabel(new Rect(shareBox.x + DropInfoPanelPad * scale,
                    shareBox.y + DropInfoPanelPad * scale, shareBox.width - DropInfoPanelPad * 2f,
                    hintHeight), shareHint, dropInfoHintStyle);
            }

            if (!dropInfoVisible)
            {
                dropInfoVisible = true;
                if (dropInfoAppearLogs < DropInfoTransitionLogCap)
                {
                    dropInfoAppearLogs++;
                    LogBoth("DROP-INFO on name=" + dropInfoRow.name + " id=" + dropInfoRow.pickupId
                        + " dist=" + dropInfoRow.distance.ToString("F2")
                        + " sel=" + DropInfoSelectionText() + " mode="
                        + (pickupHighlightManual ? "manual" : "auto"));
                }
            }
            EmitDropInfoLine();
        }

        private bool DropInfoPanelGate()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || gm.IsPaused) return false;
            // 调试窗口固定在 (12,12)，与卡片同角 ⇒ 打开时整块跳过；结算页是全屏遮罩 ⇒ 也跳过。
            return !panelOpen && !settlementPending && !settlementFinalized;
        }

        // 行高一律取**样式自己的行高**（含字体上下留白）：行高比它小就会把字裁掉 —— 用户报的
        // "文本还被遮挡了一部分"就是字号 10/9 配 14/12 的行高裁掉了小字的下半截。
        private static float DropInfoLineHeight(GUIStyle style)
        {
            float height = style != null ? style.lineHeight : 0f;
            if (height <= 1f) height = (style != null ? style.fontSize : 12f) + 4f;
            // 位图字体的字形比 `lineHeight` 高：矩形按"行高与字号+6 的较大者"给，再留 1px。
            if (style != null) height = Mathf.Max(height, style.fontSize + 6f);
            return Mathf.Ceil(height) + 1f;
        }

        // 第二个方框的文案（用户 2026-09-21：共享提示从"浮在物品上方"改成"贴在信息卡下方"）。
        // 措辞沿用 `src/EtgMultiplayerSharing.cs` 原来的那两句，不新造词。
        private string DropInfoShareHintText()
        {
            NetPickup entry = NearestPrivatePickup();
            if (entry == null) return "";
            KeyCode key = cfgShareKey != null ? cfgShareKey.Value : KeyCode.F;
            return entry.pendingShare ? "共享中" : key + " 共享";
        }

        // 量一次共享提示的宽度（只有文字变化时才重量，避免每帧给 IMGUI 造 `GUIContent`）。
        private string dropInfoShareMeasured = null;
        private float dropInfoShareMeasuredWidth;

        private float dropInfoShareWidth(string text)
        {
            if (dropInfoShareMeasured == text) return dropInfoShareMeasuredWidth;
            dropInfoShareMeasured = text;
            try { dropInfoShareMeasuredWidth = dropInfoHintStyle.CalcSize(new GUIContent(text)).x; }
            catch (Exception) { dropInfoShareMeasuredWidth = text.Length * 8f; }
            return dropInfoShareMeasuredWidth;
        }

        private string DropInfoSelectionText()
        {
            int count = pickupHighlightCandidates.Count;
            int selected = pickupHighlightSelection >= 0 ? pickupHighlightSelection + 1 : 0;
            return selected + "/" + count;
        }

        // 卡的内容 = "描边选中那一件"的信息；选中/内容/缩放档变了才重建（不每帧建字符串、不每帧建对象）。
        private void SyncDropInfoRow(float scale)
        {
            PickupHighlightCandidate candidate;
            bool haveSelection = TryGetSelectedPickupHighlight(out candidate);
            PickupObject pickup = haveSelection ? candidate.pickup : null;
            // 拾取/销毁后当帧就不再画（不等下一次扫描）⇒ 卡片"立即消失"。判定口径与候选一致：物件没被
            // 销毁、`activeInHierarchy`、sprite renderer `enabled`、alpha 不透明。
            // #375：判的是**这一处实际展示**的那一个 sprite（奖励台 `m_itemDisplaySprite` / 商店货位 sprite），
            // 不是内容模板的 sprite —— 模板的 renderer 在不在跟台上摆没摆出来无关。
            tk2dBaseSprite shown = candidate.sprite;
            bool drawn = pickup != null && shown != null && shown.renderer != null
                && shown.renderer.enabled && shown.color.a > PickupHighlightMinAlpha
                && shown.gameObject.activeInHierarchy;
            int signature = drawn ? ComputeDropInfoSignature(candidate) : 0;
            if (!drawn)
            {
                dropInfoRow = null;
                dropInfoSignature = 0;
                dropInfoLayoutScale = scale;
                return;
            }
            if (dropInfoRow != null && dropInfoSignature == signature
                && Mathf.Abs(dropInfoLayoutScale - scale) < 0.001f) return;
            dropInfoSignature = signature;
            dropInfoLayoutScale = scale;
            try
            {
                // 卡片宽度是**量出来的**：文字先按"卡片上限"裁，再由绘制侧收窄到实际内容宽。
                float textWidth = (DropInfoPanelMaxWidth - DropInfoPanelPad * 2f
                    - DropInfoPanelIconSize - 4f) * scale;
                dropInfoRow = BuildDropInfoRow(candidate, textWidth, scale);
                dropInfoBuilds++;
            }
            catch (Exception e)
            {
                dropInfoRow = null;
                LogBoth("DROP-INFO build failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        private int ComputeDropInfoSignature(PickupHighlightCandidate candidate)
        {
            PickupObject pickup = candidate.pickup;
            int signature = 17;
            signature = signature * 31 + candidate.instanceId;
            signature = signature * 31 + pickup.PickupObjectId;
            tk2dSpriteCollectionData collection = candidate.sprite.Collection;
            signature = signature * 31 + (collection != null ? collection.GetInstanceID() : 0);
            signature = signature * 31 + candidate.sprite.spriteId;
            signature = signature * 31 + (int)pickup.quality;
            signature = signature * 31 + DropInfoOwnerBucket(pickup);   // 归属/共享状态变化也要重建
            return signature;
        }

        private DropInfoRow BuildDropInfoRow(PickupHighlightCandidate candidate, float textWidth, float scale)
        {
            PickupObject pickup = candidate.pickup;
            DropInfoRow row = new DropInfoRow();
            row.pickupId = pickup.PickupObjectId;
            row.collection = candidate.sprite.Collection;
            row.spriteId = candidate.sprite.spriteId;
            row.distance = Mathf.Sqrt(candidate.distanceSquared);
            row.name = FitDropInfoText(DropInfoName(pickup), textWidth - 52f * scale, 12f * scale);
            row.quality = DropInfoQualityText(pickup.quality);
            row.qualityColor = DropInfoQualityColor(pickup.quality);
            Gun gun = pickup as Gun;
            string style = gun != null ? DropInfoShootStyle(gun) : "";
            string desc = FitDropInfoText(DropInfoDescription(pickup), textWidth, 10f * scale);
            StringBuilder sub = new StringBuilder();
            if (style.Length > 0) sub.Append(DropInfoTextStyleLabel()).Append(' ').Append(style);
            if (desc.Length > 0)
            {
                if (sub.Length > 0) sub.Append(DropInfoTextStyleSeparator());
                sub.Append(desc);
            }
            row.sub = sub.ToString();
            row.note = DropInfoOwnerNote(pickup);
            // 卡片宽度按内容量（用户报"空白区域太多"）：取各行最宽的一条，钳制交给绘制侧。
            row.contentWidth = Mathf.Max(MeasureDropInfoWidth(dropInfoNameStyle, row.name),
                MeasureDropInfoWidth(dropInfoQualityStyle, DropInfoTextQualityLabel() + " " + row.quality));
            if (row.sub.Length > 0)
                row.contentWidth = Mathf.Max(row.contentWidth, MeasureDropInfoWidth(dropInfoSubStyle, row.sub));
            if (row.note.Length > 0)
                row.contentWidth = Mathf.Max(row.contentWidth, MeasureDropInfoWidth(dropInfoSubStyle, row.note));
            return row;
        }

        private static float MeasureDropInfoWidth(GUIStyle style, string text)
        {
            if (style == null || string.IsNullOrEmpty(text)) return 0f;
            try { return style.CalcSize(new GUIContent(text)).x; }
            catch (Exception) { return text.Length * (style.fontSize * 0.62f); }
        }

        private static string DropInfoName(PickupObject pickup)
        {
            try
            {
                string name = pickup.EncounterNameOrDisplayName;
                // 字符串表缺这条 key 时可能原样返回 `#KEY`，那种串没有可读性 ⇒ 回退 prefab 名。
                if (!string.IsNullOrEmpty(name) && name[0] != '#') return StripDropInfoCloneSuffix(name);
                return StripDropInfoCloneSuffix(pickup.name);
            }
            catch (Exception) { return StripDropInfoCloneSuffix(pickup.name); }
        }

        private static string StripDropInfoCloneSuffix(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int clone = name.IndexOf("(Clone)", StringComparison.OrdinalIgnoreCase);
            return clone > 0 ? name.Substring(0, clone).Trim() : name;
        }

        // 游戏里没有品质文案（见文件头）⇒ 词表来自 JSON（`qualityText`），JSON 缺失/留空时用内置中文表，
        // 再没有就用枚举名。装载/回落见 `src/EtgMultiplayerDropInfoText.cs`。
        private string DropInfoQualityText(PickupObject.ItemQuality quality)
        {
            return DropInfoTextQuality(quality);
        }

        private static Color DropInfoQualityColor(PickupObject.ItemQuality quality)
        {
            switch (quality)
            {
                case PickupObject.ItemQuality.D: return new Color(0.90f, 0.90f, 0.90f);
                case PickupObject.ItemQuality.C: return new Color(0.35f, 0.76f, 0.36f);
                case PickupObject.ItemQuality.B: return new Color(0.31f, 0.66f, 0.91f);
                case PickupObject.ItemQuality.A: return new Color(0.75f, 0.44f, 0.85f);
                case PickupObject.ItemQuality.S: return new Color(0.94f, 0.71f, 0.16f);
                case PickupObject.ItemQuality.SPECIAL:
                case PickupObject.ItemQuality.EXCLUDED: return UiSkin.GoldColor;
                default: return UiSkin.InkColor;
            }
        }

        // 射击风格：先问 JSON 覆盖层（`styleText`，键 = `ShootStyle` 枚举名）；没写就照抄原生那组 key
        // （`decompiled/EncounterDatabaseEntry.cs:102-112`）取游戏译文；译文缺（空串或以 '#' 开头）时
        // 回退内置中文。三层都在 `src/EtgMultiplayerDropInfoText.cs` 里可查，本函数只负责串起来。
        private string DropInfoShootStyle(Gun gun)
        {
            if (gun == null) return "";
            ProjectileModule.ShootStyle style;
            try { style = gun.DefaultModule.shootStyle; }
            catch (Exception) { return ""; }
            string overrideText = DropInfoTextStyleOverride(style);
            if (overrideText.Length > 0) return overrideText;
            string key;
            switch (style)
            {
                case ProjectileModule.ShootStyle.Automatic: key = "#SHOOTSTYLE_AUTOMATIC"; break;
                case ProjectileModule.ShootStyle.Beam: key = "#SHOOTSTYLE_BEAM"; break;
                case ProjectileModule.ShootStyle.Burst: key = "#SHOOTSTYLE_BURST"; break;
                case ProjectileModule.ShootStyle.Charged: key = "#SHOOTSTYLE_CHARGE"; break;
                case ProjectileModule.ShootStyle.SemiAutomatic: key = "#SHOOTSTYLE_SEMIAUTOMATIC"; break;
                default: return "";
            }
            try
            {
                string text = StringTableManager.GetItemsString(key, 0);
                if (!string.IsNullOrEmpty(text) && text[0] != '#') return text;
            }
            catch (Exception) { }
            return DropInfoTextStyleFallback(style);
        }

        private static string DropInfoDescription(PickupObject pickup)
        {
            try
            {
                EncounterTrackable trackable = pickup.GetComponent<EncounterTrackable>();
                JournalEntry entry = trackable != null ? trackable.journalData : null;
                if (entry == null) return "";
                return CleanDropInfoText(entry.GetNotificationPanelDescription());
            }
            catch (Exception) { return ""; }
        }

        // 描述里有 `[sprite "..."]` 这类游戏标记（`decompiled/JournalEntry.cs:160-167`），IMGUI 会原样显示
        // 成方括号文本 ⇒ 去掉方括号段、换行/制表折成空格、合并连续空格。
        private static string CleanDropInfoText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            bool inTag = false;
            bool lastSpace = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '[') { inTag = true; continue; }
                if (c == ']') { inTag = false; continue; }
                if (inTag) continue;
                if (c == '\n' || c == '\r' || c == '\t') c = ' ';
                if (c == ' ')
                {
                    if (lastSpace) continue;
                    lastSpace = true;
                }
                else lastSpace = false;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        // 按可用宽度裁字（沿用 mod 既有的按字数估算，见 `src/EtgMultiplayerHud.cs:39-46` 的 `FitHudLabel`）。
        // 省略号也走 JSON（`ellipsis`）。
        private string FitDropInfoText(string text, float maxWidth, float fontSize)
        {
            if (string.IsNullOrEmpty(text)) return "";
            float perChar = Mathf.Max(6f, fontSize * 0.62f);
            int maxChars = Mathf.Max(4, Mathf.FloorToInt(maxWidth / perChar));
            if (text.Length <= maxChars) return text;
            return text.Substring(0, maxChars - 1) + DropInfoTextEllipsis();
        }

        // 归属/共享（次要行，可选）：只查 mod 自己的本地反查表（`netPickupsByObject`，键 = 物件 InstanceID）
        // —— **没有网络读取**；措辞来自 JSON（`ownerNote`，`{0}` = 共享键名），缺失回落内置中文。
        private string DropInfoOwnerNote(PickupObject pickup)
        {
            NetPickup entry;
            if (pickup == null || !netPickupsByObject.TryGetValue(pickup.GetInstanceID(), out entry)
                || entry == null) return "";
            int bucket = DropInfoOwnerBucket(pickup);
            if (bucket <= 0) return "";
            return DropInfoTextOwnerNote(bucket, ShareKeyName());
        }

        private string ShareKeyName()
        {
            KeyCode key = cfgShareKey != null ? cfgShareKey.Value : KeyCode.F;
            return key.ToString();
        }

        // 归属状态进签名用的一把"桶"（避免每帧拼字符串）。
        private int DropInfoOwnerBucket(PickupObject pickup)
        {
            NetPickup entry;
            if (pickup == null || !netPickupsByObject.TryGetValue(pickup.GetInstanceID(), out entry)
                || entry == null) return 0;
            if (entry.pendingShare) return 1;
            if (entry.owner == participantId) return 2;
            if (entry.owner == Guid.Empty) return 3;
            return 4;
        }

        private void EnsureDropInfoStyles(float scale)
        {
            if (dropInfoTitleStyle != null && Mathf.Abs(dropInfoLayoutScale - scale) < 0.001f
                && Mathf.Abs(dropInfoRectScale - scale) < 0.001f) return;
            dropInfoRectScale = scale;
            dropInfoTitleStyle = new GUIStyle(GUI.skin.label);
            // 游戏自带的 IMGUI skin 把 label 的 clipping 设成了裁切（`Clip`），而位图字体的字形高度比
            // `lineHeight` 还高 ⇒ 按行高给的矩形会把小字的**下半截裁掉**（用户报"文本还被遮挡了一部分"，
            // 实测每个字号都如此）。这里显式改成 `Overflow`：文字按自己的行高画，不被矩形裁。
            dropInfoTitleStyle.clipping = TextClipping.Overflow;
            dropInfoTitleStyle.wordWrap = false;
            dropInfoTitleStyle.fontSize = Mathf.RoundToInt(14f * scale);
            dropInfoTitleStyle.fontStyle = FontStyle.Bold;
            dropInfoTitleStyle.normal.textColor = UiSkin.GoldColor;
            dropInfoNameStyle = new GUIStyle(dropInfoTitleStyle);
            dropInfoNameStyle.fontSize = Mathf.RoundToInt(13f * scale);
            dropInfoNameStyle.fontStyle = FontStyle.Normal;
            dropInfoQualityStyle = new GUIStyle(dropInfoNameStyle);
            dropInfoQualityStyle.fontSize = Mathf.RoundToInt(12f * scale);
            dropInfoQualityStyle.alignment = TextAnchor.UpperLeft;   // 跟在名字下面，不再贴右边
            dropInfoSubStyle = new GUIStyle(dropInfoNameStyle);
            dropInfoSubStyle.fontSize = Mathf.RoundToInt(11f * scale);
            dropInfoSubStyle.normal.textColor = new Color(UiSkin.InkColor.r, UiSkin.InkColor.g,
                UiSkin.InkColor.b, 0.88f);
            dropInfoHintStyle = new GUIStyle(dropInfoSubStyle);
            dropInfoHintStyle.fontSize = Mathf.RoundToInt(11f * scale);
            dropInfoHintStyle.normal.textColor = new Color(UiSkin.GoldColor.r, UiSkin.GoldColor.g,
                UiSkin.GoldColor.b, 0.85f);
            dropInfoIconFallbackStyle = new GUIStyle(dropInfoNameStyle);
            dropInfoIconFallbackStyle.fontSize = Mathf.RoundToInt(11f * scale);
            dropInfoIconFallbackStyle.alignment = TextAnchor.MiddleCenter;
            // 切换键提示的宽度也在这里量一次（字号变了才重量）。
            try { dropInfoHintWidth = dropInfoHintStyle.CalcSize(new GUIContent(DropInfoTextCycleHint())).x; }
            catch (Exception) { dropInfoHintWidth = 120f * scale; }
        }

        // 只解析选中展示 sprite 的资源对，复用结算页原生 mesh 渲染；当前资源最多缓存一张。
        // 缺图时画品质色首字槽位，绝不因为资源缺失把卡片画没。
        private void DrawDropInfoIcon(DropInfoRow row, Rect cell)
        {
            try
            {
                SettlementIcon icon = DropInfoIcon(row);
                if (icon != null && icon.texture != null)
                {
                    Rect fit = FitDropInfoIcon(cell, icon);
                    Color before = GUI.color;
                    GUI.color = Color.white;
                    GUI.DrawTextureWithTexCoords(fit, icon.texture, icon.uv, true);
                    GUI.color = before;
                    return;
                }
            }
            catch (Exception) { }
            dropInfoIconMissing++;
            Color slot = GUI.color;
            GUI.color = new Color(0.06f, 0.06f, 0.10f, 0.9f);
            GUI.DrawTexture(cell, Texture2D.whiteTexture);
            GUI.color = slot;
            if (row.name.Length > 0)
            {
                GUIStyle style = dropInfoIconFallbackStyle;
                Color ink = style.normal.textColor;
                style.normal.textColor = row.qualityColor;
                GUI.Label(cell, row.name.Substring(0, 1), style);
                style.normal.textColor = ink;
            }
        }

        private SettlementIcon DropInfoIcon(DropInfoRow row)
        {
            if (dropInfoIconCollection != row.collection || dropInfoIconSpriteId != row.spriteId)
            {
                ClearDropInfoIcon();
                dropInfoIconCollection = row.collection;
                dropInfoIconSpriteId = row.spriteId;
            }
            if (dropInfoIconResolved) return dropInfoCurrentIcon;
            if (dropInfoIconResolveBudget <= 0) return null;   // 本帧预算用完：先画槽位，下一帧再解析
            dropInfoIconResolveBudget--;
            dropInfoIconResolved = true;
            dropInfoCurrentIcon = ResolveCollectionIcon(row.collection, row.spriteId);
            return dropInfoCurrentIcon;
        }

        private void ClearDropInfoIcon()
        {
            DestroySettlementTexture(dropInfoCurrentIcon);
            dropInfoCurrentIcon = null;
            dropInfoIconCollection = null;
            dropInfoIconSpriteId = -1;
            dropInfoIconResolved = false;
        }

        private static Rect FitDropInfoIcon(Rect cell, SettlementIcon icon)
        {
            if (icon == null || icon.aspect <= 0.01f) return cell;
            float width = cell.width;
            float height = width / icon.aspect;
            if (height > cell.height)
            {
                height = cell.height;
                width = height * icon.aspect;
            }
            return new Rect(cell.x + (cell.width - width) * 0.5f, cell.y + (cell.height - height) * 0.5f,
                width, height);
        }

        private void RecordDropInfoRect(int x, int y, int w, int h, float scale)
        {
            dropInfoRectX = x;
            dropInfoRectY = y;
            dropInfoRectW = w;
            dropInfoRectH = h;
            dropInfoRectScale = scale;
            dropInfoScreenW = Screen.width;
            dropInfoScreenH = Screen.height;
        }

        // 有界窗口行（常驻规则 R2：计数为主）。**每 10s 一行，没有候选时也照打 `rows=0`**
        //（这样"那一刻屏幕上没有本 mod 面板"是有读数可查的，而不是靠"某行没出现"推断）。
        // `sel=`（1-based）/`mode=` 判"最近 / 切换"两态；`rect=0,0,0x0` = 那一刻没画任何东西；
        // `rect=x,y,WxH` 与 `screen=`/`scale=` 是多分辨率与"不压原生 HUD"判据的读数来源。
        private void EmitDropInfoLine()
        {
            float now = Time.unscaledTime;
            if (dropInfoLogAt > 0f && now < dropInfoLogAt) return;
            dropInfoLogAt = now + DropInfoLogInterval;
            LogBoth("DROP-INFO win=" + DropInfoLogInterval.ToString("F0") + "s"
                + " rows=" + (dropInfoRow != null && dropInfoRectW > 0 ? 1 : 0)
                + " name=" + (dropInfoRow != null ? dropInfoRow.name : "-")
                + " dist=" + (dropInfoRow != null ? dropInfoRow.distance.ToString("F2") : "-")
                + " sel=" + DropInfoSelectionText()
                + " mode=" + (pickupHighlightManual ? "manual" : "auto")
                + " rect=" + dropInfoRectX + "," + dropInfoRectY + ","
                + dropInfoRectW + "x" + dropInfoRectH
                + " screen=" + dropInfoScreenW + "x" + dropInfoScreenH
                + " scale=" + dropInfoRectScale.ToString("F3")
                + " builds=" + dropInfoBuilds
                + " draws=" + dropInfoDraws
                + " iconMiss=" + dropInfoIconMissing
                + " text=" + DropInfoTextSource()
                + " textFail=" + DropInfoTextFailures);
        }
    }
}
