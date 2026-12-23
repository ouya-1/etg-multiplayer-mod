#requires -Version 7
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$path = 'EtgMultiplayerBashelliskDeathWire.cs'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$before = (git -C $root show "1639cf57:src/$path") -join "`n"
if ($LASTEXITCODE) { throw 'Cannot load baseline' }
$after = Get-Content (Resolve-EtgmSrc $root $path) -Raw
if ($after.Contains('BitConverter.GetBytes(')) { throw 'Temporary byte array remains' }

# Compile both implementations with identical isolated protocol stand-ins.
$fixture = @'
namespace EtgMultiplayer
{
    using System;
    static class WireProtocol
    {
        public const uint Magic = 0xFEDCBA98;
        public const int MaxInnerPayload = 1200;
    }
    static class BossChildrenWire
    {
        public static bool IsNewer(uint x, uint y) { return unchecked((int)(x-y)) > 0; }
    }
    static class CASE
    {
        static W.Frame Make(int count, bool material)
        {
            W.Frame f = new W.Frame { Sequence = uint.MaxValue, Enemy = ushort.MaxValue,
                Parts = new W.Part[count] };
            uint[] seeds = { 0x7FC01234, 0xFF800000, 0x7F800000, uint.MaxValue, 0x80000000, 0 };
            for (int i = 0; i < count; ++i)
            {
                W.Part p = new W.Part { Id = (ushort)(65535-i), Kind = (byte)(i%3),
                    Collection = uint.MaxValue, X = -10000, Y = 10000, Z = -0f, Angle = -90,
                    ScaleX = -2, ScaleY = float.Epsilon, SpriteScaleX = -3, SpriteScaleY = 4,
                    R = 15, G = 43, B = 78, A = 255 };
                if (p.Kind == W.KindParticle)
                {
                    p.Seed = seeds[(i/3)%seeds.Length]; p.Age = 10000;
                    p.AngleX = -1; p.AngleY = 2; p.ScaleZ = -3;
                }
                else
                {
                    p.Sprite = ushort.MaxValue; p.Height = -5;
                    p.HasPresentation = true; p.Flags = 63; p.Layer = 31; p.IgnoreTilt = true;
                    p.SortingLayer = i%2 == 0 ? int.MinValue : int.MaxValue;
                    p.SortingOrder = i%2 == 0 ? short.MinValue : short.MaxValue;
                    p.ClipLeft = -3; p.ClipBottom = -2; p.ClipRight = 3; p.ClipTop = 2;
                    if (material)
                    {
                        p.Material = new W.MaterialState { Queue = -1, SortingOrder = short.MinValue };
                        p.Material.Values[0] = float.MaxValue;
                    }
                }
                f.Parts[i] = p;
            }
            return f;
        }

        public static byte[][] Encode(int n, bool material, float x, bool ended)
        {
            W.Frame frame = Make(n, material);
            frame.Ended = ended;
            if (n > 0) frame.Parts[0].X = x;
            byte[][] first = W.Encode(frame, 255);
            if (first == null) return null;
            byte[][] second = W.Encode(frame, 255);
            if (first == second) throw new Exception("shared frame");
            for (int i = 0; i < first.Length; ++i)
            {
                if (!W.Valid(first[i], 255)) throw new Exception(W.LastRejection);
                for (int j = 0; j < first.Length; ++j)
                    if (first[i] == second[j] || (i != j && first[i] == first[j]))
                        throw new Exception("shared packet");
                second[i][0] ^= 255;
                if (first[i][0] == second[i][0]) throw new Exception("alias");
            }
            return first;
        }

        public static long Measure()
        {
            W.Frame f = Make(14, false);
            for (int i = 0; i < 2000; ++i) W.Encode(f, 255);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; ++i)
                if (W.Encode(f, 255).Length != 1) throw new Exception("expected single packet");
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
    }
}
'@
$checks = @'
namespace EtgMultiplayer
{
    using System;
    public static class BashelliskChecks
    {
        static void Check(int n, bool material, float x, bool ended, bool valid)
        {
            byte[][] a = OldCase.Encode(n, material, x, ended);
            byte[][] b = NewCase.Encode(n, material, x, ended);
            if ((a != null) != valid || (b != null) != valid) throw new Exception("admission");
            if (!valid) return;
            if (a.Length != b.Length) throw new Exception("chunks");
            for (int i = 0; i < a.Length; ++i)
            {
                if (a[i].Length != b[i].Length) throw new Exception("length");
                for (int j = 0; j < a[i].Length; ++j)
                    if (a[i][j] != b[i][j]) throw new Exception("chunk " + i + " byte " + j);
            }
        }
        public static void Run()
        {
            foreach (bool m in new bool[] {false, true})
            {
                foreach (int n in new int[] {0,1,4,5,14,15,255,256})
                    Check(n, m, -0f, false, n <= 255);
                foreach (float x in new float[] {0f,-10000f,10000f,-float.Epsilon})
                    Check(3, m, x, false, true);
                foreach (float x in new float[] {float.NaN,float.PositiveInfinity,float.NegativeInfinity,
                    float.MinValue,float.MaxValue,10001f,-10001f})
                    Check(3, m, x, false, false);
            }
            Check(0, false, 0, true, true);
            Check(1, false, 0, true, false);
            long oldBytes = OldCase.Measure(), newBytes = NewCase.Measure();
            Console.WriteLine("14 parts B/packet: {0} -> {1}", oldBytes/10000m, newBytes/10000m);
            if (newBytes >= oldBytes) throw new Exception("allocation regression");
        }
    }
}
'@
$old = $before.Replace('BashelliskDeathWire','OldWire')
$current = $after.Substring($after.IndexOf('namespace EtgMultiplayer'))
$oldCase = $fixture.Replace('CASE','OldCase').Replace('W.', 'OldWire.')
$newCase = $fixture.Substring($fixture.IndexOf('    static class CASE'))
$newCase = 'namespace EtgMultiplayer { using System; ' + $newCase.Replace('CASE','NewCase').Replace('W.', 'BashelliskDeathWire.')
Add-Type -TypeDefinition ($old + $current + $oldCase + $newCase + $checks) -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.BashelliskChecks]::Run()
'PASS'
