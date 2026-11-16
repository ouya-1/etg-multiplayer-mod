using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull && rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
    }
    public class Component : Object
    {
        private GameObject attached;
        public GameObject gameObject
        {
            get
            {
                if (ReferenceEquals(attached, null)) { attached = new GameObject(); attached.Attach(this); }
                return attached;
            }
            set { attached = value; }
        }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component
    {
        public static readonly List<IEnumerator> Started = new List<IEnumerator>();
        public object StartCoroutine(IEnumerator routine) { Started.Add(routine); return routine; }
    }
    public class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public void Attach(Component component) { component.gameObject = this; components.Add(component); }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return (T)(object)component;
            return null;
        }
        public T GetOrAddComponent<T>() where T : Component, new()
        {
            T found = GetComponent<T>();
            if (found == null) { found = new T(); Attach(found); }
            return found;
        }
    }
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Lerp(float first, float second, float amount)
        {
            return first + (second - first) * Math.Max(0f, Math.Min(1f, amount));
        }
    }
    public static class Time { public static float unscaledTime; }
}

public static class BraveTime { public static float DeltaTime = 0.25f; }
public sealed class HealthHaver : UnityEngine.Object { public bool IsDead; public bool IsAlive { get { return !IsDead; } } }
public sealed class AIActor : UnityEngine.MonoBehaviour
{
    public float LocalTimeScale = 1f;
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsNormalEnemy = true;
}
public class InstantlyDamageAllProjectile : UnityEngine.MonoBehaviour
{
    public bool DoesRadialSlow = true;
    public float RadialSlowInTime, RadialSlowHoldTime = 1f, RadialSlowOutTime = 0.5f,
        RadialSlowTimeModifier;
    public void ApplySlowToEnemy(AIActor target) { }
}

