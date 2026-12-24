#requires -Version 7.0
# Compile the complete production resolver and its real plugin adapters in memory. Only Unity/game services are fakes.
$ErrorActionPreference = 'Stop'
$combat = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src/Gameplay/Combat'
$resolver = [IO.File]::ReadAllText((Join-Path $combat 'EtgMultiplayerEnemyResources.cs'))
$view = [IO.File]::ReadAllText((Join-Path $combat 'EtgMultiplayerBossDeathView.cs'))
$assembly = [IO.File]::ReadAllText((Join-Path $combat 'EtgMultiplayerBossAssembly.cs'))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
    if (@($tree.GetDiagnostics()).Count) { throw "Invalid C# 5 source: $($tree.GetDiagnostics())" }
    $tree.GetRoot().Members[0]
}
function Member($type, [string]$name) {
    $found = @($type.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($found.Count -ne 1) { throw "Expected one $($type.Identifier).$name, found $($found.Count)" }
    $found[0]
}
function ProjectType($type, [string[]]$names) {
    [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax[]]$members = foreach ($name in $names) { Member $type $name }
    $type.WithMembers([Microsoft.CodeAnalysis.SyntaxList[Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]]::new($members)).ToString()
}
$domain = Parse $resolver
if ($domain.Name.ToString() -cne 'EtgMultiplayer' -or $domain.Members.Count -ne 1 -or
    $domain.Members[0].Identifier.ValueText -cne 'EnemyResourceResolver' -or
    $domain.Members[0].Modifiers.ToString() -cne 'internal static') { throw 'Expected standalone EnemyResourceResolver' }
$plugin = Member (Parse $assembly) EtgMultiplayerPlugin
# Project the actual retirement path without pulling in boss camera, renderer or wire services.
$playback = ProjectType (Member (Parse $view) BossDeathViewPlayback) 'TryRetireBody'
$port = ProjectType (Member $plugin BossDeathViewPort) @('owner','BossDeathViewPort','MarkSilent')
$adapters = foreach ($name in 'IsAdvancedDragunActor','OrbitalItemResourceIdentity','EnemyResourceIdentity',
    'ClearEnemyResourcePrefabCache','ResolveEnemyResourcePrefab','FindLoadedEnemyRoomClearPrefab','FindEnemyDummyRealBody',
    'MapEnemyOrbitalItemId','MarkReplacedDragunBodiesSilentRetired') { (Member $plugin $name).ToString() }
$holder = @($plugin.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'bossDeathViewState' })
if ($holder.Count -ne 1) { throw 'Missing per-plugin BossDeathViewState owner' }
$state = ProjectType (Member $plugin BossDeathViewState) 'ReplacedDragunBodiesSilenced'

