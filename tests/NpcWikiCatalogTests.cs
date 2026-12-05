using System;
using System.Collections.Generic;
using EtgMultiplayer;

internal static class NpcWikiCatalogTests
{
    private static int failures;

    private static void Check(bool cond, string msg)
    {
        if (!cond)
        {
            Console.WriteLine("FAIL: " + msg);
            failures++;
        }
    }

    private static void CheckMatch(string rawName, string expectedId)
    {
        NpcWikiEntry entry = NpcWikiCatalog.FindByRawName(rawName);
        string actual = entry != null ? entry.id : "<null>";
        Check(actual == expectedId, "rawName='" + rawName + "' expected=" + expectedId + " actual=" + actual);
    }

    public static int Main()
    {
        Check(NpcWikiCatalog.Entries.Length >= 37, "catalog should cover all 35 wiki NPCs + 2 munchers");
        HashSet<string> ids = new HashSet<string>();
        for (int i = 0; i < NpcWikiCatalog.Entries.Length; i++)
        {
            NpcWikiEntry e = NpcWikiCatalog.Entries[i];
            Check(!string.IsNullOrEmpty(e.id) && ids.Add(e.id), "unique non-empty id: " + e.id);
            Check(!string.IsNullOrEmpty(e.title) && !string.IsNullOrEmpty(e.titleEn), "titles non-empty: " + e.id);
            Check(!string.IsNullOrEmpty(e.category) && !string.IsNullOrEmpty(e.categoryEn), "categories non-empty: " + e.id);
            Check(!string.IsNullOrEmpty(e.summary) && !string.IsNullOrEmpty(e.summaryEn), "summaries non-empty: " + e.id);
            int zhLines = e.summary.Split('\n').Length;
            int enLines = e.summaryEn.Split('\n').Length;
            Check(zhLines >= 2 && zhLines <= 5, "zh summary 2..5 lines for " + e.id + " (got " + zhLines + ")");
            Check(enLines >= 2 && enLines <= 5, "en summary 2..5 lines for " + e.id + " (got " + enLines + ")");
            Check(NpcWikiCatalog.FindById(e.id) == e, "FindById roundtrip: " + e.id);
        }

        // Verify real in-game Prefab / GameObject names match accurately
        CheckMatch("NPC_Truth_Knower(Clone)", "albern");
        CheckMatch("NPC_ArtfulDodger", "winchester");
        CheckMatch("NPC_Artful_Dodger(Clone)", "winchester");
        CheckMatch("NPC_Beetle_Merchant_Foyer", "doug");
        CheckMatch("NPC_ManfredRival_001", "blockner");
        CheckMatch("NPC_Doctor_Greet", "patches");
        CheckMatch("NPC_Blacksmith_Forge", "blacksmith");
        CheckMatch("NPC_Daisuke_Visitor", "daisuke");
        CheckMatch("NPC_Monster_Manuel", "sermanuel");
        CheckMatch("NPC_GunslingKing", "gunslingking");
        CheckMatch("NPC_Manservantes", "gunslingking");
        CheckMatch("NPC_LostAdventurer", "lostadventurer");
        CheckMatch("NPC_Sherpa_Shortcut", "tailor");
        CheckMatch("NPC_EvilMuncher(Clone)", "evilmuncher");
        CheckMatch("NPC_GunMuncher(Clone)", "muncher");
        CheckMatch("NPC_SaveButton", "savebutton");
        CheckMatch("NPC_Bowler_Foyer", "bowler");
        CheckMatch("NPC_Tonic_Foyer", "tonic");
        CheckMatch("NPC_Sorceress_Foyer", "sorceress");
        CheckMatch("NPC_Synergrace", "synergrace");
        CheckMatch("NPC_Cursula", "cursula");
        CheckMatch("NPC_Flynt", "flynt");
        CheckMatch("NPC_Goopton", "goopton");
        CheckMatch("NPC_Trorc", "trorc");
        CheckMatch("NPC_OldRed", "oldred");
        CheckMatch("NPC_Vampire", "vampire");
        CheckMatch("NPC_SellCreep", "sellcreep");
        CheckMatch("NPC_FrifleMauser", "frifle");
        CheckMatch("NPC_LedgeGoblin", "ledgegoblin");
        CheckMatch("NPC_Foyer_Drunkard", "drunkard");
        CheckMatch("NPC_Gunknight_Guard", "gunknights");
        CheckMatch("NPC_EMP_R0R", "empr0r");
        CheckMatch("NPC_UnionMimic", "unionmimic");
        CheckMatch("NPC_HighDragunfire_Cultist", "dragunfirecultists");
        CheckMatch("NPC_ResourcefulRat_Shortcut", "resrat");
        CheckMatch("NPC_Witch_Cauldron", "witches");
        CheckMatch("NPC_Ox_MetaShop", "oxcadence");

        // Negative cases: ensure unrelated names do not false-match short aliases
        Check(NpcWikiCatalog.FindByRawName("RandomBoxObject") == null, "RandomBoxObject should not match oxcadence");
        Check(NpcWikiCatalog.FindByRawName("Unknown_Custom_Mod_NPC") == null, "unknown NPC should return null");

        if (failures > 0)
        {
            Console.WriteLine("TOTAL FAILURES: " + failures);
            return 1;
        }
        Console.WriteLine("PASS: NpcWikiCatalogTests (" + NpcWikiCatalog.Entries.Length + " entries verified)");
        return 0;
    }
}
