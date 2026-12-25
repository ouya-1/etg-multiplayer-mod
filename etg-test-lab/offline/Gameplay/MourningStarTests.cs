using System;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer
{
    class HarmonyPriority : Attribute { public HarmonyPriority(int priority) {} }
    static class Priority { public const int Last = 0; }
    static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name); }
    }
    static class Time { public static float unscaledTime; }
    static class BraveTime { public static float DeltaTime = 0.25f; }
    class RoomHandler {}
    struct Vector2
    {
        public float offset;
        public static Vector2 zero;
        public float sqrMagnitude { get { return offset * offset; } }
        public RoomHandler GetAbsoluteRoom() { return null; }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2 { offset = left.offset - right.offset }; }
    }
    struct Vector3 { public static Vector3 zero; public Vector2 XY() { return Vector2.zero; } }
    class Transform { public Vector3 position; }
    class GameObject
    {
        public bool activeInHierarchy = true;
        public HammerOfDawnController hammer;
        public tk2dBaseSprite sprite;
        public TComponent GetComponent<TComponent>() where TComponent : class
        { return hammer as TComponent ?? sprite as TComponent; }
    }
    class GameManager
    {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class PlayerStats
    {
        public enum StatType { DamageToBosses }
        public float GetStatValue(StatType stat) { throw new InvalidOperationException(); }
    }
    class GameActor { public GameActorEffect GetEffect(string identifier) { throw new InvalidOperationException(); } }
    class PlayerController : GameActor
    {
        public RoomHandler CurrentRoom = new RoomHandler();
        public PlayerStats stats = new PlayerStats();
    }
    class HealthHaver
    {
        public AIActor aiActor;
        public bool IsDead, IsBoss;
        public string overrideDeathAnimation;
        public readonly List<object> observations = new List<object>();
        float currentHealth = 150f;
        public bool IsAlive { get { return !IsDead; } }
        public float GetCurrentHealth() { return IsAlive ? currentHealth : 0f; }
        public void ApplyDamage(float damage, Vector2 direction, string source, CoreDamageTypes types,
            DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps)
        {
            object observation = null;
            if (!EtgMultiplayerPlugin.NetworkDamagePrefix(this, damage, direction, source, types, category,
                ignoreFrames, collider, ignoreCaps, ref observation)) return;
            observations.Add(observation);
            currentHealth -= damage;
        }
    }
    class RuntimeGameActorEffectData { public float accumulator, elapsed; }
    class GameActorEffect
    {
        public string effectIdentifier;
        public bool AffectsEnemies = true, AffectsPlayers, AppliesTint, AppliesDeathTint, AppliesOutlineTint, PlaysVFXOnActor;
        public int resistanceType, stackMode, TintColor, DeathTintColor, OutlineTintColor;
        public float duration, maxStackedDuration;
        public GameObject OverheadVFX;
    }
    class GameActorCharmEffect : GameActorEffect {}
    class GameActorCheeseEffect : GameActorEffect {}
    class GameActorSpeedEffect : GameActorEffect { public float SpeedMultiplier; }
    class GameActorBleedEffect : GameActorEffect
    {
        public GameObject vfxChargingReticle = new GameObject(), vfxExplosion = new GameObject();
        public float ChargeAmount = 100f, ChargeDispelFactor = 20f;
        public AIActor reticleOwner;
        public bool initializedAsHammer;
        public void EffectTick(AIActor actor, RuntimeGameActorEffectData data)
        {
            actor.ticks++;
            data.accumulator = Math.Max(0f, data.accumulator - ChargeDispelFactor * BraveTime.DeltaTime);
        }
        public bool IsFinished(AIActor actor, RuntimeGameActorEffectData data, float elapsed) { return data.accumulator == 0f; }
    }
    class AIActor : GameActor
    {
        public HealthHaver healthHaver;
        public PlayerController CompanionOwner;
        public GameObject gameObject = new GameObject();
        public Vector2 CenterPosition;
        public bool enabled, IsGone, IsHarmlessEnemy, ImmuneToAllEffects, IsNormalEnemy = true;
        public bool HasOverrideDodgeRollDeath;
        public string OverrideDodgeRollDeath;
        public int ticks, removals;
        public List<GameActorEffect> m_activeEffects = new List<GameActorEffect>();
        public List<RuntimeGameActorEffectData> m_activeEffectData = new List<RuntimeGameActorEffectData>();
        public AIActor() { healthHaver = new HealthHaver { aiActor = this }; }
        public float Charge { get { return m_activeEffectData.Count == 0 ? 0f : m_activeEffectData[0].accumulator; } }
        public GameActorBleedEffect Active { get { return m_activeEffects.Count == 0 ? null : (GameActorBleedEffect)m_activeEffects[0]; } }
        public void PlayEffectOnActor(GameObject effect, Vector3 position) { throw new InvalidOperationException(); }
        public void RemoveEffect(GameActorEffect effect)
        {
            int index = m_activeEffects.IndexOf(effect);
            ((GameActorBleedEffect)effect).reticleOwner = null;
            m_activeEffects.RemoveAt(index);
            m_activeEffectData.RemoveAt(index);
            removals++;
        }
        public void NativeApply(GameActorBleedEffect incoming, float amount, Projectile source)
        {
            if (ImmuneToAllEffects || !incoming.AffectsEnemies || amount == 0f) return;
            int index = m_activeEffects.FindIndex(effect => effect.effectIdentifier == incoming.effectIdentifier);
            if (index < 0)
            {
                incoming.initializedAsHammer = incoming.vfxExplosion.hammer != null;
                m_activeEffects.Add(incoming);
                m_activeEffectData.Add(new RuntimeGameActorEffectData { accumulator = incoming.ChargeAmount * amount });
                return;
            }
            RuntimeGameActorEffectData data = m_activeEffectData[index];
            if (healthHaver.IsDead || (incoming.initializedAsHammer && HammerOfDawnController.HasExtantHammer(source)))
            {
                data.accumulator = 0f;
                return;
            }
            data.accumulator += incoming.ChargeAmount * amount;
            if (incoming.reticleOwner == null) incoming.reticleOwner = this;
            if (data.accumulator <= 100f || !incoming.initializedAsHammer) return;
            data.accumulator = 0f;
            incoming.reticleOwner = null;
            HammerOfDawnController.m_extantHammers.Add(new HammerOfDawnController {
                m_owner = source.Owner as PlayerController, m_projectile = source
            });
        }
    }
    class ProjectileModule { public int CloneSourceIndex; public List<Projectile> projectiles; }
    class ProjectileVolleyData { public bool ModulesAreTiers; public List<ProjectileModule> projectiles; }
    class Gun
    {
        public int PickupObjectId, CurrentStrengthTier;
        public List<int> DuctTapeMergedGunIDs;
        public ProjectileVolleyData Volley;
        public ProjectileModule singleModule;
    }
    class PickupObjectDatabase
    {
        public static PickupObjectDatabase Instance;
        public List<Gun> Objects;
        public static Gun GetById(int pickup) { throw new InvalidOperationException(); }
    }
    class BeamController { public GameActor Owner; public Gun Gun; }
    class BasicBeamController : BeamController {}
    class Projectile
    {
        public bool AppliesBleed = true;
        public GameActor Owner;
        public Gun PossibleSourceGun;
        public GameActorBleedEffect bleedEffect;
        public BasicBeamController beam;
        public TComponent GetComponent<TComponent>() where TComponent : class { return beam as TComponent; }
        public TComponent GetComponentInChildren<TComponent>(bool inactive) where TComponent : class { return null; }
        public void GetComponentsInChildren<TComponent>(bool inactive, List<TComponent> results) { throw new InvalidOperationException(); }
    }
    class GoopDefinition {}
    class HammerOfDawnController
    {
        public static List<HammerOfDawnController> m_extantHammers = new List<HammerOfDawnController>();
        public static bool HasExtantHammer(Projectile projectile) { return m_extantHammers.Exists(column => column.m_projectile == projectile); }
        public Projectile m_projectile;
        public PlayerController m_owner;
        public bool m_hasDisposed;
        public GoopDefinition FireGoop;
        public float InitialDamage = 50f, DamagePerSecond = 20f, InputScale = 2f, DamageRadius = 1f, FireGoopRadius = 1f;
        public Transform transform = new Transform();
        public tk2dBaseSprite[] sections = { new tk2dBaseSprite(), new tk2dBaseSprite() };
        public void GetComponentsInChildren<TComponent>(bool inactive, List<TComponent> results) where TComponent : class
        {
            foreach (tk2dBaseSprite section in sections) results.Add(section as TComponent);
        }
    }
    class Mesh { public int vertexCount = 4, subMeshCount = 1; }
    class MeshFilter { public Mesh sharedMesh = new Mesh(); }
    class Renderer { public bool enabled = true; }
    class SpriteDefinition { public object material = new object(); }
    class SpriteCollection
    {
        public string name;
        public int GetInstanceID() { return GetHashCode(); }
        public SpriteDefinition[] spriteDefinitions = { new SpriteDefinition() };
    }
    class tk2dBaseSprite
    {
        public SpriteCollection Collection = new SpriteCollection();
        public MeshFilter filter = new MeshFilter();
        public GameObject gameObject = new GameObject();
        public Renderer renderer = new Renderer();
        public TComponent GetComponent<TComponent>() where TComponent : class { return filter as TComponent; }
    }
    class NetworkProjectile { public uint id; public ushort template; public byte kind, module, variant; }
    class PlayerMeshFrame { public bool primaryBeam; public byte part; public NetworkProjectile shot = new NetworkProjectile(); }
    class CompatBeamMeshFrame { public SpriteDefinition expected; }
    struct GenericBeamAtlasEntry { public bool Resolved; public tk2dBaseSprite SourceSprite; public object SourceMaterial; public SpriteCollection Collection; public Projectile SourcePrefab; }
    class PlayerTrailSource { public bool particleOnly; public Projectile projectile; }
    class TrackedLocalBeam
    {
        public bool isSubBeam, resolvedOnce, gunIdResolved;
        public int cachedGunId;
        public tk2dBaseSprite bodySprite;
        public BeamController beam;
        public NetworkProjectile cachedDesc;
    }
    class LocalPlayerMesh
    {
        public PlayerTrailSource trail, registeringTrail;
        public TrackedLocalBeam trackedBeam;
        public tk2dBaseSprite sprite;
        public SpriteCollection collection;
        public Projectile projectile;
        public PlayerMeshFrame frame;
        public bool formatFrozen, isBeam, seenOnBeam, isSubSprite;
        public uint associatedShot, associatedLease;
        public void RememberSource(NetworkProjectile description) { if (description != null) throw new InvalidOperationException(); }
    }
    class MeshBook : Dictionary<MeshFilter, LocalPlayerMesh>
    {
        public uint allocated;
        public uint AllocateMeshId() { return ++allocated; }
        public void Register(MeshFilter filter, LocalPlayerMesh value) { Add(filter, value); }
    }
    static class CompatBeamRelayPolicy { public static ushort ResolveStableWireGunId(object map, int pickup) { return (ushort)pickup; } }
    static class CompatBeamMeshWire { public const byte GenericBeamKind = 3; public const int MaxLocalMeshes = 64; }
    enum CoreDamageTypes { None, Fire }
    enum DamageCategory { Normal }
    class PixelCollider {}
    class VFXPool {}
    class GlitterProjectileHit { public static bool Matches(HealthHaver health) { return false; } }
    static class Exploder
    {
        public static Action<float> damageCall;
        public static void DoRadialDamage(float damage, Vector3 position, float radius, bool players, bool enemies, bool ignoreCaps, VFXPool effects)
        { damageCall(damage); }
    }

    public static class MourningStarTests
    {
        public static void Run() { EtgMultiplayerPlugin.Run(); }
    }

    partial class EtgMultiplayerPlugin : IClientBleedSender
    {
        internal struct HitTicket {}
        class EnemyState
        {
            public AIActor actor = new AIActor();
            public int floor = 2, wireId;
            public bool hasSampleSeq = true, hittable = true, clientTerminal, deathObserved, inactive, gone;
        }
        class StatusState
        {
            public List<ClientDawnCharge> DawnCharges = new List<ClientDawnCharge>();
            public Dictionary<int, float> clientCharmStatusLastSentAt = new Dictionary<int, float>();
            public Dictionary<int, float> clientCheeseStatusLastSentAt = new Dictionary<int, float>();
            public Guid? DamageParticipant;
        }
        class Scope { public Projectile projectile; public bool beam; }
        static EtgMultiplayerPlugin Instance;
        readonly Dictionary<AIActor, EnemyState> enemyStatesByActor = new Dictionary<AIActor, EnemyState>();
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        readonly StatusState enemyStatusState = new StatusState(), statusMorphKillSynergiesTailState = new StatusState(), statusDamageScope = new StatusState();
        readonly ClientBleedCore clientBleed = new ClientBleedCore();
        readonly List<AIActor> clientItemReplicaTargets = new List<AIActor>();
        readonly List<tk2dBaseSprite> liveBeamSprites = new List<tk2dBaseSprite>(), playerMeshSpriteScratch = new List<tk2dBaseSprite>();
        readonly MeshBook localPlayerMeshes = new MeshBook(), playerMeshIdCursor = new MeshBook();
        readonly HashSet<ulong> unresolvedPlayerMeshes = new HashSet<ulong>();
        readonly Stack<LocalPlayerMesh> recycledBeamMeshes = new Stack<LocalPlayerMesh>();
        readonly List<float> hits = new List<float>();
        const ushort NoRemoteGun = ushort.MaxValue;
        const int MaxPlayerMeshVertices = 64, MaxPeers = 3;
        const byte EnemyHitNativePlayerRoll = 12, EnemyHitNativePlayerFrozenRoll = 36, EnemyHitNativePlayerSword = 128, EnemyHitInstantSingle = 60;
        const byte EnemyHitWolf = 0x30;
        const string MineCartCrushSource = "Minecart Damage";
        bool IsClient = true, hosting, sessionStarted = true, CheckpointLocalBlocked, settlementPending, settlementFinalized;
        int myFloor = 2, hostFloorCounter = 2, mySlot = 1, applyingEffectAttributionSlot = -1, applyingEffectSlot = -1;
        uint sessionEpoch;
        Guid wireSessionId = Guid.NewGuid();
        Guid[] participants = { Guid.NewGuid(), Guid.NewGuid() };
        object pickupWireMap;
        Scope devolverScope;
        HealthHaver devolvingHealth;
        DamageObservation spareDamageObservation;
        int bleedRequests, goopRequests;
        Guid ParticipantForSlot(int slot) { return participants[slot]; }
        int SessionPlayerCount() { return 2; }
        int EnvironmentAttributionSlot() { return -1; }
        static bool ShadowPlayerSuppressesDamage(HealthHaver health, string source) { return false; }
        bool ShouldSuppressTrapDamageForRescue(HealthHaver health, string source, DamageCategory category) { return false; }
        bool BeforePlayerDamage(HealthHaver health, ref object state) { return false; }
        bool IsGhostDamage(HealthHaver health, string source) { return false; }
        bool LocalCartCrushDamage(HealthHaver health) { return false; }
        bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        ushort ToWireGunId(int pickup) { return (ushort)pickup; }
        bool IClientBleedSender.TrySendClientBleed(int enemyId, ushort gun, float amount)
        {
            Check(enemyId == 1 && amount == 0.5f && gun == 515, "ordinary bleed payload");
            bleedRequests++;
            return true;
        }
        void SendCustomEnvironmentTrapRequest(int id, Vector2 position, byte action)
        {
            Check(action == HammerOfDawnFireGoopTrapAction && id == 20, "only scaled fire goop");
            goopRequests++;
        }
        List<AIActor> PlayerReplicaRoomTargets(RoomHandler room, List<AIActor> targets)
        {
            Check(room == GameManager.Instance.PrimaryPlayer.CurrentRoom, "owner room");
            targets.Clear();
            foreach (EnemyState target in enemyStates.Values) if (CanBoomerangTargetReplica(target.actor)) targets.Add(target.actor);
            return targets;
        }
        void QueueEnemyHit(int id, EnemyState enemy, float damage, Vector2 direction, CoreDamageTypes types,
            DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps, byte flags,
            float force = 0f, bool glitter = false)
        {
            Check(id == 1 && enemy == enemyStates[1] && mySlot == 1 && IsClient, "local hit target and sender");
            Check(flags == EnemyHitNativePlayerInstantEffect && types == CoreDamageTypes.Fire && !ignoreCaps, "single hit route");
            hits.Add(damage);
        }
        static bool SpriteDefMatchesFrameUv(SpriteDefinition definition, CompatBeamMeshFrame frame) { return frame.expected == definition; }
        int PlayerShotSourceId(Projectile projectile) { return -1; }
        tk2dBaseSprite PlayerShotSprite(Projectile projectile) { return new tk2dBaseSprite(); }
        int PrimaryBeamType(BeamController beam) { throw new InvalidOperationException(); }
        bool GunContainsSpriteCollection(Gun gun, SpriteCollection collection) { throw new InvalidOperationException(); }
        bool ReadQuadPattern(Mesh mesh, out ushort pattern, out int count) { pattern = 0; count = mesh.vertexCount; return true; }
        NetworkProjectile DescribePlayerShot(Projectile projectile) { throw new InvalidOperationException(); }
        Projectile ResolveProjectilePrefab(NetworkProjectile description, object context) { throw new InvalidOperationException(); }
        void ForgetLocalPlayerMesh(MeshFilter filter) { localPlayerMeshes.Remove(filter); }
        void LogBoth(string message) { throw new InvalidOperationException(message); }

        EnemyState Register(float distance = 0f)
        {
            EnemyState enemy = new EnemyState { wireId = enemyStates.Count + 1 };
            enemy.actor.CenterPosition.offset = distance;
            enemyStates.Add(enemy.wireId, enemy);
            enemyStatesByActor.Add(enemy.actor, enemy);
            return enemy;
        }
        static Projectile Beam()
        {
            PlayerController owner = GameManager.Instance.PrimaryPlayer;
            return new Projectile {
                Owner = owner, beam = new BasicBeamController { Owner = owner, Gun = new Gun { PickupObjectId = 515 } },
                bleedEffect = new GameActorBleedEffect { effectIdentifier = "hammerOfDawn",
                    vfxExplosion = new GameObject { hammer = new HammerOfDawnController(), sprite = new tk2dBaseSprite() } }
            };
        }
        static bool Shine(AIActor target, Projectile source, float partial = 0.25f)
        {
            GameActorEffect effect = source.bleedEffect;
            bool allow = ClientEnemyStatusEffectPrefix(target, ref effect, partial, source);
            if (allow) target.NativeApply((GameActorBleedEffect)effect, partial, source);
            return allow;
        }
        static readonly List<string> failures = new List<string>();
        static void Check(bool condition, string message) { if (!condition) failures.Add(message); }
        static void Scenario(string name, Action<EtgMultiplayerPlugin> exercise)
        {
            HammerOfDawnController.m_extantHammers.Clear();
            shadowProjectiles.Clear();
            shadowBeams.Clear();
            Time.unscaledTime = 0f;
            Instance = new EtgMultiplayerPlugin();
            int before = failures.Count;
            exercise(Instance);
            Console.WriteLine((failures.Count == before ? "PASS " : "FAIL ") + name);
        }

        public static void Run()
        {
            Scenario("continuous, replacement and single column", plugin => {
                AIActor actor = plugin.Register().actor;
                Projectile first = Beam(), next = Beam();
                for (int step = 0; step < 4; step++)
                {
                    Check(Shine(actor, first), "native entry");
                    plugin.TickClientDawnCharges();
                }
                Check(actor.Charge == 80 && actor.ticks == 4, "native partial accumulation minus decay");
                Shine(actor, next, 0.2f);
                Check(actor.Charge == 100 && HammerOfDawnController.m_extantHammers.Count == 0, "strict threshold");
                Shine(actor, next, 0.01f);
                Check(HammerOfDawnController.m_extantHammers.Count == 1, "threshold exceeded");
                if (HammerOfDawnController.m_extantHammers.Count != 1) return;
                HammerOfDawnController column = HammerOfDawnController.m_extantHammers[0];
                Check(column.m_projectile == next && column.m_owner == next.Owner && first.bleedEffect.reticleOwner == null, "current beam owns column");
                for (int step = 0; step < 8; step++) { Shine(actor, next); plugin.TickClientDawnCharges(); }
                Check(HammerOfDawnController.m_extantHammers.Count == 1 && !plugin.clientBleed.HasPending, "no duplicate or ordinary bleed");
                plugin.CheckDamageAndMeshes(column);
            });
            Scenario("ordinary bleed and native immunity", plugin => {
                AIActor actor = plugin.Register().actor;
                Projectile source = Beam();
                actor.ImmuneToAllEffects = true;
                Shine(actor, source);
                plugin.TickClientDawnCharges();
                Check(actor.Active == null && !plugin.clientBleed.HasPending, "immunity not overridden or relayed");
                actor.ImmuneToAllEffects = false;
                Check(Shine(actor, source) && actor.Charge == 25, "immunity leaves no previous charge");
                actor.RemoveEffect(actor.Active);
                plugin.TickClientDawnCharges();
                source.bleedEffect = new GameActorBleedEffect { effectIdentifier = "ordinary" };
                source.PossibleSourceGun = source.beam.Gun;
                Check(!Shine(actor, source) && !Shine(actor, source), "normal bleed routed despite gun hint");
                plugin.clientBleed.Flush(plugin, 0.3f);
                Check(plugin.bleedRequests == 1 && actor.Active == null, "one ordinary batch");
            });
            Scenario("source, shadow, pose and death rejection", plugin => {
                EnemyState target = plugin.Register();
                AIActor actor = target.actor;
                Projectile source = Beam();
                GameActorEffect effect = source.bleedEffect;
                Check(!ClientEnemyStatusEffectPrefix(actor, ref effect, 1f, null), "missing source");
                Check(!ClientEnemyStatusEffectPrefix(actor, ref effect, 1f, Beam()), "foreign template");
                shadowProjectiles.Add(source);
                Check(!Shine(actor, source), "shadow source");
                shadowProjectiles.Clear();
                shadowBeams.Add(source.beam);
                Check(!Shine(actor, source), "shadow beam");
                shadowBeams.Clear();
                source.beam.Owner = new PlayerController();
                Check(!Shine(actor, source), "beam owner mismatch");
                source.Owner = source.beam.Owner;
                Check(!Shine(actor, source), "other player");
                source = Beam();
                source.PossibleSourceGun = source.beam.Gun;
                source.beam.Gun = null;
                Check(!Shine(actor, source), "gun hint is not beam identity");
                source.beam.Gun = new Gun { PickupObjectId = 7 };
                Check(!Shine(actor, source), "wrong beam gun");
                source = Beam();
                target.hittable = false;
                Check(!Shine(actor, source), "not hittable");
                target.hittable = true;
                target.clientTerminal = true;
                Check(!Shine(actor, source), "terminal even with health");
                target.clientTerminal = false;
                actor.healthHaver.IsDead = true;
                Check(!Shine(actor, source), "dead");
                Check(actor.Active == null && !plugin.clientBleed.HasPending, "rejection has no effects");
            });
            Scenario("decay, enabled handoff and terminal cleanup", plugin => {
                EnemyState enemy = plugin.Register();
                AIActor actor = enemy.actor;
                Projectile source = Beam();
                Shine(actor, source);
                actor.enabled = true;
                actor.Active.EffectTick(actor, actor.m_activeEffectData[0]);
                plugin.TickClientDawnCharges();
                Check(actor.ticks == 1 && actor.Charge == 20, "no second tick when re-enabled");
                actor.enabled = false;
                for (int step = 0; step < 5; step++) plugin.TickClientDawnCharges();
                Check(actor.Active == null && actor.removals == 1, "decay removes once");
                Shine(actor, source);
                Shine(actor, source);
                enemy.clientTerminal = true;
                plugin.TickClientDawnCharges();
                Check(actor.Active == null && actor.removals == 2 && source.bleedEffect.reticleOwner == null, "terminal released");
                enemy.clientTerminal = false;
                actor.enabled = true;
                Shine(actor, source);
                plugin.TickClientDawnCharges();
                Check(actor.Charge == 25, "enabled from start owns tick");
                actor.enabled = false;
                plugin.TickClientDawnCharges();
                Check(actor.Charge == 20, "disabled after starting resumes tick");
            });
            Scenario("one beam crossing two targets", plugin => {
                AIActor first = plugin.Register().actor, second = plugin.Register().actor;
                Projectile source = Beam();
                Shine(first, source);
                Shine(first, source);
                Shine(second, source);
                Shine(second, source);
                Check(first.Active.reticleOwner == first && second.Active.reticleOwner == second, "same template reticles independent");
                first.healthHaver.IsDead = true;
                plugin.TickClientDawnCharges();
                Check(first.Active == null && second.Active.reticleOwner == second && second.Charge == 45, "one death leaves other charging");
                Shine(second, source, 0.6f);
                Check(HammerOfDawnController.HasExtantHammer(source), "second target keeps real projectile");
            });
            Scenario("shadow column does not author damage or goop", plugin => {
                plugin.Register();
                Projectile shadow = Beam();
                shadowProjectiles.Add(shadow);
                HammerOfDawnController rejected = new HammerOfDawnController {
                    m_owner = GameManager.Instance.PrimaryPlayer, m_projectile = shadow, FireGoop = new GoopDefinition()
                };
                ClientHammerOfDawnStartPostfix(rejected);
                ClientHammerOfDawnUpdatePostfix(rejected);
                Check(plugin.hits.Count == 0 && plugin.goopRequests == 0, "shadow radial hits or goop authored");
            });
            Scenario("host native ownership", plugin => {
                plugin.IsClient = false;
                plugin.hosting = true;
                AIActor actor = plugin.Register().actor;
                Projectile source = Beam();
                Shine(actor, source, 1f);
                plugin.TickClientDawnCharges();
                Check(actor.Active == source.bleedEffect && actor.Charge == 100 && actor.ticks == 0, "host untouched");
                Shine(actor, source);
                HammerOfDawnController column = HammerOfDawnController.m_extantHammers[0];
                plugin.Radial(column, actor, 0);
                ClientHammerOfDawnStartPostfix(column);
                ClientHammerOfDawnUpdatePostfix(column);
                Check(plugin.hits.Count == 0 && !plugin.clientBleed.HasPending, "host no client relay");
            });
            if (failures.Count > 0) throw new Exception(string.Join("; ", failures));
        }

        void ObserveDamage(AIActor actor, float damage, string source, int slot)
        {
            object observation = null;
            bool allow = NetworkDamagePrefix(actor.healthHaver, damage, Vector2.zero, source, CoreDamageTypes.None,
                DamageCategory.Normal, false, null, false, ref observation);
            if (slot < 0) Check(!allow && observation == null, "client radial cannot apply locally");
            else
            {
                DamageObservation state = observation as DamageObservation;
                Check(allow && state != null && state.slot == slot && state.participantId == participants[slot], "host credits correct seat");
            }
        }
        void Radial(HammerOfDawnController column, AIActor actor, int slot)
        {
            Exploder.damageCall = damage => ObserveDamage(actor, damage, "Explosion", slot);
            Apply(column.InitialDamage, column.transform.position, column.DamageRadius, false, true, false, null, column.m_owner, column.m_projectile);
            Check(NativeCombatOwnerSlot() == null, "native owner scope released");
        }
        void CheckDamageAndMeshes(HammerOfDawnController column)
        {
            AIActor actor = enemyStates[1].actor;
            actor.CenterPosition.offset = 1.5f;
            Register(2.1f);
            Register().actor.healthHaver.IsDead = true;
            Register().clientTerminal = true;
            column.FireGoop = new GoopDefinition();
            Radial(column, actor, -1);
            Check(hits.Count == 0, "radial not relayed via generic damage");
            ClientHammerOfDawnStartPostfix(column);
            ClientHammerOfDawnUpdatePostfix(column);
            Check(hits.Count == 2 && hits[0] == 50 && hits[1] == 5 && goopRequests == 1, "initial plus scaled DPS once each");
            Projectile source = column.m_projectile;
            PlayerController player = column.m_owner;
            shadowProjectiles.Add(source);
            CaptureDawnColumns(player);
            Check(localPlayerMeshes.Count == 0, "shadow column not captured");
            shadowProjectiles.Clear();
            CaptureDawnColumns(new PlayerController());
            Check(localPlayerMeshes.Count == 0, "other player not captured");
            CaptureDawnColumns(player);
            CaptureDawnColumns(player);
            Check(localPlayerMeshes.Count == 2 && playerMeshIdCursor.allocated == 2 && hits.Count == 2, "one mesh per section, no replay damage");
            foreach (LocalPlayerMesh mesh in localPlayerMeshes.Values)
                Check(mesh.projectile == source && mesh.isSubSprite && mesh.frame.shot.template == 515 && !mesh.frame.primaryBeam, "detached source and gun");
            GenericBeamAtlasEntry entry;
            SpriteCollection atlas = source.bleedEffect.vfxExplosion.sprite.Collection;
            CompatBeamMeshFrame frame = new CompatBeamMeshFrame { expected = atlas.spriteDefinitions[0] };
            Check(TryExtractAtlasFromProjectile(source, 0, frame, out entry) && entry.SourcePrefab == source && entry.Collection == atlas, "column atlas");
            Check(!TryExtractAtlasFromProjectile(source, 1, frame, out entry), "unknown column sprite");
            column.m_owner = new PlayerController();
            ClientHammerOfDawnStartPostfix(column);
            ClientHammerOfDawnUpdatePostfix(column);
            column.m_owner = player;
            column.m_hasDisposed = true;
            ClientHammerOfDawnUpdatePostfix(column);
            Check(hits.Count == 2 && goopRequests == 1, "no foreign or disposed damage");

            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, mySlot = 0 };
            Instance = host;
            HealthHaver recipient = host.Register().actor.healthHaver;
            foreach (float damage in hits)
            {
                int previous = host.applyingHitSlot;
                host.combatHitScope.BeginHit(mySlot);
                ApplyRemoteEnemyDamage(recipient, damage, Vector2.zero, "projectile", CoreDamageTypes.Fire,
                    DamageCategory.Normal, false, null, false, EnemyHitNativePlayerInstantEffect);
                host.combatHitScope.RestoreHit(previous);
            }
            Check(recipient.GetCurrentHealth() == 95 && recipient.observations.Count == 2, "host applies only initial and tick");
            foreach (DamageObservation damage in recipient.observations)
                Check(damage.slot == mySlot && damage.participantId == host.participants[mySlot], "host credits both hits to client");
            Instance = this;
        }
    }
}
