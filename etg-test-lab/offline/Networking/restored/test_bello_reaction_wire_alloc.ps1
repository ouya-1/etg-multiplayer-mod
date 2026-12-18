function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'EtgMultiplayerBelloReactionWire.cs'
$before = (git -C $root show "a8f2adfe:src/$file") -join "`n"
if ($LASTEXITCODE) { throw 'Cannot load baseline' }
$after = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root $file)
if ($after.Contains('BitConverter.GetBytes(')) { throw 'Temporary scalar arrays remain' }

# Same stand-in magic on both sides. Prepare all inputs outside the measured loop.
$fixture = @'
namespace EtgMultiplayer
{
    static class WireProtocol { public const uint Magic = 0x89ABCDEF; }

    static class Fixture
    {
        static BelloFiringFact firing;
        static BelloStealFailedFact steal;
        static BelloReactionFrame frame;

        public static void Setup(uint seq, int shop, float facing, string clip, int count)
        {
            firing = new BelloFiringFact { Slot = 3, Sequence = seq, Shop = shop, IsFiring = shop != 0 };
            steal = new BelloStealFailedFact { Slot = 1, Sequence = seq, Shop = shop };
            frame = new BelloReactionFrame {
                Shop = shop, Sequence = seq, Facing = facing, Clip = clip,
                AnimationFrame = ushort.MaxValue, HitCount = 255, FsmEnabled = true,
                PreventTeleport = true, State = BelloShopState.RefuseService,
                Prices = count < 0 ? null : new BelloPrice[count]
            };
            for (int i = 0; i < count; i++)
                frame.Prices[i] = new BelloPrice {
                    Index = (byte)i, Locked = i % 2 == 0,
                    Current = i % 2 == 0 ? int.MinValue : int.MaxValue,
                    Override = i % 3 == 0 ? (int?)-1 : null
                };
        }

        public static byte[] Write(int kind)
        {
            if (kind == 0) return BelloReactionWire.WriteFiring(firing, 255);
            if (kind == 1) return BelloReactionWire.WriteStealFailed(steal, 255);
            return BelloReactionWire.WriteReaction(frame, 255);
        }

        public static bool Read(byte[] p)
        {
            BelloReactionFrame result;
            return BelloReactionWire.TryReadReaction(p, 255, out result);
        }
    }
}
'@
$check = @'
using System;
using Old = Baseline.EtgMultiplayer.Fixture;
using Now = Working.EtgMultiplayer.Fixture;

public static class BelloAllocationTest
{
    static void Equal(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) throw new Exception("Length mismatch");
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) throw new Exception("Byte mismatch at " + i);
    }

    static void Setup(uint seq, int shop, float facing, string clip, int count)
    {
        Old.Setup(seq, shop, facing, clip, count);
        Now.Setup(seq, shop, facing, clip, count);
        for (int kind = 0; kind < 3; kind++)
        {
            byte[] expected = Old.Write(kind), a = Now.Write(kind), b = Now.Write(kind);
            Equal(expected, a);
            a[0] ^= 255;
            Equal(expected, b);
            Equal(expected, Now.Write(kind));
        }
    }

    static long Bytes(Func<int,byte[]> write, int kind)
    {
        for (int i = 0; i < 2000; i++) write(kind);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) write(kind);
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    public static void Run()
    {
        string max = new string('x', 96);
        foreach (float f in new float[] { 0f, BitConverter.Int32BitsToSingle(int.MinValue),
            float.NaN, BitConverter.Int32BitsToSingle(0x7FC12345), float.NegativeInfinity,
            float.PositiveInfinity, float.MaxValue, float.MinValue, float.Epsilon, -1.25f })
        {
            Setup(0, int.MinValue, f, null, -1);
            Setup(1, 0, f, "", 0);
            Setup(uint.MaxValue, -1, f, new string('x', 95) + "\u4e2d", 65);
            Setup(uint.MaxValue, int.MaxValue, f, max + "x", 64);
        }
        Setup(uint.MaxValue, int.MaxValue, 1f, max, 64);
        byte[] packet = Now.Write(2);
        if (packet.Length != 764 || !Old.Read(packet) || !Now.Read(packet))
            throw new Exception("Invalid maximum packet");
        foreach (int size in new int[] { 0, 27, 763, 765 })
        {
            byte[] bad = (byte[])packet.Clone();
            Array.Resize(ref bad, size);
            if (Old.Read(bad) || Now.Read(bad)) throw new Exception("Invalid length accepted");
        }
        foreach (int pos in new int[] { 19, 22 })
        {
            byte[] bad = (byte[])packet.Clone();
            bad[pos]++;
            if (Old.Read(bad) || Now.Read(bad)) throw new Exception("Overflow accepted");
        }
        string[] names = { "Firing", "StealFailed", "Reaction(max)", "Reaction(empty)" };
        for (int i = 0; i < names.Length; i++)
        {
            if (i == 3) Setup(1, 1, 0f, "", 0);
            long oldBytes = Bytes(Old.Write, i), newBytes = Bytes(Now.Write, i);
            Console.WriteLine("{0}: {1} -> {2} B/packet", names[i], oldBytes / 10000m, newBytes / 10000m);
            if (newBytes >= oldBytes) throw new Exception("No allocation reduction");
        }
    }
}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
$check
namespace Baseline {
$before
$fixture
}
namespace Working {
$after
$fixture
}
"@
[BelloAllocationTest]::Run()
'PASS'
