using System;
using System.Collections.Generic;
using System.Reflection;
using Brave.BulletScript;
using EtgMultiplayer;

namespace UnityEngine
{
    public class Object
    {
        internal bool Destroyed;

        public static void Destroy(Object value)
        {
            if (value != null) value.Destroyed = true;
        }
    }

    public class Component : Object
    {
        internal GameObject owner;

        public GameObject gameObject
        {
            get { return owner; }
        }

        public Transform transform
        {
            get { return owner.transform; }
        }

        public T GetComponent<T>() where T : class
        {
            return owner.GetComponent<T>();
        }
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
    }

    public class MonoBehaviour : Behaviour
    {
    }

    public class Transform : Object
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    public class GameObject : Object
    {
        public string name = "";
        public bool activeSelf = true;
        public readonly Transform transform = new Transform();
        internal readonly List<Component> components = new List<Component>();

        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T();
            component.owner = this;
            components.Add(component);
            return component;
        }

        public T GetComponent<T>() where T : class
        {
            for (int index = 0; index < components.Count; index++)
            {
                T found = components[index] as T;
                if (found != null) return found;
            }
            return null;
        }
    }

    public struct Vector2
    {
        public float x;
        public float y;

        public Vector2(float xValue, float yValue)
        {
            x = xValue;
            y = yValue;
        }
    }

    public struct Vector3
    {
        public float x;
        public float y;
        public float z;

        public Vector3(float xValue, float yValue, float zValue)
        {
            x = xValue;
            y = yValue;
            z = zValue;
        }
    }

    public struct Quaternion
    {
        public float x;
        public float y;
        public float z;
        public float w;

        public Quaternion(float xValue, float yValue, float zValue, float wValue)
        {
            x = xValue;
            y = yValue;
            z = zValue;
            w = wValue;
        }
    }

    public static class Time
    {
        public static float unscaledTime;
    }
}

namespace Dungeonator
{
    public struct IntVector2
    {
        public int x;
        public int y;

        public IntVector2(int xValue, int yValue)
        {
            x = xValue;
            y = yValue;
        }
    }

    public class RoomHandler
    {
        public sealed class Area
        {
            public IntVector2 basePosition;
        }

        public readonly Area area = new Area();
    }

    public static class FakeRoomLookup
    {
        public static RoomHandler Room;
    }

    public static class RoomLookupExtensions
    {
        public static RoomHandler GetAbsoluteRoom(this UnityEngine.Vector3 position)
        {
            return FakeRoomLookup.Room;
        }
    }
}

public enum CoreDamageTypes
{
    Electric
}

public class tk2dBaseSprite : UnityEngine.MonoBehaviour
{
    public enum Anchor
    {
        MiddleCenter
    }

    public UnityEngine.Vector3 AnchoredPosition;
    public int PlaceCalls;

    public void PlaceAtPositionByAnchor(UnityEngine.Vector3 position, Anchor anchor)
    {
        AnchoredPosition = position;
        PlaceCalls++;
    }
}

public class BraveBehaviour : UnityEngine.MonoBehaviour
{
    public Projectile projectile
    {
        get { return gameObject.GetComponent<Projectile>(); }
    }
}

public class Projectile : BraveBehaviour
{
    public string OwnerName;

    public virtual void OnDespawned()
    {
    }
}

namespace Brave.BulletScript
{
    public class Bullet
    {
        public string BankName;
    }
}

public class AIBulletBank : BraveBehaviour
{
    public sealed class Entry
    {
        public string Name;
        public UnityEngine.GameObject BulletObject;
    }

    public readonly List<Entry> Bullets = new List<Entry>();
    public bool useDefaultBulletIfMissing;

    public Entry GetBullet(string bulletName = "default")
    {
        if (string.IsNullOrEmpty(bulletName)) bulletName = "default";
        for (int index = 0; index < Bullets.Count; index++)
            if (string.Equals(Bullets[index].Name, bulletName, StringComparison.OrdinalIgnoreCase))
                return Bullets[index];
        if (!useDefaultBulletIfMissing) return null;
        for (int index = 0; index < Bullets.Count; index++)
            if (string.Equals(Bullets[index].Name, "default", StringComparison.OrdinalIgnoreCase))
                return Bullets[index];
        return Bullets.Count > 0 ? Bullets[0] : null;
    }
}

