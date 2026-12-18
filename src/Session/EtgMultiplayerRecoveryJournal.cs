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

        private sealed class ClientRecoveryJournal
        {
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
            if (durable > activeEffectsState.activeItemUseOrdinal && durable - activeEffectsState.activeItemUseOrdinal > 32u) return durable;
            return (uint)Math.Min(uint.MaxValue, (ulong)activeEffectsState.activeItemUseOrdinal + 128u);
        }

        private static void ValidateClientJournal(ClientRecoveryJournal journal)
        {
            RequireRecovery(journal != null && journal.identity != Guid.Empty && journal.host != Guid.Empty
                && journal.identity != journal.host && journal.slot > 0 && journal.slot <= MaxPeers
                && journal.nativeSaveSlot >= SaveManager.SaveSlot.A && journal.nativeSaveSlot <= SaveManager.SaveSlot.D
                && journal.epoch != 0 && journal.floor > 0 && journal.floor <= ushort.MaxValue
                && journal.nextDrop > 0 && journal.nextDrop < int.MaxValue
                && IsFinite(journal.position.x) && IsFinite(journal.position.y)
                && journal.position.sqrMagnitude < 1e10f, "Invalid client recovery identity or world.");
            IPEndPoint endpoint;
            // R13.3：对端身份可以是 IP:port，也可以是 Steam 对端文本（steam:<id>）。
            // 两条形状都合法，其余一律拒绝。
            RequireRecovery(journal.address != null && journal.address.Length <= 64
                && (ParseConnectTarget(journal.address, 7777, out endpoint)
                    || SteamJoinTargets.IsSteamPeerAddress(journal.address)),
                "Invalid recovery host address.");
            RequireRecovery(journal.grants.Count <= PickupGrantJournalCapacity && journal.drops.Count <= PickupDropJournalCapacity
                && journal.vitals != null,
                "Invalid recovery operation ledger.");
            RequireRecovery(journal.incomeBranch != Guid.Empty && journal.incomeCumulative >= 0L,
                "Invalid recovery income watermark.");
            RequireRecovery(IsFinite(journal.damageApplied) && journal.damageApplied >= 0f
                && (journal.damageGeneration != 0 ? journal.damageWire != Guid.Empty
                    : journal.damageApplied == 0f && journal.damageSequence == 0u),
                "Invalid recovery damage credit watermark.");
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

        private static byte[] EncodeClientJournal(ClientRecoveryJournal journal)
        {
            ValidateClientJournal(journal);
            byte[] address = Encoding.ASCII.GetBytes(journal.address);
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                RecoveryPickupRefs refs = RecoveryPickupRefs.WriteHeader(writer);
                byte[] inventory = EncodeRecoveryInventory(journal.inventory, refs);
                writer.Write(journal.identity.ToByteArray()); writer.Write(journal.host.ToByteArray());
                writer.Write(journal.slot); writer.Write((byte)journal.nativeSaveSlot); writer.Write(journal.ended);
                writer.Write(journal.epoch); writer.Write(journal.floor);
                writer.Write(journal.position.x); writer.Write(journal.position.y);
                writer.Write(journal.hitSequence); writer.Write(journal.nextDrop);
                writer.Write(journal.incomeBranch.ToByteArray());
                writer.Write(journal.incomeCommit); writer.Write(journal.incomeCumulative);
                writer.Write((byte)address.Length); writer.Write(address);
                writer.Write(inventory.Length); writer.Write(inventory);
                byte[] vitals = new byte[VitalsRecordSize];
                string equipment = refs.WriteText(journal.vitals.equipText);
                WriteVitalsRecord(vitals, 0, journal.slot, journal.vitals, equipment);
                writer.Write(vitals);
                writer.Write(journal.grants.Count);
                List<int> grants = new List<int>(journal.grants);
                grants.Sort();
                foreach (int id in grants) writer.Write(id);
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
                writer.Write(0x314F4941u);
                writer.Write(journal.activeItemUseOrdinal);
                writer.Write(0x31524344u); // DCR1, scoped by this journal's epoch, floor and seat
                writer.Write(journal.damageWire.ToByteArray());
                writer.Write(journal.damageGeneration);
                writer.Write(journal.damageApplied);
                writer.Write(journal.damageSequence);
                RequireRecovery(stream.Length <= MaxRecoveryBytes, "Client recovery journal is too large.");
                return stream.ToArray();
            }
        }

        private static ClientRecoveryJournal DecodeClientJournal(byte[] payload)
        {
            if (payload == null || payload.Length > MaxRecoveryBytes) return null;
            try
            {
                using (MemoryStream stream = new MemoryStream(payload, false))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    RecoveryPickupRefs refs = RecoveryPickupRefs.ReadHeader(reader);
                    ClientRecoveryJournal journal = new ClientRecoveryJournal();
                    journal.identity = new Guid(reader.ReadBytes(16)); journal.host = new Guid(reader.ReadBytes(16));
                    journal.slot = reader.ReadByte();
                    journal.nativeSaveSlot = (SaveManager.SaveSlot)reader.ReadByte();
                    byte ended = reader.ReadByte();
                    RequireRecovery(ended <= 1, "Invalid ended flag.");
                    journal.ended = ended == 1;
                    journal.epoch = reader.ReadUInt32(); journal.floor = reader.ReadInt32();
                    journal.position = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                    journal.hitSequence = reader.ReadUInt32(); journal.nextDrop = reader.ReadInt32();
                    journal.incomeBranch = new Guid(reader.ReadBytes(16));
                    journal.incomeCommit = reader.ReadUInt64(); journal.incomeCumulative = reader.ReadInt64();
                    RequireRecovery(journal.incomeBranch != Guid.Empty && journal.incomeCumulative >= 0L,
                        "Invalid recovery income watermark.");
                    int size = reader.ReadByte();
                    RequireRecovery(size > 0 && size <= 64, "Invalid recovery address length.");
                    journal.address = Encoding.ASCII.GetString(reader.ReadBytes(size));
                    size = reader.ReadInt32();
                    RequireRecovery(size > 0 && size <= MaxRecoveryBytes && size <= stream.Length - stream.Position,
                        "Invalid recovery inventory length.");
                    journal.inventory = DecodeRecoveryInventory(reader.ReadBytes(size), refs);
                    RequireRecovery(journal.inventory != null, "Invalid recovery inventory payload.");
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
                    if (stream.Position < stream.Length)
                    {
                        RequireRecovery(reader.ReadUInt32() == 0x314F4941u, "Invalid active item journal suffix.");
                        journal.activeItemUseOrdinal = reader.ReadUInt32();
                    }
                    if (stream.Position < stream.Length)
                    {
                        RequireRecovery(reader.ReadUInt32() == 0x31524344u, "Invalid damage credit journal suffix.");
                        journal.damageWire = new Guid(reader.ReadBytes(16));
                        journal.damageGeneration = reader.ReadByte();
                        journal.damageApplied = reader.ReadSingle();
                        journal.damageSequence = reader.ReadUInt32();
                    }
                    RequireRecovery(stream.Position == stream.Length, "Unexpected recovery journal suffix.");
                    ValidateClientJournal(journal);
                    return journal;
                }
            }
            catch (InvalidDataException) { return null; }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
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
    }
}
