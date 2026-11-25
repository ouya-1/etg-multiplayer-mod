using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public int DestroyRequests;
        public static void Destroy(Object resource) { if (resource != null) resource.DestroyRequests++; }
    }

    public class Texture : Object { }
    public enum RenderTextureFormat { ARGB32 }
    public enum FilterMode { Point }
    public enum TextureWrapMode { Clamp }
    public class RenderTexture : Texture
    {
        public static readonly List<RenderTexture> Created = new List<RenderTexture>();
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
        public RenderTexture(int width, int height, int depth, RenderTextureFormat format) { Created.Add(this); }
        public void Create() { }
    }

    public class Material : Object { public Texture mainTexture; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public struct Color { public static Color white { get { return new Color(); } } }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float left, float top, float horizontal, float vertical)
        { x = left; y = top; width = horizontal; height = vertical; }
    }
    public struct Bounds { public Vector3 center, size; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
    public class Transform { public Vector3 position, localScale; public Quaternion localRotation; }
    public class MeshRenderer { public bool enabled; }
    public class GameObject : Object
    {
        public int layer;
        public readonly Transform transform = new Transform();
        public readonly MeshRenderer Renderer = new MeshRenderer();
        public tk2dClippedSprite Sprite;
        public T GetComponent<T>() where T : class
        {
            if (typeof(T) == typeof(tk2dClippedSprite)) return Sprite as T;
            if (typeof(T) == typeof(MeshRenderer)) return Renderer as T;
            return null;
        }
    }
    public class Camera : Object
    {
        public readonly GameObject gameObject = new GameObject();
        public float aspect, orthographicSize;
        public RenderTexture targetTexture;
        public void Render() { }
    }
}

public class tk2dSpriteDefinition
{
    public enum FlipMode { None, Tk2d, TPackerCW }
    public FlipMode flipped;
    public Vector2[] uvs = { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
    public Material materialInst, material;
    public Vector3 untrimmedBoundsDataExtents = new Vector3(1f, 1f, 0f);
}
public class tk2dSpriteCollectionData { public tk2dSpriteDefinition[] spriteDefinitions; }
public class tk2dBaseSprite
{
    public tk2dSpriteCollectionData Collection;
    public static tk2dClippedSprite AddComponent<T>(GameObject stage, tk2dSpriteCollectionData collection, int spriteId)
    {
        stage.Sprite = new tk2dClippedSprite();
        stage.Sprite.SetSprite(collection, spriteId);
        return stage.Sprite;
    }
}
public class tk2dClippedSprite
{
    private tk2dSpriteDefinition definition;
    public Vector3 scale;
    public Color color;
    public bool ignoresTiltworldDepth;
    public void SetSprite(tk2dSpriteCollectionData collection, int spriteId) { definition = collection.spriteDefinitions[spriteId]; }
    public void Build() { }
    public Bounds GetUntrimmedBounds() { return new Bounds { size = definition.untrimmedBoundsDataExtents }; }
}
public class Gun
{
    public int PickupObjectId, DefaultSpriteID;
    public tk2dBaseSprite Sprite;
    public tk2dBaseSprite GetSprite() { return Sprite; }
}
public class PlayerInventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public class PlayerController { public PlayerInventory inventory = new PlayerInventory(); }
public class GameManager { public static GameManager Instance; public PlayerController[] AllPlayers; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private const ushort NoRemoteGun = ushort.MaxValue;
        private sealed class Peer { internal ushort remoteGunId; internal int remoteGunSprite; }
        private sealed class GunVisualResource { internal tk2dSpriteCollectionData collection; internal int spriteId; }
        private sealed class RemoteWeaponDescriptor { internal uint collectionHash; internal int baseSpriteId; }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<ushort, GunVisualResource> resources = new Dictionary<ushort, GunVisualResource>();
        private readonly Dictionary<int, RemoteWeaponDescriptor> descriptors = new Dictionary<int, RemoteWeaponDescriptor>();
        private Peer PeerForSlot(int slot) { Peer peer; return peers.TryGetValue(slot, out peer) ? peer : null; }
        private GunVisualResource ResolveGunVisual(ushort pickupId)
        { GunVisualResource resource; return resources.TryGetValue(pickupId, out resource) ? resource : null; }
        private RemoteWeaponDescriptor DescriptorFor(int slot)
        { RemoteWeaponDescriptor descriptor; return descriptors.TryGetValue(slot, out descriptor) ? descriptor : null; }
        private uint CollectionHash(tk2dSpriteCollectionData collection) { return 1; }
        private GunVisualResource ResolveGunVisualByHash(uint collectionHash, int spriteId) { return null; }
        private void LogBoth(string message) { }
        private void ClearDropInfoIcon() { }
        private void NormalizeSettlementIconMaterial(MeshRenderer renderer) { }
        private bool EnsureSettlementIconRenderer()
        {
            if (settlementIconStage == null) settlementIconStage = new GameObject();
            if (settlementIconCamera == null) settlementIconCamera = new Camera();
            return true;
        }

