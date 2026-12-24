using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib
{
    public static class AccessTools
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, Flags); }
        public static MethodInfo Method(Type type, string name, Type[] args = null)
        { return type.GetMethod(name, Flags, null, args ?? Type.EmptyTypes, null); }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public static Item[] FindObjectsOfType<Item>() { return Resources.FindObjectsOfTypeAll<Item>(); }
    }
    public static class Resources
    {
        public static Component[] scene;
        public static Item[] FindObjectsOfTypeAll<Item>() { return scene.OfType<Item>().ToArray(); }
    }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) {} }
    }
    public class Transform { public Transform parent; public Vector3 localPosition, position = new Vector3 { x = 11, y = 7 }; }
    public class GameObject
    {
        public Scene scene = new Scene();
        public Transform transform;
        public bool activeInHierarchy = true, activeSelf, enabled;
        public GameObject renderer { get { return this; } }
        public void SetActive(bool value) { activeSelf = value; }
        public Item GetComponent<Item>() { throw new NotSupportedException(); }
    }
    public class ParticleSystem { public void Play() { throw new NotSupportedException(); } }
    public class Scene { public bool isLoaded = true; public bool IsValid() { return isLoaded; } }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int RoundToInt(float value) { return (int)Math.Round(value); } }
    public struct Vector3
    {
        public float x,y;
        public Vector3 QuantizeFloor(float step) { throw new NotSupportedException(); }
        public Vector3 ToVector3ZUp() { throw new NotSupportedException(); }
        public static Vector3 operator +(Vector3 start, Vector3 end) { throw new NotSupportedException(); }
        public RoomHandler GetAbsoluteRoom() { return RoomHandler.room; }
        public static implicit operator Vector2(Vector3 point) { return new Vector2(point.x, point.y); }
    }
    public struct Vector2
    {
        public float x,y;
        public Vector2(float left, float top) { x = left; y = top; }
        public float sqrMagnitude { get { return x*x + y*y; } }
        public RoomHandler GetAbsoluteRoom() { return RoomHandler.room; }
        public static Vector2 operator -(Vector2 start, Vector2 end) { return new Vector2(start.x-end.x,start.y-end.y); }
    }
}

namespace Dungeonator
{
    public class RoomHandler
    {
        public static RoomHandler room = new RoomHandler();
        public RoomHandler area { get { return this; } }
        public IntVector2 basePosition;
        public void RegisterInteractable(Component item) { throw new NotSupportedException(); }
        public void DeregisterInteractable(Component item) { throw new NotSupportedException(); }
    }
}

public struct IntVector2
{
    public int x,y;
    public static IntVector2 Zero;
    public IntVector2(int left, int top) { x = left; y = top; }
    public static explicit operator Vector2(IntVector2 point) { return new Vector2(point.x, point.y); }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public UnityEngine.Object Dungeon = new UnityEngine.Object();
    public object RewardManager;
}
public enum GungeonFlags { SHRINE_BEHOLSTER_GUN_01, SHRINE_BEHOLSTER_GUN_02, SHRINE_BEHOLSTER_GUN_03,
    SHRINE_BEHOLSTER_GUN_04, SHRINE_BEHOLSTER_GUN_05, SHRINE_BEHOLSTER_GUN_06 }
