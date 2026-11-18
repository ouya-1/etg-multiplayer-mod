#requires -Version 7
param([string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot) 'src'))
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerGullIntroPresentation.cs'))
$bosses = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerBosses.cs'))
function Member([string]$text, [string]$name) {
    $match = [regex]::Match($text, "(?ms)^        (?:private|public) (?:static )?\w+ $name(?:\([^)]*\))?\s*\{.*?^        \}")
    if (!$match.Success) { throw "Missing $name" }
    $match.Value
}
$track = Member $source 'TrackGullIntroPresentation'
$feathers = Member $bosses 'TrackGullFeatherPhase'
$presentation = foreach ($name in 'ApplyGullIntroPhase','PlayGullIntroClip','PumpGullIntroVoices') { Member $source $name }
$diagnostics = foreach ($name in 'BossIntroSpriteSnapshot','EmptyBossIntroSnapshot','FillBossIntroSnapshot','SnapshotBossIntroSprite','ClientGaugeMirrorRow','TryMirrorRows') { Member $bosses $name }
$portrait = [regex]::Match((Member $bosses 'TickBossSync'), '(?ms)(?<=ReportBossZoomWrite\(running.id, running.zoomTarget, running.zoomCurrent\);).*?(?=^            \})').Value
if (!$portrait.Contains('TriggerBossPortraitCR')) { throw 'Missing boss portrait dispatch' }
$dispatch = if ($source.Contains('void RecordGullDispatchedPhase(')) { Member $source 'RecordGullDispatchedPhase' } else { 'static void RecordGullDispatchedPhase(int phase,GatlingGullIntroDoer source) {}' }
$pack = [regex]::Match($bosses, '(?m)^\s*packet\[offset \+ 3\] = [^;]+;').Value
$unpack = [regex]::Match($bosses, '(?ms)^ +frame\.phase = [^\r\n;]*packet\[offset \+ 3\].*?(?=^ +frame\.hostManualCamera)').Value
$invalidPhase = [regex]::Match($bosses, '(?ms)^ +if \(((?:frame\.gullExecutedPhase > 12 \|\|.*?)?frame\.phase > \(\(frame\.flags & 8\) != 0 \? 14 : 6\)) \|\| frame\.health').Groups[1].Value
if (!$pack -or !$unpack -or !$invalidPhase) {throw 'Missing boss phase encoder, decoder or validation'}
$tests = @'
using System;
using System.Collections.Generic;
public sealed class GullPhaseReplayTests {
    class GatlingGullIntroDoer { public object landingShakeSettings = new object(); }
    static GullPhaseReplayTests Instance;
    bool hosting=true;
    Dictionary<GatlingGullIntroDoer,byte> gullDispatchedPhases=new Dictionary<GatlingGullIntroDoer,byte>();
    class Vector { public int position; } class GameObject { public Vector transform=new Vector(); }
    class AIActor { public Vector transform=new Vector(); public bool gull=true; public T GetComponent<T>() where T:new(){return new T();} }
    class BossFrame { public byte flags=9, phase, gullExecutedPhase; public int id=1, room; }
    class EnemyState { public string guid; }
    const string GullEnemyGuid="ec6b674e0acd4553b47ee94493d66422";
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    class tk2dSpriteAnimationClip { public string name; }
    class Animator {
        public bool enabled; public List<string> played = new List<string>();
        public tk2dSpriteAnimationClip GetClipByName(string name){return new tk2dSpriteAnimationClip{name=name};}
        public void Play(tk2dSpriteAnimationClip clip){played.Add(clip.name);} public void Stop(){} public void UpdateAnimation(float delta){}
    }
    class GullIntroVoice { public int id,phase=-1,clipMisses; public bool pumping; public float createdAt,delayedLandAt=-1; public GameObject go=new GameObject(); public Animator animator=new Animator(); }
    static class Time { public static float unscaledTime=1, unscaledDeltaTime=.1f; }
    class Camera {public void DoScreenShake(object settings, object origin){}}
    class GameManager {public static GameManager Instance=new GameManager(); public Camera MainCameraController=new Camera();}
    const float GullIntroDelayedLandSeconds=.8f;
    int gullIntroLandingShakes;
    void LogBoth(string text){}
    bool IsClient=true; const int GullFeatherPhase=11; const float GullIntroVoiceMaximumSeconds=40;
    Dictionary<int,byte> bossIntroPhaseSeen=new Dictionary<int,byte>();
    Dictionary<int,GullIntroVoice> gullIntroVoices=new Dictionary<int,GullIntroVoice>();
    bool IsGullIntroActor(AIActor actor){return actor.gull;}
    GullIntroVoice CreateGullIntroVoice(int id,AIActor actor){return gullIntroVoices[id]=new GullIntroVoice{id=id};}
    void FinishGullIntroPresentation(int id){gullIntroVoices.Remove(id);}
    void ResetGullIntroVoice(GullIntroVoice voice){voice.phase=-1;}
    void GullIntroLogError(string message){throw new Exception(message);}
    int bursts;
    void ReplayGullFeatherBurst(int id,AIActor actor){bursts++;}
    class GameUIRoot {
        public static GameUIRoot Instance=new GameUIRoot(); public Controller bossController=new Controller();
    }
    class Controller {
        public int started,ended;
        public object TriggerBossPortraitCR(object portrait){started++;return portrait;} public void EndBossPortraitEarly(){ended++;}
    }
    HashSet<int> shownBossPortraits=new HashSet<int>(); int bossPortraitsShown;
    int NetworkRoomKey(int room){return room;} void StartCoroutine(object routine){}
    void Portrait(BossFrame running,bool runningGull){object runningPortrait=new object(); PORTRAIT }
    struct Vector3 {public float x,y,z;}
    class tk2dSprite {
        public int spriteId; public Renderer renderer; public Transform transform=new Transform(); public Bounds GetBounds(){return new Bounds();}
    }
    class Renderer {public bool enabled;} class Bounds {public Vector3 size;} class Transform {public Vector3 position;}
    int mySlot; Dictionary<int,BossFrame> bossFrames=new Dictionary<int,BossFrame>();
    Dictionary<int,tk2dSprite> bossIntroSprites=new Dictionary<int,tk2dSprite>(), bossIntroGuns=new Dictionary<int,tk2dSprite>();
    Dictionary<int,object> bossIntroFeathers=new Dictionary<int,object>();
    MEMBERS
    static int failures;
    bool Decode(BossFrame frame, byte[] packet){
        for(int offset=12;offset<packet.Length;offset+=104){
            UNPACK
            return !(INVALID_PHASE);
        }
        return false;
    }
    static void Check(string name,bool ok){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)failures++;}
    static void Scenario(string name,byte first,byte dispatched,byte current,int landing,int expectedBursts,bool gull){
        var plugin=new GullPhaseReplayTests(); var actor=new AIActor{gull=gull}; var frame=new BossFrame();
        frame.phase=first; frame.gullExecutedPhase=first;
        plugin.TrackGullFeatherPhase(frame,actor);plugin.TrackGullIntroPresentation(frame,actor);
        frame.phase=current;frame.gullExecutedPhase=dispatched;
        for(int repeat=0;repeat<2;repeat++){plugin.TrackGullFeatherPhase(frame,actor);plugin.TrackGullIntroPresentation(frame,actor);}
        Check(name+" landing",plugin.gullIntroLandingShakes==landing);
        Check(name+" feather",plugin.bursts==expectedBursts);
        GullIntroVoice voice;
        int plucked=plugin.gullIntroVoices.TryGetValue(frame.id,out voice)?voice.animator.played.FindAll(clip=>clip=="awaken_plucked").Count:0;
        Check(name+" plucked audio clip",plucked==expectedBursts);
    }
    static void PortraitDispatch(){
        var plugin=new GullPhaseReplayTests(); var frame=new BossFrame{phase=12,gullExecutedPhase=11};
        var controller=GameUIRoot.Instance.bossController;
        plugin.Portrait(frame,true);
        Check("raw 12 before dispatch leaves portrait available",controller.started==0 && plugin.shownBossPortraits.Count==0);
        frame.gullExecutedPhase=12; plugin.Portrait(frame,true); plugin.Portrait(frame,true);
        Check("executed 12 starts portrait once",controller.started==1 && plugin.bossPortraitsShown==1);
        frame.phase=13; plugin.Portrait(frame,true);
        Check("raw exit ends portrait",controller.ended==1 && controller.started==1);
        frame.phase=3; frame.room=2; frame.gullExecutedPhase=0; plugin.Portrait(frame,false);
        Check("generic phase 3 starts portrait",controller.started==2);
    }
    static void DelayedLanding(byte executed,string expected){
        Time.unscaledTime=1;
        var plugin=new GullPhaseReplayTests(); var frame=new BossFrame{phase=7,gullExecutedPhase=7}; var actor=new AIActor();
        plugin.TrackGullIntroPresentation(frame,actor);
        var played=plugin.gullIntroVoices[frame.id].animator.played; played.Clear();
        frame.phase=executed; frame.gullExecutedPhase=executed; plugin.TrackGullIntroPresentation(frame,actor);
        Time.unscaledTime+=1; plugin.PumpGullIntroVoices(); plugin.PumpGullIntroVoices();
        string clips=string.Join(",",played);
        Check("phase 8 catch-up to "+executed+" then pump: "+clips,clips==expected);
    }
    static void Diagnostics(){
        var plugin=new GullPhaseReplayTests(); const int id=5; plugin.bossIntroSprites[id]=new tk2dSprite();
        plugin.bossFrames[id]=new BossFrame{phase=3}; ClientGaugeMirrorRow[] rows;
        var snapshot=plugin.SnapshotBossIntroSprite(id);
        Check("generic sprite snapshot raw phase",snapshot.phaseTracked && snapshot.phase==3);
        Check("generic mirror row raw phase",plugin.TryMirrorRows(id,out rows) && rows[0].phase==3);
        plugin.bossFrames.Remove(id); snapshot=plugin.SnapshotBossIntroSprite(id);
        Check("sprite without frame has unknown phase",!snapshot.phaseTracked && snapshot.phase==-1);
        Check("mirror without frame has unknown phase",plugin.TryMirrorRows(id,out rows) && rows[0].phase==-1);
    }
    static void Wire(byte expected, byte raw, params int[] executed){
        Instance=new GullPhaseReplayTests();var source=new GatlingGullIntroDoer();
        foreach(int phase in executed)RecordGullDispatchedPhase(phase,source);
        var frame=new BossFrame{phase=raw}; Instance.gullDispatchedPhases.TryGetValue(source,out frame.gullExecutedPhase);
        byte[] packet=new byte[12+104]; int offset=12; PACK
        frame=new BossFrame(); Instance.enemyStates[frame.id]=new EnemyState{guid=GullEnemyGuid};
        Check("dispatch and wire current="+raw+" watermark="+expected,Instance.Decode(frame,packet)&&frame.phase==raw&&frame.gullExecutedPhase==expected);
    }
    static void Scope(string guid,byte flags,byte encoded,bool expected,string label){
        var plugin=new GullPhaseReplayTests();var frame=new BossFrame{flags=flags};var packet=new byte[116];packet[15]=encoded;
        if(guid!=null)plugin.enemyStates[frame.id]=new EnemyState{guid=guid};
        Check(label,plugin.Decode(frame,packet)==expected);
    }
    public static int Run(){
        Wire(0,13,13); Wire(8,13,8,13); Wire(10,11,10); Wire(9,13,9,13,13); Wire(11,13,11,13); Wire(12,13,12,13); Wire(0,14,12,13,14);
        Scope("other",9,0x13,false,"other boss with shared material rejects high bits");
        Scope("other",1,0x13,false,"other boss without material rejects high bits");
        Scope("other",9,3,true,"other boss still accepts ordinary phase");
        Scope(null,9,0x13,false,"unidentified boss does not consume Gull extension");
        Scope(null,9,3,true,"unidentified ordinary frame remains valid");
        Scope(GullEnemyGuid,8,0x13,false,"Gull outside intro rejects high bits");
        Scope(GullEnemyGuid,9,0x43,false,"watermark cannot exceed current phase");
        Scenario("early skip",1,1,13,0,0,true);Scenario("countdown reached 11 before dispatch",8,10,11,1,0,true);
        Scenario("late skip after landing",8,9,13,1,0,true);Scenario("normal missed samples",1,12,13,1,1,true);
        Scenario("skip after actual feather",8,11,13,1,1,true);Scenario("other boss material",1,0,13,0,0,false);
        PortraitDispatch(); Diagnostics();
        DelayedLanding(8,"land_feathered"); DelayedLanding(10,"awaken_feathered"); DelayedLanding(11,"awaken_feathered,awaken_plucked");
        return failures;
    }
}
'@
$dispatch = $dispatch.Replace('EtgMultiplayerPlugin plugin', 'GullPhaseReplayTests plugin')
$members = (@($track,$feathers,$dispatch) + $presentation + $diagnostics) -join "`n"
Add-Type -TypeDefinition ($tests.Replace('MEMBERS',$members).Replace('PORTRAIT',$portrait).Replace('UNPACK',$unpack).Replace('PACK',$pack).Replace('INVALID_PHASE',$invalidPhase)) -IgnoreWarnings -WarningAction SilentlyContinue
$failures = [GullPhaseReplayTests]::Run()
$audio = Member ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyScriptAudio.cs'))).Replace('public static void EnemyScriptAudioPrefix','private static void EnemyScriptAudioPrefix') 'EnemyScriptAudioPrefix'
$routes = @'
using System;
public class Component {}
public class DraGunDeathController:Component {}
public class GunonDeathController:Component {}
public class AIActor {public object CompanionOwner;}
public class GameObject {
    public Component controller;
    public Component GetComponent(Type type){return controller!=null&&type.IsInstanceOfType(controller)?controller:null;}
}
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance=new EtgMultiplayerPlugin();
    bool enemyScriptAudioHookInstalled=true, hosting=true, IsClient;
    static int authoredAudioNativePlaybackDepth;
    const int AuthoredAudioNameLimit=128;
    static AIActor EnemyScriptAudioActor(GameObject obj){return new AIActor();}
    int forwarded;
    void CaptureEnemyScriptAudio(string name, AIActor actor,GameObject obj){forwarded++;}
    PREFIX
    public static int Run(){
        int failures=0;
        string[] names={"Play_BOSS_dragun_thunder_01","Play_BOSS_lichB_explode_01","Play_ANM_Gull_Shadow_01","Play_ANM_Gull_Flap_01","Play_UI_boss_intro_01","Play_BOSS_lichB_explode_01","Play_BOSS_dragun_thunder_01"};
        Component[] owners={new DraGunDeathController(),new GunonDeathController(),null,null,null,null,null};
        for(int index=0;index<names.Length;index++){
            int before=Instance.forwarded;
            EnemyScriptAudioPrefix(new object[]{names[index],new GameObject{controller=owners[index]}});
            bool ok=Instance.forwarded-before==(index<2?0:1);
            Console.WriteLine((ok?"PASS ":"FAIL ")+names[index]+" dedicated="+(owners[index]!=null));
            if(!ok)failures++;
        }
        return failures;
    }
}
'@
Add-Type -TypeDefinition ($routes.Replace('PREFIX',$audio)) -IgnoreWarnings -WarningAction SilentlyContinue
$failures += [EtgMultiplayerPlugin]::Run()
if ($failures) {exit 1}
