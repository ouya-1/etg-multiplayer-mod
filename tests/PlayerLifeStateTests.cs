using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
    public class GameObject { }
    public static class Object { public static void Destroy(GameObject target) { } }
}

public enum ColliderType { HitBox }
public class SpeculativeRigidbody
{
    public Vector2 GetUnitCenter(ColliderType collider) { return Vector2.zero; }
}
public class PlayerController
{
    public bool IsGhost;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsPaused;
    public PlayerController PrimaryPlayer = new PlayerController();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PeerHandle { }
        private sealed class Peer
        {
            public PeerHandle handle = new PeerHandle();
            public Guid participantId;
            public int assignedSlot, floor = 1;
            public float lastRx, lastPacketTime;
            public bool recoveryRequired, hasPos = true, hasIdentity;
            public Vector2 netPos;
            public byte charIdentity;
        }
        private sealed class PlayerVitals { public byte flags; public Vector2 hitboxOffset; }
        private sealed class PlayerRunStats { public double damageTaken; public int revives; public uint revision; }
        private sealed class PickupOutcome
        {
            public HashSet<Guid> beneficiaries = new HashSet<Guid>();
            public HashSet<Guid> acknowledged = new HashSet<Guid>();
        }
        private sealed class ChallengeRoomGroup { public Dictionary<int, object> OwnerEvents = new Dictionary<int, object>(); }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, object> statsSlotOwners = new Dictionary<int, object>();
        private readonly Dictionary<Guid, object> statsLastSentRevision = new Dictionary<Guid, object>();
        private readonly Dictionary<int, object> statsTable = new Dictionary<int, object>();
        private readonly Dictionary<int, object> curseBySlot = new Dictionary<int, object>();
        private readonly Dictionary<int, object> finalReadyVitals = new Dictionary<int, object>();
        private readonly Dictionary<Peer, object> hitHistories = new Dictionary<Peer, object>();
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly Dictionary<int, object> challengeOwnerProfiles = new Dictionary<int, object>();
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int, ChallengeRoomGroup>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, Guid> ghostIdentity = new Dictionary<int, Guid>();
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly List<object> pendingDrillRoomEvents = new List<object>();
        private readonly List<object> pendingEnemyHits = new List<object>();
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private Guid participantId = Guid.NewGuid();
        private bool IsClient, hosting = true, sessionStarted = true;
        private bool settlementPending, settlementFinalized, CheckpointLocalBlocked;
        private bool coopChestMode, nativeDeathPageOwnsSettlement, settlementVisible, panelOpen;
        private bool localDowned, hasRosterRevision;
        private PlayerController cookieRevivingPlayer, heroSacrificePlayer;
        private object gunSoulReset;
        private int mySlot, myFloor = 1, hostFloorCounter = 1;
        private byte lobbyFoyerMask, lastSentIdentity = 255;
        private uint rosterRevision, statsRevision;
        private float peerAnnounceTimer = 10f, statsTimer;
        private long peerLeaveRequests;
        private string linkError;
        private enum LinkState { Connecting }
        private LinkState link;
        private void ReleaseSteamParticipant(Guid identity) { }
        private void InvalidatePingSlot(int slot) { }
        private void LogBoth(string text) { }
        private void RemoveBelloParticipant(int slot) { }
        private void RemoveDoctorParticipant(int slot) { }
        private void RetireRemoteIdentity(int slot, Peer peer) { }
        private void ClearGhostShots(int slot) { }
        private void ReleaseGhostCorpse(int slot) { }
        private void ReleaseMinimapMarker(int slot) { }
        private void RemoveRemoteTarget(int slot) { }
        private void RetirePlayerShotPeer(Peer peer) { }
        private void ReleasePresentation(int slot) { }
        private void ResetLobbyReadiness() { }
        private void DiscardConnectionWork(Peer peer) { }
        private void BeginGunSoulWorldRecovery() { }
        private void ClearPingSnapshot() { }
        private void HandleSteamClientPeerTimeout() { }
        private void CloseHostPeer(PeerHandle handle, string reason) { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void ClearGhosts() { }
        private void CancelLocalClone() { }
        private void DumpLinkLedger(Peer peer, string reason) { }
        private void TickLobbyRemovals() { }
        private bool TryHoldLobbySeat(PeerHandle handle, Peer peer) { return false; }
        private bool LobbySeatHeld(int slot) { return false; }
        private void SendTo(byte[] packet, PeerHandle handle) { }
        private byte[] BuildSlotAssignment(Peer peer) { return new byte[0]; }
        private void BroadcastRoster() { }
        private byte[] BuildIdentityPacket(int slot, byte character, Guid identity) { return new byte[0]; }
        private void BroadcastPacket(byte[] packet) { }
        private void BroadcastSessionState() { }
        private void UpdateCoopChestMode() { }
        private void SetCoopChestMode(bool value) { coopChestMode = value; }
        private void ApplyHeroSacrificePause() { }
        private void ApplyLocalCoopRevival() { }
        private void BroadcastRunPacket(byte[] packet) { sent.Add(packet); }
        private PlayerRunStats GetRunStats(int slot)
        {
            PlayerRunStats stats;
            if (!runStats.TryGetValue(slot, out stats)) runStats[slot] = stats = new PlayerRunStats();
            return stats;
        }

        private sealed class AssertionFailure : Exception
        {
            public AssertionFailure(string message) : base(message) { }
        }
        private static int assertions, cases, failures, errors;
        private static void Check(bool condition, string label)
        {
            assertions++;
            if (!condition) throw new AssertionFailure(label);
        }
        private static void Near(float actual, float expected, string label) { Check(Math.Abs(actual - expected) < 0.0001f, label); }
        private static void Run(string name, Action action)
        {
            cases++;
            Time.unscaledTime = 20f;
            GameManager.Instance = new GameManager();
            try { action(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure failure) { failures++; Console.WriteLine("FAIL " + name + " | " + failure.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }
        private Peer Join(Guid identity, int slot)
        {
            Peer peer = new Peer { participantId = identity, assignedSlot = slot, lastPacketTime = Time.unscaledTime };
            participants[identity] = peer;
            peers[peer.handle] = peer;
            remotePlayers[slot] = peer;
            return peer;
        }
        private static EtgMultiplayerPlugin Client()
        {
            return new EtgMultiplayerPlugin { IsClient = true, hosting = false, mySlot = 3 };
        }
        private CoopLife Down(int slot, int deaths)
        {
            CoopLife life = GetCoopLife(slot);
            life.deaths = deaths;
            life.anchor = Vector2.zero;
            life.anchorFloor = hostFloorCounter;
            life.episodeStart = Time.unscaledTime;
            SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
            return life;
        }
        private void Pulse(int rescuer, int target, int death, uint sequence)
        {
            byte[] packet = new byte[24];
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            packet[12] = (byte)target;
            Array.Copy(BitConverter.GetBytes(death), 0, packet, 16, 4);
            AcceptRescuePulse(rescuer, packet);
        }
        private void Step(float seconds)
        {
            Time.unscaledTime += seconds;
            foreach (Peer peer in peers.Values) peer.lastPacketTime = Time.unscaledTime;
            TickHostRescues(seconds);
        }
        private static EtgMultiplayerPlugin RescueHost()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            for (int slot = 1; slot <= 3; slot++) host.Join(Guid.NewGuid(), slot);
            host.Down(1, 1);
            host.Down(2, 1);
            return host;
        }

        private static void ReuseSeat(bool sameIdentity, bool deliverEmpty)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin client = Client();
            Guid identity = Guid.NewGuid();
            Peer old = host.Join(identity, 1);
            CoopLife oldLife = host.Down(1, 7);
            oldLife.lifeRevision = 400;
            oldLife.revivedDeaths = 6;
            oldLife.revival = CoopRevivalKind.HeroSacrifice;
            oldLife.progress = 2f;
            oldLife.rescuer = 0;
            oldLife.ghostSpeed = 9f;
            oldLife.recoveryStart = 18f;
            oldLife.committedPublished = true;
            byte[] delayed = host.BuildCoopLifePacket();
            client.HandleCoopLife(delayed);
            client.remotePlayers[1] = old;
            host.HandlePeerLeaveRequest(old.handle);
            client.RemoveRemotePlayer(1);
            Check(client.coopLives[1].lifeRevision == 400, "client retains old slot watermark on roster removal");
            Check(!host.participants.ContainsKey(identity) && host.NextFreeSlot() == 1, "explicit leave releases reserved slot");
            if (deliverEmpty) client.HandleCoopLife(host.BuildCoopLifePacket());
            Guid replacement = sameIdentity ? identity : Guid.NewGuid();
            host.Join(replacement, host.NextFreeSlot());
            byte[] joined = host.BuildCoopLifePacket();
            client.HandleCoopLife(joined);
            CoopLife observed = client.coopLives[1];
            Check(observed.identity == replacement && observed.lifeRevision == 401 && observed.phase == LifePhaseAlive,
                "reused slot must accept new life above old watermark");
            CoopLife fresh = host.coopLives[1];
            Check(fresh.deaths == 0 && fresh.revivedDeaths == 0 && fresh.reviveFloor == 0 && !fresh.downed
                && fresh.rescuer == -1 && fresh.progress == 0f && fresh.reason == LifeReasonNone
                && fresh.profile == LifeProfileNone && fresh.revival == CoopRevivalKind.Ordinary
                && fresh.anchor.sqrMagnitude == 0f && fresh.anchorFloor == 0 && fresh.ghostSpeed == 0f
                && !fresh.committedPublished && fresh.episodeStart == 0f && fresh.episodeTicks == 0f && fresh.recoveryStart == 0f,
                "release clears every episode field");
            uint watermark = client.receivedCoopLifeRevision;
            client.HandleCoopLife(delayed);
            client.HandleCoopLife(joined);
            Check(object.ReferenceEquals(observed, client.coopLives[1]) && client.receivedCoopLifeRevision == watermark,
                "late and duplicate snapshots cannot restore departed life");
            host.Down(1, 1);
            client.HandleCoopLife(host.BuildCoopLifePacket());
            Check(client.coopLives[1].identity == replacement && client.coopLives[1].deaths == 1
                && client.coopLives[1].lifeRevision == 402 && client.coopLives[1].downed, "new occupant death continues slot ordering");
        }

        private static void TimeoutRetainsSeat()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin client = Client();
            Peer old = host.Join(Guid.NewGuid(), 1);
            CoopLife life = host.Down(1, 5);
            life.lifeRevision = 300;
            client.HandleCoopLife(host.BuildCoopLifePacket());
            old.lastRx = PeerTimeout;
            host.TickPeerMaintenance(0.1f);
            client.RemoveRemotePlayer(1);
            Check(!host.peers.ContainsKey(old.handle) && !host.remotePlayers.ContainsKey(1), "timeout drops connection");
            Check(host.participants[old.participantId] == old && host.NextFreeSlot() == 2, "timeout retains identity and reserved slot");
            Check(object.ReferenceEquals(life, host.coopLives[1]) && life.lifeRevision == 300 && life.deaths == 5 && life.downed,
                "timeout does not reset life or revision");
            host.Join(old.participantId, 1);
            client.HandleCoopLife(host.BuildCoopLifePacket());
            Check(client.coopLives[1].identity == old.participantId && client.coopLives[1].deaths == 5
                && client.coopLives[1].downed, "reconnect receives original downed episode");
        }

        private static void RepeatedRelease()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin client = Client();
            for (int round = 0; round < 4; round++)
            {
                Peer peer = host.Join(Guid.NewGuid(), host.NextFreeSlot());
                host.Down(1, 1);
                client.HandleCoopLife(host.BuildCoopLifePacket());
                Check(client.coopLives[1].lifeRevision == (uint)(2 * round + 1), "successive occupants retain cumulative slot revision");
                host.HandlePeerLeaveRequest(peer.handle);
                client.RemoveRemotePlayer(1);
                client.HandleCoopLife(host.BuildCoopLifePacket());
                Check(client.coopLives[1].identity == Guid.Empty && client.coopLives[1].lifeRevision == (uint)(2 * round + 2)
                    && client.coopLives[1].phase == LifePhaseAlive, "empty slot publishes cleared life with next revision");
            }
        }

