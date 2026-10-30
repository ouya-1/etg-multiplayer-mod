using System;

namespace EtgMultiplayer
{
    // #389 离线：右上角避让的纯函数（真源 src/EtgMultiplayerHudCorner.cs）。
    // 读数取自 2026-10-30 native-389e 的实机控件枚举，不用估算值。
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;

        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }

        public static int Main()
        {
            // 1) 1920x1080 原生 KeySprite 实测 rect（native-389e A/ui-foyer）：1776,12 56x76。
            Check(HudCornerCrowded(1920f, 1776f, 12f, 1832f, 88f), "1080p KeySprite crowds the corner");
            // 2) 同一轮 KeyLabel 实测：1840,4 74.7x44。
            Check(HudCornerCrowded(1920f, 1840f, 4f, 1914.7f, 48f), "1080p KeyLabel crowds the corner");
            // 3) 960x540 实测 rect：888,6 28x38。
            Check(HudCornerCrowded(960f, 888f, 6f, 916f, 44f), "540p KeySprite crowds the corner");
            // 4) MetaCurrencyPanel 整体实测 1788,0 128x160 —— 也落在保留带里。
            Check(HudCornerCrowded(1920f, 1788f, 0f, 1916f, 160f), "1080p MetaCurrencyPanel crowds the corner");

            // 5) 保留带之外一律不算：心跳条/哥布林等在左边，地牢里的元素不在右上角。
            Check(!HudCornerCrowded(1920f, 12f, 12f, 1665f, 76f), "left-side heart panel is not a blocker");
            Check(!HudCornerCrowded(1920f, 1604f, 1008f, 1864f, 1080f), "bottom-right label is not a blocker");
            // 6) 右上角但整体在保留带下方的（暂停页的右侧大面板 1772,80 440x920）不算。
            Check(!HudCornerCrowded(1920f, 1772f, 80f, 2212f, 1000f), "panel below the band is not a blocker");
            // 7) 右上角但整体在保留带上方的也不算（y 负数）。
            Check(!HudCornerCrowded(1920f, 1800f, -40f, 1900f, -2f), "above the band is not a blocker");

            // 8) 下移量 = 遮挡元素下沿 + 间隙 - 时钟上沿；480p 用实测 44 -> 44 + 6 - 6 = 44。
            Check(HudCornerShiftFor(true, 44f) == 44f, "540p shift lands the clock just below the icon");
            Check(HudCornerShiftFor(true, 160f) == 160f, "1080p shift uses the whole panel bottom");
            // 9) 未受挤压时一个像素都不动 —— 用户 2026-10-06 接受的位置。
            Check(HudCornerShiftFor(false, 999f) == 0f, "no blocker keeps the accepted position");
            // 10) 遮挡元素下沿高于时钟上沿时也下移（间隙仍然生效），但绝不返回负数。
            Check(HudCornerShiftFor(true, 0f) == 0f, "blocker above the clock does not move it up");

            // 11) 下移之后，时钟与角标都完整落在遮挡元素下沿之下：这就是票面的验收条件。
            float[] bottoms = { 44f, 88f, 160f };
            foreach (float blockerBottom in bottoms)
            {
                float shift = HudCornerShiftFor(true, blockerBottom);
                float clockTop = HudClockTop + shift;
                float clockBottom = clockTop + HudClockHeight;
                float badgeTop = clockTop + HudClockHeight + HudBadgeGap;
                float badgeBottom = badgeTop + HudBadgeHeight;
                Check(clockTop >= blockerBottom, "clock starts below the blocker at " + blockerBottom);
                Check(badgeTop >= clockBottom, "badge stays under the clock at " + blockerBottom);
                // 下移之后这一块自身不再落进「保留带」判据里压住原生（判据用的是原始带，故这里只查几何）。
                Check(badgeBottom > clockBottom, "badge below clock");
            }
            // 12) 下移后仍在屏幕内（1920x1080 与 960x540 两档）。
            foreach (float[] pair in new float[][] { new float[] { 1920f, 1080f }, new float[] { 960f, 540f } })
            {
                float shift = HudCornerShiftFor(true, pair[1] > 600f ? 160f : 44f);
                float clockBottom = HudClockTop + shift + HudClockHeight;
                float badgeBottom = clockBottom + HudBadgeGap + HudBadgeHeight;
                Check(badgeBottom < pair[1], "shifted clock and badge stay on screen at " + pair[0] + "x" + pair[1]);
                Check(pair[0] - HudClockLeftInset >= 0f, "clock left edge stays positive at " + pair[0]);
            }
            // 13) 常量自洽：角标上沿的旧常量与「时钟 + 间隙」一致（避免两处各自漂移）。
            Check(HudClockTop + HudClockHeight + HudBadgeGap == 28f, "badge top constant matches the clock band");

            Console.WriteLine("HUD-CORNER checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
