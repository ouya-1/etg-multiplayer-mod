using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
function Project([string]$file, [string]$names, [string]$owner='EtgMultiplayerPlugin') {
    $path = Join-Path $src "$file.cs"
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    $type = $tree.DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner }
    foreach ($name in $names.Split()) {
        $selected = @($type.Members | Where-Object {
            if ($_ -is [FieldDeclarationSyntax]) { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            else { $_.Identifier.ValueText -ceq $name }
        })
        if (!$selected.Count) { throw "Missing $file.$name" }
        $selected | ForEach-Object { $_.ToString() }
    }
}
$environment = 'World/EtgMultiplayerEnvironment'
$requests = $environment+'Requests'
$views = $environment+'ReplayViews'
$state = $environment+'State'
$constants = Project 'Networking/EtgMultiplayerProtocol' 'Magic Revision' WireProtocol
$writer = Project 'Networking/EtgMultiplayerProjectileWire' 'FloatBits WriteUInt16 WriteUInt32 WriteSingle' ProjectileWire
$ledger = Project $state (@(
    'tableRevisions tableDirections tableFlipPositions tablePendingPushRevisions flipDue tableFlipSentAt tablePushAuthors'
    'pendingTableFlips pendingTableFlipAttempts pendingTableFlipFirstAt pendingTableFlipRetryAt environmentIndex environmentIndexMissingUntil'
    'environmentTableIdByInstance environmentFrozenIdByInstance tableList environmentSceneObjects'
    'environmentStates pendingEnvironmentStates environmentKindWarm replayQueue pendingEnvironmentReplayAttempts pendingEnvironmentReplayFirstAt'
    'environmentReplaysGaveUp environmentReplaysGiveUpLogged environmentReplaysDeferred pendingEnvironmentReplays pendingEnvironmentReplayAt'
    'pendingEnvironmentReplayEpoch pendingEnvironmentReplayFloor pendingEnvironmentReplayDeferredAt environmentReplaysStale environmentReplaysPendingMax'
) -join ' ') EtgMultiplayerEnvironmentState
$queue = Project $state 'environmentColumnRegressions replayingEnvironment BeginEnvironmentReplay EndEnvironmentReplay ReplayingEnvironment RecordColumnRegression' EnvironmentReplayQueueCore
$members = @(
    Project $environment 'EnvironmentState EnvironmentLedger EnvironmentDue ChestEnd ChestEndFor MsgEnvironmentState EnvironmentAppliedReceipt EnvironmentPacketSize ChestFuseDuration EnvironmentFlipDirectionOffset'
    Project $environment 'EnvironmentMinor EnvironmentMajor EnvironmentObject EnvironmentTableSpawn EnvironmentChest EnvironmentTrap EnvironmentAlive EnvironmentBroken EnvironmentSpawned EnvironmentOpened EnvironmentTriggered EnvironmentColumn EnvironmentPedestal EnvironmentColumnCracked'
    Project $environment 'EnvironmentSourceState EnvironmentIndexCapacity EnvironmentReplayMaxAttempts EnvironmentTerminalReplayRetrySeconds EnvironmentSnapshotReplayMaxBackoffSeconds EnvironmentReplayAttemptWindowSeconds EnvironmentReplayGiveUpLogCap EnvironmentReplayRetrySeconds'
    Project $requests 'EnvironmentChestFuseLit EnvironmentChestFuseKilled EnvironmentChestFuseExploded EnvironmentChestMimicTransformed IsChestFuseStatus ClientRecoveryEnvironmentHeld DeferEnvironmentReplay ClearPendingEnvironmentReplay EnvironmentReplayEpisodeClear EnvironmentReplayEpisodeExhausted DrainEnvironmentReplays IsReceiptTerminal ConfirmEnvironmentApplied'
    Project $environment 'FrozenEnvironmentId MsgTableFlip TableFlipPacketSize'
    Project ($environment+'IdentityIndex') 'IndexEnvironmentObject TableId'
    Project $views 'BrokenFoldingTable TrySpawnFoldingTable ReadFoldingTableSource PublishFoldingTable SpawnFoldingTableAuthoritative AvailableFoldingId BindFoldingTable'
    Project $views 'BuildEnvironmentStatePacket PublishEnvironmentState PublishTableFlip HandleTableFlip EnvironmentTableFlipEpisodeClear EnvironmentTableFlipEpisodeStart'
    Project $views 'HandleEnvironmentState TryReplayMajorHitPoints TryReplayBrokenMajor'
    Project 'World/EtgMultiplayerChestCarrySource' 'EnvironmentChestCarried'
    Project 'World/EtgMultiplayerEnvironmentColumns' 'IsColumnTerminalStatus'
)
$ports = Project '../etg-test-lab/offline/World/EnvironmentTerminalReplayTests' (@(
    'RadialSlowInterfaceTrapAction ReceiveRadialSlowVisualTrap'
    'RatTrapdoorWire RatMazeWire RatBossRoomWire CompatCustomChestWire CompatChestReconnectWire NpcBlocknerWire BossRewardChestPacketSize EnvironmentCursePot MaxPeers'
    'HandleRatTrapdoorState HandleRatMazeState HandleRatBossRoomPacket HandleCustomChestVisualState HandleCompatChestReconnectSnapshot HandleNpcBlocknerState HandleSellPitState HandleCursePotState'
    'HandlePressureDoorState HandleFireplaceState HandleKickableState HandleCrestDoorState TryReplayDragunBridge TryReplayChestFuse IsFinite EnvironmentLogThrottled LogBoth ProfileSeconds PerfDeferredWork'
) -join ' ') EnvironmentTerminalReplayTests
$replay = Project $views 'TryReplayEnvironmentState'
$major = $replay.Substring($replay.IndexOf('if (target == null) target = FindEnvironmentObject'))
$fixture = @"
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
namespace EtgMultiplayer {
class WireProtocol { $($constants -join "`n") }
class ProjectileWire { $($writer -join "`n") }
class EnvironmentReplayQueueCore { $($queue -join "`n") }
class EtgMultiplayerEnvironmentState { public uint terminalAudience; $($ledger -join "`n") }
class Time { public static float unscaledTime; }
class BraveTime { public static float ScaledTimeSinceStartup; }
class Mathf { public static float Min(float left,float right) { return Math.Min(left,right); } public static float Clamp(float value,float min,float max) { return Math.Min(max,Math.Max(min,value)); } }
class PressureDoorWire { public const byte EnvironmentKind=8; }
class FireplaceWire { public const byte EnvironmentKind=9; }
class KickableWire { public const byte EnvironmentKind=10; }
class CrestDoorWire { public const byte EnvironmentKind=11; }
class TorchWire { public const byte EnvironmentKind=14; public static object Read(byte[] packet) { throw new Exception(); } }
class DemonFaceWaterWire { public const byte EnvironmentKind=15; public static object Read(byte[] packet) { throw new Exception(); } }
struct Vector2 {
    public float x,y; public static Vector2 zero;
    public float sqrMagnitude { get { return x*x+y*y; } }
    public Vector2 ToIntVector2(VectorConversions conversion) { return this; }
    public Vector2(float left,float top) { x=left; y=top; }
    public static Vector2 operator -(Vector2 left,Vector2 right) { return new Vector2(left.x-right.x,left.y-right.y); }
}
class DraGunRoomPlaceable {} class Chest {}
class ShrineChestResult { public byte prefab,lootKind,chestType,identifier; public ushort flags; public float x,y,z; }
class Component {
    static int next;
    int instance = ++next;
    public int GetInstanceID() { return instance; }
    public Vector2 position;
    public Component transform { get { return this; } }
}
class MinorBreakable:Component { public bool goopsOnBreak,canSpawnFairy,IsBroken; public void Break() { throw new Exception(); } }
class BreakableObject:Component { public void Break() { throw new Exception(); } }
class MajorBreakable:Component {
    public bool IsDestroyed; public int damages,breaks; public float HitPoints=100;
    public T GetComponent<T>() where T:class { return null; }
    public void ApplyDamage(float delta,Vector2 position,bool explosion,bool ignore,bool source) { damages++; HitPoints-=delta; }
    public void Break(Vector2 direction) { breaks++; IsDestroyed=true; }
}
public partial class EtgMultiplayerPlugin {
    const byte ProtocolRevision=WireProtocol.Revision, EnvironmentDragunBridge=7, EnvironmentTruthChestUnsealed=8, EnvironmentSellPit=16;
    const uint Magic=WireProtocol.Magic; byte mySlot=1;
    bool IsClient=true, clientRecoveryRequired=true, clientHostResumeRequired, gunSoulWorldRecovering, gunSoulWorldRecoveryReady;
    bool verboseLogs, replayingCoopChestBreak, HasManualPeer=true; int manualPeer=1,myFloor=2; uint sessionEpoch=3;
    Stopwatch profileClock=Stopwatch.StartNew();
    EtgMultiplayerEnvironmentState environmentState=new EtgMultiplayerEnvironmentState();
    $($members -join "`n")
    $($ports -join "`n")
    void HandleTorchState(object state) { throw new Exception(); } void HandleDemonFaceWaterState(object state) { throw new Exception(); }
    void ClearPendingEnvironmentRequestsForObject(int id,byte status=0,byte action=0) {}
    bool TryReplayBossRewardChestBirth(int id) { throw new Exception(); }
    bool TryReplayChestOpen(int id,Vector2 position) { throw new Exception(); }
    bool ReplayRetiredChestCarry(int id,Vector2 position) { throw new Exception(); }
    bool BossRewardChestSpawning(Chest chest) { return false; }
    ChestEnd CurrentChestEnd(Chest chest,int id) { throw new Exception(); }
    bool TrackChestEnd(Chest chest,ChestEnd end,object source,bool applied) { throw new Exception(); }
    class Coop { public object routine; }
    Coop ChangeCoopChest(Chest chest,bool coop) { throw new Exception(); }
    void StopChestIdle(Chest chest) { throw new Exception(); }
    Vector2 ClampMajorBreakDirection(Vector2 direction) { return direction; }
    bool PrepareKickableBreak(MinorBreakable minor,Vector2 position) { throw new Exception(); }
    bool EnvironmentReplayAllowed() { return true; }
    bool TryReplayEnvironmentState(byte[] packet,Component target=null,bool indexedOnly=false) {
        int id=BitConverter.ToInt32(packet,8); byte kind=packet[25];
        if (kind!=EnvironmentMajor || packet[24]!=EnvironmentBroken) throw new Exception("unexpected replay");
        var position=new Vector2(BitConverter.ToSingle(packet,16),BitConverter.ToSingle(packet,20));
        $major
    MajorBreakable major; int finds; List<byte[]> receipts=new List<byte[]>();
    Component FindEnvironmentObject(int id,byte kind,Vector2 position,byte source,bool indexedOnly=false) {
        finds++;
        Component target;
        return environmentState.environmentIndex.TryGetValue(id,out target) ? target : major;
    }
    void SendWorldPacket(byte[] packet,int peer) { receipts.Add(packet); }
    static int failures;
    static void Check(bool ok,string reason) { if (!ok) { Console.WriteLine("FAIL "+reason); failures++; } }
    void Receive(uint revision,byte status=EnvironmentAlive,int id=1,float hp=50) {
        var packet=new byte[EnvironmentPacketSize]; ProjectileWire.WriteUInt32(packet,0,Magic); packet[4]=MsgEnvironmentState; packet[7]=ProtocolRevision;
        ProjectileWire.WriteUInt32(packet,8,(uint)id); ProjectileWire.WriteUInt32(packet,12,revision);
        packet[24]=status; packet[25]=EnvironmentMajor; BitConverter.GetBytes(hp).CopyTo(packet,28);
        HandleEnvironmentState(packet);
    }
    bool Cycle(int attempts,float first,float due,uint revision) {
        var queue=environmentState;
        return queue.pendingEnvironmentReplayAttempts[1]==attempts && queue.pendingEnvironmentReplayFirstAt[1]==first
            && queue.pendingEnvironmentReplayAt[1]==due && BitConverter.ToUInt32(queue.pendingEnvironmentReplays[1],12)==revision
            && queue.environmentStates[1].revision==revision;
    }
    bool Empty() {
        var queue=environmentState;
        return queue.pendingEnvironmentReplays.Count+queue.pendingEnvironmentReplayAt.Count+queue.pendingEnvironmentReplayFirstAt.Count
            +queue.pendingEnvironmentReplayAttempts.Count+queue.pendingEnvironmentReplayEpoch.Count+queue.pendingEnvironmentReplayFloor.Count
            +queue.pendingEnvironmentReplayDeferredAt.Count==0;
    }
    void Held() {
        var queue=environmentState;
        for (uint revision=1;revision<=8;revision++) {
            Time.unscaledTime=revision; Receive(revision,hp:90-revision); DrainEnvironmentReplays(1);
            Check(Cycle(1,revision,revision+.25f,revision),"replacement "+revision+" attempts="+queue.pendingEnvironmentReplayAttempts[1]+" first="+queue.pendingEnvironmentReplayFirstAt[1]+" due="+queue.pendingEnvironmentReplayAt[1]);
        }
        Check(finds==0 && queue.environmentStates.Count==1 && queue.pendingEnvironmentReplays.Count==1 && queue.environmentReplaysDeferred==1 && queue.environmentReplaysPendingMax==1,"held occupancy");
        Time.unscaledTime=8.125f; Receive(8); Receive(7); Receive(0); Check(Cycle(1,8,8.25f,8),"held duplicates moved deadline");
        clientRecoveryRequired=false; DrainEnvironmentReplays(1); Check(finds==0,"early drain");
        Time.unscaledTime=8.25f; DrainEnvironmentReplays(1); Check(finds==1 && Cycle(2,8,8.5f,8),"first real miss");
        Time.unscaledTime=8.375f; Receive(7); Receive(8); Check(Cycle(2,8,8.5f,8),"live duplicates moved deadline");
        Time.unscaledTime=8.5f; DrainEnvironmentReplays(1); Check(finds==2 && Cycle(3,8,8.75f,8),"same revision requeue");
        major=new MajorBreakable(); Time.unscaledTime=8.75f; DrainEnvironmentReplays(1);
        Check(Empty() && major.damages==1 && major.HitPoints==82 && receipts.Count==0 && !queue.environmentStates[1].terminalApplied && queue.environmentReplaysGaveUp==0,"latest HP applied without terminal receipt");
    }
    void Capacity() {
        Time.unscaledTime=1;
        for (int key=1;key<=EnvironmentIndexCapacity;key++) Receive(uint.MaxValue,id:key);
        Time.unscaledTime=2; Receive(1); Receive(uint.MaxValue); Receive(1,id:EnvironmentIndexCapacity+1);
        var queue=environmentState;
        Check(Cycle(1,2,2.25f,1) && queue.pendingEnvironmentReplays.Count==EnvironmentIndexCapacity && queue.environmentReplaysDeferred==EnvironmentIndexCapacity
            && !queue.pendingEnvironmentReplayAttempts.ContainsKey(EnvironmentIndexCapacity+1) && queue.pendingEnvironmentReplayFirstAt[2]==1,"wrap and full replacement without eviction");

        int overflow=EnvironmentIndexCapacity+2;
        Receive(2,EnvironmentBroken,overflow);
        Check(!queue.pendingEnvironmentReplays.ContainsKey(overflow) && queue.pendingEnvironmentReplays.Count==EnvironmentIndexCapacity
            && receipts.Count==0 && finds==0,"overflow cannot evict or confirm a held break");
        clientRecoveryRequired=false;
        Time.unscaledTime=2.75f; Receive(2,EnvironmentBroken,overflow);
        Check(!queue.pendingEnvironmentReplays.ContainsKey(overflow) && receipts.Count==0 && finds==0,
            "retry while still full must wait for space");
        major=new MajorBreakable();
        Time.unscaledTime=3; DrainEnvironmentReplays(EnvironmentIndexCapacity);
        Check(Empty(),"recovery drain frees capacity");
        major=new MajorBreakable();
        Time.unscaledTime=10; Receive(1,EnvironmentBroken,overflow);
        Check(major.breaks==0 && receipts.Count==0 && Empty(),"old revision cannot consume the overflow retry");
        Receive(2,EnvironmentBroken,overflow);
        Time.unscaledTime=11; DrainEnvironmentReplays(1);
        Console.WriteLine("Overflow retry: breaks={0}, receipts={1}, pending={2}",major.breaks,receipts.Count,queue.pendingEnvironmentReplays.Count);
        Check(major.breaks==1 && receipts.Count==1 && BitConverter.ToInt32(receipts[0],8)==overflow
            && BitConverter.ToUInt32(receipts[0],12)==2 && Empty(),"same revision must recover a break lost to saturation");
        Receive(1,EnvironmentBroken,overflow); Receive(2,EnvironmentBroken,overflow);
        Check(major.breaks==1 && receipts.Count==2 && Empty(),"only the matching duplicate repeats the receipt");
    }
    void Cross(bool floor) {
        Time.unscaledTime=2; Receive(1); Receive(2,EnvironmentBroken); clientRecoveryRequired=false;
        if (floor) myFloor++; else sessionEpoch++;
        Time.unscaledTime=3; DrainEnvironmentReplays(1);
        Check(environmentState.environmentReplaysStale==1 && Empty() && finds==0 && receipts.Count==0,"stale floor/epoch");
    }
    void Terminal() {
        Time.unscaledTime=0; Receive(1); Receive(2,EnvironmentBroken); Receive(3); clientRecoveryRequired=false;
        for (int step=1;step<=7;step++) { Time.unscaledTime=step*.25f; DrainEnvironmentReplays(1); }
        Check(Cycle(8,0,6.75f,2) && receipts.Count==0 && !environmentState.environmentStates[1].terminalApplied,"terminal backoff");
        Time.unscaledTime=6.75f; DrainEnvironmentReplays(1);
        Check(Cycle(9,0,11.75f,2) && environmentState.environmentReplaysGaveUp==0 && receipts.Count==0,"terminal retained");
        major=new MajorBreakable(); Time.unscaledTime=11; Receive(2,EnvironmentBroken); DrainEnvironmentReplays(1);
        Check(major.breaks==0 && receipts.Count==0,"no early break or confirmation");
        Time.unscaledTime=11.75f; DrainEnvironmentReplays(1);
        Check(Empty() && major.breaks==1 && environmentState.environmentStates[1].terminalApplied && receipts.Count==1
            && BitConverter.ToInt32(receipts[0],8)==1 && BitConverter.ToUInt32(receipts[0],12)==2 && receipts[0][24]==EnvironmentAppliedReceipt
            && receipts[0][26]==EnvironmentMajor && receipts[0][27]==EnvironmentBroken,"confirm only successful terminal");
        Receive(1,EnvironmentBroken); Receive(2,EnvironmentBroken);
        Check(receipts.Count==2 && major.breaks==1 && Empty(),"repeat receipt without repeating native");
    }
    public static void Run(R1FaultPlan weak) {
        FoldingTableReplay(weak);
        new EtgMultiplayerPlugin().Held(); new EtgMultiplayerPlugin().Capacity();
        new EtgMultiplayerPlugin().Cross(false); new EtgMultiplayerPlugin().Cross(true); new EtgMultiplayerPlugin().Terminal();
        if (failures>0) throw new Exception("replay failures="+failures);
        Console.WriteLine("PASS recovery receive, queue, drain, HP, wrap, capacity, stale and terminal receipt");
    }
}
}
"@
$units = foreach ($file in 'Networking/EnvironmentWire','World/EtgMultiplayerEnvironmentRefactorRules','World/EtgMultiplayerTrapAndFuseRules','World/EtgMultiplayerEnvironmentTableReplayCore') {
    [IO.File]::ReadAllText((Join-Path $src "$file.cs")) -replace '(?m)^using System;',''
}
$units += [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'FoldingTableReplayTests.cs'))
$units += [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../Networking/R1FaultEngine.cs')) -replace '(?m)^using .*;', ''
Add-Type -TypeDefinition ((@($fixture) + $units) -join "`n") -CompilerOptions '/langversion:5','/nowarn:0649,0414'
. (Join-Path $PSScriptRoot '../Networking/ProbeNetworkFaults.ps1')
[EtgMultiplayer.EtgMultiplayerPlugin]::Run((Get-ProbeNetworkFaultPlan -Profile Weak80))
