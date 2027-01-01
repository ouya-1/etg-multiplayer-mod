using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : EtgMultiplayer.DropInfoPanelPresentation.IContext, EtgMultiplayer.DropInfoDetails.ISynergyContext, EtgMultiplayer.InteractableInfo.IView
    {
        // ---- 尺寸（全部 × HudScale()）--------------------------------------
        // 行高取样式自身行高，给位图字形留下实际高度，避免裁掉下半截。
        private const float DropInfoPanelMaxWidth = DropInfoPanelPresentation.MaxWidth;
        private const float DropInfoPanelMaxHeight = 560f;
        private const float DropInfoPanelIconSize = 40f;
        private const float DropInfoPanelPad = DropInfoPanelPresentation.PanelPad;
        private const float DropInfoPanelGap = DropInfoPanelPresentation.PanelGap;          // 块与块间距；与下方提示框之间也用它
        private const float DropInfoSectionGap = 10f;
        private const float DropInfoScrollbarWidth = 8f;
        private const float DropInfoScrollbarGap = 6f;
        private const float DropInfoPanelTopOffset = DropInfoPanelPresentation.TopOffset;  // 量不到队伍血条时的回落锚点（见文件头）
        private const float DropInfoLogInterval = 10f;

        internal sealed class DropInfoRow
        {
            public int pickupId;
            public PickupObject pickup;
            public tk2dSpriteCollectionData collection;
            public int spriteId;
            public string name = "";
            private string iconInitial;
            internal string IconInitial
            {
                get
                {
                    if (iconInitial == null || iconInitial[0] != name[0]) iconInitial = name.Substring(0, 1);
                    return iconInitial;
                }
            }
            public string quality = "";
            public string type = "";
            public Color qualityColor = Color.white;
            public string stats = "";
            public string synergy = "";   // 原生协同表里与这件物品相关的条目（没有就不画）
            public string description = "";
            public string note = "";      // 归属（拿不到就不画）
            public string itemNote = "";  // dropinfo.json 的可选备注（没有就不画）
            public string shareHint = ""; // 仅日志/回归可读；绘制侧每帧重算
            public string fullName = "";  // 未裁剪的名称；面板更宽时按实际宽度重裁
            public float nameWidth = -1f;
            public float distance;
        }

        private sealed class DropInfoHeaderBadgeRect
        {
            public float x;
            public float y;
            public float width;
            public float height;
            public DropInfoBadge badge;
        }

        internal sealed class DropInfoStatRowLayout
        {
            public float y;
            public float height;
            public bool fullSpan;
            public DropInfoStatItem left;
            public DropInfoStatItem right;
        }

        internal sealed class DropInfoSynergyRowLayout
        {
            public float y;
            public float height;
            public float nameHeight;
            public float needsHeight;
            public DropInfoSynergyItem item;
        }

        internal sealed class DropInfoVisualLayout
        {
            public float width = -1f;
            public float scale = -1f;
            public bool Fits(float contentWidth, float hudScale)
            {
                return Mathf.Abs(width - contentWidth) < 0.5f && Mathf.Abs(scale - hudScale) < 0.001f;
            }

            public float totalHeight;
            public float summaryY;
            public float summaryHeight;
            public float summaryTextHeight;
            public float statsSectionY;
            public float statsHeaderHeight;
            public float primaryCardY;
            public float primaryCardHeight;
            public List<DropInfoStatRowLayout> primaryRows = new List<DropInfoStatRowLayout>();
            public float secondaryGridY;
            public float secondaryGridHeight;
            public List<DropInfoStatRowLayout> secondaryRows = new List<DropInfoStatRowLayout>();
            public float synergySectionY;
            public float synergyHeaderHeight;
            public List<DropInfoSynergyRowLayout> synergyRows = new List<DropInfoSynergyRowLayout>();
            public float synergyMoreY;
            public float synergyMoreHeight;
            public float fullEntrySectionY;
            public float fullEntryHeaderHeight;
            public float fullEntryTextY;
            public float fullEntryTextHeight;
            public float notesY;
            public float ownerNoteHeight;
            public float itemNoteHeight;
        }

        private DropInfoRow dropInfoRow;
        private sealed class DropInfoPanelState
        {
            internal string tagTitle, tag, scrollLabel, scrollCue, cycleHint, footer;
            internal int tagCount, tagSelection;
            internal KeyCode hideKey;
            internal bool english;
            internal DropInfoVisualModel dropInfoVisual;
            internal DropInfoVisualLayout dropInfoVisualLayout, dropInfoPreviousLayout;
            internal readonly List<DropInfoHeaderBadgeRect> dropInfoHeaderBadges = new List<DropInfoHeaderBadgeRect>();
            internal float dropInfoHeaderWidth = -1f;
            internal float dropInfoHeaderScale = -1f;
            internal float dropInfoHeaderNameWidth = -1f;
            internal float dropInfoHeaderNameHeight;
            internal float dropInfoHeaderBadgesHeight;
            internal string dropInfoHeaderDisplayName = "";
            internal int dropInfoSignature = -1;
            internal float dropInfoLayoutScale = -1f;
            internal float dropInfoStyleScale = -1f;
            internal int dropInfoTextStyleGeneration = -1;
            internal Vector2 dropInfoScroll;
            internal tk2dSpriteCollectionData dropInfoIconCollection;
            internal int dropInfoIconSpriteId = -1;
            internal SettlementIcon dropInfoCurrentIcon;
            internal bool dropInfoIconResolved;
            internal readonly EtgMultiplayer.DropInfoPanelPresentation Presentation = new EtgMultiplayer.DropInfoPanelPresentation();
            internal GUIStyle dropInfoTitleStyle;
            internal GUIStyle dropInfoQualityStyle;
            internal GUIStyle dropInfoSubStyle;
            internal GUIStyle dropInfoSectionStyle;
            internal GUIStyle dropInfoStatLabelStyle;
            internal GUIStyle dropInfoStatValueStyle;
            internal GUIStyle dropInfoStatPrimaryValueStyle;
            internal GUIStyle dropInfoSynergyNameStyle;
            internal GUIStyle dropInfoSynergyNeedsStyle;
            internal GUIStyle dropInfoSynergyActiveNameStyle;
            internal GUIStyle dropInfoSynergyActiveNeedsStyle;
            internal GUIStyle dropInfoOwnerNoteStyle;
            internal GUIStyle dropInfoShareStyle;
            internal GUIStyle dropInfoScrollTrackStyle;
            internal long dropInfoBuilds, dropInfoDraws, dropInfoIconMissing;
            internal float dropInfoLogAt;
            internal bool dropInfoVisible;
            internal long dropInfoAppearLogs, dropInfoDisappearLogs;
        }

        private readonly DropInfoPanelState dropInfoState = new DropInfoPanelState();
        private readonly InteractableInfo interactableInfo = new InteractableInfo();
        private InteractableInfo.BodyStyles dropInfoBodyStyles;
        private GUIStyle dropInfoNameStyle, dropInfoIconFallbackStyle;
        private GUIStyle dropInfoBadgeStyle, dropInfoScrollCueStyle;
        private int dropInfoRectX, dropInfoRectY, dropInfoRectW, dropInfoRectH;
        private int dropInfoScreenW, dropInfoScreenH;
        private EtgMultiplayer.DropInfoPanelPresentation dropInfoPresentation { get { return dropInfoState.Presentation; } }
        private float dropInfoRectScale { get { return dropInfoPresentation.RectScale; } set { dropInfoPresentation.RectScale = value; } }
        private const int DropInfoTransitionLogCap = 8;

        bool InteractableInfo.IView.IsChinese { get { return UiLanguageIsChinese(); } }
        string InteractableInfo.IView.Text(string english, string chinese) { return MenuText(english, chinese); }
        ShrineKind InteractableInfo.IView.ShrineKindOf(Component component) { return ShrineRules.Classify(ShrineMarkersOf(component)); }
        float InteractableInfo.IView.LineHeight(GUIStyle style) { return DropInfoLineHeight(style); }
        float InteractableInfo.IView.TextWidth(GUIStyle style, string text) { return MeasureDropInfoWidth(style, text); }
        float InteractableInfo.IView.TextHeight(GUIStyle style, string text, float width) { return DropInfoTextHeight(style, text, width); }
        string InteractableInfo.IView.FitTitle(string text, float width, float height) { return FitDropInfoMultiline(text, width, height); }
        string InteractableInfo.IView.HideHint() { return DropInfoHideHintText(); }
        void InteractableInfo.IView.Record(Rect panel, float scale)
        {
            RecordDropInfoRect(Mathf.RoundToInt(panel.x), Mathf.RoundToInt(panel.y),
                Mathf.RoundToInt(panel.width), Mathf.RoundToInt(panel.height), scale);
        }
        void InteractableInfo.IView.Bounds(float scale, out float pad, out float x, out float top, out float available, out float width)
        {
            DropInfoPanelBounds(scale, out pad, out x, out top, out available, out width);
        }

        private void DrawDropInfoPanel()
        {
            float scale = HudScale();
            if (!DropInfoPanelGate())
            {
                ClearDropInfoIcon();
                dropInfoState.dropInfoVisible = false;
                RecordDropInfoRect(0, 0, 0, 0, scale);
                EmitDropInfoLine();
                return;
            }
            // 名称和表头按实际样式测量，先建样式再同步选中行。
            EnsureDropInfoStyles(scale);
            SyncDropInfoRow(scale);
            if (dropInfoRow == null)
            {
                ClearDropInfoIcon();
                if (dropInfoState.dropInfoVisible)
                {
                    dropInfoState.dropInfoVisible = false;
                    if (dropInfoState.dropInfoDisappearLogs < DropInfoTransitionLogCap)
                    {
                        dropInfoState.dropInfoDisappearLogs++;
                        LogBoth("DROP-INFO off reason=no-candidate");
                    }
                }
                if (!interactableInfo.Draw(this, scale, dropInfoNameStyle, dropInfoBadgeStyle, dropInfoBodyStyles))
                    RecordDropInfoRect(0, 0, 0, 0, scale);
                EmitDropInfoLine();
                return;
            }
            if (dropInfoState.dropInfoVisual == null)
            {
                dropInfoState.dropInfoVisual = BuildDropInfoVisual(dropInfoRow);
                InjectTeammateSynergiesIntoGroundDropInfo(dropInfoRow != null ? dropInfoRow.pickup : null, dropInfoState.dropInfoVisual);
            }
            dropInfoState.dropInfoDraws++;

            float pad, x, top, available, width;
            DropInfoPanelBounds(scale, out pad, out x, out top, out available, out width);
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            if (width < 180f * scale || available < 90f * scale)
            {
                ClearDropInfoIcon();
                RecordDropInfoRect(0, 0, 0, 0, scale);
                EmitDropInfoLine();
                return;
            }

            float iconSize = DropInfoPanelIconSize * scale;
            float iconGap = 10f * scale;
            float textWidth = Mathf.Max(40f, width - pad * 2f - iconSize - iconGap);
            string topRightTag = DropInfoHeaderTag();
            float tagChipWidth = topRightTag.Length > 0
                ? MeasureDropInfoWidth(dropInfoBadgeStyle, topRightTag) + 12f * scale
                : 0f;
            float tagHeight = topRightTag.Length > 0
                ? DropInfoLineHeight(dropInfoBadgeStyle) + 2f * scale
                : 0f;
            float nameWidth = tagChipWidth > 0f
                ? Mathf.Max(48f * scale, textWidth - tagChipWidth - 6f * scale)
                : textWidth;
            SyncDropInfoHeader(textWidth, nameWidth, scale);

            float badgesGap = dropInfoState.dropInfoHeaderBadges.Count > 0 ? 4f * scale : 0f;
            float headerTextHeight = dropInfoState.dropInfoHeaderNameHeight + badgesGap + dropInfoState.dropInfoHeaderBadgesHeight;
            float headerContentHeight = Mathf.Max(iconSize, headerTextHeight);
            float headerBottomPad = 8f * scale;
            float headerBandHeight = pad + headerContentHeight + headerBottomPad;

            float hintHeight = DropInfoLineHeight(dropInfoBodyStyles.Hint);
            float scrollCueHeight = DropInfoLineHeight(dropInfoScrollCueStyle) + 6f * scale;
            bool showCycleHint = pickupHighlightCandidates.Count >= 2;
            // 共享提示随“倒地/暂停/待共享”实时变化；行对象只在选中变化时重建，所以这里每帧重算，
            // 缓存一份会在状态变化后继续显示旧的“F 共享”。
            string shareHint = dropInfoRow.pickup != null
                ? DropInfoShareHintText(dropInfoRow.pickup) : "";
            if (available < 150f * scale)
            {
                showCycleHint = false;
                shareHint = "";
            }
            float shareTextWidth = width - pad * 2f - 4f * unit;
            float shareGap = shareHint.Length > 0 ? DropInfoPanelGap * scale : 0f;
            float shareBoxHeight = shareHint.Length > 0
                ? DropInfoTextHeight(dropInfoState.dropInfoShareStyle, shareHint, shareTextWidth) + pad * 1.4f
                : 0f;

            float bodyTopGap = 8f * scale;
            float cycleFooterHeight = showCycleHint ? hintHeight + 10f * scale : 0f;
            float baseChrome = headerBandHeight + unit + bodyTopGap
                + (showCycleHint ? cycleFooterHeight : pad);
            float maxPanelHeight = Mathf.Min(available - shareGap - shareBoxHeight, DropInfoPanelMaxHeight * scale);
            float fullWidth = Mathf.Max(40f, width - pad * 2f);
            DropInfoLayoutDetails(fullWidth, scale);

            float bodyTotal = dropInfoState.dropInfoVisualLayout != null ? dropInfoState.dropInfoVisualLayout.totalHeight : 0f;
            float scrollbarReserve = (DropInfoScrollbarWidth + DropInfoScrollbarGap) * scale;
            bool needsScroll = bodyTotal > (maxPanelHeight - baseChrome - 1f);
            if (needsScroll)
            {
                float narrowedWidth = Mathf.Max(40f, fullWidth - scrollbarReserve);
                DropInfoLayoutDetails(narrowedWidth, scale);
                bodyTotal = dropInfoState.dropInfoVisualLayout != null ? dropInfoState.dropInfoVisualLayout.totalHeight : 0f;
            }
            else
            {
                scrollCueHeight = 0f;
            }

            float minDetails = DropInfoLineHeight(dropInfoState.dropInfoSubStyle) * 2f;
            if (maxPanelHeight < baseChrome + scrollCueHeight + minDetails)
            {
                ClearDropInfoIcon();
                RecordDropInfoRect(0, 0, 0, 0, scale);
                EmitDropInfoLine();
                return;
            }

            float height = Mathf.Min(maxPanelHeight,
                baseChrome + scrollCueHeight + bodyTotal + 2f * scale);
            Rect panel = new Rect(x, top, width, height);
            RecordDropInfoRect(Mathf.RoundToInt(panel.x), Mathf.RoundToInt(panel.y),
                Mathf.RoundToInt(panel.width), Mathf.RoundToInt(panel.height), scale);

            // 主卡片外框 + 顶栏暗带 + 底部分隔线
            UiTheme.Panel(panel, UiTheme.WithAlpha(UiTheme.Surface, 0.96f), UiTheme.Brass, scale);
            Rect headerBand = new Rect(panel.x + 2f * unit, panel.y + 2f * unit,
                panel.width - 4f * unit, Mathf.Max(0f, headerBandHeight - 2f * unit));
            UiTheme.Fill(headerBand, UiTheme.WithAlpha(UiTheme.Band, 0.94f));
            UiTheme.Fill(new Rect(panel.x + 2f * unit, panel.y + headerBandHeight,
                panel.width - 4f * unit, unit), UiTheme.Line);

            // 品质边框图标槽位（先画底座与描边，保持 DrawDropInfoIcon 内部逻辑不变）
            float iconTop = panel.y + pad + Mathf.Max(0f, (headerContentHeight - iconSize) * 0.5f);
            Rect iconSlot = new Rect(panel.x + pad, iconTop, iconSize, iconSize);
            UiTheme.Fill(iconSlot, UiTheme.Backdrop);
            UiTheme.Frame(iconSlot, UiTheme.WithAlpha(dropInfoRow.qualityColor, 0.85f), unit);
            float inset = 3f * scale;
            DrawDropInfoIcon(dropInfoRow, new Rect(iconSlot.x + inset, iconSlot.y + inset,
                Mathf.Max(4f, iconSlot.width - inset * 2f),
                Mathf.Max(4f, iconSlot.height - inset * 2f)));

            // 顶栏物品名称 + 右上角序号/标题芯片 + 内联徽章
            float textX = iconSlot.xMax + iconGap;
            float textTop = panel.y + pad + Mathf.Max(0f, (headerContentHeight - headerTextHeight) * 0.5f);
            if (topRightTag.Length > 0)
            {
                Rect tagRect = new Rect(panel.xMax - pad - tagChipWidth, textTop, tagChipWidth, tagHeight);
                UiTheme.Fill(tagRect, UiTheme.SurfaceRaised);
                UiTheme.Frame(tagRect, UiTheme.Border, unit);
                UiSkin.ShadowLabel(tagRect, topRightTag, dropInfoBadgeStyle);
            }
            dropInfoNameStyle.normal.textColor = dropInfoRow.qualityColor;
            UiSkin.ShadowLabel(new Rect(textX, textTop, nameWidth, dropInfoState.dropInfoHeaderNameHeight),
                dropInfoState.dropInfoHeaderDisplayName, dropInfoNameStyle);
            DrawDropInfoHeaderBadges(textX, textTop + dropInfoState.dropInfoHeaderNameHeight + badgesGap, unit, scale);

            // 可滚动详情区
            float viewportTop = panel.y + headerBandHeight + unit + bodyTopGap;
            float footerStart = panel.yMax - (showCycleHint ? cycleFooterHeight : pad);
            float scrollCueTop = footerStart - scrollCueHeight;
            float viewportHeight = Mathf.Max(0f,
                (needsScroll ? scrollCueTop - 2f * scale : footerStart) - viewportTop);
            Rect viewport = new Rect(panel.x + pad, viewportTop, fullWidth, viewportHeight);
            DrawDropInfoDescription(viewport, scale);

            // 滚动提示条
            if (needsScroll && scrollCueHeight > 0f)
            {
                Rect cueRect = new Rect(panel.x + pad, scrollCueTop, fullWidth, scrollCueHeight);
                UiTheme.Fill(cueRect, UiTheme.WithAlpha(UiTheme.Band, 0.85f));
                float maxScroll = Mathf.Max(0f, bodyTotal - viewportHeight);
                bool canScrollDown = dropInfoState.dropInfoScroll.y < maxScroll - 2f;
                string cueText;
                if (canScrollDown)
                {
                    string label = DropInfoTextLabel(DropInfoLabel.Scroll);
                    if (dropInfoState.scrollCue == null || label != dropInfoState.scrollLabel)
                    {
                        dropInfoState.scrollLabel = label;
                        dropInfoState.scrollCue = "▼ " + label;
                    }
                    cueText = dropInfoState.scrollCue;
                }
                else cueText = MenuText("▲ End of Entry", "▲ 已到底部");
                dropInfoScrollCueStyle.normal.textColor = canScrollDown
                    ? (Color)UiTheme.Brass : (Color)UiTheme.Faint;
                UiSkin.ShadowLabel(cueRect, cueText, dropInfoScrollCueStyle);
            }

            // 底部提示栏（多候选切换 + 快捷键隐藏提示）
            if (showCycleHint)
            {
                UiTheme.Fill(new Rect(panel.x + pad, footerStart, fullWidth, unit), UiTheme.Line);
                Rect cycleRect = new Rect(panel.x + pad, footerStart + 4f * scale, fullWidth, hintHeight);
                dropInfoBodyStyles.Hint.normal.textColor = UiTheme.Muted;
                string cycleHint = DropInfoTextCycleHint();
                KeyCode hideKey = DropInfoToggleKey;
                bool english = DropInfoIsEnglish();
                if (cycleHint != dropInfoState.cycleHint || hideKey != dropInfoState.hideKey || english != dropInfoState.english)
                {
                    string hideHint = DropInfoHideHintText();
                    dropInfoState.hideKey = hideKey;
                    dropInfoState.english = english;
                    dropInfoState.cycleHint = cycleHint;
                    dropInfoState.footer = !string.IsNullOrEmpty(hideHint) ? cycleHint + " · " + hideHint : cycleHint;
                }
                UiSkin.ShadowLabel(cycleRect, dropInfoState.footer, dropInfoBodyStyles.Hint);
            }

            // 实时 F 共享浮框
            if (shareHint.Length > 0)
            {
                Rect shareBox = new Rect(panel.x, panel.yMax + shareGap,
                    panel.width, shareBoxHeight);
                UiTheme.Panel(shareBox, UiTheme.WithAlpha(UiTheme.SurfaceRaised, 0.96f),
                    UiTheme.BrassBright, scale);
                UiTheme.Fill(new Rect(shareBox.x + 4f * unit, shareBox.y + 4f * unit,
                    2f * unit, shareBox.height - 8f * unit), UiTheme.BrassBright);
                UiSkin.ShadowLabel(new Rect(shareBox.x + pad + 4f * unit,
                    shareBox.y + pad * 0.7f,
                    shareTextWidth,
                    shareBox.height - pad * 1.4f), shareHint, dropInfoState.dropInfoShareStyle);
            }

            if (!dropInfoState.dropInfoVisible)
            {
                dropInfoState.dropInfoVisible = true;
                if (dropInfoState.dropInfoAppearLogs < DropInfoTransitionLogCap)
                {
                    dropInfoState.dropInfoAppearLogs++;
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
            if (!DropInfoEnabled) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || gm.IsPaused) return false;
            // 调试窗口固定在 (12,12)，与卡片同角 ⇒ 打开时整块跳过；结算页是全屏遮罩 ⇒ 也跳过。
            if (Minimap.HasInstance && Minimap.Instance != null && Minimap.Instance.IsFullscreen) return false;
            if (personalPauseActive) return false;
            if (AmmonomiconController.HasInstance && AmmonomiconController.Instance != null
                && (AmmonomiconController.Instance.IsOpen || AmmonomiconController.Instance.IsOpening)) return false;
            if (GameManager.IsBossIntro || clientBossIntro || bossDeathView != null || seqPastOverlayPhase == SeqPastOverlayPhase.Opaque) return false;
            if (GameUIRoot.HasInstance && GameUIRoot.Instance != null && !GameUIRoot.Instance.IsCoreUIVisible()) return false;
            return !panelOpen && !settlementPending && !settlementFinalized;
        }

        private string DropInfoHeaderTag()
        {
            string customTitle = DropInfoTextTitle();
            int count = pickupHighlightCandidates.Count;
            if (dropInfoState.tag != null && count == dropInfoState.tagCount && pickupHighlightSelection == dropInfoState.tagSelection
                && customTitle == dropInfoState.tagTitle) return dropInfoState.tag;
            dropInfoState.tagTitle = customTitle;
            dropInfoState.tagCount = count;
            dropInfoState.tagSelection = pickupHighlightSelection;
            bool hasCustomTitle = !string.IsNullOrEmpty(customTitle) && customTitle != "掉落物" && customTitle != "Drop";
            string selection = count >= 2 ? DropInfoSelectionText() : "";
            dropInfoState.tag = !hasCustomTitle ? selection : selection.Length == 0 ? customTitle : customTitle + " · " + selection;
            return dropInfoState.tag;
        }

        private DropInfoVisualModel BuildDropInfoVisual(DropInfoRow row)
        {
            DropInfoVisualLabels labels = new DropInfoVisualLabels();
            labels.typeLabel = DropInfoTextTypeLabel();
            labels.qualityLabel = DropInfoTextQualityLabel();
            labels.summaryLabel = DropInfoTextLabel(DropInfoLabel.Summary);
            labels.gunSummaryLabel = DropInfoTextGunSummary();
            labels.descriptionLabel = DropInfoTextLabel(DropInfoLabel.Description);
            labels.estimatedLabel = DropInfoTextEstimated();
            labels.damageLabel = DropInfoTextDamage();
            labels.magazineLabel = DropInfoTextMagazine();
            labels.reserveAmmoLabel = DropInfoTextReserveAmmo();
            labels.reloadLabel = DropInfoTextReload();
            labels.fireIntervalLabel = DropInfoTextFireInterval();
            labels.burstLabel = DropInfoTextBurst();
            labels.burstIntervalLabel = DropInfoTextBurstInterval();
            labels.chargeLabel = DropInfoTextCharge();
            labels.projectileSpeedLabel = DropInfoTextProjectileSpeed();
            labels.rangeLabel = DropInfoTextRange();
            labels.knockbackLabel = DropInfoTextKnockback();
            labels.spreadLabel = DropInfoTextSpread();
            labels.modulesLabel = DropInfoTextModules();
            labels.priceLabel = DropInfoTextPrice();
            labels.saleLabel = DropInfoTextSale();
            labels.unsellableLabel = DropInfoTextUnsellable();
            labels.usesLabel = DropInfoTextUses();
            labels.roomCooldownLabel = DropInfoTextRoomCooldown();
            labels.timeCooldownLabel = DropInfoTextTimeCooldown();
            labels.damageCooldownLabel = DropInfoTextDamageCooldown();
            labels.synergyLabel = DropInfoTextSynergy();
            labels.synergyMoreLabel = DropInfoTextSynergyMore();
            labels.synergyActiveLabel = DropInfoTextSynergyActive();
            return DropInfoVisualParser.Parse(row.quality, row.type, row.stats, row.synergy,
                row.description, row.note, row.itemNote, labels);
        }

        private void SyncDropInfoHeader(float badgeMaxWidth, float nameWidth, float scale)
        {
            if (dropInfoRow == null) return;
            if (dropInfoState.dropInfoVisual == null)
            {
                dropInfoState.dropInfoVisual = BuildDropInfoVisual(dropInfoRow);
                InjectTeammateSynergiesIntoGroundDropInfo(dropInfoRow.pickup, dropInfoState.dropInfoVisual);
            }
            if (Mathf.Abs(dropInfoState.dropInfoHeaderWidth - badgeMaxWidth) < 0.5f
                && Mathf.Abs(dropInfoState.dropInfoHeaderNameWidth - nameWidth) < 0.5f
                && Mathf.Abs(dropInfoState.dropInfoHeaderScale - scale) < 0.001f)
            {
                return;
            }
            dropInfoState.dropInfoHeaderWidth = badgeMaxWidth;
            dropInfoState.dropInfoHeaderNameWidth = nameWidth;
            dropInfoState.dropInfoHeaderScale = scale;

            dropInfoRow.nameWidth = nameWidth;
            dropInfoRow.name = FitDropInfoText(dropInfoRow.fullName, nameWidth, 16f * scale);
            float twoLineMax = DropInfoLineHeight(dropInfoNameStyle) * 2f + 2f * scale;
            dropInfoState.dropInfoHeaderDisplayName = FitDropInfoMultiline(dropInfoRow.fullName, nameWidth, twoLineMax);
            dropInfoState.dropInfoHeaderNameHeight = DropInfoTextHeight(dropInfoNameStyle, dropInfoState.dropInfoHeaderDisplayName, nameWidth);

            dropInfoState.dropInfoHeaderBadges.Clear();
            float chipPadX = 6f * scale;
            float chipGapX = 4f * scale;
            float chipGapY = 3f * scale;
            float chipHeight = DropInfoLineHeight(dropInfoBadgeStyle) + 2f * scale;
            float cursorX = 0f;
            float cursorY = 0f;
            for (int i = 0; i < dropInfoState.dropInfoVisual.badges.Count; i++)
            {
                DropInfoBadge badge = dropInfoState.dropInfoVisual.badges[i];
                float chipWidth = Mathf.Min(badgeMaxWidth,
                    MeasureDropInfoWidth(dropInfoBadgeStyle, badge.text) + chipPadX * 2f);
                if (cursorX > 0f && cursorX + chipWidth > badgeMaxWidth + 0.5f)
                {
                    cursorX = 0f;
                    cursorY += chipHeight + chipGapY;
                }
                DropInfoHeaderBadgeRect placement = new DropInfoHeaderBadgeRect();
                placement.x = cursorX;
                placement.y = cursorY;
                placement.width = chipWidth;
                placement.height = chipHeight;
                placement.badge = badge;
                dropInfoState.dropInfoHeaderBadges.Add(placement);
                cursorX += chipWidth + chipGapX;
            }
            dropInfoState.dropInfoHeaderBadgesHeight = dropInfoState.dropInfoHeaderBadges.Count > 0 ? cursorY + chipHeight : 0f;
        }

        private string FitDropInfoMultiline(string text, float width, float maxHeight)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (DropInfoTextHeight(dropInfoNameStyle, text, width) <= maxHeight + 0.5f) return text;
            string ellipsis = DropInfoTextEllipsis();
            int low = 0, high = text.Length;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                string candidate = text.Substring(0, middle) + ellipsis;
                if (DropInfoTextHeight(dropInfoNameStyle, candidate, width) <= maxHeight + 0.5f)
                    low = middle;
                else
                    high = middle - 1;
            }
            return text.Substring(0, low) + ellipsis;
        }

        private void DrawDropInfoHeaderBadges(float startX, float startY, float unit, float scale)
        {
            if (dropInfoRow == null) return;
            for (int i = 0; i < dropInfoState.dropInfoHeaderBadges.Count; i++)
            {
                DropInfoHeaderBadgeRect item = dropInfoState.dropInfoHeaderBadges[i];
                Rect rect = new Rect(startX + item.x, startY + item.y, item.width, item.height);
                Color fill, border, ink;
                DropInfoBadgeColors(item.badge.tone, dropInfoRow.qualityColor, out fill, out border, out ink);
                UiTheme.Fill(rect, fill);
                UiTheme.Frame(rect, border, unit);
                dropInfoBadgeStyle.normal.textColor = ink;
                UiSkin.ShadowLabel(rect, item.badge.text, dropInfoBadgeStyle);
            }
            dropInfoBadgeStyle.normal.textColor = UiTheme.BrassBright;
        }

        private static void DropInfoBadgeColors(DropInfoBadgeTone tone, Color qualityColor,
            out Color fill, out Color border, out Color ink)
        {
            switch (tone)
            {
                case DropInfoBadgeTone.Quality:
                    fill = Color.Lerp(UiTheme.Backdrop, qualityColor, 0.22f);
                    border = UiTheme.WithAlpha(qualityColor, 0.85f);
                    ink = qualityColor;
                    return;
                case DropInfoBadgeTone.Accent:
                    fill = Color.Lerp(UiTheme.Backdrop, UiTheme.Sky, 0.16f);
                    border = UiTheme.WithAlpha(UiTheme.Sky, 0.65f);
                    ink = UiTheme.Sky;
                    return;
                case DropInfoBadgeTone.Gold:
                    fill = UiTheme.BrassDeep;
                    border = UiTheme.Brass;
                    ink = UiTheme.BrassBright;
                    return;
                case DropInfoBadgeTone.Muted:
                    fill = UiTheme.Band;
                    border = UiTheme.Border;
                    ink = UiTheme.Muted;
                    return;
                default:
                    fill = UiTheme.SurfaceRaised;
                    border = UiTheme.Line;
                    ink = UiTheme.Ink;
                    return;
            }
        }

        private void DropInfoLayoutDetails(float contentWidth, float scale)
        {
            dropInfoPresentation.DropInfoLayoutDetails(new EtgMultiplayer.EtgMultiplayerPlugin.DropUiPort(this), contentWidth, scale);
        }

        private DropInfoVisualLayout BuildDropInfoVisualLayout(EtgMultiplayer.DropInfoVisualModel visual, float width, float scale)
        {
            return dropInfoPresentation.BuildDropInfoVisualLayout(new EtgMultiplayer.EtgMultiplayerPlugin.DropUiPort(this), visual, width, scale);
        }

        private static float PopulateStatRows(System.Collections.Generic.List<DropInfoStatRowLayout> rows, System.Collections.Generic.List<EtgMultiplayer.DropInfoStatItem> items,
            float innerWidth, float colWidth, float rowHeight, float rowGap,
            UnityEngine.GUIStyle labelStyle, UnityEngine.GUIStyle valueStyle, float scale)
        {
            return EtgMultiplayer.DropInfoPanelPresentation.PopulateStatRows(rows, items, innerWidth, colWidth, rowHeight, rowGap, labelStyle, valueStyle, scale);
        }


        private void DrawDropInfoDescription(Rect viewport, float scale)
        {
            // 先按现有高度判断要不要滚动条；滚动条占宽后由布局函数按新宽度重算。
            float baseContentHeight = dropInfoState.dropInfoVisualLayout != null ? dropInfoState.dropInfoVisualLayout.totalHeight : 0f;
            bool needsScrollbar = baseContentHeight > viewport.height + 1f;
            float scrollbarReserve = (DropInfoScrollbarWidth + DropInfoScrollbarGap) * scale;
            float contentWidth = Mathf.Max(1f, viewport.width - (needsScrollbar ? scrollbarReserve : 0f));
            DropInfoLayoutDetails(contentWidth, scale);
            DropInfoVisualLayout layout = dropInfoState.dropInfoVisualLayout;
            DropInfoVisualModel visual = dropInfoState.dropInfoVisual;
            float contentHeight = layout != null ? layout.totalHeight : 0f;
            bool scrolling = contentHeight > viewport.height + 1f;
            if (!scrolling) dropInfoState.dropInfoScroll = Vector2.zero;
            if (scrolling)
            {
                float trackWidth = DropInfoScrollbarWidth * scale;
                Rect trackRect = new Rect(viewport.xMax - trackWidth, viewport.y, trackWidth, viewport.height);
                if (Event.current.type == EventType.ScrollWheel && viewport.Contains(Event.current.mousePosition))
                {
                    dropInfoState.dropInfoScroll.y += Event.current.delta.y * DropInfoLineHeight(dropInfoState.dropInfoSubStyle) * 1.8f;
                    Event.current.Use();
                }
                dropInfoState.dropInfoScroll.y = GUI.VerticalScrollbar(trackRect, dropInfoState.dropInfoScroll.y, viewport.height,
                    0f, contentHeight, dropInfoState.dropInfoScrollTrackStyle);
                dropInfoState.dropInfoScroll.y = Mathf.Clamp(dropInfoState.dropInfoScroll.y, 0f, contentHeight - viewport.height);
                DrawDropInfoScrollbarVisual(trackRect, dropInfoState.dropInfoScroll.y, viewport.height, contentHeight, scale);
            }
            GUI.BeginScrollView(viewport, dropInfoState.dropInfoScroll, new Rect(0f, 0f, contentWidth,
                contentHeight), GUIStyle.none, GUIStyle.none);
            if (layout != null && visual != null)
            {
                DrawDropInfoVisualBody(visual, layout, scale);
            }
            GUI.EndScrollView();
        }

        private static void DrawDropInfoScrollbarVisual(Rect trackRect, float scrollY, float viewHeight,
            float contentHeight, float scale)
        {
            if (contentHeight <= viewHeight || trackRect.height <= 4f) return;
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            UiTheme.Fill(trackRect, UiTheme.WithAlpha(UiTheme.Band, 0.92f));
            UiTheme.Frame(trackRect, UiTheme.Line, unit);

            float innerTop = trackRect.y + unit;
            float innerHeight = Mathf.Max(4f, trackRect.height - unit * 2f);
            float ratio = Mathf.Clamp01(viewHeight / contentHeight);
            float thumbHeight = Mathf.Min(innerHeight, Mathf.Max(18f * scale, innerHeight * ratio));
            float scrollMax = Mathf.Max(1f, contentHeight - viewHeight);
            float scrollFrac = Mathf.Clamp01(scrollY / scrollMax);
            float thumbY = innerTop + (innerHeight - thumbHeight) * scrollFrac;
            Rect thumbRect = new Rect(trackRect.x + unit, thumbY,
                Mathf.Max(2f, trackRect.width - unit * 2f), thumbHeight);
            bool hover = Event.current != null && trackRect.Contains(Event.current.mousePosition);
            UiTheme.Fill(thumbRect, hover ? UiTheme.Brass : UiTheme.Border);
        }

        private void DrawDropInfoVisualBody(DropInfoVisualModel visual, DropInfoVisualLayout layout, float scale)
        {
            float width = layout.width;
            float unit = Mathf.Max(1f, Mathf.Round(scale));

            // 1. 简介高亮条
            if (layout.summaryHeight > 0f)
            {
                Rect box = new Rect(0f, layout.summaryY, width, layout.summaryHeight);
                UiTheme.Fill(box, UiTheme.WithAlpha(UiTheme.Band, 0.95f));
                UiTheme.Fill(new Rect(box.x, box.y, 2f * unit, box.height), UiTheme.Brass);
                float padX = 8f * scale;
                float padY = 5f * scale;
                UiSkin.ShadowLabel(new Rect(padX, box.y + padY,
                    Mathf.Max(20f, width - padX - 6f * scale), layout.summaryTextHeight),
                    visual.summaryText, dropInfoBodyStyles.Summary);
            }

            // 2. 属性区
            if (visual.HasStats)
            {
                string statsHeader = visual.hasEstimatedDps
                    ? MenuText("Stats · ", "属性 · ") + DropInfoTextEstimated()
                    : MenuText("Stats", "属性");
                DrawDropInfoSectionHeader(layout.statsSectionY, width, layout.statsHeaderHeight,
                    statsHeader, unit, scale);

                if (layout.primaryCardHeight > 0f && layout.primaryRows.Count > 0)
                {
                    Rect card = new Rect(0f, layout.primaryCardY, width, layout.primaryCardHeight);
                    UiTheme.Fill(card, UiTheme.WithAlpha(UiTheme.Band, 0.95f));
                    UiTheme.Frame(card, UiTheme.Line, unit);
                    DrawDropInfoStatGrid(card.x + 8f * scale, card.y + 6f * scale,
                        Mathf.Max(40f, card.width - 16f * scale), layout.primaryRows,
                        dropInfoState.dropInfoStatPrimaryValueStyle, false, unit, scale);
                }

                if (layout.secondaryGridHeight > 0f && layout.secondaryRows.Count > 0)
                {
                    DrawDropInfoStatGrid(4f * scale, layout.secondaryGridY,
                        Mathf.Max(40f, width - 8f * scale), layout.secondaryRows,
                        dropInfoState.dropInfoStatValueStyle, true, unit, scale);
                }
            }

            // 3. 协同区
            if (visual.HasSynergies)
            {
                DrawDropInfoSectionHeader(layout.synergySectionY, width, layout.synergyHeaderHeight,
                    DropInfoTextSynergy(), unit, scale);
                for (int i = 0; i < layout.synergyRows.Count; i++)
                {
                    DropInfoSynergyRowLayout row = layout.synergyRows[i];
                    DropInfoSynergyItem syn = row.item;
                    bool isExchange = syn.IsTeammateExchange;
                    bool highlighted = syn.active || isExchange;
                    Color accentColor = syn.active ? (Color)UiTheme.Mint : (Color)UiTheme.Sky;
                    float padLeft = highlighted ? 8f * scale : 2f * scale;
                    float padRight = highlighted ? 6f * scale : 2f * scale;
                    float padY = highlighted ? 4f * scale : 1f * scale;
                    float innerW = Mathf.Max(30f, width - padLeft - padRight);
                    if (highlighted)
                    {
                        Rect synBox = new Rect(0f, row.y, width, row.height);
                        UiTheme.Fill(synBox, Color.Lerp(UiTheme.Band, accentColor, isExchange ? 0.16f : 0.14f));
                        UiTheme.Fill(new Rect(synBox.x, synBox.y, 2f * unit, synBox.height), accentColor);
                    }
                    string badgeText = syn.active ? DropInfoTextSynergyActive() : (isExchange ? syn.teammateBadge : "");
                    float badgeW = badgeText.Length > 0
                        ? MeasureDropInfoWidth(dropInfoBadgeStyle, badgeText) + 10f * scale
                        : 0f;
                    if (highlighted && badgeW > 0f)
                    {
                        float pillH = DropInfoLineHeight(dropInfoBadgeStyle) + 1f * scale;
                        Rect pillRect = new Rect(width - padRight - badgeW, row.y + padY, badgeW, pillH);
                        UiTheme.Fill(pillRect, Color.Lerp(UiTheme.Backdrop, accentColor, 0.25f));
                        UiTheme.Frame(pillRect, UiTheme.WithAlpha(accentColor, 0.85f), unit);
                        dropInfoBadgeStyle.normal.textColor = accentColor;
                        UiSkin.ShadowLabel(pillRect, badgeText, dropInfoBadgeStyle);
                        dropInfoBadgeStyle.normal.textColor = UiTheme.BrassBright;
                    }
                    GUIStyle nameStyle = highlighted ? dropInfoState.dropInfoSynergyActiveNameStyle : dropInfoState.dropInfoSynergyNameStyle;
                    GUIStyle needsStyle = highlighted ? dropInfoState.dropInfoSynergyActiveNeedsStyle : dropInfoState.dropInfoSynergyNeedsStyle;
                    string displayName = syn.name.Length > 0 ? syn.name : syn.needs;
                    string displayNeeds = syn.name.Length > 0 ? syn.needs : "";
                    float titleW = badgeW > 0f ? Mathf.Max(24f, innerW - badgeW - 6f * scale) : innerW;
                    if (displayName.Length > 0)
                    {
                        Color prevNameInk = nameStyle.normal.textColor;
                        if (isExchange) nameStyle.normal.textColor = UiTheme.Sky;
                        UiSkin.ShadowLabel(new Rect(padLeft, row.y + padY, titleW, row.nameHeight),
                            displayName, nameStyle);
                        if (isExchange) nameStyle.normal.textColor = prevNameInk;
                    }
                    if (displayNeeds.Length > 0 && row.needsHeight > 0f)
                    {
                        UiSkin.ShadowLabel(new Rect(padLeft, row.y + padY + row.nameHeight + 1f * scale,
                            innerW, row.needsHeight), displayNeeds, needsStyle);
                    }
                }
                if (!string.IsNullOrEmpty(visual.synergyMoreText) && layout.synergyMoreHeight > 0f)
                {
                    dropInfoBodyStyles.Hint.normal.textColor = UiTheme.Faint;
                    UiSkin.ShadowLabel(new Rect(2f * scale, layout.synergyMoreY, width - 4f * scale,
                        layout.synergyMoreHeight), visual.synergyMoreText, dropInfoBodyStyles.Hint);
                }
            }

            // 4. 完整图鉴正文
            if (!string.IsNullOrEmpty(visual.fullEntryText))
            {
                string title = !string.IsNullOrEmpty(visual.fullEntryTitle)
                    ? visual.fullEntryTitle : DropInfoTextLabel(DropInfoLabel.Description);
                DrawDropInfoSectionHeader(layout.fullEntrySectionY, width, layout.fullEntryHeaderHeight,
                    title, unit, scale);
                UiSkin.ShadowLabel(new Rect(0f, layout.fullEntryTextY, width, layout.fullEntryTextHeight),
                    visual.fullEntryText, dropInfoState.dropInfoSubStyle);
            }

            // 5. 归属与自定义备注
            if (layout.ownerNoteHeight > 0f || layout.itemNoteHeight > 0f)
            {
                UiTheme.Fill(new Rect(0f, layout.notesY, width, unit), UiTheme.Line);
                float noteY = layout.notesY + 6f * scale;
                if (layout.ownerNoteHeight > 0f)
                {
                    UiSkin.ShadowLabel(new Rect(0f, noteY, width, layout.ownerNoteHeight),
                        visual.ownerNote, dropInfoState.dropInfoOwnerNoteStyle);
                    noteY += layout.ownerNoteHeight + 3f * scale;
                }
                if (layout.itemNoteHeight > 0f)
                {
                    dropInfoBodyStyles.Hint.normal.textColor = UiTheme.Brass;
                    UiSkin.ShadowLabel(new Rect(0f, noteY, width, layout.itemNoteHeight),
                        visual.itemNote, dropInfoBodyStyles.Hint);
                }
            }
        }

        private void DrawDropInfoSectionHeader(float y, float width, float height, string title,
            float unit, float scale)
        {
            UiSkin.ShadowLabel(new Rect(0f, y, width, height), title, dropInfoState.dropInfoSectionStyle);
            float labelWidth = MeasureDropInfoWidth(dropInfoState.dropInfoSectionStyle, title);
            float lineX = labelWidth + 8f * scale;
            if (lineX + 12f * scale < width)
            {
                float lineY = Mathf.Round(y + height * 0.5f);
                UiTheme.Fill(new Rect(lineX, lineY, width - lineX, unit), UiTheme.Line);
            }
        }

        private void DrawDropInfoStatGrid(float startX, float startY, float innerWidth,
            List<DropInfoStatRowLayout> rows, GUIStyle valueStyle, bool zebra, float unit, float scale)
        {
            float colGap = 14f * scale;
            float colWidth = Mathf.Max(20f, (innerWidth - colGap) * 0.5f);
            for (int i = 0; i < rows.Count; i++)
            {
                DropInfoStatRowLayout row = rows[i];
                float ry = startY + row.y;
                if (zebra && (i % 2) == 0)
                {
                    UiTheme.Fill(new Rect(startX - 2f * scale, ry - 1f * scale,
                        innerWidth + 4f * scale, row.height + 1f * scale),
                        UiTheme.WithAlpha(UiTheme.Band, 0.55f));
                }
                if (row.fullSpan)
                {
                    DrawDropInfoStatCell(startX, ry, innerWidth, row.height, row.left, valueStyle);
                }
                else
                {
                    DrawDropInfoStatCell(startX, ry, colWidth, row.height, row.left, valueStyle);
                    if (row.right != null)
                    {
                        float rightX = startX + colWidth + colGap;
                        UiTheme.Fill(new Rect(startX + colWidth + colGap * 0.5f, ry + 2f * scale,
                            unit, Mathf.Max(4f, row.height - 4f * scale)),
                            UiTheme.WithAlpha(UiTheme.Line, 0.55f));
                        DrawDropInfoStatCell(rightX, ry, colWidth, row.height, row.right, valueStyle);
                    }
                }
            }
        }

        private void DrawDropInfoStatCell(float x, float y, float width, float height,
            DropInfoStatItem item, GUIStyle valueStyle)
        {
            if (item == null) return;
            UiSkin.ShadowLabel(new Rect(x, y, width, height), item.label, dropInfoState.dropInfoStatLabelStyle);
            if (string.IsNullOrEmpty(item.value)) return;
            Color before = valueStyle.normal.textColor;
            valueStyle.normal.textColor = DropInfoStatToneColor(item.tone);
            UiSkin.ShadowLabel(new Rect(x, y, width, height), item.value, valueStyle);
            valueStyle.normal.textColor = before;
        }

        private static Color DropInfoStatToneColor(DropInfoStatTone tone)
        {
            switch (tone)
            {
                case DropInfoStatTone.Gold: return UiTheme.BrassBright;
                case DropInfoStatTone.Muted: return UiTheme.Muted;
                case DropInfoStatTone.Emphasis: return UiTheme.Ink;
                default: return UiTheme.Ink;
            }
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
            if (pickup == null) return "";
            NetPickup share = PrivatePickupToShare();
            if (share == null) return "";
            if (share.pickup == pickup)
                return DropInfoTextOwnerNote(share.pendingShare ? 1 : 2, ShareKeyName());
            PickupHighlightCandidate selected;
            NetPickup pedEntry;
            if (TryGetSelectedPickupHighlight(out selected) && selected.native is RewardPedestal
                && pedestalPickups.TryGetValue((RewardPedestal)selected.native, out pedEntry)
                && pedEntry == share)
                return DropInfoTextOwnerNote(share.pendingShare ? 1 : 2, ShareKeyName());
            return "";
        }

        private string DropInfoSelectionText()
        {
            int count = pickupHighlightCandidates.Count;
            int selected = pickupHighlightSelection >= 0 ? pickupHighlightSelection + 1 : 0;
            return selected.ToString() + "/" + count.ToString();
        }

        // 卡的内容 = "描边选中那一件"的信息；选中/内容/缩放档变了才重建（不每帧建字符串、不每帧建对象）。
        private void SyncDropInfoRow(float scale) { dropInfoPresentation.SyncDropInfoRow(new EtgMultiplayer.EtgMultiplayerPlugin.DropUiPort(this), scale); }

        string DropInfoDetails.IText.TypeGun { get { return DropInfoTextTypeGun(); } }
        string DropInfoDetails.IText.TypeActive { get { return DropInfoTextTypeActive(); } }
        string DropInfoDetails.IText.TypePassive { get { return DropInfoTextTypePassive(); } }
        string DropInfoDetails.IText.TypePickup { get { return DropInfoTextTypePickup(); } }
        string DropInfoDetails.IText.PerSecond { get { return DropInfoTextPerSecond(); } }
        string DropInfoDetails.IText.Explosion { get { return DropInfoTextExplosion(); } }
        string DropInfoDetails.IText.Estimated { get { return DropInfoTextEstimated(); } }
        string DropInfoDetails.IText.Damage { get { return DropInfoTextDamage(); } }
        string DropInfoDetails.IText.Magazine { get { return DropInfoTextMagazine(); } }
        string DropInfoDetails.IText.ReserveAmmo { get { return DropInfoTextReserveAmmo(); } }
        string DropInfoDetails.IText.Infinite { get { return DropInfoTextInfinite(); } }
        string DropInfoDetails.IText.Reload { get { return DropInfoTextReload(); } }
        string DropInfoDetails.IText.FireInterval { get { return DropInfoTextFireInterval(); } }
        string DropInfoDetails.IText.Burst { get { return DropInfoTextBurst(); } }
        string DropInfoDetails.IText.BurstInterval { get { return DropInfoTextBurstInterval(); } }
        string DropInfoDetails.IText.Charge { get { return DropInfoTextCharge(); } }
        string DropInfoDetails.IText.ProjectileSpeed { get { return DropInfoTextProjectileSpeed(); } }
        string DropInfoDetails.IText.Range { get { return DropInfoTextRange(); } }
        string DropInfoDetails.IText.Knockback { get { return DropInfoTextKnockback(); } }
        string DropInfoDetails.IText.Spread { get { return DropInfoTextSpread(); } }
        string DropInfoDetails.IText.Modules { get { return DropInfoTextModules(); } }
        string DropInfoDetails.IText.Synergy { get { return DropInfoTextSynergy(); } }
        string DropInfoDetails.IText.SynergyActive { get { return DropInfoTextSynergyActive(); } }
        string DropInfoDetails.IText.SynergyMore { get { return DropInfoTextSynergyMore(); } }
        string DropInfoDetails.IText.SynergyAny { get { return DropInfoTextSynergyAny(); } }
        string DropInfoDetails.IText.Owned { get { return DropInfoIsEnglish() ? "[Owned]" : "[已有]"; } }
        string DropInfoDetails.IText.GunClassName(GunClass gunClass) { return DropInfoTextGunClass(gunClass); }
        string DropInfoDetails.IText.PickupName(PickupObject pickup) { return DropInfoName(pickup); }
        string DropInfoDetails.IText.SynergyName(string key) { return StringTableManager.GetSynergyString(key, 0); }

        void DropInfoDetails.ISynergyContext.CurrentPlayers(out PlayerController primary, out PlayerController secondary)
        {
            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            primary = manager != null ? manager.PrimaryPlayer : null;
            secondary = manager != null ? manager.SecondaryPlayer : null;
        }

        private string FormatDropInfoSynergies(PickupObject pickup)
        {
            GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
            AdvancedSynergyDatabase database = manager != null ? manager.SynergyManager : null;
            AdvancedSynergyEntry[] entries = database != null ? database.synergies : null;
            if (entries == null || pickup == null) return "";
            return DropInfoDetails.SynergyText(pickup, entries, manager.PrimaryPlayer, manager.SecondaryPlayer, this);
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
            row.name = FitDropInfoText(row.fullName, textWidth, 12f * scale);
            row.quality = DropInfoQualityText(pickup.quality);
            row.qualityColor = DropInfoQualityColor(pickup.quality);
            Gun gun = pickup as Gun;
            string style = gun != null ? DropInfoShootStyle(gun) : "";
            row.type = DropInfoTextTypeLabel() + " " + DropInfoDetails.ItemType(pickup, this);
            if (style.Length > 0) row.type += " | " + style;
            System.Text.StringBuilder stats = new System.Text.StringBuilder();
            if (gun != null) DropInfoDetails.AppendGunStats(stats, gun, this);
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
                int start = stats.Length;
                // numberOfUses is not a use limit on ordinary rechargeable items.
                if (active.consumable || active.UsesNumberOfUsesBeforeCooldown)
                    stats.Append('\n').Append(DropInfoTextUses()).Append(' ').Append(active.numberOfUses);
                if (active.roomCooldown > 0) stats.Append(stats.Length == start ? "\n" : " | ").Append(DropInfoTextRoomCooldown())
                    .Append(' ').Append(active.roomCooldown);
                if (active.timeCooldown > 0f) stats.Append(stats.Length == start ? "\n" : " | ").Append(DropInfoTextTimeCooldown())
                    .Append(' ').Append(DropInfoDetails.Number(active.timeCooldown)).Append('s');
                if (active.damageCooldown > 0f) stats.Append(stats.Length == start ? "\n" : " | ").Append(DropInfoTextDamageCooldown())
                    .Append(' ').Append(DropInfoDetails.Number(active.damageCooldown));
            }
            row.stats = stats.ToString();
            row.synergy = FormatDropInfoSynergies(pickup);
            row.description = DropInfoDescription(pickup, gun);
            row.note = DropInfoOwnerNote(pickup);
            row.itemNote = DropInfoItemNote(pickup);
            row.shareHint = DropInfoShareHintText(pickup);
            return row;
        }

        private static readonly GUIContent dropInfoMeasureContent = new GUIContent();

        private static float MeasureDropInfoWidth(GUIStyle style, string text)
        {
            if (style == null || string.IsNullOrEmpty(text)) return 0f;
            try { dropInfoMeasureContent.text = text; return style.CalcSize(dropInfoMeasureContent).x; }
            catch (Exception) { return text.Length * (style.fontSize * 0.62f); }
        }

        private static string DropInfoName(PickupObject pickup)
        {
            if (pickup is PlayerOrbitalItem && pickup.PickupObjectId == 735) return MenuText("Baby Dragun", "幼龙");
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
            if (pickup is PlayerOrbitalItem && pickup.PickupObjectId == 735)
                return MenuText("The rescued Baby Dragun follows its new owner.", "获救的幼龙会跟随拾取者。");
            EncounterTrackable trackable = pickup.GetComponent<EncounterTrackable>();
            JournalEntry entry = trackable != null ? trackable.journalData : null;
            if (entry == null) return "";
            string summary = CleanDropInfoText(entry.GetNotificationPanelDescription());
            string detail = CleanDropInfoText(entry.GetAmmonomiconFullEntry(gun != null && gun.InfiniteAmmo,
                gun != null && gun.InfiniteAmmo));
            if (summary == detail) summary = "";
            System.Text.StringBuilder text = new System.Text.StringBuilder();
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
        // 成方括号文本 ⇒ 去掉方括号段、单换行/制表折成空格，双换行保留为单个分段换行，合并连续空格。
        private static string CleanDropInfoText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder(text.Length);
            bool inTag = false;
            bool pendingSpace = false;
            int pendingNewlines = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '[') { inTag = true; continue; }
                if (c == ']') { inTag = false; continue; }
                if (inTag) continue;
                if (c == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n') continue;
                    c = '\n';
                }
                if (c == '\t') c = ' ';
                if (c == '\n')
                {
                    pendingNewlines++;
                    continue;
                }
                if (c == ' ')
                {
                    if (pendingNewlines == 0) pendingSpace = true;
                    continue;
                }
                if (sb.Length > 0)
                {
                    if (pendingNewlines >= 2) sb.Append('\n');
                    else if (pendingNewlines == 1 || pendingSpace) sb.Append(' ');
                }
                pendingNewlines = 0;
                pendingSpace = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        // 名称使用真实字宽；正文不裁字，交给 GUIStyle 自动换行并可滚动查看。
        private string FitDropInfoText(string text, float maxWidth, float fontSize)
        {
            if (string.IsNullOrEmpty(text)) return "";
            GUIStyle style = dropInfoNameStyle != null ? dropInfoNameStyle : dropInfoState.dropInfoSubStyle;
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
            dropInfoMeasureContent.text = text;
            return Mathf.Ceil(Mathf.Max(DropInfoLineHeight(style), style.CalcHeight(dropInfoMeasureContent, width))) + 1f;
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
            if (dropInfoState.dropInfoTitleStyle != null && Mathf.Abs(dropInfoState.dropInfoStyleScale - scale) < 0.001f
                && dropInfoState.dropInfoTextStyleGeneration == DropInfoTextGeneration) return;
            dropInfoState.dropInfoStyleScale = scale;
            dropInfoState.dropInfoTextStyleGeneration = DropInfoTextGeneration;
            dropInfoState.dropInfoHeaderWidth = -1f;
            dropInfoState.dropInfoVisualLayout = dropInfoState.dropInfoPreviousLayout = null;

            dropInfoState.dropInfoTitleStyle = new GUIStyle(GUI.skin.label);
            // 游戏自带的 IMGUI skin 把 label 的 clipping 设成了裁切（`Clip`），而位图字体的字形高度比
            // `lineHeight` 还高 ⇒ 按行高给的矩形会把小字的**下半截裁掉**。这里显式改成 `Overflow`。
            dropInfoState.dropInfoTitleStyle.clipping = TextClipping.Overflow;
            dropInfoState.dropInfoTitleStyle.wordWrap = false;
            dropInfoState.dropInfoTitleStyle.padding = new RectOffset(0, 0, 0, 0);
            dropInfoState.dropInfoTitleStyle.margin = new RectOffset(0, 0, 0, 0);
            dropInfoState.dropInfoTitleStyle.fontSize = Mathf.RoundToInt(14f * scale);
            dropInfoState.dropInfoTitleStyle.fontStyle = FontStyle.Bold;
            dropInfoState.dropInfoTitleStyle.normal.textColor = UiTheme.BrassBright;

            dropInfoNameStyle = new GUIStyle(dropInfoState.dropInfoTitleStyle);
            dropInfoNameStyle.fontSize = Mathf.RoundToInt(16f * scale);
            dropInfoNameStyle.fontStyle = FontStyle.Bold;
            dropInfoNameStyle.wordWrap = true;
            dropInfoNameStyle.alignment = TextAnchor.UpperLeft;

            dropInfoState.dropInfoQualityStyle = new GUIStyle(dropInfoState.dropInfoTitleStyle);
            dropInfoState.dropInfoQualityStyle.fontSize = Mathf.RoundToInt(12f * scale);
            dropInfoState.dropInfoQualityStyle.fontStyle = FontStyle.Normal;
            dropInfoState.dropInfoQualityStyle.alignment = TextAnchor.UpperLeft;

            dropInfoBadgeStyle = new GUIStyle(dropInfoState.dropInfoTitleStyle);
            dropInfoBadgeStyle.fontSize = Mathf.RoundToInt(11f * scale);
            dropInfoBadgeStyle.fontStyle = FontStyle.Bold;
            dropInfoBadgeStyle.alignment = TextAnchor.MiddleCenter;
            dropInfoBadgeStyle.normal.textColor = UiTheme.BrassBright;

            dropInfoState.dropInfoSectionStyle = new GUIStyle(dropInfoState.dropInfoTitleStyle);
            dropInfoState.dropInfoSectionStyle.fontSize = Mathf.RoundToInt(11f * scale);
            dropInfoState.dropInfoSectionStyle.fontStyle = FontStyle.Bold;
            dropInfoState.dropInfoSectionStyle.alignment = TextAnchor.MiddleLeft;
            dropInfoState.dropInfoSectionStyle.normal.textColor = UiTheme.Brass;

            dropInfoBodyStyles.Summary = new GUIStyle(dropInfoState.dropInfoTitleStyle);
            dropInfoBodyStyles.Summary.fontSize = Mathf.RoundToInt(13f * scale);
            dropInfoBodyStyles.Summary.fontStyle = FontStyle.Normal;
            dropInfoBodyStyles.Summary.wordWrap = true;
            dropInfoBodyStyles.Summary.alignment = TextAnchor.UpperLeft;
            dropInfoBodyStyles.Summary.normal.textColor = UiTheme.Ink;

            dropInfoState.dropInfoStatLabelStyle = new GUIStyle(dropInfoState.dropInfoTitleStyle);
            dropInfoState.dropInfoStatLabelStyle.fontSize = Mathf.RoundToInt(11.5f * scale);
            dropInfoState.dropInfoStatLabelStyle.fontStyle = FontStyle.Normal;
            dropInfoState.dropInfoStatLabelStyle.alignment = TextAnchor.MiddleLeft;
            dropInfoState.dropInfoStatLabelStyle.normal.textColor = UiTheme.Muted;

            dropInfoState.dropInfoStatValueStyle = new GUIStyle(dropInfoState.dropInfoTitleStyle);
            dropInfoState.dropInfoStatValueStyle.fontSize = Mathf.RoundToInt(12f * scale);
            dropInfoState.dropInfoStatValueStyle.fontStyle = FontStyle.Bold;
            dropInfoState.dropInfoStatValueStyle.alignment = TextAnchor.MiddleRight;
            dropInfoState.dropInfoStatValueStyle.normal.textColor = UiTheme.Ink;

            dropInfoState.dropInfoStatPrimaryValueStyle = new GUIStyle(dropInfoState.dropInfoStatValueStyle);
            dropInfoState.dropInfoStatPrimaryValueStyle.fontSize = Mathf.RoundToInt(13f * scale);

            dropInfoState.dropInfoSynergyNameStyle = new GUIStyle(dropInfoBodyStyles.Summary);
            dropInfoState.dropInfoSynergyNameStyle.fontSize = Mathf.RoundToInt(12.5f * scale);
            dropInfoState.dropInfoSynergyNameStyle.fontStyle = FontStyle.Bold;
            dropInfoState.dropInfoSynergyNameStyle.normal.textColor = UiTheme.Sky;

            dropInfoState.dropInfoSynergyNeedsStyle = new GUIStyle(dropInfoBodyStyles.Summary);
            dropInfoState.dropInfoSynergyNeedsStyle.fontSize = Mathf.RoundToInt(11.5f * scale);
            dropInfoState.dropInfoSynergyNeedsStyle.fontStyle = FontStyle.Normal;
            dropInfoState.dropInfoSynergyNeedsStyle.normal.textColor = UiTheme.Muted;

            dropInfoState.dropInfoSynergyActiveNameStyle = new GUIStyle(dropInfoState.dropInfoSynergyNameStyle);
            dropInfoState.dropInfoSynergyActiveNameStyle.normal.textColor = UiTheme.Mint;

            dropInfoState.dropInfoSynergyActiveNeedsStyle = new GUIStyle(dropInfoState.dropInfoSynergyNeedsStyle);
            dropInfoState.dropInfoSynergyActiveNeedsStyle.normal.textColor = UiTheme.Ink;

            dropInfoState.dropInfoSubStyle = new GUIStyle(dropInfoBodyStyles.Summary);
            dropInfoState.dropInfoSubStyle.fontSize = Mathf.RoundToInt(12.5f * scale);
            dropInfoState.dropInfoSubStyle.normal.textColor = UiTheme.WithAlpha(UiTheme.Ink, 0.92f);

            dropInfoBodyStyles.Hint = new GUIStyle(dropInfoBodyStyles.Summary);
            dropInfoBodyStyles.Hint.fontSize = Mathf.RoundToInt(11.5f * scale);
            dropInfoBodyStyles.Hint.normal.textColor = UiTheme.Brass;

            dropInfoState.dropInfoOwnerNoteStyle = new GUIStyle(dropInfoBodyStyles.Hint);
            dropInfoState.dropInfoOwnerNoteStyle.normal.textColor = UiTheme.Sky;

            dropInfoScrollCueStyle = new GUIStyle(dropInfoState.dropInfoTitleStyle);
            dropInfoScrollCueStyle.fontSize = Mathf.RoundToInt(11f * scale);
            dropInfoScrollCueStyle.fontStyle = FontStyle.Bold;
            dropInfoScrollCueStyle.alignment = TextAnchor.MiddleCenter;
            dropInfoScrollCueStyle.normal.textColor = UiTheme.Brass;

            dropInfoState.dropInfoShareStyle = new GUIStyle(dropInfoBodyStyles.Summary);
            dropInfoState.dropInfoShareStyle.fontSize = Mathf.RoundToInt(12f * scale);
            dropInfoState.dropInfoShareStyle.fontStyle = FontStyle.Bold;
            dropInfoState.dropInfoShareStyle.alignment = TextAnchor.MiddleLeft;
            dropInfoState.dropInfoShareStyle.normal.textColor = UiTheme.BrassBright;

            dropInfoIconFallbackStyle = new GUIStyle(dropInfoState.dropInfoTitleStyle);
            dropInfoIconFallbackStyle.fontSize = Mathf.RoundToInt(12f * scale);
            dropInfoIconFallbackStyle.alignment = TextAnchor.MiddleCenter;

            dropInfoState.dropInfoScrollTrackStyle = new GUIStyle();
            dropInfoState.dropInfoScrollTrackStyle.name = "etgDropInfoScroll";
            dropInfoState.dropInfoScrollTrackStyle.fixedWidth = DropInfoScrollbarWidth * scale;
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
            dropInfoState.dropInfoIconMissing++;
            Color slot = GUI.color;
            GUI.color = new Color(0.06f, 0.06f, 0.10f, 0.9f);
            GUI.DrawTexture(cell, Texture2D.whiteTexture);
            GUI.color = slot;
            if (row.name.Length > 0)
            {
                GUIStyle style = dropInfoIconFallbackStyle;
                Color ink = style.normal.textColor;
                style.normal.textColor = row.qualityColor;
                GUI.Label(cell, row.IconInitial, style);
                style.normal.textColor = ink;
            }
        }

        private SettlementIcon DropInfoIcon(DropInfoRow row)
        {
            if (!dropInfoPresentation.HasIconKey(dropInfoState.dropInfoIconCollection, dropInfoState.dropInfoIconSpriteId, row.collection, row.spriteId))
            {
                ClearDropInfoIcon();
                dropInfoState.dropInfoIconCollection = row.collection;
                dropInfoState.dropInfoIconSpriteId = row.spriteId;
            }
            if (dropInfoState.dropInfoIconResolved) return dropInfoState.dropInfoCurrentIcon;
            // 缺失也缓存：只要选中资源对不变，不每帧重试离屏渲染。
            dropInfoState.dropInfoCurrentIcon = ResolveCollectionIcon(row.collection, row.spriteId);
            dropInfoState.dropInfoIconResolved = true;
            return dropInfoState.dropInfoCurrentIcon;
        }

        private void ClearDropInfoIcon()
        {
            DestroySettlementTexture(dropInfoState.dropInfoCurrentIcon);
            dropInfoState.dropInfoCurrentIcon = null;
            dropInfoState.dropInfoIconCollection = null;
            dropInfoState.dropInfoIconSpriteId = -1;
            dropInfoState.dropInfoIconResolved = false;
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
            if (!verboseLogs) return;
            float now = Time.unscaledTime;
            if (dropInfoState.dropInfoLogAt > 0f && now < dropInfoState.dropInfoLogAt) return;
            dropInfoState.dropInfoLogAt = now + DropInfoLogInterval;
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
                + " builds=" + dropInfoState.dropInfoBuilds
                + " draws=" + dropInfoState.dropInfoDraws
                + " iconMiss=" + dropInfoState.dropInfoIconMissing
                + " text=" + DropInfoTextSource()
                + " textFail=" + DropInfoTextFailures);
        }

        internal struct DropUiPort
        {
            private readonly EtgMultiplayer.EtgMultiplayerPlugin owner;
            internal DropUiPort(EtgMultiplayer.EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal const float PickupMinAlpha = EtgMultiplayer.EtgMultiplayerPlugin.PickupHighlightMinAlpha;
            internal DropInfoRow Row { get { return owner.dropInfoRow; } set { owner.dropInfoRow = value; } }
            internal EtgMultiplayer.InteractableInfo.BodyStyles BodyStyles { get { return owner.dropInfoBodyStyles; } }
            internal UnityEngine.GUIStyle BadgeStyle { get { return owner.dropInfoBadgeStyle; } }
            internal bool TryGetSelectedPickupHighlight(out PickupHighlightCandidate candidate) { return owner.TryGetSelectedPickupHighlight(out candidate); }
            internal int ComputeDropInfoSignature(PickupHighlightCandidate candidate) { return owner.ComputeDropInfoSignature(candidate); }
            internal DropInfoRow BuildDropInfoRow(PickupHighlightCandidate candidate, float width, float scale) { return owner.BuildDropInfoRow(candidate, width, scale); }
            internal EtgMultiplayer.DropInfoVisualModel BuildDropInfoVisual(DropInfoRow row) { return owner.BuildDropInfoVisual(row); }
            internal string SynergyActiveText() { return owner.DropInfoTextSynergyActive(); }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal static float MeasureWidth(UnityEngine.GUIStyle style, string text) { return EtgMultiplayer.EtgMultiplayerPlugin.MeasureDropInfoWidth(style, text); }
            internal static float LineHeight(UnityEngine.GUIStyle style) { return EtgMultiplayer.EtgMultiplayerPlugin.DropInfoLineHeight(style); }
            internal static float TextHeight(UnityEngine.GUIStyle style, string text, float width) { return EtgMultiplayer.EtgMultiplayerPlugin.DropInfoTextHeight(style, text, width); }
            internal long dropInfoBuilds { get { return owner.dropInfoState.dropInfoBuilds; } set { owner.dropInfoState.dropInfoBuilds = value; } }
            internal float dropInfoHeaderWidth { get { return owner.dropInfoState.dropInfoHeaderWidth; } set { owner.dropInfoState.dropInfoHeaderWidth = value; } }
            internal float dropInfoLayoutScale { get { return owner.dropInfoState.dropInfoLayoutScale; } set { owner.dropInfoState.dropInfoLayoutScale = value; } }
            internal UnityEngine.GUIStyle dropInfoOwnerNoteStyle { get { return owner.dropInfoState.dropInfoOwnerNoteStyle; } }
            internal DropInfoVisualLayout dropInfoPreviousLayout { get { return owner.dropInfoState.dropInfoPreviousLayout; } set { owner.dropInfoState.dropInfoPreviousLayout = value; } }
            internal UnityEngine.Vector2 dropInfoScroll { get { return owner.dropInfoState.dropInfoScroll; } set { owner.dropInfoState.dropInfoScroll = value; } }
            internal UnityEngine.GUIStyle dropInfoSectionStyle { get { return owner.dropInfoState.dropInfoSectionStyle; } }
            internal int dropInfoSignature { get { return owner.dropInfoState.dropInfoSignature; } set { owner.dropInfoState.dropInfoSignature = value; } }
            internal UnityEngine.GUIStyle dropInfoStatLabelStyle { get { return owner.dropInfoState.dropInfoStatLabelStyle; } }
            internal UnityEngine.GUIStyle dropInfoStatPrimaryValueStyle { get { return owner.dropInfoState.dropInfoStatPrimaryValueStyle; } }
            internal UnityEngine.GUIStyle dropInfoStatValueStyle { get { return owner.dropInfoState.dropInfoStatValueStyle; } }
            internal UnityEngine.GUIStyle dropInfoSubStyle { get { return owner.dropInfoState.dropInfoSubStyle; } }
            internal UnityEngine.GUIStyle dropInfoSynergyActiveNameStyle { get { return owner.dropInfoState.dropInfoSynergyActiveNameStyle; } }
            internal UnityEngine.GUIStyle dropInfoSynergyActiveNeedsStyle { get { return owner.dropInfoState.dropInfoSynergyActiveNeedsStyle; } }
            internal UnityEngine.GUIStyle dropInfoSynergyNameStyle { get { return owner.dropInfoState.dropInfoSynergyNameStyle; } }
            internal UnityEngine.GUIStyle dropInfoSynergyNeedsStyle { get { return owner.dropInfoState.dropInfoSynergyNeedsStyle; } }
            internal EtgMultiplayer.DropInfoVisualModel dropInfoVisual { get { return owner.dropInfoState.dropInfoVisual; } set { owner.dropInfoState.dropInfoVisual = value; } }
            internal DropInfoVisualLayout dropInfoVisualLayout { get { return owner.dropInfoState.dropInfoVisualLayout; } set { owner.dropInfoState.dropInfoVisualLayout = value; } }
            internal void InjectGroundTeammateSynergies(PickupObject pickup, EtgMultiplayer.DropInfoVisualModel visual)
            { owner.InjectTeammateSynergiesIntoGroundDropInfo(pickup, visual); }
        }


        int EtgMultiplayer.DropInfoPanelPresentation.IContext.OwnerBucket(PickupObject pickup) { return DropInfoOwnerBucket(pickup); }
        string EtgMultiplayer.DropInfoPanelPresentation.IContext.ShareKeyName() { return ShareKeyName(); }
        int EtgMultiplayer.DropInfoPanelPresentation.IContext.TextGeneration { get { return DropInfoTextGeneration; } }

        private int ComputeDropInfoSignature(PickupHighlightCandidate candidate)
        {
            int sig = dropInfoPresentation.ComputeDropInfoSignature(candidate, this);
            if (HasConnectedTeammateForEquipment())
            {
                unchecked { sig = sig * 31 + ComputeTeamEquipmentRosterSignature(); }
            }
            return sig;
        }

        private int DropInfoSynergySignature()
        {
            return EtgMultiplayer.DropInfoPanelPresentation.DropInfoSynergySignature();
        }

        private static int HashDropInfoPlayerInventory(int signature, PlayerController player)
        {
            return EtgMultiplayer.DropInfoPanelPresentation.HashDropInfoPlayerInventory(signature, player);
        }

        private void DropInfoPanelBounds(float scale, out float pad, out float x, out float top, out float available, out float width)
        {
            dropInfoPresentation.Bounds(scale, HudOrigin(), TeamVitalsBottom(), out pad, out x, out top, out available, out width);
        }

        private bool minimapDockDropHooksInstalled;

        private static FieldInfo minimapUiActiveField;
        private static FieldInfo minimapUiIsPanningField;
        private static FieldInfo minimapUiSelectedIndexField;
        private static FieldInfo minimapUiDockItemsField;
        private static FieldInfo minimapUiSecondaryDockItemsField;
        private static MethodInfo minimapUiDeselectMethod;
        private static MethodInfo minimapUiArrangeMethod;

        private static bool minimapDockDragging;
        private static bool minimapDockDragMoved;
        private static bool minimapDockSuppressTeleport;
        private static PassiveItem minimapDockDraggedItem;
        private static tk2dSprite minimapDockDraggedSprite;
        private static Vector2 minimapDockDragStartMouse;
        private static Vector3 minimapDockDragOriginLocal;
        private static float minimapDockDragWorldZ;
        private static MinimapUIController minimapDockDragController;

        private void InstallMinimapDockDropHooks(Harmony harmony)
        {
            if (minimapDockDropHooksInstalled || harmony == null) return;
            try
            {
                const BindingFlags instanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                const BindingFlags hookFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                Type controller = typeof(MinimapUIController);

                minimapUiActiveField = AccessTools.Field(controller, "m_active");
                minimapUiIsPanningField = AccessTools.Field(controller, "m_isPanning");
                minimapUiSelectedIndexField = AccessTools.Field(controller, "m_selectedDockItemIndex");
                minimapUiDockItemsField = AccessTools.Field(controller, "dockItems");
                minimapUiSecondaryDockItemsField = AccessTools.Field(controller, "secondaryDockItems");
                minimapUiDeselectMethod = AccessTools.Method(controller, "DeselectDockItem");
                minimapUiArrangeMethod = controller.GetMethod("ArrangeDockItems", instanceFlags, null,
                    new Type[] { typeof(List<Tuple<tk2dSprite, PassiveItem>>), typeof(dfSprite), typeof(int) }, null);

                int patched = 0;
                MethodInfo handlePanels = controller.GetMethod("HandlePanelVisibility", instanceFlags);
                if (handlePanels != null)
                {
                    harmony.Patch(handlePanels, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                        "MinimapHandlePanelVisibilityPostfix", hookFlags)));
                    patched++;
                }
                MethodInfo selectDock = controller.GetMethod("SelectDockItem", instanceFlags);
                if (selectDock != null)
                {
                    harmony.Patch(selectDock, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                        "MinimapSelectDockItemPostfix", hookFlags)));
                    patched++;
                }
                MethodInfo updateMethod = controller.GetMethod("Update", instanceFlags);
                if (updateMethod != null)
                {
                    harmony.Patch(updateMethod,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                            "MinimapUpdateDockDragPrefix", hookFlags)),
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                            "MinimapUpdateDockHoverPostfix", hookFlags)));
                    patched++;
                }
                MethodInfo deactivateMethod = controller.GetMethod("Deactivate", instanceFlags);
                if (deactivateMethod != null)
                {
                    harmony.Patch(deactivateMethod, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                        "MinimapDeactivateDockDragPostfix", hookFlags)));
                    patched++;
                }
                MethodInfo dropSelected = controller.GetMethod("DropSelectedItem", instanceFlags);
                if (dropSelected != null)
                {
                    harmony.Patch(dropSelected, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(
                        "MinimapDropSelectedItemPostfix", hookFlags)));
                    patched++;
                }
                LogBoth("Minimap dock drop hooks installed (" + patched + "/5 methods).");
            }
            catch (Exception e)
            {
                LogBoth("Minimap dock drop hooks failed: " + e.Message);
            }
            minimapDockDropHooksInstalled = true;
        }

        private static bool ConsumeMinimapDockTeleportSuppression()
        {
            if (!minimapDockSuppressTeleport) return false;
            minimapDockSuppressTeleport = false;
            return true;
        }

        private static void ClearMinimapDockDragState(bool restoreSpritePosition)
        {
            if (restoreSpritePosition && minimapDockDraggedSprite != null)
                minimapDockDraggedSprite.transform.localPosition = minimapDockDragOriginLocal;
            minimapDockDragging = false;
            minimapDockDragMoved = false;
            minimapDockDraggedItem = null;
            minimapDockDraggedSprite = null;
            minimapDockDragController = null;
        }

        private static bool ContainDockItem(List<Tuple<tk2dSprite, PassiveItem>> items, PassiveItem target)
        {
            if (items == null || target == null) return false;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && items[i].Second == target) return true;
            return false;
        }

        private static float DockTopScreenY(MinimapUIController controller)
        {
            if (controller == null || controller.DockSprite == null || controller.minimapCamera == null) return 0f;
            try
            {
                Vector3[] corners = controller.DockSprite.GetCorners();
                if (corners == null || corners.Length == 0) return 0f;
                float topY = 0f;
                for (int i = 0; i < corners.Length; i++)
                {
                    Vector3 screenPoint = controller.minimapCamera.WorldToScreenPoint(corners[i]);
                    if (screenPoint.y > topY) topY = screenPoint.y;
                }
                return topY;
            }
            catch (Exception)
            {
                return 0f;
            }
        }

        private static void ArrangeDockItemsAfterDrop(MinimapUIController controller)
        {
            if (controller == null || minimapUiArrangeMethod == null || minimapUiDockItemsField == null
                || controller.DockSprite == null) return;
            if (!GameManager.HasInstance || GameManager.Instance == null
                || GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER) return;
            List<Tuple<tk2dSprite, PassiveItem>> items = minimapUiDockItemsField.GetValue(controller)
                as List<Tuple<tk2dSprite, PassiveItem>>;
            if (items == null) return;
            if (items.Count == 0)
            {
                SetControlGroupVisibility(controller.DockPanel, false);
                SetControlGroupVisibility(controller.ItemPanel_PC, false);
                SetControlGroupVisibility(controller.ItemPanel_PC_Foreign, false);
                return;
            }
            minimapUiArrangeMethod.Invoke(controller, new object[] { items, controller.DockSprite, 0 });
        }

        private static void SetControlGroupVisibility(dfControl control, bool visible)
        {
            if (control != null) control.IsVisible = visible;
        }

        private static void MinimapHandlePanelVisibilityPostfix(MinimapUIController __instance)
        {
            if (__instance == null || !Minimap.HasInstance || Minimap.Instance == null) return;
            if (!Minimap.Instance.HeldOpen) return;
            BraveInput input;
            if (!TryGetBraveInput(0, out input)) return;
            if (!MinimapDockDragRules.ShouldShowPcMinimapPanels(false, true, input.IsKeyboardAndMouse())) return;

            List<Tuple<tk2dSprite, PassiveItem>> items = minimapUiDockItemsField != null
                ? minimapUiDockItemsField.GetValue(__instance) as List<Tuple<tk2dSprite, PassiveItem>>
                : null;
            int selectedIndex = minimapUiSelectedIndexField != null
                ? (int)minimapUiSelectedIndexField.GetValue(__instance)
                : -1;
            bool hasDockItems = items != null && items.Count > 0;
            bool hasSelection = hasDockItems && selectedIndex != -1;

            SetControlGroupVisibility(__instance.GrabbyPanel, true);
            bool english = GameManager.Options != null
                && GameManager.Options.CurrentLanguage == StringTableManager.GungeonSupportedLanguages.ENGLISH;
            if (english)
            {
                SetControlGroupVisibility(__instance.ItemPanel_PC, hasSelection);
                SetControlGroupVisibility(__instance.ItemPanel_PC_Foreign, false);
                if (__instance.ItemPanel_PC != null && __instance.ItemPanel_PC.Parent != null)
                    __instance.ItemPanel_PC.Parent.IsInteractive = true;
                if (__instance.ItemPanel_PC_Foreign != null && __instance.ItemPanel_PC_Foreign.Parent != null)
                    __instance.ItemPanel_PC_Foreign.Parent.IsInteractive = false;
            }
            else
            {
                SetControlGroupVisibility(__instance.ItemPanel_PC_Foreign, hasSelection);
                SetControlGroupVisibility(__instance.ItemPanel_PC, false);
                if (__instance.ItemPanel_PC != null && __instance.ItemPanel_PC.Parent != null)
                    __instance.ItemPanel_PC.Parent.IsInteractive = false;
                if (__instance.ItemPanel_PC_Foreign != null && __instance.ItemPanel_PC_Foreign.Parent != null)
                    __instance.ItemPanel_PC_Foreign.Parent.IsInteractive = true;
            }

            if (GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType != GameManager.GameType.COOP_2_PLAYER)
            {
                SetControlGroupVisibility(__instance.CoopDockPanelLeft, false);
                SetControlGroupVisibility(__instance.CoopDockPanelRight, false);
                SetControlGroupVisibility(__instance.DockPanel, hasDockItems);
            }

            SetControlGroupVisibility(__instance.SonyControlsPanel01, false);
            SetControlGroupVisibility(__instance.SonyControlsPanel02, false);
            SetControlGroupVisibility(__instance.SonyControlsPanel01Foreign, false);
            SetControlGroupVisibility(__instance.SonyControlsPanel02Foreign, false);
        }

        private static void MinimapSelectDockItemPostfix(MinimapUIController __instance, bool __runOriginal)
        {
            if (__instance == null) return;
            if (__instance.DropItemButton != null && __instance.DropItemButtonForeign != null)
                __instance.DropItemButtonForeign.IsEnabled = __instance.DropItemButton.IsEnabled;

            if (!__runOriginal || minimapDockDragging || minimapDockDragController != __instance
                || __instance.m_targetDockIndex != 0 || !Input.GetMouseButtonDown(0)) return;
            int selected = __instance.m_selectedDockItemIndex;
            if (selected < 0 || selected >= __instance.dockItems.Count) return;
            Tuple<tk2dSprite, PassiveItem> entry = __instance.dockItems[selected];
            if (entry == null || entry.First == null || entry.Second == null) return;
            float hitRadius = 20f * Pixelator.Instance.CurrentTileScale / 2f * __instance.DockPanel.PixelsToUnits();
            Vector2 cursorWorld = __instance.minimapCamera.ScreenToWorldPoint(Input.mousePosition).XY();
            if (Vector2.Distance(entry.First.WorldCenter, cursorWorld) >= hitRadius) return;
            minimapDockDragging = true;
            minimapDockDragMoved = false;
            minimapDockDraggedItem = entry.Second;
            minimapDockDraggedSprite = entry.First;
            minimapDockDragStartMouse = Input.mousePosition;
            minimapDockDragOriginLocal = entry.First.transform.localPosition;
            minimapDockDragWorldZ = entry.First.transform.position.z;
        }

        private static void MinimapUpdateDockDragPrefix(MinimapUIController __instance)
        {
            bool released = Input.GetMouseButtonUp(0);
            if (!released) minimapDockSuppressTeleport = false;

            if (__instance == null || minimapUiActiveField == null || minimapUiDockItemsField == null
                || !Minimap.HasInstance || Minimap.Instance == null || !Minimap.Instance.IsFullscreen
                || !GameManager.HasInstance || GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null)
            {
                ClearMinimapDockDragState(true);
                return;
            }

            if (!__instance.m_active || IsMinimapDockTooltipBlocked())
            {
                ClearMinimapDockDragState(true);
                return;
            }

            BraveInput input;
            TryGetBraveInput(0, out input);
            bool mapPressed = input != null && input.ActiveActions != null && input.ActiveActions.MapAction.IsPressed;
            bool kbm = input != null && input.IsKeyboardAndMouse();
            if (!MinimapDockDragRules.ShouldShowPcMinimapPanels(mapPressed, Minimap.Instance.HeldOpen, kbm))
            {
                ClearMinimapDockDragState(true);
                return;
            }

            List<Tuple<tk2dSprite, PassiveItem>> items = __instance.dockItems;
            if (items == null || items.Count == 0)
            {
                ClearMinimapDockDragState(false);
                return;
            }

            if (!minimapDockDragging)
            {
                minimapDockDragController = Input.GetMouseButtonDown(0) && __instance.minimapCamera != null
                    && __instance.DockPanel != null && Pixelator.HasInstance && Pixelator.Instance != null ? __instance : null;
                return;
            }

            if (minimapDockDragController != __instance || minimapDockDraggedItem == null
                || minimapDockDraggedSprite == null || !ContainDockItem(items, minimapDockDraggedItem))
            {
                ClearMinimapDockDragState(false);
                return;
            }

            Vector2 mousePos = Input.mousePosition;
            bool held = !released && Input.GetMouseButton(0);
            if (!minimapDockDragMoved && (released || held))
                minimapDockDragMoved = MinimapDockDragRules.HasEnteredDrag(
                    mousePos.x - minimapDockDragStartMouse.x, mousePos.y - minimapDockDragStartMouse.y, Screen.height);
            if (held)
            {
                if (minimapUiIsPanningField != null) minimapUiIsPanningField.SetValue(__instance, false);
                if (minimapDockDragMoved && __instance.minimapCamera != null)
                {
                    Vector3 world = __instance.minimapCamera.ScreenToWorldPoint(new Vector3(mousePos.x, mousePos.y, 0f));
                    minimapDockDraggedSprite.transform.position = new Vector3(world.x, world.y, minimapDockDragWorldZ);
                }
                return;
            }

            float dockTopY = DockTopScreenY(__instance);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            PlayerController owner = minimapDockDraggedItem.Owner ?? player;
            EtgMultiplayerPlugin dockPlugin = Instance;
            bool blockedByState = GameManager.Instance.IsPaused
                || IsMinimapDockTooltipBlocked()
                || (dockPlugin != null && (dockPlugin.localDowned || dockPlugin.personalPauseActive))
                || (player != null && (player.IsGhost || player.IsInputOverridden));
            bool canDrop = !blockedByState && player != null && player.passiveItems != null
                && player.passiveItems.Contains(minimapDockDraggedItem)
                && minimapDockDraggedItem.CanActuallyBeDropped(owner);

            MinimapDockDragRules.DragReleaseAction action = MinimapDockDragRules.ResolveDragRelease(
                true, minimapDockDragMoved, minimapDockDragStartMouse.y, mousePos.y,
                dockTopY, Screen.height, canDrop);

            PassiveItem itemToDrop = minimapDockDraggedItem;
            ClearMinimapDockDragState(true);
            if (action != MinimapDockDragRules.DragReleaseAction.None)
            {
                minimapDockSuppressTeleport = true;
                SuppressMinimapDockHoverThisFrame();
            }

            if (action == MinimapDockDragRules.DragReleaseAction.Drop)
            {
                ClearMinimapDockHoverState();
                player.DropPassiveItem(itemToDrop);
                if (!player.passiveItems.Contains(itemToDrop))
                {
                    if (minimapUiDeselectMethod != null) minimapUiDeselectMethod.Invoke(__instance, null);
                    ArrangeDockItemsAfterDrop(__instance);
                }
            }
        }

        private static void MinimapDeactivateDockDragPostfix(MinimapUIController __instance)
        {
            ClearMinimapDockDragState(true);
            ClearMinimapDockHoverState();
            minimapDockSuppressTeleport = false;
        }

        private static void MinimapDropSelectedItemPostfix(MinimapUIController __instance)
        {
            ClearMinimapDockHoverState();
            if (__instance == null || minimapUiActiveField == null) return;
            if (!(bool)minimapUiActiveField.GetValue(__instance)) return;
            ArrangeDockItemsAfterDrop(__instance);
        }

        // Player statistics: instance storage and native/network boundary.
        private readonly PlayerStatsTable statsTable =
            new PlayerStatsTable(MaxPeers, PlayerStatsWire.StatIndexCount);
        // 本机自己那一槽的采集缓冲 / 上一次真正发出去的终值（变化去重的比较对象）。
        internal sealed class StatsLocalState
        {
            public readonly float[] statsScratch = new float[PlayerStatsWire.StatIndexCount];
            public readonly float[] statsLastSent = new float[PlayerStatsWire.StatIndexCount];
            public readonly Dictionary<int, float[]> statsSnapshotRows = new Dictionary<int, float[]>();
            public int statsFloor = -1;
            public int[] statsSnapshotSlots = new int[0];
            public float[][] statsSnapshotValues = new float[0][];
            public float statsSendTimer;
            public float statsSnapshotTimer;
            public float statsDiagTimer;
            public float statsDiagRepeatAt;
            public int statsDiagRevision, statsDiagMeterRevision, statsDiagStealthSlots;
            public long statsDiagFaults, statsDiagMeterFaults;
            public bool statsDirty;
            public bool statsBaselineSent;
            public bool hasStatsSnapshot;
            public uint statsSnapshotRevision;
            public long statsReportsSent, statsSendSkipped, statsDedupSkipped, statsAccepted, statsRejected;
            public long statsSlotMismatch, playerStatsSnapshotsSent, statsSnapshotRejected, statsSnapshotsApplied;
            public long statsSelfDrift, statsCollected, statsCollectFailed, statsNonFinite, statsResendsQueued;
        }
        private readonly StatsLocalState statsLocalState = new StatsLocalState();
        private readonly Dictionary<int, Peer> statsReportOwners = new Dictionary<int, Peer>();

        internal struct StatsPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal StatsPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal uint Magic { get { return EtgMultiplayerPlugin.Magic; } }
            internal byte ProtocolRevision { get { return EtgMultiplayerPlugin.ProtocolRevision; } }
            internal StatsLocalState statsLocalState { get { return owner.statsLocalState; } }
            internal PlayerStatsTable statsTable { get { return owner.statsTable; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal byte mySlot { get { return owner.mySlot; } }
            internal bool hosting { get { return owner.hosting; } }
            internal int myFloor { get { return owner.myFloor; } }
            internal int hostFloorCounter { get { return owner.hostFloorCounter; } }
            internal bool verboseLogs { get { return owner.verboseLogs; } }
            internal bool perfReportAlways { get { return owner.perfReportAlways; } }
            internal bool LocalVitalsReady() { return owner.LocalVitalsReady(); }
            internal object TurboModifier(PlayerController player) { return EnemyProjectileTurboModifier.GetValue(player); }
            internal SendResult SendReport(byte[] packet) { return owner.TrySendWorldPacketToPeer(packet, owner.manualPeer); }
            internal void RememberOwner(int slot) { owner.statsReportOwners[slot] = owner.FindPeerBySlot(slot); }
            internal void ClearOwners() { owner.statsReportOwners.Clear(); }
            internal int MeterDiagnosticState(out long faults, out int slots) { return owner.MeterDiagnosticState(out faults, out slots); }
            internal string DescribeMeterAuthority() { return owner.DescribeMeterAuthority(); }
            internal void LogBoth(string line) { owner.LogBoth(line); }
            internal void BroadcastWorldPacket(byte[] packet) { owner.BroadcastWorldPacket(packet); }
        }

        private int LocalStatsSlot()
        { return PlayerStatsReplication.LocalStatsSlot(new StatsPort(this)); }

        private void NoteLocalStatDirty()
        { PlayerStatsReplication.NoteLocalStatDirty(new StatsPort(this)); }

        private bool CollectLocalStatValues(float[] into)
        { return PlayerStatsReplication.CollectLocalStatValues(new StatsPort(this), into); }

        private void TickPlayerStats(float dt)
        { PlayerStatsReplication.TickPlayerStats(new StatsPort(this), dt); }

        private void LogPlayerStatsWindow(float now)
        { PlayerStatsReplication.LogPlayerStatsWindow(new StatsPort(this), now); }

        private byte[] BuildPlayerStatsPacket(int slot, float[] values)
        { return PlayerStatsReplication.BuildPlayerStatsPacket(new StatsPort(this), slot, values); }

        private void AcceptPlayerStats(int slot, byte[] packet)
        { PlayerStatsReplication.AcceptPlayerStats(new StatsPort(this), slot, packet); }

        private byte[] BuildPlayerStatsSnapshot()
        { return PlayerStatsReplication.BuildPlayerStatsSnapshot(new StatsPort(this)); }

        private void BroadcastPlayerStats()
        { PlayerStatsReplication.BroadcastPlayerStats(new StatsPort(this)); }

        private void HandlePlayerStatsSnapshot(byte[] data)
        { PlayerStatsReplication.HandlePlayerStatsSnapshot(new StatsPort(this), data); }

        private string DescribePlayerStatsAuthority()
        { return PlayerStatsReplication.DescribePlayerStatsAuthority(new StatsPort(this)); }

        private void RefreshPlayerStatsFloor()
        { PlayerStatsReplication.RefreshPlayerStatsFloor(new StatsPort(this)); }

        private void ResetPlayerStatsSession()
        { PlayerStatsReplication.ResetPlayerStatsSession(new StatsPort(this)); }

        public byte[] StatsReportForTest(int slot, float[] values)
        { return PlayerStatsReplication.StatsReportForTest(new StatsPort(this), slot, values); }

        public byte[] StatsSnapshotForTest()
        { return PlayerStatsReplication.StatsSnapshotForTest(new StatsPort(this)); }

        public string StatsAuthorityForTest()
        { return PlayerStatsReplication.StatsAuthorityForTest(new StatsPort(this)); }

        public string StatsValuesForTest(int slot)
        { return PlayerStatsReplication.StatsValuesForTest(new StatsPort(this), slot); }

        // Team HUD: per-plugin owners, existing entry points and native UI adapters.
        private readonly TeamHudPresentation.TeamVitalsLayoutCore teamVitalsLayout = new TeamHudPresentation.TeamVitalsLayoutCore();
        private readonly TeamHudPresentation.HudState hudState = new TeamHudPresentation.HudState();

        private static Camera GameplayCamera()
        {
            if (GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.MainCameraController != null
                && GameManager.Instance.MainCameraController.Camera != null)
                return GameManager.Instance.MainCameraController.Camera;
            return null;
        }

        // Gameplay viewport in IMGUI coordinates (top-left origin, Y downward).
        // Camera.pixelRect is bottom-up, hence the explicit Y flip; when Pixelator
        // attaches a low-res RenderTexture, map normalized camera.rect into Screen space.
        private static Rect CameraHudRect(Camera camera)
        {
            bool normalized = camera != null && camera.targetTexture != null;
            Rect source = camera == null ? default(Rect) : normalized ? camera.rect : camera.pixelRect;
            return TeamHudPresentation.CameraHudRect(source, normalized, Screen.width, Screen.height);
        }

        private Rect HudViewportRect()
        {
            return CameraHudRect(GameplayCamera());
        }

        // Screen-space top-left of the game's rendered area.  GUI coordinates
        // grow downward while Camera.pixelRect is bottom-up, hence the flip.
        private Vector2 HudOrigin()
        {
            Rect viewport = HudViewportRect();
            return new Vector2(viewport.x, viewport.y);
        }

        // World point -> GUI point for the gameplay viewport.  A window whose
        // aspect does not match the render resolution is letterboxed, so the
        // camera's own viewport mapping and IMGUI rect are both needed; raw
        // Screen coordinates put overlays inside the black bars.
        private static bool WorldToHud(Camera camera, Vector3 world, out Vector2 hud)
        {
            hud = Vector2.zero;
            if (camera == null) return false;
            Vector3 viewport = camera.WorldToViewportPoint(world);
            if (viewport.z < 0f) return false;
            return TeamHudPresentation.ViewportToHud(CameraHudRect(camera), viewport, out hud);
        }

        // Steam persona names can be arbitrary length; the team HUD reserves
        // ~76px for the name before the health value, so trim to what fits.
        private static string FitHudLabel(string name)
        {
            return FitHudLabel(name, 11);
        }

        internal static string FitHudLabel(string name, int maxChars)
        { return TeamHudPresentation.FitHudLabel(name, maxChars); }

        internal static Color SlotColor(int slot)
        { return TeamHudPresentation.SlotColor(slot); }

        // 队伍血条**实际**画到的下沿（GUI 坐标，相对屏幕顶）。掉落物信息卡按它定位（用户 2026-09-21：
        // "两个方框上下排列"）；没画过时为 0。
        internal float TeamVitalsBottom()
        {
            return teamVitalsLayout.Bottom;
        }

        // Four-player HUD and cleanup probes look up the old name as a field or getter.
        private float teamVitalsBottom { get { return TeamVitalsBottom(); } }

        // Native controls use tile scaling and animated motion groups. Their
        // actual IMGUI-space bounds include the rows below the hearts too.
        private bool NativeHealthBottom(out float bottom)
        {
            bottom = 0f;
            if (!GameUIRoot.HasInstance) return false;
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui == null) return false;
            Vector2 origin = HudOrigin();
            float scale = HudScale();
            Rect column = new Rect(origin.x + 12f * scale, origin.y, 160f * scale, Screen.height - origin.y);
            if (ui.heartControllers != null)
                foreach (GameUIHeartController heart in ui.heartControllers)
                    if (heart != null) IncludeNativeHudBottom(heart.GetComponent<dfPanel>(), column, ref bottom);
            if (ui.blankControllers != null)
                foreach (GameUIBlankController blanks in ui.blankControllers)
                    if (blanks != null && blanks.extantBlanks != null)
                        foreach (dfSprite blank in blanks.extantBlanks)
                            IncludeNativeHudBottom(blank, column, ref bottom);
            if (ui.p_playerKeyLabel != null)
                IncludeNativeHudBottom(ui.p_playerKeyLabel.Parent, column, ref bottom);
            if (ui.p_playerCoinLabel != null)
                IncludeNativeHudBottom(ui.p_playerCoinLabel.Parent, column, ref bottom);
            if (ui.p_specialKeySprite != null)
                IncludeNativeHudBottom(ui.p_specialKeySprite.Parent, column, ref bottom);
            return bottom > origin.y;
        }

        private static void IncludeNativeHudBottom(dfControl control, Rect column, ref float bottom)
        {
            if (control == null || !control.IsVisible || !control.enabled
                || !control.gameObject.activeInHierarchy || control.Opacity <= 0f) return;
            TeamHudPresentation.IncludeNativeHudBottom(control.GetScreenRect(), column, ref bottom);
        }

        private float HudScale()
        { return TeamHudPresentation.HudScale(hudState, Screen.height); }

        private void LogPingRows()
        {
            if (!verboseLogs || Time.unscaledTime < hudState.nextPingProbeAt) return;
            hudState.nextPingProbeAt = Time.unscaledTime + 5f;
            int visibleMask = teamVitalsLayout.VisiblePingMask;
            LogBoth("HUD-PING role=" + (IsClient ? "client" : "host")
                + " s0=" + ((visibleMask & 1) != 0 ? hudState.pingRowText[0] : "--")
                + " s1=" + ((visibleMask & 2) != 0 ? hudState.pingRowText[1] : "--")
                + " s2=" + ((visibleMask & 4) != 0 ? hudState.pingRowText[2] : "--")
                + " s3=" + ((visibleMask & 8) != 0 ? hudState.pingRowText[3] : "--")
                + " visible=" + visibleMask + " own=" + mySlot
                + " local[" + PingText(LocalPingMs(0)) + "," + PingText(LocalPingMs(1)) + ","
                + PingText(LocalPingMs(2)) + "," + PingText(LocalPingMs(3)) + "]"
                + " table[" + PingText(DisplayedPingMs(0)) + "," + PingText(DisplayedPingMs(1)) + ","
                + PingText(DisplayedPingMs(2)) + "," + PingText(DisplayedPingMs(3)) + "]"
                + " " + PingChainProbe());
        }

        private static string PingText(float value)
        { return TeamHudPresentation.PingText(value); }

        private bool IsBlockingOverlayUiOpen()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool gamePaused = gm != null && gm.IsPaused;
            bool minimapFullscreen = Minimap.HasInstance && Minimap.Instance != null && Minimap.Instance.IsFullscreen;
            bool ammonomiconOpen = AmmonomiconController.HasInstance && AmmonomiconController.Instance != null
                && (AmmonomiconController.Instance.IsOpen || AmmonomiconController.Instance.IsOpening);
            return OverlayGateRules.ShouldSuppressWorldHudOverlay(
                gamePaused, personalPauseActive, minimapFullscreen, ammonomiconOpen);
        }

        private void DrawTeamVitals()
        { TeamHudPresentation.DrawTeamVitals(new TeamHudPort(this)); }

        internal struct TeamHudPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal TeamHudPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal TeamHudPresentation.HudState State { get { return owner.hudState; } }
            internal TeamHudPresentation.TeamVitalsLayoutCore Layout { get { return owner.teamVitalsLayout; } }
            internal bool CanDraw()
            {
                if (!owner.sessionStarted || !GameManager.HasInstance || owner.playerVitals.Count == 0) return false;
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || GameManager.IsBossIntro
                    || gm.IsPaused || owner.settlementVisible || owner.gameOverRequested || !GameUIRoot.HasInstance) return false;
                GameUIRoot ui = GameUIRoot.Instance;
                return ui != null && ui.IsCoreUIVisible() && ui.Manager != null && ui.Manager.enabled
                    && ui.Manager.RenderCamera != null && ui.Manager.RenderCamera.enabled;
            }

            internal float Scale { get { return owner.HudScale(); } }
            internal Rect Viewport { get { return owner.HudViewportRect(); } }
            internal bool NativeHealthBottom(out float bottom) { return owner.NativeHealthBottom(out bottom); }
            internal int ScreenWidth { get { return Screen.width; } }
            internal bool TopRightBadge { get { return owner.versionBadgeTailState.VersionBadgePlacement(owner) == VersionBadge.VersionBadgeTopRight; } }
            internal float BadgeWidth { get { return owner.versionBadgeTailState.Width; } }
            internal float CornerShift { get { return owner.versionBadgeTailState.hudCornerShift; } }
            internal string Dock { get { return owner.cfgTeamHudDock != null ? owner.cfgTeamHudDock.Value : "TopLeft"; } }
            internal float OffsetX { get { return owner.cfgTeamHudOffsetX != null ? owner.cfgTeamHudOffsetX.Value : 0f; } }
            internal float OffsetY { get { return owner.cfgTeamHudOffsetY != null ? owner.cfgTeamHudOffsetY.Value : 0f; } }

            internal bool IsClient { get { return owner.IsClient; } }
            internal int LocalSlot { get { return owner.mySlot; } }
            internal bool HasRemote(int slot) { return owner.remotePlayers.ContainsKey(slot); }
            internal bool HasVitals(int slot) { return owner.playerVitals.ContainsKey(slot); }
            internal bool TryGetVitals(int slot, out float health, out float maximum, out float armor)
            {
                PlayerVitals vitals;
                if (!owner.playerVitals.TryGetValue(slot, out vitals)) { health = maximum = armor = 0f; return false; }
                health = vitals.health;
                maximum = vitals.maximum;
                armor = vitals.armor;
                return true;
            }
            internal string SlotLabel(int slot) { return slotLabels[slot]; }
            internal string DisplayName(int slot) { return owner.DisplayName(slot); }
            internal float DisplayedPingMs(int slot) { return owner.DisplayedPingMs(slot); }
            internal bool IsCoopDown(int slot) { return owner.IsCoopDown(slot); }
            internal bool LockedDifficulty { get { return owner.hasLockedFloorDifficulty; } }
            internal byte PresetId { get { return owner.GetActiveFloorDifficultyRules().PresetId; } }
            internal int ActivePlayerCount { get { return owner.GetActiveFloorPlayerCount(); } }
            internal bool Chinese { get { return UiLanguageIsChinese(); } }
            internal string BlankCapText { get { return owner.GetBlankBossCapHudText(); } }
            internal void LogPingRows() { owner.LogPingRows(); }

            internal void EnsureStyles()
            {
                TeamHudPresentation.HudState hudState = owner.hudState;
                if (hudState.teamNameStyle != null) return;
                float fontScale = hudState.hudScale > 0f ? hudState.hudScale : owner.HudScale();
                hudState.teamNameStyle = new GUIStyle(GUI.skin.label);
                hudState.teamNameStyle.fontSize = Mathf.RoundToInt(12f * fontScale);
                hudState.teamNameStyle.normal.textColor = Color.white;
                hudState.teamValueStyle = new GUIStyle(hudState.teamNameStyle);
                // 用户 2026-09-21：血条数字要与"名字后面的延迟"**同一列对齐**（原先右对齐、贴到 170 太靠右）。
                hudState.teamValueStyle.alignment = TextAnchor.UpperLeft;
                hudState.teamValueStyle.fontSize = Mathf.RoundToInt(11f * fontScale);
                hudState.teamLatencyStyle = new GUIStyle(hudState.teamNameStyle);
                hudState.teamLatencyStyle.fontSize = Mathf.RoundToInt(11f * fontScale);
            }

            internal Color Ink { get { return GUI.color; } set { GUI.color = value; } }
            internal void Label(Rect rect, string text, GUIStyle style) { GUI.Label(rect, text, style); }
            internal void Fill(Rect rect) { GUI.DrawTexture(rect, Texture2D.whiteTexture); }
        }
    }
}
