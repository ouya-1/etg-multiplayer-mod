using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Contents = EtgMultiplayer.EmptyBottleItem.EmptyBottleContents;

namespace EtgMultiplayer
{
    static class StaticReferenceManager
    {
        internal static readonly List<TalkDoerLite> AllNpcs = new List<TalkDoerLite>();
        public static List<DebrisObject> AllDebris = new List<DebrisObject>();
    }

    public class EmptyBottleItem : PlayerItem
    {
        public enum EmptyBottleContents { NONE, HALF_HEART, FULL_HEART, AMMO, FAIRY, ENEMY_SOUL, SPREAD_AMMO, BLANK, KEY }
        public EmptyBottleContents Contents;
        public override void MidGameSerialize(List<object> values) { values.Add((int)Contents); }
        public override void MidGameDeserialize(List<object> values)
        {
            if (values.Count == 1) Contents = (EmptyBottleContents)values[0];
        }
    }

    class HeartDispenser { public static int CurrentHalfHeartsStored; }
    class RecoveryPickupRefs
    {
        public int WriteId(int id, byte kind) { return id; }
        public int StoreId(int id, byte kind) { return id; }
        public int ReadId(int id, byte kind) { return id; }
    }
    class PlayerOrbitalItem : PassiveItem { public PlayerOrbital OrbitalPrefab; }
    class PlayerOrbital { public T GetComponent<T>() { throw new Exception("orbital"); } }
    class BabyDragunController { public BabyDragunController HeadAnimator; public tk2dBaseSprite sprite; }
    class tk2dBaseSprite { public object Collection; public int spriteId; public void SetSprite(object collection, int id) { throw new Exception("sprite"); }
        public void SetSprite(string name) { throw new Exception("unexpected flask"); }
    }
    class ChestTeleporterItem : PlayerItem { }
    static class AkSoundEngine { public static int events; public static void PostEvent(string name, GameObject target) { events++; } }

    public partial class EtgMultiplayerPlugin
    {
        private Guid sharedKeyRun = wireSessionId;
        const int PeerTimeout = 10, MaxRecoveryBytes = 1024 * 1024;
        readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        void RetirePedestalView(NetPickup entry) { throw new Exception("pedestal"); }
        void TakeOverChestCarry(ChestTeleporterItem item) { throw new Exception("chest"); }
        void ReconstructMergedVolley(Gun gun, PickupState state) { throw new Exception("gun"); }
        void ClearSharedKeyFloorState() { sharedKeyOrders.Clear(); sharedKeyLeases.Clear(); }
        FieldInfo ResolveRecoveryPassive(PassiveItem passive, PlayerController player) { throw new Exception("passive"); }
        private int sharedKeyFloor = 1, sharedKeyBalance;
        private long sharedKeyVersion;
        class PlayerVitals { public int flags; public float lastPacket = Time.unscaledTime; public string equipText = "558"; }
        readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals> { { 1, new PlayerVitals() } };
        private Vector2 holderPosition;
        private bool TryCoopPosition(int slot, out Vector2 position) { position = holderPosition; return inReach; }
        private void AdvanceSharedKeysFloor(int floor) { sharedKeyFloor = floor; }
        private void ApplySharedKeyMirror(int balance, long version) { sharedKeyBalance = balance; sharedKeyVersion = version; }
        private void ReceiveSharedKeyShrineReceipt(SharedKeyPacket packet, Peer peer) { throw new Exception("shrine"); }
        private bool SharedKeysActive = true, HasManualPeer = true;
        static bool SharedKeyCastle() { return false; }
        bool LocalShopHasAffordableKey() { throw new Exception("shop probe"); }
        void DoorLog(string tag, string message) { throw new Exception(message); }
        private class BottleState
        {
            public float sharedKeyNextSnapshot;
            public SharedKeyOrder sharedKeyBuying;
            public SharedKeyOrder grappleOrder;
            public readonly Dictionary<SharedKeyPurchase, long> grappleHits = new Dictionary<SharedKeyPurchase, long>();
            public readonly Dictionary<Transform, SharedKeyStock> sharedKeyStocks = new Dictionary<Transform, SharedKeyStock>();
            public readonly Dictionary<EmptyBottleItem, SharedKeyPacket> sharedKeyBottles =
                new Dictionary<EmptyBottleItem, SharedKeyPacket>();
            public readonly SharedKeyBottleBook sharedKeyBottleBook = new SharedKeyBottleBook();
            public long sharedKeyProbe, sharedKeyProbePending;
            public readonly Dictionary<Guid, SharedKeyAvailability> sharedKeyAvailability = new Dictionary<Guid, SharedKeyAvailability>();
        }
        private readonly BottleState sharedKeysLocalState = new BottleState();

