using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        private static readonly List<Object> pending = new List<Object>();
        public static void Destroy(Object value) { if (value != null) pending.Add(value); }
        public static void Flush()
        {
            while (pending.Count > 0)
            {
                Object value = pending[0];
                pending.RemoveAt(0);
                if (value == null) continue;
                GameObject root = value as GameObject;
                if (root != null)
                {
                    foreach (Component component in root.components)
                    {
                        MethodInfo callback = component.GetType().GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (callback != null) callback.Invoke(component, null);
                        component.destroyed = true;
                    }
                    foreach (GameObject child in GameObject.all)
                        if (child.transform.parent == root.transform) Destroy(child);
                }
                value.destroyed = true;
            }
        }
        public static GameObject Instantiate(GameObject source, Vector3 position, Quaternion rotation)
        {
            GameObject copy = new GameObject(source.name);
            copy.transform.position = position;
            copy.AddComponent<tk2dSprite>();
            return copy;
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
    public class GameObject : Object
    {
        internal static readonly List<GameObject> all = new List<GameObject>();
        internal readonly List<Component> components = new List<Component>();
        public readonly Transform transform = new Transform();
        public int layer;
        public string name;
        public GameObject(string name) { this.name = name; all.Add(this); }
        public T AddComponent<T>() where T : Component, new()
        { T component = new T(); component.gameObject = this; components.Add(component); return component; }
        public T GetComponent<T>() where T : class
        { foreach (Component component in components) if (component is T) return component as T; return null; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class MeshRenderer : Component { }
    public class MeshFilter : Component { }
    public class Transform { public Vector3 position; public Quaternion rotation; public Transform parent; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float positionX, float positionY) { x = positionX; y = positionY; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static float Distance(Vector2 left, Vector2 right)
        { float deltaX = left.x - right.x, deltaY = left.y - right.y; return (float)Math.Sqrt(deltaX * deltaX + deltaY * deltaY); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float positionX, float positionY, float positionZ) { x = positionX; y = positionY; z = positionZ; }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
    }
    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float first, float second, float third, float fourth) { x = first; y = second; z = third; w = fourth; }
    }
    public struct Quaternion
    {
        public float angle;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float pitch, float yaw, float roll) { return new Quaternion { angle = roll }; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha = 1f) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1, 1, 1); } }
        public static Color clear { get { return new Color(); } }
        public static bool operator ==(Color left, Color right) { return left.r == right.r && left.g == right.g && left.b == right.b && left.a == right.a; }
        public static bool operator !=(Color left, Color right) { return !(left == right); }
        public override bool Equals(object other) { return other is Color && this == (Color)other; }
        public override int GetHashCode() { return r.GetHashCode(); }
    }
    public class Shader : Object
    {
        public string name;
        private static readonly List<string> properties = new List<string>();
        public static int PropertyToID(string property)
        {
            int index = properties.IndexOf(property);
            if (index >= 0) return index;
            properties.Add(property);
            return properties.Count - 1;
        }
        internal static string PropertyName(int id) { return properties[id]; }
    }
    public class Material : Object
    {
        internal static readonly List<Material> owned = new List<Material>();
        internal readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        internal readonly Dictionary<string, Vector4> vectors = new Dictionary<string, Vector4>();
        internal readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        public Shader shader;
        public bool specialFlags = true;
        public Material() { }
        public Material(Material source) { shader = source.shader; owned.Add(this); }
        public bool HasProperty(string name) { return name != "_SpecialFlags" || specialFlags; }
        public Vector4 GetVector(string name) { Vector4 value; return vectors.TryGetValue(name, out value) ? value : new Vector4(); }
        public void SetVector(string name, Vector4 value) { vectors[name] = value; }
        public Vector4 GetVector(int id) { return GetVector(Shader.PropertyName(id)); }
        public void SetVector(int id, Vector4 value) { SetVector(Shader.PropertyName(id), value); }
        public void SetFloat(string key, float value) { floats[key] = value; }
        public void SetColor(string key, Color value) { colors[key] = value; }
    }
    public class Renderer
    {
        public bool enabled = true;
        public string sortingLayerName;
        public Material sharedMaterial = new Material();
        public Material material { get { return sharedMaterial; } }
    }
    public static class Mathf
    {
        public static float Lerp(float from, float to, float fraction) { return from + (to - from) * Math.Max(0, Math.Min(1, fraction)); }
    }
    public static class LayerMask { public static int NameToLayer(string name) { return 17; } }
}

