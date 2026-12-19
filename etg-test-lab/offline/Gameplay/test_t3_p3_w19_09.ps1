$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$flow = Get-Content -Raw (Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerBossDeath.cs')
$hostCode = Get-Content -Raw (Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMeduziCorpse.cs')
if ($flow -match 'partial class EtgMultiplayerPlugin' -or $flow -notmatch 'internal static class BossDeathPresentationFlow') { throw 'Flow owner' }
foreach ($anchor in 'GullOutroPort','gullOutroSources','gullOutroReplicas','gullOutroFinished','GullOutroTailState','GullSpriteTemplate','MeduziCorpseDeathPrefix','MeduziCorpseShatterPostfix','object.ReferenceEquals(p.body, body)','BeginPlayback(token, actor.gameObject, routine)') {
    if (!$hostCode.Contains($anchor)) {throw "Missing anchor: $anchor"}
}
# Exercise the production selector, generic reflection entry and watchdog, not a rewritten decision table.
# Only unrelated native cutscene bodies are substituted here.
$begin=$flow.IndexOf('        private static IEnumerator ReplayMeduziDeathShowRoutine')
$end=$flow.IndexOf('        private static IEnumerator WatchBossDeathShow')
if ($begin -lt 0 -or $end -le $begin) {throw 'Missing coroutine boundaries'}
$unrelated=@'
        private static IEnumerator ReplayMeduziDeathShowRoutine<T>(T p, AIActor a, int t, ushort id) where T:struct,INative { throw new NotImplementedException(); }
        private static IEnumerator ReplayRatBurrowDeathShowRoutine<T>(T p, AIActor a, int t) where T:struct,INative { throw new NotImplementedException(); }
        private static IEnumerator ReplayMechDeathShowRoutine<T>(T p, AIActor a, int t) where T:struct,INative { throw new NotImplementedException(); }
'@
$fixture=@'
namespace Dungeonator { internal class Stub {} }
namespace UnityEngine {
    public class GameObject { public int GetInstanceID(){return 17;} }
    public class Component {}
    public class MonoBehaviour : Component {}
    public struct Vector2 { public static Vector2 up {get{return new Vector2();}} }
}
namespace EtgMultiplayer {
    class Health { public bool ManualDeathHandling; }
    class AIActor {
        public Health healthHaver=new Health();
        public UnityEngine.GameObject gameObject=new UnityEngine.GameObject();
        public UnityEngine.Component controller;
        public UnityEngine.Component GetComponent(string name) { return controller!=null && controller.GetType().Name==name ? controller : null; }
        public T[] GetComponents<T>() where T:UnityEngine.Component { return new T[]{controller as T}; }
        public void StartCoroutine(IEnumerator r) { throw new Exception("Unexpected actor coroutine"); }
    }
    static class BraveTime { public static float DeltaTime {get{return 1f;}} }
    enum RetiringVisualReason { MissingEntry, Timeout, ClipDone }
    class BulletKingDeathController:UnityEngine.Component { public int entries; private void OnDeath() {++entries;} }
    class MegalichDeathController:BulletKingDeathController {}
    class UnknownDeathController:UnityEngine.Component {}
    class BossFinalConvictDeathController:UnityEngine.Component {}
    class Probe {
        public int retired,missing,scheduled,refused,shows; public bool leased;
        public RetiringVisualReason reason; public UnityEngine.GameObject body; public IEnumerator routine;
    }
    struct TestPort:BossDeathPresentationFlow.INative {
        public Probe p; public ushort Id {get{return 1;}} public string Guid {get{return "test";}}
        public bool HasHelicopter(AIActor a){return false;} public void Restore(){} public void Prepare(AIActor a,UnityEngine.Component c){}
        public bool Begin(int token){if(p.leased||token==0)return false;return p.leased=true;}
        public void Missing(){p.missing++;}
        public void Schedule(AIActor a,int token,IEnumerator routine){p.body=a.gameObject;p.routine=routine;p.scheduled++;}
        public bool Current(UnityEngine.GameObject body,int token){return p.leased && object.ReferenceEquals(body,p.body);}
        public void Retire(AIActor a,int token,RetiringVisualReason reason){p.retired++;p.leased=false;p.reason=reason;}
        public bool Terminal(ushort id){return false;} public void LogBoth(string s){} public long CountRefusal(){return ++p.refused;}
        public long CountRat(){return 1;} public long CountMech(){return 1;} public void CountShow(){p.shows++;}
        public void ReplayGunonDeathShow(AIActor a,UnityEngine.Component c,int t){throw new Exception();}
        public void ReplayGuideDeathShow(AIActor a,UnityEngine.Component c,int t){throw new Exception();}
        public void ReplayConvictDeathShow(AIActor a,UnityEngine.Component c,int t){throw new Exception();}
        public void ReplayHelicopterDeathShow(AIActor a,UnityEngine.Component c,int t){throw new Exception();}
    }
    public static class W1909Probe {
        static void Check(bool b,string label){if(!b)throw new Exception(label);}
        public static void Run(){
            TestPort port=new TestPort {p=new Probe()}; AIActor a=new AIActor();
            BossDeathPresentationFlow.Replay(port,null); Check(port.p.missing==1 && port.p.retired==0,"missing actor");
            a.controller=new BossFinalConvictDeathController();Check(BossDeathPresentationFlow.HasManualDeathShow(a),"nonmanual exception");
            a.controller=new BulletKingDeathController(); Check(!BossDeathPresentationFlow.HasManualDeathShow(a),"manual gate");
            a.healthHaver.ManualDeathHandling=true;Check(BossDeathPresentationFlow.HasManualDeathShow(a),"manual admission");
            a.controller=new UnknownDeathController(); Check(!BossDeathPresentationFlow.HasManualDeathShow(a),"unknown manual");
            BossDeathPresentationFlow.Replay(port,a);Check(port.p.retired==1 && port.p.reason==RetiringVisualReason.MissingEntry,"unknown entry");
            a.controller=new MegalichDeathController();BossDeathPresentationFlow.Replay(port,a);Check(port.p.refused==1&&port.p.retired==2&&port.p.scheduled==0,"dangerous director");
            BulletKingDeathController king=new BulletKingDeathController();a.controller=king;BossDeathPresentationFlow.Replay(port,a);BossDeathPresentationFlow.Replay(port,a);
            Check(king.entries==1 && port.p.scheduled==1 && port.p.retired==2,"duplicate token");
            for(int i=0;i<6;i++)Check(port.p.routine.MoveNext() && port.p.retired==2,"early watchdog");
            Check(!port.p.routine.MoveNext()&&port.p.retired==3&&port.p.reason==RetiringVisualReason.Timeout,"six second timeout");
            Check(!port.p.routine.MoveNext()&&port.p.retired==3,"no double retirement");
            BossDeathPresentationFlow.Replay(port,a);Check(port.p.routine.MoveNext(),"scheduled watch");
            port.p.body=new UnityEngine.GameObject();Check(!port.p.routine.MoveNext()&&port.p.retired==3,"replacement belongs to new presentation");
        }
    }
}
'@
Add-Type -TypeDefinition ($flow.Substring(0,$begin)+$unrelated+[Environment]::NewLine+$flow.Substring($end)+[Environment]::NewLine+$fixture) -CompilerOptions '/langversion:5'
[EtgMultiplayer.W1909Probe]::Run()
'PASS W19-09 C#5: manual/director selection, no actor/entry, refusal, exact 6s, duplicate and replacement retirement.'
