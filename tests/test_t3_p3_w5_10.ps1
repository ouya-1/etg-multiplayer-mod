#requires -Version 7.0
# #2888: run the real formatter, label adapter, and player-selection boundary with in-memory game fixtures.
$ErrorActionPreference = 'Stop'
$dir = Join-Path (Split-Path -Parent $PSScriptRoot) 'src/Gameplay/ItemsAndOther/UI'
function Source([string]$file) { [IO.File]::ReadAllText((Join-Path $dir ("EtgMultiplayer$file.cs"))) }
$core = Source DropInfoDetails
$panel = Source DropInfoPanel
$dock = Source MinimapDockTooltip
$localization = Source DropInfoText
if ($core -match '\b(?:EtgMultiplayerPlugin|GameManager|AppDomain|StringTableManager)\b') { throw 'Formatter owns caller context.' }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
foreach ($s in $core,$panel,$dock) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "$($errors -join '; ')" }
}
foreach ($w in @(@($panel,'DropInfoDetails.GunStatsSignature(gun)'),@($panel,'DropInfoDetails.ItemType(pickup, this)'),
        @($panel,'DropInfoDetails.AppendGunStats(stats, gun, this)'),@($panel,'FormatDropInfoSynergies(pickup)'),
        @($dock,'DropInfoDetails.ItemType(item, this)'),@($dock,'FormatDropInfoSynergies(item)'))) {
    if (!$w[0].Contains($w[1])) { throw "Missing caller: $($w[1])" }
}
function Slice($s,$first,$next) {
    $a = $s.IndexOf($first,[StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $first" }
    $b = $s.IndexOf($next,$a,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $next" }
    $s.Substring($a,$b-$a)
}
$adapter = Slice $panel '        string DropInfoDetails.IText.TypeGun' '        private DropInfoRow BuildDropInfoRow'
$names = Slice $panel '        private static string DropInfoName(' '        private string DropInfoQualityText'
# Project the real label methods and language flag, not copies of their logic.
$labels = Slice $localization '        private enum DropInfoLabel' '        internal string DropInfoTextItemNote'
$language = Slice $localization '        private static bool DropInfoIsEnglish()' '        private static DropInfoTextDocument DropInfoTextBuiltinChinese()'
$language = $language.Substring(0,$language.IndexOf('        private static DropInfoTextDocument DropInfoTextBuiltin()'))

$stubs = @'
namespace UnityEngine { }
public enum GunClass { Rifle }
public class PickupObject {
    public enum ItemQuality { COMMON, SPECIAL, EXCLUDED }
    public ItemQuality quality; public string EncounterNameOrDisplayName, name; public int PickupObjectId;
}
public class PlayerItem : PickupObject {}
public class PassiveItem : PickupObject {}
public class Gun : PickupObject {
    public ProjectileModule DefaultModule; public Volley Volley; public GunClass gunClass;
    public PlayerController CurrentOwner; public bool InfiniteAmmo;
    public int AdjustedMaxAmmo, ClipCapacity; public float AdjustedReloadTime;
    public int PurchasePrice { get { if(quality != ItemQuality.COMMON) throw new Exception("invalid lookup"); return 7; } }
}
public class Volley { public bool ModulesAreTiers; public List<ProjectileModule> projectiles=new List<ProjectileModule>(); }
public class ProjectileModule {
    public enum ShootStyle { Normal, Beam, Burst, Charged } public ShootStyle shootStyle;
    public class ChargeProjectile { public Projectile Projectile; public float ChargeTime; }
    public List<ChargeProjectile> chargeProjectiles=new List<ChargeProjectile>();
    public List<Projectile> projectiles=new List<Projectile>();
    public float angleVariance, cooldownTime, burstCooldownTime, LongestChargeTime;
    public int burstShotCount, clip; public PlayerController observedOwner;
    public float GetEstimatedShotsPerSecond(float reload) { return 2f; }
    public int GetModNumberOfShotsInClip(PlayerController owner) { observedOwner=owner; return clip; }
}
public class ProjectileData { public float damage,speed,force,range; }
public class ExplosionData { public bool doDamage; public float damage; }
public class ExplosiveModifier { public bool doExplosion; public ExplosionData explosionData; }
public class Projectile { public ProjectileData baseData; public ExplosiveModifier explosive;
    public T GetComponent<T>() where T:class { return explosive as T; } }
public class Inventory { public List<Gun> AllGuns = new List<Gun>(); }
public class PlayerController { public Inventory inventory = new Inventory(); public List<PassiveItem> passiveItems=new List<PassiveItem>();
    public List<PlayerItem> activeItems=new List<PlayerItem>(); public List<int> ActiveExtraSynergies=new List<int>(); }
public class SynergyEntry { public enum SynergyActivation { NORMAL, INACTIVE, DEMO } }
public class AdvancedSynergyEntry {
    public SynergyEntry.SynergyActivation ActivationStatus; public string NameKey;
    public List<int> MandatoryGunIDs, MandatoryItemIDs, OptionalGunIDs, OptionalItemIDs;
    public PlayerController seenA,seenB; public bool isActive,fail;
    public bool SynergyIsActive(PlayerController a,PlayerController b) { seenA=a;seenB=b;if(fail) throw new Exception();return isActive; }
}
public class AdvancedSynergyDatabase { public AdvancedSynergyEntry[] synergies; }
public class GameManager { public static bool HasInstance;public static GameManager Instance;
    public AdvancedSynergyDatabase SynergyManager; public PlayerController PrimaryPlayer,SecondaryPlayer; }
public static class PickupObjectDatabase {
    public static Dictionary<int,PickupObject> catalog=new Dictionary<int,PickupObject>();
    public static PickupObject GetById(int id) { return catalog[id]; }
}
public static class StringTableManager { public static Action onLookup; public static string GetSynergyString(string key,int index) {
    if(index!=0) throw new Exception(); if(onLookup!=null) onLookup(); return key=="key" ? "Pair" : key; } }
'@

$fixture = @'
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin : DropInfoDetails.ISynergyContext {
ADAPTER
NAMES
LABELS
    private class Doc { public string[] labels = Enum.GetNames(typeof(DropInfoLabel)); }
    private static Doc builtin=new Doc(); private Doc current=new Doc();
    private static Doc DropInfoTextBuiltin() {return builtin;} private Doc DropInfoTextCurrent() {return current;}
    private static string DropInfoTextOr(string a,string b) {return String.IsNullOrEmpty(a)?b:a;}
LANGUAGE
    private string DropInfoTextGunClass(GunClass c) {return "class:"+c;}
    static int count;
    static void Ok(bool check,string name) { if(!check) throw new Exception(name); ++count; }
    static void Eq(string a,string b) {Ok(a==b,"Expected <"+b+">; got <"+a+">");}
    static Projectile Shot(float damage) {return new Projectile {baseData=new ProjectileData {damage=damage,speed=4,force=6,range=9}};}
    static string Stats(Gun gun,DropInfoDetails.IText t) {var b=new StringBuilder();DropInfoDetails.AppendGunStats(b,gun,t);return b.ToString();}
    public static int Run() {
        var t=new EtgMultiplayerPlugin(); var gun=new Gun(); var passive=new PassiveItem {PickupObjectId=10};
        Eq(DropInfoDetails.ItemType(gun,t),"TypeGun");Eq(DropInfoDetails.ItemType(new PlayerItem(),t),"TypeActive");
        Eq(DropInfoDetails.ItemType(passive,t),"TypePassive");Eq(DropInfoDetails.ItemType(null,t),"TypePickup");
        t.current.labels[(int)DropInfoLabel.TypePassive]="custom"; Eq(DropInfoDetails.ItemType(passive,t),"custom");
        var culture=System.Threading.Thread.CurrentThread.CurrentCulture;
        try {System.Threading.Thread.CurrentThread.CurrentCulture=new CultureInfo("fr-FR");Eq(DropInfoDetails.Number(1.25f),"1.25");}
        finally {System.Threading.Thread.CurrentThread.CurrentCulture=culture;}
        Eq(Stats(gun,t),""); Ok(DropInfoDetails.GunStatsSignature(null)==0 && DropInfoDetails.GunStatsSignature(gun)==0,"empty signature");
        var m=new ProjectileModule {clip=2,cooldownTime=0.5f,angleVariance=8};gun.DefaultModule=m;
        var owner=new PlayerController();gun.CurrentOwner=owner;gun.AdjustedMaxAmmo=12;gun.AdjustedReloadTime=1;
        m.projectiles.Add(Shot(2));m.projectiles.Add(null);m.projectiles.Add(Shot(6));
        m.projectiles[2].explosive=new ExplosiveModifier {doExplosion=true,explosionData=new ExplosionData {doDamage=true,damage=4}};
        Eq(Stats(gun,t),"class:Rifle | DPS 12 (Estimated) | Damage 2/6 Explosion 2\nMagazine 2 | ReserveAmmo 12 | Reload 1s\nFireInterval 0.5s | ProjectileSpeed 4\nRange 9 | Knockback 6 | Spread 8");
        Ok(m.observedOwner==owner,"actual owner for clip");
        m.shootStyle=ProjectileModule.ShootStyle.Beam;Ok(Stats(gun,t).StartsWith("class:Rifle | DPS 6 (Estimated) | Damage 2/6PerSecond Explosion 2"),"beam");
        m.shootStyle=ProjectileModule.ShootStyle.Burst;m.burstShotCount=3;m.burstCooldownTime=.25f;
        Ok(Stats(gun,t).Contains("Burst 3 | BurstInterval 0.25s"),"burst");
        m.shootStyle=ProjectileModule.ShootStyle.Charged;m.LongestChargeTime=.5f;
        m.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile {ChargeTime=.25f,Projectile=Shot(1)});
        m.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile {ChargeTime=.5f,Projectile=Shot(9)});
        Ok(Stats(gun,t).Contains("DPS 9 (Estimated) | Damage 1/9"),"full charge DPS");
        gun.InfiniteAmmo=true;m.clip=0;Ok(Stats(gun,t).Contains("\nReserveAmmo Infinite | Reload"),"no phantom magazine");
        gun.Volley=new Volley();gun.Volley.projectiles.Add(m);gun.Volley.projectiles.Add(null);
        var beam=new ProjectileModule { shootStyle=ProjectileModule.ShootStyle.Beam };beam.projectiles.Add(Shot(5));gun.Volley.projectiles.Add(beam);
        Ok(Stats(gun,t).Contains("DPS 14 (Estimated) | Damage 14PerSecond"),"simultaneous modules");
        gun.Volley.ModulesAreTiers=true;Ok(Stats(gun,t).Contains("DPS 9 (Estimated) | Damage 1/9"),"tiers");
        gun.quality=PickupObject.ItemQuality.SPECIAL;int sig=DropInfoDetails.GunStatsSignature(gun);
        ++gun.AdjustedMaxAmmo;Ok(sig!=DropInfoDetails.GunStatsSignature(gun),"signature invalidation, no SPECIAL price read");
        gun.quality=PickupObject.ItemQuality.EXCLUDED;DropInfoDetails.GunStatsSignature(gun);
        Eq(t.FormatDropInfoSynergies(passive),"");GameManager.HasInstance=true;var g=GameManager.Instance=new GameManager();
        Eq(t.FormatDropInfoSynergies(passive),"");g.SynergyManager=new AdvancedSynergyDatabase();
        var p=g.PrimaryPlayer=new PlayerController();var q=g.SecondaryPlayer=new PlayerController();
        var e=new AdvancedSynergyEntry {NameKey="key",isActive=true,MandatoryItemIDs=new List<int>{10,11,11,12,13,14},
            OptionalGunIDs=new List<int>{10,20,21,22}};
        for(int i=11;i<=22;i++) PickupObjectDatabase.catalog[i]=new PickupObject {name="N"+i+"(Clone)",EncounterNameOrDisplayName="#missing"};
        q.passiveItems.Add(new PassiveItem{PickupObjectId=12});p.activeItems.Add(new PlayerItem{PickupObjectId=21});q.inventory.AllGuns.Add(new Gun{PickupObjectId=11});
        var inactive=new AdvancedSynergyEntry {ActivationStatus=SynergyEntry.SynergyActivation.INACTIVE,MandatoryItemIDs=e.MandatoryItemIDs,NameKey="key"};
        var demo=new AdvancedSynergyEntry {ActivationStatus=SynergyEntry.SynergyActivation.DEMO,MandatoryItemIDs=e.MandatoryItemIDs,NameKey="key"};
        var absent=new AdvancedSynergyEntry {NameKey="#absent",MandatoryItemIDs=new List<int>{10,999}};
        g.SynergyManager.synergies=new AdvancedSynergyEntry[]{null,demo,inactive,absent,e};
        Eq(t.FormatDropInfoSynergies(null),"");AppDomain.CurrentDomain.SetData("ETGM_UI_EN",true);
        string baseText="Synergy Pair (N11[Owned] + N12[Owned] + N13 … | SynergyAny N20 / N21[Owned] / N22)";
        Eq(t.FormatDropInfoSynergies(passive),baseText);Ok(e.seenA==null && e.seenB==null,"native predicate skipped when index not active");
        p.ActiveExtraSynergies.Add(4);Eq(t.FormatDropInfoSynergies(passive),baseText+" SynergyActive");
        Ok(e.seenA==p && e.seenB==q,"preserve primary/secondary order");e.fail=true;Eq(t.FormatDropInfoSynergies(passive),baseText);
        e.fail=false;e.isActive=false;AppDomain.CurrentDomain.SetData("ETGM_UI_EN",null);Eq(t.FormatDropInfoSynergies(passive),baseText.Replace("[Owned]","[已有]"));
        g.SynergyManager.synergies=new AdvancedSynergyEntry[]{e,e,e,e,e,e,e,e};
        var lines=t.FormatDropInfoSynergies(passive).Split('\n');Ok(lines.Length==7 && lines[6]=="SynergyMore 2","line cap");
        g.PrimaryPlayer=null;e.isActive=true;q.ActiveExtraSynergies.Add(0);
        Ok(!t.FormatDropInfoSynergies(passive).Contains("SynergyActive"),"secondary alone does not supply active indices");
        t.current.labels[(int)DropInfoLabel.TypeGun]="";Eq(DropInfoDetails.ItemType(gun,t),"TypeGun");
        g.SynergyManager.synergies=new AdvancedSynergyEntry[]{new AdvancedSynergyEntry {NameKey="key",OptionalItemIDs=new List<int>{99}}};
        Eq(t.FormatDropInfoSynergies(passive),"");
        g.PrimaryPlayer=p;g.SecondaryPlayer=q;p.ActiveExtraSynergies.Add(0);g.SynergyManager.synergies=new[]{e};
        StringTableManager.onLookup=delegate { g.SecondaryPlayer=null; };
        string changed=t.FormatDropInfoSynergies(passive);
        Ok(changed.Contains("N11 + N12 + N13") && changed.EndsWith("SynergyActive") && e.seenB==q,
            "ownership rereads the party after the name lookup; active predicate keeps the original players");
        return count;
    }
}}
'@
$fixture = $fixture.Replace('ADAPTER',$adapter).Replace('NAMES',$names).Replace('LABELS',$labels).Replace('LANGUAGE',$language)
Add-Type -TypeDefinition ($core+"$([Environment]::NewLine)"+$stubs+"$([Environment]::NewLine)"+$fixture) -CompilerOptions '/langversion:5'
$originalFlag = [AppDomain]::CurrentDomain.GetData('ETGM_UI_EN')
try { $count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run() }
finally { [AppDomain]::CurrentDomain.SetData('ETGM_UI_EN',$originalFlag) }
if ($count -ne 31) { throw "Expected 31 runtime checks; executed $count." }
"PASS #2888: $count runtime checks; 3/3 files C# 5 parsed, real formatter and label/player adapters compiled in memory. No Unity runtime."
