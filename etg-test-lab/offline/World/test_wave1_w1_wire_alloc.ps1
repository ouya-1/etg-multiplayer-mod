$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
$root = (Join-Path $PSScriptRoot '../../..')
function Slice($source,$start,$end) {
    $i = $source.IndexOf($start,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw $start }
    $j = $source.IndexOf($end,$i,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw $end }
    $source.Substring($i,$j-$i)
}
$code = @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
'@
foreach ($ns in 'Original','Changed') {
    $tr,$world,$stats = foreach ($name in 'TreadnaughtPresentationWire','World','StatsWire') {
        $file = "src/EtgMultiplayer$name.cs"
        if ($ns -eq 'Original') {
            $lines = git -C $root show "9511495d:$file"
            if ($LASTEXITCODE) { throw $file }
            $lines -join "`n"
        } else {
            $source = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $file)
            if ($source.Contains('BitConverter.GetBytes(')) { throw $file }
            $source
        }
    }
    # Compile actual encoders, with only the Unity-dependent World packet blocks isolated.
    $helper = if ($ns -eq 'Changed') { Slice $world '[StructLayout(LayoutKind.Explicit)]' 'private sealed class PendingCorpseGrace' }
    $spawn = Slice $world 'byte[] packet = new byte[26 + length]' 'return packet;'
    $request = Slice $world 'byte[] packet = new byte[8 + ids.Count * 2]' 'SendWorldPacket(packet, manualPeer)'
    $remove = Slice $world 'byte[] removal = new byte[8 + 3 * count]' 'if (silentRetiredEnemyIds.Contains(id))'
    $code += @"

namespace $ns {
static class WireProtocol { public const uint Magic=0x89abcdef; }
$(Slice $tr 'public static class TreadnaughtPresentationWire' 'public static bool TryRead')
}
$(Slice $stats 'public static class PlayerStatsWire' 'public sealed class PlayerStatsTable')
public static class World {
    const uint Magic=WireProtocol.Magic;
    const byte MsgEnemySpawn=1, MsgEnemyRequest=2, MsgEnemyRemove=3, mySlot=4;
    static readonly List<int> ids=new List<int>{0,1,32768,65535};
    static readonly byte[] name={1,2,3};
    struct State { public uint sampleSeq; public float x,y,z; }
    $helper
    public static byte[] Spawn(float v) {
        int length=name.Length, id=65535;
        bool realBody=true;
        State position=new State{x=v,y=-0f,z=-123.25f}, state=new State{sampleSeq=uint.MaxValue};
        $spawn
        return packet;
    }
    public static byte[] Request() {
        $request
        return packet;
    }
    public static byte[] Remove() {
        int count=ids.Count,start=0;
        $remove
        }
        return removal;
    }
}
public static class Cases {
    static readonly TreadnaughtPresentationWire.Frame frame=new TreadnaughtPresentationWire.Frame {
        Sequence=uint.MaxValue, Enemy=65535, PathCount=2,
        Particles=new [] {
            new TreadnaughtPresentationWire.Particle{Path=uint.MaxValue,Resource=1,Component=23},
            new TreadnaughtPresentationWire.Particle{Path=1,Resource=uint.MaxValue,Component=0}
        },
        Sprites=new [] {new TreadnaughtPresentationWire.Sprite{Id=1,Collection=2,Material=3,Kind=1,Frame=65535,Y=-0f,Z=-10000f}}
    };
    public static uint Hash() { return TreadnaughtPresentationWire.PathsHash(frame.Particles); }
    public static byte[] Encode(float x) {
        frame.PathHash=Hash(); frame.Sprites[0].X=x;
        return TreadnaughtPresentationWire.Encode(frame,255);
    }
}
}
"@
}
$code += @'
public static class W1Fixture {
    static readonly float[] values={0f,-0f,-123f,10000f,-10000f,10001f,float.MinValue,float.MaxValue,float.Epsilon,
        float.NaN,BitConverter.Int32BitsToSingle(0x7fc12345),float.PositiveInfinity,float.NegativeInfinity};
    static int[] slots={0,1};
    static float[][] rows={values,null};
    static void Check(Func<byte[]> a,Func<byte[]> b) {
        byte[] x=a(),y=b();
        if(x==null && y==null) return;
        if(x==null || y==null || x.Length!=y.Length) throw new Exception("length");
        byte[] z=b();
        if(ReferenceEquals(y,z)) throw new Exception("alias");
        z[0]^=255;
        for(int i=0;i<x.Length;i++) if(x[i]!=y[i]) throw new Exception("byte "+i);
    }
    static long Measure(Func<byte[]> fn) {
        for(int i=0;i<500;i++) GC.KeepAlive(fn());
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1000;i++) GC.KeepAlive(fn());
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Compare(string name,Func<byte[]> a,Func<byte[]> b) {
        Check(a,b);
        long before=Measure(a),after=Measure(b);
        Console.WriteLine("{0} 1000 calls: {1} -> {2} B",name,before,after);
        if(after>=before) throw new Exception(name);
    }
    public static void Run() {
        if(Original.Cases.Hash()!=Changed.Cases.Hash()) throw new Exception("FNV");
        foreach(float v in values) {
            Check(()=>Original.Cases.Encode(v),()=>Changed.Cases.Encode(v));
            Check(()=>Original.World.Spawn(v),()=>Changed.World.Spawn(v));
        }
        foreach(int n in new[]{-1,0,1,99})
            Check(()=>Original.PlayerStatsWire.BuildSnapshot(1,0,0,slots,rows,n),
                  ()=>Changed.PlayerStatsWire.BuildSnapshot(1,0,0,slots,rows,n));
        Compare("Tread + hash",()=>Original.Cases.Encode(-1),()=>Changed.Cases.Encode(-1));
        Compare("Spawn",()=>Original.World.Spawn(-1),()=>Changed.World.Spawn(-1));
        Compare("Request",Original.World.Request,Changed.World.Request);
        Compare("Remove",Original.World.Remove,Changed.World.Remove);
        Compare("Stats",()=>Original.PlayerStatsWire.Build(uint.MaxValue,0,values,255),
                        ()=>Changed.PlayerStatsWire.Build(uint.MaxValue,0,values,255));
        Compare("Snapshot",()=>Original.PlayerStatsWire.BuildSnapshot(1,uint.MaxValue,255,slots,rows,2),
                           ()=>Changed.PlayerStatsWire.BuildSnapshot(1,uint.MaxValue,255,slots,rows,2));
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[W1Fixture]::Run()
