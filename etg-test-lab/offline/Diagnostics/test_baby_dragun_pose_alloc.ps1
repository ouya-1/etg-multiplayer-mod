#requires -Version 7
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$path = 'EtgMultiplayerBabyDragunWire.cs'
$old = git -C $root show "6f9e0926:src/$path"
if ($LASTEXITCODE) { throw 'Missing 6f9e0926 baseline' }
$old = $old -join "`n"
$new = Get-Content -Raw (Resolve-EtgmSrc $root $path)
# Compile both encoders with the same part definition and protocol constants.
$oldClass = $old.Substring($old.IndexOf('public static class BabyDragunWire'))
$oldClass = $oldClass.Substring(0, $oldClass.IndexOf('public struct BabyDragunPart')).Replace('BabyDragunWire','Before')
$code = $new + "`nnamespace EtgMultiplayer {`n" + $oldClass + @'
static class WireProtocol {
    public const uint Magic = 0x4D475445;
    public const byte Revision = 255;
}
public static class PoseCheck {
    static BabyDragunPart[] parts = new BabyDragunPart[21];

    static byte[] Encode(bool baseline, int count) {
        return baseline ? Before.BuildPose(1, 0xFFFFFFFF, 3, parts, count, 3, 255)
                        : BabyDragunWire.BuildPose(1, 0xFFFFFFFF, 3, parts, count, 3, 255);
    }

    static void Compare(int count, bool valid) {
        byte[] a = Encode(true, count), b = Encode(false, count);
        if (a == null || b == null || a.Length != b.Length ||
            BabyDragunWire.Valid(b, 255) != valid) throw new Exception("Validation: " + count);
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) throw new Exception("Mismatch count=" + count + " byte=" + i);
    }

    static long Measure(bool baseline, int count) {
        for (int i = 0; i < 512; i++) Encode(baseline, count);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4096; i++) GC.KeepAlive(Encode(baseline, count));
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    public static void Run() {
        for (int i = 0; i < parts.Length; i++) {
            parts[i] = new BabyDragunPart {
                Index = (byte)i, Flags = (byte)(i & 7), SpriteId = (ushort)(65535 - i * 257),
                X = i + 0.25f, Y = -i - 0.75f, Z = -0.0f, Angle = float.MaxValue,
                ScaleX = float.Epsilon, ScaleY = float.MinValue, HeightOffGround = i * 2.5f
            };
            Compare(i + 1, true);
        }
        foreach (int n in new int[] { 0, 22 })
            if (Encode(true, n) != null || Encode(false, n) != null) throw new Exception("Count");
        foreach (int n in new int[] { 1, 11, 21 }) {
            long a = Measure(true, n), b = Measure(false, n);
            Console.WriteLine("{0} parts: {1} -> {2} B/packet ({3:P1} less)", n, a/4096, b/4096, 1.0-(double)b/a);
            if (a <= 0 || b * 100 > a * 95) throw new Exception("Below 5% reduction");
        }
        parts[0].X = float.NaN;
        parts[0].Y = float.PositiveInfinity;
        Compare(21, false);
    }
}
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[EtgMultiplayer.PoseCheck]::Run()
'PASS: Baby Dragun pose encoding'
