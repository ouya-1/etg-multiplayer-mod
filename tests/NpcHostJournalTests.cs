using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private string recoveryDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N"));
        private Guid runBranchId = Guid.NewGuid();
        private Guid CurrentBranchId() { return runBranchId; }
        private static RecoveryInventory CaptureRecoveryInventory(PlayerController player)
        {
            RecoveryInventory result = new RecoveryInventory();
            foreach (Gun gun in player.inventory.AllGuns) result.guns.Add(CaptureRecoveryEquipment(gun));
            return result;
        }
        private static string HostPath()
        { return Instance.NpcHostJournalPath(Instance.participantId, Instance.runBranchId, Instance.sessionEpoch); }
        private static NpcHostJournal HostSaved()
        {
            byte[] payload = ReadRecoveryFile(HostPath(), RecoveryKindNpcHost);
            return payload == null ? null : DecodeNpcHostJournal(payload);
        }
        private static NpcHostJournal HostSnapshot()
        {
            RecoveryInventory inventory = CaptureRecoveryInventory(Instance.primary);
            return new NpcHostJournal { host = Instance.participantId, branch = Instance.runBranchId,
                epoch = Instance.sessionEpoch, floor = Instance.hostFloorCounter, inventory = inventory,
                records = Instance.CaptureNpcContributions(inventory) };
        }
        private static PlayerController HostPlayer()
        { Fresh(); Instance.IsClient = false; return Player(new Gun(91), new Gun(92)); }
        private static void TestNpcHostJournal()
        {
            PlayerController p = HostPlayer();
            bool before = false;
            GunberMuncherController m = new GunberMuncherController { tossing = delegate {
                NpcHostJournal saved = HostSaved();
                before = saved != null && saved.records.Count == 1 && saved.inventory.guns.Count == 2
                    && saved.records[0].debit == NpcDebitEvidence.Prepared
                    && saved.records[0].inventoryIndex == 1; } };
            m.TossPlayerEquippedGun(p);
            Check(before, "host durable prepared evidence precedes native donation metadata and debit");
            NpcHostJournal journal = HostSaved();
            Check(journal != null && journal.inventory.guns.Count == 1 && journal.records.Count == 1
                && journal.records[0].debit == NpcDebitEvidence.Removed && journal.records[0].inventoryIndex == -1,
                "host debit and remaining inventory share the same persisted capture");
            string originalPath = HostPath();
            DateTime timestamp = File.Exists(originalPath) ? File.GetLastWriteTimeUtc(originalPath) : DateTime.MinValue;
            Check(Instance.PersistNpcContributionState() && File.Exists(originalPath)
                && File.GetLastWriteTimeUtc(originalPath) == timestamp, "unchanged host bytes avoid rewrite");
            object routine = m.DoReward(p);
            NpcRewardOrigin origin = Reward(m, routine, p);
            origin.requestedId = 93; origin.pickup = new Gun(94);
            origin.debris = new DebrisObject { pickup = origin.pickup };
            Instance.RecordNpcContributionReward(origin);
            Instance.CompleteNpcContributionReward(origin, origin.debris, null);
            journal = HostSaved();
            Check(journal != null && journal.records[0].operation == origin.operation
                && journal.records[0].rewardEvidence == NpcRewardEvidence.Returned
                && journal.records[0].rewardEquipment.state.pickupId == 94,
                "host exact routine and returned equipment persist without a client no-op");
            NpcHostJournal good = journal ?? HostSnapshot();
            byte[] encoded = EncodeNpcHostJournal(good);
            Check(DecodeNpcHostJournal(encoded).records[0].payment == null
                && DecodeNpcHostJournal(encoded).records[0].reward == null,
                "decoded host journal grants no runtime owner or delivery authority");
            Check(BitConverter.ToUInt16(PackRecoveryFile(4, encoded), 4) == 2
                && BitConverter.ToUInt16(PackRecoveryFile(1, encoded), 4) == 13
                && BitConverter.ToUInt16(PackRecoveryFile(2, encoded), 4) == 12,
                "local host evidence has independent v2 framing alongside checkpoint v13 and client v12");
            byte[] oldHostNpc = PackRecoveryFile(4, encoded); oldHostNpc[4] = 1;
            Check(UnpackRecoveryFile(4, oldHostNpc) == null, "legacy kind-four v1 is rejected before decoding or overwriting");
            byte[] suffix = new byte[encoded.Length + 1]; Array.Copy(encoded, suffix, encoded.Length);
            Check(Fails(delegate { DecodeNpcHostJournal(suffix); }), "host codec rejects trailing bytes");
            Check(Fails(delegate { DecodeNpcHostJournal(new byte[12]); }), "host codec rejects truncation");
            NpcHostJournal changed = DecodeNpcHostJournal(encoded); changed.branch = Guid.NewGuid();
            Check(Fails(delegate { ValidateNpcHostSuccessor(good, changed); }), "host successor rejects another branch");
            changed = DecodeNpcHostJournal(encoded); changed.host = Guid.NewGuid();
            Check(Fails(delegate { ValidateNpcHostSuccessor(good, changed); }), "host successor rejects another identity");
            changed = DecodeNpcHostJournal(encoded); changed.epoch++;
            Check(Fails(delegate { ValidateNpcHostSuccessor(good, changed); }), "host successor rejects another epoch");
            changed = DecodeNpcHostJournal(encoded); changed.records.Clear();
            Check(Fails(delegate { ValidateNpcHostSuccessor(good, changed); }), "host successor retains all old contribution identities");
            changed = DecodeNpcHostJournal(encoded); changed.records[0].rewardEquipment.state.ammo++;
            Check(Fails(delegate { ValidateNpcHostSuccessor(good, changed); }), "host successor cannot rewrite first returned equipment");
            changed = DecodeNpcHostJournal(encoded); changed.records[0].rewardEvidence = NpcRewardEvidence.Uncertain;
            changed.records[0].rewardEquipment = null;
            Check(Fails(delegate { ValidateNpcHostSuccessor(good, changed); }),
                "host uncertainty cannot discard previously returned equipment");
            NpcHostJournal uncertain = DecodeNpcHostJournal(encoded);
            uncertain.records[0].rewardEvidence = NpcRewardEvidence.Uncertain;
            Check(Fails(delegate { ValidateNpcHostSuccessor(uncertain, good); }),
                "host successor cannot silently promote conflicting result evidence");
            changed = DecodeNpcHostJournal(encoded); changed.records[0].participant = Guid.NewGuid();
            Check(Fails(delegate { EncodeNpcHostJournal(changed); }), "host codec rejects another participant");
            changed = DecodeNpcHostJournal(encoded); changed.records[0].epoch++;
            Check(Fails(delegate { EncodeNpcHostJournal(changed); }), "host codec rejects foreign contribution epoch");

            // A new runtime may read old evidence, but must never silently replace it with an empty ledger.
            Instance.npcContributions.Clear();
            Check(!Instance.PersistNpcContributionState()
                && SameNpcHostPayload(ReadRecoveryFile(originalPath, 4), encoded),
                "missing runtime records preserve previous on-disk evidence");
            p = HostPlayer();
            Directory.CreateDirectory(Instance.recoveryDirectory);
            File.WriteAllBytes(HostPath(), new byte[] { 1, 2, 3 });
            m = new GunberMuncherController(); m.TossPlayerEquippedGun(p);
            Check(m.m_first == null && p.inventory.AllGuns.Count == 2 && File.ReadAllBytes(HostPath()).Length == 3,
                "corrupt existing host file blocks debit and is not overwritten");
            p = HostPlayer();
            Directory.CreateDirectory(Instance.recoveryDirectory);
            string blockedPath = Path.Combine(Instance.recoveryDirectory, "not-a-directory");
            File.WriteAllBytes(blockedPath, new byte[1]);
            Instance.recoveryDirectory = blockedPath;
            m = new GunberMuncherController(); m.TossPlayerEquippedGun(p);
            Check(m.m_first == null && p.inventory.AllGuns.Count == 2 && Instance.npcHostJournalDirty,
                "host prewrite I/O failure blocks native donation and retains retry state");

            p = HostPlayer();
            string directory = Instance.recoveryDirectory;
            Directory.CreateDirectory(directory);
            m = new GunberMuncherController { tossing = delegate {
                string bad = Path.Combine(directory, "blocked");
                File.WriteAllBytes(bad, new byte[1]); Instance.recoveryDirectory = bad; } };
            m.TossPlayerEquippedGun(p);
            Instance.recoveryDirectory = directory;
            journal = HostSaved();
            Check(Record().debit == NpcDebitEvidence.Removed && Instance.npcHostJournalDirty
                && journal != null && journal.records[0].debit == NpcDebitEvidence.Prepared,
                "postdebit I/O failure preserves native debit and earlier intent without refund");
            Instance.TickNpcHostJournal(1f); journal = HostSaved();
            Check(!Instance.npcHostJournalDirty && journal != null
                && journal.records[0].debit == NpcDebitEvidence.Removed, "host retry persists retained result after I/O recovers");

            for (int i = 0; i < 4; i++)
            {
                p = HostPlayer(); string oldPath = HostPath(); int mode = i;
                Instance.capturingEquipment = delegate {
                    Instance.capturingEquipment = null;
                    if (mode == 0) Instance.runBranchId = Guid.NewGuid();
                    if (mode == 1) Instance.sessionEpoch++;
                    if (mode == 2) Instance.hostFloorCounter++;
                    if (mode == 3) Instance.sessionStarted = false;
                };
                bool saved = Instance.PersistNpcContributionState();
                Check(!saved && !File.Exists(oldPath), "host capture callback invalidates context " + mode);
            }
            p = HostPlayer();
            bool nested = true;
            Instance.capturingEquipment = delegate {
                Instance.capturingEquipment = null;
                nested = Instance.PersistNpcContributionState(); };
            Check(!Instance.PersistNpcContributionState() && !nested && !Instance.npcHostJournalWriting
                && Instance.npcHostJournalDirty && !File.Exists(HostPath()),
                "nested persistence request invalidates outer snapshot and retains retry ownership");
            Instance.TickNpcHostJournal(1f);
            Check(!Instance.npcHostJournalDirty && HostSaved() != null,
                "host retries the latest snapshot after nested persistence request");
            p = HostPlayer(); string resetPath = HostPath();
            Instance.capturingEquipment = delegate {
                Instance.capturingEquipment = null; Instance.ResetNpcContributions(); };
            Check(!Instance.PersistNpcContributionState() && !File.Exists(resetPath),
                "reentrant ledger reset invalidates pending host snapshot before disk");
            p = HostPlayer(); Instance.capturingEquipment = delegate { throw new IOException("capture failure"); };
            Check(!Instance.PersistNpcContributionState() && !Instance.npcHostJournalWriting,
                "host capture exception releases writer ownership");
            Instance.capturingEquipment = null;
            Check(Instance.PersistNpcContributionState(), "host can retry after serializer failure");
            string firstBranchPath = HostPath(); Instance.runBranchId = Guid.NewGuid();
            Check(Instance.PersistNpcContributionState() && firstBranchPath != HostPath() && File.Exists(firstBranchPath),
                "new branch uses another file and does not overwrite rollback evidence");
            Instance.ResetNpcContributions();
            Check(!Instance.npcHostJournalDirty && File.Exists(firstBranchPath),
                "runtime reset leaves prior branch journal intact and grants no replay");
        }
    }
}
