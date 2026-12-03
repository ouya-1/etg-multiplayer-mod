using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(Object value) { }
    }
    public static class Time { public static float unscaledTime; }
}

public sealed class Shader
{
    public string name;
    public Shader(string value) { name = value; }
}

public static class ShaderCache
{
    public static Shader Acquire(string name) { return new Shader(name); }
}

public sealed class Texture
{
    public string name;
    public Texture(string value = "") { name = value; }
}

public sealed class Material : UnityEngine.Object
{
    private readonly Dictionary<string, Texture> textures = new Dictionary<string, Texture>();
    private readonly HashSet<string> keywords = new HashSet<string>();
    public Shader shader;
    public Material() { }
    public Material(Material other)
    {
        shader = other.shader;
        foreach (KeyValuePair<string, Texture> entry in other.textures) textures[entry.Key] = entry.Value;
        foreach (string keyword in other.keywords) keywords.Add(keyword);
    }
    public bool HasProperty(string name) { return textures.ContainsKey(name); }
    public void SetTexture(string name, Texture value) { textures[name] = value; }
    public Texture GetTexture(string name)
    {
        Texture value;
        return textures.TryGetValue(name, out value) ? value : null;
    }
    public void EnableKeyword(string name) { keywords.Add(name); }
    public void DisableKeyword(string name) { keywords.Remove(name); }
    public bool IsKeywordEnabled(string name) { return keywords.Contains(name); }
}

public class Renderer
{
    public Material sharedMaterial;
    public virtual Material material
    {
        get { return sharedMaterial; }
        set { sharedMaterial = value; }
    }
}

public sealed class SpriteRenderer : Renderer
{
    private Material instance;
    public override Material material
    {
        get
        {
            if (instance == null) instance = sharedMaterial == null ? null : new Material(sharedMaterial);
            return instance;
        }
        set
        {
            instance = value;
            sharedMaterial = value;
        }
    }
}

public sealed class tk2dBaseSprite
{
    public Renderer renderer = new SpriteRenderer();
    public bool usesOverrideMaterial;
    public int depthWrites;
    public void UpdateZDepth() { depthWrites++; }
}

public sealed class LichIntroDoer
{
    public Texture CosmicTex;
}

public sealed class AIActor
{
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public LichIntroDoer doer;
    public Shader OverrideBlackPhantomShader;
    public T GetComponentInChildren<T>(bool includeInactive) where T : class
    {
        return doer as T;
    }
}

