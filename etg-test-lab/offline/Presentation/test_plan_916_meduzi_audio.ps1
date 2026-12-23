# PowerShell 7. Compile product slices in memory, no game, network or build output.
$ErrorActionPreference = 'Stop'
function Source($name) {
    $found = @(Get-ChildItem -LiteralPath (Join-Path ((Join-Path $PSScriptRoot '../../..')) src) -Recurse -File -Filter "EtgMultiplayer$name.cs")
    if ($found.Count -ne 1) { throw "Expected one EtgMultiplayer$name.cs" }
    [IO.File]::ReadAllText($found[0].FullName)
}
function Part($s,$start,$end) {
    $i = $s.IndexOf($start,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $s.IndexOf($end,$i,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $end" }
    $s.Substring($i,$j-$i)
}
$body = Source MeduziBodyAnimation
. (Join-Path $PSScriptRoot '../World/test_v8_c1_environment_attribution.ps1')
$boss = (Source Bosses).Replace('bossesState.','') # Project to flat fixture fields
$bank = Source MeduziAudio
$visual = Source MeduziVisuals
$capture = Source AuthoredAudioCapture
$playback = Source AuthoredAudioPlayback
$delivery = Source AuthoredAudioDelivery
$journal = Source AuthoredAudioJournal
$protocol = Source Protocol
$constants = [regex]::Matches($protocol,'public const \w+ (Revision|CompatibilityRevision|EnvelopeSize|DatagramBudget|MaxInnerPayload|Magic) = [^;]+;').Value -join ' '
if ([regex]::Matches($visual,'InstallMeduziBankAudio\(harmony\)').Count -ne 1 -or
    $visual.IndexOf('InstallMeduziBankAudio(harmony)') -gt $visual.IndexOf('InstallMeduziCorpseHooks(harmony)') -or
    $bank -match 'MeduziBossMusicPostfix|SwitchToBossMusic' -or
    $visual + $body + $boss -match 'AkSoundEngine\.PostEvent\(|PostAuthoredAudio\(') { throw 'Unexpected second audio channel' }
if ((Source ModEnemyLifecycle) -notmatch 'BuryEnemyId\(id\);[\s\S]{0,400}DropMeduziRoot\(id\);' -or
    $boss -notmatch 'ClearMeduziVisuals\(\);' -or $visual -notmatch 'ClearMeduziAnimations\(\);' -or
    (Source MeduziAnimation) -notmatch 'ClearMeduziBodyAnimations\(\);') { throw 'Missing teardown' }

# Stubs supply Unity, native call counting and a registered roster/emitter.
# The capture call, site resolution, journal, packet codec, inbox, playback and
# intro/lease operations below are product code. The peer adapter is loopback.
$code = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using EtgMultiplayer;

namespace UnityEngine {
    public class Object {}
    public class Component : Object {
        public AIActor aiActor;
        public Transform transform;
        public GameObject gameObject;
        public T GetComponentInParent<T>() where T:class { return aiActor as T; }
        public T GetComponent<T>() where T:class,new() { return new T(); }
    }
    public class Transform { public Transform parent; }
    public class GameObject { public string name; public Vector3 transform = new Vector3(); }
    public class Vector3 { public Vector3 position { get { return this; } } public float x,y,z; }
}
public class GenericIntroDoer : Component {}
public class MeduziIntroDoer {}
public class AIBulletBank : Component {}
public class AudioAnimatorListener : Component {}
public class Gun {}
public class AIActor : Component {
    public AIAnimator aiAnimator = new AIAnimator();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public string EnemyGuid = "c367f00240a64d5d9f3c26484dc35833";
    public AIActor CompanionOwner;
    public AIActor healthHaver { get { return this; } }
    public bool IsDead, HasHealthBar;
}
public class AIAnimator {
    public bool enabled, idle=true;
    public bool IsIdle(){ return idle; }
    public string OverrideIdleAnimation, OverrideMoveAnimation;
}
public class tk2dSpriteAnimationClip {
    public string name="intro"; public int[] frames = new int[50];
}
public class tk2dSpriteAnimator : Component {
    public tk2dSpriteAnimator Library { get { return this; } }
    public tk2dSpriteAnimationClip[] clips = {new tk2dSpriteAnimationClip()};
    public tk2dSpriteAnimationClip CurrentClip;
    public bool MuteAudio, ignoreTimeScale, enabled, throwStop;
    public int plays,stops; public float ClipFps;
    public void Stop(){ stops++; if(throwStop) throw new InvalidOperationException(); CurrentClip=null; }
    public void Play(tk2dSpriteAnimationClip clip,float t,float fps,bool reset){
        if(!MuteAudio) throw new Exception("audible local intro");
        plays++; CurrentClip=clip;
    }
}
$(Source MeduziIntroCore)

namespace EtgMultiplayer {
    using MeduziAnimationSample = global::Plan916Plugin.MeduziAnimationSample;
    // Use the real standalone storage and teardown; the count is fixture-only.
    $(Part (Source MeduziReplayCore) 'internal sealed class MeduziReplayCore' 'internal void TickUnderwater')
        internal int SampleCount { get { return meduziUnderwaterSamples.Count + meduziUnitySamples.Count; } }
    }
}

public static class Plan916 {
    static Plan916Plugin fixture = new Plan916Plugin();
    public static void Run(){ fixture.Check(); }
}
// Project the playback host members this production method actually consumes.
public interface IHost {
    $(Part $playback 'void BeginNative();' 'bool SetSwitch')
    $(Part $playback 'void Log(string message);' 'int UplinkTotal();')
}
public class Plan916Plugin : IHost {
    $((Get-C1Members $capture @('BeginNative','EndNative','Log') | ForEach-Object { $_.Replace('EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.', 'IHost.') }) -join [Environment]::NewLine)
    static Plan916Plugin Instance;
    static List<string> calls = new List<string>();
    static class AkSoundEngine {
        public static uint PostEvent(string name,GameObject emitter){
            if(authoredAudioNativePlaybackDepth!=1) throw new Exception("unprotected native call");
            calls.Add(name); return 42;
        }
    }
    class EnemyState { public AIActor actor; public int frameIndex=17,clipIndex=0,wireId=1,floor=1;
        public string guid; public object authoredAudioLease=new object(); public float clipFps=15; public bool clientTerminal; }
    class BossFrame { public int id=1,flags=1; }
    class Mathf { public static int Clamp(int n,int a,int b){return Math.Min(b,Math.Max(a,n));} }
    class EnemyChildPlayback { public static void Seek(tk2dSpriteAnimator a,int frame,bool fire){if(fire)throw new Exception();} }
    bool clientBossIntro, hosting=true;
    bool IsClient { get {return !hosting;} }
    $(Part $boss 'private readonly MeduziIntroCore' '// #236 C4')
    Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    $(Part (Source MeduziAnimation) 'internal sealed class MeduziAnimationSample' 'private readonly Dictionary<int, uint> meduziAnimationSequences')
    object meduziBodyBehaviorScope;
    void LogBoth(string message){}
    $(Part $body 'private sealed class MeduziBodyReplay' 'private void InstallMeduziBodyAnimationHooks')
    $(Part $body 'private MeduziBodyReplay MeduziBodyReplayFor' 'private void HandleMeduziBodyAnimation')
    $(Get-C1Members $body 'ClearMeduziBodyAnimations')
    // Real intro and full boss teardown, with inert adapters for unrelated subsystems.
    $(Part $boss 'private void TryStartClientMeduziIntro' 'private void TickBossCameraLease')
    $(Part $boss 'private void ClearBossState()' 'internal bool IsClientOfficegeonBossDefeated')
    class tk2dBaseSprite {}
    class Material {}
    $(Part $visual 'private sealed class MeduziVisualState' 'private void HandleMeduziVisual')
    $(Part $visual 'private sealed class MeduziPendingVisual' 'private void EnsureMeduziShooterVisual')
    $(Part $visual 'private void ClearMeduziVisuals()' ([string][char]10+'    }'))
    $(Part (Source MeduziAnimation) 'private void ClearMeduziAnimations()' ([string][char]10+'    }'))
    class Time { public static float unscaledTime,timeScale; }
    class BraveTime { public static void ClearMultiplier(object o){} }
    internal struct IntVector2 { public static IntVector2 Zero; }
    class CameraController {
        public int OverridePosition; public float CurrentZoomScale; public bool ManualControl;
        public void SetManualControl(bool m,bool reset=false){ManualControl=m;}
        public void StartTrackingPlayer(){} public void StopTrackingPlayer(){}
    }
    class GameManager {
        public static GameManager Instance=new GameManager();
        public static bool IsBossIntro,HasInstance=true;
        public CameraController MainCameraController=new CameraController();
        public bool PreventPausing;
        public GameManager PrimaryPlayer {get{return this;}}
        public string input;
        public void SetInputOverride(string key){input=key;}
        public void ClearInputOverride(string key){if(input==key)input=null;}
    }
    internal class Minimap {
        public static Minimap Instance=new Minimap();
        public bool TemporarilyPreventMinimap;
        public void ToggleMinimap(bool on){}
    }
    class GameUIRoot {
        public static GameUIRoot Instance=new GameUIRoot();
        public GameUIRoot bossController; public void EndBossPortraitEarly(){}
        public void ToggleLowerPanels(bool a,bool b,string k){}
        public void HideCoreUI(string k){} public void ShowCoreUI(string k){}
    }
    $(Part (Source BossRoomViewLeaseCore) 'internal sealed class BossRoomViewLeaseCore' ([string][char]10+'}'))
    readonly BossRoomViewLeaseCore bossRoomViewLease = new BossRoomViewLeaseCore();
    $(Part (Source AllocHooks) 'private sealed class AuthoredAudioHookSampleCore' 'private static long AllocNow()')
    bool personalPauseActive,clientOldKingIntroStarted,bossSavedPreventPausing,zoom;
    string clientOldKingIntroClip,OldKingGuid="oldking";
    int ZoomLeaseBossIntro,clientBossIntroFrames,bossCameraLeaseAppliedPosition,bossCameraLeaseSavedPosition,bossSequence;
    float bossSavedZoomTarget,bossSavedZoomCurrent,bossReceivedAt;
    bool bossCameraLeaseApplied,bossCameraLeaseSavedManual,bossHostManualCamera,bossHostLockToRoom,
         bossHostPitTilesBlocked,bossHostSpotlight,bossHostBlankLimited;
    object gameObject,bossBarRoom,bossPitTilesAppliedRoom;
    Dictionary<int,object> bossIntroSprites=new Dictionary<int,object>();
    void EndPersonalBook(){} void HandoffPersonalPause(){} float LocalZoomBaselineTarget(){return 1;}
    void AcquireZoomLease(int id,CameraController camera){zoom=true;}
    void ReleaseZoomLease(int id,CameraController camera,bool a,bool b){zoom=false;}
    void ReleaseBossCombatViewLease(GameManager gm,bool a){} void DestroyBossIntroActors(int id){}
    void ApplyBossRoomPitTiles(object room,bool on){}
    void ClearDragunHeadFocus(){} HashSet<int> clientBossFocus=new HashSet<int>();
    HashSet<int> bossIntroMotions=new HashSet<int>();
    void ClearSilentBossIntros(){} void ClearHostBossState(){} void ResetTerminalCoordination(){}
    void ClearPastScene(){} void ClearClientPilotPastPlay(){} void ClearBossDeathView(){} void ClearBossChildren(){}
    void ClearGunonReplays(){} void ClearGuideReplays(){} void ClearConvictReplays(){} void ClearHelicopterDeaths(){}
    void ClearGullIntroPresentation(){} void ClearBossMusicState(){} void ClearBossDialogues(){}
    void ClearBossActorVisuals(){} void ClearLichCosmic(){} void ResetCameraZoomLeases(){} void ClearBossBars(){}
    void ClearClientDragunSpotlight(){} void ClearClientDemonWallPlay(){} void ClearClientBossArenaPlay(){}
    void ClearClientBossBlankLimiter(){} void ClearMeduziCorpses(){} void ClearMeduziProjectileVisuals(){}
    // Independent collection stand-ins for each registry cleared by the real reset.
    $(('bossIntroMaterialLogged bossSendNoBarLogged bossSendSeenIds bossIntroMaterialUnavailableLogged bossIntroNoMaterialLogged bossIntroFlagsSeen bossBarSignature bossBarHealth bossFrames incomingBossFrames shownBossPortraits clientBossPlayCandidates clientGunjurerSpins clientMeduziStoneWaves meduziEventSeen meduziPendingEvents meduziAnimationSequences meduziCommandSequences meduziAnimationLogs meduziUnityPoses'.Split(' ') | ForEach-Object { "HashSet<int> $_ = new HashSet<int>();" }) -join ' ')
    $(Part $bank 'public static uint MeduziBankPostEvent' 'public static void MeduziBankAudioSwitchPostfix')
    $(Part $capture 'private struct AuthoredAudioObservation' 'private sealed class AuthoredAudioGunTenure')
    $(Part $capture 'private struct AuthoredAudioOrigin' 'private static readonly MethodInfo AuthoredAudioNativePost')
    $(Part $capture 'private static void AuthoredAudioBeginNativePlayback' 'public static IEnumerable<CodeInstruction> AuthoredAudioSiteTranspiler')
    $(Part $capture 'private struct ProjectileAnimationCall' 'private static bool IsQuarantinedAuthoredAudioSource')
    $(Part $capture 'private static AIActor AuthoredAudioSourceActor' 'private bool AuthoredAudioEnemyOwnerCurrent')
    $(Part $capture 'private void ObserveAuthoredAudio' 'private AuthoredAudioObservation[] CopyAuthoredAudioObservations')
    $(Part $playback 'private bool AuthoredAudioPlaybackPostEvent' 'private bool AuthoredAudioPlaybackSetSwitch')
    class AuthoredAudioEmitterLease {}
    class EnemyChildSlotTable { public string[] paths; }
    EnemyChildSlotTable EnemyChildTableFor(string guid){ return null; }
    static string EnemyChildPath(Transform a,Transform b){ return null; }
    static bool AuthoredAudioTraceAll(){return false;}
    static bool IsQuarantinedAuthoredAudioSource(UnityEngine.Object o){return false;}
    static bool authoredAudioFastClient,authoredAudioGunHooksReady;
    $((Get-C1Members $capture 'authoredAudioNativePlaybackDepth') -join [Environment]::NewLine)
    bool sessionStarted=true;
    int authoredAudioTraceLines,hostFloorCounter=1,authoredAudioRefused;
    const int AuthoredAudioNameLimit=256; const byte AuthoredAudioObservationEvent=1;
    uint sessionEpoch=1; Guid wireSessionId=Guid.NewGuid(); object authoredAudioCaptureLease=new object();
    readonly AuthoredAudioPostScopeCore authoredAudioPostScope = new AuthoredAudioPostScopeCore();
    AuthoredAudioJournal<AuthoredAudioObservation> authoredAudioJournal=new AuthoredAudioJournal<AuthoredAudioObservation>();
    AuthoredAudioOrigin CaptureAuthoredAudioOrigin(){return new AuthoredAudioOrigin{plugin=this,lease=authoredAudioCaptureLease,epoch=1,floor=1,wire=wireSessionId};}
    bool TryGetUniqueAudioEnemy(AIActor a,out EnemyState state){state=enemyStates[1];return a==state.actor;}
    static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(GameObject e){return new AuthoredAudioEmitterOwner{lease=e,emitter=e};}
    bool AuthoredAudioEnemyOwnerCurrent(AuthoredAudioEnemyOwner o,UnityEngine.Object s,int site){return o.actor==enemyStates[1].actor;}
    bool AuthoredAudioEnemyOwnerConflictedDuringPost(AuthoredAudioEnemyOwner o){return false;}
    bool AuthoredAudioEmitterOwnerCurrent(AuthoredAudioEmitterOwner o,GameObject e){return o.emitter==e;}
    bool AuthoredAudioObservationAdmitted(AuthoredAudioObservation o){return o.owner.state!=null && o.emitterOwner.lease!=null;}
    void PublishAuthoredAudioObservation(AuthoredAudioObservation o){}
    void AuthoredAudioObserveGunPost(string n,GameObject e){throw new Exception("lost owner");}
    static void Require(bool ok,string why){if(!ok)throw new Exception(why);}
    public void Check(){
        Instance=this;
        AIActor a=new AIActor(); GameObject e=new GameObject(); a.gameObject=e;
        tk2dSpriteAnimator root=a.spriteAnimator;root.aiActor=a;root.gameObject=e;
        EnemyState st=enemyStates[1]=new EnemyState{actor=a,guid=a.EnemyGuid};
        BossFrame frame=new BossFrame();
        BeginClientBossIntro();
        TryStartClientMeduziIntro(frame,a);
        root.enabled=true; a.aiAnimator.enabled=true; a.aiAnimator.idle=false;
        Require(!ApplyMeduziRootFrame(1,st,root,root.clips[0]) && root.plays==0 && !root.MuteAudio,"host visual replay");
        a.aiAnimator.idle=true;
        Component intro=new GenericIntroDoer{aiActor=a}, bank=new AIBulletBank{aiActor=a};
        string[] names={"Play_UI_boss_intro_01","Play_VO_gorgun_laugh_02","Play_ENM_gorgun_dive_02",
            "Play_ENM_gorgun_breech_02","Play_ENM_gorgun_dive_02","bank","bank"};
        MeduziBankPostEvent(names[0],e,intro);
        for(int i=1;i<=4;i++)PostAuthoredAudio(names[i],e,root,i==4?2:1);
        for(int i=5;i<names.Length;i++)MeduziBankPostEvent(names[i],e,bank);
        Require(string.Join(",",calls.ToArray())==string.Join(",",names) && authoredAudioJournal.Count==names.Length,"single host post + capture");
        // The real W2 wrapper must restore both TLS slots before replay takes over.
        foreach (string field in new[]{"projectileAnimationCall","authoredAudioNativePlaybackDepth"}) {
            var info=typeof(Plan916Plugin).GetField(field,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            Require(info!=null && info.IsDefined(typeof(ThreadStaticAttribute),false),"missing thread-local "+field);
        }
        Require(!projectileAnimationCall.active && authoredAudioNativePlaybackDepth==0,"native scope restored");
        hosting=false; calls.Clear();
        TryStartClientMeduziIntro(frame,a);TryStartClientMeduziIntro(frame,a);
        Require(root.MuteAudio && root.plays==1 && root.ignoreTimeScale,"intro lease");
        MeduziBankPostEvent(names[0],e,intro);MeduziBankPostEvent("bank",e,bank);
        Require(calls.Count==0,"client echoed bank/intro");
        var inbox=new AuthoredAudioDeliveryInbox(); byte[] ack,packet;
        const byte rev=WireProtocol.Revision;
        Require(inbox.Receive(AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame{Stream=1},rev),rev,out ack),"open");
        ulong seq;AuthoredAudioObservation o;
        while(authoredAudioJournal.TryPeek(out seq,out o)){
            packet=AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame{Kind=1,Stream=1,Sequence=seq,CaptureSequence=seq,
                OwnerLease=1,EmitterLease=1,OwnerId=1,Guid=o.owner.guid,Name=o.eventName,Site=o.site},rev);
            Require(inbox.Receive(packet,rev,out ack) && inbox.Receive(packet,rev,out ack),"duplicate delivery");
            Require(authoredAudioJournal.Acknowledge(seq),"journal ack");
        }
        while(inbox.TryBorrowHead(out packet)){
            AuthoredAudioDeliveryWire.Frame f;
            Require(AuthoredAudioDeliveryWire.TryRead(packet,rev,out f) && inbox.Retire(1,f.Sequence),"retire");
            Require(AuthoredAudioPlaybackPostEvent(this,f.Name,e) && authoredAudioNativePlaybackDepth==0,"client replay");
            Require(inbox.Receive(packet,rev,out ack),"late duplicate");
        }
        Require(string.Join(",",calls.ToArray())==string.Join(",",names) && root.MuteAudio,"ordered client relay");
        var dive=root.CurrentClip=new tk2dSpriteAnimationClip{name="dive"};
        ApplyMeduziRootFrame(1,st,root,root.clips[0]);
        Require(!meduziIntroCore.Started && !root.MuteAudio && !root.ignoreTimeScale,"changed clip leaked intro");
        bool enabled=root.enabled;
        for(int tick=0;tick<3;tick++){
            TryStartClientMeduziIntro(frame,a);
            Require(root.CurrentClip==dive && root.plays==1 && !root.MuteAudio && root.enabled==enabled
                && !meduziIntroCore.Started,"same snapshot overwrote replacement");
        }
        root.enabled=true; a.aiAnimator.enabled=true;
        a.aiAnimator.idle=false;
        Require(ApplyMeduziRootFrame(1,st,root,dive) && root.MuteAudio,"combat handoff");
        EndClientMeduziIntro(); Require(root.MuteAudio,"stale end released combat");
        st.clientTerminal=true;
        Require(!ApplyMeduziRootFrame(1,st,root,dive) && !root.MuteAudio && meduziBodyReplays.Count==0,"death release");
        a.aiAnimator.idle=true;
        TryStartClientMeduziIntro(frame,a);Require(!root.MuteAudio,"terminal reacquired");
        st.clientTerminal=false;TryStartClientMeduziIntro(frame,a);
        Require(root.MuteAudio && root.plays==2,"death did not reset episode");
        root.enabled=false;
        ApplyMeduziRootFrame(1,st,root,root.clips[0]);
        for(int tick=0;tick<3;tick++){
            TryStartClientMeduziIntro(frame,a);
            Require(!root.enabled && !root.MuteAudio && !root.ignoreTimeScale && root.plays==2
                && !meduziIntroCore.Started,"same snapshot re-enabled root");
        }
        frame.flags=0; TryStartClientMeduziIntro(frame,a);
        frame.flags=1; TryStartClientMeduziIntro(frame,a);
        Require(root.MuteAudio && root.plays==3,"new intro did not start");
        AIActor other=new AIActor();
        MeduziBodyReplayFor(2,other).MuteRoot(other.spriteAnimator);
        meduziPendingBody[2]=new List<MeduziBodyCommand>();
        meduziBodyFacings[2]=new MeduziBodyFacing(); meduziBodyErrors.Add(2);
        meduziReplayCore.StoreUnderwater(2,new MeduziAnimationSample());
        meduziReplayCore.StoreUnity(2,new MeduziAnimationSample());
        Require(meduziReplayCore.SampleCount==2,"separate replay channels");
        meduziVisualState.meduziVisualFrames.Add(2, 1); bossFrames.Add(1);
        GameManager gm=GameManager.Instance;
        Require(other.spriteAnimator.MuteAudio && gm.PreventPausing && gm.input=="etgm-boss-intro"
            && GameManager.IsBossIntro && zoom,"reset preconditions");
        int stops=root.stops; root.throwStop=true;
        bossIntroMotions.Add(1);
        ClearBossState();
        Require(bossIntroMotions.Count==0,"boss intro motion cleanup");
        Require(root.stops==stops+1 && !root.MuteAudio && !root.ignoreTimeScale
            && !other.spriteAnimator.MuteAudio && !meduziIntroCore.Started,"throwing stop leaked lease");
        Require(!clientBossIntro && !gm.PreventPausing && gm.input==null && !GameManager.IsBossIntro && !zoom
            && !gm.MainCameraController.ManualControl && !Minimap.Instance.TemporarilyPreventMinimap,"pause/input cleanup");
        Require(meduziBodyReplays.Count==0 && meduziBodyFacings.Count==0 && meduziPendingBody.Count==0
            && meduziBodyErrors.Count==0 && meduziReplayCore.SampleCount==0 && meduziVisualState.meduziVisualFrames.Count==0
            && bossFrames.Count==0,"incomplete reset");
        root.throwStop=false; BeginClientBossIntro();
        root.MuteAudio=true; TryStartClientMeduziIntro(frame,a);DropMeduziRoot(1);
        Require(root.MuteAudio && !meduziIntroCore.Started,"preserve prior mute");
        root.MuteAudio=false; TryStartClientMeduziIntro(frame,a); root.enabled=false;
        Require(!ApplyMeduziRootFrame(1,st,root,root.clips[0]) && !root.MuteAudio && !meduziIntroCore.Started,"disabled root release");
    }
}
namespace EtgMultiplayer { static class WireProtocol { $constants } }
$($delivery.Substring($delivery.IndexOf('namespace EtgMultiplayer')))
$($journal.Substring($journal.IndexOf('namespace EtgMultiplayer')))
"@
$code = $code.Replace('EtgMultiplayerPlugin','Plan916Plugin')
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[Plan916]::Run()
'PASS #916 Meduzi: 7 host posts, 7 ordered client plays despite retransmits; same-snapshot guard, handoff, death, throwing Stop full reset and prior mute'