        private static int checks, failures;
        private static void Check(bool condition, string description)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + description); }
        }
        private static tk2dSpriteCollectionData Collection(bool renderable)
        {
            return new tk2dSpriteCollectionData { spriteDefinitions = new[] {
                new tk2dSpriteDefinition { material = new Material { mainTexture = new Texture() },
                    untrimmedBoundsDataExtents = renderable ? new Vector3(2f, 1f, 0f) : new Vector3() } } };
        }
        private static Gun LocalGun(int pickupId, bool renderable)
        {
            return new Gun { PickupObjectId = pickupId,
                Sprite = new tk2dBaseSprite { Collection = Collection(renderable) } };
        }
        private static EtgMultiplayerPlugin Scenario(params Gun[] localGuns)
        {
            RenderTexture.Created.Clear();
            var player = new PlayerController();
            player.inventory.AllGuns.AddRange(localGuns);
            GameManager.Instance = new GameManager { AllPlayers = new[] { player } };
            return new EtgMultiplayerPlugin();
        }
        private void RemoteGun(int slot, ushort pickupId, bool renderable)
        {
            peers[slot] = new Peer { remoteGunId = pickupId };
            resources[pickupId] = new GunVisualResource { collection = Collection(renderable) };
        }
        private static void AllRetiredOnce(string scenario)
        {
            foreach (RenderTexture texture in RenderTexture.Created)
                Check(texture.DestroyRequests == 1, scenario + " each allocated target retired exactly once");
        }

        private static void TestLocalAndRemoteCollision()
        {
            var plugin = Scenario(LocalGun(42, true));
            plugin.RemoteGun(1, 42, true);
            plugin.CaptureRuntimeWeaponIcons();
            Check(RenderTexture.Created.Count == 2, "local and remote both use actual native-render allocation path");
            Check(plugin.settlementRuntimeWeaponIcons.Count == 1, "same pickup ID remains one cache entry");
            Check(RenderTexture.Created[0].DestroyRequests == 1, "local target retired when remote target replaces it");
            Check(plugin.settlementRuntimeWeaponIcons[42].texture == RenderTexture.Created[1], "latest remote image remains selected");
            Check(RenderTexture.Created[1].DestroyRequests == 0, "selected target stays live for drawing");
            plugin.ClearSettlementIconCache();
            AllRetiredOnce("local/remote collision");
            plugin.ClearSettlementIconCache();
            AllRetiredOnce("repeated cleanup");
        }

        private static void TestLocalDuplicatesAndFailedReplacement()
        {
            Gun invalid = LocalGun(42, true);
            invalid.DefaultSpriteID = -1;
            var plugin = Scenario(LocalGun(42, true), LocalGun(42, true), invalid);
            plugin.CaptureRuntimeWeaponIcons();
            Check(RenderTexture.Created.Count == 2, "invalid local sprite produces no replacement target");
            Check(RenderTexture.Created[0].DestroyRequests == 1, "earlier local duplicate retired");
            Check(plugin.settlementRuntimeWeaponIcons[42].texture == RenderTexture.Created[1], "failed replacement retains last successful image");
            Check(RenderTexture.Created[1].DestroyRequests == 0, "failed replacement does not retire selected target");
            plugin.ClearSettlementIconCache();
            AllRetiredOnce("local duplicates");
        }

        private static void TestRemoteDuplicatesAndUniqueIds()
        {
            var plugin = Scenario(LocalGun(7, true));
            plugin.RemoteGun(1, 42, true);
            plugin.RemoteGun(2, 42, true);
            plugin.RemoteGun(3, 42, true);
            plugin.CaptureRuntimeWeaponIcons();
            Check(RenderTexture.Created.Count == 4, "three remote slots and one distinct local target allocated");
            Check(plugin.settlementRuntimeWeaponIcons.Count == 2, "distinct pickup IDs remain separate");
            Check(RenderTexture.Created[0].DestroyRequests == 0, "distinct local target stays live");
            Check(RenderTexture.Created[1].DestroyRequests == 1 && RenderTexture.Created[2].DestroyRequests == 1,
                "each replaced remote target retired before final cleanup");
            Check(plugin.settlementRuntimeWeaponIcons[42].texture == RenderTexture.Created[3], "last remote slot still wins");
            Check(RenderTexture.Created[3].DestroyRequests == 0, "last remote image stays live");
            plugin.ClearSettlementIconCache();
            AllRetiredOnce("remote duplicates");
        }

        private static void TestBorrowedFallback()
        {
            var plugin = Scenario(LocalGun(42, true));
            plugin.RemoteGun(1, 42, false);
            Texture atlas = plugin.resources[42].collection.spriteDefinitions[0].material.mainTexture;
            plugin.CaptureRuntimeWeaponIcons();
            Check(RenderTexture.Created.Count == 1, "zero geometry uses borrowed atlas without target allocation");
            Check(RenderTexture.Created[0].DestroyRequests == 1, "borrowed fallback retires replaced owned target");
            Check(plugin.settlementRuntimeWeaponIcons[42].texture == atlas, "borrowed fallback still becomes selected image");
            Check(atlas.DestroyRequests == 0, "replacement preserves shared atlas");
            plugin.ClearSettlementIconCache();
            Check(atlas.DestroyRequests == 0, "final cleanup preserves shared atlas");
            AllRetiredOnce("borrowed fallback");
        }

        private static void TestCaptureAgain()
        {
            var plugin = Scenario(LocalGun(42, true));
            plugin.CaptureRuntimeWeaponIcons();
            RenderTexture first = RenderTexture.Created[0];
            plugin.CaptureRuntimeWeaponIcons();
            Check(first.DestroyRequests == 1, "new capture retires previous capture");
            Check(RenderTexture.Created.Count == 2 && RenderTexture.Created[1].DestroyRequests == 0,
                "new capture keeps its own target live");
            plugin.ClearSettlementIconCache();
            AllRetiredOnce("capture again");
        }

        public static int Main()
        {
            TestLocalAndRemoteCollision();
            TestLocalDuplicatesAndFailedReplacement();
            TestRemoteDuplicatesAndUniqueIds();
            TestBorrowedFallback();
            TestCaptureAgain();
            Console.WriteLine("RUNTIME_WEAPON_ICON_LIFETIME checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
