// Offline CLR test fixture for PR11 (custom shadow character appearance fallback).
// Runs the actual ghost creation, costume/animation/color replay and hidden gun rig
// members against offline scene/tk2d boundaries (see CompatShadowCharacterVisualTests.cs).
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib
{
    static class AccessTools
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, All); }
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static explicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); }
        public static Vector2 operator /(Vector2 v,float s) { return new Vector2(v.x/s,v.y/s); }
        public static Vector2 ClampMagnitude(Vector2 v,float maximum) { return v; } // stationary test poses
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero;
        public static Vector3 operator -(Vector3 a,Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
        public string ToString(string format) { return ToString(); }
    }

    public class Object
    {
        public string name;
        public bool destroyed;

        public static bool operator ==(Object a, Object b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (ReferenceEquals(a, null)) return b.destroyed;
            if (ReferenceEquals(b, null)) return a.destroyed;
            return a.destroyed && b.destroyed;
        }

        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }

        public static int InstantiateCount;
        public static readonly List<GameObject> DestroyedObjects = new List<GameObject>();
        public static readonly List<Component> DestroyedComponents = new List<Component>();

        public static GameObject Instantiate(GameObject prefab)
        {
            if (prefab == null) return null;
            InstantiateCount++;
            return prefab.CloneForFixture();
        }

        public static void Destroy(GameObject go)
        {
            if (go == null) return;
            go.destroyed = true;
            DestroyedObjects.Add(go);
        }

        public static void Destroy(Component c)
        {
            if (c == null) return;
            c.destroyed = true;
            DestroyedComponents.Add(c);
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
    }

    public partial class Transform : Component
    {
        public Vector3 position;
    }

    public partial class Renderer : Component
    {
        public bool enabled = true;
    }

    public partial class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public PlayerController playerController;
        public readonly List<AkAudioListener> listeners = new List<AkAudioListener>();
        public readonly List<Renderer> renderers = new List<Renderer>();
        public string sourcePrefabTag;

        public GameObject(string name)
        {
            this.name = name;
            this.sourcePrefabTag = name;
            this.transform.gameObject = this;
        }

        public T GetComponent<T>() where T : class
        {
            return VisualComponent<T>();
        }

        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            return VisualComponentsInChildren<T>().ToArray();
        }

        public GameObject CloneForFixture()
        {
            if (onClone != null) onClone();
            GameObject clone = new GameObject(this.name);
            clone.sourcePrefabTag = this.sourcePrefabTag;
            if (this.playerController != null)
            {
                PlayerController pc = new PlayerController();
                pc.gameObject = clone;
                pc.characterIdentity = this.playerController.characterIdentity;
                pc.enabled = true;
                pc.stats = new PlayerStats();
                pc.stats.BaseStatValues.Add(1.0f);
                pc.stats.BaseStatValues.Add(7.0f);
                pc.healthHaver = new HealthHaver { gameActor = pc };
                pc.minimapIconPrefab = playerController.minimapIconPrefab;
                pc.AlternateCostumeLibrary = playerController.AlternateCostumeLibrary;
                pc.specRigidbody = new SpeculativeRigidbody();
                pc.sprite = new tk2dBaseSprite();
                clone.playerController = pc;
            }
            for (int i = 0; i < this.listeners.Count; i++)
                clone.listeners.Add(new AkAudioListener { gameObject = clone });
            for (int i = 0; i < this.renderers.Count; i++)
                clone.renderers.Add(new Renderer { gameObject = clone, enabled = true });
            CloneVisualChildrenInto(clone);
            return clone;
        }
    }

    public static class Mathf
    {
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static int Abs(int v) { return Math.Abs(v); }
        public static float Min(float a, float b) { return Math.Min(a,b); }
        public static int Clamp(int v, int min, int max) { return Math.Min(max,Math.Max(v,min)); }
        public static float Clamp(float v,float min,float max) { return Math.Min(max,Math.Max(v,min)); }
        public static float Round(float n) { return (float)Math.Round(n); }
        public static int FloorToInt(float n) { return (int)Math.Floor(n); }
    }

    public static class Time
    {
        public static int frameCount = 1;
        public static float unscaledTime = 1;
    }
}

