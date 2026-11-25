using System;
using System.Text;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class SettlementViewRow { public string tooltip, label; }
        private static int checks, failures;

        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }

        private static void CheckDisplay(string actual, string expected, int limit, string label)
        {
            Check(actual == expected, label + " preserves complete prefix and existing ellipsis");
            Check(actual == null || actual.Length <= limit + 1, label + " keeps UTF16 display budget");
            bool valid = true;
            try { new UTF8Encoding(false, true).GetBytes(actual ?? ""); }
            catch (EncoderFallbackException) { valid = false; }
            Check(valid, label + " has no split surrogate pair");
        }

        public static int Main()
        {
            var plugin = new EtgMultiplayerPlugin();
            string[][] settlementCases = {
                new[] { null, "", "null settlement" },
                new[] { "", "", "empty settlement" },
                new[] { "Alice", "Alice", "short ASCII settlement" },
                new[] { "abcdef", "abcdef", "exact ASCII settlement" },
                new[] { "abcdefg", "abcdef…", "long ASCII settlement" },
                new[] { "甲乙丙丁戊己", "甲乙丙丁戊己", "exact Chinese settlement" },
                new[] { "甲乙丙丁戊己庚", "甲乙丙丁戊己…", "long Chinese settlement" },
                new[] { "abcde😀tail", "abcde…", "split emoji settlement" },
                new[] { "abcd😀", "abcd😀", "exact emoji settlement" },
                new[] { "abcd😀z", "abcd😀…", "whole emoji before settlement cut" },
                new[] { "😀😀😀😀", "😀😀😀…", "repeated emoji settlement" },
                new[] { "甲乙abc😀尾", "甲乙abc…", "mixed Chinese emoji settlement" },
                new[] { "abcde\u0301z", "abcde\u0301…", "existing combining mark settlement" }
            };
            foreach (string[] item in settlementCases)
                CheckDisplay(plugin.SettlementShortName(item[0]), item[1], 6, item[2]);

            string[][] defaultHudCases = {
                new[] { null, null, "null default HUD" },
                new[] { "", "", "empty default HUD" },
                new[] { "Alice", "Alice", "short default HUD" },
                new[] { "abcdefghijk", "abcdefghijk", "exact default HUD" },
                new[] { "abcdefghijkl", "abcdefghijk…", "long default HUD" },
                new[] { "abcdefghij😀z", "abcdefghij…", "split emoji default HUD" },
                new[] { "abcdefghi😀z", "abcdefghi😀…", "whole emoji before default HUD cut" },
                new[] { "甲乙丙丁戊己庚辛壬癸😀尾", "甲乙丙丁戊己庚辛壬癸…", "Chinese emoji default HUD" }
            };
            foreach (string[] item in defaultHudCases)
                CheckDisplay(FitHudLabel(item[0]), item[1], 11, item[2]);

            string[][] compactHudCases = {
                new[] { "abcdefghi", "abcdefghi", "exact compact HUD" },
                new[] { "abcdefghij", "abcdefghi…", "long compact HUD" },
                new[] { "abcdefgh😀z", "abcdefgh…", "split emoji compact HUD" },
                new[] { "abcdefg😀z", "abcdefg😀…", "whole emoji before compact HUD cut" },
                new[] { "😀😀😀😀😀", "😀😀😀😀…", "repeated emoji compact HUD" }
            };
            foreach (string[] item in compactHudCases)
                CheckDisplay(FitHudLabel(item[0], 9), item[1], 9, item[2]);
            CheckDisplay(FitHudLabel("😀tail", 1), "…", 1, "emoji is first HUD character");
            CheckDisplay(FitHudLabel("Alice", 0), "…", 0, "zero HUD budget keeps existing ellipsis");
            CheckDisplay(FitHudLabel(FitHudLabel("abcdefgh😀zmore"), 9), "abcdefgh…", 9,
                "team HUD eleven then nine path");

            string fullName = "abcde😀tail";
            SettlementViewRow row = plugin.ProjectSettlementName(fullName);
            Check(row.label == "abcde…", "actual settlement row assignment uses safe short name");
            Check(row.tooltip == fullName && object.ReferenceEquals(row.tooltip, fullName),
                "actual settlement tooltip assignment keeps the original full name");
            Console.WriteLine("UI_NICKNAME_CLIP checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
