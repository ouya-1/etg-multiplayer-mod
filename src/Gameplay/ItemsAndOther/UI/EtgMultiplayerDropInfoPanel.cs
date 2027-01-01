using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// 详情版：枪械按实际模块读取伤害、DPS、弹匣/备弹、换弹、射速、弹速、射程、击退与散布；
// 主动道具显示次数/冷却；商店读实际价格。短简介与完整图鉴不再按字数截断，正文可滚动。
// 结构化解析在 EtgMultiplayerDropInfoLayout.cs；数值来源与语义见 EtgMultiplayerDropInfoDetails.cs。
namespace EtgMultiplayer
{
    using DropUiPort = EtgMultiplayer.EtgMultiplayerPlugin.DropUiPort;
    using DropInfoRow = EtgMultiplayer.EtgMultiplayerPlugin.DropInfoRow;
    using DropInfoVisualLayout = EtgMultiplayer.EtgMultiplayerPlugin.DropInfoVisualLayout;
    using DropInfoStatRowLayout = EtgMultiplayer.EtgMultiplayerPlugin.DropInfoStatRowLayout;
    using DropInfoSynergyRowLayout = EtgMultiplayer.EtgMultiplayerPlugin.DropInfoSynergyRowLayout;
    using PickupHighlightCandidate = EtgMultiplayer.EtgMultiplayerPlugin.PickupHighlightCandidate;

    // The plugin retains its reflected storage identities; the policy reads the same
    // selection, inventory and locale at their original points in the signature.
    internal sealed class DropInfoPanelPresentation
    {
        internal float RectScale = 1f;
        internal const float SectionGap = 10f, IconSize = 40f;

        internal void DropInfoLayoutDetails(DropUiPort port, float contentWidth, float scale)
        {
            if (port.Row == null) return;
            if (port.dropInfoVisual == null)
            {
                port.dropInfoVisual = port.BuildDropInfoVisual(port.Row);
                port.InjectGroundTeammateSynergies(port.Row != null ? port.Row.pickup : null, port.dropInfoVisual);
            }
            if (port.dropInfoVisualLayout != null && port.dropInfoVisualLayout.Fits(contentWidth, scale)) return;
            // A scrollable card measures at full width, then draws at scrollbar width every OnGUI.
            DropInfoVisualLayout next = port.dropInfoPreviousLayout;
            if (next == null || !next.Fits(contentWidth, scale))
                next = BuildDropInfoVisualLayout(port, port.dropInfoVisual, contentWidth, scale);
            port.dropInfoPreviousLayout = port.dropInfoVisualLayout;
            port.dropInfoVisualLayout = next;
        }

