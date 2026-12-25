#requires -Version 7.0
param([string]$SourceRoot = (Join-Path $PSScriptRoot '../../../..'),
    [string]$DecompiledRoot = (Join-Path $SourceRoot '../decompiled'))
$ErrorActionPreference = 'Stop'
. (Join-Path $SourceRoot 'tools/test_input_index.ps1')
$session = Join-Path $SourceRoot 'src/Session'
$index = New-TestInputIndex -SourceFiles @(
    (Join-Path $session 'EtgMultiplayerRecoveryState.cs'),
    (Join-Path $SourceRoot 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickupState.cs'))
$names = @'
RecoveryEquipment RecoveryInventory CaptureRecoveryEquipment CaptureRecoveryInventory
ResolveRecoveryPassive RecoveryItemField RecoveryEffectValue ReplacedItemListeners
ExcludeRecoveryCompanionModifiers ExcludeRecoveryGunModifiers ExcludeRecoveryModifier
ExcludeRecoveryActiveModifiers RequireRecovery RecoveryItemMounted MountRecoveryItem
RecoveryPluginAssembly RecoveryPluginComponent ExcludeRecoveryPlayerModifiers TransferRecoveryGunGrowth MountRecoveryGun
CaptureRecoveryChallengeMode InstallRecoveryChallengeHooks RecoveryChallengeChangeBegin RecoveryChallengeChangeFinished
InvalidateRecoveryChallengeMode RecoveryChallengeSceneLoaded RecoveryTemporaryModifierTranspiler AddRecoveryTemporaryModifier RemoveRecoveryTemporaryModifier
ValidateRecoveryInventory EncodeRecoveryPickupState DecodeRecoveryPickupState WriteRecoveryEquipment ReadRecoveryEquipment
EncodeRecoveryInventory DecodeRecoveryInventory ValidateRecoveryAssets CreateRecoveryItem DeserializeRecoveryItem
CheckRecoveryInventoryQuarantine ApplyRecoveryInventory RecoveryApplyScopeCore applyingRecovery
PickupState PickupStateReplayScopeCore EquipmentKind WasPlayerEquipment EquipmentModifiers AppendedCurse CapturePickupStateCore
PickupStateEncodedSize TryMetronomeLayout TryMetronomeGun EncodePickupState EncodePickupStateCore DecodePickupStateCore
ApplyPickupState ReconstructMergedVolley RestoreChargeCapacityAfterStart
'@ -split '\s+'
$fields = 'PlatinumProgress','PlatinumDamage','PlatinumRate','PlatinumRebuild','recoveryTemporaryModifiers',
    'MaxRecoveryBytes','RecoverySelectedItem','recoveryApplyScope','recoveryInventoryQuarantine','recoveryActiveItems',
    'recoveryChallengeChangeDepth','recoveryChallengeNoneKnown','MaxPickupStateBytes','PickupStateMinimum',
    'PassivePickedThisRun','ActivePickedThisRun','pickupStateReplay'
$members = foreach ($tree in $index.Compilation.SyntaxTrees) {
    $tree.GetRoot().DescendantNodes() | Where-Object {
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
        ($_.Identifier.ValueText -in $names -or $_.Declaration.Variables.Identifier.ValueText -in $fields)
    } | ForEach-Object ToString
}
$refs = foreach ($name in 'RecoveryPickupState','RecoveryPickupRefs') {
    $unit = Get-Content -Raw (Join-Path $session "EtgMultiplayer$name.cs")
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($unit).GetRoot().Members[0].ToString()
}
function NativeType([string]$name) {
    $source = Get-Content -Raw -LiteralPath (Join-Path $DecompiledRoot "$name.cs")
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot().Members[0]
}
$controller = NativeType PlayerController
$nativeSave = (NativeType MidGamePlayerData).DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.ToString().Contains('ignoredForSaveData')
}
if (!$nativeSave) { throw 'Missing native modifier save loop' }
$stats = NativeType PlayerStats
$multiply = $stats.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.Condition.ToString().EndsWith('< owner.ownerlessStatModifiers.Count')
} | Select-Object -First 1
$meat = $controller.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.ToString().Contains('ownerlessStatModifiers[i].isMeatBunBuff')
}
$brace = (NativeType MachoBraceItem).Members | Where-Object {
    $_.Identifier.ValueText -in 'Awake','HandleDamageBoost','HandleProjectileFired','HandleBeamTick','Pickup','HandleRollStarted' -or
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
}
$rage = (NativeType RagePassiveItem).Members | Where-Object {
    $_.Identifier.ValueText -in 'Pickup','HandleReceivedDamage','HandleRage' -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
}
$otherSources = foreach ($name in 'MachoBraceSynergyProcessor','ThrownGunPassiveItem','EyeOfTheTigerItem',
    'NanomachinesItem','TableFlipItem','MotionTriggeredStatSynergyProcessor') {
    $source = (NativeType $name).Members | Where-Object { $_.ToString().Contains('ownerlessStatModifiers.Add(') }
    $calls = $source.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.ToString() -match '\.ownerlessStatModifiers\.(Add|Remove)\(' }
    if ($calls.Count -ne 2) { throw "Expected native temporary pair: $name" }
    $owner = $calls[0].Expression.Expression.Expression.Expression.ToString()
    $modifier = $calls[0].Expression.ArgumentList.Arguments[0].ToString()
    $boundary = if ($source.ReturnType.ToString() -eq 'IEnumerator') { 'yield return null;' } else { 'TakeSnapshot();' }
    $method = $source.Identifier.ValueText
    $run = if ($boundary -eq 'yield return null;') { "var timer=$method(); timer.MoveNext(); TakeSnapshot(); timer.MoveNext();" } else { "$method();" }
    @"
