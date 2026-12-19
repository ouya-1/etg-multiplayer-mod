#requires -Version 7.0
# W15-12. Compare the complete capture owner before and after the lift. Only
# native game objects, the flood-pool boundary and synchronous transport are stand-ins.
$ErrorActionPreference = 'Stop'
$h2Lab = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$h2Canonical = Join-Path $h2Lab 'offline/Networking/test_track_h2_session_audio_goop.ps1'
$h2Pending = Join-Path $h2Lab 'support/contracts-pending/test_track_h2_session_audio_goop.ps1'
$h2Path = if (Test-Path -LiteralPath $h2Canonical) { $h2Canonical }
    elseif (Test-Path -LiteralPath $h2Pending) { $h2Pending }
    else { throw "Missing Track H2 helper: $h2Canonical or $h2Pending" }
$h2Input = Get-Item -LiteralPath $h2Path -Force
if ($h2Input -isnot [IO.FileInfo]) { throw "Expected a Track H2 script: $h2Path" }
for ($h2Node = $h2Input; $h2Node; $h2Node = $(if ($h2Node -is [IO.FileInfo]) { $h2Node.Directory } else { $h2Node.Parent })) {
    if ($h2Node.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked Track H2 input: $h2Node" }
}
. $h2Input.FullName
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$rel = 'src/Gameplay/ItemsAndOther/Goop/'
$dir = Join-Path $repo $rel
$base = 'bab2465414daf27c99142ac1583d73d9fa8e1a92'
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')

function Parse1512($source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $cs5)
    if ($tree.GetRoot().ContainsDiagnostics) { throw ($tree.GetDiagnostics() -join [char]10) }
    $tree.GetRoot()
}
function Unit1512($leaf, $type='EtgMultiplayerPlugin') {
    $root = Parse1512 ([IO.File]::ReadAllText((Join-Path $dir "EtgMultiplayerGoop$leaf.cs")))
    $found = @($root.Members.Members | Where-Object { $_.Identifier.ValueText -ceq $type })
    if ($found.Count -ne 1) { throw "Expected one $type in Goop$leaf" }
    $found[0]
}
function Parts1512($type, [string]$names) {
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $names.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) {
        $found = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($found.Count -ne 1) { throw "Missing or ambiguous $($type.Identifier.ValueText).$name" }
        if ($seen.Add($found[0].SpanStart)) { $found[0].ToString() }
    }
}
function Old1512($leaf) {
    $lines = git --no-optional-locks --no-lazy-fetch -C $repo show ($base + ':' + $rel + "EtgMultiplayerGoop$leaf.cs")
    if ($LASTEXITCODE) { throw "Missing pre-lift Goop$leaf" }
    Parse1512 ($lines -join [char]10)
}
$core = Unit1512 CaptureReplayCore GoopCaptureReplayCore
if ($core.Modifiers.ToString() -cne 'internal sealed' -or $core.Parent.Members.Count -ne 1 -or $core.Parent.Name.ToString() -cne 'EtgMultiplayer') {
    throw 'Expected the standalone capture owner, not a plugin or nested proxy'
}
$fields = @($core.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
if (@($fields.Declaration.Variables).Count -ne 48 -or @($fields | Where-Object { $_.Modifiers.ToString() -cne 'private' }).Count) {
    throw 'Capture fields must remain private, per-owner state'
}

$state = Unit1512 State EtgMultiplayerGoopState
$owner = Unit1512 ''
$apply = Unit1512 ReplayApply
$hooks = Unit1512 CaptureHooks
$native = Unit1512 NativeAdapter
$definitionHost = Unit1512 Causality
$catalog = Unit1512 DefinitionsSync GoopDefinitionCatalog
$timing = $apply.Members | Where-Object { $_.Identifier.ValueText -ceq 'GoopTransformTiming' }
$bridge = Parts1512 $apply 'CanCaptureGoopCell ShouldObserveGoopPosition TryReadGoopCaptureRefresh SetGoopCaptureCellOwner ObserveGoopCaptureFlood BuildGoopCaptureDefinitions NoteGoopCaptureDefinitionsBuilt BroadcastGoopCaptureDefinitions SendGoopCaptureDefinitions'
$stateMembers = Parts1512 $state 'goopPrimitiveBurnEvidence goopFloodPool goopDefinitionTablesBuilt goopDefinitionTablesSent goopDefinitionResends goopRegisteredDefinitionKeys goopDefinitions goopLocalAuthorRejects goopCellReplayGuard goopCellApplySuppressed nextGoopOpId goopNextExpectedOpId applyingNetworkGoop'
$pluginMembers = @(
    Parts1512 $owner 'goopState GoopOp GoopLiveLimit GoopJournalCapacity'
    Parts1512 $hooks 'GoopAddObservation GoopPrimitiveBurnOutcome GoopObserveHostFlood GoopCellCaptureGate GoopCellAuthorityHost'
    Parts1512 $native 'GoopNativeAddRefresh GoopReadAddRefresh goopNativeAdapterReady goopNativeInstalling'
    Parts1512 (Unit1512 Friendly) 'friendlyGoopCells SetFriendlyGoopCell'
    Parts1512 $definitionHost 'GoopDefinitionKey BuildGoopDefinitionTable'
)
$catMembers = Parts1512 $catalog 'BuildTable SendPending'
$protocol = (Parse1512 ([IO.File]::ReadAllText((Join-Path $repo 'src/Networking/EtgMultiplayerProtocol.cs')))).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'WireProtocol' }
$revisions = Parts1512 $protocol 'Revision CompatibilityRevision'
$peer = (Parse1512 ([IO.File]::ReadAllText((Join-Path $repo 'src/Session/EtgMultiplayerModNetworkHeartbeat.cs')))).Members.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'Peer' }
$handle = (Parse1512 ([IO.File]::ReadAllText((Join-Path $repo 'src/Networking/EtgMultiplayerTransport.cs')))).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'PeerHandle' }
$peerField = Parts1512 $peer 'handle'
$causality = Parts1512 (Unit1512 Causality EtgMultiplayerGoopState) 'Causality'
$creating = Parts1512 (Unit1512 Causality GoopCellCausalityState) 'Creating'
$floodTiming = Parts1512 $timing 'opId counted'
$oldNamespace = (Old1512 CaptureReplayCore).Members[0].ToString()
$oldField = Parts1512 (Old1512 State).Members[0].Members[0] 'Capture'
$field = Parts1512 $state 'Capture'

