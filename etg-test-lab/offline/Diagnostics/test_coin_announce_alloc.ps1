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
$old = git -C $root show "2b829084:src/$path"
if ($LASTEXITCODE) { throw 'Missing 2b829084 baseline' }
$old = $old -join "`n"
$new = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') $path)
$runtime = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCurrencyAnnounceRuntime.cs')
$rules = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCoinAnnounceRingRules.cs')
function Slice([string]$text, $start, $end) {
    $a = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $text.IndexOf($end, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end" }
    $text.Substring($a, $b - $a)
}
function Builder($text) {
    Slice $text 'private byte[] BuildCoinAnnounce(' '// ---- snapshot'
}
$combat = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCombat.cs')
$stamp = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCoinNamespace.cs')
$stampMethod = (Slice $stamp 'internal sealed class CoinNamespaceInstallCore' 'internal static bool UnpackCoinPacket(') + '}'
$bridge = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerPersonalLootDedup.cs')
$stampMethod += Slice $bridge 'private readonly CoinNamespaceInstallCore coinNamespaceInstall' 'private static bool UnpackCoinPacket('
$coin = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerCurrency.cs')
$stampMethod += Slice $coin 'internal static class CoinNativeWords' 'private void HandleCoinLedger('
$before = (Builder $old).Replace('BuildCoinAnnounce(', 'Before(')
$beforeRing = Slice $old 'private const uint CoinTokenRingMod =' '// Recovery file kind for the income journal'
$ring = Slice $rules 'internal static class CoinAnnounceRingRules' ([char]10 + '}')
$builder = (Slice $runtime 'internal static byte[] BuildCoinAnnounce(' 'internal static void RecordHostRecentTeamMint(').Replace('internal static byte[]','private byte[]').Replace('Port port, ','').Replace('Port.Put','CoinNativeWords.').Replace('Port.','').Replace('port.StampCoinPacket','StampCoinPacket').Replace('port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken','minUnadoptedCoinToken').Replace('port.currencyState.coinIncomeProgress.NextCoinAnnounceToken','nextCoinAnnounceToken').Replace('RecomputeMinUnadoptedCoinToken(port)','RecomputeMinUnadoptedCoinToken()')
$code = @"
using System;
using EtgMultiplayer;
$(Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Join-Path $root 'src') 'CoinWire.cs'))
public class CoinAnnounceCheck {
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255;
    const ulong coinNamespace = 0xfedcba9876543210UL;
    $(Slice $new 'private const byte MsgCoinAnnounce =' ';');
    $(Slice $new 'private const int CoinAnnouncePacketSize =' ';');
    $beforeRing
    $ring
    $(Slice $combat '// Native byte order, like BitConverter' '// Sequential Guid matches')
    $stampMethod
    $before
    $builder

    struct Vector2 { public float x, y; }
    class Transform { public Vector2 position; }
    class CurrencyPickup { public Transform transform = new Transform(); }
    class AnnouncedCoin {
        public uint token, ordinal;
        public ulong sourceEventId;
        public ushort pickupObjectId;
        public int amount;
    }
    readonly AnnouncedCoin data = new AnnouncedCoin();
    readonly CurrencyPickup pickup = new CurrencyPickup();
    uint minUnadoptedCoinToken, nextCoinAnnounceToken, recomputed;
    void RecomputeMinUnadoptedCoinToken() { minUnadoptedCoinToken = recomputed; }

    void Compare(uint token, uint min, uint recovered, uint next, uint expected,
                 ushort id, int amount, float x, float y, ulong source, uint ordinal) {
        data.token = token;
        data.pickupObjectId = id;
        data.amount = amount;
        data.sourceEventId = source;
        data.ordinal = ordinal;
        pickup.transform.position = new Vector2 { x = x, y = y };
        nextCoinAnnounceToken = next;
        recomputed = recovered;
        minUnadoptedCoinToken = min;
        byte[] a = Before(data, pickup);
        minUnadoptedCoinToken = min;
        byte[] b = BuildCoinAnnounce(data, pickup);
        byte[] c = BuildCoinAnnounce(data, pickup);
        if (a.Length != 46 || b.Length != 46 || ReferenceEquals(b, c) ||
            BitConverter.ToUInt32(b, 34) != expected || BitConverter.ToUInt64(b, 38) != coinNamespace)
            throw new Exception("Packet boundary or token: " + token);
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) throw new Exception("Mismatch token=" + token + " byte=" + i);
    }

    long Measure(bool old) {
        for (int i = 0; i < 512; i++)
            GC.KeepAlive(old ? Before(data, pickup) : BuildCoinAnnounce(data, pickup));
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4096; i++)
            GC.KeepAlive(old ? Before(data, pickup) : BuildCoinAnnounce(data, pickup));
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    public void Run() { coinNamespaceInstall.BeginClientInstall(coinNamespace); coinNamespaceInstall.ApplyPreparedClientNamespace(false); coinNamespaceInstall.EndCoinStateInstall(); coinNamespaceInstall.EndClientInstall();
        Compare(1, CoinTokenRingMod, 0, 0, CoinTokenRingMod, 0, 0, 0f, -0f, 0, 0);
        Compare(CoinTokenRingMod, 1, 0, 0, CoinTokenRingMod, 65535, 65535,
                float.MinValue, float.MaxValue, ulong.MaxValue, uint.MaxValue);
        Compare(7, 0, 5, 6, 5, 42, -1, float.NaN, float.PositiveInfinity, 1, 2);
        Compare(8, uint.MaxValue, 0, 6, 6, 1, 65536, float.NegativeInfinity, float.Epsilon, 2, 3);
        Compare(9, 0, 0, 0, 9, 2, int.MinValue, -1f, 1f, 3, 4);
        Compare(1 + CoinTokenRingHalf, 1, 0, 0, 1 + CoinTokenRingHalf, 0x1234, 123,
                1.25f, -7.5f, 0x0123456789abcdefUL, 0x89abcdef);
        long a = Measure(true), b = Measure(false);
        Console.WriteLine("Coin announce: {0} -> {1} B/packet", a / 4096, b / 4096);
        if (b <= 0 || b >= a) throw new Exception("Expected lower allocation");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[CoinAnnounceCheck]::new().Run()
'PASS: coin announce bytes, boundaries, ownership and allocation'
