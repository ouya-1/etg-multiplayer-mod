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
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3, PacketSize = 24, NpcJailKeyId = 392;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255;
        private const float PeerTimeout = 8f;
        private bool IsClient, hosting = true, sessionStarted = true, ClientRecoveryBlocked;
        private bool localDowned, settlementPending, settlementFinalized, ready = true, persist = true;
        private byte mySlot;
        private int myFloor = 4, hostFloorCounter = 4, grants, persistenceCalls;
        private Guid participantId;
        private PeerHandle manualPeer;
        private readonly GameManager manager = new GameManager();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Guid> statsSlotOwners = new Dictionary<int, Guid>();
        private readonly Dictionary<Guid, int> statsLastSentRevision = new Dictionary<Guid, int>();
        private readonly Dictionary<int, object> playerVitals = new Dictionary<int, object>();
        private readonly Dictionary<int, object> statsTable = new Dictionary<int, object>();
        private readonly Dictionary<int, object> curseBySlot = new Dictionary<int, object>();
        private readonly Dictionary<int, object> coopLives = new Dictionary<int, object>();
        private readonly Dictionary<int, object> rescueSequences = new Dictionary<int, object>();
        private readonly Dictionary<int, object> finalReadyVitals = new Dictionary<int, object>();
        private readonly Dictionary<Peer, object> hitHistories = new Dictionary<Peer, object>();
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
        private bool LocalVitalsReady() { return ready; }
        private bool PersistClientRecovery() { persistenceCalls++; return persist; }
        private bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player)
        { grants++; return true; }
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
        private bool CanCreateEnemyDummies() { return false; }
        private void TickPendingDropRetracts() { }
        private void SendPendingDrop(PendingDrop drop) { throw new InvalidOperationException("Unexpected pending drop"); }
        private void DrainPendingPickupSpawns() { }
        private void SendPickupClaim(NetPickup entry) { throw new InvalidOperationException("Unexpected client claim retry"); }
        private void SendPickupShare(NetPickup entry) { throw new InvalidOperationException("Unexpected client share retry"); }
        private void PublishPickupDefinition(NetPickup entry) { throw new InvalidOperationException("Unexpected definition sweep"); }
        private void ClearPedestalViews() { }
        private void ClearPickupAcquisitions() { }
        private void ClearWorldLootState() { }
        private void ResetNpcRewardOrigins() { }

        private static EtgMultiplayerPlugin Endpoint(Guid identity, byte slot)
        {
            EtgMultiplayerPlugin endpoint = new EtgMultiplayerPlugin {
                participantId = identity, mySlot = slot, IsClient = slot != 0, hosting = slot == 0 };
            endpoint.manager.PrimaryPlayer.inventory.AllGuns.Add(new Gun());
            endpoint.manager.PrimaryPlayer.inventory.AllGuns.Add(new Gun { AdjustedMaxAmmo = 80 });
            return endpoint;
        }
        private void Activate() { GameManager.Instance = manager; }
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
        { Activate(); Time.unscaledTime += 1f; TickSharedPickups(1f); }
        private void Receive(byte[] packet)
        {
            Activate();
            Check(IsCompletePickupStatePacket(packet), "outcome packet has complete product wire shape");
            HandlePickupRemove(packet);
            Tick();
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
            winner.ResetPickupSession();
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
                && winner.pickupOutcomes[101].localPickup == null,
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
            Check(host.manager.PrimaryPlayer.CurrentGun.ammo == 30 && host.spreadAmmoTeammateApplies == 1,
                "real host spread applies database percentage to host guns");
            EtgMultiplayerPlugin teammate = Endpoint(TeammateOwner, 2);
            teammate.Receive(host.LastPacket(22, MsgPickupRemove));
            Check(teammate.manager.PrimaryPlayer.inventory.AllGuns[0].ammo == 30
                && teammate.manager.PrimaryPlayer.inventory.AllGuns[1].ammo == 24
                && teammate.manager.PrimaryPlayer.CurrentGun.reloads == 1 && teammate.grants == 0,
                "original teammate receives real spread ammo and reload once");
            Ack(host, teammate, host.peers[22], 102);
            Peer departed = host.peers[22];
            host.peers.Remove(22);
            host.ReleaseDepartedSeat(departed, "explicit-leave");
            Peer replacement = host.Join(NewOwner, 2, 44, true);
            host.Tick();
            byte[] removal = host.LastPacket(44, MsgPickupRemove);
            EtgMultiplayerPlugin newcomer = Endpoint(NewOwner, 2);
            newcomer.Receive(removal);
            Check(newcomer.manager.PrimaryPlayer.CurrentGun.ammo == 0 && newcomer.spreadAmmoTeammateApplies == 0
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
            Check(returned.manager.PrimaryPlayer.CurrentGun.ammo == 0 && returned.spreadAmmoTeammateApplies == 0,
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
                else Check(client.manager.PrimaryPlayer.CurrentGun.ammo == 30 && client.spreadAmmoTeammateApplies == 1,
                    "retained disconnected teammate recovers unfinished spread benefit");
                Check(client.completedPickupGrants.Contains(103) && client.CountPackets(0, MsgPickupAck) == 0,
                    "completed benefit with failed persistence does not send a premature ACK");
                client.persist = true;
                client.Receive(packet);
                Check(spread ? client.spreadAmmoTeammateApplies == 1 : client.grants == 1,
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
            Check(client.grants == 0 && client.spreadAmmoTeammateApplies == 0 && client.completedPickupGrants.Contains(104)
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
            Check(laterFloor.grants == 0 && laterFloor.spreadAmmoTeammateApplies == 0
                && laterFloor.sellPickupRemovals.Count == 0 && laterFloor.completedPickupGrants.Contains(104),
                "old-floor sale terminal bypasses presentation wait and produces no benefit");
            Check(host.spreadAmmoTeammateApplies == 0, "slot255 does not apply spread on the host");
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
                    Check(client.spreadAmmoTeammateApplies == 1 && client.manager.PrimaryPlayer.CurrentGun.ammo == 30,
                        "natural cross-floor teammate resumes the unfinished spread benefit");
                int grants = client.grants;
                long spreadApplies = client.spreadAmmoTeammateApplies;
                client.Receive(host.LastPacket(returned.handle, MsgPickupRemove));
                Check(client.grants == grants && client.spreadAmmoTeammateApplies == spreadApplies,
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
                Check(client.grants == 0 && client.spreadAmmoTeammateApplies == 0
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
            Check(client.spreadAmmoTeammateApplies == 0 && client.manager.PrimaryPlayer.CurrentGun.ammo == 0,
                "peer admitted after commit cannot acquire an earlier spread entitlement");
        }

        public static int RunOutcomeEligibilityTests()
        {
            ExplicitLeaveAndRejoin();
            SpreadAudience();
            NaturalDisconnectRecovery();
            SaleAndNoWinner();
            CrossFloorEligibility();
            FirstSendAndUnadmittedPeer();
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