public enum PlayableCharacters
{
    Pilot = 0,
    Convict = 1,
    Robot = 2,
    Ninja = 3,
    Cosmonaut = 4,
    Soldier = 5,
    Guide = 6,
    CoopCultist = 7,
    Bullet = 8,
    Eevee = 9,
    Gunslinger = 10
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static IntVector2 Zero = new IntVector2(0, 0);
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x == b.x && a.y == b.y; }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a == b); }
    public override bool Equals(object o) { return o is IntVector2 && ((IntVector2)o) == this; }
    public override int GetHashCode() { return (x * 397) ^ y; }
}

public struct Position
{
    public float UnitX;
    public float UnitY;
}

public class AkAudioListener : Component { }
public class StatModifier { }
public class PlayerItem { }
public class PassiveItem
{
    public static Dictionary<PlayerController, Dictionary<Type, int>> ActiveFlagItems;
}

public class PlayerConsumables
{
    public bool initialized;
    public void Initialize() { initialized = true; }
}

public class PlayerStats
{
    public List<float> BaseStatValues = new List<float>();
    public List<float> StatValues;
}

public class HealthHaver : Behaviour
{
    public AIActor aiActor { get { return gameActor as AIActor; } }
    public GameActor gameActor;
    public float maxHealth;
    public float currentHealth;
    public bool IsVulnerable = true;
    public bool PreventAllDamage;
    public void SetHealthMaximum(float v) { maxHealth = v; }
    public float GetMaxHealth() { return maxHealth; }
    public void ForceSetCurrentHealth(float v) { currentHealth = v; }
}

public class SpeculativeRigidbody : Behaviour
{
    public Position m_position;
    public Position Position { get { return m_position; } }
    public bool CollideWithOthers = true;
    public bool CollideWithTileMap = true;
    public bool initialized;
    public bool colliderPositionsUpdated;
    public Action<SpeculativeRigidbody, Vector2, IntVector2> OnPostRigidbodyMovement;

    public void Initialize() { initialized = true; }
    public void UpdateColliderPositions() { colliderPositionsUpdated = true; }
}

public class PhysicsEngine
{
    public static bool HasInstance = true;
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public readonly HashSet<SpeculativeRigidbody> Deregistered = new HashSet<SpeculativeRigidbody>();
    public void Deregister(SpeculativeRigidbody body) { Deregistered.Add(body); }
}

public partial class tk2dBaseSprite : MonoBehaviour
{
    public bool FlipX;
}

public class Gun : Component
{
    public void CeaseAttack(bool force, object target) { }
}

public class GunInventory
{
    public PlayerController owner;
    public int maxGuns;
    public GunInventory(PlayerController owner) { this.owner = owner; }
}

public class AIActor : GameActor { }
public class GameActor : MonoBehaviour
{
    public string ActorName;
}

public class PlayerController : GameActor
{
    public int PlayerIDX;
    public PlayableCharacters characterIdentity;
    public bool IsStealthed, IsPetting, IsUsingAlternateCostume;
    public List<PassiveItem> passiveItems;
    public List<PlayerItem> activeItems;
    public List<int> ActiveExtraSynergies;
    public List<StatModifier> ownerlessStatModifiers;
    public PlayerConsumables carriedConsumables;
    public PlayerStats stats;
    public GunInventory inventory;
    public HealthHaver healthHaver;
    public SpeculativeRigidbody specRigidbody;
    public tk2dBaseSprite sprite;
    public RoomHandler m_currentRoom;
    public GameObject minimapIconPrefab;
    public tk2dSpriteAnimation AlternateCostumeLibrary;
    public tk2dSpriteAnimator spriteAnimator { get { return sprite.GetComponent<tk2dSpriteAnimator>(); } }
}

public class Projectile : UnityEngine.Object
{
    public T GetComponent<T>() where T : class { return null; }
}

public class BeamController : UnityEngine.Object { }
public class RoomHandler { }
public class Dungeon
{
    public Dungeon data;
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return null; }
}

public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon;
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer;
}

public static class CharacterSelectController
{
    public static readonly List<int> RequestedIdentities = new List<int>();
    public static int InvalidEnumCalls;

    public static string GetCharacterPathFromIdentity(PlayableCharacters id)
    {
        int raw = (int)id;
        RequestedIdentities.Add(raw);
        if (raw < 0 || raw > 10)
        {
            InvalidEnumCalls++;
            return null;
        }
        return "PlayerVanilla_" + id.ToString();
    }
}

public static class BraveResources
{
    public static readonly Dictionary<string, GameObject> Table = new Dictionary<string, GameObject>(StringComparer.Ordinal);
    public static readonly List<string> LoadedPaths = new List<string>();

