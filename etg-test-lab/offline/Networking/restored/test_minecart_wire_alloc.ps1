# PowerShell 7. Compile only the three packet builders, not the Unity plugin.
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$path = 'EtgMultiplayerMineCart.cs'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$old = (git -C $root show "273e062c:src/$path") -join "`n"
if ($LASTEXITCODE) { throw 'Cannot read baseline' }
$new = (Get-Content -LiteralPath (Resolve-EtgmSrc $root $path)) -join "`n"
if ([regex]::Matches($old,'BitConverter\.GetBytes').Count -ne 16 -or $new.Contains('BitConverter.GetBytes')) {
    throw 'Expected 16 -> 0 GetBytes calls'
}

function Extract-Builders([string]$source) {
    $constants = [regex]::Matches($source,'(?m)^        private const (?:int|byte) MineCart\w+ = \w+;')
    $word = [regex]::Match($source,'(?ms)^        \[StructLayout\(LayoutKind.Explicit\)\]\n        private struct MineCartWord\n.*?^        }')
    $methods = [regex]::Matches($source,'(?ms)^        private byte\[\] Build(?:MineCartRequest|CartStatePacket|CartEmptyStatePacket)\(.*?^        }')
    if ($methods.Count -ne 3) { throw 'Missing packet builder' }
    ($constants.Value + @($word.Value) + $methods.Value) -join "`n"
}

$code = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class CartWireTest
{
    // Identical stand-ins for dependencies outside the scoped file.
    const uint Magic = 0xfabc0123;
    const byte MsgMineCartRequest = 140, MsgMineCartState = 141, mySlot = 3, ProtocolRevision = 255;
    struct Vector2 { public float x, y; }
    abstract class Builder
    {
        public abstract byte[] Make(int kind, byte mode, int key, Vector2 p, List<int> riders, uint seq);
    }
    class Before : Builder
    {
$(Extract-Builders $old)
        public override byte[] Make(int kind, byte mode, int key, Vector2 p, List<int> riders, uint seq)
        {
            if (kind == 0) return BuildMineCartRequest(mode, key, p, new Vector2 { x=p.y, y=p.x });
            if (kind == 1) return BuildCartStatePacket(key, riders, -1, p, seq);
            return BuildCartEmptyStatePacket(key, mode, p, seq);
        }
    }
    class After : Builder
    {
$(Extract-Builders $new)
        public override byte[] Make(int kind, byte mode, int key, Vector2 p, List<int> riders, uint seq)
        {
            if (kind == 0) return BuildMineCartRequest(mode, key, p, new Vector2 { x=p.y, y=p.x });
            if (kind == 1) return BuildCartStatePacket(key, riders, -1, p, seq);
            return BuildCartEmptyStatePacket(key, mode, p, seq);
        }
    }

    const int N = 50000;
    static long Measure(Builder b, int kind, byte mode, List<int> riders)
    {
        Vector2 p = new Vector2 { x=-1, y=2 };
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<N; ++i)
            GC.KeepAlive(b.Make(kind, mode, -i, p, riders, (uint)i));
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    public static void Run()
    {
        Builder before = new Before(), after = new After();
        var riders = new List<int>();
        int[] bits = { 0, 1, -1, int.MinValue, int.MaxValue, 0x7f800000, unchecked((int)0xff800000),
                       0x7fc12345, 0x7f7fffff, unchecked((int)0xff7fffff), 0x12345678 };
        int cases = 0;
        for (int count=0; count<=5; ++count)
        {
            foreach (int key in bits)
            foreach (int y in bits)
            foreach (byte mode in new byte[] { 0, 1, 2, 3, 255 })
            for (int kind=0; kind<3; ++kind)
            {
                Vector2 p = new Vector2 { x=BitConverter.Int32BitsToSingle(key), y=BitConverter.Int32BitsToSingle(y) };
                uint seq = unchecked((uint)y);
                byte[] a = before.Make(kind, mode, key, p, riders, seq);
                byte[] b = after.Make(kind, mode, key, p, riders, seq);
                byte[] c = after.Make(kind, mode, key, p, riders, seq);
                if (a.Length != 40 || b.Length != 40 || b == c) throw new Exception("Size or alias");
                for (int j=0; j<40; ++j)
                    if (a[j] != b[j]) throw new Exception("Mismatch kind=" + kind + " offset=" + j);
                ++cases;
            }
            riders.Add(count);
        }
        Console.WriteLine("PASS: {0} independent 40-byte packets; GetBytes 16 -> 0", cases);
        riders.RemoveRange(4, 2);
        for (int i=0; i<4; ++i)
        {
            int kind = Math.Min(i, 2);
            byte mode = (byte)(i==3 ? 0 : 1);
            Measure(before, kind, mode, riders);
            Measure(after, kind, mode, riders);
            long a = Measure(before, kind, mode, riders), b = Measure(after, kind, mode, riders);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int j=0; j<N; ++j) GC.KeepAlive(new byte[40]);
            long packetOnly = GC.GetAllocatedBytesForCurrentThread() - start;
            if (b != packetOnly || a <= b) throw new Exception("Unexpected allocation");
            Console.WriteLine("kind={0} mode={1} n={2}: {3} -> {4} bytes/packet", kind, mode, N, a/N, b/N);
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize'
[CartWireTest]::Run()
