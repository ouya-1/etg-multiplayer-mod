#requires -Version 7.0
# Exercise the actual product members; only native Unity objects, clock and transport are stand-ins.
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $project 'src'
. (Join-Path $PSScriptRoot '../../support/steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture '' 'etgm-r2-shots-'
try {
    $members = @{
        'EtgMultiplayerPlayerShots.cs' = @(
            'PlayerShotKey','UncapPlayerShotRange','ApplyPlayerShotRange','ShortPlayerShotRange',
            'playerShotRangeOverrides','PlayerShotCreated','playerShotRangeUncapped',
            'CasingHands','RemoteCasingVolleyWindow','RemoteCasingVolleyRadiusSqr','lastCasingTime','lastCasingPosition',
            'RemoteCasingTrigger','casingTriggers','CaptureCasingTrigger','CasingTriggerCurrent','SpawnRemoteFireCasing',
            'RemoteCasingRoutine','RemoteCasingWorldPosition','TakeRemoteCasingLog','RemoteCasingLogLimit','RemoteCasingLogSeconds',
            'remoteCasingLogs','remoteCasingLogAt','remoteCasingVolleys','remoteCasingMountFallbacks','remoteCasingsSpawned',
            'TakeShotDropLog','shotDropLogAt','shotDropLogSuppressed')
        'EtgMultiplayerProjectiles.cs' = @('ReplicaRangeOverride','projectilesState','ExtendReplicaRange',
            'RestoreProjectileRange','NetworkProjectilePoolBoundary')
        'EtgMultiplayerWeapons.cs' = @('weaponsState','WeaponDescriptorKindGun','FlagFireCaptured','FlagFinalPool','FlagCriticalPool')
        'EtgMultiplayerPlayerMeshes.cs' = @('WeaponOwnerForSlot','RemoteSecondarySample','RemoteWeaponDescriptor',
            'WeaponDescriptorOriginCurrent','DescriptorFor')
        'EtgMultiplayerBigShotgun.cs' = @('PlayerShotOwnerLease','playerShotOwners','playerShotLifetime','ShotLeasePort',
            'PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent')
        'EtgMultiplayerBigShotgunPresentation.cs' = @(
            'RemoteBigShotgunVisual','remoteBigShotgunCopies','retiredRemoteBigShotgunVisuals','bigShotgunInvalidSpriteId',
            'LocalBigShotgunVisual','localBigShotgunVisuals','retiredLocalBigShotgunVisuals','bigShotgunVisualSends',
            'BigShotgunSilenceSeconds','BigShotgunTombstoneLimit','bigShotgunTombstones','bigShotgunTombstoneOrder',
            'ExpireRemoteBigShotgunCopies','RetireBigShotgunCopy','ApplyBigShotgunVisual','DestroyBigShotgunVisual',
            'ClearBigShotgunPresentation')
    }
    $slice = Join-Path $run.Scratch 'PluginMembers.cs'
    $null = & (Join-Path $project 'tools/extract_product_members.ps1') -Source $src -Out $slice -Members $members -Usings @('System.Collections','System.Reflection')
    function Read-Types([string]$File, [string[]]$Names) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $File)))
        foreach ($name in $Names) {
            $types = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
            if ($types.Count -ne 1) { throw "Missing or ambiguous type: $name" }
            $types[0].ToFullString()
        }
    }
    function Project-Type([string]$file, [string]$type, [string[]]$names) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $file)))
        $owner = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type
        })
        if ($owner.Count -ne 1) { throw "Expected one type: $type" }
        [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax[]]$selected = foreach ($name in $names) {
            $hits = @($owner[0].Members | Where-Object {
                $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            })
            if ($hits.Count -ne 1) { throw "Expected one member: $type.$name" }
            $hits[0]
        }
        $owner[0].WithMembers([Microsoft.CodeAnalysis.SyntaxList[Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]]::new($selected)).ToString()
    }
    $weapons = 'Gameplay/ItemsAndOther/Weapons/'
    $types = @(
        'using System; using System.Collections.Generic; using System.Runtime.InteropServices; namespace EtgMultiplayer {'
        'using Lease = EtgMultiplayerPlugin.PlayerShotOwnerLease; using Peer = EtgMultiplayerPlugin.Peer; using Port = EtgMultiplayerPlugin.PlayerShotLeasePort;'
        'using Projectile = EtgMultiplayerPlugin.Projectile;'
        Project-Type ($weapons+'EtgMultiplayerWeaponsState.cs') EtgMultiplayerWeaponsState @('remoteGunVisuals',
            'remoteSecondaryGunVisuals','remoteGunDescriptors','remoteSecondarySamples')
        Project-Type 'Gameplay/Combat/EtgMultiplayerProjectilesState.cs' EtgMultiplayerProjectilesState @('replicaRangeOverrides')
        Project-Type ($weapons+'EtgMultiplayerPlayerShotLease.cs') PlayerShotLeasePolicy @('PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent')
        'public partial class EtgMultiplayerPlugin {'
        Project-Type ($weapons+'EtgMultiplayerBigShotgun.cs') PlayerShotLeasePort @('p','PlayerShotLeasePort','Started',
            'Session','Epoch','Lifetime','Client','Host','Floor','Slot','Blocked','PeerAt','Find')
        '}'
        Read-Types 'Networking/EtgMultiplayerBigShotgunWire.cs' @('BigShotgunFrame')
        Read-Types 'Presentation/EtgMultiplayerCompatProjectileImpactVfx.cs' @('CompatProjectileImpactVfxKind',
            'CompatProjectileImpactVfxEvent','CompatProjectileImpactVfxRules','CompatProjectileImpactVfxWire',
            'CompatProjectileImpactVfxSenderState','CompatProjectileImpactVfxReceiverState')
        '}'
    )
    $product = Join-Path $run.Scratch 'ProductTypes.cs'
    [IO.File]::WriteAllLines($product, [string[]]$types)
    $fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    static class Time { public static float unscaledTime; }
    class WaitForSeconds { public WaitForSeconds(float delay) { } }
    class Object
    {
        public bool destroyed;
        public static void Destroy(Object o) { o.destroyed = true; }
    }
    struct Vector2
    {
        public float x, y;
        public static Vector2 zero;
        public float sqrMagnitude { get { return x*x + y*y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2 { x=a.x-b.x, y=a.y-b.y }; }
        public static implicit operator Vector2(Vector3 a) { return new Vector2 { x=a.x, y=a.y }; }
    }
    struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero;
        public Vector3(float a, float b, float c) { x=a; y=b; z=c; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
    }
    struct Quaternion
    {
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); }
        public static Vector3 operator *(Quaternion q, Vector3 v) { return v; }
    }
    class Transform
    {
        public Transform parent;
        public GameObject gameObject;
        public Vector3 position, localScale, localPosition;
        public Quaternion rotation;
        public Transform Find(string s) { return null; }
        public Vector3 InverseTransformPoint(Vector3 p) { return p; }
    }
    class GameObject : UnityEngine.Object
    {
        public Transform transform = new Transform();
        public int layer;
        public GameObject(string s) { transform.gameObject = this; }
        public T AddComponent<T>() where T : new() { return new T(); }
    }
    class Material : UnityEngine.Object { public void SetTexture(string name, object value) { } }
}

