using System;
using System.Globalization;
using System.Text;
using EtgMultiplayer;

internal static class SteamRoomTextTests
{
    private const int ChecksPerComparison = 5;
    private static int namedCases, namedChecks, namedFailures;

    private static int CountFailures(string candidate, string baseline, string expected, int budget)
    {
        int failures = 0;
        if (candidate != expected) failures++;
        if (baseline != expected) failures++;
        if (candidate != baseline) failures++;
        if (budget < 0 ? candidate.Length != 0 : Encoding.UTF8.GetByteCount(candidate) > budget) failures++;
        if (budget < 0 ? baseline.Length != 0 : Encoding.UTF8.GetByteCount(baseline) > budget) failures++;
        return failures;
    }

    private static string Hex(string text)
    {
        StringBuilder result = new StringBuilder();
        foreach (char c in text)
        {
            if (result.Length != 0) result.Append(',');
            result.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
        }
        return result.Length == 0 ? "empty" : result.ToString();
    }

    private static void RunCase(string name, string input, int budget, string expected)
    {
        string candidate = SteamRoomText.Clean(input, budget);
        string baseline = SteamRoomTextBaseline.Clean(input, budget);
        int failures = CountFailures(candidate, baseline, expected, budget);
        namedCases++;
        namedChecks += ChecksPerComparison;
        namedFailures += failures;
        Console.WriteLine("CASE|{0}|{1}|{2}|{3}", name, failures == 0 ? "PASS" : "FAIL", ChecksPerComparison, failures);
        if (failures != 0)
            Console.WriteLine("DETAIL|{0}|budget={1}|expected={2}|candidate={3}|baseline={4}",
                name, budget, Hex(expected), Hex(candidate), Hex(baseline));
    }

