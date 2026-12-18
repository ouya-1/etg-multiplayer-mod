#requires -Version 7
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$path = 'EtgMultiplayerCurrency.cs'
$old = git --no-lazy-fetch -C $root show "0e123062:src/$path"
if ($LASTEXITCODE) { throw 'Missing 0e123062 baseline' }
$src = Join-Path $root 'src'
$new = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $src 'EtgMultiplayerCurrencyDurability.cs')
$combat = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $src 'EtgMultiplayerCombat.cs')
$completion = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $src 'EtgMultiplayerRecoveryCompletion.cs')

function Extract($text, $pattern) {
    $match = [regex]::Match($text, $pattern + '.*?^        \}', 'Multiline, Singleline')
    if (!$match.Success) { throw "Cannot extract $pattern" }
    $match.Value
}
$before = (Extract ($old -join [Environment]::NewLine) 'private static uint CommitContentHash\(').Replace('CommitContentHash(', 'Baseline(')
if ($new -cnotmatch '(?m)^    internal static class IncomeJournalDurability\s*$') { throw 'Missing production hash owner' }
$after = Extract $new 'internal static uint CommitContentHash\('
$layout = Extract $combat '\[System\.Runtime\.InteropServices\.StructLayout[^\n]+\]\s+private struct StatsBytes\b'
$put32 = Extract $completion 'internal static void PutIncomeWord32\('
$put64 = Extract $completion 'internal static void PutIncomeWord64\('

Add-Type -CompilerOptions '/langversion:5','/optimize+' -TypeDefinition @"
using System;
internal static class IncomeJournalDurability
{
$after
}
internal static class EtgMultiplayerPlugin
{
$layout
$put32
$put64
}
public static class CoinCommitHashTest
{
$before
    static void Check(Guid g, ulong seq, long sum, uint coin, ulong source, uint ordinal)
    {
        uint expected = Baseline(g, seq, sum, coin, source, ordinal);
        uint actual = IncomeJournalDurability.CommitContentHash(g, seq, sum, coin, source, ordinal);
        if (expected != actual || actual == 0)
            throw new Exception(String.Format("seq={0}, sum={1}: {2} != {3}", seq, sum, expected, actual));
    }

    static uint sink;
    static long Measure(bool baseline, uint count)
    {
        long start = GC.GetAllocatedBytesForCurrentThread();
        uint total = 0;
        for (uint i = 0; i < count; i++)
            total ^= baseline ? Baseline(Guid.Empty, i, -(long)i, i, i, i)
                              : IncomeJournalDurability.CommitContentHash(Guid.Empty, i, -(long)i, i, i, i);
        sink = total;
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    public static string Run()
    {
        Check(Guid.Empty, 0, 0, 0, 0, 0);
        Guid g = new Guid("00112233-4455-6677-8899-aabbccddeeff");
        Check(g, ulong.MaxValue, long.MaxValue, uint.MaxValue, ulong.MaxValue, uint.MaxValue);
        Check(g, 1UL << 63, long.MinValue, 1u << 31, 1, 0);
        Check(g, 0x0123456789abcdefUL, -1, 0xfedcba98u, 0x8877665544332211UL, 0x10203040u);
        Random random = new Random(2325);
        byte[] b = new byte[32];
        for (int i = 0; i < 4096; i++)
        {
            random.NextBytes(b);
            Check(g, BitConverter.ToUInt64(b, 0), BitConverter.ToInt64(b, 8),
                  BitConverter.ToUInt32(b, 16), BitConverter.ToUInt64(b, 20), BitConverter.ToUInt32(b, 28));
        }
        Measure(true, 2048);
        Measure(false, 2048);
        const uint count = 100000;
        long oldBytes = Measure(true, count);
        uint expected = sink;
        long newBytes = Measure(false, count);
        if (sink != expected || newBytes >= oldBytes) throw new Exception("Allocation or checksum regression");
        return String.Format("PASS 4100 cases; {0} calls: {1} -> {2} bytes ({3} saved/call)",
                             count, oldBytes, newBytes, (oldBytes - newBytes) / count);
    }
}
"@
[CoinCommitHashTest]::Run()
