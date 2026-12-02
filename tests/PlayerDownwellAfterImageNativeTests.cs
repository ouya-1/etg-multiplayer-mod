using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using EtgMultiplayer;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        public string name;
        private static readonly Queue<Object> pending = new Queue<Object>();
        public static implicit operator bool(Object value) { return value != null; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) pending.Enqueue(value); }
        public static void FlushDestroy()
        {
            while (pending.Count != 0)
            {
                Object value = pending.Dequeue();
                if (value.destroyed) continue;
                GameObject root = value as GameObject;
                if (root != null)
                    foreach (Component component in root.components) Destroy(component);
                Component item = value as Component;
                if (item != null)
                {
                    MethodInfo callback = item.GetType().GetMethod("OnDestroy", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                    if (callback != null) callback.Invoke(item, null);
                }
                value.destroyed = true;
            }
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object
    {
        internal readonly List<Component> components = new List<Component>();
        internal tk2dSprite sharedBody;
        public Transform transform;
        public int layer;
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf && !destroyed; } }
        public GameObject(string label) { name = label; transform = new Transform { gameObject = this }; }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T { gameObject = this };
            components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : class
        { foreach (Component component in components) if (!component.destroyed && component is T) return component as T; return null; }
    }
    public class Transform : Component
    {
        public Vector3 position, localScale = new Vector3(1, 1, 1);
        public Quaternion rotation;
        public Transform parent;
        public Vector3 eulerAngles { get { return rotation.euler; } }
        public Vector3 lossyScale { get { return localScale; } }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public bool isActiveAndEnabled { get { return enabled && gameObject.activeInHierarchy; } }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public Vector2 normalized { get { float size = (float)Math.Sqrt(x * x + y * y); return size == 0 ? zero : new Vector2(x / size, y / size); } }
        public static Vector2 operator -(Vector2 value) { return new Vector2(-value.x, -value.y); }
        public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x * factor, value.y * factor); }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static float Distance(Vector2 left, Vector2 right) { float horizontal = left.x - right.x, vertical = left.y - right.y; return (float)Math.Sqrt(horizontal * horizontal + vertical * vertical); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public struct Quaternion
    {
        internal Vector3 euler;
        public static Quaternion Euler(Vector3 value) { return new Quaternion { euler = value }; }
        public static Quaternion Euler(float horizontal, float vertical, float depth) { return Euler(new Vector3(horizontal, vertical, depth)); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color red { get { return new Color(1, 0, 0, 1); } }
    }
    public static class Mathf
    {
        public static float Lerp(float start, float end, float fraction) { return start + (end - start) * Math.Min(1, Math.Max(0, fraction)); }
    }
    public static class LayerMask { public static int NameToLayer(string layer) { return 17; } }
    public static class Time { public static float unscaledTime; }
    public sealed class Texture : Object { }
    public sealed class Shader : Object { }
    public class Material : Object
    {
        private readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        private readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        public Shader shader;
        public Texture mainTexture;
        public Vector2 mainTextureScale = new Vector2(1, 1), mainTextureOffset;
        public int renderQueue = 3000;
        public Material() { }
        public Material(Material basis) { CopyPropertiesFromMaterial(basis); }
        public void CopyPropertiesFromMaterial(Material basis)
        {
            shader = basis.shader; mainTexture = basis.mainTexture; mainTextureScale = basis.mainTextureScale;
            mainTextureOffset = basis.mainTextureOffset; renderQueue = basis.renderQueue;
            floats.Clear(); colors.Clear();
            foreach (var pair in basis.floats) floats.Add(pair.Key, pair.Value);
            foreach (var pair in basis.colors) colors.Add(pair.Key, pair.Value);
        }
        public void SetFloat(string key, float value) { floats[key] = value; }
        public float GetFloat(string key) { float value; return floats.TryGetValue(key, out value) ? value : 0; }
        public void SetColor(string key, Color value) { colors[key] = value; }
        public Color GetColor(string key) { Color value; return colors.TryGetValue(key, out value) ? value : new Color(); }
    }
    public class Renderer : Object
    {
        private bool ownsMaterial;
        private Material assigned;
        public bool enabled = true;
        public int sortingLayerID, sortingOrder;
        public Material sharedMaterial { get { return assigned; } set { assigned = value; ownsMaterial = false; } }
        public Material material
        {
            get { if (!ownsMaterial) { assigned = new Material(assigned); ownsMaterial = true; } return assigned; }
        }
    }
    public class HeaderAttribute : Attribute { public HeaderAttribute(string label) { } }
}

namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { } }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }
    }
}

