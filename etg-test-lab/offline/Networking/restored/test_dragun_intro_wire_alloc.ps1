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
$file = 'EtgMultiplayerDragunIntroWire.cs'
$old = git -C $root show "a8f2adfe:src/$file"
if ($LASTEXITCODE) { throw 'Missing baseline' }
$new = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $root 'src') $file)
if ($new.Contains('BitConverter.GetBytes(')) { throw 'Temporary byte arrays' }

# Identical standalone dependencies. No assembler calls in this encode-only test.
$fixture = @"
namespace EtgMultiplayer
{
    internal static class WireProtocol
    {
        public const uint Magic = 0x89abcdef;
        public const int MaxInnerPayload = 1200;
    }
    internal static class BossChildrenWire
    {
        public static bool IsNewer(uint a, uint b) { throw new NotSupportedException(); }
    }
    public static class Probe
    {
        public static byte[][] Encode(int count, byte kind, float x, int mode)
        {
            var parts = new DragunIntroWire.Part[count];
            for (int i = 0; i < count; ++i)
                parts[i] = new DragunIntroWire.Part {
                    Id = (ushort)(65535 - i), Kind = kind, Collection = uint.MaxValue,
                    Flags = 31, Layer = 31, R = 1, G = 2, B = 3, A = 255,
                    X = x, Y = -10000, Z = 10000, Angle = 1,
                    Sprite = (ushort)(kind == 0 ? 65535 : 0),
                    ScaleX = kind == 2 ? 0 : 2, ScaleY = kind >= 2 ? 0 : -3,
                    SpriteScaleX = kind == 0 ? -4 : 0, SpriteScaleY = kind == 0 ? 5 : 0,
                    Height = kind == 0 ? -6 : 0, Age = 7, Seed = 0xffc12345u,
                    AngleX = -8, AngleY = 9, ScaleZ = -10
                };
            if (mode == 1) parts[count-1].Id = parts[0].Id;
            if (mode == 2) parts[0] = null;
            var frame = new DragunIntroWire.Frame {
                Sequence = mode == 3 ? 0u : uint.MaxValue, Enemy = ushort.MaxValue,
                Parts = parts, Ended = mode == 4
            };
            var result = DragunIntroWire.Encode(frame, 255);
            if (result != null) {
                var again = DragunIntroWire.Encode(frame, 255);
                result[0][0] ^= 1;
                if (again[0][0] == result[0][0] || (result.Length > 1 && result[1][0] == result[0][0]))
                    throw new Exception("Shared packet");
                result[0][0] ^= 1;
                if (DragunIntroWire.ValidRange(result[0], 0, result[0].Length - 1, 255)
                    || DragunIntroWire.ValidRange(result[0], 0, result[0].Length + 1, 255))
                    throw new Exception("Invalid length accepted");
            }
            return result;
        }

        public static double Measure(byte kind)
        {
            var parts = new DragunIntroWire.Part[17];
            for (ushort i = 0; i < parts.Length; ++i)
                parts[i] = new DragunIntroWire.Part { Id = i, Kind = kind, Collection = 1 };
            var frame = new DragunIntroWire.Frame { Sequence = 1, Parts = parts };
            for (int i = 0; i < 500; ++i) DragunIntroWire.Encode(frame, 255);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 5000; ++i)
                if (DragunIntroWire.Encode(frame, 255).Length != 1) throw new Exception();
            return (GC.GetAllocatedBytesForCurrentThread() - start) / 5000.0;
        }
    }
}
"@
function Compile($source, $name) {
    $code = ($source + [Environment]::NewLine + $fixture).Replace('namespace EtgMultiplayer', "namespace $name")
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
}
Compile ($old -join [Environment]::NewLine) BeforeIntro
Compile $new AfterIntro

function Compare-Frame([int]$count, [byte]$kind, [float]$x, [bool]$valid, [int]$mode = 0) {
    $a = [BeforeIntro.Probe]::Encode($count,$kind,$x,$mode)
    $b = [AfterIntro.Probe]::Encode($count,$kind,$x,$mode)
    if (($null -ne $a) -ne $valid -or ($null -ne $b) -ne $valid) { throw "Admission $count/$kind/$x/$mode" }
    if (!$valid) { return }
    if ($a.Length -ne $b.Length) { throw 'Chunk count' }
    for ($i = 0; $i -lt $a.Length; ++$i) {
        if ([Convert]::ToBase64String($a[$i]) -cne [Convert]::ToBase64String($b[$i])) { throw "Chunk $i mismatch" }
    }
}
foreach ($n in 0,1,16,17,18,255,256) {
    foreach ($kind in 0..4) { Compare-Frame $n $kind -12.5 ($n -le 255) }
}
foreach ($x in 0,([BitConverter]::Int32BitsToSingle([int]::MinValue)),10000,-10000,[float]::Epsilon) {
    Compare-Frame 1 0 $x $true
}
foreach ($x in 10001,-10001,[float]::MinValue,[float]::MaxValue,[float]::NaN,[float]::PositiveInfinity,[float]::NegativeInfinity) {
    Compare-Frame 1 1 $x $false
}
foreach ($mode in 1..4) { Compare-Frame 18 0 0 $false $mode }
Compare-Frame 0 0 0 $true 4
# Rejected floats cannot be observed through Encode. Check raw writer bits too.
$writer = [AfterIntro.DragunIntroWire].GetMethod('PutFloat',[Reflection.BindingFlags]'Static,NonPublic')
foreach ($bits in 0,[int]::MinValue,0x7fc12345,0xffc12345,0x7f800000,0xff800000) {
    $v = [BitConverter]::Int32BitsToSingle($bits)
    $buf = [byte[]](1,0,0,0,0,2)
    $writer.Invoke($null,@($buf,1,$v))
    if ($buf[0] -ne 1 -or $buf[5] -ne 2 -or [BitConverter]::ToInt32($buf,1) -ne $bits) { throw 'Float bits' }
}
foreach ($kind in 0,1) {
    $before = [BeforeIntro.Probe]::Measure($kind)
    $after = [AfterIntro.Probe]::Measure($kind)
    if ($after -ge $before) { throw 'No savings' }
    "PASS kind=$kind 17 parts, 1 packet/call: $before -> $after B/call"
}
