using System;
using System.Collections.Generic;
using UnityEngine;

namespace HarmonyLib
{
    public class Harmony { public void Patch(System.Reflection.MethodInfo method, HarmonyMethod prefix) { } }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public static class AccessTools
    {
        public static System.Reflection.MethodInfo Method(Type type, string name, Type[] args) { return null; }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object instance) { instance.destroyed = true; }
    }
    public class Material : Object
    {
        public static int copies;
        public bool emissive = true;
        public float power;
        public string shader = "BraveLitTk2dUber_Cutout";
        public Material() { }
        public Material(Material source) { copies++; emissive = source.emissive; power = source.power; shader = source.shader; }
        public bool HasProperty(string name) { return emissive; }
        public bool HasProperty(int id) { return id == 1 && emissive; }
        public float GetFloat(string name) { if (!emissive) throw new Exception("absent property read"); return power; }
        public float GetFloat(int id) { return GetFloat("_EmissivePower"); }
        public void SetFloat(string name, float value) { if (!emissive) throw new Exception("absent property write"); power = value; }
        public void SetFloat(int id, float value) { SetFloat("_EmissivePower", value); }
    }
    public class Renderer
    {
        public bool enabled = true;
        public Material sharedMaterial = new Material();
        public Material material
        {
            get { throw new Exception("implicit material instantiation"); }
            set { sharedMaterial = value; }
        }
    }
    public class GameObject
    {
        public bool activeSelf = true, activeInHierarchy = true;
        public tk2dBaseSprite sprite;
        public T GetComponent<T>() where T : class { return sprite as T; }
        public void SetActive(bool active) { activeSelf = activeInHierarchy = active; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Quaternion { public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); } }
    public class Transform
    {
        public string name = "vfx";
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public GameObject gameObject = new GameObject();
        public tk2dSpriteAnimator animator;
        public tk2dBaseSprite sprite;
        public Vector3 localPosition, localEulerAngles, localScale = new Vector3(1f, 1f, 1f);
        public Vector3 position;
        public Quaternion localRotation;
        public int childCount { get { return children.Count; } }
        public Transform GetChild(int index) { return children[index]; }
        public bool IsChildOf(Transform ancestor) { return parent == ancestor || parent != null && parent.IsChildOf(ancestor); }
        public T GetComponent<T>() where T : class { return (animator as T) ?? (sprite as T); }
    }
    public static class Time { public static int frameCount; public static float unscaledTime; }
}

