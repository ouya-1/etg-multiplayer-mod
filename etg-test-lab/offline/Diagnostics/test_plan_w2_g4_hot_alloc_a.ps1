$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$src = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerTreadnaughtPresentation.cs')
$start = $src.IndexOf('var particles = new TreadnaughtPresentationWire.Particle[map.Count];')
$loop = $src.IndexOf('for (int i = 0; i < map.Count; i++)', $start)
$end = $src.IndexOf('owner.sources.RemoveAll', $loop)
if (!$src.Contains('Particles = particles, Sprites = sprites.ToArray(), PathCount = (ushort)particles.Length') -or
    !$src.Contains('frame.PathHash = TreadnaughtPresentationWire.PathsHash(frame.Particles);') -or
    !$src.Contains('TreadnaughtPresentationWire.Encode(frame, ProtocolRevision)')) { throw 'Frame handoff changed' }
$body = $src.Substring($start, $src.IndexOf(';',$start)-$start+1) + [Environment]::NewLine + $src.Substring($loop,$end-$loop)
# Compile the production packing loop with particle stand-ins. Compare every
# wire input field and its order, not Unity rendering or the encoder itself.
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
public static class HotG4 {
    static class TreadnaughtPresentationWire {
        public struct Particle { public uint Path, Resource; public ushort Component; public byte Flags; }
    }
    class TreadnaughtParticle { public TreadnaughtPresentationWire.Particle part; }
    static List<TreadnaughtParticle> Map(int n) {
        var m = new List<TreadnaughtParticle>();
        for(int i=0;i<n;i++) m.Add(new TreadnaughtParticle {part=new TreadnaughtPresentationWire.Particle {
            Path=uint.MaxValue-(uint)i,Resource=(uint)(i+1),Component=(ushort)i,Flags=(byte)(1+i%7)}});
        return m;
    }
    static TreadnaughtPresentationWire.Particle[] Before(List<TreadnaughtParticle> map, bool particleAlive) {
        var particles = new List<TreadnaughtPresentationWire.Particle>();
        foreach (TreadnaughtParticle item in map) { if (!particleAlive) item.part.Flags = 0; particles.Add(item.part); }
        return particles.ToArray();
    }
    static TreadnaughtPresentationWire.Particle[] After(List<TreadnaughtParticle> map, bool particleAlive) {
        $body
        return particles;
    }
    static long Measure(bool optimized) {
        var map = Map(8);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100000;i++) GC.KeepAlive(optimized ? After(map,true) : Before(map,true));
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static string Run() {
        int cases=0;
        foreach(int n in new int[]{0,1,4,5,8,17})
        foreach(bool alive in new bool[]{false,true}) {
            var map=Map(n);
            var expected=Before(Map(n),alive);
            var actual=After(map,alive);
            var next=After(map,false);
            if(actual.Length!=expected.Length || (n>0 && Object.ReferenceEquals(actual,next))) throw new Exception("ownership/count");
            for(int i=0;i<n;i++) if(!actual[i].Equals(expected[i])) throw new Exception("particle mismatch");
            cases++;
        }
        Measure(false); Measure(true);
        long before=Measure(false), after=Measure(true);
        if(after>=before) throw new Exception("no reduction");
        return String.Format("PASS {0} functional cases + allocation check; 100000 packs x 8 particles: {1} -> {2} bytes; saved {3} B/pack", cases,before,after,(before-after)/100000.0);
    }
}
"@
[HotG4]::Run()