        internal DropInfoVisualLayout BuildDropInfoVisualLayout(DropUiPort port, DropInfoVisualModel visual, float width, float scale)
        {
            DropInfoVisualLayout layout = new DropInfoVisualLayout();
            layout.width = width;
            layout.scale = scale;
            float y = 0f;
            float sectionGap = SectionGap * scale;
            float headerLineHeight = DropUiPort.LineHeight(port.dropInfoSectionStyle);
            float headerMarginBottom = 4f * scale;

            // 1. 一句话简介置顶高亮条
            if (!string.IsNullOrEmpty(visual.summaryText))
            {
                float padX = 8f * scale;
                float padY = 5f * scale;
                float textWidth = Mathf.Max(20f, width - padX - 6f * scale);
                float textHeight = DropUiPort.TextHeight(port.BodyStyles.Summary, visual.summaryText, textWidth);
                layout.summaryY = y;
                layout.summaryTextHeight = textHeight;
                layout.summaryHeight = textHeight + padY * 2f;
                y += layout.summaryHeight;
            }

            // 2. 属性区（核心双栏卡 + 次要弹道双栏）
            if (visual.HasStats)
            {
                if (y > 0f) y += sectionGap;
                layout.statsSectionY = y;
                layout.statsHeaderHeight = headerLineHeight;
                y += headerLineHeight + headerMarginBottom;

                if (visual.primaryStats.Count > 0)
                {
                    float cardPadX = 8f * scale;
                    float cardPadY = 6f * scale;
                    float rowH = Mathf.Max(DropUiPort.LineHeight(port.dropInfoStatLabelStyle),
                        DropUiPort.LineHeight(port.dropInfoStatPrimaryValueStyle));
                    float rowGap = 3f * scale;
                    float innerW = Mathf.Max(40f, width - cardPadX * 2f);
                    float colGap = 14f * scale;
                    float colW = Mathf.Max(20f, (innerW - colGap) * 0.5f);
                    float gridH = PopulateStatRows(layout.primaryRows, visual.primaryStats, innerW, colW,
                        rowH, rowGap, port.dropInfoStatLabelStyle, port.dropInfoStatPrimaryValueStyle, scale);
                    layout.primaryCardY = y;
                    layout.primaryCardHeight = gridH + cardPadY * 2f;
                    y += layout.primaryCardHeight;
                }

                if (visual.secondaryStats.Count > 0)
                {
                    if (visual.primaryStats.Count > 0) y += 5f * scale;
                    float padX = 4f * scale;
                    float rowH = Mathf.Max(DropUiPort.LineHeight(port.dropInfoStatLabelStyle),
                        DropUiPort.LineHeight(port.dropInfoStatValueStyle));
                    float rowGap = 2f * scale;
                    float innerW = Mathf.Max(40f, width - padX * 2f);
                    float colGap = 14f * scale;
                    float colW = Mathf.Max(20f, (innerW - colGap) * 0.5f);
                    float gridH = PopulateStatRows(layout.secondaryRows, visual.secondaryStats, innerW, colW,
                        rowH, rowGap, port.dropInfoStatLabelStyle, port.dropInfoStatValueStyle, scale);
                    layout.secondaryGridY = y;
                    layout.secondaryGridHeight = gridH;
                    y += layout.secondaryGridHeight;
                }
            }

            // 3. 协同区（已激活置顶 + 胶囊高亮）
            if (visual.HasSynergies)
            {
                if (y > 0f) y += sectionGap;
                layout.synergySectionY = y;
                layout.synergyHeaderHeight = headerLineHeight;
                y += headerLineHeight + headerMarginBottom;

                float itemGap = 4f * scale;
                for (int i = 0; i < visual.synergies.Count; i++)
                {
                    DropInfoSynergyItem syn = visual.synergies[i];
                    bool highlighted = syn.active || syn.IsTeammateExchange;
                    float padLeft = highlighted ? 8f * scale : 2f * scale;
                    float padRight = highlighted ? 6f * scale : 2f * scale;
                    float padY = highlighted ? 4f * scale : 1f * scale;
                    float innerW = Mathf.Max(30f, width - padLeft - padRight);
                    string badgeText = syn.active ? port.SynergyActiveText() : (syn.IsTeammateExchange ? syn.teammateBadge : "");
                    float badgeW = badgeText.Length > 0
                        ? DropUiPort.MeasureWidth(port.BadgeStyle, badgeText) + 10f * scale + 6f * scale
                        : 0f;
                    float titleW = Mathf.Max(24f, innerW - badgeW);
                    GUIStyle nameStyle = highlighted ? port.dropInfoSynergyActiveNameStyle : port.dropInfoSynergyNameStyle;
                    GUIStyle needsStyle = highlighted ? port.dropInfoSynergyActiveNeedsStyle : port.dropInfoSynergyNeedsStyle;
                    string displayName = syn.name.Length > 0 ? syn.name : syn.needs;
                    string displayNeeds = syn.name.Length > 0 ? syn.needs : "";
                    float nameH = displayName.Length > 0
                        ? DropUiPort.TextHeight(nameStyle, displayName, titleW)
                        : 0f;
                    if (highlighted)
                    {
                        float pillH = DropUiPort.LineHeight(port.BadgeStyle) + 1f * scale;
                        if (nameH < pillH) nameH = pillH;
                    }
                    float needsH = displayNeeds.Length > 0
                        ? DropUiPort.TextHeight(needsStyle, displayNeeds, innerW)
                        : 0f;
                    float blockH = padY * 2f + nameH + (needsH > 0f ? 1f * scale + needsH : 0f);
                    DropInfoSynergyRowLayout row = new DropInfoSynergyRowLayout();
                    row.y = y;
                    row.height = blockH;
                    row.nameHeight = nameH;
                    row.needsHeight = needsH;
                    row.item = syn;
                    layout.synergyRows.Add(row);
                    y += blockH + itemGap;
                }
                if (layout.synergyRows.Count > 0) y -= itemGap;
                if (!string.IsNullOrEmpty(visual.synergyMoreText))
                {
                    if (layout.synergyRows.Count > 0) y += 3f * scale;
                    layout.synergyMoreY = y;
                    layout.synergyMoreHeight = DropUiPort.TextHeight(port.BodyStyles.Hint, visual.synergyMoreText, width);
                    y += layout.synergyMoreHeight;
                }
            }

            // 4. 完整图鉴正文（保留段间距）
            if (!string.IsNullOrEmpty(visual.fullEntryText))
            {
                if (y > 0f) y += sectionGap;
                layout.fullEntrySectionY = y;
                layout.fullEntryHeaderHeight = headerLineHeight;
                y += headerLineHeight + headerMarginBottom;
                layout.fullEntryTextY = y;
                layout.fullEntryTextHeight = DropUiPort.TextHeight(port.dropInfoSubStyle, visual.fullEntryText, width);
                y += layout.fullEntryTextHeight;
            }

            // 5. 归属与 json 自定义物品备注
            if (!string.IsNullOrEmpty(visual.ownerNote) || !string.IsNullOrEmpty(visual.itemNote))
            {
                if (y > 0f) y += sectionGap;
                layout.notesY = y;
                y += 6f * scale;
                if (!string.IsNullOrEmpty(visual.ownerNote))
                {
                    layout.ownerNoteHeight = DropUiPort.TextHeight(port.dropInfoOwnerNoteStyle, visual.ownerNote, width);
                    y += layout.ownerNoteHeight;
                }
                if (!string.IsNullOrEmpty(visual.itemNote))
                {
                    if (layout.ownerNoteHeight > 0f) y += 3f * scale;
                    layout.itemNoteHeight = DropUiPort.TextHeight(port.BodyStyles.Hint, visual.itemNote, width);
                    y += layout.itemNoteHeight;
                }
            }

            layout.totalHeight = y;
            return layout;
        }