        private NetPickup Ground(int netId, PickupObject item, Guid owner, float distance)
        {
            Instance = this;
            item.transform.position = new Vector2(distance, 0);
            var entry = new NetPickup { pickup = item, netId = netId, owner = owner, position = item.transform.position,
                debris = new DebrisObject { gameObject = item.gameObject }, pickupObjectId = item.PickupObjectId,
                state = CapturePickupState(item) };
            TrackPickup(entry);
            if (IsClient) StaticReferenceManager.AllDebris.Add(entry.debris);
            return entry;
        }

        private byte[] ProcessRequest(byte[] request, bool accepted)
        {
            Instance = this;
            claim = null;
            Check(TryHandleSharedKeyPacketFromClient(request, 0, request.Length, peers[manualPeer]), "authority route");
            SharedKeyPacket reply;
            Check(SharedKeyWire.TryDecode(claim, out reply) && reply.Phase == (accepted ? SharedKeyPhase.Committed : SharedKeyPhase.Rejected),
                "expected acceptance=" + accepted);
            return claim;
        }

        private void Confirm(byte[] receipt)
        {
            Instance = this;
            Check(TryHandleSharedKeyPacketFromHost(receipt, 0, receipt.Length), "client route");
            TickSharedKeys();
        }

        private static void TestBottlePickups()
        {
            Add(new EmptyBottleItem(), 558);
            Add(new SilencerItem(), 224);
            var player = GameManager.Instance.PrimaryPlayer;
            var bottle = new EmptyBottleItem { PickupObjectId = 558 };
            player.activeItems.Add(bottle);
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin { hosting = true };
            host.peers[host.manualPeer] = new Peer { participantId = client.participantId };
            host.sharedKeyLedger.ResetForNewRun(wireSessionId, 0);
            var ground = host.Ground(12, new SilencerItem { PickupObjectId = 224 }, Guid.Empty, 3.5f);
            client.Ground(12, new SilencerItem { PickupObjectId = 224 }, Guid.Empty, 3.5f);
            Check(!SharedKeyBottleFillPrefix(bottle, player) && bottle.Contents == Contents.NONE && client.claim != null,
                "public blank must not fill before host retirement");
            byte[] request = client.claim;
            byte[] receipt = host.ProcessRequest(request, true);
            Check(ground.claimed && !host.netPickupsById.ContainsKey(12) && host.pickupOutcomes[12].slot == 255,
                "only retirement, never immediate pickup");
            host.ProcessRequest(request, true);
            client.Confirm(receipt);
            Check(bottle.Contents == Contents.BLANK && client.recoveryWrites == 1, "winner gets one blank");
            bottle.Contents = Contents.NONE;
            client.Confirm(receipt);
            Instance = host;
            Check(!host.FilterEquipmentPickup(ground.pickup, player) && bottle.Contents == Contents.NONE
                && host.nativePickups == 0 && host.credits == 0, "no double benefit on replay or contact");
            int net = 13;
            foreach (PickupObject item in new PickupObject[] { new HealthPickup { PickupObjectId = 73, healAmount = .5f },
                new HealthPickup { PickupObjectId = 85, healAmount = 1f }, new AmmoPickup { PickupObjectId = 78 },
                new AmmoPickup { PickupObjectId = 600, mode = AmmoPickup.AmmoPickupMode.SPREAD_AMMO } })
            {
                StaticReferenceManager.AllDebris.Clear();
                var owner = client.participantId;
                host.Ground(net, item, owner, 4.99f);
                client.Ground(net, item, owner, 4.99f);
                item.gameObject.SetActive(true);
                Check(!SharedKeyBottleFillPrefix(bottle, player), "full player can store");
                byte[] store = client.claim;
                host.playerVitals[1].equipText = "250";
                client.Confirm(host.ProcessRequest(store, false));
                Check(bottle.Contents == Contents.NONE && !client.BottleOrderPending(bottle), "no holder, no fill");
                host.playerVitals[1].equipText = "558";
                host.netPickupsById[net].owner = host.participantId;
                host.ProcessRequest(store, false);
                host.netPickupsById[net].owner = owner;
                item.transform.position = new Vector2(5, 0);
                host.ProcessRequest(store, false);
                item.transform.position = new Vector2(4, 0);
                Instance = client;
                SharedKeyBottleFillPrefix(bottle, player);
                request = client.claim;
                client.Confirm(host.ProcessRequest(request, true));
                host.ProcessRequest(store, false);
                Check(!host.netPickupsById.ContainsKey(net) && (int)bottle.Contents == new int[] { 1, 2, 3, 6 }[net - 13], "private portion " + net);
                bottle.Contents = Contents.NONE;
                net++;
            }
            StaticReferenceManager.AllDebris.Clear();
            ground = host.Ground(net, new SilencerItem { PickupObjectId = 224 }, Guid.Empty, 3.5f);
            client.Ground(net, new SilencerItem { PickupObjectId = 224 }, Guid.Empty, 3.5f);
            client.Ground(net + 1, new HealthPickup { PickupObjectId = 120, armorAmount = 1 }, Guid.Empty, 1);
            player.dispenser = new HeartDispenser();
            HeartDispenser.CurrentHalfHeartsStored = 2;
            Check(SharedKeyBottleFillPrefix(bottle, player) && !client.BottleOrderPending(bottle), "dispenser before debris");
            player.dispenser = null;
            var fairy = new AIActor { PrimaryDisplayName = "#GUNFAIRY_ENCNAME" };
            fairy.encounterTrackable = fairy.journalData = fairy;
            player.CurrentRoom.enemies.Add(fairy);
            Check(SharedKeyBottleFillPrefix(bottle, player) && !client.BottleOrderPending(bottle), "fairy before debris");
            player.CurrentRoom.enemies.Clear();
            Check(!SharedKeyBottleFillPrefix(bottle, player), "ignore armor");
            Instance = host;
            host.FilterEquipmentPickup(ground.pickup, player);
            client.Confirm(host.ProcessRequest(client.claim, false));
            Check(host.nativePickups == 1 && bottle.Contents == Contents.NONE, "ordinary claim wins first");
            StaticReferenceManager.AllDebris.Clear();
            ground = host.Ground(net + 2, new SilencerItem { PickupObjectId = 224 }, host.participantId, 4);
            StaticReferenceManager.AllDebris.Add(ground.debris);
            Check(!SharedKeyBottleFillPrefix(bottle, player) && bottle.Contents == Contents.BLANK && ground.claimed, "host bottle retires synchronously");
            Console.WriteLine("PASS bottle ground: public/private, priority, full health/ammo, strict reach, holder, race and replay");
            TestDelayedBottleFill<SilencerItem>(224, Contents.BLANK);
            TestDelayedBottleFill<KeyBulletPickup>(67, Contents.KEY);
        }

