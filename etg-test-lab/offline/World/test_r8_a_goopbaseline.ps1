#requires -Version 7.0
param([switch]$BeforeR8A, [string]$WorkspaceBaseline) # Optional negative control: expect failures on 5c9a31a7.
# Offline C# 5. Compile unchanged product members with the shipping wire and
# transfer tracker. No game assemblies, live sockets, Unity or Harmony runtime.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_v8_r4_goop_baseline_request.ps1')
. (Join-Path $PSScriptRoot 'test_goop_cell_capture.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $PSScriptRoot '../../../src')
$repo = (Join-Path $PSScriptRoot '../../..')
$src = Join-Path $repo 'src'
if ($WorkspaceBaseline) {
    if ($BeforeR8A) { throw 'Select one baseline at a time' }
    $version = git --no-lazy-fetch -C $repo rev-parse --verify --end-of-options "$WorkspaceBaseline^{commit}"
    if ($LASTEXITCODE) { throw 'Cannot resolve Goop workspace baseline' }
    $oldSources = @{}
    foreach ($part in 'Goop','GoopLiveJournal','GoopBaseline') {
        $path = [IO.Path]::GetRelativePath($repo,$byLeaf.get_Item("EtgMultiplayer$part.cs")).Replace('\','/')
        $oldSources[$part] = (git --no-lazy-fetch -C $repo show "${version}:$path") -join "`n"
        if ($LASTEXITCODE) { throw "Cannot read Goop workspace baseline: $path" }
    }
    Write-Output "Goop workspace baseline $version (journal, op, sweeps)"
}
function CheckPath([string]$path) {
    for ($p = [IO.Path]::GetFullPath($path); $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $p" }
    }
}
CheckPath $PSScriptRoot
CheckPath $src
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$units = 'Protocol','Transport','TransportPolicy','ReliableStream','WorkScheduler','GoopWire','BaselineTransfer','CompatCustomGoop' |
    ForEach-Object { $p = $byLeaf.get_Item("EtgMultiplayer$_.cs"); CheckPath $p; $p }

if (!$BeforeR8A) {
    $units += $byLeaf.get_Item('EtgMultiplayerGoopReplayTimingRules.cs'), $byLeaf.get_Item('EtgMultiplayerGoopBaselineReceiptCore.cs'),
        $byLeaf.get_Item('EtgMultiplayerGoopRepairWatermarkCore.cs')
}
function Before([string]$part) {
    $lines = git --no-optional-locks -C $repo show "5c9a31a7:src/EtgMultiplayer$part.cs"
    if ($LASTEXITCODE) { throw "Missing 5c9a31a7 $part" }
    $lines -join [Environment]::NewLine
}

# Test the real gates, hooks, ledger, pacing and hash functions, not copies.
$members = @'
GoopNativeCells GoopNativeCellExists GoopNativeCellState GoopNativeCell GoopNativeCollectCells GoopNativeRemoveCell
GoopNativeAddRefresh GoopReadAddRefresh GoopReplayCellAdd GoopCellCreation
GoopNativeRestoreBatch GoopNativeChunkKey MarkGoopCellDirty GoopLiveCoverage
GoopCausalAddPrefix GoopHasNewerCellCreation
GoopClientRemoveCellWritePrefix GoopClientRemoveListPrefix GoopClientRemoveListFinalizer IsClientGoopBaselineInstalling
GoopBaselineChunk PendingGoopChunkPacket GoopBaselineBudgetMath GoopBaselineInstallation GoopInstallQueued GoopBaselineElapsed GoopBaselinePin
GoopBaselineClaimDeadline GoopAgeCountdown GoopDecodeCountdown GoopWireCellToNative GoopDefinitionByIndexForClaim
GoopManagerForClaim GoopBaselineChunkReady ReadGoopBaselineId HandleGoopBaselineBegin HandleGoopBaselineEnd
ProcessGoopBaselineEndNow TickGoopBaselineInstall GoopBaselineBeginCommit GoopBaselineCommitStep GoopBaselineCompleteCommit
GoopBaselineManifestSweepStep GoopBaselineManifestSweepNextManager GoopBaselineDrainStep GoopBaselineSweepStep
GoopBaselineSweepComplete GoopBaselineCoverStep GoopBaselineReportStep MarkGoopBaselineVerified PublishGoopBaselineCut
EnqueueGoopInstall CompactGoopInstallQueue DropSupersededGoopInstall GoopBaselineResetCommit GoopBaselineReleaseClaim
ResetGoopBaselineInstallLedger RetireGoopBaselineIfFloorChanged AbandonGoopBaselineAssembly ClearGoopBaselineFloorState ClearGoopChunkInboundQueue
QueueOrSendGoopBaselineRefusal FlushPendingGoopBaselineRefusal ClearPendingGoopBaselineRefusal
TickGoopBaselineWatchdog TickGoopRepair GoopRepairSettled GoopBaselineWantAllowed RequestGoopReplay RequestGoopBaseline
GoopCut MinGoopUnresolved GoopDefinitionWant NoteGoopDefinitionNeed GoopHostRequestWork HandleGoopRequest
NoteGoopHostRequest GoopTransferFloor CanOpenBaselineTransfers BaselineTransfers BaselineStreamPeer
GoopDefinitionKey GoopDefinitionIndexFor GoopDefinitionByIndex ActiveCustomGoops BuildGoopDefinitionTable HandleGoopDefinitions
GoopDefinitionTableFingerprint GoopDefinitionFingerprint MixGoopString MixBits MixGoopDefinition MixGoopEffect
GoopFingerprintMixer GoopFloatBits
GoopAddObservation GoopAddObservationHook GoopAddPositionPrefix GoopAddPositionPostfix GoopAddPositionScope
GoopObserveAddCreation GoopObserveAddRefresh GoopAddPointsPrefix GoopAddPointsPostfix GoopAddChanged
GoopCellRefreshKey ShouldThrottleGoopCellRefresh TrackFriendlyGoopCellAdd TrackFriendlyGoopCellRemove SetFriendlyGoopCell
ShouldSuppressFriendlyGoopDamage GoopPrimitivePrefix GoopPrimitiveExit GoopCirclePostfix GoopPrimitiveBurnOutcome
GoopCellAuthorityHost GoopCellCaptureGate GoopRecord GoopRecordCell GoopPublishAllowed GoopAppend GoopOp PendingGoopOp
GoopTickClock goopHostTick SanitizeGoopFadePeriod IsGoopIgniteKind IsGoopTransformKind GoopTransformLifespanSeconds
NoteGoopUnjournaledMutation NoteGoopCutManagerMutation BuildGoopOps RemainingTicks
'@ -split '\s+'
if ($BeforeR8A) { $members = $members -cne 'GoopLiveCoverage' -cne 'GoopBaselineInstallation' -cne 'RetireGoopBaselineIfFloorChanged' }
else { $members = @($members | Where-Object { $_ -cnotin 'GoopCellCreation','GoopHasNewerCellCreation' }) + 'FriendlyGoopReplayGuardCore' }
$fixture = @'
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
namespace UnityEngine {
// Both the host fixture and standalone journal observe the same deterministic engine clock.
static class Time { public static float unscaledTime; public static float realtimeSinceStartup { get { return unscaledTime; } } public static int frameCount; }
}
namespace EtgMultiplayer {
public sealed class HarmonyPriority : Attribute { public HarmonyPriority(int n) {} }
static class Priority { public const int First = 1; }
static class BraveTime { public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } } }
class GameManager { public static GameManager Instance = new GameManager(); public bool IsLoadingLevel; }
public struct IntVector2 : IEquatable<IntVector2> {
    public int x, y;
    public IntVector2(int a,int b) { x=a; y=b; }
    public bool Equals(IntVector2 p) { return x==p.x && y==p.y; }
    public override int GetHashCode() { return x*397 ^ y; }
}
public class IntVector2EqualityComparer : IEqualityComparer<IntVector2> {
    public bool Equals(IntVector2 a, IntVector2 b) { return a.Equals(b); }
    public int GetHashCode(IntVector2 a) { return a.GetHashCode(); }
}
public enum VectorConversions { Floor }
public struct Vector2 {
    public float x,y;
    public static Vector2 operator /(Vector2 a, float v) { return new Vector2 { x=a.x/v,y=a.y/v }; }
    public IntVector2 ToIntVector2(VectorConversions v) { return new IntVector2((int)x,(int)y); }
}
class GameActor { public GameActor specRigidbody; public Vector2 UnitCenter; }
class PlayerController : GameActor { public PlayerController() { specRigidbody=this; } }
static class FoyerLobbyRules { public static bool FriendlyGoopDamageAllowed(bool allowed) { return allowed; } }
public class GameActorEffect {
    public string effectIdentifier; public bool AffectsPlayers, AffectsEnemies;
    public int resistanceType, stackMode; public float duration, maxStackedDuration;
}
public class GameActorSpeedEffect : GameActorEffect { public float SpeedMultiplier,CooldownMultiplier; public bool OnlyAffectPlayerWhenGrounded; }
public class GameActorHealthEffect : GameActorEffect { public float DamagePerSecondToEnemies; public bool ignitesGoops; }
public class GameActorFireEffect : GameActorHealthEffect { public bool IsGreenFire; }
public class GameActorCharmEffect : GameActorEffect {}
public class GameActorCheeseEffect : GameActorEffect { public float CheeseAmount,CheeseGoopRadius; public GoopDefinition CheeseGoop; }
public class GoopDefinition {
    public string name="local"; public DeadlyDeadlyGoopManager manager;
    public float lifespan=5, fadePeriod, lifespanRadialReduction, damageToPlayers=1, delayBeforeDamageToPlayers,
        damagePerSecondtoEnemies, igniteSpreadTime, selfIgniteDelay, ignitedLifetime, playerStepsLifetime,
        fireDamageToPlayer, fireDamagePerSecondToEnemies, electrifiedDamageToPlayer, electrifiedDamagePerSecondToEnemies,
        electrifiedTime, freezeLifespan, freezeSpreadTime, PercentAmmoDrainPerSecond;
    public bool usesLifespan=true, damagesPlayers=true, damagesEnemies, isOily, eternal, CanBeIgnited, SelfIgnites,
        ignitionChangesLifetime, playerStepsChangeLifetime, fireBurnsEnemies, CanBeElectrified, CanBeFrozen, UsesGreenFire,
        AppliesSpeedModifier, AppliesSpeedModifierContinuously, AppliesDamageOverTime, DrainsAmmo, AppliesCharm, AppliesCheese;
    public int damageTypes;
    public GameActorEffect fireEffect, SpeedModifierEffect, HealthModifierEffect, CharmModifierEffect;
    public GameActorCheeseEffect CheeseModifierEffect;
    public class GoopDamageTypeInteraction { public int damageType,ignitionMode; public bool electrifiesGoop,freezesGoop; }
    public List<GoopDamageTypeInteraction> goopDamageTypeInteractions;
}
public class DeadlyDeadlyGoopManager {
    public class GoopPositionData {
        public float remainingLifespan=5; public bool lifespanOverridden,HasPlayedFireOutro,IsOnFire,eternal;
        public int hasBeenFrozen,lastSourceID=-1;
    }
    public static readonly Dictionary<IntVector2,DeadlyDeadlyGoopManager> allGoopPositionMap =
        new Dictionary<IntVector2,DeadlyDeadlyGoopManager>();
    public readonly Dictionary<IntVector2,GoopPositionData> m_goopedCells = new Dictionary<IntVector2,GoopPositionData>();
    public readonly List<IntVector2> m_removalPositions = new List<IntVector2>();
    public const float GOOP_GRID_SIZE=0.25f;
    public readonly GoopDefinition goopDefinition=new GoopDefinition();
    public DeadlyDeadlyGoopManager() { goopDefinition.manager=this; }
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition d) { return d.manager; }
    public int GetInstanceID() { return GetHashCode(); }
    public void SetDirty(IntVector2 cell) {}
    public int removeMode, removes; public bool authorized=true, skip, change;
    public void RemoveGoopedPosition(IntVector2 cell) {
        if(!EtgMultiplayerPlugin.GoopClientRemoveCellWritePrefix()) { authorized=false; return; }
        authorized &= EtgMultiplayerPlugin.InSweep;
        if(removeMode==2) throw new InvalidOperationException("native refusal");
        if(removeMode==0 && m_goopedCells.Remove(cell)) {
            DeadlyDeadlyGoopManager owner;
            if(allGoopPositionMap.TryGetValue(cell,out owner) && owner==this) allGoopPositionMap.Remove(cell);
            removes++;
        }
    }
    // Model the installed transpiler's two success sites, including an early
    // return on a cell which was already occupied. Run the actual add hooks.
    public void AddGoopedPosition(IntVector2 cell,float fraction,bool suppress,int source,int frame) {
        EtgMultiplayerPlugin.GoopAddObservation state;
        if(!EtgMultiplayerPlugin.GoopAddPositionPrefix(this,cell,out state)) return;
        if(!skip) {
            GoopPositionData d;
            if(!m_goopedCells.TryGetValue(cell,out d)) {
                m_goopedCells.Add(cell,new GoopPositionData());
                allGoopPositionMap[cell]=this;
                EtgMultiplayerPlugin.GoopObserveAddCreation();
            } else {
                EtgMultiplayerPlugin.GoopObserveAddRefresh(d);
                if(change) d.remainingLifespan+=1;
            }
        }
        EtgMultiplayerPlugin.GoopAddPositionPostfix(this,cell,fraction,suppress,source,frame,state);
    }
}
public partial class EtgMultiplayerPlugin {
    const byte ProtocolRevision=WireProtocol.Revision;
    const int MaxPeers=3;
    static EtgMultiplayerPlugin Instance;
    internal static bool InSweep { get { return Instance.goopNativeInstalling && Instance.applyingNetworkGoop && Instance.goopCellReplayGuard>0; } }
    bool hosting,sessionStarted=true,verboseLogs,lobbyRules,pendingStartSeen;
    object clientLoadingFloor; int myFloor=1,hostFloorCounter=1,sessionEpoch=1;
    bool IsClient { get { return !hosting; } }
    internal class Peer { public int assignedSlot=1; public PeerHandle handle=new PeerHandle { id=99 };
        public Guid incarnationId; public ulong goopBandFirst; public float goopFreshBaselineAt; }
    readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    Peer FindPeerBySlot(int slot) { foreach(var pair in peers) if(pair.Value.assignedSlot==slot)return pair.Value; return null; }
    readonly FrameWorkGovernor workGovernor=new FrameWorkGovernor();
    PeerHandle manualPeer; bool HasManualPeer { get { return true; } }
    bool IsWorldSessionEnvelopeReady(){ return true; }
    bool PeerSendable(PeerHandle peer){ return true; }
    readonly List<byte[]> sent=new List<byte[]>();
    void SendWorldPacket(byte[] packet,PeerHandle h) { sent.Add(packet); }
    SendResult reportOutcome = SendResult.Sent;
    SendResult TrySendWorldPacketToPeer(byte[] packet,PeerHandle h) {
        if(reportOutcome!=SendResult.Sent) {
            if(reportOutcome==SendResult.BufferConsumed) sent.Add(packet);
            return reportOutcome;
        }
        sent.Add(packet); return SendResult.Sent;
    }
    void LogBoth(string s) {}
    void EnqueueGoopLogLine(string s) {}
    void GoopBaselineLogInstallSamples() {}
    void GoopBaselineRecordInstallSample(float ms,int frame,int batches,int cells,int extras,int gc) {}
    int GoopBaselineGcCount() { return 0; }
    void TryGoopBaselineWarmUp(){ throw new NotSupportedException(); }
    void ClearGoopBaselineSender() {}
#if !GOOP_WORKSPACES
    void QueueGoopChargeRepair(GoopOp o,Peer p,bool provisional=false){ throw new NotSupportedException(); }
#endif
    GoopDefinition ResolveGoopDefinition(string key,ulong hash) { throw new NotSupportedException(); }
    GoopDefinitionKey VerifyGoopDefinitionForFrame(GoopDefinition d) { return new GoopDefinitionKey(d.name,GoopDefinitionFingerprint(d)); }
    // Keep the production restore batch, owner readback and per-cell receipts.
    // Only the engine's cell values and transform coroutines are out of scope.
    void GoopNativeWrite(DeadlyDeadlyGoopManager.GoopPositionData data,GoopNativeCell value,
        DeadlyDeadlyGoopManager m,IntVector2 pos,bool authoritative,float elapsed=-1f) {
        if(!applyingNetworkGoop || !goopNativeInstalling || !authoritative) throw new InvalidOperationException();
        data.remainingLifespan=value.remainingLifespan;
    }
    struct GoopTransformTiming {
        public DeadlyDeadlyGoopManager manager;
        public ulong opId;
        public bool counted;
        public struct Burn { public ulong burnOpId; }
        public static bool HasBurnAtOrAfter(EtgMultiplayerPlugin p,IntVector2 cell,ulong id) { return false; }
        public static void RetireBurn(EtgMultiplayerPlugin p,DeadlyDeadlyGoopManager m,IntVector2 c) { throw new NotSupportedException(); }
        public void FinishBurnRefresh(EtgMultiplayerPlugin p,DeadlyDeadlyGoopManager m,IntVector2 c,GoopAddObservation o) { throw new NotSupportedException(); }
    }
    struct GoopTransformWrite { public struct Owners {} }
#if !GOOP_WORKSPACES
    class GoopTransformFlood { public class Pool { public int active; } }
    void ResetGoopFloods() {}
#endif
    static int checks, failures;
    static void Check(bool ok,string message) { checks++; if(!ok){failures++; Console.WriteLine("FAIL "+message);} }
    static readonly IntVector2 cell=new IntVector2(0,0), extra=new IntVector2(1,0);
    static EtgMultiplayerPlugin New(bool host) {
        var p=new EtgMultiplayerPlugin { hosting=host, goopCustomRegistry=new CompatCustomGoopRegistry() };
        Instance=p; goopNativeAdapterReady=true; GoopAddObservationHook.installed=true;
        return p;
    }

