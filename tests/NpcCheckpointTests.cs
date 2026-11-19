using System;
using System.Collections.Generic;
using System.IO;

public static class SaveManager { public enum SaveSlot { A, B, C, D } public static SaveSlot CurrentSaveSlot; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxCheckpointPlayerBytes = 256 * 1024, StatsRecordSize = 1;
        private const byte ProtocolRevision = 94, MsgCheckpoint = 0x0E,
            CheckpointPrepare = 1, CheckpointCapture = 3, CheckpointUpload = 4, CheckpointRestore = 7, CheckpointCancel = 8;
        private const int CheckpointHeaderSize = 104, CheckpointChunkBytes = 896, Magic = 123;
        private byte mySlot = 1;
        private sealed class GameStats { public byte value; }
        private sealed class FloorDescriptor { public uint epoch; public int generation, seed, nextIndex; public string scene; public byte bossRushMode, pastMode, arkReset, shortcutFloor; public bool firstShortcutFloor, rainbow; }
        private sealed class CheckpointNativeContext { public byte value; public bool rainbow; }
        private sealed class PlayerRunStats { }
        private sealed class CoopLife { public Guid identity; public int deaths, revivedDeaths, reviveFloor; public bool downed; }
        private static void WriteCheckpointStats(BinaryWriter writer, GameStats stats) { writer.Write(stats.value); }
        private static GameStats ReadCheckpointStats(BinaryReader reader) { return new GameStats { value = reader.ReadByte() }; }
        private static void WriteCheckpointNativeContext(BinaryWriter writer, CheckpointNativeContext context)
        { writer.Write(context.value); writer.Write(context.rainbow); }
        private static CheckpointNativeContext ReadCheckpointNativeContext(BinaryReader reader)
        { return new CheckpointNativeContext { value = reader.ReadByte(), rainbow = ReadCheckpointBool(reader) }; }
        private void WriteRunStatsRecord(byte[] bytes, int offset, int slot, PlayerRunStats stats) { bytes[offset] = (byte)slot; }
        private static PlayerRunStats ReadRunStatsRecord(byte[] bytes, int offset)
        { return bytes[offset] <= MaxPeers ? new PlayerRunStats() : null; }

        private static HostCheckpoint FixtureCheckpoint(ClientRecoveryJournal journal)
        {
            HostCheckpoint checkpoint = new HostCheckpoint {
                id = Guid.NewGuid(), host = journal.identity, created = DateTime.UtcNow.Ticks,
                epoch = journal.epoch, incomeBranch = Guid.NewGuid(),
                native = new CheckpointNativeContext { value = 42 },
                floor = new FloorDescriptor { epoch = journal.epoch, generation = journal.floor + 1, scene = "tt5" }
            };
            CheckpointPlayer player = new CheckpointPlayer { identity = journal.identity, slot = 0,
                inventory = journal.inventory, vitals = journal.vitals,
                sessionStats = new GameStats { value = 7 }, savedStats = new GameStats { value = 8 } };
            foreach (NpcContribution record in journal.npcContributions)
                player.npcContributions.Add(CopyNpcContribution(record));
            player.synergies.Add(31);
            checkpoint.players.Add(0, player);
            checkpoint.stats.Add(0, new PlayerRunStats());
            checkpoint.lives.Add(0, new CoopLife { identity = player.identity });
            return checkpoint;
        }

        private static void TestNpcCheckpoint()
        {
            Fresh(); PlayerController p = Player(new Gun(71), new Gun(72));
            GunberMuncherController m = new GunberMuncherController();
            m.TossPlayerEquippedGun(p);
            object routine = m.DoReward(p);
            NpcRewardOrigin origin = Reward(m, routine, p);
            origin.pickup = new Gun(73); origin.requestedId = 74;
            Instance.RecordNpcContributionReward(origin);
            HostCheckpoint checkpoint = FixtureCheckpoint(Instance.saved);
            NpcContribution record = checkpoint.players[0].npcContributions[0];
            Guid id = record.id, operation = record.operation;
            uint originEpoch = record.originEpoch;
            Check(originEpoch == Instance.sessionEpoch, "new contribution records immutable origin epoch");
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "npc-host-checkpoint.bin");
            WriteRecoveryFile(path, 1, EncodeHostCheckpoint(checkpoint));
            HostCheckpoint decoded = DecodeHostCheckpoint(ReadRecoveryFile(path, 1));
            Check(decoded != null && decoded.players[0].npcContributions.Count == 1
                && decoded.players[0].npcContributions[0].id == id
                && decoded.players[0].npcContributions[0].operation == operation
                && decoded.players[0].npcContributions[0].rewardId == 73
                && decoded.players[0].inventory.guns.Count == 1
                && decoded.native.value == 42 && decoded.players[0].synergies.Contains(31),
                "actual host file and checkpoint codecs preserve inventory and contribution evidence together");

