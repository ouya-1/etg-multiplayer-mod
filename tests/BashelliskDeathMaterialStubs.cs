using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public partial class Object
    {
        public string name;
        public bool destroyed;
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed, bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object obj) { return ReferenceEquals(this, obj); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Texture : Object { }
    public class Shader : Object { }
    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Material : Object
    {
        public static bool failSet;
        public static readonly List<Material> created = new List<Material>();
        public Shader shader;
        public int renderQueue = 2000, keywordWrites;
        private string[] keywords = new string[0];
        public string[] shaderKeywords { get { return (string[])keywords.Clone(); } set { keywords = (string[])value.Clone(); keywordWrites++; } }
        private readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        private readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        private readonly Dictionary<string, Vector4> vectors = new Dictionary<string, Vector4>();
        private readonly Dictionary<string, Texture> textures = new Dictionary<string, Texture>();
        private readonly Dictionary<string, Vector2> scales = new Dictionary<string, Vector2>(), offsets = new Dictionary<string, Vector2>();
        public Texture mainTexture { get { return GetTexture("_MainTex"); } set { SetTexture("_MainTex", value); } }
        public Material(Shader shader) { this.shader = shader; created.Add(this); }
        public Material(Material source) : this(source.shader)
        {
            renderQueue = source.renderQueue; keywords = (string[])source.keywords.Clone();
            foreach (var p in source.floats) floats[p.Key] = p.Value;
            foreach (var p in source.colors) colors[p.Key] = p.Value;
            foreach (var p in source.vectors) vectors[p.Key] = p.Value;
            foreach (var p in source.textures) textures[p.Key] = p.Value;
            foreach (var p in source.scales) scales[p.Key] = p.Value;
            foreach (var p in source.offsets) offsets[p.Key] = p.Value;
        }
        public float GetFloat(string key) { float v; return floats.TryGetValue(key, out v) ? v : 0; }
        public Color GetColor(string key) { Color v; return colors.TryGetValue(key, out v) ? v : new Color(); }
        public Vector4 GetVector(string key) { Vector4 v; return vectors.TryGetValue(key, out v) ? v : new Vector4(); }
        public Texture GetTexture(string key) { Texture v; return textures.TryGetValue(key, out v) ? v : null; }
        public Vector2 GetTextureScale(string key) { Vector2 v; return scales.TryGetValue(key, out v) ? v : new Vector2(1, 1); }
        public Vector2 GetTextureOffset(string key) { Vector2 v; return offsets.TryGetValue(key, out v) ? v : new Vector2(); }
        public void SetFloat(string key, float v) { floats[key] = v; }
        public void SetColor(string key, Color v) { if (failSet) throw new InvalidOperationException("injected material upload"); colors[key] = v; }
        public void SetVector(string key, Vector4 v) { vectors[key] = v; }
        public void SetTexture(string key, Texture v) { textures[key] = v; }
        public void SetTextureScale(string key, Vector2 v) { scales[key] = v; }
        public void SetTextureOffset(string key, Vector2 v) { offsets[key] = v; }
    }
}
