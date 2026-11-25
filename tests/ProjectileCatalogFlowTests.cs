using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3 { public float x, y, z; }
    public class Transform { public Vector3 position; }
}
public class HealthHaver { public bool IsDead; }
public class AIActor
{
    public string guid;
    public Transform transform = new Transform();
    public HealthHaver healthHaver = new HealthHaver();
}
public class AIActorDummy : AIActor { }

namespace EtgMultiplayer
{
    public enum SendResult { Sent, Dropped, Failed, BufferConsumed, WouldBlock, NotConnected, InvalidPacket }

    public sealed class FrameWorkGovernor
    {
        public const int PhaseBusiness = 1, WorkClassBulk = 2, WorkClassControl = 3;
        public bool allowBulk = true;
        public double WorkEstimateMs(int kind) { return 0; }
        public void Enter(int phase, double now) { }
        public void Exit(double now) { }
        public bool TryReserveWork(int kind, double estimate, double now) { return kind != WorkClassBulk || allowBulk; }
        public bool TryReserveWorkFor(int kind, int stream, double estimate, double now) { return allowBulk; }
        public void SettleWork(int kind, double estimate, double elapsed) { }
        public void NoteWorkDeferred(int kind) { }
        public void NoteStreamWaiting(int kind, int stream, double now) { }
        public void NoteStreamDeferred(int kind, int stream, double now) { }
        public void ClearStreamWaiting(int kind, int stream) { }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255, MsgEnemySpawn = 0x13;
        private bool hosting, sessionStarted = true;
        private int hostFloorCounter = 1, myFloor = 1;
        private struct PeerHandle { public int id; }
        private sealed class Peer { public PeerHandle handle; public int assignedSlot; }
        private sealed class EnemyState
        {
            public string guid;
            public AIActor actor;
            public Vector3 net, publishedPosition;
            public int floor;
            public uint sampleSeq;
            public bool hasPublishedPosition;
        }
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, string> deadGuids = new Dictionary<int, string>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly Dictionary<string, AIActor> enemyTemplateCache = new Dictionary<string, AIActor>();
        private readonly Dictionary<string, AIActor> assets;
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly Queue<SendResult> catalogSendResults = new Queue<SendResult>();
        private readonly List<byte[]> catalogAttempts = new List<byte[]>();
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private long terminalDescriptorReplies, terminalReserveRefusals, terminalDescriptorRejects, terminalDescriptorsReceived;
        private static int cases, failures;

        private EtgMultiplayerPlugin(bool host, Dictionary<string, AIActor> resources)
        {
            hosting = host;
            assets = resources;
        }

