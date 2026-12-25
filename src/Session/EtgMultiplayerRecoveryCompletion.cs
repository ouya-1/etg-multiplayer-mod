using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly ClientRecoveryGateCore.State<ClientRecoveryJournal, ClientRecoveryHandshake> clientRecoveryGate = new ClientRecoveryGateCore.State<ClientRecoveryJournal, ClientRecoveryHandshake>();
        private bool clientRecoveryRequired { get { return clientRecoveryGate.Required; } }
        private ClientRecoveryJournal pendingClientJournal { get { return clientRecoveryGate.Journal; } }
        private ClientRecoveryHandshake clientRecoveryHandshake { get { return clientRecoveryGate.Handshake; } }

        private sealed class RecoveryDrop
        {
            public int operation;
            public byte[] packet;
            public bool rejected;
        }

        private sealed class ClientRecoveryJournal : ClientJournalCodecPolicy.IWire
        {
            Guid ClientJournalCodecPolicy.IWire.identity { get { return identity; } set { identity = value; } }
            Guid ClientJournalCodecPolicy.IWire.host { get { return host; } set { host = value; } }
            byte ClientJournalCodecPolicy.IWire.slot { get { return slot; } set { slot = value; } }
            SaveManager.SaveSlot ClientJournalCodecPolicy.IWire.nativeSaveSlot { get { return nativeSaveSlot; } set { nativeSaveSlot = value; } }
            bool ClientJournalCodecPolicy.IWire.ended { get { return ended; } set { ended = value; } }
            uint ClientJournalCodecPolicy.IWire.epoch { get { return epoch; } set { epoch = value; } }
            uint ClientJournalCodecPolicy.IWire.hitSequence { get { return hitSequence; } set { hitSequence = value; } }
            uint ClientJournalCodecPolicy.IWire.activeItemUseOrdinal { get { return activeItemUseOrdinal; } set { activeItemUseOrdinal = value; } }
            Guid ClientJournalCodecPolicy.IWire.damageWire { get { return damageWire; } set { damageWire = value; } }
            byte ClientJournalCodecPolicy.IWire.damageGeneration { get { return damageGeneration; } set { damageGeneration = value; } }
            float ClientJournalCodecPolicy.IWire.damageApplied { get { return damageApplied; } set { damageApplied = value; } }
            uint ClientJournalCodecPolicy.IWire.damageSequence { get { return damageSequence; } set { damageSequence = value; } }
            int ClientJournalCodecPolicy.IWire.floor { get { return floor; } set { floor = value; } }
            int ClientJournalCodecPolicy.IWire.nextDrop { get { return nextDrop; } set { nextDrop = value; } }
            string ClientJournalCodecPolicy.IWire.address { get { return address; } set { address = value; } }
            Vector2 ClientJournalCodecPolicy.IWire.position { get { return position; } set { position = value; } }
            Guid ClientJournalCodecPolicy.IWire.incomeBranch { get { return incomeBranch; } set { incomeBranch = value; } }
            ulong ClientJournalCodecPolicy.IWire.incomeCommit { get { return incomeCommit; } set { incomeCommit = value; } }
            long ClientJournalCodecPolicy.IWire.incomeCumulative { get { return incomeCumulative; } set { incomeCumulative = value; } }

            public Guid identity, host;
            public byte slot;
            public SaveManager.SaveSlot nativeSaveSlot;
            public bool ended;
            public uint epoch, hitSequence, activeItemUseOrdinal;
            public Guid damageWire;
            public byte damageGeneration;
            public float damageApplied;
            public uint damageSequence;
            public uint? gunSoulWorldSequence;
            public int floor, nextDrop;
            public string address;
            public Vector2 position;
            public RecoveryInventory inventory;
            public CrestRecoverySnapshot crest;
            public PlayerVitals vitals;
            // R3: the income branch, commit and cumulative are part of the same
            // atomic snapshot as the wallet, so a restored client can never
            // re-apply income its wallet already contains.  A format-2 journal
            // carried a generation counter instead; the two models are not
            // convertible, so a v2 file is refused rather than mixed.
            public Guid incomeBranch;
            public ulong incomeCommit;
            public long incomeCumulative;
            public readonly HashSet<int> grants = new HashSet<int>();
            public readonly List<RecoveryDrop> drops = new List<RecoveryDrop>();
            public readonly List<NpcContribution> npcContributions = new List<NpcContribution>();
            public byte[] npcTransactions = new byte[0];
            public NpcJailRecovery jail;
            public NpcOxProgress ox;
            public GunSoulRecovery gunSoul;
            public List<NpcGunslingTask> gunslingTasks = new List<NpcGunslingTask>();
            public NpcShopRecovery shop;
            public List<NpcWinchesterGame> npcWinchesterGames = new List<NpcWinchesterGame>();
        }

        private uint DurableActiveItemOrdinal()
        {
            ClientRecoveryJournal journal = availableClientJournal;
            return journal != null && journal.identity == participantId && journal.epoch == sessionEpoch
                && journal.slot == mySlot && journal.host == ParticipantForSlot(0) ? journal.activeItemUseOrdinal : 0u;
        }

        private uint CaptureActiveItemOrdinalReservation()
        {
            uint durable = DurableActiveItemOrdinal();
            return ClientJournalCodecPolicy.Reserve(durable, activeEffectsState.activeItemUseOrdinal);
        }

        private static void ValidateClientJournal(ClientRecoveryJournal journal)
        {
            ClientJournalCodecPolicy.ValidateWorld(journal, MaxPeers);
            UdpConnectTarget target = UdpConnectTarget.Parse(journal.address, 7777);
            // R13.3：对端身份可以是 IP:port，也可以是 Steam 对端文本（steam:<id>）。
            // 两条形状都合法，其余一律拒绝。
            RequireRecovery(journal.address != null && journal.address.Length <= 64
                && ((target != null && target.Endpoint != null)
                    || SteamJoinTargets.IsSteamPeerAddress(journal.address)),
                "Invalid recovery host address.");
            RequireRecovery(journal.grants.Count <= PickupGrantJournalCapacity && journal.drops.Count <= PickupDropJournalCapacity
                && journal.vitals != null,
                "Invalid recovery operation ledger.");
            ClientJournalCodecPolicy.ValidateWatermarks(journal);
            ValidateNpcContributionJournal(journal);
            NpcTradeCodec.ValidateOwner(journal.npcTransactions, journal.identity, journal.epoch, journal.floor);
            ValidateCrestRecovery(journal.crest, journal.inventory, journal.identity, journal.epoch, journal.floor);
            RequireRecovery(journal.crest == null || journal.gunSoulWorldSequence.HasValue,
                "Crest recovery requires the preceding world watermark.");
            RequireRecovery(journal.ox == null || NpcOxSourceWire.Valid(journal.ox), "Invalid Ox progress.");
            byte[] vitals = new byte[VitalsRecordSize];
            WriteVitalsRecord(vitals, 0, journal.slot, journal.vitals);
            RequireRecovery(ReadVitalsRecord(vitals, 0) != null, "Invalid recovery life counters.");
            HashSet<int> operations = new HashSet<int>();
            foreach (int id in journal.grants) RequireRecovery(id > 0, "Invalid completed pickup id.");
            foreach (RecoveryDrop drop in journal.drops)
            {
                RequireRecovery(drop.operation > 0 && drop.operation < journal.nextDrop && operations.Add(drop.operation)
                    && drop.packet != null && drop.packet.Length <= 1200 && IsCompletePacket(drop.packet)
                    // The stored datagram is a real wire packet, so its inner
                    // field offsets follow the envelope revision in use.  They
                    // used to be the protocol 17 literals (16/20/36); deriving
                    // them from WorldEnvelopeSize keeps one source of truth.
                    && drop.packet[4] == MsgWorldEnvelope
                    && drop.packet[WorldEnvelopeSize + 4] == MsgPickupDrop
                    && BitConverter.ToUInt32(drop.packet, 8) == journal.epoch
                    && BitConverter.ToUInt16(drop.packet, 6) == 0
                    && BitConverter.ToInt32(drop.packet, WorldEnvelopeSize + 8) == drop.operation
                    && ReadParticipantId(drop.packet, WorldEnvelopeSize + 24) == journal.identity,
                    "Invalid pending recovery drop.");
                byte[] inner = new byte[drop.packet.Length - WorldEnvelopeSize];
                Array.Copy(drop.packet, WorldEnvelopeSize, inner, 0, inner.Length);
                int id;
                Vector2 position;
                PickupState state = ReadPickupMessage(inner, out id, out position);
                RequireRecovery(state != null && state.kind <= 3 && (state.flags & 1) != 0
                    && BitConverter.ToUInt16(inner, 5) > 0 && BitConverter.ToUInt16(inner, 5) <= journal.floor,
                    "Invalid recovery escrow state.");
            }
        }

        private struct ClientJournalCodecPort : ClientJournalCodecPolicy.IPort<ClientRecoveryJournal>
        {
            [ThreadStatic] private static byte[] vitalsBuffer;
            [ThreadStatic] private static int[] sortedGrants;

            public void Validate(ClientRecoveryJournal journal) { ValidateClientJournal(journal); }
            public ClientRecoveryJournal Create() { return new ClientRecoveryJournal(); }
            public void WriteInventory(BinaryWriter writer, ClientRecoveryJournal journal, RecoveryPickupRefs refs)
            {
                EncodeRecoveryInventory(journal.inventory, refs, writer);
            }
            public void DecodeInventory(ClientRecoveryJournal journal, byte[] data, RecoveryPickupRefs refs)
            {
                journal.inventory = DecodeRecoveryInventory(data, refs);
                RequireRecovery(journal.inventory != null, "Invalid recovery inventory payload.");
            }
            public void WriteBody(BinaryWriter writer, ClientRecoveryJournal journal, RecoveryPickupRefs refs)
            {
                string equipment = refs.WriteText(journal.vitals.equipText);
                if (vitalsBuffer == null) vitalsBuffer = new byte[VitalsRecordSize];
                WriteVitalsRecord(vitalsBuffer, 0, journal.slot, journal.vitals, equipment);
                writer.Write(vitalsBuffer);
                int count = journal.grants.Count;
                writer.Write(count);
                if (count != 0)
                {
                    if (sortedGrants == null || sortedGrants.Length < count) sortedGrants = new int[count];
                    journal.grants.CopyTo(sortedGrants);
                    Array.Sort(sortedGrants, 0, count);
                    for (int index = 0; index < count; index++) writer.Write(sortedGrants[index]);
                }
                writer.Write((ushort)journal.drops.Count);
                foreach (RecoveryDrop drop in journal.drops)
                {
                    writer.Write(drop.operation); writer.Write(drop.rejected);
                    writer.Write((ushort)drop.packet.Length); writer.Write(drop.packet);
                }
                WriteNpcContributions(writer, journal.npcContributions, refs);
                WriteNpcTradeJournal(writer, journal.npcTransactions, refs);
                WriteNpcJailRecovery(writer, journal.jail);
                WriteNpcGunslingTasks(writer, journal.gunslingTasks, refs);
                WriteNpcOxProgress(writer, journal.ox);
                WriteGunSoulRecovery(writer, journal.gunSoul, refs);
                WriteNpcShopRecovery(writer, journal.shop, refs);
                WriteNpcWinchesterGames(writer, journal.npcWinchesterGames, refs);
                writer.Write(journal.gunSoulWorldSequence ?? 0u);
                WriteCrestRecovery(writer, journal.crest);
                writer.Write(equipment);
            }
            public void ReadBody(BinaryReader reader, ClientRecoveryJournal journal, RecoveryPickupRefs refs)
            {
                Stream stream = reader.BaseStream;
                int size;
                byte[] vitals = reader.ReadBytes(VitalsRecordSize);
                RequireRecovery(vitals.Length == VitalsRecordSize, "Truncated recovery life counters.");
                journal.vitals = ReadRecoveryVitals(vitals, 0, refs);
                RequireRecovery(journal.vitals != null, "Invalid recovery life counters.");
                int count = reader.ReadInt32();
                RequireRecovery(count >= 0 && count <= 100000 && count <= (stream.Length - stream.Position) / 4,
                    "Invalid recovery grant count.");
                for (int i = 0; i < count; i++)
                    RequireRecovery(journal.grants.Add(reader.ReadInt32()), "Duplicate recovery grant id.");
                count = reader.ReadUInt16();
                RequireRecovery(count <= 256, "Too many pending recovery drops.");
                for (int i = 0; i < count; i++)
                {
                    RecoveryDrop drop = new RecoveryDrop();
                    drop.operation = reader.ReadInt32();
                    byte rejected = reader.ReadByte();
                    RequireRecovery(rejected <= 1, "Invalid recovery rejection flag.");
                    drop.rejected = rejected == 1;
                    size = reader.ReadUInt16();
                    RequireRecovery(size >= WorldEnvelopeSize + PickupSpawnLength && size <= 1200,
                        "Invalid recovery drop size.");
                    drop.packet = reader.ReadBytes(size);
                    journal.drops.Add(drop);
                }
                journal.npcContributions.AddRange(ReadNpcContributions(reader, refs));
                journal.npcTransactions = ReadNpcTradeJournal(reader, refs);
                if (stream.Position < stream.Length) journal.jail = ReadNpcJailRecovery(reader);
                journal.gunslingTasks = ReadNpcGunslingTasks(reader, journal.inventory, refs);
                journal.ox = ReadNpcOxProgress(reader);
                journal.gunSoul = ReadGunSoulRecovery(reader, refs);
                if (stream.Position < stream.Length) journal.shop = ReadNpcShopRecovery(reader, refs);
                journal.npcWinchesterGames = ReadNpcWinchesterGames(reader, journal.inventory, refs);
                if (stream.Position < stream.Length) journal.gunSoulWorldSequence = reader.ReadUInt32();
                journal.crest = ReadCrestRecovery(reader);
                journal.vitals.equipText = ReadRecoveryEquipmentText(reader, journal.inventory, refs);
            }
        }

        private static byte[] EncodeClientJournal(ClientRecoveryJournal journal)
        {
            return ClientJournalCodecPolicy.Encode(journal, MaxRecoveryBytes, new ClientJournalCodecPort());
        }

        private static ClientRecoveryJournal DecodeClientJournal(byte[] payload)
        {
            return ClientJournalCodecPolicy.Decode<ClientRecoveryJournal>(payload, MaxRecoveryBytes, new ClientJournalCodecPort());
        }

        private ClientRecoveryJournal CaptureClientJournal()
        {
            TickTeleporterJournalPosition();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            RequireRecovery(player != null && player.carriedConsumables != null,
                "Native wallet is not ready to save.");
            var consumables = player.carriedConsumables;
            int currency = consumables.Currency;
            WalletApplication wallet = LocalWallet();
            Guid branch = wallet.BranchId, wire = wireSessionId, run = runId;
            ulong commit = wallet.InMemoryAppliedCommit;
            long cumulative = wallet.InMemoryAppliedEarned;
            uint revision = wallet.WalletRevision;
            ClientRecoveryJournal journal = new ClientRecoveryJournal();
            journal.identity = participantId; journal.host = ParticipantForSlot(0); journal.slot = mySlot;
            journal.nativeSaveSlot = SaveManager.CurrentSaveSlot;
            journal.epoch = sessionEpoch; journal.floor = myFloor; journal.address = ConnectionText(manualPeer);
            journal.position = player.transform.position;
            if (pendingTeleporterJournalPosition != null)
                journal.position = pendingTeleporterJournalPosition.snapshot.position;
            journal.damageWire = wire;
            journal.damageGeneration = activeEffectsState.damageCreditAppliedGeneration;
            journal.damageApplied = activeEffectsState.damageCreditAppliedTotal;
            journal.damageSequence = activeEffectsState.damageCreditAppliedSequence;
            journal.inventory = CaptureCrestRecoveryInventory(player, out journal.crest);
            journal.gunSoul = CaptureGunSoulRecovery(player, CaptureGunSoulPersonalSequence());
            journal.gunSoulWorldSequence = gunSoulCompletedSequence;
            journal.jail = CaptureNpcJailRecovery(player);
            journal.ox = CaptureNpcOxProgress();
            journal.shop = CaptureNpcShopRecovery(player);
            journal.npcContributions.AddRange(CaptureNpcContributions(journal.inventory));
            journal.npcTransactions = CaptureLocalNpcTrades();
            journal.gunslingTasks = CaptureNpcGunslingTasks(player);
            journal.npcWinchesterGames = CaptureNpcWinchesterGames(player);
            journal.ended = settlementFinalized;
            journal.hitSequence = nextHitSequence; journal.nextDrop = nextDropId;
            journal.activeItemUseOrdinal = CaptureActiveItemOrdinalReservation();
            // The balance already contains in-memory credits, including credits
            // whose separate income-file write is still pending or has failed.
            journal.incomeBranch = branch;
            journal.incomeCommit = commit;
            journal.incomeCumulative = cumulative;
            byte[] record = new byte[VitalsRecordSize];
            WriteVitalsRecord(record, 0, mySlot, localVitals);
            RecoveryJournalWrite(record, 4, Math.Max(1u, localVitals.sequence));
            journal.vitals = ReadVitalsRecord(record, 0);
            RequireRecovery(journal.vitals != null, "Native life counters are not ready to save.");
            journal.vitals.equipText = localVitals.equipText;
            journal.vitals.health = player.healthHaver.GetCurrentHealth();
            journal.vitals.maximum = player.healthHaver.GetMaxHealth();
            journal.vitals.armor = player.healthHaver.Armor;
            journal.vitals.flags = (byte)(localDowned || player.healthHaver.IsDead ? 1 : 0);
            if ((journal.vitals.flags & 1) != 0 && localCloneWaiting) journal.vitals.flags |= 4;
            if (journal.gunSoul.waiting) journal.vitals.flags |= 32;
            foreach (int id in completedPickupGrants) journal.grants.Add(id);
            foreach (KeyValuePair<int, PendingDrop> pair in pendingDrops)
                if (!IsHeartStorageDrop(pair.Value.state))
                    journal.drops.Add(new RecoveryDrop {
                        operation = pair.Key, packet = (byte[])pair.Value.packet.Clone(), rejected = pair.Value.rejected });
            // Native inventory serialization can call back into the plugin.
            // Reject a mixed vintage; the periodic writer can retry a fresh cut.
            RequireRecovery(ReferenceEquals(Instance, this) && IsClient && sessionStarted
                && GameManager.Instance != null && ReferenceEquals(GameManager.Instance.PrimaryPlayer, player)
                && ReferenceEquals(player.carriedConsumables, consumables)
                && ReferenceEquals(LocalWallet(), wallet)
                && wireSessionId == wire && runId == run
                && participantId == journal.identity && ParticipantForSlot(0) == journal.host
                && mySlot == journal.slot && sessionEpoch == journal.epoch && myFloor == journal.floor
                && !activeEffectsState.applyingDamageCredit && activeEffectsState.damageCreditAppliedGeneration == journal.damageGeneration
                && activeEffectsState.damageCreditAppliedTotal == journal.damageApplied && activeEffectsState.damageCreditAppliedSequence == journal.damageSequence
                && wallet.BranchId == branch && wallet.WalletRevision == revision
                && wallet.InMemoryAppliedCommit == commit && wallet.InMemoryAppliedEarned == cumulative
                && journal.inventory.currency == currency && consumables.Currency == currency,
                "Recovery wallet or damage credit changed during snapshot capture.");
            return journal;
        }

        private static void ValidateClientRecoveryAssets(ClientRecoveryJournal journal)
        {
            ValidateRecoveryAssets(journal.inventory);
            foreach (RecoveryDrop drop in journal.drops)
            {
                byte[] inner = new byte[drop.packet.Length - WorldEnvelopeSize];
                Array.Copy(drop.packet, WorldEnvelopeSize, inner, 0, inner.Length);
                int id;
                Vector2 position;
                PickupState state = ReadPickupMessage(inner, out id, out position);
                PickupObject source = state != null ? PickupObjectDatabase.GetById(state.pickupId) : null;
                RequireRecovery(source != null && EquipmentKind(source) == state.kind, "Missing recovery escrow asset.");
            }
        }

        private void RestoreClientJournal(ClientRecoveryJournal journal)
        {
            RestoreClientJournalTransaction(journal);
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct RecoveryJournalBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] internal uint Value;
            [System.Runtime.InteropServices.FieldOffset(0)] internal byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] internal byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] internal byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] internal byte B3;
        }

        private static void RecoveryJournalWrite(byte[] packet, int offset, uint value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > packet.Length - 4) throw new ArgumentException("Destination array is too short.", "destinationArray");
            RecoveryJournalBytes bytes = new RecoveryJournalBytes();
            bytes.Value = value;
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }

        // ---- wallet plumbing (plan 6.3) ----

        private WalletApplication LocalWallet()
        {
            return WalletFor(participantId);
        }

        // The income namespace this process must use: the host's own branch, or
        // the one the host published to this client.  Before a client has one it
        // falls back to its local derivation, which is only ever used to ask for
        // the real branch - no commit is accepted against it.
        private Guid IncomeBranch()
        {
            if (!IsClient) return CurrentBranchId();
            return currencyState.incomeBranchAuthority != Guid.Empty ? currencyState.incomeBranchAuthority : CurrentBranchId();
        }

        private WalletApplication WalletFor(Guid participant)
        {
            WalletApplication wallet;
            if (currencyState.incomeWallets.TryGetValue(participant, out wallet)) return wallet;
            wallet = new WalletApplication();
            wallet.Reset(participant, CurrentBranchId());
            currencyState.incomeWallets[participant] = wallet;
            return wallet;
        }

        private string IncomeJournalPath()
        {
            string directory = recoveryDirectory;
            if (string.IsNullOrEmpty(directory))
                directory = Path.Combine(BepInEx.Paths.ConfigPath, "EtgMultiplayerRecovery");
            return Path.Combine(directory, "income-" + participantId.ToString("N") + ".bin");
        }

        // A commit may only be applied to a wallet that exists, on the session's
        // own branch, with the installed baseline.  Anything else keeps the
        // commit pending instead of crediting a wallet that is not there
        // (plan 6.2 rule 3; the frozen path credited unconditionally).
        private bool IncomeApplicationReady(bool installingBaseline = false)
        {
            if (!sessionStarted || (!installingBaseline && !currencyState.incomeBaselineInstalled)) return false;
            if (IsClient && mySlot <= 0) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return false;
            if (IsClient && (pendingStartSeen || followLoadTimer >= 0f || clientLoadingFloor != null)) return false;
            PlayerController player = gm.PrimaryPlayer;
            if (player == null || player.carriedConsumables == null) return false;
            return true;
        }

        private struct IncomeJournalPort : IncomeJournalDurability.IPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal IncomeJournalPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            public float Now { get { return Time.unscaledTime; } }
            public float PersistSeconds { get { return RecoveryPersistSeconds; } }
            public float RetrySeconds { get { return IncomePersistRetrySeconds; } }
            public int MaxAttempts { get { return IncomePersistMaxAttempts; } }
            public bool Client { get { return owner.IsClient; } }
            public Guid Participant { get { return owner.participantId; } }
            public WalletApplication LocalWallet() { return owner.LocalWallet(); }
            public string JournalPath() { return owner.IncomeJournalPath(); }
            public RecoveryFileWriter.Write Enqueue(string path, byte[] payload) { return recoveryFileWriter.Enqueue(path, RecoveryKindIncome, payload); }
            public bool Done(RecoveryFileWriter.Write write) { return recoveryFileWriter.IsCompleted(write); }
            public void Wait(RecoveryFileWriter.Write write) { recoveryFileWriter.Wait(write); }
            public byte[] ReadJournal() { return ReadRecoveryFile(owner.IncomeJournalPath(), RecoveryKindIncome); }
            public void Log(string message) { owner.LogBoth(message); }
            public void Ack(ulong seq) { owner.SendIncomeAck(seq, AckDurable); }
        }

        internal static void PutIncomeWord64(byte[] data, int offset, ulong value)
        {
            new StatsBytes { U64 = value }.Put64(data, offset);
        }

        internal static void PutIncomeWord32(byte[] data, int offset, uint value)
        {
            new StatsBytes { U32 = value }.Put32(data, offset);
        }

        private static uint CommitContentHash(Guid branch, ulong commitSeq, long cumulative, uint coinId,
            ulong sourceEventId, uint ordinal)
        {
            return IncomeJournalDurability.CommitContentHash(branch, commitSeq, cumulative, coinId, sourceEventId, ordinal);
        }

        private static IncomeCommit SyntheticCommit(Guid branch, ulong commitSeq, long cumulative,
            uint coinId, uint contentHash)
        {
            return IncomeJournalDurability.SyntheticCommit(branch, commitSeq, cumulative, coinId, contentHash);
        }

        private void RequestIncomePersist()
        {
            IncomeJournalDurability.RequestIncomePersist(currencyState, new IncomeJournalPort(this));
        }

        private void TickIncomePersist(float now)
        {
            IncomeJournalDurability.TickIncomePersist(currencyState, new IncomeJournalPort(this), now);
        }

        private void WaitForIncomeRecoveryWrite()
        {
            IncomeJournalDurability.WaitForIncomeRecoveryWrite(currencyState, new IncomeJournalPort(this));
        }

        private void CompleteIncomeRecoveryWrite(float now)
        {
            IncomeJournalDurability.CompleteIncomeRecoveryWrite(currencyState, new IncomeJournalPort(this), now);
        }

        private RecoveryFileWriter.Write WriteIncomeJournal(WalletApplication wallet, ulong commitSeq, long cumulative)
        {
            return IncomeJournalDurability.WriteIncomeJournal(currencyState, new IncomeJournalPort(this), wallet, commitSeq, cumulative);
        }

        private void ReconcileIncomeJournal(WalletApplication preparedWallet = null)
        {
            IncomeJournalDurability.ReconcileIncomeJournal(currencyState, new IncomeJournalPort(this), preparedWallet);
        }

        private const int ClientRecoveryCompletionCapacity = 8;
        private readonly CoopRecoveryInteractionCore coopRecoveryInteraction = new CoopRecoveryInteractionCore();
        private readonly Dictionary<PlayerController, ClientRecoveryCompletion> clientRecoveryCompletions =
            new Dictionary<PlayerController, ClientRecoveryCompletion>();
        private readonly ClientRecoveryCompletionGateCore clientRecoveryCompletionGate = new ClientRecoveryCompletionGateCore();
        private bool clientRecoveryCompletionActive { get { return clientRecoveryCompletionGate.Active; } }

        private sealed class ClientRecoveryCompletionGateCore
        {
            private bool clientRecoveryCompletionActive;
            internal bool Active { get { return clientRecoveryCompletionActive; } }

            internal bool TryBegin(EtgMultiplayerPlugin owner, byte[] packet, PeerHandle source)
            {
                if (clientRecoveryCompletionActive || !owner.ClientRecoveryHandshakeMatches(packet, source)) return false;
                clientRecoveryCompletionActive = true;
                return true;
            }

            internal void Clear() { clientRecoveryCompletionActive = false; }
        }

        private sealed class ClientRecoveryCompletion
        {
            public ClientRecoveryHandshake handshake;
            public Guid nonce;
            public PlayerController player, recoveryOwner, coopOwner;
            public HealthHaver health;
            public UnityEngine.Object body, gun, secondGun, knockback, sprite, animator, firstHand, secondHand;
            public ClientJournalRestore journalReceipt;
            public ClientInventoryPreparation preparation;
            public PlayerVitals vitals, before, after;
            public CoopLife life, lifeBefore;
            public uint hit, rescue, shot, mesh, completedEpoch, hostCompletedEpoch;
            public uint nextHit, nextRescue, nextShot, nextMesh;
            public int drop, nextDrop, deaths, coopOwnerId, playerId;
            public bool prepared, downed, recoveryDamage, coopDamage, coopCollisions;
            public bool debug, godMode, godMember, suppressAnimation, forceZero, started, completed, failed;
            public bool nextDowned, nextCoopDamage, nextCoopCollisions, restoredAlive;
            public Color coopColor, nextCoopColor;
            public byte phase;
            public float recoveryStart, sendTimer, nativeHealth, nativeArmor, nativeMaximum, completedAt;
            public bool nativeDamage;
        }

        private static CoopLife CopyRecoveryLife(CoopLife source)
        {
            return new CoopLife {
                identity = source.identity, deaths = source.deaths, revivedDeaths = source.revivedDeaths,
                reviveFloor = source.reviveFloor, revival = source.revival, downed = source.downed, rescuer = source.rescuer,
                progress = source.progress, phase = source.phase, reason = source.reason, profile = source.profile,
                lifeRevision = source.lifeRevision, anchor = source.anchor, anchorFloor = source.anchorFloor, ghostSpeed = source.ghostSpeed,
                committedPublished = source.committedPublished, episodeStart = source.episodeStart,
                episodeTicks = source.episodeTicks, recoveryStart = source.recoveryStart };
        }

        private static bool RecoveryLifeSame(CoopLife left, CoopLife right)
        {
            return left != null && right != null && left.identity == right.identity
                && left.deaths == right.deaths && left.revivedDeaths == right.revivedDeaths
                && left.reviveFloor == right.reviveFloor && left.revival == right.revival && left.downed == right.downed
                && left.rescuer == right.rescuer && left.progress.Equals(right.progress)
                && left.phase == right.phase && left.reason == right.reason && left.profile == right.profile
                && left.lifeRevision == right.lifeRevision && left.anchor.Equals(right.anchor)
                && left.anchorFloor == right.anchorFloor
                && left.ghostSpeed.Equals(right.ghostSpeed)
                && left.committedPublished == right.committedPublished
                && left.episodeStart.Equals(right.episodeStart) && left.episodeTicks.Equals(right.episodeTicks)
                && left.recoveryStart.Equals(right.recoveryStart);
        }

        private static bool RecoveryCompletionObjectCurrent(UnityEngine.Object value, UnityEngine.Object expected)
        {
            return ReferenceEquals(value, expected) && (ReferenceEquals(expected, null) || expected != null);
        }

        private ClientRecoveryCompletion CaptureClientRecoveryCompletion(byte[] packet)
        {
            ClientRecoveryHandshake handshake = clientRecoveryHandshake;
            RequireRecovery(ClientRecoveryHandshakeCurrent(handshake), "Recovery acknowledgement owner is unavailable.");
            PlayerController player = handshake.player;
            CoopLife life = null;
            RequireRecovery(localVitals != null && coopLives.TryGetValue(mySlot, out life) && life != null
                && life.identity == participantId && player.specRigidbody != null
                && ReferenceEquals(recoveryProtectedPlayer, player) && player.healthHaver.PreventAllDamage
                && !settlementPending && !settlementFinalized,
                "Recovery acknowledgement has no protected native owner.");
            ClientJournalRestore receipt = null;
            if (!handshake.hostResume)
                RequireRecovery(clientJournalRestores.TryGetValue(player, out receipt) && receipt.completed
                    && !receipt.failed && ReferenceEquals(receipt.journal, handshake.journal),
                    "Recovery acknowledgement has no exact committed journal.");
            PlayerVitals authoritative = ReadVitalsCoreRecord(packet, RecoveryHandshakeVitalsOffset);
            if (authoritative == null)
            {
                for (int i = RecoveryHandshakeVitalsOffset; i < RecoveryHandshakeTailOffset; i++)
                    RequireRecovery(packet[i] == 0, "Recovery acknowledgement has malformed vitals.");
            }
            else RequireRecovery(packet[RecoveryHandshakeVitalsOffset] == mySlot,
                "Recovery acknowledgement vitals belong to another slot.");
            int nextDrop = BitConverter.ToInt32(packet, 36);
            RequireRecovery(nextDrop > 0, "Recovery acknowledgement has an invalid drop counter.");
            HealthHaver health = player.healthHaver;
            ClientRecoveryCompletion completion = new ClientRecoveryCompletion {
                handshake = handshake, nonce = handshake.nonce, player = player, health = health,
                body = player.specRigidbody, gun = player.inventory.CurrentGun, secondGun = player.inventory.CurrentSecondaryGun,
                knockback = player.knockbackDoer, sprite = player.sprite, animator = player.spriteAnimator,
                firstHand = player.primaryHand, secondHand = player.secondaryHand,
                recoveryOwner = recoveryProtectedPlayer, recoveryDamage = recoverySavedPreventDamage,
                coopOwner = coopProtectedPlayer, coopOwnerId = coopProtectedPlayerId, playerId = player.GetInstanceID(),
                coopDamage = coopSavedPreventDamage, coopCollisions = coopSavedCollisions, coopColor = coopSavedColor,
                preparation = clientInventoryPreparation, prepared = clientRecoveryInventoryPrepared,
                journalReceipt = receipt, vitals = localVitals, before = CopyRecoveryVitals(localVitals),
                after = CopyRecoveryVitals(localVitals), life = life, lifeBefore = CopyRecoveryLife(life),
                hit = nextHitSequence, drop = nextDropId, rescue = localRescueSequence,
                shot = playerShotLifecycleCounters.CurrentId, mesh = nextPlayerMeshId, deaths = player.DeathsThisRun,
                nextHit = Math.Max(nextHitSequence, BitConverter.ToUInt32(packet, 32)),
                nextDrop = Math.Max(nextDropId, nextDrop),
                nextRescue = Math.Max(localRescueSequence, BitConverter.ToUInt32(packet, 96)),
                nextShot = Math.Max(playerShotLifecycleCounters.CurrentId, BitConverter.ToUInt32(packet, 100)),
                nextMesh = Math.Max(nextPlayerMeshId, BitConverter.ToUInt32(packet, 104)),
                completedEpoch = clientRecoveryCompletedEpoch, hostCompletedEpoch = clientHostResumeCompletedEpoch,
                downed = localDowned, phase = localLifePhase, recoveryStart = localRecoveryStart,
                sendTimer = vitalsSendTimer, debug = DebugModeEnabled, godMode = DebugGodModeSelected,
                godMember = godModePlayers.Contains(player), suppressAnimation = coopLifeReplication.WipeDeathAnimationSuppressed,
                forceZero = player.ForceZeroHealthState, nativeHealth = health.GetCurrentHealth(),
                nativeArmor = health.Armor, nativeMaximum = health.GetMaxHealth(),
                nativeDamage = health.PreventAllDamage };
            if (authoritative != null)
            {
                if (unchecked((int)(authoritative.sequence - completion.after.sequence)) > 0)
                    completion.after.sequence = authoritative.sequence;
                completion.after.damageTaken = Math.Max(completion.after.damageTaken, authoritative.damageTaken);
                completion.after.armorLost = Math.Max(completion.after.armorLost, authoritative.armorLost);
                completion.after.deaths = Math.Max(completion.after.deaths, authoritative.deaths);
            }
            completion.after.sequence++;
            if (completion.after.sequence == 0) completion.after.sequence = 1;
            return completion;
        }

        private void RequireClientRecoveryCompletion(ClientRecoveryCompletion completion)
        {
            RequireRecovery(completion != null && !completion.failed && !completion.completed
                && ReferenceEquals(clientRecoveryHandshake, completion.handshake)
                && completion.handshake.nonce == completion.nonce
                && ClientRecoveryHandshakeCurrent(completion.handshake),
                "Recovery acknowledgement changed during native completion.");
            PlayerController player = completion.player;
            RequireRecovery(player != null && completion.health != null
                && RecoveryCompletionObjectCurrent(player.specRigidbody, completion.body)
                && RecoveryCompletionObjectCurrent(player.inventory.CurrentGun, completion.gun)
                && RecoveryCompletionObjectCurrent(player.inventory.CurrentSecondaryGun, completion.secondGun)
                && RecoveryCompletionObjectCurrent(player.knockbackDoer, completion.knockback)
                && RecoveryCompletionObjectCurrent(player.sprite, completion.sprite)
                && RecoveryCompletionObjectCurrent(player.spriteAnimator, completion.animator)
                && RecoveryCompletionObjectCurrent(player.primaryHand, completion.firstHand)
                && RecoveryCompletionObjectCurrent(player.secondaryHand, completion.secondHand)
                && player.ForceZeroHealthState == completion.forceZero && player.DeathsThisRun == completion.deaths
                && completion.health.GetCurrentHealth().Equals(completion.nativeHealth)
                && completion.health.Armor.Equals(completion.nativeArmor)
                && completion.health.GetMaxHealth().Equals(completion.nativeMaximum)
                && completion.health.PreventAllDamage == completion.nativeDamage,
                "Recovery native state changed during completion.");
            CoopLife life;
            RequireRecovery(coopLives.TryGetValue(mySlot, out life) && ReferenceEquals(life, completion.life)
                && RecoveryLifeSame(life, completion.lifeBefore)
                && ReferenceEquals(localVitals, completion.vitals) && RecoveryVitalsSame(localVitals, completion.before)
                && nextHitSequence == completion.hit && nextDropId == completion.drop
                && localRescueSequence == completion.rescue && playerShotLifecycleCounters.CurrentId == completion.shot
                && nextPlayerMeshId == completion.mesh && clientRecoveryCompletedEpoch == completion.completedEpoch
                && clientHostResumeCompletedEpoch == completion.hostCompletedEpoch
                && ReferenceEquals(clientInventoryPreparation, completion.preparation)
                && clientRecoveryInventoryPrepared == completion.prepared
                && ReferenceEquals(recoveryProtectedPlayer, completion.recoveryOwner)
                && recoverySavedPreventDamage == completion.recoveryDamage
                && coopProtection.MatchesRecoverySnapshot(completion.coopOwner, completion.coopOwnerId,
                    completion.coopDamage, completion.coopCollisions, completion.coopColor)
                && localDowned == completion.downed && localLifePhase == completion.phase
                && localRecoveryStart.Equals(completion.recoveryStart) && vitalsSendTimer.Equals(completion.sendTimer)
                && DebugModeEnabled == completion.debug && DebugGodModeSelected == completion.godMode
                && godModePlayers.Contains(player) == completion.godMember
                && coopLifeReplication.WipeDeathAnimationSuppressed == completion.suppressAnimation
                && !settlementPending && !settlementFinalized,
                "Recovery managed state changed during completion.");
            if (completion.journalReceipt != null)
            {
                ClientJournalRestore receipt;
                RequireRecovery(clientJournalRestores.TryGetValue(player, out receipt)
                    && ReferenceEquals(receipt, completion.journalReceipt) && receipt.completed && !receipt.failed
                    && ReferenceEquals(receipt.journal, completion.handshake.journal),
                    "Recovery journal receipt changed during completion.");
            }
        }

        private void SetClientRecoveryHealth(ClientRecoveryCompletion completion, float value)
        {
            RequireClientRecoveryCompletion(completion);
            completion.nativeHealth = Mathf.Min(value, completion.nativeMaximum);
            completion.health.ForceSetCurrentHealth(value);
            RequireClientRecoveryCompletion(completion);
        }

        private void SetClientRecoveryArmor(ClientRecoveryCompletion completion, float value)
        {
            RequireClientRecoveryCompletion(completion);
            float restoreHealth = completion.nativeHealth;
            bool reviveForArmor = value > 0f && !completion.forceZero && completion.health.IsDead;
            if (reviveForArmor)
            {
                RequireRecovery(completion.nativeMaximum > 0f, "Recovery armor has no native health capacity.");
                // Native Armor ignores a dead non-robot player; retain recovery protection throughout.
                SetClientRecoveryHealth(completion, Mathf.Min(1f, completion.nativeMaximum));
            }
            completion.nativeArmor = value;
            completion.health.Armor = value;
            RequireClientRecoveryCompletion(completion);
            if (reviveForArmor) SetClientRecoveryHealth(completion, restoreHealth);
        }

        private void ApplyClientRecoveryCompletion(ClientRecoveryCompletion completion, PlayerVitals authoritative)
        {
            PlayerController player = completion.player;
            Action validate = delegate { RequireClientRecoveryCompletion(completion); };
            if (authoritative != null
                && !clientRecoveryProgress.ArkFactoryReset
                && clientGunSoulRecoverySequence == 0
                && unchecked((int)(authoritative.sequence - completion.before.sequence)) > 0)
            {
                SetClientRecoveryHealth(completion, authoritative.health);
                SetClientRecoveryArmor(completion, authoritative.armor);
            }
            CoopLife life = completion.lifeBefore;
            bool hostMidRunGhostWait = life.downed && life.reason == LifeReasonMidRunWait
                && life.anchorFloor == completion.handshake.floor;
            bool hostDown = life.downed && life.deaths > life.revivedDeaths;
            if (hostDown)
            {
                SetClientRecoveryHealth(completion, 0f);
                SetClientRecoveryArmor(completion, 0f);
            }
            bool ownsSnapshot = ReferenceEquals(completion.coopOwner, player)
                && completion.coopOwnerId == completion.playerId;
            bool heal = completion.health.IsDead && !hostDown && !life.downed
                && life.revivedDeaths >= completion.after.deaths;
            bool pendingRevival = heal && life.deaths == completion.after.deaths
                && life.revivedDeaths == completion.after.deaths && life.reviveFloor == completion.handshake.floor
                && (life.revival == CoopRevivalKind.Chest || life.revival == CoopRevivalKind.ChestImmediate
                    || life.revival == CoopRevivalKind.Boss || life.revival == CoopRevivalKind.FriendshipCookie);
            heal = heal && !pendingRevival;
            completion.nextDowned = (completion.health.IsDead && !heal) || hostMidRunGhostWait;
            completion.nextCoopDamage = ownsSnapshot ? completion.coopDamage : completion.recoveryDamage;
            completion.nextCoopCollisions = ownsSnapshot ? completion.coopCollisions : player.specRigidbody.CollideWithOthers;
            completion.nextCoopColor = ownsSnapshot ? completion.coopColor
                : player.sprite != null ? player.sprite.color : Color.white;
            if (completion.nextDowned)
            {
                coopLifeReplication.AnchorDownedPlayerAt(life.anchor);
                localRecoveryVitals.RestoreGhostSpeed(life.ghostSpeed, player);
                RecoverCoopPitFall(player);
                if (!completion.downed || !ownsSnapshot || !player.IsGhost) ApplyCoopDowningNative(player, validate);
            }
            else if (heal || completion.downed || ownsSnapshot || player.IsGhost)
            {
                // Health writes use the completion lease; the shared helper restores presentation.
                if (heal)
                {
                    if (completion.forceZero || completion.nativeMaximum <= 0f)
                        SetClientRecoveryArmor(completion, Mathf.Max(2f, completion.nativeArmor));
                    else SetClientRecoveryHealth(completion, Mathf.Min(1f, completion.nativeMaximum));
                    completion.health.IsVulnerable = true;
                    validate();
                }
                RestoreCoopPlayerNative(player, false, ownsSnapshot, completion.nativeDamage,
                    completion.coopCollisions, completion.coopColor, validate);

                if (heal)
                {
                    completion.health.TriggerInvulnerabilityPeriod(2f);
                    validate();
                }
                completion.restoredAlive = true;
            }

            completion.after.health = completion.nativeHealth;
            completion.after.maximum = completion.nativeMaximum;
            completion.after.armor = completion.nativeArmor;
            completion.after.flags = (byte)((completion.after.flags & ~1) | (completion.nextDowned ? 1 : 0));
            if (completion.journalReceipt != null)
            {
                ClientRecoveryJournal journal = completion.handshake.journal;
                bool cloneWaiting = completion.nextDowned && (journal.vitals.flags & 5) == 5
                    && journal.floor == completion.handshake.floor
                    && completion.before.deaths == journal.vitals.deaths
                    && completion.after.deaths == journal.vitals.deaths
                    && life.deaths <= journal.vitals.deaths && life.revivedDeaths < journal.vitals.deaths;
                completion.after.flags = (byte)((completion.after.flags & ~4) | (cloneWaiting ? 4 : 0));
                bool gunSoulWaiting = completion.nextDowned && journal.gunSoul != null && journal.gunSoul.waiting
                    && journal.floor == completion.handshake.floor
                    && completion.before.deaths == journal.vitals.deaths
                    && completion.after.deaths == journal.vitals.deaths
                    && life.deaths <= journal.vitals.deaths && life.revivedDeaths < journal.vitals.deaths;
                completion.after.flags = (byte)((completion.after.flags & ~32) | (gunSoulWaiting ? 32 : 0));
            }
            completion.completedAt = Time.unscaledTime;
            validate();
        }

        // No native input or damage lease is released during the staged restore.
        // Keep the recovery gate closed across release callbacks, then publish only
        // if the same native player and ACK are still current.
        private void ReleaseCompletedClientRecoveryProtection(ClientRecoveryCompletion completion)
        {
            RequireClientRecoveryCompletion(completion);
            if (completion.restoredAlive)
            {
                completion.player.CurrentInputState = PlayerInputState.AllInput;
                RequireClientRecoveryCompletion(completion);
            }
            completion.player.ClearInputOverride(RecoveryInput);
            RequireClientRecoveryCompletion(completion);
            bool ownsSnapshot = ReferenceEquals(completion.coopOwner, completion.player)
                && completion.coopOwnerId == completion.playerId;
            completion.nativeDamage = completion.nextDowned
                || (ownsSnapshot ? completion.coopDamage : completion.recoveryDamage)
                || (completion.debug && completion.godMode);
            completion.health.PreventAllDamage = completion.nativeDamage;
            RequireClientRecoveryCompletion(completion);
        }

        private bool OwnsClientRecoveryAcknowledgement(ClientRecoveryHandshake attempt)
        {
            return attempt != null && ReferenceEquals(clientRecoveryHandshake, attempt)
                && ClientRecoveryHandshakeCurrent(attempt);
        }

        private bool ClientRecoveryPublicationCurrent(ClientRecoveryCompletion completion)
        {
            ClientRecoveryHandshake attempt = completion.handshake;
            return completion.completed && Instance == this
                && RecoveryIdentityMatches(true, attempt.slot, attempt.wire, attempt.run, attempt.participant,
                    attempt.epoch, attempt.binding) && myFloor == attempt.floor && manualPeer.Equals(attempt.connection)
                && clientRecoveryCompletedEpoch == attempt.epoch && clientRecoveryHandshake == null
                && GameManager.HasInstance && ReferenceEquals(GameManager.Instance, attempt.manager)
                && completion.player != null && ReferenceEquals(attempt.manager.PrimaryPlayer, completion.player);
        }

        private void PublishClientRecoveryCompletion(ClientRecoveryCompletion completion)
        {
            RequireClientRecoveryCompletion(completion);
            combatProgress.RestorePublishedHitSequence(completion.nextHit);
            pickupGrantAndIdentity.RestoreDropId(completion.nextDrop);
            coopLifeReplication.ResumeRescueSequence(completion.nextRescue);
            playerShotLifecycleCounters.ResumeRecoveredId(completion.nextShot);
            playerMeshIdCursor.PublishRecoveredId(completion.nextMesh);
            localVitals.sequence = completion.after.sequence; localVitals.flags = completion.after.flags;
            localVitals.health = completion.after.health; localVitals.maximum = completion.after.maximum;
            localVitals.armor = completion.after.armor; localVitals.damageTaken = completion.after.damageTaken;
            localVitals.armorLost = completion.after.armorLost; localVitals.deaths = completion.after.deaths;
            completion.player.DeathsThisRun = completion.after.deaths;
            SetLocalDowned(completion.nextDowned);
            if (completion.journalReceipt != null) teamCloneWaitSlot.RestoreJournalWait(completion.after.flags);
            if (completion.journalReceipt != null) localRecoveryVitals.RestoreJournalWait(completion.after.flags);
            if (completion.nextDowned)
            {
                coopLifeReplication.AnchorDownedPlayerAt(completion.lifeBefore.anchor);
                localRecoveryVitals.RestoreGhostSpeed(completion.lifeBefore.ghostSpeed, completion.player);
                midRunGhostWait.PublishDownedRecovery(completion.lifeBefore, completion.handshake.floor);
                coopProtection.PublishDownedRecovery(completion.player, completion.playerId,
                    completion.nextCoopDamage, completion.nextCoopCollisions, completion.nextCoopColor);
                SetLocalLifePhase(completion.lifeBefore.phase);
            }
            else
            {
                midRunGhostWait.EndWait();
                coopProtection.ClearIdentity();
                if (completion.restoredAlive || completion.lifeBefore.reason == LifeReasonFloorLoad)
                {
                    if (completion.lifeBefore.phase == LifePhaseAlive)
                        SetLocalAliveAndClearRecoveryStart();
                    else
                        BeginLocalRecoveryAt(completion.completedAt);
                }
            }
            clientRecoveryProgress.ReleaseProtection();
            if (completion.debug && completion.godMode) godModePlayers.Add(completion.player);
            if (completion.journalReceipt != null) clientJournalRestores.Remove(completion.player);
            ClearClientInventoryPreparation();
            clientRecoveryGate.ClearRequirement();
            if (completion.handshake.hostResume)
            {
                coopRecoveryInteraction.ClearHostResumeRequirement();
                checkpointHandoff.CompleteClientResume(sessionEpoch);
            }
            clientRecoveryProgress.PublishCompletion(sessionEpoch);
            RequireRecovery(clientRecoveryGate.TryConsumePublishedHandshake(completion.handshake), "client recovery publication owner");
            CompleteGunSoulWorldRecovery();
            localRecoveryVitals.RequestImmediateReport();
            completion.completed = true;
            clientRecoveryCompletions.Remove(completion.player);
        }

        private void CompleteClientRecoveryHandshake(byte[] packet, PeerHandle source)
        {
            if (!clientRecoveryCompletionGate.TryBegin(this, packet, source)) return;
            ClientRecoveryHandshake attempt = clientRecoveryHandshake;
            ClientRecoveryCompletion completion = null;
            try
            {
                byte[] frozen = (byte[])packet.Clone();
                PlayerController player = clientRecoveryHandshake.player;
                RequireRecovery(!clientRecoveryCompletions.ContainsKey(player),
                    "This native recovery completion cannot be replayed.");
                List<PlayerController> retired = new List<PlayerController>();
                foreach (PlayerController owner in clientRecoveryCompletions.Keys)
                    if (owner == null) retired.Add(owner);
                foreach (PlayerController owner in retired) clientRecoveryCompletions.Remove(owner);
                RequireRecovery(clientRecoveryCompletions.Count < ClientRecoveryCompletionCapacity,
                    "Recovery completion capacity exhausted.");
                completion = CaptureClientRecoveryCompletion(frozen);
                RequireClientRecoveryCompletion(completion);
                clientRecoveryCompletions.Add(player, completion);
                completion.started = true;
                ApplyClientRecoveryCompletion(completion, ReadVitalsCoreRecord(frozen, RecoveryHandshakeVitalsOffset));
                ReleaseCompletedClientRecoveryProtection(completion);
                PublishClientRecoveryCompletion(completion);
            }
            catch (Exception error)
            {
                string failure = error.Message;
                if (completion != null && completion.started && !completion.completed)
                {
                    try
                    {
                        // Native output validation can fail while this still owns the player.
                        // Reprotect only that exact owner; do not touch a callback-installed replacement.
                        if (OwnsClientRecoveryAcknowledgement(attempt))
                        {
                            completion.player.SetInputOverride(RecoveryInput);
                            if (OwnsClientRecoveryAcknowledgement(attempt))
                                completion.health.PreventAllDamage = true;
                        }
                    }
                    catch (Exception protectionError) { failure += "; recovery protection: " + protectionError.Message; }
                    finally { completion.failed = true; }
                }
                if (OwnsClientRecoveryAcknowledgement(attempt))
                    SetRecoveryError("Recovery acknowledgement remains blocked: " + failure);
                else LogBoth("Discarded retired recovery acknowledgement: " + failure);
            }
            finally { clientRecoveryCompletionGate.Clear(); }
            if (completion == null || !ClientRecoveryPublicationCurrent(completion)) return;
            if (steamLobby != null) steamLobby.NoteBaselineInstalled();
            if (!ClientRecoveryPublicationCurrent(completion)) return;
            PersistClientRecovery();
            if (ClientRecoveryPublicationCurrent(completion))
                LogBoth("Client recovery acknowledged; original slot " + attempt.slot + " is playable.");
        }
    }
}
