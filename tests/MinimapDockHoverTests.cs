using System;

namespace EtgMultiplayer
{
    public static class MinimapDockHoverTests
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void RequireNear(float actual, float expected, float eps, string message)
        {
            if (Math.Abs(actual - expected) > eps)
                throw new Exception(message + " (actual=" + actual + ", expected=" + expected + ")");
        }

        public static int Main()
        {
            // 1. ShouldTrackDockHover gating matrix
            Require(MinimapDockHoverRules.ShouldTrackDockHover(true, true, true, false, false, false),
                "Active fullscreen KBM minimap with no drag/pan/overlay must track hover");
            Require(!MinimapDockHoverRules.ShouldTrackDockHover(false, true, true, false, false, false),
                "Inactive minimap controller must not track hover");
            Require(!MinimapDockHoverRules.ShouldTrackDockHover(true, false, true, false, false, false),
                "Non-fullscreen minimap must not track hover");
            Require(!MinimapDockHoverRules.ShouldTrackDockHover(true, true, false, false, false, false),
                "Non-PC/controller or closed map panel must not track hover");
            Require(!MinimapDockHoverRules.ShouldTrackDockHover(true, true, true, true, false, false),
                "Active dock drag-to-drop must suppress hover tooltip");
            Require(!MinimapDockHoverRules.ShouldTrackDockHover(true, true, true, false, true, false),
                "Active map panning must suppress hover tooltip");
            Require(!MinimapDockHoverRules.ShouldTrackDockHover(true, true, true, false, false, true),
                "Blocking overlay (pause/Ammonomicon/F10/settlement) must suppress hover tooltip");
            Console.WriteLine("PASS hover-gate-matrix");

            // 2. PickClosestWithinRadius
            float[] xs = new float[] { 10f, 15f, 20f };
            float[] ys = new float[] { 0f, 0f, 0f };
            Require(MinimapDockHoverRules.PickClosestWithinRadius(10.2f, 0.1f, xs, ys, 3, 2f) == 0,
                "Cursor near item 0 must pick 0");
            Require(MinimapDockHoverRules.PickClosestWithinRadius(14.5f, 0f, xs, ys, 3, 6f) == 1,
                "Overlapping hit radii must pick closest item (1)");
            Require(MinimapDockHoverRules.PickClosestWithinRadius(12.5f, 0f, xs, ys, 3, 4f) == 0,
                "Exact tie must preserve lower index (0)");
            Require(MinimapDockHoverRules.PickClosestWithinRadius(30f, 0f, xs, ys, 3, 2f) == -1,
                "Cursor outside hitRadius must return -1");
            Require(MinimapDockHoverRules.PickClosestWithinRadius(10f, 0f, xs, ys, 0, 2f) == -1,
                "Empty dock must return -1");
            Require(MinimapDockHoverRules.PickClosestWithinRadius(10f, 0f, xs, ys, 3, 0f) == -1,
                "Zero hitRadius must return -1");
            Console.WriteLine("PASS closest-hit-selection");

            // 3. ComputeMaxTooltipHeight
            // 1080p: dock top = 110, item top = 120, margin = 10, gap = 14 -> available = 1080 - 120 - 14 - 10 = 936 -> capped at 520
            RequireNear(MinimapDockHoverRules.ComputeMaxTooltipHeight(110f, 120f, 1080f, 10f, 14f, 520f),
                520f, 0.01f, "1080p should cap at maxPreferredHeight");
            // Small screen 540p: dock top = 80, item top = 86, margin = 10, gap = 14 -> available = 540 - 86 - 14 - 10 = 430
            RequireNear(MinimapDockHoverRules.ComputeMaxTooltipHeight(80f, 86f, 540f, 10f, 14f, 520f),
                430f, 0.01f, "540p should clamp to available space above dock");
            // Fallback when dock/item top is 0: floor = 1000 * 0.14 = 140 -> available = 1000 - 140 - 14 - 10 = 836 -> capped at 500
            RequireNear(MinimapDockHoverRules.ComputeMaxTooltipHeight(0f, 0f, 1000f, 10f, 14f, 500f),
                500f, 0.01f, "Zero dock/item top should fall back cleanly");
            Console.WriteLine("PASS max-height-calculation");

            // 4. ComputeTooltipPosition (centered above item, clamped horizontally & vertically)
            float gx, gy;
            // Center of 1920x1080
            MinimapDockHoverRules.ComputeTooltipPosition(960f, 100f, 110f, 400f, 300f, 1920f, 1080f, 10f, 14f, out gx, out gy);
            RequireNear(gx, 760f, 0.01f, "Centered X should be anchor - width/2");
            RequireNear(gy, 1080f - 110f - 14f - 300f, 0.01f, "Y should sit gapAboveDock above max(dockTop, itemTop)");

            // Near left edge -> clamped to margin
            MinimapDockHoverRules.ComputeTooltipPosition(50f, 100f, 110f, 400f, 300f, 1920f, 1080f, 10f, 14f, out gx, out gy);
            RequireNear(gx, 10f, 0.01f, "Left edge must clamp to margin");

            // Near right edge -> clamped to screenWidth - margin - width
            MinimapDockHoverRules.ComputeTooltipPosition(1880f, 100f, 110f, 400f, 300f, 1920f, 1080f, 10f, 14f, out gx, out gy);
            RequireNear(gx, 1920f - 10f - 400f, 0.01f, "Right edge must clamp inside screen");

            // Very tall tooltip -> clamped to top margin
            MinimapDockHoverRules.ComputeTooltipPosition(960f, 300f, 300f, 400f, 900f, 1920f, 1080f, 10f, 14f, out gx, out gy);
            RequireNear(gy, 10f, 0.01f, "Tall tooltip must clamp to top margin");
            Console.WriteLine("PASS tooltip-positioning");

            Console.WriteLine("SUMMARY PASS");
            return 0;
        }
    }
}
