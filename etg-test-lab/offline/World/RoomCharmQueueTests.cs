public sealed partial class EtgMultiplayerPlugin
{
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255;
    static class Time { public static float unscaledTime; }
    static readonly Dictionary<int, RoomHandler> roomsByCell = new Dictionary<int, RoomHandler>();
    internal sealed class FlippableCover { }
    sealed class CrestOfferingFrame { public int operation = 0; }
    sealed class CrestOfferingTransaction { }
    enum ChestRejectReason { None }
    sealed class ClientEnvironmentRequest { public int id; }
    sealed class PendingEnvironmentRequest
    {
        public CrestOfferingFrame crestOffering = null;
        public object torch, demonFaceWater;
        public byte[] packet;
        public int slot, floor;
        public uint txn, epoch, connectionGeneration, bigShotgunBinding;
        public float receivedAt, trapRetryAt;
        public byte trapAck;
        public bool trapDeferredToExternalQueue = false;
        public PeerHandle source;
    }
    sealed class HostEnvironmentQueue
    {
        public Peer connection;
        public readonly Queue<PendingEnvironmentRequest> requests = new Queue<PendingEnvironmentRequest>();
    }
    sealed partial class EnvironmentState
    {
        public PendingEnvironmentRequest resolvingEnvironmentTrap;
        public readonly EnvironmentReplayQueueCore replayQueue = new EnvironmentReplayQueueCore();
        public bool replayingTrap { get { return replayQueue.ReplayingTrap; } }
        public readonly List<HostEnvironmentQueue> pendingHostEnvironmentRequests = new List<HostEnvironmentQueue>();
        public int pendingHostEnvironmentCount { get { return replayQueue.PendingCount; } }
        public int pendingHostEnvironmentCursor { get { return replayQueue.HostCursor; } }
        public readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint, ClientEnvironmentRequest>();
        public int environmentAcksSent, environmentRequestDuplicates, environmentRequestsStale;
        public int environmentTerminalAtAdmission, environmentQueueRejects, environmentRequestsDeferred;
    }
    readonly EnvironmentAttributionCore environmentAttribution = new EnvironmentAttributionCore();
    readonly Dictionary<int, CrestOfferingTransaction> crestOfferings = new Dictionary<int, CrestOfferingTransaction>();
    readonly System.Diagnostics.Stopwatch profileClock = new System.Diagnostics.Stopwatch();
    uint sessionEpoch = 1;
    float trapIndexRefreshAt = 0f;
    byte[] sentPacket;
    EtgMultiplayerPlugin receiver;
    static double ProfileSeconds(long ticks) { return 0; }
    static void PerfDeferredWork(double elapsed, string label) { }
    static void PerfBusinessApplied(float at, string label) { }
    static void ApplyModuleRevisionAck(ClientEnvironmentRequest pending, byte[] packet) { }
    static bool CurrentBigShotgunOwner(PendingEnvironmentRequest pending, Peer peer) { throw new NotSupportedException(); }
    static void RejectCrestOffering(CrestOfferingTransaction offering) { throw new NotSupportedException(); }
    static void BeginCrestOffering(CrestOfferingTransaction offering, int slot) { throw new NotSupportedException(); }
    static byte ApplyEnvironmentRequest(byte[] packet, int slot, uint txn, PeerHandle source) { throw new NotSupportedException(); }
    static bool EnvironmentRequestAnswersWithoutWork(int id, byte kind) { return false; }
    byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle source)
    {
        // The retired chest has no terminal under the trap ID.
        SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
        return EnvironmentAckUnknown;
    }

    void ApplyEnvironmentTrapRequest(int id, int slot, uint txn, PeerHandle source, Vector2 position,
        byte direction, byte[] packet, bool retryOnIndexMiss)
    {
        Check(environmentState.resolvingEnvironmentTrap.packet == packet, "trap runs inside queued resolution");
        if (!ApplyChestFuseExtinguishTrapPrefix(this, id, slot, txn, source, position, direction)) return;
        if (!ApplyChestStateTrapPrefix(this, id, slot, txn, source, position, direction)) return;
        Check(!ApplyYellowChamberTrapPrefix(this, id, slot, txn, source, position, direction), "0xF4 consumed by charm prefix");
    }

    void SendWorldPacket(byte[] packet, PeerHandle source)
    {
        ack = packet[6];
        if (receiver != null) receiver.HandleEnvironmentAck(packet);
    }

    static void CheckChestFuseRequests()
    {
        var host = Instance = new EtgMultiplayerPlugin();
        var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
        var room = roomsByCell[42] = roomsByCell[43] = new RoomHandler();
        var peer = host.remotePlayers[1] = new Peer { netPos = new Vector2(42, 1) };
        var source = new Chest { id = 17 };
        source.transform.position = peer.netPos;
        var neighbor = new Chest { id = 18 };
        neighbor.transform.position = new Vector2(43, 1);
        candidates = new Chest[] { neighbor };
        Check(FindChestByTrapIdOrPosition(source.id, source.transform.position) == neighbor,
            "lock and rainbow actions retain their position fallback");
        StaticReferenceManager.AllChests.Add(neighbor);
        Time.unscaledTime = 10f;
        uint txn = 0;
        Func<Chest,byte> request = delegate(Chest chest) {
            byte[] packet = client.BuildEnvironmentTrapRequestPacket(chest.id, chest.transform.position, ++txn, ChestFuseExtinguishTrapAction);
            int before = host.environmentState.environmentAcksSent;
            host.AdmitTrap(packet, peer);
            host.TickHostEnvironmentRequests();
            Check(host.environmentState.environmentAcksSent == before + 1 && peer.environmentLedger.StatusOf(txn) == host.ack,
                "fuse request acknowledged once with matching ledger");
            return host.ack;
        };

        // A carried source has already left the scene when its packet arrives.
        byte late = request(source);
        Console.WriteLine("Retired: neighbor extinguished={0}, wakes={1}, ack={2}", neighbor.extantFuse == null, host.wakes, late);
        bool retiredSafe = neighbor.extantFuse != null && host.wakes == 0 && late == EnvironmentAckUnknown;
        neighbor.extantFuse = new object();
        StaticReferenceManager.AllChests.Add(source);
        byte dynamicAck = request(source);
        bool dynamicHit = source.extantFuse == null && neighbor.extantFuse != null && dynamicAck == EnvironmentAckApplied;
        Console.WriteLine("Dynamic: neighbor extinguished={0}, source extinguished={1}, ack={2}",
            neighbor.extantFuse == null, source.extantFuse == null, dynamicAck);
        Check(retiredSafe && dynamicHit, "late and dynamic extinguish requests must not kill a neighbor's fuse");
        peer.netPos = new Vector2 { x = 100, room = room };
        Check(request(neighbor) == EnvironmentAckUnknown && neighbor.extantFuse != null, "remote too far");
        peer.netPos = source.transform.position;
        neighbor.personal = true;
        Check(request(neighbor) == EnvironmentAckUnknown && neighbor.extantFuse != null, "private chest excluded");
        neighbor.personal = false;
        neighbor.IsOpen = true;
        Check(request(neighbor) == EnvironmentAckApplied && neighbor.extantFuse != null, "opened chest left alone");
        neighbor.IsOpen = false;
        neighbor.IsBroken = true;
        Check(request(neighbor) == EnvironmentAckApplied && neighbor.extantFuse != null, "broken chest left alone");
        neighbor.IsBroken = false;
        Check(request(neighbor) == EnvironmentAckApplied && neighbor.extantFuse == null, "neighbor accepts its own request");
        StaticReferenceManager.AllChests.Clear();
    }

    static void CheckChestStateTraps()
    {
        var host = Instance = new EtgMultiplayerPlugin();
        var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
        roomsByCell[42] = roomsByCell[43] = new RoomHandler();
        var peer = host.remotePlayers[1] = new Peer { netPos = new Vector2(42, 1) };
        var target = new Chest { id = 21, IsLocked = true };
        target.transform.position = peer.netPos;
        var personal = new Chest { id = 22, personal = true };
        personal.transform.position = new Vector2(43, 1);
        candidates = new Chest[0];
        StaticReferenceManager.AllChests.Add(target);
        byte[] request = client.BuildEnvironmentTrapRequestPacket(target.id, peer.netPos, 1, ChestLockUnlockTrapAction);
        host.AdmitTrap(request, peer);
        host.TickHostEnvironmentRequests();
        Console.WriteLine("Dynamic unlock: locked={0}, wakes={1}, ack={2}", target.IsLocked, host.wakes, host.ack);
        bool unlocked = !target.IsLocked && host.wakes == 1 && host.ack == EnvironmentAckApplied;

        // The client receives the state before the shared chest appears. The private prize is already present.
        Instance = client;
        candidates = new Chest[] { personal };
        StaticReferenceManager.AllChests.Clear();
        StaticReferenceManager.AllChests.Add(personal);
        var state = new byte[EnvironmentPacketSize];
        BitConverter.GetBytes(target.id).CopyTo(state, 8);
        BitConverter.GetBytes(peer.netPos.x).CopyTo(state, 16);
        BitConverter.GetBytes(peer.netPos.y).CopyTo(state, 20);
        state[24] = 5; // EnvironmentTriggered
        state[25] = EnvironmentTrap;
        state[EnvironmentFlipDirectionOffset] = ChestLockBreakTrapAction;
        bool applied = false;
        Check(!TryReplayChestStateTrapPrefix(client, state, ref applied), "break-lock handled by chest replay");
        Console.WriteLine("Before spawn: applied={0}, private sealed={1}", applied, personal.IsSealed);
        bool deferred = !applied && !personal.IsSealed && !personal.IsLockBroken;
        target.IsLocked = true;
        StaticReferenceManager.AllChests.Add(target);
        applied = false;
        Check(!TryReplayChestStateTrapPrefix(client, state, ref applied), "retry handled by chest replay");
        Console.WriteLine("After spawn: applied={0}, target sealed={1}", applied, target.IsSealed);
        Check(unlocked && peer.environmentLedger.StatusOf(1) == EnvironmentAckApplied, "host unlocks newly registered chest");
        Check(deferred && applied && target.IsSealed && target.IsLockBroken && !personal.IsSealed,
            "retry breaks only the newly registered shared lock");
        Check(!client.environmentState.replayingTrap, "replay scope restored");

        var rainbow = new Chest { id = 23, ChestIdentifier = Chest.SpecialChestIdentifier.SECRET_RAINBOW };
        rainbow.transform.position = new Vector2(42.5f, 1);
        StaticReferenceManager.AllChests.Remove(target);
        StaticReferenceManager.AllChests.Add(rainbow);
        applied = false;
        state[EnvironmentFlipDirectionOffset] = ChestSecretRainbowRevealTrapAction;
        Check(!TryReplayChestStateTrapPrefix(client, state, ref applied) && applied && rainbow.revealed,
            "dynamic secret rainbow accepts a half-cell offset");
        candidates = new Chest[] { target };
        Check(FindChestByTrapIdOrPosition(target.id, peer.netPos) == target,
            "sleeping exact ID wins over a live positional fallback");
        Check(FindChestByTrapIdOrPosition(rainbow.id, peer.netPos) == rainbow,
            "live exact ID wins over a closer cached chest");
        StaticReferenceManager.AllChests.Clear();
    }

    sealed class CharmRun
    {
        public readonly EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        public readonly EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
        public readonly Peer peer = new Peer();
        public readonly RoomHandler room = new RoomHandler();
        public readonly RoomHandler other = new RoomHandler();
        public readonly PendingEnvironmentRequest pending;
        public readonly Queue<PendingEnvironmentRequest> queue;
        public readonly int rollsAtSend, selectionsAtSend;
        public const float Start = 10f;
        int nextActor;

        public CharmRun()
        {
            Time.unscaledTime = Start;
            roomsByCell[42] = room;
            room.area.basePosition = 42;
            other.area.basePosition = 17;
            Instance = client;
            chamber.owner = GameManager.Instance.PrimaryPlayer;
            chamber.owner.CurrentRoom = room;
            chamber.owner.transform.position = peer.netPos = new Vector2(42, 1);
            chamber.ChanceToHappen = .60f;
            UnityEngine.Random.roll = .5999f;
            ClientYellowChamberEnteredCombatPrefix(chamber);
            rollsAtSend = rolls;
            selectionsAtSend = selections;
            client.environmentState.pendingEnvironmentRequests.Add(1, new ClientEnvironmentRequest { id = BitConverter.ToInt32(client.sentPacket, 8) });
            Instance = host;
            host.receiver = client;
            host.remotePlayers[1] = peer;
            host.AdmitTrap(client.sentPacket, peer);
            queue = host.HostEnvironmentQueueFor(peer).requests;
            pending = queue.Peek();
            Check(pending.receivedAt == Start && pending.txn == 1 && queue.Count == 1, "admitted once at receipt");
        }

        public AIActor AddEnemy()
        {
            var actor = new AIActor { id = ++nextActor, ParentRoom = room };
            room.actors.Add(actor);
            return actor;
        }

        public void Drain(byte expected)
        {
            Time.unscaledTime = Math.Max(Time.unscaledTime, pending.trapRetryAt);
            int sent = host.environmentState.environmentAcksSent;
            host.TickHostEnvironmentRequests();
            Check(host.environmentState.environmentAcksSent == sent + 1 && host.ack == expected, "ACK at " + Time.unscaledTime);
            Check(host.environmentState.resolvingEnvironmentTrap == null && pending.receivedAt == Start,
                "resolution unwinds without moving original receipt");
            Check(peer.environmentLedger.StatusOf(1) == expected && rolls == rollsAtSend, "ledger agrees; never reroll");
            int remaining = expected == EnvironmentAckBusy ? 1 : 0;
            Check(queue.Count == remaining && host.environmentState.pendingHostEnvironmentCount == remaining
                && peer.environmentInFlight == remaining && client.environmentState.pendingEnvironmentRequests.Count == remaining,
                "only busy retains both ends");
            if (remaining != 0)
            {
                Check(queue.Peek() == pending && pending.trapAck == expected && pending.trapRetryAt > Time.unscaledTime
                    && pending.trapRetryAt <= Start + EnvironmentRequestTotalTimeout, "same request requeued within deadline");
                Check(host.remoteYellowChamberCharmed.Count == 0 && selections == selectionsAtSend, "busy has no selection");
            }
        }

        public void Duplicate(byte expected)
        {
            int before = host.environmentState.environmentRequestDuplicates;
            host.AdmitTrap(client.sentPacket, peer);
            Check(host.environmentState.environmentRequestDuplicates == before + 1 && host.ack == expected
                && queue.Count == (expected == EnvironmentAckBusy ? 1 : 0) && pending.receivedAt == Start,
                "duplicate echoes current status without readmission");
        }

        public void NoCharm(string label)
        {
            Check(selections == selectionsAtSend && host.remoteYellowChamberCharmed.Count == 0 && room.resets == 0, label);
        }
    }

    static void CheckRoomCharmQueue()
    {
        var run = new CharmRun();
        var hidden = run.AddEnemy();
        hidden.IsGone = hidden.IsInReinforcementLayer = true;
        run.AddEnemy().IsGone = true;
        Check(run.host.LiveRoomClearEnemies(run.room) == 1, "only hidden reinforcement blocks clear");
        var firstWave = run.host.HostYellowChamberWave(run.room);
        Check(firstWave.Registering && firstWave.Members.Count == 0, "hidden wave does not take a charm slot");
        var visible = run.AddEnemy();
        Check(run.host.LiveRoomClearEnemies(run.room) == 2 && firstWave.Members.Contains(visible.id), "first visible enemy still eligible");
        visible.healthHaver.IsDead = hidden.healthHaver.IsDead = true;
        Check(run.host.LiveRoomClearEnemies(run.room) == 0, "dead reinforcement releases");

        run = new CharmRun();
        var original = run.AddEnemy();
        run.AddEnemy().healthHaver.IsBoss = true;
        var preloaded = run.AddEnemy();
        preloaded.IsInReinforcementLayer = true;
        Check(run.host.LiveRoomClearEnemies(run.room) == 3, "charm eligibility does not alter published count");
        run.peer.netPos.room = run.other;
        run.peer.poseUpdatedAt = CharmRun.Start - .1f;
        run.Drain(EnvironmentAckBusy);
        Time.unscaledTime += .01f;
        run.Duplicate(EnvironmentAckBusy);
        int replies = run.host.environmentState.environmentAcksSent;
        run.host.TickHostEnvironmentRequests();
        Check(run.host.environmentState.environmentAcksSent == replies && run.queue.Peek() == run.pending, "retry pacing");
        run.peer.netPos.room = run.room;
        run.peer.poseUpdatedAt = Time.unscaledTime;
        preloaded.IsInReinforcementLayer = false;
        run.Drain(EnvironmentAckBusy);
        YellowChamberReinforcementPostfix(run.room, false);
        var arrived = run.AddEnemy();
        run.Drain(EnvironmentAckApplied);
        run.Duplicate(EnvironmentAckApplied);
        Check(arrived.applied == chamber.CharmEffect && arrived.effects == 1 && arrived.IgnoreForRoomClear
            && run.host.remoteYellowChamberCharmed[1] == arrived && run.room.resets == 1
            && original.effects == 0 && preloaded.effects == 0 && selections == run.selectionsAtSend + 1,
            "same roll survives stale pose, then one eligible, then exactly two qualified originals");

        run = new CharmRun();
        run.peer.hasPos = false;
        run.Drain(EnvironmentAckBusy);
        run.peer.hasPos = true;
        run.Drain(EnvironmentAckBusy);
        run.AddEnemy();
        run.AddEnemy();
        run.Drain(EnvironmentAckApplied);
        Check(run.room.resets == 1, "no pose then no first publication can converge");

        run = new CharmRun();
        run.AddEnemy();
        run.Drain(EnvironmentAckBusy);
        run.room.actors.Clear();
        run.AddEnemy();
        run.AddEnemy();
        run.Drain(EnvironmentAckApplied);
        run.NoCharm("unobserved gap cannot replace original membership");

        run = new CharmRun();
        original = run.AddEnemy();
        run.Drain(EnvironmentAckBusy);
        original.IsGone = true;
        Check(run.host.LiveRoomClearEnemies(run.room) == 0, "observed clear");
        original.IsGone = false;
        run.AddEnemy();
        run.Drain(EnvironmentAckApplied);
        run.NoCharm("same actor returning after clear cannot reopen a wave");

        run = new CharmRun();
        run.AddEnemy();
        run.Drain(EnvironmentAckBusy);
        run.AddEnemy();
        YellowChamberReinforcementPostfix(run.room, true);
        run.Drain(EnvironmentAckApplied);
        run.NoCharm("native reinforcement cuts off registration even when original survives");

        run = new CharmRun();
        preloaded = run.AddEnemy();
        preloaded.IsInReinforcementLayer = true;
        run.host.LiveRoomClearEnemies(run.room);
        preloaded.IsInReinforcementLayer = false;
        run.AddEnemy();
        run.AddEnemy();
        run.Drain(EnvironmentAckApplied);
        run.NoCharm("preloads alone never establish an original roster for later arrivals");

        run = new CharmRun();
        original = run.AddEnemy();
        run.AddEnemy();
        run.host.LiveRoomClearEnemies(run.room);
        run.peer.netPos.room = run.other;
        run.Drain(EnvironmentAckBusy);
        run.peer.netPos.room = run.room;
        original.healthHaver.IsDead = true;
        run.AddEnemy();
        run.Drain(EnvironmentAckApplied);
        run.NoCharm("after roster freeze one survivor cannot borrow a replacement");

        run = new CharmRun();
        run.AddEnemy();
        run.AddEnemy();
        run.peer.netPos.room = run.other;
        run.Drain(EnvironmentAckBusy);
        run.peer.poseUpdatedAt = CharmRun.Start + .01f;
        run.Drain(EnvironmentAckUnknown);
        run.NoCharm("newer pose in different room rejects original request");

        run = new CharmRun();
        run.AddEnemy();
        run.Drain(EnvironmentAckBusy);
        run.host.hostFloorCounter++;
        run.peer.floor++;
        run.AddEnemy();
        run.Drain(EnvironmentAckUnknown);
        run.NoCharm("queued old-floor transaction cannot apply at same coordinates");

        run = new CharmRun();
        run.AddEnemy();
        do { run.Drain(EnvironmentAckBusy); } while (run.pending.trapRetryAt < CharmRun.Start + EnvironmentRequestTotalTimeout);
        run.AddEnemy();
        run.Drain(EnvironmentAckUnknown);
        run.Duplicate(EnvironmentAckUnknown);
        run.NoCharm("two targets at the original deadline are too late");

        run = new CharmRun();
        run.AddEnemy();
        run.AddEnemy().IgnoreForRoomClear = true;
        run.AddEnemy().healthHaver.IsDead = true;
        run.AddEnemy().IsGone = true;
        for (int index = 0; index < 512; index++) run.host.LiveRoomClearEnemies(run.room);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int total = 0;
        for (int index = 0; index < 4096; index++) total += run.host.LiveRoomClearEnemies(run.room);
        Check(GC.GetAllocatedBytesForCurrentThread() == before && total == 4096, "live count and steady singleton registration allocate nothing");
        Console.WriteLine("PASS Yellow Chamber: roll boundary, queued Busy, first roster, reinforcement, expiry, room/floor, steady live count");
    }
}
