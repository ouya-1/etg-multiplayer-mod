using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace UnityEngine
{
    public class Texture { public int width = 1024, height = 512; }
    public class Texture2D : Texture { public static readonly Texture2D whiteTexture = new Texture2D(); }
    public class Material { public Texture mainTexture; }
    public class Renderer { public Material sharedMaterial; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float left, float bottom, float horizontal, float vertical)
        { x = left; y = bottom; width = horizontal; height = vertical; }
    }
    public struct Color
    {
        public float red, green, blue, alpha;
        public Color(float red, float green, float blue, float alpha)
        { this.red = red; this.green = green; this.blue = blue; this.alpha = alpha; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
    }
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
    }
    public static class GUI
    {
        public static Color color;
        public static Texture LastTexture;
        public static Rect LastUv;
        public static int Draws;
        public static void DrawTextureWithTexCoords(Rect area, Texture texture, Rect uv, bool alpha)
        { LastTexture = texture; LastUv = uv; Draws++; }
        public static void DrawTexture(Rect area, Texture texture) { }
        public static void Label(Rect area, string caption, object style) { }
    }
    public class GameObject { public tk2dBaseSprite Body; }
}

public enum PlayableCharacters { Pilot, Convict, Robot, Ninja, Cosmonaut, Soldier, Guide, CoopCultist, Bullet, Eevee, Gunslinger }
public class tk2dSpriteDefinition { public Material material; public Vector2[] uvs; }
public class tk2dSpriteCollectionData { public tk2dSpriteDefinition[] spriteDefinitions; }
public class tk2dBaseSprite { public tk2dSpriteCollectionData Collection; public int spriteId; public Renderer renderer; }
public class PlayerController { public tk2dBaseSprite sprite; }
public class GameManager { public static GameManager Instance; public PlayerController PrimaryPlayer; }
public class dfAtlas
{
    public class ItemInfo { public Texture2D texture; public Rect region; }
    public readonly Dictionary<string, ItemInfo> Items = new Dictionary<string, ItemInfo>();
    public Material Material;
    public Texture2D Texture { get { return Material == null ? null : Material.mainTexture as Texture2D; } }
    public ItemInfo this[string name] { get { ItemInfo item; return Items.TryGetValue(name, out item) ? item : null; } }
}
public static class BraveResources { public static object Load(string name, string suffix) { return null; } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private int mySlot;
        private bool settlementFinalized;
        private sealed class SettlementViewRow { public int slot; }
        private sealed class PlayerRunStats { public byte character = 255; }
        private sealed class SettlementPortrait { public Texture texture; public Rect uv; }
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, PlayerRunStats> settlementStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, SettlementPortrait> settlementPortraits = new Dictionary<int, SettlementPortrait>();
        private readonly Dictionary<int, Texture> nativePortraits = new Dictionary<int, Texture>();
        private readonly Dictionary<int, Rect> nativePortraitUvs = new Dictionary<int, Rect>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private static tk2dBaseSprite BodySpriteFor(int slot, GameObject ghost) { return ghost.Body; }
        private static string DeathSummaryPortrait(PlayableCharacters character) { return "death_" + character; }
        private static bool TryResolveDeathAtlasSprite(string name, ref Texture texture, ref Rect uv) { return false; }
        private static object CardCellStyle(float scale, Color color) { return null; }
        private static void LogBoth(string message) { }
        private static class WikiSettlementPortraits
        {
            public static Texture Available;
            public static bool TryGet(int character, out Texture texture) { texture = Available; return texture != null; }
        }
        private static int checks, failures;
        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + message);
        }
        private static bool Near(float first, float second) { return Math.Abs(first - second) < 0.00001f; }
        private static bool SameUv(Rect actual, Rect expected)
        {
            return Near(actual.x, expected.x) && Near(actual.y, expected.y)
                && Near(actual.width, expected.width) && Near(actual.height, expected.height);
        }
        private static tk2dBaseSprite Body(Texture texture)
        {
            return new tk2dBaseSprite { Collection = new tk2dSpriteCollectionData { spriteDefinitions = new[] {
                new tk2dSpriteDefinition { material = new Material { mainTexture = texture }, uvs = new[] {
                    new Vector2(0.125f, 0.25f), new Vector2(0.375f, 0.25f),
                    new Vector2(0.125f, 0.625f), new Vector2(0.375f, 0.625f) } } } } };
        }
        private static void BodyCases()
        {
            var plugin = new EtgMultiplayerPlugin();
            var texture = new Texture();
            tk2dBaseSprite body = Body(texture);
            Rect expected = new Rect(0.125f, 0.25f, 0.25f, 0.375f);
            Texture actual;
            Rect uv;
            Check(plugin.TryMakePortrait(body, out actual, out uv) && actual == texture,
                "body resolver keeps native texture");
            Check(SameUv(uv, expected), "body resolver spans all four native UV corners without V flip");
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController { sprite = body } };
            plugin.DrawCardPortrait(new SettlementViewRow { slot = 0 }, new Rect(0, 0, 104, 104));
            Check(GUI.LastTexture == texture && SameUv(GUI.LastUv, expected),
                "pending participant without stats draws current local body region");
            plugin.ghosts[1] = new GameObject { Body = Body(texture) };
            plugin.runStats[1] = new PlayerRunStats();
            plugin.DrawCardPortrait(new SettlementViewRow { slot = 1 }, new Rect(0, 0, 104, 104));
            Check(GUI.LastTexture == texture && SameUv(GUI.LastUv, expected),
                "unknown remote character draws ghost body region");
            plugin.CaptureSettlementPortraits();
            Check(plugin.settlementPortraits.Count == 2, "capture includes local and ghost bodies");
            GameManager.Instance = null;
            plugin.ghosts.Clear();
            plugin.DrawCardPortrait(new SettlementViewRow { slot = 1 }, new Rect(0, 0, 104, 104));
            Check(GUI.LastTexture == texture && SameUv(GUI.LastUv, expected),
                "captured body region remains correct after native body disappears");
            plugin.settlementFinalized = true;
            plugin.settlementStats[1] = new PlayerRunStats { character = 0 };
            var wiki = new Texture();
            WikiSettlementPortraits.Available = wiki;
            plugin.DrawCardPortrait(new SettlementViewRow { slot = 1 }, new Rect(0, 0, 104, 104));
            Check(GUI.LastTexture == wiki && SameUv(GUI.LastUv, new Rect(0, 0, 1, 1)),
                "known character still prefers full Wiki portrait");
            WikiSettlementPortraits.Available = null;
            body.renderer = new Renderer { sharedMaterial = new Material { mainTexture = texture } };
            body.Collection.spriteDefinitions[0].material = null;
            Check(plugin.TryMakePortrait(body, out actual, out uv) && actual == texture && SameUv(uv, expected),
                "existing renderer material fallback keeps native UVs");
            Check(!plugin.TryMakePortrait(null, out actual, out uv), "missing body keeps failure behavior");
        }
        private static void AtlasCases()
        {
            var texture = new Texture2D();
            var individual = new Texture2D { width = 48, height = 64 };
            Rect expected = new Rect(0.125f, 0.25f, 0.1875f, 0.375f);
            var atlas = new dfAtlas { Material = new Material { mainTexture = texture } };
            atlas.Items["talking_bar_character_window_convict_001"] = new dfAtlas.ItemInfo {
                texture = individual, region = expected };
            Texture actual = null;
            Rect uv = new Rect();
            Check(TryResolveAtlasSprite(atlas, "talking_bar_character_window_convict_001", ref actual, ref uv),
                "native atlas sprite resolves");
            Check(actual == texture, "atlas material texture wins over source item texture");
            Check(SameUv(uv, expected), "atlas region is already normalized and is not V flipped");
            atlas.Items["talking_bar_character_window_convict_001"].texture = null;
            Check(TryResolveAtlasSprite(atlas, "talking_bar_character_window_convict_001", ref actual, ref uv)
                && actual == texture && SameUv(uv, expected), "packed item without individual texture resolves");
            var plugin = new EtgMultiplayerPlugin();
            plugin.ResolveNativePortraits(atlas);
            plugin.runStats[0] = new PlayerRunStats { character = 0 };
            plugin.DrawCardPortrait(new SettlementViewRow { slot = 0 }, new Rect(0, 0, 104, 104));
            Check(GUI.LastTexture == texture && SameUv(GUI.LastUv, expected),
                "native portrait atlas fallback reaches GUI with original region");
            Check(!TryResolveAtlasSprite(atlas, "absent", ref actual, ref uv), "absent atlas item remains absent");
            atlas.Material = null;
            Check(!TryResolveAtlasSprite(atlas, "talking_bar_character_window_convict_001", ref actual, ref uv),
                "unrenderable atlas does not substitute an unrelated source texture");
        }
        public static int Main()
        {
            BodyCases();
            AtlasCases();
            Console.WriteLine("SETTLEMENT_PORTRAIT_UV checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
