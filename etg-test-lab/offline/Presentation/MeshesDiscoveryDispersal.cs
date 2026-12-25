using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    struct Vector2 { public float x, y; }
    struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 back { get { return new Vector3(0, 0, -1); } }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x+right.x,left.y+right.y,left.z+right.z); }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x*scale,value.y*scale,value.z*scale); }
        public static Vector3 Lerp(Vector3 left, Vector3 right, float phase) { return left*(1-phase)+right*phase; }
    }
    struct Color32 { public Color32(byte red, byte green, byte blue, byte alpha) { } }
    struct Color { public float r, g, b, a; }
    static class Time { public static float unscaledTime; }
    static class Mathf
    {
        public const float PI = (float)Math.PI;
        public static int Clamp(int value, int min, int max) { return Math.Min(max, Math.Max(min,value)); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float PerlinNoise(float horizontal, float vertical) { return 0; }
        public static float Cos(float angle) { return (float)Math.Cos(angle); }
        public static float Sin(float angle) { return (float)Math.Sin(angle); }
        public static float Min(float left, float right) { return Math.Min(left,right); }
    }
    static class Random
    {
        public static float Range(float min, float max) { return min; }
        public static Vector3 insideUnitSphere;
    }
    class MeshFilter { }
    class Mesh { }
    class MeshRenderer { public bool enabled = true; }
    class Material { }
    class MaterialPropertyBlock { }
    class GameObject { public bool activeInHierarchy = true; public int childCount; }
    class ParticleSystem
    {
        public struct Value { public float constant; public Color color; }
        public struct MainModule { public Value startSpeed, startSize, startLifetime, startColor; }
        public struct EmitParams { public Vector3 position, velocity; public float startSize, startLifetime; public Color32 startColor; }
        public MainModule main;
        public int count;
        public void Emit(EmitParams value, int amount) { count += amount; }
    }
}

