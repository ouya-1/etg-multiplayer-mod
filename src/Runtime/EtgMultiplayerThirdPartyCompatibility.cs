using System;
using System.Collections;
using System.Reflection;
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
            StartCoroutine(ReportThirdPartyCompatibility());
        }

        private IEnumerator ReportThirdPartyCompatibility()
        {
            yield return null;
            var plugins = Chainloader.PluginInfos;
            BepInEx.PluginInfo info;
            foreach (string engineId in new[] {
                "gungeononline.multiplayer", "gungeononline", "com.llamerrr.gungeontogether",
                "etgcoop", "heartpulse.entertherounds" })
                if (plugins.TryGetValue(engineId, out info) && info != null && info.Instance != null)
                    Log.LogWarning(info.Metadata.Name + " (" + engineId + ") is also loaded. To avoid conflicting multiplayer hooks, use only one multiplayer mod at a time.");
            if (plugins.TryGetValue(GungeonGoVroomCompatibility.PluginGuid, out info) && info != null && info.Instance != null
                && GungeonGoVroomCompatibility.ReadOptimizeGoopUpdates(info.Instance.GetType().Assembly) == true)
                Log.LogWarning("GGV Optimize Goop Updates is enabled; disable it on the host and every client for multiplayer. EtG Multiplayer does not change GGV configuration.");
        }
    }
}
