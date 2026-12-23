# Offline C# 5 harness: production encoders with external game constants and transport stubbed.
param([switch]$InjectWriteAllocation)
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
    $inputFiles = $files
    if ($version -eq 'After') { $inputFiles += 'EtgMultiplayerGenerationAuthorityWire.cs' }
    $src = foreach ($f in $inputFiles) {
        if ($version -eq 'Before') {
            $path = Resolve-EtgmSrc $f '232b292c'
            $s = (git show "232b292c:$path") -join "`n"
            if ($LASTEXITCODE) { throw $f }
        } else {
            $s = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $f)).ReplaceLineEndings("`n")
        }
        $s
    }
    $m,$c,$g,$q,$wire = $src
    "public class $version {"
    if ($version -eq 'After') {
        for ($i = 0; $i -lt $inputFiles.Count; $i++) {
            if ($src[$i].Contains('BitConverter.GetBytes(')) { throw "BitConverter.GetBytes in $($inputFiles[$i])" }
        }
        Method $m '[StructLayout(LayoutKind.Explicit)]'
        if ($InjectWriteAllocation) {
            # Negative control in compiled test input only; make the one-byte array escape each write.
            $entry = [regex]'(?m)^([ \t]*)(internal\s+static\s+void\s+WriteHeader\s*\([^)]*\)\s*\{)'
            if ($entry.Matches($wire).Count -ne 1) { throw 'Expected one WriteHeader for allocation control' }
            $wire = $entry.Replace($wire, '$1private static byte[] allocControlSink;' + "`n" + '$1$2 System.Threading.Interlocked.Exchange(ref allocControlSink, new byte[1]);')
        }
        Slice $wire 'internal static class GenerationAuthorityWire' "`n}"
        $generationChecks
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
    const uint Magic = 0x4D475445u;
    const byte ProtocolRevision = 255, MsgMeduziAnimation = 11, MsgGenAuthority = 0xAE;
    const int GenAuthorityChunkBytes = 1100, GenAuthorityHeaderSize = 56;
    static class WireProtocol { public const uint Magic = 0x4D475445u; public const byte Revision = 255; }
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
$generationChecks = @'
    private int headerChecks;
    private void CheckHeader(bool ok, string what) {
        if (!ok) throw new Exception("Generation header: " + what);
        ++headerChecks;
    }
    public void TestGenerationHeader() {
        headerChecks=0;
        byte[] packet = Encode(2,65535,0x80000000u,0,0,false);
        GenerationAuthorityWire.Header h;
        CheckHeader(packet.Length == 59 && packet[4] == 0xAE && packet[55] == 123 && packet[58] == 42 &&
            GenerationAuthorityWire.TryReadHeaderRange(packet,0,packet.Length,out h),"whole final fragment");
        const int at = 7;
        byte[] slice = new byte[at + packet.Length + 3];
        Buffer.BlockCopy(packet,0,slice,at,packet.Length);
        CheckHeader(GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length,out h) &&
            h.Floor == 65535 && h.Epoch == 0x80000000u && h.Total == 1103 && h.Offset == 1100,"embedded final fragment");
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,at,55,out h),"short header");
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length-1,out h),"short fragment");
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length+1,out h),"extra byte");
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,-1,packet.Length,out h),"negative range start");
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,at,slice.Length-at+1,out h),"range past backing array");
        slice[at+16]++; slice[at+20]++; // Keep the payload length valid so only alignment fails.
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length,out h),"misaligned offset");
        slice[at+16]--; slice[at+20]--;
        slice[at+5]=1;
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length,out h),"first reserved flag");
        slice[at+5]=0; slice[at+6]=1;
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length,out h),"second reserved flag");
        slice[at+6]=0; slice[at+7]^=1;
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length,out h),"wrong revision");
        slice[at+7]^=1; Array.Clear(slice,at+12,4);
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length,out h),"zero epoch");
        Buffer.BlockCopy(packet,12,slice,at+12,4);
        // Use a full first chunk: changing total must not also make its payload length invalid.
        byte[] first=Encode(2,65535,1u,0,0,true);
        Buffer.BlockCopy(BitConverter.GetBytes(1<<20),0,first,16,4);
        CheckHeader(GenerationAuthorityWire.TryReadHeaderRange(first,0,first.Length,out h) && h.Total==(1<<20),"capacity boundary");
        Buffer.BlockCopy(BitConverter.GetBytes((1<<20)+1),0,first,16,4);
        CheckHeader(!GenerationAuthorityWire.TryReadHeaderRange(first,0,first.Length,out h),"total over capacity");
        for (int i=0; i<1000; i++) GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length,out h);
        long start = GC.GetAllocatedBytesForCurrentThread();
        bool valid = true;
        for (int i=0; i<10000; i++) valid &= GenerationAuthorityWire.TryReadHeaderRange(slice,at,packet.Length,out h);
        long bytes = GC.GetAllocatedBytesForCurrentThread()-start;
        CheckHeader(valid && bytes == 0,"no-copy read bytes="+bytes);
        byte[] output = new byte[GenerationAuthorityWire.HeaderSize];
        for (int i=0; i<1000; i++) GenerationAuthorityWire.WriteHeader(output,65535,0x80000000u,1103,1100,hostGenAuthorityDigest);
        for (int i=0; i<output.Length; i++) output[i] = (byte)(packet[i] ^ 255);
        start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<10000; i++) GenerationAuthorityWire.WriteHeader(output,65535,0x80000000u,1103,1100,hostGenAuthorityDigest);
        long writeBytes = GC.GetAllocatedBytesForCurrentThread()-start;
        bool same = true;
        for (int i=0; i<output.Length; i++) same &= output[i] == packet[i];
        CheckHeader(same,"reused write header bytes");
        CheckHeader(writeBytes == 0,"preallocated write bytes="+writeBytes);
        Console.WriteLine("Generation header PASS checks="+headerChecks+" reads=10000 allocatedBytes="+bytes+" writes=10000 allocatedBytes="+writeBytes);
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
        var after = new After();
        Encode old = new Before().Encode, now = after.Encode;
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
        after.TestGenerationHeader();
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
