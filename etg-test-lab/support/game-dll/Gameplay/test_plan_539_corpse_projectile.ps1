# Offline: compile production inline/deferred hits, capture, codec, atlas lookup and destruction
# callbacks in memory. Unity objects, the transport and unrelated subsystems are stubs.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

function Read-Repo($name) { [IO.File]::ReadAllText((Resolve-EtgmSrc $name)) }
$c = Read-Repo 'EtgMultiplayerCombat.cs'
$p = Read-Repo 'EtgMultiplayerProjectiles.cs'
$w = Read-Repo 'EtgMultiplayerProjectileWire.cs'
# Linked worktrees may only have the untracked native reference in the main checkout.
$native = 'decompiled/KilledEnemiesBecomeProjectileModifier.cs'
$nativeRoot = $root
if (!(Test-Path -LiteralPath (Join-Path $root $native) -PathType Leaf)) {
    $common = git -C $root rev-parse --path-format=absolute --git-common-dir
    if ($LASTEXITCODE) { throw "Missing native reference: $native" }
    $nativeRoot = Split-Path -Parent $common
}
$n = [IO.File]::ReadAllText((Join-Path $nativeRoot $native))
function Part([string]$source,[string]$start,[string]$end) {
    $i = $source.IndexOf($start,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $source.IndexOf($end,$i,[StringComparison]::Ordinal)
    if ($j -le $i) { throw "Missing $end" }
    $source.Substring($i,$j-$i)
}
function Require([string]$source,$items) {
    foreach ($item in $items) { if (!$source.Contains($item)) { throw "Missing $item" } }
}
Require $n @('if (CompletelyBecomeProjectile && (bool)hitRigidbody.sprite)', 'Instantiate(BaseProjectile.gameObject',
    'SetSprite(hitRigidbody.sprite.Collection, hitRigidbody.sprite.spriteId)', 'component.shouldRotate = true;',
    'GetMaxHealth() * 2f', '"Pinball"')
Require $c @('typeof(KilledEnemiesBecomeProjectileModifier), "HandleHitEnemy"', 'typeof(CorpseConversion), "Transpiler"',
    'typeof(KilledEnemiesBecomeProjectileModifier), "HandleHitEnemyHitEnemy"', 'typeof(PinballCombatOwnerPatch), "ProjectilePrefix"',
    'instruction.opcode == OpCodes.Stfld && rotate.Equals(instruction.operand)', 'OpCodes.Ldarg_2',
    'deferred.corpse = corpse;', 'corpse && applied > 0f', 'hit.corpse && applied > 0f',
    'health == null || !health.IsDead', 'modifier.CompletelyBecomeProjectile', 'controller.OverrideProjectile',
    '!HasValidCorpseSpriteFrame(collection, spriteId)', 'ConvertRemoteCorpse failed:')
Require $p @('MsgProjectileSnapshot = 0x30;', 'MsgProjectileRemove = 0x31;', 'ProjectileRecordSize = 52;',
    'kind != CorpseProjectileKind', 'AccessTools.Method(typeof(Projectile), "DieInAir")',
    'AccessTools.Method(typeof(Projectile), "OnDestroy")', 'hostProjectileIds.TryGetValue(projectile, out id)) RemoveHostProjectile(id);',
    'removedProjectileIds.Add(id);', 'remoteProjectiles.Remove(id);', 'WatchProjectile(projectile);',
    'state.velocity = synthesizedWallVelocity', 'projectile.baseData.damage', 'projectile.collidesWithPlayer ? 2 : 0',
    'return modifier != null ? modifier.BaseProjectile : null;', 'corpseAtlas = ResolveCorpseCollection(state, owner);',
    'projectile.sprite.SetSprite(corpseAtlas, state.spriteId);', 'projectile.collidesWithEnemies = false;',
    'projectile.Owner = null;', 'projectile.Shooter = null;', 'liveOwner = false;')
$ack = Part $c 'private void HandleEnemyHitAck(' 'private void TickCombat('
if ($ack -match 'Instantiate|OnHitEnemy|ConvertRemoteCorpse|HandleHitEnemy') { throw 'ACK replayed conversion' }
$d = Read-Repo 'EtgMultiplayerProjectileDescriptorWire.cs'
# Compile the real ordinary pending pass, not an approximation of its resolution predicate.
$pass = Part $p 'List<uint> queued = scratchPendingProjectileIds;' 'List<uint> expired = scratchExpiredProjectileIds;'
$prefab = Part $p 'private Projectile ResolveProjectilePrefab(' 'if (IsTrapOwner(state.owner) && state.kind == RoomChallengeProjectileKind)'
$receive = Part $p 'NetworkProjectile state = existed ? previous :' 'if (!SourceClock.Legacy)'
$refresh = Part $p 'state.lastPacket = arrivedAt;' 'if (existed && state.projectile != null)'
$parts = @(
    Part $p 'private const byte MsgProjectileSnapshot =' 'private readonly Dictionary<AIBulletBank, int> enemyScriptOwners'
    Part $p 'private const int TrapOwnerFamily =' '//'
    Part $p 'private readonly Dictionary<uint, NetworkProjectile> hostProjectiles =' '// #70'
    Part $p 'private readonly byte[][] projectileChunks =' 'private float projectileSendTimer;'
    Part $p 'private static uint CorpseCollectionKey(' 'private void CaptureEnemyProjectile('
    Part $p 'private static bool IsTrapOwner(' 'private Projectile LookupTrapBulletPrefab('
    Part $p 'private void BroadcastProjectileChunk(' '// Sequence comparison'
    Part $p 'private void RegisterHostProjectile(' 'private static void ObserveRemoteProjectileAirDeath('
    Part $p 'private void RemoveHostProjectile(uint id)' 'private readonly List<uint> scratchPlainRemoveIds'
    Part $p 'private void HandleProjectileRemove(' '// #70: bounded'
    Part $p 'private int ComparePendingProjectiles(' 'private void TickRemoteProjectiles('
    Part $p 'private static void AcceptLoopSnapshot(' '// End loop visuals.'
    Part $c 'private static class CorpseConversion' 'private static KilledEnemiesBecomeProjectileModifier FullStarModifier('
    Part $c 'private void ConvertRemoteCorpse(' 'private static class PinballCombatOwnerPatch'
    # Run the real host queue, dedup, damage accounting and ACK paths in both modes.
    Part $c 'private const byte MsgEnemyHit =' 'private const byte MsgRunStats'
    Part $c 'private long hostHitRequestsReceived' 'private readonly Dictionary<int, PlayerRunStats> runStats'
    Part $c 'private long enemyHitsApplied;' 'private bool HitSessionMatches('
    Part $c 'private HitTicket CaptureHitAck(' 'private bool TryGetAckHit('
    Part $c 'private void RetireIfCurrent(' 'private void ClearPendingEnemyHits('
    Part $c '[System.Runtime.InteropServices.StructLayout(' 'private sealed class PlayerRunStats'
    Part $c 'private const int EnemyHitGlitter =' 'private void InstallCombatHooks('
    Part $c 'private string RemoteHitSource(' '// Drains queued hit applications'
    Part $c 'private void DrainHitRecords(' '// Drops a departing connection'
    Part $c 'private static byte[] BuildHitAck(' '// The ACK dispatcher'
) -join [Environment]::NewLine
$code = @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
$($w.Substring($w.IndexOf('namespace EtgMultiplayer')))
$($d.Substring($d.IndexOf('namespace EtgMultiplayer')))
namespace EtgMultiplayer {
public class EtgMultiplayerPlugin {
    public class tk2dSpriteDefinition {
        public string name = "frame";
        public bool enabled = true;
        public bool Valid { get { return name.Length != 0 && enabled; } }
    }
    public class tk2dSpriteCollectionData {
        public string name, spriteCollectionName, spriteCollectionGUID;
        public tk2dSpriteDefinition[] spriteDefinitions = {new tk2dSpriteDefinition(),new tk2dSpriteDefinition(),new tk2dSpriteDefinition()};
        public tk2dSpriteCollectionData platformInst;
        public bool forceNullInst, throwInst;
        public tk2dSpriteCollectionData inst { get {
            if (throwInst) throw new Exception("atlas");
            return forceNullInst ? null : (platformInst ?? this);
        } }
    }
    public class Sprite {
        public tk2dSpriteCollectionData Collection;
        public int writes;
        int current;
        public int spriteId {
            get { return current; }
            set { writes++; current=value; }
        }
        public void SetSprite(tk2dSpriteCollectionData atlas,int id) {
            if (fault==Fault.Sprite) throw new Exception("sprite");
            Collection=atlas; spriteId=id;
        }
    }
    public class AIActor {
        public Sprite sprite;
        public SpeculativeRigidbody specRigidbody;
        public HealthHaver healthHaver;
        public Knockback knockbackDoer;
        public bool IsNormalEnemy=true,IsGone,HasBeenGlittered,HasBeenEngaged,isActiveAndEnabled=true,StealthDeath,erased;
        public Transform transform=new Transform();
        public void EraseFromExistence() {
            StealthDeath=true;
            if (fault==Fault.Erase) throw new Exception("erase");
            erased=true;
        }
    }
    public class HealthHaver {
        public AIActor aiActor;
        public bool IsBoss;
        public float hp=5;
        public bool IsDead { get { return hp<=0; } }
        public float GetCurrentHealth(){return hp;}
    }
    public class SpeculativeRigidbody {
        public AIActor aiActor;
        public Sprite sprite;
        public bool enabled=true,CollideWithOthers=true;
        public List<PixelCollider> PixelColliders=new List<PixelCollider>();
    }
    public class Projectile {
        public object Owner, Shooter;
        public GameObject gameObject=new GameObject();
        public Sprite sprite;
        public bool shouldRotate,IsReflectedBySword;
        public int LastReflectedSlashId;
        public Action<Projectile> OnDestruction;
    }
    public class KilledEnemiesBecomeProjectileModifier { public bool CompletelyBecomeProjectile; public Projectile BaseProjectile; }
    class EnemyState { public AIActor actor; public int floor; }
    public class Vector2 {
        public float x,y; public Vector2(float a,float b){x=a;y=b;}
        public static Vector2 zero=new Vector2(0,0);
        public float ToAngle(){return 0;}
    }
    public class Vector3 { public static Vector3 zero=new Vector3(); }
    public class Transform { public Vector3 position=new Vector3(); }
    class Quaternion { public static Quaternion Euler(float x,float y,float z){return new Quaternion();} }
    public class GameObject {
        public Projectile shot; public bool destroyed; public Vector3 position;
        public T GetComponent<T>() where T:class {return shot as T;}
    }
    enum Fault { None, Atlas, NoKey, Prefab, NoPrefab, Instantiate, NoShot, Sprite, Rejected, BeforeWatch, Capture, Erase }
    static Fault fault;
    static GameObject clone;
    static class UnityEngine {
        public static class Object {
            public static GameObject Instantiate(GameObject prefab,Vector3 pos,Quaternion rotation) {
                if (fault==Fault.Instantiate) throw new Exception("instantiate");
                clone=new GameObject{position=pos};
                if (fault!=Fault.NoShot) clone.shot=new Projectile{gameObject=clone,sprite=new Sprite(),
                    IsReflectedBySword=fault==Fault.BeforeWatch};
                return clone;
            }
            public static void Destroy(GameObject go){Check(go==clone && !go.destroyed,"unexpected destroy"); go.destroyed=true;}
        }
    }
    class CodeInstruction {
        public OpCode opcode; public object operand;
        public CodeInstruction(OpCode op,object arg){opcode=op;operand=arg;}
    }
    static class AccessTools {
        public static bool missing;
        public static FieldInfo Field(Type t,string name){return missing ? null : t.GetField(name);}
        public static MethodInfo Method(Type t,string name){return t.GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic);}
    }
    class RemoteProjectileExplosion { public Vector2 position,sourceNormal; }
    class RemoteProjectileCollision { public float x,y,normalX,normalY; }
    class Clip { public float fps; public Sprite[] frames; }
    class Prediction { public bool Active; }
    enum CoreDamageTypes { None }
    class NetworkProjectile {
        public uint id,birthGroupKey,sourceMillis; public int owner,clockCalibration;
        public ushort template,spriteId; public byte flags,kind,module,variant,terminalEffects;
        public Vector2 position,velocity,scale; public float damage,angle,stoppingTrailLifetime,createdAt,receivedAt,lastPacket,loopAnimElapsed;
        public CoreDamageTypes damageTypes;
        public Projectile projectile;
        public bool isTier0Reflectable;
        public RemoteProjectileExplosion terminalExplosion;
        public RemoteProjectileCollision terminalCollision;
        public Clip clientLoopClip;
        public Prediction reflectionPrediction=new Prediction();
        $((Part $p 'public float silence;' 'public bool relocateFrame;'))
    }
    static class Time { public static float unscaledTime=1; public static int frameCount; }
    static class BraveTime { public const float DeltaTime=0.02f; }
    static class Resources {
        public static object collection;
        public static int scans;
        public static T[] FindObjectsOfTypeAll<T>() { scans++; return (T[])collection; }
    }
    static class Mathf {
        public static float Repeat(float f,float n){return f%n;}
        public static float Max(float a,float b){return Math.Max(a,b);}
    }
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    bool hosting = true, IsClient, sessionStarted = true;
    bool TryFindEnemyActor(AIActor actor,out int id) { id=17; return true; }
    AIActor ResolveEnemyTemplate(int id) { return null; }
    class PunchoutGunController {}
    readonly Dictionary<uint,PendingEnemyHit> pendingEnemyHits = new Dictionary<uint,PendingEnemyHit>(HitCapacity);
    HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
    Dictionary<Projectile,uint> preparedProjectileIds=new Dictionary<Projectile,uint>();
    Dictionary<uint,NetworkProjectile> preparedProjectiles=new Dictionary<uint,NetworkProjectile>();
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    HashSet<uint> localProjectileContacts=new HashSet<uint>(),lateCreateProjectileIds=new HashSet<uint>();
    HashSet<int> missingEnemyIds=new HashSet<int>();
    List<NetworkProjectile> scratchSingleHostProjectile=new List<NetworkProjectile>();
    List<uint> scratchPendingProjectileIds=new List<uint>();
    List<byte[]> packets=new List<byte[]>();
    const uint Magic=0x12345678;
    const byte ProtocolRevision=1;
    bool birthGroupOff=true,birthGroupScanCapture;
    int birthGroupLateCaptures,birthGroupPrepareFailures,projectileUnknownRemovals,projectileLateCreateRecovered;
    int pendingProjectileTemplateRetries,pendingProjectileTemplateDrops,pendingProjectileOverflowDrops,trapBulletIndexMisses;
    class Ledger {
        public int HeldInPendingCount,Recalibrations;
        public void NotePrepareFailed(uint k,uint id,float t){}
        public void NoteReleased(uint k,uint id,float t){}
        public void NoteCommitTombstoned(uint k,uint id,float t){}
    }
    Ledger birthGroupLedger=new Ledger(),projectileSourceOffset=new Ledger();
    static class ProjectileReflectionAgunimNative { public static bool IsReflectable(Projectile p){return false;} }
    static class DrawSmoothing { public static void Clear(Projectile p){} }
    readonly string[] hitSourceBySlot=new string[2];
    class Peer { public int assignedSlot=1; }
    class PeerHandle {}
    public class PixelCollider {}
    public class Knockback {
        public static implicit operator bool(Knockback k){return k!=null;}
        public void ApplyKnockback(Vector2 v,float f){}
    }
    class FreezeHitAction {}
    enum DamageCategory { Normal, BlackBullet, Unstoppable }
    const byte EnemyHitDevolver=4, EnemyHitFreeze=8, EnemyHitWolf=12, EnemyHitNativeBlueGuon=16,
        EnemyHitNativePlayerExplosion=20, EnemyHitNativePlayerChainLightning=24, EnemyHitNativePlayerLifeOrbBurst=28,
        EnemyHitNativePlayerInstantEffect=32, EnemyHitNativePlayerKnife=64, EnemyHitNativePlayerSword=128;
    int hostFloorCounter,applyingHitSlot,damageCalls;
    bool capturedWhileIntact;
    string error;
    List<byte[]> replies=new List<byte[]>();
    System.Diagnostics.Stopwatch profileClock=new System.Diagnostics.Stopwatch();
    static class StringTableManager { public static string GetEnemiesString(string key){return key;} }
    static bool IsFinite(float f){return !float.IsNaN(f) && !float.IsInfinity(f);}
    static byte[] BuildPacket(byte kind,int slot,Vector3 v){var b=new byte[24];b[4]=kind;return b;}
    void ReplyToEnemyHit(byte[] ack,PeerHandle source,Peer peer){replies.Add(ack);}
    void ApplyRemoteEnemyDamage(HealthHaver health,float damage,params object[] extra){damageCalls++;health.hp-=damage;}
    string[] ReadDevolverTargets(byte[] b){return null;}
    FreezeHitAction[] ReadFreezeHitActions(byte[] b){return null;}
    void ApplyRemoteDevolver(AIActor actor,string[] targets,int slot){}
    void ApplyRemoteFreezeHits(AIActor actor,FreezeHitAction[] actions,int slot){}
    double ProfileSeconds(long t){return 0;}
    void ProfileCombatHit(double a,double b){}
    void PerfDeferredWork(double ms,string name){}
    void PerfBusinessApplied(float at,string name){}
    void LogBoth(string message){error=message;}
    static void ForgetFiredShot(Projectile p){}
    void RestoreProjectileRange(Projectile p){}
    void ForgetShadowProjectile(Projectile p){}
    void RetireHostProjectileReflection(Projectile p,bool b=true){}
    void ForgetLocalPlayerShot(Projectile p){}
    void RestorePreparedDestroyedState(uint id,Projectile p){}
    void QueueProjectileContact(uint id,bool b){}
    void RetireMineFlayerTrail(uint id){}
    void RemoveMineFlayerTrailCapture(uint id){}
    void ForgetMeduziProjectileVisual(uint id){}
    void RememberClientReflectionProjection(Projectile p,uint id){}
    void StopRemoteProjectilePresentation(Projectile p,bool b,byte t,bool c=false){}
    void RestoreReusedComponentState(Projectile p){}
    void ReplayPreparedRemoteProjectileTerminal(uint id,NetworkProjectile p,byte t){}
    void AbandonPreparedProjectile(NetworkProjectile p,bool b){}
    void PerfDangerTerminal(double ms){}
    void AbortClientReflectionPrediction(NetworkProjectile p,string reason){}
    bool TryReturnProjectileToPool(Projectile p){return true;}
    bool NativeReflectionQuarantined(Projectile p){return fault==Fault.Rejected;}
    void EnsureHostProjectileReflection(Projectile p){if(fault==Fault.BeforeWatch)throw new Exception("before watch");}
    NetworkProjectile RentHostNetworkProjectile(){return new NetworkProjectile();}
    NetworkProjectile RentClientNetworkProjectile(){return new NetworkProjectile();}
    void ReturnHostNetworkProjectile(NetworkProjectile s){}
    void ReturnClientNetworkProjectile(NetworkProjectile s){}
    void MarkHostProjectileSent(NetworkProjectile s,float t){}
    void CaptureBirthGroupMember(NetworkProjectile s,uint t){throw new Exception("expected single capture");}
    uint SourceMillisNow(){return 1000;}
    bool BroadcastWorldPacket(byte[] p){packets.Add((byte[])p.Clone());return true;}
    void ReadHostProjectile(NetworkProjectile s) {
        if(fault==Fault.Capture)throw new Exception("capture");
        EnemyState enemy;
        if(enemyStates.TryGetValue(s.owner,out enemy))
            capturedWhileIntact=enemy.actor.specRigidbody.enabled && !enemy.actor.erased;
        s.position=new Vector2(12,23); s.velocity=new Vector2(-4,2); s.scale=new Vector2(1,1);
        s.flags=2; s.damage=5.5f; s.spriteId=(ushort)s.projectile.sprite.spriteId;
    }
    static Clip FindLoop(Projectile p,int id,bool host,out int anchor){throw new Exception("corpse entered loop");}
    KilledEnemiesBecomeProjectileModifier modifier=new KilledEnemiesBecomeProjectileModifier {BaseProjectile=new Projectile()};
    KilledEnemiesBecomeProjectileModifier FullStarModifier(){
        if(fault==Fault.Prefab)throw new Exception("prefab");
        return modifier;
    }
    $prefab
        throw new Exception("unexpected non-corpse");
    }
    $ack
    $parts
    static void Check(bool ok,string name) { if (!ok) throw new Exception(name); }
    // Preserve the receiver's first-sighting and refresh logic on repeated samples.
    NetworkProjectile Receive(byte[] packet,uint id) {
        NetworkProjectile previous;
        bool existed=pendingProjectiles.TryGetValue(id,out previous);
        float arrivedAt=Time.unscaledTime;
        $receive
        state.id=id; state.owner=BitConverter.ToUInt16(packet,20); state.kind=packet[22];
        state.template=BitConverter.ToUInt16(packet,24); state.module=packet[26]; state.variant=packet[27];
        AcceptLoopSnapshot(state,BitConverter.ToUInt16(packet,52));
        $refresh
        pendingProjectiles[id]=state;
        return state;
    }
    int createCalls;
    bool CreateRemoteProjectile(NetworkProjectile state) {
        createCalls++;
        var atlas=ResolveCorpseCollection(state,null);
        Check(atlas!=null && modifier.BaseProjectile!=null,"unresolved spawn consumed creation slot");
        state.projectile=new Projectile{sprite=new Sprite{Collection=atlas,spriteId=state.spriteId}};
        WatchProjectile(state.projectile);
        remoteProjectiles[state.id]=state;
        remoteProjectileIds[state.projectile]=state.id;
        return true;
    }
    void Tick() {
        Time.frameCount++;
        scratchPendingProjectileIds.Clear();
        $pass
    }
    static void Reject(NetworkProjectile state,ushort id,string label) {
        Sprite sprite=state.projectile.sprite;
        int writes=sprite.writes,old=sprite.spriteId;
        ushort anchor=state.spriteId;
        AcceptLoopSnapshot(state,id);
        Check(state.spriteId==anchor && sprite.writes==writes && sprite.spriteId==old,"snapshot wrote "+label);
        // Exercise presentation independently, even if a formerly valid frame goes bad.
        state.spriteId=id;
        ApplyLoopSprite(state,0.1f);
        Check(sprite.writes==writes && sprite.spriteId==old,"presentation wrote "+label);
        state.spriteId=anchor;
    }
    static void TestFrames(NetworkProjectile state,tk2dSpriteCollectionData atlas,tk2dSpriteCollectionData wrong) {
        Sprite sprite=state.projectile.sprite;
        sprite.Collection=null; Reject(state,1,"missing atlas");
        sprite.Collection=wrong; Reject(state,1,"wrong atlas");
        sprite.Collection=atlas;
        var defs=atlas.spriteDefinitions;
        atlas.spriteDefinitions=null; Reject(state,1,"missing definitions");
        atlas.spriteDefinitions=defs;
        Reject(state,3,"out of range");
        defs[1]=null; Reject(state,1,"null definition");
        defs[1]=new tk2dSpriteDefinition{name=null}; Reject(state,1,"null name");
        defs[1].name=""; Reject(state,1,"empty name");
        defs[1].name="other"; defs[1].enabled=false; Reject(state,1,"invalid definition");
        defs[1].enabled=true;
        // Platform-atlas divergence: raw collection looks valid while collection.inst is null or invalid.
        atlas.forceNullInst=true; Reject(state,1,"null platform inst");
        atlas.forceNullInst=false;
        var badInst=new tk2dSpriteCollectionData();
        badInst.spriteDefinitions[1]=null;
        atlas.platformInst=badInst; Reject(state,1,"invalid platform inst frame");
        var goodInst=new tk2dSpriteCollectionData();
        atlas.platformInst=goodInst;
        atlas.spriteDefinitions=null;
        int writes=sprite.writes;
        AcceptLoopSnapshot(state,1);
        ApplyLoopSprite(state,0.1f);
        Check(sprite.spriteId==1 && sprite.writes==writes+1 && state.spriteId==1,"valid platform inst update");
        atlas.platformInst=null;
        atlas.spriteDefinitions=defs;
    }
    static void TestPending(byte[] packet,tk2dSpriteCollectionData atlas,tk2dSpriteCollectionData wrong) {
        var client=new EtgMultiplayerPlugin{IsClient=true,hosting=false};
        Resources.collection=new tk2dSpriteCollectionData[]{wrong};
        Time.unscaledTime=10;
        var s=client.Receive(packet,1);
        Check(client.ResolveProjectilePrefab(s,null)!=null && client.ResolveCorpseCollection(s,null)==null,"prefab only");
        client.Tick();
        for(int i=1;i<=6;i++) {
            Time.unscaledTime=10+i*0.25f;
            client.Receive(packet,1);
            client.Tick();
        }
        Check(client.pendingProjectiles.Count==1 && s.receivedAt==10 && s.lastPacket==11.5f &&
            client.pendingProjectileTemplateRetries==7 && client.createCalls==0,"deadline inclusive");
        Time.unscaledTime=11.51f;
        client.Receive(packet,1);
        client.Tick();
        Check(client.pendingProjectiles.Count==0 && client.pendingProjectileTemplateDrops==1 &&
            client.pendingProjectileOverflowDrops==0 && client.createCalls==0,"refresh cannot extend 1.5s deadline");

        Time.unscaledTime=20;
        for(uint i=1;i<=512;i++) client.Receive(packet,i);
        client.Tick();
        Check(client.pendingProjectiles.Count==512 && client.pendingProjectileOverflowDrops==0 &&
            client.createCalls==0,"capacity inclusive");
        // The 513th record has a different, loaded atlas. The first pass is bounded
        // to 512 entries; the next must reach and admit this younger record.
        Time.unscaledTime=20.1f;
        byte[] later=(byte[])packet.Clone();
        ProjectileWire.WriteUInt32(later,24,CorpseCollectionKey(wrong));
        client.Receive(later,513);
        client.Tick();
        Check(client.pendingProjectileOverflowDrops==512 && client.pendingProjectiles.Count==1 &&
            client.pendingProjectiles.ContainsKey(513) && client.createCalls==0,"overflow did not free queue");
        client.Tick();
        Check(client.remoteProjectiles.ContainsKey(513) && client.pendingProjectiles.Count==0 &&
            client.createCalls==1,"later spawn starved");

        Time.unscaledTime=21;
        // Exercise the resource scan, not an actor hint or a previously cached atlas.
        var platform=new tk2dSpriteCollectionData{spriteCollectionGUID=atlas.spriteCollectionGUID,
            spriteDefinitions=null,platformInst=atlas};
        Resources.collection=new tk2dSpriteCollectionData[]{
            new tk2dSpriteCollectionData{spriteCollectionGUID=atlas.spriteCollectionGUID,spriteDefinitions=null,throwInst=true},
            platform,
            new tk2dSpriteCollectionData{spriteCollectionGUID=atlas.spriteCollectionGUID,forceNullInst=true}};
        Projectile prefab=client.modifier.BaseProjectile;
        client.modifier.BaseProjectile=null;
        client.Receive(packet,514); client.Tick();
        Check(client.pendingProjectiles.ContainsKey(514) && client.createCalls==1,"atlas alone resolved");
        client.modifier.BaseProjectile=prefab;
        client.Tick();
        Check(client.remoteProjectiles.ContainsKey(514) && client.createCalls==2 &&
            client.remoteProjectiles[514].projectile.sprite.Collection==platform,"platform-only fallback resolution");
    }
    static void TestTwoKeyFallback(byte[] packet,tk2dSpriteCollectionData missingA,tk2dSpriteCollectionData validB) {
        var client=new EtgMultiplayerPlugin{IsClient=true,hosting=false};
        var brokenB=new tk2dSpriteCollectionData{spriteCollectionGUID=validB.spriteCollectionGUID,
            spriteDefinitions=null,throwInst=true};
        Resources.collection=new[]{validB,brokenB};
        int scans=Resources.scans;
        byte[] b=(byte[])packet.Clone();
        ProjectileWire.WriteUInt16(b,20,TrapOwnerFamily); // No actor hint for either request.
        byte[] a=(byte[])b.Clone();
        ProjectileWire.WriteUInt32(a,24,CorpseCollectionKey(missingA));
        Time.unscaledTime=22;
        client.Receive(a,1);
        client.Receive(b,2);
        client.Tick();
        Check(client.scratchPendingProjectileIds[0]==1 && Resources.scans==scans+1 &&
            client.pendingProjectiles.ContainsKey(1),"missing A must scan first and stay pending");
        Check(client.pendingProjectiles.Count==1 && client.createCalls==1 && client.remoteProjectiles.ContainsKey(2) &&
            client.remoteProjectiles[2].projectile.sprite.Collection==validB,
            "A's scan clobbered valid B with a throwing same-GUID atlas");
    }
    static void TestTranspiler() {
        var field=typeof(Projectile).GetField("shouldRotate");
        var store=new CodeInstruction(OpCodes.Stfld,field);
        foreach(int count in new[]{0,2}) {
            var bad=new List<CodeInstruction>();
            for(int i=0;i<count;i++) bad.Add(store);
            try { new List<CodeInstruction>(CorpseConversion.Transpiler(bad)); throw new Exception("accepted wrong store count"); }
            catch(InvalidOperationException) {}
            Check(store.opcode==OpCodes.Stfld && store.operand==field,"partial rewrite");
        }
        AccessTools.missing=true;
        try { new List<CodeInstruction>(CorpseConversion.Transpiler(new[]{store})); throw new Exception("accepted missing field"); }
        catch(MissingFieldException) {}
        finally { AccessTools.missing=false; }
        var patched=new List<CodeInstruction>(CorpseConversion.Transpiler(new[]{store}));
        Check(patched.Count==2 && patched[0].opcode==OpCodes.Ldarg_2 && patched[1].opcode==OpCodes.Call &&
            ((MethodInfo)patched[1].operand).Name=="Finish","single store hook");
    }
    void TestHost(Fault failure,bool deferred) {
        fault=failure; clone=null;
        string label=(deferred ? "deferred " : "inline ")+fault;
        var atlas=new tk2dSpriteCollectionData{spriteCollectionGUID=fault==Fault.NoKey ? "" : "death",throwInst=fault==Fault.Atlas};
        var actor=new AIActor();
        actor.healthHaver=new HealthHaver{aiActor=actor};
        var victim=actor.specRigidbody=new SpeculativeRigidbody{aiActor=actor,sprite=new Sprite{Collection=atlas,spriteId=2}};
        enemyStates[17]=new EnemyState{actor=actor};
        if(fault==Fault.NoPrefab)modifier.BaseProjectile=null;
        hostHitBudget=deferred ? 0 : 1;
        var peer=new Peer();
        var packet=new byte[32]; packet[4]=MsgEnemyHit; packet[5]=1;
        WriteCombatUInt16(packet,8,17); WriteCombatUInt16(packet,10,ushort.MaxValue);
        WriteCombatUInt32(packet,12,37); WriteCombatSingle(packet,16,5); WriteCombatUInt32(packet,28,EnemyHitCorpse);
        HandleEnemyHit(packet,null,peer);
        var history=hitHistories[peer];
        if(deferred) {
            HandleEnemyHit(packet,null,peer);
            Check(replies.Count==0 && damageCalls==0 && history.queued.Contains(37) &&
                deferredHostHitCount==1 && clone==null,label+" queued retry");
            DrainHitRecords(1);
        }
        Check(replies.Count==1 && history.seen[37]==37 && history.queued.Count==0 && deferredHostHitCount==0 &&
            history.acknowledgements[37]==replies[0] && BitConverter.ToUInt32(replies[0],8)==37 &&
            BitConverter.ToSingle(replies[0],12)==5 && BitConverter.ToSingle(replies[0],16)==0,label+" applied ACK");
        GameObject first=clone;
        HandleEnemyHit(packet,null,peer);
        Check(replies.Count==2 && replies[1]==replies[0] && damageCalls==1 && appliedHitOrdinal==1 &&
            history.order.Count==1 && clone==first,label+" cached retry");
        if(fault==Fault.None) {
            Check(actor.erased && !victim.enabled && capturedWhileIntact && !clone.destroyed &&
                clone.position==actor.transform.position && clone.shot.shouldRotate && clone.shot.sprite.Collection==atlas &&
                hostProjectiles.Count==1 && hostProjectileIds.ContainsKey(clone.shot),label+" commit");
        } else {
            Check(!actor.erased && !actor.StealthDeath && victim.enabled && victim.sprite.Collection==atlas && victim.sprite.spriteId==2 &&
                hostProjectiles.Count==0 && hostProjectileIds.Count==0 && watchedProjectiles.Count==0,label+" preserved victim");
            bool beforeClone=fault==Fault.Atlas || fault==Fault.NoKey || fault==Fault.Prefab ||
                fault==Fault.NoPrefab || fault==Fault.Instantiate;
            Check(beforeClone ? clone==null : clone!=null && clone.destroyed,label+" clone cleanup");
            if(fault==Fault.Atlas || fault==Fault.Prefab || fault==Fault.Sprite || fault==Fault.Capture ||
                fault==Fault.BeforeWatch || fault==Fault.Instantiate || fault==Fault.Erase)
                Check(error!=null && error.StartsWith("ConvertRemoteCorpse failed:"),label+" contained exception");
        }
        fault=Fault.None;
    }
    public static void Run() {
        TestTranspiler();
        foreach(Fault failure in Enum.GetValues(typeof(Fault))) {
            new EtgMultiplayerPlugin().TestHost(failure,false);
            new EtgMultiplayerPlugin().TestHost(failure,true);
        }
        EtgMultiplayerPlugin x = Instance;
        var m = new KilledEnemiesBecomeProjectileModifier { CompletelyBecomeProjectile=true };
        var atlas = new tk2dSpriteCollectionData { spriteCollectionGUID="enemy-death" };
        var wrong = new tk2dSpriteCollectionData { spriteCollectionGUID="placeholder" };
        var victim = new SpeculativeRigidbody { aiActor=new AIActor(), sprite=new Sprite { Collection=atlas,spriteId=2 } };
        var shot = new Projectile { sprite=victim.sprite };
        Check(CorpseConversion.Prefix(m,victim,true),"host native conversion");
        CorpseConversion.Finish(shot,true,victim); CorpseConversion.Finish(shot,true,victim);
        Check(shot.Owner==null && shot.Shooter==null && shot.shouldRotate && x.packets.Count==1,"ownerless capture");
        uint id=x.hostProjectileIds[shot];
        Check(id!=0 && x.hostProjectiles.Count==1 && x.hostProjectiles[id].projectile==shot &&
            x.watchedProjectiles.Contains(shot) && shot.OnDestruction!=null,"real host registration");
        byte[] r=x.packets[0];
        Check(r.Length==16+52 && r[4]==0x30 && r[6]==1 && BitConverter.ToUInt32(r,16)==id,"snapshot envelope");
        var client=new EtgMultiplayerPlugin{IsClient=true,hosting=false};
        var state=client.Receive(r,id);
        Check(state.kind==CorpseProjectileKind && state.owner==17 && state.spriteId==2 && r[23]==2,"descriptor");
        Check(BitConverter.ToSingle(r,28)==12 && BitConverter.ToSingle(r,36)==-4 && BitConverter.ToSingle(r,44)==5.5f,"motion/damage");
        Resources.collection=new tk2dSpriteCollectionData[]{wrong,atlas};
        client.Tick();
        Check(client.remoteProjectiles[id].projectile.sprite.Collection==atlas,"dead victim alternate atlas");
        TestFrames(state,atlas,wrong);
        var destroy=shot.OnDestruction;
        destroy(shot); destroy(shot); OnWatchedProjectileDestroying(shot);
        Check(x.packets.Count==2 && shot.OnDestruction==null && x.watchedProjectiles.Count==0 &&
            x.hostProjectileIds.Count==0 && x.hostProjectiles.Count==0,"exactly one retirement");
        byte[] remove=x.packets[1];
        Check(remove.Length==12 && remove[4]==0x31 && remove[6]==1 && remove[7]==0 &&
            BitConverter.ToUInt32(remove,8)==id,"0x31 identity");
        client.HandleProjectileRemove(remove); client.HandleProjectileRemove(remove);
        Check(client.remoteProjectiles.Count==0 && client.remoteProjectileIds.Count==0 &&
            client.removedProjectileIds.Contains(id) && client.watchedProjectiles.Count==0,"client retirement");
        TestPending(r,atlas,wrong);
        TestTwoKeyFallback(r,wrong,atlas);
        x.IsClient=true; x.hosting=false;
        Check(!CorpseConversion.Prefix(m,victim,true),"client duplicated native conversion");
        x.PublishHit(x.ReserveHit(1,false)); byte[] ack=new byte[24]; ack[8]=1;
        for(int i=0;i<2;i++) {
            x.currentHitAck=x.CaptureHitAck(BitConverter.ToUInt32(ack,8));
            x.HandleEnemyHitAck(ack);
        }
        Check(x.packets.Count==2 && x.pendingEnemyHits.Count==0,"duplicate ACK");
        m.CompletelyBecomeProjectile=false;
        Check(CorpseConversion.Prefix(m,victim,true),"Pinball suppressed");
        m.CompletelyBecomeProjectile=true; victim.sprite=null;
        Check(CorpseConversion.Prefix(m,victim,true),"sprite-less Pinball fallback suppressed");
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output 'PASS WC-G2 539 (offline): transpiler guards, host commit/rollback, inline/deferred ACK retries, platform and two-key fallback, registration, 0x30/0x31 retirement, atlas deadline/cap/fairness, pre-write validation, Pinball.'
