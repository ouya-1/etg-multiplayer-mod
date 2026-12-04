using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal static class Time { public static float unscaledTime; }
    internal static class WireProtocol { internal const uint Magic = 0x4554474d; internal const byte Revision = 255; }
    internal struct Vector2 { }
    internal struct Vector3
    {
        internal readonly float X;
        internal Vector3(float x, float y, float z) { X = x; }
        internal static readonly Vector3 zero;
    }
    internal struct PeerHandle { internal int Id; }
    internal sealed class Projectile { }
    internal sealed class GameActor { }
    internal sealed class ProjectileReflectionRequest { internal uint ExpectedLease; }
    internal sealed class ProjectileReflectionLeaseLookup { }
    internal sealed class ProjectileReflectionGrant { }
    internal sealed class ProjectileReflectionEndpoint { internal void Close() { } }
    internal sealed class ProjectileReflectionMessage { internal ProjectileReflectionRequest Request; }
    internal class ProjectileReflectionDeliveryRoute
    {
        internal uint Local, Remote, Floor;
        internal bool Contains(uint floor) { return floor == Floor; }
    }
    internal sealed class ProjectileReflectionDeliveryChannel
    {
        internal const float RetrySeconds = 0.25f;
        internal ProjectileReflectionDeliveryRoute Route;
    }
    internal static class ProjectileWire
    {
        internal static void WriteUInt32(byte[] packet, int offset, uint value) { BitConverter.GetBytes(value).CopyTo(packet, offset); }
    }
    internal static class HeartDispenser { internal static int CurrentHalfHeartsStored; internal static bool DispenserOnFloor = true; }
    internal static class BulletKingToadieWire { internal sealed class Record { } }

    internal partial class EtgMultiplayerPlugin
    {
        private bool IsClient = true, sessionStarted = true, TransportReady = true, HasManualPeer = true;
        private static EtgMultiplayerPlugin Instance;
        private byte mySlot = 1;
        private uint sessionEpoch = 10, origin = 20;
        private int myFloor = 2;
        private PeerHandle manualPeer = new PeerHandle { Id = 3 };
        private const byte ProtocolRevision = WireProtocol.Revision, MsgProjectileContact = 0x28;
        private const byte MsgFinalStatsReady = 0x2A;
        private int sends, readySends, reflectionReportsSent;
        private uint LocalOriginBinding() { return origin; }
        private byte[] BuildPacket(byte opcode, byte slot, Vector3 unused) { return new byte[] { 0, 0, 0, 0, opcode, slot, 0, 0, 0, 0, 0, 0 }; }
        private byte[] WrapWorldPacket(byte[] packet) { return sessionStarted ? packet : null; }
        private void SendTo(byte[] packet, PeerHandle target) { sends++; }
        private readonly List<byte[]> heartRequestsSent = new List<byte[]>(), heartStatesSent = new List<byte[]>();
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sends++; heartRequestsSent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { heartStatesSent.Add(packet); }
        private void SendRunPacket(byte[] packet, PeerHandle target) { readySends++; }
        private long pendingContactsDroppedNoSession;
        private sealed class Vitals { internal uint sequence; internal float damageTaken; }
        private readonly Vitals localVitals = new Vitals();
        private readonly List<int> pendingEnemyHits = new List<int>();
        private bool settlementPending = true, settlementFinalized;
        private byte terminalSettlementPhase;
        private byte[] finalSettlementPacket;
        private float finalReadySendTimer;
        private bool LocalVitalsReady() { return true; }

        private bool verboseLogs, applyingDoorState;
        private long doorLockLookupMisses, doorLockRelocks;
        private readonly HashSet<int> liveDoors = new HashSet<int>();
        private readonly List<int> doorAttempts = new List<int>();
        private sealed class PendingDoorLockRequest { internal byte want; internal uint txn; }
        private readonly Dictionary<int, uint> ratRefundPendingById = new Dictionary<int, uint>();
        private int LocalDoorSlot { get { return mySlot; } }
        private bool DoorLockSceneReady() { return true; }
        private bool TryResolveDoorObject(byte doorClass, byte lockMode, int id, Vector2 position, out object target)
        {
            doorAttempts.Add(id);
            target = id;
            return liveDoors.Contains(id);
        }
        private void DoorLog(string key, string message) { }
        private string DoorMissDetails(byte doorClass, Vector2 position) { return ""; }
        private void LogBoth(string message) { }
        private PendingDoorLockRequest TakePendingDoorRequest(int id) { return null; }
        private bool ChargeDoorKey(object target) { throw new InvalidOperationException(); }
        private bool DoorIsLocked(object target) { return true; }
        private bool DoorIsBusted(object target) { return false; }
        private void UnlockDoor(object target) { liveDoors.Remove((int)target); }
        private void BreakDoorLock(object target) { throw new InvalidOperationException(); }
        private void RelockDoor(object target) { throw new InvalidOperationException(); }

        private bool heartEnabled = true, heartWritingNative;
        private bool hosting;
        private long heartRequestExpired, heartMirrorWrites, heartStateRejects, heartWithdrawsApplied, heartWithdrawsRejected,
            heartWithdrawsSent, heartRequestsDuplicate, heartStateBroadcasts, heartUnreportedDeltas, heartNativeObservedDeposits,
            heartDepositsApplied, heartDepositsRejected;
        private uint heartLastNativeWithdrawTxn;
        private sealed class Peer { public int assignedSlot; }
        private int heartMirrorWritten;
        private uint heartStorageRevision;
        private readonly int[] heartHalfHearts = new int[4];
        private readonly uint[] heartSlotRevisions = new uint[4];
        private readonly Dictionary<ulong, int> heartStoragePaidDrops = new Dictionary<ulong, int>();
        private readonly Dictionary<int, int> heartStorageDropSources = new Dictionary<int, int>();
        private sealed class PendingDrop { internal int state; internal PendingDrop escrow; internal object pickup; }
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private bool HeartStorageOn() { return heartEnabled && sessionStarted && (!IsClient || mySlot > 0); }
        private int LocalHeartSlot() { return IsClient ? mySlot : 0; }
        private string DescribeHeartStorage() { return ""; }
        private bool IsHeartStorageDrop(int state) { return false; }
        private void DestroyGroundPickup(object pickup, string reason) { throw new InvalidOperationException(); }

        private sealed class NativeReflectionDeferredCall { }
        private sealed class ReflectionTransportPeer { internal ProjectileReflectionDeliveryChannel delivery; internal PeerHandle handle; }
        private readonly List<int> pooledDisabledComponents = new List<int>();
        private long clientReflectionReported;
        private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer peer) { return true; }
        private bool QueueProjectileReflectionMessage(PeerHandle target, ProjectileReflectionMessage message) { reflectionReportsSent++; return true; }

        private sealed class EnemyState { internal object actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> buried = new HashSet<int>();
        private readonly PendingCreationQueue<int, byte[]> pendingEnemySpawns = new PendingCreationQueue<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnemySpawnAt = new Dictionary<int, float>();
        private readonly Dictionary<int, List<BulletKingToadieWire.Record>> pendingToadieEvents = new Dictionary<int, List<BulletKingToadieWire.Record>>();
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private bool create = true;
        private int spawnReceiveDiag = 8, lastBirth;
        private float arrival, lastPosition;
        private bool CanCreateEnemyDummies() { return create; }
        private bool IsEnemyTombstoned(int id) { return buried.Contains(id); }
        private static bool IsEnemySampleNewer(uint incoming, uint previous) { return unchecked((int)(incoming - previous)) > 0; }
        private void ApplyEnemySpawnDefinitionPosition(EnemyState state, Vector3 position, uint sequence) { lastPosition = position.X; }
        private void RecordBirth(int id, float receivedAt) { lastBirth = id; arrival = receivedAt; }

        private static int checks;
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
        }

        private void DoorPressure()
        {
            for (int id = 1; id <= DoorLockQueueLimit; id++)
            {
                doorStateOrder.Add(id);
                pendingDoorStates[id] = new PendingDoorLockState { id = id, epoch = sessionEpoch, floor = myFloor,
                    nextAttemptAt = id < DoorLockQueueLimit - 1 ? 4f : 0f, expiresAt = DoorStateLifetime,
                    backoff = DoorLockRetryInterval, state = DoorLockWire.StateUnlocked, unlockedBy = DoorLockWire.NoUnlocker };
            }
            liveDoors.Add(DoorLockQueueLimit);
            Time.unscaledTime = 0f;
            DrainDoorStates();
            Check(doorAttempts.Count == 2 && doorAttempts[0] == DoorLockQueueLimit - 1 && !pendingDoorStates.ContainsKey(DoorLockQueueLimit), "cooling entries do not consume either native attempt");
            Check(doorStateOrder[0] == 1 && doorStateOrder[doorStateOrder.Count - 1] == DoorLockQueueLimit - 1, "cooling entries never rotate");
            DrainDoorStates();
            Check(doorAttempts.Count == 2 && doorStateDrainAt > 0f, "cooldown does no additional work in same tick");
            Time.unscaledTime = 0.36f;
            DrainDoorStates();
            Check(doorAttempts.Count == 3 && pendingDoorStates[DoorLockQueueLimit - 1].nextAttemptAt > 1f, "miss doubles retry interval");
            Time.unscaledTime = DoorStateLifetime;
            DrainDoorStates(false);
            Check(pendingDoorStates.Count == 0 && expiredDoorStates.Count == DoorLockQueueLimit - 1, "expiry frees every slot even while the scene is not ready");
        }

        private void ContactAndSettlement()
        {
            Time.unscaledTime = 0f;
            for (uint id = 1; id <= 600; id++) QueueProjectileContact(id);
            Check(sends == 512 && pendingProjectileContacts.Count == 512, "contact pressure is bounded");
            byte[] ack = BuildPacket(0, 0, Vector3.zero);
            ProjectileWire.WriteUInt32(ack, 8, 1);
            AcceptContactAck(ack);
            Check(pendingProjectileContacts.Count == 511, "contact ACK retires only its id");
            TickClientSettlement(1f);
            Check(readySends == 0, "outstanding contacts still delay FinalStatsReady");
            Time.unscaledTime = 0.16f;
            TickProjectileContactRetries();
            Check(sends == 1023, "lost ACK retries only outstanding contacts");
            TransportReady = false;
            Time.unscaledTime = ProjectileContactLifetime;
            TickProjectileContactRetries();
            TickClientSettlement(1f);
            Check(pendingProjectileContacts.Count == 0 && readySends == 1 && localVitals.sequence == 0 && localVitals.damageTaken == 0f,
                "expiry unblocks actual settlement guard without inventing damage or delivery");
            TransportReady = true;
            QueueProjectileContact(600); myFloor++;
            TickProjectileContactRetries();
            Check(pendingProjectileContacts.Count == 0, "cleared on floor change");
            QueueProjectileContact(601); sessionEpoch++;
            TickProjectileContactRetries();
            Check(pendingProjectileContacts.Count == 0, "cleared on epoch change");
            QueueProjectileContact(602); origin++;
            TickProjectileContactRetries();
            Check(pendingProjectileContacts.Count == 0, "cleared on binding change");
            QueueProjectileContact(603); manualPeer.Id++;
            TickProjectileContactRetries();
            Check(pendingProjectileContacts.Count == 0 && sends == 1027, "cleared on host switch with no stale retry");
        }

        private bool NativeWithdrawForTest()
        {
            if (HeartDispenser.CurrentHalfHeartsStored <= 0) return false;
            Instance = this;
            int before;
            HeartStorageNativeSetPrefix(out before);
            HeartDispenser.CurrentHalfHeartsStored--;
            HeartStorageNativeSetPostfix(before);
            return true;
        }

        private void HeartExpiry(bool hostReceived)
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false, hosting = true };
            Peer peer = new Peer { assignedSlot = mySlot };
            host.heartHalfHearts[mySlot] = 1;
            host.heartStorageRevision = 1;
            host.SendHeartStorageFull();
            byte[] seed = host.heartStatesSent[0];
            HandleHeartStoragePacket(seed);
            HeartStorageMirrorToNative();
            TransportReady = HasManualPeer = hostReceived;
            Check(NativeWithdrawForTest() && !NativeWithdrawForTest() && heartWithdrawalDebt[mySlot] == 1,
                "one native use reserves one authoritative unit");
            uint txn = heartLastNativeWithdrawTxn;
            byte[] exactRequest = pendingHeartRequests[txn].packet;
            Check(heartRequestsSent.Count == (hostReceived ? 1 : 0), "offline native use records debt even when unable to send");
            if (hostReceived) host.HandleHeartWithdrawPacket(exactRequest, peer);
            Check(host.heartWithdrawsApplied == (hostReceived ? 1 : 0), "fixture distinguishes lost ACK from never received");
            if (hostReceived)
            {
                Time.unscaledTime = 4.99f;
                HeartStorageRetryPending();
                Check(heartRequestsSent.Count == 2 && ReferenceEquals(heartRequestsSent[1], exactRequest), "before 5s hot retry keeps precise transaction");
            }
            Time.unscaledTime = HeartRequestTotalTimeout;
            if (hostReceived) HeartStorageRetryPending();
            int hotSends = heartRequestsSent.Count;
            TransportReady = HasManualPeer = true;
            host.SendHeartStorageFull();
            byte[] recoveryFull = host.heartStatesSent[host.heartStatesSent.Count - 1];
            HandleHeartStoragePacket(recoveryFull);
            HeartStorageMirrorToNative();
            Check(pendingHeartRequests.Count == 0 && heartRequestExpired == 1 && coldHeartWithdrawals.ContainsKey(txn)
                && heartWithdrawalDebt[mySlot] == 1 && !NativeWithdrawForTest(), "5s retires hot resend without restoring spendable credit; full alone never ACKs");
            Check(heartRequestsSent.Count == hotSends + 1 && ReferenceEquals(heartRequestsSent[hotSends], exactRequest),
                "recovery full replays same transaction even if it arrives before the expiry tick");
            for (int index = 0; index < 40; index++)
            {
                Time.unscaledTime += 0.5f;
                HeartStorageRetryPending();
            }
            Check(heartRequestsSent.Count == hotSends + 1 && coldHeartWithdrawals.Count == 1, "time alone cannot retry cold debt");
            for (int index = 0; index < 40; index++) HandleHeartStoragePacket(recoveryFull);
            Check(heartRequestsSent.Count == hotSends + HeartColdRecoveryAttempts && !NativeWithdrawForTest(),
                "even repeated recovery full packets have a finite allowance, then freeze the disputed credit");
            host.HandleHeartWithdrawPacket(heartRequestsSent[hotSends], peer);
            host.HandleHeartWithdrawPacket(heartRequestsSent[hotSends + 1], peer);
            Check(host.heartHalfHearts[mySlot] == 0 && host.heartWithdrawsApplied == 1
                && host.heartRequestsDuplicate == (hostReceived ? 2 : 1), "host executes consumed debit exactly once");
            HandleHeartStoragePacket(EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, 1u, 2, 0, txn));
            Check(coldHeartWithdrawals.Count == 1, "another slot's ACK is not a settlement");
            byte[] ack = host.heartStatesSent[host.heartStatesSent.Count - 1];
            HandleHeartStoragePacket(ack);
            HandleHeartStoragePacket(ack);
            HeartStorageMirrorToNative();
            Check(coldHeartWithdrawals.Count == 0 && heartWithdrawalDebt[mySlot] == 0 && !NativeWithdrawForTest(),
                "late and duplicate ACK settle bookkeeping without restoring a spent unit");
            HandleHeartStoragePacket(EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, 3u, mySlot, 1));
            HeartStorageMirrorToNative();
            Check(NativeWithdrawForTest(), "new authoritative credit is usable again");
            ResetHeartStorageFloor();
            Check(pendingHeartRequests.Count == 0 && coldHeartWithdrawals.Count == 0 && heartWithdrawalDebt[mySlot] == 0
                && heartHalfHearts[mySlot] == 0 && !NativeWithdrawForTest(), "floor clear removes debt, packets, and old credit together");
        }

        private void HeartColdSlotRecovery()
        {
            Time.unscaledTime = 0f;
            heartHalfHearts[mySlot] = 2;
            heartSlotRevisions[mySlot] = 10;
            RequestHeartWithdraw();
            uint txn = heartLastNativeWithdrawTxn;
            byte[] request = pendingHeartRequests[txn].packet;
            Time.unscaledTime = HeartRequestTotalTimeout;
            HeartStorageRetryPending();
            int sent = heartRequestsSent.Count;
            HandleHeartStoragePacket(EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, 11u, 2, 2));
            HandleHeartStoragePacket(EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, 9u, mySlot, 2));
            Check(heartRequestsSent.Count == sent && coldHeartWithdrawals.ContainsKey(txn)
                && heartWithdrawalDebt[mySlot] == 1, "other-slot and stale state cannot thaw or settle cold withdrawal");
            HandleHeartStoragePacket(EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, 10u, mySlot, 2));
            Check(heartRequestsSent.Count == sent + 1 && ReferenceEquals(heartRequestsSent[sent], request)
                && coldHeartWithdrawals.ContainsKey(txn) && heartWithdrawalDebt[mySlot] == 1,
                "current own-slot update replays the exact cold transaction without releasing debt");
            for (int index = 0; index < 40; index++)
                HandleHeartStoragePacket(EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, 12u, mySlot, 2));
            Check(heartRequestsSent.Count == sent + HeartColdRecoveryAttempts && heartWithdrawalDebt[mySlot] == 1,
                "same-time slot updates have bounded attempts and never refund unresolved debt");
            HandleHeartStoragePacket(EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, 12u, mySlot, 1, txn));
            Check(coldHeartWithdrawals.Count == 0 && heartWithdrawalDebt[mySlot] == 0,
                "matching transaction ACK settles own-slot cold recovery");
        }

        private ClientReflectionPending Report(ProjectileReflectionDeliveryRoute route, float now, Projectile projectile = null)
        {
            PruneClientReflectionReports(now, true);
            ClientReflectionPending result = new ClientReflectionPending { projectile = projectile, nextRequest = 7,
                reportStartedAt = now, reportAt = now + 0.25f, reportBackoff = 0.25f, reportRoute = route,
                applied = new ProjectileReflectionMessage { Request = new ProjectileReflectionRequest { ExpectedLease = route.Floor } } };
            clientReflectionPending.Add(result);
            return result;
        }

        private void ReflectionExpiry()
        {
            ProjectileReflectionDeliveryRoute route = new ProjectileReflectionDeliveryRoute { Floor = 2, Local = 10, Remote = 11 };
            ReflectionTransportPeer peer = new ReflectionTransportPeer { delivery = new ProjectileReflectionDeliveryChannel { Route = route } };
            ClientReflectionPending report = Report(route, 0, new Projectile());
            RetryClientReflectionReports(peer, 0.25f);
            RetryClientReflectionReports(peer, 0.5f);
            Check(reflectionReportsSent == 1 && report.reportAt == 0.75f, "missing confirmation retries with backoff");
            peer.delivery.Route = new ProjectileReflectionDeliveryRoute { Floor = 2, Local = 10, Remote = 12 };
            RetryClientReflectionReports(peer, 0.75f);
            Check(reflectionReportsSent == 1, "wrong binding cannot borrow old report");
            peer.delivery.Route = route;
            RetryClientReflectionReports(peer, 0.75f);
            Check(reflectionReportsSent == 2 && report.reportAt == 1.75f, "same scope may retry after earlier lost confirmation");
            for (int index = 1; index <= 512; index++) Report(route, 2f + index / 1024f);
            Check(clientReflectionPending.Count == ClientReflectionPending.ReportCapacity + 1 && report.applied == null && report.nextRequest == 7 && !report.confirmed,
                "pressure evicts report, not live projectile's sequence and not as a confirmation");
            PruneClientReflectionReports(8f, false);
            Check(clientReflectionPending.Count == 1 && clientReflectionPending[0] == report, "offline expiry releases every zombie report");
            ClearPooledProjectileState();
            Check(clientReflectionPending.Count == 0, "actual reflection clear retires retained sequence state");
        }

        private static byte[] Spawn(ushort id, byte guidLength, float x)
        {
            int at = 9 + guidLength;
            byte[] packet = new byte[at + 17];
            BitConverter.GetBytes(id).CopyTo(packet, 6);
            packet[8] = guidLength;
            if (guidLength != 0) packet[9] = 65;
            BitConverter.GetBytes(x).CopyTo(packet, at);
            BitConverter.GetBytes(1u).CopyTo(packet, at + 13);
            return packet;
        }

        private void EnemyQueue()
        {
            Time.unscaledTime = 1f;
            buried.Add(2);
            enemyStates[3] = new EnemyState { actor = new object() };
            for (ushort id = 1; id <= 5; id++) HandleEnemySpawn(Spawn(id, id == 1 ? (byte)0 : (byte)1, id * 2f));
            buried.Add(4);
            Check(pendingEnemySpawns.Count == 2 && pendingEnemySpawnAt.Count == 2 && lastBirth == 0 && lastPosition == 6f,
                "receive rejects malformed and tombstoned definitions but still refreshes an existing replica");
            workGovernor.BeginFrame(0);
            DrainPendingEnemySpawns();
            Check(pendingEnemySpawns.Count == 0 && pendingEnemySpawnAt.Count == 0 && lastBirth == 5 && arrival == 1f,
                "drain skips a newly buried head and serves the next valid birth with original arrival");
            HandleEnemySpawn(Spawn(6, 0, 0f));
            Time.unscaledTime = 10f;
            HandleEnemySpawn(Spawn(6, 1, 6f));
            workGovernor.BeginFrame(16);
            DrainPendingEnemySpawns();
            Check(lastBirth == 6 && arrival == 10f, "stale malformed definition cannot shadow a valid same-sequence packet");
            HandleEnemySpawn(Spawn(7, 1, 7f));
            HandleEnemySpawn(Spawn(7, 0, 0f));
            Check(pendingEnemySpawns.ContainsKey(7) && pendingEnemySpawnAt[7] == 10f, "malformed incoming definition cannot discard valid deferred work");
        }

        public static int Main()
        {
            new EtgMultiplayerPlugin().DoorPressure();
            new EtgMultiplayerPlugin().ContactAndSettlement();
            new EtgMultiplayerPlugin().HeartExpiry(true);
            new EtgMultiplayerPlugin().HeartExpiry(false);
            new EtgMultiplayerPlugin().HeartColdSlotRecovery();
            new EtgMultiplayerPlugin().ReflectionExpiry();
            new EtgMultiplayerPlugin().EnemyQueue();
            Console.WriteLine("PENDING_LIFETIMES_2105 PASS checks=" + checks + " groups=door,contact,heart,reflection,birth");
            return 0;
        }
    }
}
