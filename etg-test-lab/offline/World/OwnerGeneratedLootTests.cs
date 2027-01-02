using System;
using System.Collections;
using System.Collections.Generic;
using Contents = EtgMultiplayer.EmptyBottleItem.EmptyBottleContents;

namespace EtgMultiplayer
{
    enum CustomSynergyType { TWO_KINDS_OF_PEOPLE }
    class GenericLootTable
    {
        public readonly List<WeightedGameObject> items = new List<WeightedGameObject>();
        public List<WeightedGameObject> GetCompiledRawItems() { return items; }
    }
    class ShovelGunModifier
    {
        public int m_goodDigsUsed, NumberOfGoodDigs = 5, NumberOfGoodDigsAddedBySynergy = 5;
        public GenericLootTable GoodDigLootTable = new GenericLootTable(), BadDigLootTable = new GenericLootTable(),
            SynergyGoodDigLootTable = new GenericLootTable(), SynergyBadDigLootTable = new GenericLootTable();
    }
    public partial class EtgMultiplayerPlugin
    {
        class RemoteGunVfxLease { public uint? lastReloadSceneDigPoseSequence; }
        class WeaponState { public Dictionary<int, RemoteGunVfxLease> remoteGunVfxLeases = new Dictionary<int, RemoteGunVfxLease>(); }
        readonly WeaponState weaponsState = new WeaponState();
        readonly Dictionary<uint, int> paidHearts = new Dictionary<uint, int>();
        uint heartLastNativeWithdrawTxn;
        bool synergy;
        bool RemoteHasLoadoutSynergy(int slot, CustomSynergyType type) { return slot == 1 && synergy; }
        int coinEntryErrors, nativeCoins, nativeGround;
        bool IsLoadingLevelForCoins() { return GameManager.Instance.IsLoadingLevel; }
        void ObserveCurrencyNow(PickupObject pickup) { nativeCoins++; }
        void ObserveLocalDrop(PickupObject pickup, DebrisObject debris) { nativeGround++; }
        string EvaluateGroundLootVerdict(PickupObject pickup, out DebrisObject debris)
        {
            debris = new DebrisObject { gameObject = pickup.gameObject };
            return IsNetworkGroundPickup(pickup) ? "tracked" : null;
        }

        private static DebrisObject SpawnNativeReward(int id)
        {
            var item = PickupObjectDatabase.GetById(id);
            var debris = LootEngine.SpawnItem(item.gameObject, origin, Vector2.zero, 0, true, false, false);
            WorldLootSpawnPostfix(item.gameObject, debris);
            return debris;
        }

        int rolls;
        private IEnumerator FixedDig(int id)
        {
            yield return null;
            rolls++;
            if (id != 0) SpawnNativeReward(id);
        }

        private void Dig(Gun gun, int id)
        {
            Instance = this;
            IEnumerator routine = FixedDig(id);
            OwnerDigPostfix(gun, ref routine);
            int before = rolls;
            Check(routine.MoveNext() && diggingGun == null, "dig scope does not cross native yield");
            Check(!routine.MoveNext() && diggingGun == null && rolls == before + 1, "exactly one owner roll");
        }

        private void Throw(EmptyBottleItem bottle, int id)
        {
            Instance = this;
            BottleThrowPrefix(bottle, GameManager.Instance.PrimaryPlayer);
            SpawnNativeReward(id);
            bottle.Contents = Contents.NONE;
            BottleThrowFinalizer(bottle);
        }

        private static KeyBulletPickup PersonalKey(PlayerController player, int count = 1)
        {
            var key = new KeyBulletPickup { PickupObjectId = 67, numberKeyBullets = count };
            key.transform.position = origin;
            personalSources[key] = new NpcPersonalRewardSource { player = player };
            return key;
        }

