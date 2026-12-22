#requires -Version 7.0
# K7: Roslyn C# 5 member checks and an in-memory projection of the production paths.
# No Unity, Harmony install, native audio, network, disk fixtures or game assemblies.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$plugins = @{}
$physicalAfter = 0
$source = @{}
$counterType = 'EtgMultiplayerRoomVisibilityCountersCore'
$counterSource = [IO.File]::ReadAllText((Join-Path $root "src/Diagnostics/$counterType.cs"))
$tickObserverSource = [IO.File]::ReadAllText((Join-Path $root 'src/Diagnostics/EtgMultiplayerTickSections.cs'))
$tickObserver = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($tickObserverSource,$parse).GetRoot().Members[0].Members[0]
if ($tickObserver.Identifier.ValueText -cne 'TickSectionObserver') { throw 'Expected the live TickSectionObserver' }
$tickState = @($tickObserver.Members.Where({$_.Identifier.ValueText -ceq 'State'}))
if ($tickState.Count -ne 1) { throw 'Expected one live TickSectionObserver.State' }
$floorSource = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerFloorTransitionTrace.cs'))
$floorType = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($floorSource,$parse).GetRoot().Members[0].Members.Where({
    $_.Identifier.ValueText -ceq 'FloorTransitionTrace'
}))
if ($floorType.Count -ne 1) { throw 'Expected FloorTransitionTrace owner' }
$floorState = @($floorType[0].Members.Where({$_.Identifier.ValueText -ceq 'State'}))
if ($floorState.Count -ne 1) { throw 'Expected FloorTransitionTrace.State' }

function Plugin([string]$text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $parse)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($types.Count -ne 1) { throw 'Expected one plugin partial' }
    $types[0]
}

function Fields($type) {
    foreach ($member in $type.Members) {
        if ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { continue }
        $mods = $member.Modifiers.ToString()
        if ($mods -match '\b(static|const)\b') { continue }
        foreach ($v in $member.Declaration.Variables) {
            [pscustomobject]@{ Name=$v.Identifier.ValueText; Mods=$mods; Type=$member.Declaration.Type.ToString(); Init=[string]$v.Initializer }
        }
    }
}

function Check-State($domain, $name, $before, $after, $moved) {
    $path = "src/$domain/EtgMultiplayer$name.cs"
    $baseline = git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -c protocol.allow=never -C $root show --no-textconv --no-ext-diff --end-of-options "2a55d21a:$path"
    if ($LASTEXITCODE -ne 0) { throw "Missing K7 baseline for $path" }
    $current = switch -CaseSensitive ($name) {
        TickSections { 'src/Diagnostics/EtgMultiplayerPerfSwitches.cs' }
        GunChildPresentation { 'src/Presentation/EtgMultiplayerBigShotgunPresentation.cs' }
        default { $path }
    }
    $source[$name] = [IO.File]::ReadAllText((Join-Path $root $current))
    if ($name -ceq 'AuthoredAudioPlayback') {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source[$name],$parse)
        $runtime = @($tree.GetRoot().Members[0].Members.Where({$_.Identifier.ValueText -ceq 'AuthoredAudioPlaybackRuntime'}))
        if ($runtime.Count -ne 1 -or $runtime[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Expected playback runtime owner' }
        $plugins[$name] = $runtime[0]
    } else { $plugins[$name] = Plugin $source[$name] }
    $old = @(Fields (Plugin ($baseline -join [char]10)))
    $direct = @(Fields $plugins[$name])
    if ($name -ceq 'TickSections') {
        # PerfSwitches is also home to unrelated observers. Compare only the K7 logical
        # field family, while still detecting any old field duplicated on the host.
        $direct = @($direct | Where-Object { $_.Name -ceq 'tickTail' -or $_.Name -cin $old.Name })
    }
    # These current hosts also include other owners unrelated to the frozen K7 family.
    # Compare all historical slots and the exact real holder, not unrelated fields.
    if ($name -cin 'AuthoredAudioCapture','AuthoredAudioPlayback','AuthoredAudioPlayerImpactCapture','GunChildPresentation') {
        $direct = @($direct | Where-Object {
            $_.Name -cin $old.Name -or $_.Type -ceq ($name+'TailState') -or
                ($name -ceq 'AuthoredAudioCapture' -and $_.Name -ceq 'authoredAudioPostScope')
        })
    }
    $script:physicalAfter += $direct.Count
    if ($name -ceq 'AuthoredAudioCapture') {
        $post = @($plugins[$name].Members.Where({$_.Identifier.ValueText -ceq 'AuthoredAudioPostScopeCore'}))
        $postRef = @($direct | Where-Object Name -ceq 'authoredAudioPostScope')
        if ($post.Count -ne 1 -or $postRef.Count -ne 1 -or $postRef[0].Mods -cne 'private readonly' -or
            $postRef[0].Init -cne '= new AuthoredAudioPostScopeCore()') { throw 'P2 audio post owner' }
        $postFields = @(Fields $post[0])
        if (($postFields.Name -join ' ') -cne 'authoredAudioPostsInFlight authoredAudioSequence authoredAudioUplinkBinding') { throw 'P2 audio post storage' }
        $direct = @(foreach ($f in $direct) { if ($f.Name -ceq $postRef[0].Name) { $postFields } else { $f } })
    }
    if ($name -ceq 'RoomVisibilityDiagnostics') {
        # M6: expand just the final owner back to its four real declarations for
        # K7's 12 -> 6 comparison. Keep the actual owner and Tick in the executable.
        if ($direct.Count -ne 3 -or ($direct.Name -join ' ') -cne 'RoomVisibilityDiagnosticsEnabled roomVisTail roomVisCounters' -or
            $direct[2].Type -cne $counterType -or $direct[2].Mods -cne 'private readonly' -or
            $direct[2].Init -cne "= new $counterType()") { throw 'M6 physical fields' }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($counterSource, $parse)
        $core = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $counterType
        })
        if ($core.Count -ne 1 -or $core[0].Modifiers.ToString() -cne 'internal sealed') { throw 'M6 core' }
        $counters = @(Fields $core[0])
        if (($counters.Name -join ' ') -cne 'roomVisSuppressedOnPlayerExit roomVisSuppressedOnInvisible roomVisSuppressedUnknownTarget roomVisOccupancyForced') {
            throw 'M6 field projection'
        }
        $direct = @($direct[0], $direct[1]) + $counters
        Write-Host 'RoomVisibilityDiagnostics M6: 3 physical, 6 logical for K7'
    }
    $type = $name + 'TailState'
    $holder = @($plugins[$name].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type
    })
    $refs = @($direct | Where-Object Type -CEQ $type)
    if ($holder.Count -ne 1 -or $holder[0].Modifiers.ToString() -cne 'private sealed' -or $refs.Count -ne 1 -or
        $refs[0].Mods -cne 'private readonly' -or $refs[0].Init -cne "= new $type()") { throw "$name holder" }
    $nested = @(Fields $holder[0])
    if ($name -ceq 'TickSections') {
        if ($holder[0].BaseList.Types.ToString() -cne 'TickSectionObserver.State' -or
            @($nested | Where-Object Name -CIn $old.Name).Count) {
            throw 'TickSections must inherit the real unshadowed observer counters'
        }
        $nested = @(Fields $tickState[0])
    }
    if ($before -ne $old.Count -or $after -ne $direct.Count -or ($nested.Name -join ' ') -cne $moved) {
        throw "$name direct counts or migration list"
    }
    # Expand at the reference's position. Default-only fields can straddle retained
    # declarations, but the order of all explicit initializers must be identical.
    $expanded = @(foreach ($f in $direct) { if ($f.Type -ceq $type) { $nested } else { $f } })
    foreach ($f in $old) {
        $now = @($expanded | Where-Object Name -CEQ $f.Name)
        $expectedType = $f.Type; $expectedInit = $f.Init
        if ($name -ceq 'GunChildPresentation' -and $f.Name -ceq 'remoteGunChildPresentations' -and $now.Count -eq 1) {
            # The same record moved under the dispatch flow; compare its actual dictionary declaration.
            if (($now[0].Type -creplace '\s+','') -cne 'Dictionary<int,RemoteGunChildFlow.RemoteGunChildPresentation>' -or
                ($now[0].Init -creplace '\s+','') -cne '=newDictionary<int,RemoteGunChildFlow.RemoteGunChildPresentation>()') {
                throw 'GunChild live flow dictionary binding'
            }
            $expectedType = $expectedType -creplace '\s+',''
            $expectedInit = $expectedInit -creplace '\s+',''
            $now = @([pscustomobject]@{ Name=$now[0].Name; Mods=$now[0].Mods
                Type=($now[0].Type -creplace 'RemoteGunChildFlow\.|\s+', '')
                Init=($now[0].Init -creplace 'RemoteGunChildFlow\.|\s+', '') })
        }
        $mods = if ($f.Name -cin $nested.Name) { $f.Mods -creplace '^private\b','internal' } else { $f.Mods }
        if ($now.Count -ne 1 -or $now[0].Mods -cne $mods -or $now[0].Type -cne $expectedType -or $now[0].Init -cne $expectedInit) {
            throw "$name field drift: $($f.Name)"
        }
    }
    if ((($old | Where-Object Init).Name -join ' ') -cne (($expanded | Where-Object Init).Name -join ' ')) {
        throw "$name initializer order"
    }
    Write-Host "$name $before -> $after; moved $($nested.Count)"
}

