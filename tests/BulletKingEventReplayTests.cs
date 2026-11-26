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
        public static bool operator ==(Object a, Object b)
        {
            if (ReferenceEquals(a, null)) return ReferenceEquals(b, null) || b.destroyed;
            if (ReferenceEquals(b, null)) return a.destroyed;
            return ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return base.Equals(other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static T[] FindObjectsOfType<T>() { return new T[0]; }
    }

    public class GameObject : Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public string name;
        public bool activeSelf = true;
        public BulletKingToadieController toadie;
        public AIActor actor;
        public int GetInstanceID() { return id; }
        public void SetActive(bool active) { activeSelf = active; }
        public static GameObject Find(string name) { return null; }
    }

    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform;
        public bool enabled;
        public T GetComponent<T>() where T : Component { return gameObject.toadie as T ?? gameObject.actor as T; }
    }

    public class Transform { public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; } }
    public class Renderer { public bool enabled; }
    public class WaitForSeconds { public WaitForSeconds(float delay) { } }
    public struct Color { public float r, g, b, a; }
    public static class Time { public static float unscaledTime; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static readonly Vector2 zero;
        public Vector2 normalized
        {
            get
            {
                float length = (float)Math.Sqrt(x * x + y * y);
                return length > 1e-5f ? new Vector2(x / length, y / length) : zero;
            }
        }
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
public static class BraveTime { public static float DeltaTime; }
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
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true, hosting = false;
        private int hostFloorCounter = 0;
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
        private readonly RetiringVisualLedger retiringVisuals = new RetiringVisualLedger();
        private readonly List<IEnumerator> scheduled = new List<IEnumerator>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) scheduled.Add(routine); }
        private void StopCoroutine(IEnumerator routine) { scheduled.Remove(routine); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private void LogBoth(string message) { }
        private int EnemyIdOfInstance(int token) { return -1; }
        private void DropBossActorVisual(int id) { }
        private void ObserveOldKingRetireEntry(int token) { }
        private void ObserveOldKingRetired(int token, RetiringVisualReason reason) { }
        private void ReleaseNativeCorpses(string reason) { }

        private BulletKingToadieController AddToadie(ushort id)
        {
            var actor = new AIActor();
            var toadie = new BulletKingToadieController { gameObject = actor.gameObject };
            actor.gameObject.actor = actor;
            actor.gameObject.toadie = toadie;
            enemyStates.Add(id, new EnemyState { actor = actor, wireId = id, guid = BulletKingToadieWire.ToadieGuid });
            return toadie;
        }

        public static int CheckBulletKingCaptureAndRetirement()
        {
            var failures = new List<string>();
            var host = Instance = new EtgMultiplayerPlugin { hosting = true, IsClient = false };
            var client = new EtgMultiplayerPlugin();
            Vector2?[] velocities = { new Vector2(12, 3), new Vector2(-3, 12), Vector2.zero, null };
            short[] dx = { 970, -243, 0, 0 }, dy = { 243, 970, 0, 0 };
            for (ushort i = 0; i < velocities.Length; i++)
            {
                var source = host.AddToadie(i);
                var replica = client.AddToadie(i);
                host.sent.Clear();
                ToadieDropScepterPostfix(source);
                ToadieLoseHatPostfix(source, new object[] { velocities[i] });
                foreach (byte[] packet in host.sent) client.HandleBulletKingToadieEvents(packet);
                if (replica.scepterDrops != 1 || replica.hatLosses != 1 || host.sent.Count != 2)
                    failures.Add("capture/replay did not deliver one drop and one hat, case " + i);
                BulletKingToadieWire.Batch decoded;
                if (host.sent.Count != 2) continue;
                if (!BulletKingToadieWire.TryRead(host.sent[1], ProtocolRevision, out decoded))
                {
                    failures.Add("captured hat packet could not be decoded, case " + i);
                    continue;
                }
                var hat = decoded.Records[0];
                if (hat.DirectionX != dx[i] || hat.DirectionY != dy[i]
                    || BulletKingToadieWire.HasDirection(hat.Flags) != velocities[i].HasValue)
                    failures.Add("hat case " + i + " wire=(" + hat.DirectionX + "," + hat.DirectionY + "), flags=" + hat.Flags);
                var replay = replica.hatDirection;
                if (replay.HasValue != velocities[i].HasValue || (replay.HasValue &&
                    (replay.Value.x != dx[i] / 1000f || replay.Value.y != dy[i] / 1000f)))
                    failures.Add("LoseHat argument differs from native bearing/nullable fallback, case " + i);
            }
            Instance = null;

            // Start at the prepared takeover and the plugin-owned watchdog, not a fabricated map entry.
            foreach (bool interrupt in new[] { false, true })
            {
                var king = new AIActor { aiAnimator = new AIAnimator() };
                int token = king.gameObject.GetInstanceID();
                if (client.PrepareBulletKingNativeDeathShow(king, new Component(), null))
                    failures.Add("unrelated controller took over the king show");
                if (!client.PrepareBulletKingNativeDeathShow(king, new BulletKingDeathController(), null)
                    || client.bulletKingNativeShows[token].rootAnimator != king.aiAnimator)
                    failures.Add("king animator not held before retirement");
                client.retiringVisuals.Begin(token, Time.unscaledTime);
                var playback = new EnemyDeathPlayback { body = king.gameObject, routine = client.WatchBossDeathShow(king, token) };
                client.activeEnemyDeaths.Add(token, playback);
                BraveTime.DeltaTime = 0f;
                client.StartCoroutine(playback.routine);
                if (!client.scheduled.Contains(playback.routine)) failures.Add("watchdog did not suspend");
                if (interrupt) client.ClearDeathFx();
                else
                {
                    // Unity's destroyed object compares equal to null on the watchdog's next frame.
                    UnityEngine.Object.Destroy(king.gameObject);
                    if (playback.routine.MoveNext()) failures.Add("completed show kept its watchdog");
                    client.scheduled.Remove(playback.routine);
                }
                if (client.scheduled.Count != 0 || client.activeEnemyDeaths.Count != 0 || !playback.body.destroyed
                    || client.retiringVisuals.Count(interrupt ? RetiringVisualReason.Reset : RetiringVisualReason.ClipDone) != 1)
                    failures.Add("watchdog/body/ledger not retired, interrupt=" + interrupt);
                if (client.bulletKingNativeShows.Count != 0)
                    failures.Add("BulletKingNativeShows still holds " + client.bulletKingNativeShows.Count
                        + " record after retirement, interrupt=" + interrupt);
                if (client.bulletKingShowResults != 1) failures.Add("unexpected number of normal show results");
            }
            foreach (string failure in failures) Console.WriteLine("FAIL " + failure);
            if (failures.Count == 0) Console.WriteLine("PASS Bullet King: capture -> 0xCE -> LoseHat argument (two diagonals, zero, null) and scepter; ClipDone and interrupted clear");
            return failures.Count == 0 ? 0 : 1;
        }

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
