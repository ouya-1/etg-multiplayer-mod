#requires -Version 7.0
param([switch]$RadialOnly)
# Compile real product members in memory; no Unity, game assembly, disk build, transport or deployment.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

# Exercise the current composition independently of the older whole-domain compatibility snapshot.
# This path emits no files or processes: compile verbatim product C#5 against actor/role boundaries only.
$radialPath = Join-Path $src 'Gameplay/ItemsAndOther/Items/EtgMultiplayerRadialSlowComposition.cs'
$radialUnit = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($radialPath),$cs5).GetRoot()
$radialLogic = @($radialUnit.Members[0].Members | Where-Object { $_.Identifier.ValueText -cin @('EtgmRadialSlowSources','RadialSlowCompositionHelper') })
if ($radialLogic.Count -ne 2) { throw 'Expected the two real radial logic types' }
$radialText = $radialUnit.Usings.ToString() + [Environment]::NewLine + 'namespace EtgMultiplayer {' +
    (($radialLogic | ForEach-Object ToString) -join [Environment]::NewLine) + '}'
$postfix = @($radialUnit.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'NativeRadialSlowPostfix' -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($postfix.Count -ne 1) { throw 'Expected one real Plugin postfix' }
$radialBoundary = @'
namespace UnityEngine {
    public class MonoBehaviour {}
    public static class Mathf { public static float Min(float x,float y){ return System.Math.Min(x,y); } }
}
public sealed class AIActor {
    public readonly Store gameObject=new Store();
    public float LocalTimeScale=1f;
    public sealed class Store {
        private readonly Dictionary<System.Type,object> components=new Dictionary<System.Type,object>();
        public T GetOrAddComponent<T>() where T:new() {
            object item;
            if(!components.TryGetValue(typeof(T),out item)) components[typeof(T)]=item=new T();
            return (T)item;
        }
    }
}
namespace EtgMultiplayer {
public sealed class EtgMultiplayerPlugin {
    public static EtgMultiplayerPlugin Instance;
    public bool sessionStarted, hosting, IsClient;
'@
$radialChecks = @'
}
public static class RadialCompositionCheck {
    private static int n;
    private static void Check(bool ok,string label) {if(!ok) throw new System.Exception(label); n++;}
    private sealed class Native : IEnumerator {
        internal readonly AIActor actor; internal readonly float scale; internal readonly object token=new object();
        internal bool running=true, failMove, failCurrent; internal int moves, reads; internal float scaleAtCurrent;
        internal Native(AIActor a,float s){actor=a; scale=s;}
        public bool MoveNext(){moves++; if(failMove)throw new System.InvalidOperationException("move"); actor.LocalTimeScale=scale; return running;}
        public object Current {get{reads++;scaleAtCurrent=actor.LocalTimeScale;if(failCurrent)throw new System.InvalidOperationException("current");return token;}}
        public void Reset(){throw new System.NotSupportedException();}
    }
    public static int Run() {
        var a=new AIActor(); var b=new AIActor(); var x=new Native(a,.2f); var y=new Native(a,.6f); var z=new Native(b,.8f);
        IEnumerator wrapped=x;
        EtgMultiplayerPlugin.NativeRadialSlowPostfix(a,ref wrapped); Check(object.ReferenceEquals(wrapped,x),"no instance");
        var host=new EtgMultiplayerPlugin(); EtgMultiplayerPlugin.Instance=host;
        for(int mask=0;mask<8;mask++){
            host.sessionStarted=(mask&1)!=0;host.hosting=(mask&2)!=0;host.IsClient=(mask&4)!=0;
            IEnumerator r=x;EtgMultiplayerPlugin.NativeRadialSlowPostfix(a,ref r);
            Check(object.ReferenceEquals(r,x)==(mask!=3),"host gate "+mask);
            if(mask==3)wrapped=r;
        }
        var state=a.gameObject.GetOrAddComponent<EtgmRadialSlowSources>();
        Check(x.moves==0 && state.sources.Count==0,"lazy wrapping");
        Check(wrapped.MoveNext() && object.ReferenceEquals(wrapped.Current,x.token) && x.moves==1 && x.reads==1,"forward exactly once");
        var wy=RadialSlowCompositionHelper.ComposeRadialSlow(a,y);var wz=RadialSlowCompositionHelper.ComposeRadialSlow(b,z);
        Check(wy.MoveNext() && y.scaleAtCurrent==.2f && object.ReferenceEquals(wy.Current,y.token) && state.sources.Count==2,"min before Current on overlap");
        Check(wz.MoveNext() && b.LocalTimeScale==.8f && a.LocalTimeScale==.2f,"actor isolation");
        ((System.IDisposable)wrapped).Dispose();
        Check(state.sources.Count==1 && state.sources.ContainsKey(y) && a.LocalTimeScale==.6f,"dispose only exiting source");
        y.running=false;
        Check(!wy.MoveNext() && y.reads==1 && y.moves==2 && a.LocalTimeScale==1f && state.sources.Count==0,"natural exit skips Current and restores 1");
        var keep=new Native(a,.4f);var wk=RadialSlowCompositionHelper.ComposeRadialSlow(a,keep);Check(wk.MoveNext(),"remaining source");
        for(int i=0;i<2;i++){
            var bad=new Native(a,.1f);var wb=RadialSlowCompositionHelper.ComposeRadialSlow(a,bad);
            Check(wb.MoveNext() && state.sources.Count==2,"exception setup");
            bad.failMove=i==0;bad.failCurrent=i==1;bool threw=false;
            try{wb.MoveNext();}catch(System.InvalidOperationException e){threw=e.Message==(i==0?"move":"current");}
            Check(threw && state.sources.Count==1 && state.sources.ContainsKey(keep) && a.LocalTimeScale==.4f,"fault removes only its iterator");
        }
        ((System.IDisposable)wk).Dispose();((System.IDisposable)wz).Dispose();
        Check(a.LocalTimeScale==1f && b.LocalTimeScale==1f && state.sources.Count==0,"empty actor cleanup");
        return n;
    }
}}
'@
if ($RadialOnly) {
    Add-Type -TypeDefinition ($radialText + [Environment]::NewLine + $radialBoundary + [Environment]::NewLine +
        $postfix[0].ToString() + [Environment]::NewLine + $radialChecks) -CompilerOptions @('/langversion:5')
    Write-Output ("PASS real actor/helper/postfix: {0} C#5 checks; native Unity/Harmony not executed" -f [EtgMultiplayer.RadialCompositionCheck]::Run())
    return
}

# Reuse the authority suite's member manifest, not a copy of its implementation. Read only
# string literals from its AST; do not execute that script, its build or its mutation controls.
$tokens = $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'test_active_item_authority.ps1'), [ref]$tokens, [ref]$errors)
if ($errors) { throw 'Unreadable authority manifest' }
$manifest = @($ast.FindAll({
    param($x)
    $x -is [Management.Automation.Language.HashtableAst] -and
        $x.KeyValuePairs.Item1.Value -contains 'EtgMultiplayerActiveEffects.cs'
},$true))
if ($manifest.Count -ne 1) { throw 'Expected one authority manifest' }
$members = @{}
foreach ($pair in $manifest[0].KeyValuePairs) {
    $members[$pair.Item1.Value] = @($pair.Item2.FindAll({
        param($v) $v -is [Management.Automation.Language.StringConstantExpressionAst]
    }, $true) | ForEach-Object { $_.Value } | Where-Object { $_ -notin '?ActiveItemWireId','?ReadActiveItem' })
}
$members['EtgMultiplayerActiveEffects.cs'] += @(
    'ActiveAimArmPrefix','ActiveAimCancelPrefix','ActiveAimChangedPostfix','ActiveAimReticlePostfix',
    'ActiveItemGoopLinePrefix','ActiveItemRadialControlPrefix','ActiveItemStrikePrefix','ActiveItemGoopCirclePrefix',
    'LocalOwnerForActiveItem','IsAnyManagedActiveItem','IsManagedActiveProfile',
    'ActiveItemUsePrefix','activeItemBlockedLogAt','HostHealHasRoom')