    public static int Main()
    {
        RunCase("ascii.unchanged", "Room 42", 24, "Room 42");
        RunCase("ascii.exact-boundary", "abcd", 4, "abcd");
        RunCase("ascii.truncated", "abcd", 3, "abc");
        RunCase("two-byte.u07ff.exact", "߿", 2, "߿");
        RunCase("two-byte.u07ff.insufficient", "߿", 1, "");
        RunCase("three-byte.u0800.exact", "ࠀ", 3, "ࠀ");
        RunCase("three-byte.u0800.insufficient", "ࠀ", 2, "");
        RunCase("cjk.unchanged", "中文房", 9, "中文房");
        RunCase("cjk.boundary", "中文房", 6, "中文");
        RunCase("cjk.stop-before-ascii", "中A", 2, "");
        RunCase("three-byte.uffff.exact", "￿", 3, "￿");
        RunCase("three-byte.uffff.insufficient", "￿", 2, "");
        RunCase("ascii.u007e", "A~", 2, "A~");
        RunCase("filter.u0080-control", "\u0080", 2, "");
        RunCase("mixed.all-widths", "A߿ࠀ中￿Z", 13, "A߿ࠀ中￿Z");
        RunCase("mixed.budget12", "A߿ࠀ中￿Z", 12, "A߿ࠀ中￿");
        RunCase("mixed.budget11", "A߿ࠀ中￿Z", 11, "A߿ࠀ中");
        RunCase("mixed.budget5", "A߿ࠀ中", 5, "A߿");
        RunCase("mixed.exact6", "A߿ࠀ中", 6, "A߿ࠀ");
        RunCase("mixed.prefix1", "A߿ࠀ中", 1, "A");
        RunCase("budget.no-skip-oversize", "ࠀA", 1, "");
        RunCase("filter.all-controls-markup", "\0\t\n\r\u001F\u007F\u0085<>[]", 24, "");
        RunCase("filter.controls-in-text", "A\tB\nC\rD\0E", 5, "ABCDE");
        RunCase("filter.markup-in-text", "A<B>C[D]E", 5, "ABCDE");
        RunCase("filter.markup-before-width", "<[ࠀ]>A", 3, "ࠀ");
        RunCase("surrogate.pair-skipped", "😀", 24, "");
        RunCase("surrogate.pair-in-text", "A😀B", 2, "AB");
        RunCase("surrogate.lone-high", "\uD800A", 1, "A");
        RunCase("surrogate.lone-low", "A\uDFFF", 1, "A");
        RunCase("surrogate.adjacent", "A\uD800𐀀B", 2, "AB");
        RunCase("spaces.trim", "  Room  ", 24, "Room");
        RunCase("spaces.interior", "A B", 3, "A B");
        RunCase("spaces.only", "   ", 3, "");
        RunCase("spaces.trim-after-cutoff", " A ", 2, "A");
        RunCase("spaces.leading-consumes-budget", " A", 1, "");
        RunCase("spaces.unicode-trim", " A　", 6, "A");
        RunCase("spaces.unicode-budget", "　A", 3, "");
        RunCase("spaces.control-filter-before-trim", "\t A \r\n", 3, "A");
        RunCase("input.null", null, 24, "");
        RunCase("input.empty", "", 24, "");
        RunCase("budget.negative", "Room中", -1, "");
        RunCase("budget.zero", "Room中", 0, "");
        RunCase("budget.zero-filter-first", "\t<>A", 0, "");
        RunCase("budget.default24", "abcdefghijklmnopqrstuvwxy", 24, "abcdefghijklmnopqrstuvwx");
        Console.WriteLine("NAMED_SUMMARY|{0}|{1}|{2}", namedCases, namedChecks, namedFailures);

        int[] budgets = { -1, 0, 1, 2, 3, 24 };
        int inputs = 0, comparisons = 0, sweepChecks = 0, sweepFailures = 0, failedComparisons = 0;
        int firstChar = -1, firstBudget = 0;
        for (int codeUnit = 0; codeUnit <= 65535; codeUnit++)
        {
            char c = (char)codeUnit;
            string input = new string(c, 1);
            bool filtered = char.IsControl(c) || char.IsSurrogate(c) || c == '<' || c == '>' || c == '[' || c == ']';
            int byteCount = Encoding.UTF8.GetByteCount(input);
            inputs++;
            foreach (int budget in budgets)
            {
                // Single-code-unit oracle uses the original filter and the real encoding API,
                // not a handwritten Clean or the candidate's width calculation.
                string expected = !filtered && byteCount <= budget ? input.Trim() : "";
                string candidate = SteamRoomText.Clean(input, budget);
                string baseline = SteamRoomTextBaseline.Clean(input, budget);
                int failures = CountFailures(candidate, baseline, expected, budget);
                comparisons++;
                sweepChecks += ChecksPerComparison;
                sweepFailures += failures;
                if (failures == 0) continue;
                if (failedComparisons == 0) { firstChar = codeUnit; firstBudget = budget; }
                failedComparisons++;
                if (failedComparisons <= 8)
                    Console.WriteLine("BMP_FAIL|U+{0}|budget={1}|failures={2}|expected={3}|candidate={4}|baseline={5}",
                        codeUnit.ToString("X4", CultureInfo.InvariantCulture), budget, failures,
                        Hex(expected), Hex(candidate), Hex(baseline));
            }
        }
        Console.WriteLine("BMP_SUMMARY|{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}",
            inputs, budgets.Length, comparisons, sweepChecks, sweepFailures, failedComparisons,
            firstChar < 0 ? "none" : "U+" + firstChar.ToString("X4", CultureInfo.InvariantCulture),
            firstChar < 0 ? "none" : firstBudget.ToString(CultureInfo.InvariantCulture));
        int totalChecks = namedChecks + sweepChecks;
        int totalFailures = namedFailures + sweepFailures;
        Console.WriteLine("SUMMARY|{0}|{1}", totalChecks, totalFailures);
        return totalFailures == 0 ? 0 : 1;
    }
}
