function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'EtgMultiplayerNpcDoctorWire.cs'
$old = (git -C $root show "56b4fe47:src/$file") -join "`n"
if ($LASTEXITCODE) { throw 'Missing baseline' }
$new = Get-Content -Raw (Resolve-EtgmSrc $root $file)
if ($new.Contains('BitConverter.GetBytes(')) { throw 'Temporary arrays remain' }

# Compile identical probes next to each internal implementation. Both use a
# non-symmetric test magic so the fixture depends only on this source file.
$probe = @'
internal static class WireProtocol { internal const uint Magic = 0xA12345F6u; }
public static class Probe
{
    static float[] values = { 0f, BitConverter.Int32BitsToSingle(int.MinValue),
        -1.25f, float.MinValue, float.MaxValue, float.Epsilon, float.NaN,
        BitConverter.Int32BitsToSingle(0x7fc12345), float.PositiveInfinity, float.NegativeInfinity };
    static float F(int i) { return values[i % values.Length]; }

    static NpcDoctorFrame Frame(int n, int count)
    {
        NpcDoctorFrame f = new NpcDoctorFrame {
            Slot = (byte)(n % 4), Phase = (NpcDoctorPhase)(n % 3),
            Sequence = n == 0 ? 0u : uint.MaxValue, X = F(n), Y = F(n+1),
            GreetIdle = (ushort)(n * 257), SmashIdle = ushort.MaxValue,
            Visuals = new NpcDoctorVisual[count] };
        for (int i = 0; i < count; ++i)
        {
            int j = i+n;
            f.Visuals[i] = new NpcDoctorVisual {
                Sprite = i == 0 ? int.MinValue : int.MaxValue, Flags = (byte)(255-i),
                X = F(j), Y = F(j+1), Z = F(j+2), Height = F(j+3),
                ScaleX = F(j+4), ScaleY = F(j+5) };
        }
        return f;
    }

    public static byte[] Packet(int n, int count)
    {
        NpcDoctorFrame f = Frame(n, count);
        byte[] a = NpcDoctorWire.Write(f, 255, n%2 != 0);
        byte[] b = NpcDoctorWire.Write(f, 255, n%2 != 0);
        b[0] ^= 255;
        if (a[0] == b[0] || a.Length != 169) throw new Exception("Ownership or size");
        return a;
    }

    public static string Overflow()
    {
        try { Packet(0, 6); }
        catch (ArgumentException e) { return e.GetType().Name + ":" + e.ParamName; }
        throw new Exception("Accepted six visuals");
    }

    public static void Lengths()
    {
        byte[] a = NpcDoctorWire.Write(new NpcDoctorFrame { Sequence = 1 }, 255);
        if (!NpcDoctorWire.Valid(a, 255) || NpcDoctorWire.ValidRange(a, 0, 168, 255)
            || NpcDoctorWire.ValidRange(a, 0, 170, 255)) throw new Exception("Length");
    }

    public static long Measure(int iterations)
    {
        NpcDoctorFrame f = Frame(3, 5);
        byte[] last = null;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; ++i) last = NpcDoctorWire.Write(f, 255);
        long delta = GC.GetAllocatedBytesForCurrentThread() - start;
        GC.KeepAlive(last);
        return delta;
    }
}
'@
function Compile($name, $source) {
    $code = $source.Replace('namespace EtgMultiplayer', "namespace $name")
    $code += "`nnamespace $name {`n$probe`n}"
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
}
Compile DoctorBefore $old
Compile DoctorAfter $new
foreach ($count in 0..5) {
    foreach ($n in 0..9) {
        $a = [DoctorBefore.Probe]::Packet($n, $count)
        $b = [DoctorAfter.Probe]::Packet($n, $count)
        if (![Collections.StructuralComparisons]::StructuralEqualityComparer.Equals($a, $b)) {
            throw "Mismatch: case $n visuals $count"
        }
    }
}
if ([DoctorBefore.Probe]::Overflow() -cne [DoctorAfter.Probe]::Overflow()) { throw 'Overflow mismatch' }
[DoctorBefore.Probe]::Lengths()
[DoctorAfter.Probe]::Lengths()
$null = [DoctorBefore.Probe]::Measure(2000)
$null = [DoctorAfter.Probe]::Measure(2000)
$iterations = 20000
$before = [DoctorBefore.Probe]::Measure($iterations) / $iterations
$after = [DoctorAfter.Probe]::Measure($iterations) / $iterations
if ($after -ge $before) { throw 'No allocation reduction' }
"PASS: 60 packets, 5-visual allocations $before -> $after B/packet"
