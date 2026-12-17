#requires -Version 7
# In-memory C# 5 harness: actual builders and namespace stamping, no Unity or Steam.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$sourceDir = Join-Path $repo 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force)
function Resolve-CurrentSource([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $sourceDir, found $($found.Count)" }
    $found[0].FullName
}
function Source($file, $before) {
    if (!$before) { return Get-Content -Raw -LiteralPath (Resolve-CurrentSource "EtgMultiplayer$file.cs") }
    $path = "src/EtgMultiplayer$file.cs"
    $lines = git -C $repo show "d9e128c5:$path"
    if ($LASTEXITCODE) { throw "Missing baseline $path" }
    $lines -join "`n"
}
function Slice([string]$text, $start, $end) {
    $a = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $text.IndexOf($end, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end" }
    $text.Substring($a, $b - $a)
}
function Builders($name) {
    $before = $name -eq 'Before'
    $currency = Source Currency $before
    "class $name {"
    Slice $currency 'private const byte MsgCoinSpawn =' 'private const byte CoinPhaseGrounded'
    $stamp = Source CoinNamespace $before
    if ($stamp.Contains('private static void CoinNamespaceWrite64(')) {
        Slice $stamp '[System.Runtime.InteropServices.StructLayout' 'private byte[] StampCoinPacket('
        'public After() { coinNamespaceInstall.BeginClientInstall(coinNamespace); coinNamespaceInstall.ApplyPreparedClientNamespace(false); coinNamespaceInstall.EndCoinStateInstall(); coinNamespaceInstall.EndClientInstall(); }'
    }
    Slice $stamp 'private byte[] StampCoinPacket(' 'private static bool UnpackCoinPacket('
    if (!$before) {
        Slice (Source Combat $false) '// Native byte order, like BitConverter' '// Sequential Guid matches'
    }
    if ($before) {
        Slice $currency 'private byte[] BuildCoinSpawn(' '// ---- per-frame maintenance'
    } else {
        $packets = Source CurrencyPacketAdapters $false
        Slice $packets 'private byte[] BuildCoinSpawn(' ([char]10 + '    }')
    }
    @'
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255;
    const ulong coinNamespace = 0xfedcba9876543210UL;
    struct Vector2 { public float x, y; }
    class WorldCoin {
        public uint coinId, revision, ordinal;
        public ushort pickupObjectId;
        public int amount;
        public ulong sourceEventId;
        public Vector2 position;
    }
    static Vector2 CoinWirePose(WorldCoin coin) { return coin.position; }
    static class Mathf {
        public static int Clamp(int n, int lo, int hi) { return Math.Min(hi, Math.Max(lo, n)); }
    }
    readonly WorldCoin coin = new WorldCoin();
    IncomeCommit commit;
    public void Setup(uint n, int amount, float x, float y) {
        coin.coinId = commit.CoinId = n;
        coin.amount = amount;
        coin.position = new Vector2 { x = x, y = y };
        coin.pickupObjectId = (ushort)n;
        coin.revision = commit.TerminalRevision = ~n;
        coin.ordinal = commit.Ordinal = n ^ 0x12345678;
        coin.sourceEventId = commit.SourceEventId = ((ulong)n << 32) | ~n;
        commit.BranchId = new Guid("01234567-89ab-cdef-0123-456789abcdef");
        commit.CommitSeq = ulong.MaxValue - n;
        commit.ContentHash = n ^ 0x87abcdef;
        commit.CollectorSlot = (byte)n;
        commit.CumulativeEarned = amount < 0 ? long.MinValue : long.MaxValue - n;
    }
    public byte[] Packet(int i) {
        switch (i) {
            case 0: return BuildCoinSpawn(coin);
            case 1: return BuildCoinClaim(coin.coinId, coin.ordinal, coin.position);
            case 2: return BuildCoinGrant(commit, coin.amount);
            case 3: return BuildCoinAdopt(coin.ordinal, coin.coinId, coin.revision);
            default: return BuildCoinRemove(coin.coinId, coin.revision, commit.CollectorSlot);
        }
    }
}
'@
}
$code = @(
    'using System;'
    (Slice (Source Income $false) 'public struct IncomeCommit' 'public CoinOrigin Origin { get { return new CoinOrigin(SourceEventId, Ordinal); } }')
    '}'
    Builders Before
    Builders After
    @'
public static class CoinAlloc {
    const int N = 20000;
    static long Measure(Func<int, byte[]> build, int i) {
        for (int j = 0; j < 2000; j++) build(i);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int j = 0; j < N; j++) build(i);
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
    public static void Run() {
        Before old = new Before();
        After now = new After();
        int[] sizes = {38,22,65,22,15};
        int[] amounts = {int.MinValue,-1,0,1,9999,10000,10001,65535,int.MaxValue};
        float[] coords = {0f,-0f,3.125f,-2.5f,float.NaN,float.NegativeInfinity,float.MaxValue};
        string[] names = {"Spawn","Claim","Grant","Adopt","Remove"};
        for (int i = 0; i < sizes.Length; i++) {
            foreach (uint n in new uint[] {0,1,0x80abcdef,uint.MaxValue})
            foreach (int amount in amounts)
            for (int j = 0; j < coords.Length; j++) {
                float y = coords[(j+1)%coords.Length];
                old.Setup(n, amount, coords[j], y);
                now.Setup(n, amount, coords[j], y);
                byte[] a = old.Packet(i), b = now.Packet(i);
                if (a.Length != sizes[i]+8 || a.Length != b.Length || ReferenceEquals(b, now.Packet(i)))
                    throw new Exception(names[i]+" size/ownership");
                for (int k = 0; k < a.Length; k++)
                    if (a[k] != b[k]) throw new Exception(names[i]+" offset "+k);
            }
            long x = Measure(old.Packet, i), z = Measure(now.Packet, i);
            Console.WriteLine("{0}: {1} -> {2} B/packet ({3:P1} saved)", names[i], x/N, z/N, 1.0-z/(double)x);
            if (x <= 0 || z*100 > x*95) throw new Exception(names[i]+" below 5%");
        }
    }
}
'@
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5'
[CoinAlloc]::Run()