namespace EtgMultiplayer
{
    static class WireProtocol { public const uint Magic = 1; }
    public partial class EtgMultiplayerPlugin
    {
        static int checks;
        static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
        static EtgMultiplayerPlugin Instance;
        const int MaxPeers = 3;
        const ushort NoRemoteGun = ushort.MaxValue;
        bool sessionStarted = true, IsClient, ClientRecoveryBlocked, verboseLogs;
        uint sessionEpoch = 1;
        Guid wireSessionId = Guid.NewGuid();
        internal struct PeerHandle { }
        PeerHandle manualPeer;
        int mySlot, myFloor, hostFloorCounter = 1, spawningRemoteProjectileReplica;
        internal class Peer
        {
            public int assignedSlot = 1;
            public uint originBinding = 3;
            public bool recoveryRequired, transportRecoveryPending;
            public ushort remoteGunId = 7, remoteOperationId = 10;
            public Vector2 remoteGunOffset;
        }
        Peer peer = new Peer();
        Peer PlayerShotPeer(int slot) { return peer; }
        readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        PlayerShotOwnerLease NewLease()
        {
            return playerShotOwners[1] = new PlayerShotOwnerLease { owner=peer, slot=1, floor=hostFloorCounter,
                binding=peer.originBinding, lifetime=playerShotLifetime, epoch=sessionEpoch, session=wireSessionId };
        }
        public class GameActor { }
        class PlayerController : GameActor { }
        public class Curve { public float Evaluate(float time) { return 1f; } }
        public class ProjectileData { public float range, damping; public bool UsesCustomAccelerationCurve; public Curve AccelerationCurve; }
        class RobotechProjectile : Projectile { }
        class BeamController { }
        class SpawnProjModifier { public bool spawnProjecitlesOnDieInAir = false; }
        public class Projectile
        {
            public enum ProjectileDestroyMode { Destroy }
            public ProjectileDestroyMode DestroyMode;
            public bool enabled = true, ManualControl, IsBulletScript;
            public object OverrideMotionModule, PreMoveModifiers, ModifyVelocity;
            public T GetComponent<T>() where T : class { return null; }
            public GameActor Owner = new PlayerController();
            public bool SkipDistanceElapsedCheck;
            public ProjectileData baseData = new ProjectileData();
            public void OnSpawned() { }
            public void OnDespawned() { }
        }
        static bool IsShadowProjectile(Projectile shot) { return false; }
        static bool IsShadowPlayer(GameActor owner) { return false; }
        static void NetworkProjectileReused(Projectile shot) { }
        void ConfirmDirectShadowShot(Projectile shot) { }
        void CaptureLocalPlayerShot(Projectile shot) { }
        void LogBoth(string message) { }

