using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace Dungeonator { public class RoomHandler { } }

namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo method, HarmonyMethod postfix) { } }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters = null)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { value.destroyed = true; }
        public static T[] FindObjectsOfType<T>() { return new T[0]; }
    }

    public class GameObject : Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public string name;
        public bool activeSelf = true;
        public BulletKingToadieController toadie;
        public int GetInstanceID() { return id; }
        public void SetActive(bool active) { activeSelf = active; }
        public static GameObject Find(string name) { return null; }
    }

    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform;
        public bool enabled;
        public T GetComponent<T>() where T : Component { return gameObject.toadie as T; }
    }

    public class Transform { public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; } }
    public class Renderer { public bool enabled; }
    public class WaitForSeconds { public WaitForSeconds(float delay) { } }
    public struct Color { public float r, g, b, a; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static readonly Vector2 zero;
    }
}

public class tk2dBaseSprite : Component { public Renderer renderer = new Renderer(); }
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimator : Component { public tk2dBaseSprite sprite = new tk2dBaseSprite(); }
public class AIAnimator : Component
{
    public AIAnimator ChildAnimator;
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
}
public class AIActor : Component
{
    public RoomHandler ParentRoom;
    public AIAnimator aiAnimator;
    public tk2dSpriteAnimator spriteAnimator;
    public tk2dBaseSprite sprite;
}
public class AdditionalBraveLight : Component
{
    public Color LightColor;
    public float LightIntensity, LightRadius;
}
public class BulletKingDeathController : Component { }
public class BulletKingToadieController : Component
{
    public bool ShouldCry;
    public tk2dSpriteAnimator scepterAnimator = new tk2dSpriteAnimator();
    public int scepterDrops, hatLosses;
    public Vector2? hatDirection;
    private void DropScepter() { scepterDrops++; }
    private void LoseHat(Vector2? direction) { hatLosses++; hatDirection = direction; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private static EtgMultiplayerPlugin Instance { get { return null; } }
        private bool IsClient = true, sessionStarted = true, hosting = false;
        private int hostFloorCounter = 0;
        private enum RetiringVisualReason { }
        private sealed class EnemyState { public AIActor actor; public ushort wireId; public string guid; public int floor = 0; }
        private sealed class BossChildren { public readonly Dictionary<int, BossChildView> parts = new Dictionary<int, BossChildView>(); }
        private sealed class BossChildView
        {
            public tk2dBaseSprite source, sprite, outlineOwner = null;
            public tk2dSprite[] outlines = null;
            public tk2dBaseSprite[] replicaOutlineChildren = null;
            public UnityEngine.Object material;
        }

        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, BossChildren> bossChildren = new Dictionary<int, BossChildren>();
        private readonly Dictionary<int, object> bossChildrenFrames = new Dictionary<int, object>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private bool TryFindEnemyActor(AIActor actor, out int id) { throw new NotSupportedException(); }
        private void StartCoroutine(IEnumerator routine) { throw new NotSupportedException(); }
        private bool BroadcastWorldPacket(byte[] packet) { throw new NotSupportedException(); }
        private void LogBoth(string message) { }

        public static void CheckBulletKingZeroIdReplay()
        {
            var failures = new List<string>();
            var client = new EtgMultiplayerPlugin();
            var actor = new AIActor();
            var toadie = new BulletKingToadieController();
            actor.gameObject.toadie = toadie;
            var state = new EnemyState { actor = actor, wireId = 0, guid = BulletKingToadieWire.ToadieGuid };
            client.enemyStates.Add(0, state);
            var batch = new BulletKingToadieWire.Batch { Records = new[] {
                new BulletKingToadieWire.Record { Id = 0, Kind = BulletKingToadieWire.ScepterDrop, Sequence = 1 },
                new BulletKingToadieWire.Record { Id = 0, Kind = BulletKingToadieWire.HatLoss, Sequence = 2,
                    Flags = BulletKingToadieWire.FlagHasDirection, DirectionX = 600, DirectionY = -800 }
            } };
            byte[] packet = BulletKingToadieWire.Encode(batch, ProtocolRevision);
            client.tombstones.Add(0);
            client.HandleBulletKingToadieEvents(packet);
            if (toadie.scepterDrops != 0 || toadie.hatLosses != 0) failures.Add("tombstoned zero ID replays");
            client.tombstones.Clear();
            client.HandleBulletKingToadieEvents(packet);
            if (toadie.scepterDrops != 1 || toadie.hatLosses != 1 || !toadie.hatDirection.HasValue
                || toadie.hatDirection.Value.x != .6f || toadie.hatDirection.Value.y != -.8f)
                failures.Add("zero ID drop and directional hat calls not replayed");
            if (!toadie.scepterAnimator.enabled || !toadie.scepterAnimator.sprite.renderer.enabled)
                failures.Add("zero ID scepter not enabled");
            client.HandleBulletKingToadieEvents(packet);
            if (toadie.scepterDrops > 1 || toadie.hatLosses > 1) failures.Add("zero ID replays a duplicate");

            var king = new AIActor();
            var unrelatedKing = new AIActor { aiAnimator = new AIAnimator { ChildAnimator = new AIAnimator() } };
            var controller = new BulletKingDeathController();
            var part = new BossChildView { source = new tk2dBaseSprite(), sprite = new tk2dBaseSprite(),
                material = new UnityEngine.Object() };
            var children = new BossChildren();
            children.parts.Add(1, part);
            client.bossChildren.Add(0, children);
            client.bossChildrenFrames.Add(0, new object());
            if (!client.PrepareBulletKingNativeDeathShow(unrelatedKing, controller, null)
                || !unrelatedKing.aiAnimator.ChildAnimator.enabled
                || !client.bossChildren.ContainsKey(0) || !client.bossChildrenFrames.ContainsKey(0)
                || part.source.renderer.enabled || part.sprite.gameObject.destroyed || part.material.destroyed)
                failures.Add("missing state changes the unrelated zero ID child lease or skips local preparation");
            if (!client.PrepareBulletKingNativeDeathShow(king, controller, new EnemyState { actor = king, wireId = 0 })
                || client.bossChildren.ContainsKey(0) || client.bossChildrenFrames.ContainsKey(0)
                || !part.source.renderer.enabled || !part.sprite.gameObject.destroyed || !part.material.destroyed)
                failures.Add("present zero ID child lease not restored and retired");

            if (failures.Count != 0) throw new Exception(string.Join("; ", failures));
            Console.WriteLine("PASS bulletking zero ID replay: tombstone, drop, directional hat, dedupe, absent and present state");
        }
    }
}