public class GameStatsManager
{
    public static GameStatsManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public HashSet<GungeonFlags> m_flags = new HashSet<GungeonFlags>();
    public bool GetFlag(GungeonFlags flag) { return m_flags.Contains(flag); }
    public void SetFlag(GungeonFlags flag, bool value) { if (value) m_flags.Add(flag); else m_flags.Remove(flag); }
}
public class Gun
{
    public int PickupObjectId;
    public bool CanActuallyBeDropped(PlayerController player) { return player.guns.Contains(this); }
}
public class PlayerController
{
    public int Blanks = 2, blankEffects;
    public float nextBlank;
    public bool inCombat;
    public void DoConsumableBlank()
    {
        if (Blanks <= 0) return;
        Blanks--;
        blankEffects++;
        if (!inCombat)
            foreach (AdvancedShrineController shrine in Resources.FindObjectsOfTypeAll<AdvancedShrineController>())
                if (shrine.IsBlankShrine && shrine.transform.position.GetAbsoluteRoom() == RoomHandler.room) shrine.OnBlank();
        nextBlank = Time.unscaledTime + 0.5f;
    }
    public PlayerController carriedConsumables;
    public int KeyBullets;
    public List<Gun> guns = new List<Gun> { new Gun { PickupObjectId = 106 } };
    public Gun CurrentGun { get { return guns.LastOrDefault(); } }
    public int destroyed, gifts;
    public void DestroyCurrentGun() { guns.RemoveAt(guns.Count - 1); destroyed++; }
    public void TryGiveGunToPlayer(int id) { gifts++; guns.Add(new Gun { PickupObjectId = id }); }
}
public class BeholsterShrineController : Component
{
    public int Gun01ID = 101, Gun02ID = 102, Gun03ID = 103, Gun04ID = 104, Gun05ID = 105, Gun06ID = 106;
    int m_useCount;
    bool CheckCanBeUsed(PlayerController player)
    {
        return m_useCount <= 10 && player.CurrentGun != null && player.CurrentGun.PickupObjectId == Gun06ID
            && !EtgMultiplayerPlugin.BeholsterReadFlag(GameStatsManager.Instance, GungeonFlags.SHRINE_BEHOLSTER_GUN_06, this);
    }
    void DoShrineEffect(PlayerController player)
    {
        object state;
        if (!EtgMultiplayerPlugin.ShrineBeholsterEffectPrefix(this, player, out state)) return;
        GameStatsManager.Instance.SetFlag(GungeonFlags.SHRINE_BEHOLSTER_GUN_06, true);
        if (Enumerable.Range(0, 6).All(index => EtgMultiplayerPlugin.BeholsterReadFlag(GameStatsManager.Instance, (GungeonFlags)index, this)))
        {
            for (int id = Gun01ID; id <= Gun06ID; id++) player.TryGiveGunToPlayer(id);
            m_useCount = 100;
        }
        else player.DestroyCurrentGun();
        EtgMultiplayerPlugin.ShrineEffectPostfix(state);
    }
    public IEnumerator Conversation(PlayerController player)
    {
        m_useCount++;
        if (CheckCanBeUsed(player)) DoShrineEffect(player);
        ResetForReuse();
        yield break;
    }
    void ResetForReuse() { m_useCount--; }
    void UpdateSpriteVisibility() { visible = GameStatsManager.Instance.m_flags.Count; }
    public int visible;
    IEnumerator HandleShrineCompletionVisuals() { visible = 0; yield break; }
}
public class ReusableBlankitem {}
public class AdvancedShrineController : Component
{
    public int draws;
    public Queue<float> rolls = new Queue<float>();
    float chance = 0.9f;
    bool CheckCosts(PlayerController player) { return player != null && Costs.Count == 0; }
    public void OnBlank()
    {
        object state;
        if (!EtgMultiplayerPlugin.BlankShrinePrefix(this, out state)) return;
        draws++;
        if (rolls.Dequeue() < chance)
        {
            chance = Math.Max(0.25f, chance - 0.45f);
            if (EtgMultiplayerPlugin.ShrineRoomClearChestPrefix(new IntVector2(11, 7))) throw new Exception("unowned chest");
        }
        EtgMultiplayerPlugin.ShrineEffectPostfix(state);
    }
    public bool CanBeReused, IsBlankShrine, IsLegendaryHeroShrine, IsHealthArmorSwapShrine, IsRNGShrine,
        IsGlassShrine, IsBloodShrine, IsJunkShrine, IsCleanseShrine, IncrementMoneyCostEachUse, ShattersOnUse;
    public int IncrementMoneyCostAmount, m_useCount, m_totalUseCount;
    public List<ShrineCost> Costs = new List<ShrineCost>();
    public List<ShrineBenefit> Benefits;
    public GameObject ShatterSpriteDisable, ShatterSystem, onPlayerVFX;
    public Vector3 playerVFXOffset;
}
public class ShrineController : Component { public bool takesCurrentGun; }
public class ChallengeShrineController : Component {}
public class FoyerAlternateGunShrineController : Component {}
public class PlayerStats { public enum StatType { Health, Curse } }
public class StatModifier { public PlayerStats.StatType statToBoost; }
public class ShrineCost
{
    public enum CostType { KEY, CURRENT_GUN, STATS, MONEY }
    public CostType costType; public int cost; public StatModifier[] statMods;
}
public class ShrineBenefit
{
    public enum BenefitType { KEY, HEALTH, COMPANION, AMMO_PERCENTAGE, ARMOR, STATS, SPAWN_CHEST }
    public BenefitType benefitType; public float amount; public StatModifier[] statMods;
}
public class Chest { public void RegisterChestOnMinimap(RoomHandler room) { throw new NotSupportedException(); } }
public class tk2dBaseSprite : Component
{
    public enum Anchor { MiddleCenter }
    public float HeightOffGround;
    public Vector3 WorldCenter;
    public void PlaceAtPositionByAnchor(Vector3 at, Anchor anchor) { throw new NotSupportedException(); }
    public void AttachRenderer(tk2dBaseSprite other) { throw new NotSupportedException(); }
}
public static class SpawnManager { public static GameObject SpawnVFX(GameObject source) { throw new NotSupportedException(); } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { throw new NotSupportedException(); } }

