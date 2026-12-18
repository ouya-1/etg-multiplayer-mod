#requires -Version 7.0
# Capacity only: 16 synthetic kind-2 records carry item 65. This does not
# exercise native Knife Shield discovery, rendering, throw or retirement.
$ErrorActionPreference = 'Stop'
function Resolve-GameplaySourceLeaf([string]$directory,[string]$leaf) {
    if ($leaf -notmatch '^EtgMultiplayer[A-Za-z0-9_]+\.cs$') { throw "Unexpected source leaf: $leaf" }
    $hit = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($hit.Count -ne 1) { throw "Expected one current source $leaf; found $($hit.Count)" }
    $hit[0].FullName
}

$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$product = Get-Content -Raw -LiteralPath (Join-Path $src 'Gameplay/Combat/EtgMultiplayerCompanions.cs')
function Section([string]$from, [string]$to) {
    $a = $product.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $from" }
    $b = $product.IndexOf($to, $a, [StringComparison]::Ordinal)
    if ($b -le $a) { throw "Missing $to" }
    $product.Substring($a, $b - $a)
}
$local = Section 'private sealed class LocalCompanion' 'private readonly List<LocalCompanion> companionLocalLive'
$sender = Section 'private const float CompanionStationaryIntervalSeconds' 'private void RelayCompanionPacket('
$wire = foreach ($name in 'CompanionsWire','PacketSlice','ProjectileWire') {
    $raw = Get-Content -Raw -LiteralPath (Resolve-GameplaySourceLeaf $src "EtgMultiplayer$name.cs")
    $raw.Substring($raw.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal))
}
$protocol = Get-Content -Raw -LiteralPath (Join-Path $src 'Networking/EtgMultiplayerProtocol.cs')
$constants = foreach ($name in 'EnvelopeSize','DatagramBudget','Revision','Magic') {
    $m = [regex]::Match($protocol, "public const (int|uint|byte) $name = (0x[\da-fA-F]+|\d+);")
    if (!$m.Success) { throw "Missing protocol constant $name" }
    $m.Value
}

# Compile the actual page planner, sender, end sender and both validators in memory.
$code = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace UnityEngine { public class Object {} }
$($wire -join [Environment]::NewLine)
namespace EtgMultiplayer {
public class Capacity13 {
    $($constants -join [Environment]::NewLine)
    struct Vector2 { public float x, y; }
    class Time { public const float unscaledTime=10; }
    const float CompanionDefinitionResendSeconds=2;
    const byte CompanionKindHover=CompanionsWire.KindHover, MsgCompanionState=CompanionsWire.MsgState,
        MsgCompanionEnds=CompanionsWire.MsgEnds, ProtocolRevision=Revision;
    uint companionSequence;
    uint LocalOriginBinding() { return 77; }
    bool IsClient, companionEmptyFollowup;
    byte mySlot=2;
    int myFloor=3, hostFloorCounter=4, manualPeer, companionEntryOverflow,
        companionEntriesSent, companionStatesSent, companionEndsSent;
    float companionNextDefinitionAt;
    List<LocalCompanion> companionLocalLive=new List<LocalCompanion>(), companionPublishable=new List<LocalCompanion>();
    List<uint> companionRemovedKeys=new List<uint>();
    List<byte[]> pages=new List<byte[]>();
    void SendWorldPacket(byte[] packet,int peer) { pages.Add((byte[])packet.Clone()); }
    void BroadcastWorldPacket(byte[] packet) { pages.Add((byte[])packet.Clone()); }
    $local
    $sender

