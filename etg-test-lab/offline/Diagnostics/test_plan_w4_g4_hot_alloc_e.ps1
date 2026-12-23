# PowerShell 7: compile the actual scratch helper and encoder paths, without Unity.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) src
function ReadSrc($name) {
    $file = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter "$name.cs")
    if ($file.Count -ne 1) { throw "Expected one production source for $name, found $($file.Count)" }
    [IO.File]::ReadAllText($file[0].FullName)
}
foreach ($name in 'GullOutro','HelicopterDeath','InstantSingleVisual','ChallengeCircle') {
    if ((ReadSrc "EtgMultiplayer$name") -match '\.ToArray\(') { throw "ToArray in $name" }
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
function Read-SourceType($file, $type) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadSrc $file)).GetRoot()
    $types = @($root.Members.Members | Where-Object { $_.Identifier.ValueText -ceq $type })
    if ($types.Count -ne 1) { throw "Expected one $type in $file; found $($types.Count)" }
    $types[0]
}
function Get-MemberNode($type, $name) {
    $nodes = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($nodes.Count -ne 1) { throw "Expected one $name on $($type.Identifier); found $($nodes.Count)" }
    $nodes[0]
}
function Assert-Path($type, $member, [string[]]$expected) {
    $tokens = (Get-MemberNode $type $member).DescendantTokens().Text -join ''
    foreach ($part in $expected) {
        if (!$tokens.Contains($part)) { throw "Missing $member wiring: $part" }
    }
}
$gullHost = Read-SourceType EtgMultiplayerMeduziCorpse EtgMultiplayerPlugin
$helper = (Get-MemberNode $gullHost VisualWireScratch).ToString()
$port = Get-MemberNode $gullHost GullOutroPort
$playback = Read-SourceType EtgMultiplayerGullOutro GullOutroPlayback
Assert-Path $gullHost TickGullOutro 'GullOutroPlayback.TickGullOutro(newGullOutroPort(this));'
Assert-Path $playback TickGullOutro @('parts=port.SampleParts;parts.Clear();',
    'Parts=port.CopyParts(parts)},WireProtocol.Revision)')
Assert-Path $port SampleParts 'returnowner.gullOutroTailState.gullSampleParts;'
Assert-Path $port CopyParts 'returnowner.gullOutroTailState.gullPartBuffer.Copy(parts);'
$g = (ReadSrc EtgMultiplayerGullOutroWire) -replace '(?s)public sealed class Assembler.*','} }'
$h = (ReadSrc EtgMultiplayerHelicopterDeathWire) -replace '(?s)public static bool TryRead\(.*?(?=private static bool ValidFrame\()', ''
$v = (ReadSrc InstantSingleVisualWire) -replace '(?s)internal static bool Valid\(.*','} }'
$c = (ReadSrc EtgMultiplayerChallengeCircleWire) -replace '(?s)internal static bool TryRead\(.*?(?=private static void WriteHeader\()', ''
$code = @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Linq;
using G = EtgMultiplayer.GullOutroWire;
using H = EtgMultiplayer.HelicopterDeathWire;
using V = EtgMultiplayer.InstantSingleVisualWire;
using C = EtgMultiplayer.ChallengeCircleWire;
namespace EtgMultiplayer {
static class WireProtocol { public const uint Magic=0x4D475445; public const int MaxInnerPayload=1164; }
struct Vector3 { public float x,y,z; }
struct Quaternion { public float x,y,z,w; }
struct Color { public float r,g,b,a; }
static class ProjectileWire {
    internal static void WriteSingle(byte[] b,int i,float f) { BitConverter.TryWriteBytes(b.AsSpan(i),f); }
}
public static class AllocationCheck {
'@
$code += $helper
$code += @'
    // Retain every encoded packet, including repeated uses of each length.
    static void Check<T>(string name, int max, Func<int,T> item, Func<T[],byte[][]> encode, bool reuseList)
    {
        var cache = new VisualWireScratch<T>(max);
        var list = new List<T>();
        var expected = new List<byte[]>();
        var actual = new List<byte[]>();
        for(int i=0;i<5*(max+1);i++) {
            int n=i%(max+1);
            list.Clear();
            for(int j=0;j<n;j++) list.Add(item(i+j));
            expected.AddRange(encode(list.ToArray()));
            T[] current=cache.Get(n);
            if(typeof(T)==typeof(V.Pose)) {
                for(int j=0;j<n;j++) current[j]=list[j];
            } else current=cache.Copy(list);
            actual.AddRange(encode(current));
        }
        if(actual.Count!=expected.Count) throw new Exception(name);
        for(int i=0;i<actual.Count;i++)
            if(!actual[i].SequenceEqual(expected[i])) throw new Exception(name+" packet "+i);
        // Isolate changed staging allocations. Exclude identical payload, record and encoder costs.
        T value=item(1);
        long[] bytes=new long[2];
        for(int mode=0;mode<2;mode++) {
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<10000;i++) {
                List<T> src=mode==0 && reuseList ? new List<T>() : list;
                src.Clear();
                int n=i%(max+1);
                for(int j=0;j<n;j++) src.Add(value);
                if(typeof(T)==typeof(V.Pose)) {
                    T[] poses=mode==0 ? new T[n] : cache.Get(n);
                    for(int j=0;j<n;j++) poses[j]=src[j];
                    GC.KeepAlive(poses);
                } else GC.KeepAlive(mode==0 ? src.ToArray() : cache.Copy(src));
            }
            bytes[mode]=GC.GetAllocatedBytesForCurrentThread()-start;
        }
        if(bytes[1]>=bytes[0]) throw new Exception(name+" no improvement");
        Console.WriteLine("{0} retained={1} frames=10000 staging bytes {2} -> {3}",name,actual.Count,bytes[0],bytes[1]);
    }
    public static void Run() {
        Check("GullOutro",102,i=>new G.Part{Id=(byte)(i%102),Collection=1,X=i},
            a=>G.Encode(new G.Frame{Sequence=1,Parts=a},255),true);
        Check("HelicopterDeath",16,i=>new H.Record{sequence=1,channel=1,x=i,clip="death"},
            a=>new[]{H.Encode(new H.Frame{Sequence=1,Records=a},255)},true);
        Check("InstantSingleVisual",4,i=>new V.Call{Kind=1,Duration=i},
            a=>new[]{V.Build(new V.Frame{Sequence=1,Calls=a,Poses=new V.Pose[0]},255)},true);
        Check("InstantSingleVisual.Poses",16,i=>new V.Pose{Height=i},
            a=>new[]{V.Build(new V.Frame{Sequence=1,Calls=new V.Call[0],Poses=a},255)},false);
        Check("ChallengeCircle",284,i=>(uint)i+1,
            a=>new[]{C.WriteLinks(255,new C.LinkWave{ProjectileIds=a})},false);
    }
}
}
'@
foreach ($source in $g,$h,$v,$c) { $code += $source.Substring($source.IndexOf('namespace EtgMultiplayer')) }
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5' -IgnoreWarnings -WarningAction SilentlyContinue
[EtgMultiplayer.AllocationCheck]::Run()
