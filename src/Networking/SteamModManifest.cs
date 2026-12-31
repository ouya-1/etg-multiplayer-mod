using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace EtgMultiplayer
{
    public enum ModInstallMode
    {
        Direct = 0,
        Thunderstore = 1,
        TempSync = 2,
    }

    public enum ModDiffStatus
    {
        Missing = 0,
        VersionMismatch = 1,
        ExtraLocal = 2,
        Matched = 3,
    }

    public sealed class ModEntry
    {
        public string Guid = "";
        public string Name = "";
        public string Version = "";
        public string Author = "";
        public string PackageName = "";

        public bool HasThunderstorePackage
        {
            get { return SteamModManifest.IsSafeSlug(Author) && SteamModManifest.IsSafeSlug(PackageName); }
        }

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(Name)) return Name;
                if (!string.IsNullOrEmpty(PackageName)) return PackageName;
                return Guid ?? "";
            }
        }

        public string CopyText
        {
            get
            {
                if (HasThunderstorePackage) return Author + "-" + PackageName;
                return DisplayName;
            }
        }

        public string SafeWebUrl(out bool isDirectPackage)
        {
            if (HasThunderstorePackage)
            {
                isDirectPackage = true;
                return "https://thunderstore.io/c/enter-the-gungeon/p/" + Author + "/" + PackageName + "/";
            }
            isDirectPackage = false;
            string query = DisplayName;
            return "https://thunderstore.io/c/enter-the-gungeon/?q=" + Uri.EscapeDataString(query ?? "");
        }
    }

    public sealed class ModDiffItem
    {
        public ModEntry Entry;
        public ModDiffStatus Status;
        public string LocalVersion = "";
    }

    public sealed class ModDiffSummary
    {
        public readonly List<ModDiffItem> Items = new List<ModDiffItem>();
        public int HostCount;
        public int MatchedCount;
        public int MissingCount;
        public int VersionMismatchCount;
        public int ExtraLocalCount;
    }

    public static class SteamModManifest
    {
        public const string LobbyKeyCount = "etgm_mods_n";
        public const string LobbyKeyPrefix = "etgm_mods_";
        public const string SelfPluginGuid = "com.local.etg.multiplayer";
        public const string TempSyncMarkerFile = ".etgm_sync_profile";
        public const int MaxChunks = 4;
        public const int ChunkByteLimit = 6000;

        public static string ChunkKey(int index)
        {
            return LobbyKeyPrefix + index.ToString(CultureInfo.InvariantCulture);
        }

        public static bool IsSafeSlug(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64) return false;
            if (value == "." || value == ".." || value.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool ok = (c >= 'a' && c <= 'z')
                    || (c >= 'A' && c <= 'Z')
                    || (c >= '0' && c <= '9')
                    || c == '_' || c == '-' || c == '.';
                if (!ok) return false;
            }
            return true;
        }

        public static string CleanField(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return "";
            StringBuilder sb = new StringBuilder(Math.Min(value.Length, maxLength));
            for (int i = 0; i < value.Length && sb.Length < maxLength; i++)
            {
                char c = value[i];
                if (c < 32 || c == '\t' || c == '\r' || c == '\n' || c == '<' || c == '>' || c == '[' || c == ']') continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        public static ModEntry SanitizeEntry(ModEntry raw)
        {
            if (raw == null) return null;
            string guid = CleanField(raw.Guid, 80);
            string name = CleanField(raw.Name, 80);
            string version = CleanField(raw.Version, 32);
            string author = CleanField(raw.Author, 64);
            string pkg = CleanField(raw.PackageName, 64);
            if (!IsSafeSlug(author) || !IsSafeSlug(pkg))
            {
                author = "";
                pkg = "";
            }
            if (string.IsNullOrEmpty(guid) && string.IsNullOrEmpty(name) && string.IsNullOrEmpty(pkg)) return null;
            return new ModEntry
            {
                Guid = guid,
                Name = name,
                Version = version,
                Author = author,
                PackageName = pkg,
            };
        }

        public static string[] SerializeChunks(IList<ModEntry> mods)
        {
            if (mods == null || mods.Count == 0) return new string[0];
            List<string> chunks = new List<string>();
            StringBuilder current = new StringBuilder();
            int currentBytes = 0;

            for (int i = 0; i < mods.Count; i++)
            {
                ModEntry entry = SanitizeEntry(mods[i]);
                if (entry == null) continue;
                if (string.Equals(entry.Guid, SelfPluginGuid, StringComparison.OrdinalIgnoreCase)) continue;

                string line = entry.Guid + "\t" + entry.Name + "\t" + entry.Version
                    + "\t" + entry.Author + "\t" + entry.PackageName;
                int lineBytes = Encoding.UTF8.GetByteCount(line);
                if (lineBytes > ChunkByteLimit) continue;

                int sepBytes = current.Length > 0 ? 1 : 0;
                if (currentBytes + sepBytes + lineBytes > ChunkByteLimit)
                {
                    if (current.Length > 0)
                    {
                        chunks.Add(current.ToString());
                        if (chunks.Count >= MaxChunks) break;
                        current.Length = 0;
                        currentBytes = 0;
                    }
                    sepBytes = 0;
                }
                if (sepBytes > 0)
                {
                    current.Append('\n');
                    currentBytes += 1;
                }
                current.Append(line);
                currentBytes += lineBytes;
            }

            if (current.Length > 0 && chunks.Count < MaxChunks)
                chunks.Add(current.ToString());

            return chunks.ToArray();
        }

        public static List<ModEntry> ParseChunks(IList<string> chunks)
        {
            List<ModEntry> result = new List<ModEntry>();
            if (chunks == null || chunks.Count == 0) return result;
            int limit = Math.Min(chunks.Count, MaxChunks);
            for (int c = 0; c < limit; c++)
            {
                string chunk = chunks[c];
                if (string.IsNullOrEmpty(chunk)) continue;
                string[] lines = chunk.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line)) continue;
                    string[] parts = line.Split('\t');
                    if (parts.Length < 2) continue;
                    ModEntry parsed = SanitizeEntry(new ModEntry
                    {
                        Guid = parts[0],
                        Name = parts.Length > 1 ? parts[1] : "",
                        Version = parts.Length > 2 ? parts[2] : "",
                        Author = parts.Length > 3 ? parts[3] : "",
                        PackageName = parts.Length > 4 ? parts[4] : "",
                    });
                    if (parsed != null && !string.Equals(parsed.Guid, SelfPluginGuid, StringComparison.OrdinalIgnoreCase))
                        result.Add(parsed);
                }
            }
            return result;
        }

        public static ModDiffSummary Compare(IList<ModEntry> hostMods, IList<ModEntry> localMods)
        {
            ModDiffSummary summary = new ModDiffSummary();
            List<ModEntry> hostList = FilterExternal(hostMods);
            List<ModEntry> localList = FilterExternal(localMods);
            summary.HostCount = hostList.Count;

            bool[] localMatched = new bool[localList.Count];
            for (int i = 0; i < hostList.Count; i++)
            {
                ModEntry host = hostList[i];
                int matchIndex = FindLocalMatch(host, localList, localMatched);
                if (matchIndex < 0)
                {
                    summary.MissingCount++;
                    summary.Items.Add(new ModDiffItem { Entry = host, Status = ModDiffStatus.Missing, LocalVersion = "" });
                }
                else
                {
                    localMatched[matchIndex] = true;
                    ModEntry local = localList[matchIndex];
                    if (VersionsEqual(host.Version, local.Version))
                    {
                        summary.MatchedCount++;
                        summary.Items.Add(new ModDiffItem { Entry = host, Status = ModDiffStatus.Matched, LocalVersion = local.Version });
                    }
                    else
                    {
                        summary.VersionMismatchCount++;
                        summary.Items.Add(new ModDiffItem { Entry = host, Status = ModDiffStatus.VersionMismatch, LocalVersion = local.Version });
                    }
                }
            }

            for (int i = 0; i < localList.Count; i++)
            {
                if (localMatched[i]) continue;
                summary.ExtraLocalCount++;
                summary.Items.Add(new ModDiffItem
                {
                    Entry = localList[i],
                    Status = ModDiffStatus.ExtraLocal,
                    LocalVersion = localList[i].Version,
                });
            }

            summary.Items.Sort(CompareDiffItems);
            return summary;
        }

        private static List<ModEntry> FilterExternal(IList<ModEntry> source)
        {
            List<ModEntry> list = new List<ModEntry>();
            if (source == null) return list;
            for (int i = 0; i < source.Count; i++)
            {
                ModEntry entry = SanitizeEntry(source[i]);
                if (entry == null) continue;
                if (string.Equals(entry.Guid, SelfPluginGuid, StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(entry);
            }
            return list;
        }

        private static int FindLocalMatch(ModEntry host, List<ModEntry> locals, bool[] used)
        {
            if (!string.IsNullOrEmpty(host.Guid))
            {
                for (int i = 0; i < locals.Count; i++)
                    if (!used[i] && string.Equals(locals[i].Guid, host.Guid, StringComparison.OrdinalIgnoreCase))
                        return i;
            }
            if (host.HasThunderstorePackage)
            {
                for (int i = 0; i < locals.Count; i++)
                    if (!used[i] && locals[i].HasThunderstorePackage
                        && string.Equals(locals[i].Author, host.Author, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(locals[i].PackageName, host.PackageName, StringComparison.OrdinalIgnoreCase))
                        return i;
            }
            if (!string.IsNullOrEmpty(host.Name))
            {
                for (int i = 0; i < locals.Count; i++)
                    if (!used[i] && string.Equals(locals[i].Name, host.Name, StringComparison.OrdinalIgnoreCase))
                        return i;
            }
            return -1;
        }

        private static bool VersionsEqual(string a, string b)
        {
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static int CompareDiffItems(ModDiffItem a, ModDiffItem b)
        {
            int statusDiff = ((int)a.Status).CompareTo((int)b.Status);
            if (statusDiff != 0) return statusDiff;
            return string.Compare(a.Entry.DisplayName, b.Entry.DisplayName, StringComparison.OrdinalIgnoreCase);
        }

        public static string FormatMissingCopyText(ModDiffSummary summary)
        {
            if (summary == null || summary.Items.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < summary.Items.Count; i++)
            {
                ModDiffItem item = summary.Items[i];
                if (item.Status != ModDiffStatus.Missing && item.Status != ModDiffStatus.VersionMismatch) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(item.Entry.CopyText);
                if (!string.IsNullOrEmpty(item.Entry.Version))
                    sb.Append(" (").Append(item.Entry.Version).Append(')');
            }
            return sb.ToString();
        }

        public static string FormatSummaryLine(ModDiffSummary summary, bool hasHostModData, bool english)
        {
            if (!hasHostModData)
                return english ? "Not reported (older host)" : "未上报（旧版房主）";
            if (summary == null || summary.HostCount == 0)
            {
                int extra = summary != null ? summary.ExtraLocalCount : 0;
                if (extra > 0)
                    return english
                        ? "Vanilla (0 mods; you have " + extra + " extra)"
                        : "原版（0 个，本机多 " + extra + " 个）";
                return english ? "Vanilla (0 mods)" : "原版（0 个）";
            }
            List<string> issues = new List<string>();
            if (summary.MissingCount > 0)
                issues.Add(english ? summary.MissingCount + " missing" : "缺 " + summary.MissingCount);
            if (summary.VersionMismatchCount > 0)
                issues.Add(english ? summary.VersionMismatchCount + " version" : "版本不符 " + summary.VersionMismatchCount);
            if (summary.ExtraLocalCount > 0)
                issues.Add(english ? summary.ExtraLocalCount + " extra" : "本机多 " + summary.ExtraLocalCount);
            if (issues.Count == 0)
                return english
                    ? summary.HostCount + " (all matched)"
                    : "共 " + summary.HostCount + " 个（全部匹配）";
            return english
                ? summary.HostCount + " (" + string.Join(", ", issues.ToArray()) + ")"
                : "共 " + summary.HostCount + " 个（" + string.Join(" / ", issues.ToArray()) + "）";
        }

        public static ModInstallMode DetectInstallMode(string bepInExRootPath, string gameRootPath, string[] commandLineArgs, bool hasTempSyncMarker)
        {
            string normBep = NormalizeDir(bepInExRootPath);
            string normGame = NormalizeDir(gameRootPath);
            if (hasTempSyncMarker || normBep.IndexOf("etgmultiplayermod\\sync\\", StringComparison.OrdinalIgnoreCase) >= 0)
                return ModInstallMode.TempSync;

            string doorstopTarget = FindDoorstopTargetArg(commandLineArgs);
            if (!string.IsNullOrEmpty(doorstopTarget))
            {
                string normTarget = NormalizeDir(doorstopTarget);
                if (!string.IsNullOrEmpty(normGame) && !IsSubPath(normTarget, normGame))
                    return ModInstallMode.Thunderstore;
            }

            if (!string.IsNullOrEmpty(normBep) && !string.IsNullOrEmpty(normGame) && IsSubPath(normBep, normGame))
                return ModInstallMode.Direct;

            return ModInstallMode.Thunderstore;
        }

        public static string FormatInstallMode(ModInstallMode mode, bool english)
        {
            if (mode == ModInstallMode.Direct) return english ? "Direct Install" : "直装模式";
            if (mode == ModInstallMode.TempSync) return english ? "Temp Sync Profile" : "临时同步模式";
            return english ? "Thunderstore / Mod Manager" : "Thunderstore 管理器模式";
        }

        private static string FindDoorstopTargetArg(string[] args)
        {
            if (args == null) return "";
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i] ?? "";
                if (string.Equals(arg, "--doorstop-target", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(arg, "--doorstop-target-assembly", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length) return args[i + 1] ?? "";
                }
                else if (arg.StartsWith("--doorstop-target=", StringComparison.OrdinalIgnoreCase))
                {
                    return arg.Substring("--doorstop-target=".Length);
                }
                else if (arg.StartsWith("--doorstop-target-assembly=", StringComparison.OrdinalIgnoreCase))
                {
                    return arg.Substring("--doorstop-target-assembly=".Length);
                }
            }
            return "";
        }

        private static string NormalizeDir(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string trimmed = path.Trim().Trim('"').Replace('/', '\\');
            while (trimmed.EndsWith("\\", StringComparison.Ordinal) && trimmed.Length > 3)
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
            return trimmed + "\\";
        }

        private static bool IsSubPath(string candidate, string parent)
        {
            return candidate.StartsWith(parent, StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryParseManifestJson(string json, out string packageName, out string versionNumber)
        {
            packageName = ExtractJsonStringField(json, "name");
            versionNumber = ExtractJsonStringField(json, "version_number");
            return !string.IsNullOrEmpty(packageName);
        }

        public static bool TryExtractAuthorFromFolderName(string folderName, string packageName, out string author)
        {
            author = "";
            if (string.IsNullOrEmpty(folderName) || string.IsNullOrEmpty(packageName)) return false;
            string suffix = "-" + packageName;
            if (folderName.Length <= suffix.Length
                || !folderName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return false;
            string candidate = folderName.Substring(0, folderName.Length - suffix.Length);
            if (!IsSafeSlug(candidate)) return false;
            author = candidate;
            return true;
        }

        private static string ExtractJsonStringField(string json, string key)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key)) return "";
            string token = "\"" + key + "\"";
            int pos = 0;
            while (pos < json.Length)
            {
                int keyIdx = json.IndexOf(token, pos, StringComparison.Ordinal);
                if (keyIdx < 0) return "";
                int i = keyIdx + token.Length;
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                if (i >= json.Length || json[i] != ':') { pos = keyIdx + token.Length; continue; }
                i++;
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                if (i >= json.Length || json[i] != '"') { pos = i; continue; }
                i++;
                StringBuilder sb = new StringBuilder();
                while (i < json.Length)
                {
                    char c = json[i++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && i < json.Length)
                    {
                        char next = json[i++];
                        if (next == '"' || next == '\\' || next == '/') sb.Append(next);
                        else if (next == 't') sb.Append(' ');
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                return "";
            }
            return "";
        }
    }
}