    void Begin(uint id,int count) {
        HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(id,3u,count,GoopDefinitionTableFingerprint(),count,ProtocolRevision,9UL));
    }
    static void Sweeps() {
        for(int mode=0; mode<=2; mode++) {
            DeadlyDeadlyGoopManager.allGoopPositionMap.Clear();
            var p=New(false); var m=new DeadlyDeadlyGoopManager {removeMode=mode};
            var other=new DeadlyDeadlyGoopManager(); other.goopDefinition.name="other";
            p.GoopDefinitionIndexFor(m.goopDefinition); p.GoopDefinitionIndexFor(other.goopDefinition);
            m.m_goopedCells[extra]=new DeadlyDeadlyGoopManager.GoopPositionData();
            p.SetFriendlyGoopCell(m,extra,true);
            other.m_goopedCells[extra]=new DeadlyDeadlyGoopManager.GoopPositionData();
            Check(!GoopClientRemoveCellWritePrefix(),"unsolicited remove denied");
            p.Begin(1,1);
            var part=new GoopBaselineChunk { partCount=1, partCells=new[] {new List<GoopCellRecord> {
                new GoopCellRecord { remainingLife=500, strength=255 } }} };
            p.GoopBaselineBeginCommit(123u,new List<GoopBaselineChunk> {part},1);
#if !BEFORE_R8A
            if(mode==0) {
                p.reportOutcome=SendResult.WouldBlock;
                p.TickGoopBaselineInstall();
                Check(p.goopBaselineInstallStage==GoopBaselineStageReport && p.sent.Count==0 && p.installation.Written==1
                    && !p.baselineReceipts.LastApplied.HasValue && p.clientGoopBaselineVerifiedIds.Count==0
                    && p.appliedGoopOpPrefix==0 && p.goopBaselineAppliedReports==0,"blocked report holds install without publishing");
                p.RequestGoopBaseline("gap"); Time.unscaledTime+=4; p.TickGoopRepair();
                Check(p.sent.Count==0 && p.goopBaselineRequested && p.appliedGoopOpPrefix==0
                    && !p.baselineReceipts.LastApplied.HasValue,"blocked report suppresses pending baseline requests and publication");
                p.TickGoopBaselineInstall();
                Check(p.installation.Written==1 && p.goopBaselineReplyBuffers.Count==BaselineTransferTracker.MaxEndProbes+1,
                    "retry neither rewrites cells nor spends buffers");
                p.reportOutcome=SendResult.BufferConsumed;
            }
#endif
            p.TickGoopBaselineInstall();
            Check(m.authorized && other.authorized && other.removes==1,"both sweeps authorized");
            Check(!p.applyingNetworkGoop && !p.goopNativeInstalling && p.goopCellReplayGuard==0 && !GoopClientRemoveCellWritePrefix(),
                "restore scopes even on throw");
            Check(m.m_goopedCells.ContainsKey(cell) && m.m_goopedCells.ContainsKey(extra)==(mode!=0),"native readback");
            Check(p.friendlyGoopCells[m].Contains(extra)==(mode!=0),"metadata follows verified removal");
            Check(p.goopBaselineSweepRemoves==(mode==0?1:0) && p.goopNativeSweepRemoves==(mode==0?2:1),"count actual removals only");
            uint id,hash; ushort floor; int cells; GoopWireError error;
            Check(p.sent.Count==1 && GoopWire.ValidateBaselineApplied(p.sent[0],ProtocolRevision,out id,out floor,out cells,out hash,out error)
                && id==1 && floor==1 && hash==123 && cells==(mode==0?1:GoopWire.BaselineRefusedCells),"receipt matches native outcome");
            Check(p.clientGoopBaselineVerifiedIds.Contains(1)==(mode==0) && p.goopBaselineAppliedReports==(mode==0?1:0)
                && p.appliedGoopOpPrefix==(mode==0?9UL:0UL),"only confirmed absence publishes cut");
            Check(p.goopBaselineClaim==null && !IsClientGoopBaselineInstalling(p) && p.goopBaselineClaimRefused==(mode!=0),"no orphaned install");
#if !BEFORE_R8A
            if(mode==0) {
                Time.unscaledTime+=GoopReplayRequestSeconds;
                p.HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(1,123u,ProtocolRevision));
                Check(p.sent.Count==2 && GoopWire.ValidateBaselineApplied(p.sent[1],ProtocolRevision,out id,out floor,out cells,out hash,out error)
                    && id==1 && floor==1 && cells==1 && hash==123 && p.goopBaselineAppliedReports==2
                    && p.goopBaselineApplied==1 && p.appliedGoopOpPrefix==9 && other.removes==1,
                    "consumed first offer retains replayable receipt without reinstalling or advancing the cut");
            }
#endif
            if(mode!=0) {
                Check(p.goopBaselineRequested && p.goopRepairPending,"repair after blocked extra");
                p.Begin(2,0);
                Check(!p.goopBaselineClaimRefused,"new Begin clears refusal");
            }
        }
        var q=New(false); var a=new DeadlyDeadlyGoopManager();
        q.goopCellReplayGuard=4; q.applyingNetworkGoop=true;
        a.m_goopedCells[cell]=new DeadlyDeadlyGoopManager.GoopPositionData();
        Check(q.GoopNativeRemoveCell(a,cell) && q.applyingNetworkGoop && !q.goopNativeInstalling && q.goopCellReplayGuard==4,"nested scopes");
        q=New(false);
        a.m_goopedCells[cell]=new DeadlyDeadlyGoopManager.GoopPositionData();
        for(int i=1;i<=GoopBaselineSweepRemovesPerStep+3;i++)
            a.m_goopedCells[new IntVector2(i,0)]=new DeadlyDeadlyGoopManager.GoopPositionData();
        q.GoopBaselineBeginCommit(123u,new List<GoopBaselineChunk>(),0);
        q.goopBaselineClaim[a]=new Dictionary<IntVector2,float> {{cell,float.MaxValue}};
        q.goopBaselineInstallStage=GoopBaselineStageSweep;
        q.GoopBaselineSweepStep();
        Check(q.goopBaselineSweepRemoves==GoopBaselineSweepRemovesPerStep && a.m_goopedCells.Count==4,"bounded mixed sweep");
        foreach(var key in new List<IntVector2>(a.m_goopedCells.Keys)) {
            if(!key.Equals(cell)) { a.m_goopedCells.Remove(key); break; }
        }
        q.GoopBaselineSweepStep();
        Check(a.m_goopedCells.Count==1 && a.m_goopedCells.ContainsKey(cell) && q.installation.Dropped==0
            && q.goopBaselineSweepRemoves==GoopBaselineSweepRemovesPerStep+2,"inter-slice absence not double counted");
    }
    static void LostEnd() {
        Time.unscaledTime=0;
        var host=New(true); var peer=new Peer();
        var c=New(false);
        c.Begin(1,0);
        Check(c.clientGoopBaselinePhase==GoopBaselinePhaseAwaitingEnd && c.goopUnresolvedOpIds.Count==0,"proactive no gap");
        var tracker=host.BaselineTransfers();
        var bytes=new List<byte[]> {new byte[36],new byte[14]};
        Check(tracker.TryOpen(peer.handle,1,1,1,bytes,0,36),"open transfer");
        tracker.NoteAccepted(1,0); tracker.NoteAccepted(1,0);
        Check(tracker.IsUnconfirmed(1) && !host.CanOpenBaselineTransfers(peer),"unconfirmed blocks fresh cut");
        float previous=-100f, first=-1f;
        for(int tick=0;tick<=136 && !host.goopHostRequests[1].hasBaseline;tick++) {
            Time.unscaledTime=tick*0.25f;
            tracker.Expire(Time.unscaledTime);
            int old=c.sent.Count;
            c.TickGoopRepair();
            if(c.sent.Count==old) continue;
            var packet=c.sent[old]; byte want; ushort floor; uint cut; GoopWireError error;
            Check(c.sent.Count==old+1 && GoopWire.TryReadRequest(packet,ProtocolRevision,out floor,out cut,out want,out error)
                && want==GoopWire.RequestWantBaseline && floor==1,"real baseline-only request");
            Check(Time.unscaledTime-previous>=1.5f,"paced across wait cap and settle");
            previous=Time.unscaledTime;
            if(old==0) first=previous;
            host.HandleGoopRequest(packet,peer);
            if(old==1) c.GoopRepairSettled();
            Check(c.goopBaselineRequested && c.goopRepairPending,"ask remains armed");
            if(previous<=30) Check(!host.goopHostRequests[1].hasBaseline,"live slot coalesces");
        }
        Check(first==3f && c.goopBaselineAssemblyTimeouts==1,"single timeout episode");
        Check(host.goopFreshBaselineInFlight>7 && tracker.ExpiredRetires==1 && host.goopHostRequests[1].hasBaseline
            && previous>30 && previous<=32.5f,"post-expiry request reaches host");
        bool reopened=host.goopHostRequests[1].hasBaseline && tracker.TryOpen(peer.handle,1,2,1,bytes,previous,36);
        Check(reopened,"fresh transfer really opens");
        c.Begin(2,0);
        int asks=c.sent.Count;
        Time.unscaledTime+=1;
        c.TickGoopRepair();
        Check(c.clientGoopBaselineId==2 && !c.goopBaselineRequested && c.sent.Count==asks,"replacement Begin pauses asks");
        c.HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(2,GoopWire.AggregateChunkHash(new List<GoopChunkHash>()),ProtocolRevision));
        c.TickGoopBaselineInstall();
        Check(c.goopBaselineApplied==1 && c.clientGoopBaselineVerifiedIds.Contains(2) && !c.goopBaselineRequested,"replacement completes");
        Time.unscaledTime+=5;
        c.TickGoopRepair();
        Check(!c.goopRepairPending && !c.goopBaselineRequested && c.sent.Count==asks+2 &&
            c.sent[c.sent.Count-1][12]==GoopWire.RequestWantReplay,"only tail replay remains");
        Console.WriteLine("lostEnd first={0}s coalesced={1} reopened={2}",first,host.goopFreshBaselineInFlight,reopened?previous+"s":"none");
    }
    static void Floor() {
        foreach(byte stage in new byte[] {GoopBaselineStageCommit,GoopBaselineStageManifestSweep,GoopBaselineStageDrain,
            GoopBaselineStageSweep,GoopBaselineStageCover,GoopBaselineStageReport}) {
            for(int reset=0;reset<3;reset++) {
                var p=New(false); var m=new DeadlyDeadlyGoopManager();
                p.Begin(1,0);
                p.GoopBaselineBeginCommit(77,new List<GoopBaselineChunk>(),0);
                p.clientGoopBaselinePhase=stage==GoopBaselineStageCommit?GoopBaselinePhaseCommitting:GoopBaselinePhaseInstalling;
                p.goopBaselineInstallStage=stage;
                p.goopChunkInboundQueue.Enqueue(new PendingGoopChunkPacket());
                p.pendingGoopBaselineEndPacket=new byte[14];
                p.EnqueueGoopInstall(cell,new GoopNativeCell(),1);
                p.EnqueueGoopInstall(extra,new GoopNativeCell(),1);
                p.goopBaselineInstallHead=1;
#if BEFORE_R8A
                p.goopBaselineInstallManager.Add(1);
#else
                p.goopBaselineInstallManager.Add(m,new Dictionary<IntVector2,GoopNativeCell> {{cell,new GoopNativeCell()}});
                p.goopBaselineDrainManagers.Add(m);
#endif
                p.goopBaselineClaimDefinitionTables=9;
                p.goopBaselineSweepCurrent=m; p.goopBaselineManifestSweepManager=m;
                p.goopBaselineCommitCellIndex=p.goopBaselineSweepKeyIndex=p.goopBaselineManifestSweepKeyIndex=p.goopBaselineCoverCellIndex=3;
                p.goopBaselineCoverManagers=new List<DeadlyDeadlyGoopManager> {m};
                p.goopBaselineClaimManagers=new[] {m};
                p.goopRestoredBurnId=1; p.goopRestoredBurns[cell]=new GoopTransformTiming.Burn();
                bool state;
                Check(IsClientGoopBaselineInstalling(p) && !GoopClientRemoveListPrefix(m,m.m_removalPositions,out state),"decay blocked only during install");
                if(reset==0) p.ClearGoopBaselineFloorState();
                else if(reset==1) p.AbandonGoopBaselineAssembly();
                else { p.myFloor++; p.TickGoopBaselineInstall(); }
                Check(!IsClientGoopBaselineInstalling(p) && p.goopBaselineInstallStage==GoopBaselineStageIdle &&
                    p.clientGoopBaselinePhase==GoopBaselinePhaseIdle && p.goopBaselineClaim==null && p.goopBaselineClaimManagers==null
                    && p.goopBaselineKeep==null && p.goopBaselineInstallHead==0 && p.goopBaselineInstallBaseline.Count==0
                    && p.goopBaselineInstallManager.Count==0 && p.goopBaselineClaimDefinitionTables==0
#if !BEFORE_R8A
                    && p.goopBaselineDrainManagers.Count==0
#endif
                    && p.goopBaselineCommitChunks==null && p.goopBaselineCoverManagers==null && p.goopBaselineManifestSweepManager==null
                    && p.goopBaselineSweepCurrent==null && p.goopBaselineCommitCellIndex+p.goopBaselineCoverCellIndex+
                    p.goopBaselineManifestSweepKeyIndex+p.goopBaselineSweepKeyIndex==0 && p.goopRestoredBurns.Count==0,"release all stages");
                Check(GoopClientRemoveListPrefix(m,m.m_removalPositions,out state) && state && GoopClientRemoveCellWritePrefix(),"decay resumes");
                GoopClientRemoveListFinalizer(null,state);
                Check(!GoopClientRemoveCellWritePrefix() && p.sent.Count==0,"no stale receipt or authority leak");
            }
        }
    }
    void Add(DeadlyDeadlyGoopManager m,bool friendly,bool change,bool skip) {
        Instance=this; goopFriendlyAuthorDepth=friendly?1:0; m.change=change; m.skip=skip;
        GoopAddPointsPrefix(m);
        m.AddGoopedPosition(cell,.5f,false,-1,-1);
        GoopAddPointsPostfix();
    }
    static void Friendly() {
        Time.unscaledTime=2;
        var h=New(true); var m=new DeadlyDeadlyGoopManager(); var actor=new PlayerController();
        h.Add(m,false,false,false);
        h.Add(m,false,true,false);
        h.Add(m,false,true,false);
        Check(h.goopBatch.Count==2 && h.goopCellRefreshSentAt.Count==1,"same owner still throttled");
        Time.unscaledTime+=.01f;
        h.Add(m,true,false,false);
        Check(h.goopBatch.Count==3 && h.ShouldSuppressFriendlyGoopDamage(m,actor),"owner-only friendly refresh in cooldown");
        h.Add(m,false,true,true);
        Check(h.goopBatch.Count==3 && h.ShouldSuppressFriendlyGoopDamage(m,actor),"early return cannot steal existing cell");
        h.Add(m,false,true,false);
        Check(h.goopBatch.Count==4 && !h.ShouldSuppressFriendlyGoopDamage(m,actor),"hostile and timer change in cooldown");
        h.Add(m,true,false,false);
        Check(h.goopBatch.Count==5 && h.ShouldSuppressFriendlyGoopDamage(m,actor),"second owner-only transition");
        byte[] packet=h.BuildGoopOps(h.goopBatch,0,h.goopBatch.Count,1,false);
        uint seq; List<GoopOpWire> ops; GoopWireError err;
        Check(GoopWire.TryReadOps(packet,ProtocolRevision,1,out seq,out ops,out err) && ops.Count==5,"wire owner round-trip");
        var c=New(false); var remote=new DeadlyDeadlyGoopManager();
        c.goopApplyingCreation=c.applyingNetworkGoop=true;
        for(int i=0;i<ops.Count;i++) {
            c.goopApplyingFriendly=ops[i].friendlySource;
            c.GoopReplayCellAdd(remote,cell,ops[i].bx);
            Check(c.ShouldSuppressFriendlyGoopDamage(remote,actor)==(i==2 || i==4),"receiver matches each published owner");
        }
        remote.skip=true; c.goopApplyingFriendly=false;
        c.GoopReplayCellAdd(remote,cell,.5f);
        Check(c.ShouldSuppressFriendlyGoopDamage(remote,actor),"skipped ordinary client refresh preserves ownership");
        Instance=h; h.goopFriendlyAuthorDepth=0;
        for(int k=0;k<2;k++) {
            GoopPrimitivePrefix();
            m.AddGoopedPosition(cell,.5f,false,-1,-1);
            GoopCirclePostfix(m,new Vector2(),1,-1,false);
            Check(h.goopBatch.Count==6 && !h.ShouldSuppressFriendlyGoopDamage(m,actor),"area owner change once");
        }
        var missing=new DeadlyDeadlyGoopManager(); h.Add(missing,true,false,true);
        Check(!h.ShouldSuppressFriendlyGoopDamage(missing,actor) && h.goopBatch.Count==6,"no ghost ownership on failed creation");
    }

    static ulong Legacy(string key) {
        ulong value=14695981039346656037UL;
        foreach(char x in "compat-goop-v1\0"+key) value=(value^(byte)x)*1099511628211UL;
        return value==0?1UL:value;
    }
    static void Custom() {
        const string key="test:acid";
        var h=New(true); var c=New(false);
        var d=new GoopDefinition {name="Host(Clone)"}; var e=new GoopDefinition {name="local asset"};
        var r=h.ActiveCustomGoops(); var s=c.ActiveCustomGoops();
        Check(r.Register(key,d) && r.Register("test:other",new GoopDefinition()) &&
            s.Register("test:other",new GoopDefinition()) && s.Register(key,e),"independent custom registration order");
        Check(h.GoopDefinitionIndexFor(d)==0,"custom table index");
        byte[] table=h.BuildGoopDefinitionTable();
        c.HandleGoopDefinitions(table);
        Check(c.GoopDefinitionByIndex(0)==e && c.goopDefinitionTablesReceived==1 &&
            h.GoopDefinitionTableFingerprint()==c.GoopDefinitionTableFingerprint(),"same gameplay, different asset names");
        string name; ulong hash; GoopDefinition resolved;
        Check(r.TryGetWireIdentity(d,out name,out hash) && name=="compat:test:acid" && hash!=Legacy(key),"v2 identity");
        Check(s.TryResolveWireEntry(name,Legacy(key),out resolved)==CompatCustomGoopResolveResult.HashMismatch &&
            resolved==null,"old sender rejected; v1 receiver also expects only Legacy(key)");
        for(int i=0;i<3;i++) {
            var mismatch=New(false); var md=new GoopDefinition();
            if(i==0) md.lifespan+=.25f;
            if(i==1) md.damageToPlayers+=.5f;
            if(i==2) md.HealthModifierEffect=new GameActorHealthEffect {DamagePerSecondToEnemies=10};
            Check(mismatch.ActiveCustomGoops().Register(key,md),"different local definition registers");
            mismatch.HandleGoopDefinitions(table);
            Check(mismatch.goopDefinitionMismatches==1 && mismatch.goopDefinitionTablesReceived==0 &&
                mismatch.GoopDefinitionByIndex(0)==null && mismatch.goopDefinitionTableNeed,"no mismatched table published");
        }
        var absent=New(false);
        Check(absent.ActiveCustomGoops().TryResolveWireEntry(name,hash,out resolved)==CompatCustomGoopResolveResult.Unregistered &&
            resolved==null,"unregistered never guesses");
        e.damageToPlayers+=1; d.lifespan+=1;
        Check(c.GoopDefinitionByIndex(0)==null && !s.MatchesWireIdentity(e,name,hash) &&
            s.TryResolveWireEntry(name,hash,out resolved)==CompatCustomGoopResolveResult.HashMismatch,"post-registration mutation rejected");
        Check(h.GoopDefinitionIndexFor(d)==ushort.MaxValue && h.goopDefinitions.Count==1 && !r.Register(key,d),
            "changed custom sender never falls back to vanilla");
        Check(GoopDefinitionFingerprint(new GoopDefinition { name="foo" })!=GoopDefinitionFingerprint(new GoopDefinition { name="bar" }),
            "vanilla remains name sensitive");
        Check(!s.Register("test:unknown",new GoopDefinition {fireEffect=new GameActorEffect()}),"unprojectable gameplay not registered");
        s.Clear();
        Check(s.TryResolveWireEntry(name,hash,out resolved)==CompatCustomGoopResolveResult.Unregistered,"clear all registry indexes");
    }
    // Per-cell operations and polling only: setup, new journal entries, packets,
    // whole-snapshot lists and diagnostic strings are outside the measured loop.
    static long Warm() {
        const int N=8192;
        var h=New(true); var c=New(false);
        var m=new DeadlyDeadlyGoopManager(); var target=new DeadlyDeadlyGoopManager();
        var resident=new DeadlyDeadlyGoopManager.GoopPositionData(); m.m_goopedCells[cell]=resident;
        var d=m.goopDefinition; var registry=h.ActiveCustomGoops();
        d.HealthModifierEffect=new GameActorHealthEffect {effectIdentifier="poison", DamagePerSecondToEnemies=2};
        registry.Register("test:warm",d);
        var index=h.GoopDefinitionIndexFor(d);
        c.Begin(1,0);
        Time.unscaledTime+=4;
        c.TickGoopRepair();
        int sentBefore=c.sent.Count;
        h.ShouldThrottleGoopCellRefresh(m,cell);
        bool ok=true; string name; ulong hash; GoopDefinition resolved;
        long start=0;
        for(int i=-1024;i<N;i++) {
            if(i==0) start=GC.GetAllocatedBytesForCurrentThread();
            Instance=h;
            GoopPrimitivePrefix();
            h.goopFriendlyAuthorDepth=i&1;
            m.change=false;
            m.AddGoopedPosition(cell,.5f,false,-1,-1);
            ok &= h.goopPrimitiveChanged || i==-1024;
            GoopPrimitiveExit();
            h.Add(m,(i&1)!=0,true,false); // same-owner timer change hits the cooldown
            ok &= registry.TryGetWireIdentity(d,out name,out hash) && registry.MatchesWireIdentity(d,name,hash)
                && registry.TryResolveWireEntry(name,hash,out resolved)==CompatCustomGoopResolveResult.Resolved
                && resolved==d && h.GoopDefinitionByIndex(index)==d && h.GoopDefinitionIndexFor(d)==index;
            Instance=c;
            target.m_goopedCells[extra]=resident;
            ok &= c.GoopNativeRemoveCell(target,extra);
            c.goopRepairNextAt=0; // exercise the throttle and episode cap, not a packet allocation
            c.TickGoopRepair();
            ok &= c.goopRepairPending && c.goopBaselineRequested;
            c.GoopBaselineReleaseClaim();
            bool state;
            ok &= GoopClientRemoveListPrefix(target,target.m_removalPositions,out state) && state;
            GoopClientRemoveListFinalizer(null,state);
        }
        long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(ok && c.sent.Count==sentBefore && c.goopBaselineRequestsSuppressed>=5000 && target.removes>=N
            && h.goopNativeCellAdds>=N && h.goopBatch.Count==0,"warm exercised");
        Check(allocated==0,"warm-path allocation");
        return allocated;
    }
