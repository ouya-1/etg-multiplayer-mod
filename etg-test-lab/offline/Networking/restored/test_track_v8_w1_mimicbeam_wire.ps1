#requires -Version 7.0
# Compare the two actual codecs in one process. No game or transport dependencies.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
function Source([string]$name, [bool]$before) {
    $path = "src/Networking/EtgMultiplayer$name.cs"
    if (!$before) { return [IO.File]::ReadAllText((Join-Path $root $path)) }
    $lines = git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C $root show "ec20eb53:$path"
    if ($LASTEXITCODE) { throw "Cannot read ec20eb53:$path" }
    $lines -join [Environment]::NewLine
}
function Project([string]$side, [bool]$before) {
    $wire = Source 'MimicBeamWire' $before
    $projectile = Source 'ProjectileWire' $before
    $protocol = Source 'Protocol' $before
    $constants = [regex]::Matches($protocol, '(?m)^        public const \w+ (?:Magic|Revision|CompatibilityRevision|MaxInnerPayload|EnvelopeSize|DatagramBudget) = [^;]+;').Value
    if ($constants.Count -ne 6) { throw "$side protocol constants" }
    if (!$before) {
        # Instrument only this compilation. Count real frame constructions, not just HeaderOnly.
        $wire = $wire -creplace 'private static bool TryValidateFragment\([^)]*\)\s*\{', '$& W1Probe.Core++;'
        $wire = $wire -creplace 'private static bool TryReadFragment\([^)]*\)\s*\{', '$& W1Probe.Envelopes++;'
        $wire = $wire -creplace 'public sealed class Frame\s*\{', '$& public Frame() { W1Probe.Frames++; }'
    }
    "namespace $side { $projectile } namespace $side { $wire } namespace $side.EtgMultiplayer { static class WireProtocol { $($constants -join [Environment]::NewLine) } }"
}
$probe = @'
using System;
using Old = W1Before.EtgMultiplayer.MimicBeamWire;
using New = W1After.EtgMultiplayer.MimicBeamWire;
using OldVertex = W1Before.EtgMultiplayer.MimicBeamVertex;
using NewVertex = W1After.EtgMultiplayer.MimicBeamVertex;
using Protocol = W1After.EtgMultiplayer.WireProtocol;

public static class W1Probe {
    const byte Rev = Protocol.Revision;
    const int Warm = 256, Runs = 8192;
    internal static int Core, Envelopes, Frames;
    static int checks, fragments, rejected;
    static string context;

    static void Check(bool ok, string why) {
        if (!ok) throw new Exception(context + ": " + why);
        checks++;
    }

    // Exact grid values let us compare decoded content against the source as
    // well as the previous implementation. Every populated vertex is nonzero.
    static Old.Frame Sample(int v, int n) {
        var f = new Old.Frame {
            Sequence=13, EnemyId=7, EmitterSlot=2, SpriteId=31, Collection=23,
            Flags=(byte)(v == 0 ? 0 : 31), X=2, Y=-3, Z=1, Radius=64,
            ScaleX=2, ScaleY=3, ScaleZ=4, Layer=7, Shader=1,
            SortingLayerName="A", SortingOrder=-321, ColorR=9, ColorG=8, ColorB=7, ColorA=6,
            Vertices=new OldVertex[v], Indices=new ushort[n]
        };
        for (int i=0; i<v; i++) f.Vertices[i] = new OldVertex {
            X=(i+1)/64f, Y=-i/64f, Z=2, U=i%2, V=(i+1)%2,
            NX=i%2, NY=-1, NZ=1, R=(byte)i, G=(byte)(i>>8), B=3, A=255
        };
        for (int i=0; i<n; i++) f.Indices[i]=(ushort)(1+i%(v-1));
        return f;
    }

    static bool Same(OldVertex a, NewVertex b) {
        return a.X==b.X && a.Y==b.Y && a.Z==b.Z && a.U==b.U && a.V==b.V
            && a.NX==b.NX && a.NY==b.NY && a.NZ==b.NZ
            && a.R==b.R && a.G==b.G && a.B==b.B && a.A==b.A;
    }