        private static void TestDelayedBottleFill<T>(int id, Contents expected) where T : PickupObject, new()
        {
            var player = GameManager.Instance.PrimaryPlayer;
            StaticReferenceManager.AllDebris.Clear();
            player.activeItems.Clear();
            var bottle = new EmptyBottleItem { PickupObjectId = 558 };
            player.activeItems.Add(bottle);
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin { hosting = true };
            host.peers[host.manualPeer] = new Peer { participantId = client.participantId };
            host.sharedKeyLedger.ResetForNewRun(wireSessionId, 0);
            var source = host.Ground(51, new T { PickupObjectId = id }, Guid.Empty, 3);
            client.Ground(51, new T { PickupObjectId = id }, Guid.Empty, 3);
            Check(!SharedKeyBottleFillPrefix(bottle, player) && client.claim != null, "requested ground fill");
            byte[] delayed = host.ProcessRequest(client.claim, true);
            Check(source.claimed && host.pickupOutcomes[51].slot == 255, "source retired before confirmation");

            // Only the fill reply is delayed. The same client is still on this floor.
            Time.unscaledTime += 21f;
            Instance = client;
            client.claim = null;
            client.TickSharedKeys();
            Check(bottle.Contents == Contents.NONE, "no speculative fill");
            byte[] retry = client.claim;
            client.claim = null;
            Time.unscaledTime += 1f;
            client.TickSharedKeys();
            Check(client.claim == null, "slow retry while confirmation is delayed");
            client.Confirm(delayed);
            Check(bottle.Contents == expected, "late confirmation lost retired pickup " + id);
            Check(retry != null && !client.BottleOrderPending(bottle), "retry until confirmation");
            byte[] replay = host.ProcessRequest(retry, true);
            bottle.Contents = Contents.NONE;
            client.Confirm(replay);
            Check(bottle.Contents == Contents.NONE && client.recoveryWrites == 1
                && host.pickupOutcomes.Count == 1 && host.sharedKeyLedger.SharedKeyCount == 0,
                "replayed fill cannot grant twice or spend a bottled key");
            Console.WriteLine("PASS late bottle confirmation after retirement: " + expected + ", retry and duplicate reply");
        }

