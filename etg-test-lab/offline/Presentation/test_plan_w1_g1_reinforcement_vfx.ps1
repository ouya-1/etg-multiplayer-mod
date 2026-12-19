#requires -Version 7
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$vfx = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerReinforcementVfx.cs') -Raw
$wire = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerReinforcementVfxWire.cs') -Raw
$idle = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerIdleBroadcastCadence.cs') -Raw
function Section($body, $first, $last) {
    $a = $body.IndexOf($first)
    $b = $body.IndexOf($last, $a)
    $body.Substring($a, $b - $a)
}
$prepare = Section $vfx 'private IdleBroadcastCadence reinforcementBroadcast' 'private double reinforcementClockOffset'
$reset = Section $vfx 'reinforcementBroadcast = default' 'reinforcementAudioWake = false;'
$tick = Section $vfx 'private void TickReinforcementVfx' 'private void HandleReinforcementVfx'
if ($tick -match 'ToArray\(|new ReinforcementVfxWire.Snapshot' -or
    !$tick.Contains('PrepareReinforcementSnapshot(Time.unscaledTime, Time.timeScale)') -or
    !$tick.Contains('Encode(snapshot, records.Count, start, ProtocolRevision)')) { throw 'Tick integration' }
$encoder = Section $wire 'public static class ReinforcementVfxWire' 'public static bool TryRead'
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Linq;
using R = EtgMultiplayer.ReinforcementVfxWire.Record;
$idle
namespace EtgMultiplayer {
static class WireProtocol { public const int MaxInnerPayload = 156; public const uint Magic = 42; }
static class ProjectileWire {
    public static void WriteUInt32(byte[] d,int i,uint n) { BitConverter.GetBytes(n).CopyTo(d,i); }
    public static void WriteUInt16(byte[] d,int i,ushort n) { BitConverter.GetBytes(n).CopyTo(d,i); }
    public static void WriteSingle(byte[] d,int i,float n) { BitConverter.GetBytes(n).CopyTo(d,i); }
}
$encoder
}
public class G1Fixture {
    readonly List<R> reinforcementSnapshotRecords = new List<R>();
    $prepare
    int checks;
    void Check(bool ok,string name) {
        if (!ok) throw new Exception(name);
        checks++;
    }
    void Reset() {
        $reset
        reinforcementAudioWake = false;
    }
    public string Run() {
        List<R> list = reinforcementSnapshotRecords;
        PrepareReinforcementSnapshot(0,1);
        Check(!PrepareReinforcementSnapshot(.4f,1),"idle");
        reinforcementAudioWake = true;
        Check(PrepareReinforcementSnapshot(.401f,1) && !reinforcementAudioWake,"audio first");
        R a = new R { AudioSequence=1, Frames=12, Fps=24 };
        list.Add(a);
        Check(PrepareReinforcementSnapshot(.402f,1),"start");
        list.Clear();
        Check(PrepareReinforcementSnapshot(.403f,1),"terminal");
        Check(PrepareReinforcementSnapshot(.404f,1),"terminal retry");
        list.Add(a);
        Check(PrepareReinforcementSnapshot(.405f,1),"restart");
        a.Phase++; list[0]=a;
        Check(!PrepareReinforcementSnapshot(.406f,1),"continuous phase");
        a.X++; list[0]=a;
        Check(PrepareReinforcementSnapshot(.4065f,1),"transform change");
        reinforcementAudioWake=true;
        Check(PrepareReinforcementSnapshot(.407f,1),"active audio wake");
        a.AudioSequence++; list[0]=a;
        Check(PrepareReinforcementSnapshot(.408f,1),"sequence");
        a.Paused=true; list[0]=a;
        Check(PrepareReinforcementSnapshot(.409f,1),"pause");
        Check(PrepareReinforcementSnapshot(.410f,.5f),"rate");
        a.RoomX++; list[0]=a;
        Check(PrepareReinforcementSnapshot(.411f,.5f),"room x");
        a.RoomY++; list[0]=a;
        Check(PrepareReinforcementSnapshot(.412f,.5f),"room y");
        a.Kind++; list[0]=a;
        Check(PrepareReinforcementSnapshot(.413f,.5f),"kind");
        list.Add(new R { AudioSequence=3 });
        Check(PrepareReinforcementSnapshot(.414f,.5f),"count");
        list.Reverse();
        Check(PrepareReinforcementSnapshot(.415f,.5f),"order");
        list.Add(new R { AudioSequence=4 });
        PrepareReinforcementSnapshot(.416f,.5f);
        R[] buffer=reinforcementOutgoing.Records;
        for(int n=3;n>=0;n--) {
            if(n<3) list.RemoveAt(n);
            PrepareReinforcementSnapshot(.420f,.5f);
            var exact=new ReinforcementVfxWire.Snapshot { Records=list.ToArray(),TimeScale=.5f };
            for(int start=0;start<Math.Max(1,n);start+=ReinforcementVfxWire.MaxRecords) {
                byte[] data=ReinforcementVfxWire.Encode(reinforcementOutgoing,n,start,255);
                Check(BitConverter.ToUInt16(data,12)==n && data.SequenceEqual(
                    ReinforcementVfxWire.Encode(exact,start,255)),"chunk bytes");
            }
            Check(buffer==reinforcementOutgoing.Records,"retained");
        }
        list.Add(a);
        PrepareReinforcementSnapshot(1,.5f);
        Reset();
        Check(PrepareReinforcementSnapshot(1.001f,.5f),"reset");
        int sends=0;
        long begin=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<60;i++) {
            var old=new ReinforcementVfxWire.Snapshot { Records=list.ToArray() };
            GC.KeepAlive(old);
        }
        long before=GC.GetAllocatedBytesForCurrentThread()-begin;
        begin=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<60;i++) {
            a.Phase++; list[0]=a;
            if(PrepareReinforcementSnapshot(2+i*.003f,.5f)) sends++;
        }
        long after=GC.GetAllocatedBytesForCurrentThread()-begin;
        Check(sends>=3 && sends<=4,"20Hz");
        Check(before>0 && after==0,"snapshot allocations");
        return "PASS "+checks+" checks, 0 failed; 60 frames (3 ms/frame) sends 60 -> "+sends+
            "; warmed snapshot preparation (excluding packets) bytes "+before+" -> "+after;
    }
}
}
"@
[EtgMultiplayer.G1Fixture]::new().Run()
