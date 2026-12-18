#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$src = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCompanions.cs')
function Slice($start,$end) {
    $i=$src.IndexOf($start)
    $j=$src.IndexOf($end,$i)
    if ($i -lt 0 -or $j -le $i) { throw "Missing $start or $end" }
    $src.Substring($i,$j-$i)
}
$local=Slice 'private sealed class LocalCompanion' 'private readonly List<LocalCompanion> companionLocalLive'
$sender=Slice 'private const float CompanionStationaryIntervalSeconds' 'private void SendCompanionEnds('
$body=Slice 'private void SendCompanionState(' 'private void SendCompanionEnds('
$legacy=$body.Replace('SendCompanionState()', 'Legacy()').Replace('LocalCompanion.RentStatePage(size)', 'new byte[size]').Replace('LocalCompanion.ReturnStatePage(packet);','')
if ($legacy.Contains('StatePage(') -or !$legacy.Contains('new byte[size]')) { throw 'Baseline extraction failed' }
$wire=foreach ($name in 'CompanionsWire','PacketSlice','ProjectileWire','MeterWire') {
    $raw=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc "EtgMultiplayer$name.cs")
    $raw.Substring($raw.IndexOf('namespace EtgMultiplayer'))
}
$code=@"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
namespace UnityEngine { public class Object {} }
$($wire -join [Environment]::NewLine)
namespace EtgMultiplayer {
public class PoolProbe {
    struct Vector2 { public float x,y; }
    class Time { public const float unscaledTime=10; }
    class Environment { public const int TickCount=123456; }
    const float CompanionDefinitionResendSeconds=2;
    const byte CompanionKindHover=4, MsgCompanionState=0x9e, ProtocolRevision=255;
    const uint Magic=0x12345678;
    uint companionSequence;
    uint LocalOriginBinding(){return 77;}
    bool IsClient, companionEmptyFollowup;
    byte mySlot=2;
    int myFloor=3, hostFloorCounter=4, manualPeer, companionEntryOverflow, companionEntriesSent, companionStatesSent;
    float companionNextDefinitionAt;
    List<LocalCompanion> companionLocalLive=new List<LocalCompanion>(), companionPublishable=new List<LocalCompanion>();
    List<uint> companionRemovedKeys=new List<uint>();
    $local
    $sender
    $legacy
    byte[][] pages=new byte[2][];
    int count;
    void SendWorldPacket(byte[] packet,int peer){pages[count++]=packet;}
    void BroadcastWorldPacket(byte[] packet){pages[count++]=packet;}
    PoolProbe(){
        for(int i=0;i<20;i++){
            byte[] def=new byte[40];
            for(int j=0;j<40;j++)def[j]=(byte)(65+i);
            companionLocalLive.Add(new LocalCompanion {key=(uint)i+1,kind=1,definition=def,
                definitionLength=40,position=new Vector2{x=i+0.25f,y=-i},clip=3,frame=2,angle=7});
        }
    }
    void Emit(int n,bool definitions,bool legacy){
        count=0;
        IsClient=(n%2)==0;
        companionSnapshotCount=-1;
        companionNextDefinitionAt=definitions?0:100;
        for(int i=0;i<20;i++) companionLocalLive[i].definitionUnresolved=i>=n;
        if(legacy)Legacy(); else SendCompanionState();
    }
    long Measure(bool legacy){
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) Emit(i%20+1,(i/20)%2==0,legacy);
        return GC.GetAllocatedBytesForCurrentThread()-before;
    }
    // Independent little-endian reference, not using either product writer.
    static byte[] Expected(int n,int p,int records,bool defs,uint seq){
        using(var stream=new System.IO.MemoryStream())
        using(var w=new System.IO.BinaryWriter(stream)){
            w.Write(Magic); w.Write((byte)0x9e); w.Write((byte)(n%2==0?2:0));
            w.Write((byte)records); w.Write((byte)255); w.Write(seq);
            w.Write(n%2==0?3:4); w.Write(77); w.Write((ushort)0); w.Write(123456);
            for(int i=p*19;i<p*19+records;i++){
                w.Write(i+1); w.Write((byte)(defs?1:0)); w.Write((byte)1);
                w.Write((byte)3); w.Write((byte)2); w.Write((byte)7);
                w.Write((byte)(defs?40:0)); w.Write(i+0.25f); w.Write((float)(-i));
                if(defs)for(int j=0;j<40;j++)w.Write((byte)(65+i));
            }
            return stream.ToArray();
        }
    }
    public static string Run(){
        PoolProbe old=new PoolProbe(), pool=new PoolProbe();
        int checkedPages=0;
        for(int pass=0;pass<4;pass++)
        for(int n=1;n<=20;n++){
            bool defs=(pass%2)==0;
            old.Emit(n,defs,true); pool.Emit(n,defs,false);
            if(pool.count!=old.count || pool.count!=(defs && n==20?2:1))throw new Exception("pagination");
            for(int p=0;p<pool.count;p++){
                byte[] a=old.pages[p], b=pool.pages[p];
                int records=defs?(p==0?Math.Min(19,n):1):n;
                if(a.Length!=b.Length || b.Length!=26+records*(defs?58:18) || b[4]!=0x9e ||
                    b[6]!=records || !CompanionsWire.IsStateShape(b,255))throw new Exception("shape "+n);
                byte[] reference=Expected(n,p,records,defs,(uint)checkedPages+1);
                for(int j=0;j<a.Length;j++)if(a[j]!=b[j] || reference[j]!=b[j])throw new Exception("byte "+j);
                for(int j=0;j<b.Length;j++)b[j]=0xcc;
                checkedPages++;
            }
        }
        long before=old.Measure(true), after=pool.Measure(false);
        if(before<=0 || after!=0)throw new Exception("allocations "+before+" -> "+after);
        return "PASS 0x9E pages="+checkedPages+" 10000 sends bytes before="+before+" after="+after;
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.PoolProbe]::Run()
