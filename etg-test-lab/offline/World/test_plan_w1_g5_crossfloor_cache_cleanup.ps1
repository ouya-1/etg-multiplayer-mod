# Offline PS7: compile actual cache lookup/reset fragments with deterministic game stubs.
$ErrorActionPreference = 'Stop'
function Source($name) {
    $found=@($sources | Where-Object { [IO.Path]::GetFileName($_.Path) -ceq "EtgMultiplayer$name.cs" })
    if ($found.Count -ne 1) { throw "Expected one source: $name" }
    $found[0].Text
}
function Part($src,$start,$end) {
    $a=$src.IndexOf($start,[StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b=$src.IndexOf($end,$a+$start.Length,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end after $start" }
    $src.Substring($a,$b-$a)
}
function Method($src,$start) { (Part $src $start "`n        }") + "`n        }" }
. (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'tools/test_input_index.ps1')
$sources = foreach ($file in Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src')) {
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
    "M:$owner.AcceptSleepingNpcGunslingTargetPostfix(EtgMultiplayer.EtgMultiplayerPlugin,System.Int32)"
    "M:$owner.AcceptNpcGunslingTarget(System.Int32)"
)).Code
$n=Source NpcGunslingChallenge
$clock=Source ChallengeSnapshotClockCore
$template = (Get-TestMember -Index $index -Id "M:$owner.ResolveEnemyTemplate(System.Int32)").Source
$templateAlgorithm = (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.ProjectileReplicaLifecycle' -Kind Method -Name ResolveEnemyTemplate).Source
$templateAlgorithm = $templateAlgorithm.Replace('(Port port,','(ProjectileLifecyclePort port,').Replace('Port.ResolveEnemyResourcePrefab','ProjectileLifecyclePort.ResolveEnemyResourcePrefab')
$portType = (Get-TestMember -Index $index -Id "T:$owner.ProjectileLifecyclePort").Node
$cachePortMembers = foreach($id in 'owner','ProjectileLifecyclePort','State','TryEnemy','EnemyGuid','DeadEnemyGuid','ResolveEnemyResourcePrefab') {
    $m = @($portType.Members | Where-Object { $_.Identifier.ValueText -ceq $id -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $id -cin $_.Declaration.Variables.Identifier.ValueText) })
    if($m.Count -ne 1){throw "Expected exact cache port member: $id"}
    $m[0].ToString().Replace('EtgMultiplayer.EtgMultiplayerProjectilesState','ProjectilesState')
}
$templateCoordinator = (Get-TestMember -Index $index -Id "F:$owner.projectileReplicaLifecycle").Source.Replace('global::EtgMultiplayer.ProjectileReplicaLifecycle','ProjectileReplicaLifecycle')
$templateCache = (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerProjectilesState.enemyTemplateCache').Source
$portMembers = foreach ($port in [regex]::Matches((Source MasteryHiddenFloor), '(?ms)^        void IMasteryWorldResetPort\.(\w+)\(\)\s*\{.*?^        \}')) {
    if ($port.Groups[1].Value -cin @('ClearSleepingGunslingCache','ClearNpcGunslingCache')) { $port.Value }
    else { "void IMasteryWorldResetPort.$($port.Groups[1].Value)() { throw new System.NotSupportedException(); }" }
}
$r=Source EnemyResources
# Only accept direct statements in the actual reset path, not strings, comments or nested dead branches.
function Body($name) {
    (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name).Node.Body.Statements
}
function Direct($body, $call) {
    $hits = @($body | Where-Object { $_.ToString() -ceq $call })
    if ($hits.Count -ne 1) { throw "Expected a direct reset statement: $call" }
    $hits[0].ToString()
}
$clear = @(Body ClearEnemies)
$null = Direct $clear 'ClearMasteryAndHiddenFloorState();'
$null = Direct $clear 'ClearProjectileState();'
foreach ($method in 'BeginHostFloor','ApplyRecoveryFloor') {
    $null = Direct @(Body $method) 'domainRoutes.Cleanup(EtgCleanupReason.FloorTransition);'
}
$transition = Get-TestMember -Index $index -TypeName "$owner+SessionCleanupRoute" -Kind Method -Name OnFloorTransition
$null = Direct $transition.Node.Body.Statements 'owner.ClearEnemies();'
$null = Direct @(Body ResetLocalSessionState) 'ClearEnemies();'
$session = @(Body AcceptSessionControl)
foreach ($guard in 'newSession','!newSession && floor > myFloor') {
    $branch = @($session | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq $guard })
    if ($branch.Count -ne 1) { throw "Missing session branch $guard" }
    $null = Direct $branch[0].Statement.Statements 'ClearEnemies();'
}
$hidden = @(Body ClearMasteryAndHiddenFloorState)
$shots = @(Body ClearProjectileState)
$hiddenReset = Direct $hidden 'MasteryWorldReset.ClearMasteryGunslingCaches(this);'
if ($hidden[0].ToString() -cne $hiddenReset) { throw 'Gunsling reset must run first' }
$shotReset = (Direct $shots 'projectilesState.enemyTemplateCache.Clear();') + (Direct $shots 'ClearEnemyResourcePrefabCache();')
$rescan = (Get-TestMember -Index $index -TypeName EtgMultiplayer.TrapAndNpcLookupRules -Kind Method -Name NeedsGunslingNpcRescan).Source
$retry = (Get-TestMember -Index $index -TypeName EtgMultiplayer.MasteryHiddenFloorRules -Kind Method -Name ShouldRetrySleepingGunslingTarget).Source
$code=@"
using System;
using System.Collections.Generic;
using EtgMultiplayerPlugin = G5Fixture;
using EtgMultiplayer;
$(Source MasteryWorldReset)
public class G5Fixture : IMasteryWorldResetPort {
    bool sessionStarted=true;
    readonly EtgMultiplayer.ChallengeSnapshotClockCore challengeClock = new EtgMultiplayer.ChallengeSnapshotClockCore();
    float challengeSnapshotTimer { get { return (float)challengeClock.GetType().GetField("challengeSnapshotTimer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(challengeClock); } }
    enum GunslingChallengeType { DAISUKE_CHALLENGES }
    class CheckGunslingChallengeComplete { public GunslingChallengeType ChallengeType; public RoomHandler ChallengeRoom; }
    class Dungeon {
        public Dungeon data {get{return this;}}
        public List<RoomHandler> rooms=new List<RoomHandler>{new RoomHandler()};
    }
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public Dungeon Dungeon;
    }
    class RoomHandler {
        public enum ActiveEnemyType { RoomClear }
        public enum VisibilityStatus { OBSCURED, REOBSCURED }
        public VisibilityStatus visibility=VisibilityStatus.OBSCURED;
        public RoomHandler area {get{return this;}}
        public int basePosition=1, distanceFromEntrance=0;
        public RoomHandler injectionTarget=null;
        public bool EverHadEnemies=false, IsGunslingKingChallengeRoom, active=true;
        public List<RoomHandler> connectedRooms=new List<RoomHandler>();
        public bool HasActiveEnemies(ActiveEnemyType type){return active;}
    }
    enum ChallengeModeType { None, GunslingKingTemporary }
    class ChallengeManager {
        public static ChallengeManager Instance=new ChallengeManager();
        public static ChallengeModeType ChallengeModeType;
        public RoomHandler GunslingTargetRoom;
    }
    static int NetworkRoomKey(int position){return position;}
    static int CaptureRecoveryChallengeMode(){return (int)ChallengeManager.ChallengeModeType;}
    static RoomHandler ResolveHiddenFloorRoom(TalkDoerLite npc,Dungeon d){return null;}
    void CheckNpcRoomExplored(RoomHandler room,ref bool explored){}
    class TalkDoerLite {
        public string name="NPC_GunslingKing";
        public RoomHandler GetAbsoluteParentRoom(){return null;}
        public TalkDoerLite gameObject {get{return this;}}
        public TalkDoerLite scene {get{return this;}}
        public bool IsValid(){return true;}
    }
    static class Time { public static float realtimeSinceStartup=1, unscaledTime=1; }
    static class TrapAndNpcLookupRules { $rescan }
    static class MasteryHiddenFloorRules { $retry }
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
    $(Part $n 'private readonly NpcGunslingTargetRoomCore npcGunslingTargetRoom' 'public static void NpcGunslingChallengeEntered')
    $(Method $n 'private sealed class NpcGunslingTargetRoomCore')
    $(Part $r 'private static readonly Dictionary<string, AIActor> enemyPrefabsByGuid' 'private static int advancedDragunResolveMisses;')
    private static int advancedDragunResolveMisses;
    $(Method $r 'private static void ClearEnemyResourcePrefabCache()')
    $(Method $r 'private static AIActor ResolveEnemyResourcePrefab(string identity)')
    $(Method $r 'private static AIActor ResolveAdvancedDragunPrefab()')
    $($portMembers -join [Environment]::NewLine)
    sealed class ProjectilesState { $templateCache }
    readonly ProjectilesState projectilesState=new ProjectilesState();
    $templateCoordinator
    private struct ProjectileLifecyclePort { $($cachePortMembers -join [Environment]::NewLine) }
    private sealed class ProjectileReplicaLifecycle { $templateAlgorithm }
    $template
    void Lookup(Dungeon dungeon){
        GameManager.Instance.Dungeon=dungeon;
        AcceptSleepingNpcGunslingTargetPostfix(this,1);
        AcceptNpcGunslingTarget(1);
        ResolveEnemyTemplate(1);
        ResolveEnemyResourcePrefab(AdvancedDragunResourcePrefix);
    }
    void Reset(){
        $hiddenReset
        $shotReset
    }
    public string Run(){
        loads=live=hidden=dragun=0;
        Dungeon d=new Dungeon();
        GameManager.Instance.Dungeon=d;
        d.rooms[0].active=false;
        AcceptSleepingNpcGunslingTargetPostfix(this,1); AcceptNpcGunslingTarget(1);
        d.rooms[0].active=true;
        AcceptSleepingNpcGunslingTargetPostfix(this,2); AcceptNpcGunslingTarget(2);
        if(hidden!=0||live!=0)throw new Exception("invalid target must not scan");
        var seedRoom = new RoomHandler();
        npcGunslingTargetRoom.ObserveNetworkEntry(new CheckGunslingChallengeComplete { ChallengeType=GunslingChallengeType.DAISUKE_CHALLENGES, ChallengeRoom=seedRoom });
        if(localNpcGunslingTarget!=seedRoom)throw new Exception("seed target room");
        Lookup(d);
        var a=sleepingGunslingCache[0]; var b=gunslingNpcCache[0];
        var c=projectilesState.enemyTemplateCache["same"]; var e=advancedDragunPrefabResolved;
        if(a==null||b==null||c==null||e==null||enemyPrefabsByGuid["same"]!=c)throw new Exception("seed");
        for(int i=0;i<1000;i++)Lookup(d);
        if(loads!=1||live!=1||hidden!=1||dragun!=1)throw new Exception("warm");
        Reset(); Reset();
        if(sleepingGunslingCacheDungeon!=null||sleepingGunslingCache!=null||sleepingGunslingNextEmptyScanAt!=0||
           gunslingNpcCacheDungeon!=null||gunslingNpcCache!=null||gunslingNpcNextEmptyScanAt!=0||
           localNpcGunslingTarget!=null||projectilesState.enemyTemplateCache.Count!=0||enemyPrefabsByGuid.Count!=0||
           advancedDragunPrefabResolved!=null)throw new Exception("reset");
        d=new Dungeon(); Lookup(d);
        if(sleepingGunslingCacheDungeon!=d||gunslingNpcCacheDungeon!=d||sleepingGunslingCache[0]==a||
           gunslingNpcCache[0]==b||projectilesState.enemyTemplateCache["same"]==c||enemyPrefabsByGuid["same"]!=projectilesState.enemyTemplateCache["same"]||
           advancedDragunPrefabResolved==null||advancedDragunPrefabResolved==e||
           loads!=2||live!=2||hidden!=2||dragun!=2)throw new Exception("reload");
        if(challengeSnapshotTimer!=0f)throw new Exception("unexpected challenge change");
        return String.Format("PASS 6/6 (wiring, target gates, seed, warm, reset, reload); 1000 warm lookups: 0 extra calls; before/after reload totals: DB 1/{0}, live 1/{1}, hidden 1/{2}, Dragun 1/{3}",loads,live,hidden,dragun);
    }
}
$($clock.Substring($clock.IndexOf('namespace EtgMultiplayer')))
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[G5Fixture]::new().Run()
