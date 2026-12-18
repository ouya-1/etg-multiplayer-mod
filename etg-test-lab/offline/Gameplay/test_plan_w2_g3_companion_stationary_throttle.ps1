# Offline test: compile the real sender with a recording transport and minimal engine stubs.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$src = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCompanions.cs')
function Slice($start, $end) {
    $a = $src.IndexOf($start)
    $b = $src.IndexOf($end, $a)
    if ($a -lt 0 -or $b -lt 0) { throw "Missing $start or $end" }
    $src.Substring($a, $b - $a)
}
$local = Slice 'private sealed class LocalCompanion' 'private readonly List<LocalCompanion> companionLocalLive'
$channel = Slice 'private void SendCompanionChannel(' 'private void PrepareCompanionDefinition('
$sender = Slice 'private const float CompanionStationaryIntervalSeconds' 'private void RelayCompanionPacket('
$release = Slice 'private void ReleaseLocalCompanions(' 'private void RecoverLocalClones820('
$intervals = ([regex]::Matches($src,'private const float Companion(StateInterval|DefinitionResendSeconds) = [^;]+;')).Value -join "`n"
$code = @"
using System;
using System.Collections.Generic;
namespace UnityEngine { public class Object {} }
public class CompanionProbe {
    struct Vector2 { public float x,y; }
    class CompanionsWire {
        public const int ActorGuidMax=64, OrbitalVariantMax=32, HoverPoseLength=12, MaxRecords=16,
            MaxStateBytes=1024, StateHeader=26, RecordHeaderSize=16, EndsHeader=20;
        public const byte FlagDefinition=128;
        public static int WriteRecord(byte[] packet,int at,uint k,byte f,byte kind,byte clip,
            byte frame,byte angle,byte[] d,int n,float x,float y){return at+RecordHeaderSize+n;}
    }
    class ProjectileWire { public static void WriteUInt32(byte[] p,int a,uint v){} }
    class Time { public static float unscaledTime; }
    const byte CompanionKindHover=4, MsgCompanionState=0x9e, MsgCompanionEnds=0x9f, ProtocolRevision=255;
    uint Magic, companionSequence, origin;
    uint LocalOriginBinding(){return origin;}
    bool IsClient=true, companionEmptyFollowup;
    byte mySlot;
    int myFloor, hostFloorCounter, manualPeer, companionEntryOverflow, companionEntriesSent,
        companionStatesSent, companionEndsSent;
    float companionStateTimer, companionNextDefinitionAt;
    string companionLastEvent;
    List<LocalCompanion> companionLocalLive=new List<LocalCompanion>(), companionPublishable=new List<LocalCompanion>(),
        companionLocalPool=new List<LocalCompanion>();
    List<uint> companionRemovedKeys=new List<uint>();
    List<byte> packets=new List<byte>();
    void SendWorldPacket(byte[] packet,int peer){packets.Add(packet[4]);}
    void BroadcastWorldPacket(byte[] packet){packets.Add(packet[4]);}
    $intervals
    $local
    $channel
    $release
    $sender
    int checks;
    void Check(bool ok,string label){if(!ok)throw new Exception(label); checks++;}
    void Tick(string label,int count){
        int prev=companionStatesSent;
        Time.unscaledTime+=CompanionStateInterval;
        SendCompanionChannel(CompanionStateInterval,true);
        Check(companionStatesSent-prev==count,label);
    }
    public string Run(){
        LocalCompanion e=new LocalCompanion {key=1,kind=4,definition=new byte[12],definitionLength=12,spawnedAt=-5};
        companionLocalLive.Add(e);
        int ticks=(int)(4f/CompanionStateInterval);
        CompanionProbe baseline=new CompanionProbe();
        baseline.companionLocalLive.Add(e);
        for(int i=1;i<=ticks;i++){
            Time.unscaledTime=i*CompanionStateInterval;
            baseline.companionSnapshotCount=-1; // force legacy full sends
            baseline.SendCompanionChannel(CompanionStateInterval,true);
        }
        Check(baseline.companionStatesSent==ticks,"baseline");
        float last=0,max=0;
        for(int i=1;i<=ticks;i++){
            int before=companionStatesSent;
            Time.unscaledTime=i*CompanionStateInterval;
            SendCompanionChannel(CompanionStateInterval,true);
            if(before!=companionStatesSent){
                max=Math.Max(max,Time.unscaledTime-last);
                last=Time.unscaledTime;
            }
        }
        int sent=companionStatesSent;
        Check(ticks==33 && sent>=9 && sent<=12 && max<=0.40f,"stationary");
        companionNextDefinitionAt=100;
        Tick("unchanged",0);
        float now=Time.unscaledTime;
        CanSkipCompanionState(now,mySlot,(uint)myFloor,origin);
        long start=GC.GetAllocatedBytesForCurrentThread();
        int skipped=0;
        for(int i=0;i<10000;i++) if(CanSkipCompanionState(now,mySlot,(uint)myFloor,origin)) skipped++;
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(skipped==10000 && bytes==0,"allocation-free comparison");
        e.position.x++; Tick("position.x",1);
        e.position.y++; Tick("position.y",1);
        e.clip++; Tick("clip",1);
        e.frame++; Tick("frame",1);
        e.flags++; Tick("flags",1);
        e.angle++; Tick("angle",1);
        e.hoverSpriteId++; Tick("hoverSpriteId",1);
        e.hoverTargetGunId++; Tick("hoverTargetGunId",1);
        e.hoverAim++; Tick("hoverAim",1);
        e.hoverRelX++; Tick("hoverRelX",1);
        e.hoverRelY++; Tick("hoverRelY",1);
        e.hoverCreatorKind++; Tick("hoverCreatorKind",1);
        e.hoverCreatorIndex++; Tick("hoverCreatorIndex",1);
        e.definition[0]++; Tick("definition[0]",1);
        e.key++; Tick("key",1);
        e.kind++; Tick("kind",1);
        e.itemId++; Tick("itemId",1);
        e.hoverVisible=false; Tick("visibility",1);
        e.hoverFlipY=true; Tick("flip",1);
        e.guid="new"; Tick("identity",1);
        mySlot++; Tick("owner",1);
        origin++; Tick("binding",1);
        companionNextDefinitionAt=0; Tick("refresh",1);
        e.spawnedAt=Time.unscaledTime; Tick("new",1);
        e.spawnedAt=-5;
        companionLocalLive.Add(new LocalCompanion {key=3}); Tick("count",1);
        companionLocalLive.Reverse(); Tick("order",1);
        companionRemovedKeys.Add(7); Tick("removal",1);
        ReleaseLocalCompanions("test");
        Check(companionSnapshotCount==-1,"reset");
        packets.Clear(); Tick("empty",1);
        Check(packets.Count==2 && packets[0]==0x9e && packets[1]==0x9f,"last removal order");
        Tick("idle",0);
        companionLocalLive.Add(e); Tick("return",1);
        e.definitionUnresolved=true; Tick("unresolved",1);
        Tick("empty followup",1); Tick("silent",0);
        return String.Format("PASS {0} checks; 4s baseline sends={1}, stationary sends={2}, max gap={3:F3}s, comparison bytes/10000={4}",checks,baseline.companionStatesSent,sent,max,bytes);
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[CompanionProbe]::new().Run()
