function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../../..'
$file = 'EtgMultiplayerDrillRoomWire.cs'
$old = (git -C $root show "1639cf57:src/$file") -join "`n"
if ($LASTEXITCODE) { throw 'Cannot read baseline' }
$new = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Join-Path $root 'src') $file)
if ($new.Contains('BitConverter.GetBytes(')) { throw 'Temporary arrays remain' }

# Compile both versions with a common event definition and a fixed test magic.
$marker = 'public static class DrillRoomWire'
if ($old.Substring($old.IndexOf('namespace'), $old.IndexOf($marker) - $old.IndexOf('namespace')).Trim() -cne
    $new.Substring($new.IndexOf('namespace'), $new.IndexOf($marker) - $new.IndexOf('namespace')).Replace("`r",'').Trim()) {
    throw 'Event definitions changed'
}
$reference = 'namespace EtgMultiplayer { ' + $old.Substring($old.IndexOf($marker)).Replace($marker, 'public static class OriginalWire')
$fixture = @'
namespace EtgMultiplayer
{
    static class WireProtocol { public const uint Magic = 0x89abcdef; }

    public static class DrillFixture
    {
        const byte Rev = 255;
        static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception(what);
        }

        static void Equal(byte[] a, byte[] b)
        {
            Check(a.Length == b.Length, "packet length");
            for (int i = 0; i < a.Length; ++i)
                Check(a[i] == b[i], "byte " + i);
        }

        static void Verify(DrillRoomEvent e, bool ack, bool valid)
        {
            byte[] a = ack ? OriginalWire.BuildAcknowledgement(e.Sequence, Rev) : OriginalWire.Build(e, Rev);
            byte[] b = ack ? DrillRoomWire.BuildAcknowledgement(e.Sequence, Rev) : DrillRoomWire.Build(e, Rev);
            byte[] c = ack ? DrillRoomWire.BuildAcknowledgement(e.Sequence, Rev) : DrillRoomWire.Build(e, Rev);
            Equal(a, b);
            c[0] ^= 1;
            Equal(a, b);
            int n = ack ? 12 : 80;
            Check(n == b.Length, "size");
            Check(OriginalWire.Valid(a, Rev) == valid && DrillRoomWire.Valid(b, Rev) == valid, "validity");
            byte[] slice = new byte[n + 2];
            Array.Copy(b, 0, slice, 2, n);
            foreach (int offset in new int[] { -1, 2, 3, int.MaxValue })
                foreach (int length in new int[] { -1, n - 1, n, n + 1, int.MaxValue })
                {
                    bool expect = valid && offset == 2 && length == n;
                    Check(OriginalWire.Valid(slice, offset, length, Rev) == expect &&
                          DrillRoomWire.Valid(slice, offset, length, Rev) == expect, "slice");
                }
        }

        static long Measure(Func<byte[]> build)
        {
            for (int i = 0; i < 2048; ++i) build();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; ++i) GC.KeepAlive(build());
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }

        static void Report(string name, Func<byte[]> before, Func<byte[]> after)
        {
            long a = Measure(before), b = Measure(after);
            Console.WriteLine("{0}: {1} -> {2} B/packet", name, a / 10000.0, b / 10000.0);
            Check(a > b, "allocation reduction");
        }

        public static void Run()
        {
            DrillRoomEvent e = new DrillRoomEvent {
                Operation = DrillRoomOperation.Duplicate, Sequence = uint.MaxValue,
                SourceX = 32767, SourceY = 2, TargetX = 3, TargetY = 4,
                Width = 1024, Height = 1024, ChestId = int.MaxValue, Slot = 3,
                Participant = new Guid("00112233-4455-6677-8899-aabbccddeeff"),
                ChestX = -1f, ChestY = 2f, ChestZ = 3f, PlayerX = 4f, PlayerY = 5f
            };
            Verify(e, true, true);
            Verify(e, false, true);
            Report("Build", () => OriginalWire.Build(e, Rev), () => DrillRoomWire.Build(e, Rev));
            Report("Ack", () => OriginalWire.BuildAcknowledgement(e.Sequence, Rev),
                () => DrillRoomWire.BuildAcknowledgement(e.Sequence, Rev));
            e.Width++;
            Verify(e, false, false);
            e.Width--;
            e.SourceX++;
            Verify(e, false, false);
            e.Sequence = 0;
            Verify(e, true, true);
            e.SourceX = int.MinValue;
            e.TargetY = -1;
            float[] values = { 0f, BitConverter.ToSingle(BitConverter.GetBytes(0x80000000u), 0),
                float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MinValue,
                float.MaxValue, float.Epsilon, BitConverter.ToSingle(BitConverter.GetBytes(0xffc12345u), 0) };
            for (int i = 0; i < values.Length; ++i)
            {
                e.ChestX = values[i];
                e.ChestY = values[(i+1)%values.Length];
                e.ChestZ = values[(i+2)%values.Length];
                e.PlayerX = values[(i+3)%values.Length];
                e.PlayerY = values[(i+4)%values.Length];
                Verify(e, false, false);
            }
        }
    }
}
'@
Add-Type -TypeDefinition ($new + "`n" + $reference + "`n" + $fixture) -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.DrillFixture]::Run()
