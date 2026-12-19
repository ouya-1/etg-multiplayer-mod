# Offline C# 5 harness: production encoders with external game constants and transport stubbed.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$fileName, [string]$revision) {
    if ($revision) {
        $tree = git --no-optional-locks -c core.fsmonitor=false --no-pager -C ((Join-Path $PSScriptRoot '../../..')) ls-tree -r --name-only $revision -- src
        if ($LASTEXITCODE) { throw "Cannot list src at $revision" }
        $hits = @($tree | Where-Object { [IO.Path]::GetFileName($_) -eq $fileName })
    } else {
        $hits = @(Get-ChildItem -LiteralPath (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src') -Recurse -File -Force -Filter $fileName | ForEach-Object FullName)
    }
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0]
}
Push-Location (Join-Path $PSScriptRoot '../../..')
try {
$files = @('EtgMultiplayerMeduziAnimation.cs','EtgMultiplayerCompatCustomChest.cs',
           'EtgMultiplayerGenerationAuthority.cs','CoopSignalState.cs')
function Slice($s,$a,$b) {
    $start = $s.IndexOf($a)
    $end = $s.IndexOf($b,$start)
    if ($end -lt 0) { throw "Missing $b" }
    $s.Substring($start,$end-$start)
}
function Method($s,$a) {
    (Slice $s $a "`n        }") + "`n        }"
}
function Extract($version) {
    $src = foreach ($f in $files) {
        if ($version -eq 'Before') {
            $path = Resolve-EtgmSrc $f '232b292c'
            $s = (git show "232b292c:$path") -join "`n"
            if ($LASTEXITCODE) { throw $f }
        } else {
            $s = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $f)).ReplaceLineEndings("`n")
            if ($s.Contains('BitConverter.GetBytes(')) { throw $f }
        }
        $s
    }
    $m,$c,$g,$q = $src
    "public class $version {"
    if ($version -eq 'After') {
        foreach ($s in @($m,$g)) { Method $s '[StructLayout(LayoutKind.Explicit)]' }
    }
    Slice $m 'private void SendMeduziAnimation(' 'BroadcastWorldPacket(packet);'
    'sent = packet; }'
    'static class CompatCustomChestVisualCatalog { public const int MaxKeyBytes = 96;'
    Method $c 'internal static bool IsValidKey('
    Method $c 'private static bool IsKeyBodyChar('
    '}'
    Slice $c 'internal const byte EnvironmentKind = 22;' 'internal static byte[] Build(int chestId'
    Method $c 'internal static byte[] Build(int chestId'
    Method $c 'private static bool Finite('
    Method $g 'private byte[] BuildGenAuthorityPacket('
    Slice $q 'internal enum CoopSignalKind' '// The floor envelope'
    Slice $q 'internal const byte Message = 0x37;' 'internal static byte[] Build(CoopSignal'
    Method $q 'internal static byte[] Build(CoopSignal'
    if ($version -eq 'Before') { $adapter }
    else {
        $visuals = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerMeduziVisuals.cs')
        $sequence = Slice $visuals 'private sealed class MeduziEventSequenceCore' '[StructLayout(LayoutKind.Explicit)]'
        if (!$sequence.Contains('private uint lastMeduziEventSequence;')) {throw 'Missing sequence storage'}
        # Test-only seed for arbitrary 32-bit inputs; production Next and getter run unchanged.
        $sequence.Replace('private uint lastMeduziEventSequence;', 'private uint lastMeduziEventSequence; internal void SeedForTest(uint value){lastMeduziEventSequence=value;}')
        $adapter.Replace('uint meduziSequence, hostGenAuthorityEpoch;', 'uint hostGenAuthorityEpoch;').Replace('sent = null; meduziSequence = seq;', 'sent = null; meduziEventSequenceCore.SeedForTest(seq);')
    }
    '}'
}
$adapter = @'
    const uint Magic = 0x98765432u;
    const byte ProtocolRevision = 255, MsgMeduziAnimation = 11, MsgGenAuthority = 12;
    const int GenAuthorityChunkBytes = 1100, GenAuthorityHeaderSize = 56;
    static class WireProtocol { public const uint Magic = 0x98765432u; public const byte Revision = 255; }
    static class BossChildrenWire { public static uint Key(string name) { return 0xf1020304u; } }
    static class MeduziPresentationWire {
        public const int AnimationSize = 24, UnityAnimation = 1, BodyCancelled = 3;
        public const byte EventMessage = 2;
    }
    uint meduziSequence, hostGenAuthorityEpoch;
    int hostGenAuthorityFloor;
    byte[] sent, hostGenAuthorityDigest = new byte[32], hostGenAuthorityBytes = new byte[1103];
    public byte[] Encode(int path, int id, uint seq, float x, float y, bool alt) {
        switch (path) {
            case 0:
                sent = null; meduziSequence = seq;
                SendMeduziAnimation(id, alt ? 1 : 3, 255, x, alt ? null : "pose");
                if (meduziSequence != (id >= 0 && id <= 65535 ? unchecked(seq + 1) : seq))
                    throw new Exception("sequence");
                return sent;
            case 1: return Build(id, seq, x, y, alt, alt ? "a:b" : "mod:key", 255);
            case 2:
                hostGenAuthorityFloor = id; hostGenAuthorityEpoch = seq;
                hostGenAuthorityDigest[31] = 123; hostGenAuthorityBytes[1102] = 42;
                return BuildGenAuthorityPacket(alt ? 0 : 1100);
            default: return Build(new CoopSignal { Slot = 2, PhraseId = 5, Sequence = seq,
                Kind = alt ? CoopSignalKind.Phrase : CoopSignalKind.Ping, X = x, Y = y });
        }
    }
