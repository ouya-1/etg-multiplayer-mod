#requires -Version 7
# Offline: actual client drill tick, Gun Soul history gates, Ready and visual controllers.
# No game assemblies or network. Two historical peers come from local Git objects only.
param([switch]$Baseline)
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($item = Get-Item -Force -LiteralPath $path; $item; ) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link: $path" }
        if ($item.PSIsContainer) { $item = $item.Parent } else { $item = $item.Directory }
    }
}
Plain $PSCommandPath
. (Join-Path $PSScriptRoot '../Session/test_reconnect_wait.ps1') -B09Projection
$index = New-PacketDomainIndex
function Source($name, $rev = '') {
    $file = "src/EtgMultiplayer$name.cs"
    if ($rev) {
        $lines = git --no-optional-locks -c core.fsmonitor=false -C $root show ($rev + ':' + $file)
        if ($LASTEXITCODE) { throw "Missing local $rev $file" }
        return $lines -join [char]10
    }
    $p = $currentFiles["EtgMultiplayer$name.cs"]
    Plain $p
    [IO.File]::ReadAllText($p).Replace([string][char]13,'')
}
function Slice($s,$a,$b) {
    $i = $s.IndexOf($a,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw $a }
    $j = $s.IndexOf($b,$i+$a.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw $b }
    $s.Substring($i,$j-$i)
}
function Member($s,$a) { (Slice $s $a ([char]10 + '        }')) + [char]10 + '        }' + [char]10 }
$env:GIT_NO_LAZY_FETCH = '1'
$base = if ($Baseline) { '019f7d0d' } else { '' }
$currentFiles = @{}
foreach ($file in Get-EtgmSourceFile (Join-Path $root 'src')) { $currentFiles.Add($file.Name,$file.FullName) }
$protocol = Source Protocol
$floor = Source Floors $base
$drill = Source DrillRooms $base
$gun = Source GunSoulWorldRecovery $base
$reconnect = Source Reconnect $base
$code = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
using Old = V1.EtgMultiplayerPlugin;
using Prior = R19.EtgMultiplayerPlugin;
using New = R22.EtgMultiplayerPlugin;
using PeerHandle = System.Int32;