    public static UnityEngine.Object Load(string path)
    {
        LoadedPaths.Add(path);
        GameObject found;
        return path != null && Table.TryGetValue(path, out found) ? found : null;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public sealed partial class Peer
        {
            public int assignedSlot = 1;
            public byte charIdentity;
            public byte presClip, presFrame;
            public float presSprX;
            public bool remoteAltCostume, hasRemoteOverrideColor, hasRemoteFlatColor, remoteOverrideColorShown, remoteFlatColorShown;
            public Color remoteOverrideColor, remoteFlatColor, remoteOverrideColorShownValue, remoteFlatColorShownValue;
            public Vector3 lastPos;
            public byte remoteGunState;
            public byte remotePhase;
            public bool presGunPlayed;
            public bool presFlip;
            public ushort presGunId = NoRemoteGun;
            public ushort remoteGunId = NoRemoteGun;
            public ushort presGunAngle;
            public ushort remoteGunAngle;
            public ushort remoteOperationId;
            public Vector2 presGunOffset;
            public Vector2 remoteGunOffset;
        }

        private const ushort NoRemoteGun = 0xFFFF;
        private const byte PhaseIdle = 0;
        private const byte PhaseFire = 1;
        private const byte PhaseCharge = 2;
        private const byte PhaseSlash = 3;
        private const byte PhaseThrownOut = 4;

        private struct RemoteSecondarySample
        {
            public bool present;
            public byte state;
            public byte phase;
            public ushort angle;
            public ushort operationId;
            public Vector2 offset;
        }

        private sealed class RemoteWeaponDescriptor
        {
            public ushort gunId = NoRemoteGun;
            public ushort secondaryGunId = NoRemoteGun;
            public Vector2 handAnchor;
            public Vector2 secondaryHandAnchor;
        }

        private object pickupWireMap;
        private static class CompatBeamRelayPolicy
        {
            public static bool CanDriveShadowPostMovement(object map, bool hasActive, int activeId, bool hasSec, int secId) { return false; }
        }

        private sealed class BoolSwitch
        {
            public bool Value = true;
        }

        private BoolSwitch cfgShadowPlayerGuns = new BoolSwitch();
        private bool ghostWantsShip;
        private bool GhostWantsShip() { return ghostWantsShip; }
        private readonly Dictionary<int, RemoteSecondarySample> remoteSecondarySamples = new Dictionary<int, RemoteSecondarySample>();
        private RemoteWeaponDescriptor DescriptorFor(int slot) { return null; }
        private static readonly FieldInfo ShadowCurrentRoomField = AccessTools.Field(typeof(PlayerController), "m_currentRoom");
        private static void PruneDeadShadowObjects() { }
        private void EquipShadowGun(ShadowPeerRig rig, ushort gunId, bool secondary)
        {
            if (secondary) rig.secondaryGunId = gunId;
            else rig.activeGunId = gunId;
        }
        private void DriveShadowGun(ShadowPeerRig rig, Gun gun, ref bool wasFiring,
            Vector3 ghostPos, ushort aimQuant, Vector2 handOffset, bool wantFire) { }
        private void DriveShadowGun(int slot, ShadowPeerRig rig, Gun gun, ref bool wasFiring, ref ushort lastShot,
            Vector3 ghostPos, ushort aimQuant, Vector2 handOffset, byte state, byte phase, ushort operationId) { }

        private static GameObject MakeCharacterPrefab(string tag, PlayableCharacters id, bool withPlayerController)
        {
            GameObject prefab = new GameObject(tag);
            if (withPlayerController)
            {
                PlayerController pc = new PlayerController();
                pc.gameObject = prefab;
                pc.characterIdentity = id;
                prefab.playerController = pc;
                AddVisuals(prefab,(int)id);
            }
            prefab.listeners.Add(new AkAudioListener { gameObject = prefab });
            prefab.renderers.Add(new Renderer { gameObject = prefab, enabled = true });
            prefab.renderers.Add(new Renderer { gameObject = prefab, enabled = true });
            return prefab;
        }

        private static void ResetWorld()
        {
            BraveResources.Table.Clear();
            BraveResources.LoadedPaths.Clear();
            CharacterSelectController.RequestedIdentities.Clear();
            CharacterSelectController.InvalidEnumCalls = 0;
            UnityEngine.Object.InstantiateCount = 0;
            UnityEngine.Object.DestroyedObjects.Clear();
            UnityEngine.Object.DestroyedComponents.Clear();
            PhysicsEngine.Instance.Deregistered.Clear();
            shadowPlayerSet.Clear();
            shadowProjectiles.Clear();
            shadowBeams.Clear();
            shadowEffectFrames.Clear();
            creatingShadowPlayer = false;
            shadowActionDepth = 0;
            shadowEffectDepth = 0;
            PassiveItem.ActiveFlagItems = null;
#if HAS_COMPAT_SHADOW_CHAR
            CompatApi.ShadowCharacters.Clear();
#endif
            for (int i = 0; i <= 10; i++)
            {
                PlayableCharacters c = (PlayableCharacters)i;
                BraveResources.Table["PlayerVanilla_" + c.ToString()] =
                    MakeCharacterPrefab("VanillaPrefab_" + c.ToString(), c, true);
            }
            BraveResources.Table["PlayerCoopShip"] = MakeCharacterPrefab("CoopShip", PlayableCharacters.Pilot, true);
            GameManager.Instance.PrimaryPlayer = BraveResources.Table["PlayerVanilla_Guide"].CloneForFixture().playerController;
        }

        private static int passed;
        private static int failed;

        private static void Check(string name, Func<string> test)
        {
            ResetWorld();
            try
            {
                string err = test();
                if (err == null)
                {
                    passed++;
                    Console.WriteLine("PASS " + name);
                }
                else
                {
                    failed++;
                    Console.WriteLine("FAIL " + name + " :: " + err);
                }
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine("FAIL " + name + " :: EXCEPTION " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static string AssertNeutralized(ShadowPeerRig rig, byte expectedIdentity)
        {
            if (rig == null || rig.pc == null || rig.root == null) return "rig/pc/root is null";
            if (rig.charIdentity != expectedIdentity) return "rig.charIdentity=" + rig.charIdentity + " expected=" + expectedIdentity;
            if (rig.pc.characterIdentity != PlayableCharacters.Pilot) return "custom gun owner must remain Pilot";
            if (!IsShadowPlayer(rig.pc)) return "pc not in shadowPlayerSet";
            if (rig.pc.enabled) return "pc.enabled must be false";
            if (rig.pc.ActorName != ShadowPlayerActorName) return "unexpected ActorName=" + rig.pc.ActorName;
            if (ShadowPlayerStartPrefix(rig.pc)) return "StartPrefix must suppress shadow player Start";
            if (ShadowPlayerRecalculateStatsPrefix(rig.pc.stats, rig.pc)) return "RecalculateStatsPrefix must suppress shadow player stats";
            if (rig.pc.stats.StatValues == null || rig.pc.stats.StatValues.Count != 2) return "base stats not copied";
            if (rig.pc.healthHaver.aiActor != null) return "PlayerController is not an AIActor";
            if (!ShadowPlayerSuppressesDamage(rig.pc.healthHaver, "enemy")) return "damage not suppressed on shadow player";
            if (ShadowPlayerSuppressesDamage(new HealthHaver { gameActor = new AIActor() }, "enemy") ||
                ShadowPlayerSuppressesDamage(new HealthHaver { gameActor = GameManager.Instance.PrimaryPlayer }, "enemy"))
                return "unrelated enemy or local player damage suppressed";
            if (rig.pc.healthHaver.IsVulnerable) return "healthHaver.IsVulnerable must be false";
            if (!rig.pc.healthHaver.PreventAllDamage) return "healthHaver.PreventAllDamage must be true";
            if (rig.pc.healthHaver.enabled) return "healthHaver.enabled must be false";
            if (rig.pc.specRigidbody.CollideWithOthers) return "specRigidbody.CollideWithOthers must be false";
            if (rig.pc.specRigidbody.CollideWithTileMap) return "specRigidbody.CollideWithTileMap must be false";
            if (rig.pc.specRigidbody.enabled) return "specRigidbody.enabled must be false";
            if (!PhysicsEngine.Instance.Deregistered.Contains(rig.pc.specRigidbody)) return "specRigidbody not deregistered";
            foreach (Renderer renderer in rig.root.GetComponentsInChildren<Renderer>(true))
                if (renderer.enabled) return "renderer still enabled on " + renderer.gameObject.name;
            for (int i = 0; i < rig.root.listeners.Count; i++)
                if (!rig.root.listeners[i].destroyed) return "listener[" + i + "] not destroyed";
            if (creatingShadowPlayer || shadowActionDepth != 0) return "shadow creation depth leaked";
            if (ShadowPlayerOnDestroyPrefix(rig.pc)) return "OnDestroyPrefix must suppress native OnDestroy";
            if (IsShadowPlayer(rig.pc)) return "OnDestroyPrefix must remove pc from shadowPlayerSet";
            return null;
        }

        public static int Main(string[] args)
        {
            string filter = args != null && args.Length > 0 ? args[0] : "all";

            VisibleCases();
            // 1. Positive: Vanilla 0..10 keep original path
            Check("vanilla-all-0-to-10-original-path", delegate
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                GameObject ghost = new GameObject("ghost");
                for (byte id = 0; id <= 10; id++)
                {
                    Peer p = new Peer { assignedSlot = (byte)(id + 1), charIdentity = id };
                    ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, ghost);
                    if (rig == null) return "null rig for vanilla id=" + id;
                    string expectedTag = "VanillaPrefab_" + ((PlayableCharacters)id).ToString();
                    if (rig.root.sourcePrefabTag != expectedTag)
                        return "id=" + id + " got=" + rig.root.sourcePrefabTag + " expected=" + expectedTag;
                    if (p.charIdentity != id) return "p.charIdentity mutated for id=" + id;
                    if (rig.charIdentity != id) return "rig.charIdentity mismatch for id=" + id;
                    if ((int)rig.pc.characterIdentity != id) return "pc.characterIdentity mismatch for id=" + id;
                }
                if (CharacterSelectController.InvalidEnumCalls != 0) return "invalid enum calls=" + CharacterSelectController.InvalidEnumCalls;
                return null;
            });

            // 2. Positive: Vanilla slot cannot be hijacked by registration
            Check("vanilla-cannot-be-hijacked", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject custom = MakeCharacterPrefab("HijackSoldier", PlayableCharacters.Soldier, true);
                if (CompatApi.RegisterShadowCharacterPrefab((int)PlayableCharacters.Soldier, custom))
                    return "RegisterShadowCharacterPrefab accepted vanilla Soldier";
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 2, charIdentity = (byte)PlayableCharacters.Soldier };
                ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, new GameObject("ghost"));
                if (rig == null || rig.root.sourcePrefabTag != "VanillaPrefab_Soldier")
                    return "Soldier did not keep vanilla prefab";
                return null;
#endif
            });