'@
$runner = @'
public static class W5 {
    delegate byte[] Encode(int path, int id, uint seq, float x, float y, bool alt);
    static long Measure(Encode encode, int path, int count) {
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < count; i++)
            if (encode(path, 65535, 123, -1f, 2f, false) == null) throw new Exception("unexpected null");
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
    public static void Run() {
        Encode old = new Before().Encode, now = new After().Encode;
        float[] values = { 0f, BitConverter.Int32BitsToSingle(int.MinValue), -1f, float.Epsilon,
            float.MaxValue, float.MinValue, BitConverter.Int32BitsToSingle(0x7fc12345),
            float.NegativeInfinity, float.PositiveInfinity };
        string[] names = { "Meduzi", "Chest", "Generation", "Coop" };
        for (int p = 0; p < 4; p++) {
            foreach (int id in new int[]{int.MinValue,-1,0,1,65535,65536,int.MaxValue})
            foreach (uint seq in new uint[]{0,1,0x80000000u,uint.MaxValue})
            foreach (float x in values)
            foreach (bool alt in new bool[]{true,false}) {
                byte[] a = old(p,id,seq,x,-x,alt), b = now(p,id,seq,x,-x,alt);
                if (a == null && b == null) continue;
                if (a == null || b == null || a.Length != b.Length) throw new Exception(names[p]);
                byte[] next = now(p,id,seq,x,-x,alt);
                next[0] ^= 255;
                for (int j = 0; j < a.Length; j++)
                    if (a[j] != b[j]) throw new Exception(names[p] + " byte " + j);
            }
            Measure(old,p,1000); Measure(now,p,1000);
            long baseline = Measure(old,p,10000), current = Measure(now,p,10000);
            Console.WriteLine("{0} PASS bytes/10000: {1} -> {2}", names[p], baseline, current);
            if (current >= baseline) throw new Exception("no reduction");
        }
    }
}
'@
$code = @('using System; using System.Runtime.InteropServices;'
    Extract Before
    Extract After
    $runner
) -join "`n"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[W5]::Run()
} finally { Pop-Location }
