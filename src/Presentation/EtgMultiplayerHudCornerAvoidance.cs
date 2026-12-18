using UnityEngine;

namespace EtgMultiplayer
{
    // #389：右上角避让的**实机部分**。
    //
    // 2026-10-30 控件枚举（`tests/RealPlayUiControlScan.cs`，native-389e）与对照截图定案：
    //
    //   1920x1080 前厅与暂停页，右上角那块白色碎块 = 原生 `MetaCurrencyPanel` 下的
    //   `KeySprite`（dfSprite，sprite=hbux_icon_001，rect 1776,12 56x76）与
    //   `KeyLabel`（dfLabel，text=3，rect 1840,4 74.7x44）；两者父链都是 `MetaCurrencyPanel/UI Root`。
    //   把它们隐藏一帧另拍一张，碎块整体消失（右上区域白色像素 911 → 22，剩下的 22 是时钟数字）。
    //
    // 它不是 Mod 画的：整棵控件都挂在原生的 `UI Root`（GameUIRoot）上，Mod 只在 `EtgMultiplayerHud.cs`
    // 里**读**过它们的矩形来做队伍血条定位，从不写它们的可见性或位置。
    //
    // 于是按票面的第二分支处理（原生元素 → 时钟与角标避让），而不是去改原生面板：
    // 原生面板的进出由它自己的 `PauseMenuController` 与 motion group 协程管，Mod 抢过来改位置会
    // 在暂停页开关、进出前厅时与原生动画互相打架。这里只做一件最小的事——**读**它的屏幕矩形，
    // 决定把时钟与角标整体下移多少；不写原生控件、不动可见性、不改任何联机语义。
    public partial class EtgMultiplayerPlugin
    {
        // 时钟和队伍 HUD 等调用方沿用这些编译期常量，几何值只在 HudCornerGeometry 定义。
        internal const float HudClockLeftInset = HudCornerGeometry.HudClockLeftInset;
        internal const float HudClockWidth = HudCornerGeometry.HudClockWidth;
        internal const float HudClockHeight = HudCornerGeometry.HudClockHeight;
        internal const float HudClockTop = HudCornerGeometry.HudClockTop;
        internal const float HudBadgeGap = HudCornerGeometry.HudBadgeGap;
        internal const float HudBadgeHeight = HudCornerGeometry.HudBadgeHeight;
        internal const float HudCornerGap = HudCornerGeometry.HudCornerGap;

        // 每个插件实例每帧只写一次；0 保持原位，正数为整体下移的屏幕像素数。
        internal float hudCornerShift;

        internal void TickHudCorner()
        {
            float shift = 0f;
            try { shift = MeasureHudCornerShift(); }
            catch (System.Exception) { shift = 0f; }
            hudCornerShift = shift;
        }

        private float MeasureHudCornerShift()
        {
            if (!GameUIRoot.HasInstance) return 0f;
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui == null || ui.Manager == null) return 0f;
            // 主菜单/大厅这类「前厅的菜单态」，原生自己把 UI 相机整个关掉
            // （`decompiled/GameUIRoot.cs:680-684`：`Foyer.DoMainMenu` 时 `Manager.RenderCamera.enabled = false`）。
            // 那时控件的 `GetScreenRect()` 照样算得出来，但**一个像素都不会画**；不排除掉就会在主菜单
            // 和五个大厅页上凭空把时钟推下去（native-389g 实测：这些页面的时钟从 y 12..19 跑到了 100..107，
            // 而票面写得很清楚——「主菜单和大厅各页的同一角落只有时钟文字，没有碎块」）。
            Camera camera = ui.Manager.RenderCamera;
            if (camera == null || !camera.enabled || !camera.gameObject.activeInHierarchy) return 0f;
            // 只看原生「非核心」面板：它才是前厅/暂停页右上角那一组。
            dfPanel panel = PauseMenuMetaPanel(ui);
            if (panel == null || !panel.IsVisible) return 0f;
            float bottom = 0f;
            bool crowded = false;
            CollectHudCornerCrowding(panel, ref crowded, ref bottom);
            return HudCornerGeometry.HudCornerShiftFor(crowded, bottom);
        }

        private static dfPanel PauseMenuMetaPanel(GameUIRoot ui)
        {
            if (ui.PauseMenuPanel == null) return null;
            PauseMenuController controller = ui.PauseMenuPanel.GetComponent<PauseMenuController>();
            return controller == null ? null : controller.metaCurrencyPanel;
        }

        // 递归看这一组里所有**可见叶子**的屏幕矩形；不依赖控件名是否在版本间改过。
        //
        // 只取叶子（没有可见子控件的那些），不取容器自己的矩形：`MetaCurrencyPanel` 这个 dfPanel
        // 自己报 1788,0 128x160，但它**不画任何东西**（实测该矩形下半部就是游戏背景色），真正可见的是
        // 里面的 `KeySprite`/`KeyLabel`，下沿分别到 y=88/48。按容器量会把时钟推下去 160 px、
        // 离图标隔出 78 px 的空档（native-389f 实测），既不是必需也不好看。
        private static void CollectHudCornerCrowding(dfControl control, ref bool crowded, ref float bottom)
        {
            if (control == null || !control.IsVisible) return;
            dfList<dfControl> children = control.Controls;
            bool hasVisibleChild = false;
            if (children != null)
            {
                for (int i = 0; i < children.Count; i++)
                {
                    if (children[i] == null || !children[i].IsVisible) continue;
                    hasVisibleChild = true;
                    CollectHudCornerCrowding(children[i], ref crowded, ref bottom);
                }
            }
            if (hasVisibleChild) return;
            Rect rect = control.GetScreenRect();
            if (rect.width > 1f && rect.height > 1f
                && HudCornerGeometry.HudCornerCrowded(Screen.width, rect.x, rect.y, rect.x + rect.width, rect.y + rect.height))
            {
                crowded = true;
                float lower = rect.y + rect.height;
                if (lower > bottom) bottom = lower;
            }
        }
    }
}