public static class Test {
    public static int checks, failures;
    static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
        typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
    public static void Check(bool ok, string label) {
        checks++;
        if (!ok) throw new Exception(label);
    }
    static void Case(string name, Action f) {
        try { f(); Console.WriteLine("{0} PASS", name); }
        catch (Exception e) { failures++; Console.WriteLine("FAIL {0}: {1}", name, e.Message); }
    }
    public static void Warm(string label, Action step) {
        for (int i=0; i<256; i++) step();
        long before=Allocated();
        for (int i=0; i<8192; i++) step();
        long bytes=Allocated()-before;
        Console.WriteLine("{0} iterations=8192 allocatedBytes={1}", label, bytes);
        Check(bytes==0, label);
    }
    public static int Run() {
        Check(Wire403.Revision==255 && Wire403.CompatibilityRevision==403, "ad05db88 protocol");
        Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410
            && WireProtocol.MaxInnerPayload==1164, "wire constants");
        Case("Duplicate + delayed index + Gun Soul history", delegate { Drill.Client.Topology(DrillRoomOperation.Duplicate); });
        Case("Fallback + delayed index + Gun Soul history", delegate { Drill.Client.Topology(DrillRoomOperation.Fallback); });
        Case("Chest latest/participant/cleanup", Drill.Client.Late);
        Case("Topology invalid target and eye", Drill.Client.Errors);
        Case("Drill warm", Drill.Client.WarmPath);
        Case("Legacy failure controls", OldControls);
        Case("Ready gates and 24-byte compatibility", Ready);
        Case("New host -> f6cadc0b / 019f7d0d", LegacyClients);
        Case("f6cadc0b host -> new client", LegacyHost);
        Case("019f7d0d and new bound peers", Bound);
        Case("Mixed warm", VisualWarm);
        Console.WriteLine("R22C checks={0} failures={1} wire={2} compat={3} nativeUnityExecution=false transport=fixture",
            checks, failures, WireProtocol.Revision, WireProtocol.CompatibilityRevision);
        return failures;
    }
    static uint Word(byte[] b, int i) { return BitConverter.ToUInt32(b,i); }
    static byte[] Copy(byte[] p) { return (byte[])p.Clone(); }
    static void OldControls() {
        var old=new Old(1); var priorHost=new Prior(0);
        priorHost.Add(10); priorHost.Up(New.Attach(2,20,90));
        priorHost.ReceiveReady(old.Ready(),1);
        Check(priorHost.Count==1 && priorHost.Pages[0][7]==6 && !Old.Valid(priorHost.Pages[0]),"expected old rejection of 6");
        var host=new Old(0); var prior=new Prior(1);
        host.Add(10); host.Up(New.Attach(2,20,90)); host.ReceiveReady(prior.Ready(),1);
        byte[] p=host.Pages[0];
        Check(p[7]==4 && Word(p,24)==90 && Prior.Valid(p),"old mixed page structural validation");
        prior.Down(p);
        Check(!prior.Paged && !prior.Has(0,10),"expected R19 rejection of unbound peer cut");
    }
    static void Ready() {
        var client=new New(1); var host=new New(0); host.Add(1);
        var r=Copy(client.Ready());
        Check(r.Length==32 && Word(r,24)==0x31565040u && Word(r,28)==11 && r[7]==6
            && r[6]==0 && Word(r,16)==12345 && Word(r,20)==0,"ready independent capability");
        Check(Old.Valid(r) && Prior.Valid(r) && New.Valid(r),"both raw Ready paths");
        client.Add(3); r=Copy(client.Ready());
        Check(Word(r,24)==0x31565041u && r[7]==6,"owner bit");
        foreach (int at in new int[]{5,6,8,12,16,28}) {
            byte[] bad=Copy(r); bad[at]+=2;
            host.ReceiveReady(bad,1);
            Check(host.Count==0 && host.Replays==0,"admission gate");
        }
        var bare=new byte[24]; Array.Copy(r,bare,24);
        Check(Old.Valid(bare) && Prior.Valid(bare) && New.Valid(bare),"legacy length");
        host.ReceiveReady(bare,1);
        Check(host.Count==1 && host.Pages[0][7]==3 && host.Replays==1,"no pages without tag");
        Array.Resize(ref bare,23);
        Check(!Old.Valid(bare) && !Prior.Valid(bare) && !New.Valid(bare),"short ready");
        client.LocalBinding=0;
        byte[] no=client.Ready();
        Check(no[7]==0 && Word(no,24)==0 && Word(no,28)==0,"capability reset");
        var fresh=new New(0);
        fresh.ReceiveReady(r,1);
        Check(fresh.Count==1 && fresh.Pages[0][7]==4 && fresh.Pages[0][12]==0,"lost owner-first attach bootstrap");
        client.LocalBinding=11;
        client.TickReady();
        Check(client.Count==0,"no owner repair before page");
        client.Down(fresh.Pages[0]); client.TickReady();
        Check(client.Count==1 && client.Pages[0][7]==5,"owner-only repair");
        fresh.Up(client.Pages[0]);
        Check(fresh.Has(1,3) && fresh.Relays==0,"owner import not relayed");
        Time.unscaledTime+=3;
        fresh.ReceiveReady(r,1);
        Check(fresh.Pages[0][7]==6 && Word(fresh.Pages[0],32)==11,"bound periodic");
        byte[] unknown=Copy(r); unknown[7]=99;
        Time.unscaledTime+=3;
        fresh.ReceiveReady(unknown,1);
        Check(fresh.Count==1 && fresh.Pages[0][7]==4 && Word(fresh.Pages[0],20)==0,"unknown flag not permission");
        client.Remove(3); client.TickReady();
        Check(client.Count==1 && client.Pages[0][12]==0 && client.Pages[0][7]==5,"lost owner final detach repair");
        fresh.Up(client.Pages[0]);
        Check(!fresh.Has(1,3) && fresh.HasCut(1),"owner detach committed");
    }
    static void LegacyClients() {
        var host=new New(0); var a=new Old(1); var b=new Prior(2);
        a.Add(3); b.Add(4);
        for(uint i=1;i<=7;i++)host.Add(i);
        host.Up(New.Attach(3,8,88));
        Check(a.Ready()[7]==0 && b.Ready()[7]==0 && Word(a.Ready(),24)==Word(b.Ready(),24),"ambiguous PV1");
        host.ReceiveReady(a.Ready(),1);
        Check(host.Count==2 && host.Pages[0][7]==4,"old client shape");
        for(int n=host.Count-1;n>=0;n--) {
            byte[] p=host.Pages[n];
            Check(Old.Valid(p) && Prior.Valid(p) && Word(p,16)==7 && Word(p,20)==0
                && Word(p,24)==0 && Word(p,28)==0 && p[15]==7,"only authenticated host data");
            a.Down(p);
        }
        Check(a.Paged && a.Has(0,7) && a.Has(1,3) && !a.Has(3,8),"old host projection");
        a.TickReady(); host.Up(a.Pages[0]); Check(host.Has(1,3),"old owner repair");
        host.ReceiveReady(b.Ready(),2);
        for(int i=0;i<host.Count;i++) b.Down(host.Pages[i]);
        Check(b.Paged && b.Has(0,7) && b.Has(2,4) && !b.Has(3,8),"R19 host projection");
        b.TickReady(); host.Up(b.Pages[0]); Check(host.Has(2,4),"R19 owner repair");
        host.Remove(7); host.Up(New.Detach(3,8,89));
        host.ReceiveReady(b.Ready(),2); Check(host.Count==0,"periodic limit");
        Time.unscaledTime+=3;
        host.ReceiveReady(b.Ready(),2);
        Check(host.Count==1 && host.Pages[0][7]==4 && Word(host.Pages[0],28)==0,"periodic with peer tombstone");
        b.Down(host.Pages[0]);
        Check(!b.Has(0,7) && b.Has(0,6) && host.Replays==2,"periodic lost host detach");
        host.ReceiveReady(a.Ready(),1);
        a.Down(host.Pages[0]); Check(!a.Has(0,7) && a.Has(0,1),"old periodic");
    }
    static void LegacyHost() {
        var h=new Old(0); var c=new New(3);
        c.Add(77);
        for(uint i=1;i<=7;i++)h.Add(i);
        h.Up(New.Attach(1,8,90)); h.Up(New.Attach(2,8,50));
        c.Rebind(1,21); c.Down(New.Attach(1,9,1),21); c.Down(New.Detach(1,8,2),21);
        h.ReceiveReady(c.Ready(),3);
        Check(h.Count==2 && h.Pages[0][7]==4 && Word(h.Pages[0],20)==90,"old host recognizes new Ready");
        byte[] first=Copy(h.Pages[0]); byte[] last=Copy(h.Pages[1]);
        Check(New.Valid(first) && New.Valid(last),"old raw page validation");
        c.Down(last);
        Check(!c.Paged && !c.Has(0,7),"partial");
        var torn=Copy(first); torn[20]++;
        c.Down(torn);
        Check(!c.Paged && !c.Has(0,1),"mixed cutoff");
        c.Down(first,99); Check(!c.Paged,"wrong envelope");
        c.Down(first);
        Check(c.Paged && c.Has(0,1) && c.Has(0,7) && c.Has(3,77),"old mixed kind 4 host repair");
        Check(c.Has(1,9) && !c.Has(1,8) && !c.Has(2,8) && !c.HasCut(2)
            && c.Binding(1)==21 && c.Binding(2)==0,"unproven peers neither restored nor adopted");
        c.Down(New.Attach(1,8,1),21); c.Down(New.Attach(1,10,3),21);
        Check(!c.Has(1,8) && c.Has(1,10),"tombstone and new-slot sequence intact");
        c.TickReady(); Check(c.Count==1 && c.Pages[0][7]==5 && Old.Valid(c.Pages[0]),"old-host owner repair");
        h.Up(c.Pages[0]); Check(h.Has(3,77),"old host imports owner");
        for(uint i=1;i<=7;i++)h.Remove(i);
        Time.unscaledTime+=3; h.ReceiveReady(c.Ready(),3);
        Check(h.Count==1 && h.Pages[0][12]==3 && Word(h.Pages[0],16)==14,"peer-only payload, host detached");
        c.Down(h.Pages[0]); c.Down(first); c.Down(last);
        Check(!c.Has(0,1) && c.Has(1,9) && c.Has(3,77) && !c.Has(2,8),"old host final detach + no rollback");
        var duplicate=Copy(h.Pages[0]); duplicate[8]+=5;
        Array.Copy(duplicate,32,duplicate,32+166,166);
        var fresh=new New(3); fresh.Down(duplicate);
        Check(!fresh.Paged,"duplicate skipped peer key still invalid");
        fresh.Down(h.Pages[0]); Check(!fresh.Paged,"no reopening poisoned older sequence");
        var late=new New(3); late.Down(h.Pages[0]);
        Check(late.Paged && !late.HasCut(1) && !late.HasCut(2),"peer-only page enables owner without trusting peers");
    }
    static void Bound() {
        var prior=new Prior(0); var c=new New(3);
        prior.Add(1); prior.Up(New.Attach(1,7,99));
        prior.ReceiveReady(c.Ready(),3);
        Check(prior.Count==1 && prior.Pages[0][7]==6 && New.Valid(prior.Pages[0]),"R19 host negotiated via PV1");
        c.Down(prior.Pages[0]); Check(c.Has(1,7) && c.Has(0,1),"R19 bound receive");
        var h=new New(0); c=new New(3);
        for(uint i=1;i<=7;i++) h.Add(i);
        h.Up(New.Attach(1,7,99)); h.ReceiveReady(c.Ready(),3);
        Check(h.Count==2 && h.Pages[0][7]==6 && !Old.Valid(h.Pages[0]),"bound only for new recipient");
        byte[] bad=Copy(h.Pages[0]); bad[32]=0; Check(!New.Valid(bad),"malformed binding");
        c.Down(h.Pages[1]); Check(!c.Paged,"partial bound");
        var oldHost=new Old(0); oldHost.Up(New.Attach(1,8,100));
        oldHost.ReceiveReady(c.Ready(),3); oldHost.Pages[0][8]=100;
        c.Down(oldHost.Pages[0]); Check(!c.Paged,"unbound cannot supersede partial bound");
        c.Down(h.Pages[0]); Check(c.Has(1,7) && c.Has(0,1) && !c.Has(1,8),"bound complete");
        c.Rebind(1,21);
        h.Up(New.Detach(1,7,100));
        Time.unscaledTime+=3; h.ReceiveReady(c.Ready(),3);
        for(int i=0;i<h.Count;i++)c.Down(h.Pages[i]);
        Check(!c.HasCut(1),"retired detach rejected");
        h.Rebind(1,21); h.Up(New.Attach(1,8,1));
        Time.unscaledTime+=3; h.ReceiveReady(c.Ready(),3);
        for(int i=0;i<h.Count;i++)c.Down(h.Pages[i]);
        Check(c.Has(1,8) && !c.Has(1,7) && c.Binding(1)==21,"replacement starts at 1");
        c.Reset();
        c.Down(oldHost.Pages[0]); Check(c.Paged && !c.Has(1,8),"capability reset on session clear");
    }
    static void VisualWarm() {
        var h=new New(0); var fresh=new New(3); var old=new Old(2);
        var oldHost=new Old(0); var receiver=new New(3);
        for(uint i=1;i<=7;i++) { h.Add(i); oldHost.Add(i); }
        h.Up(New.Attach(1,8,90)); oldHost.Up(New.Attach(1,8,90));
        Warm("Ready+kind4/6 mixed recipients",delegate {
            Time.unscaledTime+=3;
            h.ReceiveReady(fresh.Ready(),3);
            for(int i=0;i<h.Count;i++)fresh.Down(h.Pages[i]);
            Check(h.Count==2 && h.Pages[0][7]==6 && fresh.Has(1,8),"full bound");
            h.ReceiveReady(old.Ready(),2);
            for(int i=0;i<h.Count;i++)old.Down(h.Pages[i]);
            Check(h.Count==2 && h.Pages[0][7]==4 && old.Has(0,7) && !old.Has(1,8),"projected");
        });
        Warm("Old mixed kind4 validate+receive",delegate {
            Time.unscaledTime+=3;
            oldHost.ReceiveReady(receiver.Ready(),3);
            for(int i=0;i<oldHost.Count;i++)receiver.Down(oldHost.Pages[i]);
            Check(oldHost.Count==2 && receiver.Has(0,7) && !receiver.HasCut(1),"host-only publication");
        });
    }
}