    static void Compare(Old.Frame source, Old.Frame a, New.Frame b, int chunk) {
        int v=source.Vertices.Length, n=source.Indices.Length;
        Check(a.Vertices!=null && a.Indices!=null && b.Vertices!=null && b.Indices!=null
            && a.Vertices.Length==v && a.Indices.Length==n && b.Vertices.Length==v && b.Indices.Length==n,
            "full dimensions, including empty arrays for cease");
        Check(a.BeamId==b.BeamId && a.Sequence==b.Sequence && a.Flags==b.Flags
            && a.SpriteId==b.SpriteId && a.Collection==b.Collection
            && a.X==b.X && a.Y==b.Y && a.Z==b.Z && a.Radius==b.Radius
            && a.ScaleX==b.ScaleX && a.ScaleY==b.ScaleY && a.ScaleZ==b.ScaleZ
            && a.Layer==b.Layer && a.Shader==b.Shader && a.SortingLayerName==b.SortingLayerName
            && a.SortingOrder==b.SortingOrder && a.ColorR==b.ColorR && a.ColorG==b.ColorG
            && a.ColorB==b.ColorB && a.ColorA==b.ColorA, "header");
        for (int i=0; i<v; i++) {
            var expected=chunk<0 || i/44==chunk ? source.Vertices[i] : default(OldVertex);
            if (!Same(expected,b.Vertices[i]) || !Same(a.Vertices[i],b.Vertices[i]))
                throw new Exception(context+" vertex "+i);
        }
        for (int i=0; i<n; i++) {
            int expected=chunk<0 || i/66==chunk ? source.Indices[i] : 0;
            if (b.Indices[i]!=expected || b.Indices[i]!=a.Indices[i])
                throw new Exception(context+" index "+i);
        }
    }

    static New.Frame Read(byte[] p, byte rev, bool expected, out Old.Frame a) {
        New.Frame b;
        int c=Core, e=Envelopes, f=Frames, built=expected ? 1 : 0;
        bool before=Old.TryRead(p,rev,out a);
        bool after=New.TryRead(p,rev,out b);
        Check(before==expected && after==before && (a!=null)==expected && (b!=null)==expected, "TryRead/result");
        Check(Core==c+1 && Envelopes==e+1 && Frames==f+built, "one validation before frame creation");
        Check(Old.Valid(p,rev)==expected && New.Valid(p,rev)==expected, "Valid");
        Check(Core==c+2 && Envelopes==e+2 && Frames==f+2*built, "Valid once");
        f=Frames;
        Check(Old.ValidFragment(p,rev)==expected && New.ValidFragment(p,rev)==expected, "ValidFragment");
        if (p!=null) {
            var storage=new byte[p.Length+30];
            p.CopyTo(storage,17);
            Check(Old.ValidRange(storage,17,p.Length,rev)==expected
                && New.ValidRange(storage,17,p.Length,rev)==expected, "offset 17 with tail");
            Check(Core==c+4 && Envelopes==e+4, "one validation per range");
        }
        Check(Frames==f, "validation constructed a frame");
        return b;
    }

    static void Shape(int v, int n, int count) {
        context=v+"v/"+n+"i";
        var source=Sample(v,n);
        Check(Old.FragmentCount(source)==count, "fragment count");
        var packets=new byte[count][];
        for (int i=0; i<count; i++) packets[i]=Old.Encode(source,Rev,i);
        // Every fragment, including every tail, is legal as the first Whole input.
        for (int first=0; first<count; first++) {
            context=v+"v/"+n+"i fragment "+first;
            Old.Frame a;
            var b=Read(packets[first],Rev,true,out a);
            Compare(source,a,b,first);
            int f=Frames;
            for (int j=count-1; j>=0; j--) {
                var p=packets[j];
                int sv=Math.Min(v,j*44), si=Math.Min(n,j*66);
                int vc=Math.Min(44,v-sv), ic=Math.Min(66,n-si);
                Check(p.Length==104+20*vc+2*ic && p.Length<=1116, "length");
                if (j!=first) {
                    int av,ac,ai,an,bv,bc,bi,bn;
                    Check(Old.ReadInto(p,Rev,a,out av,out ac,out ai,out an), "baseline fill");
                    Check(New.ReadInto(p,Rev,b,out bv,out bc,out bi,out bn), "candidate fill");
                    Check(av==bv && ac==bc && ai==bi && an==bn
                        && bv==sv && bc==vc && bi==si && bn==ic, "independent slice extents");
                }
                Check(Old.MatchesSlice(p,Rev,a) && New.MatchesSlice(p,Rev,b), "match");
            }
            Check(Frames==f, "slice path constructed a frame");
            Compare(source,a,b,-1);
            Check(Old.ValidFrame(a) && New.ValidFrame(b) && New.FragmentCount(b)==count, "reassembled");
            fragments++;
        }
    }

    static void Reject(byte[] p, byte rev) {
        context="existing rejection "+rejected;
        Old.Frame prior;
        Read(p,rev,false,out prior);
        rejected++;
    }