            // 3. Positive: Vanilla missing resource falls back to Pilot while preserving identity
            Check("vanilla-missing-resource-fallback", delegate
            {
                BraveResources.Table.Remove("PlayerVanilla_Ninja");
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 2, charIdentity = (byte)PlayableCharacters.Ninja };
                ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, new GameObject("ghost"));
                if (rig == null) return "expected fallback rig when Ninja resource missing";
                if (rig.root.sourcePrefabTag != "VanillaPrefab_Pilot")
                    return "expected Pilot fallback, got=" + rig.root.sourcePrefabTag;
                if (p.charIdentity != (byte)PlayableCharacters.Ninja || rig.charIdentity != (byte)PlayableCharacters.Ninja)
                    return "real identity not preserved";
                if (rig.pc.characterIdentity != PlayableCharacters.Pilot)
                    return "fallback gun owner is not Pilot";
                return null;
            });

            // The registered template must never become an instantiated gun owner.
            Check("custom-registered-gun-rig-never-runs-template", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                byte[] ids = new byte[] { 11, 42, 254 };
                int awakes = 0;
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                GameObject ghost = new GameObject("ghost");
                for (int i = 0; i < ids.Length; i++)
                {
                    byte id = ids[i];
                    string tag = "CustomPrefab_" + id;
                    GameObject custom = MakeCharacterPrefab(tag, (PlayableCharacters)id, true);
                    custom.onClone = delegate { awakes++; };
                    if (!CompatApi.RegisterShadowCharacterPrefab(id, custom))
                        return "failed to register custom id=" + id;
                    GameObject queried;
                    if (!CompatApi.TryGetShadowCharacterPrefab(id, out queried) || !ReferenceEquals(queried, custom))
                        return "TryGetShadowCharacterPrefab mismatch for id=" + id;

                    Peer p = new Peer { assignedSlot = (byte)(i + 1), charIdentity = id };
                    ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, ghost);
                    if (rig == null) return "null rig for registered custom id=" + id;
                    if (awakes != 0) return "registered clone callback fired " + awakes + " times; owner=" + rig.root.sourcePrefabTag;
                    if (rig.root.sourcePrefabTag != "VanillaPrefab_Pilot" || rig.pc.characterIdentity != PlayableCharacters.Pilot)
                        return "wrong hidden gun owner for " + id;
                    if (p.charIdentity != id || rig.charIdentity != id)
                        return "real custom identity lost for id=" + id;
                }
                if (CharacterSelectController.InvalidEnumCalls != 0)
                    return "GetCharacterPathFromIdentity called with invalid enum";
                return null;
