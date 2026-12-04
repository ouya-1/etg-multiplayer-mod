using System;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;
using PeerHandle = System.Int32;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public int GetInstanceID() { return instanceId; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public class Transform { public Vector3 position; }
    public class GameObject
    {
        public bool active = true;
        public static GameObject FindGameObjectWithTag(string tag) { return null; }
        public T GetComponent<T>() where T : class { return null; }
        public void SetActive(bool value) { active = value; }
    }
    public class Component : Object
    {
        public readonly GameObject gameObject = new GameObject();
        public readonly Transform transform = new Transform();
    }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator { public class Dungeon { public int BossMasteryTokenItemId = 501; } }
public class PickupObject : Component
{
    public bool IgnoredByRat, ClearIgnoredByRatFlagOnPickup, IsBeingSold, destroyed;
}
public class NPCCellKeyItem : PickupObject { }
public class DebrisObject : Component { }
public class RewardPedestal : Component { }
public class AmmoPickup : PickupObject { public float SpreadAmmoOtherGunsPercent = .3f; }
public class MetronomeItem : PickupObject
{
    public void MidGameSerialize(List<object> data) { }
    public void MidGameDeserialize(List<object> data) { }
}
public class Gun
{
    public int ammo, AdjustedMaxAmmo = 100, reloads;
    public void GainAmmo(int amount) { ammo += amount; }
    public void ForceImmediateReload() { reloads++; }
}
public class PlayerInventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public class PlayerController
{
    public bool IsGhost;
    public readonly PlayerInventory inventory = new PlayerInventory();
    public Gun CurrentGun { get { return inventory.AllGuns[0]; } }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public readonly Dungeon Dungeon = new Dungeon();
    public readonly PlayerController PrimaryPlayer = new PlayerController();
}
public static class PickupObjectDatabase
{
    public static PickupObject GetById(int id) { return id == 600 ? new AmmoPickup() : null; }
}
public class TalkDoerLite { public void SendPlaymakerEvent(string name) { } }
public class SellCellController { public readonly TalkDoerLite SellPitDweller = new TalkDoerLite(); }

namespace EtgMultiplayer
{
    internal sealed class CompatPickupWireMap
    {
        internal const int FirstExternal = 32768;
        internal const byte GroundExternalIdFlag = 128, GroundExternalGunLinkFlag = 64;
        internal readonly ulong CatalogStamp = 42;
        internal int ToWirePickupId(int id, bool gun = false) { return id; }
        internal int FromWirePickupId(int id, bool gun = false) { return id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3, PacketSize = 24, NpcJailKeyId = 392;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255;
        private const float PeerTimeout = 8f;
        private bool IsClient, hosting = true, sessionStarted = true, ClientRecoveryBlocked;
        private bool verboseLogs, clientRecoveryDirty;
        private static EtgMultiplayerPlugin Instance;
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private readonly HashSet<int> durableFixtureGrants = new HashSet<int>();
        private sealed class ClientRecoveryJournal { public readonly List<int> grants = new List<int>(); }
        private sealed class PickupAcquisition { public bool attempted, completed, rejected; }
        private uint pickupAcquisitionGeneration;
        private readonly Dictionary<PickupState, PickupAcquisition> pickupAcquisitions = new Dictionary<PickupState, PickupAcquisition>();
        private int PendingOutcomeWork { get { return deferredPickupOutcomes.Count + pickupOutcomeRecovery.Count; } }
        private bool localDowned, settlementPending, settlementFinalized, ready = true, persist = true, acquire = true;
        private byte mySlot;
        private int myFloor = 4, hostFloorCounter = 4, grants, persistenceCalls, acquisitionCalls, vitalsChecks;
        private readonly List<int> acquiredPickupIds = new List<int>();
        private InvalidOperationException acquisitionFailure;
        private Guid participantId;
        private PeerHandle manualPeer;
        private readonly GameManager manager = new GameManager();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Guid> statsSlotOwners = new Dictionary<int, Guid>();
        private readonly Dictionary<Guid, int> statsLastSentRevision = new Dictionary<Guid, int>();
        private readonly Dictionary<int, object> playerVitals = new Dictionary<int, object>();
        private readonly Dictionary<int, object> vitalsEquipment = new Dictionary<int, object>();
        private readonly HashSet<byte> heartStorageSlots = new HashSet<byte>();
        private readonly Dictionary<int, object> statsTable = new Dictionary<int, object>();
        private readonly Dictionary<int, object> curseBySlot = new Dictionary<int, object>();
        private sealed class CoopLife { public uint lifeRevision; }
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private CoopLife GetCoopLife(int slot)
        {
            CoopLife life;
            return coopLives.TryGetValue(slot, out life) ? life : new CoopLife();
        }
        private readonly Dictionary<int, object> rescueSequences = new Dictionary<int, object>();
        private readonly Dictionary<int, object> finalReadyVitals = new Dictionary<int, object>();
        private readonly Dictionary<Peer, object> hitHistories = new Dictionary<Peer, object>();
        private void RetireActiveItemAnswersForRebind(int slot, Guid incarnation) { }
        private long peerSeatsReleased, pickupRetractConfirmed;
        private long pickupUnregisterIndexed, pickupUnregisterEntriesAvoided, pickupUnregisterFallbacks, pickupUnregisterEntriesScanned;
        private sealed class Peer
        {
            public PeerHandle handle;
            public Guid participantId;
            public int assignedSlot;
            public uint originBinding;
            public float lastRx;
            public bool contentVerified = true;
        }
        private sealed class RainbowLootGroup { }
        private sealed class Delivery { public PeerHandle target; public byte[] packet; }
        private readonly List<Delivery> sent = new List<Delivery>();
        private readonly HashSet<int> publishedPickupIds = new HashSet<int>();
        private bool shareKeyConsumed;
        private static readonly Guid HostOwner = new Guid("00000000-0000-0000-0000-000000000001");
        private static readonly Guid WinnerOwner = new Guid("00000000-0000-0000-0000-000000000002");
        private static readonly Guid TeammateOwner = new Guid("00000000-0000-0000-0000-000000000003");
        private static readonly Guid NewOwner = new Guid("00000000-0000-0000-0000-000000000004");
        private static int checks, failures;
        private static void Check(bool condition, string label)
        { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + label); } }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { byte[] bytes = new byte[16]; Array.Copy(packet, offset, bytes, 0, 16); return new Guid(bytes); }
        private void LogBoth(string message) { }
        private void ReleaseSteamParticipant(Guid identity) { }
        private void InvalidatePingSlot(int slot) { }
        private void AlignSharedPickup(NetPickup entry) { }
        private static void DetachPickupInteraction(PickupObject pickup) { }
        private void RetirePedestalView(NetPickup entry) { }
        private void CommitNpcRewardPickup(PickupObject pickup) { }
        private void CommitRainbowChoice(NetPickup entry) { }
        private bool ClaimIsInReach(int slot, NetPickup entry) { return true; }
        private void TracePedestalClaim(int slot, NetPickup entry, string phase) { }
        private bool LocalVitalsReady() { vitalsChecks++; return ready; }
        private void FlushRecoveryFixture()
        {
            if (!IsClient || !clientRecoveryDirty || ClientRecoveryBlocked) return;
            clientRecoveryDirty = false;
            if (!durableFixtureGrants.SetEquals(completedPickupGrants))
            {
                persistenceCalls++;
                if (!persist) return;
                durableFixtureGrants.Clear();
                durableFixtureGrants.UnionWith(completedPickupGrants);
            }
            ClientRecoveryJournal journal = new ClientRecoveryJournal();
            journal.grants.AddRange(durableFixtureGrants);
            AcknowledgeDurablePickupGrants(journal);
        }
        private void ResetFixtureSession()
        {
            ResetPickupSession();
            clientRecoveryDirty = false;
            durableFixtureGrants.Clear();
        }
        private bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player)
        {
            acquisitionCalls++;
            if (acquisitionFailure != null)
            {
                InvalidOperationException failure = acquisitionFailure;
                acquisitionFailure = null;
                throw failure;
            }
            if (!acquire) return false;
            grants++;
            acquiredPickupIds.Add(state.pickupId);
            return true;
        }
        private static void DestroyGroundPickup(PickupObject pickup, string reason)
        { if (pickup != null) { pickup.destroyed = true; pickup.gameObject.SetActive(false); } }
        private void SendRunPacket(byte[] packet, PeerHandle target) { sent.Add(new Delivery { target = target, packet = packet }); }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { SendRunPacket(packet, target); }
        private void BroadcastRunPacket(byte[] packet)
        {
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout) SendRunPacket(packet, peer.handle);
        }
        private void TickNpcRewardDelivery() { }
        private void TickPedestalViews() { }
        private bool sampleHostPickups;
        private readonly List<int> sampledPickupIds = new List<int>();
        private bool CanCreateEnemyDummies() { return sampleHostPickups; }
        private void TickPendingDropRetracts() { }
        private void TickPendingDrops()
        { if (pendingDrops.Count != 0) throw new InvalidOperationException("Unexpected pending drop"); }
        private void DrainPendingPickupSpawns() { }
        private void SendPickupClaim(NetPickup entry) { throw new InvalidOperationException("Unexpected client claim retry"); }
        private void SendPickupShare(NetPickup entry) { throw new InvalidOperationException("Unexpected client share retry"); }
        private void PublishPickupDefinition(NetPickup entry) { sampledPickupIds.Add(entry.netId); }
        private void ClearPedestalViews() { }
        private void ClearPickupAcquisitions() { pickupAcquisitions.Clear(); }
        private void ClearWorldLootState() { }
        private void ResetPersonalLootRunHistory() { }
        private void ResetHeartStorageSlot(byte slot) { heartStorageSlots.Remove(slot); }
        private void ResetNpcRewardOrigins() { }

        private static EtgMultiplayerPlugin Endpoint(Guid identity, byte slot)
        {
            EtgMultiplayerPlugin endpoint = new EtgMultiplayerPlugin {
                participantId = identity, mySlot = slot, IsClient = slot != 0, hosting = slot == 0 };
            endpoint.manager.PrimaryPlayer.inventory.AllGuns.Add(new Gun());
            endpoint.manager.PrimaryPlayer.inventory.AllGuns.Add(new Gun { AdjustedMaxAmmo = 80 });
            return endpoint;
        }
        private void Activate() { GameManager.Instance = manager; Instance = this; }
        private Peer Join(Guid identity, int slot, int handle, bool retainSeat)
        {
            Peer peer = new Peer { participantId = identity, assignedSlot = slot, handle = handle, originBinding = (uint)handle };
            peers[handle] = peer;
            if (retainSeat) participants[identity] = peer;
            return peer;
        }
        private static EtgMultiplayerPlugin Host()
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin host = Endpoint(HostOwner, 0);
            host.Join(WinnerOwner, 1, 11, true);
            host.Join(TeammateOwner, 2, 22, true);
            host.Activate();
            return host;
        }
        private NetPickup Reward(int id, bool spread)
        {
            NetPickup entry = new NetPickup { netId = id, owner = WinnerOwner,
                pickupObjectId = spread ? 600 : 100, pickup = new PickupObject(),
                state = new PickupState { pickupId = spread ? 600 : 100, kind = spread ? (byte)4 : (byte)2,
                    uses = spread ? 2 : 0 }, position = new Vector2(3, 5) };
            TrackPickup(entry);
            return entry;
        }
        private byte[] LastPacket(int target, byte type)
        {
            for (int index = sent.Count - 1; index >= 0; index--)
                if (sent[index].target == target && sent[index].packet[4] == type) return sent[index].packet;
            throw new InvalidOperationException("Missing packet target=" + target + " type=" + type);
        }
        private int CountPackets(int target, byte type)
        {
            int count = 0;
            foreach (Delivery delivery in sent) if (delivery.target == target && delivery.packet[4] == type) count++;
            return count;
        }
        private void Tick()
        { Activate(); Time.unscaledTime += 1f; TickSharedPickups(1f); FlushRecoveryFixture(); }
        private void Receive(byte[] packet)
        {
            Activate();
            Check(IsCompletePickupStatePacket(packet), "outcome packet has complete product wire shape");
            HandlePickupRemove(packet);
            Tick();
        }
        private byte[] QueueRemoval(int id, PickupState state, Guid winner, byte slot)
        {
            Activate();
            byte[] packet = BuildPickupMessage(MsgPickupRemove, id, state, new Vector2(3, 5), winner, slot);
            Check(IsCompletePickupStatePacket(packet), "queued outcome has complete product wire shape");
            HandlePickupRemove(packet);
            return packet;
        }
        private static void Ack(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, Peer peer, int id)
        {
            byte[] packet = client.LastPacket(0, MsgPickupAck);
            Check(BitConverter.ToInt32(packet, 8) == id, "client ACK names the actual completed outcome");
            host.HandlePickupAck(packet, peer.handle);
            Check(host.pickupOutcomes[id].acknowledged.Contains(peer.participantId), "host records ACK for current peer identity");
            int before = host.CountPackets(peer.handle, MsgPickupRemove);
            host.Tick();
            Check(host.CountPackets(peer.handle, MsgPickupRemove) == before, "acknowledged identity stops periodic terminal retries");
        }
        private static void ExplicitLeaveAndRejoin()
        {
            EtgMultiplayerPlugin host = Host();
            NetPickup entry = host.Reward(101, false);
            host.HandlePickupClaim(BuildPickupControl(MsgPickupClaim, 101), 11);
            PickupOutcome outcome = host.pickupOutcomes[101];
            byte[] original = outcome.packet;
            Check(entry.claimed && !host.netPickupsById.ContainsKey(101) && outcome.winner == WinnerOwner,
                "real host claim commits the winner before departure");
            EtgMultiplayerPlugin winner = Endpoint(WinnerOwner, 1);
            winner.Receive(host.LastPacket(11, MsgPickupRemove));
            Check(winner.grants == 1, "original winner receives one equipment grant");
            Ack(host, winner, host.peers[11], 101);
            Peer departed = host.peers[11];
            host.peers.Remove(11);
            host.ReleaseDepartedSeat(departed, "explicit-leave");
            Check(!host.participants.ContainsKey(WinnerOwner) && !outcome.acknowledged.Contains(WinnerOwner),
                "explicit departure releases the seat and previous ACK");
            winner.ResetFixtureSession();
            Peer rejoined = host.Join(WinnerOwner, 1, 33, true);
            host.Activate();
            host.HandlePickupClaim(BuildPickupControl(MsgPickupClaim, 101), rejoined.handle);
            byte[] removal = host.LastPacket(33, MsgPickupRemove);
            winner.Activate();
            NetPickup groundCopy = winner.Reward(101, false);
            int groundObjectId = groundCopy.pickup.GetInstanceID();
            Check(winner.netPickupsById[101] == groundCopy && winner.netPickupsByObject[groundObjectId] == groundCopy
                && !groundCopy.pickup.destroyed && groundCopy.pickup.gameObject.active,
                "rejoined client tracks a live ground copy before the ineligible terminal");
            winner.Receive(removal);
            Check(!winner.netPickupsById.ContainsKey(101) && !winner.netPickupsByObject.ContainsKey(groundObjectId)
                && groundCopy.groundObjectId == 0,
                "ineligible terminal unregisters the ground copy from both client indexes");
            Check(groundCopy.pickup.destroyed && !groundCopy.pickup.gameObject.active
                && winner.PendingOutcomeWork == 0,
                "ineligible terminal destroys and hides the tracked client ground copy");
            Check(winner.grants == 1 && winner.completedPickupGrants.Contains(101),
                "explicit leave same Guid rejoin does not regain the old equipment after grant reset");
            Check(removal[22] == 255 && ReadParticipantId(removal, 24) == Guid.Empty,
                "departed winner receives a terminal with no grant recipient");
            Check(outcome.packet == original && outcome.winner == WinnerOwner && outcome.slot == 1
                && original[22] == 1 && ReadParticipantId(original, 24) == WinnerOwner,
                "recipient filtering preserves authoritative winner slot and original packet");
            host.Tick();
            byte[] periodic = host.LastPacket(33, MsgPickupRemove);
            Check(ReferenceEquals(removal, periodic), "ordinary filtered removal packet is reused on periodic retry");
            winner.Receive(periodic);
            Check(winner.grants == 1, "filtered terminal replay remains grant-free after completion");
            Ack(host, winner, rejoined, 101);
        }

        private static void SpreadAudience()
        {
            EtgMultiplayerPlugin host = Host();
            host.HandlePickupClaim(BuildPickupControl(MsgPickupClaim, host.Reward(102, true).netId), 11);
            PickupOutcome outcome = host.pickupOutcomes[102];
            Check(host.manager.PrimaryPlayer.CurrentGun.ammo == 0 && host.manager.PrimaryPlayer.CurrentGun.reloads == 0,
                "host observing a remote spread pickup keeps its own ammo");
            EtgMultiplayerPlugin teammate = Endpoint(TeammateOwner, 2);
            teammate.Receive(host.LastPacket(22, MsgPickupRemove));
            Check(teammate.manager.PrimaryPlayer.inventory.AllGuns[0].ammo == 0
                && teammate.manager.PrimaryPlayer.inventory.AllGuns[1].ammo == 0
                && teammate.manager.PrimaryPlayer.CurrentGun.reloads == 0 && teammate.grants == 0,
                "original teammate receives only the terminal without ammo or reload");
            Ack(host, teammate, host.peers[22], 102);
            Peer departed = host.peers[22];
            host.peers.Remove(22);
            host.ReleaseDepartedSeat(departed, "explicit-leave");
            Peer replacement = host.Join(NewOwner, 2, 44, true);
            host.Tick();
            byte[] removal = host.LastPacket(44, MsgPickupRemove);
            EtgMultiplayerPlugin newcomer = Endpoint(NewOwner, 2);
            newcomer.Receive(removal);
            Check(newcomer.manager.PrimaryPlayer.CurrentGun.ammo == 0 && newcomer.manager.PrimaryPlayer.CurrentGun.reloads == 0
                && newcomer.grants == 0, "new Guid reusing a slot does not receive old spread ammo");
            host.Activate();
            host.HandlePickupClaim(BuildPickupControl(MsgPickupClaim, 102), 44);
            Check(ReferenceEquals(removal, host.LastPacket(44, MsgPickupRemove)),
                "duplicate claim and periodic sweep share the cached no-grant removal");
            newcomer.Receive(host.LastPacket(44, MsgPickupRemove));
            Ack(host, newcomer, replacement, 102);
            Peer returning = host.Join(TeammateOwner, 3, 55, true);
            host.Tick();
            byte[] returningPacket = host.LastPacket(returning.handle, MsgPickupRemove);
            EtgMultiplayerPlugin returned = Endpoint(TeammateOwner, 3);
            returned.Receive(returningPacket);
            Check(returned.manager.PrimaryPlayer.CurrentGun.ammo == 0 && returned.manager.PrimaryPlayer.CurrentGun.reloads == 0,
                "explicitly departed teammate rejoining another slot cannot recover old spread");
            Check(ReferenceEquals(removal, returningPacket), "different ineligible identities reuse one cached removal");
            Check(outcome.winner == WinnerOwner && outcome.packet[22] == 1 && ReadParticipantId(outcome.packet, 24) == WinnerOwner,
                "spread audience changes leave the original outcome immutable");
        }

        private static void NaturalDisconnectRecovery()
        {
            foreach (bool spread in new[] { false, true })
            {
                EtgMultiplayerPlugin host = Host();
                Guid identity = spread ? TeammateOwner : WinnerOwner;
                int slot = spread ? 2 : 1, handle = spread ? 22 : 11;
                Peer disconnected = host.peers[handle];
                host.peers.Remove(handle);
                disconnected.lastRx = PeerTimeout + 1;
                host.Activate();
                host.CommitHostPickup(host.Reward(103, spread), 1);
                Check(host.participants.ContainsKey(identity), "natural disconnect retains the original participant seat");
                Peer returned = host.Join(identity, slot, 66, true);
                host.Tick();
                byte[] packet = host.LastPacket(66, MsgPickupRemove);
                Check(ReferenceEquals(packet, host.pickupOutcomes[103].packet),
                    "retained disconnected participant receives the original eligible packet");
                EtgMultiplayerPlugin client = Endpoint(identity, (byte)slot);
                client.ready = false;
                client.persist = false;
                client.Receive(packet);
                if (!spread)
                {
                    Check(client.grants == 0 && !client.completedPickupGrants.Contains(103)
                        && client.CountPackets(0, MsgPickupAck) == 0,
                        "unready retained winner waits without granting or acknowledging");
                    client.ready = true;
                    client.Tick();
                    Check(client.grants == 1, "retained winner resumes unfinished grant through the client tick");
                }
                else Check(client.manager.PrimaryPlayer.CurrentGun.ammo == 0 && client.manager.PrimaryPlayer.CurrentGun.reloads == 0,
                    "retained disconnected teammate completes terminal without spread benefit");
                Check(client.completedPickupGrants.Contains(103) && client.CountPackets(0, MsgPickupAck) == 0,
                    "completed benefit with failed persistence does not send a premature ACK");
                client.persist = true;
                client.Receive(packet);
                Check(spread ? client.manager.PrimaryPlayer.CurrentGun.reloads == 0 : client.grants == 1,
                    "natural reconnect duplicate terminal does not repeat completed benefit");
                Ack(host, client, returned, 103);
            }
        }

        private static void SaleAndNoWinner()
        {
            EtgMultiplayerPlugin host = Host();
            SellPickupPresentation sale = new SellPickupPresentation { id = 104, owner = WinnerOwner };
            sale.recipients.Add(host.peers[11].originBinding);
            host.sellPickupPresentations[104] = sale;
            host.CommitHostPickup(host.Reward(104, true), 255);
            byte[] marked = host.LastPacket(11, MsgPickupRemove);
            byte[] original = host.pickupOutcomes[104].packet;
            Check(marked[23] == 1 && marked[22] == 255 && BitConverter.ToUInt16(marked, 5) == host.hostFloorCounter
                && IsCompletePickupStatePacket(marked), "sale recipient keeps marker byte23 floor and valid terminal shape");
            Check(original[23] == 0 && BitConverter.ToUInt16(original, 5) == 0 && ReadParticipantId(original, 24) == Guid.Empty,
                "sale decoration leaves the cached authoritative packet unchanged");
            Check(host.LastPacket(22, MsgPickupRemove)[23] == 0, "non-sale audience keeps an unmarked terminal");
            EtgMultiplayerPlugin client = Endpoint(WinnerOwner, 1);
            client.Activate();
            client.HandlePickupRemove(marked);
            Check(client.sellPickupRemovals.ContainsKey(104) && !client.pickupOutcomes.ContainsKey(104),
                "actual sale removal waits for its presentation completion");
            client.sellPickupPresentations[104] = new SellPickupPresentation {
                id = 104, owner = WinnerOwner, beginAcknowledged = true, displayScale = 0 };
            client.Receive(marked);
            Check(client.grants == 0 && client.manager.PrimaryPlayer.CurrentGun.reloads == 0 && client.completedPickupGrants.Contains(104)
                && !client.sellPickupRemovals.ContainsKey(104), "slot255 sale terminal finishes and ACKs without equipment or spread");
            Ack(host, client, host.peers[11], 104);
            Peer newcomer = host.Join(NewOwner, 3, 77, true);
            sale.recipients.Add(newcomer.originBinding);
            host.Tick();
            byte[] filteredSale = host.LastPacket(77, MsgPickupRemove);
            Check(filteredSale[23] == 1 && filteredSale[22] == 255 && BitConverter.ToUInt16(filteredSale, 5) == 4,
                "ineligible sale audience preserves marker and floor after grant filtering");
            EtgMultiplayerPlugin laterFloor = Endpoint(NewOwner, 3);
            laterFloor.myFloor = 5;
            laterFloor.Receive(filteredSale);
            Check(laterFloor.grants == 0 && laterFloor.manager.PrimaryPlayer.CurrentGun.reloads == 0
                && laterFloor.sellPickupRemovals.Count == 0 && laterFloor.completedPickupGrants.Contains(104),
                "old-floor sale terminal bypasses presentation wait and produces no benefit");
            Check(host.manager.PrimaryPlayer.CurrentGun.reloads == 0, "slot255 does not apply spread on the host");
        }

        private static void CrossFloorEligibility()
        {
            foreach (bool spread in new[] { false, true })
            {
                EtgMultiplayerPlugin host = Host();
                Guid identity = spread ? TeammateOwner : WinnerOwner;
                int slot = spread ? 2 : 1, handle = spread ? 22 : 11;
                Peer disconnected = host.peers[handle];
                host.peers.Remove(handle);
                disconnected.lastRx = PeerTimeout + 1;
                NetPickup entry = host.Reward(105, spread);
                host.CommitHostPickup(entry, 1);
                host.ClearPickupState();
                host.hostFloorCounter = 5;
                Peer returned = host.Join(identity, slot, 66, true);
                host.Tick();
                Check(host.LastPacket(returned.handle, MsgPickupRemove) == host.pickupOutcomes[105].packet,
                    "natural recovery keeps the original outcome packet across a floor change");
                EtgMultiplayerPlugin client = Endpoint(identity, (byte)slot);
                client.myFloor = 5;
                if (!spread) client.ready = false;
                client.Receive(host.LastPacket(returned.handle, MsgPickupRemove));
                if (!spread)
                {
                    Check(client.grants == 0 && !client.completedPickupGrants.Contains(105),
                        "natural cross-floor winner waits for the unfinished equipment grant");
                    client.ready = true;
                    client.Tick();
                    Check(client.grants == 1 && client.completedPickupGrants.Contains(105),
                        "natural cross-floor winner resumes the unfinished equipment grant");
                }
                else
                    Check(client.manager.PrimaryPlayer.CurrentGun.reloads == 0 && client.manager.PrimaryPlayer.CurrentGun.ammo == 0,
                        "natural cross-floor teammate completes terminal without spread benefit");
                int grants = client.grants;
                int reloads = client.manager.PrimaryPlayer.CurrentGun.reloads;
                client.Receive(host.LastPacket(returned.handle, MsgPickupRemove));
                Check(client.grants == grants && client.manager.PrimaryPlayer.CurrentGun.reloads == reloads,
                    "natural cross-floor duplicate does not repeat the unfinished benefit");
                Ack(host, client, returned, 105);
            }

            foreach (bool spread in new[] { false, true })
            foreach (bool sameIdentity in new[] { true, false })
            {
                EtgMultiplayerPlugin host = Host();
                Guid originalIdentity = spread ? TeammateOwner : WinnerOwner;
                int slot = spread ? 2 : 1, handle = spread ? 22 : 11;
                string label = "cross-floor explicit departure " + (sameIdentity ? "same" : "new")
                    + " identity " + (spread ? "spread" : "equipment") + " ";
                NetPickup entry = host.Reward(105, spread);
                host.CommitHostPickup(entry, 1);
                byte[] original = host.pickupOutcomes[105].packet;
                Peer departed = host.peers[handle];
                host.peers.Remove(handle);
                host.ReleaseDepartedSeat(departed, "explicit-leave");
                Check(!host.participants.ContainsKey(originalIdentity), label + "releases the original seat");
                host.ClearPickupState();
                host.hostFloorCounter = 5;
                Guid identity = sameIdentity ? originalIdentity : NewOwner;
                Peer rejoined = host.Join(identity, slot, sameIdentity ? 77 : 88, true);
                host.Tick();
                byte[] packet = host.LastPacket(rejoined.handle, MsgPickupRemove);
                Check(packet[22] == 255 && ReadParticipantId(packet, 24) == Guid.Empty,
                    label + "re-entry receives slot255");
                EtgMultiplayerPlugin client = Endpoint(identity, (byte)slot);
                client.myFloor = 5;
                client.Receive(packet);
                Check(client.grants == 0 && client.manager.PrimaryPlayer.CurrentGun.reloads == 0
                    && client.manager.PrimaryPlayer.CurrentGun.ammo == 0 && client.completedPickupGrants.Contains(105),
                    label + "receives no old benefit and completes removal");
                Check(host.pickupOutcomes[105].packet == original && original[22] == 1
                    && ReadParticipantId(original, 24) == WinnerOwner,
                    label + "preserves the original winner packet");
                Ack(host, client, rejoined, 105);
            }
        }

        private static void FirstSendAndUnadmittedPeer()
        {
            EtgMultiplayerPlugin host = Host();
            Peer bare = host.Join(Guid.Empty, 0, 88, false);
            bare.contentVerified = false;
            host.CommitHostPickup(host.Reward(106, true), 1);
            Check(host.CountPackets(88, MsgPickupRemove) == 0,
                "bare peer without validated identity and slot is excluded from initial terminals");
            Check(host.LastPacket(11, MsgPickupRemove) == host.pickupOutcomes[106].packet
                && host.LastPacket(22, MsgPickupRemove) == host.pickupOutcomes[106].packet,
                "initial commit sends the eligible original packet to both established peers");
            host.peers.Remove(bare.handle);
            Peer newcomer = host.Join(NewOwner, 3, 88, true);
            host.Tick();
            EtgMultiplayerPlugin client = Endpoint(NewOwner, 3);
            client.Receive(host.LastPacket(newcomer.handle, MsgPickupRemove));
            Check(client.manager.PrimaryPlayer.CurrentGun.reloads == 0 && client.manager.PrimaryPlayer.CurrentGun.ammo == 0,
                "peer admitted after commit cannot acquire an earlier spread entitlement");
        }

        private static void BurstUsesOneFrameBudget()
        {
            EtgMultiplayerPlugin client = Endpoint(WinnerOwner, 1);
            List<byte[]> packets = new List<byte[]>();
            for (int index = 0; index < 7; index++)
            {
                byte[] packet = client.QueueRemoval(200 + index,
                    new PickupState { pickupId = 1200 + index, kind = 2 }, WinnerOwner, 1);
                packets.Add(packet);
                client.HandlePickupRemove(packet);
            }
            Check(client.acquisitionCalls == 0 && client.persistenceCalls == 0
                && client.CountPackets(0, MsgPickupAck) == 0 && client.deferredPickupOutcomes.Count == 7,
                "budget burst receive and duplicate remove defer all seven unique outcomes");
            for (int frame = 0; frame < 4; frame++)
            {
                int attempts = client.acquisitionCalls, persisted = client.persistenceCalls;
                client.Tick();
                int expected = Math.Min(2, 7 - frame * 2);
                Check(client.acquisitionCalls - attempts == expected && client.persistenceCalls - persisted == (expected > 0 ? 1 : 0)
                    && client.completedPickupGrants.Count == Math.Min(7, (frame + 1) * 2),
                    "budget burst tick " + frame + " completes only its two-outcome allowance");
                Check(client.deferredPickupOutcomes.Count == 7 - client.completedPickupGrants.Count,
                    "budget burst tick " + frame + " keeps every unfinished outcome reachable");
            }
            bool allGranted = true;
            for (int index = 0; index < 7; index++)
                allGranted &= client.completedPickupGrants.Contains(200 + index)
                    && client.acquiredPickupIds.Contains(1200 + index);
            Check(allGranted && client.grants == 7 && client.CountPackets(0, MsgPickupAck) == 7,
                "budget burst grants and acknowledges every unique outcome once");
            foreach (byte[] packet in packets) client.HandlePickupRemove(packet);
            int persistenceAfterDuplicates = client.persistenceCalls;
            client.Tick();
            Check(client.acquisitionCalls == 7 && client.grants == 7 && client.deferredPickupOutcomes.Count == 0
                && client.persistenceCalls == persistenceAfterDuplicates,
                "budget burst completed duplicates never restart acquisition or leave queued work");
        }

        private static void BlockedQueueRecoversWithinBudget()
        {
            foreach (string blocker in new[] { "not-ready", "downed", "settling", "settled", "slot-zero", "recovery" })
            {
                EtgMultiplayerPlugin client = Endpoint(WinnerOwner, 1);
                client.ready = blocker != "not-ready";
                client.localDowned = blocker == "downed";
                client.settlementPending = blocker == "settling";
                client.settlementFinalized = blocker == "settled";
                client.mySlot = blocker == "slot-zero" ? (byte)0 : (byte)1;
                client.ClientRecoveryBlocked = blocker == "recovery";
                List<byte[]> packets = new List<byte[]>();
                for (int index = 0; index < 7; index++)
                    packets.Add(client.QueueRemoval(300 + index,
                        new PickupState { pickupId = 1300 + index, kind = 2 }, WinnerOwner, 1));
                bool bounded = true, queueStable = true;
                for (int frame = 0; frame < 128; frame++)
                {
                    int checksBefore = client.vitalsChecks;
                    client.Tick();
                    bounded &= client.vitalsChecks - checksBefore <= 2;
                    if (frame == 64)
                        foreach (byte[] packet in packets) client.HandlePickupRemove(packet);
                    queueStable &= client.PendingOutcomeWork == 7;
                }
                string label = "budget blocked " + blocker + " ";
                Check(bounded, label + "attempts at most two finishes per tick throughout the wait");
                Check(queueStable, label + "128 ticks and duplicate removes retain exactly seven queue positions");
                Check(client.grants == 0 && client.acquisitionCalls == 0 && client.persistenceCalls == 0
                    && client.completedPickupGrants.Count == 0 && client.CountPackets(0, MsgPickupAck) == 0,
                    label + "does not acquire complete persist or ACK while blocked");
                client.ready = true;
                client.localDowned = client.settlementPending = client.settlementFinalized = client.ClientRecoveryBlocked = false;
                client.mySlot = 1;
                if (blocker == "recovery")
                {
                    client.Tick();
                    Check(client.grants == 0 && client.deferredPickupOutcomes.Count == 0 && client.PendingOutcomeWork == 7,
                        label + "first unblocked tick parks expired visuals without losing the seven results");
                }
                for (int frame = 0; frame < 4; frame++)
                {
                    int attempts = client.acquisitionCalls;
                    client.Tick();
                    Check(client.acquisitionCalls - attempts == Math.Min(2, 7 - frame * 2),
                        label + "recovery tick " + frame + " uses at most two acquisitions");
                }
                bool allGranted = true;
                for (int index = 0; index < 7; index++)
                    allGranted &= client.completedPickupGrants.Contains(300 + index)
                        && client.acquiredPickupIds.Contains(1300 + index);
                Check(allGranted && client.grants == 7 && client.CountPackets(0, MsgPickupAck) == 7
                    && client.PendingOutcomeWork == 0,
                    label + "recovery reaches every original outcome once and empties the queue");
            }
        }

        private static void AcquisitionFailureKeepsOneRetry()
        {
            EtgMultiplayerPlugin client = Endpoint(WinnerOwner, 1);
            client.acquire = false;
            List<byte[]> packets = new List<byte[]>();
            for (int index = 0; index < 7; index++)
                packets.Add(client.QueueRemoval(400 + index,
                    new PickupState { pickupId = 1400 + index, kind = 2 }, WinnerOwner, 1));
            bool bounded = true, queueStable = true;
            for (int frame = 0; frame < 128; frame++)
            {
                int attempts = client.acquisitionCalls;
                client.Tick();
                bounded &= client.acquisitionCalls - attempts <= 2;
                if (frame == 64)
                    foreach (byte[] packet in packets) client.HandlePickupRemove(packet);
                queueStable &= client.PendingOutcomeWork == 7;
            }
            Check(bounded && client.acquisitionCalls > 0,
                "budget acquire-false retries real acquisition with at most two attempts each tick");
            Check(queueStable && client.grants == 0 && client.completedPickupGrants.Count == 0
                && client.persistenceCalls == 0 && client.CountPackets(0, MsgPickupAck) == 0,
                "budget acquire-false keeps seven unique retries without granting or acknowledging");
            client.acquire = true;
            for (int frame = 0; frame < 4; frame++)
            {
                int attempts = client.acquisitionCalls, grantsBefore = client.grants;
                client.Tick();
                int expected = Math.Min(2, 7 - frame * 2);
                Check(client.acquisitionCalls - attempts == expected && client.grants - grantsBefore == expected,
                    "budget acquire-false recovery tick " + frame + " grants only its two-outcome allowance");
            }
            bool allGranted = true;
            for (int index = 0; index < 7; index++)
                allGranted &= client.completedPickupGrants.Contains(400 + index)
                    && client.acquiredPickupIds.Contains(1400 + index);
            Check(allGranted && client.grants == 7 && client.PendingOutcomeWork == 0
                && client.CountPackets(0, MsgPickupAck) == 7,
                "budget acquire-false recovery grants every previously failed outcome exactly once");
        }

        private static void AcquisitionExceptionPreservesRetry()
        {
            EtgMultiplayerPlugin client = Endpoint(WinnerOwner, 1);
            InvalidOperationException expected = new InvalidOperationException("Simulated acquisition boundary failure");
            client.acquisitionFailure = expected;
            client.QueueRemoval(900, new PickupState { pickupId = 1900, kind = 2 }, WinnerOwner, 1);
            InvalidOperationException propagated = null;
            try { client.Tick(); }
            catch (InvalidOperationException error) { propagated = error; }
            Check(ReferenceEquals(propagated, expected) && client.acquisitionCalls == 1,
                "budget acquire-exception simulated boundary exception propagates out of the real tick");
            Check(client.grants == 0 && client.acquiredPickupIds.Count == 0 && client.persistenceCalls == 0
                && !client.completedPickupGrants.Contains(900) && client.CountPackets(0, MsgPickupAck) == 0
                && client.deferredPickupOutcomes.Count == 1,
                "budget acquire-exception keeps one unfinished retry without benefit persistence or ACK");
            client.Tick();
            Check(client.acquisitionCalls == 2 && client.grants == 1 && client.acquiredPickupIds.Count == 1
                && client.acquiredPickupIds[0] == 1900 && client.completedPickupGrants.Contains(900)
                && client.persistenceCalls == 1 && client.deferredPickupOutcomes.Count == 0
                && client.CountPackets(0, MsgPickupAck) == 1,
                "budget acquire-exception next tick completes the original outcome once without redelivery");
            bool correctAck = false;
            foreach (Delivery delivery in client.sent)
                if (delivery.target == 0 && delivery.packet[4] == MsgPickupAck
                    && BitConverter.ToInt32(delivery.packet, 8) == 900) correctAck = true;
            Check(correctAck, "budget acquire-exception recovery ACK identifies the original outcome");
            client.Tick();
            Check(client.acquisitionCalls == 2 && client.grants == 1 && client.persistenceCalls == 1
                && client.CountPackets(0, MsgPickupAck) == 1 && client.deferredPickupOutcomes.Count == 0,
                "budget acquire-exception completed retry leaves no repeated acquisition or ACK work");
        }

        private static void FutureJailKeyRemainsReachable()
        {
            foreach (int destinationFloor in new[] { 5, 6 })
            {
                EtgMultiplayerPlugin client = Endpoint(WinnerOwner, 1);
                for (int index = 0; index < 3; index++)
                {
                    PickupState key = new PickupState { pickupId = NpcJailKeyId, kind = 4 };
                    key.extra.Add(5);
                    client.QueueRemoval(500 + index, key, WinnerOwner, 1);
                }
                client.QueueRemoval(503, new PickupState { pickupId = 1503, kind = 2 }, WinnerOwner, 1);
                bool queueRetained = true;
                for (int frame = 0; frame < 8; frame++)
                {
                    client.Tick();
                    queueRetained &= client.deferredPickupOutcomes.Count == 4 - client.completedPickupGrants.Count;
                }
                Check(queueRetained && client.deferredPickupOutcomes.Count == 3
                    && client.completedPickupGrants.Contains(503) && client.grants == 1
                    && !client.acquiredPickupIds.Contains(NpcJailKeyId),
                    "budget future-jail retains all future keys while a later ready outcome progresses");
                client.myFloor = destinationFloor;
                for (int frame = 0; frame < 2; frame++)
                {
                    int persisted = client.persistenceCalls, attempts = client.acquisitionCalls;
                    client.Tick();
                    int expected = Math.Min(2, 3 - frame * 2);
                    Check(client.persistenceCalls - persisted == (expected > 0 ? 1 : 0)
                        && client.acquisitionCalls - attempts == (destinationFloor == 5 ? expected : 0),
                        "budget future-jail floor " + destinationFloor + " tick " + frame + " respects the finish budget");
                }
                Check(client.completedPickupGrants.Contains(500) && client.completedPickupGrants.Contains(501)
                    && client.completedPickupGrants.Contains(502) && client.CountPackets(0, MsgPickupAck) == 4
                    && client.deferredPickupOutcomes.Count == 0 && client.grants == (destinationFloor == 5 ? 4 : 1),
                    "budget future-jail floor " + destinationFloor + " finishes retained keys without granting stale keys");
            }
        }

        private static void PersistenceFailureRetriesOnlyAcknowledgement()
        {
            foreach (bool spread in new[] { false, true })
            {
                EtgMultiplayerPlugin host = Host();
                EtgMultiplayerPlugin client = Endpoint(spread ? TeammateOwner : WinnerOwner, spread ? (byte)2 : (byte)1);
                Peer recipient = host.peers[spread ? 22 : 11];
                client.persist = false;
                List<byte[]> packets = new List<byte[]>();
                for (int index = 0; index < 5; index++)
                {
                    NetPickup entry = host.Reward(600 + index, spread);
                    entry.state.pickupId = entry.pickupObjectId = spread ? 600 : 1600 + index;
                    host.CommitHostPickup(entry, 1);
                    packets.Add(host.LastPacket(recipient.handle, MsgPickupRemove));
                }
                client.Activate();
                foreach (byte[] packet in packets) client.HandlePickupRemove(packet);
                string label = "budget persistence " + (spread ? "spread" : "equipment") + " ";
                bool bounded = true;
                for (int frame = 0; frame < 3; frame++)
                {
                    int persisted = client.persistenceCalls;
                    client.Tick();
                    bounded &= client.persistenceCalls - persisted <= 1;
                    if (frame == 0)
                    {
                        client.ClearPickupState();
                        Check(client.completedPickupGrants.Count == 2 && client.deferredPickupOutcomes.Count == 0 && client.PendingOutcomeWork == 3
                            && client.CountPackets(0, MsgPickupAck) == 0,
                            label + "same-floor clear retains completed grants and the three unprocessed outcomes");
                    }
                }
                Check(bounded && client.completedPickupGrants.Count == 5 && client.CountPackets(0, MsgPickupAck) == 0
                    && client.persistenceCalls == 3 && client.PendingOutcomeWork == 0 && client.pendingRecoveryPickupAcks.Count == 5,
                    label + "failed persistence withholds ACK after bounded grants without requeueing completed outcomes");
                Check(spread ? client.manager.PrimaryPlayer.CurrentGun.reloads == 0 && client.manager.PrimaryPlayer.CurrentGun.ammo == 0
                    && client.grants == 0
                    : client.grants == 5 && new HashSet<int>(client.acquiredPickupIds).Count == 5,
                    label + "applies only winner benefits before persistence succeeds");
                client.ClearPickupState();
                int attemptsAfterGrant = client.acquisitionCalls;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    int sentBefore = host.sent.Count;
                    host.Tick();
                    client.Activate();
                    int persisted = client.persistenceCalls;
                    int redelivered = 0;
                    for (int index = sentBefore; index < host.sent.Count; index++)
                    {
                        Delivery delivery = host.sent[index];
                        if (delivery.target != recipient.handle || delivery.packet[4] != MsgPickupRemove) continue;
                        redelivered++;
                        client.HandlePickupRemove(delivery.packet);
                    }
                    bool persistedInline = client.persistenceCalls != persisted;
                    client.FlushRecoveryFixture();
                    Check(redelivered == 5 && !persistedInline && client.persistenceCalls - persisted == 1
                        && client.CountPackets(0, MsgPickupAck) == 0 && client.deferredPickupOutcomes.Count == 0
                        && client.completedPickupGrants.Count == 5 && client.pendingRecoveryPickupAcks.Count == 5
                        && client.acquisitionCalls == attemptsAfterGrant,
                        label + "host retry " + repeat + " repeats persistence without ACK or reacquisition after clear");
                }
                client.persist = true;
                int sentBeforeRecovery = host.sent.Count, persistedBeforeRecovery = client.persistenceCalls;
                host.Tick();
                client.Activate();
                for (int index = sentBeforeRecovery; index < host.sent.Count; index++)
                {
                    Delivery delivery = host.sent[index];
                    if (delivery.target == recipient.handle && delivery.packet[4] == MsgPickupRemove)
                        client.HandlePickupRemove(delivery.packet);
                }
                client.FlushRecoveryFixture();
                HashSet<int> acknowledged = new HashSet<int>();
                foreach (Delivery delivery in client.sent)
                    if (delivery.target == 0 && delivery.packet[4] == MsgPickupAck)
                    {
                        acknowledged.Add(BitConverter.ToInt32(delivery.packet, 8));
                        host.HandlePickupAck(delivery.packet, recipient.handle);
                    }
                bool allAcknowledged = true;
                for (int index = 0; index < 5; index++)
                    allAcknowledged &= acknowledged.Contains(600 + index)
                        && host.pickupOutcomes[600 + index].acknowledged.Contains(recipient.participantId);
                Check(allAcknowledged && client.CountPackets(0, MsgPickupAck) == 5
                    && client.persistenceCalls - persistedBeforeRecovery == 1 && client.PendingOutcomeWork == 0
                    && client.pendingRecoveryPickupAcks.Count == 0,
                    label + "host redelivery retries successful persistence and receives every completed outcome ACK");
                int removesBeforeAckedTick = host.CountPackets(recipient.handle, MsgPickupRemove);
                host.Tick();
                Check(host.CountPackets(recipient.handle, MsgPickupRemove) == removesBeforeAckedTick,
                    label + "host stops terminal retries after recording successful ACKs");
                client.Activate();
                foreach (byte[] packet in packets) client.HandlePickupRemove(packet);
                int persistedAfterDuplicates = client.persistenceCalls;
                client.Tick();
                Check(client.acquisitionCalls == attemptsAfterGrant && client.persistenceCalls == persistedAfterDuplicates
                    && client.deferredPickupOutcomes.Count == 0
                    && (spread ? client.manager.PrimaryPlayer.CurrentGun.reloads == 0 && client.manager.PrimaryPlayer.CurrentGun.ammo == 0
                        : client.grants == 5),
                    label + "persistence recovery and completed duplicates never reapply the benefit");
            }
        }

        private static void MixedWinnersShareTheBudget()
        {
            EtgMultiplayerPlugin client = Endpoint(WinnerOwner, 1);
            client.ready = false;
            List<byte[]> packets = new List<byte[]>();
            List<PickupObject> groundCopies = new List<PickupObject>();
            for (int index = 0; index < 6; index++)
            {
                bool mine = index == 0 || index == 3;
                bool spread = index == 1 || index == 4 || index == 5;
                NetPickup entry = client.Reward(700 + index, spread);
                groundCopies.Add(entry.pickup);
                packets.Add(client.QueueRemoval(entry.netId, entry.state,
                    mine ? WinnerOwner : index == 4 ? Guid.Empty : TeammateOwner,
                    mine ? (byte)1 : index == 4 ? (byte)255 : (byte)2));
            }
            bool bounded = true, queueStable = true;
            for (int frame = 0; frame < 8; frame++)
            {
                int checksBefore = client.vitalsChecks, completedBefore = client.completedPickupGrants.Count;
                client.Tick();
                bounded &= client.vitalsChecks - checksBefore + client.completedPickupGrants.Count - completedBefore <= 2;
                queueStable &= client.deferredPickupOutcomes.Count == 6 - client.completedPickupGrants.Count;
            }
            Check(bounded && queueStable && client.completedPickupGrants.Count == 4 && client.grants == 0,
                "budget mixed blocked winners and nonwinners share two finish attempts each tick");
            Check(client.completedPickupGrants.Contains(701) && client.completedPickupGrants.Contains(702)
                && client.completedPickupGrants.Contains(704) && client.completedPickupGrants.Contains(705)
                && client.manager.PrimaryPlayer.CurrentGun.reloads == 0 && client.manager.PrimaryPlayer.CurrentGun.ammo == 0,
                "budget mixed nonwinners and slot255 progress without any ammo benefit");
            Check(!groundCopies[0].destroyed && !groundCopies[3].destroyed && groundCopies[1].destroyed
                && groundCopies[2].destroyed && groundCopies[4].destroyed && groundCopies[5].destroyed,
                "budget mixed nonwinners retire ground copies while blocked winners keep theirs");
            foreach (byte[] packet in packets) client.HandlePickupRemove(packet);
            Check(client.deferredPickupOutcomes.Count == 2,
                "budget mixed duplicates retain only the two unfinished winners");
            client.ready = true;
            client.Tick();
            Check(client.grants == 2 && client.acquisitionCalls == 2 && client.completedPickupGrants.Count == 6
                && client.deferredPickupOutcomes.Count == 0 && client.manager.PrimaryPlayer.CurrentGun.reloads == 0,
                "budget mixed blocked winners recover together within the remaining two-outcome budget");
            foreach (byte[] packet in packets) client.HandlePickupRemove(packet);
            client.Tick();
            Check(client.grants == 2 && client.manager.PrimaryPlayer.CurrentGun.reloads == 0
                && client.manager.PrimaryPlayer.CurrentGun.ammo == 0,
                "budget mixed duplicate terminals never repeat equipment or teammate ammo");
        }

        private static void ClearPreservesQueueAndResetRetiresIt()
        {
            EtgMultiplayerPlugin client = Endpoint(WinnerOwner, 1);
            client.ready = false;
            for (int index = 0; index < 5; index++)
                client.QueueRemoval(800 + index, new PickupState { pickupId = 1800 + index, kind = 2 }, WinnerOwner, 1);
            client.Tick();
            client.ClearPickupState();
            Check(client.deferredPickupOutcomes.Count == 0 && client.PendingOutcomeWork == 5 && client.completedPickupGrants.Count == 0,
                "budget clear empties the scene queue but preserves all unfinished work");
            client.ready = true;
            for (int frame = 0; frame < 3; frame++)
            {
                int attempts = client.acquisitionCalls;
                client.Tick();
                Check(client.acquisitionCalls - attempts == Math.Min(2, 5 - frame * 2),
                    "budget clear recovery tick " + frame + " keeps the two-outcome allowance");
            }
            Check(client.grants == 5 && client.completedPickupGrants.Count == 5
                && client.deferredPickupOutcomes.Count == 0 && client.CountPackets(0, MsgPickupAck) == 5,
                "budget clear pending rewards remain reachable without redelivery");

            EtgMultiplayerPlugin resetClient = Endpoint(WinnerOwner, 1);
            resetClient.persist = false;
            List<byte[]> packets = new List<byte[]>();
            for (int index = 0; index < 5; index++)
                packets.Add(resetClient.QueueRemoval(850 + index,
                    new PickupState { pickupId = 1850 + index, kind = 2 }, WinnerOwner, 1));
            resetClient.Tick();
            Check(resetClient.completedPickupGrants.Count == 2 && resetClient.deferredPickupOutcomes.Count == 3,
                "budget reset starts with unfinished rewards and completed grants awaiting host retry");
            resetClient.ResetFixtureSession();
            Check(resetClient.pickupOutcomes.Count == 0 && resetClient.completedPickupGrants.Count == 0
                && resetClient.deferredPickupOutcomes.Count == 0,
                "budget reset clears pending outcomes and completed grant records");
            int attemptsBeforeResetTicks = resetClient.acquisitionCalls, persistedBeforeResetTicks = resetClient.persistenceCalls;
            resetClient.persist = true;
            for (int frame = 0; frame < 4; frame++) resetClient.Tick();
            Check(resetClient.acquisitionCalls == attemptsBeforeResetTicks && resetClient.persistenceCalls == persistedBeforeResetTicks
                && resetClient.CountPackets(0, MsgPickupAck) == 0,
                "budget reset leaves no stale acquisition or persistence work on later ticks");
            resetClient.Receive(packets[0]);
            Check(resetClient.acquisitionCalls == attemptsBeforeResetTicks + 1 && resetClient.completedPickupGrants.Contains(850)
                && resetClient.deferredPickupOutcomes.Count == 0 && resetClient.CountPackets(0, MsgPickupAck) == 1,
                "budget reset permits a fresh session to reuse an earlier outcome id");
        }

        private static void SharedPickupSnapshot()
        {
            EtgMultiplayerPlugin host = Host();
            host.Reward(903, false).pickup = null;
            host.Reward(904, false);
            var pedestal = host.Reward(905, false);
            pedestal.pickup = null;
            pedestal.pedestalVariant = 1;
            host.sampleHostPickups = true;
            host.Tick();
            Check(!host.netPickupsById.ContainsKey(903) && host.pickupOutcomes.ContainsKey(903),
                "definition scan retires a missing ground pickup during snapshot traversal");
            Check(host.sampledPickupIds.Count == 2 && host.sampledPickupIds.Contains(904)
                && host.sampledPickupIds.Contains(905), "definition scan still publishes survivors and pedestal definitions");
            host.sampledPickupIds.Clear();
            host.ClearPickupState();
            host.Reward(906, false);
            host.Tick();
            Check(host.sampledPickupIds.Count == 1 && host.sampledPickupIds[0] == 906,
                "the first definition scan after floor clear sees only current pickups");
        }

        public static int RunOutcomeEligibilityTests()
        {
            ExplicitLeaveAndRejoin();
            SpreadAudience();
            NaturalDisconnectRecovery();
            SaleAndNoWinner();
            CrossFloorEligibility();
            FirstSendAndUnadmittedPeer();
            BurstUsesOneFrameBudget();
            BlockedQueueRecoversWithinBudget();
            AcquisitionFailureKeepsOneRetry();
            AcquisitionExceptionPreservesRetry();
            FutureJailKeyRemainsReachable();
            PersistenceFailureRetriesOnlyAcknowledgement();
            MixedWinnersShareTheBudget();
            ClearPreservesQueueAndResetRetiresIt();
            SharedPickupSnapshot();
            Console.WriteLine("OUTCOME_ELIGIBILITY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class PickupOutcomeEligibilityTests
{
    public static int Main()
    {
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunOutcomeEligibilityTests(); }
        catch (Exception error) { Console.WriteLine("ERROR " + error); return 2; }
    }
}
