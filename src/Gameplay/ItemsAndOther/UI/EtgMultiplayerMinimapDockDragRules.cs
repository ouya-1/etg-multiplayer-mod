using System;

namespace EtgMultiplayer
{
    /// <summary>
    /// Pure helper rules for Tab fullscreen minimap panel visibility and bottom-dock drag-to-drop.
    /// </summary>
    internal static class MinimapDockDragRules
    {
        internal enum DragReleaseAction
        {
            None = 0,
            Cancel = 1,
            Drop = 2
        }

        /// <summary>
        /// PC minimap panels (including the bottom passive dock drop panel) should be visible
        /// when using keyboard/mouse and either holding the map key or keeping the map toggled open.
        /// </summary>
        internal static bool ShouldShowPcMinimapPanels(bool mapActionPressed, bool heldOpen, bool isKeyboardAndMouse)
        {
            return isKeyboardAndMouse && (mapActionPressed || heldOpen);
        }

        /// <summary>
        /// Returns true once pointer movement exceeds the click-vs-drag deadzone scaled by screen height.
        /// </summary>
        internal static bool HasEnteredDrag(float deltaX, float deltaY, float screenHeight)
        {
            float threshold = Math.Max(10f, screenHeight * 0.012f);
            return (deltaX * deltaX + deltaY * deltaY) >= threshold * threshold;
        }

        /// <summary>
        /// Returns true when the pointer was dragged upward past the minimum lift and above the dock strip.
        /// </summary>
        internal static bool ShouldDropOnRelease(float startMouseY, float currentMouseY, float dockTopScreenY, float screenHeight)
        {
            float minLift = Math.Max(48f, screenHeight * 0.07f);
            if ((currentMouseY - startMouseY) < minLift) return false;
            if (dockTopScreenY > 0f)
            {
                float clearance = Math.Max(16f, screenHeight * 0.02f);
                if (currentMouseY <= dockTopScreenY + clearance) return false;
            }
            return true;
        }

        /// <summary>
        /// Decides whether releasing a pressed dock item leaves selection as a click, cancels, or drops it.
        /// </summary>
        internal static DragReleaseAction ResolveDragRelease(
            bool wasDragging,
            bool dragMoved,
            float startMouseY,
            float currentMouseY,
            float dockTopScreenY,
            float screenHeight,
            bool canDrop)
        {
            if (!wasDragging || !dragMoved) return DragReleaseAction.None;
            if (canDrop && ShouldDropOnRelease(startMouseY, currentMouseY, dockTopScreenY, screenHeight))
                return DragReleaseAction.Drop;
            return DragReleaseAction.Cancel;
        }
    }
}
