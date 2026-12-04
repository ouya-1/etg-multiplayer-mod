using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public class Transform { public Vector2 position = new Vector2(2f, 3f); }
    public class Component
    {
        public Transform transform = new Transform();
        public int id = 37;
        // Major cases have no Chest component attached.
        public T GetComponent<T>() where T : class { return null; }
    }
    public static class Mathf
    {
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
    public static class Time { public static float unscaledTime = 10f; }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
}
public class Chest : Component { public string overrideOpenAnimName; }
public class MinorBreakable : Component
{
    public bool IsBroken;
    public void Break() { IsBroken = true; }
}
public class BreakableObject : Component { public void Break() { } }
public class MajorBreakable : Component
{
    public float HitPoints = 25f, DamageReduction, MinHitPointsFromNonExplosions;
    public int EnemyDamageOverride = -1, calls;
    public bool IsSecretDoor, OnlyExplosions, IsDestroyed, crackVisible;
    public Vector2 sourceDirection;
    public byte sourceFlags;
    public void ApplyDamage(float amount, Vector2 direction, bool enemy, bool explosion = false, bool forced = false)
    {
        calls++;
        sourceDirection = direction;
        sourceFlags = (byte)((enemy ? 1 : 0) | (explosion ? 2 : 0) | (forced ? 4 : 0));
        if (IsDestroyed || (!forced && !explosion && (OnlyExplosions || (IsSecretDoor && HitPoints <= 1f)))) return;
        float reduction = enemy && EnemyDamageOverride > 0 ? EnemyDamageOverride : amount;
        reduction = Math.Max(0f, reduction - DamageReduction);
        if (IsSecretDoor && !forced) reduction = Math.Min(reduction, HitPoints - 1f);
        if (!explosion && MinHitPointsFromNonExplosions > 0f)
            reduction = Math.Min(reduction, HitPoints - MinHitPointsFromNonExplosions);
        if (forced) reduction = enemy && EnemyDamageOverride > 0 ? EnemyDamageOverride : amount;
        if (reduction <= 0f) return;
        HitPoints -= reduction;
        crackVisible = IsSecretDoor && HitPoints <= 12.5f;
        IsDestroyed = HitPoints <= 0f;
    }
}
// Declaration-only dependencies for unrelated environment kinds; no wire or native
// behavior for these kinds is exercised by the major damage cases.
public struct TorchEvent
{
    public int Id, DamageTypes;
    public uint Revision;
    public float X, Y, VelocityX, VelocityY;
    public byte Slot;
    public bool Request, Lit;
}
public struct DemonFaceWaterEvent
{
    public int Id;
    public uint Sequence;
    public float X, Y;
    public byte Slot;
    public bool Request;
}
public static class TorchWire
{
    public const byte EnvironmentKind = 14;
    public static TorchEvent Read(byte[] packet) { throw new NotSupportedException("Torch wire is outside the major damage model"); }
}
public static class DemonFaceWaterWire
{
    public const byte EnvironmentKind = 15;
    public static DemonFaceWaterEvent Read(byte[] packet) { throw new NotSupportedException("Water wire is outside the major damage model"); }
}
public class FireplaceEvent { public int Slot; }
public class KickableEvent { public int Slot; }
public static class FireplaceWire
{
    public const byte EnvironmentKind = 9;
    public static bool TryRead(byte[] data, uint magic, byte revision, bool request, out FireplaceEvent value)
    {
        value = new FireplaceEvent(); return false;
    }
}
public static class KickableWire
{
    public const byte EnvironmentKind = 10;
    public static bool TryRead(byte[] data, uint magic, byte revision, bool request, out KickableEvent value)
    {
        value = new KickableEvent(); return false;
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; }
    public partial class EtgMultiplayerPlugin
    {
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private sealed class NpcPersonalVariant { public int source; }
        private sealed class NpcPersonalRewardSource { public uint variantRequest; }
        private static NpcPersonalRewardSource NpcPersonalSource(Component component) { return null; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection)
        { throw new NotSupportedException("Personal NPC request is outside the major damage fixture."); }
        private const uint Magic = 0x4D475445;
        private const byte EnvironmentTruthChestUnsealed = 8;
        private sealed class Peer
        {
            public int assignedSlot = 1, environmentInFlight;
            public uint connectionGeneration = 1;
            public PeerHandle handle = new PeerHandle { id = 1 };
            public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true, hosting, replayingEnvironment;
        private bool TransportReady = true, HasManualPeer = true;
        private byte mySlot = 1;
        private int hostFloorCounter = 1;
        private uint sessionEpoch = 1, environmentRequestCounter;
        private int environmentActorSlot, pendingHostEnvironmentCount;
        private float environmentActorExpiresAt;
        private long environmentRequestDuplicates, environmentRequestsStale, environmentTerminalAtAdmission,
            environmentQueueRejects, environmentRequestsDeferred, environmentRequestsApplied;
        private readonly List<HostEnvironmentQueue> pendingHostEnvironmentRequests = new List<HostEnvironmentQueue>();
        private readonly List<byte[]> dispatched = new List<byte[]>();
        private Component target;
        private static int checks, failures;