        private static EmptyBottleItem RestoreBottle(EtgMultiplayerPlugin client, EmptyBottleItem bottle, EtgMultiplayerPlugin original = null)
        {
            Instance = original ?? client;
            var player = GameManager.Instance.PrimaryPlayer;
            var equipment = new List<RecoveryEquipment> { CaptureRecoveryEquipment(bottle) };
            var stream = new MemoryStream();
            var refs = new RecoveryPickupRefs();
            WriteRecoveryEquipment(new BinaryWriter(stream), equipment, 3, refs);
            Instance = client;
            equipment.Clear();
            stream.Position = 0;
            ReadRecoveryEquipment(new BinaryReader(stream), equipment, 3, 32, refs);
            player.activeItems.Clear();
            client.sharedKeysLocalState.sharedKeyBottles.Clear();
            var restored = (EmptyBottleItem)client.CreateRecoveryItem(equipment[0], player);
            Check(client.MountRecoveryItem(restored, equipment[0], player), "recovery mount");
            client.DeserializeRecoveryItem(restored, equipment[0]);
            return restored;
        }

        private struct Share : PickupSharingService.Port<NetPickup>
        {
            public EtgMultiplayerPlugin host;
            public float distance;
            public Guid LocalOwner { get { return host.participantId; } }
            public bool Client { get { return false; } }
            public int LocalSlot { get { return 0; } }
            public bool Settling { get { return host.settlementPending; } }
            public int Id(NetPickup entry) { return entry.netId; }
            public Guid Owner(NetPickup entry) { return entry.owner; }
            public bool Active(NetPickup entry) { return entry.pickup.gameObject.active; }
            public Vector2 Position(NetPickup entry) { return entry.position; }
            public RoomHandler Room(Vector2 position) { return position.GetAbsoluteRoom(); }
            public bool CanUse() { return !Settling; }
            public bool Find(int id, out NetPickup entry) { return host.netPickupsById.TryGetValue(id, out entry); }
            public bool Claimed(NetPickup entry) { return entry.claimed; }
            public bool PendingClaim(NetPickup entry) { return entry.pendingClaim; }
            public bool Pending(NetPickup entry) { return entry.pendingShare; }
            public void SetPending(NetPickup entry, bool value) { entry.pendingShare = value; }
            public bool Reach(int slot, NetPickup entry) { return PickupSharingService.WithinRadius(distance * distance); }
            public void Send(NetPickup entry) { throw new Exception("remote send"); }
            public bool HasOutcome(NetPickup entry) { return host.pickupOutcomes.ContainsKey(entry.netId); }
            public void Rainbow(NetPickup entry) { Check(entry.rainbowGroup == null, "not rainbow"); }
            public void Show(NetPickup entry) { entry.owner = Guid.Empty; entry.pickup.gameObject.SetActive(true); }
            public void CountAndLog(NetPickup entry) { host.publishedPickupIds.Add(entry.netId); }
            public void Publish(NetPickup entry) { host.PublishPickupDefinition(entry); }
        }