#endif
            });

            // 5. Positive: Idempotent re-registration of same prefab
            Check("custom-registered-idempotent", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject custom = MakeCharacterPrefab("Custom42", (PlayableCharacters)42, true);
                if (!CompatApi.RegisterShadowCharacterPrefab(42, custom)) return "first register failed";
                if (!CompatApi.RegisterShadowCharacterPrefab(42, custom)) return "idempotent register failed";
                GameObject got;
                if (!CompatApi.TryGetShadowCharacterPrefab(42, out got) || !ReferenceEquals(got, custom))
                    return "TryGet failed after idempotent register";
                return null;
#endif
            });

            // 6. Positive: Registered custom character TickShadowPlayer does not thrash
            Check("custom-registered-tick-no-thrash", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject custom = MakeCharacterPrefab("Custom42", (PlayableCharacters)42, true);
                CompatApi.RegisterShadowCharacterPrefab(42, custom);
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 2, charIdentity = 42 };
                GameObject ghost = new GameObject("ghost");
                for (int frame = 0; frame < 5; frame++)
                {
                    Time.frameCount = frame + 1;
                    plugin.TickShadowPlayer(p, ghost);
                }
                if (UnityEngine.Object.InstantiateCount != 1)
                    return "expected 1 instantiation across 5 ticks, got=" + UnityEngine.Object.InstantiateCount;
                ShadowPeerRig rig;
                if (!plugin.shadowPeers.TryGetValue(2, out rig) || rig.charIdentity != 42)
                    return "rig missing or identity altered";
                return null;
