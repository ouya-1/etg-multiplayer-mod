using UnityEngine;

namespace EtgMultiplayer
{
    // dfGUI 用设计坐标；时钟与版本角标在 IMGUI 层按屏幕像素绘制。
    internal static class LobbyMetrics
    {
        internal const float LobbyMargin = 32f, LobbyGap = 16f;
        internal const float LobbyRow = 44f, LobbyAction = 48f;
        internal const float LobbyHeader = 90f, LobbyFooter = 86f;
        internal const float LobbyPrimaryWidth = 288f, LobbySecondaryWidth = 260f;
        internal const float LobbyPrimaryInset = LobbyMargin + LobbyPrimaryWidth;
        internal const float LobbyCopyWidth = 216f, LobbyLanCopyWidth = 230f;
        internal const float LobbyLanCopyX = LobbyMargin + LobbyCopyWidth + LobbyGap;
        internal const float LobbyMaxRailShare = 0.42f;

        // 右侧留出整个版本串和时钟；标签首帧还没测量，先留 340 屏幕像素。
        internal static float LobbyHeaderRight(float width, float screenScale, float badgeWidth)
        {
            float rail = Mathf.Max(340f, badgeWidth + 12f) / Mathf.Max(0.25f, screenScale);
            return width - Mathf.Min(width * LobbyMaxRailShare, rail);
        }

        // 系统时钟格下沿（src/EtgMultiplayerClock.cs：y 6..26）。
        internal const float SystemClockCellBottom = 26f;

        // 屏幕像素 / 设计单位：PanelLayoutScale 给的是虚拟单位里的缩放，再乘「屏幕像素 / 虚拟单位」。
        internal static float LobbyScreenScale(float layoutScale, float virtualHeight, float screenHeight)
        {
            return virtualHeight > 0f ? layoutScale * screenHeight / virtualHeight : 0f;
        }

        // 位图字绝不缩小：屏幕上的字形倍率 = TextScale × 屏幕像素每虚拟单位。540p 时一个虚拟单位只有 2/3 像素，
        // 14/16 号字只剩原生字形的 0.78/0.89 倍，最近邻采样直接丢笔画（实机：「没有」缺横、「人数」缺撇）。
        // 字号只抬到屏幕 1:1 为止；倍率本来就 ≥ 1 的画面（1080p 起）逐字不变。
        internal static float LobbyTextScale(float pixels, int fontSize, float screenPixelsPerUnit)
        {
            float scale = pixels / Mathf.Max(1, fontSize);
            return screenPixelsPerUnit > 0f ? Mathf.Max(scale, 1f / screenPixelsPerUnit) : scale;
        }

        // 顶栏右侧按钮（创建房间 / 离开房间 / 返回）的设计 y。原值 22；屏幕缩放 < 30/22 时这一行伸进时钟格
        // （屏幕 y ≤ 26），整行下移到时钟格下沿 + 4 像素；顶栏 90 高、按钮 44 高，最多下移到 44（仍在栏内）。
        internal static float LobbyTopActionY(float screenScale)
        {
            if (screenScale <= 0f) return 22f;
            return Mathf.Min(44f, Mathf.Max(22f, (SystemClockCellBottom + 4f) / screenScale));
        }

        // 原生货币栏占用右上角或版本串过宽时，底栏保留的备用区。
        internal static Rect LobbyBadgeSlot(float designWidth, float designHeight, float screenScale)
        {
            float left = Mathf.Max(LobbyMargin + LobbySecondaryWidth, LobbyLanCopyX + LobbyLanCopyWidth) + 12f;
            float right = designWidth - (LobbyPrimaryInset + LobbyGap);
            return new Rect(left * screenScale, (designHeight - LobbyFooter) * screenScale,
                Mathf.Max(0f, right - left) * screenScale, LobbyFooter * screenScale);
        }
    }

    // 共用 2:1 双栏和底栏，宽屏把多余空间按比例分给两张卡片。
    internal struct LobbyLayout
    {
        public readonly float Width, Height, LeftWidth, RightX, RightWidth, Bottom, FooterY;
        public LobbyLayout(float width, float height)
        {
            Width = width;
            Height = height;
            RightWidth = (width - 2 * LobbyMetrics.LobbyMargin - LobbyMetrics.LobbyGap) / 3f;
            LeftWidth = RightWidth * 2;
            RightX = LobbyMetrics.LobbyMargin + LeftWidth + LobbyMetrics.LobbyGap;
            Bottom = height - LobbyMetrics.LobbyFooter - LobbyMetrics.LobbyGap;
            FooterY = height - (LobbyMetrics.LobbyFooter + LobbyMetrics.LobbyAction) / 2;
        }
    }
}