        private static void TestPersonalKeys()
        {
            var player = GameManager.Instance.PrimaryPlayer;
            var other = new PlayerController();
            var host = new EtgMultiplayerPlugin { hosting = true, holderPosition = origin };
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var peer = new Peer { participantId = client.participantId };
            host.peers[host.manualPeer] = peer;
            host.sharedKeyLedger.ResetForNewRun(wireSessionId, 0);
            Instance = host;
            var local = PersonalKey(player, 2);
            local.Contact(other, true);
            host.CheckpointLocalBlocked = true;
            local.Contact(player, true);
            host.CheckpointLocalBlocked = false;
            host.ready = false;
            local.Contact(player, true);
            Check(!local.latched && local.gameObject.active && host.credits == 0, "blocked host keeps personal key");
            host.ready = true;
            local.Contact(player, true);
            host.FilterEquipmentPickup(local, player);
            Check(local.latched && !local.gameObject.active && local.nativeGrants == 0 && host.credits == 1
                && host.sharedKeyLedger.SharedKeyCount == 2, "host amount and one retirement");

            Instance = client;
            var key = PersonalKey(player);
            key.Contact(other, true);
            client.clientRecoveryRequired = true;
            key.Contact(player, true);
            client.clientRecoveryRequired = false;
            client.recoveryWritable = false;
            key.Contact(player, true);
            Check(!key.latched && client.sends == 0 && key.gameObject.active, "no non-owner or unsaved request");
            client.recoveryWritable = true;
            key.Contact(player, true);
            key.Contact(player, true);
            var request = client.sent;
            Check(client.sends == 1 && !key.latched && key.gameObject.active && key.nativeGrants == 0,
                "collision retries wait for authority without native grant");
            var room = origin.GetAbsoluteRoom();
            host.Receive(request);
            Check(host.sends == 0, "unrelated room cannot grant a personal key");
            room.IsWinchesterArcadeRoom = true;
            host.currentEnvelopeBinding = 12;
            host.Receive(request);
            host.currentEnvelopeBinding = peer.originBinding;
            peer.participantId = Guid.NewGuid();
            host.Receive(request);
            peer.participantId = client.participantId;
            var vitals = host.playerVitals[peer.assignedSlot];
            vitals.flags = 1;
            host.Receive(request);
            vitals.flags = 0;
            vitals.lastPacket = Time.unscaledTime - 4f;
            host.Receive(request);
            vitals.lastPacket = Time.unscaledTime;
            host.holderPosition = new Vector2(10, 7);
            host.Receive(request);
            host.holderPosition = origin;
            peer.recoveryRequired = true;
            host.Receive(request);
            peer.recoveryRequired = false;
            Check(host.credits == 1 && host.sends == 0, "identity, lag and recovery cannot spend the request");
            host.Receive(request);
            var firstAck = host.sent;
            host.Receive(request);
            Check(host.credits == 2 && host.publications == 0 && host.sharedKeyLedger.SharedKeyCount == 3
                && BitConverter.ToInt32(host.sent, 12) == BitConverter.ToInt32(firstAck, 12), "duplicate returns original receipt");
            Instance = client;
            client.currentEnvelopeBinding = 12;
            client.HandlePickupDropAck(firstAck);
            Check(key.gameObject.active && client.pendingRoomClearDrops.Count == 1, "stale binding cannot retire");
            byte[] saved = EncodePickupState(CaptureNpcPersonalGroundState(key));
            var restoredState = DecodePickupStateCore(saved, 0, saved.Length, null);
            var restored = PersonalKey(player);
            RestoreNpcPersonalGroundKey(restored, restoredState);
            var resumed = new EtgMultiplayerPlugin { IsClient = true, participantId = client.participantId };
            resumed.pickupGrantAndIdentity.RestoreDropId(client.nextDropId);
            Instance = resumed;
            restored.Contact(player, true);
            Check(resumed.nextDropId == client.nextDropId && personalSources[restored].keyOperation == personalSources[key].keyOperation,
                "journal round trip reuses the in-flight operation");
            host.Receive(resumed.sent);
            Instance = resumed;
            resumed.HandlePickupDropAck(host.sent);
            resumed.HandlePickupDropAck(firstAck);
            restored.Contact(player, true);
            Check(!restored.gameObject.active && restored.latched && resumed.sends == 1 && resumed.sharedKeyBalance == 0
                && host.credits == 2, "reconnect retires once, ACK never changes the mirror");
            byte[] snapshot = SharedKeyWire.Encode(host.SharedKeySnapshot());
            resumed.TryHandleSharedKeyPacketFromHost(snapshot, 0, snapshot.Length);
            resumed.TryHandleSharedKeyPacketFromHost(snapshot, 0, snapshot.Length);
            Check(resumed.sharedKeyBalance == 3, "authoritative balance converges");
            var replay = PersonalKey(player);
            replay.Contact(player, true);
            host.Receive(resumed.sent);
            Check(BitConverter.ToInt32(host.sent, 12) == 0 && host.credits == 2, "fresh operation cannot redeem same arcade reward");
            Instance = resumed;
            resumed.HandlePickupDropAck(host.sent);
            Check(!replay.latched && replay.gameObject.active, "negative receipt does not consume key");
            host.hostFloorCounter = peer.loadedFloor = 2;
            int replies = host.sends;
            host.Receive(request);
            Check(host.credits == 2 && host.sends == replies, "old floor request ignored even with a receipt");
            room.IsWinchesterArcadeRoom = false;
            Instance = resumed;
            resumed.myFloor = 2;
            var cached = PersonalKey(player, 2);
            cached.PickupObjectId = 147;
            Add(new KeyBulletPickup { numberKeyBullets = 2 }, 147);
            cached.Contact(player, true);
            host.Receive(resumed.sent);
            Check(host.sends == replies && host.credits == 2, "entrance alone does not authorize a cached chest");
            vitals.equipText = "558,573";
            host.Receive(resumed.sent);
            Check(host.sharedKeyLedger.SharedKeyCount == 5 && host.credits == 3, "cached chest credits template quantity");
            Instance = resumed;
            resumed.HandlePickupDropAck(host.sent);
            Check(!cached.gameObject.active, "cached iron key retired after receipt");
            vitals.equipText = "558";
            StaticReferenceManager.AllNpcs.Add(new TalkDoerLite { name = "NPC_Synergrace(Clone)", ParentRoom = room });
            var wrongCount = PersonalKey(player, 2);
            wrongCount.Contact(player, true);
            host.Receive(resumed.sent);
            Check(BitConverter.ToInt32(host.sent, 12) == 0 && host.credits == 3, "reject amount differing from template");
            Instance = resumed;
            resumed.HandlePickupDropAck(host.sent);
            Check(wrongCount.gameObject.active && !wrongCount.latched, "rejected amount leaves personal key on ground");
            var synergy = PersonalKey(player);
            synergy.Contact(player, true);
            host.Receive(resumed.sent);
            host.Receive(resumed.sent);
            StaticReferenceManager.AllNpcs.Clear();
            Check(host.sharedKeyLedger.SharedKeyCount == 6 && host.credits == 4, "same-source personal NPC drop");
            Instance = resumed;
            foreach (int id in new int[] { 727, 392, 67 })
            {
                var special = PersonalKey(player);
                special.PickupObjectId = id;
                special.IsRatKey = id == 67;
                Check(resumed.FilterEquipmentPickup(special, player), "special key retains personal native path");
            }
            personalSources.Clear();
            Console.WriteLine("PASS personal NPC keys: latch, authority, amount, replay, recovery, mirror, floor and special keys");
        }