namespace EtgMultiplayer
{
    class GameOptions
    {
        public enum GenericHighMedLowOption { VERY_LOW, LOW, MEDIUM, HIGH }
        public GenericHighMedLowOption ShaderQuality = GenericHighMedLowOption.HIGH;
    }
    class PlayerController { }
    class GameManager
    {
        public static readonly GameManager Instance = new GameManager();
        public static readonly GameOptions Options = new GameOptions();
        public static bool HasInstance = true;
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class SpeculativeRigidbody { }
    class tk2dSpriteDefinition
    {
        public Material material = new Material();
        public Vector2[] uvs = { new Vector2(), new Vector2 { x=.25f, y=1 } };
    }
    class tk2dSpriteCollectionData { public tk2dSpriteDefinition[] spriteDefinitions = { new tk2dSpriteDefinition() }; }
    class tk2dBaseSprite
    {
        public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
        public GameObject gameObject = new GameObject();
        public MeshRenderer renderer = new MeshRenderer();
        public T GetComponent<T>() where T:class { return null; }
    }
    class tk2dTiledSprite : tk2dBaseSprite { }
    class BeamController
    {
        public Projectile projectile;
        public PlayerController Owner;
        public bool UsesDispersalParticles;
        public GameObject DispersalParticleSystemPrefab;
        public float DispersalDensity, DispersalMinCoherency, DispersalMaxCoherency;
    }
    class BasicBeamController : BeamController { }
    class RaidenBeamController : BeamController { }
    class ReverseBeamController : BeamController { public bool OnlyParticlesOnDestruction; }
    class TrailController : BeamController { public T GetComponent<T>() where T:class { return null; } }
    class HammerOfDawnController { }
    class GameActorBleedEffect { public Projectile vfxExplosion; }
    class Projectile
    {
        public static int beamQueries, bindingQueries;
        public GameObject gameObject = new GameObject();
        public GameObject transform { get { return gameObject; } }
        public PlayerController Owner = GameManager.Instance.PrimaryPlayer;
        public BeamController beam;
        public bool shadow, shadowDraw, AppliesBleed;
        public GameActorBleedEffect bleedEffect;
        public tk2dBaseSprite sprite = new tk2dTiledSprite();
        public tk2dBaseSprite child;
        public T GetComponent<T>() where T:class
        {
            if (typeof(T)==typeof(BeamController)) beamQueries++;
            else bindingQueries++;
            return beam as T ?? sprite as T;
        }
        public T GetComponentInChildren<T>(bool inactive) where T:class { return sprite as T; }
        public void GetComponentsInChildren<T>(bool inactive, List<T> results) where T:class
        {
            results.Clear();
            results.Add(sprite as T);
            if (child!=null) results.Add(child as T);
        }
    }
    class ProjectileList : List<Projectile>, IList<Projectile>
    {
        public int reads;
        Projectile IList<Projectile>.this[int index] { get { reads++; return base[index]; } set { base[index]=value; } }
    }
    static class StaticReferenceManager { public static readonly ProjectileList AllProjectiles = new ProjectileList(); }
    class Gun
    {
        public Gun Volley;
        public ProjectileModule DefaultModule = new ProjectileModule();
        public List<ProjectileModule> projectiles;
        public T[] GetComponents<T>() { return Array.Empty<T>(); }
        public void GetComponents<T>(List<T> output) { output.Clear(); }
    }
    class ProjectileModule
    {
        public List<Projectile> projectiles = new List<Projectile>();
        public class ChargeProjectile { public Projectile Projectile; }
        public List<ChargeProjectile> chargeProjectiles;
    }
    class FireSubBeamSynergyProcessor { public Projectile SubBeamProjectile; }
    class PickupObjectDatabase
    {
        public static PickupObjectDatabase Instance = new PickupObjectDatabase();
        public List<Gun> Objects = new List<Gun>();
        public static Gun GetById(int id) { return Instance.Objects[id]; }
        public int FromWirePickupId(ushort id) { return -1; }
    }
    struct CompatBeamVertex { public float X,Y,Z,U,V; }
    struct Header { public byte Flags; public float PosX,PosY,PosZ; public ushort WireGunId,SpriteId; }
    class CompatBeamMeshFrame
    {
        public Header Header = new Header { Flags=1 };
        public CompatBeamVertex[] Vertices = new CompatBeamVertex[4];
        public int VertexCount = 4;
    }
    static class CompatBeamMeshWire { public const byte FlagVisible=1; }
    class CompatBeamMeshReceiver
    {
        public CompatBeamMeshFrame active = new CompatBeamMeshFrame();
        public void CollectActiveFrames(List<CompatBeamMeshFrame> frames) { frames.Add(active); }
    }
    static class GlobalDispersalParticleManager
    {
        public static Dictionary<GameObject,ParticleSystem> PrefabToSystemMap = new Dictionary<GameObject,ParticleSystem>();
        public static ParticleSystem GetSystemForPrefab(GameObject prefab) { return PrefabToSystemMap[prefab]; }
    }