public class BraveBehaviour : MonoBehaviour
{
    private readonly List<IEnumerator> routines = new List<IEnumerator>();
    public tk2dSprite sprite { get { return gameObject.sharedBody; } }
    public AIBulletBank bulletBank = new AIBulletBank();
    public void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) routines.Add(routine); }
    public void AdvanceRoutines()
    { foreach (IEnumerator routine in new List<IEnumerator>(routines)) if (!routine.MoveNext()) routines.Remove(routine); }
    protected virtual void OnDestroy() { }
    protected virtual void Update() { }
}
public class tk2dSpriteDefinition { public int materialId; }
public class tk2dSpriteCollectionData : UnityEngine.Object
{
    public string spriteCollectionGUID;
    public tk2dSpriteCollectionData inst { get { return this; } }
    public tk2dSpriteDefinition[] spriteDefinitions;
    public Material[] materialInsts;
}
public class tk2dBaseSprite : Component
{
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_COMPLEX }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public bool ignoresTiltworldDepth, usesOverrideMaterial, IsPerpendicular, FlipX, FlipY;
    public float HeightOffGround;
    public Color color = new Color(1, 1, 1, 1);
    public int spriteId, depthUpdates, rotationRebuilds;
    public Vector3 scale = new Vector3(1, 1, 1);
    public tk2dSpriteCollectionData Collection;
    public Renderer renderer = new Renderer();
    public void SetSprite(tk2dSpriteCollectionData collection, int index)
    {
        Collection = collection; spriteId = index;
        renderer.sharedMaterial = collection.materialInsts[collection.spriteDefinitions[index].materialId];
    }
    public void UpdateZDepth()
    {
        depthUpdates++;
        if (!ignoresTiltworldDepth) transform.position = new Vector3(transform.position.x, transform.position.y, transform.position.y - HeightOffGround);
    }
    public void ForceRotationRebuild() { rotationRebuilds++; }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimation : UnityEngine.Object { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator : Component { public tk2dSpriteAnimation Library; }
public class CharacterAnimationRandomizer : Component { public tk2dSpriteAnimation[] AnimationLibraries; }
public static class BraveTime { public static float DeltaTime; }
public static class ShaderCache { public static Shader Acquire(string name) { return new Shader { name = name }; } }
public class SpawnManager { public static SpawnManager Instance = new SpawnManager(); public Transform VFX = new GameObject("VFX").transform; }
public class GameManager : BraveBehaviour
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
}
public enum PlayableCharacters { Marine, Convict, Pilot, CoopCultist }
public enum CustomSynergyType { DOWNERWELL, BLASTBOOTS }
public class PlayerController : BraveBehaviour
{
    public bool IsDodgeRolling;
    public PlayableCharacters characterIdentity;
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public tk2dSpriteAnimation AlternateCostumeLibrary;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Vector2 CenterPosition { get { return transform.position; } }
    public Action<PlayerController, Vector2> OnRollStarted;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return false; }
    public void DoPostProcessProjectile(Projectile projectile) { }
}
public class PlayerSpaceshipController : PlayerController { public tk2dSpriteAnimation TimefallCorpseLibrary; }
public class PassiveItem : BraveBehaviour
{
    protected PlayerController m_owner;
    protected bool m_pickedUp;
    public bool m_pickedUpThisRun;
    public virtual void Pickup(PlayerController player) { m_owner = player; m_pickedUp = true; player.passiveItems.Add(this); }
    public virtual DebrisObject Drop(PlayerController player) { player.passiveItems.Remove(this); return new DebrisObject { value = this }; }
}
public class DebrisObject { internal object value; public T GetComponent<T>() where T : class { return value as T; } }
public class Projectile : Component
{
    public Action<Projectile> OnDestruction;
    public object Shooter, Owner;
    public bool SpawnedFromNonChallengeItem;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public class SpeculativeRigidbody : UnityEngine.Object { public PixelCollider PrimaryPixelCollider = new PixelCollider(); }
public class PixelCollider { public int CollisionLayerIgnoreOverride; }
public enum CollisionLayer { EnemyBulletBlocker }
public static class CollisionMask { public static int LayerToMask(CollisionLayer layer) { return 1; } }
public class AIBulletBank
{
    public static int shots;
    public GameObject CreateProjectileFromBank(Vector2 position, float angle, string name)
    { shots++; GameObject result = new GameObject(name); result.AddComponent<Projectile>(); return result; }
}
public class ExplosionData { }
public static class Exploder { public static int calls; public static void Explode(Vector2 position, ExplosionData data, Vector2 direction, object callback, bool ignoreQueues) { calls++; } }
public static class BraveMathCollege { public static float Atan2Degrees(Vector2 vector) { return 0; } }
public static class BraveResources
{
    internal static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
    public static UnityEngine.Object Load(string path) { GameObject value; return prefabs.TryGetValue(path, out value) ? value : null; }
}
public static class CharacterSelectController { public static string GetCharacterPathFromIdentity(PlayableCharacters character) { return "Player_" + character; } }
public class BankMaskItem { public tk2dSpriteAnimation OverrideAnimLib; }
public class BulletArmorItem { public tk2dSpriteAnimation knightLibrary; }
public class RatBootsItem { public tk2dSpriteAnimation RatAnimationLibrary; }
public static class PickupObjectDatabase
{
    public static BankMaskItem mask = new BankMaskItem();
    public static BulletArmorItem armor = new BulletArmorItem();
    public static RatBootsItem rat = new RatBootsItem();
    public static object GetById(int id) { return id == 607 ? (object)mask : id == 160 ? (object)armor : rat; }
}

public partial class AfterImageTrailController
{
    private void SpawnNewShadow()
    {
        object previous;
        EtgMultiplayerPlugin.PlayerDownwellAfterImageSpawnPrefix(this, out previous);
        NativeSpawnNewShadow();
        EtgMultiplayerPlugin.PlayerDownwellAfterImageSpawnPostfix(this, previous);
    }
    public void LateUpdate()
    {
        NativeLateUpdate();
        EtgMultiplayerPlugin.PlayerDownwellAfterImageLatePostfix(this);
    }
    protected override void OnDestroy()
    {
        NativeOnDestroy();
        EtgMultiplayerPlugin.PlayerDownwellAfterImageDestroyPostfix(this);
    }
    internal tk2dSprite FixtureLastActive()
    { return m_activeShadows.Last == null ? null : m_activeShadows.Last.Value.sprite; }
}
public partial class DownwellBootsItem
{
    public override void Pickup(PlayerController player)
    {
        NativePickup(player);
        EtgMultiplayerPlugin.PlayerDownwellAfterImagePickupPostfix(this, player);
    }
    internal AfterImageTrailController FixtureController { get { return downwellAfterimage; } }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient;
        private byte mySlot;
        private uint currentEnvelopeBinding;
        private int hostFloorCounter = 1;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float GameplayHeartbeatInterval = FIXTURE_HEARTBEAT;
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private sealed class Peer { public int assignedSlot; public uint originBinding; public PeerHandle handle; }
        private Peer PlayerShotPeer(int slot) { Peer peer; return peers.TryGetValue(slot, out peer) ? peer : null; }
        private bool LocalVitalsReady() { return true; }
        private static tk2dSpriteAnimator PrefabBodyAnimator(GameObject prefab) { return prefab.GetComponent<tk2dSpriteAnimator>(); }
        private void SendWorldPacket(byte[] packet, PeerHandle destination) { sent.Add((byte[])packet.Clone()); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add((byte[])packet.Clone()); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding) { return (byte[])packet.Clone(); }
        private void SendTo(byte[] packet, PeerHandle destination) { sent.Add((byte[])packet.Clone()); }
        private sealed class World
        {
            internal EtgMultiplayerPlugin plugin;
            internal PlayerController player;
            internal DownwellBootsItem boots;
            internal void Activate() { Instance = plugin; GameManager.Instance.PrimaryPlayer = player; GameManager.Instance.IsLoadingLevel = false; }
        }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) failures++; Console.WriteLine((condition ? "PASS " : "FAIL ") + name); }
        private static tk2dSpriteCollectionData Collection(string guid, string textureName)
        {
            return new tk2dSpriteCollectionData { spriteCollectionGUID = guid,
                spriteDefinitions = new[] { new tk2dSpriteDefinition { materialId = 0 }, new tk2dSpriteDefinition { materialId = 1 } },
                materialInsts = new[] { new Material { mainTexture = new Texture { name = textureName + "0" }, shader = ShaderCache.Acquire("Brave/PlayerShader") },
                    new Material { mainTexture = new Texture { name = textureName + "1" }, shader = ShaderCache.Acquire("Brave/PlayerShader") } } };
        }
        private static tk2dSpriteAnimation Library(tk2dSpriteCollectionData collection)
        { return new tk2dSpriteAnimation { clips = new[] { new tk2dSpriteAnimationClip { frames = new[] { new tk2dSpriteAnimationFrame { spriteCollection = collection } } } } }; }
        private static void RegisterCollection(PlayableCharacters character, tk2dSpriteCollectionData collection)
        {
            GameObject prefab = new GameObject("resource-player");
            prefab.AddComponent<PlayerController>();
            prefab.AddComponent<tk2dSpriteAnimator>().Library = Library(collection);
            BraveResources.prefabs[CharacterSelectController.GetCharacterPathFromIdentity(character)] = prefab;
        }
        private static World New(byte slot, bool client, tk2dSpriteCollectionData collection)
        {
            World world = new World { plugin = new EtgMultiplayerPlugin { mySlot = slot, IsClient = client } };
            GameObject root = new GameObject("actual-player");
            world.player = root.AddComponent<PlayerController>();
            world.player.characterIdentity = PlayableCharacters.Marine;
            GameObject body = new GameObject("selected-player-body");
            body.transform.parent = root.transform;
            tk2dSprite sprite = body.AddComponent<tk2dSprite>();
            sprite.SetSprite(collection, 1);
            sprite.scale = new Vector3(1.25f, -1.5f, 1f);
            sprite.transform.localScale = new Vector3(2f, 3f, 1f);
            sprite.transform.position = new Vector3(.5f, 4f, -9f);
            sprite.transform.rotation = Quaternion.Euler(0, 0, 37f);
            root.sharedBody = sprite;
            world.Activate();
            return world;
        }
        private static AfterImageTrailController Equip(World world)
        {
            world.Activate();
            world.boots = new GameObject("actual-Gunboots").AddComponent<DownwellBootsItem>();
            world.boots.Pickup(world.player);
            AfterImageTrailController controller = world.boots.FixtureController;
            controller.Start();
            return controller;
        }
        private static void Step(World world, AfterImageTrailController controller, float delta, float distance)
        {
            world.Activate();
            Time.unscaledTime += delta;
            BraveTime.DeltaTime = delta;
            world.player.transform.position = new Vector3(world.player.transform.position.x + distance, 0, 0);
            if (controller.isActiveAndEnabled) controller.LateUpdate();
            world.plugin.TickPlayerDownwellAfterImage();
        }
        private static byte[] Last(World world) { return world.plugin.sent[world.plugin.sent.Count - 1]; }
        private static void Receive(World recipient, byte[] packet, byte slot, uint binding)
        {
            recipient.Activate();
            if (!recipient.plugin.peers.ContainsKey(slot)) recipient.plugin.peers[slot] = new Peer { assignedSlot = slot, originBinding = binding };
            recipient.plugin.currentEnvelopeBinding = binding;
            bool valid = PlayerDownwellAfterImageWire.Valid(packet, ProtocolRevision);
            Check(valid, "production-wire-valid-before-receive");
            if (valid) recipient.plugin.ReceivePlayerDownwellAfterImage(packet);
        }
        private static tk2dSprite Visual(World world, byte slot, uint instance)
        {
            DownwellView view;
            return world.plugin.downwellViews.TryGetValue(((ulong)slot << 32) | instance, out view) ? view.Visual.Sprite : null;
        }
        private static void Lifecycle()
        {
            tk2dSpriteCollectionData collection = Collection("body-native-A", "atlasA");
            RegisterCollection(PlayableCharacters.Marine, collection);
            World source = New(1, true, collection);
            AfterImageTrailController controller = Equip(source);
            Check(!controller.spawnShadows && controller.shadowTimeDelay == .05f && controller.shadowLifetime == .3f
                && controller.minTranslation == .05f && controller.dashColor.r == 1f && controller.OverrideImageShader.name == "Brave/Internal/DownwellAfterImage",
                "native-pickup-configures-real-controller");
            source.player.IsDodgeRolling = true;
            source.player.OnRollStarted(source.player, new Vector2(1, 0));
            int nativeShots = AIBulletBank.shots;
            Step(source, controller, .03f, .03f);
            Check(source.plugin.sent.Count == 0, "native-delay-and-translation-not-yet-met");
            Step(source, controller, .03f, .03f);
            byte[] initial = Last(source);
            PlayerDownwellAfterImageWire.Frame first = PlayerDownwellAfterImageWire.ReadValidated(initial);
            tk2dSprite native = controller.FixtureLastActive();
            Check(initial[4] == PlayerDownwellAfterImageWire.EventMessage && first.Generation == 1 && first.Slot == 1
                && first.CollectionGuid == collection.spriteCollectionGUID && first.Sprite == 1 && first.Material == 1,
                "native-spawn-to-capture-lifecycle-packet");
            Check(native != null && native.depthUpdates == 1 && first.Position.z == native.transform.position.z
                && first.Height == native.HeightOffGround && first.DashColor.r == 1 && first.Opacity == 1,
                "captured-shadow-final-material-and-post-depth-pose");
            World remote = New(2, true, collection);
            Receive(remote, initial, 1, 101);
            tk2dSprite visual = Visual(remote, 1, first.Instance);
            Check(visual != null && visual.gameObject != remote.player.gameObject && visual.Collection == collection
                && visual.spriteId == native.spriteId && visual.transform.position.z == native.transform.position.z
                && visual.depthUpdates == 0 && visual.ignoresTiltworldDepth,
                "receive-independent-shadow-preserves-source-z-no-depth-recalc");
            Check(visual.renderer.sharedMaterial.mainTexture == collection.materialInsts[1].mainTexture
                && visual.renderer.sharedMaterial.shader.name == "Brave/Internal/DownwellAfterImage"
                && visual.renderer.sharedMaterial.GetColor("_DashColor").r == 1f
                && visual.scale.y == native.scale.y && visual.transform.eulerAngles.z == native.transform.eulerAngles.z,
                "receive-actual-collection-material-pose");
            Check(AIBulletBank.shots == nativeShots && Exploder.calls == 0 && !remote.player.IsDodgeRolling,
                "receive-does-not-replay-roll-projectiles-or-explosion");
            source.Activate(); source.player.IsDodgeRolling = false; source.player.AdvanceRoutines();
            Step(source, controller, .1f, 0);
            byte[] faded = Last(source);
            Check(faded[4] == PlayerDownwellAfterImageWire.EventMessage
                && PlayerDownwellAfterImageWire.ReadValidated(faded).Opacity < 1,
                "native-stop-emission-still-fades-live-shadow");
            Step(source, controller, .01f, 0);
            byte[] state = Last(source);
            Check(state[4] == PlayerDownwellAfterImageWire.StateMessage, "native-active-unchanged-lifecycle-sends-state");
            Receive(remote, state, 1, 101);
            float newestOpacity = visual.renderer.sharedMaterial.GetFloat("_Opacity");
            Receive(remote, initial, 1, 101);
            Check(visual.renderer.sharedMaterial.GetFloat("_Opacity") == newestOpacity, "older-event-cannot-rewind-newer-state");
            Step(source, controller, .3f, 0);
            byte[] inactive = Last(source);
            PlayerDownwellAfterImageWire.Frame hidden = PlayerDownwellAfterImageWire.ReadValidated(inactive);
            Receive(remote, inactive, 1, 101);
            Check((hidden.Flags & PlayerDownwellAfterImageWire.Alive) != 0
                && (hidden.Flags & (PlayerDownwellAfterImageWire.Active | PlayerDownwellAfterImageWire.Visible)) == 0
                && Visual(remote, 1, first.Instance) == visual && !visual.renderer.enabled,
                "native-pool-inactive-hides-without-destroying");
            source.Activate(); source.player.IsDodgeRolling = true; source.player.OnRollStarted(source.player, new Vector2(1, 0));
            Step(source, controller, .06f, .1f);
            byte[] borrowed = Last(source);
            PlayerDownwellAfterImageWire.Frame reused = PlayerDownwellAfterImageWire.ReadValidated(borrowed);
            Receive(remote, borrowed, 1, 101);
            Check(controller.FixtureLastActive() == native && reused.Instance == first.Instance && reused.Generation == 2
                && Visual(remote, 1, first.Instance) == visual && visual.renderer.enabled,
                "native-pool-reborrow-increments-generation-preserves-instance");
            source.Activate(); controller.enabled = false;
            float frozen = reused.Remaining;
            Step(source, controller, GameplayHeartbeatInterval + .1f, 0);
            PlayerDownwellAfterImageWire.Frame disabled = PlayerDownwellAfterImageWire.ReadValidated(Last(source));
            Check(disabled.Remaining == frozen && (disabled.Flags & PlayerDownwellAfterImageWire.ControllerAlive) != 0,
                "disabled-controller-heartbeat-does-not-advance-native-timer");
            controller.enabled = true;
            source.player.IsDodgeRolling = false; source.player.AdvanceRoutines();
            Step(source, controller, .06f, 0);
            PlayerDownwellAfterImageWire.Frame reenabled = PlayerDownwellAfterImageWire.ReadValidated(Last(source));
            Check(reenabled.Remaining < frozen && reenabled.Instance == first.Instance, "reenabled-native-lateupdate-resumes-same-shadow");
            source.Activate(); source.boots.Drop(source.player); UnityEngine.Object.FlushDestroy();
            source.plugin.TickPlayerDownwellAfterImage();
            byte[] ended = Last(source);
            PlayerDownwellAfterImageWire.Frame dropped = PlayerDownwellAfterImageWire.ReadValidated(ended);
            Receive(remote, ended, 1, 101);
            Check((dropped.Flags & PlayerDownwellAfterImageWire.ControllerAlive) == 0
                && (dropped.Flags & PlayerDownwellAfterImageWire.NativeDestroyed) == 0 && native != null && visual.renderer.enabled,
                "native-drop-controller-ended-shadow-remains-alive");
            source.Activate(); UnityEngine.Object.Destroy(native.gameObject); UnityEngine.Object.FlushDestroy();
            source.plugin.TickPlayerDownwellAfterImage();
            byte[] destroyed = Last(source);
            Receive(remote, destroyed, 1, 101);
            Check(PlayerDownwellAfterImageWire.ReadValidated(destroyed).Flags == PlayerDownwellAfterImageWire.NativeDestroyed
                && Visual(remote, 1, first.Instance) == null, "native-sprite-destroyed-terminal-clears-remote");
            source.Activate(); source.plugin.TickPlayerDownwellAfterImage();
            Check(source.plugin.downwellSources.Count == 0, "ended-controller-retires-after-last-shadow-destroyed");
        }
        private static void CollectionAndDisconnect()
        {
            tk2dSpriteCollectionData original = Collection("native-original", "original");
            tk2dSpriteCollectionData alternate = Collection("native-alternate", "alternate");
            RegisterCollection(PlayableCharacters.Marine, original);
            BraveResources.prefabs["Player_Marine"].GetComponent<PlayerController>().AlternateCostumeLibrary = Library(alternate);
            World source = New(1, true, alternate);
            AfterImageTrailController controller = Equip(source);
            source.player.IsDodgeRolling = true; source.player.OnRollStarted(source.player, new Vector2(1, 0));
            Step(source, controller, .06f, .1f);
            byte[] packet = Last(source);
            PlayerDownwellAfterImageWire.Frame frame = PlayerDownwellAfterImageWire.ReadValidated(packet);
            World receiver = New(2, true, original);
            Receive(receiver, packet, 1, 101);
            Check(Visual(receiver, 1, frame.Instance).Collection == alternate && receiver.player.sprite.Collection == original,
                "exact-source-collection-resolves-alt-not-current-ghost-body");
            receiver.Activate(); receiver.plugin.ClearPlayerDownwellAfterImageSlot(1);
            Check(Visual(receiver, 1, frame.Instance) == null && receiver.plugin.downwellViews.Count == 0,
                "slot-disconnect-clears-owned-visuals");
            receiver.plugin.peers[1] = new Peer { assignedSlot = 1, originBinding = 202 };
            receiver.plugin.currentEnvelopeBinding = 101;
            receiver.plugin.ReceivePlayerDownwellAfterImage(packet);
            Check(receiver.plugin.downwellViews.Count == 0, "slot-reuse-rejects-old-binding");
            receiver.plugin.currentEnvelopeBinding = 202;
            receiver.plugin.ReceivePlayerDownwellAfterImage(packet);
            Check(receiver.plugin.downwellViews.Count == 1, "new-binding-can-own-new-slot-namespace");
            receiver.plugin.ClearPlayerDownwellAfterImage();
            Check(receiver.plugin.downwellViews.Count == 0 && receiver.plugin.downwellCollections.Count == 0,
                "floor-session-clear-removes-views-and-collection-cache");
        }
        private static void RetirementAllocation()
        {
            World source = New(0, false, Collection("downwell-retire-pressure", "retire"));
            AfterImageTrailController active = Equip(source);
            var first = new GameObject("ended-source-first").AddComponent<AfterImageTrailController>();
            var second = new GameObject("ended-source-second").AddComponent<AfterImageTrailController>();
            var firstSource = new DownwellSource { Controller = first, Owner = source.player, Ended = true };
            var secondSource = new DownwellSource { Controller = second, Owner = source.player, Ended = true };
            Action sweep = delegate {
                source.plugin.downwellSources.Add(first, firstSource);
                source.plugin.downwellSources.Add(second, secondSource);
                source.plugin.TickPlayerDownwellAfterImage();
            };
            for (int tick = 0; tick < 200; tick++) sweep();
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int tick = 0; tick < 10000; tick++) sweep();
            long bytes = allocated() - before;
            Console.WriteLine("DOWNWELL_RETIREMENT ticks=10000 sources_per_tick=2 bytes=" + bytes);
            Check(bytes == 0 && source.plugin.downwellSources.Count == 1 && source.plugin.downwellSources.ContainsKey(active)
                && source.plugin.sent.Count == 0, "repeated-source-retirement-keeps-active-source-without-allocating");
        }

        public static int Main()
        {
            Lifecycle();
            CollectionAndDisconnect();
            World source = New(0, false, Collection("downwell-pressure", "pressure"));
            AfterImageTrailController controller = Equip(source);
            source.player.IsDodgeRolling = true;
            source.player.OnRollStarted(source.player, new Vector2(1, 0));
            Step(source, controller, .03f, .03f);
            Step(source, controller, .03f, .03f);
            DownwellSource tracked = source.plugin.downwellSources[controller];
            Check(tracked.Shadows.Count > 0, "downwell-pressure-has-native-shadows");
            for (int tick = 0; tick < 200; tick++)
                source.plugin.TickPlayerDownwellAfterImage();
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            int sentCount = source.plugin.sent.Count;
            long before = allocated();
            for (int tick = 0; tick < 10000; tick++)
                source.plugin.TickPlayerDownwellAfterImage();
            long bytes = allocated() - before;
            Console.WriteLine("DOWNWELL_TRACKING ticks=10000 bytes=" + bytes);
            Check(bytes == 0 && source.plugin.sent.Count == sentCount, "downwell-source-retirement-sweep-no-garbage");
            RetirementAllocation();
            Console.WriteLine("PLAYER_DOWNWELL_NATIVE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
