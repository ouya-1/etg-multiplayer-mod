using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return value != null; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object value)
        {
            value.destroyed = true;
            GameObject body = value as GameObject;
            if (!ReferenceEquals(body, null)) foreach (Component component in body.components) component.destroyed = true;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf; } }
        public readonly List<Component> components = new List<Component>();
        public int GetInstanceID() { return instanceId; }
        public T Add<T>() where T : Component, new()
        { T value = new T { gameObject = this }; components.Add(value); return value; }
        public T AddComponent<T>() where T : Component, new() { return Add<T>(); }
        public T GetComponent<T>() where T : Component
        { foreach (Component value in components) if (value is T && value != null) return (T)value; return null; }
    }
    public struct Vector2
    {
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(); }
    }
    public static class Time { public static float unscaledTime; }
}

public class BraveBehaviour : Component
{
    public bool enabled;
    public AIActor aiActor { get { return GetComponent<AIActor>(); } }
    public AIAnimator aiAnimator { get { return GetComponent<AIAnimator>(); } }
    public tk2dSpriteAnimator spriteAnimator { get { return GetComponent<tk2dSpriteAnimator>(); } }
    public HealthHaver healthHaver { get { return GetComponent<HealthHaver>(); } }
    public BehaviorSpeculator behaviorSpeculator { get { return GetComponent<BehaviorSpeculator>(); } }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public Projectile projectile { get { return GetComponent<Projectile>(); } }
    public Breakable minorBreakable, majorBreakable;
    public readonly List<IEnumerator> scheduled = new List<IEnumerator>();
    public void StartCoroutine(IEnumerator routine) { scheduled.Add(routine); }
    public void StopCoroutine(IEnumerator routine) { scheduled.Remove(routine); }
    public void RegenerateCache() { }
    protected virtual void OnDestroy() { }
    public void Step()
    { foreach (IEnumerator routine in scheduled.ToArray()) if (!routine.MoveNext()) scheduled.Remove(routine); }
}
public class AIActor : BraveBehaviour { public bool StealthDeath; }
public class BehaviorSpeculator : BraveBehaviour { }
public class HealthHaver : BraveBehaviour
{
    public bool ManualDeathHandling, persistsOnDeath;
    public int completions;
    public event Action<Vector2> OnPreDeath;
    public void Die() { if (OnPreDeath != null) OnPreDeath(new Vector2()); }
    public void DeathAnimationComplete(object source, object clip) { completions++; }
}
public class AIAnimator : BraveBehaviour
{
    public bool playing;
    public bool PlayUntilCancelled(string name, bool suppressHitStates = false)
    { playing = true; spriteAnimator.Play(name == "death" ? "die" : name); return true; }
    public bool IsPlaying(string name) { return playing; }
}
public class tk2dSpriteAnimationClip { public string name; }
public class tk2dSpriteAnimator : BraveBehaviour
{
    public tk2dSpriteAnimationClip CurrentClip;
    public bool Playing;
    public int bursts;
    public void Play(string name) { CurrentClip = new tk2dSpriteAnimationClip { name = name }; Playing = true; }
    public void PlayAndDestroyObject(string name, Action onDestroy = null) { bursts++; Play(name); }
    public void Complete()
    { Playing = false; if (CurrentClip.name == "burst") gameObject.activeSelf = false; }
}
public class Projectile : BraveBehaviour { }
public class SpeculativeRigidbody : BraveBehaviour
{
    public delegate void OnRigidbodyCollisionDelegate(CollisionData collision);
    public OnRigidbodyCollisionDelegate OnRigidbodyCollision;
    public bool CollideWithOthers;
    public Vector2 UnitCenter;
}
public class CollisionData { public SpeculativeRigidbody OtherRigidbody; }
public class Breakable : BraveBehaviour { public void Break(Vector2 direction) { } }
public class PhysicsEngine
{
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public readonly List<CollisionData> overlaps = new List<CollisionData>();
    public void OverlapCast(SpeculativeRigidbody body, List<CollisionData> output, params object[] options)
    { output.AddRange(overlaps); }
}
public static class SpawnManager
{
    public static bool Despawn(GameObject body) { UnityEngine.Object.Destroy(body); return true; }
}
public static class DrawSmoothing { public static void Clear(AIActor actor) { } }

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4d475445; }
    public static class EtgMultiplayerTransportPolicy
    {
        public static bool IsLossTolerant(byte message) { return false; }
    }
    public partial class EtgMultiplayerPlugin : BraveBehaviour
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting, sessionStarted = true, IsClient;
        private const byte ProtocolRevision = 255;
        private const float BossShowDeadlineSeconds = 6f;
        private int hostFloorCounter;
        private class EnemyState { public AIActor actor; public int floor; public bool clientTerminal; }
        private struct PendingEnemyDeathVisual { public EnemyState state; }
        private readonly Queue<PendingEnemyDeathVisual> pendingEnemyDeathVisuals = new Queue<PendingEnemyDeathVisual>();
        private class EnemyDeathPlayback { public GameObject body; public IEnumerator routine; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<int> scratchEnemyIds = new List<int>();
        private int replicaDiscardFallbacks;
        private readonly Dictionary<int, EnemyDeathPlayback> activeEnemyDeaths = new Dictionary<int, EnemyDeathPlayback>();
        private readonly List<GameObject> deathFxCorpses = new List<GameObject>();
        private readonly RetiringVisualLedger retiringVisuals = new RetiringVisualLedger();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<PeerHandle> sentTargets = new List<PeerHandle>();
        private class Peer { public int assignedSlot; public float lastRx; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private const float PeerTimeout = 8f;
        private const byte MsgEnemySnap = 0x10;
        private bool TransportReady = true, HasManualPeer, broadcastSkipLogged;
        private PeerHandle manualPeer;
        private int broadcastPeerSends, broadcastPeerSkips, worldPacketsDroppedNoSession;
        private int nativeReplicaShatters;
        private static int checks, failures;
        private void BroadcastWorldPacket(byte[] packet) { BroadcastPacket(packet); }
        private bool PeerSendable(PeerHandle peer) { return true; }
        private byte InnerTypeOf(byte[] packet) { return packet[4]; }
        private void NoteUntoleratedDrop(Peer peer, byte message, string where) { }
        private byte[] WrapWorldPacket(byte[] packet) { return sessionStarted ? packet : null; }
        private void SendTo(byte[] packet, PeerHandle target) { sent.Add(packet); sentTargets.Add(target); }
        // This fixture records ordinary per-peer sends; Sockets submissions are exercised in the adapter suite.
        private ITransport activeTransport;
        private SteamSocketSend[] broadcastSends;
        private ChannelId ChannelIdOf(byte[] packet) { throw new NotSupportedException(); }
        private SendResult? RejectSendTo(byte[] packet, PeerHandle target, out TransportSendPolicy policy) { throw new NotSupportedException(); }
        private void SubmitReadySends(IReadySendBatch batch, SteamSocketSend[] sends, int count, bool continueSkipped) { throw new NotSupportedException(); }
        private void LogBoth(string message) { }
        private void ObserveOldKingRetireEntry(int token) { }
        private void ObserveOldKingRetired(int token, RetiringVisualReason reason) { }
        private int EnemyIdOfInstance(int token) { return -1; }
        private void DropBossActorVisual(int id) { }
        private readonly Dictionary<int, object> bulletKingNativeShows = new Dictionary<int, object>();
        private void LogBulletKingNativeShow(int token, RetiringVisualReason reason) { }
        private void ReleaseNativeCorpses(string reason) { }
        private void DropReplicaBodyPartsFor(AIActor actor) { }

        private static void Check(bool condition, string name)
        { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + name); } }
        public static void ObserveNativeShatter()
        { if (Instance != null && Instance.IsClient) Instance.nativeReplicaShatters++; }
        private static AIActor Body(out MeduziDeathController controller)
        {
            GameObject body = new GameObject();
            AIActor actor = body.Add<AIActor>();
            body.Add<AIAnimator>(); body.Add<tk2dSpriteAnimator>(); body.Add<SpeculativeRigidbody>();
            body.Add<HealthHaver>(); body.Add<BehaviorSpeculator>();
            controller = body.Add<MeduziDeathController>();
            return actor;
        }
        private static EtgMultiplayerPlugin Plugin(bool host)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = host, IsClient = !host };
            if (host) plugin.peers[new PeerHandle { id = 1 }] = new Peer { assignedSlot = 1 };
            Instance = plugin;
            return plugin;
        }
        private void Frames(int count, float seconds)
        { for (int frame = 0; frame < count; frame++) { Time.unscaledTime += seconds; TickReplicaDiscardForTest(); Step(); } }
        private void Receive(byte[] packet)
        {
            if (MeduziCorpseWire.Valid(packet, ProtocolRevision))
                HandleMeduziCorpseTerminal(BitConverter.ToUInt16(packet, 8));
        }
        private static MeduziDeathController Source(EtgMultiplayerPlugin host, ushort id, out AIActor actor)
        {
            MeduziDeathController controller;
            actor = Body(out controller);
            host.enemyStates[id] = new EnemyState { actor = actor };
            controller.Start();
            actor.healthHaver.Die();
            controller.Step();
            return controller;
        }
        private static void NativeCorpse(MeduziDeathController controller, AIActor actor)
        {
            HealthHaver health = actor.healthHaver;
            actor.aiAnimator.playing = false;
            actor.spriteAnimator.Complete();
            controller.Step();
            Check(actor == null && controller.aiActor == null && controller.healthHaver == null,
                "native death removes actor and health while keeping corpse controller");
            Check(controller != null && controller.gameObject.activeSelf && health.completions == 1,
                "native normal death leaves intact corpse after completion");
        }
        private static void NormalEndpoint(bool pedestal)
        {
            ushort id = pedestal ? (ushort)65535 : (ushort)0;
            EtgMultiplayerPlugin host = Plugin(true);
            AIActor sourceActor;
            MeduziDeathController source = Source(host, id, out sourceActor);
            Check(host.meduziCorpseOwners.Count == 1 && host.meduziCorpseOutbound.Count == 0,
                "predeath captures identity without fabricating endpoint");
            NativeCorpse(source, sourceActor);
            host.enemyStates.Clear();

            EtgMultiplayerPlugin client = Plugin(false);
            MeduziDeathController replicaController;
            AIActor replica = Body(out replicaController);
            tk2dSpriteAnimator replicaSprite = replica.spriteAnimator;
            HealthHaver replicaHealth = replica.healthHaver;
            SpeculativeRigidbody replicaBody = replica.specRigidbody;
            client.BeginMeduziForTest(replica, replicaController, id);
            client.ScheduleReplicaDiscard(new EnemyState { actor = replica, clientTerminal = true });
            client.Frames(1, .05f);
            replica.aiAnimator.playing = false;
            replicaSprite.Complete();
            client.Frames(180, 1f);
            Check(replica != null && replica.gameObject.activeSelf && replica.spriteAnimator.bursts == 0,
                "client holds intact corpse well beyond old clock without endpoint");
            Check(client.activeEnemyDeaths.Count == 1 && client.retiringVisuals.Active == 1
                && client.retiringVisuals.Disposed == 0 && client.replicaDiscardFallbacks == 0
                && client.replicaDiscardBodies.Count == 0,
                "corpse remains owned until real endpoint");

            Instance = host;
            CollisionData ordinary = new CollisionData { OtherRigidbody = new GameObject().Add<SpeculativeRigidbody>() };
            source.specRigidbody.OnRigidbodyCollision(ordinary);
            Check(host.meduziCorpseOutbound.Count == 0 && source.spriteAnimator.bursts == 0,
                "normal nonprojectile collision does not shatter source");
            if (pedestal)
            {
                PhysicsEngine.Instance.overlaps.Clear();
                PhysicsEngine.Instance.overlaps.Add(new CollisionData { OtherRigidbody = source.specRigidbody });
                new GameObject().Add<RewardPedestal>().FinishOverlap();
            }
            else
            {
                GameObject bullet = new GameObject();
                SpeculativeRigidbody body = bullet.Add<SpeculativeRigidbody>(); bullet.Add<Projectile>();
                source.specRigidbody.OnRigidbodyCollision(new CollisionData { OtherRigidbody = body });
            }
            Check(host.meduziCorpseOutbound.Count == 1 && source.spriteAnimator.bursts == 1,
                (pedestal ? "native reward overlap" : "native projectile collision") + " captures actual source terminal");
            Check(source.specRigidbody.OnRigidbodyCollision == null && host.meduziCorpseOwners.Count == 0,
                "native source callback removed and captured ownership consumed");
            host.FlushMeduziCorpseTerminals();
            Check(host.sent.Count == 1 && BitConverter.ToUInt16(host.sent[0], 8) == id,
                "actual send uses identity retained after actor removal");
            Instance = client;
            client.Receive(host.sent[0]); client.Receive(host.sent[0]);
            client.Frames(1, .05f);
            Check(replicaSprite.bursts == 1 && replicaSprite.CurrentClip.name == "burst",
                "source terminal starts one presentation burst on client");
            Check(replicaHealth.completions == 0 && replicaBody.OnRigidbodyCollision == null
                && !replicaBody.enabled && client.nativeReplicaShatters == 0,
                "client never enters native Shatter death completion or collision");
            client.Frames(25, .1f);
            Check(replica != null && replica.gameObject.activeSelf, "client waits for authored burst completion beyond old .75 seconds");
            replicaSprite.Complete(); source.spriteAnimator.Complete();
            client.Frames(2, .05f);
            Check(replica == null && !source.gameObject.activeSelf && client.activeEnemyDeaths.Count == 0
                && client.retiringVisuals.Active == 0 && client.retiringVisuals.Disposed == 1,
                "both source and client reach terminal through animation completion");
            client.Receive(host.sent[0]); client.Frames(2, .05f);
            Check(replicaSprite.bursts == 1, "duplicate terminal cannot replay retired corpse");
            client.ClearDeathFx(); client.ClearMeduziCorpses(); host.ClearMeduziCorpses();
        }
        private static void EarlyAndClear()
        {
            EtgMultiplayerPlugin client = Plugin(false);
            byte[] early = MeduziCorpseWire.Build(ProtocolRevision, 42);
            client.Receive(early);
            MeduziDeathController controller;
            AIActor actor = Body(out controller);
            client.BeginMeduziForTest(actor, controller, 42); client.Frames(1, 0f);
            Check(actor.spriteAnimator.bursts == 1, "terminal before death removal is consumed immediately even while paused");
            client.ClearDeathFx(); client.ClearMeduziCorpses();
            Check(actor == null && client.scheduled.Count == 0 && client.activeEnemyDeaths.Count == 0,
                "clear during burst stops owned routine and destroys body");
            Check(client.retiringVisuals.Active == 0 && client.retiringVisuals.Reclaimed == 1,
                "clear during burst reclaims actual visual ledger token");
            AIActor replacement = Body(out controller);
            client.BeginMeduziForTest(replacement, controller, 42); client.Frames(1, 0f);
            Check(replacement.spriteAnimator.bursts == 0, "clear removes previous floor endpoint for reused identity");
            client.ClearDeathFx(); client.ClearMeduziCorpses(); client.Frames(200, 1f);
            Check(replacement == null && client.scheduled.Count == 0, "clear while waiting cannot resume corpse or endpoint");
            Check(client.retiringVisuals.Active == 0 && client.retiringVisuals.Reclaimed == 2,
                "clear while waiting reclaims actual visual ledger token");

            EtgMultiplayerPlugin host = Plugin(true);
            AIActor sourceActor;
            MeduziDeathController source = Source(host, 43, out sourceActor);
            NativeCorpse(source, sourceActor);
            source.Shatter(); host.ClearMeduziCorpses(); host.FlushMeduziCorpseTerminals();
            Check(host.sent.Count == 0 && host.meduziCorpseOwners.Count == 0, "clear discards unsent previous floor terminal");
        }
        private static void SourceOwnership()
        {
            foreach (string role in new[] { "offline", "client", "unregistered" })
            {
                EtgMultiplayerPlugin plugin = Plugin(role != "client");
                if (role == "offline") plugin.sessionStarted = false;
                MeduziDeathController controller;
                AIActor actor = Body(out controller);
                if (role != "unregistered") plugin.enemyStates[51] = new EnemyState { actor = actor };
                controller.Start(); actor.healthHaver.Die(); controller.Shatter();
                plugin.FlushMeduziCorpseTerminals();
                Check(plugin.sent.Count == 0 && plugin.meduziCorpseOwners.Count == 0,
                    role + " cannot publish an authoritative corpse endpoint");
                plugin.ClearMeduziCorpses();
            }
        }
        private static void Boundary()
        {
            EtgMultiplayerPlugin client = Plugin(false);
            byte[] packet = MeduziCorpseWire.Build(ProtocolRevision, 63);
            Check(packet[4] == 0xC7 && MeduziCorpseWire.Valid(packet, ProtocolRevision),
                "wire emits allocated C7 message with current revision");
            foreach (int index in new[] { 0, 4, 5, 7, 10 })
            {
                byte[] invalid = (byte[])packet.Clone(); invalid[index] ^= 1; client.Receive(invalid);
            }
            client.Receive(null); client.Receive(new byte[11]); client.Receive(new byte[13]);
            Check(client.meduziCorpseTerminals.Count == 0, "malformed type revision length and reserved fields cannot authorize terminal");
            client.Receive(packet);
            MeduziDeathController firstController, secondController;
            AIActor first = Body(out firstController), second = Body(out secondController);
            client.BeginMeduziForTest(first, firstController, 63); client.BeginMeduziForTest(second, secondController, 64);
            client.Frames(2, .05f);
            Check(first.spriteAnimator.bursts == 1 && second.spriteAnimator.bursts == 0,
                "endpoint applies only to its corpse identity");
            MeduziDeathController liveController;
            AIActor live = Body(out liveController);
            client.enemyStates[65] = new EnemyState { actor = live, clientTerminal = true };
            client.ScheduleReplicaDiscard(client.enemyStates[65]);
            client.enemyStates.Remove(65);
            Time.unscaledTime += 3f;
            client.TickReplicaDiscardForTest();
            Check(live == null && client.replicaDiscardFallbacks == 1,
                "actual three second watchdog reclaims an unowned terminal body");
            Check(first != null && second != null && client.activeEnemyDeaths.Count == 2
                && client.retiringVisuals.Active == 2,
                "actual watchdog leaves both retiring corpse bodies and tokens owned");
            client.ClearDeathFx(); client.ClearMeduziCorpses();
        }
        private static void ReconnectTerminalReplay()
        {
            const ushort id = 74;
            EtgMultiplayerPlugin host = Plugin(true);
            PeerHandle original = new PeerHandle { id = 1 };
            host.peers[original].lastRx = PeerTimeout;
            AIActor sourceActor;
            MeduziDeathController source = Source(host, id, out sourceActor);
            NativeCorpse(source, sourceActor);
            host.ReplayMeduziCorpseTerminals(original);
            Check(host.sent.Count == 0 && host.meduziCorpseTerminals.Count == 0,
                "replay cannot invent a terminal before source Shatter");

            EtgMultiplayerPlugin client = Plugin(false);
            MeduziDeathController controller;
            AIActor replica = Body(out controller);
            tk2dSpriteAnimator sprite = replica.spriteAnimator;
            client.BeginMeduziForTest(replica, controller, id); client.Frames(1, .05f);
            replica.aiAnimator.playing = false; sprite.Complete();

            Instance = host;
            GameObject bullet = new GameObject();
            SpeculativeRigidbody bulletBody = bullet.Add<SpeculativeRigidbody>(); bullet.Add<Projectile>();
            source.specRigidbody.OnRigidbodyCollision(new CollisionData { OtherRigidbody = bulletBody });
            host.FlushMeduziCorpseTerminals();
            source.spriteAnimator.Complete();
            Check(host.sent.Count == 0 && host.broadcastPeerSkips == 1 && host.meduziCorpseOutbound.Count == 0,
                "actual BroadcastPacket skips timed out peer while original flush consumes queue");
            Check(host.meduziCorpseTerminals.Contains(id) && !source.gameObject.activeSelf,
                "host retains actual Shatter terminal after source animation completes");
            client.Frames(100, .2f);
            Check(replica != null && sprite.bursts == 0 && client.retiringVisuals.Active == 1,
                "client missing disconnected broadcast still holds its corpse");

            PeerHandle recovered = new PeerHandle { id = 3 };
            host.peers.Remove(original);
            host.peers[recovered] = new Peer { assignedSlot = 1 };
            host.peers[new PeerHandle { id = 2 }] = new Peer { assignedSlot = 2 };
            host.ReplayMeduziCorpseTerminals(recovered);
            Check(host.sent.Count == 1 && host.sentTargets[0].Equals(recovered)
                && MeduziCorpseWire.Valid(host.sent[0], ProtocolRevision) && BitConverter.ToUInt16(host.sent[0], 8) == id,
                "recovery replays original C7 terminal only to supplied new peer handle");
            Instance = client;
            client.Receive(host.sent[0]); client.Frames(1, .05f);
            Check(sprite.bursts == 1 && client.nativeReplicaShatters == 0,
                "replayed missed endpoint starts one presentation burst without native Shatter");
            host.ReplayMeduziCorpseTerminals(recovered);
            client.Receive(host.sent[1]); client.Frames(1, .05f);
            Check(sprite.bursts == 1 && host.meduziCorpseTerminals.Contains(id),
                "repeated ready or handshake replay does not restart active burst or consume host memory");
            sprite.Complete(); client.Frames(2, .05f);
            host.ReplayMeduziCorpseTerminals(recovered);
            client.Receive(host.sent[2]); client.Frames(2, .05f);
            Check(replica == null && sprite.bursts == 1 && client.retiringVisuals.Disposed == 1,
                "duplicate recovery replay cannot rebuild or burst retired corpse");
            int sentBeforeClear = host.sent.Count;
            host.ClearMeduziCorpses(); client.ClearDeathFx(); client.ClearMeduziCorpses();
            host.ReplayMeduziCorpseTerminals(recovered);
            Check(host.sent.Count == sentBeforeClear && host.meduziCorpseTerminals.Count == 0,
                "floor clear removes retained host terminal and stops its replay");
            AIActor replacement = Body(out controller);
            client.BeginMeduziForTest(replacement, controller, id); client.Frames(1, .05f);
            Check(replacement.spriteAnimator.bursts == 0,
                "same id on new floor does not inherit recovered terminal");
            client.ClearDeathFx(); client.ClearMeduziCorpses();
        }
        public static int Run()
        {
            EtgMultiplayerPlugin installer = Plugin(true);
            installer.InstallMeduziCorpseHooks(new Harmony("etgm.r11.meduzi.corpse.offline"));
            new Harmony("etgm.r11.meduzi.corpse.observer").Patch(AccessTools.Method(typeof(MeduziDeathController), "Shatter"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveNativeShatter"));
            NormalEndpoint(false); NormalEndpoint(true); EarlyAndClear(); SourceOwnership(); Boundary(); ReconnectTerminalReplay();
            Console.WriteLine("MEDUZI-CORPSE checks={0} failures={1}", checks, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class MeduziCorpseTestProgram
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.Run(); }
}