    internal partial class EtgMultiplayerPlugin
    {
        class NetworkProjectile
        {
            public int owner; public byte kind,module,variant; public ushort template; public uint id,sequence;
            public Vector3 position; public Projectile prefab;
        }
        class TrackedLocalBeam
        {
            public BeamController beam; public Projectile projectile; public tk2dBaseSprite bodySprite;
            public NetworkProjectile cachedDesc; public bool isSubBeam, reflected;
        }
        static EtgMultiplayerPlugin Instance;
        static int comparisons;
        static new bool ReferenceEquals(object left, object right)
        {
            if (left is Projectile && right is Projectile) comparisons++;
            return object.ReferenceEquals(left,right);
        }
        bool sessionStarted=true, perfP2Patched;
        int PerfP2MeshForgets, meshQueuedSendBytes, hits;
        float playerMeshTimer;
        PickupObjectDatabase pickupWireMap = PickupObjectDatabase.Instance;
        static bool IsShadowProjectile(Projectile projectile) { return projectile.shadow; }
        static tk2dBaseSprite ResolveBeamMainSprite(BeamController beam) { return beam.projectile.sprite; }
        static tk2dBaseSprite PlayerShotSprite(Projectile projectile) { return projectile.sprite; }
        bool ShadowDrawsPlayerShot(PlayerController player, Projectile projectile) { return projectile.shadowDraw; }
        void InheritDerivedBeamSource(BeamController parent, BeamController child, bool sub) { }
        void ReturnSendQueueBuffers(LocalPlayerMesh local) { local.sendQueue.Clear(); }
        void PerfP2ForgetTrailSprites(Projectile projectile) { throw new Exception("unexpected experimental path"); }
        void CaptureRegisteredPlayerTrail(PlayerTrailSource source, tk2dBaseSprite sprite) { throw new Exception("unexpected trail capture"); }
        void CaptureLocalPlayerMeshInternal(Projectile projectile, tk2dBaseSprite sprite, ref NetworkProjectile description,
            byte part, bool isBeam, bool child, TrackedLocalBeam tracked)
        {
            Check(isBeam == (projectile.beam!=null) && !projectile.shadow && projectile.gameObject.activeInHierarchy, "capture role");
            hits++;
        }
        bool CanCreateEnemyDummies() { return true; }
        GameObject ResolveDefaultElectricDispersalPrefab() { return null; }
        Projectile ResolveProjectilePrefab(NetworkProjectile shot, object owner) { Projectile.bindingQueries++; return shot.prefab; }
        static void Check(bool valid, string message) { if (!valid) throw new InvalidOperationException(message); }
        static Projectile Beam(BeamController controller)
        {
            var shot = new Projectile { beam=controller };
            controller.projectile=shot;
            controller.Owner=shot.Owner;
            return shot;
        }
        void CheckDiscovery()
        {
            Instance=this;
            var all=StaticReferenceManager.AllProjectiles;
            var parent=Beam(new BasicBeamController());
            var reflected=Beam(new BasicBeamController());
            all.Add(parent);
            all.Add(reflected);
            var shadow=Beam(new BasicBeamController());
            shadow.shadow=true;
            all.Add(shadow);
            var reverse=Beam(new ReverseBeamController());
            reverse.shadowDraw=true;
            all.Add(reverse);
            all.Add(new Projectile { shadowDraw=true });
            RegisterLocalBeamImmediate(parent.beam,false);
            OnCreateReflectedBeamPostfix((BasicBeamController)parent.beam,(BasicBeamController)reflected.beam);
            DiscoverLocalPlayerMeshes();
            Check(hits==3 && localBeamRegistry.Count==3 && localBeamRegistry[parent.beam].reflected
                && localBeamRegistry[reflected.beam].reflected && localBeamDiffCheckAt==.5f,"reflected/shadow/overlap");
            reflected.gameObject.activeInHierarchy=false;
            parent.child=new tk2dBaseSprite();
            all.Add(Beam(new BasicBeamController()));
            Time.unscaledTime=.08f;
            DiscoverLocalPlayerMeshes();
            Check(hits==7 && !localBeamRegistry.ContainsKey(reflected.beam) && localBeamDiffCheckAt==.5f,"late child/fire tick/inactive");
            reflected.gameObject.activeInHierarchy=true;
            Time.unscaledTime=.5f;
            DiscoverLocalPlayerMeshes();
            Check(hits==12 && !localBeamRegistry[reflected.beam].reflected && localBeamDiffCheckAt==1,"reuse/diff clock");
            all.Clear();
        }
        sealed class Reissued : Projectile
        {
            public override bool Equals(object other) { return other is Reissued; }
            public override int GetHashCode() { return 42; }
        }
        void CheckReuse()
        {
            var owner=new Reissued();
            var alias=new Reissued();
            var pending=new PlayerTrailSource { projectile=owner };
            var nested=new PlayerTrailSource { projectile=owner };
            var other=new PlayerTrailSource { projectile=alias };
            startingTrails.Add(pending);
            startingTrails.Add(other);
            startingTrails.Add(nested);
            var old=new PlayerTrailSource { projectile=owner,component=new TrailController(),lease=1,shotId=1,
                phase=PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry };
            var unrelated=new PlayerTrailSource { projectile=alias,component=new TrailController(),lease=1,shotId=1,
                phase=PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry };
            localPlayerTrails.Add(old.component,old);
            localPlayerTrails.Add(unrelated.component,unrelated);
            var filter=new MeshFilter();
            var local=new LocalPlayerMesh { projectile=owner,frame=new PlayerMeshFrame() };
            local.frame.shot.id=10;
            localPlayerMeshes.Register(filter,local);
            var otherFilter=new MeshFilter();
            localPlayerMeshes.Register(otherFilter,new LocalPlayerMesh { projectile=alias,frame=new PlayerMeshFrame() });
            ForgetReusedPlayerMeshes(owner);
            Check(pending.closed && nested.closed && !other.closed && startingTrails.Count==1,"nested Start cancellation");
            Check(old.originalEnded && !unrelated.originalEnded && localPlayerMeshes.ContainsKey(otherFilter)
                && !localPlayerMeshes.ContainsKey(filter) && pendingPlayerMeshEnds.Count==1,"same native ID, distinct borrows");
            var current=new PlayerTrailSource { projectile=owner,component=new TrailController(),lease=2,shotId=1,
                phase=PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry };
            localPlayerTrails.Add(current.component,current);
            localPlayerTrails.Remove(old.component);
            Check(!startingTrails.Remove(pending) && !current.originalEnded,"late postfix and old component removal");
            ForgetReusedPlayerMeshes(owner);
            Check(current.originalEnded && pendingPlayerMeshEnds.Count==1,"trail-only retirement and no duplicate End");
            startingTrails.Clear();
            localPlayerTrails.Clear();
            localPlayerMeshes.Reset();
            ForgetReusedPlayerMeshes(alias);
            Check(!other.closed && !unrelated.originalEnded && pendingPlayerMeshEnds.Count==1,"owner indexes survived clear");
        }
        readonly RemoteDispersalParticleEmitter emitter=new RemoteDispersalParticleEmitter();
        readonly CompatBeamMeshReceiver receiver=new CompatBeamMeshReceiver();
        readonly ParticleSystem sparks=new ParticleSystem();
        Projectile PrepareParticles()
        {
            var prefab=Beam(new BasicBeamController { UsesDispersalParticles=true, DispersalParticleSystemPrefab=new GameObject() });
            GlobalDispersalParticleManager.PrefabToSystemMap[prefab.beam.DispersalParticleSystemPrefab]=sparks;
            var gun=new Gun();
            gun.DefaultModule.projectiles.Add(prefab);
            PickupObjectDatabase.Instance.Objects.Clear();
            PickupObjectDatabase.Instance.Objects.Add(gun);
            var frame=new PlayerMeshFrame { vertices=new Vector3[4], vertexCount=4 };
            frame.shot.prefab=prefab;
            scratchTeammateMeshSnapshot.Add(new KeyValuePair<ulong,RemotePlayerMesh>(1,new RemotePlayerMesh { renderer=new MeshRenderer(),frame=frame }));
            return prefab;
        }
        void CheckParticles()
        {
            var prefab=PrepareParticles();
            emitter.Tick(this,receiver);
            Check(sparks.count==16,"standard and generic");
            var replacement=new ParticleSystem();
            prefab.beam.DispersalParticleSystemPrefab=new GameObject();
            GlobalDispersalParticleManager.PrefabToSystemMap[prefab.beam.DispersalParticleSystemPrefab]=replacement;
            emitter.Tick(this,receiver);
            Check(sparks.count==16 && replacement.count==16,"particle rebind");
            prefab.beam.UsesDispersalParticles=false;
            emitter.Tick(this,receiver);
            Check(replacement.count==16,"disabled controller");
            prefab.beam.UsesDispersalParticles=true;
            receiver.active.Vertices[0].U=.7f;
            emitter.Tick(this,receiver);
            Check(replacement.count==24,"UV mismatch");
            receiver.active.Vertices[0].U=0;
            prefab.sprite.Collection.spriteDefinitions[0].material=null;
            emitter.Tick(this,receiver);
            Check(replacement.count==32,"material invalidation");
            emitter.Clear();
            var reset=new ParticleSystem();
            GlobalDispersalParticleManager.PrefabToSystemMap[prefab.beam.DispersalParticleSystemPrefab]=reset;
            emitter.Tick(this,receiver);
            Check(reset.count==8,"clear and rebind");
        }
        void CheckBudget()
        {
            var systems=new ParticleSystem[20];
            for (int index=0;index<systems.Length;index++)
            {
                var prefab=Beam(new BasicBeamController { UsesDispersalParticles=true,DispersalParticleSystemPrefab=new GameObject() });
                systems[index]=new ParticleSystem();
                GlobalDispersalParticleManager.PrefabToSystemMap[prefab.beam.DispersalParticleSystemPrefab]=systems[index];
                var frame=new PlayerMeshFrame { vertices=new Vector3[4],vertexCount=4 };
                frame.shot.prefab=prefab;
                scratchTeammateMeshSnapshot.Add(new KeyValuePair<ulong,RemotePlayerMesh>((ulong)index,
                    new RemotePlayerMesh { renderer=new MeshRenderer(),frame=frame }));
            }
            GameManager.Options.ShaderQuality=GameOptions.GenericHighMedLowOption.LOW;
            emitter.Tick(this,null);
            GameManager.Options.ShaderQuality=GameOptions.GenericHighMedLowOption.MEDIUM;
            emitter.Tick(this,null);
            Check(systems[0].count==2 && systems[15].count==2 && systems[16].count==0,"medium cap");
            emitter.Tick(this,null);
            Check(systems[0].count==4 && systems[15].count==2 && systems[19].count==2,"budget rotation");
            GameManager.Options.ShaderQuality=GameOptions.GenericHighMedLowOption.HIGH;
            emitter.Tick(this,null);
            Check(systems[0].count==7 && systems[19].count==5,"high quality");
        }
        void CheckAtlas()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Check(ResolveGenericBeamProjectileForDispersal(receiver.active)==null,"unready database");
            var prefab=PrepareParticles();
            Check(ResolveGenericBeamProjectileForDispersal(receiver.active)==prefab,"late database");
            var replacement=new tk2dSpriteCollectionData();
            replacement.spriteDefinitions[0].material=null;
            prefab.sprite.Collection=replacement;
            Check(ResolveGenericBeamProjectileForDispersal(receiver.active)==null,"stale atlas binding");
            replacement.spriteDefinitions[0].material=new Material();
            Time.unscaledTime+=1;
            Check(ResolveGenericBeamAtlas(0,0,receiver.active).SourceMaterial==replacement.spriteDefinitions[0].material,"miss retry");
            receiver.active.Vertices[0].U=.8f;
            Check(ResolveGenericBeamProjectileForDispersal(receiver.active)==null,"negative atlas");
            genericBeamAtlasCache.Clear();
            replacement.spriteDefinitions[0].uvs[1].x=1;
            Check(ResolveGenericBeamProjectileForDispersal(receiver.active)==prefab,"negative survived clear");
        }
        public static void Verify(string label)
        {
            new EtgMultiplayerPlugin().CheckDiscovery();
            new EtgMultiplayerPlugin().CheckReuse();
            new EtgMultiplayerPlugin().CheckParticles();
            new EtgMultiplayerPlugin().CheckBudget();
            Console.WriteLine(label+" PASS reflection/shadow/fire tick/late child/nested Start/lease/UV/material/particles/quality/rotation/clear");
            if (label=="candidate")
            {
                new EtgMultiplayerPlugin().CheckAtlas();
                Console.WriteLine("candidate PASS late database/atlas replacement/negative retry/clear");
            }
        }
        void Measure(string label,string name,int rounds,Action operation,int expected)
        {
            var all=StaticReferenceManager.AllProjectiles;
            const int iterations=2048;
            for (int warm=0;warm<1024;warm++) operation();
            for (int round=1;round<=rounds;round++)
            {
                all.reads=Projectile.beamQueries=Projectile.bindingQueries=comparisons=hits=sparks.count=0;
                long before=GC.GetAllocatedBytesForCurrentThread();
                for (int iteration=0;iteration<iterations;iteration++) operation();
                long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
                int observed=hits+sparks.count;
                Console.WriteLine("{0} {1} {2} {3} {4} {5} {6} {7} {8} {9}",label,name,round,iterations,allocated,
                    all.reads/iterations,Projectile.beamQueries/iterations,Projectile.bindingQueries/iterations,comparisons/iterations,observed/iterations);
                Check(observed==iterations*expected,"lost hits: "+name);
                Check(allocated==0,"warm allocation: "+name);
                if (label=="candidate")
                {
                    if (name=="overlap" || name=="ordinary")
                        Check(all.reads==iterations*512 && Projectile.beamQueries==iterations*64,"duplicate scan: "+name);
                    if (name=="pool") Check(comparisons<=iterations,"unrelated owner scan");
                    if (name=="particles" || name=="atlas-miss") Check(Projectile.bindingQueries==0,"binding scan: "+name);
                }
            }
        }
        void Bench(string label,int rounds)
        {
            var all=StaticReferenceManager.AllProjectiles;
            for (int index=0;index<512;index++) all.Add(index<8 ? Beam(new BasicBeamController())
                : index<64 ? new Projectile() : new Projectile { Owner=null });
            Measure(label,"overlap",rounds,delegate { Time.unscaledTime+=.5f; DiscoverLocalPlayerMeshes(); },64);
            Measure(label,"ordinary",rounds,DiscoverLocalPlayerMeshes,64);
            all.Clear();
            var target=new Projectile();
            for (uint index=1;index<=127;index++)
            {
                var owner=new Projectile();
                var trail=new TrailController();
                localPlayerTrails.Add(trail,new PlayerTrailSource { component=trail,projectile=owner,
                    phase=PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry });
                localPlayerMeshes.Register(new MeshFilter(),new LocalPlayerMesh { projectile=owner });
            }
            var filter=new MeshFilter();
            var local=new LocalPlayerMesh { projectile=target,frame=new PlayerMeshFrame() };
            local.frame.shot.id=128;
            Measure(label,"pool",rounds,delegate {
                localPlayerMeshes.Register(filter,local);
                ForgetReusedPlayerMeshes(target);
                if (pendingPlayerMeshEnds.Remove(128) && localPlayerMeshes.Count==127) hits++;
            },1);
            PrepareParticles();
            Measure(label,"particles",rounds,delegate { emitter.Tick(this,receiver); },16);
            for (ushort gun=1;gun<=256;gun++) Check(ResolveGenericBeamAtlas(gun,0,receiver.active).SourcePrefab!=null,"positive prefill");
            var miss=new CompatBeamMeshFrame();
            miss.Vertices[0].U=.8f;
            Measure(label,"atlas-miss",rounds,delegate {
                if (ResolveGenericBeamAtlas(257,0,miss).SourcePrefab==null && ResolveGenericBeamAtlas(1,0,receiver.active).SourcePrefab!=null) hits++;
            },1);
        }
        public static void Run(string label,int rounds) { new EtgMultiplayerPlugin().Bench(label,rounds); }
    }
}