    static void Check(bool ok, string message) { if(!ok) throw new Exception(message); }
    static bool Shape(byte[] b,bool ends) {
        byte[] envelope=new byte[EnvelopeSize+b.Length];
        Array.Copy(b,0,envelope,EnvelopeSize,b.Length);
        PacketSlice slice=new PacketSlice(envelope,EnvelopeSize,b.Length);
        bool full=ends ? CompanionsWire.IsEndsShape(b,Revision) : CompanionsWire.IsStateShape(b,Revision);
        bool range=ends ? CompanionsWire.IsEndsShapeSlice(slice,Revision) : CompanionsWire.IsStateShapeSlice(slice,Revision);
        Check(full==range,"validator disagreement");
        return full;
    }
    static void CheckRecord(byte[] b,int index,int ordinal,bool actor) {
        uint key; byte kind; int clip,frame,angle,id; string guid;
        Check(CompanionsForTest.StateEntry(b,index,out key,out kind,out clip,out frame,out angle,out guid,out id),
            "decode "+ordinal);
        Check(key==ordinal+1 && angle==(ordinal*16)%256,"order or angle "+ordinal);
        if(actor) Check(kind==CompanionsWire.KindActor && guid==new string('a',40),"actor identity");
        else Check(kind==CompanionsWire.KindOrbital && id==(ordinal<16?65:100+ordinal),"orbital identity");
    }
    static byte[] Single(int n,bool actors) {
        uint[] keys=new uint[n]; byte[] kinds=new byte[n], angles=new byte[n], zeros=new byte[n];
        bool[] defs=new bool[n]; int[] ids=new int[n]; string[] guids=new string[n];
        for(int i=0;i<n;i++) {
            keys[i]=(uint)i+1; kinds[i]=actors?CompanionsWire.KindActor:CompanionsWire.KindOrbital;
            angles[i]=(byte)((i*16)%256); defs[i]=true; ids[i]=i<16?65:100+i;
            if(actors) guids[i]=new string('a',40);
        }
        return CompanionsForTest.BuildStateForTest(2,Revision,n,keys,kinds,zeros,zeros,angles,defs,guids,ids);
    }
    void Sender(int n,bool actors) {
        IsClient=n%2==0;
        int accepted=Math.Min(n,CompanionsWire.MaxRecords);
        for(int i=0;i<n;i++) {
            byte[] d=actors?System.Text.Encoding.ASCII.GetBytes(new string('a',40)):BitConverter.GetBytes(i<16?65:100+i);
            companionLocalLive.Add(new LocalCompanion { key=(uint)i+1, kind=actors?CompanionsWire.KindActor:CompanionsWire.KindOrbital,
                angle=(byte)((i*16)%256), definition=d, definitionLength=d.Length });
            companionRemovedKeys.Add((uint)i+1);
        }
        SendCompanionState();
        SendCompanionEnds();
        Check(companionEntryOverflow==(n>accepted?1:0) && companionSnapshotCount==accepted,"sender cap");
        int states=0,ends=0; uint seq=0;
        foreach(byte[] p in pages) {
            bool ending=p[4]==MsgCompanionEnds;
            Check(Shape(p,ending) && p.Length+EnvelopeSize<=DatagramBudget && p[6]>0 && p[6]<=20,"compatibility page");
            Check(BitConverter.ToUInt32(p,8)==++seq && BitConverter.ToUInt32(p,0)==Magic,"sequence/header");
            for(int j=0;j<p[6];j++) {
                if(ending) Check(CompanionsForTest.EndsKey(p,j)==++ends,"end key");
                else CheckRecord(p,j,states++,actors);
            }
        }
        Check(states==accepted && ends==accepted && companionEntriesSent==accepted,"truncation or duplicate");
        Check(pages.Count==4 && pages[0][6]==(actors?19:20) && pages[2][6]==20,"page boundaries");
    }
    public static string Run() {
        Check(CompanionsWire.MaxRecords==32 && CompanionsWire.MaxStateBytes+EnvelopeSize==DatagramBudget &&
            DatagramBudget<=1200 && CompanionsWire.StateHeader==26 && CompanionsWire.RecordHeaderSize==18,"contract");
        for(int n=21;n<=32;n++) {
            byte[] p=Single(n,false);
            Check(Shape(p,false) && p[6]==n && p.Length==26+22*n && p.Length+EnvelopeSize<=DatagramBudget,"single "+n);
            for(int i=0;i<n;i++) CheckRecord(p,i,i,false);
            new Capacity13().Sender(n,false);
        }
        Check(!Shape(Single(33,false),false),"oversized count");
        Check(!Shape(Single(20,true),false),"oversized bytes");
        uint[] keys=new uint[33]; for(int i=0;i<33;i++) keys[i]=(uint)i+1;
        Check(!Shape(CompanionsForTest.BuildEndsForTest(2,Revision,keys),true),"oversized ends");
        Array.Resize(ref keys,32);
        Check(Shape(CompanionsForTest.BuildEndsForTest(2,Revision,keys),true),"32 ends");
        new Capacity13().Sender(32,true);
        new Capacity13().Sender(33,false);
        new Capacity13().Sender(64,false);
        return "PASS #13: single wire 21..32 (32=730+36 B), compat pages 20+12, GUID 19+13, ends, cap 33/64 -> 32";
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.Capacity13]::Run()