        void Ranges()
        {
            Projectile p = new Projectile();
            var spawn = typeof(Projectile).GetMethod("OnSpawned");
            var despawn = typeof(Projectile).GetMethod("OnDespawned");
            for (int i=0; i<500; i++)
            {
                bool nativeSkip = i%3 == 0;
                float nativeRange = i + 0.25f;
                p.SkipDistanceElapsedCheck = nativeSkip;
                p.baseData.range = nativeRange;
                NetworkProjectilePoolBoundary(p, spawn);
                PlayerShotCreated(p);
                Check(p.SkipDistanceElapsedCheck == (nativeSkip || nativeRange > 8.4375f), "native short range");
                UncapPlayerShotRange(p);
                Check(p.SkipDistanceElapsedCheck && p.baseData.range == nativeRange, "flag only");
                NetworkProjectilePoolBoundary(p, despawn);
                Check(p.SkipDistanceElapsedCheck == nativeSkip && p.baseData.range == nativeRange, "player return");

                NetworkProjectilePoolBoundary(p, spawn);
                ExtendReplicaRange(p);
                ExtendReplicaRange(p);
                spawningRemoteProjectileReplica++;
                NetworkProjectilePoolBoundary(p, spawn);
                spawningRemoteProjectileReplica--;
                Check(p.baseData.range == 10000f && p.SkipDistanceElapsedCheck == nativeSkip, "deferred init");
                if (i%2 == 0) RestoreProjectileRange(p);
                NetworkProjectilePoolBoundary(p, despawn);
                Check(p.baseData.range == nativeRange && p.SkipDistanceElapsedCheck == nativeSkip, "replica return");
                Check(playerShotRangeOverrides.Count == 0 && projectilesState.replicaRangeOverrides.Count == 0, "pool drain");
            }
            var data = p.baseData;
            ExtendReplicaRange(p);
            p.baseData = new ProjectileData { range=42f };
            NetworkProjectilePoolBoundary(p, spawn);
            Check(data.range == 499.25f && p.baseData.range == 42f, "restore original data only");
            Console.WriteLine("PASS range cycles=500 player+replica nativeFlags=preserved");
        }

        class PlayerShotProductionTarget { public Peer peer; }
        class BigShotgunVisualSend { public bool Local; public PlayerShotOwnerLease Owner; }
        class tk2dSpriteCollectionData { public int[] spriteDefinitions = new int[2]; }
        class Renderer { public Material material = new Material(), sharedMaterial; }
        class tk2dSprite
        {
            public GameObject gameObject = new GameObject("sprite");
            public Transform transform = new Transform();
            public Renderer renderer = new Renderer();
            public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
            public int spriteId;
            public float HeightOffGround;
            public bool automaticallyManagesDepth;
            public void SetSprite(int id) { spriteId=id; }
            public void SetSprite(tk2dSpriteCollectionData data, int id) { Collection=data; spriteId=id; }
        }
        class AIActor { public tk2dSprite sprite = new tk2dSprite(); public object optionalPalette = new object(); }
        static class EnemyDatabase { public static AIActor GetOrLoadByGuid(string key) { return new AIActor(); } }

