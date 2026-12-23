#requires -Version 7.0
# Compare the actual serialization bodies in memory, before stamping, sending or enqueueing.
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
$old = (git -C $root show "273e062c:src/$path") -join "`n"
if ($LASTEXITCODE -ne 0) { throw 'Missing 273e062c baseline' }
$new = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Currency
if ([regex]::Matches($old, 'BitConverter\.GetBytes').Count -ne 20 -or $new.Contains('BitConverter.GetBytes')) {
    throw 'Expected 20 -> 0 BitConverter.GetBytes calls'
}

function Slice([string]$src, $begin, $end) {
    $i = $src.IndexOf($begin, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $begin" }
    $j = $src.IndexOf($end, $i, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $end" }
    $src.Substring($i, $j - $i)
}
$combat = Get-Content (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCombat.cs') -Raw
$stats = [regex]::Match($combat, '(?ms)^        \[System\.Runtime\.InteropServices\.StructLayout\([^\r\n]+\)\]\s+private struct StatsBytes\s*\{.*?^        \}').Value
if (!$stats) { throw 'Missing StatsBytes' }
function Bodies($src, $tag) {
    $ack = Slice $src 'byte[] packet = new byte[CoinGrantAckPacketSize]' 'incomeAcksSent++;'
    $journal = Slice $src 'byte[] payload = new byte[16 + 8 + 8 + 4 + 4]' 'writingIncomePayload = payload;'
    $id = Slice $src 'private static Guid baselineIdFrom' 'return new Guid(bytes);'
    $ledger = Slice $src 'byte[] packet = new byte[CoinLedgerPacketSize]' 'return StampCoinPacket(packet);'
    @"
    static byte[] Ack$tag(ulong commitSeq, byte state) { $ack return packet; }
    static byte[] Journal$tag(ulong commitSeq, long cumulative) { $journal return payload; }
    $($id.Replace('baselineIdFrom', "Id$tag")) return new Guid(bytes); }
    static byte[] Ledger$tag() { $ledger return packet; }
"@
}

function CurrentBodies {
    function Current([string]$name) {
        [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $root 'src') "EtgMultiplayer$name.cs"))
    }
    $ack = (Slice (Current CurrencyClaims) 'byte[] packet = new byte[Port.CoinGrantAckPacketSize]' 'port.State.incomeAcksSent++;').
        Replace('Port.','').Replace('port.IncomeBranch()', 'IncomeBranch()')
    $journal = (Slice (Current CurrencyDurability) 'byte[] payload = new byte[16 + 8 + 8 + 4 + 4]' 'currencyState.writingIncomePayload = payload;').
        Replace('EtgMultiplayerPlugin.','').Replace('io.Participant','participantId')
    $id = (Slice (Current CurrencyBaseline) 'internal static Guid baselineIdFrom' 'return new Guid(bytes);').
        Replace('baselineIdFrom','IdNew')
    $ledger = (Slice (Current CurrencyPacketAdapters) 'internal static byte[] Ledger(int size' '// ---- builders ----').
        Replace('EtgMultiplayerPlugin.CoinNativeWords.','CoinWords.').Replace('IncomeCommit commit','Data commit').Replace('internal static byte[] Ledger','private static byte[] Ledger')
    # Roslyn selects the real class rather than depending on following member layout.
    Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
    $code = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Current Currency)).GetRoot()
    $owner = @($code.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CoinNativeWords'})
    if ($owner.Count -ne 1) { throw 'Missing/wrong coin native writer' }
    $words = $owner[0].ToString().Replace('class CoinNativeWords','class CoinWords')
    $write = [regex]::Matches((Current RecoveryCompletion),'(?ms)^[ \t]*internal static void PutIncomeWord(?:64|32)\([^\r\n]+\)\s*\{.*?^[ \t]*\}')
    if ($write.Count -ne 2) { throw 'Missing actual durability writers' }
    @"
    $words
    $($write.Value -join [Environment]::NewLine)
    static byte[] AckNew(ulong commitSeq, byte state) { $ack return packet; }
    static byte[] JournalNew(ulong commitSeq, long cumulative) { $journal return payload; }
    $id return new Guid(bytes); }
    $ledger
    static byte[] LedgerNew() { return Ledger(CoinLedgerPacketSize, Magic, MsgCoinLedger, ProtocolRevision, commit); }
