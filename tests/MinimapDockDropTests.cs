using System;

namespace EtgMultiplayer
{
    public static class MinimapDockDropTests
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        public static int Main()
        {
            // 1. Panel visibility with Hold-Tab and Toggle-Tab (HeldOpen)
            Require(MinimapDockDragRules.ShouldShowPcMinimapPanels(true, false, true),
                "Hold-Tab with KBM should show panels");
            Require(MinimapDockDragRules.ShouldShowPcMinimapPanels(false, true, true),
                "Toggle-Tab (HeldOpen) with KBM should show panels");
            Require(!MinimapDockDragRules.ShouldShowPcMinimapPanels(true, true, false),
                "Controller must not force PC panels");
            Require(!MinimapDockDragRules.ShouldShowPcMinimapPanels(false, false, true),
                "Closed minimap must not show PC panels");
            Console.WriteLine("PASS pc-panel-visibility");

            // 2. Click vs drag threshold across resolutions
            Require(!MinimapDockDragRules.HasEnteredDrag(4f, 4f, 1080f),
                "Small jitter at 1080p must stay a click");
            Require(MinimapDockDragRules.HasEnteredDrag(0f, 14f, 1080f),
                "Movement past 1080p threshold must enter drag");
            Require(!MinimapDockDragRules.HasEnteredDrag(0f, 20f, 2160f),
                "20px movement at 4K (threshold ~25.9px) should still stay click");
            Require(MinimapDockDragRules.HasEnteredDrag(0f, 28f, 2160f),
                "28px movement at 4K should enter drag");
            Console.WriteLine("PASS drag-threshold");

            // 3. Upward drag release over dock boundary
            Require(MinimapDockDragRules.ShouldDropOnRelease(60f, 220f, 120f, 1080f),
                "Dragging well above dock at 1080p must drop");
            Require(!MinimapDockDragRules.ShouldDropOnRelease(60f, 130f, 120f, 1080f),
                "Release still within dock clearance must cancel");
            Require(!MinimapDockDragRules.ShouldDropOnRelease(100f, 120f, 0f, 1080f),
                "Release below minLift must cancel");
            Require(!MinimapDockDragRules.ShouldDropOnRelease(100f, 70f, 0f, 1080f),
                "Downward drag must cancel");
            Require(MinimapDockDragRules.ShouldDropOnRelease(40f, 140f, 80f, 720f),
                "Dragging above dock at 720p must drop");
            Console.WriteLine("PASS upward-release-threshold");

            // 4. Full ResolveDragRelease state machine
            Require(MinimapDockDragRules.ResolveDragRelease(false, false, 50f, 200f, 100f, 1080f, true)
                == MinimapDockDragRules.DragReleaseAction.None, "Not dragging -> None");
            Require(MinimapDockDragRules.ResolveDragRelease(true, false, 50f, 200f, 100f, 1080f, true)
                == MinimapDockDragRules.DragReleaseAction.None, "Click without drag movement -> None");
            Require(MinimapDockDragRules.ResolveDragRelease(true, true, 50f, 220f, 120f, 1080f, true)
                == MinimapDockDragRules.DragReleaseAction.Drop, "Droppable upward drag -> Drop");
            Require(MinimapDockDragRules.ResolveDragRelease(true, true, 50f, 220f, 120f, 1080f, false)
                == MinimapDockDragRules.DragReleaseAction.Cancel, "Non-droppable upward drag -> Cancel");
            Require(MinimapDockDragRules.ResolveDragRelease(true, true, 50f, 95f, 120f, 1080f, true)
                == MinimapDockDragRules.DragReleaseAction.Cancel, "Release inside dock -> Cancel");
            Console.WriteLine("PASS release-state-machine");

            // 5. OverlayGateRules matrix
            Require(!OverlayGateRules.ShouldSuppressWorldHudOverlay(false, false, false, false),
                "Normal gameplay should not suppress HUD overlays");
            Require(OverlayGateRules.ShouldSuppressWorldHudOverlay(true, false, false, false),
                "Game paused should suppress HUD overlays");
            Require(OverlayGateRules.ShouldSuppressWorldHudOverlay(false, true, false, false),
                "Personal pause should suppress HUD overlays");
            Require(OverlayGateRules.ShouldSuppressWorldHudOverlay(false, false, true, false),
                "Fullscreen minimap should suppress HUD overlays");
            Require(OverlayGateRules.ShouldSuppressWorldHudOverlay(false, false, false, true),
                "Ammonomicon open should suppress HUD overlays");
            Console.WriteLine("PASS overlay-gate-rules");

            Console.WriteLine("SUMMARY PASS");
            return 0;
        }
    }
}