            string originalScene = checkpoint.floor.scene;
            int originalNext = checkpoint.floor.nextIndex;
            foreach (byte mode in new byte[] { 2, 3 })
            {
                checkpoint.floor.bossRushMode = mode;
                checkpoint.floor.scene = mode == 2 ? "tt_forge" : "tt_bullethell";
                checkpoint.floor.nextIndex = mode == 2 ? 6 : 9;
                decoded = DecodeHostCheckpoint(EncodeHostCheckpoint(checkpoint));
                Check(decoded != null && decoded.floor.bossRushMode == mode
                    && decoded.floor.scene == checkpoint.floor.scene
                    && decoded.floor.nextIndex == checkpoint.floor.nextIndex,
                    "host checkpoint preserves native Boss Rush destination " + mode);
            }
            checkpoint.floor.nextIndex = 2;
            Check(Fails(delegate { EncodeHostCheckpoint(checkpoint); }), "host rejects mismatched Boss Rush floor index");
            checkpoint.floor.bossRushMode = 4;
            Check(Fails(delegate { EncodeHostCheckpoint(checkpoint); }), "host rejects unknown Boss Rush mode");
            checkpoint.floor.bossRushMode = 0;
            checkpoint.floor.scene = originalScene; checkpoint.floor.nextIndex = originalNext;

            foreach (byte reset in new byte[] { 0, 1, 2 })
            {
                checkpoint.floor.scene = reset == 1 ? "fs_coop" : "tt_bullethell";
                checkpoint.floor.pastMode = reset == 1 ? (byte)1 : (byte)2;
                checkpoint.floor.arkReset = reset;
                decoded = DecodeHostCheckpoint(EncodeHostCheckpoint(checkpoint));
                Check(decoded != null && decoded.floor.pastMode == checkpoint.floor.pastMode
                    && decoded.floor.arkReset == reset && decoded.players[0].npcContributions.Count == 1,
                    "host checkpoint preserves Ark route alongside contribution evidence " + reset);
            }
            checkpoint.floor.scene = originalScene; checkpoint.floor.pastMode = checkpoint.floor.arkReset = 0;
            Check(HostCheckpointFormat == 16, "host checkpoint format carries Ark, shortcut, Gun Soul and rat fields");
            for (byte shortcut = 1; shortcut <= 4; shortcut++)
                foreach (bool first in new[] { false, true })
                {
                    checkpoint.floor.shortcutFloor = shortcut;
                    checkpoint.floor.firstShortcutFloor = first;
                    checkpoint.native.rainbow = true;
                    decoded = DecodeHostCheckpoint(EncodeHostCheckpoint(checkpoint));
                    Check(decoded != null && decoded.floor.shortcutFloor == shortcut && decoded.floor.firstShortcutFloor == first
                        && decoded.floor.rainbow && decoded.native.rainbow
                        && decoded.players[0].npcContributions[0].id == id && decoded.native.value == 42,
                        "shortcut checkpoint preserves following NPC evidence " + shortcut + "/" + first);
                }
            checkpoint.floor.shortcutFloor = 0; checkpoint.floor.firstShortcutFloor = false; checkpoint.native.rainbow = false;