Check-State Diagnostics TickSections 21 1 'tickSectionSamples tickSectionTicks tickSectionMaxTicks tickSectionHistogram tickSectionHeapPositive tickSectionHeapSigned tickSectionHeapNegativeCalls tickSectionHeapStart tickSectionHeapProbeTicks tickSectionHeapReads tickSectionHeapFirstFrame tickSectionHeapLastFrame tickSectionHeapFrames tickSectionDetailLines tickSectionLine worldTickSamples worldTickTicks worldTickMaxTicks worldTickHistogram worldTickDetailLines worldTickLine'
Check-State Diagnostics RoomVisibilityDiagnostics 12 6 'roomVisDiagRing roomVisDiagNextAt roomVisDiagDropped roomVisProcessingEntries roomVisProcessingExits roomVisTransitionsInScope roomVisTransitionsOutOfScope'
Check-State Presentation AuthoredAudioCapture 21 18 'authoredAudioCaptureBinding authoredAudioCaptureSlot authoredAudioExpiredGunTenures authoredAudioGunTenureCounter'
Check-State Presentation AuthoredAudioPlayback 19 16 'authoredAudioPlaybackOneShotExpiry authoredAudioPlaybackPruneAt authoredAudioPlaybackEmptyHold authoredAudioPlaybackHeldPacket'
Check-State Presentation AuthoredAudioPlayerImpactCapture 20 15 'playerImpactStreams playerImpactNextShotId playerImpactCaptureWire playerImpactCaptureEpoch playerImpactCaptureFloor playerImpactSendOriginChange'
Check-State Presentation GullIntroPresentation 5 2 'gullIntroVoices gullIntroVoicesCreated gullIntroLandingShakes gullIntroErrorLogged'
Check-State Presentation GunChildPresentation 10 7 'scratchGunChildSlots remoteGunChildFires remoteGunChildReloads remoteGunChildEmits'

function Slice($name, $first, $after) {
    $text = $source[$name]
    $start = $text.IndexOf($first, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "$name missing $first" }
    $stop = $text.IndexOf($after, $start + $first.Length, [StringComparison]::Ordinal)
    if ($stop -lt 0) { throw "$name missing $after" }
    $text.Substring($start, $stop - $start)
}

function Methods($name, [string[]]$names) {
    foreach ($id in $names) {
        $method = @($plugins[$name].Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $id
        })
        if ($method.Count -ne 1) { throw "Expected one $name.$id" }
        $method[0].ToString()
    }
}

