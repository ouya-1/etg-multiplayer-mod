using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// 详情版：枪械按实际模块读取伤害、DPS、弹匣/备弹、换弹、射速、弹速、射程、击退与散布；
// 主动道具显示次数/冷却；商店读实际价格。短简介与完整图鉴不再按字数截断，正文可滚动。
// 数值来源与语义见 EtgMultiplayerDropInfoDetails.cs；Wiki 仅参考字段，不写死外部数据。
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // ---- 尺寸（全部 × HudScale()）--------------------------------------
        // 行高取样式自身行高，给位图字形留下实际高度，避免裁掉下半截。
        private const float DropInfoPanelMaxWidth = 360f;
        private const float DropInfoPanelMaxHeight = 520f;
        private const float DropInfoPanelIconSize = 30f;
        private const float DropInfoPanelPad = 8f;
        private const float DropInfoPanelGap = 6f;          // 行间距；两个方框之间也用它
        private const float DropInfoPanelTopOffset = 288f;  // 量不到队伍血条时的回落锚点（见文件头）
        private const float DropInfoLogInterval = 10f;

        private sealed class DropInfoRow
        {
            public int pickupId;
            public PickupObject pickup;
            public tk2dSpriteCollectionData collection;
            public int spriteId;
            public string name = "";
            public string quality = "";
            public string type = "";
            public Color qualityColor = Color.white;
            public string stats = "";
            public string synergy = "";   // 原生协同表里与这件物品相关的条目（没有就不画）
            public string description = "";
            public string note = "";      // 归属（拿不到就不画）
            public string itemNote = "";  // dropinfo.json 的可选备注（没有就不画）
            public float descriptionHeight;
            public float statsHeight;
            public float synergyHeight;
            public float noteHeight;
            public float itemNoteHeight;
            public float typeHeight;
            public string shareHint = ""; // 仅日志/回归可读；绘制侧每帧重算
            public string fullName = "";  // 未裁剪的名称；面板更宽时按实际宽度重裁
            public float nameWidth = -1f;
            public float layoutWidth = -1f;
            public float distance;
        }

        private DropInfoRow dropInfoRow;
        private int dropInfoSignature = -1;
        private float dropInfoLayoutScale = -1f;
        private float dropInfoStyleScale = -1f;
        private int dropInfoTextStyleGeneration = -1;
        private Vector2 dropInfoScroll;
        private tk2dSpriteCollectionData dropInfoIconCollection;
        private int dropInfoIconSpriteId = -1;
        private SettlementIcon dropInfoCurrentIcon;
        private bool dropInfoIconResolved;
        private GUIStyle dropInfoTitleStyle, dropInfoNameStyle, dropInfoQualityStyle, dropInfoSubStyle,
            dropInfoHintStyle, dropInfoIconFallbackStyle;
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
                RecordDropInfoRect(0, 0, 0, 0, scale);
                EmitDropInfoLine();
                return;
            }
            // 样式必须先于 BuildDropInfoRow 建好：正文测高依赖 dropInfoSubStyle，首帧为空会抛异常，
            // 而异常后行保持 null、下面又提前 return，样式就永远建不出来（面板整块不显示）。
            EnsureDropInfoStyles(scale);
            SyncDropInfoRow(scale);
            if (dropInfoRow == null)
            {
                ClearDropInfoIcon();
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
            float x = origin.x + DropInfoPanelPad * scale;
            float top = origin.y + DropInfoPanelTopOffset * scale;
            float teamBottom = TeamVitalsBottom();
            if (teamBottom > 0f) top = origin.y + teamBottom + DropInfoPanelGap * scale;
            float available = Mathf.Max(0f, Screen.height - DropInfoPanelPad * scale - top);
            float width = Mathf.Min(DropInfoPanelMaxWidth * scale,
                Mathf.Max(0f, Screen.width - x - DropInfoPanelPad * scale));
            if (width < 150f * scale || available < 80f * scale)
            {
                ClearDropInfoIcon();
                RecordDropInfoRect(0, 0, 0, 0, scale);
                EmitDropInfoLine();
                return;
            }

            float lineHeight = DropInfoLineHeight(dropInfoTitleStyle);
            float nameHeight = DropInfoLineHeight(dropInfoNameStyle);
            float qualityHeight = DropInfoLineHeight(dropInfoQualityStyle);
            float hintHeight = DropInfoLineHeight(dropInfoHintStyle);
            float iconSize = DropInfoPanelIconSize * scale;
            float rowHeight = Mathf.Max(iconSize, nameHeight + qualityHeight);
            bool showCycleHint = pickupHighlightCandidates.Count >= 2;
            // 共享提示随“倒地/暂停/待共享”实时变化；行对象只在选中变化时重建，所以这里每帧重算，
            // 缓存一份会在状态变化后继续显示旧的“F 共享”。
            string shareHint = dropInfoRow.pickup != null
                ? DropInfoShareHintText(dropInfoRow.pickup) : "";
            float shareBoxHeight = shareHint.Length > 0
                ? DropInfoPanelPad * 2f * scale + hintHeight : 0f;
            if (available < 130f * scale)
            {
                showCycleHint = false;
                shareHint = "";
                shareBoxHeight = 0f;
            }
            // 先按面板实际宽度排一次正文（滚动条宽度在绘制时再修正），高度估算不会继续用最大宽度。
            DropInfoLayoutDetails(width - DropInfoPanelPad * 2f * scale, scale);
            // chrome 与绘制侧用同一个 2f 间距；详情区至少留两行，否则滚动条只有 1px、正文永远看不到。
            float chrome = lineHeight + rowHeight + 2f * scale + DropInfoPanelPad * 2f * scale
                + (showCycleHint ? hintHeight + DropInfoPanelGap * scale : 0f);
            float minDetails = DropInfoLineHeight(dropInfoSubStyle) * 2f;
            float maxPanelHeight = Mathf.Min(available - shareBoxHeight, DropInfoPanelMaxHeight * scale);
            if (maxPanelHeight < chrome + minDetails)
            {
                ClearDropInfoIcon();
                RecordDropInfoRect(0, 0, 0, 0, scale);
                EmitDropInfoLine();
                return;
            }
            float height = Mathf.Min(maxPanelHeight,
                chrome + DropInfoDetailsHeight(dropInfoRow, scale));

            Rect panel = new Rect(x, top, width, height);
            RecordDropInfoRect(Mathf.RoundToInt(panel.x), Mathf.RoundToInt(panel.y),
                Mathf.RoundToInt(panel.width), Mathf.RoundToInt(panel.height), scale);
            UiSkin.DrawTipBase(panel, false);
            float cursor = panel.y + DropInfoPanelPad * scale;
            UiSkin.ShadowLabel(new Rect(panel.x + DropInfoPanelPad * scale, cursor,
                panel.width - DropInfoPanelPad * 2f * scale, lineHeight), DropInfoTextTitle(), dropInfoTitleStyle);
            cursor += lineHeight;
            float textX = panel.x + DropInfoPanelPad * scale + iconSize + 4f * scale;
            float textWidth = panel.xMax - DropInfoPanelPad * scale - textX;
            // 建行时按最大宽度裁名称；实际面板更窄（小窗口）时按真实宽度重裁，避免文字溢出卡片。
            if (Mathf.Abs(textWidth - 52f * scale - dropInfoRow.nameWidth) > 0.5f)
            {
                dropInfoRow.nameWidth = textWidth - 52f * scale;
                dropInfoRow.name = FitDropInfoText(dropInfoRow.fullName, dropInfoRow.nameWidth, 12f * scale);
            }
            DrawDropInfoIcon(dropInfoRow, new Rect(panel.x + DropInfoPanelPad * scale,
                cursor + Mathf.Max(0f, (rowHeight - iconSize) * 0.5f), iconSize, iconSize));
            dropInfoNameStyle.normal.textColor = dropInfoRow.qualityColor;
            UiSkin.ShadowLabel(new Rect(textX, cursor, textWidth, nameHeight),
                dropInfoRow.name, dropInfoNameStyle);
            dropInfoQualityStyle.normal.textColor = dropInfoRow.qualityColor;
            UiSkin.ShadowLabel(new Rect(textX, cursor + nameHeight, textWidth, qualityHeight),
                DropInfoTextQualityLabel() + " " + dropInfoRow.quality, dropInfoQualityStyle);
            cursor += rowHeight + 2f * scale;
            float bottom = panel.yMax - DropInfoPanelPad * scale
                - (showCycleHint ? hintHeight + DropInfoPanelGap * scale : 0f);
            DrawDropInfoDescription(new Rect(panel.x + DropInfoPanelPad * scale, cursor,
                panel.width - DropInfoPanelPad * 2f * scale, Mathf.Max(0f, bottom - cursor)), scale);
            if (showCycleHint)
                UiSkin.ShadowLabel(new Rect(panel.x + DropInfoPanelPad * scale,
                    panel.yMax - DropInfoPanelPad * scale - hintHeight,
                    panel.width - DropInfoPanelPad * 2f * scale, hintHeight),
                    DropInfoTextCycleHint(), dropInfoHintStyle);
            if (shareHint.Length > 0)
            {
                Rect shareBox = new Rect(panel.x, panel.yMax + DropInfoPanelGap * scale,
                    panel.width, shareBoxHeight);
                UiSkin.DrawTipBase(shareBox, false);
                UiSkin.ShadowLabel(new Rect(shareBox.x + DropInfoPanelPad * scale,
                    shareBox.y + DropInfoPanelPad * scale, shareBox.width - DropInfoPanelPad * 2f * scale,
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
            if (Minimap.HasInstance && Minimap.Instance != null && Minimap.Instance.IsFullscreen) return false;
            if (personalPauseActive) return false;
            if (AmmonomiconController.HasInstance && AmmonomiconController.Instance != null
                && (AmmonomiconController.Instance.IsOpen || AmmonomiconController.Instance.IsOpening)) return false;
            return !panelOpen && !settlementPending && !settlementFinalized;
        }

        // 正文各块统一用"块前留一个 gap"的规则；高度与绘制共用这一条，避免两边漂移。
        private static float DropInfoDetailsHeight(DropInfoRow row, float scale)
        {
            float gap = DropInfoPanelGap * scale;
            float height = row.typeHeight;
            if (row.stats.Length > 0) height += gap + row.statsHeight;
            if (row.synergy.Length > 0) height += gap + row.synergyHeight;
            if (row.description.Length > 0) height += gap + row.descriptionHeight;
            if (row.note.Length > 0) height += gap + row.noteHeight;
            if (row.itemNote.Length > 0) height += gap + row.itemNoteHeight;
            return height;
        }

        private void DropInfoLayoutDetails(float contentWidth, float scale)
        {
            if (dropInfoRow.layoutWidth == contentWidth) return;
            dropInfoRow.layoutWidth = contentWidth;
            dropInfoRow.typeHeight = DropInfoTextHeight(dropInfoSubStyle, dropInfoRow.type, contentWidth);
            dropInfoRow.statsHeight = DropInfoTextHeight(dropInfoSubStyle, dropInfoRow.stats, contentWidth);
            dropInfoRow.synergyHeight = DropInfoTextHeight(dropInfoSubStyle, dropInfoRow.synergy, contentWidth);
            dropInfoRow.descriptionHeight = DropInfoTextHeight(dropInfoSubStyle, dropInfoRow.description, contentWidth);
            dropInfoRow.noteHeight = DropInfoTextHeight(dropInfoHintStyle, dropInfoRow.note, contentWidth);
            dropInfoRow.itemNoteHeight = DropInfoTextHeight(dropInfoHintStyle, dropInfoRow.itemNote, contentWidth);
        }

        private void DrawDropInfoDescription(Rect viewport, float scale)
        {
            // 先按现有高度判断要不要滚动条；滚动条占宽后由布局函数按新宽度重算。
            bool needsScrollbar = DropInfoDetailsHeight(dropInfoRow, scale) > viewport.height + 1f;
            float contentWidth = Mathf.Max(1f, viewport.width - (needsScrollbar ? 8f * scale : 0f));
            DropInfoLayoutDetails(contentWidth, scale);
            float contentHeight = DropInfoDetailsHeight(dropInfoRow, scale);
            bool scrolling = contentHeight > viewport.height + 1f;
            if (!scrolling) dropInfoScroll = Vector2.zero;
            if (scrolling)
            {
                Rect thumb = new Rect(viewport.xMax - 7f * scale, viewport.y, 7f * scale, viewport.height);
                dropInfoScroll.y = GUI.VerticalScrollbar(thumb, dropInfoScroll.y, viewport.height,
                    0f, contentHeight);
                if (Event.current.type == EventType.ScrollWheel && viewport.Contains(Event.current.mousePosition))
                {
                    dropInfoScroll.y += Event.current.delta.y * DropInfoLineHeight(dropInfoSubStyle) * 1.5f;
                    Event.current.Use();
                }
                dropInfoScroll.y = Mathf.Clamp(dropInfoScroll.y, 0f, contentHeight - viewport.height);
            }
            GUI.BeginScrollView(viewport, dropInfoScroll, new Rect(0f, 0f, contentWidth,
                contentHeight), GUIStyle.none, GUIStyle.none);
            float y = 0f;
            DropInfoDrawBlock(ref y, contentWidth, scale, dropInfoRow.type, dropInfoRow.typeHeight,
                dropInfoSubStyle);
            DropInfoDrawBlock(ref y, contentWidth, scale, dropInfoRow.stats, dropInfoRow.statsHeight,
                dropInfoSubStyle);
            DropInfoDrawBlock(ref y, contentWidth, scale, dropInfoRow.synergy, dropInfoRow.synergyHeight,
                dropInfoSubStyle);
            DropInfoDrawBlock(ref y, contentWidth, scale, dropInfoRow.description,
                dropInfoRow.descriptionHeight, dropInfoSubStyle);
            DropInfoDrawBlock(ref y, contentWidth, scale, dropInfoRow.note, dropInfoRow.noteHeight,
                dropInfoHintStyle);
            DropInfoDrawBlock(ref y, contentWidth, scale, dropInfoRow.itemNote, dropInfoRow.itemNoteHeight,
                dropInfoHintStyle);
            GUI.EndScrollView();
        }

        private static void DropInfoDrawBlock(ref float y, float width, float scale, string text,
            float height, GUIStyle style)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (y > 0f) y += DropInfoPanelGap * scale;
            UiSkin.ShadowLabel(new Rect(0f, y, width, height), text, style);
            y += height;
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
        private string DropInfoShareHintText(PickupObject pickup)
        {
            NetPickup entry;
            if (pickup == null || !netPickupsByObject.TryGetValue(pickup.GetInstanceID(), out entry)
                || entry != PrivatePickupToShare()) return "";
            return DropInfoTextOwnerNote(entry.pendingShare ? 1 : 2, ShareKeyName());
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
            // 拾取/销毁后当帧就不再画（不等下一次扫描）。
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
            if (dropInfoSignature != signature)
            {
                dropInfoScroll = Vector2.zero;
            }
            dropInfoSignature = signature;
            dropInfoLayoutScale = scale;
            try
            {
                // 名称按实际字宽限制；正文保留完整文本并换行。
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
            signature = signature * 31 + DropInfoOwnerBucket(pickup);
            signature = signature * 31 + ShareKeyName().GetHashCode();
            Gun gun = pickup as Gun;
            if (gun != null) signature = signature * 31 + DropInfoGunStatsSignature(gun);
            signature = signature * 31 + DropInfoSynergySignature();
            ShopItemController shop = candidate.native as ShopItemController;
            if (shop != null) signature = signature * 31 + shop.ModifiedPrice;
            signature = signature * 31 + JournalEntry.ReloadDataSemaphore;
            signature = signature * 31 + DropInfoTextGeneration;
            return signature;
        }

        // “已激活”跟着本端玩家的手持枪与协同索引变，不进签名的话换枪后卡片会停在旧状态。
        private int DropInfoSynergySignature()
        {
            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            if (manager == null) return 0;
            PlayerController primary = manager.PrimaryPlayer;
            PlayerController secondary = manager.SecondaryPlayer;
            int signature = primary != null && primary.CurrentGun != null ? primary.CurrentGun.PickupObjectId : -1;
            signature = signature * 31 + (primary != null && primary.CurrentSecondaryGun != null
                ? primary.CurrentSecondaryGun.PickupObjectId : -1);
            signature = signature * 31 + (secondary != null && secondary.CurrentGun != null
                ? secondary.CurrentGun.PickupObjectId : -1);
            signature = signature * 31 + (secondary != null && secondary.CurrentSecondaryGun != null
                ? secondary.CurrentSecondaryGun.PickupObjectId : -1);
            List<int> active = primary != null ? primary.ActiveExtraSynergies : null;
            if (active != null)
            {
                signature = signature * 31 + active.Count;
                for (int i = 0; i < active.Count; i++) signature = signature * 31 + active[i];
            }
            return signature;
        }

        private DropInfoRow BuildDropInfoRow(PickupHighlightCandidate candidate, float textWidth, float scale)
        {
            PickupObject pickup = candidate.pickup;
            DropInfoRow row = new DropInfoRow();
            row.pickupId = pickup.PickupObjectId;
            row.pickup = pickup;
            row.collection = candidate.sprite.Collection;
            row.spriteId = candidate.sprite.spriteId;
            row.distance = Mathf.Sqrt(candidate.distanceSquared);
            row.fullName = DropInfoName(pickup);
            row.name = FitDropInfoText(row.fullName, textWidth - 52f * scale, 12f * scale);
            row.quality = DropInfoQualityText(pickup.quality);
            row.qualityColor = DropInfoQualityColor(pickup.quality);
            Gun gun = pickup as Gun;
            string style = gun != null ? DropInfoShootStyle(gun) : "";
            row.type = DropInfoTextTypeLabel() + " " + DropInfoItemType(pickup);
            if (style.Length > 0) row.type += " | " + style;
            StringBuilder stats = new StringBuilder();
            if (gun != null) AppendDropInfoGunStats(stats, gun);
            ShopItemController shop = candidate.native as ShopItemController;
            // 价格行接在枪械数值后；非枪械没有上一段，不先留一个空行。
            if (shop != null)
                stats.Append(stats.Length > 0 ? "\n" : "").Append(DropInfoTextPrice()).Append(' ').Append(shop.ModifiedPrice)
                    .Append(' ').Append(DropInfoTextCurrency(shop.CurrencyType));
            else
            {
                // `PurchasePrice` 对 SPECIAL/EXCLUDED 会落到原生 `GetBasePrice` 的 default 分支并
                // `Debug.LogError`；这两类本来也不按基础价出售 ⇒ 不读买价，只保留固定的 3 金回收价。
                bool specialQuality = pickup.quality == PickupObject.ItemQuality.SPECIAL
                    || pickup.quality == PickupObject.ItemQuality.EXCLUDED;
                bool sellable = pickup.CanBeSold && !(pickup is CurrencyPickup)
                    && !(pickup is KeyBulletPickup) && !(pickup is HealthPickup);
                if (stats.Length > 0) stats.Append('\n');
                if (!specialQuality)
                {
                    int price = pickup.PurchasePrice;
                    stats.Append(DropInfoTextPrice()).Append(' ').Append(price).Append(" | ");
                }
                if (!sellable) stats.Append(DropInfoTextUnsellable());
                else if (specialQuality) stats.Append(DropInfoTextSale()).Append(" 3");
                else stats.Append(DropInfoTextSale()).Append(' ')
                    .Append(Mathf.Clamp(Mathf.CeilToInt(pickup.PurchasePrice * 0.1f), 0, 200));
            }
            PlayerItem active = pickup as PlayerItem;
            if (active != null)
            {
                stats.Append(stats.Length > 0 ? "\n" : "").Append(DropInfoTextUses()).Append(' ').Append(active.numberOfUses);
                if (active.roomCooldown > 0) stats.Append(" | ").Append(DropInfoTextRoomCooldown())
                    .Append(' ').Append(active.roomCooldown);
                if (active.timeCooldown > 0f) stats.Append(" | ").Append(DropInfoTextTimeCooldown())
                    .Append(' ').Append(DropInfoNumber(active.timeCooldown)).Append('s');
                if (active.damageCooldown > 0f) stats.Append(" | ").Append(DropInfoTextDamageCooldown())
                    .Append(' ').Append(DropInfoNumber(active.damageCooldown));
            }
            row.stats = stats.ToString();
            row.synergy = DropInfoSynergyText(pickup);
            row.description = DropInfoDescription(pickup, gun);
            row.note = DropInfoOwnerNote(pickup);
            row.itemNote = DropInfoItemNote(pickup);
            row.shareHint = DropInfoShareHintText(pickup);
            row.statsHeight = DropInfoTextHeight(dropInfoSubStyle, row.stats, textWidth - 8f * scale);
            row.synergyHeight = DropInfoTextHeight(dropInfoSubStyle, row.synergy, textWidth - 8f * scale);
            row.descriptionHeight = DropInfoTextHeight(dropInfoSubStyle, row.description, textWidth - 8f * scale);
            row.noteHeight = DropInfoTextHeight(dropInfoHintStyle, row.note, textWidth - 8f * scale);
            row.itemNoteHeight = DropInfoTextHeight(dropInfoHintStyle, row.itemNote, textWidth - 8f * scale);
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

        private string DropInfoDescription(PickupObject pickup, Gun gun)
        {
            EncounterTrackable trackable = pickup.GetComponent<EncounterTrackable>();
            JournalEntry entry = trackable != null ? trackable.journalData : null;
            if (entry == null) return "";
            string summary = CleanDropInfoText(entry.GetNotificationPanelDescription());
            string detail = CleanDropInfoText(entry.GetAmmonomiconFullEntry(gun != null && gun.InfiniteAmmo,
                gun != null && gun.InfiniteAmmo));
            if (summary == detail) summary = "";
            StringBuilder text = new StringBuilder();
            if (summary.Length > 0)
                text.Append(pickup is Gun ? DropInfoTextGunSummary() : DropInfoTextLabel(DropInfoLabel.Summary))
                    .Append(' ').Append(summary);
            if (detail.Length > 0)
            {
                if (text.Length > 0) text.Append("\n\n");
                text.Append(DropInfoTextLabel(DropInfoLabel.Description)).Append(' ').Append(detail);
            }
            return text.ToString();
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

        // 名称使用真实字宽；正文不裁字，交给 GUIStyle 自动换行并可滚动查看。
        private string FitDropInfoText(string text, float maxWidth, float fontSize)
        {
            if (string.IsNullOrEmpty(text)) return "";
            GUIStyle style = dropInfoNameStyle != null ? dropInfoNameStyle : dropInfoSubStyle;
            if (style == null || MeasureDropInfoWidth(style, text) <= maxWidth) return text;
            string ellipsis = DropInfoTextEllipsis();
            float suffix = MeasureDropInfoWidth(style, ellipsis);
            int low = 0, high = text.Length;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (MeasureDropInfoWidth(style, text.Substring(0, middle)) + suffix <= maxWidth)
                    low = middle;
                else high = middle - 1;
            }
            return text.Substring(0, low) + ellipsis;
        }

        private static float DropInfoTextHeight(GUIStyle style, string text, float width)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            return Mathf.Ceil(Mathf.Max(DropInfoLineHeight(style), style.CalcHeight(new GUIContent(text), width))) + 1f;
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
            if (bucket == 1 || bucket == 2)
                return DropInfoTextOr(DropInfoTextCurrent().ownerMine, DropInfoTextBuiltin().ownerMine);
            return DropInfoTextOwnerNote(bucket, ShareKeyName());
        }

        private string DropInfoItemNote(PickupObject pickup)
        {
            if (pickup == null) return "";
            return DropInfoTextItemNote(pickup.PickupObjectId);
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
            if (dropInfoTitleStyle != null && Mathf.Abs(dropInfoStyleScale - scale) < 0.001f
                && dropInfoTextStyleGeneration == DropInfoTextGeneration) return;
            dropInfoStyleScale = scale;
            dropInfoTextStyleGeneration = DropInfoTextGeneration;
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
            dropInfoSubStyle.wordWrap = true;
            dropInfoSubStyle.normal.textColor = new Color(UiSkin.InkColor.r, UiSkin.InkColor.g,
                UiSkin.InkColor.b, 0.88f);
            dropInfoHintStyle = new GUIStyle(dropInfoSubStyle);
            dropInfoHintStyle.wordWrap = true;
            dropInfoHintStyle.normal.textColor = new Color(UiSkin.GoldColor.r, UiSkin.GoldColor.g,
                UiSkin.GoldColor.b, 0.85f);
            dropInfoIconFallbackStyle = new GUIStyle(dropInfoNameStyle);
            dropInfoIconFallbackStyle.fontSize = Mathf.RoundToInt(11f * scale);
            dropInfoIconFallbackStyle.alignment = TextAnchor.MiddleCenter;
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
            // 缺失也缓存：只要选中资源对不变，不每帧重试离屏渲染。
            dropInfoCurrentIcon = ResolveCollectionIcon(row.collection, row.spriteId);
            dropInfoIconResolved = true;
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