#if GOOP_WORKSPACES
    void FlushGoopPendingLogLines() {}
    void CheckGoopRepairResidual() {}
    void MaybeRunGoopCellCaptureSelfTest() {}
    void TickGoopDefinitions() {}
    void TickGoopPostBurstConvergence() {}
    void TickGoopWatermark() {}
    void DrainReceivedGoopOps() { throw new NotSupportedException(); }
    void QueueGoopProactiveCutOffer() { throw new NotSupportedException(); }
    readonly List<GoopOpWire> liveRead = new List<GoopOpWire>();
    ulong liveCount;
    uint liveSequence;
    bool BroadcastWorldPacket(byte[] bytes) {
        uint sequence;
        GoopWireError error;
        if(!GoopWire.TryReadOpsInto(bytes,ProtocolRevision,goopDefinitions.Count,liveRead,out sequence,out error)
            || sequence!=++liveSequence) throw new Exception("invalid live sequence or packet");
        foreach(var entry in liveRead) {
            if(entry.opId!=++liveCount) throw new Exception("lost or duplicate live op");
            if(entry.opId>1 && (entry.kind!=GoopWire.OpLine || entry.ax!=1 || entry.ay!=2 || entry.bx!=3 || entry.by!=4
                || entry.cx!=0.5f || entry.friendlySource || entry.suppressSplashes || entry.remainingTicks!=251
                || entry.sourceCauseId!=GoopWire.EncodeSourceCause(-17))) throw new Exception("line retained old values");
        }
        return reportOutcome==SendResult.Sent;
    }
    void Lines(DeadlyDeadlyGoopManager manager,int batches) {
        for(int batch=0;batch<batches;batch++) {
            for(int index=0;index<GoopWire.MaxOpsPerMessage;index++)
                GoopRecord(this,manager,GoopWire.OpLine,1,2,3,4,0.5f,-17,false);
            TickGoop();
        }
    }
    static void DelayedFlood() {
        var host=New(true);
        var peer=new Peer {incarnationId=Guid.NewGuid()};
        host.peers.Add(peer.handle,peer);
        var manager=new DeadlyDeadlyGoopManager();
        manager.goopDefinition.CanBeElectrified=true;
        manager.goopDefinition.electrifiedTime=2;
        Time.unscaledTime=10;
        host.Capture.EnterTransform();
        var lease=host.Capture.ObserveHostFlood(host,manager,new int[]{1}.GetEnumerator());
        host.Capture.ExitTransform();
        GoopRecord(host,manager,GoopWire.OpElectrifyCircle,2,3,1,0,0,-1,false);
        host.TickGoop();
        host.Lines(manager,80);
        Time.unscaledTime=11;
        Check(lease.MoveNext() && host.GoopChargeRepairFor(1)==null,"flood did not pause until native completion");
        host.Lines(manager,80);
        Check(!lease.MoveNext(),"flood did not finish");
        var repair=host.GoopChargeRepairFor(1);
        Check(repair!=null && repair.through==1,"late flood lost its pruned seed");
        host.NoteGoopHostRequest(peer,1,0,GoopWire.RequestWantReplay,false,false,false,true);
        Check(!host.StartGoopReplayJob() && host.goopLiveCoverage[1].debtThrough==host.goopJournal[0].opId-1,
            "pruned gap not retained for lagging peer");
        host.Capture.EnterTransform();
        var stale=host.Capture.ObserveHostFlood(host,manager,new int[]{1,2}.GetEnumerator());
        host.Capture.ExitTransform();
        Check(stale.MoveNext(),"flood never started");
        host.ResetGoopFloods();
        Check(!stale.MoveNext() && host.goopFloodPool.active==0,"cancelled generation resumed");
    }
    static void JournalWorkspace() {
        var host=New(true);
        var peer=new Peer();
        host.peers.Add(peer.handle,peer);
        var oil=new DeadlyDeadlyGoopManager();
        oil.goopDefinition.CanBeIgnited=oil.goopDefinition.ignitionChangesLifetime=true;
        oil.goopDefinition.ignitedLifetime=2;
        Time.unscaledTime=10;
        GoopRecord(host,oil,GoopWire.OpCircle,2,3,65,0,0,7,true);
        Check(host.goopJournal.Count==0 && host.nextGoopOpId==1,"invalid radius consumed id");
        host.goopFriendlyAuthorDepth=1;
        host.Capture.EnterPrimitive(host);
        host.Capture.NoteBurnRefresh();
        GoopRecord(host,oil,GoopWire.OpCircle,2,3,1,0,0,7,true);
        host.Capture.ExitPrimitive();
        host.goopFriendlyAuthorDepth=0;
        host.reportOutcome=SendResult.WouldBlock;
        host.TickGoop();
        host.NoteGoopHostRequest(peer,1,0,GoopWire.RequestWantReplay,false,false,false,true);
        Check(host.StartGoopReplayJob(),"pin failed live send for replay");
        host.reportOutcome=SendResult.Sent;
        host.Capture.EnterPrimitive(host);
        host.Capture.ExitPrimitive();
        Time.unscaledTime=11;
        var manager=new DeadlyDeadlyGoopManager();
        manager.goopDefinition.name="new";
        host.Lines(manager,80);
        var pinned=host.goopReplayJobValid[0];
        Check(host.goopJournal[0].opId>1 && pinned.opId==1 && pinned.definitionIndex==0 && pinned.friendlySource
            && pinned.suppressSplashes && pinned.burnRefreshSeconds==2 && pinned.recordedAt==10
            && pinned.sourceCauseId==GoopWire.EncodeSourceCause(7),"prune reused delayed replay");
        peer.incarnationId=Guid.NewGuid();
        Check(host.BuildGoopReplayDatagrams(1)==1 && host.goopReplayJobValid.Count==0 && host.goopResendQueue.Count==0,
            "replacement peer inherited replay");
        host.Lines(manager,1);
        var fresh=host.liveRead[0];
        Check(fresh.definitionIndex==1 && fresh.tick==host.goopHostTick && fresh.remainingTicks==251,
            "stale burn, definition or tick after pin release");
        const int batches=512;
        for(int round=1;round<=5;round++) {
            ulong before=host.liveCount;
            uint packets=host.liveSequence;
            long start=GC.GetAllocatedBytesForCurrentThread();
            host.Lines(manager,batches);
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(host.liveCount-before==batches*GoopWire.MaxOpsPerMessage && host.liveSequence-packets==batches
                && host.goopBatch.Count==0,"journal work or live hits changed");
            Console.WriteLine("journal round={0} steps={1} ops={2} bytes={3}",round,host.liveSequence-packets,host.liveCount-before,bytes);
#if WORKSPACE_BASELINE
            Check(bytes>0,"negative control: missing journal allocation");
#else
            Check(bytes==0,"warm non-cell journal allocation");
#endif
        }
    }
    static void SweepWorkspaces() {
        var client=New(false);
        var manifest=new DeadlyDeadlyGoopManager();
        var claimed=new DeadlyDeadlyGoopManager();
        claimed.goopDefinition.name="claimed";
        client.GoopDefinitionIndexFor(manifest.goopDefinition);
        client.GoopDefinitionIndexFor(claimed.goopDefinition);
        var resident=new DeadlyDeadlyGoopManager.GoopPositionData();
        var chunks=new List<GoopBaselineChunk>();
        client.GoopBaselineBeginCommit(17,chunks,0);
        client.goopBaselineClaim.Add(claimed,new Dictionary<IntVector2,float>());
        for(int index=1;index<=130;index++) {
            manifest.m_goopedCells[new IntVector2(index,1)]=resident;
            claimed.m_goopedCells[new IntVector2(index,2)]=resident;
        }
        client.GoopBaselineManifestSweepStep();
        client.GoopBaselineSweepStep();
        Check(manifest.removes==128 && claimed.removes==128,"slices ignored native budget");
        manifest.m_goopedCells[cell]=resident;
        claimed.m_goopedCells[extra]=resident;
        client.GoopBaselineManifestSweepStep();
        client.GoopBaselineSweepStep();
        Check(manifest.removes==130 && claimed.removes==130 && manifest.m_goopedCells.ContainsKey(cell)
            && claimed.m_goopedCells.ContainsKey(extra) && client.installation.Dropped==1,
            "manager snapshots crossed or recaptured late additions");
        client.GoopBaselineBeginCommit(18,chunks,0);
        client.goopBaselineClaim.Add(claimed,new Dictionary<IntVector2,float>());
        client.GoopBaselineManifestSweepStep();
        client.GoopBaselineSweepStep();
        Check(manifest.removes==131 && claimed.removes==131 && client.goopBaselineManifestSweepKeysScanned==1
            && client.goopBaselineSweepKeys==1,"shorter snapshot replayed previous keys");
        client.ClearGoopBaselineFloorState();
        client.GoopBaselineBeginCommit(19,chunks,0);
        client.GoopBaselineManifestSweepStep();
        client.GoopBaselineSweepStep();
        Check(client.goopBaselineManifestSweepKeysScanned==0 && client.goopBaselineSweepKeys==0,
            "empty floor retained keys");

        var wanted=new Dictionary<IntVector2,float> { {cell,5} };
        const int size=640;
        for(int round=-1;round<=5;round++) {
            long manifestBytes=0,claimBytes=0;
            int manifestSteps=0,claimSteps=0;
            int manifestBefore=manifest.removes,claimBefore=claimed.removes;
            const int passes=32;
            for(int pass=0;pass<passes;pass++) {
                client.GoopBaselineBeginCommit(17,chunks,1);
                client.goopBaselineClaim.Add(claimed,wanted);
                claimed.m_goopedCells[cell]=resident;
                for(int index=1;index<=size;index++) {
                    manifest.m_goopedCells[new IntVector2(index,1)]=resident;
                    claimed.m_goopedCells[new IntVector2(index,2)]=resident;
                }
                client.GoopBaselineCompleteCommit();
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int step=0;step<8 && client.goopBaselineInstallStage==GoopBaselineStageManifestSweep;step++) {
                    client.goopBaselineInstallYield=false;
                    client.GoopBaselineManifestSweepStep();
                    manifestSteps++;
                }
                manifestBytes+=GC.GetAllocatedBytesForCurrentThread()-start;
                Check(client.goopBaselineInstallStage==GoopBaselineStageDrain && manifest.m_goopedCells.Count==0
                    && client.goopBaselineManifestSweepKeysScanned==size && client.goopBaselineManifestSweepRemoved==size,
                    "manifest work changed");
                client.GoopBaselineDrainStep();
                start=GC.GetAllocatedBytesForCurrentThread();
                for(int step=0;step<8 && client.goopBaselineInstallStage==GoopBaselineStageSweep;step++) {
                    client.GoopBaselineSweepStep();
                    claimSteps++;
                }
                claimBytes+=GC.GetAllocatedBytesForCurrentThread()-start;
                Check(client.goopBaselineInstallStage==GoopBaselineStageCover && client.goopBaselineSweepKeys==size+1
                    && client.goopBaselineSweepRemoves==size && claimed.m_goopedCells.Count==1 && claimed.m_goopedCells.ContainsKey(cell)
                    && manifest.authorized && claimed.authorized && client.installation.Dropped==0,"claim work or authority changed");
            }
            if(round<=0) continue;
            int removedManifest=manifest.removes-manifestBefore,removedClaim=claimed.removes-claimBefore;
            Console.WriteLine("sweeps round={0} passes={1} manifestSteps={2} claimSteps={3} removes={4}/{5} manifestBytes={6} claimBytes={7}",
                round,passes,manifestSteps,claimSteps,removedManifest,removedClaim,manifestBytes,claimBytes);
            Check(removedManifest==size*passes && removedClaim==size*passes,"lost native removals");
            Check(manifestSteps==passes*5 && claimSteps==passes*6,"sweep pacing changed");
#if WORKSPACE_BASELINE
            Check(manifestBytes>0 && claimBytes>0,"negative control: missing snapshot allocation");
#else
            Check(manifestBytes==0 && claimBytes==0,"warm key snapshot allocation");
#endif
        }
    }