$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Text;
using GoopDefinitionKey = EtgMultiplayer.EtgMultiplayerPlugin.GoopDefinitionKey;

public struct IntVector2 { public int x, y; }
public class GoopDefinition {}
public class DeadlyDeadlyGoopManager {
    public class GoopPositionData {
        public bool IsOnFire, lifespanOverridden, HasPlayedFireOutro;
        public float remainingLifespan; public int hasBeenFrozen, lastSourceID;
    }
}
static class BraveTime { public static float ScaledTimeSinceStartup; }
namespace EtgMultiplayer {
/*HANDLE*/
internal sealed class GoopCellCausalityState { /*CREATING*/ }
internal static class WireProtocol { /*REV*/ }
internal static class GoopDefinitionCatalog { /*CAT*/ }
internal sealed class EtgMultiplayerGoopState {
    /*FIELD*/
    /*STATE*/
    /*CAUSALITY*/
}
public partial class EtgMultiplayerPlugin {
    /*COMMON*/
    /*BRIDGE*/
    internal struct GoopTransformTiming { /*TIMING*/ }
    internal sealed class GoopTransformFlood {
        internal sealed class Pool {
            internal GoopOp last; internal DeadlyDeadlyGoopManager lastManager;
            internal IEnumerator Rent(EtgMultiplayerPlugin p, DeadlyDeadlyGoopManager m, IEnumerator run, GoopOp op, GoopTransformTiming timing) {
                last=op; lastManager=m; return run;
            }
        }
    }
    internal sealed class Peer { /*HANDLEFIELD*/ }
    static readonly IEqualityComparer<IntVector2> GoopCellComparer = EqualityComparer<IntVector2>.Default;
    const byte ProtocolRevision=WireProtocol.Revision;
    bool hosting=true, sessionStarted=true;
    int sends, broadcasts, lastHandle; byte[] sent;
    bool BroadcastWorldPacket(byte[] packet) { broadcasts++; sent=packet; return true; }
    void SendWorldPacket(byte[] packet, PeerHandle target) { sends++; lastHandle=target.id; sent=packet; }
    static int checks;
    static void Check(bool ok,string name) { if(!ok) throw new InvalidOperationException(name); checks++; }

