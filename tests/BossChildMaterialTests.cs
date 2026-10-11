using System;
using System.Collections.Generic;
using EtgMultiplayer;

public sealed class Texture
{
    public string name;
}

public struct Color
{
    public float r, g, b, a;
    public Color(float r, float g, float b, float a)
    { this.r = r; this.g = g; this.b = b; this.a = a; }
}

public sealed class Material
{
    private readonly Dictionary<string, object> values = new Dictionary<string, object>();
    public Material() { }
    public Material(Material other)
    {
        foreach (KeyValuePair<string, object> entry in other.values) values.Add(entry.Key, entry.Value);
    }
    public bool HasProperty(string key) { return values.ContainsKey(key); }
    public void SetFloat(string key, float value) { values[key] = value; }
    public float GetFloat(string key) { return (float)values[key]; }
    public void SetTexture(string key, Texture value) { values[key] = value; }
    public Texture GetTexture(string key) { return (Texture)values[key]; }
    public void SetColor(string key, Color value) { values[key] = value; }
    public Color GetColor(string key) { return (Color)values[key]; }
}

public sealed class Renderer
{
    public Material sharedMaterial;
}

public class tk2dBaseSprite
{
    public Renderer renderer = new Renderer();
}

public sealed class tk2dSprite : tk2dBaseSprite
{
    public bool usesOverrideMaterial, GenerateUV2;
    public int builds;
    public void ForceBuild() { builds++; }
}

public partial class EtgMultiplayerPlugin
{
    private sealed class BossChildren
    {
        public bool valid = true;
        public readonly Dictionary<uint, Texture> crackTextures = new Dictionary<uint, Texture>();
    }
    private sealed class BossChildView
    {
        public tk2dBaseSprite source;
        public tk2dSprite sprite;
        public Material material;
    }

    private static int checks;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition)
        {
            Console.Error.WriteLine("FAIL " + name);
            throw new Exception("FAIL " + name);
        }
    }
    private static Material NativeMaterial(Texture texture)
    {
        Material value = new Material();
        value.SetTexture("_CracksTex", texture);
        value.SetFloat("_CharAmount", 0f);
        value.SetFloat("_CrackAmount", 0f);
        value.SetColor("_CrackBaseColor", new Color(1f, 0.2f, 0.1f, 1f));
        return value;
    }

    public static void Main()
    {
        Texture texture = new Texture { name = "dragun_head_crackton_001" };
        Material native = NativeMaterial(texture);
        tk2dBaseSprite host = new tk2dBaseSprite(); host.renderer.sharedMaterial = native;
        byte[] packet = new byte[16 + BossChildrenWire.RecordSize];
        WriteBossChildMaterial(host, packet, 16);
        Check(packet[27] == BossChildrenWire.CrackMaterial, "native shader flag");
        Check(BitConverter.ToUInt32(packet, 60) == BossChildrenWire.Key(texture.name), "native texture identity");
        Check(BitConverter.ToSingle(packet, 64) == 0f, "initial char");
        native.SetFloat("_CharAmount", 1f); native.SetFloat("_CrackAmount", 50000f);
        native.SetColor("_CrackBaseColor", new Color(1f, 1f, 1f, 1f));
        WriteBossChildMaterial(host, packet, 16);
        Check(BitConverter.ToSingle(packet, 64) == 1f, "converted char sampled");
        Check(BitConverter.ToSingle(packet, 68) == 50000f, "death emission sampled");
        Check(BitConverter.ToSingle(packet, 76) == 1f, "death color sampled");
        BossChildren children = new BossChildren();
        AddBossCrackTexture(children, null);
        AddBossCrackTexture(children, texture); AddBossCrackTexture(children, texture);
        Check(children.valid && children.crackTextures.Count == 1, "texture catalog idempotent");
        Material prefab = NativeMaterial(texture);
        BossChildView part = new BossChildView { source = new tk2dBaseSprite(), sprite = new tk2dSprite() };
        part.source.renderer.sharedMaterial = prefab;
        part.sprite.renderer.sharedMaterial = prefab;
        Texture resolved;
        Check(ResolveBossChildMaterial(children, part, packet, 16, out resolved) && resolved == texture,
            "known texture resolves");
        ApplyBossChildMaterial(part, resolved, packet, 16);
        Check(part.material != prefab && part.sprite.renderer.sharedMaterial == part.material, "owned material");
        Check(prefab.GetFloat("_CharAmount") == 0f && prefab.GetFloat("_CrackAmount") == 0f, "prefab unchanged");
        Check(part.material.GetFloat("_CharAmount") == 1f, "char applied");
        Check(part.material.GetFloat("_CrackAmount") == 50000f, "emission applied");
        Check(part.material.GetTexture("_CracksTex") == texture, "texture applied");
        Check(part.material.GetColor("_CrackBaseColor").g == 1f, "color applied");
        Check(part.sprite.usesOverrideMaterial && part.sprite.GenerateUV2 && part.sprite.builds == 1, "native UV2 generated");
        Material first = part.material;
        native.SetFloat("_CrackAmount", 0.5f);
        WriteBossChildMaterial(host, packet, 16);
        ApplyBossChildMaterial(part, texture, packet, 16);
        Check(part.material == first && part.sprite.builds == 1, "material and mesh reused");
        Check(part.material.GetFloat("_CrackAmount") == 0.5f, "later value replaces prior value");
        BossChildView second = new BossChildView { source = part.source, sprite = new tk2dSprite() };
        ApplyBossChildMaterial(second, texture, packet, 16);
        Check(second.material != part.material && second.material != prefab, "replicas isolated");
        part.material.SetFloat("_CharAmount", 0.25f);
        Check(second.material.GetFloat("_CharAmount") == 1f, "no cross replica mutation");
        children.crackTextures.Clear();
        Check(!ResolveBossChildMaterial(children, part, packet, 16, out resolved), "unknown texture rejected");
        Array.Clear(packet, 60, 4);
        Check(ResolveBossChildMaterial(children, part, packet, 16, out resolved) && resolved == null, "null texture explicit");
        tk2dBaseSprite missing = new tk2dBaseSprite();
        part.source = missing;
        Check(!ResolveBossChildMaterial(children, part, packet, 16, out resolved), "missing source material rejected");
        missing.renderer.sharedMaterial = new Material();
        Check(!ResolveBossChildMaterial(children, part, packet, 16, out resolved), "wrong shader rejected");
        packet = new byte[16 + BossChildrenWire.RecordSize];
        WriteBossChildMaterial(missing, packet, 16);
        Check(packet[27] == 0, "unrelated shader untouched");
        Check(ResolveBossChildMaterial(children, part, packet, 16, out resolved), "no shader extension accepted");
        AddBossCrackTexture(children, texture);
        AddBossCrackTexture(children, new Texture { name = texture.name });
        Check(!children.valid, "ambiguous texture identity rejected");
        Console.WriteLine("BOSS_CHILD_MATERIAL PASS checks=" + checks);
    }
}
