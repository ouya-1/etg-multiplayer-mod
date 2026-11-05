using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static int clones;

        public static T Instantiate<T>(T source) where T : Object
        {
            GameObject prefab = (GameObject)(Object)source;
            GameObject clone = new GameObject(prefab.name + "(Clone)");
            tk2dSprite original = prefab.GetComponent<tk2dSprite>();
            tk2dSprite sprite = clone.AddComponent<tk2dSprite>();
            sprite.Collection = original.Collection;
            sprite.spriteId = original.spriteId;
            sprite.color = original.color;
            sprite.HeightOffGround = original.HeightOffGround;
            sprite.renderer.enabled = original.renderer.enabled;
            sprite.renderer.sortingLayerID = original.renderer.sortingLayerID;
            sprite.SortingOrder = original.SortingOrder;
            clone.AddComponent<tk2dSpriteAnimator>();
            clone.AddComponent<StatusCrystalGameplayStub>();
            clones++;
            return (T)(Object)clone;
        }

        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null) || value.destroyed) return;
            value.destroyed = true;
            GameObject gameObject = value as GameObject;
            if (!ReferenceEquals(gameObject, null))
            {
                foreach (Component component in gameObject.components.Values) component.destroyed = true;
                foreach (Transform child in new List<Transform>(gameObject.transform.children))
                    Destroy(child.gameObject);
            }
        }

        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }

        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public Renderer renderer { get { return gameObject.GetComponent<Renderer>(); } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
    }

    public class MonoBehaviour : Component { public bool enabled = true; }
    public class Renderer : Component
    {
        public bool enabled = true;
        public int sortingLayerID, sortingOrder;
    }

    public class GameObject : Object
    {
        internal readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public readonly Transform transform;
        public bool activeSelf = true;
        public int layer;

        public GameObject(string name)
        {
            this.name = name;
            transform = new Transform { gameObject = this };
            components.Add(typeof(Transform), transform);
            AddComponent<Renderer>();
        }

        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T { gameObject = this };
            components[typeof(T)] = component;
            return component;
        }

        public T GetComponent<T>() where T : Component
        {
            foreach (Component component in components.Values)
                if (component is T && !component.destroyed) return (T)component;
            return null;
        }

        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            List<T> result = new List<T>();
            foreach (Component component in components.Values)
                if (component is T) result.Add((T)component);
            foreach (Transform child in transform.children)
                result.AddRange(child.gameObject.GetComponentsInChildren<T>(includeInactive));
            return result.ToArray();
        }

        public void SetActive(bool active) { activeSelf = active; }
    }

    public class Transform : Component
    {
        private Transform owner;
        public readonly List<Transform> children = new List<Transform>();
        public Vector3 localPosition;
        public Quaternion localRotation = Quaternion.identity;
        public Vector3 localScale = new Vector3(1f, 1f, 1f);

        public Transform parent
        {
            get { return owner; }
            set
            {
                Vector3 worldPosition = position;
                if (owner != null) owner.children.Remove(this);
                owner = value;
                if (owner != null) owner.children.Add(this);
                position = worldPosition;
            }
        }

        public Vector3 position
        {
            get { return owner == null ? localPosition : owner.position + localPosition; }
            set { localPosition = owner == null ? value : value - owner.position; }
        }

        public Quaternion rotation { get { return localRotation; } set { localRotation = value; } }
        public Vector3 lossyScale { get { return localScale; } }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        {
            return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z);
        }
        public static Vector3 operator -(Vector3 left, Vector3 right)
        {
            return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z);
        }
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity { get { return new Quaternion(0f, 0f, 0f, 1f); } }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color(Color32 value)
        {
            return new Color(value.r / 255f, value.g / 255f, value.b / 255f, value.a / 255f);
        }
        public static implicit operator Color32(Color value)
        {
            return new Color32((byte)Math.Round(value.r * 255f), (byte)Math.Round(value.g * 255f),
                (byte)Math.Round(value.b * 255f), (byte)Math.Round(value.a * 255f));
        }
    }

    public static class LayerMask { public static int NameToLayer(string name) { return name == "FG_Critical" ? 23 : 0; } }
    public static class Time { public static int frameCount; }
}

namespace HarmonyLib
{
    public class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public readonly List<Label> labels = new List<Label>();
        public CodeInstruction(OpCode opcode, object operand = null) { this.opcode = opcode; this.operand = operand; }
        public bool Calls(MethodInfo method) { return opcode == OpCodes.Call && Equals(operand, method); }
    }

    public class HarmonyMethod
    {
        public readonly MethodInfo method;
        public HarmonyMethod(Type type, string name) { method = AccessTools.Method(type, name); }
    }

    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] arguments = null)
        {
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            return arguments == null ? type.GetMethod(name, flags) : type.GetMethod(name, flags, null, arguments, null);
        }
    }

    public class Harmony
    {
        public readonly List<MethodBase> patched = new List<MethodBase>();
        public void Patch(MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null)
        {
            if (original == null || (postfix != null && postfix.method == null)
                || (transpiler != null && transpiler.method == null)) throw new MissingMethodException();
            patched.Add(original);
        }
    }
}