        void Copies()
        {
            Time.unscaledTime = 10f;
            var owner = NewLease();
            var origin = new PlayerShotProductionTarget { peer=peer };
            var frame = new BigShotgunFrame { Slot=1, Floor=1, Id=1, Sequence=1 };
            ulong key = PlayerShotKey(1,1);
            Check(ApplyBigShotgunVisual(frame,owner,origin), "birth");
            var copy = remoteBigShotgunCopies[key];
            var root = copy.Root;
            var palette = copy.Palette;
            bigShotgunVisualSends[key] = new BigShotgunVisualSend { Owner=owner };
            Time.unscaledTime = 10.5f;
            frame.Sequence = 3;
            Check(ApplyBigShotgunVisual(frame,owner,origin), "refresh");
            Time.unscaledTime = 11.25f;
            frame.Sequence = 2;
            Check(!ApplyBigShotgunVisual(frame,owner,origin), "no refresh from old packet");
            ExpireRemoteBigShotgunCopies(Time.unscaledTime);
            Check(!root.destroyed && remoteBigShotgunCopies.Count == 1, "exact boundary");
            Time.unscaledTime += 0.01f;
            ExpireRemoteBigShotgunCopies(Time.unscaledTime);
            Check(PlayerShotOwnerCurrent(owner) && root.destroyed && palette.destroyed
                && remoteBigShotgunCopies.Count == 0 && bigShotgunVisualSends.Count == 0, "silent cleanup");
            frame.Sequence = 4;
            Check(!ApplyBigShotgunVisual(frame,owner,origin), "no late revival");
            owner = NewLease();
            Check(ApplyBigShotgunVisual(frame,owner,origin), "slot reused by fresh lease");
            Time.unscaledTime += 1f;
            frame.Sequence++;
            Check(!ApplyBigShotgunVisual(frame,owner,origin) && remoteBigShotgunCopies.Count == 0, "arrival before tick");
            frame.Id = 2;
            Check(ApplyBigShotgunVisual(frame,owner,origin), "next copy");
            origin = new PlayerShotProductionTarget { peer=new Peer() };
            frame.Sequence++;
            Check(ApplyBigShotgunVisual(frame,owner,origin), "route replacement");
            frame.Sequence++;
            frame.End = true;
            Check(ApplyBigShotgunVisual(frame,owner,origin), "end on replacement route");
            Check(!ApplyBigShotgunVisual(frame,owner,origin), "duplicate end");
            for (uint id=3; id<=1026; id++)
            {
                frame.Id = id;
                Check(ApplyBigShotgunVisual(frame,owner,origin), "end before birth");
                Check(bigShotgunTombstones.Count <= 512 && bigShotgunTombstoneOrder.Count <= 512, "bounded tombstones");
            }
            frame.End = false;
            frame.Sequence--;
            Check(!ApplyBigShotgunVisual(frame,owner,origin), "end rejects earlier pose");
            Check(remoteBigShotgunCopies.Count == 0 && bigShotgunTombstones.Count == 512, "only tombstones retained");
            ClearBigShotgunPresentation();
            Check(bigShotgunTombstones.Count == 0 && bigShotgunTombstoneOrder.Count == 0, "session reset");
            Console.WriteLine("PASS Big Shotgun silence>0.75s late=ignored tombstones=512");
        }