#endif
            });

            // 7. Positive: Unregistered custom >10 falls back to vanilla Pilot shell & preserves identity
            Check("custom-unregistered-falls-back-to-vanilla-shell", delegate
            {
                byte[] ids = new byte[] { 11, 77, 200, 254 };
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                GameObject ghost = new GameObject("ghost");
                for (int i = 0; i < ids.Length; i++)
                {
                    byte id = ids[i];
                    Peer p = new Peer { assignedSlot = (byte)(i + 1), charIdentity = id };
                    ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, ghost);
                    if (rig == null) return "null rig for unregistered custom id=" + id;
                    if (rig.root.sourcePrefabTag != "VanillaPrefab_Pilot")
                        return "id=" + id + " expected VanillaPrefab_Pilot, got=" + rig.root.sourcePrefabTag;
                    if (p.charIdentity != id) return "p.charIdentity mutated for id=" + id;
                    if (rig.charIdentity != id) return "rig.charIdentity lost for id=" + id;
                    if (rig.pc.characterIdentity != PlayableCharacters.Pilot) return "gun owner is not Pilot for " + id;
                }
                if (CharacterSelectController.InvalidEnumCalls != 0)
                    return "GetCharacterPathFromIdentity called with invalid enum";
                return null;
            });

            // 8. Positive: Unregistered custom character TickShadowPlayer does not thrash & handles identity change
            Check("custom-unregistered-tick-no-thrash", delegate
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 3, charIdentity = 77 };
                GameObject ghost = new GameObject("ghost");
                for (int frame = 0; frame < 5; frame++)
                {
                    Time.frameCount = frame + 1;
                    plugin.TickShadowPlayer(p, ghost);
                }
                if (UnityEngine.Object.InstantiateCount != 1)
                    return "expected 1 instantiation across 5 ticks, got=" + UnityEngine.Object.InstantiateCount;
                ShadowPeerRig firstRig = plugin.shadowPeers[3];
                if (firstRig.charIdentity != 77) return "firstRig.charIdentity=" + firstRig.charIdentity;

                // Switch to another custom identity -> cleanly rebuilds once with new identity
                p.charIdentity = 78;
                plugin.TickShadowPlayer(p, ghost);
                if (UnityEngine.Object.InstantiateCount != 2)
                    return "expected 2 instantiations after identity change, got=" + UnityEngine.Object.InstantiateCount;
                if (!firstRig.root.destroyed) return "old rig root not destroyed on identity change";
                if (plugin.shadowPeers[3].charIdentity != 78) return "new rig charIdentity mismatch";
                return null;
            });

            // 9. Positive: Full shadow neutralization on registered custom character
            Check("shadow-neutralization-registered-custom", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject custom = MakeCharacterPrefab("Custom42", (PlayableCharacters)42, true);
                CompatApi.RegisterShadowCharacterPrefab(42, custom);
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 2, charIdentity = 42 };
                ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, new GameObject("ghost"));
                return AssertNeutralized(rig, 42);
