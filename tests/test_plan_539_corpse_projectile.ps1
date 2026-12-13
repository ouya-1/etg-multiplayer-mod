# Offline: compile production capture, codec, replica atlas lookup and destruction
# callbacks in memory. Unity objects, the transport and unrelated subsystems are stubs.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Read-Repo($name) { [IO.File]::ReadAllText((Join-Path $root $name)) }
$c = Read-Repo 'src/EtgMultiplayerCombat.cs'
$p = Read-Repo 'src/EtgMultiplayerProjectiles.cs'
$w = Read-Repo 'src/EtgMultiplayerProjectileWire.cs'
$n = Read-Repo 'decompiled/KilledEnemiesBecomeProjectileModifier.cs'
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
$d = Read-Repo 'src/EtgMultiplayerProjectileDescriptorWire.cs'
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
    Part $c 'internal static bool Prefix(KilledEnemiesBecomeProjectileModifier' 'internal static IEnumerable<CodeInstruction> Transpiler('
    (Part $c 'internal static void Finish(Projectile shot' 'private static KilledEnemiesBecomeProjectileModifier FullStarModifier(').TrimEnd().TrimEnd('}').TrimEnd()
) -join [Environment]::NewLine
$code = @"
using System;
using System.Collections.Generic;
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
        public bool forceNullInst;
        public tk2dSpriteCollectionData inst { get { return forceNullInst ? null : (platformInst ?? this); } }
    }
    public class Sprite {
        public tk2dSpriteCollectionData Collection;
        public int writes;
        int current;
        public int spriteId {
            get { return current; }
            set { writes++; current=value; }
        }
    }
    public class AIActor { public Sprite sprite; }
    public class SpeculativeRigidbody { public AIActor aiActor; public Sprite sprite; }
    public class Projectile {
        public object Owner, Shooter, gameObject;
        public Sprite sprite;
        public bool shouldRotate,IsReflectedBySword;
        public int LastReflectedSlashId;
        public Action<Projectile> OnDestruction;
    }
    public class KilledEnemiesBecomeProjectileModifier { public bool CompletelyBecomeProjectile; public Projectile BaseProjectile; }
    class EnemyState { public AIActor actor; }
    class Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;} }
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
        public static T[] FindObjectsOfTypeAll<T>() { return (T[])collection; }
    }
    static class Mathf { public static float Repeat(float f,float n) { return f%n; } }
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    bool hosting = true, IsClient, sessionStarted = true;
    bool TryFindEnemyActor(AIActor actor,out int id) { id=17; return true; }
    AIActor ResolveEnemyTemplate(int id) { return null; }
    HashSet<uint> pendingEnemyHits = new HashSet<uint>();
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
    static class UnityEngine { public static class Object { public static void Destroy(object p){throw new Exception();} } }
    static void ForgetFiredShot(Projectile p){}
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
    bool NativeReflectionQuarantined(Projectile p){return false;}
    void EnsureHostProjectileReflection(Projectile p){}
    NetworkProjectile RentHostNetworkProjectile(){return new NetworkProjectile();}
    NetworkProjectile RentClientNetworkProjectile(){return new NetworkProjectile();}
    void ReturnHostNetworkProjectile(NetworkProjectile s){}
    void ReturnClientNetworkProjectile(NetworkProjectile s){}
    void MarkHostProjectileSent(NetworkProjectile s,float t){}
    void CaptureBirthGroupMember(NetworkProjectile s,uint t){throw new Exception("expected single capture");}
    uint SourceMillisNow(){return 1000;}
    bool BroadcastWorldPacket(byte[] p){packets.Add((byte[])p.Clone());return true;}
    void ReadHostProjectile(NetworkProjectile s) {
        s.position=new Vector2(12,23); s.velocity=new Vector2(-4,2); s.scale=new Vector2(1,1);
        s.flags=2; s.damage=5.5f; s.spriteId=(ushort)s.projectile.sprite.spriteId;
    }
    static Clip FindLoop(Projectile p,int id,bool host,out int anchor){throw new Exception("corpse entered loop");}
    KilledEnemiesBecomeProjectileModifier modifier=new KilledEnemiesBecomeProjectileModifier {BaseProjectile=new Projectile()};
    KilledEnemiesBecomeProjectileModifier FullStarModifier(){return modifier;}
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
        Resources.collection=new tk2dSpriteCollectionData[]{atlas};
        Projectile prefab=client.modifier.BaseProjectile;
        client.modifier.BaseProjectile=null;
        client.Receive(packet,514); client.Tick();
        Check(client.pendingProjectiles.ContainsKey(514) && client.createCalls==1,"atlas alone resolved");
        client.modifier.BaseProjectile=prefab;
        client.Tick();
        Check(client.remoteProjectiles.ContainsKey(514) && client.createCalls==2,"late resolution");
    }
    public static void Run() {
        EtgMultiplayerPlugin x = Instance;
        var m = new KilledEnemiesBecomeProjectileModifier { CompletelyBecomeProjectile=true };
        var atlas = new tk2dSpriteCollectionData { spriteCollectionGUID="enemy-death" };
        var wrong = new tk2dSpriteCollectionData { spriteCollectionGUID="placeholder" };
        var victim = new SpeculativeRigidbody { aiActor=new AIActor(), sprite=new Sprite { Collection=atlas,spriteId=2 } };
        var shot = new Projectile { sprite=victim.sprite };
        Check(Prefix(m,victim,true),"host native conversion");
        Finish(shot,true,victim); Finish(shot,true,victim);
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
        x.IsClient=true; x.hosting=false;
        Check(!Prefix(m,victim,true),"client duplicated native conversion");
        x.pendingEnemyHits.Add(1); byte[] ack=new byte[24]; ack[8]=1;
        x.HandleEnemyHitAck(ack); x.HandleEnemyHitAck(ack);
        Check(x.packets.Count==2 && x.pendingEnemyHits.Count==0,"duplicate ACK");
        m.CompletelyBecomeProjectile=false;
        Check(Prefix(m,victim,true),"Pinball suppressed");
        m.CompletelyBecomeProjectile=true; victim.sprite=null;
        Check(Prefix(m,victim,true),"sprite-less Pinball fallback suppressed");
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output 'PASS WC-G2 539 (offline): real registration, 0x30/0x31 retirement, atlas deadline/cap/fairness, pre-write validation, ACK dedup, Pinball.'