            CheckpointPlayer uploaded = DecodeCheckpointPlayer(EncodeCheckpointPlayer(checkpoint.players[0]));
            Check(NpcCheckpointMatches(uploaded, uploaded.identity, 0, checkpoint.epoch, checkpoint.floor.generation),
                "valid raw player upload accepts same epoch previous-floor evidence");
            Check(!NpcCheckpointMatches(uploaded, Guid.NewGuid(), 0, checkpoint.epoch, checkpoint.floor.generation)
                && !NpcCheckpointMatches(uploaded, uploaded.identity, 1, checkpoint.epoch, checkpoint.floor.generation),
                "checkpoint upload binds participant and assigned slot");
            Check(!NpcCheckpointMatches(uploaded, uploaded.identity, 0, checkpoint.epoch + 1, checkpoint.floor.generation),
                "stale contribution epoch cannot be uploaded into a new barrier");
            Check(!NpcCheckpointMatches(uploaded, uploaded.identity, 0, checkpoint.epoch, record.floor),
                "destination-floor contribution cannot be mixed into pre-floor checkpoint");
            foreach (byte kind in new[] { CheckpointUpload, CheckpointRestore })
            {
                byte[] payload = kind == CheckpointUpload ? EncodeCheckpointPlayer(uploaded) : EncodeHostCheckpoint(checkpoint);
                CheckpointSender sender = new CheckpointSender(payload);
                byte[] packet = BuildCheckpointPacket(kind, 0, checkpoint.epoch, checkpoint.floor.generation,
                    checkpoint.id, checkpoint.host, Guid.NewGuid(), sender, 0);
                Check(IsCompleteCheckpointPacket(packet), "current revision checkpoint chunk accepted " + kind);
                packet[7] = 92;
                CheckpointReceiver receiver = null;
                Check(!ReceiveCheckpointChunk(ref receiver, packet) && receiver == null,
                    "old revision rejected before allocating upload or restore receiver " + kind);
                packet[7] = ProtocolRevision;
                Check(ReceiveCheckpointChunk(ref receiver, packet)
                    && (kind == CheckpointUpload ? DecodeCheckpointPlayer(receiver.bytes) != null
                        : DecodeHostCheckpoint(receiver.bytes) != null),
                    "actual checkpoint chunk path reaches current codec " + kind);
            }
            record.epoch++;
            Check(Fails(delegate { EncodeHostCheckpoint(checkpoint); }), "host encoder rejects mixed epoch roster evidence");
            record.epoch--;
            record.floor = checkpoint.floor.generation;
            Check(Fails(delegate { EncodeHostCheckpoint(checkpoint); }), "host encoder rejects post-barrier evidence");
            record.floor--;
            record.originEpoch = 0;
            Check(Fails(delegate { EncodeHostCheckpoint(checkpoint); }), "origin epoch is required independently of ownership epoch");
            record.originEpoch = originEpoch;
            byte[] bytes = EncodeCheckpointPlayer(checkpoint.players[0]);
            Array.Resize(ref bytes, bytes.Length - 1);
            Check(DecodeCheckpointPlayer(bytes) == null, "truncated player contribution section rejected");
            bytes = EncodeHostCheckpoint(checkpoint);
            Array.Resize(ref bytes, bytes.Length + 1);
            Check(DecodeHostCheckpoint(bytes) == null, "host checkpoint suffix rejected");
            byte[] packed = PackRecoveryFile(1, EncodeHostCheckpoint(checkpoint));
            packed[4] = 13;
            Check(UnpackRecoveryFile(1, packed) == null, "old host v13 file is rejected before shortcut route decoding");

            uint issued = checkpoint.epoch + 10;
            RebaseNpcCheckpoint(checkpoint, issued);
            Check(checkpoint.players[0].npcContributions[0].epoch == issued
                && checkpoint.players[0].npcContributions[0].originEpoch == originEpoch
                && record.epoch != issued && record.originEpoch == originEpoch,
                "continuation changes ownership epoch on copies without mutating immutable provenance");
            checkpoint.epoch = checkpoint.floor.epoch = issued;
            bytes = null;
            Exception failure = Invoke(delegate { bytes = EncodeHostCheckpoint(checkpoint); });
            Check(failure == null && bytes != null, "rebased roster is valid under persisted continuation epoch");
            // Keep each mutant running after its failed invariant; never turn a crash into a rejected mutant.
            checkpoint.players[0].npcContributions[0].epoch = issued;
            RebaseNpcCheckpoint(checkpoint, issued + 1);
            checkpoint.epoch = checkpoint.floor.epoch = issued + 1;
            NpcContribution rebased = checkpoint.players[0].npcContributions[0];
            Check(rebased.epoch == issued + 1 && rebased.originEpoch == originEpoch
                && rebased.id == id && rebased.operation == operation,
                "second host crash preserves IDs operation and original epoch");
            rebased.epoch = issued + 1;

