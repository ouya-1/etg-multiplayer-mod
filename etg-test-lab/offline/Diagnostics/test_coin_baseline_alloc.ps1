#requires -Version 7
# In-memory comparison of the actual builders, ledger and stamp. Unity pose/math are stubbed.
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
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
    $lines = git -C $repo show "a2b333db:$path"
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
function Builder($name) {
    $before = $name -eq 'Before'
    $currency = if ($before) { Source Currency $true } else { Source CurrencyBaseline $false }
    "class $name {"
    Slice (Source Income $before) 'public static class CoinTerminalState' '// The result of a claim,'
    if ($before) {
        $stamp = Source CoinNamespace $true
        if ($stamp.Contains('private static void CoinNamespaceWrite64(')) {
            Slice $stamp '[System.Runtime.InteropServices.StructLayout' 'private ulong coinNamespace ='
        }
        Slice $stamp 'private byte[] StampCoinPacket(' 'private static bool UnpackCoinPacket('
        Slice (Source Combat $true) '// Native byte order, like BitConverter' '// Sequential Guid matches'
        Slice $currency 'private byte[] BuildCoinBaseline(' 'private void SendIncomeBaseline('
    } else {
        # Project the shipping generic builder and the real four codec port methods.
        # Rebind only port reads to the existing fixture inputs; keep wire writes and order.
        Slice (Source Combat $false) '// Native byte order, like BitConverter' '// Sequential Guid matches'
        $hostSource = Source ShopStealable $false
        foreach ($method in 'WriteU16','WriteU32','WriteU64','WriteSingle') {
            $actual = [regex]::Matches($hostSource, "(?m)^\s*public void $method\([^\r\n]+\{[^\r\n]+\}")
            if ($actual.Count -ne 1) { throw "Expected one current coin writer $method" }
            $actual[0].Value
        }
        $body = Slice $currency 'internal static byte[] BuildCoinBaseline<T>(' 'internal static void SendIncomeBaseline<T>('
        $decl = 'internal static byte[] BuildCoinBaseline<T>(T port, CoinTerminalLedger replacement = null, ulong generation = 0) where T : struct, IPort'
        if (!$body.Contains($decl)) { throw 'Unexpected current baseline builder binding' }
        $body = $body.Replace($decl,'private byte[] BuildCoinBaseline(CoinTerminalLedger replacement = null, ulong generation = 0)')
        $bindings = [ordered]@{
            'Namespace.Active'='coinNamespace'; Ledger='coinTerminals'; Coins='worldCoins';
            Grounded='CoinPhaseGrounded'; TerminalSize='CoinBaselineTerminalSize'; CoinSize='CoinBaselineCoinSize';
            MagicValue='Magic'; BaselineTag='MsgCoinBaseline'; Version='ProtocolRevision'; Branch='IncomeBranch()';
            CommitSequence='incomeLedger.CommitSeq'; TotalCommitted='incomeLedger.TotalCommitted';
            WirePose='CoinWirePose'; WriteU16='WriteU16'; WriteU32='WriteU32'; WriteU64='WriteU64'; WriteSingle='WriteSingle'
        }
        foreach ($key in $bindings.Keys) {
            $body = $body -creplace ('\bport\.' + [regex]::Escape($key) + '\b'), $bindings[$key]
        }
        if ($body -match '\bport\.') { throw 'Unbound baseline writer port dependency' }
        $body
    }
    @'
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255, MsgCoinBaseline = 0x4B, CoinPhaseGrounded = 1;
    const int CoinBaselineTerminalSize = 9, CoinBaselineCoinSize = 36;
    const ulong coinNamespace = 0x0123456789abcdefUL;
    readonly Guid branch = new Guid("12345678-1234-5678-1234-56789abcdef0");
    Guid IncomeBranch() { return branch; }
    class Income { public ulong CommitSeq = ulong.MaxValue; public long TotalCommitted = long.MinValue; }
    readonly Income incomeLedger = new Income();
    readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();
    readonly CoinTerminalLedger alternate = new CoinTerminalLedger();
    readonly Dictionary<uint, WorldCoin> worldCoins = new Dictionary<uint, WorldCoin>();
    struct Vector2 { public float x, y; }
    class WorldCoin {
        public uint coinId, revision, ordinal;
        public ushort pickupObjectId;
        public int amount, floor, personalOwnerSlot;
        public float personalLifespan, personalElapsed;
        public byte phase;
        public ulong sourceEventId;
        public Vector2 position;
    }
    static class Mathf {
        public static float Max(float a, float b) { return Math.Max(a,b); }
        public static int RoundToInt(float x) { return (int)Math.Round(x); }
    }
    public Action hook;
    Vector2 CoinWirePose(WorldCoin coin) {
        if (hook != null) { Action h = hook; hook = null; h(); }
        return coin.position;
    }
    public void Setup(int terminals, int coins) {
        alternate.CutRevision = 0x89abcdef;
        for (uint i = 0; i < terminals; i++) {
            byte state = (i%2 == 0) ? CoinTerminalState.Collected : CoinTerminalState.Expired;
            if (!coinTerminals.MarkTerminal(~i, state, i) || !alternate.MarkTerminal(~i, state, i))
                throw new Exception("terminal setup");
        }
        for (uint i = 0; i < coins; i++) {
            uint id = 17+i*7;
            if (alternate.Count < CoinTerminalLedger.Capacity && !alternate.MarkGrounded(id, 100+i))
                throw new Exception("grounded setup");
            worldCoins.Add(id, new WorldCoin {
                coinId=id, revision=~id, ordinal=i, pickupObjectId=ushort.MaxValue, phase=1,
                amount=i%2==0 ? 65535 : 0, floor=-1, sourceEventId=ulong.MaxValue-i,
                position=new Vector2 { x=i==0 ? -0f : -1.25f*i, y=i==1 ? float.NaN : float.MaxValue },
                personalOwnerSlot=i%4==3 ? -1 : 0, personalLifespan=i%4==0 ? 700f : 3.25f,
                personalElapsed=i%4==1 ? 9f : 0.125f
            });
        }
        if (coins > 0) worldCoins.Add(1, new WorldCoin { phase=3 });
    }
    public byte[] Packet(bool replace) {
        return replace ? BuildCoinBaseline(alternate, ulong.MaxValue) : BuildCoinBaseline();
    }
}
'@
}
$code = @(
    'using System; using System.Collections.Generic;'
    Builder Before
    Builder After
    @'
public static class BaselineAlloc {
    static long Measure(Func<bool,byte[]> build, int iterations) {
        for (int i=0; i<8; i++) build(false);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<iterations; i++) build(false);
        return (GC.GetAllocatedBytesForCurrentThread()-start)/iterations;
    }
    static void Equal(byte[] a, byte[] b, int size) {
        if (a.Length!=size || b.Length!=size || ReferenceEquals(a,b)) throw new Exception("size/ownership");
        for (int k=0; k<size; k++) if (a[k]!=b[k]) throw new Exception("byte "+k);
    }
    static void Check(int t, int c) {
        var old=new Before(); var now=new After();
        old.Setup(t,c); now.Setup(t,c);
        int size=54+9*t+36*c;
        Equal(old.Packet(false),now.Packet(false),size);
        Equal(old.Packet(true),now.Packet(true),size);
        if (c==4) {
            byte[] inner=null;
            now.hook=delegate { inner=now.Packet(true); };
            byte[] outer=now.Packet(false);
            Equal(old.Packet(true),inner,size);
            Equal(old.Packet(false),outer,size);
            now.hook=delegate { throw new InvalidOperationException(); };
            try { now.Packet(true); throw new Exception("expected pose failure"); }
            catch (InvalidOperationException) {}
            Equal(outer,now.Packet(false),size);
        }
        int n=Math.Max(8,8192/(1+t+c));
        long x=Measure(old.Packet,n), y=Measure(now.Packet,n);
        Console.WriteLine("terminal={0} live={1}: {2} -> {3} B/packet",t,c,x,y);
        if (y>=x) throw new Exception("no allocation reduction");
    }
    public static void Run() {
        Check(0,0); Check(0,1); Check(1,0); Check(3,4);
        Check(64,64); Check(512,512); Check(4096,0); Check(0,4096);
    }
}
'@
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5'
[BaselineAlloc]::Run()
