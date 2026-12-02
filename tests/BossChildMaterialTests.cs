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
    public string materialName;
    public Material() { }
    public Material(Material other)
    {
        materialName = other.materialName;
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
    public Material material { get { return sharedMaterial; } set { sharedMaterial = value; } }
}

public class Transform { public Quaternion rotation; public Vector3 lossyScale; }
public struct Quaternion { public float x, y, z, w; }
public struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3(); } } }
public class tk2dBaseSprite
{
    public Transform transform = new Transform();
    public bool usesOverrideMaterial;
    public Renderer renderer = new Renderer();
    public bool GenerateUV2;
    public int builds;
    public void ForceBuild() { builds++; }
    public bool FlipX, FlipY;
    public Color32 color;
    public float HeightOffGround, attachedZ, attachedY;
    public bool attachedPerpendicular;
    public Material rebuildMaterial;
    private bool perpendicular;
    public bool IsPerpendicular
    {
        get { return perpendicular; }
        set { perpendicular = value; ForceBuild(); if (!usesOverrideMaterial) renderer.sharedMaterial = rebuildMaterial; }
    }
    public void UpdateZDepthAttached(float depth, float y, bool upright)
    { attachedZ = depth; attachedY = y; attachedPerpendicular = upright; }
}

public sealed class tk2dSprite : tk2dBaseSprite { }
public struct Position { public float y, z; }
public struct Color32
{
    public byte r, g, b, a;
    public Color32(byte red, byte green, byte blue, byte alpha) { r = red; g = green; b = blue; a = alpha; }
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
        public readonly ReplaySpriteMesh mesh = new ReplaySpriteMesh();
        public tk2dBaseSprite source;
        public tk2dSprite sprite;
        public Material material;
        public Material overrideColorMaterial;
        public Material overrideColorBaseline;
        public bool roarDummy;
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

    private static void WriteBossChildMaterial(tk2dBaseSprite sprite, byte[] packet, int at)
    {
        BossChildSample sample = new BossChildSample();
        SampleBossChildMaterial(sprite, ref sample);
        WriteBossChildMaterial(ref sample, packet, at);
    }

    private static void WriteBossChildOverrideColor(BossChildView part, byte[] packet, int at)
    {
        WriteBossChildColor(SampleBossChildOverrideColor(part), packet, at);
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
        Material roarNative = new Material();
        roarNative.SetColor("_OverrideColor", new Color(1f, 1f, 1f, 0.2f));
        tk2dBaseSprite roarSource = new tk2dBaseSprite();
        roarSource.renderer.sharedMaterial = roarNative;
        BossChildView roar = new BossChildView { source = roarSource, roarDummy = true };
        byte[] roarBase = new byte[16 + BossChildrenWire.RecordSize];
        WriteBossChildMaterial(roarSource, roarBase, 16);
        Check(roarBase[27] == 0, "roar dummy skips crack material");
        byte[] roarWithColor = new byte[16 + BossChildrenWire.RecordSize + BossChildrenWire.OverrideColorSize];
        WriteBossChildOverrideColor(roar, roarWithColor, 16 + BossChildrenWire.RecordSize);
        Check(BitConverter.ToSingle(roarWithColor, 16 + BossChildrenWire.RecordSize + 12) == 0.2f,
            "roar alpha sampled from renderer material");
        tk2dSprite roarSprite = new tk2dSprite();
        Material roarBaseline = new Material();
        roarBaseline.SetColor("_OverrideColor", new Color(1f, 1f, 1f, 0f));
        roarSprite.renderer.sharedMaterial = roarBaseline;
        roar.sprite = roarSprite;
        ApplyBossChildOverrideColor(roar, roarWithColor, 16 + BossChildrenWire.RecordSize);
        Check(!roar.sprite.usesOverrideMaterial, "override property flag remains false");
        Check(roar.sprite.renderer.sharedMaterial == roar.overrideColorMaterial
            && roar.overrideColorMaterial != roarBaseline, "renderer material owned by view");
        Check(roar.overrideColorMaterial.GetColor("_OverrideColor").a == 0.2f,
            "wire alpha written to rendered material");
        Check(roarBaseline.GetColor("_OverrideColor").a == 0f, "baseline material untouched");
        roarSource.renderer.sharedMaterial = new Material();
        roarSource.renderer.sharedMaterial.SetColor("_OverrideColor", new Color(1f, 1f, 1f, 0.6f));
        WriteBossChildOverrideColor(roar, roarWithColor, 16 + BossChildrenWire.RecordSize);
        ApplyBossChildOverrideColor(roar, roarWithColor, 16 + BossChildrenWire.RecordSize);
        Check(roar.overrideColorMaterial.GetColor("_OverrideColor").a == 0.6f, "later alpha replaces prior alpha");
        roarSprite.renderer.sharedMaterial = roarBaseline;
        ApplyBossChildOverrideColor(roar, roarWithColor, 16 + BossChildrenWire.RecordSize);
        Check(roarSprite.renderer.material == roar.overrideColorMaterial
            && roarSprite.renderer.material.GetColor("_OverrideColor").a == 0.6f,
            "post sprite material refresh applies current alpha without enabling override");
        roarSprite.rebuildMaterial = roarBaseline;
        int expectedBuilds = roarSprite.builds + 1;
        bool previous = false;
        Position position = new Position { y = 4f, z = 2f };
        foreach (bool upright in new[] { false, true, true, false })
        {
            roarWithColor[16 + 10] = (byte)(upright ? 8 : 0);
            position.z += 1f;
            Array.Copy(BitConverter.GetBytes(0.25f), 0, roarWithColor, 16 + 36, 4);
            ApplyMaterialDepthTail(roar, roarWithColor, 16, 16 + BossChildrenWire.RecordSize, position);
            if (previous != upright) expectedBuilds++;
            previous = upright;
            Check(roarSprite.builds == expectedBuilds, "child rebuilds once per perpendicular transition");
            Check(roarSprite.renderer.material == roar.overrideColorMaterial && roarSprite.renderer.material.GetColor("_OverrideColor").a == 0.6f,
                "child override survives orientation rebuild");
            Check(roarSprite.attachedZ == position.z + 0.25f && roarSprite.attachedY == position.y && roarSprite.attachedPerpendicular == upright,
                "child attached depth follows every sample");
        }
        roarSprite.transform.rotation.z = .25f;
        ApplyMaterialDepthTail(roar, roarWithColor, 16, 16 + BossChildrenWire.RecordSize, position);
        Check(roarSprite.builds == ++expectedBuilds, "child rotation rebuilds at same orientation");
        roarSprite.transform.lossyScale.y = -2f;
        ApplyMaterialDepthTail(roar, roarWithColor, 16, 16 + BossChildrenWire.RecordSize, position);
        Check(roarSprite.builds == ++expectedBuilds, "child world scale rebuilds at same orientation");
        roarWithColor = new byte[16 + BossChildrenWire.RecordSize];
        ApplyBossChildOverrideColor(roar, roarWithColor, 16);
        Check(roar.sprite.renderer.sharedMaterial == roarBaseline && roar.overrideColorMaterial == null,
            "baseline restored when override disappears");
        Check(roar.sprite.renderer.sharedMaterial != roarNative, "prefab material never borrowed");
        AddBossCrackTexture(children, texture);
        AddBossCrackTexture(children, new Texture { name = texture.name });
        Check(!children.valid, "ambiguous texture identity rejected");
        Console.WriteLine("BOSS_CHILD_MATERIAL PASS checks=" + checks);
    }
}