        private static void ReorderedSlotRecord()
        {
            EtgMultiplayerPlugin host = RescueHost();
            EtgMultiplayerPlugin client = Client();
            byte[] older = host.BuildCoopLifePacket();
            host.Pulse(0, 1, 1, 1);
            host.Step(0.1f);
            client.HandleCoopLife(host.BuildCoopLifePacket());
            CoopLife latest = client.coopLives[1];
            byte[] mixed = host.BuildCoopLifePacket();
            Array.Copy(older, 16 + CoopLifeRecordSize, mixed, 16 + CoopLifeRecordSize, CoopLifeRecordSize);
            client.HandleCoopLife(mixed);
            Check(object.ReferenceEquals(latest, client.coopLives[1]) && client.coopLifeStaleSlots == 1,
                "older slot record is rejected even inside newer envelope");
        }

        private static void SwitchTarget()
        {
            EtgMultiplayerPlugin host = RescueHost();
            EtgMultiplayerPlugin client = Client();
            host.Pulse(0, 1, 1, 1);
            host.Step(0.1f);
            host.Step(0.1f);
            client.HandleCoopLife(host.BuildCoopLifePacket());
            uint revision = host.coopLives[1].lifeRevision;
            host.coopLifeSendTimer = 9f;
            host.Pulse(0, 2, 1, 2);
            Check(host.coopLives[1].phase == LifePhaseCancelled && host.coopLives[1].lifeRevision == revision + 1
                && host.coopLifeSendTimer == 0f, "switch must publish cancelled old target");
            client.HandleCoopLife(host.BuildCoopLifePacket());
            Check(client.coopLives[1].phase == LifePhaseCancelled && client.coopLives[1].reason == LifeReasonRescuerLost,
                "client receives old target cancellation");
            Near(host.rescueChannels[0].progress, 0f, "new target starts its own timer");
            host.Pulse(0, 1, 1, 1);
            host.Pulse(0, 1, 1, 2);
            Check(host.rescueChannels[0].target == 2, "old and duplicate pulses cannot restore prior target");
            host.Step(0.1f);
            Near(host.coopLives[1].progress, 0f, "cancelled target progress clears on tick");
            Check(host.coopLives[1].rescuer == -1, "cancelled target no longer owns rescuer");
            Near(host.coopLives[2].progress, 0.1f, "new target timer independent");
            Check(host.coopLives[2].phase == LifePhaseReviving, "new target begins revival");
        }

