# Run in a fresh PowerShell 7 process. The allocation counter is test-only.
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
$file = 'EtgMultiplayerGoopWire.cs'
$base = git -C $repo show "1bfbab38:src/$file"
if ($LASTEXITCODE -ne 0) { throw 'Missing baseline 1bfbab38' }
$old = ($base -join [Environment]::NewLine).Replace('namespace EtgMultiplayer', 'namespace Before')
$new = (Get-Content (Resolve-EtgmSrc (Join-Path $repo 'src') $file) -Raw).Replace('namespace EtgMultiplayer', 'namespace After')
$probe = @'
using System;
using System.Collections.Generic;
public static class GoopFloatProbe
{
    const int N = 4096;
    static void Equal(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) throw new Exception("length");
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) throw new Exception("byte mismatch at " + i);
    }
    static Type Write(Action<byte[], int, float> writer, byte[] dst, int offset, float x)
    {
        try { writer(dst, offset, x); return null; }
        catch (Exception e) { return e.GetType(); }
    }
    static long Measure(Func<byte[]> build)
    {
        byte[] last = null;
        for (int i = 0; i < 512; i++) last = build();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < N; i++) last = build();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        GC.KeepAlive(last);
        return bytes;
    }
    static void Compare(string name, Func<byte[]> baseline, Func<byte[]> current)
    {
        Equal(baseline(), current());
        long before = Measure(baseline), after = Measure(current);
        Console.WriteLine("{0} x{1}: {2} -> {3} B", name, N, before, after);
        if (before <= 0 || after * 100 > before * 95) throw new Exception(name + ": saving below 5%");
    }
    public static void Run()
    {
        foreach (uint raw in new uint[] { 0, 0x80000000, 1, 0x7f800000, 0xff800000, 0x7fc01234, 0x7f7fffff, 0xbf800001 })
        {
            float x = BitConverter.ToSingle(BitConverter.GetBytes(raw), 0);
            foreach (int offset in new int[] { -1, 0, 1, 3, 4, int.MaxValue })
            {
                byte[] a = new byte[] {1,2,3,4,5,6,7}, b = (byte[])a.Clone();
                if (Write(Before.GoopWire.WriteSingle, a, offset, x) != Write(After.GoopWire.WriteSingle, b, offset, x))
                    throw new Exception("exception mismatch");
                Equal(a, b);
            }
        }
        if (Write(Before.GoopWire.WriteSingle, null, 0, 1) != Write(After.GoopWire.WriteSingle, null, 0, 1))
            throw new Exception("null target");
        foreach (int count in new int[] { 1, 7, 14 })
        {
            var a = new List<Before.GoopOpWire>();
            var b = new List<After.GoopOpWire>();
            for (int i = 1; i <= count; i++)
            {
                a.Add(new Before.GoopOpWire { opId=(ulong)i, ax=i, ay=-i, bx=1.25f, by=0.5f, cx=-2f });
                b.Add(new After.GoopOpWire { opId=(ulong)i, ax=i, ay=-i, bx=1.25f, by=0.5f, cx=-2f });
            }
            foreach (bool replay in new bool[] { false, true })
                Compare("ops=" + count + " replay=" + replay,
                    () => Before.GoopWire.BuildOps(a, 9, 10, replay, 255),
                    () => After.GoopWire.BuildOps(b, 9, 10, replay, 255));
            Compare("settle=" + count,
                () => Before.GoopWire.BuildSettleMarkers(5, count, 9, 10, 255),
                () => After.GoopWire.BuildSettleMarkers(5, count, 9, 10, 255));
        }
        Compare("cell",
            () => Before.GoopWire.EncodeCellRun(new Before.GoopCellRecord { totalOnFireTime=1.25f }, 3),
            () => After.GoopWire.EncodeCellRun(new After.GoopCellRecord { totalOnFireTime=1.25f }, 3));
    }
}
'@
# Keep each source's using directives local to its own compilation unit.
Add-Type -TypeDefinition "namespace Pair { $old } namespace Pair { $new } namespace Pair { $probe }" -CompilerOptions '/langversion:5'
[Pair.GoopFloatProbe]::Run()
