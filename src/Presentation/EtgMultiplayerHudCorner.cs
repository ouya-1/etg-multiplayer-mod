namespace EtgMultiplayer
{
    // #389：右上角避让的**纯函数**部分（不含任何 Unity 类型，离线测试直接编译本文件）。
    //
    // 2026-10-30 实机控件枚举 + 对照截图定案：前厅与暂停页右上角那块白色碎块不是 Mod 画的，
    // 是**原生**的 `MetaCurrencyPanel` → `KeySprite`(`hbux_icon_001`) + `KeyLabel`(钥匙数)。
    // 隐藏这两个控件后碎块整体消失（白色像素 911 → 22，剩下的 22 是时钟数字）。
    //
    // 原生这块在 1920x1080 下占 x 1788..1916、y 0..160；用户 2026-10-06 接受的系统时钟在
    // x 1794..1914、y 6..26，版本角标在 y 28..46，正好压在上面。票面「如果是原生元素，
    // 时钟和角标不再盖住它」的落地方式就是：原生占着右上角时，把时钟与角标整体下移到它下方；
    // 原生不占（地牢、主菜单等）时保持用户接受的原位，一个像素都不动。
    public partial class EtgMultiplayerPlugin
    {
        internal const float HudClockLeftInset = 126f;   // 时钟左边 = Screen.width - 126（既有位置）
        internal const float HudClockWidth = 120f;
        internal const float HudClockHeight = 20f;
        internal const float HudClockTop = 6f;
        internal const float HudBadgeGap = 2f;           // 时钟下沿到角标上沿（28 - 26）
        internal const float HudBadgeHeight = 18f;
        internal const float HudCornerGap = 6f;          // 下移后与原生元素之间留的空

        // 每帧由 TickHudCorner() 写入：0 = 用户接受的原位；>0 = 整体下移的像素数。
        internal float hudCornerShift;

        // 原生元素是否落进「时钟 + 角标」这条右上角保留带。四个边界都是屏幕像素、y 自上而下。
        internal static bool HudCornerCrowded(float screenWidth, float left, float top, float right, float bottom)
        {
            float bandBottom = HudClockTop + HudClockHeight + HudBadgeGap + HudBadgeHeight;
            return right > screenWidth - HudClockLeftInset && left < screenWidth
                && bottom > HudClockTop && top < bandBottom;
        }

        // 让开后时钟上沿要落到哪里：原生元素下沿 + 间隙；未受挤压时是 0。
        internal static float HudCornerShiftFor(bool crowded, float blockerBottom)
        {
            if (!crowded) return 0f;
            float shift = blockerBottom + HudCornerGap - HudClockTop;
            return shift > 0f ? shift : 0f;
        }
    }
}