    static void Rejections() {
        // Replay the existing R19A Headers and B03 MeshAndBeam rejection cases.
        var frame=Sample(48,69);
        var tail=Old.Encode(frame,Rev,1);
        Reject(null,Rev);
        Reject(tail,254);
        foreach (int k in new int[] {0,4,6,7,80,86,88,90,92,94,103}) {
            var bad=(byte[])tail.Clone();
            bad[k]^=1;
            Reject(bad,Rev);
        }
        var padded=Old.Encode(frame,Rev,0);
        padded[52]=65;
        Reject(padded,Rev);

        var cease=Old.Encode(Sample(0,0),Rev,0);
        Array.Resize(ref cease,103);
        Reject(cease,Rev);
        var mesh=new Old.Frame { Sequence=1, Collection=1, Flags=1,
            Vertices=new OldVertex[48], Indices=new ushort[72] };
        for (int j=0; j<2; j++) {
            var p=Old.Encode(mesh,Rev,j);
            foreach (int[] edit in new int[][] {new int[]{94,1},new int[]{80,2},
                new int[]{p.Length-2,48},new int[]{119,128}}) {
                var bad=(byte[])p.Clone();
                bad[edit[0]]=(byte)edit[1];
                Reject(bad,Rev);
            }
        }
    }

    static long Measure(Func<bool> work) {
        for (int i=0; i<Warm; i++) if (!work()) throw new Exception("warmup");
        long start=GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<Runs; i++) if (!work()) throw new Exception("measured call");
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }

    static string Allocations() {
        context="allocation";
        var p=Old.Encode(Sample(48,69),Rev,0);
        var storage=new byte[p.Length+30];
        p.CopyTo(storage,17);
        Old.Frame oldTarget;
        var target=Read(p,Rev,true,out oldTarget);
        int f=Frames, c=Core;
        long fragment=Measure(delegate { return New.ValidFragment(p,Rev); });
        long range=Measure(delegate { return New.ValidRange(storage,17,p.Length,Rev); });
        long fill=Measure(delegate {
            int sv,vc,si,ic;
            return New.ReadInto(p,Rev,target,out sv,out vc,out si,out ic);
        });
        long match=Measure(delegate { return New.MatchesSlice(p,Rev,target); });
        Check(Frames==f && Core==c+4*(Warm+Runs), "validation paths");
        Check(fragment==0 && range==0 && fill==0 && match==0,
            "fragment/range/fill/match="+fragment+"/"+range+"/"+fill+"/"+match);
        long readOld=Measure(delegate { Old.Frame a; return Old.TryRead(p,Rev,out a); });
        long readNew=Measure(delegate { New.Frame b; return New.TryRead(p,Rev,out b); });
        long validOld=Measure(delegate { return Old.Valid(p,Rev); });
        long validNew=Measure(delegate { return New.Valid(p,Rev); });
        Check(Frames==f+2*(Warm+Runs) && Core==c+6*(Warm+Runs), "whole paths");
        Check(readOld>0 && readOld==readNew && validOld>0 && validOld==validNew,
            "whole allocation drift: "+readOld+"/"+readNew+" "+validOld+"/"+validNew);
        return "warm="+Warm+" runs="+Runs+" ValidFragment/ValidRange/ReadInto/MatchesSlice="
            +fragment+"/"+range+"/"+fill+"/"+match+" B baseline/current TryRead="+readOld+"/"+readNew
            +" B Valid="+validOld+"/"+validNew+" B";
    }

    public static string Run() {
        Check(Rev==255 && Protocol.CompatibilityRevision==410
            && W1Before.EtgMultiplayer.WireProtocol.Revision==Rev
            && W1Before.EtgMultiplayer.WireProtocol.CompatibilityRevision==Protocol.CompatibilityRevision
            && New.Message==0xBA && New.HeaderSize==104 && New.ChunkVertices==44 && New.ChunkIndices==66,
            "protocol");
        Shape(0,0,1); Shape(4,6,1); Shape(44,66,1); Shape(48,69,2);
        Shape(92,6,3); Shape(4,135,3); Shape(1024,1536,24);
        Rejections();
        string bytes=Allocations();
        return "V8-W1 PASS baseline=ec20eb53 checks="+checks+" failures=0 wire="+Rev
            +" compat="+Protocol.CompatibilityRevision+" fragments="+fragments+" rejected="+rejected
            +" "+bytes;
    }
}
'@
$source = @($probe; Project 'W1Before' $true; Project 'W1After' $false) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+'
[W1Probe]::Run()
