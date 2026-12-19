function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'EtgMultiplayerGunSoulResetWire.cs'
$old = git -C $root show "273e062c:src/$file"
if ($LASTEXITCODE) { throw 'Cannot read baseline' }
$current = Get-Content -Raw (Resolve-EtgmSrc $root $file)
if ($current.Contains('BitConverter.GetBytes')) { throw 'Temporary scalar arrays remain' }
$slice = Get-Content -Raw (Resolve-EtgmSrc $root 'EtgMultiplayerPacketSlice.cs')
$probe = @'
namespace EtgMultiplayer
{
    using Old = BaselineWire;
    using Now = GunSoulResetWire;

    public static class GunSoulAllocationTest
    {
        static void Check(Now.Frame frame, bool valid, bool measure)
        {
            Old.Frame baseline = new Old.Frame {
                sequence = frame.sequence, phase = frame.phase, selected = frame.selected,
                members = frame.members, participant = frame.participant, deaths = frame.deaths,
                targetX = frame.targetX, targetY = frame.targetY, cellX = frame.cellX, cellY = frame.cellY,
                part = frame.part, parts = frame.parts, mode = frame.mode,
                history = frame.history, topologyCut = frame.topologyCut
            };
            foreach (Now.Step s in frame.steps)
                baseline.steps.Add(new Old.Step {
                    x = s.x, y = s.y, kind = s.kind, spawnKind = s.spawnKind,
                    reset = s.reset, rewarded = s.rewarded, layer = s.layer, variant = s.variant,
                    objectIndex = s.objectIndex, locationX = s.locationX, locationY = s.locationY,
                    positionX = s.positionX, positionY = s.positionY, positionZ = s.positionZ,
                    objectId = s.objectId
                });

            int count = frame.steps.Count;
            byte[] expected = Old.Encode(baseline, 255);
            byte[] actual = Now.Encode(frame, 255);
            if (actual.Length != 56 + count * 32 || actual.Length != expected.Length)
                throw new Exception("Length");
            for (int i = 0; i < actual.Length; ++i)
                if (actual[i] != expected[i]) throw new Exception("Byte mismatch at " + i);
            Now.Frame decoded;
            Old.Frame original;
            if (Now.TryRead(actual, 255, out decoded) != valid ||
                Old.TryRead(expected, 255, out original) != valid ||
                Now.IsCompletePacket(actual, 255) != (count <= 32))
                throw new Exception("Admission at count " + count);
            byte[] next = Now.Encode(frame, 255);
            next[0] ^= 255;
            if (actual[0] != expected[0]) throw new Exception("Shared buffer");
            Array.Resize(ref next, next.Length - 1);
            if (Now.IsCompletePacket(next, 255) || Now.TryRead(next, 255, out decoded))
                throw new Exception("Truncated packet");
            if (!measure) return;

            Func<byte[]> before = delegate { return Old.Encode(baseline, 255); };
            Func<byte[]> after = delegate { return Now.Encode(frame, 255); };
            long oldBytes = Measure(before), newBytes = Measure(after);
            Console.WriteLine("{0} steps: {1} -> {2} bytes/encode", count, oldBytes, newBytes);
            if (newBytes >= oldBytes) throw new Exception("No reduction");
        }

        static long Measure(Func<byte[]> encode)
        {
            for (int i = 0; i < 256; i++) encode();
            const int runs = 10000;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < runs; i++) encode();
            return (GC.GetAllocatedBytesForCurrentThread() - start) / runs;
        }

        public static void Run()
        {
            Now.Frame f = new Now.Frame {
                sequence = uint.MaxValue, phase = 2, selected = 3, members = 15,
                participant = new Guid("00112233-4455-6677-8899-aabbccddeeff"),
                deaths = int.MaxValue, topologyCut = 0xabcdef01, history = 123,
                targetX = short.MaxValue, targetY = 1, cellX = 2, cellY = 3,
                part = 127, parts = 128
            };
            Check(f, true, true);
            for (short i = 0; i < 33; i++)
            {
                f.steps.Add(new Now.Step {
                    x = i, y = short.MaxValue, kind = (byte)(1 + i % 3),
                    reset = true, rewarded = true, spawnKind = 2, objectId = uint.MaxValue - (uint)i,
                    locationX = short.MinValue, locationY = -2, objectIndex = ushort.MaxValue,
                    positionX = -0.0f, positionY = float.Epsilon, positionZ = float.MinValue
                });
                if (i == 0 || i == 31) Check(f, true, true);
            }
            Check(f, false, false);
            f.steps.RemoveAt(32);
            foreach (float value in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                f.steps[31].positionZ = value;
                Check(f, false, false);
            }
            f.steps[31].positionZ = float.MaxValue;
            f.deaths = int.MinValue;
            f.cellX = short.MinValue;
            f.part = ushort.MaxValue;
            Check(f, false, false);
        }
    }
}
'@
# Compile the two encoders side by side in memory with the real packet reader.
$baseline = ($old -join "`n").Replace('GunSoulResetWire', 'BaselineWire')
$source = $current + "`n" + ($baseline -replace '(?m)^using .*;', '') +
    "`n" + ($slice -replace '(?m)^using .*;', '') + "`n" + $probe
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.GunSoulAllocationTest]::Run()
'PASS GunSoulResetWire'