namespace EtgMultiplayer
{
    public struct RunDifficultyRules { public byte EvaluateRewardTier() { throw new NotSupportedException(); } }
    public static class WireProtocol { public const uint Magic = 0x4D475445; public const byte Revision = 255; }
    public static class DoorLockWire { public const byte MsgDoorLockRequest = 1, MsgDoorLockState = 2; }
    public partial class EtgMultiplayerPlugin
    {
        class BlankBossEncounterState
        {
            public int ActiveEncounterId;
            public bool CanLocalPlayerUseManualBlank(Guid owner, bool pending, out int remaining)
            { remaining = 0; return false; }
        }
        bool replayingBlank;
        BlankBossEncounterState encounter;
        bool LocalBlankBossCapActive(PlayerController local, out BlankBossEncounterState state)
        { state = encounter; return local == player && state != null && state.ActiveEncounterId != 0; }
        void UpdateHostBlankBossCapEncounter() { throw new NotSupportedException(); }
        void ShowLayoutNotice(string text, float duration) { notice = text; }
        string notice;
        string MenuText(string english, string chinese) { return english; }
        internal class Peer
        {
            public PeerHandle handle;
            public byte assignedSlot;
            public uint connectionGeneration = 1, originBinding;
            public Guid participantId;
            public bool recoveryRequired, transportRecoveryPending, hasPos = true;
            public Vector3 netPos;
            public float lastRx, poseUpdatedAt;
        }
        internal class CheckpointNativeContext { public ShrineMeta shrine; }
        CheckpointNativeContext checkpointGenerationContext;
        const byte ProtocolRevision = 255;
        const int MaxPeers = 3;
        static EtgMultiplayerPlugin Instance;
        bool sessionStarted = true, hosting, TransportReady = true, ClientRecoveryBlocked, SharedKeysActive;
        bool IsClient { get { return !hosting; } }
        int myFloor = 1, hostFloorCounter = 1;
        byte mySlot;
        uint sessionEpoch = 1, currentEnvelopeBinding;
        Guid participantId = Guid.NewGuid(), wireSessionId;
        PeerHandle manualPeer;
        Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        Dictionary<int,GameObject> ghosts = new Dictionary<int,GameObject>();
        static bool IsLocalPlayerHoldingInfiniteKey(PlayerController owner) { throw new NotSupportedException(); }
        SharedKeyLedger sharedKeyLedger;
        Guid sharedKeyRun;
        int sharedKeyFloor;
        class Ids { public long Allocate() { throw new NotSupportedException(); } }
        Ids sharedKeyTransactionIds;
        bool SharedKeyHostReady() { return sharedKeyLedger != null; }
        bool HostVerifiedInfiniteKey(int slot) { throw new NotSupportedException(); }
        bool ReserveSharedKeys(int slot, long id, int limit, SharedKeyCategory category, bool reserve, out SharedKeyTxOutcome hold) { throw new NotSupportedException(); }
        void SettleSharedKeys(SharedKeyTxOutcome hold, bool success) { throw new NotSupportedException(); }
        void BroadcastSharedKeySnapshot() { throw new NotSupportedException(); }
        tk2dBaseSprite BodySpriteFor(int slot, GameObject ghost) { throw new NotSupportedException(); }
        Chest SpawnShrineChestResult(ShrineChestResult result, RoomHandler room) { throw new NotSupportedException(); }
        Chest AuthorShrineChestResult(ShrineReplayEntry entry) { throw new NotSupportedException(); }
        void RefreshShrineChestDeliveries() { if (replayedShrineOutcomes.Count != 0) throw new NotSupportedException(); }
        void LogBoth(string message) { if (!message.StartsWith("Shrine authority ready")) throw new Exception(message); }
        uint assignedBinding;
        uint LocalOriginBinding() { return assignedBinding != 0 ? assignedBinding : (uint)(mySlot + 10); }
        Guid ParticipantForSlot(int slot) { return slot == mySlot ? participantId : remotePlayers[slot].participantId; }
        bool RemoteIdentityAdmitted(int slot, uint binding, Peer peer)
        { return peer.assignedSlot == slot && binding == peer.originBinding && remotePlayers[slot] == peer; }
        Peer FindPeerBySlot(int slot) { Peer peer; return remotePlayers.TryGetValue(slot, out peer) ? peer : null; }
        float EffectivePeerTimeout(Peer peer) { return 8f; }

