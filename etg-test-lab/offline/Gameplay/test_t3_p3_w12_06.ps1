#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$env:GIT_OPTIONAL_LOCKS = '0'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $root 'src'
$weapons = 'Gameplay/ItemsAndOther/Weapons/'
$file = $weapons + 'EtgMultiplayerWeaponRemoteOperation.cs'
foreach ($assembly in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME ($assembly + '.dll'))
}
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Syntax([string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $path)), $options, $path)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$path : $d" } }
    return $tree.GetRoot().Members[0].Members[0]
}
function Member($type,[string]$name) {
    $hits = @(foreach ($m in $type.Members) {
        if ($m -is [FieldDeclarationSyntax]) {
            if ($name -cin @($m.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })) { $m }
        } elseif ($m.Identifier.ValueText -ceq $name) { $m }
    })
    if ($hits.Count -ne 1) { throw "$($type.Identifier).$name expected once; got $($hits.Count)" }
    return $hits[0]
}
function Parts($type,[string[]]$names) { foreach ($name in $names) { (Member $type $name).ToString() } }
function ProjectType($type,[string[]]$names) {
    [MemberDeclarationSyntax[]]$members = foreach ($name in $names) { Member $type $name }
    $type.WithMembers([Microsoft.CodeAnalysis.SyntaxList[MemberDeclarationSyntax]]::new($members)).ToString()
}
$service = Syntax $file
$lease = Syntax ($weapons + 'EtgMultiplayerBigShotgun.cs')
$policy = Syntax ($weapons + 'EtgMultiplayerPlayerShotLease.cs')
$leasePort = Member $lease 'PlayerShotLeasePort'
$weap = Syntax ($weapons + 'EtgMultiplayerWeapons.cs')
$state = Syntax ($weapons + 'EtgMultiplayerWeaponsState.cs')
$core = Syntax ($weapons + 'EtgMultiplayerWeaponOperationReplayCore.cs')
$wire = Syntax 'Presentation/EtgMultiplayerPlayerMeshes.cs'
$scene = Syntax ($weapons + 'EtgMultiplayerWeaponReloadScene.cs')
$peer = Member (Syntax 'Session/EtgMultiplayerModNetworkHeartbeat.cs') 'Peer'
$main = Syntax 'Runtime/EtgMultiplayerMod.cs'
if ($service.Identifier.ValueText -cne 'RemoteGunOperationPlayback' -or $service.Modifiers.ToString() -cne 'internal static' -or
    $service.Parent.Members.Count -ne 1 -or $service.Parent.Name.ToString() -cne 'EtgMultiplayer') { throw 'Expected only the namespace-level static service' }
if (@($service.Members | Where-Object { $_ -is [FieldDeclarationSyntax] }).Count -ne 0) { throw 'State escaped onto the service' }
$recordNames = 'RemoteGunOperation','RemoteReloadOrigin'
foreach ($name in $recordNames) {
    if ((Member $lease $name).Modifiers.ToString() -cne 'internal sealed') { throw "Nested record identity changed: $name" }
}
$ports = 'IngestRemoteGunOperation','LatchRemoteGunShot','ConsumeRemoteGunOperation','RemoteGunShotSeen',
    'PruneRemoteGunOperations','StartRemoteReloadCasings','TakeRemoteReloadLog','MirrorGun','BrakeAngle180','DescribeRemotePhase'