public static class BraveTime { public static float ScaledTimeSinceStartup; }
public class SpriteBoundary { public Renderer renderer = new Renderer(); }
public class tk2dSpriteDefinition { public Material materialInst; }
public class tk2dSpriteCollectionData { public tk2dSpriteDefinition[] spriteDefinitions; }
public class tk2dBaseSprite : SpriteBoundary
{
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE, OVERRIDE_MATERIAL_COMPLEX }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public bool usesOverrideMaterial
    {
        get { return OverrideMaterialMode != SpriteMaterialOverrideMode.NONE; }
        set
        {
            if (!value) OverrideMaterialMode = SpriteMaterialOverrideMode.NONE;
            else if (OverrideMaterialMode == SpriteMaterialOverrideMode.NONE)
                OverrideMaterialMode = SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE;
        }
    }
    public bool FlipX;
    public int spriteId;
    public float HeightOffGround = 0.05f, depth;
    public GameObject gameObject = new GameObject();
    public tk2dSpriteCollectionData collectionInst = new tk2dSpriteCollectionData
        { spriteDefinitions = new[] { new tk2dSpriteDefinition() } };
    public Material frameMaterial
    {
        get { return collectionInst.spriteDefinitions[spriteId].materialInst; }
        set { collectionInst.spriteDefinitions[spriteId].materialInst = value; }
    }
    private Transform m_transform = new Transform();
    private void UpdateZDepthInternal(float target, float worldY) { depth = target; }
    public void ForceUpdateMaterial() { renderer.sharedMaterial = frameMaterial; }
    public void RootDepthUpdate(float parentDepth) { depth = parentDepth - HeightOffGround; }
    public void SetSpriteMaterial(Material material)
    {
        frameMaterial = material;
        if (!usesOverrideMaterial) renderer.sharedMaterial = material;
    }
    public void SetSprite(tk2dSpriteCollectionData collection, int frame)
    {
        collectionInst = collection;
        spriteId = frame;
        if (!usesOverrideMaterial) renderer.sharedMaterial = frameMaterial;
    }
}
public class HealthHaver { public bool HasHealthBar; }
public class AIActor
{
    public string EnemyGuid = "fixture";
    public Transform transform = new Transform();
    public HealthHaver healthHaver;
    public GameObject ShadowObject;
    public T[] GetComponentsInChildren<T>(bool inactive) { return new T[0]; }
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimationFrame { public int spriteId; public tk2dSpriteCollectionData spriteCollection; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting, sessionStarted;
        private bool IsClient { get { return !hosting; } }
        private int hostFloorCounter;
        private const byte ProtocolRevision = 255;
        private sealed class EnemyState
        {
            public AIActor actor;
            public string guid = "fixture";
            public int floor;
            public bool visible = true, visibilityPrimed;
            public Renderer[] visibilityRenderers;
            public Dictionary<Renderer, bool> visibilityChildren;
        }
        private sealed class EnemyVfxDyingBody { public AIActor actor; public float until; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<ushort, EnemyVfxDyingBody> enemyVfxDying = new Dictionary<ushort, EnemyVfxDyingBody>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private bool BroadcastWorldPacket(byte[] packet) { packets.Add(packet); return true; }
        private static AIActor ResolveEnemyResourcePrefab(string guid) { return null; }
        private AIActor EnemyVfxDyingBodyFor(ushort id) { return null; }
        private void LogBoth(string text) { Console.WriteLine(text); }
        private static string EnemyVfxToken(string text) { return text; }
        private static string EnemyVfxNumber(float value) { return value.ToString(); }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private EnemyChildSlot Add(ushort id, tk2dSpriteAnimationClip clip)
        {
            AIActor actor = new AIActor();
            Transform node = new Transform { parent = actor.transform };
            actor.transform.children.Add(node);
            tk2dBaseSprite sprite = new tk2dBaseSprite();
            sprite.frameMaterial = sprite.renderer.sharedMaterial;
            tk2dSpriteAnimator animator = new tk2dSpriteAnimator { CurrentClip = clip, Playing = true,
                enabled = true, Library = new tk2dSpriteAnimation { clips = new[] { clip } },
                transform = node, Sprite = sprite };
            node.animator = animator; node.sprite = sprite;
            EnemyChildSlot slot = new EnemyChildSlot();
            EnemyChildSlotTable table = new EnemyChildSlotTable { guid = "fixture", paths = new[] { "vfx#0" },
                hashes = new[] { EnemyChildAnimatorWire.HashText("vfx#0") } };
            enemyChildEntities[id] = new EnemyChildEntity { actor = actor, table = table, slots = new[] { slot } };
            enemyStates[id] = new EnemyState { actor = actor };
            BindEnemyChildSlot(enemyChildEntities[id], 0);
            return slot;
        }
        private static tk2dSpriteAnimationClip Clip(string name, int length)
        {
            return new tk2dSpriteAnimationClip { name = name, frames = new tk2dSpriteAnimationFrame[length], fps = 12f,
                wrapMode = tk2dSpriteAnimationClip.WrapMode.Once };
        }
        private byte[] Sample(ushort id, int frame)
        {
            int prior = packets.Count;
            SampleEnemyChild(id, enemyStates[id].actor, "fixture", false, frame);
            FlushEnemyChildAnimator(frame);
            return packets.Count == prior ? null : packets[packets.Count - 1];
        }
        private static void EmissionAndHeight()
        {
            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin();
            var clip = Clip("attack_tell_vfx", 25);
            var source = host.Add(1, clip);
            var replica = client.Add(1, clip);
            source.sprite.usesOverrideMaterial = true;
            source.sprite.HeightOffGround = -0.05f;
            source.sprite.renderer.sharedMaterial.power = 45f;
            source.animator.clipTime = 9f;
            client.HandleEnemyChildAnimator(host.Sample(1, 0));
            Check(replica.sprite.renderer.sharedMaterial.power == 45f, "Musketball late first snapshot restores frame4 emission after frame9 arrival");
            Check(replica.sprite.HeightOffGround == -0.05f, "Shelleton samples actual signed height");
            replica.sprite.RootDepthUpdate(12f);
            Check(Math.Abs(replica.sprite.depth - 12.05f) < 0.00001f, "Shelleton height survives subsequent root depth update");
            Material owned = replica.sprite.renderer.sharedMaterial;
            Check(replica.sprite.frameMaterial.power == 0f, "replica emission never mutates shared asset");
            replica.sprite.SetSpriteMaterial(new Material { power = 0f, shader = "next-frame" });
            Check(replica.sprite.renderer.sharedMaterial.power == 45f, "native override emission survives local sprite advance");
            source.sprite.renderer.sharedMaterial.power = 18.75f;
            byte[] next = host.Sample(1, 1);
            Check(next != null, "gradient value changes are sampled without heartbeat wait");
            if (next != null) client.HandleEnemyChildAnimator(next);
            Check(replica.sprite.renderer.sharedMaterial.power == 18.75f, "gradient current value overwrites earlier skipped samples");
            Check(System.Object.ReferenceEquals(owned, replica.sprite.renderer.sharedMaterial), "emission updates reuse owned material");
            Check(host.Sample(1, 2) == null, "unchanged emission and height do not trigger repeated key sends");
            client.ClearEnemyChildAnimator();
            Check(owned.destroyed && !replica.sprite.usesOverrideMaterial, "reset releases material and restores original override mode");
        }
        private static void MaterialTransitions()
        {
            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin();
            var clip = Clip("child", 8);
            var source = host.Add(2, clip); var replica = client.Add(2, clip);
            client.HandleEnemyChildAnimator(host.Sample(2, 0));
            Check(System.Object.ReferenceEquals(replica.sprite.frameMaterial, replica.sprite.renderer.sharedMaterial)
                && !replica.sprite.usesOverrideMaterial, "default emission needs no clone or permanent material override");
            source.sprite.renderer.sharedMaterial.power = 32f;
            client.HandleEnemyChildAnimator(host.Sample(2, 15));
            Check(replica.sprite.renderer.sharedMaterial.power == 32f, "nonoverride material actual emission sampled and applied");
            Material owned = replica.sprite.renderer.sharedMaterial;
            var shadow = new Material { emissive = false, shader = "BraveLitTk2dCustomFalloffTilted" };
            source.sprite.SetSpriteMaterial(shadow); replica.sprite.SetSpriteMaterial(shadow);
            client.HandleEnemyChildAnimator(host.Sample(2, 30));
            Check(System.Object.ReferenceEquals(replica.sprite.renderer.sharedMaterial, shadow)
                && !replica.sprite.usesOverrideMaterial, "nonemissive shader transition remains native");
            Check(owned.destroyed, "replaced frame material releases obsolete clone");
            source.sprite.SetSpriteMaterial(new Material { power = 17f });
            replica.sprite.SetSpriteMaterial(new Material());
            client.HandleEnemyChildAnimator(host.Sample(2, 45));
            owned = replica.sprite.renderer.sharedMaterial;
            client.RemoveEnemyChildEntity(2);
            Check(owned.destroyed && replica.sprite.renderer.sharedMaterial == replica.sprite.frameMaterial,
                "entity removal releases clone and restores current frame material");
        }
        private static void PendingAndMaterialReset()
        {
            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin();
            var clip = Clip("attack_tell_vfx", 25);
            var source = host.Add(5, clip);
            source.sprite.usesOverrideMaterial = true;
            source.sprite.renderer.sharedMaterial.power = 45f;
            source.sprite.HeightOffGround = -0.05f;
            byte[] oldPacket = host.Sample(5, 0);
            client.HandleEnemyChildAnimator(oldPacket);
            source.sprite.renderer.sharedMaterial.power = 22.5f;
            source.sprite.HeightOffGround = 0.05f;
            source.animator.clipTime = 12f;
            client.HandleEnemyChildAnimator(host.Sample(5, 15));
            client.HandleEnemyChildAnimator(oldPacket);
            Check(client.enemyChildPending.Count == 1, "late entity keeps only latest complete visual snapshot");
            var replica = client.Add(5, clip);
            client.TickEnemyChildAnimatorClient();
            Check(client.enemyChildPending.Count == 0 && replica.sprite.renderer.sharedMaterial.power == 22.5f
                && replica.sprite.HeightOffGround == 0.05f, "pending visual state survives skipped event and out-of-order packet");
            Material owned = replica.sprite.renderer.sharedMaterial;
            source.sprite.usesOverrideMaterial = false;
            source.sprite.SetSpriteMaterial(new Material { power = 0f });
            client.HandleEnemyChildAnimator(host.Sample(5, 16));
            Check(owned.destroyed && !replica.sprite.usesOverrideMaterial
                && replica.sprite.renderer.sharedMaterial == replica.sprite.frameMaterial,
                "authority leaving override mode restores native per-frame material switching");
            source.sprite.usesOverrideMaterial = true;
            source.sprite.renderer.sharedMaterial.power = 45f;
            replica.sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
            Material original = replica.sprite.renderer.sharedMaterial;
            client.HandleEnemyChildAnimator(host.Sample(5, 17));
            owned = replica.sprite.renderer.sharedMaterial;
            client.ClearEnemyChildAnimator();
            Check(owned.destroyed && replica.sprite.renderer.sharedMaterial == original
                && replica.sprite.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX,
                "cleanup restores preexisting complex override and its material");
        }
        private static void OrdinaryMaterialCost()
        {
            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin();
            var clip = Clip("ordinary", 8);
            var replicas = new List<EnemyChildSlot>();
            int initial = Material.copies;
            for (ushort id = 10; id < 42; id++)
            {
                var source = host.Add(id, clip);
                var replica = client.Add(id, clip);
                source.sprite.renderer.sharedMaterial.power = 30f;
                replica.sprite.renderer.sharedMaterial.power = 30f;
                replicas.Add(replica);
                for (int frame = 0; frame <= 45; frame += 15)
                    client.HandleEnemyChildAnimator(host.Sample(id, frame));
            }
            Check(Material.copies == initial, "32 ordinary emissive slots across four snapshots create zero material copies");
            host.enemyChildEntities[10].slots[0].sprite.usesOverrideMaterial = true;
            client.HandleEnemyChildAnimator(host.Sample(10, 46));
            Material held = replicas[0].sprite.renderer.sharedMaterial;
            Check(Material.copies == initial + 1 && replicas[0].sprite.usesOverrideMaterial && held.power == 30f,
                "equal power acquires one copy only when authority requires persistent override");
            client.HandleEnemyChildAnimator(host.Sample(10, 61));
            Check(Material.copies == initial + 1 && replicas[0].sprite.renderer.sharedMaterial == held,
                "equal-power override heartbeat reuses existing copy");
            host.enemyChildEntities[11].slots[0].sprite.usesOverrideMaterial = true;
            replicas[1].sprite.usesOverrideMaterial = true;
            client.HandleEnemyChildAnimator(host.Sample(11, 46));
            Check(Material.copies == initial + 1 && replicas[1].sprite.renderer.sharedMaterial == replicas[1].sprite.frameMaterial,
                "matching preexisting override and power need no copy");
            client.ClearEnemyChildAnimator();
            Check(held.destroyed, "single necessary override copy is released on clear");
            foreach (var replica in replicas)
                Check(!replica.sprite.frameMaterial.destroyed && replica.sprite.renderer.sharedMaterial == replica.sprite.frameMaterial,
                    "ordinary slot cleanup preserves asset material");
        }
        private static void ClipAndCollectionMaterials()
        {
            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin();
            var blankMaterial = new Material { power = 0f };
            var tellMaterial = new Material { power = 30f };
            var gunNut = new tk2dSpriteCollectionData { spriteDefinitions = new[] {
                new tk2dSpriteDefinition { materialInst = blankMaterial },
                new tk2dSpriteDefinition { materialInst = tellMaterial } } };
            var blank = Clip("blank", 1); blank.fps = 100f;
            blank.frames[0] = new tk2dSpriteAnimationFrame { spriteCollection = gunNut };
            var twirl = Clip("twirl_right_vfx", 8);
            for (int frame = 0; frame < twirl.frames.Length; frame++)
                twirl.frames[frame] = new tk2dSpriteAnimationFrame { spriteCollection = gunNut, spriteId = 1 };
            var otherMaterial = new Material { power = 17f, shader = "BraveLitTk2dCustomFalloffTiltedCutoutEmissive" };
            var otherCollection = new tk2dSpriteCollectionData { spriteDefinitions = new[] {
                new tk2dSpriteDefinition { materialInst = otherMaterial } } };
            var other = Clip("other_collection", 1);
            other.frames[0] = new tk2dSpriteAnimationFrame { spriteCollection = otherCollection };
            var source = host.Add(6, blank); var replica = client.Add(6, blank);
            source.animator.Library.clips = replica.animator.Library.clips = new[] { blank, twirl, other };
            source.animator.CurrentClip = replica.animator.CurrentClip = null;
            int initial = Material.copies;
            int sample = 0;
            foreach (var clip in new[] { blank, twirl, blank, other })
            {
                source.animator.Play(clip, 0f, 0f, true);
                client.HandleEnemyChildAnimator(host.Sample(6, sample++));
                Check(replica.animator.CurrentClip == clip && replica.sprite.collectionInst == clip.frames[0].spriteCollection
                    && replica.sprite.renderer.sharedMaterial == clip.frames[0].spriteCollection.spriteDefinitions[clip.frames[0].spriteId].materialInst,
                    "Play/Seek selects native material for clip " + clip.name);
            }
            Check(Material.copies == initial, "GunNut blank/twirl material changes and new collection need no copies");
            source.sprite.usesOverrideMaterial = true;
            source.sprite.renderer.sharedMaterial = new Material(otherMaterial) { power = 45f };
            client.HandleEnemyChildAnimator(host.Sample(6, sample++));
            Material oldOwned = replica.sprite.renderer.sharedMaterial;
            replica.sprite.ForceUpdateMaterial();
            Check(replica.sprite.renderer.sharedMaterial == otherMaterial, "native ForceUpdateMaterial detaches owned override");
            int beforeRebind = Material.copies;
            client.HandleEnemyChildAnimator(host.Sample(6, sample + 15));
            Material rebound = replica.sprite.renderer.sharedMaterial;
            Check(oldOwned.destroyed && rebound != oldOwned && rebound.power == 45f
                && rebound.shader == otherMaterial.shader && Material.copies == beforeRebind + 1,
                "next apply rebinds one copy from current renderer after native force update");
            source.animator.Play(twirl, 0f, 0f, true);
            int beforeCollection = Material.copies;
            client.HandleEnemyChildAnimator(host.Sample(6, sample + 16));
            Check(replica.sprite.collectionInst == gunNut && replica.sprite.renderer.sharedMaterial == rebound
                && Material.copies == beforeCollection, "native override survives clip and collection change without copying again");
            replica.sprite.ForceUpdateMaterial();
            Check(replica.sprite.renderer.sharedMaterial == tellMaterial, "force update now resolves material from changed collection");
            client.HandleEnemyChildAnimator(host.Sample(6, sample + 31));
            Check(rebound.destroyed && replica.sprite.renderer.sharedMaterial.power == 45f
                && replica.sprite.renderer.sharedMaterial.shader == tellMaterial.shader,
                "next apply binds changed collection material and releases previous collection copy");
            rebound = replica.sprite.renderer.sharedMaterial;
            var replacement = new Material { power = 12f, shader = "BraveEnemyProjectileEmissive" };
            replica.sprite.renderer.sharedMaterial = replacement;
            client.HandleEnemyChildAnimator(host.Sample(6, sample + 46));
            Check(rebound.destroyed && replica.sprite.renderer.sharedMaterial.shader == replacement.shader
                && replica.sprite.renderer.sharedMaterial.power == 45f,
                "detached clone release preserves actual replacement shader instead of forcing collection material");
            Material finalOwned = replica.sprite.renderer.sharedMaterial;
            client.ClearEnemyChildAnimator();
            Check(finalOwned.destroyed && !otherMaterial.destroyed && !replacement.destroyed
                && replica.sprite.renderer.sharedMaterial == tellMaterial && !replica.sprite.usesOverrideMaterial,
                "clear after collection and renderer changes releases owned materials and restores current collection");
        }
        private static void StaticOnce()
        {
            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin();
            var blank = Clip("blank", 1); blank.fps = 100f;
            var source = host.Add(3, blank); var replica = client.Add(3, blank);
            replica.animator.CurrentClip = null; replica.animator.Playing = false;
            for (int frame = 0; frame < 120; frame++)
            {
                source.animator.Playing = frame % 2 == 0;
                byte[] packet = host.Sample(3, frame);
                replica.animator.Playing = false;
                if (packet != null) client.HandleEnemyChildAnimator(packet);
            }
            Check(host.packets.Count == 8 && host.enemyChildKeySent == 1,
                "GunNut Chain blank 120 alternating samples send initial plus seven heartbeats; actual=" + host.packets.Count);
            Check(replica.animator.calls == 1 && replica.animator.Paused,
                "single Once holds one frame without repeated Play; actual=" + replica.animator.calls);
            source.sprite.FlipX = true;
            byte[] changed = host.Sample(3, 120);
            Check(changed != null, "static Once preserves FlipX changes");
            EnemyChildAnimatorWire.Record decoded;
            EnemyChildAnimatorWire.TryRead(changed, 0, out decoded);
            Check((decoded.flags & EnemyChildAnimatorWire.Playing) == 0
                && (decoded.flags & (EnemyChildAnimatorWire.HasClip | EnemyChildAnimatorWire.FlipX
                    | EnemyChildAnimatorWire.Visible | EnemyChildAnimatorWire.Active | EnemyChildAnimatorWire.HasTransform))
                    == (EnemyChildAnimatorWire.HasClip | EnemyChildAnimatorWire.FlipX | EnemyChildAnimatorWire.Visible
                        | EnemyChildAnimatorWire.Active | EnemyChildAnimatorWire.HasTransform),
                "single Once normalizes only playback bit");
            source.sprite.HeightOffGround = 0.2f;
            changed = host.Sample(3, 121);
            Check(changed != null, "static Once preserves height changes");
            var multi = host.Add(4, Clip("multi", 8));
            multi.animator.clipTime = 7f; host.Sample(4, 0);
            multi.animator.clipTime = 0f; host.Sample(4, 1);
            Check(multi.generation == 1, "multi-frame Once restart still advances generation");
            multi.animator.Playing = false; host.Sample(4, 2);
            multi.animator.Playing = true; host.Sample(4, 3);
            Check(multi.generation == 2, "multi-frame stop/start still advances generation");
            multi.animator.CurrentClip.wrapMode = tk2dSpriteAnimationClip.WrapMode.Loop;
            multi.animator.clipTime = 7; host.Sample(4, 4);
            multi.animator.clipTime = 0; host.Sample(4, 5);
            Check(multi.generation == 2, "Loop wrap does not advance generation");
        }

        private static void ClipMetadataFollowsLibraryAndName()
        {
            var host = new EtgMultiplayerPlugin { hosting = true };
            var clip = Clip("idle", 2);
            var slot = host.Add(0, clip);
            var record = new EnemyChildAnimatorWire.Record();
            string name;
            ReadEnemyChildSlot(slot, false, ref record, out name);
            Check(record.clipIndex == 0 && record.clipHash == EnemyChildAnimatorWire.HashText("idle"),
                "initial clip metadata matches the animation library");
            slot.animator.Library.clips = new[] { Clip("other", 2), clip };
            ReadEnemyChildSlot(slot, false, ref record, out name);
            Check(record.clipIndex == 1 && record.clipHash == EnemyChildAnimatorWire.HashText("idle"),
                "replacing the clip array updates the index for the same clip");
            clip.name = "changed";
            ReadEnemyChildSlot(slot, false, ref record, out name);
            Check(record.clipIndex == 1 && record.clipHash == EnemyChildAnimatorWire.HashText("changed"),
                "renaming the same clip updates the hash");
        }

        public static int Main()
        {
            enemyChildTraceMode = 0; enemyChildHooksReady = true;
            EmissionAndHeight(); MaterialTransitions(); PendingAndMaterialReset(); StaticOnce();
            OrdinaryMaterialCost(); ClipAndCollectionMaterials();
            ClipMetadataFollowsLibraryAndName();
            Console.WriteLine("CHILD_VISUAL checks=" + checks + " failures=" + failures + " offline native-boundary stubs");
            return failures == 0 ? 0 : 1;
        }
    }
}