        private static void ReplaceEpisode(bool sameTarget)
        {
            EtgMultiplayerPlugin host = RescueHost();
            host.Pulse(0, 1, 1, 1);
            host.Step(0.1f);
            CoopLife newer = host.Down(1, 2);
            SetLifePhase(newer, LifePhaseReviving, LifeReasonProgress);
            uint revision = newer.lifeRevision;
            host.Pulse(0, sameTarget ? 1 : 2, sameTarget ? 2 : 1, 2);
            Check(newer.phase == LifePhaseReviving && newer.lifeRevision == revision,
                "old channel cancellation cannot mutate newer death episode");
            Near(host.rescueChannels[0].progress, 0f, "replacement episode resets channel progress");
            host.Pulse(0, 1, 1, 1);
            Check(host.rescueChannels[0].death == (sameTarget ? 2 : 1), "late episode pulse does not replace new channel");
        }

        private static void MultipleRescuers()
        {
            EtgMultiplayerPlugin host = RescueHost();
            host.Pulse(0, 1, 1, 1);
            host.Pulse(3, 1, 1, 1);
            host.Step(0.1f);
            Near(host.coopLives[1].progress, 0.1f, "two rescuers do not sum progress");
            RescueChannel continuing = host.rescueChannels[3];
            host.Pulse(0, 2, 1, 2);
            Check(object.ReferenceEquals(continuing, host.rescueChannels[3]), "switch leaves other rescuer channel intact");
            host.Step(0.1f);
            Near(host.coopLives[1].progress, 0.2f, "remaining rescuer continues existing timer");
            Near(host.coopLives[2].progress, 0.1f, "switching rescuer starts independent timer");
            Check(host.coopLives[1].phase == LifePhaseReviving && host.coopLives[1].rescuer == 3,
                "remaining rescuer presents progress after tick");
            host.Pulse(3, 255, 0, 2);
            host.Step(0.1f);
            Check(host.coopLives[1].phase == LifePhaseCancelled && !host.rescueChannels.ContainsKey(3),
                "last rescuer withdrawal cancels original target");
            Check(host.rescueChannels.ContainsKey(0) && host.coopLives[2].phase == LifePhaseReviving,
                "withdrawal leaves unrelated target active");
        }