public class tk2dSpriteCollectionData { }
public class tk2dBaseSprite : UnityEngine.Component
{
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public int spriteId;
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
    public UnityEngine.Vector3 scale = new UnityEngine.Vector3(1, 1, 1);
    public UnityEngine.Color color;
    public bool usesOverrideMaterial, IsPerpendicular;
    public float HeightOffGround;
    public void Build() { }
    public void UpdateZDepth() { }
    public void SetSprite(tk2dSpriteCollectionData collection, int sprite) { Collection = collection; spriteId = sprite; }
}
public class tk2dSprite : tk2dBaseSprite
{
    public static tk2dSprite AddComponent(UnityEngine.GameObject root, tk2dSpriteCollectionData collection, int sprite)
    { tk2dSprite result = root.AddComponent<tk2dSprite>(); result.SetSprite(collection, sprite); return result; }
}
public class tk2dSpriteAnimation : UnityEngine.Object
{
    public readonly Dictionary<string, tk2dSpriteAnimationClip> clips = new Dictionary<string, tk2dSpriteAnimationClip>();
    public tk2dSpriteAnimationClip GetClipByName(string name) { tk2dSpriteAnimationClip clip; return clips.TryGetValue(name, out clip) ? clip : null; }
}
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
public class tk2dSpriteAnimator : UnityEngine.Component { public tk2dSpriteAnimation Library; }
public class AfterImageTrailController : UnityEngine.MonoBehaviour
{
    public bool spawnShadows = true, UseTargetLayer;
    public float shadowTimeDelay, shadowLifetime, minTranslation, maxEmission, minEmission, targetHeight;
    public UnityEngine.Color dashColor;
    public UnityEngine.Shader OptionalImageShader, OverrideImageShader;
    public string TargetLayer;
}
public class PlayerController : UnityEngine.MonoBehaviour
{
    public bool IsDarkSoulsHollow, UseArmorlessAnim, IsUsingAlternateCostume;
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public class PlayerSpaceshipController : PlayerController { public tk2dSpriteAnimation TimefallCorpseLibrary; }
public enum ColliderType { HitBox }
public class SpeculativeRigidbody { public UnityEngine.Vector2 GetUnitCenter(ColliderType type) { return new UnityEngine.Vector2(1, 2); } }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel, IsFoyer;
    public PlayerController PrimaryPlayer;
}
public static class BraveTime { public static float DeltaTime; }
public static class ShaderCache { public static UnityEngine.Shader Acquire(string name) { return new UnityEngine.Shader { name = name }; } }
public class SpawnManager
{
    public static readonly SpawnManager Instance = new SpawnManager();
    public readonly UnityEngine.Transform VFX = new UnityEngine.GameObject("VFX").transform;
}
public class Minimap : UnityEngine.Component { public static Minimap Instance; }
public static class BraveResources
{
    public static UnityEngine.GameObject CorpsePrefab;
    public static object Load(string name) { return CorpsePrefab; }
}
namespace Dungeonator { public class RoomHandler { public bool IsVisible = true, PreventMinimapUpdates; } }
public static class RoomExtensions
{
    public static Dungeonator.RoomHandler Room = new Dungeonator.RoomHandler();
    public static Dungeonator.RoomHandler GetAbsoluteRoom(this UnityEngine.Vector2 position) { return Room; }
}
public static class DepthLookupManager
{
    public enum GungeonSortingLayer { PLAYFIELD }
    public static void AssignRendererToSortingLayer(UnityEngine.Renderer renderer, GungeonSortingLayer layer) { }
}
