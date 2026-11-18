#requires -Version 7
param([string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot) 'src'))
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerGullIntroPresentation.cs'))
$bosses = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerBosses.cs'))
function Member([string]$text, [string]$name) {
    $match = [regex]::Match($text, "(?ms)^        private (?:static )?\w+ $name\([^)]*\)\s*\{.*?^        \}")
    if (!$match.Success) { throw "Missing $name" }
    $match.Value
}
$track = Member $source 'TrackGullIntroPresentation'
$feathers = Member $bosses 'TrackGullFeatherPhase'
$dispatch = if ($source.Contains('void RecordGullDispatchedPhase(')) { Member $source 'RecordGullDispatchedPhase' } else { 'static void RecordGullDispatchedPhase(int phase,GatlingGullIntroDoer source) {}' }
$pack = [regex]::Match($bosses, '(?m)^\s*packet\[offset \+ 3\] = [^;]+;').Value
$unpack = [regex]::Match($bosses, '(?ms)^ +frame\.phase = [^\r\n;]*packet\[offset \+ 3\].*?(?=^ +frame\.hostManualCamera)').Value
$invalidPhase = [regex]::Match($bosses, '(?ms)^ +if \(((?:frame\.gullExecutedPhase > 12 \|\|.*?)?frame\.phase > \(\(frame\.flags & 8\) != 0 \? 14 : 6\)) \|\| frame\.health').Groups[1].Value
if (!$pack -or !$unpack -or !$invalidPhase) {throw 'Missing boss phase encoder, decoder or validation'}
$tests = @'
using System;
using System.Collections.Generic;
public sealed class GullPhaseReplayTests {
    class GatlingGullIntroDoer {}
    static GullPhaseReplayTests Instance;
    bool hosting=true;
    Dictionary<GatlingGullIntroDoer,byte> gullDispatchedPhases=new Dictionary<GatlingGullIntroDoer,byte>();
    class Vector { public int position; } class GameObject { public Vector transform=new Vector(); }
    class AIActor { public Vector transform=new Vector(); public bool gull=true; }
    class BossFrame { public byte flags=9, phase, gullExecutedPhase; public int id=1; }
    class EnemyState { public string guid; }
    const string GullEnemyGuid="ec6b674e0acd4553b47ee94493d66422";
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    class Animator {public bool enabled; public void Stop(){}}
    class GullIntroVoice { public int id,phase=-1; public bool pumping; public float createdAt,delayedLandAt; public GameObject go=new GameObject(); public Animator animator=new Animator(); }
    static class Time { public static float unscaledTime=1; }
    bool IsClient=true; const int GullFeatherPhase=11; const float GullIntroVoiceMaximumSeconds=40;
    Dictionary<int,byte> bossIntroPhaseSeen=new Dictionary<int,byte>();
    Dictionary<int,GullIntroVoice> gullIntroVoices=new Dictionary<int,GullIntroVoice>();
    bool IsGullIntroActor(AIActor actor){return actor.gull;}
    GullIntroVoice CreateGullIntroVoice(int id,AIActor actor){return gullIntroVoices[id]=new GullIntroVoice{id=id};}
    void FinishGullIntroPresentation(int id){gullIntroVoices.Remove(id);}
    void ResetGullIntroVoice(GullIntroVoice voice){voice.phase=-1;}
    void GullIntroLogError(string message){throw new Exception(message);}
    List<int> phases=new List<int>(); int bursts;
    void ApplyGullIntroPhase(GullIntroVoice voice,AIActor actor,int phase){phases.Add(phase);}
    void ReplayGullFeatherBurst(int id,AIActor actor){bursts++;}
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
        Check(name+" landing",plugin.phases.FindAll(value=>value==9).Count==landing);
        Check(name+" feather",plugin.bursts==expectedBursts);
        Check(name+" plucked audio clip",plugin.phases.FindAll(value=>value==11).Count==expectedBursts);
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
        return failures;
    }
}
'@
$dispatch = $dispatch.Replace('EtgMultiplayerPlugin plugin', 'GullPhaseReplayTests plugin')
Add-Type -TypeDefinition ($tests.Replace('MEMBERS',"$track`n$feathers`n$dispatch").Replace('UNPACK',$unpack).Replace('PACK',$pack).Replace('INVALID_PHASE',$invalidPhase)) -IgnoreWarnings -WarningAction SilentlyContinue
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
