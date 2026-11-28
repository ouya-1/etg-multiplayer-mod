// Correctness regressions converted from defect witnesses; product methods are extracted by the runner.
// Steam, Unity objects, prefab construction, poses and inventory reads are modeled boundaries.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static void Destroy(Object value) { } }
    public class GameObject : Object { }
    public class Component : Object { public Transform transform = new Transform(); }
    public class Transform { public Vector2 position; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
    }
}
public class MinorBreakable : Component { public bool IsBroken; }
class FlippableCover { }
public class MajorBreakable : Component { public bool IsDestroyed; }
public class BasicTrapController { public void Trigger() { } }
public class HangingObjectController { }
public class tk2dBaseSprite { }
public class tk2dSpriteAnimationClip { }
public class RoomHandler { public bool IsSealed; }
public class DungeonDoorController { public int unseals; public void DoUnseal(RoomHandler room) { unseals++; } }
public static class Dungeon { public static bool IsGenerating; }
public class PlayerController { public int clears; public void ClearInputOverride(string reason) { clears++; } }
public class GameManager
{
    public static bool HasInstance = true;
    public static int instanceReads;
    public static GameManager Current = new GameManager();
    public static GameManager Instance { get { instanceReads++; return Current; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsLoadingLevel;
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public bool IsValid; }
    public partial class EtgMultiplayerPlugin
    {
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private void HandleNpcBlocknerState(byte[] packet)
        { throw new NotSupportedException("Blockner state is outside the round-two audit fixture."); }
        private const int Magic = 123;
        private const byte ProtocolRevision = 80;
        private const int MaxPeers = 3;
        private bool IsClient, hosting = true, sessionStarted = true;
        private byte mySlot;
        private PeerHandle manualPeer = new PeerHandle { IsValid = true };
        private byte[] lastBroadcast, lastDirect;
        private void BroadcastWorldPacket(byte[] packet) { lastBroadcast = packet; }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { lastDirect = packet; }
        private void LogBoth(string text) { }
        private void EnvironmentLogThrottled(string key, string text) { }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private sealed class Peer
        {
            public int assignedSlot = 1, environmentInFlight;
            public uint connectionGeneration = 7;
            public PeerHandle handle = new PeerHandle { IsValid = true };
            public readonly EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }
        private uint sessionEpoch = 3;
        private readonly List<HostEnvironmentQueue> pendingHostEnvironmentRequests = new List<HostEnvironmentQueue>();
        private readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();
        private int pendingHostEnvironmentCount, environmentRequestDuplicates, environmentRequestsStale;
        private int environmentTerminalAtAdmission, environmentQueueRejects, environmentRequestsDeferred, environmentNoWorkMissingCache;

        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<int, Component> environmentIndex = new Dictionary<int, Component>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayDeferredAt = new Dictionary<int, float>();
        private readonly Dictionary<int, uint> pendingEnvironmentReplayEpoch = new Dictionary<int, uint>();
        private readonly Dictionary<int, int> pendingEnvironmentReplayFloor = new Dictionary<int, int>();
        private readonly Dictionary<int, int> pendingEnvironmentReplayAttempts = new Dictionary<int, int>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayFirstAt = new Dictionary<int, float>();
        private readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests =
            new Dictionary<uint, ClientEnvironmentRequest>();
        private readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        private float environmentSendTokens, environmentSendTokenAt;
        private int environmentSendsPaced;
        private int environmentUnknownReplies, environmentTerminalReplies, environmentResolveBusyReplies;
        private int environmentRequestAcks, environmentRequestUnknown, environmentAcksSent, replayCalls;
        private bool replayingTrap;
        private bool EnvironmentReplayAllowed() { return true; }
        private void DeferEnvironmentReplay(int id, byte[] packet) { pendingEnvironmentReplays[id] = packet; }
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new NotSupportedException(); }
        private bool TrySpawnFoldingTable(object spawn) { return true; }
        private bool TryReplayChestOpen(Vector2 position) { return true; }
        private BasicTrapController FindTrap(int id, Vector2 position) { return null; }
        private HangingObjectController FindHanging(int id, Vector2 position) { return null; }
        private void CallHangingFall(HangingObjectController obj) { }
        private bool TryReplayMajorHitPoints(int id, Vector2 position, float hp) { return true; }
        private bool TryReplayEnvironmentState(byte[] packet) { replayCalls++; return true; }

        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies =
            new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private readonly List<int> companionScratchSlots = new List<int>();
        private readonly List<uint> companionScratchKeys = new List<uint>();
        private readonly List<LocalCompanion> companionLocalLive = new List<LocalCompanion>();
        private int companionDefinitionPending, companionDestroyed, companionProxiesLive;
        private int companionEntryOverflow, companionEntriesSent, companionStatesSent;
        private uint companionSequence;
        private float companionNextDefinitionAt;
        private string companionLastEvent;
        private bool anchorReady;
        private int builds, resolves;
        private int companionStartupLogged, companionFloor, myFloor, hostFloorCounter;
        private int companionEndsSent, companionEndsReceived, companionStateReceived, companionStateRejected;
        private float companionStateTimer;
        private readonly List<LocalCompanion> companionLocalPool = new List<LocalCompanion>();
        private readonly List<uint> companionRemovedKeys = new List<uint>();
        private bool localReady;
        private bool CompanionLocalReady() { return localReady; }
        private void RefreshLocalCompanions() { }
        private void ReportCompanionDiagnostics(float dt, bool ready) { }
        private bool prefabReady = true;
        private static string ReadAscii(byte[] bytes, int start, int length) { return Encoding.ASCII.GetString(bytes, start, length); }
        private bool TryResolveCompanionPrefab(byte kind, string guid, int itemId, out GameObject prefab)
        {
            resolves++;
            prefab = prefabReady ? new GameObject() : null;
            return prefabReady;
        }
        private void BuildCompanionProxy(CompanionProxy proxy, GameObject prefab) { builds++; proxy.go = new GameObject(); }
        private void SetCompanionProxyVisible(CompanionProxy proxy, bool visible) { proxy.visible = visible; }
        private int CompanionFrameDrift(tk2dSpriteAnimationClip clip, int a, int b) { return Math.Abs(a - b); }
        private bool TryCompanionAnchor(int slot, out Vector2 center) { center = Vector2.zero; return anchorReady; }
        private void DriveCompanionProxy(CompanionProxy proxy, Vector2 center, float dt) { }
        private void LogCompanionProxy(CompanionProxy proxy) { }

        private sealed class PlayerRunStats
        {
            public Guid participantId = Guid.NewGuid();
            public string cardItemsText = "", cardResources = "";
            public uint revision;
        }
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly StringBuilder cardRefreshDiag = new StringBuilder();
        private int statsCardRefreshUpdates;
        private List<int> CheckpointCardItems(int slot) { return new List<int> { 1, 2 }; }
        private string CardItemsText(List<int> items) { return "1,2"; }
        private string CheckpointCardResources(int slot) { return "1|2|3"; }
        private string CardItemsSourceOf(int slot) { return slot == 0 ? "local" : "no-player"; }
        private void ApplyCardItemsText(PlayerRunStats stats, string text) { stats.cardItemsText = text; }

        private static int checks, failures;
        private static void Observe(string name, bool condition, string detail)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "OBSERVED " : "MISMATCH ") + name + " " + detail);
        }

        private static void EnvironmentWitness()
        {
            foreach (byte kind in new byte[] { EnvironmentMinor, EnvironmentMajor })
            {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
                host.environmentIndex[11] = kind == EnvironmentMinor
                    ? (Component)new MinorBreakable { IsBroken = true }
                    : new MajorBreakable { IsDestroyed = true };
                client.pendingEnvironmentRequests[7] = new ClientEnvironmentRequest { id = 11, txn = 7 };
                host.ReplyEnvironmentTerminalState(11, 7, new PeerHandle { IsValid = true });
                uint revision = BitConverter.ToUInt32(host.lastBroadcast, 12);
                client.HandleEnvironmentState(host.lastBroadcast);
                client.HandleEnvironmentAck(host.lastDirect);
                Observe("R2-01-valid-terminal-kind-" + kind,
                    revision == 1 && client.replayCalls == 1 && client.environmentStates[11].destroyed,
                    "wireRevision=" + revision + " replayCalls=" + client.replayCalls);
                Observe("R2-01-state-before-ack-clears-retry-kind-" + kind,
                    client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestAcks == 0,
                    "pending=" + client.pendingEnvironmentRequests.Count + " ack=" + client.environmentRequestAcks);
                EtgMultiplayerPlugin ackFirst = new EtgMultiplayerPlugin { IsClient = true };
                ackFirst.pendingEnvironmentRequests[7] = new ClientEnvironmentRequest { id = 11, txn = 7 };
                ackFirst.HandleEnvironmentAck(host.lastDirect);
                ackFirst.HandleEnvironmentState(host.lastBroadcast);
                Observe("R2-01-ack-before-state-kind-" + kind,
                    ackFirst.pendingEnvironmentRequests.Count == 0 && ackFirst.environmentRequestAcks == 1
                        && ackFirst.replayCalls == 1, "replayCalls=" + ackFirst.replayCalls);
                host.ReplyEnvironmentTerminalState(11, 9, new PeerHandle { IsValid = true });
                client.HandleEnvironmentState(host.lastBroadcast);
                Observe("R2-01-resend-preserves-revision-kind-" + kind,
                    BitConverter.ToUInt32(host.lastBroadcast, 12) == 1 && client.replayCalls == 1,
                    "wireRevision=" + BitConverter.ToUInt32(host.lastBroadcast, 12));
                EtgMultiplayerPlugin missedFirst = new EtgMultiplayerPlugin { IsClient = true };
                missedFirst.HandleEnvironmentState(host.lastBroadcast);
                Observe("R2-01-lost-first-state-recovers-kind-" + kind,
                    missedFirst.replayCalls == 1 && missedFirst.environmentStates[11].destroyed,
                    "replayCalls=" + missedFirst.replayCalls);
            }
            EtgMultiplayerPlugin control = new EtgMultiplayerPlugin();
            control.environmentStates[12] = new EnvironmentState
                { id = 12, kind = EnvironmentMinor, revision = 1, destroyed = true };
            control.ReplyEnvironmentTerminalState(12, 8, new PeerHandle { IsValid = true });
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin { IsClient = true };
            receiver.HandleEnvironmentState(control.lastBroadcast);
            Observe("CONTROL-positive-revision-applies", receiver.replayCalls == 1,
                "replayCalls=" + receiver.replayCalls);
        }

        private static void DeliverCompanion(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin receiver)
        {
            sender.SendCompanionState();
            byte[] packet = sender.lastBroadcast;
            int key, clip, frame, angle, offset, length, next;
            byte flags, kind;
            if (!CompanionsWire.TryReadRecord(packet, CompanionsWire.StateHeader, out key, out flags,
                out kind, out clip, out frame, out angle, out offset, out length, out next))
                throw new Exception("Product sender emitted invalid record.");
            receiver.ApplyCompanionRecord(0, unchecked((uint)key), flags, kind, clip, frame, angle, packet, offset, length);
        }

        private static void CompanionWitness()
        {
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            byte[] definition = Encoding.ASCII.GetBytes("c07ef60ae32b404f99e294a6f9acba75");
            sender.companionLocalLive.Add(new LocalCompanion { key = 1, kind = CompanionKindActor,
                spawnedAt = 0, definition = definition, definitionLength = definition.Length,
                flags = CompanionsWire.FlagVisible });
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin();
            for (int i = 0; i < 10; i++)
            {
                Time.unscaledTime = i * 0.12f;
                DeliverCompanion(sender, receiver);
                receiver.TickCompanionProxies(0.12f);
            }
            Observe("R2-02-loading-keeps-identity-without-build",
                receiver.builds == 0 && receiver.companionDestroyed == 0 && receiver.companionProxies[0][1].hasDefinition,
                "builds=" + receiver.builds + " removed=" + receiver.companionDestroyed);
            // 禁止周期定义，单独证明已缓存的身份足以靠精简包恢复。
            sender.companionNextDefinitionAt = 1000f;
            receiver.anchorReady = true;
            for (int i = 0; i < 30; i++)
            {
                Time.unscaledTime = CompanionDefinitionResendSeconds + 0.2f + i * 0.12f;
                DeliverCompanion(sender, receiver);
                receiver.TickCompanionProxies(0.12f);
            }
            Observe("R2-02-compact-states-rebuild-once",
                receiver.companionProxies[0][1].go != null && receiver.resolves == 1 && receiver.builds == 1,
                "compactFrames=30 resolves=" + receiver.resolves + " builds=" + receiver.builds);
            // An explicit fresh definition is the positive control, not a proposed fix.
            sender.companionLocalLive[0].spawnedAt = Time.unscaledTime;
            DeliverCompanion(sender, receiver);
            receiver.TickCompanionProxies(0.12f);
            Observe("CONTROL-fresh-definition-recovers", receiver.companionProxies[0][1].go != null,
                "builds=" + receiver.builds);
            Time.unscaledTime += 3f;
            receiver.TickCompanionProxies(3f);
            DeliverCompanion(sender, receiver);
            receiver.TickCompanionProxies(0.12f);
            Observe("R2-02-post-timeout-compact-states-rebuild",
                receiver.companionProxies[0][1].go != null && receiver.builds == 2 && receiver.companionDestroyed == 1,
                "builds=" + receiver.builds + " destroyed=" + receiver.companionDestroyed);
            EtgMultiplayerPlugin late = new EtgMultiplayerPlugin { anchorReady = true };
            DeliverCompanion(sender, late);
            Observe("R2-02-no-definition-waits", late.builds == 0, "builds=" + late.builds);
            sender.companionNextDefinitionAt = 0f;
            DeliverCompanion(sender, late);
            Observe("R2-02-periodic-definition-recovers", late.builds == 1, "builds=" + late.builds);
            Time.unscaledTime += CompanionIdentityGraceSeconds + 1f;
            late.TickCompanionProxies(1f);
            Observe("R2-02-identity-expires", late.companionProxies.Count == 0, "slots=" + late.companionProxies.Count);
        }

        private static void CompanionLifecycleRegression()
        {
            Time.unscaledTime = 100f;
            byte[] definition = Encoding.ASCII.GetBytes("c07ef60ae32b404f99e294a6f9acba75");
            EtgMultiplayerPlugin[] nodes = new EtgMultiplayerPlugin[4];
            for (byte slot = 0; slot < nodes.Length; slot++)
            {
                nodes[slot] = new EtgMultiplayerPlugin { mySlot = slot, IsClient = slot != 0,
                    hosting = slot == 0, anchorReady = true, localReady = true };
                nodes[slot].companionLocalLive.Add(new LocalCompanion { key = 1, kind = CompanionKindActor,
                    spawnedAt = Time.unscaledTime, definition = definition, definitionLength = definition.Length,
                    flags = CompanionsWire.FlagVisible });
            }
            for (int round = 0; round < 30; round++)
            {
                Time.unscaledTime += 0.12f;
                foreach (EtgMultiplayerPlugin sender in nodes)
                {
                    sender.SendCompanionState();
                    byte[] packet = sender.IsClient ? sender.lastDirect : sender.lastBroadcast;
                    foreach (EtgMultiplayerPlugin receiver in nodes) receiver.HandleCompanionState(packet);
                }
                foreach (EtgMultiplayerPlugin receiver in nodes) receiver.TickCompanionProxies(0.12f);
            }
            bool isolated = true;
            foreach (EtgMultiplayerPlugin node in nodes)
                isolated &= node.builds == 3 && node.companionProxiesLive == 3
                    && node.companionProxies.Count == 3 && !node.companionProxies.ContainsKey(node.mySlot);
            Observe("R2-02-four-slot-wire-isolation", isolated, "nodes=4 remoteProxiesPerNode=3 rounds=30 realNetwork=false");

            nodes[1].companionRemovedKeys.Add(1);
            nodes[1].SendCompanionEnds();
            foreach (EtgMultiplayerPlugin node in nodes) node.HandleCompanionEnds(nodes[1].lastDirect);
            Observe("R2-02-explicit-ends-removes-only-owner", !nodes[0].companionProxies.ContainsKey(1)
                && nodes[0].companionProxies.ContainsKey(2) && nodes[0].companionDestroyed == 1,
                "remainingSlots=" + nodes[0].companionProxies.Count);
            nodes[0].HandleCompanionEnds(nodes[1].lastDirect);
            Observe("R2-02-duplicate-ends-no-double-destroy", nodes[0].companionDestroyed == 1,
                "destroyed=" + nodes[0].companionDestroyed);

            nodes[0].hostFloorCounter = 1;
            nodes[0].TickCompanions(0.12f);
            Observe("R2-02-floor-tick-clears-identities-and-local-keys", nodes[0].companionProxies.Count == 0
                && nodes[0].companionLocalLive.Count == 0 && nodes[0].companionFloor == 1
                && nodes[0].companionDestroyed == 3, "destroyed=" + nodes[0].companionDestroyed);
            nodes[2].sessionStarted = false;
            nodes[2].TickCompanions(0.12f);
            Observe("R2-02-session-tick-clears-identities-and-local-keys", nodes[2].companionProxies.Count == 0
                && nodes[2].companionLocalLive.Count == 0, "slots=" + nodes[2].companionProxies.Count);

            EtgMultiplayerPlugin bounded = new EtgMultiplayerPlugin();
            for (uint key = 1; key <= 200; key++)
            {
                Time.unscaledTime += 0.01f;
                bounded.ApplyCompanionRecord(1, key, CompanionsWire.FlagDefinition, CompanionKindActor,
                    0, 0, 0, definition, 0, definition.Length);
            }
            Observe("R2-02-loading-identity-capacity", bounded.companionProxies[1].Count == CompanionIdentityCapacity
                && bounded.companionProxies[1].ContainsKey(200) && !bounded.companionProxies[1].ContainsKey(1)
                && bounded.builds == 0 && bounded.companionDestroyed == 0,
                "records=" + bounded.companionProxies[1].Count + " builds=" + bounded.builds);
            bounded.ClearCompanionProxies("test ends");
            Observe("R2-02-empty-identities-not-counted-as-destroyed", bounded.companionDestroyed == 0
                && bounded.companionProxies.Count == 0, "destroyed=" + bounded.companionDestroyed);

            EtgMultiplayerPlugin retry = new EtgMultiplayerPlugin { anchorReady = true, prefabReady = false };
            for (int i = 0; i < 10; i++)
            {
                Time.unscaledTime = 200f + i * 0.05f;
                retry.ApplyCompanionRecord(1, 1, CompanionsWire.FlagDefinition, CompanionKindActor,
                    0, 0, 0, definition, 0, definition.Length);
            }
            Observe("R2-02-prefab-failure-retry-paced", retry.resolves == 1 && retry.builds == 0,
                "packets=10 resolves=" + retry.resolves);
            Time.unscaledTime = 202f;
            retry.prefabReady = true;
            retry.ApplyCompanionRecord(1, 1, CompanionsWire.FlagVisible, CompanionKindActor,
                0, 0, 0, definition, 0, 0);
            Observe("R2-02-prefab-recovers-from-compact-state", retry.builds == 1 && retry.resolves == 2,
                "builds=" + retry.builds);
            byte[] orbital = BitConverter.GetBytes(120);
            retry.ApplyCompanionRecord(1, 1, CompanionsWire.FlagDefinition, CompanionKindOrbital,
                0, 0, 0, orbital, 0, 4);
            Observe("R2-02-kind-change-keeps-map-entry", retry.companionProxies[1][1].kind == CompanionKindOrbital
                && retry.companionProxies[1][1].itemId == 120 && retry.companionProxies[1][1].go != null
                && retry.builds == 2 && retry.companionDestroyed == 1, "builds=" + retry.builds);
        }

        private static void QueuedEnvironmentWitness()
        {
            Time.unscaledTime = 10f;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.environmentStates[42] = new EnvironmentState
                { id = 42, kind = EnvironmentMinor, revision = 1, destroyed = true };
            host.PublishEnvironmentState(host.environmentStates[42], EnvironmentBroken);
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            client.pendingEnvironmentRequests[1] = new ClientEnvironmentRequest { id = 42, txn = 1 };
            client.pendingEnvironmentSends.Add(client.BuildEnvironmentRequestPacket(42, EnvironmentMinor,
                100000f, Vector2.zero, 2));
            client.HandleEnvironmentState(host.lastBroadcast);
            Observe("CONTROL-terminal-clears-sent-request", client.pendingEnvironmentRequests.Count == 0,
                "pendingSent=" + client.pendingEnvironmentRequests.Count);
            Observe("R2-04-terminal-clears-queued-request", client.pendingEnvironmentSends.Count == 0,
                "pendingUnsent=" + client.pendingEnvironmentSends.Count);
            // 即使旧动作再次出现在出队口，也不能送出或消耗令牌。
            client.pendingEnvironmentSends.Add(client.BuildEnvironmentRequestPacket(42, EnvironmentMinor,
                100000f, Vector2.zero, 2));
            client.environmentSendTokens = 1f;
            client.TickEnvironmentSends();
            Observe("R2-04-dequeue-rechecks-terminal",
                client.pendingEnvironmentRequests.Count == 0 && client.lastDirect == null && client.environmentSendTokens >= 1f,
                "pendingSent=" + client.pendingEnvironmentRequests.Count);
            client.pendingEnvironmentRequests[2] = new ClientEnvironmentRequest { id = 42, txn = 2 };
            client.HandleEnvironmentState(host.lastBroadcast);
            Observe("R2-04-duplicate-terminal-clears-without-replay",
                client.pendingEnvironmentRequests.Count == 0 && client.replayCalls == 1,
                "pendingSent=" + client.pendingEnvironmentRequests.Count + " nativeReplays=" + client.replayCalls);
            client.DispatchEnvironmentRequest(client.BuildEnvironmentRequestPacket(42, EnvironmentMinor,
                1f, Vector2.zero, 3), 42, 3);
            Observe("R2-04-new-terminal-request-suppressed", client.lastDirect == null,
                "pendingSent=" + client.pendingEnvironmentRequests.Count);
            client.environmentSendTokens = 5f;
            for (uint txn = 4; txn <= 5; txn++)
                client.DispatchEnvironmentRequest(client.BuildEnvironmentRequestPacket(43, EnvironmentMajor,
                    1f, Vector2.zero, txn), 43, txn);
            Observe("R2-04-live-major-multiple-hits", client.pendingEnvironmentRequests.Count == 2,
                "pendingSent=" + client.pendingEnvironmentRequests.Count);
            client.HandleEnvironmentState(host.lastBroadcast);
            Observe("R2-04-other-id-not-cleared", client.pendingEnvironmentRequests.Count == 2,
                "pendingSent=" + client.pendingEnvironmentRequests.Count);
            byte[] wrongKind = (byte[])host.lastBroadcast.Clone();
            wrongKind[25] = EnvironmentMajor;
            client.pendingEnvironmentRequests[6] = new ClientEnvironmentRequest { id = 42, txn = 6 };
            client.HandleEnvironmentState(wrongKind);
            Observe("R2-04-wrong-kind-does-not-confirm", client.pendingEnvironmentRequests.ContainsKey(6), "txn=6");
            byte[] zeroRevision = (byte[])host.lastBroadcast.Clone();
            Array.Clear(zeroRevision, 12, 4);
            client.HandleEnvironmentState(zeroRevision);
            Observe("R2-04-zero-revision-does-not-confirm", client.pendingEnvironmentRequests.ContainsKey(6), "txn=6");
        }

        private static void RejectEnvironmentAdmission(string name, byte[] packet)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Peer peer = new Peer();
            host.HandleEnvironmentRequest(packet, peer);
            Observe(name, host.pendingHostEnvironmentCount == 0 && peer.environmentLedger.Count == 0
                && host.lastDirect == null, "queued=" + host.pendingHostEnvironmentCount
                + " ledger=" + peer.environmentLedger.Count);
        }

        private static void EnvironmentAdmissionRegression()
        {
            Time.unscaledTime = 100f;
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hostFloorCounter = 2 };
            Peer peer = new Peer();
            byte[] trap = sender.BuildEnvironmentTrapRequestPacket(71, new Vector2(2, 3), 1);
            host.HandleEnvironmentRequest(trap, peer);
            Observe("TRAP-zero-damage-admitted", host.pendingHostEnvironmentCount == 1
                && peer.environmentLedger.Count == 1 && peer.environmentInFlight == 1,
                "queued=" + host.pendingHostEnvironmentCount + " damage=" + BitConverter.ToSingle(trap, 28));
            if (host.pendingHostEnvironmentCount > 0)
            {
                PendingEnvironmentRequest pending = host.pendingHostEnvironmentRequests[0].requests.Peek();
                Observe("TRAP-admission-preserves-generation", pending.floor == 2 && pending.epoch == 3
                    && pending.connectionGeneration == 7 && pending.slot == 1 && pending.txn == 1,
                    "floor=" + pending.floor + " generation=" + pending.connectionGeneration);
            }
            host.HandleEnvironmentRequest(trap, peer);
            Observe("TRAP-duplicate-does-not-queue-twice", host.pendingHostEnvironmentCount == 1
                && host.environmentRequestDuplicates == 1 && host.lastDirect != null
                && host.lastDirect[6] == EnvironmentAckApplied, "queued=" + host.pendingHostEnvironmentCount);
            host.HandleEnvironmentRequest(sender.BuildEnvironmentTrapRequestPacket(71, new Vector2(2, 3), 2), peer);
            Observe("TRAP-next-transaction-admitted", host.pendingHostEnvironmentCount == 2
                && peer.environmentLedger.Count == 2, "queued=" + host.pendingHostEnvironmentCount);

            byte[] invalid = (byte[])trap.Clone();
            invalid[25] = EnvironmentMajor;
            RejectEnvironmentAdmission("TRAP-wrong-kind-rejected", invalid);
            invalid = (byte[])trap.Clone();
            Array.Copy(BitConverter.GetBytes(float.NaN), 0, invalid, 16, 4);
            RejectEnvironmentAdmission("TRAP-nonfinite-position-rejected", invalid);
            invalid = (byte[])trap.Clone();
            Array.Clear(invalid, 12, 4);
            RejectEnvironmentAdmission("TRAP-zero-transaction-rejected", invalid);
            invalid = (byte[])trap.Clone();
            invalid[24] = 255;
            RejectEnvironmentAdmission("ENV-unknown-action-rejected", invalid);
            foreach (float damage in new float[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                RejectEnvironmentAdmission("DAMAGE-invalid-amount-" + damage,
                    sender.BuildEnvironmentRequestPacket(72, EnvironmentMajor, damage, Vector2.zero, 3));

            host.HandleEnvironmentRequest(sender.BuildEnvironmentRequestPacket(72, EnvironmentMajor, 1f, Vector2.zero, 3), peer);
            host.HandleEnvironmentRequest(sender.BuildEnvironmentRequestPacket(72, EnvironmentMajor, 1f, Vector2.zero, 4), peer);
            Observe("DAMAGE-live-major-two-transactions-admitted", host.pendingHostEnvironmentCount == 4,
                "queued=" + host.pendingHostEnvironmentCount);
            host.HandleEnvironmentRequest(sender.BuildEnvironmentFlipRequestPacket(73, 0, Vector2.zero, 5), peer);
            Observe("FLIP-zero-damage-still-admitted", host.pendingHostEnvironmentCount == 5,
                "queued=" + host.pendingHostEnvironmentCount);
            RejectEnvironmentAdmission("FLIP-invalid-direction-rejected",
                sender.BuildEnvironmentFlipRequestPacket(73, 4, Vector2.zero, 6));
        }

        private static void CardWitness()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.runStats[0] = new PlayerRunStats();
            host.runStats[1] = new PlayerRunStats { cardItemsText = "3,4,5" };
            host.RefreshCardData();
            int first = host.cardRefreshDiag.Length;
            for (int i = 1; i < 10000; i++) host.RefreshCardData();
            int entries = host.cardRefreshDiag.ToString().Split(' ').Length;
            Observe("R2-03-unchanged-cards-bounded-summary",
                entries == 2 && host.statsCardRefreshUpdates == 1 && host.cardRefreshDiag.Length == first
                    && host.cardRefreshDiag.ToString().Contains("1:3/report/cache"),
                "refreshes=10000 slots=2 entries=" + entries + " firstChars=" + first
                + " finalChars=" + host.cardRefreshDiag.Length + " updates=" + host.statsCardRefreshUpdates);
            Observe("CONTROL-remote-inventory-not-erased", host.runStats[1].cardItemsText == "3,4,5",
                "remoteItems=" + host.runStats[1].cardItemsText);
        }

        private static void QuitCleanupRegression()
        {
            GameManager.Current = new GameManager();
            GameManager.instanceReads = 0;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            DungeonDoorController door = new DungeonDoorController();
            plugin.bossAssemblies[1] = new BossAssembly { door = door, room = new RoomHandler() };
            plugin.ClearBossAssemblies();
            Observe("QUIT-live-unload-restores-door", door.unseals == 1 && plugin.bossAssemblies.Count == 0,
                "unseals=" + door.unseals);
            plugin.bossAssemblies[2] = new BossAssembly { door = door, room = new RoomHandler() };
            plugin.OnApplicationQuit();
            int reads = GameManager.instanceReads;
            plugin.ClearBossAssemblies();
            Observe("QUIT-no-native-work-after-quit", door.unseals == 1 && GameManager.instanceReads == reads
                && plugin.bossAssemblies.Count == 0 && plugin.localBossBoardingKey == 0,
                "unseals=" + door.unseals + " instanceReadsDelta=" + (GameManager.instanceReads - reads));
            plugin.ClearBossAssemblies();
            Observe("QUIT-idempotent", door.unseals == 1 && GameManager.instanceReads == reads, "repeat=1");
        }

        private bool applicationQuitting;
        private readonly Dictionary<int, BossAssembly> bossAssemblies = new Dictionary<int, BossAssembly>();
        private uint bossAssemblySequence, nextBossBoardingToken;
        private float bossAssemblyTimer;
        private int localBossBoardingKey;

        public static int Main()
        {
            QuitCleanupRegression();
            EnvironmentWitness();
            CompanionWitness();
            CompanionLifecycleRegression();
            QueuedEnvironmentWitness();
            EnvironmentAdmissionRegression();
            CardWitness();
            Console.WriteLine("AUDIT checks=" + checks + " mismatches=" + failures
                + " realSteam=false realUnity=false productFixed=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