#endif
            });

            // 10. Positive: Full shadow neutralization on unregistered fallback custom character
            Check("shadow-neutralization-fallback-custom", delegate
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 2, charIdentity = 77 };
                ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, new GameObject("ghost"));
                return AssertNeutralized(rig, 77);
            });

            // 11. Positive: Disabled / ship / null guards still return null
            Check("shadow-disabled-or-ship-or-null-guard", delegate
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 1, charIdentity = 77 };
                GameObject ghost = new GameObject("ghost");
                if (plugin.CreateShadowPeerRig(null, ghost) != null) return "null peer should return null";
                if (plugin.CreateShadowPeerRig(p, null) != null) return "null ghost should return null";
                plugin.ghostWantsShip = true;
                if (plugin.CreateShadowPeerRig(p, ghost) != null) return "ship mode should return null";
                plugin.ghostWantsShip = false;
                plugin.cfgShadowPlayerGuns.Value = false;
                if (plugin.CreateShadowPeerRig(p, ghost) != null) return "disabled switch should return null";
                if (UnityEngine.Object.InstantiateCount != 0) return "guard paths must not instantiate";
                return null;
            });

            // 12. Negative: Reject negative character IDs in registration & query
            Check("reject-negative-character-id-registration", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject valid = MakeCharacterPrefab("ValidCustom", (PlayableCharacters)42, true);
                if (CompatApi.RegisterShadowCharacterPrefab(-1, valid)) return "accepted -1";
                if (CompatApi.RegisterShadowCharacterPrefab(int.MinValue, valid)) return "accepted int.MinValue";
                GameObject got;
                if (CompatApi.TryGetShadowCharacterPrefab(-1, out got) || got != null) return "TryGet accepted -1";
                return null;
#endif
            });

            // 13. Negative: Reject vanilla 0..10 in registration & query
            Check("reject-vanilla-character-id-registration", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject valid = MakeCharacterPrefab("ValidCustom", (PlayableCharacters)42, true);
                for (int id = 0; id <= 10; id++)
                {
                    if (CompatApi.RegisterShadowCharacterPrefab(id, valid)) return "accepted vanilla id=" + id;
                    GameObject got;
                    if (CompatApi.TryGetShadowCharacterPrefab(id, out got) || got != null) return "TryGet accepted vanilla id=" + id;
                }
                return null;
#endif
            });

            // 14. Neither the unknown sentinel nor out-of-byte values can register.
            Check("reject-over-byte-character-id-registration", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject valid = MakeCharacterPrefab("ValidCustom", (PlayableCharacters)42, true);
                if (CompatApi.RegisterShadowCharacterPrefab(255, valid)) return "accepted unknown sentinel 255";
                if (CompatApi.RegisterShadowCharacterPrefab(256, valid)) return "accepted 256";
                if (CompatApi.RegisterShadowCharacterPrefab(int.MaxValue, valid)) return "accepted int.MaxValue";
                GameObject got;
                if (CompatApi.TryGetShadowCharacterPrefab(255, out got) || got != null) return "TryGet accepted 255";
                if (CompatApi.TryGetShadowCharacterPrefab(256, out got) || got != null) return "TryGet accepted 256";
                return null;
#endif
            });

            // 15. Negative: Reject null and destroyed prefabs
            Check("reject-null-and-destroyed-prefab", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                if (CompatApi.RegisterShadowCharacterPrefab(50, null)) return "accepted null prefab";
                GameObject dead = MakeCharacterPrefab("DeadCustom", (PlayableCharacters)50, true);
                dead.destroyed = true;
                if (CompatApi.RegisterShadowCharacterPrefab(50, dead)) return "accepted destroyed prefab";
                return null;
#endif
            });

            // 16. Negative: Reject prefab without PlayerController
            Check("reject-prefab-without-player-controller", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject bare = MakeCharacterPrefab("BareObject", (PlayableCharacters)51, false);
                if (CompatApi.RegisterShadowCharacterPrefab(51, bare)) return "accepted prefab without PlayerController";
                return null;
#endif
            });

            // 17. Negative: Reject conflicting duplicate registration (no hijack)
            Check("reject-conflicting-duplicate-registration", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject prefabA = MakeCharacterPrefab("Custom60A", (PlayableCharacters)60, true);
                GameObject prefabB = MakeCharacterPrefab("Custom60B", (PlayableCharacters)60, true);
                if (!CompatApi.RegisterShadowCharacterPrefab(60, prefabA)) return "first register failed";
                if (CompatApi.RegisterShadowCharacterPrefab(60, prefabB)) return "conflicting second register must fail";
                GameObject got;
                if (!CompatApi.TryGetShadowCharacterPrefab(60, out got) || !ReferenceEquals(got, prefabA))
                    return "original registration was overwritten";
                return null;
#endif
            });

            // 18. Negative/Malicious: Registered prefab destroyed after registration falls back safely
            Check("malicious-destroyed-after-registration-falls-back", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject prefab = MakeCharacterPrefab("Custom61", (PlayableCharacters)61, true);
                if (!CompatApi.RegisterShadowCharacterPrefab(61, prefab)) return "register failed";
                prefab.destroyed = true;
                GameObject got;
                if (CompatApi.TryGetShadowCharacterPrefab(61, out got) || got != null)
                    return "TryGet returned destroyed prefab";
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 2, charIdentity = 61 };
                ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, new GameObject("ghost"));
                if (rig == null || rig.root.sourcePrefabTag != "VanillaPrefab_Pilot")
                    return "destroyed custom prefab did not fall back to Pilot";
                if (rig.charIdentity != 61 || rig.pc.characterIdentity != PlayableCharacters.Pilot)
                    return "identity lost on destroyed-prefab fallback";
                return null;
