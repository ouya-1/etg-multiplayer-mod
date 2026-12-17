using System;

namespace EtgMultiplayer
{
    /// <summary>
    /// Pure helper rules for Tab fullscreen minimap bottom-dock item hover tooltip.
    /// </summary>
    internal static class MinimapDockHoverRules
    {
        /// <summary>
        /// Returns true only when the fullscreen minimap is active on keyboard/mouse,
        /// no drag-to-drop or map panning is underway, and no blocking overlay is open.
        /// </summary>
        internal static bool ShouldTrackDockHover(
            bool minimapActive,
            bool isFullscreen,
            bool showPcPanels,
            bool isDraggingDockItem,
            bool isPanning,
            bool blockedByOverlay)
        {
            return minimapActive
                && isFullscreen
                && showPcPanels
                && !isDraggingDockItem
                && !isPanning
                && !blockedByOverlay;
        }

        /// <summary>
        /// Picks the closest dock item center strictly within <paramref name="hitRadius"/> of the cursor.
        /// Ties preserve the lower index (matching vanilla SelectDockItem scan order).
        /// Returns -1 when no item is within range.
        /// </summary>
        internal static int PickClosestWithinRadius(
            float cursorX,
            float cursorY,
            float[] centerXs,
            float[] centerYs,
            int count,
            float hitRadius)
        {
            if (centerXs == null || centerYs == null || count <= 0 || hitRadius <= 0f) return -1;
            int limit = Math.Min(count, Math.Min(centerXs.Length, centerYs.Length));
            float bestDistSq = hitRadius * hitRadius;
            int bestIndex = -1;
            for (int i = 0; i < limit; i++)
            {
                float dx = centerXs[i] - cursorX;
                float dy = centerYs[i] - cursorY;
                float distSq = dx * dx + dy * dy;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestIndex = i;
                }
            }
            return bestIndex;
        }

        /// <summary>
        /// Computes the maximum tooltip height that fits above the bottom dock strip
        /// without overlapping the dock or running off the top of the screen.
        /// Screen Y coordinates use Unity's bottom-up convention (0 = bottom).
        /// </summary>
        internal static float ComputeMaxTooltipHeight(
            float dockTopScreenY,
            float itemTopScreenY,
            float screenHeight,
            float margin,
            float gapAboveDock,
            float maxPreferredHeight)
        {
            if (screenHeight <= 0f || maxPreferredHeight <= 0f) return 0f;
            float floorScreenY = Math.Max(dockTopScreenY, itemTopScreenY);
            if (floorScreenY <= 0f) floorScreenY = screenHeight * 0.14f;
            float available = (screenHeight - floorScreenY - gapAboveDock) - margin;
            if (available <= 0f) return 0f;
            return Math.Min(maxPreferredHeight, available);
        }

        /// <summary>
        /// Computes top-left IMGUI coordinates (0 = top-left) so the tooltip sits centered
        /// above the hovered dock item and stays clamped within the screen bounds.
        /// </summary>
        internal static void ComputeTooltipPosition(
            float anchorScreenX,
            float dockTopScreenY,
            float itemTopScreenY,
            float tooltipWidth,
            float tooltipHeight,
            float screenWidth,
            float screenHeight,
            float margin,
            float gapAboveDock,
            out float guiX,
            out float guiY)
        {
            float maxX = Math.Max(margin, screenWidth - margin - tooltipWidth);
            guiX = Clamp(anchorScreenX - tooltipWidth * 0.5f, margin, maxX);

            float floorScreenY = Math.Max(dockTopScreenY, itemTopScreenY);
            if (floorScreenY <= 0f) floorScreenY = screenHeight * 0.14f;
            float bottomGuiY = screenHeight - floorScreenY - gapAboveDock;
            float maxY = Math.Max(margin, screenHeight - margin - tooltipHeight);
            guiY = Clamp(bottomGuiY - tooltipHeight, margin, maxY);
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
