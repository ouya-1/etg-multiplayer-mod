#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
# Run the actual pre-extraction path and the new owner/entry with the same native doubles in memory.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$quest = 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerGlitchBeholster.cs'
$combat = 'src/Gameplay/Combat/EtgMultiplayerEnemyTransmogrify.cs'
$life = 'src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
function Read-Local([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)).Replace([string][char]13,'') }
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Parse-Source([string]$body) {
    $tree = [CSharpSyntaxTree]::ParseText($body,$options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors) { throw ($errors -join '; ') }
    $tree.GetRoot()
}
function Code-Namespace([string]$body) {
    $n = (Parse-Source $body).Members
    if ($n.Count -ne 1 -or $n[0] -isnot [NamespaceDeclarationSyntax] -or $n[0].Name.ToString() -cne 'EtgMultiplayer') { throw 'source namespace' }
    $n[0]
}
function CallWindows($owner) {
    foreach ($s in $owner.DescendantNodes().Where({$_ -is [ExpressionStatementSyntax] -and $_.Expression -is [InvocationExpressionSyntax] -and
        $_.Expression.Expression.ToString() -ceq 'RestoreReplicaGlitchBeholsterVisuals'})) {
        $siblings = $s.Parent.Statements
        $i = $siblings.IndexOf($s)
        if ($i -lt 1) { throw 'missing previous replica step' }
        $siblings[$i-1].ToString() + ' ' + $s.ToString()
    }
}
$source = Code-Namespace (Read-Local $quest)
if ($source.Members.Count -ne 1 -or $source.Members[0] -isnot [ClassDeclarationSyntax] -or $source.Members[0].Identifier.Text -cne 'GlitchBeholsterVisuals' -or
    $source.Members[0].Modifiers.ToString() -cne 'internal sealed') { throw 'standalone owner (no plugin partial)' }
$hostNode = (Code-Namespace (Read-Local $combat)).Members[0]
if ($hostNode.Identifier.Text -cne 'EtgMultiplayerPlugin') { throw 'adapter owner' }
if ((@(CallWindows $hostNode) -join '|') -cne
    'RestoreReplicaNativeVisuals(existing); RestoreReplicaGlitchBeholsterVisuals(existing);|ApplyEnemyVisibility(st); RestoreReplicaGlitchBeholsterVisuals(st);' -or
    (@(CallWindows (Code-Namespace (Read-Local $life))) -join '|') -cne 'RestoreReplicaNativeVisuals(st); RestoreReplicaGlitchBeholsterVisuals(st);') { throw 'replica creation order' }
$bridge = @($hostNode.Members.Where({($_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.Text -ceq 'glitchBeholsterVisuals') -or
    $_.Identifier.Text -cin 'RestoreReplicaGlitchBeholsterVisuals','GlitchBeholsterReplica'}) | ForEach-Object ToString)
