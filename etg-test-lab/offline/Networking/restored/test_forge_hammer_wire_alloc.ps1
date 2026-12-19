function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '../../../..')
try {
    $path = 'EtgMultiplayerForgeHammerWire.cs'
    $before = (git show "1639cf57:src/$path") -join "`n"
    if ($LASTEXITCODE) { throw 'Missing baseline' }
    $after = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $PSScriptRoot '../../../../src') $path)
    if ($after.Contains('BitConverter.GetBytes(')) { throw 'Temporary byte arrays remain' }
} finally { Pop-Location }

# Same non-symmetric sentinel in both isolated namespaces.
function Fixture($source, $name) {
    $body = $source.Substring($source.IndexOf('namespace EtgMultiplayer'))
    $body.Replace('namespace EtgMultiplayer', "namespace $name") +
        " namespace $name { internal static class WireProtocol { internal const uint Magic = 0x89abcdefU; } }"
}

$runner = @'
public static class ForgeWireCheck
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }

    static void Equal(byte[] a, byte[] b)
    {
        Check(a.Length == b.Length, "length");
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) throw new Exception("byte " + i);
    }

    static void Read(byte[] p, bool expected)
    {
        Old.ForgeHammerFrame a;
        New.ForgeHammerFrame b;
        Check(Old.ForgeHammerWire.TryRead(p, 255, out a) == expected, "baseline read");
        Check(New.ForgeHammerWire.TryRead(p, 255, out b) == expected, "current read");
        if (expected)
        {
            Equal(p, Old.ForgeHammerWire.Encode(a, 255));
            Equal(p, New.ForgeHammerWire.Encode(b, 255));
        }
    }

    static long Measure(Func<byte[]> encode)
    {
        const int count = 10000;
        for (int i = 0; i < 500; i++) encode();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < count; i++) encode();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes % count == 0, "unstable allocation");
        return bytes / count;
    }

    public static string Run(int n)
    {
        var a = new Old.ForgeHammerFrame();
        var b = new New.ForgeHammerFrame();
        a.Projectiles = new uint[n];
        b.Projectiles = new uint[n];
        for (int i = 0; i < n; i++)
            a.Projectiles[i] = b.Projectiles[i] = uint.MaxValue - (uint)i;
        a.HammerId = b.HammerId = ushort.MaxValue;
        a.RoomX = b.RoomX = int.MinValue;
        a.RoomY = b.RoomY = int.MaxValue;
        a.PlacedX = b.PlacedX = -123456;
        a.PlacedY = b.PlacedY = 0x12345678;
        a.Sequence = b.Sequence = uint.MaxValue;
        a.SourceMillis = b.SourceMillis = 0x81234567;
        a.Impact = b.Impact = 123;
        a.Flags = b.Flags = 7;
        a.TargetSlot = b.TargetSlot = 255;
        a.Phase = Old.ForgeHammerPhase.Gone;
        b.Phase = New.ForgeHammerPhase.Gone;
        a.PositionY = b.PositionY = float.MinValue;
        a.PositionZ = b.PositionZ = float.MaxValue;
        a.TargetX = b.TargetX = -0.0f;
        a.TargetY = b.TargetY = float.Epsilon;
        for (int i = 0; i < 4; i++)
        {
            a.Animations[i].Clip = b.Animations[i].Clip = ushort.MaxValue;
            a.Animations[i].Frame = b.Animations[i].Frame = (ushort)(i + 2);
            a.Animations[i].Sprite = b.Animations[i].Sprite = 0x8123;
            a.Animations[i].Flags = b.Animations[i].Flags = 7;
        }
        Func<byte[]> oldEncode = delegate { return Old.ForgeHammerWire.Encode(a, 255); };
        Func<byte[]> newEncode = delegate { return New.ForgeHammerWire.Encode(b, 255); };
        foreach (float f in new float[] { 0f, -0.0f, float.NaN, BitConverter.Int32BitsToSingle(0x7fc12345),
            float.PositiveInfinity, float.NegativeInfinity, -12.25f })
        {
            bool valid = n <= 64 && !float.IsNaN(f) && !float.IsInfinity(f);
            a.PositionX = b.PositionX = f;
            byte[] p = newEncode();
            Equal(oldEncode(), p);
            Read(p, valid);
            a.PositionX = b.PositionX = 1f;
            a.Animations[3].Height = b.Animations[3].Height = f;
            p = newEncode();
            Equal(oldEncode(), p);
            Read(p, valid);
            a.Animations[3].Height = b.Animations[3].Height = 0f;
        }
        byte[] first = newEncode(), second = newEncode();
        first[0] ^= 255;
        Equal(oldEncode(), second);
        if (n > 0)
        {
            b.Projectiles[0] = 0;
            Equal(oldEncode(), second);
            Read(newEncode(), false);
            b.Projectiles[0] = uint.MaxValue;
        }
        Read(null, false);
        foreach (int length in new int[] { 0, 107, second.Length - 1, second.Length + 1 })
        {
            byte[] copy = (byte[])second.Clone();
            Array.Resize(ref copy, length);
            Read(copy, false);
        }
        long before = Measure(oldEncode), after = Measure(newEncode);
        Check(after == Measure(delegate { return new byte[second.Length]; }) && after < before, "allocation");
        return "n=" + n + ": " + before + " -> " + after + " B/packet";
    }
}
'@
$code = "using System; using System.Runtime.InteropServices;`n" +
    (Fixture $before Old) + "`n" + (Fixture $after New) + "`n" + $runner
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
foreach ($count in 0,1,64,65,255,256) { [ForgeWireCheck]::Run($count) }