$rocket = Parse ([IO.File]::ReadAllText((Join-Path $combat '../../Networking/RocketPacketWire.cs')))
$code = @"
$resolver
namespace EtgMultiplayer { $(ProjectType (Member $rocket RocketPacketWire) 'AdvancedDragun') }
namespace UnityEngine {
    public class Object {
        public bool destroyed;
        public static bool operator ==(Object a, Object b) {
            if (object.ReferenceEquals(a,b)) return true;
            if (object.ReferenceEquals(a,null)) return b.destroyed;
            return object.ReferenceEquals(b,null) && a.destroyed;
        }
        public static bool operator !=(Object a, Object b) { return !(a==b); }
        public override bool Equals(object b) { return object.ReferenceEquals(this,b); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static DraGunController[] Live = new DraGunController[0];
        public static int scans;
        public static T[] FindObjectsOfType<T>() { scans++; return (T[])(object)Live; }
    }
    public class Component : Object {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T:Component { return gameObject.GetComponent<T>(); }
    }
    public class Transform : Component {
        public Transform parent;
        readonly List<Transform> children = new List<Transform>();
        public int childCount { get { return children.Count; } }
        public Transform GetChild(int i) { return children[i]; }
        public void Add(GameObject child) { children.Add(child.transform); child.transform.parent=this; }
    }
    public class GameObject : Object {
        public string name; public bool active=true; public Transform transform;
        readonly List<Component> components = new List<Component>();
        public GameObject(string n) { name=n; transform=Add<Transform>(); }
        public T Add<T>() where T:Component,new() { T c=new T(); c.gameObject=this; components.Add(c); return c; }
        public T GetComponent<T>() where T:Component {
            foreach (Component c in components) if (c!=null && c is T) return (T)c;
            return null;
        }
        public T GetComponentInChildren<T>(bool inactive) where T:Component {
            T here=GetComponent<T>(); if (here!=null) return here;
            for (int i=0; i<transform.childCount; i++) {
                GameObject child=transform.GetChild(i).gameObject;
                if (!inactive && !child.active) continue;
                T c=child.GetComponentInChildren<T>(inactive); if (c!=null) return c;
            }
            return null;
        }
    }
}
public class AIActor : Component { public string EnemyGuid; }
public class AIActorDummy : AIActor { public GameObject realPrefab; }
public class BossStatuesController : Component {}
public class BossStatueController : Component {}
public class DraGunController : Component { public bool isAdvanced; public AIActor AdvancedDraGunPrefab; }
public class PlayerOrbital : Component {}
public class PickupObject : UnityEngine.Object {}
public class PlayerOrbitalItem : PickupObject { public PlayerOrbital OrbitalPrefab; }
public static class PickupObjectDatabase {
    public static PickupObject item; public static int reads;
    public static PickupObject GetById(int id) { reads++; return id==71 ? item : null; }
}
public class EnemyDatabaseEntry {
    public string name; public AIActor prefab; public UnityEngine.Object loadedPrefab; public bool broken; public int reads;
    public T GetPrefab<T>() where T:class { reads++; if (broken) throw new Exception("broken entry"); return prefab as T; }
}
public class EnemyDatabase {
    public static bool HasInstance=true; public static EnemyDatabase Instance=new EnemyDatabase();
    public List<EnemyDatabaseEntry> Entries=new List<EnemyDatabaseEntry>();
    public static Dictionary<string,EnemyDatabaseEntry> byId=new Dictionary<string,EnemyDatabaseEntry>(StringComparer.Ordinal);
    public static int loads, peeks;
    public static AIActor GetOrLoadByGuid(string id) {
        loads++; EnemyDatabaseEntry e; return byId.TryGetValue(id,out e) ? e.prefab : null;
    }
    public static EnemyDatabaseEntry GetEntry(string id) {
        peeks++; EnemyDatabaseEntry e; return byId.TryGetValue(id,out e) ? e : null;
    }
}
namespace EtgMultiplayer {
    $playback
    internal interface IEtgDiagnosticsSink { void LogBoth(string message); }
    internal sealed class CompatPickupWireMap {
        public int ToWirePickupId(int id) { return id==71 ? 964 : -1; }
        public int FromWirePickupId(int id) { return id==964 ? 71 : -1; }
    }
    public sealed class EtgMultiplayerPlugin : UnityEngine.Object, IEtgDiagnosticsSink {
        public static EtgMultiplayerPlugin Instance;
        private CompatPickupWireMap pickupWireMap;
        private bool IsClient;
        sealed class EnemyState { public AIActor actor; public EnemyState(AIActor a) { actor=a; } }
        readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        readonly HashSet<int> silentRetiredEnemyIds=new HashSet<int>();
        readonly List<string> logs=new List<string>();
        private void LogBoth(string msg) { logs.Add(msg); }
        void IEtgDiagnosticsSink.LogBoth(string msg) { LogBoth(msg); }
        $state
        $port
        $($holder[0].ToString())
        $($adapters -join [Environment]::NewLine)