class $name : TimedSource {
    $($source.ReturnType) $method() {
        var $owner=player; var $modifier=bonus;
        $($calls[0]) $boundary $($calls[1])
    }
    public override void Trigger() { $run }
}
"@
}
$timed = @"
abstract class TimedSource {
    public PlayerController player; public StatModifier bonus; public Action TakeSnapshot;
    public abstract void Trigger();
}
$($otherSources -join "`n")
class MachoBraceItem : PassiveItem {
    $($brace -join "`n")
    public MachoBraceItem() { DamageMultiplier=1.3f; DamageBoostDuration=.4f; Awake(); }
    void EnableVFX(PlayerController target) {} void DisableVFX(PlayerController target) {}
}
class RagePassiveItem : PassiveItem {
    $($rage -join "`n")
    public RagePassiveItem() { Duration=5; }
}
"@
$timed = $timed -replace '(\w+\.ownerlessStatModifiers)\.(Add|Remove)\((\w+)\);','HarmonyLib.Harmony.$2(MethodBase.GetCurrentMethod(), $1, $3);'
$platinum = (NativeType PlatinumBulletsItem).Members | Where-Object {
    $_.Identifier.ValueText -in 'Pickup','BraveOnLevelWasLoaded','UpdateContributions','HandlePostProcessProjectile',
        'HandleHitEnemy','HandlePostProcessBeam','HandlePostProcessBeamTick','Drop','OnDestroy' -or
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
}
$flask = (NativeType EstusFlaskItem).Members | Where-Object {
    $_.Identifier.ValueText -in 'Pickup','ResetFlaskForFloor','CanBeUsed','DoEffect','RemainingDrinks'
}
$sack = (NativeType RatPackItem).Members | Where-Object {
    $_.Identifier.ValueText -in 'EatBullet','CanBeUsed','DoEffect','ContainedBullets'
}
$active = (NativeType PlayerItem).Members
$cache = ($active | Where-Object { $_.Identifier.ValueText -eq 'Start' }).Body.Statements | Where-Object { $_.ToString().StartsWith('m_cachedNumberOfUses =') }
$use = ($active | Where-Object { $_.Identifier.ValueText -eq 'Use' }).Body
$consume = $use.DescendantNodes() | Where-Object { $_.Condition -and $_.Condition.ToString() -eq 'UsesNumberOfUsesBeforeCooldown' -and $_.ToString().Contains('numberOfUses--') }
$cooldown = $use.Statements | Where-Object { $_.Condition -and $_.Condition.ToString().Contains('numberOfUses <= 0') }
$native = @"
class EstusFlaskItem : PlayerItem {
    public int numDrinksPerFloor=2, m_remainingDrinksThisFloor;
    public string HasDrinkSprite="full", NoDrinkSprite="empty";
    PlayerController m_owner;
    IEnumerator HandleDrinkEstus(PlayerController user) { yield break; }
    $($flask -join "`n")
}
class RatPackItem : PlayerItem {
    public int m_containedBullets, MaxContainedBullets=30;
    public BurstProbe Burst=new BurstProbe();
    public void Swallow() { EatBullet(new Projectile { Owner=new AIActor() }); }
    $($sack -join "`n")
}
class FoldingTableItem : PlayerItem {
    public void Start() { $cache }
    public int cooldowns;
    public void ConsumeTable(PlayerController user) { $consume $cooldown }
    void ApplyCooldown(PlayerController user) { cooldowns++; }
    void AfterCooldownApplied(PlayerController user) { }
}
$(NativeType StatModifier)
class PlatinumBulletsItem : PassiveItem {
    $($platinum -join "`n")
    internal float Total => m_totalBulletsFiredNormalizedByFireRate;
    void ProcessGunShader(Gun gun) {} void RemoveGunShader(Gun gun) {}
    public int Kills;
    void HandleEnemyKilled(PlayerController owner,HealthHaver enemy) { Kills++; }
    void HandleGunChanged(Gun previous,Gun current,bool changed) {}
}
public class ProjectileVolleyData {}
public class PlayerStats {
    public Action<ProjectileVolleyData> AdditionalVolleyModifiers;
    $($stats.Members | Where-Object { $_.Identifier.ValueText -eq 'StatType' })
    internal float Value(PlayerController owner, StatType stat) {
        float num=0; float[] array=new float[256],array2=Enumerable.Repeat(1f,256).ToArray();
        $multiply
        return array2[(int)stat];
    }
    internal void RecalculateStats(PlayerController owner,bool heal=false,bool reset=false) { Value(owner,StatType.Damage); }
}
$timed
"@
$player = @"
$($controller.Members | Where-Object { $_.Identifier.ValueText -eq 'UpdateTurboModeStats' })
public void Damage() { bool flag4=false; $meat OnReceivedDamage?.Invoke(this); }
public static List<StatModifier> NativeSave(PlayerController owner) {
    var ownerlessStatModifiers=new List<StatModifier>(); $($nativeSave.ToString().Replace('p.ownerlessStatModifiers','owner.ownerlessStatModifiers')) return ownerlessStatModifiers;
}
"@
$fixture = @'
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using HarmonyLib;
namespace HarmonyLib {
    class HarmonyMethod {
        public MethodInfo method;
        public HarmonyMethod(Type type,string name) { method=AccessTools.Method(type,name); }
    }
    static class AccessTools {
        public static MethodInfo Method(Type type,string name) => type.GetMethod(name,(BindingFlags)60) ?? throw new MissingMethodException(type.Name,name);
        public static MethodInfo PropertySetter(Type type,string name) => type.GetProperty(name).SetMethod;
        public static MethodInfo EnumeratorMoveNext(MethodInfo routine) => Method(routine.GetCustomAttribute<System.Runtime.CompilerServices.IteratorStateMachineAttribute>().StateMachineType,"MoveNext");
    }
    class CodeInstruction {
        public OpCode opcode; public object operand;
        public bool Calls(MethodInfo method) => Equals(operand,method) && (opcode==OpCodes.Callvirt || opcode==OpCodes.Call);
    }
    class Harmony {
        public StatModifier temporary,permanent; public List<StatModifier> unrelated; public Harmony item;
        static readonly Dictionary<MethodBase,Action<List<StatModifier>,StatModifier>> adds=new Dictionary<MethodBase,Action<List<StatModifier>,StatModifier>>();
        static readonly Dictionary<MethodBase,Func<List<StatModifier>,StatModifier,bool>> removes=new Dictionary<MethodBase,Func<List<StatModifier>,StatModifier,bool>>();
        public void Patch(MethodInfo original,HarmonyMethod prefix=null,HarmonyMethod postfix=null,HarmonyMethod transpiler=null,HarmonyMethod finalizer=null) {
            if (transpiler==null) return;
            var code=new List<CodeInstruction>();
            int Call(string method,string field,bool other=false,bool indirect=false) {
                code.Add(new CodeInstruction {opcode=OpCodes.Ldfld,operand=other?typeof(Harmony).GetField("unrelated"):typeof(PlayerController).GetField("ownerlessStatModifiers")});
                code.Add(new CodeInstruction {opcode=OpCodes.Ldarg_0});
                if(indirect) code.Add(new CodeInstruction {opcode=OpCodes.Ldfld,operand=typeof(Harmony).GetField("item")});
                code.Add(new CodeInstruction {opcode=OpCodes.Ldfld,operand=typeof(Harmony).GetField(field)});
                code.Add(new CodeInstruction {opcode=OpCodes.Callvirt,operand=typeof(List<StatModifier>).GetMethod(method)});
                return code.Count-1;
            }
            bool indirect=original.DeclaringType.Name.Contains("DamageBoost") || original.DeclaringType.Name.Contains("KillStatBoost");
            int add=Call("Add","temporary",false,indirect), permanent=Call("Add","permanent");
            int foreignAdd=Call("Add","temporary",true),foreignRemove=Call("Remove","temporary",true);
            int remove=Call("Remove","temporary",false,indirect);
            var transform=(Func<IEnumerable<CodeInstruction>,IEnumerable<CodeInstruction>>)transpiler.method.CreateDelegate(typeof(Func<IEnumerable<CodeInstruction>,IEnumerable<CodeInstruction>>));
            var result=transform(code).ToArray();
            if(result[add].opcode!=OpCodes.Call || result[remove].opcode!=OpCodes.Call
                || !result[permanent].Calls(typeof(List<StatModifier>).GetMethod("Add"))
                || !result[foreignAdd].Calls(typeof(List<StatModifier>).GetMethod("Add"))
                || !result[foreignRemove].Calls(typeof(List<StatModifier>).GetMethod("Remove"))) throw new Exception("temporary call scope");
            adds.Add(original,((MethodInfo)result[add].operand).CreateDelegate<Action<List<StatModifier>,StatModifier>>());
            removes.Add(original,((MethodInfo)result[remove].operand).CreateDelegate<Func<List<StatModifier>,StatModifier,bool>>());
        }
        public static void Add(MethodBase site,List<StatModifier> list,StatModifier value) {
            if (adds.TryGetValue(site,out var add)) add(list,value); else list.Add(value);
        }
        public static bool Remove(MethodBase site,List<StatModifier> list,StatModifier value) {
            return removes.TryGetValue(site,out var remove)?remove(list,value):list.Remove(value);
        }
    }
}
namespace UnityEngine {
    class HideInInspector : Attribute {}
    class Header : Attribute { public Header(string name) {} }
    class Shader { public static Shader Find(string name)=>null; }
    static class Object {
        public static void Destroy(object value) {}
        public static GameObject Instantiate(GameObject prefab,Vector2 position,Quaternion rotation) => PickupObjectDatabase.GetById(((PickupObject)prefab.component).PickupObjectId).gameObject;
    }
    class Component {
        public static implicit operator bool(Component value) => value!=null;
        public GameObject gameObject => new GameObject {component=this};
        public T GetComponent<T>() where T:class => this as T;
        public Component GetComponent(Type type) => type.IsInstanceOfType(this)?this:null;
    }
    class GameObject : Component {
        public Component component;
        public new T GetComponent<T>() where T:class => component as T;
        public T AddComponent<T>() where T:new() => new T();
    }
    struct Vector2 { public object ToVector3ZisY() => null; }
    struct Vector3 { public static Vector3 up; public Vector3(float horizontal,float vertical,float depth) {} }
    struct Quaternion { public static Quaternion identity; }
    struct Color {
        public float a; public Color(float red,float green,float blue,float alpha=1) {a=alpha;}
        public Color WithAlpha(float alpha) => this;
    }
    static class Mathf {
        public static int Clamp(int value,int min,int max) => Math.Clamp(value,min,max);
        public static float Max(float first,float second) => Math.Max(first,second);
        public static float Min(float first,float second) => Math.Min(first,second);
        public static float Abs(float value) => Math.Abs(value);
        public static float Lerp(float start,float end,float ratio) => start+(end-start)*ratio;
        public static float Clamp01(float value) => Math.Clamp(value,0,1);
        public static int FloorToInt(float value) => (int)Math.Floor(value);
    }
    namespace SceneManagement {
        struct Scene {} enum LoadSceneMode { Default }
        static class SceneManager { public static Action<Scene,LoadSceneMode> sceneLoaded; }
    }
}
namespace BepInEx {
    class PluginInfo { public object Instance; public PluginInfo Metadata => this; public Version Version; }
    namespace Bootstrap { static class Chainloader { public static Dictionary<string,PluginInfo> PluginInfos=new Dictionary<string,PluginInfo>(); } }
}
class GameOptions { public enum GenericHighMedLowOption { NORMAL,VERY_LOW } public GenericHighMedLowOption ShaderQuality; }
static class GlobalDungeonData {
    public enum ValidTilesets { CASTLEGEON,SEWERGEON,GUNGEON,CATHEDRALGEON,MINEGEON,RATGEON,CATACOMBGEON,FORGEGEON,HELLGEON }
}
class GameManager {
    public static GameManager Instance=new GameManager(); public static bool HasInstance=>true;
    public static GameOptions Options=new GameOptions(); public static bool IsTurboMode;
    public PlayerController PrimaryPlayer;
    public GameManager Dungeon=>this; public GameManager tileIndices=>this; public GlobalDungeonData.ValidTilesets tilesetId;
}
static class GlobalSparksDoer { public enum SparksType { BLACK_PHANTOM_SMOKE } public static void DoRandomParticleBurst(params object[] args) {} }
static class AkSoundEngine { public static void PostEvent(string name,object source) {} }
static class BraveTime { public static float DeltaTime=.1f; }
class tk2dSpriteAnimator { public tk2dBaseSprite sprite; public void PlayAndDestroyObject(string clip) {} }
class tk2dBaseSprite {
    public object Collection; public int spriteId; public Vector2 WorldBottomLeft,WorldTopRight;
    public void SetSprite(object atlas,int index) {}
    public string frame;
    public void SetSprite(string name) { frame=name; }
}
class Bloodthirst {} class HealthHaver {} class BeamController {} class SpeculativeRigidbody {}
class AIActor {}
class BurstProbe {
    public int NumberWaves,MinToSpawnPerWave,MaxToSpawnPerWave,shots;
    public bool UseShotgunStyleVelocityModifier;
    public void DoBurst(PlayerController user,float angle) { shots+=MinToSpawnPerWave; }
}
class Projectile {
    public object Owner; public void DieInAir() {}
    public void AdjustPlayerProjectileTint(Color color,int priority) {}
    public Gun PossibleSourceGun=new Gun(); public float PlayerProjectileSourceGameTimeslice;
    public Action<Projectile,SpeculativeRigidbody,bool> OnHitEnemy;
}
class PickupObject : Component {
    public int PickupObjectId; public bool PreventSaveSerialization,HasBeenStatProcessed,HasProcessedStatMods;
    public StatModifier[] passiveStatModifiers; public tk2dBaseSprite sprite;
    public virtual void Pickup(PlayerController player) {}
    public virtual void MidGameSerialize(List<object> extra) {}
    public virtual void MidGameDeserialize(List<object> extra) {}
}
class DebrisObject {}
class PassiveItem : PickupObject {
    protected bool m_pickedUpThisRun,m_pickedUp;
    public PlayerController Owner;
    public override void Pickup(PlayerController player) { Owner=player; m_pickedUpThisRun=m_pickedUp=true; player.passiveItems.Add(this); }
    public virtual DebrisObject Drop(PlayerController player) { player.passiveItems.Remove(this); Owner=null; return new DebrisObject(); }
    protected virtual void OnDestroy() { Owner=null; }
    public void Destroy() { OnDestroy(); }
}
class PlayerItem : PickupObject {
    protected bool m_pickedUpThisRun; public bool ForceAsExtant; public PlayerController LastOwner;
    public float CurrentTimeCooldown,CurrentDamageCooldown; public int numberOfUses,CurrentRoomCooldown;
    public int m_cachedNumberOfUses;
    public bool UsesNumberOfUsesBeforeCooldown;
    public override void Pickup(PlayerController player) { LastOwner=player; m_pickedUpThisRun=true; player.activeItems.Add(this); }
    public virtual bool CanBeUsed(PlayerController user) => true;
    protected virtual void DoEffect(PlayerController user) {}
    public void Activate(PlayerController user) { DoEffect(user); }
    public void StartCoroutine(IEnumerator routine) { LastOwner.StartCoroutine(routine); }
}
class Gun : PickupObject {
    public float CurrentAngle;
    public Gun DefaultModule=>this; public float cooldownTime=1;
    public int ammo,ClipShotsRemaining,ClipCapacity;
    public bool HasBeenPickedUp,HasEverBeenAcquiredByPlayer,IsMinusOneGun,CanBeDropped,CanBeSold;
    public PlayerController CurrentOwner; public List<int> DuctTapeMergedGunIDs;
    public void ForceImmediateReload() {} public void CeaseAttack(bool stop) {}
}
class DuctTapeItem { public static void DuctTapeGuns(Gun source,Gun destination) { throw new Exception(); } }
class CompanionItem : PassiveItem { public GameObject ExtantCompanion; }
class MetronomeItem : PassiveItem {} class SilencerItem : PickupObject {} class NPCCellKeyItem : PickupObject {}
class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
class CurrencyPickup : PickupObject { public int currencyValue; } class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
class AmmoPickup : PickupObject { public enum AmmoPickupMode { NORMAL } public AmmoPickupMode mode; }
class EmptyBottleItem : PlayerItem { public enum EmptyBottleContents { NONE, KEY } public EmptyBottleContents Contents; }
class ChestTeleporterItem : PlayerItem {} class SharedKeyPacket { public long TargetId,TxId; }
class PlayerOrbitalItem : PassiveItem { public PlayerOrbital OrbitalPrefab; } class PlayerOrbital : Component {}
class BabyDragunController { public tk2dSpriteAnimator HeadAnimator; }
static class PickupObjectDatabase {
    public static PickupObject GetById(int id) {
        PickupObject item;
        switch(id) {
            case 267: item=new EstusFlaskItem { sprite=new tk2dBaseSprite() }; break;
            case 663: item=new RatPackItem(); break;
            case 644: item=new FoldingTableItem { numberOfUses=3,UsesNumberOfUsesBeforeCooldown=true }; break;
            case 665: item=new MachoBraceItem(); break;
            case 353: item=new RagePassiveItem(); break;
            case 627: item=new PlatinumBulletsItem { MinesStartingValue=50 }; break;
            default: throw new Exception("unexpected asset "+id);
        }
        item.PickupObjectId=id; return item;
    }
}
static class TurboModeController { public const float sPlayerSpeedMultiplier=1.2f,sPlayerRollSpeedMultiplier=1.3f,sEnemyBulletSpeedMultiplier=1.4f; }
class PlayerController : Component {
    public Action<PlayerController> OnNewFloorLoaded;
    public bool IsDodgeRolling,IsVisible,IsFalling,IsPrimaryPlayer=true; public Color baseFlatColorOverride;
    public Vector2 CenterPosition; public tk2dBaseSprite sprite;
    public PlayerController inventory=>this; public PlayerController healthHaver=>this; public PlayerController carriedConsumables=>this;
    public int characterIdentity,MasteryTokensCollectedThisRun,KeyBullets,Currency,Blanks,ResourcefulRatKeys,spiceCount;
    public bool IsUsingAlternateCostume,CharacterUsesRandomGuns,HasTakenDamageThisRun,HasFiredNonStartingGun,IsTemporaryEeveeForUnlock;
    public object portalEeveeTex; public float Armor; public Gun CurrentGun; public PlayerItem CurrentItem;
    public List<PassiveItem> passiveItems=new List<PassiveItem>(); public List<PlayerItem> activeItems=new List<PlayerItem>();
    public List<Gun> AllGuns=new List<Gun>(); public List<StatModifier> ownerlessStatModifiers=new List<StatModifier>();
    public PlayerStats stats=new PlayerStats();
    public float GetCurrentHealth()=>3; public void ForceSetCurrentHealth(float health) {} public void SwapToAlternateCostume() {}
    public void DestroyAllGuns() { AllGuns.Clear(); }
    readonly List<PassiveItem> pendingDestroy=new List<PassiveItem>();
    public void RemoveAllPassiveItems() { pendingDestroy.AddRange(passiveItems); passiveItems.Clear(); }
    public void EndFrame() { foreach(var item in pendingDestroy) item.Destroy(); pendingDestroy.Clear(); }
    public void RemoveAllActiveItems() { activeItems.Clear(); }
    public Gun AddGunToInventory(Gun gun,bool select) { throw new Exception(); }
    public Gun GetTargetGunWithChange(int index)=>null; public void ChangeGun(int change,bool first,bool second) { throw new Exception(); }
    public GameObject PlayEffectOnActor(GameObject effect,Vector3 position,bool attached=false,bool alreadyMiddleCenter=false)=>null;
    public Action<float,bool,HealthHaver> OnAnyEnemyReceivedDamage;
    public event Action<Projectile,float> PostProcessProjectile;
    public event Action<BeamController> PostProcessBeam;
    public event Action<PlayerController,HealthHaver> OnKilledEnemyContext;
    public event Action<PlayerController> OnRoomClearEvent;
    public void Kill() { OnKilledEnemyContext?.Invoke(this,new HealthHaver()); }
    public event Action<Gun,Gun,bool> GunChanged;
    public string Listeners()=>string.Join("/",new Delegate[]{PostProcessProjectile,PostProcessBeam,PostProcessBeamTick,GunChanged,OnKilledEnemyContext}
        .Select(callback=>callback?.GetInvocationList().Length??0));
    public event Action<BeamController,SpeculativeRigidbody,float> PostProcessBeamTick;
    public event Action<PlayerController> OnReceivedDamage; public event Action<PlayerController,Vector2> OnRollStarted;
    public void Fire(Projectile shot) { PostProcessProjectile?.Invoke(shot,1); }
    public void Beam() { PostProcessBeam?.Invoke(new BeamController()); }
    public void BeamTick() { PostProcessBeamTick?.Invoke(new BeamController(),null,1); }
    public void Roll() { OnRollStarted?.Invoke(this,default(Vector2)); }
    readonly List<IEnumerator> routines=new List<IEnumerator>();
    public void StartCoroutine(IEnumerator routine) { if(routine.MoveNext()) routines.Add(routine); }
    public void Advance(int frames) { while(frames-->0) routines.RemoveAll(routine=>!routine.MoveNext()); }
    StatModifier m_turboSpeedModifier,m_turboRollSpeedModifier,m_turboEnemyBulletModifier;
    public void Turbo(bool enabled) { GameManager.IsTurboMode=enabled; UpdateTurboModeStats(); }
    __PLAYER__
}
__NATIVE__
enum PlayableCharacters { Pilot } enum ChallengeModeType { None }
class ChallengeManager { public static ChallengeModeType ChallengeModeType { get; set; } void Start() {} void OnDestroy() {} }
static class EncounterTrackable { public static bool SuppressNextNotification; }
static class MidGameSaveData { public static bool IsInitializingPlayerData; }
static class NpcOxHeldItemRecovery { public static byte Capture(PlayerController player)=>0; }
class GunSoulRecovery {}
namespace EtgMultiplayer {
    static class PickupWire { public const int StateMinimum=31,MaxPickupStateBytes=900; }
    internal sealed partial class CompatPickupWireMap {
        public const int FirstExternal=824; public const byte GroundExternalGunLinkFlag=64,GroundExternalIdFlag=128;
        public bool HasUnnamedExternal,HasWideLocalIds,HasExternal; public ulong CatalogStamp;
        public int ToWirePickupId(int id,bool gun=false)=>id; public int FromWirePickupId(int id,bool gun=false)=>id;
    }
    static class CompatEquipmentRefs {
        public static int MapId(CompatPickupWireMap map,int id,bool writing)=>id;
        public static string MapText(CompatPickupWireMap map,string text,bool writing,bool stock)=>text;
    }
    public class EtgMultiplayerPlugin {
        static EtgMultiplayerPlugin Instance=new EtgMultiplayerPlugin();
        const int NpcJailKeyId=392;
        static readonly CompatPickupWireMap map=new CompatPickupWireMap();
        internal static CompatPickupWireMap CurrentRecoveryPickupMap()=>map;
        internal static void RequirePickupReference(bool valid,string message) { RequireRecovery(valid,message); }
        internal static byte RecoveryPickupKind(PickupObject item)=>EquipmentKind(item);
        bool IsClient=true,sessionStarted=true,applyingPickupGrant,spawningSharedPickup;
        Guid wireSessionId,runId,participantId; uint sessionEpoch; byte mySlot; int myFloor,hostFloorCounter;
        int suppressEncounterRecordDepth,suppressEncounterNotifyDepth,suppressRecoveryCustomNotifyDepth;
        EtgMultiplayerPlugin pickupsLocalState=>this; EtgMultiplayerPlugin spawn=>this; EtgMultiplayerPlugin pickupGrantAndIdentity=>this;
        EtgMultiplayerPlugin sharedKeysLocalState=>this;
        Dictionary<EmptyBottleItem,SharedKeyPacket> sharedKeyBottles=new Dictionary<EmptyBottleItem,SharedKeyPacket>();
        void BeginGrant() { applyingPickupGrant=true; } void RestoreGrant(bool previous) { applyingPickupGrant=previous; }
        void Enter() { spawningSharedPickup=true; } void Restore(bool previous) { spawningSharedPickup=previous; }
        void TakeOverChestCarry(ChestTeleporterItem item) { throw new Exception(); }
        object ResolvePlayerCosmicTexture()=>null; void AssertNpcTradeInventoryCapture() {}
        void RestoreGunSoulRecoveryPlayer(PlayerController player,GunSoulRecovery soul) {}
        void ApplyTransformGunSynergyAmmo(Gun gun,int ammo) { throw new Exception(); }
        static bool IsFinite(float value)=>float.IsFinite(value);
        void LogBoth(string text) { Console.WriteLine(text); }
        static readonly FieldInfo PlayerOnKilledEnemyContextField = typeof(PlayerController).GetField("OnKilledEnemyContext", BindingFlags.NonPublic | BindingFlags.Instance);
        __MEMBERS__
        static void Check(bool valid,string reason) { if(!valid) throw new Exception(reason); }
        static void Stat(PlayerController player,float expected,string phase,PlayerStats.StatType stat=PlayerStats.StatType.Damage) {
            float actual=player.stats.Value(player,stat);
            Check(Math.Abs(actual-expected)<.0001f,phase+" "+stat+"="+actual+" expected="+expected);
        }
        static StatModifier Permanent(PlayerController player,float multiplier,PlayerStats.StatType stat=PlayerStats.StatType.Damage) {
            var modifier=StatModifier.Create(stat,StatModifier.ModifyMethod.MULTIPLICATIVE,multiplier);
            player.ownerlessStatModifiers.Add(modifier); return modifier;
        }
        static PlayerController Restore(PlayerController original,PlayerController target=null) => Install(CaptureRecoveryInventory(original),target);
        static PlayerController Install(RecoveryInventory saved,PlayerController target=null) {
            byte[] encoded;
            using(var stream=new MemoryStream()) using(var writer=new BinaryWriter(stream)) {
                var refs=RecoveryPickupRefs.WriteHeader(writer);
                writer.Write(EncodeRecoveryInventory(saved,refs)); encoded=stream.ToArray();
            }
            using(var reader=new BinaryReader(new MemoryStream(encoded))) {
                var refs=RecoveryPickupRefs.ReadHeader(reader);
                var decoded=DecodeRecoveryInventory(reader.ReadBytes(encoded.Length),refs);
                Check(decoded!=null,"recovery decode");
                GameManager.Instance.PrimaryPlayer=target??new PlayerController();
                Instance.ApplyRecoveryInventory(GameManager.Instance.PrimaryPlayer,decoded);
                return GameManager.Instance.PrimaryPlayer;
            }
        }
        static void Trigger(PlayerController player,int id) { if(id==665) player.Roll(); else player.Damage(); }
        static void Timed(int id,bool permanent) {
            var owner=new PlayerController(); PickupObjectDatabase.GetById(id).Pickup(owner);
            float multiplier=id==665?1.3f:2f,baseline=permanent?multiplier:1f;
            if(permanent) Permanent(owner,baseline);
            Stat(Restore(owner),baseline,"before");
            Trigger(owner,id); Stat(owner,baseline*multiplier,"active");
            var restored=Restore(owner);
            owner.Advance(60); Stat(owner,baseline,"expired"); Stat(Restore(owner),baseline,"after");
            Trigger(restored,id); Stat(restored,baseline*multiplier,"retrigger");
            if(id==665) restored.Fire(new Projectile());
            restored.Advance(id==665?1:60); Stat(restored,baseline,"ended");
            Stat(Restore(restored),baseline,"second restore");
        }
        static void Exceptions() {
            var owner=new PlayerController(); Permanent(owner,1.3f); Permanent(owner,2f).isMeatBunBuff=true;
            owner.Turbo(true); var restored=Restore(owner,owner);
            Stat(restored,2.6f,"meat preserved"); Check(restored.ownerlessStatModifiers.Count==2,"turbo copied");
            restored.Damage(); Stat(restored,1.3f,"meat consumed"); restored.Turbo(true); restored.Turbo(true);
            Check(restored.ownerlessStatModifiers.Count==4,"turbo reconstruction");
            Stat(restored,1.2f,"turbo speed",PlayerStats.StatType.MovementSpeed);
            restored.Turbo(false); Check(restored.ownerlessStatModifiers.Count==1,"turbo removal");
            Stat(Restore(restored),1.3f,"unattributed value");
        }
        static void OtherTimers() {
            foreach(var source in new TimedSource[] {new MachoBraceSynergyProcessor(),new ThrownGunPassiveItem(),
                new EyeOfTheTigerItem(),new NanomachinesItem(),new TableFlipItem(),new MotionTriggeredStatSynergyProcessor()}) {
                var owner=source.player=new PlayerController(); Permanent(owner,1.5f);
                source.bonus=StatModifier.Create(PlayerStats.StatType.Damage,StatModifier.ModifyMethod.MULTIPLICATIVE,1.5f);
                source.TakeSnapshot=()=>{ Stat(owner,2.25f,"live"); Stat(Restore(owner),1.5f,source.GetType().Name); };
                source.Trigger(); Stat(owner,1.5f,"removed");
            }
        }
        static void Solo() {
            Instance.sessionStarted=false;
            foreach(int id in new[]{665,353}) {
                var owner=new PlayerController(); PickupObjectDatabase.GetById(id).Pickup(owner); Trigger(owner,id);
                Check(!owner.ownerlessStatModifiers.Single().ignoredForSaveData,"modified solo save flag");
            }
            Instance.sessionStarted=true;
        }
        static void NativeSaveAndIdentity() {
            foreach(int id in new[]{665,353}) {
                var owner=new PlayerController(); PickupObjectDatabase.GetById(id).Pickup(owner); Trigger(owner,id);
                var live=owner.ownerlessStatModifiers.Single();
                Check(PlayerController.NativeSave(owner).SingleOrDefault()==live,"native save changed during multiplayer: "+id);
                var other=new PlayerController(); other.ownerlessStatModifiers.Add(live);
                Stat(Restore(other),live.amount,"same object on unrelated list");
                Stat(Restore(owner),1,"live owner"); owner.Advance(60);
                owner.ownerlessStatModifiers.Add(live);
                Stat(Restore(owner),live.amount,"expired reference now independent");
            }
        }
        static void Legacy() {
            var owner=new PlayerController(); PickupObjectDatabase.GetById(627).Pickup(owner);
            Permanent(owner,1.2f); Permanent(owner,1.4f,PlayerStats.StatType.RateOfFire);
            var legacy=CaptureRecoveryInventory(owner); legacy.passives.Single().state.extra.Clear();
            var restored=Install(legacy); Check(Platinum(restored).Total==0,"legacy progress guessed");
            Shots(restored,0,100); Bonuses(restored,1.44f,1.96f,"unattributed legacy values");
            Platinum(restored).Drop(restored); Bonuses(restored,1.2f,1.4f,"legacy drop");
            foreach(var invalid in new object[][] {new object[]{100f},new object[]{-1f,true},new object[]{100f,1},new object[]{true,false}}) {
                legacy.passives.Single().state.extra=invalid.ToList();
                Check(DecodeRecoveryInventory(EncodeRecoveryInventory(legacy))==null,"malformed growth accepted");
            }
        }
        static void Repeat(bool deferred) {
            var owner=new PlayerController(); PickupObjectDatabase.GetById(627).Pickup(owner); Shots(owner,0,100);
            var saved=CaptureRecoveryInventory(owner);
            var target=new PlayerController(); PickupObjectDatabase.GetById(627).Pickup(target);
            int observed=0; target.OnKilledEnemyContext+=(player,enemy)=>observed++;
            var original=Platinum(target);
            Install(saved,target); var replaced=Platinum(target); Install(saved,target);
            if(!deferred) target.EndFrame();
            Check(target.Listeners()=="1/1/1/1/2","repeated equipment bindings: "+target.Listeners());
            target.Kill();
            Check(observed==1 && original.Kills==0 && replaced.Kills==0 && Platinum(target).Kills==1,"kill listener ownership");
            target.Beam(); Shots(target,0,100); target.EndFrame();
            Check(target.ownerlessStatModifiers.Count==2 && target.Listeners()=="1/1/1/1/2","orphaned bindings after delayed destroy");
            Bonuses(target,1.4f,1.8f,"repeated install");
        }
        static PlatinumBulletsItem Platinum(PlayerController owner,int index=0) => (PlatinumBulletsItem)owner.passiveItems[index];
        static void Shots(PlayerController owner,int start,int count) {
            for(int time=start;time<start+count;time++) {
                var shot=new Projectile { PlayerProjectileSourceGameTimeslice=time };
                owner.Fire(shot);
                Check((shot.OnHitEnemy?.GetInvocationList().Length??0)==owner.passiveItems.Count,"projectile listener count");
                shot.OnHitEnemy?.Invoke(shot,null,false); shot.OnHitEnemy?.Invoke(shot,null,false);
            }
        }
        static void Bonuses(PlayerController owner,float damage,float rate,string phase) {
            Stat(owner,damage,phase); Stat(owner,rate,phase,PlayerStats.StatType.RateOfFire);
        }
        static void Growth(bool permanent) {
            var owner=new PlayerController(); float damage=permanent?1.2f:1,rate=permanent?1.4f:1;
            if(permanent) { Permanent(owner,damage); Permanent(owner,rate,PlayerStats.StatType.RateOfFire); }
            PickupObjectDatabase.GetById(627).Pickup(owner);
            Shots(owner,0,100); Bonuses(owner,1.2f*damage,1.4f*rate,"100");
            var restored=Restore(owner); Bonuses(restored,1.2f*damage,1.4f*rate,"restored");
            Shots(restored,0,100); Bonuses(restored,1.4f*damage,1.8f*rate,"100+100");
            Check(Platinum(restored).Total==200,"lost 200 progress");
            Platinum(restored).BraveOnLevelWasLoaded(); Shots(restored,0,300);
            Bonuses(restored,2*damage,3*rate,"floor / rate cap");
            restored=Restore(restored,restored); Shots(restored,0,650);
            Bonuses(restored,3*damage,3*rate,"both caps");
            var capped=Restore(restored); Shots(capped,0,1);
            Check(Platinum(capped).Total==1151,"inferred capped progress");
            Bonuses(capped,3*damage,3*rate,"caps restored");
            Platinum(capped).Drop(capped); Shots(capped,1,1); capped.Beam();
            Bonuses(capped,damage,rate,"drop"); Check(capped.ownerlessStatModifiers.Count==(permanent?2:0),"orphan modifiers");
        }
        static void Drop() {
            var owner=new PlayerController(); PickupObjectDatabase.GetById(627).Pickup(owner); Shots(owner,0,100);
            var restored=Restore(owner); Platinum(restored).Drop(restored);
            Bonuses(restored,1,1,"drop before next hit");
        }
        static void Twins() {
            var owner=new PlayerController(); PickupObjectDatabase.GetById(627).Pickup(owner); Shots(owner,0,100);
            PickupObjectDatabase.GetById(627).Pickup(owner); Shots(owner,100,100);
            var restored=Restore(owner);
            Check(Platinum(restored).Total==200 && Platinum(restored,1).Total==100,"per-instance totals");
            Shots(restored,0,100); Bonuses(restored,1.6f*1.4f,2.2f*1.8f,"twins");
            Platinum(restored).Drop(restored); Bonuses(restored,1.4f,1.8f,"one remaining");
            Platinum(restored).Drop(restored); Bonuses(restored,1,1,"both dropped");
        }
        static void Unbound() {
            var owner=new PlayerController(); PickupObjectDatabase.GetById(627).Pickup(owner);
            var zero=Restore(owner); Check(Platinum(zero).Total==0 && zero.ownerlessStatModifiers.Count==0,"zero progress");
            Shots(zero,0,100); Bonuses(zero,1.2f,1.4f,"zero to first hit");
            GameManager.Instance.tilesetId=GlobalDungeonData.ValidTilesets.MINEGEON;
            var fresh=new PlayerController(); PickupObjectDatabase.GetById(627).Pickup(fresh);
            GameManager.Instance.tilesetId=GlobalDungeonData.ValidTilesets.CASTLEGEON;
            var restored=Restore(fresh); Bonuses(restored,1,1,"floor seed before first hit");
            Shots(restored,0,50); Bonuses(restored,1.2f,1.4f,"floor seed after first hit");
        }
        static void BeamGrowth() {
            var owner=new PlayerController(); PickupObjectDatabase.GetById(627).Pickup(owner);
            owner.Beam(); for(int tick=0;tick<10;tick++) owner.BeamTick(); owner.Beam();
            var restored=Restore(owner); restored.BeamTick(); restored.Beam();
            Bonuses(restored,1.0022f,1.0044f,"beam continued");
            Check(Math.Abs(Platinum(restored).Total-1.1f)<.0001f && restored.ownerlessStatModifiers.Count==2,"beam binding");
        }
        static void Flask() {
            var owner=new PlayerController();
            var flask=(EstusFlaskItem)PickupObjectDatabase.GetById(267);
            flask.Pickup(owner);
            flask.Activate(owner);
            var player=Restore(owner);
            flask=(EstusFlaskItem)player.activeItems.Single();
            Check(flask.RemainingDrinks==1 && flask.CanBeUsed(player),"lost remaining drink");
            flask.Activate(player);
            player=Restore(player);
            flask=(EstusFlaskItem)player.activeItems.Single();
            Check(!flask.CanBeUsed(player) && flask.sprite.frame==flask.NoDrinkSprite,"empty flask");
            player.OnNewFloorLoaded(player);
            Check(flask.RemainingDrinks==2 && flask.sprite.frame==flask.HasDrinkSprite,"next floor");
        }
        static void Sack() {
            var owner=new PlayerController();
            var sack=(RatPackItem)PickupObjectDatabase.GetById(663);
            sack.Pickup(owner);
            for(int i=0;i<5;i++) sack.Swallow();
            var player=Restore(owner);
            sack=(RatPackItem)player.activeItems.Single();
            Check(sack.ContainedBullets==5 && sack.CanBeUsed(player),"lost volley");
            player.CurrentGun=new Gun();
            sack.Activate(player);
            Check(sack.Burst.shots==5 && !sack.CanBeUsed(player),"volley count or drain");
            player.CurrentGun=null;
            sack=(RatPackItem)Restore(player).activeItems.Single();
            sack.Swallow();
            Check(sack.ContainedBullets==1,"empty sack refill");
        }
        static void LegacyAndInvalidCharges() {
            foreach(int id in new[] {267,663,644}) {
                var owner=new PlayerController();
                PickupObjectDatabase.GetById(id).Pickup(owner);
                var saved=CaptureRecoveryInventory(owner);
                var entry=saved.actives.Single();
                entry.state.extra.Clear();
                var target=Install(saved);
                var original=target.activeItems.Single();
                if(id!=644) Check(!original.CanBeUsed(target),"invented legacy charges");
                entry.Scalar=id==267 ? -1 : 31;
                try { Install(saved,target); throw new Exception("accepted invalid count "+id); }
                catch(InvalidDataException) { Check(target.activeItems.Single()==original,"destroyed inventory before rejection"); }
            }
        }
        static void Table(int remaining,bool legacy,int capacity=3) {
            var owner=new PlayerController();
            var table=(FoldingTableItem)PickupObjectDatabase.GetById(644);
            table.numberOfUses=capacity;
            table.Pickup(owner);
            table.Start();
            for(int i=remaining;i<capacity;i++) table.ConsumeTable(owner);
            var saved=CaptureRecoveryInventory(owner);
            if(legacy) saved.actives.Single().state.extra.Clear();
            var player=Install(saved);
            table=(FoldingTableItem)player.activeItems.Single();
            table.Start();
            player.Advance(1);
            Check(table.numberOfUses==remaining,"remaining uses");
            for(int i=0;i<remaining;i++) table.ConsumeTable(player);
            Check(table.numberOfUses==capacity && table.cooldowns==1,"recharge capacity");
            for(int i=0;i<capacity;i++) table.ConsumeTable(player);
            Check(table.numberOfUses==capacity && table.cooldowns==2,"later charge cycle");
        }
        public static void Run() {
            InstallRecoveryChallengeHooks(new Harmony());
            var failures=new List<string>();
            foreach(var test in new Dictionary<string,Action> {
                {"267 same floor/reset",Flask}, {"663 volley/refill",Sack},
                {"active legacy and bounds",LegacyAndInvalidCharges},
                {"644 partial",()=>Table(1,false)}, {"644 legacy",()=>Table(2,true)}, {"644 full",()=>Table(3,false)},
                {"644 saved capacity differs from prefab",()=>Table(1,false,2)},
                {"665",()=>Timed(665,false)}, {"353",()=>Timed(353,false)},
                {"665+permanent",()=>Timed(665,true)}, {"353+permanent",()=>Timed(353,true)},
                {"meat/turbo/legacy",Exceptions}, {"other timers",OtherTimers}, {"solo",Solo},
                {"627 growth",()=>Growth(false)}, {"627+permanent",()=>Growth(true)}, {"627 drop",Drop},
                {"627 twins",Twins}, {"627 unbound",Unbound}, {"627 beam",BeamGrowth},
                {"native save and scope",NativeSaveAndIdentity}, {"627 legacy/invalid",Legacy},
                {"627 repeat",()=>Repeat(false)}, {"627 before destruction",()=>Repeat(true)} }) {
                try { test.Value(); Console.WriteLine("PASS "+test.Key); }
                catch(Exception error) { failures.Add(test.Key+": "+error.Message); }
            }
            if(failures.Count!=0) throw new Exception(string.Join("; ",failures));
        }
    }
}
'@
$code = $fixture.Replace('__MEMBERS__',($members -join "`n")).Replace('__NATIVE__',$native).Replace('__PLAYER__',$player)
Add-Type -TypeDefinition ($code + "`n" + ($refs -join "`n")) -CompilerOptions '/nowarn:0649,0169,0067,0219,0414'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