$members['EtgMultiplayerRoomDamageControlSummons.cs'] = @(
    'hostRadialSlowShopSeq','PlayerItemActiveElapsedField','RadialTrapProgram','RadialHammerProgram',
    'RadialBehaviorProgram','RadialActiveProgram','StartRadialOwnerClock','ApplyManagedRadialSlow',
    'HostProcessShopSlow','EligibleRoomItemTarget','HasRoomItemReplica','ClientWandCanBeUsedPostfix',
    'ClientWandDoEffectPrefix','CompleteFairyCapture','PrepareActiveRoomEffect','ApplyRoomWand',
    'ClientEmptyBottleCanBeUsedPostfix','ClientEmptyBottleFullCanBeConsumedPostfix','ClientEmptyBottleDoEffectPrefix',
    'HasClientReplicaInRoom','RadialSlowZoneProgram','HostRadialSlowNewEnemiesRoutine')
$members['EtgMultiplayerInstantSlow.cs'] = @('RadialSlowProgram','SlowTargetAlive')
$members['EtgMultiplayerMasteryHiddenFloorRules.cs'] = @('ShouldAllowClientEmptyBottleSoulUse','ShouldSendClientEmptyBottleSoulDamage')

# The authority manifest retains this entry for historical controls. Here the whole real namespace is appended below.
$members.Remove('EtgMultiplayerRadialSlowComposition.cs')
$byLeaf = @{}
foreach ($file in Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs') {
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint -or $byLeaf.ContainsKey($file.Name)) { throw "Ambiguous or linked input: $file" }
    $byLeaf[$file.Name]=$file.FullName
}
$protocol = Get-Content -Raw -LiteralPath $byLeaf['EtgMultiplayerProtocol.cs']
if ($protocol -notmatch 'const byte Revision = 255;' -or $protocol -notmatch 'const int CompatibilityRevision = 410;') {
    throw 'wire pin'
}
$spans = foreach ($name in $members.Keys) {
    if ($name -notmatch '^EtgMultiplayer\w+\.cs$') { throw "Unexpected source $name" }
    $raw = Get-Content -Raw -LiteralPath $byLeaf[$name]
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw, $cs5)
    $type = if ($name -eq 'EtgMultiplayerMasteryHiddenFloorRules.cs') {'MasteryHiddenFloorRules'} else {'EtgMultiplayerPlugin'}
    $decl = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq $type
    })
    if ($type -eq 'MasteryHiddenFloorRules') { 'private static class MasteryHiddenFloorRules {' }
    $seen = @{}
    foreach ($key in $members[$name]) {
        $id = $key.TrimStart('?')
        $nodes = @($decl.Members | Where-Object {
            $_.Identifier.ValueText -ceq $id -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -ccontains $id)
        })
        if (!$nodes.Count -and !$key.StartsWith('?')) { throw "Missing $name $key" }
        foreach ($node in $nodes) {
            if (!$seen[$node.SpanStart]) { $seen[$node.SpanStart]=$true; $node.ToString() }
        }
    }
    if ($type -eq 'MasteryHiddenFloorRules') { '}' }
    if ($name -eq 'EtgMultiplayerRoomDamageControlSummons.cs') {
        $zone = ($decl.Members | Where-Object { $_.Identifier.ValueText -eq 'ApplyRadialSlowInterfaceTrapPrefix' }).ToString()
        if ($zone -notmatch 'RadialSlowCompositionHelper\.ComposeRadialSlow\(actor,\s*__instance\.RadialSlowZoneProgram' -or $zone -match 'actor.CenterPosition') {
            throw 'Initial room actors must subscribe without a one-time distance filter'
        }
    }
}

