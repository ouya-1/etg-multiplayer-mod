#Requires -Version 7
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'EtgMultiplayerBigShotgunWire.cs'
$old = (git -C $root show "273e062c:src/$file") -join [Environment]::NewLine
if ($LASTEXITCODE -ne 0) { throw 'Missing baseline 273e062c' }
$new = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root $file)
$slice = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerPacketSlice.cs')
$new += [Environment]::NewLine + $slice.Replace('using System;', '')
if ([regex]::Matches($old, 'BitConverter\.GetBytes').Count -ne 17 -or $new.Contains('BitConverter.GetBytes')) {
    throw 'Unexpected GetBytes count'
}
# Share the unchanged frame type, compiling both encoders in memory.
$old = $old.Substring($old.IndexOf('internal static class BigShotgunWire')).Replace('BigShotgunWire','BaselineWire')
$check = @'
namespace EtgMultiplayer
{
    internal static class WireProtocol { public const uint Magic = 0x4D475445; }

    public static class BigShotgunCheck
    {
        private static void Check(BigShotgunFrame f, bool valid)
        {
            byte[] a = BaselineWire.Build(f, 255);
            byte[] b = BigShotgunWire.Build(f, 255);
            if (a.Length != 88 || b.Length != 88) throw new Exception("size");
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) throw new Exception("byte " + i);
            if (BaselineWire.Valid(a, 255) != valid || BigShotgunWire.Valid(b, 255) != valid
                || BigShotgunWire.Valid(b, 0)) throw new Exception("validation");
            byte[] padded = new byte[94];
            Array.Copy(b, 0, padded, 3, 88);
            if (BigShotgunWire.ValidRange(padded, 3, 88, 255) != valid
                || BigShotgunWire.ValidRange(padded, 3, 87, 255)
                || BigShotgunWire.ValidRange(padded, 3, 89, 255)) throw new Exception("range");
            byte[] next = BigShotgunWire.Build(f, 255);
            next[0] ^= 255;
            if (b[0] != a[0]) throw new Exception("shared packet");
        }

        private static long Measure(Func<BigShotgunFrame, byte, byte[]> build, BigShotgunFrame f, int n)
        {
            for (int i = 0; i < 2000; i++) build(f, 255);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < n; i++) build(f, 255);
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }

        public static string Run()
        {
            var f = new BigShotgunFrame {
                Slot = 3, End = true, Id = uint.MaxValue, Sequence = 0x80000000,
                Floor = 65535, SpriteId = int.MaxValue, Layer = 31,
                Enemy = new Guid("00112233-4455-6677-8899-aabbccddeeff"),
                X = float.MinValue, Y = float.MaxValue, Z = float.Epsilon,
                Rotation = BitConverter.Int32BitsToSingle(int.MinValue),
                ScaleX = -1, ScaleY = 2, ScaleZ = -3, OffsetX = 4.5f,
                OffsetY = -5.5f, OffsetZ = 6.5f, Height = -7.5f
            };
            Check(f, true);
            f.End = false; f.Slot = 0; f.Floor = f.Layer = f.SpriteId = 0;
            Check(f, true);
            f.Slot = 4; Check(f, false); f.Slot = 0;
            f.Id = 0; Check(f, false); f.Id = 1;
            f.Sequence = 0; Check(f, false); f.Sequence = 1;
            f.Floor = int.MinValue; Check(f, false);
            f.Floor = 65536; Check(f, false); f.Floor = 0;
            f.Layer = -1; Check(f, false);
            f.Layer = 32; Check(f, false); f.Layer = 0;
            f.SpriteId = -1; Check(f, false); f.SpriteId = 0;
            f.Height = BitConverter.Int32BitsToSingle(0x7fc12345); Check(f, false);
            f.Height = float.NegativeInfinity; Check(f, false);
            f.Height = float.PositiveInfinity; Check(f, false); f.Height = 0;
            Guid enemy = f.Enemy; f.Enemy = Guid.Empty; Check(f, false); f.Enemy = enemy;
            Check(f, true);
            const int n = 100000;
            long before = Measure(BaselineWire.Build, f, n);
            long after = Measure(BigShotgunWire.Build, f, n);
            if (after >= before) throw new Exception("no allocation reduction");
            return string.Format("PASS n={0}: {1} -> {2} bytes ({3} -> {4} B/build)",
                n, before, after, before / (double)n, after / (double)n);
        }
    }
}
'@
Add-Type -TypeDefinition "$new`nnamespace EtgMultiplayer {`n$old`n$check" -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.BigShotgunCheck]::Run()