foreach ($name in $ports) {
    if ((Member $lease $name).ToString() -cnotmatch ('RemoteGunOperationPlayback\.' + $name + '\(')) { throw "Missing forward: $name" }
}
$adapters = Parts $lease ($recordNames + @('RemoteGunPlaybackHost','RemotePlayback') + $ports)
$candidate = [IO.File]::ReadAllText((Join-Path $src $file)) + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    ($adapters -join [char]10) + '} }'
# Both versions run identical ready/expired coroutine, shot-latch and origin tests.
$baseLines = @(git -C $root -c core.fsmonitor=false --no-pager show ("53747c4af228:src/" + $file))
if ($LASTEXITCODE -ne 0) { throw 'W12 input revision not available for the differential control' }
$before = $baseLines -join [char]10
$common = @(
# Only project the real lease predicates and their reachable port members. The port still reads this plugin.
'namespace EtgMultiplayer {'
$policy.Parent.Parent.Usings | Where-Object Alias | ForEach-Object { $_.ToString() }
ProjectType $policy @('PlayerShotOwnerCurrent','PlayerShotOwnerContextCurrent')
'}'
@'
namespace Dungeonator {} namespace HarmonyLib {}
namespace UnityEngine {
    public class GameObject {
        public T GetComponent<T>() where T : class { return new DebrisObject() as T; }
    }
    public struct Vector2 {}
    public struct Vector3 {
        public float x, y, z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public Vector3 WithZ(float value) { return new Vector3(x,y,value); }
    }
    public struct Quaternion { public static Quaternion Euler(float x,float y,float z) { return new Quaternion(); } }
    public static class Mathf {
        public static float Max(float a,float b) { return Math.Max(a,b); }
        public static float Abs(float a) { return Math.Abs(a); }
        public static int RoundToInt(float a) { return (int)Math.Round(a); }
        public static float Clamp01(float a) { return Math.Min(1f,Math.Max(0f,a)); }
    }
    public static class Time { public static float unscaledTime; }
    public class DebrisObject { public static int drops; public void Trigger(Vector3 v,float magnitude) { drops++; } }
}
namespace EtgMultiplayer {
    internal class Gun {
        internal float AdjustedReloadTime=1.5f;
        internal GameObject shellCasing=new GameObject(), clipObject=new GameObject();
        internal int shellsToLaunchOnReload=2, reloadShellLaunchFrame=2, clipsToLaunchOnReload=1, reloadClipLaunchFrame=3;
        internal string reloadAnimation="reload", emptyReloadAnimation="empty";
    }
    internal class WireMap {
        internal Gun gun=new Gun();
        internal Gun ShadowGun(int id) { return id==14 ? gun : null; }
        internal int FromWirePickupId(int id,bool strict) { return id==7 ? 14 : -1; }
    }
    internal static class BraveTime { internal static float DeltaTime; }
    internal static class SpawnManager {
        internal static GameObject SpawnDebris(GameObject prefab,Vector3 pos,Quaternion rotation) { return prefab; }
    }
    internal sealed class Rate { internal float Value=20f; }
    internal struct PeerHandle : IEquatable<PeerHandle> {
        internal int id; public bool Equals(PeerHandle other) { return id==other.id; }
    }
    internal sealed class WeaponOperationReplayCore {
'@
Parts $core @('remoteGunOperationResets','OperationResets','CancelSkips','RecordOperationReset','RecordReloadCancelSkip')
'} internal sealed class EtgMultiplayerWeaponsState {'
Parts $state @('operationReplay','remoteGunOperations','remoteReloadOrigins','remoteSecondarySamples','scratchGunSlots',
    'remoteGunDescriptors','remoteGunOperationSegments','remoteGunReloadWindows','remoteReloadLogs','remoteReloadLogAt','remoteReloadShells')
'} internal static class WireProtocol {'
Parts (Syntax 'Networking/EtgMultiplayerProtocol.cs') @('MaxPeers')
'} public partial class EtgMultiplayerPlugin {'
Parts $weap @('NoRemoteGun','PhaseFire','PhaseIdle','RemoteGunFireSampleWindow','RemoteReloadLogLimit','RemoteReloadLogSeconds',
    'WeaponDescriptorKindGun','FlagFireCaptured','FlagFinalPool','FlagCriticalPool','weaponsState')
Parts $main @('MaxPeers')
'internal sealed class Peer {'
Parts $peer @('assignedSlot','originBinding','remoteGunId','remoteGunAngle','remotePhase','remoteOperationId','remoteOperationFlags','transportRecoveryPending','recoveryRequired')
'}'
Parts $wire @('RemoteWeaponDescriptor','RemoteSecondarySample','DescriptorFor','WeaponDescriptorOriginCurrent','WeaponOwnerForSlot','FromWireGunId')
Parts $scene @('ReloadSceneRoutineCurrent')
ProjectType $leasePort @('p','PlayerShotLeasePort','Started','Session','Epoch','Lifetime','Client','Host','Floor','Slot','Blocked','PeerAt','Find')
Parts $lease @('ShotLeasePort','PlayerShotOwnerLease','playerShotOwners','PlayerShotPeer','PlayerShotOwnerCurrent','PlayerShotOwnerContextCurrent','playerShotLifetime')
@'
        internal sealed class GunVisualResource { internal Gun nativeGun; }
        internal sealed class NetworkProjectile { internal int owner; internal ushort template; }
        private sealed class PlayerShot {
            internal NetworkProjectile frame; internal PlayerShotOwnerLease ownerLease;
            internal bool shell, derivedVisual; internal float firstSeen;
        }
        readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        readonly Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
        readonly Dictionary<ulong,PlayerShot> teammateShots=new Dictionary<ulong,PlayerShot>();
        readonly List<IEnumerator> routines=new List<IEnumerator>();
        readonly List<string> mounts=new List<string>();
        readonly WireMap pickupWireMap=new WireMap(); readonly Rate cfgSendRateHz=new Rate();
        readonly Guid wireSessionId=new Guid("01111111-1111-1111-1111-111111111111");
        uint sessionEpoch=4; int myFloor=2, hostFloorCounter=2, mySlot=2;
        PeerHandle manualPeer=new PeerHandle { id=39 };
        bool sessionStarted=true, IsClient, verboseLogs=false, ClientRecoveryBlocked=false;
        Peer body, connection; PlayerShot shot; int shells;
        static int checks; static void Check(bool ok,string why) { if (!ok) throw new Exception(why); ++checks; }
        Peer FindPeerBySlot(int slot) { return connection!=null && connection.assignedSlot==slot ? connection : null; }
        GunVisualResource ResolveGunVisual(ushort id) { return new GunVisualResource { nativeGun=pickupWireMap.ShadowGun(id) }; }
        static float RemoteGunClipFps(Gun gun,string name,out bool fallback) { fallback=false; return 10f; }
        void StartCoroutine(IEnumerator routine) {
            if (!routine.MoveNext()) throw new Exception("expected first await");
            routines.Add(routine);
        }
        bool RemoteCasingWorldPosition(int slot,ushort id,string name,float angle,out Vector3 pos,out string source,
            out bool fallback,bool? secondaryHand=null) {
            mounts.Add((secondaryHand==true ? "S:" : "P:")+name);
            pos=new Vector3(); source=name; fallback=false; return true;
        }
        void SpawnRemoteShellCasing(GameObject prefab,Vector3 pos,float angle) { shells++; }
        void LogBoth(string text) {}

        void Bind(bool client) {
            IsClient=client; body=new Peer { assignedSlot=1, originBinding=23, remoteGunId=14 };
            connection=client ? body : new Peer { assignedSlot=1, originBinding=23 };
            remotePlayers[1]=body; ghosts[1]=new GameObject();
            var l=new PlayerShotOwnerLease { owner=connection, binding=23, slot=1, floor=2, session=wireSessionId,
                epoch=sessionEpoch, client=client, host=manualPeer, lifetime=playerShotLifetime };
            playerShotOwners[1]=l;
            shot=new PlayerShot { frame=new NetworkProjectile { owner=1, template=7 }, firstSeen=1f, ownerLease=l };
        }
        void Pose(ushort id,byte phase,byte flags) {
            body.remoteOperationId=id; body.remotePhase=phase; body.remoteOperationFlags=flags;
            IngestRemoteGunOperation(body);
        }
        void Pair(ushort id,ushort revision) {
            var d=new RemoteWeaponDescriptor { present=true, kind=WeaponDescriptorKindGun, owner=body, epoch=sessionEpoch,
                wireSession=wireSessionId, originBinding=body.originBinding, floor=2, secondaryFlags=1,
                secondaryGunId=14, equipmentRevision=revision };
            weaponsState.remoteGunDescriptors[1]=d;
            weaponsState.remoteSecondarySamples[1]=new RemoteSecondarySample { present=true, versioned=true, owner=body,
                epoch=sessionEpoch, wire=wireSessionId, binding=body.originBinding, floor=2, gunId=14,
                phase=PhaseReload, operationId=id, equipmentRevision=revision, angle=49151 };
        }
        void FireCases(bool client) {
            Bind(client); Time.unscaledTime=1f; var state=weaponsState;
            Check(!LatchRemoteGunShot(null),"null shot");
            var f=shot.frame; shot.frame=null; Check(!LatchRemoteGunShot(shot),"null frame"); shot.frame=f;
            shot.shell=true; Check(!LatchRemoteGunShot(shot),"shell"); shot.shell=false;
            shot.derivedVisual=true; Check(!LatchRemoteGunShot(shot),"derived visual"); shot.derivedVisual=false;
            f.template=8; Check(!LatchRemoteGunShot(shot),"unmapped wire gun"); f.template=7;
            Check(state.remoteGunOperations.Count==0,"invalid shots did not seed");
            Check(!LatchRemoteGunShot(shot),"early arrival seeds only");
            var op=state.remoteGunOperations[1];
            Check(op.segments==0 && !op.firePending && op.owner==body && state.operationReplay.OperationResets==1,"slot vs link owner");
            Time.unscaledTime=1.125f; Pose(65535,PhaseFire,1); Pose(65535,PhaseFire,1);
            Check(op.segments==1 && op.firePending && op.fireShotSeen && op.fireLease==shot.ownerLease,"one footer latches early pooled shot");
            ConsumeRemoteGunOperation(body);
            Check(!op.firePending && !op.fireShotSeen && op.emptyGuarded==0,"early fire consumed once");
            Pose(1,PhaseFire,1); teammateShots[1]=shot;
            Check(op.segments==2 && op.firePending && !op.fireShotSeen && !RemoteGunShotSeen(op),"same arrival not counted across wrapped operation");
            Pose(65535,PhaseFire,1);
            Check(op.operationId==1 && op.staleDrops==1 && state.remoteGunOperationStale==1,"older segment rejected");
            body.remoteOperationId=1; Time.unscaledTime=1.1875f; shot.firstSeen=Time.unscaledTime;
            Check(LatchRemoteGunShot(shot) && LatchRemoteGunShot(shot),"ingress repeats share the pending latch");
            ConsumeRemoteGunOperation(body);
            Check(!op.firePending && !RemoteGunShotSeen(op) && op.emptyGuarded==0,"duplicate cannot satisfy a new probe");
            shot.firstSeen+=0.03125f;
            Check(RemoteGunShotSeen(op) && !RemoteGunShotSeen(op),"newer live fallback once");
            teammateShots.Clear(); Time.unscaledTime=2f; Pose(2,PhaseFire,1);
            if (client) ClientRecoveryBlocked=true; else connection.recoveryRequired=true;
            shot.firstSeen=Time.unscaledTime;
            Check(!LatchRemoteGunShot(shot),"recovery denies old owner");
            ClientRecoveryBlocked=false; connection.recoveryRequired=false;
            var l=shot.ownerLease; playerShotOwners.Remove(1);
            Check(!LatchRemoteGunShot(shot),"revoked lease"); playerShotOwners[1]=l;
            body.originBinding++; Check(!LatchRemoteGunShot(shot),"changed binding"); body.originBinding--;
            myFloor++; hostFloorCounter++; Check(!LatchRemoteGunShot(shot),"changed floor"); myFloor--; hostFloorCounter--;
            Time.unscaledTime=2.249f; ConsumeRemoteGunOperation(body);
            Check(op.firePending && op.emptyGuarded==0,"before deadline");
            Time.unscaledTime=2.25f; ConsumeRemoteGunOperation(body); ConsumeRemoteGunOperation(body);
            Check(!op.firePending && op.emptyGuarded==1 && state.remoteGunEmptyGuardedSamples==1,"deadline resolves exactly once");
            Time.unscaledTime=3f; Pose(3,PhaseReload,1);
            Check(op.reloadStartedAt==3f && op.reloadDuration==1.5f && op.reloads==1,"open reload");
            Time.unscaledTime=3.5f; Pose(3,PhaseIdle,2); Time.unscaledTime=4f; Pose(3,PhaseIdle,2);
            Check(op.reloadEndedAt==3.5f && op.phase==PhaseIdle && state.remoteGunReloadWindows==1,"same-id end closes only once");
            Pose(4,PhaseReload,1); Time.unscaledTime=4.5f; Pose(5,PhaseIdle,0);
            Check(op.reloadEndedAt==4.5f && op.segments==6,"next-id closes previous without end flag");
            Check(DescribeRemotePhase(1).Contains(":rld2:0.33:fire0:empty1:stale1"),"diagnostic matches reconstructed state");
            ghosts.Clear(); PruneRemoteGunOperations();
            Check(state.remoteGunOperations.Count==0 && state.operationReplay.OperationResets==2,"pruned once");
        }
        void ReloadCases(bool client) {
            Bind(client); Time.unscaledTime=5f; var state=weaponsState;
            Pose(9,PhaseReload,1); Pair(9,2);
            StartRemoteReloadCasings(1,body); StartRemoteReloadCasings(1,body);
            StartRemoteReloadCasings(1,body,true,14,9); StartRemoteReloadCasings(1,body,true,14,9);
            Check(routines.Count==2 && state.remoteReloadOrigins[1].primaryOp==9 && state.remoteReloadOrigins[1].secondaryOp==9,
                "duplicate main/offhand starts keyed independently");
            var old=state.remoteReloadOrigins[1]; body.originBinding++; BraveTime.DeltaTime=0.5f;
            Check(!routines[0].MoveNext() && shells==0 && mounts.Count==0,"changed binding retired primary before effects");
            Check(!routines[1].MoveNext() && state.operationReplay.CancelSkips==2,"changed binding retired secondary");
            Pair(9,2); StartRemoteReloadCasings(1,body); StartRemoteReloadCasings(1,body,true,14,9);
            Check(routines.Count==4 && state.remoteReloadOrigins[1]!=old,"new incarnation may reuse both ids");
            int drops=DebrisObject.drops;
            BraveTime.DeltaTime=0.16f; Check(routines[2].MoveNext() && routines[3].MoveNext() && mounts.Count==0,"frame delays obey gun fps and pose sampling");
            BraveTime.DeltaTime=0.02f; Check(routines[2].MoveNext() && routines[3].MoveNext(),"only shells due");
            Check(shells==4 && state.remoteReloadShells==4 && state.remoteReloadClips==0 &&
                string.Join(",",mounts.ToArray())=="P:Casing,S:Casing","main/offhand mounts");
            Pair(9,3); BraveTime.DeltaTime=0.2f;
            Check(!routines[3].MoveNext() && state.operationReplay.CancelSkips==3 && state.remoteReloadClips==0,"old offhand revision stops before clip");
            Check(!routines[2].MoveNext() && state.remoteReloadClips==1 && DebrisObject.drops==drops+1,"offhand swap does not cancel primary");
            StartRemoteReloadCasings(1,body,true,14,9); Check(routines.Count==5,"new offhand revision accepted");
            Check(!routines[4].MoveNext() || !routines[4].MoveNext(),"replacement offhand completes");
            Check(mounts[mounts.Count-1]=="S:Clip" && state.remoteReloadClips==2 && shells==6,"replacement offhand effects once");
            Pose(10,PhaseReload,1); StartRemoteReloadCasings(1,body); Pose(11,PhaseReload,1);
            Check(!routines[5].MoveNext() && state.operationReplay.CancelSkips==4,"same phase/new operation expires old coroutine");
            StartRemoteReloadCasings(1,body); sessionEpoch++;
            Check(!routines[6].MoveNext() && state.operationReplay.CancelSkips==5,"epoch expires coroutine");
            StartRemoteReloadCasings(1,body); myFloor++; hostFloorCounter++;
            Check(!routines[7].MoveNext() && state.operationReplay.CancelSkips==6,"floor expires coroutine");
            body.remoteGunId=99; body.remoteOperationId=12; StartRemoteReloadCasings(1,body); StartRemoteReloadCasings(1,body);
            Check(state.remoteReloadNoConfig==1 && routines.Count==8,"no prefab does not queue or recount");
        }
        public static int Verify() {
            checks=0;
            foreach (bool client in new bool[] { false,true }) {
                new EtgMultiplayerPlugin().FireCases(client); new EtgMultiplayerPlugin().ReloadCases(client);
            }
            Check(!MirrorGun(false,105f) && MirrorGun(false,106f) && MirrorGun(true,75f) && !MirrorGun(true,74f),"mirror thresholds");
            Check(BrakeAngle180(-181f)==179f && BrakeAngle180(181f)==-179f,"wrapped angles");
            return checks;
        }
    }
}
'@
) -join [char]10
function Exercise([string]$code,[string]$label) {
    $s = ($code + [char]10 + $common) -creplace '\bEtgMultiplayer\b', ('EtgW1206' + $label)
    $s = $s -creplace '\bUnityEngine\b', ('UnityW1206' + $label)
    $s = $s -creplace '\bDungeonator\b', ('DungeonW1206' + $label)
    $s = $s -creplace '\bHarmonyLib\b', ('HarmonyW1206' + $label)
    $types = Add-Type -TypeDefinition $s -CompilerOptions '/langversion:5','/nowarn:0649' -PassThru
    $harness = @($types | Where-Object Name -ceq EtgMultiplayerPlugin)
    if ($harness.Count -ne 1) { throw 'Missing compiled plugin harness' }
    return $harness[0]::Verify()
}
$old = Exercise $before 'Before'
$new = Exercise $candidate 'After'
if ($old -ne 86 -or $new -ne $old) { throw "Unexpected differential coverage $old / $new" }
# These mutations touch only the in-memory candidate. Each must fail its own behavioral assertion.
$controls = @(
    @(' || operation.AlreadyCounted(arrival)', '', 'same arrival not counted across wrapped operation'),
    @('|| !host.ReloadSceneCurrent(slot, origin)', '|| false', 'changed binding retired primary before effects'),
    @(' && descriptor.equipmentRevision == revision', '', 'old offhand revision stops before clip'),
    @(' || operation.reloadEndedAt >= operation.reloadStartedAt)', ')', 'same-id end closes only once')
)
$i = 0
foreach ($control in $controls) {
    $i++
    if ([regex]::Matches($candidate,[regex]::Escape($control[0])).Count -ne 1) { throw "Ambiguous mutation $i" }
    try { $null = Exercise ($candidate.Replace($control[0],$control[1])) ("Negative" + $i) }
    catch {
        if ($_.Exception.GetBaseException().Message -ceq $control[2]) { continue }
        throw
    }
    throw "Mutation $i was not detected"
}
"PASS W12-06: Roslyn C#5 in-memory baseline=$old candidate=$new negative=$i/$($controls.Count); host and client, shot replay, segmented reload, both hands, stale coroutine; no game or binary Harmony"