if ($bridge.Count -ne 3) { throw 'expected the production owner, instance entry and borrowed view' }
$prior = @(git -C $root show ("1158ae39fe5b563c1f12f649010a5a53ef99eeb2:" + $quest))
if ($LASTEXITCODE) { throw 'missing W6 baseline' }
$old = (Code-Namespace ($prior -join [char]10)).ToString().Replace('public partial class EtgMultiplayerPlugin','public partial class W604Before')
$rules = (Code-Namespace (Read-Local 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerGlitchBeholsterRules.cs')).ToString()
$ports = (Code-Namespace (Read-Local 'src/Runtime/EtgPluginContext.cs')).ToString()

$native = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;
namespace UnityEngine {
    public struct Vector3 { public float x, y; }
    public static class Mathf { public static int FloorToInt(float n) { return (int)Math.Floor(n); } }
    public class Shader { public string name; }
    public class Material { public Shader shader; }
    public class Renderer {
        public Material Own = new Material();
        public Material material { get { W604Env.Trace.Add("material"); return Own; } }
    }
}
public struct IntVector2 { public int x,y; public IntVector2(int a,int b) { x=a; y=b; } }
namespace Dungeonator {
    public class RoomArea { public string PrototypeRoomName; }
    public class RoomHandler { public RoomArea area; }
    public class DungeonData {
        public bool Valid;
        public RoomHandler Room;
        public int Checked, Lookups, X, Y;
        public bool CheckInBoundsAndValid(IntVector2 cell) {
            X=cell.x; Y=cell.y; Checked++; W604Env.Trace.Add("bounds:"+X+","+Y); return Valid;
        }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { Lookups++; W604Env.Trace.Add("room:"+cell.x+","+cell.y); return Room; }
    }
    public class Dungeon {
        public DungeonData data;
        private bool glitch;
        public int Writes;
        public bool IsGlitchDungeon { get { return glitch; } set { glitch=value; Writes++; W604Env.Trace.Add("floor:"+value); } }
    }
}
public class GameManager { public static GameManager Instance; public Dungeon Dungeon; public bool IsLoadingLevel; }
public class BeholsterController {}
public class ActorTransform { public Vector3 position; }
public class tk2dBaseSprite {
    public string name = "body";
    public Renderer renderer = new Renderer();
    private bool over;
    public bool usesOverrideMaterial { get { return over; } set { over=value; W604Env.Trace.Add("override:"+value); } }
}
public class AIActor {
    public ActorTransform transform = new ActorTransform();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public BeholsterController Controller = new BeholsterController();
    public Action OnComponent;
    public RoomHandler Room;
    public int ParentReads;
    public RoomHandler ParentRoom { get { ParentReads++; W604Env.Trace.Add("parent"); return Room; } }
    public T GetComponent<T>() where T : class {
        if (typeof(T) != typeof(BeholsterController)) throw new Exception("wrong controller");
        W604Env.Trace.Add("component"); if (OnComponent != null) OnComponent(); return Controller as T;
    }
}
public static class ShaderCache {
    public static Shader Value;
    public static Action OnAcquire;
    public static int Calls;
    public static Shader Acquire(string s) {
        Calls++; W604Env.Trace.Add("shader:"+s);
        if (s != "Brave/Internal/Glitch") throw new Exception("wrong shader name");
        if (OnAcquire != null) OnAcquire(); return Value;
    }
}
public static class W604Env {
    public static readonly List<string> Trace = new List<string>();
    public static RoomHandler Room(string s) { return new RoomHandler { area = new RoomArea { PrototypeRoomName=s } }; }
    public static AIActor Body(RoomHandler room) { return new AIActor { Room=room }; }
    public static Dungeon Reset() {
        ShaderCache.Value=new Shader { name="Glitch" }; ShaderCache.OnAcquire=null; ShaderCache.Calls=0;
        Dungeon d=new Dungeon { data=new DungeonData() }; GameManager.Instance=new GameManager { Dungeon=d }; return d;
    }
}
public interface IW604Probe {
    bool Client { get; set; }
    bool ThrowLog { get; set; }
    List<string> Logs { get; }
    void NoState();
    void Call(AIActor actor, ushort id, string guid);
    void Rebind(ushort id, string guid);
    string Counts();
}
'@
$adapter = @'
namespace EtgMultiplayer {
    public partial class __PLUGIN__ : IW604Probe {
        private sealed class EnemyState { public AIActor actor; public ushort wireId; public string guid; }
        private EnemyState active;
        public bool Client { get; set; }
        public bool ThrowLog { get; set; }
        private bool IsClient { get { W604Env.Trace.Add("role:"+Client); return Client; } }
        private readonly List<string> logs = new List<string>();
        public List<string> Logs { get { return logs; } }
        private void LogBoth(string msg) {
            W604Env.Trace.Add("log:"+msg);
            if (ThrowLog) { ThrowLog=false; throw new InvalidOperationException("logger"); }
            logs.Add(msg);
        }
        public void NoState() { RestoreReplicaGlitchBeholsterVisuals(null); }
        public void Call(AIActor actor, ushort id, string guid) {
            active = new EnemyState { actor=actor, wireId=id, guid=guid };
            RestoreReplicaGlitchBeholsterVisuals(active);
        }
        public void Rebind(ushort id,string guid) { active.wireId=id; active.guid=guid; }
        public string Counts() {
            object owner=__FIELD__;
            BindingFlags flags=BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            string[] names={"glitchBeholsterBodies","glitchBeholsterRooms","glitchBeholsterFailures","glitchBeholsterLogged"};
            string[] values=new string[4];
            for(int i=0;i<4;i++) values[i]=owner.GetType().GetField(names[i],flags).GetValue(owner).ToString();
            return string.Join("/",values);
        }
        __BRIDGE__
    }
}
'@
$test = @'
public static class W604GlitchProbe
{
    static int checks;
    static void Check(bool ok,string reason) { if (!ok) throw new Exception(reason); checks++; }
    static void Count(IW604Probe p,string expect) {
        string actual=p.Counts(); W604Env.Trace.Add("counts:"+actual); Check(actual==expect,expect+" != "+actual);
    }
    static string Skipped(string why,ushort id,string guid) {
        return "glitch beholster replica visual skipped: "+why+" id="+id+" guid="+(guid==null?"-":guid);
    }
    static string Applied(ushort id,string guid) {
        return "glitch beholster replica material id="+id+" guid="+guid+" sprite=body shader=Glitch";
    }
    static string[] Cases(Func<IW604Probe> make) {
        W604Env.Trace.Clear();
        Dungeon floor=W604Env.Reset();
        RoomHandler good=W604Env.Room("DoubleBeholsterRoom01");
        IW604Probe p=make(); AIActor a=W604Env.Body(good);
        p.Call(a,1,"x"); p.Client=true; p.NoState(); p.Call(null,2,"x");
        Check(string.Join("|",W604Env.Trace.ToArray())=="role:False|role:True|role:True","host/null early return");
        a.Controller=null; p.Call(a,3,"x"); Check(a.ParentReads==0,"controller before room");
        a.Controller=new BeholsterController();
        foreach (string room in new string[]{null,"","DoubleBeholsterRoom02","doublebeholsterroom01","DoubleBeholsterRoom01-tail"}) {
            a.Room=W604Env.Room(room); p.Call(a,4,"x");
        }
        a.Room=new RoomHandler(); p.Call(a,5,"x");
        Check(ShaderCache.Calls==0 && !a.sprite.usesOverrideMaterial && p.Logs.Count==0,"wrong room or missing area");
        a.Room=good; a.OnComponent=delegate { p.Client=false; }; p.Call(a,6,"x"); a.OnComponent=null;
        Check(ShaderCache.Calls==0 && !a.sprite.usesOverrideMaterial,"read live role after native room/controller lookup"); Count(p,"0/0/0/0");

        p.Client=true; a.Room=null; a.transform.position=new Vector3 { x=-0.25f,y=1.99f };
        GameManager manager=GameManager.Instance; GameManager.Instance=null; p.Call(a,7,"x");
        GameManager.Instance=manager; manager.IsLoadingLevel=true; p.Call(a,7,"x"); manager.IsLoadingLevel=false;
        manager.Dungeon=null; p.Call(a,7,"x"); manager.Dungeon=floor;
        DungeonData data=floor.data; floor.data=null; p.Call(a,7,"x"); floor.data=data;
        Check(data.Checked==0 && data.Lookups==0,"missing or loading manager/dungeon/data");
        p.Call(a,8,"x"); Check(data.Checked==1 && data.Lookups==0 && data.X==-1 && data.Y==1,"invalid cell, floored position");
        data.Valid=true; p.Call(a,8,"x"); Check(data.Lookups==1 && ShaderCache.Calls==0,"valid cell, no room");
        data.Room=good; AIActor b=W604Env.Body(good);
        p.Call(a,10,"same");
        Check(data.Lookups==2 && data.X==-1 && data.Y==1 && a.sprite.usesOverrideMaterial &&
            Object.ReferenceEquals(a.sprite.renderer.Own.shader,ShaderCache.Value) && b.sprite.renderer.Own.shader==null,"first body only");
        p.Call(b,11,"same");
        Check(data.Lookups==2 && b.sprite.usesOverrideMaterial && Object.ReferenceEquals(b.sprite.renderer.Own.shader,ShaderCache.Value) &&
            !Object.ReferenceEquals(a.sprite.renderer.Own,b.sprite.renderer.Own) && floor.IsGlitchDungeon && floor.Writes==1,"same GUID, distinct materials, floor once");
        Check(p.Logs.Count==2 && p.Logs[0]==Applied(10,"same") && p.Logs[1]==Applied(11,"same"),"two identities"); Count(p,"2/1/0/2");
        for(ushort id=12;id<20;id++) p.Call(b,id,"same");
        Check(p.Logs.Count==8 && p.Logs[7]==Applied(17,"same") && floor.Writes==1,"success log cap eight"); Count(p,"10/1/0/8");
        IW604Probe other=make(); other.Client=true; Count(other,"0/0/0/0"); other.Call(b,21,"same");
        Check(other.Logs.Count==1 && other.Logs[0]==Applied(21,"same"),"per-plugin logs"); Count(other,"1/0/0/1"); Count(p,"10/1/0/8");

        p=make(); p.Client=true; floor=W604Env.Reset();
        a=W604Env.Body(good); a.sprite=null; p.Call(a,20,null);
        Check(p.Logs[0]==Skipped("sprite",20,null),"missing sprite and null guid");
        a=W604Env.Body(good); a.sprite.renderer=null; p.Call(a,21,"q");
        Check(!a.sprite.usesOverrideMaterial && p.Logs[1]==Skipped("sprite",21,"q") && ShaderCache.Calls==0,"no renderer");
        Shader ready=ShaderCache.Value; ShaderCache.Value=null; a=W604Env.Body(good); p.Call(a,22,"q");
        Check(!a.sprite.usesOverrideMaterial && a.sprite.renderer.Own.shader==null && p.Logs[2]==Skipped("shader",22,"q"),"missing shader");
        ShaderCache.Value=ready; a.sprite.renderer.Own=null; p.Call(a,23,"q");
        Check(a.sprite.usesOverrideMaterial && p.Logs[3]==Skipped("material",23,"q") && floor.Writes==0,"override precedes missing material");
        a=W604Env.Body(good); ShaderCache.OnAcquire=delegate { throw new InvalidOperationException("lookup"); }; p.Call(a,24,"q");
        Check(!a.sprite.usesOverrideMaterial && p.Logs[4]==Skipped("InvalidOperationException lookup",24,"q"),"native exception");
        ShaderCache.OnAcquire=null; a.sprite=null;
        for(ushort id=25;id<30;id++) p.Call(a,id,"q");
        Check(p.Logs.Count==8 && p.Logs[7]==Skipped("sprite",27,"q"),"failure log cap eight"); Count(p,"0/0/10/0");

        p=make(); p.Client=true; floor=W604Env.Reset(); GameManager.Instance=null; a=W604Env.Body(good);
        ShaderCache.OnAcquire=delegate { p.Rebind(42,"late"); }; p.Call(a,33,"early"); ShaderCache.OnAcquire=null;
        Check(a.sprite.usesOverrideMaterial && p.Logs[0]==Applied(42,"late") && floor.Writes==0,"live identity on success; no manager still applies"); Count(p,"1/0/0/1");
        ShaderCache.OnAcquire=delegate { p.Rebind(44,null); throw new ArgumentException("native"); }; p.Call(a,34,"early"); ShaderCache.OnAcquire=null;
        Check(p.Logs[1]==Skipped("ArgumentException native",44,null),"live identity on skip"); Count(p,"1/0/1/1");
        p.ThrowLog=true; p.Call(a,35,"q");
        Check(p.Logs[2]==Skipped("InvalidOperationException logger",35,"q"),"success logger throws inside try"); Count(p,"2/0/2/2");
        a.sprite=null; p.ThrowLog=true; p.Call(a,36,"q");
        Check(p.Logs[3]==Skipped("InvalidOperationException logger",36,"q"),"skip logger exception counts again"); Count(p,"2/0/4/2");
        return W604Env.Trace.ToArray();
    }
    public static string Run() {
        checks=0;
        string[] prior=Cases(delegate { return new EtgMultiplayer.W604Before(); });
        int per=checks;
        string[] after=Cases(delegate { return new EtgMultiplayer.EtgMultiplayerPlugin(); });
        if(per!=checks-per || prior.Length!=after.Length) throw new Exception("differential check/trace lengths");
        for (int i=0;i<prior.Length;i++) if(prior[i]!=after[i]) throw new Exception("trace "+i+": "+prior[i]+" / "+after[i]);
        return "PASS W6-04: "+per+" checks each, "+prior.Length+" ordered trace events identical (pinned baseline/current), C#5 in memory; three unchanged call sites.";
    }
}
'@
$a = $adapter.Replace('__PLUGIN__','W604Before').Replace('__FIELD__','glitchBeholsterTailState').Replace('__BRIDGE__','')
$b = $adapter.Replace('__PLUGIN__','EtgMultiplayerPlugin').Replace('__FIELD__','glitchBeholsterVisuals').Replace('__BRIDGE__',($bridge -join [char]10))
$type = @($native,$ports,$rules,$old,$source.ToString(),$a,$b,$test) -join [char]10
Add-Type -TypeDefinition $type -CompilerOptions '/langversion:5'
[W604GlitchProbe]::Run()