        private sealed class StartingPassive : PassiveItem
        {
            internal Action DuringPickup;

            public override void Pickup(PlayerController player)
            {
                if (!EquipmentPickupPrefix(this, player)) return;
                if (DuringPickup != null) DuringPickup();
                if (EquipmentPickupPrefix(this, player)) player.passiveItems.Add(this);
            }
        }

        private static void TestParadoxStartingPassive()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true, sinceLastRx = 2.1f };
            Instance = client;
            var player = GameManager.Instance.PrimaryPlayer = new PlayerController { characterIdentity = PlayableCharacters.Eevee };
            player.startingPassiveItemIds.Add(450);
            var ground = new StartingPassive { PickupObjectId = 450 };
            var starter = new StartingPassive { PickupObjectId = 450, DuringPickup = () => ground.Pickup(player) };
            PickupStartingPassive(starter, player);
            Check(player.passiveItems.Count == 1 && player.passiveItems[0] == starter,
                "downlink silence lost Paradox starter or admitted same-ID ground item");
            Check(client.sends == 0 && client.claim == null && client.netPickupsByObject.Count == 0,
                "starting passive entered world arbitration");
            starter.DuringPickup = null;
            starter.Pickup(player);
            ground.Pickup(player);
            PickupStartingPassive(new StartingPassive { PickupObjectId = 301 }, player);
            player.characterIdentity = PlayableCharacters.Pilot;
            PickupStartingPassive(ground, player);
            player.characterIdentity = PlayableCharacters.Eevee;
            client.sinceLastRx = 0;
            client.clientRecoveryRequired = true;
            PickupStartingPassive(ground, player);
            client.clientRecoveryRequired = false;
            client.CheckpointLocalBlocked = true;
            PickupStartingPassive(ground, player);
            Check(player.passiveItems.Count == 1, "non-starter or restored inventory bypassed pickup rules");

