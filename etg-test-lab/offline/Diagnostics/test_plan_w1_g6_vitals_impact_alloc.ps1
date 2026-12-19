#requires -Version 7
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$wire = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerVitalsEquipmentWire.cs')
$v = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerVitals.cs')
$f = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCompatProjectileImpactVfx.cs')
function Slice($s,$a,$b) {
    $start = $s.IndexOf($a)
    $end = $s.IndexOf($b,$start)
    if ($start -lt 0 -or $end -le $start) { throw "Missing slice: $a" }
    $s.Substring($start,$end-$start)
}
$fx = Slice $f 'internal static class CompatProjectileImpactVfxKind' 'internal sealed class CompatProjectileImpactVfxSenderState'
$send = Slice $f 'private byte[] impactVfxScratch' 'private void HandleCompatProjectileImpactVfxUplink'
$read = Slice $v 'private PlayerVitals ReadVitalsNetworkRecord' 'private static PlayerVitals ReadVitalsCore'
if ($v -notmatch '(?s)void ResetVitalsSession\(\).*?vitalsEquipment.Clear\(\)' -or
    !$f.Contains('RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);')) { throw 'Reset/relay wiring' }
Add-Type -CompilerOptions '/langversion:5','/optimize+' -TypeDefinition @"
$wire
namespace EtgMultiplayer {
using System.Runtime.InteropServices;
using System.Collections.Generic;
using W = VitalsEquipmentWire;
class CompatPickupWireMap {}
static class CompatEquipmentRefs {
    internal static string MapText(CompatPickupWireMap m,string t,bool encode) { return t; }
}
static class WireProtocol { internal const uint Magic=0x4D475445; }
$fx
public class G6Probe {
    const byte ProtocolRevision=255;
    const int manualPeer=1, VitalsCoreSize=4, VitalsRecordSize=52;
    bool IsClient;
    int sends, checks;
    byte[] output=new byte[48];
    void SendWorldPacket(byte[] p,int peer) { BroadcastWorldPacket(p); }
    void BroadcastWorldPacket(byte[] p) { sends++; Array.Copy(p,output,48); }
    $send
    class PlayerVitals {
        internal uint equipmentRevision;
        internal W.Page equipmentPage;
        internal bool equipmentComplete;
        internal string equipText;
    }
    Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
    Dictionary<int,W.Assembly> vitalsEquipment=new Dictionary<int,W.Assembly>();
    string[] recordedSlotEquipment=new string[4];
    CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
    PlayerVitals ReadVitalsCore(byte[] p,int off,string t,PlayerVitals reuse) { return reuse ?? new PlayerVitals(); }
    $read
    void Check(bool ok,string label) { if(!ok) throw new Exception(label); checks++; }
    public string Run() {
        byte[] p=new byte[52];
        string list=new string('1',35)+",23";
        W.Write(p,4,list,8,1);
        Check(p[4]==8 && p[8]==38 && p[12]==1 && p[16]==50 && p[17]==51 && p[18]==0,"page bytes");
        PlayerVitals a=ReadVitalsNetworkRecord(p,0,1);
        AssembleVitalsEquipment(1,a);
        Check(!a.equipmentComplete,"tail first");
        playerVitals[1]=a;
        PlayerVitals b=ReadVitalsNetworkRecord(p,0,1);
        Check(Object.ReferenceEquals(a.equipmentPage,b.equipmentPage),"partial duplicate");
        AssembleVitalsEquipment(1,b);
        Check(!b.equipmentComplete,"no double count");
        p[16]=255;
        Check(ReadVitalsNetworkRecord(p,0,1)==null,"invalid duplicate");
        p[16]=52;
        Check(ReadVitalsNetworkRecord(p,0,1).equipmentPage.text=="43","different bytes");
        W.Write(p,4,list,8,0);
        b=ReadVitalsNetworkRecord(p,0,1,b);
        AssembleVitalsEquipment(1,b);
        Check(b.equipmentComplete && b.equipText==list,"out of order");
        W.Assembly cache=vitalsEquipment[1];
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) cache.Add(W.Read(p,4),pickupWireMap);
        long oldPage=GC.GetAllocatedBytesForCurrentThread()-start;
        start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) cache.Add(W.Read(p,4,48,cache),pickupWireMap);
        long newPage=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(oldPage>newPage,"page allocation");
        W.Write(p,4,"4",7,0);
        Check(cache.Add(W.Read(p,4,48,cache),pickupWireMap)==null,"stale");
        ClearSlotVitalsEquipment(1);
        W.Write(p,4,list,8,0);
        b=ReadVitalsNetworkRecord(p,0,1,b);
        AssembleVitalsEquipment(1,b);
        Check(!b.equipmentComplete,"reconnect cannot inherit tail");
        W.Write(p,4,"",9,0);
        b=ReadVitalsNetworkRecord(p,0,1,b);
        AssembleVitalsEquipment(1,b);
        Check(b.equipmentComplete && b.equipText=="","empty");
        CompatProjectileImpactVfxEvent ev=new CompatProjectileImpactVfxEvent { Kind=1,Sequence=42,ProjectileEventKey=3,PosX=2.5f };
        byte[] expected=CompatProjectileImpactVfxWire.Build(ref ev,255);
        SendImpactVfxNow(ref ev);
        Check(sends==1 && Convert.ToBase64String(output)==Convert.ToBase64String(expected),"immediate host");
        IsClient=true;
        ev.Kind=2;
        SendImpactVfxNow(ref ev);
        Check(sends==2 && output[6]==2 && expected[6]==1,"immediate client");
        ev.Kind=0;
        SendImpactVfxNow(ref ev);
        Check(sends==2 && impactVfxScratch!=null,"invalid event");
        ev.Kind=1;
        start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) BroadcastWorldPacket(CompatProjectileImpactVfxWire.Build(ref ev,255));
        long oldFx=GC.GetAllocatedBytesForCurrentThread()-start;
        start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) SendImpactVfxNow(ref ev);
        long newFx=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(oldFx>newFx && sends==20002,"impact allocation");
        return "PASS "+checks+" checks; 10000 iterations bytes: page "+oldPage+" -> "+newPage+", impact "+oldFx+" -> "+newFx;
    }
}
}
"@
[EtgMultiplayer.G6Probe]::new().Run()
