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