            CheckpointPlayer invalid = DecodeCheckpointPlayer(EncodeCheckpointPlayer(checkpoint.players[0]));
            invalid.identity = Guid.NewGuid(); invalid.slot = 1;
            invalid.npcContributions[0].participant = invalid.identity;
            invalid.npcContributions[0].epoch--;
            checkpoint.players.Add(1, invalid);
            NpcContribution unchanged = checkpoint.players[0].npcContributions[0];
            Check(Fails(delegate { RebaseNpcCheckpoint(checkpoint, issued + 2); })
                && ReferenceEquals(checkpoint.players[0].npcContributions[0], unchanged)
                && unchanged.epoch == issued + 1, "invalid later participant prevents partial rebase");
            checkpoint.players.Remove(1);
            checkpoint.players[0].npcContributions[0].epoch = issued + 1;

            Instance.sessionEpoch = issued + 1; Instance.IsClient = false;
            Instance.RestoreNpcCheckpoint(checkpoint.players[0]);
            Check(Record().id == id && Record().epoch == issued + 1 && Record().originEpoch == originEpoch
                && Record().payment == null && Record().reward == null && Instance.npcContributionRoutines.Count == 0,
                "host restores evidence but no stale gun NPC or coroutine references");
            Check(Reward(m, routine, p).operation == Guid.Empty, "continued evidence is not reward authorization");
            CheckpointPlayer client = DecodeCheckpointPlayer(EncodeCheckpointPlayer(checkpoint.players[0]));
            client.slot = 1; Instance.IsClient = true;
            Instance.RestoreNpcCheckpoint(client);
            Check(Record().id == id && Record().operation == operation, "client host-continuation uses same evidence restore");
            NpcContribution previous = Record();
            Guid self = Instance.participantId; Instance.participantId = Guid.NewGuid();
            Check(Fails(delegate { Instance.RestoreNpcCheckpoint(client); })
                && ReferenceEquals(Record(), previous), "wrong participant cannot replace local evidence");
            Instance.participantId = self; Instance.sessionEpoch--;
            Check(Fails(delegate { Instance.RestoreNpcCheckpoint(client); }), "restore refuses wrong current epoch");
            Instance.sessionEpoch++;

            client.npcContributions[0].debit = NpcDebitEvidence.Prepared;
            client.npcContributions[0].inventoryIndex = 0;
            client.inventory.guns.Clear();
            client.inventory.guns.Add(client.npcContributions[0].equipment);
            Instance.RestoreNpcCheckpoint(client);
            Check(Record().debit == NpcDebitEvidence.Uncertain && Record().inventoryIndex == -1
                && client.npcContributions[0].debit == NpcDebitEvidence.Prepared,
                "prepared checkpoint evidence restores uncertain without changing sealed source");
            client.npcContributions.Clear();
            Instance.RestoreNpcCheckpoint(client);
            Check(Instance.npcContributions.Count == 0, "empty coherent checkpoint removes newer local contribution evidence");
            byte[] legacyPlayer = EncodeCheckpointPlayer(client);
            Array.Resize(ref legacyPlayer, legacyPlayer.Length - 2);
            Check(DecodeCheckpointPlayer(legacyPlayer) == null, "legacy raw player blob lacking contribution count rejected");
            client.npcContributions.Add(CopyNpcContribution(rebased));
            NpcContribution large = client.npcContributions[0];
            large.participant = client.identity; large.epoch = Instance.sessionEpoch;
            large.debit = NpcDebitEvidence.Removed; large.inventoryIndex = -1;
            large.equipment.mergedGuns.Clear();
            for (int i = 0; i < 32; i++) large.equipment.mergedGuns.Add(100 + i);
            while (client.npcContributions.Count < MaxNpcContributions)
            {
                NpcContribution extra = CopyNpcContribution(large); extra.id = Guid.NewGuid();
                client.npcContributions.Add(extra);
            }
            Check(DecodeCheckpointPlayer(EncodeCheckpointPlayer(client)).npcContributions.Count == MaxNpcContributions,
                "256 bounded records with merged equipment survive actual player codec");
            foreach (NpcContribution entry in client.npcContributions)
                entry.equipment.state.fixturePadding = 890;
            Check(Fails(delegate { EncodeCheckpointPlayer(client); }),
                "oversized contribution snapshot is rejected instead of truncated or partially uploaded");
        }
    }
}