public sealed class EnemyState
{
    public AIActor actor;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks;
        private bool IsClient;
        private bool sessionStarted = true;
        private const byte ProtocolRevision = 212;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, EnemyState> hostBossCandidates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return hostBossCandidates.Count != 0; } }
        private readonly List<byte[]> sent = new List<byte[]>();

        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) throw new Exception("FAIL " + label);
        }

        private bool BroadcastWorldPacket(byte[] packet)
        {
            sent.Add(packet);
            return true;
        }

        private static AIActor CosmicActor(string textureName)
        {
            AIActor actor = new AIActor();
            actor.doer = new LichIntroDoer { CosmicTex = new Texture(textureName) };
            Material material = new Material { shader = new Shader("Brave/PlayerShaderEevee") };
            material.SetTexture("_EeveeTex", actor.doer.CosmicTex);
            material.EnableKeyword("BRIGHTNESS_CLAMP_OFF");
            material.DisableKeyword("BRIGHTNESS_CLAMP_ON");
            actor.sprite.renderer.sharedMaterial = material;
            actor.sprite.usesOverrideMaterial = true;
            return actor;
        }

        private static AIActor OrdinaryActor(string shader)
        {
            AIActor actor = new AIActor();
            SpriteRenderer renderer = (SpriteRenderer)actor.sprite.renderer;
            renderer.sharedMaterial = new Material { shader = new Shader(shader) };
            renderer.material = renderer.sharedMaterial;
            renderer.material.EnableKeyword("BRIGHTNESS_CLAMP_ON");
            return actor;
        }

        private void Cases()
        {
            byte[] active = LichCosmicWire.Build(7, 3, true, "Brave/PlayerShaderEevee", "cosmic", 1, ProtocolRevision);
            Check(LichCosmicWire.Valid(active, ProtocolRevision), "active packet validates");
            Check(LichCosmicWire.ReadId(active) == 7 && LichCosmicWire.ReadSequence(active) == 3
                && LichCosmicWire.IsActive(active) && LichCosmicWire.ReadShader(active) == "Brave/PlayerShaderEevee"
                && LichCosmicWire.ReadTexture(active) == "cosmic" && LichCosmicWire.ReadKeywords(active) == 1,
                "active fields roundtrip");
            byte[] inactive = LichCosmicWire.Build(7, 4, false, "", "", 0, ProtocolRevision);
            Check(LichCosmicWire.Valid(inactive, ProtocolRevision) && !LichCosmicWire.IsActive(inactive),
                "inactive packet validates without material");
            byte[] old = (byte[])active.Clone();
            old[7] = 211;
            Check(!LichCosmicWire.Valid(old, ProtocolRevision), "old revision rejected");
            byte[] shortPacket = new byte[active.Length - 1];
            Array.Copy(active, shortPacket, shortPacket.Length);
            Check(!LichCosmicWire.Valid(shortPacket, ProtocolRevision), "old or truncated length rejected");
            byte[] bad = (byte[])active.Clone();
            bad[10] = 2;
            Check(!LichCosmicWire.Valid(bad, ProtocolRevision), "unknown record flag rejected");
            bad = (byte[])active.Clone();
            Array.Clear(bad, 11, 4);
            Check(!LichCosmicWire.Valid(bad, ProtocolRevision), "zero sequence rejected");
            bad = (byte[])inactive.Clone();
            bad[17] = 1;
            Check(!LichCosmicWire.Valid(bad, ProtocolRevision), "inactive keyword rejected");
            bad = (byte[])active.Clone();
            bad[17] = (byte)0xFF;
            Check(!LichCosmicWire.Valid(bad, ProtocolRevision), "unknown keyword rejected");

            AIActor host = CosmicActor("cosmic");
            enemyStates[7] = new EnemyState { actor = host };
            hostBossCandidates[7] = enemyStates[7];
            TickLichCosmic(0f);
            Check(sent.Count == 1 && LichCosmicWire.IsActive(sent[0])
                && LichCosmicWire.ReadShader(sent[0]) == "Brave/PlayerShaderEevee"
                && LichCosmicWire.ReadTexture(sent[0]) == "cosmic"
                && LichCosmicWire.ReadKeywords(sent[0]) == 1, "host captures actual cosmic material");
            host.sprite.renderer.sharedMaterial = new Material { shader = new Shader("Sprites/Default") };
            host.sprite.usesOverrideMaterial = false;
            TickLichCosmic(2f);
            Check(sent.Count == 2 && !LichCosmicWire.IsActive(sent[1]), "host publishes ordinary restore");

            AIActor ordinary = OrdinaryActor("Brave/LitCutoutUberPhantom");
            enemyStates[8] = new EnemyState { actor = ordinary };
            TickLichCosmic(4f);
            Check(sent.Count == 2, "ordinary jammed is not captured");
            AIActor normal = OrdinaryActor("Sprites/Default");
            enemyStates[9] = new EnemyState { actor = normal };
            hostBossCandidates[9] = enemyStates[9];
            TickLichCosmic(6f);
            Check(sent.Count == 2, "ordinary lich is not captured");

            IsClient = true;
            enemyStates.Clear();
            sent.Clear();
            HandleLichCosmic(active);
            Check(pendingLichCosmics.ContainsKey(7), "pending before definition");
            AIActor client = OrdinaryActor("Sprites/Default");
            client.doer = null;
            enemyStates[7] = new EnemyState { actor = client };
            ApplyPendingLichCosmics();
            Check(pendingLichCosmics.ContainsKey(7), "pending survives missing local texture");
            client.doer = new LichIntroDoer { CosmicTex = new Texture("cosmic") };
            ApplyPendingLichCosmics();
            Check(lichCosmics.ContainsKey(7) && !pendingLichCosmics.ContainsKey(7),
                "late definition applies pending");
            Check(client.sprite.renderer.sharedMaterial.shader.name == "Brave/PlayerShaderEevee"
                && client.sprite.renderer.sharedMaterial.GetTexture("_EeveeTex") == client.doer.CosmicTex
                && client.sprite.renderer.sharedMaterial.IsKeywordEnabled("BRIGHTNESS_CLAMP_OFF")
                && !client.sprite.renderer.sharedMaterial.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON"),
                "client shader texture and keyword applied");
            HandleLichCosmic(inactive);
            Check(lichCosmics.ContainsKey(7), "inactive keeps client material baseline");
            Check(client.sprite.renderer.sharedMaterial.shader.name == "Sprites/Default"
                && client.sprite.renderer.sharedMaterial.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON")
                && !client.sprite.renderer.sharedMaterial.IsKeywordEnabled("BRIGHTNESS_CLAMP_OFF"),
                "ordinary shader and keyword restored");

            byte[] activeRefresh = LichCosmicWire.Build(7, 5, true, "Brave/PlayerShaderEevee",
                "cosmic", 1, ProtocolRevision);
            HandleLichCosmic(activeRefresh);
            Check(lichCosmics.ContainsKey(7), "captured baseline survives active refresh");
            Check(lichCosmics[7].originalSharedMaterial != null, "captured baseline reused");
            ClearLichCosmic();
            Check(!lichCosmics.ContainsKey(7) && !pendingLichCosmics.ContainsKey(7),
                "clear drops client visual state");
            Check(client.sprite.renderer.sharedMaterial.shader.name == "Sprites/Default",
                "clear restores ordinary shader");

            for (ushort id = 100; id < 133; id++)
                HandleLichCosmic(LichCosmicWire.Build(id, 1, true, "Brave/PlayerShaderEevee", "cosmic", 1, ProtocolRevision));
            Check(pendingLichCosmics.Count == 32, "missing Lich definitions are bounded");
            UnityEngine.Time.unscaledTime += 16f;
            ApplyPendingLichCosmics();
            Check(pendingLichCosmics.Count == 28, "pending Lich expiry uses the per-tick budget");
            for (int tick = 0; tick < 7; tick++) ApplyPendingLichCosmics();
            Check(pendingLichCosmics.Count == 0 && lichCosmics.Count == 0, "expired unapplied Lich state removed");
            AIActor late = OrdinaryActor("Sprites/Default");
            late.doer = new LichIntroDoer { CosmicTex = new Texture("cosmic") };
            enemyStates[100] = new EnemyState { actor = late };
            HandleLichCosmic(LichCosmicWire.Build(100, 1, true, "Brave/PlayerShaderEevee", "cosmic", 1, ProtocolRevision));
            Check(late.sprite.renderer.sharedMaterial.shader.name == "Brave/PlayerShaderEevee"
                && pendingLichCosmics.Count == 0, "fresh same-sequence repeat can recover a late Lich definition");
        }

        public void Run()
        {
            try
            {
                Cases();
                Console.WriteLine("LICH_COSMIC PASS checks=" + checks + "; nativeUnityExecution=false");
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                Environment.Exit(1);
            }
        }
    }
}

public static class LichCosmicTests
{
    public static void Main()
    {
        new EtgMultiplayer.EtgMultiplayerPlugin().Run();
    }
}
