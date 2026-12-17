using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // 背景运行（Awake 里 Application.runInBackground = true）是联机必需的：切出去的窗口也要
    // 继续跑网络与模拟。但 ETG 把鼠标当输入源，未聚焦的窗口同样会跟着鼠标转准星、滚轮切枪
    // （2026-10-19 用户实测；滚轮绑定见 decompiled/GungeonActions.cs:519-520，瞄准见
    // decompiled/PlayerController.cs:6697 的 Input.mousePosition）。
    //
    // 这里在**未聚焦**时只做两件事，聚焦时完全走原逻辑：
    //   * BraveInput.IsKeyboardAndMouse() 返回 false：瞄准回退到手柄零向量，滚轮切枪被忽略；
    //   * CameraController.GetCoreOffset 的 allowAimOffset 强制 false：镜头不再朝鼠标偏。
    // 只影响输入表现，不影响后台模拟、网络和伤害判定。
    // 默认开启；ETGM_BACKGROUND_INPUT_GUARD=0 可关。
    public partial class EtgMultiplayerPlugin
    {
        internal static readonly bool backgroundInputGuard =
            Environment.GetEnvironmentVariable("ETGM_BACKGROUND_INPUT_GUARD") != "0";

        private static bool BackgroundInputGuardActive()
        {
            return backgroundInputGuard && !Application.isFocused;
        }

        // 焦点状态变化只记一行：用户复现时能直接在日志里看到守卫有没有真正生效。
        private static bool backgroundGuardActive, backgroundGuardLogged;
        private static void BackgroundNote()
        {
            bool active = BackgroundInputGuardActive();
            if (backgroundGuardLogged && active == backgroundGuardActive) return;
            backgroundGuardActive = active; backgroundGuardLogged = true;
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin != null)
                plugin.LogBoth("BACKGROUND-INPUT-GUARD " + (active ? "active" : "inactive")
                    + " focused=" + (Application.isFocused ? 1 : 0));
        }

        private void InstallBackgroundInputGuard(Harmony harmony)
        {
            if (!backgroundInputGuard) return;
            int installed = 0;
            try
            {
                MethodInfo device = AccessTools.Method(typeof(BraveInput), "IsKeyboardAndMouse",
                    new Type[] { typeof(bool) });
                if (device != null)
                {
                    harmony.Patch(device, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("BackgroundDevicePrefix",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                    installed++;
                }
            }
            catch (Exception e) { LogBoth("Background device patch failed: " + e.Message); }
            try
            {
                MethodInfo camera = AccessTools.Method(typeof(CameraController), "GetCoreOffset",
                    new Type[] { typeof(Vector2), typeof(bool), typeof(bool) });
                if (camera != null)
                {
                    harmony.Patch(camera, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("BackgroundCameraPrefix",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                    installed++;
                }
            }
            catch (Exception e) { LogBoth("Background camera patch failed: " + e.Message); }
            try
            {
                MethodInfo aim = AccessTools.Method(typeof(PlayerController), "DetermineAimPointInWorld",
                    Type.EmptyTypes);
                if (aim != null)
                {
                    harmony.Patch(aim, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("BackgroundAimPrefix",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                    installed++;
                }
            }
            catch (Exception e) { LogBoth("Background aim patch failed: " + e.Message); }
            LogBoth("BACKGROUND-INPUT-GUARD installed=" + installed + "/3 enabled=" + backgroundInputGuard);
        }

        private static bool BackgroundDevicePrefix(ref bool __result)
        {
            BackgroundNote();
            if (!BackgroundInputGuardActive()) return true;
            __result = false;
            return false;
        }

        // 瞄准单独兜一层：即使有别的路径不经过 IsKeyboardAndMouse，未聚焦时也不再按
        // Input.mousePosition 重算准星，直接沿用上一次的 unadjustedAimPoint（不写坐标）。
        private static FieldInfo backgroundAimField;
        private static bool BackgroundAimPrefix(PlayerController __instance, ref Vector3 __result)
        {
            BackgroundNote();
            if (!BackgroundInputGuardActive()) return true;
            if (backgroundAimField == null)
                backgroundAimField = AccessTools.Field(typeof(PlayerController), "unadjustedAimPoint");
            __result = backgroundAimField != null
                ? (Vector3)backgroundAimField.GetValue(__instance)
                : new Vector3(__instance.CenterPosition.x, __instance.CenterPosition.y, 0f);
            return false;
        }

        private static void BackgroundCameraPrefix(ref bool allowAimOffset)
        {
            BackgroundNote();
            if (BackgroundInputGuardActive()) allowAimOffset = false;
        }
    }
}