"@
}

Add-Type -CompilerOptions '/langversion:5','/optimize+' -TypeDefinition @"
using System;
public static class CoinRemainingCheck {
    $stats
    const uint Magic = 0x4D475445;
    const byte MsgCoinGrantAck = 0x44, MsgCoinLedger = 0x45, ProtocolRevision = 255;
    const int CoinGrantAckPacketSize = 51, CoinLedgerPacketSize = 65;
    static Guid participantId = new Guid("fedcba98-0123-4567-89ab-cdef01234567");
    static Guid IncomeBranch() { return wallet.BranchId; }
    class Data {
        public Guid BranchId;
        public ulong CommitSeq, DurableAppliedCommit, SourceEventId;
        public long DurableAppliedEarned, CumulativeEarned;
        public uint WalletRevision, ContentHash, CoinId, Ordinal, TerminalRevision;
        public byte CollectorSlot;
    }
    static Data wallet = new Data(), commit = new Data();
    $(Bodies $old Old)
    $(CurrentBodies)

    static void Compare(byte[] a, byte[] b, byte[] next, int length) {
        if (a.Length != length || b.Length != length || Object.ReferenceEquals(b, next))
            throw new Exception("Length or buffer reuse");
        for (int i = 0; i < length; i++)
            if (a[i] != b[i] || a[i] != next[i]) throw new Exception("Byte mismatch at " + i);
    }
    static void Batch(bool current) {
        ulong n = commit.CommitSeq;
        long v = commit.CumulativeEarned;
        if (current) {
            AckNew(n, 255); JournalNew(n, v); IdNew(wallet.BranchId, n, v); LedgerNew();
        } else {
            AckOld(n, 255); JournalOld(n, v); IdOld(wallet.BranchId, n, v); LedgerOld();
        }
    }
    static long Measure(bool current) {
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) Batch(current);
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
    public static string Run() {
        int cases = 0;
        foreach (ulong n in new ulong[] {0, 1, 0x0123456789abcdefUL, 1UL << 63, ulong.MaxValue})
        foreach (long v in new long[] {long.MinValue, -1, 0, 1, long.MaxValue})
        foreach (byte state in new byte[] {0, 1, 255}) {
            wallet.BranchId = commit.BranchId = state == 0 ? Guid.Empty : participantId;
            commit.CommitSeq = n; wallet.DurableAppliedCommit = ~n;
            wallet.DurableAppliedEarned = commit.CumulativeEarned = v;
            wallet.WalletRevision = (uint)n; commit.ContentHash = ~(uint)n;
            commit.CoinId = (uint)v; commit.Ordinal = (uint)(n >> 32);
            commit.TerminalRevision = ~(uint)v; commit.SourceEventId = n ^ (ulong)v;
            commit.CollectorSlot = state;
            Compare(AckOld(n,state), AckNew(n,state), AckNew(n,state), 51);
            Compare(JournalOld(n,v), JournalNew(n,v), JournalNew(n,v), 40);
            Compare(LedgerOld(), LedgerNew(), LedgerNew(), 65);
            if (IdOld(wallet.BranchId,n,v) != IdNew(wallet.BranchId,n,v))
                throw new Exception("Baseline GUID mismatch");
            cases++;
        }
        Measure(false); Measure(true);
        long before = Measure(false), after = Measure(true);
        if (after >= before) throw new Exception("No allocation reduction");
        return String.Format("PASS {0} cases; 10000 batches: {1} -> {2} B; saved {3} B/batch",
            cases, before, after, (before-after)/10000.0);
    }
}
"@
[CoinRemainingCheck]::Run()