namespace Dungeonator
{
    public class RoomHandler { }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int Value; }

    internal sealed class NetworkEnemyReplica : UnityEngine.MonoBehaviour { }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState { internal AIActor actor; internal int floor; }

        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, sessionStarted = true;
        private byte mySlot = 1;
        private int myFloor = 4, hostFloorCounter = 4;
        private uint sessionEpoch = 1;
        private PeerHandle manualPeer;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        internal readonly List<InstantSlowFrame> applied = new List<InstantSlowFrame>();

        private sealed class Peer { internal int assignedSlot; }

        internal static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        internal static bool IsNetworkEnemyReplica(UnityEngine.Component value) { return true; }
        internal int EnemyIdForActor(AIActor actor)
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (ReferenceEquals(pair.Value.actor, actor)) return pair.Key;
            return -1;
        }
        private byte[] WrapWorldPacket(byte[] packet) { return packet; }
        private void SendTo(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private bool BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); return true; }
        private void StartCoroutine(IEnumerator routine) { UnityEngine.MonoBehaviour.Started.Add(routine); }
        private sealed class FixtureAssertion : Exception { internal FixtureAssertion(string message) : base(message) { } }
        private static int checks, failures, errors;
        private static void Require(bool value, string message) { if (!value) throw new FixtureAssertion(message); }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.0001f; }
        private static void Check(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (FixtureAssertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }

        private static EtgMultiplayerPlugin Fresh(bool client, bool host)
        {
            UnityEngine.MonoBehaviour.Started.Clear();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.IsClient = client;
            plugin.hosting = host;
            Instance = plugin;
            return plugin;
        }

        private AIActor AddEnemy(int id, int floor)
        {
            AIActor actor = new AIActor();
            enemyStates[id] = new EnemyState { actor = actor, floor = floor };
            return actor;
        }

        private static byte[] WrapForRetire(byte[] inner)
        {
            byte[] wrapped = new byte[36 + inner.Length];
            BitConverter.GetBytes(0x4D475445u).CopyTo(wrapped, 0);
            wrapped[4] = 0x0F;
            wrapped[5] = 2;
            BitConverter.GetBytes((ushort)4).CopyTo(wrapped, 6);
            BitConverter.GetBytes(1u).CopyTo(wrapped, 8);
            BitConverter.GetBytes((ushort)inner.Length).CopyTo(wrapped, 32);
            Array.Copy(inner, 0, wrapped, 36, inner.Length);
            return wrapped;
        }

        private void AddPeer(int slot, int handle)
        {
            peers[new PeerHandle { Value = handle }] = new Peer { assignedSlot = slot };
        }

        private static byte[] Frame(byte slot, uint sequence, int enemy, int floor, float inTime,
            float holdTime, float outTime, float modifier)
        {
            byte[] packet = InstantSlowWire.Build(slot, sequence, enemy, floor, inTime, holdTime,
                outTime, modifier, 1);
            Require(packet != null, "valid fixture frame did not build");
            return packet;
        }

        private static InstantlyDamageAllProjectile Shot(float inTime, float hold, float outTime, float modifier)
        {
            InstantlyDamageAllProjectile shot = new InstantlyDamageAllProjectile {
                RadialSlowInTime = inTime, RadialSlowHoldTime = hold,
                RadialSlowOutTime = outTime, RadialSlowTimeModifier = modifier
            };
            return shot;
        }

        private static bool Valid(byte[] packet)
        {
            return InstantSlowWire.Valid(packet, 1);
        }

        private static void RunTimeline()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            AIActor actor = plugin.AddEnemy(1, 4);
            BraveTime.DeltaTime = 0.25f;
            IEnumerator routine = plugin.RadialSlowProgram(actor, 0.5f, 1f, 0.5f, 0.25f);
            Require(routine.MoveNext(), "timeline in-phase did not start");
            Require(Near(actor.LocalTimeScale, 0.625f), "timeline in-phase first write");
            Require(routine.MoveNext(), "timeline in-phase second step missing");
            Require(Near(actor.LocalTimeScale, 0.25f), "timeline in-phase interpolation");
            Require(routine.MoveNext(), "timeline hold did not start");
            Require(Near(actor.LocalTimeScale, 0.25f), "timeline hold value");
            while (routine.MoveNext()) { }
            Require(Near(actor.LocalTimeScale, 1f), "timeline terminal restore");
        }

        private static void RunWireShape()
        {
            byte[] packet = Frame(1, 7u, 9, 4, 0.5f, 1f, 0.5f, 0.25f);
            Require(packet.Length == 32 && packet[4] == 0x23 && packet[5] == 1 && packet[6] == 0 && packet[7] == 1
                && BitConverter.ToUInt32(packet, 8) == 7u && BitConverter.ToUInt16(packet, 12) == 9
                && BitConverter.ToUInt16(packet, 14) == 4
                && Near(BitConverter.ToSingle(packet, 16), 0.5f)
                && Near(BitConverter.ToSingle(packet, 20), 1f)
                && Near(BitConverter.ToSingle(packet, 24), 0.5f)
                && Near(BitConverter.ToSingle(packet, 28), 0.25f), "wire layout changed");
            Require(Valid(packet), "valid frame rejected");
            foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                byte[] bad = (byte[])packet.Clone();
                BitConverter.GetBytes(value).CopyTo(bad, 16);
                Require(!Valid(bad), "non-finite in-time accepted");
            }
            byte[] negative = (byte[])packet.Clone(); BitConverter.GetBytes(-1f).CopyTo(negative, 20);
            Require(!Valid(negative), "negative hold accepted");
            byte[] modifier = (byte[])packet.Clone(); BitConverter.GetBytes(1.01f).CopyTo(modifier, 28);
            Require(!Valid(modifier), "modifier above one accepted");
            byte[] sequence = (byte[])packet.Clone(); BitConverter.GetBytes(0u).CopyTo(sequence, 8);
            Require(!Valid(sequence), "zero sequence accepted");
            byte[] slot = (byte[])packet.Clone(); slot[5] = 4;
            Require(!Valid(slot), "slot above three accepted");
            byte[] revision = (byte[])packet.Clone(); revision[7] = 2;
            Require(!Valid(revision), "foreign revision accepted");
        }

        private static void HostBroadcast()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            AIActor actor = plugin.AddEnemy(3, 4);
            plugin.SubmitInstantSlow(actor, 0.5f, 1f, 0.5f, 0.25f);
            Require(plugin.broadcasts.Count == 1, "host did not broadcast exactly once");
            byte[] packet = plugin.broadcasts[0];
            Require(packet[5] == 0 && BitConverter.ToUInt16(packet, 12) == 3
                && BitConverter.ToUInt16(packet, 14) == 4, "host broadcast identity changed");
            Require(Near(BitConverter.ToSingle(packet, 16), 0.5f)
                && Near(BitConverter.ToSingle(packet, 20), 1f)
                && Near(BitConverter.ToSingle(packet, 24), 0.5f)
                && Near(BitConverter.ToSingle(packet, 28), 0.25f), "host broadcast programme changed");
        }

        private static void ClientRequest()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(5, 4);
            plugin.SubmitInstantSlow(actor, 0.5f, 1f, 0.5f, 0.25f);
            Require(plugin.sent.Count == 1, "client did not send one request");
            byte[] packet = plugin.sent[0];
            Require(packet[5] == 1 && BitConverter.ToUInt16(packet, 12) == 5
                && BitConverter.ToUInt16(packet, 14) == 4, "client request identity changed");
            Require(plugin.pendingInstantSlow.Count == 1, "client request did not retain retry state");
        }

        private static void ClientTick()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(6, 4);
            plugin.SubmitInstantSlow(actor, 0.5f, 1f, 0.5f, 0.25f);
            byte[] original = plugin.sent[0];
            Time.unscaledTime = 0f;
            plugin.TickInstantSlow();
            Require(plugin.sent.Count == 1, "client retried before its delay");
            Time.unscaledTime = 0.16f;
            plugin.TickInstantSlow();
            Require(plugin.sent.Count == 2 && ReferenceEquals(plugin.sent[1], original),
                "client retry did not reuse the wrapped packet");
            Time.unscaledTime = 4.1f;
            plugin.TickInstantSlow();
            Require(plugin.pendingInstantSlow.Count == 0, "client request did not expire");
            Require(plugin.instantSlowRejectedClient == 1,
                "expired request was not counted");
        }

        private static void HostReceiveAndRelay()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            AIActor actor = plugin.AddEnemy(7, 4);
            plugin.AddPeer(1, 100);
            byte[] packet = Frame(1, 10u, 7, 4, 0f, 1f, 0f, 0.5f);
            plugin.HandleInstantSlow(packet, new PeerHandle { Value = 100 });
            Require(plugin.instantSlowRelayed == 1 && plugin.broadcasts.Count == 1,
                "host did not apply and relay the client request");
            Require(plugin.instantSlowClientApplied == 1 && plugin.instantSlowHostApplied == 0,
                "host counter classified the client request as a host cast");
            Require(plugin.broadcasts[0][5] == 1, "relay lost the source slot");
        }

        private static void ClientReceive()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(8, 4);
            byte[] packet = Frame(0, 11u, 8, 4, 0f, 1f, 0f, 0.5f);
            plugin.HandleInstantSlow(packet, new PeerHandle { Value = 0 });
            Require(plugin.instantSlowHostApplied == 1 && plugin.broadcasts.Count == 0,
                "client did not apply the host broadcast once");
            plugin.HandleInstantSlow(packet, new PeerHandle { Value = 0 });
            Require(plugin.instantSlowHostApplied == 1 && plugin.instantSlowDuplicates == 1,
                "duplicate host broadcast was applied twice");
        }

        private static void ClientApplyClearsRetry()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(16, 4);
            plugin.SubmitInstantSlow(actor, 0f, 1f, 0f, 0.5f);
            uint sequence = BitConverter.ToUInt32(plugin.sent[0], 8);
            plugin.HandleInstantSlow(Frame(0, sequence, 16, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 0,
                "applied host answer left the client request retrying");
        }

        private static void ClientApplyClearsRetryForForeignSequence()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(17, 4);
            plugin.SubmitInstantSlow(actor, 0f, 1f, 0f, 0.5f);
            byte[] wrapped = WrapForRetire(plugin.sent[0]);
            plugin.sent[0] = wrapped;
            plugin.pendingInstantSlow[BitConverter.ToUInt32(wrapped, 36 + 8)].packet = wrapped;
            plugin.HandleInstantSlow(Frame(0, 101u, 17, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 0,
                "host answer with the host's own sequence left the client request retrying");
        }

        private static void ClientAcceptsRelayedClientSource()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(21, 4);
            plugin.AddPeer(0, 200);
            plugin.AddPeer(2, 202);
            plugin.HandleInstantSlow(Frame(2, 70u, 21, 4, 0f, 1f, 0f, 0.5f),
                new PeerHandle { Value = 202 });
            Require(plugin.instantSlowClientApplied == 1 && plugin.instantSlowInvalid == 0,
                "client rejected the host relay of another player's slow");
            plugin.HandleInstantSlow(Frame(2, 71u, 21, 4, 0f, 1f, 0f, 0.5f),
                new PeerHandle { Value = 200 });
            Require(plugin.instantSlowClientApplied == 1,
                "client accepted a relay attributed to the wrong source");
        }

        private static void ClientExpiryCountsOnce()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(22, 4);
            Time.unscaledTime = 0f;
            plugin.SubmitInstantSlow(actor, 0f, 1f, 0f, 0.5f);
            Time.unscaledTime = 4.1f;
            plugin.TickInstantSlow();
            plugin.TickInstantSlow();
            Require(plugin.pendingInstantSlow.Count == 0 && plugin.instantSlowRejectedClient == 1,
                "expired request was counted more than once or retained");
        }

        private static void ClientApplyKeepsOtherTargets()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor first = plugin.AddEnemy(18, 4);
            AIActor second = plugin.AddEnemy(19, 4);
            plugin.SubmitInstantSlow(first, 0f, 1f, 0f, 0.5f);
            plugin.SubmitInstantSlow(second, 0f, 1f, 0f, 0.5f);
            plugin.HandleInstantSlow(Frame(0, 102u, 18, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 1,
                "host answer for one target retired another target's request");
            Require(BitConverter.ToUInt16(plugin.pendingInstantSlow[2]
                .packet, InstantSlowWire.EnemyIdOffset) == 19,
                "retained request no longer names the other target");
        }

        private static void ClientApplyKeepsRepeatedRequestForSameTarget()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(20, 4);
            plugin.SubmitInstantSlow(actor, 0f, 1f, 0f, 0.5f);
            plugin.SubmitInstantSlow(actor, 0f, 2f, 0f, 0.25f);
            plugin.HandleInstantSlow(Frame(0, 103u, 20, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.pendingInstantSlow.Count == 1,
                "one host answer retired an unrelated later slow for the same target");
        }

        private static void StaleSequence()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            plugin.AddEnemy(9, 4);
            plugin.HandleInstantSlow(Frame(0, 20u, 9, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            plugin.HandleInstantSlow(Frame(0, 19u, 9, 4, 0f, 1f, 0f, 0.25f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 1 && plugin.instantSlowDuplicates == 1,
                "older sequence replaced a newer slow");
        }

        private static void DifferentSources()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            plugin.AddEnemy(10, 4);
            plugin.AddPeer(1, 101);
            plugin.AddPeer(2, 102);
            plugin.HandleInstantSlow(Frame(1, 30u, 10, 4, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 101 });
            plugin.HandleInstantSlow(Frame(2, 30u, 10, 4, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 102 });
            Require(plugin.instantSlowClientApplied == 2 && plugin.instantSlowDuplicates == 0,
                "two sources sharing a sequence were treated as one");
        }

        private static void WrongSourceOrFloor()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            plugin.AddEnemy(12, 4);
            plugin.AddPeer(1, 103);
            plugin.HandleInstantSlow(Frame(2, 40u, 12, 4, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 103 });
            Require(plugin.instantSlowRelayed == 0, "claimed slot differing from the connection was accepted");
            plugin.HandleInstantSlow(Frame(1, 41u, 12, 5, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 103 });
            Require(plugin.instantSlowRelayed == 0, "wrong-floor request was accepted");
            plugin.HandleInstantSlow(Frame(1, 42u, 12, 4, 0f, 1f, 0f, 0.5f), new PeerHandle { Value = 999 });
            Require(plugin.instantSlowRelayed == 0, "unknown connection was accepted");
        }

        private static void DeadOrForeignTarget()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            AIActor actor = plugin.AddEnemy(13, 4);
            actor.healthHaver.IsDead = true;
            plugin.HandleInstantSlow(Frame(0, 50u, 13, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 0, "dead target received a slow");
            actor.healthHaver.IsDead = false; actor.IsNormalEnemy = false;
            plugin.HandleInstantSlow(Frame(0, 51u, 13, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 0, "non-normal target received a slow");
            plugin.HandleInstantSlow(Frame(0, 52u, 99, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 0, "unknown target received a slow");
        }

        private static void ClearState()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, false);
            plugin.AddEnemy(14, 4);
            plugin.HandleInstantSlow(Frame(0, 60u, 14, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            plugin.ClearInstantSlow();
            plugin.HandleInstantSlow(Frame(0, 1u, 14, 4, 0f, 1f, 0f, 0.5f), new PeerHandle());
            Require(plugin.instantSlowHostApplied == 1 && plugin.instantSlowDuplicates == 0,
                "floor/session clear retained an old sequence");
        }

        private static void NativePostfixGate()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, true);
            AIActor actor = plugin.AddEnemy(15, 4);
            InstantlyDamageAllProjectile shot = Shot(0.5f, 1f, 0.5f, 0.25f);
            EtgMultiplayerPlugin.ApplySlowToEnemyPostfix(shot, actor);
            Require(plugin.broadcasts.Count == 1, "postfix did not broadcast the native slow");
            shot.DoesRadialSlow = false;
            EtgMultiplayerPlugin.ApplySlowToEnemyPostfix(shot, actor);
            Require(plugin.broadcasts.Count == 1, "non-slow projectile was reported");
            shot.DoesRadialSlow = true; shot.RadialSlowHoldTime = float.NaN;
            EtgMultiplayerPlugin.ApplySlowToEnemyPostfix(shot, actor);
            Require(plugin.broadcasts.Count == 1, "non-finite native fields were reported");
        }

        public static int Main()
        {
            try
            {
                Harmony harmony = new Harmony("etgm.instant-slow.1153");
                new EtgMultiplayerPlugin().InstallInstantSlowHooks(harmony);
                MethodInfo apply = AccessTools.Method(typeof(InstantlyDamageAllProjectile), "ApplySlowToEnemy");
                Patches patches = Harmony.GetPatchInfo(apply);
                Require(patches != null && patches.Postfixes.Count == 1
                    && patches.Postfixes[0].owner == "etgm.instant-slow.1153",
                    "native ApplySlowToEnemy postfix was not installed");
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR installation | " + error);
                return 2;
            }
            Check("wire-shape-and-rejections", RunWireShape);
            Check("radial-slow-timeline", RunTimeline);
            Check("host-broadcast", HostBroadcast);
            Check("client-request", ClientRequest);
            Check("client-retry-and-expiry", ClientTick);
            Check("host-receive-and-relay", HostReceiveAndRelay);
            Check("client-receive-and-dedupe", ClientReceive);
            Check("client-apply-clears-retry", ClientApplyClearsRetry);
            Check("client-answer-clears-retry-across-sequences", ClientApplyClearsRetryForForeignSequence);
            Check("client-accepts-relayed-client-source", ClientAcceptsRelayedClientSource);
            Check("client-expiry-counts-once", ClientExpiryCountsOnce);
            Check("client-answer-keeps-other-targets", ClientApplyKeepsOtherTargets);
            Check("client-answer-keeps-repeated-same-target", ClientApplyKeepsRepeatedRequestForSameTarget);
            Check("stale-sequence", StaleSequence);
            Check("different-source-sequences", DifferentSources);
            Check("wrong-source-or-floor", WrongSourceOrFloor);
            Check("dead-or-foreign-target", DeadOrForeignTarget);
            Check("clear-floor-scope", ClearState);
            Check("native-postfix-gate", NativePostfixGate);
            Console.WriteLine("INSTANT_SLOW checks=" + checks + " failures=" + failures + " errors=" + errors
                + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
