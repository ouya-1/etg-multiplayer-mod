using System;
using System.Collections.Generic;
using UnityEngine;
using EtgMultiplayer;

namespace UnityEngine
{
    public partial class Component
    {
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) where T : Component
        { gameObject.GetComponentsInChildren(includeInactive, result); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : Component
        {
            List<T> matches = new List<T>();
            gameObject.GetComponentsInChildren(includeInactive, matches);
            return matches.Count == 0 ? null : matches[0];
        }
        public T GetComponentInParent<T>() where T : class
        {
            GameObject.parentLookups++;
            for (Transform current = transform; current != null; current = current.parent)
            {
                if (!current.gameObject.activeInHierarchy) continue;
                T component = current.gameObject.GetComponent<T>();
                if (component != null) return component;
            }
            return null;
        }
    }
    public partial class Transform
    {
        private Transform owner;
        public readonly List<Transform> children = new List<Transform>();
        public Transform parent
        {
            get { return owner; }
            set
            {
                if (owner != null) owner.children.Remove(this);
                owner = value;
                if (owner != null) owner.children.Add(this);
            }
        }
        public int hierarchyCount
        {
            get
            {
                if (parent != null) return parent.hierarchyCount;
                return CountTree();
            }
        }
        private int CountTree()
        {
            int count = 1;
            foreach (Transform child in children) count += child.CountTree();
            return count;
        }
        public Transform Find(string childName)
        {
            GameObject.finds++;
            foreach (Transform child in children) if (child.name == childName) return child;
            return null;
        }
    }
    public partial class GameObject
    {
        public static int scans, finds, parentLookups, gunHandComponentLookups;
        public bool activeSelf = true;
        public int activeChanges;
        public Action onEnable;
        public void SetActive(bool value)
        {
            activeSelf = value;
            activeChanges++;
            if (value && onEnable != null) onEnable();
        }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) where T : Component
        {
            scans++;
            Collect(includeInactive, result);
        }
        private void Collect<T>(bool includeInactive, List<T> result) where T : Component
        {
            if (!includeInactive && !activeInHierarchy) return;
            foreach (Component component in components)
                if (component is T && component != null) result.Add((T)component);
            foreach (Transform child in transform.children) child.gameObject.Collect(includeInactive, result);
        }
    }
    public partial class Renderer
    {
        public static int reads, writes;
        private bool shown = true;
        public bool enabled
        {
            get { reads++; return shown; }
            set { writes++; shown = value; }
        }
    }
    public class ParticleSystemRenderer : Renderer { }
    public struct Bounds { public Vector3 min; }
    public partial struct Vector3 { public static Vector3 zero { get { return new Vector3(); } } }
}

