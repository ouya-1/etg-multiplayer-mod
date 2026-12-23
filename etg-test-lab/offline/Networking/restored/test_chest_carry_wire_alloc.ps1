function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'EtgMultiplayerChestCarryWire.cs'
$old = (git -C $root show "a8f2adfe:src/$file") -join "`n"
if ($LASTEXITCODE) { throw 'Cannot load baseline' }
$new = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Join-Path $root 'src') $file)
if ($new.Contains('BitConverter.GetBytes(')) { throw 'Allocating writer remains' }

# Same isolated protocol fixtures for both snapshots.
$fixture = @'
namespace EtgMultiplayer
{
    internal static class WireProtocol
    {
        public const uint Magic = 0xF2345678;
        public const byte Revision = 255;
    }

    internal struct PacketSlice
    {
        readonly byte[] bytes;
        public PacketSlice(byte[] b) { bytes = b; }
        public int Length { get { return bytes == null ? 0 : bytes.Length; } }
        public byte this[int i] { get { return bytes[i]; } }
        public uint ReadUInt32(int i) { return BitConverter.ToUInt32(bytes, i); }
        public int ReadInt32(int i) { return BitConverter.ToInt32(bytes, i); }
        public ushort ReadUInt16(int i) { return BitConverter.ToUInt16(bytes, i); }
        public float ReadSingle(int i) { return BitConverter.ToSingle(bytes, i); }
    }
}
'@
$test = @'
namespace EtgMultiplayer
{
    using A = OriginalCarryWire;
    using B = ChestCarryWire;

    public static class CarryAllocationCheck
    {
        static void Equal(byte[] expected, byte[] actual)
        {
            if (expected == null && actual == null) return;
            if (expected == null || actual == null || expected.Length != actual.Length)
                throw new Exception("Packet shape mismatch");
            for (int i = 0; i < actual.Length; ++i)
                if (expected[i] != actual[i]) throw new Exception("Mismatch at " + i);
        }

        static long Measure(Func<byte[]> build)
        {
            const int loops = 10000;
            for (int i = 0; i < 2000; i++) GC.KeepAlive(build());
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < loops; i++) GC.KeepAlive(build());
            long total = GC.GetAllocatedBytesForCurrentThread() - start;
            if (total % loops != 0) throw new Exception("Unstable allocation: " + total);
            return total / loops;
        }

        static void Check(string name, int count, Func<byte[]> before, Func<byte[]> after,
                          Func<byte[], bool> validate, bool valid)
        {
            byte[] baseline = before(), first = after();
            Equal(baseline, first);
            if (first == null) return;
            byte[] second = after();
            Equal(baseline, first);
            Equal(baseline, second);
            first[0] ^= 255;
            Equal(baseline, second);
            if (validate(second) != valid) throw new Exception(name + " validity " + count);
            foreach (int delta in new int[] { -1, 1 })
            {
                byte[] resized = (byte[])second.Clone();
                Array.Resize(ref resized, second.Length + delta);
                if (validate(resized)) throw new Exception(name + " length");
            }
            if (valid && (count == 1 || count == 4))
            {
                long oldBytes = Measure(before), newBytes = Measure(after);
                Console.WriteLine("{0}[{1}] {2} -> {3} B/packet", name, count, oldBytes, newBytes);
                if (newBytes >= oldBytes) throw new Exception("No allocation reduction");
            }
        }

        public static void Run()
        {
            float[] values = { 0f, BitConverter.Int32BitsToSingle(int.MinValue), float.NaN,
                BitConverter.Int32BitsToSingle(0x7FC12345), float.PositiveInfinity,
                float.NegativeInfinity, float.MaxValue, float.MinValue, -1.25f, float.Epsilon };
            for (int sample = -1; sample < values.Length; ++sample)
            for (int n = -1; n <= 5; ++n)
            {
                bool normal = sample < 0;
                uint token = normal ? uint.MaxValue : (uint)sample;
                var a = n < 0 ? null : new List<A.Record>();
                var b = n < 0 ? null : new List<B.Record>();
                var ar = n < 0 ? null : new List<A.RemoveRecord>();
                var br = n < 0 ? null : new List<B.RemoveRecord>();
                for (int i = 0; i < n; ++i)
                {
                    float x = normal ? -4096 + i : values[(sample+i) % values.Length];
                    float y = normal ? 4096 - i : values[(sample+i+1) % values.Length];
                    int id = normal ? 0 : (i % 2 == 0 ? int.MinValue : int.MaxValue);
                    int floor = normal ? 0 : ~id;
                    ushort ordinal = normal ? (ushort)i : ushort.MaxValue;
                    sbyte q = normal ? (sbyte)i : sbyte.MinValue;
                    a.Add(new A.Record { x=x, y=y, sourceId=id, sourceFloor=floor, quality=q, flags=255, pad=255 });
                    b.Add(new B.Record { x=x, y=y, sourceId=id, sourceFloor=floor, quality=q, flags=255, pad=255 });
                    ar.Add(new A.RemoveRecord { x=x, y=y, ordinal=ordinal, floor=floor, quality=q, flags=255, pad=255 });
                    br.Add(new B.RemoveRecord { x=x, y=y, ordinal=ordinal, floor=floor, quality=q, flags=255, pad=255 });
                }
                bool valid = normal && n >= 1 && n <= 4;
                Check("Carry", n, () => A.BuildCarry(token,3,a), () => B.BuildCarry(token,3,b),
                      B.ValidateCarry, valid);
                Check("Ack", n, () => A.BuildAck(token,1,255,a), () => B.BuildAck(token,1,255,b),
                      B.ValidateCarryAck, valid);
                Check("Remove", n, () => A.BuildRemove(token,ar,3), () => B.BuildRemove(token,br,3),
                      B.ValidateCarryRemove, valid);
            }
        }
    }
}
'@
$baseline = $old.Substring($old.IndexOf('namespace EtgMultiplayer')).Replace('ChestCarryWire','OriginalCarryWire')
Add-Type -TypeDefinition ($new, $baseline, $fixture, $test -join "`n") -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.CarryAllocationCheck]::Run()
'PASS'
