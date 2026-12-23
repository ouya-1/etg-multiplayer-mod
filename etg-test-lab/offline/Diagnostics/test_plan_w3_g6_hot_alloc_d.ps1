$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$code = @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
static class WireProtocol { public const uint Magic=0x4D475445; public const int MaxInnerPayload=1164; }
static class BossChildrenWire { public static bool IsNewer(uint a,uint b){return unchecked((int)(a-b))>0;} }
}
'@
function Resolve-ProductFile([string]$leaf) {
    $found = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter $leaf)
    if ($found.Count -ne 1 -or ($found[0].Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected one plain source: $leaf" }
    $found[0].FullName
}
$helpers = ''
foreach ($pair in @('BashelliskDeathSampler:BashelliskDeath','BeholsterCharge:BeholsterCharge','DaggerReticles:DaggerReticle','DragunIntroSampler:DragunIntro')) {
    $file,$wire = $pair.Split(':')
    $source = Get-Content -Raw (Resolve-ProductFile "EtgMultiplayer$file.cs")
    $helper = [regex]::Match($source, '(?ms)^        private sealed class \w+Samples\b.*?^        }').Value
    if (!$helper -or $source.Contains('.ToArray()') -or !$source.Contains('.Snapshot()')) { throw $file }
    $helpers += $helper + [Environment]::NewLine
    $encoder = Get-Content -Raw (Resolve-ProductFile "EtgMultiplayer${wire}Wire.cs")
    $code += [Environment]::NewLine + $encoder.Substring($encoder.IndexOf('namespace EtgMultiplayer'))
}
$code += [Environment]::NewLine + 'namespace EtgMultiplayer { public static class AllocationCheck {' + [Environment]::NewLine + $helpers
$code += @'
    static void Equal(byte[][] a, byte[][] b) {
        if(a==null || b==null || a.Length!=b.Length) throw new Exception("chunks");
        for(int i=0;i<a.Length;i++) {
            if(a[i]==null || b[i]==null || a[i].Length!=b[i].Length) throw new Exception("length");
            for(int j=0;j<a[i].Length;j++) if(a[i][j]!=b[i][j]) throw new Exception("bytes");
        }
    }
    // Measure only list backing/storage and snapshots, not record creation or encoding.
    static long Run<T>(T[] records,List<T> items,Func<T[]> snapshot,Action commit,bool old,bool reuse) {
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) {
            var list=old && !reuse ? new List<T>() : items;
            list.Clear();
            foreach(T record in records) list.Add(record);
            var result=old ? list.ToArray() : snapshot();
            if(!old && commit!=null) commit();
            GC.KeepAlive(result);
        }
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Check<T>(string name,T[] records,List<T> items,Func<T[]> snapshot,Action commit,Func<T[],byte[][]> encode,bool reuse) where T:class {
        T[] previous=null;
        T first=null;
        foreach(int count in new int[]{0,1,1,records.Length,records.Length,2,2,1,0,0}) {
            items.Clear();
            for(int i=0;i<count;i++) items.Add(records[(i+(first==records[0]?1:0))%records.Length]);
            var baseline=items.ToArray();
            var current=snapshot();
            if(commit!=null) {
                if(previous==current || (previous!=null && previous.Length>0 && previous[0]!=first)) throw new Exception(name+" alias");
                commit();
            }
            if(current.Length!=count) throw new Exception(name+" count");
            Equal(encode(baseline),encode(current));
            previous=current;
            first=count>0?baseline[0]:null;
        }
        Run(records,items,snapshot,commit,true,reuse);
        Run(records,items,snapshot,commit,false,reuse);
        long before=Run(records,items,snapshot,commit,true,reuse);
        long after=Run(records,items,snapshot,commit,false,reuse);
        Console.WriteLine(name+": 10000 frames, bytes "+before+" -> "+after);
        if(after!=0 || before<=after) throw new Exception(name+" allocations");
    }
    public static void Test() {
        {
            var cache=new DeathSamples();
            var records=new BashelliskDeathWire.Part[24];
            for(int i=0;i<records.Length;i++) records[i]=new BashelliskDeathWire.Part {
                Id=(ushort)(i+3),Kind=0,Collection=1,X=i,ScaleX=1,ScaleY=1 };
            Check("Death",records,cache.Items,cache.Snapshot,cache.Commit,
                x=>BashelliskDeathWire.Encode(new BashelliskDeathWire.Frame {Enemy=1,Sequence=1,Parts=x}, 143),false);
        }
        {
            var cache=new ChargeSamples();
            var records=new BeholsterChargeWire.Sprite[8];
            for(int i=0;i<records.Length;i++) records[i]=new BeholsterChargeWire.Sprite {
                Id=(ushort)(i+3),Kind=1,Collection=1,X=i,ScaleX=1,ScaleY=1 };
            Check("Charge",records,cache.Items,cache.Snapshot,null,
                x=>new byte[][] { BeholsterChargeWire.Encode(new BeholsterChargeWire.Frame {Enemy=1,Sequence=1,Sprites=x}, 143) },false);
        }
        {
            var cache=new DaggerSamples();
            var records=new DaggerReticleWire.Line[8];
            for(int i=0;i<records.Length;i++) records[i]=new DaggerReticleWire.Line {
                Id=(ushort)(i+3),Kind=1,Collection=1,X=i,ScaleX=1,ScaleY=1,Length=2,Width=1 };
            Check("Dagger",records,cache.Items,cache.Snapshot,null,
                x=>new byte[][] { DaggerReticleWire.Encode(new DaggerReticleWire.Frame {Enemy=1,Sequence=1,Lines=x}, 143) },true);
        }
        {
            var cache=new IntroSamples();
            var records=new DragunIntroWire.Part[24];
            for(int i=0;i<records.Length;i++) records[i]=new DragunIntroWire.Part {
                Id=(ushort)(i+3),Kind=0,Collection=1,X=i,ScaleX=1,ScaleY=1 };
            Check("Intro",records,cache.Items,cache.Snapshot,cache.Commit,
                x=>DragunIntroWire.Encode(new DragunIntroWire.Frame {Enemy=1,Sequence=1,Parts=x}, 143),false);
        }
    }
} }
'@
Add-Type -TypeDefinition $code -CompilerOptions '/nowarn:0649'
[EtgMultiplayer.AllocationCheck]::Test()
'PASS: actual wire bytes, varying lengths, previous-frame isolation, warmed storage'