            Instance = new EtgMultiplayerPlugin { hosting = true };
            player.passiveItems.Clear();
            PickupStartingPassive(ground, player);
            Check(player.passiveItems.Count == 1 && player.passiveItems[0] == ground, "host starter");
            Console.WriteLine("PASS Paradox native starting passive, ground isolation and restore");
        }

        private static void TestGeneratedLoot()
        {
            var player = GameManager.Instance.PrimaryPlayer;
            var gun = new Gun { CurrentOwner = player, shovel = new ShovelGunModifier() };
            Add(gun, 550);
            foreach (int id in new int[] { 67, 224, 73 })
            {
                var row = new WeightedGameObject { gameObject = PickupObjectDatabase.GetById(id).gameObject, weight = 1 };
                gun.shovel.GoodDigLootTable.items.Add(row);
                gun.shovel.SynergyGoodDigLootTable.items.Add(row);
            }
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin { hosting = true, holderPosition = origin };
            host.sharedKeyLedger.ResetForNewRun(wireSessionId, 0);
            var peer = new Peer { participantId = client.participantId, remoteGunId = 550 };
            host.remotePlayers[1] = host.peers[host.manualPeer] = peer;
            var lease = new RemoteGunVfxLease { lastReloadSceneDigPoseSequence = 20 };
            host.weaponsState.remoteGunVfxLeases[1] = lease;
            client.Dig(gun, 0);
            client.Dig(gun, 68);
            gun.ClipShotsRemaining = 1;
            client.Dig(gun, 224);
            gun.ClipShotsRemaining = 0;
            host.Dig(gun, 224);
            Check(host.nativeGround == 1 && client.nativeCoins == 1 && host.sends == 0 && client.sends == 0,
                "empty roll, native currency, nonempty clip and host registration");
            gun.shovel.m_goodDigsUsed = 1;
            client.Dig(gun, 67);
            Check(client.sends == 1 && client.pendingRoomClearDrops.Count == 1, "source request at dig spawn");
            var request = client.sent;
            peer.remoteGunId = 12;
            host.Receive(request);
            Check(host.publications == 0, "no shovel no reward");
            peer.remoteGunId = 550;
            host.Receive(request);
            host.Receive(request);
            int net = BitConverter.ToInt32(host.sent, 12);
            Check(host.publications == 1 && host.netPickupsById[net].owner == Guid.Empty, "only one public ordinary key");
            Instance = client;
            client.HandlePickupDropAck(host.sent);
            client.HandlePickupSpawn(host.definition);
            client.DrainPendingPickupSpawns();
            ((KeyBulletPickup)client.netPickupsById[net].pickup).Contact(player, true);
            Instance = host;
            host.HandlePickupClaim(client.claim, host.manualPeer);
            host.HandlePickupClaim(client.claim, host.manualPeer);
            Check(host.sharedKeyLedger.SharedKeyCount == 1 && host.credits == 1, "one real key claim");
            gun.shovel.m_goodDigsUsed = 2;
            client.Dig(gun, 224);
            host.Receive(client.sent);
            lease.lastReloadSceneDigPoseSequence = 21;
            client.Dig(gun, 224);
            host.Receive(client.sent);
            Check(host.publications == 1, "duplicate dig and same-room good dig refused");
            var second = new Vector2(22, 7);
            host.holderPosition = second;
            foreach (int id in new int[] { 78, 224, 224 })
            {
                int used = id == 78 ? 2 : 6;
                var state = new PickupState { pickupId = id, kind = 4, extra = { ShovelDrop, used } };
                byte[] packet = BuildPickupMessage(MsgPickupDrop, 20 + id + (host.synergy ? 1 : 0), state, second, client.participantId, 1);
                PickupWireBytes.Write(packet, 5, (ushort)1);
                host.Receive(packet);
                Check(host.publications == (host.synergy ? 2 : 1), "loot table and synergy budget " + id);
                if (id == 224) host.synergy = true;
            }
            net = BitConverter.ToInt32(host.sent, 12);
            Check(host.netPickupsById[net].owner == client.participantId, "blank private to digger");
            host.HandlePickupClaim(BuildPickupControl(MsgPickupClaim, net), host.manualPeer);
            Check(host.pickupOutcomes[net].winner == client.participantId, "one digger wins blank");
            host.holderPosition = origin;
            Instance = client;
            player.activeItems.Clear();
            StaticReferenceManager.AllDebris.Clear();
            var bottle = new EmptyBottleItem { PickupObjectId = 558 };
            player.activeItems.Add(bottle);
            player.dispenser = new HeartDispenser();
            HeartDispenser.CurrentHalfHeartsStored = 1;
            Check(SharedKeyBottleFillPrefix(bottle, player), "native dispenser");
            bottle.Contents = Contents.HALF_HEART;
            client.heartLastNativeWithdrawTxn = 37;
            DispenserBottlePostfix(bottle, true);
            player.dispenser = null;
            client.Throw(bottle, 73);
            request = client.sent;
            host.paidHearts[36] = HeartDropPaid;
            host.Receive(request);
            Check(host.publications == 2, "unpaid dispenser");
            host.paidHearts[37] = HeartDropPaid;
            host.Receive(request);
            host.Receive(request);
            net = BitConverter.ToInt32(host.sent, 12);
            Check(host.publications == 3 && host.netPickupsById[net].owner == client.participantId
                && host.paidHearts[37] == 0, "return paid once, no re-split");
            host.holderPosition = Vector2.zero;
            host.Ground(99, new AmmoPickup { PickupObjectId = 78 }, client.participantId, 3);
            client.Ground(99, new AmmoPickup { PickupObjectId = 78 }, client.participantId, 3);
            Check(!SharedKeyBottleFillPrefix(bottle, player), "request ground ammo");
            client.Confirm(host.ProcessRequest(client.claim, true));
            host.holderPosition = origin;
            var storage = new System.IO.MemoryStream();
            WriteSharedKeyCheckpoint(new System.IO.BinaryWriter(storage), host.ExportSharedKeyCheckpoint());
            storage.Position = 0;
            host.ImportSharedKeyCheckpoint(ReadSharedKeyCheckpoint(new System.IO.BinaryReader(storage), storage.Length, 1));
            bottle = RestoreBottle(client, bottle);
            Check(bottle.Contents == Contents.AMMO && client.sharedKeysLocalState.sharedKeyBottles.ContainsKey(bottle)
                && host.sharedKeysLocalState.sharedKeyBottleBook.CanReturn(SharedKeyBottleBook.Source(1, 99), client.participantId,
                    (ushort)Contents.AMMO), "confirmed return right must survive checkpoint and remount");
            client.Throw(bottle, 78);
            host.Receive(client.sent);
            Check(host.publications == 4 && !host.sharedKeysLocalState.sharedKeyBottleBook.CanReturn(
                SharedKeyBottleBook.Source(1, 99), client.participantId, (ushort)Contents.AMMO), "return consumes original portion");
            host.Receive(client.Request(300, new PickupState { pickupId = 78, kind = 4, extra = { BottleReturn, 1, 99 } }));
            host.Receive(client.Request(301, new PickupState { pickupId = 67, kind = 4, flags = 1, extra = { ShovelDrop, 1 } }));
            host.Receive(client.Request(302, new PickupState { pickupId = 224, kind = 4, extra = { DispenserReturn, 36 } }));
            Check(host.publications == 4 && host.paidHearts[36] == HeartDropPaid, "no replay, forged equipment or substitute return");
            Instance = client;
            bottle.Contents = Contents.AMMO;
            int sends = client.sends;
            Check(SharedKeyBottleDrinkPrefix(bottle, player) && client.sends == sends, "direct drink never spawns");
            host.Throw(bottle, 78);
            Check(host.publications == 5 && host.nativeGround == 1, "host return registered once");
            Console.WriteLine("PASS owner generation: dig scope, key/blank, coin/null, table/budget, paid dispenser, ammo and direct drink");
        }
    }
}