        readonly GameManager game = new GameManager();
        readonly GameStatsManager stats = new GameStatsManager();
        readonly BeholsterShrineController altar = new BeholsterShrineController();
        Component[] blankRoom;
        readonly List<byte[]> sent = new List<byte[]>();
        PlayerController player { get { return game.PrimaryPlayer; } }
        void Activate()
        {
            Instance = this;
            GameManager.Instance = game;
            GameStatsManager.Instance = stats;
            Resources.scene = blankRoom ?? new Component[] { altar };
        }
        void Connect(EtgMultiplayerPlugin other, int link = 1)
        {
            var handle = new PeerHandle { id = 10 * link + other.mySlot };
            var peer = new Peer { handle = handle, assignedSlot = other.mySlot, participantId = other.participantId,
                originBinding = other.LocalOriginBinding(), netPos = altar.transform.position, poseUpdatedAt = Time.unscaledTime,
                connectionGeneration = (uint)link };
            peers[handle] = remotePlayers[other.mySlot] = peer;
            if (IsClient) manualPeer = handle;
        }
        SendResult TrySendWorldPacketToPeer(byte[] data, PeerHandle target)
        {
            if (!TransportReady || !peers.ContainsKey(target)) return SendResult.Failed;
            sent.Add((byte[])data.Clone());
            return SendResult.Sent;
        }
        void Tick() { Activate(); TickShrines(0.01f); }
        void Offer()
        {
            Activate();
            IEnumerator conversation = altar.Conversation(player);
            ShrineConversationPostfix(altar, ref conversation);
            while (conversation.MoveNext()) {}
        }
        byte[] Use(uint mode)
        {
            ShrineUseFields fields;
            return sent.Last(packet => ShrineRules.ReadUse(packet, ProtocolRevision, out fields) && fields.decision == mode);
        }
        void Receive(EtgMultiplayerPlugin from, byte[] use)
        {
            Activate();
            currentEnvelopeBinding = from.LocalOriginBinding();
            HandleShrineUsePacket(use, remotePlayers[from.mySlot]);
            Tick();
        }
        ShrineVerdict Reply(EtgMultiplayerPlugin client, bool deliver)
        {
            ShrineStateFields fields = new ShrineStateFields();
            byte[] packet = sent.Last(data => ShrineRules.ReadState(data, ProtocolRevision, out fields)
                && fields.requesterSlot == client.mySlot && fields.txn != ShrineRepeatTxn);
            if (deliver)
            {
                client.Activate();
                client.currentEnvelopeBinding = LocalOriginBinding();
                client.HandleShrineStatePacket(packet);
                client.Tick();
            }
            return fields.verdict;
        }
        static void Check(bool condition, string label) { if (!condition) throw new Exception(label); }
        static void Donation(bool full, string loss)
        {
            Time.unscaledTime = 1;
            var host = new EtgMultiplayerPlugin { hosting = true, wireSessionId = Guid.NewGuid() };
            var donor = new EtgMultiplayerPlugin { mySlot = 1, wireSessionId = host.wireSessionId };
            var rival = new EtgMultiplayerPlugin { mySlot = 2, wireSessionId = host.wireSessionId };
            var bindings = new OriginBindingTable();
            bool rebind = loss.EndsWith("rebind");
            if (rebind) donor.assignedBinding = bindings.Bind(donor.participantId, Guid.NewGuid());
            host.Connect(donor); donor.Connect(host); host.Connect(rival); rival.Connect(host);
            byte mask = full ? (byte)31 : (byte)0;
            host.shrineLedger.RestoreMeta(new ShrineMeta { beholsterDonationMask = mask });
            donor.Offer();
            byte[] request = donor.Use(ShrineRules.UseEffectRequested);
            host.Receive(donor, request);
            bool cancel = loss == "cancel" || loss.StartsWith("lost-");
            if (loss == "cancel") donor.player.guns.Add(new Gun { PickupObjectId = 1 });
            Check(host.Reply(donor, !loss.StartsWith("lost-")) == ShrineVerdict.Reserved, "reserve");
            int destroyed = !cancel && !full ? 1 : 0, gifts = !cancel && full ? 6 : 0;
            Check(donor.player.destroyed == destroyed && donor.player.gifts == gifts, "payment at execution");
            int id = ShrineIdOf(host.altar);
            if (loss.StartsWith("ack")) host.Receive(donor, donor.Use(ShrineRules.UseOutcomeRequested));
            if (loss.EndsWith("disconnect") || loss == "lost-reservation" || rebind)
            {
                Peer old = host.remotePlayers[1];
                host.peers.Remove(old.handle); host.remotePlayers.Remove(1);
                if (rebind)
                {
                    Check(bindings.Release(old.originBinding), "release old origin");
                    old.originBinding = 0;
                }
                host.shrineLedger.ReleaseReservationsForSlot(1, old.originBinding);
                donor.TransportReady = false;
                donor.Tick(); host.Tick();
                if (loss == "disconnect")
                {
                    Guid identity = donor.participantId;
                    donor.participantId = Guid.NewGuid();
                    host.Connect(donor, 3);
                    host.Receive(donor, donor.Use(ShrineRules.UseOutcomeRequested));
                    Check(host.shrineLedger.Donations == 0, "new participant settled old offer");
                    host.peers.Remove(host.remotePlayers[1].handle);
                    donor.participantId = identity;
                }
                donor.peers.Clear(); donor.remotePlayers.Clear();
                if (rebind)
                {
                    uint originalBinding = donor.assignedBinding;
                    donor.assignedBinding = bindings.Bind(donor.participantId, Guid.NewGuid());
                    Check(donor.assignedBinding != originalBinding, "rejoin rotated binding");
                    if (loss == "rebind")
                    {
                        var imposter = new EtgMultiplayerPlugin { mySlot = 1, wireSessionId = host.wireSessionId };
                        imposter.assignedBinding = bindings.Bind(imposter.participantId, Guid.NewGuid());
                        host.Connect(imposter, 3);
                        byte[] forged = ShrineRules.BuildUse(ProtocolRevision, 1, id, 1, 0, 0,
                            ShrineRules.UseOutcomeRequested, 0, imposter.assignedBinding);
                        host.Receive(imposter, forged);
                        Check(host.shrineLedger.Donations == 0, "different identity on new binding claimed payment");
                        host.peers.Remove(host.remotePlayers[1].handle);
                    }
                }
                host.Connect(donor, 2); donor.Connect(host, 2);
                donor.TransportReady = true;
                if (rebind && !cancel)
                {
                    long dropped = host.shrinesState.shrineRequestsDropped;
                    host.Receive(donor, donor.Use(ShrineRules.UseOutcomeRequested));
                    Check(host.shrinesState.shrineRequestsDropped == dropped + 1, "old origin admitted after rejoin");
                }
            }
            Time.unscaledTime += loss == "retry" ? 0.4f : 16f;
            host.Tick();
            donor.sent.Clear(); donor.Tick(); donor.Tick();
            if (!cancel)
            {
                host.remotePlayers[2].poseUpdatedAt = Time.unscaledTime;
                rival.Offer();
                host.Receive(rival, rival.Use(ShrineRules.UseEffectRequested));
                ShrineVerdict competing = host.Reply(rival, true);
                Check(competing != ShrineVerdict.Reserved && rival.player.destroyed == 0 && rival.player.gifts == 0,
                    "reissued while paid: " + competing + " rival destroy=" + rival.player.destroyed + " gifts=" + rival.player.gifts);
            }
            Check(donor.sent.Count != 0, "same identity missing settlement retransmission");
            byte[] terminal = donor.Use(cancel ? ShrineRules.UseCancelled : ShrineRules.UseOutcomeRequested);
            ShrineUseFields settlement;
            Check(ShrineRules.ReadUse(terminal, ProtocolRevision, out settlement) && settlement.requesterBinding == donor.LocalOriginBinding(),
                "settlement carries current origin");
            host.sent.Clear();
            host.Receive(donor, terminal);
            Check(host.Reply(donor, true) == (cancel ? ShrineVerdict.Rejected : ShrineVerdict.Granted), "terminal reply");
            host.Receive(donor, terminal);
            host.Receive(donor, request);
            host.Reply(donor, true);
            Check(host.shrineLedger.Donations == (cancel ? 0 : 1) && host.shrineLedger.UseCountOf(id) == (cancel ? 0 : 1), "one ledger write");
            Check(host.shrineLedger.IsSpent(id) == (!cancel && full) && host.shrineLedger.beholsterDonationMask ==
                (cancel ? mask : full ? 0 : 32), "shared mask/spent");
            Check(donor.pendingShrineUses.Count == 0 && donor.retiredShrineSettlements.Count == 0
                && donor.shrineLedger.beholsterDonationMask == host.shrineLedger.beholsterDonationMask, "reconciled donor");
            Check(donor.player.destroyed == destroyed && donor.player.gifts == gifts && donor.player.guns.Count ==
                1 - destroyed + gifts + (loss == "cancel" ? 1 : 0), "inventory after replay");
            if (cancel)
            {
                host.remotePlayers[2].poseUpdatedAt = Time.unscaledTime;
                rival.Offer(); host.Receive(rival, rival.Use(ShrineRules.UseEffectRequested));
                Check(host.Reply(rival, true) == ShrineVerdict.Reserved, "unpaid slot released");
                host.Receive(rival, rival.Use(ShrineRules.UseOutcomeRequested));
                Check(host.shrineLedger.Donations == 1 && rival.player.destroyed == (full ? 0 : 1)
                    && rival.player.gifts == (full ? 6 : 0), "new owner settles");
            }
            Console.WriteLine("PASS mask={0} {1}: destroy={2} gifts={3} final={4} spent={5}", mask, loss,
                donor.player.destroyed, donor.player.gifts, host.shrineLedger.beholsterDonationMask, host.shrineLedger.IsSpent(id));
        }
        void PressBlank(float time)
        {
            Activate();
            Time.unscaledTime = time;
            if (time >= player.nextBlank) BlankBossManualInput(player);
        }
        static void Blanks(string scenario)
        {
            Time.unscaledTime = 0;
            nativeInputBlank = local => local.DoConsumableBlank();
            var host = new EtgMultiplayerPlugin { hosting = true, wireSessionId = Guid.NewGuid() };
            var first = new EtgMultiplayerPlugin { mySlot = 1, wireSessionId = host.wireSessionId };
            var other = new EtgMultiplayerPlugin { mySlot = 2, wireSessionId = host.wireSessionId };
            foreach (var side in new[] { host, first, other })
            {
                var altar = new AdvancedShrineController { IsBlankShrine = true, CanBeReused = scenario != "single-use-flag" };
                var second = new AdvancedShrineController { IsBlankShrine = true, CanBeReused = true };
                second.transform.position.x += 2;
                side.blankRoom = scenario == "two-shrines" ? new Component[] { altar, second } : new Component[] { altar };
                altar.rolls.Enqueue(0.99f); altar.rolls.Enqueue(scenario == "second-hit" ? 0.1f : 0.99f);
                second.rolls.Enqueue(0.99f);
            }
            first.Connect(host); host.Connect(first); other.Connect(host); host.Connect(other);
            var authority = (AdvancedShrineController)host.blankRoom[0];
            first.player.inCombat = scenario == "combat";
            if (scenario == "boss-cap") first.encounter = new BlankBossEncounterState { ActiveEncounterId = 7 };
            first.PressBlank(0); first.PressBlank(0.2f);
            if (scenario == "combat" || scenario == "boss-cap")
            {
                Check(first.sent.Count == 0 && first.player.Blanks == (scenario == "combat" ? 1 : 2)
                    && (scenario == "combat" || first.notice != null), "ineligible use");
                return;
            }
            Check(first.player.Blanks == 1 && first.player.blankEffects == 1, "cooldown");
            byte[] original = first.sent[0];
            host.Receive(first, original);
            Check(authority.draws == 1 && host.shrineLedger.Grants == 1, "first miss");
            if (scenario == "two-shrines")
            {
                host.Receive(first, first.sent[1]);
                Check(((AdvancedShrineController)host.blankRoom[1]).draws == 1 && authority.draws == 1, "distinct shrines");
                return;
            }
            if (scenario == "retry")
            {
                for (int copy = 1; copy <= 3; copy++)
                {
                    Time.unscaledTime = copy * 0.4f;
                    first.Tick(); host.Receive(first, first.sent[copy]);
                }
                Check(first.player.Blanks == 1 && authority.draws == 1 && host.shrineLedger.Duplicates == 3, "retry redrew");
                return;
            }
            if (scenario == "early") Check(host.Reply(first, true) == ShrineVerdict.Granted, "early reply");
            var next = scenario == "other-seat" ? other : first;
            next.PressBlank(0.65f);
            host.Receive(next, next.Use(ShrineRules.UseEffectRequested));
            Time.unscaledTime = 1;
            foreach (byte[] response in host.sent.ToArray())
            {
                first.Activate(); first.currentEnvelopeBinding = host.LocalOriginBinding();
                first.HandleShrineStatePacket(response); first.Tick();
            }
            host.Receive(first, original);
            int used = first.player.blankEffects + other.player.blankEffects;
            Check(used == 2 && first.player.Blanks + other.player.Blanks == 2 && authority.draws == 2
                && host.shrineLedger.UseCountOf(ShrineIdOf(authority)) == 2 && ((AdvancedShrineController)first.blankRoom[0]).draws == 0,
                "spent=" + used + " draws=" + authority.draws + " grants=" + host.shrineLedger.Grants);
            Check(host.shrineTransactions.Values.Count(item => item.outcome == ShrineOutcome.RoomClearChest)
                == (scenario == "second-hit" ? 1 : 0), "captured roll");
            if (scenario != "second-hit") Check(first.pendingShrineUses.Count == 0, "unsettled miss");
        }
        public static int Main()
        {
            int failures = 0;
            foreach (bool full in new[] { false, true })
                foreach (string loss in new[] { "retry", "ack", "ack-disconnect", "cancel", "lost-reservation", "lost-timeout", "expiry", "disconnect", "rebind", "ack-rebind", "lost-rebind" })
                    try { Donation(full, loss); }
                    catch (Exception error) { failures++; Console.WriteLine("FAIL full={0} {1}: {2}", full, loss, error.Message); }
            foreach (string scenario in new[] { "late", "second-hit", "single-use-flag", "retry", "other-seat", "early", "two-shrines", "combat", "boss-cap" })
                try { Blanks(scenario); Console.WriteLine("PASS blank " + scenario); }
                catch (Exception error) { failures++; Console.WriteLine("FAIL blank {0}: {1}", scenario, error.Message); }
            return failures;
        }
    }
}
