# Offline PS7: compile actual cache lookup/reset fragments with deterministic game stubs.
$ErrorActionPreference = 'Stop'
function Source($name) { Get-Content -Raw (Join-Path $PSScriptRoot "../src/EtgMultiplayer$name.cs") }
function Part($src,$start,$end) {
    $a=$src.IndexOf($start,[StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b=$src.IndexOf($end,$a+$start.Length,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end after $start" }
    $src.Substring($a,$b-$a)
}
function Method($src,$start) { (Part $src $start "`n        }") + "`n        }" }
. (Join-Path (Split-Path $PSScriptRoot -Parent) 'tools/test_input_index.ps1')
$sources = foreach ($file in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../src') -File -Filter '*.cs') {
    $path = (Get-TestInputPlainItem $file.FullName).FullName
    @{ Path=$path; Text=[IO.File]::ReadAllText($path) }
}
$bindings = @{ Path='G5BindingTypes.cs'; Text='public class TalkDoerLite {}' }
$index = New-TestInputIndex -VirtualSource (@($sources) + $bindings)
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$sleepDeclarations = (New-TestProjection -Index $index -MemberIds @(
    "F:$owner.sleepingGunslingCacheDungeon"
    "F:$owner.sleepingGunslingCache"
    "F:$owner.sleepingGunslingNextEmptyScanAt"
    "M:$owner.HasAliveSleepingGunslingNpc(TalkDoerLite[])"
)).Code
$n=Source NpcGunslingChallenge
$p=Source Projectiles
$r=Source EnemyResources
$clear=Method (Source Mod) 'private void ClearEnemies()'
foreach ($call in 'ClearMasteryAndHiddenFloorState();','ClearProjectileState();') {
    if (!$clear.Contains($call)) { throw "Missing $call" }
}
foreach ($path in 'Session','Floors') {
    if (!(Source $path).Contains('ClearEnemies();')) { throw "Missing $path reset" }
}
$hidden = (Get-TestMember -Index $index -Id "M:$owner.ClearMasteryAndHiddenFloorState").Source
$hiddenReset = Part $hidden 'sleepingGunslingCacheDungeon = null;' 'ownedClientBlinkIterators.Clear();'
$shots=Method $p 'private void ClearProjectileState()'
$accept = Get-TestMember -Index $index -Id "M:$owner.AcceptSleepingNpcGunslingTargetPostfix(EtgMultiplayer.EtgMultiplayerPlugin,System.Int32)"
$rescan = @($accept.Node.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
    $_.Condition.Expression.ToString() -ceq 'TrapAndNpcLookupRules.NeedsGunslingNpcRescan'
})
if ($rescan.Count -ne 1) { throw "Expected one sleeping gunsling rescan statement: $($accept.Path):$($accept.Line)" }
# The fixture stops at the cache loop. Never silently omit intervening statements.
$statements = $accept.Node.Body.Statements
$next = $statements[$statements.IndexOf($rescan[0]) + 1]
if ($next -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -or
    $next.Condition.Right.ToString() -cne 'sleepingGunslingCache.Length') {
    throw "Expected sleeping cache loop immediately after rescan: $($accept.Path):$($accept.Line)"
}
$sleepLookup = $rescan[0].ToString()
$npcLookup=$(Part $n 'if (!object.ReferenceEquals(gunslingNpcCacheDungeon, dungeon)' 'for (int i = 0; i < gunslingNpcCache.Length;')
$code=@"
using System;
using System.Collections.Generic;
public class G5Fixture {
    class Dungeon {}
    class RoomHandler {}
    class TalkDoerLite {
        public string name="NPC_GunslingKing";
        public TalkDoerLite gameObject {get{return this;}}
        public TalkDoerLite scene {get{return this;}}
        public bool IsValid(){return true;}
    }
    static class Time { public static float realtimeSinceStartup=1, unscaledTime=1; }
    static class TrapAndNpcLookupRules {
        public static bool NeedsGunslingNpcRescan(Dungeon a,Dungeon b,bool cached,bool alive,float now,float next){
            return a!=b || !cached || (!alive && now>=next);
        }
    }
    class AIActor { public T GetComponent<T>() where T:class{return null;} }
    class AIActorDummy:AIActor { public AIActor realPrefab=null; }
    class DraGunController {
        public bool isAdvanced=false;
        public AIActor AdvancedDraGunPrefab=new AIActor();
        public TalkDoerLite gameObject=new TalkDoerLite();
    }
    class EnemyDatabaseEntry { public string name=""; public T GetPrefab<T>() where T:class{return null;} }
    class EnemyDatabase {
        public static bool HasInstance=false;
        public static EnemyDatabase Instance=new EnemyDatabase();
        public List<EnemyDatabaseEntry> Entries=null;
        public static AIActor GetOrLoadByGuid(string guid){loads++;return new AIActor();}
    }
    static int loads,live,hidden,dragun;
    static class UnityEngine {
        public static class Object {
            public static T[] FindObjectsOfType<T>() where T:new(){
                if(typeof(T)==typeof(DraGunController))dragun++;else live++;
                return new T[]{new T()};
            }
        }
    }
    static T[] HiddenFloorCandidates<T>() where T:new(){hidden++;return new T[]{new T()};}
    const string StatueResourcePrefix="statue", AdvancedDragunResourcePrefix="advanced",
        OrbitalItemResourcePrefix="orbital", StatueDatabaseGuid="dummy";
    static bool IsStatuePartName(string s){return false;}
    static AIActor FindStatueResourcePart(AIActor a,string s){return null;}
    static AIActor ResolveOrbitalItemPrefab(string s){return null;}
    static void LogAdvancedDragunResolve(string s){}
    class EnemyState {public string guid="same";}
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    string DeadEnemyGuid(int id){return "same";}
    $sleepDeclarations
    $(Part $n 'private RoomHandler localNpcGunslingTarget;' 'public static void NpcGunslingChallengeEntered')
    $(Part $r 'private static readonly Dictionary<string, AIActor> enemyPrefabsByGuid' 'private static int advancedDragunResolveMisses;')
    private static int advancedDragunResolveMisses;
    $(Method $r 'private static void ClearEnemyResourcePrefabCache()')
    $(Method $r 'private static AIActor ResolveEnemyResourcePrefab(string identity)')
    $(Method $r 'private static AIActor ResolveAdvancedDragunPrefab()')
    $(Method $p 'private readonly Dictionary<string, AIActor> enemyTemplateCache')
    void Lookup(Dungeon dungeon){
        var gm = new { Dungeon=dungeon };
        $sleepLookup
        $npcLookup
        ResolveEnemyTemplate(1);
        ResolveEnemyResourcePrefab(AdvancedDragunResourcePrefix);
    }
    void Reset(){
        $hiddenReset
        $(Part $shots 'enemyTemplateCache.Clear();' 'meduziBankCaptureLogs.Clear();')
    }
    public string Run(){
        loads=live=hidden=dragun=0;
        Dungeon d=new Dungeon();
        localNpcGunslingTarget=new RoomHandler();
        Lookup(d);
        var a=sleepingGunslingCache[0]; var b=gunslingNpcCache[0];
        var c=enemyTemplateCache["same"]; var e=advancedDragunPrefabResolved;
        if(a==null||b==null||c==null||e==null||enemyPrefabsByGuid["same"]!=c)throw new Exception("seed");
        for(int i=0;i<1000;i++)Lookup(d);
        if(loads!=1||live!=1||hidden!=1||dragun!=1)throw new Exception("warm");
        Reset(); Reset();
        if(sleepingGunslingCacheDungeon!=null||sleepingGunslingCache!=null||sleepingGunslingNextEmptyScanAt!=0||
           gunslingNpcCacheDungeon!=null||gunslingNpcCache!=null||gunslingNpcNextEmptyScanAt!=0||
           localNpcGunslingTarget!=null||enemyTemplateCache.Count!=0||enemyPrefabsByGuid.Count!=0||
           advancedDragunPrefabResolved!=null)throw new Exception("reset");
        d=new Dungeon(); Lookup(d);
        if(sleepingGunslingCacheDungeon!=d||gunslingNpcCacheDungeon!=d||sleepingGunslingCache[0]==a||
           gunslingNpcCache[0]==b||enemyTemplateCache["same"]==c||enemyPrefabsByGuid["same"]!=enemyTemplateCache["same"]||
           advancedDragunPrefabResolved==null||advancedDragunPrefabResolved==e||
           loads!=2||live!=2||hidden!=2||dragun!=2)throw new Exception("reload");
        return String.Format("PASS 5/5 (wiring, seed, warm, reset, reload); 1000 warm lookups: 0 extra calls; before/after reload totals: DB 1/{0}, live 1/{1}, hidden 1/{2}, Dragun 1/{3}",loads,live,hidden,dragun);
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[G5Fixture]::new().Run()