function Audio-Owner($file, $core, $ref) {
    $partial = Plugin ([IO.File]::ReadAllText((Join-Path $root $file)))
    $type = @($partial.Members.Where({$_.Kind().ToString() -eq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq $core}))
    $field = @($partial.Members.Where({$_.Kind().ToString() -eq 'FieldDeclaration' -and $_.ToString() -ceq "private readonly $core $ref = new $core();"}))
    if ($type.Count -ne 1 -or $field.Count -ne 1) { throw "Expected one real $core and its holder" }
    $type[0].ToString(); $field[0].ToString()
}
$emitterText = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerOwnedAudioEmitter.cs'))
$emitterTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($emitterText, $parse)
$emitterNamespace = $emitterTree.GetRoot().Members[0]
if ($emitterTree.GetRoot().Members.Count -ne 1 -or $emitterNamespace.Name.ToString() -cne 'EtgMultiplayer' -or
    $emitterNamespace.Members.Count -ne 1 -or $emitterNamespace.Members[0].Identifier.ValueText -cne 'OwnedAudioEmitter' -or
    $emitterNamespace.Members[0].Modifiers.ToString() -cne 'internal sealed') { throw 'OwnedAudioEmitter namespace owner' }
$plugins.AuthoredAudioPlayerImpactRuntime = Plugin ([IO.File]::ReadAllText((Join-Path $root 'src/Presentation/EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs')))
$markerDeclaration = Methods AuthoredAudioCapture MarkOwnedAudioEmitterRegistered
function CurrentType($file,$id) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root $file)),$parse)
    $members = @($tree.GetRoot().Members[0].Members.Where({$_.Identifier.ValueText -ceq $id}))
    if ($members.Count -ne 1) { throw "Expected one $id in $file" }
    $members[0]
}
$deliveryFile = 'src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs'
$wire = CurrentType $deliveryFile AuthoredAudioDeliveryWire
$frame = @($wire.Members.Where({$_.Identifier.ValueText -ceq 'Frame'}))
$wireKinds = @($wire.Members.Where({'Event' -cin $_.Declaration.Variables.Identifier.ValueText -or 'ProjectileSite' -cin $_.Declaration.Variables.Identifier.ValueText}))
if ($frame.Count -ne 1 -or $wireKinds.Count -ne 2) { throw 'Expected delivery Frame and both opcode groups' }
$trace = CurrentType $deliveryFile Site7AudioTrace
$plugins.K7Inbox = CurrentType $deliveryFile AuthoredAudioDeliveryInbox
$roomReport = CurrentType 'src/Diagnostics/EtgMultiplayerRoomVisibilityDiagnostics.cs' RoomVisibilityDiagnosticReport
$sink = CurrentType 'src/Runtime/EtgPluginContext.cs' IEtgDiagnosticsSink
$plugins.GunFlow = CurrentType 'src/Presentation/EtgMultiplayerGunChildPresentation.cs' RemoteGunChildFlow
$gunRecord = $plugins.GunFlow.Members.Where({$_.Identifier.ValueText -ceq 'RemoteGunChildPresentation'})[0]
$gunLogSeconds = $plugins.GunFlow.Members.Where({$_.Declaration.Variables.Identifier.ValueText -ceq 'RemoteGunChildLogSeconds'})[0]
$gunMethods = (Methods GunFlow RetireRemoteGunChildPresentation,RetireRemoteGunChildRecord,RetireAllRemoteGunChildPresentations,LogRemoteGunChild,DescribeRemoteGunChild) -join [Environment]::NewLine
$gunPort = $plugins.GunChildPresentation.Members.Where({$_.Identifier.ValueText -ceq 'GunChildPort'})[0]
$portMembers = ($gunPort.Members.Where({$_.Identifier.ValueText -cin 'GunChildPort','Records','ScratchSlots','Retired','Log','Verbose' -or $_.Declaration.Variables.Identifier.ValueText -ceq 'owner'}) | ForEach-Object ToString) -join [Environment]::NewLine
$runtime = $plugins.AuthoredAudioPlayback
$runtimeMembers = foreach ($member in $runtime.Members) {
    if ($member.Identifier.ValueText -ceq 'DrainAuthoredAudioUplinkLaneCleanup') { break }
    if ($member.Declaration.Variables.Identifier.ValueText -cne 'Kick') { $member.ToString() }
}
$hostPorts = ($plugins.AuthoredAudioCapture.Members.Where({$_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost'}) | ForEach-Object ToString) -join [Environment]::NewLine
$product = @(
    Methods AuthoredAudioPlayerImpactRuntime MarkOwnedAudioEmitterRegistered
    Audio-Owner 'src/Presentation/EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs' 'AuthoredAudioBaselineDebtCore' 'authoredAudioBaselineDebt'
    Audio-Owner 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerAllocHooks.cs' 'AuthoredAudioHookSampleCore' 'authoredAudioHookSample'
    Slice TickSections 'private const int TickSlotSessionCount' 'private void BeginFloorTransitionTrace('
    Slice RoomVisibilityDiagnostics 'private static FieldInfo nativeCurrentlyVisible;' 'private void InitRoomVisibilityDiagnostics('
    Slice RoomVisibilityDiagnostics 'internal static Action RoomVisibilityRecordFault;' 'private string DescribeLocalFootprint('
    Methods RoomVisibilityDiagnostics DescribeVisibility,TickRoomVisibilityDiagnostic,SafeRoomName
    # Exactly the capture intervals used by test_r24_a_pickups.ps1.
    Slice AuthoredAudioCapture 'private const int AuthoredAudioObservationCapacity' 'private static readonly MethodInfo'
    Slice AuthoredAudioCapture 'private AuthoredAudioObservation[] authoredAudioObservations;' 'private static MethodInfo AuthoredAudioSite('
    Slice AuthoredAudioCapture 'private static void AuthoredAudioGunPostPrefix(' '// Install/probe diagnostics'
    Slice AuthoredAudioCapture 'private bool AuthoredAudioGunObservationValid(' 'public static IEnumerable<CodeInstruction>'
    Methods AuthoredAudioCapture CaptureAuthoredAudioOrigin,ClearProjectileAudioScope,ClearAuthoredAudioCapture
    $markerDeclaration
    ($plugins.AuthoredAudioCapture.Members.Where({$_.Declaration.Variables.Identifier.ValueText -ceq 'authoredPlayback'})[0]).ToString()
    $hostPorts
    Methods AuthoredAudioCapture TickAuthoredAudioPlayback,ClearAuthoredAudioPlayback
    Methods RoomVisibilityDiagnostics LogBoth
    # #3342/#3349 inserted a separate Site7 lifecycle before the installer; keep the original K7 fields.
    Slice AuthoredAudioPlayerImpactCapture 'private const int PlayerImpactStreamLimit' 'private sealed class ProjectileAudioBorrow'
    Methods AuthoredAudioPlayerImpactCapture PlayerImpactRefreshOrigin,PlayerImpactClearCaptureState,PlayerImpactCaptureImpact,PlayerImpactStreamFor,PlayerImpactEvictStream,PlayerImpactTickCapture
    Slice GullIntroPresentation 'private readonly Dictionary<GatlingGullIntroDoer, byte>' 'private static IEnumerable<CodeInstruction>'
    Methods GullIntroPresentation FinishGullIntroPresentation,ClearGullIntroPresentation,GullIntroLogError
    Slice GunChildPresentation 'private readonly Dictionary<int, RemoteGunChildFlow.RemoteGunChildPresentation>' 'internal struct GunChildPort'
    "internal struct GunChildPort { $portMembers }"
    Methods GunChildPresentation RetireAllRemoteGunChildPresentations
) -join [Environment]::NewLine

$cs = @'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
using GunChildPort = EtgMultiplayer.EtgMultiplayerPlugin.GunChildPort;
using UnityEngine;
using EtgMultiplayer;

namespace UnityEngine
{
    class Object
    {
        public static Action<Object> onDestroy;
        public static void Destroy(Object o) { if (onDestroy != null) onDestroy(o); }
        public static void Destroy(Object o, float delay) { throw new NotSupportedException("Site7 delayed destruction outside K7"); }
    }
    class AkGameObj : Component {}
    class Component : Object { public GameObject gameObject = new GameObject(); }
    class MonoBehaviour : Component {}
    class GameObject : Object
    {
        public string name;
        public Transform transform = new Transform();
        public Component source;
        public GameObject(string name = "") { this.name = name; }
        public int componentsAdded;
        public bool activeSelf = true;
        public T GetComponent<T>() where T : class { return source as T; }
        public T AddComponent<T>() where T : Component, new()
        {
            T component=new T(); component.gameObject=this; source=component; componentsAdded++; return component;
        }
    }
    struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
    }
    class Transform { public Vector3 position; }
    static class Time { public static int frameCount; public static float unscaledTime, realtimeSinceStartup; }
}
__EMITTER_NAMESPACE__
partial class K7AudioWithoutRuntime
{
    __MARKER_DECLARATION__
    public bool ArgumentsElided()
    {
        bool evaluated=false;
        MarkOwnedAudioEmitterRegistered(null, evaluated=true);
        return !evaluated;
    }
}
class Gun : Component { public PlayerController CurrentOwner; public int PickupObjectId; }
class PlayerController : Component { public RoomHandler CurrentRoom; public Gun CurrentGun; }
class Projectile : Component {}
class GameManager : Component
{
    public bool IsLoadingLevel;
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
class RoomHandler
{
    public bool IsVisible, m_currentlyVisible;
    public int visibility;
    public string GetRoomName() { return "room"; }
}
static class AccessTools
{
    public static int lookups;
    public static FieldInfo Field(Type t, string s) { lookups++; return t.GetField(s); }
}
static class BraveUtility { public static bool isLoadingLevel; }
class AIActor { public string EnemySwitchState; }
class EnemyState { public object authoredAudioLease; public int floor; public string guid; public AIActor actor; }
static class EnemyDatabase { public static AIActor GetOrLoadByGuid(string id) { return null; } }
class GatlingGullIntroDoer {} class tk2dSpriteAnimator {} class tk2dBaseSprite {}
class GunderfuryController {} class ParticleSystem {} class ParticleSystemRenderer {}
class AuthoredAudioEmitterLease {}
class AuthoredAudioJournal<T>
{
    public bool Reserve(ulong s) { return true; }
    public void Cancel(ulong s) {}
    public bool Complete(ulong s, T item) { return true; }
    public void Invalidate() {}
}
namespace EtgMultiplayer {
static class AuthoredAudioDeliveryWire
{
    __WIRE_TYPES__
    public static bool TryInspect(byte[] packet, byte revision, out Frame frame) { throw new NotSupportedException("Site7 packet tracing outside K7"); }
    public static Frame input;
    public static bool TryRead(byte[] packet, byte revision, out Frame frame) { frame=input; return true; }
}
class AuthoredAudioDeliveryInbox
{
    internal Site7AudioTrace Site7;
    readonly Queue<byte[]> playbackPrefix=new Queue<byte[]>();
    __RETIRE_PLAYBACK__
    public ulong Stream = 1;
    public bool Retire(ulong stream, ulong sequence) { return true; }
    public bool TryBorrowHead(out byte[] packet) { packet=null; return false; }
}
}
enum AKRESULT { AK_Success }
static class AkSoundEngine
{
    public static bool initialized=true;
    public static bool IsInitialized() { return initialized; }
    public static Action onPost, onStop;
    public static int posts, stops, unregisters;
    public static uint PostEvent(string name, GameObject go) { posts++; if (onPost != null) onPost(); return (uint)posts; }
    public static void StopPlayingID(uint id) { throw new NotSupportedException("Site7 playing ID outside K7"); }
    public static void StopAll(GameObject go) { stops++; if (onStop != null) onStop(); }
    public static AKRESULT RegisterGameObj(GameObject go) { return AKRESULT.AK_Success; }
    public static AKRESULT UnregisterGameObj(GameObject go) { unregisters++; return AKRESULT.AK_Success; }
    public static AKRESULT SetSwitch(string group, string name, GameObject go) { return AKRESULT.AK_Success; }
    public static AKRESULT SetObjectPosition(GameObject go, params float[] xyz) { return AKRESULT.AK_Success; }
}

namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin : TickSectionObserver.ITiming, TickSectionObserver.IHeapProbe, TickSectionObserver.IWindowOutput, IEtgDiagnosticsSink, AuthoredAudioPlaybackRuntime.IHost
{
    static EtgMultiplayerPlugin Instance;
    const byte ProtocolRevision = 255;
    bool IsClient=true, HasManualPeer=true, sessionStarted=true, hosting=false, verboseLogs=false;
    uint sessionEpoch=1, localOriginBinding=2;
    int mySlot=1, myFloor=1, hostFloorCounter=1;
    Guid wireSessionId=Guid.NewGuid();
    class Clock { public long ElapsedTicks; }
    Clock profileClock = new Clock();
    bool profileEnabled;
    int profileFrames;
    double ProfileSeconds(long ticks) { return ticks/1000.0; }
    Dictionary<string,double> profileTotals = new Dictionary<string,double>();
    List<string> lines = new List<string>();
    void LogBoth(string s) { lines.Add(s); }
    string DescribeLocalFootprint() { return ""; }
    string DescribeOcclusionMeasured(PlayerController pc) { return ""; }
    bool AuthoredAudioEnemyOwnerCurrent(AuthoredAudioEnemyOwner o, UnityEngine.Object src, int site) { return true; }
    bool AuthoredAudioEmitterOwnerCurrent(AuthoredAudioEmitterOwner o, GameObject go) { return true; }
    void ClearAuthoredAudioUplinkSend() {}
    void PruneAuthoredAudioLeaseIdentities() {}
    Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    AuthoredAudioDeliveryInbox authoredAudioInbox = new AuthoredAudioDeliveryInbox();
    class AuthoredAudioUplinkEndpoint { internal AuthoredAudioUplinkLane lane; }
    readonly Dictionary<int, AuthoredAudioUplinkEndpoint> authoredAudioUplinks = new Dictionary<int, AuthoredAudioUplinkEndpoint>();

    class Peer { internal uint originBinding; }
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    bool RemoteIdentityAdmitted(int slot, uint binding, Peer peer) { throw new NotSupportedException("K7 has no remote peers"); }
    bool EnsureAuthoredAudioDeliveryScope() { return true; }
    int ReinforcementAudioDisposition(AuthoredAudioDeliveryWire.Frame f) { return 0; }
    List<int> bossIntroPhaseSeen = new List<int>();


    __PRODUCT__

    static int checks;
    internal static void Check(bool ok, string what)
    {
        checks++;
        if (!ok) throw new Exception(what);
    }

    void Count(int repeats)
    {
        for (int i=0; i<repeats; i++)
        {
            long t=TickSectionBegin();
            profileClock.ElapsedTicks++;
            TickSectionEnd(0,t);
            t=WorldTickSectionBegin();
            profileClock.ElapsedTicks+=2;
            WorldTickSectionEnd(1,t);
        }
    }

    void Ticks(EtgMultiplayerPlugin other)
    {
        TickSectionsTailState t=tickTail;
        Check(t.tickSectionHeapFirstFrame==-1 && t.tickSectionHeapLastFrame==-1, "frame sentinels");
        Check(t.tickSectionSamples.Length==44 && t.tickSectionHistogram.Length==44*96 &&
              t.worldTickSamples.Length==18 && t.worldTickHistogram.Length==18*96, "slot dimensions");
        Check(t.tickSectionLine!=t.worldTickLine && t.tickSectionLine.Capacity==256 &&
              t.worldTickLine.Capacity==256 && t.tickSectionSamples!=other.tickTail.tickSectionSamples, "independent storage");
        Count(1);
        Check(t.tickSectionSamples[0]==0 && t.worldTickSamples[1]==0 && t.tickSectionHeapReads==0, "disabled profile");
        profileEnabled=true;
        Time.frameCount=10;
        Count(1024);
        ResetTickSectionWindow();
        long[] hist=t.tickSectionHistogram, world=t.worldTickHistogram;
        StringBuilder line=t.tickSectionLine, worldLine=t.worldTickLine;
        long start=GC.GetAllocatedBytesForCurrentThread();
        Count(10000);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0,"warmed 10000 count pairs allocated "+bytes+" bytes");
        Check(t.tickSectionSamples[0]==10000 && t.tickSectionTicks[0]==10000 &&
              t.tickSectionMaxTicks[0]==1 && hist[4]==10000 && TickSectionQuantile(0,0.95)==1, "tick counters");
        Check(t.worldTickSamples[1]==10000 && t.worldTickTicks[1]==20000 &&
              t.worldTickMaxTicks[1]==2 && world[96+8]==10000 && WorldTickQuantile(1,0.5)==2, "world counters");
        Check(t.tickSectionHeapReads==20000 && t.tickSectionHeapFirstFrame==10 &&
              t.tickSectionHeapFrames==1 && other.tickTail.worldTickSamples[1]==0, "heap window");
        Time.frameCount=11;
        long last=TickSectionBegin();
        profileClock.ElapsedTicks+=100;
        TickSectionEnd(43,last);
        WorldTickSectionEnd(17,profileClock.ElapsedTicks+1);
        Check(hist[hist.Length-1]==1 && world[17*96]==1 && t.tickSectionHeapLastFrame==11 &&
              t.tickSectionHeapFrames==2, "clamping and nested slot");
        ReportTickSections(10);
        ReportWorldTickSection(10);
        Check(lines.Count==64 && lines[0].StartsWith("TICKS window=") && lines[45].StartsWith("TICKSW window="), "reports");
        ResetTickSectionWindow();
        ResetTickSectionWindow();
        Check(t.tickSectionDetailLines==45 && t.worldTickDetailLines==19 && line==t.tickSectionLine &&
              worldLine==t.worldTickLine && hist==t.tickSectionHistogram && world==t.worldTickHistogram, "budget and reuse");
        Check(t.tickSectionHeapReads==0 && t.tickSectionHeapFirstFrame==-1 &&
              t.tickSectionHeapLastFrame==-1 && t.tickSectionHeapFrames==0 && t.tickSectionHeapProbeTicks==0, "reset heap");
        foreach (long[] a in new long[][] { hist, world, t.tickSectionSamples, t.tickSectionTicks, t.tickSectionMaxTicks,
            t.tickSectionHeapPositive, t.tickSectionHeapSigned, t.tickSectionHeapNegativeCalls,
            t.worldTickSamples, t.worldTickTicks, t.worldTickMaxTicks })
            Check(Array.TrueForAll(a, delegate(long n) { return n==0; }), "reset arrays");
        lines.Clear();
    }

    void Visibility(EtgMultiplayerPlugin other)
    {
        PlayerController player=GameManager.Instance.PrimaryPlayer;
        player.CurrentRoom=new RoomHandler();
        RoomProcessingScope scope;
        RoomProcessingEnterPrefix(player,out scope);
        PlayerEnterTransitionPrefix(player.CurrentRoom,true);
        TickRoomVisibilityDiagnostic();
        Check(scope==null && roomVisTail.roomVisDiagRing.Count==0 && lines.Count==0 &&
              AccessTools.lookups==0 && nativeCurrentlyVisible==null, "disabled visibility must not resolve metadata");
        RoomVisibilityDiagEnabledStatic=RoomVisibilityDiagnosticsEnabled=true;
        RoomProcessingEnterPrefix(player,out scope);
        PlayerEnterTransitionPrefix(player.CurrentRoom,true);
        RoomProcessingExitPostfix(scope,player,true);
        RoomProcessingFinalizer(scope);
        PlayerExitTransitionPrefix(player.CurrentRoom,false);
        Check(roomVisTail.roomVisProcessingEntries==1 && roomVisTail.roomVisProcessingExits==1 &&
              roomVisTail.roomVisTransitionsInScope==1 && roomVisTail.roomVisTransitionsOutOfScope==1 &&
              scopeDepth==0, "scope close exactly once");
        for (int i=0; i<30; i++) RecordRoomVisibility("g","abc");
        Check(roomVisTail.roomVisDiagRing.Count==32 && roomVisTail.roomVisDiagDropped==2 &&
              other.roomVisTail.roomVisDiagRing.Count==0, "bounded ring");
        TickRoomVisibilityDiagnostic();
        Check(AccessTools.lookups==1 && lines.Count==1 && lines[0].Contains("processing=1/1") &&
              roomVisTail.roomVisProcessingEntries==0 && roomVisTail.roomVisDiagDropped==0 &&
              roomVisTail.roomVisDiagRing.Count==0, "diagnostic flush");
        RoomVisibilityDiagEnabledStatic=RoomVisibilityDiagnosticsEnabled=false;
    }

    void Capture(EtgMultiplayerPlugin other)
    {
        PlayerController player=GameManager.Instance.PrimaryPlayer;
        Gun gun=new Gun { CurrentOwner=player, PickupObjectId=7 };
        player.CurrentGun=gun;
        gun.gameObject.source=gun;
        authoredAudioCaptureReady=authoredAudioGunHooksReady=authoredAudioGunEventReady=true;
        AuthoredAudioGunPostPrefix("Play_WPN_test",gun.gameObject,true);
        AuthoredAudioGunTenure first=authoredAudioGunTenures[gun];
        object lease=authoredAudioCaptureLease;
        Check(first.token==1 && authoredAudioObservationCount==1 &&
              audioCaptureTail.authoredAudioCaptureBinding==2 && audioCaptureTail.authoredAudioCaptureSlot==1, "gun capture");
        AuthoredAudioValidateGunTenures();
        Check(lease==authoredAudioCaptureLease && authoredAudioGunTenures[gun]==first, "stable binding");
        localOriginBinding++;
        AuthoredAudioValidateGunTenures();
        Check(lease!=authoredAudioCaptureLease && authoredAudioGunTenures.Count==0 &&
              audioCaptureTail.authoredAudioCaptureBinding==3 && authoredAudioObservationCount==0, "same slot rebind");
        AuthoredAudioOrigin origin;
        authoredAudioDuckLowerTenure=AuthoredAudioTenureForGun(gun,out origin);
        Check(authoredAudioDuckLowerTenure.token==2, "monotone tenure");
        gun.CurrentOwner=null;
        AuthoredAudioValidateGunTenures();
        Check(authoredAudioDuckLowerTenure==null && authoredAudioGunTenures.Count==0 &&
              audioCaptureTail.authoredAudioExpiredGunTenures.Count==0, "tenure expiry");
        gun.CurrentOwner=player;
        mySlot=2;
        CaptureAuthoredAudioOrigin();
        Check(audioCaptureTail.authoredAudioCaptureSlot==2 &&
              other.audioCaptureTail.authoredAudioCaptureBinding==0, "slot change and isolation");
        ClearAuthoredAudioCapture();
        ClearAuthoredAudioCapture();
        Check(audioCaptureTail.authoredAudioCaptureSlot==0 && audioCaptureTail.authoredAudioCaptureBinding==0 &&
              audioCaptureTail.authoredAudioGunTenureCounter==2, "capture reset retains token");
    }

    void Playback(EtgMultiplayerPlugin other)
    {
        authoredPlayback.VerifyPlayback(this, other.authoredPlayback, delegate { return authoredAudioNativePlaybackDepth; },
            delegate { return authoredAudioObservationCount; },
            delegate { AuthoredAudioGunPostPrefix("Play_WPN_test", GameManager.Instance.PrimaryPlayer.CurrentGun.gameObject,true); },
            TickAuthoredAudioPlayback, ClearAuthoredAudioPlayback);
    }

    void AudioMarker()
    {
        Check(new K7AudioWithoutRuntime().ArgumentsElided(), "omitted partial call elides arguments");
        GameObject target=new GameObject(), second=new GameObject();
        Check(second.AddComponent<OwnedAudioEmitter>().registered, "direct impact and kick emitters start registered");
        MarkOwnedAudioEmitterRegistered(null,true);
        MarkOwnedAudioEmitterRegistered(target,false);
        Check(target.source==null && target.componentsAdded==0, "unmark does not create");
        MarkOwnedAudioEmitterRegistered(target,true);
        OwnedAudioEmitter owned=target.GetComponent<OwnedAudioEmitter>();
        Check(owned!=null && owned.registered, "mark attaches registered component");
        MarkOwnedAudioEmitterRegistered(target,false);
        Check(!owned.registered, "unmark existing component");
        Action destroy=(Action)Delegate.CreateDelegate(typeof(Action), owned,
            typeof(OwnedAudioEmitter).GetMethod("OnDestroy",BindingFlags.NonPublic|BindingFlags.Instance));
        int stops=AkSoundEngine.stops, unregisters=AkSoundEngine.unregisters;
        destroy();
        Check(AkSoundEngine.stops==stops && AkSoundEngine.unregisters==unregisters, "unmarked destroy is silent");
        MarkOwnedAudioEmitterRegistered(target,true);
        Check(owned.registered && target.source==owned && target.componentsAdded==1, "remark reuses component");
        for (int i=0; i<1000; i++) { MarkOwnedAudioEmitterRegistered(target,false); MarkOwnedAudioEmitterRegistered(target,true); }
        long allocated=GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<10000; i++) { MarkOwnedAudioEmitterRegistered(target,false); MarkOwnedAudioEmitterRegistered(target,true); }
        Check(GC.GetAllocatedBytesForCurrentThread()==allocated && owned.registered && target.componentsAdded==1,
              "warmed 10000 marker pairs: no allocation or duplicate component");
        AkSoundEngine.initialized=false;
        destroy();
        AkSoundEngine.initialized=true;
        Check(!owned.registered && AkSoundEngine.stops==stops && AkSoundEngine.unregisters==unregisters, "uninitialized destroy");
        MarkOwnedAudioEmitterRegistered(target,true);
        bool ordered=false;
        AkSoundEngine.onStop=delegate { ordered=!owned.registered && AkSoundEngine.unregisters==unregisters; };
        destroy(); destroy();
        AkSoundEngine.onStop=null;
        Check(ordered && AkSoundEngine.stops==stops+1 && AkSoundEngine.unregisters==unregisters+1, "clear then stop then unregister exactly once");
        var order=new List<UnityEngine.Object>();
        UnityEngine.Object.onDestroy=order.Add;
        OwnedAudioEmitter.DestroyPools(new[] {target,null},new[] {null,second});
        UnityEngine.Object.onDestroy=null;
        Check(order.Count==2 && order[0]==target && order[1]==second, "impact pool destroyed before kick pool; skip null");
    }

    void Impacts(EtgMultiplayerPlugin other)
    {
        Projectile first=new Projectile(), oldest=new Projectile();
        GameObject emitter=new GameObject();
        PlayerImpactCaptureImpact("hit",emitter,first);
        Check(playerImpactGeneration==1 && playerImpactSendQueue.Peek().shotId==1 && playerImpactCaptureSlot==2, "impact origin");
        Time.unscaledTime+=0.25f;
        PlayerImpactTickCapture();
        Check(playerImpactSendQueue.Count==1, "stale boundary");
        Time.unscaledTime+=1;
        PlayerImpactTickCapture();
        Check(playerImpactSendStale==1 && playerImpactSendQueue.Count==0, "stale removal");
        PlayerImpactStreamFor(oldest);
        for (int i=2; i<256; i++) { Time.unscaledTime++; PlayerImpactStreamFor(new Projectile()); }
        PlayerImpactStreamFor(first);
        PlayerImpactStreamFor(new Projectile());
        Check(impactCaptureTail.playerImpactStreams.Count==256 && playerImpactStreamEvicted==1 &&
              impactCaptureTail.playerImpactStreams.ContainsKey(first) && !impactCaptureTail.playerImpactStreams.ContainsKey(oldest) &&
              other.impactCaptureTail.playerImpactStreams.Count==0, "least recently seen eviction");
        PlayerImpactCaptureImpact("hit",emitter,first);
        sessionEpoch++;
        PlayerImpactTickCapture();
        Check(playerImpactGeneration==2 && playerImpactSendQueue.Count==0 && impactCaptureTail.playerImpactStreams.Count==0 &&
              impactCaptureTail.playerImpactSendOriginChange==1, "epoch change");
        wireSessionId=Guid.NewGuid();
        PlayerImpactRefreshOrigin();
        myFloor++;
        PlayerImpactCaptureImpact("hit",emitter,first);
        Check(playerImpactGeneration==4 && playerImpactSendQueue.Peek().shotId==258 &&
              impactCaptureTail.playerImpactCaptureWire==wireSessionId &&
              impactCaptureTail.playerImpactCaptureFloor==myFloor, "wire and floor rebind");
        PlayerImpactClearCaptureState();
        PlayerImpactClearCaptureState();
        Check(impactCaptureTail.playerImpactSendOriginChange==2 && !playerImpactOriginKnown, "count drops once");
    }

    void Presentation(EtgMultiplayerPlugin other)
    {
        gullIntroTail.gullIntroVoices.Add(3,new GullIntroVoice());
        gullIntroTail.gullIntroVoicesCreated=gullIntroTail.gullIntroLandingShakes=1;
        GullIntroLogError("first");
        ClearGullIntroPresentation();
        Check(gullIntroTail.gullIntroVoices.Count==0 && !gullIntroTail.gullIntroErrorLogged &&
              gullIntroTail.gullIntroVoicesCreated==0 && gullIntroTail.gullIntroLandingShakes==0 &&
              gullIntroTail.gullIntroVoices!=other.gullIntroTail.gullIntroVoices, "gull teardown");
        remoteGunChildPresentations.Add(1,new RemoteGunChildFlow.RemoteGunChildPresentation());
        remoteGunChildPresentations.Add(2,new RemoteGunChildFlow.RemoteGunChildPresentation());
        RetireAllRemoteGunChildPresentations("end");
        RetireAllRemoteGunChildPresentations("again");
        Check(remoteGunChildPresentations.Count==0 && remoteGunChildRetired==2 &&
              gunChildTail.scratchGunChildSlots.Count==2 && other.gunChildTail.scratchGunChildSlots.Count==0, "child scratch");
    }

    public static int Run()
    {
        EtgMultiplayerPlugin p=Instance=new EtgMultiplayerPlugin(), other=new EtgMultiplayerPlugin();
        p.Ticks(other);
        p.Visibility(other);
        p.Capture(other);
        p.Playback(other);
        p.Impacts(other);
        p.Presentation(other);
        p.AudioMarker();
        return checks;
    }
}
}
'@

