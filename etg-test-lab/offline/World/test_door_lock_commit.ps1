using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
function Project([string]$path, [string]$names) {
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $path))).GetRoot()
    $members = $tree.DescendantNodes() | Where-Object { $_.Parent -is [ClassDeclarationSyntax] -and $_.Parent.Parent -is [NamespaceDeclarationSyntax] }
    foreach ($name in $names.Split()) {
        $selected = @($members | Where-Object {
            if ($_ -is [FieldDeclarationSyntax]) { $_.Declaration.Variables[0].Identifier.ValueText -ceq $name }
            else { $_.Identifier.ValueText -ceq $name }
        })
        if ($selected.Count -ne 1) { throw "Ambiguous or missing $name in $path" }
        $selected[0].ToString()
    }
}
$door = 'World/EtgMultiplayerDoorLock.cs'
$members = Project $door (@(
    'DoorLockInteractRange DoorLockRetryInterval DoorStateLifetime DoorLockAppliesPerFrame DoorLockQueueLimit DoorLockLedgerRefund DoorLockLedgerRejected'
    'PendingDoorLockRequest DoorLockState doorLockState ratRefundPendingById doorStateById PendingDoorLockState pendingDoorStates PendingDoorLockApply'
    'DoorStateApplyScopeCore doorStateApplyScope applyingDoorState doorLockRequests doorLockUnlocksApplied doorLockStatesReceived doorLockKeysCharged doorLockSyncEnabled'
    'SyncDoorMode LocalDoorSlot BuildDoorRequest HandleDoorLockRequest TickDoorLockApplies ApplyDoorLockRequest PublishDoorState SendDoorStateTo'
    'HandleDoorLockState TryApplyDoorState TakePendingDoorRequest RatRejectRefundFlags TryRelockRatDoor ReplayDoorLockSnapshotsTo'
    'DoorCentre DoorIsLocked DoorIsBusted UnlockDoor BreakDoorLock'
) -join ' ')
$refund = Project $door 'TryRefundRatKey'
$refund = $refund.Remove($refund.IndexOf('else if (lockMode == DoorLockWire.LockModeResourcefulRat)')) + $refund.Substring($refund.LastIndexOf('else return false;'))
$authority,$shared = Project 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerSharedKeys.cs' 'UseAuthority TryOpenSharedKeyLock'
$protocol = Project 'Networking/EtgMultiplayerProtocol.cs' 'Magic Revision'
$wire = [IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerDoorLockWire.cs'))
$ledger = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Economy/EtgMultiplayerTransactionLedger.cs'))
$fixture = @"
using System;
using System.Collections.Generic;
using Wire=EtgMultiplayer.DoorLockWire;
namespace EtgMultiplayer {
static class WireProtocol { $($protocol -join "`n") }
static class SharedKeySettlement { $authority }
enum SharedKeyCategory { Door, Lock, Oubliette }
enum SharedKeyReason { InsufficientKeys }
class SharedKeyTxOutcome { public int ReservedCost=1; public SharedKeyReason Reason; }
struct Vector2 {
    public float x,y;
    public Vector2(float left,float top) { x=left; y=top; }
    public float sqrMagnitude { get { return x*x+y*y; } }
    public static Vector2 operator -(Vector2 left,Vector2 right) { return new Vector2(left.x-right.x,left.y-right.y); }
}
class Peer { public int assignedSlot=1; public PeerHandle handle; public EnvironmentTransactionLedger environmentLedger=new EnvironmentTransactionLedger(); }
struct PeerHandle {} class GameObject {} class Dungeon {} static class Time { public static float unscaledTime=10; }
class PlayerController { public PlayerController carriedConsumables { get { return this; } } public int ResourcefulRatKeys; }
class GameManager { public static bool HasInstance=true; public static GameManager Instance=new GameManager(); public PlayerController PrimaryPlayer; }
class NativeLock {
    public NativeLock transform { get { return this; } } public Vector2 position;
    public bool isLocked=true, lockIsBusted; public int calls, normalReturns; public string fault;
    public void Change(bool bust) {
        calls++;
        if (fault=="before") throw new InvalidOperationException("before");
        if (fault!="noop") {
            if (fault=="opposite") bust=!bust;
            if (bust) lockIsBusted=true; else isLocked=false;
        }
        if (fault=="after" || fault=="opposite") throw new InvalidOperationException("after");
        normalReturns++;
    }
    public void BreakLock() { Change(true); }
}
class DungeonDoorController:NativeLock {
    public object LockAnimator=new object(), ChainsAnimator=new object(); public bool IsSealed;
    public void Unlock() { Change(false); }
}
class InteractableLock:NativeLock {
    public enum InteractableLockMode { NORMAL }
    public InteractableLockMode lockMode; public bool Suppress;
    public bool IsLocked { get { return isLocked; } } public bool IsBusted { get { return lockIsBusted; } }
    public void ForceUnlock() { Change(false); }
}
public class EtgMultiplayerPlugin {
    const int MaxPeers=3, id=42; const byte mySlot=1; uint sessionEpoch=7; int hostFloorCounter=2,myFloor=2;
    bool IsClient, hosting=true, sessionStarted=true, verboseLogs, SharedKeysActive=true;
    List<Peer> peers=new List<Peer>(); Peer peer=new Peer();
    NativeLock targetLock; byte kind,mode; int broadcasts, direct, reserved, settled, paid;
    byte[] last; EtgMultiplayerPlugin client;
    void Publish(byte[] packet) {
        if (!Wire.ValidateState(packet)) throw new Exception("invalid state packet");
        last=packet; client.HandleDoorLockState(packet);
    }
    void BroadcastWorldPacket(byte[] packet) { broadcasts++; Publish(packet); }
    void SendWorldPacket(byte[] packet,PeerHandle source) { direct++; Publish(packet); }
    void LogBoth(string message) {} void DoorLog(string category,string message) {}
    string DoorMissDetails(byte doorClass,Vector2 position) { return ""; }
    bool DoorLockSceneReady() { return true; }
    bool IsDoorObjectLive(object item) { return item==targetLock; }
    void CollectDoorSnapshotTargetsInto(List<object> targets) { targets.Add(targetLock); }
    bool DescribeDoor(object item,out byte doorClass,out byte lockMode,out Vector2 position) {
        doorClass=kind; lockMode=mode; position=targetLock.position; return true;
    }
    int DoorIdFor(byte doorClass,byte lockMode,Vector2 position) { return id; }
    bool TryResolveDoorObject(byte doorClass,byte lockMode,int key,Vector2 position,out object target) { target=targetLock; return key==id; }
    bool TryCoopPosition(int slot,out Vector2 position) { position=targetLock.position; return slot==1; }
    static void DiscardDoorLockAnimators(DungeonDoorController door) { throw new Exception(); }
    static void RemoveDoorRegistration(DungeonDoorController door) { throw new Exception(); }
    bool RelockDoor(object target,bool forUnlock=false) { targetLock.isLocked=true; targetLock.lockIsBusted=false; return true; }
    int sharedKeyFloor=2, SharedKeyCount=2, TotalReserved;
    EtgMultiplayerPlugin sharedKeyLedger { get { return this; } }
    EtgMultiplayerPlugin sharedKeysLocalState { get { return this; } }
    EtgMultiplayerPlugin sharedKeyEntrance { get { return this; } }
    List<InteractableLock> WorldLocks=new List<InteractableLock>();
    bool SharedKeyHostReady() { return true; } bool IsSharedKeyEntranceLock(object target) { return false; }
    int SharedKeyTarget(SharedKeyCategory category,int key) { return key; }
    bool ReserveSharedKeys(int slot,int key,int count,SharedKeyCategory category,bool charge,out SharedKeyTxOutcome hold) {
        hold=new SharedKeyTxOutcome(); reserved++; return true;
    }
    void SettleSharedKeys(SharedKeyTxOutcome hold,bool opened) { settled++; if (opened) paid++; }
    bool TeamCanAcquireOrdinaryKey() { return true; }
    bool TryApplyOublietteDeficitWaiver(int left,bool acquire,out int cost,out int waived) { throw new Exception(); }
    void BroadcastSharedKeySnapshot() { throw new Exception(); } void PublishLocalDoorChange(object target,byte state) { throw new Exception(); }
    $shared
    $refund
    $($members -join "`n")
    static int failures;
    string label;
    void Check(bool ok,string reason) { if (!ok) { failures++; Console.Error.WriteLine(label+": "+reason); } }
    static NativeLock Make(bool rat) { return rat?(NativeLock)new InteractableLock():new DungeonDoorController(); }
    void Setup(bool rat,string fault,byte want) {
        label=(rat?"rat ":"door ")+fault+" want="+want;
        GameManager.Instance.PrimaryPlayer=new PlayerController();
        targetLock=Make(rat); targetLock.fault=fault;
        kind=rat?Wire.ClassInteractableLock:Wire.ClassDoorController; mode=rat?Wire.LockModeRatReward:Wire.LockModeNormal;
        client=new EtgMultiplayerPlugin { IsClient=true, hosting=false, targetLock=Make(rat) };
    }
    byte[] Request(uint txn,byte want) {
        var pending=new PendingDoorLockRequest { id=id, txn=txn, want=want, doorClass=kind, lockMode=mode };
        client.doorLockState.pendingDoorRequests.Add(pending); client.doorLockState.pendingDoorRequestsByTxn.Add(txn,pending);
        if (mode==Wire.LockModeRatReward) client.targetLock.isLocked=false;
        byte[] packet=client.BuildDoorRequest(txn,id,kind,mode,want,targetLock.position);
        HandleDoorLockRequest(packet,peer); return packet;
    }
    byte State { get { return last[Wire.StateOffset]; } }
    byte Revision { get { return last[Wire.StateDoorRevisionOffset]; } }
    int Refunds { get { return GameManager.Instance.PrimaryPlayer.ResourcefulRatKeys; } }
    void AssertTerminal(byte expected) {
        Check(broadcasts==1 && State==expected && doorStateById[id]==expected,"terminal state="+State+" broadcasts="+broadcasts);
        Check(doorLockUnlocksApplied==(expected==Wire.StateUnlocked?1:0) && doorLockState.doorLockBustedApplied==(expected==Wire.StateBusted?1:0),"success counters");
        Check(client.doorStateById.ContainsKey(id) && client.doorStateById[id]==expected && (expected==Wire.StateBusted?client.targetLock.lockIsBusted:!client.targetLock.isLocked),"client terminal masked");
        Check(!applyingDoorState && !client.applyingDoorState,"scope");
    }
    void Exercise(bool rat,byte want,string fault,bool duplicateQueued) {
        Setup(rat,fault,want); if (duplicateQueued) label+=" queued-duplicate";
        var packet=Request(10,want);
        if (duplicateQueued) {
            HandleDoorLockRequest(packet,peer); Check(last==null && targetLock.calls==0,"premature duplicate reply");
        }
        TickDoorLockApplies();
        bool refused=fault=="before" || fault=="noop";
        byte expected=(want==Wire.WantBusted)^(fault=="opposite")?Wire.StateBusted:Wire.StateUnlocked;
        Check(!applyingDoorState && targetLock.calls==1 && reserved==0,"first application");
        if (refused) {
            Check(targetLock.normalReturns==(fault=="noop"?1:0) && targetLock.isLocked && !targetLock.lockIsBusted,"native return and unchanged bits");
            Check(doorLockRejects==1 && broadcasts==0 && direct==1 && State==Wire.StateLocked && doorLockUnlocksApplied+doorLockState.doorLockBustedApplied==0,"refusal state="+State+" broadcasts="+broadcasts);
            Check(doorStateById.ContainsKey(id) && doorStateById[id]==Wire.StateLocked && doorLockState.doorRevisionById[id]==Revision && last[Wire.StateUnlockedByOffset]==Wire.NoUnlocker,"locked authority before snapshot");
            Check(client.targetLock.isLocked && !client.targetLock.lockIsBusted && Refunds==(rat?1:0),"relock/refunds="+Refunds);
            byte lockedRevision=Revision;
            HandleDoorLockRequest(packet,peer); TickDoorLockApplies();
            Check(targetLock.calls==1 && State==Wire.StateLocked && Revision==lockedRevision && Refunds==(rat?1:0),"duplicate refusal");
            Check(last[Wire.StateFlagsOffset]==(rat?Wire.StateFlagRefund:0),"refund flag");
            if (rat || fault=="noop") {
                int sent=direct; ReplayDoorLockSnapshotsTo(peer.handle);
                Check(direct==sent+(rat?0:1) && State==Wire.StateLocked,"false reconnect state");
            }
            targetLock.fault=fault=="noop"?"success":"after"; Request(11,want); TickDoorLockApplies();
            Check(Wire.IsNewerRevision(Revision,lockedRevision),"locked revision="+lockedRevision+" success="+Revision);
        }
        AssertTerminal(expected);
        int calls=targetLock.calls; byte revision=Revision;
        HandleDoorLockRequest(packet,peer); TickDoorLockApplies();
        Check(targetLock.calls==calls && calls==(refused?2:1) && State==expected && Revision==revision && last[Wire.StateFlagsOffset]==0,"late duplicate");
        ReplayDoorLockSnapshotsTo(peer.handle);
        Check(State==expected && Revision==revision && BitConverter.ToUInt32(last,Wire.TxnOffset)==0 && Refunds==(refused && rat?1:0),"reconnect/refund");
        if (rat) {
            var extra=Request(12,want); TickDoorLockApplies(); HandleDoorLockRequest(extra,peer);
            Check(targetLock.calls==calls && Refunds==(refused?2:1) && client.doorLockState.doorLockRatRefunds==Refunds,"already open refund once");
        }
        if (expected==Wire.StateBusted) {
            var again=Request(12,Wire.WantBusted); TickDoorLockApplies();
            HandleDoorLockRequest(again,peer); TickDoorLockApplies();
            Check(targetLock.calls==calls && doorLockState.doorLockBustedApplied==1 && doorLockUnlocksApplied==0
                && State==Wire.StateBusted && BitConverter.ToUInt32(last,Wire.TxnOffset)==12,"already busted: new txn and retransmission must not count again");
        }
    }
    void AlreadyBusted() {
        Setup(false,"before",Wire.WantBusted); targetLock.lockIsBusted=true;
        var packet=Request(10,Wire.WantBusted); TickDoorLockApplies();
        HandleDoorLockRequest(packet,peer); TickDoorLockApplies();
        Check(targetLock.calls==0 && doorLockState.doorLockBustedApplied==0 && doorLockUnlocksApplied==0 && doorLockRejects==0
            && broadcasts==1 && direct==1 && State==Wire.StateBusted && client.targetLock.lockIsBusted,"pre-existing busted lock must only replay");
    }
    void Shared(string fault) {
        Setup(false,fault,Wire.WantKey); var packet=Request(10,Wire.WantKey); HandleDoorLockRequest(packet,peer);
        TickDoorLockApplies(); HandleDoorLockRequest(packet,peer); TickDoorLockApplies();
        int opened=fault=="before"?0:1;
        Check(targetLock.calls==1 && reserved==1 && settled==1 && paid==opened && doorLockKeysCharged==opened && broadcasts==opened,"shared key settle once");
        Check(State==(opened==0?Wire.StateLocked:Wire.StateUnlocked) && last[Wire.StateUnlockedByOffset]==(opened==0?Wire.NoUnlocker:mySlot),"shared unlocker");
    }
    public static void Run() {
        foreach (byte want in new[]{Wire.WantUnlocked,Wire.WantBusted}) {
            foreach (string fault in new[]{"before","after","noop","opposite","success"}) new EtgMultiplayerPlugin().Exercise(false,want,fault,false);
        }
        new EtgMultiplayerPlugin().AlreadyBusted();
        foreach (string fault in new[]{"before","after","noop","success"}) new EtgMultiplayerPlugin().Exercise(true,Wire.WantUnlocked,fault,false);
        foreach (string fault in new[]{"before","after","success"}) new EtgMultiplayerPlugin().Shared(fault);
        new EtgMultiplayerPlugin().Exercise(true,Wire.WantUnlocked,"before",true);
        if (failures!=0) throw new Exception("door commit failures="+failures);
        Console.WriteLine("PASS door requests, unchanged normal returns, already busted, final bits, revision, replay, rat refunds and shared key settlement");
    }
}
}
"@
$sources = @($wire,$ledger,$fixture)
$usings = [regex]::Matches(($sources -join "`n"),'(?m)^using [^;]+;') | ForEach-Object Value | Sort-Object -Unique
Add-Type -TypeDefinition (($usings + ($sources -replace '(?m)^using [^;]+;','')) -join "`n") -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
