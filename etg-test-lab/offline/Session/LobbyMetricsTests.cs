using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // #365 大厅三处纯计算（src/EtgMultiplayerLobbyMetrics.cs）的离线核对：位图字不缩小、顶栏右侧按钮避开
    // 系统时钟格、版本角标的底栏空位夹在两侧按钮之间。实机读数（2026-10-29）：大厅 GUIManager 的虚拟高
    // 在 540p 与 1080p 都是 810，大厅位图字号 12。
    internal static class LobbyMetricsTests
    {
        private static int checks, failures;
        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }

        public static int Main()
        {
            Check(typeof(LobbyMetrics).DeclaringType == null && typeof(LobbyMetrics).IsNotPublic &&
                typeof(LobbyMetrics).IsSealed && typeof(LobbyMetrics).IsAbstract, "namespace-level static metrics");
            Check(typeof(LobbyLayout).DeclaringType == null && typeof(LobbyLayout).IsNotPublic &&
                typeof(LobbyLayout).IsValueType, "namespace-level layout value type");
            LobbyLayout page = new LobbyLayout(1280f, 720f);
            Check(page.Width == 1280f && page.Height == 720f && page.LeftWidth == 800f &&
                page.RightX == 848f && page.RightWidth == 400f && page.Bottom == 618f &&
                page.FooterY == 653f, "two columns, gap and footer at design resolution");
            Check(LobbyMetrics.LobbyHeaderRight(1280f, 2f, 0f) == 1110f &&
                Math.Abs(LobbyMetrics.LobbyHeaderRight(1280f, 1f, 900f) - 742.4f) < 0.001f,
                "header reserves minimum rail and caps wide badges");

            float px540 = LobbyMetrics.LobbyScreenScale(1f, 810f, 540f), px1080 = LobbyMetrics.LobbyScreenScale(1f, 810f, 1080f);
            Check(Math.Abs(px540 - 2f / 3f) < 1e-5f && Math.Abs(px1080 - 4f / 3f) < 1e-5f, "pixels per unit at 540p/1080p");
            Check(Math.Abs(LobbyMetrics.LobbyScreenScale(1.125f, 810f, 540f) - 0.75f) < 1e-5f, "960x540 layout scale is 0.75 on screen");
            Check(LobbyMetrics.LobbyScreenScale(1f, 0f, 540f) == 0f, "unknown virtual height gives 0");

            foreach (float px in new float[] { 0.5f, 2f / 3f, 1f, 4f / 3f, 2f })
                foreach (int font in new int[] { 8, 12, 16, 24 })
                    foreach (float pixels in new float[] { 14f, 16f, 18f, 20f, 22f, 24f, 28f })
                    {
                        float design = pixels / font, scale = LobbyMetrics.LobbyTextScale(pixels, font, px);
                        string label = pixels + "px font " + font + " ppu " + px;
                        Check(scale * px >= 1f - 1e-5f, "bitmap glyphs never minified: " + label);
                        Check(scale >= design - 1e-6f, "never smaller than designed: " + label);
                        if (design * px >= 1f) Check(Math.Abs(scale - design) < 1e-6f, "unchanged once at 1:1 or larger: " + label);
                    }
            // 540p：14/16 号字抬到 1:1（12 号位图字 = 18 虚拟单位 = 屏幕 12 像素），18 号本来就是 1:1，20 号原样。
            Check(Math.Abs(LobbyMetrics.LobbyTextScale(14f, 12, px540) - 1.5f) < 1e-5f, "540p 14px lifted to 1:1");
            Check(Math.Abs(LobbyMetrics.LobbyTextScale(16f, 12, px540) - 1.5f) < 1e-5f, "540p 16px lifted to 1:1");
            Check(Math.Abs(LobbyMetrics.LobbyTextScale(18f, 12, px540) - 1.5f) < 1e-5f, "540p 18px already 1:1");
            Check(Math.Abs(LobbyMetrics.LobbyTextScale(20f, 12, px540) - 20f / 12f) < 1e-5f, "540p 20px unchanged");
            Check(Math.Abs(LobbyMetrics.LobbyTextScale(14f, 12, px1080) - 14f / 12f) < 1e-5f, "1080p 14px unchanged");
            Check(Math.Abs(LobbyMetrics.LobbyTextScale(14f, 12, 0f) - 14f / 12f) < 1e-5f, "no GUI manager: unchanged");
            Check(LobbyMetrics.LobbyTextScale(14f, 0, px540) >= 1.5f - 1e-5f, "zero font size guarded");

            // 顶栏右侧按钮（44 高）：960x540（屏幕缩放 0.75）起完整落在时钟格（屏幕 y 6..26）下方 4 像素以外，
            // 且留在 90 高的顶栏里；1080p 起保持原位 22。
            foreach (float scale in new float[] { 0.75f, 0.8f, 0.9f, 1f, 1.0667f, 1.25f, 1.36f, 1.5f, 2f, 3f })
            {
                float y = LobbyMetrics.LobbyTopActionY(scale);
                Check(y * scale >= LobbyMetrics.SystemClockCellBottom + 4f - 1e-4f, "top actions clear the clock at scale " + scale);
                Check(y + 44f <= 90f, "top actions inside the band at scale " + scale);
                Check(y >= 22f, "never above the original row at scale " + scale);
            }
            Check(LobbyMetrics.LobbyTopActionY(1.5f) == 22f && LobbyMetrics.LobbyTopActionY(2f) == 22f, "1080p and up keep y=22");
            Check(Math.Abs(LobbyMetrics.LobbyTopActionY(0.75f) - 40f) < 1e-4f, "960x540 row moves to 40");
            foreach (float scale in new float[] { 0.25f, 0.5f, 0.625f })
                Check(LobbyMetrics.LobbyTopActionY(scale) + 44f <= 90f, "tiny screens stay inside the band at " + scale);
            Check(LobbyMetrics.LobbyTopActionY(0f) == 22f && LobbyMetrics.LobbyTopActionY(-1f) == 22f, "unknown scale keeps y=22");

            Rect standard = LobbyMetrics.LobbyBadgeSlot(1280f, 720f, 1f);
            Check(standard.x == 506f && standard.x + standard.width == 944f && standard.y == 634f &&
                standard.height == 86f && page.Width - LobbyMetrics.LobbyPrimaryInset == 960f, "1280x720 badge and primary position");
            foreach (int[] size in new int[][] { new int[] { 960, 540 }, new int[] { 1280, 720 }, new int[] { 1366, 768 },
                new int[] { 1920, 1080 }, new int[] { 1024, 768 }, new int[] { 1680, 1050 }, new int[] { 2560, 1080 },
                new int[] { 3840, 2160 } })
            {
                float W = size[0], H = size[1];
                float scale = Math.Min(W / 1280f, H / 720f);
                float w = W / scale, h = H / scale;
                Rect slot = LobbyMetrics.LobbyBadgeSlot(w, h, scale);
                string label = " at " + size[0] + "x" + size[1];
                float copyRight = LobbyMetrics.LobbyMargin + LobbyMetrics.LobbyCopyWidth;
                float groupRight = Math.Max(LobbyMetrics.LobbyMargin + LobbyMetrics.LobbySecondaryWidth,
                    LobbyMetrics.LobbyLanCopyX + LobbyMetrics.LobbyLanCopyWidth);
                float primaryLeft = w - LobbyMetrics.LobbyMargin - LobbyMetrics.LobbyPrimaryWidth;
                Check(LobbyMetrics.LobbyLanCopyX - copyRight == LobbyMetrics.LobbyGap, "copy buttons separated" + label);
                Check(Math.Abs(slot.x / scale - groupRight - 12f) < 0.001f &&
                    Math.Abs(primaryLeft - (slot.x + slot.width) / scale - LobbyMetrics.LobbyGap) < 0.001f,
                    "badge keeps clearance from both action groups" + label);
                Check(Math.Abs(slot.height / scale - LobbyMetrics.LobbyFooter) < 0.001f &&
                    Math.Abs(slot.y + slot.height - H) < 0.001f, "badge uses the full footer band" + label);
                Check(slot.width >= 218f, "badge slot fits the badge" + label + " (" + slot.width + ")");
                Check(slot.y <= H - 6f - 18f && slot.y + slot.height >= H - 6f, "badge slot covers the badge row" + label);
            }
            Rect narrow = LobbyMetrics.LobbyBadgeSlot(700f, 720f, 1f);
            Check(narrow.width == 0f, "no room gives an empty slot");

            Console.WriteLine("LOBBY-METRICS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

namespace UnityEngine
{
    public static class Mathf
    {
        public static int Max(int a, int b) { return a > b ? a : b; }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static float Min(float a, float b) { return a < b ? a : b; }
    }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; width = w; height = h; }
    }
}
