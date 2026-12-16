#requires -Version 7.0
# Fresh x64 pwsh -NoProfile -File tests/test_plan_2099_steam_dto_marshal_bench.ps1
# In-memory C# 5 only. Never loads Unity, Steam or the native bridge.
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
if ([IntPtr]::Size -ne 8 -or [System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString() -ne 'X64') {
    throw 'Requires x64 PowerShell 7'
}
$root = Split-Path $PSScriptRoot -Parent
$native = Get-Content -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerSteamSocketsNative.cs') -Raw
$dto = [regex]::Match($native, '(?s)\[StructLayout\(LayoutKind.Sequential, Pack = 8\)\]\s*internal struct EgmNetConnectionInfo\s*\{[^{}]*\}').Value
$fixedArray = '\[MarshalAs\(UnmanagedType.ByValArray, SizeConst = (\d+)\)\]\s*public (uint|byte)\[\] (\w+);'
if ([regex]::Matches($dto, $fixedArray).Count -ne 5) { throw 'Check EgmNetConnectionInfo shape' }
# Powers of four words; no pointers or managed fields, alignment <= 4 at offset 100.
$flat = [regex]::Replace($dto.Replace('EgmNetConnectionInfo','InlineInfo'), $fixedArray, {
    param($m)
    $key = $m.Groups[2].Value + $m.Groups[1].Value
    $type = @{uint4='Block16'; byte128='Block128'; byte512='Block512'}[$key]
    if (!$type) { throw "Unexpected buffer $key" }
    "public $type " + $m.Groups[3].Value + ';'
})
$code = @'
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
namespace Plan2099 {
[StructLayout(LayoutKind.Sequential, Pack=4)] struct Block16 { public uint a,b,c,d; }
[StructLayout(LayoutKind.Sequential, Pack=4)] struct Block128 { public Block16 a,b,c,d,e,f,g,h; }
[StructLayout(LayoutKind.Sequential, Pack=4)] struct Block512 { public Block128 a,b,c,d; }
// DTOs

public static class Bench {
    const int N = 10000;
    static readonly Type Real = typeof(EgmNetConnectionInfo), Flat = typeof(InlineInfo);
    // Optional host-only counter via reflection; GetTotalMemory is NOT allocation volume.
    delegate long Counter();
    static Counter Alloc;
    class Sample { public double Ms; public long Heap, Bytes; }

    static object Loop(IntPtr ptr, Type type, object seed, bool roundTrip, int n) {
        object result = null;
        for (int i = 0; i < n; ++i) {
            if (roundTrip) Marshal.StructureToPtr(seed, ptr, false);
            result = Marshal.PtrToStructure(ptr, type);
        }
        return result;
    }

    static Sample Time(IntPtr ptr, Type type, object seed, bool roundTrip) {
        Sample s = new Sample();
        Stopwatch sw = new Stopwatch();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long heap = GC.GetTotalMemory(false);
        long bytes = Alloc == null ? 0 : Alloc();
        sw.Start();
        object last = Loop(ptr, type, seed, roundTrip, N);
        sw.Stop();
        s.Bytes = Alloc == null ? -1 : Alloc() - bytes;
        s.Heap = GC.GetTotalMemory(false) - heap;
        s.Ms = sw.Elapsed.TotalMilliseconds;
        GC.KeepAlive(last);
        return s;
    }
    static Sample Report(Sample[] rows, string label) {
        Array.Sort(rows, delegate(Sample x, Sample y) { return x.Ms.CompareTo(y.Ms); });
        Sample s = rows[rows.Length/2];
        Console.WriteLine("{0,-13} {1,10:F3} {2,14} {3,14} {4,12:F3}",label,s.Ms,s.Heap,
            s.Bytes < 0 ? "n/a" : s.Bytes.ToString(), s.Ms * 1000 / N);
        return s;
    }
    public static void Run() {
        MethodInfo count = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        if (count != null) Alloc = (Counter)Delegate.CreateDelegate(typeof(Counter), count);
        int size = Marshal.SizeOf(Real);
        Console.WriteLine("x64 CLR {0} Marshal.SizeOf: real={1} inline={2}", Environment.Version,size,Marshal.SizeOf(Flat));
        if (size != 1384 || Marshal.SizeOf(Flat) != size) throw new Exception("ABI size drift");
        Console.WriteLine("Marshal.OffsetOf         real   inline");
        foreach (FieldInfo field in Real.GetFields()) {
            int a = Marshal.OffsetOf(Real, field.Name).ToInt32();
            int b = Marshal.OffsetOf(Flat, field.Name).ToInt32();
            Console.WriteLine("{0,-23} {1,5} {2,8}",field.Name,a,b);
            if (a != b) throw new Exception(field.Name);
        }
        int used = Marshal.OffsetOf(Real,"detail").ToInt32() + 512;
        byte[] pattern = new byte[size];
        for (int i=0;i<used;i++) pattern[i]=(byte)((i*37+5)&255);
        Array.Copy(BitConverter.GetBytes(size), pattern, 4);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try {
            Type[] types = { Real, Flat };
            object[] seeds = new object[2];
            for (int j=0;j<2;j++) {
                Marshal.Copy(pattern,0,ptr,size);
                seeds[j] = Marshal.PtrToStructure(ptr,types[j]);
                Marshal.Copy(new byte[size],0,ptr,size);
                Marshal.StructureToPtr(seeds[j],ptr,false);
                for (int k=0;k<used;k++)
                    if (Marshal.ReadByte(ptr,k)!=pattern[k]) throw new Exception("Round trip at byte "+k);
                Loop(ptr,types[j],seeds[j],false,1000);
                Loop(ptr,types[j],seeds[j],true,1000);
            }
            Console.WriteLine("N=10000 per row; median-time run of 5, alternating order. Heap delta is GC-sensitive.");
            Console.WriteLine("PtrToStructure(Type) boxes both structs. Reused pointer and input; no bridge/PInvoke.");
            foreach (bool both in new bool[] {false,true}) {
                Sample[][] samples = {new Sample[5],new Sample[5]};
                for (int r=0;r<5;r++) for (int j=0;j<2;j++) {
                    int i = (r+j)%2;
                    samples[i][r]=Time(ptr,types[i],seeds[i],both);
                }
                Console.WriteLine(both ? "StructureToPtr + PtrToStructure" : "PtrToStructure only");
                Console.WriteLine("layout                ms     heapDeltaB         allocB      us/call");
                Sample a=Report(samples[0],"ByValArray");
                Sample b=Report(samples[1],"Inline");
                Console.WriteLine("Inline saves {0:F3} ms/10k ({1:F2}%), allocated bytes/call saved={2}",
                    a.Ms-b.Ms,100*(a.Ms-b.Ms)/a.Ms,Alloc==null?"n/a":((a.Bytes-b.Bytes)/(double)N).ToString("F1"));
                if (both) Console.WriteLine("At 3 connected peers x 1 reconciliation/s: modeled savings {0:F3} us/s (other calls excluded).",
                    (a.Ms-b.Ms)*3000/N);
            }
            Console.WriteLine("PASS #2099: keep ABI. Identical offsets allow a managed-only alternative; no native ABI change justified. Profile actual ref calls on Unity Mono before switching.");
        } finally { Marshal.FreeHGlobal(ptr); }
    }
}
}
'@
$code = $code.Replace('// DTOs', $dto + [Environment]::NewLine + $flat)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[Plan2099.Bench]::Run()