        static T Field<T>(object target, string name)
        {
            return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }
        static void CheckRings(IDictionary sent, int?[] sendSlots, IDictionary received, ulong[] receiveSlots)
        {
            Check(sent.Count <= 512 && received.Count <= 512, "dedup cap");
            var sendKeys = new HashSet<int>();
            var receiveKeys = new HashSet<ulong>();
            foreach (int? id in sendSlots)
                if (id.HasValue) Check(sendKeys.Add(id.Value) && sent.Contains(id.Value), "sender slot");
            foreach (ulong key in receiveSlots)
                if (key != 0UL) Check(receiveKeys.Add(key) && received.Contains(key), "receiver slot");
            Check(sendKeys.Count == sent.Count && receiveKeys.Count == received.Count, "orphaned key");
        }
        static void Impacts()
        {
            var sender = new CompatProjectileImpactVfxSenderState();
            var receiver = new CompatProjectileImpactVfxReceiverState();
            var sent = Field<IDictionary>(sender,"tracked");
            var received = Field<IDictionary>(receiver,"seenMasks");
            var sendSlots = Field<int?[]>(sender,"ringKeys");
            var receiveSlots = Field<ulong[]>(receiver,"ringKeys");
            Check(sendSlots.Length == 512 && receiveSlots.Length == 512,"ring capacities");
            for (int i=0; i<2000; i++)
            {
                int id = -i;
                uint key, sequence;
                Check(sender.TryRecord(id,1,0,out key,out sequence), "first impact");
                var ev = new CompatProjectileImpactVfxEvent {
                    Slot=(byte)(i%3), Kind=1, Sequence=sequence, ProjectileEventKey=key
                };
                Check(receiver.TryAccept(3,1,ref ev), "receive impact");
                CheckRings(sent,sendSlots,received,receiveSlots);
                Check(!sender.TryRecord(id,1,0,out key,out sequence) && !receiver.TryAccept(3,1,ref ev), "duplicate");
                if (i%11 == 0)
                {
                    sender.ForgetProjectile(id);
                    Check(!sent.Contains(id), "exact forget");
                    CheckRings(sent,sendSlots,received,receiveSlots);
                    Check(sender.TryRecord(id,1,0,out key,out sequence) && key != ev.ProjectileEventKey, "id reused");
                    CheckRings(sent,sendSlots,received,receiveSlots);
                }
                if (i > 100 && i%7 == 0)
                {
                    sender.ForgetProjectile(id + 100);
                    CheckRings(sent,sendSlots,received,receiveSlots);
                }
                if (i%317 == 316)
                {
                    receiver.ClearSlot(i%3);
                    CheckRings(sent,sendSlots,received,receiveSlots);
                    foreach (ulong live in received.Keys) Check((int)(live >> 32) != i%3, "cleared slot");
                }
            }
            sender.Clear();
            receiver.Clear();
            CheckRings(sent,sendSlots,received,receiveSlots);
            Check(sender.TrackedCount == 0 && receiver.TrackedKeyCount == 0, "dedup reset");
            Console.WriteLine("PASS impact iterations=2000 sender+receiver cap=512 orphans=0");
        }

