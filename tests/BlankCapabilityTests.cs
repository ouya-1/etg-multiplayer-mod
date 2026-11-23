using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public partial class MonoBehaviour { public Coroutine StartCoroutine(IEnumerator routine) { return new Coroutine(); } }
    public partial class Object
    {
        public static void Destroy(Object value, float delay) { Destroy(value); }
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : Object { return original; }
    }
    public partial class Component { public bool isActiveAndEnabled { get { return enabled; } } }
    public partial struct Vector2 { public IntVector2 ToIntVector2() { return new IntVector2(); } }
    public partial struct Vector3
    {
        public IntVector2 IntXY(VectorConversions conversion) { return new IntVector2(); }
        public static implicit operator Vector2(Vector3 value) { return value.XY(); }
    }
    public static partial class Random { public static readonly Queue<float> samples = new Queue<float>(); }
    public static partial class Mathf
    {
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int Min(int left, int right) { return Math.Min(left, right); }
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
    }
    public struct Vector4 { public Vector4(float first, float second, float third, float fourth) { } }
    public sealed class Camera : Component { public Vector3 WorldToViewportPoint(Vector3 point) { return point; } }
    public sealed class Material : Object
    {
        public Material(object shader) { }
        public void SetVector(string name, Vector4 value) { }
    }
    public static class Debug { public static void Log(string message) { } }
}
public sealed class KnockbackDoer : UnityEngine.Object
{
    public readonly List<float> forces = new List<float>();
    public void ApplyKnockback(Vector2 direction, float force) { forces.Add(force); }
}
public class Pixelator : MonoBehaviour
{
    public static readonly Pixelator Instance = new Pixelator();
    public void RegisterAdditionalRenderPass(Material material) { }
}
public static class ShaderCache { public static object Acquire(string name) { return null; } }
public static class BraveResources { public static object Load(string name) { return new GameObject(name); } }
public partial class SilencerInstance : MonoBehaviour
{
    private IEnumerator BackupDistortionCleanup() { yield break; }
    private IEnumerator HandleSilence(Vector2 center, float speed, float radius, float duration, PlayerController user, bool reflect) { yield break; }
}
public enum CustomSynergyType { ELDER_BLANK_BULLETS }
public static class Vibration
{
    public enum Time { Quick }
    public enum Strength { Medium }
}
public sealed class Inventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public partial class PlayerController
{
    public GameObject BlankVFXPrefab;
    public readonly Inventory inventory = new Inventory();
    public bool IsEthereal;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return false; }
    public void DoVibration(Vibration.Time time, Vibration.Strength strength) { }
}
public sealed partial class Gun
{
    public bool CanGainAmmo = true;
    public int AdjustedMaxAmmo = 100, ammoGained;
    public void GainAmmo(int amount) { ammoGained += amount; }
}
public partial class PassiveItem { public int PickupObjectId; }
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PassiveItem> items = new Dictionary<int, PassiveItem>();
    public static PassiveItem GetById(int id) { PassiveItem item; return items.TryGetValue(id, out item) ? item : null; }
}
public sealed class TableFlipItem : PassiveItem { public PlayerController Owner; }
public sealed class BulletScriptSource
{
    public bool IsEnded;
    public Bullet RootBullet;
    public void ForceStop() { IsEnded = true; }
}
public sealed class Bullet { public bool EndOnBlank; }
public sealed class BraveBulletScript : UnityEngine.Object { public Bullet bullet; }
public partial class Projectile
{
    public BraveBulletScript braveBulletScript;
    public void DieInAir(bool suppressInAirEffects, bool allowActorSpawns, bool allowProjectileSpawns, bool killedEarly) { UnityEngine.Object.Destroy(gameObject); }
}
public sealed class MajorBreakable : Component
{
    public bool IsSecretDoor;
    public void ApplyDamage(float damage, Vector2 direction, bool isSourceEnemy, bool isExplosion, bool ForceDamageOverride) { }
}
public sealed class RatTrapdoor { }
public sealed class HelmetItem { public const float EXPLOSION_RADIUS_MULTIPLIER = 0.5f; }
public enum ColliderType { HitBox }
public class VFXPool { public void SpawnAtPosition(Vector2 point) { } }
public partial class SpeculativeRigidbody { public PixelCollider GetPixelCollider(ColliderType type) { return HitboxPixelCollider; } }
public partial class Exploder
{
    private static bool IsPlayerBlockedByWall(PlayerController player, Vector3 position) { return false; }
    public static void DoRadialPush(Vector3 position, float force, float radius) { }
    public static void DoRadialMinorBreakableBreak(Vector3 position, float radius) { }
}
public static partial class StaticReferenceManager
{
    public static readonly List<BulletScriptSource> AllBulletScriptSources = new List<BulletScriptSource>();
    public static readonly System.Collections.ObjectModel.ReadOnlyCollection<Projectile> AllProjectiles = new List<Projectile>().AsReadOnly();
}
public sealed class DungeonData
{
    public RoomHandler room = new RoomHandler();
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return room; }
}
public sealed class Dungeon { public DungeonData data = new DungeonData(); }
public partial class GameManager
{
    public Dungeon Dungeon = new Dungeon();
    public Component MainCameraController = new GameObject().AddComponent<Camera>();
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public enum ActiveEnemyType { All }
        public readonly List<AIActor> activeEnemies = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return activeEnemies; }
    }
}
namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int value;
        public PeerHandle(int value) { this.value = value; }
        public bool IsValid { get { return value != 0; } }
        public bool Equals(PeerHandle other) { return value == other.value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return value; }
    }
    public sealed class FrameWorkGovernor
    {
        public const int WorkClassControl = 2;
        public double WorkEstimateMs(int category) { return 0; }
        public bool TryReserveWork(int category, double estimate, double clock) { return true; }
        public void NoteWorkDeferred(int category) { }
        public void SettleWork(int category, double estimate, double elapsed) { }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class Peer
        {
            public uint originBinding = 47, connectionGeneration = 3;
            public PeerHandle handle = new PeerHandle(1);
            public float lastRx;
        }
        private bool HasManualPeer = true;
        private const float PeerTimeout = 8;
        private readonly Guid wireSessionId = new Guid("11111111-2222-3333-4444-555555555555");
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private Guid CurrentBranchId() { return wireSessionId; }
        private uint BindPeerOrigin(Peer peer) { return peer.originBinding; }
        private static void BlankTransaction(int itemId)
        {
            Pair pair = Fresh(false);
            pair.replica.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.replica);
            pair.authority.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.authority);
            pair.replica.knockbackDoer = new KnockbackDoer(); pair.authority.knockbackDoer = new KnockbackDoer();
            pair.client.manualPeer = pair.peer.handle;
            pair.host.peers.Add(pair.peer.handle, pair.peer);
            StaticReferenceManager.AllEnemies.Clear(); StaticReferenceManager.AllHealthHavers.Clear();
            StaticReferenceManager.AllMajorBreakables = new List<MajorBreakable>();
            PickupObjectDatabase.items.Clear(); UnityEngine.Random.samples.Clear();
            BlankModificationItem item = new BlankModificationItem {
                PickupObjectId = itemId, name = "blank-" + itemId, BlankDamageRadius = 25,
                BlankForceMultiplier = itemId == 322 ? 5 : 1, BlankStunTime = itemId == 322 ? 3 : 1,
                BlankFreezeChance = itemId == 344 ? 0.5f : 0, BlankFreezeEffect = Configured(105)
            };
            item.BlankFreezeEffect.duration = 10;
            PickupObjectDatabase.items.Add(itemId, item);
            PlayerController clientPlayer = GameManager.Instance.PrimaryPlayer;
            clientPlayer.gameObject = new GameObject(); clientPlayer.passiveItems.Add(item);
            Instance = pair.client;
            clientPlayer.ForceBlank(breaksWalls: false);
            Check(pair.client.acks.Count == 1 && pair.client.acks[0][4] == MsgBlankUsed, "native ForceBlank emits one real request " + itemId);
            Check(pair.replica.applied == 0 && pair.replica.behaviorSpeculator.nativeStunCalls == 0,
                "client native room excludes network replica " + itemId);
            byte[] packet = pair.client.acks[0];
            Check(IsCompletePacket(packet) && packet[32] == 1 && BitConverter.ToInt32(packet, 36) == itemId,
                "actual Mod admission and capability id " + itemId);
            GameManager.Instance.PrimaryPlayer = new PlayerController { gameObject = new GameObject() };
            GameManager.Instance.Dungeon.data.room = pair.authority.parentRoom;
            pair.authority.parentRoom.activeEnemies.Add(pair.authority);
            StaticReferenceManager.AllEnemies.Add(pair.authority); StaticReferenceManager.AllHealthHavers.Add(pair.authority.healthHaver);
            Instance = pair.host;
            pair.host.HandleBlankUsed(packet, pair.peer.handle);
            Check(pair.host.pendingBlankReplays.Count == 1 && pair.authority.healthHaver.calls.Count == 0 &&
                pair.authority.behaviorSpeculator.nativeStunCalls == 0, "receive queues native effects until deferred tick " + itemId);
            pair.host.HandleBlankUsed(packet, pair.peer.handle);
            Check(pair.host.pendingBlankReplays.Count == 1, "duplicate request retains one queued native effect " + itemId);
            pair.host.TickDeferredBlanks();
            Check(pair.host.blankExecutions == 1 && pair.host.pendingBlankReplays.Count == 0, "real deferred transaction executes once " + itemId);
            Check(pair.authority.behaviorSpeculator.Timer == item.BlankStunTime && pair.authority.behaviorSpeculator.nativeStunCalls == 1,
                "native additional delegate executes configured stun " + itemId);
            Check(pair.authority.knockbackDoer.forces.Count == 1 && pair.authority.knockbackDoer.forces[0] == 140 * item.BlankForceMultiplier,
                "native radial knockback applies capability force " + itemId);
            Check(pair.authority.healthHaver.currentHealth == 20 && pair.authority.healthHaver.calls.Count == 1,
                "native radial base damage executes once " + itemId);
            if (itemId == 344)
            {
                Check(pair.authority.applied == 1 && pair.authority.FreezeAmount == 105 && pair.authority.ActiveEffects == 1 &&
                    pair.authority.ActiveData != null && !pair.authority.IsFrozen, "native freeze application installs amount before tick");
                pair.authority.TickNativeEffects();
                Check(pair.authority.IsFrozen && pair.authority.FreezeAmount == 100, "native freeze EffectTick enters frozen state");
            }
            Stats(pair.host, 1, 10, 0);
            pair.host.HandleBlankUsed(packet, pair.peer.handle); pair.host.TickDeferredBlanks();
            Check(pair.host.blankExecutions == 1 && pair.authority.healthHaver.calls.Count == 1 &&
                pair.authority.behaviorSpeculator.nativeStunCalls == 1, "completed retry does not repeat native effects " + itemId);
            foreach (byte[] response in pair.host.acks) if (response[4] == MsgBlankAck) { Instance = pair.client; pair.client.HandleBlankAck(response); }
            Check(pair.client.blankPendingRequests.Count == 0 && pair.client.blankExecutedAcks > 0, "real executed ACK completes client request " + itemId);
            Check(pair.host.applyingEffectAttributionSlot == -1 && pair.host.applyingFreezeHitSlot == -1,
                "blank effect attribution restores after transaction " + itemId);
        }
        public static int RunBlankTests()
        {
            Harmony harmony = new Harmony("etgm.blank.native.offline");
            EtgMultiplayerPlugin installer = new EtgMultiplayerPlugin();
            installer.InstallCombatHooks(harmony); installer.InstallBlankHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Stun"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyStunPrefix"));
            harmony.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Stun"), postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveStun"));
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnEffectApplied"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeApplied"));
            Case("322 native transaction", delegate { BlankTransaction(322); });
            Case("344 native transaction", delegate { BlankTransaction(344); });
            Console.WriteLine("BLANK checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class BlankEntry
{
    public static int Main(string[] arguments)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string dependency = Path.Combine(arguments[0], new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunBlankTests(); }
        catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
