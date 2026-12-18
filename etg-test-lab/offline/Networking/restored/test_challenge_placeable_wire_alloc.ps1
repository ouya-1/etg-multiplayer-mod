#requires -Version 7.0
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$path = 'EtgMultiplayerChallengePlaceableWire.cs'
$before = (git -C $root show "1639cf57:src/$path") -join "`n"
if ($LASTEXITCODE) { throw 'Cannot read baseline' }
$after = Get-Content -Raw (Resolve-EtgmSrc $root $path)
if ($after.Contains('BitConverter.GetBytes(')) { throw 'Temporary arrays remain' }

# Synthetic dependencies shared by both copies. Exercise the limit via MaxRecords.
$fixture = @'
using System;

internal static class WireProtocol {
    public const uint Magic = 0xFACED012u;
    public const int MaxInnerPayload = 1200;
}
internal static class ChallengeRoomWire { public const byte Message = 83; }
internal struct PacketSlice {
    readonly byte[] p;
    public PacketSlice(byte[] bytes) { p = bytes; }
    public int Length { get { return p.Length; } }
    public byte this[int i] { get { return p[i]; } }
    public uint ReadUInt32(int i) { return BitConverter.ToUInt32(p,i); }
    public ushort ReadUInt16(int i) { return BitConverter.ToUInt16(p,i); }
    public float ReadSingle(int i) { return BitConverter.ToSingle(p,i); }
}

internal static class Fixture {
    static W.Record[] data = new W.Record[258];
    static Fixture() {
        float[] values = { 0f, BitConverter.Int32BitsToSingle(int.MinValue),
            float.MinValue, float.MaxValue, -1f, float.Epsilon,
            BitConverter.Int32BitsToSingle(0x7fc12345), float.PositiveInfinity,
            float.NegativeInfinity, float.NaN, -float.Epsilon, 42f };
        for (int i=0; i<data.Length; i++) {
            int j = i == 0 ? 6 : 0;
            data[i] = new W.Record {
                Id=uint.MaxValue-(uint)i, Generation=(uint)i+1, Room=-17,
                LocationX=int.MinValue, LocationY=int.MaxValue, CatalogId=ushort.MaxValue,
                Variant=(ushort)i, HammerId=0xABCD, Type=3, Mode=2, Flags=7, Phase=1,
                X=values[j], Y=values[j+1], Z=values[j+2], StateTimer=values[j+3],
                TriggerTimer=values[j+4], DisabledTimer=values[j+5]
            };
        }
    }
    public static byte[] Packet(int start,int n,uint sequence) {
        return W.Write(sequence,255,data,start,n);
    }
    public static Type Error(int start,int n) {
        try { Packet(start,n,1); return null; } catch(Exception ex) { return ex.GetType(); }
    }
    public static long Bytes(int n) {
        byte[] last = null;
        for (int i=0;i<2048;i++) last=Packet(1,n,1);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<10000;i++) last=Packet(1,n,1);
        long result=GC.GetAllocatedBytesForCurrentThread()-start;
        GC.KeepAlive(last);
        return result;
    }
}
'@
$driver = @'
using System;
using A = Before.Fixture;
using B = After.Fixture;
using Old = Before.EtgMultiplayer.ChallengePlaceableWire;
using New = After.EtgMultiplayer.ChallengePlaceableWire;

public static class PlaceableTest {
    static void Check(bool ok,string msg) { if (!ok) throw new Exception(msg); }
    static void Same(byte[] a,byte[] b) {
        Check(a.Length==b.Length,"length");
        for(int i=0;i<a.Length;i++) Check(a[i]==b[i],"offset "+i);
    }
    static void Valid(byte[] p,bool expected) {
        Check(Old.Valid(p,255)==expected && New.Valid(p,255)==expected,"valid "+p.Length);
    }
    public static void Run() {
        int max=Old.MaxRecords;
        foreach(int n in new int[]{0,1,2,max,max+1,255,256}) {
            byte[] a=A.Packet(1,n,uint.MaxValue), b=B.Packet(1,n,uint.MaxValue);
            Same(a,b);
            Valid(b,n>0 && n<=max);
            byte[] other=B.Packet(1,n,uint.MaxValue);
            for(int i=0;i<b.Length;i++) b[i]^=255;
            Same(a,other);
            Same(a,B.Packet(1,n,uint.MaxValue));
            Array.Resize(ref other,a.Length-1); Valid(other,false);
            Array.Resize(ref other,a.Length+1); Valid(other,false);
        }
        Same(A.Packet(0,2,1),B.Packet(0,2,1));
        Valid(B.Packet(0,2,1),false);
        Same(A.Packet(1,1,0),B.Packet(1,1,0));
        Valid(B.Packet(1,1,0),false);
        foreach(int[] pair in new int[][] {new int[]{-1,1},new int[]{257,2},new int[]{0,-1}}) {
            Type error=A.Error(pair[0],pair[1]);
            Check(error!=null && error==B.Error(pair[0],pair[1]),"bounds");
        }
        foreach(int n in new int[]{0,1,max}) {
            long oldBytes=A.Bytes(n), newBytes=B.Bytes(n);
            Console.WriteLine("{0} records: {1} -> {2} B/packet",n,oldBytes/10000m,newBytes/10000m);
            Check(newBytes<oldBytes,"no allocation saving");
        }
    }
}
'@
$code = $driver
foreach ($name in 'Before','After') {
    $source = if ($name -eq 'Before') { $before } else { $after }
    $code += "`nnamespace $name {`n$source`n}`nnamespace $name { using W = $name.EtgMultiplayer.ChallengePlaceableWire;`n$fixture`n}"
}
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[PlaceableTest]::Run()
'PASS'
