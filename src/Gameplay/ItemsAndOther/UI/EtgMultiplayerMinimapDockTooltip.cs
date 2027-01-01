using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

// Tab 全屏地图底部道具栏鼠标悬浮详情卡：
// 仅在 Repaint 阶段以非交互方式绘制（不拦截点击、拖拽、滚轮或地图缩放），
// 且在拖拽丢弃、平移地图、暂停或关闭地图时自动隐藏，绝不影响原本的选中/丢弃/传送功能。
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float MinimapDockTooltipMaxWidth = 420f;
        private const float MinimapDockTooltipMaxHeight = 520f;
        private const float MinimapDockTooltipGapAboveDock = 34f;

        private static PassiveItem minimapDockHoveredItem;
        private static tk2dSprite minimapDockHoveredSprite;
        private static MinimapUIController minimapDockHoveredController;
        private static bool minimapDockHoveredIsSecondary;
        private static float minimapDockHoveredAnchorScreenX;
        private static float minimapDockHoveredItemTopScreenY;
        private static float minimapDockHoveredDockTopScreenY;
        private static int minimapDockHoverSuppressFrame = -1;

        private static MinimapUIController minimapDockTopCacheController;
        private static bool minimapDockTopCacheSecondary;
        private static int minimapDockTopCacheScreenW = -1;
        private static int minimapDockTopCacheScreenH = -1;
        private static int minimapDockTopCacheCount = -1;
        private static Vector3 minimapDockTopCacheRelPos;
        private static float minimapDockTopCacheTileScale = -1f;
        private static float minimapDockTopCacheY;

        private static float[] minimapDockHoverScratchX = new float[32];
        private static float[] minimapDockHoverScratchY = new float[32];

        private sealed class MinimapDockTooltipDisplayState
        {
            internal PassiveItem minimapDockTooltipItem;
            internal int minimapDockTooltipSignature = -1;
            internal DropInfoRow minimapDockTooltipRow;
            internal DropInfoVisualModel minimapDockTooltipVisual;
            internal DropInfoVisualLayout minimapDockTooltipLayout;
            internal readonly List<DropInfoHeaderBadgeRect> minimapDockTooltipHeaderBadges =
            new List<DropInfoHeaderBadgeRect>();
            internal float minimapDockTooltipHeaderWidth = -1f;
            internal float minimapDockTooltipHeaderScale = -1f;
            internal float minimapDockTooltipHeaderNameHeight;
            internal float minimapDockTooltipHeaderBadgesHeight;
            internal string minimapDockTooltipHeaderDisplayName = "";
            internal tk2dSpriteCollectionData minimapDockTooltipIconCollection;
            internal int minimapDockTooltipIconSpriteId = -1;
            internal SettlementIcon minimapDockTooltipIcon;
            internal bool minimapDockTooltipIconResolved;
        }

        private readonly MinimapDockTooltipDisplayState minimapDockTooltipDisplayState = new MinimapDockTooltipDisplayState();


        private static void SuppressMinimapDockHoverThisFrame()
        {
            minimapDockHoverSuppressFrame = Time.frameCount;
            ClearMinimapDockHoverState();
        }

        private static void ClearMinimapDockHoverState()
        {
            minimapDockHoveredItem = null;
            minimapDockHoveredSprite = null;
            minimapDockHoveredController = null;
            minimapDockHoveredIsSecondary = false;
            minimapDockHoveredAnchorScreenX = 0f;
            minimapDockHoveredItemTopScreenY = 0f;
            minimapDockHoveredDockTopScreenY = 0f;
            minimapDockTopCacheController = null;
            minimapDockTopCacheCount = -1;
            minimapDockTopCacheTileScale = -1f;
        }

        private void ClearMinimapDockTooltipCache()
        {
            minimapDockTooltipDisplayState.minimapDockTooltipItem = null;
            minimapDockTooltipDisplayState.minimapDockTooltipSignature = -1;
            minimapDockTooltipDisplayState.minimapDockTooltipRow = null;
            minimapDockTooltipDisplayState.minimapDockTooltipVisual = null;
            minimapDockTooltipDisplayState.minimapDockTooltipLayout = null;
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadges.Clear();
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderWidth = -1f;
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderScale = -1f;
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderNameHeight = 0f;
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadgesHeight = 0f;
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderDisplayName = "";
            ClearMinimapDockTooltipIcon();
        }

        private void ClearMinimapDockTooltipIcon()
        {
            DestroySettlementTexture(minimapDockTooltipDisplayState.minimapDockTooltipIcon);
            minimapDockTooltipDisplayState.minimapDockTooltipIcon = null;
            minimapDockTooltipDisplayState.minimapDockTooltipIconCollection = null;
            minimapDockTooltipDisplayState.minimapDockTooltipIconSpriteId = -1;
            minimapDockTooltipDisplayState.minimapDockTooltipIconResolved = false;
        }

        private static bool IsMinimapDockTooltipBlocked()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || gm.IsPaused) return true;
            if (AmmonomiconController.HasInstance && AmmonomiconController.Instance != null
                && (AmmonomiconController.Instance.IsOpen || AmmonomiconController.Instance.IsOpening))
                return true;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && (plugin.personalPauseActive || plugin.panelOpen
                || plugin.IsMinimapTeamEquipmentOverlayOpen()
                || plugin.settlementPending || plugin.settlementFinalized || plugin.settlementVisible))
                return true;
            return false;
        }

        private static bool MinimapDockHoverGate(MinimapUIController controller)
        {
            if (controller == null || minimapUiActiveField == null || minimapUiDockItemsField == null
                || !Minimap.HasInstance || Minimap.Instance == null
                || !GameManager.HasInstance || GameManager.Instance == null
                || GameManager.Instance.PrimaryPlayer == null)
                return false;

            bool minimapActive = controller.m_active;
            bool isFullscreen = Minimap.Instance.IsFullscreen;
            BraveInput input;
            TryGetBraveInput(0, out input);
            bool mapPressed = input != null && input.ActiveActions != null && input.ActiveActions.MapAction.IsPressed;
            bool kbm = input != null && input.IsKeyboardAndMouse();
            bool showPcPanels = MinimapDockDragRules.ShouldShowPcMinimapPanels(mapPressed, Minimap.Instance.HeldOpen, kbm);
            bool isDraggingDock = minimapDockDragging && minimapDockDragMoved;
            bool isPanning = controller.m_isPanning;
            bool blocked = IsMinimapDockTooltipBlocked();

            return MinimapDockHoverRules.ShouldTrackDockHover(
                minimapActive, isFullscreen, showPcPanels, isDraggingDock, isPanning, blocked);
        }

        private static float DockPanelTopScreenY(MinimapUIController controller, bool secondary, int itemCount)
        {
            if (controller == null || controller.minimapCamera == null) return 0f;
            bool isCoop = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            dfControl activePanel = isCoop
                ? (secondary ? (dfControl)controller.CoopDockPanelRight : (dfControl)controller.CoopDockPanelLeft)
                : (dfControl)controller.DockPanel;
            Vector3 relPos = activePanel != null ? activePanel.RelativePosition : Vector3.zero;
            float tileScale = Pixelator.HasInstance && Pixelator.Instance != null
                ? Pixelator.Instance.CurrentTileScale : 0f;
            if (minimapDockTopCacheController == controller
                && minimapDockTopCacheSecondary == secondary
                && minimapDockTopCacheScreenW == Screen.width
                && minimapDockTopCacheScreenH == Screen.height
                && minimapDockTopCacheCount == itemCount
                && minimapDockTopCacheRelPos == relPos
                && Mathf.Approximately(minimapDockTopCacheTileScale, tileScale))
            {
                return minimapDockTopCacheY;
            }

            float computed = 0f;
            if (!isCoop)
            {
                computed = DockTopScreenY(controller);
            }
            else if (activePanel != null)
            {
                try
                {
                    Vector3[] corners = activePanel.GetCorners();
                    if (corners != null)
                    {
                        for (int i = 0; i < corners.Length; i++)
                        {
                            Vector3 screenPoint = controller.minimapCamera.WorldToScreenPoint(corners[i]);
                            if (screenPoint.y > computed) computed = screenPoint.y;
                        }
                    }
                }
                catch (Exception)
                {
                    computed = 0f;
                }
            }

            minimapDockTopCacheController = controller;
            minimapDockTopCacheSecondary = secondary;
            minimapDockTopCacheScreenW = Screen.width;
            minimapDockTopCacheScreenH = Screen.height;
            minimapDockTopCacheCount = itemCount;
            minimapDockTopCacheRelPos = relPos;
            minimapDockTopCacheTileScale = tileScale;
            minimapDockTopCacheY = computed;
            return computed;
        }

        private static int FindClosestDockItemIndex(
            List<Tuple<tk2dSprite, PassiveItem>> items,
            Vector2 cursorWorld,
            float hitRadius,
            out float distSq)
        {
            distSq = float.MaxValue;
            if (items == null || items.Count == 0 || hitRadius <= 0f) return -1;
            int count = items.Count;
            if (minimapDockHoverScratchX.Length < count)
            {
                int nextLen = Math.Max(count, minimapDockHoverScratchX.Length * 2);
                minimapDockHoverScratchX = new float[nextLen];
                minimapDockHoverScratchY = new float[nextLen];
            }
            for (int i = 0; i < count; i++)
            {
                Tuple<tk2dSprite, PassiveItem> entry = items[i];
                if (entry == null || entry.First == null || entry.Second == null)
                {
                    minimapDockHoverScratchX[i] = float.MaxValue;
                    minimapDockHoverScratchY[i] = float.MaxValue;
                    continue;
                }
                Vector2 center = entry.First.WorldCenter;
                minimapDockHoverScratchX[i] = center.x;
                minimapDockHoverScratchY[i] = center.y;
            }
            int idx = MinimapDockHoverRules.PickClosestWithinRadius(
                cursorWorld.x, cursorWorld.y, minimapDockHoverScratchX, minimapDockHoverScratchY, count, hitRadius);
            if (idx >= 0)
            {
                float dx = minimapDockHoverScratchX[idx] - cursorWorld.x;
                float dy = minimapDockHoverScratchY[idx] - cursorWorld.y;
                distSq = dx * dx + dy * dy;
            }
            return idx;
        }

        private static void MinimapUpdateDockHoverPostfix(MinimapUIController __instance, bool __runOriginal)
        {
            if (!__runOriginal || Time.frameCount == minimapDockHoverSuppressFrame)
            {
                ClearMinimapDockHoverState();
                return;
            }
            if (!MinimapDockHoverGate(__instance))
            {
                ClearMinimapDockHoverState();
                return;
            }
            if (__instance.minimapCamera == null || __instance.DockPanel == null
                || !Pixelator.HasInstance || Pixelator.Instance == null)
            {
                ClearMinimapDockHoverState();
                return;
            }

            bool isCoop = GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            float hitRadius = 20f * Pixelator.Instance.CurrentTileScale / 2f * __instance.DockPanel.PixelsToUnits();
            Vector2 cursorWorld = __instance.minimapCamera.ScreenToWorldPoint(Input.mousePosition).XY();

            PassiveItem bestItem = null;
            tk2dSprite bestSprite = null;
            bool bestSecondary = false;
            int bestDockCount = 0;
            float bestDistSq = float.MaxValue;

            bool primaryDockVisible = isCoop
                ? (__instance.CoopDockPanelLeft != null && __instance.CoopDockPanelLeft.IsVisible)
                : __instance.DockPanel.IsVisible;
            if (primaryDockVisible)
            {
                List<Tuple<tk2dSprite, PassiveItem>> primaryItems = __instance.dockItems;
                float distSq;
                int idx = FindClosestDockItemIndex(primaryItems, cursorWorld, hitRadius, out distSq);
                if (idx >= 0)
                {
                    bestItem = primaryItems[idx].Second;
                    bestSprite = primaryItems[idx].First;
                    bestSecondary = false;
                    bestDockCount = primaryItems.Count;
                    bestDistSq = distSq;
                }
            }

            if (isCoop && __instance.CoopDockPanelRight != null && __instance.CoopDockPanelRight.IsVisible)
            {
                List<Tuple<tk2dSprite, PassiveItem>> secondaryItems = __instance.secondaryDockItems;
                float distSq;
                int idx = FindClosestDockItemIndex(secondaryItems, cursorWorld, hitRadius, out distSq);
                if (idx >= 0 && distSq < bestDistSq)
                {
                    bestItem = secondaryItems[idx].Second;
                    bestSprite = secondaryItems[idx].First;
                    bestSecondary = true;
                    bestDockCount = secondaryItems.Count;
                }
            }

            if (bestItem == null || bestSprite == null)
            {
                ClearMinimapDockHoverState();
                return;
            }

            minimapDockHoveredItem = bestItem;
            minimapDockHoveredSprite = bestSprite;
            minimapDockHoveredController = __instance;
            minimapDockHoveredIsSecondary = bestSecondary;

            Vector3 anchorScreen = __instance.minimapCamera.WorldToScreenPoint(bestSprite.WorldCenter);
            Vector3 topScreen = __instance.minimapCamera.WorldToScreenPoint(bestSprite.WorldTopCenter);
            minimapDockHoveredAnchorScreenX = anchorScreen.x;
            minimapDockHoveredItemTopScreenY = Mathf.Max(anchorScreen.y, topScreen.y);
            minimapDockHoveredDockTopScreenY = DockPanelTopScreenY(__instance, bestSecondary, bestDockCount);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
                plugin.PrewarmMinimapDockTooltipIcon(bestSprite.Collection, bestSprite.spriteId);
        }

        private bool IsHoveredDockItemStillPresent()
        {
            if (minimapDockHoveredItem == null || minimapDockHoveredSprite == null
                || minimapDockHoveredController == null) return false;
            List<Tuple<tk2dSprite, PassiveItem>> items = minimapDockHoveredIsSecondary
                ? minimapDockHoveredController.secondaryDockItems
                : minimapDockHoveredController.dockItems;
            return ContainDockItem(items, minimapDockHoveredItem);
        }

        private void DrawMinimapDockTooltip()
        {
            // 仅在 Repaint 阶段绘制与清理：绝不消费鼠标点击、拖拽、滚轮或键盘事件，
            // 也避免在 Layout/MouseMove 等高频事件里重复反射校验。
            if (Event.current == null || Event.current.type != EventType.Repaint) return;

            if (minimapDockHoveredItem == null || minimapDockHoveredSprite == null
                || minimapDockHoveredController == null
                || !MinimapDockHoverGate(minimapDockHoveredController)
                || !IsHoveredDockItemStillPresent())
            {
                ClearMinimapDockHoverState();
                if (minimapDockTooltipDisplayState.minimapDockTooltipItem != null || minimapDockTooltipDisplayState.minimapDockTooltipIcon != null
                    || minimapDockTooltipDisplayState.minimapDockTooltipIconResolved || minimapDockTooltipDisplayState.minimapDockTooltipIconCollection != null)
                    ClearMinimapDockTooltipCache();
                return;
            }

            float scale = HudScale();
            EnsureDropInfoStyles(scale);

            PassiveItem item = minimapDockHoveredItem;
            tk2dSprite sprite = minimapDockHoveredSprite;
            PlayerController fallbackOwner = minimapDockHoveredIsSecondary
                ? GameManager.Instance.SecondaryPlayer
                : GameManager.Instance.PrimaryPlayer;
            PlayerController owner = item.Owner != null ? item.Owner : fallbackOwner;
            bool canDrop = false;
            if (owner != null)
            {
                try { canDrop = item.CanActuallyBeDropped(owner); }
                catch (Exception) { canDrop = false; }
            }

            float pad = DropInfoPanelPad * scale;
            float margin = pad;
            float gapAboveDock = MinimapDockTooltipGapAboveDock * scale;
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            float width = Mathf.Min(MinimapDockTooltipMaxWidth * scale,
                Mathf.Max(0f, Screen.width - margin * 2f));
            float maxTooltipHeight = MinimapDockHoverRules.ComputeMaxTooltipHeight(
                minimapDockHoveredDockTopScreenY,
                minimapDockHoveredItemTopScreenY,
                Screen.height,
                margin,
                gapAboveDock,
                MinimapDockTooltipMaxHeight * scale);
            if (width < 180f * scale || maxTooltipHeight < 80f * scale) return;

            float iconSize = DropInfoPanelIconSize * scale;
            float iconGap = 10f * scale;
            float textWidth = Mathf.Max(40f, width - pad * 2f - iconSize - iconGap);

            SyncMinimapDockTooltipData(item, sprite, owner, canDrop, textWidth, scale);
            if (minimapDockTooltipDisplayState.minimapDockTooltipRow == null || minimapDockTooltipDisplayState.minimapDockTooltipVisual == null) return;

            SyncMinimapDockTooltipHeader(textWidth, scale);

            float badgesGap = minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadges.Count > 0 ? 4f * scale : 0f;
            float headerTextHeight = minimapDockTooltipDisplayState.minimapDockTooltipHeaderNameHeight + badgesGap + minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadgesHeight;
            float headerContentHeight = Mathf.Max(iconSize, headerTextHeight);
            float headerBottomPad = 8f * scale;
            float headerBandHeight = pad + headerContentHeight + headerBottomPad;

            float fullWidth = Mathf.Max(40f, width - pad * 2f);
            if (minimapDockTooltipDisplayState.minimapDockTooltipLayout == null || !minimapDockTooltipDisplayState.minimapDockTooltipLayout.Fits(fullWidth, scale))
                minimapDockTooltipDisplayState.minimapDockTooltipLayout = BuildDropInfoVisualLayout(minimapDockTooltipDisplayState.minimapDockTooltipVisual, fullWidth, scale);

            float bodyTotal = minimapDockTooltipDisplayState.minimapDockTooltipLayout != null ? minimapDockTooltipDisplayState.minimapDockTooltipLayout.totalHeight : 0f;
            float bodyTopGap = bodyTotal > 0f ? 8f * scale : 0f;
            float rawHeight = bodyTotal > 0f
                ? headerBandHeight + unit + bodyTopGap + bodyTotal + pad + 2f * scale
                : headerBandHeight + pad;
            bool truncated = bodyTotal > 0f && rawHeight > maxTooltipHeight + 1f;
            float overflowCueHeight = truncated ? DropInfoLineHeight(dropInfoScrollCueStyle) + 6f * scale : 0f;
            float height = Mathf.Min(maxTooltipHeight, rawHeight);

            float guiX, guiY;
            MinimapDockHoverRules.ComputeTooltipPosition(
                minimapDockHoveredAnchorScreenX,
                minimapDockHoveredDockTopScreenY,
                minimapDockHoveredItemTopScreenY,
                width,
                height,
                Screen.width,
                Screen.height,
                margin,
                gapAboveDock,
                out guiX,
                out guiY);

            Rect panel = new Rect(guiX, guiY, width, height);

            Matrix4x4 prevMatrix = GUI.matrix;
            Color prevColor = GUI.color;
            Color prevContentColor = GUI.contentColor;
            Color prevBackgroundColor = GUI.backgroundColor;
            Color prevNameColor = dropInfoNameStyle.normal.textColor;
            Color prevCueColor = dropInfoScrollCueStyle.normal.textColor;
            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
            GUI.contentColor = Color.white;
            GUI.backgroundColor = Color.white;
            try
            {
                // 主卡片外框 + 顶栏暗带 + 底部分隔线（与掉落物详情卡同主题）
                UiTheme.Panel(panel, UiTheme.WithAlpha(UiTheme.Surface, 0.96f), UiTheme.Brass, scale);
                Rect headerBand = new Rect(panel.x + 2f * unit, panel.y + 2f * unit,
                    panel.width - 4f * unit, Mathf.Max(0f, headerBandHeight - 2f * unit));
                UiTheme.Fill(headerBand, UiTheme.WithAlpha(UiTheme.Band, 0.94f));
                if (bodyTotal > 0f)
                {
                    UiTheme.Fill(new Rect(panel.x + 2f * unit, panel.y + headerBandHeight,
                        panel.width - 4f * unit, unit), UiTheme.Line);
                }

                // 品质边框图标槽位
                float iconTop = panel.y + pad + Mathf.Max(0f, (headerContentHeight - iconSize) * 0.5f);
                Rect iconSlot = new Rect(panel.x + pad, iconTop, iconSize, iconSize);
                UiTheme.Fill(iconSlot, UiTheme.Backdrop);
                UiTheme.Frame(iconSlot, UiTheme.WithAlpha(minimapDockTooltipDisplayState.minimapDockTooltipRow.qualityColor, 0.85f), unit);
                float inset = 3f * scale;
                DrawMinimapDockTooltipIcon(minimapDockTooltipDisplayState.minimapDockTooltipRow, new Rect(iconSlot.x + inset, iconSlot.y + inset,
                    Mathf.Max(4f, iconSlot.width - inset * 2f),
                    Mathf.Max(4f, iconSlot.height - inset * 2f)));

                // 物品名称 + 品质/类型/状态徽章
                float textX = iconSlot.xMax + iconGap;
                float textTop = panel.y + pad + Mathf.Max(0f, (headerContentHeight - headerTextHeight) * 0.5f);
                dropInfoNameStyle.normal.textColor = minimapDockTooltipDisplayState.minimapDockTooltipRow.qualityColor;
                UiSkin.ShadowLabel(new Rect(textX, textTop, textWidth, minimapDockTooltipDisplayState.minimapDockTooltipHeaderNameHeight),
                    minimapDockTooltipDisplayState.minimapDockTooltipHeaderDisplayName, dropInfoNameStyle);
                DrawMinimapDockTooltipHeaderBadges(textX, textTop + minimapDockTooltipDisplayState.minimapDockTooltipHeaderNameHeight + badgesGap, unit);

                // 正文（用非交互的 GUI.BeginGroup 裁切，绝不接管鼠标或滚轮）
                if (bodyTotal > 0f && minimapDockTooltipDisplayState.minimapDockTooltipLayout != null)
                {
                    float viewportTop = panel.y + headerBandHeight + unit + bodyTopGap;
                    float cueReserve = overflowCueHeight > 0f ? overflowCueHeight + 2f * scale : 0f;
                    float viewportHeight = Mathf.Max(0f, panel.yMax - pad - cueReserve - viewportTop);
                    if (viewportHeight > 2f)
                    {
                        Rect viewport = new Rect(panel.x + pad, viewportTop, fullWidth, viewportHeight);
                        GUI.BeginGroup(viewport);
                        try
                        {
                            DrawDropInfoVisualBody(minimapDockTooltipDisplayState.minimapDockTooltipVisual, minimapDockTooltipDisplayState.minimapDockTooltipLayout, scale);
                        }
                        finally
                        {
                            GUI.EndGroup();
                        }
                    }

                    if (overflowCueHeight > 0f)
                    {
                        Rect cueRect = new Rect(panel.x + pad, panel.yMax - pad - overflowCueHeight,
                            fullWidth, overflowCueHeight);
                        UiTheme.Fill(cueRect, UiTheme.WithAlpha(UiTheme.Band, 0.9f));
                        dropInfoScrollCueStyle.normal.textColor = UiTheme.Brass;
                        UiSkin.ShadowLabel(cueRect,
                            MenuText("▼ Full entry in Ammonomicon", "▼ 完整说明请见枪经图鉴"),
                            dropInfoScrollCueStyle);
                    }
                }
            }
            finally
            {
                dropInfoNameStyle.normal.textColor = prevNameColor;
                dropInfoScrollCueStyle.normal.textColor = prevCueColor;
                GUI.backgroundColor = prevBackgroundColor;
                GUI.contentColor = prevContentColor;
                GUI.color = prevColor;
                GUI.matrix = prevMatrix;
            }
        }

        private int ComputeMinimapDockTooltipSignature(PassiveItem item, PlayerController owner, bool canDrop)
        {
            int sig = item.GetInstanceID();
            unchecked
            {
                sig = sig * 31 + item.PickupObjectId;
                sig = sig * 31 + DropInfoTextGeneration;
                sig = sig * 31 + (minimapDockHoveredIsSecondary ? 1 : 0);
                sig = sig * 31 + (canDrop ? 1 : 0);
                List<int> activeSynergies = owner != null ? owner.ActiveExtraSynergies : null;
                if (activeSynergies != null)
                {
                    sig = sig * 31 + activeSynergies.Count;
                    for (int i = 0; i < activeSynergies.Count; i++)
                        sig = sig * 31 + activeSynergies[i];
                }
                sig = sig * 31 + ComputeTeamEquipmentRosterSignature();
            }
            return sig;
        }

        private void SyncMinimapDockTooltipData(PassiveItem item, tk2dSprite sprite, PlayerController owner,
            bool canDrop, float textWidth, float scale)
        {
            int signature = ComputeMinimapDockTooltipSignature(item, owner, canDrop);
            if (minimapDockTooltipDisplayState.minimapDockTooltipItem == item && minimapDockTooltipDisplayState.minimapDockTooltipSignature == signature
                && minimapDockTooltipDisplayState.minimapDockTooltipRow != null && minimapDockTooltipDisplayState.minimapDockTooltipVisual != null)
                return;

            minimapDockTooltipDisplayState.minimapDockTooltipItem = item;
            minimapDockTooltipDisplayState.minimapDockTooltipSignature = signature;
            minimapDockTooltipDisplayState.minimapDockTooltipRow = BuildMinimapDockTooltipRow(item, sprite, textWidth, scale);
            minimapDockTooltipDisplayState.minimapDockTooltipVisual = BuildDropInfoVisual(minimapDockTooltipDisplayState.minimapDockTooltipRow);
            if (minimapDockTooltipDisplayState.minimapDockTooltipVisual != null)
            {
                InjectTeammateSynergiesIntoDockTooltip(item, owner, canDrop, minimapDockTooltipDisplayState.minimapDockTooltipVisual);
                if (!canDrop)
                {
                    DropInfoBadge lockedBadge = new DropInfoBadge();
                    lockedBadge.text = MenuText("Undroppable", "不可丢弃");
                    lockedBadge.tone = DropInfoBadgeTone.Muted;
                    minimapDockTooltipDisplayState.minimapDockTooltipVisual.badges.Add(lockedBadge);
                }
            }
            minimapDockTooltipDisplayState.minimapDockTooltipLayout = null;
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderWidth = -1f;
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderScale = -1f;
        }

        private DropInfoRow BuildMinimapDockTooltipRow(PassiveItem item, tk2dSprite sprite,
            float textWidth, float scale)
        {
            DropInfoRow row = new DropInfoRow();
            row.pickupId = item.PickupObjectId;
            row.pickup = item;
            row.collection = sprite != null ? sprite.Collection : null;
            row.spriteId = sprite != null ? sprite.spriteId : -1;
            row.fullName = DropInfoName(item);
            row.name = FitDropInfoText(row.fullName, textWidth, 16f * scale);
            row.quality = DropInfoQualityText(item.quality);
            row.qualityColor = DropInfoQualityColor(item.quality);
            row.type = DropInfoTextTypeLabel() + " " + DropInfoDetails.ItemType(item, this);

            StringBuilder stats = new StringBuilder();
            try
            {
                bool specialQuality = item.quality == PickupObject.ItemQuality.SPECIAL
                    || item.quality == PickupObject.ItemQuality.EXCLUDED;
                bool sellable = item.CanBeSold;
                if (!sellable) stats.Append(DropInfoTextUnsellable());
                else if (specialQuality) stats.Append(DropInfoTextSale()).Append(" 3");
                else stats.Append(DropInfoTextSale()).Append(' ')
                    .Append(Mathf.Clamp(Mathf.CeilToInt(item.PurchasePrice * 0.1f), 0, 200));
            }
            catch (Exception) { }
            row.stats = stats.ToString();

            row.synergy = FormatDropInfoSynergies(item);
            row.description = DropInfoDescription(item, null);
            row.note = "";
            row.itemNote = DropInfoItemNote(item);
            if (string.IsNullOrEmpty(row.description) && string.IsNullOrEmpty(row.synergy)
                && string.IsNullOrEmpty(row.itemNote))
            {
                row.description = DropInfoTextLabel(DropInfoLabel.Summary) + " "
                    + MenuText("No effect description available.", "暂无效果说明");
            }
            return row;
        }

        private void SyncMinimapDockTooltipHeader(float textWidth, float scale)
        {
            if (minimapDockTooltipDisplayState.minimapDockTooltipRow == null || minimapDockTooltipDisplayState.minimapDockTooltipVisual == null) return;
            if (Mathf.Abs(minimapDockTooltipDisplayState.minimapDockTooltipHeaderWidth - textWidth) < 0.5f
                && Mathf.Abs(minimapDockTooltipDisplayState.minimapDockTooltipHeaderScale - scale) < 0.001f)
                return;

            minimapDockTooltipDisplayState.minimapDockTooltipHeaderWidth = textWidth;
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderScale = scale;

            float twoLineMax = DropInfoLineHeight(dropInfoNameStyle) * 2f + 2f * scale;
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderDisplayName = FitDropInfoMultiline(
                minimapDockTooltipDisplayState.minimapDockTooltipRow.fullName, textWidth, twoLineMax);
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderNameHeight = DropInfoTextHeight(
                dropInfoNameStyle, minimapDockTooltipDisplayState.minimapDockTooltipHeaderDisplayName, textWidth);

            minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadges.Clear();
            float chipPadX = 6f * scale;
            float chipGapX = 4f * scale;
            float chipGapY = 3f * scale;
            float chipHeight = DropInfoLineHeight(dropInfoBadgeStyle) + 2f * scale;
            float cursorX = 0f;
            float cursorY = 0f;
            for (int i = 0; i < minimapDockTooltipDisplayState.minimapDockTooltipVisual.badges.Count; i++)
            {
                DropInfoBadge badge = minimapDockTooltipDisplayState.minimapDockTooltipVisual.badges[i];
                float chipWidth = Mathf.Min(textWidth,
                    MeasureDropInfoWidth(dropInfoBadgeStyle, badge.text) + chipPadX * 2f);
                if (cursorX > 0f && cursorX + chipWidth > textWidth + 0.5f)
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
                minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadges.Add(placement);
                cursorX += chipWidth + chipGapX;
            }
            minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadgesHeight = minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadges.Count > 0
                ? cursorY + chipHeight : 0f;
        }

        private void DrawMinimapDockTooltipHeaderBadges(float startX, float startY, float unit)
        {
            if (minimapDockTooltipDisplayState.minimapDockTooltipRow == null) return;
            for (int i = 0; i < minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadges.Count; i++)
            {
                DropInfoHeaderBadgeRect item = minimapDockTooltipDisplayState.minimapDockTooltipHeaderBadges[i];
                Rect rect = new Rect(startX + item.x, startY + item.y, item.width, item.height);
                Color fill, border, ink;
                DropInfoBadgeColors(item.badge.tone, minimapDockTooltipDisplayState.minimapDockTooltipRow.qualityColor, out fill, out border, out ink);
                UiTheme.Fill(rect, fill);
                UiTheme.Frame(rect, border, unit);
                dropInfoBadgeStyle.normal.textColor = ink;
                UiSkin.ShadowLabel(rect, item.badge.text, dropInfoBadgeStyle);
            }
            dropInfoBadgeStyle.normal.textColor = UiTheme.BrassBright;
        }

        private void DrawMinimapDockTooltipIcon(DropInfoRow row, Rect cell)
        {
            try
            {
                SettlementIcon icon = MinimapDockTooltipIcon(row);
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

        private void PrewarmMinimapDockTooltipIcon(tk2dSpriteCollectionData collection, int spriteId)
        {
            if (minimapDockTooltipDisplayState.minimapDockTooltipIconCollection != collection
                || minimapDockTooltipDisplayState.minimapDockTooltipIconSpriteId != spriteId)
            {
                ClearMinimapDockTooltipIcon();
                minimapDockTooltipDisplayState.minimapDockTooltipIconCollection = collection;
                minimapDockTooltipDisplayState.minimapDockTooltipIconSpriteId = spriteId;
            }
            if (minimapDockTooltipDisplayState.minimapDockTooltipIconResolved) return;
            try
            {
                minimapDockTooltipDisplayState.minimapDockTooltipIcon = collection != null && spriteId >= 0
                    ? ResolveCollectionIcon(collection, spriteId) : null;
            }
            catch (Exception)
            {
                minimapDockTooltipDisplayState.minimapDockTooltipIcon = null;
            }
            minimapDockTooltipDisplayState.minimapDockTooltipIconResolved = true;
        }

        private SettlementIcon MinimapDockTooltipIcon(DropInfoRow row)
        {
            if (minimapDockTooltipDisplayState.minimapDockTooltipIconResolved
                && minimapDockTooltipDisplayState.minimapDockTooltipIconCollection == row.collection
                && minimapDockTooltipDisplayState.minimapDockTooltipIconSpriteId == row.spriteId)
                return minimapDockTooltipDisplayState.minimapDockTooltipIcon;
            return null;
        }
    }
}