        private static void HeldPulseAndCommit()
        {
            EtgMultiplayerPlugin host = RescueHost();
            host.Pulse(0, 1, 1, 1);
            host.Pulse(3, 1, 1, 1);
            for (uint sequence = 2; sequence <= 21; sequence++)
            {
                host.Pulse(0, 1, 1, sequence);
                host.Pulse(3, 1, 1, sequence);
                host.Step(0.1f);
            }
            Near(host.coopLives[1].progress, 2f, "held pulses retain progress without stacking rescuers");
            Check(host.coopLives[1].downed, "two rescuers cannot commit before three seconds");
            for (uint sequence = 22; sequence <= 33; sequence++)
            {
                host.Pulse(0, 1, 1, sequence);
                host.Pulse(3, 1, 1, sequence);
                host.Step(0.1f);
            }
            Check(!host.coopLives[1].downed && host.coopLives[1].revivedDeaths == 1
                && host.GetRunStats(0).revives + host.GetRunStats(3).revives == 1, "single commit across concurrent channels");
            EtgMultiplayerPlugin client = Client();
            foreach (byte[] packet in host.sent) client.HandleCoopLife(packet);
            Check(client.coopLives[1].phase == LifePhaseReviveCommitted, "actual commit broadcast reaches receiver");
        }

