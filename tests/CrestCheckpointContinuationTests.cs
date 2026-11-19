using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class FloorDescriptor
        {
            public uint epoch;
            public int generation, seed, nextIndex;
            public string scene;
            public byte bossRushMode, pastMode, arkReset, shortcutFloor;
            public bool firstShortcutFloor, rainbow;
            public byte[] ratSolution;
        }

        private sealed class CheckpointNativeContext { public bool rainbow; }
        private sealed class PlayerRunStats { }
        private sealed class CoopLife
        {
            public Guid identity;
            public int deaths, revivedDeaths, reviveFloor;
            public bool downed;
        }

        private const int StatsRecordSize = 8, RatSolutionBytes = 6;
        private const string ResourcefulRatScene = "ss_resourcefulrat";
        private static class BossRushRoutes
        {
            public static bool ValidDestination(byte mode, int nextIndex, string scene)
            { return mode == 0 && nextIndex == 3 && scene == "tt_cathedral"; }
        }
        private static bool ValidPastRoute(FloorDescriptor floor) { return floor.pastMode == 0; }
        private static bool ValidShortcutRoute(FloorDescriptor floor) { return floor.shortcutFloor == 0; }
        private static bool ValidRatSolution(byte[] solution) { return solution != null && solution.Length == RatSolutionBytes; }
        private static void WriteCheckpointNativeContext(BinaryWriter writer, CheckpointNativeContext context)
        { writer.Write(context.rainbow); }
        private static CheckpointNativeContext ReadCheckpointNativeContext(BinaryReader reader)
        { return new CheckpointNativeContext { rainbow = reader.ReadBoolean() }; }
        private void WriteRunStatsRecord(byte[] bytes, int offset, int slot, PlayerRunStats stats)
        { bytes[offset] = (byte)slot; }
        private static PlayerRunStats ReadRunStatsRecord(byte[] bytes, int offset) { return new PlayerRunStats(); }
        private static void ValidateNpcTradeCheckpoint(HostCheckpoint checkpoint)
        {
            RequireRecovery(checkpoint.npcTransactions.Length == 0, "NPC trades are outside the Crest continuation fixture.");
            foreach (CheckpointPlayer player in checkpoint.players.Values)
                RequireRecovery(player.npcTransactions.Length == 0, "NPC trades are outside the Crest continuation fixture.");
        }
        private static NpcContribution CopyNpcContribution(NpcContribution source)
        { throw new InvalidOperationException("NPC contributions are outside the Crest continuation fixture."); }

        private static void CheckpointContinuationRoundTrip()
        {
            var team = Setup(true, true, true, false);
            var tokens = new Guid[team.Length];
            for (int slot = 0; slot < team.Length; slot++)
            {
                team[slot].Activate();
                tokens[slot] = team[slot].CurrentCrestToken();
            }
            var commit = SavedCommit(team[1], tokens[1]);
            commit.floor = 2;
            commit.offerings.Clear();
            for (int slot = 0; slot < team.Length; slot++) commit.offerings.Add(team[slot].participantId, tokens[slot]);
            var prepare = CrestOfferingWire.Copy(commit, CrestOfferingCommand.Prepare);
            prepare.operation = Guid.NewGuid();
            prepare.requester = team[2].participantId;
            prepare.token = tokens[2];
            var checkpoint = new HostCheckpoint {
                id = Guid.NewGuid(), host = team[0].participantId, epoch = 1, created = DateTime.UtcNow.Ticks,
                hostSeed = 31, layout = 9, incomeBranch = team[0].branch,
                floor = new FloorDescriptor { epoch = 1, generation = 3, seed = 37, nextIndex = 3, scene = "tt_cathedral" },
                native = new CheckpointNativeContext() };
            for (byte slot = 0; slot < team.Length; slot++)
            {
                var owner = team[slot]; owner.Activate();
                var saved = new CheckpointPlayer { identity = owner.participantId, slot = slot,
                    vitals = new PlayerVitals(), sessionStats = new GameStats(), savedStats = new GameStats() };
                saved.inventory = owner.CaptureCrestRecoveryInventory(owner.game.PrimaryPlayer, out saved.crest);
                saved.crest.transactions.Add(CrestOfferingWire.Copy(commit, CrestOfferingCommand.Commit));
                saved.crest.transactions.Add(CrestOfferingWire.Copy(prepare, CrestOfferingCommand.Prepare));
                checkpoint.players.Add(slot, saved);
                checkpoint.stats.Add(slot, new PlayerRunStats());
                checkpoint.lives.Add(slot, new CoopLife { identity = owner.participantId });
            }
            checkpoint = DecodeHostCheckpoint(EncodeHostCheckpoint(checkpoint));
            Check(checkpoint != null, "original crest host checkpoint decodes before continuation");

            var unchanged = DecodeHostCheckpoint(EncodeHostCheckpoint(checkpoint));
            unchanged.epoch = unchanged.floor.epoch = 40;
            Check(Invalid(delegate { EncodeHostCheckpoint(unchanged); }),
                "outer checkpoint encoding rejects old crest epoch before runtime restore");

            foreach (uint epoch in new uint[] { 41, 42 })
            {
                RebaseNpcCheckpoint(checkpoint, epoch);
                checkpoint.epoch = checkpoint.floor.epoch = epoch;
                byte[] payload = null;
                bool failed = Invalid(delegate { payload = EncodeHostCheckpoint(checkpoint); });
                Check(!failed && payload != null, "rebased crest checkpoint encodes before native restore");
                team[0].Activate();
                string path = Path.Combine(team[0].recoveryDirectory, "continuation.bin");
                WriteRecoveryFile(path, 1, payload);
                checkpoint = DecodeHostCheckpoint(ReadRecoveryFile(path, 1));
                Check(checkpoint != null && checkpoint.epoch == epoch && checkpoint.floor.epoch == epoch,
                    "rebased crest checkpoint decodes after durable handoff");
                Check(checkpoint.floor.generation == 3 && checkpoint.floor.nextIndex == 3
                    && checkpoint.floor.scene == "tt_cathedral" && checkpoint.floor.seed == 37
                    && checkpoint.hostSeed == 31 && checkpoint.layout == 9,
                    "crest migration preserves destination floor nextIndex scene seed and layout");
                for (int slot = 0; slot < team.Length; slot++)
                {
                    CrestRecoverySnapshot snapshot = checkpoint.players[slot].crest;
                    Check(snapshot != null && snapshot.transactions.Count == 2,
                        "host requester nonrequester and empty owner retain crest transactions");
                    foreach (CrestOfferingFrame saved in snapshot.transactions)
                    {
                        CrestOfferingFrame original = saved.operation == commit.operation ? commit : prepare;
                        Check(saved.epoch == epoch && saved.operation == original.operation
                            && saved.command == original.command && saved.floor == original.floor
                            && saved.requester == original.requester && saved.token == original.token
                            && saved.request == original.request && saved.door == original.door
                            && saved.slot == original.slot && saved.x == original.x && saved.y == original.y
                            && saved.offerings.Count == original.offerings.Count,
                            "checkpoint migration preserves crest operation source floor owner and token");
                        foreach (var offering in original.offerings)
                        {
                            Guid token;
                            Check(saved.offerings.TryGetValue(offering.Key, out token) && token == offering.Value,
                                "checkpoint migration preserves all owner tokens including empty");
                        }
                    }
                    Check(tokens[slot] == Guid.Empty ? snapshot.items.Count == 0
                        : snapshot.items.Count == 1 && snapshot.items[tokens[slot]] == 0,
                        "checkpoint migration preserves exact inventory token indices");
                }
            }

            var legacy = DecodeHostCheckpoint(EncodeHostCheckpoint(checkpoint));
            foreach (CheckpointPlayer saved in legacy.players.Values) saved.crest = null;
            RebaseNpcCheckpoint(legacy, 43);
            legacy.epoch = legacy.floor.epoch = 43;
            legacy = DecodeHostCheckpoint(EncodeHostCheckpoint(legacy));
            Check(legacy != null && legacy.players[0].crest == null && legacy.players[1].crest == null
                && legacy.players[2].crest == null && legacy.players[3].crest == null,
                "legacy checkpoint continuation does not invent crest transactions or tokens");

            for (int slot = 0; slot < team.Length; slot++)
            {
                var owner = team[slot]; owner.Activate();
                CheckpointPlayer saved = checkpoint.players[slot];
                owner.sessionEpoch = checkpoint.epoch;
                owner.myFloor = owner.hostFloorCounter = checkpoint.floor.generation;
                owner.currentFloorDescriptor = checkpoint.floor;
                owner.game.PrimaryPlayer = new PlayerController();
                owner.game.AllPlayers = new[] { owner.game.PrimaryPlayer };
                owner.ApplyRecoveryInventory(owner.game.PrimaryPlayer, saved.inventory, saved.gunSoul);
                owner.RestoreCrestRecovery(saved.crest, owner.game.PrimaryPlayer);
                Check(owner.crestOfferings[commit.operation].committed
                    && owner.crestOfferings[commit.operation].frame.epoch == checkpoint.epoch
                    && owner.crestOfferings[commit.operation].frame.floor == 2,
                    "decoded continuation installs the saved committed operation");
                Check(owner.crestOfferings[prepare.operation].cancelled == (slot == 0),
                    "continuation cancels host prepared authorization and retains client query evidence");
                Check(tokens[slot] == Guid.Empty || ReferenceEquals(owner.crestOfferingItems[tokens[slot]],
                    owner.game.PrimaryPlayer.passiveItems[0]), "continuation binds saved token to installed native item");
                Check(owner.ApplyCrestOffering(owner.crestOfferings[commit.operation])
                    && owner.game.PrimaryPlayer.removals == (tokens[slot] == Guid.Empty ? 0 : 1),
                    "continued commit consumes each exact holder once including nonrequester");
                var replacement = owner.GiveCrest();
                Check(owner.ApplyCrestOffering(owner.crestOfferings[commit.operation])
                    && owner.game.PrimaryPlayer.passiveItems.Contains(replacement)
                    && owner.game.PrimaryPlayer.removals == (tokens[slot] == Guid.Empty ? 0 : 1),
                    "continued duplicate does not consume replacement or previously empty owner item");
            }
            network.Clear();
        }
    }
}
