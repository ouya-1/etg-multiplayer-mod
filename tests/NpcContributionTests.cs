using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private Guid participantId = Guid.NewGuid();
        private bool recoveryRuntimeEnabled = true;
        private bool settlementPending, settlementFinalized, ClientRecoveryBlocked, CheckpointLocalBlocked;
        private object currentFloorDescriptor = new object();
        private int npcRewardOriginGeneration, writes;
        private bool writeFails;
        private bool receiptCurrent = true;
        private Action capturingEquipment;
        private Action beforeWrite;
        private ClientRecoveryJournal saved;
        private const int MaxPeers = 3, VitalsRecordSize = 1, WorldEnvelopeSize = 20,
            PickupSpawnLength = 16, MaxRecoveryBytes = 4 * 1024 * 1024,
            PickupStateMinimum = 10, MaxPickupStateBytes = 900;
        private const byte MsgWorldEnvelope = 1, MsgPickupDrop = 2;
        private const uint RecoveryMagic = 0x12345678;
        private sealed class PlayerVitals { }
        private sealed class PickupState { public byte kind = 1, flags = 1; public int pickupId, ammo, fixturePadding; }
        private sealed class RecoveryEquipment
        {
            public PickupState state;
            public readonly List<int> mergedGuns = new List<int>();
        }
        private sealed class RecoveryInventory { public readonly List<RecoveryEquipment> guns = new List<RecoveryEquipment>(); }
        private sealed class NpcRewardOrigin
        {
            public UnityEngine.Object owner;
            public PlayerController player;
            public PickupObject pickup;
            public Guid operation;
            public int requestedId;
            public DebrisObject debris;
        }
        partial void BindNpcRewardContribution(NpcRewardOrigin origin, object routine);
        partial void RecordNpcContributionReward(NpcRewardOrigin origin);
        partial void CompleteNpcContributionReward(NpcRewardOrigin origin, DebrisObject result, Exception failure);

        private void InitializeContributionFixture() { npcContributionHooksReady = true; }
        private static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
        private static void RequireRecovery(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
        private static RecoveryEquipment CaptureRecoveryEquipment(PickupObject pickup)
        {
            Gun gun = (Gun)pickup;
            if (Instance.capturingEquipment != null) Instance.capturingEquipment();
            if (gun.ammo < 0) throw new InvalidDataException("fixture capture failure");
            return new RecoveryEquipment { state = new PickupState { pickupId = gun.PickupObjectId, ammo = gun.ammo } };
        }
        private bool NpcRewardOriginCurrent(NpcRewardOrigin origin) { return receiptCurrent; }
        private static byte[] EncodePickupState(PickupState s)
        {
            using (MemoryStream m = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(m))
            { w.Write(s.kind); w.Write(s.flags); w.Write(s.pickupId); w.Write(s.ammo);
                w.Write(new byte[s.fixturePadding]); return m.ToArray(); }
        }
        private static PickupState DecodePickupState(byte[] b, int offset, int length)
        {
            if (length < 10 || length > MaxPickupStateBytes || b.Length != length) return null;
            return new PickupState { kind = b[0], flags = b[1], pickupId = BitConverter.ToInt32(b, 2),
                ammo = BitConverter.ToInt32(b, 6), fixturePadding = length - 10 };
        }
        private static byte[] EncodeRecoveryInventory(RecoveryInventory inventory)
        {
            using (MemoryStream m = new MemoryStream())
            {
                WriteRecoveryEquipment(new BinaryWriter(m), inventory.guns, 1);
                return m.ToArray();
            }
        }
        private static RecoveryInventory DecodeRecoveryInventory(byte[] b)
        {
            using (MemoryStream m = new MemoryStream(b))
            {
                RecoveryInventory inventory = new RecoveryInventory();
                ReadRecoveryEquipment(new BinaryReader(m), inventory.guns, 1, 128);
                RequireRecovery(m.Position == m.Length, "inventory suffix");
                return inventory;
            }
        }
        private static bool ParseConnectTarget(string s, int port, out IPEndPoint ep)
        { ep = new IPEndPoint(IPAddress.Loopback, port); return s == "127.0.0.1:7777"; }
        private static void WriteVitalsRecord(byte[] b, int offset, byte slot, PlayerVitals v) { b[offset] = slot; }
        private static PlayerVitals ReadVitalsRecord(byte[] b, int offset)
        { return b.Length == 1 && b[0] <= MaxPeers ? new PlayerVitals() : null; }
        private static bool IsCompletePacket(byte[] b) { return false; }
        private static Guid ReadParticipantId(byte[] b, int offset)
        { byte[] id = new byte[16]; Array.Copy(b, offset, id, 0, 16); return new Guid(id); }
        private static PickupState ReadPickupMessage(byte[] b, out int id, out Vector2 p)
        { id = 0; p = new Vector2(); return null; }

        private ClientRecoveryJournal Journal()
        {
            ClientRecoveryJournal j = new ClientRecoveryJournal { identity = participantId, host = Guid.NewGuid(),
                slot = 1, epoch = sessionEpoch, floor = myFloor, nextDrop = 1, address = "127.0.0.1:7777",
                incomeBranch = Guid.NewGuid(), vitals = new PlayerVitals(), inventory = new RecoveryInventory() };
            foreach (Gun g in primary.inventory.AllGuns) j.inventory.guns.Add(CaptureRecoveryEquipment(g));
            j.npcContributions.AddRange(CaptureNpcContributions(j.inventory));
            return j;
        }
        private bool PersistClientRecovery()
        {
            if (!IsClient) return true;
            writes++;
            if (beforeWrite != null) beforeWrite();
            if (writeFails) return false;
            ClientRecoveryJournal j = Journal();
            byte[] bytes = EncodeClientJournal(j);
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "contribution-test-journal.bin");
            WriteRecoveryFile(path, 2, bytes);
            saved = DecodeClientJournal(ReadRecoveryFile(path, 2));
            RequireRecovery(saved != null, "fixture journal round trip");
            return true;
        }

        private static NpcContribution Record()
        {
            return Instance.npcContributions.Count > 0 ? Instance.npcContributions[0]
                : new NpcContribution { equipment = new RecoveryEquipment { state = new PickupState() } };
        }
        private static NpcRewardOrigin Reward(UnityEngine.Object owner, object routine, PlayerController player)
        {
            NpcRewardOrigin origin = new NpcRewardOrigin { owner = owner, player = player };
            Instance.BindNpcRewardContribution(origin, routine);
            return origin;
        }
        private static bool Fails(Action action) { return Invoke(action) != null; }
        private static void TestNpcContributions()
        {
            Fresh(); PlayerController p = Player(new Gun(50), new Gun(50)); p.CurrentGun.ammo = 7;
            GunberMuncherController m = new GunberMuncherController();
            NpcContribution before = null;
            m.tossing = delegate { if (Instance.saved != null && Instance.saved.npcContributions.Count > 0)
                before = Instance.saved.npcContributions[0]; };
            m.TossPlayerEquippedGun(p);
            Check(before != null && before.debit == NpcDebitEvidence.Prepared && before.inventoryIndex == 1
                && before.equipment.state.ammo == 7 && before.id != Guid.Empty,
                "intent with exact index and equipment is on disk before native slot mutation");
            Check(Instance.saved != null && Instance.saved.inventory.guns.Count == 1
                && Instance.saved.npcContributions.Count == 1
                && Instance.saved.npcContributions[0].debit == NpcDebitEvidence.Removed
                && Instance.saved.npcContributions[0].inventoryIndex == -1,
                "confirmed debit and post-debit inventory share one current client journal");
            Check(before != null && before.debit == NpcDebitEvidence.Prepared, "snapshot does not alias runtime debit state");

            object routine = m.DoReward(p);
            Guid operation = Record().operation;
            object otherRoutine = m.DoReward(p);
            Check(operation != Guid.Empty && Record().operation == operation
                && !Instance.npcContributionRoutines.ContainsKey(otherRoutine),
                "contribution binds to one exact Muncher coroutine only");
            NpcRewardOrigin origin = Reward(m, routine, p);
            Check(origin.operation == operation && ReferenceEquals(origin.player, p), "Muncher paid source binding");
            origin.pickup = new Gun(51); origin.requestedId = 52;
            Instance.RecordNpcContributionReward(origin);
            Check(Record().requestedId == 52 && Record().rewardId == 51
                && Instance.saved.npcContributions[0].rewardId == 51, "requested and actual observed reward persist separately");
            Instance.RecordNpcContributionReward(origin);
            origin.pickup = new Gun(51);
            Check(Fails(delegate { Instance.RecordNpcContributionReward(origin); })
                && Record().rewardId == 51, "second same-id reward instance cannot replace first outcome");
            Instance.npcRewardOriginGeneration++;
            Check(Reward(m, routine, p).operation == Guid.Empty, "floor generation invalidates runtime binding");

            Fresh(); p = Player(new Gun(53)); WitchCauldronController w = new WitchCauldronController();
            w.TossPlayerEquippedGun(p);
            origin = Reward(w, w.lastReward, null);
            Check(origin.operation != Guid.Empty && ReferenceEquals(origin.player, p),
                "Witch delayed routine binds exact payer without BestActivePlayer");
            Check(Reward(new WitchCauldronController(), w.lastReward, null).operation == Guid.Empty,
                "different cauldron cannot reuse paid binding");
            Check(Reward(w, w.lastReward, new PlayerController()).operation == Guid.Empty,
                "conflicting native payer rejects association");
            Instance.sessionEpoch++;
            Check(Reward(w, w.lastReward, null).operation == Guid.Empty, "old epoch cannot associate reward");

            Fresh(); p = Player(new Gun(63), new Gun(64)); m = new GunberMuncherController();
            m.TossPlayerEquippedGun(p); m.IsProcessing = false; m.TossPlayerEquippedGun(p);
            routine = m.DoReward(p);
            Check(Instance.npcContributions.Count == 2 && Record().operation != Guid.Empty
                && Record().operation == Instance.npcContributions[1].operation
                && Record().id != Instance.npcContributions[1].id,
                "two exact debits keep distinct IDs under one Muncher reward operation");
            Check(Reward(new GunberMuncherController(), new object(), p).operation == Guid.Empty,
                "unpaid native controller has no contribution association");

            Fresh(); p = Player(new Gun(54)); Instance.writeFails = true;
            m = new GunberMuncherController(); m.TossPlayerEquippedGun(p);
            Check(p.inventory.AllGuns.Count == 1 && m.m_first == null && npcGunPayment == null,
                "pre-debit write failure has no native debit or slot mutation");
            foreach (int mode in new[] { 0, 1, 2 })
            {
                Fresh(); p = Player(new Gun(55));
                if (mode == 0) Instance.recoveryRuntimeEnabled = false;
                if (mode == 1) Instance.currentFloorDescriptor = null;
                if (mode == 2) Instance.npcContributionHooksReady = false;
                m = new GunberMuncherController(); m.TossPlayerEquippedGun(p);
                Check(p.inventory.AllGuns.Count == 1 && Instance.writes == 0,
                    "no-op persistence is not debit admission " + mode);
            }
            Fresh(); p = Player(new Gun(56)); m = new GunberMuncherController();
            Instance.beforeWrite = delegate { Instance.sessionEpoch++; };
            Check(Fails(delegate { m.TossPlayerEquippedGun(p); }) == false
                && p.inventory.AllGuns.Count == 1 && m.m_first == null, "serialization reentry cannot debit a new epoch");

            Fresh(); p = Player(new Gun(57)); m = new GunberMuncherController();
            Exception native = new InvalidOperationException("after-remove");
            p.stats.callback = delegate { throw native; };
            Exception observed = Invoke(delegate { m.TossPlayerEquippedGun(p); });
            Check(ReferenceEquals(observed, native) && Record().debit == NpcDebitEvidence.Uncertain
                && Instance.saved != null && Instance.saved.inventory.guns.Count == 0,
                "post-removal native fault preserves uncertainty and original exception");

            Fresh(); p = Player(new Gun(58)); m = new GunberMuncherController();
            m.tossing = delegate { Instance.writeFails = true; };
            m.TossPlayerEquippedGun(p);
            Check(Record().debit == NpcDebitEvidence.Removed && Instance.saved != null
                && Instance.saved.npcContributions[0].debit == NpcDebitEvidence.Prepared,
                "post-debit write failure retains memory evidence and old prepared disk snapshot");

            Fresh(); p = Player(new Gun(65)); m = new GunberMuncherController();
            ClientRecoveryJournal duringRemoval = null;
            p.stats.callback = delegate { Instance.PersistClientRecovery(); duringRemoval = Instance.saved; };
            m.TossPlayerEquippedGun(p);
            Check(duringRemoval != null && duringRemoval.inventory.guns.Count == 0
                && duringRemoval.npcContributions.Count == 1
                && duringRemoval.npcContributions[0].debit == NpcDebitEvidence.Uncertain,
                "independent observer during native removal saves uncertainty with actual inventory");

            Fresh(); p = Player(new Gun(59)); w = new WitchCauldronController();
            w.TossPlayerEquippedGun(p);
            ClientRecoveryJournal restored = Instance.saved;
            Instance.RestoreNpcContributions(restored);
            Check(Instance.npcContributions.Count == 1 && Record().payment == null
                && Record().reward == null && Instance.npcContributionRoutines.Count == 0,
                "restore retains evidence but never reconstructs owner gun or coroutine references");
            Check(Reward(w, w.lastReward, null).operation == Guid.Empty, "restored evidence grants no runtime reward authority");

            Fresh(); p = Player(new Gun(60)); m = new GunberMuncherController();
            ClientRecoveryJournal prepared = null;
            m.tossing = delegate { prepared = Instance.saved; };
            m.TossPlayerEquippedGun(p);
            if (prepared != null) Instance.RestoreNpcContributions(prepared);
            Check(Record().debit == NpcDebitEvidence.Uncertain && Record().inventoryIndex == -1,
                "restored prepared intent remains unknown rather than auto-debit or refund");

            Fresh(); p = Player(new Gun(61)); m = new GunberMuncherController(); m.TossPlayerEquippedGun(p);
            ClientRecoveryJournal j = Instance.saved;
            byte[] encoded = EncodeClientJournal(j), packed = PackRecoveryFile(2, encoded);
            Check(BitConverter.ToUInt16(packed, 4) == 14 && UnpackRecoveryFile(2, packed) != null,
                "actual file header uses client v14 without tasks");
            byte[] host = PackRecoveryFile(1, new byte[] { 1, 2, 3 });
            Check(BitConverter.ToUInt16(host, 4) == 14 && UnpackRecoveryFile(1, host) != null,
                "host checkpoint framing uses v14");
            packed[4] = 11;
            Check(UnpackRecoveryFile(2, packed) == null, "legacy v11 client header explicitly rejected");
            packed[4] = 9;
            Check(UnpackRecoveryFile(2, packed) == null, "legacy v9 client header explicitly rejected");
            packed[4] = 8;
            Check(UnpackRecoveryFile(2, packed) == null, "legacy v8 client header explicitly rejected");
            Array.Resize(ref encoded, encoded.Length - 2);
            Check(DecodeClientJournal(encoded) == null, "truncated journal body before optional jail suffix rejected");
            encoded = EncodeClientJournal(j); Array.Resize(ref encoded, encoded.Length + 1);
            Check(DecodeClientJournal(encoded) == null, "unexpected journal suffix rejected");
            NpcContribution duplicate = CopyNpcContribution(j.npcContributions[0]);
            j.npcContributions.Add(duplicate);
            Check(Fails(delegate { EncodeClientJournal(j); }), "duplicate contribution operation rejected");
            j.npcContributions.RemoveAt(1);
            Guid participant = j.npcContributions[0].participant;
            j.npcContributions[0].participant = Guid.NewGuid();
            Check(Fails(delegate { EncodeClientJournal(j); }), "cross-participant evidence rejected");
            j.npcContributions[0].participant = participant;
            j.npcContributions[0].debit = NpcDebitEvidence.Prepared;
            j.npcContributions[0].inventoryIndex = 0;
            Check(Fails(delegate { EncodeClientJournal(j); }), "prepared index must match same journal inventory");
            j.npcContributions[0].debit = (NpcDebitEvidence)255;
            Check(Fails(delegate { EncodeClientJournal(j); }), "unknown debit state rejected");

            Fresh(); p = Player(new Gun(62)); Instance.IsClient = false;
            m = new GunberMuncherController(); m.TossPlayerEquippedGun(p);
            Check(Record().debit == NpcDebitEvidence.Removed && Instance.saved == null,
                "host contribution does not write a client journal or fabricate a checkpoint");
            NpcContribution retained = Record();
            while (Instance.npcContributions.Count < MaxNpcContributions)
                Instance.npcContributions.Add(CopyNpcContribution(retained));
            p = Player(new Gun(66)); m = new GunberMuncherController();
            int errorsBefore = Instance.errors;
            m.TossPlayerEquippedGun(p);
            Check(p.inventory.AllGuns.Count == 1 && m.m_first == null && Instance.errors > errorsBefore
                && ReferenceEquals(Instance.npcContributions[0], retained),
                "capacity refusal logs and never evicts unresolved paid evidence");
            Instance.ResetNpcContributions();
            Check(Instance.npcContributions.Count == 0 && Instance.npcContributionRoutines.Count == 0,
                "explicit session reset clears runtime contribution ledger");
            TestNpcCheckpoint();
            TestNpcRewardReceipt();
            TestNpcHostJournal();
        }
    }
    internal static class SteamJoinTargets { public static bool IsSteamPeerAddress(string s) { return false; } }
}