public enum ChallengeModeType
{
    None,
    ChallengeMode,
    ChallengeMegaMode,
    GunslingKingTemporary
}

public class ChallengeManager : UnityEngine.MonoBehaviour
{
    public ChallengeModeType ChallengeMode = ChallengeModeType.ChallengeMode;
}

public class ChainLightningModifier : BraveBehaviour
{
    public UnityEngine.GameObject LinkVFXPrefab;
    public CoreDamageTypes damageTypes;
    public bool RequiresSameProjectileClass;
    public float maximumLinkDistance = 8f;
    public float damagePerHit = 5f;
    public float damageCooldown = 1f;
    public bool UseForcedLinkProjectile;
    public Projectile ForcedLinkProjectile;
    public Projectile BackLinkProjectile;
    public bool DamagesPlayers;
    public bool DamagesEnemies = true;
    public bool UsesDispersalParticles;

    public void ClearLink()
    {
    }
}

public abstract class ChallengeModifier : UnityEngine.MonoBehaviour
{
}

public class CircleBurstChallengeModifier : ChallengeModifier
{
    public UnityEngine.GameObject tellVFX;
    public UnityEngine.GameObject ChainLightningVFX;
    private List<ChainLightningModifier> m_clms = new List<ChainLightningModifier>();
    private ChainLightningModifier m_firstCLM;
    private ChainLightningModifier m_lastCLM;

    public ChainLightningModifier AddNativeBullet(Projectile projectile)
    {
        ChainLightningModifier link = projectile.gameObject.GetOrAddComponent<ChainLightningModifier>();
        link.DamagesPlayers = true;
        link.DamagesEnemies = false;
        link.RequiresSameProjectileClass = true;
        link.LinkVFXPrefab = ChainLightningVFX;
        link.damageTypes = CoreDamageTypes.Electric;
        link.maximumLinkDistance = 100f;
        link.damagePerHit = 0.5f;
        link.damageCooldown = 1f;
        link.UsesDispersalParticles = false;
        link.UseForcedLinkProjectile = true;
        if (m_lastCLM != null)
        {
            link.ForcedLinkProjectile = m_lastCLM.projectile;
            m_lastCLM.BackLinkProjectile = link.projectile;
        }
        if (m_firstCLM == null) m_firstCLM = link;
        m_lastCLM = link;
        m_clms.Add(link);
        return link;
    }

    public void CloseNativeRing()
    {
        if (m_firstCLM == null || m_lastCLM == null) return;
        m_firstCLM.ForcedLinkProjectile = m_lastCLM.projectile;
        m_lastCLM.BackLinkProjectile = m_firstCLM.projectile;
    }

    public void ResetNativeLinks()
    {
        m_clms.Clear();
        m_firstCLM = null;
        m_lastCLM = null;
    }

    private void OnBulletCreated(Bullet bullet, Projectile projectile)
    {
    }
}

public static class SpawnManager
{
    public static int SpawnVfxCalls;
    public static int SpawnProjectileCalls;
    public static int DespawnCalls;
    public static UnityEngine.GameObject LastSpawnedVfx;

    public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject prefab,
        UnityEngine.Vector3 position, UnityEngine.Quaternion rotation)
    {
        SpawnVfxCalls++;
        UnityEngine.GameObject instance = new UnityEngine.GameObject();
        instance.name = prefab != null ? prefab.name : "";
        instance.transform.position = position;
        instance.transform.rotation = rotation;
        if (prefab != null && prefab.GetComponent<tk2dBaseSprite>() != null)
            instance.AddComponent<tk2dBaseSprite>();
        LastSpawnedVfx = instance;
        return instance;
    }

    public static UnityEngine.GameObject SpawnProjectile(UnityEngine.GameObject prefab,
        UnityEngine.Vector3 position, UnityEngine.Quaternion rotation, bool ignoresPools)
    {
        SpawnProjectileCalls++;
        return new UnityEngine.GameObject();
    }

    public static bool Despawn(UnityEngine.GameObject instance)
    {
        DespawnCalls++;
        if (instance != null) instance.activeSelf = false;
        return true;
    }
}

