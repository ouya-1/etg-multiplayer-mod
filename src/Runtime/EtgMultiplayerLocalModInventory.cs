using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Bootstrap;

namespace EtgMultiplayer
{
    internal static class LocalModInventory
    {
        private static List<ModEntry> cachedMods;
        private static string[] cachedChunks;
        private static bool modeCached;
        private static ModInstallMode cachedMode;

        internal static ModInstallMode GetInstallMode()
        {
            if (!modeCached)
            {
                string bepRoot = Paths.BepInExRootPath ?? "";
                string gameRoot = Paths.GameRootPath ?? "";
                bool hasMarker = false;
                if (!string.IsNullOrEmpty(bepRoot))
                {
                    hasMarker = File.Exists(Path.Combine(bepRoot, SteamModManifest.TempSyncMarkerFile));
                    if (!hasMarker)
                    {
                        string parent = Path.GetDirectoryName(bepRoot);
                        if (!string.IsNullOrEmpty(parent))
                            hasMarker = File.Exists(Path.Combine(parent, SteamModManifest.TempSyncMarkerFile));
                    }
                }
                cachedMode = SteamModManifest.DetectInstallMode(bepRoot, gameRoot, Environment.GetCommandLineArgs(), hasMarker);
                modeCached = true;
            }
            return cachedMode;
        }

        internal static List<ModEntry> GetLocalMods()
        {
            if (cachedMods == null)
                cachedMods = CollectLocalMods();
            return cachedMods;
        }

        internal static string[] GetHostModChunks()
        {
            if (cachedChunks == null)
                cachedChunks = SteamModManifest.SerializeChunks(GetLocalMods());
            return cachedChunks;
        }

        private static List<ModEntry> CollectLocalMods()
        {
            List<ModEntry> result = new List<ModEntry>();
            Dictionary<string, PluginInfo> plugins = Chainloader.PluginInfos;
            if (plugins == null) return result;

            string pluginRoot = NormalizePath(Paths.PluginPath);
            foreach (KeyValuePair<string, PluginInfo> kv in plugins)
            {
                PluginInfo info = kv.Value;
                if (info == null || info.Metadata == null) continue;
                string guid = info.Metadata.GUID ?? "";
                if (string.Equals(guid, SteamModManifest.SelfPluginGuid, StringComparison.OrdinalIgnoreCase)) continue;

                string author, pkg, manifestVer;
                TryReadThunderstoreMetadata(info.Location, pluginRoot, out author, out pkg, out manifestVer);

                string version = info.Metadata.Version != null ? info.Metadata.Version.ToString() : "";
                if (!string.IsNullOrEmpty(manifestVer)) version = manifestVer;

                ModEntry entry = SteamModManifest.SanitizeEntry(new ModEntry
                {
                    Guid = guid,
                    Name = info.Metadata.Name ?? "",
                    Version = version,
                    Author = author,
                    PackageName = pkg,
                });
                if (entry != null) result.Add(entry);
            }
            return result;
        }

        private static void TryReadThunderstoreMetadata(string pluginLocation, string pluginRoot,
            out string author, out string packageName, out string manifestVersion)
        {
            author = "";
            packageName = "";
            manifestVersion = "";
            if (string.IsNullOrEmpty(pluginLocation)) return;
            string dir = Path.GetDirectoryName(pluginLocation);
            for (int depth = 0; depth < 3 && !string.IsNullOrEmpty(dir); depth++)
            {
                if (!string.IsNullOrEmpty(pluginRoot)
                    && string.Equals(NormalizePath(dir), pluginRoot, StringComparison.OrdinalIgnoreCase))
                    break;
                string manifestPath = Path.Combine(dir, "manifest.json");
                if (File.Exists(manifestPath))
                {
                    string json = File.ReadAllText(manifestPath);
                    string parsedPkg, parsedVer;
                    if (SteamModManifest.TryParseManifestJson(json, out parsedPkg, out parsedVer))
                    {
                        string folderName = Path.GetFileName(dir);
                        string parsedAuthor;
                        if (SteamModManifest.TryExtractAuthorFromFolderName(folderName, parsedPkg, out parsedAuthor))
                        {
                            author = parsedAuthor;
                            packageName = parsedPkg;
                            manifestVersion = parsedVer;
                            return;
                        }
                    }
                }
                dir = Path.GetDirectoryName(dir);
            }
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            return path.TrimEnd('\\', '/').Replace('/', '\\');
        }
    }
}