#endif
            });

            // 19. Negative/Malicious: Registered prefab stripped of PlayerController falls back safely
            Check("malicious-stripped-controller-after-registration-falls-back", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatApi.RegisterShadowCharacterPrefab missing on baseline";
#else
                GameObject prefab = MakeCharacterPrefab("Custom62", (PlayableCharacters)62, true);
                if (!CompatApi.RegisterShadowCharacterPrefab(62, prefab)) return "register failed";
                prefab.playerController = null;
                GameObject got;
                if (CompatApi.TryGetShadowCharacterPrefab(62, out got) || got != null)
                    return "TryGet returned stripped prefab";
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 2, charIdentity = 62 };
                ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, new GameObject("ghost"));
                if (rig == null || rig.root.sourcePrefabTag != "VanillaPrefab_Pilot")
                    return "stripped custom prefab did not fall back to Pilot";
                if (rig.charIdentity != 62 || rig.pc.characterIdentity != PlayableCharacters.Pilot)
                    return "identity lost on stripped-prefab fallback";
                return null;
#endif
            });

            // Out-of-range values do not resolve a gun owner or reach the native enum lookup.
            Check("out-of-range-has-no-rig", delegate
            {
#if !HAS_COMPAT_SHADOW_CHAR
                return "CompatShadowCharacter.ResolvePrefab missing on baseline";
#else
                int[] badIds = new int[] { -1, int.MinValue, 256, 9999 };
                for (int i = 0; i < badIds.Length; i++)
                {
                    GameObject resolved = CompatShadowCharacter.ResolvePrefab(badIds[i]);
                    if (resolved != null) return "badId=" + badIds[i] + " acquired a rig";
                }
                if (CharacterSelectController.InvalidEnumCalls != 0)
                    return "GetCharacterPathFromIdentity called with invalid enum";
                return null;
#endif
            });

            // 21. Negative: Missing even fallback vanilla resource returns null cleanly
            Check("resolve-missing-fallback-returns-null-safely", delegate
            {
                BraveResources.Table.Clear();
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Peer p = new Peer { assignedSlot = 2, charIdentity = 77 };
                ShadowPeerRig rig = plugin.CreateShadowPeerRig(p, new GameObject("ghost"));
                if (rig != null || plugin.MakeGhost(p) != null) return "missing Pilot must not be replaced with the receiver's character";
                if (creatingShadowPlayer || shadowActionDepth != 0) return "state leaked on null fallback";
                return null;
            });

            Console.WriteLine("SUMMARY passed=" + passed + " failed=" + failed + " total=" + (passed + failed) + " filter=" + filter);
            return failed == 0 ? 0 : 1;
        }
    }
}