public static class Time { public static float unscaledTime=1; }
public struct Vector3 {
    public float x,y,z;
    public static Vector3 zero;
    public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
    public static bool operator ==(Vector3 a,Vector3 b){return a.x==b.x && a.y==b.y && a.z==b.z;}
    public static bool operator !=(Vector3 a,Vector3 b){return !(a==b);}
    public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);}
    public override bool Equals(object b){return b is Vector3 && this==(Vector3)b;}
    public override int GetHashCode(){return (int)x;}
}
'@
$code += [char]10 + (Slice $protocol 'namespace EtgMultiplayer' 'public struct WireSessionKey')
$code += (Slice $protocol 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + '}' + [char]10
# Include both raw validation branches from each revision. Only unrelated switch
# cases are omitted. The receive-side fixture uses the real origin/roster gate.
$visual = @'
namespace __REV__ {
public class EtgMultiplayerPlugin {
    const uint Magic=WireProtocol.Magic;
    const byte MsgFloorReady=12, MsgCompatPersistentVisual=0x3E, ProtocolRevision=WireProtocol.Revision;
    const byte MsgRoomSeal=41, MsgEnemyHitAck=42, MsgProjectileContact=43, MsgProjectileContactAck=44;
    const int PacketSize=24, MaxPeers=3;
    class Peer {
        public int assignedSlot, loadedFloor, floorReplayedFloor;
        public Guid participantId=Guid.NewGuid();
        public PeerHandle handle;
        public float lastRx;
        public bool recoveryRequired;
        public uint originBinding, layoutHash;
    }
    readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>(), remotePlayers=new Dictionary<int,Peer>();
    readonly Guid[] lobbyLoadReadyOwner=new Guid[4];
    readonly PeerHandle[] lobbyLoadReadyHandle=new PeerHandle[4];
    readonly uint[] lobbyLoadReadyOrigin=new uint[4];
    byte mySlot,lobbyLoadAcks,lobbyLoadMembers;
    bool IsClient,hosting,sessionStarted=true,hostFloorLoading,lobbyGameplayBegun;
    int hostFloorCounter=4,myFloor=4,currentFloorDescriptor,floorTimingHostFloor;
    uint localOriginBinding,currentEnvelopeBinding,sessionEpoch=77;
    PeerHandle manualPeer;
    uint LocalOriginBinding(){return localOriginBinding;}
    void WriteLayoutHashToFloorReady(byte[] r){WriteFloorsWire(r,16,12345u);}
    void AcceptPeerLayoutHash(Peer p,byte[] r){p.layoutHash=BitConverter.ToUInt32(r,16);}
    bool PeerLayoutAllowsBegin(Peer p){return p.layoutHash==12345;}
    bool NativeFloorReady(int descriptor){return true;}
    void MarkHostCommittedRecoveryJournal(Guid g){}
    void SendHeartStorageFull(){}
    void SendSharedKeySnapshotToPeer(PeerHandle p){}
    void SendBlankBossCapSnapshotToPeer(PeerHandle p){}
    int BlankBossFloorCap(){return 0;}
    void BeginDrillRoomReplay(Peer p){}
    void LogHostPeerFloorTiming(int n,float now){}
    void ReplayMeduziCorpseTerminals(int n){}
    void ReplayDoctorPresentation(Peer p){}
    void ReplayRatBossRoomStateTo(int n){}
    void ReplayDoorLockSnapshotsTo(int n){}
    void ReplayParallelPunchoutTo(int n){}
    void ReplayCompatChestReconnectSnapshotsTo(int n){Replays++;}
    void ReplayMineCartBaselineTo(int n){}
    void ClearCompatAttachedVfxSlot(int n){}
    void ClearCompatWorldPointVfxSlot(int n){compatVisualBindings[n]=0;}
    void RelayWrappedPoseForOrigin(byte[] p,ushort floor,Peer sender){Relays++;}
    Peer FindPeerBySlot(int s){Peer p; return peers.TryGetValue(s,out p)?p:null;}
    bool RemoteIdentityAdmitted(int slot,uint b,Peer p){return b!=0 && p.originBinding==b && remotePlayers[slot]==p;}
    public uint LocalBinding {set{localOriginBinding=value;}}
    public uint Binding(int slot){return compatVisualBindings[slot];}
    public int Replays,Relays,Count;
    public byte[][] Pages=new byte[CompatPersistentVisualWire.MaxPages][];
    static readonly string Key="v:"+new string('x',126);
    static readonly object Asset=new object();
    static readonly byte[] range=new byte[1220];
    public EtgMultiplayerPlugin(byte slot) {
        mySlot=slot; hosting=slot==0; IsClient=!hosting; localOriginBinding=(uint)(10+slot);
        for(int i=0;i<4;i++) if(i!=slot)
            peers[i]=remotePlayers[i]=new Peer{assignedSlot=i,handle=i,originBinding=(uint)(10+i)};
        CompatApi.RegisterPersistentVisualAsset(Key,Asset);
    }
    public void Rebind(int slot,uint binding) {
        ClearCompatPersistentVisualSlot(slot); ClearCompatWorldPointVfxSlot(slot);
        peers[slot].originBinding=binding;
    }
    void SendTo(byte[] data,int target){}
    void SendWorldPacket(byte[] data,int target) {
        Test.Check(Valid(data),"local packet shape");
        Pages[Count++]=data; // synchronous read, do not retain beyond next Ready
    }
    public static bool Valid(byte[] p) {
        Buffer.BlockCopy(p,0,range,13,p.Length);
        bool ok;
        if (!TryValidatePacketRange(range,13,p.Length,out ok) || ok!=IsCompletePacket(p))
            throw new Exception("range/full mismatch");
        return ok;
    }
    public void ReceiveReady(byte[] ready, int slot) {
        Count=0;
        if (Valid(ready)) HandleFloorReady(ready,slot);
    }
    public byte[] Ready(){return BuildVisualFloorReady();}
    public void TickReady(){Count=0;
__TICK__
    }
    public void Down(byte[] packet,uint origin=10) {
        currentEnvelopeBinding=origin;
        if (Valid(packet)) ReceiveCompatPersistentVisual(packet);
    }
    public void Up(byte[] packet) {
        Peer sender=peers[packet[5]];
        currentEnvelopeBinding=sender.originBinding;
        if (Valid(packet)) HandleCompatPersistentVisualUplink(packet,sender);
    }
    public bool Has(byte slot,uint id) {
        CompatPersistentVisualRecord r;
        return EnsureCompatPersistentVisualController().TryGetActive(slot,id,out r);
    }
    public bool HasCut(byte slot){return EnsureCompatPersistentVisualController().HasSource(slot);}
    public bool Paged {get{return EnsureCompatPersistentVisualController().PagedHost;}}
    public void Reset(){EnsureCompatPersistentVisualController().ClearAll();}
    static CompatPersistentVisualRecord Row(byte slot,uint id) {
        return new CompatPersistentVisualRecord{Slot=slot,InstanceId=id,AssetKey=Key,ScaleX=1,ScaleY=1,ScaleZ=1};
    }
    public static byte[] Attach(byte slot,uint id,uint seq) {
        var row=Row(slot,id);return CompatPersistentVisualWire.EncodeAttach(ref row,seq,255);
    }
    public static byte[] Detach(byte slot,uint id,uint seq) {return CompatPersistentVisualWire.EncodeDetach(slot,id,seq,255);}
    public void Add(uint id) {
        var row=Row(mySlot,id);byte[] drop;
        Test.Check(EnsureCompatPersistentVisualController().TryLocalAttach(ref row,255,out drop),"attach");
    }
    public void Remove(uint id) {
        byte[] drop;Test.Check(EnsureCompatPersistentVisualController().TryLocalDetach(mySlot,id,255,out drop),"detach");
    }
    CompatPersistentVisualController compatPersistentVisualController;
    CompatPersistentVisualController EnsureCompatPersistentVisualController() {
        if (compatPersistentVisualController==null)
            compatPersistentVisualController=new CompatPersistentVisualController(null,new Adapter(this));
        return compatPersistentVisualController;
    }
    sealed class Adapter:ICompatPersistentVisualHost __ORIGINS__ {
        readonly EtgMultiplayerPlugin plugin;
        public Adapter(EtgMultiplayerPlugin p){plugin=p;}
        public bool AttachOrUpdateVisual(byte s,uint id,object asset,ref CompatPersistentVisualRecord r){return true;}
        public void DetachVisual(byte s,uint id){}
        public void ClearSlotVisuals(byte s){}
        public void ClearAllVisuals(){}
__BIND__
    }
'@
# Keep B09's actual header and dispatcher. Replace only the two excluded-domain
# stubs with selected current production arms and their real namespace bridge.
function Get-R22VisualPacketProjection($Index) {
    $plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $pieces = Get-B09PacketProjection $Index @{}
    $combat = Get-TestMember -Index $Index -TypeName 'EtgMultiplayer.CombatPacketRules' -Kind Method -Name TryValidate -ParameterTypes 'System.Byte[]','System.Int32','System.Int32','System.Byte','System.Boolean','System.Boolean','System.Boolean' -RefKinds None,None,None,None,None,None,Out
    $world = Get-TestMember -Index $Index -TypeName 'EtgMultiplayer.WorldPacketShapePolicy' -Kind Method -Name TryValidate -ParameterTypes 'System.Byte[]','System.Int32','System.Int32','System.Byte',"$plugin.PacketEntry",'System.Boolean' -RefKinds None,None,None,None,None,Out
    $visual = @(Get-PacketOuterCases $Index $combat | Where-Object { $_.Name -ceq 'CompatPersistentVisualWire.Message' -and $_.Opcode -eq 0x3E })
    $ready = @(Get-PacketOuterCases $Index $world | Where-Object { $_.Name -ceq 'Port.MsgFloorReady' -and $_.Opcode -eq 0x0C })
    if ($visual.Count -ne 1 -or $ready.Count -ne 1) { throw 'Expected exact production visual and floor-ready arms' }
    $oldCombat = "private static class CombatPacketRules { internal static bool TryValidate$($combat.Node.ParameterList){valid=false;return false;} }"
    $oldWorld = 'private static class PacketWorld { internal static bool TryValidate(byte[] data,int offset,int length,byte opcode,PacketEntry entry,out bool valid){valid=false;return false;} }'
    foreach ($stub in $oldCombat,$oldWorld) {
        if ([regex]::Matches($pieces,[regex]::Escape($stub)).Count -ne 1) { throw 'Expected one B09 excluded-domain stub' }
    }
    $visualNode = Select-B09Cases $combat @($visual[0].Name)
    $readyNode = Select-B09Cases $world @($ready[0].Name)
    $worldBridge = (Get-TestMember -Index $Index -Id "T:$plugin.PacketWorld").Source
    $access = (Get-TestMember -Index $Index -Id "T:$plugin.WorldPacketAccess").Node
    $port = foreach ($name in 'MsgFloorReady','PacketSize') {
        $field = @($access.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($field.Count -ne 1) { throw "Expected one real WorldPacketAccess.$name" }
        $field[0].ToString()
    }
    $slice = (Get-TestMember -Index $Index -TypeName 'EtgMultiplayer.PacketInput' -Kind Method -Name Slice).Source
    $pieces.Replace($oldCombat,"private static class CombatPacketRules { $visualNode }").
        Replace($oldWorld,"$worldBridge private static class WorldPacketShapePolicy { private static class Port { $($port -join [char]10) } $readyNode } private static class PacketInput { $slice }")
}
function Visual($ns,$rev) {
    $v = Source CompatPersistentVisual $rev
    $u = Source CompatPersistentVisualUnity $rev
    $w = Source World $rev
    $f = Source Floors $rev
    $m = Source Mod $rev
    $impl = $visual.Replace('__REV__',$ns)
    $impl = $impl.Replace('__TICK__',(Slice $f 'byte[] ready = BuildVisualFloorReady();' 'if (mySlot != 0 && !clientRecoveryRequired'))
    if (!$rev) {
        # Current native host forwards its origin API to this real World context.
        $impl = $impl.Replace('__ORIGINS__',',ICompatPersistentVisualOrigins').Replace('__BIND__',(Slice $w 'public uint[] Bindings' 'public Transform ResolveAttachParent('))
    } elseif ($u.Contains('public uint[] Bindings')) {
        $impl = $impl.Replace('__ORIGINS__',',ICompatPersistentVisualOrigins').Replace('__BIND__',(Slice $u 'public uint[] Bindings' 'public bool AttachOrUpdateVisual('))
    } else {
        $impl = $impl.Replace('__ORIGINS__','').Replace('__BIND__','')
    }
    $impl += Slice $f '[System.Runtime.InteropServices.StructLayout(' 'partial void CheckClientPlayerReadyForFloorLoad('
    $impl += Slice $f 'private const uint VisualReadyTag' '// #12-D3：席位保留掩码'
    $impl += Member $f 'private bool LobbySeatReadyBindingMatches('
    $impl += Member $m 'private static void WritePacketHeader('
    if ($rev) {
        $impl += Slice $w 'private readonly uint[] compatVisualBindings' 'private void HandleClientWorldPacket('
    } else {
        $impl += Slice $w 'private readonly uint[] compatVisualBindings' 'private const byte MsgCompatPersistentVisual'
        $impl += Slice $w 'private bool AcceptCompatVisualOrigin(' 'private void HandleClientWorldPacket('
    }
    $visualPorts = if ($rev) { $u } else { $w }
    $impl += Slice $visualPorts 'private void HandleCompatPersistentVisualUplink(' 'private void TickCompatPersistentVisuals('
    $impl += Member $visualPorts 'private void ClearCompatPersistentVisualSlot('
    if ($rev) {
        # Only immutable pre-domain Git peers use their own original validators.
        $range = Source SimplePacketRange $rev
        $low = Source LowWorldRange $rev
        $validation = Source PacketValidation $rev
        $raw = Slice $m 'private static bool IsCompletePacket(byte[] data)' 'case MsgReject:'
        $impl += (Slice $raw 'private static bool IsCompletePacket(' 'case StateFrameCoalesceWire.Message:') + (Slice $m 'case MsgFloorReady:' 'case MsgReject:')
        $impl += (Slice $m 'case MsgCompatPersistentVisual:' 'case MsgPlayerBattleStandardState:') + 'default:return false;}}'
        $impl += Member $validation 'private static bool TryValidatePacketRange('
        $impl += (Slice $validation 'private static bool TryValidatePacketShape(' 'case ProjectileReflectionTransportWire.Message:') +
            (Slice $validation 'default:' 'if (opcode < 0xA0)') + 'return false;}}'
        $impl += (Slice $range 'private static bool TryValidateSimplePacketRange(' 'case MsgRocketAck:') + 'default: valid=false;return false;}}'
        $impl += (Slice $low 'private static bool TryValidateLowWorldRange(' 'case ProjectileDescriptorWire.MsgEnemyTerminalDefinition:') +
            (Slice $low 'case MsgCompatPersistentVisual:' 'case CompatWorldPointVfxWire.Message:') + 'default:valid=false;return false;}}'
    } else {
        $impl += Get-R22VisualPacketProjection $index
    }
    $impl + '}}' + [char]10 + $v.Substring($v.IndexOf('namespace EtgMultiplayer')).Replace('namespace EtgMultiplayer',"namespace $ns") + [char]10
}
$code += (Get-B09Wire403) + [char]10
$code += Visual 'V1' 'f6cadc0b'
$code += Visual 'R19' '019f7d0d'
$code += Visual 'R22' $base
$code += @'
namespace UnityEngine {public static class Object { public static void Destroy(object o){} }}
namespace Drill {
struct IntVector2 {
    public int x,y;
    public IntVector2(int x,int y){this.x=x;this.y=y;}
    public static bool operator ==(IntVector2 a,IntVector2 b){return a.x==b.x && a.y==b.y;}
    public static bool operator !=(IntVector2 a,IntVector2 b){return !(a==b);}
    public override bool Equals(object b){return b is IntVector2 && this==(IntVector2)b;}
    public override int GetHashCode(){return x*37+y;}
}
enum VectorConversions { Floor }
struct Vector2 {
    public float x,y;
    public Vector2(float x,float y){this.x=x;this.y=y;}
    public static Vector2 operator +(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);}
    public IntVector2 ToIntVector2(VectorConversions c){return new IntVector2((int)x,(int)y);}
}
class Quaternion {public static Quaternion identity;}
class Transform {
    public Transform parent,child;
    public Vector3 position;
    public Transform Find(string name){return child;}
}
class tk2dBaseSprite {
    public float HeightOffGround;
    public Vector2 WorldBottomLeft;
    public void UpdateZDepth(){}
}
class GameObject {
    public T GetComponent<T>() where T:new(){return new T();}
    public void SpawnAtPosition(Vector2 a,float b,object c,object d,object e,float f){}
}
class Coroutine {}
class MonoBehaviour {public void StopCoroutine(object c){}}
static class AkSoundEngine {
    public static uint PostEvent(string s,object o){return 1;}
    public static void StopPlayingID(uint id){}
}
static class SpawnManager {
    public static int calls;
    public static GameObject SpawnVFX(GameObject g,Vector3 v,Quaternion q){calls++;return new GameObject();}
}
class SpeculativeRigidbody {public int count; public void Reinitialize(){count++;}}
class Major {public bool TemporarilyInvulnerable;}
class Chest {
    public int id,unlocks,kills;
    public Transform transform=new Transform();
    public string name="Chest";
    public bool PreventFuse, IsLocked=true;
    public Major majorBreakable=new Major();
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
    public tk2dBaseSprite sprite=new tk2dBaseSprite();
    public void ForceKillFuse(){kills++;}
    public void ForceUnlock(){IsLocked=false;unlocks++;}
}
static class StaticReferenceManager {public static List<Chest> AllChests=new List<Chest>();}
static class PathBlocker {public static void BlockRigidbody(SpeculativeRigidbody r,bool b){}}
class Pathfinder {
    public static Pathfinder Instance=new Pathfinder();
    public int calls;
    public void InitializeRegion(DungeonData d,IntVector2 p,IntVector2 n){calls++;}
}
class PaydayDrillItem {
    public string[] c_rewardRoomObjects={"sign"};
    public Vector3 m_baseChestOffset,m_largeChestOffset;
    public GameObject DrillVFXPrefab,DisappearDrillPoof=new GameObject();
    public object GenericFallbackCombatRoom;
    public int moves,expands,shrinks;
    public void ExpandRoom(RoomHandler r){expands++;}
    public void ShrinkRoom(RoomHandler r){shrinks++;}
    public void MoveObjectBetweenRooms(Transform item,RoomHandler a,RoomHandler b){moves++;}
}
static class PickupObjectDatabase {
    public static PaydayDrillItem item;
    public static object GetById(int id){return item;}
}
static class AccessTools {
    public static MethodInfo Method(Type t,string s){return t.GetMethod(s);}
    public static FieldInfo Field(Type t,string s){return t.GetField(s);}
}
class Placer {public List<int> variantTiers=new List<int>();}
class PrototypePlacedObjectData {public Placer placeableContents;public object nonenemyBehaviour;}
class RuntimePrototypeRoomData {
    public List<RuntimePrototypeRoomData> additionalObjectLayers=new List<RuntimePrototypeRoomData>();
    public List<PrototypePlacedObjectData> placedObjects=new List<PrototypePlacedObjectData>();
}
class Area {
    public IntVector2 basePosition,dimensions;
    public RuntimePrototypeRoomData runtimePrototypeData=new RuntimePrototypeRoomData();
}
class RoomHandler {
    public Area area=new Area();
    public Transform hierarchyParent=new Transform();
    public bool CompletelyPreventLeaving;
    Chest registered;
    public RoomHandler(int x,int y) {area.basePosition=new IntVector2(x,y);area.dimensions=new IntVector2(24,24);}
    public bool IsRegistered(Chest c){return registered==c;}
    public void RegisterInteractable(Chest c){registered=c;}
    public void DeregisterInteractable(Chest c){registered=null;}
}
enum CellType {FLOOR}
class Cell {public CellType type; public RoomHandler parentRoom;}
class DungeonData {
    public List<RoomHandler> rooms=new List<RoomHandler>();
    public RoomHandler indexed;
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 p){return indexed!=null && p==indexed.area.basePosition ? indexed:null;}
    public bool CheckInBoundsAndValid(int x,int y){return x==50 && y==60 && indexed!=null;}
    public bool CheckInBoundsAndValid(IntVector2 v){return CheckInBoundsAndValid(v.x,v.y);}
    public Cell this[IntVector2 p] {get{return new Cell{parentRoom=indexed};}}
}
class Dungeon:MonoBehaviour {
    public DungeonData data=new DungeonData();
    public bool delay,fail;
    public RoomHandler created;
    public int creates,duplicates,fallbacks;
    public RoomHandler Make(){
        creates++;
        if(fail)return null;
        created=new RoomHandler(50,60);
        data.rooms.Add(created);
        if(!delay)data.indexed=created;
        return created;
    }
    public RoomHandler RuntimeDuplicateChunk(IntVector2 p,IntVector2 size,int pad,RoomHandler origin,bool copy){
        duplicates++;return Make();
    }
    public RoomHandler AddRuntimeRoom(object room){fallbacks++;return Make();}
}
class GameManager {
    public static GameManager Instance;
    public static bool HasInstance=true;
    public Dungeon Dungeon=new Dungeon();
    public bool IsLoadingLevel;
    public GameObject gameObject;
}
class ClientJournalRestore {public Snapshot snapshot;}
class Snapshot {public Vector2 position;}

public class Client {
    class DrillParticipant {public Guid Identity;public Vector2 Position;public DrillParticipantState State;public bool ReturnPending;}
    class DrillTransitionIterator {public DrillTransitionContext context;public void Dispose(){}}
    class Peer {
        public int assignedSlot, loadedFloor,handle,drillRoomReplayCursor,drillRoomAcknowledgedCursor;
        public Guid participantId,admissionAttempt,drillRoomRecoveryAttempt;
        public bool drillRoomReplayStarted,recoveryRequired;
        public uint drillRoomReplayCut;
        public float lastRx,drillRoomRetryAt;
    }
    class GunSoulResetPlan {public GunSoulResetWire.Frame frame;public bool running;
        public List<GunSoulResetWire.Step> steps=new List<GunSoulResetWire.Step>();}
    class GunSoulRecovery {}
    enum SendResult {Sent,BufferConsumed}
    const byte ProtocolRevision=WireProtocol.Revision,EnvironmentChest=5;
    const uint Magic=WireProtocol.Magic;
    const float PeerTimeout=5f;
    readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
    int manualPeer,hostFloorCounter,acks,participants,resets;
    uint ack,gunSoulCompletedSequence;
    bool IsClient=true,sessionStarted=true,CheckpointLocalBlocked,clientRecoveryRequired=true,clientHostResumeRequired;
    object clientCheckpointBarrier;
    byte mySlot=1;
    Guid participantId=Guid.NewGuid();
__DRILL_REQUEST__
    ClientJournalRestore pendingTeleporterJournalPosition;
    GunSoulResetPlan gunSoulReset;
    void TickTeleporterJournalPosition(){}
    bool GunSoulPeerWorldRecoveryReady(Peer peer){return true;}
    void CompleteGunSoulPeerWorldRecovery(Peer peer){}
    void StartCoroutine(IEnumerator task){task.MoveNext();}
    IEnumerator RestoreTeleporterJournalPosition(ClientJournalRestore restore){yield break;}
    RoomHandler CreateTeleporterEyeRoom(){return dungeon.Make();}
    static int EnvironmentId(byte kind,Chest chest){return chest.id;}
    static void OnDrillObstacleReinitialized(SpeculativeRigidbody body){}
    void ApplyDrillParticipant(DrillRoomEvent e,DrillTransitionContext c){participants++;}
    void ApplyGunSoulWorldRetirement(GunSoulResetWire.Step step){throw new Exception("unexpected retirement");}
    void GunSoulResetRooms(object p){Test.Check(gunSoulReset.steps.Count==1 && dungeon.data.indexed==dungeon.created,"history gate");resets++;}
    SendResult TrySendWorldPacketToPeer(byte[] p,int h){return SendResult.Sent;}
    void SendWorldPacket(byte[] b,int h) {
        if (b[4]!=DrillRoomWire.Message) return;
        Test.Check(DrillRoomWire.Valid(b,255) && b.Length==12,"wire ack");ack=BitConverter.ToUInt32(b,8);acks++;
    }
    readonly RoomHandler source=new RoomHandler(3,4);
    readonly Dungeon dungeon;
    readonly PaydayDrillItem item=new PaydayDrillItem();
    Client() {
        GameManager.Instance=new GameManager();dungeon=GameManager.Instance.Dungeon;
        PickupObjectDatabase.item=item; StaticReferenceManager.AllChests.Clear();
        Pathfinder.Instance.calls=SpawnManager.calls=0;Time.unscaledTime=1;
        source.hierarchyParent.child=new Transform();
        dungeon.data.rooms.Add(source);
    }
    const DrillChestFlags Home=DrillChestFlags.SourceParent|DrillChestFlags.SourceRegistered;
    const DrillChestFlags Away=DrillChestFlags.TargetParent|DrillChestFlags.TargetRegistered|DrillChestFlags.InTarget
        |DrillChestFlags.Locked|DrillChestFlags.PreventFuse|DrillChestFlags.Invulnerable;
    byte[] Packet(uint n,DrillRoomOperation op,DrillChestFlags flags=Home,float x=5) {
        var e=new DrillRoomEvent{Sequence=n,Operation=op,TargetX=50,TargetY=60,Width=24,Height=24};
        if (op!=DrillRoomOperation.CreepyEye) {
            e.SourceX=3;e.SourceY=4;e.ChestId=42;e.ChestX=x;e.ChestY=6;e.ChestFlags=flags;
            if(op>=DrillRoomOperation.ParticipantEnter){e.Slot=1;e.Participant=participantId;}
        }
        byte[] p=DrillRoomWire.Build(e,255);
        Test.Check(DrillRoomWire.Valid(p,255),"valid drill fixture");
        return p;
    }
    void Deliver(byte[] p){HandleDrillRoomEvent(p);TickDrillRooms();}
    static void Expect(bool ok,string why){Test.Check(ok,why);}
    void Gate(bool floorReady) {
__GATE__
    }
    void History() {
        gunSoulWorldRecovering=CheckpointLocalBlocked=true;
        var frame=new GunSoulResetWire.Frame{mode=GunSoulResetWire.History,phase=3,sequence=1,history=1,
            targetX=50,targetY=60,cellX=50,cellY=60,participant=participantId,members=1};
        frame.steps.Add(new GunSoulResetWire.Step{x=50,y=60});
        ReceiveGunSoulWorldFrame(frame);
        ReceiveGunSoulWorldFrame(new GunSoulResetWire.Frame{mode=GunSoulResetWire.HistoryEnd,
            history=1,sequence=1,phase=3,topologyCut=2});
    }
    public static void Topology(DrillRoomOperation operation) {
        var p=new Client();p.History();
        var first=p.Packet(1,operation,Home|DrillChestFlags.Locked);
        p.Deliver(p.Packet(2,DrillRoomOperation.Expand,Away,33));
        p.dungeon.data.rooms.Clear();p.Deliver(first);p.Gate(true);
        Expect(p.acks==0 && p.resets==0 && p.dungeon.creates==0,"missing source");
        p.dungeon.data.rooms.Add(p.source);p.dungeon.delay=true;p.Deliver(first);p.Gate(true);
        Expect(p.acks==0 && p.drillRoomAppliedSequence==0 && p.dungeon.creates==1
            && p.pendingDrillRoomEvents.Count==2 && p.resets==0,"missing chest cannot ACK unindexed room");
        p.dungeon.data.indexed=new RoomHandler(50,60);p.TickDrillRooms();
        Expect(p.acks==0 && p.dungeon.creates==1 && !p.drillReplayCreation.HasValue,"wrong object");
        p.dungeon.data.indexed=p.dungeon.created;p.TickDrillRooms();p.Gate(true);
        Expect(p.ack==1 && p.dungeon.creates==1 && p.resets==0 && Pathfinder.Instance.calls==1
            && p.dungeon.created.CompletelyPreventLeaving && p.drillClientRooms.Count==1,"lookup before ACK");
        Expect(operation==DrillRoomOperation.Duplicate ? p.dungeon.duplicates==1 : p.dungeon.fallbacks==1,"correct native route");
        p.TickDrillRooms();p.Gate(false);
        Expect(p.ack==2 && p.item.expands==1 && p.resets==0 && p.pendingDrillRoomEvents.Count==0,"ordered shape, personal gate");
        p.Gate(true);
        Expect(p.resets==1 && p.gunSoulWorldRecoveryRoutine!=null && !p.GunSoulWorldRecoveryReady,"actual history enters without box");
        p.gunSoulWorldRecoveryRoutine.MoveNext();p.Gate(true);
        Expect(p.GunSoulWorldRecoveryReady && p.gunSoulWorldHistoryApplied==1,"history finished");
        p.Deliver(first);
        Expect(p.ack==2 && p.acks==3 && p.dungeon.creates==1 && p.item.expands==1,"duplicate cumulative ACK");
        var wrong=new Chest{id=7}; var chest=new Chest{id=42};
        StaticReferenceManager.AllChests.Add(wrong); StaticReferenceManager.AllChests.Add(chest);
        Time.unscaledTime+=1;p.TickDrillRooms();
        Expect(chest.transform.parent==p.dungeon.created.hierarchyParent && chest.transform.position.x==33
            && p.dungeon.created.IsRegistered(chest) && chest.PreventFuse && chest.majorBreakable.TemporarilyInvulnerable
            && chest.kills==1 && wrong.specRigidbody.count==0 && SpawnManager.calls==1,"late bind last state");
        Time.unscaledTime+=1;p.TickDrillRooms();
        Expect(SpawnManager.calls==1 && p.item.expands==1 && p.acks==3 && chest.specRigidbody.count==1,"no replay after binding");
        p.Deliver(p.Packet(3,DrillRoomOperation.Shrink,Away,34));
        p.Deliver(p.Packet(4,DrillRoomOperation.ChestState,Home,5));
        Expect(p.ack==4 && p.item.shrinks==1 && p.source.IsRegistered(chest) && !p.dungeon.created.IsRegistered(chest)
            && !chest.IsLocked && chest.unlocks==1 && p.item.moves==(operation==DrillRoomOperation.Duplicate?2:0),"terminal chest state");
    }
    public static void Late() {
        var p=new Client();p.Deliver(p.Packet(1,DrillRoomOperation.Duplicate,Away,23));
        p.Deliver(p.Packet(2,DrillRoomOperation.ParticipantEnter,Away,24));
        p.Deliver(p.Packet(3,DrillRoomOperation.ChestState,Home,7));
        Expect(p.ack==3 && p.participants==1 && p.item.moves==2 && SpawnManager.calls==0,"no chest required for participant");
        var chest=new Chest{id=42}; StaticReferenceManager.AllChests.Add(chest); Time.unscaledTime+=1; p.TickDrillRooms();
        Expect(p.participants==1 && p.ack==3 && p.acks==3 && p.item.moves==2 && SpawnManager.calls==0 &&
            p.source.IsRegistered(chest) && chest.transform.position.x==7 && chest.unlocks==1,"apply latest only");
        p=new Client();p.Deliver(p.Packet(1,DrillRoomOperation.Fallback,Away,9));
        chest=new Chest{id=42};StaticReferenceManager.AllChests.Add(chest);Time.unscaledTime+=1;
        p.Deliver(p.Packet(2,DrillRoomOperation.ChestState,Home,6));
        Expect(p.source.IsRegistered(chest) && chest.transform.position.x==6 && chest.specRigidbody.count==1
            && SpawnManager.calls==0 && chest.kills==0,"same-tick bind must not play superseded state");
        p=new Client();p.Deliver(p.Packet(1,DrillRoomOperation.Fallback,Away));p.ClearDrillRooms();
        chest=new Chest{id=42};StaticReferenceManager.AllChests.Add(chest);Time.unscaledTime+=1;p.TickDrillRooms();
        Expect(chest.specRigidbody.count==0 && p.drillRoomAppliedSequence==0 && p.drillClientRooms.Count==0,"floor cleanup");
        p.Deliver(p.Packet(1,DrillRoomOperation.Fallback,Away,9));
        Expect(chest.transform.position.x==9 && p.dungeon.created.IsRegistered(chest),"already present chest");
    }
    public static void Errors() {
        var p=new Client();
        p.Deliver(p.Packet(1,DrillRoomOperation.Expand));
        Expect(p.acks==0 && p.item.expands==0,"orphan shape");
        p.dungeon.fail=true;p.Deliver(p.Packet(1,DrillRoomOperation.Duplicate));
        Expect(p.acks==0 && !p.drillReplayCreation.HasValue,"null native room");
        p.dungeon.fail=false;p.TickDrillRooms(); Expect(p.ack==1,"retry failed creation");
        p.dungeon.data.indexed=null;p.Deliver(p.Packet(2,DrillRoomOperation.Shrink));
        Expect(p.ack==1 && p.item.shrinks==0,"unregistered context");
        p.dungeon.data.indexed=p.dungeon.created;p.TickDrillRooms();Expect(p.ack==2 && p.item.shrinks==1,"restored registration");
        p=new Client();p.dungeon.delay=true;p.Deliver(p.Packet(1,DrillRoomOperation.CreepyEye));p.TickDrillRooms();
        Expect(p.acks==0 && p.dungeon.creates==1,"eye indexing");
        p.dungeon.data.indexed=p.dungeon.created;p.TickDrillRooms();Expect(p.ack==1,"eye ack");
    }
    public static void WarmPath() {
        var p=new Client(); p.Deliver(p.Packet(1,DrillRoomOperation.Fallback,Home));
        StaticReferenceManager.AllChests.Add(new Chest{id=41});
        Test.Warm("Missing chest retry",delegate {
            Time.unscaledTime+=1; p.TickDrillRooms();
            Expect(p.ack==1 && p.dungeon.creates==1,"no topology churn");
        });
        var chest=new Chest{id=42};StaticReferenceManager.AllChests.Add(chest);Time.unscaledTime+=1;p.TickDrillRooms();
        byte[] update=p.Packet(2,DrillRoomOperation.ChestState);
        uint seq=1;
        Test.Warm("ChestState receive/apply + duplicate ACK",delegate {
            ProjectileWire.WriteUInt32(update,8,++seq);
            ProjectileWire.WriteSingle(update,40,5+(seq&1));
            p.Deliver(update);p.HandleDrillRoomEvent(update);
            Expect(p.ack==seq && chest.transform.position.x==5+(seq&1) && p.acks==2*seq-1,"applied latest + retry");
        });
    }
'@
$request = if ($Baseline) {
    'PaydayDrillItem pendingRemoteDrillItem; Chest pendingDrillRequestChest;'
} else {
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.drillRequest').Source
}
if (!$Baseline) {
    $code += Slice $drill 'internal sealed class DrillRoomSentSequenceCore' 'public partial class EtgMultiplayerPlugin'
    $teleporter = Source TeleporterEye
    $code = $code.Replace('ClientJournalRestore pendingTeleporterJournalPosition;',
        (Slice $teleporter 'private readonly DeferredTeleporterJournalPositionCore' 'internal void DeferCompleted(') + '}' +
        'class ClientJournalRestore { public Snapshot snapshot; public TeleporterPositionTicket teleporterTicket; public ClientJournalRestore(TeleporterPositionTicket ticket){teleporterTicket=ticket;snapshot=new Snapshot{position=ticket.snapshot.position};} }')
    # Keep the scheduler observable without accessing the core's private coroutine.
    $code = $code.Replace('void StartCoroutine(IEnumerator task){task.MoveNext();}',
        'IEnumerator lastScheduled; void StartCoroutine(IEnumerator task){lastScheduled=task;task.MoveNext();}').
        Replace('p.gunSoulWorldRecoveryRoutine','p.lastScheduled').Replace('p.gunSoulWorldHistoryApplied','p.GunSoulWorldRecoveryRevision').
        Replace('gunSoulWorldRecovering=CheckpointLocalBlocked=true;','gunSoulWorldProgress.BeginClientRecovery(IsClient);CheckpointLocalBlocked=true;')
    # Only the real receive/request/replay and readiness path is in this fixture.
    # Preserve its owner, narrowed port, and adjunct methods from their live units.
    function RecoveryMembers($TypeName, [string[]]$Names, [string[]]$Overloads = @()) {
        $type = if ($TypeName -ceq 'EtgMultiplayer.EtgMultiplayerPlugin') {
            $rootNode = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source GunSoulWorld)).GetRoot()
            $matches = @($rootNode.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
            if ($matches.Count -ne 1) { throw 'Expected one GunSoulWorld plug-in declaration' }
            $matches[0]
        } else { (Get-TestMember -Index $index -Id "T:$TypeName").Node }
        foreach ($name in $Names) {
            $found = @($type.Members | Where-Object {
                $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            })
            $expected = if ($name -cin $Overloads) { 2 } else { 1 }
            if ($found.Count -ne $expected) { throw "Expected $expected members $TypeName.$name; found $($found.Count)" }
            foreach ($m in $found) {
                $m.ToString().Replace('EtgMultiplayerPlugin plugin','Client plugin').
                    Replace('EtgMultiplayerPlugin owner','Client owner').Replace('global::EtgMultiplayer.EtgMultiplayerPlugin.', 'Client.').Replace('EtgMultiplayer.EtgMultiplayerPlugin.', 'Client.').Replace('EtgMultiplayerPlugin.', 'Client.')
            }
        }
    }
    $product = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $recovery = @(
        RecoveryMembers $product @('GunSoulWorldObject','GunSoulWorldTransfer','gunSoulWorldState','gunSoulWorldAppliedPlans','gunSoulRecoveryResults',
            'gunSoulWorldProgress','gunSoulWorldRecovering','gunSoulWorldRecoveryReady','GunSoulWorldRecoveryReady',
            'GunSoulWorldRecoveryRevision','GunSoulWorldRecoveryTopologyCut','ReceiveGunSoulWorldFrame','GunSoulWorldRoomsReady',
            'ReplayGunSoulWorldHistory','TickGunSoulWorldRecovery')
        'private sealed class GunSoulWorldRecoveryState {'
        RecoveryMembers "$product.GunSoulWorldRecoveryState" @('gunSoulWorldPending','gunSoulWorldEnd','gunSoulWorldRequestAt','progress',
            'gunSoulWorldPendingLive','gunSoulWorldRecoveryRoutine','HistoryApplied','Recovering','Ready','PersonalSequence',
            'RestorePersonalSequence','CommitPersonalRevival','RecordAppliedHistory','BeginClientRecovery','FinishReplay',
            'ReceiveFrame','TickRecovery','StartReplay')
        '}'
        'private struct GunSoulWorldRecoveryPort {'
        RecoveryMembers "$product.GunSoulWorldRecoveryPort" @('owner','GunSoulWorldRecoveryPort','State','PacketMagic','Revision',
            'End','RequestAt','Pending','CompletedSequence','AppliedTopology','NeedsClientRecovery','Results','PlanApplied','Send',
            'RoomsReady','StartReplay','StartRoutine')
        # Native object retirement is outside this topology fixture. Keep its
        # existing throwing spy so a newly reached retirement cannot pass.
        'internal void Retire(GunSoulResetWire.Step step) { owner.ApplyGunSoulWorldRetirement(step); }'
        '}'
        'private static class GunSoulWorldRecoveryFlow {'
        RecoveryMembers 'EtgMultiplayer.GunSoulWorldRecoveryFlow' @('GunSoulWorldRecoveryBits','GunSoulWorldRecoveryWrite',
            'Acknowledgement','ReceiveFrame','RequestHistory','AdvanceReplay','RoomsReady') @('GunSoulWorldRecoveryWrite')
        '}'
    )
    $code += $recovery -join [char]10
    $service = 'EtgMultiplayer.GunSoulResetOwnershipService'
    $code = $code.Replace('uint ack,gunSoulCompletedSequence;', 'uint ack; uint gunSoulCompletedSequence {get{return gunSoulResetOwnership.CompletedSequence;}}').
        Replace('GunSoulResetPlan gunSoulReset;', 'GunSoulResetPlan gunSoulReset {get{return gunSoulResetOwnership.View;}}').
        Replace('Client() {','Client() {gunSoulResetOwnership=new ResetOwner();')
    $code += 'private struct GunSoulResetHost {' + ((RecoveryMembers "$product.GunSoulResetHost" @('owner','GunSoulResetHost','World',
        'MarkPlanApplied','RecordAppliedHistory','FinishReplay')) -join [char]10) + ' internal void ResetNative(RoomHandler room) { owner.GunSoulResetRooms(room); } }'
    $code += 'readonly ResetOwner gunSoulResetOwnership; class ResetOwner {'
    # Retain the production iterator and bookkeeping; the room-construction
    # boundary is the pre-existing fixture witness that checks the indexed room.
    $code += ((RecoveryMembers $service @('gunSoulCompletedSequence','gunSoulReset','CompletedSequence','View',
        'ReplayGunSoulWorldHistory')) -join [char]10).Replace('GunSoulResetReadView View','GunSoulResetPlan View').
        Replace('GunSoulResetRooms(host, null);','host.ResetNative(null);') + '}'
}
$code = $code.Replace('__DRILL_REQUEST__',$request)
$code = $code.Replace('__GATE__',(Slice $reconnect 'uint? topologyCut = GunSoulWorldRecoveryTopologyCut;' 'bool worldReady = floorReady'))
$code += Slice $drill 'private sealed class DrillTransitionContext' 'private sealed class DrillTransitionIterator'
$code += Slice $drill 'private static readonly MethodInfo DrillExpandRoom' 'private void InstallDrillRoomHooks('
$code += Slice $drill 'private void HandleDrillRoomEvent(' 'partial void ReleaseDrillRoomsOnDisconnect('
$code += Member $drill 'private void ClearDrillRooms('
$code += Member (Source Rooms) 'private static int NetworkRoomKey('
$code += Slice $floor '[System.Runtime.InteropServices.StructLayout(' 'partial void CheckClientPlayerReadyForFloorLoad('
if ($Baseline) {
    $code += Slice $gun '[System.Runtime.InteropServices.StructLayout(' 'private bool GunSoulLivePlayerReady('
    $code += Slice $gun 'private void ReceiveGunSoulWorldFrame(' 'private void ApplyGunSoulWorldRetirement('
    $code += Slice $gun 'private IEnumerator ReplayGunSoulWorldHistory(' 'private void TickGunSoulOnlineRecovery('
}
$code += '}}' + [char]10 + (Slice (Source GunSoulResetWire) 'namespace EtgMultiplayer' '// Overlay each scalar') + '}}'
. (Join-Path $PSScriptRoot '../Session/test_track_q3_sites.ps1') -ProjectionOnly
$units = @($code,(Source DrillRoomWire),(Source ProjectileWire),(Source PacketSlice))
if (!$Baseline) { $units += Source GunSoulWorldReplayProgressCore }
if (!$Baseline) { $units += 'using Chest = Drill.Chest; using PaydayDrillItem = Drill.PaydayDrillItem;' + [char]10 + (Source DrillRequestCore) }
$assembly = New-DrillAssembly $units
$type = $assembly.GetType('Test',$true)
if ($type::Run() -ne 0) { throw 'R22C failed' }