# Extend only the native boundaries, never the extracted product methods. The fixture's old
# profile table is retained to simulate a host which has not implemented the room-target profile.
$stub = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'ActiveItemAuthorityTests.cs')).Replace([string][char]13,'')
$stub = $stub.Substring(0,$stub.IndexOf('public static class ActiveItemAuthorityTest'))
function Boundary([string]$old,[string]$new) {
    if ($stub.IndexOf($old) -lt 0 -or $stub.IndexOf($old) -ne $stub.LastIndexOf($old)) { throw "Fixture anchor: $old" }
    Set-Variable -Scope 1 -Name stub -Value $stub.Replace($old,$new)
}
Boundary '/*REVISION*/137' '255'
Boundary 'public enum EscapeSealedRoomStyle' 'public bool IsGhost; public Transform transform = new Transform(); public RoomHandler CurrentRoom; public enum EscapeSealedRoomStyle'
Boundary 'public bool consumable;' 'public PlayerController LastOwner; public bool IsCurrentlyActive, IsOnCooldown, consumable; public float m_activeElapsed; public bool CanBeUsed(PlayerController p){return true;}'
Boundary 'public bool IsOrange;' 'public bool IsOrange, HealsBothPlayers, HasHealingSynergy, DoesRevive, ProvidesTemporaryDamageBuff;'
Boundary 'public bool RequireEnemiesInRoom;' 'public bool RequireEnemiesInRoom, IsCigarettes, IsKageBunshinItem, SpawnRadialCopies, HasOverrideSynergyItem;'
Boundary 'public static float ScaledTimeSinceStartup;' 'public static float ScaledTimeSinceStartup, DeltaTime=.25f;'
Boundary 'public static int RoundToInt' 'public static float Lerp(float a,float b,float t){return a+(b-a)*Math.Min(1,Math.Max(0,t));} public static int RoundToInt'
Boundary 'public float x, y;' 'public static Vector2 up=new Vector2(0,1); public static float Distance(Vector2 a,Vector2 b){return (a-b).magnitude;} public IntVector2 ToIntVector2(VectorConversions t){return ToIntVector2();} public float x, y;'
Boundary 'public float x, y, z;' 'public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);} public float x, y, z;'
Boundary 'public int circles, lines;' 'public static Vector2 A,B; public static int Calls; public int circles, lines;'
Boundary '{ lines++; }' '{ lines++; Calls++; A=start; B=end; lastRadius=radius; }'
Boundary 'public int enemies;' 'public Action<AIActor> OnEnemyRegistered; public List<AIActor> live=new List<AIActor>(), replicas=new List<AIActor>(); public List<AIActor> GetActiveEnemies(ActiveEnemyType t){return live;} public int enemies;'
Boundary 'public bool IsAlive = true;' 'public bool IsBoss; public bool IsAlive = true;'
Boundary 'public bool IsNormalEnemy = true;' 'public bool IsGone, erased; public Journal encounterTrackable; public void EraseFromExistence(){erased=IsGone=true;} public static void Spawn(AIActor a,IntVector2 pos,RoomHandler r,bool b){} public bool IsNormalEnemy = true;'
Boundary 'public class Dungeon {' 'public class Dungeon : RoutineSink {'
Boundary 'public RoomHandler Room;' 'public bool hasPos=true; public int floor; public RoomHandler Room;'
Boundary 'public class RadialSlowItem : PlayerItem' 'public class RadialSlowItem : AffectEnemiesInRadiusItem'
Boundary 'public float EffectRadius = 5f' @'
public bool AllowStealing; public float EffectTime;
public IEnumerator ProcessTrapSlow(ProjectileTrapController trap){trap.applied++; yield break;}
public IEnumerator ProcessHammerSlow(ForgeHammerController hammer){hammer.applied++; yield break;}
public IEnumerator ProcessBehaviorSpeculatorSlow(BehaviorSpeculator behavior){behavior.applied++; yield break;}
public int starts;
public IEnumerator HandleActive(){IsCurrentlyActive=true; starts++; yield return null; IsCurrentlyActive=false;}
public float EffectRadius = 5f
'@
Boundary 'private IEnumerator RadialSlowProgram(' 'private IEnumerator UnusedRadialStub('
Boundary 'private bool IsManagedActiveProfile(' 'private bool LegacyProfile('
$stub = $stub.Replace('SendActiveItemUsed(slot, itemId, ordinal, profile,','SendActiveItemUsed(new Peer {assignedSlot=slot}, itemId, ordinal, profile,')
# The current teleporter seam takes the item argument; no installed catalog is needed here.
$stub = $stub -replace '#if INSTALLED_PICKUP_FIXTURE\s+TeleporterPrototypeItem item,\s+#endif','TeleporterPrototypeItem item,'
# Keep the real eligibility function for current peers, and route the simulated legacy peer
# to its older profile table without changing the production handler.
$native = @'
public class Journal { public Journal journalData { get{return this;} } public string PrimaryDisplayName; }
public enum VectorConversions { Floor }
public enum CoreDamageTypes { None }
public class EscapeRopeItem : PlayerItem {}
public class EmptyBottleItem : PlayerItem {
    public enum EmptyBottleContents { NONE,FAIRY,ENEMY_SOUL }
    public EmptyBottleContents Contents;
    public float SoulDamage;
    public GameObject OnBurstDamageVFX;
}
public class WandOfWonderItem : PlayerItem {
    public float ItemChance=1, GunChance, EnemyChance, VanishChance;
    public int MaxItemsPerRoom=1,MaxGunsPerRoom=1;
    public bool AffectsAllEnemiesInRoom;
    public GameObject OnEffectVFX;
    public Table ItemTable=new Table(), GunTable=new Table();
}
public class Table { public GameObject SelectByWeight(){return new GameObject();} }
public static class LootEngine { public static int drops; public static void SpawnItem(GameObject g,Vector2 at,Vector2 v,float f){drops++;} }
public static class SpawnManager { public static void SpawnVFX(GameObject g,Vector2 at,Quaternion q){} }
public class EnemyDatabaseEntry { public bool isNormalEnemy,isInBossTab; public T GetPrefab<T>() where T:new(){return new T();} }
public class EnemyDatabase { public static EnemyDatabase Instance=new EnemyDatabase(); public List<EnemyDatabaseEntry> Entries=new List<EnemyDatabaseEntry>(); }
public class AffectEnemiesInRadiusItem : PlayerItem {}
public class tk2dBaseSprite { public Transform transform=new Transform(); public Vector2 WorldCenter { get{return transform.position;} } }
public class RoutineSink {
    public int applied;
    public bool isActiveAndEnabled=true;
    public void StartCoroutine(IEnumerator r){r.MoveNext();}
}
public class ProjectileTrapController : RoutineSink { public Transform shootPoint=new Transform(); }
public class ForgeHammerController : RoutineSink { public tk2dBaseSprite sprite=new tk2dBaseSprite(); }
public class BehaviorSpeculator : RoutineSink {}
public class Body { public object PrimaryPixelCollider=new object(); public Vector2 UnitCenter; }
public class MajorBreakable : RoutineSink { public Body specRigidbody=new Body(); public BehaviorSpeculator behaviorSpeculator=new BehaviorSpeculator(); }
public class AIAnimator {public float FpsScale;}
public class BaseShopController : RoutineSink {
    public GameObject shopkeepFSM=new GameObject();
    public bool WasCaughtStealing;
    public Vector2 CenterPosition;
    public void SetCapableOfBeingStolenFrom(bool x,string key){applied++;}
}
public static class StaticReferenceManager {
    public static List<ProjectileTrapController> AllProjectileTraps=new List<ProjectileTrapController>();
    public static List<ForgeHammerController> AllForgeHammers=new List<ForgeHammerController>();
    public static List<MajorBreakable> AllMajorBreakables=new List<MajorBreakable>();
    public static List<BaseShopController> AllShops=new List<BaseShopController>();
}
public static class AccessTools {
    public static MethodInfo Method(Type t,string n){return t.GetMethod(n);}
    public static FieldInfo Field(Type t,string n){return t.GetField(n);}
}
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    private enum ClientGameplayReadiness { Ready }
    private ClientGameplayReadiness clientGameplayReadiness=ClientGameplayReadiness.Ready;
    private int clientReadinessBlockMask=0;
    private int ActiveItemWireId(int id){return id;}
    private PlayerItem ReadActiveItem(int id){
        PlayerItem item=PickupObjectDatabase.GetById(id) as PlayerItem;
        // This test's old peer resolves the pickup, but does not know the new capability.
        if (legacy && (item is WandOfWonderItem || item is EmptyBottleItem)) return new PlayerItem {PickupObjectId=id};
        return item;
    }
    private bool legacy;
    private bool IsCoopDown(int slot){return false;}
    private readonly List<AIActor> clientItemReplicaTargets=new List<AIActor>();
    private List<AIActor> PlayerReplicaRoomTargets(RoomHandler room,List<AIActor> buf){return room.replicas;}
    private void QueueClientRoomReplicaDamage(RoomHandler room,Vector2 at,float radius,float damage,CoreDamageTypes dmg,bool all,GameObject fx){throw new Exception("unexpected soul damage");}