        private static string EnemyResourceIdentity(AIActor actor) { return actor.guid; }
        private static bool TryRetireCompanionEnemy(int id, EnemyState state) { return false; }
        private string DeadEnemyGuid(int id) { string guid; return deadGuids.TryGetValue(id, out guid) ? guid : null; }
        private void RememberDeadEnemyGuid(int id, string guid) { deadGuids[id] = guid; }
        private AIActor ResolveEnemyResourcePrefab(string guid) { AIActor prefab; return assets.TryGetValue(guid, out prefab) ? prefab : null; }
        private static double ProfileSeconds(long ticks) { return (double)ticks / Stopwatch.Frequency; }
        private void SendWorldPacket(byte[] packet, PeerHandle destination) { TrySendWorldPacketToPeer(packet, destination); }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle destination)
        {
            catalogAttempts.Add(packet);
            SendResult result = catalogSendResults.Count == 0 ? SendResult.Sent : catalogSendResults.Dequeue();
            if (result == SendResult.Sent || result == SendResult.BufferConsumed) sent.Add(packet);
            return result;
        }
        private void BroadcastWorldPacket(byte[] packet)
        {
            if (packet == null) throw new NullReferenceException("BroadcastWorldPacket received null");
            sent.Add(packet);
        }
        private static byte[] BuildEnemyRemovalPacket(List<int> gone, int start, int count,
            ICollection<int> bossDeathIds, ICollection<int> displacerImageIds = null)
        {
            return new byte[] { 0, 0, 0, 0, 0x11 };
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Run(string name, Action body)
        {
            cases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }

        private static Dictionary<string, AIActor> Resources(params string[] guids)
        {
            Dictionary<string, AIActor> result = new Dictionary<string, AIActor>();
            foreach (string guid in guids) result.Add(guid, new AIActor { guid = guid });
            return result;
        }

        private void DefineThenRetire(int owner, string guid)
        {
            EnemyState state = new EnemyState { guid = guid, actor = assets[guid], floor = hostFloorCounter };
            BuildEnemyDefinition(owner, state);
            RememberDeadEnemyGuid(owner, guid);
        }

        private void RequestTerminal(params int[] owners)
        {
            byte[] request = new byte[8 + owners.Length * 2];
            request[6] = (byte)owners.Length;
            for (int index = 0; index < owners.Length; index++)
                Array.Copy(BitConverter.GetBytes((ushort)owners[index]), 0, request, 8 + index * 2, 2);
            HandleEnemyRequest(request, new PeerHandle { id = 1 });
        }

        private void Receive(IEnumerable<byte[]> packets)
        {
            foreach (byte[] packet in packets)
            {
                if (packet[4] == ProjectileDescriptorCatalog.MsgTemplateCatalog) HandleTemplateCatalogChunk(packet);
                else if (packet[4] == ProjectileDescriptorWire.MsgEnemyTerminalDefinition) HandleEnemyTerminalDefinition(packet);
            }
        }

        private void RequireResource(int owner, string guid)
        {
            Require(DeadEnemyGuid(owner) == guid, "terminal owner resolved to the wrong GUID");
            Require(ReferenceEquals(ResolveEnemyTemplate(owner), assets[guid]), "native template resolver selected the wrong resource");
            Require(enemyStates.Count == 0, "terminal lookup created a live enemy");
        }

        public static int Main()
        {
            string first = new string('a', 32), last = new string('b', 32);
            Run("reverse-discovery-terminal-resource", delegate {
                Dictionary<string, AIActor> resources = Resources(first, last);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, resources);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false, resources);
                host.DefineThenRetire(10, last);
                host.DefineThenRetire(11, first);
                host.RequestTerminal(10, 11);
                client.Receive(host.sent);
                client.RequireResource(10, last);
                client.RequireResource(11, first);
            });
            Run("terminal-first-resource-is-published", delegate {
                Dictionary<string, AIActor> resources = Resources(first);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, resources);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false, resources);
                host.RememberDeadEnemyGuid(10, first);
                host.RequestTerminal(10);
                Require(host.sent[0][4] == ProjectileDescriptorCatalog.MsgTemplateCatalog,
                    "new terminal resource did not publish its catalog before the control answer");
                client.Receive(host.sent);
                client.RequireResource(10, first);
            });
            Run("zero-owner-terminal-resource", delegate {
                Dictionary<string, AIActor> resources = Resources(first);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, resources);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false, resources);
                host.RememberDeadEnemyGuid(0, first);
                host.RequestTerminal(0);
                client.Receive(host.sent);
                client.RequireResource(0, first);
            });
            Run("terminal-adds-earlier-resource", delegate {
                Dictionary<string, AIActor> resources = Resources(first, last);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, resources);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false, resources);
                host.DefineThenRetire(10, last);
                client.Receive(host.sent);
                host.sent.Clear();
                host.RememberDeadEnemyGuid(11, first);
                host.RequestTerminal(11, 10);
                client.Receive(host.sent);
                client.RequireResource(11, first);
                client.RequireResource(10, last);
            });
            Run("duplicate-resource-does-not-republish", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, Resources(first));
                host.DefineThenRetire(10, first);
                host.sent.Clear();
                host.DefineThenRetire(11, first);
                Require(host.sent.Count == 0 && host.descriptorCatalog.Count == 1, "existing resource was republished");
                host.RequestTerminal(10, 11);
                Require(!host.sent.Exists(delegate(byte[] packet) { return packet[4] == ProjectileDescriptorCatalog.MsgTemplateCatalog; }),
                    "known terminal resource was republished");
            });
            Run("multichunk-reordering-keeps-resource-ids", delegate {
                Dictionary<string, AIActor> resources = new Dictionary<string, AIActor>();
                for (int index = 1; index <= 33; index++) resources.Add(index.ToString("x32"), new AIActor { guid = index.ToString("x32") });
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, resources);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false, resources);
                for (int index = 33; index >= 1; index--)
                {
                    host.sent.Clear();
                    host.DefineThenRetire(index, index.ToString("x32"));
                }
                Require(host.sent.Count == 3, "33 resources did not produce three catalog chunks");
                for (int index = host.sent.Count - 1; index >= 0; index--)
                {
                    client.HandleTemplateCatalogChunk(host.sent[index]);
                    if (index == host.sent.Count - 1) client.HandleTemplateCatalogChunk(host.sent[index]);
                }
                Require(client.catalogInstalls == 1, "out-of-order duplicate fragments did not install once");
                host.sent.Clear();
                host.RequestTerminal(1, 16, 17, 33);
                client.Receive(host.sent);
                foreach (int owner in new int[] { 1, 16, 17, 33 }) client.RequireResource(owner, owner.ToString("x32"));
            });
            Run("old-catalog-terminal-retries-with-current-id", delegate {
                Dictionary<string, AIActor> resources = Resources(first, last);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, resources);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false, resources);
                host.DefineThenRetire(10, last);
                client.Receive(host.sent);
                host.sent.Clear();
                host.RequestTerminal(10);
                byte[] delayed = host.sent.Find(delegate(byte[] packet) { return packet[4] == ProjectileDescriptorWire.MsgEnemyTerminalDefinition; });
                host.sent.Clear();
                host.DefineThenRetire(11, first);
                client.Receive(host.sent);
                client.HandleEnemyTerminalDefinition(delayed);
                Require(client.DeadEnemyGuid(10) == null && client.missingEnemyIds.Contains(10), "old catalog ID was accepted under the new table");
                host.sent.Clear();
                host.RequestTerminal(10);
                client.Receive(host.sent);
                client.RequireResource(10, last);
            });
            Run("deferred-catalog-keeps-terminal-retry", delegate {
                Dictionary<string, AIActor> resources = Resources(first);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, resources);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false, resources);
                host.workGovernor.allowBulk = false;
                host.RememberDeadEnemyGuid(10, first);
                host.RequestTerminal(10);
                client.Receive(host.sent);
                Require(client.DeadEnemyGuid(10) == null && client.missingEnemyIds.Contains(10), "uninstalled terminal created a resource mapping");
                host.sent.Clear();
                host.workGovernor.allowBulk = true;
                host.ServiceCatalogBroadcast();
                host.RequestTerminal(10);
                client.Receive(host.sent);
                client.RequireResource(10, first);
            });
            Run("new-catalog-restarts-directed-transfer", delegate {
                Dictionary<string, AIActor> resources = new Dictionary<string, AIActor>();
                for (int index = 1; index <= 18; index++) resources.Add(index.ToString("x32"), new AIActor { guid = index.ToString("x32") });
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, resources);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false, resources);
                for (int index = 1; index <= 17; index++) host.DefineThenRetire(index, index.ToString("x32"));
                host.sent.Clear();
                host.workGovernor.allowBulk = false;
                Peer peer = new Peer { handle = new PeerHandle { id = 1 }, assignedSlot = 1 };
                byte[] request = ProjectileDescriptorCatalog.BuildCatalogRequest(Magic, ProtocolRevision, 1, 0);
                host.HandleTemplateCatalogRequest(request, peer);
                Require(host.sent.Count == 1 && host.sent[0][8] == 0 && host.catalogSendCursor[peer.handle] == 16,
                    "initial directed transfer did not defer after part zero");
                host.sent.Clear();
                host.DefineThenRetire(18, 18.ToString("x32"));
                host.HandleTemplateCatalogRequest(request, peer);
                Require(host.sent.Count == 1 && host.sent[0][8] == 0,
                    "new catalog resumed at the obsolete peer cursor");
                client.Receive(host.sent);
                host.sent.Clear();
                host.HandleTemplateCatalogRequest(request, peer);
                client.Receive(host.sent);
                Require(client.catalogInstalls == 1 && client.descriptorCatalog.Count == 18,
                    "restarted transfer did not install the complete new catalog");
            });
            Run("catalog-capacity-retains-existing-id", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, Resources());
                for (int index = 0; index < ProjectileDescriptorCatalog.MaxCatalogEntries; index++)
                    host.descriptorCatalog.Add(new ProjectileDescriptorWire2 { guid = index.ToString("x32") });
                Require(host.CatalogIdFor(7.ToString("x32"), 0, 0, 0, 0) == 8, "full table lost existing ID");
                Require(host.CatalogIdFor(new string('f', 32), 0, 0, 0, 0) == 0, "catalog capacity was bypassed");
                Require(host.sent.Count == 0, "rejected addition published a table");
            });
            Run("overlong-guid-rejected-at-catalog-source", delegate {
                string maxGuid = new string('a', ProjectileDescriptorCatalog.MaxGuidLength);
                string overlongGuid = new string('x', ProjectileDescriptorCatalog.MaxGuidLength + 1);
                Dictionary<string, AIActor> resources = Resources(maxGuid, overlongGuid);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, resources);
                Require(host.CatalogIdFor(maxGuid, 0, 0, 0, 0) == 1u, "max-length GUID was rejected");
                Require(host.descriptorCatalog.Count == 1 && host.sent.Count == 1, "max-length GUID did not publish");
                host.sent.Clear();
                Require(host.CatalogIdFor(overlongGuid, 0, 0, 0, 0) == 0u, "overlong GUID entered catalog");
                Require(host.descriptorCatalog.Count == 1 && host.sent.Count == 0, "overlong GUID mutated or published catalog");
                host.DefineThenRetire(42, overlongGuid);
                Require(host.descriptorCatalog.Count == 1 && host.sent.Count == 0, "BuildEnemyDefinition entered overlong GUID into catalog");
                host.RequestTerminal(42);
                Require(host.descriptorCatalog.Count == 1 && host.sent.Count == 1 && host.sent[0][4] == 0x11,
                    "overlong dead GUID did not skip terminal descriptor safely");
            });
            Run("null-catalog-chunk-advances-cursor", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, Resources());
                host.descriptorCatalog.Add(new ProjectileDescriptorWire2 { guid = new string('z', ProjectileDescriptorCatalog.MaxGuidLength + 1) });
                for (int index = 1; index <= ProjectileDescriptorCatalog.MaxEntriesPerChunk; index++)
                    host.descriptorCatalog.Add(new ProjectileDescriptorWire2 { guid = index.ToString("x32") });
                host.PublishDescriptorCatalog();
                Require(!host.catalogBroadcastPending && host.catalogBroadcastCursor == 0,
                    "null catalog chunk left broadcast stuck");
                Require(host.catalogBroadcastChunks == 1 && host.sent.Count == 1,
                    "valid chunk after null chunk was not broadcast");
                host.descriptorCatalog.Clear();
                host.descriptorCatalog.Add(new ProjectileDescriptorWire2 { guid = first });
                host.sent.Clear();
                host.catalogBroadcastPending = true;
                host.catalogBroadcastCursor = -1;
                host.ServiceCatalogBroadcast();
                Require(!host.catalogBroadcastPending && host.catalogBroadcastCursor == 0 && host.sent.Count == 0,
                    "out-of-range cursor did not advance past null chunk");
                System.Reflection.FieldInfo skippedField = typeof(EtgMultiplayerPlugin).GetField(
                    "catalogBroadcastSkipped",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Require(skippedField != null && (long)skippedField.GetValue(host) == 2L,
                    "null catalog chunks were not counted");
            });
            foreach (SendResult refused in new SendResult[] { SendResult.WouldBlock, SendResult.NotConnected,
                SendResult.Dropped, SendResult.Failed, SendResult.InvalidPacket })
            {
                foreach (int refusedPart in new int[] { 0, 1, 2 })
                {
                    Run("directed-catalog-" + refused + "-part-" + refusedPart, delegate {
                        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, Resources());
                        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(false, Resources());
                        for (int index = 1; index <= 33; index++)
                            host.descriptorCatalog.Add(new ProjectileDescriptorWire2 { guid = index.ToString("x32") });
                        host.descriptorCatalogFingerprint = ProjectileDescriptorCatalog.Fingerprint(host.descriptorCatalog);
                        Peer peer = new Peer { handle = new PeerHandle { id = 1 }, assignedSlot = 1 };
                        byte[] request = ProjectileDescriptorCatalog.BuildCatalogRequest(Magic, ProtocolRevision, 1, 0);
                        for (int part = 0; part < refusedPart; part++) host.catalogSendResults.Enqueue(SendResult.Sent);
                        host.catalogSendResults.Enqueue(refused);
                        host.HandleTemplateCatalogRequest(request, peer);
                        Require(host.catalogSendCursor.ContainsKey(peer.handle)
                            && host.catalogSendCursor[peer.handle] == refusedPart * ProjectileDescriptorCatalog.MaxEntriesPerChunk,
                            "refused chunk advanced the cursor");
                        Require(host.catalogAttempts.Count == refusedPart + 1, "sender continued after a refused chunk");
                        Require(host.catalogChunksSent == refusedPart && host.catalogStreamsCompleted == 0,
                            "refused chunk was counted as sent or complete");
                        client.Receive(host.sent);
                        Require(client.catalogInstalls == 0, "partial catalog was installed");
                        host.sent.Clear();
                        host.catalogAttempts.Clear();
                        host.catalogSendResults.Enqueue(SendResult.BufferConsumed);
                        host.HandleTemplateCatalogRequest(request, peer);
                        Require(host.catalogAttempts[0][8] == refusedPart, "retry did not resume the refused part");
                        Require(!host.catalogSendCursor.ContainsKey(peer.handle) && host.catalogChunksSent == 3
                            && host.catalogStreamsCompleted == 1, "successful retry did not finish exactly once");
                        client.Receive(host.sent);
                        Require(client.catalogInstalls == 1 && client.descriptorCatalog.Count == 33,
                            "retry did not install the complete catalog");
                    });
                }
            }
            Run("directed-catalog-peer-cursors-independent", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(true, Resources(first));
                host.descriptorCatalog.Add(new ProjectileDescriptorWire2 { guid = first });
                host.descriptorCatalogFingerprint = ProjectileDescriptorCatalog.Fingerprint(host.descriptorCatalog);
                Peer blocked = new Peer { handle = new PeerHandle { id = 1 }, assignedSlot = 1 };
                Peer ready = new Peer { handle = new PeerHandle { id = 2 }, assignedSlot = 2 };
                byte[] request = ProjectileDescriptorCatalog.BuildCatalogRequest(Magic, ProtocolRevision, 1, 0);
                host.catalogSendResults.Enqueue(SendResult.WouldBlock);
                host.HandleTemplateCatalogRequest(request, blocked);
                host.HandleTemplateCatalogRequest(request, ready);
                Require(host.catalogSendCursor.ContainsKey(blocked.handle) && host.catalogSendCursor[blocked.handle] == 0,
                    "another peer's success retired the blocked cursor");
                Require(!host.catalogSendCursor.ContainsKey(ready.handle) && host.catalogStreamsCompleted == 1,
                    "blocked peer stopped the ready peer");
                host.HandleTemplateCatalogRequest(request, blocked);
                Require(host.catalogSendCursor.Count == 0 && host.catalogStreamsCompleted == 2,
                    "blocked peer could not resume independently");
            });
            Console.WriteLine("PROJECTILE-CATALOG cases=" + cases + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