    static void Sequences() {
        var one=new EtgMultiplayerPlugin().goopState;
        var other=new EtgMultiplayerPlugin().goopState;
        var c=one.Capture;
        Check(!Object.ReferenceEquals(c,other.Capture) && one.nextGoopOpId==1 && one.goopNextExpectedOpId==1,"one owner per state");
        Check(c.AdmitLiveSequence(uint.MaxValue) && c.AdmitLiveSequence(0),"wrap is newer");
        Check(!c.AdmitLiveSequence(0),"duplicate");
        Check(!c.AdmitLiveSequence(0x80000000u),"exact half range");
        Check(!c.AdmitLiveSequence(uint.MaxValue),"older live sequence");
        Check(c.AdmitLiveSequence(0x7fffffffu),"largest valid advance after rejects");
        Check(other.Capture.AdmitLiveSequence(0x80000000u),"independent first sequence");
        Check(c.AllocateOpId()==1 && c.AllocateOpId()==2 && other.nextGoopOpId==1,"op allocation per owner");
        // Seed only this instance to reach the real rollover without 2^64 allocations.
        c.GetType().GetField("nextGoopOpId",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(c,ulong.MaxValue);
        Check(c.AllocateOpId()==ulong.MaxValue && one.nextGoopOpId==1 && c.AllocateOpId()==1,"skip zero on allocation wrap");
        var ids=new HashSet<ulong>{1,3,5};
        c.ObserveApplied(5); c.ObserveReceived(41); c.ObserveReceived(3); c.FoldAppliedPrefix(ids);
        Check(c.CutApplied==5 && c.AppliedGoopOpPrefix==1 && ids.SetEquals(new ulong[]{3,5}) && one.goopNextExpectedOpId==42,"hole stays open despite high receipt");
        ids.Add(2); c.FoldAppliedPrefix(ids); Check(c.AppliedGoopOpPrefix==3 && ids.SetEquals(new ulong[]{5}),"only consecutive prefix folds");
        ids.Add(4); c.FoldAppliedPrefix(ids); Check(c.AppliedGoopOpPrefix==5 && ids.Count==0,"remaining gap fills");
        c.InstallBaselineCut(8); Check(c.AppliedGoopOpPrefix==8 && c.CutApplied==8 && one.goopNextExpectedOpId==9,"cut resets a higher expected ID");
        Check(other.Capture.CutApplied==0 && other.goopNextExpectedOpId==1,"cut isolation");
        c.AdvanceSequence(); c.ScheduleFlush(3f); c.OfferBaseline(4f); c.ResetFloorReplay(); c.ResetOfferClock();
        Check(c.AdmitLiveSequence(0) && c.Sequence==1 && c.NextExpectedOpId==9 && c.CutApplied==8 && c.FlushAt==-1f && c.BaselineProactiveAt==-1000f,"floor reset preserves identities");
        c.ResetOpIds(); c.ResetWireSequences(); c.ForgetLiveSequence();
        Check(c.NextGoopOpId==1 && c.NextExpectedOpId==1 && c.AppliedGoopOpPrefix==0 && c.CutApplied==0 && c.Sequence==0 && c.AdmitLiveSequence(0),"wire reset");
    }

    static void Scopes() {
        var p=new EtgMultiplayerPlugin(); var s=p.goopState; var c=s.Capture;
        var other=new EtgMultiplayerPlugin(); var distinct=other.goopState.Capture;
        var m=new DeadlyDeadlyGoopManager(); var xy=new IntVector2{x=3,y=7};
        var cell=new DeadlyDeadlyGoopManager.GoopPositionData{IsOnFire=true,remainingLifespan=9f,lastSourceID=-4};
        s.goopPrimitiveBurnEvidence.Add(new GoopPrimitiveBurnOutcome());
        c.EnterPrimitive(s); Check(s.goopPrimitiveBurnEvidence.Count==0,"outer primitive resets evidence");
        c.NotePrimitiveChange(); c.NoteBurnRefresh(); s.goopPrimitiveBurnEvidence.Add(new GoopPrimitiveBurnOutcome());
        int depth=c.PrimitiveDepth;
        try { c.EnterPrimitive(s); Check(c.PrimitiveDepth==2 && c.PrimitiveChanged && s.goopPrimitiveBurnEvidence.Count==1,"nested primitive retains evidence"); }
        finally { c.UnwindPrimitive(depth); }
        Check(c.PrimitiveDepth==1 && c.PrimitiveBurnRefresh && distinct.PrimitiveDepth==0,"unwind primitive");
        c.ExitPrimitive(); c.ExitPrimitive(); Check(c.PrimitiveDepth==0,"primitive exit saturates");
        c.EnterTransform(); c.NoteTransformChange(); c.EnterTransform();
        IEnumerator native=new object[0].GetEnumerator();
        Check(Object.ReferenceEquals(c.ObserveHostFlood(p,m,native),native) && s.goopFloodPool.lastManager==m,"native flood forwarded");
        var shared=s.goopFloodPool.last; c.UnwindTransform(1); c.ObserveHostFlood(p,m,native);
        Check(c.TransformChanged && c.TransformDepth==1 && Object.ReferenceEquals(shared,s.goopFloodPool.last),"nested flood owner survives unwind");
        Check(!Object.ReferenceEquals(c.TakePublication(false),shared) && Object.ReferenceEquals(c.TakePublication(true),shared)
            && !Object.ReferenceEquals(c.TakePublication(true),shared),"electric publication consumes only its owner"); c.ExitTransform();
        c.EnterReplay(); c.EnterAddPoints(p); c.EnterAddPoints(p);
        Check(!c.AddPointsAuthority && c.AddPointsDepth==2 && s.goopCellApplySuppressed==1,"only outer add-points consults native gate");
        c.ExitAddPoints(); c.ExitAddPoints(); c.ExitReplay(false); c.EnterAddPoints(p);
        Check(c.AddPointsAuthority && c.AddPointsDepth==1,"host gate after unwind"); c.ExitAddPoints();
        Check(!c.AddPointsAuthority,"outer add-points releases authority");
        Check(c.EnterForceClear(p),"force-clear gate"); c.PublishForceClear(); p.goopNativeInstalling=true;
        Check(!c.EnterForceClear(p) && s.goopCellInstallSuppressed==1 && !c.ForceClearPublishable,"install suppresses nested force-clear");
        c.UnwindForceClear(1); c.PublishForceClear(); c.UnwindForceClear(0); p.goopNativeInstalling=false;
        Check(c.ForceClearDepth==0 && !c.ForceClearPublishable,"force-clear unwind");
        c.EnterAddPoints(null); Check(!c.AddPointsAuthority,"null gate unchanged"); c.ExitAddPoints();
        var previous=c.EnterPosition(p); c.ObserveCreation(); goopNativeAdapterReady=true; c.ObserveRefresh(cell,true);
        c.TrackOwnership(p,m,xy,true);
        Check(c.AddObservation.active && c.AddObservation.created && c.AddObservation.hasBefore && c.AddObservation.before.sourceId==-4
            && c.AddObservation.refreshed==cell && c.AddObservation.priorBurnRemaining==9f && c.AddObservation.ownershipChanged,"native refresh/ownership captured");
        var parent=c.EnterPosition(p); c.TrackOwnership(p,m,xy,true); c.NoteReplayBlocked(); c.ObserveRefresh(cell,false);
        var child=c.RestoreObservation(parent); c.ExitPosition();
        Check(!child.created && child.replayBlocked && !child.ownershipChanged && !child.hasBefore && child.refreshed==cell
            && c.AddObservation.created && c.AddObservation.ownershipChanged && c.AddPositionDepth==1,"nested observation restores parent");
        c.RestoreObservation(previous); c.ExitPosition(); p.hosting=false;
        c.EnterPosition(p); c.ObserveRefresh(cell,true); Check(!c.AddObservation.active && c.AddObservation.refreshed==null,"non-host inactive"); c.ExitPosition();
        s.Causality.Creating=true; c.EnterPosition(p); c.ObserveCreation();
        Check(c.AddObservation.active && !distinct.AddObservation.active,"creation activates observer per owner");
        c.BeginTransformReplay(new GoopTransformTiming{opId=12}); c.EnterReplay();
        var add=c.AddObservation; var timing=c.TransformTiming; bool replay=s.applyingNetworkGoop;
        try { c.EnterReplay(); c.BeginCreationReplay(); c.BeginTransformReplay(new GoopTransformTiming{opId=9}); }
        finally { c.RestoreReplay(add,timing,replay); }
        c.CountAgedTransform(9); Check(s.applyingNetworkGoop && c.AddObservation.created && c.TransformTiming.opId==12 && !c.TransformTiming.counted,"replay restores exact outer scope");
        c.CountAgedTransform(12); Check(c.TransformTiming.counted && !distinct.ApplyingNetworkGoop,"matching timing only");
        c.ExitReplay(false); c.ResetCaptureScopes(s); c.ResetFloods();
        Check(!s.applyingNetworkGoop && !c.AddObservation.active && c.AddPositionDepth==0 && c.TransformDepth==0 && c.TransformTiming.opId==0,"scope reset");
    }

    void AddDefinition(string name,ulong hash) {
        goopState.goopDefinitions.Add(new GoopDefinition());
        goopState.goopRegisteredDefinitionKeys.Add(new GoopDefinitionKey(name,hash));
        goopState.Capture.InvalidateDefinitions();
    }
    static void Definitions() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        var s=a.goopState; var c=s.Capture; var peer=new Peer{handle=new PeerHandle{id=7}};
        a.AddDefinition("oil",11); GoopDefinitionCatalog.SendPending(a,s); byte[] first=a.sent;
        List<GoopDefinitionWire> defs; GoopWireError error;
        Check(GoopWire.ValidateDefinitions(first,255,out defs,out error) && first[4]==0x4c && first.Length==26
            && defs.Count==1 && defs[0].contentHash==11 && defs[0].name=="oil","first real definition packet");
        Check(s.goopDefinitionTablesBuilt==1 && s.goopDefinitionTablesSent==1 && !c.DefinitionsDirty,"first build");
        Check(c.SendDefinitions(a,peer) && a.lastHandle==7 && a.sends==1 && Object.ReferenceEquals(first,a.sent),"targeted clean cache hit");
        c.RequestDefinitionResend(); GoopDefinitionCatalog.SendPending(a,s);
        Check(a.broadcasts==2 && s.goopDefinitionResends==1 && s.goopDefinitionTablesBuilt==1 && !c.DefinitionResendPending
            && Object.ReferenceEquals(first,a.sent),"clean broadcast resends same buffer");
        b.AddDefinition("ice",22); GoopDefinitionCatalog.SendPending(b,b.goopState);
        Check(!Object.ReferenceEquals(first,b.sent) && GoopWire.ValidateDefinitions(b.sent,255,out defs,out error)
            && defs.Count==1 && defs[0].name=="ice" && b.goopState.goopDefinitionTablesBuilt==1 && a.sent==first,"other owner builds its own packet");
        a.AddDefinition("water",33); c.RequestDefinitionResend(); GoopDefinitionCatalog.SendPending(a,s);
        var changed=a.sent;
        Check(!Object.ReferenceEquals(first,changed) && changed.Length==46 && GoopWire.ValidateDefinitions(changed,255,out defs,out error)
            && defs.Count==2 && defs[1].index==1 && defs[1].name=="water" && defs[1].contentHash==33,"dirty plus resend rebuilds before broadcasting");
        Check(!c.DefinitionsDirty && !c.DefinitionResendPending && s.goopDefinitionTablesBuilt==2 && s.goopDefinitionTablesSent==2
            && s.goopDefinitionResends==2 && a.broadcasts==3,"dirty/resend accounting");
        a.AddDefinition("goo",44); Check(c.SendDefinitions(a,peer) && !Object.ReferenceEquals(a.sent,changed)
            && GoopWire.ValidateDefinitions(a.sent,255,out defs,out error) && defs.Count==3 && defs[2].name=="goo"
            && s.goopDefinitionTablesBuilt==3 && b.goopState.goopDefinitionTablesBuilt==1,"dirty unicast rebuilds independently");
        byte[] fromPeer=a.sent; c.RequestDefinitionResend(); c.DiscardDefinitions();
        Check(!c.DefinitionResendPending && !c.DefinitionsDirty && c.SendDefinitions(a,peer)
            && s.goopDefinitionTablesBuilt==4 && !Object.ReferenceEquals(fromPeer,a.sent),"discard drops bytes and pending flag");
        var empty=new EtgMultiplayerPlugin(); empty.goopState.Capture.InvalidateDefinitions();
        bool refused=false; try { empty.goopState.Capture.SendDefinitions(empty,peer); }
        catch(ArgumentOutOfRangeException) { refused=true; }
        Check(refused && empty.goopState.Capture.DefinitionsDirty && empty.goopState.goopDefinitionTablesBuilt==0
            && empty.sends==0,"failed build cannot clear dirty/send/count");
    }
    public static string Run() {
        Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410,"protocol");
        Sequences(); Scopes(); Definitions(); return checks.ToString();
    }
} }
'@
$fixture = $fixture.Replace('/*COMMON*/',($pluginMembers -join [char]10)).Replace('/*CAT*/',($catMembers -join [char]10)).
    Replace('/*STATE*/',($stateMembers -join [char]10)).Replace('/*REV*/',($revisions -join [char]10)).
    Replace('/*TIMING*/',($floodTiming -join [char]10)).Replace('/*HANDLE*/',$handle.ToString()).Replace('/*HANDLEFIELD*/',$peerField).
    Replace('/*CAUSALITY*/',$causality).Replace('/*CREATING*/',$creating)
$wire = Join-Path $repo 'src/Networking/EtgMultiplayerGoopWire.cs'
$before = Invoke-H2Fixture W1512Before ($fixture.Replace('/*FIELD*/',$oldField).Replace('/*BRIDGE*/','') + [char]10 + $oldNamespace) @($wire) -Library
$after = Invoke-H2Fixture W1512After ($fixture.Replace('/*FIELD*/',$field).Replace('/*BRIDGE*/',($bridge -join [char]10))) @($wire,(Join-Path $dir 'EtgMultiplayerGoopCaptureReplayCore.cs')) -Library
if ($before -ne $after) { throw "Scenario count changed: $before => $after" }
"W15-12 PASS before/current=$before/$after privateFields=48 defPackets=0x4C:26,46B wire=255 compat=410 C#5/Framework-refs/CoreCLR nativeUnityExecution=false network=false"