        private void HandleCursePotRequest(byte[] packet, Peer connection)
        { throw new NotSupportedException("Curse pot path is outside the major damage model"); }
        private bool EnvironmentSceneReady() { return true; }
        private static int EnvironmentId(byte kind, Component component) { return component.id; }
        private void DispatchEnvironmentRequest(byte[] packet, int id, uint txn) { dispatched.Add(packet); }
        private bool IsEnvironmentDirection(byte direction) { return direction < 4; }
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind) { return false; }
        private HostEnvironmentQueue HostEnvironmentQueueFor(Peer connection)
        {
            foreach (HostEnvironmentQueue queue in pendingHostEnvironmentRequests)
                if (queue.connection == connection) return queue;
            var created = new HostEnvironmentQueue { connection = connection };
            pendingHostEnvironmentRequests.Add(created);
            return created;
        }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source) { return target; }
        private byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle source) { return EnvironmentAckUnknown; }
        private void SendEnvironmentAck(PeerHandle source, byte status, uint txn, int id, float applied) { }
        private void OpenChestForClient(Vector2 position) { }
        // This model has no carried chest and never executes the chest branch.
        private bool IsChestCarrySourceTerminal(int id) { return false; }
        private byte OpenChestForClient(int id, Vector2 position)
        { throw new NotSupportedException("Chest open is outside the major damage model"); }
        private byte ApplyEnvironmentFlipRequest(byte[] packet, int id, int slot, uint txn, PeerHandle source) { return EnvironmentAckApplied; }
        private const byte EnvironmentLedgerRetryable = 5;
        private void ApplyEnvironmentTrapRequest(int id, int slot, uint txn, PeerHandle source, Vector2 position) { }
        private void LogBoth(string value) { }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < 0.0001f; }
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static bool CaptureDamage(MajorBreakable major, float damage, Vector2 direction, byte flags)
        {
            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("MajorDamagePrefix");
            object[] arguments = method.GetParameters().Length == 2
                ? new object[] { major, damage }
                : new object[] { major, damage, direction, (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0 };
            return (bool)method.Invoke(null, arguments);
        }
        private static bool CaptureBreak(MajorBreakable major, Vector2 direction)
        {
            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("MajorBreakPrefix");
            object[] arguments = method.GetParameters().Length == 1
                ? new object[] { major } : new object[] { major, direction };
            return (bool)method.Invoke(null, arguments);
        }
        private static byte[] Request(MajorBreakable major, float damage, Vector2 direction, byte flags)
        {
            var sender = new EtgMultiplayerPlugin();
            Instance = sender;
            Check(!CaptureDamage(major, damage, direction, flags), "client damage is redirected flags=" + flags);
            Check(sender.dispatched.Count == 1, "one request dispatched flags=" + flags);
            return sender.dispatched[0];
        }
        private static EtgMultiplayerPlugin Host(Component target)
        {
            return new EtgMultiplayerPlugin { IsClient = false, hosting = true, target = target };
        }
        private void DrainFixture()
        {
            foreach (HostEnvironmentQueue queue in pendingHostEnvironmentRequests)
                while (queue.requests.Count > 0)
                {
                    PendingEnvironmentRequest request = queue.requests.Dequeue();
                    ApplyEnvironmentRequest(request.packet, request.slot, request.txn, request.source);
                    queue.connection.environmentInFlight--;
                    pendingHostEnvironmentCount--;
                }
        }
        private static void Apply(MajorBreakable major, float damage, byte flags)
        {
            int previousCalls = major.calls;
            var host = Host(major);
            var peer = new Peer();
            byte[] packet = Request(major, damage, new Vector2(-3.5f, 2.25f), flags);
            host.HandleEnvironmentRequest(packet, peer);
            Check(host.pendingHostEnvironmentCount == 1 && major.calls == previousCalls, "admission queues native work flags=" + flags);
            host.DrainFixture();
            Check(major.calls == previousCalls + 1, "apply reaches native boundary once flags=" + flags);
        }

        public static int Main()
        {
            foreach (byte flags in new byte[] { 0, 1, 2, 3, 4, 5, 6, 7 })
            {
                var major = new MajorBreakable { HitPoints = 100f };
                Vector2 direction = new Vector2(-3.5f, 2.25f);
                byte[] packet = Request(major, 6f, direction, flags);
                Check(packet.Length == 40 && packet[24] == EnvironmentDamaged && packet[25] == EnvironmentMajor,
                    "existing request shape unchanged flags=" + flags);
                Check(packet[27] == flags, "packet retains source booleans flags=" + flags);
                Check(Near(BitConverter.ToSingle(packet, 32), direction.x) && Near(BitConverter.ToSingle(packet, 36), direction.y),
                    "packet retains signed direction flags=" + flags);
                var host = Host(major);
                var peer = new Peer();
                host.HandleEnvironmentRequest(packet, peer);
                Check(host.pendingHostEnvironmentCount == 1 && major.calls == 0, "queued before native apply flags=" + flags);
                host.DrainFixture();
                Check(major.sourceFlags == flags, "native boundary gets source booleans flags=" + flags);
                Check(Near(major.sourceDirection.x, direction.x) && Near(major.sourceDirection.y, direction.y),
                    "native boundary gets signed direction flags=" + flags);
                host.HandleEnvironmentRequest(packet, peer);
                host.DrainFixture();
                Check(major.calls == 1 && host.environmentRequestDuplicates == 1, "duplicate txn never reapplies flags=" + flags);
            }

            var secret = new MajorBreakable { IsSecretDoor = true };
            Apply(secret, 100f, 0);
            Check(Near(secret.HitPoints, 1f) && secret.crackVisible && !secret.IsDestroyed,
                "ordinary secret shot cracks wall but preserves one HP");
            Apply(secret, 6f, 0);
            Check(Near(secret.HitPoints, 1f) && !secret.IsDestroyed, "ordinary shot cannot open one-HP secret");
            var normalExplosion = new MajorBreakable { IsSecretDoor = true };
            Apply(normalExplosion, 100f, 2);
            Check(Near(normalExplosion.HitPoints, 1f) && !normalExplosion.IsDestroyed,
                "non-forced explosion does not invent breakSecretWalls semantics");
            Apply(secret, 100000f, 6);
            Check(secret.IsDestroyed, "native explicit breakSecretWalls force still opens secret");

            var resistant = new MajorBreakable { DamageReduction = 3f };
            Apply(resistant, 6f, 0);
            Check(Near(resistant.HitPoints, 22f), "ordinary reduction remains native");
            var enemy = new MajorBreakable { EnemyDamageOverride = 8, DamageReduction = 2f };
            Apply(enemy, 100f, 1);
            Check(Near(enemy.HitPoints, 19f), "enemy override and reduction both remain native");
            var explosionOnly = new MajorBreakable { OnlyExplosions = true };
            Apply(explosionOnly, 8f, 0);
            Check(Near(explosionOnly.HitPoints, 25f), "nonexplosion cannot damage explosion-only object");
            Apply(explosionOnly, 8f, 2);
            Check(Near(explosionOnly.HitPoints, 17f), "genuine explosion damages explosion-only object");
            var floor = new MajorBreakable { MinHitPointsFromNonExplosions = 5f };
            Apply(floor, 100f, 0);
            Check(Near(floor.HitPoints, 5f), "ordinary damage honors nonexplosion floor");

            var sequenceSender = new EtgMultiplayerPlugin();
            var sequenceMajor = new MajorBreakable { IsSecretDoor = true };
            var sequenceHost = Host(sequenceMajor);
            var sequencePeer = new Peer();
            Instance = sequenceSender;
            CaptureDamage(sequenceMajor, 6f, new Vector2(1f, 0f), 0);
            CaptureDamage(sequenceMajor, 6f, new Vector2(0f, -1f), 0);
            Check(sequenceSender.dispatched.Count == 2
                && BitConverter.ToUInt32(sequenceSender.dispatched[0], 12) == 1
                && BitConverter.ToUInt32(sequenceSender.dispatched[1], 12) == 2,
                "continuous attacks allocate distinct transaction numbers");
            sequenceHost.HandleEnvironmentRequest(sequenceSender.dispatched[0], sequencePeer);
            sequenceHost.HandleEnvironmentRequest(sequenceSender.dispatched[1], sequencePeer);
            Check(sequenceHost.pendingHostEnvironmentCount == 2 && sequenceMajor.calls == 0,
                "same connection queues both new attacks before native work");
            sequenceHost.DrainFixture();
            Check(sequenceMajor.calls == 2 && Near(sequenceMajor.HitPoints, 13f)
                && !sequenceMajor.IsDestroyed && Near(sequenceMajor.sourceDirection.y, -1f),
                "same connection applies consecutive attacks with source direction");
            sequenceHost.HandleEnvironmentRequest(sequenceSender.dispatched[0], sequencePeer);
            sequenceHost.HandleEnvironmentRequest(sequenceSender.dispatched[1], sequencePeer);
            sequenceHost.DrainFixture();
            Check(sequenceMajor.calls == 2 && sequenceHost.environmentRequestDuplicates == 2,
                "retries of both transactions do not repeat continuous attacks");

            var sender = new EtgMultiplayerPlugin();
            Instance = sender;
            Check(!CaptureBreak(new MajorBreakable(), new Vector2(4f, -2f)), "direct break is redirected");
            var direct = new MajorBreakable { IsSecretDoor = true };
            var directHost = Host(direct);
            directHost.HandleEnvironmentRequest(sender.dispatched[0], new Peer());
            directHost.DrainFixture();
            Check(direct.IsDestroyed && direct.sourceFlags == 4, "explicit break preserves existing forced terminal behavior");
            Check(Near(direct.sourceDirection.x, 4f) && Near(direct.sourceDirection.y, -2f),
                "direct break retains native direction");

            foreach (int malformed in new[] { 0, 1, 2 })
            {
                var major = new MajorBreakable();
                byte[] packet = Request(major, 6f, Vector2.zero, 0);
                if (malformed == 0) packet[27] = 8;
                if (malformed == 1) BitConverter.GetBytes(float.NaN).CopyTo(packet, 32);
                if (malformed == 2) BitConverter.GetBytes(float.PositiveInfinity).CopyTo(packet, 36);
                var host = Host(major);
                var peer = new Peer();
                host.HandleEnvironmentRequest(packet, peer);
                Check(host.pendingHostEnvironmentCount == 0 && peer.environmentLedger.Count == 0 && major.calls == 0,
                    "invalid major metadata rejected at admission case=" + malformed);
            }
            var minorSender = new EtgMultiplayerPlugin();
            var minor = new MinorBreakable();
            minorSender.SendEnvironmentRequest(minor, EnvironmentMinor, 100000f);
            var minorHost = Host(minor);
            minorHost.HandleEnvironmentRequest(minorSender.dispatched[0], new Peer());
            minorHost.DrainFixture();
            Check(minor.IsBroken && minorSender.dispatched[0][27] == 0,
                "minor request keeps old native break and empty major metadata");

            foreach (int passthrough in new[] { 0, 1, 2 })
            {
                var plugin = new EtgMultiplayerPlugin();
                Instance = plugin;
                if (passthrough == 0) plugin.IsClient = false;
                if (passthrough == 1) plugin.sessionStarted = false;
                if (passthrough == 2) plugin.replayingEnvironment = true;
                Check(CaptureDamage(new MajorBreakable(), 6f, Vector2.zero, 0) && plugin.dispatched.Count == 0,
                    "host offline or replay keeps native path case=" + passthrough);
            }
            Console.WriteLine("MAJOR_DAMAGE_CONTEXT_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