        const string StatueGuid="3f11bbbc439c4086a180eb0fb9990cb4", Statue="etgm-statue:", Gold="etgm-dragun-advanced";
        static int checks;
        static void Check(bool ok,string why) { if (!ok) throw new Exception(why); checks++; }
        static AIActor Actor(string name) { return new GameObject(name).Add<AIActor>(); }
        static DraGunController Dragun(AIActor actor,bool advanced,AIActor gold) {
            DraGunController c=actor.gameObject.Add<DraGunController>(); c.isAdvanced=advanced; c.AdvancedDraGunPrefab=gold; return c;
        }
        static AIActor Child(GameObject parent,string name,bool statue) {
            AIActor a=Actor(name); parent.transform.Add(a.gameObject);
            if (statue) a.gameObject.Add<BossStatueController>(); return a;
        }
        static void StatuesAndDummies() {
            var root=new GameObject("statues"); root.Add<BossStatuesController>();
            AIActorDummy dummy=new GameObject("dummy").Add<AIActorDummy>(); dummy.realPrefab=root;
            EnemyDatabase.byId[StatueGuid]=new EnemyDatabaseEntry { prefab=dummy,loadedPrefab=dummy };
            AIActor ak=null;
            foreach (string name in new string[] {"AK47","Shotgun","Uzi","DesertEagle"}) {
                AIActor a=Child(root,name,true); if (name=="AK47") ak=a;
                Check(EnemyResourceIdentity(a)==Statue+name,"part identity "+name);
                Check(FindLoadedEnemyRoomClearPrefab(Statue+name)==a,"peek statue "+name);
                Check(ResolveEnemyResourcePrefab(Statue+name)==a,"resolve statue "+name);
            }
            ak.EnemyGuid="ordinary"; Check(EnemyResourceIdentity(ak)=="ordinary","guid before statue"); ak.EnemyGuid=null;
            Check(ResolveEnemyResourcePrefab(Statue+"uzi")==null,"case-sensitive part");
            var orphan=Actor("AK47"); Check(EnemyResourceIdentity(null)==null && EnemyResourceIdentity(orphan)==null,"unparented");
            var plain=new GameObject("wrong root"); AIActor bad=Child(plain,"Uzi",true);
            Check(EnemyResourceIdentity(bad)==null,"controller required on root");
            plain.Add<BossStatuesController>(); AIActor bare=Child(plain,"AK47",false);
            Check(EnemyResourceIdentity(bare)==null,"controller required on part");
            Check(FindEnemyDummyRealBody(dummy)==ak,"first child actor when dummy root has none");
            AIActor body=root.Add<AIActor>(); Check(FindEnemyDummyRealBody(dummy)==body,"root before child actor");
            dummy.realPrefab=null; Check(FindEnemyDummyRealBody(dummy)==null,"missing real body"); dummy.realPrefab=root;
            while (root.transform.childCount<64) root.transform.Add(new GameObject("decoration"));
            Check(EnemyResourceIdentity(ak)==Statue+"AK47","64 children accepted");
            root.transform.Add(new GameObject("decoration")); Check(EnemyResourceIdentity(ak)==null,"65 children refused");
            Child(plain,"Uzi",true); dummy.realPrefab=plain;
            Check(EnemyResourceIdentity(bad)==null && ResolveEnemyResourcePrefab(Statue+"Uzi")==null,"ambiguous part");
        }
        static void Orbitals() {
            const string orbital="etgm-orbital-item:964";
            Instance=null;
            Check(OrbitalItemResourceIdentity(71)==null && ResolveEnemyResourcePrefab(orbital)==null,"no plugin");
            Instance=new EtgMultiplayerPlugin();
            Check(OrbitalItemResourceIdentity(71)==null && ResolveEnemyResourcePrefab(orbital)==null,"no map");
            Instance.pickupWireMap=new CompatPickupWireMap();
            Check(OrbitalItemResourceIdentity(71)==orbital && OrbitalItemResourceIdentity(964)==null,"encode local id only");
            Check(ResolveEnemyResourcePrefab("etgm-orbital-item:no")==null && ResolveEnemyResourcePrefab("etgm-orbital-item:71")==null &&
                PickupObjectDatabase.reads==0,"malformed/unmapped wire id never reads item DB");
            PickupObjectDatabase.item=new PickupObject(); Check(ResolveEnemyResourcePrefab(orbital)==null,"wrong item");
            var item=new PlayerOrbitalItem(); PickupObjectDatabase.item=item;
            Check(ResolveEnemyResourcePrefab(orbital)==null,"missing orbital prefab");
            var root=new GameObject("orbital"); item.OrbitalPrefab=root.Add<PlayerOrbital>();
            Check(ResolveEnemyResourcePrefab(orbital)==null,"no orbital actor");
            AIActor child=Child(root,"inactive child",false); child.gameObject.active=false;
            Check(ResolveEnemyResourcePrefab(orbital)==child,"inactive child orbital");
            AIActor direct=root.Add<AIActor>(); Check(ResolveEnemyResourcePrefab(orbital)==direct,"direct actor before child");
            int reads=PickupObjectDatabase.reads;
            Check(FindLoadedEnemyRoomClearPrefab(orbital)==null && PickupObjectDatabase.reads==reads,"loaded-only skips orbitals");
        }
        static void OrdinaryCache() {
            ClearEnemyResourcePrefabCache(); int loads=EnemyDatabase.loads, peeks=EnemyDatabase.peeks;
            Check(ResolveEnemyResourcePrefab("")==null && ResolveEnemyResourcePrefab(null)==null &&
                EnemyDatabase.loads==loads,"empty guid");
            var one=Actor("one"); var two=Actor("two"); var e=new EnemyDatabaseEntry { prefab=one };
            EnemyDatabase.byId["Case"]=e;
            Check(FindLoadedEnemyRoomClearPrefab("Case")==null && EnemyDatabase.loads==loads && EnemyDatabase.peeks==peeks+1,
                "loaded-only never forces DB load");
            Check(ResolveEnemyResourcePrefab("Case")==one && ResolveEnemyResourcePrefab("Case")==one &&
                EnemyDatabase.loads==loads+1,"ordinary cached");
            Check(ResolveEnemyResourcePrefab("case")==null && ResolveEnemyResourcePrefab("case")==null &&
                EnemyDatabase.loads==loads+3,"ordinal keys and no negative memoization");
            one.destroyed=true; e.prefab=two;
            Check(ResolveEnemyResourcePrefab("Case")==two && EnemyDatabase.loads==loads+4,"destroyed Unity object replaced");
            var next=Actor("next"); e.prefab=null;
            e.loadedPrefab=next; peeks=EnemyDatabase.peeks;
            Check(FindLoadedEnemyRoomClearPrefab("Case")==two && EnemyDatabase.peeks==peeks,"cached peek");
            ClearEnemyResourcePrefabCache(); ClearEnemyResourcePrefabCache();
            Check(FindLoadedEnemyRoomClearPrefab("Case")==next && EnemyDatabase.peeks==peeks+1,"reset forgets old actor");
            Check(ResolveEnemyResourcePrefab("Case")==next && EnemyDatabase.loads==loads+4,"loaded entry warms resolver");
            EnemyDatabase.HasInstance=false; peeks=EnemyDatabase.peeks;
            Check(FindLoadedEnemyRoomClearPrefab("unknown")==null && EnemyDatabase.peeks==peeks,"no DB creation on peek");
            EnemyDatabase.HasInstance=true;
        }
        static void Advanced() {
            var p=Instance; var a=Actor("advanced"); var common=Actor("normal"); var fallback=Actor("fallback");
            a.EnemyGuid="misleading"; DraGunController advanced=Dragun(a,true,fallback);
            common.EnemyGuid="base"; var live=Dragun(common,false,a); var empty=Dragun(Actor("empty"),false,null);
            Check(IsAdvancedDragunActor(null)==false && IsAdvancedDragunActor(a) && !IsAdvancedDragunActor(common),"advanced predicate");
            Check(EnemyResourceIdentity(a)==Gold && EnemyResourceIdentity(common)=="base","native advanced flag precedes GUID");
            var dbc=Actor("db body"); Dragun(dbc,false,fallback);
            var broken=new EnemyDatabaseEntry { broken=true };
            var valid=new EnemyDatabaseEntry { name="base entry",prefab=dbc };
            EnemyDatabase.Instance.Entries.AddRange(new EnemyDatabaseEntry[] { null,broken,new EnemyDatabaseEntry(),
                new EnemyDatabaseEntry {prefab=a},new EnemyDatabaseEntry {prefab=empty.GetComponent<AIActor>()},valid });
            UnityEngine.Object.Live=new DraGunController[] { null,advanced,empty,live };
            int scans=UnityEngine.Object.scans;
            Check(FindLoadedEnemyRoomClearPrefab(Gold)==null && UnityEngine.Object.scans==scans,"cold advanced peek is inert");
            Check(ResolveEnemyResourcePrefab(Gold)==a && broken.reads==0 && valid.reads==0 && UnityEngine.Object.scans==scans+1,
                "live body first, skip advanced/null/unconfigured");
            Check(p.logs.Count==1 && p.logs[0]=="advanced dragun prefab resolved from live body normal (attempt 1)","live log and attempt");
            Check(ResolveEnemyResourcePrefab(Gold)==a && FindLoadedEnemyRoomClearPrefab(Gold)==a &&
                UnityEngine.Object.scans==scans+1,"warm advanced");
            ClearEnemyResourcePrefabCache(); UnityEngine.Object.Live=new DraGunController[0];
            Check(FindLoadedEnemyRoomClearPrefab(Gold)==null && UnityEngine.Object.scans==scans+1,"floor reset before peek");
            Check(ResolveEnemyResourcePrefab(Gold)==fallback && broken.reads==1 && valid.reads==1 &&
                p.logs[1]=="advanced dragun prefab resolved from EnemyDatabase entry base entry (attempt 2)",
                "entry fallback skips failing entry; reset retains attempts");
            fallback.destroyed=true; EnemyDatabase.HasInstance=false;
            for (int i=0;i<4;i++) { Check(ResolveEnemyResourcePrefab(Gold)==null,"unresolved"); ClearEnemyResourcePrefabCache(); }
            Check(p.logs.Count==5 && p.logs[2]=="advanced dragun prefab unresolved (attempt 3 misses 1)" &&
                p.logs[4]=="advanced dragun prefab unresolved (attempt 5 misses 3)","only first three misses survive across clears");
            EnemyDatabase.HasInstance=true; UnityEngine.Object.Live=new DraGunController[] {live};
            Instance=null; Check(ResolveEnemyResourcePrefab(Gold)==a && p.logs.Count==5,"resolver works before plugin/log sink");
            Instance=p;
        }
        static void Retirement() {
            var p=new EtgMultiplayerPlugin(); var normal=Actor("normal"); Dragun(normal,false,null);
            var advanced=Actor("gold"); Dragun(advanced,true,null);
            var otherGold=Actor("other gold"); Dragun(otherGold,true,null);
            p.enemyStates.Add(1,new EnemyState(null)); p.enemyStates.Add(2,new EnemyState(advanced));
            p.enemyStates.Add(3,new EnemyState(Actor("other"))); p.enemyStates.Add(4,new EnemyState(otherGold));
            p.enemyStates.Add(5,new EnemyState(normal)); p.silentRetiredEnemyIds.Add(5);
            p.enemyStates.Add(6,new EnemyState(normal)); p.enemyStates.Add(7,new EnemyState(normal));
            p.IsClient=true; p.MarkReplacedDragunBodiesSilentRetired(advanced); p.IsClient=false;
            p.MarkReplacedDragunBodiesSilentRetired(null);
            Check(p.logs.Count==0 && p.silentRetiredEnemyIds.SetEquals(new int[] {5}),"client/null gates");
            p.MarkReplacedDragunBodiesSilentRetired(advanced); p.MarkReplacedDragunBodiesSilentRetired(advanced);
            Check(p.silentRetiredEnemyIds.SetEquals(new int[] {5,6,7}) && p.logs.Count==1 &&
                p.logs[0]=="BP93-GOLD: replaced dragun body marked silent retire ids=2 (total 2)","host silent retire once per id");
            ClearEnemyResourcePrefabCache(); p.enemyStates.Add(8,new EnemyState(normal)); p.MarkReplacedDragunBodiesSilentRetired(advanced);
            Check(p.logs.Count==2 && p.logs[1].EndsWith("ids=1 (total 3)"),"cache reset does not reset retirement total");
            var other=new EtgMultiplayerPlugin(); other.enemyStates.Add(9,new EnemyState(normal));
            other.MarkReplacedDragunBodiesSilentRetired(advanced);
            Check(other.logs.Count==1 && other.logs[0].EndsWith("ids=1 (total 1)"),"per-plugin totals");
        }
        public static int RunW12() {
            StatuesAndDummies(); Orbitals(); OrdinaryCache(); Advanced(); Retirement(); return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::RunW12()
"T3-P3-W12-04 PASS: $n C# 5 in-memory checks (statues/dummies, orbitals, GUID cache, advanced Dragun, silent retirement)"