public static class GameObjectExtensions
{
    public static T GetOrAddComponent<T>(this UnityEngine.GameObject gameObject)
        where T : UnityEngine.Component, new()
    {
        T existing = gameObject.GetComponent<T>();
        if (existing != null) return existing;
        return gameObject.AddComponent<T>();
    }
}

namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public readonly Type type;
        public readonly string method;

        public HarmonyMethod(Type declaringType, string methodName)
        {
            type = declaringType;
            method = methodName;
        }
    }

    public sealed class Harmony
    {
        internal readonly List<MethodInfo> Patches = new List<MethodInfo>();
        internal readonly List<string> PatchMethods = new List<string>();

        public void Patch(MethodInfo original, HarmonyMethod prefix = null,
            HarmonyMethod postfix = null, HarmonyMethod transpiler = null)
        {
            Patches.Add(original);
            if (prefix != null) PatchMethods.Add(prefix.method);
            if (postfix != null) PatchMethods.Add(postfix.method);
            if (transpiler != null) PatchMethods.Add(transpiler.method);
        }
    }

    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Instance | BindingFlags.Static
                | BindingFlags.Public | BindingFlags.NonPublic);
        }

        public static MethodInfo Method(Type type, string name, Type[] parameters = null)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static
                | BindingFlags.Public | BindingFlags.NonPublic;
            if (parameters == null)
                return type.GetMethod(name, flags);
            return type.GetMethod(name, flags, null, parameters, null);
        }
    }
}

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4554474D;
        public const int MaxInnerPayload = 1164;
    }

    public partial class EtgMultiplayerPlugin
    {
        internal static EtgMultiplayerPlugin Instance;
        internal bool IsClient;
        internal bool sessionStarted;
        internal const byte ProtocolRevision = 255;
        private const int TrapOwnerFamily = 0xFFFF;
        private const byte RoomChallengeProjectileKind = 4;

        internal sealed class ChallengeRoomGroup
        {
            internal Dungeonator.RoomHandler Room;
            internal ChallengeManager Manager;
            internal uint Generation;
            internal bool ForceStopped = false;
            internal readonly List<ChallengeBinding> Bindings = new List<ChallengeBinding>();
        }

        internal sealed class ChallengeBinding
        {
            internal ChallengeRoomGroup Group;
            internal ChallengeModifier Modifier;
            internal ushort CatalogId;
            internal bool Started;
        }

        internal sealed class NetworkProjectile
        {
            internal uint id;
            internal Projectile projectile;
        }

        internal sealed class HostProjectileRegistration
        {
            internal Projectile projectile;
            internal int owner;
            internal byte kind;
            internal ushort template;
            internal byte module;
            internal byte variant;
        }

        internal readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups =
            new Dictionary<int, ChallengeRoomGroup>();
        internal readonly Dictionary<ChallengeModifier, ChallengeBinding> challengeModifierBindings =
            new Dictionary<ChallengeModifier, ChallengeBinding>();
        internal readonly Dictionary<uint, NetworkProjectile> remoteProjectiles =
            new Dictionary<uint, NetworkProjectile>();
        internal readonly Dictionary<Projectile, uint> hostProjectileIds =
            new Dictionary<Projectile, uint>();
        internal readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        internal readonly List<HostProjectileRegistration> HostProjectileRegistrations =
            new List<HostProjectileRegistration>();
        internal readonly List<byte[]> SentPackets = new List<byte[]>();
        private uint nextProjectileId;

        internal static int NetworkRoomKey(Dungeonator.IntVector2 position)
        {
            return position.x;
        }

        internal bool BroadcastWorldPacket(byte[] packet)
        {
            SentPackets.Add(packet);
            return true;
        }

        private void RegisterHostProjectile(Projectile projectile, int owner, byte kind,
            ushort template, byte module, byte variant)
        {
            if (projectile == null || hostProjectileIds.ContainsKey(projectile)) return;
            uint id = ++nextProjectileId;
            hostProjectileIds[projectile] = id;
            HostProjectileRegistrations.Add(new HostProjectileRegistration
            {
                projectile = projectile,
                owner = owner,
                kind = kind,
                template = template,
                module = module,
                variant = variant
            });
        }
    }
}
