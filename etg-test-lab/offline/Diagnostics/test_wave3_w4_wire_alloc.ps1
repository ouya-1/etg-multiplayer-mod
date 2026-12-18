$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$fileName, [string]$revision) {
    if ($revision) {
        $tree = git --no-optional-locks -c core.fsmonitor=false --no-pager -C ((Join-Path $PSScriptRoot '../../..')) ls-tree -r --name-only $revision -- src
        if ($LASTEXITCODE) { throw "Cannot list src at $revision" }
        $hits = @($tree | Where-Object { [IO.Path]::GetFileName($_) -eq $fileName })
    } else {
        $hits = @(Get-ChildItem -LiteralPath (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src') -Recurse -File -Force -Filter $fileName | ForEach-Object FullName)
    }
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0]
}
Push-Location (Join-Path $PSScriptRoot '../../..')
try {
$f='EtgMultiplayerPlayerItemPoofWire.cs','EtgMultiplayerDemonFaceWaterWire.cs','EtgMultiplayerProjectileDescriptorWire.cs','NpcTradeWire.cs'
# Compile only encoder portions. Protocol and codec dependencies are fixture constants.
$code = @'
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Linq;
'@
foreach ($ns in 'Before','After') {
    $code += " `nnamespace $ns {`n" + @'
static class WireProtocol { public const uint Magic = 0x4D475445u; public const int MaxInnerPayload = 1200; }
static class NpcTradeCodec {
    public const int MaxBytes = 65536;
    public static void Require(bool ok, string message) { if (!ok) throw new ArgumentException(message); }
}
'@
    foreach ($p in $f) {
        if ($ns -eq 'Before') {
            $path = Resolve-EtgmSrc $p '232b292c'
            $s = (git show "232b292c:$path") -join "`n"
            if ($LASTEXITCODE) { throw $p }
        } else {
            $s = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $p)
            if ($s.Contains('BitConverter.GetBytes(')) { throw $p }
        }
        $s = $s.Replace("`r",'') -replace '(?s)^.*?namespace EtgMultiplayer\s*\{',''
        if ($p -match 'NpcTrade') {
            $s = $s.Remove($s.IndexOf('    // Reassembly'))
            $s = $s.Remove($s.IndexOf('public static bool Complete'), $s.IndexOf('public static List<byte[]> Encode') - $s.IndexOf('public static bool Complete'))
            # Fix transfer identity in both copies so every header byte is comparable.
            $s = $s.Replace('Guid.NewGuid()', 'new Guid("01234567-89ab-cdef-0123-456789abcdef")')
        } else {
            $s = ($s -split '\n        (?:public|internal) static bool Valid(?:ate|\()')[0] + "`n    }"
        }
        $code += "`n$s`n"
    }
    $code += @'
static class Fixture {
    static PlayerItemPoofWire.Record[] records = Enumerable.Repeat(
        new PlayerItemPoofWire.Record { itemId=uint.MaxValue, eventSeq=1, field=new string('_',24), y=-42, z=float.MaxValue },
        PlayerItemPoofWire.MaxRecords).ToArray();
    public static byte[] Poof(float x, byte slot, int count) {
        records[0].x=x;
        return PlayerItemPoofWire.Build(slot, records, 0, count, 255);
    }
    public static byte[] Water(float x, int id) {
        return DemonFaceWaterWire.Build(new DemonFaceWaterEvent {
            Id=id, Sequence=uint.MaxValue, X=x, Y=-x, Slot=3, Request=id<0 },255);
    }
    public static byte[] Descriptor(ushort owner, uint id) {
        return ProjectileDescriptorWire.BuildTerminalDefinition(0xDEADBEEFu, 255, owner, id, uint.MaxValue);
    }
    public static List<byte[]> Trade(byte[] payload) {
        return NpcTradeWire.Encode(NpcTradeWire.Reply,NpcTradeCommand.Deferred,payload);
    }
}
}
'@
}
$code += @'
public static class Wave3W4 {
    static void Compare(Func<byte[]> old, Func<byte[]> now) {
        byte[] expected=old(), actual=now(), again=now();
        if(expected==null && actual==null && again==null) return;
        if(!expected.SequenceEqual(actual) || !expected.SequenceEqual(again)) throw new Exception("bytes");
        actual[0]^=255;
        if(!expected.SequenceEqual(again)) throw new Exception("alias");
    }
    static long Measure(Func<object> encode) {
        for(int i=0;i<64;i++) GC.KeepAlive(encode());
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1000;i++) GC.KeepAlive(encode());
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Bench(string name,Func<object> old,Func<object> now) {
        long a=Measure(old), b=Measure(now);
        Console.WriteLine("{0} B/1000: {1} -> {2}",name,a,b);
        if(b>=a) throw new Exception(name);
    }
    public static void Run() {
        foreach(float x in new float[]{0f,BitConverter.Int32BitsToSingle(int.MinValue),-2.5f,float.MinValue,float.MaxValue,
            float.Epsilon,BitConverter.Int32BitsToSingle(0x7fc12345),float.PositiveInfinity,float.NegativeInfinity}) {
            foreach(int id in new int[]{int.MinValue,-1,0,int.MaxValue})
                Compare(()=>Before.Fixture.Water(x,id),()=>After.Fixture.Water(x,id));
            foreach(int n in new int[]{-1,0,1,Before.PlayerItemPoofWire.MaxRecords,Before.PlayerItemPoofWire.MaxRecords+1})
                foreach(byte slot in new byte[]{0,3,4})
                    Compare(()=>Before.Fixture.Poof(x,slot,n),()=>After.Fixture.Poof(x,slot,n));
        }
        foreach(ushort owner in new ushort[]{0,1,0xabcd,65535})
            foreach(uint id in new uint[]{0,1,uint.MaxValue})
                Compare(()=>Before.Fixture.Descriptor(owner,id),()=>After.Fixture.Descriptor(owner,id));
        foreach(int len in new int[]{19,20,1099,1100,1101,2200,65536,65537}) {
            byte[] payload=new byte[len];
            new Random(7).NextBytes(payload);
            List<byte[]> a=null,b=null;
            try { a=Before.Fixture.Trade(payload); } catch(ArgumentException) {}
            try { b=After.Fixture.Trade(payload); } catch(ArgumentException) {}
            if(a==null && b==null && (len<20 || len>65536)) continue;
            if(a.Count!=b.Count) throw new Exception("count");
            var repeat=After.Fixture.Trade(payload);
            payload[0]^=255;
            for(int i=0;i<a.Count;i++) {
                if(!a[i].SequenceEqual(b[i])) throw new Exception("chunk");
                b[i][0]^=255;
                if(!a[i].SequenceEqual(repeat[i])) throw new Exception("alias");
            }
        }
        byte[] input=new byte[1101];
        Bench("Poof",()=>Before.Fixture.Poof(-1,3,1),()=>After.Fixture.Poof(-1,3,1));
        Bench("Water",()=>Before.Fixture.Water(-1,-1),()=>After.Fixture.Water(-1,-1));
        Bench("Descriptor",()=>Before.Fixture.Descriptor(2,1),()=>After.Fixture.Descriptor(2,1));
        Bench("Trade",()=>Before.Fixture.Trade(input),()=>After.Fixture.Trade(input));
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[Wave3W4]::Run()
} finally { Pop-Location }
