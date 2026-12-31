using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    internal static class SteamModManifestTests
    {
        private static int checks, failures;

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        private static void TestInstallModeDetection()
        {
            string gameRoot = @"C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon";
            string directBep = gameRoot + @"\BepInEx";
            string tsBep = @"C:\Users\admin\AppData\Roaming\r2modmanPlus-local\EnterTheGungeon\profiles\Default\BepInEx";
            string syncBep = @"C:\Users\admin\AppData\Local\EtgMultiplayerMod\Sync\Session\BepInEx";

            Check(SteamModManifest.DetectInstallMode(directBep, gameRoot, new string[] { "EtG.exe" }, false)
                == ModInstallMode.Direct, "direct install detected");
            Check(SteamModManifest.DetectInstallMode(tsBep, gameRoot,
                new string[] { "EtG.exe", "--doorstop-enable", "true", "--doorstop-target", tsBep + @"\core\BepInEx.Preloader.dll" }, false)
                == ModInstallMode.Thunderstore, "r2modman doorstop v3 detected");
            Check(SteamModManifest.DetectInstallMode(directBep, gameRoot,
                new string[] { "EtG.exe", "--doorstop-enabled=true", "--doorstop-target-assembly=" + tsBep + @"\core\BepInEx.Preloader.dll" }, false)
                == ModInstallMode.Thunderstore, "doorstop v4 external target detected");
            Check(SteamModManifest.DetectInstallMode(syncBep, gameRoot, new string[] { "EtG.exe" }, false)
                == ModInstallMode.TempSync, "temp sync path detected");
            Check(SteamModManifest.DetectInstallMode(directBep, gameRoot, new string[] { "EtG.exe" }, true)
                == ModInstallMode.TempSync, "temp sync marker detected");
        }

        private static void TestManifestParsing()
        {
            string json = "{\n  \"name\": \"Alexandria\",\n  \"version_number\": \"0.4.12\",\n  \"description\": \"API\"\n}";
            string pkg, ver;
            Check(SteamModManifest.TryParseManifestJson(json, out pkg, out ver)
                && pkg == "Alexandria" && ver == "0.4.12", "manifest json parsed");

            string author;
            Check(SteamModManifest.TryExtractAuthorFromFolderName("TeamAlexandria-Alexandria", "Alexandria", out author)
                && author == "TeamAlexandria", "author extracted from folder name");
            Check(!SteamModManifest.TryExtractAuthorFromFolderName("Alexandria", "Alexandria", out author),
                "folder without author prefix rejected");
        }

        private static void TestSerializeAndSafety()
        {
            List<ModEntry> mods = new List<ModEntry>();
            mods.Add(new ModEntry { Guid = SteamModManifest.SelfPluginGuid, Name = "EtG Multiplayer", Version = "0.421.0" });
            mods.Add(new ModEntry { Guid = "etg.alexandria", Name = "Alexandria", Version = "0.4.12", Author = "TeamAlexandria", PackageName = "Alexandria" });
            mods.Add(new ModEntry { Guid = "evil.mod", Name = "Bad\tName\n<tag>", Version = "1.0", Author = "../evil", PackageName = "pkg/../../x" });

            string[] chunks = SteamModManifest.SerializeChunks(mods);
            Check(chunks.Length == 1, "single chunk for small list");
            List<ModEntry> parsed = SteamModManifest.ParseChunks(chunks);
            Check(parsed.Count == 2, "self plugin filtered out");
            Check(parsed[0].HasThunderstorePackage && parsed[0].CopyText == "TeamAlexandria-Alexandria", "valid TS package preserved");
            bool direct;
            string url0 = parsed[0].SafeWebUrl(out direct);
            Check(direct && url0 == "https://thunderstore.io/c/enter-the-gungeon/p/TeamAlexandria/Alexandria/", "direct TS URL");

            Check(!parsed[1].HasThunderstorePackage && parsed[1].Author == "" && parsed[1].PackageName == "",
                "unsafe author/pkg stripped");
            string url1 = parsed[1].SafeWebUrl(out direct);
            Check(!direct && url1.StartsWith("https://thunderstore.io/c/enter-the-gungeon/?q=", StringComparison.Ordinal),
                "unsafe entry falls back to TS search URL");

            List<ModEntry> many = new List<ModEntry>();
            for (int i = 0; i < 120; i++)
            {
                many.Add(new ModEntry
                {
                    Guid = "com.example.longmodguid." + i,
                    Name = "Example Long Mod Display Name " + i,
                    Version = "1.2." + i,
                    Author = "AuthorName" + i,
                    PackageName = "PackageName" + i,
                });
            }
            string[] manyChunks = SteamModManifest.SerializeChunks(many);
            Check(manyChunks.Length >= 2 && manyChunks.Length <= SteamModManifest.MaxChunks, "chunk splitting active");
            for (int i = 0; i < manyChunks.Length; i++)
                Check(Encoding.UTF8.GetByteCount(manyChunks[i]) <= SteamModManifest.ChunkByteLimit, "chunk under 6000 bytes");
            List<ModEntry> parsedMany = SteamModManifest.ParseChunks(manyChunks);
            Check(parsedMany.Count == 120, "all 120 mods round-tripped");
        }

        private static void TestCompareAndFormatting()
        {
            List<ModEntry> host = new List<ModEntry>
            {
                new ModEntry { Guid = "g.match", Name = "MatchedMod", Version = "1.0.0", Author = "A", PackageName = "MatchedMod" },
                new ModEntry { Guid = "g.miss", Name = "MissingMod", Version = "2.1.0", Author = "B", PackageName = "MissingMod" },
                new ModEntry { Guid = "g.ver", Name = "VersionMod", Version = "3.0.0" },
            };
            List<ModEntry> local = new List<ModEntry>
            {
                new ModEntry { Guid = "g.match", Name = "MatchedMod", Version = "1.0.0", Author = "A", PackageName = "MatchedMod" },
                new ModEntry { Guid = "g.ver", Name = "VersionMod", Version = "2.9.0" },
                new ModEntry { Guid = "g.extra", Name = "LocalHud", Version = "1.4.0" },
            };

            ModDiffSummary diff = SteamModManifest.Compare(host, local);
            Check(diff.HostCount == 3 && diff.MissingCount == 1 && diff.VersionMismatchCount == 1
                && diff.MatchedCount == 1 && diff.ExtraLocalCount == 1, "diff counts accurate");
            Check(diff.Items.Count == 4
                && diff.Items[0].Status == ModDiffStatus.Missing
                && diff.Items[1].Status == ModDiffStatus.VersionMismatch
                && diff.Items[2].Status == ModDiffStatus.ExtraLocal
                && diff.Items[3].Status == ModDiffStatus.Matched, "diff sorted Missing -> Version -> Extra -> Matched");

            string copyMissing = SteamModManifest.FormatMissingCopyText(diff);
            Check(copyMissing.IndexOf("B-MissingMod (2.1.0)", StringComparison.Ordinal) >= 0
                && copyMissing.IndexOf("VersionMod (3.0.0)", StringComparison.Ordinal) >= 0
                && copyMissing.IndexOf("LocalHud", StringComparison.Ordinal) < 0, "copy missing includes only missing & version mismatch");

            string summaryZh = SteamModManifest.FormatSummaryLine(diff, true, false);
            Check(summaryZh.IndexOf("缺 1", StringComparison.Ordinal) >= 0
                && summaryZh.IndexOf("版本不符 1", StringComparison.Ordinal) >= 0, "zh summary line accurate");
            Check(SteamModManifest.FormatSummaryLine(null, false, false).IndexOf("未上报", StringComparison.Ordinal) >= 0,
                "unreported host summary line");
        }

        public static int Main()
        {
            TestInstallModeDetection();
            TestManifestParsing();
            TestSerializeAndSafety();
            TestCompareAndFormatting();
            if (failures > 0)
            {
                Console.Error.WriteLine("FAILED " + failures + " / " + checks);
                return 1;
            }
            Console.WriteLine("PASS " + checks + " checks");
            return 0;
        }
    }
}