$playbackChecks = @'
    internal void VerifyPlayback(IHost host, AuthoredAudioPlaybackRuntime other, Func<int> depth, Func<int> observed, Action capture, Action tick, Action clear)
    {
        AuthoredAudioPlaybackTailState state=audioPlaybackTail;
        EtgMultiplayerPlugin.Check(float.IsPositiveInfinity(state.authoredAudioPlaybackPruneAt), "prune sentinel");
        AuthoredAudioDeliveryWire.Frame frame=new AuthoredAudioDeliveryWire.Frame {
            Sequence=1, Kind=AuthoredAudioDeliveryWire.Event, EmitterLease=7, Site=3, Name="Play_OBJ_crystal_shatter_01" };
        byte[] packet=new byte[1];
        Time.unscaledTime=5;
        EtgMultiplayerPlugin.Check(HoldAuthoredAudioPlayback(host,1,frame,packet) && state.authoredAudioPlaybackPruneAt==10 &&
              state.authoredAudioPlaybackOneShotExpiry[packet]==10, "one shot held");
        List<byte[]> frames=authoredAudioPlaybackHold[7];
        Time.unscaledTime=9;
        PruneExpiredAuthoredAudioOneShots();
        EtgMultiplayerPlugin.Check(authoredAudioPlaybackHeld==1 && other.audioPlaybackTail.authoredAudioPlaybackOneShotExpiry.Count==0, "not due");
        Time.unscaledTime=10;
        PruneExpiredAuthoredAudioOneShots();
        EtgMultiplayerPlugin.Check(authoredAudioPlaybackHeld==0 && authoredAudioPlaybackHoldOrder.Count==0 &&
              state.authoredAudioPlaybackOneShotExpiry.Count==0 && float.IsPositiveInfinity(state.authoredAudioPlaybackPruneAt) &&
              state.authoredAudioPlaybackEmptyHold==frames, "expiry boundary and list recycle");
        EtgMultiplayerPlugin.Check(HoldAuthoredAudioPlayback(host,1,frame,packet) && authoredAudioPlaybackHold[7]==frames, "hold reuse");
        byte[] picked;
        EtgMultiplayerPlugin.Check(TryTakeAuthoredAudioPlayback(out picked) && picked==packet, "take");
        state.authoredAudioPlaybackHeldPacket=picked;
        ReholdAuthoredAudioPlayback(7,picked);
        EtgMultiplayerPlugin.Check(state.authoredAudioPlaybackHeldPacket==null && !TryTakeAuthoredAudioPlayback(out picked), "retry delay");
        Time.unscaledTime=11;
        Time.frameCount++;
        AuthoredAudioDeliveryWire.input=frame;
        bool guarded=false, deferred=false;
        AkSoundEngine.onPost=delegate {
            guarded=authoredAudioPlaybackBusy && depth()==1 &&
                    state.authoredAudioPlaybackHeldPacket==null && state.authoredAudioPlaybackOneShotExpiry.Count==0;
            capture();
            tick();
            clear();
            deferred=authoredAudioPlaybackCleanup.Count==1 && AkSoundEngine.stops==0;
        };
        AkSoundEngine.onStop=delegate {
            if (AkSoundEngine.stops==1) clear();
        };
        tick();
        AkSoundEngine.onPost=AkSoundEngine.onStop=null;
        EtgMultiplayerPlugin.Check(guarded && deferred && observed()==0 &&
              depth()==0 && AkSoundEngine.posts==1, "reentrant playback no echo");
        EtgMultiplayerPlugin.Check(AkSoundEngine.stops==1 && AkSoundEngine.unregisters==1 && !authoredAudioPlaybackBusy &&
              !authoredAudioPlaybackCleaning && authoredAudioPlaybackCleanup.Count==0, "cleanup reentry");
        HoldAuthoredAudioPlayback(host,1,frame,packet);
        clear();
        clear();
        EtgMultiplayerPlugin.Check(state.authoredAudioPlaybackOneShotExpiry.Count==0 && float.IsPositiveInfinity(state.authoredAudioPlaybackPruneAt) &&
              state.authoredAudioPlaybackHeldPacket==null && authoredAudioPlaybackHeld==0 &&
              authoredAudioPlaybackHoldRetries.Count==0 && AkSoundEngine.stops==1, "idempotent clear");
    }