public class Tuple<TFirst, TSecond>
{
    public TFirst First;
    public TSecond Second;
}

public static class Tuple
{
    public static Tuple<TFirst, TSecond> Create<TFirst, TSecond>(TFirst first, TSecond second)
    {
        return new Tuple<TFirst, TSecond> { First = first, Second = second };
    }
}

public class tk2dSpriteDefinition { }
public class tk2dSpriteCollectionData { public tk2dSpriteDefinition[] spriteDefinitions = new tk2dSpriteDefinition[32]; }
public class tk2dBaseSprite : UnityEngine.MonoBehaviour
{
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public int spriteId;
    public float HeightOffGround;
    public bool FlipX, FlipY, IsPerpendicular;
    public UnityEngine.Color color = new UnityEngine.Color(1f, 1f, 1f, 1f);
    public tk2dBaseSprite attachParent;
    public readonly List<tk2dBaseSprite> attachments = new List<tk2dBaseSprite>();
    public int SortingOrder { get { return renderer.sortingOrder; } set { renderer.sortingOrder = value; } }
    public void SetSprite(int spriteId) { this.spriteId = spriteId; }
    public void AttachRenderer(tk2dBaseSprite attachment) { attachments.Add(attachment); attachment.attachParent = this; }
    public void DetachRenderer(tk2dBaseSprite attachment) { attachments.Remove(attachment); attachment.attachParent = null; }
    public void UpdateZDepth() { }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimator : UnityEngine.MonoBehaviour { }
public class StatusCrystalGameplayStub : UnityEngine.MonoBehaviour { }
public class HealthHaver { public bool IsBoss; public bool IsAlive = true; }
public class GameActor : UnityEngine.MonoBehaviour
{
    public bool IsFrozen, IsCheezen;
    public tk2dSprite sprite;
    public HealthHaver healthHaver = new HealthHaver();
}
public class AIActor : GameActor { public bool IsNormalEnemy = true; }
public class RuntimeGameActorEffectData
{
    public List<Tuple<UnityEngine.GameObject, float>> vfxObjects = new List<Tuple<UnityEngine.GameObject, float>>();
}
public class GameActorFreezeEffect
{
    public List<UnityEngine.GameObject> FreezeCrystals = new List<UnityEngine.GameObject>();
    public void EffectTick(GameActor actor, RuntimeGameActorEffectData effectData) { }
    private void DestroyCrystals(RuntimeGameActorEffectData effectData, bool playVfxExplosion = true) { }
}
public class GameActorCheeseEffect
{
    public List<UnityEngine.GameObject> CheeseCrystals = new List<UnityEngine.GameObject>();
    public void EffectTick(GameActor actor, RuntimeGameActorEffectData effectData) { }
    private void DestroyCrystals(RuntimeGameActorEffectData effectData, bool playVfxExplosion = true) { }
}
public class DebrisObject : UnityEngine.MonoBehaviour { public bool HasBeenTriggered; }
public class Projectile
{
    public GameActorFreezeEffect freezeEffect;
    public GameActorCheeseEffect cheeseEffect;
}
public class ProjectileModule { public List<Projectile> projectiles = new List<Projectile>(); }
public class Gun { public ProjectileModule DefaultModule = new ProjectileModule(); }
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, Gun> guns = new Dictionary<int, Gun>();
    public static Gun GetById(int itemId) { return guns[itemId]; }
}
public class SpawnManager
{
    public static readonly SpawnManager Instance = new SpawnManager();
    public readonly UnityEngine.Transform VFX = new UnityEngine.GameObject("VFX").transform;
    public static int spawns;
    public static UnityEngine.GameObject lastPrefab;
    public static bool lastIgnoresPools;

    public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject prefab, UnityEngine.Vector3 position,
        UnityEngine.Quaternion rotation, bool ignoresPools)
    {
        spawns++;
        lastPrefab = prefab;
        lastIgnoresPools = ignoresPools;
        UnityEngine.GameObject instance = UnityEngine.Object.Instantiate(prefab);
        instance.transform.parent = Instance.VFX;
        instance.transform.position = position;
        instance.transform.rotation = rotation;
        return instance;
    }
}
public static class StatusCrystalGameObjectExtensions
{
    public static void SetLayerRecursively(this UnityEngine.GameObject instance, int layer) { instance.layer = layer; }
}