        private static void TestKeyBottles()
        {
            var player = GameManager.Instance.PrimaryPlayer;
            var failures = new List<string>();
            foreach (string path in new string[] { "self", "A to B", "host to B", "recovery", "host recovery" })
            {
                StaticReferenceManager.AllDebris.Clear();
                player.activeItems.Clear();
                var bottle = new EmptyBottleItem { PickupObjectId = 558, picked = true };
                player.activeItems.Add(bottle);
                var host = new EtgMultiplayerPlugin { hosting = true };
                host.sharedKeyLedger.ResetForNewRun(wireSessionId, 0);
                var owner = path.StartsWith("host") ? host : new EtgMultiplayerPlugin { IsClient = true };
                var winner = path == "self" || path == "recovery" ? owner : new EtgMultiplayerPlugin { IsClient = true };
                host.peers[host.manualPeer] = new Peer { participantId = owner.participantId };
                var source = host.Ground(51, new KeyBulletPickup { PickupObjectId = 67 }, Guid.Empty, 3);
                if (owner == host) StaticReferenceManager.AllDebris.Add(source.debris);
                else owner.Ground(51, new KeyBulletPickup { PickupObjectId = 67 }, Guid.Empty, 3);
                Check(!SharedKeyBottleFillPrefix(bottle, player), "tracked key");
                if (owner != host) owner.Confirm(host.ProcessRequest(owner.claim, true));
                Check(source.claimed && bottle.Contents == Contents.KEY && host.sharedKeyLedger.SharedKeyCount == 0, "confirmed key, no credit");
                var stale = owner.sharedKeysLocalState.sharedKeyBottles[bottle];
                stale.Flags = SharedKeyBottleBook.Drink;
                if (path.EndsWith("recovery"))
                {
                    var stream = new MemoryStream();
                    WriteSharedKeyCheckpoint(new BinaryWriter(stream), host.ExportSharedKeyCheckpoint());
                    stream.Position = 0;
                    host = new EtgMultiplayerPlugin { hosting = true, participantId = host.participantId };
                    host.ImportSharedKeyCheckpoint(ReadSharedKeyCheckpoint(new BinaryReader(stream), stream.Length, 1));
                    if (path == "host recovery") winner = host;
                    bottle = RestoreBottle(winner, bottle, owner);
                    if (winner == host)
                    {
                        Check(!SharedKeyBottleDrinkPrefix(bottle, player) && bottle.Contents == Contents.NONE
                            && host.sharedKeyLedger.SharedKeyCount == 1, "host restored confirmed key");
                        bottle.Contents = Contents.KEY;
                        Check(!SharedKeyBottleDrinkPrefix(bottle, player) && host.sharedKeyLedger.SharedKeyCount == 1,
                            "KEY integer cannot mint on host");
                        continue;
                    }
                }
                else
                {
                    Instance = owner;
                    player.activeItems.Remove(bottle);
                    var dropped = new EmptyBottleItem { PickupObjectId = 558, picked = true, Contents = bottle.Contents };
                    SharedKeyBottleCopyPostfix(dropped, bottle);
                    dropped.transform.position = origin;
                    if (owner == host) host.RegisterOwnedHostPickup(558, dropped, host.participantId);
                    else host.Receive(owner.Request(1, CapturePickupState(dropped)));
                    var ground = new List<NetPickup>(host.netPickupsById.Values)[0];
                    host.ProcessRequest(SharedKeyWire.Encode(stale), false);
                    var claim = BuildPickupControl(MsgPickupClaim, ground.netId);
                    if (owner != winner)
                    {
                        host.peers[host.manualPeer].participantId = winner.participantId;
                        host.HandlePickupClaim(claim, host.manualPeer);
                        Check(!ground.claimed && host.claim[4] == MsgPickupReject, "private bottle cannot transfer");
                        var share = new Share { host = host, distance = 2.51f };
                        Check(!PickupSharingService.Authorize<NetPickup, Share>(share, ground.netId, owner.participantId, 1), "outside publish radius");
                        share.distance = 2.5f;
                        Check(PickupSharingService.Authorize<NetPickup, Share>(share, ground.netId, owner.participantId, 1)
                            && host.publishedPickupIds.Contains(ground.netId), "owner explicitly publishes");
                    }
                    host.HandlePickupClaim(claim, host.manualPeer);
                    host.HandlePickupClaim(claim, host.manualPeer);
                    var outcome = host.pickupOutcomes[ground.netId];
                    Check(outcome.winner == winner.participantId, "winner identity");
                    host.peers[host.manualPeer].participantId = owner.participantId;
                    host.ProcessRequest(SharedKeyWire.Encode(stale), false);
                    Instance = winner;
                    int id;
                    Vector2 position;
                    var state = ReadPickupMessage(outcome.packet, out id, out position);
                    bottle = new EmptyBottleItem { PickupObjectId = 558 };
                    winner.ApplyPickupState(bottle, state, false);
                    bottle.Pickup(player);
                    winner.ApplyPickupState(bottle, state, true, true);
                }
                host.peers[host.manualPeer] = new Peer { participantId = winner.participantId };
                Check(bottle.Contents == Contents.KEY, "native content survived " + path);
                winner.claim = null;
                Check(!SharedKeyBottleDrinkPrefix(bottle, player), "host only");
                if (winner.claim == null) { failures.Add(path + ": KEY but no request"); continue; }
                var request = winner.claim;
                winner.Confirm(host.ProcessRequest(request, true));
                winner.Confirm(host.ProcessRequest(request, true));
                Check(host.sharedKeyLedger.SharedKeyCount == 1 && bottle.Contents == Contents.NONE, path + " exactly once and clear");
            }
            Check(failures.Count == 0, string.Join("; ", failures));
            var unbacked = new EtgMultiplayerPlugin { IsClient = true };
            var old = RestoreBottle(unbacked, new EmptyBottleItem { PickupObjectId = 558, Contents = Contents.KEY });
            Check(!SharedKeyBottleDrinkPrefix(old, player) && unbacked.claim == null, "legacy content has no guessed receipt");
            Console.WriteLine("PASS confirmed key: self, A to B, host to B, checkpoint and inventory restore, repeated claim and drink");
        }
    }
}
