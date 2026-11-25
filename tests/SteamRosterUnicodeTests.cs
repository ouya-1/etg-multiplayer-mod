using System;
using System.Text;
using EtgMultiplayer;

internal static class SteamRosterUnicodeTests
{
    private const string Emoji = "\uD83D\uDE00";
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private static int checks;
    private static int failures;

    private static void Check(bool condition, string label)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL " + label);
    }

    private static void Equal(string actual, string expected, string label)
    {
        Check(actual == expected, label);
    }

    private static void ValidUnicode(string value, string label)
    {
        bool valid = true;
        try { StrictUtf8.GetByteCount(value); }
        catch (EncoderFallbackException) { valid = false; }
        Check(valid, label);
    }

    private static void SanitizerBoundary()
    {
        string[] prefixes = {
            new string(' ', 31),
            new string('a', 31),
            new string('中', 31),
            " " + new string('a', 30),
            "\u3000" + new string('中', 30)
        };
        for (int variant = 0; variant < prefixes.Length; variant++)
        {
            string raw = prefixes[variant] + Emoji;
            string sanitized = SteamLobbySession.SanitizeDisplayName(raw);
            Equal(sanitized, prefixes[variant].Trim(), "sanitizer excludes crossing pair variant=" + variant);
            ValidUnicode(sanitized, "direct sanitizer consumer variant=" + variant);
            ValidUnicode(SteamRoster.CleanName(raw), "sanitizer to roster composition variant=" + variant);
        }
        Equal(SteamRoster.CleanName(new string(' ', 31) + Emoji), SteamRoster.UnknownName,
            "trimmed sanitizer boundary uses the empty-name placeholder");
        Equal(SteamLobbySession.SanitizeDisplayName(new string('a', 30) + Emoji), new string('a', 30) + Emoji,
            "sanitizer retains exact ASCII and emoji boundary");
        Equal(SteamLobbySession.SanitizeDisplayName(new string('中', 30) + Emoji), new string('中', 30) + Emoji,
            "sanitizer retains exact CJK and emoji boundary");
        Equal(SteamLobbySession.SanitizeDisplayName(new string(' ', 30) + Emoji), Emoji,
            "sanitizer trims leading spaces around an exact complete pair");
        Equal(SteamLobbySession.SanitizeDisplayName("bad\u0007name\n[cmd]{x}"), "badnamecmdx",
            "sanitizer retains control and markup removal");
        Equal(SteamLobbySession.SanitizeDisplayName("  two   spaces  "), "two spaces",
            "sanitizer retains whitespace folding");
        Equal(SteamLobbySession.SanitizeDisplayName(new string('a', 40)), new string('a', 32),
            "sanitizer retains ASCII limit");
    }

    private static void StorageBoundary()
    {
        string prefix = new string('a', 23);
        string clipped = SteamRoster.CleanName(prefix + Emoji);
        Equal(clipped, prefix, "storage boundary excludes the whole crossing emoji");
        ValidUnicode(clipped, "storage boundary stays encodable without replacement");
        string exact = new string('a', 22) + Emoji;
        Equal(SteamRoster.CleanName(exact), exact, "storage boundary retains an exact complete pair");
        Equal(SteamRoster.CleanName(Emoji), Emoji, "emoji-only display name survives cleaning");
        Equal(SteamRoster.CleanName(null), SteamRoster.UnknownName, "null name placeholder");
        Equal(SteamRoster.CleanName("  \r\n  "), SteamRoster.UnknownName, "blank name placeholder");
        Equal(SteamRoster.CleanName("  bad\u0007name[cmd]{x}  "), "badnamecmdx", "existing name sanitization");
        Equal(SteamRoster.CleanName(new string('a', 40)), new string('a', 24), "ASCII storage limit");
    }

    private static void WidthBoundary()
    {
        string clipped = SteamRoster.FitDisplayWidth(Emoji + Emoji, 5);
        Equal(clipped, Emoji + "…", "width boundary retains the complete emoji that fits");
        ValidUnicode(clipped, "width boundary stays encodable without replacement");
        Equal(SteamRoster.FitDisplayWidth(Emoji + Emoji, 2), "…", "narrow width excludes a crossing pair");
        Equal(SteamRoster.FitDisplayWidth(Emoji + "中中", 7), Emoji + "中…", "mixed wide prefix fits with ellipsis");
        Equal(SteamRoster.FitDisplayWidth("中中", 2), "…", "wide first character leaves room for ellipsis");
        Equal(SteamRoster.FitDisplayWidth("中中中中", 5), "中中…", "odd CJK budget uses the available prefix");
        Equal(SteamRoster.FitDisplayWidth("abcdefghij", 8), "abcdefg…", "ASCII width regression");
        Equal(SteamRoster.FitDisplayWidth("中中中中", 6), "中中…", "CJK width regression");
        Equal(SteamRoster.FitDisplayWidth("abc中defg", 8), "abc中de…", "mixed width regression");
        Equal(SteamRoster.FitDisplayWidth("中中中", 6), "中中中", "exact width stays whole");
        Equal(SteamRoster.FitDisplayWidth(Emoji, 4), Emoji, "exact emoji width stays whole");
        Equal(SteamRoster.FitDisplayWidth("中文", 1), "中文", "existing small-budget contract");
        Equal(SteamRoster.FitDisplayWidth(null, 8), null, "null width input");
        Equal(SteamRoster.FitDisplayWidth("", 8), "", "empty width input");
    }

    private static void RosterComposition()
    {
        for (int prefixLength = 0; prefixLength <= 36; prefixLength++)
        {
            string[] names = {
                new string('a', prefixLength) + Emoji + "tail",
                new string('中', prefixLength) + Emoji + "尾",
                Emoji + new string('a', prefixLength) + Emoji,
                "[" + new string('a', prefixLength) + Emoji + "]"
            };
            for (int variant = 0; variant < names.Length; variant++)
            {
                string label = "prefix=" + prefixLength + " variant=" + variant;
                string cleaned = SteamRoster.CleanName(names[variant]);
                ValidUnicode(cleaned, "cleaned " + label);
                Check(cleaned.Length <= SteamRoster.MaxNameLength, "stored name limit " + label);
                string rosterLine = SteamRoster.FitDisplayWidth(cleaned, 22);
                ValidUnicode(rosterLine, "production roster composition " + label);
                Check(SteamRoster.DisplayWidth(rosterLine) <= 22, "production roster width " + label);
                for (int budget = 2; budget <= 26; budget++)
                {
                    string result = SteamRoster.FitDisplayWidth(names[variant], budget);
                    ValidUnicode(result, "clipped " + label + " budget=" + budget);
                    Check(SteamRoster.DisplayWidth(result) <= budget,
                        "width including ellipsis " + label + " budget=" + budget);
                    if (result != names[variant])
                    {
                        Check(result.EndsWith("…", StringComparison.Ordinal), "truncation is marked " + label);
                        Check(names[variant].StartsWith(result.Substring(0, result.Length - 1),
                            StringComparison.Ordinal), "truncation retains a source prefix " + label);
                    }
                }
            }
        }
    }

    private static int Main()
    {
        int previousFailures = failures;
        SanitizerBoundary();
        Console.WriteLine("CASE sanitizer-32 " + (failures == previousFailures ? "PASS" : "FAIL"));
        previousFailures = failures;
        StorageBoundary();
        Console.WriteLine("CASE storage-24 " + (failures == previousFailures ? "PASS" : "FAIL"));
        previousFailures = failures;
        WidthBoundary();
        Console.WriteLine("CASE display-width " + (failures == previousFailures ? "PASS" : "FAIL"));
        previousFailures = failures;
        RosterComposition();
        Console.WriteLine("CASE roster-composition " + (failures == previousFailures ? "PASS" : "FAIL"));
        Console.WriteLine("STEAM_ROSTER_UNICODE_RESULT checks=" + checks + " fail=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