        internal static float PopulateStatRows(List<DropInfoStatRowLayout> rows, List<DropInfoStatItem> items,
            float innerWidth, float colWidth, float rowHeight, float rowGap,
            GUIStyle labelStyle, GUIStyle valueStyle, float scale)
        {
            float y = 0f;
            float minGap = 8f * scale;
            int index = 0;
            while (index < items.Count)
            {
                DropInfoStatItem first = items[index];
                bool firstWide = DropUiPort.MeasureWidth(labelStyle, first.label)
                    + DropUiPort.MeasureWidth(valueStyle, first.value) + minGap > colWidth;
                if (firstWide || index + 1 >= items.Count)
                {
                    rows.Add(new DropInfoStatRowLayout
                    {
                        y = y,
                        height = rowHeight,
                        fullSpan = true,
                        left = first
                    });
                    index += 1;
                }
                else
                {
                    DropInfoStatItem second = items[index + 1];
                    bool secondWide = DropUiPort.MeasureWidth(labelStyle, second.label)
                        + DropUiPort.MeasureWidth(valueStyle, second.value) + minGap > colWidth;
                    if (secondWide)
                    {
                        rows.Add(new DropInfoStatRowLayout
                        {
                            y = y,
                            height = rowHeight,
                            fullSpan = true,
                            left = first
                        });
                        index += 1;
                    }
                    else
                    {
                        rows.Add(new DropInfoStatRowLayout
                        {
                            y = y,
                            height = rowHeight,
                            fullSpan = false,
                            left = first,
                            right = second
                        });
                        index += 2;
                    }
                }
                y += rowHeight + rowGap;
            }
            if (rows.Count > 0) y -= rowGap;
            return y;
        }

        internal void SyncDropInfoRow(DropUiPort port, float scale)
        {
            PickupHighlightCandidate candidate;
            bool haveSelection = port.TryGetSelectedPickupHighlight(out candidate);
            PickupObject pickup = haveSelection ? candidate.pickup : null;
            // 拾取/销毁后当帧就不再画（不等下一次扫描）。
            tk2dBaseSprite shown = candidate.sprite;
            bool spriteVisible = shown != null && shown.renderer != null
                && shown.renderer.enabled && shown.color.a > DropUiPort.PickupMinAlpha;
            bool isGroundCandidate = candidate.native == null || candidate.native is PickupObject;
            bool childMeshVisible = pickup != null && shown != null
                && NativePickupSourceScanner.HasDrawnChildRenderer(isGroundCandidate ? pickup.transform : shown.transform, shown.renderer);
            bool drawn = pickup != null && shown != null
                && (spriteVisible || childMeshVisible)
                && shown.gameObject.activeInHierarchy;
            int signature = drawn ? port.ComputeDropInfoSignature(candidate) : 0;
            if (!drawn)
            {
                port.Row = null;
                port.dropInfoVisual = null;
                port.dropInfoVisualLayout = port.dropInfoPreviousLayout = null;
                port.dropInfoHeaderWidth = -1f;
                port.dropInfoSignature = 0;
                port.dropInfoLayoutScale = scale;
                return;
            }
            if (CanReuseRow(port.Row != null, port.dropInfoSignature, signature, port.dropInfoLayoutScale, scale)) return;
            if (port.dropInfoSignature != signature)
            {
                port.dropInfoScroll = Vector2.zero;
            }
            port.dropInfoSignature = signature;
            port.dropInfoLayoutScale = scale;
            try
            {
                // 名称按实际字宽限制；正文保留完整文本并换行。
                float textWidth = (MaxWidth - PanelPad * 2f
                    - IconSize - 10f) * scale;
                port.Row = port.BuildDropInfoRow(candidate, textWidth, scale);
                port.dropInfoVisual = port.BuildDropInfoVisual(port.Row);
                port.InjectGroundTeammateSynergies(pickup, port.dropInfoVisual);
                port.dropInfoVisualLayout = port.dropInfoPreviousLayout = null;
                port.dropInfoHeaderWidth = -1f;
                port.dropInfoBuilds++;
            }
            catch (Exception e)
            {
                port.Row = null;
                port.dropInfoVisual = null;
                port.dropInfoVisualLayout = port.dropInfoPreviousLayout = null;
                port.LogBoth("DROP-INFO build failed: " + e.GetType().Name + " " + e.Message);
            }
        }


