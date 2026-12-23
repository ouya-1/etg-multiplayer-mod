function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$path = 'EtgMultiplayerDoorLordSceneWire.cs'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$old = (git -C $root show "1639cf57:src/$path") -join "`n"
if ($LASTEXITCODE) { throw 'Missing baseline' }
$new = Get-Content (Resolve-EtgmSrc (Join-Path $root 'src') $path) -Raw
if ($new.Contains('BitConverter.GetBytes(')) { throw 'Temporary byte array' }

# Stand-ins for dependencies outside this isolated fixture.
$fixture = @'
namespace EtgMultiplayer
{
    internal static class WireProtocol { public const uint Magic = 0xabcdef01u; }
    internal struct PacketSlice
    {
        private readonly byte[] bytes;
        public PacketSlice(byte[] data) { bytes = data; }
        public int Length { get { return bytes == null ? 0 : bytes.Length; } }
        public byte this[int i] { get { return bytes[i]; } }
        public uint ReadUInt32(int i) { return BitConverter.ToUInt32(bytes, i); }
        public ushort ReadUInt16(int i) { return BitConverter.ToUInt16(bytes, i); }
        public int ReadInt32(int i) { return BitConverter.ToInt32(bytes, i); }
        public float ReadSingle(int i) { return BitConverter.ToSingle(bytes, i); }
    }

    public static class Probe
    {
        private static DoorLordSceneWire.Frame Sample(int i)
        {
            float[] v = { 0f, BitConverter.Int32BitsToSingle(int.MinValue), -4.25f,
                float.NaN, BitConverter.Int32BitsToSingle(0x7fc01234),
                float.PositiveInfinity, float.NegativeInfinity, float.MinValue,
                float.MaxValue, float.Epsilon };
            DoorLordSceneWire.Frame f = new DoorLordSceneWire.Frame();
            f.kind = i == 0 ? (byte)1 : (byte)5;
            f.flags = 127;
            f.enemy = i == 0 ? -1 : int.MinValue;
            f.ordinal = ushort.MaxValue;
            f.sequence = uint.MaxValue;
            f.doorX = v[i];
            f.doorY = v[(i+1)%v.Length];
            f.doorZ = v[(i+2)%v.Length];
            f.blockerX = v[(i+3)%v.Length];
            f.blockerY = v[(i+4)%v.Length];
            f.blockerZ = v[(i+5)%v.Length];
            f.eyeTime = v[(i+6)%v.Length];
            f.eyeClip = -1;
            f.blockerVariant = int.MaxValue;
            f.roomX = int.MinValue;
            f.roomY = -123456;
            return f;
        }

        public static byte[] Packet(int i) { return DoorLordSceneWire.Build(255, Sample(i)); }
        public static bool Accept(byte[] data)
        {
            DoorLordSceneWire.Frame f;
            return DoorLordSceneWire.TryRead(data, 255, out f);
        }

        public static long Measure(int count)
        {
            DoorLordSceneWire.Frame f = Sample(1);
            byte[] last = null;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < count; ++i)
                last = DoorLordSceneWire.Build(255, f);
            long delta = GC.GetAllocatedBytesForCurrentThread() - start;
            GC.KeepAlive(last);
            return delta;
        }
    }
}
'@
foreach ($name in 'Before','After') {
    $source = if ($name -eq 'Before') { $old } else { $new }
    Add-Type -TypeDefinition ($source + "`n" + $fixture).Replace('namespace EtgMultiplayer',"namespace $name") -CompilerOptions '/langversion:5','/optimize+'
}
foreach ($i in 0..9) {
    $a = [Before.Probe]::Packet($i)
    $b = [After.Probe]::Packet($i)
    if ($a.Length -ne 64 -or $b.Length -ne 64) { throw 'Packet size' }
    foreach ($j in 0..63) {
        if ($a[$j] -ne $b[$j]) { throw "Case $i offset $j" }
    }
    foreach ($len in 0,63,64,65) {
        $buf = [byte[]]::new($len)
        [Array]::Copy($b,$buf,[Math]::Min(64,$len))
        $ok = [Before.Probe]::Accept($buf)
        if ($ok -ne [After.Probe]::Accept($buf) -or $ok -ne ($len -eq 64 -and $i -ne 0)) { throw "Read $i length $len" }
    }
    $copy = [After.Probe]::Packet($i)
    $b[0] = $b[0] -bxor 255
    if ($copy[0] -ne $a[0]) { throw 'Aliased buffer' }
}
$n = 100000
$null = [Before.Probe]::Measure(10000)
$null = [After.Probe]::Measure(10000)
$before = [Before.Probe]::Measure($n) / $n
$after = [After.Probe]::Measure($n) / $n
if ($after -ge $before) { throw 'No allocation improvement' }
"PASS: $before -> $after bytes/packet ($n builds each)"
