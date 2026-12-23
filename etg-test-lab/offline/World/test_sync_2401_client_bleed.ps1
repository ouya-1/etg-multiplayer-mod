#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
function Plain([string]$path, [string]$boundary = $root) {
    $full = [IO.Path]::GetFullPath($path)
    for ($p = $full; ; $p = Split-Path -Parent $p) {
        if ($p -ne $boundary -and !$p.StartsWith($boundary + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Outside project: $path"
        }
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $p" }
        if ($p -eq $boundary) { break }
    }
    if ((Resolve-Path -LiteralPath $full).Path -ne $full) { throw "Unexpected resolved path: $path" }
    $full
}
$null = Plain $PSCommandPath
function Read-Source([string]$fileName) { [IO.File]::ReadAllText((Plain (Resolve-EtgmSrc $fileName))) }
function Member([string]$src, [string]$name) {
    $p = '(?m)^(?<indent>[\t ]+)private [^\r\n]*\b' + [regex]::Escape($name) + '\([^)]*\)\s*\{[\s\S]*?^\k<indent>\}'
    $m = [regex]::Matches($src, $p)
    if ($m.Count -ne 1) { throw "Missing production method: $name" }
    $m[0].Value
}
$mastery = @(
    Read-Source 'EtgMultiplayerMasteryHiddenFloor.cs'
    Read-Source 'EtgMultiplayerEnvActionSendSynergies.cs'
    Read-Source 'EtgMultiplayerStatusMorphKillSynergies.cs'
) -join [Environment]::NewLine
$environment = (Read-Source 'EtgMultiplayerEnvironment.cs') + [Environment]::NewLine +
    (Read-Source 'EtgMultiplayerEnvironmentRequests.cs')
$core = Plain (Resolve-EtgmSrc 'EtgMultiplayerClientBleed.cs')
$coreSource = [IO.File]::ReadAllText($core)
if ($coreSource -cnotmatch '(?m)^    internal sealed class ClientBleedCore\s*\{' -or
    $coreSource -match '\bEtgMultiplayerPlugin\b|\bUnityEngine\b') {
    throw 'Expected standalone client bleed batch/retry owner'
}
$ledger = Plain (Resolve-EtgmSrc 'EtgMultiplayerTransactionLedger.cs')
$effects = Plain (Resolve-EtgmSrc 'EtgMultiplayerClientBleedEffects.cs')
$protocol = Read-Source 'EtgMultiplayerProtocol.cs'
if ($protocol -notmatch 'public const byte Revision\s*=\s*255;') { throw 'Expected wire revision 255' }
if ($protocol -notmatch 'CompatibilityRevision\s*=\s*412;') { throw 'Expected working compatibility 412' }
$owner = [regex]::Matches($mastery, '(?m)^        private readonly ClientBleedCore clientBleed = new ClientBleedCore\(\);\r?$')
$adapter = [regex]::Matches($mastery, '(?ms)^        bool IClientBleedSender\.TrySendClientBleed\(int enemyId, ushort wireGun, float amount\)\s*\{.*?^        \}')
if ($owner.Count -ne 1 -or $adapter.Count -ne 1) { throw 'Missing unique production bleed owner or sender' }
$statusFields = [regex]::Matches($mastery, '(?m)^        private (?:const byte Client(?:Bleed|Cheese)StatusTrapAction|static GameActor(?:Bleed|Cheese)Effect cachedStandard(?:BleedTemplate|CheeseEffect))\b[^;\r\n]*;')
if ($statusFields.Count -ne 4) { throw 'Missing plugin status fields' }
$effectsSource = [IO.File]::ReadAllText($effects)
if ($effectsSource -cnotmatch '(?m)^    internal static class EtgMultiplayerClientBleedEffects\s*\{' -or
    $effectsSource -cnotmatch '(?m)^        private const string ClientBleedRuntimeIdentifier = "etgmp_client_bleed";\r?$' -or
    $effectsSource -match 'partial\s+class\s+EtgMultiplayerPlugin|static\s+GameActorBleedEffect\s+cachedStandardBleedTemplate\s*;') {
    throw 'Expected the standalone bleed helper and plugin-owned cache'
}
if ($mastery -cnotmatch 'public partial class EtgMultiplayerPlugin : IClientBleedSender\b') { throw 'Missing production sender binding' }
$constants = [regex]::Matches($environment, '(?m)^[\t ]*private const (?:byte|int) (?:EnvironmentPacketSize|EnvironmentFlipDirectionOffset|MsgEnvironmentState|EnvironmentTrapRequest|EnvironmentTrap) = [^;]+;')
if ($constants.Count -ne 5) { throw 'Missing environment transport constants' }
$code = @(
@'
using System;
using System.Collections.Generic;
using EtgMultiplayer;
namespace UnityEngine { }
public struct Vector2 {
    public float x,y;
    public Vector2(float x,float y) { this.x=x;this.y=y; }
    public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
    public float sqrMagnitude { get { return x*x+y*y; } }
}
public class GameObject {
    public bool Hammer, Destroyed;
    public static bool operator ==(GameObject a,GameObject b) {
        bool na=object.ReferenceEquals(a,null) || a.Destroyed;
        bool nb=object.ReferenceEquals(b,null) || b.Destroyed;
        return na || nb ? na==nb : object.ReferenceEquals(a,b);
    }
    public static bool operator !=(GameObject a,GameObject b) { return !(a==b); }
    public override bool Equals(object other) { return object.ReferenceEquals(this,other); }
    public override int GetHashCode() { return base.GetHashCode(); }
    public T GetComponent<T>() where T : class, new() { return Hammer ? new T() : null; }
}
public sealed class HammerOfDawnController {}
public class GameActorEffect {}
public sealed class GameActorBleedEffect : GameActorEffect {
    public string effectIdentifier;
    public bool AffectsPlayers,AffectsEnemies,AppliesTint,AppliesDeathTint,AppliesOutlineTint,PlaysVFXOnActor;
    public float duration,maxStackedDuration,ChargeAmount,ChargeDispelFactor;
    public int TintColor,DeathTintColor,OutlineTintColor,stackMode,resistanceType,ReticleState;
    public GameObject OverheadVFX,vfxChargingReticle,vfxExplosion;
}
public sealed class GameActorCheeseEffect : GameActorEffect {}
public sealed class Health { public bool IsDead { get { return false; } } }
public sealed class GameActor {
    public readonly Health healthHaver = new Health();
    public bool IsNormalEnemy { get { return true; } }
    public bool IsHarmlessEnemy { get { return false; } }
    public Vector2 CenterPosition { get { return new Vector2(0,0); } }
    public int CheeseCalls, BleedCalls;
    public readonly Dictionary<string,GameActorBleedEffect> Bleeds = new Dictionary<string,GameActorBleedEffect>();
    public GameActorEffect GetEffect(string key) { GameActorBleedEffect v; return Bleeds.TryGetValue(key,out v) ? v : null; }
    public void ApplyEffect(GameActorEffect effect,float amount,Projectile projectile) {
        var b=effect as GameActorBleedEffect;
        if (b != null) { BleedCalls++; Bleeds[b.effectIdentifier]=b; }
        if (effect is GameActorCheeseEffect) CheeseCalls++;
    }
}
public sealed class Projectile {
    public bool AppliesBleed;
    public GameActorBleedEffect bleedEffect;
    public GameActorCheeseEffect cheeseEffect;
}
public sealed class ProjectileModule {
    public int CloneSourceIndex=-1;
    public List<Projectile> projectiles = new List<Projectile>();
}
public sealed class ProjectileVolleyData {
    public bool ModulesAreTiers;
    public List<ProjectileModule> projectiles = new List<ProjectileModule>();
}
public sealed class Gun {
    public ProjectileModule singleModule = new ProjectileModule();
    public ProjectileVolleyData RawSourceVolley;
    public ProjectileVolleyData ModifiedVolley;
    public int CurrentStrengthTier;
    public ProjectileVolleyData Volley { get { return ModifiedVolley ?? RawSourceVolley; } }
    public ProjectileModule DefaultModule {
        get {
            var volley=Volley;
            if (volley==null) return singleModule;
            if (volley.ModulesAreTiers) {
                for (int i=0;i<volley.projectiles.Count;i++) {
                    var module=volley.projectiles[i];
                    if (module!=null && (module.CloneSourceIndex<0 ? i : module.CloneSourceIndex)==CurrentStrengthTier)
                        return module;
                }
            }
            return volley.projectiles[0];
        }
    }
}
public sealed class PickupObjectDatabase {
    public static readonly PickupObjectDatabase Instance = new PickupObjectDatabase();
    public List<object> Objects = new List<object>();
    public static Gun Elimentaler;
    public static object GetById(int id) { return id == 626 ? Elimentaler : null; }
}
public struct PeerHandle {}
public sealed class Peer {
    public bool hasPos { get { return true; } }
    public int floor;
    public Vector2 netPos { get { return new Vector2(0,0); } }
}
public sealed class EnemyState { public int floor; public GameActor actor; }
public static class ProjectileWire {
    public static void WriteUInt32(byte[] p,int at,uint v) { Array.Copy(BitConverter.GetBytes(v),0,p,at,4); }
    public static void WriteSingle(byte[] p,int at,float v) { Array.Copy(BitConverter.GetBytes(v),0,p,at,4); }
}
public sealed class EtgMultiplayerPlugin : IClientBleedSender {
    private const byte ProtocolRevision = 255;
    private const byte EnvironmentAckUnknown = 8, EnvironmentAckApplied = 9;
    private bool IsClient = true, sessionStarted = true;
    private bool hosting;
    private int myFloor, clientStatusEffectFloor, hostFloorCounter;
    private byte lastAck;
    private readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
    private readonly Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    private bool IsCoopDown(int slot) { return false; }
    private void SendEnvironmentAck(PeerHandle p,byte status,uint txn,int id,float detail) { lastAck=status; }
    private const ushort NoRemoteGun = 65535;
    private const uint Magic = 0x4D475445;
    private const byte mySlot = 1;
    private bool ready = true;
    private readonly List<byte[]> sent = new List<byte[]>();
    private static bool IsFinite(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
    private bool SendCustomEnvironmentTrapRequest(int id, Vector2 pos, byte action) {
        if (!ready) return false;
        sent.Add(BuildEnvironmentTrapRequestPacket(id, pos, (uint)sent.Count+1, action));
        return true;
    }
'@
$constants | ForEach-Object { $_.Value }
$owner[0].Value
$adapter[0].Value
$statusFields | ForEach-Object { $_.Value }
(Member $mastery 'TickClientBleed')
(Member $mastery 'TryReadClientBleed')
(Member $mastery 'ResolveStandardCheeseEffect')
(Member $mastery 'ApplyClientBleedCheeseStatusTrapPrefix')
(Member $environment 'BuildEnvironmentTrapRequestPacket')
@'
    private const string ExpectedBleedId = "etgmp_client_bleed";
    private int BleedCount(string field) {
        var info = typeof(ClientBleedCore).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return ((System.Collections.ICollection)info.GetValue(clientBleed)).Count;
    }
    private static void Check(bool ok,string label) { if(!ok) throw new Exception(label); }
    private static bool Find(List<byte[]> rows,int id,ushort gun,float amount,float applied) {
        foreach (byte[] p in rows) {
            if (BitConverter.ToInt32(p,8) != id || p[EnvironmentFlipDirectionOffset] != ClientBleedStatusTrapAction) continue;
            var pos = new Vector2(BitConverter.ToSingle(p,16),BitConverter.ToSingle(p,20));
            if (pos.y != gun || pos.x != amount) continue;
            float result; return TryReadClientBleed(pos,out result) && result == applied;
        }
        return false;
    }
    public static int Main() {
        try { return RunFixture(); }
        catch (Exception e) { Console.Error.WriteLine(e.GetType().Name+": "+e.Message); return 1; }
    }
    private static int RunFixture() {
        var f = new EtgMultiplayerPlugin();
        f.clientBleed.Observe(f, 7, 31, 0.125f, 1f);
        f.clientBleed.Observe(f, 7, 31, 0.25f, 1.1f);
        f.clientBleed.Observe(f, 7, 32, 0.0625f, 1f);
        f.clientBleed.Observe(f, 8, 31, 0.5f, 1f);
        f.clientBleed.Observe(f, 7, 31, -1f, 1.2f);
        Check(f.sent.Count == 1 && Find(f.sent,7,31,-1f,1f),"native sentinel immediate and separate");
        f.clientBleed.Flush(f, 1.24f);
        Check(f.sent.Count == 1,"no early flush");
        f.ready=false;
        f.clientBleed.Flush(f, 1.25f);
        Check(f.sent.Count == 1,"unaccepted batch retained");
        f.ready=true;
        f.clientBleed.Flush(f, 1.6f);
        f.clientBleed.Flush(f, 2f);
        Check(f.sent.Count == 4 && Find(f.sent,7,31,.375f,.375f)
            && Find(f.sent,7,32,.0625f,.0625f) && Find(f.sent,8,31,.5f,.5f),
            "last fractions preserved by target/source without duplicate flush");
        f.clientBleed.Observe(f, 9, 31, 3f, 3f);
        f.clientBleed.Observe(f, 9, 31, 2f, 3f);
        f.clientBleed.Flush(f, 3.25f);
        f.clientBleed.Flush(f, 3.26f);
        Check(f.sent.Count == 6 && Find(f.sent,9,31,4f,4f) && Find(f.sent,9,31,1f,1f),"preserved bounded split");
        foreach(float amount in new float[]{ 0f, -.125f, float.NaN, float.PositiveInfinity, 5f }) {
            f.clientBleed.Observe(f, 8, 31, amount, 4f);
            float ignored;
            Check(!TryReadClientBleed(new Vector2(amount,31),out ignored),"invalid amount rejected");
        }
        f.clientBleed.Flush(f, 5f);
        Check(f.sent.Count == 6,"invalid amounts were not sent");
        var ledger = new EtgMultiplayer.EnvironmentTransactionLedger();
        ledger.Admit(7,EtgMultiplayer.EnvironmentTransactionLedger.Accepted);
        ledger.Update(7,EtgMultiplayer.EnvironmentTransactionLedger.Executed);
        Check(!ledger.IsNew(7)&&ledger.Contains(7)&&ledger.StatusOf(7)==EtgMultiplayer.EnvironmentTransactionLedger.Executed,
            "one execution per transaction");
        f.ready = false;
        f.clientBleed.Observe(f, 12,50,-1f,6f);
        f.clientBleed.Observe(f, 12,50,-1f,6f);
        f.clientBleed.Observe(f, 12,50,.1f,6f);
        f.clientBleed.Observe(f, 12,50,.4f,6f);
        f.TickClientBleed(6.1f);
        Check(f.BleedCount("clientBleedSentinels") == 2 && f.sent.Count == 6,"failed sentinel stays separate");
        f.ready = true;
        f.TickClientBleed(6.2f);
        Check(f.sent.Count == 8 && Find(f.sent,12,50,-1f,1f),"both sentinels retry before normal due time");
        f.TickClientBleed(6.3f);
        f.TickClientBleed(7f);
        Check(f.sent.Count == 9 && Find(f.sent,12,50,.5f,.5f) && f.BleedCount("clientBleedBatches") == 0
            && f.BleedCount("clientBleedSentinels") == 0,"float rounding never leaves a positive tail");
        f.ready = false;
        f.clientBleed.Observe(f, 12,50,-1f,7f);
        f.clientBleed.Observe(f, 12,50,.5f,7f);
        f.myFloor = 1;
        f.ready = true;
        f.TickClientBleed(8f);
        Check(f.sent.Count == 9 && f.BleedCount("clientBleedSentinels") == 0 && f.BleedCount("clientBleedBatches") == 0,
            "old floor amount and sentinel cleared");
        f.clientStatusEffectFloor = f.myFloor;
        f.ready = false;
        f.clientBleed.Observe(f, 12,50,-1f,9f);
        f.clientBleed.Observe(f, 12,50,.5f,9f);
        f.clientBleed.Clear();
        f.ready = true;
        f.TickClientBleed(10f);
        Check(f.sent.Count == 9 && f.BleedCount("clientBleedSentinels") == 0 && f.BleedCount("clientBleedBatches") == 0,
            "reset clears both queues");

        var other = new EtgMultiplayerPlugin();
        f.ready = false;
        f.clientBleed.Observe(f, 20, 50, -1f, 11f);
        f.clientBleed.Observe(f, 20, 50, 4f, 11f);
        f.clientBleed.Observe(f, 20, 50, 2f, 11f);
        other.clientBleed.Observe(other, 20, 50, .25f, 11f);
        other.TickClientBleed(11.25f);
        f.TickClientBleed(11.25f);
        Check(other.sent.Count == 1 && Find(other.sent,20,50,.25f,.25f) && !other.clientBleed.HasPending
            && f.sent.Count == 9 && f.BleedCount("clientBleedSentinels") == 1 && f.BleedCount("clientBleedBatches") == 1,
            "two instances with the same key isolate state and failed fragment");
        f.ready = true;
        f.TickClientBleed(11.26f);
        Check(f.sent.Count == 11 && Find(f.sent,20,50,-1f,1f) && Find(f.sent,20,50,4f,4f)
            && BitConverter.ToSingle(f.sent[9],16) == -1f && BitConverter.ToSingle(f.sent[10],16) == 4f,
            "FIFO sentinel precedes the accepted first fragment");
        f.TickClientBleed(11.27f);
        Check(f.sent.Count == 12 && Find(f.sent,20,50,2f,2f) && !f.clientBleed.HasPending,
            "failed send retained all six points, with one fragment per tick");

        var h = new EtgMultiplayerPlugin { IsClient=false, hosting=true };
        var a = new GameActor(); var b = new GameActor();
        h.remotePlayers.Add(1,new Peer { floor=h.hostFloorCounter });
        h.enemyStates.Add(12,new EnemyState { floor=h.hostFloorCounter, actor=a });
        h.enemyStates.Add(13,new EnemyState { floor=h.hostFloorCounter, actor=b });
        var native = new GameActorBleedEffect { effectIdentifier="native", ChargeAmount=17f,
            ChargeDispelFactor=8f, AffectsEnemies=true, stackMode=3, resistanceType=2, ReticleState=4,
            vfxExplosion=new GameObject() };
        a.ApplyEffect(native,.125f,null);
        var gun = new Gun();
        gun.singleModule.projectiles.Add(new Projectile { AppliesBleed=true, bleedEffect=native, cheeseEffect=new GameActorCheeseEffect() });
        PickupObjectDatabase.Elimentaler=gun;
        var db=PickupObjectDatabase.Instance;
        var peer = new PeerHandle();
        var hit = new Vector2(.5f,50);
        db.Objects=null;
        ApplyClientBleedCheeseStatusTrapPrefix(h,12,1,6,peer,hit,ClientBleedStatusTrapAction);
        Check(h.lastAck==EnvironmentAckUnknown && cachedStandardBleedTemplate==null && a.BleedCalls==1,
            "unavailable database list safely rejects");
        db.Objects=new List<object> {
            null,new Gun(),new Gun {singleModule=null},new Gun {singleModule=new ProjectileModule {projectiles=null}},
            new Gun {RawSourceVolley=new ProjectileVolleyData()},
            new Gun {ModifiedVolley=new ProjectileVolleyData {projectiles=null}},
            new Gun {RawSourceVolley=new ProjectileVolleyData {projectiles=new List<ProjectileModule> {null}}},
            gun
        };
        ApplyClientBleedCheeseStatusTrapPrefix(h,12,1,1,peer,hit,ClientBleedStatusTrapAction);
        Check(h.lastAck == EnvironmentAckUnknown && cachedStandardBleedTemplate == null
            && a.Bleeds.Count == 1,"no reticle means no runtime effect or cache");
        native.vfxChargingReticle = new GameObject();
        ApplyClientBleedCheeseStatusTrapPrefix(h,12,1,2,peer,hit,ClientBleedStatusTrapAction);
        ApplyClientBleedCheeseStatusTrapPrefix(h,13,1,3,peer,hit,ClientBleedStatusTrapAction);
        var av=(GameActorBleedEffect)a.GetEffect(ExpectedBleedId);
        var bv=(GameActorBleedEffect)b.GetEffect(ExpectedBleedId);
        Check(h.lastAck == EnvironmentAckApplied && cachedStandardBleedTemplate == native && av != native
            && bv != native && av != bv && av.ReticleState == 0 && bv.ReticleState == 0
            && av.vfxChargingReticle == native.vfxChargingReticle && av.vfxExplosion == native.vfxExplosion
            && av.ChargeAmount == 17f && av.ChargeDispelFactor == 8f && av.stackMode == 3 && av.resistanceType == 2,
            "same prefab configuration, independent target runtime and reticle state");
        av.ReticleState = 7;
        ApplyClientBleedCheeseStatusTrapPrefix(h,12,1,4,peer,hit,ClientBleedStatusTrapAction);
        Check(a.GetEffect(ExpectedBleedId) == av && b.GetEffect(ExpectedBleedId) == bv
            && bv.ReticleState == 0 && a.GetEffect("native") == native && native.ReticleState == 4,
            "repeat shares only the same target's remote runtime, native unchanged");
        int before=a.BleedCalls;
        var oldReticle=av.vfxChargingReticle;
        native.vfxChargingReticle=new GameObject();
        oldReticle.Destroyed=true;
        Check(!object.ReferenceEquals(av.vfxChargingReticle,null) && av.vfxChargingReticle==null,
            "mock Unity destroyed object");
        ApplyClientBleedCheeseStatusTrapPrefix(h,12,1,7,peer,hit,ClientBleedStatusTrapAction);
        Check(h.lastAck==EnvironmentAckUnknown && a.BleedCalls==before && a.GetEffect(ExpectedBleedId)==av
            && cachedStandardBleedTemplate==native && native.vfxChargingReticle!=null,"invalid active reticle never reapplied");
        av.vfxChargingReticle=null;
        ApplyClientBleedCheeseStatusTrapPrefix(h,12,1,8,peer,hit,ClientBleedStatusTrapAction);
        Check(h.lastAck==EnvironmentAckUnknown && a.BleedCalls==before,"missing active reticle never reapplied");

        var variant = new GameActorBleedEffect {vfxChargingReticle=new GameObject(),vfxExplosion=new GameObject()};
        var selected = new ProjectileModule {CloneSourceIndex=4};
        selected.projectiles.Add(new Projectile {AppliesBleed=true,bleedEffect=variant});
        var raw = new ProjectileVolleyData {ModulesAreTiers=true,
            projectiles=new List<ProjectileModule> {null,new ProjectileModule(),selected}};
        var tiered = new Gun {RawSourceVolley=raw,CurrentStrengthTier=4};
        db.Objects=new List<object> {tiered,gun};
        cachedStandardBleedTemplate=null;
        Check(EtgMultiplayerClientBleedEffects.ResolveStandardBleedTemplate(ref cachedStandardBleedTemplate)==variant,"raw volley nonzero clone-source tier");
        tiered.ModifiedVolley=new ProjectileVolleyData {projectiles=new List<ProjectileModule> {gun.singleModule}};
        cachedStandardBleedTemplate=null;
        Check(EtgMultiplayerClientBleedEffects.ResolveStandardBleedTemplate(ref cachedStandardBleedTemplate)==native,"effective modified volley overrides raw source");
        tiered.ModifiedVolley=new ProjectileVolleyData();
        cachedStandardBleedTemplate=null;
        Check(EtgMultiplayerClientBleedEffects.ResolveStandardBleedTemplate(ref cachedStandardBleedTemplate)==native,"empty effective volley is skipped before valid single module");
        ApplyClientBleedCheeseStatusTrapPrefix(h,12,1,5,peer,new Vector2(0,0),ClientCheeseStatusTrapAction);
        Check(ClientCheeseStatusTrapAction == 0xB8 && h.lastAck == EnvironmentAckApplied && a.CheeseCalls == 1
            && b.CheeseCalls == 0 && a.GetEffect(ExpectedBleedId) == av && av.ReticleState == 7,
            "0xB8 cheese stays independent of bleed");
        Console.WriteLine("PASS #2401: sentinel retry/reset, rounding, clone isolation, destroyed reticle, safe volleys, cheese, wire, ledger");
        return 0;
    }
}
'@
)
$dir = Join-Path $env:TEMP ('.sync-2401-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $null = Plain $dir $oldTemp
    $env:TEMP = $env:TMP = $dir
    $file = Join-Path $dir 'fixture.cs'; $exe = Join-Path $dir 'fixture.exe'
    [IO.File]::WriteAllLines($file, [string[]]$code, [Text.UTF8Encoding]::new($false))
    $fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319'
    & (Join-Path $fw 'csc.exe') /nologo /noconfig /utf8output /langversion:5 /codepage:65001 "/r:$fw\System.dll" "/out:$exe" $file $ledger $effects $core
    $compileExit = $LASTEXITCODE
    "Framework csc /langversion:5 exit=$compileExit"
    if ($compileExit) { throw "Compiler exit $compileExit" }
    & $exe
    $fixtureExit = $LASTEXITCODE
    "Fixture exit=$fixtureExit"
    if ($fixtureExit) { throw "Fixture exit $fixtureExit" }
} finally {
    $env:TEMP = $oldTemp; $env:TMP = $oldTmp
    $null = Plain $dir $oldTemp
    foreach ($artifact in @($file,$exe)) {
        if ($artifact -and (Test-Path -LiteralPath $artifact -PathType Leaf)) { [IO.File]::Delete((Plain $artifact $oldTemp)) }
    }
    [IO.Directory]::Delete($dir,$false)
}