'@

$oldWorld,$oldAlloc,$oldDetail = $env:ETGM_TICK_WORLD,$env:ETGM_TICK_ALLOC,$env:ETGM_TICK_DETAIL_LINES
try {
    $env:ETGM_TICK_WORLD = $env:ETGM_TICK_ALLOC = '1'
    $env:ETGM_TICK_DETAIL_LINES = '400'
    $cs = $cs.Replace('__EMITTER_NAMESPACE__',$emitterNamespace.ToString()).Replace('__MARKER_DECLARATION__',$markerDeclaration)
    $cs = $cs.Replace('__WIRE_TYPES__', ((@($wireKinds)+$frame | ForEach-Object ToString) -join [Environment]::NewLine)).Replace('__RETIRE_PLAYBACK__',(Methods K7Inbox RetirePlayback))
    $upEmitter = CurrentType 'src/Presentation/EtgMultiplayerAuthoredAudioPlayback.cs' AuthoredAudioUplinkEmitter
    $upLane = CurrentType 'src/Presentation/EtgMultiplayerAuthoredAudioPlayback.cs' AuthoredAudioUplinkLane
    $runtimeCode = "namespace EtgMultiplayer { $upEmitter $upLane internal sealed class AuthoredAudioPlaybackRuntime { " + ($runtimeMembers -join [Environment]::NewLine) + [Environment]::NewLine + $playbackChecks + " } }"
    $gunCode = "namespace EtgMultiplayer { internal static class RemoteGunChildFlow { $gunLogSeconds $gunRecord $gunMethods } }"
    $diagnosticsCode = "namespace EtgMultiplayer { $sink $roomReport $trace }"
    $tickCode = "namespace EtgMultiplayer { $tickObserver }" + [Environment]::NewLine +
        "namespace EtgMultiplayer { internal static class FloorTransitionTrace { $($floorState[0]) } }"
    Add-Type -TypeDefinition ($cs.Replace('__PRODUCT__',$product) + [Environment]::NewLine + $counterSource + [Environment]::NewLine + $tickCode + [Environment]::NewLine + $runtimeCode + [Environment]::NewLine + $gunCode + [Environment]::NewLine + $diagnosticsCode) -CompilerOptions '/langversion:5','/optimize+','/warn:0'
    $checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
    Write-Host "PASS K7: 7 holders; 50 moved; 108 -> 65 historical direct (-43); physical after P2=$physicalAfter; $checks runtime checks; warmed 10000 Tick+WorldTick pairs: 0 B; warmed 10000 marker pairs: 0 B"
} finally {
    $env:ETGM_TICK_WORLD,$env:ETGM_TICK_ALLOC,$env:ETGM_TICK_DETAIL_LINES = $oldWorld,$oldAlloc,$oldDetail
}