'@
$checks = @'
    private static int checks;
    private static void Assert(bool ok,string name){
        if(!ok)throw new Exception("FAIL "+name);
        checks++;
    }
    private static void Register(PlayerController player, PlayerItem item,int id){
        item.PickupObjectId=id;item.LastOwner=player;
        player.activeItems.Add(item); PickupObjectDatabase.Items[id]=item;
    }
    private static void Close(EtgMultiplayerPlugin c, EtgMultiplayerPlugin h, byte[] answer) {
        long before=h.TestConfirmed;
        c.TestReceiveWithoutAdvancing(answer);
        h.TestHostRequest(c.TestLastRequestBytes);
        Instance=c; // fixture advances host coroutines in this same process
        Assert(c.TestPendingCount==0 && h.TestConfirmed==before+1,"owner receipt settles");
    }
    public static void RunR3() {
        var c=new EtgMultiplayerPlugin(); var h=new EtgMultiplayerPlugin();
        c.TestConfigureClient(2); Instance=c;
        h.TestConfigureHost(2,"11223344-1111-1111-1111-111111111111");
        h.TestCoopPosition(2,0,0);
        var room=new RoomHandler(); var owner=new PlayerController {CurrentRoom=new RoomHandler()};
        GameManager.Instance.PrimaryPlayer=owner;
        h.remotePlayers[2]=new Peer{Room=room,assignedSlot=2};
        ActiveItemAnswer.prepareRoomEffect=PrepareActiveRoomEffect;

        var line=new DirectionalAttackActiveItem();Register(owner,line,51);
        byte flags,low; Vector2 aim;
        Assert(!PendingActiveItemRequest.EncodeLineAim(Vector2.zero,out flags,out low),"zero aim");
        Assert(!PendingActiveItemRequest.EncodeLineAim(new Vector2(float.NaN,0),out flags,out low),"nonfinite aim");
        for(int j=0;j<360;j++){
            double rad=j*Math.PI/180;
            var unit=new Vector2((float)Math.Cos(rad),(float)Math.Sin(rad));
            Assert(PendingActiveItemRequest.EncodeLineAim(unit*3,out flags,out low)
                && (flags&128)==0 && PendingActiveItemRequest.ResolveLineAim(flags,low,Vector2.zero,Vector2.zero,out aim)
                && (unit-aim).magnitude<.0002f,"angular round-trip");
        }
        var start=new Vector2(.6f,.8f);
        h.TestCoopPosition(2,start.x,start.y); // zero legacy difference despite a valid native angle
        ActiveAimArmPrefix(line,owner);
        Assert(!ActiveItemGoopLinePrefix(line,start,start),"line submitted");
        ActiveItemUsePostfix(line,false);
        byte[] request=c.TestLastRequestBytes;
        Assert(request.Length==28 && request[7]==255 && request[24]==3 && request[25]==0
            && BitConverter.ToSingle(request,16)==start.x && BitConverter.ToSingle(request,20)==start.y
            && (request[26]&0x40)!=0 && (request[26]&128)==0,"legacy world start retained");
        c.TestTickRequests(.2f,.2f);
        Assert(Convert.ToBase64String(c.TestLastRequestBytes)==Convert.ToBase64String(request),"retry retains aim");
        h.TestHostRequest(request);
        Assert((DeadlyDeadlyGoopManager.A-start*2).magnitude<.001f && (DeadlyDeadlyGoopManager.B-start*6).magnitude<.002f
            && DeadlyDeadlyGoopManager.lastRadius==line.barrageRadius,"moved origin and host geometry");
        h.TestHostRequest(request);
        Assert(DeadlyDeadlyGoopManager.Calls==1,"line applied once");
        byte[] changed=(byte[])request.Clone();changed[27]^=1;
        h.TestHostRequest(changed);
        Assert(h.TestAnswerAt(2)[6]==ActiveItemReasonDeferred,"aim participates in replay identity");
        Close(c,h,h.TestAnswerAt(0));
        h.TestCoopPosition(2,0,0); Time.unscaledTime=2;
        c.TestSubmit(line,3,new Vector2(1,0)); ActiveItemUsePostfix(line,false);
        h.TestHostRequest(c.TestLastRequestBytes);
        Assert(DeadlyDeadlyGoopManager.A==new Vector2(1,0) && DeadlyDeadlyGoopManager.B==new Vector2(5,0),"legacy unmarked path");
        Close(c,h,h.TestAnswerAt(h.TestBroadcastAnswers-1));
        Console.WriteLine("PASS directional aim: 360 bearings, moving origin, legacy start, replay and receipt");

        var target=new TargetedAttackPlayerItem();Register(owner,target,52);target.strikeExplosionData.damage=1;
        var other=new TargetedAttackPlayerItem {PickupObjectId=52,numberOfUses=25};
        ActiveAimArmPrefix(other,owner);
        for(int mode=0;mode<4;mode++) {
            target.numberOfUses=4;target.CurrentRoomCooldown=0;target.CurrentTimeCooldown=0;target.CurrentDamageCooldown=0;
            ActiveAimArmPrefix(target,owner);
            target.IsCurrentlyActive=true;
            var reticle=new tk2dBaseSprite(); reticle.transform.position=new Vector2(30,40);
            ActiveAimReticlePostfix(target,owner,reticle);
            Assert(Math.Abs(reticle.WorldCenter.magnitude-10)<.001f && c.ActiveItemReach(target,1)==11,"reticle versus pose tolerance");
            target.numberOfUses=3;target.CurrentRoomCooldown=2;target.CurrentDamageCooldown=33;target.CurrentTimeCooldown=5;
            ActiveItemUsePostfix(target,false); // first Use returned false, but charged the item
            Assert(ActiveItemUsePrefix(target,owner),"second press admitted");
            uint strike=c.TestSubmit(target,1,reticle.WorldCenter),goop=c.TestSubmit(target,2,reticle.WorldCenter);
            ActiveItemUsePostfix(target,false);target.IsCurrentlyActive=false;ActiveAimChangedPostfix(target,false);
            Assert(!ActiveItemUsePrefix(target,owner),"pending instance protected");
            c.TestReceive(c.TestBuildAnswer(2,52,goop,2,Vector2.zero,0,6));
            Assert(c.TestPendingCount==2,"deferral never settles");
            byte result=(byte)(mode==1?1:0), reason=(byte)(mode==2?7:mode==1?0:2);
            c.TestReceive(c.TestBuildAnswer(2,52,goop,2,Vector2.zero,result,reason));
            Assert(target.numberOfUses==3 && target.CurrentDamageCooldown==33,"first outcome cannot restore");
            c.TestReceive(c.TestBuildAnswer(2,52,strike,1,Vector2.zero,(byte)(mode==3?1:0),(byte)(mode==3?0:2)));
            Assert(c.TestPendingCount==0 && target.numberOfUses==(mode==0?4:3)
                && target.CurrentRoomCooldown==(mode==0?0:2) && target.CurrentTimeCooldown==(mode==0?0:5)
                && target.CurrentDamageCooldown==(mode==0?0:33),"all refused vs executed or unknown");
        }
        Assert(PendingActiveUseBatch.armed.ContainsKey(other),"same pickup id different instance");
        ActiveAimCancelPrefix(other);Assert(!PendingActiveUseBatch.armed.ContainsKey(other),"cancel discards charge");
        Console.WriteLine("PASS pre-arm: per instance, mouse clamp, deferred, rejected, both partial orders and unknown");
        var slow=new RadialSlowItem(); Register(owner,slow,53);
        var box=new MajorBreakable();var missing=new MajorBreakable();
        missing.specRigidbody.PrimaryPixelCollider=null;
        StaticReferenceManager.AllMajorBreakables.Add(box);StaticReferenceManager.AllMajorBreakables.Add(missing);
        var trap=new ProjectileTrapController();trap.shootPoint.position=new Vector2(5,0);
        var disabled=new ProjectileTrapController {isActiveAndEnabled=false};
        var hammer=new ForgeHammerController();hammer.sprite.transform.position=new Vector2(5.01f,0);
        StaticReferenceManager.AllProjectileTraps.Add(disabled);
        StaticReferenceManager.AllForgeHammers.Add(hammer);
        Assert(h.ApplyManagedRadialSlow(slow,room,Vector2.zero)==0 && box.behaviorSpeculator.applied==1
            && missing.behaviorSpeculator.applied==0 && disabled.applied==0 && hammer.applied==0,"breakable-only no gate");
        StaticReferenceManager.AllProjectileTraps.Add(trap);
        hammer.sprite.transform.position=new Vector2(3,4);
        ActiveItemRadialControlPrefix(slow,owner);ActiveItemUsePostfix(slow,false);
        request=c.TestLastRequestBytes;
        h.TestHostRequest(request);h.TestHostRequest(request);
        byte[] answer=h.TestAnswerAt(h.TestBroadcastAnswers-1);
        Assert(answer[5]==1 && answer[27]==1 && slow.starts==0 && hammer.applied==1 && trap.applied==1
            && box.behaviorSpeculator.applied==2,"host schedules world once, no owner timer");
        Close(c,h,answer);
        Assert(slow.starts==1 && slow.IsCurrentlyActive,"native owner gate only after acceptance");
        slow.IsCurrentlyActive=false;c.TestReceive(answer);
        Assert(slow.starts==1 && hammer.applied==1,"retry does not restart clock or world");
        StaticReferenceManager.AllProjectileTraps.Clear();StaticReferenceManager.AllForgeHammers.Clear();
        var shop=new BaseShopController();StaticReferenceManager.AllShops.Add(shop);
        slow.AllowStealing=true;
        Assert(h.ApplyManagedRadialSlow(slow,room,Vector2.zero)==1 && shop.applied==1,"eligible shop starts gate");
        var enemy=new AIActor();room.live.Add(enemy);slow.AllowStealing=false;
        Assert(h.ApplyManagedRadialSlow(slow,room,Vector2.zero)==1 && enemy.LocalTimeScale<1,"same-room enemy gate");
        room.live.Clear();
        Console.WriteLine("PASS radial: enemies, traps, hammers, breakable-only exclusion, shops and owner ACK gate");

        Instance=c;
        var bottle=new EmptyBottleItem();Register(owner,bottle,54);
        var wand=new WandOfWonderItem();Register(owner,wand,55);
        var boss=new AIActor();boss.healthHaver.IsBoss=true;
        var dead=new AIActor();dead.healthHaver.IsAlive=false;
        owner.CurrentRoom.replicas.Add(boss);owner.CurrentRoom.replicas.Add(dead);
        bool usable=false;
        ClientWandCanBeUsedPostfix(wand,owner,ref usable); Assert(!usable,"boss and dead cannot enable wand");
        ClientEmptyBottleCanBeUsedPostfix(bottle,owner,ref usable); Assert(!usable,"non-fairy cannot enable bottle");
        var replica=new AIActor {encounterTrackable=new Journal{PrimaryDisplayName="#GUNFAIRY_ENCNAME"}};
        owner.CurrentRoom.replicas.Add(replica);
        ClientWandCanBeUsedPostfix(wand,owner,ref usable);Assert(usable,"wand sees replica");
        usable=false;ClientEmptyBottleCanBeUsedPostfix(bottle,owner,ref usable);Assert(usable,"empty bottle sees fairy");
        usable=false;ClientEmptyBottleFullCanBeConsumedPostfix(bottle,owner,ref usable);Assert(usable,"same fairy for both checks");
        h.legacy=true;
        Assert(!h.LegacyProfile(bottle,15) && !h.LegacyProfile(wand,15),"legacy table cannot dispatch room action");
        foreach(PlayerItem unsupported in new PlayerItem[]{bottle,wand}) {
            unsupported.numberOfUses=2;
            if(unsupported==bottle) ClientEmptyBottleDoEffectPrefix(bottle,owner);
            else ClientWandDoEffectPrefix(wand,owner);
            unsupported.numberOfUses--;unsupported.CurrentTimeCooldown=5;
            ActiveItemUsePostfix(unsupported,false);
            request=c.TestLastRequestBytes;
            Assert(request.Length==28 && request[24]==15 && request[26]==0 && request[27]==0,"room framing");
            long executed=h.TestExecutedCount;
            h.TestHostRequest(request);answer=h.TestAnswerAt(h.TestBroadcastAnswers-1);
            Assert(answer[5]==0 && answer[6]==ActiveItemReasonProfile && h.TestExecutedCount==executed,"old receiver profile rejection");
            Close(c,h,answer);
            Assert(unsupported.numberOfUses==2 && unsupported.CurrentTimeCooldown==0 && !replica.erased && LootEngine.drops==0,
                "old receiver no charge, effect or orphan ordinal");
        }
        h.legacy=false;
        var fairy=new AIActor {encounterTrackable=replica.encounterTrackable};
        room.live.Add(fairy);
        Assert(!ClientEmptyBottleDoEffectPrefix(bottle,owner),"capture replaces local world action");
        ActiveItemUsePostfix(bottle,false);
        h.TestHostRequest(c.TestLastRequestBytes);
        Assert(fairy.erased && !replica.erased && bottle.Contents==EmptyBottleItem.EmptyBottleContents.NONE,"host capture before grant");
        Close(c,h,h.TestAnswerAt(h.TestBroadcastAnswers-1));
        Assert(bottle.Contents==EmptyBottleItem.EmptyBottleContents.FAIRY,"owner grant");
        var a=new AIActor();var b=new AIActor();room.live.Add(a);room.live.Add(b);room.live.Add(boss);
        wand.AffectsAllEnemiesInRoom=true;
        Assert(!ClientWandDoEffectPrefix(wand,owner),"wand replaces local roll");ActiveItemUsePostfix(wand,false);
        request=c.TestLastRequestBytes;h.TestHostRequest(request);h.TestHostRequest(request);
        Assert(a.erased && b.erased && !boss.erased && !replica.erased && LootEngine.drops==1,"host rolls once with caps");
        Close(c,h,h.TestAnswerAt(h.TestBroadcastAnswers-1));
        Console.WriteLine("PASS room items: replica eligibility, host-only capture/roll, legacy refusal, refund and receipt");

        var moving=new AIActor {CenterPosition=new Vector2(6,0)};
        var zone=RadialSlowCompositionHelper.ComposeRadialSlow(moving,h.RadialSlowZoneProgram(moving,Vector2.zero,5,.5f,.5f,.5f,.2f,0));
        Assert(zone.MoveNext() && moving.LocalTimeScale==1,"starts outside");
        moving.CenterPosition=new Vector2(3,4);
        Assert(zone.MoveNext() && Math.Abs(moving.LocalTimeScale-.2f)<.001f,"enters at radius");
        moving.CenterPosition=new Vector2(7,0);
        Assert(zone.MoveNext() && moving.LocalTimeScale==1,"exits during hold");
        moving.CenterPosition=Vector2.zero;
        Assert(zone.MoveNext() && Math.Abs(moving.LocalTimeScale-.2f)<.001f,"re-enters before exit ramp");
        Assert(zone.MoveNext() && Math.Abs(moving.LocalTimeScale-.6f)<.001f,"exit ramp");
        Assert(zone.MoveNext() && !zone.MoveNext() && moving.LocalTimeScale==1,"composition cleans up");
        var late=new AIActor {CenterPosition=new Vector2(0,8)};
        var registrations=h.HostRadialSlowNewEnemiesRoutine(room,Vector2.zero,5,.5f,.5f,.5f,.2f);
        Assert(registrations.MoveNext() && registrations.MoveNext(),"late listener");
        room.OnEnemyRegistered(late);
        Assert(late.LocalTimeScale==1,"late initially outside");
        late.CenterPosition=Vector2.zero;h.TestAdvanceCoroutines(0f); // one fixture frame
        Assert(Math.Abs(late.LocalTimeScale-.2f)<.001f,"late target enters with current phase");
        h.TestAdvanceCoroutines(0f);
        Assert(Math.Abs(late.LocalTimeScale-.6f)<.001f,"late exit ramp does not restart duration");
        while(registrations.MoveNext()){}
        Assert(room.OnEnemyRegistered==null,"late listener removed");
        Console.WriteLine("PASS Time Slow: moving and late targets, phase, composition and cleanup");
        Console.WriteLine("SUMMARY checks="+checks+" failures=0 wire=255 compat=410 nativeUnityExecution=false");
    }
}}
'@
$code = 'using System.Reflection;using System.Runtime.InteropServices;' + [Environment]::NewLine +
    $stub + [Environment]::NewLine + $native + [Environment]::NewLine +
    ($spans -join [Environment]::NewLine) + [Environment]::NewLine + $checks
$radialTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($radialText,$cs5)
$code += [Environment]::NewLine + $radialTree.GetRoot().Members[0].ToString()
Add-Type -TypeDefinition $code -CompilerOptions @('/langversion:5','/define:ACTIVE_ITEM_AUTHORITY_BOUNDARY;ACTIVE_ITEM_RETIREMENT_WINDOW;RADIAL_SLOW_COMPOSITION_HELPER','/nowarn:0649,0169,0414')
[EtgMultiplayer.EtgMultiplayerPlugin]::RunR3()