public class GunHandController : Component { }
public class AIBeamShooter { }
public class AIShooter { }
public class NetworkEnemyReplica { }
public class tk2dSpriteAnimator { }
public class tk2dSpriteAnimation { }
public class tk2dSpriteAnimationClip { }
public class PositionSampleHistory { public PositionSampleHistory(float interval) { } }
public static class EnemySnapWire { public const byte DefaultShadowSprite = 255; public const float DefaultTimeScale = 1f; }
public partial class tk2dBaseSprite
{
    public bool enabled = true, IsZDepthDirty, simulateDepth;
    public bool depthUsesTrimmedBounds;
    public float boundsScaleY = 1f;
    public Bounds GetBounds()
    {
        VisibilitySpriteDefinition definition = Collection.spriteDefinitions[spriteId] as VisibilitySpriteDefinition;
        if (definition == null) return new Bounds();
        float signedScale = FlipY ? -boundsScaleY : boundsScaleY;
        return new Bounds { min = new Vector3(0f, definition.centerY * signedScale
            - definition.extentY * Math.Abs(signedScale), 0f) };
    }
}
public sealed class VisibilitySpriteDefinition { public float centerY, extentY; }
public partial class AIActor
{
    private static int nextInstanceId;
    private readonly int instanceId = ++nextInstanceId;
    public int GetInstanceID() { return instanceId; }
    public tk2dBaseSprite sprite;
    public GameObject ShadowObject;
    public AIShooter aiShooter;
    public bool IsGone;
}
public partial class SpeculativeRigidbody
{
    public void AddCollisionLayerIgnoreOverride(int mask) { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int ReplicaPlayerBodyIgnoreMask = 1;
        private bool spawningDummy;
        private int myFloor = 2;
        private readonly Dictionary<int, EnemyState> hostBossCandidates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return hostBossCandidates.Count != 0; } }
        private static int visibilityChecks;
        private static void VisibilityCheck(bool condition, string message)
        {
            visibilityChecks++;
            if (!condition) throw new Exception("FAIL " + message);
        }
        private static Renderer AddVisual(Transform parent, string name)
        {
            GameObject child = new GameObject(name);
            child.transform.parent = parent;
            return child.AddComponent<Renderer>();
        }
        private static EnemyState VisibilityState(bool visible)
        {
            GameObject root = new GameObject("enemy");
            AIActor actor = root.AddComponent<AIActor>();
            actor.sprite = root.AddComponent<tk2dSprite>();
            actor.sprite.renderer = root.AddComponent<Renderer>();
            actor.sprite.simulateDepth = true;
            return new EnemyState { actor = actor, visible = visible, floor = 2, lastPacket = 0 };
        }
        public static void RunVisibilityChecks()
        {
            Time.unscaledTime = 0;
            EnemyState state = VisibilityState(false);
            AIActor actor = state.actor;
            Renderer outline = AddVisual(actor.transform, "BraveOutlineSprite");
            Renderer shadow = AddVisual(actor.transform, "shadow");
            actor.ShadowObject = shadow.gameObject;
            Renderer bodyChild = AddVisual(actor.transform, "bodyChild");
            Renderer inactiveChild = AddVisual(actor.transform, "inactiveChild");
            inactiveChild.gameObject.SetActive(false);
            Renderer gun = AddVisual(actor.transform, "gunHand");
            gun.gameObject.AddComponent<GunHandController>();
            Renderer gunOutline = AddVisual(gun.transform, "BraveOutlineSprite");
            ParticleSystemRenderer particles = new GameObject("particles").AddComponent<ParticleSystemRenderer>();
            particles.transform.parent = actor.transform;
            for (int index = 0; index < 200; index++) AddVisual(actor.transform, "child" + index);
            ApplyEnemyVisibility(state);
            VisibilityCheck(!actor.sprite.renderer.enabled && !outline.enabled && !shadow.enabled && !bodyChild.enabled
                && !inactiveChild.enabled && !gun.enabled && !gunOutline.enabled && !particles.enabled, "initial hidden includes inactive and weapons");
            int scans = GameObject.scans, finds = GameObject.finds, filters = GameObject.parentLookups;
            int reads = Renderer.reads, writes = Renderer.writes, depths = actor.sprite.depthUpdates;
            Renderer[] cached = state.visibilityRenderers;
            Renderer[] cachedBody = state.visibilityBodyRenderers;
            for (int frame = 1; frame <= 200; frame++)
            {
                Time.unscaledTime = frame * 0.002f;
                ApplyEnemyVisibility(state);
            }
            VisibilityCheck(GameObject.scans == scans && GameObject.finds == finds && GameObject.parentLookups == filters,
                "stable visibility performs no hierarchy scans");
            VisibilityCheck(Renderer.reads - reads <= 200 * 3 && Renderer.writes == writes,
                "hidden steady state constant work without renderer writes");
            VisibilityCheck(actor.sprite.depthUpdates == depths, "hidden steady state skips depth updates");
            Console.WriteLine("VISIBILITY_STEADY frames=200 renderers=" + cached.Length + " scans=0 writes=0 depthUpdates=0");
            Time.unscaledTime = state.visibilityRefreshAt;
            ApplyEnemyVisibility(state);
            VisibilityCheck(state.visibilityRenderers == cached && state.visibilityBodyRenderers == cachedBody,
                "periodic topology probe reuses unchanged arrays");
            state.visible = true;
            ApplyEnemyVisibility(state);
            VisibilityCheck(actor.sprite.renderer.enabled && bodyChild.enabled && outline.enabled && shadow.enabled,
                "visible body outline and shadow restored");
            VisibilityCheck(!gun.enabled && !gunOutline.enabled && !particles.enabled,
                "GunHand and particles remain separately controlled");
            VisibilityCheck(!inactiveChild.enabled, "visible transition leaves inactive child hidden");
            scans = GameObject.scans;
            actor.sprite.renderer.enabled = false;
            bodyChild.enabled = false;
            ApplyEnemyVisibility(state);
            VisibilityCheck(actor.sprite.renderer.enabled && bodyChild.enabled, "native forced hide repaired");
            VisibilityCheck(GameObject.scans == scans, "native repair uses cached renderers");
            actor.sprite.enabled = false;
            ApplyEnemyVisibility(state);
            VisibilityCheck(actor.sprite.enabled, "native disabled sprite repaired");
            outline.enabled = false;
            shadow.enabled = false;
            ApplyEnemyVisibility(state);
            VisibilityCheck(outline.enabled && shadow.enabled && GameObject.scans == scans, "cached outline shadow repair");
            depths = actor.sprite.depthUpdates;
            state.bodyHeight = 2;
            ApplyEnemyVisibility(state);
            VisibilityCheck(actor.sprite.HeightOffGround == 2 && actor.sprite.depthUpdates == depths + 1
                && actor.transform.position.z == -2, "body height changes without visibility changes");
            actor.sprite.IsZDepthDirty = true;
            ApplyEnemyVisibility(state);
            VisibilityCheck(actor.sprite.depthUpdates == depths + 2, "native depth dirtiness retained");
            actor.transform.position = new Vector3(2, 4, 0);
            ApplyEnemyVisibility(state);
            VisibilityCheck(actor.transform.position.z == 2 && actor.sprite.depthUpdates == depths + 3,
                "moving body updates depth with unchanged visibility");
            state.visible = false;
            ApplyEnemyVisibility(state);
            Renderer nested = AddVisual(bodyChild.transform, "dynamicNested");
            ApplyEnemyVisibility(state);
            VisibilityCheck(!nested.enabled, "nested attachment hidden immediately");
            GameObject previousShadow = actor.ShadowObject;
            Renderer externalShadow = new GameObject("externalShadow").AddComponent<Renderer>();
            actor.ShadowObject = externalShadow.gameObject;
            ApplyEnemyVisibility(state);
            VisibilityCheck(state.visibilityShadow == externalShadow, "shadow replacement invalidates cache");
            actor.ShadowObject = previousShadow;
            ApplyEnemyVisibility(state);
            UnityEngine.Object.Destroy(nested);
            Renderer replacement = nested.gameObject.AddComponent<Renderer>();
            Time.unscaledTime = state.visibilityRefreshAt;
            ApplyEnemyVisibility(state);
            VisibilityCheck(!replacement.enabled && Array.IndexOf(state.visibilityRenderers, replacement) >= 0,
                "same-count nested replacement refreshed");
            bodyChild.enabled = true;
            Time.unscaledTime = state.visibilityRefreshAt;
            ApplyEnemyVisibility(state);
            VisibilityCheck(!bodyChild.enabled, "child-only native enable repaired at refresh");
            state.visible = true;
            actor.aiShooter = new AIShooter();
            ApplyEnemyVisibility(state);
            VisibilityCheck(!bodyChild.enabled && !gun.enabled && actor.sprite.renderer.enabled,
                "AIShooter children retain separate ownership");
            actor.aiShooter = null;
            ApplyEnemyVisibility(state);
            VisibilityCheck(bodyChild.enabled && !gun.enabled, "shooter removal refreshes body policy");
            inactiveChild.gameObject.SetActive(true);
            Time.unscaledTime = state.visibilityRefreshAt;
            ApplyEnemyVisibility(state);
            VisibilityCheck(inactiveChild.enabled, "newly active cached child restored at refresh");
            tk2dBaseSprite previousSprite = actor.sprite;
            actor.sprite = bodyChild.gameObject.AddComponent<tk2dSprite>();
            actor.sprite.renderer = bodyChild;
            actor.sprite.simulateDepth = true;
            ApplyEnemyVisibility(state);
            VisibilityCheck(state.visibilitySprite == actor.sprite && state.visibilitySprite != previousSprite,
                "sprite replacement refreshes cache");
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            state.inactive = true;
            state.collisionPrimed = true;
            plugin.ApplyEnemyPresence(state);
            VisibilityCheck(!actor.gameObject.activeSelf && !state.collisionPrimed && !state.visibilityPrimed,
                "presence deactivation invalidates collision and visibility");
            actor.gameObject.onEnable = delegate { actor.sprite.renderer.enabled = false; };
            state.inactive = false;
            state.gone = true;
            plugin.ApplyEnemyPresence(state);
            ApplyEnemyVisibility(state);
            VisibilityCheck(actor.gameObject.activeSelf && actor.IsGone && actor.sprite.renderer.enabled
                && !plugin.spawningDummy, "presence wake repairs native OnEnable hiding");
            int transitions = actor.gameObject.activeChanges;
            plugin.ApplyEnemyPresence(state);
            VisibilityCheck(actor.gameObject.activeChanges == transitions, "unchanged presence does not reactivate");
            EnemyState reparented = VisibilityState(true);
            Transform branch = new GameObject("branch").transform;
            branch.parent = reparented.actor.transform;
            Transform hand = new GameObject("hand").transform;
            hand.parent = reparented.actor.transform;
            hand.gameObject.AddComponent<GunHandController>();
            Renderer attachment = AddVisual(branch, "attachment");
            ApplyEnemyVisibility(reparented);
            attachment.transform.parent = hand;
            attachment.enabled = false;
            Time.unscaledTime = reparented.visibilityRefreshAt;
            ApplyEnemyVisibility(reparented);
            VisibilityCheck(!attachment.enabled, "same-count reparent under GunHand refilters ownership");
            attachment.transform.parent = branch;
            Time.unscaledTime = reparented.visibilityRefreshAt;
            ApplyEnemyVisibility(reparented);
            VisibilityCheck(attachment.enabled, "same-count reparent to body restores ownership");
            EnemyState mimic = VisibilityState(false);
            Renderer mimicHand = AddVisual(mimic.actor.transform, "mimicHand");
            GunHandController mimicController = mimicHand.gameObject.AddComponent<GunHandController>();
            Renderer mimicGun = AddVisual(mimicHand.transform, "mimicGun");
            Renderer mimicOutline = AddVisual(mimicGun.transform, "BraveOutlineSprite");
            mimic.actor.gameObject.SetActive(false);
            VisibilityCheck(!mimicGun.gameObject.activeInHierarchy
                && mimicGun.GetComponentInParent<GunHandController>() == null,
                "Unity2017 parent lookup ignores inactive ancestors");
            ApplyEnemyVisibility(mimic);
            scans = GameObject.scans;
            VisibilityCheck(mimic.visibilityHasGunHandController
                && Array.IndexOf(mimic.visibilityBodyRenderers, mimicHand) < 0
                && Array.IndexOf(mimic.visibilityBodyRenderers, mimicGun) < 0
                && Array.IndexOf(mimic.visibilityBodyRenderers, mimicOutline) < 0,
                "inactive mimic cache excludes GunHand descendants");
            mimic.visible = true;
            plugin.ApplyEnemyPresence(mimic);
            ApplyEnemyVisibility(mimic);
            VisibilityCheck(mimicGun.gameObject.activeInHierarchy
                && mimicGun.GetComponentInParent<GunHandController>() == mimicController,
                "active mimic restores Unity2017 parent lookup");
            VisibilityCheck(mimic.actor.sprite.renderer.enabled && !mimicHand.enabled
                && !mimicGun.enabled && !mimicOutline.enabled && GameObject.scans == scans,
                "inactive cached mimic wakes without enabling separately owned weapons");
            RunLateGunHandVisibilityChecks();
            RunOrdinaryVisibilityChecks();
            RunVisibilityChildChecks();
            RunVisibilityDepthChecks();
            RunVisibilityBodyChecks();
            Console.WriteLine("VISIBILITY_20261201 PASS checks=" + visibilityChecks + " nativeUnityExecution=False");
        }
        private static void RunLateGunHandVisibilityChecks()
        {
            EnemyState state = VisibilityState(false);
            Renderer hand = AddVisual(state.actor.transform, "lateHand");
            Renderer weapon = AddVisual(hand.transform, "weapon");
            ApplyEnemyVisibility(state);
            Renderer[] cached = state.visibilityRenderers;
            hand.gameObject.SetActive(false);
            hand.gameObject.AddComponent<GunHandController>();
            Time.unscaledTime = state.visibilityRefreshAt;
            ApplyEnemyVisibility(state);
            VisibilityCheck(state.visibilityRenderers == cached, "late GunHand preserves the renderer inventory");
            hand.gameObject.SetActive(true);
            state.visible = true;
            ApplyEnemyVisibility(state);
            VisibilityCheck(state.actor.sprite.renderer.enabled && !hand.enabled && !weapon.enabled,
                "late inactive GunHand keeps its weapon hidden on wake");
        }

        private static void RunOrdinaryVisibilityChecks()
        {
            EnemyState state = VisibilityState(false);
            Renderer branch = AddVisual(state.actor.transform, "ordinaryBranch");
            Renderer child = AddVisual(branch.transform, "ordinaryChild");
            ParticleSystemRenderer particles = new GameObject("ordinaryParticles").AddComponent<ParticleSystemRenderer>();
            particles.transform.parent = branch.transform;
            int lookups = GameObject.gunHandComponentLookups;
            ApplyEnemyVisibility(state);
            VisibilityCheck(GameObject.gunHandComponentLookups == lookups,
                "ordinary visibility skips per-renderer GunHand lookups");
            VisibilityCheck(!branch.enabled && !child.enabled && !particles.enabled,
                "ordinary hidden body still hides all renderers");
            Renderer[] cachedBody = state.visibilityBodyRenderers;
            state.visible = true;
            Time.unscaledTime = state.visibilityRefreshAt;
            int scans = GameObject.scans;
            ApplyEnemyVisibility(state);
            VisibilityCheck(GameObject.scans > scans && GameObject.gunHandComponentLookups == lookups,
                "ordinary scheduled refresh skips per-renderer GunHand lookups");
            VisibilityCheck(state.visibilityBodyRenderers == cachedBody && branch.enabled && child.enabled && !particles.enabled,
                "ordinary refresh reuses body cache and restores body renderers only");
        }

        private static void RunVisibilityChildChecks()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            EnemyState state = VisibilityState(false);
            plugin.enemyStates.Add(37, state);
            Renderer visibleChild = AddVisual(state.actor.transform, "visibleChild");
            Renderer hiddenChild = AddVisual(state.actor.transform, "hiddenChild");
            Time.unscaledTime = 10f;
            ApplyEnemyVisibility(state);
            plugin.ApplyEnemyChildVisibility(37, state.actor, visibleChild, true);
            VisibilityCheck(!visibleChild.enabled, "root hidden clamps child channel immediately");
            plugin.ApplyEnemyChildVisibility(37, state.actor, hiddenChild, false);
            ApplyEnemyVisibility(state);
            int scans = GameObject.scans;
            state.visible = true;
            ApplyEnemyVisibility(state);
            VisibilityCheck(visibleChild.enabled && !hiddenChild.enabled, "root restore retains child hidden authority");
            VisibilityCheck(GameObject.scans == scans, "root restore uses cached child membership");
            Time.unscaledTime = state.visibilityRefreshAt;
            ApplyEnemyVisibility(state);
            VisibilityCheck(!hiddenChild.enabled, "periodic refresh retains child hidden authority");
            scans = GameObject.scans;
            plugin.ApplyEnemyChildVisibility(37, state.actor, visibleChild, false);
            VisibilityCheck(!visibleChild.enabled && !state.visibilityPrimed, "child state change marks visibility dirty");
            ApplyEnemyVisibility(state);
            VisibilityCheck(!visibleChild.enabled && GameObject.scans == scans, "child dirty apply does not rescan hierarchy");
            state.visible = false;
            ApplyEnemyVisibility(state);
            visibleChild.enabled = true;
            plugin.ApplyEnemyChildVisibility(37, state.actor, visibleChild, true);
            VisibilityCheck(!visibleChild.enabled, "same-frame child enable cannot leak through hidden root");
            UnityEngine.Object.Destroy(hiddenChild);
            Renderer replacement = hiddenChild.gameObject.AddComponent<Renderer>();
            plugin.ApplyEnemyChildVisibility(37, state.actor, replacement, true);
            VisibilityCheck(!replacement.enabled, "same-count replacement hidden before topology refresh");
            ApplyEnemyVisibility(state);
            VisibilityCheck(Array.IndexOf(state.visibilityRenderers, replacement) >= 0
                && !state.visibilityChildren.ContainsKey(hiddenChild), "child replacement refreshes membership and prunes retired renderer");
            state.visible = true;
            ApplyEnemyVisibility(state);
            VisibilityCheck(visibleChild.enabled && replacement.enabled, "remembered child visibility returns with root");
            plugin.enemyStates.Remove(37);
            plugin.ApplyEnemyChildVisibility(37, state.actor, visibleChild, false);
            plugin.ApplyEnemyChildVisibility(37, state.actor, visibleChild, true);
            VisibilityCheck(visibleChild.enabled, "retired actor child remains owned by terminal channel");
        }

        private static void RunVisibilityDepthChecks()
        {
            EnemyState state = VisibilityState(true);
            tk2dBaseSprite sprite = state.actor.sprite;
            sprite.depthUsesTrimmedBounds = true;
            sprite.IsPerpendicular = true;
            sprite.Collection.spriteDefinitions[0] = new VisibilitySpriteDefinition { centerY = 1f, extentY = 1f };
            sprite.Collection.spriteDefinitions[1] = new VisibilitySpriteDefinition { centerY = 2f, extentY = 1f };
            sprite.transform.position = new Vector3(0f, 5f, 5f);
            ApplyEnemyVisibility(state);
            int depths = sprite.depthUpdates;
            sprite.SetSprite(1);
            VisibilityCheck(!sprite.IsZDepthDirty, "native frame replacement does not set depth dirty");
            ApplyEnemyVisibility(state);
            VisibilityCheck(sprite.transform.position.z == 7f && sprite.depthUpdates == depths + 1,
                "sprite frame trimmed bounds update depth");
            tk2dSpriteCollectionData other = new tk2dSpriteCollectionData();
            other.spriteDefinitions[1] = new VisibilitySpriteDefinition { centerY = 3f, extentY = 1f };
            sprite.Collection = other;
            ApplyEnemyVisibility(state);
            VisibilityCheck(sprite.transform.position.z == 9f, "same frame different collection updates depth");
            sprite.FlipY = true;
            ApplyEnemyVisibility(state);
            VisibilityCheck(sprite.transform.position.z == -3f, "flip changes trimmed depth");
            sprite.boundsScaleY = 2f;
            ApplyEnemyVisibility(state);
            VisibilityCheck(sprite.transform.position.z == -11f, "sprite scale changes trimmed depth");
            sprite.IsPerpendicular = false;
            ApplyEnemyVisibility(state);
            VisibilityCheck(sprite.transform.position.z == 5f, "perpendicular transition changes depth");
            sprite.IsPerpendicular = true;
            sprite.depthUsesTrimmedBounds = false;
            ApplyEnemyVisibility(state);
            VisibilityCheck(sprite.transform.position.z == 5f, "untrimmed depth ignores sprite bounds");
            sprite.depthUsesTrimmedBounds = true;
            ApplyEnemyVisibility(state);
            VisibilityCheck(sprite.transform.position.z == -11f, "trimmed mode transition updates depth");
            depths = sprite.depthUpdates;
            for (int frame = 0; frame < 120; frame++) ApplyEnemyVisibility(state);
            VisibilityCheck(sprite.depthUpdates == depths, "unchanged geometry avoids depth rebuild");
        }

        private static void RunVisibilityBodyChecks()
        {
            EtgMultiplayerPlugin plugin = Ready();
            plugin.Receive(Packet(1, 0), 0);
            plugin.Render(0);
            ReplicaBodyPart part = plugin.replicaBodyFrames[0].parts[0];
            VisibilityCheck(part.body.reinitializes == 1, "body initially registered");
            for (int frame = 1; frame <= 120; frame++) plugin.Render(frame / 120f);
            VisibilityCheck(part.body.reinitializes == 1, "stationary body does not rebuild");
            Console.WriteLine("VISIBILITY_BODY stationaryFrames=120 reinitializes=1");
            plugin.enemyStates[0].actor.transform.position = new Vector3(0.02f, 0, 0);
            plugin.Render(1.01f);
            VisibilityCheck(part.body.reinitializes == 1, "subpixel movement waits for cumulative threshold");
            plugin.enemyStates[0].actor.transform.position = new Vector3(0.04f, 0, 0);
            plugin.Render(1.02f);
            VisibilityCheck(part.body.reinitializes == 2, "accumulated subpixel movement rebuilds");
            plugin.enemyStates[0].hittable = false;
            plugin.Render(1.03f);
            VisibilityCheck(part.body.reinitializes == 3 && !part.body.CollideWithOthers, "hittability change rebuilds");
            plugin.enemyStates[0].hittable = true;
            plugin.Render(1.04f);
            VisibilityCheck(part.body.reinitializes == 4 && part.body.CollideWithOthers, "hittability restored immediately");
            int before = part.body.reinitializes;
            byte[] packet = Packet(2, 0);
            packet[BossPartsWire.HeaderSize + 2] = 77;
            plugin.Receive(packet, 1.05f);
            plugin.Render(1.05f);
            VisibilityCheck(part.body.reinitializes == before + 1, "animation collider change rebuilds");
            before = part.body.reinitializes;
            packet = Packet(3, 0, 15);
            plugin.Receive(packet, 1.06f);
            plugin.Render(1.06f);
            VisibilityCheck(part.body.reinitializes == before + 1, "rotation collider change rebuilds");
            before = part.body.reinitializes;
            packet = Packet(4, 0, part.angle);
            Array.Copy(BitConverter.GetBytes(2f), 0, packet, BossPartsWire.HeaderSize + 16, 4);
            plugin.Receive(packet, 1.07f);
            plugin.Render(1.07f);
            VisibilityCheck(part.body.reinitializes == before + 1, "scale collider change rebuilds");
            before = part.body.reinitializes;
            packet[BossPartsWire.HeaderSize + 1] = 3;
            plugin.Render(1.08f);
            VisibilityCheck(part.body.reinitializes == before + 1, "flip collider change rebuilds");
            before = part.body.reinitializes;
            packet[BossPartsWire.HeaderSize + 1] = 2;
            plugin.Render(1.09f);
            VisibilityCheck(part.body.reinitializes == before + 1 && !part.body.CollideWithOthers,
                "hidden body collision disabled immediately");
            before = part.body.reinitializes;
            plugin.Render(1.1f);
            VisibilityCheck(part.body.reinitializes == before, "stable invisible body does not rebuild");
            plugin.Receive(Packet(5, 0, 0, 1, 1), 1.11f);
            plugin.Render(1.11f);
            VisibilityCheck(part.body.reinitializes == 1 && part.collisionPrimed, "prefab replacement reinitializes new hitbox");
        }
    }
}

public static class Visibility20261201Main
{
    public static int Main()
    {
        try
        {
            EtgMultiplayerPlugin.RunChecks();
            EtgMultiplayerPlugin.RunVisibilityChecks();
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