        private static void IdleClearsProgress()
        {
            EtgMultiplayerPlugin host = RescueHost();
            CoopLife life = host.coopLives[1];
            life.progress = 1.5f;
            life.rescuer = 0;
            uint revision = life.lifeRevision;
            host.TickHostRescues(0.1f);
            Check(life.progress == 0f && life.rescuer == -1, "empty rescue channels still clear stale displayed progress");
            Check(life.lifeRevision == revision && life.phase == LifePhaseDowned && life.deaths == 1,
                "idle rescue tick preserves episode and revision");
            Check(host.rescueChannels.Count == 0 && host.sent.Count == 0, "idle rescue tick creates no channels or broadcasts");
        }

        public static int Main()
        {
            Run("reuse-same-direct", delegate { ReuseSeat(true, false); });
            Run("reuse-other-direct", delegate { ReuseSeat(false, false); });
            Run("reuse-same-empty-snapshot", delegate { ReuseSeat(true, true); });
            Run("reuse-other-empty-snapshot", delegate { ReuseSeat(false, true); });
            Run("timeout-retains-seat", TimeoutRetainsSeat);
            Run("repeated-release", RepeatedRelease);
            Run("reordered-slot-record", ReorderedSlotRecord);
            Run("switch-target", SwitchTarget);
            Run("same-target-new-episode", delegate { ReplaceEpisode(true); });
            Run("old-target-new-episode", delegate { ReplaceEpisode(false); });
            Run("multiple-rescuers", MultipleRescuers);
            Run("held-pulse-single-commit", HeldPulseAndCommit);
            Run("idle-clears-progress", IdleClearsProgress);
            Console.WriteLine("PLAYER_LIFE cases=" + cases + " assertions=" + assertions + " failures=" + failures + " errors=" + errors + " native=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