        internal const float MaxWidth = 400f, PanelPad = 10f, PanelGap = 8f, TopOffset = 288f;

        internal interface IContext
        {
            int OwnerBucket(PickupObject pickup);
            string ShareKeyName();
            int TextGeneration { get; }
        }

        internal void Bounds(float scale, Vector2 origin, float teamBottom,
            out float pad, out float x, out float top, out float available, out float width)
        {
            pad = PanelPad * scale;
            x = origin.x + pad;
            top = origin.y + TopOffset * scale;
            if (teamBottom > 0f) top = origin.y + teamBottom + PanelGap * scale;
            available = Mathf.Max(0f, Screen.height - pad - top);
            width = Mathf.Min(MaxWidth * scale, Mathf.Max(0f, Screen.width - x - pad));
        }

        internal bool CanReuseRow(bool hasRow, int cachedSignature, int signature, float cachedScale, float scale)
        {
            return hasRow && cachedSignature == signature && Mathf.Abs(cachedScale - scale) < 0.001f;
        }

        internal bool HasIconKey(tk2dSpriteCollectionData cachedCollection, int cachedSpriteId,
            tk2dSpriteCollectionData collection, int spriteId)
        {
            return cachedCollection == collection && cachedSpriteId == spriteId;
        }


        internal int ComputeDropInfoSignature(EtgMultiplayerPlugin.PickupHighlightCandidate candidate, IContext host)
        {
            PickupObject pickup = candidate.pickup;
            int signature = 17;
            signature = signature * 31 + candidate.instanceId;
            signature = signature * 31 + pickup.PickupObjectId;
            tk2dSpriteCollectionData collection = candidate.sprite.Collection;
            signature = signature * 31 + (collection != null ? collection.GetInstanceID() : 0);
            signature = signature * 31 + candidate.sprite.spriteId;
            signature = signature * 31 + (int)pickup.quality;
            signature = signature * 31 + host.OwnerBucket(pickup);
            signature = signature * 31 + host.ShareKeyName().GetHashCode();
            Gun gun = pickup as Gun;
            if (gun != null) signature = signature * 31 + DropInfoDetails.GunStatsSignature(gun);
            signature = signature * 31 + DropInfoSynergySignature();
            ShopItemController shop = candidate.native as ShopItemController;
            if (shop != null) signature = signature * 31 + shop.ModifiedPrice;
            signature = signature * 31 + JournalEntry.ReloadDataSemaphore;
            signature = signature * 31 + host.TextGeneration;
            return signature;
        }


        // “已激活”跟着本端玩家的手持枪与协同索引变，不进签名的话换枪后卡片会停在旧状态。
        internal static int DropInfoSynergySignature()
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
            signature = HashDropInfoPlayerInventory(signature, primary);
            signature = HashDropInfoPlayerInventory(signature, secondary);
            return signature;
        }


        internal static int HashDropInfoPlayerInventory(int signature, PlayerController player)
        {
            if (player == null) return signature;
            if (player.inventory != null && player.inventory.AllGuns != null)
            {
                List<Gun> guns = player.inventory.AllGuns;
                signature = signature * 31 + guns.Count;
                for (int i = 0; i < guns.Count; i++)
                    if (guns[i] != null) signature = signature * 31 + guns[i].PickupObjectId;
            }
            if (player.passiveItems != null)
            {
                signature = signature * 31 + player.passiveItems.Count;
                for (int i = 0; i < player.passiveItems.Count; i++)
                    if (player.passiveItems[i] != null) signature = signature * 31 + player.passiveItems[i].PickupObjectId;
            }
            if (player.activeItems != null)
            {
                signature = signature * 31 + player.activeItems.Count;
                for (int i = 0; i < player.activeItems.Count; i++)
                    if (player.activeItems[i] != null) signature = signature * 31 + player.activeItems[i].PickupObjectId;
            }
            return signature;
        }

    }
}