#endif
    public static int Main() {
        Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==415,"protocol contract");
        Sweeps(); LostEnd(); Floor(); Friendly(); Custom();
        long bytes=Warm();
#if GOOP_WORKSPACES
        DelayedFlood(); JournalWorkspace(); SweepWorkspaces();
#endif
        Console.WriteLine("R8A checks={0} failures={1} warm=8192 allocatedBytes={2} wire={3} compat={4} nativeUnityExecution=false",
            checks,failures,bytes,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
'@

if (!$BeforeR8A) {
    $fixture = "#define GOOP_WORKSPACES`nusing System.Collections;`n" + $fixture
    if ($WorkspaceBaseline) { $fixture = "#define WORKSPACE_BASELINE`n" + $fixture }
    $members += 'TickGoop','StartGoopReplayJob','BuildGoopReplayDatagrams','FinishGoopReplayJob','GoopResendJobSlotOwned','ConsumeGoopHostRequest',
        'GoopTransformFlood','ResetGoopFloods','GoopObserveHostFlood','ObserveGoopCaptureFlood','QueueGoopChargeRepair','GoopChargeRepairFor','GoopChargeRepair'
    # Update only fixture setup and observations; the historical negative still gets its original fields.
    $fixture = $fixture.Replace('using System;', 'using System; using EtgMultiplayerGoopState = EtgMultiplayer.EtgMultiplayerPlugin; using GoopDefinitionCatalog = EtgMultiplayer.EtgMultiplayerPlugin.GoopDefinitionCatalog;').
        Replace('struct GoopTransformTiming {','internal struct GoopTransformTiming {').
        Replace('struct GoopTransformWrite {','internal struct GoopTransformWrite {').
        Replace('hostFloorCounter=1,sessionEpoch=1;', 'hostFloorCounter=1; uint sessionEpoch=1;').
        Replace('q.applyingNetworkGoop=true;', 'q.Capture.EnterReplay();').
        Replace('c.goopApplyingCreation=c.applyingNetworkGoop=true;', 'c.Causality.Creating=true; c.Capture.EnterReplay();').
        Replace('p.goopRestoredBurnId=1;', 'p.Capture.RestoreBurns(1);').
        Replace('c.goopApplyingFriendly=ops[i].friendlySource;', 'c.friendlyGoopReplayGuard.EnterOp(ops[i].friendlySource);').
        Replace('c.goopApplyingFriendly=false;', 'c.friendlyGoopReplayGuard.EnterOp(false);').
        Replace('c.goopRepairNextAt=0;', 'c.Repair.ScheduleReplay(-GoopReplayRequestSeconds);').
        Replace('.appliedGoopOpPrefix', '.Capture.AppliedGoopOpPrefix').
        Replace('.goopDefinitionTableNeed', '.Capture.DefinitionTableNeed').
        Replace('.goopPrimitiveChanged', '.Capture.PrimitiveChanged').
        Replace('.goopRepairPending', '.Repair.Pending')
}
# Compile only the real members reached by this replay fixture. The state projection
# aliases goopState to this instance, so commands and observed properties share storage.
function Add-R8Owner($part,$owner,$field,[string]$uses = '',[switch]$Nested,$HostPart) {
    $candidates = if ($PSBoundParameters.ContainsKey('HostPart')) {
        # This file holds multiple namespace types. Use the same plugin partial as the forwarders.
        if (!$Nested -or @($HostPart).Count -ne 1 -or $HostPart.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
            $HostPart.Parent.Name.ToString() -cne 'EtgMultiplayer') { throw "Missing or ambiguous plugin partial: $part" }
        $HostPart.Members
    } elseif ($WorkspaceBaseline -and $part -ceq 'LiveJournal') {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($oldSources.GoopLiveJournal,$cs5).GetRoot().Members[0].Members
    } else { Get-H2GoopUnitMembers $byLeaf "Goop$part" -NamespaceTypes:(!$Nested) }
    $nodes = @($candidates | Where-Object { $_.Identifier.ValueText -ceq $owner })
    if ($nodes.Count -ne 1) { throw "Missing or ambiguous owner $owner" }
    $seed = $fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + [Environment]::NewLine + $uses
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    if ($Nested) { [void]$names.Add($owner) } # Keep the port constructor and its owner field.
    foreach ($m in [regex]::Matches($seed,('(?i:\b'+$field+')\.(\w+)'))) { [void]$names.Add($m.Groups[1].Value) }
    $kept = [Collections.Generic.HashSet[int]]::new()
    do {
        $changed = $false
        foreach ($node in $nodes[0].Members) {
            $ids = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $node.Declaration.Variables.Identifier.ValueText
            } else { $node.Identifier.ValueText }
            if (@($ids | Where-Object { $names.Contains($_) }).Count -and $kept.Add($node.SpanStart)) {
                foreach ($token in $node.DescendantTokens()) { [void]$names.Add($token.ValueText) }
                $changed = $true
            }
        }
    } while ($changed)
    if (!$kept.Count) { throw "Empty $owner projection" }
    $projection = $nodes[0].WithMembers([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::List[Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax](
        [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax[]]@($nodes[0].Members | Where-Object { $kept.Contains($_.SpanStart) })))
    if ($Nested) { return $projection.ToString() }
    $imports = ($nodes[0].Parent.Parent.Usings | ForEach-Object ToString) -join [Environment]::NewLine
    "namespace EtgMultiplayer {`n$imports`n$($projection.ToString())`n}"
}

# Select unmodified Roslyn nodes by name and include the fields they use.
foreach ($name in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$selected = [Collections.Generic.List[string]]::new()
$fields = [Collections.Generic.List[object]]::new()
$found = @{}
$parts = @('Goop','GoopBaseline','GoopFriendly','GoopNativeAdapter','GoopCausality')
if (!$BeforeR8A) {
    # Only plugin fragments here; the catalog and recovery flow have their own namespace types.
    $parts += 'GoopCaptureHooks','GoopReplayApply'
    $catalogNames = 'Fingerprint','IndexFor','ByIndex','BuildTable','AcceptTable','MixBits','ActiveCustomGoops','MixGoopString','MixGoopDefinition','MixGoopEffect','GoopFingerprintMixer','GoopFloatBits'
    $catalogType = @(Get-H2GoopUnitMembers $byLeaf GoopDefinitionsSync -NamespaceTypes | Where-Object { $_.Identifier.ValueText -ceq 'GoopDefinitionCatalog' })
    if ($catalogType.Count -ne 1) { throw 'Expected the current standalone GoopDefinitionCatalog' }
    $catalogBody = foreach ($name in $catalogNames) {
        $node = @($catalogType[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($node.Count -ne 1) { throw "Missing or ambiguous GoopDefinitionCatalog.$name" }
        $node[0].ToString() -creplace '^private static CompatCustomGoopRegistry ActiveCustomGoops','internal static CompatCustomGoopRegistry ActiveCustomGoops'
    }
    # Nest the unmodified algorithm in the flattened state fixture; only lift
    # the private registry selector so the existing test setup uses it too.
    $selected.Add('internal static class GoopDefinitionCatalog {' + ($catalogBody -join [char]10) + '}')
    $selected.Add('CompatCustomGoopRegistry ActiveCustomGoops() { return GoopDefinitionCatalog.ActiveCustomGoops(goopState); }')
    $fixture = $fixture.Replace('GoopDefinition ResolveGoopDefinition(', 'static GoopDefinition ResolveGoopDefinition(').Replace('GoopDefinitionKey VerifyGoopDefinitionForFrame(', 'static GoopDefinitionKey VerifyGoopDefinitionForFrame(')
    $members = @($members | Where-Object { $_ -cnotin 'ActiveCustomGoops','MixGoopString','MixGoopDefinition','MixGoopEffect','GoopFingerprintMixer','GoopFloatBits' }) +
        'NoteCatalogDefinitionNeed','LogGoopCatalog','CanCaptureGoopCell','ShouldObserveGoopPosition','TryReadGoopCaptureRefresh','SetGoopCaptureCellOwner'
}
foreach ($part in $parts) {
    $path = $byLeaf.get_Item("EtgMultiplayer$part.cs")
    CheckPath $path
    $text = if ($BeforeR8A) { Before $part }
        elseif ($WorkspaceBaseline -and $oldSources.ContainsKey($part)) { $oldSources[$part] }
        # Current Goop source segments are read independently.
        else { [IO.File]::ReadAllText($path) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$cs5)
    foreach ($err in $tree.GetDiagnostics()) { if ($err.Severity -eq 'Error') { throw "$part $err" } }
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    if (!$BeforeR8A -and $part -ceq 'GoopCausality') { $journalHost = @($plugin) }
    foreach ($node in $plugin.Members) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $fields.Add($node)
        } elseif ($node.Identifier.ValueText -cin $members) {
            $found[$node.Identifier.ValueText]=$true
            $selected.Add($node.ToString())
        }
    }
}
$recovery = ''
if (!$BeforeR8A) {
    $selected.Add((Get-GoopCausalityProjection $src))
    # W17: execute the journal methods reached by the real forwarders with their actual per-instance port.
    $journal = Add-R8Owner LiveJournal GoopLiveJournalPolicy GoopLiveJournalPolicy
    $selected.Add((Add-R8Owner Causality GoopLiveJournalPort Port $journal -Nested -HostPart $journalHost))
    # W16: real host forwarders call the namespace-level flow through the nested per-instance port.
    $recovery = Add-R8Owner Recovery GoopRecoveryFlow GoopRecoveryFlow
    $selected.Add((Add-R8Owner ReplayApply GoopRecoveryPort Port $recovery -Nested))
    $stateReads = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    [void]$stateReads.Add('goopPrimitiveBurnEvidence') # also accessed by the standalone capture core
    foreach ($m in [regex]::Matches($recovery,'\bport\.State\.(\w+)')) { [void]$stateReads.Add($m.Groups[1].Value) }
    foreach ($m in [regex]::Matches($journal,'\bgoopState\.(\w+)')) { [void]$stateReads.Add($m.Groups[1].Value) }
}
foreach ($name in $members) { if (!$found[$name]) { throw "Missing product member: $name" } }
$refs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($token in [regex]::Matches(($fixture + ($selected -join ' ')),'\b[A-Za-z_]\w*\b')) { [void]$refs.Add($token.Value) }
[void]$refs.Add('GoopHostRequestSlots')
if (!$BeforeR8A) {
    Add-V8GoopProjection $byLeaf $selected $fields $refs
    foreach ($node in Get-V8GoopMembers $byLeaf State) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) { $selected.Add($node.ToString()) }
    }
    $signature = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerRepairSignatureCore.cs')),$cs5)
    foreach ($node in $signature.GetRoot().Members[0].Members[0].Members) { $selected.Add($node.ToString()) }
    $capture = Add-R8Owner CaptureReplayCore GoopCaptureReplayCore Capture ($recovery + [Environment]::NewLine + $journal)
    foreach ($token in [regex]::Matches((($selected -join ' ') + ' ' + $capture + ' ' + $recovery + ' ' + $journal),'\b[A-Za-z_]\w*\b')) { [void]$refs.Add($token.Value) }
    [void]$refs.Remove('goopState')
}
foreach ($field in $fields) {
    foreach ($name in $field.Declaration.Variables.Identifier.ValueText) {
        if ($refs.Contains($name)) {
            # Keep production accessibility for state members consumed by a standalone owner.
            $decl = $field.ToString()
            if ($BeforeR8A -or !$stateReads.Overlaps([string[]]$field.Declaration.Variables.Identifier.ValueText)) { $decl = $decl -creplace '^internal ', 'private ' }
            $selected.Add($decl)
            break
        }
    }
}
if (!$BeforeR8A) {
    Invoke-H2Fixture R8A ($fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + " } }`n" + $capture + [Environment]::NewLine + $recovery + [Environment]::NewLine + $journal) $units
    return
}
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r8a-' + [guid]::NewGuid().ToString('N'))
$previousTemp,$previousTmp=$env:TEMP,$env:TMP
New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
$source = Join-Path $dir 'GoopR8A.cs'
$exe = Join-Path $dir 'GoopR8A.exe'
$beforeRegistry = Join-Path $dir 'BeforeRegistry.cs'
try {
    CheckPath $dir
    $env:TEMP=$env:TMP=$dir
    if ($BeforeR8A) {
        $fixture = $fixture.Replace('q.installation.Dropped','q.clientGoopBaselineInstallDropped')
        [IO.File]::WriteAllText($beforeRegistry,(Before 'CompatCustomGoop'))
        $units[-1]=$beforeRegistry
        $units += '/define:BEFORE_R8A'
    }
    [IO.File]::WriteAllText($source, ($fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + ' } }'))
    & $csc /nologo /noconfig /utf8output /optimize+ /langversion:5 /target:exe /nowarn:649,169,414 "/out:$exe" "/r:$framework\System.dll" "/r:$framework\System.Core.dll" $source @units
    if ($LASTEXITCODE) { throw "R8A csc exit $LASTEXITCODE" }
    CheckPath $exe
    & $exe
    if ($LASTEXITCODE) { throw "R8A test exit $LASTEXITCODE" }
} finally {
    $env:TEMP,$env:TMP=$previousTemp,$previousTmp
    CheckPath $dir
    foreach ($path in $source,$exe,$beforeRegistry) {
        if ([IO.File]::Exists($path)) { CheckPath $path; [IO.File]::Delete($path) }
    }
    [IO.Directory]::Delete($dir)
}
