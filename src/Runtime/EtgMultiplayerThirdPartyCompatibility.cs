using System;
using System.Collections;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;

namespace EtgMultiplayer
{
    internal static class GungeonGoVroomCompatibility
    {
        internal const string PluginGuid = "pretzel.etg.ggv";
        internal const string ConfigTypeName = "GGV.GGVConfig";
        internal const string GoopFieldName = "OPT_GOOP";

        internal static bool? ReadOptimizeGoopUpdates(Assembly assembly)
        {
            if (assembly == null) return null;
            Type configType = assembly.GetType(ConfigTypeName, false, false);
            if (configType == null) return null;
            FieldInfo field = configType.GetField(GoopFieldName,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null || field.FieldType != typeof(bool)) return null;
            return (bool)field.GetValue(null);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private void StartThirdPartyCompatibilityDiagnostics()
        {
            BepInEx.PluginInfo info;
            if (!Chainloader.PluginInfos.TryGetValue(GungeonGoVroomCompatibility.PluginGuid, out info)
                || info == null || info.Instance == null) return;
            StartCoroutine(ReportGungeonGoVroomConfiguration(info.Instance.GetType().Assembly));
        }

        private IEnumerator ReportGungeonGoVroomConfiguration(Assembly assembly)
        {
            yield return null;
            bool? optimizeGoop = GungeonGoVroomCompatibility.ReadOptimizeGoopUpdates(assembly);
            if (optimizeGoop == true)
                Log.LogWarning("GGV Optimize Goop Updates is enabled; disable it on the host and every client for multiplayer. EtG Multiplayer does not change GGV configuration.");
        }
    }
}
