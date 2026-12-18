#requires -Version 7
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

function Resolve-EtgmGitSrc([string]$Root, [string]$Revision, [string]$FileName) {
    $hits = @(git --no-pager --no-optional-locks --no-lazy-fetch -c core.quotePath=false -C $Root ls-tree -r --name-only --end-of-options $Revision -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $FileName })
    if ($LASTEXITCODE -or $hits.Count -ne 1) { throw "Expected one $FileName under src at $Revision, found $($hits.Count)" }
    "${Revision}:$($hits[0])"
}

$src = 'EtgMultiplayerRatTrapdoorWire.cs'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$old = (git -C $root show (Resolve-EtgmGitSrc $root 'a8f2adfe' $src)) -join "`n"
if ($LASTEXITCODE) { throw 'Cannot read a8f2adfe' }
$new = Get-Content -Raw (Resolve-EtgmSrc $root $src)
if ($new.Contains('BitConverter.GetBytes(')) { throw 'Temporary arrays remain' }

# Stand-ins for the two shared dependencies, identical on both sides.
$fixture = @'
namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0xFE123456u; }
    internal struct PacketSlice
    {
        readonly byte[] data;
        internal PacketSlice(byte[] bytes) { data = bytes; }
        internal int Length { get { return data.Length; } }
        internal byte this[int i] { get { return data[i]; } }
        internal uint ReadUInt32(int i) { return BitConverter.ToUInt32(data,i); }
        internal int ReadInt32(int i) { return BitConverter.ToInt32(data,i); }
        internal ushort ReadUInt16(int i) { return BitConverter.ToUInt16(data,i); }
        internal float ReadSingle(int i) { return BitConverter.ToSingle(data,i); }
    }

    internal static class Probe
    {
        internal static RatTrapdoorMessage Make(byte op, int n, float f, byte chunk, int size)
        {
            RatTrapdoorMessage m = new RatTrapdoorMessage {
                Operation = op, Slot = (byte)(op == 1 ? 0 : 1), Sequence = uint.MaxValue,
                Id = 1, TargetX = int.MinValue, TargetY = int.MaxValue, Chunk = chunk,
                X = f, Y = -f, ExplosionX = -f, ExplosionY = f, Reveal = f,
                Pixels = size < 0 ? null : new byte[size],
                Digs = n < 0 ? null : new RatTrapdoorDig[n]
            };
            for (int i=0; i<size; i++) m.Pixels[i] = unchecked((byte)(i*37 + i/512));
            for (int i=0; i<n; i++)
                m.Digs[i] = new RatTrapdoorDig { Pixel = (ushort)i, Radius = 10, Amount = f };
            if (n > 0 && f < 0) m.Digs[0].Pixel = m.Digs[0].Radius = ushort.MaxValue;
            return m;
        }

        internal static byte[] Packet(byte op, int n, float f, byte chunk, int size, out bool valid)
        {
            RatTrapdoorMessage m = Make(op,n,f,chunk,size);
            byte[] a = RatTrapdoorWire.Build(m,255);
            byte[] b = RatTrapdoorWire.Build(m,255);
            byte[] saved = (byte[])a.Clone();
            b[0] ^= 255;
            b[b.Length-1] ^= 255;
            if (size > 0) m.Pixels[size-1] ^= 255;
            if (n > 0) m.Digs[0].Amount = 42;
            for (int i=0; i<a.Length; i++) if (a[i] != saved[i]) throw new Exception("Aliased packet");
            valid = RatTrapdoorWire.Valid(a,255);
            return a;
        }

        internal static long Measure(byte op, int n)
        {
            RatTrapdoorMessage m = Make(op,n,0.5f,0,8192);
            for (int i=0; i<512; i++) RatTrapdoorWire.Build(m,255);
            long start = GC.GetAllocatedBytesForCurrentThread();
            byte[] last = null;
            for (int i=0; i<4096; i++) last = RatTrapdoorWire.Build(m,255);
            long delta = GC.GetAllocatedBytesForCurrentThread() - start;
            GC.KeepAlive(last);
            return delta;
        }
    }
}
'@
$runner = @'
public static class RatComparison
{
    static void Check(byte op, int n, float f, byte chunk, int size, bool bad)
    {
        byte[] a = null, b = null;
        bool av = false, bv = false;
        Type ae = null, be = null;
        try { a = Before.EtgMultiplayer.Probe.Packet(op,n,f,chunk,size,out av); }
        catch (ArgumentException ex) { ae = ex.GetType(); }
        try { b = After.EtgMultiplayer.Probe.Packet(op,n,f,chunk,size,out bv); }
        catch (ArgumentException ex) { be = ex.GetType(); }
        string label = op + "/" + n + "/" + f + "/" + chunk + "/" + size;
        if (ae != be || bad != (ae != null)) throw new Exception("Bounds " + label);
        if (bad) return;
        if (av != bv || a.Length != b.Length) throw new Exception("Length/validity " + label);
        for (int i=0; i<a.Length; i++)
            if (a[i] != b[i]) throw new Exception("Mismatch " + label + " at " + i);
        if (op == 6 && f == 0.5f && bv != (n > 0 && n <= 128))
            throw new Exception("Dig limit " + label);
    }

    public static void Run()
    {
        foreach (float f in new float[] { 0f, BitConverter.Int32BitsToSingle(int.MinValue),
            -1f, 0.5f, float.Epsilon, float.MinValue, float.MaxValue, float.NaN,
            BitConverter.Int32BitsToSingle(0x7fc01234), float.PositiveInfinity, float.NegativeInfinity })
        {
            foreach (byte op in new byte[] {1,7,8,9,255}) Check(op,-1,f,0,512,false);
            foreach (int n in new int[] {-1,0,1,128,129}) Check(6,n,f,0,0,false);
            Check(1,0,f,15,8192,false);
        }
        Check(1,0,0,16,8192,true);
        Check(1,0,0,15,8191,true);
        Check(7,0,0,0,31,true);
        Check(7,0,0,0,32,false);
        Check(7,0,0,0,-1,true);
        foreach (byte op in new byte[] {1,6,7,8,9})
        {
            int n = op == 6 ? 128 : 0;
            long a = Before.EtgMultiplayer.Probe.Measure(op,n);
            long b = After.EtgMultiplayer.Probe.Measure(op,n);
            Console.WriteLine("op={0} digs={1}: {2} -> {3} B/packet",op,n,a/4096.0,b/4096.0);
            if (b >= a) throw new Exception("Allocation regression");
        }
    }
}
'@
Add-Type -CompilerOptions '/langversion:5','/optimize+' -TypeDefinition @"
using System;
namespace Before {
$old
$fixture
}
namespace After {
$new
$fixture
}
$runner
"@
[RatComparison]::Run()
