using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        private static readonly List<Object> pending = new List<Object>();
        public static void Destroy(Object value) { pending.Add(value); }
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
    public class Collider : Component { public bool enabled = true; }
    public class Transform { public Vector3 position; public Quaternion rotation; public Transform parent; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float positionX, float positionY) { x = positionX; y = positionY; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static float Distance(Vector2 left, Vector2 right)
        { float dx = left.x - right.x, dy = left.y - right.y; return (float)Math.Sqrt(dx * dx + dy * dy); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float positionX, float positionY, float positionZ) { x = positionX; y = positionY; z = positionZ; }
    }
    public struct Quaternion
    {
        public float angle;
        public static Quaternion Euler(float pitch, float yaw, float roll) { return new Quaternion { angle = roll }; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
    }
    public struct Color32 { public byte r, g, b, a; }
    public class Shader : Object { public string name; }
    public class Material : Object
    {
        internal static readonly List<Material> owned = new List<Material>();
        internal readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        internal Color dashColor;
        public Shader shader;
        public Material() { }
        public Material(Material source) { shader = source.shader; owned.Add(this); }
        public void SetFloat(string key, float value) { floats[key] = value; }
        public void SetColor(string key, Color value) { dashColor = value; }
    }
    public class Renderer { public bool enabled = true; public Material sharedMaterial = new Material(); }
    public static class Mathf
    {
        public static float Lerp(float from, float to, float fraction)
        { return from + (to - from) * Math.Max(0, Math.Min(1, fraction)); }
    }
    public static class LayerMask { public static int NameToLayer(string name) { return name == "VFX" ? 17 : -1; } }
    public static class Time { public static float unscaledTime = 10f; }
}

public class tk2dSpriteCollectionData { public int[] spriteDefinitions = new int[400]; }
public class tk2dBaseSprite : UnityEngine.Component
{
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public int spriteId;
    public UnityEngine.Vector3 scale;
}
public class tk2dSprite : tk2dBaseSprite
{
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
    public UnityEngine.Color32 color;
    public bool usesOverrideMaterial, IsPerpendicular, FlipX, FlipY;
    public float HeightOffGround;
    public int depthUpdates;
    public static tk2dSprite AddComponent(UnityEngine.GameObject root, tk2dSpriteCollectionData collection, int sprite)
    { tk2dSprite result = root.AddComponent<tk2dSprite>(); result.SetSprite(collection, sprite); return result; }
    public void SetSprite(tk2dSpriteCollectionData collection, int sprite) { Collection = collection; spriteId = sprite; }
    public void SetSprite(int sprite) { spriteId = sprite; }
    public void UpdateZDepth() { depthUpdates++; }
    public void GetComponents<T>(List<T> output) where T : class
    { output.Clear(); foreach (UnityEngine.Component component in gameObject.components) if (component is T) output.Add(component as T); }
}
public class AfterImageTrailController : UnityEngine.MonoBehaviour
{
    public bool spawnShadows = true, UseTargetLayer;
    public float shadowTimeDelay, shadowLifetime, minTranslation, maxEmission, minEmission, targetHeight;
    public UnityEngine.Color dashColor;
    public UnityEngine.Shader OptionalImageShader, OverrideImageShader;
    public string TargetLayer;
}
public static class BraveTime { public static float DeltaTime; }
public static class ShaderCache
{ public static UnityEngine.Shader Acquire(string name) { return new UnityEngine.Shader { name = name }; } }
public class SpawnManager
{
    public static readonly SpawnManager Instance = new SpawnManager();
    public readonly UnityEngine.Transform VFX = new UnityEngine.GameObject("VFX").transform;
}
public class Projectile { public tk2dBaseSprite sprite; }
