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
$old = git -C $root show "3aaa082c:src/$path"
if ($LASTEXITCODE) { throw 'Missing 3aaa082c baseline' }
$new = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Currency
$combat = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCombat.cs')
$income = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerIncome.cs')
$stamp = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCoinNamespace.cs')

function Slice([string]$text, $start, $end) {
    $a = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $text.IndexOf($end, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end" }
    $text.Substring($a, $b - $a)
}
function Builder($text) {
    Slice $text 'private byte[] BuildCoinResult(' 'private byte[] BuildClaimAnswer('
}
$before = (Builder ($old -join "`n")).Replace('BuildCoinResult(', 'Before(')
$stampMethod = (Slice $stamp 'internal sealed class CoinNamespaceInstallCore' 'internal static bool UnpackCoinPacket(') + '}'
$bridge = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerPersonalLootDedup.cs')
$stampMethod += Slice $bridge 'private readonly CoinNamespaceInstallCore coinNamespaceInstall' 'private static bool UnpackCoinPacket('
$coin = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCurrency.cs')
$stampMethod += Slice $coin 'internal static class CoinNativeWords' 'private void HandleCoinLedger('
$code = @"
using System;
using EtgMultiplayer;
$(Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Join-Path $root 'src') 'CoinWire.cs'))
public class CoinResultCheck {
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255;
    const ulong coinNamespace = 0xfedcba9876543210UL;
    $(Slice $new 'private const byte MsgCoinResult =' ';');
    $(Slice $new 'private const int CoinResultPacketSize =' ';');
    $(Slice $income 'public struct CoinClaimResult' 'public bool IsTerminal') }
    $(Slice $combat '// Native byte order, like BitConverter' '// Sequential Guid matches')
    $stampMethod
    public CoinResultCheck() {
        coinNamespaceInstall.BeginClientInstall(coinNamespace);
        coinNamespaceInstall.ApplyPreparedClientNamespace(false);
        coinNamespaceInstall.EndCoinStateInstall();
        coinNamespaceInstall.EndClientInstall();
    }
    static class Mathf {
        public static int Clamp(int value, int min, int max) {
            return Math.Min(max, Math.Max(min, value));
        }
    }
    $before
    $((Builder (Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCurrencyClaims.cs'))).Replace('Port port, ','').Replace('Port.','').Replace('CoinWords.','CoinNativeWords.').Replace('port.StampCoinPacket','StampCoinPacket'))

    void Compare(CoinClaimResult data, long amount, int expected) {
        data.Amount = amount;
        byte[] a = Before(data);
        byte[] b = BuildCoinResult(data);
        byte[] c = BuildCoinResult(data);
        if (a.Length != 45 || b.Length != 45 || ReferenceEquals(b, c) ||
            BitConverter.ToUInt16(b, 19) != expected ||
            BitConverter.ToInt64(b, 29) != data.CumulativeEarned ||
            BitConverter.ToUInt64(b, 37) != coinNamespace)
            throw new Exception("Boundary or ownership: " + amount);
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) throw new Exception("Mismatch amount=" + amount + " byte=" + i);
    }

    long Measure(CoinClaimResult data, bool old) {
        for (int i = 0; i < 512; i++)
            GC.KeepAlive(old ? Before(data) : BuildCoinResult(data));
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4096; i++)
            GC.KeepAlive(old ? Before(data) : BuildCoinResult(data));
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    public void Run() {
        Compare(new CoinClaimResult(), 0, 0);
        var data = new CoinClaimResult {
            ClaimId = uint.MaxValue, CoinId = 0x12345678, Outcome = 255,
            ResultRevision = 0x89abcdef, CommitSeq = ulong.MaxValue, CumulativeEarned = long.MinValue
        };
        Compare(data, -1, 0);
        Compare(data, 10000, 10000);
        data.CommitSeq = 0x0123456789abcdefUL;
        data.CumulativeEarned = long.MaxValue;
        Compare(data, 10001, 10000);
        Compare(data, 9999, 9999);
        data.CumulativeEarned = -123456789012345L;
        Compare(data, long.MaxValue, 0);
        Compare(data, long.MinValue, 0);
        Compare(data, 0x100001234L, 0x1234);
        long a = Measure(data, true), b = Measure(data, false);
        Console.WriteLine("Coin result: {0} -> {1} B/packet", a / 4096, b / 4096);
        if (b <= 0 || b >= a) throw new Exception("Expected lower allocation");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[CoinResultCheck]::new().Run()
'PASS: coin result bytes, boundaries, ownership and allocation'