        internal struct RemoteGunVisual { public GameObject go; public ushort gunId; }
        class PlayerShot { public PlayerShotOwnerLease ownerLease; public Frame frame = new Frame(); }
        class Frame { public int owner=1; public ushort template; public Vector3 position; public float angle; }
        class Gun
        {
            public GameObject shellCasing = new GameObject("shell");
            public int shellsToLaunchOnFire=1, shellCasingOnFireFrameDelay=2;
            public string shootAnimation;
            public Transform transform = new Transform(), barrelOffset;
        }
        class Map { public Gun ShadowGun(ushort id) { return new Gun(); } }
        static class PickupObjectDatabase { public static object GetById(ushort id) { return null; } }
        Map pickupWireMap = new Map();
        ushort FromWireGunId(ushort gun) { return gun; }
        float RemoteGunClipFps(Gun gun, string clip, out bool fallback) { fallback=false; return 15f; }
        Dictionary<int,GameObject> ghosts = new Dictionary<int,GameObject>();
        Queue<IEnumerator> waiting = new Queue<IEnumerator>();
        float lastMount;
        void StartCoroutine(IEnumerator routine)
        {
            Check(routine.MoveNext() && routine.Current is WaitForSeconds, "scheduled wait");
            waiting.Enqueue(routine);
        }
        void SpawnRemoteShellCasing(GameObject prefab, Vector3 position, float angle)
        {
            lastMount = position.x;
            remoteCasingsSpawned++;
        }
        void Resume(bool shouldSpawn)
        {
            long before = remoteCasingsSpawned;
            Check(!waiting.Dequeue().MoveNext(), "delay complete");
            Check(remoteCasingsSpawned == before + (shouldSpawn ? 1 : 0), "delayed casing generation");
        }
        void Casings()
        {
            Time.unscaledTime = 20f;
            var shot = new PlayerShot { ownerLease=NewLease() };
            var primary = new GameObject("main");
            var second = new GameObject("second");
            primary.transform.position = new Vector3(1,0,0);
            second.transform.position = new Vector3(2,0,0);
            weaponsState.remoteGunVisuals[1] = new RemoteGunVisual { gunId=7, go=primary };
            weaponsState.remoteSecondaryGunVisuals[1] = new RemoteGunVisual { gunId=8, go=second };
            var body = remotePlayers[1] = new Peer { originBinding=peer.originBinding };
            var descriptor = weaponsState.remoteGunDescriptors[1] = new RemoteWeaponDescriptor {
                present=true, kind=WeaponDescriptorKindGun, owner=body, originBinding=body.originBinding,
                wireSession=wireSessionId, epoch=sessionEpoch, floor=hostFloorCounter,
                equipmentRevision=1, gunId=7, secondaryFlags=1, secondaryGunId=8 };
            weaponsState.remoteSecondarySamples[1] = new RemoteSecondarySample {
                present=true, operationId=4, owner=body, binding=body.originBinding, wire=wireSessionId,
                epoch=sessionEpoch, floor=hostFloorCounter, versioned=true, equipmentRevision=1, gunId=8 };
            shot.frame.template = 7;
            SpawnRemoteFireCasing(shot);
            SpawnRemoteFireCasing(shot);
            Check(waiting.Count == 1, "volley grouped");
            shot.frame.template = 8;
            SpawnRemoteFireCasing(shot);
            Time.unscaledTime += 0.1f;
            shot.frame.template = 7;
            SpawnRemoteFireCasing(shot);
            Resume(false); // newer trigger in the same hand
            Resume(true);
            Check(lastMount == 2f, "independent second hand");
            Resume(true);
            Check(lastMount == 1f, "newest primary");
            for (int i=0; i<7; i++)
            {
                Time.unscaledTime += 0.1f;
                shot.ownerLease = NewLease();
                body.remoteGunId=7;
                SpawnRemoteFireCasing(shot);
                switch (i)
                {
                    case 0: body.remoteOperationId++; break;
                    case 1: body.remoteGunId=9; break;
                    case 2: descriptor.equipmentRevision++; break;
                    case 3: weaponsState.remoteGunVisuals[1] = new RemoteGunVisual { gunId=7, go=new GameObject("replacement") }; break;
                    case 4: NewLease(); break;
                    case 5: remotePlayers[1]=new Peer {remoteOperationId=body.remoteOperationId}; break;
                    case 6: hostFloorCounter++; break;
                }
                Resume(false);
                remotePlayers[1]=body;
            }
            Time.unscaledTime += 0.1f;
            shot.ownerLease = NewLease();
            weaponsState.remoteGunVisuals.Remove(1);
            ghosts[1] = new GameObject("fallback");
            SpawnRemoteFireCasing(shot);
            ghosts[1] = new GameObject("new body");
            Resume(false);
            Check(!TakeRemoteCasingLog() && !TakeShotDropLog(), "quiet mode");
            verboseLogs = true;
            Check(TakeRemoteCasingLog() && TakeShotDropLog(), "verbose permits first line");
            Check(!TakeRemoteCasingLog() && !TakeShotDropLog(), "throttle");
            Console.WriteLine("PASS casings generation/operation/hand/equipment/mount/owner/floor guards");
        }
        public static int Main()
        {
            try
            {
                Instance = new EtgMultiplayerPlugin();
                Instance.Ranges();
                Instance.Copies();
                Impacts();
                Instance.Casings();
                Console.WriteLine("R2_WEAPONS_SHOTS_SYNC_STRESS checks={0} failures=0 native=false",checks);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
'@
    $probe = Join-Path $run.Scratch 'Stress.cs'
    $exe = Join-Path $run.Scratch 'Stress.exe'
    [IO.File]::WriteAllText($probe, $fixture)
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    $arguments = @('/nologo','/noconfig','/langversion:5','/optimize+','/utf8output','/codepage:65001',
        '/nowarn:0649,0414,0169',"/r:$framework\System.dll","/r:$framework\System.Core.dll",
        "/out:$exe",$slice,$product,$probe)
    & $compiler @arguments
    if ($LASTEXITCODE) { throw "Stress compile failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "Stress test failed: $LASTEXITCODE" }
} finally {
    Remove-OfflineFixtureScratch $run
    [IO.Directory]::Delete($run.Output, $false)
}
