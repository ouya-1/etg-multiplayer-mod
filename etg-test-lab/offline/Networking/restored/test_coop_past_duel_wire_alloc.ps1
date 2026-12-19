#requires -Version 7
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$path = 'EtgMultiplayerCoopPastDuelWire.cs'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$old = (git -C $root show "56b4fe47:src/$path") -join [Environment]::NewLine
if ($LASTEXITCODE) { throw 'Cannot load 56b4fe47' }
$new = Get-Content (Resolve-EtgmSrc (Join-Path $root 'src') $path) -Raw
if ($new -match 'BitConverter\.GetBytes\(') { throw 'Temporary arrays remain' }

# Shared stand-ins isolate this codec from the rest of the game.
$code = @'
using System;
using Old = Before.EtgMultiplayer.CoopPastDuelWire;
using New = After.EtgMultiplayer.CoopPastDuelWire;

static class WireProtocol { public const uint Magic = 0xEF123456u; }
struct PacketSlice
{
    readonly byte[] bytes;
    public PacketSlice(byte[] data) { bytes = data; }
    public int Length { get { return bytes.Length; } }
    public byte this[int i] { get { return bytes[i]; } }
    public uint ReadUInt32(int i) { return BitConverter.ToUInt32(bytes,i); }
    public ushort ReadUInt16(int i) { return BitConverter.ToUInt16(bytes,i); }
    public int ReadInt32(int i) { return BitConverter.ToInt32(bytes,i); }
    public float ReadSingle(int i) { return BitConverter.ToSingle(bytes,i); }
}

public static class DuelCheck
{
    static void Compare(byte[] a, byte[] b, bool valid)
    {
        if (!valid && a == null && b == null) return;
        if (!valid || a == null || b == null || a.Length != 64 || b.Length != 64)
            throw new Exception("Unexpected packet length or acceptance");
        for (int i = 0; i < 64; i++)
            if (a[i] != b[i]) throw new Exception("Mismatch at byte " + i);
    }

    // Exercise bit patterns even when the public builders reject non-finite inputs.
    static byte[] Raw(Type type, float x)
    {
        var method = type.GetMethod("Build", System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static);
        return (byte[])method.Invoke(null, new object[] {
            (byte)2, (byte)0, 0xFE123456u, (ushort)0xABCD,
            (byte)3, (byte)3, (byte)3, (byte)2, 255, 0, 1, 0x12345678u,
            x, int.MaxValue, x, x, x, x, (byte)0, (byte)255, (byte)0,
            (byte)1, 0x76543210u, (byte)255 });
    }

    static long Measure(Func<byte[]> build)
    {
        for (int i = 0; i < 2000; i++) GC.KeepAlive(build());
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) GC.KeepAlive(build());
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    public static string Run()
    {
        Func<byte[]> before = () => Old.BuildHit(uint.MaxValue,65535,3,3,15,0,1,uint.MaxValue,
            1000000f,int.MinValue,-1f,0f,float.MinValue,float.MaxValue,2,uint.MaxValue,255);
        Func<byte[]> after = () => New.BuildHit(uint.MaxValue,65535,3,3,15,0,1,uint.MaxValue,
            1000000f,int.MinValue,-1f,0f,float.MinValue,float.MaxValue,2,uint.MaxValue,255);
        byte[] first = after(), second = after();
        Compare(before(), first, true);
        first[0] ^= 255;
        Compare(before(), second, true);
        Compare(before(), after(), true);
        foreach (int length in new int[] {0,63,64,65})
        {
            byte[] data = (byte[])second.Clone();
            Array.Resize(ref data, length);
            if (Old.IsComplete(data,255) != (length == 64) ||
                New.IsComplete(data,255) != (length == 64)) throw new Exception("Length " + length);
        }
        Compare(Old.BuildState(1,1,1,3,3,1,255,7,255,3,15,255),
                New.BuildState(1,1,1,3,3,1,255,7,255,3,15,255), true);
        Compare(Old.BuildWinner(1,1,1,3,3,0,7,255,3,255),
                New.BuildWinner(1,1,1,3,3,0,7,255,3,255), true);
        Compare(Old.BuildDialogueAdvance(1,1,3,255,3,255),
                New.BuildDialogueAdvance(1,1,3,255,3,255), true);
        Compare(Old.BuildClear(1,255), New.BuildClear(1,255), true);
        Compare(Old.BuildClear(0,255), New.BuildClear(0,255), false);
        foreach (float x in new float[] {0f, BitConverter.Int32BitsToSingle(int.MinValue),
            -1f, float.Epsilon, float.MinValue, float.MaxValue, float.NaN,
            BitConverter.Int32BitsToSingle(0x7fc12345), float.PositiveInfinity, float.NegativeInfinity})
        {
            Compare(Raw(typeof(Old),x), Raw(typeof(New),x), true);
            Compare(Old.BuildAttack(1,1,0,3,1,1,-1,x,x,x,x,0,1,255),
                    New.BuildAttack(1,1,0,3,1,1,-1,x,x,x,x,0,1,255),
                    !float.IsNaN(x) && !float.IsInfinity(x));
        }
        Compare(Old.BuildAttack(1,1,0,3,1,1000001,-1,1,1,1,1,0,1,255),
                New.BuildAttack(1,1,0,3,1,1000001,-1,1,1,1,1,0,1,255), false);
        long a = Measure(before), b = Measure(after);
        if (b >= a || b != Measure(() => new byte[64])) throw new Exception("Allocation regression");
        return "PASS BuildHit bytes/packet: " + (a / 10000.0) + " -> " + (b / 10000.0);
    }
}
'@
Add-Type -TypeDefinition "$code
namespace Before {
$old
}
namespace After {
$new
}" -CompilerOptions '/langversion:5','/optimize+'
[DuelCheck]::Run()
